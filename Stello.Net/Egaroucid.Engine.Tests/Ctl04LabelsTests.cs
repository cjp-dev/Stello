extern alias Trainer;

using System.Numerics;
using System.Text.Json;
using Stello.Engine;
using Xunit;
using TAttestation = Trainer::Stello.Trainer.RestrictedStreamAttestation;
using TAmbigPolicy = Trainer::Stello.Trainer.AmbiguousParentPolicy;
using TBoardKey = Trainer::Stello.Trainer.BoardKey;
using TBuilder = Trainer::Stello.Trainer.CustodianBlindExclusionBuilder;
using TCtl04Faults = Trainer::Stello.Trainer.Ctl04FaultsCommand;
using TCtl04Labels = Trainer::Stello.Trainer.Ctl04LabelsCommand;
using TExclReason = Trainer::Stello.Trainer.ExclusionReason;
using TFamilyRole = Trainer::Stello.Trainer.FamilyRole;
using TFaultCode = Trainer::Stello.Trainer.StreamFaultCode;
using TFaultEx = Trainer::Stello.Trainer.StreamContractViolationException;
using TLabelVer = Trainer::Stello.Trainer.LabelVerification;
using TLabeledData = Trainer::Stello.Trainer.LabeledData;
using TLabeledKind = Trainer::Stello.Trainer.LabeledKind;
using TLabeledSample = Trainer::Stello.Trainer.LabeledSample;
using TLabeledSource = Trainer::Stello.Trainer.LabeledSource;
using TLineage = Trainer::Stello.Trainer.LineageVerification;
using TPurpose = Trainer::Stello.Trainer.RestrictedStreamPurpose;
using TReader = Trainer::Stello.Trainer.RestrictedStreamReader;
using TRejectReason = Trainer::Stello.Trainer.LabeledData.LabelRejectReason;
using TRequiredCell = Trainer::Stello.Trainer.RequiredCellSpec;
using TSentinelPolicy = Trainer::Stello.Trainer.SentinelExactPolicy;
using TShardFormat = Trainer::Stello.Trainer.ShardFormat;
using TSplit = Trainer::Stello.Trainer.Split;

namespace Egaroucid.Engine.Tests;

