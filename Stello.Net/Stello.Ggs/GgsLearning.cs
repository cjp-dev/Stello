using System.Threading.Channels;
using Stello.Engine;

namespace Stello.Ggs;

/// <summary>The opening book the engines play from; learning replaces it as a whole when a game has been learned.</summary>
public sealed class GgsBookHolder(OpeningBook? book)
{
    public Lock Lock { get; } = new();

    /// <summary>Read and replaced under <see cref="Lock"/>.</summary>
    public OpeningBook? Book { get; set; } = book;

    /// <summary>Stello's own learned copy, or the shipped book until there is one. <paramref name="note"/> says which.</summary>
    public static GgsBookHolder Load(string learnedPath, string? shippedPath, out string note)
    {
        string? problem = null;
        foreach (string? path in new[] { learnedPath, shippedPath })
        {
            if (path is null || !File.Exists(path))
            {
                continue;
            }

            try
            {
                OpeningBook book = OpeningBook.Load(path);
                note = $"{problem}Opening book: {path} ({book.NodeCount:N0} moves).";
                return new GgsBookHolder(book);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                problem = $"The opening book {path} could not be read: {ex.Message} ";
            }
        }

        note = $"{problem}No opening book was found; Stello searches every move.";
        return new GgsBookHolder(null);
    }
}

/// <summary>How far the learning of a game has come.</summary>
/// <param name="Searched">Positions searched so far.</param>
/// <param name="ToSearch">Positions to search for this game.</param>
/// <param name="Queued">Games waiting after this one.</param>
public sealed record GgsLearningProgress(string GameId, int Searched, int ToSearch, int Queued);

/// <summary>
/// Learns from finished standard games between matches using the unified deviation-aware book learner: on a copy of the
/// book it adds the game (BookLearner.AddGame), searches unsearched leaves and missing/stale deviations, backs values up,
/// and runs a budgeted Lincke DOE step on the learned line and changed positions, then saves the copy and plays from it.
/// The searches run as the master book's were made (book tool <c>recalc</c>): several positions at once, each on its own
/// engine with one thread. The bot takes no new games while games are learned; should a match start anyway, it pauses
/// learning, and the game is learned again afterwards.
/// </summary>
public sealed class GgsLearning : IAsyncDisposable
{
    private readonly GgsBookHolder _holder;
    private readonly Func<SearchLimits> _limits;
    private readonly Func<int> _workers;
    private readonly Func<TimeSpan> _budget;
    private readonly int _hashBits;
    private readonly Channel<GgsGameRecord> _queue = Channel.CreateUnbounded<GgsGameRecord>();
    private readonly LinkedList<GgsGameRecord> _retry = [];
    private readonly Lock _lock = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _worker;
    private TaskCompletionSource _resumed = NewResumed(completed: true);
    private CancellationTokenSource? _current;
    private int _pendingGames;

    /// <param name="bookPath">Where the learned book is saved (Stello's own copy, never the shipped book).</param>
    /// <param name="limits">The search for each new position (the master book: 60 s, one thread).</param>
    /// <param name="workers">How many positions are searched at once.</param>
    /// <param name="hashBits">Hash table size of each learning engine.</param>
    /// <param name="budget">Time budget per learned game (default 3 min).</param>
    public GgsLearning(
        GgsBookHolder holder,
        string bookPath,
        Func<SearchLimits> limits,
        Func<int> workers,
        int hashBits,
        Func<TimeSpan>? budget = null)
    {
        _holder = holder;
        BookPath = bookPath;
        _limits = limits;
        _workers = workers;
        _hashBits = hashBits;
        _budget = budget ?? (() => TimeSpan.FromMinutes(3));
        _worker = Task.Run(RunAsync);
    }

    /// <summary>Progress and results, for the console.</summary>
    public event Action<string>? Status;

    /// <summary>A position has been searched (raised on a learning thread).</summary>
    public event Action<GgsLearningProgress>? Progress;

    /// <summary>Every queued game has been learned (or could not be) and the book in use is up to date.</summary>
    public event Action? Idle;

    public string BookPath { get; }

    /// <summary>Games queued or being learned: counted from <see cref="Enqueue"/> until their learning ends.</summary>
    public int Pending
    {
        get
        {
            lock (_lock)
            {
                return _pendingGames;
            }
        }
    }

    /// <summary>Games from the standard start on 8×8, not anti or random, with the whole move list and a result.</summary>
    public static bool CanLearn(GgsGameRecord game) =>
        game.Complete
        && game.FromStandardStart
        && game.Type.IsEightByEight
        && !game.Type.Anti
        && !game.Type.Random
        && game.BlackResult is not null
        && game.Moves.Count >= 2;

    /// <summary>Queues the game if it can be learned; returns whether it was queued.</summary>
    public bool Enqueue(GgsGameRecord game)
    {
        if (!CanLearn(game))
        {
            return false;
        }

        // Counted from here until its learning ends, so Pending never reads 0 while the worker is taking it off the queue.
        lock (_lock)
        {
            if (!_queue.Writer.TryWrite(game))
            {
                return false;
            }

            _pendingGames++;
        }

        return true;
    }

