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

/// <summary>A 1-missing-position bridge: parent --Move1--&gt; off-book bridge M --reply--&gt; existing book node.</summary>
internal sealed record BookBridgeCandidate(
    string ParentLine,
    Move Move1,
    BookKey BridgeKey,
    int BridgePly,
    bool IsLeafMove,
    bool IsPreferredLeaf,
    short ParentBestValue,
    short BestKnownReplyValue,
    int KnownBookReplies)
{
    /// <summary>Upper bound on Move1's value for parent assuming opponent plays at least the best known book reply at M.</summary>
    public short ParentUpperBound => BookMinimax.Clamp(-BestKnownReplyValue);

    /// <summary>True only when the known-book replies at M do not already refute Move1 relative to ParentBestValue.</summary>
    public bool CanImproveParent => ParentUpperBound > ParentBestValue;
}

/// <summary>Offline diagnostic summary of 1-missing-position bridges into known book transpositions.</summary>
internal sealed record BookBridgeStats(
    int TotalOffBookMoves,
    int Ply1To8OffBookMoves,
    int TotalBridges,
    int Ply1To8Bridges,
    int PreferredLeafExits,
    int PreferredLeafBridges,
    int PromisingBridges,
    IReadOnlyList<BookBridgeCandidate> Candidates);

/// <summary>Summary returned by <see cref="BookFiller.FillBridges"/>.</summary>
internal sealed record BookBridgeFillResult(
    BookBridgeStats Diagnostics,
    int Evaluated,
    int VerifiedAdded,
    int VerifiedRejected);

