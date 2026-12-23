namespace Stello.Engine.Tests;

public class BookTrimmerTests
{
    private const string Header = BookTextFormat.FirstLine + "\n";

    [Fact]
    public void Trim_PrunesPositionsUnreachableWithinHeroAndOppLoss_WhilePreservingSeveredValues()
    {
        // At d3 (White to move): c5 (+100, best), c3 (-50, diff 150), e3 (-500, diff 600).
        // With heroLoss=50, oppLoss=300:
        //   - When Stello plays White, White only takes c5 (diff 0 <= 50), not c3 (150 > 50) or e3 (600 > 50).
        //   - When Stello plays Black, White (opponent) can take c5 or c3 (150 <= 300), NOT e3 (600 > 300).
        //   - So d3e3 is pruned and d3's e3:-500:B converts to a leaf keeping -500 and v5 provenance.
        // Inside d3c5 (Black to move): f6 (-100, best), d6 (-150, diff 50 <= 50).
        // Inside d3c5d6 (White to move): e3 (+150, best), c3 (-687, diff 837 > 300): neither player reaches d3c5d6c3!
        OpeningBook book = BookTestData.ReadText(Header + """
            d3 c5:100:B c3:-50:B e3:-500:B
            d3c3 c4:50:B e6:-706:H:60s:d32:v5
            d3c5 f6:-100:B d6:-150:B
            d3e3 f4:500:H:60s:d32:v5
            d3c3c4 c5:-50:H:60s:d30:v5
            d3c5d6 e3:150:B c3:-687:B
            d3c5f6 f5:100:X:60s:d27:v5
            d3c5d6c3 c4:687:W:60s:d30:v5
            d3c5d6e3 f4:-150:H:60s:d31:v5
            """);

        BookTrimResult result = BookTrimmer.Trim(book, heroLoss: 50, oppLoss: 300, maxPly: 10);
        OpeningBook trimmed = result.Book;

        // Kept positions: d3, d3c3, d3c5, d3c3c4, d3c5d6, d3c5f6, d3c5d6e3 (7 kept; d3e3 and d3c5d6c3 removed).
        Assert.Equal(9, result.PositionsBefore);
        Assert.Equal(7, result.PositionsAfter);
        Assert.Equal(2, result.SeveredEdges);

        Assert.Empty(BookTestData.Replies(trimmed, "d3 e3"));
        Assert.Empty(BookTestData.Replies(trimmed, "d3 c5 d6 c3"));
        Assert.NotEmpty(BookTestData.Replies(trimmed, "d3 c5 d6 e3"));
        Assert.NotEmpty(BookTestData.Replies(trimmed, "d3 c3 c4"));

        // At d3 (all 3 legal moves were originally booked), disallowed e3 is removed from replies and becomes d3's deviation.
        Assert.DoesNotContain(BookTestData.Replies(trimmed, "d3"), r => r.Move.ToString() == "e3");
        Assert.True(trimmed.TryGetDeviation(OpeningBook.RootBoard, OpeningBook.RootPlayer, out BookDeviation d3Dev, out OpeningBook.Symmetry d3Sym));
        Assert.Equal(Square.Parse("e3"), OpeningBook.Transform(d3Dev.Move, d3Sym));
        Assert.Equal(-500, d3Dev.Value);
        Assert.Equal(BookOrigin.Heuristic, d3Dev.Origin);
        Assert.Equal(default, d3Dev.Effort);

        // At d3c5d6 (which had omitted unsearched legal moves and no prior deviation), removing disallowed c3
        // does not synthesize an unsound deviation.
        Assert.DoesNotContain(BookTestData.Replies(trimmed, "d3 c5 d6"), r => r.Move.ToString() == "c3");
        (Board d6Board, Player d6Player) = BookTextFormat.Replay("d3c5d6");
        Assert.False(trimmed.TryGetDeviation(d6Board, d6Player, out _, out _));

        // Minimax values across every remaining position and root d3 are completely unchanged.
        string beforeMinimax = BookTestData.WriteText(trimmed);
        BookMinimax.Run(trimmed);
        Assert.Equal(beforeMinimax, BookTestData.WriteText(trimmed));
        Assert.Equal(100, BookTestData.Entry(trimmed, "d3", "c5").Value);
        Assert.Equal(-50, BookTestData.Entry(trimmed, "d3", "c3").Value);
        Assert.True(BookAnalysis.Consistency(trimmed).IsConsistent);
    }

