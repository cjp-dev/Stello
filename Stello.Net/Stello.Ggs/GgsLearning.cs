using System.Threading.Channels;
using Stello.Engine;

namespace Stello.Ggs;

/// <summary>The opening book the engines play from; learning replaces it as a whole when a game has been learned.</summary>
public sealed class GgsBookHolder(OpeningBook? book)
{
    public Lock Lock { get; } = new();

    /// <summary>Read and replaced under <see cref="Lock"/>.</summary>
    public OpeningBook? Book { get; set; } = book;
}

/// <summary>
/// Learns from finished standard games between matches, like the desktop app's Book → Evaluate Book: on a copy of the
/// book it adds the game (BookLearner.AddGame), searches every new position (EvaluatePositions: the new leaves and the
/// best move not yet in the book) and backs the values up (Minimax), then saves the copy and plays from it. Adding a game
/// without searching would make Stello repeat the moves of the side that lost. A match pauses learning: the running
/// game is abandoned and learned again afterwards.
/// </summary>
public sealed class GgsLearning : IAsyncDisposable
{
    private readonly GgsBookHolder _holder;
    private readonly Func<SearchLimits> _limits;
    private readonly int _hashBits;
    private readonly Channel<GgsGameRecord> _queue = Channel.CreateUnbounded<GgsGameRecord>();
    private readonly LinkedList<GgsGameRecord> _retry = [];
    private readonly Lock _lock = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _worker;
    private TaskCompletionSource _resumed = NewResumed(completed: true);
    private CancellationTokenSource? _current;

    /// <param name="bookPath">Where the learned book is saved (Stello's own copy, never the shipped book).</param>
    /// <param name="limits">The search for each new position (e.g. a few seconds per move with all threads).</param>
    public GgsLearning(GgsBookHolder holder, string bookPath, Func<SearchLimits> limits, int hashBits)
    {
        _holder = holder;
        BookPath = bookPath;
        _limits = limits;
        _hashBits = hashBits;
        _worker = Task.Run(RunAsync);
    }

    /// <summary>Progress and results, for the console.</summary>
    public event Action<string>? Status;

    public string BookPath { get; }

    public int Pending
    {
        get
        {
            lock (_lock)
            {
                return _queue.Reader.Count + _retry.Count + (_current is null ? 0 : 1);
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
    public bool Enqueue(GgsGameRecord game) => CanLearn(game) && _queue.Writer.TryWrite(game);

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

            try
            {
                await Task.Run(() => Learn(game, cancel.Token), CancellationToken.None).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!_stop.IsCancellationRequested)
            {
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
                }

                cancel.Dispose();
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

        var learner = new BookLearner(copy, new SearchEngine(_hashBits), _limits(), new Random());
        learner.AddGame([.. game.Moves.Select(m => m.Move)], result);
        if (copy.NodeCount == before)
        {
            Status?.Invoke($"Book learning: {game.Id} added no new positions.");
            return;
        }

        Status?.Invoke($"Book learning: {game.Id} added {copy.NodeCount - before} moves; searching the new positions…");
        learner.EvaluatePositions(null, cancellationToken);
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
