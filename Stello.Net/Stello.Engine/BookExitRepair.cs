using System.Diagnostics;
using System.Globalization;

namespace Stello.Engine;

/// <summary>An observed off-book exit position aggregated across games by canonical key (Phase 7 Item 3B).</summary>
internal sealed record ObservedExit(
    BookKey Key,
    string Line,
    int Ply,
    bool IsLeafExit,
    Move? PlayedMove,
    int Count,
    int Reentries,
    double AvgDiscsForMover);

/// <summary>
/// Records the first off-book exit position, exit type (leaf vs unlisted deviation), book re-entries, and
/// mover disc outcomes from completed games, deduplicated by canonical symmetry/transposition key.
/// </summary>
internal static class BookExitAnalyzer
{
    public static List<ObservedExit> Analyze(OpeningBook book, IEnumerable<(string MoveLine, int DiscsBlack)> games)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(games);

        Dictionary<BookKey, string> bookLines = BookTextFormat.Lines(book)
            .ToDictionary(l => OpeningBook.Canonical(l.Board, l.Player).Key, l => l.Moves);

        var stats = new Dictionary<BookKey, ExitAccumulator>();

        foreach ((string moveLine, int discsBlack) in games)
        {
            if (string.IsNullOrWhiteSpace(moveLine) || moveLine.Length % 2 != 0)
            {
                continue;
            }

            Board board = Board.Initial;
            Player player = Player.Black;
            bool leftBook = false;
            BookKey exitKey = default;
            ExitAccumulator? activeExit = null;
            bool reentered = false;

            int totalPlies = moveLine.Length / 2;
            for (int plyIndex = 0; plyIndex < totalPlies; plyIndex++)
            {
                string token = moveLine.Substring(2 * plyIndex, 2);
                Move move = token == "--" ? Move.Pass : new Move(Square.Parse(token));
                if (!OpeningBook.IsLegal(board, player, move))
                {
                    break;
                }

                Board prevBoard = board;
                Player prevPlayer = player;
                bool prevInBook = book.Contains(prevBoard, prevPlayer);

                (board, player) = OpeningBook.Play(board, player, move);
                int ply = plyIndex + 1;

                if (!leftBook)
                {
                    if (ply == 1)
                    {
                        if (!book.Contains(board, player))
                        {
                            break;
                        }

                        continue;
                    }

                    if (prevInBook && !book.Contains(board, player) && !board.IsGameOver)
                    {
                        leftBook = true;
                        (exitKey, _) = OpeningBook.Canonical(board, player);
                        (BookKey parentKey, _) = OpeningBook.Canonical(prevBoard, prevPlayer);
                        string parentLine = bookLines[parentKey];
                        (Board canonParentBoard, _) = BookTextFormat.Replay(parentLine);
                        OpeningBook.Symmetry toParentFrame = FindMatchingSymmetry(prevBoard, canonParentBoard);
                        Move parentFrameMove = OpeningBook.Transform(move, toParentFrame);
                        string normalizedLine = parentLine + BookTextFormat.MoveText(parentFrameMove);

                        book.TryGetReplies(prevBoard, prevPlayer, out List<BookEntry>? parentReplies, out OpeningBook.Symmetry parentSym);
                        Move canonMove = OpeningBook.Transform(move, parentSym);
                        bool isLeafExit = parentReplies!.Exists(e => e.Move == canonMove);

                        if (!stats.TryGetValue(exitKey, out activeExit))
                        {
                            activeExit = new ExitAccumulator(exitKey, normalizedLine, ply, isLeafExit, parentFrameMove);
                            stats.Add(exitKey, activeExit);
                        }

                        int discsForMover = player == Player.Black ? discsBlack : -discsBlack;
                        activeExit.Count++;
                        activeExit.DiscsSum += discsForMover;
                    }
                }
                else if (!reentered && book.Contains(board, player))
                {
                    reentered = true;
                    activeExit!.Reentries++;
                }
            }
        }

