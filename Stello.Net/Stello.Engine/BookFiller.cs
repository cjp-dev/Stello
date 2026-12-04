namespace Stello.Engine;

/// <summary>An unlisted legal move whose child position already exists in the opening book.</summary>
internal sealed record BookFillLink(
    string Line,
    Move Move,
    short BackedUpValue,
    short PreviousBestValue,
    bool BeatsBest);

/// <summary>Summary returned by <see cref="BookFiller.Fill"/>.</summary>
internal sealed record BookFillResult(
    int Linked,
    int BeatBest,
    int VerifiedPromoted,
    int VerifiedRejected,
    IReadOnlyList<BookFillLink> Links);

/// <summary>
/// Post-DOE transposition linker (Phase 7 Item 3A, <c>book fill</c>): finds unlisted legal moves whose child position
/// already exists in the book, optionally verifies any move claiming to beat <c>moves[0]</c> at comparable effort,
/// and links safe transpositions as <see cref="BookOrigin.BackedUp"/>.
/// </summary>
internal static class BookFiller
{
    public static List<BookFillLink> FindUnlinkedKnownChildren(OpeningBook book)
    {
        ArgumentNullException.ThrowIfNull(book);

        var links = new List<BookFillLink>();
        foreach (BookLine line in BookTextFormat.Lines(book))
        {
            book.TryGetReplies(line.Board, line.Player, out List<BookEntry>? replies, out OpeningBook.Symmetry symmetry);
            ulong inBook = 0;
            foreach (BookEntry entry in replies!)
            {
                if (OpeningBook.Transform(entry.Move, symmetry).Square is { } sq)
                {
                    inBook |= sq.Bit;
                }
            }

            short prevBest = replies.Max(e => e.Value);
            ulong unbooked = line.Board.LegalMoves(line.Player) & ~inBook;
            foreach (Square sq in Square.InMask(unbooked))
            {
                var move = new Move(sq);
                (Board child, Player opponent) = OpeningBook.Play(line.Board, line.Player, move);
                if (!book.TryGetReplies(child, opponent, out List<BookEntry>? childReplies, out _)
                    || childReplies.Count == 0)
                {
                    continue;
                }

                short backedUp = BookMinimax.Clamp(-childReplies.Max(e => (int)e.Value));
                links.Add(new BookFillLink(line.Moves, move, backedUp, prevBest, backedUp > prevBest));
            }
        }

        return links;
    }

    public static BookFillResult Fill(
        OpeningBook book,
        SearchLimits? verifyBeatsLimits = null,
        int hashBits = SearchLimits.DefaultHashBits,
        bool dryRun = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(book);

        List<BookFillLink> links = FindUnlinkedKnownChildren(book);
        if (dryRun || links.Count == 0)
        {
            return new BookFillResult(0, links.Count(l => l.BeatsBest), 0, 0, links);
        }

        SearchEngine? engine = null;
        int linked = 0;
        int verifiedPromoted = 0;
        int verifiedRejected = 0;

        foreach (BookFillLink link in links)
        {
            cancellationToken.ThrowIfCancellationRequested();

            (Board board, Player player) = BookTextFormat.Replay(link.Line);
            if (!book.TryGetReplies(board, player, out List<BookEntry>? replies, out OpeningBook.Symmetry symmetry))
            {
                continue;
            }

            Move canonical = OpeningBook.Transform(link.Move, symmetry);
            if (replies.Exists(e => e.Move == canonical))
            {
                continue;
            }

            if (link.BeatsBest && verifyBeatsLimits is { } limits && link.Move.Square is { } candSq)
            {
                BookEntry? bestEntry = replies.OrderByDescending(e => e.Value).FirstOrDefault();
                if (bestEntry is not null && OpeningBook.Transform(bestEntry.Move, symmetry).Square is { } bestSq)
                {
                    engine ??= new SearchEngine(hashBits);

                    engine.ClearHash();
                    (int candVal, _, _, _) = BookSearch.Search(engine, board, player, candSq.Bit, limits, cancellationToken);
                    engine.ClearHash();
                    (int bestVal, _, _, _) = BookSearch.Search(engine, board, player, bestSq.Bit, limits, cancellationToken);

                    if (candVal < bestVal)
                    {
                        verifiedRejected++;
                        continue;
                    }

                    verifiedPromoted++;
                }
            }

            replies.Add(new BookEntry(canonical, link.BackedUpValue, BookOrigin.BackedUp));
            linked++;
        }

        if (linked > 0)
        {
            BookMinimax.Run(book);
        }

        return new BookFillResult(linked, links.Count(l => l.BeatsBest), verifiedPromoted, verifiedRejected, links);
    }
}
