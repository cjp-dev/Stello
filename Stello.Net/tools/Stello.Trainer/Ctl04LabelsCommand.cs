using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Stello.BookTool;
using Stello.Engine;

namespace Stello.Trainer;

/// <summary>
/// Read-only, blind-safe CLI command for CTL-04 / labels (<c>ctl04-labels</c>).
/// Supports:
/// <list type="bullet">
/// <item><c>--mode synthetic</c>: strictly isolated synthetic positive + negative rehearsal suite covering
/// <see cref="LabeledData.FromSearchResult"/> fixes, strict label-replay rules, read-time sentinel quarantine,
/// direct D4 + pass-continuation cross-role scrub, exhaustive ambiguous-parent detection (no <c>mask=0</c>
/// short-circuit), and stateless exhaustive exact verification — ZERO <c>Training data/</c> access.</item>
/// <item><c>--mode host-t</c>: read-only custodian HOST-T quarantine/scrub verification + pinned independent cold
/// dual-oracle audit on predeclared score-blind stratified <c>TRAIN_CORE</c> rows and complete parents.</item>
/// </list>
/// </summary>
internal static class Ctl04LabelsCommand
{
    internal sealed record LabelCaseRecord(
        string Id,
        string Category,
        string Kind,
        string ExpectedOutcome,
        string ActualOutcome,
        bool Passed,
        string Detail);

    internal sealed record LabelsSyntheticSuiteReport(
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
        IReadOnlyList<LabelCaseRecord> Cases);

    public static int Run(Options options)
    {
        options.Allow(
            "mode", "manifests", "bg", "deep",
            "eg8-exe", "eg8-resources", "edax-exe", "edax-eval",
            "workers", "mid-ref-depth", "max-oracle-evals", "seed", "json-out");

        string mode = (options.Text("mode") ?? "").Trim().ToLowerInvariant();
        if (mode is not ("synthetic" or "host-t"))
        {
            throw new ArgumentException("ctl04-labels requires --mode synthetic or --mode host-t.");
        }

        string? jsonOut = options.Text("json-out");

        if (mode == "synthetic")
        {
            LabelsSyntheticSuiteReport report = ExecuteSyntheticSuite();

            Console.WriteLine(
                $"ctl04-labels (synthetic): {report.PassedCases}/{report.TotalCases} passed " +
                $"(positive={report.PositiveCases}, negative={report.NegativeCases}, failed={report.FailedCases}, missedDefects={report.MissedDefects}) " +
                $"in {report.ElapsedSeconds:0.00}s [synthetic_only={report.SyntheticInputsOnly}].");
            foreach (LabelCaseRecord c in report.Cases.Where(x => !x.Passed))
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
                Console.WriteLine($"ctl04-labels (synthetic): wrote blind-safe report ({new FileInfo(fullOut).Length:N0} B).");
            }

            return report.FailedCases == 0 && report.MissedDefects == 0 ? 0 : 2;
        }

        // HOST-T read-only custodian label-quarantine & independent cold oracle audit mode.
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

        // Explicit oracle paths with ZERO silent fallback!
        string eg8Exe = options.Text("eg8-exe")
            ?? Path.Combine(repoRoot, "Stello.Net", "tools", "Egaroucid.Runner", "bin", "egaroucid8-runner.exe");
        string eg8Res = options.Text("eg8-resources")
            ?? Path.Combine(repoRoot, "Egaroucid-main", "bin", "resources");
        string edaxExe = options.Text("edax-exe")
            ?? Path.Combine(repoRoot, "edax-reversi-master", "bin", "wEdax-native.exe");
        string edaxEval = options.Text("edax-eval")
            ?? Path.Combine(repoRoot, "edax-reversi-master", "bin", "data", "eval.dat");

        int workers = options.Number("workers", 4, 1, 8);
        int midRefDepth = options.Number("mid-ref-depth", 10, 6, 14);
        int maxOracleEvals = options.Number("max-oracle-evals", 4000, 100, 4000);
        ulong seed = options.Text("seed") is { } seedTxt
            ? ulong.Parse(seedTxt, NumberStyles.HexNumber, CultureInfo.InvariantCulture)
            : 0x20270101_0404_0001UL;

        Console.WriteLine(
            $"ctl04-labels (host-t, read-only): workers={workers}, midRefDepth={midRefDepth}, maxOracleEvals={maxOracleEvals}, seed=0x{seed:x16}.");

        LabelVerification.HostTLabelsAuditReport hostReport = LabelVerification.RunHostTLabelQuarantineAndOracleAudit(
            repoRoot,
            manifestsDir,
            bgDir,
            deepDirs,
            eg8Exe,
            eg8Res,
            edaxExe,
            edaxEval,
            workers,
            midRefDepth,
            maxOracleEvals,
            seed,
            requireCompleteManifest: true);

        string hostJson = JsonSerializer.Serialize(hostReport, new JsonSerializerOptions { WriteIndented = true });
        LineageVerification.AssertBlindSafeSerializedReport(hostJson);

        Console.WriteLine(
            $"ctl04-labels (host-t): status={hostReport.Status} " +
            $"exactAudited={hostReport.TotalExactPositionsAudited} (parents={hostReport.TotalExactParentsAudited}, children={hostReport.TotalExactChildrenAudited}, " +
            $"disc={hostReport.TotalExactDiscrepancies}, unres={hostReport.TotalExactUnresolved}, witnessFail={hostReport.TotalExactWitnessFailures}) " +
            $"heurAudited={hostReport.TotalHeuristicPositionsAudited} (parents={hostReport.TotalHeuristicParentsAudited}, unres={hostReport.TotalHeuristicUnresolved}) " +
            $"oracleEvals={hostReport.L07CapDebit.UsedOracleEvaluationsTotal}/{hostReport.L07CapDebit.MaxOracleEvaluations} " +
            $"hostH={hostReport.L07CapDebit.UsedHostHours:0.0000} coreH={hostReport.L07CapDebit.UsedOracleCoreHours:0.0000} " +
            $"in {hostReport.ElapsedSeconds:0.00}s.");

        if (jsonOut is not null)
        {
            string fullOut = Path.GetFullPath(jsonOut);
            Directory.CreateDirectory(Path.GetDirectoryName(fullOut)!);
            File.WriteAllText(fullOut, hostJson);
            Console.WriteLine($"ctl04-labels (host-t): wrote blind-safe report ({new FileInfo(fullOut).Length:N0} B).");
        }

