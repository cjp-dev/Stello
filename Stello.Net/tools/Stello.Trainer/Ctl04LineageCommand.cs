using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Stello.BookTool;
using Stello.Engine;

namespace Stello.Trainer;

/// <summary>
/// Read-only, blind-safe CLI command for CTL-04 / lineage (<c>ctl04-lineage</c>).
/// Supports:
/// <list type="bullet">
/// <item><c>--synthetic</c>: strictly isolated synthetic positive + negative fail-closed lineage suite (ZERO <c>Training data/</c> access).</item>
/// <item><c>--host-t</c>: read-only custodian HOST-T lineage, EOF, placement-8 transcript, and multi-axis blind transposition audit.</item>
/// </list>
/// </summary>
internal static class Ctl04LineageCommand
{
    internal sealed record LineageCaseRecord(
        string Id,
        string Category,
        string Kind,
        string ExpectedOutcome,
        string ActualOutcome,
        bool Passed,
        string Detail);

    internal sealed record LineageSyntheticSuiteReport(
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
        IReadOnlyList<LineageCaseRecord> Cases);

    public static int Run(Options options)
    {
        options.Allow(
            "mode", "manifests", "bg", "deep", "raw-v0002",
            "v0002-train-per-disc", "v0002-other-per-disc", "v0002-fp-cap", "workers", "json-out");

        string mode = (options.Text("mode") ?? "").Trim().ToLowerInvariant();
        if (mode is not ("synthetic" or "host-t"))
        {
            throw new ArgumentException("ctl04-lineage requires --mode synthetic or --mode host-t.");
        }

        bool syntheticMode = mode == "synthetic";

        string? jsonOut = options.Text("json-out");

        if (syntheticMode)
        {
            LineageSyntheticSuiteReport report = ExecuteSyntheticSuite();
            string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
            LineageVerification.AssertBlindSafeSerializedReport(json);

            Console.WriteLine(
                $"ctl04-lineage (synthetic): {report.PassedCases}/{report.TotalCases} passed " +
                $"(positive={report.PositiveCases}, negative={report.NegativeCases}, failed={report.FailedCases}, missedDefects={report.MissedDefects}) " +
                $"in {report.ElapsedSeconds:0.00}s [synthetic_only={report.SyntheticInputsOnly}].");
            foreach (LineageCaseRecord c in report.Cases.Where(x => !x.Passed))
            {
                Console.Error.WriteLine($"  FAIL {c.Id} ({c.Category}): expected={c.ExpectedOutcome} actual={c.ActualOutcome} detail={c.Detail}");
            }

            if (jsonOut is not null)
            {
                string fullOut = Path.GetFullPath(jsonOut);
                Directory.CreateDirectory(Path.GetDirectoryName(fullOut)!);
                File.WriteAllText(fullOut, json);
                Console.WriteLine($"ctl04-lineage (synthetic): wrote blind-safe report ({new FileInfo(fullOut).Length:N0} B).");
            }

            return report.FailedCases == 0 && report.MissedDefects == 0 ? 0 : 2;
        }

        // HOST-T read-only custodian audit mode.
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
        string rawV0002Root = options.Text("raw-v0002") ?? trainingRoot;
        int v0002TrainPerDisc = options.Number("v0002-train-per-disc", 40, 0, 5000);
        int v0002OtherPerDisc = options.Number("v0002-other-per-disc", 10, 0, 1000);
        int v0002FpCap = options.Number("v0002-fp-cap", 1000, 0, 50_000);
        int workers = options.Number("workers", Math.Clamp(Environment.ProcessorCount / 2, 1, 8), 1, 32);

        Console.WriteLine(
            $"ctl04-lineage (host-t, read-only): workers={workers}, v0002Train/D={v0002TrainPerDisc}, v0002Other/D={v0002OtherPerDisc}, v0002FpCap={v0002FpCap}.");

        LineageVerification.FullLineageAuditReport hostReport = LineageVerification.RunFullLineageAudit(
            manifestsDir,
            bgDir,
            deepDirs,
            rawV0002Root,
            v0002TrainPerDisc,
            v0002OtherPerDisc,
            v0002FpCap,
            workers,
            requireCompleteManifest: true);

        string hostJson = JsonSerializer.Serialize(hostReport, new JsonSerializerOptions { WriteIndented = true });
        LineageVerification.AssertBlindSafeSerializedReport(hostJson);

        Console.WriteLine(
            $"ctl04-lineage (host-t): status={hostReport.Status} shards={hostReport.TotalShardsChecked}/{hostReport.TotalShardsFound}/{hostReport.TotalShardsExpected} " +
            $"rows={hostReport.TotalRowsChecked:N0} (bg={hostReport.TotalBgRowsChecked:N0}, lab={hostReport.TotalDeepLabRowsChecked:N0}, sibG={hostReport.TotalDeepSibGroupsChecked:N0}, sibC={hostReport.TotalDeepSibChildrenChecked:N0}) " +
            $"fieldErr={hostReport.TotalFieldErrors} roleErr={hostReport.TotalRoleManifestErrors} thErr={hostReport.TotalTeacherHashErrors} sideErr={hostReport.TotalSideErrors} shardGameRootErr={hostReport.TotalShardGameRootErrors} " +
            $"sibUniq={hostReport.TotalSibUniqueParents:N0} sibAmbig={hostReport.TotalSibAmbiguousParents} sibCorrupt={hostReport.TotalSibCorruptGroups} " +
            $"exactGenConf={hostReport.TotalGenuineExactDirectConflicts} exactPassSignConf={hostReport.TotalGenuineExactPassContSignConflicts} sentExact={hostReport.TotalMidgameSentinelExactRows:N0} " +
            $"v0002={hostReport.V0002TranscriptAudit.TotalVerified}/{hostReport.V0002TranscriptAudit.TotalRequested} (fp={hostReport.V0002TranscriptAudit.ForcedPassRowsVerified}, anyFpGame={hostReport.V0002TranscriptAudit.TranscriptsWithAnyForcedPassVerified}) " +
            $"asymOk={hostReport.AsymmetricExclusionVerified} in {hostReport.ElapsedSeconds:0.00}s.");

        if (jsonOut is not null)
        {
            string fullOut = Path.GetFullPath(jsonOut);
            Directory.CreateDirectory(Path.GetDirectoryName(fullOut)!);
            File.WriteAllText(fullOut, hostJson);
            Console.WriteLine($"ctl04-lineage (host-t): wrote blind-safe report ({new FileInfo(fullOut).Length:N0} B).");
        }

        return hostReport.Errors.Count == 0 ? 0 : 2;
    }

    // =========================================================================
    // STRICTLY SYNTHETIC LINEAGE REHEARSAL SUITE (ZERO Training data/ ACCESS)
    // =========================================================================

