using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Stello.BookTool;
using Stello.Engine;
using Stello.Engine.Evaluation;

namespace Stello.Trainer;

/// <summary>
/// train: fits the weights of a pattern set stage by stage with full-batch Adam (plus optional Track A1
/// deep-relabel blending, pairwise sibling-difference loss, clamped residual optimization, appearance LR scaling,
/// and coordinate-rounding hill-climb).
/// </summary>
internal static class TrainCommand
{
    private const double Beta1 = 0.9;
    private const double Beta2 = 0.999;
    private const double Epsilon = 1e-8;

    public static int Run(Options options)
    {
        options.Allow(
            "out", "set", "stages", "data", "max-per-discs", "min-discs", "max-discs", "smooth", "loops", "rate", "patience", "workers",
            "only-stage", "units", "prior", "min-appear", "mobility", "mob2d-prior",
            "lab-data", "lab-prefix", "extra-data", "extra-prefix", "extra-weight",
            "extra-data2", "extra-prefix2", "extra-weight2", "extra-dirs", "dedup",
            "bg-weight", "exact-weight", "sib-scale2", "preserve-ref-mass", "ref-mass-weights",
            "exact-bg-start", "siblings-dirs",
            "late-weight", "late-start", "late-end", "prior-scale", "close-weight", "exclude-splits", "exclude-boards",
            "val-lab-data", "val-lab-prefix",
            "siblings", "sib-prefix", "siblings2", "sib-prefix2", "pair-weight", "pair-min-gap", "pair-norm", "pair-focus", "pair-focus-norm",
            "clip-pred", "lr-mode", "reset-adam", "coord-round", "coord-max-rows", "coord-deep-only", "coord-l2", "coord-step2",
            "checkpoint-in", "checkpoint-out",
            "parity-mode", "parity-shrink", "parity-nbr-tau", "parity-min-support", "parity-rare-gate", "parity-prior",
            "parity-multihop", "parity-mob-shrink", "parity-eb", "counts-in");

        string output = options.Text("out") ?? throw new ArgumentException("train needs --out <file>.");
        PatternSet set = PatternSet.ByName(options.Text("set") ?? "classic11");
        int stages = options.Number("stages", 15, 1, 61);
        string data = options.Text("data") ?? TrainingData.DefaultFolder();
        int maxPerDiscs = options.Number("max-per-discs", 2_000_000, 1000, 100_000_000);
        int minDiscs = options.Number("min-discs", TrainingData.MinDiscs, TrainingData.MinDiscs, TrainingData.MaxDiscs);
        int maxDiscs = options.Number("max-discs", TrainingData.MaxDiscs, minDiscs, TrainingData.MaxDiscs);
        int smooth = options.Number("smooth", 2, 0, 20);
        int loops = options.Number("loops", 1000, 1, 100_000);
        double rate = Fraction(options, "rate", 0.05);
        double prior = Fraction(options, "prior", 1.0);
        int patience = options.Number("patience", 20, 1, 10_000);
        int workers = options.Number("workers", Environment.ProcessorCount, 1, 256);
        int units = options.Number("units", 32, 1, 1024);
        int onlyStage = options.Number("only-stage", -1, -1, stages - 1);
        int minAppear = options.Number("min-appear", 0, 0, 1_000_000);
        (bool mobility, bool mobility2d) = (options.Text("mobility") ?? "off") switch
        {
            "on" => (true, false),
            "2d" => (true, true),
            "off" => (false, false),
            _ => throw new ArgumentException("--mobility must be on, off, or 2d."),
        };
        double mob2dPrior = NonNegativeDouble(options, "mob2d-prior", 100.0);

        string? labData = options.Text("lab-data");
        string[] labPrefixes = SplitCsv(options.Text("lab-prefix") ?? "new");
        string? extraData = options.Text("extra-data");
        string[] extraPrefixes = SplitCsv(options.Text("extra-prefix") ?? "new,self");
        double extraWeight = NonNegativeDouble(options, "extra-weight", 1.0);
        string? extraData2 = options.Text("extra-data2");
        string[] extraPrefixes2 = SplitCsv(options.Text("extra-prefix2") ?? "new,self,sib");
        double extraWeight2 = NonNegativeDouble(options, "extra-weight2", 1.0);
        ExtraSourceSpec[] extraDirs = ParseExtraDirs(options.Text("extra-dirs"), extraPrefixes, extraWeight);
        bool dedupBest = (options.Text("dedup") ?? (extraDirs.Length > 0 ? "best" : "off")).ToLowerInvariant() switch
        {
            "off" => false,
            "best" or "on" => true,
            _ => throw new ArgumentException("--dedup must be off or best."),
        };
        double? lateWeight = options.Text("late-weight") is null ? null : NonNegativeDouble(options, "late-weight", extraWeight);
        double bgWeight = NonNegativeDouble(options, "bg-weight", 1.0);
        double? exactWeight = options.Text("exact-weight") is null ? null : NonNegativeDouble(options, "exact-weight", 1.0);
        double? sibScale2 = options.Text("sib-scale2") is null ? null : NonNegativeDouble(options, "sib-scale2", 1.0);
        bool preserveRefMass = (options.Text("preserve-ref-mass") ?? "off").Equals("on", StringComparison.OrdinalIgnoreCase);
        double[] refMassWeights = ParseRefMassWeights(options.Text("ref-mass-weights"));
        int exactBgStart = options.Number("exact-bg-start", 65, 12, 65);
        SibSourceSpec[] siblingsDirs = ParseSiblingsDirs(options.Text("siblings-dirs"));
        int lateStart = options.Number("late-start", 40, 4, 64);
        int lateEnd = options.Number("late-end", 46, lateStart, 64);
        bool priorScale = (options.Text("prior-scale") ?? "off").Equals("avg", StringComparison.OrdinalIgnoreCase);
        double closeWeight = NonNegativeDouble(options, "close-weight", 0.0);
        bool excludeSplits = (options.Text("exclude-splits") ?? "off").ToLowerInvariant() switch
        {
            "off" => false,
            "on" or "auto" or "test,mpc" => true,
            _ => throw new ArgumentException("--exclude-splits must be off, on, auto, or test,mpc."),
        };
        HashSet<BoardKey>? extraExcludedBoards = options.Text("exclude-boards") is { } ebPath
            ? Provenance.LoadExcludedBoardKeys(SplitCsv(ebPath))
            : null;
        string? valLabData = options.Text("val-lab-data");
        string[] valLabPrefixes = SplitCsv(options.Text("val-lab-prefix") ?? labPrefixes.FirstOrDefault(p => p != "sib") ?? "new");

        string? siblingsDir = options.Text("siblings");
        string sibPrefix = options.Text("sib-prefix") ?? "sib";
        string? siblingsDir2 = options.Text("siblings2");
        string sibPrefix2 = options.Text("sib-prefix2") ?? "sib";
        double pairWeight = NonNegativeDouble(options, "pair-weight", 0.0);
        double pairMinGap = NonNegativeDouble(options, "pair-min-gap", 1.0);
        bool pairNorm = (options.Text("pair-norm") ?? "off").Equals("on", StringComparison.OrdinalIgnoreCase);
        double pairFocus = Fraction(options, "pair-focus", 1.0);
        string pairFocusNorm = (options.Text("pair-focus-norm") ?? "none").ToLowerInvariant();
        if (pairFocusNorm is not ("none" or "parent"))
        {
            throw new ArgumentException("--pair-focus-norm must be none or parent.");
        }
        double? clipPred = options.Text("clip-pred") is null ? null : Fraction(options, "clip-pred", 64.0);
        string lrMode = (options.Text("lr-mode") ?? "stello").ToLowerInvariant();
        if (lrMode is not ("stello" or "egaroucid" or "sqrt" or "cap2" or "cosine"))
        {
            throw new ArgumentException("--lr-mode must be stello, egaroucid, sqrt, cap2, or cosine.");
        }

        bool egaroucidLr = lrMode == "egaroucid";
        bool resetAdam = (options.Text("reset-adam") ?? "off").Equals("on", StringComparison.OrdinalIgnoreCase);
        bool coordRound = (options.Text("coord-round") ?? "off").ToLowerInvariant() switch
        {
            "on" => true,
            "off" => false,
            _ => throw new ArgumentException("--coord-round must be on or off."),
        };
        int coordMaxRows = options.Number("coord-max-rows", 2_000_000, 10_000, 20_000_000);
        bool coordDeepOnly = (options.Text("coord-deep-only") ?? "off").Equals("on", StringComparison.OrdinalIgnoreCase);
        double coordL2 = NonNegativeDouble(options, "coord-l2", 0.0);
        bool coordStep2 = (options.Text("coord-step2") ?? "off").Equals("on", StringComparison.OrdinalIgnoreCase);
        string? checkpointIn = options.Text("checkpoint-in");
        string? checkpointOut = options.Text("checkpoint-out");
        string parityMode = (options.Text("parity-mode") ?? "off").ToLowerInvariant();
        if (parityMode is not ("off" or "post" or "pass2"))
        {
            throw new ArgumentException("--parity-mode must be off, post, or pass2.");
        }

        double parityShrink = NonNegativeDouble(options, "parity-shrink", 15.0);
        double parityNbrTau = Fraction(options, "parity-nbr-tau", 20.0);
        int parityMinSupport = options.Number("parity-min-support", -1, -1, 100_000_000);
        int parityRareGate = options.Number("parity-rare-gate", 0, 0, int.MaxValue);
        double parityPrior = options.Text("parity-prior") is null ? prior : NonNegativeDouble(options, "parity-prior", prior);
        bool parityMultihop = (options.Text("parity-multihop") ?? "off").Equals("on", StringComparison.OrdinalIgnoreCase);
        double? parityMobShrink = options.Text("parity-mob-shrink") is null ? null : NonNegativeDouble(options, "parity-mob-shrink", parityShrink);
        bool parityEb = (options.Text("parity-eb") ?? "off").Equals("on", StringComparison.OrdinalIgnoreCase);
        string? countsIn = options.Text("counts-in");

        if (labData is null && !Directory.Exists(data))
        {
            throw new ArgumentException($"The training data folder {data} does not exist (make it with convert).");
        }

        if (labData is not null && !Directory.Exists(labData))
        {
            throw new ArgumentException($"The --lab-data folder {labData} does not exist.");
        }

        byte[] stageOf = EvalWeights.EvenStages(stages);
        var folded = new FoldedIndex(set);
        int featureCount = set.FeatureCount + (mobility ? 2 : 0) + (mobility2d ? 1 : 0);
        int weightCount = folded.Count
            + (mobility ? EvalWeights.MobilityWeightsPerStage : 0)
            + (mobility2d ? EvalWeights.Mobility2DResidualsPerStage : 0);

        // When --parity-mode is post/pass2, prefer unpruned pre-min-appear raw floats if saved beside --checkpoint-in.
        string? rawCkptPath = checkpointIn is not null && parityMode != "off" && File.Exists(checkpointIn + ".raw")
            ? checkpointIn + ".raw"
            : checkpointIn;
        double[]?[] trained = rawCkptPath is not null
            ? CoordRoundOptimizer.LoadCheckpoints(rawCkptPath)
            : new double[]?[stages];
        if (trained.Length != stages)
        {
            throw new ArgumentException($"Checkpoint stage count ({trained.Length}) does not match --stages ({stages}).");
        }

        string? resolvedCountsPath = countsIn ?? (checkpointIn is not null && File.Exists(checkpointIn + ".counts") ? checkpointIn + ".counts" : null);
        if (parityMode != "off" && resolvedCountsPath is null)
        {
            throw new ArgumentException($"--parity-mode {parityMode} requires --counts-in or <checkpoint-in>.counts.");
        }

        int[]?[]? loadedCounts = resolvedCountsPath is not null ? CoordRoundOptimizer.LoadCounts(resolvedCountsPath) : null;
        if (loadedCounts is not null && loadedCounts.Length != stages)
        {
            throw new ArgumentException($"Counts stage count ({loadedCounts.Length}) does not match --stages ({stages}).");
        }

        (double[] Mu, int[] Support)?[]? parityPriors = null;
        if (parityMode != "off")
        {
            if (checkpointIn is null)
            {
                throw new ArgumentException($"--parity-mode {parityMode} requires --checkpoint-in.");
            }

            parityPriors = ComputeAllSameParityPriors(trained, loadedCounts!, parityNbrTau, multihop: parityMultihop);
        }

        double[]?[]? loadedRaw = checkpointIn is not null && File.Exists(checkpointIn + ".raw")
            ? CoordRoundOptimizer.LoadCheckpoints(checkpointIn + ".raw")
            : null;
        var rawTrained = new double[]?[stages];
        var appearByStage = new int[]?[stages];

        var summary = new List<string>();
        Console.WriteLine($"train: {set.Name} ({featureCount} features, {weightCount:N0} weights per stage{(mobility2d ? $", +mobility2d(prior={mob2dPrior})" : mobility ? ", +mobility" : "")}), {stages} stages, " +
            $"up to {maxPerDiscs:N0} pos/d, smooth ±{smooth}, rate {rate}, prior {prior}{(priorScale ? "(avg-scaled)" : "")}, minAppear {minAppear}, {workers} workers" +
            $"{(lateWeight.HasValue ? $", lateW={lateWeight.Value}(d{lateStart}..{lateEnd})" : "")}" +
            $"{(closeWeight > 0 ? $", closeW={closeWeight}" : "")}" +
            $"{(excludeSplits ? ", exclude=test,mpc" : "")}" +
            $"{(extraExcludedBoards is not null ? $", exclude-boards={extraExcludedBoards.Count:N0}" : "")}" +
            $"{(extraDirs.Length > 0 ? $", extra-dirs={extraDirs.Length}" : "")}" +
            $"{(dedupBest ? ", dedup=best" : "")}" +
            $"{(Math.Abs(bgWeight - 1.0) > 1e-6 ? $", bgW={bgWeight}" : "")}" +
            $"{(exactWeight.HasValue ? $", exactW={exactWeight.Value}" : "")}" +
            $"{(sibScale2.HasValue ? $", sibScale2={sibScale2.Value}" : "")}" +
            $"{(preserveRefMass ? $", preserve-ref-mass=on({refMassWeights[0]}:{refMassWeights[1]}:{refMassWeights[2]})" : "")}" +
            $"{(exactBgStart <= 64 ? $", exact-bg-start={exactBgStart}" : "")}" +
            $"{(siblingsDirs.Length > 0 ? $", siblings-dirs={siblingsDirs.Length}" : "")}" +
            $"{(pairWeight > 0 ? $", pairW={pairWeight}(gap>={pairMinGap},norm={pairNorm},focus={pairFocus},focusNorm={pairFocusNorm})" : "")}" +
            $"{(clipPred.HasValue ? $", clip=±{clipPred.Value}" : "")}" +
            $"{(lrMode != "stello" ? $", lr={lrMode}" : "")}" +
            $"{(resetAdam ? ", reset-adam=on" : "")}" +
            $"{(coordRound ? $", coord-round=on(rows={coordMaxRows:N0},deep={coordDeepOnly},l2={coordL2},step2={coordStep2})" : "")}" +
            $"{(parityMode != "off" ? $", parity={parityMode}(k={parityShrink},tau={parityNbrTau},sup={parityMinSupport},rg={parityRareGate},pp={parityPrior},mh={parityMultihop},eb={parityEb}{(parityMobShrink.HasValue ? $",mobk={parityMobShrink.Value}" : "")})" : "")}" +
            $"{(checkpointIn is not null ? $", checkpoint-in={Path.GetFileName(rawCkptPath!)}" : "")}.");

        var trainCfg = new TrainConfig(
            data, maxPerDiscs, minDiscs, maxDiscs, smooth, loops, rate, prior, patience, workers, units, minAppear, mobility,
            labData, labPrefixes, extraData, extraPrefixes, extraWeight, valLabData, string.Join(',', valLabPrefixes),
            siblingsDir, sibPrefix, pairWeight, pairMinGap, clipPred, egaroucidLr, coordRound, checkpointIn is not null,
            parityMode, parityShrink, parityNbrTau, parityMinSupport, parityPrior,
            mobility2d, mob2dPrior, parityRareGate,
            extraData2, extraPrefixes2, extraWeight2, lateWeight, lateStart, lateEnd, priorScale, closeWeight, excludeSplits,
            siblingsDir2, sibPrefix2, pairNorm, pairFocus, lrMode, resetAdam, coordMaxRows, coordDeepOnly, coordL2, coordStep2,
            parityMultihop, parityMobShrink, parityEb,
            extraDirs, dedupBest, extraExcludedBoards, pairFocusNorm,
            bgWeight, exactWeight, sibScale2, preserveRefMass, refMassWeights[0], refMassWeights[1], refMassWeights[2],
            exactBgStart, siblingsDirs);

        var clock = Stopwatch.StartNew();
        for (int stage = 0; stage < stages; stage++)
        {
            if (onlyStage >= 0 && stage != onlyStage)
            {
                if (loadedRaw is not null)
                {
                    rawTrained[stage] = loadedRaw[stage];
                }

                if (loadedCounts is not null)
                {
                    appearByStage[stage] = loadedCounts[stage];
                }

                continue;
            }

            (double[]? stageWeights, double[]? stageRaw, int[]? stageAppear) = TrainStage(
                stage,
                stageOf,
                folded,
                trained[stage],
                loadedCounts?[stage],
                parityPriors?[stage],
                trainCfg,
                clock,
                summary);
            trained[stage] = stageWeights;
            rawTrained[stage] = (stageRaw == stageWeights && loadedRaw?[stage] is not null) ? loadedRaw[stage] : stageRaw;
            appearByStage[stage] = stageAppear;
        }

        if (checkpointOut is not null)
        {
            CoordRoundOptimizer.SaveCheckpoints(checkpointOut, trained);
            if (rawTrained.Any(r => r is not null))
            {
                CoordRoundOptimizer.SaveCheckpoints(checkpointOut + ".raw", rawTrained);
            }

            if (appearByStage.Any(a => a is not null))
            {
                CoordRoundOptimizer.SaveCounts(checkpointOut + ".counts", appearByStage);
            }

            Console.WriteLine($"Saved checkpoints and counts to {checkpointOut}.");
        }

        // Stages without data take the weights of the nearest trained stage of the same parity first.
        bool[] doneMask = Enumerable.Range(0, stages).Select(s => trained[s] is not null).ToArray();
        if (!doneMask.Any(x => x))
        {
            throw new ArgumentException("No stage had enough training positions.");
        }

        var weightsByStage = new short[stages][];
        short[][]? mobilityByStage = mobility ? new short[stages][] : null;
        short[][]? mobility2dByStage = mobility2d ? new short[stages][] : null;
        for (int stage = 0; stage < stages; stage++)
        {
            int source = PickNearestTrainedStage(stage, doneMask);
            weightsByStage[stage] = folded.Expand(trained[source]!, units);
            if (mobilityByStage is not null)
            {
                mobilityByStage[stage] = ExpandSlice(trained[source]!, folded.Count, EvalWeights.MobilityWeightsPerStage, units);
            }

            if (mobility2dByStage is not null)
            {
                mobility2dByStage[stage] = ExpandSlice(
                    trained[source]!,
                    folded.Count + EvalWeights.MobilityWeightsPerStage,
                    EvalWeights.Mobility2DResidualsPerStage,
                    units);
            }
        }

        var model = new EvalWeights(set, stageOf, units, weightsByStage, mobilityByStage, mobility2dByStage);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        using (FileStream file = File.Create(output))
        {
            model.Write(file);
        }

        long size = new FileInfo(output).Length;
        Console.WriteLine();
        Console.WriteLine("| Stage | Discs | Training positions | Loops | Training MAE | Validation MAE | Validation RMSE |");
        Console.WriteLine("|---:|---|---:|---:|---:|---:|---:|");
        summary.ForEach(Console.WriteLine);
        Console.WriteLine();
        Console.WriteLine($"Wrote {output}: {size:N0} bytes (gzip), {stages} stages × {folded.Count:N0} weights, {clock.Elapsed:h\\:mm\\:ss}.");
        return 0;
    }