    [Fact]
    public void Trim_PrunesPositionsBeyondMaxPly_RejectsInheritedDrawWithOmittedReplies()
    {
        // Root d3 is ply 1, d3c5 is ply 2, d3c5f6 is ply 3, d3c5f6f5 is ply 4.
        OpeningBook book = BookTestData.ReadText(Header + """
            d3 c5:0:B
            d3c5 f6:0:B
            d3c5f6 f5:0:B
            d3c5f6f5 e6:0:W:60s:d30:v5
            """);

        BookTrimResult result = BookTrimmer.Trim(book, heroLoss: 100, oppLoss: 300, maxPly: 2);
        OpeningBook trimmed = result.Book;

        // Kept: ply 1 (d3) and ply 2 (d3c5). Pruned: ply 3 (d3c5f6) and ply 4 (d3c5f6f5).
        Assert.Equal(2, trimmed.PositionCount);
        Assert.Equal(1, result.SeveredEdges);

        // A single descendant draw does not prove a draw at f6 when legal replies under d3c5f6 are omitted.
        BookEntry f6 = BookTestData.Entry(trimmed, "d3 c5", "f6");
        Assert.Equal(0, f6.Value);
        Assert.Equal(BookOrigin.Heuristic, f6.Origin);
        Assert.Equal(default, f6.Effort);

        BookMinimax.Run(trimmed);
        Assert.Equal(0, BookTestData.Entry(trimmed, "d3", "c5").Value);
        Assert.True(BookAnalysis.Consistency(trimmed).IsConsistent);
    }

    [Fact]
    public void Trim_PropagatesProvenLossFromSingleOpponentWinningReply_EvenWithOmittedReplies()
    {
        OpeningBook book = BookTestData.ReadText(Header + """
            d3 c5:-32608:B c3:-100:H:60s:d58:v5 e3:32604:X:60s:d58:v5
            d3c5 f6:32608:X:60s:d57:v5
            """);

        // maxPly: 1 with unlimited oppLoss keeps only root d3; c5 is allowed for opponent and severed by maxPly.
        BookTrimResult result = BookTrimmer.Trim(book, heroLoss: 100, oppLoss: null, maxPly: 1);
        OpeningBook trimmed = result.Book;

        Assert.Equal(1, trimmed.PositionCount);
        Assert.Equal(1, result.SeveredEdges);

        // Even with other replies under d3c5 omitted, f6's proven +8 win proves c5 is a WLD loss (<= -8, not Exact).
        BookEntry c5 = BookTestData.Entry(trimmed, "d3", "c5");
        Assert.Equal(-32608, c5.Value);
        Assert.Equal(BookOrigin.WinLossDraw, c5.Origin);
        Assert.Equal(default, c5.Effort);

        // Direct full-depth leaf solve at kept position remains untouched.
        BookEntry e3 = BookTestData.Entry(trimmed, "d3", "e3");
        Assert.Equal(32604, e3.Value);
        Assert.Equal(BookOrigin.Exact, e3.Origin);
        Assert.Equal(new BookEffort(EffortKind.Time, 60_000, 58, 5), e3.Effort);
    }

