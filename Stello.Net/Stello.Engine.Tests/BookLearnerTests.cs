namespace Stello.Engine.Tests;

public class BookLearnerTests
{
    private const short Win = 32665;
    private static readonly SearchLimits Quick = SearchLimits.FixedDepth(1);

    [Fact]
    public void AddGame_StoresTheLineNormalisedToD3()
    {
        OpeningBook book = OpeningBook.CreateEmpty();

        Learner(book).AddGame(Moves("f5 d6 c3"), GameResult.BlackWins);

        (Move reply, BookEntry replyEntry) = Assert.Single(BookTestData.Replies(book, "d3"));
        Assert.Equal("c5", reply.ToString());
        Assert.Equal(-Win, replyEntry.Value);
        Assert.Equal(BookOrigin.Unknown, replyEntry.Origin);
        (Move answer, BookEntry answerEntry) = Assert.Single(BookTestData.Replies(book, "d3 c5"));
        Assert.Equal("f6", answer.ToString());
        Assert.Equal(Win, answerEntry.Value);
        Assert.Equal(2, book.NodeCount);
        Assert.Equal(2, book.PositionCount);
    }

    [Theory]
    [InlineData("d3", "c5")]
    [InlineData("f5", "d6")]
    [InlineData("d3 c5", "f6")]
    [InlineData("f5 d6", "c3")]
    public void AddGame_TheBookThenSuggestsTheLine(string moves, string expected)
    {
        OpeningBook book = OpeningBook.CreateEmpty();
        Learner(book).AddGame(Moves("f5 d6 c3"), GameResult.BlackWins);
        Game game = GameRecordFormat.Parse(moves);

        Assert.True(book.TryGetMove(game.Board, game.ToMove, new Random(0), out BookMove move));
        Assert.Equal(Square.Parse(expected), move.Square);
    }

    [Fact]
    public void AddGame_KnownAndSymmetricLinesAddNoNodes()
    {
        OpeningBook book = OpeningBook.CreateEmpty();
        BookLearner learner = Learner(book);

        learner.AddGame(Moves("f5 d6 c3"), GameResult.BlackWins);
        learner.AddGame(Moves("f5 d6 c3"), GameResult.WhiteWins);
        learner.AddGame(Moves("d3 c5 f6"), GameResult.BlackWins);

        Assert.Equal(2, book.NodeCount);
        Assert.Equal(-Win, BookTestData.Replies(book, "d3")[0].Entry.Value);
    }

    [Fact]
    public void AddGame_TranspositionJoinsTheKnownPosition()
    {
        (string first, string second, string next) = Transposition();
        OpeningBook book = OpeningBook.CreateEmpty();
        BookLearner learner = Learner(book);

        learner.AddGame(Moves($"{first} {next}"), GameResult.BlackWins);
        BookEntry entry = Assert.Single(BookTestData.Replies(book, first)).Entry;
        short value = entry.Value;
        learner.AddGame(Moves($"{second} {next}"), GameResult.WhiteWins);

        Assert.Same(entry, Assert.Single(BookTestData.Replies(book, second)).Entry);
        Assert.Equal(value, entry.Value);
    }

    [Fact]
    public void AddGame_DrawGivesZeroValues()
    {
        OpeningBook book = OpeningBook.CreateEmpty();

        Learner(book).AddGame(Moves("d3 c5 f6"), GameResult.Draw);

        Assert.Equal(0, BookTestData.Replies(book, "d3")[0].Entry.Value);
        Assert.Equal(0, BookTestData.Replies(book, "d3 c5")[0].Entry.Value);
    }

    [Fact]
    public void AddGame_StoresPasses()
    {
        Game game = TestGames.Play(TestGames.BlackMustPass);
        game.Pass();
        game.Play(Square.InMask(game.Board.LegalMoves(Player.White)).First());
        OpeningBook book = OpeningBook.CreateEmpty();

        Learner(book, new BookLearningOptions(MaxGamePly: 56, MaxPliesAfterBookExit: null))
            .AddGame(game.PlayedMoves.ToList(), GameResult.WhiteWins);

        Assert.Equal(game.Ply - 1, book.NodeCount);
        Board beforePass = TestGames.Play(TestGames.BlackMustPass).Board;
        Assert.True(Assert.Single(BookTestData.Replies(book, beforePass, Player.Black)).Move.IsPass);
    }

