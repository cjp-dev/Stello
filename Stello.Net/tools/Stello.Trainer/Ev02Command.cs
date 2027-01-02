using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Stello.BookTool;
using Stello.Engine;
using Stello.Engine.Evaluation;

namespace Stello.Trainer;

/// <summary>
/// Offline EV-02 CLI tooling and strictly synthetic-only rehearsal suite (OS-PRE-2, O-S-2027-01-01-25):
/// <list type="bullet">
/// <item><c>ev02-rehearse --mode synthetic [--json-out &lt;file&gt;]</c>: executes all positive and fail-closed
/// negative rehearsals covering restricted stream loading, pre-shuffle &amp; per-update consumption hashing,
/// tiny deterministic optimizer &amp; interrupted-restart equivalence, frozen <c>L0_raw</c> export,
/// budget-matched <c>L+</c> additive controls, and independent reloaded integer anchor scoring — ZERO <c>Training data/</c> access.</item>
/// <item><c>ev02-train</c>: fail-closed offline CLI shell for EV-02 additive fitting (explicit attested paths,
/// active exclusions mandatory, <c>--max-per-discs 10000000</c>, <c>--smooth 0</c>, <c>--dedup best</c>,
/// <c>VAL_EARLY_STOP</c>-only stopping, <c>--pair-focus-norm parent</c>).</item>
/// <item><c>ev02-eval</c>: fail-closed independent reloaded integer scorer CLI for certified <c>DEV_FIXED</c>/<c>DEV_ROT_0</c> anchors.</item>
/// </list>
/// </summary>
internal static class Ev02Command
{
    internal sealed record RehearsalCaseRecord(
        string Id,
        string Category,
        string Kind,
        string ExpectedOutcome,
        string ActualOutcome,
        bool Passed,
        string Detail);

    internal sealed record Ev02SyntheticSuiteReport(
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
        Ev02TinyReferenceHarness.HarnessReport? OptimizerHarness,
        IReadOnlyList<RehearsalCaseRecord> Cases);

    public static int RunRehearse(Options options)
    {
        options.Allow("mode", "json-out", "emit-synthetic-host-t");
        string mode = (options.Text("mode") ?? "").Trim().ToLowerInvariant();
        if (mode != "synthetic")
        {
            throw new ArgumentException("ev02-rehearse requires --mode synthetic (ZERO Training data/ access permitted in OS-PRE-2/2B).");
        }

        if (options.Text("emit-synthetic-host-t") is { } emitDir)
        {
            Ev02SyntheticHostTLayoutPaths layout = Ev02SyntheticHostTFixture.Build(emitDir);
            var emitInfo = new
            {
                schema_version = "ev02-synthetic-host-t-layout-v1",
                generated_utc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                synthetic_inputs_only = true,
                discs = new[] { 14, 15, 59 },
                has_manifests = Directory.Exists(layout.ManifestsDir),
                has_bg = Directory.Exists(layout.BgDir),
                has_deep_tier1 = Directory.Exists(layout.DeepTier1Dir),
                has_deep_s2 = Directory.Exists(layout.DeepS2Dir),
                has_anchors = File.Exists(layout.AnchorCertJsonPath),
            };
            Console.WriteLine($"ev02-rehearse (synthetic): emitted synthetic HOST-T-layout fixture (discs=14,15,59, deep_dirs=2, anchors=4).");
            if (options.Text("json-out") is { } emitJsonOut)
            {
                string ej = JsonSerializer.Serialize(emitInfo, new JsonSerializerOptions { WriteIndented = true });
                Ctl05BlindSafety.AssertBlindSafeReport(ej);
                string fullEmitOut = Path.GetFullPath(emitJsonOut);
                Directory.CreateDirectory(Path.GetDirectoryName(fullEmitOut)!);
                File.WriteAllText(fullEmitOut, ej);
            }

            return 0;
        }

        string? jsonOut = options.Text("json-out");
        Ev02SyntheticSuiteReport report = ExecuteSyntheticSuite();

        Console.WriteLine(
            $"ev02-rehearse (synthetic): {report.PassedCases}/{report.TotalCases} passed " +
            $"(positive={report.PositiveCases}, negative={report.NegativeCases}, failed={report.FailedCases}, missedDefects={report.MissedDefects}) " +
            $"in {report.ElapsedSeconds:0.00}s [synthetic_only={report.SyntheticInputsOnly}].");

        foreach (RehearsalCaseRecord c in report.Cases.Where(x => !x.Passed))
        {
            Console.Error.WriteLine($"  FAIL {c.Id} ({c.Category}): expected={c.ExpectedOutcome} actual={c.ActualOutcome} detail={c.Detail}");
        }

        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        Ctl05BlindSafety.AssertBlindSafeReport(json);

        if (jsonOut is not null)
        {
            string fullOut = Path.GetFullPath(jsonOut);
            Directory.CreateDirectory(Path.GetDirectoryName(fullOut)!);
            File.WriteAllText(fullOut, json);
            Console.WriteLine($"ev02-rehearse (synthetic): wrote blind-safe report ({new FileInfo(fullOut).Length:N0} B).");
        }

        return report.FailedCases == 0 && report.MissedDefects == 0 ? 0 : 2;
    }

    public static int RunTrain(Options options)
    {
        Ev02HostTTrainOptions opts = Ev02HostTTrainOptions.ParseFromCli(options);
        Ev02HostTRunReport report = Ev02HostTRunner.Execute(opts);

        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        Ctl05BlindSafety.AssertBlindSafeReport(json);

        Console.WriteLine(
            $"ev02-train ({report.Mode}): status={report.Status} stages={report.CompletedStagesCount}/{report.ActiveDiscs.Length} " +
            $"updates={report.TotalUpdatesExecuted} resumes={report.ResumeCount} " +
            $"preSha={report.AggregatePreShuffleConsumptionSha256[..16]}... " +
            $"updSha={report.AggregatePerUpdateConsumptionSha256[..16]}... " +
            $"oracleDiffs={report.IndependentOracleDiffs} " +
            $"wall={report.TotalWallSeconds:0.00}s cpu={report.TotalCpuCoreSeconds:0.00}s.");

        if (opts.JsonOutPath is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(opts.JsonOutPath)!);
            File.WriteAllText(opts.JsonOutPath, json);
            Console.WriteLine($"ev02-train ({report.Mode}): wrote blind-safe report ({new FileInfo(opts.JsonOutPath).Length:N0} B).");
        }

