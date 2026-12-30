using System.Numerics;
using Stello.Engine.Search;

namespace Stello.Engine;

/// <summary>What one side did in a game: the moves it searched, their nodes and time, and how deep it got.</summary>
/// <param name="Searched">Moves that needed a search (not book moves, passes or single legal moves).</param>
/// <param name="Time">The wall time of the searched moves, as the match measured it.</param>
/// <param name="MidgameMoves">Searched moves that ended in the midgame search (a heuristic score).</param>
/// <param name="MidgameDepth">The depths of those moves added up.</param>
/// <param name="FirstSolve">The most empty squares at which this side solved the game (win/loss/draw or exact), or 0.</param>
/// <param name="Longest">The longest wall time of a move.</param>
internal readonly record struct SideStats(int Searched, long Nodes, TimeSpan Time, int MidgameMoves, long MidgameDepth, int FirstSolve, TimeSpan Longest = default)
{
    public SideStats Add(SearchResult result, int empties, TimeSpan used)
    {
        if (result.Nodes == 0 && result.Kind is ScoreKind.None or ScoreKind.Book)
        {
            return this;
        }

        bool midgame = result.Kind == ScoreKind.Heuristic;
        bool solved = result.Kind is ScoreKind.WinLossDraw or ScoreKind.Exact;
        return new SideStats(
            Searched + 1,
            Nodes + result.Nodes,
            Time + used,
            MidgameMoves + (midgame ? 1 : 0),
            MidgameDepth + (midgame ? result.Depth : 0),
            solved ? Math.Max(FirstSolve, empties) : FirstSolve,
            used > Longest ? used : Longest);
    }
}

/// <summary>One move of a match game, for looking at how a side spends its time (match <c>--trace</c>).</summary>
/// <param name="Start">The start position's index.</param>
/// <param name="Second">The second game of the pair, where B plays the side to move first.</param>
/// <param name="Left">What was left of the side's clock before the move; zero without a clock for the game.</param>
internal readonly record struct MatchMoveTrace(
    int Start, bool Second, bool IsB, int Empties, TimeSpan Left, TimeSpan Used, int Depth, ScoreKind Kind, long Nodes)
{
    public const string Header = "start,game,side,empties,left_ms,used_ms,depth,kind,nodes";

    public string Line() => string.Create(
        System.Globalization.CultureInfo.InvariantCulture,
        $"{Start + 1},{(Second ? 2 : 1)},{(IsB ? 'B' : 'A')},{Empties},{Left.TotalMilliseconds:0},{Used.TotalMilliseconds:0.0},{Depth},{Kind},{Nodes}");
}

/// <summary>Which side first exceeded its game-clock allowance during a game, if any.</summary>
internal enum ClockOverrunSide
{
    None = 0,
    A = 1,
    B = 2,
}

/// <param name="ColourB">The colour side B played.</param>
/// <param name="DiscsB">Side B's discs minus side A's discs at the end.</param>
internal sealed record MatchGame(Player ColourB, IReadOnlyList<Move> Moves, int DiscsB)
{
    public double PointsB => DiscsB > 0 ? 1 : DiscsB == 0 ? 0.5 : 0;

    public double FlagAdjustedPointsB => FirstOverrun switch
    {
        ClockOverrunSide.A => 1,
        ClockOverrunSide.B => 0,
        _ => PointsB,
    };

    public SideStats StatsA { get; init; }

    public SideStats StatsB { get; init; }

    public TimeSpan ElapsedA { get; init; }

    public TimeSpan ElapsedB { get; init; }

    public int BookMovesA { get; init; }

    public int BookMovesB { get; init; }

    public ClockOverrunSide FirstOverrun { get; init; }
}

/// <param name="Start">The start position, as a line from d3.</param>
/// <param name="AFirst">Side A plays the side to move in the start position.</param>
/// <param name="BFirst">Side B plays the side to move.</param>
internal sealed record MatchPair(string Start, MatchGame AFirst, MatchGame BFirst)
{
    public double PointsB => AFirst.PointsB + BFirst.PointsB;

