using System.Diagnostics;
using System.Numerics;
using Stello.Engine;
using Stello.Engine.Evaluation;
using Stello.Engine.Search;

namespace Stello.Benchmark;

/// <summary>
/// Wraps a Stello match player so <c>std-level=L</c> matches Edax / Egaroucid / FlipMind level rules:
/// <list type="bullet">
/// <item>Exact endgame solve threshold: <c>2*L</c> empties for <c>L &lt;= 10</c>, <c>21</c> for <c>11..18</c>, <c>24</c> for <c>19..20</c>.</item>
/// <item>Non-selective midgame when <c>L &lt;= 10</c> (inner created with <c>selective = false</c>) and selective when <c>L &gt; 10</c>.</item>
/// <item>Gap <c>exactThreshold &lt; empties &lt;= L + 7</c>: runs exact <c>L</c>-ply C# minimax on <see cref="EvalWeights"/> for <c>L &lt;= 10</c>,
/// or capped selective native depth <c>empties - 8</c> for <c>L &gt; 10</c> so Stello neither solves too early nor too late.</item>
/// </list>
/// </summary>
internal sealed class StdLevelMatchPlayer(
    IMatchPlayer inner,
    int level,
    EvalWeights? gapEval) : IMatchPlayer, IDisposable
{
    public static int ExactSolveThreshold(int level) => level switch
    {
        <= 10 => 2 * level,
        <= 18 => 21,
        _ => 24,
    };

    public void NewGame() => inner.NewGame();

    public SearchResult ChooseMove(Board board, Player player, SearchLimits limits, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        int empties = board.EmptyCount;
        int exactThreshold = ExactSolveThreshold(level);

        if (empties <= exactThreshold)
        {
            return inner.ChooseMove(board, player, SearchLimits.Solve with { Threads = limits.Threads }, cancellationToken);
        }

        if (empties >= level + 8)
        {
            return inner.ChooseMove(board, player, SearchLimits.FixedDepth(level) with { Threads = limits.Threads }, cancellationToken);
        }

        // Native Stello switches to full endgame solve whenever empties <= depth + 7.
        if (level > 10)
        {
            int cappedDepth = Math.Max(1, empties - 8);
            return inner.ChooseMove(board, player, SearchLimits.FixedDepth(cappedDepth) with { Threads = limits.Threads }, cancellationToken);
        }

        EvalWeights eval = gapEval ?? throw new InvalidOperationException("std-level <= 10 requires EvalWeights for the C# midgame gap.");
        return SearchFixedDepth(board, player, level, eval, cancellationToken);
    }

    public void Dispose()
    {
        if (inner is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }

    internal static SearchResult SearchFixedDepth(Board board, Player player, int depth, EvalWeights eval, CancellationToken cancellationToken)
    {
        long started = Stopwatch.GetTimestamp();
        ulong own = board.Discs(player);
        ulong opp = board.Discs(player.Opponent());
        ulong moves = Bitboards.LegalMoves(own, opp);
        long nodes = 0;
        int bestScore = int.MinValue;
        int bestSquare = -1;
        int alpha = -2_000_000;
        const int beta = 2_000_000;

        ulong remaining = moves;
        while (remaining != 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int sq = BitOperations.TrailingZeroCount(remaining);
            remaining &= remaining - 1;
            ulong flips = Bitboards.Flips(own, opp, sq);
            ulong placed = flips | (1UL << sq);
            int score = -Negamax(opp & ~flips, own | placed, depth - 1, -beta, -alpha, eval, ref nodes, cancellationToken);
            if (score > bestScore)
            {
                bestScore = score;
                bestSquare = sq;
                if (score > alpha)
                {
                    alpha = score;
                }
            }
        }

        TimeSpan elapsed = Stopwatch.GetElapsedTime(started);
        return new SearchResult(
            bestSquare >= 0 ? new Move(new Square(bestSquare)) : Move.Pass,
            bestScore,
            ScoreKind.Heuristic,
            depth,
            nodes,
            nodes,
            elapsed);
    }

    private static int Negamax(
        ulong own,
        ulong opp,
        int depth,
        int alpha,
        int beta,
        EvalWeights eval,
        ref long nodes,
        CancellationToken cancellationToken)
    {
        nodes++;
        if ((nodes & 4095) == 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }

        ulong moves = Bitboards.LegalMoves(own, opp);
        if (depth <= 0)
        {
            return moves == 0 && Bitboards.LegalMoves(opp, own) == 0
                ? TerminalScore(own, opp, eval.UnitsPerDisc)
                : eval.Evaluate(own, opp);
        }

        if (moves == 0)
        {
            return Bitboards.LegalMoves(opp, own) == 0
                ? TerminalScore(own, opp, eval.UnitsPerDisc)
                : -Negamax(opp, own, depth - 1, -beta, -alpha, eval, ref nodes, cancellationToken);
        }

        int best = int.MinValue;
        ulong remaining = moves;
        while (remaining != 0)
        {
            int sq = BitOperations.TrailingZeroCount(remaining);
            remaining &= remaining - 1;
            ulong flips = Bitboards.Flips(own, opp, sq);
            ulong placed = flips | (1UL << sq);
            int score = -Negamax(opp & ~flips, own | placed, depth - 1, -beta, -alpha, eval, ref nodes, cancellationToken);
            if (score > best)
            {
                best = score;
                if (score > alpha)
                {
                    alpha = score;
                    if (alpha >= beta)
                    {
                        break;
                    }
                }
            }
        }

        return best;
    }

    private static int TerminalScore(ulong own, ulong opp, int unitsPerDisc)
    {
        int myDiscs = BitOperations.PopCount(own);
        int oppDiscs = BitOperations.PopCount(opp);
        int empties = 64 - myDiscs - oppDiscs;
        int diff = myDiscs - oppDiscs;
        if (diff > 0)
        {
            return 1_000_000 + (diff + empties) * unitsPerDisc;
        }

        return diff < 0 ? -1_000_000 + (diff - empties) * unitsPerDisc : 0;
    }
}