    internal sealed record ExtraSourceSpec(string Dir, string[] Prefixes, double Weight);
    internal sealed record SibSourceSpec(string Dir, string Prefix, double Scale);

    internal sealed class StageLedger
    {
        public long RowsRead;
        public long RowsExcluded;
        public long RowsDeduplicated;
        public long RowsKept;
        public double ScalarMass;
        public double MassScale = 1.0;
        public readonly Dictionary<string, long> KeptBySource = new(StringComparer.Ordinal);
        public readonly Dictionary<string, long> KeptByKind = new(StringComparer.Ordinal);
        public long SibGroupsRead;
        public long SibGroupsDropped;
        public long SibGroupsKept;
        public long PairsKept;
        public double PairMass;

        public void AddKept(string source, string kind, double weight)
        {
            RowsKept++;
            ScalarMass += weight;
            KeptBySource[source] = KeptBySource.GetValueOrDefault(source) + 1;
            KeptByKind[kind] = KeptByKind.GetValueOrDefault(kind) + 1;
        }

        public string FormatSummary()
        {
            string bySrc = KeptBySource.Count == 0 ? "none" : string.Join(",", KeptBySource.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}={kv.Value:N0}"));
            string byKind = KeptByKind.Count == 0 ? "none" : string.Join(",", KeptByKind.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}={kv.Value:N0}"));
            string sibPart = SibGroupsRead > 0
                ? $", sib={SibGroupsKept:N0}/{SibGroupsRead:N0} (drop={SibGroupsDropped:N0}), pairs={PairsKept:N0}, pairMass={PairMass:0.0}"
                : "";
            string scalePart = Math.Abs(MassScale - 1.0) > 1e-6 ? $", massScale={MassScale:0.0000}" : "";
            return $"ledger[read={RowsRead:N0}, excl={RowsExcluded:N0}, dedup={RowsDeduplicated:N0}, kept={RowsKept:N0}, scalarMass={ScalarMass:0.0}{scalePart}, src=({bySrc}), kind=({byKind}){sibPart}]";
        }
    }

    internal sealed record TrainConfig(
        string DataDir,
        int MaxPerDiscs,
        int MinDiscs,
        int MaxDiscs,
        int Smooth,
        int Loops,
        double Rate,
        double Prior,
        int Patience,
        int Workers,
        int Units,
        int MinAppear,
        bool Mobility,
        string? LabDataDir,
        string[] LabPrefixes,
        string? ExtraDataDir,
        string[] ExtraPrefixes,
        double ExtraWeight,
        string? ValLabDir,
        string ValLabPrefix,
        string? SiblingsDir,
        string SibPrefix,
        double PairWeight,
        double PairMinGap,
        double? ClipPred,
        bool EgaroucidLr,
        bool CoordRound,
        bool FromCheckpoint,
        string ParityMode,
        double ParityShrink,
        double ParityNbrTau,
        int ParityMinSupport,
        double ParityPrior,
        bool Mobility2D = false,
        double Mob2dPrior = 100.0,
        int ParityRareGate = 0,
        string? ExtraDataDir2 = null,
        string[]? ExtraPrefixes2 = null,
        double ExtraWeight2 = 1.0,
        double? LateWeight = null,
        int LateStart = 40,
        int LateEnd = 46,
        bool PriorScale = false,
        double CloseWeight = 0.0,
        bool ExcludeSplits = false,
        string? SiblingsDir2 = null,
        string SibPrefix2 = "sib",
        bool PairNorm = false,
        double PairFocus = 1.0,
        string LrMode = "stello",
        bool ResetAdam = false,
        int CoordMaxRows = 2_000_000,
        bool CoordDeepOnly = false,
        double CoordL2 = 0.0,
        bool CoordStep2 = false,
        bool ParityMultihop = false,
        double? ParityMobShrink = null,
        bool ParityEb = false,
        ExtraSourceSpec[]? ExtraDirs = null,
        bool DedupBest = false,
        HashSet<BoardKey>? ExcludedBoards = null,
        string PairFocusNorm = "none",
        double BgWeight = 1.0,
        double? ExactWeight = null,
        double? SibScale2 = null,
        bool PreserveRefMass = false,
        double RefMassBg = 1.0,
        double RefMassExtra1 = 4.0,
        double RefMassExtra2 = 8.0,
        int ExactBgStart = 65,
        SibSourceSpec[]? SiblingsDirs = null);