    internal static LineageSyntheticSuiteReport ExecuteSyntheticSuite()
    {
        var sw = Stopwatch.StartNew();
        var cases = new List<LineageCaseRecord>();
        string root = Path.Combine(Path.GetTempPath(), "stello-ctl04-lineage-synth-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            SyntheticLineageWorld w = SyntheticLineageWorld.Build(root);

            void RecordPos(string id, string category, Func<string> action)
            {
                try
                {
                    string detail = action();
                    cases.Add(new LineageCaseRecord(id, category, "positive", "ACCEPT", "ACCEPT", true, detail));
                }
                catch (Exception ex)
                {
                    cases.Add(new LineageCaseRecord(id, category, "positive", "ACCEPT", $"EXCEPTION:{ex.GetType().Name}", false, ex.Message));
                }
            }

            void RecordNeg(string id, string category, string expected, Func<(bool Caught, string Actual, string Detail)> action)
            {
                try
                {
                    (bool caught, string actual, string detail) = action();
                    cases.Add(new LineageCaseRecord(id, category, "negative", expected, caught ? actual : "MISSED_GAP_ACCEPTED", caught, detail));
                }
                catch (Exception ex)
                {
                    cases.Add(new LineageCaseRecord(id, category, "negative", expected, $"EXCEPTION:{ex.GetType().Name}", false, ex.Message));
                }
            }

            // -----------------------------------------------------------------
            // A. Placement-8 transcript recovery (pre-pass, pre-augmentation, short/pre-8 rejection)
            // -----------------------------------------------------------------
            RecordPos("LIN-P01-PLY8-EXACT-RECOVERY-AND-D4-AUGMENTATION", "placement8_recovery", () =>
            {
                Placement8RecoveryResult r0 = LineageVerification.RecoverPlacement8FamilyStrict(w.TrainGame1Transcript, requireGameOver: true);
                if (!r0.Success || r0.FamilyKey != w.TrainFam1)
                    throw new InvalidOperationException("Failed to recover placement-8 family.");
                foreach (int sym in LineageVerification.InitialBoardStabilizerSymmetries)
                {
                    string aug = LineageVerification.ApplyD4ToTranscript(w.TrainGame1Transcript, sym);
                    Placement8RecoveryResult ra = LineageVerification.RecoverPlacement8FamilyStrict(aug, requireGameOver: true);
                    if (!ra.Success || ra.FamilyKey != r0.FamilyKey)
                        throw new InvalidOperationException($"D4 transcript sym={sym} changed placement-8 family.");
                }

                for (int sym = 1; sym < 8; sym++)
                {
                    ulong o = RestrictedStreamReader.ApplyD4(r0.PrePassOwnAtPly8, sym);
                    ulong p = RestrictedStreamReader.ApplyD4(r0.PrePassOppAtPly8, sym);
                    if (BoardKey.Of(o, p) != r0.FamilyKey)
                        throw new InvalidOperationException($"D4 board sym={sym} changed placement-8 family.");
                }

                return $"4/4 transcript D4 syms + 8/8 board D4 syms identical; plies={r0.TotalPlies}.";
            });

            RecordPos("LIN-P02-PLY8-FORCED-PASS-PRE-PASS-CAPTURE", "placement8_forced_pass", () =>
            {
                // Construct a valid 12-disc Othello board where own (side to move immediately after placement 8) has 0 legal moves
                // while opp has >= 1 legal move (forced pass immediately after ply 8), and confirm pre-pass key != post-pass key!
                (ulong own12, ulong opp12) = SyntheticLineageWorld.Make12DiscForcedPassBoard();
                var (preKey, forcedPass, postKey) = LineageVerification.CapturePlacement8BeforePass(own12, opp12);
                if (!forcedPass) throw new InvalidOperationException("Expected immediate post-ply-8 forced pass.");
                if (preKey == postKey) throw new InvalidOperationException("Expected asymmetric pre-pass key != post-pass key.");

                // Also verify real full-game transcript containing mid/late forced passes recovers exact placement-8 pre-pass key!
                Placement8RecoveryResult fpGame = LineageVerification.RecoverPlacement8FamilyStrict(w.ForcedPassGameTranscript, requireGameOver: true);
                if (!fpGame.Success || fpGame.TotalForcedPassesInTranscript <= 0)
                    throw new InvalidOperationException("Expected real legal full game with >=1 forced pass.");
                return $"forcedPassAt12={forcedPass}, preKey!=postKey=true, realGameForcedPasses={fpGame.TotalForcedPassesInTranscript}.";
            });

            RecordPos("LIN-P03-V0002-SIDECAR-EXACT-RECONCILIATION", "v0002_reconcile", () =>
            {
                V0002RowReplayResult rr = LineageVerification.VerifyV0002TranscriptRowStrict(
                    w.ForcedPassGameTranscript, fileId: 1, lineNo: 2, randomMoves: 8, cap: 10_000_000,
                    expectedDiscs: w.ForcedPassRowDiscs, w.ForcedPassSample, w.ForcedPassProv,
                    w.Manifest, w.ExpectedConvertConfigHash, checkD4TranscriptSymmetries: true);
                if (!rr.Success || !rr.HadForcedPassAtRow || !rr.AllInitialD4TranscriptSymmetriesMatched)
                    throw new InvalidOperationException($"Forced-pass v0002 row verification failed: {rr.Error}");
                return $"D{w.ForcedPassRowDiscs:00} forced-pass row exact match (GameId/RootId/SamplingProb/PassFlags/Side/Score/Family/TeacherHash).";
            });

            RecordNeg("LIN-N01-REJECT-SHORT-6PLY-TRANSCRIPT", "placement8_rejection", "PrePly8Rejected", () =>
            {
                Placement8RecoveryResult r = LineageVerification.RecoverPlacement8FamilyStrict(w.TrainGame1Transcript[..12]);
                bool ok = !r.Success && r.FaultCode == StreamFaultCode.PrePly8Rejected;
                return (ok, r.FaultCode?.ToString() ?? "ACCEPTED", r.Error ?? "Short 6-ply accepted");
            });

            RecordNeg("LIN-N02-REJECT-SHORT-7PLY-TRANSCRIPT", "placement8_rejection", "PrePly8Rejected", () =>
            {
                Placement8RecoveryResult r = LineageVerification.RecoverPlacement8FamilyStrict(w.TrainGame1Transcript[..14]);
                bool ok = !r.Success && r.FaultCode == StreamFaultCode.PrePly8Rejected;
                return (ok, r.FaultCode?.ToString() ?? "ACCEPTED", r.Error ?? "Short 7-ply accepted");
            });

            RecordNeg("LIN-N03-REJECT-PRE8-BOARD-CAPTURE", "placement8_rejection", "PrePly8Rejected", () =>
            {
                try
                {
                    _ = LineageVerification.CapturePlacement8BeforePass(Board.Initial.Discs(Player.Black), Board.Initial.Discs(Player.White));
                    return (false, "ACCEPTED", "4-disc board accepted as ply-8");
                }
                catch (StreamContractViolationException ex)
                {
                    return (ex.FaultCode == StreamFaultCode.PrePly8Rejected, ex.FaultCode.ToString(), ex.Message);
                }
            });

            RecordNeg("LIN-N04-REJECT-POST-PASS-FAMILY-SUBSTITUTE", "placement8_forced_pass", "InvalidProvenance", () =>
            {
                // Tamper stored provenance to substitute the later post-pass board key instead of true pre-pass placement-8 key!
                BoardKey laterPostPassKey = BoardKey.Of(w.ForcedPassSample.Own, w.ForcedPassSample.Opponent);
                ProvenanceRecord badProv = w.ForcedPassProv with { FamMinOwn = laterPostPassKey.MinOwn, FamMinOpp = laterPostPassKey.MinOpp };
                V0002RowReplayResult rr = LineageVerification.VerifyV0002TranscriptRowStrict(
                    w.ForcedPassGameTranscript, 1, 2, 8, 10_000_000, w.ForcedPassRowDiscs,
                    w.ForcedPassSample, badProv, w.Manifest, w.ExpectedConvertConfigHash);
                return (!rr.Success && rr.FaultCode == StreamFaultCode.InvalidProvenance, rr.FaultCode?.ToString() ?? "ACCEPTED", rr.Error ?? "Tampered family accepted");
            });

            RecordNeg("LIN-N05-REJECT-TAMPERED-V0002-ROOTID-OR-TEACHERHASH", "v0002_reconcile", "InvalidProvenance", () =>
            {
                ProvenanceRecord badRoot = w.ForcedPassProv with { RootId = w.ForcedPassProv.RootId + 1 };
                V0002RowReplayResult r1 = LineageVerification.VerifyV0002TranscriptRowStrict(
                    w.ForcedPassGameTranscript, 1, 2, 8, 10_000_000, w.ForcedPassRowDiscs,
                    w.ForcedPassSample, badRoot, w.Manifest, w.ExpectedConvertConfigHash);
                ProvenanceRecord badTh = w.ForcedPassProv with { TeacherConfigHash = w.ExpectedConvertConfigHash ^ 1UL };
                V0002RowReplayResult r2 = LineageVerification.VerifyV0002TranscriptRowStrict(
                    w.ForcedPassGameTranscript, 1, 2, 8, 10_000_000, w.ForcedPassRowDiscs,
                    w.ForcedPassSample, badTh, w.Manifest, w.ExpectedConvertConfigHash);
                bool ok = !r1.Success && !r2.Success && r1.FaultCode == StreamFaultCode.InvalidProvenance && r2.FaultCode == StreamFaultCode.InvalidProvenance;
                return (ok, $"{r1.FaultCode}/{r2.FaultCode}", "Rejected RootId and TeacherConfigHash tampering.");
            });

            // -----------------------------------------------------------------
            // B. Pass-continuation D4 checks WITH sign & non-pass side separation
            // -----------------------------------------------------------------
            RecordPos("LIN-P04-NON-PASS-SIDES-NEVER-SWAPPED", "pass_continuation", () =>
            {
                // Normal midgame board where BOTH sides have legal moves: TryGetPassContinuationPartner MUST return false!
                (ulong own, ulong opp) = w.NonPassMidBoard;
                PassState st = LineageVerification.ClassifyPassState(own, opp);
                bool gotPartner = LineageVerification.TryGetPassContinuationPartner(own, opp, out _, out _);
                if (st != PassState.BothHaveMoves || gotPartner)
                    throw new InvalidOperationException($"Non-pass board misclassified as pass: state={st}, gotPartner={gotPartner}.");
                if (BoardKey.Of(own, opp) == BoardKey.Of(opp, own))
                    throw new InvalidOperationException("Expected asymmetric non-pass board where (own,opp) != (opp,own).");
                return "Non-pass board classified BothHaveMoves; (opp,own) never conflated as transposition.";
            });

            RecordPos("LIN-P05-PASS-CONTINUATION-D4-MATCH-AND-SIGN-AGREE", "pass_continuation", () =>
            {
                (ulong passOwn, ulong passOpp) = w.OneSidedPassBoard; // OwnMustPass
                bool okA = LineageVerification.TryGetPassContinuationPartner(passOwn, passOpp, out BoardKey partnerA, out PassState stA);
                // Rotate post-pass board (passOpp, passOwn) by D4 sym=5!
                ulong rotPostOwn = RestrictedStreamReader.ApplyD4(passOpp, 5);
                ulong rotPostOpp = RestrictedStreamReader.ApplyD4(passOwn, 5);
                bool okB = LineageVerification.TryGetPassContinuationPartner(rotPostOwn, rotPostOpp, out BoardKey partnerB, out PassState stB);
                if (!okA || !okB || stA != PassState.OwnMustPass || stB != PassState.PostPassReceiver)
                    throw new InvalidOperationException($"Unexpected pass states: {stA}, {stB}");
                if (partnerA != BoardKey.Of(rotPostOwn, rotPostOpp) || partnerB != BoardKey.Of(passOwn, passOpp))
                    throw new InvalidOperationException("D4-rotated pass continuation keys failed symmetry roundtrip.");
                if (!LineageVerification.PassContinuationExactScoresAgree(scoreA: -1400, scoreB: 1400))
                    throw new InvalidOperationException("Opposite exact scores should agree across pass continuation.");
                return $"D4 sym=5 pass-continuation roundtrip matched (OwnMustPass <-> PostPassReceiver) with exact sign agreement (-1400 vs +1400).";
            });

            RecordNeg("LIN-N06-PASS-CONTINUATION-SIGN-CONFLICT-CAUGHT", "pass_continuation", "SIGN_CONFLICT", () =>
            {
                bool agrees = LineageVerification.PassContinuationExactScoresAgree(scoreA: 1400, scoreB: 1400);
                // Also verify full lineage audit rejects an ExactEndgame pass-continuation sign conflict!
                string badDir = w.CloneCleanCorpusWithExactPassSignConflict(Path.Combine(root, "neg_pass_sign"));
                var rep = LineageVerification.RunFullLineageAudit(
                    Path.Combine(badDir, "manifests"),
                    Path.Combine(badDir, "bg"),
                    [Path.Combine(badDir, "deep_r1"), Path.Combine(badDir, "deep_r2")],
                    Path.Combine(badDir, "raw"),
                    v0002PerDiscTrain: 5, v0002PerDiscOtherPermitted: 5, v0002ForcedPassCap: 20, workers: 2,
                    requireCompleteManifest: false);
                bool caught = !agrees && rep.TotalGenuineExactPassContSignConflicts > 0 && rep.Status == "MISMATCH";
                return (caught, caught ? "SIGN_CONFLICT" : "MISSED", $"passSignConflicts={rep.TotalGenuineExactPassContSignConflicts}, status={rep.Status}");
            });

            // -----------------------------------------------------------------
            // C. Full synthetic multi-role / multi-round / cross-fold / parent / child / pass-continuation
            //    & asymmetric exclusion end-to-end verification
            // -----------------------------------------------------------------
            RecordPos("LIN-P06-FULL-SYNTHETIC-CORPUS-MULTI-AXIS-AUDIT", "multi_axis_lineage", () =>
            {
                var rep = LineageVerification.RunFullLineageAudit(
                    w.ManifestsDir, w.BgDir, [w.DeepDir1, w.DeepDir2], w.RawDir,
                    v0002PerDiscTrain: 10, v0002PerDiscOtherPermitted: 10, v0002ForcedPassCap: 50, workers: 2,
                    requireCompleteManifest: false);

                string json = JsonSerializer.Serialize(rep);
                LineageVerification.AssertBlindSafeSerializedReport(json);

                if (rep.Errors.Count != 0 || !rep.AsymmetricExclusionVerified)
                    throw new InvalidOperationException($"Clean synthetic lineage audit failed: {string.Join("; ", rep.Errors)}");
                if (rep.TotalShardsExpected != rep.TotalShardsFound || rep.TotalShardsFound != rep.TotalShardsChecked)
                    throw new InvalidOperationException("Shard expected != found != checked.");
                if (rep.V0002TranscriptAudit.TotalVerified <= 0 || rep.V0002TranscriptAudit.TotalFailed != 0)
                    throw new InvalidOperationException($"v0002 check failed: {rep.V0002TranscriptAudit.TotalVerified}/{rep.V0002TranscriptAudit.TotalRequested}");

                // Verify every planted cross-axis transposition was detected WITHOUT dropping evaluation cases!
                if (rep.Transpositions.CrossRoleDirectD4.GetValueOrDefault("deep_train_lab_vs_val_early_stop_bg") <= 0)
                    throw new InvalidOperationException("Missed planted Train .lab vs VAL_EARLY_STOP direct D4 transposition.");
                if (rep.Transpositions.CrossRoleDirectD4.GetValueOrDefault("deep_train_sib_parent_vs_val_dev_exact_bg") <= 0)
                    throw new InvalidOperationException("Missed planted Train .sib parent vs VAL_DEV_EXACT direct D4 transposition.");
                if (rep.Transpositions.CrossRoleDirectD4.GetValueOrDefault("deep_train_sib_child_vs_prot_panel_child1") <= 0)
                    throw new InvalidOperationException("Missed planted Train .sib child vs protected panel 1-ply child transposition.");
                if (rep.Transpositions.CrossRolePassContinuation.GetValueOrDefault("deep_train_lab_vs_val_early_stop_bg") <= 0)
                    throw new InvalidOperationException("Missed planted Train vs VAL_EARLY_STOP pass-continuation transposition.");
                if (rep.Transpositions.CrossRoundPairwiseTrainUniqueBoards.Values.Sum() <= 0)
                    throw new InvalidOperationException("Missed planted cross-round origin preservation.");
                if (rep.Transpositions.CrossFold2ParityTrain.GetValueOrDefault("train_all_unique_boards_crossing_2fold") <= 0)
                    throw new InvalidOperationException("Missed planted cross-fold 2-parity transposition.");
                if (rep.Transpositions.PassContinuationSignChecks.GetValueOrDefault("genuine_exact_pass_sign_agreed") <= 0)
                    throw new InvalidOperationException("Missed genuine exact pass-continuation sign agreement check.");

                // Verify asymmetric blind exclusion: ZERO evaluation rows dropped for Train, ZERO residual overlaps!
                var tr = rep.PerRoleDigests.Single(x => x.RoleName == "TRAIN_CORE");
                var valEs = rep.PerRoleDigests.Single(x => x.RoleName == "VAL_EARLY_STOP");
                var valDev = rep.PerRoleDigests.Single(x => x.RoleName == "VAL_DEV_EXACT");
                if (valEs.RowsDroppedForLowerTierTrain != 0 || valDev.RowsDroppedForLowerTierTrain != 0)
                    throw new InvalidOperationException("Asymmetric exclusion violated: evaluation case dropped for Train!");
                if (tr.RowsExcludedByHigherTiersDirectD4 <= 0 || tr.RowsExcludedByHigherTiersPassCont <= 0 || tr.SibGroupsExcludedByParent <= 0 || tr.SibGroupsExcludedByChild <= 0)
                    throw new InvalidOperationException($"Expected positive Train direct/pass/parent/child exclusions: dir={tr.RowsExcludedByHigherTiersDirectD4}, pass={tr.RowsExcludedByHigherTiersPassCont}, sibP={tr.SibGroupsExcludedByParent}, sibC={tr.SibGroupsExcludedByChild}.");
                if (tr.ResidualHigherTierOverlapsPostExclusion != 0)
                    throw new InvalidOperationException("Non-zero residual overlap remained post-exclusion!");

                return $"shards={rep.TotalShardsChecked}, trExclDir={tr.RowsExcludedByHigherTiersDirectD4}, trExclPass={tr.RowsExcludedByHigherTiersPassCont}, sibExclP={tr.SibGroupsExcludedByParent}, sibExclC={tr.SibGroupsExcludedByChild}, evalDropForTrain=0, crossFold2={rep.Transpositions.CrossFold2ParityTrain["train_all_unique_boards_crossing_2fold"]}.";
            });

            // -----------------------------------------------------------------
            // D. Structural / EOF / provenance field fail-closed negative tests
            // -----------------------------------------------------------------
            RecordNeg("LIN-N07-TRAILING-2BYTES-IN-SIB-REJECTED", "eof_framing", "TRAILING_SIB_BYTES", () =>
            {
                string bad = w.CloneCleanCorpus(Path.Combine(root, "neg_sib_tail"));
                string sib = Directory.GetFiles(Path.Combine(bad, "deep_r1"), "*.sib").First();
                using (var fs = new FileStream(sib, FileMode.Append, FileAccess.Write)) fs.Write([0xAA, 0xBB]);
                var rep = LineageVerification.RunFullLineageAudit(
                    Path.Combine(bad, "manifests"), Path.Combine(bad, "bg"),
                    [Path.Combine(bad, "deep_r1"), Path.Combine(bad, "deep_r2")], Path.Combine(bad, "raw"),
                    5, 5, 10, 2, requireCompleteManifest: false);
                bool caught = rep.Status == "MISMATCH" && rep.ShardGroups.Any(g => g.TrailingByteSibFiles > 0);
                return (caught, caught ? "TRAILING_SIB_BYTES" : "MISSED", $"errors={rep.Errors.Count}");
            });

            RecordNeg("LIN-N08-HEADER-SIDECAR-ON-SIB-REJECTED", "eof_framing", "SIDECAR_COUNT_MISMATCH", () =>
            {
                // Append 1 extra 56-byte record to .sib.prov simulating an illegal group-header sidecar!
                string bad = w.CloneCleanCorpus(Path.Combine(root, "neg_sib_hdr_prov"));
                string sibProv = Directory.GetFiles(Path.Combine(bad, "deep_r1"), "*.sib.prov").First();
                using (var fs = new FileStream(sibProv, FileMode.Append, FileAccess.Write)) fs.Write(new byte[ProvenanceRecord.Bytes]);
                var rep = LineageVerification.RunFullLineageAudit(
                    Path.Combine(bad, "manifests"), Path.Combine(bad, "bg"),
                    [Path.Combine(bad, "deep_r1"), Path.Combine(bad, "deep_r2")], Path.Combine(bad, "raw"),
                    5, 5, 10, 2, requireCompleteManifest: false);
                bool caught = rep.Status == "MISMATCH" && rep.ShardGroups.Any(g => g.SidecarCountMismatches > 0);
                return (caught, caught ? "SIDECAR_COUNT_MISMATCH" : "MISSED", $"errors={rep.Errors.Count}");
            });

            RecordNeg("LIN-N09-WRONG-SHARD-IN-SELF-GAMEID-REJECTED", "field_lineage", "SHARD_GAME_ROOT_ERROR", () =>
            {
                string bad = w.CloneCleanCorpus(Path.Combine(root, "neg_wrong_shard_id"));
                string selfProv = Directory.GetFiles(Path.Combine(bad, "deep_r2"), "self-train-*.lab.prov").First();
                ProvenanceRecord[] provs = ProvenanceRecord.ReadAll(selfProv);
                provs[0] = provs[0] with { GameId = (99UL << 32) | (provs[0].GameId & 0xFFFFFFFFUL) }; // file is -s02, tampered to shard 99!
                ProvenanceRecord.WriteAll(selfProv, provs);
                var rep = LineageVerification.RunFullLineageAudit(
                    Path.Combine(bad, "manifests"), Path.Combine(bad, "bg"),
                    [Path.Combine(bad, "deep_r1"), Path.Combine(bad, "deep_r2")], Path.Combine(bad, "raw"),
                    5, 5, 10, 2, requireCompleteManifest: false);
                bool caught = rep.Status == "MISMATCH" && rep.TotalShardGameRootErrors > 0;
                return (caught, caught ? "SHARD_GAME_ROOT_ERROR" : "MISSED", $"shardGameRootErr={rep.TotalShardGameRootErrors}");
            });

            RecordNeg("LIN-N10-ZERO-TEACHER-HASH-REJECTED", "field_lineage", "TEACHER_HASH_ERROR", () =>
            {
                string bad = w.CloneCleanCorpus(Path.Combine(root, "neg_zero_th"));
                string labProv = Directory.GetFiles(Path.Combine(bad, "deep_r1"), "new-train-*.lab.prov").First();
                ProvenanceRecord[] provs = ProvenanceRecord.ReadAll(labProv);
                provs[0] = provs[0] with { TeacherConfigHash = 0 };
                ProvenanceRecord.WriteAll(labProv, provs);
                var rep = LineageVerification.RunFullLineageAudit(
                    Path.Combine(bad, "manifests"), Path.Combine(bad, "bg"),
                    [Path.Combine(bad, "deep_r1"), Path.Combine(bad, "deep_r2")], Path.Combine(bad, "raw"),
                    5, 5, 10, 2, requireCompleteManifest: false);
                bool caught = rep.Status == "MISMATCH" && rep.TotalTeacherHashErrors > 0;
                return (caught, caught ? "TEACHER_HASH_ERROR" : "MISSED", $"teacherHashErr={rep.TotalTeacherHashErrors}");
            });

            RecordNeg("LIN-N11-ROLE-MANIFEST-DISAGREEMENT-REJECTED", "field_lineage", "ROLE_MANIFEST_ERROR", () =>
            {
                string bad = w.CloneCleanCorpus(Path.Combine(root, "neg_role_mismatch"));
                string labProv = Directory.GetFiles(Path.Combine(bad, "deep_r1"), "new-train-*.lab.prov").First();
                ProvenanceRecord[] provs = ProvenanceRecord.ReadAll(labProv);
                provs[0] = provs[0] with { FamMinOwn = w.ValEsFam.MinOwn, FamMinOpp = w.ValEsFam.MinOpp };
                ProvenanceRecord.WriteAll(labProv, provs);
                var rep = LineageVerification.RunFullLineageAudit(
                    Path.Combine(bad, "manifests"), Path.Combine(bad, "bg"),
                    [Path.Combine(bad, "deep_r1"), Path.Combine(bad, "deep_r2")], Path.Combine(bad, "raw"),
                    5, 5, 10, 2, requireCompleteManifest: false);
                bool caught = rep.Status == "MISMATCH" && rep.TotalRoleManifestErrors > 0;
                return (caught, caught ? "ROLE_MANIFEST_ERROR" : "MISSED", $"roleErr={rep.TotalRoleManifestErrors}");
            });

            RecordNeg("LIN-N12-EXTRA-UNEXPECTED-FILE-REJECTED", "flat_coverage", "EXTRA_FILE", () =>
            {
                string bad = w.CloneCleanCorpus(Path.Combine(root, "neg_extra_file"));
                File.WriteAllText(Path.Combine(bad, "deep_r1", "stray.tmp"), "oops");
                var rep = LineageVerification.RunFullLineageAudit(
                    Path.Combine(bad, "manifests"), Path.Combine(bad, "bg"),
                    [Path.Combine(bad, "deep_r1"), Path.Combine(bad, "deep_r2")], Path.Combine(bad, "raw"),
                    5, 5, 10, 2, requireCompleteManifest: false);
                bool caught = rep.Status == "MISMATCH" && rep.Errors.Any(e => e.Contains("extra/tmp", StringComparison.OrdinalIgnoreCase));
                return (caught, caught ? "EXTRA_FILE" : "MISSED", $"errors={rep.Errors.Count}");
            });

            RecordNeg("LIN-N13-SIB-CHILD-TRANSPOSITION-REJECTED", "sibling_orientation", "CORRUPT_SIB_GROUP", () =>
            {
                string bad = w.CloneCleanCorpus(Path.Combine(root, "neg_sib_transposed_child"));
                string sibFile = Directory.GetFiles(Path.Combine(bad, "deep_r1"), "*.sib").First();
                List<SiblingGroup> groups = SiblingGroup.ReadAll(sibFile);
                LabeledSample orig = groups[0].Children[0];
                groups[0].Children[0] = orig with
                {
                    Own = RestrictedStreamReader.ApplyD4(orig.Own, 1),
                    Opponent = RestrictedStreamReader.ApplyD4(orig.Opponent, 1),
                };
                SiblingGroup.WriteAll(sibFile, groups);
                var rep = LineageVerification.RunFullLineageAudit(
                    Path.Combine(bad, "manifests"), Path.Combine(bad, "bg"),
                    [Path.Combine(bad, "deep_r1"), Path.Combine(bad, "deep_r2")], Path.Combine(bad, "raw"),
                    5, 5, 10, 2, requireCompleteManifest: false);
                bool caught = rep.Status == "MISMATCH" && rep.TotalSibCorruptGroups > 0;
                return (caught, caught ? "CORRUPT_SIB_GROUP" : "MISSED", $"corruptSib={rep.TotalSibCorruptGroups}");
            });

            RecordNeg("LIN-N14-BLIND-SAFE-GUARD-REJECTS-PRIVATE-PATH", "blind_safety", "AttestationInvalid", () =>
            {
                try
                {
                    LineageVerification.AssertBlindSafeSerializedReport("{\"path\":\"C:\\\\Users\\\\secret\\\\Training data\\\\test.bin\"}");
                    return (false, "ACCEPTED", "Private path was not caught.");
                }
                catch (StreamContractViolationException ex)
                {
                    return (ex.FaultCode == StreamFaultCode.AttestationInvalid, ex.FaultCode.ToString(), ex.Message);
                }
            });

            RecordNeg("LIN-N15-TRUNCATED-BIN-TAIL-REJECTED", "eof_framing", "TRUNCATED_BIN", () =>
            {
                string bad = w.CloneCleanCorpus(Path.Combine(root, "neg_trunc_bin"));
                string bin = Path.Combine(bad, "bg", "train-d20.bin");
                using (var fs = new FileStream(bin, FileMode.Append, FileAccess.Write)) fs.Write([1, 2, 3, 4, 5]);
                var rep = LineageVerification.RunFullLineageAudit(
                    Path.Combine(bad, "manifests"), Path.Combine(bad, "bg"),
                    [Path.Combine(bad, "deep_r1"), Path.Combine(bad, "deep_r2")], Path.Combine(bad, "raw"),
                    5, 5, 10, 2, requireCompleteManifest: false);
                bool caught = rep.Status == "MISMATCH" && rep.ShardGroups.Any(g => g.Format == "bin" && g.TruncatedFiles > 0);
                return (caught, caught ? "TRUNCATED_BIN" : "MISSED", $"errors={rep.Errors.Count}");
            });

            RecordNeg("LIN-N16-TRUNCATED-LAB-TAIL-REJECTED", "eof_framing", "TRUNCATED_LAB", () =>
            {
                string bad = w.CloneCleanCorpus(Path.Combine(root, "neg_trunc_lab"));
                string lab = Directory.GetFiles(Path.Combine(bad, "deep_r1"), "*.lab").First();
                using (var fs = new FileStream(lab, FileMode.Append, FileAccess.Write)) fs.Write([1, 2, 3, 4, 5, 6, 7]);
                try
                {
                    var rep = LineageVerification.RunFullLineageAudit(
                        Path.Combine(bad, "manifests"), Path.Combine(bad, "bg"),
                        [Path.Combine(bad, "deep_r1"), Path.Combine(bad, "deep_r2")], Path.Combine(bad, "raw"),
                        5, 5, 10, 2, requireCompleteManifest: false);
                    bool caught = rep.Status == "MISMATCH" && rep.ShardGroups.Any(g => g.Format == "lab" && g.TruncatedFiles > 0);
                    return (caught, caught ? "TRUNCATED_LAB" : "MISSED", $"errors={rep.Errors.Count}");
                }
                catch (InvalidDataException)
                {
                    return (true, "TRUNCATED_LAB", "Truncated .lab tail rejected by strict EOF check.");
                }
            });

            RecordNeg("LIN-N17-TRUNCATED-PROV-TAIL-REJECTED", "eof_framing", "TRUNCATED_PROV", () =>
            {
                string bad = w.CloneCleanCorpus(Path.Combine(root, "neg_trunc_prov"));
                string prov = Path.Combine(bad, "bg", "train-d20.bin.prov");
                using (var fs = new FileStream(prov, FileMode.Append, FileAccess.Write)) fs.Write(new byte[13]);
                var rep = LineageVerification.RunFullLineageAudit(
                    Path.Combine(bad, "manifests"), Path.Combine(bad, "bg"),
                    [Path.Combine(bad, "deep_r1"), Path.Combine(bad, "deep_r2")], Path.Combine(bad, "raw"),
                    5, 5, 10, 2, requireCompleteManifest: false);
                bool caught = rep.Status == "MISMATCH" && rep.ShardGroups.Any(g => g.TruncatedFiles > 0);
                return (caught, caught ? "TRUNCATED_PROV" : "MISSED", $"errors={rep.Errors.Count}");
            });

            RecordNeg("LIN-N18-MISSING-BG-SHARD-REJECTED", "flat_coverage", "MISSING_SHARD", () =>
            {
                string bad = w.CloneCleanCorpus(Path.Combine(root, "neg_missing_bg"));
                File.Delete(Path.Combine(bad, "bg", "val_dev_play-d20.bin"));
                var rep = LineageVerification.RunFullLineageAudit(
                    Path.Combine(bad, "manifests"), Path.Combine(bad, "bg"),
                    [Path.Combine(bad, "deep_r1"), Path.Combine(bad, "deep_r2")], Path.Combine(bad, "raw"),
                    5, 5, 10, 2, requireCompleteManifest: false);
                bool caught = rep.Status == "MISMATCH" && rep.TotalShardsFound < rep.TotalShardsExpected;
                return (caught, caught ? "MISSING_SHARD" : "MISSED", $"found={rep.TotalShardsFound}/{rep.TotalShardsExpected}");
            });

            RecordPos("LIN-P07-NON-PASS-SWAPPED-SIDE-NOT-CONFLATED-ACROSS-ROLES", "pass_continuation", () =>
            {
                // Clone corpus and add a VAL_EARLY_STOP .lab row at D=20 with SWAPPED sides (tr1.Opp, tr1.Own) of a non-pass board!
                // Since BOTH sides have legal moves on tr1D20, Train's (tr1.Own, tr1.Opp) MUST NOT be conflated with ValEs's (tr1.Opp, tr1.Own)!
                string cloneDir = w.CloneCleanCorpus(Path.Combine(root, "pos_nonpass_swap"));
                (ulong own, ulong opp) = w.NonPassMidBoard;
                var valSwapS = new[] { new LabeledSample(opp, own, 40, LabeledKind.DeepHeuristic, 14, LabeledSource.RelabeledEgaroucid, 0, 75) };
                var valSwapP = new[]
                {
                    new ProvenanceRecord((1UL << 32) | 3UL, w.ValEsFam.MinOwn, w.ValEsFam.MinOpp,
                        Provenance.ComputeConfigHash("synth-nonpass-val"), 2, 1.0f, 75,
                        ProvenanceRecord.RootChildSquare, 1, 0, 14, 14, (byte)FamilyRole.ValEarlyStop,
                        (byte)LabeledKind.DeepHeuristic, (byte)LabeledSource.RelabeledEgaroucid, 20, (byte)Split.Validation),
                };
                LabeledData.WriteSamples(Path.Combine(cloneDir, "deep_r1", "new-validation-d20.lab"), valSwapS);
                ProvenanceRecord.WriteAll(Path.Combine(cloneDir, "deep_r1", "new-validation-d20.lab.prov"), valSwapP);

                var rep = LineageVerification.RunFullLineageAudit(
                    Path.Combine(cloneDir, "manifests"), Path.Combine(cloneDir, "bg"),
                    [Path.Combine(cloneDir, "deep_r1"), Path.Combine(cloneDir, "deep_r2")], Path.Combine(cloneDir, "raw"),
                    5, 5, 10, 2, requireCompleteManifest: false);
                if (rep.Errors.Count != 0) throw new InvalidOperationException($"Unexpected errors: {string.Join("; ", rep.Errors)}");
                long bgTrVsValEsPass = rep.Transpositions.CrossRolePassContinuation.GetValueOrDefault("bg_train_vs_val_early_stop_deep");
                long bgTrVsValEsDir = rep.Transpositions.CrossRoleDirectD4.GetValueOrDefault("bg_train_vs_val_early_stop_deep");
                if (bgTrVsValEsPass != 0 || bgTrVsValEsDir != 0)
                    throw new InvalidOperationException($"Non-pass swapped side falsely flagged: dir={bgTrVsValEsDir}, pass={bgTrVsValEsPass}.");
                return "Non-pass swapped-side board in VAL_EARLY_STOP caused 0 false direct/pass exclusions on TRAIN_CORE.";
            });

            int pos = cases.Count(c => c.Kind == "positive");
            int neg = cases.Count(c => c.Kind == "negative");
            int passed = cases.Count(c => c.Passed);
            int failed = cases.Count - passed;
            int missed = cases.Count(c => c.Kind == "negative" && !c.Passed);

            return new LineageSyntheticSuiteReport(
                SchemaVersion: "ctl04-lineage-synthetic-v1",
                GeneratedUtc: DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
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
                try { Directory.Delete(root, recursive: true); } catch { /* best-effort cleanup */ }
            }
        }
    }