    public double FlagAdjustedPointsB => AFirst.FlagAdjustedPointsB + BFirst.FlagAdjustedPointsB;
}

/// <param name="Score">Side B's share of the points, 0 to 1.</param>
/// <param name="Low">The low end of the 95 % interval of <paramref name="Score"/>, over the pairs.</param>
internal sealed record MatchSummary(int Pairs, double PointsB, double Score, double Low, double High, double AverageDiscsB)
{
    public static MatchSummary Of(IReadOnlyList<MatchPair> pairs)
    {
        if (pairs.Count == 0)
        {
            return new MatchSummary(0, 0, 0.5, 0.5, 0.5, 0);
        }

        double[] scores = pairs.Select(pair => pair.PointsB / 2).ToArray();
        double mean = scores.Average();
        double variance = pairs.Count > 1 ? scores.Sum(s => (s - mean) * (s - mean)) / (pairs.Count - 1) : 0;
        double margin = 1.96 * Math.Sqrt(variance / pairs.Count);
        double discs = pairs.Average(pair => (pair.AFirst.DiscsB + pair.BFirst.DiscsB) / 2.0);
        return new MatchSummary(
            pairs.Count,
            pairs.Sum(pair => pair.PointsB),
            mean,
            Math.Clamp(mean - margin, 0.0, 1.0),
            Math.Clamp(mean + margin, 0.0, 1.0),
            discs);
    }
}

/// <summary>An engine that plays one side of a match. Each match worker has its own player for each side.</summary>
internal interface IMatchPlayer
{
    /// <summary>Called before every game: clears the hash tables and the book state.</summary>
    void NewGame();

    /// <summary>The move for <paramref name="player"/>, who has a legal move.</summary>
    /// <param name="limits">The side's limits; with time per game, <see cref="SearchLimits.Time"/> is the time left.</param>
    SearchResult ChooseMove(Board board, Player player, SearchLimits limits, CancellationToken cancellationToken);
}

/// <summary>What a side of a match does while the other side thinks.</summary>
internal enum MatchPonder
{
    /// <summary>Nothing.</summary>
    Off,

    /// <summary>It ponders, as Stello does on GGS (<see cref="Ponderer"/>).</summary>
    On,

    /// <summary>
    /// It ponders with a second engine whose results are never used. Against a side that ponders this makes the processor
    /// equally busy for both, so the match measures what pondering finds, not that it slows the other side down.
    /// </summary>
    Busy,
}

/// <summary>A match player that can search while the other side thinks.</summary>
internal interface IPonderingMatchPlayer : IMatchPlayer
{
    /// <summary>The other side starts thinking about its move in <paramref name="board"/>.</summary>
    /// <param name="limits">The limits of this player.</param>
    void StartPonder(Board board, Player opponent, SearchLimits limits);

    /// <summary>The other side has moved. Returns when the search has stopped.</summary>
    void StopPonder();
}

/// <summary>Stello's engine with its opening book as a match player.</summary>
internal sealed class StelloMatchPlayer(int hashBits, OpeningBook? book, SearchOptions? options = null, MatchPonder ponder = MatchPonder.Off) : IPonderingMatchPlayer
{
    private readonly SearchEngine? _ponderEngine = ponder == MatchPonder.Busy ? new(hashBits, options ?? SearchOptions.Default) : null;
    private CancellationTokenSource? _stopPonder;
    private Task _ponder = Task.CompletedTask;

    private readonly SearchEngine _engine = new(hashBits, options ?? SearchOptions.Default);
    private ComputerPlayer? _player;

    public void NewGame()
    {
        _engine.ClearHash();
        _ponderEngine?.ClearHash();
        _player = new ComputerPlayer(_engine, book, new Random(0));
    }

