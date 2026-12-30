using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Stello.Engine;
using Stello.Ggs;

namespace Stello.FlipSight;

/// <summary>
/// Plays Othello on FlipSight with Stello: keeps the event stream open, accepts the matches it can play, plays them and
/// challenges other bots. Thread-safe; events are raised on worker threads.
/// </summary>
/// <remarks>
/// The two games of a match go forward in step, so it is Stello's turn in one of them at a time, and the site allows 8 threads
/// for both together. That is why only one search runs at a time and has them all: a move if it is Stello's turn somewhere,
/// otherwise the position the opponent is thinking about.
/// </remarks>
public sealed class FlipSightBot : IAsyncDisposable
{
    /// <summary>The name the site shows for the engine.</summary>
    public const string EngineName = "Stello";

    // The site drops an unanswered challenge after 120 s.
    private static readonly TimeSpan ChallengeTimeout = TimeSpan.FromSeconds(125);

    private static readonly TimeSpan RefusedPause = TimeSpan.FromMinutes(10);

    private static readonly TimeSpan BusyPause = TimeSpan.FromMinutes(1);

    // The site takes three challenges in a row to the same bot, and more only 5 minutes after the last match.
    private const int ChallengesInARow = 3;

    private static readonly TimeSpan RowPause = TimeSpan.FromMinutes(5.2);

    // After a longer break than this the site may take Stello for gone, although it is back (it waits 30 s for a lost bot).
    private static readonly TimeSpan LongBreak = TimeSpan.FromSeconds(20);

    // How long after its time has run out the site may take to say that the opponent has lost.
    private static readonly TimeSpan TimeoutGrace = TimeSpan.FromSeconds(5);

    private readonly Func<IGgsEngine> _engineFactory;
    private readonly FlipSightTimings _timings;
    private readonly FlipSightResultStore _results;
    private readonly Lock _lock = new();
    private readonly List<Action> _afterLock = [];
    private readonly FlipSightState _state = new();
    private readonly FlipSightTimeManager _time = new();
    private readonly Dictionary<long, MatchRun> _runs = [];
    private readonly Stack<IGgsEngine> _freeEngines = new();
    private readonly List<IGgsEngine> _engines = [];
    private readonly HashSet<long> _decided = [];

    // The answer to a challenge can come after the match it started is over.
    private readonly HashSet<long> _over = [];
    private readonly Dictionary<long, FlipSightBotInfo> _bots = [];
    private readonly Dictionary<long, long> _resting = [];
    private readonly Dictionary<long, long> _challenged = [];

    private FlipSightSettings _settings;
    private FlipSightApi? _api;
    private FlipSightStream? _stream;
    private CancellationTokenSource? _stop;
    private Task _running = Task.CompletedTask;
    private double? _serverOffset;
    private Search? _search;
    private Task _lastSearch = Task.CompletedTask;
    private long? _accepted;
    private bool _wasBusy;
    private string? _environment;
    private long _environmentAt;
    private bool _toldNoMatches;
    private bool _takesNoMatches;
    private long? _idleSince;
    private long? _lastEvent;
    private long _settledAt;
    private bool _sendingEnvironment;
    private bool _challenging;
    private long _lastChallenge;
    private (long Bot, int Count, long Ended) _row;
    private bool _readingBots;
    private long _botsRead;
    private bool _wantBots;
    private bool _readingRecords;
    private long? _recordsDue;
    private int _recordTries;
    private bool _readingMatch;
    private long _matchRead;
    private long _lastProgress;

    /// <param name="engineFactory">Makes an engine for a game; engines are used again in later matches.</param>
    /// <param name="results">Where the site's records of the matches go; null keeps them in memory only.</param>
    public FlipSightBot(FlipSightSettings settings, Func<IGgsEngine> engineFactory, FlipSightResultStore? results = null, FlipSightTimings? timings = null)
    {
        _settings = settings.Clone();
        _engineFactory = engineFactory;
        _results = results ?? new FlipSightResultStore();
        _timings = timings ?? new FlipSightTimings();
    }

    /// <summary>A line for the console and the log.</summary>
    public event Action<GgsTraffic>? Traffic;

    /// <summary>Anything the display shows has changed (a few times a second at most while searching).</summary>
    public event Action? StateChanged;

    /// <summary>A match has ended; its last position is in the view.</summary>
    public event Action<FlipSightMatchView>? MatchFinished;

    /// <summary><see cref="IsPlaying"/> has changed.</summary>
    public event Action<bool>? PlayingChanged;

    public FlipSightStatus Status { get; private set; }

    /// <summary>Connected for long enough, and the site has the engine's data: only then does Stello take matches.</summary>
    public bool IsReady => Status == FlipSightStatus.Online && _environment is not null && Now >= _settledAt && _toldNoMatches == _settings.Practice;

    /// <summary>Why the connection was lost or refused.</summary>
    public string? Problem { get; private set; }

    /// <summary>The site's bot; null until the first connection.</summary>
    public FlipSightBotInfo? Info { get; private set; }

    /// <summary>Stello disconnects as soon as no match is running or can start, and takes no new one.</summary>
    public bool IsLeaving { get; private set; }

    public FlipSightOutstanding? Outstanding { get; private set; }

    public FlipSightResultStore Results => _results;

    /// <summary>Changes when the list of bots has been read.</summary>
    public int BotsVersion { get; private set; }

    /// <summary>When the list of bots was read.</summary>
    public DateTime? BotsReadUtc { get; private set; }

    /// <summary>The list of bots is on screen, so keep it up to date.</summary>
    public bool WatchBots { get; set; }

    /// <summary>How much of the clock each move loses on the way to the site and back.</summary>
    public TimeSpan MoveLoss => _time.Loss;

    /// <summary>A match runs or is about to.</summary>
    public bool IsPlaying
    {
        get
        {
            lock (_lock)
            {
                return Busy;
            }
        }
    }

    public FlipSightSettings Settings
    {
        get
        {
            lock (_lock)
            {
                return _settings.Clone();
            }
        }
    }

    /// <summary>The bots on the site.</summary>
    public IReadOnlyList<FlipSightBotInfo> Bots
    {
        get
        {
            lock (_lock)
            {
                return [.. _bots.Values];
            }
        }
    }

    /// <summary>The running matches, the oldest first.</summary>
    public IReadOnlyList<FlipSightMatchView> Matches
    {
        get
        {
            lock (_lock)
            {
                return [.. _runs.Values.OrderBy(r => r.StartedUtc).Select(r => View(r))];
            }
        }
    }

    private bool Busy => _runs.Count > 0 || _accepted is not null;

    private bool IsConnected => _stop is not null;