    // =========================================================================
    // DETERMINISTIC SYNTHETIC MULTI-ROLE / MULTI-ROUND / MULTI-FOLD CORPUS BUILDER
    // =========================================================================

    internal sealed class SyntheticLineageWorld
    {
        public required string BaseDir { get; init; }
        public required string ManifestsDir { get; init; }
        public required string BgDir { get; init; }
        public required string DeepDir1 { get; init; }
        public required string DeepDir2 { get; init; }
        public required string RawDir { get; init; }
        public required FamilyPartitionManifest Manifest { get; init; }
        public required ulong ExpectedConvertConfigHash { get; init; }
        public required BoardKey TrainFam1 { get; init; }
        public required BoardKey TrainFam2 { get; init; }
        public required BoardKey ValEsFam { get; init; }
        public required BoardKey ValDevExactFam { get; init; }
        public required BoardKey ValDevPlayFam { get; init; }
        public required BoardKey MpcExposedFam { get; init; }
        public required BoardKey MpcConfirmFam { get; init; }
        public required BoardKey TestFam { get; init; }
        public required BoardKey ProtReserveFam { get; init; }
        public required string TrainGame1Transcript { get; init; }
        public required string ForcedPassGameTranscript { get; init; }
        public required int ForcedPassRowDiscs { get; init; }
        public required Sample ForcedPassSample { get; init; }
        public required ProvenanceRecord ForcedPassProv { get; init; }
        public required (ulong Own, ulong Opp) NonPassMidBoard { get; init; }
        public required (ulong Own, ulong Opp) OneSidedPassBoard { get; init; }
        public required int PassBoardDiscs { get; init; }
        public required (ulong Own, ulong Opp) ValEsDirectBoard { get; init; }