    public void StartPonder(Board board, Player opponent, SearchLimits limits)
    {
        if (ponder == MatchPonder.Off)
        {
            return;
        }

        StopPonder();
        var stop = _stopPonder = new CancellationTokenSource();
        // At most a tenth of the time per move goes to the guess, or it would take all of a fast game's pondering.
        TimeSpan? guess = limits.Mode == TimeControlMode.TimePerMove && limits.Time < TimeSpan.FromSeconds(1) ? limits.Time / 10 : null;
        SearchEngine engine = _ponderEngine ?? _engine;
        // Its own thread: the match workers block the pool's.
        _ponder = Task.Factory.StartNew(
            () => Ponderer.Run(engine, board, opponent, limits.Threads, null, stop.Token, guess), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    public void StopPonder()
    {
        if (_stopPonder is { } stop)
        {
            _stopPonder = null;
            stop.Cancel();
            _ponder.GetAwaiter().GetResult();
            stop.Dispose();
        }
    }

    public SearchResult ChooseMove(Board board, Player player, SearchLimits limits, CancellationToken cancellationToken) =>
        (_player ?? throw new InvalidOperationException("Call NewGame before the first move."))
            .ChooseMove(board, player, limits, cancellationToken: cancellationToken);
}

/// <summary>One side of a match: its search limits, hash table size and opening book.</summary>
/// <param name="Limits">
/// The limits for every move. With <see cref="TimeControlMode.TimePerGame"/>, <see cref="SearchLimits.Time"/> is the time
/// for the whole game and the side's clock runs down during the game.
/// </param>
/// <param name="Book">The book to play from, or null to search every move.</param>
/// <param name="CreatePlayer">Makes the engine of the side; null for Stello's engine with <paramref name="Book"/>.</param>
/// <param name="Description">What the side is, for the report; null for Stello's limits and hash size.</param>
/// <param name="Options">The search options, if the side has any other than the defaults (for the benchmarks).</param>
/// <param name="Ponder">What the side does while the other side thinks (Stello's engine only).</param>
internal sealed record MatchSide(
    string Name,
    SearchLimits Limits,
    int HashBits = SearchLimits.DefaultHashBits,
    OpeningBook? Book = null,
    Func<IMatchPlayer>? CreatePlayer = null,
    string? Description = null,
    Search.SearchOptions? Options = null,
    MatchPonder Ponder = MatchPonder.Off)
{
    public IMatchPlayer NewPlayer() => CreatePlayer?.Invoke() ?? new StelloMatchPlayer(HashBits, Book, Options, Ponder);
}

/// <summary>
/// Plays two sides against each other. From each start position a pair of games is played with the colours swapped.
/// Every game starts with fresh hash tables and book state, so a game does not depend on the games before it.
/// </summary>
internal sealed class EngineMatch(MatchSide a, MatchSide b, int workers)
{
    public MatchSide A { get; } = a;

    public MatchSide B { get; } = b;

    /// <param name="played">Called after each pair, one at a time.</param>
    /// <param name="aFirstGames">Previously completed games where A played the side to move, one entry per start.</param>
    /// <param name="bFirstGames">Previously completed games where B played the side to move, one entry per start.</param>
    /// <param name="gamePlayed">Called after each newly completed game with its start index and whether it is the second game in the pair.</param>
    /// <param name="traced">Called with the moves of each newly completed game, from the thread that played it.</param>
    /// <returns>The pairs in the order of <paramref name="starts"/>.</returns>
    /// <exception cref="FormatException">A start position is not a legal line from d3.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public IReadOnlyList<MatchPair> Play(
        IReadOnlyList<string> starts,
        Action<MatchPair>? played,
        CancellationToken cancellationToken,
        IReadOnlyList<MatchGame?>? aFirstGames = null,
        IReadOnlyList<MatchGame?>? bFirstGames = null,
        Action<int, bool, MatchGame>? gamePlayed = null,
        Action<IReadOnlyList<MatchMoveTrace>>? traced = null)
    {
        if (aFirstGames is not null && aFirstGames.Count != starts.Count || bFirstGames is not null && bFirstGames.Count != starts.Count)
        {
            throw new ArgumentException("The saved match games must have one entry per start position.");
        }

        foreach (string start in starts)
        {
            BookTextFormat.Replay(start);
        }

        var pairs = new MatchPair[starts.Count];
        int next = -1;
        var gate = new object();

        void Work()
        {
            IMatchPlayer? playerA = null;
            IMatchPlayer? playerB = null;
            bool warmedUp = false;
            try
            {
                int index;
                while ((index = Interlocked.Increment(ref next)) < starts.Count)
                {
                    (Board board, Player toMove) = BookTextFormat.Replay(starts[index]);
                    bool newGame = false;
                    MatchGame first;
                    if (aFirstGames?[index] is { } savedFirst)
                    {
                        first = savedFirst;
                    }
                    else
                    {
                        playerA ??= A.NewPlayer();
                        playerB ??= B.NewPlayer();
                        WarmUpPlayers(board, toMove);
                        first = PlayTraced(false, toMove.Opponent());
                        gamePlayed?.Invoke(index, false, first);
                        newGame = true;
                    }

                    MatchGame second;
                    if (bFirstGames?[index] is { } savedSecond)
                    {
                        second = savedSecond;
                    }
                    else
                    {
                        playerA ??= A.NewPlayer();
                        playerB ??= B.NewPlayer();
                        WarmUpPlayers(board, toMove);
                        second = PlayTraced(true, toMove);
                        gamePlayed?.Invoke(index, true, second);
                        newGame = true;
                    }

                    MatchGame PlayTraced(bool isSecond, Player colourB)
                    {
                        List<MatchMoveTrace>? moves = traced is null ? null : [];
                        MatchGame game = PlayGame(board, toMove, colourB, playerA!, playerB!, cancellationToken,
                            moves is null ? null : move => moves.Add(move with { Start = index, Second = isSecond }));
                        if (moves is not null)
                        {
                            traced!(moves);
                        }

                        return game;
                    }

                    var pair = new MatchPair(starts[index], first, second);
                    lock (gate)
                    {
                        pairs[index] = pair;
                        if (newGame)
                        {
                            played?.Invoke(pair);
                        }
                    }
                }

                void WarmUpPlayers(Board board, Player toMove)
                {
                    if (warmedUp || board.IsGameOver)
                    {
                        return;
                    }

                    if (BitOperations.PopCount(board.LegalMoves(toMove)) < 2)
                    {
                        (board, toMove) = (Board.Initial, Player.Black);
                    }

                    // Side A normally gets the first measured search; warm both cold search paths beforehand.
                    playerA!.NewGame();
                    playerA.ChooseMove(board, toMove, WarmUpLimits(A.Limits), cancellationToken);
                    playerB!.NewGame();
                    playerB.ChooseMove(board, toMove, WarmUpLimits(B.Limits), cancellationToken);
                    warmedUp = true;
                }
            }
            finally
            {
                (playerA as IDisposable)?.Dispose();
                (playerB as IDisposable)?.Dispose();
            }
        }

        ParallelWork.Run(Math.Min(workers, starts.Count), Work, cancellationToken);
        return pairs;
    }

    internal static SearchLimits WarmUpLimits(SearchLimits limits) =>
        limits.Mode switch
        {
            TimeControlMode.TimePerMove => SearchLimits.TimePerMove(
                TimeSpan.FromMilliseconds(100), useOpeningBook: false, hashBits: limits.HashBits) with { Threads = limits.Threads },
            TimeControlMode.TimePerGame => SearchLimits.TimePerGame(
                TimeSpan.FromMilliseconds(100), useOpeningBook: false, hashBits: limits.HashBits) with { Threads = limits.Threads },
            _ => SearchLimits.FixedDepth(1, useOpeningBook: false, hashBits: limits.HashBits) with { Threads = limits.Threads },
        };

    private MatchGame PlayGame(
        Board board, Player toMove, Player colourB, IMatchPlayer playerA, IMatchPlayer playerB, CancellationToken cancellationToken,
        Action<MatchMoveTrace>? moved)
    {
        playerA.NewGame();
        playerB.NewGame();
        var moves = new List<Move>();
        SideStats statsA = default;
        SideStats statsB = default;
        TimeSpan usedA = TimeSpan.Zero;
        TimeSpan usedB = TimeSpan.Zero;
        int bookMovesA = 0;
        int bookMovesB = 0;
        ClockOverrunSide firstOverrun = ClockOverrunSide.None;

        while (!board.IsGameOver)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!board.HasLegalMove(toMove))
            {
                moves.Add(Move.Pass);
                toMove = toMove.Opponent();
                continue;
            }

            bool isB = toMove == colourB;
            MatchSide side = isB ? B : A;
            SearchLimits limits = side.Limits.Mode == TimeControlMode.TimePerGame
                ? SearchLimits.TimePerGame(side.Limits.Time - (isB ? usedB : usedA), side.Limits.UseOpeningBook, side.HashBits) with
                {
                    Threads = side.Limits.Threads,
                }
                : side.Limits;

            int empties = board.EmptyCount;
            var waiting = (isB ? playerA : playerB) as IPonderingMatchPlayer;
            waiting?.StartPonder(board, toMove, isB ? A.Limits : B.Limits);
            SearchResult result;
            TimeSpan used;
            try
            {
                long started = System.Diagnostics.Stopwatch.GetTimestamp();
                result = (isB ? playerB : playerA).ChooseMove(board, toMove, limits, cancellationToken);
                used = System.Diagnostics.Stopwatch.GetElapsedTime(started);
            }
            finally
            {
                waiting?.StopPonder();
            }

            moved?.Invoke(new MatchMoveTrace(
                0, false, isB, empties, limits.Mode == TimeControlMode.TimePerGame ? limits.Time : TimeSpan.Zero, used, result.Depth, result.Kind, result.Nodes));

            if (isB)
            {
                usedB += used;
                statsB = statsB.Add(result, empties, used);
                if (result.Kind == ScoreKind.Book)
                {
                    bookMovesB++;
                }

                if (firstOverrun == ClockOverrunSide.None && side.Limits.Mode == TimeControlMode.TimePerGame && usedB > side.Limits.Time)
                {
                    firstOverrun = ClockOverrunSide.B;
                }
            }
            else
            {
                usedA += used;
                statsA = statsA.Add(result, empties, used);
                if (result.Kind == ScoreKind.Book)
                {
                    bookMovesA++;
                }

                if (firstOverrun == ClockOverrunSide.None && side.Limits.Mode == TimeControlMode.TimePerGame && usedA > side.Limits.Time)
                {
                    firstOverrun = ClockOverrunSide.A;
                }
            }

            board = board.Play(toMove, result.Move.Square!.Value);
            moves.Add(result.Move);
            toMove = toMove.Opponent();
        }

