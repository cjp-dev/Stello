using System.Diagnostics;
using System.Numerics;
using Stello.Engine;

namespace Stello.Ggs.Tests;

/// <summary>Book learning with the real engine (the native library): deviation-aware learning as the master book uses.</summary>
public class LearningTests
{
    private static readonly string ShippedBook = Path.Combine(AppContext.BaseDirectory, "Data", "opening-book.bin");

    [Fact]
    public void Unchanged_v3_book_with_deviations_needs_zero_searches()
    {
        OpeningBook book = OpeningBook.CreateEmpty();
        var setup = new BookLearner(book, new SearchEngine(12), SearchLimits.FixedDepth(2), new Random(1));
        (List<Move> moves, GameResult result) = LowestMoveGame();
        setup.AddGame(moves, result);
        setup.EvaluatePositionsInParallel(4, 12);
        setup.Minimax();

        // Reload via binary v3 and verify 0 searches are needed when unchanged.
        using var ms = new MemoryStream();
        book.Save(ms);
        ms.Position = 0;
        OpeningBook reloaded = OpeningBook.Load(ms);

        var check = new BookLearner(reloaded, new SearchEngine(12), SearchLimits.FixedDepth(2), new Random(1));
        Assert.Equal(0, check.CountSearches());
        check.EvaluatePositionsInParallel(4, 12);
        Assert.Equal(0, check.PositionsEvaluated);
    }

    [Fact]
    public void Searching_in_parallel_matches_sequential_learning()
    {
        (List<Move> moves, GameResult result) = LowestMoveGame();
        OpeningBook one = OpeningBook.CreateEmpty();
        OpeningBook many = OpeningBook.CreateEmpty();
        SearchLimits limits = SearchLimits.FixedDepth(3, useOpeningBook: false);

        var sequential = new BookLearner(one, new SearchEngine(12), limits, new Random(1));
        sequential.AddGame(moves, result);
        sequential.EvaluatePositions();
        sequential.Minimax();

        var parallel = new BookLearner(many, new SearchEngine(12), limits, new Random(1));
        parallel.AddGame(moves, result);
        var reports = new List<int>();
        parallel.EvaluatePositionsInParallel(4, 12, progress: new SyncProgress<BookLearningProgress>(p => reports.Add(p.PositionsEvaluated)));
        parallel.Minimax();

        Assert.Equal(sequential.PositionsEvaluated, parallel.PositionsEvaluated);
        Assert.Equal(sequential.PositionsEvaluated, reports.Max());
        Assert.Equal(one.NodeCount, many.NodeCount);
        Assert.Equal(one.PositionCount, many.PositionCount);
        Assert.Equal(0, parallel.CountSearches());
        Assert.Equal(0, sequential.CountSearches());
    }

