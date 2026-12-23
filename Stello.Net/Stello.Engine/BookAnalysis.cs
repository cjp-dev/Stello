namespace Stello.Engine;

/// <param name="PerPly">Positions and leaf moves by ply, counting d3 as ply 1 (a position by its shortest line).</param>
/// <param name="LongestLine">Plies in the longest line of book moves, d3 included.</param>
internal sealed record BookStatistics(
    int Positions,
    int Moves,
    int LeafMoves,
    int PassMoves,
    int LongestLine,
    IReadOnlyList<(int Ply, int Positions, int LeafMoves)> PerPly,
    IReadOnlyDictionary<BookOrigin, int> Origins,
    IReadOnlyDictionary<string, int> Limits,
    IReadOnlyList<(Move Move, int Value, BookOrigin Origin)> RootMoves,
    int UnsupportedProofs,
    int DirectExact = 0,
    int DirectWinLossDraw = 0,
    int IncompletePositions = 0,
    int PreferredLeafExits = 0,
    int UnlinkedKnownChildren = 0,
    int Deviations = 0,
    int MissingDeviations = 0,
    int StaleDeviations = 0,
    int BeatingDeviations = 0);

/// <param name="NotBackedUp">Moves whose value is not minus the best value of the book position after them.</param>
/// <param name="NotSorted">Positions whose moves are not sorted best first.</param>
internal sealed record BookConsistency(IReadOnlyList<string> NotBackedUp, IReadOnlyList<string> NotSorted)
{
    public bool IsConsistent => NotBackedUp.Count == 0 && NotSorted.Count == 0;
}

/// <summary>Statistics and checks for the book tool.</summary>
internal static class BookAnalysis
{
    public static BookStatistics Statistics(OpeningBook book)
    {
        List<BookLine> lines = BookTextFormat.Lines(book);
        var perPly = new SortedDictionary<int, (int Positions, int LeafMoves)>();
        var origins = new SortedDictionary<BookOrigin, int>();
        var limits = new SortedDictionary<string, int>(StringComparer.Ordinal);
        int moves = 0, leaves = 0, passes = 0, unsupportedProofs = 0;
        int directExact = 0, directWinLossDraw = 0, incompletePositions = 0, preferredLeafExits = 0, unlinkedKnownChildren = 0;
        int deviations = 0, missingDeviations = 0, staleDeviations = 0, beatingDeviations = 0;

        foreach (BookLine line in lines)
        {
            int ply = line.Moves.Length / 2;
            (int Positions, int LeafMoves) current = perPly.GetValueOrDefault(ply);
            perPly[ply] = (current.Positions + 1, current.LeafMoves);

            OpeningBook.Symmetry lineSymmetry = OpeningBook.Canonical(line.Board, line.Player).Symmetry;
            ulong inBookMask = 0;
            int replyIndex = 0;

            foreach ((BookEntry entry, Board child, Player opponent) in Replies(book, line.Board, line.Player))
            {
                moves++;
                passes += entry.Move.IsPass ? 1 : 0;
                if (OpeningBook.Transform(entry.Move, lineSymmetry).Square is { } sq)
                {
                    inBookMask |= sq.Bit;
                }

                origins[entry.Origin] = origins.GetValueOrDefault(entry.Origin) + 1;
                if (entry.IsSearched)
                {
                    string limit = BookTextFormat.LimitText(entry.Effort);
                    limits[limit] = limits.GetValueOrDefault(limit) + 1;
                }

                if (!book.Contains(child, opponent))
                {
                    leaves++;
                    if (replyIndex == 0)
                    {
                        preferredLeafExits++;
                    }

                    if (BookTrimmer.IsUnsupportedProof(entry, child.EmptyCount))
                    {
                        unsupportedProofs++;
                    }
                    else if (entry.Origin == BookOrigin.Exact)
                    {
                        directExact++;
                    }
                    else if (entry.Origin == BookOrigin.WinLossDraw)
                    {
                        directWinLossDraw++;
                    }

                    (int Positions, int LeafMoves) next = perPly.GetValueOrDefault(ply + 1);
                    perPly[ply + 1] = (next.Positions, next.LeafMoves + 1);
                }

                replyIndex++;
            }

            ulong unbooked = line.Board.LegalMoves(line.Player) & ~inBookMask;
            if (unbooked != 0)
            {
                incompletePositions++;
                foreach (Square sq in Square.InMask(unbooked))
                {
                    (Board child, Player opponent) = OpeningBook.Play(line.Board, line.Player, new Move(sq));
                    if (book.Contains(child, opponent))
                    {
                        unlinkedKnownChildren++;
                    }
                }
            }

            if (book.TryGetDeviation(line.Board, line.Player, out BookDeviation dev, out _))
            {
                deviations++;
                book.TryGetReplies(line.Board, line.Player, out List<BookEntry>? posReplies, out _);
                if (IsStaleDeviation(line.Board, line.Player, lineSymmetry, posReplies!, dev))
                {
                    staleDeviations++;
                }

                if (dev.Value > posReplies!.Max(e => e.Value))
                {
                    beatingDeviations++;
                }
            }
            else if (unbooked != 0)
            {
                missingDeviations++;
            }
        }

        var rootMoves = new List<(Move, int, BookOrigin)>();
        if (book.TryGetReplies(OpeningBook.RootBoard, OpeningBook.RootPlayer, out List<BookEntry>? root, out OpeningBook.Symmetry symmetry))
        {
            rootMoves.AddRange(root.Select(entry => (OpeningBook.Transform(entry.Move, symmetry), (int)entry.Value, entry.Origin)));
        }

        int longest = lines.Count == 0 ? 0 : 1 + Longest(book, OpeningBook.RootBoard, OpeningBook.RootPlayer, []);
        return new BookStatistics(
            lines.Count,
            moves,
            leaves,
            passes,
            longest,
            perPly.Select(pair => (pair.Key, pair.Value.Positions, pair.Value.LeafMoves)).ToList(),
            origins,
            limits,
            rootMoves,
            unsupportedProofs,
            directExact,
            directWinLossDraw,
            incompletePositions,
            preferredLeafExits,
            unlinkedKnownChildren,
            deviations,
            missingDeviations,
            staleDeviations,
            beatingDeviations);
    }

