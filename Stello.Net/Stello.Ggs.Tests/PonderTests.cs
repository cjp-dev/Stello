using System.Globalization;
using Stello.Engine;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.Tests;

/// <summary>Searching in the opponent's time: when it starts and stops, and that it never makes a move.</summary>
public class PonderTests
{
    private static readonly GgsPonderStatus Status = new(new Move(Square.Parse("c3")), 1.25, ScoreKind.Heuristic, 24, 50_000_000, TimeSpan.FromSeconds(2), 58);

    private static readonly Board AfterD3 = Board.Initial.Play(Player.Black, Square.Parse("d3"));

    private static readonly Board AfterC3 = AfterD3.Play(Player.White, Square.Parse("c3"));

    [Fact]
    public async Task Stello_ponders_from_its_own_move_until_the_reply()
    {
        await using BotHarness h = await InGame();
        Assert.Empty(h.Engines[0].Ponders);

        h.Connection.Deliver(BotTests.Update(".5", "8", 1, "D3", "stello", "ant", AfterD3, Player.White));
        await WaitFor(() => h.Bot.Games[0].Ponder is not null);
        Assert.Equal(new GgsPonderRequest(AfterD3, Player.White, 8), Assert.Single(h.Engines[0].Ponders));
        Assert.Equal(Status, h.Bot.Games[0].Ponder);
        // The last search stays to be seen, and the ponder sent nothing.
        Assert.Equal((false, 10), (h.Bot.Games[0].Search!.Thinking, h.Bot.Games[0].Search!.Depth));
        Assert.Empty(h.TakeSent());

        h.Connection.Deliver(BotTests.Update(".5", "8", 2, "C3", "stello", "ant", AfterC3, Player.Black));
        await WaitFor(() => h.Engines[0].StoppedPonders == 1 && h.Sent.Count == 1);
        Assert.Null(h.Bot.Games[0].Ponder);
        Assert.StartsWith("tell /os play .5 ", Assert.Single(h.TakeSent()));
        Assert.Equal(2, h.Engines[0].Requests.Count);
        Assert.Single(h.Engines[0].Ponders);
    }

    [Fact]
    public async Task The_console_says_what_a_ponder_did()
    {
        await using BotHarness h = await InGame();
        var notes = new List<string>();
        h.Bot.Traffic += t =>
        {
            if (t.Kind == GgsTrafficKind.Note)
            {
                lock (notes)
                {
                    notes.Add(t.Text);
                }
            }
        };
        h.Connection.Deliver(BotTests.Update(".5", "8", 1, "D3", "stello", "ant", AfterD3, Player.White));
        await WaitFor(() => h.Engines[0].Ponders.Count == 1);
        h.Connection.Deliver(BotTests.Update(".5", "8", 2, "C3", "stello", "ant", AfterC3, Player.Black));
        await WaitFor(() => { lock (notes) { return notes.Any(n => n.StartsWith("Pondered")); } });
        Assert.Matches(@"^Pondered in \.5: \d+\.\d s, depth 24, 50\.0 million nodes; expected c3, right\.$", notes.Single(n => n.StartsWith("Pondered")));
    }

    [Fact]
    public async Task Each_game_of_a_synchro_match_ponders_on_its_own_half_of_the_threads()
    {
        await using BotHarness h = Harness();
        await h.LoginAsync();
        var thinking = new ManualResetEventSlim();
        h.Engines[1].Hold = thinking;
        h.Connection.Deliver("/os: + match .31 1720 ant 1720 stello s8 U");
        h.Connection.Deliver(BotTests.Join(".31.0", "s8", "ant", "stello"));
        h.Connection.Deliver(BotTests.Join(".31.1", "s8", "stello", "ant"));

        // Stello waits in the first game and thinks in the second at the same time.
        await WaitFor(() => h.Engines[0].Ponders.Count == 1 && h.Engines[1].Requests.Count == 1);
        Assert.Equal((4, 4), (h.Engines[0].Ponders[0].Threads, h.Engines[1].Requests[0].Threads));
        Assert.Equal(0, h.Engines[0].StoppedPonders);
        Assert.Empty(h.Engines[1].Ponders);
        thinking.Set();
    }

    [Fact]
    public async Task Nothing_is_pondered_with_the_setting_off()
    {
        await using BotHarness h = await InGame(new GgsSettings { Ponder = false });
        h.Connection.Deliver(BotTests.Update(".5", "8", 1, "D3", "stello", "ant", AfterD3, Player.White));
        Assert.Empty(h.Engines[0].Ponders);
    }

    [Fact]
    public async Task Switching_the_setting_off_stops_a_ponder()
    {
        await using BotHarness h = await Pondering();
        h.Bot.UpdateSettings(new GgsSettings { Login = "stello", Ponder = false });
        await WaitFor(() => h.Engines[0].StoppedPonders == 1);
        Assert.Null(h.Bot.Games[0].Ponder);
    }

    [Fact]
    public async Task Move_now_leaves_a_ponder_alone()
    {
        await using BotHarness h = await Pondering();
        h.Bot.MoveNow();
        await Task.Delay(50);
        Assert.Equal(0, h.Engines[0].StoppedPonders);
        Assert.NotNull(h.Bot.Games[0].Ponder);
    }

