using System.Diagnostics;

namespace Stello.Engine;

public enum GameResult
{
    BlackWins,
    WhiteWins,
    Draw,
}

public enum BookLearningStage
{
    EvaluatingPositions,
    PlayingGame,
}

public sealed record BookLearningProgress(BookLearningStage Stage, int PositionsEvaluated, int GamesPlayed, int NodeCount);

/// <summary>Configuration for the deviation-aware book learner.</summary>
public sealed record BookLearningOptions(
    int MaxGamePly = 36,
    int? MaxPliesAfterBookExit = 10,
    int Omega = 50,
    int DoeThreshold = 100,
    int DoeMaxPly = 30,
    int MaxDoeExpansions = 8,
    int DoeWaveSize = 4,
    TimeSpan? Budget = null)
{
    public static readonly BookLearningOptions Default = new();
}

/// <summary>
/// Unified deviation-aware opening book learner for Stello.BookTool, desktop Evaluate Book / self-play, and Stello GGS.
/// After adding a game, it searches unsearched leaves and missing/stale deviations, backs values up with minimax, and
/// runs a budgeted Lincke drop-out expansion step limited to the learned line and positions whose values changed.
/// Not thread-safe; nothing else may use the book while it learns.
/// </summary>
public sealed class BookLearner
{
    // C++ mmgame: a move in an added game is a sure win (or loss) for the player who makes it.
    private const short WinValue = 32665;

    // C++ mmgame default cap when MaxPliesAfterBookExit is not set.
    internal const int LegacyMaxGameDepth = 56;

    // Save every 10 searched positions in sequential/self-play mode.
    private const int CheckpointInterval = 10;

    private readonly OpeningBook _book;
    private readonly SearchEngine _engine;
    private readonly SearchLimits _limits;
    private readonly Random _random;
    private readonly BookLearningOptions _options;
    private readonly Action<OpeningBook>? _checkpoint;
    private readonly HashSet<BookKey> _touchedLines = [];
    private IProgress<BookLearningProgress>? _progress;
    private BookLearningStage _stage;

    /// <param name="limits">How long each position is searched (master book: 60 s, 1 thread per position).</param>
    /// <param name="checkpoint">Called now and then to save the book, so a long run is not lost.</param>
    public BookLearner(
        OpeningBook book,
        SearchEngine engine,
        SearchLimits limits,
        Random random,
        Action<OpeningBook>? checkpoint = null)
        : this(book, engine, limits, random, BookLearningOptions.Default, checkpoint)
    {
    }

    public BookLearner(
        OpeningBook book,
        SearchEngine engine,
        SearchLimits limits,
        Random random,
        BookLearningOptions options,
        Action<OpeningBook>? checkpoint = null)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(random);
        ArgumentNullException.ThrowIfNull(options);