    /// <summary>A match starts: stop searching (the game is learned again after <see cref="Resume"/>).</summary>
    public void Pause()
    {
        lock (_lock)
        {
            if (!_resumed.Task.IsCompleted)
            {
                return;
            }

            _resumed = NewResumed(completed: false);
            _current?.Cancel();
        }
    }

    public void Resume()
    {
        lock (_lock)
        {
            _resumed.TrySetResult();
        }
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        _queue.Writer.TryComplete();
        Resume();
        try
        {
            await _worker.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }

        _stop.Dispose();
    }

    private static TaskCompletionSource NewResumed(bool completed)
    {
        var source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (completed)
        {
            source.SetResult();
        }

        return source;
    }

    private async Task RunAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            GgsGameRecord? game = TakeRetry();
            if (game is null)
            {
                try
                {
                    game = await _queue.Reader.ReadAsync(_stop.Token).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is OperationCanceledException or ChannelClosedException)
                {
                    return;
                }
            }

            Task resumed;
            lock (_lock)
            {
                resumed = _resumed.Task;
            }

            await resumed.WaitAsync(_stop.Token).ConfigureAwait(false);

            CancellationTokenSource cancel;
            lock (_lock)
            {
                if (!_resumed.Task.IsCompleted)
                {
                    _retry.AddFirst(game);
                    continue;
                }

                cancel = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                _current = cancel;
            }

            bool done = true;
            try
            {
                await Task.Run(() => Learn(game, cancel.Token), CancellationToken.None).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!_stop.IsCancellationRequested)
            {
                done = false;
                lock (_lock)
                {
                    _retry.AddFirst(game);
                }

                Status?.Invoke($"Book learning of {game.Id} paused for a match.");
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                Status?.Invoke($"Book learning of {game.Id} failed: {ex.Message}");
            }
            finally
            {
                lock (_lock)
                {
                    _current = null;
                    if (done)
                    {
                        _pendingGames--;
                    }
                }

                cancel.Dispose();
            }

            if (Pending == 0 && !_stop.IsCancellationRequested)
            {
                Idle?.Invoke();
            }
        }
    }

    private GgsGameRecord? TakeRetry()
    {
        lock (_lock)
        {
            if (_retry.First is not { } first)
            {
                return null;
            }

            _retry.RemoveFirst();
            return first.Value;
        }
    }

    private void Learn(GgsGameRecord game, CancellationToken cancellationToken)
    {
        OpeningBook copy;
        lock (_holder.Lock)
        {
            if (_holder.Book is not { } book)
            {
                return;
            }

            using var stream = new MemoryStream();
            book.Save(stream);
            stream.Position = 0;
            copy = OpeningBook.Load(stream);
        }

        int before = copy.NodeCount;
        GameResult result = game.BlackResult switch
        {
            > 0 => GameResult.BlackWins,
            < 0 => GameResult.WhiteWins,
            _ => GameResult.Draw,
        };

        SearchLimits limits = _limits();
        TimeSpan gameBudget = _budget();
        var learner = new BookLearner(copy, new SearchEngine(_hashBits), limits, new Random());
        learner.AddGame([.. game.Moves.Select(m => m.Move)], result);
        int toSearch = learner.CountSearches();
        if (copy.NodeCount == before && toSearch == 0)
        {
            Status?.Invoke($"Book learning: {game.Id} added no new positions.");
            return;
        }

        int workers = Math.Max(1, _workers());
        string budgetText = gameBudget > TimeSpan.Zero ? $", budget {gameBudget.TotalMinutes:0.#} min" : "";
        Status?.Invoke($"Book learning: {game.Id} added {copy.NodeCount - before} moves; searching {toSearch} initial positions, "
            + $"{workers} at a time{budgetText}. New games wait until the book is updated.");
        int queued = _queue.Reader.Count + _retry.Count;
        Progress?.Invoke(new GgsLearningProgress(game.Id, 0, toSearch, queued));
        var progress = new SyncProgress<BookLearningProgress>(p =>
            Progress?.Invoke(new GgsLearningProgress(game.Id, p.PositionsEvaluated, Math.Max(toSearch, p.PositionsEvaluated), queued)));
        learner.EvaluatePositionsInParallel(workers, _hashBits, budget: gameBudget, progress: progress, cancellationToken: cancellationToken);
        learner.Minimax();

        string temp = BookPath + ".tmp";
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(BookPath))!);
        copy.Save(temp);
        File.Move(temp, BookPath, overwrite: true);
        lock (_holder.Lock)
        {
            _holder.Book = copy;
        }

        Status?.Invoke($"Book learning: learned {game.Id} ({learner.PositionsEvaluated} positions searched, {copy.NodeCount} moves in the book).");
    }
}

/// <summary>Reports on the calling thread (<see cref="Progress{T}"/> would post to the thread pool).</summary>
internal sealed class SyncProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}
