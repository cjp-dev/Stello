namespace Stello.Engine;

/// <summary>Summary returned by <see cref="BookTrimmer.Trim"/>.</summary>
internal sealed record BookTrimResult(
    OpeningBook Book,
    int PositionsBefore,
    int MovesBefore,
    int LeavesBefore,
    int PositionsAfter,
    int MovesAfter,
    int LeavesAfter,
    int SeveredEdges);

internal sealed record BookRepairResult(int Repaired, int RepairedExact, int RepairedWinLossDraw);

/// <summary>
/// Prunes unreachable branches and over-deep self-play tails from an opening book (Phase 6 Item 2, <c>trim</c>),
/// keeping the union of positions reachable from <c>d3</c> at <c>ply &lt;= maxPly</c> when Stello plays Black
/// and when Stello plays White, and preserving minimax values across severed <c>BackedUp</c> edges.
/// </summary>
internal static class BookTrimmer
{
    private readonly record struct ProofInterval(int Lo, int Hi)
    {
        public static readonly ProofInterval Unconstrained = new(-64, 64);
    }
    /// <summary>
    /// Returns a trimmed copy of <paramref name="book"/> containing only positions reachable within
    /// <paramref name="heroLoss"/> (for Stello's side), <paramref name="oppLoss"/> (for the opponent, or null for
    /// unlimited), and <paramref name="maxPly"/> (where <c>d3</c> is ply 1).
    /// </summary>
    public static BookTrimResult Trim(OpeningBook book, int heroLoss, int? oppLoss, int maxPly)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentOutOfRangeException.ThrowIfNegative(heroLoss);
        if (oppLoss is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(oppLoss), "Opponent loss must be non-negative.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(maxPly, 1);

        int positionsBefore = book.PositionCount;
        int movesBefore = book.NodeCount;
        int leavesBefore = CountLeaves(book);

        if (!book.Contains(OpeningBook.RootBoard, OpeningBook.RootPlayer))
        {
            return new BookTrimResult(
                OpeningBook.CreateEmpty(),
                positionsBefore, movesBefore, leavesBefore,
                0, 0, 0, 0);
        }

        HashSet<BookKey> blackKeys = ReachableKeys(book, Player.Black, heroLoss, oppLoss, maxPly);
        HashSet<BookKey> whiteKeys = ReachableKeys(book, Player.White, heroLoss, oppLoss, maxPly);
        var keptKeys = new HashSet<BookKey>(blackKeys);
        keptKeys.UnionWith(whiteKeys);

        var boundsCache = new Dictionary<BookKey, ProofInterval>();
        var visiting = new HashSet<BookKey>();

        OpeningBook trimmed = OpeningBook.CreateEmpty();
        int severedEdges = 0;

        foreach (BookLine line in BookTextFormat.Lines(book))
        {
            (BookKey key, _) = OpeningBook.Canonical(line.Board, line.Player);
            if (!keptKeys.Contains(key))
            {
                continue;
            }

            book.TryGetReplies(line.Board, line.Player, out List<BookEntry>? sourceReplies, out OpeningBook.Symmetry sourceSymmetry);
            List<BookEntry> targetReplies = trimmed.GetOrAddReplies(line.Board, line.Player, out OpeningBook.Symmetry targetSymmetry);
            BookKey targetKey = OpeningBook.Canonical(line.Board, line.Player).Key;

            bool heroReachable = (line.Player == Player.Black ? blackKeys : whiteKeys).Contains(key);
            bool oppReachable = (line.Player == Player.Black ? whiteKeys : blackKeys).Contains(key);
            short bestRaw = sourceReplies!.Max(e => e.Value);

            ulong allSourceInBookMask = 0;
            var removedCandidates = new List<BookDeviation>();
            bool removedUnknown = false;

            foreach (BookEntry entry in sourceReplies!)
            {
                Move move = OpeningBook.Transform(entry.Move, sourceSymmetry);
                if (move.Square is { } realSq)
                {
                    allSourceInBookMask |= realSq.Bit;
                }

                (Board child, Player opponent) = OpeningBook.Play(line.Board, line.Player, move);
                BookKey childKey = OpeningBook.Canonical(child, opponent).Key;
                bool childKept = keptKeys.Contains(childKey);

                short value = entry.Value;
                BookOrigin origin = entry.Origin;
                BookEffort effort = entry.Effort;

                bool allowed = childKept
                    || (heroReachable && IsAllowed(bestRaw, entry.Value, heroLoss, isHeroTurn: true))
                    || (oppReachable && IsAllowed(bestRaw, entry.Value, oppLoss, isHeroTurn: false));

                if (origin == BookOrigin.BackedUp && !childKept)
                {
                    (value, origin, effort) = ResolveSeveredEdge(book, child, opponent, entry, boundsCache, visiting);
                    severedEdges++;
                }

                Move canonicalTarget = OpeningBook.Transform(move, targetSymmetry);
                if (allowed)
                {
                    targetReplies.Add(new BookEntry(canonicalTarget, value, origin, effort));
                }
                else if (origin == BookOrigin.Unknown)
                {
                    removedUnknown = true;
                }
                else if (canonicalTarget.Square is { } removedSq && BookEntry.IsSearchOrigin(origin))
                {
                    removedCandidates.Add(new BookDeviation(removedSq, value, origin, effort));
                }
            }

            bool hasOldDev = book.TryGetDeviation(key, out BookDeviation rawOldDev);
            BookDeviation oldDev = hasOldDev
                ? rawOldDev with { Move = OpeningBook.Transform(OpeningBook.Transform(rawOldDev.Move, sourceSymmetry), targetSymmetry) }
                : default;
            bool hadUnbookedBefore = (line.Board.LegalMoves(line.Player) & ~allSourceInBookMask) != 0;

            if (removedCandidates.Count == 0 && !removedUnknown)
            {
                if (hasOldDev && !targetReplies.Exists(e => e.Move == new Move(oldDev.Move)))
                {
                    trimmed.SetDeviation(targetKey, oldDev);
                }
            }
            else if (!removedUnknown && (!hadUnbookedBefore || hasOldDev))
            {
                IEnumerable<BookDeviation> pool = hasOldDev ? removedCandidates.Prepend(oldDev) : removedCandidates;
                BookDeviation bestRemoved = pool
                    .OrderByDescending(d => d.Value)
                    .ThenByDescending(d => d.Effort.EngineVersion)
                    .ThenByDescending(d => d.Effort.DepthReached)
                    .First();
                if (!targetReplies.Exists(e => e.Move == new Move(bestRemoved.Move)))
                {
                    trimmed.SetDeviation(targetKey, bestRemoved);
                }
            }
        }

        BookMinimax.Run(trimmed);

        return new BookTrimResult(
            trimmed,
            positionsBefore, movesBefore, leavesBefore,
            trimmed.PositionCount, trimmed.NodeCount, CountLeaves(trimmed),
            severedEdges);
    }

