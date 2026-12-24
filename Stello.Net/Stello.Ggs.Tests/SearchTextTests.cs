using System.Globalization;
using Stello.Engine;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.Tests;

/// <summary>What the line under a game says about the search, and that the engine tells when it searches to the end.</summary>
public class SearchTextTests
{
    [Theory]
    [InlineData(true, ScoreKind.Heuristic, 34, 43, false, "Thinking: f1 +6.37 (depth 34 selective, 2,000,000 nodes, 0.5 s, 4.0 Mn/s)")]
    [InlineData(true, ScoreKind.Heuristic, 35, 43, true, "Thinking: f1 +6.37 (depth 35 selective, now searching to the end, 2,000,000 nodes, 0.5 s, 4.0 Mn/s)")]
    [InlineData(false, ScoreKind.Heuristic, 35, 43, false, "Played: f1 +6.37 (depth 35 selective, 2,000,000 nodes, 0.5 s, 4.0 Mn/s)")]
    [InlineData(true, ScoreKind.Heuristic, 24, 24, true, "Thinking: f1 +6.37 (selective to the end, 24 empties, 2,000,000 nodes, 0.5 s, 4.0 Mn/s)")]
    [InlineData(true, ScoreKind.WinLossDraw, 24, 24, true, "Thinking: f1 +6.37 (win/loss/draw, 24 empties, 2,000,000 nodes, 0.5 s, 4.0 Mn/s)")]
    [InlineData(false, ScoreKind.Exact, 20, 20, false, "Played: f1 +6.37 (exact, 20 empties, 2,000,000 nodes, 0.5 s, 4.0 Mn/s)")]
    [InlineData(false, ScoreKind.Book, 0, 50, false, "Book: f1 (+6.37)")]
    public void The_line_says_how_the_value_was_found(bool thinking, ScoreKind kind, int depth, int empties, bool toEnd, string expected)
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            var status = new GgsSearchStatus(thinking, new Move(Square.Parse("f1")), 6.37, kind, depth, 2_000_000, TimeSpan.FromSeconds(0.5), empties, toEnd);
            Assert.Equal(expected, SearchText.Describe(status));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void The_engine_tells_when_the_midgame_search_is_over()
    {
        // A game against ant on 2026-12-24: 43 empty squares, so depth 35 is the last midgame depth.
        Board board = Board.Initial;
        Player player = Player.Black;
        foreach (string move in "c4 e3 f6 e6 f5 c5 c3 c6 d3 d2 f3 b4 d6 e2 c2 f2 e1".Split(' '))
        {
            board = board.Play(player, Square.Parse(move));
            player = player.Opponent();
        }

        using var engine = new StelloGgsEngine(19, new GgsBookHolder(null));
        using var moveNow = new CancellationTokenSource();
        var reports = new List<GgsSearchStatus>();
        // Generous time; the search is stopped at the first report from the search to the end.
        engine.Think(new GgsThinkRequest(board, player, TimeSpan.FromMinutes(30), 4, UseBook: false), new SyncProgress<GgsSearchStatus>(s =>
        {
            reports.Add(s);
            if (s.SearchingToEnd)
            {
                moveNow.Cancel();
            }
        }), default, moveNow.Token);

        GgsSearchStatus first = reports.First(s => s.SearchingToEnd);
        Assert.Equal((35, 43, ScoreKind.Heuristic), (first.Depth, first.Empties, first.Kind));
        Assert.Contains(reports, s => s is { SearchingToEnd: false, Depth: > 20 });
        Assert.All(reports, s => Assert.True(s.Thinking));
    }
}
