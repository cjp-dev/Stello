extern alias Trainer;

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Stello.Engine;
using Stello.Engine.Evaluation;
using Xunit;
using TBlindSafety = Trainer::Stello.Trainer.Ctl05BlindSafety;
using TBoardKey = Trainer::Stello.Trainer.BoardKey;
using TCtl04Stream = Trainer::Stello.Trainer.Ctl04StreamCommand;
using TCtl05Anchors = Trainer::Stello.Trainer.Ctl05AnchorsEngine;
using TCtl05Cert = Trainer::Stello.Trainer.Ctl05AnchorCertManifest;
using TEv02Cmd = Trainer::Stello.Trainer.Ev02Command;
using TEv02Eval = Trainer::Stello.Trainer.Ev02ObjectiveEvaluator;
using TEv02Frozen = Trainer::Stello.Trainer.Ev02FrozenBase;
using TEv02Group = Trainer::Stello.Trainer.Ev02ParentGroupExample;
using TEv02Harness = Trainer::Stello.Trainer.Ev02TinyReferenceHarness;
using TEv02HostTOpts = Trainer::Stello.Trainer.Ev02HostTTrainOptions;
using TEv02HostTRunner = Trainer::Stello.Trainer.Ev02HostTRunner;
using TEv02Loader = Trainer::Stello.Trainer.Ev02StreamLoader;
using TEv02LocalPair = Trainer::Stello.Trainer.Ev02LocalPair;
using TEv02LPlus = Trainer::Stello.Trainer.Ev02LPlusDriver;
using TEv02Model = Trainer::Stello.Trainer.Ev02ReloadedIntegerModel;
using TEv02OptCfg = Trainer::Stello.Trainer.Ev02OptimizerConfig;
using TEv02Residual = Trainer::Stello.Trainer.Ev02F16AdditiveResidual;
using TEv02Scalar = Trainer::Stello.Trainer.Ev02ScalarExample;
using TEv02Sched = Trainer::Stello.Trainer.Ev02ScheduleKind;
using TEv02Scorer = Trainer::Stello.Trainer.Ev02IntegerScorer;
using TEv02Sess = Trainer::Stello.Trainer.Ev02OptimizerSession;
using TEv02StreamCfg = Trainer::Stello.Trainer.Ev02StreamConfig;
using TEv02SynHostT = Trainer::Stello.Trainer.Ev02SyntheticHostTFixture;
using TEv02Tracker = Trainer::Stello.Trainer.Ev02PerUpdateConsumptionTracker;
using TEv02Update = Trainer::Stello.Trainer.Ev02UpdateMode;
using TFamilyRole = Trainer::Stello.Trainer.FamilyRole;
using TFaultCode = Trainer::Stello.Trainer.StreamFaultCode;
using TFaultEx = Trainer::Stello.Trainer.StreamContractViolationException;
using TF16Bridge = Trainer::Stello.Trainer.F16Stello16Bridge;
using TF16Geom = Trainer::Stello.Trainer.F16OrbitGeometry;
using TFolded = Trainer::Stello.Trainer.FoldedIndex;
using TLabeledData = Trainer::Stello.Trainer.LabeledData;
using TOptions = Trainer::Stello.BookTool.Options;
using TProvenance = Trainer::Stello.Trainer.Provenance;
using TProvenanceRecord = Trainer::Stello.Trainer.ProvenanceRecord;
using TPurpose = Trainer::Stello.Trainer.RestrictedStreamPurpose;
using TRegret = Trainer::Stello.Trainer.RegretMetrics;
using TReplay = Trainer::Stello.Trainer.StreamConsumptionReplay;
using TSample = Trainer::Stello.Trainer.Sample;
using TSibGroup = Trainer::Stello.Trainer.SiblingGroup;
using TSynUniverse = Trainer::Stello.Trainer.Ctl04FaultsCommand.SyntheticUniverse;

namespace Egaroucid.Engine.Tests;