    private static HashSet<BookKey> ReachableKeys(
        OpeningBook book,
        Player hero,
        int heroLoss,
        int? oppLoss,
        int maxPly)
    {
        var reached = new HashSet<BookKey>();
        var queue = new Queue<(Board Board, Player Player, int Ply)>();

        BookKey rootKey = OpeningBook.Canonical(OpeningBook.RootBoard, OpeningBook.RootPlayer).Key;
        reached.Add(rootKey);
        queue.Enqueue((OpeningBook.RootBoard, OpeningBook.RootPlayer, 1));

        while (queue.Count > 0)
        {
            (Board board, Player player, int ply) = queue.Dequeue();
            if (ply >= maxPly)
            {
                continue;
            }

            if (!book.TryGetReplies(board, player, out List<BookEntry>? replies, out OpeningBook.Symmetry symmetry)
                || replies.Count == 0)
            {
                continue;
            }

            short bestRaw = replies.Max(e => e.Value);
            int? maxLoss = player == hero ? heroLoss : oppLoss;
            bool isHeroTurn = player == hero;

            foreach (BookEntry entry in replies)
            {
                if (!IsAllowed(bestRaw, entry.Value, maxLoss, isHeroTurn))
                {
                    continue;
                }

                Move move = OpeningBook.Transform(entry.Move, symmetry);
                (Board child, Player opponent) = OpeningBook.Play(board, player, move);
                BookKey childKey = OpeningBook.Canonical(child, opponent).Key;

                if (book.Contains(child, opponent) && reached.Add(childKey))
                {
                    queue.Enqueue((child, opponent, ply + 1));
                }
            }
        }

        return reached;
    }

    internal static bool IsAllowed(short bestRaw, short candidateRaw, int? maxLoss, bool isHeroTurn)
    {
        if (maxLoss is null)
        {
            return true;
        }

        if (candidateRaw >= bestRaw)
        {
            return true;
        }

        bool crossesWin = bestRaw > SearchEngine.WinScore && candidateRaw <= SearchEngine.WinScore;
        bool crossesLoss = bestRaw >= -SearchEngine.WinScore && candidateRaw < -SearchEngine.WinScore;

        // Never allow hero to leave a proven win or enter a proven loss across the WinScore boundary.
        if (isHeroTurn && (crossesWin || crossesLoss))
        {
            return false;
        }

        int loss = Math.Max(0, ScoreInUnits(bestRaw) - ScoreInUnits(candidateRaw));
        if (crossesWin || crossesLoss)
        {
            loss += BookExpander.ProvenBoundaryPenalty;
        }

        return loss <= maxLoss.Value;
    }

