using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using Stello.Engine;

namespace Stello.Ggs;

public enum GgsStatus
{
    Disconnected,
    Connecting,
    LoggingIn,
    Ready,
    WaitingToReconnect,
}

public enum GgsTrafficKind
{
    Received,
    Sent,
    Note,
    Error,
}

/// <summary>A line for the console: what GGS sent, what Stello sent, or a note from the bot.</summary>
public sealed record GgsTraffic(DateTime Time, GgsTrafficKind Kind, string Text)
{
    /// <summary>A line of the text as written to the log, with the local time and where it came from.</summary>
    public string LogLine(string line)
    {
        string mark = Kind switch
        {
            GgsTrafficKind.Received => "<<",
            GgsTrafficKind.Sent => ">>",
            GgsTrafficKind.Error => "!!",
            _ => "--",
        };
        string time = Time.ToLocalTime().ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
        return $"{time} {mark} {line}";
    }
}

/// <summary>How much <see cref="GgsBot.RefreshPlayers"/> asks for. Opponents without saved data are always asked about.</summary>
public enum GgsPlayersRefresh
{
    /// <summary>Who is online.</summary>
    Opened,

    /// <summary>Who is online, and the server's top list.</summary>
    Start,

    /// <summary>As <see cref="Start"/>, and the current data of everyone online.</summary>
    Full,
}