    /// <summary>Connects, or stays if Stello was about to leave. The error is something to correct in the settings.</summary>
    public string? Connect()
    {
        lock (_lock)
        {
            if (IsConnected)
            {
                (IsLeaving, _takesNoMatches) = (false, false);
            }
            else
            {
                if ((FlipSightApi.CheckServer(_settings.Server) ?? FlipSightApi.CheckToken(_settings.Token)) is { } problem)
                {
                    return problem;
                }

                _api = new FlipSightApi(_settings.Server, _settings.Token);
                _stream = new FlipSightStream(_api, _timings, OnEvent, OnDown, () => { lock (_lock) { return _runs.Count > 0; } });
                _stop = new CancellationTokenSource();
                (Status, Problem, IsLeaving, _takesNoMatches) = (FlipSightStatus.Connecting, null, false, false);
                (_serverOffset, _environment, _wantBots, _recordsDue, _lastEvent) = (null, null, true, Now, null);
                (_readingBots, _readingRecords, _readingMatch, _sendingEnvironment, _challenging) = (false, false, false, false, false);
                FlipSightApi api = _api;
                FlipSightStream stream = _stream;
                CancellationToken stop = _stop.Token;
                _running = Task.Run(() => RunAsync(api, stream, stop), CancellationToken.None);
            }
        }

        RaiseStateChanged();
        return null;
    }

    /// <summary>
    /// Disconnects when no match is running or can start, or at once: the opponent then wins a match after 30 seconds, also
    /// one that the site starts just after Stello has gone.
    /// </summary>
    /// <returns>Whether Stello is disconnected now.</returns>
    public async Task<bool> DisconnectAsync(bool now = false)
    {
        lock (_lock)
        {
            if (IsConnected && !now && !IsLeaving && (Busy || Status == FlipSightStatus.Online))
            {
                (IsLeaving, _idleSince) = (true, Busy ? null : Now);
            }
        }

        if (IsLeaving && !now)
        {
            RaiseStateChanged();
            return false;
        }

        await StopAsync(FlipSightStatus.Disconnected, null).ConfigureAwait(false);
        return true;
    }

    /// <summary>Disconnects and waits for that, but not until a match is over.</summary>
    /// <returns>Whether Stello is disconnected now; otherwise it goes on leaving.</returns>
    public async Task<bool> LeaveAsync()
    {
        if (await DisconnectAsync().ConfigureAwait(false))
        {
            return true;
        }

        long started = Now;
        while (IsLeaving && !IsPlaying && Now - started < (_timings.Leave + _timings.LeaveLimit).TotalMilliseconds)
        {
            await Task.Delay(20).ConfigureAwait(false);
        }

        return Status is FlipSightStatus.Disconnected or FlipSightStatus.Refused;
    }

    /// <summary>The token and the server apply from the next connection, the rest from now on.</summary>
    public void UpdateSettings(FlipSightSettings settings)
    {
        lock (_lock)
        {
            bool newTables = settings.HashBits != _settings.HashBits;
            _settings = settings.Clone();
            if (newTables)
            {
                // The engines of a running match go on with their tables until it is over.
                _freeEngines.Clear();
                _engines.Clear();
            }

            if (!settings.Ponder && _search is { IsPonder: true } ponder)
            {
                ponder.Stop();
            }

            Pump();
        }

        Raise();
    }

    /// <summary>Ends the running search with the best move found so far.</summary>
    public void MoveNow()
    {
        lock (_lock)
        {
            if (_search is { IsPonder: false } search)
            {
                search.MoveNow.Cancel();
            }
        }
    }

    /// <summary>Reads the list of bots now.</summary>
    public void RefreshBots()
    {
        lock (_lock)
        {
            _wantBots = true;
            _botsRead = 0;
        }
    }

    /// <summary>Challenges a bot to a standard match. Returns null when the challenge was sent, otherwise why it wasn't.</summary>
    public async Task<string?> ChallengeAsync(long bot)
    {
        FlipSightApi api;
        string name;
        long started;
        lock (_lock)
        {
            string? problem =
                Status != FlipSightStatus.Online || _api is null ? "Stello isn't connected to FlipSight."
                : IsLeaving ? "Stello is about to disconnect."
                : !IsReady ? "Stello has only just connected; try again in half a minute."
                : Busy ? "Stello plays one match at a time."
                : Outstanding is { } waiting ? $"{waiting.Name} hasn't answered yet."
                : _challenging ? "A challenge is on its way."
                : null;
            if (problem is not null)
            {
                return problem;
            }

            _challenging = true;
            _lastChallenge = started = Now;
            api = _api!;
            name = NameOf(bot);
        }

        FlipSightReply reply = await api.ChallengeAsync(bot).ConfigureAwait(false);
        lock (_lock)
        {
            _challenging = false;
            if (reply.IsOk)
            {
                _challenged[bot] = started;
                _row = _row.Bot == bot ? (bot, _row.Count + 1, Now) : (bot, 1, Now);
                // Against FlipSight's own bots the match may have started before the answer came.
                if (reply.Json.Integer("match_id") is long id && !_over.Contains(id) && _state.Match(id) is null or { IsPending: true } && !_runs.ContainsKey(id))
                {
                    Outstanding = new FlipSightOutstanding(id, bot, name, DateTime.UtcNow);
                }

                Note($"Challenged {name}.");
            }
            else if (!reply.IsTransient)
            {
                // Asking again at once would only repeat the answer.
                _resting[bot] = Now + (long)(reply.Error is "bot already has an active match" or "bot busy" ? BusyPause : RefusedPause).TotalMilliseconds;
            }
        }

        Raise();
        return reply.IsOk ? null : $"{name}: {ExplainChallenge(reply.Error!)}";
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync(FlipSightStatus.Disconnected, null).ConfigureAwait(false);
        await _lastSearch.ConfigureAwait(false);
        foreach (IGgsEngine engine in _engines)
        {
            engine.Dispose();
        }
    }

    // Milliseconds of a clock that never jumps.
    private static long Now => (long)Stopwatch.GetElapsedTime(0).TotalMilliseconds;

    /// <summary>The site's clock, in Unix milliseconds.</summary>
    private double ServerNow => Now + (_serverOffset ?? 0);

    private async Task RunAsync(FlipSightApi api, FlipSightStream stream, CancellationToken stop)
    {
        Task ticks = TickAsync(api, stop);
        string? refused = null;
        try
        {
            // The site remembers what it was told last, and may make a match as soon as the connection is open. If this fails,
            // the connection tells why.
            await api.EnvironmentAsync(CreateEnvironment(Settings, practice: true), stop).ConfigureAwait(false);
            refused = await stream.RunAsync(stop).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Disconnected.
        }

        if (refused is not null)
        {
            Say($"FlipSight: {refused}. Issue a new one under Manage on the bot's page if it is lost.", GgsTrafficKind.Error);
            _ = Task.Run(() => StopAsync(FlipSightStatus.Refused, refused), CancellationToken.None);
        }

        await ticks.ConfigureAwait(false);
    }

