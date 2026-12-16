using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using Stello.BookTool;
using Stello.Engine;
using Stello.Engine.Evaluation;
using Stello.Engine.Search;

namespace Stello.Trainer;

/// <summary>
/// Strictly Split.Validation-only auditing tools for Phase 5.1 (never reads Split.Test or Split.Mpc):
/// - <c>eval-val</c>: static accuracy, bucket breakdown, weight range/vpaddw check, and Validation sibling regret.
/// - <c>audit-stello16-val</c>: leave-one-shape-out, 64-slot shape replacements, and joint cheap-feature screening on Validation.
/// - <c>bench-gen</c>: throughput estimator for deeper d16 / exact relabeling on the staged native engine.
/// </summary>
internal static class ValAuditCommand
{
    public static int RunEvalVal(Options options)
    {
        options.Allow("model", "models", "val-dir", "val-prefix", "sib-dir", "max-per-discs", "max-sib-per-discs",
            "discs", "counts", "depths", "minimax-roots", "workers", "out");
        string repo = TrainerProgram.RepositoryFolder();
        string valDir = options.Text("val-dir") ?? Path.Combine(repo, "Training data", "stello-v6-flagship");
        string[] valPrefixes = (options.Text("val-prefix") ?? "new").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string sibDir = options.Text("sib-dir") ?? valDir;
        int maxPerDiscs = options.Number("max-per-discs", 5_000, 100, 1_000_000);
        int maxSibPerDiscs = options.Number("max-sib-per-discs", 150, 0, 100_000);
        string? countsPath = options.Text("counts");
        int[] depths = ParseOptionalDepths(options.Text("depths"));
        int minimaxRoots = options.Number("minimax-roots", 600, 10, 50_000);
        int workers = options.Number("workers", Environment.ProcessorCount, 1, 256);
        string? outPath = options.Text("out");
        HashSet<int>? discFilter = options.Text("discs") is { } df
            ? df.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse).ToHashSet()
            : null;

        var modelSpecs = new List<(string Label, string Path)>();
        if (options.Text("models") is { } modelsArg)
        {
            foreach (string spec in modelsArg.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                int eq = spec.IndexOf('=');
                if (eq <= 0)
                {
                    modelSpecs.Add((Path.GetFileNameWithoutExtension(spec), spec));
                }
                else
                {
                    modelSpecs.Add((spec[..eq], spec[(eq + 1)..]));
                }
            }
        }
        else if (options.Text("model") is { } singlePath)
        {
            modelSpecs.Add((Path.GetFileNameWithoutExtension(singlePath), singlePath));
        }
        else
        {
            throw new ArgumentException("eval-val needs --model <path> or --models label=path,...");
        }

        var clock = Stopwatch.StartNew();
        var valSamples = new List<LabeledSample>();
        for (int d = TrainingData.MinDiscs; d <= 58; d++)
        {
            if (discFilter is not null && !discFilter.Contains(d)) continue;
            foreach (string prefix in valPrefixes)
            {
                valSamples.AddRange(LabeledData.ReadAllShards(valDir, prefix, Split.Validation, d, maxPerDiscs));
            }
        }

        var sibGroups = new List<SiblingGroup>();
        if (maxSibPerDiscs > 0)
        {
            for (int d = 9; d <= 56; d++)
            {
                if (discFilter is not null && !discFilter.Contains(d)) continue;
                List<SiblingGroup> perD = LabeledData.ReadAllSibShards(sibDir, "sib", Split.Validation, d, maxSibPerDiscs);
                foreach (SiblingGroup g in perD)
                {
                    if (g.Children.Length >= 2)
                    {
                        sibGroups.Add(g);
                    }
                }
            }
        }

        int[]?[]? counts = countsPath is not null ? CoordRoundOptimizer.LoadCounts(countsPath) : null;
        int[]? sampleMinApp = null;
        if (counts is not null && valSamples.Count > 0)
        {
            EvalWeights firstModel = EvalWeights.Load(modelSpecs[0].Path);
            var folded = new FoldedIndex(firstModel.Set);
            sampleMinApp = new int[valSamples.Count];
            Parallel.For(0, valSamples.Count, new ParallelOptions { MaxDegreeOfParallelism = workers }, i =>
            {
                LabeledSample s = valSamples[i];
                int st = firstModel.StageOf(s.Discs);
                int[]? app = counts[st];
                if (app is null)
                {
                    sampleMinApp[i] = int.MaxValue;
                    return;
                }

                Span<int> raw = stackalloc int[firstModel.Set.FeatureCount];
                firstModel.Set.Indices(s.Own, s.Opponent, raw);
                int mApp = int.MaxValue;
                for (int f = 0; f < firstModel.Set.FeatureCount; f++)
                {
                    int v = app[folded.Of(raw[f])];
                    if (v < mApp) mApp = v;
                }

                sampleMinApp[i] = mApp;
            });
        }

        List<SiblingGroup> minimaxSample = [];
        if (depths.Length > 0 && sibGroups.Count > 0)
        {
            int take = Math.Min(minimaxRoots, sibGroups.Count);
            for (int i = 0; i < take; i++)
            {
                int src = take == sibGroups.Count ? i : (int)((long)i * sibGroups.Count / take);
                minimaxSample.Add(sibGroups[src]);
            }
        }

        var md = new StringBuilder();
        md.AppendLine($"### Validation-Only Audit (`Split.Validation`: `{valSamples.Count:N0}` static pos, `{sibGroups.Count:N0}` sib roots; `{DateTime.Now:yyyy-MM-dd HH:mm}`)");
        md.AppendLine();
        md.AppendLine("| Model | Set / u | Size (B) | `[minW, maxW]` (`vpaddw`) | Val MAE (RMSE) | Close / Blow | Early / Mid / Late | Odd / Even | Val `d=0` Regret (Best@1, Top3, Rank) |");
        md.AppendLine("|---|---|---:|---|---:|---:|---:|---:|---:|");

        var bucketSb = new StringBuilder();
        var minimaxSb = new StringBuilder();