/// <summary>
/// Post-DOE transposition linker and offline 1-missing-position bridge discovery (Phase 6 Item 3, <c>book fill</c>):
/// links unlisted legal moves whose child position already exists in the book, updates affected deviations, and
/// evaluates 1-missing-position bridges offline, adding a bridge only when searches confirm it improves the parent.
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
        BookDeviationCache? cache = null,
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
        var invalidatedParents = new List<(BookKey Key, Board Board, Player Player, OpeningBook.Symmetry Symmetry)>();
        var invalidatedKeys = new HashSet<BookKey>();

        foreach (BookFillLink link in links)
        {
            cancellationToken.ThrowIfCancellationRequested();

            (Board board, Player player) = BookTextFormat.Replay(link.Line);
            (BookKey parentKey, OpeningBook.Symmetry symmetry) = OpeningBook.Canonical(board, player);
            if (!book.TryGetReplies(parentKey, out List<BookEntry>? replies))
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

            bool wasDeviation = book.TryGetDeviation(parentKey, out BookDeviation oldDev) && new Move(oldDev.Move) == canonical;
            if (book.AddReply(parentKey, new BookEntry(canonical, link.BackedUpValue, BookOrigin.BackedUp)))
            {
                linked++;
                if (wasDeviation && invalidatedKeys.Add(parentKey))
                {
                    invalidatedParents.Add((parentKey, board, player, symmetry));
                }
            }
        }

        if (linked > 0)
        {
            BookMinimax.Run(book);

            if (verifyBeatsLimits is { } devLimits && invalidatedParents.Count > 0)
            {
                engine ??= new SearchEngine(hashBits);
                foreach ((BookKey key, Board board, Player player, OpeningBook.Symmetry symmetry) in invalidatedParents)
                {
                    if (!book.TryGetReplies(key, out List<BookEntry>? replies))
                    {
                        continue;
                    }

                    ulong remaining = UnbookedMask(board, player, replies, symmetry);
                    if (remaining == 0)
                    {
                        book.ClearDeviation(key);
                        continue;
                    }

                    (short val, BookOrigin origin, BookEffort effort, Square sq) = BookDeviationCache.SearchOrGet(
                        engine, board, player, key, symmetry, remaining, devLimits, cache, cancellationToken);
                    Square canonSq = OpeningBook.Transform(sq, symmetry);
                    short bestRaw = replies.Max(e => e.Value);
                    if (val > bestRaw)
                    {
                        book.AddReply(key, new BookEntry(new Move(canonSq), val, origin, effort));
                    }
                    else if (!replies.Exists(e => e.Move == new Move(canonSq)))
                    {
                        book.SetDeviation(key, new BookDeviation(canonSq, val, origin, effort));
                    }
                }

                BookMinimax.Run(book);
            }
        }

        return new BookFillResult(linked, links.Count(l => l.BeatsBest), verifiedPromoted, verifiedRejected, links);
    }

    /// <summary>
    /// Scans the book offline for 1-missing-position bridges (parent --m1--&gt; off-book M --m2--&gt; known book node),
    /// returning structural counts and promising candidates whose known book replies at M do not already refute m1.
    /// </summary>
    public static BookBridgeStats FindBridges(OpeningBook book, int? maxPly = null)
    {
        ArgumentNullException.ThrowIfNull(book);

        int totalOffBook = 0;
        int ply1To8OffBook = 0;
        int totalBridges = 0;
        int ply1To8Bridges = 0;
        int preferredLeafExits = 0;
        int preferredLeafBridges = 0;
        var candidates = new List<BookBridgeCandidate>();

        foreach (BookLine line in BookTextFormat.Lines(book))
        {
            int parentPly = line.Moves.Length / 2;
            if (maxPly is { } cap && parentPly >= cap)
            {
                continue;
            }

            (BookKey parentKey, OpeningBook.Symmetry symmetry) = OpeningBook.Canonical(line.Board, line.Player);
            if (!book.TryGetReplies(parentKey, out List<BookEntry>? replies) || replies.Count == 0)
            {
                continue;
            }

            short parentBest = replies.Max(e => e.Value);
            Move preferredMove = OpeningBook.Transform(replies[0].Move, symmetry);
            ulong inBook = 0;
            foreach (BookEntry entry in replies)
            {
                if (OpeningBook.Transform(entry.Move, symmetry).Square is { } sq)
                {
                    inBook |= sq.Bit;
                }
            }

            ulong legal = line.Board.LegalMoves(line.Player);
            if (legal == 0)
            {
                continue;
            }

            foreach (Square sq in Square.InMask(legal))
            {
                var move = new Move(sq);
                (Board midBoard, Player midPlayer) = OpeningBook.Play(line.Board, line.Player, move);
                if (midBoard.IsGameOver || book.Contains(midBoard, midPlayer))
                {
                    continue;
                }

                bool isLeaf = (inBook & sq.Bit) != 0;
                bool isPreferredLeaf = isLeaf && move == preferredMove;
                totalOffBook++;
                if (!isLeaf && parentPly <= 8)
                {
                    ply1To8OffBook++;
                }

                if (isPreferredLeaf)
                {
                    preferredLeafExits++;
                }

                (int bookReplies, short bestKnownReply) = CountKnownBookReplies(book, midBoard, midPlayer);
                if (bookReplies == 0)
                {
                    continue;
                }

                totalBridges++;
                if (!isLeaf && parentPly <= 8)
                {
                    ply1To8Bridges++;
                }

                if (isPreferredLeaf)
                {
                    preferredLeafBridges++;
                }

                BookKey bridgeKey = OpeningBook.Canonical(midBoard, midPlayer).Key;
                candidates.Add(new BookBridgeCandidate(
                    line.Moves,
                    move,
                    bridgeKey,
                    parentPly + 1,
                    isLeaf,
                    isPreferredLeaf,
                    parentBest,
                    bestKnownReply,
                    bookReplies));
            }
        }

        List<BookBridgeCandidate> ordered = candidates
            .OrderByDescending(c => c.CanImproveParent)
            .ThenByDescending(c => c.ParentUpperBound - c.ParentBestValue)
            .ThenBy(c => c.BridgePly)
            .ThenBy(c => c.ParentLine, StringComparer.Ordinal)
            .ToList();

        int promising = ordered.Count(c => c.CanImproveParent);
        return new BookBridgeStats(
            totalOffBook,
            ply1To8OffBook,
            totalBridges,
            ply1To8Bridges,
            preferredLeafExits,
            preferredLeafBridges,
            promising,
            ordered);
    }

    /// <summary>
    /// Evaluates promising 1-missing-position bridges offline with <paramref name="limits"/>, adding a bridge position
    /// only when full search of the bridge position confirms it strictly improves its parent's best book value.
    /// </summary>
    public static BookBridgeFillResult FillBridges(
        OpeningBook book,
        SearchLimits limits,
        int maxPly = 28,
        int maxBridges = 500,
        int workers = 1,
        int hashBits = SearchLimits.DefaultHashBits,
        bool dryRun = false,
        BookDeviationCache? cache = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentOutOfRangeException.ThrowIfLessThan(workers, 1);

        BookBridgeStats diagnostics = FindBridges(book, maxPly);
        List<BookBridgeCandidate> targets = diagnostics.Candidates
            .Where(c => c.CanImproveParent)
            .GroupBy(c => c.BridgeKey)
            .Select(g => g.First())
            .Take(maxBridges)
            .ToList();

        if (dryRun || targets.Count == 0)
        {
            return new BookBridgeFillResult(diagnostics, 0, 0, 0);
        }

        int next = -1;
        int evaluated = 0;
        int verifiedAdded = 0;
        int verifiedRejected = 0;
        var gate = new object();

        void Work()
        {
            var engine = new SearchEngine(hashBits);
            int index;
            while ((index = Interlocked.Increment(ref next)) < targets.Count)
            {
                cancellationToken.ThrowIfCancellationRequested();
                BookBridgeCandidate candidate = targets[index];

                (Board parentBoard, Player parentPlayer) = BookTextFormat.Replay(candidate.ParentLine);
                (BookKey parentKey, OpeningBook.Symmetry parentSym) = OpeningBook.Canonical(parentBoard, parentPlayer);
                (Board midBoard, Player midPlayer) = OpeningBook.Play(parentBoard, parentPlayer, candidate.Move1);
                (BookKey midKey, OpeningBook.Symmetry midSym) = OpeningBook.Canonical(midBoard, midPlayer);

                short parentBest;
                Square? staleIncumbentSq = null;
                lock (gate)
                {
                    if (book.Contains(midKey) || !book.TryGetReplies(parentKey, out List<BookEntry>? parentReplies) || parentReplies.Count == 0)
                    {
                        continue;
                    }

                    BookEntry incumbent = parentReplies.OrderByDescending(e => e.Value).First();
                    parentBest = incumbent.Value;
                    if (incumbent.Origin != BookOrigin.Exact
                        && incumbent.Origin != BookOrigin.BackedUp
                        && (incumbent.Effort.Kind == EffortKind.None || incumbent.Effort.EngineVersion < OpeningBook.EngineVersion))
                    {
                        staleIncumbentSq = OpeningBook.Transform(incumbent.Move, parentSym).Square;
                    }
                }

                // Refresh a stale leaf incumbent at comparable effort before comparing.
                if (staleIncumbentSq is { } incSq)
                {
                    engine.ClearHash();
                    (int incVal, BookOrigin incOrigin, BookEffort incEffort, _) =
                        BookSearch.Search(engine, parentBoard, parentPlayer, incSq.Bit, limits, cancellationToken);
                    short incClamped = BookMinimax.Clamp(incVal);
                    lock (gate)
                    {
                        if (book.TryGetReplies(parentKey, out List<BookEntry>? parentReplies))
                        {
                            Move canonInc = OpeningBook.Transform(new Move(incSq), parentSym);
                            BookEntry? incEntry = parentReplies.Find(e => e.Move == canonInc);
                            if (incEntry is not null && !(incEntry.Origin == BookOrigin.WinLossDraw && incOrigin == BookOrigin.Heuristic))
                            {
                                incEntry.Set(incClamped, incOrigin, incEffort);
                            }

                            parentBest = parentReplies.Max(e => e.Value);
                        }
                    }
                }

                // Search the bridge position M over all its legal moves.
                ulong midLegal = midBoard.LegalMoves(midPlayer);
                short midValue;
                BookOrigin midOrigin;
                BookEffort midEffort;
                Move midBestMove;

                if (midLegal == 0)
                {
                    engine.ClearHash();
                    (int val, BookOrigin origin, BookEffort effort) =
                        BookSearch.PositionValue(engine, midBoard, midPlayer, limits, cancellationToken);
                    midValue = BookMinimax.Clamp(val);
                    midOrigin = origin;
                    midEffort = effort;
                    midBestMove = Move.Pass;
                }
                else
                {
                    engine.ClearHash();
                    (int val, BookOrigin origin, BookEffort effort, Square bestSq) =
                        BookSearch.Search(engine, midBoard, midPlayer, midLegal, limits, cancellationToken);
                    midValue = BookMinimax.Clamp(val);
                    midOrigin = origin;
                    midEffort = effort;
                    midBestMove = new Move(bestSq);
                }

                short parentValFromBridge = BookMinimax.Clamp(-midValue);
                bool confirmed;
                ulong midRemaining = 0;
                ulong parentRemaining = 0;
                bool refreshParentDev = false;

                lock (gate)
                {
                    evaluated++;
                    if (!book.TryGetReplies(parentKey, out List<BookEntry>? parentReplies) || parentReplies.Count == 0 || book.Contains(midKey))
                    {
                        continue;
                    }

                    parentBest = parentReplies.Max(e => e.Value);
                    confirmed = parentValFromBridge > parentBest;
                    if (!confirmed)
                    {
                        verifiedRejected++;
                        continue;
                    }

                    // Confirmed bridge improves parent: add Move1 to parent and add M with its best move + known book links.
                    Move canonMove1 = OpeningBook.Transform(candidate.Move1, parentSym);
                    bool parentDevInvalidated = book.TryGetDeviation(parentKey, out BookDeviation oldParentDev)
                        && new Move(oldParentDev.Move) == canonMove1;
                    BookEntry? existingMove1 = parentReplies.Find(e => e.Move == canonMove1);
                    if (existingMove1 is null)
                    {
                        book.AddReply(parentKey, new BookEntry(canonMove1, parentValFromBridge, BookOrigin.BackedUp));
                    }
                    else
                    {
                        existingMove1.Set(parentValFromBridge, BookOrigin.BackedUp);
                    }

                    if (parentDevInvalidated)
                    {
                        parentRemaining = UnbookedMask(parentBoard, parentPlayer, parentReplies, parentSym);
                        refreshParentDev = parentRemaining != 0;
                    }

                    List<BookEntry> midReplies = book.GetOrAddReplies(midBoard, midPlayer, out _);
                    Move canonMidBest = OpeningBook.Transform(midBestMove, midSym);
                    book.AddReply(midKey, new BookEntry(canonMidBest, midValue, midOrigin, midEffort));

                    // Link all known book replies from M.
                    foreach (Square sq in Square.InMask(midLegal))
                    {
                        (Board grandBoard, Player grandPlayer) = OpeningBook.Play(midBoard, midPlayer, new Move(sq));
                        if (!book.TryGetReplies(grandBoard, grandPlayer, out List<BookEntry>? grandReplies, out _) || grandReplies.Count == 0)
                        {
                            continue;
                        }

                        short backed = BookMinimax.Clamp(-grandReplies.Max(e => (int)e.Value));
                        Move canonReply = OpeningBook.Transform(new Move(sq), midSym);
                        BookEntry? existingReply = midReplies.Find(e => e.Move == canonReply);
                        if (existingReply is null)
                        {
                            book.AddReply(midKey, new BookEntry(canonReply, backed, BookOrigin.BackedUp));
                        }
                        else
                        {
                            existingReply.Set(backed, BookOrigin.BackedUp);
                        }
                    }

                    midRemaining = UnbookedMask(midBoard, midPlayer, midReplies, midSym);
                    verifiedAdded++;
                }

                // Populate M's deviation (and parent's refreshed deviation if needed) so format v3 invariants hold.
                if (midRemaining != 0)
                {
                    (short devVal, BookOrigin devOrigin, BookEffort devEffort, Square devSq) = BookDeviationCache.SearchOrGet(
                        engine, midBoard, midPlayer, midKey, midSym, midRemaining, limits, cache, cancellationToken);
                    lock (gate)
                    {
                        if (book.TryGetReplies(midKey, out List<BookEntry>? midReplies))
                        {
                            Square canonDev = OpeningBook.Transform(devSq, midSym);
                            if (devVal > midReplies.Max(e => e.Value))
                            {
                                book.AddReply(midKey, new BookEntry(new Move(canonDev), devVal, devOrigin, devEffort));
                            }
                            else if (!midReplies.Exists(e => e.Move == new Move(canonDev)))
                            {
                                book.SetDeviation(midKey, new BookDeviation(canonDev, devVal, devOrigin, devEffort));
                            }
                        }
                    }
                }

                if (refreshParentDev)
                {
                    (short pDevVal, BookOrigin pDevOrigin, BookEffort pDevEffort, Square pDevSq) = BookDeviationCache.SearchOrGet(
                        engine, parentBoard, parentPlayer, parentKey, parentSym, parentRemaining, limits, cache, cancellationToken);
                    lock (gate)
                    {
                        if (book.TryGetReplies(parentKey, out List<BookEntry>? parentReplies))
                        {
                            Square canonPDev = OpeningBook.Transform(pDevSq, parentSym);
                            if (pDevVal > parentReplies.Max(e => e.Value))
                            {
                                book.AddReply(parentKey, new BookEntry(new Move(canonPDev), pDevVal, pDevOrigin, pDevEffort));
                            }
                            else if (!parentReplies.Exists(e => e.Move == new Move(canonPDev)))
                            {
                                book.SetDeviation(parentKey, new BookDeviation(canonPDev, pDevVal, pDevOrigin, pDevEffort));
                            }
                        }
                    }
                }
            }
        }

        ParallelWork.Run(Math.Min(workers, targets.Count), Work, cancellationToken);
        if (verifiedAdded > 0)
        {
            BookMinimax.Run(book);
        }

        return new BookBridgeFillResult(diagnostics, evaluated, verifiedAdded, verifiedRejected);
    }

    private static (int Count, short BestValue) CountKnownBookReplies(OpeningBook book, Board board, Player player)
    {
        ulong legal = board.LegalMoves(player);
        int count = 0;
        short best = short.MinValue;

        if (legal == 0)
        {
            if (board.HasLegalMove(player.Opponent())
                && book.TryGetReplies(board, player.Opponent(), out List<BookEntry>? passReplies, out _)
                && passReplies.Count > 0)
            {
                return (1, BookMinimax.Clamp(-passReplies.Max(e => (int)e.Value)));
            }

            return (0, 0);
        }

        foreach (Square sq in Square.InMask(legal))
        {
            (Board grand, Player opp) = OpeningBook.Play(board, player, new Move(sq));
            if (!book.TryGetReplies(grand, opp, out List<BookEntry>? grandReplies, out _) || grandReplies.Count == 0)
            {
                continue;
            }

            count++;
            short val = BookMinimax.Clamp(-grandReplies.Max(e => (int)e.Value));
            if (val > best)
            {
                best = val;
            }
        }

        return (count, count > 0 ? best : (short)0);
    }

    private static ulong UnbookedMask(Board board, Player player, List<BookEntry> replies, OpeningBook.Symmetry symmetry)
    {
        ulong inBook = 0;
        foreach (BookEntry entry in replies)
        {
            if (OpeningBook.Transform(entry.Move, symmetry).Square is { } sq)
            {
                inBook |= sq.Bit;
            }
        }

        return board.LegalMoves(player) & ~inBook;
    }
}
