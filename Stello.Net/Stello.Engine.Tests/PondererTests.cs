using System.Diagnostics;

namespace Stello.Engine.Tests;

/// <summary>The search in the opponent's time (Stello GGS).</summary>
public class PondererTests
{
    private static readonly Board Midgame = TestGames.Play("f5 d6 c3 d3 c4 f4 c5 b3 c2 e6").Board;

    [Fact]
    public void It_guesses_the_reply_and_searches_the_position_after_it()
    {
        var engine = new SearchEngine();
        var reports = new List<PonderInfo>();
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(600));

        PonderInfo last = Ponderer.Run(engine, Midgame, Player.Black, 2, new SyncProgress<PonderInfo>(reports.Add), stop.Token)!;

        Assert.True(Midgame.IsLegal(Player.Black, last.Expected!.Value));
        Assert.Equal((ScoreKind.Heuristic, Midgame.EmptyCount - 1), (last.Kind, last.Empties));
        // First the opponent's position, then the one after the guess; the nodes go on counting.
        Assert.Equal([Midgame.EmptyCount, Midgame.EmptyCount - 1], reports.Select(r => r.Empties).Distinct());
        Assert.Equal(reports.Select(r => r.Nodes).Order(), reports.Select(r => r.Nodes));
    }

    [Fact]
    public void The_value_is_from_Stellos_point_of_view_in_both_positions()
    {
        // The opponent (to move) is far ahead: about 20 discs or more.
        (Board board, Player opponent) = TestPositions.RandomPositions(1, 1000, 24).First(p =>
            System.Numerics.BitOperations.PopCount(p.Board.LegalMoves(p.ToMove)) > 1
            && new SearchEngine(12).Search(p.Board, p.ToMove, SearchLimits.FixedDepth(8)).Score > 2000);
        var reports = new List<PonderInfo>();
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(600));

        Ponderer.Run(new SearchEngine(), board, opponent, 2, new SyncProgress<PonderInfo>(reports.Add), stop.Token);

        foreach (IGrouping<int, PonderInfo> position in reports.GroupBy(r => r.Empties))
        {
            Assert.True(position.Last().Score < 0, $"{position.Last().Score} with {position.Key} empties");
        }

        Assert.Equal(2, reports.Select(r => r.Empties).Distinct().Count());
    }

    [Fact]
    public void The_search_after_the_expected_reply_starts_with_much_of_its_work_done()
    {
        var engine = new SearchEngine();
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(700));
        Square reply = Ponderer.Run(engine, Midgame, Player.Black, 1, null, stop.Token)!.Expected!.Value;
        Board next = Midgame.Play(Player.Black, reply);

        SearchResult warm = engine.Search(next, Player.White, SearchLimits.FixedDepth(12));
        SearchResult cold = new SearchEngine().Search(next, Player.White, SearchLimits.FixedDepth(12));

        Assert.True(warm.Nodes * 2 < cold.Nodes, $"{warm.Nodes:N0} nodes after a ponder, {cold.Nodes:N0} without");
    }

    [Fact]
    public void A_forced_reply_is_searched_through()
    {
        Board forced = OnlyOneMove();

        PonderInfo last = Ponderer.Run(new SearchEngine(), forced, Player.Black, 1, null, Second())!;

        Assert.Equal(Assert.Single(Square.InMask(forced.LegalMoves(Player.Black))), last.Expected);
        Assert.Equal(forced.EmptyCount - 1, last.Empties);
    }

    [Fact]
    public void When_the_opponent_must_pass_our_own_position_is_searched()
    {
        Board board = TestGames.Play(TestGames.BlackMustPass).Board;

        PonderInfo last = Ponderer.Run(new SearchEngine(), board, Player.Black, 1, null, Second())!;

        Assert.Null(last.Expected);
        Assert.Equal(board.EmptyCount, last.Empties);
    }

    [Theory]
    [InlineData(50)]
    [InlineData(55)]
    [InlineData(58)]
    [InlineData(59)]
    public void Near_the_end_it_solves_everything_and_returns_by_itself(int plies)
    {
        foreach ((Board board, Player toMove) in TestPositions.RandomPositions(1, 20, plies))
        {
            var clock = Stopwatch.StartNew();
            PonderInfo? last = Ponderer.Run(new SearchEngine(12), board, toMove, 1, null, CancellationToken.None);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10));
            if (System.Numerics.BitOperations.PopCount(board.LegalMoves(toMove)) > 1)
            {
                Assert.Equal((ScoreKind.Exact, board.EmptyCount), (last!.Kind, last.Empties));
            }
        }
    }

    [Fact]
    public async Task A_cancelled_ponder_leaves_the_engine_ready_for_the_next_search()
    {
        var engine = new SearchEngine();
        for (int i = 0; i < 10; i++)
        {
            using var stop = new CancellationTokenSource();
            Task<PonderInfo?> ponder = Task.Run(() => Ponderer.Run(engine, Midgame, Player.Black, 4, null, stop.Token));
            await Task.Delay(20 * i);
            stop.Cancel();
            var clock = Stopwatch.StartNew();
            PonderInfo? last = await ponder;
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1), $"the ponder took {clock.Elapsed} to stop");
            Square reply = last?.Expected ?? Square.InMask(Midgame.LegalMoves(Player.Black)).First();
            Board next = Midgame.Play(Player.Black, reply);
            SearchResult result = engine.Search(next, Player.White, SearchLimits.TimePerMove(TimeSpan.FromMilliseconds(50)) with { Threads = 4 });
            Assert.True(next.IsLegal(Player.White, result.Move.Square!.Value));
            Assert.True(result.Depth > 0);
        }
    }

    [Fact]
    public void A_ponder_cancelled_before_it_starts_does_nothing() =>
        Assert.Null(Ponderer.Run(new SearchEngine(), Midgame, Player.Black, 1, null, new CancellationToken(canceled: true)));

    private static CancellationToken Second() => new CancellationTokenSource(TimeSpan.FromSeconds(1)).Token;

    private static Board OnlyOneMove() =>
        TestPositions.RandomPositions(1, 2000, 30).First(p => System.Numerics.BitOperations.PopCount(p.Board.LegalMoves(Player.Black)) == 1 && p.ToMove == Player.Black
            && p.Board.Play(Player.Black, Square.InMask(p.Board.LegalMoves(Player.Black)).First()).HasLegalMove(Player.White)).Board;
}
