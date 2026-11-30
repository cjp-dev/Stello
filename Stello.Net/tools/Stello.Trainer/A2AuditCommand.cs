using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using Stello.BookTool;
using Stello.Engine;
using Stello.Engine.Evaluation;

namespace Stello.Trainer;

/// <summary>
/// Track A2 fast offline diagnostics:
/// - <c>audit-mob2d</c>: regularized 2D mobility residual + cheap leaf scalar features (Item 2A / 2C)
/// - <c>audit-shapes</c>: egaroucid16 shape inventory, compressed byte cost, and leave-one-shape-out ablation (Item 2C)
/// - <c>audit-2b</c>: rare/medium/common &amp; odd/even/early bucket evaluation for Item 2B shrinkage candidates.
/// </summary>
internal static class A2AuditCommand
{
    public const int MobBins = 16;
    private static readonly double[] Mob2dLambdas = [50.0, 200.0, 500.0, 2000.0];

    /// <summary>Maps raw legal mobility count (<c>0..64</c>) monotonically to <c>0..15</c>.</summary>
    public static int CoarseMobBin(int mobility) => EvalWeights.CoarseMobBin(mobility);

    public static int PotentialMobility(ulong opponentDiscs, ulong emptySquares)
    {
        const ulong notA = 0xFEFE_FEFE_FEFE_FEFEUL;
        const ulong notH = 0x7F7F_7F7F_7F7F_7F7FUL;
        ulong adj = ((opponentDiscs & notH) << 1)
                  | ((opponentDiscs & notA) >> 1)
                  | (opponentDiscs << 8)
                  | (opponentDiscs >> 8)
                  | ((opponentDiscs & notH) << 9)
                  | ((opponentDiscs & notA) << 7)
                  | ((opponentDiscs & notH) >> 7)
                  | ((opponentDiscs & notA) >> 9);
        return BitOperations.PopCount(adj & emptySquares);
    }