    [Fact]
    public void Trim_PropagatesExactDrawOrWin_OnlyWhenAllLegalRepliesAreAccountedFor()
    {
        (Board board, Player player) = BookTextFormat.Replay("d3c5");
        List<Square> legal = Square.InMask(board.LegalMoves(player)).ToList();
        Assert.True(legal.Count >= 2);

        OpeningBook BuildBook(Func<int, (short Value, BookOrigin Origin, int Depth)> leafForReply, int takeCount)
        {
            OpeningBook b = OpeningBook.CreateEmpty();
            List<BookEntry> root = b.GetOrAddReplies(OpeningBook.RootBoard, OpeningBook.RootPlayer, out OpeningBook.Symmetry rootSym);
            root.Add(new BookEntry(OpeningBook.Transform(new Move(Square.Parse("c5")), rootSym), 0, BookOrigin.BackedUp));

            List<BookEntry> child = b.GetOrAddReplies(board, player, out OpeningBook.Symmetry childSym);
            for (int i = 0; i < takeCount; i++)
            {
                (short val, BookOrigin origin, int depth) = leafForReply(i);
                child.Add(new BookEntry(
                    OpeningBook.Transform(new Move(legal[i]), childSym),
                    val,
                    origin,
                    new BookEffort(EffortKind.Time, 60_000, depth, 5)));
            }

            BookMinimax.Run(b);
            return b;
        }

        // Case 1: All legal replies at d3c5 are full-depth Exact losses -> c5 is soundly Exact.
        OpeningBook exactWinBook = BuildBook(i => ((short)(-32604 - 2 * i), BookOrigin.Exact, 57), legal.Count);
        BookEntry c5Exact = BookTestData.Entry(BookTrimmer.Trim(exactWinBook, 100, 300, maxPly: 1).Book, "d3", "c5");
        Assert.Equal(32604, c5Exact.Value);
        Assert.Equal(BookOrigin.Exact, c5Exact.Origin);
        Assert.Equal(default, c5Exact.Effort);

        // Case 2: All legal replies are full-depth WLD losses -> c5 is soundly WinLossDraw win.
        OpeningBook wldWinBook = BuildBook(_ => (-32602, BookOrigin.WinLossDraw, 57), legal.Count);
        BookEntry c5Wld = BookTestData.Entry(BookTrimmer.Trim(wldWinBook, 100, 300, maxPly: 1).Book, "d3", "c5");
        Assert.Equal(BookOrigin.WinLossDraw, c5Wld.Origin);
        Assert.True(c5Wld.Value > SearchEngine.WinScore);
        Assert.Equal(default, c5Wld.Effort);

        // Case 3: All legal replies are <= 0 and best is a proven draw -> c5 is soundly Exact 0.
        OpeningBook exactDrawBook = BuildBook(
            i => i == 0 ? ((short)0, BookOrigin.WinLossDraw, 57) : ((short)-32602, BookOrigin.WinLossDraw, 57),
            legal.Count);
        BookEntry c5Draw = BookTestData.Entry(BookTrimmer.Trim(exactDrawBook, 100, 300, maxPly: 1).Book, "d3", "c5");
        Assert.Equal(0, c5Draw.Value);
        Assert.Equal(BookOrigin.Exact, c5Draw.Origin);
        Assert.Equal(default, c5Draw.Effort);

        // Case 4: Omit one legal reply while remaining replies are -32604 Exact -> downgrade to Heuristic (+400), strip proof & effort.
        OpeningBook omittedBook = BuildBook(_ => (-32604, BookOrigin.Exact, 57), legal.Count - 1);
        BookEntry c5Omitted = BookTestData.Entry(BookTrimmer.Trim(omittedBook, 100, 300, maxPly: 1).Book, "d3", "c5");
        Assert.Equal(400, c5Omitted.Value);
        Assert.Equal(BookOrigin.Heuristic, c5Omitted.Origin);
        Assert.Equal(default, c5Omitted.Effort);
    }

