namespace Stello.Engine.Tests;

public class BookToolingTests
{
    private const string Header = BookTextFormat.FirstLine + "\n";

    [Fact]
    public void BookDeviationCache_ValidatesMaskEffortVersion_RoundTrips_AndAvoidsReSearch()
    {
        (Board board, Player player) = BookTextFormat.Replay("d3");
        (BookKey key, OpeningBook.Symmetry sym) = OpeningBook.Canonical(board, player);
        ulong allLegal = board.LegalMoves(player);
        ulong canonMask = BookDeviationCache.TransformMask(allLegal, sym);

        var cache = new BookDeviationCache();
        var engine = new SearchEngine(hashBits: 10);

        // Cancelled search must never populate the cache.
        using (var cancel = new CancellationTokenSource())
        {
            cancel.Cancel();
            Assert.ThrowsAny<OperationCanceledException>(() =>
                BookDeviationCache.SearchOrGet(engine, board, player, key, sym, allLegal, SearchLimits.FixedDepth(2), cache, cancel.Token));
        }

        Assert.Equal(0, cache.Count);

        // First completed search misses and caches; second call at same or lower effort hits with identical move/value.
        var first = BookDeviationCache.SearchOrGet(
            engine, board, player, key, sym, allLegal, SearchLimits.FixedDepth(3), cache, CancellationToken.None);
        Assert.Equal(1, cache.Misses);
        Assert.Equal(1, cache.Count);

        var second = BookDeviationCache.SearchOrGet(
            engine, board, player, key, sym, allLegal, SearchLimits.FixedDepth(2), cache, CancellationToken.None);
        Assert.Equal(first.Move, second.Move);
        Assert.Equal(first.Value, second.Value);
        Assert.Equal(1, cache.Hits);

        // Higher requested depth or changed unbooked move mask must miss.
        Assert.False(cache.TryGet(key, canonMask, SearchLimits.FixedDepth(4), board.EmptyCount - 1, out _));
        Assert.False(cache.TryGet(key, canonMask ^ Square.Parse("c5").Bit, SearchLimits.FixedDepth(2), board.EmptyCount - 1, out _));

        // Full-depth Exact entries satisfy any higher limit, whereas unsupported shallow Exact misses.
        var exactKey = new BookKey(123, 456, Player.White);
        cache.Set(exactKey, new BookDeviationEntry(0xFF, Square.Parse("c5"), 32604, BookOrigin.Exact, new BookEffort(EffortKind.Time, 60_000, 30, 5)));
        Assert.True(cache.TryGet(exactKey, 0xFF, SearchLimits.TimePerMove(TimeSpan.FromSeconds(120)), 30, out _));
        Assert.False(cache.TryGet(exactKey, 0xFF, SearchLimits.TimePerMove(TimeSpan.FromSeconds(60)), 35, out _));

        // Round-trip through text format.
        using var writer = new StringWriter();
        cache.Write(writer);
        BookDeviationCache reloaded = BookDeviationCache.Read(new StringReader(writer.ToString()));
        Assert.Equal(cache.Count, reloaded.Count);
        Assert.True(reloaded.TryGet(key, canonMask, SearchLimits.FixedDepth(3), board.EmptyCount - 1, out BookDeviationEntry roundTripped));
        Assert.Equal(first.Value, roundTripped.Value);

        // BookCalclib reuses cached results cleanly across rounds (both initial mask and post-add deviation mask).
        OpeningBook calclibBook = BookTestData.ReadText(Header + "d3 e3:-5000:H:2ply:d2:v5\n");
        var calclibCache = new BookDeviationCache();
        new BookCalclib(calclibBook, SearchLimits.FixedDepth(3), threshold: 500, maxPly: 6, maxAdds: 1, workers: 1, hashBits: 10, deviationCache: calclibCache)
            .Run(null, null, 0, CancellationToken.None);
        Assert.Equal(2, calclibCache.Count);
        OpeningBook secondCalclibBook = BookTestData.ReadText(Header + "d3 e3:-5000:H:2ply:d2:v5\n");
        new BookCalclib(secondCalclibBook, SearchLimits.FixedDepth(3), threshold: 500, maxPly: 6, maxAdds: 1, workers: 1, hashBits: 10, deviationCache: calclibCache)
            .Run(null, null, 0, CancellationToken.None);
        Assert.Equal(2, calclibCache.Hits);
    }