    private static (double[]? Weights, double[]? RawWeights, int[]? Appear) TrainStage(
        int stage,
        byte[] stageOf,
        FoldedIndex folded,
        double[]? initialWeights,
        int[]? initialCounts,
        (double[] Mu, int[] Support)? parityPrior,
        TrainConfig cfg,
        Stopwatch clock,
        List<string> summary)
    {
        int[] own = Enumerable.Range(cfg.MinDiscs, cfg.MaxDiscs - cfg.MinDiscs + 1).Where(d => stageOf[d] == stage).ToArray();
        if (own.Length == 0)
        {
            if (initialWeights is not null)
            {
                return (initialWeights, initialWeights, initialCounts);
            }

            summary.Add($"| {stage} | — | 0 | — | — | — | skipped |");
            return (null, null, null);
        }

        int[] trainDiscs = Enumerable.Range(own[0] - cfg.Smooth, own[^1] - own[0] + 1 + 2 * cfg.Smooth)
            .Where(d => d is >= TrainingData.MinDiscs and <= TrainingData.MaxDiscs).ToArray();

        bool isPostOnly = cfg.ParityMode == "post" && initialWeights is not null && initialCounts is not null && parityPrior is not null;
        bool hasAnyExtra = cfg.ExtraDataDir is not null || (cfg.ExtraDirs is { Length: > 0 });
        bool useDeepOnlyRound = cfg.CoordDeepOnly && hasAnyExtra && own[0] < cfg.ExactBgStart;
        bool needFullTrain = !(isPostOnly && (!cfg.CoordRound || useDeepOnlyRound));
        var ledger = new StageLedger();
        Encoded train = needFullTrain ? LoadTrainEncoded(folded, trainDiscs, cfg, ledger) : EncodeScalarRows(folded, [], false, cfg.Mobility, 1, cfg.Mobility2D);
        Encoded validation = LoadValidationEncoded(folded, own, cfg);

        if (!isPostOnly && ((needFullTrain && train.Count < 500) || validation.Count < 50))
        {
            Console.WriteLine($"stage {stage} (discs {own[0]}–{own[^1]}): too few positions ({train.Count:N0}), filled from a neighbour.");
            summary.Add($"| {stage} | {own[0]}–{own[^1]} | {train.Count:N0} | — | — | — | filled from a neighbour |");
            return (null, null, null);
        }

        int weightCount = folded.Count
            + (cfg.Mobility ? EvalWeights.MobilityWeightsPerStage : 0)
            + (cfg.Mobility2D ? EvalWeights.Mobility2DResidualsPerStage : 0);
        double[] weights;
        double[] rawWeights;
        int[] appear;
        Fit fit;

        if (cfg.ParityMode == "post" && initialWeights is not null && initialCounts is not null && parityPrior is not null)
        {
            double[]? perWeightKappa = BuildPerWeightKappa(folded, initialWeights, initialCounts, parityPrior.Value.Mu, parityPrior.Value.Support, cfg);
            weights = ApplyPostParityShrinkage(
                initialWeights,
                initialCounts,
                parityPrior.Value.Mu,
                parityPrior.Value.Support,
                cfg.ParityShrink,
                cfg.ParityMinSupport,
                cfg.MinAppear,
                cfg.ParityRareGate,
                perWeightKappa);
            rawWeights = (double[])weights.Clone();
            appear = initialCounts;
            var errs = new double[cfg.Workers * 2];
            (double vMse, double vMae) = validation.Count > 0 ? Error(weights, validation, cfg.Workers, errs, cfg.ClipPred) : (0, 0);
            (double freqMae, double rareMae, int freqN, int rareN) = validation.Count > 0
                ? ValidationAppearBuckets(weights, validation, appear, 0, cfg.ClipPred)
                : (0, 0, 0, 0);
            fit = new Fit(0, 0, vMae, vMse, freqMae, rareMae, freqN, rareN);
        }
        else if (cfg.FromCheckpoint && initialWeights is not null && cfg.ParityMode == "off")
        {
            weights = (double[])initialWeights.Clone();
            rawWeights = (double[])initialWeights.Clone();
            appear = initialCounts ?? ComputeAppear(weightCount, train);
            var errs = new double[cfg.Workers * 2];
            (double vMse, double vMae) = validation.Count > 0 ? Error(weights, validation, cfg.Workers, errs, cfg.ClipPred) : (0, 0);
            fit = new Fit(0, 0, vMae, vMse, 0, 0, 0, 0);
        }
        else
        {
            SiblingPairData? sibData = (cfg.SiblingsDir is not null || cfg.SiblingsDir2 is not null || cfg.SiblingsDirs is { Length: > 0 }) && cfg.PairWeight > 0
                ? LoadSiblingPairData(folded, trainDiscs, cfg, ledger)
                : null;
            int m2Start = cfg.Mobility2D ? folded.Count + EvalWeights.MobilityWeightsPerStage : -1;
            int m2End = cfg.Mobility2D ? m2Start + EvalWeights.Mobility2DResidualsPerStage : -1;
            (weights, rawWeights, appear, fit) = Fit1(
                weightCount,
                train,
                validation,
                sibData,
                cfg,
                cfg.ParityMode == "pass2" ? initialWeights : null,
                cfg.ParityMode == "pass2" ? parityPrior : null,
                skipFeatureMask: null,
                mob2dStart: m2Start,
                mob2dEnd: m2End);
        }

        string roundNote = "";
        if (cfg.CoordRound && validation.Count >= 50)
        {
            Encoded roundTrain = useDeepOnlyRound
                ? LoadDeepOnlyEncoded(folded, trainDiscs, cfg)
                : train;
            if (roundTrain.Count < 100)
            {
                roundTrain = train;
            }

            if (roundTrain.Count >= 100)
            {
                (double[] rounded, double vBefore, double vAfter, int flipped, int sweeps) =
                    CoordRoundOptimizer.Optimize(weightCount, weights, cfg.Units, roundTrain, validation,
                        cfg.CoordMaxRows, cfg.CoordL2, cfg.CoordStep2);
                weights = rounded;
                roundNote = $", coord-round flipped {flipped:N0} ({sweeps} sw) valClampedMSE {vBefore:0.0000}->{vAfter:0.0000}";
            }
        }

        string bucketNote = (cfg.EgaroucidLr || cfg.ParityMode != "off") && fit.RareValN > 0
            ? $", bucketMAE freq={fit.FreqValMae:0.000} rare={fit.RareValMae:0.000}"
            : "";

        Console.WriteLine($"stage {stage} (discs {own[0]}–{own[^1]}): {train.Count:N0} train, {validation.Count:N0} val, " +
            $"{fit.Loops} loops, train MAE {fit.TrainMae:0.000}, val MAE {fit.ValidationMae:0.000} (RMSE {Math.Sqrt(fit.ValidationMse):0.000}){roundNote}{bucketNote}, {clock.Elapsed:h\\:mm\\:ss}");
        if (ledger.RowsRead > 0 || ledger.SibGroupsRead > 0)
        {
            Console.WriteLine($"  stage {stage} {ledger.FormatSummary()}");
        }
        summary.Add($"| {stage} | {own[0]}–{own[^1]} | {train.Count:N0} | {fit.Loops} | {fit.TrainMae:0.000} | {fit.ValidationMae:0.000} | {Math.Sqrt(fit.ValidationMse):0.000} |");
        return (weights, rawWeights, appear);
    }

    internal static double EffectiveExtraWeight(int d, double baseWeight, TrainConfig cfg)
    {
        if (!cfg.LateWeight.HasValue || d <= cfg.LateStart)
        {
            return baseWeight;
        }

        if (d >= cfg.LateEnd || cfg.LateEnd <= cfg.LateStart)
        {
            return cfg.LateWeight.Value;
        }

        double t = (double)(d - cfg.LateStart) / (cfg.LateEnd - cfg.LateStart);
        return baseWeight + t * (cfg.LateWeight.Value - baseWeight);
    }

    internal static float ApplyCloseWeight(float baseWeight, float score, double closeWeight)
    {
        if (closeWeight <= 0.0)
        {
            return baseWeight;
        }

        double u = score / 16.0;
        return (float)(baseWeight * (1.0 + closeWeight / (1.0 + u * u)));
    }

    internal static ExtraSourceSpec[] ParseExtraDirs(string? text, string[] defaultPrefixes, double defaultWeight)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var list = new List<ExtraSourceSpec>();
        foreach (string rawSpec in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] parts = rawSpec.Split('|', StringSplitOptions.TrimEntries);
            string dir = parts[0];
            if (!Directory.Exists(dir))
            {
                throw new DirectoryNotFoundException($"--extra-dirs source folder does not exist: {dir}");
            }

            string[] prefixes = parts.Length >= 2 && !string.IsNullOrWhiteSpace(parts[1])
                ? SplitCsv(parts[1])
                : defaultPrefixes;
            double weight = parts.Length >= 3 && !string.IsNullOrWhiteSpace(parts[2])
                ? double.Parse(parts[2], CultureInfo.InvariantCulture)
                : defaultWeight;
            if (weight < 0)
            {
                throw new ArgumentException($"--extra-dirs weight must be non-negative: {rawSpec}");
            }