    [Fact]
    public void Trim_ForcedPass_PropagatesWhenJustifiedAndRejectsIncompleteSubtrees()
    {
        string[] prefixMoves = TestGames.BlackMustPass.Split(' '); // 8 moves; 7th is a1, 8th is c1.
        string prefixLine = string.Join(' ', prefixMoves[..^1]); // d3..a1 (ply 7)

        OpeningBook BuildPassChain(bool includeSecondPlyAfterPass, short replyValue, BookOrigin replyOrigin, int depthOffset = 0, bool omitPass = false)
        {
            OpeningBook b = OpeningBook.CreateEmpty();
            Board board = Board.Initial;
            Player player = Player.Black;
            for (int i = 0; i < prefixMoves.Length; i++)
            {
                Square sq = Square.Parse(prefixMoves[i]);
                if (i > 0)
                {
                    List<BookEntry> entries = b.GetOrAddReplies(board, player, out OpeningBook.Symmetry sym);
                    entries.Add(new BookEntry(OpeningBook.Transform(new Move(sq), sym), 0, BookOrigin.BackedUp));
                }

                board = board.Play(player, sq);
                player = player.Opponent();
            }

            // Black must pass here (board has 52 empties).
            Assert.True(OpeningBook.IsLegal(board, player, Move.Pass));
            if (omitPass)
            {
                List<BookEntry> emptyReplies = b.GetOrAddReplies(board, player, out _);
                Assert.Empty(emptyReplies);
                return b;
            }

            List<BookEntry> passReplies = b.GetOrAddReplies(board, player, out _);

            if (!includeSecondPlyAfterPass)
            {
                passReplies.Add(new BookEntry(Move.Pass, replyValue, replyOrigin, new BookEffort(EffortKind.Time, 60_000, board.EmptyCount + depthOffset, 5)));
            }
            else
            {
                passReplies.Add(new BookEntry(Move.Pass, (short)-replyValue, BookOrigin.BackedUp));
                (Board afterPass, Player opp) = OpeningBook.Play(board, player, Move.Pass);
                Square whiteReply = Square.InMask(afterPass.LegalMoves(opp)).First();
                List<BookEntry> oppReplies = b.GetOrAddReplies(afterPass, opp, out OpeningBook.Symmetry oppSym);
                oppReplies.Add(new BookEntry(
                    OpeningBook.Transform(new Move(whiteReply), oppSym),
                    replyValue,
                    replyOrigin,
                    new BookEffort(EffortKind.Time, 60_000, afterPass.EmptyCount - 1 + depthOffset, 5)));
            }

            BookMinimax.Run(b);
            return b;
        }

        // Case 1: Only legal move at d3..c1 is forced pass -- recorded as full-depth Exact -> c1 becomes Exact (-value).
        OpeningBook directPassExact = BuildPassChain(false, 32604, BookOrigin.Exact);
        BookEntry c1Exact = BookTestData.Entry(BookTrimmer.Trim(directPassExact, 100, 300, maxPly: 7).Book, prefixLine, "c1");
        Assert.Equal(-32604, c1Exact.Value);
        Assert.Equal(BookOrigin.Exact, c1Exact.Origin);
        Assert.Equal(default, c1Exact.Effort);

        // Case 2: Forced pass leads to White having ONE proven win -> c1 proves White wins (Black loses across pass).
        OpeningBook oppWinBook = BuildPassChain(true, 32602, BookOrigin.WinLossDraw);
        BookEntry c1Win = BookTestData.Entry(BookTrimmer.Trim(oppWinBook, 100, 300, maxPly: 7).Book, prefixLine, "c1");
        Assert.Equal(BookOrigin.WinLossDraw, c1Win.Origin);
        Assert.True(c1Win.Value > SearchEngine.WinScore);
        Assert.Equal(default, c1Win.Effort);

        // Case 3: Forced pass leads to White having ONLY a draw with omitted siblings -> c1 downgraded to Heuristic.
        OpeningBook oppDrawOmitted = BuildPassChain(true, 0, BookOrigin.Exact);
        BookEntry c1Draw = BookTestData.Entry(BookTrimmer.Trim(oppDrawOmitted, 100, 300, maxPly: 7).Book, prefixLine, "c1");
        Assert.Equal(0, c1Draw.Value);
        Assert.Equal(BookOrigin.Heuristic, c1Draw.Origin);
        Assert.Equal(default, c1Draw.Effort);

        // Case 4: Forced pass recorded with shallow inherited depth (d20 < 52) or missing -> c1 downgraded to Heuristic.
        OpeningBook shallowPass = BuildPassChain(false, 32604, BookOrigin.Exact, depthOffset: -32);
        BookEntry c1Shallow = BookTestData.Entry(BookTrimmer.Trim(shallowPass, 100, 300, maxPly: 7).Book, prefixLine, "c1");
        Assert.Equal(-400, c1Shallow.Value);
        Assert.Equal(BookOrigin.Heuristic, c1Shallow.Origin);
        Assert.Equal(default, c1Shallow.Effort);

        OpeningBook missingPass = BuildPassChain(false, 0, BookOrigin.Exact, omitPass: true);
        BookEntry c1Missing = BookTestData.Entry(BookTrimmer.Trim(missingPass, 100, 300, maxPly: 7).Book, prefixLine, "c1");
        Assert.Equal(0, c1Missing.Value);
        Assert.Equal(BookOrigin.Heuristic, c1Missing.Origin);
        Assert.Equal(default, c1Missing.Effort);
    }