    [Fact]
    public void BookFiller_LinksKnownTranspositions_RespectsDryRun_AndVerifiesBeatsBest()
    {
        (string first, string second, string next) = BookTestData.Transposition();
        OpeningBook book = OpeningBook.CreateEmpty();
        var learner = new BookLearner(book, new SearchEngine(hashBits: 10), SearchLimits.FixedDepth(1), new Random(0));
        learner.AddGame(BookTestData.Moves(first + " " + next), GameResult.Draw);

        string[] secondMoves = second.Split(' ');
        string parent2Line = string.Join(' ', secondMoves[..^1]);
        string linkMoveName = secondMoves[^1];
        Game parent2Game = GameRecordFormat.Parse(parent2Line);
        Square otherSquare = Square.InMask(parent2Game.Board.LegalMoves(parent2Game.ToMove))
            .First(s => s.ToString() != linkMoveName);
        learner.AddGame(BookTestData.Moves(parent2Line + " " + otherSquare), GameResult.Draw);

        // Set `first -> next` to -2500 so unlinked transposition `parent2 -> linkMove` evaluates to +2500 (artificially beating best!).
        BookTestData.Entry(book, first, next).Set(-2500, BookOrigin.Heuristic, new BookEffort(EffortKind.Depth, 3, 3, OpeningBook.EngineVersion));
        BookTestData.Entry(book, parent2Line, otherSquare.ToString())
            .Set(150, BookOrigin.Heuristic, new BookEffort(EffortKind.Depth, 3, 3, OpeningBook.EngineVersion));
        BookMinimax.Run(book);

        BookFillResult dry = BookFiller.Fill(book, dryRun: true);
        Assert.Equal(0, dry.Linked);
        Assert.True(dry.BeatBest >= 1);
        Assert.Contains(dry.Links, l => l.Move.ToString() == linkMoveName && l.BeatsBest);

        // Unverified Fill links unconditionally as BackedUp.
        BookFillResult linked = BookFiller.Fill(book);
        Assert.True(linked.Linked >= 1);
        Assert.Equal(BookOrigin.BackedUp, BookTestData.Entry(book, parent2Line, linkMoveName).Origin);
        Assert.Equal(2500, BookTestData.Entry(book, parent2Line, linkMoveName).Value);
        Assert.True(BookAnalysis.Consistency(book).IsConsistent);

        // Verified Fill at depth 3 rejects an artificially inflated link when real depth-3 search prefers incumbent.
        // At d3, e3 is weaker than c5 at depth 4; give e3 a known child whose value is +5000 so backedUp (+5000) beats c5 (193).
        OpeningBook verifyBook = BookTestData.ReadText(Header + """
            d3 c5:193:H:4ply:d4:v5
            d3c5 f6:-193:H:4ply:d4:v5
            """);
        // Add d3e3 via a symmetric second parent c4? Wait: reach d3e3 from d3 e3 then prune? Instead add d3c3c4... -> No,
        // `d3c5` is not reachable from d3e3, so build two-ply transposition: `d3 e3 f4` is reachable only via `d3e3f4`, so reuse `parent2Line`!
        // Measure true depth-4 scores on parent2Game for both `linkMoveName` and `otherSquare`.
        var checkEngine = new SearchEngine(hashBits: 10);
        Square linkSq = Square.Parse(linkMoveName);
        int linkReal = BookSearch.Search(checkEngine, parent2Game.Board, parent2Game.ToMove, linkSq.Bit, SearchLimits.FixedDepth(4), CancellationToken.None).Value;
        int otherReal = BookSearch.Search(checkEngine, parent2Game.Board, parent2Game.ToMove, otherSquare.Bit, SearchLimits.FixedDepth(4), CancellationToken.None).Value;
        if (linkReal != otherReal)
        {
            Square betterSq = linkReal > otherReal ? linkSq : otherSquare;
            Square worseSq = linkReal > otherReal ? otherSquare : linkSq;
            if (worseSq == linkSq)
            {
                OpeningBook rejectBook = BookTestData.ReadText(BookTestData.WriteText(book));
                // Remove linkMoveName from parent2Line cleanly by rebuilding minimal rejectBook:
                OpeningBook cleanReject = OpeningBook.CreateEmpty();
                var cleanLearner = new BookLearner(cleanReject, new SearchEngine(hashBits: 10), SearchLimits.FixedDepth(1), new Random(0));
                cleanLearner.AddGame(BookTestData.Moves(first + " " + next), GameResult.Draw);
                cleanLearner.AddGame(BookTestData.Moves(parent2Line + " " + betterSq), GameResult.Draw);
                BookTestData.Entry(cleanReject, first, next).Set(-5000, BookOrigin.Heuristic, new BookEffort(EffortKind.Depth, 4, 4, OpeningBook.EngineVersion));
                BookTestData.Entry(cleanReject, parent2Line, betterSq.ToString()).Set((short)Math.Max(linkReal, otherReal), BookOrigin.Heuristic, new BookEffort(EffortKind.Depth, 4, 4, OpeningBook.EngineVersion));
                BookMinimax.Run(cleanReject);

                BookFillResult verified = BookFiller.Fill(cleanReject, verifyBeatsLimits: SearchLimits.FixedDepth(4), hashBits: 10);
                Assert.True(verified.VerifiedRejected >= 1);
                Assert.DoesNotContain(BookTestData.Replies(cleanReject, parent2Line), r => r.Move.ToString() == linkMoveName);
            }
        }
    }