        return 0;
    }

    public static int RunEval(Options options)
    {
        options.Allow(
            "model-a", "residual-a", "model-a-id",
            "model-b", "residual-b", "model-b-id",
            "anchor-sib", "anchor-families", "anchor-cert", "allowed-role",
            "bootstrap-draws", "multiplicity-m", "paired-se-ceiling", "json-out");

        string modelAPath = RequireText(options, "model-a", StreamFaultCode.MixedOrImplicitReaderRejected);
        string sibPath = RequireText(options, "anchor-sib", StreamFaultCode.MixedOrImplicitReaderRejected);
        string famPath = RequireText(options, "anchor-families", StreamFaultCode.MixedOrImplicitReaderRejected);
        string certPath = RequireText(options, "anchor-cert", StreamFaultCode.AttestationInvalid);
        string roleText = RequireText(options, "allowed-role", StreamFaultCode.WrongRole);

        if (sibPath.Contains("test-regret", StringComparison.OrdinalIgnoreCase))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ProtectedRoleRequested,
                "ev02-eval refuses Test-derived regret panels.");
        }

        FamilyRole allowedRole;
        try
        {
            allowedRole = FamilyPartitionManifest.ParseRole(roleText);
        }
        catch (ArgumentException ex)
        {
            throw new StreamContractViolationException(StreamFaultCode.WrongRole, ex.Message);
        }

        if (RestrictedReaderPolicy.IsProtectedRole(allowedRole))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ProtectedRoleRequested,
                $"Protected role {roleText} is forbidden in ev02-eval.");
        }

        if (!File.Exists(modelAPath) || !File.Exists(sibPath) || !File.Exists(famPath) || !File.Exists(certPath))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.MissingShard,
                "One or more required ev02-eval input files do not exist.");
        }

        EvalWeights baseA = EvalWeights.Load(modelAPath);
        string shaA = Provenance.FileSha256(modelAPath).ToUpperInvariant();
        Ev02F16AdditiveResidual? resA = options.Text("residual-a") is { } rAPath
            ? Ev02F16AdditiveResidual.Load(rAPath, shaA)
            : null;
        var modelA = new Ev02ReloadedIntegerModel(baseA, shaA, resA);

        Ev02ReloadedIntegerModel? modelB = null;
        string? modelBId = options.Text("model-b-id");
        if (options.Text("model-b") is { } modelBPath)
        {
            EvalWeights baseB = EvalWeights.Load(modelBPath);
            string shaB = Provenance.FileSha256(modelBPath).ToUpperInvariant();
            Ev02F16AdditiveResidual? resB = options.Text("residual-b") is { } rBPath
                ? Ev02F16AdditiveResidual.Load(rBPath, shaB)
                : null;
            modelB = new Ev02ReloadedIntegerModel(baseB, shaB, resB);
            modelBId ??= Path.GetFileNameWithoutExtension(modelBPath);
        }

        string modelAId = options.Text("model-a-id") ?? Path.GetFileNameWithoutExtension(modelAPath);
        int draws = options.Number("bootstrap-draws", Pcg64.DefaultR06StatDraws, 100, 1_000_000);
        int multM = options.Number("multiplicity-m", 6, 1, 64);
        double seCeil = ParsePosDouble(options.Text("paired-se-ceiling"), 0.06, "paired-se-ceiling");

        Ev02AnchorScoreReport report = Ev02IntegerScorer.EvaluateCertifiedAnchor(
            sibPath, famPath, certPath, allowedRole, modelAId, modelA, modelBId, modelB, draws, multM, seCeil);

        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        Ctl05BlindSafety.AssertBlindSafeReport(json);

        Console.WriteLine(
            $"ev02-eval: block={report.BlockId} roots={report.RootCount} families={report.DistinctFamilies} " +
            $"h1={report.MeanH1RegretA:0.0000} h2={report.MeanH2RegretA:0.0000} h3={report.MeanH3RegretA:0.0000} " +
            $"oracleDiffs={report.LeafOracleDiffs} precision={report.PrecisionStatus}.");

        if (options.Text("json-out") is { } jsonOut)
        {
            string fullOut = Path.GetFullPath(jsonOut);
            Directory.CreateDirectory(Path.GetDirectoryName(fullOut)!);
            File.WriteAllText(fullOut, json);
        }

        return 0;
    }

    // =========================================================================
    // STRICTLY SYNTHETIC OS-PRE-2 REHEARSAL SUITE (ZERO Training data/ ACCESS)
    // =========================================================================

    internal static Ev02SyntheticSuiteReport ExecuteSyntheticSuite()
    {
        var sw = Stopwatch.StartNew();
        var cases = new List<RehearsalCaseRecord>();
        string root = Path.Combine(Path.GetTempPath(), "stello-ev02-ospre2-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        Ev02TinyReferenceHarness.HarnessReport? optReport = null;

        try
        {
            void RecordPos(string id, string category, Func<string> action)
            {
                try
                {
                    string detail = action();
                    cases.Add(new RehearsalCaseRecord(id, category, "positive", "ACCEPT", "ACCEPT", true, detail));
                }
                catch (Exception ex)
                {
                    cases.Add(new RehearsalCaseRecord(id, category, "positive", "ACCEPT", $"EXCEPTION:{ex.GetType().Name}", false, SanitizeDetail(ex.Message)));
                }
            }

            void RecordNeg(string id, string category, StreamFaultCode expected, Action action)
            {
                try
                {
                    action();
                    cases.Add(new RehearsalCaseRecord(id, category, "negative", expected.ToString(), "MISSED_GAP_ACCEPTED", false, "Planted defect was silently accepted."));
                }
                catch (StreamContractViolationException ex)
                {
                    bool ok = ex.FaultCode == expected;
                    cases.Add(new RehearsalCaseRecord(id, category, "negative", expected.ToString(), ex.FaultCode.ToString(), ok, SanitizeDetail(ex.Message)));
                }
                catch (Exception ex)
                {
                    cases.Add(new RehearsalCaseRecord(id, category, "negative", expected.ToString(), $"WRONG_EX:{ex.GetType().Name}", false, SanitizeDetail(ex.Message)));
                }
            }

            // Build isolated synthetic restricted train + VAL_EARLY_STOP views.
            (var u, string valDir, RestrictedStreamAttestation valAtt, AttestedBlindExclusionService valExcl,
                string trainRichDir, RestrictedStreamAttestation trainRichAtt, AttestedBlindExclusionService trainRichExcl) =
                BuildSyntheticTrainAndValStreams(root);

            var smallCfg = new Ev02StreamConfig(
                MaxPerDiscs: StreamConsumptionReplay.UncappedBgMaxPerDiscs,
                Smooth: 0,
                DedupBest: true,
                WholeGroupUniqueParents: true,
                SibAsScalar: true,
                PreserveRefMass: false,
                Stages: 60,
                UnitsPerDisc: 16,
                PatternSetName: "stello16",
                Mobility: true,
                Mobility2D: true,
                BgWeight: 1.0,
                DefaultLabWeight: 4.0,
                ExactWeight: 8.0,
                CloseWeight: 0.5,
                PairWeight: 1.0,
                PairMinGap: 1.0,
                PairFocus: 2.0,
                PairFocusNorm: "parent",
                ClipPred: 64.0,
                MinTrainStagePositions: 1,
                MinValStagePositions: 1);

            Ev02StageStream? loadedStream = null;

            // -----------------------------------------------------------------
            // A. RESTRICTED STREAM & PRE-SHUFFLE / PER-UPDATE CONSUMPTION REPLAY
            // -----------------------------------------------------------------
            RecordPos("EV02-S01-RESTRICTED-STREAM-LOAD-AND-DEFAULTS", "stream_replay", () =>
            {
                Ev02StreamConfig defaults = new();
                if (defaults.MaxPerDiscs != 10_000_000 || defaults.Smooth != 0 || !defaults.DedupBest || !defaults.WholeGroupUniqueParents || defaults.PairFocusNorm != "parent")
                    throw new InvalidOperationException("EV-02 default stream flags violate specification.");

                loadedStream = Ev02StreamLoader.LoadStageRestricted(
                    trainRichDir, trainRichAtt, trainRichExcl,
                    valDir, valAtt, valExcl,
                    u.Manifest, smallCfg);
                Ev02StageStream pass2 = Ev02StreamLoader.LoadStageRestricted(
                    trainRichDir, trainRichAtt, trainRichExcl,
                    valDir, valAtt, valExcl,
                    u.Manifest, smallCfg);

                if (loadedStream.PreShuffleConsumptionSha256 != pass2.PreShuffleConsumptionSha256)
                    throw new InvalidOperationException("Two-pass pre-shuffle consumption SHA-256 diverged.");
                if (loadedStream.TotalReliablePairs <= 0 || loadedStream.ActiveUniqueParentsWithPairs <= 0)
                    throw new InvalidOperationException("Expected non-zero reliable sibling pairs.");
                if (loadedStream.DuplicateParentOccurrences < 1 || loadedStream.WholeGroupStrictUpgrades < 1)
                    throw new InvalidOperationException("Expected whole-group duplicate parent upgrade reconciliation.");
                if (loadedStream.SibAsScalarOverlapsWithBgOrLab < 1)
                    throw new InvalidOperationException("Expected sib-as-scalar overlap accounting.");

                return $"preShuffleSha={loadedStream.PreShuffleConsumptionSha256[..16]}..., scalars={loadedStream.Scalars.Count}, dupParents={loadedStream.DuplicateParentOccurrences}, wgUpgrades={loadedStream.WholeGroupStrictUpgrades}, activeParents={loadedStream.ActiveUniqueParentsTotal}, zeroPairGroups={loadedStream.ActiveUniqueZeroPairGroups}, reliablePairs={loadedStream.TotalReliablePairs}, pairMass={loadedStream.TotalPairMass:0.0000}, pairOnlySkippedW={loadedStream.PairOnlySkippedWeights}";
            });

            RecordPos("EV02-S02-STRICT-GAP-AND-PARENT-MODE-MASS-EXACT", "stream_replay", () =>
            {
                var rng = new Random(20270202);
                var b = Ctl04StreamCommand.GenerateDistinctBoards(rng, discs: 20, count: 4);
                // Pair (0,1): gap = |(-10.0) - (-9.0)| = 1.0 == pairMinGap (1.0) -> MUST BE SKIPPED (strict >)!
                // Pair (2,3): gap = |(-4.0) - (0.0)| = 4.0 > max(1.0, (120+120)/100=2.4) -> RETAINED!
                // Pair (1,2): gap = 5.0 > max(1.0, (0+120)/100=1.2) -> RETAINED!
                var ch = new LabeledSample[]
                {
                    new(b[0].Own, b[0].Opp, -1000, LabeledKind.DeepHeuristic, 14, LabeledSource.SelfPlaySibling, 0, 0),
                    new(b[1].Own, b[1].Opp, -900, LabeledKind.DeepHeuristic, 14, LabeledSource.SelfPlaySibling, 0, 0),
                    new(b[2].Own, b[2].Opp, -400, LabeledKind.DeepHeuristic, 14, LabeledSource.SelfPlaySibling, 0, 120),
                    new(b[3].Own, b[3].Opp, 0, LabeledKind.DeepHeuristic, 14, LabeledSource.SelfPlaySibling, 0, 120),
                };
                double pairWeight = 1.5, dirScale = 2.0;
                var pairs = StreamConsumptionReplay.ComputeReliablePairsIndependent(
                    ch, 0, pairWeight, dirScale, pairMinGap: 1.0, pairFocus: 3.0, pairFocusNorm: "parent",
                    out int skipped, out int focused, out double baseLam, out double totalMass);

                double expectedBase = pairWeight * dirScale / 3.0; // n-1 = 3 -> 1.0
                if (Math.Abs(baseLam - expectedBase) > 1e-12) throw new InvalidOperationException("baseLambda mismatch.");
                // (0,1) skipped (gap == 1.0 strictly excluded!), remaining 5 pairs kept!
                if (skipped != 1 || pairs.Length != 5) throw new InvalidOperationException($"Expected skipped=1 kept=5, got skipped={skipped} kept={pairs.Length}.");
                // Parent-mode restores retainedCount * baseLambda = 5 * 1.0 = 5.0 (NOT equal mass across parents!)
                if (Math.Abs(totalMass - 5.0 * expectedBase) > 1e-5) throw new InvalidOperationException($"Expected mass={5.0 * expectedBase}, got {totalMass}.");
                // Child targets must be y_a - y_b!
                if (Math.Abs(pairs[0].DiffTarget - (ch[0].ScoreDiscs - ch[2].ScoreDiscs)) > 1e-5) throw new InvalidOperationException("DiffTarget != y_a - y_b.");
                return $"baseLam={baseLam:0.000}, skippedEqualityGap={skipped}, retained={pairs.Length}, focused={focused}, mass={totalMass:0.0000}==retained*baseLam";
            });

            RecordNeg("EV02-SN01-REJECT-DISABLED-EXCLUSIONS", "stream_fail_closed", StreamFaultCode.ExclusionsDisabledOrMissing, () =>
            {
                var badAtt = trainRichAtt with { DisableExclusionsRequested = true };
                Ev02StreamLoader.LoadStageRestricted(trainRichDir, badAtt, trainRichExcl, valDir, valAtt, valExcl, u.Manifest, smallCfg);
            });

            RecordNeg("EV02-SN02-REJECT-VAL-DEV-EXACT-AS-EARLY-STOP", "stream_fail_closed", StreamFaultCode.WrongRole, () =>
            {
                var badValAtt = valAtt with { Purpose = RestrictedStreamPurpose.ExposedDevExactDecision };
                Ev02StreamLoader.LoadStageRestricted(trainRichDir, trainRichAtt, trainRichExcl, valDir, badValAtt, valExcl, u.Manifest, smallCfg);
            });

            RecordNeg("EV02-SN03-REJECT-NONPOSITIVE-MAX-PER-DISCS", "stream_fail_closed", StreamFaultCode.AttestationInvalid, () =>
            {
                var badCfg = smallCfg with { MaxPerDiscs = 0 };
                Ev02StreamLoader.LoadStageRestricted(trainRichDir, trainRichAtt, trainRichExcl, valDir, valAtt, valExcl, u.Manifest, badCfg);
            });

            RecordNeg("EV02-SN04-REJECT-SMOOTH-NONZERO", "stream_fail_closed", StreamFaultCode.AttestationInvalid, () =>
            {
                var badCfg = smallCfg with { Smooth = 2 };
                Ev02StreamLoader.LoadStageRestricted(trainRichDir, trainRichAtt, trainRichExcl, valDir, valAtt, valExcl, u.Manifest, badCfg);
            });

            RecordNeg("EV02-SN05-REJECT-DEDUP-OFF", "stream_fail_closed", StreamFaultCode.AttestationInvalid, () =>
            {
                var badCfg = smallCfg with { DedupBest = false };
                Ev02StreamLoader.LoadStageRestricted(trainRichDir, trainRichAtt, trainRichExcl, valDir, valAtt, valExcl, u.Manifest, badCfg);
            });

            // -----------------------------------------------------------------
            // B. TINY DETERMINISTIC OPTIMIZER & INTERRUPTED-RESTART HARNESS
            // -----------------------------------------------------------------
            RecordPos("EV02-O01-TINY-REF-OPTIMIZER-AND-543-RESTART", "optimizer_restart", () =>
            {
                string optDir = Path.Combine(root, "opt_harness");
                optReport = Ev02TinyReferenceHarness.RunAllChecks(optDir);
                if (!optReport.DenseAdamWMatchesReferenceBitIdentical
                    || !optReport.TouchedOnlyAdamWMatchesReferenceBitIdentical
                    || !optReport.TouchedOnlyProvenDistinctFromDense
                    || !optReport.RestartSplit543BitIdenticalDense
                    || !optReport.RestartSplit543BitIdenticalTouchedOnly
                    || !optReport.NegativeCorruptChecksumCaught
                    || !optReport.NegativeWrongSeedCaught
                    || !optReport.NegativeWrongStreamDigestCaught
                    || !optReport.NegativeWrongModeCaught
                    || !optReport.NegativeSilentResetDetected)
                {
                    throw new InvalidOperationException("One or more optimizer harness checks returned false.");
                }

                return $"maxFdErr={optReport.MaxFiniteDiffGradError:E2}, denseUntouchedDeltaM={optReport.DenseUntouchedMomentumDelta:E3}, touchedUntouchedDeltaM={optReport.TouchedOnlyUntouchedMomentumDelta:E1}, 5+4+3==12 bit-identical, 5/5 negative resume checks caught";
            });

            // -----------------------------------------------------------------
            // C. FROZEN L0_RAW EXPORT & BUDGET-MATCHED L+ ADDITIVE CONTROLS
            // -----------------------------------------------------------------
            EvalWeights? frozenL0 = null;
            string? frozenL0Sha = null;
            Ev02F16AdditiveResidual? lplusRes = null;
            EvalWeights? lplusRefit = null;

            RecordPos("EV02-M01-FROZEN-L0-RAW-EXPORT-AND-F16-BRIDGE", "l0_lplus", () =>
            {
                var stream = loadedStream ?? throw new InvalidOperationException("Stream not loaded.");
                string modelDir = Path.Combine(root, "models");
                Directory.CreateDirectory(modelDir);

                var s16 = PatternSet.Stello16;
                var folded = new FoldedIndex(s16);
                byte[] stageOf = EvalWeights.EvenStages(60);
                int targetStage = stageOf[14];
                int pCount = StreamConsumptionReplay.TotalWeightCount(folded, mobility: true, mobility2d: true);

                // Verify F16OrbitGeometry <-> PatternSet.Stello16 structural alignment!
                F16Stello16Bridge.Instance.VerifyBoardAlignment(stream.Scalars[0].Own, stream.Scalars[0].Opponent);

                var (scalars, groups, valRows) = Ev02LPlusDriver.EncodeForStello16(stream, folded, true, true);
                var optCfg = new Ev02OptimizerConfig(
                    Seed: 0x57E1102027000001UL,
                    UpdateMode: Ev02UpdateMode.TouchedOnlyRowStepAdamW,
                    BaseLr: 0.02,
                    ScheduleKind: Ev02ScheduleKind.Constant,
                    TotalSteps: 6,
                    L2Prior: 0.01,
                    ClipPred: 64.0);
                var sess = new Ev02OptimizerSession(optCfg, stream.PreShuffleConsumptionSha256, pCount, scalars, groups, valRows);
                sess.RunSteps(6);

                var stageFloats = new double[]?[60];
                stageFloats[targetStage] = sess.BestWeights;
                EvalWeights ew = Ev02FrozenBase.BuildEvalWeightsFromStageFloats(folded, stageOf, 16, stageFloats, true, true);

                var boards = stream.Scalars.Select(s => (s.Own, s.Opponent)).ToList();
                (Ev02FrozenBaseRecord rec, EvalWeights reloaded, int[] rawTicks) = Ev02FrozenBase.ExportAndVerifyFrozenL0(
                    "l0_seedA", modelDir, optCfg.Seed, stream.PreShuffleConsumptionSha256, ew, stageFloats, boards);

                frozenL0 = reloaded;
                frozenL0Sha = rec.BinSha256;
                return $"binBytes={rec.BinBytes}, binSha={rec.BinSha256[..16]}..., rawCacheBoards={rawTicks.Length}, maxAbsTick={rec.MaxAbsRawTick}, d4={rec.D4InvarianceVerified}, oracleDiffs={rec.IndependentOracleDiffs}";
            });

            RecordPos("EV02-M02-LPLUS-REFIT-AND-F16-RESIDUAL-PARITY", "l0_lplus", () =>
            {
                var stream = loadedStream ?? throw new InvalidOperationException("Stream not loaded.");
                var l0 = frozenL0 ?? throw new InvalidOperationException("L0 not frozen.");
                string l0Sha = frozenL0Sha!;
                string modelDir = Path.Combine(root, "models");
                int targetStage = l0.StageOf(14);

                var matchedCfg = new Ev02OptimizerConfig(
                    Seed: 0x57E1102027000001UL,
                    UpdateMode: Ev02UpdateMode.TouchedOnlyRowStepAdamW,
                    BaseLr: 0.015,
                    ScheduleKind: Ev02ScheduleKind.CosineWithWarmup,
                    WarmupSteps: 1,
                    TotalSteps: 4,
                    MinLr: 0.002,
                    L2Prior: 0.01,
                    ClipPred: 64.0);

                // Control 1: additive-only refit of full stello16 + 2D mob from frozen L0.
                (Ev02LPlusControlResult refitRes, EvalWeights refitReloaded) = Ev02LPlusDriver.FitLPlusAdditiveRefit(
                    modelDir, "lplus_refit_seedA", l0, l0Sha, targetStage, stream, matchedCfg, extraUpdateBudget: 4);
                lplusRefit = refitReloaded;

                // Control 2: same-16-occurrence F16 residual (Q = u = 16 -> exact fold parity!).
                (Ev02LPlusControlResult f16Res, Ev02F16AdditiveResidual f16Reloaded, _) = Ev02LPlusDriver.FitLPlusSame16OccurrenceResidual(
                    modelDir, "lplus_f16_seedA", l0, l0Sha, stream, matchedCfg, extraUpdateBudget: 4, quantScaleQ: 16);
                lplusRes = f16Reloaded;

                // Verify matched consumption SHA-256 & update counts between L+_refit and L+_f16_residual!
                if (refitRes.UpdatesExecuted != 4 || f16Res.UpdatesExecuted != 4)
                    throw new InvalidOperationException("Update budgets were not matched.");
                if (refitRes.PerUpdateConsumptionSha256 != f16Res.PerUpdateConsumptionSha256)
                    throw new InvalidOperationException("Per-update consumption SHA-256 diverged between L+_refit and L+_f16_residual.");
                if (!f16Res.ZeroTickFoldParityVerified)
                    throw new InvalidOperationException("Folded STELLOEV v4 vs standalone EV02LPR1 parity failed.");

                // Zero-residual identity check against frozen L0!
                var zeroArr = new short[F16OrbitGeometry.ExpectedTotalFoldedRows];
                string zeroPath = Path.Combine(modelDir, "zero.res");
                Ev02F16AdditiveResidual.Save(zeroPath, l0Sha, matchedCfg.Seed, l0.UnitsPerDisc, 16, zeroArr);
                var zeroReloaded = Ev02F16AdditiveResidual.Load(zeroPath, l0Sha);
                var zeroScorer = new Ev02ReloadedIntegerModel(l0, l0Sha, zeroReloaded);
                foreach (var s in stream.Scalars)
                {
                    if (zeroScorer.EvaluateRawTicks64(s.Own, s.Opponent) != l0.Evaluate(s.Own, s.Opponent))
                        throw new InvalidOperationException("Zero residual did not reproduce frozen L0 exactly.");
                }

                // Higher-Q (Q=128) rounding check!
                (Ev02LPlusControlResult q128Res, _, _) = Ev02LPlusDriver.FitLPlusSame16OccurrenceResidual(
                    modelDir, "lplus_f16_q128_seedA", l0, l0Sha, stream, matchedCfg, extraUpdateBudget: 4, quantScaleQ: 128);
                if (q128Res.QuantScaleQ != 128 || q128Res.PerUpdateConsumptionSha256 != f16Res.PerUpdateConsumptionSha256)
                    throw new InvalidOperationException("Q=128 residual check failed.");

                return $"matchedUpdates=4/4, identicalConsumptionSha={refitRes.PerUpdateConsumptionSha256[..16]}..., refitValMse={refitRes.BestValMse:0.0000}, f16ValMse={f16Res.BestValMse:0.0000}, foldParity=0_diffs, zeroIdentity=PASS, q128=PASS";
            });

            // -----------------------------------------------------------------
            // D. INDEPENDENT RELOADED INTEGER SCORER ON SYNTHETIC CERTIFIED ANCHORS
            // -----------------------------------------------------------------
            string ancDir = Path.Combine(root, "anchors");
            Directory.CreateDirectory(ancDir);
            string ancSib = Path.Combine(ancDir, "dev_fixed_syn.sib");
            string ancTsv = Path.Combine(ancDir, "dev_fixed_syn_families.tsv");
            string ancCert = Path.Combine(ancDir, "dev_fixed_syn_cert.json");
            Ctl05AnchorCertManifest? validCert = null;

            RecordPos("EV02-A01-INDEPENDENT-INTEGER-SCORER-DEV-CONTRACT", "integer_scorer", () =>
            {
                var l0 = frozenL0 ?? throw new InvalidOperationException("L0 missing.");
                var res = lplusRes ?? throw new InvalidOperationException("L+ residual missing.");
                var refit = lplusRefit ?? throw new InvalidOperationException("L+ refit missing.");

                // Create 4 synthetic exact-certified roots across 4 distinct families.
                var anchorLines = new (Board Parent, Player Side, BoardKey Fam)[]
                {
                    (u.TrainParent14, u.TrainParent14Side, u.ValDevExactFam),
                    (u.TrainParent14Alt, u.TrainParent14AltSide, u.ValDevPlayFam),
                    (Board.Initial, Player.Black, u.TrainFam1),
                    (Board.Initial.Play(Player.Black, Square.Parse("d3")), Player.White, u.TrainFam2),
                };
                var groups = new List<SiblingGroup>(anchorLines.Length);
                var famKeys = new List<BoardKey>(anchorLines.Length);
                int totalCh = 0;
                for (int i = 0; i < anchorLines.Length; i++)
                {
                    var (g, _, _, _) = Ctl04StreamCommand.MakeValidSibWithDistinctScores(
                        anchorLines[i].Parent, anchorLines[i].Side, anchorLines[i].Fam, exact: true, baseDepth: 50, gameId: 700 + (ulong)i);
                    groups.Add(g);
                    famKeys.Add(anchorLines[i].Fam);
                    totalCh += g.Children.Length;
                }

                SiblingGroup.WriteAll(ancSib, groups);
                Ctl05AnchorsEngine.WriteRootFamiliesTsv(ancTsv, famKeys);

                validCert = new Ctl05AnchorCertManifest(
                    SchemaVersion: Ctl05AnchorsEngine.CertSchemaVersion,
                    BlockId: "DEV_FIXED_SYN",
                    AllowedRole: "VAL_DEV_EXACT",
                    GeneratedUtc: DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                    SibFileName: Path.GetFileName(ancSib),
                    SibBytes: new FileInfo(ancSib).Length,
                    SibSha256: Provenance.FileSha256(ancSib).ToUpperInvariant(),
                    FamiliesTsvFileName: Path.GetFileName(ancTsv),
                    FamiliesTsvSha256: Provenance.FileSha256(ancTsv).ToUpperInvariant(),
                    RootCount: groups.Count,
                    ChildCount: totalCh,
                    DistinctFamilies: famKeys.Distinct().Count(),
                    UncertifiedRoots: 0,
                    OracleConflicts: 0,
                    IncompleteLegalRoots: 0,
                    RoleViolations: 0,
                    DualOracleCertified: true,
                    OracleAIdentity: "SYNTHETIC_ORACLE_A",
                    OracleBIdentity: "SYNTHETIC_ORACLE_B",
                    OracleAttemptsUsed: 0,
                    PerRootDiscCounts: groups.GroupBy(g => (g.ChildDiscs - 1).ToString(CultureInfo.InvariantCulture)).ToDictionary(x => x.Key, x => x.Count()),
                    CertContentSha256: "SYNTHETIC_CONTENT_SHA_EV02");
                File.WriteAllText(ancCert, JsonSerializer.Serialize(validCert, new JsonSerializerOptions { WriteIndented = true }));

                var mL0 = new Ev02ReloadedIntegerModel(l0, frozenL0Sha!);
                var mRefit = new Ev02ReloadedIntegerModel(refit, "0000");
                var mF16 = new Ev02ReloadedIntegerModel(l0, frozenL0Sha!, res);

                // Paired contrast: L+_f16_residual vs frozen L0 (fast 2,000 draws for synthetic rehearsal; default CLI is 100,000).
                Ev02AnchorScoreReport repF16 = Ev02IntegerScorer.EvaluateCertifiedAnchor(
                    ancSib, ancTsv, ancCert, FamilyRole.ValDevExact, "L+_f16", mF16, "L0", mL0, bootstrapDraws: 2000, multiplicityM: 6);
                Ev02AnchorScoreReport repRefit = Ev02IntegerScorer.EvaluateCertifiedAnchor(
                    ancSib, ancTsv, ancCert, FamilyRole.ValDevExact, "L+_refit", mRefit, "L0", mL0, bootstrapDraws: 2000, multiplicityM: 6);

                if (repF16.LeafOracleDiffs != 0 || repRefit.LeafOracleDiffs != 0)
                    throw new InvalidOperationException("Independent integer scorer leaf parity mismatch.");

                // Verify child-order invariance on tie-neutral ScoreRoot!
                int[] pred = [100, 200, 200, 50];
                int[] truth = [0, -300, -100, -500];
                var sA = RegretMetrics.ScoreRoot(pred, truth);
                var sB = RegretMetrics.ScoreRoot([50, 200, 100, 200], [-500, -100, 0, -300]);
                if (sA != sB) throw new InvalidOperationException("Tie-neutral ScoreRoot violated child-order invariance.");

                return $"roots={repF16.RootCount}, h2_f16={repF16.MeanH2RegretA:0.0000}, h2_refit={repRefit.MeanH2RegretA:0.0000}, leafOracleDiffs=0, tieOrderInvariant=PASS, bootDraws=2000";
            });

            RecordNeg("EV02-AN01-REJECT-CERT-DIGEST-MISMATCH", "scorer_fail_closed", StreamFaultCode.ShardDigestMismatch, () =>
            {
                string badCertPath = Path.Combine(ancDir, "bad_digest_cert.json");
                var badCert = validCert! with { SibSha256 = new string('F', 64) };
                File.WriteAllText(badCertPath, JsonSerializer.Serialize(badCert));
                var mL0 = new Ev02ReloadedIntegerModel(frozenL0!, frozenL0Sha!);
                Ev02IntegerScorer.EvaluateCertifiedAnchor(ancSib, ancTsv, badCertPath, FamilyRole.ValDevExact, "L0", mL0);
            });

            RecordNeg("EV02-AN02-REJECT-PROTECTED-ROLE-ANCHOR", "scorer_fail_closed", StreamFaultCode.ProtectedRoleRequested, () =>
            {
                var mL0 = new Ev02ReloadedIntegerModel(frozenL0!, frozenL0Sha!);
                Ev02IntegerScorer.EvaluateCertifiedAnchor(ancSib, ancTsv, ancCert, FamilyRole.TestSealed, "L0", mL0);
            });

            RecordNeg("EV02-AN03-REJECT-NON-EXACT-CHILD", "scorer_fail_closed", StreamFaultCode.InvalidLabel, () =>
            {
                string neSib = Path.Combine(ancDir, "non_exact.sib");
                string neCert = Path.Combine(ancDir, "non_exact_cert.json");
                var (heurG, _, _, _) = Ctl04StreamCommand.MakeValidSibWithDistinctScores(u.TrainParent14, u.TrainParent14Side, u.ValDevExactFam, exact: false, baseDepth: 14, gameId: 901);
                var grpList = Enumerable.Repeat(heurG, 4).ToList();
                SiblingGroup.WriteAll(neSib, grpList);
                var certObj = validCert! with
                {
                    SibFileName = Path.GetFileName(neSib),
                    SibBytes = new FileInfo(neSib).Length,
                    SibSha256 = Provenance.FileSha256(neSib).ToUpperInvariant(),
                    ChildCount = grpList.Sum(g => g.Children.Length),
                };
                File.WriteAllText(neCert, JsonSerializer.Serialize(certObj));
                var mL0 = new Ev02ReloadedIntegerModel(frozenL0!, frozenL0Sha!);
                Ev02IntegerScorer.EvaluateCertifiedAnchor(neSib, ancTsv, neCert, FamilyRole.ValDevExact, "L0", mL0);
            });
        }
        finally
        {
            if (Directory.Exists(root))
            {
                try { Directory.Delete(root, recursive: true); } catch { /* ignore temp cleanup */ }
            }
        }

        sw.Stop();
        int pos = cases.Count(c => c.Kind == "positive");
        int neg = cases.Count(c => c.Kind == "negative");
        int passed = cases.Count(c => c.Passed);
        int failed = cases.Count(c => !c.Passed);
        int missed = cases.Count(c => c.Kind == "negative" && c.ActualOutcome == "MISSED_GAP_ACCEPTED");

        return new Ev02SyntheticSuiteReport(
            SchemaVersion: "ev02-ospre2-synthetic-v1",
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
            OptimizerHarness: optReport,
            Cases: cases);
    }

    internal static (
        Ctl04FaultsCommand.SyntheticUniverse Universe,
        string ValDir, RestrictedStreamAttestation ValAtt, AttestedBlindExclusionService ValExcl,
        string TrainDir, RestrictedStreamAttestation TrainAtt, AttestedBlindExclusionService TrainExcl)
        BuildSyntheticTrainAndValStreams(string root)
    {
        var u = Ctl04FaultsCommand.SyntheticUniverse.Build(root);

        // Build clean VAL_EARLY_STOP directory (D14 .bin + .lab).
        string valDir = Path.Combine(root, "ev02_val_es");
        Directory.CreateDirectory(valDir);
        var valLine = u.ValEsLine;
        (Board vb, Player vs) = PlayTranscript(valLine);
        var valBin = new[] { new Sample(vb.Discs(vs), vb.Discs(vs.Opponent()), 1) };
        var valBinP = new[] { Ctl04FaultsCommand.SyntheticUniverse.MakeBinProv(500, u.ValEsFam, 0, vs, 14, FamilyRole.ValEarlyStop, Split.Validation) };
        Ctl04FaultsCommand.SyntheticUniverse.WriteBinPair(Path.Combine(valDir, "validation-d14.bin"), valBin, valBinP);

        var valExcl = new CustodianBlindExclusionBuilder(RestrictedStreamPurpose.EarlyStopping, u.Manifest)
            .AddProtectedPanelStartTranscript(FamilyRole.ResSp05Primary, u.ResPrimaryLine)
            .Seal("CUSTODIAN-SYN", "EXCL-EV02-VAL");
        var valAtt = Ctl04FaultsCommand.SyntheticUniverse.BuildAttestation(
            "ATT-EV02-VAL", "CUSTODIAN-SYN", RestrictedStreamPurpose.EarlyStopping,
            u.Manifest, valExcl, valDir,
            [("validation-d14.bin", ShardFormat.Bin, "validation", Split.Validation, 14, 1, 0)],
            [new RequiredCellSpec("validation", 14, FamilyRole.ValEarlyStop, ShardFormat.Bin, 1)]);

        // Build richer TRAIN_CORE directory with:
        //  - .bin background (D14)
        //  - .lab deep heuristic (D14, overlapping bg)
        //  - .sib with 3 groups: parent0 (depth 14), parent0 duplicate upgrade (depth 16 -> whole-group upgrade!), parent1 (depth 14)
        string trainDir = Path.Combine(root, "ev02_train_rich");
        Directory.CreateDirectory(trainDir);

        Board b0 = u.TrainParent14;
        Player s0 = u.TrainParent14Side;
        Board b1 = u.TrainParent14Alt;
        Player s1 = u.TrainParent14AltSide;

        var binS = new[]
        {
            new Sample(b0.Discs(s0), b0.Discs(s0.Opponent()), 2),
            new Sample(b1.Discs(s1), b1.Discs(s1.Opponent()), -3),
        };
        var binP = new[]
        {
            Ctl04FaultsCommand.SyntheticUniverse.MakeBinProv(1, u.TrainFam1, 0, s0, 14, FamilyRole.TrainCore, Split.Train),
            Ctl04FaultsCommand.SyntheticUniverse.MakeBinProv(2, u.TrainFam2, 1, s1, 14, FamilyRole.TrainCore, Split.Train),
        };
        Ctl04FaultsCommand.SyntheticUniverse.WriteBinPair(Path.Combine(trainDir, "train-d14.bin"), binS, binP);

        var labS = new[]
        {
            new LabeledSample(b0.Discs(s0), b0.Discs(s0.Opponent()), 260, LabeledKind.DeepHeuristic, 14, LabeledSource.RelabeledEgaroucid, 0, 50),
        };
        var labP = new[]
        {
            Ctl04FaultsCommand.SyntheticUniverse.MakeLabProv(10, u.TrainFam1, 0, s0, 14, FamilyRole.TrainCore, Split.Train, labS[0]),
        };
        Ctl04FaultsCommand.SyntheticUniverse.WriteLabPair(Path.Combine(trainDir, "new-train-d14.lab"), labS, labP);

        var (g0Low, p0Low, _, _) = Ctl04StreamCommand.MakeValidSibWithDistinctScores(b0, s0, u.TrainFam1, exact: false, baseDepth: 14, gameId: 100, teacherHash: 0x111);
        var (g0High, p0High, _, _) = Ctl04StreamCommand.MakeValidSibWithDistinctScores(b0, s0, u.TrainFam1, exact: false, baseDepth: 16, gameId: 101, teacherHash: 0x222);
        var (g1, p1, _, _) = Ctl04StreamCommand.MakeValidSibWithDistinctScores(b1, s1, u.TrainFam2, exact: false, baseDepth: 14, gameId: 102, teacherHash: 0x333);
        Ctl04FaultsCommand.SyntheticUniverse.WriteSibPair(
            Path.Combine(trainDir, "sib-train-d15.sib"),
            [g0Low, g0High, g1],
            [.. p0Low, .. p0High, .. p1]);

        // Add a D15 background row overlapping g0High.Children[0] so sib-as-scalar overlap & upgrade are actively exercised!
        var overlapChild = g0High.Children[0];
        var binD15 = new[] { new Sample(overlapChild.Own, overlapChild.Opponent, -1) };
        var binD15P = new[] { Ctl04FaultsCommand.SyntheticUniverse.MakeBinProv(3, u.TrainFam1, 0, s0.Opponent(), 15, FamilyRole.TrainCore, Split.Train) };
        Ctl04FaultsCommand.SyntheticUniverse.WriteBinPair(Path.Combine(trainDir, "train-d15.bin"), binD15, binD15P);

        var trainExcl = new CustodianBlindExclusionBuilder(RestrictedStreamPurpose.TrainFitOrAcquisition, u.Manifest)
            .AddProtectedPanelStartTranscript(FamilyRole.ResSp05Primary, u.ResPrimaryLine)
            .AddExcludedBoard(FamilyRole.ValEarlyStop, vb.Discs(vs), vb.Discs(vs.Opponent()))
            .Seal("CUSTODIAN-SYN", "EXCL-EV02-TRAIN");
        var trainAtt = Ctl04FaultsCommand.SyntheticUniverse.BuildAttestation(
            "ATT-EV02-TRAIN", "CUSTODIAN-SYN", RestrictedStreamPurpose.TrainFitOrAcquisition,
            u.Manifest, trainExcl, trainDir,
            [
                ("train-d14.bin", ShardFormat.Bin, "train", Split.Train, 14, 2, 0),
                ("train-d15.bin", ShardFormat.Bin, "train", Split.Train, 15, 1, 0),
                ("new-train-d14.lab", ShardFormat.Lab, "new", Split.Train, 14, 1, 0),
                ("sib-train-d15.sib", ShardFormat.Sib, "sib", Split.Train, 15, p0Low.Length + p0High.Length + p1.Length, 3),
            ],
            [
                new RequiredCellSpec("train", 14, FamilyRole.TrainCore, ShardFormat.Bin, 1),
                new RequiredCellSpec("train", 15, FamilyRole.TrainCore, ShardFormat.Bin, 1),
                new RequiredCellSpec("new", 14, FamilyRole.TrainCore, ShardFormat.Lab, 1),
                new RequiredCellSpec("sib", 15, FamilyRole.TrainCore, ShardFormat.Sib, 1),
            ]);

        return (u, valDir, valAtt, valExcl, trainDir, trainAtt, trainExcl);
    }

    private static (Board Board, Player Side) PlayTranscript(string transcript)
    {
        Board b = Board.Initial;
        Player p = Player.Black;
        for (int i = 0; i + 1 < transcript.Length; i += 2)
        {
            if (b.LegalMoves(p) == 0) p = p.Opponent();
            Square sq = Square.Parse(transcript.Substring(i, 2));
            b = b.Play(p, sq);
            p = p.Opponent();
        }

        return (b, p);
    }

    private static string RequireText(Options options, string name, StreamFaultCode fault)
    {
        string? val = options.Text(name);
        if (string.IsNullOrWhiteSpace(val))
        {
            throw new StreamContractViolationException(fault, $"Missing required explicit flag --{name}.");
        }

        return val;
    }

    private static double ParsePosDouble(string? text, double fallback, string name) =>
        text is null ? fallback
            : double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0.0 ? v
            : throw new StreamContractViolationException(StreamFaultCode.AttestationInvalid, $"--{name} must be positive.");

    private static string SanitizeDetail(string msg) =>
        msg.Replace("C:\\", "<root>/", StringComparison.OrdinalIgnoreCase)
           .Replace("c:/", "<root>/", StringComparison.OrdinalIgnoreCase)
           .Replace("Training data", "<corpus>", StringComparison.OrdinalIgnoreCase);
}