    public static IReadOnlyList<string> StaleDeviations(OpeningBook book)
    {
        var stale = new List<string>();
        foreach (BookLine line in BookTextFormat.Lines(book))
        {
            if (!book.TryGetDeviation(line.Board, line.Player, out BookDeviation dev, out OpeningBook.Symmetry symmetry))
            {
                continue;
            }

            book.TryGetReplies(line.Board, line.Player, out List<BookEntry>? replies, out _);
            Square realSquare = OpeningBook.Transform(dev.Move, symmetry);
            if (replies!.Exists(e => e.Move == new Move(dev.Move)))
            {
                stale.Add($"{line.Moves} ~{realSquare} (already a book move)");
            }
            else if (!line.Board.IsLegal(line.Player, realSquare))
            {
                stale.Add($"{line.Moves} ~{realSquare} (not legal)");
            }
            else if (!BookEntry.IsSearchOrigin(dev.Origin))
            {
                stale.Add($"{line.Moves} ~{realSquare} (origin {dev.Origin} is not searched)");
            }
            else if (dev.Effort.EngineVersion != OpeningBook.EngineVersion)
            {
                stale.Add($"{line.Moves} ~{realSquare} (v{dev.Effort.EngineVersion} != v{OpeningBook.EngineVersion})");
            }
            else if (BookTrimmer.IsUnsupportedProof(dev.Origin, dev.Effort, line.Board.EmptyCount - 1))
            {
                stale.Add($"{line.Moves} ~{realSquare} ({dev.Origin}, d{dev.Effort.DepthReached} < {line.Board.EmptyCount - 1}e)");
            }
        }

        return stale;
    }

    public static IReadOnlyList<string> BeatingDeviations(OpeningBook book)
    {
        var beating = new List<string>();
        foreach (BookLine line in BookTextFormat.Lines(book))
        {
            if (!book.TryGetDeviation(line.Board, line.Player, out BookDeviation dev, out OpeningBook.Symmetry symmetry))
            {
                continue;
            }

            book.TryGetReplies(line.Board, line.Player, out List<BookEntry>? replies, out _);
            short best = replies!.Max(e => e.Value);
            if (dev.Value > best)
            {
                Square realSquare = OpeningBook.Transform(dev.Move, symmetry);
                beating.Add($"{line.Moves} ~{realSquare} ({dev.Value} > {best})");
            }
        }

        return beating;
    }

