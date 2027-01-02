extern alias Trainer;

using System.Numerics;
using Stello.Engine;
using Xunit;
using TAttestation = Trainer::Stello.Trainer.RestrictedStreamAttestation;
using TAttestedExcl = Trainer::Stello.Trainer.AttestedBlindExclusionService;
using TBoardKey = Trainer::Stello.Trainer.BoardKey;
using TBuilder = Trainer::Stello.Trainer.CustodianBlindExclusionBuilder;
using TCtl04 = Trainer::Stello.Trainer.Ctl04FaultsCommand;
using TExclReason = Trainer::Stello.Trainer.ExclusionReason;
using TFamilyRole = Trainer::Stello.Trainer.FamilyRole;
using TFaultCode = Trainer::Stello.Trainer.StreamFaultCode;
using TFaultEx = Trainer::Stello.Trainer.StreamContractViolationException;
using TLabeledData = Trainer::Stello.Trainer.LabeledData;
using TLabeledKind = Trainer::Stello.Trainer.LabeledKind;
using TLabeledSample = Trainer::Stello.Trainer.LabeledSample;
using TLabeledSource = Trainer::Stello.Trainer.LabeledSource;
using TMpcPart = Trainer::Stello.Trainer.MpcExposedPartition;
using TOptions = Trainer::Stello.BookTool.Options;
using TPolicy = Trainer::Stello.Trainer.RestrictedReaderPolicy;
using TProv = Trainer::Stello.Trainer.ProvenanceRecord;
using TPurpose = Trainer::Stello.Trainer.RestrictedStreamPurpose;
using TReader = Trainer::Stello.Trainer.RestrictedStreamReader;
using TRegret = Trainer::Stello.Trainer.RegretCommand;
using TRequiredCell = Trainer::Stello.Trainer.RequiredCellSpec;
using TSample = Trainer::Stello.Trainer.Sample;
using TSentinelPolicy = Trainer::Stello.Trainer.SentinelExactPolicy;
using TShardFormat = Trainer::Stello.Trainer.ShardFormat;
using TSiblingGroup = Trainer::Stello.Trainer.SiblingGroup;
using TSplit = Trainer::Stello.Trainer.Split;
using TTrainingData = Trainer::Stello.Trainer.TrainingData;
using TUniverse = Trainer::Stello.Trainer.Ctl04FaultsCommand.SyntheticUniverse;

namespace Egaroucid.Engine.Tests;