        foreach ((string label, string path) in modelSpecs)
        {
            EvalWeights m = EvalWeights.Load(path);
            long bytes = new FileInfo(path).Length;
            int minW = 0, maxW = 0;
            for (int st = 0; st < m.Stages; st++)
            {
                ReadOnlySpan<short> sw = m.StageWeights(st);
                for (int j = 0; j < sw.Length; j++)
                {
                    if (sw[j] < minW) minW = sw[j];
                    if (sw[j] > maxW) maxW = sw[j];
                }
            }

            bool vpaddwSafe = minW * 8 >= -32768 && maxW * 8 <= 32767;
            double invU = 1.0 / m.UnitsPerDisc;

            double allAbs = 0, allSq = 0, closeAbs = 0, blowAbs = 0;
            double earlyAbs = 0, midAbs = 0, lateAbs = 0, oddAbs = 0, evenAbs = 0;
            double rareAbs = 0, medAbs = 0, comAbs = 0;
            int closeN = 0, blowN = 0, earlyN = 0, midN = 0, lateN = 0, oddN = 0, evenN = 0;
            int rareN = 0, medN = 0, comN = 0, satN = 0;
            object gate = new();

            Parallel.For(0, workers, new ParallelOptions { MaxDegreeOfParallelism = workers }, w =>
            {
                int first = (int)((long)valSamples.Count * w / workers);
                int last = (int)((long)valSamples.Count * (w + 1) / workers);
                double lAllAbs = 0, lAllSq = 0, lCloseAbs = 0, lBlowAbs = 0;
                double lEarlyAbs = 0, lMidAbs = 0, lLateAbs = 0, lOddAbs = 0, lEvenAbs = 0;
                double lRareAbs = 0, lMedAbs = 0, lComAbs = 0;
                int lCloseN = 0, lBlowN = 0, lEarlyN = 0, lMidN = 0, lLateN = 0, lOddN = 0, lEvenN = 0;
                int lRareN = 0, lMedN = 0, lComN = 0, lSatN = 0;

                for (int i = first; i < last; i++)
                {
                    LabeledSample s = valSamples[i];
                    double rawPred = m.Evaluate(s.Own, s.Opponent) * invU;
                    if (Math.Abs(rawPred) > 64.0) lSatN++;
                    double pred = Math.Clamp(rawPred, -64.0, 64.0);
                    double err = pred - s.ScoreDiscs;
                    double ae = Math.Abs(err);
                    lAllAbs += ae;
                    lAllSq += err * err;

                    if (Math.Abs(s.ScoreDiscs) <= 16.0) { lCloseAbs += ae; lCloseN++; }
                    else if (Math.Abs(s.ScoreDiscs) >= 32.0) { lBlowAbs += ae; lBlowN++; }

                    int d = s.Discs;
                    if (d <= 16) { lEarlyAbs += ae; lEarlyN++; }
                    else if (d <= 42) { lMidAbs += ae; lMidN++; }
                    else { lLateAbs += ae; lLateN++; }

                    if ((d & 1) == 1) { lOddAbs += ae; lOddN++; }
                    else { lEvenAbs += ae; lEvenN++; }

                    if (sampleMinApp is not null)
                    {
                        int a = sampleMinApp[i];
                        if (a < 10) { lRareAbs += ae; lRareN++; }
                        else if (a < 50) { lMedAbs += ae; lMedN++; }
                        else { lComAbs += ae; lComN++; }
                    }
                }

                lock (gate)
                {
                    allAbs += lAllAbs; allSq += lAllSq; closeAbs += lCloseAbs; blowAbs += lBlowAbs;
                    earlyAbs += lEarlyAbs; midAbs += lMidAbs; lateAbs += lLateAbs; oddAbs += lOddAbs; evenAbs += lEvenAbs;
                    rareAbs += lRareAbs; medAbs += lMedAbs; comAbs += lComAbs;
                    closeN += lCloseN; blowN += lBlowN; earlyN += lEarlyN; midN += lMidN; lateN += lLateN; oddN += lOddN; evenN += lEvenN;
                    rareN += lRareN; medN += lMedN; comN += lComN; satN += lSatN;
                }
            });

            double mae = valSamples.Count > 0 ? allAbs / valSamples.Count : 0;
            double rmse = valSamples.Count > 0 ? Math.Sqrt(allSq / valSamples.Count) : 0;

            (double reg, double best1, double top3, double rankAcc) = EvaluateSiblings1Ply(sibGroups, m, workers);
            md.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"| `{label}` | `{m.Set.Name}` / {m.UnitsPerDisc} | {bytes:N0} | `[{minW}, {maxW}]` ({(vpaddwSafe ? "OK" : "NO")}) | **{mae:0.0000}** ({rmse:0.0000}) | {(closeN > 0 ? closeAbs / closeN : 0):0.0000} / {(blowN > 0 ? blowAbs / blowN : 0):0.0000} | {(earlyN > 0 ? earlyAbs / earlyN : 0):0.000} / {(midN > 0 ? midAbs / midN : 0):0.000} / {(lateN > 0 ? lateAbs / lateN : 0):0.000} | {(oddN > 0 ? oddAbs / oddN : 0):0.000} / {(evenN > 0 ? evenAbs / evenN : 0):0.000} | {reg:0.000} ({best1:0.00}%, {top3:0.00}%, {rankAcc:0.00}%) |"));

            if (sampleMinApp is not null)
            {
                bucketSb.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"| `{label}` | {(rareN > 0 ? rareAbs / rareN : 0):0.0000} ({rareN:N0}) | {(medN > 0 ? medAbs / medN : 0):0.0000} ({medN:N0}) | {(comN > 0 ? comAbs / comN : 0):0.0000} ({comN:N0}) | {100.0 * satN / Math.Max(1, valSamples.Count):0.00} % |"));
            }

            if (depths.Length > 0 && minimaxSample.Count > 0)
            {
                var dParts = new List<string>();
                SearchOptions opts = SearchOptions.Default with { Selective = false, Pattern = m };
                foreach (int depth in depths)
                {
                    (double dReg, double dBest) = EvaluateSiblingsMinimax(minimaxSample, m, opts, depth, workers);
                    dParts.Add(string.Create(CultureInfo.InvariantCulture, $"d={depth}: {dReg:0.000} ({dBest:0.00}%)"));
                }

                minimaxSb.AppendLine($"| `{label}` | {string.Join(" | ", dParts)} |");
            }
        }

        if (bucketSb.Length > 0)
        {
            md.AppendLine();
            md.AppendLine("| Model | Rare `<10` MAE (N) | Medium `10..49` MAE (N) | Common `50+` MAE (N) | `|pred|>64` |");
            md.AppendLine("|---|---:|---:|---:|---:|");
            md.Append(bucketSb);
        }

        if (minimaxSb.Length > 0)
        {
            md.AppendLine();
            md.AppendLine($"#### Validation Fixed-Depth Full-Width Regret (`selective=off`, `{minimaxSample.Count:N0}` roots)");
            md.AppendLine("| Model |" + string.Concat(depths.Select(d => $" d={d} |")));
            md.AppendLine("|---|" + string.Concat(depths.Select(_ => "---:|")));
            md.Append(minimaxSb);
        }

        string report = md.ToString();
        Console.WriteLine(report);
        Console.WriteLine($"eval-val done in {clock.Elapsed:h\\:mm\\:ss}.");
        if (outPath is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
            File.WriteAllText(outPath, report);
        }

        return 0;
    }

    public static int RunAuditStello16Val(Options options)
    {
        options.Allow("mode", "data", "extra-data", "extra-prefix", "extra-weight", "max-per-discs", "discs",
            "workers", "out", "val-prefix", "mob2d", "loops", "rate", "patience", "prior", "min-appear", "lr-mode");
        string repo = TrainerProgram.RepositoryFolder();
        string mode = (options.Text("mode") ?? "loo").ToLowerInvariant();
        string dataDir = options.Text("data") ?? Path.Combine(repo, "Training data", "stello-bin-v6");
        string extraDir = options.Text("extra-data") ?? Path.Combine(repo, "Training data", "stello-v6-flagship");
        string[] extraPrefixes = (options.Text("extra-prefix") ?? "new,self,sib").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        double extraWeight = double.Parse(options.Text("extra-weight") ?? "4.0", CultureInfo.InvariantCulture);
        int maxPerDiscs = options.Number("max-per-discs", 2_000_000, 1000, 20_000_000);
        int[] auditDiscs = (options.Text("discs") ?? "16,26,36,46")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.Parse(s, CultureInfo.InvariantCulture))
            .ToArray();
        string valPrefix = options.Text("val-prefix") ?? "new";
        bool mob2d = !(options.Text("mob2d") ?? "on").Equals("off", StringComparison.OrdinalIgnoreCase);
        int loops = options.Number("loops", 1000, 1, 10_000);
        double rate = double.Parse(options.Text("rate") ?? "0.15", CultureInfo.InvariantCulture);
        int patience = options.Number("patience", 15, 1, 1000);
        double prior = double.Parse(options.Text("prior") ?? "1.0", CultureInfo.InvariantCulture);
        int minAppear = options.Number("min-appear", 10, 0, 1_000_000);
        bool egaroucidLr = (options.Text("lr-mode") ?? "egaroucid").Equals("egaroucid", StringComparison.OrdinalIgnoreCase);
        int workers = options.Number("workers", Environment.ProcessorCount, 1, 256);
        string outPath = options.Text("out") ?? Path.Combine(repo, "Plans", "benchmark-results", $"p51_audit_stello16_{mode}.md");

        var clock = Stopwatch.StartNew();
        var valSibByDisc = new List<SiblingGroup>[auditDiscs.Length];
        for (int k = 0; k < auditDiscs.Length; k++)
        {
            valSibByDisc[k] = LabeledData.ReadAllSibShards(extraDir, "sib", Split.Validation, auditDiscs[k], 500)
                .Where(g => g.Children.Length >= 2)
                .ToList();
        }

        var cfg = new TrainCommand.TrainConfig(
            dataDir, maxPerDiscs, 6, 58, 0, loops, rate, prior, patience, workers, 16, minAppear, true,
            null, ["new"], extraDir, extraPrefixes, extraWeight, extraDir, valPrefix,
            null, "sib", 0.0, 1.0, null, egaroucidLr, false, false,
            "off", 0.0, 20.0, -1, prior, mob2d, 100.0, 0);

        if (mode == "loo")
        {
            PatternSet set = PatternSet.Stello16;
            var folded = new FoldedIndex(set);
            int weightCount = folded.Count + EvalWeights.MobilityWeightsPerStage + (mob2d ? EvalWeights.Mobility2DResidualsPerStage : 0);
            int totalFeatures = set.FeatureCount + 2 + (mob2d ? 1 : 0);

            var trainEnc = new TrainCommand.Encoded[auditDiscs.Length];
            var valEnc = new TrainCommand.Encoded[auditDiscs.Length];
            for (int k = 0; k < auditDiscs.Length; k++)
            {
                trainEnc[k] = TrainCommand.LoadTrainEncoded(folded, [auditDiscs[k]], cfg);
                valEnc[k] = TrainCommand.LoadValidationEncoded(folded, [auditDiscs[k]], cfg);
            }

            var shapes = set.Shapes;
            var featureShapeIndex = new int[totalFeatures];
            for (int f = 0; f < set.FeatureCount; f++)
            {
                PatternShape sh = set.ShapeOf(f);
                featureShapeIndex[f] = Enumerable.Range(0, shapes.Count).First(s => ReferenceEquals(shapes[s], sh));
            }
            for (int f = set.FeatureCount; f < totalFeatures; f++) featureShapeIndex[f] = -1;

            (double ValRmse, double ValMae, double Regret, double Rank) RunDrop(int dropShape)
            {
                bool[]? mask = null;
                if (dropShape >= 0)
                {
                    mask = new bool[totalFeatures];
                    for (int f = 0; f < totalFeatures; f++) mask[f] = featureShapeIndex[f] == dropShape;
                }

                var stageW = new double[auditDiscs.Length][];
                double sqSum = 0, maeSum = 0;
                long valN = 0;
                for (int k = 0; k < auditDiscs.Length; k++)
                {
                    (double[] w, _, _, TrainCommand.Fit fit) = TrainCommand.Fit1(weightCount, trainEnc[k], valEnc[k], null, cfg, null, null, mask);
                    stageW[k] = w;
                    sqSum += fit.ValidationMse * valEnc[k].Count;
                    maeSum += fit.ValidationMae * valEnc[k].Count;
                    valN += valEnc[k].Count;
                }

                (double reg, double rank) = EvalValSiblingsRaw(set, folded, stageW, valSibByDisc, mob2d, mask);
                return (Math.Sqrt(sqSum / Math.Max(1, valN)), maeSum / Math.Max(1, valN), reg, rank);
            }

            Console.WriteLine($"audit-stello16-val (loo): discs={string.Join(',', auditDiscs)}, bg<={maxPerDiscs:N0}, extra={extraDir}@{extraWeight}, mob2d={mob2d}...");
            var baseRes = RunDrop(-1);
            var rows = new List<(int Idx, double dRmse, double dMae, double dReg, double dRank)>();
            for (int s = 0; s < shapes.Count; s++)
            {
                Console.WriteLine($"  LOO {s + 1}/{shapes.Count}: {shapes[s].Name}...");
                var r = RunDrop(s);
                rows.Add((s, r.ValRmse - baseRes.ValRmse, r.ValMae - baseRes.ValMae, r.Regret - baseRes.Regret, r.Rank - baseRes.Rank));
            }

            var md = new StringBuilder();
            md.AppendLine($"### Phase 5.1 Validation-Only `stello16` Leave-One-Shape-Out Audit ({DateTime.Now:yyyy-MM-dd HH:mm})");
            md.AppendLine();
            md.AppendLine($"Discs: `{string.Join(',', auditDiscs)}`, bg cap `{maxPerDiscs:N0}/d` + `{Path.GetFileName(extraDir)}` (`{string.Join(',', extraPrefixes)} @ {extraWeight}`), `mob2d={mob2d}`. Strict `Split.Validation` (`{valEnc.Sum(v => v.Count):N0}` static pos, `{valSibByDisc.Sum(x => x.Count):N0}` sib roots).");
            md.AppendLine($"Baseline: Val RMSE = `{baseRes.ValRmse:0.0000}`, Val MAE = `{baseRes.ValMae:0.0000}`, Val `d=0` Regret = `{baseRes.Regret:0.000}`, Val Rank = `{baseRes.Rank:0.00} %`.");
            md.AppendLine();
            md.AppendLine("Positive `Δ Val RMSE`/`Δ Val MAE`/`Δ Regret` = dropping hurt (more important). Sorted by `Δ Val MAE` ascending (weakest first):");
            md.AppendLine();
            md.AppendLine("| Shape | Len | Folded | `Δ Val RMSE` | `Δ Val MAE` | `Δ Val Regret` | `Δ Val Rank` |");
            md.AppendLine("|---|---:|---:|---:|---:|---:|---:|");
            foreach (var r in rows.OrderBy(x => x.dMae))
            {
                PatternShape sh = shapes[r.Idx];
                md.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"| `{sh.Name}` | {sh.Squares.Count} | {sh.Representatives.Count:N0} | {r.dRmse:+0.0000;-0.0000;0.0000} | {r.dMae:+0.0000;-0.0000;0.0000} | {r.dReg:+0.000;-0.000;0.000} | {r.dRank:+0.00;-0.00;0.00} % |"));
            }

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
            File.WriteAllText(outPath, md.ToString());
            Console.WriteLine(md.ToString());
            Console.WriteLine($"Saved to {outPath} ({clock.Elapsed:h\\:mm\\:ss}).");
            return 0;
        }
        else if (mode is "replace" or "replace2" or "replace3" or "replace4")
        {
            static PatternShape Sh(string name, string sqs) =>
                new(name, sqs.Split(' ').Select(t => Square.Parse(t).Index).ToArray());

            static PatternSet MakeCand(string name, string[] drop, params PatternShape[] add)
            {
                var dropSet = new HashSet<string>(drop, StringComparer.Ordinal);
                List<PatternShape> shapes = PatternSet.Stello16.Shapes.Where(s => !dropSet.Contains(s.Name)).ToList();
                shapes.AddRange(add);
                var ps = new PatternSet(name, shapes.ToArray());
                if (ps.FeatureCount != 64)
                {
                    throw new InvalidOperationException($"Candidate {name} has {ps.FeatureCount} slots (expected 64).");
                }

                return ps;
            }

            PatternSet[] candidates = mode switch
            {
                "replace" => [
                    PatternSet.Stello16,
                    MakeCand("s16_cross_to_core10", ["cross"], Sh("core10", "c3 d3 e3 f3 c4 d4 e4 f4 d5 e5")),
                    MakeCand("s16_cross_to_box3x3x", ["cross"], Sh("box3x3+x", "b2 c3 d3 e3 c4 d4 e4 c5 d5 e5")),
                    MakeCand("s16_cross_to_r23blk", ["cross"], Sh("row2_3_blk", "b2 c2 d2 e2 f2 g2 c3 d3 e3 f3")),
                    MakeCand("s16_cross_to_hv2c", ["cross"], Sh("hv2+2corner", "a1 h1 a2 b2 c2 d2 e2 f2 g2 h2")),
                    MakeCand("s16_cross_to_e3blk", ["cross"], Sh("edge+c3f3", "a1 b1 c1 d1 e1 f1 g1 h1 c3 f3")),
                    MakeCand("s16_cross_to_d5band", ["cross"], Sh("d5_band10", "d1 e2 f3 g4 h5 c2 d3 e4 f5 g6")),
                    MakeCand("s16_c9_to_core10", ["corner9"], Sh("core10", "c3 d3 e3 f3 c4 d4 e4 f4 d5 e5")),
                    MakeCand("s16_c9_to_box3x3x", ["corner9"], Sh("box3x3+x", "b2 c3 d3 e3 c4 d4 e4 c5 d5 e5")),
                    MakeCand("s16_c9_to_r23blk", ["corner9"], Sh("row2_3_blk", "b2 c2 d2 e2 f2 g2 c3 d3 e3 f3")),
                    MakeCand("s16_c9_to_c3d4", ["corner9"], Sh("corner3+d4", "a1 b1 c1 a2 b2 c2 a3 b3 c3 d4")),
                    MakeCand("s16_d5_to_core10", ["d5+2x"], Sh("core10", "c3 d3 e3 f3 c4 d4 e4 f4 d5 e5")),
                    MakeCand("s16_d5_to_d5band", ["d5+2x"], Sh("d5_band10", "d1 e2 f3 g4 h5 c2 d3 e4 f5 g6")),
                    MakeCand("s16_c9x_to_c2x5", ["corner9", "cross"], Sh("corner2x5", "a1 b1 c1 d1 e1 a2 b2 c2 d2 e2")),
                ],
                "replace2" => [
                    PatternSet.Stello16,
                    MakeCand("v7a_x_core10", ["cross"], Sh("core10", "c3 d3 e3 f3 c4 d4 e4 f4 d5 e5")),
                    MakeCand("v7b_x_box3f6", ["cross"], Sh("box3x3+f6", "c3 d3 e3 c4 d4 e4 c5 d5 e5 f6")),
                    MakeCand("v7c_x_ccore10", ["cross"], Sh("corner_core10", "b2 c2 d2 b3 c3 d3 b4 c4 d4 e5")),
                    MakeCand("v7d_x_inneru10", ["cross"], Sh("inner_u10", "b3 c3 d3 e3 f3 g3 c4 d4 e4 f4")),
                    MakeCand("v7e_x_diagcore", ["cross"], Sh("diag_core10", "b2 c2 b3 c3 d3 c4 d4 e4 d5 e5")),
                    MakeCand("v7f_2_xc9_core_box", ["cross", "corner9"], Sh("core10", "c3 d3 e3 f3 c4 d4 e4 f4 d5 e5"), Sh("box3x3+x", "b2 c3 d3 e3 c4 d4 e4 c5 d5 e5")),
                    MakeCand("v7g_2_xc9_core_ccore", ["cross", "corner9"], Sh("core10", "c3 d3 e3 f3 c4 d4 e4 f4 d5 e5"), Sh("corner_core10", "b2 c2 d2 b3 c3 d3 b4 c4 d4 e5")),
                    MakeCand("v7h_2_xd5_core_box", ["cross", "d5+2x"], Sh("core10", "c3 d3 e3 f3 c4 d4 e4 f4 d5 e5"), Sh("box3x3+x", "b2 c3 d3 e3 c4 d4 e4 c5 d5 e5")),
                    MakeCand("v7i_2_xd5_core_ccore", ["cross", "d5+2x"], Sh("core10", "c3 d3 e3 f3 c4 d4 e4 f4 d5 e5"), Sh("corner_core10", "b2 c2 d2 b3 c3 d3 b4 c4 d4 e5")),
                    MakeCand("v7j_2_xfish_core_box", ["cross", "fish"], Sh("core10", "c3 d3 e3 f3 c4 d4 e4 f4 d5 e5"), Sh("box3x3+x", "b2 c3 d3 e3 c4 d4 e4 c5 d5 e5")),
                    MakeCand("v7k_2_xanv_core_box", ["cross", "anvil"], Sh("core10", "c3 d3 e3 f3 c4 d4 e4 f4 d5 e5"), Sh("box3x3+x", "b2 c3 d3 e3 c4 d4 e4 c5 d5 e5")),
                    MakeCand("v7l_3_xc9d5_cbc", ["cross", "corner9", "d5+2x"], Sh("core10", "c3 d3 e3 f3 c4 d4 e4 f4 d5 e5"), Sh("box3x3+x", "b2 c3 d3 e3 c4 d4 e4 c5 d5 e5"), Sh("corner_core10", "b2 c2 d2 b3 c3 d3 b4 c4 d4 e5")),
                ],
                "replace3" => [
                    PatternSet.Stello16,
                    MakeCand("v7b_x_box3f6", ["cross"], Sh("box3x3+f6", "c3 d3 e3 c4 d4 e4 c5 d5 e5 f6")),
                    MakeCand("v7b2_x_core_wings", ["cross"], Sh("core_wings10", "c3 d3 e3 f3 c4 d4 e4 f4 c5 f5")),
                    MakeCand("v7m_2_xc9_b3f6_core", ["cross", "corner9"], Sh("box3x3+f6", "c3 d3 e3 c4 d4 e4 c5 d5 e5 f6"), Sh("core10", "c3 d3 e3 f3 c4 d4 e4 f4 d5 e5")),
                    MakeCand("v7n_2_xc9_b3f6_ccore", ["cross", "corner9"], Sh("box3x3+f6", "c3 d3 e3 c4 d4 e4 c5 d5 e5 f6"), Sh("corner_core10", "b2 c2 d2 b3 c3 d3 b4 c4 d4 e5")),
                    MakeCand("v7o_2_xd5_b3f6_ccore", ["cross", "d5+2x"], Sh("box3x3+f6", "c3 d3 e3 c4 d4 e4 c5 d5 e5 f6"), Sh("corner_core10", "b2 c2 d2 b3 c3 d3 b4 c4 d4 e5")),
                    MakeCand("v7p_2_xd5_b3f6_core", ["cross", "d5+2x"], Sh("box3x3+f6", "c3 d3 e3 c4 d4 e4 c5 d5 e5 f6"), Sh("core10", "c3 d3 e3 f3 c4 d4 e4 f4 d5 e5")),
                ],
                _ => [
                    MakeCand("v7b2_x_core_wings", ["cross"], Sh("core_wings10", "c3 d3 e3 f3 c4 d4 e4 f4 c5 f5")),
                    MakeCand("v7q_x_sweet16", ["cross"], Sh("sweet16_10", "c3 d3 e3 f3 c4 d4 e4 f4 c6 f6")),
                    MakeCand("v7r_2_xd5_cw_ccore", ["cross", "d5+2x"], Sh("core_wings10", "c3 d3 e3 f3 c4 d4 e4 f4 c5 f5"), Sh("corner_core10", "b2 c2 d2 b3 c3 d3 b4 c4 d4 e5")),
                    MakeCand("v7s_2_xd5_cw_b3f6", ["cross", "d5+2x"], Sh("core_wings10", "c3 d3 e3 f3 c4 d4 e4 f4 c5 f5"), Sh("box3x3+f6", "c3 d3 e3 c4 d4 e4 c5 d5 e5 f6")),
                    MakeCand("v7t_2_xc9_cw_ccore", ["cross", "corner9"], Sh("core_wings10", "c3 d3 e3 f3 c4 d4 e4 f4 c5 f5"), Sh("corner_core10", "b2 c2 d2 b3 c3 d3 b4 c4 d4 e5")),
                    MakeCand("v7u_2_xc9_cw_b3f6", ["cross", "corner9"], Sh("core_wings10", "c3 d3 e3 f3 c4 d4 e4 f4 c5 f5"), Sh("box3x3+f6", "c3 d3 e3 c4 d4 e4 c5 d5 e5 f6")),
                ],
            };

            var md = new StringBuilder();
            md.AppendLine($"### Phase 5.1 Validation-Only `stello16` Exact-64-Slot Replacement Audit ({DateTime.Now:yyyy-MM-dd HH:mm})");
            md.AppendLine();
            md.AppendLine($"Discs: `{string.Join(',', auditDiscs)}`, bg cap `{maxPerDiscs:N0}/d` + `{Path.GetFileName(extraDir)}` (`{string.Join(',', extraPrefixes)} @ {extraWeight}`), `mob2d={mob2d}`. Strict `Split.Validation` only.");
            md.AppendLine();
            md.AppendLine("| Candidate | Folded | 4-st Gzip (B) | Val RMSE (`Δ`) | Val MAE (`Δ`) | Val `d=0` Regret (`Δ`) | Val Rank (`Δ`) |");
            md.AppendLine("|---|---:|---:|---:|---:|---:|---:|");

            (double ValRmse, double ValMae, double Regret, double Rank, long Bytes) baseR = default;
            for (int ci = 0; ci < candidates.Length; ci++)
            {
                PatternSet cand = candidates[ci];
                Console.WriteLine($"  Candidate {ci + 1}/{candidates.Length}: {cand.Name}...");
                var folded = new FoldedIndex(cand);
                int weightCount = folded.Count + EvalWeights.MobilityWeightsPerStage + (mob2d ? EvalWeights.Mobility2DResidualsPerStage : 0);
                var stageW = new double[auditDiscs.Length][];
                var expandedW = new short[auditDiscs.Length][];
                var expandedMob = new short[auditDiscs.Length][];
                short[][]? expandedMob2d = mob2d ? new short[auditDiscs.Length][] : null;
                double sqSum = 0, maeSum = 0;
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
                    if (expandedMob2d is not null)
                    {
                        int off2d = folded.Count + EvalWeights.MobilityWeightsPerStage;
                        expandedMob2d[k] = Enumerable.Range(0, EvalWeights.Mobility2DResidualsPerStage)
                            .Select(i => (short)Math.Clamp(Math.Round(w[off2d + i] * 16, MidpointRounding.AwayFromZero), short.MinValue, short.MaxValue))
                            .ToArray();
                    }

                    sqSum += fit.ValidationMse * valEnc.Count;
                    maeSum += fit.ValidationMae * valEnc.Count;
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

                long bytes;
                using (var ms = new MemoryStream())
                {
                    new EvalWeights(cand, dummyStageOf, 16, expandedW, expandedMob, expandedMob2d).Write(ms);
                    bytes = ms.Length;
                }

                (double reg, double rank) = EvalValSiblingsRaw(cand, folded, stageW, valSibByDisc, mob2d, null);
                var cur = (Math.Sqrt(sqSum / Math.Max(1, valN)), maeSum / Math.Max(1, valN), reg, rank, bytes);
                if (ci == 0)
                {
                    baseR = cur;
                    md.AppendLine(string.Create(CultureInfo.InvariantCulture,
                        $"| `{cand.Name}` | {folded.Count:N0} | {bytes:N0} | {cur.Item1:0.0000} (—) | {cur.Item2:0.0000} (—) | {cur.Item3:0.000} (—) | {cur.Item4:0.00} % (—) |"));
                }
                else
                {
                    md.AppendLine(string.Create(CultureInfo.InvariantCulture,
                        $"| `{cand.Name}` | {folded.Count:N0} | {bytes:N0} | {cur.Item1:0.0000} ({cur.Item1 - baseR.ValRmse:+0.0000;-0.0000;0.0000}) | {cur.Item2:0.0000} ({cur.Item2 - baseR.ValMae:+0.0000;-0.0000;0.0000}) | {cur.Item3:0.000} ({cur.Item3 - baseR.Regret:+0.000;-0.000;0.000}) | {cur.Item4:0.00} % ({cur.Item4 - baseR.Rank:+0.00;-0.00;0.00} %) |"));
                }
            }

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
            File.WriteAllText(outPath, md.ToString());
            Console.WriteLine(md.ToString());
            Console.WriteLine($"Saved to {outPath} ({clock.Elapsed:h\\:mm\\:ss}).");
            return 0;
        }
        else if (mode == "features")
        {
            // Jointly train cheap scalar leaf features (+own_discs, +pot_mob, +both) on top of stello16 + 2D mobility,
            // strictly evaluated on Split.Validation.
            PatternSet set = PatternSet.Stello16;
            var folded = new FoldedIndex(set);
            const int discSlots = 65;
            const int potSlots = 36;
            int baseW = folded.Count + EvalWeights.MobilityWeightsPerStage + (mob2d ? EvalWeights.Mobility2DResidualsPerStage : 0);
            int[] baseFb = mob2d
                ? [.. folded.FeatureBase, folded.Count, folded.Count + EvalWeights.MobilitySlotsPerSide, folded.Count + EvalWeights.MobilityWeightsPerStage]
                : [.. folded.FeatureBase, folded.Count, folded.Count + EvalWeights.MobilitySlotsPerSide];

            // Build extended Encoded rows with all 3 extra columns: [ownDiscs, potOwn, potOpp] so we can mask cleanly.
            int[] extFb = [.. baseFb, baseW, baseW + discSlots, baseW + discSlots + potSlots];
            int extW = baseW + discSlots + 2 * potSlots;

            TrainCommand.Encoded BuildExt(List<TrainCommand.ScalarRow> rows, bool hasWeights)
            {
                var scores = new float[rows.Count];
                float[]? rW = hasWeights ? new float[rows.Count] : null;
                var enc = new TrainCommand.Encoded(rows.Count, extFb, scores, rW);
                int active = rows.Count >= 4096 ? workers : 1;
                Parallel.For(0, active, new ParallelOptions { MaxDegreeOfParallelism = active }, w =>
                {
                    Span<int> raw = stackalloc int[set.FeatureCount];
                    for (int i = w; i < rows.Count; i += active)
                    {
                        TrainCommand.ScalarRow r = rows[i];
                        Span<ushort> dst = enc.Row(i);
                        set.Indices(r.Own, r.Opponent, raw);
                        for (int f = 0; f < set.FeatureCount; f++) dst[f] = (ushort)(folded.Of(raw[f]) - extFb[f]);
                        int om = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(r.Own, r.Opponent)));
                        int pm = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(r.Opponent, r.Own)));
                        int idx = set.FeatureCount;
                        dst[idx++] = (ushort)om;
                        dst[idx++] = (ushort)pm;
                        if (mob2d) dst[idx++] = (ushort)(EvalWeights.CoarseMobBin(om) * EvalWeights.Mobility2DBins + EvalWeights.CoarseMobBin(pm));
                        dst[idx++] = (ushort)BitOperations.PopCount(r.Own);
                        ulong empty = ~(r.Own | r.Opponent);
                        dst[idx++] = (ushort)Math.Min(potSlots - 1, A2AuditCommand.PotentialMobility(r.Opponent, empty));
                        dst[idx++] = (ushort)Math.Min(potSlots - 1, A2AuditCommand.PotentialMobility(r.Own, empty));
                        scores[i] = r.Score;
                        if (rW is not null) rW[i] = r.Weight;
                    }
                });
                return enc;
            }

            var trainEnc = new TrainCommand.Encoded[auditDiscs.Length];
            var valEnc = new TrainCommand.Encoded[auditDiscs.Length];
            for (int k = 0; k < auditDiscs.Length; k++)
            {
                int d = auditDiscs[k];
                var tr = new List<TrainCommand.ScalarRow>();
                foreach (Sample s in TrainingData.Load(dataDir, Split.Train, d, maxPerDiscs))
                    tr.Add(new TrainCommand.ScalarRow(s.Own, s.Opponent, s.Score, 1.0f));
                TrainCommand.AppendLabeledRows(tr, extraDir, extraPrefixes, Split.Train, d, maxPerDiscs, (float)extraWeight);
                trainEnc[k] = BuildExt(tr, Math.Abs(extraWeight - 1.0) > 1e-6);

                var vr = new List<TrainCommand.ScalarRow>();
                TrainCommand.AppendLabeledRows(vr, extraDir, [valPrefix], Split.Validation, d, maxPerDiscs, 1.0f);
                valEnc[k] = BuildExt(vr, false);
            }

            (string Name, bool UseDisc, bool UsePot)[] arms =
            [
                ("stello16_mob2d_ctrl", false, false),
                ("stello16_mob2d_+own_discs", true, false),
                ("stello16_mob2d_+pot_mob", false, true),
                ("stello16_mob2d_+own_discs+pot_mob", true, true),
            ];

            var md = new StringBuilder();
            md.AppendLine($"### Phase 5.1 Validation-Only Joint Cheap-Leaf-Feature Audit ({DateTime.Now:yyyy-MM-dd HH:mm})");
            md.AppendLine();
            md.AppendLine($"Discs: `{string.Join(',', auditDiscs)}`, bg cap `{maxPerDiscs:N0}/d` + `{Path.GetFileName(extraDir)}` (`{string.Join(',', extraPrefixes)} @ {extraWeight}`), `mob2d={mob2d}`. Strict `Split.Validation` only.");
            md.AppendLine();
            md.AppendLine("| Arm | Val RMSE (`Δ`) | Val MAE (`Δ`) | Val `d=0` Regret (`Δ`) | Val Rank (`Δ`) |");
            md.AppendLine("|---|---:|---:|---:|---:|");

            (double Rmse, double Mae, double Reg, double Rank) baseF = default;
            int nFeat = extFb.Length;
            Span<int> raw = stackalloc int[set.FeatureCount];
            for (int ai = 0; ai < arms.Length; ai++)
            {
                var (armName, useDisc, usePot) = arms[ai];
                Console.WriteLine($"  Feature arm {ai + 1}/{arms.Length}: {armName}...");
                var mask = new bool[nFeat];
                mask[nFeat - 3] = !useDisc;
                mask[nFeat - 2] = !usePot;
                mask[nFeat - 1] = !usePot;
                var stageW = new double[auditDiscs.Length][];
                double sqSum = 0, maeSum = 0;
                long valN = 0;
                for (int k = 0; k < auditDiscs.Length; k++)
                {
                    (double[] w, _, _, TrainCommand.Fit fit) = TrainCommand.Fit1(extW, trainEnc[k], valEnc[k], null, cfg, null, null, mask);
                    stageW[k] = w;
                    sqSum += fit.ValidationMse * valEnc[k].Count;
                    maeSum += fit.ValidationMae * valEnc[k].Count;
                    valN += valEnc[k].Count;
                }

                // Evaluate Validation siblings including optional disc/pot features.
                double sumLoss = 0;
                int roots = 0;
                long pairsTotal = 0, pairsAgree = 0;
                int off2d = folded.Count + EvalWeights.MobilityWeightsPerStage;
                for (int k = 0; k < auditDiscs.Length; k++)
                {
                    double[] w = stageW[k];
                    foreach (SiblingGroup g in valSibByDisc[k])
                    {
                        int bestT = g.Children.Max(c => -c.ScoreCenti);
                        int bestIdx = 0;
                        double bestP = double.NegativeInfinity;
                        var preds = new double[g.Children.Length];
                        for (int j = 0; j < g.Children.Length; j++)
                        {
                            LabeledSample c = g.Children[j];
                            set.Indices(c.Own, c.Opponent, raw);
                            double pred = 0;
                            for (int f = 0; f < set.FeatureCount; f++) pred += w[folded.Of(raw[f])];
                            int om = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(c.Own, c.Opponent)));
                            int pm = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(c.Opponent, c.Own)));
                            pred += w[folded.Count + om] + w[folded.Count + EvalWeights.MobilitySlotsPerSide + pm];
                            if (mob2d) pred += w[off2d + EvalWeights.CoarseMobBin(om) * EvalWeights.Mobility2DBins + EvalWeights.CoarseMobBin(pm)];
                            if (useDisc) pred += w[baseW + BitOperations.PopCount(c.Own)];
                            if (usePot)
                            {
                                ulong empty = ~(c.Own | c.Opponent);
                                pred += w[baseW + discSlots + Math.Min(potSlots - 1, A2AuditCommand.PotentialMobility(c.Opponent, empty))];
                                pred += w[baseW + discSlots + potSlots + Math.Min(potSlots - 1, A2AuditCommand.PotentialMobility(c.Own, empty))];
                            }

                            preds[j] = -pred;
                            if (preds[j] > bestP) { bestP = preds[j]; bestIdx = j; }
                        }

                        sumLoss += (bestT - (-g.Children[bestIdx].ScoreCenti)) / 100.0;
                        roots++;
                        for (int a = 0; a < g.Children.Length; a++)
                        {
                            for (int b = a + 1; b < g.Children.Length; b++)
                            {
                                int gap = Math.Abs((-g.Children[a].ScoreCenti) - (-g.Children[b].ScoreCenti));
                                int minGap = Math.Max(100, g.Children[a].UncertaintyCenti + g.Children[b].UncertaintyCenti);
                                if (gap <= minGap) continue;
                                pairsTotal++;
                                if (((-g.Children[a].ScoreCenti) > (-g.Children[b].ScoreCenti)) == (preds[a] > preds[b]) && Math.Abs(preds[a] - preds[b]) > 1e-9)
                                    pairsAgree++;
                            }
                        }
                    }
                }

                var cur = (Math.Sqrt(sqSum / Math.Max(1, valN)), maeSum / Math.Max(1, valN), roots > 0 ? sumLoss / roots : 0, pairsTotal > 0 ? 100.0 * pairsAgree / pairsTotal : 0);
                if (ai == 0)
                {
                    baseF = cur;
                    md.AppendLine(string.Create(CultureInfo.InvariantCulture,
                        $"| `{armName}` | {cur.Item1:0.0000} (—) | {cur.Item2:0.0000} (—) | {cur.Item3:0.000} (—) | {cur.Item4:0.00} % (—) |"));
                }
                else
                {
                    md.AppendLine(string.Create(CultureInfo.InvariantCulture,
                        $"| `{armName}` | {cur.Item1:0.0000} ({cur.Item1 - baseF.Rmse:+0.0000;-0.0000;0.0000}) | {cur.Item2:0.0000} ({cur.Item2 - baseF.Mae:+0.0000;-0.0000;0.0000}) | {cur.Item3:0.000} ({cur.Item3 - baseF.Reg:+0.000;-0.000;0.000}) | {cur.Item4:0.00} % ({cur.Item4 - baseF.Rank:+0.00;-0.00;0.00} %) |"));
                }
            }

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
            File.WriteAllText(outPath, md.ToString());
            Console.WriteLine(md.ToString());
            Console.WriteLine($"Saved to {outPath} ({clock.Elapsed:h\\:mm\\:ss}).");
            return 0;
        }
        else
        {
            throw new ArgumentException("--mode must be loo, replace, or features.");
        }
    }

    public static int RunBenchGen(Options options)
    {
        options.Allow("data", "discs", "per-discs", "mid-depth", "exact-empties", "workers", "hash-bits");
        string repo = TrainerProgram.RepositoryFolder();
        string dataDir = options.Text("data") ?? Path.Combine(repo, "Training data", "stello-bin-v6");
        int[] discsList = (options.Text("discs") ?? "16,24,32,38,40,42,43,44,45,48,52")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.Parse(s, CultureInfo.InvariantCulture))
            .ToArray();
        int perDiscs = options.Number("per-discs", 400, 10, 50_000);
        int midDepth = options.Number("mid-depth", 16, 4, 24);
        int exactEmpties = options.Number("exact-empties", 20, 0, 26);
        int workers = options.Number("workers", Environment.ProcessorCount, 1, 256);
        int hashBits = options.Number("hash-bits", 20, 12, 26);

        Console.WriteLine($"bench-gen: midDepth={midDepth}, exactEmpties={exactEmpties}, perDiscs={perDiscs}, workers={workers}, hb={hashBits}");
        Console.WriteLine("| Discs | Empties | Effective mode | Pos | Elapsed (s) | Pos/s | Est. time for 250k pos |");
        Console.WriteLine("|---:|---:|---|---:|---:|---:|---:|");

        double totalSecFor250kAll = 0;
        foreach (int d in discsList)
        {
            Sample[] raw = TrainingData.Load(dataDir, Split.Train, d, perDiscs);
            if (raw.Length == 0) continue;
            var sw = Stopwatch.StartNew();
            Parallel.For(0, raw.Length, new ParallelOptions { MaxDegreeOfParallelism = workers },
                () => new SearchEngine(hashBits, SearchOptions.Default),
                (i, loopState, engine) =>
                {
                    _ = LabeledData.EvaluatePosition(engine, raw[i].Own, raw[i].Opponent, midDepth, Math.Min(14, midDepth), exactEmpties);
                    return engine;
                },
                _ => { });
            sw.Stop();
            double sec = sw.Elapsed.TotalSeconds;
            double rate = raw.Length / Math.Max(1e-6, sec);
            double est250k = 250_000.0 / rate;
            totalSecFor250kAll += est250k;
            int empties = 64 - d;
            string eff = empties <= exactEmpties ? $"exact ({empties}e)" : $"d{Math.Min(midDepth, Math.Max(1, empties - 9))}";
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"| {d} | {empties} | {eff} | {raw.Length} | {sec:0.00} | {rate:0.0} | {TimeSpan.FromSeconds(est250k):h\\:mm\\:ss} |"));
        }

        Console.WriteLine($"Sum across tested discs ({discsList.Length} slices @ 250k each): {TimeSpan.FromSeconds(totalSecFor250kAll):h\\:mm\\:ss}");
        return 0;
    }

    private static (double Regret, double Best1Pct, double Top3Pct, double RankAcc) EvaluateSiblings1Ply(
        List<SiblingGroup> groups, EvalWeights m, int workers)
    {
        if (groups.Count == 0) return (0, 0, 0, 0);
        double invU = 1.0 / m.UnitsPerDisc;
        double sumLoss = 0;
        int best1Hits = 0, top3Hits = 0;
        long pairsTotal = 0, pairsAgree = 0;
        object gate = new();

        Parallel.For(0, workers, new ParallelOptions { MaxDegreeOfParallelism = workers }, w =>
        {
            int first = groups.Count * w / workers;
            int last = groups.Count * (w + 1) / workers;
            double lLoss = 0;
            int lBest1 = 0, lTop3 = 0;
            long lPairs = 0, lAgree = 0;

            for (int i = first; i < last; i++)
            {
                LabeledSample[] ch = groups[i].Children;
                int bestT = int.MinValue;
                for (int j = 0; j < ch.Length; j++)
                {
                    int v = -ch[j].ScoreCenti;
                    if (v > bestT) bestT = v;
                }

                var pred = new double[ch.Length];
                int bestPIdx = 0;
                double bestPVal = double.NegativeInfinity;
                for (int j = 0; j < ch.Length; j++)
                {
                    pred[j] = -m.Evaluate(ch[j].Own, ch[j].Opponent) * invU;
                    if (pred[j] > bestPVal)
                    {
                        bestPVal = pred[j];
                        bestPIdx = j;
                    }
                }

                double loss = (bestT - (-ch[bestPIdx].ScoreCenti)) / 100.0;
                lLoss += loss;
                if (Math.Abs(loss) < 1e-6) lBest1++;

                // Top-3 check: does any of the model's top-3 predicted moves match an optimal teacher move?
                int betterPredThanBestT = int.MaxValue;
                for (int j = 0; j < ch.Length; j++)
                {
                    if (-ch[j].ScoreCenti == bestT)
                    {
                        int rank = 0;
                        for (int k = 0; k < ch.Length; k++)
                        {
                            if (pred[k] > pred[j] + 1e-9) rank++;
                        }

                        if (rank < betterPredThanBestT) betterPredThanBestT = rank;
                    }
                }

                if (betterPredThanBestT < 3) lTop3++;

                for (int a = 0; a < ch.Length; a++)
                {
                    for (int b = a + 1; b < ch.Length; b++)
                    {
                        int gap = Math.Abs((-ch[a].ScoreCenti) - (-ch[b].ScoreCenti));
                        int minGap = Math.Max(100, ch[a].UncertaintyCenti + ch[b].UncertaintyCenti);
                        if (gap <= minGap) continue;
                        lPairs++;
                        if (((-ch[a].ScoreCenti) > (-ch[b].ScoreCenti)) == (pred[a] > pred[b]) && Math.Abs(pred[a] - pred[b]) > 1e-9)
                        {
                            lAgree++;
                        }
                    }
                }
            }

            lock (gate)
            {
                sumLoss += lLoss;
                best1Hits += lBest1;
                top3Hits += lTop3;
                pairsTotal += lPairs;
                pairsAgree += lAgree;
            }
        });

        return (sumLoss / groups.Count, 100.0 * best1Hits / groups.Count, 100.0 * top3Hits / groups.Count,
            pairsTotal > 0 ? 100.0 * pairsAgree / pairsTotal : 0);
    }

    private static (double Regret, double Best1Pct) EvaluateSiblingsMinimax(
        List<SiblingGroup> groups, EvalWeights weights, SearchOptions opts, int depth, int workers)
    {
        double[] losses = new double[groups.Count];
        int[] hits = new int[groups.Count];
        Parallel.For(0, groups.Count, new ParallelOptions { MaxDegreeOfParallelism = workers },
            () => new SearchEngine(16, opts),
            (i, loopState, engine) =>
            {
                LabeledSample[] ch = groups[i].Children;
                int bestT = ch.Max(c => -c.ScoreCenti);
                int bestIdx = 0;
                double bestScore = double.NegativeInfinity;
                for (int j = 0; j < ch.Length; j++)
                {
                    double s;
                    if (depth <= 1)
                    {
                        s = -weights.Evaluate(ch[j].Own, ch[j].Opponent) / (double)weights.UnitsPerDisc;
                    }
                    else
                    {
                        ulong childLegal = Bitboards.LegalMoves(ch[j].Own, ch[j].Opponent);
                        if (childLegal == 0 || BitOperations.PopCount(childLegal) == 1)
                        {
                            (short passCenti, _, _, _, _) = LabeledData.EvaluatePosition(engine, ch[j].Own, ch[j].Opponent, depth - 1, depth - 1, 10);
                            s = -passCenti / 100.0;
                        }
                        else
                        {
                            engine.ClearHash();
                            SearchResult res = engine.Search(new Board(ch[j].Own, ch[j].Opponent), Player.Black, SearchLimits.FixedDepth(depth - 1));
                            (short c, _) = LabeledData.FromSearchResult(res);
                            s = -c / 100.0;
                        }
                    }

                    if (s > bestScore)
                    {
                        bestScore = s;
                        bestIdx = j;
                    }
                }

                losses[i] = (bestT - (-ch[bestIdx].ScoreCenti)) / 100.0;
                hits[i] = Math.Abs(losses[i]) < 1e-6 ? 1 : 0;
                return engine;
            },
            _ => { });

        return (losses.Average(), 100.0 * hits.Average());
    }

    private static (double Regret, double RankAcc) EvalValSiblingsRaw(
        PatternSet set,
        FoldedIndex folded,
        double[][] stageW,
        List<SiblingGroup>[] sibByDisc,
        bool mob2d,
        bool[]? mask)
    {
        double sumLoss = 0;
        int roots = 0;
        long pairsTotal = 0, pairsAgree = 0;
        Span<int> raw = stackalloc int[set.FeatureCount];
        int off2d = folded.Count + EvalWeights.MobilityWeightsPerStage;

        for (int k = 0; k < sibByDisc.Length; k++)
        {
            double[] w = stageW[k];
            foreach (SiblingGroup g in sibByDisc[k])
            {
                int bestT = g.Children.Max(c => -c.ScoreCenti);
                int bestIdx = 0;
                double bestP = double.NegativeInfinity;
                var preds = new double[g.Children.Length];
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
                    if (mob2d)
                    {
                        pred += w[off2d + EvalWeights.CoarseMobBin(om) * EvalWeights.Mobility2DBins + EvalWeights.CoarseMobBin(pm)];
                    }

                    preds[j] = -pred;
                    if (preds[j] > bestP)
                    {
                        bestP = preds[j];
                        bestIdx = j;
                    }
                }

                sumLoss += (bestT - (-g.Children[bestIdx].ScoreCenti)) / 100.0;
                roots++;

                for (int a = 0; a < g.Children.Length; a++)
                {
                    for (int b = a + 1; b < g.Children.Length; b++)
                    {
                        int gap = Math.Abs((-g.Children[a].ScoreCenti) - (-g.Children[b].ScoreCenti));
                        int minGap = Math.Max(100, g.Children[a].UncertaintyCenti + g.Children[b].UncertaintyCenti);
                        if (gap <= minGap) continue;
                        pairsTotal++;
                        if (((-g.Children[a].ScoreCenti) > (-g.Children[b].ScoreCenti)) == (preds[a] > preds[b]) && Math.Abs(preds[a] - preds[b]) > 1e-9)
                        {
                            pairsAgree++;
                        }
                    }
                }
            }
        }

        return (roots > 0 ? sumLoss / roots : 0, pairsTotal > 0 ? 100.0 * pairsAgree / pairsTotal : 0);
    }

    private static int[] ParseOptionalDepths(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        return text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) && v is >= 1 and <= 12
                ? v
                : throw new ArgumentException($"Invalid depth '{s}'"))
            .Distinct()
            .Order()
            .ToArray();
    }
}