        public static (ulong Own, ulong Opp) Make12DiscForcedPassBoard()
        {
            // Corner cluster at a1..d3 (12 discs total):
            // Opponent (White) occupies a1, b1, c1, a2, b2, c2, a3, b3, c3 (9 discs) + d1, a4 (2 discs) = 11 discs,
            // Own (Black) occupies ONLY b2? Wait: if Own is surrounded by Opponent on all 8 neighbors and has 1 disc at a1,
            // Own can only play if there's an empty square past a line of Opponent discs from a1!
            // Better: Own = 1 disc at a1 (sq 0), Opponent = 11 discs forming a solid wall at rows 0..3 / cols 0..3?
            // Wait: if Own = {a1} (1 disc) and Opponent = {b1, a2, b2, c1, c2, c3, b3, a3, d1, d2, d3} -> a1->b1->c1->d1->e1 WOULD be legal for Own!
            // To give Own ZERO legal moves while Opponent HAS legal moves:
            // Put Own in the corner at a1 (sq 0), Opponent at b1 (1), a2 (8), b2 (9)... wait if Opponent is ONLY at the edge/far away not adjacent to Own, Own has 0 moves!
            // YES! Disconnected clusters (valid bitboards for D=12 test):
            // Own = {a1, b1, a2, b2} (4 discs), Opponent = {h8, g8, h7, g7, f8, h6, g6, f7} -> neither has moves!
            // Even cleaner: Own has 1 disc at a1 (sq 0) and 3 discs at a2, b1, b2? No, make Opponent adjacent to Own so Opponent can flank Own, while Own cannot flank Opponent!
            // Put Own at a1 (0), b1 (1), c1 (2), d1 (3), e1 (4), f1 (5), g1 (6), h1 (7) [8 discs along rank 1]
            // and Opponent at a2 (8), b2 (9), c2 (10), d2 (11)? Wait: Own at b1 could jump over b2 to b3!
            // Put Own at a1..g1 (7 discs), Opponent at h1 (1 disc) + a2..d2? No, h1 can flank a1..g1? Needs empty at the other end!
            // Simplest exact Othello forced-pass board with 12 discs:
            // Own has 11 discs filling a1..h1 (8) + a2, b2, c2 (3), and Opponent has 1 disc at a3?
            // Let's check: Own = {a1,b1,c1,d1,e1,f1,g1,h1, a2,b2,c2} (11 discs), Opp = {h2} (1 disc)? No, g1-h2 diagonal!
            // Take Own = {a1, b1, c1, d1, a2, b2, c2, a3, b3, a4} (10 discs in top-left triangle),
            // Opp = {d2, c3}? Wait: Opp at c3 flanks c2 to c1? c1 is Own, so NO! Opp at d2 flanks c2,b2,a2? No empty behind a2!
            // Put Own at {a1, b1, c1, d1, e1, a2, b2, c2, a3, b3} (10 discs) and Opp at {e2, f1}? No, Own at a1..e1 + Opp at f1 -> Own can jump over f1 to g1!
            // To make Own have 0 legal moves, EVERY ray from an Own disc through >=1 Opp disc must end at the board edge (or another Own disc), NOT an empty square!
            // Put Opp ONLY on the edge/corner `a1` (sq 0), surrounded by Own at `b1, a2, b2` (and more Own discs)!
            // YES!! If Opp is ONLY at `a1` (sq 0), NO Own disc can EVER jump over `a1` because `a1` is a corner (behind `a1` is OFF THE BOARD!!)!
            // Meanwhile, `a1` (Opp) CAN jump over `b1` (Own) to `c1` (empty), over `a2` (Own) to `a3` (empty), over `b2` (Own) to `c3` (empty)!!
            // Verify: Opp = {a1} (1 disc), Own = {b1, a2, b2, d4, e4, d5, e5, c4, d3, e3, f4} (11 discs, total = 12 discs, asymmetric!):
            // - Own legal moves: 0 (only Opp disc is corner a1, which cannot be bracketed!).
            // - Opp legal moves: c1, a3, c3 (3 legal moves!).
            ulong opp = 1UL << 0; // a1
            ulong own = (1UL << 1) | (1UL << 8) | (1UL << 9) // b1, a2, b2
                | (1UL << 27) | (1UL << 28) | (1UL << 35) | (1UL << 36) // d4, e4, d5, e5
                | (1UL << 26) | (1UL << 19) | (1UL << 20) | (1UL << 29); // c4, d3, e3, f4
            return (own, opp);
        }