    [Fact]
    public void BookPanel_GeneratesUniqueCanonicalLines_AndFamilyDisjointSplits()
    {
        Assert.Equal(["d3"], BookPanel.Generate(1));
        Assert.Equal(["d3c3", "d3c5", "d3e3"], BookPanel.Generate(2));

        List<string> ply4 = BookPanel.Generate(4);
        Assert.Equal(ply4.Count, ply4.Select(l =>
        {
            (Board b, Player p) = BookTextFormat.Replay(l);
            return OpeningBook.Canonical(b, p).Key;
        }).Distinct().Count());

        (List<string> dev, List<string> eval) = BookPanel.SplitByFamily(ply4, familyPly: 2);
        Assert.Equal(ply4.Count, dev.Count + eval.Count);
        HashSet<BookKey> devFamilies = dev.Select(l => OpeningBook.Canonical(BookTextFormat.Replay(l[..4]).Board, BookTextFormat.Replay(l[..4]).Player).Key).ToHashSet();
        HashSet<BookKey> evalFamilies = eval.Select(l => OpeningBook.Canonical(BookTextFormat.Replay(l[..4]).Board, BookTextFormat.Replay(l[..4]).Player).Key).ToHashSet();
        Assert.Empty(devFamilies.Intersect(evalFamilies));

        List<string> sampled = BookPanel.Generate(4, maxStarts: 5, seed: 42);
        Assert.Equal(5, sampled.Count);
        Assert.Equal(sampled, BookPanel.Generate(4, maxStarts: 5, seed: 42));
    }