/// <summary>
/// Synthetic fail-closed unit test suite for CTL-04 / faults (O-S-2027-01-01-17).
/// Exercises strictly synthetic temporary inputs with ZERO Training data/ or protected-stream access.
/// </summary>
public sealed class Ctl04FaultsTests
{
    private static string CreateTempDir()
    {
        string path = Path.Combine(Path.GetTempPath(), "stello-ctl04-unit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static TFaultEx AssertFault(TFaultCode expected, Action action)
    {
        TFaultEx ex = Assert.Throws<TFaultEx>(action);
        Assert.Equal(expected, ex.FaultCode);
        return ex;
    }

    [Fact]
    public void FullSyntheticRehearsalSuite_PassesAllPositiveAndNegativeCasesWithZeroMissedDefects()
    {
        TCtl04.FaultSuiteReport report = TCtl04.ExecuteSyntheticSuite();
        Assert.True(report.SyntheticInputsOnly);
        Assert.True(report.PositiveCases >= 9);
        Assert.True(report.NegativeCases >= 60);
        Assert.Equal(0, report.MissedDefects);
        Assert.Equal(0, report.FailedCases);
        Assert.Equal(report.TotalCases, report.PassedCases);
    }

    [Fact]
    public void StrictRoleSeparation_EnforcesSingleRolePerPurposeAndRejectsProtectedOrMixed()
    {
        // All 6 authorized single-purpose bindings pass.
        Assert.Equal(TFamilyRole.TrainCore, TPolicy.ValidateRoleRequest(TPurpose.TrainFitOrAcquisition, [TFamilyRole.TrainCore]));
        Assert.Equal(TFamilyRole.ValEarlyStop, TPolicy.ValidateRoleRequest(TPurpose.EarlyStopping, [TFamilyRole.ValEarlyStop]));
        Assert.Equal(TFamilyRole.ValDevExact, TPolicy.ValidateRoleRequest(TPurpose.ExposedDevExactDecision, [TFamilyRole.ValDevExact]));
        Assert.Equal(TFamilyRole.ValDevPlay, TPolicy.ValidateRoleRequest(TPurpose.ExposedDevPlayDecision, [TFamilyRole.ValDevPlay]));
        Assert.Equal(TFamilyRole.MpcExposed, TPolicy.ValidateRoleRequest(TPurpose.MpcExposedFit, [TFamilyRole.MpcExposed]));
        Assert.Equal(TFamilyRole.MpcExposed, TPolicy.ValidateRoleRequest(TPurpose.MpcExposedAudit, [TFamilyRole.MpcExposed]));

        // Protected roles rejected on every purpose.
        TFamilyRole[] protectedRoles =
        [
            TFamilyRole.TestSealed,
            TFamilyRole.ResSp05Pilot,
            TFamilyRole.ResSp05Primary,
            TFamilyRole.ResSp05Check,
            TFamilyRole.ResSp05Quality,
            TFamilyRole.ResSp06Primary,
            TFamilyRole.Res05bPrimary,
            TFamilyRole.MpcSp05Confirm,
            TFamilyRole.MpcSp06Confirm,
            TFamilyRole.Mpc05bConfirm,
            TFamilyRole.TrainExclBook,
            TFamilyRole.ValExclBook,
        ];
        foreach (TFamilyRole pr in protectedRoles)
        {
            AssertFault(TFaultCode.ProtectedRoleRequested, () =>
                TPolicy.ValidateRoleRequest(TPurpose.TrainFitOrAcquisition, [pr]));
        }

        // Mixed roles and empty/implicit role lists rejected.
        AssertFault(TFaultCode.MixedOrImplicitReaderRejected, () =>
            TPolicy.ValidateRoleRequest(TPurpose.TrainFitOrAcquisition, []));
        AssertFault(TFaultCode.MixedOrImplicitReaderRejected, () =>
            TPolicy.ValidateRoleRequest(TPurpose.TrainFitOrAcquisition, null));
        AssertFault(TFaultCode.MixedOrImplicitReaderRejected, () =>
            TPolicy.ValidateRoleRequest(TPurpose.TrainFitOrAcquisition, [TFamilyRole.TrainCore, TFamilyRole.ValEarlyStop]));
        AssertFault(TFaultCode.MixedOrImplicitReaderRejected, () =>
            TPolicy.ValidateRoleRequest(TPurpose.ExposedDevExactDecision, [TFamilyRole.ValDevExact, TFamilyRole.ValDevPlay]));

        // Cross-purpose role misuse rejected.
        AssertFault(TFaultCode.WrongRole, () =>
            TPolicy.ValidateRoleRequest(TPurpose.TrainFitOrAcquisition, [TFamilyRole.ValEarlyStop]));
        AssertFault(TFaultCode.WrongRole, () =>
            TPolicy.ValidateRoleRequest(TPurpose.EarlyStopping, [TFamilyRole.TrainCore]));
        AssertFault(TFaultCode.WrongRole, () =>
            TPolicy.ValidateRoleRequest(TPurpose.ExposedDevExactDecision, [TFamilyRole.ValDevPlay]));
        AssertFault(TFaultCode.WrongRole, () =>
            TPolicy.ValidateRoleRequest(TPurpose.MpcExposedAudit, [TFamilyRole.TrainCore]));
    }

    [Fact]
    public void MixedOrImplicitCommandsAndExclusionRemoval_AreRejectedFailClosed()
    {
        AssertFault(TFaultCode.MixedOrImplicitReaderRejected, () =>
            TPolicy.ValidateCommandAccess("report", TOptions.Parse(["--model", "a.bin"])));
        AssertFault(TFaultCode.ProtectedRoleRequested, () =>
            TPolicy.ValidateCommandAccess("regret-set-v6", TOptions.Parse([])));
        AssertFault(TFaultCode.MixedOrImplicitReaderRejected, () =>
            TPolicy.ValidateCommandAccess("eval-regret", TOptions.Parse(["--model", "a.bin"])));
        AssertFault(TFaultCode.ProtectedRoleRequested, () =>
            TPolicy.ValidateCommandAccess("eval-regret", TOptions.Parse(["--model", "a.bin", "--lab-test", "dir"])));
        AssertFault(TFaultCode.ProtectedRoleRequested, () =>
            TPolicy.ValidateCommandAccess("eval-regret", TOptions.Parse(["--model", "a.bin", "--regret-sib", "test-regret-v6.sib"])));
        AssertFault(TFaultCode.UnprovedCsvRejected, () =>
            TPolicy.ValidateCommandAccess("mpc", TOptions.Parse(["--fit", "some.csv"])));
        AssertFault(TFaultCode.UnprovedCsvRejected, () =>
            TPolicy.ValidateCommandAccess("mpc-end", TOptions.Parse(["--fit", "some-end.csv"])));
        AssertFault(TFaultCode.ProtectedRoleRequested, () =>
            TPolicy.ValidateCommandAccess("mpc", TOptions.Parse(["--split", "test", "--family-manifest", "m.tsv", "--allowed-roles", "MPC_EXPOSED"])));
        AssertFault(TFaultCode.MixedOrImplicitReaderRejected, () =>
            TPolicy.ValidateCommandAccess("mpc", TOptions.Parse(["--split", "mpc", "--family-manifest", "m.tsv"])));
        AssertFault(TFaultCode.ProtectedRoleRequested, () =>
            TPolicy.ValidateCommandAccess("mpc", TOptions.Parse(["--split", "mpc", "--family-manifest", "m.tsv", "--allowed-roles", "MPC_EXPOSED,MPC_SP05_CONFIRM"])));
        AssertFault(TFaultCode.ExclusionsDisabledOrMissing, () =>
            TPolicy.ValidateCommandAccess("train", TOptions.Parse(["--data", "d", "--exclude-splits", "off"])));
        AssertFault(TFaultCode.ExclusionsDisabledOrMissing, () =>
            TPolicy.ValidateCommandAccess("train", TOptions.Parse(["--data", "d", "--disable-exclusions", "on"])));
        AssertFault(TFaultCode.ExclusionsDisabledOrMissing, () =>
            TPolicy.ValidateCommandAccess("train", TOptions.Parse(["--data", "d"])));
        AssertFault(TFaultCode.MixedOrImplicitReaderRejected, () =>
            TPolicy.ValidateCommandAccess("train", TOptions.Parse(["--exclude-boards", "b.txt"])));
        AssertFault(TFaultCode.ProtectedRoleRequested, () =>
            TPolicy.ValidateCommandAccess("relabel-a1", TOptions.Parse(["--data", "d", "--family-manifest", "m.tsv", "--test-per-discs", "10"])));

        // Hardened RegretCommand.Run itself refuses implicit defaults (no silent Training data/ fallback).
        string dir = CreateTempDir();
        try
        {
            string fakeModel = Path.Combine(dir, "fake.bin");
            File.WriteAllBytes(fakeModel, [0]);
            Assert.Throws<ArgumentException>(() => TRegret.Run(TOptions.Parse(["--model", fakeModel])));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void SiblingGroupReadAll_FailsClosedOnOneTwoThreeTrailingBytesAndZeroCount()
    {
        string dir = CreateTempDir();
        try
        {
            Board b = Board.Initial;
            var fam = TBoardKey.Of(b.Black, b.White);
            var (grp, _, _, _) = TUniverse.MakeValidSibGroup(b, Player.Black, fam, TFamilyRole.TrainCore, TSplit.Train, exact: false);
            string basePath = Path.Combine(dir, "base.sib");
            TSiblingGroup.WriteAll(basePath, [grp]);
            byte[] validBytes = File.ReadAllBytes(basePath);

            // Clean file reads cleanly.
            Assert.Single(TSiblingGroup.ReadAll(basePath));

            // 1, 2, and 3 trailing garbage bytes MUST throw InvalidDataException.
            foreach (int trail in new[] { 1, 2, 3 })
            {
                string badPath = Path.Combine(dir, $"trail-{trail}.sib");
                byte[] bad = new byte[validBytes.Length + trail];
                Buffer.BlockCopy(validBytes, 0, bad, 0, validBytes.Length);
                for (int k = 0; k < trail; k++) bad[validBytes.Length + k] = (byte)(0xA0 + k);
                File.WriteAllBytes(badPath, bad);
                Assert.Throws<InvalidDataException>(() => TSiblingGroup.ReadAll(badPath));
            }

            // Zero-count group header MUST throw InvalidDataException.
            string zeroPath = Path.Combine(dir, "zero.sib");
            File.WriteAllBytes(zeroPath, [0, 5, 0, 0]);
            Assert.Throws<InvalidDataException>(() => TSiblingGroup.ReadAll(zeroPath));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void BlindExclusionService_IsAsymmetricBlindAndEnforcesDisjointMpcAndNonRemoval()
    {
        string dir = CreateTempDir();
        try
        {
            TUniverse u = TUniverse.Build(dir);

            // 1. Disjoint MPC_EXPOSED fit vs audit works cleanly and rejects cross-half leakage.
            var fitRes = u.ReadCleanMpcHalf(TPurpose.MpcExposedFit);
            var auditRes = u.ReadCleanMpcHalf(TPurpose.MpcExposedAudit);
            Assert.Equal(1, fitRes.TotalRowsAccepted);
            Assert.Equal(1, auditRes.TotalRowsAccepted);
            Assert.NotEqual(fitRes.PreShuffleViewSha256Hex, auditRes.PreShuffleViewSha256Hex);

            AssertFault(TFaultCode.DisjointPartitionViolation, () => u.RunMpcAuditRowInMpcFit());
            AssertFault(TFaultCode.WrongRole, () => u.RunMpcConfirmRowInMpcFit());

            // 2. Evaluation purposes NEVER drop evaluation cases to rescue Train.
            AssertFault(TFaultCode.WrongRole, () =>
                new TBuilder(TPurpose.EarlyStopping, u.Manifest)
                    .AddExcludedBoard(TFamilyRole.TrainCore, u.TrainBoard14Own, u.TrainBoard14Opp));
            AssertFault(TFaultCode.WrongRole, () =>
                new TBuilder(TPurpose.ExposedDevExactDecision, u.Manifest)
                    .AddExcludedBoard(TFamilyRole.TrainCore, u.TrainBoard14Own, u.TrainBoard14Opp));
            AssertFault(TFaultCode.WrongRole, () =>
                new TBuilder(TPurpose.ExposedDevPlayDecision, u.Manifest)
                    .AddExcludedBoard(TFamilyRole.ValEarlyStop, u.TrainBoard14Own, u.TrainBoard14Opp));

            // 3. Removing/disabling/tampering exclusions fails closed in reader.
            AssertFault(TFaultCode.ExclusionsDisabledOrMissing, () =>
                u.ReadTrainCoreWithMutatedArgs(exclusionOverride: null, useOverrideExclusion: true));
            AssertFault(TFaultCode.ExclusionsDisabledOrMissing, () =>
                u.ReadTrainCoreWithMutatedAttestation(a => a with { DisableExclusionsRequested = true }));
            AssertFault(TFaultCode.ExclusionsDisabledOrMissing, () =>
                u.ReadTrainCoreWithMutatedAttestation(a => a with { ExclusionDigestSha256Hex = new string('1', 64) }));

            // 4. Protected panel starts AND 1-ply children are excluded in TRAIN_CORE.
            Trainer::Stello.Trainer.Provenance.TryCapturePly8Family(u.ResPrimaryLine, out _, out Board panelBoard, out Player panelSide);
            ulong pOwn = panelBoard.Discs(panelSide);
            ulong pOpp = panelBoard.Discs(panelSide.Opponent());
            int pDiscs = BitOperations.PopCount(pOwn | pOpp);
            Assert.True(u.CleanTrainExclusion.IsBoardExcluded(pDiscs, pOwn, pOpp, out TExclReason startReason));
            Assert.Equal(TExclReason.ProtectedPanelStart, startReason);

            ulong legal = Bitboards.LegalMoves(pOwn, pOpp);
            int firstSq = BitOperations.TrailingZeroCount(legal);
            ulong fl = Bitboards.Flips(pOwn, pOpp, firstSq);
            ulong child1Own = pOpp ^ fl;
            ulong child1Opp = pOwn ^ fl ^ (1UL << firstSq);
            // Also verify D4-rotated 1-ply child is excluded!
            ulong rotOwn = TTrainingData.Transpose(child1Own);
            ulong rotOpp = TTrainingData.Transpose(child1Opp);
            Assert.True(u.CleanTrainExclusion.IsBoardExcluded(pDiscs + 1, rotOwn, rotOpp, out TExclReason childReason));
            Assert.Equal(TExclReason.ProtectedPanelChild1, childReason);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void PlantedDefects_MissingExtraEmptyTailSwapSideTranspositionIncompleteRoleConflict_AllFailClosed()
    {
        string dir = CreateTempDir();
        try
        {
            TUniverse u = TUniverse.Build(dir);

            // Missing shard & sidecar
            AssertFault(TFaultCode.MissingShard, () =>
                u.RunOnClonedTrainFixture("miss1", (d, _) => File.Delete(Path.Combine(d, "train-d14.bin"))));
            AssertFault(TFaultCode.MissingShard, () =>
                u.RunOnClonedTrainFixture("miss2", (d, _) => File.Delete(Path.Combine(d, "sib-train-d15.sib.prov"))));

            // Extra shard, extra orphan, extra subdir
            AssertFault(TFaultCode.ExtraShard, () =>
                u.RunOnClonedTrainFixture("ext1", (d, _) => File.Copy(Path.Combine(d, "train-d14.bin"), Path.Combine(d, "train-d14-s99.bin"))));
            AssertFault(TFaultCode.ExtraShard, () =>
                u.RunOnClonedTrainFixture("ext2", (d, _) => Directory.CreateDirectory(Path.Combine(d, "sub"))));

            // Empty required cell / D
            AssertFault(TFaultCode.EmptyRequiredCell, () =>
                u.RunOnClonedTrainFixture("emp1", (d, _) => File.WriteAllBytes(Path.Combine(d, "new-train-d14.lab"), [])));
            AssertFault(TFaultCode.EmptyRequiredCell, () => u.ReadTrainCoreWithAllBinRowsExcluded());
            AssertFault(TFaultCode.EmptyRequiredCell, () =>
                u.ReadTrainCoreWithMutatedAttestation(a => a with
                {
                    RequiredCells = [.. a.RequiredCells, new TRequiredCell("train", 30, TFamilyRole.TrainCore, TShardFormat.Bin, 1)],
                }));

            // Partial / truncated tails (including 1, 2, and 3 trailing .sib bytes)
            AssertFault(TFaultCode.TruncatedTail, () =>
                u.RunOnClonedTrainFixture("tail-bin", (d, _) => Append(Path.Combine(d, "train-d14.bin"), [1])));
            AssertFault(TFaultCode.TruncatedTail, () =>
                u.RunOnClonedTrainFixture("tail-lab", (d, _) => Append(Path.Combine(d, "new-train-d14.lab"), [1, 2, 3])));
            AssertFault(TFaultCode.TruncatedTail, () =>
                u.RunOnClonedTrainFixture("tail-prov", (d, _) => Append(Path.Combine(d, "train-d14.bin.prov"), [1, 2])));
            AssertFault(TFaultCode.TruncatedTail, () =>
                u.RunOnClonedTrainFixture("tail-sib1", (d, _) => Append(Path.Combine(d, "sib-train-d15.sib"), [0x01])));
            AssertFault(TFaultCode.TruncatedTail, () =>
                u.RunOnClonedTrainFixture("tail-sib2", (d, _) => Append(Path.Combine(d, "sib-train-d15.sib"), [0x01, 0x02])));
            AssertFault(TFaultCode.TruncatedTail, () =>
                u.RunOnClonedTrainFixture("tail-sib3", (d, _) => Append(Path.Combine(d, "sib-train-d15.sib"), [0x01, 0x02, 0x03])));

            // Equal-length sidecar swaps (attested digest + 4 independent semantic modes)
            AssertFault(TFaultCode.EqualLengthSidecarSwap, () => u.RunEqualLengthAttestedSidecarSwap());
            AssertFault(TFaultCode.EqualLengthSidecarSwap, () => u.RunSemanticCrossDSidecarSwap());
            AssertFault(TFaultCode.EqualLengthSidecarSwap, () => u.RunSemanticSameDLabSidecarSwap());
            AssertFault(TFaultCode.EqualLengthSidecarSwap, () => u.RunSemanticSameDSibSidecarSwap());
            AssertFault(TFaultCode.EqualLengthSidecarSwap, () => u.RunSemanticD12BinSidecarSwap());

            // Wrong side
            AssertFault(TFaultCode.WrongSide, () => u.RunWrongSideInvalidByte());
            AssertFault(TFaultCode.WrongSide, () => u.RunWrongSideSibSwappedPerspective());
            AssertFault(TFaultCode.WrongSide, () => u.RunWrongSideSibGroupDisagreement());
            AssertFault(TFaultCode.WrongSide, () => u.RunWrongSideBinForcedPassSwapped());
            AssertFault(TFaultCode.WrongSide, () => u.RunWrongSideD12ParityViolation());
            AssertFault(TFaultCode.WrongSide, () => u.RunWrongSideTerminalSignInversion());

            // Child transposition & incomplete legal move set
            AssertFault(TFaultCode.ChildTransposition, () => u.RunChildTranspositionFlip());
            AssertFault(TFaultCode.ChildTransposition, () => u.RunChildTranspositionChild0());
            AssertFault(TFaultCode.IncompleteLegalMoveSet, () => u.RunIncompleteLegalMoveSetDropOne());
            AssertFault(TFaultCode.IncompleteLegalMoveSet, () => u.RunIncompleteLegalMoveSetSingleChild());
            AssertFault(TFaultCode.DuplicateChildSquare, () => u.RunDuplicateChildSquare());

            // Wrong role & manifest mismatch
            AssertFault(TFaultCode.WrongRole, () => u.RunWrongRoleInTrain(u.ValEsFam, TFamilyRole.ValEarlyStop));
            AssertFault(TFaultCode.WrongRole, () => u.RunWrongRoleInTrain(u.TestFam, TFamilyRole.TestSealed));
            AssertFault(TFaultCode.RoleManifestMismatch, () => u.RunRoleManifestMismatch());
            AssertFault(TFaultCode.WrongRole, () => u.RunDevPlayRowInDevExact());

            // Conflicting exacts (same board, D4-rotated .lab vs .sib, pass continuation sign)
            AssertFault(TFaultCode.ConflictingExacts, () => u.RunConflictingExactsTwoShards());
            AssertFault(TFaultCode.ConflictingExacts, () => u.RunConflictingExactsD4RotatedLabVsSib());
            AssertFault(TFaultCode.ConflictingExacts, () => u.RunConflictingExactsPassContinuation());

            // Invalid labels (sentinel exact, Bound/timeout, non-integer exact, out-of-range)
            AssertFault(TFaultCode.InvalidLabel, () => u.ReadTrainCoreWithSentinelExact(TSentinelPolicy.FailClosed));
            AssertFault(TFaultCode.InvalidLabel, () => u.RunInvalidLabelBound());
            var quarRes = u.ReadTrainCoreWithSentinelExact(TSentinelPolicy.QuarantineRowOrWholeGroup);
            Assert.Equal(1, quarRes.TotalSibGroupsQuarantined);
            Assert.Equal(1, quarRes.TotalSibGroupsAccepted);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void InvalidLabelChecks_RejectNonIntegerExactTimeoutOutOfRangeAndZeroDepthHeuristic()
    {
        string dir = CreateTempDir();
        try
        {
            TUniverse u = TUniverse.Build(dir);

            void CheckBadLab(TLabeledSample sample)
            {
                string sub = Path.Combine(dir, "badlab-" + Guid.NewGuid().ToString("N")[..8]);
                Directory.CreateDirectory(sub);
                string p = Path.Combine(sub, "new-train-d14.lab");
                var prov = TUniverse.MakeLabProv(1, u.TrainFam1, 0, u.TrainParent14Side, 14, TFamilyRole.TrainCore, TSplit.Train, sample);
                TUniverse.WriteLabPair(p, [sample], [prov]);
                AssertFault(TFaultCode.InvalidLabel, () =>
                    TReader.ValidateShardPairSemantics(p, p + ".prov", TShardFormat.Lab, TPurpose.TrainFitOrAcquisition, 14, u.Manifest, u.CleanTrainExclusion));
            }

            // Non-integer-disc ExactEndgame
            CheckBadLab(new TLabeledSample(u.TrainBoard14Own, u.TrainBoard14Opp, 150, TLabeledKind.ExactEndgame, 50, TLabeledSource.RelabeledEgaroucid, 0, 0));
            // Timed-out DeepHeuristic (Flags bit 1 = 2)
            CheckBadLab(new TLabeledSample(u.TrainBoard14Own, u.TrainBoard14Opp, 200, TLabeledKind.DeepHeuristic, 14, TLabeledSource.RelabeledEgaroucid, 2, 75));
            // Out-of-range ScoreCenti (e.g. raw WinScoreSentinel = 32600 leaked into file)
            CheckBadLab(new TLabeledSample(u.TrainBoard14Own, u.TrainBoard14Opp, (short)TLabeledData.WinScoreSentinel, TLabeledKind.DeepHeuristic, 14, TLabeledSource.RelabeledEgaroucid, 0, 75));
            // Zero-depth DeepHeuristic
            CheckBadLab(new TLabeledSample(u.TrainBoard14Own, u.TrainBoard14Opp, 200, TLabeledKind.DeepHeuristic, 0, TLabeledSource.RelabeledEgaroucid, 0, 75));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static void Append(string path, byte[] extra)
    {
        using var fs = new FileStream(path, FileMode.Append, FileAccess.Write);
        fs.Write(extra);
    }
}
