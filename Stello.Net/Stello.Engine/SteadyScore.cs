namespace Stello.Engine;

/// <summary>
/// Keeps the score of a search steady while the endgame search proves who wins. That pass (<see cref="ScoreKind.WinLossDraw"/>)
/// only finds the sign, but the search before it has nearly always estimated the result: this gives that estimate and says when
/// the win or loss is proven. It also holds back what isn't proven yet: until every move has been tried, a reported loss, draw
/// or exact result is only that of the best move so far. One object follows one search; the scores are the searching side's.
/// </summary>
public sealed class SteadyScore
{
    private int? _estimate;
    private bool _drawFound;

    // The latest result of the win/draw/loss pass, and what is certain: 1 a win, -1 a loss.
    private int? _outcome;
    private int _proven;
    private int _bound;

    /// <summary>The search has estimated the result. Without an estimate a proof is shown as the smallest win or loss.</summary>
    public bool HasEstimate => _estimate is not null;

    /// <summary>The score to show for a report of the running search.</summary>
    /// <returns>As the search gives it, except for <see cref="ScoreKind.WinLossDraw"/>: a proven win or loss with the estimate in 1/100 disc.</returns>
    public (int Score, ScoreKind Kind) Update(int score, ScoreKind kind)
    {
        switch (kind)
        {
            case ScoreKind.Heuristic when _outcome is null && _proven == 0:
                _estimate = score;
                return (score, kind);
            case ScoreKind.WinLossDraw:
                _outcome = score;
                _drawFound |= score == 0;
                if (score > 0)
                {
                    Prove(1, score);
                }

                return Current(score, kind);
            case ScoreKind.Exact:
                if (_outcome is int outcome && _proven == 0)
                {
                    // The win/draw/loss pass is over, and no move wins.
                    Prove(Math.Sign(outcome), outcome);
                }

                // Known from an earlier search: nothing was searched before it.
                return _proven == 0 && _estimate is null ? (score, kind) : Current(score, kind);
            case ScoreKind.Heuristic:
                return Current(score, kind);
            default:
                return (score, kind);
        }
    }

    /// <summary>The score to show for the result of the search.</summary>
    /// <returns>As <see cref="Update"/>.</returns>
    public (int Score, ScoreKind Kind) Finish(int score, ScoreKind kind)
    {
        if (kind == ScoreKind.WinLossDraw && score != 0)
        {
            Prove(Math.Sign(score), score);
            return Current(score, kind);
        }

        // Stopped when one move was known to draw: the search then gives 0.
        return kind == ScoreKind.Heuristic && score == 0 && _drawFound ? Current(score, kind) : (score, kind);
    }

    private void Prove(int sign, int bound) => (_proven, _bound) = (sign, bound);

    private (int, ScoreKind) Current(int score, ScoreKind kind)
    {
        if (_proven != 0)
        {
            // A result is an even number of discs, so the smallest win is 2.
            int least = Math.Max(2, Math.Abs(_bound)) * 100;
            int estimate = Hundredths(_estimate ?? 0);
            return (_proven > 0 ? Math.Max(least, estimate) : Math.Min(-least, estimate), ScoreKind.WinLossDraw);
        }

        return _estimate is int known ? (_drawFound ? Math.Max(0, known) : known, ScoreKind.Heuristic)
            : _drawFound ? (0, ScoreKind.Heuristic) : (score, kind);
    }

    /// <summary>A finished game in the midgame search counts from <see cref="SearchEngine.WinScore"/>, in whole discs.</summary>
    private static int Hundredths(int score) =>
        score > SearchEngine.WinScore ? (score - SearchEngine.WinScore) * 100
        : score < -SearchEngine.WinScore ? (score + SearchEngine.WinScore) * 100
        : score;
}