    [Fact]
    public void BookExitAnalyzer_And_BookExitRepair_DetectDeduplicateAndRepairExits()
    {
        OpeningBook book = BookTestData.ReadText(Header + """
            d3 c5:100:B e3:-500:H:2ply:d2:v5
            d3c5 f6:-100:H:2ply:d2:v5
            """);

        // Game 1 exits via unlisted deviation d3 c5 d6 (normalized d3c5d6).
        // Game 2 uses MainDiagonal symmetry (c4 e3 c6) which maps c4->d3, e3->c5, and d3c5 d6 -> c4e3 f4? Transform d6 cleanly!
        string symC4 = OpeningBook.Transform(Square.Parse("d3"), OpeningBook.Symmetry.MainDiagonal).ToString();
        string symE3 = OpeningBook.Transform(Square.Parse("c5"), OpeningBook.Symmetry.MainDiagonal).ToString();
        string symD6 = OpeningBook.Transform(Square.Parse("d6"), OpeningBook.Symmetry.MainDiagonal).ToString();
        string symE6 = OpeningBook.Transform(Square.Parse("e6"), OpeningBook.Symmetry.MainDiagonal).ToString();

        // Game 3 hits leaf exit d3c5f6 -> f5 (then later doesn't matter; let's also include a 1-move bridge return to d3c5f6 via transposition or test re-entry).
        var games = new List<(string MoveLine, int DiscsBlack)>
        {
            ("d3c5d6f4", 4),
            ($"{symC4}{symE3}{symD6}f4", -2),
            ("d3c5f6f5", 6),
        };

        List<ObservedExit> exits = BookExitAnalyzer.Analyze(book, games);
        ObservedExit devExit = Assert.Single(exits, e => !e.IsLeafExit);
        Assert.Equal("d3c5d6", devExit.Line);
        Assert.Equal(3, devExit.Ply);
        Assert.Equal(2, devExit.Count);

        ObservedExit leafExit = Assert.Single(exits, e => e.IsLeafExit);
        Assert.Equal("d3c5f6", leafExit.Line);
        Assert.Equal(3, leafExit.Ply);
        Assert.Equal(1, leafExit.Count);

        // Verify write/read round-trip.
        using var writer = new StringWriter();
        BookExitAnalyzer.WriteExits(writer, exits);
        List<ObservedExit> reloaded = BookExitAnalyzer.ReadExits(new StringReader(writer.ToString()));
        Assert.Equal(exits.Count, reloaded.Count);
        Assert.Equal(devExit.Line, reloaded[0].Line);
        Assert.Equal(devExit.Count, reloaded[0].Count);

        // Run BookExitRepair and verify book grows consistently.
        var repair = new BookExitRepair(book, exits, SearchLimits.FixedDepth(2), maxSteps: 10, maxPly: 6, threshold: 2000, workers: 1, hashBits: 10);
        ExitRepairResult result = repair.Run(null, null, 0, CancellationToken.None);

        Assert.True(result.AddedPositions >= 1);
        Assert.True(result.AddedMoves >= 1);
        Assert.True(book.Contains(BookTextFormat.Replay("d3c5d6").Board, BookTextFormat.Replay("d3c5d6").Player));
        Assert.True(BookAnalysis.Consistency(book).IsConsistent);

        // Also check symmetric Start-from-e6 does not crash when first exit is a re-entry back to a book node.
        List<ObservedExit> noCrash = BookExitAnalyzer.Analyze(book, [($"{symC4}{symE3}{symE6}", 0)]);
        Assert.NotNull(noCrash);

        // Rejected dev exit (threshold: 0 against much stronger incumbent) must NOT leave an unreachable orphan exit node in book.
        OpeningBook orphanCheckBook = BookTestData.ReadText(Header + "d3 c5:193:H:4ply:d4:v5\n");
        ObservedExit weakDevExit = new(
            OpeningBook.Canonical(BookTextFormat.Replay("d3e3").Board, BookTextFormat.Replay("d3e3").Player).Key,
            "d3e3",
            Ply: 2,
            IsLeafExit: false,
            PlayedMove: new Move(Square.Parse("e3")),
            Count: 10,
            Reentries: 0,
            AvgDiscsForMover: -5);
        ExitRepairResult orphanResult = new BookExitRepair(
            orphanCheckBook, [weakDevExit], SearchLimits.FixedDepth(4), maxSteps: 5, maxPly: 6, threshold: 0, workers: 1, hashBits: 10)
            .Run(null, null, 0, CancellationToken.None);
        Assert.Equal(0, orphanResult.AddedPositions);
        Assert.Equal(0, orphanResult.AddedMoves);
        Assert.False(orphanCheckBook.Contains(BookTextFormat.Replay("d3e3").Board, BookTextFormat.Replay("d3e3").Player));
        Assert.Equal(1, orphanCheckBook.PositionCount);
    }