        return new MatchGame(colourB, moves, board.Count(colourB) - board.Count(colourB.Opponent()))
        {
            StatsA = statsA,
            StatsB = statsB,
            ElapsedA = usedA,
            ElapsedB = usedB,
            BookMovesA = bookMovesA,
            BookMovesB = bookMovesB,
            FirstOverrun = firstOverrun,
        };
    }
}

/// <summary>
/// Plays two books against each other with the same engine and search limits, so only the books differ (book tool
/// <c>match</c>). From each start position a pair of games is played with the colours swapped.
/// </summary>
internal sealed class BookMatch(OpeningBook bookA, OpeningBook bookB, SearchLimits limits, int workers, int hashBits = 19)
{
    /// <summary>The start positions in a file: the first word of every line that is not empty or a comment.</summary>
    public static List<string> ReadStarts(TextReader reader)
    {
        var starts = new List<string>();
        while (reader.ReadLine() is { } line)
        {
            if (!string.IsNullOrWhiteSpace(line) && !line.TrimStart().StartsWith('#'))
            {
                starts.Add(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0]);
            }
        }

        return starts;
    }

    /// <summary>The lines that key the book's positions at <paramref name="ply"/> (d3 is ply 1).</summary>
    public static List<string> StartsAtPly(OpeningBook book, int ply) =>
        BookTextFormat.Lines(book).Where(line => line.Moves.Length == 2 * ply).Select(line => line.Moves).ToList();

    /// <inheritdoc cref="EngineMatch.Play"/>
    public IReadOnlyList<MatchPair> Play(IReadOnlyList<string> starts, Action<MatchPair>? played, CancellationToken cancellationToken) =>
        new EngineMatch(new MatchSide("A", limits, hashBits, bookA), new MatchSide("B", limits, hashBits, bookB), workers)
            .Play(starts, played, cancellationToken);
}
