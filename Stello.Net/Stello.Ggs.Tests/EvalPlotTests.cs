using System.Globalization;
using Stello.Engine;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.Tests;

/// <summary>The evaluation graph's data and geometry, and the figures in the status bar.</summary>
public class EvalPlotTests
{
    private static EvalHistory History(string moves, Player mine = Player.White, Player start = Player.Black) =>
        EvalHistory.From(GamesTests.View(mine, start, moves), "stello", "ant");

    [Fact]
    public void Evaluations_are_from_Stellos_side_and_missing_ones_stay_missing()
    {
        EvalHistory history = History("d3/2.5/4 c3/1.25/3.5 e3 pass f4/-3.5/1");
        Assert.Equal(
            [new(1, false, "d3", -2.5, 4), new(2, true, "c3", 1.25, 3.5), new(3, false, "e3", null, null), new(4, true, "pass", null, null), new(5, false, "f4", 3.5, 1)],
            history.Moves);
        Assert.Equal(65, history.Length);

        // The same position again, as with every step of a search, is not a new graph.
        Assert.Equal(history, History("d3/2.5/4 c3/1.25/3.5 e3 pass f4/-3.5/1"));
        Assert.NotEqual(history, History("d3/2.5/4 c3/1.25/3.5 e3 pass"));
    }

    [Fact]
    public void The_graph_object_changes_only_with_the_moves()
    {
        GgsSearchStatus search = new(true, new Move(Square.Parse("d3")), 4.37, ScoreKind.Heuristic, 27, 1000, TimeSpan.FromSeconds(1), 40);
        var game = new GameViewModel(GamesTests.View(Player.Black, Player.Black, "d3/1", search), "stello");
        EvalHistory? first = game.Evals;
        game.Update(GamesTests.View(Player.Black, Player.Black, "d3/1", search with { Depth = 28 }));
        Assert.Same(first, game.Evals);
        game.Update(GamesTests.View(Player.Black, Player.Black, "d3/1 c3/2", search));
        Assert.Equal(2, game.Evals!.Moves.Count);
    }

    [Fact]
    public void The_axes_fit_the_values_and_zero_is_in_the_middle()
    {
        var plot = new EvalPlot(History("d3/2.5/4 c3/9.25/13.5 e3 c4/-3/1"), 400, 200);
        Assert.True(plot.IsUsable);
        Assert.Equal(["+12", "+6", "0", "−6", "−12"], plot.EvalTicks.Select(t => t.Text));
        Assert.Equal((EvalPlot.Top + plot.EvalBottom) / 2, plot.Y(0), 6);
        Assert.Equal(EvalPlot.Top, plot.Y(12), 6);
        Assert.Equal(["1", "5", "10"], plot.MoveTicks.Take(3).Select(t => t.Text));
        Assert.Equal("20 s", plot.TimeLimitText);

        Assert.Equal([(plot.X(1), plot.Y(-2.5))], plot.Opponent);
        Assert.Equal([(plot.X(2), plot.Y(9.25)), (plot.X(4), plot.Y(-3))], plot.Stello);
        Assert.Equal([(false, plot.X(1), 4 / 20.0 * EvalPlot.StripHeight), (true, plot.X(2), 13.5 / 20 * EvalPlot.StripHeight), (true, plot.X(4), 1 / 20.0 * EvalPlot.StripHeight)], plot.Bars);
        Assert.All(plot.Bars, b => Assert.InRange(b.X, EvalPlot.Left, plot.Width - EvalPlot.Right));
        // The two parts don't touch.
        Assert.True(plot.EvalBottom + EvalPlot.StripGap <= plot.StripTop);
    }

    [Fact]
    public void Pointing_shows_the_nearest_move()
    {
        string sep = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
        var plot = new EvalPlot(History("d3/2.5/4.25 c3/9.25/73.5 e3"), 400, 200);
        Assert.Equal(("Move 1: d3 by ant", $"−2{sep}5 for stello", $"{4.3.ToString("0.0", CultureInfo.CurrentCulture)} s"), plot.Describe(plot.Nearest(0)!));
        Assert.Equal(("Move 2: c3 by stello", $"+9{sep}3 for stello", "1:13"), plot.Describe(plot.Nearest(plot.X(2) + 1)!));
        Assert.Equal(("Move 3: e3 by ant", "no evaluation", ""), plot.Describe(plot.Nearest(399)!));
    }

    [Theory]
    [InlineData("", 400, 200, true)]
    [InlineData("d3/64/5000", 400, 200, true)]
    [InlineData("d3 c3", 400, 200, true)]
    [InlineData("d3/1", 30, 200, false)]
    [InlineData("d3/1", 400, 60, false)]
    [InlineData("d3/1", 0, 0, false)]
    public void Any_game_and_any_size_can_be_drawn(string moves, double width, double height, bool usable)
    {
        var plot = new EvalPlot(History(moves), width, height);
        Assert.Equal(usable, plot.IsUsable);
        Assert.Equal(usable && moves.Length > 0, plot.Nearest(10) is not null);
        Assert.All(plot.Stello.Concat(plot.Opponent), p => Assert.InRange(p.Y, EvalPlot.Top, plot.EvalBottom));
        Assert.All(plot.Bars, b => Assert.InRange(b.Height, 0, EvalPlot.StripHeight));
    }

    [Fact]
    public async Task The_status_bar_adds_up_both_games_and_measures_the_whole_computer()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();
        var used = (Processor: TimeSpan.FromSeconds(100), Memory: 3L << 29);
        var status = new StatusViewModel(() => h.Bot.Games, () => used, processors: 8);
        var now = new DateTime(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc);
        status.Tick(now);
        Assert.Equal((false, "–", 1.5.ToString("0.0", CultureInfo.CurrentCulture) + " GB"), (status.HasSearch, status.CpuText, status.Memory));

        // 8 seconds of processor time in 2 seconds on 8 processors.
        used = (TimeSpan.FromSeconds(108), 700L << 20);
        status.Tick(now.AddSeconds(0.5));
        Assert.Equal("–", status.CpuText);
        status.Tick(now.AddSeconds(2));
        Assert.Equal((50.0, "50 %", "700 MB"), (status.Cpu, status.CpuText, status.Memory));

        // Two games thinking at once.
        var both = new ManualResetEventSlim();
        h.Engines[0].Status = new GgsSearchStatus(true, null, 1, ScoreKind.Heuristic, 20, 300_000_000, TimeSpan.FromSeconds(2), 50);
        h.Engines[1].Status = new GgsSearchStatus(true, null, 1, ScoreKind.Heuristic, 21, 100_000_000, TimeSpan.FromSeconds(4), 50);
        h.Engines[0].Hold = h.Engines[1].Hold = both;
        h.Bot.ThinkRunner = Task.Run;
        h.Connection.Deliver("/os: + match .8 1720 stello 1800 ant s8 U");
        h.Connection.Deliver(BotTests.Join(".8.0", "s8", "stello", "ant"));
        h.Connection.Deliver(BotTests.Join(".8.1", "s8", "ant", "stello", Board.Initial, Player.White));
        for (int i = 0; i < 200 && h.Bot.Games.Count(g => g.Search is { Depth: > 0 }) < 2; i++)
        {
            await Task.Delay(10);
        }

        status.Tick(now.AddSeconds(4));
        Assert.Equal((true, true), (status.HasSearch, status.IsThinking));
        Assert.Equal((4.0.ToString("0.0", CultureInfo.CurrentCulture) + " s", "400 M", "175 M/s"), (status.Time, status.Nodes, status.Speed));
        both.Set();
    }
}
