using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Stello.Engine;

namespace Stello.FlipSight.LocalServer;

public sealed record LocalServerOptions
{
    /// <summary>0 for any free one.</summary>
    public int Port { get; init; }

    /// <summary>Use https with this certificate, as the site's own connector demands.</summary>
    public X509Certificate2? Certificate { get; init; }

    /// <summary>The time of each side in a game.</summary>
    public double ClockSeconds { get; init; } = 60;

    /// <summary>How long the server's own bots think about a move.</summary>
    public TimeSpan Delay { get; init; } = TimeSpan.FromSeconds(0.5);

    /// <summary>How long a bot's move travels, while its clock runs: a new length for every move, between these two.</summary>
    public (TimeSpan Least, TimeSpan Most) Travel { get; init; }

    /// <summary>A match is aborted if a bot makes no first move in this time.</summary>
    public TimeSpan FirstMove { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>A bot without a connection for this long loses its match.</summary>
    public TimeSpan Disconnected { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// As the site does: this long after a bot has connected, the check for lost connections still goes by when it was seen
    /// before, and ends a new match at once.
    /// </summary>
    public TimeSpan Unnoticed { get; init; }

    /// <summary>The automatic matching still takes a bot for online this long after its connection was lost.</summary>
    public TimeSpan Believed { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Like the site's automatic matching: a match for every bot that is online and doesn't play.</summary>
    public bool AutomaticMatches { get; init; }

    public TimeSpan Ping { get; init; } = TimeSpan.FromSeconds(10);

    public int Seed { get; init; } = 1;

    public Action<string>? Log { get; init; }
}

/// <summary>
/// A stand-in for FlipSight. Every token that starts with <c>fsbm_</c> is a bot, named after the rest of the token. Two bots
/// are always there: one plays the lowest-numbered legal square, as the test engine in the site's starter kit does, and one
/// plays at random.
/// </summary>
public sealed class FlipSightLocalServer : IAsyncDisposable
{
    public const int LowestSquareBot = 1, RandomBot = 2;

    private readonly LocalServerOptions _options;
    private readonly WebApplication _app;
    private readonly Lock _lock = new();
    private readonly Random _random;
    private readonly Dictionary<string, LocalBot> _byToken = [];
    private readonly List<LocalBot> _bots;
    private readonly Dictionary<int, LocalMatch> _matches = [];
    private readonly CancellationTokenSource _stop = new();
    private readonly List<string> _actions = [];
    private Task _loop = Task.CompletedTask;
    private int _nextId = 1000;
    private int _moveEvents;

    private FlipSightLocalServer(LocalServerOptions options)
    {
        _options = options;
        _random = new Random(options.Seed);
        _bots = [new LocalBot(LowestSquareBot, "Lowest square", true) { Rating = 900 }, new LocalBot(RandomBot, "Random", true) { Rating = 1000 }];
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrelHttpsConfiguration().ConfigureKestrel(k => k.ListenLocalhostOrAny(options));
        _app = builder.Build();
        _app.MapGet("/flipsight_api/bot-stream", StreamAsync);
        _app.MapGet("/flipsight/bot_match_api.php", GetStateAsync);
        _app.MapPost("/flipsight/bot_match_api.php", PostAsync);
    }

    /// <summary>The address to give Stello.</summary>
    public string Address { get; private set; } = "";

    /// <summary>Leaves out every n-th move event; 0 for none. The whole match comes a moment later, as on the real site.</summary>
    public int SkipEvery { get; set; }

    /// <summary>Sends every move event twice.</summary>
    public bool RepeatMoves { get; set; }

    /// <summary>Tokens the site no longer knows.</summary>
    public HashSet<string> RefusedTokens { get; } = [];

    /// <summary>The next moves are answered with 503: taken all the same, or not.</summary>
    public (int Count, bool Taken) FailMoves { get; set; }

    /// <summary>How late the answer to a challenge is; the match goes on in the meantime.</summary>
    public TimeSpan ChallengeDelay { get; set; }

    /// <summary>The next moves are refused as illegal, whatever they are.</summary>
    public int RefuseMoves { get; set; }

    /// <summary>Stops all pings and events, as a connection does that has got stuck.</summary>
    public bool IsSilent { get; set; }

    /// <summary>How often a stream was opened.</summary>
    public int Connections { get; private set; }

    /// <summary>The requests of the bots, e.g. <c>agent_accept 1001</c>.</summary>
    public IReadOnlyList<string> Actions
    {
        get
        {
            lock (_lock)
            {
                return [.. _actions];
            }
        }
    }

    public static async Task<FlipSightLocalServer> StartAsync(LocalServerOptions options)
    {
        var server = new FlipSightLocalServer(options);
        await server._app.StartAsync().ConfigureAwait(false);
        server.Address = server._app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First()
            .Replace("0.0.0.0", "localhost", StringComparison.Ordinal).Replace("[::]", "localhost", StringComparison.Ordinal).Replace("127.0.0.1", "localhost", StringComparison.Ordinal);
        server._loop = Task.Run(server.LoopAsync);
        return server;
    }

    /// <summary>The number of the bot with this token.</summary>
    public int BotId(string token)
    {
        lock (_lock)
        {
            return BotOf(token)!.Id;
        }
    }

    /// <summary>The bot is online: it has an open stream and has said how many threads it uses.</summary>
    public bool IsOnline(string token)
    {
        lock (_lock)
        {
            return BotOf(token)!.IsOnline;
        }
    }

    /// <summary>What the bot last told about its engine.</summary>
    public string? EnvironmentOf(string token)
    {
        lock (_lock)
        {
            return BotOf(token)!.Environment?.ToJsonString();
        }
    }

    /// <summary>One of the server's bots asks for a match; the other must accept it.</summary>
    public int Offer(int from, string token, bool automatic = false, string mode = "std")
    {
        lock (_lock)
        {
            return Create(_bots.First(b => b.Id == from), BotOf(token)!, automatic, mode).Id;
        }
    }

    /// <summary>
    /// The automatic matching picks the bot as the challenger, so the match starts without a question to it. Null if the bot
    /// gets no automatic matches: it plays, it is in practice mode, or it has been gone for a while.
    /// </summary>
    public int? StartAutomatic(string token)
    {
        lock (_lock)
        {
            LocalBot bot = BotOf(token)!;
            bool believed = bot.IsOnline || (bot.Environment is not null && bot.LostMs > 0 && NowMs - bot.LostMs < _options.Believed.TotalMilliseconds);
            if (!believed || bot.Practice || IsPlaying(bot))
            {
                return null;
            }

            LocalMatch match = Create(bot, _bots.First(b => b.Id == RandomBot), true, "std");
            Start(match);
            return match.Id;
        }
    }

    /// <summary>A person starts a game with the bot from an XOT opening; the server plays at random for the person.</summary>
    public int StartHumanGame(string token, bool botIsBlack, int round = 1, int? room = null)
    {
        lock (_lock)
        {
            LocalBot bot = BotOf(token)!;
            var match = new LocalMatch
            {
                Id = room ?? -_nextId++,
                Players = botIsBlack ? [bot, null] : [null, bot],
                Opening = RandomOpening(),
                Seconds = _options.ClockSeconds,
                Round = round,
            };
            _matches[match.Id] = match;
            Start(match);
            return match.Id;
        }
    }

    /// <summary>The person gives up.</summary>
    public void ResignHuman(int id)
    {
        lock (_lock)
        {
            LocalMatch match = _matches[id];
            match.Legs[0].Status = "stopped";
            End(match, "resign", match.Players[0] is null ? 1 : 0);
        }
    }

    /// <summary>Closes the open streams, with the reason the site would give or without one.</summary>
    public void CloseStreams(string? reason = null)
    {
        lock (_lock)
        {
            foreach (LocalBot bot in _bots.Where(b => b.Stream is not null))
            {
                if (reason is not null)
                {
                    bot.Stream!.Writer.TryWrite(Line(new JsonObject { ["type"] = "closing", ["reason"] = reason }));
                }

                bot.Stream!.Writer.TryComplete();
            }
        }
    }

    /// <summary>How a match stands: its status and why it ended.</summary>
    public (string Status, string? Reason, int? Winner, int Moves) StatusOf(int id)
    {
        lock (_lock)
        {
            LocalMatch match = _matches[id];
            return (match.Status, match.FinishReason, match.Winner, match.Legs.Sum(l => l.Now.History.Count));
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        CloseStreams();
        await _loop.ConfigureAwait(false);
        await _app.DisposeAsync().ConfigureAwait(false);
        _stop.Dispose();
    }

    private static long NowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    // ---- requests

    private LocalBot? BotOf(string token)
    {
        if (!token.StartsWith("fsbm_", StringComparison.Ordinal) || RefusedTokens.Contains(token))
        {
            return null;
        }

        if (!_byToken.TryGetValue(token, out LocalBot? bot))
        {
            _byToken[token] = bot = new LocalBot(100 + _byToken.Count, token["fsbm_".Length..], false);
            _bots.Add(bot);
        }

        return bot;
    }

    private LocalBot? BotOf(HttpContext context)
    {
        string header = context.Request.Headers.Authorization.ToString();
        lock (_lock)
        {
            return header.StartsWith("Bearer ", StringComparison.Ordinal) ? BotOf(header["Bearer ".Length..]) : null;
        }
    }

    private static Task ReplyAsync(HttpContext context, int status, JsonObject json)
    {
        json["ok"] ??= status == 200;
        json["server_now_ms"] = NowMs;
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json";
        return context.Response.WriteAsync(json.ToJsonString());
    }

    private static Task RefuseAsync(HttpContext context, int status, string error) => ReplyAsync(context, status, new JsonObject { ["error"] = error });

    private async Task StreamAsync(HttpContext context)
    {
        if (BotOf(context) is not { } bot)
        {
            await RefuseAsync(context, 401, "invalid bot credential").ConfigureAwait(false);
            return;
        }

        var stream = Channel.CreateUnbounded<string>();
        lock (_lock)
        {
            Connections++;
            if (bot.Stream is { } old)
            {
                old.Writer.TryWrite(Line(new JsonObject { ["type"] = "closing", ["reason"] = "replaced" }));
                old.Writer.TryComplete();
            }

            (bot.Stream, bot.OpenedMs) = (stream, NowMs);
            stream.Writer.TryWrite(Line(new JsonObject { ["type"] = "hello", ["bot_id"] = bot.Id, ["state_follows"] = true, ["api"] = 2, ["moves"] = true }));
            var matches = new JsonArray();
            foreach (LocalMatch match in _matches.Values.Where(m => m.Status is "pending" or "running" && m.Players.Contains(bot)))
            {
                int part = Array.IndexOf(match.Players, bot);
                matches.Add((JsonNode)match.ToJson(part));
                foreach (LocalLeg leg in match.Legs)
                {
                    leg.Told[part] = leg.SeenBy(part).History.Count;
                }
            }

            stream.Writer.TryWrite(Line(new JsonObject { ["type"] = "state", ["view"] = "agent", ["ok"] = true, ["scope"] = "active", ["bot"] = BotJson(bot), ["matches"] = matches }));
        }

        context.Response.ContentType = "application/x-ndjson";
        try
        {
            using var ended = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token, context.RequestAborted);
            Task<bool> next = stream.Reader.WaitToReadAsync(ended.Token).AsTask();
            while (true)
            {
                if (await Task.WhenAny(next, Task.Delay(_options.Ping, ended.Token)).ConfigureAwait(false) == next)
                {
                    if (!await next.ConfigureAwait(false))
                    {
                        break;
                    }

                    while (stream.Reader.TryRead(out string? line))
                    {
                        if (!IsSilent)
                        {
                            await context.Response.WriteAsync(line + "\n", ended.Token).ConfigureAwait(false);
                        }
                    }

                    next = stream.Reader.WaitToReadAsync(ended.Token).AsTask();
                }
                else if (!IsSilent)
                {
                    ended.Token.ThrowIfCancellationRequested();
                    await context.Response.WriteAsync(Line(new JsonObject { ["type"] = "ping" }) + "\n", ended.Token).ConfigureAwait(false);
                }

                await context.Response.Body.FlushAsync(ended.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // The bot has gone.
        }

        lock (_lock)
        {
            if (bot.Stream == stream)
            {
                bot.Stream = null;
                bot.LostMs = NowMs;
            }
        }
    }

    private Task GetStateAsync(HttpContext context)
    {
        if (context.Request.Query["action"] != "state" || context.Request.Headers.Authorization.Count > 0)
        {
            return RefuseAsync(context, 400, "unknown action");
        }

        lock (_lock)
        {
            if (int.TryParse(context.Request.Query["match_id"], out int id))
            {
                // Nobody sees a move here that is still hidden from a player; the server's own view is close enough.
                return ReplyAsync(context, 200, new JsonObject { ["matches"] = new JsonArray([.. _matches.Values.Where(m => m.Id == id).Select(m => (JsonNode)m.ToJson(-1))]) });
            }

            return ReplyAsync(context, 200, new JsonObject { ["bots"] = new JsonArray([.. _bots.Select(b => (JsonNode)BotJson(b))]) });
        }
    }

    private async Task PostAsync(HttpContext context)
    {
        if (BotOf(context) is not { } bot)
        {
            await RefuseAsync(context, 401, "invalid bot credential").ConfigureAwait(false);
            return;
        }

        JsonObject? request;
        try
        {
            request = await JsonSerializer.DeserializeAsync<JsonObject>(context.Request.Body).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            request = null;
        }

        string action = request?["action"]?.GetValue<string>() ?? "";
        if (action == "agent_move" && _options.Travel.Most > TimeSpan.Zero)
        {
            (TimeSpan least, TimeSpan most) = _options.Travel;
            await Task.Delay(least + ((most - least) * Random.Shared.NextDouble())).ConfigureAwait(false);
        }

        (int status, JsonObject json, string? lines) = Act(bot, action, request ?? []);
        if (action == "agent_challenge" && ChallengeDelay > TimeSpan.Zero)
        {
            await Task.Delay(ChallengeDelay).ConfigureAwait(false);
        }

        if (lines is not null)
        {
            context.Response.ContentType = "application/x-ndjson";
            await context.Response.WriteAsync(lines).ConfigureAwait(false);
            return;
        }

        await ReplyAsync(context, status, json).ConfigureAwait(false);
    }

    private (int Status, JsonObject Json, string? Lines) Act(LocalBot bot, string action, JsonObject request)
    {
        static (int, JsonObject, string?) No(int status, string error) => (status, new JsonObject { ["error"] = error }, null);

        lock (_lock)
        {
            int id = request["match_id"]?.GetValue<int>() ?? 0;
            _actions.Add(id == 0 ? action : $"{action} {id}");
            LocalMatch? match = _matches.GetValueOrDefault(id);
            int part = match is null ? -1 : Array.IndexOf(match.Players, bot);
            switch (action)
            {
                case "agent_environment":
                    bot.Environment = request["environment"]?.DeepClone().AsObject();
                    Say($"{bot.Name}: {bot.Environment?.ToJsonString()}");
                    return (200, new JsonObject { ["bot"] = BotJson(bot) }, null);

                case "agent_challenge":
                    int target = request["target_id"]?.GetValue<int>() ?? 0;
                    if (_bots.Find(b => b.Id == target) is not { } other || other == bot)
                    {
                        return No(409, "target bot not found");
                    }

                    if (!bot.IsOnline || !other.IsOnline)
                    {
                        return No(409, "both bots must be connected");
                    }

                    if (IsPlaying(bot) || IsPlaying(other))
                    {
                        return No(409, "bot busy");
                    }

                    LocalMatch created = Create(bot, other, false, request["game_mode"]?.GetValue<string>() ?? "std");
                    if (other.IsBuiltIn)
                    {
                        Start(created);
                    }

                    return (200, new JsonObject { ["match_id"] = created.Id }, null);

                case "agent_accept":
                case "agent_reject":
                    if (match is null || part != 1 || match.Status != "pending" || id < 1)
                    {
                        return No(409, "challenge expired or answered");
                    }

                    if (action == "agent_accept")
                    {
                        Start(match);
                    }
                    else
                    {
                        match.Status = "rejected";
                        Tell(match);
                    }

                    return (200, new JsonObject { ["match"] = new JsonObject { ["id"] = id, ["status"] = match.Status, ["bot_a"] = match.Players[0]?.Id, ["bot_b"] = match.Players[1]?.Id } }, null);

                case "agent_move":
                    return match is null || part < 0 ? No(409, "match not running") : TakeMove(match, part, request);

                case "agent_games":
                    long since = request["since"]?.GetValue<long>() ?? 0;
                    int max = request["max"]?.GetValue<int>() ?? 100;
                    return (200, [], string.Concat(bot.Records.Where(r => r.UpdatedMs >= since).OrderBy(r => r.UpdatedMs).Take(max).Select(r => r.Line + "\n")));

                case "agent_poll":
                    return No(410, "agent_poll was removed; use bot-stream");

                default:
                    return No(400, "unknown action");
            }
        }
    }

    private (int, JsonObject, string?) TakeMove(LocalMatch match, int part, JsonObject request)
    {
        (int, JsonObject, string?) No(int status, string error)
        {
            Say($"match {match.Id}: {error} for {request.ToJsonString()}");
            _actions.Add($"error {error}");
            return (status, new JsonObject { ["error"] = error }, null);
        }

        int number = request["leg"]?.GetValue<int>() ?? -1;
        if (match.Status != "running" || number < 0 || number >= match.Legs.Count)
        {
            return No(409, "match not running");
        }

        if (match.IsHuman && (request["round_no"]?.GetValue<int>() != match.Round || request["room_created_at"]?.GetValue<string>() != match.RoomCreatedAt))
        {
            return No(409, "stale room revision");
        }

        LocalLeg leg = match.Legs[number];
        LegState seen = leg.SeenBy(part);
        if (!leg.IsActive)
        {
            return No(409, "leg_finished");
        }

        if (request["revision"]?.GetValue<long>() != seen.Revision)
        {
            return No(409, "stale_revision");
        }

        if (leg.ToMove != part || leg.Hidden is not null)
        {
            return No(409, "not_your_turn");
        }

        Move? move = ReadMove(request["move"]);
        if (RefuseMoves > 0 || move?.Square is not { } square || !leg.Now.Board.IsLegal(leg.Now.Turn, square))
        {
            RefuseMoves = Math.Max(0, RefuseMoves - 1);
            return No(409, "illegal_move");
        }

        if (FailMoves.Count > 0)
        {
            bool taken = FailMoves.Taken;
            FailMoves = (FailMoves.Count - 1, taken);
            if (taken)
            {
                Play(match, leg, square, null);
            }

            return (503, new JsonObject { ["error"] = "bot match storage unavailable" }, null);
        }

        Play(match, leg, square, request["eval"] is { } eval && !match.IsHuman ? eval.GetValue<double>() : null);
        return (200, new JsonObject { ["match_id"] = match.Id, ["status"] = match.Status, ["leg"] = number, ["revision"] = leg.Now.Revision, ["turn"] = leg.Now.Turn == Player.Black ? 1 : 2 }, null);
    }

    private static Move? ReadMove(JsonNode? node)
    {
        if (node is null)
        {
            return null;
        }

        return node.GetValueKind() == JsonValueKind.Number
            ? node.GetValue<int>() is >= 0 and < 64 and var index ? new Move(new Square(index)) : null
            : Move.TryParse(node.GetValue<string>(), out Move? move) ? move : null;
    }

    // ---- matches

    private bool IsPlaying(LocalBot bot) => !bot.IsBuiltIn && _matches.Values.Any(m => m.Status is "running" or "pending" && m.Players.Contains(bot));

    private LocalMatch Create(LocalBot from, LocalBot to, bool automatic, string mode)
    {
        var match = new LocalMatch
        {
            Id = _nextId++,
            Players = [from, to],
            Opening = RandomOpening(),
            Mode = mode,
            Seconds = _options.ClockSeconds,
            Automatic = automatic,
            Rated = !from.Practice && !to.Practice,
            ExpiresMs = NowMs + 120_000,
        };
        _matches[match.Id] = match;
        if (!to.IsBuiltIn)
        {
            Tell(match);
        }

        return match;
    }

    private List<Move> RandomOpening()
    {
        while (true)
        {
            Board board = Board.Initial;
            Player turn = Player.Black;
            var moves = new List<Move>();
            while (moves.Count < 8 && Square.InMask(board.LegalMoves(turn)).ToArray() is { Length: > 0 } legal)
            {
                Square square = legal[_random.Next(legal.Length)];
                moves.Add(new Move(square));
                board = board.Play(turn, square);
                turn = turn.Opponent();
            }

            if (moves.Count == 8 && board.HasLegalMove(turn))
            {
                return moves;
            }
        }
    }

    private void Start(LocalMatch match)
    {
        Board board = Board.Initial;
        Player turn = Player.Black;
        var history = new List<(Player, Move, double?, long)>();
        foreach (Move move in match.Opening)
        {
            board = board.Play(turn, move.Square!.Value);
            history.Add((turn, move, null, 0));
            turn = turn.Opponent();
        }

        long now = NowMs;
        double clock = match.Seconds * 1000;
        for (int leg = 0; leg < (match.IsHuman ? 1 : 2); leg++)
        {
            match.Legs.Add(new LocalLeg(new LegState(board, turn, match.IsHuman ? history : [], clock, clock, now, 0), leg));
        }

        (match.Status, match.StartedMs) = ("running", now);
        for (int i = 0; i < 2; i++)
        {
            match.Before[i] = !match.Rated ? null : match.Seconds > 60 ? match.Players[i]?.LongRating : match.Players[i]?.Rating;
        }

        Say($"match {match.Id}: {match.Players[0]?.Name ?? "a person"} - {match.Players[1]?.Name ?? "a person"} starts");
        Tell(match);
    }

    /// <summary>The side to move plays a square; a forced pass is added.</summary>
    private void Play(LocalMatch match, LocalLeg leg, Square square, double? eval)
    {
        long now = NowMs;
        LegState before = leg.Now;
        double left = before.ClockOf(before.Turn) - (now - before.TurnStartedMs);
        if (left < 0)
        {
            TimeOut(match, leg);
            return;
        }

        Board board = before.Board.Play(before.Turn, square);
        Player next = before.Turn.Opponent();
        List<(Player, Move, double?, long)> history = [.. before.History, (before.Turn, new Move(square), eval, now)];
        if (!board.HasLegalMove(next) && board.HasLegalMove(before.Turn))
        {
            history.Add((next, Move.Pass, null, now));
            next = before.Turn;
        }

        leg.Now = new LegState(board, next, history,
            before.Turn == Player.Black ? left : before.Black, before.Turn == Player.White ? left : before.White, now, before.Revision + 1);
        int mover = before.Turn == Player.Black ? leg.BlackParticipant : 1 - leg.BlackParticipant;
        bool ended = board.IsGameOver;
        if (ended)
        {
            leg.Status = "finished";
        }

        // A game that is ahead waits, and its last move stays hidden from the opponent, until the other one has as many moves.
        LocalLeg? other = match.Legs.Find(l => l != leg && l.IsActive);
        if (!ended && other is not null && leg.Now.History.Count > other.Now.History.Count)
        {
            leg.Hidden = (1 - mover, before);
        }

        foreach (LocalLeg waiting in match.Legs.Where(l => l.Hidden is not null))
        {
            LocalLeg? ahead = match.Legs.Find(l => l != waiting && l.IsActive);
            if (ahead is null || ahead.Now.History.Count >= waiting.Now.History.Count)
            {
                waiting.Hidden = null;
                waiting.Now = waiting.Now with { TurnStartedMs = now };
            }
        }

        AfterMove(match, ended);
    }

    private void TimeOut(LocalMatch match, LocalLeg leg)
    {
        Say($"match {match.Id} game {match.Legs.IndexOf(leg) + 1}: {leg.Now.Turn} is out of time");
        _actions.Add("timeout");
        leg.Status = "timeout";
        leg.Judged = leg.Now.Turn == Player.Black ? (0, 64) : (64, 0);
        leg.Now = leg.Now with { Revision = leg.Now.Revision + 1 };
        foreach (LocalLeg other in match.Legs.Where(l => l.Hidden is not null))
        {
            other.Hidden = null;
            other.Now = other.Now with { TurnStartedMs = NowMs };
        }

        AfterMove(match, true);
    }

    private void AfterMove(LocalMatch match, bool gameEnded)
    {
        match.Revision++;
        if (match.Legs.All(l => !l.IsActive))
        {
            foreach (LocalLeg leg in match.Legs)
            {
                (int black, int white) = leg.Score;
                match.Totals[leg.BlackParticipant] += black;
                match.Totals[1 - leg.BlackParticipant] += white;
            }

            int timeouts = match.Legs.Count(l => l.Status == "timeout");
            End(match, timeouts == 0 ? "discs" : timeouts == 1 ? "timeout" : "double_timeout",
                match.Totals[0] == match.Totals[1] ? null : match.Totals[0] > match.Totals[1] ? 0 : 1);
        }
        else if (gameEnded || match.IsHuman)
        {
            Tell(match);
        }
        else
        {
            TellMoves(match);
        }
    }

    private void End(LocalMatch match, string reason, int? winner, bool aborted = false)
    {
        (match.Status, match.FinishReason, match.Winner, match.FinishedMs) = (aborted ? "aborted" : "finished", reason, winner, NowMs);
        match.Revision++;
        foreach (LocalLeg leg in match.Legs)
        {
            leg.Hidden = null;
            leg.Status = leg.IsActive ? "stopped" : leg.Status;
        }

        if (match.Rated && !aborted)
        {
            for (int i = 0; i < 2; i++)
            {
                double expected = 1 / (1 + Math.Pow(10, (match.Before[1 - i]!.Value - match.Before[i]!.Value) / 400));
                match.After[i] = match.Before[i] + (20 * ((winner is null ? 0.5 : winner == i ? 1 : 0) - expected));
                if (match.Seconds > 60)
                {
                    match.Players[i]!.LongRating = match.After[i]!.Value;
                }
                else
                {
                    match.Players[i]!.Rating = match.After[i]!.Value;
                }
            }
        }

        for (int i = 0; i < 2; i++)
        {
            match.Players[i]?.Records.Add((match.FinishedMs, match.Record(i).ToJsonString()));
        }

        Say($"match {match.Id} over: {match.Totals[0]}-{match.Totals[1]}, {reason}");
        Tell(match);
    }

    /// <summary>The whole match for both bots.</summary>
    private void Tell(LocalMatch match)
    {
        match.ResendMs = null;
        for (int part = 0; part < 2; part++)
        {
            if (match.Players[part] is not { Stream: { } stream })
            {
                continue;
            }

            // A person's game has its record a moment later only.
            bool over = match.Status is "finished" or "aborted";
            stream.Writer.TryWrite(Line(new JsonObject { ["type"] = "match", ["view"] = "agent", ["match"] = match.ToJson(part, over && !match.IsHuman) }));
            foreach (LocalLeg leg in match.Legs)
            {
                leg.Told[part] = leg.SeenBy(part).History.Count;
            }
        }
    }

    /// <summary>The new moves only, to those who may see them.</summary>
    private void TellMoves(LocalMatch match)
    {
        for (int part = 0; part < 2; part++)
        {
            if (match.Players[part] is not { Stream: { } stream })
            {
                continue;
            }

            for (int i = 0; i < match.Legs.Count; i++)
            {
                LocalLeg leg = match.Legs[i];
                LegState seen = leg.SeenBy(part);
                int told = leg.Told[part];
                if (seen.History.Count <= told)
                {
                    continue;
                }

                leg.Told[part] = seen.History.Count;
                if (SkipEvery > 0 && ++_moveEvents % SkipEvery == 0)
                {
                    match.ResendMs = NowMs + 300;
                    continue;
                }

                for (int copy = 0; copy < (RepeatMoves ? 2 : 1); copy++)
                {
                    stream.Writer.TryWrite(Line(new JsonObject
                    {
                        ["type"] = "move",
                        ["view"] = "agent",
                        ["match_id"] = match.Id,
                        ["leg"] = i,
                        ["index"] = told,
                        ["moves"] = new JsonArray([.. seen.History.Skip(told).Select(m => (JsonNode)(m.Move.Square?.ToString() ?? "pass"))]),
                        ["turn"] = seen.Turn == Player.Black ? 1 : 2,
                        ["revision"] = seen.Revision,
                        ["clocks_ms"] = new JsonArray(Math.Round(seen.Black), Math.Round(seen.White)),
                        ["turn_started_ms"] = seen.TurnStartedMs,
                    }));
                }
            }
        }
    }

    // ---- what happens without a request

    private async Task LoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            lock (_lock)
            {
                long now = NowMs;
                foreach (LocalMatch match in _matches.Values.Where(m => m.Status is "running" or "pending").ToList())
                {
                    Look(match, now);
                }

                if (_options.AutomaticMatches)
                {
                    foreach (LocalBot bot in _bots.Where(b => !b.IsBuiltIn && b.IsOnline && !b.Practice && !IsPlaying(b)).ToList())
                    {
                        Create(_bots[_random.Next(2)], bot, true, "std");
                    }
                }
            }

            try
            {
                await Task.Delay(5, _stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private void Look(LocalMatch match, long now)
    {
        if (match.Status == "pending")
        {
            if (now > match.ExpiresMs)
            {
                match.Status = "expired";
                Tell(match);
            }

            return;
        }

        if (now > match.ResendMs)
        {
            Tell(match);
        }

        for (int part = 0; part < 2; part++)
        {
            if (match.Players[part] is not { IsBuiltIn: false } bot || match.IsHuman)
            {
                continue;
            }

            bool unnoticed = bot.IsConnected && now - bot.OpenedMs < _options.Unnoticed.TotalMilliseconds;
            if ((!bot.IsConnected && now - Math.Max(bot.LostMs, match.StartedMs) > _options.Disconnected.TotalMilliseconds)
                || (unnoticed && now - bot.LostMs > _options.Disconnected.TotalMilliseconds))
            {
                End(match, "disconnect", 1 - part);
                return;
            }

            // The first two moves of the games are one of each bot.
            if (now - match.StartedMs > _options.FirstMove.TotalMilliseconds && match.Legs.Any(l => l.IsActive && l.Now.History.Count == 0 && l.ToMove == part))
            {
                End(match, "no_first_move", null, aborted: true);
                return;
            }
        }

        foreach (LocalLeg leg in match.Legs.Where(l => l is { IsActive: true, Hidden: null }).ToList())
        {
            if (match.Status != "running" || !leg.IsActive || leg.Hidden is not null)
            {
                continue;
            }

            if (now - leg.Now.TurnStartedMs > leg.Now.ClockOf(leg.Now.Turn))
            {
                TimeOut(match, leg);
            }
            else if (match.Players[leg.ToMove] is null or { IsBuiltIn: true } && now - leg.Now.TurnStartedMs >= _options.Delay.TotalMilliseconds)
            {
                Square[] legal = [.. Square.InMask(leg.Now.Board.LegalMoves(leg.Now.Turn))];
                bool lowest = match.Players[leg.ToMove]?.Id == LowestSquareBot;
                Play(match, leg, lowest ? legal[0] : legal[_random.Next(legal.Length)], match.IsHuman ? null : lowest ? 0.5 : _random.Next(-8, 9));
            }
        }
    }

    private JsonObject BotJson(LocalBot bot) => new()
    {
        ["id"] = bot.Id,
        ["name"] = bot.Name,
        ["is_builtin"] = bot.IsBuiltIn,
        ["online"] = bot.IsOnline,
        ["max_games"] = 1,
        ["games_now"] = bot.IsBuiltIn ? 0 : _matches.Values.Count(m => m.Status == "running" && m.Players.Contains(bot)),
        ["supported_games"] = new JsonArray("std"),
        ["accept_bot_challenges"] = true,
        ["auto_match"] = true,
        ["rating"] = new JsonObject { ["rating"] = Math.Round(bot.Rating, 4), ["rd"] = 80 },
        ["variant_ratings"] = new JsonObject { ["std3"] = new JsonObject { ["rating"] = Math.Round(bot.LongRating, 4), ["rd"] = 90 } },
        ["env"] = new JsonObject { ["threads_total"] = bot.Environment?["threads_total"]?.DeepClone() ?? (bot.IsBuiltIn ? 1 : null), ["cpu"] = bot.Environment?["cpu"]?.DeepClone() },
    };

    private static string Line(JsonObject json)
    {
        json["server_now_ms"] = NowMs;
        return json.ToJsonString();
    }

    private void Say(string text) => _options.Log?.Invoke(text);
}

internal static class KestrelExtensions
{
    public static void ListenLocalhostOrAny(this Microsoft.AspNetCore.Server.Kestrel.Core.KestrelServerOptions kestrel, LocalServerOptions options) =>
        kestrel.Listen(System.Net.IPAddress.Loopback, options.Port, listen =>
        {
            if (options.Certificate is { } certificate)
            {
                listen.UseHttps(certificate);
            }
        });
}