        _book = book;
        _engine = engine;
        _limits = limits;
        _random = random;
        _options = options;
        _checkpoint = checkpoint;
    }

    public int PositionsEvaluated { get; private set; }

    public int GamesPlayed { get; private set; }

    public BookLearningOptions Options => _options;

    /// <summary>Adds the moves of a game to the book (normalised to d3); existing moves are kept.</summary>
    /// <exception cref="ArgumentException">The moves are not a legal game from the start position.</exception>
    public void AddGame(IReadOnlyList<Move> moves, GameResult result) =>
        AddGame(moves, result, _options.MaxGamePly, _options.MaxPliesAfterBookExit);

    /// <summary>Adds the moves of a game to the book up to an explicit ply limit / post-exit depth.</summary>
    /// <exception cref="ArgumentException">The moves are not a legal game from the start position.</exception>
    public void AddGame(IReadOnlyList<Move> moves, GameResult result, int maxPly, int? maxPliesAfterBookExit = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPly, 1);
        if (maxPliesAfterBookExit is < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxPliesAfterBookExit), "Post-exit ply limit must be positive.");
        }

        if (moves.Count < 2 || moves[0].IsPass)
        {
            return;
        }

        // Validate every move up to maxPly before mutating the book so a bad later move never leaves partial entries behind.
        int validateLimit = Math.Min(moves.Count, maxPly + 1);
        Board probeBoard = Apply(Board.Initial, Player.Black, moves[0]);
        Player probePlayer = Player.White;
        int? bookExitPly = null;

        for (int ply = 1; ply < validateLimit; ply++)
        {
            Move move = moves[ply];
            Board nextProbe = Apply(probeBoard, probePlayer, move);
            if (bookExitPly is null)
            {
                if (!_book.TryGetReplies(probeBoard, probePlayer, out List<BookEntry>? probeReplies, out OpeningBook.Symmetry probeSym)
                    || !probeReplies.Exists(e => e.Move == OpeningBook.Transform(move, probeSym)))
                {
                    bookExitPly = ply;
                }
            }

            probeBoard = nextProbe;
            probePlayer = probePlayer.Opponent();
        }

        int limit = validateLimit;
        if (maxPliesAfterBookExit is { } afterExit && bookExitPly is { } exitPly)
        {
            // Keep all existing book plies plus at most afterExit new plies (always at least 1 new move).
            limit = Math.Min(validateLimit, exitPly + afterExit);
        }

        Board board = Apply(Board.Initial, Player.Black, moves[0]);
        Player player = Player.White;

        for (int ply = 1; ply < limit; ply++)
        {
            Move move = moves[ply];
            Board next = Apply(board, player, move);

            (BookKey key, OpeningBook.Symmetry symmetry) = OpeningBook.Canonical(board, player);
            _touchedLines.Add(key);

            _book.GetOrAddReplies(board, player, out _);
            Move canonical = OpeningBook.Transform(move, symmetry);
            _book.AddReply(key, new BookEntry(canonical, ValueFor(player, result), BookOrigin.Unknown));

            board = next;
            player = player.Opponent();
        }
    }

    /// <summary>
    /// Searches unsearched leaves and missing/stale deviations, backs values up, and runs the scoped Lincke DOE step.
    /// </summary>
    public void EvaluatePositions(IProgress<BookLearningProgress>? progress = null, CancellationToken cancellationToken = default) =>
        RunLearning(
            workers: 1,
            hashBits: _engine.HashBits,
            options: _options with { Budget = null },
            progress,
            cancellationToken);

    /// <summary>
    /// The number of Phase 1 searches (unsearched leaves plus missing/stale deviations) that learning would run now.
    /// Returns 0 on an unchanged book whose incomplete positions already carry current deviations.
    /// </summary>
    public int CountSearches()
    {
        (List<PendingLeafSearch> leaves, List<PendingDeviationSearch> deviations) = CollectPhase1Searches(linkKnownChildren: false);
        return leaves.Count + deviations.Count;
    }

    /// <summary>
    /// Runs the deviation-aware learner on <paramref name="workers"/> engines at once, like the book tool's <c>recalc</c>:
    /// one thread per position, a clean <paramref name="hashBits"/> table per search, and deterministic commits after each wave.
    /// </summary>
    public void EvaluatePositionsInParallel(
        int workers,
        int hashBits,
        TimeSpan? budget = null,
        IProgress<BookLearningProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(workers, 1);
        RunLearning(
            workers,
            hashBits,
            options: _options with { Budget = budget ?? _options.Budget },
            progress,
            cancellationToken);
    }

    /// <summary>Backs the values up the tree and sorts every list of replies best first (C++: minmax_lib, sort_lib).</summary>
    public void Minimax() => BookMinimax.Run(_book);

    /// <summary>The engine plays a game against itself with the book, until the endgame is solved (C++: splay).</summary>
    public (IReadOnlyList<Move> Moves, GameResult Result) PlayGame(CancellationToken cancellationToken = default)
    {
        var computer = new ComputerPlayer(_engine, _book, _random);
        var game = new Game();

        while (!game.IsGameOver)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (game.MustPass)
            {
                game.Pass();
                continue;
            }

            Player mover = game.ToMove;
            SearchResult result = computer.ChooseMove(game.Board, mover, _limits, cancellationToken: cancellationToken);
            game.Play(result.Move);

            if (result.Kind == ScoreKind.Exact)
            {
                return (game.PlayedMoves.ToList(), ResultFor(mover, result.Score));
            }
        }

        return (game.PlayedMoves.ToList(), game.Winner switch
        {
            Player.Black => GameResult.BlackWins,
            Player.White => GameResult.WhiteWins,
            _ => GameResult.Draw,
        });
    }

    /// <summary>
    /// Evaluates the book, then plays games against itself and learns them, until cancelled (C++: selfplay).
    /// </summary>
    /// <param name="gamePlayed">Called after each game, e.g. to write the SELFPLAY log.</param>
    /// <exception cref="OperationCanceledException">Always, when <paramref name="cancellationToken"/> is cancelled.</exception>
    public void SelfPlay(
        IProgress<BookLearningProgress>? progress,
        CancellationToken cancellationToken,
        Action<int, IReadOnlyList<Move>>? gamePlayed = null) =>
        SelfPlay(workers: 1, hashBits: _engine.HashBits, progress, cancellationToken, gamePlayed);

    public void SelfPlay(
        int workers,
        int hashBits,
        IProgress<BookLearningProgress>? progress,
        CancellationToken cancellationToken,
        Action<int, IReadOnlyList<Move>>? gamePlayed = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(workers, 1);
        LearnCycle(workers, hashBits, progress, cancellationToken);

        while (true)
        {
            _stage = BookLearningStage.PlayingGame;
            Report();
            (IReadOnlyList<Move> moves, GameResult result) = PlayGame(cancellationToken);
            AddGame(moves, result);
            GamesPlayed++;
            _checkpoint?.Invoke(_book);
            gamePlayed?.Invoke(GamesPlayed, moves);

            LearnCycle(workers, hashBits, progress, cancellationToken);
        }
    }

    private void LearnCycle(int workers, int hashBits, IProgress<BookLearningProgress>? progress, CancellationToken cancellationToken)
    {
        if (workers > 1)
        {
            EvaluatePositionsInParallel(workers, hashBits, budget: _options.Budget, progress, cancellationToken);
        }
        else
        {
            EvaluatePositions(progress, cancellationToken);
        }

        Minimax();
        _checkpoint?.Invoke(_book);
    }

    private void RunLearning(
        int workers,
        int hashBits,
        BookLearningOptions options,
        IProgress<BookLearningProgress>? progress,
        CancellationToken cancellationToken)
    {
        _progress = progress;
        _stage = BookLearningStage.EvaluatingPositions;

        if (!_book.Contains(OpeningBook.RootBoard, OpeningBook.RootPlayer))
        {
            _touchedLines.Clear();
            return;
        }

        var clock = Stopwatch.StartNew();
        SearchLimits searchLimits = _limits with { Threads = 1 };
        Dictionary<BookKey, short> valuesBefore = SnapshotBestValues();

        // Phase 1: link known transpositions, then search unsearched leaves first and missing/stale deviations next.
        (List<PendingLeafSearch> leaves, List<PendingDeviationSearch> deviations) = CollectPhase1Searches(linkKnownChildren: true);

        var step1Touched = new HashSet<BookKey>();

        if (leaves.Count > 0)
        {
            var leafResults = new (int Value, BookOrigin Origin, BookEffort Effort)[leaves.Count];
            RunSearchBatch(
                leaves.Count,
                workers,
                hashBits,
                budget: null, // Always finish unsearched leaves so no Unknown (±32665) sentinel remains.
                clock,
                (engine, index) =>
                {
                    PendingLeafSearch leaf = leaves[index];
                    engine.ClearHash();
                    leafResults[index] = BookSearch.PositionValue(engine, leaf.Board, leaf.Player, searchLimits, cancellationToken);
                },
                cancellationToken);

            for (int i = 0; i < leaves.Count; i++)
            {
                PendingLeafSearch leaf = leaves[i];
                (int value, BookOrigin origin, BookEffort effort) = leafResults[i];
                short entryVal = BookMinimax.Clamp(-value);
                foreach (BookEntry entry in leaf.Entries)
                {
                    entry.Set(entryVal, origin, effort);
                }

                foreach (BookKey parentKey in leaf.ParentKeys)
                {
                    step1Touched.Add(parentKey);
                }
            }
        }

        if (deviations.Count > 0)
        {
            var devResults = new (bool Done, short Value, BookOrigin Origin, BookEffort Effort, Square Move)[deviations.Count];
            RunSearchBatch(
                deviations.Count,
                workers,
                hashBits,
                options.Budget,
                clock,
                (engine, index) =>
                {
                    PendingDeviationSearch dev = deviations[index];
                    engine.ClearHash();
                    (int value, BookOrigin origin, BookEffort effort, Square square) =
                        BookSearch.Search(engine, dev.Board, dev.Player, dev.Others, searchLimits, cancellationToken);
                    devResults[index] = (true, BookMinimax.Clamp(value), origin, effort, square);
                },
                cancellationToken);

            for (int i = 0; i < deviations.Count; i++)
            {
                if (!devResults[i].Done)
                {
                    continue;
                }

                PendingDeviationSearch dev = deviations[i];
                (_, short val, BookOrigin origin, BookEffort effort, Square square) = devResults[i];
                Square canonSq = OpeningBook.Transform(square, dev.Symmetry);
                if (_book.TryGetReplies(dev.Key, out List<BookEntry>? replies)
                    && !replies.Exists(e => e.Move == new Move(canonSq)))
                {
                    _book.SetDeviation(dev.Key, new BookDeviation(canonSq, val, origin, effort));
                }

                step1Touched.Add(dev.Key);
            }
        }

        // Phase 2: back up values bottom-up (promoting true beating deviations before propagating to parents),
        // fetch replacement deviations for promoted positions, and compute the scoped set eligible for DOE.
        var scope = new HashSet<BookKey>(_touchedLines);
        scope.UnionWith(step1Touched);

        PromoteBeatingAndRefreshDeviations(scope, workers, hashBits, searchLimits, options.Budget, clock, cancellationToken);
        AddChangedValueKeys(valuesBefore, scope);

        if (scope.Count == 0)
        {
            _touchedLines.Clear();
            return;
        }

        // Phase 3: budgeted deterministic wave-parallel Lincke DOE step limited to scope.
        int expansionsDone = 0;

        while (expansionsDone < options.MaxDoeExpansions)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (options.Budget is { } budget && clock.Elapsed >= budget)
            {
                BookMinimax.RunAndPromoteBeatingDeviations(_book);
                break;
            }

            int remainingExpansions = options.MaxDoeExpansions - expansionsDone;
            List<DoeCandidate> wave = SelectDoeWave(scope, options, remainingExpansions);
            if (wave.Count == 0)
            {
                break;
            }

            Dictionary<BookKey, short> waveValuesBefore = SnapshotBestValues();

            // Build independent wave searches before mutating the book so cancellation leaves the book clean.
            var waveTasks = new List<WaveSearchTask>();
            for (int w = 0; w < wave.Count; w++)
            {
                DoeCandidate cand = wave[w];
                if (cand.Kind == DoeCandidateKind.PromoteDeviation)
                {
                    ulong remainingAfter = cand.ParentUnbookedMask & ~cand.Move.Square!.Value.Bit;
                    // Exclude any moves whose child is already in the book (those will be linked on commit).
                    foreach (Square sq in Square.InMask(remainingAfter))
                    {
                        (Board cBoard, Player cOpp) = OpeningBook.Play(cand.ParentBoard, cand.ParentPlayer, new Move(sq));
                        if (_book.Contains(cBoard, cOpp))
                        {
                            remainingAfter &= ~sq.Bit;
                        }
                    }

                    if (remainingAfter != 0)
                    {
                        waveTasks.Add(new WaveSearchTask(
                            w, WaveTaskKind.ParentNextDeviation, cand.ParentBoard, cand.ParentPlayer, cand.ParentKey, cand.ParentSymmetry, remainingAfter));
                    }

                    if (!_book.Contains(cand.ChildKey) && !cand.ChildBoard.IsGameOver && cand.ChildPly <= options.DoeMaxPly)
                    {
                        waveTasks.Add(new WaveSearchTask(
                            w, WaveTaskKind.ExpandChild, cand.ChildBoard, cand.ChildPlayer, cand.ChildKey, OpeningBook.Canonical(cand.ChildBoard, cand.ChildPlayer).Symmetry, cand.ChildBoard.LegalMoves(cand.ChildPlayer)));
                    }
                }
                else
                {
                    if (!_book.Contains(cand.ChildKey) && !cand.ChildBoard.IsGameOver && cand.ChildPly <= options.DoeMaxPly)
                    {
                        waveTasks.Add(new WaveSearchTask(
                            w, WaveTaskKind.ExpandChild, cand.ChildBoard, cand.ChildPlayer, cand.ChildKey, OpeningBook.Canonical(cand.ChildBoard, cand.ChildPlayer).Symmetry, cand.ChildBoard.LegalMoves(cand.ChildPlayer)));
                    }
                }
            }

            var taskResults = new WaveSearchResult[waveTasks.Count];
            if (waveTasks.Count > 0)
            {
                RunSearchBatch(
                    waveTasks.Count,
                    workers,
                    hashBits,
                    options.Budget,
                    clock,
                    (engine, index) =>
                    {
                        WaveSearchTask t = waveTasks[index];
                        engine.ClearHash();
                        if (t.MovesMask == 0)
                        {
                            (int val, BookOrigin origin, BookEffort effort) =
                                BookSearch.PositionValue(engine, t.Board, t.Player, searchLimits, cancellationToken);
                            taskResults[index] = new WaveSearchResult(true, BookMinimax.Clamp(val), origin, effort, null);
                        }
                        else
                        {
                            (int val, BookOrigin origin, BookEffort effort, Square sq) =
                                BookSearch.Search(engine, t.Board, t.Player, t.MovesMask, searchLimits, cancellationToken);
                            taskResults[index] = new WaveSearchResult(true, BookMinimax.Clamp(val), origin, effort, sq);
                        }
                    },
                    cancellationToken);
            }

            // Commit wave promotions and child expansions in deterministic order.
            var newChildren = new List<(BookKey Key, Board Board, Player Player, OpeningBook.Symmetry Symmetry)>();
            var newChildKeys = new HashSet<BookKey>();

            foreach (DoeCandidate cand in wave)
            {
                if (cand.Kind != DoeCandidateKind.PromoteDeviation)
                {
                    continue;
                }

                BookDeviation dev = cand.Deviation!.Value;
                if (_book.TryGetReplies(cand.ChildKey, out List<BookEntry>? existingChild) && existingChild.Count > 0)
                {
                    short backed = BookMinimax.Clamp(-existingChild.Max(e => (int)e.Value));
                    _book.AddReply(cand.ParentKey, new BookEntry(new Move(dev.Move), backed, BookOrigin.BackedUp));
                }
                else
                {
                    _book.AddReply(cand.ParentKey, new BookEntry(new Move(dev.Move), dev.Value, dev.Origin, dev.Effort));
                }

                // Link any other known-book children at parent.
                LinkKnownChildrenAt(cand.ParentKey, cand.ParentBoard, cand.ParentPlayer, cand.ParentSymmetry);
                scope.Add(cand.ParentKey);
            }

            for (int i = 0; i < waveTasks.Count; i++)
            {
                WaveSearchResult res = taskResults[i];
                if (!res.Done)
                {
                    continue;
                }

                WaveSearchTask task = waveTasks[i];
                if (task.Kind == WaveTaskKind.ParentNextDeviation && res.Move is { } devSq)
                {
                    Square canonSq = OpeningBook.Transform(devSq, task.Symmetry);
                    if (_book.TryGetReplies(task.Key, out List<BookEntry>? replies)
                        && !replies.Exists(e => e.Move == new Move(canonSq)))
                    {
                        _book.SetDeviation(task.Key, new BookDeviation(canonSq, res.Value, res.Origin, res.Effort));
                    }
                }
                else if (task.Kind == WaveTaskKind.ExpandChild)
                {
                    if (!_book.Contains(task.Key))
                    {
                        _book.GetOrAddReplies(task.Board, task.Player, out OpeningBook.Symmetry childSym);
                        Move firstMove = res.Move is { } sq
                            ? OpeningBook.Transform(new Move(sq), childSym)
                            : Move.Pass;
                        _book.AddReply(task.Key, new BookEntry(firstMove, res.Value, res.Origin, res.Effort));
                        LinkKnownChildrenAt(task.Key, task.Board, task.Player, childSym);
                        if (newChildKeys.Add(task.Key))
                        {
                            newChildren.Add((task.Key, task.Board, task.Player, childSym));
                        }

                        scope.Add(task.Key);
                    }
                }
            }

            expansionsDone += wave.Count;

            // Sub-wave: give every newly created child position its deviation (if within budget and unbooked moves remain).
            var childDevTasks = new List<PendingDeviationSearch>();
            foreach ((BookKey childKey, Board childBoard, Player childPlayer, OpeningBook.Symmetry childSym) in newChildren)
            {
                if (!_book.TryGetReplies(childKey, out List<BookEntry>? childReplies))
                {
                    continue;
                }

                ulong inBook = 0;
                foreach (BookEntry e in childReplies)
                {
                    if (OpeningBook.Transform(e.Move, childSym).Square is { } sq)
                    {
                        inBook |= sq.Bit;
                    }
                }

                ulong others = childBoard.LegalMoves(childPlayer) & ~inBook;
                if (others != 0)
                {
                    childDevTasks.Add(new PendingDeviationSearch(childKey, childBoard, childPlayer, childSym, others));
                }
            }

            if (childDevTasks.Count > 0 && (options.Budget is null || clock.Elapsed < options.Budget.Value))
            {
                var childDevResults = new (bool Done, short Value, BookOrigin Origin, BookEffort Effort, Square Move)[childDevTasks.Count];
                RunSearchBatch(
                    childDevTasks.Count,
                    workers,
                    hashBits,
                    options.Budget,
                    clock,
                    (engine, index) =>
                    {
                        PendingDeviationSearch item = childDevTasks[index];
                        engine.ClearHash();
                        (int value, BookOrigin origin, BookEffort effort, Square square) =
                            BookSearch.Search(engine, item.Board, item.Player, item.Others, searchLimits, cancellationToken);
                        childDevResults[index] = (true, BookMinimax.Clamp(value), origin, effort, square);
                    },
                    cancellationToken);

                for (int i = 0; i < childDevTasks.Count; i++)
                {
                    if (!childDevResults[i].Done)
                    {
                        continue;
                    }

                    PendingDeviationSearch item = childDevTasks[i];
                    (_, short val, BookOrigin origin, BookEffort effort, Square sq) = childDevResults[i];
                    Square canonSq = OpeningBook.Transform(sq, item.Symmetry);
                    if (_book.TryGetReplies(item.Key, out List<BookEntry>? replies)
                        && !replies.Exists(e => e.Move == new Move(canonSq)))
                    {
                        _book.SetDeviation(item.Key, new BookDeviation(canonSq, val, origin, effort));
                    }
                }
            }

            // Bottom-up backup and beating-deviation promotion after wave + sub-wave.
            PromoteBeatingAndRefreshDeviations(scope, workers, hashBits, searchLimits, options.Budget, clock, cancellationToken);
            AddChangedValueKeys(waveValuesBefore, scope);
        }

        _touchedLines.Clear();
    }

    private void PromoteBeatingAndRefreshDeviations(
        HashSet<BookKey> scope,
        int workers,
        int hashBits,
        SearchLimits searchLimits,
        TimeSpan? budget,
        Stopwatch clock,
        CancellationToken cancellationToken)
    {
        const int MaxPromotionRounds = 16;

        for (int round = 0; round < MaxPromotionRounds; round++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var promotedKeys = new HashSet<BookKey>();
            int promoted = BookMinimax.RunAndPromoteBeatingDeviations(_book, promotedKeys);
            if (promoted == 0)
            {
                return;
            }

            scope.UnionWith(promotedKeys);

            if (budget is { } b && clock.Elapsed >= b)
            {
                return;
            }

            var replacementTasks = new List<PendingDeviationSearch>();
            foreach (BookLine line in BookTextFormat.Lines(_book))
            {
                (BookKey key, OpeningBook.Symmetry symmetry) = OpeningBook.Canonical(line.Board, line.Player);
                if (!promotedKeys.Contains(key))
                {
                    continue;
                }

                LinkKnownChildrenAt(key, line.Board, line.Player, symmetry);
                if (!_book.TryGetReplies(key, out List<BookEntry>? replies))
                {
                    continue;
                }

                ulong inBook = 0;
                foreach (BookEntry entry in replies)
                {
                    if (OpeningBook.Transform(entry.Move, symmetry).Square is { } sq)
                    {
                        inBook |= sq.Bit;
                    }
                }

                ulong remaining = line.Board.LegalMoves(line.Player) & ~inBook;
                if (remaining != 0)
                {
                    replacementTasks.Add(new PendingDeviationSearch(key, line.Board, line.Player, symmetry, remaining));
                }
            }

            if (replacementTasks.Count == 0)
            {
                return;
            }

            var results = new (bool Done, short Value, BookOrigin Origin, BookEffort Effort, Square Move)[replacementTasks.Count];
            RunSearchBatch(
                replacementTasks.Count,
                workers,
                hashBits,
                budget,
                clock,
                (engine, index) =>
                {
                    PendingDeviationSearch item = replacementTasks[index];
                    engine.ClearHash();
                    (int value, BookOrigin origin, BookEffort effort, Square square) =
                        BookSearch.Search(engine, item.Board, item.Player, item.Others, searchLimits, cancellationToken);
                    results[index] = (true, BookMinimax.Clamp(value), origin, effort, square);
                },
                cancellationToken);

            bool anyStored = false;
            for (int i = 0; i < replacementTasks.Count; i++)
            {
                if (!results[i].Done)
                {
                    continue;
                }

                PendingDeviationSearch item = replacementTasks[i];
                (_, short val, BookOrigin origin, BookEffort effort, Square sq) = results[i];
                Square canonSq = OpeningBook.Transform(sq, item.Symmetry);
                if (_book.TryGetReplies(item.Key, out List<BookEntry>? replies)
                    && !replies.Exists(e => e.Move == new Move(canonSq)))
                {
                    _book.SetDeviation(item.Key, new BookDeviation(canonSq, val, origin, effort));
                    anyStored = true;
                }
            }

            if (!anyStored)
            {
                return;
            }
        }

        BookMinimax.RunAndPromoteBeatingDeviations(_book);
    }

    private void RunSearchBatch(
        int count,
        int workers,
        int hashBits,
        TimeSpan? budget,
        Stopwatch clock,
        Action<SearchEngine, int> runItem,
        CancellationToken cancellationToken)
    {
        if (count == 0)
        {
            return;
        }

        if (workers == 1)
        {
            for (int i = 0; i < count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (budget is { } b && clock.Elapsed >= b)
                {
                    break;
                }

                runItem(_engine, i);
                PositionsEvaluated++;
                Report();
                if (PositionsEvaluated % CheckpointInterval == 0)
                {
                    _checkpoint?.Invoke(_book);
                }
            }

            return;
        }

        int next = -1;
        var gate = new Lock();

        void Work()
        {
            var engine = new SearchEngine(hashBits);
            int index;
            while ((index = Interlocked.Increment(ref next)) < count)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (budget is { } b && clock.Elapsed >= b)
                {
                    return;
                }

                runItem(engine, index);
                lock (gate)
                {
                    PositionsEvaluated++;
                    Report();
                }
            }
        }

        ParallelWork.Run(Math.Min(workers, count), Work, cancellationToken);
    }

    private (List<PendingLeafSearch> Leaves, List<PendingDeviationSearch> Deviations) CollectPhase1Searches(bool linkKnownChildren)
    {
        var leaves = new List<PendingLeafSearch>();
        var leafMap = new Dictionary<BookKey, PendingLeafSearch>();
        var deviations = new List<PendingDeviationSearch>();

        if (!_book.Contains(OpeningBook.RootBoard, OpeningBook.RootPlayer))
        {
            return (leaves, deviations);
        }

        foreach (BookLine line in BookTextFormat.Lines(_book))
        {
            (BookKey key, OpeningBook.Symmetry symmetry) = OpeningBook.Canonical(line.Board, line.Player);
            if (linkKnownChildren)
            {
                LinkKnownChildrenAt(key, line.Board, line.Player, symmetry);
            }

            _book.TryGetReplies(key, out List<BookEntry>? replies);
            ulong inBook = 0;

            foreach (BookEntry entry in replies!)
            {
                Move move = OpeningBook.Transform(entry.Move, symmetry);
                inBook |= move.Square?.Bit ?? 0;
                (Board child, Player opponent) = OpeningBook.Play(line.Board, line.Player, move);
                BookKey childKey = OpeningBook.Canonical(child, opponent).Key;

                if (_book.Contains(childKey))
                {
                    continue;
                }

                if (!entry.IsSearched || BookTrimmer.IsUnsupportedProof(entry, child.EmptyCount))
                {
                    if (!leafMap.TryGetValue(childKey, out PendingLeafSearch? leaf))
                    {
                        leaf = new PendingLeafSearch(child, opponent);
                        leafMap.Add(childKey, leaf);
                        leaves.Add(leaf);
                    }

                    leaf.Entries.Add(entry);
                    leaf.ParentKeys.Add(key);
                }
            }

            ulong others = line.Board.LegalMoves(line.Player) & ~inBook;
            if (!linkKnownChildren && others != 0)
            {
                foreach (Square sq in Square.InMask(others))
                {
                    (Board child, Player opponent) = OpeningBook.Play(line.Board, line.Player, new Move(sq));
                    if (_book.Contains(child, opponent))
                    {
                        others &= ~sq.Bit;
                    }
                }
            }

            if (others != 0 && !_book.HasCurrentDeviation(key, line.Board, line.Player, symmetry))
            {
                deviations.Add(new PendingDeviationSearch(key, line.Board, line.Player, symmetry, others));
            }
        }

        return (leaves, deviations);
    }

    private void LinkKnownChildrenAt(BookKey key, Board board, Player player, OpeningBook.Symmetry symmetry)
    {
        if (!_book.TryGetReplies(key, out List<BookEntry>? replies))
        {
            return;
        }

        ulong inBook = 0;
        foreach (BookEntry entry in replies)
        {
            if (OpeningBook.Transform(entry.Move, symmetry).Square is { } sq)
            {
                inBook |= sq.Bit;
            }
        }

        ulong unbooked = board.LegalMoves(player) & ~inBook;
        foreach (Square sq in Square.InMask(unbooked))
        {
            (Board child, Player opp) = OpeningBook.Play(board, player, new Move(sq));
            if (_book.TryGetReplies(child, opp, out List<BookEntry>? childReplies, out _) && childReplies.Count > 0)
            {
                short val = BookMinimax.Clamp(-childReplies.Max(e => (int)e.Value));
                Move canon = OpeningBook.Transform(new Move(sq), symmetry);
                _book.AddReply(key, new BookEntry(canon, val, BookOrigin.BackedUp));
            }
        }
    }

    private List<DoeCandidate> SelectDoeWave(HashSet<BookKey> scope, BookLearningOptions options, int remainingExpansions)
    {
        if (remainingExpansions <= 0)
        {
            return [];
        }

        (BookKey rootKey, _) = OpeningBook.Canonical(OpeningBook.RootBoard, OpeningBook.RootPlayer);
        var best = new Dictionary<BookKey, (long Priority, int Ply, string Line, Board Board, Player Player)>();
        var queue = new PriorityQueue<BookKey, (long Priority, int Ply, string Line)>(PriorityComparer.Instance);

        best[rootKey] = (options.Omega, 1, "d3", OpeningBook.RootBoard, OpeningBook.RootPlayer);
        queue.Enqueue(rootKey, (options.Omega, 1, "d3"));

        var candidates = new List<DoeCandidate>();

        while (queue.TryDequeue(out BookKey key, out (long Priority, int Ply, string Line) cur))
        {
            if (!best.TryGetValue(key, out var state)
                || cur.Priority > state.Priority
                || (cur.Priority == state.Priority && cur.Ply > state.Ply))
            {
                continue;
            }

            if (!_book.TryGetReplies(key, out List<BookEntry>? replies) || replies.Count == 0)
            {
                continue;
            }

            (_, OpeningBook.Symmetry symmetry) = OpeningBook.Canonical(state.Board, state.Player);
            short bestRaw = replies.Max(e => e.Value);
            ulong inBook = 0;
            foreach (BookEntry e in replies)
            {
                if (OpeningBook.Transform(e.Move, symmetry).Square is { } sq)
                {
                    inBook |= sq.Bit;
                }
            }

            ulong unbooked = state.Board.LegalMoves(state.Player) & ~inBook;

            if (_book.TryGetDeviation(key, out BookDeviation dev))
            {
                Move devMove = OpeningBook.Transform(new Move(dev.Move), symmetry);
                (Board devChild, Player devOpp) = OpeningBook.Play(state.Board, state.Player, devMove);
                BookKey devChildKey = OpeningBook.Canonical(devChild, devOpp).Key;
                string devLine = state.Line + BookTextFormat.MoveText(devMove);

                if (scope.Contains(key)
                    && state.Ply < options.DoeMaxPly
                    && !devChild.IsGameOver
                    && !_book.Contains(devChildKey)
                    && BookCalclib.IsWithinThreshold(bestRaw, dev.Value, options.DoeThreshold))
                {
                    long devPrio = cur.Priority + options.Omega + BookExpander.EdgeLoss(bestRaw, dev.Value);
                    candidates.Add(new DoeCandidate(
                        DoeCandidateKind.PromoteDeviation,
                        devPrio,
                        state.Ply + 1,
                        devLine,
                        key,
                        state.Board,
                        state.Player,
                        symmetry,
                        unbooked,
                        devMove,
                        dev,
                        devChild,
                        devOpp,
                        devChildKey));
                }
            }

            foreach (BookEntry entry in replies)
            {
                Move move = OpeningBook.Transform(entry.Move, symmetry);
                long nextPriority = cur.Priority + options.Omega + BookExpander.EdgeLoss(bestRaw, entry.Value);
                int nextPly = state.Ply + 1;
                string nextLine = state.Line + BookTextFormat.MoveText(move);
                (Board child, Player opponent) = OpeningBook.Play(state.Board, state.Player, move);
                BookKey childKey = OpeningBook.Canonical(child, opponent).Key;

                if (_book.Contains(childKey))
                {
                    if (!best.TryGetValue(childKey, out var existing)
                        || nextPriority < existing.Priority
                        || (nextPriority == existing.Priority && nextPly < existing.Ply)
                        || (nextPriority == existing.Priority && nextPly == existing.Ply && string.CompareOrdinal(nextLine, existing.Line) < 0))
                    {
                        best[childKey] = (nextPriority, nextPly, nextLine, child, opponent);
                        queue.Enqueue(childKey, (nextPriority, nextPly, nextLine));
                    }
                }
                else if (scope.Contains(key)
                    && state.Ply < options.DoeMaxPly
                    && !child.IsGameOver
                    && BookCalclib.IsWithinThreshold(bestRaw, entry.Value, options.DoeThreshold))
                {
                    candidates.Add(new DoeCandidate(
                        DoeCandidateKind.ExpandLeaf,
                        nextPriority,
                        nextPly,
                        nextLine,
                        key,
                        state.Board,
                        state.Player,
                        symmetry,
                        unbooked,
                        move,
                        null,
                        child,
                        opponent,
                        childKey));
                }
            }
        }

        candidates.Sort(static (a, b) =>
        {
            int cmp = a.Priority.CompareTo(b.Priority);
            if (cmp != 0) return cmp;
            cmp = a.ChildPly.CompareTo(b.ChildPly);
            return cmp != 0 ? cmp : string.CompareOrdinal(a.Line, b.Line);
        });

        var selected = new List<DoeCandidate>();
        var usedParents = new HashSet<BookKey>();
        var usedChildren = new HashSet<BookKey>();

        int cap = Math.Min(options.DoeWaveSize, remainingExpansions);
        foreach (DoeCandidate cand in candidates)
        {
            if (selected.Count >= cap)
            {
                break;
            }

            if (cand.Kind == DoeCandidateKind.PromoteDeviation && !usedParents.Add(cand.ParentKey))
            {
                continue;
            }

            if (!usedChildren.Add(cand.ChildKey))
            {
                continue;
            }

            selected.Add(cand);
        }

        return selected;
    }

    private Dictionary<BookKey, short> SnapshotBestValues()
    {
        var map = new Dictionary<BookKey, short>();
        foreach (BookLine line in BookTextFormat.Lines(_book))
        {
            BookKey key = OpeningBook.Canonical(line.Board, line.Player).Key;
            if (_book.TryGetReplies(key, out List<BookEntry>? replies) && replies.Count > 0)
            {
                map[key] = replies.Max(e => e.Value);
            }
        }

        return map;
    }

    private void AddChangedValueKeys(Dictionary<BookKey, short> before, HashSet<BookKey> target)
    {
        foreach (BookLine line in BookTextFormat.Lines(_book))
        {
            BookKey key = OpeningBook.Canonical(line.Board, line.Player).Key;
            if (!_book.TryGetReplies(key, out List<BookEntry>? replies) || replies.Count == 0)
            {
                continue;
            }

            short after = replies.Max(e => e.Value);
            if (!before.TryGetValue(key, out short prev) || prev != after)
            {
                target.Add(key);
            }
        }
    }

    private void Report() =>
        _progress?.Report(new BookLearningProgress(_stage, PositionsEvaluated, GamesPlayed, _book.NodeCount));

    private static short ValueFor(Player player, GameResult result) => result switch
    {
        GameResult.Draw => 0,
        GameResult.BlackWins => player == Player.Black ? WinValue : (short)-WinValue,
        _ => player == Player.White ? WinValue : (short)-WinValue,
    };

    private static GameResult ResultFor(Player mover, int score) =>
        score == 0 ? GameResult.Draw
        : (score > 0) == (mover == Player.Black) ? GameResult.BlackWins
        : GameResult.WhiteWins;

    private static Board Apply(Board board, Player player, Move move)
    {
        if (!OpeningBook.IsLegal(board, player, move))
        {
            throw move.Square is { } square
                ? new ArgumentException($"{square} is not a legal move for {player}.", nameof(move))
                : new ArgumentException($"{player} cannot pass in this position.", nameof(move));
        }

        return move.Square is { } sq ? board.Play(player, sq) : board;
    }

    private sealed record PendingLeafSearch(Board Board, Player Player)
    {
        public List<BookEntry> Entries { get; } = [];
        public HashSet<BookKey> ParentKeys { get; } = [];
    }

    private sealed record PendingDeviationSearch(
        BookKey Key,
        Board Board,
        Player Player,
        OpeningBook.Symmetry Symmetry,
        ulong Others);

    private enum DoeCandidateKind
    {
        PromoteDeviation,
        ExpandLeaf,
    }

    private sealed record DoeCandidate(
        DoeCandidateKind Kind,
        long Priority,
        int ChildPly,
        string Line,
        BookKey ParentKey,
        Board ParentBoard,
        Player ParentPlayer,
        OpeningBook.Symmetry ParentSymmetry,
        ulong ParentUnbookedMask,
        Move Move,
        BookDeviation? Deviation,
        Board ChildBoard,
        Player ChildPlayer,
        BookKey ChildKey);

    private enum WaveTaskKind
    {
        ParentNextDeviation,
        ExpandChild,
    }

    private sealed record WaveSearchTask(
        int CandidateIndex,
        WaveTaskKind Kind,
        Board Board,
        Player Player,
        BookKey Key,
        OpeningBook.Symmetry Symmetry,
        ulong MovesMask);

    private readonly record struct WaveSearchResult(bool Done, short Value, BookOrigin Origin, BookEffort Effort, Square? Move);

    private sealed class PriorityComparer : IComparer<(long Priority, int Ply, string Line)>
    {
        public static readonly PriorityComparer Instance = new();

        public int Compare((long Priority, int Ply, string Line) x, (long Priority, int Ply, string Line) y)
        {
            int cmp = x.Priority.CompareTo(y.Priority);
            if (cmp != 0)
            {
                return cmp;
            }

            cmp = x.Ply.CompareTo(y.Ply);
            return cmp != 0 ? cmp : string.CompareOrdinal(x.Line, y.Line);
        }
    }
}
