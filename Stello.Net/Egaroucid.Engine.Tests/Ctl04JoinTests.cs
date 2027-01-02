extern alias Trainer;

using Stello.Engine;
using Xunit;
using TBoardKey = Trainer::Stello.Trainer.BoardKey;
using TCtl04Join = Trainer::Stello.Trainer.Ctl04JoinCommand;
using TFamilyRole = Trainer::Stello.Trainer.FamilyRole;
using TFaultCode = Trainer::Stello.Trainer.StreamFaultCode;
using TFaultEx = Trainer::Stello.Trainer.StreamContractViolationException;
using TFixture = Trainer::Stello.Trainer.Ctl04JoinCommand.JoinSyntheticFixture;
using TJoinVerify = Trainer::Stello.Trainer.MpcJoinVerification;
using TMpcCmd = Trainer::Stello.Trainer.MpcCommand;
using TMpcPart = Trainer::Stello.Trainer.MpcExposedPartition;
using TMpcPartFile = Trainer::Stello.Trainer.MpcExposedPartitionFile;
using TOptions = Trainer::Stello.BookTool.Options;
using TProv = Trainer::Stello.Trainer.ProvenanceRecord;
using TPurpose = Trainer::Stello.Trainer.RestrictedStreamPurpose;
using TSample = Trainer::Stello.Trainer.Sample;
using TSplit = Trainer::Stello.Trainer.Split;
using TTrainingData = Trainer::Stello.Trainer.TrainingData;

namespace Egaroucid.Engine.Tests;