    [Fact]
    public async Task Pending_counts_a_game_from_Enqueue_until_its_learned_book_is_in_use()
    {
        // The session releases its hold on new games when Pending is 0. Pending used to read 0 for a moment while the
        // worker took the game off the queue, which opened Stello for games before learning had started.
        string folder = Path.Combine(Path.GetTempPath(), "stello-ggs-learn-" + Guid.NewGuid().ToString("N"));
        try
        {
            OpeningBook shipped = OpeningBook.Load(ShippedBook);
            var holder = new GgsBookHolder(shipped);
            var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await using var learning = new GgsLearning(holder, Path.Combine(folder, "book.bin"), () => SearchLimits.FixedDepth(4, useOpeningBook: false), () => 4, 16);
            learning.Idle += () => idle.TrySetResult();

            Assert.True(learning.Enqueue(Record(".41")));
            long checks = 0, zeroBeforeLearned = 0;
            while (!idle.Task.IsCompleted)
            {
                // Pending first: it drops only after the learned book is in use.
                bool none = learning.Pending == 0;
                bool learned;
                lock (holder.Lock)
                {
                    learned = !ReferenceEquals(holder.Book, shipped);
                }

                checks++;
                if (none && !learned)
                {
                    zeroBeforeLearned++;
                }
            }

            Assert.True(checks > 0);
            Assert.Equal(0, zeroBeforeLearned);
            Assert.Equal(0, learning.Pending);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Fact]
    public async Task A_learned_game_is_saved_and_put_in_use_when_every_position_is_searched()
    {
        string folder = Path.Combine(Path.GetTempPath(), "stello-ggs-learn-" + Guid.NewGuid().ToString("N"));
        try
        {
            // Seed a small v3 book with deviations so learning only searches the new game + scoped DOE.
            OpeningBook seed = OpeningBook.CreateEmpty();
            var init = new BookLearner(seed, new SearchEngine(12), SearchLimits.FixedDepth(2), new Random(1));
            init.AddGame(GameRecordFormat.Parse("d3 c5 f6").PlayedMoves.ToList(), GameResult.BlackWins);
            init.EvaluatePositionsInParallel(2, 12);
            init.Minimax();

            int before = seed.NodeCount;
            var holder = new GgsBookHolder(seed);
            string bookPath = Path.Combine(folder, "book.bin");
            var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var progress = new List<GgsLearningProgress>();
            await using (var learning = new GgsLearning(
                holder,
                bookPath,
                () => SearchLimits.FixedDepth(3, useOpeningBook: false),
                () => 4,
                12,
                () => TimeSpan.FromMinutes(1)))
            {
                learning.Progress += p =>
                {
                    lock (progress)
                    {
                        progress.Add(p);
                    }
                };
                learning.Idle += () => idle.TrySetResult();

                Assert.True(learning.Enqueue(Record(".40")));
                await idle.Task.WaitAsync(TimeSpan.FromMinutes(2));
                Assert.Equal(0, learning.Pending);
            }

            OpeningBook learned = holder.Book!;
            GgsLearningProgress last = progress[^1];
            Assert.NotSame(seed, learned);
            Assert.True(learned.NodeCount > before);
            Assert.Equal(learned.NodeCount, OpeningBook.Load(bookPath).NodeCount);
            var check = new BookLearner(learned, new SearchEngine(12), SearchLimits.FixedDepth(1), new Random(1));
            Assert.Equal(0, check.CountSearches());

            Assert.Equal(".40", last.GameId);
            Assert.True(last.Searched > 0);
            Assert.Equal(last.ToSearch, last.Searched);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Learning_hold_time_stays_within_budget_plus_one_search()
    {
        string folder = Path.Combine(Path.GetTempPath(), "stello-ggs-budget-" + Guid.NewGuid().ToString("N"));
        try
        {
            OpeningBook seed = OpeningBook.CreateEmpty();
            var holder = new GgsBookHolder(seed);
            string bookPath = Path.Combine(folder, "book.bin");
            var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            TimeSpan perSearch = TimeSpan.FromMilliseconds(250);
            TimeSpan budget = TimeSpan.FromMilliseconds(500);
            var sw = Stopwatch.StartNew();

            await using (var learning = new GgsLearning(
                holder,
                bookPath,
                () => SearchLimits.TimePerMove(perSearch, useOpeningBook: false, hashBits: 12),
                () => 2,
                12,
                () => budget))
            {
                learning.Idle += () => idle.TrySetResult();
                Assert.True(learning.Enqueue(Record(".44")));
                await idle.Task.WaitAsync(TimeSpan.FromSeconds(15));
            }

            sw.Stop();
            // Hold must stay within budget + 1 search (plus generous OS scheduling slack for CI/load).
            Assert.True(sw.Elapsed < budget + perSearch + TimeSpan.FromSeconds(2),
                $"Expected hold time <= budget + 1 search, actual {sw.Elapsed.TotalSeconds:0.00} s.");
            Assert.NotSame(seed, holder.Book);
            Assert.True(File.Exists(bookPath));
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Fact]
    public void Only_complete_standard_games_are_learned()
    {
        Assert.True(GgsLearning.CanLearn(Record(".41")));
        Assert.False(GgsLearning.CanLearn(Record(".42") with { Complete = false }));
        Assert.True(GgsMatchType.TryParse("s8r16", out GgsMatchType random));
        Assert.False(GgsLearning.CanLearn(Record(".43") with { Type = random }));
    }

    [Fact]
    public void Shipped_book_loads_cleanly()
    {
        OpeningBook book = OpeningBook.Load(ShippedBook);
        Assert.Equal(10_010, book.PositionCount);
        var check = new BookLearner(book, new SearchEngine(12), SearchLimits.FixedDepth(1), new Random(1));
        Assert.Equal(0, check.CountSearches());
    }

    // A whole game in which each side plays its lowest legal square: it leaves the book within a few moves.
    private static (List<Move> Moves, GameResult Result) LowestMoveGame()
    {
        var game = new Game();
        while (!game.IsGameOver)
        {
            if (game.MustPass)
            {
                game.Pass();
                continue;
            }

            ulong legal = game.Board.LegalMoves(game.ToMove);
            game.Play(new Move(new Square(BitOperations.TrailingZeroCount(legal))));
        }

        int black = game.Board.Count(Player.Black) - game.Board.Count(Player.White);
        return (game.PlayedMoves.ToList(), black > 0 ? GameResult.BlackWins : black < 0 ? GameResult.WhiteWins : GameResult.Draw);
    }

    private static GgsGameRecord Record(string id)
    {
        (List<Move> moves, _) = LowestMoveGame();
        var game = new Game();
        foreach (Move move in moves)
        {
            if (move.Square is null)
            {
                game.Pass();
            }
            else
            {
                game.Play(move);
            }
        }

        Assert.True(GgsMatchType.TryParse("8", out GgsMatchType type));
        return new GgsGameRecord(
            id, type, null, new GgsPlayer("stello", 1800), new GgsPlayer("ant", 1700), null, null, Board.Initial, Player.Black,
            [.. moves.Select(m => new GgsMove(m, null, null))],
            game.Board.Count(Player.Black) - game.Board.Count(Player.White), Rated: false, Complete: true, DateTime.UtcNow, "Black");
    }
}