            list.Add(new ExtraSourceSpec(dir, prefixes, weight));
        }

        return list.ToArray();
    }

    internal static HashSet<BoardKey>? LoadExcludedBoards(string dataDir, int d, bool excludeSplits, HashSet<BoardKey>? extraExcludedBoards)
    {
        HashSet<BoardKey>? excluded = extraExcludedBoards is not null ? new HashSet<BoardKey>(extraExcludedBoards) : null;
        if (!excludeSplits)
        {
            return excluded;
        }

        foreach (Split sp in (Split[])[Split.Test, Split.Mpc])
        {
            string p = Path.Combine(dataDir, TrainingData.FileName(sp, d));
            if (!File.Exists(p))
            {
                if (d >= 12)
                {
                    throw new FileNotFoundException(
                        $"--exclude-splits requires Split.{sp} file for d={d} in '{dataDir}' ({p}), refusing to proceed silently.",
                        p);
                }

                continue;
            }

            excluded ??= new HashSet<BoardKey>();
            foreach (Sample s in TrainingData.Load(dataDir, sp, d))
            {
                excluded.Add(BoardKey.Of(s.Own, s.Opponent));
            }
        }

        return excluded;
    }

    private readonly record struct TrackedScalarRow(
        ulong Own,
        ulong Opponent,
        float Score,
        float Weight,
        byte KindPriority,
        byte Depth,
        string SourceLabel,
        string KindLabel);

    private static byte PriorityOf(LabeledKind kind) => kind switch
    {
        LabeledKind.ExactEndgame => 4,
        LabeledKind.DeepHeuristic => 3,
        LabeledKind.Bound => 2,
        _ => 1,
    };

    private static List<ScalarRow> FinalizeScalarRows(List<TrackedScalarRow> tracked, bool dedupBest, StageLedger? ledger)
    {
        if (!dedupBest)
        {
            var plain = new List<ScalarRow>(tracked.Count);
            foreach (TrackedScalarRow r in tracked)
            {
                plain.Add(new ScalarRow(r.Own, r.Opponent, r.Score, r.Weight));
                ledger?.AddKept(r.SourceLabel, r.KindLabel, r.Weight);
            }

            return plain;
        }

        var bestByBoard = new Dictionary<BoardKey, int>(tracked.Count);
        var kept = new List<TrackedScalarRow>(tracked.Count);
        foreach (TrackedScalarRow r in tracked)
        {
            BoardKey key = BoardKey.Of(r.Own, r.Opponent);
            if (!bestByBoard.TryGetValue(key, out int existingIdx))
            {
                bestByBoard[key] = kept.Count;
                kept.Add(r);
            }
            else
            {
                TrackedScalarRow cur = kept[existingIdx];
                bool better = r.KindPriority > cur.KindPriority
                    || (r.KindPriority == cur.KindPriority && r.Depth > cur.Depth)
                    || (r.KindPriority == cur.KindPriority && r.Depth == cur.Depth && r.Weight > cur.Weight);
                if (better)
                {
                    kept[existingIdx] = r;
                }

                if (ledger is not null) ledger.RowsDeduplicated++;
            }
        }

        var result = new List<ScalarRow>(kept.Count);
        foreach (TrackedScalarRow r in kept)
        {
            result.Add(new ScalarRow(r.Own, r.Opponent, r.Score, r.Weight));
            ledger?.AddKept(r.SourceLabel, r.KindLabel, r.Weight);
        }

        return result;
    }

    internal static Encoded LoadDeepOnlyEncoded(FoldedIndex folded, int[] trainDiscs, TrainConfig cfg)
    {
        var tracked = new List<TrackedScalarRow>();
        foreach (int d in trainDiscs)
        {
            HashSet<BoardKey>? excluded = LoadExcludedBoards(cfg.DataDir, d, cfg.ExcludeSplits, cfg.ExcludedBoards);
            if (cfg.ExtraDataDir is not null)
            {
                double w1 = EffectiveExtraWeight(d, cfg.ExtraWeight, cfg);
                AppendTrackedLabeledRows(tracked, cfg.ExtraDataDir, "extra1", cfg.ExtraPrefixes, Split.Train, d, cfg.MaxPerDiscs, (float)w1, cfg.CloseWeight, excluded, null, cfg.ExactWeight);
            }

            if (cfg.ExtraDataDir2 is not null && cfg.ExtraPrefixes2 is { Length: > 0 })
            {
                double w2 = EffectiveExtraWeight(d, cfg.ExtraWeight2, cfg);
                AppendTrackedLabeledRows(tracked, cfg.ExtraDataDir2, "extra2", cfg.ExtraPrefixes2, Split.Train, d, cfg.MaxPerDiscs, (float)w2, cfg.CloseWeight, excluded, null, cfg.ExactWeight);
            }

            if (cfg.ExtraDirs is { Length: > 0 })
            {
                for (int si = 0; si < cfg.ExtraDirs.Length; si++)
                {
                    ExtraSourceSpec spec = cfg.ExtraDirs[si];
                    double ws = EffectiveExtraWeight(d, spec.Weight, cfg);
                    AppendTrackedLabeledRows(tracked, spec.Dir, $"extraDir{si + 1}", spec.Prefixes, Split.Train, d, cfg.MaxPerDiscs, (float)ws, cfg.CloseWeight, excluded, null, cfg.ExactWeight);
                }
            }
        }

        List<ScalarRow> rows = FinalizeScalarRows(tracked, cfg.DedupBest, null);
        bool hasW = cfg.CloseWeight > 0 || cfg.ExactWeight.HasValue || cfg.ExtraDataDir2 is not null || (cfg.ExtraDirs is { Length: > 0 }) || Math.Abs(cfg.ExtraWeight - 1.0) > 1e-6;
        return EncodeScalarRows(folded, rows, hasWeights: hasW, cfg.Mobility, cfg.Workers, cfg.Mobility2D);
    }

    internal static List<ScalarRow> LoadTrainScalarRows(int[] trainDiscs, TrainConfig cfg, out bool hasWeights, StageLedger? ledger = null)
    {
        if (cfg.LabDataDir is not null)
        {
            var tracked = new List<TrackedScalarRow>();
            foreach (int d in trainDiscs)
            {
                HashSet<BoardKey>? excluded = LoadExcludedBoards(cfg.DataDir, d, cfg.ExcludeSplits, cfg.ExcludedBoards);
                AppendTrackedLabeledRows(tracked, cfg.LabDataDir, "lab", cfg.LabPrefixes, Split.Train, d, cfg.MaxPerDiscs, 1.0f, cfg.CloseWeight, excluded, ledger, cfg.ExactWeight);
            }

            hasWeights = cfg.CloseWeight > 0 || cfg.ExactWeight.HasValue;
            return FinalizeScalarRows(tracked, cfg.DedupBest, ledger);
        }

        bool hasExtras = cfg.ExtraDataDir is not null || cfg.ExtraDataDir2 is not null || cfg.ExtraDirs is { Length: > 0 };
        if (!hasExtras && cfg.CloseWeight <= 0 && !cfg.ExcludeSplits && cfg.ExcludedBoards is null && !cfg.DedupBest
            && Math.Abs(cfg.BgWeight - 1.0) <= 1e-6 && !cfg.ExactWeight.HasValue && !cfg.PreserveRefMass)
        {
            Sample[] raw = trainDiscs.SelectMany(d => TrainingData.Load(cfg.DataDir, Split.Train, d, cfg.MaxPerDiscs)).ToArray();
            if (ledger is not null)
            {
                ledger.RowsRead += raw.Length;
                ledger.RowsKept += raw.Length;
                ledger.ScalarMass += raw.Length;
                ledger.KeptBySource["bg"] = ledger.KeptBySource.GetValueOrDefault("bg") + raw.Length;
                ledger.KeptByKind["Background"] = ledger.KeptByKind.GetValueOrDefault("Background") + raw.Length;
            }

            hasWeights = false;
            var plain = new List<ScalarRow>(raw.Length);
            foreach (Sample s in raw) plain.Add(new ScalarRow(s.Own, s.Opponent, s.Score, 1.0f));
            return plain;
        }

        var blended = new List<TrackedScalarRow>();
        bool anyWeightDiff = cfg.CloseWeight > 0 || cfg.LateWeight.HasValue || cfg.ExtraDataDir2 is not null
            || (cfg.ExtraDirs is { Length: > 0 }) || Math.Abs(cfg.ExtraWeight - 1.0) > 1e-6
            || Math.Abs(cfg.BgWeight - 1.0) > 1e-6 || cfg.ExactWeight.HasValue || cfg.PreserveRefMass;
        double refMass = 0;
        foreach (int d in trainDiscs)
        {
            HashSet<BoardKey>? excluded = LoadExcludedBoards(cfg.DataDir, d, cfg.ExcludeSplits, cfg.ExcludedBoards);
            bool exactBg = d >= cfg.ExactBgStart;
            double? effExactW = exactBg ? null : cfg.ExactWeight;
            float effBgW = exactBg ? 1.0f : (float)cfg.BgWeight;
            foreach (Sample s in TrainingData.Load(cfg.DataDir, Split.Train, d, cfg.MaxPerDiscs))
            {
                if (ledger is not null) ledger.RowsRead++;
                if (excluded is not null && excluded.Contains(BoardKey.Of(s.Own, s.Opponent)))
                {
                    if (ledger is not null) ledger.RowsExcluded++;
                    continue;
                }

                float w = ApplyCloseWeight(effBgW, s.Score, cfg.CloseWeight);
                blended.Add(new TrackedScalarRow(s.Own, s.Opponent, s.Score, w, 1, 0, "bg", "Background"));
                refMass += cfg.RefMassBg;
            }

            if (cfg.ExtraDataDir is not null)
            {
                int before = blended.Count;
                double w1 = exactBg ? 1.0 : EffectiveExtraWeight(d, cfg.ExtraWeight, cfg);
                AppendTrackedLabeledRows(blended, cfg.ExtraDataDir, "extra1", cfg.ExtraPrefixes, Split.Train, d, cfg.MaxPerDiscs, (float)w1, cfg.CloseWeight, excluded, ledger, effExactW);
                refMass += (blended.Count - before) * cfg.RefMassExtra1;
            }

            if (cfg.ExtraDataDir2 is not null && cfg.ExtraPrefixes2 is { Length: > 0 })
            {
                int before = blended.Count;
                double w2 = exactBg ? 1.0 : EffectiveExtraWeight(d, cfg.ExtraWeight2, cfg);
                AppendTrackedLabeledRows(blended, cfg.ExtraDataDir2, "extra2", cfg.ExtraPrefixes2, Split.Train, d, cfg.MaxPerDiscs, (float)w2, cfg.CloseWeight, excluded, ledger, effExactW);
                refMass += (blended.Count - before) * cfg.RefMassExtra2;
            }

            if (cfg.ExtraDirs is { Length: > 0 })
            {
                for (int si = 0; si < cfg.ExtraDirs.Length; si++)
                {
                    int before = blended.Count;
                    ExtraSourceSpec spec = cfg.ExtraDirs[si];
                    double ws = exactBg ? 1.0 : EffectiveExtraWeight(d, spec.Weight, cfg);
                    AppendTrackedLabeledRows(blended, spec.Dir, $"extraDir{si + 1}", spec.Prefixes, Split.Train, d, cfg.MaxPerDiscs, (float)ws, cfg.CloseWeight, excluded, ledger, effExactW);
                    refMass += (blended.Count - before) * spec.Weight;
                }
            }
        }

        List<ScalarRow> finalized = FinalizeScalarRows(blended, cfg.DedupBest, ledger);
        if (cfg.PreserveRefMass && finalized.Count > 0 && refMass > 0)
        {
            double actualMass = 0;
            for (int i = 0; i < finalized.Count; i++) actualMass += finalized[i].Weight;
            if (actualMass > 0)
            {
                double scale = refMass / actualMass;
                for (int i = 0; i < finalized.Count; i++)
                {
                    finalized[i] = finalized[i] with { Weight = (float)(finalized[i].Weight * scale) };
                }

                if (ledger is not null)
                {
                    ledger.ScalarMass = refMass;
                    ledger.MassScale = scale;
                }

                if (Math.Abs(scale - 1.0) > 1e-6)
                {
                    anyWeightDiff = true;
                }
            }
        }

        hasWeights = anyWeightDiff;
        return finalized;
    }

    internal static Encoded LoadTrainEncoded(FoldedIndex folded, int[] trainDiscs, TrainConfig cfg, StageLedger? ledger = null)
    {
        List<ScalarRow> rows = LoadTrainScalarRows(trainDiscs, cfg, out bool hasWeights, ledger);
        return EncodeScalarRows(folded, rows, hasWeights, cfg.Mobility, cfg.Workers, cfg.Mobility2D);
    }

    internal static List<ScalarRow> LoadValidationScalarRows(int[] ownDiscs, TrainConfig cfg)
    {
        if (cfg.ValLabDir is not null)
        {
            string[] valDirs = cfg.ValLabDir.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var rows = new List<ScalarRow>();
            string[] prefixes = SplitCsv(cfg.ValLabPrefix);
            if (valDirs.Length > 1)
            {
                foreach (string vd in valDirs)
                {
                    if (!Directory.Exists(vd))
                    {
                        throw new DirectoryNotFoundException($"--val-lab-data folder does not exist: {vd}");
                    }
                }
            }

            foreach (int d in ownDiscs)
            {
                HashSet<BoardKey>? excluded = LoadExcludedBoards(cfg.DataDir, d, cfg.ExcludeSplits, cfg.ExcludedBoards);
                int before = rows.Count;
                if (valDirs.Length == 1)
                {
                    AppendLabeledRows(rows, valDirs[0], prefixes, Split.Validation, d, cfg.MaxPerDiscs, 1.0f, 0.0, excluded);
                }
                else
                {
                    var tracked = new List<TrackedScalarRow>();
                    for (int vi = 0; vi < valDirs.Length; vi++)
                    {
                        AppendTrackedLabeledRows(tracked, valDirs[vi], $"valDir{vi + 1}", prefixes, Split.Validation, d, cfg.MaxPerDiscs, 1.0f, 0.0, excluded, null);
                    }

                    rows.AddRange(FinalizeScalarRows(tracked, dedupBest: true, ledger: null));
                }

                if (rows.Count - before < 50 && Directory.Exists(cfg.DataDir))
                {
                    foreach (Sample s in TrainingData.Load(cfg.DataDir, Split.Validation, d, cfg.MaxPerDiscs))
                    {
                        if (excluded is not null && excluded.Contains(BoardKey.Of(s.Own, s.Opponent)))
                        {
                            continue;
                        }

                        rows.Add(new ScalarRow(s.Own, s.Opponent, s.Score, 1.0f));
                    }
                }
            }

            return rows;
        }

        if (cfg.LabDataDir is not null)
        {
            var rows = new List<ScalarRow>();
            string valPrefix = cfg.LabPrefixes.FirstOrDefault(p => p != "sib") ?? "new";
            foreach (int d in ownDiscs)
            {
                HashSet<BoardKey>? excluded = LoadExcludedBoards(cfg.DataDir, d, cfg.ExcludeSplits, cfg.ExcludedBoards);
                AppendLabeledRows(rows, cfg.LabDataDir, [valPrefix], Split.Validation, d, cfg.MaxPerDiscs, 1.0f, 0.0, excluded);
            }

            return rows;
        }

        Sample[] raw = ownDiscs.SelectMany(d => TrainingData.Load(cfg.DataDir, Split.Validation, d, cfg.MaxPerDiscs)).ToArray();
        var plain = new List<ScalarRow>(raw.Length);
        foreach (Sample s in raw) plain.Add(new ScalarRow(s.Own, s.Opponent, s.Score, 1.0f));
        return plain;
    }

    internal static Encoded LoadValidationEncoded(FoldedIndex folded, int[] ownDiscs, TrainConfig cfg)
    {
        List<ScalarRow> rows = LoadValidationScalarRows(ownDiscs, cfg);
        return EncodeScalarRows(folded, rows, hasWeights: false, cfg.Mobility, cfg.Workers, cfg.Mobility2D);
    }

    private static void AppendTrackedLabeledRows(
        List<TrackedScalarRow> dest,
        string dir,
        string sourceLabel,
        string[] prefixes,
        Split split,
        int d,
        int maxPerDiscs,
        float weight,
        double closeWeight,
        HashSet<BoardKey>? excluded,
        StageLedger? ledger,
        double? exactWeight = null)
    {
        foreach (string prefix in prefixes)
        {
            string srcTag = $"{sourceLabel}:{prefix}";
            if (prefix == "sib")
            {
                foreach (SiblingGroup g in LabeledData.ReadAllSibShards(dir, "sib", split, d))
                {
                    foreach (LabeledSample c in g.Children)
                    {
                        if (ledger is not null) ledger.RowsRead++;
                        if (excluded is not null && excluded.Contains(BoardKey.Of(c.Own, c.Opponent)))
                        {
                            if (ledger is not null) ledger.RowsExcluded++;
                            continue;
                        }

                        float sc = (float)c.ScoreDiscs;
                        float baseW = exactWeight.HasValue && c.Kind == LabeledKind.ExactEndgame ? (float)exactWeight.Value : weight;
                        float w = ApplyCloseWeight(baseW, sc, closeWeight);
                        dest.Add(new TrackedScalarRow(c.Own, c.Opponent, sc, w, PriorityOf(c.Kind), c.Depth, srcTag, c.Kind.ToString()));
                    }
                }
            }
            else
            {
                foreach (LabeledSample s in LabeledData.ReadAllShards(dir, prefix, split, d, maxPerDiscs))
                {
                    if (ledger is not null) ledger.RowsRead++;
                    if (excluded is not null && excluded.Contains(BoardKey.Of(s.Own, s.Opponent)))
                    {
                        if (ledger is not null) ledger.RowsExcluded++;
                        continue;
                    }

                    float sc = (float)s.ScoreDiscs;
                    float baseW = exactWeight.HasValue && s.Kind == LabeledKind.ExactEndgame ? (float)exactWeight.Value : weight;
                    float w = ApplyCloseWeight(baseW, sc, closeWeight);
                    dest.Add(new TrackedScalarRow(s.Own, s.Opponent, sc, w, PriorityOf(s.Kind), s.Depth, srcTag, s.Kind.ToString()));
                }
            }
        }
    }

    internal static void AppendLabeledRows(
        List<ScalarRow> dest,
        string dir,
        string[] prefixes,
        Split split,
        int d,
        int maxPerDiscs,
        float weight,
        double closeWeight = 0.0,
        HashSet<BoardKey>? excluded = null)
    {
        foreach (string prefix in prefixes)
        {
            if (prefix == "sib")
            {
                foreach (SiblingGroup g in LabeledData.ReadAllSibShards(dir, "sib", split, d))
                {
                    foreach (LabeledSample c in g.Children)
                    {
                        if (excluded is not null && excluded.Contains(BoardKey.Of(c.Own, c.Opponent)))
                        {
                            continue;
                        }

                        float sc = (float)c.ScoreDiscs;
                        dest.Add(new ScalarRow(c.Own, c.Opponent, sc, ApplyCloseWeight(weight, sc, closeWeight)));
                    }
                }
            }
            else
            {
                foreach (LabeledSample s in LabeledData.ReadAllShards(dir, prefix, split, d, maxPerDiscs))
                {
                    if (excluded is not null && excluded.Contains(BoardKey.Of(s.Own, s.Opponent)))
                    {
                        continue;
                    }

                    float sc = (float)s.ScoreDiscs;
                    dest.Add(new ScalarRow(s.Own, s.Opponent, sc, ApplyCloseWeight(weight, sc, closeWeight)));
                }
            }
        }
    }

    internal readonly record struct ScalarRow(ulong Own, ulong Opponent, float Score, float Weight);
    internal readonly record struct SiblingPair(int ChildA, int ChildB, float DiffTarget, float Lambda);

    internal sealed class SiblingPairData
    {
        public required Encoded Children { get; init; }
        public required SiblingPair[] Pairs { get; init; }
        public required int SkippedTies { get; init; }
    }

    internal static List<SiblingPair> BuildParentPairs(
        SiblingGroup g,
        int baseIdx,
        double baseLambda,
        double pairMinGap,
        double pairFocus,
        string pairFocusNorm,
        out int skippedTies)
    {
        skippedTies = 0;
        var result = new List<SiblingPair>();
        if (g.Children.Length < 2)
        {
            return result;
        }

        double bestParentScore = double.NegativeInfinity;
        for (int i = 0; i < g.Children.Length; i++)
        {
            double ps = -g.Children[i].ScoreDiscs;
            if (ps > bestParentScore) bestParentScore = ps;
        }

        var retained = new List<(int A, int B, float DiffTarget, double RawLambda)>();
        double focusMult = pairFocusNorm == "parent"
            ? (pairFocus > 1.0 ? pairFocus : 2.0)
            : pairFocus;

        for (int a = 0; a < g.Children.Length; a++)
        {
            for (int b = a + 1; b < g.Children.Length; b++)
            {
                double gap = Math.Abs(g.Children[a].ScoreDiscs - g.Children[b].ScoreDiscs);
                double minGap = Math.Max(pairMinGap, (g.Children[a].UncertaintyCenti + g.Children[b].UncertaintyCenti) / 100.0);
                if (gap <= minGap)
                {
                    skippedTies++;
                    continue;
                }

                double sA = -g.Children[a].ScoreDiscs;
                double sB = -g.Children[b].ScoreDiscs;
                double lam = baseLambda;
                if (pairFocusNorm == "parent")
                {
                    bool focused = Math.Min(bestParentScore - sA, bestParentScore - sB) <= 4.0
                        && Math.Abs(sA - sB) <= 6.0;
                    if (focused)
                    {
                        lam *= focusMult;
                    }
                }
                else if (pairFocus > 1.0)
                {
                    bool nearBest = sA >= bestParentScore - 4.0 || sB >= bestParentScore - 4.0;
                    if (nearBest)
                    {
                        lam *= pairFocus;
                    }
                }

                float diffTarget = (float)(g.Children[a].ScoreDiscs - g.Children[b].ScoreDiscs);
                retained.Add((baseIdx + a, baseIdx + b, diffTarget, lam));
            }
        }

        if (retained.Count == 0)
        {
            return result;
        }

        double scale = 1.0;
        if (pairFocusNorm == "parent")
        {
            double origSum = retained.Count * baseLambda;
            double rawSum = retained.Sum(r => r.RawLambda);
            if (rawSum > 0)
            {
                scale = origSum / rawSum;
            }
        }

        foreach (var r in retained)
        {
            result.Add(new SiblingPair(r.A, r.B, r.DiffTarget, (float)(r.RawLambda * scale)));
        }

        return result;
    }

    internal static SiblingPairData? LoadSiblingPairData(FoldedIndex folded, int[] trainDiscs, TrainConfig cfg, StageLedger? ledger = null)
    {
        var childRows = new List<ScalarRow>();
        var pairs = new List<SiblingPair>();
        int skippedTies = 0;

        void AppendDir(string? dir, string prefix, double dirScale)
        {
            if (dir is null) return;
            foreach (int d in trainDiscs)
            {
                HashSet<BoardKey>? excluded = LoadExcludedBoards(cfg.DataDir, d, cfg.ExcludeSplits, cfg.ExcludedBoards);
                foreach (SiblingGroup g in LabeledData.ReadAllSibShards(dir, prefix, Split.Train, d))
                {
                    if (ledger is not null) ledger.SibGroupsRead++;
                    if (g.Children.Length < 2)
                    {
                        if (ledger is not null) ledger.SibGroupsDropped++;
                        continue;
                    }

                    if (excluded is not null && g.Children.Any(c => excluded.Contains(BoardKey.Of(c.Own, c.Opponent))))
                    {
                        if (ledger is not null) ledger.SibGroupsDropped++;
                        continue;
                    }

                    int baseIdx = childRows.Count;
                    for (int i = 0; i < g.Children.Length; i++)
                    {
                        LabeledSample c = g.Children[i];
                        childRows.Add(new ScalarRow(c.Own, c.Opponent, (float)c.ScoreDiscs, 1.0f));
                    }

                    double baseLambda = cfg.PairWeight * dirScale / Math.Max(1, g.Children.Length - 1);
                    List<SiblingPair> groupPairs = BuildParentPairs(
                        g, baseIdx, baseLambda, cfg.PairMinGap, cfg.PairFocus, cfg.PairFocusNorm, out int groupSkipped);
                    skippedTies += groupSkipped;
                    if (groupPairs.Count == 0)
                    {
                        if (ledger is not null) ledger.SibGroupsDropped++;
                        continue;
                    }

                    if (ledger is not null)
                    {
                        ledger.SibGroupsKept++;
                        ledger.PairsKept += groupPairs.Count;
                        foreach (SiblingPair gp in groupPairs) ledger.PairMass += gp.Lambda;
                    }

                    pairs.AddRange(groupPairs);
                }
            }
        }

        AppendDir(cfg.SiblingsDir, cfg.SibPrefix, 1.0);
        double scale2 = cfg.SibScale2 ?? (cfg.ExtraDataDir2 is not null && cfg.ExtraWeight > 0 ? Math.Max(1.0, cfg.ExtraWeight2 / cfg.ExtraWeight) : 1.0);
        AppendDir(cfg.SiblingsDir2, cfg.SibPrefix2, scale2);
        if (cfg.SiblingsDirs is { Length: > 0 })
        {
            foreach (SibSourceSpec spec in cfg.SiblingsDirs)
            {
                AppendDir(spec.Dir, spec.Prefix, spec.Scale);
            }
        }

        if (pairs.Count == 0)
        {
            return null;
        }

        Encoded children = EncodeScalarRows(folded, childRows, hasWeights: false, cfg.Mobility, cfg.Workers, cfg.Mobility2D);
        return new SiblingPairData
        {
            Children = children,
            Pairs = pairs.ToArray(),
            SkippedTies = skippedTies,
        };
    }

    private static short[] ExpandSlice(double[] weights, int offset, int length, int units)
    {
        var table = new short[length];
        for (int i = 0; i < table.Length; i++)
        {
            table[i] = (short)Math.Clamp(Math.Round(weights[offset + i] * units, MidpointRounding.AwayFromZero), short.MinValue, short.MaxValue);
        }

        return table;
    }

    private static double Fraction(Options options, string name, double defaultValue)
    {
        string? text = options.Text(name);
        return text is null ? defaultValue
            : double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && value > 0 ? value
            : throw new ArgumentException($"--{name} must be a positive number.");
    }

    private static double NonNegativeDouble(Options options, string name, double defaultValue)
    {
        string? text = options.Text(name);
        return text is null ? defaultValue
            : double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && value >= 0 ? value
            : throw new ArgumentException($"--{name} must be a non-negative number.");
    }

    private static string[] SplitCsv(string text) =>
        text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    internal static SibSourceSpec[] ParseSiblingsDirs(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var list = new List<SibSourceSpec>();
        foreach (string rawSpec in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] parts = rawSpec.Split('|', StringSplitOptions.TrimEntries);
            string dir = parts[0];
            if (!Directory.Exists(dir))
            {
                throw new DirectoryNotFoundException($"--siblings-dirs folder does not exist: {dir}");
            }

            string prefix = parts.Length >= 2 && !string.IsNullOrWhiteSpace(parts[1]) ? parts[1] : "sib";
            double scale = parts.Length >= 3 && !string.IsNullOrWhiteSpace(parts[2])
                ? double.Parse(parts[2], CultureInfo.InvariantCulture)
                : 1.0;
            if (scale < 0)
            {
                throw new ArgumentException($"--siblings-dirs scale must be non-negative: {rawSpec}");
            }

            list.Add(new SibSourceSpec(dir, prefix, scale));
        }

        return list.ToArray();
    }

    private static double[] ParseRefMassWeights(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [1.0, 4.0, 8.0];
        }

        string[] parts = SplitCsv(text);
        if (parts.Length != 3)
        {
            throw new ArgumentException("--ref-mass-weights must have 3 comma-separated non-negative numbers (bg,extra1,extra2).");
        }

        var w = new double[3];
        for (int i = 0; i < 3; i++)
        {
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out w[i]) || w[i] < 0)
            {
                throw new ArgumentException($"Invalid --ref-mass-weights value: '{parts[i]}'.");
            }
        }

        return w;
    }

    /// <summary>
    /// Positions as their folded weight numbers and scores.
    /// </summary>
    internal sealed class Encoded : CoordRoundOptimizer.IEncodedRows
    {
        private const int BlockRows = 1 << 22;
        private readonly ushort[][] _blocks;

        public Encoded(int count, int[] featureBase, float[] scores, float[]? rowWeights = null)
        {
            Count = count;
            FeatureBase = featureBase;
            Scores = scores;
            RowWeights = rowWeights;
            int features = featureBase.Length;
            _blocks = new ushort[(count + BlockRows - 1) / BlockRows][];
            for (int b = 0; b < _blocks.Length; b++)
            {
                _blocks[b] = new ushort[(long)Math.Min(BlockRows, count - (long)b * BlockRows) * features];
            }
        }

        public int Count { get; }
        public int Features => FeatureBase.Length;
        public int[] FeatureBase { get; }
        public float[] Scores { get; }
        public float[]? RowWeights { get; }
        public int BlockSize => BlockRows;
        public ushort[][] Blocks => _blocks;

        public Span<ushort> Row(int i) => _blocks[i / BlockRows].AsSpan(i % BlockRows * Features, Features);
        public ReadOnlySpan<ushort> GetRow(int i) => Row(i);
    }

    private static int[] BuildFeatureBase(FoldedIndex folded, bool mobility, bool mobility2d) => (mobility, mobility2d) switch
    {
        (true, true) => [.. folded.FeatureBase, folded.Count, folded.Count + EvalWeights.MobilitySlotsPerSide, folded.Count + EvalWeights.MobilityWeightsPerStage],
        (true, false) => [.. folded.FeatureBase, folded.Count, folded.Count + EvalWeights.MobilitySlotsPerSide],
        (false, _) => folded.FeatureBase,
    };

    private static Encoded Encode(FoldedIndex folded, Sample[] samples, bool mobility, int workers, bool mobility2d = false)
    {
        int patternFeatures = folded.Set.FeatureCount;
        int[] featureBase = BuildFeatureBase(folded, mobility, mobility2d);
        var encoded = new Encoded(samples.Length, featureBase, new float[samples.Length]);
        Parallel.For(0, workers, new ParallelOptions { MaxDegreeOfParallelism = workers }, worker =>
        {
            Span<int> raw = stackalloc int[patternFeatures];
            for (int i = worker; i < samples.Length; i += workers)
            {
                EncodeBoard(folded, samples[i].Own, samples[i].Opponent, patternFeatures, featureBase, mobility, mobility2d, raw, encoded.Row(i));
                encoded.Scores[i] = samples[i].Score;
            }
        });

        return encoded;
    }

    internal static Encoded EncodeScalarRows(FoldedIndex folded, List<ScalarRow> rows, bool hasWeights, bool mobility, int workers, bool mobility2d = false)
    {
        int patternFeatures = folded.Set.FeatureCount;
        int[] featureBase = BuildFeatureBase(folded, mobility, mobility2d);
        var scores = new float[rows.Count];
        float[]? rowWeights = hasWeights ? new float[rows.Count] : null;
        var encoded = new Encoded(rows.Count, featureBase, scores, rowWeights);
        int activeWorkers = rows.Count >= 4096 ? workers : 1;
        Parallel.For(0, activeWorkers, new ParallelOptions { MaxDegreeOfParallelism = activeWorkers }, worker =>
        {
            Span<int> raw = stackalloc int[patternFeatures];
            for (int i = worker; i < rows.Count; i += activeWorkers)
            {
                ScalarRow r = rows[i];
                EncodeBoard(folded, r.Own, r.Opponent, patternFeatures, featureBase, mobility, mobility2d, raw, encoded.Row(i));
                scores[i] = r.Score;
                if (rowWeights is not null)
                {
                    rowWeights[i] = r.Weight;
                }
            }
        });

        return encoded;
    }

    private static void EncodeBoard(
        FoldedIndex folded,
        ulong own,
        ulong opp,
        int patternFeatures,
        int[] featureBase,
        bool mobility,
        bool mobility2d,
        Span<int> raw,
        Span<ushort> row)
    {
        folded.Set.Indices(own, opp, raw);
        for (int f = 0; f < patternFeatures; f++)
        {
            row[f] = (ushort)(folded.Of(raw[f]) - featureBase[f]);
        }

        if (mobility)
        {
            int om = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(own, opp)));
            int pm = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(opp, own)));
            row[patternFeatures] = (ushort)om;
            row[patternFeatures + 1] = (ushort)pm;
            if (mobility2d)
            {
                row[patternFeatures + 2] = (ushort)(EvalWeights.CoarseMobBin(om) * EvalWeights.Mobility2DBins + EvalWeights.CoarseMobBin(pm));
            }
        }
    }

    internal sealed record Fit(int Loops, double TrainMae, double ValidationMae, double ValidationMse, double FreqValMae, double RareValMae, int FreqValN, int RareValN);

    private static int[] ComputeAppear(int count, Encoded train)
    {
        var appear = new int[count];
        int[] fb = train.FeatureBase;
        for (int i = 0; i < train.Count; i++)
        {
            ReadOnlySpan<ushort> row = train.Row(i);
            for (int f = 0; f < row.Length; f++)
            {
                appear[fb[f] + row[f]]++;
            }
        }

        return appear;
    }

    internal static double[] ComputePairNormDiagonal(int count, SiblingPairData sibData, bool[]? skipFeatureMask = null)
    {
        var diag = new double[count];
        Encoded ch = sibData.Children;
        int[] chFb = ch.FeatureBase;
        int chFeat = ch.Features;
        var deltaScratch = new int[count];
        var touched = new int[chFeat * 2];

        foreach (SiblingPair p in sibData.Pairs)
        {
            ReadOnlySpan<ushort> rowA = ch.Row(p.ChildA);
            ReadOnlySpan<ushort> rowB = ch.Row(p.ChildB);
            int touchedCount = 0;
            for (int f = 0; f < chFeat; f++)
            {
                if (skipFeatureMask is not null && skipFeatureMask[f]) continue;
                int ia = chFb[f] + rowA[f];
                int ib = chFb[f] + rowB[f];
                if (ia == ib) continue;
                if (deltaScratch[ia] == 0) touched[touchedCount++] = ia;
                deltaScratch[ia]++;
                if (deltaScratch[ib] == 0) touched[touchedCount++] = ib;
                deltaScratch[ib]--;
            }

            for (int t = 0; t < touchedCount; t++)
            {
                int idx = touched[t];
                int d = deltaScratch[idx];
                deltaScratch[idx] = 0;
                if (d != 0)
                {
                    diag[idx] += p.Lambda * (double)d * d;
                }
            }
        }

        return diag;
    }

    internal static (double[] Weights, double[] RawWeights, int[] Appear, Fit Fit) Fit1(
        int count,
        Encoded train,
        Encoded validation,
        SiblingPairData? sibData,
        TrainConfig cfg,
        double[]? initialWeights = null,
        (double[] Mu, int[] Support)? parityPrior = null,
        bool[]? skipFeatureMask = null,
        int mob2dStart = -1,
        int mob2dEnd = -1)
    {
        int workers = cfg.Workers;
        int loops = cfg.Loops;
        double rate = cfg.Rate;
        double prior = parityPrior.HasValue ? cfg.ParityPrior : cfg.Prior;
        if (cfg.Mobility2D && mob2dStart < 0)
        {
            mob2dStart = count - EvalWeights.Mobility2DResidualsPerStage;
            mob2dEnd = count;
        }
        else if (!cfg.Mobility2D)
        {
            mob2dStart = -1;
            mob2dEnd = -1;
        }
        double mob2dPrior = cfg.Mob2dPrior;
        int patience = cfg.Patience;
        int minAppear = cfg.MinAppear;
        double? clipPred = cfg.ClipPred;
        string lrMode = cfg.LrMode != "stello" ? cfg.LrMode : (cfg.EgaroucidLr ? "egaroucid" : "stello");
        bool resetAdam = cfg.ResetAdam;
        double[]? muArr = parityPrior?.Mu;
        int[]? nbrSupportArr = parityPrior?.Support;

        var weights = initialWeights is not null ? (double[])initialWeights.Clone() : new double[count];
        var best = (double[])weights.Clone();
        var m = new double[count];
        var v = new double[count];
        var appear = new int[count];
        var effectiveAppear = new double[count];
        int[] featureBase = train.FeatureBase;
        float[]? rWeights = train.RowWeights;

        for (int i = 0; i < train.Count; i++)
        {
            ReadOnlySpan<ushort> row = train.Row(i);
            double rw = rWeights is null ? 1.0 : rWeights[i];
            for (int f = 0; f < row.Length; f++)
            {
                if (skipFeatureMask is not null && skipFeatureMask[f]) continue;
                int idx = featureBase[f] + row[f];
                appear[idx]++;
                effectiveAppear[idx] += rw;
            }
        }

        // Exact pairwise Hessian diagonal: lambda * (countA[w] - countB[w])^2 across folded weights.
        if (sibData is not null && cfg.PairNorm)
        {
            double[] pairDiag = ComputePairNormDiagonal(count, sibData, skipFeatureMask);
            for (int idx = 0; idx < count; idx++)
            {
                effectiveAppear[idx] += pairDiag[idx];
            }
        }

        // Partition total scalar weight sum per row once for MAE calculation.
        double totalTrainWeight = train.Count;
        if (rWeights is not null)
        {
            totalTrainWeight = 0;
            for (int i = 0; i < rWeights.Length; i++)
            {
                totalTrainWeight += rWeights[i];
            }
        }

        double priorMult = cfg.PriorScale && train.Count > 0 ? totalTrainWeight / train.Count : 1.0;
        double scaledPrior = prior * priorMult;
        double scaledMob2dPrior = mob2dPrior * priorMult;

        double[][] partial = Enumerable.Range(0, workers).Select(_ => new double[count]).ToArray();
        double[]? childPred = sibData is not null ? new double[sibData.Children.Count] : null;
        var errors = new double[workers * 2];
        double bestMse = initialWeights is not null ? Error(best, validation, workers, errors, clipPred, skipFeatureMask).Mse : double.MaxValue;
        double bestTrainMae = 0;
        double bestMae = 0;
        int sinceBest = 0;
        int loop;
        int adamStep = 0;
        double step = rate;

        for (loop = 1; loop <= loops && step >= rate / 64; loop++)
        {
            adamStep++;
            Array.Clear(errors);
            Parallel.For(0, workers, new ParallelOptions { MaxDegreeOfParallelism = workers }, worker =>
            {
                double[] sum = partial[worker];
                Array.Clear(sum);
                double squared = 0;
                double absolute = 0;
                int first = (int)((long)train.Count * worker / workers);
                int last = (int)((long)train.Count * (worker + 1) / workers);
                int features = train.Features;
                Span<int> indices = stackalloc int[features];
                ref int baseRef = ref MemoryMarshal.GetArrayDataReference(featureBase);
                ref double wRef = ref MemoryMarshal.GetArrayDataReference(weights);
                ref double sRef = ref MemoryMarshal.GetArrayDataReference(sum);
                ref float scoreRef = ref MemoryMarshal.GetArrayDataReference(train.Scores);
                ref int idxRef = ref MemoryMarshal.GetReference(indices);
                double clipLimit = clipPred ?? double.PositiveInfinity;

                int blockSize = train.BlockSize;
                for (int i = first; i < last;)
                {
                    int b = i / blockSize;
                    int rowInBlock = i - b * blockSize;
                    int blockEnd = Math.Min(last, (b + 1) * blockSize);
                    int n = blockEnd - i;
                    ref ushort rowPtr = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(train.Blocks[b]), rowInBlock * features);

                    for (int k = 0; k < n; k++)
                    {
                        double predicted = 0;
                        int f = 0;
                        if (skipFeatureMask is null)
                        {
                            for (; f + 4 <= features; f += 4)
                            {
                                int i0 = Unsafe.Add(ref baseRef, f) + Unsafe.Add(ref rowPtr, f);
                                int i1 = Unsafe.Add(ref baseRef, f + 1) + Unsafe.Add(ref rowPtr, f + 1);
                                int i2 = Unsafe.Add(ref baseRef, f + 2) + Unsafe.Add(ref rowPtr, f + 2);
                                int i3 = Unsafe.Add(ref baseRef, f + 3) + Unsafe.Add(ref rowPtr, f + 3);
                                Unsafe.Add(ref idxRef, f) = i0;
                                Unsafe.Add(ref idxRef, f + 1) = i1;
                                Unsafe.Add(ref idxRef, f + 2) = i2;
                                Unsafe.Add(ref idxRef, f + 3) = i3;
                                predicted += Unsafe.Add(ref wRef, i0) + Unsafe.Add(ref wRef, i1)
                                           + Unsafe.Add(ref wRef, i2) + Unsafe.Add(ref wRef, i3);
                            }

                            for (; f < features; f++)
                            {
                                int idx = Unsafe.Add(ref baseRef, f) + Unsafe.Add(ref rowPtr, f);
                                Unsafe.Add(ref idxRef, f) = idx;
                                predicted += Unsafe.Add(ref wRef, idx);
                            }
                        }
                        else
                        {
                            for (; f < features; f++)
                            {
                                if (skipFeatureMask[f]) continue;
                                int idx = Unsafe.Add(ref baseRef, f) + Unsafe.Add(ref rowPtr, f);
                                Unsafe.Add(ref idxRef, f) = idx;
                                predicted += Unsafe.Add(ref wRef, idx);
                            }
                        }

                        if (clipPred.HasValue)
                        {
                            predicted = Math.Clamp(predicted, -clipLimit, clipLimit);
                        }

                        double rawRes = Unsafe.Add(ref scoreRef, i + k) - predicted;
                        double rw = rWeights is null ? 1.0 : rWeights[i + k];
                        double residual = rw * rawRes;
                        squared += rw * rawRes * rawRes;
                        absolute += rw * Math.Abs(rawRes);

                        f = 0;
                        if (skipFeatureMask is null)
                        {
                            for (; f + 4 <= features; f += 4)
                            {
                                Unsafe.Add(ref sRef, Unsafe.Add(ref idxRef, f)) += residual;
                                Unsafe.Add(ref sRef, Unsafe.Add(ref idxRef, f + 1)) += residual;
                                Unsafe.Add(ref sRef, Unsafe.Add(ref idxRef, f + 2)) += residual;
                                Unsafe.Add(ref sRef, Unsafe.Add(ref idxRef, f + 3)) += residual;
                            }

                            for (; f < features; f++)
                            {
                                Unsafe.Add(ref sRef, Unsafe.Add(ref idxRef, f)) += residual;
                            }
                        }
                        else
                        {
                            for (; f < features; f++)
                            {
                                if (skipFeatureMask[f]) continue;
                                Unsafe.Add(ref sRef, Unsafe.Add(ref idxRef, f)) += residual;
                            }
                        }

                        rowPtr = ref Unsafe.Add(ref rowPtr, features);
                    }

                    i = blockEnd;
                }

                errors[2 * worker] = squared;
                errors[2 * worker + 1] = absolute;
            });

            // Track A1 Item 1B: pairwise sibling-difference gradient accumulated alongside scalar residuals.
            if (sibData is not null && childPred is not null)
            {
                AccumulateSiblingGradients(sibData, weights, childPred, partial, workers, skipFeatureMask);
            }

            double trainMae = Enumerable.Range(0, workers).Sum(w => errors[2 * w + 1]) / Math.Max(1.0, totalTrainWeight);

            double correction1 = 1 - Math.Pow(Beta1, adamStep);
            double correction2 = 1 - Math.Pow(Beta2, adamStep);
            Parallel.For(0, workers, new ParallelOptions { MaxDegreeOfParallelism = workers }, worker =>
            {
                int first = count * worker / workers;
                int last = count * (worker + 1) / workers;
                for (int index = first; index < last; index++)
                {
                    if (appear[index] == 0)
                    {
                        continue;
                    }

                    double total = 0;
                    for (int w = 0; w < workers; w++)
                    {
                        total += partial[w][index];
                    }

                    double effApp = effectiveAppear[index];
                    double effPrior = (mob2dStart >= 0 && index >= mob2dStart && index < mob2dEnd) ? scaledMob2dPrior : scaledPrior;
                    double targetPrior = muArr is not null ? weights[index] - muArr[index] : weights[index];
                    double gradient = -(total - effPrior * targetPrior) / (effApp + effPrior);
                    m[index] = Beta1 * m[index] + (1 - Beta1) * gradient;
                    v[index] = Beta2 * v[index] + (1 - Beta2) * gradient * gradient;
                    double effStep = lrMode switch
                    {
                        "egaroucid" => step * 50.0 / Math.Min(50, Math.Max(1, appear[index])),
                        "sqrt" => step * Math.Sqrt(50.0 / Math.Min(50, Math.Max(1, appear[index]))),
                        "cap2" => step * Math.Min(2.0, 50.0 / Math.Min(50, Math.Max(1, appear[index]))),
                        "cosine" => rate * (0.01 + 0.495 * (1.0 + Math.Cos(Math.PI * Math.Min(loop - 1, loops) / Math.Max(1, loops))))
                                    * 50.0 / Math.Min(50, Math.Max(1, appear[index])),
                        _ => step,
                    };
                    weights[index] -= effStep * (m[index] / correction1) / (Math.Sqrt(v[index] / correction2) + Epsilon);
                }
            });

            (double mse, double mae) = Error(weights, validation, workers, errors, clipPred, skipFeatureMask);
            bool improved = mse < bestMse;
            if (improved)
            {
                bestMse = mse;
                bestMae = mae;
                bestTrainMae = trainMae;
                Array.Copy(weights, best, count);
                sinceBest = 0;
            }
            else if (++sinceBest >= patience)
            {
                if (lrMode == "cosine")
                {
                    break;
                }

                step /= 2;
                sinceBest = 0;
                Array.Copy(best, weights, count);
                if (resetAdam)
                {
                    Array.Clear(m);
                    Array.Clear(v);
                    adamStep = 0;
                }
            }
        }

        var rawBest = (double[])best.Clone();
        if (minAppear > 0)
        {
            int supportCutoff = cfg.ParityMinSupport >= 0 ? cfg.ParityMinSupport : 20;
            for (int index = 0; index < count; index++)
            {
                bool backedByNbr = nbrSupportArr is not null
                    && (appear[index] > 0 || cfg.ParityMinSupport >= 0)
                    && nbrSupportArr[index] >= supportCutoff;
                if (appear[index] < minAppear && !backedByNbr)
                {
                    best[index] = 0;
                }
            }

            (bestMse, bestMae) = Error(best, validation, workers, errors, clipPred, skipFeatureMask);
        }

        double freqMae = 0, rareMae = 0;
        int freqN = 0, rareN = 0;
        if (lrMode != "stello" || parityPrior.HasValue)
        {
            (freqMae, rareMae, freqN, rareN) = ValidationAppearBuckets(best, validation, appear, parityPrior.HasValue ? 0 : minAppear, clipPred);
        }

        return (best, rawBest, appear, new Fit(loop - 1, bestTrainMae, bestMae, bestMse, freqMae, rareMae, freqN, rareN));
    }

    internal static int PickNearestTrainedStage(int stage, bool[] doneMask)
    {
        int bestSame = -1;
        int bestAny = -1;
        int bestSameDist = int.MaxValue;
        int bestAnyDist = int.MaxValue;
        for (int s = 0; s < doneMask.Length; s++)
        {
            if (!doneMask[s])
            {
                continue;
            }

            int dist = Math.Abs(s - stage);
            if ((s & 1) == (stage & 1) && dist < bestSameDist)
            {
                bestSameDist = dist;
                bestSame = s;
            }

            if (dist < bestAnyDist)
            {
                bestAnyDist = dist;
                bestAny = s;
            }
        }

        return bestSame >= 0 ? bestSame : bestAny;
    }

    internal static (double[] Mu, int[] Support)?[] ComputeAllSameParityPriors(
        double[]?[] trained,
        int[]?[] counts,
        double nbrTau = 20.0,
        double tau0 = 0.05,
        bool multihop = false)
    {
        var result = new (double[] Mu, int[] Support)?[trained.Length];
        for (int s = 0; s < trained.Length; s++)
        {
            if (trained[s] is null || counts[s] is null)
            {
                continue;
            }

            result[s] = ComputeSameParityPrior(s, trained, counts, nbrTau, tau0, multihop);
        }

        return result;
    }

    /// <summary>
    /// Builds an Empirical Bayes prior <c>mu_s[i]</c> strictly from same-parity neighbour stages
    /// (<c>s ± 2</c>, plus optional <c>s ± 4</c> at <c>0.25×</c> and <c>s ± 6</c> at <c>0.06×</c> when <paramref name="multihop"/> is enabled).
    /// </summary>
    internal static (double[] Mu, int[] Support) ComputeSameParityPrior(
        int stage,
        double[]?[] trained,
        int[]?[] counts,
        double nbrTau = 20.0,
        double tau0 = 0.05,
        bool multihop = false)
    {
        int len = trained[stage]!.Length;
        var mu = new double[len];
        var support = new int[len];

        var neighbors = new List<(double[] W, int[] C, double Mult)>();
        foreach (int delta in new[] { -2, 2 })
        {
            int ns = stage + delta;
            if ((uint)ns < (uint)trained.Length && trained[ns] is { } nw && counts[ns] is { } nc)
            {
                neighbors.Add((nw, nc, 1.0));
            }
        }

        if (multihop || neighbors.Count == 0)
        {
            foreach (int delta in new[] { -4, 4 })
            {
                int ns = stage + delta;
                if ((uint)ns < (uint)trained.Length && trained[ns] is { } nw && counts[ns] is { } nc)
                {
                    neighbors.Add((nw, nc, 0.25));
                }
            }
        }

        if (multihop)
        {
            foreach (int delta in new[] { -6, 6 })
            {
                int ns = stage + delta;
                if ((uint)ns < (uint)trained.Length && trained[ns] is { } nw && counts[ns] is { } nc)
                {
                    neighbors.Add((nw, nc, 0.06));
                }
            }
        }

        if (neighbors.Count == 0)
        {
            return (mu, support);
        }

        for (int i = 0; i < len; i++)
        {
            double num = 0;
            double den = 0;
            long sup = 0;
            foreach ((double[] w, int[] c, double mult) in neighbors)
            {
                int n = c[i];
                if (n <= 0)
                {
                    continue;
                }

                double r = mult * (n / (n + nbrTau));
                num += r * w[i];
                den += r;
                sup += n;
            }

            if (den > 0)
            {
                mu[i] = num / (tau0 + den);
                support[i] = (int)Math.Min(int.MaxValue, sup);
            }
        }

        return (mu, support);
    }

    internal static double[]? BuildPerWeightKappa(
        FoldedIndex folded,
        double[] rawWeights,
        int[] appear,
        double[] mu,
        int[] nbrSupport,
        TrainConfig cfg)
    {
        if (!cfg.ParityEb && !cfg.ParityMobShrink.HasValue)
        {
            return null;
        }

        var kappa = new double[rawWeights.Length];
        Array.Fill(kappa, cfg.ParityShrink);

        if (cfg.ParityEb)
        {
            // Empirical Bayes per-shape kappa_g = sigma_noise^2 / tau_drift_g^2 estimated from medium-to-common weights.
            // We estimate per-shape relative drift tau_g^2 = mean((w - mu)^2) over well-supported weights (n>=50, sup>=100)
            // and scale base kappa inversely with tau_g^2 relative to the stage median drift, clamped to [0.35x, 3.0x].
            var shapes = folded.Set.Shapes;
            int pos = 0;
            var shapeStarts = new int[shapes.Count];
            var shapeLens = new int[shapes.Count];
            var shapeDrift = new double[shapes.Count];
            var validDrifts = new List<double>();
            for (int s = 0; s < shapes.Count; s++)
            {
                int len = shapes[s].Representatives.Count;
                shapeStarts[s] = pos;
                shapeLens[s] = len;
                double sq = 0;
                int cnt = 0;
                for (int j = pos; j < pos + len; j++)
                {
                    if (appear[j] >= 50 && nbrSupport[j] >= 100)
                    {
                        double d = rawWeights[j] - mu[j];
                        sq += d * d;
                        cnt++;
                    }
                }

                shapeDrift[s] = cnt >= 20 ? sq / cnt : -1.0;
                if (shapeDrift[s] > 1e-6)
                {
                    validDrifts.Add(shapeDrift[s]);
                }

                pos += len;
            }

            if (validDrifts.Count > 0)
            {
                validDrifts.Sort();
                double medianDrift = validDrifts[validDrifts.Count / 2];
                for (int s = 0; s < shapes.Count; s++)
                {
                    double mult = shapeDrift[s] > 1e-6
                        ? Math.Clamp(medianDrift / shapeDrift[s], 0.35, 3.0)
                        : 1.0;
                    double kShape = cfg.ParityShrink * mult;
                    for (int j = shapeStarts[s]; j < shapeStarts[s] + shapeLens[s]; j++)
                    {
                        kappa[j] = kShape;
                    }
                }
            }
        }

        if (cfg.ParityMobShrink.HasValue && rawWeights.Length > folded.Count)
        {
            for (int j = folded.Count; j < rawWeights.Length; j++)
            {
                kappa[j] = cfg.ParityMobShrink.Value;
            }
        }

        return kappa;
    }

    internal static double[] ApplyPostParityShrinkage(
        double[] rawWeights,
        int[] appear,
        double[] mu,
        int[] nbrSupport,
        double kappa,
        int minSupport,
        int minAppear = 0,
        int parityRareGate = 0,
        double[]? perWeightKappa = null)
    {
        var outW = new double[rawWeights.Length];
        for (int i = 0; i < rawWeights.Length; i++)
        {
            int n = appear[i];
            if (n > 0)
            {
                if (minAppear > 0 && n < minAppear && nbrSupport[i] < parityRareGate)
                {
                    continue;
                }

                double k = perWeightKappa is not null ? perWeightKappa[i] : kappa;
                outW[i] = nbrSupport[i] > 0
                    ? (n * rawWeights[i] + k * mu[i]) / (n + k)
                    : rawWeights[i];
            }
            else if (minSupport >= 0 && nbrSupport[i] >= minSupport)
            {
                outW[i] = mu[i];
            }
        }

        return outW;
    }

    private static void AccumulateSiblingGradients(
        SiblingPairData sibData,
        double[] weights,
        double[] childPred,
        double[][] partial,
        int workers,
        bool[]? skipFeatureMask = null)
    {
        Encoded ch = sibData.Children;
        int[] fb = ch.FeatureBase;
        int features = ch.Features;

        Parallel.For(0, workers, new ParallelOptions { MaxDegreeOfParallelism = workers }, worker =>
        {
            int first = ch.Count * worker / workers;
            int last = ch.Count * (worker + 1) / workers;
            for (int i = first; i < last; i++)
            {
                ReadOnlySpan<ushort> row = ch.Row(i);
                double p = 0;
                for (int f = 0; f < features; f++)
                {
                    if (skipFeatureMask is not null && skipFeatureMask[f]) continue;
                    p += weights[fb[f] + row[f]];
                }

                childPred[i] = p;
            }
        });

        SiblingPair[] pairs = sibData.Pairs;
        Parallel.For(0, workers, new ParallelOptions { MaxDegreeOfParallelism = workers }, worker =>
        {
            double[] sum = partial[worker];
            int first = (int)((long)pairs.Length * worker / workers);
            int last = (int)((long)pairs.Length * (worker + 1) / workers);
            for (int pi = first; pi < last; pi++)
            {
                SiblingPair p = pairs[pi];
                double predDiff = childPred[p.ChildA] - childPred[p.ChildB];
                double diffRes = p.Lambda * (p.DiffTarget - predDiff);
                ReadOnlySpan<ushort> rowA = ch.Row(p.ChildA);
                ReadOnlySpan<ushort> rowB = ch.Row(p.ChildB);
                for (int f = 0; f < features; f++)
                {
                    if (skipFeatureMask is not null && skipFeatureMask[f]) continue;
                    int ia = fb[f] + rowA[f];
                    int ib = fb[f] + rowB[f];
                    if (ia != ib)
                    {
                        sum[ia] += diffRes;
                        sum[ib] -= diffRes;
                    }
                }
            }
        });
    }

    /// <summary>
    /// Unit-test helper exposing exact analytical negative gradient (<c>total</c>) and loss for scalar + pairwise terms.
    /// </summary>
    internal static (double Loss, double[] Gradient) ComputeBatchLossAndGradForTest(
        FoldedIndex folded,
        (ulong Own, ulong Opp, double Target, double Weight)[] scalars,
        (ulong OwnA, ulong OppA, double TargetA, ulong OwnB, ulong OppB, double TargetB, double Lambda)[] pairs,
        double[] weights,
        double prior,
        bool mobility)
    {
        int weightCount = folded.Count + (mobility ? EvalWeights.MobilityWeightsPerStage : 0);
        var sRows = scalars.Select(s => new ScalarRow(s.Own, s.Opp, (float)s.Target, (float)s.Weight)).ToList();
        Encoded encScalar = EncodeScalarRows(folded, sRows, hasWeights: true, mobility, workers: 1);

        var pRows = new List<ScalarRow>(pairs.Length * 2);
        var pList = new SiblingPair[pairs.Length];
        for (int i = 0; i < pairs.Length; i++)
        {
            pRows.Add(new ScalarRow(pairs[i].OwnA, pairs[i].OppA, (float)pairs[i].TargetA, 1.0f));
            pRows.Add(new ScalarRow(pairs[i].OwnB, pairs[i].OppB, (float)pairs[i].TargetB, 1.0f));
            pList[i] = new SiblingPair(2 * i, 2 * i + 1, (float)(pairs[i].TargetA - pairs[i].TargetB), (float)pairs[i].Lambda);
        }

        Encoded encPairs = EncodeScalarRows(folded, pRows, hasWeights: false, mobility, workers: 1);
        var gradAccum = new double[weightCount];
        double loss = 0;
        int[] fb = encScalar.FeatureBase;
        int features = encScalar.Features;

        for (int i = 0; i < encScalar.Count; i++)
        {
            ReadOnlySpan<ushort> row = encScalar.Row(i);
            double pred = 0;
            for (int f = 0; f < features; f++) pred += weights[fb[f] + row[f]];
            double diff = pred - encScalar.Scores[i];
            double rw = scalars[i].Weight;
            loss += 0.5 * rw * diff * diff;
            double res = rw * (encScalar.Scores[i] - pred);
            for (int f = 0; f < features; f++) gradAccum[fb[f] + row[f]] += res;
        }

        if (pairs.Length > 0)
        {
            var sibData = new SiblingPairData { Children = encPairs, Pairs = pList, SkippedTies = 0 };
            var childPred = new double[encPairs.Count];
            var partial = new[] { gradAccum };
            AccumulateSiblingGradients(sibData, weights, childPred, partial, workers: 1);
            foreach (SiblingPair p in pList)
            {
                double diff = (childPred[p.ChildA] - childPred[p.ChildB]) - p.DiffTarget;
                loss += 0.5 * p.Lambda * diff * diff;
            }
        }

        var grad = new double[weightCount];
        for (int j = 0; j < weightCount; j++)
        {
            loss += 0.5 * prior * weights[j] * weights[j];
            grad[j] = -(gradAccum[j] - prior * weights[j]);
        }

        return (loss, grad);
    }

    internal static (double Mse, double Mae) Error(double[] weights, Encoded data, int workers, double[] errors, double? clipPred = null, bool[]? skipFeatureMask = null)
    {
        int activeWorkers = data.Count >= 10_000 ? workers : 1;
        Array.Clear(errors, 0, activeWorkers * 2);
        double clipLimit = clipPred ?? double.PositiveInfinity;
        bool doClip = clipPred.HasValue;

        Parallel.For(0, activeWorkers, new ParallelOptions { MaxDegreeOfParallelism = activeWorkers }, worker =>
        {
            double squared = 0;
            double absolute = 0;
            int first = (int)((long)data.Count * worker / activeWorkers);
            int last = (int)((long)data.Count * (worker + 1) / activeWorkers);
            int features = data.Features;
            int[] featureBase = data.FeatureBase;
            ref int baseRef = ref MemoryMarshal.GetArrayDataReference(featureBase);
            ref double wRef = ref MemoryMarshal.GetArrayDataReference(weights);
            ref float scoreRef = ref MemoryMarshal.GetArrayDataReference(data.Scores);
            int blockSize = data.BlockSize;

            for (int i = first; i < last;)
            {
                int b = i / blockSize;
                int rowInBlock = i - b * blockSize;
                int blockEnd = Math.Min(last, (b + 1) * blockSize);
                int n = blockEnd - i;
                ref ushort rowPtr = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(data.Blocks[b]), rowInBlock * features);

                for (int k = 0; k < n; k++)
                {
                    double predicted = 0;
                    int f = 0;
                    if (skipFeatureMask is null)
                    {
                        for (; f + 4 <= features; f += 4)
                        {
                            predicted += Unsafe.Add(ref wRef, Unsafe.Add(ref baseRef, f) + Unsafe.Add(ref rowPtr, f))
                                       + Unsafe.Add(ref wRef, Unsafe.Add(ref baseRef, f + 1) + Unsafe.Add(ref rowPtr, f + 1))
                                       + Unsafe.Add(ref wRef, Unsafe.Add(ref baseRef, f + 2) + Unsafe.Add(ref rowPtr, f + 2))
                                       + Unsafe.Add(ref wRef, Unsafe.Add(ref baseRef, f + 3) + Unsafe.Add(ref rowPtr, f + 3));
                        }

                        for (; f < features; f++)
                        {
                            predicted += Unsafe.Add(ref wRef, Unsafe.Add(ref baseRef, f) + Unsafe.Add(ref rowPtr, f));
                        }
                    }
                    else
                    {
                        for (; f < features; f++)
                        {
                            if (skipFeatureMask[f]) continue;
                            predicted += Unsafe.Add(ref wRef, Unsafe.Add(ref baseRef, f) + Unsafe.Add(ref rowPtr, f));
                        }
                    }

                    if (doClip)
                    {
                        predicted = Math.Clamp(predicted, -clipLimit, clipLimit);
                    }

                    double residual = Unsafe.Add(ref scoreRef, i + k) - predicted;
                    squared += residual * residual;
                    absolute += Math.Abs(residual);
                    rowPtr = ref Unsafe.Add(ref rowPtr, features);
                }

                i = blockEnd;
            }

            errors[2 * worker] = squared;
            errors[2 * worker + 1] = absolute;
        });

        double totalSq = 0;
        double totalAbs = 0;
        for (int w = 0; w < activeWorkers; w++)
        {
            totalSq += errors[2 * w];
            totalAbs += errors[2 * w + 1];
        }

        return (totalSq / data.Count, totalAbs / data.Count);
    }

    private static (double FreqMae, double RareMae, int FreqN, int RareN) ValidationAppearBuckets(
        double[] weights,
        Encoded val,
        int[] appear,
        int minAppear,
        double? clipPred)
    {
        double freqAbs = 0, rareAbs = 0;
        int freqN = 0, rareN = 0;
        int[] fb = val.FeatureBase;
        int features = val.Features;
        double clipLimit = clipPred ?? double.PositiveInfinity;

        for (int i = 0; i < val.Count; i++)
        {
            ReadOnlySpan<ushort> row = val.Row(i);
            double pred = 0;
            int minRowApp = int.MaxValue;
            for (int f = 0; f < features; f++)
            {
                int idx = fb[f] + row[f];
                pred += weights[idx];
                if (appear[idx] < minRowApp)
                {
                    minRowApp = appear[idx];
                }
            }

            if (clipPred.HasValue)
            {
                pred = Math.Clamp(pred, -clipLimit, clipLimit);
            }

            double abs = Math.Abs(val.Scores[i] - pred);
            if (minRowApp >= 50)
            {
                freqAbs += abs;
                freqN++;
            }
            else if (minRowApp >= minAppear)
            {
                rareAbs += abs;
                rareN++;
            }
        }

        return (freqN > 0 ? freqAbs / freqN : 0, rareN > 0 ? rareAbs / rareN : 0, freqN, rareN);
    }
}