    [Fact]
    public void BookExpander_UncertaintyPriority_ExpandsHeuristicLeafAheadOfExactLeaf()
    {
        string text = Header + "d3 c5:32604:X:60s:d59:v5 e3:0:H:2ply:d2:v5\n";

        OpeningBook doeBook = BookTestData.ReadText(text);
        var doeSteps = new List<ExpandProgress>();
        new BookExpander(doeBook, SearchLimits.FixedDepth(2), omega: 50, maxPly: 6, maxPositions: 10, maxIterations: 1, workers: 1, hashBits: 10)
            .Run(p => doeSteps.Add(p), null, 0, CancellationToken.None);
        Assert.Equal("d3c5", Assert.Single(doeSteps).Line);

        OpeningBook uncBook = BookTestData.ReadText(text);
        var uncSteps = new List<ExpandProgress>();
        new BookExpander(
            uncBook, SearchLimits.FixedDepth(2), omega: 50, maxPly: 6, maxPositions: 10, maxIterations: 1, workers: 1, hashBits: 10,
            priorityMode: ExpandPriorityMode.Uncertainty)
            .Run(p => uncSteps.Add(p), null, 0, CancellationToken.None);
        Assert.Equal("d3e3", Assert.Single(uncSteps).Line);
    }

    [Fact]
    public void BookMatch_And_BookAnalysis_ReportBookMovesAndExtendedStatistics()
    {
        OpeningBook empty = OpeningBook.CreateEmpty();
        List<string> starts = BookMatch.StartsAtPly(BookTestData.Master, 4).Take(1).ToList();
        var match = new EngineMatch(
            new MatchSide("Book", SearchLimits.FixedDepth(1, useOpeningBook: true), HashBits: 10, BookTestData.Master),
            new MatchSide("NoBook", SearchLimits.FixedDepth(1, useOpeningBook: true), HashBits: 10, empty),
            workers: 1);
        MatchPair pair = Assert.Single(match.Play(starts, null, CancellationToken.None));
        Assert.True(pair.AFirst.BookMovesA > 0 || pair.BFirst.BookMovesA > 0);
        Assert.Equal(0, pair.AFirst.BookMovesB);
        Assert.Equal(0, pair.BFirst.BookMovesB);

        BookStatistics stats = BookAnalysis.Statistics(BookTestData.Master);
        Assert.Equal(10_010, stats.Positions);
        Assert.Equal(0, stats.UnsupportedProofs);
        Assert.Equal(5, stats.DirectExact);
        Assert.Equal(19, stats.DirectWinLossDraw);
        Assert.Equal(0, stats.MissingDeviations);
        Assert.Equal(0, stats.StaleDeviations);
        Assert.Equal(0, stats.BeatingDeviations);
        Assert.Equal(0, stats.UnlinkedKnownChildren);
        Assert.True(stats.IncompletePositions > 0);
        Assert.True(stats.PreferredLeafExits > 0);
    }

    [Fact]
    public void BookAnalysis_And_BookDeviationFiller_DetectAndFixStaleMissingAndBeatingDeviations()
    {
        int v = OpeningBook.EngineVersion;
        OpeningBook book = BookTestData.ReadText(Header + $"""
            d3 c5:100:B ~e3:250:H:2ply:d2:v{v - 1}
            d3c5 f6:-100:H:2ply:d2:v{v}
            """);

        Assert.Single(BookAnalysis.StaleDeviations(book));
        Assert.Single(BookAnalysis.BeatingDeviations(book));
        Assert.Single(BookAnalysis.MissingDeviations(book));

        var filler = new BookDeviationFiller(book, SearchLimits.FixedDepth(2), workers: 2, hashBits: 10);
        DeviationFillResult result = filler.Run(null, null, 0, CancellationToken.None);

        Assert.True(result.Searched >= 1);
        Assert.True(result.Promoted >= 1);
        Assert.Empty(BookAnalysis.StaleDeviations(book));
        Assert.Empty(BookAnalysis.BeatingDeviations(book));
        Assert.Empty(BookAnalysis.MissingDeviations(book));
        Assert.True(BookAnalysis.Consistency(book).IsConsistent);
        Assert.Equal(2, book.PositionCount);
    }