    public static int RunMob2d(Options options)
    {
        options.Allow("model", "data", "extra-data", "extra-prefix", "extra-weight", "max-per-discs", "regret-sib", "mid-exact", "workers", "out");
        string repo = TrainerProgram.RepositoryFolder();
        string modelPath = options.Text("model") ?? Path.Combine(repo, "Stello.Net", "Book", "stello-eval.bin");
        string dataDir = options.Text("data") ?? Path.Combine(repo, "Training data", "stello-bin-v6");
        string extraDir = options.Text("extra-data") ?? Path.Combine(repo, "Training data", "stello-a1-v6");
        string[] extraPrefixes = (options.Text("extra-prefix") ?? "new,self,sib").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        double extraWeight = double.Parse(options.Text("extra-weight") ?? "3.0", CultureInfo.InvariantCulture);
        int maxPerDiscs = options.Number("max-per-discs", 2_000_000, 1000, 50_000_000);
        string sibPath = options.Text("regret-sib") ?? Path.Combine(repo, "Training data", "stello-a1-v6", "test-regret-v6.sib");
        string midExactPath = options.Text("mid-exact") ?? Path.Combine(repo, "Stello.Net", "tools", "Stello.Benchmark", "Data", "midgame-exact.txt");
        int workers = options.Number("workers", Environment.ProcessorCount, 1, 256);
        string outPath = options.Text("out") ?? Path.Combine(repo, "Plans", "benchmark-results", "a2_audit_mob2d.md");

        EvalWeights weights = EvalWeights.Load(modelPath);
        int stages = weights.Stages;
        int minD = TrainingData.MinDiscs;
        int maxD = 58;
        var clock = Stopwatch.StartNew();

        Console.WriteLine($"audit-mob2d: {Path.GetFileName(modelPath)}, data={dataDir}, extra={extraDir} ({string.Join(',', extraPrefixes)} @ {extraWeight}), max/d={maxPerDiscs:N0}, {workers} workers.");

        // 1. Accumulate residuals r = target - predA1 on Split.Train across stages and scalar cheap-feature bins.
        var sumR2d = new double[stages * MobBins * MobBins];
        var sumW2d = new double[stages * MobBins * MobBins];
        var sumRDisc = new double[65];
        var sumWDisc = new double[65];
        const int PotSlots = 36;
        var sumRPotOwn = new double[stages * PotSlots];
        var sumWPotOwn = new double[stages * PotSlots];
        var sumRPotOpp = new double[stages * PotSlots];
        var sumWPotOpp = new double[stages * PotSlots];

        var lockObj = new object();
        Parallel.For(minD, maxD + 1, new ParallelOptions { MaxDegreeOfParallelism = workers }, d =>
        {
            var rows = new List<TrainCommand.ScalarRow>();
            foreach (Sample s in TrainingData.Load(dataDir, Split.Train, d, maxPerDiscs))
            {
                rows.Add(new TrainCommand.ScalarRow(s.Own, s.Opponent, s.Score, 1.0f));
            }

            if (Directory.Exists(extraDir))
            {
                TrainCommand.AppendLabeledRows(rows, extraDir, extraPrefixes, Split.Train, d, maxPerDiscs, (float)extraWeight);
            }

            if (rows.Count == 0)
            {
                return;
            }

            int stage = weights.StageOf(d);
            double invUnits = 1.0 / weights.UnitsPerDisc;
            var lSumR2d = new double[MobBins * MobBins];
            var lSumW2d = new double[MobBins * MobBins];
            var lSumRDisc = new double[65];
            var lSumWDisc = new double[65];
            var lSumRPotOwn = new double[PotSlots];
            var lSumWPotOwn = new double[PotSlots];
            var lSumRPotOpp = new double[PotSlots];
            var lSumWPotOpp = new double[PotSlots];

            foreach (TrainCommand.ScalarRow row in rows)
            {
                double pred = weights.Evaluate(row.Own, row.Opponent) * invUnits;
                double res = (row.Score - pred) * row.Weight;
                int om = BitOperations.PopCount(Bitboards.LegalMoves(row.Own, row.Opponent));
                int pm = BitOperations.PopCount(Bitboards.LegalMoves(row.Opponent, row.Own));
                int cell = CoarseMobBin(om) * MobBins + CoarseMobBin(pm);
                lSumR2d[cell] += res;
                lSumW2d[cell] += row.Weight;

                int ownDiscs = BitOperations.PopCount(row.Own);
                lSumRDisc[ownDiscs] += res;
                lSumWDisc[ownDiscs] += row.Weight;

                ulong empty = ~(row.Own | row.Opponent);
                int potOwn = Math.Min(PotSlots - 1, PotentialMobility(row.Opponent, empty));
                int potOpp = Math.Min(PotSlots - 1, PotentialMobility(row.Own, empty));
                lSumRPotOwn[potOwn] += res;
                lSumWPotOwn[potOwn] += row.Weight;
                lSumRPotOpp[potOpp] += res;
                lSumWPotOpp[potOpp] += row.Weight;
            }

            lock (lockObj)
            {
                int base2d = stage * MobBins * MobBins;
                for (int i = 0; i < MobBins * MobBins; i++)
                {
                    sumR2d[base2d + i] += lSumR2d[i];
                    sumW2d[base2d + i] += lSumW2d[i];
                }

                for (int i = 0; i < 65; i++)
                {
                    sumRDisc[i] += lSumRDisc[i];
                    sumWDisc[i] += lSumWDisc[i];
                }

                int basePot = stage * PotSlots;
                for (int i = 0; i < PotSlots; i++)
                {
                    sumRPotOwn[basePot + i] += lSumRPotOwn[i];
                    sumWPotOwn[basePot + i] += lSumWPotOwn[i];
                    sumRPotOpp[basePot + i] += lSumRPotOpp[i];
                    sumWPotOpp[basePot + i] += lSumWPotOpp[i];
                }
            }
        });

        // 2. Load Split.Validation to choose L2 lambda in {50, 200, 500, 2000}.
        var valSamples = LoadRelabeledOrSplit(extraDir, dataDir, Split.Validation, minD, maxD, 10_000);
        EvalCache[] valCache = PrecomputeEvalCache(valSamples, weights, workers);

        double bestLambda = Mob2dLambdas[0];
        double bestValRmse = double.MaxValue;
        var valSb = new StringBuilder();
        foreach (double lam in Mob2dLambdas)
        {
            double[] resTable = Fit2dTable(sumR2d, sumW2d, lam);
            (double vMae, double vRmse) = ScoreStaticWith2d(valCache, resTable);
            valSb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"| `{lam:0}` | {vMae:0.0000} | {vRmse:0.0000} |"));
            if (vRmse < bestValRmse)
            {
                bestValRmse = vRmse;
                bestLambda = lam;
            }
        }

        double[] bestRes2d = Fit2dTable(sumR2d, sumW2d, bestLambda);

        // Fit cheap leaf scalar features sequentially as marginal residual after bestRes2d (or directly on shrunk residuals from Split.Train test).
        // To avoid over-counting the 2D term on pot_mob / disc_count, evaluate residual subtraction after removing 2D residual on Split.Train relabeled!
        var discCountBonus = new double[65];
        for (int i = 0; i < 65; i++)
        {
            discCountBonus[i] = sumRDisc[i] / (sumWDisc[i] + bestLambda);
        }

        // Fit potMob & discCount ON TOP OF bestRes2d cleanly using relabeled Split.Train (or full sum minus 2D expectation via validation/train pass):
        var resAfter2dDiscR = new double[65];
        var resAfter2dDiscW = new double[65];
        var resAfter2dPotOwnR = new double[stages * PotSlots];
        var resAfter2dPotOwnW = new double[stages * PotSlots];
        var resAfter2dPotOppR = new double[stages * PotSlots];
        var resAfter2dPotOppW = new double[stages * PotSlots];
        for (int d = minD; d <= maxD; d++)
        {
            string labPath = LabeledData.LabPath(extraDir, "new", Split.Train, d);
            if (!File.Exists(labPath)) continue;
            int stage = weights.StageOf(d);
            int base2d = stage * MobBins * MobBins;
            int basePot = stage * PotSlots;
            foreach (LabeledSample s in LabeledData.ReadSamples(labPath, 50_000))
            {
                double pred = weights.Evaluate(s.Own, s.Opponent) / (double)weights.UnitsPerDisc;
                int om = BitOperations.PopCount(Bitboards.LegalMoves(s.Own, s.Opponent));
                int pm = BitOperations.PopCount(Bitboards.LegalMoves(s.Opponent, s.Own));
                pred += bestRes2d[base2d + CoarseMobBin(om) * MobBins + CoarseMobBin(pm)];
                double r = s.ScoreDiscs - pred;
                int ownDiscs = BitOperations.PopCount(s.Own);
                resAfter2dDiscR[ownDiscs] += r;
                resAfter2dDiscW[ownDiscs] += 1.0;
                ulong empty = ~(s.Own | s.Opponent);
                int po = Math.Min(PotSlots - 1, PotentialMobility(s.Opponent, empty));
                int pp = Math.Min(PotSlots - 1, PotentialMobility(s.Own, empty));
                resAfter2dPotOwnR[basePot + po] += r;
                resAfter2dPotOwnW[basePot + po] += 1.0;
                resAfter2dPotOppR[basePot + pp] += r;
                resAfter2dPotOppW[basePot + pp] += 1.0;
            }
        }

        for (int i = 0; i < 65; i++)
        {
            discCountBonus[i] = resAfter2dDiscR[i] / (resAfter2dDiscW[i] + 500.0);
        }

        var potOwnBonus = new double[stages * PotSlots];
        var potOppBonus = new double[stages * PotSlots];
        for (int i = 0; i < potOwnBonus.Length; i++)
        {
            potOwnBonus[i] = resAfter2dPotOwnR[i] / (resAfter2dPotOwnW[i] + 500.0);
            potOppBonus[i] = resAfter2dPotOppR[i] / (resAfter2dPotOppW[i] + 500.0);
        }

        // 3. Check max |own[om] + opp[pm] + res2d| in 1/16 disc units across all 60 * 48 * 48 entries.
        int maxAbsCombined16 = 0;
        double maxAbsRes2dDiscs = 0;
        for (int s = 0; s < stages; s++)
        {
            ReadOnlySpan<short> mob = weights.StageMobilityWeights(s);
            for (int om = 0; om < EvalWeights.MobilitySlotsPerSide; om++)
            {
                for (int pm = 0; pm < EvalWeights.MobilitySlotsPerSide; pm++)
                {
                    double res = bestRes2d[(s * MobBins + CoarseMobBin(om)) * MobBins + CoarseMobBin(pm)];
                    maxAbsRes2dDiscs = Math.Max(maxAbsRes2dDiscs, Math.Abs(res));
                    int delta16 = (int)Math.Round(res * weights.UnitsPerDisc, MidpointRounding.AwayFromZero);
                    int combined = mob[om] + mob[EvalWeights.MobilitySlotsPerSide + pm] + delta16;
                    maxAbsCombined16 = Math.Max(maxAbsCombined16, Math.Abs(combined));
                }
            }
        }

        // 4. Evaluate on untouched Split.Test relabeled positions (231,671) across overall & low-mobility subsets.
        var testSamples = LoadLabeledRange(extraDir, "new", Split.Test, minD, maxD, 5_000);
        EvalCache[] testCache = PrecomputeEvalCache(testSamples, weights, workers);

        var testStats = new StringBuilder();
        void AddStaticRow(string subset, Func<EvalCache, bool> filter)
        {
            int n = 0;
            double ae0 = 0, se0 = 0, ae2d = 0, se2d = 0, aeDc = 0, seDc = 0, aePot = 0, sePot = 0;
            foreach (EvalCache c in testCache)
            {
                if (!filter(c)) continue;
                n++;
                double y = c.Target;
                double p0 = c.BasePred;
                double r2d = bestRes2d[(c.Stage * MobBins + c.OmBin) * MobBins + c.PmBin];
                double p2d = p0 + r2d;
                double pDc = p2d + discCountBonus[c.OwnDiscs];
                double pPot = p2d + potOwnBonus[c.Stage * PotSlots + c.PotOwn] + potOppBonus[c.Stage * PotSlots + c.PotOpp];
                ae0 += Math.Abs(Math.Clamp(p0, -64, 64) - y);
                se0 += (Math.Clamp(p0, -64, 64) - y) * (Math.Clamp(p0, -64, 64) - y);
                ae2d += Math.Abs(Math.Clamp(p2d, -64, 64) - y);
                se2d += (Math.Clamp(p2d, -64, 64) - y) * (Math.Clamp(p2d, -64, 64) - y);
                aeDc += Math.Abs(Math.Clamp(pDc, -64, 64) - y);
                seDc += (Math.Clamp(pDc, -64, 64) - y) * (Math.Clamp(pDc, -64, 64) - y);
                aePot += Math.Abs(Math.Clamp(pPot, -64, 64) - y);
                sePot += (Math.Clamp(pPot, -64, 64) - y) * (Math.Clamp(pPot, -64, 64) - y);
            }

            if (n == 0) return;
            testStats.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"| {subset} | {n:N0} | {ae0 / n:0.0000} ({Math.Sqrt(se0 / n):0.0000}) | {ae2d / n:0.0000} ({Math.Sqrt(se2d / n):0.0000}) | {(ae2d - ae0) / n:+0.0000;-0.0000;0.0000} | {aeDc / n:0.0000} | {aePot / n:0.0000} |"));
        }

        AddStaticRow("All `Split.Test`", _ => true);
        AddStaticRow("Forced pass (`om == 0 \\|\\| pm == 0`)", c => c.Om == 0 || c.Pm == 0);
        AddStaticRow("Both low (`om <= 4 && pm <= 4`)", c => c.Om <= 4 && c.Pm <= 4);
        AddStaticRow("Either low (`om <= 4 \\|\\| pm <= 4`)", c => c.Om <= 4 || c.Pm <= 4);
        AddStaticRow("Midgame close (`om >= 5 && pm >= 5`)", c => c.Om >= 5 && c.Pm >= 5);

        // 5. Evaluate 1-ply regret (d=0) on test-regret-v6.sib & midgame-exact.txt, overall and on low-mobility child roots.
        var regretSb = new StringBuilder();
        void AddRegret(string suiteName, List<SiblingGroup> groups)
        {
            if (groups.Count == 0) return;
            RegretMetrics baseAll = EvalRegret1Ply(groups, weights, null, null, null, _ => true);
            RegretMetrics mob2dAll = EvalRegret1Ply(groups, weights, bestRes2d, null, null, _ => true);
            RegretMetrics dcAll = EvalRegret1Ply(groups, weights, bestRes2d, discCountBonus, null, _ => true);
            RegretMetrics potAll = EvalRegret1Ply(groups, weights, bestRes2d, null, (potOwnBonus, potOppBonus, PotSlots), _ => true);

            bool HasLowMobChild(SiblingGroup g) => g.Children.Any(c =>
            {
                int om = BitOperations.PopCount(Bitboards.LegalMoves(c.Own, c.Opponent));
                int pm = BitOperations.PopCount(Bitboards.LegalMoves(c.Opponent, c.Own));
                return om <= 4 || pm <= 4;
            });

            RegretMetrics baseLow = EvalRegret1Ply(groups, weights, null, null, null, HasLowMobChild);
            RegretMetrics mob2dLow = EvalRegret1Ply(groups, weights, bestRes2d, null, null, HasLowMobChild);

            regretSb.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"| {suiteName} (All, {baseAll.Roots:N0}) | {baseAll.Regret:0.000} ({baseAll.BestPct:0.00} %, {baseAll.RankAcc:0.00} %) | {mob2dAll.Regret:0.000} ({mob2dAll.BestPct:0.00} %, {mob2dAll.RankAcc:0.00} %) | {mob2dAll.Regret - baseAll.Regret:+0.000;-0.000;0.000} | {dcAll.Regret:0.000} | {potAll.Regret:0.000} |"));
            if (baseLow.Roots > 0)
            {
                regretSb.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"| {suiteName} (`min(om,pm)<=4`, {baseLow.Roots:N0}) | {baseLow.Regret:0.000} ({baseLow.BestPct:0.00} %, {baseLow.RankAcc:0.00} %) | {mob2dLow.Regret:0.000} ({mob2dLow.BestPct:0.00} %, {mob2dLow.RankAcc:0.00} %) | {mob2dLow.Regret - baseLow.Regret:+0.000;-0.000;0.000} | — | — |"));
            }
        }

        if (File.Exists(sibPath))
        {
            AddRegret("Split.Test", SiblingGroup.ReadAll(sibPath, 10_000));
        }

        if (File.Exists(midExactPath))
        {
            AddRegret("midgame-exact", RegretCommand.LoadMidgameExactAsSiblings(midExactPath));
        }

        var md = new StringBuilder();
        md.AppendLine($"### Track A2 Audit — Joint 2D Mobility & Cheap Leaf Features ({DateTime.Now:yyyy-MM-dd HH:mm})");
        md.AppendLine();
        md.AppendLine($"Control model: `{Path.GetFileName(modelPath)}` (`{weights.Set.Name}`, `u={weights.UnitsPerDisc}`).");
        md.AppendLine($"Selected 2D shrinkage on `Split.Validation` (`{valCache.Length:N0}` pos): **`lambda = {bestLambda:0}`**. Max `|res2d|` = `{maxAbsRes2dDiscs:0.000}` discs; max `|own[om] + opp[pm] + res2d|` = **`{maxAbsCombined16:N0}`** / `32,767` (`int16` safe = `{(maxAbsCombined16 <= short.MaxValue ? "YES" : "NO")}`).");
        md.AppendLine();
        md.AppendLine("#### Validation Shrinkage Sweep (`Split.Validation`)");
        md.AppendLine("| `lambda` | Val MAE | Val RMSE |");
        md.AppendLine("|---:|---:|---:|");
        md.Append(valSb);
        md.AppendLine();
        md.AppendLine("#### Held-Out Static Calibration (`Split.Test` relabeled)");
        md.AppendLine("| Subset | N | `A1` MAE (RMSE) | `A1 + 2D-mob` MAE (RMSE) | `Δ MAE (2D − A1)` | `+disc_count` MAE | `+pot_mob` MAE |");
        md.AppendLine("|---|---:|---:|---:|---:|---:|---:|");
        md.Append(testStats);
        md.AppendLine();
        md.AppendLine("#### Held-Out 1-Ply Child Regret (`d = 0`, `Best %`, `Rank acc`)");
        md.AppendLine("| Suite | `A1` Regret (Best %, Rank) | `A1 + 2D-mob` Regret (Best %, Rank) | `Δ Regret` | `+disc_count` | `+pot_mob` |");
        md.AppendLine("|---|---:|---:|---:|---:|---:|");
        md.Append(regretSb);

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
        File.WriteAllText(outPath, md.ToString());
        Console.WriteLine(md.ToString());
        Console.WriteLine($"Saved to {outPath} ({clock.Elapsed:h\\:mm\\:ss}).");
        return 0;
    }

    public static int RunShapes(Options options)
    {
        options.Allow("model", "data", "extra-data", "extra-prefix", "extra-weight", "regret-sib", "max-per-discs", "workers", "out");
        string repo = TrainerProgram.RepositoryFolder();
        string modelPath = options.Text("model") ?? Path.Combine(repo, "Stello.Net", "Book", "stello-eval.bin");
        string dataDir = options.Text("data") ?? Path.Combine(repo, "Training data", "stello-bin-v6");
        string extraDir = options.Text("extra-data") ?? Path.Combine(repo, "Training data", "stello-a1-v6");
        string[] extraPrefixes = (options.Text("extra-prefix") ?? "new,self,sib").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        double extraWeight = double.Parse(options.Text("extra-weight") ?? "3.0", CultureInfo.InvariantCulture);
        string sibPath = options.Text("regret-sib") ?? Path.Combine(repo, "Training data", "stello-a1-v6", "test-regret-v6.sib");
        int maxPerDiscs = options.Number("max-per-discs", 500_000, 1000, 10_000_000);
        int workers = options.Number("workers", Environment.ProcessorCount, 1, 256);
        string outPath = options.Text("out") ?? Path.Combine(repo, "Plans", "benchmark-results", "a2_audit_shapes.md");

        EvalWeights weights = EvalWeights.Load(modelPath);
        PatternSet set = weights.Set;
        var shapes = set.Shapes;
        var clock = Stopwatch.StartNew();

        // 1. Static inventory: D4 slots, raw/folded sizes, weight RMS, compressed byte delta.
        long baseFileBytes = SerializeBytes(weights);
        int[] slotCounts = new int[shapes.Count];
        for (int f = 0; f < set.FeatureCount; f++)
        {
            PatternShape sh = set.ShapeOf(f);
            for (int s = 0; s < shapes.Count; s++)
            {
                if (ReferenceEquals(shapes[s], sh))
                {
                    slotCounts[s]++;
                    break;
                }
            }
        }

        double[] rmsPerShape = new double[shapes.Count];
        long[] byteDelta = new long[shapes.Count];
        double invU = 1.0 / weights.UnitsPerDisc;
        for (int s = 0; s < shapes.Count; s++)
        {
            int off = set.Offsets[s];
            int sz = shapes[s].Size;
            double sumSq = 0;
            long count = 0;
            var zeroed = new short[weights.Stages][];
            var mobCopy = new short[weights.Stages][];
            for (int st = 0; st < weights.Stages; st++)
            {
                short[] stW = weights.StageWeights(st).ToArray();
                for (int r = off; r < off + sz; r++)
                {
                    double w = stW[r] * invU;
                    sumSq += w * w;
                    count++;
                    stW[r] = 0;
                }

                zeroed[st] = stW;
                mobCopy[st] = weights.StageMobilityWeights(st).ToArray();
            }

            rmsPerShape[s] = Math.Sqrt(sumSq / Math.Max(1, count));
            var stageOf = Enumerable.Range(0, 65).Select(d => (byte)weights.StageOf(d)).ToArray();
            var alt = new EvalWeights(set, stageOf, weights.UnitsPerDisc, zeroed, weights.HasMobility ? mobCopy : null);
            byteDelta[s] = baseFileBytes - SerializeBytes(alt);
        }

        // 2. Retrained leave-one-shape-out ablation on 4 representative disc counts: d = 16, 26, 36, 46 (smooth=0).
        int[] auditDiscs = [16, 26, 36, 46];
        var folded = new FoldedIndex(set);
        int weightCount = folded.Count + EvalWeights.MobilityWeightsPerStage;
        var cfg = new TrainCommand.TrainConfig(
            dataDir, maxPerDiscs, 6, 58, 0, 1000, 0.15, 1.0, 15, workers, 16, 10, true,
            null, ["new"], extraDir, extraPrefixes, extraWeight, null, "new",
            null, "sib", 0.0, 1.0, null, true, false, false,
            "off", 0.0, 20.0, -1, 1.0);

        List<SiblingGroup> allSib = File.Exists(sibPath) ? SiblingGroup.ReadAll(sibPath, 10_000) : [];
        var regretByDisc = new List<SiblingGroup>[auditDiscs.Length];
        var testRelabByDisc = new List<LabeledSample>[auditDiscs.Length];
        var trainEnc = new TrainCommand.Encoded[auditDiscs.Length];
        var valEnc = new TrainCommand.Encoded[auditDiscs.Length];
        for (int k = 0; k < auditDiscs.Length; k++)
        {
            int d = auditDiscs[k];
            trainEnc[k] = TrainCommand.LoadTrainEncoded(folded, [d], cfg);
            valEnc[k] = TrainCommand.LoadValidationEncoded(folded, [d], cfg);
            string testPath = LabeledData.LabPath(extraDir, "new", Split.Test, d);
            testRelabByDisc[k] = File.Exists(testPath) ? LabeledData.ReadSamples(testPath, 10_000).ToList() : [];
            regretByDisc[k] = allSib.Where(g => g.ChildDiscs == d).ToList();
        }

        // Baseline (drop = -1), then drop = 0..15.
        int totalFeatures = set.FeatureCount + 2;
        var featureShapeIndex = new int[totalFeatures];
        for (int f = 0; f < set.FeatureCount; f++)
        {
            PatternShape sh = set.ShapeOf(f);
            for (int s = 0; s < shapes.Count; s++)
            {
                if (ReferenceEquals(shapes[s], sh))
                {
                    featureShapeIndex[f] = s;
                    break;
                }
            }
        }
        featureShapeIndex[set.FeatureCount] = -1;
        featureShapeIndex[set.FeatureCount + 1] = -1;

        var errs = new double[workers * 2];
        double EvaluateStaticTest(double[]?[] stageW, bool[]? mask)
        {
            double absSum = 0;
            int cnt = 0;
            Span<int> raw = stackalloc int[set.FeatureCount];
            for (int k = 0; k < auditDiscs.Length; k++)
            {
                double[] w = stageW[k]!;
                foreach (LabeledSample s in testRelabByDisc[k])
                {
                    set.Indices(s.Own, s.Opponent, raw);
                    double pred = 0;
                    for (int f = 0; f < set.FeatureCount; f++)
                    {
                        if (mask is not null && mask[f]) continue;
                        pred += w[folded.Of(raw[f])];
                    }

                    int om = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(s.Own, s.Opponent)));
                    int pm = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(s.Opponent, s.Own)));
                    pred += w[folded.Count + om] + w[folded.Count + EvalWeights.MobilitySlotsPerSide + pm];
                    absSum += Math.Abs(Math.Clamp(pred, -64, 64) - s.ScoreDiscs);
                    cnt++;
                }
            }

            return cnt > 0 ? absSum / cnt : 0;
        }

        double EvaluateSubsetRegret(double[]?[] stageW, bool[]? mask)
        {
            double sumLoss = 0;
            int totalRoots = 0;
            Span<int> raw = stackalloc int[set.FeatureCount];
            for (int k = 0; k < auditDiscs.Length; k++)
            {
                double[] w = stageW[k]!;
                foreach (SiblingGroup g in regretByDisc[k])
                {
                    int bestT = g.Children.Max(c => -c.ScoreCenti);
                    int bestIdx = 0;
                    double bestP = double.NegativeInfinity;
                    for (int j = 0; j < g.Children.Length; j++)
                    {
                        LabeledSample c = g.Children[j];
                        set.Indices(c.Own, c.Opponent, raw);
                        double pred = 0;
                        for (int f = 0; f < set.FeatureCount; f++)
                        {
                            if (mask is not null && mask[f]) continue;
                            pred += w[folded.Of(raw[f])];
                        }

                        int om = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(c.Own, c.Opponent)));
                        int pm = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(c.Opponent, c.Own)));
                        pred += w[folded.Count + om] + w[folded.Count + EvalWeights.MobilitySlotsPerSide + pm];
                        double parentView = -pred;
                        if (parentView > bestP)
                        {
                            bestP = parentView;
                            bestIdx = j;
                        }
                    }

                    sumLoss += (bestT - (-g.Children[bestIdx].ScoreCenti)) / 100.0;
                    totalRoots++;
                }
            }

            return totalRoots > 0 ? sumLoss / totalRoots : 0;
        }

        (double ValRmse, double TestMae, double Regret) RunConfig(int dropShape)
        {
            bool[]? mask = null;
            if (dropShape >= 0)
            {
                mask = new bool[totalFeatures];
                for (int f = 0; f < totalFeatures; f++)
                {
                    mask[f] = featureShapeIndex[f] == dropShape;
                }
            }

            var stageW = new double[]?[auditDiscs.Length];
            double sqSum = 0;
            long valN = 0;
            for (int k = 0; k < auditDiscs.Length; k++)
            {
                (double[] w, _, _, TrainCommand.Fit fit) = TrainCommand.Fit1(
                    weightCount, trainEnc[k], valEnc[k], null, cfg, null, null, mask);
                stageW[k] = w;
                sqSum += fit.ValidationMse * valEnc[k].Count;
                valN += valEnc[k].Count;
            }

            double valRmse = Math.Sqrt(sqSum / Math.Max(1, valN));
            double testMae = EvaluateStaticTest(stageW, mask);
            double regret = EvaluateSubsetRegret(stageW, mask);
            return (valRmse, testMae, regret);
        }

        Console.WriteLine("Running full-16 baseline across d={16,26,36,46}...");
        (double ValRmse, double TestMae, double Regret) baseline = RunConfig(-1);

        var rowsOut = new List<(int Idx, double ValDelta, double TestMaeDelta, double RegretDelta)>();
        for (int s = 0; s < shapes.Count; s++)
        {
            Console.WriteLine($"  Leaving out shape {s + 1}/16: {shapes[s].Name}...");
            (double vRmse, double tMae, double reg) = RunConfig(s);
            rowsOut.Add((s, vRmse - baseline.ValRmse, tMae - baseline.TestMae, reg - baseline.Regret));
        }

        var md = new StringBuilder();
        md.AppendLine($"### Track A2 Audit — `egaroucid16` Pattern-Shape Inventory & Leave-One-Out ({DateTime.Now:yyyy-MM-dd HH:mm})");
        md.AppendLine();
        md.AppendLine($"Control model: `{Path.GetFileName(modelPath)}` (`{baseFileBytes:N0}` B gzip, `{slotCounts.Sum()}` D4 slots total across `{shapes.Count}` shapes).");
        md.AppendLine($"Leave-one-out retraining on `d in {{16, 26, 36, 46}}` (`500k/d + new,self,sib @ 3`): baseline Val RMSE = `{baseline.ValRmse:0.0000}`, Test MAE = `{baseline.TestMae:0.0000}`, Split.Test `d=0` Regret ({regretByDisc.Sum(x => x.Count)} roots) = `{baseline.Regret:0.000}`.");
        md.AppendLine();
        md.AppendLine("Positive deltas mean **dropping the shape hurt** (larger = more important shape); ordered by `Δ Test MAE` ascending (weakest/cheapest-to-replace first):");
        md.AppendLine();
        md.AppendLine("| Shape | Len | Slots | Raw (`3^n`) | Folded reps | Weight RMS | Compressed bytes (`Δ`) | `Δ Val RMSE` | `Δ Test MAE` | `Δ d=0 Regret` |");
        md.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var r in rowsOut.OrderBy(x => x.TestMaeDelta))
        {
            PatternShape sh = shapes[r.Idx];
            md.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"| `{sh.Name}` | {sh.Size switch { 6561 => 8, 2187 => 7, 19683 => 9, 59049 => 10, _ => (int)Math.Round(Math.Log(sh.Size, 3)) }} | {slotCounts[r.Idx]} | {sh.Size:N0} | {sh.Representatives.Count:N0} | {rmsPerShape[r.Idx]:0.000} | {byteDelta[r.Idx]:N0} | {r.ValDelta:+0.0000;-0.0000;0.0000} | {r.TestMaeDelta:+0.0000;-0.0000;0.0000} | {r.RegretDelta:+0.000;-0.000;0.000} |"));
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
        File.WriteAllText(outPath, md.ToString());
        Console.WriteLine(md.ToString());
        Console.WriteLine($"Saved to {outPath} ({clock.Elapsed:h\\:mm\\:ss}).");
        return 0;
    }

    public static int RunAudit2b(Options options)
    {
        options.Allow("models", "counts", "data", "extra-data", "out");
        string repo = TrainerProgram.RepositoryFolder();
        string modelsArg = options.Text("models") ?? throw new ArgumentException("audit-2b needs --models label=path,...");
        string countsPath = options.Text("counts") ?? throw new ArgumentException("audit-2b needs --counts <ckpt.counts>.");
        string dataDir = options.Text("data") ?? Path.Combine(repo, "Training data", "stello-bin-v6");
        string extraDir = options.Text("extra-data") ?? Path.Combine(repo, "Training data", "stello-a1-v6");
        string outPath = options.Text("out") ?? Path.Combine(repo, "Plans", "benchmark-results", "a2_2b_buckets.md");

        int[]?[] counts = CoordRoundOptimizer.LoadCounts(countsPath);
        int minD = TrainingData.MinDiscs;
        int maxD = 58;
        List<LabeledSample> testSamples = LoadLabeledRange(extraDir, "new", Split.Test, minD, maxD, 5_000);
        List<(string Label, EvalWeights Model, long Bytes)> models = modelsArg.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(spec =>
            {
                int eq = spec.IndexOf('=');
                if (eq <= 0) throw new ArgumentException($"Invalid model spec '{spec}' (expected label=path).");
                string path = spec[(eq + 1)..];
                return (spec[..eq], EvalWeights.Load(path), new FileInfo(path).Length);
            })
            .ToList();

        PatternSet set = models[0].Model.Set;
        var folded = new FoldedIndex(set);

        // Precompute min appear per test sample using counts from the baseline checkpoint stage.
        int[] sampleMinApp = new int[testSamples.Count];
        int[] sampleDiscs = new int[testSamples.Count];
        Parallel.For(0, testSamples.Count, i =>
        {
            LabeledSample s = testSamples[i];
            int d = BitOperations.PopCount(s.Own | s.Opponent);
            sampleDiscs[i] = d;
            int st = models[0].Model.StageOf(d);
            int[]? app = counts[st];
            if (app is null)
            {
                sampleMinApp[i] = int.MaxValue;
                return;
            }

            Span<int> raw = stackalloc int[set.FeatureCount];
            set.Indices(s.Own, s.Opponent, raw);
            int mApp = int.MaxValue;
            for (int f = 0; f < set.FeatureCount; f++)
            {
                int v = app[folded.Of(raw[f])];
                if (v < mApp) mApp = v;
            }

            sampleMinApp[i] = mApp;
        });

        var md = new StringBuilder();
        md.AppendLine($"### Item 2B Appear-Bucket, Parity, & Early-Stage Static Evaluation (`Split.Test`, `{testSamples.Count:N0}` pos)");
        md.AppendLine();
        md.AppendLine("| Model | Size (B) | All MAE (RMSE) | Rare `<10` MAE | Medium `10..49` MAE | Common `50+` MAE | Odd stages MAE | Even stages MAE | Early `d<=16` MAE |");
        md.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|");

        int rareN = sampleMinApp.Count(a => a < 10);
        int medN = sampleMinApp.Count(a => a is >= 10 and < 50);
        int comN = sampleMinApp.Count(a => a >= 50);
        foreach ((string label, EvalWeights m, long bytes) in models)
        {
            double allAbs = 0, allSq = 0, rareAbs = 0, medAbs = 0, comAbs = 0, oddAbs = 0, evenAbs = 0, earlyAbs = 0;
            int oddN = 0, evenN = 0, earlyN = 0;
            double invU = 1.0 / m.UnitsPerDisc;
            for (int i = 0; i < testSamples.Count; i++)
            {
                LabeledSample s = testSamples[i];
                double err = Math.Abs(Math.Clamp(m.Evaluate(s.Own, s.Opponent) * invU, -64, 64) - s.ScoreDiscs);
                allAbs += err;
                allSq += err * err;
                int a = sampleMinApp[i];
                if (a < 10) rareAbs += err;
                else if (a < 50) medAbs += err;
                else comAbs += err;
                if ((sampleDiscs[i] & 1) == 1) { oddAbs += err; oddN++; }
                else { evenAbs += err; evenN++; }
                if (sampleDiscs[i] <= 16) { earlyAbs += err; earlyN++; }
            }

            string row = string.Create(CultureInfo.InvariantCulture,
                $"| `{label}` | {bytes:N0} | {allAbs / testSamples.Count:0.0000} ({Math.Sqrt(allSq / testSamples.Count):0.0000}) | {(rareN > 0 ? rareAbs / rareN : 0):0.0000} | {(medN > 0 ? medAbs / medN : 0):0.0000} | {(comN > 0 ? comAbs / comN : 0):0.0000} | {(oddN > 0 ? oddAbs / oddN : 0):0.0000} | {(evenN > 0 ? evenAbs / evenN : 0):0.0000} | {(earlyN > 0 ? earlyAbs / earlyN : 0):0.0000} |");
            md.AppendLine(row);
        }

        md.AppendLine();
        md.AppendLine($"Bucket counts: Rare `<10` = `{rareN:N0}`, Medium `10..49` = `{medN:N0}`, Common `50+` = `{comN:N0}`.");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
        File.WriteAllText(outPath, md.ToString());
        Console.WriteLine(md.ToString());
        return 0;
    }

    private readonly record struct EvalCache(
        int Stage,
        int OwnDiscs,
        int Om,
        int Pm,
        int OmBin,
        int PmBin,
        int PotOwn,
        int PotOpp,
        double BasePred,
        double Target);

    private readonly record struct RegretMetrics(int Roots, double Regret, double BestPct, double RankAcc);

    private static List<LabeledSample> LoadLabeledRange(string dir, string prefix, Split split, int minD, int maxD, int capPerD)
    {
        var list = new List<LabeledSample>();
        for (int d = minD; d <= maxD; d++)
        {
            string p = LabeledData.LabPath(dir, prefix, split, d);
            if (File.Exists(p))
            {
                list.AddRange(LabeledData.ReadSamples(p, capPerD));
            }
        }

        return list;
    }

    private static List<LabeledSample> LoadRelabeledOrSplit(string extraDir, string dataDir, Split split, int minD, int maxD, int capPerD)
    {
        List<LabeledSample> lab = LoadLabeledRange(extraDir, "new", split, minD, maxD, capPerD);
        if (lab.Count > 0)
        {
            return lab;
        }

        var list = new List<LabeledSample>();
        for (int d = minD; d <= maxD; d++)
        {
            foreach (Sample s in TrainingData.Load(dataDir, split, d, capPerD))
            {
                list.Add(new LabeledSample(s.Own, s.Opponent, (short)(s.Score * 100), LabeledKind.DeepHeuristic, 0, LabeledSource.SelfPlayRoot, 0, 0));
            }
        }

        return list;
    }

    private static EvalCache[] PrecomputeEvalCache(List<LabeledSample> samples, EvalWeights weights, int workers)
    {
        var cache = new EvalCache[samples.Count];
        double invU = 1.0 / weights.UnitsPerDisc;
        Parallel.For(0, samples.Count, new ParallelOptions { MaxDegreeOfParallelism = workers }, i =>
        {
            LabeledSample s = samples[i];
            int discs = BitOperations.PopCount(s.Own | s.Opponent);
            int stage = weights.StageOf(discs);
            int om = BitOperations.PopCount(Bitboards.LegalMoves(s.Own, s.Opponent));
            int pm = BitOperations.PopCount(Bitboards.LegalMoves(s.Opponent, s.Own));
            ulong empty = ~(s.Own | s.Opponent);
            cache[i] = new EvalCache(
                stage,
                BitOperations.PopCount(s.Own),
                om,
                pm,
                CoarseMobBin(om),
                CoarseMobBin(pm),
                Math.Min(35, PotentialMobility(s.Opponent, empty)),
                Math.Min(35, PotentialMobility(s.Own, empty)),
                weights.Evaluate(s.Own, s.Opponent) * invU,
                s.ScoreDiscs);
        });
        return cache;
    }

    private static double[] Fit2dTable(double[] sumR, double[] sumW, double lambda)
    {
        var table = new double[sumR.Length];
        for (int i = 0; i < sumR.Length; i++)
        {
            table[i] = sumR[i] / (sumW[i] + lambda);
        }

        return table;
    }

    private static (double Mae, double Rmse) ScoreStaticWith2d(EvalCache[] cache, double[] res2d)
    {
        double ae = 0, se = 0;
        foreach (EvalCache c in cache)
        {
            double pred = Math.Clamp(c.BasePred + res2d[(c.Stage * MobBins + c.OmBin) * MobBins + c.PmBin], -64, 64);
            double err = pred - c.Target;
            ae += Math.Abs(err);
            se += err * err;
        }

        return (ae / cache.Length, Math.Sqrt(se / cache.Length));
    }

    private static RegretMetrics EvalRegret1Ply(
        List<SiblingGroup> groups,
        EvalWeights weights,
        double[]? res2d,
        double[]? discBonus,
        (double[] Own, double[] Opp, int Slots)? potBonus,
        Func<SiblingGroup, bool> filter)
    {
        double sumLoss = 0;
        int bestHits = 0;
        int roots = 0;
        long pairsTotal = 0, pairsAgree = 0;
        double invU = 1.0 / weights.UnitsPerDisc;

        foreach (SiblingGroup g in groups)
        {
            if (!filter(g)) continue;
            roots++;
            LabeledSample[] ch = g.Children;
            int bestTeacherVal = ch.Max(c => -c.ScoreCenti);
            int bestIdx = 0;
            double bestPredVal = double.NegativeInfinity;
            var preds = new double[ch.Length];
            for (int j = 0; j < ch.Length; j++)
            {
                LabeledSample c = ch[j];
                double p = weights.Evaluate(c.Own, c.Opponent) * invU;
                int discs = BitOperations.PopCount(c.Own | c.Opponent);
                int stage = weights.StageOf(discs);
                if (res2d is not null)
                {
                    int om = BitOperations.PopCount(Bitboards.LegalMoves(c.Own, c.Opponent));
                    int pm = BitOperations.PopCount(Bitboards.LegalMoves(c.Opponent, c.Own));
                    p += res2d[(stage * MobBins + CoarseMobBin(om)) * MobBins + CoarseMobBin(pm)];
                }

                if (discBonus is not null)
                {
                    p += discBonus[BitOperations.PopCount(c.Own)];
                }

                if (potBonus is { } pb)
                {
                    ulong empty = ~(c.Own | c.Opponent);
                    int po = Math.Min(pb.Slots - 1, PotentialMobility(c.Opponent, empty));
                    int pp = Math.Min(pb.Slots - 1, PotentialMobility(c.Own, empty));
                    p += pb.Own[stage * pb.Slots + po] + pb.Opp[stage * pb.Slots + pp];
                }

                preds[j] = -p;
                if (preds[j] > bestPredVal)
                {
                    bestPredVal = preds[j];
                    bestIdx = j;
                }
            }

            double loss = (bestTeacherVal - (-ch[bestIdx].ScoreCenti)) / 100.0;
            sumLoss += loss;
            if (Math.Abs(loss) < 1e-6) bestHits++;

            for (int a = 0; a < ch.Length; a++)
            {
                for (int b = a + 1; b < ch.Length; b++)
                {
                    int gap = Math.Abs((-ch[a].ScoreCenti) - (-ch[b].ScoreCenti));
                    int minGap = Math.Max(100, ch[a].UncertaintyCenti + ch[b].UncertaintyCenti);
                    if (gap <= minGap) continue;
                    pairsTotal++;
                    if (((-ch[a].ScoreCenti) > (-ch[b].ScoreCenti)) == (preds[a] > preds[b]) && Math.Abs(preds[a] - preds[b]) > 1e-9)
                    {
                        pairsAgree++;
                    }
                }
            }
        }

        return new RegretMetrics(
            roots,
            roots > 0 ? sumLoss / roots : 0,
            roots > 0 ? 100.0 * bestHits / roots : 0,
            pairsTotal > 0 ? 100.0 * pairsAgree / pairsTotal : 0);
    }

    public static int RunShapeReplacements(Options options)
    {
        options.Allow("data", "extra-data", "extra-prefix", "extra-weight", "regret-sib", "max-per-discs", "workers", "out");
        string repo = TrainerProgram.RepositoryFolder();
        string dataDir = options.Text("data") ?? Path.Combine(repo, "Training data", "stello-bin-v6");
        string extraDir = options.Text("extra-data") ?? Path.Combine(repo, "Training data", "stello-a1-v6");
        string[] extraPrefixes = (options.Text("extra-prefix") ?? "new,self,sib").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        double extraWeight = double.Parse(options.Text("extra-weight") ?? "3.0", CultureInfo.InvariantCulture);
        string sibPath = options.Text("regret-sib") ?? Path.Combine(repo, "Training data", "stello-a1-v6", "test-regret-v6.sib");
        int maxPerDiscs = options.Number("max-per-discs", 500_000, 1000, 10_000_000);
        int workers = options.Number("workers", Environment.ProcessorCount, 1, 256);
        string outPath = options.Text("out") ?? Path.Combine(repo, "Plans", "benchmark-results", "a2_audit_shape_replacements.md");

        var clock = Stopwatch.StartNew();
        int[] auditDiscs = [16, 26, 36, 46];
        List<SiblingGroup> allSib = File.Exists(sibPath) ? SiblingGroup.ReadAll(sibPath, 10_000) : [];
        var regretByDisc = new List<SiblingGroup>[auditDiscs.Length];
        var testRelabByDisc = new List<LabeledSample>[auditDiscs.Length];
        for (int k = 0; k < auditDiscs.Length; k++)
        {
            int d = auditDiscs[k];
            string testPath = LabeledData.LabPath(extraDir, "new", Split.Test, d);
            testRelabByDisc[k] = File.Exists(testPath) ? LabeledData.ReadSamples(testPath, 10_000).ToList() : [];
            regretByDisc[k] = allSib.Where(g => g.ChildDiscs == d).ToList();
        }

        static PatternShape Shape(string name, string squares) =>
            new(name, squares.Split(' ').Select(t => Square.Parse(t).Index).ToArray());

        static PatternSet ReplaceShapes(string candName, string[] dropNames, params PatternShape[] addShapes)
        {
            var dropSet = new HashSet<string>(dropNames, StringComparer.Ordinal);
            List<PatternShape> shapes = PatternSet.Egaroucid16.Shapes.Where(s => !dropSet.Contains(s.Name)).ToList();
            shapes.AddRange(addShapes);
            var result = new PatternSet(candName, shapes.ToArray());
            if (result.FeatureCount != 64)
            {
                throw new InvalidOperationException($"Candidate '{candName}' has FeatureCount={result.FeatureCount}, expected 64.");
            }

            return result;
        }

        PatternSet[] candidates =
        [
            PatternSet.Egaroucid16,
            ReplaceShapes("rep1_d5_9sq", ["d5+2x"], Shape("d5+4sq", "d1 e2 f3 g4 h5 c2 g6 b2 g7")),
            ReplaceShapes("rep2_nt_center10", ["narrow-triangle"], Shape("center10", "c2 d2 e2 f2 c3 d3 e3 f3 d4 e4")),
            ReplaceShapes("rep3_cross_center10", ["cross"], Shape("center10", "c2 d2 e2 f2 c3 d3 e3 f3 d4 e4")),
            ReplaceShapes("rep4_corner2x5", ["narrow-triangle", "cross"], Shape("corner2x5", "a1 b1 c1 d1 e1 a2 b2 c2 d2 e2")),
            ReplaceShapes("rep5_nt_corner3d4", ["narrow-triangle"], Shape("corner3+d4", "a1 b1 c1 a2 b2 c2 a3 b3 c3 d4")),
        ];

        (double ValRmse, double TestMae, double Regret, long Bytes) EvalCandidate(PatternSet candSet, int perDiscs)
        {
            var folded = new FoldedIndex(candSet);
            int weightCount = folded.Count + EvalWeights.MobilityWeightsPerStage;
            var cfg = new TrainCommand.TrainConfig(
                dataDir, perDiscs, 6, 58, 0, 1000, 0.15, 1.0, 15, workers, 16, 10, true,
                null, ["new"], extraDir, extraPrefixes, extraWeight, null, "new",
                null, "sib", 0.0, 1.0, null, true, false, false,
                "off", 0.0, 20.0, -1, 1.0);

            var stageW = new double[auditDiscs.Length][];
            var expandedW = new short[auditDiscs.Length][];
            var expandedMob = new short[auditDiscs.Length][];
            double sqSum = 0;
            long valN = 0;
            for (int k = 0; k < auditDiscs.Length; k++)
            {
                int d = auditDiscs[k];
                TrainCommand.Encoded trainEnc = TrainCommand.LoadTrainEncoded(folded, [d], cfg);
                TrainCommand.Encoded valEnc = TrainCommand.LoadValidationEncoded(folded, [d], cfg);
                (double[] w, _, _, TrainCommand.Fit fit) = TrainCommand.Fit1(weightCount, trainEnc, valEnc, null, cfg);
                stageW[k] = w;
                expandedW[k] = folded.Expand(w, 16);
                expandedMob[k] = Enumerable.Range(0, EvalWeights.MobilityWeightsPerStage)
                    .Select(i => (short)Math.Clamp(Math.Round(w[folded.Count + i] * 16, MidpointRounding.AwayFromZero), short.MinValue, short.MaxValue))
                    .ToArray();
                sqSum += fit.ValidationMse * valEnc.Count;
                valN += valEnc.Count;
            }

            var dummyStageOf = new byte[65];
            for (int d = 0; d <= 64; d++)
            {
                int bestK = 0;
                for (int k = 1; k < auditDiscs.Length; k++)
                {
                    if (Math.Abs(d - auditDiscs[k]) < Math.Abs(d - auditDiscs[bestK])) bestK = k;
                }

                dummyStageOf[d] = (byte)bestK;
            }

            long bytes = SerializeBytes(new EvalWeights(candSet, dummyStageOf, 16, expandedW, expandedMob));

            double absSum = 0;
            int cnt = 0;
            Span<int> raw = stackalloc int[candSet.FeatureCount];
            for (int k = 0; k < auditDiscs.Length; k++)
            {
                double[] w = stageW[k];
                foreach (LabeledSample s in testRelabByDisc[k])
                {
                    candSet.Indices(s.Own, s.Opponent, raw);
                    double pred = 0;
                    for (int f = 0; f < candSet.FeatureCount; f++)
                    {
                        pred += w[folded.Of(raw[f])];
                    }

                    int om = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(s.Own, s.Opponent)));
                    int pm = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(s.Opponent, s.Own)));
                    pred += w[folded.Count + om] + w[folded.Count + EvalWeights.MobilitySlotsPerSide + pm];
                    absSum += Math.Abs(Math.Clamp(pred, -64, 64) - s.ScoreDiscs);
                    cnt++;
                }
            }

            double regSum = 0;
            int regRoots = 0;
            for (int k = 0; k < auditDiscs.Length; k++)
            {
                double[] w = stageW[k];
                foreach (SiblingGroup g in regretByDisc[k])
                {
                    int bestT = g.Children.Max(c => -c.ScoreCenti);
                    int bestIdx = 0;
                    double bestP = double.NegativeInfinity;
                    for (int j = 0; j < g.Children.Length; j++)
                    {
                        LabeledSample c = g.Children[j];
                        candSet.Indices(c.Own, c.Opponent, raw);
                        double pred = 0;
                        for (int f = 0; f < candSet.FeatureCount; f++)
                        {
                            pred += w[folded.Of(raw[f])];
                        }

                        int om = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(c.Own, c.Opponent)));
                        int pm = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(c.Opponent, c.Own)));
                        pred += w[folded.Count + om] + w[folded.Count + EvalWeights.MobilitySlotsPerSide + pm];
                        if (-pred > bestP)
                        {
                            bestP = -pred;
                            bestIdx = j;
                        }
                    }

                    regSum += (bestT - (-g.Children[bestIdx].ScoreCenti)) / 100.0;
                    regRoots++;
                }
            }

            return (Math.Sqrt(sqSum / Math.Max(1, valN)), cnt > 0 ? absSum / cnt : 0, regRoots > 0 ? regSum / regRoots : 0, bytes);
        }

        var results500k = new List<(PatternSet Set, double ValRmse, double TestMae, double Regret, long Bytes)>();
        foreach (PatternSet cand in candidates)
        {
            Console.WriteLine($"Running {cand.Name} ({cand.FeatureCount} slots) at {maxPerDiscs:N0}/d...");
            (double vRmse, double tMae, double reg, long bytes) = EvalCandidate(cand, maxPerDiscs);
            results500k.Add((cand, vRmse, tMae, reg, bytes));
        }

        var baseRes = results500k[0];
        var md = new StringBuilder();
        md.AppendLine($"### Track A2 Audit — Exact-64-Slot Pattern-Shape Replacements ({DateTime.Now:yyyy-MM-dd HH:mm})");
        md.AppendLine();
        md.AppendLine($"Retrained across `d in {{16, 26, 36, 46}}` (`{maxPerDiscs:N0}/d + new,self,sib @ 3`, `mobility=on`, `smooth=0`). Every candidate asserts `FeatureCount == 64`.");
        md.AppendLine();
        md.AppendLine("| Candidate | Slots | Folded weights | 4-stage Gzip (B) | Val RMSE (`Δ`) | Test MAE (`Δ`) | Split.Test `d=0` Regret (`Δ`) |");
        md.AppendLine("|---|---:|---:|---:|---:|---:|---:|");
        foreach (var r in results500k)
        {
            var folded = new FoldedIndex(r.Set);
            string dVal = r.Set == candidates[0] ? "—" : string.Create(CultureInfo.InvariantCulture, $"{r.ValRmse - baseRes.ValRmse:+0.0000;-0.0000;0.0000}");
            string dTest = r.Set == candidates[0] ? "—" : string.Create(CultureInfo.InvariantCulture, $"{r.TestMae - baseRes.TestMae:+0.0000;-0.0000;0.0000}");
            string dReg = r.Set == candidates[0] ? "—" : string.Create(CultureInfo.InvariantCulture, $"{r.Regret - baseRes.Regret:+0.000;-0.000;0.000}");
            md.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"| `{r.Set.Name}` | {r.Set.FeatureCount} | {folded.Count:N0} | {r.Bytes:N0} | {r.ValRmse:0.0000} ({dVal}) | {r.TestMae:0.0000} ({dTest}) | {r.Regret:0.000} ({dReg}) |"));
        }

        List<PatternSet> winners = results500k.Skip(1)
            .Where(r => r.ValRmse < baseRes.ValRmse && r.TestMae < baseRes.TestMae)
            .Select(r => r.Set)
            .ToList();

        if (winners.Count > 0 && maxPerDiscs < 2_000_000)
        {
            md.AppendLine();
            md.AppendLine("#### 2M/disc Confirmation (Candidates beating baseline on both Val RMSE and Test MAE)");
            md.AppendLine("| Candidate | Slots | Folded weights | 4-stage Gzip (B) | Val RMSE (`Δ`) | Test MAE (`Δ`) | Split.Test `d=0` Regret (`Δ`) |");
            md.AppendLine("|---|---:|---:|---:|---:|---:|---:|");
            Console.WriteLine($"Re-checking {winners.Count} winner(s) at 2,000,000/d against {candidates[0].Name}...");
            var base2m = EvalCandidate(candidates[0], 2_000_000);
            var base2mFolded = new FoldedIndex(candidates[0]);
            md.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"| `{candidates[0].Name}` | {candidates[0].FeatureCount} | {base2mFolded.Count:N0} | {base2m.Bytes:N0} | {base2m.ValRmse:0.0000} (—) | {base2m.TestMae:0.0000} (—) | {base2m.Regret:0.000} (—) |"));
            foreach (PatternSet w in winners)
            {
                var wRes = EvalCandidate(w, 2_000_000);
                var wf = new FoldedIndex(w);
                md.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"| `{w.Name}` | {w.FeatureCount} | {wf.Count:N0} | {wRes.Bytes:N0} | {wRes.ValRmse:0.0000} ({wRes.ValRmse - base2m.ValRmse:+0.0000;-0.0000;0.0000}) | {wRes.TestMae:0.0000} ({wRes.TestMae - base2m.TestMae:+0.0000;-0.0000;0.0000}) | {wRes.Regret:0.000} ({wRes.Regret - base2m.Regret:+0.000;-0.000;0.000}) |"));
            }
        }
        else if (winners.Count == 0)
        {
            md.AppendLine();
            md.AppendLine("No replacement candidate beat `egaroucid16` on both Val RMSE and Test MAE at 500k/d.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
        File.WriteAllText(outPath, md.ToString());
        Console.WriteLine(md.ToString());
        Console.WriteLine($"Saved to {outPath} ({clock.Elapsed:h\\:mm\\:ss}).");
        return 0;
    }

    private static long SerializeBytes(EvalWeights weights)
    {
        using var ms = new MemoryStream();
        weights.Write(ms);
        return ms.Length;
    }
}