/// <summary>
/// Strictly synthetic unit tests for OS-PRE-2 EV-02 tooling (O-S-2027-01-01-25).
/// ZERO reads or writes under <c>Training data/</c> or any protected panel/stream.
/// </summary>
public sealed class Ev02ToolsTests
{
    private static string CreateTempDir()
    {
        string path = Path.Combine(Path.GetTempPath(), "stello-ev02-unit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public void FullEv02SyntheticRehearsalSuite_PassesAllPositiveAndNegativeCasesWithZeroMissedDefects()
    {
        var report = TEv02Cmd.ExecuteSyntheticSuite();
        Assert.True(report.SyntheticInputsOnly);
        Assert.True(report.BlindSafeOutputVerified);
        Assert.True(report.PositiveCases >= 6);
        Assert.True(report.NegativeCases >= 8);
        Assert.Equal(0, report.MissedDefects);
        Assert.Equal(0, report.FailedCases);
        Assert.Equal(report.TotalCases, report.PassedCases);

        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        TBlindSafety.AssertBlindSafeReport(json);
    }

    [Fact]
    public void Ev02StreamPipeline_EnforcesRestrictedReaderDefaults_AndReproducesExactPreShuffleAndPerUpdateHashes()
    {
        var defaults = new TEv02StreamCfg();
        Assert.Equal(10_000_000, defaults.MaxPerDiscs);
        Assert.Equal(0, defaults.Smooth);
        Assert.True(defaults.DedupBest);
        Assert.True(defaults.WholeGroupUniqueParents);
        Assert.True(defaults.SibAsScalar);
        Assert.False(defaults.PreserveRefMass);
        Assert.Equal("parent", defaults.PairFocusNorm);

        string dir = CreateTempDir();
        try
        {
            var (u, valDir, valAtt, valExcl, trainDir, trainAtt, trainExcl) = TEv02Cmd.BuildSyntheticTrainAndValStreams(dir);
            var cfg = new TEv02StreamCfg(MinTrainStagePositions: 1, MinValStagePositions: 1);

            var s1 = TEv02Loader.LoadStageRestricted(trainDir, trainAtt, trainExcl, valDir, valAtt, valExcl, u.Manifest, cfg);
            var s2 = TEv02Loader.LoadStageRestricted(trainDir, trainAtt, trainExcl, valDir, valAtt, valExcl, u.Manifest, cfg);
            Assert.Equal(s1.PreShuffleConsumptionSha256, s2.PreShuffleConsumptionSha256);
            Assert.True(s1.ActiveUniqueParentsWithPairs > 0);
            Assert.True(s1.DuplicateParentOccurrences >= 1);
            Assert.True(s1.WholeGroupStrictUpgrades >= 1);
            Assert.True(s1.TotalReliablePairs > 0);

            // Fail-closed: reject non-VAL_EARLY_STOP stopping purpose & disabled exclusions.
            var exVal = Assert.Throws<TFaultEx>(() => TEv02Loader.LoadStageRestricted(
                trainDir, trainAtt, trainExcl, valDir, valAtt with { Purpose = TPurpose.ExposedDevPlayDecision }, valExcl, u.Manifest, cfg));
            Assert.Equal(TFaultCode.WrongRole, exVal.FaultCode);

            var exExcl = Assert.Throws<TFaultEx>(() => TEv02Loader.LoadStageRestricted(
                trainDir, trainAtt with { DisableExclusionsRequested = true }, trainExcl, valDir, valAtt, valExcl, u.Manifest, cfg));
            Assert.Equal(TFaultCode.ExclusionsDisabledOrMissing, exExcl.FaultCode);

            // Per-update consumption hash reproduces bit-identically across runs for the same seed.
            var folded = new TFolded(PatternSet.Stello16);
            int pCount = TReplay.TotalWeightCount(folded, mobility: true, mobility2d: true);
            var (sc, gr, vl) = TEv02LPlus.EncodeForStello16(s1, folded, true, true);
            var optCfg = new TEv02OptCfg(Seed: 0x57E1102027000001UL, BaseLr: 0.01, TotalSteps: 3);
            var r1 = new TEv02Sess(optCfg, s1.PreShuffleConsumptionSha256, pCount, sc, gr, vl);
            var r2 = new TEv02Sess(optCfg, s2.PreShuffleConsumptionSha256, pCount, sc, gr, vl);
            r1.RunSteps(3);
            r2.RunSteps(3);
            Assert.Equal(r1.ConsumptionTracker.CurrentDigestSha256, r2.ConsumptionTracker.CurrentDigestSha256);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Ev02DeterministicOptimizer_MatchesTinyReference_ProvesTouchedOnlyNeqDense_AndBitIdenticalRestart()
    {
        string dir = CreateTempDir();
        try
        {
            var report = TEv02Harness.RunAllChecks(dir);
            Assert.True(report.MaxFiniteDiffGradError < 1e-7);
            Assert.True(report.ClampedOutsideGradStrictlyZero);
            Assert.True(report.DenseAdamWMatchesReferenceBitIdentical);
            Assert.True(report.TouchedOnlyAdamWMatchesReferenceBitIdentical);
            Assert.True(report.TouchedOnlyProvenDistinctFromDense);
            Assert.True(report.DenseUntouchedMomentumDelta > 1e-6);
            Assert.Equal(0.0, report.TouchedOnlyUntouchedMomentumDelta);
            Assert.True(report.RestartSplit543BitIdenticalDense);
            Assert.True(report.RestartSplit543BitIdenticalTouchedOnly);
            Assert.True(report.MultiStepAndPlateauSchedulesVerified);
            Assert.True(report.NegativeCorruptChecksumCaught);
            Assert.True(report.NegativeWrongSeedCaught);
            Assert.True(report.NegativeWrongStreamDigestCaught);
            Assert.True(report.NegativeWrongModeCaught);
            Assert.True(report.NegativeSilentResetDetected);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Ev02FrozenL0RawAndLPlusDriver_PreservesUnroundedRawSum_MatchesFoldedAndStandaloneIntegerScorers()
    {
        string dir = CreateTempDir();
        try
        {
            var (u, valDir, valAtt, valExcl, trainDir, trainAtt, trainExcl) = TEv02Cmd.BuildSyntheticTrainAndValStreams(dir);
            var cfg = new TEv02StreamCfg(MinTrainStagePositions: 1, MinValStagePositions: 1);
            var stream = TEv02Loader.LoadStageRestricted(trainDir, trainAtt, trainExcl, valDir, valAtt, valExcl, u.Manifest, cfg);

            TF16Bridge.Instance.VerifyBoardAlignment(stream.Scalars[0].Own, stream.Scalars[0].Opponent);

            var folded = new TFolded(PatternSet.Stello16);
            byte[] stageOf = EvalWeights.EvenStages(60);
            int targetStage = stageOf[14];
            int pCount = TReplay.TotalWeightCount(folded, true, true);
            var (sc, gr, vl) = TEv02LPlus.EncodeForStello16(stream, folded, true, true);

            var baseOpt = new TEv02OptCfg(Seed: 0x57E1102027000002UL, UpdateMode: TEv02Update.TouchedOnlyRowStepAdamW, BaseLr: 0.02, TotalSteps: 4);
            var baseSess = new TEv02Sess(baseOpt, stream.PreShuffleConsumptionSha256, pCount, sc, gr, vl);
            baseSess.RunSteps(4);

            var stageFloats = new double[]?[60];
            stageFloats[targetStage] = baseSess.BestWeights;
            var ew = TEv02Frozen.BuildEvalWeightsFromStageFloats(folded, stageOf, 16, stageFloats, true, true);
            var boards = stream.Scalars.Select(s => (s.Own, s.Opponent)).ToList();

            var (rec, l0Reloaded, rawTicks) = TEv02Frozen.ExportAndVerifyFrozenL0(
                "l0_seedB", dir, baseOpt.Seed, stream.PreShuffleConsumptionSha256, ew, stageFloats, boards);
            Assert.Equal(0, rec.IndependentOracleDiffs);
            Assert.True(rec.D4InvarianceVerified);
            Assert.Equal(boards.Count, rawTicks.Length);

            var matchedOpt = new TEv02OptCfg(
                Seed: 0x57E1102027000002UL,
                UpdateMode: TEv02Update.TouchedOnlyRowStepAdamW,
                BaseLr: 0.01,
                ScheduleKind: TEv02Sched.CosineWithWarmup,
                WarmupSteps: 1,
                TotalSteps: 3,
                MinLr: 0.002);

            var (refitRes, _) = TEv02LPlus.FitLPlusAdditiveRefit(dir, "lp_refit", l0Reloaded, rec.BinSha256, targetStage, stream, matchedOpt, extraUpdateBudget: 3);
            var (f16Res, f16Reloaded, foldedReloaded) = TEv02LPlus.FitLPlusSame16OccurrenceResidual(dir, "lp_f16", l0Reloaded, rec.BinSha256, stream, matchedOpt, extraUpdateBudget: 3, quantScaleQ: 16);

            Assert.Equal(refitRes.UpdatesExecuted, f16Res.UpdatesExecuted);
            Assert.Equal(refitRes.PerUpdateConsumptionSha256, f16Res.PerUpdateConsumptionSha256);
            Assert.True(f16Res.ZeroTickFoldParityVerified);
            Assert.NotNull(foldedReloaded);

            var standaloneModel = new TEv02Model(l0Reloaded, rec.BinSha256, f16Reloaded);
            foreach (var b in boards)
            {
                Assert.Equal(foldedReloaded!.Evaluate(b.Own, b.Opponent), standaloneModel.EvaluateRawTicks64(b.Own, b.Opponent));
            }

            // Round-away division check for Q=128 vs Q=16 contract.
            Assert.Equal(1L, TEv02Model.RoundAwayDiv(8, 16));
            Assert.Equal(-1L, TEv02Model.RoundAwayDiv(-8, 16));
            Assert.Equal(0L, TEv02Model.RoundAwayDiv(7, 16));
            Assert.Equal(0L, TEv02Model.RoundAwayDiv(-7, 16));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Ev02IndependentIntegerScorer_MatchesDevFixedAndDevRot0H2TieNeutralContract_AndFailsClosedOnUncertified()
    {
        string dir = CreateTempDir();
        try
        {
            var (u, valDir, valAtt, valExcl, trainDir, trainAtt, trainExcl) = TEv02Cmd.BuildSyntheticTrainAndValStreams(dir);
            var cfg = new TEv02StreamCfg(MinTrainStagePositions: 1, MinValStagePositions: 1);
            var stream = TEv02Loader.LoadStageRestricted(trainDir, trainAtt, trainExcl, valDir, valAtt, valExcl, u.Manifest, cfg);

            var folded = new TFolded(PatternSet.Stello16);
            byte[] stageOf = EvalWeights.EvenStages(60);
            int targetStage = stageOf[14];
            var stageFloats = new double[]?[60];
            stageFloats[targetStage] = new double[TReplay.TotalWeightCount(folded, true, true)];
            stageFloats[targetStage]![0] = 0.25;
            var ew = TEv02Frozen.BuildEvalWeightsFromStageFloats(folded, stageOf, 16, stageFloats, true, true);
            var (rec, l0Reloaded, _) = TEv02Frozen.ExportAndVerifyFrozenL0(
                "l0_score", dir, 0x57E1102027000001UL, stream.PreShuffleConsumptionSha256, ew, stageFloats,
                stream.Scalars.Select(s => (s.Own, s.Opponent)).ToList());

            var anchorLines = new (Board Parent, Player Side, TBoardKey Fam)[]
            {
                (u.TrainParent14, u.TrainParent14Side, u.ValDevExactFam),
                (u.TrainParent14Alt, u.TrainParent14AltSide, u.ValDevPlayFam),
                (Board.Initial, Player.Black, u.TrainFam1),
                (Board.Initial.Play(Player.Black, Square.Parse("d3")), Player.White, u.TrainFam2),
            };
            var groups = new List<TSibGroup>();
            var fams = new List<TBoardKey>();
            for (int i = 0; i < anchorLines.Length; i++)
            {
                var (g, _, _, _) = TCtl04Stream.MakeValidSibWithDistinctScores(anchorLines[i].Parent, anchorLines[i].Side, anchorLines[i].Fam, exact: true, baseDepth: 50, gameId: 800 + (ulong)i);
                groups.Add(g);
                fams.Add(anchorLines[i].Fam);
            }

            string sibPath = Path.Combine(dir, "anchor.sib");
            string tsvPath = Path.Combine(dir, "anchor_families.tsv");
            string certPath = Path.Combine(dir, "anchor_cert.json");
            TSibGroup.WriteAll(sibPath, groups);
            TCtl05Anchors.WriteRootFamiliesTsv(tsvPath, fams);

            var cert = new TCtl05Cert(
                SchemaVersion: TCtl05Anchors.CertSchemaVersion,
                BlockId: "DEV_ROT_0_SYN",
                AllowedRole: "VAL_DEV_PLAY",
                GeneratedUtc: DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                SibFileName: Path.GetFileName(sibPath),
                SibBytes: new FileInfo(sibPath).Length,
                SibSha256: TProvenance.FileSha256(sibPath).ToUpperInvariant(),
                FamiliesTsvFileName: Path.GetFileName(tsvPath),
                FamiliesTsvSha256: TProvenance.FileSha256(tsvPath).ToUpperInvariant(),
                RootCount: groups.Count,
                ChildCount: groups.Sum(g => g.Children.Length),
                DistinctFamilies: fams.Distinct().Count(),
                UncertifiedRoots: 0,
                OracleConflicts: 0,
                IncompleteLegalRoots: 0,
                RoleViolations: 0,
                DualOracleCertified: true,
                OracleAIdentity: "SYN_A",
                OracleBIdentity: "SYN_B",
                OracleAttemptsUsed: 0,
                PerRootDiscCounts: groups.GroupBy(g => (g.ChildDiscs - 1).ToString(CultureInfo.InvariantCulture)).ToDictionary(x => x.Key, x => x.Count()),
                CertContentSha256: "SYN_CERT_CONTENT");
            File.WriteAllText(certPath, JsonSerializer.Serialize(cert));

            var model = new TEv02Model(l0Reloaded, rec.BinSha256);
            var scoreRep = TEv02Scorer.EvaluateCertifiedAnchor(sibPath, tsvPath, certPath, TFamilyRole.ValDevPlay, "L0", model, bootstrapDraws: 2000);
            Assert.Equal(0, scoreRep.LeafOracleDiffs);
            Assert.Equal(4, scoreRep.RootCount);

            // Verify zero-residual reproduces exact h2 regret and zero delta.
            var zeroResPath = Path.Combine(dir, "zero.res");
            TEv02Residual.Save(zeroResPath, rec.BinSha256, 0x57E1102027000001UL, 16, 16, new short[TF16Geom.ExpectedTotalFoldedRows]);
            var zeroModel = new TEv02Model(l0Reloaded, rec.BinSha256, TEv02Residual.Load(zeroResPath, rec.BinSha256));
            var cmp = TEv02Scorer.EvaluateCertifiedAnchor(sibPath, tsvPath, certPath, TFamilyRole.ValDevPlay, "L0_zero", zeroModel, "L0", model, bootstrapDraws: 2000);
            Assert.Equal(0.0, cmp.PrimaryH2Bootstrap.PointEqualFamilyDiff);

            // Tie-neutral minimax parity check vs RegretMetrics.
            var b0 = groups[0].Children[0];
            Assert.Equal(
                TRegret.FixedPlacementMinimax(l0Reloaded, b0.Own, b0.Opponent, 2),
                model.FixedPlacementMinimax(b0.Own, b0.Opponent, 2));

            // Fail-closed: uncertified cert rejected.
            string badCertPath = Path.Combine(dir, "bad_cert.json");
            File.WriteAllText(badCertPath, JsonSerializer.Serialize(cert with { DualOracleCertified = false, UncertifiedRoots = 1 }));
            Assert.Equal(TFaultCode.InvalidLabel, Assert.Throws<TFaultEx>(() =>
                TEv02Scorer.EvaluateCertifiedAnchor(sibPath, tsvPath, badCertPath, TFamilyRole.ValDevPlay, "L0", model)).FaultCode);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    // =========================================================================
    // OS-PRE-2B: END-TO-END SYNTHETIC HOST-T-LAYOUT RUNNER TESTS (O-S-2027-01-01-26)
    // =========================================================================

    [Fact]
    public void Ev02HostTRunner_ReplayOnly_ReproducesBitIdenticalPreShuffleAndPerUpdateDigestsAcrossTwoPassesAndWorkers()
    {
        string dir = CreateTempDir();
        try
        {
            var layout = TEv02SynHostT.Build(dir);
            string deepArg = $"{layout.DeepTier1Dir};{layout.DeepS2Dir}";

            var opts1 = TEv02HostTOpts.ParseFromCli(TOptions.Parse([
                "--mode", "replay-only",
                "--manifests", layout.ManifestsDir,
                "--bg", layout.BgDir,
                "--deep", deepArg,
                "--seed", "0x57E1102027000001",
                "--discs", "14,15",
                "--workers", "1",
                "--updates", "4",
                "--schedule", "cosine",
                "--synthetic-fixture", "on",
            ]));

            var opts2 = TEv02HostTOpts.ParseFromCli(TOptions.Parse([
                "--mode", "replay-only",
                "--manifests", layout.ManifestsDir,
                "--bg", layout.BgDir,
                "--deep", deepArg,
                "--seed", "0x57E1102027000001",
                "--discs", "14,15",
                "--workers", "4",
                "--updates", "4",
                "--schedule", "cosine",
                "--synthetic-fixture", "on",
            ]));

            var r1 = TEv02HostTRunner.Execute(opts1);
            var r2 = TEv02HostTRunner.Execute(opts2);

            Assert.Equal("REPLAY_ONLY_VERIFIED_ZERO_DEFECTS", r1.Status);
            Assert.Equal(2, r1.CompletedStagesCount);
            Assert.Equal(8, r1.TotalUpdatesExecuted);
            Assert.Equal(r1.AggregatePreShuffleConsumptionSha256, r2.AggregatePreShuffleConsumptionSha256);
            Assert.Equal(r1.AggregatePerUpdateConsumptionSha256, r2.AggregatePerUpdateConsumptionSha256);

            for (int i = 0; i < r1.Stages.Count; i++)
            {
                Assert.Equal(r1.Stages[i].PreShuffleConsumptionSha256, r2.Stages[i].PreShuffleConsumptionSha256);
                Assert.Equal(r1.Stages[i].PerUpdateConsumptionSha256, r2.Stages[i].PerUpdateConsumptionSha256);
                Assert.True(r1.Stages[i].BgExcludedDirect >= 1); // Tier 0 test overlap excluded
                Assert.True(r1.Stages[i].DeepLabQuarantinedSentinel >= 1); // Midgame-sentinel exact quarantined
                Assert.True(r1.Stages[i].WholeGroupStrictUpgrades >= 1); // tier1 -> s2 whole-group upgrade
                Assert.True(r1.Stages[i].SibAsScalarOverlaps >= 1); // bg <-> .sib child overlap
                Assert.Equal("deep_val_dedup", r1.Stages[i].ValSourceMode);
                Assert.Equal(2, r1.Stages[i].ValEarlyStopRows);
                Assert.Equal(2, r1.Stages[i].ValEarlyStopExcludedByHigherTierBg);
            }

            string json = JsonSerializer.Serialize(r1, new JsonSerializerOptions { WriteIndented = true });
            TBlindSafety.AssertBlindSafeReport(json);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Ev02HostTRunner_L0_UninterruptedVsInterruptedResume_ProducesBitIdenticalBinRawAndConsumptionHash()
    {
        string dir = CreateTempDir();
        try
        {
            var layout = TEv02SynHostT.Build(dir);
            string deepArg = $"{layout.DeepTier1Dir};{layout.DeepS2Dir}";
            string unintDir = Path.Combine(dir, "out_unint");
            string resDir = Path.Combine(dir, "out_res");

            string[] baseArgs = [
                "--mode", "l0",
                "--manifests", layout.ManifestsDir,
                "--bg", layout.BgDir,
                "--deep", deepArg,
                "--seed", "0x57E1102027000001",
                "--discs", "14,15",
                "--workers", "2",
                "--updates", "4",
                "--update-mode", "touched-only",
                "--schedule", "cosine",
                "--warmup-steps", "1",
                "--lr", "0.02",
                "--min-lr", "0.002",
                "--l2-prior", "0.01",
                "--synthetic-fixture", "on",
            ];

            var unintOpts = TEv02HostTOpts.ParseFromCli(TOptions.Parse([.. baseArgs, "--out-dir", unintDir]));
            var unintRep = TEv02HostTRunner.Execute(unintOpts);
            Assert.Equal("L0_COMPLETED_VERIFIED", unintRep.Status);
            Assert.Equal(0, unintRep.IndependentOracleDiffs);
            Assert.True(unintRep.D4InvarianceVerified);
            Assert.Equal(8, unintRep.TotalUpdatesExecuted);

            // Segment 1: 2 updates (mid-stage D14) -> save checkpoint
            var seg1Opts = TEv02HostTOpts.ParseFromCli(TOptions.Parse([.. baseArgs, "--out-dir", resDir, "--max-updates-this-run", "2"]));
            var seg1 = TEv02HostTRunner.Execute(seg1Opts);
            Assert.Equal("PAUSED_CHECKPOINT_SAVED", seg1.Status);
            Assert.NotNull(seg1.SavedCheckpointFileName);
            string ckptPath = Path.Combine(resDir, seg1.SavedCheckpointFileName!);

            // Segment 2: 4 updates (finishes D14 + 2 updates into D15) -> save checkpoint
            var seg2Opts = TEv02HostTOpts.ParseFromCli(TOptions.Parse([.. baseArgs, "--out-dir", resDir, "--resume-ckpt", ckptPath, "--max-updates-this-run", "4"]));
            var seg2 = TEv02HostTRunner.Execute(seg2Opts);
            Assert.Equal("PAUSED_CHECKPOINT_SAVED", seg2.Status);
            Assert.Equal(1, seg2.ResumeCount);

            // Segment 3: finish remaining 2 updates of D15
            var seg3Opts = TEv02HostTOpts.ParseFromCli(TOptions.Parse([.. baseArgs, "--out-dir", resDir, "--resume-ckpt", ckptPath]));
            var seg3 = TEv02HostTRunner.Execute(seg3Opts);
            Assert.Equal("L0_COMPLETED_VERIFIED", seg3.Status);
            Assert.Equal(2, seg3.ResumeCount);

            Assert.Equal(unintRep.AggregatePreShuffleConsumptionSha256, seg3.AggregatePreShuffleConsumptionSha256);
            Assert.Equal(unintRep.AggregatePerUpdateConsumptionSha256, seg3.AggregatePerUpdateConsumptionSha256);
            Assert.Equal(unintRep.OutputBinSha256, seg3.OutputBinSha256);
            Assert.Equal(unintRep.OutputRawCacheSha256, seg3.OutputRawCacheSha256);
            Assert.Equal(unintRep.OutputFloatCkptSha256, seg3.OutputFloatCkptSha256);
            Assert.Equal(0, seg3.IndependentOracleDiffs);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Ev02HostTRunner_LPlusRefitAndLPlusF16_MatchUpdateBudgetsAndPerUpdateHash_AndEvalZeroOracleDiffs()
    {
        string dir = CreateTempDir();
        try
        {
            var layout = TEv02SynHostT.Build(dir);
            string deepArg = $"{layout.DeepTier1Dir};{layout.DeepS2Dir}";
            string l0Dir = Path.Combine(dir, "l0");
            string refitDir = Path.Combine(dir, "lplus_refit");
            string f16Dir = Path.Combine(dir, "lplus_f16");

            var l0Opts = TEv02HostTOpts.ParseFromCli(TOptions.Parse([
                "--mode", "l0", "--manifests", layout.ManifestsDir, "--bg", layout.BgDir, "--deep", deepArg,
                "--seed", "0x57E1102027000001", "--out-dir", l0Dir, "--discs", "14,15",
                "--workers", "2", "--updates", "4", "--schedule", "constant", "--synthetic-fixture", "on",
            ]));
            var l0Rep = TEv02HostTRunner.Execute(l0Opts);
            string l0Bin = Path.Combine(l0Dir, "l0.bin");
            string l0Sha = l0Rep.OutputBinSha256!;

            string[] sharedLp = [
                "--manifests", layout.ManifestsDir, "--bg", layout.BgDir, "--deep", deepArg,
                "--seed", "0x57E1102027000001", "--discs", "14,15",
                "--l0-bin", l0Bin, "--l0-sha256", l0Sha,
                "--workers", "2", "--updates", "4", "--update-mode", "touched-only",
                "--schedule", "cosine", "--warmup-steps", "1", "--lr", "0.015", "--min-lr", "0.002",
                "--synthetic-fixture", "on",
            ];

            var refitRep = TEv02HostTRunner.Execute(TEv02HostTOpts.ParseFromCli(TOptions.Parse(["--mode", "lplus-refit", "--out-dir", refitDir, .. sharedLp])));
            var f16Rep = TEv02HostTRunner.Execute(TEv02HostTOpts.ParseFromCli(TOptions.Parse(["--mode", "lplus-f16", "--out-dir", f16Dir, "--quant-scale-q", "16", .. sharedLp])));

            Assert.Equal("LPLUS_REFIT_COMPLETED_VERIFIED", refitRep.Status);
            Assert.Equal("LPLUS_F16_COMPLETED_VERIFIED", f16Rep.Status);
            Assert.Equal(refitRep.TotalUpdatesExecuted, f16Rep.TotalUpdatesExecuted);
            Assert.Equal(refitRep.AggregatePreShuffleConsumptionSha256, f16Rep.AggregatePreShuffleConsumptionSha256);
            Assert.Equal(refitRep.AggregatePerUpdateConsumptionSha256, f16Rep.AggregatePerUpdateConsumptionSha256);
            Assert.True(f16Rep.ZeroTickFoldParityVerified);
            Assert.Equal(0, refitRep.IndependentOracleDiffs);
            Assert.Equal(0, f16Rep.IndependentOracleDiffs);

            // Evaluate reloaded artifacts via independent integer scorer (ev02-eval path).
            EvalWeights l0Ew = EvalWeights.Load(l0Bin);
            string resPath = Path.Combine(f16Dir, "lplus_f16.res");
            string foldedPath = Path.Combine(f16Dir, "lplus_f16.folded.bin");
            var mL0 = new TEv02Model(l0Ew, l0Sha);
            var mStandalone = new TEv02Model(l0Ew, l0Sha, TEv02Residual.Load(resPath, l0Sha));
            var mFolded = new TEv02Model(EvalWeights.Load(foldedPath), f16Rep.OutputFoldedBinSha256!);
            var mRefit = new TEv02Model(EvalWeights.Load(Path.Combine(refitDir, "lplus_refit.bin")), refitRep.OutputBinSha256!);

            var repRefit = TEv02Scorer.EvaluateCertifiedAnchor(layout.AnchorSibPath, layout.AnchorFamiliesTsvPath, layout.AnchorCertJsonPath, TFamilyRole.ValDevExact, "lplus_refit", mRefit, "l0", mL0, bootstrapDraws: 500);
            var repStand = TEv02Scorer.EvaluateCertifiedAnchor(layout.AnchorSibPath, layout.AnchorFamiliesTsvPath, layout.AnchorCertJsonPath, TFamilyRole.ValDevExact, "lplus_f16_res", mStandalone, "l0", mL0, bootstrapDraws: 500);
            var repFold = TEv02Scorer.EvaluateCertifiedAnchor(layout.AnchorSibPath, layout.AnchorFamiliesTsvPath, layout.AnchorCertJsonPath, TFamilyRole.ValDevExact, "lplus_f16_fold", mFolded, "l0", mL0, bootstrapDraws: 500);

            Assert.Equal(0, repRefit.LeafOracleDiffs);
            Assert.Equal(0, repStand.LeafOracleDiffs);
            Assert.Equal(0, repFold.LeafOracleDiffs);
            Assert.Equal(repStand.MeanH2RegretA, repFold.MeanH2RegretA);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Ev02HostTRunner_FailClosed_RejectsTLockTamperMissingShardExclusionDisableWrongRoleAndBadCheckpoint()
    {
        string dir = CreateTempDir();
        try
        {
            var layout = TEv02SynHostT.Build(dir);
            string deepArg = $"{layout.DeepTier1Dir};{layout.DeepS2Dir}";
            string[] common = [
                "--mode", "replay-only", "--manifests", layout.ManifestsDir, "--bg", layout.BgDir, "--deep", deepArg,
                "--discs", "14,15", "--synthetic-fixture", "on",
            ];

            // Locked defaults & exclusion/role rejections.
            Assert.Equal(TFaultCode.ExclusionsDisabledOrMissing, Assert.Throws<TFaultEx>(() => TEv02HostTOpts.ParseFromCli(TOptions.Parse([.. common, "--disable-exclusions", "on"]))).FaultCode);
            Assert.Equal(TFaultCode.ExclusionsDisabledOrMissing, Assert.Throws<TFaultEx>(() => TEv02HostTOpts.ParseFromCli(TOptions.Parse([.. common, "--exclude-splits", "off"]))).FaultCode);
            Assert.Equal(TFaultCode.WrongRole, Assert.Throws<TFaultEx>(() => TEv02HostTOpts.ParseFromCli(TOptions.Parse([.. common, "--val-role", "VAL_DEV_EXACT"]))).FaultCode);
            Assert.Equal(TFaultCode.ProtectedRoleRequested, Assert.Throws<TFaultEx>(() => TEv02HostTOpts.ParseFromCli(TOptions.Parse([.. common, "--train-role", "TEST_SEALED"]))).FaultCode);
            Assert.Equal(TFaultCode.AttestationInvalid, Assert.Throws<TFaultEx>(() => TEv02HostTOpts.ParseFromCli(TOptions.Parse([.. common, "--max-per-discs", "2000000"]))).FaultCode);
            Assert.Equal(TFaultCode.AttestationInvalid, Assert.Throws<TFaultEx>(() => TEv02HostTOpts.ParseFromCli(TOptions.Parse([.. common, "--smooth", "2"]))).FaultCode);
            Assert.Equal(TFaultCode.AttestationInvalid, Assert.Throws<TFaultEx>(() => TEv02HostTOpts.ParseFromCli(TOptions.Parse([.. common, "--dedup", "off"]))).FaultCode);
            Assert.Equal(TFaultCode.AttestationInvalid, Assert.Throws<TFaultEx>(() => TEv02HostTOpts.ParseFromCli(TOptions.Parse([.. common, "--pair-focus-norm", "none"]))).FaultCode);
            Assert.Equal(TFaultCode.AttestationInvalid, Assert.Throws<TFaultEx>(() => TEv02HostTOpts.ParseFromCli(TOptions.Parse([.. common, "--set", "classic11"]))).FaultCode);
            Assert.Equal(TFaultCode.AttestationInvalid, Assert.Throws<TFaultEx>(() => TEv02HostTOpts.ParseFromCli(TOptions.Parse([.. common, "--units", "32"]))).FaultCode);
            Assert.Equal(TFaultCode.AttestationInvalid, Assert.Throws<TFaultEx>(() => TEv02HostTOpts.ParseFromCli(TOptions.Parse([.. common, "--total-stages", "15"]))).FaultCode);

            // Wrong --l0-sha256 rejected.
            string l0Dir = Path.Combine(dir, "l0_good");
            var l0Rep = TEv02HostTRunner.Execute(TEv02HostTOpts.ParseFromCli(TOptions.Parse([
                "--mode", "l0", "--manifests", layout.ManifestsDir, "--bg", layout.BgDir, "--deep", deepArg,
                "--seed", "0x57E1102027000001", "--out-dir", l0Dir, "--discs", "14", "--updates", "2",
                "--max-updates-this-run", "1", "--synthetic-fixture", "on",
            ])));
            string ckptPath = Path.Combine(l0Dir, l0Rep.SavedCheckpointFileName!);

            // Bad checkpoint: wrong seed & tampered byte.
            Assert.Equal(TFaultCode.InvalidProvenance, Assert.Throws<TFaultEx>(() => TEv02HostTRunner.Execute(TEv02HostTOpts.ParseFromCli(TOptions.Parse([
                "--mode", "l0", "--manifests", layout.ManifestsDir, "--bg", layout.BgDir, "--deep", deepArg,
                "--seed", "0x57E1102027000002", "--out-dir", l0Dir, "--discs", "14", "--updates", "2",
                "--resume-ckpt", ckptPath, "--synthetic-fixture", "on",
            ])))).FaultCode);

            string badCkpt = Path.Combine(dir, "tampered.ckpt");
            byte[] cb = File.ReadAllBytes(ckptPath);
            cb[cb.Length / 2] ^= 0x01;
            File.WriteAllBytes(badCkpt, cb);
            Assert.Equal(TFaultCode.ShardDigestMismatch, Assert.Throws<TFaultEx>(() => TEv02HostTRunner.Execute(TEv02HostTOpts.ParseFromCli(TOptions.Parse([
                "--mode", "l0", "--manifests", layout.ManifestsDir, "--bg", layout.BgDir, "--deep", deepArg,
                "--seed", "0x57E1102027000001", "--out-dir", l0Dir, "--discs", "14", "--updates", "2",
                "--resume-ckpt", badCkpt, "--synthetic-fixture", "on",
            ])))).FaultCode);

            // Tampered --l0-sha256 rejected on lplus-refit.
            var fullL0 = TEv02HostTRunner.Execute(TEv02HostTOpts.ParseFromCli(TOptions.Parse([
                "--mode", "l0", "--manifests", layout.ManifestsDir, "--bg", layout.BgDir, "--deep", deepArg,
                "--seed", "0x57E1102027000001", "--out-dir", Path.Combine(dir, "l0_full"), "--discs", "14", "--updates", "1",
                "--synthetic-fixture", "on",
            ])));
            Assert.Equal(TFaultCode.ShardDigestMismatch, Assert.Throws<TFaultEx>(() => TEv02HostTRunner.Execute(TEv02HostTOpts.ParseFromCli(TOptions.Parse([
                "--mode", "lplus-refit", "--manifests", layout.ManifestsDir, "--bg", layout.BgDir, "--deep", deepArg,
                "--seed", "0x57E1102027000001", "--out-dir", Path.Combine(dir, "lp_bad"), "--discs", "14", "--updates", "1",
                "--l0-bin", Path.Combine(dir, "l0_full", "l0.bin"), "--l0-sha256", new string('A', 64),
                "--synthetic-fixture", "on",
            ])))).FaultCode);
            _ = fullL0;

            // Missing deep VAL_EARLY_STOP at D15 rejected (no bg val fallback!).
            File.Delete(Path.Combine(layout.DeepTier1Dir, "new-validation-d15.lab"));
            File.Delete(Path.Combine(layout.DeepTier1Dir, "new-validation-d15.lab.prov"));
            Assert.Equal(TFaultCode.EmptyRequiredCell, Assert.Throws<TFaultEx>(() => TEv02HostTRunner.Execute(TEv02HostTOpts.ParseFromCli(TOptions.Parse([
                "--mode", "replay-only", "--manifests", layout.ManifestsDir, "--bg", layout.BgDir, "--deep", deepArg,
                "--discs", "15", "--synthetic-fixture", "on",
            ])))).FaultCode);

            // Missing required bg shard rejected.
            File.Delete(Path.Combine(layout.BgDir, "test-d14.bin"));
            Assert.Equal(TFaultCode.MissingShard, Assert.Throws<TFaultEx>(() =>
                TEv02HostTRunner.Execute(TEv02HostTOpts.ParseFromCli(TOptions.Parse(common)))).FaultCode);

            // Tampered T-LOCK manifests_sha256.txt rejected.
            string shaTxt = Path.Combine(layout.ManifestsDir, "manifests_sha256.txt");
            File.WriteAllText(shaTxt, File.ReadAllText(shaTxt).Replace("ply8_family_partition.tsv", "ply8_family_partition.tsv").Insert(0, "0000"));
            Assert.Equal(TFaultCode.ManifestDigestMismatch, Assert.Throws<TFaultEx>(() => TEv02HostTRunner.Execute(TEv02HostTOpts.ParseFromCli(TOptions.Parse([
                "--mode", "replay-only", "--manifests", layout.ManifestsDir, "--bg", layout.BgDir, "--deep", deepArg,
                "--discs", "15", "--synthetic-fixture", "on",
            ])))).FaultCode);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    // =========================================================================
    // OS-PRE-2C: EV02-REPLAY-DEFECT-01 REGRESSION COVERAGE (O-S-2027-01-01-27)
    // =========================================================================

    [Fact]
    public void Ev02HostTRunner_ValEarlyStop_ExcludesTier0AndTier2NonTrainBgCollisionsOnDeepAndBgDiscs()
    {
        string dir = CreateTempDir();
        try
        {
            var layout = TEv02SynHostT.Build(dir);
            string deepArg = $"{layout.DeepTier1Dir};{layout.DeepS2Dir}";

            var optsW1 = TEv02HostTOpts.ParseFromCli(TOptions.Parse([
                "--mode", "replay-only",
                "--manifests", layout.ManifestsDir,
                "--bg", layout.BgDir,
                "--deep", deepArg,
                "--seed", "0x57E1102027000001",
                "--discs", "14,15,59",
                "--workers", "1",
                "--updates", "3",
                "--schedule", "cosine",
                "--synthetic-fixture", "on",
            ]));
            var optsW4 = TEv02HostTOpts.ParseFromCli(TOptions.Parse([
                "--mode", "replay-only",
                "--manifests", layout.ManifestsDir,
                "--bg", layout.BgDir,
                "--deep", deepArg,
                "--seed", "0x57E1102027000001",
                "--discs", "14,15,59",
                "--workers", "4",
                "--updates", "3",
                "--schedule", "cosine",
                "--synthetic-fixture", "on",
            ]));

            var r1 = TEv02HostTRunner.Execute(optsW1);
            var r4 = TEv02HostTRunner.Execute(optsW4);

            Assert.Equal("REPLAY_ONLY_VERIFIED_ZERO_DEFECTS", r1.Status);
            Assert.Equal(3, r1.CompletedStagesCount);
            Assert.Equal(9, r1.TotalUpdatesExecuted);
            Assert.Equal(r1.AggregatePreShuffleConsumptionSha256, r4.AggregatePreShuffleConsumptionSha256);
            Assert.Equal(r1.AggregatePerUpdateConsumptionSha256, r4.AggregatePerUpdateConsumptionSha256);

            for (int i = 0; i < r1.Stages.Count; i++)
            {
                Assert.Equal(r1.Stages[i].PreShuffleConsumptionSha256, r4.Stages[i].PreShuffleConsumptionSha256);
                Assert.Equal(r1.Stages[i].PerUpdateConsumptionSha256, r4.Stages[i].PerUpdateConsumptionSha256);
            }

            var s14 = r1.Stages[0];
            var s15 = r1.Stages[1];
            var s59 = r1.Stages[2];

            foreach (var sd in new[] { s14, s15 })
            {
                Assert.Equal("deep_val_dedup", sd.ValSourceMode);
                Assert.Equal(2, sd.ValEarlyStopRows);
                Assert.Equal(2, sd.ValEarlyStopExcludedByHigherTierBg);
                Assert.Equal(1, sd.BgExcludedDirect);
                Assert.Equal(1, sd.DeepLabQuarantinedSentinel);
                Assert.Equal(1, sd.WholeGroupStrictUpgrades);
            }

            Assert.Equal(59, s59.Discs);
            Assert.Equal("bg_only_val_expected_D59_63", s59.ValSourceMode);
            Assert.Equal(2, s59.ValEarlyStopRows);
            Assert.Equal(2, s59.ValEarlyStopExcludedByHigherTierBg);
            Assert.Equal(1, s59.BgExcludedDirect);
            Assert.Equal(3, s59.UniqueScalarSurvivors);

            string json = JsonSerializer.Serialize(r1, new JsonSerializerOptions { WriteIndented = true });
            TBlindSafety.AssertBlindSafeReport(json);

            // Zero-leak fail-closed proof (deep D14): keep ONLY the 2 planted Tier 0 + Tier 2 colliding rows.
            string d14Lab = Path.Combine(layout.DeepTier1Dir, "new-validation-d14.lab");
            var allD14Lab = TLabeledData.ReadSamples(d14Lab);
            var allD14Prov = TProvenanceRecord.ReadAll(d14Lab + ".prov");
            Assert.Equal(4, allD14Lab.Length);
            TSynUniverse.WriteLabPair(d14Lab, allD14Lab[2..], allD14Prov[2..]);
            Assert.Equal(TFaultCode.EmptyRequiredCell, Assert.Throws<TFaultEx>(() =>
                TEv02HostTRunner.Execute(TEv02HostTOpts.ParseFromCli(TOptions.Parse([
                    "--mode", "replay-only", "--manifests", layout.ManifestsDir, "--bg", layout.BgDir, "--deep", deepArg,
                    "--seed", "0x57E1102027000001", "--discs", "14", "--updates", "1", "--synthetic-fixture", "on",
                ])))).FaultCode);

            // Zero-leak fail-closed proof (bg D59): keep ONLY the 2 planted Tier 0 + Tier 2 colliding rows.
            string d59Val = Path.Combine(layout.BgDir, "validation-d59.bin");
            byte[] d59Bytes = File.ReadAllBytes(d59Val);
            var d59Samples = new TSample[d59Bytes.Length / TSample.Bytes];
            for (int i = 0; i < d59Samples.Length; i++)
            {
                d59Samples[i] = TSample.Read(d59Bytes.AsSpan(i * TSample.Bytes, TSample.Bytes));
            }

            var d59Provs = TProvenanceRecord.ReadAll(d59Val + ".prov");
            Assert.Equal(4, d59Samples.Length);
            TSynUniverse.WriteBinPair(d59Val, d59Samples[2..], d59Provs[2..]);
            Assert.Equal(TFaultCode.EmptyRequiredCell, Assert.Throws<TFaultEx>(() =>
                TEv02HostTRunner.Execute(TEv02HostTOpts.ParseFromCli(TOptions.Parse([
                    "--mode", "replay-only", "--manifests", layout.ManifestsDir, "--bg", layout.BgDir, "--deep", deepArg,
                    "--seed", "0x57E1102027000001", "--discs", "59", "--updates", "1", "--synthetic-fixture", "on",
                ])))).FaultCode);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    // =========================================================================
    // OS-PRE-2D: DETERMINISTIC PARALLEL EVALBATCH & WORKER INVARIANCE (O-S-2027-01-01-28)
    // =========================================================================

    private static (TEv02Scalar[] Scalars, TEv02Group[] Groups, TEv02Scalar[] ValRows, double[] InitWeights)
        BuildSyntheticMultiBlockWorkload(
            int scalarCount,
            int groupCount,
            int valCount,
            int paramCount,
            int featureStride,
            bool injectDuplicateKeys,
            int seed = 20270228)
    {
        var rng = new Random(seed);
        var initW = new double[paramCount];
        for (int j = 0; j < paramCount; j++)
        {
            initW[j] = (rng.NextDouble() - 0.5) * 0.2;
        }

        // Reserve last 64 coords to be pair-only or untouched so TouchedOnly vs Dense & PairOnly touches are exercised.
        int scalarParamCap = Math.Max(32, paramCount - 64);

        var scalars = new TEv02Scalar[scalarCount];
        for (int i = 0; i < scalarCount; i++)
        {
            var feats = new int[featureStride];
            for (int f = 0; f < featureStride; f++)
            {
                feats[f] = rng.Next(scalarParamCap);
            }

            // Inject repeated feature indices inside individual examples.
            if (featureStride >= 4 && (i & 7) == 0)
            {
                feats[1] = feats[0];
                feats[3] = feats[0];
            }

            long origRowIdx = i;
            int dirIdx = (i % 5) - 1; // exercises -1 (bg) and 0..3 (deep dirs)
            int shardIdx = i % 17;
            if (injectDuplicateKeys && (i % 997 == 0) && i >= 997)
            {
                // Intentionally duplicate an earlier canonical (DirIdx, ShardIdx, OriginalRowIdx) key!
                origRowIdx = scalars[i - 997].OriginalRowIdx;
                dirIdx = scalars[i - 997].DirIdx;
                shardIdx = scalars[i - 997].ShardIdx;
            }

            double basePred = (i % 503 == 0) ? 80.0 : (i % 509 == 0) ? -80.0 : ((rng.NextDouble() - 0.5) * 2.0);
            double weight = (i % 1009 == 0) ? 0.0 : (1.0 + (i % 4));
            double target = (rng.NextDouble() - 0.5) * 20.0;

            scalars[i] = new TEv02Scalar(dirIdx, shardIdx, origRowIdx, 12, feats, basePred, target, weight);
        }

        var groups = new TEv02Group[groupCount];
        for (int g = 0; g < groupCount; g++)
        {
            int childCount = 3 + (g % 3); // 3..5 children
            var cSquares = new byte[childCount];
            var cOwns = new ulong[childCount];
            var cOpps = new ulong[childCount];
            var cFeats = new int[childCount][];
            var cBase = new double[childCount];

            for (int c = 0; c < childCount; c++)
            {
                cSquares[c] = (byte)(c * 3 + 1);
                var cf = new int[featureStride];
                for (int f = 0; f < featureStride; f++)
                {
                    cf[f] = rng.Next(scalarParamCap);
                }

                // Touch pair-only coordinates [scalarParamCap .. scalarParamCap + 31].
                if (c == 0 && paramCount > scalarParamCap + 32)
                {
                    cf[0] = scalarParamCap + (g % 32);
                }

                // Inject repeated features in child.
                if (featureStride >= 3)
                {
                    cf[2] = cf[1];
                }

                cFeats[c] = cf;
                cBase[c] = (g % 199 == 0 && c == 0) ? 90.0 : (rng.NextDouble() - 0.5);
            }

            // Every 53rd group has identical child 0 and child 1 multiset (permuted) to exercise zero-net-diff pairs!
            if (g % 53 == 0 && childCount >= 2)
            {
                cFeats[1] = cFeats[0].Reverse().ToArray();
            }

            TEv02LocalPair[] pairs;
            if (g % 41 == 0)
            {
                // Zero-pair group!
                pairs = [];
            }
            else
            {
                var pList = new List<TEv02LocalPair>();
                for (int a = 0; a < childCount; a++)
                {
                    for (int b = a + 1; b < childCount; b++)
                    {
                        double lam = (g % 37 == 0 && a == 0 && b == 1) ? 0.0 : (0.25 + 0.1 * ((a + b) % 3));
                        double diffT = (rng.NextDouble() - 0.5) * 12.0;
                        pList.Add(new TEv02LocalPair(a, b, diffT, lam));
                    }
                }

                pairs = pList.ToArray();
            }

            groups[g] = new TEv02Group(
                DirIdx: g % 4,
                ShardIdx: g % 11,
                OriginalGroupIdx: g,
                StageDest: 12,
                ParentOwn: (ulong)(g + 1) * 0x9E3779B97F4A7C15UL,
                ParentOpp: (ulong)(g + 7) * 0xBF58476D1CE4E5B9UL,
                ChildSquares: cSquares,
                ChildOwns: cOwns,
                ChildOpps: cOpps,
                ChildFeatureIndices: cFeats,
                ChildBasePredDiscs: cBase,
                Pairs: pairs);
        }

        var valRows = new TEv02Scalar[valCount];
        for (int i = 0; i < valCount; i++)
        {
            var feats = new int[featureStride];
            for (int f = 0; f < featureStride; f++)
            {
                feats[f] = rng.Next(scalarParamCap);
            }

            valRows[i] = new TEv02Scalar(1, 0, i, 12, feats, 0.0, (rng.NextDouble() - 0.5) * 16.0, 1.0);
        }

        return (scalars, groups, valRows, initW);
    }

    private static (
        double Loss, double[] Grad, bool[] ScalarTouched, bool[] PairTouched, bool[] AnyTouched,
        long ZeroScalars, long ZeroPairGroups, long ZeroPairs, long PairOnlyCount,
        string OracleStepHashHex)
        NaiveSequentialEvaluateAndHashOracle(
            string preShuffleSha,
            ulong seed,
            long stepIndex,
            int epoch,
            double lr,
            int paramCount,
            double[] weights,
            TEv02Scalar[] scalars,
            TEv02Group[] groups,
            double l2Prior,
            double? clipPred,
            double? gradClipNorm,
            TEv02Update updateMode,
            int[]? scalarSyms = null,
            int[]? groupSyms = null,
            Func<TEv02Scalar, int, int[]>? scalarTransform = null,
            Func<TEv02Group, int, (ulong ParentOwn, ulong ParentOpp, byte[] ChildSquares, int[][] ChildFeatures)>? groupTransform = null)
    {
        var grad = new double[paramCount];
        var scalarTouched = new bool[paramCount];
        var pairTouched = new bool[paramCount];
        var anyTouched = new bool[paramCount];
        double loss = 0.0;
        long zeroS = 0, zeroPG = 0, zeroP = 0;
        double clipLimit = clipPred ?? double.PositiveInfinity;
        bool hasClip = clipPred.HasValue;

        var repMap = new Dictionary<(int, int, long), int>(scalars.Length);
        for (int i = 0; i < scalars.Length; i++)
        {
            var k = (scalars[i].DirIdx, scalars[i].ShardIdx, scalars[i].OriginalRowIdx);
            repMap[k] = repMap.GetValueOrDefault(k) + 1;
        }

        byte[] chain = SHA256.HashData(Encoding.UTF8.GetBytes($"EV02_PER_UPDATE_V1|{preShuffleSha.ToUpperInvariant()}|{seed:x16}"));
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(chain);
        Span<byte> hdr = stackalloc byte[28];
        BinaryPrimitives.WriteInt64LittleEndian(hdr[0..], stepIndex);
        BinaryPrimitives.WriteInt32LittleEndian(hdr[8..], epoch);
        BinaryPrimitives.WriteInt64LittleEndian(hdr[12..], BitConverter.DoubleToInt64Bits(lr));
        BinaryPrimitives.WriteInt32LittleEndian(hdr[20..], scalars.Length);
        BinaryPrimitives.WriteInt32LittleEndian(hdr[24..], groups.Length);
        hash.AppendData(hdr);

        Span<byte> sb = stackalloc byte[45];
        for (int i = 0; i < scalars.Length; i++)
        {
            var ex = scalars[i];
            int sym = scalarSyms is not null ? scalarSyms[i] : 0;
            int[] feat = (sym != 0 && scalarTransform is not null) ? scalarTransform(ex, sym) : ex.FeatureIndices;

            double rawPred = ex.BasePredDiscs;
            for (int f = 0; f < feat.Length; f++) rawPred += weights[feat[f]];
            double pred = hasClip ? Math.Clamp(rawPred, -clipLimit, clipLimit) : rawPred;
            double diff = pred - ex.TargetDiscs;
            if (ex.Weight > 0.0) loss += 0.5 * ex.Weight * diff * diff;
            bool inside = !hasClip || (rawPred >= -clipLimit && rawPred <= clipLimit);
            bool contrib = ex.Weight > 0.0 && feat.Length > 0 && inside;
            if (!contrib) zeroS++;
            if (ex.Weight > 0.0 && inside)
            {
                double gPred = ex.Weight * diff;
                for (int f = 0; f < feat.Length; f++)
                {
                    int idx = feat[f];
                    grad[idx] += gPred;
                    scalarTouched[idx] = true;
                    anyTouched[idx] = true;
                }
            }

            int rep = repMap[(ex.DirIdx, ex.ShardIdx, ex.OriginalRowIdx)];
            BinaryPrimitives.WriteInt32LittleEndian(sb[0..], ex.DirIdx);
            BinaryPrimitives.WriteInt32LittleEndian(sb[4..], ex.ShardIdx);
            BinaryPrimitives.WriteInt64LittleEndian(sb[8..], ex.OriginalRowIdx);
            BinaryPrimitives.WriteInt32LittleEndian(sb[16..], ex.StageDest);
            BinaryPrimitives.WriteInt32LittleEndian(sb[20..], sym);
            BinaryPrimitives.WriteInt32LittleEndian(sb[24..], rep);
            BinaryPrimitives.WriteInt64LittleEndian(sb[28..], BitConverter.DoubleToInt64Bits(ex.TargetDiscs));
            BinaryPrimitives.WriteInt64LittleEndian(sb[36..], BitConverter.DoubleToInt64Bits(ex.Weight));
            sb[44] = contrib ? (byte)1 : (byte)0;
            hash.AppendData(sb);
        }

        var deltaScratch = new int[paramCount];
        var touchedList = new List<int>(64);
        Span<byte> gb = stackalloc byte[52];
        Span<byte> pb = stackalloc byte[24];
        for (int g = 0; g < groups.Length; g++)
        {
            var grp = groups[g];
            int sym = groupSyms is not null ? groupSyms[g] : 0;
            ulong pOwn = grp.ParentOwn, pOpp = grp.ParentOpp;
            byte[] cSq = grp.ChildSquares;
            int[][] cFeats = grp.ChildFeatureIndices;
            if (sym != 0 && groupTransform is not null)
            {
                (pOwn, pOpp, cSq, cFeats) = groupTransform(grp, sym);
            }

            int cn = cFeats.Length;
            var cPred = new double[cn];
            var cIn = new bool[cn];
            for (int c = 0; c < cn; c++)
            {
                double p = grp.ChildBasePredDiscs[c];
                for (int f = 0; f < cFeats[c].Length; f++) p += weights[cFeats[c][f]];
                cPred[c] = hasClip ? Math.Clamp(p, -clipLimit, clipLimit) : p;
                cIn[c] = !hasClip || (p >= -clipLimit && p <= clipLimit);
            }

            if (grp.Pairs.Length == 0) zeroPG++;
            int nzInGrp = 0;
            for (int pi = 0; pi < grp.Pairs.Length; pi++)
            {
                var pair = grp.Pairs[pi];
                int[] fA = cFeats[pair.LocalA], fB = cFeats[pair.LocalB];
                touchedList.Clear();
                for (int f = 0; f < fA.Length; f++) { int idx = fA[f]; if (deltaScratch[idx] == 0) touchedList.Add(idx); deltaScratch[idx]++; }
                for (int f = 0; f < fB.Length; f++) { int idx = fB[f]; if (deltaScratch[idx] == 0) touchedList.Add(idx); deltaScratch[idx]--; }
                bool anyNet = false;
                for (int t = 0; t < touchedList.Count; t++) { int idx = touchedList[t]; if (deltaScratch[idx] != 0) anyNet = true; deltaScratch[idx] = 0; }

                if (pair.Lambda > 0.0)
                {
                    double diff = (cPred[pair.LocalA] - cPred[pair.LocalB]) - pair.DiffTarget;
                    loss += 0.5 * pair.Lambda * diff * diff;
                    bool okA = cIn[pair.LocalA], okB = cIn[pair.LocalB];
                    if (anyNet && (okA || okB)) nzInGrp++; else zeroP++;
                    if (okA) { double gA = pair.Lambda * diff; for (int f = 0; f < fA.Length; f++) { int idx = fA[f]; grad[idx] += gA; pairTouched[idx] = true; anyTouched[idx] = true; } }
                    if (okB) { double gB = -pair.Lambda * diff; for (int f = 0; f < fB.Length; f++) { int idx = fB[f]; grad[idx] += gB; pairTouched[idx] = true; anyTouched[idx] = true; } }
                }
                else
                {
                    zeroP++;
                }
            }

            BinaryPrimitives.WriteInt32LittleEndian(gb[0..], grp.DirIdx);
            BinaryPrimitives.WriteInt32LittleEndian(gb[4..], grp.ShardIdx);
            BinaryPrimitives.WriteInt64LittleEndian(gb[8..], grp.OriginalGroupIdx);
            BinaryPrimitives.WriteInt32LittleEndian(gb[16..], grp.StageDest);
            BinaryPrimitives.WriteInt32LittleEndian(gb[20..], sym);
            BinaryPrimitives.WriteUInt64LittleEndian(gb[24..], pOwn);
            BinaryPrimitives.WriteUInt64LittleEndian(gb[32..], pOpp);
            BinaryPrimitives.WriteInt32LittleEndian(gb[40..], cSq.Length);
            BinaryPrimitives.WriteInt32LittleEndian(gb[44..], grp.Pairs.Length);
            BinaryPrimitives.WriteInt32LittleEndian(gb[48..], nzInGrp);
            hash.AppendData(gb);
            hash.AppendData(cSq);
            for (int pi = 0; pi < grp.Pairs.Length; pi++)
            {
                var p = grp.Pairs[pi];
                BinaryPrimitives.WriteInt32LittleEndian(pb[0..], p.LocalA);
                BinaryPrimitives.WriteInt32LittleEndian(pb[4..], p.LocalB);
                BinaryPrimitives.WriteInt64LittleEndian(pb[8..], BitConverter.DoubleToInt64Bits(p.DiffTarget));
                BinaryPrimitives.WriteInt64LittleEndian(pb[16..], BitConverter.DoubleToInt64Bits(p.Lambda));
                hash.AppendData(pb);
            }
        }

        if (l2Prior > 0.0)
        {
            for (int j = 0; j < paramCount; j++)
            {
                loss += 0.5 * l2Prior * weights[j] * weights[j];
                if (updateMode == TEv02Update.DenseAdamW || anyTouched[j]) grad[j] += l2Prior * weights[j];
            }
        }

        long pairOnly = 0;
        for (int j = 0; j < paramCount; j++) if (pairTouched[j] && !scalarTouched[j]) pairOnly++;

        double normSq = 0.0;
        for (int j = 0; j < paramCount; j++) if (updateMode == TEv02Update.DenseAdamW || anyTouched[j]) normSq += grad[j] * grad[j];
        double preNorm = Math.Sqrt(normSq);
        if (gradClipNorm.HasValue && preNorm > gradClipNorm.Value)
        {
            double sc = gradClipNorm.Value / preNorm;
            for (int j = 0; j < paramCount; j++) if (updateMode == TEv02Update.DenseAdamW || anyTouched[j]) grad[j] *= sc;
        }

        string hex = Convert.ToHexString(hash.GetHashAndReset());
        return (loss, grad, scalarTouched, pairTouched, anyTouched, zeroS, zeroPG, zeroP, pairOnly, hex);
    }

    [Fact]
    public void Ev02ParallelEvaluateBatch_WorkerCountBitInvariance_AndSequentialFpReference()
    {
        const int P = 4096;
        string streamSha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("EV02_OSPRE2D_MULTIBLOCK_V1")));

        // 1. Single-block exact 0-ULP bit-identity vs naive sequential reference (N <= 65,536, G <= 256).
        var (sSmall, gSmall, _, wSmall) = BuildSyntheticMultiBlockWorkload(
            scalarCount: 1024, groupCount: 120, valCount: 64, paramCount: P, featureStride: 67, injectDuplicateKeys: true, seed: 101);
        var refSmall = NaiveSequentialEvaluateAndHashOracle(
            streamSha, 0x1234UL, 1, 0, 0.05, P, wSmall, sSmall, gSmall, 0.01, 64.0, 50.0, TEv02Update.TouchedOnlyRowStepAdamW);
        var evSmall = TEv02Eval.EvaluateBatch(P, wSmall, sSmall, gSmall, 0.01, 64.0, 50.0, TEv02Update.TouchedOnlyRowStepAdamW, workers: 4);

        Assert.Equal(BitConverter.DoubleToInt64Bits(refSmall.Loss), BitConverter.DoubleToInt64Bits(evSmall.Loss));
        Assert.Equal(refSmall.ZeroScalars, evSmall.ZeroUpdateScalarRows);
        Assert.Equal(refSmall.ZeroPairGroups, evSmall.ZeroPairGroups);
        Assert.Equal(refSmall.ZeroPairs, evSmall.ZeroUpdatePairs);
        Assert.Equal(refSmall.PairOnlyCount, evSmall.PairOnlyTouchedIndices);
        for (int j = 0; j < P; j++)
        {
            Assert.Equal(BitConverter.DoubleToInt64Bits(refSmall.Grad[j]), BitConverter.DoubleToInt64Bits(evSmall.Gradient[j]));
            Assert.Equal(refSmall.ScalarTouched[j], evSmall.ScalarTouched[j]);
            Assert.Equal(refSmall.PairTouched[j], evSmall.PairTouched[j]);
            Assert.Equal(refSmall.AnyTouched[j], evSmall.AnyTouched[j]);
        }

        // 2. Multi-block (N = 210,000 > 200,000, G = 2,100 > 2,000, Val = 20,000 > 16,384) FP accuracy vs sequential reference
        //    AND strict w=1 == w=2 == w=4 == w=8 bit-invariance across TouchedOnly/Dense x FullBatch/MiniBatch!
        var (sBig, gBig, vBig, wBig) = BuildSyntheticMultiBlockWorkload(
            scalarCount: 210_000, groupCount: 2_100, valCount: 20_000, paramCount: P, featureStride: 24, injectDuplicateKeys: true, seed: 202);

        var refBig = NaiveSequentialEvaluateAndHashOracle(
            streamSha, 0x57E1102027000001UL, 1, 0, 0.05, P, wBig, sBig, gBig, 0.01, 64.0, 200.0, TEv02Update.TouchedOnlyRowStepAdamW);
        var evBigW1 = TEv02Eval.EvaluateBatch(P, wBig, sBig, gBig, 0.01, 64.0, 200.0, TEv02Update.TouchedOnlyRowStepAdamW, workers: 1);
        var evBigW4 = TEv02Eval.EvaluateBatch(P, wBig, sBig, gBig, 0.01, 64.0, 200.0, TEv02Update.TouchedOnlyRowStepAdamW, workers: 4);
        var evBigW8 = TEv02Eval.EvaluateBatch(P, wBig, sBig, gBig, 0.01, 64.0, 200.0, TEv02Update.TouchedOnlyRowStepAdamW, workers: 8);

        double maxAbsGradDiff = 0.0;
        for (int j = 0; j < P; j++)
        {
            double diff = Math.Abs(evBigW1.Gradient[j] - refBig.Grad[j]);
            if (diff > maxAbsGradDiff) maxAbsGradDiff = diff;

            // w=1 == w=4 == w=8 strictly 0-ULP bit-identical!
            Assert.Equal(BitConverter.DoubleToInt64Bits(evBigW1.Gradient[j]), BitConverter.DoubleToInt64Bits(evBigW4.Gradient[j]));
            Assert.Equal(BitConverter.DoubleToInt64Bits(evBigW1.Gradient[j]), BitConverter.DoubleToInt64Bits(evBigW8.Gradient[j]));
            Assert.Equal(refBig.ScalarTouched[j], evBigW1.ScalarTouched[j]);
            Assert.Equal(refBig.PairTouched[j], evBigW1.PairTouched[j]);
            Assert.Equal(refBig.AnyTouched[j], evBigW1.AnyTouched[j]);
        }

        Assert.True(maxAbsGradDiff <= 1e-12, $"Multi-block gradient max_abs_diff {maxAbsGradDiff:E3} exceeded 1e-12.");
        double relLossDiff = Math.Abs(evBigW1.Loss - refBig.Loss) / Math.Max(1.0, Math.Abs(refBig.Loss));
        Assert.True(relLossDiff <= 1e-12, $"Multi-block loss rel diff {relLossDiff:E3} exceeded 1e-12.");
        Assert.Equal(BitConverter.DoubleToInt64Bits(evBigW1.Loss), BitConverter.DoubleToInt64Bits(evBigW4.Loss));
        Assert.Equal(BitConverter.DoubleToInt64Bits(evBigW1.Loss), BitConverter.DoubleToInt64Bits(evBigW8.Loss));
        Assert.Equal(refBig.ZeroScalars, evBigW1.ZeroUpdateScalarRows);
        Assert.Equal(refBig.ZeroPairGroups, evBigW1.ZeroPairGroups);
        Assert.Equal(refBig.ZeroPairs, evBigW1.ZeroUpdatePairs);
        Assert.Equal(refBig.PairOnlyCount, evBigW1.PairOnlyTouchedIndices);

        // Verify PerUpdateConsumptionTracker.RecordStep matches independent byte-by-byte oracle bit-identically!
        var trackerBig = new TEv02Tracker(streamSha, 0x57E1102027000001UL);
        trackerBig.RecordStep(1, 0, 0.05, evBigW8.ScalarEntries, evBigW8.GroupEntries,
            evBigW8.ZeroUpdateScalarRows, evBigW8.ZeroPairGroups, evBigW8.ZeroUpdatePairs, evBigW8.PairOnlyTouchedIndices);
        Assert.Equal(refBig.OracleStepHashHex, trackerBig.CurrentDigestSha256);

        // Matrix: (TouchedOnly, Dense) x (FullBatch, MiniBatch) across workers = 1, 2, 4, 8!
        var modes = new[] { TEv02Update.TouchedOnlyRowStepAdamW, TEv02Update.DenseAdamW };
        var batchSettings = new (int Sbs, int Gbs)[] { (0, 0), (140_000, 600) };
        int[] workerCounts = [1, 2, 4, 8];

        foreach (TEv02Update mode in modes)
        {
            foreach (var (sbs, gbs) in batchSettings)
            {
                var cfg = new TEv02OptCfg(
                    Seed: 0x57E1102027000001UL,
                    UpdateMode: mode,
                    BaseLr: 0.03,
                    MinLr: 0.005,
                    ScheduleKind: TEv02Sched.CosineWithWarmup,
                    WarmupSteps: 1,
                    TotalSteps: 3,
                    WeightDecay: 0.01,
                    L2Prior: 0.01,
                    ClipPred: 64.0,
                    GradClipNorm: 150.0,
                    ScalarBatchSize: sbs,
                    GroupBatchSize: gbs);

                TEv02Sess? baseline = null;
                foreach (int w in workerCounts)
                {
                    var sess = new TEv02Sess(cfg, streamSha, P, sBig, gBig, vBig, wBig, workers: w);
                    sess.RunSteps(3);
                    if (baseline is null)
                    {
                        baseline = sess;
                    }
                    else
                    {
                        Assert.True(
                            TEv02Sess.AreStatesBitIdentical(baseline, sess, out string? reason),
                            $"Worker invariance failed for mode={mode}, sbs={sbs}, gbs={gbs}, w=1 vs w={w}: {reason}");
                        Assert.Equal(baseline.ConsumptionTracker.TotalScalarConsumptions, sess.ConsumptionTracker.TotalScalarConsumptions);
                        Assert.Equal(baseline.ConsumptionTracker.ZeroUpdateScalarConsumptions, sess.ConsumptionTracker.ZeroUpdateScalarConsumptions);
                        Assert.Equal(baseline.ConsumptionTracker.TotalParentGroupConsumptions, sess.ConsumptionTracker.TotalParentGroupConsumptions);
                        Assert.Equal(baseline.ConsumptionTracker.ZeroPairGroupConsumptions, sess.ConsumptionTracker.ZeroPairGroupConsumptions);
                        Assert.Equal(baseline.ConsumptionTracker.TotalReliablePairConsumptions, sess.ConsumptionTracker.TotalReliablePairConsumptions);
                        Assert.Equal(baseline.ConsumptionTracker.ZeroUpdatePairConsumptions, sess.ConsumptionTracker.ZeroUpdatePairConsumptions);
                        Assert.Equal(baseline.ConsumptionTracker.PairOnlyWeightTouchCount, sess.ConsumptionTracker.PairOnlyWeightTouchCount);
                    }
                }
            }
        }
    }

    [Fact]
    public void Ev02ParallelSession_MultiSegmentRestart477_BitIdenticalAcrossMixedWorkerCounts()
    {
        const int P = 2048;
        string streamSha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("EV02_OSPRE2D_RESTART_477_V1")));
        var (sBig, gBig, vBig, wBig) = BuildSyntheticMultiBlockWorkload(
            scalarCount: 205_000, groupCount: 2_050, valCount: 18_000, paramCount: P, featureStride: 16, injectDuplicateKeys: true, seed: 303);

        string dir = CreateTempDir();
        try
        {
            foreach (TEv02Update mode in new[] { TEv02Update.TouchedOnlyRowStepAdamW, TEv02Update.DenseAdamW })
            {
                var cfg = new TEv02OptCfg(
                    Seed: 0x57E1102027000002UL,
                    UpdateMode: mode,
                    BaseLr: 0.04,
                    MinLr: 0.002,
                    ScheduleKind: TEv02Sched.CosineWithWarmup,
                    WarmupSteps: 3,
                    TotalSteps: 18,
                    WeightDecay: 0.02,
                    L2Prior: 0.01,
                    ClipPred: 64.0,
                    GradClipNorm: 100.0,
                    ScalarBatchSize: 135_000,
                    GroupBatchSize: 700);

                // Uninterrupted 18 steps at w = 2.
                var unint = new TEv02Sess(cfg, streamSha, P, sBig, gBig, vBig, wBig, workers: 2);
                unint.RunSteps(18);

                // Interrupted 4 (w=4) + 7 (w=1) + 7 (w=8) == 18 steps across differing worker counts!
                string ckptPath = Path.Combine(dir, $"ckpt_{mode}.bin");
                var seg = new TEv02Sess(cfg, streamSha, P, sBig, gBig, vBig, wBig, workers: 4);
                seg.RunSteps(4);
                seg.SaveCheckpoint(ckptPath);

                seg = TEv02Sess.LoadCheckpoint(ckptPath, cfg, streamSha, P, sBig, gBig, vBig, workers: 1);
                seg.RunSteps(7);
                seg.SaveCheckpoint(ckptPath);

                seg = TEv02Sess.LoadCheckpoint(ckptPath, cfg, streamSha, P, sBig, gBig, vBig, workers: 8);
                seg.RunSteps(7);

                Assert.True(
                    TEv02Sess.AreStatesBitIdentical(unint, seg, out string? diff),
                    $"4+7+7==18 mixed-worker restart diverged for {mode}: {diff}");
            }
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Ev02PerUpdateConsumptionTracker_StreamedHashBitIdenticalToLegacySequentialOracle_IncludingD4AndEdgeCases()
    {
        const int P = 256;
        string streamSha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("EV02_OSPRE2D_TRACKER_ORACLE_V1")));

        // Exercise ALL edge cases in one multi-block session: unique/duplicate keys, zero-weight, empty-feature,
        // clamped predictions (strictly outside AND exact boundary), zero-pair groups, zero-lambda pairs,
        // zero-net-diff pairs, and random D4 transforms!
        var (sRaw, gRaw, vRaw, initW) = BuildSyntheticMultiBlockWorkload(
            scalarCount: 70_000, groupCount: 300, valCount: 128, paramCount: P, featureStride: 8, injectDuplicateKeys: true, seed: 404);
        // Inject an empty-feature scalar & an exact-boundary (+64.0) scalar!
        sRaw[0] = sRaw[0] with { FeatureIndices = [], BasePredDiscs = 0.0, Weight = 2.0 };
        sRaw[1] = sRaw[1] with { FeatureIndices = [0], BasePredDiscs = 64.0 - initW[0], Weight = 1.5 };

        static int[] ScalarTransform(TEv02Scalar ex, int sym)
        {
            var outF = new int[ex.FeatureIndices.Length];
            for (int i = 0; i < outF.Length; i++) outF[i] = (ex.FeatureIndices[i] + sym) % 192;
            return outF;
        }

        static (ulong, ulong, byte[], int[][]) GroupTransform(TEv02Group grp, int sym)
        {
            var cSq = grp.ChildSquares.Select(b => (byte)((b + sym) & 63)).ToArray();
            var cF = grp.ChildFeatureIndices.Select(arr => arr.Select(x => (x + sym) % 192).ToArray()).ToArray();
            return (grp.ParentOwn ^ (ulong)sym, grp.ParentOpp ^ ((ulong)sym << 8), cSq, cF);
        }

        var cfg = new TEv02OptCfg(
            Seed: 0x57E1102027000003UL,
            UpdateMode: TEv02Update.TouchedOnlyRowStepAdamW,
            BaseLr: 0.025,
            ScheduleKind: TEv02Sched.Constant,
            TotalSteps: 2,
            L2Prior: 0.01,
            ClipPred: 64.0,
            ScalarBatchSize: 0,
            GroupBatchSize: 0,
            EnableRandomD4Transforms: true);

        var sessW1 = new TEv02Sess(cfg, streamSha, P, sRaw, gRaw, vRaw, initW, ScalarTransform, GroupTransform, workers: 1);
        var sessW4 = new TEv02Sess(cfg, streamSha, P, sRaw, gRaw, vRaw, initW, ScalarTransform, GroupTransform, workers: 4);

        // Capture exact pre-step epoch order & transforms to feed the independent byte-by-byte sequential oracle!
        var orderedScalars = sessW1.ScalarOrder.Select(idx => sRaw[idx]).ToArray();
        var orderedScalarSyms = sessW1.ScalarOrder.Select(idx => (int)sessW1.ScalarTransforms[idx]).ToArray();
        var orderedGroups = sessW1.GroupOrder.Select(idx => gRaw[idx]).ToArray();
        var orderedGroupSyms = sessW1.GroupOrder.Select(idx => (int)sessW1.GroupTransforms[idx]).ToArray();

        var oracle = NaiveSequentialEvaluateAndHashOracle(
            streamSha, cfg.Seed, stepIndex: 1, epoch: 0, lr: cfg.BaseLr, P, initW,
            orderedScalars, orderedGroups, cfg.L2Prior, cfg.ClipPred, cfg.GradClipNorm, cfg.UpdateMode,
            orderedScalarSyms, orderedGroupSyms, ScalarTransform, GroupTransform);

        sessW1.StepOnce(out _);
        sessW4.StepOnce(out _);

        Assert.Equal(oracle.OracleStepHashHex, sessW1.ConsumptionTracker.CurrentDigestSha256);
        Assert.Equal(oracle.OracleStepHashHex, sessW4.ConsumptionTracker.CurrentDigestSha256);
        Assert.Equal(oracle.ZeroScalars, sessW1.ConsumptionTracker.ZeroUpdateScalarConsumptions);
        Assert.Equal(oracle.ZeroPairGroups, sessW1.ConsumptionTracker.ZeroPairGroupConsumptions);
        Assert.Equal(oracle.ZeroPairs, sessW1.ConsumptionTracker.ZeroUpdatePairConsumptions);
        Assert.Equal(oracle.PairOnlyCount, sessW1.ConsumptionTracker.PairOnlyWeightTouchCount);
        Assert.True(TEv02Sess.AreStatesBitIdentical(sessW1, sessW4, out string? diff), diff ?? "");
    }

    [Fact]
    public void Ev02HostTRunner_LockedDigestsUnchangedAcrossWorkers_AndMixedWorkerL0Restart477BitIdentical()
    {
        string dir = CreateTempDir();
        try
        {
            var layout = TEv02SynHostT.Build(dir);
            string deepArg = $"{layout.DeepTier1Dir};{layout.DeepS2Dir}";
            string unintDir = Path.Combine(dir, "out_unint");
            string resDir = Path.Combine(dir, "out_res");

            // 1. Verify sealed EV02-L0-RECIPE-AT0-V1 digests are 100% unchanged and worker-independent!
            //    (Match TrainerProgram.Main's CultureInfo.InvariantCulture setting for exact CLI digest verification.)
            CultureInfo prevCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
                string fourDeepArg = $"{layout.DeepTier1Dir};{layout.DeepTier1Dir};{layout.DeepS2Dir};{layout.DeepS2Dir}";
                string[] recipeArgs = [
                    "--mode", "l0",
                    "--manifests", layout.ManifestsDir,
                    "--bg", layout.BgDir,
                    "--deep", fourDeepArg,
                    "--dir-weights", "4;4;8;8",
                    "--seed", "0x57E1102027000001",
                    "--out-dir", unintDir,
                    "--updates", "200",
                    "--update-mode", "touched-only",
                    "--schedule", "plateau",
                    "--lr", "0.05",
                    "--min-lr", "0.0005",
                    "--patience", "5",
                    "--max-halvings", "5",
                    "--l2-prior", "0.01",
                    "--weight-decay", "0.0",
                    "--clip-pred", "64.0",
                    "--scalar-batch-size", "0",
                    "--group-batch-size", "0",
                ];
                foreach (int w in new[] { 1, 2, 4, 8 })
                {
                    var parsed = TEv02HostTOpts.ParseFromCli(TOptions.Parse([.. recipeArgs, "--workers", w.ToString(CultureInfo.InvariantCulture)]));
                    Assert.Equal("525626B888EBC575831DE9D2CCF5A5D843B1E5087793832E09CF0D9F9D8D6ABC", parsed.ComputeStreamConfigDigestSha256());
                    Assert.Equal("1300F4E557A6B5BBEB0484BF7F65249AA927356BF5B813327BEC66AE7D91614E", parsed.ComputeRunOptimizerDigestHashOnly());
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = prevCulture;
            }

            // 2. End-to-end synthetic HOST-T L0 restart 4 (w=4) + 7 (w=1) + 7 (w=8) == 18 uninterrupted (w=1 & w=8)!
            string[] baseArgs = [
                "--mode", "l0",
                "--manifests", layout.ManifestsDir,
                "--bg", layout.BgDir,
                "--deep", deepArg,
                "--seed", "0x57E1102027000001",
                "--discs", "14,15",
                "--updates", "9",
                "--update-mode", "touched-only",
                "--schedule", "cosine",
                "--warmup-steps", "2",
                "--lr", "0.025",
                "--min-lr", "0.002",
                "--l2-prior", "0.01",
                "--synthetic-fixture", "on",
            ];

            var unintW1 = TEv02HostTRunner.Execute(TEv02HostTOpts.ParseFromCli(TOptions.Parse([.. baseArgs, "--out-dir", unintDir + "_w1", "--workers", "1"])));
            var unintW8 = TEv02HostTRunner.Execute(TEv02HostTOpts.ParseFromCli(TOptions.Parse([.. baseArgs, "--out-dir", unintDir + "_w8", "--workers", "8"])));
            Assert.Equal("L0_COMPLETED_VERIFIED", unintW1.Status);
            Assert.Equal(18, unintW1.TotalUpdatesExecuted);
            Assert.Equal(unintW1.OutputBinSha256, unintW8.OutputBinSha256);
            Assert.Equal(unintW1.OutputRawCacheSha256, unintW8.OutputRawCacheSha256);
            Assert.Equal(unintW1.AggregatePerUpdateConsumptionSha256, unintW8.AggregatePerUpdateConsumptionSha256);

            var seg1 = TEv02HostTRunner.Execute(TEv02HostTOpts.ParseFromCli(TOptions.Parse([.. baseArgs, "--out-dir", resDir, "--workers", "4", "--max-updates-this-run", "4"])));
            Assert.Equal("PAUSED_CHECKPOINT_SAVED", seg1.Status);
            string ckptPath = Path.Combine(resDir, seg1.SavedCheckpointFileName!);

            var seg2 = TEv02HostTRunner.Execute(TEv02HostTOpts.ParseFromCli(TOptions.Parse([.. baseArgs, "--out-dir", resDir, "--workers", "1", "--resume-ckpt", ckptPath, "--max-updates-this-run", "7"])));
            Assert.Equal("PAUSED_CHECKPOINT_SAVED", seg2.Status);

            var seg3 = TEv02HostTRunner.Execute(TEv02HostTOpts.ParseFromCli(TOptions.Parse([.. baseArgs, "--out-dir", resDir, "--workers", "8", "--resume-ckpt", ckptPath])));
            Assert.Equal("L0_COMPLETED_VERIFIED", seg3.Status);
            Assert.Equal(2, seg3.ResumeCount);

            Assert.Equal(unintW1.AggregatePreShuffleConsumptionSha256, seg3.AggregatePreShuffleConsumptionSha256);
            Assert.Equal(unintW1.AggregatePerUpdateConsumptionSha256, seg3.AggregatePerUpdateConsumptionSha256);
            Assert.Equal(unintW1.OutputBinSha256, seg3.OutputBinSha256);
            Assert.Equal(unintW1.OutputRawCacheSha256, seg3.OutputRawCacheSha256);
            Assert.Equal(unintW1.OutputFloatCkptSha256, seg3.OutputFloatCkptSha256);
            Assert.Equal(0, seg3.IndependentOracleDiffs);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
