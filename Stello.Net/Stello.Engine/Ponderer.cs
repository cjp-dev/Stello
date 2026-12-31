using System.Numerics;

namespace Stello.Engine;

/// <summary>A search in the opponent's time.</summary>
/// <param name="Expected">The reply Stello expects, or null if it doesn't know one (yet).</param>
/// <param name="Score">The value of the position from Stello's point of view, as <see cref="SearchResult.Score"/>.</param>
/// <param name="Empties">The empty squares of the position that is searched.</param>
/// <param name="Nodes">Of all the searches of this ponder.</param>
/// <param name="Steady">The score to show, as <see cref="SteadyScore"/> gives it, also from Stello's point of view.</param>
internal sealed record PonderInfo(
    Square? Expected, int Score, ScoreKind Kind, int Depth, int Empties, long Nodes, TimeSpan Elapsed, (int Score, ScoreKind Kind) Steady);

/// <summary>
/// Searches while the opponent thinks. The result is not a move: the searches fill the engine's hash table, which is
/// kept from one search to the next, so the search after the opponent's reply starts with much of its work done.
/// It guesses the reply and searches the position after it, the way Edax does. Measured with <c>ponder-replay</c> against
/// searching the opponent's position (kuroobi) and going through the replies (Egaroucid): see Plans/stello-ggs-findings.md.
/// </summary>
internal static class Ponderer
{
    /// <summary>A search ends by being cancelled or by solving the position, never by its time.</summary>
    private static readonly TimeSpan NoLimit = TimeSpan.FromHours(12);

    /// <summary>The search that guesses the reply. It is short because the table knows the position from Stello's last search.</summary>
    private static readonly TimeSpan GuessTime = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Searches until <paramref name="cancellationToken"/> is cancelled or there is nothing left to search. Being cancelled is
    /// the normal end, so it does not throw.
    /// </summary>
    /// <param name="opponent">The side to move in <paramref name="board"/>.</param>
    /// <param name="guessTime">The time for guessing the reply, or null for the usual 100 ms (games at a fraction of a second per move need less).</param>
    /// <returns>The last thing it knew, or null if it was cancelled before it knew anything.</returns>
    public static PonderInfo? Run(
        SearchEngine engine, Board board, Player opponent, int threads, IProgress<PonderInfo>? progress, CancellationToken cancellationToken,
        TimeSpan? guessTime = null)
    {
        Player us = opponent.Opponent();
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        long nodes = 0;
        Square? expected = null;
        PonderInfo? last = null;
        try
        {
            ulong legal = board.LegalMoves(opponent);
            if (legal == 0)
            {
                Search(board, us, NoLimit);
                return last;
            }

            if (BitOperations.PopCount(legal) == 1)
            {
                // The reply is certain, and a search of the position itself would end at once.
                expected = new Square(BitOperations.TrailingZeroCount(legal));
                SearchAfter(expected.Value);
                return last;
            }

            Search(board, opponent, guessTime ?? GuessTime);
            if (expected is { } guess)
            {
                SearchAfter(guess);
            }

            // The expected reply is solved: the time left is for the other replies.
            Search(board, opponent, NoLimit);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }

        return last;

        void SearchAfter(Square reply)
        {
            Board next = board.Play(opponent, reply);
            if (!next.IsGameOver)
            {
                Search(next, next.HasLegalMove(us) ? us : opponent, NoLimit);
            }
        }

        void Search(Board position, Player toMove, TimeSpan time)
        {
            bool opponentsPosition = position == board && toMove == opponent;
            int empties = position.EmptyCount;
            SearchLimits limits = SearchLimits.TimePerMove(time, useOpeningBook: false, engine.HashBits) with { Threads = threads };
            long before = nodes;
            var steady = new SteadyScore();
            SearchResult result = engine.Search(
                position, toMove, limits, new Callback(info =>
                    Report(info.BestMove, info.Score, info.Kind, info.Depth, info.Nodes, steady.Update(info.Score, info.Kind))), cancellationToken);
            Report(result.Move.Square, result.Score, result.Kind, result.Depth, result.Nodes, steady.Finish(result.Score, result.Kind));

            void Report(Square? best, int score, ScoreKind kind, int depth, long searched, (int Score, ScoreKind Kind) shown)
            {
                nodes = before + searched;
                if (opponentsPosition && best is not null)
                {
                    expected = best;
                }

                int sign = toMove == us ? 1 : -1;
                last = new PonderInfo(
                    expected, sign * score, kind, depth, empties, nodes, System.Diagnostics.Stopwatch.GetElapsedTime(started), (sign * shown.Score, shown.Kind));
                progress?.Report(last);
            }
        }
    }

    private sealed class Callback(Action<SearchInfo> action) : IProgress<SearchInfo>
    {
        public void Report(SearchInfo value) => action(value);
    }
}