    [Fact]
    public async Task Disconnecting_stops_a_ponder()
    {
        await using BotHarness h = await Pondering();
        await h.Bot.DisposeAsync();
        await WaitFor(() => h.Engines[0].StoppedPonders == 1);
    }

    [Fact]
    public async Task The_end_of_the_game_stops_a_ponder()
    {
        await using BotHarness h = await Pondering();
        h.Connection.Deliver("/os: end .5 ( stello vs. ant ) +64.00 ant resigned");
        await WaitFor(() => h.Engines[0].StoppedPonders == 1);
        Assert.Single(h.Engines[0].Requests);
        Assert.Single(h.Engines[0].Ponders);
    }

    [Fact]
    public async Task A_finished_game_and_a_komi_game_without_colours_are_not_pondered()
    {
        await using BotHarness h = Harness();
        await h.LoginAsync();
        h.Connection.Deliver(BotTests.Join(".7", "8k", "stello", "ant", colors: "??"));
        await WaitFor(() => h.Engines[0].Requests.Count == 1);
        // Only black discs: nobody can move.
        h.Connection.Deliver(BotTests.Join(".5", "8", "stello", "ant", new Board(3, 0), Player.White));
        await Task.Delay(50);
        Assert.Empty(h.Engines[0].Ponders);
    }

    [Fact]
    public async Task A_ponder_that_fails_does_not_touch_the_game()
    {
        await using BotHarness h = await InGame();
        var errors = new List<string>();
        h.Bot.Traffic += t =>
        {
            if (t.Kind == GgsTrafficKind.Error)
            {
                errors.Add(t.Text);
            }
        };
        h.Engines[0].PonderFailure = new InvalidOperationException("no memory");
        h.Connection.Deliver(BotTests.Update(".5", "8", 1, "D3", "stello", "ant", AfterD3, Player.White));
        await WaitFor(() => errors.Count == 1);
        Assert.Equal("Pondering failed in .5: no memory", errors[0]);
        Assert.Null(h.Bot.Games[0].Ponder);

        h.Connection.Deliver(BotTests.Update(".5", "8", 2, "C3", "stello", "ant", AfterC3, Player.Black));
        await WaitFor(() => h.Sent.Count == 1);
    }

    [Fact]
    public async Task A_ponder_that_has_nothing_left_to_search_ends_by_itself()
    {
        await using BotHarness h = await InGame();
        h.Engines[0].KeepPondering = false;
        h.Connection.Deliver(BotTests.Update(".5", "8", 1, "D3", "stello", "ant", AfterD3, Player.White));
        await WaitFor(() => h.Engines[0].Ponders.Count == 1 && h.Bot.Games[0].Ponder is null);
        h.Connection.Deliver(BotTests.Update(".5", "8", 2, "C3", "stello", "ant", AfterC3, Player.Black));
        await WaitFor(() => h.Sent.Count == 1);
    }

    [Fact]
    public async Task The_app_shows_the_ponder_but_not_on_the_board()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        await using BotHarness h = await Pondering();
        GgsGameView view = h.Bot.Games[0];
        var game = new GameViewModel(view, "stello");
        Assert.Equal(
            ["Played: d3 +1.50 (depth 10 selective, 1,000 nodes, 0.0 s)", "Pondering: expects c3 +1.25 (depth 24 selective, 50,000,000 nodes, 2.0 s, 25.0 Mn/s)"],
            game.SearchInfo.Split('\n'));
        Assert.All(game.Squares, square => Assert.Equal("", square.BestValue));

        var status = new StatusViewModel(() => h.Bot.Games, () => (TimeSpan.Zero, 1L << 20), 8);
        status.Tick(DateTime.UtcNow);
        Assert.Equal((true, false, true, "50.0 M"), (status.HasSearch, status.IsThinking, status.IsPondering, status.Nodes));

        game.Update(view with { IsOver = true });
        Assert.DoesNotContain("Pondering", game.SearchInfo);
    }

    private static BotHarness Harness(GgsSettings? settings = null)
    {
        settings ??= new GgsSettings();
        settings.Threads = 8;
        var h = new BotHarness(settings: settings);
        h.Bot.ThinkRunner = Task.Run;
        foreach (FakeEngine engine in h.Engines)
        {
            engine.PonderStatus = Status;
            engine.KeepPondering = true;
        }

        return h;
    }

    /// <summary>Stello is Black and has sent its first move, d3.</summary>
    private static async Task<BotHarness> InGame(GgsSettings? settings = null)
    {
        BotHarness h = Harness(settings);
        await h.LoginAsync();
        h.Engines[0].Script.Enqueue("d3");
        h.Connection.Deliver(BotTests.Join(".5", "8", "stello", "ant"));
        await WaitFor(() => h.Sent.Count == 1);
        h.TakeSent();
        return h;
    }

    private static async Task<BotHarness> Pondering()
    {
        BotHarness h = await InGame();
        h.Connection.Deliver(BotTests.Update(".5", "8", 1, "D3", "stello", "ant", AfterD3, Player.White));
        await WaitFor(() => h.Bot.Games[0].Ponder is not null);
        return h;
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (int i = 0; i < 500 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }
}