    [Fact]
    public void RepairUnsupportedProofs_DowngradesInheritedProofs_AndMasterHasZeroUnsupportedProofs()
    {
        OpeningBook corrupted = BookTestData.ReadText(Header + """
            d3 c5:0:X:60s:d23:v5 c3:-32602:W:60s:d25:v5 e3:32604:X:60s:d59:v5
            """);
        BookRepairResult repair = BookTrimmer.RepairUnsupportedProofs(corrupted);

        Assert.Equal(2, repair.Repaired);
        Assert.Equal(1, repair.RepairedExact);
        Assert.Equal(1, repair.RepairedWinLossDraw);
        Assert.Equal(BookOrigin.Heuristic, BookTestData.Entry(corrupted, "d3", "c5").Origin);
        Assert.Equal(0, BookTestData.Entry(corrupted, "d3", "c5").Value);
        Assert.Equal(default, BookTestData.Entry(corrupted, "d3", "c5").Effort);
        Assert.Equal(BookOrigin.Heuristic, BookTestData.Entry(corrupted, "d3", "c3").Origin);
        Assert.Equal(-200, BookTestData.Entry(corrupted, "d3", "c3").Value);
        Assert.Equal(default, BookTestData.Entry(corrupted, "d3", "c3").Effort);
        Assert.Equal(BookOrigin.Exact, BookTestData.Entry(corrupted, "d3", "e3").Origin);
        Assert.Empty(BookAnalysis.UnsupportedProofs(corrupted));

        Assert.Empty(BookAnalysis.UnsupportedProofs(BookTestData.Master));
    }

    [Fact]
    public void IsAllowed_NormalizesSolvedAndHeuristicScores_WithoutCrossingProvenBoundaries()
    {
        // Crossing -WinScore (heuristic best vs proven WLD loss): hero always rejects; opponent adds ProvenBoundaryPenalty.
        Assert.False(BookTrimmer.IsAllowed(bestRaw: -500, candidateRaw: -32601, maxLoss: 0, isHeroTurn: true));
        Assert.False(BookTrimmer.IsAllowed(bestRaw: -500, candidateRaw: -32601, maxLoss: 300, isHeroTurn: false));
        Assert.True(BookTrimmer.IsAllowed(bestRaw: -500, candidateRaw: -32601, maxLoss: null, isHeroTurn: false));
        Assert.False(BookTrimmer.IsAllowed(bestRaw: 50, candidateRaw: -32602, maxLoss: 300, isHeroTurn: false));
        Assert.False(BookTrimmer.IsAllowed(bestRaw: 50, candidateRaw: -32602, maxLoss: 100, isHeroTurn: true));

        // Exact +8 win (+32608 -> +800) vs Exact +4 win (+32604 -> +400): diff is 400 -> rejected at 100, allowed at 400.
        Assert.False(BookTrimmer.IsAllowed(bestRaw: 32608, candidateRaw: 32604, maxLoss: 100, isHeroTurn: true));
        Assert.True(BookTrimmer.IsAllowed(bestRaw: 32608, candidateRaw: 32604, maxLoss: 400, isHeroTurn: true));

        // Crossing +WinScore (proven win vs heuristic): hero rejects; opponent with finite oppLoss cannot bypass via 0 clamp.
        Assert.False(BookTrimmer.IsAllowed(bestRaw: 32602, candidateRaw: 431, maxLoss: 100, isHeroTurn: true));
        Assert.False(BookTrimmer.IsAllowed(bestRaw: 32601, candidateRaw: 500, maxLoss: 300, isHeroTurn: false));
        Assert.False(BookTrimmer.IsAllowed(bestRaw: 32601, candidateRaw: 500, maxLoss: BookExpander.ProvenBoundaryPenalty - 1, isHeroTurn: false));
        Assert.True(BookTrimmer.IsAllowed(bestRaw: 32601, candidateRaw: 500, maxLoss: BookExpander.ProvenBoundaryPenalty, isHeroTurn: false));
    }