    [Fact]
    public void AddGame_IllegalMoveThrows()
    {
        OpeningBook book = OpeningBook.CreateEmpty();

        Assert.Throws<ArgumentException>(() => Learner(book).AddGame([new Move(Square.Parse("d3")), new Move(Square.Parse("a1"))], GameResult.Draw));
    }

    [Fact]
    public void AddGame_KnownLineInTheMasterBookAddsNoNodes()
    {
        OpeningBook book = OpeningBook.Load(BookTestData.BinaryPath);
        int nodes = book.NodeCount;

        Learner(book).AddGame(Moves("f5 d6"), GameResult.BlackWins);

        Assert.Equal(nodes, book.NodeCount);
    }

    [Fact]
    public void AddGame_RespectsMaxPlyAndMaxPliesAfterBookExit()
    {
        var game = new Game();
        game.Play(Square.Parse("d3"));
        while (game.Ply < 10 && !game.IsGameOver)
        {
            if (game.MustPass)
            {
                game.Pass();
            }
            else
            {
                ulong legal = game.Board.LegalMoves(game.ToMove);
                game.Play(new Square(System.Numerics.BitOperations.TrailingZeroCount(legal)));
            }
        }

        OpeningBook bookExitCap = OpeningBook.CreateEmpty();
        var exitLimited = new BookLearner(
            bookExitCap, new SearchEngine(10), Quick, new Random(0),
            new BookLearningOptions(MaxGamePly: 36, MaxPliesAfterBookExit: 3));
        exitLimited.AddGame(game.PlayedMoves.ToList(), GameResult.BlackWins);
        Assert.Equal(3, bookExitCap.NodeCount);

        OpeningBook bookPlyCap = OpeningBook.CreateEmpty();
        var plyLimited = new BookLearner(
            bookPlyCap, new SearchEngine(10), Quick, new Random(0),
            new BookLearningOptions(MaxGamePly: 5, MaxPliesAfterBookExit: null));
        plyLimited.AddGame(game.PlayedMoves.ToList(), GameResult.BlackWins);
        Assert.Equal(5, bookPlyCap.NodeCount);
    }

    [Fact]
    public void EvaluatePositions_SearchesLeavesAndDeviations_AndUnchangedBookNeedsZeroSearches()
    {
        OpeningBook book = OpeningBook.CreateEmpty();
        BookLearner learner = Learner(book);
        learner.AddGame(Moves("d3 c5 f6"), GameResult.BlackWins);

        learner.EvaluatePositions();

        Assert.True(learner.PositionsEvaluated >= 3);
        Assert.Empty(BookAnalysis.StaleDeviations(book));
        Assert.Empty(BookAnalysis.BeatingDeviations(book));
        Assert.Empty(BookAnalysis.MissingDeviations(book));
        Assert.True(BookAnalysis.Consistency(book).IsConsistent);

        // A second evaluation on the unchanged book with valid deviations needs 0 searches.
        int evaluatedBefore = learner.PositionsEvaluated;
        int nodesBefore = book.NodeCount;
        Assert.Equal(0, learner.CountSearches());
        learner.EvaluatePositions();
        Assert.Equal(evaluatedBefore, learner.PositionsEvaluated);
        Assert.Equal(nodesBefore, book.NodeCount);

        // A fresh learner on the same unchanged book also needs 0 searches.
        BookLearner fresh = Learner(book);
        Assert.Equal(0, fresh.CountSearches());
        fresh.EvaluatePositions();
        Assert.Equal(0, fresh.PositionsEvaluated);
    }

