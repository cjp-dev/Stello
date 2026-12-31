namespace Stello.Engine.Tests;

/// <summary>The score that is shown while the endgame search proves who wins.</summary>
public class SteadyScoreTests
{
    private const ScoreKind H = ScoreKind.Heuristic, W = ScoreKind.WinLossDraw, E = ScoreKind.Exact;

    [Theory]
    // The estimate stays when the result is proven.
    [InlineData(1400, 1, 1400)]
    [InlineData(-900, -1, -900)]
    // It never contradicts the proof.
    [InlineData(-300, 1, 200)]
    [InlineData(100, -1, -200)]
    // The proof may give a better limit.
    [InlineData(300, 6, 600)]
    [InlineData(-300, -10, -1000)]
    // A game the midgame search saw to its end.
    [InlineData(32620, 1, 2000)]
    [InlineData(-32620, -1, -2000)]
    public void A_proven_result_keeps_the_estimate(int estimate, int proof, int shown)
    {
        var steady = new SteadyScore();
        Assert.Equal((estimate, H), steady.Update(estimate, H));
        Assert.Equal((shown, W), steady.Finish(proof, W));
    }

    [Fact]
    public void Only_a_win_is_proven_before_every_move_is_tried()
    {
        var steady = new SteadyScore();
        steady.Update(600, H);
        Assert.Equal((600, H), steady.Update(-4, W));
        // Between the moves the search repeats its estimate.
        Assert.Equal((600, H), steady.Update(600, H));
        Assert.Equal((600, W), steady.Update(2, W));
        // The first moves of the exact pass can be bad ones.
        Assert.Equal((600, W), steady.Update(-10, E));
        Assert.Equal((600, W), steady.Update(8, E));
        Assert.Equal((8, E), steady.Finish(8, E));
    }

    [Fact]
    public void A_loss_is_proven_when_the_exact_pass_begins()
    {
        var steady = new SteadyScore();
        steady.Update(-700, H);
        Assert.Equal((-700, H), steady.Update(-2, W));
        Assert.Equal((-700, W), steady.Update(-20, E));
        Assert.Equal((-700, W), steady.Update(-2, W));
        Assert.Equal((-700, W), steady.Finish(-2, W));
    }

    [Fact]
    public void A_draw_that_was_found_is_the_least()
    {
        var steady = new SteadyScore();
        steady.Update(-300, H);
        Assert.Equal((0, H), steady.Update(0, W));
        Assert.Equal((0, H), steady.Finish(0, H));

        steady = new SteadyScore();
        steady.Update(300, H);
        Assert.Equal((300, H), steady.Update(0, W));
        // Stopped there, the search gives 0; when every move has been tried, the draw is the exact result.
        Assert.Equal((300, H), steady.Finish(0, H));
        Assert.Equal((0, E), steady.Finish(0, E));
    }

    [Fact]
    public void Without_an_estimate_the_smallest_result_is_shown()
    {
        var steady = new SteadyScore();
        Assert.Equal((200, W), steady.Finish(1, W));
        Assert.False(steady.HasEstimate);
        // A result known from an earlier search comes alone, and other kinds aren't touched.
        Assert.Equal((12, E), new SteadyScore().Update(12, E));
        Assert.Equal((-39, ScoreKind.Book), new SteadyScore().Finish(-39, ScoreKind.Book));
        Assert.Equal((0, ScoreKind.None), new SteadyScore().Finish(0, ScoreKind.None));
    }

    [Fact]
    public void Nothing_is_called_proven_that_the_result_contradicts()
    {
        int wins = 0, losses = 0;
        foreach ((Board board, Player toMove) in TestPositions.RandomPositions(77, 40, 42))
        {
            var steady = new SteadyScore();
            var proofs = new HashSet<int>();
            SearchResult result = new SearchEngine(14).Search(board, toMove, SearchLimits.TimePerMove(TimeSpan.FromMinutes(1)), new SyncProgress<SearchInfo>(info =>
            {
                (int score, ScoreKind kind) = steady.Update(info.Score, info.Kind);
                if (kind is W or E)
                {
                    proofs.Add(Math.Sign(score));
                }
            }));
            if (result.Kind == ScoreKind.None)
            {
                continue;
            }

            Assert.Equal(E, result.Kind);
            Assert.All(proofs, sign => Assert.Equal(Math.Sign(result.Score), sign));
            wins += proofs.Contains(1) ? 1 : 0;
            losses += proofs.Contains(-1) ? 1 : 0;
        }

        Assert.True(wins > 5 && losses > 5, $"{wins} wins and {losses} losses were proven.");
    }
}