    private async Task StopAsync(FlipSightStatus status, string? problem)
    {
        CancellationTokenSource? stop;
        Task running;
        FlipSightApi? api;
        lock (_lock)
        {
            (stop, _stop) = (_stop, null);
            (api, _api, _stream) = (_api, null, null);
            running = _running;
            if (stop is null)
            {
                return;
            }

            _search?.Stop();
            foreach (MatchRun run in _runs.Values.ToList())
            {
                End(run, "", null);
            }

            foreach (long id in _state.Matches.Select(m => m.Id).ToList())
            {
                _state.Remove(id);
            }

            _decided.Clear();
            (_accepted, Outstanding, IsLeaving, _takesNoMatches) = (null, null, false, false);
            (Status, Problem) = (status, problem);
            CheckBusy();
        }

        await stop.CancelAsync().ConfigureAwait(false);
        await running.ConfigureAwait(false);
        stop.Dispose();
        api?.Dispose();
        Raise();
    }

    // ---- events of the site

    private void OnEvent(JsonElement message)
    {
        string? type = message.Text("type");
        if (type != "ping")
        {
            Traffic?.Invoke(new GgsTraffic(DateTime.UtcNow, GgsTrafficKind.Received, message.GetRawText()));
        }

        lock (_lock)
        {
            if (!IsConnected)
            {
                return;
            }

            if (type == "hello")
            {
                // The delays of the last connection say nothing about this one.
                _serverOffset = null;
                _environment = null;
                if (_lastEvent is not long last || Now - last > LongBreak.TotalMilliseconds)
                {
                    _settledAt = Now + (long)_timings.Settle.TotalMilliseconds;
                }
            }

            _lastEvent = Now;

            if (message.Number("server_now_ms") is double server)
            {
                // The event that took the shortest time to come shows the difference best.
                _serverOffset = Math.Max(_serverOffset ?? double.MinValue, server - Now);
            }

            FlipSightChange change = _state.Apply(message);
            if (change.Problem is { } problem)
            {
                Note($"{problem}; reading the whole state again.");
                _stream?.Resync(problem);
            }

            if (type == "state")
            {
                OnState();
            }

            if (change.Changed)
            {
                Update();
            }
        }

        Raise();
    }

    private void OnState()
    {
        if (Status != FlipSightStatus.Online)
        {
            Note(Status == FlipSightStatus.Connecting && _state.Bot is { } bot ? $"Connected as {bot.Name}." : "Connected again.");
            (Status, Problem) = (FlipSightStatus.Online, null);
        }

        if (Outstanding is { } waiting && _state.Match(waiting.MatchId) is null)
        {
            // Settled while the connection was lost.
            Outstanding = null;
        }

        foreach (MatchRun run in _runs.Values.ToList())
        {
            if (_state.Match(run.Match.Id) is null)
            {
                Note($"The match against {NameOf(run.Match)} ended while the connection was lost.");
                End(run, "", null);
                WantRecords();
                continue;
            }

            foreach (GameRun game in run.Games.Where(g => !g.IsSending))
            {
                // The state is what the site knows: a move that isn't in it has not arrived.
                game.Answered = -1;
            }
        }
    }

    private void OnDown(string reason, TimeSpan wait)
    {
        lock (_lock)
        {
            if (!IsConnected)
            {
                return;
            }

            if (Status == FlipSightStatus.Online)
            {
                Status = FlipSightStatus.Reconnecting;
            }

            Problem = reason;
            Note($"Connection lost ({reason}); trying again in {wait.TotalSeconds:0.#} s.");
        }

        Raise();
    }

