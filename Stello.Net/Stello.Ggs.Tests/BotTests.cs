using System.Text.RegularExpressions;
using Stello.Engine;

namespace Stello.Ggs.Tests;

public class BotTests
{
    private const string Initial = """
        |   A B C D E F G H
        | 1 - - - - - - - - 1
        | 2 - - - - - - - - 2
        | 3 - - - - - - - - 3
        | 4 - - - O * - - - 4
        | 5 - - - * O - - - 5
        | 6 - - - - - - - - 6
        | 7 - - - - - - - - 7
        | 8 - - - - - - - - 8
        |   A B C D E F G H
        |
        |* to move
        """;

    [Fact]
    public async Task Logging_in_sends_the_login_password_and_service_setup()
    {
        var settings = new GgsSettings { Open = 3, AcceptGlobalRequests = false, AcceptRated = true };
        await using var h = new BotHarness("stello", settings);
        await h.Bot.ConnectAsync();
        Assert.Equal(GgsStatus.LoggingIn, h.Bot.Status);

        h.Connection.Deliver(": Enter login (yours, or one you'd like to use).");
        h.Connection.Deliver(": Enter your password.");
        h.Connection.Deliver("READY");

        Assert.Equal(GgsStatus.Ready, h.Bot.Status);
        Assert.Equal(
            ["stello", "********", "vt100 -", "bell -t -tc -tg -n -nc -ng -ni -nn", "verbose -news -faq -help -ack", "chann + .chat", "chann + .tourney",
             "tell /os trust +", "tell /os client -", "tell /os rated +", "tell /os request -", "tell /os open 3", "tell /os stored", "tell /os history", "tell /td tourneys"],
            h.TakeSent());
        await WaitFor(() => h.Connection.Sent.Contains("secret"));
    }

    [Fact]
    public async Task A_wrong_password_stops_without_reconnecting()
    {
        await using var h = new BotHarness();
        await h.Bot.ConnectAsync();
        h.Connection.Deliver(": Enter login (yours, or one you'd like to use).");
        h.Connection.Deliver(": Enter your password.");
        h.Connection.Deliver(": ERR wrong password");
        await WaitFor(() => h.Bot.Status == GgsStatus.Disconnected);
    }

    [Fact]
    public async Task Stello_plays_when_it_is_to_move_and_waits_otherwise()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();
        h.Engines[0].Script.Enqueue("d3");

        h.Connection.Deliver(Join(".5", "8", "stello", "ant"));
        List<string> sent = h.TakeSent();
        Assert.Single(sent);
        Assert.Matches(@"^tell /os play \.5 D3/1\.50/\d+\.\d\d$", sent[0]);
        Assert.Equal(TimeSpan.FromSeconds(110), h.Engines[0].Requests[0].TimeLeft);
        Assert.True(h.Engines[0].Requests[0].UseBook);