        return hostReport.Errors.Count == 0 ? 0 : 2;
    }

    // =========================================================================
    // STRICTLY SYNTHETIC LABEL-REPLAY & QUARANTINE REHEARSAL SUITE
    // (ZERO Training data/ ACCESS!)
    // =========================================================================

    internal static LabelsSyntheticSuiteReport ExecuteSyntheticSuite()
    {
        var sw = Stopwatch.StartNew();
        var cases = new List<LabelCaseRecord>();
        string root = Path.Combine(Path.GetTempPath(), "stello-ctl04-labels-synth-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            void RecordPos(string id, string category, Func<string> action)
            {
                try
                {
                    string detail = action();
                    cases.Add(new LabelCaseRecord(id, category, "positive", "ACCEPT", "ACCEPT", true, detail));
                }
                catch (Exception ex)
                {
                    cases.Add(new LabelCaseRecord(id, category, "positive", "ACCEPT", $"EXCEPTION:{ex.GetType().Name}", false, ex.Message));
                }
            }

            void RecordNeg(string id, string category, string expected, Func<(bool Caught, string Actual, string Detail)> action)
            {
                try
                {
                    (bool caught, string actual, string detail) = action();
                    cases.Add(new LabelCaseRecord(id, category, "negative", expected, caught ? actual : "MISSED_GAP_ACCEPTED", caught, detail));
                }
                catch (Exception ex)
                {
                    cases.Add(new LabelCaseRecord(id, category, "negative", expected, $"EXCEPTION:{ex.GetType().Name}", false, ex.Message));
                }
            }

            Move validMove = new(Square.Parse("d3"));
            static SearchResult MakeRes(Move mv, int score, ScoreKind kind, int depth) =>
                new(mv, score, kind, depth, 100, 50, TimeSpan.FromMilliseconds(1));

            // -----------------------------------------------------------------
            // A. LabeledData.FromSearchResult strictness (fixes all WinScoreSentinel & non-Exact bugs)
            // -----------------------------------------------------------------
            RecordPos("LAB-P01-FROM-RESULT-EXACT-CONVERTED-ONCE", "from_search_result", () =>
            {
                var (cPos, kPos) = LabeledData.FromSearchResult(MakeRes(validMove, 14, ScoreKind.Exact, 20));
                var (cNeg, kNeg) = LabeledData.FromSearchResult(MakeRes(validMove, -64, ScoreKind.Exact, 12));
                var (cZero, kZero) = LabeledData.FromSearchResult(MakeRes(validMove, 0, ScoreKind.Exact, 18));
                if (kPos != LabeledKind.ExactEndgame || cPos != 1400
                    || kNeg != LabeledKind.ExactEndgame || cNeg != -6400
                    || kZero != LabeledKind.ExactEndgame || cZero != 0)
                {
                    throw new InvalidOperationException($"Unexpected Exact conversion: ({cPos},{kPos}), ({cNeg},{kNeg}), ({cZero},{kZero}).");
                }

                return "Exact disc margins (+14, -64, 0) converted ONCE to (+1400, -6400, 0) cd as ExactEndgame.";
            });

            RecordPos("LAB-P02-FROM-RESULT-HEURISTIC-CENTIDISCS-UNCHANGED", "from_search_result", () =>
            {
                var (c1, k1) = LabeledData.FromSearchResult(MakeRes(validMove, 375, ScoreKind.Heuristic, 14));
                var (c2, k2) = LabeledData.FromSearchResult(MakeRes(validMove, -6400, ScoreKind.Heuristic, 16));
                if (k1 != LabeledKind.DeepHeuristic || c1 != 375 || k2 != LabeledKind.DeepHeuristic || c2 != -6400)
                {
                    throw new InvalidOperationException($"Unexpected Heuristic conversion: ({c1},{k1}), ({c2},{k2}).");
                }

                return "Heuristic centidiscs (+375, -6400) preserved without rescaling as DeepHeuristic.";
            });

            RecordNeg("LAB-N01-REJECT-MIDGAME-WIN-SENTINEL-POSITIVE", "from_search_result", "UnsupportedWinSentinel", () =>
            {
                SearchResult sr = MakeRes(validMove, LabeledData.WinScoreSentinel + 18, ScoreKind.Heuristic, 14);
                var (c, k) = LabeledData.FromSearchResult(sr);
                bool ok = !LabeledData.TryClassifySearchResult(sr, null, null, false, 1, out _, out _, out var reason)
                    && reason == LabeledData.LabelRejectReason.UnsupportedWinSentinel
                    && k == LabeledKind.Bound && k != LabeledKind.ExactEndgame && c == 0;
                return (ok, $"{reason}/{k}", $"Midgame +WinScoreSentinel+18 rejected as {reason} ({k}).");
            });

            RecordNeg("LAB-N02-REJECT-MIDGAME-WIN-SENTINEL-NEGATIVE-AND-EDGE", "from_search_result", "UnsupportedWinSentinel", () =>
            {
                int[] badScores = [-(LabeledData.WinScoreSentinel + 64), -(LabeledData.WinScoreSentinel - 64), LabeledData.WinScoreSentinel - 64, 32767, -32767];
                foreach (int sc in badScores)
                {
                    SearchResult sr = MakeRes(validMove, sc, ScoreKind.Heuristic, 12);
                    var (_, k) = LabeledData.FromSearchResult(sr);
                    bool classified = LabeledData.TryClassifySearchResult(sr, null, null, false, 1, out _, out _, out var r);
                    if (classified || k == LabeledKind.ExactEndgame || k == LabeledKind.DeepHeuristic || r != LabeledData.LabelRejectReason.UnsupportedWinSentinel)
                    {
                        return (false, $"{r}/{k}", $"Failed on sentinel score={sc}.");
                    }
                }

                return (true, "UnsupportedWinSentinel", "All +/-WinScoreSentinel and +/-32767 sentinels rejected.");
            });

            RecordNeg("LAB-N03-REJECT-WLD-ONLY", "from_search_result", "WldOnly", () =>
            {
                SearchResult sr = MakeRes(validMove, 1, ScoreKind.WinLossDraw, 20);
                var (_, k) = LabeledData.FromSearchResult(sr);
                bool ok = !LabeledData.TryClassifySearchResult(sr, null, null, false, 1, out _, out _, out var r)
                    && r == LabeledData.LabelRejectReason.WldOnly && k == LabeledKind.Bound;
                return (ok, $"{r}/{k}", "ScoreKind.WinLossDraw rejected as Bound.");
            });

            RecordNeg("LAB-N04-REJECT-PLACEHOLDER-NONE-AND-BOOK", "from_search_result", "Placeholder/UnsupportedBook", () =>
            {
                SearchResult sNone = MakeRes(Move.Pass, 0, ScoreKind.None, 0);
                SearchResult sBook = MakeRes(validMove, 4, ScoreKind.Book, 8);
                bool ok1 = !LabeledData.TryClassifySearchResult(sNone, null, null, false, 1, out _, out var k1, out var r1)
                    && r1 == LabeledData.LabelRejectReason.Placeholder && k1 == LabeledKind.Bound;
                bool ok2 = !LabeledData.TryClassifySearchResult(sBook, null, null, false, 1, out _, out var k2, out var r2)
                    && r2 == LabeledData.LabelRejectReason.UnsupportedBook && k2 == LabeledKind.Bound;
                return (ok1 && ok2, $"{r1}/{r2}", "ScoreKind.None placeholder and ScoreKind.Book rejected.");
            });

            RecordNeg("LAB-N05-REJECT-OUT-OF-RANGE-AND-MISSING-DEPTH-AND-PASS-WITNESS", "from_search_result", "OutOfRange/MissingDepth/IllegalWitness", () =>
            {
                bool ok1 = !LabeledData.TryClassifySearchResult(MakeRes(validMove, 66, ScoreKind.Exact, 10), null, 10, true, 10, out _, out _, out var r1)
                    && r1 == LabeledData.LabelRejectReason.OutOfRangeScore;
                bool ok2 = !LabeledData.TryClassifySearchResult(MakeRes(validMove, 7000, ScoreKind.Heuristic, 14), null, null, false, 14, out _, out _, out var r2)
                    && r2 == LabeledData.LabelRejectReason.OutOfRangeScore;
                bool ok3 = !LabeledData.TryClassifySearchResult(MakeRes(validMove, 120, ScoreKind.Heuristic, 0), null, null, false, 1, out _, out _, out var r3)
                    && r3 == LabeledData.LabelRejectReason.IncompleteOrMissingDepth;
                bool ok4 = !LabeledData.TryClassifySearchResult(MakeRes(Move.Pass, 12, ScoreKind.Exact, 10), null, 10, true, 10, out _, out _, out var r4)
                    && r4 == LabeledData.LabelRejectReason.IllegalOrMissingWitness;
                return (ok1 && ok2 && ok3 && ok4, $"{r1}/{r2}/{r3}/{r4}", "Out-of-range exact/heuristic, depth=0, and pass witness rejected.");
            });

            // -----------------------------------------------------------------
            // B. Strict label-replay rules (terminal/pass first, cutoff before forced,
            //    forced charge above cutoff, depth cap max(1, e-9), crossings, sign, units, witness)
            // -----------------------------------------------------------------
            RecordPos("LAB-P03-TERMINAL-AND-FREE-FORCED-PASS-FIRST", "label_replay", () =>
            {
                // Terminal wipeout (+64 -> +6400 cd) without calling solver.
                int calls = 0;
                SearchResult NeverCall(ulong o, ulong p, SearchLimits l, CancellationToken ct) { calls++; throw new InvalidOperationException("Solver must not be called on terminal."); }
                var termRes = LabeledData.EvaluatePositionStrictDetailed(NeverCall, 0x0000_0000_0000_00FFUL, 0UL, 14, 12, 20);
                if (!termRes.IsAccepted || !termRes.WasTerminal || termRes.ScoreCenti != 6400 || termRes.Kind != LabeledKind.ExactEndgame || calls != 0)
                    throw new InvalidOperationException($"Terminal wipeout failed: {termRes}");

                // One-sided forced pass at D=24 (e=40 > cutoff 20): pass swaps & negates sign with ZERO forced-move depth charge!
                (ulong fpOwn, ulong fpOpp) = MakeForcedPassNonTerminalBoard(targetDiscs: 24);
                int submittedDepthObserved = -1;
                SearchResult PassSolver(ulong o, ulong p, SearchLimits l, CancellationToken ct)
                {
                    submittedDepthObserved = l.Depth;
                    ulong lm = Bitboards.LegalMoves(o, p);
                    int sq = BitOperations.TrailingZeroCount(lm);
                    return MakeRes(new Move(new Square(sq)), 250, ScoreKind.Heuristic, l.Depth);
                }

                var fpRes = LabeledData.EvaluatePositionStrictDetailed(PassSolver, fpOwn, fpOpp, midDepth: 14, lowDiscDepth: 12, exactEmpties: 20);
                if (!fpRes.IsAccepted || !fpRes.HadForcedPass || fpRes.ForcedPassCount != 1 || fpRes.ForcedMoveCount != 0
                    || fpRes.FinalSign != -1 || fpRes.ScoreCenti != -250 || submittedDepthObserved != 14)
                {
                    throw new InvalidOperationException($"Forced pass replay failed: {fpRes}, sub={submittedDepthObserved}");
                }

                return $"Terminal=+6400 (0 calls), forced-pass sign=-1 score=-250 cd, forcedMoves=0, submittedDepth={submittedDepthObserved}.";
            });

            RecordPos("LAB-P04-EXACT-SOLVE-AT-CUTOFF-BEFORE-FORCED-PLACEMENT", "label_replay", () =>
            {
                // Construct a position at EXACT cutoff (e == exactEmpties == 20, D == 44) with ONLY ONE legal move!
                // Strict rule: solve at cutoff BEFORE shortcutting forced placement!
                (ulong fOwn, ulong fOpp) = MakeSingleLegalMoveBoard(targetDiscs: 44);
                ulong rootLegal = Bitboards.LegalMoves(fOwn, fOpp);
                int forcedSq = BitOperations.TrailingZeroCount(rootLegal);
                ulong seenOwn = 0;
                TimeControlMode seenMode = TimeControlMode.FixedDepth;
                SearchResult CutoffSolver(ulong o, ulong p, SearchLimits l, CancellationToken ct)
                {
                    seenOwn = o;
                    seenMode = l.Mode;
                    return MakeRes(new Move(new Square(forcedSq)), 12, ScoreKind.Exact, 20);
                }

                var r = LabeledData.EvaluatePositionStrictDetailed(CutoffSolver, fOwn, fOpp, midDepth: 16, lowDiscDepth: 12, exactEmpties: 20);
                if (!r.IsAccepted || !r.SolvedAtCutoffBeforeForced || r.ForcedMoveCount != 0 || seenOwn != fOwn
                    || seenMode != TimeControlMode.Solve || r.ScoreCenti != 1200 || r.AchievedDepth != 20 || r.WitnessSquare != forcedSq)
                {
                    throw new InvalidOperationException($"Cutoff-before-forced failed: {r}");
                }

                return $"Solved at e=20 cutoff BEFORE forced move: mode={seenMode}, forcedMoves={r.ForcedMoveCount}, witness={forcedSq}, score=+1200 cd.";
            });

            RecordPos("LAB-P05-FORCED-CHARGE-ABOVE-CUTOFF-AND-CROSSING-INTO-EXACT", "label_replay", () =>
            {
                // Part 1: Above cutoff (D=42, e=22, cutoff=20), 1 forced move -> D=43 (e=21, >=2 moves):
                // Ordinary cap at e=21 is max(1, 21-9)=12, minus 1 forced move charge -> submittedDepth = 11! Sign = -1!
                (ulong fOwn42, ulong fOpp42) = MakeSingleLegalMoveThenMultiMoveBoard(targetDiscs: 42);
                int seenDepth = -1;
                SearchResult ChargedSolver(ulong o, ulong p, SearchLimits l, CancellationToken ct)
                {
                    seenDepth = l.Depth;
                    int sq = BitOperations.TrailingZeroCount(Bitboards.LegalMoves(o, p));
                    return MakeRes(new Move(new Square(sq)), 320, ScoreKind.Heuristic, l.Depth);
                }

                var rCharged = LabeledData.EvaluatePositionStrictDetailed(ChargedSolver, fOwn42, fOpp42, midDepth: 18, lowDiscDepth: 12, exactEmpties: 20);
                // Initial requestedDepth at e=22: min(18, max(1, 22-9)=13) = 13; after 1 forced move e=21 -> min(18, 12)-1 = 11!
                if (!rCharged.IsAccepted || rCharged.ForcedMoveCount != 1 || rCharged.RequestedDepth != 13
                    || rCharged.EntryEmpties != 21 || rCharged.SubmittedDepth != 11 || seenDepth != 11
                    || rCharged.AchievedDepth != 11 || rCharged.FinalSign != -1 || rCharged.ScoreCenti != -320)
                {
                    throw new InvalidOperationException($"Forced charge failed: {rCharged}");
                }

                // Part 2: Actual crossing into exact! Same D=42 board with exactEmpties=21 -> 1 forced move drops e=22 -> e=21 <= 21 -> Solve!
                TimeControlMode crossMode = TimeControlMode.FixedDepth;
                SearchResult CrossSolver(ulong o, ulong p, SearchLimits l, CancellationToken ct)
                {
                    crossMode = l.Mode;
                    int sq = BitOperations.TrailingZeroCount(Bitboards.LegalMoves(o, p));
                    return MakeRes(new Move(new Square(sq)), -8, ScoreKind.Exact, 21);
                }

                var rCross = LabeledData.EvaluatePositionStrictDetailed(CrossSolver, fOwn42, fOpp42, midDepth: 18, lowDiscDepth: 12, exactEmpties: 21);
                if (!rCross.IsAccepted || !rCross.CrossedIntoExact || crossMode != TimeControlMode.Solve
                    || rCross.Kind != LabeledKind.ExactEndgame || rCross.EntryEmpties != 21 || rCross.AchievedDepth != 21
                    || rCross.FinalSign != -1 || rCross.ScoreCenti != 800)
                {
                    throw new InvalidOperationException($"Forced crossing into exact failed: {rCross}");
                }

                return $"Above cutoff: req=13 -> forced=1 -> entryE=21 sub=11 score=-320 cd; Crossing: e=22->21 Solve score=+800 cd.";
            });

            RecordPos("LAB-P06-ORDINARY-DEPTH-CAP-MAX-1-E-MINUS-9", "label_replay", () =>
            {
                // Verify L05-STRICT table: nominal midDepth=18 at D=38..42 (e=26..22), no forced moves, exactEmpties=20 ->
                // submitted depths MUST be exact 17, 16, 15, 14, 13! And at e<=10 (if exactEmpties=0) floor = 1!
                var rng = new Random(9911);
                var observed = new List<int>();
                for (int d = 38; d <= 42; d++)
                {
                    (ulong own, ulong opp) = GenerateMultiMoveBoard(rng, d);
                    int gotSub = -1;
                    var res = LabeledData.EvaluatePositionStrictDetailed((o, p, l, ct) =>
                    {
                        gotSub = l.Depth;
                        int sq = BitOperations.TrailingZeroCount(Bitboards.LegalMoves(o, p));
                        return MakeRes(new Move(new Square(sq)), 50, ScoreKind.Heuristic, l.Depth);
                    }, own, opp, midDepth: 18, lowDiscDepth: 12, exactEmpties: 20);
                    if (!res.IsAccepted || gotSub != (64 - d) - 9 || res.RequestedDepth != gotSub || res.SubmittedDepth != gotSub || res.AchievedDepth != gotSub)
                        throw new InvalidOperationException($"Depth cap mismatch at D={d}: got {gotSub}, expected {64 - d - 9}.");
                    observed.Add(gotSub);
                }

                // Floor check: e=8 (D=56) with exactEmpties=0 -> max(1, 8-9) = 1!
                (ulong o56, ulong p56) = GenerateMultiMoveBoard(rng, 56);
                var rFloor = LabeledData.EvaluatePositionStrictDetailed((o, p, l, ct) =>
                {
                    int sq = BitOperations.TrailingZeroCount(Bitboards.LegalMoves(o, p));
                    return MakeRes(new Move(new Square(sq)), 10, ScoreKind.Heuristic, l.Depth);
                }, o56, p56, midDepth: 18, lowDiscDepth: 12, exactEmpties: 0);
                if (!rFloor.IsAccepted || rFloor.SubmittedDepth != 1 || rFloor.RequestedDepth != 1)
                    throw new InvalidOperationException($"Depth floor 1 failed: {rFloor}");

                return $"D38..42 nominal d18 -> [{string.Join(',', observed)}] (exact 17,16,15,14,13); e=8 floor=1.";
            });

            RecordNeg("LAB-N06-REPLAY-REJECTS-SOLVE-WLD-BOUND-CANCEL-TIMEOUT-ILLEGAL-WITNESS", "label_replay", "ALL_REJECTED", () =>
            {
                var rng = new Random(4411);
                (ulong o46, ulong p46) = GenerateMultiMoveBoard(rng, 46); // e=18 <= 20 exact
                ulong legal46 = Bitboards.LegalMoves(o46, p46);
                int legalSq = BitOperations.TrailingZeroCount(legal46);
                int illegalSq = BitOperations.TrailingZeroCount(~legal46 & ~(o46 | p46));

                // 1. WLD-only on Solve -> rejected WldOnly
                var rWld = LabeledData.EvaluatePositionStrictDetailed((_, _, _, _) => MakeRes(new Move(new Square(legalSq)), 1, ScoreKind.WinLossDraw, 18), o46, p46, 14, 12, 20);
                // 2. Non-Exact heuristic fallback on Solve -> rejected BoundOrNonExactSolve
                var rHeur = LabeledData.EvaluatePositionStrictDetailed((_, _, _, _) => MakeRes(new Move(new Square(legalSq)), 400, ScoreKind.Heuristic, 12), o46, p46, 14, 12, 20);
                // 3. Cancellation on Solve -> rejected Cancelled
                var rCanc = LabeledData.EvaluatePositionStrictDetailed((_, _, _, _) => throw new OperationCanceledException(), o46, p46, 14, 12, 20);
                // 4. Short depth on Solve (Depth=16 != empties=18) -> rejected IncompleteOrMissingDepth
                var rShort = LabeledData.EvaluatePositionStrictDetailed((_, _, _, _) => MakeRes(new Move(new Square(legalSq)), 6, ScoreKind.Exact, 16), o46, p46, 14, 12, 20);
                // 5. Illegal witness square on Solve -> rejected IllegalOrMissingWitness
                var rIlleg = LabeledData.EvaluatePositionStrictDetailed((_, _, _, _) => MakeRes(new Move(new Square(illegalSq)), 6, ScoreKind.Exact, 18), o46, p46, 14, 12, 20);

                // 6. Midgame WinScoreSentinel, short depth, cancellation -> ALL rejected!
                (ulong o30, ulong p30) = GenerateMultiMoveBoard(rng, 30); // e=34 > 20
                int legal30 = BitOperations.TrailingZeroCount(Bitboards.LegalMoves(o30, p30));
                var rMidSent = LabeledData.EvaluatePositionStrictDetailed((_, _, l, _) => MakeRes(new Move(new Square(legal30)), LabeledData.WinScoreSentinel + 6, ScoreKind.Heuristic, l.Depth), o30, p30, 14, 12, 20);
                var rMidShort = LabeledData.EvaluatePositionStrictDetailed((_, _, l, _) => MakeRes(new Move(new Square(legal30)), 100, ScoreKind.Heuristic, l.Depth - 1), o30, p30, 14, 12, 20);
                var rMidZero = LabeledData.EvaluatePositionStrictDetailed((_, _, _, _) => MakeRes(new Move(new Square(legal30)), 100, ScoreKind.Heuristic, 0), o30, p30, 14, 12, 20);
                var rMidCanc = LabeledData.EvaluatePositionStrictDetailed((_, _, _, _) => throw new OperationCanceledException(), o30, p30, 14, 12, 20);

                bool ok = !rWld.IsAccepted && rWld.RejectReason == LabeledData.LabelRejectReason.WldOnly && rWld.Kind == LabeledKind.Bound
                    && !rHeur.IsAccepted && rHeur.RejectReason == LabeledData.LabelRejectReason.BoundOrNonExactSolve && rHeur.Kind == LabeledKind.Bound
                    && !rCanc.IsAccepted && rCanc.RejectReason == LabeledData.LabelRejectReason.Cancelled && rCanc.TimedOut && rCanc.Kind == LabeledKind.Bound
                    && !rShort.IsAccepted && rShort.RejectReason == LabeledData.LabelRejectReason.IncompleteOrMissingDepth && rShort.Kind == LabeledKind.Bound
                    && !rIlleg.IsAccepted && rIlleg.RejectReason == LabeledData.LabelRejectReason.IllegalOrMissingWitness && rIlleg.Kind == LabeledKind.Bound
                    && !rMidSent.IsAccepted && rMidSent.RejectReason == LabeledData.LabelRejectReason.UnsupportedWinSentinel && rMidSent.Kind == LabeledKind.Bound
                    && !rMidShort.IsAccepted && rMidShort.RejectReason == LabeledData.LabelRejectReason.IncompleteOrMissingDepth && rMidShort.Kind == LabeledKind.Bound
                    && !rMidZero.IsAccepted && rMidZero.RejectReason == LabeledData.LabelRejectReason.IncompleteOrMissingDepth && rMidZero.Kind == LabeledKind.Bound
                    && !rMidCanc.IsAccepted && rMidCanc.RejectReason == LabeledData.LabelRejectReason.Cancelled && rMidCanc.TimedOut && rMidCanc.Kind == LabeledKind.Bound;

                return (ok, ok ? "ALL_REJECTED" : "MISSED", "9/9 invalid solve/midgame outputs rejected fail-closed as Bound.");
            });

            // -----------------------------------------------------------------
            // C. Real SearchEngine strict replay integration (terminal, exact, midgame)
            // -----------------------------------------------------------------
            RecordPos("LAB-P07-REAL-SEARCH-ENGINE-STRICT-EXACT-VS-EXHAUSTIVE", "real_engine_replay", () =>
            {
                var rng = new Random(7733);
                (ulong o55, ulong p55) = GenerateMultiMoveBoard(rng, 55); // e=9
                LabelVerification.ExhaustiveSolveResult exh = LabelVerification.SolveExactExhaustive(o55, p55);
                var engine = new SearchEngine(hashBits: 14);
                var res = LabeledData.EvaluatePositionStrictDetailed(engine, o55, p55, midDepth: 6, lowDiscDepth: 6, exactEmpties: 12);
                if (!res.IsAccepted || res.Kind != LabeledKind.ExactEndgame || res.ScoreCenti != exh.Score * 100
                    || res.AchievedDepth != 9 || ((exh.OptimalMovesMask & (1UL << res.WitnessSquare)) == 0))
                {
                    throw new InvalidOperationException($"Real engine exact replay disagreed with stateless exhaustive: {res} vs {exh}");
                }

                // Also test real midgame search at D=24, depth=4.
                (ulong o24, ulong p24) = GenerateMultiMoveBoard(rng, 24);
                var mid = LabeledData.EvaluatePositionStrictDetailed(engine, o24, p24, midDepth: 4, lowDiscDepth: 4, exactEmpties: 12);
                if (!mid.IsAccepted || mid.Kind != LabeledKind.DeepHeuristic || mid.SubmittedDepth != 4 || mid.AchievedDepth != 4
                    || ((Bitboards.LegalMoves(o24, p24) & (1UL << mid.WitnessSquare)) == 0))
                {
                    throw new InvalidOperationException($"Real engine midgame replay failed: {mid}");
                }

                return $"Real SearchEngine e=9 exact={res.ScoreCenti} cd (witness={res.WitnessSquare} in optMask) + D=24 d4 heuristic={mid.ScoreCenti} cd.";
            });

            // -----------------------------------------------------------------
            // D. RestrictedStreamReader updates:
            //    (a) Read-time sentinel quarantine resolves synthetic conflict -> 0 while keeping genuine exact conflict fail-closed
            //    (b) Pass-continuation cross-role scrub catches .sib child OwnMustPass hit (never dropping eval cases)
            //    (c) Mask=0 short-circuit removed -> catches mask=0 + mask>0 ambiguous parent!
            // -----------------------------------------------------------------
            RecordPos("LAB-P08-SENTINEL-QUARANTINE-RESOLVES-CONFLICT-WHILE-UNION-STAYS-FAIL-CLOSED", "stream_quarantine", () =>
            {
                string qSentRoot = Path.Combine(root, "q_sent");
                Directory.CreateDirectory(qSentRoot);
                var u = Ctl04FaultsCommand.SyntheticUniverse.Build(qSentRoot);
                string dir = Path.Combine(root, "q_sent_dir");
                Directory.CreateDirectory(dir);
                // Put a genuine Exact (+400, depth=50 at D=14) AND a conflicting midgame-sentinel Exact (-6400, depth=14 < 50) on the SAME board!
                var genuine = new LabeledSample(u.TrainBoard14Own, u.TrainBoard14Opp, 400, LabeledKind.ExactEndgame, 50, LabeledSource.RelabeledEgaroucid, 0, 0);
                var sentinel = new LabeledSample(u.TrainBoard14Own, u.TrainBoard14Opp, -6400, LabeledKind.ExactEndgame, 14, LabeledSource.SelfPlayRoot, 0, 0);
                var pGen = Ctl04FaultsCommand.SyntheticUniverse.MakeLabProv(1, u.TrainFam1, 0, u.TrainParent14Side, 14, FamilyRole.TrainCore, Split.Train, genuine);
                var pSent = Ctl04FaultsCommand.SyntheticUniverse.MakeLabProv(2, u.TrainFam1, 1, u.TrainParent14Side, 14, FamilyRole.TrainCore, Split.Train, sentinel);
                Ctl04FaultsCommand.SyntheticUniverse.WriteLabPair(Path.Combine(dir, "new-train-d14.lab"), [genuine], [pGen]);
                Ctl04FaultsCommand.SyntheticUniverse.WriteLabPair(Path.Combine(dir, "self-train-d14.lab"), [sentinel], [pSent]);

                var att = Ctl04FaultsCommand.SyntheticUniverse.BuildAttestation(
                    "ATT-SENT-RES", "CUST-SYN", RestrictedStreamPurpose.TrainFitOrAcquisition, u.Manifest, u.CleanTrainExclusion, dir,
                    [
                        ("new-train-d14.lab", ShardFormat.Lab, "new", Split.Train, 14, 1, 0),
                        ("self-train-d14.lab", ShardFormat.Lab, "self", Split.Train, 14, 1, 0),
                    ],
                    [new RequiredCellSpec("new", 14, FamilyRole.TrainCore, ShardFormat.Lab, 1)],
                    sentinelPolicy: SentinelExactPolicy.QuarantineRowOrWholeGroup);

                var sharedUnion = new Dictionary<BoardKey, short>();
                RestrictedStreamReadResult res = RestrictedStreamReader.Read(dir, att, u.Manifest, u.CleanTrainExclusion, sharedExactUnionByBoard: sharedUnion);
                if (res.TotalRowsQuarantined != 1 || res.TotalRowsAccepted != 1 || res.UniqueExactBoardsVerified != 1)
                    throw new InvalidOperationException($"Expected 1 sentinel quarantined & 1 genuine accepted, got q={res.TotalRowsQuarantined}, a={res.TotalRowsAccepted}.");

                // Now read a SECOND directory sharing sharedUnion with a CONFLICTING genuine exact -> MUST fail closed!
                string dir2 = Path.Combine(root, "q_sent_dir2");
                Directory.CreateDirectory(dir2);
                var badGen = genuine with { ScoreCenti = -400 };
                var pBadGen = Ctl04FaultsCommand.SyntheticUniverse.MakeLabProv(3, u.TrainFam1, 2, u.TrainParent14Side, 14, FamilyRole.TrainCore, Split.Train, badGen);
                Ctl04FaultsCommand.SyntheticUniverse.WriteLabPair(Path.Combine(dir2, "new-train-d14.lab"), [badGen], [pBadGen]);
                var att2 = Ctl04FaultsCommand.SyntheticUniverse.BuildAttestation(
                    "ATT-SENT-RES2", "CUST-SYN", RestrictedStreamPurpose.TrainFitOrAcquisition, u.Manifest, u.CleanTrainExclusion, dir2,
                    [("new-train-d14.lab", ShardFormat.Lab, "new", Split.Train, 14, 1, 0)],
                    [new RequiredCellSpec("new", 14, FamilyRole.TrainCore, ShardFormat.Lab, 1)],
                    sentinelPolicy: SentinelExactPolicy.QuarantineRowOrWholeGroup);

                bool unionCaught = false;
                try
                {
                    RestrictedStreamReader.Read(dir2, att2, u.Manifest, u.CleanTrainExclusion, sharedExactUnionByBoard: sharedUnion);
                }
                catch (StreamContractViolationException ex) when (ex.FaultCode == StreamFaultCode.ConflictingExacts)
                {
                    unionCaught = true;
                }

                if (!unionCaught) throw new InvalidOperationException("Cross-directory genuine exact conflict was not caught!");
                return "Sentinel conflict resolved (1 quarantined, 1 genuine accepted); cross-dir genuine exact conflict failed closed.";
            });

            RecordPos("LAB-P09-SIB-CHILD-PASS-CONTINUATION-SCRUBBED-WITHOUT-DROPPING-EVAL", "pass_continuation_scrub", () =>
            {
                string qPassRoot = Path.Combine(root, "q_pass_sib");
                Directory.CreateDirectory(qPassRoot);
                var u = Ctl04FaultsCommand.SyntheticUniverse.Build(qPassRoot);
                // Construct a valid parent with >=2 legal moves where child 0 is OwnMustPass (forced pass to opponent)!
                (Board parentB, Player parentSide, int passChildIdx) = MakeParentWithForcedPassChild(targetParentDiscs: 16);
                var (sibPassGrp, sibPassProvs, _, _) = Ctl04FaultsCommand.SyntheticUniverse.MakeValidSibGroup(
                    parentB, parentSide, u.TrainFam1, FamilyRole.TrainCore, Split.Train, exact: false, gameId: 10, rootId: 10);
                var (sibCleanGrp, sibCleanProvs, _, _) = Ctl04FaultsCommand.SyntheticUniverse.MakeValidSibGroup(
                    u.TrainParent14, u.TrainParent14Side, u.TrainFam2, FamilyRole.TrainCore, Split.Train, exact: false, gameId: 11, rootId: 11);

                LabeledSample passChild = sibPassGrp.Children[passChildIdx];
                if (LineageVerification.ClassifyPassState(passChild.Own, passChild.Opponent) != PassState.OwnMustPass)
                    throw new InvalidOperationException("Synthetic parent child did not have OwnMustPass state.");

                // Add ONLY the post-pass partner (passChild.Opponent, passChild.Own) into TEST_SEALED exclusion (exactly like sp05-bin-v7)!
                var builder = new CustodianBlindExclusionBuilder(RestrictedStreamPurpose.TrainFitOrAcquisition, u.Manifest)
                    .AttestProtectedPanelsAudited()
                    .AttestCrossRoleEvalAudited()
                    .AddExcludedBoard(FamilyRole.TestSealed, passChild.Opponent, passChild.Own);
                AttestedBlindExclusionService excl = builder.Seal("CUST-SYN", "EXCL-SIB-PASS");

                // Also verify MpcExposed cannot asymmetrically drop rows for TrainCore!
                bool mpcAsymRejected = false;
                try
                {
                    var mpcBuilder = new CustodianBlindExclusionBuilder(RestrictedStreamPurpose.MpcExposedFit, u.Manifest, u.MpcPartition);
                    mpcBuilder.AddExcludedBoard(FamilyRole.TrainCore, passChild.Own, passChild.Opponent);
                }
                catch (StreamContractViolationException ex) when (ex.FaultCode == StreamFaultCode.WrongRole)
                {
                    mpcAsymRejected = true;
                }

                if (!mpcAsymRejected) throw new InvalidOperationException("MpcExposed asymmetric protection did not reject TrainCore.");

                string dir = Path.Combine(root, "q_pass_sib_dir");
                Directory.CreateDirectory(dir);
                Ctl04FaultsCommand.SyntheticUniverse.WriteSibPair(Path.Combine(dir, "sib-train-d17.sib"), [sibPassGrp], sibPassProvs);
                Ctl04FaultsCommand.SyntheticUniverse.WriteSibPair(Path.Combine(dir, "sib-train-d15.sib"), [sibCleanGrp], sibCleanProvs);

                var att = Ctl04FaultsCommand.SyntheticUniverse.BuildAttestation(
                    "ATT-SIB-PASS", "CUST-SYN", RestrictedStreamPurpose.TrainFitOrAcquisition, u.Manifest, excl, dir,
                    [
                        ("sib-train-d17.sib", ShardFormat.Sib, "sib", Split.Train, 17, sibPassProvs.Length, 1),
                        ("sib-train-d15.sib", ShardFormat.Sib, "sib", Split.Train, 15, sibCleanProvs.Length, 1),
                    ],
                    [new RequiredCellSpec("sib", 15, FamilyRole.TrainCore, ShardFormat.Sib, 1)]);

                RestrictedStreamReadResult res = RestrictedStreamReader.Read(dir, att, u.Manifest, excl);
                if (res.TotalSibGroupsExcluded != 1 || res.TotalSibGroupsAccepted != 1
                    || !res.DropReasonCounts.ContainsKey(ExclusionReason.SiblingChildPassContinuationTransposition.ToString()))
                {
                    throw new InvalidOperationException($"Expected 1 pass-continuation sibling group excluded; got excl={res.TotalSibGroupsExcluded}, reasons=[{string.Join(',', res.DropReasonCounts.Keys)}].");
                }

                return $"Whole .sib group ({sibPassProvs.Length} children) scrubbed via {ExclusionReason.SiblingChildPassContinuationTransposition}; eval/MPC asymmetric guard verified.";
            });

            RecordNeg("LAB-N07-MASK0-SHORT-CIRCUIT-REMOVED-DETECTS-AMBIGUOUS-PARENT", "exhaustive_parent_reconstruction", "AmbiguousParent", () =>
            {
                string qAmbigRoot = Path.Combine(root, "q_ambig");
                Directory.CreateDirectory(qAmbigRoot);
                var u = Ctl04FaultsCommand.SyntheticUniverse.Build(qAmbigRoot);
                // Construct a mathematically valid sibling group where BOTH mask=0 (candOwn, sureOpp) AND mask>0 produce
                // identical legal moves & identical children! Previously RestrictedStreamReader short-circuited on mask=0!
                (SiblingGroup ambGrp, ProvenanceRecord[] ambProvs, int childDiscs) = MakeMask0AmbiguousParentSibGroup(u.TrainFam1);

                SiblingValidationResult vr = RestrictedStreamReader.ValidateSiblingGroupStrict(
                    ambGrp, ambProvs, childDiscs, Split.Train, FamilyRole.TrainCore,
                    RestrictedStreamPurpose.TrainFitOrAcquisition, u.Manifest, mpcPartition: null,
                    requirePostPly8Only: true, "ambig-mask0.sib");

                if (vr.IsValid || vr.FaultCode != StreamFaultCode.AmbiguousParent || vr.ValidCandidateCount < 2
                    || vr.CandidateParentOwns is null || vr.CandidateParentOwns.Length != vr.ValidCandidateCount)
                {
                    return (false, vr.FaultCode?.ToString() ?? "ACCEPTED_UNIQUE", $"Short-circuit missed ambiguous parent (valid={vr.IsValid}, count={vr.ValidCandidateCount}).");
                }

                // Also confirm AmbiguousParentPolicy.QuarantineWholeGroup cleanly quarantines it while FailClosed throws!
                string dir = Path.Combine(root, "q_ambig_dir");
                Directory.CreateDirectory(dir);
                var (cleanGrp, cleanProvs, _, _) = Ctl04FaultsCommand.SyntheticUniverse.MakeValidSibGroup(
                    u.TrainParent14, u.TrainParent14Side, u.TrainFam2, FamilyRole.TrainCore, Split.Train, exact: false, gameId: 55, rootId: 55);
                Ctl04FaultsCommand.SyntheticUniverse.WriteSibPair(Path.Combine(dir, $"sib-train-d{childDiscs:00}.sib"), [ambGrp], ambProvs);
                Ctl04FaultsCommand.SyntheticUniverse.WriteSibPair(Path.Combine(dir, "sib-train-d15.sib"), [cleanGrp], cleanProvs);

                var attFail = Ctl04FaultsCommand.SyntheticUniverse.BuildAttestation(
                    "ATT-AMB-FAIL", "CUST-SYN", RestrictedStreamPurpose.TrainFitOrAcquisition, u.Manifest, u.CleanTrainExclusion, dir,
                    [
                        ($"sib-train-d{childDiscs:00}.sib", ShardFormat.Sib, "sib", Split.Train, childDiscs, ambProvs.Length, 1),
                        ("sib-train-d15.sib", ShardFormat.Sib, "sib", Split.Train, 15, cleanProvs.Length, 1),
                    ],
                    [new RequiredCellSpec("sib", 15, FamilyRole.TrainCore, ShardFormat.Sib, 1)]) with
                {
                    AmbiguousParentMode = AmbiguousParentPolicy.FailClosed,
                };

                bool failClosedThrew = false;
                try
                {
                    RestrictedStreamReader.Read(dir, attFail, u.Manifest, u.CleanTrainExclusion);
                }
                catch (StreamContractViolationException ex) when (ex.FaultCode == StreamFaultCode.AmbiguousParent)
                {
                    failClosedThrew = true;
                }

                var attQuar = attFail with { AttestationId = "ATT-AMB-QUAR", AmbiguousParentMode = AmbiguousParentPolicy.QuarantineWholeGroup };
                RestrictedStreamReadResult qRes = RestrictedStreamReader.Read(dir, attQuar, u.Manifest, u.CleanTrainExclusion);
                bool quarOk = failClosedThrew && qRes.TotalSibGroupsQuarantined == 1 && qRes.TotalSibGroupsAccepted == 1;
                return (quarOk, quarOk ? "AmbiguousParent" : "QUAR_MISMATCH",
                    $"mask=0 + mask>0 ambiguous parent detected ({vr.ValidCandidateCount} valid parents); FailClosed threw & QuarantineWholeGroup quarantined 1/1.");
            });

            // -----------------------------------------------------------------
            // E. Stateless Exhaustive Self-Test & Blind-Safe Output Guard
            // -----------------------------------------------------------------
            RecordPos("LAB-P10-STATELESS-EXHAUSTIVE-SELF-TEST", "oracle_verifier", () =>
            {
                if (!LabelVerification.RunStatelessExhaustiveSelfTest(out string summary))
                    throw new InvalidOperationException(summary);
                return summary;
            });

            RecordNeg("LAB-N08-MISSING-ORACLE-BINARY-HOLDS-NO-SILENT-FALLBACK", "oracle_pinning", "FileNotFoundException", () =>
            {
                try
                {
                    LabelVerification.PinExplicitFile(root, Path.Combine(root, "does-not-exist-edax.exe"), "Missing Oracle");
                    return (false, "SILENT_FALLBACK", "Missing oracle file did not throw.");
                }
                catch (FileNotFoundException ex)
                {
                    return (true, "FileNotFoundException", ex.Message);
                }
            });

            RecordNeg("LAB-N09-ORACLE-BUDGET-CEILING-ENFORCED-FAIL-CLOSED", "budget_guard", "InvalidOperationException", () =>
            {
                var guard = new LabelVerification.OracleBudgetGuard(maxEvals: 10);
                guard.Reserve("eg8", isExact: true, count: 6);
                guard.Reserve("edax", isExact: true, count: 4);
                try
                {
                    guard.Reserve("eg8", isExact: true, count: 1);
                    return (false, "EXCEEDED_SILENTLY", "Budget guard allowed exceeding maxEvals.");
                }
                catch (InvalidOperationException ex)
                {
                    bool ok = guard.UsedEvals == 10 && guard.RemainingEvals == 0;
                    return (ok, "InvalidOperationException", ex.Message);
                }
            });

            int pos = cases.Count(c => c.Kind == "positive");
            int neg = cases.Count(c => c.Kind == "negative");
            int passed = cases.Count(c => c.Passed);
            int failed = cases.Count - passed;
            int missed = cases.Count(c => c.Kind == "negative" && !c.Passed);

            return new LabelsSyntheticSuiteReport(
                SchemaVersion: "ctl04-labels-synthetic-v1",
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
                try { Directory.Delete(root, recursive: true); } catch { }
            }
        }
    }

    // =========================================================================
    // DETERMINISTIC SYNTHETIC BOARD GENERATORS (ZERO Training data/ ACCESS)
    // =========================================================================

    internal static (ulong Own, ulong Opp) GenerateMultiMoveBoard(Random rng, int targetDiscs)
    {
        for (int attempt = 0; attempt < 500; attempt++)
        {
            Board b = Board.Initial;
            Player p = Player.Black;
            while (BitOperations.PopCount(b.Black | b.White) < targetDiscs)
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
                for (int k = 0; k <= pick; k++)
                {
                    sq = BitOperations.TrailingZeroCount(lm);
                    lm &= lm - 1;
                }

                b = b.Play(p, new Square(sq));
                p = p.Opponent();
            }

            if (BitOperations.PopCount(b.Black | b.White) == targetDiscs
                && BitOperations.PopCount(Bitboards.LegalMoves(b.Discs(p), b.Discs(p.Opponent()))) >= 2)
            {
                return (b.Discs(p), b.Discs(p.Opponent()));
            }
        }

        throw new InvalidOperationException($"Could not generate multi-move board at D={targetDiscs}.");
    }

    internal static (ulong Own, ulong Opp) MakeForcedPassNonTerminalBoard(int targetDiscs)
    {
        // Construct a valid D=targetDiscs board where Own has 0 legal moves and Opp has >=2 legal moves:
        // Opp at a1 (0) + Own filling contiguous top-left rows/cols adjacent to a1 so Opp can flank Own in >=2 directions
        // while Own has no empty squares past a1!
        ulong opp = 1UL << 0; // a1
        ulong own = 0;
        // Fill b1..g1 (6), a2..a7 (6), b2..g2 (6), b3..g3 (6) -> pick first (targetDiscs - 1) squares so Opp has legal moves at h1, a8, etc.
        int[] order =
        [
            1, 8, 9, 2, 16, 10, 17, 18, 3, 24, 11, 25, 19, 26, 27, 4, 32, 12, 33, 20, 34, 28, 35, 36, 5, 40,
        ];
        for (int i = 0; i < targetDiscs - 1 && i < order.Length; i++)
        {
            own |= 1UL << order[i];
        }

        if (BitOperations.PopCount(own | opp) != targetDiscs
            || Bitboards.LegalMoves(own, opp) != 0
            || BitOperations.PopCount(Bitboards.LegalMoves(opp, own)) < 2)
        {
            throw new InvalidOperationException("Failed to construct forced-pass board.");
        }

        return (own, opp);
    }

    internal static (ulong Own, ulong Opp) MakeSingleLegalMoveBoard(int targetDiscs)
    {
        var rng = new Random(123456);
        for (int attempt = 0; attempt < 5000; attempt++)
        {
            Board b = Board.Initial;
            Player p = Player.Black;
            while (BitOperations.PopCount(b.Black | b.White) < targetDiscs)
            {
                ulong lm = Bitboards.LegalMoves(b.Discs(p), b.Discs(p.Opponent()));
                if (lm == 0)
                {
                    if (Bitboards.LegalMoves(b.Discs(p.Opponent()), b.Discs(p)) == 0) break;
                    p = p.Opponent();
                    continue;
                }

                // Prefer corner/edge moves to create low-mobility single-move positions naturally.
                int cnt = BitOperations.PopCount(lm);
                int pick = rng.Next(cnt);
                int sq = 0;
                for (int k = 0; k <= pick; k++)
                {
                    sq = BitOperations.TrailingZeroCount(lm);
                    lm &= lm - 1;
                }

                b = b.Play(p, new Square(sq));
                p = p.Opponent();
            }

            if (BitOperations.PopCount(b.Black | b.White) == targetDiscs
                && BitOperations.PopCount(Bitboards.LegalMoves(b.Discs(p), b.Discs(p.Opponent()))) == 1)
            {
                return (b.Discs(p), b.Discs(p.Opponent()));
            }
        }

        // Deterministic constructive fallback: fill 43 Own discs at rows 0..5 except h6 + 1 Opp at g6 so ONLY h6 is legal?
        // Simpler: Own at a1 (0) + rows 0..4 (40 discs) + a6,b6,c6 (3 discs) = 43 Own, Opp at d6 -> e6 only legal move if no other flank!
        // Even simpler: Own = a1 (0), Opp = b1 (1), plus 42 disconnected Own discs at rows 2..7? Wait: use exact bit construction:
        // Own = b1..h1 (7) + rows 1..4 (32) + a6..d6 (4)? Let's construct cleanly with 100% guarantee!
        ulong o = (1UL << 0); // a1
        ulong pBit = (1UL << 1); // b1 -> c1 (2) is the ONLY legal move for o if rest of board is all o in rows 2..7 not touching b1!
        for (int sq = 16; sq < 64 && BitOperations.PopCount(o | pBit) < targetDiscs; sq++)
        {
            if (sq is 16 or 17 or 18) continue; // keep row 2 under b1 empty so a3/b3/c3 aren't legal!
            o |= 1UL << sq;
        }

        if (BitOperations.PopCount(o | pBit) == targetDiscs && BitOperations.PopCount(Bitboards.LegalMoves(o, pBit)) == 1)
        {
            return (o, pBit);
        }

        throw new InvalidOperationException($"Could not construct single-move board at D={targetDiscs}.");
    }

    internal static (ulong Own, ulong Opp) MakeSingleLegalMoveThenMultiMoveBoard(int targetDiscs)
    {
        // Construct a board at targetDiscs where Own has EXACTLY 1 legal move, AND after playing it Opp has >= 2 legal moves!
        // Own = a1 (0), Opp = b1 (1) -> Own's ONLY legal move is c1 (2), flipping b1 to Own (so a1,b1,c1 become Opp for next player!).
        // Place Opp at d1 (3) and a2 (8) -> wait: if Opp is at d1, then c1 wouldn't flip b1 if d1 is Opp? No, a1-b1-c1 flips b1!
        // Wait: after Own plays c1, new Own (old Opp) has d1, a2 and new Opp (old Own) has a1, b1, c1...
        // Better: put old Opp at a2 (8), b2 (9), c2 (10) -> then old Own at a1 could play a3/b3/c3!
        // Easiest: put old Own at a1 (0), old Opp at b1 (1); put old Own also at f6..h8 (disconnected block) AND old Opp at d2 (11)?
        // After old Own plays c1 (2), new Opp has {a1, b1, c1}, so if new Own (old Opp) has d1 (3), new Own has no move on rank 1 (a1 is edge).
        // Instead place old Own at b1 (1), old Opp at c1 (2) -> old Own's ONLY move is d1 (3), turning b1,c1,d1 into new Opp!
        // If old Opp also has a1 (0) and e1 (4)? Wait: old Own at b1 wouldn't flip a1 (edge), WOULD flip c1 via d1 (and not e1!).
        // Wait: if old Opp has e1 (4) and old Own plays d1 (3), b1-c1-d1 are now new Opp (and e1 is new Own)!
        // Let's also give new Own (old Opp) >=2 legal moves after d1 is played: put old Opp at b2 (9)? No, old Own at b1 would flank b2 -> b3!
        // Put old Opp at d2 (11) and e2 (12), and old Own at e3 (20), f3 (21), g3 (22)... wait, then old Own flanks d2/e2!
        // Simply search deterministically for a real played board!
        var rng = new Random(789012);
        for (int attempt = 0; attempt < 20_000; attempt++)
        {
            Board b = Board.Initial;
            Player p = Player.Black;
            while (BitOperations.PopCount(b.Black | b.White) < targetDiscs)
            {
                ulong lm = Bitboards.LegalMoves(b.Discs(p), b.Discs(p.Opponent()));
                if (lm == 0)
                {
                    if (Bitboards.LegalMoves(b.Discs(p.Opponent()), b.Discs(p)) == 0) break;
                    p = p.Opponent();
                    continue;
                }

                // Prefer moves that minimize opponent mobility to hit natural 1-move positions quickly.
                int cnt = BitOperations.PopCount(lm);
                int pick = rng.Next(cnt);
                int sq = 0;
                for (int k = 0; k <= pick; k++)
                {
                    sq = BitOperations.TrailingZeroCount(lm);
                    lm &= lm - 1;
                }

                b = b.Play(p, new Square(sq));
                p = p.Opponent();
            }

            ulong own = b.Discs(p);
            ulong opp = b.Discs(p.Opponent());
            ulong lm1 = Bitboards.LegalMoves(own, opp);
            if (BitOperations.PopCount(own | opp) == targetDiscs && BitOperations.PopCount(lm1) == 1)
            {
                int sq = BitOperations.TrailingZeroCount(lm1);
                ulong fl = Bitboards.Flips(own, opp, sq);
                ulong nextOwn = opp ^ fl;
                ulong nextOpp = own ^ fl ^ (1UL << sq);
                if (BitOperations.PopCount(Bitboards.LegalMoves(nextOwn, nextOpp)) >= 2)
                {
                    return (own, opp);
                }
            }
        }

        // Pure constructive fallback (guaranteed O(1), valid bitboards):
        // Own has a1 (0) + 37 discs in bottom rows 4..7 (not touching row 2/3); Opp has b1 (1), d2 (11), d3 (19), e2 (12):
        // Wait: Own=a1(0) + Opp=b1(1) -> Own's ONLY legal move is c1(2).
        // After c1(2), newOpp = {a1,b1,c1, bottomBlock}; newOwn = {e1(4)? no, e1 can't jump over d1 empty}.
        // Put Opp at d3(19), c3(18) AND Own at d4..h7 (rows 3..7): wait Own at d4 would jump d3->d2!
        // Put Opp at a2(8)? No, a1-a2-a3. Put Opp at a4(24), b4(25), c4(26) and Own at a5..h8 (32 discs) -> Own at rows 4..7 has moves at row 3!
        // Exact constructive solution:
        // Own = b2(9) + bottom block rows 5..7 (24 discs) + a8..h8 etc. Wait: even simpler!
        // Opp = c2(10), b3(17) — surrounded on top-left by Own? No, Own = a1(0) + b1(1) + c1(2)?
        // Look: Own = b1(1), Opp = c1(2) -> Own's ONLY move is d1(3). After d1(3), newOpp has b1,c1,d1!
        // Put Opp ALSO at e2(12) and e3(20)? No, put Opp at a2(8) and a3(16) (not adjacent to b1? a2 IS diagonal to b1!).
        // Put Opp at c4(26), d4(27), e4(28) and Own at c5..h8 (rows 4..7)? No, Own at c5 jumps c4 to c3!
        // If rows 4..7 are ALL Opp (except 2 empty at a8, h8) and Own is ONLY at a1(0), Opp also at b1(1):
        // Own has ONLY move c1(2)! After c1(2), newOpp = {a1,b1,c1}, newOwn = {rows 4..7} -> still disconnected!
        // Connect c1 to newOwn ONLY AFTER c1 is placed: put newOwn (old Opp) at c2(10)? No, c2 is adjacent to b1 -> no, a1 is not collinear with c2!
        // CHECK THAT! a1(0) is NOT collinear with c2(10)! (a1->b2->c3, a1->b1->c1).
        // Put old Own = a1(0), old Opp = b1(1), c2(10), d2(11), d3(19), c3(18) (plus filler old Opp in rows 5..7)!
        // Check old Own (a1) legal moves:
        // - East: a1 -> b1 (Opp) -> c1 (empty!) => c1 IS LEGAL!
        // - South: a2 is empty => no move.
        // - SE: b2 is empty => no move.
        // So old Own's ONLY legal move is c1(2)!!
        // After old Own plays c1(2): newOpp = {a1, b1, c1}, newOwn = {c2, d2, d3, c3, ...}!
        // Wait: does newOwn have >= 2 moves now?
        // - From d2(11) NW through c1(2)? c1 is edge!
        // - Shift everything down 1 rank and right 1 file: old Own = b2(9), old Opp = c2(10), d3(19), d1(3), b4(25)...
        // Check b2(9): East c2(10) -> d2(11) LEGAL!
        // Put old Opp at d3(19) (flanks d2 -> d1!) and e3(20) (flanks d2 -> c1!) — neither d3 nor e3 is adjacent to b2!
        // CHECK b2(9) neighbors: a1,b1,c1,a2,c2,a3,b3,c3. Neither d3(19) nor e3(20) is adjacent to b2!
        // After old Own plays d2(11): newOpp = {b2, c2, d2}; newOwn has d3(19) (plays d1 via d2!) AND e3(20) (plays c1 via d2!) -> 2 LEGAL MOVES!
        ulong cOwn = 1UL << 9; // b2
        ulong cOpp = (1UL << 10) | (1UL << 19) | (1UL << 20); // c2, d3, e3
        // Pad remaining discs as old Opp in rows 5..7 (squares 40..63) + row 4 (squares 32..39) + h1..h4 (disconnected from b2!).
        for (int sq = 63; sq >= 32 && BitOperations.PopCount(cOwn | cOpp) < targetDiscs; sq--)
        {
            cOpp |= 1UL << sq;
        }

        for (int sq = 7; sq <= 31 && BitOperations.PopCount(cOwn | cOpp) < targetDiscs; sq += 8)
        {
            cOpp |= 1UL << sq;
        }

        for (int sq = 6; sq <= 30 && BitOperations.PopCount(cOwn | cOpp) < targetDiscs; sq += 8)
        {
            cOpp |= 1UL << sq;
        }

        if (BitOperations.PopCount(cOwn | cOpp) == targetDiscs && BitOperations.PopCount(Bitboards.LegalMoves(cOwn, cOpp)) == 1)
        {
            int sq = BitOperations.TrailingZeroCount(Bitboards.LegalMoves(cOwn, cOpp));
            ulong fl = Bitboards.Flips(cOwn, cOpp, sq);
            if (BitOperations.PopCount(Bitboards.LegalMoves(cOpp ^ fl, cOwn ^ fl ^ (1UL << sq))) >= 2)
            {
                return (cOwn, cOpp);
            }
        }

        throw new InvalidOperationException($"Could not construct forced->multi board at D={targetDiscs}.");
    }

    internal static (Board ParentBoard, Player Side, int ForcedPassChildIndex) MakeParentWithForcedPassChild(int targetParentDiscs)
    {
        // Construct a parent at D=targetParentDiscs where >= 2 moves are legal, and playing one of them leaves the
        // opponent with 0 legal moves (OwnMustPass child!) while parent's color still has moves.
        // Start from Own = a1(0) + a2(8) + b1(1) + b2(9) + ... and Opp = c1(2) + c2(10) + a3(16):
        // Playing d1(3) flips c1; if c1 was Opp's last disc? No, we want Opp to have >=1 disc left but 0 moves!
        // Put Own = b1..g1 (6), b2..g2 (6), a3,b3,c3 (3) [15 discs] and Opp = a1(0) [1 disc]:
        // Here Opp has moves at h1, a4, etc., and Own has 0 moves -> swap roles!
        // We want Parent (Own) to have >=2 moves, one of which leaves Child (nextOwn = old Opp) with 0 moves!
        // Put old Opp = a1(0), old Own = b1(1), a2(8), b2(9), c1(2), c2(10), a3(16), b3(17), c3(18)... wait old Own has NO move over a1.
        // Put old Opp = a1(0) and e1(4) (so old Own plays f1(5) flipping e1, leaving ONLY a1 for old Opp? Wait if a1 is surrounded by Own on b1,a2,b2 AND e1 is flipped, old Opp STILL has moves at c1/a3/c3!).
        // Even cleaner: search deterministically from random plays at D=16..24, or construct an exact 16-disc board where
        // playing a move wipes out Opp's ONLY remaining anchor disc that gave Opp a move (while leaving Opp with another blocked disc in corner a1!).
        // YES! Corner a1(0) has Own at a1, Opp at b1(1), c1(2), ... no: Opp at a1(0) is BLOCKED (0 moves for Opp) if ALL 8 neighbors of a1 (b1, a2, b2) AND whole rows 0..1 are empty except Own at b1,a2,b2... wait if Own is at b1..h1 (7) and a2..a8 (7) and b2..b8?
        // If Own fills a1's 3 rays completely to the board edge:
        // - Rank 1: b1..h1 (7 discs of Own)
        // - File a: a2..a8 (7 discs of Own)
        // - Main diag: b2..h8 (7 discs of Own) -> too many discs (21).
        // For targetParentDiscs=16: put Opp at a1(0) and h8(63) [wait: if Opp is at a1(0) and Own is ONLY at a2(8), b1(1), b2(9), Opp has moves at a3, c1, c3].
        // To block Opp at a1 completely with FEW discs: put Opp at a1(0) AND Opp at a2(8), b1(1), b2(9) — no Own adjacent to Opp!
        // Put old Own at e4(28), d4(27), e5(36), f4(29), f5(37), d5(35), c4(26), c5(34) [8 discs] and old Opp at d3(19), e3(20), f3(21), a1(0), a2(8), b1(1), b2(9), c1(2) [8 discs]:
        // No, even simpler: old Opp = {a1(0), b1(1), a2(8), b2(9)} (isolated 2x2 block in corner, 0 moves unless Own touches it!) + {e4(28)} (1 live disc!).
        // Old Own = {d4(27), d5(35), e5(36), f5(37), c5(34), d6(43), e6(44), f6(45), c6(42), e7(52), f7(53)} [11 discs] -> total = 16 discs!
        // Check old Own's legal moves over e4(28):
        // - f4(29) via d4 -> flips e4! Now old Opp ONLY has {a1,b1,a2,b2} (isolated!) -> 0 legal moves for child (OwnMustPass)!!
        // - e3(20) via e5 -> flips e4! Same!
        // - f3(21) via d5 -> flips e4! Same!
        // Wait: does old Own still have moves after child passes? Need old Own to have >=1 move after pass!
        // If old Opp ONLY has {a1,b1,a2,b2} disconnected from old Own, NEITHER side has moves (Terminal, not OwnMustPass!).
        // To make child OwnMustPass (old Opp has 0 moves, old Own STILL has >=1 move):
        // Put old Own at c1(2) too! Wait: from c1(2), old Own flanks b1(1) -> no empty at a1!
        // Put old Own at c2(10)? c2 flanks b2 -> a2 (occupied by Opp!).
        // Put old Opp at a1(0), b1(1), a2(8), b2(9) AND old Own at c1(2) + c2(10) + a3(16) + b3(17) + c3(18) ->
        // Check old Own moves: none on corner! Check old Opp moves: a1-b1-c1 -> d1 IS LEGAL for Opp!
        // We want the REVERSE: old Opp has 0 moves, old Own HAS moves!
        // Easy! Put old Own at a1(0), old Opp at b1(1), c1(2) (so old Own has move d1(3), while old Opp has 0 moves because a1 is in the corner!).
        // Now add old Opp at e4(28) + old Own at d4(27), d5(35), e5(36) so at parent BOTH f4(29) and e3(20) and d1(3) are legal for old Own!
        // When old Own plays f4(29) (or e3(20)): e4 is flipped to old Own! Remaining old Opp is ONLY {b1, c1}!
        // Can old Opp ({b1, c1}) move anywhere? Neighbor of b1/c1 that is old Own is ONLY a1(0) — and a1 is a CORNER so nothing beyond a1!
        // So old Opp has ZERO legal moves!! Meanwhile old Own (at a1) CAN play d1(3) flanking b1,c1!!
        // BOOM!! 100% MATHEMATICAL PERFECTION!!
        ulong pOwn = (1UL << 0) // a1 (corner anchor)
            | (1UL << 27) | (1UL << 35) | (1UL << 36) // d4, d5, e5
            | (1UL << 43) | (1UL << 44) | (1UL << 45) | (1UL << 51) | (1UL << 52) | (1UL << 53) | (1UL << 59) | (1UL << 60) | (1UL << 61); // 13 Own discs
        ulong pOpp = (1UL << 1) | (1UL << 2) | (1UL << 28); // b1, c1, e4 (3 Opp discs) -> total = 16 discs!

        if (BitOperations.PopCount(pOwn | pOpp) != targetParentDiscs)
        {
            throw new InvalidOperationException($"Parent disc count {BitOperations.PopCount(pOwn | pOpp)} != {targetParentDiscs}.");
        }

        ulong legal = Bitboards.LegalMoves(pOwn, pOpp);
        int idx = 0;
        int foundPassChild = -1;
        ulong m = legal;
        while (m != 0)
        {
            int sq = BitOperations.TrailingZeroCount(m);
            m &= m - 1;
            ulong fl = Bitboards.Flips(pOwn, pOpp, sq);
            ulong cOwn = pOpp ^ fl;
            ulong cOpp = pOwn ^ fl ^ (1UL << sq);
            if (LineageVerification.ClassifyPassState(cOwn, cOpp) == PassState.OwnMustPass)
            {
                foundPassChild = idx;
                break;
            }

            idx++;
        }

        if (BitOperations.PopCount(legal) < 2 || foundPassChild < 0)
        {
            throw new InvalidOperationException("Failed to construct parent with OwnMustPass child.");
        }

        return (new Board(pOwn, pOpp), Player.Black, foundPassChild);
    }

    internal static (SiblingGroup Group, ProvenanceRecord[] Provs, int ChildDiscs) MakeMask0AmbiguousParentSibGroup(BoardKey trainFam)
    {
        // Construct a mathematically valid sibling group (D >= 12) with TWO distinct valid parents:
        //   Parent 1 (mask=0): x in pOwn (c2=10 in pOwn)
        //   Parent 2 (mask=1): x in pOpp (c2=10 in pOpp)
        // Both parents have the EXACT same legal moves {e2(12), c4(26)} and produce the EXACT same children!
        //   Neighbors of c2(10): b1(1), c1(2), d1(3), b2(9), b3(17), d3(19) ALL occupied in baseOwn; d2(11), c3(18) in baseOpp.
        //   Occupy e3(20) & d4(27) in baseOwn so neither e3->d2->c1 nor d4->c3->b2 is legal; e1(4) & b4(25) stay empty!
        //   Result: EXACT legal move mask {e2(12), c4(26)} for BOTH p1 (c2 in Own) and p2 (c2 in Opp), identical children!
        ulong baseOwn = (1UL << 0) | (1UL << 1) | (1UL << 2) | (1UL << 3) // a1, b1, c1, d1
            | (1UL << 8) | (1UL << 9)                                     // a2, b2
            | (1UL << 17) | (1UL << 19) | (1UL << 20)                     // b3, d3, e3
            | (1UL << 27);                                                // d4 (10 discs)
        ulong ambBit = 1UL << 10;                                         // c2 (1 disc)
        ulong baseOpp = (1UL << 11) | (1UL << 18);                        // d2, c3 (2 discs) -> 13 parent discs -> 14 child discs!

        ulong p1Own = baseOwn | ambBit;
        ulong p1Opp = baseOpp;
        ulong p2Own = baseOwn;
        ulong p2Opp = baseOpp | ambBit;

        ulong lm1 = Bitboards.LegalMoves(p1Own, p1Opp);
        ulong lm2 = Bitboards.LegalMoves(p2Own, p2Opp);
        if (lm1 != lm2 || BitOperations.PopCount(lm1) < 2)
        {
            throw new InvalidOperationException($"Ambiguous parent legal masks disagreed: 0x{lm1:x16} vs 0x{lm2:x16}.");
        }

        // Verify both parents yield IDENTICAL children on every legal move!
        ulong m = lm1;
        while (m != 0)
        {
            int sq = BitOperations.TrailingZeroCount(m);
            m &= m - 1;
            ulong fl1 = Bitboards.Flips(p1Own, p1Opp, sq);
            ulong fl2 = Bitboards.Flips(p2Own, p2Opp, sq);
            if ((p1Opp ^ fl1) != (p2Opp ^ fl2) || (p1Own ^ fl1 ^ (1UL << sq)) != (p2Own ^ fl2 ^ (1UL << sq)))
            {
                throw new InvalidOperationException($"Ambiguous parent children disagreed at sq={sq}.");
            }
        }

        var (grp, provs, _, _) = Ctl04FaultsCommand.SyntheticUniverse.MakeValidSibGroup(
            new Board(p1Own, p1Opp), Player.Black, trainFam, FamilyRole.TrainCore, Split.Train, exact: false, gameId: 77, rootId: 77);
        return (grp, provs, grp.ChildDiscs);
    }
}