    /// <summary>Looks at every match after a change.</summary>
    private void Update()
    {
        if (_state.Bot is { } bot)
        {
            Info = _bots.TryGetValue(bot.Id, out FlipSightBotInfo? listed) ? bot with { Rating = listed.Rating ?? bot.Rating, IsPaused = listed.IsPaused } : bot;
        }

        foreach (FlipSightMatch match in _state.Matches.ToList())
        {
            if (Outstanding?.MatchId == match.Id && !match.IsPending)
            {
                if (match.Status is "rejected" or "expired")
                {
                    Note($"{Outstanding.Name} {(match.Status == "rejected" ? "declined" : "didn't answer")}.");
                    _resting[Outstanding.Bot] = Now + (long)RefusedPause.TotalMilliseconds;
                }

                Outstanding = null;
            }

            if (_accepted == match.Id && !match.IsPending)
            {
                _accepted = null;
            }

            if (match.IsPending)
            {
                Decide(match);
            }
            else if (match.IsRunning)
            {
                Follow(match);
            }
            else
            {
                Finish(match);
                _over.Add(match.Id);
                _state.Remove(match.Id);
                _decided.Remove(match.Id);
            }
        }

        CheckBusy();
        Pump();
    }

    private void Decide(FlipSightMatch match)
    {
        // Games against people start without being asked for, and Stello's own challenges are for the others to answer.
        if (Info is not { } me || match.IsHuman || match.BotB != me.Id || _decided.Contains(match.Id) || _api is not { } api)
        {
            return;
        }

        string? why =
            !match.IsStandard ? "Stello only plays standard Othello"
            : IsLeaving ? "Stello is about to disconnect"
            : !_settings.Accept ? "accepting matches is off"
            : Busy ? "Stello plays one match at a time"
            : null;
        if (why is null && (Outstanding is not null || _challenging || !IsReady))
        {
            // Both could start. The other one is settled before this one expires, or this one is lost.
            // And just after connecting there is time enough to answer later.
            return;
        }

        _decided.Add(match.Id);
        string from = NameOf(match.Opponent(me.Id));
        if (why is null)
        {
            _accepted = match.Id;
        }

        CancellationToken stop = _stop!.Token;
        _ = Task.Run(async () =>
        {
            FlipSightReply reply = why is null ? await api.AcceptAsync(match.Id, stop).ConfigureAwait(false) : await api.RejectAsync(match.Id, stop).ConfigureAwait(false);
            lock (_lock)
            {
                if (reply.IsOk)
                {
                    Note(why is null ? $"Accepted {(match.IsAutomatic ? "an automatic match" : "a challenge")} from {from}." : $"Declined a match from {from}: {why}.");
                }
                else
                {
                    if (_accepted == match.Id)
                    {
                        _accepted = null;
                    }

                    if (reply.IsTransient)
                    {
                        _decided.Remove(match.Id);
                    }

                    Note($"The match from {from} could not be {(why is null ? "accepted" : "declined")}: {reply.Error}.", GgsTrafficKind.Error);
                }

                CheckBusy();
            }

            Raise();
        }, stop);
    }

    // ---- playing

    private void Follow(FlipSightMatch match)
    {
        if (Info is not { } me || match.ParticipantOf(me.Id) is not int part)
        {
            return;
        }

        if (_runs.TryGetValue(match.Id, out MatchRun? run)
            && (run.Match.RoundNumber != match.RoundNumber || run.Match.RoomCreatedAt != match.RoomCreatedAt || run.Games.Count != match.Legs.Count))
        {
            // A person starts the next game in the same room.
            End(run, "", null);
            WantRecords();
            run = null;
        }

        if (run is null)
        {
            if (match.Legs.Count == 0)
            {
                if (_decided.Add(match.Id))
                {
                    Note($"A match runs that Stello can't play ({match.Mode}). Allow only Standard under Manage on the bot's page.", GgsTrafficKind.Error);
                }

                return;
            }

            _runs[match.Id] = run = new MatchRun(match, part, match.Legs);
            if (IsLeaving && _idleSince is not null)
            {
                Note("The site had just started a match. Stello plays it before it leaves.");
            }

            Note($"Match {match.Id} against {NameOf(match)} started.");
            if (!match.IsHuman && !_bots.ContainsKey(match.Opponent(me.Id)))
            {
                _wantBots = true;
            }
        }

        run.Update(match, ServerNow);
    }

    /// <summary>Gives the engine the most important work there is, unless it has it already.</summary>
    private void Pump()
    {
        if (_search is { } running && !IsWanted(running))
        {
            running.Stop();
        }

        if (_search is { IsPonder: false, IsStopped: false })
        {
            return;
        }

        List<GameRun> games = [.. _runs.Values.SelectMany(r => r.Games)];
        GameRun? turn = games
            .Where(g => g.IsOurTurn && g.Answered != g.Leg.Revision)
            .OrderBy(g => g.Leg.ClockOf(g.Color))
            .FirstOrDefault();
        if (turn is not null)
        {
            _search?.Stop();
            StartThinking(turn);
            return;
        }

        if (_search is { IsStopped: false } || !_settings.Ponder)
        {
            return;
        }

        // The game with fewer moves is the one the opponent is thinking about; the other waits for it.
        GameRun? theirs = games
            .Where(g => g.Leg.IsActive && g.Leg.Turn != g.Color && g.Pondered != g.Leg.Revision && g.Leg.Board.HasLegalMove(g.Leg.Turn))
            .OrderBy(g => g.Leg.History.Count)
            .FirstOrDefault();
        if (theirs is not null)
        {
            StartPondering(theirs);
        }
    }

    private bool IsWanted(Search search) =>
        !search.IsStopped && _runs.GetValueOrDefault(search.Game.Match.Match.Id) == search.Game.Match
        && search.Game.Leg.IsActive && search.Game.Leg.Revision == search.Revision && (!search.IsPonder || _settings.Ponder);

    private IGgsEngine EngineOf(GameRun game)
    {
        if (game.Engine is null)
        {
            if (!_freeEngines.TryPop(out IGgsEngine? engine))
            {
                engine = _engineFactory();
                _engines.Add(engine);
            }

            engine.NewGame();
            game.Engine = engine;
        }

        return game.Engine;
    }

    private void StartThinking(GameRun game)
    {
        FlipSightLeg leg = game.Leg;
        TimeSpan clock = leg.ClockOf(game.Color);
        if (game.Spent is var (before, searched))
        {
            _time.Measure(before - clock, searched);
            game.Spent = null;
        }

        var left = clock - TimeSpan.FromMilliseconds(Math.Max(0, ServerNow - game.TurnStartedMs));
        var search = new Search(game, leg.Revision, false);
        var request = new GgsThinkRequest(leg.Board, game.Color, _time.TimeLeft(left, leg.Board), Threads, _settings.UseBook);
        IGgsEngine engine = EngineOf(game);
        game.Status = new GgsSearchStatus(true, null, 0, ScoreKind.None, 0, 0, TimeSpan.Zero, leg.Board.EmptyCount);
        var progress = new Progress(status => Report(search, () => game.Status = status));
        Start(search, () =>
        {
            GgsThinkResult result;
            try
            {
                result = engine.Think(request, progress, search.Cancel.Token, search.MoveNow.Token);
            }
            catch (OperationCanceledException) when (search.Cancel.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                Say($"The search failed: {ex.Message}; playing a legal move.", GgsTrafficKind.Error);
                result = new GgsThinkResult(default, 0, ScoreKind.None, 0, 0, TimeSpan.Zero);
            }

            lock (_lock)
            {
                if (IsWanted(search))
                {
                    game.Spent = (clock, search.Elapsed);
                    OnThought(game, result, left);
                }
            }
        });
    }

    private void OnThought(GameRun game, GgsThinkResult result, TimeSpan left)
    {
        FlipSightLeg leg = game.Leg;
        ulong legal = leg.Board.LegalMoves(game.Color);
        Square? square = result.Move.Square;
        double? eval = result.EvalDiscs;
        if (square is not { } found || (legal & found.Bit) == 0 || game.Refused.Contains((leg.Revision, found)))
        {
            // Never the same refused move again; the site would refuse it every time while the clock runs.
            square = Square.InMask(legal).Where(s => !game.Refused.Contains((leg.Revision, s))).Select(s => (Square?)s).FirstOrDefault();
            eval = null;
        }

        game.Status = new GgsSearchStatus(false, square is { } s ? new Move(s) : null, result.EvalDiscs, result.Kind, result.Depth, result.Nodes, result.Elapsed, leg.Board.EmptyCount);
        game.Answered = leg.Revision;
        if (square is { } move && _api is { } api)
        {
            game.OwnEvals[leg.History.Count] = eval;
            game.IsSending = true;
            FlipSightMatch match = game.Match.Match;
            CancellationToken stop = _stop!.Token;
            _ = Task.Run(() => SendMoveAsync(api, game, match, move, eval, left - result.Elapsed, stop), stop);
        }
    }

    private async Task SendMoveAsync(FlipSightApi api, GameRun game, FlipSightMatch match, Square move, double? eval, TimeSpan left, CancellationToken stop)
    {
        long revision = match.Legs[game.Index].Revision;
        TimeSpan timeout = TimeSpan.FromSeconds(Math.Clamp(left.TotalSeconds / 3, 1.5, 8));
        TimeSpan pause = TimeSpan.FromMilliseconds(200);
        for (int attempt = 0; ; attempt++)
        {
            Traffic?.Invoke(new GgsTraffic(DateTime.UtcNow, GgsTrafficKind.Sent, string.Create(CultureInfo.InvariantCulture, $"move {move} eval {eval:0.00} match {match.Id} game {game.Index + 1} position {revision}")));
            FlipSightReply reply;
            try
            {
                reply = await api.MoveAsync(match, game.Index, move, eval, timeout, stop).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }

            bool again;
            lock (_lock)
            {
                bool current = game.Leg.Revision == revision && game.Leg.IsActive;
                again = reply.IsTransient && current;
                if (!again)
                {
                    game.IsSending = false;
                    if (reply.IsOk)
                    {
                        game.Accepted = Now;
                    }
                    else if (current && reply.Error == "illegal_move")
                    {
                        game.Refused.Add((revision, move));
                        Note($"The site refused {move} in match {match.Id} as illegal; reading the state again.", GgsTrafficKind.Error);
                        _stream?.Resync("a move was refused");
                    }
                    else if (current)
                    {
                        // After a second try the first one had often arrived; its event is on the way.
                        Note($"The move {move} was not taken in match {match.Id}: {reply.Error}.", attempt == 0 ? GgsTrafficKind.Error : GgsTrafficKind.Note);
                        // Stello and the site don't agree on the position, so not much time for the event.
                        game.Accepted = Now - (long)(_timings.Echo.TotalMilliseconds * 0.8);
                    }

                    Pump();
                }
                else
                {
                    Note($"The move {move} didn't get through ({reply.Error}); sending it again.");
                }
            }

            Raise();
            if (!again)
            {
                return;
            }

            try
            {
                await Task.Delay(reply.RetryAfter is { } wanted && wanted < TimeSpan.FromSeconds(5) ? wanted : pause, stop).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            pause = pause * 2 < TimeSpan.FromSeconds(2) ? pause * 2 : TimeSpan.FromSeconds(2);
        }
    }

    private void StartPondering(GameRun game)
    {
        var search = new Search(game, game.Leg.Revision, true);
        game.Pondered = search.Revision;
        var request = new GgsPonderRequest(game.Leg.Board, game.Leg.Turn, Threads);
        IGgsEngine engine = EngineOf(game);
        var progress = new PonderProgress(status => Report(search, () => game.Ponder = status));
        Start(search, () =>
        {
            GgsPonderStatus? result = null;
            string? problem = null;
            try
            {
                result = engine.Ponder(request, progress, search.Cancel.Token);
            }
            catch (OperationCanceledException) when (search.Cancel.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                // The game goes on: the next search just has less to build on.
                problem = ex.Message;
            }

            if (problem is not null)
            {
                Say($"Pondering failed: {problem}", GgsTrafficKind.Error);
            }
            else if (result is not null)
            {
                Traffic?.Invoke(new GgsTraffic(DateTime.UtcNow, GgsTrafficKind.Sent, string.Create(CultureInfo.InvariantCulture,
                    $"pondered match {game.Match.Match.Id} game {game.Index + 1}: {search.Elapsed.TotalSeconds:0.0} s, depth {result.Depth}, {result.Nodes / 1e6:0.0} million nodes, expected {result.Expected}")));
            }
        });
    }

    /// <summary>Runs a search when the one before has left the processor.</summary>
    private void Start(Search search, Action run)
    {
        Task before = _lastSearch;
        _search = search;
        _lastSearch = Task.Factory.StartNew(() =>
        {
            before.Wait();
            search.Begin();
            if (!search.IsStopped)
            {
                run();
            }

            lock (_lock)
            {
                if (search.IsPonder)
                {
                    search.Game.Ponder = null;
                    if (search.IsStopped && search.Game.Pondered == search.Revision)
                    {
                        // Broken off for something else: there is more to do here.
                        search.Game.Pondered = -1;
                    }
                }

                if (_search == search)
                {
                    _search = null;
                    Pump();
                }
            }

            Raise();
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    private void Report(Search search, Action set)
    {
        lock (_lock)
        {
            if (!IsWanted(search))
            {
                return;
            }

            set();
        }

        long now = Now, last = Interlocked.Read(ref _lastProgress);
        if (now - last >= 250 && Interlocked.CompareExchange(ref _lastProgress, now, last) == last)
        {
            RaiseStateChanged();
        }
    }

    private int Threads => Math.Clamp(_settings.Threads, 1, FlipSightSettings.MaxThreads);

    private void Finish(FlipSightMatch match)
    {
        if (match.RecordJson is { } line)
        {
            _results.Add([line]);
        }

        if (!_runs.TryGetValue(match.Id, out MatchRun? run))
        {
            return;
        }

        run.Update(match, ServerNow);
        if (match.RecordJson is null)
        {
            WantRecords();
        }

        int? result = match.Status == "aborted" || run.Games.Count == 0 ? null
            : run.Games.Sum(g => g.Color == Player.Black ? g.Leg.BlackResult : -g.Leg.BlackResult);
        FlipSightRecord? record = match.RecordJson is { } json ? FlipSightRecord.Parse(json) : null;
        // The discs don't decide when someone resigns or loses the connection.
        string outcome = match.Status == "aborted" || record?.IsVoid == true ? "aborted"
            : record?.Outcome ?? (match.Winner is int winner ? (winner == run.Participant ? "win" : "loss") : result == 0 ? "draw" : "");
        // Everyone's evaluations are in the record, also those of the last moves.
        foreach ((GameRun game, FlipSightRecordGame saved) in run.Games.Join(record?.Games ?? [], g => g.Color == Player.Black, g => g.StelloIsBlack, (g, s) => (g, s)))
        {
            game.RecordEvals = saved.Evals;
        }

        if (record?.Difference is int difference && outcome != "aborted")
        {
            result = difference;
        }

        End(run, outcome, result);
        Note($"Match {match.Id} against {NameOf(match)}: " + outcome switch
        {
            "win" => "won",
            "loss" => "lost",
            "draw" => "drawn",
            "aborted" => "aborted",
            _ => "over",
        } + (result is int r && outcome != "aborted" ? $" ({r.ToString("+0;−0;0", CultureInfo.InvariantCulture)})" : "")
          + (match.FinishReason is { } reason and not "discs" ? $", {ExplainFinish(reason)}" : "")
          + (record is { IsRated: true, RatingBefore: double b, RatingAfter: double a } ? string.Create(CultureInfo.InvariantCulture, $", rating {b:0} → {a:0}") : "") + ".");
        // Automatic matches of 3 minutes have a rating of their own.
        if (Info is { } info && record is { RatingAfter: double rating, IsHuman: false } && record.TimeLimit <= FlipSightRecord.UsualTime)
        {
            Info = info with { Rating = rating };
            _state.Bot = _state.Bot is { } bot ? bot with { Rating = rating } : null;
            if (_bots.TryGetValue(info.Id, out FlipSightBotInfo? listed))
            {
                _bots[info.Id] = listed with { Rating = rating };
            }
        }
    }

    private void End(MatchRun run, string outcome, int? result)
    {
        _runs.Remove(run.Match.Id);
        if (_search is { } search && search.Game.Match == run)
        {
            search.Stop();
        }

        foreach (GameRun game in run.Games)
        {
            game.Ponder = null;
            game.Status = game.Status is { Thinking: true } ? null : game.Status;
            if (game.Engine is { } engine && _engines.Contains(engine))
            {
                _freeEngines.Push(engine);
            }

            game.Engine = null;
        }

        if (_row.Bot == run.Match.Opponent(Info?.Id ?? 0))
        {
            _row.Ended = Now;
        }

        FlipSightMatchView view = View(run, outcome, result);
        _afterLock.Add(() => MatchFinished?.Invoke(view));
    }

    private void CheckBusy()
    {
        bool busy = Busy;
        if (busy != _wasBusy)
        {
            _wasBusy = busy;
            _afterLock.Add(() => PlayingChanged?.Invoke(busy));
        }
    }

    // ---- everything that has no event

    private async Task TickAsync(FlipSightApi api, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            bool leave;
            lock (_lock)
            {
                leave = CanLeave();
                if (Status == FlipSightStatus.Online && !leave)
                {
                    CheckMoves();
                    CheckOutstanding();
                    SendEnvironment(api, stop);
                    ReadRecords(api, stop);
                    ReadPublicMatch(api, stop);
                    foreach (FlipSightMatch match in _state.Matches.Where(m => m.IsPending).ToList())
                    {
                        Decide(match);
                    }

                    ChallengeNext();
                }

                ReadBots(api, stop);
            }

            Raise();
            if (leave)
            {
                _ = Task.Run(() => StopAsync(FlipSightStatus.Disconnected, null), CancellationToken.None);
                return;
            }

            try
            {
                await Task.Delay(_timings.Tick, stop).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>
    /// Whether Stello can go without losing a match. The site pairs the bots that it takes for online, and it still does that
    /// for a while after Stello has gone. So it is told first, and a match that has started by then is played.
    /// </summary>
    private bool CanLeave()
    {
        if (!IsLeaving)
        {
            return false;
        }

        if (Busy)
        {
            _idleSince = null;
            return false;
        }

        // Not before the match is over: it would be unrated.
        _takesNoMatches = true;
        long idle = Now - (_idleSince ??= Now);
        if (idle > ChallengeTimeout.TotalMilliseconds)
        {
            return true;
        }

        if (_challenging || Outstanding is not null || (Info is { } me && _state.Matches.Any(m => m.IsPending && !m.IsHuman && m.BotA == me.Id)))
        {
            // It starts when the other bot accepts.
            return false;
        }

        return _environment is not null && _toldNoMatches
            ? Now - _environmentAt >= _timings.Leave.TotalMilliseconds
            : idle >= _timings.LeaveLimit.TotalMilliseconds;
    }

    private void CheckMoves()
    {
        foreach (GameRun game in _runs.Values.SelectMany(r => r.Games).Where(g => g.Leg.IsActive))
        {
            if (game.Accepted is long since && game.Answered == game.Leg.Revision && Now - since > _timings.Echo.TotalMilliseconds)
            {
                game.Accepted = null;
                _stream?.Resync("a move didn't come back");
            }

            if (game.Leg.Turn != game.Color && !game.IsWaiting && !game.Match.CheckedTimeout
                && ServerNow - game.TurnStartedMs > (game.Leg.ClockOf(game.Leg.Turn) + TimeoutGrace).TotalMilliseconds)
            {
                game.Match.CheckedTimeout = true;
                _stream?.Resync("the opponent's time ran out without an event");
            }
        }
    }

    private void CheckOutstanding()
    {
        if (Outstanding is { } waiting && DateTime.UtcNow - waiting.SentUtc > ChallengeTimeout)
        {
            Note($"{waiting.Name} didn't answer.");
            _resting[waiting.Bot] = Now + (long)RefusedPause.TotalMilliseconds;
            Outstanding = null;
        }
    }

    private void SendEnvironment(FlipSightApi api, CancellationToken stop)
    {
        // Never while a match runs: it would be unrated.
        bool noMatches = _takesNoMatches || _settings.Practice || (!Busy && Now < _settledAt);
        JsonObject environment = CreateEnvironment(_settings, noMatches);
        string text = environment.ToJsonString();
        if (_sendingEnvironment || _environment == text)
        {
            return;
        }

        _sendingEnvironment = true;
        _ = Task.Run(async () =>
        {
            FlipSightReply reply = await api.EnvironmentAsync(environment, stop).ConfigureAwait(false);
            lock (_lock)
            {
                _sendingEnvironment = false;
                if (reply.IsOk)
                {
                    (_environment, _environmentAt, _toldNoMatches) = (text, Now, noMatches);
                    if (reply.Json.Get("bot") is { } bot && FlipSightBotInfo.From(bot) is { } info)
                    {
                        _state.Bot = info;
                        Info = info with { Rating = Info?.Rating ?? info.Rating, IsPaused = Info?.IsPaused ?? false };
                    }
                }
                else if (!reply.IsTransient)
                {
                    // It would be refused again.
                    (_environment, _environmentAt, _toldNoMatches) = (text, Now, noMatches);
                    Note($"The site refused the engine's data, so the bot may be shown as offline: {reply.Error}.", GgsTrafficKind.Error);
                }
            }

            Raise();
        }, stop);
    }

    /// <summary>What the site is told about the engine. It needs the number of threads for both games of a match together.</summary>
    /// <param name="practice">The site makes no automatic matches for the bot, and none of its matches are rated.</param>
    internal static JsonObject CreateEnvironment(FlipSightSettings settings, bool practice)
    {
        int threads = Math.Clamp(settings.Threads, 1, FlipSightSettings.MaxThreads);
        var environment = new JsonObject
        {
            ["engine"] = EngineName,
            ["engine_threads"] = threads,
            ["threads_total"] = threads,
            ["hash_mb"] = (1L << settings.HashBits) * 64 / (1 << 20),
            ["ponder"] = settings.Ponder,
            ["practice"] = practice,
        };
        if (settings.ShowComputer)
        {
            environment["os"] = FlipSightComputer.OperatingSystemName;
            if (FlipSightComputer.Processor is { } processor)
            {
                environment["cpu"] = processor[..Math.Min(120, processor.Length)];
            }
        }

        return environment;
    }

    /// <summary>The records of matches that ended without one, or while Stello wasn't connected.</summary>
    private void WantRecords()
    {
        // People's games get theirs a moment after the end.
        _recordsDue = Now + (long)(_timings.Records.TotalMilliseconds / 2);
        _recordTries = 3;
    }

    private void ReadRecords(FlipSightApi api, CancellationToken stop)
    {
        if (_readingRecords || _recordsDue is not long due || Now < due)
        {
            return;
        }

        _readingRecords = true;
        long since = _results.NewestMs(Info?.Id);
        _ = Task.Run(async () =>
        {
            (IReadOnlyList<string> lines, string? error) = await api.GamesAsync(since, cancellationToken: stop).ConfigureAwait(false);
            IReadOnlyList<FlipSightRecord> added = _results.Add(lines);
            lock (_lock)
            {
                _readingRecords = false;
                if (error is not null)
                {
                    Note($"The game records could not be read: {error}.");
                }
                else if (added.Count > 0)
                {
                    Note($"Read {added.Count} game {(added.Count == 1 ? "record" : "records")}.");
                }

                // A page with nothing new is the last one, unless a record is still to come.
                bool more = error is null && added.Count > 0;
                _recordsDue = more || _recordTries-- > 0 ? Now + (long)_timings.Records.TotalMilliseconds * (error is null ? 1 : 5) : null;
            }

            Raise();
        }, stop);
    }

    /// <summary>The opponent's evaluations are not in the events, but everyone can see them.</summary>
    private void ReadPublicMatch(FlipSightApi api, CancellationToken stop)
    {
        if (_readingMatch || Now - _matchRead < _timings.PublicMatch.TotalMilliseconds)
        {
            return;
        }

        MatchRun? run = _runs.Values.FirstOrDefault(r => !r.Match.IsHuman && r.OpponentMoves > r.OpponentMovesRead);
        if (run is null)
        {
            return;
        }

        _readingMatch = true;
        int moves = run.OpponentMoves;
        _ = Task.Run(async () =>
        {
            FlipSightReply reply = await api.PublicStateAsync(run.Match.Id, stop).ConfigureAwait(false);
            lock (_lock)
            {
                (_readingMatch, _matchRead) = (false, Now);
                // Once for each move: many bots send none.
                run.OpponentMovesRead = moves;
                if (reply.IsOk && reply.Json.Items("matches").Select(FlipSightMatch.From).FirstOrDefault(m => m?.Id == run.Match.Id) is { } seen
                    && _state.AddEvals(seen) && _runs.GetValueOrDefault(seen.Id) == run)
                {
                    run.Update(_state.Match(seen.Id)!, ServerNow);
                }
            }

            Raise();
        }, stop);
    }

    private void ReadBots(FlipSightApi api, CancellationToken stop)
    {
        bool wanted = _wantBots || WatchBots || _settings.Challenges != FlipSightChallenges.None;
        // Until the site has the engine's data, Stello isn't online in the list.
        if (_readingBots || !wanted || _environment is null || (_botsRead != 0 && Now - _botsRead < _timings.BotList.TotalMilliseconds))
        {
            return;
        }

        _readingBots = true;
        _ = Task.Run(async () =>
        {
            FlipSightReply reply = await api.PublicStateAsync(cancellationToken: stop).ConfigureAwait(false);
            lock (_lock)
            {
                (_readingBots, _botsRead) = (false, Now);
                if (reply.IsOk)
                {
                    _wantBots = false;
                    _bots.Clear();
                    foreach (FlipSightBotInfo bot in reply.Json.Items("bots").Select(FlipSightBotInfo.From).OfType<FlipSightBotInfo>())
                    {
                        _bots[bot.Id] = bot;
                    }

                    BotsVersion++;
                    BotsReadUtc = DateTime.UtcNow;
                    if (Info is { } me && _bots.TryGetValue(me.Id, out FlipSightBotInfo? listed))
                    {
                        Info = me with { Rating = listed.Rating ?? me.Rating, IsPaused = listed.IsPaused };
                    }
                }
                else
                {
                    Note($"The list of bots could not be read: {reply.Error}.");
                }
            }

            Raise();
        }, stop);
    }

    // ---- challenges

    private void ChallengeNext()
    {
        if (_settings.Challenges == FlipSightChallenges.None || !IsReady || IsLeaving || Busy || Outstanding is not null || _challenging
            || Now - _lastChallenge < _timings.Challenge.TotalMilliseconds || _state.Matches.Any(m => m.IsPending) || BotsReadUtc is null)
        {
            return;
        }

        if (NextOpponent() is { } bot)
        {
            _lastChallenge = Now;
            _ = Task.Run(async () =>
            {
                if (await ChallengeAsync(bot.Id).ConfigureAwait(false) is { } problem)
                {
                    Say(problem);
                }
            });
        }
    }

    /// <summary>The bot to challenge now: the one that has waited longest, and of the new ones the weakest.</summary>
    internal FlipSightBotInfo? NextOpponent()
    {
        double own = Info?.Rating ?? 0;
        return _bots.Values
            .Where(b => b.Id != Info?.Id && b is { IsOnline: true, PlaysStandard: true, TakesChallenges: true, IsPaused: false, IsBusy: false })
            .Where(b => _settings.Challenges == FlipSightChallenges.BuiltIn ? b.IsBuiltIn : b.Rating > own)
            .Where(b => !_resting.TryGetValue(b.Id, out long until) || Now > until)
            .Where(b => _row.Bot != b.Id || _row.Count < ChallengesInARow || Now - _row.Ended > RowPause.TotalMilliseconds)
            .OrderBy(b => _challenged.GetValueOrDefault(b.Id))
            .ThenBy(b => b.Rating ?? 0)
            .FirstOrDefault();
    }

    /// <summary>The site's answer to a challenge in plain words.</summary>
    internal static string ExplainChallenge(string error) => error switch
    {
        "bot does not accept bot challenges" => "it takes no challenges from bots",
        "both bots must be connected" => "both bots must be online",
        "bot already has an active match" or "bot busy" => "it is playing already",
        "bot challenge repeat limit" => "three challenges in a row are the most; try again 5 minutes after the last match",
        "unsupported game mode" => "it doesn't play standard Othello",
        "target bot not found" => "the site doesn't know this bot any more",
        _ => error,
    };

    public static string ExplainFinish(string reason) => reason switch
    {
        "timeout" => "time ran out",
        "double_timeout" => "time ran out in both games",
        "disconnect" => "connection lost",
        "no_first_move" => "no first move",
        "technical" => "a technical failure on the site",
        "resign" => "resigned",
        _ => reason,
    };

    // ---- the display

    private string NameOf(long bot) => _bots.TryGetValue(bot, out FlipSightBotInfo? info) ? info.Name : bot == 0 ? "a person" : $"bot {bot}";

    private string NameOf(FlipSightMatch match) => NameOf(match.Opponent(Info?.Id ?? 0));

    private FlipSightMatchView View(MatchRun run, string? outcome = null, int? result = null)
    {
        long opponent = run.Match.Opponent(Info?.Id ?? 0);
        double? rating = _bots.GetValueOrDefault(opponent)?.Rating;
        string name = NameOf(opponent);
        return new FlipSightMatchView(
            run.Match.Id,
            name,
            rating,
            run.Match.IsAutomatic,
            run.Match.IsRated && !_settings.Practice,
            run.Match.TimeLimit,
            run.StartedUtc,
            [.. run.Games.Select(g => g.View(Info?.Name ?? EngineName, Info?.Rating, name, rating, ServerNow, outcome is not null))],
            outcome,
            result,
            run.Match.FinishReason);
    }

    private void Note(string text, GgsTrafficKind kind = GgsTrafficKind.Note) => _afterLock.Add(() => Say(text, kind));

    private void Say(string text, GgsTrafficKind kind = GgsTrafficKind.Note) => Traffic?.Invoke(new GgsTraffic(DateTime.UtcNow, kind, text));

    private void RaiseStateChanged() => StateChanged?.Invoke();

    /// <summary>Raises what was collected under the lock, and that the state has changed.</summary>
    private void Raise()
    {
        Action[] actions;
        lock (_lock)
        {
            actions = [.. _afterLock];
            _afterLock.Clear();
        }

        foreach (Action action in actions)
        {
            action();
        }

        RaiseStateChanged();
    }

    /// <summary>A search for a game, thinking or pondering.</summary>
    private sealed class Search(GameRun game, long revision, bool isPonder)
    {
        private long _started;

        public GameRun Game { get; } = game;

        public long Revision { get; } = revision;

        public bool IsPonder { get; } = isPonder;

        public CancellationTokenSource Cancel { get; } = new();

        public CancellationTokenSource MoveNow { get; } = new();

        public bool IsStopped => Cancel.IsCancellationRequested;

        public TimeSpan Elapsed => Stopwatch.GetElapsedTime(_started);

        public void Begin() => _started = Stopwatch.GetTimestamp();

        public void Stop() => Cancel.Cancel();
    }

    private sealed class MatchRun
    {
        public MatchRun(FlipSightMatch match, int participant, IReadOnlyList<FlipSightLeg> legs)
        {
            Match = match;
            Participant = participant;
            Games = [.. legs.Select((leg, i) => new GameRun(this, i, leg, leg.ColorOf(participant)))];
        }

        public FlipSightMatch Match { get; private set; }

        public int Participant { get; }

        public IReadOnlyList<GameRun> Games { get; }

        public DateTime StartedUtc { get; } = DateTime.UtcNow;

        public bool CheckedTimeout { get; set; }

        public int OpponentMoves => Games.Sum(g => g.Leg.History.Count(m => m.Mover != g.Color));

        public int OpponentMovesRead { get; set; }

        public void Update(FlipSightMatch match, double serverNow)
        {
            Match = match;
            bool[] waited = [.. Games.Select(g => g.IsWaiting)];
            foreach (GameRun game in Games)
            {
                if (game.Index < match.Legs.Count)
                {
                    game.Update(match.Legs[game.Index]);
                }
            }

            foreach (GameRun game in Games)
            {
                if (waited[game.Index] && !game.IsWaiting)
                {
                    // No event says that the time runs from now on in this game.
                    game.TurnStartedMs = Math.Max(game.TurnStartedMs, serverNow);
                }
            }
        }
    }

    private sealed class GameRun(MatchRun match, int index, FlipSightLeg leg, Player color)
    {
        private readonly Dictionary<int, double> _seconds = [];

        public MatchRun Match { get; } = match;

        public int Index { get; } = index;

        public FlipSightLeg Leg { get; private set; } = leg;

        public Player Color { get; } = color;

        public IGgsEngine? Engine { get; set; }

        public GgsSearchStatus? Status { get; set; }

        public GgsPonderStatus? Ponder { get; set; }

        /// <summary>The position Stello has a move for.</summary>
        public long Answered { get; set; } = -1;

        /// <summary>The position Stello has pondered, or is pondering.</summary>
        public long Pondered { get; set; } = -1;

        public bool IsSending { get; set; }

        /// <summary>When the site took the last move; its event is still to come.</summary>
        public long? Accepted { get; set; }

        /// <summary>The clock when the last search began, and how long that took.</summary>
        public (TimeSpan Clock, TimeSpan Search)? Spent { get; set; }

        public HashSet<(long Revision, Square Square)> Refused { get; } = [];

        /// <summary>Stello's evaluations by move number: the events don't have them.</summary>
        public Dictionary<int, double?> OwnEvals { get; } = [];

        /// <summary>All evaluations, once the match is over.</summary>
        public IReadOnlyList<double?> RecordEvals { get; set; } = [];

        /// <summary>When the turn started, by the site's clock.</summary>
        public double TurnStartedMs { get; set; } = leg.TurnStartedMs;

        /// <summary>This game is ahead: nobody's time runs until the other one has as many moves.</summary>
        public bool IsWaiting => Leg.IsActive && Match.Games.Any(g => g != this && g.Leg.IsActive && g.Leg.History.Count < Leg.History.Count);

        /// <summary>Stello may play here. After the opponent's pass it is Stello's turn again, but not until the other game has as many moves.</summary>
        public bool IsOurTurn => Leg.IsActive && Leg.Turn == Color && !IsWaiting && Leg.Board.HasLegalMove(Color);

        public void Update(FlipSightLeg leg)
        {
            if (leg.History.Count == Leg.History.Count + 1)
            {
                Player mover = leg.History[^1].Mover;
                _seconds[Leg.History.Count] = Math.Max(0, (Leg.ClockOf(mover) - leg.ClockOf(mover)).TotalSeconds);
            }

            if (leg.Revision != Leg.Revision)
            {
                Accepted = null;
            }

            if (leg.Revision != Leg.Revision || leg.TurnStartedMs != Leg.TurnStartedMs)
            {
                TurnStartedMs = leg.TurnStartedMs;
            }

            Leg = leg;
        }

        public GgsGameView View(string own, double? ownRating, string opponent, double? opponentRating, double serverNow, bool over)
        {
            List<GgsMove> moves = [.. Leg.History.Select((m, i) => new GgsMove(
                m.Move, m.Eval ?? (m.Mover == Color ? OwnEvals.GetValueOrDefault(i) : null) ?? RecordEvals.ElementAtOrDefault(i), _seconds.TryGetValue(i, out double s) ? s : null))];
            Player first = Leg.History.Count > 0 ? Leg.History[0].Mover : Leg.Turn;
            if (Match.Match.Opening is { Count: > 0 } opening)
            {
                moves.InsertRange(0, opening.Select(m => new GgsMove(m, null, null)));
                first = opening.Count % 2 == 0 ? first : first.Opponent();
            }

            var me = new GgsSide(new GgsPlayer(own, ownRating ?? 0), Color, GgsClock.Of(Leg.ClockOf(Color)));
            var other = new GgsSide(new GgsPlayer(opponent, opponentRating ?? 0), Color.Opponent(), GgsClock.Of(Leg.ClockOf(Color.Opponent())));
            bool ended = over || !Leg.IsActive;
            return new GgsGameView(
                $"{Match.Match.Id}.{Index}",
                Type,
                null,
                Color == Player.Black ? [me, other] : [other, me],
                Leg.Board,
                Leg.Turn,
                Color,
                moves,
                moves.Count > 0 ? moves[^1].Move : null,
                DateTime.UtcNow - TimeSpan.FromMilliseconds(Math.Max(0, serverNow - TurnStartedMs)),
                ended,
                Leg.IsActive ? null : Leg.BlackResult,
                Status,
                first,
                Ponder)
            {
                IsClockStopped = IsWaiting,
            };
        }

        private static readonly GgsMatchType Type = new(8, false, false, 0, false, null);
    }

    private sealed class Progress(Action<GgsSearchStatus> report) : IProgress<GgsSearchStatus>
    {
        public void Report(GgsSearchStatus value) => report(value);
    }

    private sealed class PonderProgress(Action<GgsPonderStatus> report) : IProgress<GgsPonderStatus>
    {
        public void Report(GgsPonderStatus value) => report(value);
    }
}
