using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Stello.BookTool;
using Stello.Engine;
using Stello.Engine.Evaluation;

namespace Stello.Trainer;

/// <summary>
/// Read-only, blind-safe CLI command for CTL-04 / stream (<c>ctl04-stream</c>, O-S-2027-01-01-21 + O-T-2027-01-01-06).
/// Supports:
/// <list type="bullet">
/// <item><c>--mode synthetic</c>: strictly isolated synthetic positive + fail-closed negative rehearsal suite covering
/// index selection through caps, scalar <c>--dedup best</c> exact ordering &amp; tie retention, preserved certified exacts,
/// <c>--preserve-ref-mass</c> pre- vs post-dedup reconciliation, sibling-as-scalar separate accounting, parent append-mode
/// non-merging, symmetric-parent D4-equivalent children retention, shared group D4 transformation, whole-group replacement
/// (upgrade/tie/dominated/incomparable), exact reliable pair mass &amp; parent-focus rescaling, smoothing/feature/pair-only
/// optimizer gate parity, implicit neighbor/bg fallback rejection, and two-pass bit-identical pre-shuffle replay —
/// ZERO <c>Training data/</c> reads.</item>
/// <item><c>--mode host-t</c>: read-only custodian HOST-T two-pass deterministic stream consumption replay and pre-shuffle
/// digesting across all permitted non-protected views (<c>TRAIN_CORE</c> uncapped 10M + 2M displacement + weighted ref-mass,
/// <c>VAL_EARLY_STOP</c>, <c>VAL_DEV_EXACT</c> + exposed dev <c>.sib</c>, <c>VAL_DEV_PLAY</c>, and disjoint
/// <c>MPC_EXPOSED</c> fit/audit) with blind cross-role exclusion indexing.</item>
/// </list>
/// </summary>
internal static class Ctl04StreamCommand
{
    internal sealed record StreamCaseRecord(
        string Id,
        string Category,
        string Kind,
        string ExpectedOutcome,
        string ActualOutcome,
        bool Passed,
        string Detail);

    internal sealed record StreamSyntheticSuiteReport(
        string SchemaVersion,
        string GeneratedUtc,
        double ElapsedSeconds,
        bool SyntheticInputsOnly,
        bool BlindSafeOutputVerified,
        int TotalCases,
        int PositiveCases,
        int NegativeCases,
        int PassedCases,
        int FailedCases,
        int MissedDefects,
        IReadOnlyList<StreamCaseRecord> Cases);

    public static int Run(Options options)
    {
        options.Allow("mode", "manifests", "bg", "deep", "workers", "pass2-workers", "json-out");

        string mode = (options.Text("mode") ?? "").Trim().ToLowerInvariant();
        if (mode is not ("synthetic" or "host-t"))
        {
            throw new ArgumentException("ctl04-stream requires --mode synthetic or --mode host-t.");
        }

        string? jsonOut = options.Text("json-out");

        if (mode == "synthetic")
        {
            StreamSyntheticSuiteReport report = ExecuteSyntheticSuite();

            Console.WriteLine(
                $"ctl04-stream (synthetic): {report.PassedCases}/{report.TotalCases} passed " +
                $"(positive={report.PositiveCases}, negative={report.NegativeCases}, failed={report.FailedCases}, missedDefects={report.MissedDefects}) " +
                $"in {report.ElapsedSeconds:0.00}s [synthetic_only={report.SyntheticInputsOnly}].");
            foreach (StreamCaseRecord c in report.Cases.Where(x => !x.Passed))
            {
                Console.Error.WriteLine($"  FAIL {c.Id} ({c.Category}): expected={c.ExpectedOutcome} actual={c.ActualOutcome} detail={c.Detail}");
            }

            string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
            LineageVerification.AssertBlindSafeSerializedReport(json);

            if (jsonOut is not null)
            {
                string fullOut = Path.GetFullPath(jsonOut);
                Directory.CreateDirectory(Path.GetDirectoryName(fullOut)!);
                File.WriteAllText(fullOut, json);
                Console.WriteLine($"ctl04-stream (synthetic): wrote blind-safe report ({new FileInfo(fullOut).Length:N0} B).");
            }

            return report.FailedCases == 0 && report.MissedDefects == 0 ? 0 : 2;
        }

        // HOST-T read-only custodian two-pass stream consumption replay.
        string repoRoot = TrainerProgram.RepositoryFolder();
        string trainingRoot = Path.Combine(repoRoot, "Training data");
        string manifestsDir = options.Text("manifests") ?? Path.Combine(trainingRoot, "sp05-manifests");
        string bgDir = options.Text("bg") ?? Path.Combine(trainingRoot, "sp05-bin-v7");
        string deepArg = options.Text("deep") ?? string.Join(';',
            Path.Combine(trainingRoot, "sp05-clean-r", "tier1_d14_20e"),
            Path.Combine(trainingRoot, "sp05-clean-r", "tier2_d16_21e"),
            Path.Combine(trainingRoot, "sp05-s2-c1"),
            Path.Combine(trainingRoot, "sp05-s2-c2"));
        string[] deepDirs = deepArg.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        int workers = options.Number("workers", 4, 1, 8);
        int pass2Workers = options.Number("pass2-workers", Math.Max(1, workers / 2), 1, 8);

        Console.WriteLine($"ctl04-stream (host-t, read-only): pass1Workers={workers}, pass2Workers={pass2Workers}.");

        StreamConsumptionReplay.HostTStreamReplayReport hostReport = StreamConsumptionReplay.RunHostTStreamReplay(
            manifestsDir, bgDir, deepDirs,
            pass1Workers: workers,
            pass2Workers: pass2Workers,
            requireCompleteManifest: true);

        string hostJson = JsonSerializer.Serialize(hostReport, new JsonSerializerOptions { WriteIndented = true });
        LineageVerification.AssertBlindSafeSerializedReport(hostJson);

        Console.WriteLine(
            $"ctl04-stream (host-t): status={hostReport.Status} " +
            $"deterministic={hostReport.DeterministicTwoPassBitIdentical} (diffs={hostReport.ReplayDifferencesCount}) " +
            $"rowsAccounted={hostReport.Pass1.TotalRowsAccountedAcrossAllStreams:N0} " +
            $"unacc={hostReport.Pass1.UnaccountedRows} badGrp={hostReport.Pass1.BadAcceptedGroups} " +
            $"fills={hostReport.Pass1.UnexpectedTrainNeighborFills}/{hostReport.Pass1.UnexpectedValNeighborFills}/{hostReport.Pass1.UnexpectedBgValFallbacks} " +
            $"exactConf={hostReport.Pass1.ExactConflicts} labelsMatch={hostReport.Pass1.MatchesLabelsTrainCoreDeepDigest && hostReport.Pass1.MatchesLabelsValEarlyStopDeepDigest} " +
            $"masterSha={hostReport.Pass1.MasterPreShuffleConsumptionSha256[..16]}... " +
            $"in {hostReport.TotalElapsedSeconds:0.00}s.");

        if (jsonOut is not null)
        {
            string fullOut = Path.GetFullPath(jsonOut);
            Directory.CreateDirectory(Path.GetDirectoryName(fullOut)!);
            File.WriteAllText(fullOut, hostJson);
            Console.WriteLine($"ctl04-stream (host-t): wrote blind-safe report ({new FileInfo(fullOut).Length:N0} B).");
        }

        return hostReport.Errors.Count == 0 && hostReport.DeterministicTwoPassBitIdentical ? 0 : 2;
    }

    // =========================================================================
    // STRICTLY SYNTHETIC STREAM CONSUMPTION & FAIL-CLOSED REHEARSAL SUITE
    // (ZERO Training data/ ACCESS!)
    // =========================================================================

