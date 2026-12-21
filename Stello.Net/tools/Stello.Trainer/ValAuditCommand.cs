using System.Buffers.Binary;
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

        if (!Directory.Exists(valDir))
        {
            throw new DirectoryNotFoundException($"eval-val: --val-dir does not exist: {valDir}");
        }

        if (maxSibPerDiscs > 0 && !Directory.Exists(sibDir))
        {
            throw new DirectoryNotFoundException($"eval-val: --sib-dir does not exist: {sibDir}");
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

        if (valSamples.Count == 0)
        {
            throw new InvalidDataException($"eval-val: loaded 0 Validation samples from '{valDir}' (prefixes={string.Join(',', valPrefixes)}).");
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

            if (sibGroups.Count == 0)
            {
                throw new InvalidDataException($"eval-val: loaded 0 Validation sibling groups from '{sibDir}' (--max-sib-per-discs={maxSibPerDiscs}).");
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
                foreach (int depth in depths)
                {
                    (double dReg, double dBest) = EvaluateSiblingsMinimax(minimaxSample, m, depth, workers);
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
        options.Allow("mode", "data", "extra-data", "extra-prefix", "extra-weight", "extra-dirs",
            "siblings-dirs", "pair-weight", "dedup", "val-lab-data", "val-lab-prefix", "sib-val-dirs",
            "exclude-splits", "exclude-boards", "bg-weight", "preserve-ref-mass",
            "max-per-discs", "discs", "workers", "out", "val-prefix", "mob2d", "loops", "rate",
            "patience", "prior", "min-appear", "lr-mode");
        string repo = TrainerProgram.RepositoryFolder();
        string mode = (options.Text("mode") ?? "loo").ToLowerInvariant();
        string dataDir = options.Text("data") ?? Path.Combine(repo, "Training data", "stello-bin-v6");
        string? extraDataOpt = options.Text("extra-data");
        string[] extraPrefixes = (options.Text("extra-prefix") ?? "new,self,sib").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        double extraWeight = double.Parse(options.Text("extra-weight") ?? "4.0", CultureInfo.InvariantCulture);
        TrainCommand.ExtraSourceSpec[] extraDirs = TrainCommand.ParseExtraDirs(options.Text("extra-dirs"), extraPrefixes, extraWeight);
        TrainCommand.SibSourceSpec[] siblingsDirs = TrainCommand.ParseSiblingsDirs(options.Text("siblings-dirs"));
        double pairWeight = double.Parse(options.Text("pair-weight") ?? "0.0", CultureInfo.InvariantCulture);
        bool dedupBest = (options.Text("dedup") ?? (extraDirs.Length > 0 ? "best" : "off")).ToLowerInvariant() switch
        {
            "off" => false,
            "best" or "on" => true,
            _ => throw new ArgumentException("--dedup must be off or best."),
        };
        string? extraDir = extraDirs.Length > 0
            ? extraDataOpt
            : (extraDataOpt ?? Path.Combine(repo, "Training data", "stello-v6-flagship"));
        string valPrefix = options.Text("val-lab-prefix") ?? options.Text("val-prefix") ?? "new";
        string? valLabData = options.Text("val-lab-data") ?? extraDir;
        string sibValDirsArg = options.Text("sib-val-dirs") ?? extraDir ?? (extraDirs.Length > 0 ? extraDirs[0].Dir : Path.Combine(repo, "Training data", "stello-v6-flagship"));
        bool excludeSplits = (options.Text("exclude-splits") ?? "off").ToLowerInvariant() switch
        {
            "off" => false,
            "on" or "auto" or "test,mpc" => true,
            _ => throw new ArgumentException("--exclude-splits must be off, on, auto, or test,mpc."),
        };
        HashSet<BoardKey>? extraExcludedBoards = options.Text("exclude-boards") is { } ebPath
            ? Provenance.LoadExcludedBoardKeys(ebPath.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            : null;
        double bgWeight = double.Parse(options.Text("bg-weight") ?? "1.0", CultureInfo.InvariantCulture);
        bool preserveRefMass = (options.Text("preserve-ref-mass") ?? "off").Equals("on", StringComparison.OrdinalIgnoreCase);

        int maxPerDiscs = options.Number("max-per-discs", 2_000_000, 1000, 20_000_000);
        int[] auditDiscs = (options.Text("discs") ?? "16,26,36,46")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.Parse(s, CultureInfo.InvariantCulture))
            .ToArray();
        bool mob2d = !(options.Text("mob2d") ?? "on").Equals("off", StringComparison.OrdinalIgnoreCase);
        int loops = options.Number("loops", 1000, 1, 10_000);
        double rate = double.Parse(options.Text("rate") ?? "0.15", CultureInfo.InvariantCulture);
        int patience = options.Number("patience", 15, 1, 1000);
        double prior = double.Parse(options.Text("prior") ?? "1.0", CultureInfo.InvariantCulture);
        int minAppear = options.Number("min-appear", 10, 0, 1_000_000);
        bool egaroucidLr = (options.Text("lr-mode") ?? "egaroucid").Equals("egaroucid", StringComparison.OrdinalIgnoreCase);
        int workers = options.Number("workers", Environment.ProcessorCount, 1, 256);
        string outPath = options.Text("out") ?? Path.Combine(repo, "Plans", "benchmark-results", $"p51_audit_stello16_{mode}.md");
        string sourceDesc = extraDirs.Length > 0
            ? $"extra-dirs={extraDirs.Length}, dedup={(dedupBest ? "best" : "off")}, sibDirs={siblingsDirs.Length} (pairW={pairWeight})"
            : $"{Path.GetFileName(extraDir)} ({string.Join(',', extraPrefixes)} @ {extraWeight})";

        var clock = Stopwatch.StartNew();
        string[] sibValDirs = sibValDirsArg.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var valSibByDisc = new List<SiblingGroup>[auditDiscs.Length];
        for (int k = 0; k < auditDiscs.Length; k++)
        {
            var seenParent = new HashSet<ulong>();
            var list = new List<SiblingGroup>();
            foreach (string sdir in sibValDirs)
            {
                foreach (SiblingGroup g in LabeledData.ReadAllSibShards(sdir, "sib", Split.Validation, auditDiscs[k], 500))
                {
                    if (g.Children.Length < 2) continue;
                    ulong pOcc = (g.Children[0].Own | g.Children[0].Opponent) & (g.Children[1].Own | g.Children[1].Opponent);
                    if (seenParent.Add(pOcc))
                    {
                        list.Add(g);
                    }
                }
            }

            valSibByDisc[k] = list;
        }

        var cfg = new TrainCommand.TrainConfig(
            dataDir, maxPerDiscs, 6, 58, 0, loops, rate, prior, patience, workers, 16, minAppear, true,
            null, ["new"], extraDir, extraPrefixes, extraWeight, valLabData, valPrefix,
            null, "sib", pairWeight, 1.0, null, egaroucidLr, false, false,
            "off", 0.0, 20.0, -1, prior, mob2d, 100.0, 0,
            ExcludeSplits: excludeSplits,
            ExtraDirs: extraDirs.Length > 0 ? extraDirs : null,
            DedupBest: dedupBest,
            ExcludedBoards: extraExcludedBoards,
            BgWeight: bgWeight,
            PreserveRefMass: preserveRefMass,
            SiblingsDirs: siblingsDirs.Length > 0 ? siblingsDirs : null);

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
                int m2Start = mob2d ? folded.Count + EvalWeights.MobilityWeightsPerStage : -1;
                int m2End = mob2d ? m2Start + EvalWeights.Mobility2DResidualsPerStage : -1;
                for (int k = 0; k < auditDiscs.Length; k++)
                {
                    (double[] w, _, _, TrainCommand.Fit fit) = TrainCommand.Fit1(weightCount, trainEnc[k], valEnc[k], null, cfg, null, null, mask, m2Start, m2End);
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

                int m2Start = mob2d ? folded.Count + EvalWeights.MobilityWeightsPerStage : -1;
                int m2End = mob2d ? m2Start + EvalWeights.Mobility2DResidualsPerStage : -1;
                for (int k = 0; k < auditDiscs.Length; k++)
                {
                    int d = auditDiscs[k];
                    TrainCommand.Encoded trainEnc = TrainCommand.LoadTrainEncoded(folded, [d], cfg);
                    TrainCommand.Encoded valEnc = TrainCommand.LoadValidationEncoded(folded, [d], cfg);
                    (double[] w, _, _, TrainCommand.Fit fit) = TrainCommand.Fit1(weightCount, trainEnc, valEnc, null, cfg, mob2dStart: m2Start, mob2dEnd: m2End);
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
                var ledger = new TrainCommand.StageLedger();
                List<TrainCommand.ScalarRow> tr = TrainCommand.LoadTrainScalarRows([d], cfg, out bool hasW, ledger);
                trainEnc[k] = BuildExt(tr, hasW);
                List<TrainCommand.ScalarRow> vr = TrainCommand.LoadValidationScalarRows([d], cfg);
                valEnc[k] = BuildExt(vr, false);
                Console.WriteLine($"  features load d={d}: train={tr.Count:N0} (mass={ledger.ScalarMass:0.0}), val={vr.Count:N0}, valSib={valSibByDisc[k].Count:N0}");
            }

            (string Name, bool UseDisc, bool UsePot)[] arms =
            [
                ("stello16_mob2d_ctrl", false, false),
                ("stello16_mob2d_+own_discs", true, false),
                ("stello16_mob2d_+pot_mob", false, true),
                ("stello16_mob2d_+own_discs+pot_mob", true, true),
            ];

            var md = new StringBuilder();
            md.AppendLine($"### SP05 Validation-Only Joint Cheap-Leaf-Feature Audit ({DateTime.Now:yyyy-MM-dd HH:mm})");
            md.AppendLine();
            md.AppendLine($"Discs: `{string.Join(',', auditDiscs)}`, bg cap `{maxPerDiscs:N0}/d`, {sourceDesc}, `mob2d={mob2d}` (`mob2dStart={folded.Count + EvalWeights.MobilityWeightsPerStage}`, `mob2dEnd={folded.Count + EvalWeights.MobilityWeightsPerStage + EvalWeights.Mobility2DResidualsPerStage}`). Strict `Split.Validation` only (`{valEnc.Sum(v => v.Count):N0}` static pos, `{valSibByDisc.Sum(x => x.Count):N0}` sib roots).");
            md.AppendLine();
            md.AppendLine("| Arm | Float RMSE (`Δ`) | Float MAE (`Δ`) | Quant(`u=16`) RMSE (`Δ`) | Quant(`u=16`) MAE (`Δ`) | Quant `d=0` Regret (`Δ`) | Quant Rank (`Δ`) | Float `d=0` Regret |");
            md.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|");

            var perDiscSb = new StringBuilder();
            perDiscSb.AppendLine();
            perDiscSb.AppendLine("#### Per-Disc Quantized (`u=16`) Val MAE");
            perDiscSb.AppendLine("| Arm |" + string.Concat(auditDiscs.Select(d => $" d={d} |")));
            perDiscSb.AppendLine("|---|" + string.Concat(auditDiscs.Select(_ => "---:|")));

            (double fRmse, double fMae, double qRmse, double qMae, double qReg, double qRank) baseF = default;
            int nFeat = extFb.Length;
            double[] errScratch = new double[workers * 2];
            for (int ai = 0; ai < arms.Length; ai++)
            {
                var (armName, useDisc, usePot) = arms[ai];
                Console.WriteLine($"  Feature arm {ai + 1}/{arms.Length}: {armName}...");
                var mask = new bool[nFeat];
                mask[nFeat - 3] = !useDisc;
                mask[nFeat - 2] = !usePot;
                mask[nFeat - 1] = !usePot;
                var stageW = new double[auditDiscs.Length][];
                var stageQ = new double[auditDiscs.Length][];
                double fSqSum = 0, fMaeSum = 0, qSqSum = 0, qMaeSum = 0;
                long valN = 0;
                var discQMaes = new double[auditDiscs.Length];
                int m2Start = mob2d ? folded.Count + EvalWeights.MobilityWeightsPerStage : -1;
                int m2End = mob2d ? m2Start + EvalWeights.Mobility2DResidualsPerStage : -1;
                for (int k = 0; k < auditDiscs.Length; k++)
                {
                    (double[] w, _, _, TrainCommand.Fit fit) = TrainCommand.Fit1(extW, trainEnc[k], valEnc[k], null, cfg, null, null, mask, m2Start, m2End);
                    double[] qw = QuantizeWeights(w, 16);
                    stageW[k] = w;
                    stageQ[k] = qw;
                    fSqSum += fit.ValidationMse * valEnc[k].Count;
                    fMaeSum += fit.ValidationMae * valEnc[k].Count;
                    (double qMse, double qMaeD) = TrainCommand.Error(qw, valEnc[k], workers, errScratch, null, mask);
                    qSqSum += qMse * valEnc[k].Count;
                    qMaeSum += qMaeD * valEnc[k].Count;
                    discQMaes[k] = qMaeD;
                    valN += valEnc[k].Count;
                    Console.WriteLine($"    {armName} d={auditDiscs[k]}: loops={fit.Loops}, floatMAE={fit.ValidationMae:0.0000}, quantMAE={qMaeD:0.0000}");
                }

                (double fReg, _) = EvalFeatureSiblings(set, folded, stageW, valSibByDisc, mob2d, baseW, discSlots, potSlots, useDisc, usePot);
                (double qReg, double qRank) = EvalFeatureSiblings(set, folded, stageQ, valSibByDisc, mob2d, baseW, discSlots, potSlots, useDisc, usePot);

                var cur = (Math.Sqrt(fSqSum / Math.Max(1, valN)), fMaeSum / Math.Max(1, valN),
                    Math.Sqrt(qSqSum / Math.Max(1, valN)), qMaeSum / Math.Max(1, valN), qReg, qRank);
                if (ai == 0)
                {
                    baseF = cur;
                    md.AppendLine(string.Create(CultureInfo.InvariantCulture,
                        $"| `{armName}` | {cur.Item1:0.0000} (—) | {cur.Item2:0.0000} (—) | {cur.Item3:0.0000} (—) | {cur.Item4:0.0000} (—) | {cur.Item5:0.000} (—) | {cur.Item6:0.00}% (—) | {fReg:0.000} |"));
                }
                else
                {
                    md.AppendLine(string.Create(CultureInfo.InvariantCulture,
                        $"| `{armName}` | {cur.Item1:0.0000} ({cur.Item1 - baseF.fRmse:+0.0000;-0.0000;0.0000}) | {cur.Item2:0.0000} ({cur.Item2 - baseF.fMae:+0.0000;-0.0000;0.0000}) | {cur.Item3:0.0000} ({cur.Item3 - baseF.qRmse:+0.0000;-0.0000;0.0000}) | {cur.Item4:0.0000} ({cur.Item4 - baseF.qMae:+0.0000;-0.0000;0.0000}) | {cur.Item5:0.000} ({cur.Item5 - baseF.qReg:+0.000;-0.000;0.000}) | {cur.Item6:0.00}% ({cur.Item6 - baseF.qRank:+0.00;-0.00;0.00}%) | {fReg:0.000} |"));
                }

                perDiscSb.AppendLine($"| `{armName}` |" + string.Concat(discQMaes.Select(x => string.Create(CultureInfo.InvariantCulture, $" {x:0.0000} |"))) );
            }

            md.Append(perDiscSb);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
            File.WriteAllText(outPath, md.ToString());
            Console.WriteLine(md.ToString());
            Console.WriteLine($"Saved to {outPath} ({clock.Elapsed:h\\:mm\\:ss}).");
            return 0;
        }
        else if (mode == "sp05-subst")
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

            PatternSet[] candidates =
            [
                PatternSet.Stello16,
                MakeCand("stello16_cw", ["cross"], Sh("core_wings10", "c3 d3 e3 f3 c4 d4 e4 f4 c5 f5")),
                MakeCand("stello16_cc", ["d5+2x"], Sh("corner_core10", "b2 c2 d2 b3 c3 d3 b4 c4 d4 e5")),
                PatternSet.Stello17,
            ];

            var md = new StringBuilder();
            md.AppendLine($"### SP05 Stage 3 Isolated `stello17` Substitution Screen ({DateTime.Now:yyyy-MM-dd HH:mm})");
            md.AppendLine();
            md.AppendLine($"Discs: `{string.Join(',', auditDiscs)}`, bg cap `{maxPerDiscs:N0}/d`, {sourceDesc}, `mob2d={mob2d}`, quantized `u=16`. Strict `Split.Validation` only (`{valSibByDisc.Sum(x => x.Count):N0}` sib roots).");
            md.AppendLine();
            md.AppendLine("| Candidate | Folded | 60-st RAM (MiB) | 7-st Gzip (B) | `[minW, maxW]` (`vpaddw`) | Quant RMSE (`Δ`) | Quant MAE (`Δ`) | Quant `d=0` Regret (`Δ`) | Quant Rank (`Δ`) | Late(`d>=38`) C/X Regret (`Δ`) |");
            md.AppendLine("|---|---:|---:|---:|---|---:|---:|---:|---:|---:|");

            var perDiscMaeSb = new StringBuilder();
            perDiscMaeSb.AppendLine();
            perDiscMaeSb.AppendLine("#### Per-Disc Quantized (`u=16`) Val MAE");
            perDiscMaeSb.AppendLine("| Candidate |" + string.Concat(auditDiscs.Select(d => $" d={d} |")));
            perDiscMaeSb.AppendLine("|---|" + string.Concat(auditDiscs.Select(_ => "---:|")));

            var perDiscRegSb = new StringBuilder();
            perDiscRegSb.AppendLine();
            perDiscRegSb.AppendLine("#### Per-Disc Quantized (`u=16`) Val `d=0` Regret");
            perDiscRegSb.AppendLine("| Candidate |" + string.Concat(auditDiscs.Select(d => $" d={d} |")));
            perDiscRegSb.AppendLine("|---|" + string.Concat(auditDiscs.Select(_ => "---:|")));

            (double qRmse, double qMae, double qReg, double qRank, double cxReg) baseS = default;
            double[] errScratch = new double[workers * 2];

            for (int ci = 0; ci < candidates.Length; ci++)
            {
                PatternSet cand = candidates[ci];
                Console.WriteLine($"  Substitution {ci + 1}/{candidates.Length}: {cand.Name} (slots={cand.FeatureCount}, rawSize={cand.RawSize:N0})...");
                var folded = new FoldedIndex(cand);
                int weightCount = folded.Count + EvalWeights.MobilityWeightsPerStage + (mob2d ? EvalWeights.Mobility2DResidualsPerStage : 0);
                var stageQ = new double[auditDiscs.Length][];
                var expandedW = new short[auditDiscs.Length][];
                var expandedMob = new short[auditDiscs.Length][];
                short[][]? expandedMob2d = mob2d ? new short[auditDiscs.Length][] : null;
                double qSqSum = 0, qMaeSum = 0;
                long valN = 0;
                int minW = 0, maxW = 0;
                var discQMaes = new double[auditDiscs.Length];
                var discQRegs = new double[auditDiscs.Length];

                int m2Start = mob2d ? folded.Count + EvalWeights.MobilityWeightsPerStage : -1;
                int m2End = mob2d ? m2Start + EvalWeights.Mobility2DResidualsPerStage : -1;
                for (int k = 0; k < auditDiscs.Length; k++)
                {
                    int d = auditDiscs[k];
                    var ledger = new TrainCommand.StageLedger();
                    TrainCommand.Encoded trainEnc = TrainCommand.LoadTrainEncoded(folded, [d], cfg, ledger);
                    TrainCommand.Encoded valEnc = TrainCommand.LoadValidationEncoded(folded, [d], cfg);
                    TrainCommand.SiblingPairData? sibData = (cfg.SiblingsDirs is { Length: > 0 } && cfg.PairWeight > 0)
                        ? TrainCommand.LoadSiblingPairData(folded, [d], cfg, ledger)
                        : null;
                    (double[] w, _, _, TrainCommand.Fit fit) = TrainCommand.Fit1(weightCount, trainEnc, valEnc, sibData, cfg, mob2dStart: m2Start, mob2dEnd: m2End);
                    double[] qw = QuantizeWeights(w, 16);
                    stageQ[k] = qw;
                    expandedW[k] = folded.Expand(w, 16);
                    for (int j = 0; j < expandedW[k].Length; j++)
                    {
                        if (expandedW[k][j] < minW) minW = expandedW[k][j];
                        if (expandedW[k][j] > maxW) maxW = expandedW[k][j];
                    }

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

                    (double qMse, double qMaeD) = TrainCommand.Error(qw, valEnc, workers, errScratch);
                    qSqSum += qMse * valEnc.Count;
                    qMaeSum += qMaeD * valEnc.Count;
                    valN += valEnc.Count;
                    discQMaes[k] = qMaeD;
                    (double dReg, _) = EvalValSiblingsRaw(cand, folded, [qw], [valSibByDisc[k]], mob2d, null);
                    discQRegs[k] = dReg;
                    Console.WriteLine($"    {cand.Name} d={d}: train={trainEnc.Count:N0}, loops={fit.Loops}, quantMAE={qMaeD:0.0000}, d0Reg={dReg:0.000} | {ledger.FormatSummary()}");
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

                bool vpaddwSafe = minW * 8 >= -32768 && maxW * 8 <= 32767;
                double ramMiB = cand.RawSize * 60.0 * 2.0 / (1024.0 * 1024.0);
                (double qReg, double qRank, double lateCxReg, int lateCxN) = EvalValSiblingsWithCornerX(cand, folded, stageQ, valSibByDisc, auditDiscs, mob2d);
                var cur = (Math.Sqrt(qSqSum / Math.Max(1, valN)), qMaeSum / Math.Max(1, valN), qReg, qRank, lateCxReg);

                if (ci == 0)
                {
                    baseS = cur;
                    md.AppendLine(string.Create(CultureInfo.InvariantCulture,
                        $"| `{cand.Name}` | {folded.Count:N0} | {ramMiB:0.0} | {bytes:N0} | `[{minW}, {maxW}]` ({(vpaddwSafe ? "OK" : "NO")}) | {cur.Item1:0.0000} (—) | {cur.Item2:0.0000} (—) | {cur.Item3:0.000} (—) | {cur.Item4:0.00}% (—) | {cur.Item5:0.000} (n={lateCxN}) |"));
                }
                else
                {
                    md.AppendLine(string.Create(CultureInfo.InvariantCulture,
                        $"| `{cand.Name}` | {folded.Count:N0} | {ramMiB:0.0} | {bytes:N0} | `[{minW}, {maxW}]` ({(vpaddwSafe ? "OK" : "NO")}) | {cur.Item1:0.0000} ({cur.Item1 - baseS.qRmse:+0.0000;-0.0000;0.0000}) | {cur.Item2:0.0000} ({cur.Item2 - baseS.qMae:+0.0000;-0.0000;0.0000}) | {cur.Item3:0.000} ({cur.Item3 - baseS.qReg:+0.000;-0.000;0.000}) | {cur.Item4:0.00}% ({cur.Item4 - baseS.qRank:+0.00;-0.00;0.00}%) | {cur.Item5:0.000} ({cur.Item5 - baseS.cxReg:+0.000;-0.000;0.000}, n={lateCxN}) |"));
                }

                perDiscMaeSb.AppendLine($"| `{cand.Name}` |" + string.Concat(discQMaes.Select(x => string.Create(CultureInfo.InvariantCulture, $" {x:0.0000} |"))));
                perDiscRegSb.AppendLine($"| `{cand.Name}` |" + string.Concat(discQRegs.Select(x => string.Create(CultureInfo.InvariantCulture, $" {x:0.000} |"))));
            }

            md.Append(perDiscMaeSb);
            md.Append(perDiscRegSb);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
            File.WriteAllText(outPath, md.ToString());
            Console.WriteLine(md.ToString());
            Console.WriteLine($"Saved to {outPath} ({clock.Elapsed:h\\:mm\\:ss}).");
            return 0;
        }
        else if (mode == "sp05-oof-aux")
        {
            static PatternShape Sh(string name, string sqs) =>
                new(name, sqs.Split(' ').Select(t => Square.Parse(t).Index).ToArray());

            PatternSet studentSet = PatternSet.Stello16;
            PatternSet teacherSet = new("stello18_teacher",
                [.. PatternSet.Stello16.Shapes,
                 Sh("core_wings10", "c3 d3 e3 f3 c4 d4 e4 f4 c5 f5"),
                 Sh("corner_core10", "b2 c2 d2 b3 c3 d3 b4 c4 d4 e5")]);
            if (teacherSet.FeatureCount != 72)
            {
                throw new InvalidOperationException($"Expected 72 teacher features, got {teacherSet.FeatureCount}.");
            }

            var studentFolded = new FoldedIndex(studentSet);
            var teacherFolded = new FoldedIndex(teacherSet);
            int studentW = studentFolded.Count + EvalWeights.MobilityWeightsPerStage + (mob2d ? EvalWeights.Mobility2DResidualsPerStage : 0);
            int teacherW = teacherFolded.Count + EvalWeights.MobilityWeightsPerStage + (mob2d ? EvalWeights.Mobility2DResidualsPerStage : 0);
            int sM2Start = mob2d ? studentFolded.Count + EvalWeights.MobilityWeightsPerStage : -1;
            int sM2End = mob2d ? sM2Start + EvalWeights.Mobility2DResidualsPerStage : -1;
            int tM2Start = mob2d ? teacherFolded.Count + EvalWeights.MobilityWeightsPerStage : -1;
            int tM2End = mob2d ? tM2Start + EvalWeights.Mobility2DResidualsPerStage : -1;

            (string Name, double BgAlpha, double DeepAlpha)[] arms =
            [
                ("s16_ctrl", 0.0, 0.0),
                ("s16_oof_bg25", 0.25, 0.0),
                ("s16_oof_bg50", 0.50, 0.0),
                ("s16_oof_heur15", 0.15, 0.15),
            ];

            var armStageQ = new double[arms.Length][][];
            var armDiscMae = new double[arms.Length][];
            var armDiscReg = new double[arms.Length][];
            var armSqSum = new double[arms.Length];
            var armMaeSum = new double[arms.Length];
            long totalValN = 0;
            for (int a = 0; a < arms.Length; a++)
            {
                armStageQ[a] = new double[auditDiscs.Length][];
                armDiscMae[a] = new double[auditDiscs.Length];
                armDiscReg[a] = new double[auditDiscs.Length];
            }

            var teacherNotes = new List<string>();
            double[] errScratch = new double[workers * 2];

            for (int k = 0; k < auditDiscs.Length; k++)
            {
                int d = auditDiscs[k];
                Console.WriteLine($"  OOF Aux d={d}: loading rows with lockstep .prov family hashes...");
                List<(TrainCommand.ScalarRow Row, ulong FamilyHash, byte KindPriority)> rowsWithFam = LoadTrainScalarRowsWithFamily(d, cfg);
                TrainCommand.Encoded valTeacher = TrainCommand.LoadValidationEncoded(teacherFolded, [d], cfg);
                TrainCommand.Encoded valStudent = TrainCommand.LoadValidationEncoded(studentFolded, [d], cfg);
                TrainCommand.SiblingPairData? sibStudent = (cfg.SiblingsDirs is { Length: > 0 } && cfg.PairWeight > 0)
                    ? TrainCommand.LoadSiblingPairData(studentFolded, [d], cfg)
                    : null;
                totalValN += valStudent.Count;

                var fold0 = new List<TrainCommand.ScalarRow>(rowsWithFam.Count / 2 + 1024);
                var fold1 = new List<TrainCommand.ScalarRow>(rowsWithFam.Count / 2 + 1024);
                var fam0 = new HashSet<ulong>();
                var fam1 = new HashSet<ulong>();
                for (int i = 0; i < rowsWithFam.Count; i++)
                {
                    var item = rowsWithFam[i];
                    if ((item.FamilyHash & 1UL) == 0)
                    {
                        fold0.Add(item.Row);
                        fam0.Add(item.FamilyHash);
                    }
                    else
                    {
                        fold1.Add(item.Row);
                        fam1.Add(item.FamilyHash);
                    }
                }

                if (fam0.Overlaps(fam1))
                {
                    throw new InvalidDataException($"Fold 0 and Fold 1 share ply-8 families on d={d}!");
                }

                Console.WriteLine($"    d={d}: total={rowsWithFam.Count:N0}, fold0={fold0.Count:N0} ({fam0.Count:N0} fam), fold1={fold1.Count:N0} ({fam1.Count:N0} fam), overlap=0");

                TrainCommand.Encoded tEnc0 = TrainCommand.EncodeScalarRows(teacherFolded, fold0, true, cfg.Mobility, workers, mob2d);
                TrainCommand.Encoded tEnc1 = TrainCommand.EncodeScalarRows(teacherFolded, fold1, true, cfg.Mobility, workers, mob2d);
                (double[] wT0, _, _, TrainCommand.Fit fitT0) = TrainCommand.Fit1(teacherW, tEnc0, valTeacher, null, cfg, mob2dStart: tM2Start, mob2dEnd: tM2End);
                (double[] wT1, _, _, TrainCommand.Fit fitT1) = TrainCommand.Fit1(teacherW, tEnc1, valTeacher, null, cfg, mob2dStart: tM2Start, mob2dEnd: tM2End);
                Console.WriteLine($"    stello18_teacher d={d}: fold0 valMAE={fitT0.ValidationMae:0.0000} ({fitT0.Loops} loops), fold1 valMAE={fitT1.ValidationMae:0.0000} ({fitT1.Loops} loops)");
                teacherNotes.Add(string.Create(CultureInfo.InvariantCulture, $"d={d}: f0={fitT0.ValidationMae:0.0000}, f1={fitT1.ValidationMae:0.0000}"));

                // Predict OOF: wT0 predicts fold1, wT1 predicts fold0.
                float[] oofFold1 = PredictClamped(wT0, tEnc1, workers);
                float[] oofFold0 = PredictClamped(wT1, tEnc0, workers);
                var oofPreds = new float[rowsWithFam.Count];
                int i0 = 0, i1 = 0;
                for (int i = 0; i < rowsWithFam.Count; i++)
                {
                    oofPreds[i] = (rowsWithFam[i].FamilyHash & 1UL) == 0 ? oofFold0[i0++] : oofFold1[i1++];
                }

                // Encode student feature matrix once; update Scores in-place per arm!
                var baseRows = new List<TrainCommand.ScalarRow>(rowsWithFam.Count);
                for (int i = 0; i < rowsWithFam.Count; i++) baseRows.Add(rowsWithFam[i].Row);
                TrainCommand.Encoded sEnc = TrainCommand.EncodeScalarRows(studentFolded, baseRows, true, cfg.Mobility, workers, mob2d);

                for (int a = 0; a < arms.Length; a++)
                {
                    double bgA = arms[a].BgAlpha;
                    double dpA = arms[a].DeepAlpha;
                    for (int i = 0; i < rowsWithFam.Count; i++)
                    {
                        float orig = rowsWithFam[i].Row.Score;
                        byte kp = rowsWithFam[i].KindPriority;
                        if (kp == 1 && bgA > 0)
                            sEnc.Scores[i] = (float)((1.0 - bgA) * orig + bgA * oofPreds[i]);
                        else if (kp == 3 && dpA > 0)
                            sEnc.Scores[i] = (float)((1.0 - dpA) * orig + dpA * oofPreds[i]);
                        else
                            sEnc.Scores[i] = orig;
                    }

                    (double[] wS, _, _, TrainCommand.Fit fitS) = TrainCommand.Fit1(studentW, sEnc, valStudent, sibStudent, cfg, mob2dStart: sM2Start, mob2dEnd: sM2End);
                    double[] qS = QuantizeWeights(wS, 16);
                    armStageQ[a][k] = qS;
                    (double qMse, double qMaeD) = TrainCommand.Error(qS, valStudent, workers, errScratch);
                    armSqSum[a] += qMse * valStudent.Count;
                    armMaeSum[a] += qMaeD * valStudent.Count;
                    armDiscMae[a][k] = qMaeD;
                    (double dReg, _) = EvalValSiblingsRaw(studentSet, studentFolded, [qS], [valSibByDisc[k]], mob2d, null);
                    armDiscReg[a][k] = dReg;
                    Console.WriteLine($"    {arms[a].Name} d={d}: loops={fitS.Loops}, quantMAE={qMaeD:0.0000}, d0Reg={dReg:0.000}");
                }
            }

            var md = new StringBuilder();
            md.AppendLine($"### SP05 Stage 3.3 Out-of-Family Extra-Pattern (`stello18_teacher` -> `stello16`) Auxiliary Target Probe ({DateTime.Now:yyyy-MM-dd HH:mm})");
            md.AppendLine();
            md.AppendLine($"Discs: `{string.Join(',', auditDiscs)}`, {sourceDesc}, `mob2d={mob2d}`, quantized `u=16`. Strict 2-fold ply-8 family split (`0` family overlap), exact targets 100% untouched. Teacher 2-fold Val MAE: `{string.Join("; ", teacherNotes)}`.");
            md.AppendLine();
            md.AppendLine("| Arm | Quant RMSE (`Δ`) | Quant MAE (`Δ`) | Quant `d=0` Regret (`Δ`) | Quant Rank (`Δ`) |" + string.Concat(auditDiscs.Select(d => $" d={d} MAE |")));
            md.AppendLine("|---|---:|---:|---:|---:|" + string.Concat(auditDiscs.Select(_ => "---:|")));

            (double Rmse, double Mae, double Reg, double Rank) baseO = default;
            for (int a = 0; a < arms.Length; a++)
            {
                (double qReg, double qRank) = EvalValSiblingsRaw(studentSet, studentFolded, armStageQ[a], valSibByDisc, mob2d, null);
                var cur = (Math.Sqrt(armSqSum[a] / Math.Max(1, totalValN)), armMaeSum[a] / Math.Max(1, totalValN), qReg, qRank);
                string discCells = string.Concat(armDiscMae[a].Select(x => string.Create(CultureInfo.InvariantCulture, $" {x:0.0000} |")));
                if (a == 0)
                {
                    baseO = cur;
                    md.AppendLine(string.Create(CultureInfo.InvariantCulture,
                        $"| `{arms[a].Name}` | {cur.Item1:0.0000} (—) | {cur.Item2:0.0000} (—) | {cur.Item3:0.000} (—) | {cur.Item4:0.00}% (—) |{discCells}"));
                }
                else
                {
                    md.AppendLine(string.Create(CultureInfo.InvariantCulture,
                        $"| `{arms[a].Name}` | {cur.Item1:0.0000} ({cur.Item1 - baseO.Rmse:+0.0000;-0.0000;0.0000}) | {cur.Item2:0.0000} ({cur.Item2 - baseO.Mae:+0.0000;-0.0000;0.0000}) | {cur.Item3:0.000} ({cur.Item3 - baseO.Reg:+0.000;-0.000;0.000}) | {cur.Item4:0.00}% ({cur.Item4 - baseO.Rank:+0.00;-0.00;0.00}%) |{discCells}"));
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
            throw new ArgumentException("--mode must be loo, replace, replace2, replace3, replace4, features, sp05-subst, or sp05-oof-aux.");
        }
    }

    internal static ulong[] ReadProvenanceFamilyHashes(string dataFilePath, int expectedCount)
    {
        string provPath = ProvenanceRecord.SidecarPath(dataFilePath);
        if (!File.Exists(provPath))
        {
            throw new FileNotFoundException($"Missing provenance sidecar: {provPath}", provPath);
        }

        long expectedBytes = (long)expectedCount * ProvenanceRecord.Bytes;
        long actualBytes = new FileInfo(provPath).Length;
        if (actualBytes != expectedBytes)
        {
            throw new InvalidDataException($"Provenance mismatch for {dataFilePath}: expected {expectedCount:N0} records ({expectedBytes:N0} B), found {actualBytes:N0} B.");
        }

        var hashes = new ulong[expectedCount];
        const int batchRecords = 4096;
        byte[] buf = new byte[batchRecords * ProvenanceRecord.Bytes];
        int filled = 0;
        using var fs = new FileStream(provPath, FileMode.Open, FileAccess.Read, FileShare.Read, buf.Length);
        while (filled < expectedCount)
        {
            int wantRecords = Math.Min(batchRecords, expectedCount - filled);
            int wantBytes = wantRecords * ProvenanceRecord.Bytes;
            int got = 0;
            while (got < wantBytes)
            {
                int n = fs.Read(buf, got, wantBytes - got);
                if (n == 0) throw new EndOfStreamException($"Unexpected EOF in {provPath}.");
                got += n;
            }

            for (int i = 0; i < wantRecords; i++)
            {
                int off = i * ProvenanceRecord.Bytes;
                ulong famOwn = BinaryPrimitives.ReadUInt64LittleEndian(buf.AsSpan(off + 8, 8));
                ulong famOpp = BinaryPrimitives.ReadUInt64LittleEndian(buf.AsSpan(off + 16, 8));
                hashes[filled++] = new BoardKey(famOwn, famOpp).FamilyHash;
            }
        }

        return hashes;
    }

    private readonly record struct FamTrackedRow(ulong Own, ulong Opponent, float Score, float Weight, byte KindPriority, byte Depth, ulong FamilyHash);

    internal static List<(TrainCommand.ScalarRow Row, ulong FamilyHash, byte KindPriority)> LoadTrainScalarRowsWithFamily(int d, TrainCommand.TrainConfig cfg)
    {
        HashSet<BoardKey>? excluded = TrainCommand.LoadExcludedBoards(cfg.DataDir, d, cfg.ExcludeSplits, cfg.ExcludedBoards);
        var tracked = new List<FamTrackedRow>();

        string bgPath = Path.Combine(cfg.DataDir, TrainingData.FileName(Split.Train, d));
        if (File.Exists(bgPath))
        {
            Sample[] bg = TrainingData.Load(cfg.DataDir, Split.Train, d, cfg.MaxPerDiscs);
            ulong[] bgFams = ReadProvenanceFamilyHashes(bgPath, bg.Length);
            for (int i = 0; i < bg.Length; i++)
            {
                Sample s = bg[i];
                if (excluded is not null && excluded.Contains(BoardKey.Of(s.Own, s.Opponent))) continue;
                tracked.Add(new FamTrackedRow(s.Own, s.Opponent, s.Score, (float)cfg.BgWeight, 1, 0, bgFams[i]));
            }
        }

        static byte PriorityOf(LabeledKind kind) => kind switch
        {
            LabeledKind.ExactEndgame => 4,
            LabeledKind.DeepHeuristic => 3,
            LabeledKind.Bound => 2,
            _ => 1,
        };

        if (cfg.ExtraDirs is { Length: > 0 })
        {
            foreach (TrainCommand.ExtraSourceSpec spec in cfg.ExtraDirs)
            {
                float w = (float)TrainCommand.EffectiveExtraWeight(d, spec.Weight, cfg);
                foreach (string prefix in spec.Prefixes)
                {
                    if (prefix == "sib")
                    {
                        foreach (string sibPath in LabeledData.FindSibPaths(spec.Dir, "sib", Split.Train, d))
                        {
                            List<SiblingGroup> groups = SiblingGroup.ReadAll(sibPath);
                            int totalChildren = groups.Sum(g => g.Children.Length);
                            ulong[] fams = ReadProvenanceFamilyHashes(sibPath, totalChildren);
                            int fi = 0;
                            foreach (SiblingGroup g in groups)
                            {
                                foreach (LabeledSample c in g.Children)
                                {
                                    ulong fh = fams[fi++];
                                    if (excluded is not null && excluded.Contains(BoardKey.Of(c.Own, c.Opponent))) continue;
                                    tracked.Add(new FamTrackedRow(c.Own, c.Opponent, (float)c.ScoreDiscs, w, PriorityOf(c.Kind), c.Depth, fh));
                                }
                            }
                        }
                    }
                    else
                    {
                        foreach (string labPath in LabeledData.FindLabPaths(spec.Dir, prefix, Split.Train, d))
                        {
                            LabeledSample[] samples = LabeledData.ReadSamples(labPath, cfg.MaxPerDiscs);
                            ulong[] fams = ReadProvenanceFamilyHashes(labPath, samples.Length);
                            for (int i = 0; i < samples.Length; i++)
                            {
                                LabeledSample s = samples[i];
                                if (excluded is not null && excluded.Contains(BoardKey.Of(s.Own, s.Opponent))) continue;
                                tracked.Add(new FamTrackedRow(s.Own, s.Opponent, (float)s.ScoreDiscs, w, PriorityOf(s.Kind), s.Depth, fams[i]));
                            }
                        }
                    }
                }
            }
        }

        if (!cfg.DedupBest)
        {
            var plain = new List<(TrainCommand.ScalarRow, ulong, byte)>(tracked.Count);
            foreach (FamTrackedRow r in tracked)
                plain.Add((new TrainCommand.ScalarRow(r.Own, r.Opponent, r.Score, r.Weight), r.FamilyHash, r.KindPriority));
            return plain;
        }

        var bestByBoard = new Dictionary<BoardKey, int>(tracked.Count);
        var kept = new List<FamTrackedRow>(tracked.Count);
        foreach (FamTrackedRow r in tracked)
        {
            BoardKey key = BoardKey.Of(r.Own, r.Opponent);
            if (!bestByBoard.TryGetValue(key, out int idx))
            {
                bestByBoard[key] = kept.Count;
                kept.Add(r);
            }
            else
            {
                FamTrackedRow cur = kept[idx];
                bool better = r.KindPriority > cur.KindPriority
                    || (r.KindPriority == cur.KindPriority && r.Depth > cur.Depth)
                    || (r.KindPriority == cur.KindPriority && r.Depth == cur.Depth && r.Weight > cur.Weight);
                if (better) kept[idx] = r;
            }
        }

        var result = new List<(TrainCommand.ScalarRow, ulong, byte)>(kept.Count);
        foreach (FamTrackedRow r in kept)
            result.Add((new TrainCommand.ScalarRow(r.Own, r.Opponent, r.Score, r.Weight), r.FamilyHash, r.KindPriority));
        return result;
    }

    private static float[] PredictClamped(double[] weights, TrainCommand.Encoded enc, int workers)
    {
        var preds = new float[enc.Count];
        int active = enc.Count >= 4096 ? workers : 1;
        int[] fb = enc.FeatureBase;
        int features = enc.Features;
        Parallel.For(0, active, new ParallelOptions { MaxDegreeOfParallelism = active }, w =>
        {
            int first = (int)((long)enc.Count * w / active);
            int last = (int)((long)enc.Count * (w + 1) / active);
            for (int i = first; i < last; i++)
            {
                ReadOnlySpan<ushort> row = enc.Row(i);
                double sum = 0;
                for (int f = 0; f < features; f++) sum += weights[fb[f] + row[f]];
                preds[i] = (float)Math.Clamp(sum, -64.0, 64.0);
            }
        });
        return preds;
    }

    internal static bool IsCornerOrXMove(SiblingGroup g, int childIdx)
    {
        if (g.Children.Length < 2 || childIdx < 0 || childIdx >= g.Children.Length) return false;
        const ulong cornerMask = (1UL << 0) | (1UL << 7) | (1UL << 56) | (1UL << 63);
        const ulong xMask = (1UL << 9) | (1UL << 14) | (1UL << 49) | (1UL << 54);
        ulong parentOcc = (g.Children[0].Own | g.Children[0].Opponent) & (g.Children[1].Own | g.Children[1].Opponent);
        ulong moveBit = (g.Children[childIdx].Own | g.Children[childIdx].Opponent) ^ parentOcc;
        return BitOperations.PopCount(moveBit) == 1 && (moveBit & (cornerMask | xMask)) != 0;
    }

    private static double[] QuantizeWeights(double[] w, int units)
    {
        var q = new double[w.Length];
        double inv = 1.0 / units;
        for (int i = 0; i < w.Length; i++)
        {
            q[i] = Math.Clamp(Math.Round(w[i] * units, MidpointRounding.AwayFromZero), short.MinValue, short.MaxValue) * inv;
        }

        return q;
    }

    private static (double Regret, double RankAcc) EvalFeatureSiblings(
        PatternSet set,
        FoldedIndex folded,
        double[][] stageW,
        List<SiblingGroup>[] valSibByDisc,
        bool mob2d,
        int baseW,
        int discSlots,
        int potSlots,
        bool useDisc,
        bool usePot)
    {
        double sumLoss = 0;
        int roots = 0;
        long pairsTotal = 0, pairsAgree = 0;
        int off2d = folded.Count + EvalWeights.MobilityWeightsPerStage;
        Span<int> raw = stackalloc int[set.FeatureCount];
        for (int k = 0; k < valSibByDisc.Length; k++)
        {
            double[] w = stageW[k];
            foreach (SiblingGroup g in valSibByDisc[k])
            {
                var preds = new double[g.Children.Length];
                var trues = new int[g.Children.Length];
                for (int j = 0; j < g.Children.Length; j++)
                {
                    LabeledSample c = g.Children[j];
                    trues[j] = -c.ScoreCenti;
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
                }

                sumLoss += RegretMetrics.ScoreRoot(preds, trues).LossDiscs;
                roots++;
                for (int a = 0; a < g.Children.Length; a++)
                {
                    for (int b = a + 1; b < g.Children.Length; b++)
                    {
                        int gap = Math.Abs(trues[a] - trues[b]);
                        int minGap = Math.Max(100, g.Children[a].UncertaintyCenti + g.Children[b].UncertaintyCenti);
                        if (gap <= minGap) continue;
                        pairsTotal++;
                        if ((trues[a] > trues[b]) == (preds[a] > preds[b]) && Math.Abs(preds[a] - preds[b]) > 1e-9)
                            pairsAgree++;
                    }
                }
            }
        }

        return (roots > 0 ? sumLoss / roots : 0, pairsTotal > 0 ? 100.0 * pairsAgree / pairsTotal : 0);
    }

    private static (double Regret, double RankAcc, double LateCxRegret, int LateCxRoots) EvalValSiblingsWithCornerX(
        PatternSet set,
        FoldedIndex folded,
        double[][] stageW,
        List<SiblingGroup>[] sibByDisc,
        int[] auditDiscs,
        bool mob2d)
    {
        double sumLoss = 0, lateCxLoss = 0;
        int roots = 0, lateCxRoots = 0;
        long pairsTotal = 0, pairsAgree = 0;
        Span<int> raw = stackalloc int[set.FeatureCount];
        int off2d = folded.Count + EvalWeights.MobilityWeightsPerStage;

        for (int k = 0; k < sibByDisc.Length; k++)
        {
            double[] w = stageW[k];
            bool isLate = auditDiscs[k] >= 38;
            foreach (SiblingGroup g in sibByDisc[k])
            {
                var preds = new double[g.Children.Length];
                var trues = new int[g.Children.Length];
                int bestTrue = int.MinValue;
                double bestPred = double.NegativeInfinity;
                for (int j = 0; j < g.Children.Length; j++)
                {
                    LabeledSample c = g.Children[j];
                    int tv = -c.ScoreCenti;
                    trues[j] = tv;
                    if (tv > bestTrue) bestTrue = tv;
                    set.Indices(c.Own, c.Opponent, raw);
                    double pred = 0;
                    for (int f = 0; f < set.FeatureCount; f++) pred += w[folded.Of(raw[f])];
                    int om = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(c.Own, c.Opponent)));
                    int pm = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(c.Opponent, c.Own)));
                    pred += w[folded.Count + om] + w[folded.Count + EvalWeights.MobilitySlotsPerSide + pm];
                    if (mob2d) pred += w[off2d + EvalWeights.CoarseMobBin(om) * EvalWeights.Mobility2DBins + EvalWeights.CoarseMobBin(pm)];
                    double pv = -pred;
                    preds[j] = pv;
                    if (pv > bestPred) bestPred = pv;
                }

                double loss = RegretMetrics.ScoreRoot(preds, trues).LossDiscs;
                sumLoss += loss;
                roots++;

                if (isLate)
                {
                    bool cxInvolved = false;
                    for (int j = 0; j < g.Children.Length; j++)
                    {
                        if ((trues[j] == bestTrue || Math.Abs(preds[j] - bestPred) <= 1e-9) && IsCornerOrXMove(g, j))
                        {
                            cxInvolved = true;
                            break;
                        }
                    }

                    if (cxInvolved)
                    {
                        lateCxLoss += loss;
                        lateCxRoots++;
                    }
                }

                for (int a = 0; a < g.Children.Length; a++)
                {
                    for (int b = a + 1; b < g.Children.Length; b++)
                    {
                        int gap = Math.Abs(trues[a] - trues[b]);
                        int minGap = Math.Max(100, g.Children[a].UncertaintyCenti + g.Children[b].UncertaintyCenti);
                        if (gap <= minGap) continue;
                        pairsTotal++;
                        if ((trues[a] > trues[b]) == (preds[a] > preds[b]) && Math.Abs(preds[a] - preds[b]) > 1e-9)
                            pairsAgree++;
                    }
                }
            }
        }

        return (roots > 0 ? sumLoss / roots : 0,
            pairsTotal > 0 ? 100.0 * pairsAgree / pairsTotal : 0,
            lateCxRoots > 0 ? lateCxLoss / lateCxRoots : 0,
            lateCxRoots);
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
        double sumLoss = 0;
        double best1Hits = 0;
        int top3Hits = 0;
        long pairsTotal = 0, pairsAgree = 0;
        object gate = new();

        Parallel.For(0, workers, new ParallelOptions { MaxDegreeOfParallelism = workers }, w =>
        {
            int first = groups.Count * w / workers;
            int last = groups.Count * (w + 1) / workers;
            double lLoss = 0;
            double lBest1 = 0;
            int lTop3 = 0;
            long lPairs = 0, lAgree = 0;

            for (int i = first; i < last; i++)
            {
                LabeledSample[] ch = groups[i].Children;
                var trues = new int[ch.Length];
                var pred = new int[ch.Length];
                int bestT = int.MinValue;
                for (int j = 0; j < ch.Length; j++)
                {
                    int v = -ch[j].ScoreCenti;
                    trues[j] = v;
                    if (v > bestT) bestT = v;
                    pred[j] = RegretMetrics.ScoreChildAtRootDepth(m, ch[j].Own, ch[j].Opponent, 1);
                }

                RegretMetrics.RootScore rs = RegretMetrics.ScoreRoot(pred, trues);
                lLoss += rs.LossDiscs;
                lBest1 += rs.BestCredit;

                // Top-3 check: does any of the model's top-3 predicted moves match an optimal teacher move?
                int betterPredThanBestT = int.MaxValue;
                for (int j = 0; j < ch.Length; j++)
                {
                    if (trues[j] == bestT)
                    {
                        int rank = 0;
                        for (int k = 0; k < ch.Length; k++)
                        {
                            if (pred[k] > pred[j]) rank++;
                        }

                        if (rank < betterPredThanBestT) betterPredThanBestT = rank;
                    }
                }

                if (betterPredThanBestT < 3) lTop3++;

                for (int a = 0; a < ch.Length; a++)
                {
                    for (int b = a + 1; b < ch.Length; b++)
                    {
                        int gap = Math.Abs(trues[a] - trues[b]);
                        int minGap = Math.Max(100, ch[a].UncertaintyCenti + ch[b].UncertaintyCenti);
                        if (gap <= minGap) continue;
                        lPairs++;
                        if ((trues[a] > trues[b]) == (pred[a] > pred[b]) && pred[a] != pred[b])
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
        List<SiblingGroup> groups, EvalWeights weights, int depth, int workers)
    {
        double[] losses = new double[groups.Count];
        double[] hits = new double[groups.Count];
        Parallel.For(0, groups.Count, new ParallelOptions { MaxDegreeOfParallelism = workers }, i =>
        {
            LabeledSample[] ch = groups[i].Children;
            var pred = new int[ch.Length];
            var trues = new int[ch.Length];
            for (int j = 0; j < ch.Length; j++)
            {
                trues[j] = -ch[j].ScoreCenti;
                pred[j] = RegretMetrics.ScoreChildAtRootDepth(weights, ch[j].Own, ch[j].Opponent, depth);
            }

            RegretMetrics.RootScore rs = RegretMetrics.ScoreRoot(pred, trues);
            losses[i] = rs.LossDiscs;
            hits[i] = rs.BestCredit;
        });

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
                var preds = new double[g.Children.Length];
                var trues = new int[g.Children.Length];
                for (int j = 0; j < g.Children.Length; j++)
                {
                    LabeledSample c = g.Children[j];
                    trues[j] = -c.ScoreCenti;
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
                }

                sumLoss += RegretMetrics.ScoreRoot(preds, trues).LossDiscs;
                roots++;

                for (int a = 0; a < g.Children.Length; a++)
                {
                    for (int b = a + 1; b < g.Children.Length; b++)
                    {
                        int gap = Math.Abs(trues[a] - trues[b]);
                        int minGap = Math.Max(100, g.Children[a].UncertaintyCenti + g.Children[b].UncertaintyCenti);
                        if (gap <= minGap) continue;
                        pairsTotal++;
                        if ((trues[a] > trues[b]) == (preds[a] > preds[b]) && Math.Abs(preds[a] - preds[b]) > 1e-9)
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