        private static string PlayDeterministicLegalGame(ulong seed, out bool hadForcedPass, out int forcedPassDiscs, out (ulong Own, ulong Opp, sbyte Score, byte Side, byte PassFlags, uint RootId) forcedPassPos)
        {
            var rng = new SplitMix64Rng(seed);
            Board board = Board.Initial;
            Player toMove = Player.Black;
            var sb = new StringBuilder(128);
            var posList = new List<(ulong Own, ulong Opp, Player ToMove, byte PassFlags)>(60);
            hadForcedPass = false;
            bool passBeforeFam = false;
            int plies = 0;

            while (!board.IsGameOver)
            {
                bool fp = false;
                if (!board.HasLegalMove(toMove))
                {
                    toMove = toMove.Opponent();
                    fp = true;
                    hadForcedPass = true;
                    if (plies < 8) passBeforeFam = true;
                }

                ulong legal = board.LegalMoves(toMove);
                int cnt = BitOperations.PopCount(legal);
                int pick = rng.Next(cnt);
                int sq = 0;
                ulong m = legal;
                for (int k = 0; k <= pick; k++)
                {
                    sq = BitOperations.TrailingZeroCount(m);
                    m &= m - 1;
                }

                if (plies >= 8)
                {
                    posList.Add((board.Discs(toMove), board.Discs(toMove.Opponent()), toMove, (byte)((fp ? 1 : 0) | (passBeforeFam ? 2 : 0))));
                }

                sb.Append((char)('a' + (sq & 7)));
                sb.Append((char)('1' + (sq >> 3)));
                board = board.Play(toMove, new Square(sq));
                toMove = toMove.Opponent();
                plies++;
            }

            int blackFinal = LabeledData.FinalScore(board.Discs(Player.Black), board.Discs(Player.White));
            forcedPassDiscs = 0;
            forcedPassPos = default;
            for (int i = 0; i < posList.Count; i++)
            {
                var p = posList[i];
                if ((p.PassFlags & 1) != 0)
                {
                    int d = BitOperations.PopCount(p.Own | p.Opp);
                    if (d >= 12)
                    {
                        forcedPassDiscs = d;
                        sbyte sc = (sbyte)(p.ToMove == Player.Black ? blackFinal : -blackFinal);
                        forcedPassPos = (p.Own, p.Opp, sc, p.ToMove == Player.Black ? (byte)0 : (byte)1, p.PassFlags, (uint)i);
                        break;
                    }
                }
            }

            return sb.ToString();
        }