/// <summary>
/// Plays Othello on GGS with Stello: logs in, sets up the Othello service, accepts the match requests the settings allow,
/// plays every game Stello is in (both games of a synchro match at once) and reports finished games. Follows the
/// behaviour of Edax's GGS client (ggs.c) and the GGS server source. Thread-safe; events are raised on worker threads.
/// </summary>
public sealed partial class GgsBot : IAsyncDisposable
{
    private static readonly TimeSpan[] ReconnectDelays =
        [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60)];

    private static readonly TimeSpan PendingAcceptTimeout = TimeSpan.FromSeconds(20);

    // Since the last answer: a full refresh can bring 50 or more of them.
    private static readonly TimeSpan PlayersTimeout = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan FetchTimeout = TimeSpan.FromSeconds(3);

    private static readonly TimeSpan DetailsTimeout = TimeSpan.FromSeconds(5);

    /// <summary>How long GGS may take to send an archived match.</summary>
    private static readonly TimeSpan LookTimeout = TimeSpan.FromSeconds(8);

    // GGS answers a tell at once; an error that comes later is about something else.
    private static readonly TimeSpan UndeliveredTimeout = TimeSpan.FromSeconds(10);

    // While Stello takes part in a tournament: a missed message must not keep it from taking other games afterwards.
    private static readonly TimeSpan TournamentCheckInterval = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan InvitationTimeout = TimeSpan.FromSeconds(20);

    private const int LoginsPerFinger = 20;

    private const int TopPlayers = 40;

    private readonly Func<IGgsConnection> _connectionFactory;
    private readonly Func<int, IGgsEngine> _engineFactory;
    private readonly TimeProvider _time;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, GgsGame> _games = [];
    private readonly Dictionary<string, GgsRequestMessage> _requests = [];
    private readonly IGgsEngine?[] _engines = new IGgsEngine?[2];

    private GgsSettings _settings;
    private IGgsConnection? _connection;
    private Channel<string>? _outbox;
    private ITimer? _keepAlive;
    private ITimer? _reconnect;
    private int _reconnectAttempt;
    private bool _userDisconnected;
    private bool _passwordSent;
    private bool _wasLoggedIn;
    private GgsMatchMessage? _match;

    // The clock settings of the request the current match came from, by player (a join at move 0 shows running clocks).
    private Dictionary<string, GgsClock>? _matchClocks;
    private (string Id, long Ticks)? _pendingAccept;
    private GgsRatingUpdateMessage? _ratingUpdate;

    // Events to raise when the lock is released.
    private readonly List<Action> _afterLock = [];

    // The adjourned games, and whether the user adjourned one in this session: it is then not continued automatically.
    private IReadOnlyList<GgsStoredGame> _adjourned = [];
    private bool _adjournedByHand;

    // The last request to a named player the server has not answered yet, and the refused one whose opponent's decline
    // formula was asked for (finger).
    private GgsAsk? _ask;
    private GgsAsk? _refusedAsk;

    // The player list: the known opponents, Stello's own data, who is online (null = not known), and what the running
    // refresh and single fetches still wait for.
    private readonly GgsPlayerStore _players;
    private readonly GgsDescriptionReader _descriptionReader = new();
    private readonly HashSet<string> _awaitedFingers = [];
    private readonly HashSet<string> _awaitedDescriptions = [];
    private readonly List<PlayerFetch> _fetches = [];
    private readonly List<DetailsFetch> _detailsFetches = [];

    // Only the first one has been asked for: the answers don't say which match they are.
    private readonly Queue<GameFetch> _gameFetches = [];
    private GgsSavedPlayer? _own;
    private Dictionary<string, GgsWhoEntry>? _online;
    private GgsPlayersRefresh? _refresh;
    private bool _awaitingWho;
    private bool _awaitingTop;
    private ITimer? _playersTimeout;
    private int _playersVersion;

    // The conversations, and the messages sent a moment ago, which GGS may still refuse.
    private readonly GgsChatStore _chat;
    private readonly List<(string Target, long Ticks)> _sentChat = [];

    // The tournaments, the ones the user has opened (their schedule and ranking are kept up to date), and the live one
    // Stello is in. That one is remembered over a lost connection: its games go on without Stello.
    private readonly GgsTournamentList _tournaments = new();
    private readonly HashSet<int> _openedTournaments = [];
    private int? _tournament;
    private long _tournamentsAsked;
    private int _tournamentsVersion;
    private int _askedTournament;
    private (int Id, string From, long Ticks)? _invitation;

    // GGS said the login is not registered, so every game it asks for is unrated.
    private bool _unregistered;
    private string? _learningStatus;
    private long _lastProgressTicks;

    /// <param name="players">The known opponents; null starts with none and keeps them in memory only.</param>
    /// <param name="chat">The conversations of the login; null starts with none and keeps them in memory only.</param>
    public GgsBot(
        GgsSettings settings,
        Func<IGgsConnection> connectionFactory,
        Func<int, IGgsEngine> engineFactory,
        TimeProvider? time = null,
        GgsPlayerStore? players = null,
        GgsChatStore? chat = null)
    {
        _players = players ?? new GgsPlayerStore();
        _chat = chat ?? new GgsChatStore();
        _settings = settings.Clone();
        _connectionFactory = connectionFactory;
        _engineFactory = engineFactory;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>A line for the console.</summary>
    public event Action<GgsTraffic>? Traffic;

    /// <summary>Runs a search; tests run it inline to replay sessions deterministically.</summary>
    internal Func<Action, Task> ThinkRunner { get; set; } = action => Task.Run(action);

    /// <summary>The status, games or requests changed (throttled while searching).</summary>
    public event Action? StateChanged;

    /// <summary>A game Stello played has ended (raised once per game; both games of a synchro match).</summary>
    public event Action<GgsGameRecord>? GameFinished;

    /// <summary>A match has ended, after <see cref="GameFinished"/> for its games. Not raised for one that GGS keeps as adjourned.</summary>
    public event Action<GgsMatchResult, IReadOnlyList<GgsGameRecord>>? MatchFinished;

    /// <summary>The server's list of a player's latest rated matches arrived (Stello's own after every login).</summary>
    public event Action<GgsHistoryMessage>? HistoryReceived;

    /// <summary><see cref="IsBusy"/> has changed: a match started or ended, or Stello joined or finished a tournament.</summary>
    public event Action<bool>? BusyChanged;

    public GgsStatus Status { get; private set; }

    public string Login => _settings.Login;

    public GgsSettings Settings
    {
        get
        {
            lock (_lock)
            {
                return _settings.Clone();
            }
        }
    }

    /// <summary>The match Stello plays, if any.</summary>
    public GgsMatchMessage? CurrentMatch
    {
        get
        {
            lock (_lock)
            {
                return _match;
            }
        }
    }

    public IReadOnlyList<GgsGameView> Games
    {
        get
        {
            lock (_lock)
            {
                return [.. _games.Values.OrderBy(g => g.Id, StringComparer.Ordinal).Select(g => g.View(_settings.Login))];
            }
        }
    }

    /// <summary>Open match requests to or from Stello (and global ones).</summary>
    public IReadOnlyList<GgsRequestMessage> Requests
    {
        get
        {
            lock (_lock)
            {
                return [.. _requests.Values];
            }
        }
    }

    /// <summary>Stello's adjourned games, as of the login, the last rated match or <see cref="RefreshAdjourned"/>.</summary>
    public IReadOnlyList<GgsStoredGame> Adjourned
    {
        get
        {
            lock (_lock)
            {
                return _adjourned;
            }
        }
    }

    /// <summary>Stello itself, once its data has arrived, and every known opponent, online or not.</summary>
    public IReadOnlyList<GgsPlayerInfo> Players
    {
        get
        {
            lock (_lock)
            {
                IEnumerable<GgsPlayerInfo> others = _players.Players.Where(p => p.Login != _settings.Login).Select(PlayerInfo);
                return OwnInfo is { } own ? [own, .. others] : [.. others];
            }
        }
    }

    /// <summary>Stello's own ratings, or null until they have arrived.</summary>
    public IReadOnlyDictionary<string, GgsRating>? OwnRatings
    {
        get
        {
            lock (_lock)
            {
                return Own is { Fetched: not null } own ? own.Ratings : null;
            }
        }
    }

    /// <summary>Changes whenever <see cref="Players"/> does.</summary>
    public int PlayersVersion
    {
        get
        {
            lock (_lock)
            {
                return _playersVersion + _players.Version;
            }
        }
    }

    /// <summary>When the last refresh in this session ended.</summary>
    public DateTime? PlayersUpdated { get; private set; }

    public bool IsRefreshingPlayers
    {
        get
        {
            lock (_lock)
            {
                return _refresh is not null;
            }
        }
    }

    /// <summary>False once GGS has said that the login is not registered: it can then only play unrated games.</summary>
    public bool IsRegistered
    {
        get
        {
            lock (_lock)
            {
                return !_unregistered;
            }
        }
    }

    /// <summary>The tournaments of GGS's tournament director, the newest first.</summary>
    public IReadOnlyList<GgsTournament> Tournaments
    {
        get
        {
            lock (_lock)
            {
                return _tournaments.Tournaments;
            }
        }
    }

    /// <summary>Changes whenever <see cref="Tournaments"/> may have.</summary>
    public int TournamentsVersion
    {
        get
        {
            lock (_lock)
            {
                return _tournamentsVersion;
            }
        }
    }

    /// <summary>When the list of tournaments last arrived; null before that.</summary>
    public DateTime? TournamentsUpdated { get; private set; }

    /// <summary>The director program is not on GGS at the moment.</summary>
    public bool IsDirectorMissing { get; private set; }

    /// <summary>Why the last attempt to join or leave a tournament failed, and which one it was.</summary>
    public (int Id, string Text)? TournamentProblem { get; private set; }

    /// <summary>
    /// The tournament Stello takes part in, from joining until it is over. The bot takes no other games in that time.
    /// </summary>
    public int? CurrentTournament
    {
        get
        {
            lock (_lock)
            {
                return _tournament;
            }
        }
    }

    /// <summary>
    /// Finished games that will be learned into the book: from the end of their match the bot takes no new games
    /// (<c>open 0</c>, no auto-accept, no stored games, no Accept or Seek) until <see cref="SetLearningStatus"/>(null).
    /// </summary>
    public Predicate<GgsGameRecord>? HoldsForLearning { get; set; }

    /// <summary>What the book learning that holds new games back is doing, or null when Stello takes games.</summary>
    public string? LearningStatus
    {
        get
        {
            lock (_lock)
            {
                return _learningStatus;
            }
        }
    }

    /// <summary>
    /// Book learning reports its progress (Stello takes no new games), or that the updated book is in use (null:
    /// Stello takes games again and considers the requests that are still open).
    /// </summary>
    public void SetLearningStatus(string? status)
    {
        lock (_lock)
        {
            bool wasHolding = _learningStatus is not null;
            _learningStatus = status;
            if (status is null && wasHolding)
            {
                Note(_tournament is null ? "The opening book is updated; Stello takes new games again." : "The opening book is updated.");
                TakeGamesAgain();
            }
            else if (status is not null && !wasHolding && Status == GgsStatus.Ready)
            {
                Enqueue("tell /os open 0");
            }
        }

        RaiseStateChanged();
    }

    public bool IsPlaying
    {
        get
        {
            lock (_lock)
            {
                return _match is not null;
            }
        }
    }

    /// <summary>Stello plays a match or takes part in a tournament, where the next match can start at any time.</summary>
    public bool IsBusy
    {
        get
        {
            lock (_lock)
            {
                return Busy;
            }
        }
    }

    private bool Busy => _match is not null || _tournament is not null;

    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            if (Status is GgsStatus.Connecting or GgsStatus.LoggingIn or GgsStatus.Ready)
            {
                return;
            }

            _userDisconnected = false;
            _wasLoggedIn = false;
            _reconnect?.Dispose();
            _reconnect = null;
        }

        await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DisconnectAsync()
    {
        IGgsConnection? connection;
        lock (_lock)
        {
            _userDisconnected = true;
            _reconnect?.Dispose();
            _reconnect = null;
            connection = _connection;
            if (connection is not null && Status == GgsStatus.Ready)
            {
                Enqueue("quit");
            }
        }

        // While waiting to reconnect there is no connection that could tell that it is closed.
        if (connection is null)
        {
            LeaveTournament();
        }

        if (connection is not null)
        {
            // Give the outbox a moment to send "quit".
            await Task.Delay(TimeSpan.FromMilliseconds(300)).ConfigureAwait(false);
            await CloseConnectionAsync(connection).ConfigureAwait(false);
        }

        lock (_lock)
        {
            Status = GgsStatus.Disconnected;
        }

        RaiseStateChanged();
    }

    /// <summary>Changes the settings; the Othello service options are sent again if they changed.</summary>
    public void UpdateSettings(GgsSettings settings)
    {
        lock (_lock)
        {
            GgsSettings old = _settings;
            _settings = settings.Clone();
            if (Status != GgsStatus.Disconnected)
            {
                // The session keeps the login it connected with.
                _settings.Login = old.Login;
                _settings.Password = old.Password;
            }
            if (Status == GgsStatus.Ready
                && (old.Open != settings.Open || old.AcceptGlobalRequests != settings.AcceptGlobalRequests || old.AcceptRated != settings.AcceptRated
                    || old.DeclineFormula != settings.DeclineFormula))
            {
                SendServiceSetup();
            }

            if (Status == GgsStatus.Ready && old.PublicChat != settings.PublicChat)
            {
                SendChannelSetup();
            }

            if (!_settings.Ponder)
            {
                foreach (GgsGame game in _games.Values)
                {
                    StopPondering(game);
                }
            }
        }

        RaiseStateChanged();
    }

    /// <summary>
    /// Sends a message to a player or a channel; it is added to the conversation. False when it wasn't sent: Stello is not
    /// logged in, or GGS can't carry the text (<see cref="GgsChat.Check"/>).
    /// </summary>
    public bool SendChat(string target, string text)
    {
        lock (_lock)
        {
            text = text.Trim();
            if (Status != GgsStatus.Ready || text.Length == 0 || !GgsChat.IsTarget(target) || GgsChat.Check(text) is not null)
            {
                return false;
            }

            Tell(target, text);
        }

        RaiseStateChanged();
        return true;
    }

    /// <summary>Sends a line typed in the console as it is.</summary>
    public void SendCommand(string line)
    {
        bool typed = false;
        lock (_lock)
        {
            if (line.Length > 0 && _connection is not null)
            {
                TrackAsk(line);
                Enqueue(line);
                if (Status == GgsStatus.Ready && GgsChat.ParseTell(line) is { } tell)
                {
                    foreach (string target in tell.Targets)
                    {
                        AddSentChat(target, tell.Text, automatic: false);
                    }

                    typed = true;
                }
            }
        }

        if (typed)
        {
            RaiseStateChanged();
        }
    }

    public void AcceptRequest(string requestId)
    {
        lock (_lock)
        {
            if (RefuseNewGame())
            {
                return;
            }

            if (_requests.TryGetValue(requestId, out GgsRequestMessage? request) && GgsAcceptPolicy.CheckType(request.Type) is { } reason)
            {
                Note($"Not accepted: {request.Type} is a game Stello can't play ({reason}).", GgsTrafficKind.Error);
                return;
            }

            _ask = null;
            Enqueue($"tell /os accept {requestId}");
            _pendingAccept = (requestId, _time.GetTimestamp());
        }
    }

    public void DeclineRequest(string requestId)
    {
        lock (_lock)
        {
            Enqueue($"tell /os decline {requestId}");
        }
    }

    /// <summary>Asks for a match: with a player, or globally when <paramref name="opponent"/> is empty.</summary>
    public void Seek(string type, string clock, string? opponent)
    {
        lock (_lock)
        {
            if (RefuseNewGame())
            {
                return;
            }

            if (!GgsMatchType.TryParse(type, out GgsMatchType parsed))
            {
                Note($"Seek: '{type}' is not a game type (e.g. 8, s8, 8k, s8r20).", GgsTrafficKind.Error);
                return;
            }

            if (GgsAcceptPolicy.CheckType(parsed) is { } reason)
            {
                Note($"Seek: {parsed} is a game Stello can't play ({reason}).", GgsTrafficKind.Error);
                return;
            }

            string target = string.IsNullOrWhiteSpace(opponent) ? "" : " " + opponent.Trim();
            string line = $"tell /os ask {type.Trim()} {clock.Trim()}{target}";
            TrackAsk(line);
            Enqueue(line);
        }
    }

    /// <summary>
    /// Challenges a player. Whether a game is rated is a setting of the login, fixed for a request when the server reads
    /// it, so it is switched just for this request if it differs from the settings.
    /// </summary>
    public void Challenge(GgsAsk ask)
    {
        lock (_lock)
        {
            if (Status != GgsStatus.Ready || RefuseNewGame())
            {
                return;
            }

            if (_match is not null)
            {
                Note("Stello is playing; challenge again when the match has ended.", GgsTrafficKind.Error);
                return;
            }

            if (GgsAcceptPolicy.CheckType(ask.Type) is { } reason)
            {
                Note($"Challenge: {ask.Type} is a game Stello can't play ({reason}).", GgsTrafficKind.Error);
                return;
            }

            bool rated = ask.Rated && !_unregistered;
            bool switchRated = !_unregistered && rated != _settings.AcceptRated;
            if (switchRated)
            {
                Enqueue($"tell /os rated {(rated ? '+' : '-')}");
            }

            string clocks = ask.OpponentClock == ask.AskerClock ? $"{ask.AskerClock}" : $"{ask.AskerClock} {ask.OpponentClock}";
            _ask = ask with { Rated = rated };
            Enqueue($"tell /os ask {ask.Type} {clocks} {ask.Opponent}");
            if (switchRated)
            {
                Enqueue($"tell /os rated {(_settings.AcceptRated ? '+' : '-')}");
            }
        }
    }

    /// <summary>
    /// Asks who is online and, depending on <paramref name="kind"/>, for more opponents and their data;
    /// <see cref="Players"/> is up to date when <see cref="IsRefreshingPlayers"/> is false again.
    /// </summary>
    public void RefreshPlayers(GgsPlayersRefresh kind)
    {
        lock (_lock)
        {
            if (Status != GgsStatus.Ready || _refresh is not null)
            {
                return;
            }

            _refresh = kind;
            _awaitingWho = true;
            _playersTimeout?.Dispose();
            _playersTimeout = _time.CreateTimer(_ => OnPlayersTimeout(), null, PlayersTimeout, Timeout.InfiniteTimeSpan);
            Enqueue("tell /os who 8 a");
            if (kind != GgsPlayersRefresh.Opened)
            {
                _awaitingTop = true;
                Enqueue($"tell /os top 8 {TopPlayers}");
            }
        }

        RaiseStateChanged();
    }

    /// <summary>
    /// Asks for the current settings and ratings of one player and of Stello, before a challenge. False when GGS did not
    /// send them within 3 seconds, or does not know the player.
    /// </summary>
    public Task<bool> FetchPlayerAsync(string login)
    {
        lock (_lock)
        {
            if (Status != GgsStatus.Ready)
            {
                return Task.FromResult(false);
            }

            var fetch = new PlayerFetch(login, [login, _settings.Login]);
            _fetches.Add(fetch);
            fetch.Timeout = _time.CreateTimer(_ => EndFetch(fetch, false), null, FetchTimeout, Timeout.InfiniteTimeSpan);
            Enqueue($"tell /os finger {string.Join(' ', fetch.Awaited)}");
            return fetch.Done.Task;
        }
    }

    /// <summary>
    /// Asks for all GGS knows about a player: the latest rated matches, the Othello settings and ratings, and the profile. Gives
    /// what has arrived after 5 seconds.
    /// </summary>
    public Task<GgsPlayerDetails> FetchDetailsAsync(string login)
    {
        lock (_lock)
        {
            if (Status != GgsStatus.Ready || !GgsChat.IsTarget(login))
            {
                return Task.FromResult(new GgsPlayerDetails(login));
            }

            var fetch = new DetailsFetch(login);
            _detailsFetches.Add(fetch);
            fetch.Timeout = _time.CreateTimer(_ => EndDetails(fetch, complete: false), null, DetailsTimeout, Timeout.InfiniteTimeSpan);
            Enqueue($"tell /os history {login}");
            Enqueue($"tell /os finger {login}");
            Enqueue($"finger {login}");
            return fetch.Done.Task;
        }
    }

    /// <summary>Gets a rated match from GGS's archive.</summary>
    /// <param name="archiveId">Its number, e.g. <c>.93715</c>.</param>
    public Task<GgsReplay> FetchGameAsync(string archiveId, string player, string opponent)
    {
        lock (_lock)
        {
            if (Status != GgsStatus.Ready)
            {
                return Task.FromResult(GgsReplay.Fail("This match has to be fetched from GGS. Connect to GGS first."));
            }

            var fetch = new GameFetch(archiveId, player, opponent);
            _gameFetches.Enqueue(fetch);
            if (_gameFetches.Count == 1)
            {
                AskForGame(fetch);
            }

            return fetch.Done.Task;
        }
    }

    private void AskForGame(GameFetch fetch)
    {
        fetch.Timeout = _time.CreateTimer(_ => EndGameFetch(fetch, GgsReplay.Fail("GGS did not send the match.")), null, LookTimeout, Timeout.InfiniteTimeSpan);
        Enqueue($"tell /os look {fetch.ArchiveId}");
    }

    private void EndGameFetch(GameFetch fetch, GgsReplay replay)
    {
        lock (_lock)
        {
            if (!_gameFetches.TryPeek(out GameFetch? first) || first != fetch)
            {
                return;
            }

            fetch.Timeout?.Dispose();
            _gameFetches.Dequeue();
            fetch.Done.TrySetResult(replay);
            if (_gameFetches.TryPeek(out GameFetch? next))
            {
                AskForGame(next);
            }
        }
    }

    private void HandleLook(string text)
    {
        if (!_gameFetches.TryPeek(out GameFetch? fetch))
        {
            return;
        }

        GgsReplay replay = GgsReplay.Read(text);
        // The late answer to an earlier request, or to one from the console.
        if (replay.Games.Count == 0 || replay.Games.All(g =>
            (g.Black.Name == fetch.Player && g.White.Name == fetch.Opponent) || (g.Black.Name == fetch.Opponent && g.White.Name == fetch.Player)))
        {
            EndGameFetch(fetch, replay);
        }
    }

    /// <summary>Adjourns Stello's match. GGS keeps a rated match for later; an unrated one just ends without a result.</summary>
    public void Adjourn()
    {
        lock (_lock)
        {
            if (Status != GgsStatus.Ready || _match is not { } match)
            {
                return;
            }

            if (match.IsTournament)
            {
                Note("Tournament games can't be adjourned.", GgsTrafficKind.Error);
                return;
            }

            _adjournedByHand = true;
            Enqueue($"tell /os break {match.Id}");
        }
    }

    /// <summary>Gives up Stello's match (both games of a synchro match).</summary>
    public void Resign()
    {
        lock (_lock)
        {
            if (Status == GgsStatus.Ready && _match is { } match)
            {
                Enqueue($"tell /os resign {match.Id}");
            }
        }
    }

    /// <summary>Asks the opponent to continue an adjourned game; both must be online and take requests.</summary>
    public void Resume(string id)
    {
        lock (_lock)
        {
            if (Status != GgsStatus.Ready || RefuseNewGame())
            {
                return;
            }

            if (_match is not null)
            {
                Note("Stello is playing; resume the game when the match has ended.", GgsTrafficKind.Error);
                return;
            }

            _ask = null;
            Enqueue($"tell /os ask {id}");
        }
    }

    public void RefreshAdjourned()
    {
        lock (_lock)
        {
            if (Status == GgsStatus.Ready)
            {
                Enqueue("tell /os stored");
            }
        }
    }

    /// <summary>Asks the tournament director for its list and for the details of those that are announced or running.</summary>
    public void RefreshTournaments()
    {
        lock (_lock)
        {
            if (Status == GgsStatus.Ready)
            {
                AskForTournaments();
            }
        }
    }

    /// <summary>Asks for all about a tournament, and from now on keeps its schedule and ranking up to date.</summary>
    public void OpenTournament(int id)
    {
        lock (_lock)
        {
            _openedTournaments.Add(id);
            if (Status != GgsStatus.Ready || _tournaments.Find(id) is not { } tournament)
            {
                return;
            }

            Enqueue($"tell /td finger {id}");
            // Before the start the director answers these with an error.
            if (tournament.HasStarted)
            {
                Enqueue($"tell /td rankings {id}");
                Enqueue($"tell /td st {id}");
            }
        }
    }

    /// <summary>Asks how far the matches of the round being played are.</summary>
    public void RefreshRound(int id)
    {
        lock (_lock)
        {
            if (Status == GgsStatus.Ready && _tournaments.Find(id) is { State: GgsTournamentState.Running } tournament)
            {
                Enqueue($"tell /td sr {id} {tournament.CurrentRound}");
            }
        }
    }

    /// <summary>Why Stello can't join a tournament now, as a sentence, or null.</summary>
    public string? CheckJoin(GgsTournament tournament)
    {
        lock (_lock)
        {
            return Status != GgsStatus.Ready
                ? "Stello is not logged in."
                : _tournament is { } other && other != tournament.Id
                    ? $"Stello already takes part in tournament {other}."
                    : GgsTournamentList.CheckJoin(tournament, !_unregistered);
        }
    }

    /// <summary>Joins a tournament. The director's answer changes <see cref="Tournaments"/> or <see cref="TournamentProblem"/>.</summary>
    public void JoinTournament(int id)
    {
        lock (_lock)
        {
            if (Status != GgsStatus.Ready || _tournaments.Find(id) is not { } tournament)
            {
                return;
            }

            if (CheckJoin(tournament) is { } reason)
            {
                TournamentFailed(id, $"Not joining tournament {id}: {reason}");
            }
            else
            {
                _askedTournament = id;
                TournamentProblem = null;
                Enqueue($"tell /td join {id}");
            }
        }

        RaiseStateChanged();
    }

    /// <summary>Leaves a tournament: possible before it starts, and in a Swiss tournament also later.</summary>
    public void WithdrawTournament(int id)
    {
        lock (_lock)
        {
            if (Status != GgsStatus.Ready)
            {
                return;
            }

            _askedTournament = id;
            TournamentProblem = null;
            Enqueue($"tell /td withdraw {id}");
        }

        RaiseStateChanged();
    }

    /// <summary>Ends the running searches now; Stello plays the best moves found so far.</summary>
    public void MoveNow()
    {
        lock (_lock)
        {
            foreach (GgsGame game in _games.Values)
            {
                game.Thinking?.MoveNow.Cancel();
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        IGgsConnection? connection;
        lock (_lock)
        {
            _userDisconnected = true;
            _reconnect?.Dispose();
            _keepAlive?.Dispose();
            _playersTimeout?.Dispose();
            EndFetches();
            _players.Save();
            connection = _connection;
            CancelAllThinking();
        }

        if (connection is not null)
        {
            await CloseConnectionAsync(connection).ConfigureAwait(false);
        }

        foreach (IGgsEngine? engine in _engines)
        {
            engine?.Dispose();
        }
    }

    // ---- connection -------------------------------------------------------------------------------------------

    private async Task OpenConnectionAsync(CancellationToken cancellationToken)
    {
        IGgsConnection connection = _connectionFactory();
        var outbox = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });
        string host, login;
        int port;
        lock (_lock)
        {
            host = _settings.Host;
            port = _settings.Port;
            login = _settings.Login;
            _connection = connection;
            _outbox = outbox;
            _passwordSent = false;
            Status = GgsStatus.Connecting;
        }

        RaiseStateChanged();
        Note($"Connecting to {host}:{port} as {login}…");
        connection.MessageReceived += message => OnMessage(connection, message);
        connection.Closed += failure => OnClosed(connection, failure);
        try
        {
            await connection.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            Note($"Could not connect: {ex.Message}", GgsTrafficKind.Error);
            OnClosed(connection, ex);
            return;
        }

        lock (_lock)
        {
            if (_connection == connection && Status == GgsStatus.Connecting)
            {
                Status = GgsStatus.LoggingIn;
            }
        }

        RaiseStateChanged();
        _ = Task.Run(() => PumpOutboxAsync(connection, outbox));
    }

    private async Task PumpOutboxAsync(IGgsConnection connection, Channel<string> outbox)
    {
        try
        {
            await foreach (string line in outbox.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                await connection.SendLineAsync(line).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            Note($"Send failed: {ex.Message}", GgsTrafficKind.Error);
        }
    }

    private static async Task CloseConnectionAsync(IGgsConnection connection)
    {
        try
        {
            await connection.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Closing anyway.
        }
    }

    private void OnClosed(IGgsConnection connection, Exception? failure)
    {
        bool reconnect, wasBusy, busy;
        Action[] afterLock;
        lock (_lock)
        {
            if (_connection != connection)
            {
                return;
            }

            wasBusy = Busy;
            if (_match is { Rated: false } lost)
            {
                // GGS ends an unrated match when a player leaves; Stello no longer hears about it.
                AddResult(lost with { Started = false, LeftBy = _settings.Login }, [.. MatchGames(lost.Id)], []);
            }

            afterLock = TakeAfterLock();
            _connection = null;
            _outbox?.Writer.TryComplete();
            _outbox = null;
            _keepAlive?.Dispose();
            _keepAlive = null;
            CancelAllThinking();
            _games.Clear();
            _requests.Clear();
            _match = null;
            _matchClocks = null;
            _pendingAccept = null;
            _ask = null;
            _refusedAsk = null;
            _sentChat.Clear();
            _playersTimeout?.Dispose();
            _playersTimeout = null;
            ClearRefresh();
            EndFetches();
            _players.Save();
            _online = null;
            _adjourned = [];
            PlayersUpdated = null;
            _playersVersion++;
            _invitation = null;
            _tournamentsVersion++;
            // Reconnect only a session that was logged in (not a wrong host, port or password).
            reconnect = !_userDisconnected && _settings.AutoReconnect && _wasLoggedIn;
            if (reconnect)
            {
                TimeSpan delay = ReconnectDelays[Math.Min(_reconnectAttempt, ReconnectDelays.Length - 1)];
                _reconnectAttempt++;
                Status = GgsStatus.WaitingToReconnect;
                _reconnect?.Dispose();
                _reconnect = _time.CreateTimer(_ => _ = ReconnectAsync(), null, delay, Timeout.InfiniteTimeSpan);
                Note($"Connection closed{(failure is null ? "" : ": " + failure.Message)}; reconnecting in {delay.TotalSeconds:0} s.", GgsTrafficKind.Error);
            }
            else
            {
                Status = GgsStatus.Disconnected;
                _tournament = null;
                Note(failure is null ? "Disconnected." : $"Disconnected: {failure.Message}", failure is null ? GgsTrafficKind.Note : GgsTrafficKind.Error);
            }

            busy = Busy;
        }

        _ = CloseConnectionAsync(connection);
        foreach (Action raise in afterLock)
        {
            raise();
        }

        if (busy != wasBusy)
        {
            BusyChanged?.Invoke(busy);
        }

        RaiseStateChanged();
    }

    private async Task ReconnectAsync()
    {
        lock (_lock)
        {
            if (_userDisconnected || Status != GgsStatus.WaitingToReconnect)
            {
                return;
            }
        }

        await OpenConnectionAsync(CancellationToken.None).ConfigureAwait(false);
    }

    private void Enqueue(string line)
    {
        if (_outbox is null)
        {
            return;
        }

        _outbox.Writer.TryWrite(line);
        bool secret = _passwordSent && line == _settings.Password && Status == GgsStatus.LoggingIn;
        // "passw <new> <old>", typed in the console, changes the password.
        RaiseTraffic(GgsTrafficKind.Sent, secret ? "********" : PasswordCommandRegex().Replace(line, "$1 ********"));
    }

    private void Note(string text, GgsTrafficKind kind = GgsTrafficKind.Note) => RaiseTraffic(kind, text);

    private void RaiseTraffic(GgsTrafficKind kind, string text) => Traffic?.Invoke(new GgsTraffic(_time.GetUtcNow().UtcDateTime, kind, text));

    private void RaiseStateChanged() => StateChanged?.Invoke();

    // ---- messages ---------------------------------------------------------------------------------------------

    private void OnMessage(IGgsConnection connection, GgsMessage message)
    {
        RaiseTraffic(GgsTrafficKind.Received, message.ToString());
        var finished = new List<GgsGameRecord>();
        bool changed, wasBusy, busy;
        Action[] afterLock;
        lock (_lock)
        {
            if (_connection != connection)
            {
                return;
            }

            wasBusy = Busy;
            changed = Handle(message, finished);
            if (_refresh is null)
            {
                _players.Save();
            }

            busy = Busy;
            afterLock = TakeAfterLock();
        }

        foreach (GgsGameRecord record in finished)
        {
            GameFinished?.Invoke(record);
        }

        foreach (Action raise in afterLock)
        {
            raise();
        }

        if (busy != wasBusy)
        {
            BusyChanged?.Invoke(busy);
        }

        if (changed || finished.Count > 0)
        {
            RaiseStateChanged();
        }
    }

    private Action[] TakeAfterLock()
    {
        Action[] actions = [.. _afterLock];
        _afterLock.Clear();
        return actions;
    }

    private bool Handle(GgsMessage message, List<GgsGameRecord> finished)
    {
        object? parsed = GgsParser.Parse(message);
        bool described = false;
        if (_descriptionReader.Add(message.Header) is { } description)
        {
            UpdatePlayer(description.Login, p => p with { Name = description.Name, Info = description.Info });
            UpdateDetails(description.Login, d => d with { Profile = description });
            _awaitedDescriptions.Remove(description.Login);
            ContinueRefresh();
            described = true;
        }

        switch (parsed)
        {
            case GgsPrompt.Login:
                Enqueue(_settings.Login);
                return false;

            case GgsPrompt.Password:
                _passwordSent = true;
                Enqueue(_settings.Password);
                return false;

            case GgsPrompt.Ready when Status == GgsStatus.LoggingIn && _passwordSent:
                OnLoggedIn();
                return true;

            case GgsErrorMessage error when Status == GgsStatus.LoggingIn && _passwordSent:
                Note($"Login failed: {error.Text}", GgsTrafficKind.Error);
                _userDisconnected = true;
                _ = Task.Run(DisconnectAsync);
                return true;

            case GgsPrompt.OthelloOn when Status == GgsStatus.Ready:
                SendServiceSetup();
                return false;

            case GgsBoardMessage board:
                return HandleBoard(board, finished);

            case GgsMatchMessage match:
                return HandleMatch(match, finished);

            case GgsRequestMessage request:
                return HandleRequest(request);

            case GgsGameEndMessage end:
                return HandleGameEnd(end);

            case GgsDirectorMessage director when Status == GgsStatus.Ready:
                HandleDirector(director);
                return true;

            case GgsUndeliveredMessage { Target: GgsTournamentList.Director } when Status == GgsStatus.Ready:
                IsDirectorMissing = true;
                _tournaments.Interrupt();
                UpdateTournament();
                return true;

            case GgsChatMessage chat when Status == GgsStatus.Ready:
                _chat.Add(new GgsChatLine(_time.GetUtcNow().UtcDateTime, chat.Channel ?? chat.From, chat.From, chat.Text));
                if (chat.Channel is null)
                {
                    HandleInvitation(chat);
                }

                return true;

            case GgsUndeliveredMessage undelivered:
                return HandleUndelivered(undelivered);

            case GgsStoredMessage stored when stored.Login == _settings.Login:
                HandleStored(stored);
                return true;

            case GgsHistoryMessage history:
                _afterLock.Add(() => HistoryReceived?.Invoke(history));
                UpdateDetails(history.Login, d => d with { History = history });
                return true;

            case GgsRatingUpdateMessage update:
                _ratingUpdate = update;
                return false;

            case GgsTimeoutMessage timeout:
                return HandleTimeout(timeout);

            case GgsWhoMessage who when _awaitingWho:
                HandleWho(who);
                return true;

            case GgsTopMessage top when _awaitingTop:
                HandleTop(top);
                return true;

            case GgsNotFoundMessage missing:
                HandleNotFound(missing);
                return true;

            case GgsFingerMessage finger:
                HandleFinger(finger);
                return true;

            case GgsLookMessage look:
                HandleLook(look.Text);
                return false;

            case GgsErrorMessage error when _gameFetches.TryPeek(out GameFetch? fetch) && error.Text.Contains($"no archived match '{fetch.ArchiveId}'", StringComparison.Ordinal):
                EndGameFetch(fetch, GgsReplay.Fail("GGS has no such match in its archive any more."));
                return false;

            case GgsErrorMessage error when error.Text.StartsWith("dform ERR", StringComparison.Ordinal):
                Note($"GGS does not accept Stello's decline formula ({error.Text["dform ERR".Length..].Trim()}); the previous one stays. Change it in Settings.",
                    GgsTrafficKind.Error);
                return false;

            case GgsErrorMessage error:
                if (error.Text.Contains("you are not registered", StringComparison.Ordinal))
                {
                    _unregistered = true;
                }
                else if (_ask is { } ask)
                {
                    _ask = null;
                    if (error.Text.Contains("doesn't fit the opponent's formula", StringComparison.Ordinal))
                    {
                        _refusedAsk = ask;
                        Enqueue($"tell /os finger {ask.Opponent}");
                        return false;
                    }
                }

                if (_pendingAccept is not null)
                {
                    _pendingAccept = null;
                    return true;
                }

                return false;

            default:
                return described;
        }
    }

    private void OnLoggedIn()
    {
        Status = GgsStatus.Ready;
        _wasLoggedIn = true;
        _reconnectAttempt = 0;
        Note($"Logged in as {_settings.Login}.");
        Enqueue("vt100 -");
        Enqueue("bell -t -tc -tg -n -nc -ng -ni -nn");
        Enqueue("verbose -news -faq -help -ack");
        SendChannelSetup();
        Enqueue($"chann + {GgsTournamentList.Channel}");
        SendServiceSetup();
        _adjournedByHand = false;
        Enqueue("tell /os stored");
        Enqueue("tell /os history");
        AskForTournaments();
        _keepAlive?.Dispose();
        _keepAlive = _time.CreateTimer(_ => KeepAlive(), null, _settings.KeepAliveInterval, _settings.KeepAliveInterval);
    }

    /// <summary>The Othello service options (Edax: on login and whenever /os comes back).</summary>
    private void SendServiceSetup()
    {
        _unregistered = false;
        Enqueue("tell /os trust +");
        Enqueue("tell /os client -");
        Enqueue($"tell /os rated {(_settings.AcceptRated ? '+' : '-')}");
        Enqueue($"tell /os request {(_settings.AcceptGlobalRequests ? '+' : '-')}");
        if (_settings.DeclineFormula is { } formula)
        {
            // An empty dform command only shows the formula; F refuses nothing.
            Enqueue($"tell /os dform {(string.IsNullOrWhiteSpace(formula) ? "F" : string.Join(' ', formula.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))}");
        }

        Enqueue($"tell /os open {OpenValue}");
    }

    // ---- chat -------------------------------------------------------------------------------------------------

    // Said either way: a new login already listens to .chat, and GGS remembers what it was last told.
    private void SendChannelSetup() => Enqueue($"chann {(_settings.PublicChat ? '+' : '-')} {GgsChat.PublicChannel}");

    private void Tell(string target, string text, bool automatic = false)
    {
        Enqueue($"tell {target} {GgsChat.Quote(text)}");
        AddSentChat(target, text, automatic);
    }

    private void AddSentChat(string target, string text, bool automatic)
    {
        _chat.Add(new GgsChatLine(_time.GetUtcNow().UtcDateTime, target, _settings.Login, text) { Sent = true, Automatic = automatic });
        _sentChat.RemoveAll(s => _time.GetElapsedTime(s.Ticks) > UndeliveredTimeout);
        _sentChat.Add((target, _time.GetTimestamp()));
    }

    private bool HandleUndelivered(GgsUndeliveredMessage message)
    {
        int index = _sentChat.FindLastIndex(s => s.Target == message.Target && _time.GetElapsedTime(s.Ticks) <= UndeliveredTimeout);
        if (index < 0)
        {
            return false;
        }

        _sentChat.RemoveAt(index);
        _chat.MarkUndelivered(message.Target, _time.GetUtcNow().UtcDateTime);
        return true;
    }

    // ---- players ----------------------------------------------------------------------------------------------

    private void HandleWho(GgsWhoMessage who)
    {
        _awaitingWho = false;
        DateTime now = _time.GetUtcNow().UtcDateTime;
        _online = [];
        // x marks players who left during a match.
        foreach (GgsWhoEntry entry in who.Players.Where(p => p.State != 'x' && !IsService(p.Login)))
        {
            _online[entry.Login] = entry;
            AddPlayer(entry.Login, p => p.With(entry.Rating) with { LastOnline = now });
        }

        _playersVersion++;
        AskForPlayers();
    }

    private void HandleTop(GgsTopMessage top)
    {
        _awaitingTop = false;
        foreach (GgsTopEntry entry in top.Players.Where(p => !IsService(p.Login)))
        {
            AddPlayer(entry.Login, p => p.With(entry.Rating));
        }

        AskForPlayers();
    }

    /// <summary>When the lists have arrived: asks for the data the refresh needs.</summary>
    private void AskForPlayers()
    {
        ExtendPlayersTimeout();
        if (_awaitingWho || _awaitingTop)
        {
            return;
        }

        bool all = _refresh == GgsPlayersRefresh.Full;
        List<GgsSavedPlayer> others = [.. _players.Players.Where(p => p.Login != _settings.Login)];
        bool Wanted(GgsSavedPlayer player, bool known) => !known || (all && _online!.ContainsKey(player.Login));
        string[] fingers = [_settings.Login, .. others.Where(p => Wanted(p, p.Fetched is not null)).Select(p => p.Login)];
        string[] descriptions = [.. others.Prepend(Own).Where(p => Wanted(p, p.Name is not null)).Select(p => p.Login)];
        _awaitedFingers.UnionWith(fingers);
        _awaitedDescriptions.UnionWith(descriptions);
        foreach (string[] logins in fingers.Chunk(LoginsPerFinger))
        {
            Enqueue($"tell /os finger {string.Join(' ', logins)}");
        }

        foreach (string[] logins in descriptions.Chunk(LoginsPerFinger))
        {
            Enqueue($"finger {string.Join(' ', logins)}");
        }
    }

    private void HandleFinger(GgsFingerMessage finger)
    {
        ExplainRefusal(finger);
        DateTime now = _time.GetUtcNow().UtcDateTime;
        UpdatePlayer(finger.Login, p => p.With(finger, now));
        UpdateDetails(finger.Login, d => d with { Finger = finger });
        foreach (PlayerFetch fetch in _fetches.ToList())
        {
            if (fetch.Awaited.Remove(finger.Login) && fetch.Awaited.Count == 0)
            {
                EndFetch(fetch, true);
            }
        }

        _awaitedFingers.Remove(finger.Login);
        ContinueRefresh();
    }

    private void HandleNotFound(GgsNotFoundMessage missing)
    {
        if (missing.FromOthelloService)
        {
            foreach (PlayerFetch fetch in _fetches.Where(f => missing.Logins.Contains(f.Login)).ToList())
            {
                EndFetch(fetch, false);
            }
        }

        foreach (string login in missing.Logins)
        {
            // GGS itself knows everyone. The Othello service may not know a player who has never used it.
            UpdateDetails(login, d => missing.FromOthelloService
                ? d with { Finger = d.Finger ?? NoFinger(login), History = d.History ?? new GgsHistoryMessage(login, []) }
                : d with { Profile = d.Profile ?? new GgsProfile(login, "", "", []), IsKnown = false });
        }

        (missing.FromOthelloService ? _awaitedFingers : _awaitedDescriptions).ExceptWith(missing.Logins);
        ContinueRefresh();
    }

    /// <summary>An answer arrived: the refresh ends with the last one.</summary>
    private void ContinueRefresh()
    {
        if (_refresh is null || _awaitingWho || _awaitingTop)
        {
            return;
        }

        if (_awaitedFingers.Count == 0 && _awaitedDescriptions.Count == 0)
        {
            FinishRefresh();
        }
        else
        {
            ExtendPlayersTimeout();
        }
    }

    private void ExtendPlayersTimeout() => _playersTimeout?.Change(PlayersTimeout, Timeout.InfiniteTimeSpan);

    private void FinishRefresh()
    {
        ClearRefresh();
        PlayersUpdated = _time.GetUtcNow().UtcDateTime;
    }

    private void ClearRefresh()
    {
        _refresh = null;
        _awaitingWho = false;
        _awaitingTop = false;
        _awaitedFingers.Clear();
        _awaitedDescriptions.Clear();
        _playersTimeout?.Dispose();
        _playersTimeout = null;
    }

    /// <summary>GGS stopped answering, or someone left between who and finger: go on with what has arrived.</summary>
    private void OnPlayersTimeout()
    {
        lock (_lock)
        {
            if (_refresh is null)
            {
                return;
            }

            if (_awaitingWho)
            {
                ClearRefresh();
                Note("GGS did not answer the request for the player list; try again.", GgsTrafficKind.Error);
            }
            else if (_awaitingTop)
            {
                _awaitingTop = false;
                Note("GGS did not answer the request for the top players.", GgsTrafficKind.Error);
                AskForPlayers();
            }
            else
            {
                // Those without an answer still have no data, so the next refresh asks about them again.
                FinishRefresh();
            }

            if (_refresh is null)
            {
                _players.Save();
            }
        }

        RaiseStateChanged();
    }

    private void EndFetch(PlayerFetch fetch, bool arrived)
    {
        lock (_lock)
        {
            _fetches.Remove(fetch);
            fetch.Timeout?.Dispose();
        }

        fetch.Done.TrySetResult(arrived);
    }

    private static GgsFingerMessage NoFinger(string login) => new(login, null, "") { Lines = ["(not known there)"] };

    /// <summary>A part of a player's details arrived.</summary>
    private void UpdateDetails(string login, Func<GgsPlayerDetails, GgsPlayerDetails> change)
    {
        foreach (DetailsFetch fetch in _detailsFetches.Where(f => f.Details.Login == login).ToList())
        {
            fetch.Details = change(fetch.Details);
            if (fetch.Details is { History: not null, Finger: not null, Profile: not null })
            {
                EndDetails(fetch, complete: true);
            }
        }
    }

    private void EndDetails(DetailsFetch fetch, bool complete)
    {
        lock (_lock)
        {
            _detailsFetches.Remove(fetch);
            fetch.Timeout?.Dispose();
            fetch.Done.TrySetResult(fetch.Details with { IsComplete = complete });
        }
    }

    private void EndFetches()
    {
        foreach (DetailsFetch fetch in _detailsFetches.ToList())
        {
            EndDetails(fetch, complete: false);
        }

        foreach (PlayerFetch fetch in _fetches.ToList())
        {
            EndFetch(fetch, false);
        }

        // All at once, so that none is asked for on the lost connection.
        GameFetch[] games = [.. _gameFetches];
        _gameFetches.Clear();
        foreach (GameFetch fetch in games)
        {
            fetch.Timeout?.Dispose();
            fetch.Done.TrySetResult(GgsReplay.Fail("The connection to GGS was lost."));
        }
    }

    // GGS's own services (/ams, /td…) are listed as players too.
    private static bool IsService(string login) => login.StartsWith('/');

    private GgsSavedPlayer Own => _own is { } own && own.Login == _settings.Login ? own : new GgsSavedPlayer(_settings.Login);

    /// <summary>Stello as a player, or null until its data has arrived.</summary>
    private GgsPlayerInfo? OwnInfo => Own is { Fetched: not null } own ? PlayerInfo(own) : null;

    private GgsPlayerInfo PlayerInfo(GgsSavedPlayer player)
    {
        GgsWhoEntry? entry = _online?.GetValueOrDefault(player.Login);
        return player.ToInfo(_online is null ? null : entry is not null, entry);
    }

    /// <summary>Changes the data of Stello itself or of an opponent, who is added if new.</summary>
    private void AddPlayer(string login, Func<GgsSavedPlayer, GgsSavedPlayer> change)
    {
        if (login == _settings.Login)
        {
            _own = change(Own);
            _playersVersion++;
        }
        else
        {
            _players.Update(login, _time.GetUtcNow().UtcDateTime, change);
        }
    }

    /// <summary>As <see cref="AddPlayer"/>, but ignores players who are not in the list (asked about in the console).</summary>
    private void UpdatePlayer(string login, Func<GgsSavedPlayer, GgsSavedPlayer> change)
    {
        if (login == _settings.Login || _players.Contains(login))
        {
            AddPlayer(login, change);
        }
    }

    /// <summary>A running <see cref="FetchPlayerAsync"/>.</summary>
    private sealed class PlayerFetch(string login, HashSet<string> awaited)
    {
        public string Login { get; } = login;

        public HashSet<string> Awaited { get; } = awaited;

        public ITimer? Timeout { get; set; }

        public TaskCompletionSource<bool> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>A running <see cref="FetchGameAsync"/>.</summary>
    private sealed class GameFetch(string archiveId, string player, string opponent)
    {
        public string ArchiveId { get; } = archiveId;

        public string Player { get; } = player;

        public string Opponent { get; } = opponent;

        public ITimer? Timeout { get; set; }

        public TaskCompletionSource<GgsReplay> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>A running <see cref="FetchDetailsAsync"/>.</summary>
    private sealed class DetailsFetch(string login)
    {
        public GgsPlayerDetails Details { get; set; } = new(login);

        public ITimer? Timeout { get; set; }

        public TaskCompletionSource<GgsPlayerDetails> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>Remembers a request to a named player, to explain it if the opponent's formula refuses it.</summary>
    private void TrackAsk(string line)
    {
        if (GgsAsk.TryParse(line, out GgsAsk ask))
        {
            _ask = ask with { Rated = _settings.AcceptRated && !_unregistered };
        }
    }

    /// <summary>The opponent's settings arrived after its decline formula refused a request: say which condition did it.</summary>
    private void ExplainRefusal(GgsFingerMessage finger)
    {
        if (_refusedAsk is not { } ask || !finger.Login.Equals(ask.Opponent, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _refusedAsk = null;
        var player = new GgsPlayerInfo(finger.Login) { Rated = finger.Rated, Stored = finger.Stored, Decline = finger.Decline, Ratings = finger.Ratings };
        GgsPlayerInfo? me = OwnInfo;
        IReadOnlyList<string> reasons = GgsAcceptance.Check(player, me, ask, ask.Rated).Reasons;
        if (reasons.Count == 0)
        {
            Note($"{finger.Login} refused the request automatically; Stello can't tell which condition did it. Its decline formula: {finger.Decline}");
            return;
        }

        Note($"{finger.Login} refuses this request automatically because {string.Join("; ", reasons)}.");
        if (!ask.Rated && GgsAcceptance.Check(player, me, ask, rated: true).Kind == GgsVerdictKind.Accepted)
        {
            Note("As a rated game the same request would fit. " + (_unregistered
                ? "Stello's login is not registered, so it can only ask for unrated games (see \"Registering the account\" in the README)."
                : "Tick Rated in the challenge window, or turn on \"Rated games\" in Settings."));
        }
    }

    // ---- tournaments ------------------------------------------------------------------------------------------

    private void AskForTournaments()
    {
        _tournamentsAsked = _time.GetTimestamp();
        Enqueue("tell /td tourneys");
    }

    private void HandleDirector(GgsDirectorMessage message)
    {
        DateTime now = _time.GetUtcNow().UtcDateTime;
        if (_tournaments.Apply(message, now) is not { } news)
        {
            return;
        }

        IsDirectorMissing = false;
        _tournamentsVersion++;
        if (news.Error is not null)
        {
            HandleDirectorError(news.Command!, news.Error, now);
        }
        else if (news.Command == "tourneys")
        {
            TournamentsUpdated = now;
            // The list doesn't tell who takes part, and the director doesn't announce who left.
            foreach (GgsTournament tournament in _tournaments.Tournaments)
            {
                if (tournament.IsLive)
                {
                    Enqueue($"tell /td finger {tournament.Id}");
                }

                if (_openedTournaments.Contains(tournament.Id) && tournament.HasStarted && tournament.MissesResults)
                {
                    Enqueue($"tell /td rankings {tournament.Id}");
                    Enqueue($"tell /td st {tournament.Id}");
                }
            }
        }
        else if (news.Id is { } id && _tournaments.Find(id) is { } changed)
        {
            bool opened = _openedTournaments.Contains(id);
            if (changed.Type.Length == 0 || news.IsOver)
            {
                // Announcements and news don't give the type; the list also tells the winner.
                AskForTournaments();
            }

            if (news.Started is { } round && opened && !changed.Pairings.Any(p => p.Round == round))
            {
                // The schedule of a round robin is made when it starts, that of a Swiss tournament round by round.
                Enqueue($"tell /td finger {id}");
                Enqueue(round == 1 && changed.IsSwiss == false ? $"tell /td st {id}" : $"tell /td sr {id} {round}");
            }

            if (news.Ended is not null && opened)
            {
                Enqueue($"tell /td rankings {id}");
            }
        }

        UpdateTournament();
        ConsiderInvitation(news);
    }

    private void HandleDirectorError(string command, string error, DateTime now)
    {
        if (command == "tourneys")
        {
            // "no tournaments have been scheduled"
            _tournaments.Clear();
            TournamentsUpdated = now;
        }
        else if (command is "join" or "withdraw" && _askedTournament > 0)
        {
            TournamentFailed(_askedTournament, GgsTournamentList.Explain(error));
            _askedTournament = 0;
            AskForTournaments();
        }
    }

    private void TournamentFailed(int id, string text)
    {
        TournamentProblem = (id, text);
        Note(text, GgsTrafficKind.Error);
    }

    /// <summary>Starts or ends the time in which Stello takes no other games.</summary>
    private void UpdateTournament()
    {
        // The tournament Stello is already in comes first, should it be in two.
        GgsTournament? current = _tournaments.Tournaments.Where(t => t.IsLive && t.Includes(_settings.Login)).OrderBy(t => t.Id == _tournament ? 0 : 1).ThenBy(t => t.Id).FirstOrDefault();
        if (current?.Id == _tournament)
        {
            return;
        }

        int? before = _tournament;
        _tournament = current?.Id;
        if (current is not null)
        {
            _openedTournaments.Add(current.Id);
            RestoreMatch();
            Note($"Stello takes part in tournament {current.Id}; it takes no other games until the tournament is over.");
            if (_match is { IsTournament: false })
            {
                Note($"The match that is running may still go on when the first round of tournament {current.Id} starts.", GgsTrafficKind.Error);
            }

            Enqueue($"tell /os open {OpenValue}");
            return;
        }

        string end = _tournaments.Find(before!.Value)?.State switch
        {
            GgsTournamentState.Over => "is over",
            GgsTournamentState.Announced or GgsTournamentState.Running or GgsTournamentState.Break => "goes on without Stello",
            GgsTournamentState.Interrupted => "is interrupted",
            _ => "is cancelled",
        };
        Note($"Tournament {before} {end}; Stello takes other games again{(_learningStatus is null ? "" : " when the opening book is updated")}.");
        TakeGamesAgain();
    }

    /// <summary>
    /// A tournament match goes on while Stello is away. At the next login GGS sends its board again, but not that the match
    /// has started.
    /// </summary>
    private void RestoreMatch()
    {
        if (_match is null && _tournament is not null && _games.Values.FirstOrDefault(g => !g.IsOver) is { Sides: [var first, var second], Type: { } type } game)
        {
            _match = new GgsMatchMessage(true, GgsParser.MatchIdOf(game.Id), first.Player, second.Player, type, Rated: true, null) { IsTournament = true };
            Note($"Stello is back in match {_match.Id}: {first.Player.Name} vs {second.Player.Name}.");
        }
    }

    private void LeaveTournament()
    {
        lock (_lock)
        {
            if (_tournament is null)
            {
                return;
            }

            _tournament = null;
        }

        BusyChanged?.Invoke(false);
    }

    /// <summary>A tournament's director asks Stello to join, by sending it the command. Only the number in it is used.</summary>
    private void HandleInvitation(GgsChatMessage chat)
    {
        if (GgsTournamentList.ParseInvitation(chat.Text) is not { } id)
        {
            return;
        }

        if (!_settings.AcceptInvitations)
        {
            Note($"{chat.From} invites Stello to tournament {id}. You can join it under Tournaments.");
            return;
        }

        if (_invitation is { } pending && _time.GetElapsedTime(pending.Ticks) < InvitationTimeout)
        {
            return;
        }

        // Decided when the director program has told about the tournament.
        _invitation = (id, chat.From, _time.GetTimestamp());
        AskForTournaments();
    }

    private void ConsiderInvitation(GgsDirectorNews news)
    {
        if (_invitation is not { } invitation)
        {
            return;
        }

        GgsTournament? tournament = _tournaments.Find(invitation.Id);
        bool listed = news.Command == "tourneys" && tournament is not { IsLive: true };
        if (_time.GetElapsedTime(invitation.Ticks) > InvitationTimeout)
        {
            _invitation = null;
            return;
        }

        if (!listed && (news.Command != "finger" || news.Id != invitation.Id))
        {
            return;
        }

        _invitation = null;
        string? reason = tournament is null
            ? "there is no such tournament"
            : tournament.Director != invitation.From
                ? $"{invitation.From} is not its director"
                : tournament.Id == _tournament
                    ? "Stello already takes part"
                    : CheckJoin(tournament) ?? GgsAcceptPolicy.CheckTournament(tournament, _settings);
        if (reason is not null)
        {
            Note($"Not joining tournament {invitation.Id}, to which {invitation.From} invites Stello: {reason.TrimEnd('.')}.");
            return;
        }

        Note($"Joining tournament {invitation.Id}, to which its director {invitation.From} invites Stello.");
        _askedTournament = invitation.Id;
        TournamentProblem = null;
        Enqueue($"tell /td join {invitation.Id}");
    }

    // ---- requests and matches ---------------------------------------------------------------------------------

    private int OpenValue => _match is null && _learningStatus is null && _tournament is null ? Math.Max(0, _settings.Open) : 0;

    /// <summary>What kept Stello from taking games is over: tells GGS, and considers the requests that are still open.</summary>
    private void TakeGamesAgain()
    {
        if (Status != GgsStatus.Ready)
        {
            return;
        }

        Enqueue($"tell /os open {OpenValue}");
        if (_match is null)
        {
            ContinueAdjourned();
        }

        if (_tournament is null && _learningStatus is null)
        {
            foreach (GgsRequestMessage request in _requests.Values.ToList())
            {
                ConsiderRequest(request);
            }
        }
    }

    private bool RefuseNewGame()
    {
        if (_tournament is { } tournament)
        {
            Note($"Stello takes part in tournament {tournament}; other games wait until it is over.", GgsTrafficKind.Error);
            return true;
        }

        if (_learningStatus is null)
        {
            return false;
        }

        Note("Stello is learning the last games into its opening book; new games wait until the book is updated.", GgsTrafficKind.Error);
        return true;
    }

    private void ContinueAdjourned()
    {
        if (_settings.ResumeAutomatically && !_adjournedByHand && _settings.Open > 0 && _tournament is null)
        {
            Enqueue("tell /os continue");
        }
    }

    private void KeepAlive()
    {
        lock (_lock)
        {
            if (Status != GgsStatus.Ready)
            {
                return;
            }

            if (_pendingAccept is { } pending && _time.GetElapsedTime(pending.Ticks) > PendingAcceptTimeout)
            {
                _pendingAccept = null;
            }

            Enqueue($"tell /os open {OpenValue}");
            if (_match is null && _learningStatus is null)
            {
                ContinueAdjourned();
            }

            if (_tournament is not null && _time.GetElapsedTime(_tournamentsAsked) >= TournamentCheckInterval)
            {
                AskForTournaments();
            }
        }
    }

    private bool HandleMatch(GgsMatchMessage match, List<GgsGameRecord> finished)
    {
        if (!match.Includes(_settings.Login))
        {
            return false;
        }

        if (match.Started)
        {
            _match = match;
            _pendingAccept = null;
            _ask = null;
            GgsRequestMessage? request = _requests.Values.FirstOrDefault(r =>
                r.Type == match.Type
                && r.Opponent is not null
                && new[] { r.Challenger.Name, r.Opponent.Name }.Order(StringComparer.Ordinal)
                    .SequenceEqual(new[] { match.First.Name, match.Second.Name }.Order(StringComparer.Ordinal)));
            _matchClocks = request is null || request.Challenger.Name == request.Opponent!.Name
                ? null
                : new() { [request.Challenger.Name] = request.ChallengerClock, [request.Opponent.Name] = request.OpponentClock };
            Note($"Match {match.Id} started: {match.First.Name} vs {match.Second.Name}, {match.Type}{(match.IsTournament ? ", tournament" : "")}{(match.Rated ? ", rated" : "")}.");
            Enqueue("tell /os open 0");
            return true;
        }

        List<GgsGame> games = [.. MatchGames(match.Id)];
        foreach (GgsGame game in games)
        {
            if (game.BlackResult is null && match.Result is double result && !match.Type.Synchro)
            {
                game.BlackResult = BlackResult(game, match.First.Name, result);
            }

            game.IsOver = true;
            StopThinking(game);
            finished.Add(game.Record(match.Rated, _settings.Login));
            _games.Remove(game.Id);
        }

        AddResult(match, games, [.. finished]);
        if (_match?.Id == match.Id)
        {
            _match = null;
            _matchClocks = null;
        }

        if (_learningStatus is null && _settings.LearnFromGames && HoldsForLearning is { } holds && finished.Exists(holds))
        {
            _learningStatus = "Learning the finished games";
            if (_tournament is null)
            {
                Note("Stello takes no new games until the finished games are learned into its opening book.");
            }
        }

        Note(match.Result is double r
            ? $"Match {match.Id} ended: {match.First.Name} {r.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture)} against {match.Second.Name}."
            : $"Match {match.Id} between {match.First.Name} and {match.Second.Name} ended without a result{(match.LeftBy is { } left ? $": {left} left" : "")}"
                + (match.Rated && match.LeftBy is not null ? ". GGS keeps it as an adjourned game." : "."));
        Enqueue($"tell /os open {OpenValue}");
        if (match.Rated)
        {
            // It may have been adjourned, or continued and finished.
            Enqueue("tell /os stored");
        }

        return true;
    }

    private IEnumerable<GgsGame> MatchGames(string matchId) =>
        _games.Values.Where(g => GgsParser.MatchIdOf(g.Id) == matchId).OrderBy(g => g.Id, StringComparer.Ordinal);

    private void AddResult(GgsMatchMessage match, List<GgsGame> games, IReadOnlyList<GgsGameRecord> records)
    {
        string me = _settings.Login;
        // The ratings before the match, if Stello saw it start.
        GgsMatchMessage start = _match?.Id == match.Id ? _match : match;
        (GgsRating Before, GgsRating After)? mine = null, theirs = null;
        if (match.Rated && _ratingUpdate is { } update && update.MatchId == match.Id)
        {
            mine = update.Players.TryGetValue(me, out (GgsRating, GgsRating) own) ? own : null;
            theirs = update.Players.TryGetValue(match.Opponent(me).Name, out (GgsRating, GgsRating) other) ? other : null;
        }

        _ratingUpdate = null;
        if (match is { Rated: true, Result: null, LeftBy: not null })
        {
            // Adjourned: it has no result until it is finished.
            return;
        }

        GgsPlayer own1 = start.First.Name == me ? start.First : start.Second;
        double? komi = match.Type.Komi ? games.FirstOrDefault()?.Komi : null;
        var result = new GgsMatchResult(
            _time.GetUtcNow().UtcDateTime,
            me,
            match.Opponent(me).Name,
            match.Type + (komi is double k ? k.ToString("+0.##;-0.##;+0", CultureInfo.InvariantCulture) : ""),
            match.Result is double r ? (match.First.Name == me ? r : -r) : null)
        {
            Rated = match.Rated,
            ArchiveId = match.ArchiveId,
            Rating = mine?.Before.Rating ?? own1.Rating,
            OpponentRating = theirs?.Before.Rating ?? start.Opponent(me).Rating,
            NewRating = mine?.After.Rating,
            Games = [.. games.Select(g => GgsMatchResult.From(g, me))],
        };
        _afterLock.Add(() => MatchFinished?.Invoke(result, records));
    }

    private bool HandleTimeout(GgsTimeoutMessage timeout)
    {
        if (!_games.TryGetValue(timeout.GameId, out GgsGame? game))
        {
            return false;
        }

        if (timeout.Fatal)
        {
            game.OutOfTime = timeout.Login;
        }
        else if (game.Extension is null)
        {
            game.Extension = timeout.Login;
            Note($"{timeout.Login} uses the extension time in {timeout.GameId} and can't win this game any more.");
        }

        return false;
    }

    private void HandleStored(GgsStoredMessage stored)
    {
        foreach (GgsStoredGame game in stored.Games.Where(g => _adjourned.All(a => a.Id != g.Id)))
        {
            Note($"Adjourned: {game.Type} against {game.Opponent(_settings.Login)}. It can be resumed under Adjourned games in Lobby.");
        }

        _adjourned = stored.Games;
    }

    private bool HandleGameEnd(GgsGameEndMessage end)
    {
        if (!_games.TryGetValue(end.GameId, out GgsGame? game))
        {
            return false;
        }

        game.IsOver = true;
        game.BlackResult = BlackResult(game, end.FirstName, end.Result);
        StopThinking(game);
        return true;
    }

    private static double BlackResult(GgsGame game, string firstName, double resultForFirst)
    {
        GgsSide? black = game.Sides.FirstOrDefault(s => s.Color == Player.Black);
        return black is not null && black.Player.Name != firstName ? -resultForFirst : resultForFirst;
    }

    private bool HandleRequest(GgsRequestMessage request)
    {
        string me = _settings.Login;
        bool mine = request.Challenger.Name == me || request.Opponent?.Name == me;
        if (!request.Added)
        {
            return _requests.Remove(request.Id);
        }

        if (!mine && request.Opponent is not null)
        {
            return false;
        }

        if (request.Challenger.Name == _settings.Login)
        {
            _ask = null;
        }

        _requests[request.Id] = request;
        if (request.IsStored && request.Challenger.Name != me && !_settings.ResumeAutomatically)
        {
            Note($"{request.Challenger.Name} asks to continue an adjourned game ({request.Type}). Press Accept in Lobby to continue it.");
        }

        ConsiderRequest(request);
        return true;
    }

    /// <summary>Auto-accepts or declines a request to Stello by the accept policy.</summary>
    private void ConsiderRequest(GgsRequestMessage request)
    {
        string me = _settings.Login;
        if (request.Challenger.Name == me || !_settings.AutoAccept || (request.IsStored && !_settings.ResumeAutomatically))
        {
            return;
        }

        bool direct = request.Opponent?.Name == me;
        if (!direct && !_settings.AcceptGlobalRequests)
        {
            return;
        }

        if (_match is not null || _pendingAccept is not null)
        {
            // Busy: leave it; the server drops it, or it is still there when the match ends.
            return;
        }

        if (_learningStatus is not null || _tournament is not null)
        {
            // GGS refuses requests to Stello while it is closed (open 0); one that came in anyway is declined.
            if (direct)
            {
                Note($"Declining {request.Id} from {request.Challenger.Name}: Stello {(_tournament is null ? "is updating its opening book" : "takes part in a tournament")}.");
                Enqueue($"tell /os decline {request.Id}");
                if (_settings.ExplainDeclines)
                {
                    Tell(
                        request.Challenger.Name,
                        _tournament is null ? "I'm updating my opening book; please ask again in a few minutes" : "I'm playing in a tournament; please ask again when it is over",
                        automatic: true);
                }
            }

            return;
        }

        string? reason = GgsAcceptPolicy.Check(request, _settings);
        if (reason is null)
        {
            Note($"Accepting {request.Id}: {request.Type} {request.OpponentClock} from {request.Challenger.Name}.");
            _ask = null;
            Enqueue($"tell /os accept {request.Id}");
            _pendingAccept = (request.Id, _time.GetTimestamp());
        }
        else if (direct)
        {
            Note($"Declining {request.Id} from {request.Challenger.Name}: {reason}.");
            Enqueue($"tell /os decline {request.Id}");
            if (_settings.ExplainDeclines)
            {
                Tell(request.Challenger.Name, reason, automatic: true);
            }
        }
    }

    private bool HandleBoard(GgsBoardMessage message, List<GgsGameRecord> finished)
    {
        string me = _settings.Login;
        if (message.SideOf(me) is null)
        {
            return false;
        }

        long now = _time.GetTimestamp();
        if (!_games.TryGetValue(message.GameId, out GgsGame? game))
        {
            if (!message.IsJoin)
            {
                Note($"Update for unknown game {message.GameId}; waiting for a join.", GgsTrafficKind.Error);
                return false;
            }

            int slot = message.Type.Synchro && message.GameId.EndsWith(".1", StringComparison.Ordinal) ? 1 : 0;
            game = new GgsGame(message.GameId, slot);
            _games[message.GameId] = game;
        }

        StopThinking(game);
        if (message.IsJoin)
        {
            game.Moves.Clear();
            game.Moves.AddRange(message.Moves);
            game.StartBoard = message.StartBoard ?? message.Board;
            game.StartToMove = message.StartToMove ?? message.ToMove;
            game.Complete = true;
            game.IsOver = false;
            game.BlackResult = null;
            game.KomiMoveSent = false;
            // The clock settings: from a join after moves, else from the match's request, else the running clocks.
            IReadOnlyList<GgsSide> settings = message.StartSides ?? message.Sides;
            GgsClock? Setting(Player color) =>
                settings.FirstOrDefault(s => s.Color == color) is { } side
                    ? (message.StartSides is null && _matchClocks?.GetValueOrDefault(side.Player.Name) is { } requested ? requested : side.Clock)
                    : null;
            game.StartClocks = (Setting(Player.Black), Setting(Player.White));
            if (message.MoveNumber == 0)
            {
                game.StartedUtc = _time.GetUtcNow().UtcDateTime;
            }

            Engine(game.Slot).NewGame();
        }
        else if (message.MoveNumber == game.MoveNumber + 1 && message.Moves.Count == 1)
        {
            game.Moves.Add(message.Moves[0]);
        }
        else
        {
            game.Complete = false;
            Note($"Game {game.Id}: expected move {game.MoveNumber + 1}, got {message.MoveNumber}; the record is incomplete.", GgsTrafficKind.Error);
        }

        game.Type = message.Type;
        game.Komi = message.Komi;
        game.Sides = message.Sides;
        game.Board = message.Board;
        game.ToMove = message.ToMove;
        game.MoveNumber = message.MoveNumber;
        game.ClocksReceivedUtc = _time.GetUtcNow().UtcDateTime;
        game.ReceivedTicks = now;
        if (game.Board.IsGameOver)
        {
            game.IsOver = true;
        }

        RestoreMatch();
        Act(game);
        return true;
    }

    // ---- playing ----------------------------------------------------------------------------------------------

    private void Act(GgsGame game)
    {
        if (game.IsOver)
        {
            return;
        }

        string me = _settings.Login;
        GgsSide? side = game.Sides.FirstOrDefault(s => s.Player.Name == me);
        if (side is null)
        {
            return;
        }

        // Komi games start with both players sending a move with their eval of the start position (GGS help "types").
        if (game.Type.Komi && game.Komi is null && game.MoveNumber == 0)
        {
            if (!game.KomiMoveSent)
            {
                game.KomiMoveSent = true;
                StartThinking(game, side.Clock, komiMove: true);
            }

            return;
        }

        if (side.Color != game.ToMove)
        {
            StartPondering(game);
            return;
        }

        if (!game.Board.HasLegalMove(game.ToMove))
        {
            if (game.Board.HasLegalMove(game.ToMove.Opponent()))
            {
                // GGS does not pass for a player: the pass must be sent.
                Enqueue($"tell /os play {game.Id} pass");
            }

            return;
        }

        StartThinking(game, side.Clock, komiMove: false);
    }

    private void StartThinking(GgsGame game, GgsClock clock, bool komiMove)
    {
        StopThinking(game);
        int moveNumber = game.MoveNumber;
        var cancel = new CancellationTokenSource();
        var moveNow = new CancellationTokenSource();
        game.Thinking = (moveNumber, cancel, moveNow);

        var request = new GgsThinkRequest(
            game.Board,
            game.ToMove,
            GgsTimeManager.TimeLeft(clock, game.Board),
            ThreadsFor(game),
            _settings.UseBook && game.StartBoard == Board.Initial && game.StartToMove == Player.Black && !game.Type.Anti);
        IGgsEngine engine = Engine(game.Slot);
        long received = game.ReceivedTicks;
        game.Search = new GgsSearchStatus(true, null, 0, ScoreKind.None, 0, 0, TimeSpan.Zero, game.Board.EmptyCount);
        var progress = new SyncProgress<GgsSearchStatus>(status => OnProgress(game, cancel, status));

        _ = ThinkRunner(() =>
        {
            GgsThinkResult? result = null;
            try
            {
                result = engine.Think(request, progress, cancel.Token, moveNow.Token);
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                Note($"Search failed in {game.Id}: {ex.Message}; playing a legal move.", GgsTrafficKind.Error);
                ulong legal = request.Board.LegalMoves(request.ToMove);
                var square = new Square(System.Numerics.BitOperations.TrailingZeroCount(legal));
                result = new GgsThinkResult(new Move(square), 0, ScoreKind.None, 0, 0, TimeSpan.Zero);
            }

            OnThought(game, cancel, moveNumber, komiMove, received, result);
        });
    }

    private void OnProgress(GgsGame game, CancellationTokenSource cancel, GgsSearchStatus status)
    {
        lock (_lock)
        {
            if (game.Thinking?.Cancel != cancel)
            {
                return;
            }

            game.Search = status;
        }

        RaiseProgress();
    }

    /// <summary>Tells the display about a running search, a few times a second at most.</summary>
    private void RaiseProgress()
    {
        long now = _time.GetTimestamp();
        long last = Interlocked.Read(ref _lastProgressTicks);
        if (_time.GetElapsedTime(last, now) >= TimeSpan.FromMilliseconds(250)
            && Interlocked.CompareExchange(ref _lastProgressTicks, now, last) == last)
        {
            RaiseStateChanged();
        }
    }

    private void OnThought(GgsGame game, CancellationTokenSource cancel, int moveNumber, bool komiMove, long received, GgsThinkResult result)
    {
        lock (_lock)
        {
            if (game.Thinking?.Cancel != cancel)
            {
                return;
            }

            game.Thinking = null;
            cancel.Dispose();
            if (!_games.ContainsKey(game.Id) || game.MoveNumber != moveNumber || game.IsOver)
            {
                return;
            }

            game.Search = new GgsSearchStatus(false, result.Move, result.EvalDiscs, result.Kind, result.Depth, result.Nodes, result.Elapsed, game.Board.EmptyCount);
            double seconds = _time.GetElapsedTime(received).TotalSeconds;
            Enqueue($"tell /os play {game.Id} {FormatMove(result, seconds, komiMove)}");
        }

        RaiseStateChanged();
    }

    /// <summary><c>D3/1.25/3.40</c>: the move, Stello's eval (mover's view) and the seconds used; <c>pass</c>.</summary>
    internal static string FormatMove(GgsThinkResult result, double seconds, bool komiMove)
    {
        if (result.Move.Square is not { } square)
        {
            return "pass";
        }

        string move = square.ToString().ToUpperInvariant();
        double eval = Math.Clamp(Math.Round(result.EvalDiscs, 2), -64, 64);

        // A komi move must carry the eval; GGS reads an eval of 0 as none, so send the smallest non-zero step instead.
        if (komiMove && eval == 0)
        {
            eval = 0.01;
        }

        return string.Create(CultureInfo.InvariantCulture, $"{move}/{eval:0.00}/{Math.Max(0, seconds):0.00}");
    }

    /// <summary>
    /// The console says nothing about a ponder shorter than this: the opponent replied at once, or the position was already
    /// solved, as in most of the endgame.
    /// </summary>
    private static readonly TimeSpan ShortestPonder = TimeSpan.FromMilliseconds(100);

    /// <summary>Searches while the opponent thinks, until <see cref="StopPondering"/> or the search has nothing left to do.</summary>
    private void StartPondering(GgsGame game)
    {
        if (!_settings.Ponder || game.Board.IsGameOver)
        {
            return;
        }

        StopPondering(game);
        int moveNumber = game.MoveNumber;
        var cancel = new CancellationTokenSource();
        game.Pondering = cancel;
        var request = new GgsPonderRequest(game.Board, game.ToMove, ThreadsFor(game));
        IGgsEngine engine = Engine(game.Slot);
        long started = _time.GetTimestamp();
        var progress = new SyncProgress<GgsPonderStatus>(status =>
        {
            lock (_lock)
            {
                if (game.Pondering != cancel)
                {
                    return;
                }

                game.Ponder = status;
            }

            RaiseProgress();
        });

        _ = ThinkRunner(() =>
        {
            GgsPonderStatus? result = null;
            string? problem = null;
            try
            {
                result = engine.Ponder(request, progress, cancel.Token);
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                // The game goes on: the next search just has less to build on.
                problem = ex.Message;
            }

            Move? reply;
            lock (_lock)
            {
                reply = game.MoveNumber == moveNumber + 1 && game.Moves.Count > 0 ? game.Moves[^1].Move : null;
                if (game.Pondering == cancel)
                {
                    game.Pondering = null;
                    game.Ponder = null;
                }

                cancel.Dispose();
            }

            if (problem is not null)
            {
                Note($"Pondering failed in {game.Id}: {problem}", GgsTrafficKind.Error);
            }
            else if (result is not null && result.Elapsed >= ShortestPonder)
            {
                Note(DescribePonder(game.Id, result, reply, _time.GetElapsedTime(started)));
            }

            RaiseStateChanged();
        });
    }

    private static string DescribePonder(string id, GgsPonderStatus result, Move? reply, TimeSpan time)
    {
        string guess = (result.Expected, reply) switch
        {
            ({ } expected, { } played) => expected == played ? $"; expected {expected}, right" : $"; expected {expected}, but {played} was played",
            ({ } expected, null) => $"; expected {expected}",
            _ => "",
        };
        return string.Create(CultureInfo.InvariantCulture, $"Pondered in {id}: {time.TotalSeconds:0.0} s, depth {result.Depth}, {result.Nodes / 1e6:0.0} million nodes{guess}.");
    }

    private static void StopPondering(GgsGame game)
    {
        // The search disposes its source itself when it has ended.
        game.Pondering?.Cancel();
        game.Pondering = null;
        game.Ponder = null;
    }

    /// <summary>The two games of a synchro match may search at the same time, so each always gets half the threads.</summary>
    private int ThreadsFor(GgsGame game) => Math.Max(1, game.Type.Synchro ? _settings.Threads / 2 : _settings.Threads);

    /// <summary>Stops the searches of the game, in Stello's own time and in the opponent's.</summary>
    private void StopThinking(GgsGame game)
    {
        StopPondering(game);
        if (game.Thinking is { } thinking)
        {
            game.Thinking = null;
            thinking.Cancel.Cancel();
            game.Search = game.Search is { } search ? search with { Thinking = false } : null;
        }
    }

    private void CancelAllThinking()
    {
        foreach (GgsGame game in _games.Values)
        {
            StopThinking(game);
        }
    }

    private IGgsEngine Engine(int slot) => _engines[slot] ??= _engineFactory(slot);

    [GeneratedRegex(@"^\s*((?::\s*)?passw)\s+\S.*$", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex PasswordCommandRegex();
}