        // Our own move comes back as an update with the opponent to move: nothing to do.
        h.Connection.Deliver(Update(".5", "8", 1, "D3", "stello", "ant", Board.Initial.Play(Player.Black, Square.At(3, 2)), Player.White));
        Assert.Empty(h.TakeSent());
        Assert.Single(h.Engines[0].Requests);
    }

    [Fact]
    public async Task Stello_sends_a_pass_when_it_has_no_move()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();

        // a1 White, b1 Black: White can play c1, Black (Stello, to move) has no move.
        var board = new Board(Square.At(1, 0).Bit, Square.At(0, 0).Bit);
        Assert.False(board.HasLegalMove(Player.Black));
        Assert.True(board.HasLegalMove(Player.White));

        h.Connection.Deliver(Join(".6", "8", "stello", "ant", board, Player.Black));
        Assert.Equal(["tell /os play .6 pass"], h.TakeSent());
        Assert.Empty(h.Engines[0].Requests);
    }

    [Fact]
    public async Task A_komi_game_sends_a_move_with_an_eval_before_colours_are_set()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();
        h.Engines[0].Script.Enqueue("f5");
        h.Engines[0].Eval = -2;

        h.Connection.Deliver(Join(".7", "8k", "stello", "ant", colors: "??"));
        List<string> sent = h.TakeSent();
        Assert.Single(sent);
        Assert.Matches(@"^tell /os play \.7 F5/-2\.00/", sent[0]);

        // A second message for the same undecided join does not send another komi move.
        h.Connection.Deliver(Join(".7", "8k", "stello", "ant", colors: "??"));
        Assert.Single(h.TakeSent());
    }

    [Fact]
    public async Task In_a_synchro_match_each_game_has_its_own_engine()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();
        h.Connection.Deliver("/os: + match .31 1720 ant 1720 stello s8 U");
        Assert.Equal(["tell /os open 0"], h.TakeSent());

        // .31.0: Stello is White (waits); .31.1: Stello is Black (plays with engine 1).
        h.Connection.Deliver(Join(".31.0", "s8", "ant", "stello"));
        h.Connection.Deliver(Join(".31.1", "s8", "stello", "ant"));

        List<string> sent = h.TakeSent();
        Assert.Single(sent);
        Assert.StartsWith("tell /os play .31.1 ", sent[0]);
        Assert.Empty(h.Engines[0].Requests);
        Assert.Single(h.Engines[1].Requests);
        Assert.Equal(1, h.Engines[0].NewGames);
        Assert.Equal(1, h.Engines[1].NewGames);
    }

    [Theory]
    [InlineData("8", 24, 24)]
    [InlineData("s8", 24, 12)]
    [InlineData("s8r16", 7, 3)]
    [InlineData("s8", 1, 1)]
    public async Task Each_game_of_a_synchro_match_always_gets_half_the_threads(string type, int threads, int expected)
    {
        await using var h = new BotHarness(settings: new GgsSettings { Threads = threads });
        await h.LoginAsync();

        // The other game is idle (Stello waits in it), yet the search still gets only half.
        string id = type.StartsWith('s') ? ".32.1" : ".32";
        if (type.StartsWith('s'))
        {
            h.Connection.Deliver(Join(".32.0", type, "ant", "stello"));
        }

        h.Connection.Deliver(Join(id, type, "stello", "ant"));
        GgsThinkRequest request = Assert.Single(h.Engines.SelectMany(e => e.Requests));
        Assert.Equal(expected, request.Threads);
    }

    [Fact]
    public async Task Requests_are_accepted_or_declined_by_the_policy()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();

        h.Connection.Deliver("/os: +  .50 1800.0 ant      02:00//02:00       10 U 1720.0 stello");
        Assert.Equal(["tell /os decline .50", "tell ant I only play on an 8x8 board"], h.TakeSent());

        h.Connection.Deliver("/os: +  .51 1800.0 ant      02:00//02:00       8a U 1720.0 stello");
        Assert.Equal(["tell /os decline .51", "tell ant I don't play anti games"], h.TakeSent());

        h.Connection.Deliver("/os: +  .52 1800.0 ant      10:00//02:00       8 U 1720.0 stello   01:00//02:00");
        Assert.Equal(["tell /os decline .52", "tell ant I only play games with equal clocks"], h.TakeSent());

        h.Connection.Deliver("/os: +  .53 1800.0 ant      00:30//02:00       8 U 1720.0 stello");
        Assert.Equal(["tell /os decline .53", "tell ant My clock must be at least 01:00"], h.TakeSent());

        // Someone else's request and global requests (request -) are left alone.
        h.Connection.Deliver("/os: +  .54 1800.0 ant      05:00//02:00        8 U 1700.0 bob");
        h.Connection.Deliver("/os: +  .55 1800.0 ant      05:00//02:00        8 U *      *");
        Assert.Empty(h.TakeSent());

        h.Connection.Deliver("/os: +  .56 1800.0 ant      05:00//02:00      s8r16 R 1720.0 stello");
        Assert.Equal(["tell /os accept .56"], h.TakeSent());

        // Waiting for that match: the next request waits too.
        h.Connection.Deliver("/os: +  .57 1800.0 bob      05:00//02:00        8 U 1720.0 stello");
        Assert.Empty(h.TakeSent());
        Assert.Contains(h.Bot.Requests, r => r.Id == ".57");

        h.Connection.Deliver("/os: -  .57 1800.0 bob      05:00//02:00        8 U 1720.0 stello");
        Assert.DoesNotContain(h.Bot.Requests, r => r.Id == ".57");
    }

    [Fact]
    public async Task Without_auto_accept_requests_are_only_listed()
    {
        await using var h = new BotHarness("stello", new GgsSettings { AutoAccept = false });
        await h.LoginAsync();
        h.Connection.Deliver("/os: +  .60 1800.0 ant      05:00//02:00        8 U 1720.0 stello");
        Assert.Empty(h.TakeSent());
        Assert.Single(h.Bot.Requests);

        h.Bot.AcceptRequest(".60");
        Assert.Equal(["tell /os accept .60"], h.TakeSent());
    }

    [Fact]
    public async Task A_finished_match_reports_its_games()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();
        h.Connection.Deliver("/os: + match .8 1720 stello 1800 ant 8 R");
        h.Connection.Deliver(Join(".8", "8", "stello", "ant"));
        h.TakeSent();

        h.Connection.Deliver("/os: - match .8 1720 stello 1800 ant 8 R +12.00");
        GgsGameRecord record = Assert.Single(h.Finished);
        Assert.Equal(".8", record.Id);
        Assert.Equal(12.0, record.BlackResult);
        Assert.True(record.Rated);
        Assert.Equal("Black", record.StelloColorName);

        // Stello's move was sent, but a record holds only the moves the server confirmed in updates.
        Assert.Empty(record.Moves);
        Assert.Empty(h.Bot.Games);
        Assert.Contains("tell /os open 2", h.TakeSent());
    }

    [Fact]
    public async Task After_a_match_with_a_game_to_learn_Stello_takes_no_new_games_until_the_book_is_updated()
    {
        await using var h = new BotHarness("stello", new GgsSettings { AcceptGlobalRequests = true });
        h.Bot.HoldsForLearning = _ => true;
        await h.LoginAsync();
        h.Connection.Deliver("/os: + match .8 1720 stello 1800 ant 8 R");
        h.Connection.Deliver(Join(".8", "8", "stello", "ant"));
        h.TakeSent();

        h.Connection.Deliver("/os: - match .8 1720 stello 1800 ant 8 R +12.00");
        Assert.Single(h.Finished);
        Assert.Equal(["tell /os open 0", "tell /os stored"], h.TakeSent());
        Assert.NotNull(h.Bot.LearningStatus);

        // A request that still reaches Stello is declined; Accept and Seek are refused; a global request waits.
        h.Connection.Deliver("/os: +  .61 1800.0 ant      05:00//02:00        8 U 1720.0 stello");
        Assert.Equal(["tell /os decline .61", "tell ant I'm updating my opening book; please ask again in a few minutes"], h.TakeSent());
        h.Connection.Deliver("/os: -  .61 1800.0 ant      05:00//02:00        8 U 1720.0 stello");
        h.Connection.Deliver("/os: +  .62 1800.0 bob      05:00//02:00        8 U *      *");
        h.Bot.AcceptRequest(".62");
        h.Bot.Seek("8", "05:00//02:00", "ant");
        h.Bot.SetLearningStatus("Learning .8: 3/40 positions searched");
        Assert.Empty(h.TakeSent());

        // The updated book is in use: open again, and take the global request that is still open.
        h.Bot.SetLearningStatus(null);
        Assert.Null(h.Bot.LearningStatus);
        Assert.Equal(["tell /os open 2", "tell /os accept .62"], h.TakeSent());
    }

    [Theory]
    [InlineData("8", "", true)]
    [InlineData("s8r20", "ant", true)]
    [InlineData("8k", "", true)]
    [InlineData("10", "", false)]
    [InlineData("s88", "ant", false)]
    [InlineData("8a", "", false)]
    [InlineData("s8ka", "ant", false)]
    [InlineData("8x", "", false)]
    public async Task Seek_asks_only_for_games_Stello_can_play(string type, string opponent, bool asked)
    {
        await using var h = new BotHarness();
        var errors = new List<string>();
        h.Bot.Traffic += t => { if (t.Kind == GgsTrafficKind.Error) errors.Add(t.Text); };
        await h.LoginAsync();
        h.TakeSent();

        h.Bot.Seek(type, "05:00//02:00", opponent);

        string target = opponent.Length == 0 ? "" : " " + opponent;
        string[] expected = asked ? [$"tell /os ask {type} 05:00//02:00{target}"] : [];
        Assert.Equal(expected, h.TakeSent());
        Assert.Equal(asked ? 0 : 1, errors.Count);
    }

    [Fact]
    public async Task Accepting_by_hand_refuses_other_board_sizes_and_anti_games()
    {
        await using var h = new BotHarness("stello", new GgsSettings { AutoAccept = false });
        var errors = new List<string>();
        h.Bot.Traffic += t => { if (t.Kind == GgsTrafficKind.Error) errors.Add(t.Text); };
        await h.LoginAsync();
        h.Connection.Deliver("/os: +  .70 1800.0 bob      05:00//02:00       10 U *      *");
        h.Connection.Deliver("/os: +  .71 1800.0 bob      05:00//02:00       8a U *      *");
        h.Connection.Deliver("/os: +  .72 1800.0 bob      05:00//02:00        8 U *      *");
        h.TakeSent();

        h.Bot.AcceptRequest(".70");
        h.Bot.AcceptRequest(".71");
        Assert.Empty(h.TakeSent());
        Assert.Equal(2, errors.Count);

        h.Bot.AcceptRequest(".72");
        Assert.Equal(["tell /os accept .72"], h.TakeSent());
    }

    [Fact]
    public async Task Without_learning_a_finished_match_opens_again_at_once()
    {
        await using var h = new BotHarness("stello", new GgsSettings { LearnFromGames = false });
        h.Bot.HoldsForLearning = _ => true;
        await h.LoginAsync();
        h.Connection.Deliver("/os: + match .9 1720 stello 1800 ant 8 R");
        h.Connection.Deliver(Join(".9", "8", "stello", "ant"));
        h.TakeSent();

        h.Connection.Deliver("/os: - match .9 1720 stello 1800 ant 8 R +12.00");
        Assert.Equal(["tell /os open 2", "tell /os stored"], h.TakeSent());
        Assert.Null(h.Bot.LearningStatus);
    }

    [Fact]
    public async Task Replaying_a_captured_synchro_match_plays_the_same_moves()
    {
        // The asker side of a captured s8 and s8r16 match: feed what GGS sent, let the bot answer with the moves the
        // capture played (scripted per engine), and check that it sends the same plays in the same order.
        Capture capture = Capture.Load("capture-synchro-asker.txt");
        var expected = capture.Sent.Where(s => s.StartsWith("tell /os play ", StringComparison.Ordinal)).ToList();

        await using var h = new BotHarness("stlcap1", new GgsSettings { AutoAccept = false });
        await h.LoginAsync();
        foreach (string play in expected)
        {
            Match m = Regex.Match(play, @"^tell /os play (\S+) (\S+)$");
            // Passes are sent by the bot itself, without asking the engine.
            if (m.Groups[2].Value != "pass")
            {
                h.Engines[m.Groups[1].Value.EndsWith(".1", StringComparison.Ordinal) ? 1 : 0].Script.Enqueue(m.Groups[2].Value);
            }
        }

        foreach (GgsMessage message in capture.Messages())
        {
            h.Connection.Deliver(message);
        }

        List<string> plays = h.TakeSent()
            .Where(s => s.StartsWith("tell /os play ", StringComparison.Ordinal))
            .Select(s => Regex.Replace(s, @"/[^ ]*$", ""))
            .ToList();
        Assert.Equal(expected, plays);
        Assert.Equal(4, h.Finished.Count);
        Assert.All(h.Finished, game => Assert.True(game.Complete));
        Assert.Equal([0.0, -2.0, -10.0, 20.0], h.Finished.Select(g => g.BlackResult!.Value));

        // The clock settings come from the request (the joins at move 0 show running clocks, e.g. 01:59).
        Assert.All(h.Finished, game => Assert.Equal("02:00//02:00", game.BlackClock?.FormatSetting()));
        Assert.All(h.Finished, game => Assert.Equal("02:00//02:00", game.WhiteClock?.FormatSetting()));
    }

    [Fact]
    public async Task A_lost_connection_reconnects_after_a_delay()
    {
        var time = new ManualTime();
        var connections = new List<FakeConnection>();
        var settings = new GgsSettings { Login = "stello", Password = "x" };
        var engine = new FakeEngine();
        await using var bot = new GgsBot(settings, () => { var c = new FakeConnection(); connections.Add(c); return c; }, _ => engine, time);
        await bot.ConnectAsync();
        connections[0].Deliver(": Enter login (yours, or one you'd like to use).");
        connections[0].Deliver(": Enter your password.");
        connections[0].Deliver("READY");
        Assert.Equal(GgsStatus.Ready, bot.Status);

        connections[0].Close(new IOException("reset"));
        Assert.Equal(GgsStatus.WaitingToReconnect, bot.Status);

        time.Advance(TimeSpan.FromSeconds(5));
        await WaitFor(() => connections.Count == 2);
        await WaitFor(() => bot.Status == GgsStatus.LoggingIn);
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (int i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    internal static string Join(string id, string type, string black, string white, Board? board = null, Player toMove = Player.Black, string colors = "*O")
    {
        string position = board is { } b ? Position(b, toMove) : Initial;
        return $"""
            /os: join {id} {type} K?
            |0 move(s)
            |  0: PASS
            |{black,-8} (1720.0 {colors[0]}) 02:00,0:0//02:00,0:0
            |{white,-8} (1800.0 {colors[1]}) 02:00,0:0//02:00,0:0
            |
            {position}
            """;
    }

    internal static string Update(string id, string type, int number, string move, string black, string white, Board board, Player toMove) => $"""
        /os: update {id} {type} K?
        |{number,3}: {move}
        |{black,-8} (1720.0 *) 01:58,1:0//02:00,1:0
        |{white,-8} (1800.0 O) 02:00,0:0//02:00,0:0
        |
        {Position(board, toMove)}
        """;

    private static string Position(Board board, Player toMove)
    {
        var lines = new List<string> { "|   A B C D E F G H" };
        for (int row = 0; row < 8; row++)
        {
            string squares = string.Concat(Enumerable.Range(0, 8).Select(c => board[Square.At(c, row)] switch
            {
                Player.Black => " *",
                Player.White => " O",
                _ => " -",
            }));
            lines.Add($"| {row + 1}{squares} {row + 1}");
        }

        lines.Add("|   A B C D E F G H");
        lines.Add("|");
        lines.Add(toMove == Player.Black ? "|* to move" : "|O to move");
        return string.Join('\n', lines);
    }

    /// <summary>A clock the test advances by hand.</summary>
    private sealed class ManualTime : TimeProvider
    {
        private readonly List<(DateTimeOffset Due, TimerCallback Callback, object? State)> _timers = [];
        private DateTimeOffset _now = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public override long GetTimestamp() => _now.UtcTicks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new Timer(this);
            if (dueTime != Timeout.InfiniteTimeSpan && period == Timeout.InfiniteTimeSpan)
            {
                _timers.Add((_now + dueTime, callback, state));
            }

            return timer;
        }

        public void Advance(TimeSpan by)
        {
            _now += by;
            foreach (var due in _timers.Where(t => t.Due <= _now).ToList())
            {
                _timers.Remove(due);
                due.Callback(due.State);
            }
        }

        private sealed class Timer(ManualTime owner) : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose() => _ = owner;

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