        public static SyntheticLineageWorld Build(string root)
        {
            string baseDir = Path.Combine(root, "clean");
            string manifestsDir = Path.Combine(baseDir, "manifests");
            string bgDir = Path.Combine(baseDir, "bg");
            string deep1 = Path.Combine(baseDir, "deep_r1");
            string deep2 = Path.Combine(baseDir, "deep_r2");
            string rawDir = Path.Combine(baseDir, "raw");
            string rawMove8Dir = Path.Combine(rawDir, "Egaroucid_Train_Data_v0002_0", "0002_egaroucid_7_8_0_edax_4_5_5_lv11_0", "8");
            Directory.CreateDirectory(manifestsDir);
            Directory.CreateDirectory(bgDir);
            Directory.CreateDirectory(deep1);
            Directory.CreateDirectory(deep2);
            Directory.CreateDirectory(rawMove8Dir);

            // Generate 9 distinct legal full Othello games with distinct ply-8 families,
            // guaranteeing TrainFam1 and TrainFam2 have opposite 2-fold family-hash parity (0 vs 1),
            // and game 2 contains a real forced pass!
            var seenFams = new HashSet<BoardKey>();
            var games = new List<(string Transcript, BoardKey FamKey, bool HasFp, int FpDiscs, (ulong Own, ulong Opp, sbyte Score, byte Side, byte PassFlags, uint RootId) FpPos)>();

            static bool IsKeptAtCap10M(int fileId, int lineNo, int d)
            {
                double available = Math.Max(1, d - 11) * 1_000_000.0;
                double keep = Math.Min(1.0, 10_000_000.0 / available);
                return keep >= 1.0 || TrainingData.Hash((ulong)fileId, (ulong)lineNo, (ulong)d) < keep * ulong.MaxValue;
            }

            ulong seed = 1001;
            // First find a game with a forced pass that survives cap=10M thinning at (fileId=1, lineNo=2)!
            while (games.Count < 1 && seed < 200_000)
            {
                string tr = PlayDeterministicLegalGame(seed++, out bool fp, out int gFpD, out var fpPos);
                if (!fp || gFpD < 16 || gFpD > 55 || !IsKeptAtCap10M(1, 2, gFpD)) continue;
                Placement8RecoveryResult rec = LineageVerification.RecoverPlacement8FamilyStrict(tr, requireGameOver: true);
                if (rec.Success && seenFams.Add(rec.FamilyKey))
                {
                    games.Add((tr, rec.FamilyKey, fp, gFpD, fpPos));
                }
            }

            // Ensure second Train game has opposite FamilyHash parity (& 1) to first Train game so cross-fold 2-parity is tested!
            ulong firstParity = games[0].FamKey.FamilyHash & 1UL;
            while (games.Count < 2 && seed < 200_000)
            {
                string tr = PlayDeterministicLegalGame(seed++, out bool fp, out int gFpD, out var fpPos);
                Placement8RecoveryResult rec = LineageVerification.RecoverPlacement8FamilyStrict(tr, requireGameOver: true);
                if (rec.Success && (rec.FamilyKey.FamilyHash & 1UL) != firstParity && seenFams.Add(rec.FamilyKey))
                {
                    games.Add((tr, rec.FamilyKey, fp, gFpD, fpPos));
                }
            }

            // Find a second forced-pass game for VAL_EARLY_STOP surviving cap=10M thinning at (fileId=1, lineNo=3)!
            while (games.Count < 3 && seed < 200_000)
            {
                string tr = PlayDeterministicLegalGame(seed++, out bool fp, out int gFpD, out var fpPos);
                if (!fp || gFpD < 16 || gFpD > 55 || gFpD == games[0].FpDiscs || gFpD == 20 || gFpD == 21 || !IsKeptAtCap10M(1, 3, gFpD)) continue;
                Placement8RecoveryResult rec = LineageVerification.RecoverPlacement8FamilyStrict(tr, requireGameOver: true);
                if (rec.Success && seenFams.Add(rec.FamilyKey))
                {
                    games.Add((tr, rec.FamilyKey, fp, gFpD, fpPos));
                }
            }

            // Find 6 more distinct ply-8 families for ValDevExact, ValDevPlay, MpcExposed, MpcConfirm, Test, ProtReserve.
            while (games.Count < 9 && seed < 200_000)
            {
                string tr = PlayDeterministicLegalGame(seed++, out bool fp, out int gFpD, out var fpPos);
                Placement8RecoveryResult rec = LineageVerification.RecoverPlacement8FamilyStrict(tr, requireGameOver: true);
                if (rec.Success && seenFams.Add(rec.FamilyKey))
                {
                    games.Add((tr, rec.FamilyKey, fp, gFpD, fpPos));
                }
            }

            // Note: games[0] is forced-pass game (TrainFam2, lineNo=2), games[1] is TrainFam1 (lineNo=1).
            var gTrain1 = games[1];
            var gTrain2Fp = games[0];
            var gValEs = games[2];
            var gValDevEx = games[3];
            var gValDevPlay = games[4];
            var gMpcExp = games[5];
            var gMpcConf = games[6];
            var gTest = games[7];
            var gProtRes = games[8];

            // Write raw v0002 file #1 (lines 1..8 = the 8 games used in sp05-bin-v7).
            string rawTxtPath = Path.Combine(rawMove8Dir, "0000000.txt");
            File.WriteAllLines(rawTxtPath, [
                gTrain1.Transcript,
                gTrain2Fp.Transcript,
                gValEs.Transcript,
                gValDevEx.Transcript,
                gValDevPlay.Transcript,
                gMpcExp.Transcript,
                gMpcConf.Transcript,
                gTest.Transcript,
            ]);

            // Write synthetic family partition manifest (9 families across disjoint roles).
            string partPath = Path.Combine(manifestsDir, "ply8_family_partition.tsv");
            var partLines = new List<string> { "fam_hash\tmin_own\tmin_opp\tv6_split\trole\td3_line" };
            void AddFam(BoardKey fk, Split sp, FamilyRole r) =>
                partLines.Add($"{fk.FamilyHash:x16}\t{fk.MinOwn:x16}\t{fk.MinOpp:x16}\t{sp}\t{FamilyPartitionManifest.FormatRole(r)}\td3");
            AddFam(gTrain1.FamKey, Split.Train, FamilyRole.TrainCore);
            AddFam(gTrain2Fp.FamKey, Split.Train, FamilyRole.TrainCore);
            AddFam(gValEs.FamKey, Split.Validation, FamilyRole.ValEarlyStop);
            AddFam(gValDevEx.FamKey, Split.Validation, FamilyRole.ValDevExact);
            AddFam(gValDevPlay.FamKey, Split.Validation, FamilyRole.ValDevPlay);
            AddFam(gMpcExp.FamKey, Split.Mpc, FamilyRole.MpcExposed);
            AddFam(gMpcConf.FamKey, Split.Mpc, FamilyRole.MpcSp05Confirm);
            AddFam(gTest.FamKey, Split.Test, FamilyRole.TestSealed);
            AddFam(gProtRes.FamKey, Split.Train, FamilyRole.ResSp05Primary);
            File.WriteAllLines(partPath, partLines);
            FamilyPartitionManifest manifest = FamilyPartitionManifest.Load(partPath, requireComplete: false);

            // Write protected reserve panel (1 start line at ply 16 -> D=20, so its 1-ply children are at D=21!).
            string protPanelName = "res_sp05_primary_panel.txt";
            string protPanelPath = Path.Combine(manifestsDir, protPanelName);
            string protStartLine = gProtRes.Transcript[..32]; // 16 plies -> D=20
            File.WriteAllLines(protPanelPath, [protStartLine]);
            string protPanelSha = Provenance.FileSha256(protPanelPath).ToLowerInvariant();

            string panelsJsonPath = Path.Combine(manifestsDir, "panels_manifest.json");
            File.WriteAllText(panelsJsonPath, JsonSerializer.Serialize(new
            {
                panels = new[]
                {
                    new { file = protPanelName, role = "RES_SP05_PRIMARY", count = 1, sha256 = protPanelSha },
                },
            }, new JsonSerializerOptions { WriteIndented = true }));

            // Write manifests_sha256.txt covering all 3 manifest files!
            string listPath = Path.Combine(manifestsDir, "manifests_sha256.txt");
            File.WriteAllLines(listPath, [
                $"{Provenance.FileSha256(partPath).ToLowerInvariant()}  ply8_family_partition.tsv",
                $"{Provenance.FileSha256(panelsJsonPath).ToLowerInvariant()}  panels_manifest.json",
                $"{protPanelSha}  {protPanelName}",
            ]);

            // Extract boards at D=20 and D=21 and D=fpDiscs from our real transcripts.
            ulong convertCfgHash = LineageVerification.ComputeExpectedConvertConfigHash(manifest, "v6", 10_000_000, false);

            static (Sample S, ProvenanceRecord P) ExtractBgRowAtD(
                string transcript, int fileId, int lineNo, int targetD,
                FamilyRole role, Split split, BoardKey famKey, ulong cfgHash)
            {
                Board b = Board.Initial;
                Player toMove = Player.Black;
                bool passBeforeFam = false;
                var list = new List<(ulong Own, ulong Opp, Player ToMove, byte PFlags)>();
                int totalPlies = transcript.Length / 2;
                for (int ply = 0; ply < totalPlies; ply++)
                {
                    bool fp = false;
                    if (!b.HasLegalMove(toMove))
                    {
                        toMove = toMove.Opponent();
                        fp = true;
                        if (ply < 8) passBeforeFam = true;
                    }

                    Square.TryParse(transcript.Substring(2 * ply, 2), out Square? sq);
                    if (ply >= 8)
                    {
                        list.Add((b.Discs(toMove), b.Discs(toMove.Opponent()), toMove, (byte)((fp ? 1 : 0) | (passBeforeFam ? 2 : 0))));
                    }

                    b = b.Play(toMove, sq!.Value);
                    toMove = toMove.Opponent();
                }

                int blackFinal = LabeledData.FinalScore(b.Discs(Player.Black), b.Discs(Player.White));
                uint rootIdx = 0;
                foreach (var pos in list)
                {
                    int d = BitOperations.PopCount(pos.Own | pos.Opp);
                    double available = Math.Max(1, d - 11) * 1_000_000.0;
                    double keep = Math.Min(1.0, 10_000_000.0 / available);
                    if (keep < 1.0 && TrainingData.Hash((ulong)fileId, (ulong)lineNo, (ulong)d) >= keep * ulong.MaxValue) continue;
                    uint rIdx = rootIdx++;
                    if (d != targetD) continue;
                    sbyte sc = (sbyte)(pos.ToMove == Player.Black ? blackFinal : -blackFinal);
                    var s = new Sample(pos.Own, pos.Opp, sc);
                    var p = new ProvenanceRecord(
                        GameId: ((ulong)(uint)fileId << 32) | (ulong)(uint)lineNo,
                        FamMinOwn: famKey.MinOwn, FamMinOpp: famKey.MinOpp,
                        TeacherConfigHash: cfgHash,
                        RootId: rIdx,
                        SamplingProb: (float)keep,
                        UncertaintyCenti: 400,
                        ChildSquare: ProvenanceRecord.RootChildSquare,
                        ActualSide: pos.ToMove == Player.Black ? (byte)0 : (byte)1,
                        PassFlags: pos.PFlags,
                        RequestedDepth: 0, AchievedDepth: 0,
                        RoleId: (byte)role,
                        Kind: (byte)LabeledKind.GameEnd,
                        Source: (byte)LabeledSource.RelabeledEgaroucid,
                        Stage: (byte)targetD,
                        SplitId: (byte)split);
                    return (s, p);
                }

                throw new InvalidOperationException($"Did not find kept position at D={targetD} for line {lineNo}.");
            }

            // Build bg files at D=20, D=gTrain2Fp.FpDiscs, and D=gValEs.FpDiscs (100% authentic v0002 rows!).
            int fpD = gTrain2Fp.FpDiscs;
            int valEsFpD = gValEs.FpDiscs;
            var bgFilesMeta = new List<object>();
            using var allDataHasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

            void WriteBgShard(string prefix, int d, (Sample S, ProvenanceRecord P)[] rows)
            {
                string name = $"{prefix}-d{d:00}.bin";
                string dp = Path.Combine(bgDir, name);
                string pp = dp + ".prov";
                using (var fs = File.Create(dp))
                {
                    Span<byte> buf = stackalloc byte[Sample.Bytes];
                    foreach (var r in rows) { r.S.Write(buf); fs.Write(buf); }
                }

                ProvenanceRecord.WriteAll(pp, rows.Select(r => r.P).ToArray());
                string dSha = Provenance.FileSha256(dp).ToLowerInvariant();
                string pSha = Provenance.FileSha256(pp).ToLowerInvariant();
                allDataHasher.AppendData(Convert.FromHexString(dSha));
                bgFilesMeta.Add(new { file = name, prefix, discs = d, positions = (long)rows.Length, sha256 = dSha, prov_records = (long)rows.Length, prov_sha256 = pSha });
            }

            var tr1D20 = ExtractBgRowAtD(gTrain1.Transcript, 1, 1, 20, FamilyRole.TrainCore, Split.Train, gTrain1.FamKey, convertCfgHash);
            var tr2D20 = ExtractBgRowAtD(gTrain2Fp.Transcript, 1, 2, 20, FamilyRole.TrainCore, Split.Train, gTrain2Fp.FamKey, convertCfgHash);
            var tr2Fp = ExtractBgRowAtD(gTrain2Fp.Transcript, 1, 2, fpD, FamilyRole.TrainCore, Split.Train, gTrain2Fp.FamKey, convertCfgHash);
            var valEsD20 = ExtractBgRowAtD(gValEs.Transcript, 1, 3, 20, FamilyRole.ValEarlyStop, Split.Validation, gValEs.FamKey, convertCfgHash);
            var valEsFpRow = ExtractBgRowAtD(gValEs.Transcript, 1, 3, valEsFpD, FamilyRole.ValEarlyStop, Split.Validation, gValEs.FamKey, convertCfgHash);
            var valDevExD20 = ExtractBgRowAtD(gValDevEx.Transcript, 1, 4, 20, FamilyRole.ValDevExact, Split.Validation, gValDevEx.FamKey, convertCfgHash);
            var valDevPlayD20 = ExtractBgRowAtD(gValDevPlay.Transcript, 1, 5, 20, FamilyRole.ValDevPlay, Split.Validation, gValDevPlay.FamKey, convertCfgHash);
            var mpcExpD20 = ExtractBgRowAtD(gMpcExp.Transcript, 1, 6, 20, FamilyRole.MpcExposed, Split.Mpc, gMpcExp.FamKey, convertCfgHash);
            var mpcConfD20 = ExtractBgRowAtD(gMpcConf.Transcript, 1, 7, 20, FamilyRole.MpcSp05Confirm, Split.Mpc, gMpcConf.FamKey, convertCfgHash);
            var testD20 = ExtractBgRowAtD(gTest.Transcript, 1, 8, 20, FamilyRole.TestSealed, Split.Test, gTest.FamKey, convertCfgHash);

            // valEsFpRow is a 100% authentic v0002 PostPassReceiver board from gValEs.Transcript!
            (ulong passPostOwn, ulong passPostOpp) = (valEsFpRow.S.Own, valEsFpRow.S.Opponent);
            (ulong passPreOwn, ulong passPreOpp) = (passPostOpp, passPostOwn); // OwnMustPass!
            if (LineageVerification.ClassifyPassState(passPostOwn, passPostOpp) != PassState.PostPassReceiver)
            {
                throw new InvalidOperationException("Expected post-pass board from forced-pass transcript to be PostPassReceiver.");
            }

            WriteBgShard("train", 20, [tr1D20, tr2D20]);
            WriteBgShard("train", fpD, [tr2Fp]);
            WriteBgShard("validation", 20, [valEsD20]);
            WriteBgShard("validation", valEsFpD, [valEsFpRow]);
            WriteBgShard("val_dev_exact", 20, [valDevExD20]);
            WriteBgShard("val_dev_play", 20, [valDevPlayD20]);
            WriteBgShard("test", 20, [testD20]);
            WriteBgShard("mpc", 20, [mpcExpD20, mpcConfD20]);

            string allDataHex = Convert.ToHexStringLower(allDataHasher.GetHashAndReset());
            File.WriteAllText(Path.Combine(bgDir, "manifest.txt"), $"# synthetic\n# all {allDataHex}\n");
            File.WriteAllText(Path.Combine(bgDir, "manifest.json"), JsonSerializer.Serialize(new
            {
                include_0001 = false,
                cap_per_discs = 10_000_000,
                games_replayed = 8,
                lines_skipped = 0,
                all_data_sha256 = allDataHex,
                files = bgFilesMeta,
            }, new JsonSerializerOptions { WriteIndented = true }));

            // Build Deep Dir 1 (round 1, unsharded shard=0) and Deep Dir 2 (round 2, shard=s02):
            // Plant ALL required multi-axis transposition scenarios:
            // 1. Cross-round origin preservation: tr1D20 appears in bg, deep_r1, AND deep_r2!
            // 2. Cross-fold 2-parity: tr1D20's board appears under TrainFam1 (fold A) in deep_r1 AND under TrainFam2 (fold B) in deep_r2!
            // 3. Cross-role direct D4: deep_r1 new-train-d20.lab has a D4-rotated copy of valEsD20 (must exclude from Train, NOT from ValEs!).
            // 4. Cross-role pass-continuation WITH exact sign agreement: deep_r1 new-train-d{fpD}.lab has passPre (OwnMustPass, ExactEndgame score -1400)
            //    matching valEsFpPassRow (PostPassReceiver) AND deep_r2 self-train-d{fpD}-s02.lab has passPost (PostPassReceiver, ExactEndgame score +1400)!
            // 5. Sibling parent transposition: deep_r1 sib-train-d21.sib has 3 groups:
            //    - Group 0: clean Train parent tr1D20 (D=20 -> children D=21)
            //    - Group 1: parent == valDevExD20 (D=20 -> children D=21) -> MUST exclude whole group by parent!
            //    - Group 2: parent == protStartLine board (D=20 -> children D=21, whose children hit protected panel 1-ply children!) -> MUST exclude whole group by parent & child!
            ulong th1 = Provenance.ComputeConfigHash("synth-teacher-r1");
            ulong th2 = Provenance.ComputeConfigHash("synth-teacher-r2");

            LabeledSample MakeHeur(ulong o, ulong p, short sc, byte depth, LabeledSource src, byte fl = 0) =>
                new(o, p, sc, LabeledKind.DeepHeuristic, depth, src, fl, 75);
            LabeledSample MakeExact(ulong o, ulong p, short sc, int d, LabeledSource src, byte fl = 0) =>
                new(o, p, sc, LabeledKind.ExactEndgame, (byte)(64 - d), src, fl, 0);

            ProvenanceRecord MakeLabProv(ulong gameId, BoardKey fam, ulong th, uint rootId, byte side, byte pf, LabeledSample s, FamilyRole role, Split split) =>
                new(gameId, fam.MinOwn, fam.MinOpp, th, rootId, 1.0f, s.UncertaintyCenti,
                    ProvenanceRecord.RootChildSquare, side, pf, s.Depth, s.Depth, (byte)role, (byte)s.Kind, (byte)s.Source, (byte)s.Discs, (byte)split);

            // deep_r1/new-train-d20.lab (clean tr1D20 + D4-rotated valEsD20 transposition).
            var r1Lab20S = new[]
            {
                MakeHeur(tr1D20.S.Own, tr1D20.S.Opponent, 120, 14, LabeledSource.RelabeledEgaroucid),
                MakeHeur(RestrictedStreamReader.ApplyD4(valEsD20.S.Own, 2), RestrictedStreamReader.ApplyD4(valEsD20.S.Opponent, 2), -50, 14, LabeledSource.RelabeledEgaroucid),
            };
            var r1Lab20P = new[]
            {
                MakeLabProv(tr1D20.P.GameId, gTrain1.FamKey, th1, 0, tr1D20.P.ActualSide, 0, r1Lab20S[0], FamilyRole.TrainCore, Split.Train),
                MakeLabProv(tr1D20.P.GameId, gTrain1.FamKey, th1, 1, valEsD20.P.ActualSide, 0, r1Lab20S[1], FamilyRole.TrainCore, Split.Train),
            };
            LabeledData.WriteSamples(Path.Combine(deep1, "new-train-d20.lab"), r1Lab20S);
            ProvenanceRecord.WriteAll(Path.Combine(deep1, "new-train-d20.lab.prov"), r1Lab20P);

            // deep_r1/new-train-d{valEsFpD}.lab: D4-rotated ExactEndgame OwnMustPass board (Flags=1 forcedPass, score=-1400) -> pass-continuation of valEsFpRow!
            ulong rotPassPreOwn = RestrictedStreamReader.ApplyD4(passPreOwn, 3);
            ulong rotPassPreOpp = RestrictedStreamReader.ApplyD4(passPreOpp, 3);
            var r1LabFpS = new[] { MakeExact(rotPassPreOwn, rotPassPreOpp, -1400, valEsFpD, LabeledSource.ForcedPass, fl: 1) };
            var r1LabFpP = new[] { MakeLabProv(tr2Fp.P.GameId, gTrain2Fp.FamKey, th1, 0, (byte)(valEsFpRow.P.ActualSide ^ 1), 1, r1LabFpS[0], FamilyRole.TrainCore, Split.Train) };
            LabeledData.WriteSamples(Path.Combine(deep1, $"new-train-d{valEsFpD:00}.lab"), r1LabFpS);
            ProvenanceRecord.WriteAll(Path.Combine(deep1, $"new-train-d{valEsFpD:00}.lab.prov"), r1LabFpP);

            // deep_r2/self-train-d20-s02.lab: tr1D20 board under TrainFam2 (opposite fold parity!) + cross-round!
            var r2Self20S = new[] { MakeHeur(RestrictedStreamReader.ApplyD4(tr1D20.S.Own, 4), RestrictedStreamReader.ApplyD4(tr1D20.S.Opponent, 4), 130, 16, LabeledSource.SelfPlayRoot) };
            var r2Self20P = new[] { MakeLabProv((2UL << 32) | 7UL, gTrain2Fp.FamKey, th2, 3, tr1D20.P.ActualSide, 0, r2Self20S[0], FamilyRole.TrainCore, Split.Train) };
            LabeledData.WriteSamples(Path.Combine(deep2, "self-train-d20-s02.lab"), r2Self20S);
            ProvenanceRecord.WriteAll(Path.Combine(deep2, "self-train-d20-s02.lab.prov"), r2Self20P);

            // deep_r2/self-train-d{valEsFpD}-s02.lab: ExactEndgame PostPassReceiver board (score=+1400 -> agrees with -1400 pass continuation!).
            var r2SelfFpS = new[] { MakeExact(passPostOwn, passPostOpp, 1400, valEsFpD, LabeledSource.SelfPlayRoot, fl: 0) };
            var r2SelfFpP = new[] { MakeLabProv((2UL << 32) | 8UL, gTrain1.FamKey, th2, 4, valEsFpRow.P.ActualSide, 1, r2SelfFpS[0], FamilyRole.TrainCore, Split.Train) };
            LabeledData.WriteSamples(Path.Combine(deep2, $"self-train-d{valEsFpD:00}-s02.lab"), r2SelfFpS);
            ProvenanceRecord.WriteAll(Path.Combine(deep2, $"self-train-d{valEsFpD:00}-s02.lab.prov"), r2SelfFpP);

            // Helper to build a valid SiblingGroup from any D=20 parent board.
            static (SiblingGroup Group, ProvenanceRecord[] Provs) MakeSibFromParent(
                ulong pOwn, ulong pOpp, ulong gameId, uint rootId, BoardKey fam, ulong th, byte parentSide, FamilyRole role, Split split)
            {
                ulong legal = Bitboards.LegalMoves(pOwn, pOpp);
                int cnt = BitOperations.PopCount(legal);
                var kids = new LabeledSample[cnt];
                var provs = new ProvenanceRecord[cnt];
                byte childSide = (byte)(parentSide ^ 1);
                int idx = 0;
                ulong m = legal;
                while (m != 0)
                {
                    int sq = BitOperations.TrailingZeroCount(m);
                    m &= m - 1;
                    ulong fl = Bitboards.Flips(pOwn, pOpp, sq);
                    ulong cOwn = pOpp ^ fl;
                    ulong cOpp = pOwn ^ fl ^ (1UL << sq);
                    byte cFlags = LineageVerification.ClassifyPassState(cOwn, cOpp) == PassState.OwnMustPass ? (byte)1 : (byte)0;
                    kids[idx] = new LabeledSample(cOwn, cOpp, (short)(50 - idx * 10), LabeledKind.DeepHeuristic, 14, LabeledSource.SelfPlaySibling, cFlags, 75);
                    provs[idx] = new ProvenanceRecord(
                        gameId, fam.MinOwn, fam.MinOpp, th, rootId, 1.0f, 75,
                        (byte)sq, childSide, cFlags, 14, 14, (byte)role,
                        (byte)LabeledKind.DeepHeuristic, (byte)LabeledSource.SelfPlaySibling, 21, (byte)split);
                    idx++;
                }

                return (new SiblingGroup(21, 0, kids), provs);
            }

            // Reconstruct protStartLine board at D=20.
            Placement8RecoveryResult protRec = LineageVerification.RecoverPlacement8FamilyStrict(protStartLine, requireGameOver: false);
            ulong protOwn20 = protRec.EndBoard.Discs(protRec.EndToMove);
            ulong protOpp20 = protRec.EndBoard.Discs(protRec.EndToMove.Opponent());

            // deep_r1/sib-train-d21.sib (shard 0): 4 sibling groups:
            //   0 = clean Train parent tr1D20
            //   1 = parent == valDevExD20 (pure parent-triggered whole-group exclusion)
            //   2 = parent == protStartLine (parent & child hit protected panel)
            //   3 = clean Train parent tr2D20 whose child[0] is planted into deep_r1/new-validation-d21.lab (pure child-triggered whole-group exclusion!)
            var sg0 = MakeSibFromParent(tr1D20.S.Own, tr1D20.S.Opponent, (0UL << 32) | 10UL, 5, gTrain1.FamKey, th1, 0, FamilyRole.TrainCore, Split.Train);
            var sg1 = MakeSibFromParent(valDevExD20.S.Own, valDevExD20.S.Opponent, (0UL << 32) | 11UL, 6, gTrain1.FamKey, th1, 0, FamilyRole.TrainCore, Split.Train);
            var sg2 = MakeSibFromParent(protOwn20, protOpp20, (0UL << 32) | 12UL, 7, gTrain1.FamKey, th1, 0, FamilyRole.TrainCore, Split.Train);
            var sg3 = MakeSibFromParent(tr2D20.S.Own, tr2D20.S.Opponent, (0UL << 32) | 13UL, 8, gTrain2Fp.FamKey, th1, 0, FamilyRole.TrainCore, Split.Train);
            SiblingGroup.WriteAll(Path.Combine(deep1, "sib-train-d21.sib"), [sg0.Group, sg1.Group, sg2.Group, sg3.Group]);
            ProvenanceRecord.WriteAll(Path.Combine(deep1, "sib-train-d21.sib.prov"), [.. sg0.Provs, .. sg1.Provs, .. sg2.Provs, .. sg3.Provs]);

            // deep_r1/new-validation-d21.lab: VAL_EARLY_STOP board matching D4-rotated sg3.Group.Children[0] (excludes sg3 as a whole group WITHOUT dropping VAL_EARLY_STOP!).
            LabeledSample sg3Child0 = sg3.Group.Children[0];
            var val21S = new[] { MakeHeur(RestrictedStreamReader.ApplyD4(sg3Child0.Own, 5), RestrictedStreamReader.ApplyD4(sg3Child0.Opponent, 5), 25, 14, LabeledSource.RelabeledEgaroucid) };
            var val21P = new[] { MakeLabProv(valEsD20.P.GameId, gValEs.FamKey, th1, 1, sg3.Provs[0].ActualSide, 0, val21S[0], FamilyRole.ValEarlyStop, Split.Validation) };
            LabeledData.WriteSamples(Path.Combine(deep1, "new-validation-d21.lab"), val21S);
            ProvenanceRecord.WriteAll(Path.Combine(deep1, "new-validation-d21.lab.prov"), val21P);

            // deep_r2/sib-train-d21-s02.sib (shard 2): repeated tr1D20 for cross-round sib parent overlap!
            var sgR2 = MakeSibFromParent(tr1D20.S.Own, tr1D20.S.Opponent, (2UL << 32) | 20UL, 5, gTrain2Fp.FamKey, th2, 0, FamilyRole.TrainCore, Split.Train);
            SiblingGroup.WriteAll(Path.Combine(deep2, "sib-train-d21-s02.sib"), [sgR2.Group]);
            ProvenanceRecord.WriteAll(Path.Combine(deep2, "sib-train-d21-s02.sib.prov"), sgR2.Provs);

            return new SyntheticLineageWorld
            {
                BaseDir = baseDir,
                ManifestsDir = manifestsDir,
                BgDir = bgDir,
                DeepDir1 = deep1,
                DeepDir2 = deep2,
                RawDir = rawDir,
                Manifest = manifest,
                ExpectedConvertConfigHash = convertCfgHash,
                TrainFam1 = gTrain1.FamKey,
                TrainFam2 = gTrain2Fp.FamKey,
                ValEsFam = gValEs.FamKey,
                ValDevExactFam = gValDevEx.FamKey,
                ValDevPlayFam = gValDevPlay.FamKey,
                MpcExposedFam = gMpcExp.FamKey,
                MpcConfirmFam = gMpcConf.FamKey,
                TestFam = gTest.FamKey,
                ProtReserveFam = gProtRes.FamKey,
                TrainGame1Transcript = gTrain1.Transcript,
                ForcedPassGameTranscript = gTrain2Fp.Transcript,
                ForcedPassRowDiscs = fpD,
                ForcedPassSample = tr2Fp.S,
                ForcedPassProv = tr2Fp.P,
                NonPassMidBoard = (tr1D20.S.Own, tr1D20.S.Opponent),
                OneSidedPassBoard = (passPreOwn, passPreOpp),
                PassBoardDiscs = valEsFpD,
                ValEsDirectBoard = (valEsD20.S.Own, valEsD20.S.Opponent),
            };
        }

        public string CloneCleanCorpus(string destDir)
        {
            CopyDirectoryRecursive(BaseDir, destDir);
            return destDir;
        }

        public string CloneCleanCorpusWithExactPassSignConflict(string destDir)
        {
            CopyDirectoryRecursive(BaseDir, destDir);
            // Flip the sign of ExactEndgame score on deep_r2/self-train-d{fpD}-s02.lab from +1400 to -1400 (conflicts with OwnMustPass -1400!).
            string p = Path.Combine(destDir, "deep_r2", $"self-train-d{PassBoardDiscs:00}-s02.lab");
            LabeledSample[] arr = LabeledData.ReadSamples(p);
            arr[0] = arr[0] with { ScoreCenti = -1400 };
            LabeledData.WriteSamples(p, arr);
            return destDir;
        }

        private static void CopyDirectoryRecursive(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src))
            {
                File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), overwrite: true);
            }

            foreach (string sub in Directory.GetDirectories(src))
            {
                CopyDirectoryRecursive(sub, Path.Combine(dst, Path.GetFileName(sub)));
            }
        }
    }
}