    [Fact]
    public void BookFiller_FindBridgesAndFillBridges_EvaluatesOfflineAndAddsOnlyImprovingBridges()
    {
        // Use BookTestData.Transposition() (`first` and `second` reach the same board G).
        // Add `first + next` (so G is in book) AND `second[..^2]` (the grandparent P along `second`, reachable from d3),
        // omitting `second[^2]` (bridge M) so `P --second[^2]--> M --second[^1]--> G` is a true 1-missing-position bridge!
        (string first, string second, string next) = BookTestData.Transposition();
        string[] secondParts = second.Split(' ');
        string grandparentLine = string.Join(' ', secondParts[..^2]);
        string move1Name = secondParts[^2];

        OpeningBook book = OpeningBook.CreateEmpty();
        var learner = new BookLearner(book, new SearchEngine(hashBits: 10), SearchLimits.FixedDepth(1), new Random(0));
        learner.AddGame(BookTestData.Moves(first + " " + next), GameResult.Draw);

        // Make sure grandparent P is reachable from d3 via a different move than move1Name (so M stays off-book).
        Game gpGame = GameRecordFormat.Parse(grandparentLine);
        Square altSq = Square.InMask(gpGame.Board.LegalMoves(gpGame.ToMove)).First(s => s.ToString() != move1Name);
        learner.AddGame(BookTestData.Moves($"{grandparentLine} {altSq}"), GameResult.Draw);

        // Set grandparent's existing moves low (-5000) and G's reply high (+5000) so bridge M looks promising.
        foreach ((_, BookEntry e) in BookTestData.Replies(book, grandparentLine))
        {
            e.Set(-5000, BookOrigin.Heuristic, new BookEffort(EffortKind.Depth, 2, 2, OpeningBook.EngineVersion));
        }

        BookTestData.Entry(book, first, next)
            .Set(5000, BookOrigin.Heuristic, new BookEffort(EffortKind.Depth, 2, 2, OpeningBook.EngineVersion));
        BookMinimax.Run(book);

        BookBridgeStats diag = BookFiller.FindBridges(book, maxPly: 10);
        Assert.True(diag.TotalBridges >= 1);

        // Dry run must not mutate the book.
        int posBefore = book.PositionCount;
        BookBridgeFillResult dry = BookFiller.FillBridges(book, SearchLimits.FixedDepth(2), maxPly: 10, workers: 1, hashBits: 10, dryRun: true);
        Assert.Equal(0, dry.Evaluated);
        Assert.Equal(posBefore, book.PositionCount);

        // Live FillBridges evaluates promising bridges without breaking consistency.
        BookBridgeFillResult live = BookFiller.FillBridges(book, SearchLimits.FixedDepth(2), maxPly: 10, workers: 1, hashBits: 10, dryRun: false);
        Assert.Equal(live.VerifiedAdded + live.VerifiedRejected, live.Evaluated);
        Assert.True(BookAnalysis.Consistency(book).IsConsistent);
    }

    [Fact]
    public void BookGameReader_ParsesGgfAndTextArchivesAndSkipsNonStandardGames()
    {
        string ggf = """
            (;GM[Othello]PC[GGS/os]TY[8]RE[+4.000]BO[8 ---------------------------O*------*O--------------------------- *]B[D3/0.00/1.00]W[C5/0.10/1.00]B[F6];)
            (;GM[Othello]PC[GGS/os]TY[s8r16]RE[+2.000]BO[8 ---------------------------O*------*O--------------------------- *]B[D3]W[C5];)
            (;GM[Othello]PC[GGS/os]TY[8a]RE[-2.000]BO[8 ---------------------------O*------*O--------------------------- *]B[D3]W[C5];)
            """;
        (List<LearnedGame> ggfGames, int ggfSkipped) = BookGameReader.ParseGgf(ggf, "test.ggf");
        LearnedGame parsedGgf = Assert.Single(ggfGames);
        Assert.Equal(2, ggfSkipped);
        Assert.Equal(GameResult.BlackWins, parsedGgf.Result);
        Assert.Equal(["d3", "c5", "f6"], parsedGgf.Moves.Select(m => m.ToString()));

        string txt = """
            # comment line
            2026-12-20 10:02 .31.0 s8 p1-p2 -4 d3c5f6
            2026-12-20 10:05 .32.0 s8r16 p1-p2 +2 d3c5f6
            d3c5e6 0
            d3 c5 d6 +6
            """;
        (List<LearnedGame> txtGames, int txtSkipped) = BookGameReader.ParseText(txt, "games.txt");
        Assert.Equal(3, txtGames.Count);
        Assert.Equal(1, txtSkipped);
        Assert.Equal(GameResult.WhiteWins, txtGames[0].Result);
        Assert.Equal(GameResult.Draw, txtGames[1].Result);
        Assert.Equal(GameResult.BlackWins, txtGames[2].Result);
    }
}