    public static IReadOnlyList<string> MissingDeviations(OpeningBook book)
    {
        var missing = new List<string>();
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

            if ((line.Board.LegalMoves(line.Player) & ~inBook) != 0
                && !book.TryGetDeviation(line.Board, line.Player, out _, out _))
            {
                missing.Add(line.Moves);
            }
        }

        return missing;
    }

    private static bool IsStaleDeviation(
        Board board, Player player, OpeningBook.Symmetry symmetry, List<BookEntry> replies, BookDeviation dev)
    {
        Square realSquare = OpeningBook.Transform(dev.Move, symmetry);
        return replies.Exists(e => e.Move == new Move(dev.Move))
            || !board.IsLegal(player, realSquare)
            || !BookEntry.IsSearchOrigin(dev.Origin)
            || dev.Effort.EngineVersion != OpeningBook.EngineVersion
            || BookTrimmer.IsUnsupportedProof(dev.Origin, dev.Effort, board.EmptyCount - 1);
    }

    public static IReadOnlyList<string> UnsupportedProofs(OpeningBook book)
    {
        var unsupported = new List<string>();
        foreach (BookLine line in BookTextFormat.Lines(book))
        {
            OpeningBook.Symmetry symmetry = OpeningBook.Canonical(line.Board, line.Player).Symmetry;
            foreach ((BookEntry entry, Board child, Player opponent) in Replies(book, line.Board, line.Player))
            {
                if (!book.Contains(child, opponent) && BookTrimmer.IsUnsupportedProof(entry, child.EmptyCount))
                {
                    string move = BookTextFormat.MoveText(OpeningBook.Transform(entry.Move, symmetry));
                    unsupported.Add($"{line.Moves} {move} ({entry.Origin}, d{entry.Effort.DepthReached} < {child.EmptyCount}e)");
                }
            }
        }

        return unsupported;
    }

    public static BookConsistency Consistency(OpeningBook book)
    {
        var notBackedUp = new List<string>();
        var notSorted = new List<string>();
        foreach (BookLine line in BookTextFormat.Lines(book))
        {
            int previous = int.MaxValue;
            bool sorted = true;
            OpeningBook.Symmetry symmetry = OpeningBook.Canonical(line.Board, line.Player).Symmetry;
            foreach ((BookEntry entry, Board child, Player opponent) in Replies(book, line.Board, line.Player))
            {
                sorted &= entry.Value <= previous;
                previous = entry.Value;
                if (book.TryGetReplies(child, opponent, out List<BookEntry>? next, out _)
                    && entry.Value != Math.Clamp(-next.Max(e => (int)e.Value), -short.MaxValue, short.MaxValue))
                {
                    notBackedUp.Add($"{line.Moves} {BookTextFormat.MoveText(OpeningBook.Transform(entry.Move, symmetry))}");
                }
            }

            if (!sorted)
            {
                notSorted.Add(line.Moves);
            }
        }

        return new BookConsistency(notBackedUp, notSorted);
    }

    private static IEnumerable<(BookEntry Entry, Board Child, Player Opponent)> Replies(OpeningBook book, Board board, Player player)
    {
        book.TryGetReplies(board, player, out List<BookEntry>? replies, out OpeningBook.Symmetry symmetry);
        foreach (BookEntry entry in replies!)
        {
            (Board child, Player opponent) = OpeningBook.Play(board, player, OpeningBook.Transform(entry.Move, symmetry));
            yield return (entry, child, opponent);
        }
    }

    // The most plies of book moves from the position.
    private static int Longest(OpeningBook book, Board board, Player player, Dictionary<BookKey, int> known)
    {
        BookKey key = OpeningBook.Canonical(board, player).Key;
        if (known.TryGetValue(key, out int plies))
        {
            return plies;
        }

        plies = Replies(book, board, player)
            .Max(reply => 1 + (book.Contains(reply.Child, reply.Opponent) ? Longest(book, reply.Child, reply.Opponent, known) : 0));
        known[key] = plies;
        return plies;
    }
}
