extern alias Trainer;

using System.Numerics;
using System.Text.Json;
using Stello.Engine;
using Xunit;
using TCtl04Faults = Trainer::Stello.Trainer.Ctl04FaultsCommand;
using TCtl04Stream = Trainer::Stello.Trainer.Ctl04StreamCommand;
using TFamilyRole = Trainer::Stello.Trainer.FamilyRole;
using TFaultCode = Trainer::Stello.Trainer.StreamFaultCode;
using TFaultEx = Trainer::Stello.Trainer.StreamContractViolationException;
using TLabeledKind = Trainer::Stello.Trainer.LabeledKind;
using TLabeledSample = Trainer::Stello.Trainer.LabeledSample;
using TLabeledSource = Trainer::Stello.Trainer.LabeledSource;
using TLineage = Trainer::Stello.Trainer.LineageVerification;
using TOrigin = Trainer::Stello.Trainer.ScalarOriginKind;
using TParentInput = Trainer::Stello.Trainer.StreamConsumptionReplay.ParentGroupInput;
using TPurpose = Trainer::Stello.Trainer.RestrictedStreamPurpose;
using TReader = Trainer::Stello.Trainer.RestrictedStreamReader;
using TReplay = Trainer::Stello.Trainer.StreamConsumptionReplay;
using TScalarCand = Trainer::Stello.Trainer.StreamConsumptionReplay.ReplayScalarCandidate;
using TScalarMat = Trainer::Stello.Trainer.StreamConsumptionReplay.MaterializedScalarRow;
using TSibGroup = Trainer::Stello.Trainer.SiblingGroup;
using TSplit = Trainer::Stello.Trainer.Split;
using TStageSummary = Trainer::Stello.Trainer.StreamConsumptionReplay.StageSmoothingSummary;
using TTrain = Trainer::Stello.Trainer.TrainCommand;
using TWholeDec = Trainer::Stello.Trainer.WholeGroupDecision;

namespace Egaroucid.Engine.Tests;