    internal static int ScoreInUnits(short value)
    {
        if (value > SearchEngine.WinScore)
        {
            return (value - SearchEngine.WinScore) * 100;
        }

        if (value < -SearchEngine.WinScore)
        {
            return (value + SearchEngine.WinScore) * 100;
        }

        return value;
    }

    internal static bool IsUnsupportedProof(BookEntry entry, int childEmptyCount) =>
        IsUnsupportedProof(entry.Origin, entry.Effort, childEmptyCount);

    internal static bool IsUnsupportedProof(BookOrigin origin, BookEffort effort, int childEmptyCount) =>
        origin is BookOrigin.Exact or BookOrigin.WinLossDraw
        && effort.Kind != EffortKind.None
        && effort.DepthReached < childEmptyCount;

    internal static short DowngradeToHeuristic(short value) =>
        Math.Abs((int)value) > SearchEngine.WinScore
            ? (short)Math.Clamp(ScoreInUnits(value), -6400, 6400)
            : value;

    /// <summary>
    /// Downgrades solved leaf entries whose search effort depth is shallower than the child board's empty count,
    /// stripping solved-score sentinels and borrowed descendant metadata, then refreshes backed-up values.
    /// </summary>
    public static BookRepairResult RepairUnsupportedProofs(OpeningBook book)
    {
        ArgumentNullException.ThrowIfNull(book);

        int repairedExact = 0;
        int repairedWld = 0;

        foreach (BookLine line in BookTextFormat.Lines(book))
        {
            book.TryGetReplies(line.Board, line.Player, out List<BookEntry>? replies, out OpeningBook.Symmetry symmetry);
            foreach (BookEntry entry in replies!)
            {
                (Board child, Player opponent) = OpeningBook.Play(line.Board, line.Player, OpeningBook.Transform(entry.Move, symmetry));
                if (book.Contains(child, opponent) || !IsUnsupportedProof(entry, child.EmptyCount))
                {
                    continue;
                }

                if (entry.Origin == BookOrigin.Exact)
                {
                    repairedExact++;
                }
                else
                {
                    repairedWld++;
                }

                entry.Set(DowngradeToHeuristic(entry.Value), BookOrigin.Heuristic, default);
            }
        }

        int repaired = repairedExact + repairedWld;
        if (repaired > 0)
        {
            BookMinimax.Run(book);
        }

        return new BookRepairResult(repaired, repairedExact, repairedWld);
    }

    private static (short Value, BookOrigin Origin, BookEffort Effort) ResolveSeveredEdge(
        OpeningBook book,
        Board child,
        Player opponent,
        BookEntry entry,
        Dictionary<BookKey, ProofInterval> cache,
        HashSet<BookKey> visiting)
    {
        if (!book.Contains(child, opponent))
        {
            return (DowngradeToHeuristic(entry.Value), BookOrigin.Heuristic, default);
        }

        ProofInterval childBounds = ResolveProofBounds(book, child, opponent, cache, visiting);
        int edgeLo = -childBounds.Hi;
        int edgeHi = -childBounds.Lo;

        if (edgeLo == edgeHi)
        {
            return (EncodeSolved(edgeLo), BookOrigin.Exact, default);
        }

        if (edgeLo >= 1)
        {
            return ((short)(SearchEngine.WinScore + edgeLo), BookOrigin.WinLossDraw, default);
        }

        if (edgeHi <= -1)
        {
            return ((short)(edgeHi - SearchEngine.WinScore), BookOrigin.WinLossDraw, default);
        }

        return (DowngradeToHeuristic(entry.Value), BookOrigin.Heuristic, default);
    }