/// <summary>Numbers the weights of a pattern set after folding: one number per representative of every shape.</summary>
internal sealed class FoldedIndex
{
    private readonly int[] _ofRaw;
    private readonly int[] _rawOf;

    public FoldedIndex(PatternSet set)
    {
        Set = set;
        _ofRaw = new int[set.RawSize];
        var rawOf = new List<int>();
        var shapeStart = new int[set.Shapes.Count];
        for (int s = 0; s < set.Shapes.Count; s++)
        {
            PatternShape shape = set.Shapes[s];
            if (shape.Size > ushort.MaxValue + 1)
            {
                throw new ArgumentException($"A shape of {set.Name} has {shape.Size:N0} raw indices; the trainer stores at most 65,536 per shape.");
            }

            shapeStart[s] = rawOf.Count;
            var number = new Dictionary<int, int>();
            foreach (int representative in shape.Representatives)
            {
                number[representative] = rawOf.Count;
                rawOf.Add(set.Offsets[s] + representative);
            }

            for (int raw = 0; raw < shape.Size; raw++)
            {
                _ofRaw[set.Offsets[s] + raw] = number[shape.Fold[raw]];
            }
        }

        _rawOf = rawOf.ToArray();
        var shapes = set.Shapes.ToList();
        FeatureBase = Enumerable.Range(0, set.FeatureCount).Select(f => shapeStart[shapes.IndexOf(set.ShapeOf(f))]).ToArray();
    }

    public int[] FeatureBase { get; }
    public PatternSet Set { get; }
    public int Count => _rawOf.Length;
    public int Of(int raw) => _ofRaw[raw];

    public short[] Expand(double[] weights, int units)
    {
        var table = new short[Set.RawSize];
        for (int raw = 0; raw < table.Length; raw++)
        {
            table[raw] = (short)Math.Clamp(Math.Round(weights[_ofRaw[raw]] * units, MidpointRounding.AwayFromZero), short.MinValue, short.MaxValue);
        }

        return table;
    }
}
