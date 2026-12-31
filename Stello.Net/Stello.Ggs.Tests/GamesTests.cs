using System.Globalization;
using Stello.Engine;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.Tests;

/// <summary>The Games page without WPF: the list of matches, and what is shown at a board.</summary>
public class GamesTests
{
    private static GamesViewModel Open(BotHarness h)
    {
        var games = new GamesViewModel(() => h.Bot);
        h.Bot.GameFinished += games.GameFinished;
        h.Bot.MatchFinished += games.MatchFinished;
        h.Bot.StateChanged += games.Update;
        return games;
    }

    private static async Task<BotHarness> LoggedInAsync()
    {
        var h = new BotHarness();
        await h.LoginAsync();
        return h;
    }

    private static void Start(BotHarness h, string opponent = "ant", string id = ".8", string end = "U", string type = "8")
    {
        h.Connection.Deliver($"/os: + match {id} 1720 stello 1800 {opponent} {type} {end}");
        if (type.StartsWith('s'))
        {
            h.Connection.Deliver(BotTests.Join($"{id}.1", type, opponent, "stello"));
            h.Connection.Deliver(BotTests.Join($"{id}.0", type, "stello", opponent));
        }
        else
        {
            h.Connection.Deliver(BotTests.Join(id, type, "stello", opponent));
        }
    }

    [Fact]
    public async Task A_match_is_listed_selected_and_keeps_its_result()
    {
        await using BotHarness h = await LoggedInAsync();
        GamesViewModel games = Open(h);
        games.Update();
        Assert.True(games.IsEmpty);
        Assert.Null(games.Selected);

        Start(h);
        MatchRowBase first = Assert.Single(games.Rows);
        Assert.Same(first, games.Selected);
        Assert.Equal(("stello vs ant", "8 · unrated · .8", "running", true), (first.Title, first.Info, first.StateText, first.IsRunning));
        string sep = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
        Assert.Equal(($"+1{sep}5", true), (first.ValueText, first.IsGood));
        GameViewModel game = Assert.Single(first.Games);
        Assert.Equal(("stello", "ant", "1800"), (game.Stello.Name, game.Opponent.Name, game.Opponent.Rating));
        Assert.Equal(("02:00", true, false), (game.Opponent.Clock, game.Stello.IsToMove, game.Opponent.IsToMove));

        h.Connection.Deliver("/os: - match .8 1720 stello 1800 ant 8 U -12.00");
        Assert.Equal((false, "lost", "−12", true), (first.IsRunning, first.StateText, first.ValueText, first.IsBad));
        Assert.EndsWith("game over, Stello −12", game.Status);
        Assert.False(game.Stello.IsToMove);
        Assert.DoesNotContain(game.Squares, s => s.IsLegal);
        Assert.Same(first, games.Selected);
    }

    [Fact]
    public async Task GGS_uses_match_numbers_again()
    {
        await using BotHarness h = await LoggedInAsync();
        GamesViewModel games = Open(h);
        Start(h);
        h.Connection.Deliver("/os: - match .8 1720 stello 1800 ant 8 U +4.00");
        Start(h, "bee");
        Assert.Equal(["bee", "ant"], games.Rows.Select(r => r.Opponent));
        Assert.Equal("bee", games.Selected!.Opponent);
        h.Connection.Deliver("/os: - match .8 1720 stello 1800 bee 8 U -2.00");
        Assert.Equal(["−2", "+4"], games.Rows.Select(r => r.ValueText));
        Assert.Equal(["bee", "ant"], games.Rows.Select(r => r.Games.Single().Opponent.Name));
    }