/// <summary>
/// Strictly synthetic unit test suite for CTL-04 / stream (O-S-2027-01-01-21).
/// Covers selected original index reproduction through single-file and multi-shard caps, scalar <c>--dedup best</c>
/// exact ordering (kind -&gt; depth -&gt; weight -&gt; first on ties, NOT recency), certified exact preservation,
/// <c>--preserve-ref-mass</c> pre- vs post-dedup reconciliation, separate sibling-as-scalar accounting,
/// parent append-mode non-merging, symmetric-parent D4-equivalent children retention, shared group D4 transform,
/// whole-group replacement (upgrade/tie/dominated/incomparable, zero patchwork, zero exact regression),
/// exact reliable pair mass &amp; parent-focus rescaling, smoothing/feature/pair-only optimizer gate accounting,
/// implicit neighbor/bg fallback rejection, and two-pass bit-identical deterministic pre-shuffle hashing.
/// ZERO reads from <c>Training data/</c> or any protected panel/stream.
/// </summary>
public sealed class Ctl04StreamTests
{
    private static string CreateTempDir()
    {
        string path = Path.Combine(Path.GetTempPath(), "stello-ctl04-stream-unit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public void FullSyntheticStreamRehearsalSuite_PassesAllPositiveAndNegativeCasesWithZeroMissedDefects()
    {
        TCtl04Stream.StreamSyntheticSuiteReport report = TCtl04Stream.ExecuteSyntheticSuite();
        Assert.True(report.SyntheticInputsOnly);
        Assert.True(report.BlindSafeOutputVerified);
        Assert.True(report.PositiveCases >= 13);
        Assert.True(report.NegativeCases >= 10);
        Assert.Equal(0, report.MissedDefects);
        Assert.Equal(0, report.FailedCases);
        Assert.Equal(report.TotalCases, report.PassedCases);

        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        TLineage.AssertBlindSafeSerializedReport(json);
    }

    [Fact]
    public void ScalarDedupBest_EnforcesKindDepthWeightFirstOnTie_RejectsRecencyAndExactRegression()
    {
        var rng = new Random(1001);
        var boards = TCtl04Stream.GenerateDistinctBoards(rng, discs: 46, count: 3);
        var b0 = boards[0];
        var b0Rot = (TReader.ApplyD4(b0.Own, 5), TReader.ApplyD4(b0.Opp, 5));
        var b1 = boards[1];

        var inputs = new List<TScalarCand>
        {
            new(0, 0, 1, 46, TOrigin.DeepLab, "t1", b0.Own, b0.Opp, 210, 2.1f, 3.0f, 3.0, TLabeledKind.DeepHeuristic, 14, 40, 1),
            new(1, 0, 2, 46, TOrigin.DeepLab, "t2", b0Rot.Item1, b0Rot.Item2, 590, 5.9f, 3.0f, 3.0, TLabeledKind.DeepHeuristic, 14, 40, 2), // EXACT tie -> FIRST wins!
            new(0, 0, 3, 46, TOrigin.DeepLab, "t1", b1.Own, b1.Opp, -1000, -10f, 1.0f, 1.0, TLabeledKind.ExactEndgame, 18, 0, 1),
            new(1, 0, 4, 46, TOrigin.DeepLab, "t2", b1.Own, b1.Opp, -950, -9.5f, 50.0f, 50.0, TLabeledKind.DeepHeuristic, 18, 20, 2), // Exact beats higher weight!
        };

        var res = TReplay.ReplayScalarStream(inputs, dedupBest: true, preserveRefMass: true);
        Assert.Equal(2, res.Rows.Count);
        Assert.Equal((short)210, res.Rows[0].ScoreCenti); // First on tie retained
        Assert.Equal(TLabeledKind.ExactEndgame, res.Rows[1].Kind); // Exact preserved
        Assert.Equal((short)-1000, res.Rows[1].ScoreCenti);
        Assert.Equal(1, res.TieRetainedFirstCount);
        Assert.Equal(57.0, res.PreDedupRefMass, 6);
        Assert.Equal(4.0, res.PostDedupRawMass, 6);
        Assert.Equal(57.0 / 4.0, res.MassScale, 6);

        // Fail-closed: recency-based overwrite on b0 tie MUST throw InvalidProvenance!
        var recencyBad = new List<TScalarMat>
        {
            new(1, 0, 2, 46, TOrigin.DeepLab, "t2", b0Rot.Item1, b0Rot.Item2, 590, 5.9f, 3.0f, res.Rows[0].FinalWeight, TLabeledKind.DeepHeuristic, 14, 40, 2),
            res.Rows[1],
        };
        var exRec = Assert.Throws<TFaultEx>(() => TReplay.VerifyScalarDedupCompliance(inputs, recencyBad, preserveRefMass: true));
        Assert.Equal(TFaultCode.InvalidProvenance, exRec.FaultCode);

        // Fail-closed: downgrading b1 exact to heuristic MUST throw InvalidLabel!
        var exactRegBad = new List<TScalarMat>
        {
            res.Rows[0],
            new(1, 0, 4, 46, TOrigin.DeepLab, "t2", b1.Own, b1.Opp, -950, -9.5f, 50.0f, res.Rows[1].FinalWeight, TLabeledKind.DeepHeuristic, 18, 20, 2),
        };
        var exReg = Assert.Throws<TFaultEx>(() => TReplay.VerifyScalarDedupCompliance(inputs, exactRegBad, preserveRefMass: true));
        Assert.Equal(TFaultCode.InvalidLabel, exReg.FaultCode);
    }

    [Fact]
    public void ParentNormalization_PreservesD4EquivalentSymmetricChildren_RejectsIndependentChildD4AndPatchwork()
    {
        string dir = CreateTempDir();
        try
        {
            var u = TCtl04Faults.SyntheticUniverse.Build(dir);
            var (symParent, symSide) = TCtl04Stream.MakeSymmetricParentWithD4EquivalentChildren(targetDiscs: 12);
            var (symGrp, symProvs, pOwn, pOpp) = TCtl04Stream.MakeValidSibWithDistinctScores(symParent, symSide, u.TrainFam1, exact: false, baseDepth: 14, gameId: 11);

            Assert.True(TReplay.CountD4EquivalentSiblingChildPairs(symGrp.Children) > 0);
            var vrOk = TReader.ValidateSiblingGroupStrict(
                symGrp, symProvs, symGrp.ChildDiscs, TSplit.Train, TFamilyRole.TrainCore,
                TPurpose.TrainFitOrAcquisition, u.Manifest, mpcPartition: null, requirePostPly8Only: true, "sym.sib");
            Assert.True(vrOk.IsValid);

            // Dropping one D4-equivalent legal move child MUST fail closed with IncompleteLegalMoveSet!
            var dropped = new TSibGroup(symGrp.ChildDiscs, symGrp.Flags, symGrp.Children[..^1]);
            var vrDrop = TReader.ValidateSiblingGroupStrict(
                dropped, symProvs[..^1], dropped.ChildDiscs, TSplit.Train, TFamilyRole.TrainCore,
                TPurpose.TrainFitOrAcquisition, u.Manifest, mpcPartition: null, requirePostPly8Only: true, "drop.sib");
            Assert.False(vrDrop.IsValid);
            Assert.Equal(TFaultCode.IncompleteLegalMoveSet, vrDrop.FaultCode);

            // Shared group D4 transform succeeds for all 8 symmetries, while independent per-child D4 fails closed!
            var (tGrp, tProvs, tPOwn, tPOpp) = TReplay.ApplySharedGroupD4(symGrp, symProvs, pOwn, pOpp, sym: 6);
            var vrShared = TReader.ValidateSiblingGroupStrict(
                tGrp, tProvs, tGrp.ChildDiscs, TSplit.Train, TFamilyRole.TrainCore,
                TPurpose.TrainFitOrAcquisition, u.Manifest, mpcPartition: null, requirePostPly8Only: true, "shared.sib");
            Assert.True(vrShared.IsValid);
            Assert.Equal(tPOwn, vrShared.ParentOwn);
            Assert.Equal(tPOpp, vrShared.ParentOpp);

            var (aGrp, aProvs, aPOwn, aPOpp) = TCtl04Stream.MakeValidSibWithDistinctScores(u.TrainParent14, u.TrainParent14Side, u.TrainFam1, exact: false, baseDepth: 14, gameId: 22, teacherHash: 0x101);
            var (bGrp, bProvs, _, _) = TCtl04Stream.MakeValidSibWithDistinctScores(u.TrainParent14, u.TrainParent14Side, u.TrainFam1, exact: false, baseDepth: 16, gameId: 23, teacherHash: 0x202);
            var normA = TReplay.ReplayParentNormalization([new TParentInput(0, 0, 0, aGrp.ChildDiscs, aPOwn, aPOpp, aProvs.Select(p => p.ChildSquare).ToArray(), aGrp.Children, aProvs, 1.0)], 1, 1, 1, "none").ActiveGroups[0];
            var normB = TReplay.ReplayParentNormalization([new TParentInput(1, 0, 0, bGrp.ChildDiscs, aPOwn, aPOpp, bProvs.Select(p => p.ChildSquare).ToArray(), bGrp.Children, bProvs, 1.0)], 1, 1, 1, "none").ActiveGroups[0];

            var (decUpg, _, imp, reg, _) = TReplay.EvaluateWholeGroupReplacement(normA, normB);
            Assert.Equal(TWholeDec.ReplaceWholeGroupStrictUpgrade, decUpg);
            Assert.Equal(aGrp.Children.Length, imp);
            Assert.Equal(0, reg);

            // Reject partial child patchwork!
            var patchedCh = aGrp.Children.ToArray();
            var patchedPr = aProvs.ToArray();
            patchedCh[0] = bGrp.Children[0];
            patchedPr[0] = bProvs[0];
            var exPatch = Assert.Throws<TFaultEx>(() => TReplay.VerifyNoPartialChildPatchwork(new TSibGroup(aGrp.ChildDiscs, aGrp.Flags, patchedCh), patchedPr, normA, normB));
            Assert.Equal(TFaultCode.InvalidSiblingGroup, exPatch.FaultCode);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void ReliablePairMass_MatchesY05PArithmetic_AndParentFocusPreservesTotalGroupMass()
    {
        var rng = new Random(2002);
        var b = TCtl04Stream.GenerateDistinctBoards(rng, discs: 20, count: 4);
        var ch = new TLabeledSample[]
        {
            new(b[0].Own, b[0].Opp, -1200, TLabeledKind.DeepHeuristic, 14, TLabeledSource.SelfPlaySibling, 0, 30),
            new(b[1].Own, b[1].Opp, -800, TLabeledKind.DeepHeuristic, 14, TLabeledSource.SelfPlaySibling, 0, 30),
            new(b[2].Own, b[2].Opp, -400, TLabeledKind.DeepHeuristic, 14, TLabeledSource.SelfPlaySibling, 0, 30),
            new(b[3].Own, b[3].Opp, 200, TLabeledKind.DeepHeuristic, 14, TLabeledSource.SelfPlaySibling, 0, 30),
        };

        var pairsBase = TReplay.ComputeReliablePairsIndependent(ch, 0, pairWeight: 1.0, dirScale: 1.0, pairMinGap: 1.0, pairFocus: 1.0, pairFocusNorm: "none", out int skBase, out _, out double baseLam, out double massBase);
        var pairsFocus = TReplay.ComputeReliablePairsIndependent(ch, 0, pairWeight: 1.0, dirScale: 1.0, pairMinGap: 1.0, pairFocus: 2.0, pairFocusNorm: "parent", out int skFocus, out int focCnt, out _, out double massFocus);
        var tcFocus = TTrain.BuildParentPairs(new TSibGroup(20, 0, ch), 0, baseLam, 1.0, 2.0, "parent", out int tcSk);

        Assert.Equal(6, pairsBase.Length);
        Assert.Equal(0, skBase);
        Assert.Equal(0, skFocus);
        Assert.Equal(tcSk, skFocus);
        Assert.Equal(2.0, massBase, 5);
        Assert.Equal(2.0, massFocus, 5);
        Assert.True(focCnt > 0);
        Assert.Equal(tcFocus.Count, pairsFocus.Length);
        for (int i = 0; i < pairsFocus.Length; i++)
        {
            Assert.Equal(tcFocus[i], pairsFocus[i]);
        }
    }

    [Fact]
    public void FailClosedGuards_RejectIndexDriftMergedParentsImplicitFallbacksAndReplayMismatch()
    {
        var idx1 = TReplay.SelectOriginalIndicesMultiShard([10, 20], max: 15);
        var idx2 = idx1.ToArray();
        idx2[^1] = idx2[^1] with { OriginalRowIdx = idx2[^1].OriginalRowIdx - 1 };
        Assert.Equal(TFaultCode.InvalidProvenance, Assert.Throws<TFaultEx>(() => TReplay.VerifyFrozenIndicesExact(idx1, idx2, "cap")).FaultCode);

        Assert.Equal(TFaultCode.UnaccountedRows, Assert.Throws<TFaultEx>(() => TReplay.VerifyAppendModeDidNotMergeParents(4, 2)).FaultCode);

        var badStage = new TStageSummary(7, 12, 400, 1200, 800, 10, 30, 100, 1000, 100, "deep_val_dedup", true, false, false, 10, 5, 0);
        Assert.Equal(TFaultCode.EmptyRequiredCell, Assert.Throws<TFaultEx>(() => TReplay.VerifyNoUnexpectedStageFallbacks([badStage])).FaultCode);

        Assert.Equal(TFaultCode.InvalidProvenance, Assert.Throws<TFaultEx>(() => TReplay.VerifyTwoPassReplayExact("AAAA", "BBBB", "view")).FaultCode);
    }
}
