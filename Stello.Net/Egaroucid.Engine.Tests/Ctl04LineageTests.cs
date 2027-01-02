extern alias Trainer;

using System.Text.Json;
using Stello.Engine;
using Xunit;
using TBoardKey = Trainer::Stello.Trainer.BoardKey;
using TCtl04Lineage = Trainer::Stello.Trainer.Ctl04LineageCommand;
using TFaultCode = Trainer::Stello.Trainer.StreamFaultCode;
using TFaultEx = Trainer::Stello.Trainer.StreamContractViolationException;
using TLineage = Trainer::Stello.Trainer.LineageVerification;
using TPassState = Trainer::Stello.Trainer.PassState;
using TProv = Trainer::Stello.Trainer.ProvenanceRecord;
using TReader = Trainer::Stello.Trainer.RestrictedStreamReader;
using TWorld = Trainer::Stello.Trainer.Ctl04LineageCommand.SyntheticLineageWorld;

namespace Egaroucid.Engine.Tests;

/// <summary>
/// Strictly synthetic unit tests for CTL-04 / lineage (O-S-2027-01-01-19).
/// Covers placement-8 forced-pass/pre-ply-8 rejection, D4 pass-continuation checks with sign,
/// cross-round/fold/parent/child transposition detection, asymmetric blind exclusion (never dropping eval
/// cases to rescue Train), EOF/field validation, and blind-safe output guards.
/// ZERO reads from <c>Training data/</c> or any protected panel/stream.
/// </summary>
public sealed class Ctl04LineageTests
{
    private static string CreateTempDir()
    {
        string path = Path.Combine(Path.GetTempPath(), "stello-ctl04-lineage-unit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public void FullSyntheticLineageRehearsalSuite_PassesAllPositiveAndNegativeCasesWithZeroMissedDefects()
    {
        TCtl04Lineage.LineageSyntheticSuiteReport report = TCtl04Lineage.ExecuteSyntheticSuite();
        Assert.True(report.SyntheticInputsOnly);
        Assert.True(report.BlindSafeOutputVerified);
        Assert.True(report.PositiveCases >= 6);
        Assert.True(report.NegativeCases >= 14);
        Assert.Equal(0, report.MissedDefects);
        Assert.Equal(0, report.FailedCases);
        Assert.Equal(report.TotalCases, report.PassedCases);
    }

    [Fact]
    public void Placement8Recovery_RejectsShortAndPrePly8Substitutes_AndCapturesBeforeForcedPassOrAugmentation()
    {
        string dir = CreateTempDir();
        try
        {
            TWorld w = TWorld.Build(dir);

            // Reject empty, odd-length, and short (<8 placement) transcripts — NEVER accept a short fallback substitute.
            foreach (string bad in (string[])["", "f5", "f5d6c3", w.TrainGame1Transcript[..12], w.TrainGame1Transcript[..14]])
            {
                var r = TLineage.RecoverPlacement8FamilyStrict(bad);
                Assert.False(r.Success);
                Assert.Equal(TFaultCode.PrePly8Rejected, r.FaultCode);
            }

            // Reject pre-ply-8 board capture (D < 12).
            TFaultEx ex = Assert.Throws<TFaultEx>(() =>
                TLineage.CapturePlacement8BeforePass(Board.Initial.Discs(Player.Black), Board.Initial.Discs(Player.White)));
            Assert.Equal(TFaultCode.PrePly8Rejected, ex.FaultCode);

            // Forced pass immediately after placement 8: pre-pass (own, opp) family differs from post-pass (opp, own)!
            (ulong own12, ulong opp12) = TWorld.Make12DiscForcedPassBoard();
            var (preKey, forcedPass, postKey) = TLineage.CapturePlacement8BeforePass(own12, opp12);
            Assert.True(forcedPass);
            Assert.NotEqual(preKey, postKey);
            Assert.Equal(TBoardKey.Of(own12, opp12), preKey);
            Assert.Equal(TBoardKey.Of(opp12, own12), postKey);

            // D4 augmentation invariance: all 4 initial-board-stabilizing transcript symmetries + all 8 board symmetries
            // yield the identical lexicographic D4 placement-8 FamilyKey.
            var baseRec = TLineage.RecoverPlacement8FamilyStrict(w.ForcedPassGameTranscript, requireGameOver: true);
            Assert.True(baseRec.Success);
            Assert.True(baseRec.TotalForcedPassesInTranscript > 0);
            foreach (int sym in TLineage.InitialBoardStabilizerSymmetries)
            {
                string aug = TLineage.ApplyD4ToTranscript(w.ForcedPassGameTranscript, sym);
                var augRec = TLineage.RecoverPlacement8FamilyStrict(aug, requireGameOver: true);
                Assert.True(augRec.Success);
                Assert.Equal(baseRec.FamilyKey, augRec.FamilyKey);
            }

            // Reconcile stored forced-pass v0002 row + sidecar and verify tampering fails closed.
            var goodReplay = TLineage.VerifyV0002TranscriptRowStrict(
                w.ForcedPassGameTranscript, 1, 2, 8, 10_000_000, w.ForcedPassRowDiscs,
                w.ForcedPassSample, w.ForcedPassProv, w.Manifest, w.ExpectedConvertConfigHash);
            Assert.True(goodReplay.Success);
            Assert.True(goodReplay.HadForcedPassAtRow);
            Assert.True(goodReplay.AllInitialD4TranscriptSymmetriesMatched);

            TProv badFamProv = w.ForcedPassProv with { FamMinOwn = w.TrainFam1.MinOwn, FamMinOpp = w.TrainFam1.MinOpp };
            var badReplay = TLineage.VerifyV0002TranscriptRowStrict(
                w.ForcedPassGameTranscript, 1, 2, 8, 10_000_000, w.ForcedPassRowDiscs,
                w.ForcedPassSample, badFamProv, w.Manifest, w.ExpectedConvertConfigHash);
            Assert.False(badReplay.Success);
            Assert.Equal(TFaultCode.InvalidProvenance, badReplay.FaultCode);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void PassContinuationChecks_NeverSwapNonPassSides_AndValidateSignOnTruePasses()
    {
        string dir = CreateTempDir();
        try
        {
            TWorld w = TWorld.Build(dir);

            // Non-pass board (both sides have legal moves): NEVER swap sides!
            (ulong nOwn, ulong nOpp) = w.NonPassMidBoard;
            Assert.Equal(TPassState.BothHaveMoves, TLineage.ClassifyPassState(nOwn, nOpp));
            Assert.False(TLineage.TryGetPassContinuationPartner(nOwn, nOpp, out _, out _));

            // One-sided pass board (OwnMustPass <-> PostPassReceiver under arbitrary D4 symmetry).
            (ulong pOwn, ulong pOpp) = w.OneSidedPassBoard;
            Assert.True(TLineage.TryGetPassContinuationPartner(pOwn, pOpp, out TBoardKey partnerA, out TPassState stateA));
            Assert.Equal(TPassState.OwnMustPass, stateA);

            for (int sym = 0; sym < 8; sym++)
            {
                ulong rOwn = TReader.ApplyD4(pOpp, sym);
                ulong rOpp = TReader.ApplyD4(pOwn, sym);
                Assert.True(TLineage.TryGetPassContinuationPartner(rOwn, rOpp, out TBoardKey partnerB, out TPassState stateB));
                Assert.Equal(TPassState.PostPassReceiver, stateB);
                Assert.Equal(TBoardKey.Of(rOwn, rOpp), partnerA);
                Assert.Equal(TBoardKey.Of(pOwn, pOpp), partnerB);
            }

            // Sign check: exact score across pass continuation MUST negate.
            Assert.True(TLineage.PassContinuationExactScoresAgree(-1800, 1800));
            Assert.True(TLineage.PassContinuationExactScoresAgree(0, 0));
            Assert.False(TLineage.PassContinuationExactScoresAgree(1800, 1800));
            Assert.False(TLineage.PassContinuationExactScoresAgree(-1800, -1800));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void MultiAxisAudit_DetectsCrossRoleRoundFoldParentChildPassTranspositions_WithoutDroppingEvalCases()
    {
        string dir = CreateTempDir();
        try
        {
            TWorld w = TWorld.Build(dir);
            var rep = TLineage.RunFullLineageAudit(
                w.ManifestsDir, w.BgDir, [w.DeepDir1, w.DeepDir2], w.RawDir,
                v0002PerDiscTrain: 10, v0002PerDiscOtherPermitted: 10, v0002ForcedPassCap: 50, workers: 2,
                requireCompleteManifest: false);

            Assert.Empty(rep.Errors);
            Assert.True(rep.AsymmetricExclusionVerified);
            Assert.Equal(rep.TotalShardsExpected, rep.TotalShardsFound);
            Assert.Equal(rep.TotalShardsFound, rep.TotalShardsChecked);
            Assert.Equal(0, rep.TotalFieldErrors);
            Assert.Equal(0, rep.TotalRoleManifestErrors);
            Assert.Equal(0, rep.TotalTeacherHashErrors);
            Assert.Equal(0, rep.TotalSideErrors);
            Assert.Equal(0, rep.TotalShardGameRootErrors);
            Assert.Equal(0, rep.TotalSibCorruptGroups);
            Assert.Equal(0, rep.TotalGenuineExactDirectConflicts);
            Assert.Equal(0, rep.TotalGenuineExactPassContSignConflicts);
            Assert.True(rep.V0002TranscriptAudit.TotalVerified > 0);
            Assert.Equal(0, rep.V0002TranscriptAudit.TotalFailed);

            // Cross-role, cross-round, cross-fold, sibling parent, sibling child, and pass-continuation checks:
            Assert.True(rep.Transpositions.CrossRoleDirectD4.GetValueOrDefault("deep_train_lab_vs_val_early_stop_bg") >= 1);
            Assert.True(rep.Transpositions.CrossRoleDirectD4.GetValueOrDefault("deep_train_sib_parent_vs_val_dev_exact_bg") >= 1);
            Assert.True(rep.Transpositions.CrossRoleDirectD4.GetValueOrDefault("deep_train_sib_child_vs_prot_panel_child1") >= 1);
            Assert.True(rep.Transpositions.CrossRoleDirectD4.GetValueOrDefault("deep_train_sib_child_vs_val_early_stop_deep") >= 1);
            Assert.True(rep.Transpositions.CrossRolePassContinuation.GetValueOrDefault("deep_train_lab_vs_val_early_stop_bg") >= 1);
            Assert.True(rep.Transpositions.CrossRoundPairwiseTrainUniqueBoards.Values.Sum() >= 1);
            Assert.True(rep.Transpositions.CrossRoundPairwiseTrainSibParents.Values.Sum() >= 1);
            Assert.True(rep.Transpositions.CrossFold2ParityTrain.GetValueOrDefault("train_all_unique_boards_crossing_2fold") >= 1);
            Assert.True(rep.Transpositions.PassContinuationSignChecks.GetValueOrDefault("genuine_exact_pass_sign_agreed") >= 1);

            // Asymmetric blind exclusion: NEVER drop evaluation cases to rescue Train; drop whole Train sibling groups!
            var tr = Assert.Single(rep.PerRoleDigests, d => d.RoleName == "TRAIN_CORE");
            var valEs = Assert.Single(rep.PerRoleDigests, d => d.RoleName == "VAL_EARLY_STOP");
            var valDevEx = Assert.Single(rep.PerRoleDigests, d => d.RoleName == "VAL_DEV_EXACT");
            var valDevPlay = Assert.Single(rep.PerRoleDigests, d => d.RoleName == "VAL_DEV_PLAY");
            var mpcExp = Assert.Single(rep.PerRoleDigests, d => d.RoleName == "MPC_EXPOSED");

            Assert.Equal(0, valEs.RowsDroppedForLowerTierTrain);
            Assert.Equal(0, valDevEx.RowsDroppedForLowerTierTrain);
            Assert.Equal(0, valDevPlay.RowsDroppedForLowerTierTrain);
            Assert.Equal(0, mpcExp.RowsDroppedForLowerTierTrain);
            Assert.Equal(0, valEs.RowsExcludedTotal); // clean ValEs has 0 higher-tier overlaps
            Assert.Equal(0, tr.ResidualHigherTierOverlapsPostExclusion);
            Assert.Equal(2, tr.SibGroupsExcludedByParent); // sg1 (valDevEx) + sg2 (protStart)
            Assert.Equal(2, tr.SibGroupsExcludedByChild);  // sg2 (protChild1) + sg3 (val21)
            Assert.Equal(3, tr.SibGroupsExcludedTotal);    // sg1, sg2, sg3 excluded; sg0 + sgR2 accepted!
            Assert.Equal(2, tr.SibGroupsAcceptedPostExclusion);

            // Blind-safe output check (zero private paths).
            string json = JsonSerializer.Serialize(rep, new JsonSerializerOptions { WriteIndented = true });
            TLineage.AssertBlindSafeSerializedReport(json);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
