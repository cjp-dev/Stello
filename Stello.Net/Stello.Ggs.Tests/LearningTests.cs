using System.Numerics;
using Stello.Engine;

namespace Stello.Ggs.Tests;

/// <summary>Book learning with the real engine (the native library): the searches run as the master book's were made.</summary>
public class LearningTests
{
    private static readonly string ShippedBook = Path.Combine(AppContext.BaseDirectory, "Data", "opening-book.bin");

    [Fact]
    public void Learning_a_game_searches_only_the_positions_it_added()
    {
        OpeningBook book = OpeningBook.Load(ShippedBook);
        var learner = new BookLearner(book, new SearchEngine(), SearchLimits.FixedDepth(1), new Random(1));

        // The master book has positions whose moves are all backed up; the whole-book evaluation would give each of
        // them a dropout move.
        Assert.True(learner.CountSearches() > 1000);
        Assert.Equal(0, learner.CountSearches(addedOnly: true));

        (List<Move> moves, GameResult result) = LowestMoveGame();
        learner.AddGame(moves, result);
        Assert.InRange(learner.CountSearches(addedOnly: true), 2, 60);
    }

    [Fact]
    public void Searching_in_parallel_finds_the_same_positions_as_one_engine()
    {
        (List<Move> moves, GameResult result) = LowestMoveGame();
        OpeningBook one = OpeningBook.Load(ShippedBook);
        OpeningBook many = OpeningBook.Load(ShippedBook);
        SearchLimits limits = SearchLimits.FixedDepth(4, useOpeningBook: false);

        var sequential = new BookLearner(one, new SearchEngine(16), limits, new Random(1));
        sequential.AddGame(moves, result);
        int toSearch = sequential.CountSearches();
        sequential.EvaluatePositions();
        sequential.Minimax();

        var parallel = new BookLearner(many, new SearchEngine(16), limits, new Random(1));
        parallel.AddGame(moves, result);
        Assert.Equal(toSearch, parallel.CountSearches());
        var reports = new List<int>();
        parallel.EvaluatePositionsInParallel(8, 16, progress: new SyncProgress<BookLearningProgress>(p => reports.Add(p.PositionsEvaluated)));
        parallel.Minimax();

        Assert.Equal(sequential.PositionsEvaluated, parallel.PositionsEvaluated);
        Assert.Equal(toSearch, reports.Max());
        Assert.Equal(one.NodeCount, many.NodeCount);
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
            OpeningBook shipped = OpeningBook.Load(ShippedBook);
            int before = shipped.NodeCount;
            var holder = new GgsBookHolder(shipped);
            string bookPath = Path.Combine(folder, "book.bin");
            var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var progress = new List<GgsLearningProgress>();
            await using (var learning = new GgsLearning(holder, bookPath, () => SearchLimits.FixedDepth(4, useOpeningBook: false), () => 4, 16))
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
            Assert.NotSame(shipped, learned);
            Assert.True(learned.NodeCount > before);
            Assert.Equal(learned.NodeCount, OpeningBook.Load(bookPath).NodeCount);
            var check = new BookLearner(learned, new SearchEngine(), SearchLimits.FixedDepth(1), new Random(1));
            Assert.Equal(0, check.CountSearches(addedOnly: true));
            // The game's moves, and a dropout move from every search but the one of the leaf (its value only).
            Assert.Equal(OpeningBook.Load(ShippedBook).NodeCount + CountNewMoves() + last.ToSearch - 1, learned.NodeCount);

            Assert.Equal(".40", last.GameId);
            Assert.True(last.ToSearch > 0);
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
    public void Only_complete_standard_games_are_learned()
    {
        Assert.True(GgsLearning.CanLearn(Record(".41")));
        Assert.False(GgsLearning.CanLearn(Record(".42") with { Complete = false }));
        Assert.True(GgsMatchType.TryParse("s8r16", out GgsMatchType random));
        Assert.False(GgsLearning.CanLearn(Record(".43") with { Type = random }));
    }

    // The moves the lowest-move game adds to the shipped book.
    private static int CountNewMoves()
    {
        OpeningBook book = OpeningBook.Load(ShippedBook);
        int before = book.NodeCount;
        (List<Move> moves, GameResult result) = LowestMoveGame();
        new BookLearner(book, new SearchEngine(), SearchLimits.FixedDepth(1), new Random(1)).AddGame(moves, result);
        return book.NodeCount - before;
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