    private static ProofInterval ResolveProofBounds(
        OpeningBook book,
        Board board,
        Player player,
        Dictionary<BookKey, ProofInterval> cache,
        HashSet<BookKey> visiting)
    {
        (BookKey key, OpeningBook.Symmetry symmetry) = OpeningBook.Canonical(board, player);
        if (cache.TryGetValue(key, out ProofInterval cached))
        {
            return cached;
        }

        ulong legalMask = board.LegalMoves(player);
        bool hasMove = legalMask != 0;
        bool oppHasMove = !hasMove && board.HasLegalMove(player.Opponent());
        if (!hasMove && !oppHasMove)
        {
            int terminalDiscs = GameOverDiscs(board, player);
            var exact = new ProofInterval(terminalDiscs, terminalDiscs);
            cache[key] = exact;
            return exact;
        }

        if (!book.TryGetReplies(key, out List<BookEntry>? replies) || replies.Count == 0 || !visiting.Add(key))
        {
            return ProofInterval.Unconstrained;
        }

        try
        {
            int bestLo = int.MinValue;
            int bestHi = int.MinValue;

            if (hasMove)
            {
                foreach (Square sq in Square.InMask(legalMask))
                {
                    ProofInterval bounds = LegalMoveBounds(book, board, player, new Move(sq), symmetry, replies, cache, visiting);
                    bestLo = Math.Max(bestLo, bounds.Lo);
                    bestHi = Math.Max(bestHi, bounds.Hi);
                }
            }
            else
            {
                ProofInterval bounds = LegalMoveBounds(book, board, player, Move.Pass, symmetry, replies, cache, visiting);
                bestLo = bounds.Lo;
                bestHi = bounds.Hi;
            }

            var interval = new ProofInterval(bestLo, bestHi);
            cache[key] = interval;
            return interval;
        }
        finally
        {
            visiting.Remove(key);
        }
    }

    private static ProofInterval LegalMoveBounds(
        OpeningBook book,
        Board board,
        Player player,
        Move move,
        OpeningBook.Symmetry symmetry,
        List<BookEntry> replies,
        Dictionary<BookKey, ProofInterval> cache,
        HashSet<BookKey> visiting)
    {
        Move canonical = OpeningBook.Transform(move, symmetry);
        BookEntry? reply = replies.Find(e => e.Move == canonical);
        if (reply is null)
        {
            return ProofInterval.Unconstrained;
        }

        (Board nextBoard, Player nextPlayer) = OpeningBook.Play(board, player, move);
        if (book.Contains(nextBoard, nextPlayer))
        {
            ProofInterval next = ResolveProofBounds(book, nextBoard, nextPlayer, cache, visiting);
            return new ProofInterval(-next.Hi, -next.Lo);
        }

        return DirectLeafBounds(reply, nextBoard.EmptyCount);
    }

    private static ProofInterval DirectLeafBounds(BookEntry entry, int childEmptyCount)
    {
        if (IsUnsupportedProof(entry, childEmptyCount))
        {
            return ProofInterval.Unconstrained;
        }

        int value = entry.Value;
        return entry.Origin switch
        {
            BookOrigin.Exact when value == 0 => new(0, 0),
            BookOrigin.Exact when value > SearchEngine.WinScore && value <= SearchEngine.WinScore + 64 =>
                new(value - SearchEngine.WinScore, value - SearchEngine.WinScore),
            BookOrigin.Exact when value < -SearchEngine.WinScore && value >= -SearchEngine.WinScore - 64 =>
                new(value + SearchEngine.WinScore, value + SearchEngine.WinScore),
            BookOrigin.WinLossDraw when value > SearchEngine.WinScore && value <= SearchEngine.WinScore + 64 =>
                new(1, 64),
            BookOrigin.WinLossDraw when value < -SearchEngine.WinScore && value >= -SearchEngine.WinScore - 64 =>
                new(-64, -1),
            BookOrigin.WinLossDraw when value == 0 && entry.Effort.EngineVersion > 0 =>
                new(0, 0),
            _ => ProofInterval.Unconstrained,
        };
    }

    private static short EncodeSolved(int discs) => discs > 0
        ? (short)(SearchEngine.WinScore + discs)
        : discs < 0
            ? (short)(discs - SearchEngine.WinScore)
            : (short)0;

    private static int GameOverDiscs(Board board, Player player)
    {
        int difference = board.Count(player) - board.Count(player.Opponent());
        int empties = board.EmptyCount;
        return difference > 0 ? difference + empties
            : difference < 0 ? difference - empties
            : 0;
    }

    private static int CountLeaves(OpeningBook book)
    {
        int leaves = 0;
        foreach (BookLine line in BookTextFormat.Lines(book))
        {
            book.TryGetReplies(line.Board, line.Player, out List<BookEntry>? replies, out OpeningBook.Symmetry symmetry);
            foreach (BookEntry entry in replies!)
            {
                (Board child, Player opponent) = OpeningBook.Play(line.Board, line.Player, OpeningBook.Transform(entry.Move, symmetry));
                if (!book.Contains(child, opponent))
                {
                    leaves++;
                }
            }
        }

        return leaves;
    }
}