        return stats.Values
            .Select(a => new ObservedExit(
                a.Key,
                a.Line,
                a.Ply,
                a.IsLeafExit,
                a.PlayedMove,
                a.Count,
                a.Reentries,
                a.Count > 0 ? a.DiscsSum / a.Count : 0))
            .OrderByDescending(e => e.Count)
            .ThenBy(e => e.Ply)
            .ThenBy(e => e.Line, StringComparer.Ordinal)
            .ToList();
    }

    public static List<(string MoveLine, int DiscsBlack)> ReadGames(string path)
    {
        var games = new List<(string, int)>();
        foreach (string raw in File.ReadLines(path))
        {
            if (string.IsNullOrWhiteSpace(raw) || raw.StartsWith('#'))
            {
                continue;
            }

            string[] parts = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && int.TryParse(parts[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int discs))
            {
                games.Add((parts[0], discs));
            }
        }

        return games;
    }

    public static void WriteExits(TextWriter writer, IReadOnlyList<ObservedExit> exits)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(exits);

        writer.WriteLine("# <line> <count> <reentries> <leaf|dev> <ply> <avgDiscsForMover>");
        foreach (ObservedExit exit in exits)
        {
            string kind = exit.IsLeafExit ? "leaf" : "dev";
            writer.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{exit.Line} {exit.Count} {exit.Reentries} {kind} {exit.Ply} {exit.AvgDiscsForMover:0.00}"));
        }
    }

    public static List<ObservedExit> ReadExits(TextReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);

        var exits = new List<ObservedExit>();
        while (reader.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
            {
                continue;
            }

            string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 6)
            {
                continue;
            }

            if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int count)
                || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int reentries)
                || !int.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out int ply)
                || !double.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out double avg))
            {
                continue;
            }

            (Board board, Player player) = BookTextFormat.Replay(parts[0]);
            BookKey key = OpeningBook.Canonical(board, player).Key;
            bool isLeaf = parts[3].Equals("leaf", StringComparison.OrdinalIgnoreCase);
            string moveText = parts[0][^2..];
            Move played = moveText == "--" ? Move.Pass : new Move(Square.Parse(moveText));
            exits.Add(new ObservedExit(key, parts[0], ply, isLeaf, played, count, reentries, avg));
        }

        return exits;
    }

    private static OpeningBook.Symmetry FindMatchingSymmetry(Board source, Board target)
    {
        for (OpeningBook.Symmetry s = OpeningBook.Symmetry.Identity; s <= OpeningBook.Symmetry.HalfTurn; s++)
        {
            if (OpeningBook.Transform(source, s) == target)
            {
                return s;
            }
        }

        return OpeningBook.Symmetry.Identity;
    }

    private sealed class ExitAccumulator(BookKey key, string line, int ply, bool isLeafExit, Move? playedMove)
    {
        public BookKey Key { get; } = key;
        public string Line { get; } = line;
        public int Ply { get; } = ply;
        public bool IsLeafExit { get; } = isLeafExit;
        public Move? PlayedMove { get; } = playedMove;
        public int Count { get; set; }
        public int Reentries { get; set; }
        public double DiscsSum { get; set; }
    }
}

internal sealed record ExitRepairProgress(
    int Done,
    int Total,
    int Ply,
    string Line,
    bool AddedPosition,
    int AddedMoves,
    bool ChoiceChanged,
    TimeSpan Elapsed);

internal sealed record ExitRepairResult(
    int Processed,
    int AddedPositions,
    int AddedMoves,
    int ChoiceChanges);

/// <summary>
/// Repairs and extends frequently reached observed book exits (Phase 7 Item 3B): expands missing child exits and
/// verifies/adds unlisted parent deviations where the move choice changes or falls within <c>threshold</c>.
/// </summary>
internal sealed class BookExitRepair
{
    private readonly OpeningBook _book;
    private readonly SearchLimits _limits;
    private readonly List<ObservedExit> _targets;
    private readonly int _maxPly;
    private readonly int _threshold;
    private readonly int _workers;
    private readonly int _hashBits;
    private readonly BookDeviationCache? _cache;

    public BookExitRepair(
        OpeningBook book,
        IReadOnlyList<ObservedExit> exits,
        SearchLimits limits,
        int maxSteps = 200,
        int maxPly = 28,
        int threshold = 100,
        int workers = 1,
        int hashBits = 19,
        BookDeviationCache? cache = null)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(exits);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxSteps, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPly, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(threshold);
        ArgumentOutOfRangeException.ThrowIfLessThan(workers, 1);