/// <summary>
/// Strictly synthetic unit test suite for CTL-04 / labels (O-S-2027-01-01-20).
/// Covers <see cref="TLabeledData.FromSearchResult"/> fixes, strict label-replay rules (terminal/pass first,
/// exact solve at cutoff before forced placement, forced-move charge above cutoff, ordinary depth cap max(1, e-9),
/// crossings, sign, units converted once, completion, legal optimal witness, fail-closed rejections),
/// <see cref="TReader"/> sentinel quarantine + direct/pass-continuation scrub + removal of mask=0 parent
/// short-circuit, stateless exhaustive verifier, and oracle pinning/budget fail-closed guards.
/// ZERO reads from <c>Training data/</c> or any protected panel/stream.
/// </summary>
public sealed class Ctl04LabelsTests
{
    private static string CreateTempDir()
    {
        string path = Path.Combine(Path.GetTempPath(), "stello-ctl04-labels-unit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public void FullSyntheticLabelsRehearsalSuite_PassesAllPositiveAndNegativeCasesWithZeroMissedDefects()
    {
        TCtl04Labels.LabelsSyntheticSuiteReport report = TCtl04Labels.ExecuteSyntheticSuite();
        Assert.True(report.SyntheticInputsOnly);
        Assert.True(report.BlindSafeOutputVerified);
        Assert.True(report.PositiveCases >= 10);
        Assert.True(report.NegativeCases >= 9);
        Assert.Equal(0, report.MissedDefects);
        Assert.Equal(0, report.FailedCases);
        Assert.Equal(report.TotalCases, report.PassedCases);

        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        TLineage.AssertBlindSafeSerializedReport(json);
    }

    [Fact]
    public void FromSearchResult_NeverTagsSelectiveWinSentinelWldPlaceholderBookOrMissingDepthAsExactEndgame()
    {
        var mv = new Move(Square.Parse("d3"));

        // Valid Exact (disc margin converted once to centidiscs)
        var (exCenti, exKind) = TLabeledData.FromSearchResult(new SearchResult(mv, -18, ScoreKind.Exact, 20, 100, 50, TimeSpan.Zero));
        Assert.Equal(TLabeledKind.ExactEndgame, exKind);
        Assert.Equal((short)-1800, exCenti);

        // Valid Heuristic (already centidiscs, not rescaled)
        var (hCenti, hKind) = TLabeledData.FromSearchResult(new SearchResult(mv, 412, ScoreKind.Heuristic, 14, 100, 50, TimeSpan.Zero));
        Assert.Equal(TLabeledKind.DeepHeuristic, hKind);
        Assert.Equal((short)412, hCenti);

        // Invalid outputs MUST NEVER become ExactEndgame (or DeepHeuristic) — all map to Bound!
        SearchResult[] forbidden =
        [
            new(mv, TLabeledData.WinScoreSentinel + 20, ScoreKind.Heuristic, 14, 100, 50, TimeSpan.Zero),
            new(mv, -(TLabeledData.WinScoreSentinel + 64), ScoreKind.Heuristic, 12, 100, 50, TimeSpan.Zero),
            new(mv, TLabeledData.WinScoreSentinel - 64, ScoreKind.Heuristic, 10, 100, 50, TimeSpan.Zero),
            new(mv, 32767, ScoreKind.Heuristic, 14, 100, 50, TimeSpan.Zero),
            new(mv, -32767, ScoreKind.Heuristic, 14, 100, 50, TimeSpan.Zero),
            new(mv, 6401, ScoreKind.Heuristic, 14, 100, 50, TimeSpan.Zero),
            new(mv, 1, ScoreKind.WinLossDraw, 20, 100, 50, TimeSpan.Zero),
            new(mv, 0, ScoreKind.WinLossDraw, 20, 100, 50, TimeSpan.Zero),
            new(Move.Pass, 0, ScoreKind.None, 0, 0, 0, TimeSpan.Zero),
            new(mv, 0, ScoreKind.None, 0, 0, 0, TimeSpan.Zero),
            new(mv, 4, ScoreKind.Book, 8, 0, 0, TimeSpan.Zero),
            new(mv, 120, ScoreKind.Heuristic, 0, 10, 5, TimeSpan.Zero),
            new(Move.Pass, 120, ScoreKind.Heuristic, 14, 10, 5, TimeSpan.Zero),
            new(Move.Pass, 10, ScoreKind.Exact, 14, 10, 5, TimeSpan.Zero),
            new(mv, 66, ScoreKind.Exact, 14, 10, 5, TimeSpan.Zero),
            new(mv, 10, ScoreKind.Exact, 0, 10, 5, TimeSpan.Zero),
        ];

        foreach (SearchResult bad in forbidden)
        {
            var (sc, kind) = TLabeledData.FromSearchResult(bad);
            Assert.Equal(TLabeledKind.Bound, kind);
            Assert.NotEqual(TLabeledKind.ExactEndgame, kind);
            Assert.NotEqual(TLabeledKind.DeepHeuristic, kind);
            Assert.Equal((short)0, sc);
        }
    }

    [Fact]
    public void StrictLabelReplay_EnforcesTerminalPassCutoffForcedChargeDepthCapCrossingsWitnessAndRejections()
    {
        // 1. Terminal wipeout & draw without invoking search
        var wipe = TLabeledData.EvaluatePositionStrictDetailed((_, _, _, _) => throw new InvalidOperationException(),
            0x0000_0000_0000_FFFFUL, 0UL, 14, 12, 20);
        Assert.True(wipe.IsAccepted);
        Assert.True(wipe.WasTerminal);
        Assert.Equal(TLabeledKind.ExactEndgame, wipe.Kind);
        Assert.Equal((short)6400, wipe.ScoreCenti);

        // 2. Forced pass is FREE (zero depth charge) and flips sign
        var (fpOwn, fpOpp) = TCtl04Labels.MakeForcedPassNonTerminalBoard(24);
        var fpRes = TLabeledData.EvaluatePositionStrictDetailed((o, p, l, _) =>
        {
            int sq = BitOperations.TrailingZeroCount(Bitboards.LegalMoves(o, p));
            return new SearchResult(new Move(new Square(sq)), 310, ScoreKind.Heuristic, l.Depth, 10, 10, TimeSpan.Zero);
        }, fpOwn, fpOpp, midDepth: 14, lowDiscDepth: 12, exactEmpties: 20);
        Assert.True(fpRes.IsAccepted);
        Assert.True(fpRes.HadForcedPass);
        Assert.Equal(1, fpRes.ForcedPassCount);
        Assert.Equal(0, fpRes.ForcedMoveCount);
        Assert.Equal(14, fpRes.SubmittedDepth);
        Assert.Equal(-1, fpRes.FinalSign);
        Assert.Equal((short)-310, fpRes.ScoreCenti);

        // 3. Exact solve at cutoff BEFORE forced placement
        var (f44Own, f44Opp) = TCtl04Labels.MakeSingleLegalMoveBoard(44);
        int sq44 = BitOperations.TrailingZeroCount(Bitboards.LegalMoves(f44Own, f44Opp));
        var cutRes = TLabeledData.EvaluatePositionStrictDetailed((o, p, l, _) =>
        {
            Assert.Equal(TimeControlMode.Solve, l.Mode);
            Assert.Equal(f44Own, o);
            return new SearchResult(new Move(new Square(sq44)), -10, ScoreKind.Exact, 20, 10, 10, TimeSpan.Zero);
        }, f44Own, f44Opp, midDepth: 16, lowDiscDepth: 12, exactEmpties: 20);
        Assert.True(cutRes.IsAccepted);
        Assert.True(cutRes.SolvedAtCutoffBeforeForced);
        Assert.Equal(0, cutRes.ForcedMoveCount);
        Assert.Equal((short)-1000, cutRes.ScoreCenti);
        Assert.Equal(sq44, cutRes.WitnessSquare);

        // 4. Forced-move charge above cutoff AND crossing into exact
        var (f42Own, f42Opp) = TCtl04Labels.MakeSingleLegalMoveThenMultiMoveBoard(42);
        var charged = TLabeledData.EvaluatePositionStrictDetailed((o, p, l, _) =>
        {
            int sq = BitOperations.TrailingZeroCount(Bitboards.LegalMoves(o, p));
            return new SearchResult(new Move(new Square(sq)), 180, ScoreKind.Heuristic, l.Depth, 10, 10, TimeSpan.Zero);
        }, f42Own, f42Opp, midDepth: 18, lowDiscDepth: 12, exactEmpties: 20);
        Assert.True(charged.IsAccepted);
        Assert.Equal(1, charged.ForcedMoveCount);
        Assert.Equal(13, charged.RequestedDepth);  // min(18, 22-9)
        Assert.Equal(11, charged.SubmittedDepth);  // min(18, 21-9) - 1
        Assert.Equal((short)-180, charged.ScoreCenti);

        var crossed = TLabeledData.EvaluatePositionStrictDetailed((o, p, l, _) =>
        {
            Assert.Equal(TimeControlMode.Solve, l.Mode);
            int sq = BitOperations.TrailingZeroCount(Bitboards.LegalMoves(o, p));
            return new SearchResult(new Move(new Square(sq)), 6, ScoreKind.Exact, 21, 10, 10, TimeSpan.Zero);
        }, f42Own, f42Opp, midDepth: 18, lowDiscDepth: 12, exactEmpties: 21);
        Assert.True(crossed.IsAccepted);
        Assert.True(crossed.CrossedIntoExact);
        Assert.Equal(TLabeledKind.ExactEndgame, crossed.Kind);
        Assert.Equal((short)-600, crossed.ScoreCenti);

        // 5. Cancellation on midgame and exact solve both fail closed as Bound + TimedOut
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var cancRes = TLabeledData.EvaluatePositionStrictDetailed((_, _, _, _) => throw new InvalidOperationException(),
            f42Own, f42Opp, 14, 12, 20, cancellationToken: cts.Token);
        Assert.False(cancRes.IsAccepted);
        Assert.True(cancRes.TimedOut);
        Assert.Equal(TLabeledKind.Bound, cancRes.Kind);
        Assert.Equal(TRejectReason.Cancelled, cancRes.RejectReason);
    }

    [Fact]
    public void RestrictedStreamReader_ExhaustivelyDetectsMask0AmbiguousParents_AndScrubsPassContinuationSibChildren()
    {
        string dir = CreateTempDir();
        try
        {
            var u = TCtl04Faults.SyntheticUniverse.Build(dir);

            // 1. Mask=0 + mask>0 ambiguous parent MUST be detected (no short-circuit!).
            var (ambGrp, ambProvs, childDiscs) = TCtl04Labels.MakeMask0AmbiguousParentSibGroup(u.TrainFam1);
            var vr = TReader.ValidateSiblingGroupStrict(
                ambGrp, ambProvs, childDiscs, TSplit.Train, TFamilyRole.TrainCore,
                TPurpose.TrainFitOrAcquisition, u.Manifest, mpcPartition: null,
                requirePostPly8Only: true, "ambig.sib");
            Assert.False(vr.IsValid);
            Assert.Equal(TFaultCode.AmbiguousParent, vr.FaultCode);
            Assert.True(vr.ValidCandidateCount >= 2);
            Assert.NotNull(vr.CandidateParentOwns);
            Assert.Equal(vr.ValidCandidateCount, vr.CandidateParentOwns!.Length);

            // 2. Sibling child pass-continuation hit scrubbed cleanly while eval/MPC remain protected.
            var (parentB, parentSide, passIdx) = TCtl04Labels.MakeParentWithForcedPassChild(16);
            var (passGrp, passProvs, _, _) = TCtl04Faults.SyntheticUniverse.MakeValidSibGroup(
                parentB, parentSide, u.TrainFam1, TFamilyRole.TrainCore, TSplit.Train, exact: false, gameId: 101, rootId: 101);
            TLabeledSample passChild = passGrp.Children[passIdx];
            var excl = new TBuilder(TPurpose.TrainFitOrAcquisition, u.Manifest)
                .AttestProtectedPanelsAudited()
                .AttestCrossRoleEvalAudited()
                .AddExcludedBoard(TFamilyRole.TestSealed, passChild.Opponent, passChild.Own)
                .Seal("CUST", "EXCL-TEST");

            Assert.True(excl.IsSiblingGroupExcluded(passGrp.ChildDiscs, parentB.Discs(parentSide), parentB.Discs(parentSide.Opponent()), passGrp.Children, out TExclReason reason));
            Assert.Equal(TExclReason.SiblingChildPassContinuationTransposition, reason);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void StatelessExhaustiveVerifier_AndOracleBudgetGuard_BehaveFailClosed()
    {
        Assert.True(TLabelVer.RunStatelessExhaustiveSelfTest(out string summary), summary);

        var guard = new TLabelVer.OracleBudgetGuard(maxEvals: 5);
        guard.Reserve("eg8", isExact: true, count: 3);
        guard.Reserve("edax", isExact: true, count: 2);
        Assert.Equal(5, guard.UsedEvals);
        Assert.Equal(0, guard.RemainingEvals);
        Assert.Throws<InvalidOperationException>(() => guard.Reserve("eg8", isExact: true, count: 1));
    }
}