    [Fact]
    public async Task A_replayed_synchro_match_is_one_row_with_both_boards()
    {
        await using var h = new BotHarness("stlcap1");
        await h.LoginAsync();
        GamesViewModel games = Open(h);
        foreach (GgsMessage message in Capture.Load("capture-synchro-asker.txt").Messages().Where(m => !m.Header.Contains("Enter ")))
        {
            h.Connection.Deliver(message);
        }

        Assert.Equal(["s8r16", "s8"], games.Rows.Select(r => r.Type));
        Assert.Equal(["−15", "−1"], games.Rows.Select(r => r.ValueText));
        MatchRowBase synchro = games.Rows[1];
        Assert.Equal([".31.0", ".31.1"], synchro.Games.Select(g => g.Id));
        Assert.Equal([Player.White, Player.Black], synchro.Games.Select(g => g.Stello.Color));
        // The last move and the result arrive together; the final position has them both.
        Assert.All(synchro.Games, g => Assert.DoesNotContain(g.Squares, s => s.Disc is null));
        Assert.Equal(["Black 32 – 32 White · 60 moves · game over, Stello 0", "Black 31 – 33 White · 60 moves · game over, Stello −2"], synchro.Games.Select(g => g.Status));
    }

    [Theory]
    [InlineData("R", "adjourned")]
    [InlineData("U", "broken off")]
    public async Task A_match_without_a_result_says_how_it_ended(string rated, string expected)
    {
        await using BotHarness h = await LoggedInAsync();
        GamesViewModel games = Open(h);
        Start(h, end: rated, type: "s8");
        MatchRowBase row = games.Rows.Single();
        Assert.Equal([".8.0", ".8.1"], row.Games.Select(g => g.Id));
        h.Connection.Deliver($"/os: - match .8 1720 stello 1800 ant s8 {rated} ant left{(rated == "R" ? " .77" : "")}");
        Assert.Equal((false, expected, ""), (row.IsRunning, row.StateText, row.ValueText));
        Assert.All(row.Games, g => Assert.EndsWith("stopped", g.Status));
    }

    [Theory]
    [InlineData("R", "adjourned")]
    [InlineData("U", "broken off")]
    public async Task A_lost_connection_ends_the_match(string rated, string expected)
    {
        await using BotHarness h = await LoggedInAsync();
        GamesViewModel games = Open(h);
        Start(h, end: rated);
        h.Connection.Close(new IOException("lost"));
        Assert.Equal((false, expected, ""), (games.Rows.Single().IsRunning, games.Rows.Single().StateText, games.Rows.Single().ValueText));
    }

    [Fact]
    public async Task The_filter_chooses_rows_and_a_new_match_is_always_shown()
    {
        await using BotHarness h = await LoggedInAsync();
        GamesViewModel games = Open(h);
        Start(h, "ant");
        h.Connection.Deliver("/os: - match .8 1720 stello 1800 ant 8 U +4.00");
        Start(h, "bee", ".9");
        games.Filter = MatchFilter.Running;
        Assert.Equal(["bee"], games.Rows.Select(r => r.Opponent));

        // The last position stays until the user looks elsewhere.
        h.Connection.Deliver("/os: - match .9 1720 stello 1800 bee 8 U +4.00");
        Assert.Equal("bee", games.Selected!.Opponent);
        games.Filter = MatchFilter.Over;
        Assert.Equal(["bee", "ant"], games.Rows.Select(r => r.Opponent));
        games.Selected = games.Rows[1];
        games.Filter = MatchFilter.All;
        Assert.Equal("ant", games.Selected!.Opponent);
        games.Filter = MatchFilter.Running;
        Assert.Empty(games.Rows);
        Assert.Null(games.Selected);
        Assert.False(games.IsEmpty);

        games.Filter = MatchFilter.Over;
        Start(h, "cat", ".10");
        Assert.Equal(MatchFilter.All, games.Filter);
        Assert.Equal("cat", games.Selected!.Opponent);
    }

    internal static GgsGameView View(Player mine, Player start, string moves, GgsSearchStatus? search = null, Player toMove = Player.Black) => new(
        ".5", Type("8"), null,
        [new GgsSide(new GgsPlayer("ant", 1500), mine.Opponent(), Clock), new GgsSide(new GgsPlayer("stello", 1720.4), mine, Clock)],
        Board.Initial, toMove, mine,
        [.. moves.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(m => GgsMove.TryParse(m, out GgsMove move) ? move : throw new FormatException(m))],
        null, DateTime.UtcNow, IsOver: false, BlackResult: null, search, start);