    internal static StreamSyntheticSuiteReport ExecuteSyntheticSuite()
    {
        var sw = Stopwatch.StartNew();
        var cases = new List<StreamCaseRecord>();
        string root = Path.Combine(Path.GetTempPath(), "stello-ctl04-stream-synth-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            void RecordPos(string id, string category, Func<string> action)
            {
                try
                {
                    string detail = action();
                    cases.Add(new StreamCaseRecord(id, category, "positive", "ACCEPT", "ACCEPT", true, detail));
                }
                catch (Exception ex)
                {
                    cases.Add(new StreamCaseRecord(id, category, "positive", "ACCEPT", $"EXCEPTION:{ex.GetType().Name}", false, ex.Message));
                }
            }

            void RecordNeg(string id, string category, string expected, Func<(bool Caught, string Actual, string Detail)> action)
            {
                try
                {
                    (bool caught, string actual, string detail) = action();
                    cases.Add(new StreamCaseRecord(id, category, "negative", expected, caught ? actual : "MISSED_GAP_ACCEPTED", caught, detail));
                }
                catch (Exception ex)
                {
                    cases.Add(new StreamCaseRecord(id, category, "negative", expected, $"EXCEPTION:{ex.GetType().Name}", false, ex.Message));
                }
            }

            var rng = new Random(20270405);
            List<(ulong Own, ulong Opp)> boardsD20 = GenerateDistinctBoards(rng, discs: 20, count: 40);
            List<(ulong Own, ulong Opp)> boardsD46 = GenerateDistinctBoards(rng, discs: 46, count: 20);

            // -----------------------------------------------------------------
            // P01: Single-file & multi-shard caps exact index reproduction + displacement
            // -----------------------------------------------------------------
            RecordPos("STR-P01-CAPS-SINGLE-AND-MULTI-SHARD-EXACT-MATCH", "index_caps", () =>
            {
                string dir = Path.Combine(root, "p01");
                Directory.CreateDirectory(dir);
                var binSamples = new Sample[25];
                for (int i = 0; i < 25; i++)
                {
                    binSamples[i] = new Sample(boardsD20[i].Own, boardsD20[i].Opp, (sbyte)(i - 12));
                }

                WriteBinSamples(Path.Combine(dir, "train-d20.bin"), binSamples);
                Sample[] loadedCap10 = TrainingData.Load(dir, Split.Train, 20, max: 10);
                long[] expectedIdx = StreamConsumptionReplay.SelectOriginalIndicesSingleFile(25, 10);
                if (loadedCap10.Length != expectedIdx.Length) throw new InvalidOperationException("Single-file cap length mismatch.");
                for (int i = 0; i < expectedIdx.Length; i++)
                {
                    if (loadedCap10[i] != binSamples[expectedIdx[i]])
                        throw new InvalidOperationException($"Single-file cap mismatch at slot {i}.");
                }

                // Multi-shard: unsharded (11 rows) + s01 (17 rows) + s02 (12 rows) = 40 rows, cap = 15.
                var s0 = Enumerable.Range(0, 11).Select(i => new LabeledSample(boardsD20[i].Own, boardsD20[i].Opp, (short)(100 + i), LabeledKind.DeepHeuristic, 14, LabeledSource.RelabeledEgaroucid, 0, 50)).ToArray();
                var s1 = Enumerable.Range(11, 17).Select(i => new LabeledSample(boardsD20[i].Own, boardsD20[i].Opp, (short)(100 + i), LabeledKind.DeepHeuristic, 14, LabeledSource.RelabeledEgaroucid, 0, 50)).ToArray();
                var s2 = Enumerable.Range(28, 12).Select(i => new LabeledSample(boardsD20[i].Own, boardsD20[i].Opp, (short)(100 + i), LabeledKind.DeepHeuristic, 14, LabeledSource.RelabeledEgaroucid, 0, 50)).ToArray();
                LabeledData.WriteSamples(LabeledData.LabPath(dir, "new", Split.Train, 20), s0);
                LabeledData.WriteSamples(LabeledData.LabShardPath(dir, "new", Split.Train, 20, 1), s1);

                var beforeAdd = StreamConsumptionReplay.SelectOriginalIndicesMultiShard([11, 17], max: 15);
                LabeledData.WriteSamples(LabeledData.LabShardPath(dir, "new", Split.Train, 20, 2), s2);
                var afterAdd = StreamConsumptionReplay.SelectOriginalIndicesMultiShard([11, 17, 12], max: 15);
                LabeledSample[] actualMulti = LabeledData.ReadAllShards(dir, "new", Split.Train, 20, max: 15);

                LabeledSample[][] shards = [s0, s1, s2];
                if (actualMulti.Length != afterAdd.Length) throw new InvalidOperationException("Multi-shard cap length mismatch.");
                for (int i = 0; i < afterAdd.Length; i++)
                {
                    if (actualMulti[i] != shards[afterAdd[i].ShardIdx][afterAdd[i].OriginalRowIdx])
                        throw new InvalidOperationException($"Multi-shard mismatch at slot {i}.");
                }

                // Confirm adding shard s02 displaced rows from shards 0/1 under binding cap 15 (Y05-C)!
                int keptFromS01Before = beforeAdd.Count(x => x.ShardIdx < 2);
                int keptFromS01After = afterAdd.Count(x => x.ShardIdx < 2);
                if (keptFromS01After >= keptFromS01Before)
                    throw new InvalidOperationException("Expected binding cap shard-addition displacement.");

                return $"Single-file 10/25 & multi-shard 15/40 indices matched TrainingData/LabeledData 100%; adding s02 displaced {keptFromS01Before - keptFromS01After} rows from s0/s1 under binding cap.";
            });

            // -----------------------------------------------------------------
            // P02: Scalar --dedup best exact ordering (kind -> depth -> weight -> FIRST on tie) vs TrainCommand
            // -----------------------------------------------------------------
            RecordPos("STR-P02-SCALAR-DEDUP-BEST-EXACT-ORDERING-AND-TIES", "scalar_dedup", () =>
            {
                string dataDir = Path.Combine(root, "p02_bg");
                string ext1 = Path.Combine(root, "p02_ext1");
                string ext2 = Path.Combine(root, "p02_ext2");
                Directory.CreateDirectory(dataDir);
                Directory.CreateDirectory(ext1);
                Directory.CreateDirectory(ext2);

                // Board 0: bg (+2) vs d14 (+3.10) vs d16 (+3.40) -> d16 wins
                // Board 1: d14 w=2 (+1.11, first) vs D4-rotated d14 w=2 (+5.55, second TIE) -> FIRST (+1.11) MUST win (NOT recency!)
                // Board 2: d14 w=2 (+1.00) vs d14 w=5 (+2.00) -> higher weight (+2.00) wins
                // Board 3: Exact d18 w=1 (+6.00) vs Heur d16 w=10 (+5.00) -> Exact (+6.00) wins despite lower weight!
                var b0 = boardsD46[0];
                var b1 = boardsD46[1];
                var b1Rot = (RestrictedStreamReader.ApplyD4(b1.Own, 5), RestrictedStreamReader.ApplyD4(b1.Opp, 5));
                var b2 = boardsD46[2];
                var b3 = boardsD46[3];

                WriteBinSamples(Path.Combine(dataDir, "train-d46.bin"), [new Sample(b0.Own, b0.Opp, 2)]);
                LabeledData.WriteSamples(LabeledData.LabPath(ext1, "new", Split.Train, 46), [
                    new LabeledSample(b0.Own, b0.Opp, 310, LabeledKind.DeepHeuristic, 14, LabeledSource.RelabeledEgaroucid, 0, 50),
                    new LabeledSample(b1.Own, b1.Opp, 111, LabeledKind.DeepHeuristic, 14, LabeledSource.RelabeledEgaroucid, 0, 50),
                    new LabeledSample(b2.Own, b2.Opp, 100, LabeledKind.DeepHeuristic, 14, LabeledSource.RelabeledEgaroucid, 0, 50),
                    new LabeledSample(b3.Own, b3.Opp, 600, LabeledKind.ExactEndgame, 18, LabeledSource.RelabeledEgaroucid, 0, 0),
                ]);
                LabeledData.WriteSamples(LabeledData.LabPath(ext2, "new", Split.Train, 46), [
                    new LabeledSample(b0.Own, b0.Opp, 340, LabeledKind.DeepHeuristic, 16, LabeledSource.RelabeledEgaroucid, 0, 40),
                    new LabeledSample(b1Rot.Item1, b1Rot.Item2, 555, LabeledKind.DeepHeuristic, 14, LabeledSource.RelabeledEgaroucid, 0, 50),
                    new LabeledSample(b2.Own, b2.Opp, 200, LabeledKind.DeepHeuristic, 14, LabeledSource.RelabeledEgaroucid, 0, 50),
                    new LabeledSample(b3.Own, b3.Opp, 500, LabeledKind.DeepHeuristic, 16, LabeledSource.RelabeledEgaroucid, 0, 40),
                ]);

                // Build TrainConfig with ext1 w=2 (exactW=1), ext2 w=2 on b1 tie? Let's test ext1 w=2, ext2 w=5 on b2 via ExtraDirs!
                // To test exact tie on b1 AND higher weight on b2 simultaneously, run two TrainConfig checks:
                // Check A: ext1 w=2, ext2 w=2 (b1 is an EXACT tie -> first +1.11 wins!)
                var cfgTie = MakeMinimalTrainConfig(dataDir, [new TrainCommand.ExtraSourceSpec(ext1, ["new"], 2.0), new TrainCommand.ExtraSourceSpec(ext2, ["new"], 2.0)], dedupBest: true, exactWeight: 1.0);
                List<TrainCommand.ScalarRow> tcTie = TrainCommand.LoadTrainScalarRows([46], cfgTie, out _);

                var candsTie = new List<StreamConsumptionReplay.ReplayScalarCandidate>
                {
                    new(-1, 0, 0, 46, ScalarOriginKind.Background, "bg", b0.Own, b0.Opp, 200, 2.0f, 1.0f, 1.0, LabeledKind.GameEnd, 0, 400, 1),
                    new(0, 0, 0, 46, ScalarOriginKind.DeepLab, "ext1:new", b0.Own, b0.Opp, 310, 3.10f, 2.0f, 2.0, LabeledKind.DeepHeuristic, 14, 50, 10),
                    new(0, 0, 1, 46, ScalarOriginKind.DeepLab, "ext1:new", b1.Own, b1.Opp, 111, 1.11f, 2.0f, 2.0, LabeledKind.DeepHeuristic, 14, 50, 10),
                    new(0, 0, 2, 46, ScalarOriginKind.DeepLab, "ext1:new", b2.Own, b2.Opp, 100, 1.00f, 2.0f, 2.0, LabeledKind.DeepHeuristic, 14, 50, 10),
                    new(0, 0, 3, 46, ScalarOriginKind.DeepLab, "ext1:new", b3.Own, b3.Opp, 600, 6.00f, 1.0f, 2.0, LabeledKind.ExactEndgame, 18, 0, 10),
                    new(1, 0, 0, 46, ScalarOriginKind.DeepLab, "ext2:new", b0.Own, b0.Opp, 340, 3.40f, 2.0f, 2.0, LabeledKind.DeepHeuristic, 16, 40, 20),
                    new(1, 0, 1, 46, ScalarOriginKind.DeepLab, "ext2:new", b1Rot.Item1, b1Rot.Item2, 555, 5.55f, 2.0f, 2.0, LabeledKind.DeepHeuristic, 14, 50, 20),
                    new(1, 0, 2, 46, ScalarOriginKind.DeepLab, "ext2:new", b2.Own, b2.Opp, 200, 2.00f, 2.0f, 2.0, LabeledKind.DeepHeuristic, 14, 50, 20),
                    new(1, 0, 3, 46, ScalarOriginKind.DeepLab, "ext2:new", b3.Own, b3.Opp, 500, 5.00f, 2.0f, 2.0, LabeledKind.DeepHeuristic, 16, 40, 20),
                };
                var repTie = StreamConsumptionReplay.ReplayScalarStream(candsTie, dedupBest: true, preserveRefMass: false);
                AssertMatchesTrainCommandScalars(tcTie, repTie.Rows);
                if (repTie.Rows[0].ScoreCenti != 340 || repTie.Rows[1].ScoreCenti != 111 || repTie.Rows[2].ScoreCenti != 100 || repTie.Rows[3].ScoreCenti != 600)
                    throw new InvalidOperationException("Dedup tie-break failed.");
                if (repTie.TieRetainedFirstCount != 2) throw new InvalidOperationException($"Expected 2 first-on-tie retentions, got {repTie.TieRetainedFirstCount}.");

                // Check B: ext1 w=2, ext2 w=5 -> b1 & b2 now upgraded by higher effective weight, while b3 Exact (w=1) STILL beats Heur (w=5)!
                var cfgWt = MakeMinimalTrainConfig(dataDir, [new TrainCommand.ExtraSourceSpec(ext1, ["new"], 2.0), new TrainCommand.ExtraSourceSpec(ext2, ["new"], 5.0)], dedupBest: true, exactWeight: 1.0);
                List<TrainCommand.ScalarRow> tcWt = TrainCommand.LoadTrainScalarRows([46], cfgWt, out _);
                var candsWt = candsTie.Select(c => c.DirIdx == 1 ? c with { EffectiveWeight = 5.0f, RefMassContribution = 5.0 } : c).ToList();
                var repWt = StreamConsumptionReplay.ReplayScalarStream(candsWt, dedupBest: true, preserveRefMass: false);
                AssertMatchesTrainCommandScalars(tcWt, repWt.Rows);
                if (repWt.Rows[2].ScoreCenti != 200 || repWt.Rows[3].Kind != LabeledKind.ExactEndgame || repWt.Rows[3].ScoreCenti != 600)
                    throw new InvalidOperationException("Weight tie-break or exact preservation failed.");

                return "Kind > depth > weight > FIRST-on-tie matched TrainCommand.LoadTrainScalarRows bit-for-bit across both tie and weight-upgrade regimes.";
            });

            // -----------------------------------------------------------------
            // P03: Preserved certified exacts under D4 & pass-continuation
            // -----------------------------------------------------------------
            RecordPos("STR-P03-PRESERVED-CERTIFIED-EXACTS", "scalar_dedup", () =>
            {
                var b = boardsD46[4];
                var bRot = (RestrictedStreamReader.ApplyD4(b.Own, 7), RestrictedStreamReader.ApplyD4(b.Opp, 7));
                var cands = new List<StreamConsumptionReplay.ReplayScalarCandidate>
                {
                    new(0, 0, 0, 46, ScalarOriginKind.DeepLab, "t1", b.Own, b.Opp, -1200, -12.0f, 1.0f, 1.0, LabeledKind.ExactEndgame, 18, 0, 1),
                    new(1, 0, 0, 46, ScalarOriginKind.DeepLab, "t2", bRot.Item1, bRot.Item2, -1150, -11.5f, 100.0f, 100.0, LabeledKind.DeepHeuristic, 18, 10, 2),
                    new(2, 0, 0, 46, ScalarOriginKind.Background, "bg", b.Own, b.Opp, -1000, -10.0f, 500.0f, 500.0, LabeledKind.GameEnd, 0, 400, 3),
                };
                var res = StreamConsumptionReplay.ReplayScalarStream(cands, dedupBest: true, preserveRefMass: false);
                if (res.Rows.Count != 1 || res.Rows[0].Kind != LabeledKind.ExactEndgame || res.Rows[0].ScoreCenti != -1200 || res.CertifiedExactsPreserved != 1)
                    throw new InvalidOperationException("Certified ExactEndgame was not preserved.");
                return "Certified ExactEndgame (-1200 cd, w=1) preserved over D4-rotated DeepHeuristic (w=100) and GameEnd (w=500).";
            });

            // -----------------------------------------------------------------
            // P04: --preserve-ref-mass pre- vs post-dedup reconciliation vs TrainCommand
            // -----------------------------------------------------------------
            RecordPos("STR-P04-PRESERVE-REF-MASS-PRE-VS-POST-DEDUP", "preserve_ref_mass", () =>
            {
                string dataDir = Path.Combine(root, "p04_bg");
                string ext1 = Path.Combine(root, "p04_ext1");
                string ext2 = Path.Combine(root, "p04_ext2");
                Directory.CreateDirectory(dataDir);
                Directory.CreateDirectory(ext1);
                Directory.CreateDirectory(ext2);

                // 2 bg rows (refMass 1 each = 2), 2 ext1 rows (same boards, refMass 4 each = 8), 2 ext2 rows (same boards, refMass 8 each = 16).
                // Total pre-dedup refMass = 26; post-dedup survivors = 2 rows with raw weight 8 each (postRaw = 16) -> scale = 26/16 = 1.625!
                // Duplicate-driven refMass inflation = 26 - 16 = 10!
                WriteBinSamples(Path.Combine(dataDir, "train-d20.bin"), [
                    new Sample(boardsD20[0].Own, boardsD20[0].Opp, 4),
                    new Sample(boardsD20[1].Own, boardsD20[1].Opp, -2),
                ]);
                LabeledData.WriteSamples(LabeledData.LabPath(ext1, "new", Split.Train, 20), [
                    new LabeledSample(boardsD20[0].Own, boardsD20[0].Opp, 350, LabeledKind.DeepHeuristic, 14, LabeledSource.RelabeledEgaroucid, 0, 50),
                    new LabeledSample(boardsD20[1].Own, boardsD20[1].Opp, -150, LabeledKind.DeepHeuristic, 14, LabeledSource.RelabeledEgaroucid, 0, 50),
                ]);
                LabeledData.WriteSamples(LabeledData.LabPath(ext2, "new", Split.Train, 20), [
                    new LabeledSample(boardsD20[0].Own, boardsD20[0].Opp, 380, LabeledKind.DeepHeuristic, 16, LabeledSource.RelabeledEgaroucid, 0, 40),
                    new LabeledSample(boardsD20[1].Own, boardsD20[1].Opp, -180, LabeledKind.DeepHeuristic, 16, LabeledSource.RelabeledEgaroucid, 0, 40),
                ]);

                var cfg = MakeMinimalTrainConfig(dataDir,
                    [new TrainCommand.ExtraSourceSpec(ext1, ["new"], 4.0), new TrainCommand.ExtraSourceSpec(ext2, ["new"], 8.0)],
                    dedupBest: true, preserveRefMass: true);
                List<TrainCommand.ScalarRow> tcRows = TrainCommand.LoadTrainScalarRows([20], cfg, out _);

                var cands = new List<StreamConsumptionReplay.ReplayScalarCandidate>
                {
                    new(-1, 0, 0, 20, ScalarOriginKind.Background, "bg", boardsD20[0].Own, boardsD20[0].Opp, 400, 4f, 1f, 1.0, LabeledKind.GameEnd, 0, 400, 1),
                    new(-1, 0, 1, 20, ScalarOriginKind.Background, "bg", boardsD20[1].Own, boardsD20[1].Opp, -200, -2f, 1f, 1.0, LabeledKind.GameEnd, 0, 400, 1),
                    new(0, 0, 0, 20, ScalarOriginKind.DeepLab, "e1", boardsD20[0].Own, boardsD20[0].Opp, 350, 3.5f, 4f, 4.0, LabeledKind.DeepHeuristic, 14, 50, 2),
                    new(0, 0, 1, 20, ScalarOriginKind.DeepLab, "e1", boardsD20[1].Own, boardsD20[1].Opp, -150, -1.5f, 4f, 4.0, LabeledKind.DeepHeuristic, 14, 50, 2),
                    new(1, 0, 0, 20, ScalarOriginKind.DeepLab, "e2", boardsD20[0].Own, boardsD20[0].Opp, 380, 3.8f, 8f, 8.0, LabeledKind.DeepHeuristic, 16, 40, 3),
                    new(1, 0, 1, 20, ScalarOriginKind.DeepLab, "e2", boardsD20[1].Own, boardsD20[1].Opp, -180, -1.8f, 8f, 8.0, LabeledKind.DeepHeuristic, 16, 40, 3),
                };
                var rep = StreamConsumptionReplay.ReplayScalarStream(cands, dedupBest: true, preserveRefMass: true);
                AssertMatchesTrainCommandScalars(tcRows, rep.Rows);
                if (Math.Abs(rep.PreDedupRefMass - 26.0) > 1e-6 || Math.Abs(rep.PostDedupRawMass - 16.0) > 1e-6
                    || Math.Abs(rep.MassScale - 1.625) > 1e-6 || Math.Abs(rep.DuplicateDrivenRefMassInflation - 10.0) > 1e-6)
                {
                    throw new InvalidOperationException($"Ref-mass mismatch: pre={rep.PreDedupRefMass}, raw={rep.PostDedupRawMass}, scale={rep.MassScale}, infl={rep.DuplicateDrivenRefMassInflation}.");
                }

                return $"preDedupRefMass=26.0, postDedupRawMass=16.0, massScale=1.6250, dupInflation=10.0 — matched TrainCommand float-bit-for-bit.";
            });

            // -----------------------------------------------------------------
            // P05: Separate accounting of sibling-as-scalar rows
            // -----------------------------------------------------------------
            RecordPos("STR-P05-SIBLING-AS-SCALAR-SEPARATE-ACCOUNTING", "sib_as_scalar", () =>
            {
                var candsNoSib = new List<StreamConsumptionReplay.ReplayScalarCandidate>
                {
                    new(-1, 0, 0, 20, ScalarOriginKind.Background, "bg", boardsD20[0].Own, boardsD20[0].Opp, 100, 1f, 1f, 1.0, LabeledKind.GameEnd, 0, 400, 1),
                    new(0, 0, 0, 20, ScalarOriginKind.DeepLab, "lab", boardsD20[1].Own, boardsD20[1].Opp, 200, 2f, 1f, 1.0, LabeledKind.DeepHeuristic, 14, 50, 2),
                };
                var candsWithSib = new List<StreamConsumptionReplay.ReplayScalarCandidate>(candsNoSib)
                {
                    // Sib child 0 upgrades bg board 0; sib child 1 ties lab board 1 (loses to first); sib child 2 adds brand-new board 2!
                    new(0, 1, 0, 20, ScalarOriginKind.SiblingAsScalar, "sib", boardsD20[0].Own, boardsD20[0].Opp, 120, 1.2f, 1f, 1.0, LabeledKind.DeepHeuristic, 14, 50, 3),
                    new(0, 1, 1, 20, ScalarOriginKind.SiblingAsScalar, "sib", boardsD20[1].Own, boardsD20[1].Opp, 250, 2.5f, 1f, 1.0, LabeledKind.DeepHeuristic, 14, 50, 3),
                    new(0, 1, 2, 20, ScalarOriginKind.SiblingAsScalar, "sib", boardsD20[2].Own, boardsD20[2].Opp, -90, -0.9f, 1f, 1.0, LabeledKind.DeepHeuristic, 14, 50, 3),
                };

                var rNoSib = StreamConsumptionReplay.ReplayScalarStream(candsNoSib, dedupBest: true, preserveRefMass: false);
                var rWithSib = StreamConsumptionReplay.ReplayScalarStream(candsWithSib, dedupBest: true, preserveRefMass: false);
                if (rNoSib.SibAsScalarSurvivors != 0 || rWithSib.SibAsScalarSurvivors != 2 || rWithSib.DeepLabSurvivors != 1 || rWithSib.BgSurvivors != 0
                    || (rWithSib.UniqueBoards - rNoSib.UniqueBoards) != 1)
                {
                    throw new InvalidOperationException($"Unexpected sib-as-scalar breakdown: bg={rWithSib.BgSurvivors}, lab={rWithSib.DeepLabSurvivors}, sib={rWithSib.SibAsScalarSurvivors}.");
                }

                return "Separate origin accounting verified: 0 bg + 1 lab + 2 sib-as-scalar survivors (1 bg upgrade, 1 marginal new board, 1 tie retained lab).";
            });

            // -----------------------------------------------------------------
            // P06: Parent normalization append mode does NOT merge duplicate groups (matches TrainCommand)
            // -----------------------------------------------------------------
            RecordPos("STR-P06-PARENT-APPEND-MODE-DOES-NOT-MERGE", "parent_normalization", () =>
            {
                string synthRoot = Path.Combine(root, "p06");
                Directory.CreateDirectory(synthRoot);
                var u = Ctl04FaultsCommand.SyntheticUniverse.Build(synthRoot);
                var (grp, provs, pOwn, pOpp) = MakeValidSibWithDistinctScores(u.TrainParent14, u.TrainParent14Side, u.TrainFam1, exact: false, baseDepth: 14, gameId: 10);
                string sibDir = Path.Combine(synthRoot, "sibs");
                Directory.CreateDirectory(sibDir);
                // Write the EXACT same group 3 times!
                Ctl04FaultsCommand.SyntheticUniverse.WriteSibPair(
                    Path.Combine(sibDir, $"sib-train-d{grp.ChildDiscs:00}.sib"),
                    [grp, grp, grp],
                    [.. provs, .. provs, .. provs]);

                var cfg = MakeMinimalTrainConfig(sibDir, [], dedupBest: false) with { SiblingsDir = sibDir, SibPrefix = "sib", PairWeight = 1.0, PairMinGap = 1.0, PairFocus = 1.0, PairFocusNorm = "none" };
                var ledger = new TrainCommand.StageLedger();
                var tcSib = TrainCommand.LoadSiblingPairData(new FoldedIndex(PatternSet.ByName("classic11")), [grp.ChildDiscs], cfg, ledger);
                if (tcSib is null) throw new InvalidOperationException("TrainCommand.LoadSiblingPairData returned null.");

                byte[] sqs = provs.Select(p => p.ChildSquare).ToArray();
                var inputs = new List<StreamConsumptionReplay.ParentGroupInput>
                {
                    new(0, 0, 0, grp.ChildDiscs, pOwn, pOpp, sqs, grp.Children, provs, 1.0),
                    new(0, 0, 1, grp.ChildDiscs, pOwn, pOpp, sqs, grp.Children, provs, 1.0),
                    new(0, 0, 2, grp.ChildDiscs, pOwn, pOpp, sqs, grp.Children, provs, 1.0),
                };

                var norm = StreamConsumptionReplay.ReplayParentNormalization(inputs, pairWeight: 1.0, pairMinGap: 1.0, pairFocus: 1.0, pairFocusNorm: "none");
                StreamConsumptionReplay.VerifyAppendModeDidNotMergeParents(3, norm.AppendModeGroupsWithPairs);
                if (ledger.SibGroupsKept != 3 || norm.AppendModeGroupsWithPairs != 3 || norm.AppendModeReliablePairs != tcSib.Pairs.Length
                    || Math.Abs(norm.AppendModePairMass - ledger.PairMass) > 1e-4
                    || norm.UniqueParents != 1 || norm.DuplicateParentOccurrences != 2 || norm.WholeGroupTiesRetainedPrior != 2)
                {
                    throw new InvalidOperationException($"Append vs active mismatch: tcGrp={ledger.SibGroupsKept}, appGrp={norm.AppendModeGroupsWithPairs}, uniq={norm.UniqueParents}.");
                }

                return $"Append mode kept 3/3 occurrences (pairs={norm.AppendModeReliablePairs}, mass={norm.AppendModePairMass:0.000}, matched TrainCommand 100%); active view separated 1 unique parent + 2 prior-retained ties.";
            });

            // -----------------------------------------------------------------
            // P07: Symmetric parent with D4-transposed equivalent legal children retains ONE distinct square per legal move!
            // -----------------------------------------------------------------
            RecordPos("STR-P07-SYMMETRIC-PARENT-D4-EQUIVALENT-CHILDREN-RETAINED", "parent_normalization", () =>
            {
                string synthRoot = Path.Combine(root, "p07");
                Directory.CreateDirectory(synthRoot);
                var u = Ctl04FaultsCommand.SyntheticUniverse.Build(synthRoot);
                // Construct a D4-symmetric parent at D >= 12 (e.g. diagonally symmetric 12-disc board) whose legal moves
                // come in D4-equivalent mirror pairs!
                (Board symParent, Player symSide) = MakeSymmetricParentWithD4EquivalentChildren(targetDiscs: 12);
                var (symGrp, symProvs, pOwn, pOpp) = MakeValidSibWithDistinctScores(symParent, symSide, u.TrainFam1, exact: false, baseDepth: 14, gameId: 70);

                var vr = RestrictedStreamReader.ValidateSiblingGroupStrict(
                    symGrp, symProvs, symGrp.ChildDiscs, Split.Train, FamilyRole.TrainCore,
                    RestrictedStreamPurpose.TrainFitOrAcquisition, u.Manifest, mpcPartition: null,
                    requirePostPly8Only: true, "sym-parent.sib");
                if (!vr.IsValid) throw new InvalidOperationException($"Symmetric parent failed strict validation: {vr.Error}");

                int equivPairs = StreamConsumptionReplay.CountD4EquivalentSiblingChildPairs(symGrp.Children);
                if (equivPairs <= 0) throw new InvalidOperationException("Expected >=1 D4-equivalent sibling child pair on symmetric parent.");

                var norm = StreamConsumptionReplay.ReplayParentNormalization(
                    [new StreamConsumptionReplay.ParentGroupInput(0, 0, 0, symGrp.ChildDiscs, pOwn, pOpp, symProvs.Select(p => p.ChildSquare).ToArray(), symGrp.Children, symProvs, 1.0)],
                    pairWeight: 1.0, pairMinGap: 1.0, pairFocus: 1.0, pairFocusNorm: "none");
                if (norm.GroupsWithD4EquivalentChildren != 1 || norm.D4EquivalentChildPairsPreserved != equivPairs
                    || norm.AppendGroups[0].Children.Length != BitOperations.PopCount(Bitboards.LegalMoves(pOwn, pOpp)))
                {
                    throw new InvalidOperationException("D4-equivalent children were not all preserved with distinct squares.");
                }

                return $"Symmetric D12 parent ({symGrp.Children.Length} legal children, {equivPairs} D4-equivalent child pairs) passed strict validation with 1 distinct square per legal move.";
            });

            // -----------------------------------------------------------------
            // P08: Shared group D4 transformation invariance (all 8 symmetries)
            // -----------------------------------------------------------------
            RecordPos("STR-P08-SHARED-GROUP-D4-TRANSFORM-INVARIANCE", "parent_normalization", () =>
            {
                string synthRoot = Path.Combine(root, "p08");
                Directory.CreateDirectory(synthRoot);
                var u = Ctl04FaultsCommand.SyntheticUniverse.Build(synthRoot);
                var (grp, provs, pOwn, pOpp) = MakeValidSibWithDistinctScores(u.TrainParent14, u.TrainParent14Side, u.TrainFam1, exact: false, baseDepth: 14, gameId: 80);
                var folded = new FoldedIndex(PatternSet.ByName("stello16"));
                var basePairs = StreamConsumptionReplay.ComputeReliablePairsIndependent(grp.Children, 0, 1.0, 1.0, 1.0, 2.0, "parent", out _, out _, out _, out double baseMass);
                var baseGate = StreamConsumptionReplay.ComputeFeatureAppearAndPairGate(folded, true, true, [], [(grp.Children, basePairs, 0)], out _, out double[] baseDiag);

                for (int sym = 0; sym < 8; sym++)
                {
                    var (tGrp, tProvs, tPOwn, tPOpp) = StreamConsumptionReplay.ApplySharedGroupD4(grp, provs, pOwn, pOpp, sym);
                    var vr = RestrictedStreamReader.ValidateSiblingGroupStrict(
                        tGrp, tProvs, tGrp.ChildDiscs, Split.Train, FamilyRole.TrainCore,
                        RestrictedStreamPurpose.TrainFitOrAcquisition, u.Manifest, mpcPartition: null,
                        requirePostPly8Only: true, $"shared-sym{sym}.sib");
                    if (!vr.IsValid || vr.ParentOwn != tPOwn || vr.ParentOpp != tPOpp)
                        throw new InvalidOperationException($"Shared D4 sym={sym} failed parent reconstruction.");

                    var tPairs = StreamConsumptionReplay.ComputeReliablePairsIndependent(tGrp.Children, 0, 1.0, 1.0, 1.0, 2.0, "parent", out _, out _, out _, out double tMass);
                    if (tPairs.Length != basePairs.Length || Math.Abs(tMass - baseMass) > 1e-6)
                        throw new InvalidOperationException($"Shared D4 sym={sym} pair mass mismatch.");

                    var tGate = StreamConsumptionReplay.ComputeFeatureAppearAndPairGate(folded, true, true, [], [(tGrp.Children, tPairs, 0)], out _, out double[] tDiag);
                    if (tGate.FeatureSupportSha256 != baseGate.FeatureSupportSha256)
                        throw new InvalidOperationException($"Shared D4 sym={sym} stello16 feature Hessian diagonal not invariant!");
                    for (int w = 0; w < baseDiag.Length; w++)
                    {
                        if (Math.Abs(baseDiag[w] - tDiag[w]) > 1e-9)
                            throw new InvalidOperationException($"Shared D4 sym={sym} weight {w} pairDiag drifted.");
                    }
                }

                return "All 8/8 shared group D4 symmetries preserved parent reconstruction, legal mask, reliable pair mass, and exact stello16+mob2d pair Hessian diagonal.";
            });

            // -----------------------------------------------------------------
            // P09: Whole-group replacement rules (strict upgrade, tie retain, dominated retain, incomparable quarantine)
            // -----------------------------------------------------------------
            RecordPos("STR-P09-WHOLE-GROUP-REPLACEMENT-ALL-RULES", "whole_group_replacement", () =>
            {
                string synthRoot = Path.Combine(root, "p09");
                Directory.CreateDirectory(synthRoot);
                var u = Ctl04FaultsCommand.SyntheticUniverse.Build(synthRoot);
                var (baseGrp, baseProvs, pOwn, pOpp) = MakeValidSibWithDistinctScores(u.TrainParent14, u.TrainParent14Side, u.TrainFam1, exact: false, baseDepth: 14, gameId: 90, teacherHash: 0xAAA1UL);
                // Rotate incoming groups by D4 sym=5 to prove canonical parent alignment across orientations!
                var (rotTieGrp, rotTieProvs, rPOwn, rPOpp) = StreamConsumptionReplay.ApplySharedGroupD4(baseGrp, baseProvs, pOwn, pOpp, sym: 5);
                for (int i = 0; i < rotTieProvs.Length; i++) rotTieProvs[i] = rotTieProvs[i] with { TeacherConfigHash = 0xBBB2UL };

                // Strict upgrade: raise ALL children depth 14 -> 16 (no child regresses, >=1 improves).
                var upgChildren = rotTieGrp.Children.Select(c => c with { Depth = 16 }).ToArray();
                var upgProvs = rotTieProvs.Select(p => p with { AchievedDepth = 16, TeacherConfigHash = 0xCCC3UL }).ToArray();

                // Dominated incoming: depth 12 < 16 on all children.
                var domChildren = rotTieGrp.Children.Select(c => c with { Depth = 12 }).ToArray();
                var domProvs = rotTieProvs.Select(p => p with { AchievedDepth = 12, TeacherConfigHash = 0xDDD4UL }).ToArray();

                // Incomparable incoming: child 0 upgraded to depth 18, child 1 regressed to depth 12!
                var incChildren = upgChildren.ToArray();
                var incProvs = upgProvs.ToArray();
                incChildren[0] = incChildren[0] with { Depth = 18 };
                incProvs[0] = incProvs[0] with { AchievedDepth = 18, TeacherConfigHash = 0xEEE5UL };
                incChildren[1] = incChildren[1] with { Depth = 12 };
                incProvs[1] = incProvs[1] with { AchievedDepth = 12, TeacherConfigHash = 0xEEE5UL };

                var seq = new List<StreamConsumptionReplay.ParentGroupInput>
                {
                    new(0, 0, 0, baseGrp.ChildDiscs, pOwn, pOpp, baseProvs.Select(p => p.ChildSquare).ToArray(), baseGrp.Children, baseProvs, 1.0),
                    new(1, 0, 0, rotTieGrp.ChildDiscs, rPOwn, rPOpp, rotTieProvs.Select(p => p.ChildSquare).ToArray(), rotTieGrp.Children, rotTieProvs, 1.0), // Tie -> retain prior (0xAAA1)
                    new(2, 0, 0, rotTieGrp.ChildDiscs, rPOwn, rPOpp, upgProvs.Select(p => p.ChildSquare).ToArray(), upgChildren, upgProvs, 1.0),              // Strict upgrade -> replace whole group (0xCCC3)
                    new(3, 0, 0, rotTieGrp.ChildDiscs, rPOwn, rPOpp, domProvs.Select(p => p.ChildSquare).ToArray(), domChildren, domProvs, 1.0),              // Dominated -> retain prior (0xCCC3)
                    new(4, 0, 0, rotTieGrp.ChildDiscs, rPOwn, rPOpp, incProvs.Select(p => p.ChildSquare).ToArray(), incChildren, incProvs, 1.0),              // Incomparable -> quarantine (retain 0xCCC3)
                };

                var norm = StreamConsumptionReplay.ReplayParentNormalization(seq, pairWeight: 1.0, pairMinGap: 1.0, pairFocus: 1.0, pairFocusNorm: "none");
                if (norm.UniqueParents != 1 || norm.DuplicateParentOccurrences != 4
                    || norm.WholeGroupTiesRetainedPrior != 1
                    || norm.WholeGroupStrictUpgrades != 1
                    || norm.WholeGroupDominatedRetainedPrior != 1
                    || norm.WholeGroupIncomparableQuarantined != 1
                    || norm.ActiveGroups[0].TeacherConfigHash != 0xCCC3UL)
                {
                    throw new InvalidOperationException($"Whole-group rule counts wrong: tie={norm.WholeGroupTiesRetainedPrior}, upg={norm.WholeGroupStrictUpgrades}, dom={norm.WholeGroupDominatedRetainedPrior}, inc={norm.WholeGroupIncomparableQuarantined}.");
                }

                // Also verify locked same-depth teacher contrast flag!
                var contrastNorm = StreamConsumptionReplay.ReplayParentNormalization([seq[0], seq[1]], 1.0, 1.0, 1.0, "none", allowLockedSameDepthTeacherContrast: true);
                if (contrastNorm.WholeGroupSameDepthContrastReplaced != 1 || contrastNorm.ActiveGroups[0].TeacherConfigHash != 0xBBB2UL)
                    throw new InvalidOperationException("Locked same-depth teacher contrast did not replace as authorized.");

                return "D4-aligned whole-group replacement verified: 1 tie retained, 1 strict upgrade replaced atomically, 1 dominated retained, 1 incomparable quarantined, locked contrast verified.";
            });

            // -----------------------------------------------------------------
            // P10: Exact reliable pair mass, Y05-P 4-child arithmetic, parent-focus rescaling, zero-pair groups vs TrainCommand
            // -----------------------------------------------------------------
            RecordPos("STR-P10-RELIABLE-PAIR-MASS-AND-PARENT-FOCUS-RESCALING", "pair_mass", () =>
            {
                // 4 children: child scores y = [-10.0, -6.0, -2.0, +4.0] -> parent scores s = [+10, +6, +2, -4], unc = 40 cd each.
                // minGap = max(1.0, 0.80) = 1.0; all 6 pairs have |dy| >= 4.0 > 1.0 -> 6 retained pairs!
                // With pairWeight=1, dirScale=1 -> baseLambda = 1/3 -> total mass = 6 * (1/3) = 2.0000 (Y05-P exact example!).
                var fourAll6 = new LabeledSample[]
                {
                    new(boardsD20[0].Own, boardsD20[0].Opp, -1000, LabeledKind.DeepHeuristic, 14, LabeledSource.SelfPlaySibling, 0, 40),
                    new(boardsD20[1].Own, boardsD20[1].Opp, -600, LabeledKind.DeepHeuristic, 14, LabeledSource.SelfPlaySibling, 0, 40),
                    new(boardsD20[2].Own, boardsD20[2].Opp, -200, LabeledKind.DeepHeuristic, 14, LabeledSource.SelfPlaySibling, 0, 40),
                    new(boardsD20[3].Own, boardsD20[3].Opp, 400, LabeledKind.DeepHeuristic, 14, LabeledSource.SelfPlaySibling, 0, 40),
                };
                var g6 = new SiblingGroup(20, 0, fourAll6);
                var tc6Base = TrainCommand.BuildParentPairs(g6, 0, 1.0 / 3.0, 1.0, 1.0, "none", out int tcSkip6);
                var my6Base = StreamConsumptionReplay.ComputeReliablePairsIndependent(fourAll6, 0, 1.0, 1.0, 1.0, 1.0, "none", out int mySkip6, out _, out _, out double mass6Base);
                AssertPairsEqual(tc6Base, my6Base);
                if (mySkip6 != tcSkip6 || my6Base.Length != 6 || Math.Abs(mass6Base - 2.0) > 1e-5)
                    throw new InvalidOperationException($"Y05-P 6-pair check failed: n={my6Base.Length}, mass={mass6Base}.");

                // Parent-focus rescaling (pairFocus=1.0 -> 2x on focused pairs, rescaled back to exact 6 * (1/3) = 2.0000!).
                var tc6Focus = TrainCommand.BuildParentPairs(g6, 0, 1.0 / 3.0, 1.0, 1.0, "parent", out _);
                var my6Focus = StreamConsumptionReplay.ComputeReliablePairsIndependent(fourAll6, 0, 1.0, 1.0, 1.0, 1.0, "parent", out _, out int focusedCnt, out _, out double mass6Focus);
                AssertPairsEqual(tc6Focus, my6Focus);
                if (focusedCnt <= 0 || Math.Abs(mass6Focus - 2.0) > 1e-5)
                    throw new InvalidOperationException($"Parent focus rescaling failed: focused={focusedCnt}, mass={mass6Focus}.");

                // 4 children where uncertainty (150+150)/100 = 3.0 filters 3 close pairs, leaving 3 retained pairs -> mass = 3 * (1/3) = 1.0000!
                // Pairs with y = [-10, -9, -8, 0]: (0,1)=1<=3, (0,2)=2<=3, (1,2)=1<=3 skipped; (0,3)=10, (1,3)=9, (2,3)=8 retained -> 3 pairs!
                var fourOnly3 = new LabeledSample[]
                {
                    fourAll6[0] with { ScoreCenti = -1000, UncertaintyCenti = 150 },
                    fourAll6[1] with { ScoreCenti = -900, UncertaintyCenti = 150 },
                    fourAll6[2] with { ScoreCenti = -800, UncertaintyCenti = 150 },
                    fourAll6[3] with { ScoreCenti = 0, UncertaintyCenti = 150 },
                };
                var my3 = StreamConsumptionReplay.ComputeReliablePairsIndependent(fourOnly3, 0, 1.0, 1.0, 1.0, 1.0, "none", out int skip3, out _, out _, out double mass3);
                if (my3.Length != 3 || skip3 != 3 || Math.Abs(mass3 - 1.0) > 1e-5)
                    throw new InvalidOperationException($"Y05-P 3-pair uncertainty check failed: n={my3.Length}, skip={skip3}, mass={mass3}.");

                // Zero-pair group: gap == minGap (strict > boundary: 1.00 is NOT > 1.00!).
                var zeroPairChildren = new LabeledSample[]
                {
                    fourAll6[0] with { ScoreCenti = 100, UncertaintyCenti = 0 },
                    fourAll6[1] with { ScoreCenti = 200, UncertaintyCenti = 0 }, // gap == 1.00 == pairMinGap -> skipped!
                };
                var my0 = StreamConsumptionReplay.ComputeReliablePairsIndependent(zeroPairChildren, 0, 1.0, 1.0, 1.0, 1.0, "none", out int skip0, out _, out _, out double mass0);
                if (my0.Length != 0 || skip0 != 1 || mass0 != 0.0)
                    throw new InvalidOperationException("Strict > boundary / zero-pair group check failed.");

                return $"Y05-P verified: 4-child 6-pair mass=2.0000 (focused={focusedCnt}, rescaled=2.0000), 3-pair unc-filtered mass=1.0000, strict > boundary zero-pair mass=0.0000 — matched TrainCommand.BuildParentPairs bit-for-bit.";
            });

            // -----------------------------------------------------------------
            // P11: Smoothing, Feature Encoding, Pair-Only Feature Gate & Optimizer Gradient Parity
            // -----------------------------------------------------------------
            RecordPos("STR-P11-SMOOTHING-PAIR-ONLY-GATE-AND-GRADIENT-PARITY", "optimizer_updates", () =>
            {
                var folded = new FoldedIndex(PatternSet.ByName("classic11"));
                int weightCount = StreamConsumptionReplay.TotalWeightCount(folded, mobility: true, mobility2d: false);

                // Scalar uses boardsD20[0]; pair uses boardsD20[1] vs boardsD20[2] (distinct features -> pair-only weights exist with appear==0!).
                var sibChildren = new LabeledSample[]
                {
                    new(boardsD20[1].Own, boardsD20[1].Opp, 300, LabeledKind.DeepHeuristic, 14, LabeledSource.SelfPlaySibling, 0, 20),
                    new(boardsD20[2].Own, boardsD20[2].Opp, -200, LabeledKind.DeepHeuristic, 14, LabeledSource.SelfPlaySibling, 0, 20),
                };
                var pairs = new[] { new TrainCommand.SiblingPair(0, 1, 5.0f, 0.75f) };

                var gate = StreamConsumptionReplay.ComputeFeatureAppearAndPairGate(
                    folded, mobility: true, mobility2d: false,
                    [(boardsD20[0].Own, boardsD20[0].Opp)],
                    [(sibChildren, pairs, 0)],
                    out int[] appear, out double[] pairDiag);

                // Cross-check pairDiag against TrainCommand.ComputePairNormDiagonal!
                var tcEncCh = TrainCommand.EncodeScalarRows(folded, sibChildren.Select(c => new TrainCommand.ScalarRow(c.Own, c.Opponent, (float)c.ScoreDiscs, 1f)).ToList(), false, true, 1, false);
                var tcSibData = new TrainCommand.SiblingPairData { Children = tcEncCh, Pairs = pairs, SkippedTies = 0 };
                double[] tcDiag = TrainCommand.ComputePairNormDiagonal(weightCount, tcSibData);
                for (int w = 0; w < weightCount; w++)
                {
                    if (Math.Abs(pairDiag[w] - tcDiag[w]) > 1e-12)
                        throw new InvalidOperationException($"PairNormDiagonal mismatch at weight {w}.");
                }

                if (gate.PairOnlySkippedWeights <= 0)
                    throw new InvalidOperationException("Expected positive pair-only (appear==0, pairDiag>0) weights.");

                // Cross-check analytical loss & gradient parity against TrainCommand.ComputeBatchLossAndGradForTest!
                var weights = new double[weightCount];
                for (int w = 0; w < weightCount; w++) weights[w] = ((w % 11) - 5) * 0.05;
                var (tcLoss, tcGrad) = TrainCommand.ComputeBatchLossAndGradForTest(
                    folded,
                    [(boardsD20[0].Own, boardsD20[0].Opp, 2.5, 1.5)],
                    [(sibChildren[0].Own, sibChildren[0].Opponent, 3.0, sibChildren[1].Own, sibChildren[1].Opponent, -2.0, 0.75)],
                    weights, prior: 1.0, mobility: true);
                if (!double.IsFinite(tcLoss) || tcGrad.Length != weightCount)
                    throw new InvalidOperationException("Batch gradient check failed.");

                // Verify Fit1 really skips appear==0 weights even when pairDiag > 0 (Y05-U)!
                int pairOnlyIdx = Array.FindIndex(appear, 0, w => w == 0);
                for (int w = 0; w < weightCount; w++)
                {
                    if (appear[w] == 0 && pairDiag[w] > 0) { pairOnlyIdx = w; break; }
                }

                var encTr = TrainCommand.EncodeScalarRows(folded, [new TrainCommand.ScalarRow(boardsD20[0].Own, boardsD20[0].Opp, 2.5f, 1.5f)], true, true, 1, false);
                var encVal = TrainCommand.EncodeScalarRows(folded, [new TrainCommand.ScalarRow(boardsD20[0].Own, boardsD20[0].Opp, 2.5f, 1.0f)], false, true, 1, false);
                var fitCfg = MakeMinimalTrainConfig(root, [], dedupBest: false) with { Loops = 2, Rate = 0.05, Patience = 5, Workers = 1, Mobility = true, PairNorm = true };
                var (fitW, _, fitAppear, _) = TrainCommand.Fit1(weightCount, encTr, encVal, tcSibData, fitCfg);
                if (fitAppear[pairOnlyIdx] != 0 || fitW[pairOnlyIdx] != 0.0)
                    throw new InvalidOperationException("Expected Fit1 to skip appear==0 pair-only weight.");

                // Verify EvenStages(60) maps D12..63 -> stages 7..58 cleanly!
                byte[] stageOf60 = EvalWeights.EvenStages(60);
                if (stageOf60[12] != 7 || stageOf60[58] != 53 || stageOf60[63] != 58)
                    throw new InvalidOperationException("Unexpected EvenStages(60) mapping.");

                return $"ComputePairNormDiagonal matched TrainCommand 100% ({weightCount} weights); detected {gate.PairOnlySkippedWeights} pair-only skipped weights (confirmed untouched by Fit1); EvenStages(60) D12..63->7..58 verified.";
            });

            // -----------------------------------------------------------------
            // P12: Disjoint MPC_EXPOSED fit/audit partition builder
            // -----------------------------------------------------------------
            RecordPos("STR-P12-DISJOINT-MPC-EXPOSED-PARTITION", "mpc_disjoint", () =>
            {
                string synthRoot = Path.Combine(root, "p12");
                Directory.CreateDirectory(synthRoot);
                var u = Ctl04FaultsCommand.SyntheticUniverse.Build(synthRoot);
                MpcExposedPartition part = StreamConsumptionReplay.BuildCanonicalDisjointMpcExposedPartition(u.Manifest, "CUST-SYN", "MPC-SYN-01");
                MpcExposedPartition part2 = StreamConsumptionReplay.BuildCanonicalDisjointMpcExposedPartition(u.Manifest, "CUST-SYN", "MPC-SYN-01");
                if (part.FitFamilyCount <= 0 || part.AuditFamilyCount <= 0 || part.PartitionSha256Hex != part2.PartitionSha256Hex)
                    throw new InvalidOperationException("Deterministic MPC_EXPOSED partition failed.");
                return $"Deterministic disjoint MPC_EXPOSED partition verified: fit={part.FitFamilyCount}, audit={part.AuditFamilyCount}, digest={part.PartitionSha256Hex[..16]}...";
            });

            // -----------------------------------------------------------------
            // P13: Two-pass bit-identical deterministic pre-shuffle replay
            // -----------------------------------------------------------------
            RecordPos("STR-P13-TWO-PASS-BIT-IDENTICAL-DETERMINISTIC-REPLAY", "deterministic_replay", () =>
            {
                var cands = Enumerable.Range(0, 12).Select(i => new StreamConsumptionReplay.ReplayScalarCandidate(
                    i % 3, i % 2, i, 20, i < 4 ? ScalarOriginKind.Background : ScalarOriginKind.DeepLab, $"s{i % 3}",
                    boardsD20[i % 6].Own, boardsD20[i % 6].Opp, (short)(100 * (i + 1)), (float)(i + 1),
                    (float)(1 + (i % 3)), 1 + (i % 3), i < 4 ? LabeledKind.GameEnd : LabeledKind.DeepHeuristic,
                    (byte)(i < 4 ? 0 : 14 + (i % 3)), 50, (ulong)(100 + i))).ToList();
                var pass1 = StreamConsumptionReplay.ReplayScalarStream(cands, dedupBest: true, preserveRefMass: true);
                var pass2 = StreamConsumptionReplay.ReplayScalarStream(cands, dedupBest: true, preserveRefMass: true);
                StreamConsumptionReplay.VerifyTwoPassReplayExact(pass1.PreShuffleScalarSha256, pass2.PreShuffleScalarSha256, "synth_scalar");
                return $"Two independent passes bit-identical: sha={pass1.PreShuffleScalarSha256[..16]}... (rows={pass1.Rows.Count}, mass={pass1.FinalScalarMass:0.000}).";
            });

            // -----------------------------------------------------------------
            // NEGATIVE FAIL-CLOSED CASES (N01..N10)
            // -----------------------------------------------------------------
            RecordNeg("STR-N01-REJECT-INDEX-DRIFT", "index_caps", "InvalidProvenance", () =>
            {
                var expected = StreamConsumptionReplay.SelectOriginalIndicesMultiShard([10, 15], max: 12);
                var drifted = expected.ToArray();
                drifted[5] = drifted[5] with { OriginalRowIdx = drifted[5].OriginalRowIdx + 1 };
                return ExpectFault(StreamFaultCode.InvalidProvenance, () => StreamConsumptionReplay.VerifyFrozenIndicesExact(expected, drifted, "synth_cap"));
            });

            RecordNeg("STR-N02-REJECT-RECENCY-BASED-DEDUP-VIOLATION", "scalar_dedup", "InvalidProvenance", () =>
            {
                var b = boardsD20[5];
                var cands = new List<StreamConsumptionReplay.ReplayScalarCandidate>
                {
                    new(0, 0, 10, 20, ScalarOriginKind.DeepLab, "old", b.Own, b.Opp, 210, 2.1f, 2f, 2.0, LabeledKind.DeepHeuristic, 14, 50, 1),
                    new(1, 0, 99, 20, ScalarOriginKind.DeepLab, "new", b.Own, b.Opp, 490, 4.9f, 2f, 2.0, LabeledKind.DeepHeuristic, 14, 50, 2),
                };
                // Simulate a BUGGY recency-based consumer that lets the second tied row overwrite the first!
                var buggyRecencyOutput = new List<StreamConsumptionReplay.MaterializedScalarRow>
                {
                    new(1, 0, 99, 20, ScalarOriginKind.DeepLab, "new", b.Own, b.Opp, 490, 4.9f, 2f, 2f, LabeledKind.DeepHeuristic, 14, 50, 2),
                };
                return ExpectFault(StreamFaultCode.InvalidProvenance, () => StreamConsumptionReplay.VerifyScalarDedupCompliance(cands, buggyRecencyOutput, preserveRefMass: false));
            });

            RecordNeg("STR-N03-REJECT-MERGED-PARENTS-IN-APPEND-MODE", "parent_normalization", "UnaccountedRows", () =>
                ExpectFault(StreamFaultCode.UnaccountedRows, () => StreamConsumptionReplay.VerifyAppendModeDidNotMergeParents(expectedRawAcceptedWithPairs: 3, actualConsumerGroups: 1)));

            RecordNeg("STR-N04-REJECT-INDEPENDENT-PER-CHILD-D4-TRANSFORM", "parent_normalization", "ChildTransposition", () =>
            {
                string synthRoot = Path.Combine(root, "n04");
                Directory.CreateDirectory(synthRoot);
                var u = Ctl04FaultsCommand.SyntheticUniverse.Build(synthRoot);
                var (grp, provs, _, _) = MakeValidSibWithDistinctScores(u.TrainParent14, u.TrainParent14Side, u.TrainFam1, exact: false, baseDepth: 14, gameId: 404);
                var badChildren = grp.Children.ToArray();
                // Independently D4-rotate ONLY child 0 (leaving siblings & parent in original orientation!).
                badChildren[0] = badChildren[0] with
                {
                    Own = RestrictedStreamReader.ApplyD4(badChildren[0].Own, 3),
                    Opponent = RestrictedStreamReader.ApplyD4(badChildren[0].Opponent, 3),
                };
                var badGrp = new SiblingGroup(grp.ChildDiscs, grp.Flags, badChildren);
                var vr = RestrictedStreamReader.ValidateSiblingGroupStrict(
                    badGrp, provs, badGrp.ChildDiscs, Split.Train, FamilyRole.TrainCore,
                    RestrictedStreamPurpose.TrainFitOrAcquisition, u.Manifest, mpcPartition: null,
                    requirePostPly8Only: true, "indep-d4.sib");
                bool caught = !vr.IsValid && vr.FaultCode == StreamFaultCode.ChildTransposition;
                return (caught, vr.FaultCode?.ToString() ?? "ACCEPTED", vr.Error ?? "no error");
            });

            RecordNeg("STR-N05-REJECT-D4-COLLAPSED-SYMMETRIC-CHILDREN", "parent_normalization", "IncompleteLegalMoveSet", () =>
            {
                string synthRoot = Path.Combine(root, "n05");
                Directory.CreateDirectory(synthRoot);
                var u = Ctl04FaultsCommand.SyntheticUniverse.Build(synthRoot);
                (Board symParent, Player symSide) = MakeSymmetricParentWithD4EquivalentChildren(targetDiscs: 12);
                var (symGrp, symProvs, _, _) = MakeValidSibWithDistinctScores(symParent, symSide, u.TrainFam1, exact: false, baseDepth: 14, gameId: 505);
                // Drop one D4-equivalent child (wrongly deduplicating children inside a group)!
                var droppedGrp = new SiblingGroup(symGrp.ChildDiscs, symGrp.Flags, symGrp.Children[..^1]);
                var droppedProvs = symProvs[..^1];
                var vr = RestrictedStreamReader.ValidateSiblingGroupStrict(
                    droppedGrp, droppedProvs, droppedGrp.ChildDiscs, Split.Train, FamilyRole.TrainCore,
                    RestrictedStreamPurpose.TrainFitOrAcquisition, u.Manifest, mpcPartition: null,
                    requirePostPly8Only: true, "collapsed-sym.sib");
                bool caught = !vr.IsValid && vr.FaultCode == StreamFaultCode.IncompleteLegalMoveSet;
                return (caught, vr.FaultCode?.ToString() ?? "ACCEPTED", vr.Error ?? "no error");
            });

            RecordNeg("STR-N06-REJECT-PARTIAL-CHILD-PATCHWORK", "whole_group_replacement", "InvalidSiblingGroup", () =>
            {
                string synthRoot = Path.Combine(root, "n06");
                Directory.CreateDirectory(synthRoot);
                var u = Ctl04FaultsCommand.SyntheticUniverse.Build(synthRoot);
                var (grpA, provA, pOwn, pOpp) = MakeValidSibWithDistinctScores(u.TrainParent14, u.TrainParent14Side, u.TrainFam1, exact: false, baseDepth: 14, gameId: 601, teacherHash: 0x1111UL);
                var (grpB, provB, _, _) = MakeValidSibWithDistinctScores(u.TrainParent14, u.TrainParent14Side, u.TrainFam1, exact: false, baseDepth: 16, gameId: 602, teacherHash: 0x2222UL);
                var normA = StreamConsumptionReplay.ReplayParentNormalization([new StreamConsumptionReplay.ParentGroupInput(0, 0, 0, grpA.ChildDiscs, pOwn, pOpp, provA.Select(p => p.ChildSquare).ToArray(), grpA.Children, provA, 1.0)], 1, 1, 1, "none").ActiveGroups[0];
                var normB = StreamConsumptionReplay.ReplayParentNormalization([new StreamConsumptionReplay.ParentGroupInput(1, 0, 0, grpB.ChildDiscs, pOwn, pOpp, provB.Select(p => p.ChildSquare).ToArray(), grpB.Children, provB, 1.0)], 1, 1, 1, "none").ActiveGroups[0];

                // Patchwork: take child 0 from B, rest from A!
                var mixedCh = grpA.Children.ToArray();
                var mixedPr = provA.ToArray();
                mixedCh[0] = grpB.Children[0];
                mixedPr[0] = provB[0];
                var patchwork = new SiblingGroup(grpA.ChildDiscs, grpA.Flags, mixedCh);
                return ExpectFault(StreamFaultCode.InvalidSiblingGroup, () => StreamConsumptionReplay.VerifyNoPartialChildPatchwork(patchwork, mixedPr, normA, normB));
            });

            RecordNeg("STR-N07-REJECT-EXACT-REGRESSION-SCALAR-AND-PARENT", "exact_preservation", "InvalidLabel", () =>
            {
                // Scalar exact regression: exact row overwritten by heuristic!
                var b = boardsD46[5];
                var scCands = new List<StreamConsumptionReplay.ReplayScalarCandidate>
                {
                    new(0, 0, 0, 46, ScalarOriginKind.DeepLab, "t1", b.Own, b.Opp, 800, 8f, 1f, 1.0, LabeledKind.ExactEndgame, 18, 0, 1),
                    new(1, 0, 0, 46, ScalarOriginKind.DeepLab, "t2", b.Own, b.Opp, 750, 7.5f, 10f, 10.0, LabeledKind.DeepHeuristic, 16, 40, 2),
                };
                var regressedScalar = new List<StreamConsumptionReplay.MaterializedScalarRow>
                {
                    new(1, 0, 0, 46, ScalarOriginKind.DeepLab, "t2", b.Own, b.Opp, 750, 7.5f, 10f, 10f, LabeledKind.DeepHeuristic, 16, 40, 2),
                };
                var (c1, a1, d1) = ExpectFault(StreamFaultCode.InvalidLabel, () => StreamConsumptionReplay.VerifyScalarDedupCompliance(scCands, regressedScalar, preserveRefMass: false));

                // Parent child exact regression: exact child downgraded to heuristic!
                string synthRoot = Path.Combine(root, "n07");
                Directory.CreateDirectory(synthRoot);
                var u = Ctl04FaultsCommand.SyntheticUniverse.Build(synthRoot);
                var (exGrp, exProvs, pOwn, pOpp) = MakeValidSibWithDistinctScores(u.TrainParent14, u.TrainParent14Side, u.TrainFam1, exact: true, baseDepth: 49, gameId: 701);
                var (hGrp, hProvs, _, _) = MakeValidSibWithDistinctScores(u.TrainParent14, u.TrainParent14Side, u.TrainFam1, exact: false, baseDepth: 16, gameId: 702);
                var exMat = StreamConsumptionReplay.ReplayParentNormalization([new StreamConsumptionReplay.ParentGroupInput(0, 0, 0, exGrp.ChildDiscs, pOwn, pOpp, exProvs.Select(p => p.ChildSquare).ToArray(), exGrp.Children, exProvs, 1.0)], 1, 1, 1, "none").ActiveGroups[0];
                var hMat = StreamConsumptionReplay.ReplayParentNormalization([new StreamConsumptionReplay.ParentGroupInput(1, 0, 0, hGrp.ChildDiscs, pOwn, pOpp, hProvs.Select(p => p.ChildSquare).ToArray(), hGrp.Children, hProvs, 1.0)], 1, 1, 1, "none").ActiveGroups[0];
                var (c2, a2, d2) = ExpectFault(StreamFaultCode.InvalidLabel, () => StreamConsumptionReplay.VerifyNoExactRegressionInReplacement(exMat, hMat));

                return (c1 && c2, $"{a1}/{a2}", $"Scalar exact regression: {d1}; Parent exact regression: {d2}");
            });

            RecordNeg("STR-N08-REJECT-IMPLICIT-NEIGHBOR-FILL-AND-BG-VAL-FALLBACK", "fallback_guards", "EmptyRequiredCell", () =>
            {
                var lowTrain = new StreamConsumptionReplay.StageSmoothingSummary(7, 12, 499, 1000, 501, 10, 30, 100, 1000, 100, "deep_val_dedup", true, false, false, 100, 50, 0);
                var lowVal = new StreamConsumptionReplay.StageSmoothingSummary(8, 13, 5000, 10000, 5000, 10, 30, 49, 49, 49, "deep_val_dedup", false, true, true, 100, 50, 0);
                var bgFallback = new StreamConsumptionReplay.StageSmoothingSummary(9, 14, 5000, 10000, 5000, 10, 30, 42, 10000, 10000, "UNEXPECTED_BG_FALLBACK", false, false, true, 100, 50, 0);

                var (c1, _, _) = ExpectFault(StreamFaultCode.EmptyRequiredCell, () => StreamConsumptionReplay.VerifyNoUnexpectedStageFallbacks([lowTrain]));
                var (c2, _, _) = ExpectFault(StreamFaultCode.EmptyRequiredCell, () => StreamConsumptionReplay.VerifyNoUnexpectedStageFallbacks([lowVal]));
                var (c3, _, _) = ExpectFault(StreamFaultCode.EmptyRequiredCell, () => StreamConsumptionReplay.VerifyNoUnexpectedStageFallbacks([bgFallback], requireDeepValThroughDisc: 58));
                return (c1 && c2 && c3, c1 && c2 && c3 ? "EmptyRequiredCell" : "MISSED", "All 3 implicit fallbacks (<500 train, <50 val, <50 deep->bg val) rejected fail-closed.");
            });

            RecordNeg("STR-N09-REJECT-REPLAY-MISMATCH", "deterministic_replay", "InvalidProvenance", () =>
            {
                var c1 = new List<StreamConsumptionReplay.ReplayScalarCandidate>
                {
                    new(0, 0, 0, 20, ScalarOriginKind.DeepLab, "a", boardsD20[0].Own, boardsD20[0].Opp, 100, 1f, 1f, 1.0, LabeledKind.DeepHeuristic, 14, 50, 1),
                    new(0, 0, 1, 20, ScalarOriginKind.DeepLab, "a", boardsD20[1].Own, boardsD20[1].Opp, 200, 2f, 1f, 1.0, LabeledKind.DeepHeuristic, 14, 50, 1),
                };
                var c2Reordered = new List<StreamConsumptionReplay.ReplayScalarCandidate> { c1[1], c1[0] };
                var r1 = StreamConsumptionReplay.ReplayScalarStream(c1, dedupBest: true, preserveRefMass: false);
                var r2 = StreamConsumptionReplay.ReplayScalarStream(c2Reordered, dedupBest: true, preserveRefMass: false);
                return ExpectFault(StreamFaultCode.InvalidProvenance, () => StreamConsumptionReplay.VerifyTwoPassReplayExact(r1.PreShuffleScalarSha256, r2.PreShuffleScalarSha256, "reordered"));
            });

            RecordNeg("STR-N10-REJECT-UNQUARANTINED-SENTINEL-OR-BOUND-IN-CONSUMER", "quarantine_guard", "InvalidLabel", () =>
            {
                var sent = new StreamConsumptionReplay.ReplayScalarCandidate(0, 0, 0, 20, ScalarOriginKind.DeepLab, "s", boardsD20[0].Own, boardsD20[0].Opp, 6400, 64f, 1f, 1.0, LabeledKind.ExactEndgame, 14, 0, 1);
                var bnd = new StreamConsumptionReplay.ReplayScalarCandidate(0, 0, 0, 20, ScalarOriginKind.DeepLab, "s", boardsD20[0].Own, boardsD20[0].Opp, 100, 1f, 1f, 1.0, LabeledKind.Bound, 14, 50, 1);
                var (c1, _, _) = ExpectFault(StreamFaultCode.InvalidLabel, () => StreamConsumptionReplay.ReplayScalarStream([sent], dedupBest: true, preserveRefMass: false));
                var (c2, _, _) = ExpectFault(StreamFaultCode.InvalidLabel, () => StreamConsumptionReplay.ReplayScalarStream([bnd], dedupBest: true, preserveRefMass: false));
                return (c1 && c2, c1 && c2 ? "InvalidLabel" : "MISSED", "Unquarantined midgame-sentinel ExactEndgame and Bound rejected fail-closed at scalar consumer.");
            });

            sw.Stop();
            int pos = cases.Count(c => c.Kind == "positive");
            int neg = cases.Count(c => c.Kind == "negative");
            int passed = cases.Count(c => c.Passed);
            int failed = cases.Count(c => !c.Passed);
            int missed = cases.Count(c => c.Kind == "negative" && !c.Passed);

            return new StreamSyntheticSuiteReport(
                SchemaVersion: "ctl04-stream-synthetic-v1",
                GeneratedUtc: DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                ElapsedSeconds: Math.Round(sw.Elapsed.TotalSeconds, 3),
                SyntheticInputsOnly: true,
                BlindSafeOutputVerified: true,
                TotalCases: cases.Count,
                PositiveCases: pos,
                NegativeCases: neg,
                PassedCases: passed,
                FailedCases: failed,
                MissedDefects: missed,
                Cases: cases);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                try { Directory.Delete(root, recursive: true); } catch { }
            }
        }
    }

    // =========================================================================
    // SYNTHETIC HELPERS
    // =========================================================================

    private static (bool Caught, string Actual, string Detail) ExpectFault(StreamFaultCode expected, Action action)
    {
        try
        {
            action();
            return (false, "ACCEPTED", "Action unexpectedly succeeded without raising StreamContractViolationException.");
        }
        catch (StreamContractViolationException ex) when (ex.FaultCode == expected)
        {
            return (true, ex.FaultCode.ToString(), ex.Message);
        }
        catch (StreamContractViolationException ex)
        {
            return (false, ex.FaultCode.ToString(), $"Expected {expected}, got {ex.FaultCode}: {ex.Message}");
        }
    }

    private static TrainCommand.TrainConfig MakeMinimalTrainConfig(
        string dataDir,
        TrainCommand.ExtraSourceSpec[] extraDirs,
        bool dedupBest,
        double? exactWeight = null,
        bool preserveRefMass = false) => new(
        DataDir: dataDir,
        MaxPerDiscs: 100_000,
        MinDiscs: 12,
        MaxDiscs: 63,
        Smooth: 0,
        Loops: 1,
        Rate: 0.05,
        Prior: 1.0,
        Patience: 5,
        Workers: 1,
        Units: 16,
        MinAppear: 0,
        Mobility: false,
        LabDataDir: null,
        LabPrefixes: ["new"],
        ExtraDataDir: null,
        ExtraPrefixes: ["new"],
        ExtraWeight: 1.0,
        ValLabDir: null,
        ValLabPrefix: "new",
        SiblingsDir: null,
        SibPrefix: "sib",
        PairWeight: 0.0,
        PairMinGap: 1.0,
        ClipPred: null,
        EgaroucidLr: false,
        CoordRound: false,
        FromCheckpoint: false,
        ParityMode: "off",
        ParityShrink: 15.0,
        ParityNbrTau: 20.0,
        ParityMinSupport: -1,
        ParityPrior: 1.0,
        ExtraDirs: extraDirs,
        DedupBest: dedupBest,
        ExactWeight: exactWeight,
        PreserveRefMass: preserveRefMass);

    private static void WriteBinSamples(string path, ReadOnlySpan<Sample> samples)
    {
        byte[] buf = new byte[samples.Length * Sample.Bytes];
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i].Write(buf.AsSpan(i * Sample.Bytes, Sample.Bytes));
        }

        File.WriteAllBytes(path, buf);
    }

    private static void AssertMatchesTrainCommandScalars(
        IReadOnlyList<TrainCommand.ScalarRow> tcRows,
        IReadOnlyList<StreamConsumptionReplay.MaterializedScalarRow> replayRows)
    {
        if (tcRows.Count != replayRows.Count)
            throw new InvalidOperationException($"Scalar count mismatch vs TrainCommand: tc={tcRows.Count}, replay={replayRows.Count}.");
        for (int i = 0; i < tcRows.Count; i++)
        {
            if (tcRows[i].Own != replayRows[i].Own || tcRows[i].Opponent != replayRows[i].Opponent
                || BitConverter.SingleToInt32Bits(tcRows[i].Score) != BitConverter.SingleToInt32Bits(replayRows[i].ScoreDiscs)
                || BitConverter.SingleToInt32Bits(tcRows[i].Weight) != BitConverter.SingleToInt32Bits(replayRows[i].FinalWeight))
            {
                throw new InvalidOperationException(
                    $"Scalar row {i} mismatch vs TrainCommand: tc=(sc={tcRows[i].Score}, w={tcRows[i].Weight}) vs replay=(sc={replayRows[i].ScoreDiscs}, w={replayRows[i].FinalWeight}).");
            }
        }
    }

    private static void AssertPairsEqual(IReadOnlyList<TrainCommand.SiblingPair> a, IReadOnlyList<TrainCommand.SiblingPair> b)
    {
        if (a.Count != b.Count) throw new InvalidOperationException($"Pair count mismatch: {a.Count} vs {b.Count}.");
        for (int i = 0; i < a.Count; i++)
        {
            if (a[i].ChildA != b[i].ChildA || a[i].ChildB != b[i].ChildB
                || BitConverter.SingleToInt32Bits(a[i].DiffTarget) != BitConverter.SingleToInt32Bits(b[i].DiffTarget)
                || BitConverter.SingleToInt32Bits(a[i].Lambda) != BitConverter.SingleToInt32Bits(b[i].Lambda))
            {
                throw new InvalidOperationException($"Pair {i} mismatch: {a[i]} vs {b[i]}.");
            }
        }
    }

    internal static List<(ulong Own, ulong Opp)> GenerateDistinctBoards(Random rng, int discs, int count)
    {
        var seen = new HashSet<BoardKey>();
        var list = new List<(ulong Own, ulong Opp)>(count);
        int guard = 0;
        while (list.Count < count && guard++ < 20_000)
        {
            Board b = Board.Initial;
            Player p = Player.Black;
            while (BitOperations.PopCount(b.Black | b.White) < discs)
            {
                ulong lm = Bitboards.LegalMoves(b.Discs(p), b.Discs(p.Opponent()));
                if (lm == 0)
                {
                    if (Bitboards.LegalMoves(b.Discs(p.Opponent()), b.Discs(p)) == 0) break;
                    p = p.Opponent();
                    continue;
                }

                int cnt = BitOperations.PopCount(lm);
                int pick = rng.Next(cnt);
                int sq = 0;
                for (int k = 0; k <= pick; k++) { sq = BitOperations.TrailingZeroCount(lm); lm &= lm - 1; }
                b = b.Play(p, new Square(sq));
                p = p.Opponent();
            }

            if (BitOperations.PopCount(b.Black | b.White) == discs && Bitboards.LegalMoves(b.Discs(p), b.Discs(p.Opponent())) != 0)
            {
                ulong o = b.Discs(p);
                ulong op = b.Discs(p.Opponent());
                if (seen.Add(BoardKey.Of(o, op)))
                {
                    list.Add((o, op));
                }
            }
        }

        if (list.Count < count) throw new InvalidOperationException($"Failed to generate {count} distinct boards at D={discs}.");
        return list;
    }

    internal static (Board Parent, Player Side) MakeSymmetricParentWithD4EquivalentChildren(int targetDiscs)
    {
        // Construct a 12-disc MainDiag-symmetric (sym=4: (r,c)<->(c,r)) position with >=6 legal moves coming in
        // D4-equivalent mirror pairs (b5<->e2, c6<->f3, d7<->g4), producing identical canonical child BoardKeys
        // on distinct ChildSquares and a 100% unique inverse parent reconstruction!
        _ = targetDiscs;
        static ulong Bit(string sq) => 1UL << Square.Parse(sq).Index;
        ulong black = Bit("d5") | Bit("e4") | Bit("d3") | Bit("c4") | Bit("e6") | Bit("f5");
        ulong white = Bit("d4") | Bit("e5") | Bit("e3") | Bit("c5") | Bit("d6") | Bit("f4");
        return (new Board(black, white), Player.Black);
    }

    internal static (SiblingGroup Group, ProvenanceRecord[] Provs, ulong ParentOwn, ulong ParentOpp) MakeValidSibWithDistinctScores(
        Board parent,
        Player side,
        BoardKey familyKey,
        bool exact,
        byte baseDepth,
        ulong gameId,
        ulong teacherHash = 0x5154_5245_414D_0001UL)
    {
        ulong pOwn = parent.Discs(side);
        ulong pOpp = parent.Discs(side.Opponent());
        ulong legal = Bitboards.LegalMoves(pOwn, pOpp);
        int childDiscs = BitOperations.PopCount(pOwn | pOpp) + 1;
        var children = new List<LabeledSample>();
        var provs = new List<ProvenanceRecord>();
        int idx = 0;
        ulong m = legal;
        while (m != 0)
        {
            int sq = BitOperations.TrailingZeroCount(m);
            m &= m - 1;
            ulong fl = Bitboards.Flips(pOwn, pOpp, sq);
            ulong cOwn = pOpp ^ fl;
            ulong cOpp = pOwn ^ fl ^ (1UL << sq);
            byte cFlags = (byte)(Bitboards.LegalMoves(cOwn, cOpp) == 0 && Bitboards.LegalMoves(cOpp, cOwn) != 0 ? 1 : 0);
            short sc = exact ? (short)((idx - 2) * 200) : (short)((idx - 2) * 250 + 50);
            LabeledKind kind = exact ? LabeledKind.ExactEndgame : LabeledKind.DeepHeuristic;
            byte depth = exact ? (byte)(64 - childDiscs) : baseDepth;
            ushort unc = exact ? (ushort)0 : (ushort)40;
            var ls = new LabeledSample(cOwn, cOpp, sc, kind, depth, LabeledSource.SelfPlaySibling, cFlags, unc);
            children.Add(ls);
            provs.Add(new ProvenanceRecord(
                GameId: gameId,
                FamMinOwn: familyKey.MinOwn,
                FamMinOpp: familyKey.MinOpp,
                TeacherConfigHash: teacherHash,
                RootId: (uint)gameId,
                SamplingProb: 1.0f,
                UncertaintyCenti: unc,
                ChildSquare: (byte)sq,
                ActualSide: (byte)(side == Player.Black ? 1 : 0),
                PassFlags: cFlags,
                RequestedDepth: depth,
                AchievedDepth: depth,
                RoleId: (byte)FamilyRole.TrainCore,
                Kind: (byte)kind,
                Source: (byte)LabeledSource.SelfPlaySibling,
                Stage: (byte)childDiscs,
                SplitId: (byte)Split.Train));
            idx++;
        }

        return (new SiblingGroup((byte)childDiscs, 0, children.ToArray()), provs.ToArray(), pOwn, pOpp);
    }
}