/// <summary>
/// Synthetic boundary and fail-closed unit tests for CTL-04 / join (O-S-2027-01-01-18).
/// Strictly synthetic temporary inputs only — ZERO Training data/ or protected-stream access.
/// </summary>
public sealed class Ctl04JoinTests
{
    private static string CreateTempDir()
    {
        string path = Path.Combine(Path.GetTempPath(), "stello-ctl04-join-unit-" + Guid.NewGuid().ToString("N"));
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
    public void FullSyntheticJoinRehearsalSuite_PassesAllBoundaryAndFailClosedCasesWithZeroMissedDefects()
    {
        TCtl04Join.JoinSuiteReport report = TCtl04Join.ExecuteSyntheticSuite();
        Assert.True(report.SyntheticInputsOnly);
        Assert.False(report.ClaimsPastLeakage);
        Assert.True(report.PositiveCases >= 13);
        Assert.True(report.NegativeCases >= 45);
        Assert.Equal(0, report.MissedDefects);
        Assert.Equal(0, report.FailedCases);
        Assert.Equal(report.TotalCases, report.PassedCases);
    }

    [Fact]
    public void MpcCli_RequiresExplicitSplitManifestAllowedRolesDataOut_AndRejectsProtectedOrMixed()
    {
        string dir = CreateTempDir();
        try
        {
            TFixture fx = TFixture.Build(dir);
            string fullManifest = TFixture.WriteFullCompleteSyntheticManifest(Path.Combine(dir, "full_67245.tsv"), fx);
            string dataDir = Path.Combine(dir, "empty-mpc-data");
            Directory.CreateDirectory(dataDir);
            string outCsv = Path.Combine(dir, "out.csv");

            // Reject implicit defaults, --split test, mixed roles, confirmation/protected roles on BOTH mpc and mpc-end.
            AssertFault(TFaultCode.MixedOrImplicitReaderRejected, () =>
                TMpcCmd.Run(TOptions.Parse(["--data", dataDir, "--out", outCsv, "--family-manifest", fullManifest, "--allowed-roles", "MPC_EXPOSED"])));
            AssertFault(TFaultCode.ProtectedRoleRequested, () =>
                TMpcCmd.Run(TOptions.Parse(["--data", dataDir, "--out", outCsv, "--split", "test", "--family-manifest", fullManifest, "--allowed-roles", "MPC_EXPOSED"])));
            AssertFault(TFaultCode.ProtectedRoleRequested, () =>
                TMpcCmd.RunEnd(TOptions.Parse(["--data", dataDir, "--out", outCsv, "--split", "test", "--family-manifest", fullManifest, "--allowed-roles", "MPC_EXPOSED"])));
            AssertFault(TFaultCode.MixedOrImplicitReaderRejected, () =>
                TMpcCmd.Run(TOptions.Parse(["--data", dataDir, "--out", outCsv, "--split", "mpc", "--allowed-roles", "MPC_EXPOSED"])));
            AssertFault(TFaultCode.MixedOrImplicitReaderRejected, () =>
                TMpcCmd.Run(TOptions.Parse(["--data", dataDir, "--out", outCsv, "--split", "mpc", "--family-manifest", fullManifest])));
            AssertFault(TFaultCode.ProtectedRoleRequested, () =>
                TMpcCmd.Run(TOptions.Parse(["--data", dataDir, "--out", outCsv, "--split", "mpc", "--family-manifest", fullManifest, "--allowed-roles", "MPC_EXPOSED,MPC_SP05_CONFIRM"])));
            AssertFault(TFaultCode.ProtectedRoleRequested, () =>
                TMpcCmd.RunEnd(TOptions.Parse(["--data", dataDir, "--out", outCsv, "--split", "mpc", "--family-manifest", fullManifest, "--allowed-roles", "MPC_05B_CONFIRM"])));
            AssertFault(TFaultCode.MixedOrImplicitReaderRejected, () =>
                TMpcCmd.Run(TOptions.Parse(["--data", dataDir, "--out", outCsv, "--split", "mpc", "--family-manifest", fullManifest, "--allowed-roles", "MPC_EXPOSED,VAL_EARLY_STOP"])));
            AssertFault(TFaultCode.WrongRole, () =>
                TMpcCmd.Run(TOptions.Parse(["--data", dataDir, "--out", outCsv, "--split", "mpc", "--family-manifest", fullManifest, "--allowed-roles", "TRAIN_CORE"])));
            AssertFault(TFaultCode.MixedOrImplicitReaderRejected, () =>
                TMpcCmd.Run(TOptions.Parse(["--out", outCsv, "--split", "mpc", "--family-manifest", fullManifest, "--allowed-roles", "MPC_EXPOSED"])));
            AssertFault(TFaultCode.MixedOrImplicitReaderRejected, () =>
                TMpcCmd.Run(TOptions.Parse(["--data", dataDir, "--split", "mpc", "--family-manifest", fullManifest, "--allowed-roles", "MPC_EXPOSED"])));

            // With complete 67,245-entry manifest and all explicit flags, CLI proceeds to shard check and fails closed on missing required D.
            AssertFault(TFaultCode.MissingShard, () =>
                TMpcCmd.Run(TOptions.Parse(["--data", dataDir, "--out", outCsv, "--split", "mpc", "--family-manifest", fullManifest, "--allowed-roles", "MPC_EXPOSED", "--from", "20", "--to", "20"])));
            AssertFault(TFaultCode.MissingShard, () =>
                TMpcCmd.RunEnd(TOptions.Parse(["--data", dataDir, "--out", outCsv, "--split", "mpc", "--family-manifest", fullManifest, "--allowed-roles", "MPC_EXPOSED", "--from", "40", "--to", "40"])));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void M05Join_Boundary500002_AlternatingAndBlocked_ProvesExactIndexEqualityAt250000()
    {
        string dir = CreateTempDir();
        try
        {
            TFixture fx = TFixture.Build(dir);

            // Prove legacy arithmetic bug: at N=500,002 and cap=500,000, i=250,000 selects j=250,001!
            Assert.Equal(249_999, TJoinVerify.ComputeLegacyBuggyStridedIndex(249_999, 500_002, 500_000));
            Assert.Equal(250_001, TJoinVerify.ComputeLegacyBuggyStridedIndex(250_000, 500_002, 500_000));
            Assert.Equal(250_000, TJoinVerify.CountLegacyBuggyIndexMismatches(500_002, 500_000));
            Assert.Equal(0, TJoinVerify.CountLegacyBuggyIndexMismatches(500_000, 500_000));
            Assert.Equal(0, TJoinVerify.CountLegacyBuggyIndexMismatches(500_001, 500_000));

            // Alternating roles at 500,002: sentinel exposed board at 250,000, sentinel confirm board at 250,001.
            string altDir = Path.Combine(dir, "alt500002");
            Directory.CreateDirectory(altDir);
            string altBin = Path.Combine(altDir, TTrainingData.FileName(TSplit.Mpc, 20));
            fx.WriteStreamedSyntheticMpcShard(
                altBin, TProv.SidecarPath(altBin), 20, 500_002,
                roleAt: j => (j & 1) == 0 ? TFamilyRole.MpcExposed : TFamilyRole.MpcSp05Confirm,
                sentinelExposedIndex: 250_000, sentinelConfirmIndex: 250_001);

            var altSel = TMpcCmd.LoadVerifiedMpcPositions(altDir, TSplit.Mpc, 20, 20, perDiscs: 1_000, fx.Manifest, [TFamilyRole.MpcExposed]);
            TJoinVerify.VerifySelectedRowsReconciliation(altDir, fx.Manifest, altSel);
            Assert.Equal(500_002, altSel.PerDiscProofs[0].TotalRows);
            Assert.Equal(250_001, altSel.PerDiscProofs[0].EligibleRows);
            Assert.Equal(250_001, altSel.PerDiscProofs[0].NonAllowedRoleFiltered);
            Assert.Equal(0, altSel.TotalIndexMismatches);
            Assert.Equal(0, altSel.TotalRoleViolations);
            Assert.All(altSel.SelectedRows, r =>
            {
                Assert.Equal(r.SampleOriginalIndex, r.ProvOriginalIndex);
                Assert.Equal(0, r.SampleOriginalIndex & 1);
                Assert.Equal(TFamilyRole.MpcExposed, r.Role);
                Assert.Contains(TBoardKey.Of(r.Sample.Own, r.Sample.Opponent), fx.GroundTruthExposedBoardKeys);
                Assert.NotEqual(fx.SentinelConfirm250k1, r.Sample);
            });
            var row250kAlt = Assert.Single(altSel.SelectedRows, r => r.SampleOriginalIndex == 250_000);
            Assert.Equal(fx.SentinelExposed250k, row250kAlt.Sample);
            Directory.Delete(altDir, recursive: true);

            // Blocked roles at 500,002: [0..250,000] MPC_EXPOSED, [250,001..500,001] MPC_SP05_CONFIRM.
            string blkDir = Path.Combine(dir, "blk500002");
            Directory.CreateDirectory(blkDir);
            string blkBin = Path.Combine(blkDir, TTrainingData.FileName(TSplit.Mpc, 20));
            fx.WriteStreamedSyntheticMpcShard(
                blkBin, TProv.SidecarPath(blkBin), 20, 500_002,
                roleAt: j => j <= 250_000 ? TFamilyRole.MpcExposed : TFamilyRole.MpcSp05Confirm,
                sentinelExposedIndex: 250_000, sentinelConfirmIndex: 250_001);

            var blkSel = TMpcCmd.LoadVerifiedMpcPositions(blkDir, TSplit.Mpc, 20, 20, perDiscs: 250_001, fx.Manifest, [TFamilyRole.MpcExposed]);
            TJoinVerify.VerifySelectedRowsReconciliation(blkDir, fx.Manifest, blkSel);
            Assert.Equal(250_001, blkSel.PerDiscProofs[0].EligibleRows);
            Assert.All(blkSel.SelectedRows, r =>
            {
                Assert.Equal(r.SampleOriginalIndex, r.ProvOriginalIndex);
                Assert.InRange(r.SampleOriginalIndex, 0, 250_000);
                Assert.NotEqual(fx.SentinelConfirm250k1, r.Sample);
            });
            var row250kBlk = Assert.Single(blkSel.SelectedRows, r => r.SampleOriginalIndex == 250_000);
            Assert.Equal(fx.SentinelExposed250k, row250kBlk.Sample);
            Directory.Delete(blkDir, recursive: true);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void DisjointMpcExposedFitAuditPartition_IsolatesHalvesAndRejectsOverlapOrTamper()
    {
        string dir = CreateTempDir();
        try
        {
            TFixture fx = TFixture.Build(dir);
            fx.WriteMixedPartitionShard(dir, discs: 20, rowsPerBucket: 40);

            string partFile = Path.Combine(dir, "mpc_part.json");
            TMpcPartFile.Save(partFile, fx.Partition);
            TMpcPart loaded = TMpcPartFile.LoadVerified(partFile, fx.Manifest);

            var fit = TMpcCmd.LoadVerifiedMpcPositions(dir, TSplit.Mpc, 20, 20, 100, fx.Manifest, [TFamilyRole.MpcExposed], loaded, TPurpose.MpcExposedFit);
            var audit = TMpcCmd.LoadVerifiedMpcPositions(dir, TSplit.Mpc, 20, 20, 100, fx.Manifest, [TFamilyRole.MpcExposed], loaded, TPurpose.MpcExposedAudit);

            TJoinVerify.VerifySelectedRowsReconciliation(dir, fx.Manifest, fit, loaded, TPurpose.MpcExposedFit);
            TJoinVerify.VerifySelectedRowsReconciliation(dir, fx.Manifest, audit, loaded, TPurpose.MpcExposedAudit);

            Assert.Equal(40, fit.SelectedRows.Count);
            Assert.Equal(40, audit.SelectedRows.Count);
            Assert.All(fit.SelectedRows, r => Assert.True(loaded.IsFitFamily(r.FamilyKey)));
            Assert.All(audit.SelectedRows, r => Assert.True(loaded.IsAuditFamily(r.FamilyKey)));
            Assert.Empty(fit.SelectedRows.Select(r => r.FamilyKey).Intersect(audit.SelectedRows.Select(r => r.FamilyKey)));
            Assert.Empty(fit.SelectedRows.Select(r => r.SampleOriginalIndex).Intersect(audit.SelectedRows.Select(r => r.SampleOriginalIndex)));

            // Overlap and confirmation role rejections.
            AssertFault(TFaultCode.DisjointPartitionViolation, () =>
                TMpcPart.CreateVerified(fx.Manifest, [fx.MpcFitFam1, fx.MpcAuditFam1], [fx.MpcAuditFam1], "CUSTODIAN-S", "OVERLAP"));
            AssertFault(TFaultCode.ProtectedRoleRequested, () =>
                TMpcPart.CreateVerified(fx.Manifest, [fx.MpcFitFam1, fx.MpcConfirmSp06Fam], [fx.MpcAuditFam1], "CUSTODIAN-S", "CONFIRM"));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void UnprovedFitCsv_IsBlockedFailClosed_AndAttestedEndgameAssertsScoreKindExactAndAccounting()
    {
        string dir = CreateTempDir();
        try
        {
            TFixture fx = TFixture.Build(dir);
            (string midCsv, string midProof, string endCsv, string endProof) = fx.BuildSyntheticAttestedCsvPair(dir);

            // Unproved --fit <csv> without --fit-proof MUST be rejected on both mpc and mpc-end.
            AssertFault(TFaultCode.UnprovedCsvRejected, () => TMpcCmd.Run(TOptions.Parse(["--fit", midCsv])));
            AssertFault(TFaultCode.UnprovedCsvRejected, () => TMpcCmd.RunEnd(TOptions.Parse(["--fit", endCsv])));

            // Tampered CSV digest rejected.
            string badCsv = Path.Combine(dir, "bad.csv");
            File.WriteAllText(badCsv, File.ReadAllText(endCsv) + "20,0,1,2,3,4,5\n");
            AssertFault(TFaultCode.UnprovedCsvRejected, () =>
                TMpcCmd.VerifyAttestedCsvForFit(badCsv, endProof, "mpc-end", firstSearched: 2));

            // Validly attested synthetic CSV + proof passes and explicitly accounts for censored and all-zero rows.
            var verifiedEnd = TMpcCmd.VerifyAttestedCsvForFit(endCsv, endProof, "mpc-end", firstSearched: 2, fx.Manifest, fx.Partition, "Fit");
            Assert.Equal(5, verifiedEnd.Proof.TotalSampledRows);
            Assert.Equal(4, verifiedEnd.Csv.TotalDataRows);
            Assert.Equal(3, verifiedEnd.Csv.ActiveRows.Count);
            Assert.Equal(1, verifiedEnd.Csv.AllZeroSearchedRows);
            Assert.Equal(1, verifiedEnd.Proof.TotalCensoredTimeoutRows);
            Assert.Equal(0, verifiedEnd.Proof.TotalNonExactRejectedRows);

            // ScoreKind.Exact enforcement in mpc-end.
            Assert.Equal(-12, TMpcCmd.AssertExactEndgameSolveResult(new SearchResult(Move.Pass, -12, ScoreKind.Exact, 20, 10, 10, TimeSpan.Zero), 44, "mpc-d44.bin", 0));
            AssertFault(TFaultCode.InvalidLabel, () =>
                TMpcCmd.AssertExactEndgameSolveResult(new SearchResult(Move.Pass, -12, ScoreKind.Heuristic, 10, 10, 10, TimeSpan.Zero), 44, "mpc-d44.bin", 0));
            AssertFault(TFaultCode.InvalidLabel, () =>
                TMpcCmd.AssertExactEndgameSolveResult(new SearchResult(Move.Pass, 1, ScoreKind.WinLossDraw, 20, 10, 10, TimeSpan.Zero), 44, "mpc-d44.bin", 0));
            AssertFault(TFaultCode.InvalidLabel, () =>
                TMpcCmd.AssertExactEndgameSolveResult(new SearchResult(Move.Pass, 0, ScoreKind.None, 0, 0, 0, TimeSpan.Zero), 44, "mpc-d44.bin", 0));
            AssertFault(TFaultCode.InvalidLabel, () =>
                TMpcCmd.AssertExactEndgameSolveResult(new SearchResult(Move.Pass, 66, ScoreKind.Exact, 20, 10, 10, TimeSpan.Zero), 44, "mpc-d44.bin", 0));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