    private static GgsClock Clock => GgsClock.TryParse("05:00//02:00", out GgsClock? clock) ? clock : throw new FormatException();

    private static GgsMatchType Type(string text) => GgsMatchType.TryParse(text, out GgsMatchType? type) ? type : throw new FormatException();

    [Fact]
    public void Evaluations_belong_to_the_player_who_made_the_move()
    {
        string sep = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
        // White begins, and Black passes.
        GgsGameView view = View(Player.White, Player.White, "d3/1.25/3.0 c3/-2.5/1.0 e3/2.0 pass f4/-3.5");
        Assert.Equal([Player.White, Player.Black, Player.White, Player.Black, Player.White], Enumerable.Range(0, 5).Select(view.MoverOf));
        var game = new GameViewModel(view, "stello");
        Assert.Equal(($"Eval −3{sep}5", $"Eval −2{sep}5"), (game.Stello.Eval, game.Opponent.Eval));
        Assert.Equal(-3.5, game.Value);
        Assert.Equal("d3 c3 e3 pass f4", game.MoveList);
        Assert.StartsWith("Black 2 – 2 White · 5 moves · opponent to move", game.Status);

        // Only the opponent sends evaluations: the value is turned to Stello's side.
        game = new GameViewModel(View(Player.White, Player.Black, "d3/2.5 c3 e3"), "stello");
        Assert.Equal(("", $"Eval +2{sep}5", -2.5), (game.Stello.Eval, game.Opponent.Eval, game.Value));
        Assert.Null(new GameViewModel(View(Player.White, Player.Black, "d3 c3"), "stello").Value);
    }

    [Fact]
    public void The_best_move_is_on_the_board_while_Stello_thinks()
    {
        string sep = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
        GgsSearchStatus search = new(true, new Move(Square.Parse("d3")), 4.37, ScoreKind.Heuristic, 27, 1000, TimeSpan.FromSeconds(1), 40);
        var game = new GameViewModel(View(Player.Black, Player.Black, "", search), "stello");
        SquareViewModel best = Assert.Single(game.Squares, s => s.BestValue != "");
        Assert.Equal(("D3", $"+4{sep}4", "depth 27", true), (best.Name, best.BestValue, best.BestNote, best.IsLegal));
        Assert.Equal(["C4", "D3", "E6", "F5"], game.Squares.Where(s => s.IsLegal).Select(s => s.Name).Order());
        Assert.Equal($"Eval +4{sep}4", game.Stello.Eval);

        game.Update(View(Player.Black, Player.Black, "", search with { Kind = ScoreKind.Exact, EvalDiscs = 18 }));
        Assert.Equal(("+18", "solved", "Eval +18 · solved"), (best.BestValue, best.BestNote, game.Stello.Eval));
        game.Update(View(Player.Black, Player.Black, "", search with { Kind = ScoreKind.WinLossDraw, EvalDiscs = -9 }));
        Assert.Equal(("−9", "loss proven", "Eval −9 · loss proven"), (best.BestValue, best.BestNote, game.Stello.Eval));
        game.Update(View(Player.Black, Player.Black, "", search with { Thinking = false }));
        Assert.DoesNotContain(game.Squares, s => s.BestValue != "");
        Assert.StartsWith("Played: d3", game.SearchInfo);

        // Nothing found yet: the evaluation of Stello's last move stays.
        game.Update(View(Player.Black, Player.Black, "d3/1.5 c3", new GgsSearchStatus(true, null, 0, ScoreKind.None, 0, 0, TimeSpan.Zero, 40)));
        Assert.Equal($"Eval +1{sep}5", game.Stello.Eval);
        Assert.DoesNotContain(game.Squares, s => s.BestValue != "");
    }
}