        _book = book;
        _limits = limits;
        _maxPly = maxPly;
        _threshold = threshold;
        _workers = workers;
        _hashBits = hashBits;
        _cache = cache;
        _targets = exits
            .Where(e => e.Ply <= _maxPly && e.Line.Length >= 4)
            .GroupBy(e => e.Key)
            .Select(g => g.First())
            .Take(maxSteps)
            .ToList();
    }

    public int TargetCount => _targets.Count;

    public ExitRepairResult Run(
        Action<ExitRepairProgress>? stepped,
        Action? checkpoint,
        int saveEvery,
        CancellationToken cancellationToken)
    {
        if (_targets.Count == 0)
        {
            return new ExitRepairResult(0, 0, 0, 0);
        }

        int next = -1;
        int done = 0;
        int totalPositions = 0;
        int totalMoves = 0;
        int totalChanges = 0;
        var gate = new object();

        void Work()
        {
            var engine = new SearchEngine(_hashBits);
            int index;
            while ((index = Interlocked.Increment(ref next)) < _targets.Count)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ObservedExit exit = _targets[index];
                long start = Stopwatch.GetTimestamp();

                (Board exitBoard, Player exitPlayer) = BookTextFormat.Replay(exit.Line);
                (BookKey exitKey, OpeningBook.Symmetry exitSym) = OpeningBook.Canonical(exitBoard, exitPlayer);
                string parentLine = exit.Line[..^2];
                (Board parentBoard, Player parentPlayer) = BookTextFormat.Replay(parentLine);
                (BookKey parentKey, OpeningBook.Symmetry parentSym) = OpeningBook.Canonical(parentBoard, parentPlayer);
                string lastToken = exit.Line[^2..];
                Move playedMove = lastToken == "--" ? Move.Pass : new Move(Square.Parse(lastToken));

                bool addedPos = false;
                int addedMoves = 0;
                bool choiceChanged = false;

                // 1) If deviation exit (move unlisted at parent), verify played move vs stale incumbent on parent.
                if (!exit.IsLeafExit && playedMove.Square is { } playedSq)
                {
                    bool shouldCheckParent;
                    Move? staleBestMove = null;
                    lock (gate)
                    {
                        shouldCheckParent = _book.TryGetReplies(parentKey, out List<BookEntry>? parentReplies)
                            && !parentReplies.Exists(e => e.Move == OpeningBook.Transform(playedMove, parentSym));
                        if (shouldCheckParent && parentReplies!.Count > 0)
                        {
                            BookEntry incumbent = parentReplies.OrderByDescending(e => e.Value).First();
                            if (incumbent.Origin != BookOrigin.Exact
                                && incumbent.Origin != BookOrigin.BackedUp
                                && (incumbent.Effort.Kind == EffortKind.None || incumbent.Effort.EngineVersion < OpeningBook.EngineVersion))
                            {
                                staleBestMove = OpeningBook.Transform(incumbent.Move, parentSym);
                            }
                        }
                    }

                    if (shouldCheckParent)
                    {
                        if (staleBestMove is { Square: { } incumbentSq })
                        {
                            engine.ClearHash();
                            (int incVal, BookOrigin incOrigin, BookEffort incEffort, _) =
                                BookSearch.Search(engine, parentBoard, parentPlayer, incumbentSq.Bit, _limits, cancellationToken);
                            lock (gate)
                            {
                                if (_book.TryGetReplies(parentKey, out List<BookEntry>? replies))
                                {
                                    Move canonInc = OpeningBook.Transform(staleBestMove.Value, parentSym);
                                    BookEntry? incEntry = replies.Find(e => e.Move == canonInc);
                                    if (incEntry is not null
                                        && incEntry.Origin != BookOrigin.Exact
                                        && !(incEntry.Origin == BookOrigin.WinLossDraw && incOrigin == BookOrigin.Heuristic))
                                    {
                                        incEntry.Set(BookMinimax.Clamp(incVal), incOrigin, incEffort);
                                    }
                                }
                            }
                        }

                        engine.ClearHash();
                        (int devVal, BookOrigin devOrigin, BookEffort devEffort, _) =
                            BookSearch.Search(engine, parentBoard, parentPlayer, playedSq.Bit, _limits, cancellationToken);
                        short devClamped = BookMinimax.Clamp(devVal);

                        lock (gate)
                        {
                            if (_book.TryGetReplies(parentKey, out List<BookEntry>? replies))
                            {
                                short bestBefore = replies.Max(e => e.Value);
                                Move canonDev = OpeningBook.Transform(playedMove, parentSym);
                                if (!replies.Exists(e => e.Move == canonDev)
                                    && BookCalclib.IsWithinThreshold(bestBefore, devClamped, _threshold))
                                {
                                    _book.AddReply(parentKey, new BookEntry(canonDev, devClamped, devOrigin, devEffort));
                                    addedMoves++;
                                    if (devClamped > bestBefore)
                                    {
                                        choiceChanged = true;
                                    }
                                }
                            }
                        }
                    }
                }

                // 2) Expand missing child exit position or add deviation at exit position (only if reachable from parent).
                bool inBook;
                bool reachableFromParent;
                lock (gate)
                {
                    inBook = _book.Contains(exitKey);
                    reachableFromParent = inBook
                        || (_book.TryGetReplies(parentKey, out List<BookEntry>? pr)
                            && pr.Exists(e => e.Move == OpeningBook.Transform(playedMove, parentSym)));
                }

                if (!inBook && reachableFromParent && !exitBoard.IsGameOver)
                {
                    ulong legal = exitBoard.LegalMoves(exitPlayer);
                    if (legal == 0)
                    {
                        engine.ClearHash();
                        (int val, BookOrigin origin, BookEffort effort) =
                            BookSearch.PositionValue(engine, exitBoard, exitPlayer, _limits, cancellationToken);
                        lock (gate)
                        {
                            if (!_book.Contains(exitKey))
                            {
                                List<BookEntry> newReplies = _book.GetOrAddReplies(exitBoard, exitPlayer, out _);
                                newReplies.Add(new BookEntry(Move.Pass, BookMinimax.Clamp(val), origin, effort));
                                addedPos = true;
                                addedMoves++;
                            }
                        }
                    }
                    else
                    {
                        (short val, BookOrigin origin, BookEffort effort, Square bestSq) = BookDeviationCache.SearchOrGet(
                            engine, exitBoard, exitPlayer, exitKey, exitSym, legal, _limits, _cache, cancellationToken);
                        lock (gate)
                        {
                            if (!_book.Contains(exitKey))
                            {
                                List<BookEntry> newReplies = _book.GetOrAddReplies(exitBoard, exitPlayer, out OpeningBook.Symmetry sym);
                                newReplies.Add(new BookEntry(OpeningBook.Transform(new Move(bestSq), sym), val, origin, effort));
                                addedPos = true;
                                addedMoves++;
                            }
                        }
                    }
                }
                else
                {
                    ulong remaining = 0;
                    lock (gate)
                    {
                        if (_book.TryGetReplies(exitKey, out List<BookEntry>? replies) && replies.Count > 0)
                        {
                            ulong inBookMask = 0;
                            foreach (BookEntry e in replies)
                            {
                                if (OpeningBook.Transform(e.Move, exitSym).Square is { } sq)
                                {
                                    inBookMask |= sq.Bit;
                                }
                            }

                            remaining = exitBoard.LegalMoves(exitPlayer) & ~inBookMask;
                        }
                    }

                    if (remaining != 0)
                    {
                        (short candVal, BookOrigin candOrigin, BookEffort candEffort, Square candSq) = BookDeviationCache.SearchOrGet(
                            engine, exitBoard, exitPlayer, exitKey, exitSym, remaining, _limits, _cache, cancellationToken);
                        lock (gate)
                        {
                            if (_book.TryGetReplies(exitKey, out List<BookEntry>? replies) && replies.Count > 0)
                            {
                                short currentBest = replies.Max(e => e.Value);
                                Move canon = OpeningBook.Transform(new Move(candSq), exitSym);
                                if (!replies.Exists(e => e.Move == canon))
                                {
                                    if (BookCalclib.IsWithinThreshold(currentBest, candVal, _threshold))
                                    {
                                        _book.AddReply(exitKey, new BookEntry(canon, candVal, candOrigin, candEffort));
                                        addedMoves++;
                                        if (candVal > currentBest)
                                        {
                                            choiceChanged = true;
                                        }
                                    }
                                    else
                                    {
                                        _book.SetDeviation(exitKey, new BookDeviation(canon.Square!.Value, candVal, candOrigin, candEffort));
                                    }
                                }
                            }
                        }
                    }
                }

                lock (gate)
                {
                    done++;
                    if (addedPos) totalPositions++;
                    totalMoves += addedMoves;
                    if (choiceChanged) totalChanges++;
                    stepped?.Invoke(new ExitRepairProgress(
                        done, _targets.Count, exit.Ply, exit.Line, addedPos, addedMoves, choiceChanged, Stopwatch.GetElapsedTime(start)));
                    if (saveEvery > 0 && done % saveEvery == 0)
                    {
                        BookMinimax.Run(_book);
                        checkpoint?.Invoke();
                    }
                }
            }
        }

        ParallelWork.Run(Math.Min(_workers, _targets.Count), Work, cancellationToken);
        lock (gate)
        {
            BookMinimax.Run(_book);
        }

        return new ExitRepairResult(done, totalPositions, totalMoves, totalChanges);
    }
}
