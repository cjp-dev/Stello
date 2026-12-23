using System.Diagnostics;

namespace Stello.Engine;

internal sealed record DeviationFillProgress(
    int Pass,
    int Done,
    int Total,
    int Ply,
    string Line,
    Square Move,
    short Value,
    bool Promoted,
    TimeSpan Elapsed);

internal sealed record DeviationFillResult(
    int Passes,
    int Searched,
    int Promoted,
    int LinkedKnown);

/// <summary>
/// Populates missing or stale deviations across all incomplete positions in an opening book without creating new
/// positions, and promotes any deviation that strictly beats its position's best book move until convergence.
/// </summary>
internal sealed class BookDeviationFiller(
    OpeningBook book,
    SearchLimits limits,
    int workers = 1,
    int hashBits = SearchLimits.DefaultHashBits,
    BookDeviationCache? cache = null)
{
    public DeviationFillResult Run(
        Action<DeviationFillProgress>? progressed,
        Action? checkpoint,
        int saveEvery,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(workers, 1);

        int passes = 0;
        int totalSearched = 0;
        int totalPromoted = 0;
        int totalLinked = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            passes++;

            // 1) Link any unlinked known children (zero search cost).
            List<BookFillLink> unlinked = BookFiller.FindUnlinkedKnownChildren(book);
            foreach (BookFillLink link in unlinked)
            {
                (Board board, Player player) = BookTextFormat.Replay(link.Line);
                (BookKey key, OpeningBook.Symmetry sym) = OpeningBook.Canonical(board, player);
                Move canonical = OpeningBook.Transform(link.Move, sym);
                if (book.AddReply(key, new BookEntry(canonical, link.BackedUpValue, BookOrigin.BackedUp)))
                {
                    totalLinked++;
                }
            }

            // 2) Back up bottom-up and promote any stored deviation that genuinely beats its position's best book move.
            int promotedThisPass = BookMinimax.RunAndPromoteBeatingDeviations(book);
            totalPromoted += promotedThisPass;

            // 3) Collect every incomplete position lacking a current valid deviation.
            List<PendingDeviation> pending = CollectMissingOrStale(book);
            if (pending.Count == 0)
            {
                break;
            }

            int next = -1;
            int done = 0;
            var gate = new object();

            void Work()
            {
                var engine = new SearchEngine(hashBits);
                int index;
                while ((index = Interlocked.Increment(ref next)) < pending.Count)
                {
                    PendingDeviation item = pending[index];
                    long start = Stopwatch.GetTimestamp();

                    (short clamped, BookOrigin origin, BookEffort effort, Square square) = BookDeviationCache.SearchOrGet(
                        engine, item.Board, item.Player, item.Key, item.Symmetry, item.Remaining, limits, cache, cancellationToken);

                    bool beatsCurrent = false;
                    lock (gate)
                    {
                        if (book.TryGetReplies(item.Key, out List<BookEntry>? replies))
                        {
                            short bestRaw = replies.Max(e => e.Value);
                            Square canonSq = OpeningBook.Transform(square, item.Symmetry);
                            beatsCurrent = clamped > bestRaw;
                            if (!replies.Exists(e => e.Move == new Move(canonSq)))
                            {
                                book.SetDeviation(item.Key, new BookDeviation(canonSq, clamped, origin, effort));
                            }
                        }

                        done++;
                        totalSearched++;
                        progressed?.Invoke(new DeviationFillProgress(
                            passes, done, pending.Count, item.Ply, item.Line, square, clamped, beatsCurrent, Stopwatch.GetElapsedTime(start)));
                        if (saveEvery > 0 && done % saveEvery == 0)
                        {
                            BookMinimax.Run(book);
                            checkpoint?.Invoke();
                        }
                    }
                }
            }

            ParallelWork.Run(Math.Min(workers, pending.Count), Work, cancellationToken);
            int promotedAfterPass = BookMinimax.RunAndPromoteBeatingDeviations(book);
            totalPromoted += promotedAfterPass;
            checkpoint?.Invoke();

            if (promotedAfterPass == 0 && CollectMissingOrStale(book).Count == 0)
            {
                break;
            }
        }

        return new DeviationFillResult(passes, totalSearched, totalPromoted, totalLinked);
    }

    internal static int PromoteBeatingDeviations(OpeningBook book) =>
        BookMinimax.RunAndPromoteBeatingDeviations(book);

    private static List<PendingDeviation> CollectMissingOrStale(OpeningBook book)
    {
        var list = new List<PendingDeviation>();
        foreach (BookLine line in BookTextFormat.Lines(book))
        {
            (BookKey key, OpeningBook.Symmetry symmetry) = OpeningBook.Canonical(line.Board, line.Player);
            if (book.HasCurrentDeviation(key, line.Board, line.Player, symmetry))
            {
                continue;
            }

            book.TryGetReplies(key, out List<BookEntry>? replies);
            ulong inBook = 0;
            foreach (BookEntry entry in replies!)
            {
                if (OpeningBook.Transform(entry.Move, symmetry).Square is { } sq)
                {
                    inBook |= sq.Bit;
                }
            }

            ulong remaining = line.Board.LegalMoves(line.Player) & ~inBook;
            if (remaining != 0)
            {
                list.Add(new PendingDeviation(line.Board, line.Player, line.Moves.Length / 2, line.Moves, key, symmetry, remaining));
            }
            else
            {
                book.ClearDeviation(key);
            }
        }

        return list;
    }

    private sealed record PendingDeviation(
        Board Board,
        Player Player,
        int Ply,
        string Line,
        BookKey Key,
        OpeningBook.Symmetry Symmetry,
        ulong Remaining);
}
