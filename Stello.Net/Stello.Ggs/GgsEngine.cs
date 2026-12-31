using Stello.Engine;

namespace Stello.Ggs;

/// <summary>What the bot asks the engine for one move.</summary>
/// <param name="TimeLeft">The time the engine may share over the rest of the game (already reduced by safety margins).</param>
/// <param name="UseBook">Whether the opening book may be used (games from the standard start position).</param>
public sealed record GgsThinkRequest(Board Board, Player ToMove, TimeSpan TimeLeft, int Threads, bool UseBook);

/// <summary>What the bot asks the engine to search while the opponent thinks.</summary>
/// <param name="Opponent">The side to move in <paramref name="Board"/>.</param>
public sealed record GgsPonderRequest(Board Board, Player Opponent, int Threads);

/// <summary>
/// The engine's move with its evaluation in discs, from the mover's view. With <see cref="ScoreKind.WinLossDraw"/> it is an
/// estimate, and its sign says whether the win or the loss is proven.
/// </summary>
public sealed record GgsThinkResult(Move Move, double EvalDiscs, ScoreKind Kind, int Depth, long Nodes, TimeSpan Elapsed);

/// <summary>Plays the moves of one game at a time; the bot uses one per game of a synchro match. Faked in tests.</summary>
public interface IGgsEngine : IDisposable
{
    /// <summary>A new game starts (the book may be consulted again).</summary>
    void NewGame();

    /// <param name="cancellationToken">Abandons the search (throws <see cref="OperationCanceledException"/>).</param>
    /// <param name="moveNowToken">Ends the search with the best move found so far.</param>
    GgsThinkResult Think(GgsThinkRequest request, IProgress<GgsSearchStatus>? progress, CancellationToken cancellationToken, CancellationToken moveNowToken);

    /// <summary>
    /// Searches in the opponent's time, so that the next <see cref="Think"/> starts with much of its work done. It returns when
    /// it is cancelled (without throwing) or has nothing left to search; null if it didn't get to know anything.
    /// </summary>
    GgsPonderStatus? Ponder(GgsPonderRequest request, IProgress<GgsPonderStatus>? progress, CancellationToken cancellationToken);
}

/// <summary>
/// The Stello engine: the opening book first (as <see cref="ComputerPlayer"/>: until three lookups in a row miss), then
/// the C++ search with the time left for the game. The book comes from a <see cref="GgsBookHolder"/>, which book
/// learning may replace between games.
/// </summary>
public sealed class StelloGgsEngine(int hashBits, GgsBookHolder books) : IGgsEngine
{
    /// <summary>The midgame search ends this many plies before the end of the game (C++: ENDGAME_DISTANCE + 1).</summary>
    private const int LastMidgameDistance = 8;

    private readonly SearchEngine _engine = new(hashBits);
    private readonly BookTracker _tracker = new();
    private readonly Random _random = new();

    // The engine runs one search at a time: a move waits the moment it takes a cancelled ponder to stop.
    private readonly Lock _searching = new();

    public void NewGame() => _tracker.Reset();

    public GgsThinkResult Think(GgsThinkRequest request, IProgress<GgsSearchStatus>? progress, CancellationToken cancellationToken, CancellationToken moveNowToken)
    {
        if (request.UseBook && _tracker.ShouldConsult && request.Board.HasLegalMove(request.ToMove))
        {
            bool found;
            BookMove move = default;
            lock (books.Lock)
            {
                found = books.Book?.TryGetMove(request.Board, request.ToMove, _random, out move) == true;
            }

            found = found && request.Board.IsLegal(request.ToMove, move.Square);
            _tracker.Record(found);
            if (found)
            {
                return new GgsThinkResult(new Move(move.Square), GgsScore.ToDiscs(move.Value, ScoreKind.Book), ScoreKind.Book, 0, 0, TimeSpan.Zero);
            }
        }

        lock (_searching)
        {
            return Search(request, progress, cancellationToken, moveNowToken);
        }
    }

    public GgsPonderStatus? Ponder(GgsPonderRequest request, IProgress<GgsPonderStatus>? progress, CancellationToken cancellationToken)
    {
        lock (_searching)
        {
            int threads = Math.Clamp(request.Threads, 1, SearchLimits.MaxThreads);
            SyncProgress<PonderInfo>? engineProgress = progress is null ? null : new(info => progress.Report(Status(info)));
            return Ponderer.Run(_engine, request.Board, request.Opponent, threads, engineProgress, cancellationToken) is { } last ? Status(last) : null;
        }

        static GgsPonderStatus Status(PonderInfo info) => new(
            info.Expected is { } square ? new Move(square) : null, GgsScore.ToDiscs(info.Steady.Score, info.Steady.Kind), info.Steady.Kind, info.Depth, info.Nodes, info.Elapsed, info.Empties);
    }

    private GgsThinkResult Search(GgsThinkRequest request, IProgress<GgsSearchStatus>? progress, CancellationToken cancellationToken, CancellationToken moveNowToken)
    {
        SearchLimits limits = SearchLimits.TimePerGame(request.TimeLeft, useOpeningBook: false, _engine.HashBits) with
        {
            Threads = Math.Clamp(request.Threads, 1, SearchLimits.MaxThreads),
        };

        int empties = request.Board.EmptyCount;
        bool toEnd = false;
        var steady = new SteadyScore();
        // Both callbacks come from the searching thread, in order.
        _engine.IterationDone = progress is null ? null : (depth, _) => toEnd = depth >= empties - LastMidgameDistance;
        // The result needs the estimate from the reports, also when nobody else reads them.
        var engineProgress = new SyncProgress<SearchInfo>(info =>
        {
            (int score, ScoreKind kind) = steady.Update(info.Score, info.Kind);
            progress?.Report(new GgsSearchStatus(
                true, info.BestMove is { } best ? new Move(best) : null, GgsScore.ToDiscs(score, kind), kind,
                info.Depth, info.Nodes, info.Elapsed, empties, toEnd));
        });
        SearchResult result = _engine.Search(request.Board, request.ToMove, limits, engineProgress, cancellationToken, moveNowToken);
        (int last, ScoreKind lastKind) = steady.Finish(result.Score, result.Kind);
        return new GgsThinkResult(result.Move, GgsScore.ToDiscs(last, lastKind), lastKind, result.Depth, result.Nodes, result.Elapsed);
    }

    public void Dispose()
    {
    }
}

/// <summary>Converts scores, from the engine or a <see cref="SteadyScore"/>, to discs for GGS's move evals.</summary>
public static class GgsScore
{
    // SearchEngine.WinScore: a finished game in the midgame search scores this plus the disc difference.
    private const int WinScore = 32600;

    public static double ToDiscs(int score, ScoreKind kind) => kind switch
    {
        ScoreKind.None => 0,
        ScoreKind.Exact => score,
        _ when score > WinScore => score - WinScore,
        _ when score < -WinScore => score + WinScore,
        // Heuristic and book values are in 1/100 disc, and so is the estimate of a proven win or loss.
        _ => Math.Round(score / 100.0, 2),
    };
}