    [Fact]
    public void Trim_MasterBook_ProducesZeroConsistencyWarnings_AndRoundTripsThroughBinaryAndText()
    {
        BookTrimResult result = BookTrimmer.Trim(BookTestData.Master, heroLoss: 100, oppLoss: 300, maxPly: 30);
        OpeningBook trimmed = result.Book;

        Assert.True(result.PositionsAfter < result.PositionsBefore);
        Assert.True(BookAnalysis.Statistics(trimmed).LongestLine <= 31);

        // Zero minimax value changes vs original root and ancestors; consistency & text/binary round-trip pass clean.
        Assert.True(BookAnalysis.Consistency(trimmed).IsConsistent);
        Assert.Equal(BookTestData.Entry(BookTestData.Master, "d3", "c5").Value, BookTestData.Entry(trimmed, "d3", "c5").Value);

        string text = BookTestData.WriteText(trimmed);
        OpeningBook fromText = BookTestData.ReadText(text);
        OpeningBook fromBinary = OpeningBook.Load(new MemoryStream(BookTestData.WriteBinary(trimmed)));
        Assert.Equal(text, BookTestData.WriteText(fromText));
        Assert.Equal(text, BookTestData.WriteText(fromBinary));
    }

    [Fact]
    public void Trim_PreservesExistingDeviationsAndPromotesBestRemovedMove()
    {
        int v = OpeningBook.EngineVersion;
        // Case 1: Position has an existing deviation (~e3:-600) and trim removes a BETTER searched move (c3:-400) -> ~c3 becomes deviation.
        OpeningBook promoteBetter = BookTestData.ReadText(Header + $"d3 c5:100:H:60s:d20:v{v} c3:-400:H:60s:d20:v{v} ~e3:-600:H:60s:d20:v{v}\n");
        OpeningBook trimmedBetter = BookTrimmer.Trim(promoteBetter, heroLoss: 100, oppLoss: 200, maxPly: 10).Book;
        Assert.Single(BookTestData.Replies(trimmedBetter, "d3"));
        Assert.True(trimmedBetter.TryGetDeviation(OpeningBook.RootBoard, OpeningBook.RootPlayer, out BookDeviation dev1, out OpeningBook.Symmetry sym1));
        Assert.Equal(Square.Parse("c3"), OpeningBook.Transform(dev1.Move, sym1));
        Assert.Equal(-400, dev1.Value);
        Assert.Equal(v, dev1.Effort.EngineVersion);

        // Case 2: Existing deviation (~c3:-400) is BETTER than removed move (e3:-600) -> ~c3 survives.
        OpeningBook keepBetter = BookTestData.ReadText(Header + $"d3 c5:100:H:60s:d20:v{v} e3:-600:H:60s:d20:v{v} ~c3:-400:H:60s:d20:v{v}\n");
        OpeningBook trimmedKept = BookTrimmer.Trim(keepBetter, heroLoss: 100, oppLoss: 200, maxPly: 10).Book;
        Assert.Single(BookTestData.Replies(trimmedKept, "d3"));
        Assert.True(trimmedKept.TryGetDeviation(OpeningBook.RootBoard, OpeningBook.RootPlayer, out BookDeviation dev2, out OpeningBook.Symmetry sym2));
        Assert.Equal(Square.Parse("c3"), OpeningBook.Transform(dev2.Move, sym2));
        Assert.Equal(-400, dev2.Value);

        // Case 3: No moves removed -> existing deviation survives unchanged.
        OpeningBook noPrune = BookTestData.ReadText(Header + $"d3 c5:100:H:60s:d20:v{v} ~c3:-400:H:60s:d20:v{v}\n");
        OpeningBook trimmedSame = BookTrimmer.Trim(noPrune, heroLoss: 100, oppLoss: null, maxPly: 10).Book;
        Assert.True(trimmedSame.TryGetDeviation(OpeningBook.RootBoard, OpeningBook.RootPlayer, out BookDeviation dev3, out OpeningBook.Symmetry sym3));
        Assert.Equal(Square.Parse("c3"), OpeningBook.Transform(dev3.Move, sym3));
    }
}
