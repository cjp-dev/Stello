namespace Stello.Engine;

/// <summary>Backs the values up through the book and sorts every position's moves best first (C++: minmax_lib, sort_lib).</summary>
internal static class BookMinimax
{
    private const int Infinity = 32767;

    public static void Run(OpeningBook book)
    {
        if (book.Contains(OpeningBook.RootBoard, OpeningBook.RootPlayer))
        {
            BackUp(book, OpeningBook.RootBoard, OpeningBook.RootPlayer, []);
        }

        SortAll(book);
    }

    /// <summary>
    /// Backs values up bottom-up (post-order DFS), promoting any position's stored deviation into its replies whenever
    /// it strictly beats the position's best backed-up book reply before returning the position's value to its parent.
    /// Because promotion happens strictly bottom-up, a deep blunder is repaired at its actual node without creating
    /// false shallow promotions.
    /// </summary>
    public static int RunAndPromoteBeatingDeviations(OpeningBook book, ISet<BookKey>? promotedKeys = null)
    {
        int promoted = 0;
        if (book.Contains(OpeningBook.RootBoard, OpeningBook.RootPlayer))
        {
            BackUpAndPromote(book, OpeningBook.RootBoard, OpeningBook.RootPlayer, [], promotedKeys, ref promoted);
        }

        SortAll(book);
        return promoted;
    }

    public static short Clamp(int value) => (short)Math.Clamp(value, -Infinity, Infinity);

    // C++: mmlib. Returns the value of the position for the player to move. Each position is backed up once, after
    // all the positions below it, so one pass is enough (C++ needed 10 rounds for transpositions).
    private static int BackUp(OpeningBook book, Board board, Player player, Dictionary<BookKey, int> backedUp)
    {
        (BookKey key, OpeningBook.Symmetry symmetry) = OpeningBook.Canonical(board, player);
        if (backedUp.TryGetValue(key, out int known))
        {
            return known;
        }

        book.TryGetReplies(key, out List<BookEntry>? replies);
        int best = -Infinity;
        foreach (BookEntry entry in replies!)
        {
            (Board child, Player opponent) = OpeningBook.Play(board, player, OpeningBook.Transform(entry.Move, symmetry));
            if (book.Contains(child, opponent))
            {
                entry.Set(Clamp(-BackUp(book, child, opponent, backedUp)), BookOrigin.BackedUp);
            }

            best = Math.Max(best, entry.Value);
        }

        backedUp[key] = best;
        return best;
    }

    private static int BackUpAndPromote(
        OpeningBook book,
        Board board,
        Player player,
        Dictionary<BookKey, int> backedUp,
        ISet<BookKey>? promotedKeys,
        ref int promotedCount)
    {
        (BookKey key, OpeningBook.Symmetry symmetry) = OpeningBook.Canonical(board, player);
        if (backedUp.TryGetValue(key, out int known))
        {
            return known;
        }

        book.TryGetReplies(key, out List<BookEntry>? replies);
        int best = -Infinity;
        foreach (BookEntry entry in replies!)
        {
            (Board child, Player opponent) = OpeningBook.Play(board, player, OpeningBook.Transform(entry.Move, symmetry));
            if (book.Contains(child, opponent))
            {
                entry.Set(
                    Clamp(-BackUpAndPromote(book, child, opponent, backedUp, promotedKeys, ref promotedCount)),
                    BookOrigin.BackedUp);
            }

            best = Math.Max(best, entry.Value);
        }

        if (book.TryGetDeviation(key, out BookDeviation dev))
        {
            var devCanonicalMove = new Move(dev.Move);
            if (replies.Exists(e => e.Move == devCanonicalMove))
            {
                book.ClearDeviation(key);
            }
            else
            {
                Move boardMove = OpeningBook.Transform(devCanonicalMove, symmetry);
                (Board devChild, Player devOpp) = OpeningBook.Play(board, player, boardMove);
                short devValue;
                BookOrigin devOrigin;
                BookEffort devEffort;

                if (book.Contains(devChild, devOpp))
                {
                    devValue = Clamp(-BackUpAndPromote(book, devChild, devOpp, backedUp, promotedKeys, ref promotedCount));
                    devOrigin = BookOrigin.BackedUp;
                    devEffort = default;
                }
                else
                {
                    devValue = dev.Value;
                    devOrigin = dev.Origin;
                    devEffort = dev.Effort;
                }

                if (devValue > best)
                {
                    book.AddReply(key, new BookEntry(devCanonicalMove, devValue, devOrigin, devEffort));
                    best = devValue;
                    promotedCount++;
                    promotedKeys?.Add(key);
                }
            }
        }

        backedUp[key] = best;
        return best;
    }

    private static void SortAll(OpeningBook book)
    {
        foreach (BookLine line in BookTextFormat.Lines(book))
        {
            book.TryGetReplies(line.Board, line.Player, out List<BookEntry>? replies, out _);
            Sort(replies!);
        }
    }

    // C++: sort_lib. Stable, best value first.
    private static void Sort(List<BookEntry> replies)
    {
        List<BookEntry> sorted = replies.OrderByDescending(entry => entry.Value).ToList();
        replies.Clear();
        replies.AddRange(sorted);
    }
}