    [Fact]
    public void EvaluatePositionsInParallel_IsTextIdenticalToSequentialAtFixedDepth()
    {
        var opts = new BookLearningOptions(MaxGamePly: 36, MaxPliesAfterBookExit: 10, MaxDoeExpansions: 4, DoeWaveSize: 4);
        SearchLimits limits = SearchLimits.FixedDepth(2);

        OpeningBook one = OpeningBook.CreateEmpty();
        var sequential = new BookLearner(one, new SearchEngine(hashBits: 12), limits, new Random(0), opts);
        sequential.AddGame(Moves("d3 c5 f6 f5 e6 e3"), GameResult.BlackWins);
        sequential.EvaluatePositions();
        sequential.Minimax();

        OpeningBook many = OpeningBook.CreateEmpty();
        var parallel = new BookLearner(many, new SearchEngine(hashBits: 12), limits, new Random(0), opts);
        parallel.AddGame(Moves("d3 c5 f6 f5 e6 e3"), GameResult.BlackWins);
        parallel.EvaluatePositionsInParallel(workers: 4, hashBits: 12);
        parallel.Minimax();

        Assert.Equal(sequential.PositionsEvaluated, parallel.PositionsEvaluated);
        Assert.Equal(BookTestData.WriteText(one), BookTestData.WriteText(many));
        Assert.Equal(0, parallel.CountSearches());
        Assert.Empty(BookAnalysis.BeatingDeviations(many));
        Assert.Empty(BookAnalysis.StaleDeviations(many));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void EvaluatePositionsInParallel_StoppingKeepsAndSavesTheFinishedSearches(int workers)
    {
        OpeningBook book = MasterBookWithoutDeviations();
        int savedDeviations = 0;
        var learner = new BookLearner(book, new SearchEngine(hashBits: 12), Quick, new Random(0), b => savedDeviations = b.DeviationCount);
        int before = learner.CountSearches();
        using var cancel = new CancellationTokenSource();

        Assert.ThrowsAny<OperationCanceledException>(() => learner.EvaluatePositionsInParallel(
            workers, hashBits: 12, progress: new CancelAfter(50, cancel), cancellationToken: cancel.Token));

        Assert.InRange(learner.PositionsEvaluated, 50, 50 + workers);
        Assert.Equal(learner.PositionsEvaluated, book.DeviationCount);
        Assert.InRange(savedDeviations, 50, book.DeviationCount);
        Assert.Equal(before - learner.PositionsEvaluated, learner.CountSearches());

        learner.MinimaxAfterStop();
        Assert.Empty(BookAnalysis.BeatingDeviations(book));
        Assert.True(BookAnalysis.Consistency(book).IsConsistent);
    }

    [Fact]
    public void EvaluatePositionsInParallel_WithABudgetSearchesTheAddedGameFirst()
    {
        OpeningBook book = MasterBookWithoutDeviations();
        var learner = new BookLearner(book, new SearchEngine(hashBits: 12), Quick, new Random(0));
        List<Move> game = LowestMoves(24);
        learner.AddGame(game, GameResult.BlackWins);
        List<(Board Board, Player Player)> line = BookPositions(book, game);
        Assert.True(line.Count > 10);
        Assert.True(learner.CountSearches() > 9_000);
        bool HasDeviation((Board Board, Player Player) position)
        {
            (BookKey key, OpeningBook.Symmetry symmetry) = OpeningBook.Canonical(position.Board, position.Player);
            return book.HasCurrentDeviation(key, position.Board, position.Player, symmetry);
        }

        // The last move of the game, and the best unbooked move of each of its positions.
        int gameSearches = 1 + line.Count(p => !HasDeviation(p));
        using var cancel = new CancellationTokenSource();

        Assert.ThrowsAny<OperationCanceledException>(() => learner.EvaluatePositionsInParallel(
            workers: 1,
            hashBits: 12,
            budget: TimeSpan.FromHours(1),
            new CancelAfter(gameSearches, cancel),
            cancel.Token));

        Assert.Equal(gameSearches, learner.PositionsEvaluated);
        Assert.All(line, position => Assert.True(HasDeviation(position)));
    }

    [Fact]
    public void EvaluatePositionsInParallel_SpendsTheRestOfTheBudgetOnOlderPositions()
    {
        OpeningBook book = OpeningBook.Load(BookTestData.BinaryPath);
        foreach (BookKey key in BookTextFormat.Lines(book).Select(l => OpeningBook.Canonical(l.Board, l.Player).Key).TakeLast(40))
        {
            book.ClearDeviation(key);
        }

        var learner = new BookLearner(book, new SearchEngine(hashBits: 12), Quick, new Random(0));
        Assert.True(learner.CountSearches() > 20);
        learner.AddGame(LowestMoves(24), GameResult.BlackWins);
        learner.EvaluatePositionsInParallel(workers: 4, hashBits: 12, budget: TimeSpan.FromHours(1));

        Assert.Equal(0, learner.CountSearches());
        Assert.Empty(BookAnalysis.BeatingDeviations(book));
        Assert.Empty(BookAnalysis.StaleDeviations(book));
    }

    [Theory]
    [InlineData("H:1ply:d1:v7", "e3")] // searched: the better deviation becomes the book move
    [InlineData("U", "c5")] // a move of an added game that is still unsearched: nothing is promoted
    public void MinimaxAfterStop_PromotesABetterDeviationOnlyWhenEveryMoveIsSearched(string origin, string expected)
    {
        OpeningBook book = BookTestData.ReadText($"{BookTextFormat.FirstLine}\nd3 c5:-200:{origin} ~e3:100:H:1ply:d1:v7\n");

        Learner(book).MinimaxAfterStop();

        Assert.True(book.TryGetMove(OpeningBook.RootBoard, OpeningBook.RootPlayer, new Random(0), out BookMove move));
        Assert.Equal(Square.Parse(expected), move.Square);
    }

    [Fact]
    public void Learn_LostScriptedLineMakesBookChooseDifferentMoveAtOrBeforeDecisivePosition()
    {
        // Start with a book that plays the weak move e3 at d3 (e3 is far worse than c5 at depth 4).
        // After a scripted loss along d3 e3 f4 c3, learning must promote c5 (or c3) ahead of e3 so d3 changes move.
        OpeningBook book = BookTestData.ReadText(BookTextFormat.FirstLine + "\nd3 e3:100:H:1ply:d1:v1\n");
        Assert.True(book.TryGetMove(OpeningBook.RootBoard, OpeningBook.RootPlayer, new Random(0), out BookMove beforeMove));
        Assert.Equal(Square.Parse("e3"), beforeMove.Square);

        var learner = new BookLearner(
            book,
            new SearchEngine(hashBits: 12),
            SearchLimits.FixedDepth(4),
            new Random(0),
            new BookLearningOptions(MaxGamePly: 36, MaxPliesAfterBookExit: 8, MaxDoeExpansions: 4));

        learner.AddGame(Moves("d3 e3 f4 c3"), GameResult.BlackWins);
        learner.EvaluatePositionsInParallel(workers: 2, hashBits: 12);
        learner.Minimax();

        Assert.True(book.TryGetMove(OpeningBook.RootBoard, OpeningBook.RootPlayer, new Random(0), out BookMove afterMove));
        Assert.NotEqual(Square.Parse("e3"), afterMove.Square);
        Assert.Empty(BookAnalysis.BeatingDeviations(book));
        Assert.Empty(BookAnalysis.StaleDeviations(book));
        Assert.True(BookAnalysis.Consistency(book).IsConsistent);
    }

    [Fact]
    public void Learn_DeviationsSurviveRoundTripAndTrim()
    {
        OpeningBook book = OpeningBook.CreateEmpty();
        var learner = new BookLearner(
            book,
            new SearchEngine(hashBits: 12),
            SearchLimits.FixedDepth(2),
            new Random(0),
            new BookLearningOptions(MaxGamePly: 36, MaxPliesAfterBookExit: 8, MaxDoeExpansions: 2));

        learner.AddGame(Moves("d3 c5 f6 f5 e6"), GameResult.BlackWins);
        learner.EvaluatePositionsInParallel(workers: 2, hashBits: 12);
        learner.Minimax();

        Assert.True(book.DeviationCount > 0);

        // Text and binary round-trip preserve all deviations identically.
        string text = BookTestData.WriteText(book);
        OpeningBook fromText = BookTestData.ReadText(text);
        OpeningBook fromBinary = OpeningBook.Load(new MemoryStream(BookTestData.WriteBinary(book)));
        Assert.Equal(text, BookTestData.WriteText(fromText));
        Assert.Equal(text, BookTestData.WriteText(fromBinary));

        // Trim preserves deviations on kept positions.
        OpeningBook trimmed = BookTrimmer.Trim(fromBinary, heroLoss: 100, oppLoss: null, maxPly: 30).Book;
        Assert.True(trimmed.DeviationCount > 0);
        Assert.Empty(BookAnalysis.StaleDeviations(trimmed));
        Assert.True(BookAnalysis.Consistency(trimmed).IsConsistent);
    }

    [Fact]
    public void EvaluatePositions_SearchesATransposedPositionOnce()
    {
        (string first, string second, string next) = Transposition();
        var opts = new BookLearningOptions(MaxGamePly: 56, MaxPliesAfterBookExit: null, MaxDoeExpansions: 0);
        OpeningBook book = OpeningBook.CreateEmpty();
        BookLearner learner = Learner(book, opts);
        learner.AddGame(Moves($"{first} {next}"), GameResult.BlackWins);
        learner.EvaluatePositions();
        Assert.Equal(0, learner.CountSearches());

        learner.AddGame(Moves($"{second} {next}"), GameResult.BlackWins);

        // Only the new positions on the second move order before the shared transposition need deviation searches;
        // the shared leaf after `next` is already searched and not re-queued.
        int newPositions = Moves(second).Count - 1 - Moves(first).Zip(Moves(second)).TakeWhile(p => p.First == p.Second).Count();
        Assert.InRange(learner.CountSearches(), newPositions, newPositions + 1);
        learner.EvaluatePositions();
        Assert.Equal(0, learner.CountSearches());
    }

    [Fact]
    public void Minimax_BacksUpValuesAndSortsBestFirst()
    {
        OpeningBook book = OpeningBook.CreateEmpty();
        BookLearner learner = Learner(book);
        learner.AddGame(Moves("d3 c5 f6"), GameResult.BlackWins);
        learner.AddGame(Moves("d3 e3"), GameResult.WhiteWins);
        BookEntry c5 = Entry(book, "d3", "c5");
        BookEntry e3 = Entry(book, "d3", "e3");
        Entry(book, "d3 c5", "f6").Set(100, BookOrigin.Heuristic);
        e3.Set(20, BookOrigin.Heuristic);

        learner.Minimax();

        Assert.Equal(-100, c5.Value);
        Assert.Equal(BookOrigin.BackedUp, c5.Origin);
        Assert.Equal([e3, c5], BookTestData.Replies(book, "d3").Select(r => r.Entry));
        Assert.True(book.TryGetMove(TestGames.Play("d3").Board, Player.White, new Random(0), out BookMove move));
        Assert.Equal(Square.Parse("e3"), move.Square);
    }

    [Fact]
    public void Minimax_RunAndPromoteBeatingDeviations_PromotesBottomUpWithoutFalseShallowPromotion()
    {
        // Deep blunder at ply 3 (d3 c5 f6):
        //   d3: reply c5 (backed up), deviation e3:+10
        //   d3 c5: reply f6 (backed up), deviation e6:-500
        //   d3 c5 f6: reply f5:-1000 (blunder!), deviation e6:+50 (fixes the blunder!)
        // Without bottom-up promotion, backing up f5:-1000 would make d3 c5 = +1000 -> d3 = -1000,
        // causing d3's deviation e3:+10 to falsely promote!
        // With bottom-up promotion, d3 c5 f6 promotes e6:+50 -> d3 c5 gets -50 -> d3 gets +50 ->
        // d3's deviation e3:+10 does NOT beat +50 and stays a deviation.
        OpeningBook book = BookTestData.ReadText(
            BookTextFormat.FirstLine + "\n" +
            "d3 c5:0:B ~e3:10:H:1ply:d1:v1\n" +
            "d3c5 f6:0:B ~d6:-500:H:1ply:d1:v1\n" +
            "d3c5f6 f5:-1000:H:1ply:d1:v1 ~e3:50:H:1ply:d1:v1\n");

        var promotedKeys = new HashSet<BookKey>();
        int promoted = BookMinimax.RunAndPromoteBeatingDeviations(book, promotedKeys);

        Assert.Equal(1, promoted);
        Assert.Single(promotedKeys);
        // Deep position promoted e3:+50.
        Assert.Contains(BookTestData.Replies(book, "d3 c5 f6"), r => r.Move.ToString() == "e3" && r.Entry.Value == 50);
        // Shallow position d3 kept c5:+50 and did NOT falsely promote e3:+10!
        (Move d3Move, BookEntry d3Entry) = Assert.Single(BookTestData.Replies(book, "d3"));
        Assert.Equal("c5", d3Move.ToString());
        Assert.Equal(50, d3Entry.Value);
        Assert.True(book.TryGetDeviation(OpeningBook.Canonical(OpeningBook.RootBoard, OpeningBook.RootPlayer).Key, out BookDeviation d3Dev));
        Assert.Equal(Square.Parse("e3"), d3Dev.Move);
        Assert.Empty(BookAnalysis.BeatingDeviations(book));
    }

    [Fact]
    public void Minimax_BacksUpThroughATranspositionToBothMoveOrders()
    {
        (string first, string second, string next) = Transposition();
        OpeningBook book = OpeningBook.CreateEmpty();
        BookLearner learner = Learner(book);
        learner.AddGame(Moves($"{first} {next}"), GameResult.BlackWins);
        learner.AddGame(Moves($"{second} {next}"), GameResult.BlackWins);
        Entry(book, first, next).Set(50, BookOrigin.Heuristic);

        learner.Minimax();

        string[] firstMoves = first.Split(' ');
        string[] secondMoves = second.Split(' ');
        Assert.Equal(-50, Entry(book, string.Join(' ', firstMoves[..^1]), firstMoves[^1]).Value);
        Assert.Equal(-50, Entry(book, string.Join(' ', secondMoves[..^1]), secondMoves[^1]).Value);
    }

    [Fact]
    public void PlayGame_PlaysALegalGameToTheEnd()
    {
        OpeningBook book = OpeningBook.CreateEmpty();

        (IReadOnlyList<Move> moves, GameResult result) = Learner(book).PlayGame();

        var game = new Game();
        foreach (Move move in moves)
        {
            game.Play(move);
        }

        Assert.True(moves.Count > 40);
        Assert.True(Enum.IsDefined(result));
    }

    [Fact]
    public void SelfPlay_RunsUntilCancelled()
    {
        OpeningBook book = OpeningBook.CreateEmpty();
        using var cancel = new CancellationTokenSource();
        int checkpoints = 0;
        var learner = new BookLearner(book, new SearchEngine(hashBits: 12), Quick, new Random(1), _ => checkpoints++);

        Assert.ThrowsAny<OperationCanceledException>(() =>
            learner.SelfPlay(null, cancel.Token, (_, _) => cancel.Cancel()));

        Assert.Equal(1, learner.GamesPlayed);
        Assert.True(book.NodeCount >= 10);
        Assert.True(checkpoints >= 2);
    }

    [Fact]
    public void Save_KeepsLearnedMovesWithOriginAndEffort()
    {
        OpeningBook book = OpeningBook.CreateEmpty();
        BookLearner learner = Learner(book);
        learner.AddGame(Moves("d3 c5 f6"), GameResult.BlackWins);
        learner.EvaluatePositions();

        OpeningBook loaded = OpeningBook.Load(new MemoryStream(BookTestData.WriteBinary(book)));

        Assert.Equal(book.NodeCount, loaded.NodeCount);
        Assert.Equal(book.DeviationCount, loaded.DeviationCount);
        Assert.Equal(BookTestData.WriteText(book), BookTestData.WriteText(loaded));
    }

    [Fact]
    public void Search_OnlyMovesSearchesEvenASingleMove()
    {
        Square only = Square.Parse("d3");

        SearchResult result = new SearchEngine(hashBits: 12).Search(Board.Initial, Player.Black, Quick, onlyMoves: only.Bit);

        Assert.Equal(new Move(only), result.Move);
        Assert.Equal(ScoreKind.Heuristic, result.Kind);
    }

    [Fact]
    public void Search_OnlyMovesMustContainALegalMove()
    {
        Assert.Throws<ArgumentException>(() =>
            new SearchEngine(hashBits: 12).Search(Board.Initial, Player.Black, Quick, onlyMoves: Square.Parse("a1").Bit));
    }

    [Fact]
    public void AddGame_RejectsPassOnGameOverAndLeavesBookUnchangedOnLaterIllegalMove()
    {
        OpeningBook book = OpeningBook.CreateEmpty();
        BookLearner learner = Learner(book);
        learner.AddGame(Moves("d3 c5"), GameResult.BlackWins);
        int baselineNodes = book.NodeCount;

        // Invalid later move fails upfront without mutating the book with earlier legal moves.
        List<Move> badLater = [.. Moves("d3 c3 c4"), new Move(Square.Parse("a1"))];
        Assert.Throws<ArgumentException>(() => learner.AddGame(badLater, GameResult.BlackWins));
        Assert.Equal(baselineNodes, book.NodeCount);
        Assert.False(book.Contains(Board.Initial.Play(Player.Black, Square.Parse("d3")).Play(Player.White, Square.Parse("c3")), Player.Black));

        // Game-over board (9-ply wipeout, well within MaxGameDepth): neither side has a legal move, so Move.Pass is illegal.
        List<Move> played = [.. Moves("d3 c3 b3 d2 e1 d6 d7 e3 f4"), Move.Pass];
        Assert.Throws<ArgumentException>(() => learner.AddGame(played, GameResult.BlackWins));
        Assert.Equal(baselineNodes, book.NodeCount);
    }

    // The master book as an older version left it: every position lacks a current deviation.
    private static OpeningBook MasterBookWithoutDeviations()
    {
        OpeningBook book = OpeningBook.Load(BookTestData.BinaryPath);
        foreach (BookLine line in BookTextFormat.Lines(book))
        {
            book.ClearDeviation(line.Board, line.Player);
        }

        Assert.Equal(0, book.DeviationCount);
        return book;
    }

    private static List<Move> LowestMoves(int plies)
    {
        var game = new Game();
        game.Play(Square.Parse("d3"));
        while (game.PlayedMoves.Count() < plies)
        {
            if (game.MustPass)
            {
                game.Pass();
            }
            else
            {
                game.Play(Square.InMask(game.Board.LegalMoves(game.ToMove)).First());
            }
        }

        return game.PlayedMoves.ToList();
    }

    private static List<(Board Board, Player Player)> BookPositions(OpeningBook book, List<Move> game)
    {
        var positions = new List<(Board, Player)>();
        (Board board, Player player) = (OpeningBook.RootBoard, OpeningBook.RootPlayer);
        foreach (Move move in game.Skip(1))
        {
            if (!book.Contains(board, player))
            {
                break;
            }

            positions.Add((board, player));
            (board, player) = OpeningBook.Play(board, player, move);
        }

        return positions;
    }

    // Reports on the searching thread, so the run stops right after the given number of searches.
    private sealed class CancelAfter(int searches, CancellationTokenSource cancel) : IProgress<BookLearningProgress>
    {
        public void Report(BookLearningProgress value)
        {
            if (value.PositionsEvaluated >= searches)
            {
                cancel.Cancel();
            }
        }
    }

    private static BookLearner Learner(OpeningBook book, BookLearningOptions? options = null) =>
        new(book, new SearchEngine(hashBits: 12), Quick, new Random(0), options ?? BookLearningOptions.Default);

    private static List<Move> Moves(string text) => BookTestData.Moves(text);

    private static BookEntry Entry(OpeningBook book, string moves, string move) => BookTestData.Entry(book, moves, move);

    private static (string First, string Second, string Next) Transposition() => BookTestData.Transposition();
}
