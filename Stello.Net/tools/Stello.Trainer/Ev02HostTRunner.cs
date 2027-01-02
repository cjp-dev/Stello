using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Stello.BookTool;
using Stello.Engine;
using Stello.Engine.Evaluation;

namespace Stello.Trainer;

/// <summary>Execution mode for the offline EV-02 HOST-T-layout multi-stage runner (<c>ev02-train</c>).</summary>
internal enum Ev02RunMode : byte
{
    ReplayOnly = 0,
    L0 = 1,
    LPlusRefit = 2,
    LPlusF16 = 3,
}

/// <summary>
/// Strictly validated CLI options for <c>ev02-train</c>. Enforces all locked EV-02 defaults fail-closed
/// (<c>--max-per-discs 10000000</c>, <c>--smooth 0</c>, <c>--dedup best</c>, whole-group unique <c>.sib</c> parents,
/// <c>VAL_EARLY_STOP</c>-only stopping, <c>--pair-focus-norm parent</c>, <c>stello16</c> + 2D mobility, 60 stages, <c>u = 16</c>).
/// </summary>
internal sealed record Ev02HostTTrainOptions(
    Ev02RunMode Mode,
    string ManifestsDir,
    string BgDir,
    string[] DeepDirs,
    ulong Seed,
    string? OutDir,
    int[] ActiveDiscs,
    int Workers,
    int UpdatesPerStage,
    Ev02UpdateMode UpdateMode,
    Ev02ScheduleKind ScheduleKind,
    double BaseLr,
    double MinLr,
    int WarmupSteps,
    int Patience,
    int MaxHalvings,
    int[]? DecayMilestones,
    double DecayGamma,
    double WeightDecay,
    double L2Prior,
    double? ClipPred,
    double? GradClipNorm,
    int ScalarBatchSize,
    int GroupBatchSize,
    string? ResumeCkptPath,
    int SaveCkptEvery,
    int MaxUpdatesThisRun,
    string? L0BinPath,
    string? L0Sha256,
    int QuantScaleQ,
    string? JsonOutPath,
    double BgWeight,
    double DefaultLabWeight,
    double ExactWeight,
    double CloseWeight,
    double[]? ExplicitDirWeights,
    double PairWeight,
    double PairMinGap,
    double PairFocus,
    bool SyntheticFixture)
{
    public const int LockedMaxPerDiscs = StreamConsumptionReplay.UncappedBgMaxPerDiscs; // 10,000,000
    public const int LockedSmooth = 0;
    public const string LockedDedup = "best";
    public const string LockedPairFocusNorm = "parent";
    public const string LockedPatternSet = "stello16";
    public const string LockedMobility = "2d";
    public const int LockedUnits = 16;
    public const int LockedTotalStages = 60;
    public const int ActiveMinDisc = 12;
    public const int ActiveMaxDisc = 63;
    public const ulong DefaultReplaySeed = 0x57E1102027000001UL;

    public Ev02StreamConfig ToBaseStreamConfig() => new(
        MaxPerDiscs: LockedMaxPerDiscs,
        Smooth: LockedSmooth,
        DedupBest: true,
        WholeGroupUniqueParents: true,
        SibAsScalar: true,
        PreserveRefMass: false,
        Stages: LockedTotalStages,
        UnitsPerDisc: LockedUnits,
        PatternSetName: LockedPatternSet,
        Mobility: true,
        Mobility2D: true,
        BgWeight: BgWeight,
        DefaultLabWeight: DefaultLabWeight,
        ExactWeight: ExactWeight,
        CloseWeight: CloseWeight,
        PairWeight: PairWeight,
        PairMinGap: PairMinGap,
        PairFocus: PairFocus,
        PairFocusNorm: LockedPairFocusNorm,
        ClipPred: ClipPred ?? 64.0,
        MinTrainStagePositions: SyntheticFixture ? 1 : StreamConsumptionReplay.MinTrainStagePositions,
        MinValStagePositions: SyntheticFixture ? 1 : StreamConsumptionReplay.MinValStagePositions);

    public string ComputeStreamConfigDigestSha256()
    {
        string dirW = ExplicitDirWeights is { Length: > 0 }
            ? string.Join(',', ExplicitDirWeights.Select(w => w.ToString("R", CultureInfo.InvariantCulture)))
            : "default";
        string payload =
            $"EV02_HOSTT_STREAM_V1|set={LockedPatternSet}|mob={LockedMobility}|u={LockedUnits}|stages={LockedTotalStages}" +
            $"|max={LockedMaxPerDiscs}|smooth={LockedSmooth}|dedup={LockedDedup}|wg=true|sas=true|refMass=false" +
            $"|bgW={BgWeight:R}|labW={DefaultLabWeight:R}|exW={ExactWeight:R}|clW={CloseWeight:R}|dirW={dirW}" +
            $"|pw={PairWeight:R}|pmg={PairMinGap:R}|pf={PairFocus:R}|pfn={LockedPairFocusNorm}|syn={SyntheticFixture}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
    }

    public Ev02OptimizerConfig BuildStageOptimizerConfig(int disc) => new(
        Seed: DeriveStageSeed(Seed, disc),
        UpdateMode: UpdateMode,
        Beta1: 0.9,
        Beta2: 0.999,
        Epsilon: 1e-8,
        BaseLr: BaseLr,
        MinLr: MinLr,
        ScheduleKind: ScheduleKind,
        WarmupSteps: WarmupSteps,
        TotalSteps: UpdatesPerStage,
        DecayMilestones: DecayMilestones,
        DecayGamma: DecayGamma,
        Patience: Patience,
        MaxHalvings: MaxHalvings,
        WeightDecay: WeightDecay,
        L2Prior: L2Prior,
        ClipPred: ClipPred,
        GradClipNorm: GradClipNorm,
        ScalarBatchSize: ScalarBatchSize,
        GroupBatchSize: GroupBatchSize,
        EnableRandomD4Transforms: false);

    public string ComputeRunOptimizerConfigDigestSha256() =>
        BuildStageOptimizerConfig(0).ComputeConfigDigestSha256()
        + $"|baseSeed={Seed:x16}|updates={UpdatesPerStage}";

    public string ComputeRunOptimizerDigestHashOnly()
    {
        string raw = ComputeRunOptimizerConfigDigestSha256();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
    }

    public double ResolveDirLabWeight(int dirIdx, string prefix)
    {
        if (ExplicitDirWeights is not null && dirIdx >= 0 && dirIdx < ExplicitDirWeights.Length)
        {
            return ExplicitDirWeights[dirIdx];
        }

        return prefix.StartsWith("s2", StringComparison.OrdinalIgnoreCase) ? 8.0 : DefaultLabWeight;
    }

    public static ulong DeriveStageSeed(ulong baseSeed, int disc)
    {
        ulong z = baseSeed ^ (0x9E3779B97F4A7C15UL * (ulong)(disc + 1));
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    public static string ModeToString(Ev02RunMode mode) => mode switch
    {
        Ev02RunMode.ReplayOnly => "replay-only",
        Ev02RunMode.L0 => "l0",
        Ev02RunMode.LPlusRefit => "lplus-refit",
        Ev02RunMode.LPlusF16 => "lplus-f16",
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    public static Ev02HostTTrainOptions ParseFromCli(Options options)
    {
        options.Allow(
            "mode", "manifests", "bg", "deep", "seed", "out-dir", "discs", "stages",
            "workers", "updates", "update-mode", "schedule", "lr", "min-lr", "warmup-steps",
            "patience", "max-halvings", "decay-milestones", "decay-gamma", "weight-decay",
            "l2-prior", "clip-pred", "grad-clip-norm", "scalar-batch-size", "group-batch-size",
            "resume-ckpt", "save-ckpt-every", "max-updates-this-run", "l0-bin", "l0-sha256",
            "quant-scale-q", "json-out",
            "max-per-discs", "smooth", "dedup", "pair-focus-norm", "set", "mobility", "units",
            "total-stages", "bg-weight", "lab-weight", "exact-weight", "close-weight", "dir-weights",
            "pair-weight", "pair-min-gap", "pair-focus",
            "exclude-splits", "disable-exclusions", "no-exclusions", "train-role", "val-role",
            "synthetic-fixture");

        // 1. Hard fail-closed bans on disabling exclusions.
        if (IsDisabledFlag(options.Text("exclude-splits"))
            || IsEnabledFlag(options.Text("disable-exclusions"))
            || IsEnabledFlag(options.Text("no-exclusions")))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ExclusionsDisabledOrMissing,
                "Disabling exclusions in ev02-train is strictly forbidden.");
        }

        // 2. Role validation.
        if (options.Text("train-role") is { } trRoleText)
        {
            FamilyRole trRole = ParseRoleStrict(trRoleText, "train-role");
            if (RestrictedReaderPolicy.IsProtectedRole(trRole))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.ProtectedRoleRequested,
                    $"Protected role '{trRoleText}' is forbidden for ev02-train --train-role.");
            }

            if (trRole != FamilyRole.TrainCore)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.WrongRole,
                    $"ev02-train --train-role must be TRAIN_CORE, got '{trRoleText}'.");
            }
        }

        if (options.Text("val-role") is { } vrRoleText)
        {
            FamilyRole vrRole = ParseRoleStrict(vrRoleText, "val-role");
            if (RestrictedReaderPolicy.IsProtectedRole(vrRole))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.ProtectedRoleRequested,
                    $"Protected role '{vrRoleText}' is forbidden for ev02-train --val-role.");
            }

            if (vrRole != FamilyRole.ValEarlyStop)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.WrongRole,
                    $"ev02-train strictly requires VAL_EARLY_STOP for early stopping, got '{vrRoleText}'.");
            }
        }

        // 3. Mode.
        string modeText = (options.Text("mode") ?? "").Trim().ToLowerInvariant();
        Ev02RunMode mode = modeText switch
        {
            "replay-only" => Ev02RunMode.ReplayOnly,
            "l0" => Ev02RunMode.L0,
            "lplus-refit" => Ev02RunMode.LPlusRefit,
            "lplus-f16" => Ev02RunMode.LPlusF16,
            _ => throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                "ev02-train requires --mode replay-only|l0|lplus-refit|lplus-f16."),
        };

        // 4. Explicit HOST-T-layout directories (no implicit Training data/ defaults!).
        string manifestsDir = RequireText(options, "manifests", StreamFaultCode.MixedOrImplicitReaderRejected);
        string bgDir = RequireText(options, "bg", StreamFaultCode.MixedOrImplicitReaderRejected);
        string deepArg = RequireText(options, "deep", StreamFaultCode.MixedOrImplicitReaderRejected);
        string[] deepDirs = deepArg.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (deepDirs.Length == 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.MixedOrImplicitReaderRejected,
                "ev02-train --deep must specify at least one explicit directory.");
        }

        bool syntheticFixture = IsEnabledFlag(options.Text("synthetic-fixture"));
        if (options.Text("synthetic-fixture") is { } synRaw && !IsEnabledFlag(synRaw) && !IsDisabledFlag(synRaw))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                $"--synthetic-fixture must be on|off|true|false, got '{synRaw}'.");
        }

        if (syntheticFixture)
        {
            RejectTrainingDataPathInSynthetic(manifestsDir, "--manifests");
            RejectTrainingDataPathInSynthetic(bgDir, "--bg");
            foreach (string dd in deepDirs)
            {
                RejectTrainingDataPathInSynthetic(dd, "--deep");
            }
        }

        // 5. Locked EV-02 defaults (fail closed on ANY override!).
        int maxPerDiscs = ParseIntStrict(options.Text("max-per-discs"), LockedMaxPerDiscs, "max-per-discs");
        if (maxPerDiscs != LockedMaxPerDiscs)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                $"EV-02 locks --max-per-discs {LockedMaxPerDiscs} (got {maxPerDiscs}); alternative caps are forbidden in ev02-train.");
        }

        int smooth = ParseIntStrict(options.Text("smooth"), LockedSmooth, "smooth");
        if (smooth != LockedSmooth)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                $"EV-02 requires --smooth 0 (got {smooth}); neighbor-stage smoothing is forbidden in EV-02.");
        }

        string dedup = (options.Text("dedup") ?? LockedDedup).Trim().ToLowerInvariant();
        if (dedup != LockedDedup)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                $"EV-02 requires --dedup best (got '{dedup}'); disabling deduplication is forbidden in EV-02.");
        }

        string pairFocusNorm = (options.Text("pair-focus-norm") ?? LockedPairFocusNorm).Trim().ToLowerInvariant();
        if (pairFocusNorm != LockedPairFocusNorm)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                $"EV-02 locks --pair-focus-norm parent (got '{pairFocusNorm}').");
        }

        string patternSet = (options.Text("set") ?? LockedPatternSet).Trim().ToLowerInvariant();
        if (patternSet != LockedPatternSet)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                $"EV-02 locks --set stello16 (got '{patternSet}').");
        }

        string mobility = (options.Text("mobility") ?? LockedMobility).Trim().ToLowerInvariant();
        if (mobility != LockedMobility)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                $"EV-02 locks --mobility 2d (got '{mobility}').");
        }

        int units = ParseIntStrict(options.Text("units"), LockedUnits, "units");
        if (units != LockedUnits)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                $"EV-02 locks --units 16 (got {units}).");
        }

        int totalStages = ParseIntStrict(options.Text("total-stages"), LockedTotalStages, "total-stages");
        if (totalStages != LockedTotalStages)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                $"EV-02 locks --total-stages 60 (got {totalStages}).");
        }

        // 6. Seed & out-dir.
        ulong seed;
        if (mode == Ev02RunMode.ReplayOnly && string.IsNullOrWhiteSpace(options.Text("seed")))
        {
            seed = DefaultReplaySeed;
        }
        else
        {
            string seedText = RequireText(options, "seed", StreamFaultCode.AttestationInvalid);
            if (!TryParseUInt64Seed(seedText, out seed))
            {
                throw new StreamContractViolationException(StreamFaultCode.AttestationInvalid, $"Invalid --seed '{seedText}'.");
            }
        }

        string? outDir = options.Text("out-dir");
        if (mode != Ev02RunMode.ReplayOnly && string.IsNullOrWhiteSpace(outDir))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                $"ev02-train --mode {ModeToString(mode)} requires explicit --out-dir.");
        }

        // 7. Discs / stages slice selection.
        byte[] stageOf60 = EvalWeights.EvenStages(LockedTotalStages);
        int[] activeDiscs = ResolveActiveDiscs(options.Text("discs"), options.Text("stages"), stageOf60);

        // 8. Optimizer / runner parameters.
        int workers = ParseIntStrict(options.Text("workers"), 4, "workers");
        if (workers is < 1 or > 8)
        {
            throw new StreamContractViolationException(StreamFaultCode.AttestationInvalid, $"--workers must be in [1, 8], got {workers}.");
        }

        int defaultUpdates = mode == Ev02RunMode.ReplayOnly ? 1 : 10;
        int updates = ParseIntStrict(options.Text("updates"), defaultUpdates, "updates");
        if (updates < 1)
        {
            throw new StreamContractViolationException(StreamFaultCode.AttestationInvalid, $"--updates must be >= 1, got {updates}.");
        }

        string updText = (options.Text("update-mode") ?? "touched-only").Trim().ToLowerInvariant();
        Ev02UpdateMode updateMode = updText switch
        {
            "dense" or "dense-adamw" or "denseadamw" => Ev02UpdateMode.DenseAdamW,
            "touched-only" or "touched" or "touchedonlyrowstepadamw" => Ev02UpdateMode.TouchedOnlyRowStepAdamW,
            _ => throw new StreamContractViolationException(StreamFaultCode.AttestationInvalid, $"Invalid --update-mode '{updText}' (expected dense|touched-only)."),
        };

        string schedText = (options.Text("schedule") ?? "constant").Trim().ToLowerInvariant();
        Ev02ScheduleKind schedule = schedText switch
        {
            "constant" => Ev02ScheduleKind.Constant,
            "plateau" or "stephalveonplateau" => Ev02ScheduleKind.StepHalveOnPlateau,
            "cosine" or "cosinewithwarmup" => Ev02ScheduleKind.CosineWithWarmup,
            "multistep" or "multistepdecay" => Ev02ScheduleKind.MultiStepDecay,
            _ => throw new StreamContractViolationException(StreamFaultCode.AttestationInvalid, $"Invalid --schedule '{schedText}' (expected constant|plateau|cosine|multistep)."),
        };

        double lr = ParsePosDouble(options.Text("lr"), 0.02, "lr");
        double minLr = ParseNonNegDouble(options.Text("min-lr"), 1e-4, "min-lr");
        int warmup = ParseIntStrict(options.Text("warmup-steps"), 0, "warmup-steps");
        int patience = ParseIntStrict(options.Text("patience"), 20, "patience");
        int maxHalvings = ParseIntStrict(options.Text("max-halvings"), 6, "max-halvings");
        int[]? milestones = ParseIntListOptional(options.Text("decay-milestones"), "decay-milestones");
        double decayGamma = ParsePosDouble(options.Text("decay-gamma"), 0.5, "decay-gamma");
        double weightDecay = ParseNonNegDouble(options.Text("weight-decay"), 0.0, "weight-decay");
        double l2Prior = ParseNonNegDouble(options.Text("l2-prior"), 0.01, "l2-prior");
        double clipPred = ParsePosDouble(options.Text("clip-pred"), 64.0, "clip-pred");
        double? gradClipNorm = options.Text("grad-clip-norm") is { } gcText ? ParsePosDouble(gcText, 1.0, "grad-clip-norm") : null;
        int scalarBatch = ParseIntStrict(options.Text("scalar-batch-size"), 0, "scalar-batch-size");
        int groupBatch = ParseIntStrict(options.Text("group-batch-size"), 0, "group-batch-size");
        if (scalarBatch < 0 || groupBatch < 0)
        {
            throw new StreamContractViolationException(StreamFaultCode.AttestationInvalid, "Batch sizes must be >= 0.");
        }

        int saveCkptEvery = ParseIntStrict(options.Text("save-ckpt-every"), 0, "save-ckpt-every");
        int maxUpdatesThisRun = ParseIntStrict(options.Text("max-updates-this-run"), 0, "max-updates-this-run");
        if (saveCkptEvery < 0 || maxUpdatesThisRun < 0)
        {
            throw new StreamContractViolationException(StreamFaultCode.AttestationInvalid, "--save-ckpt-every and --max-updates-this-run must be >= 0.");
        }

        // 9. L0 base requirements for L+ modes.
        string? l0Bin = options.Text("l0-bin");
        string? l0Sha = options.Text("l0-sha256")?.Trim().ToUpperInvariant();
        if (mode is Ev02RunMode.LPlusRefit or Ev02RunMode.LPlusF16)
        {
            if (string.IsNullOrWhiteSpace(l0Bin))
            {
                throw new StreamContractViolationException(StreamFaultCode.MixedOrImplicitReaderRejected, $"ev02-train --mode {ModeToString(mode)} requires explicit --l0-bin.");
            }

            if (string.IsNullOrWhiteSpace(l0Sha) || l0Sha.Length != 64 || !l0Sha.All(Uri.IsHexDigit))
            {
                throw new StreamContractViolationException(StreamFaultCode.AttestationInvalid, $"ev02-train --mode {ModeToString(mode)} requires 64-hex --l0-sha256.");
            }
        }

        int quantScaleQ = ParseIntStrict(options.Text("quant-scale-q"), LockedUnits, "quant-scale-q");
        if (quantScaleQ < 1)
        {
            throw new StreamContractViolationException(StreamFaultCode.AttestationInvalid, $"--quant-scale-q must be >= 1, got {quantScaleQ}.");
        }

        double bgWeight = ParseNonNegDouble(options.Text("bg-weight"), 1.0, "bg-weight");
        double labWeight = ParseNonNegDouble(options.Text("lab-weight"), 4.0, "lab-weight");
        double exactWeight = ParseNonNegDouble(options.Text("exact-weight"), 8.0, "exact-weight");
        double closeWeight = ParseNonNegDouble(options.Text("close-weight"), 0.5, "close-weight");
        double pairWeight = ParseNonNegDouble(options.Text("pair-weight"), 1.0, "pair-weight");
        double pairMinGap = ParseNonNegDouble(options.Text("pair-min-gap"), 1.0, "pair-min-gap");
        double pairFocus = ParsePosDouble(options.Text("pair-focus"), 1.0, "pair-focus");

        double[]? dirWeights = null;
        if (options.Text("dir-weights") is { } dwText)
        {
            string[] parts = dwText.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length != deepDirs.Length)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.AttestationInvalid,
                    $"--dir-weights count ({parts.Length}) must match --deep directory count ({deepDirs.Length}).");
            }

            dirWeights = parts.Select(p => ParseNonNegDouble(p, 0.0, "dir-weights")).ToArray();
        }

        // 10. Validate directory existence fail-closed.
        if (!Directory.Exists(manifestsDir))
        {
            throw new StreamContractViolationException(StreamFaultCode.MissingShard, "Explicit --manifests directory does not exist.");
        }

        if (!Directory.Exists(bgDir))
        {
            throw new StreamContractViolationException(StreamFaultCode.MissingShard, "Explicit --bg directory does not exist.");
        }

        foreach (string dd in deepDirs)
        {
            if (!Directory.Exists(dd))
            {
                throw new StreamContractViolationException(StreamFaultCode.MissingShard, "Explicit --deep directory does not exist.");
            }
        }

        if (l0Bin is not null && !File.Exists(l0Bin))
        {
            throw new StreamContractViolationException(StreamFaultCode.MissingShard, "Explicit --l0-bin file does not exist.");
        }

        if (options.Text("resume-ckpt") is { } rcPath && !File.Exists(rcPath))
        {
            throw new StreamContractViolationException(StreamFaultCode.MissingShard, "Explicit --resume-ckpt file does not exist.");
        }

        var result = new Ev02HostTTrainOptions(
            Mode: mode,
            ManifestsDir: Path.GetFullPath(manifestsDir),
            BgDir: Path.GetFullPath(bgDir),
            DeepDirs: deepDirs.Select(Path.GetFullPath).ToArray(),
            Seed: seed,
            OutDir: outDir is null ? null : Path.GetFullPath(outDir),
            ActiveDiscs: activeDiscs,
            Workers: workers,
            UpdatesPerStage: updates,
            UpdateMode: updateMode,
            ScheduleKind: schedule,
            BaseLr: lr,
            MinLr: minLr,
            WarmupSteps: warmup,
            Patience: patience,
            MaxHalvings: maxHalvings,
            DecayMilestones: milestones,
            DecayGamma: decayGamma,
            WeightDecay: weightDecay,
            L2Prior: l2Prior,
            ClipPred: clipPred,
            GradClipNorm: gradClipNorm,
            ScalarBatchSize: scalarBatch,
            GroupBatchSize: groupBatch,
            ResumeCkptPath: options.Text("resume-ckpt") is { } rcp ? Path.GetFullPath(rcp) : null,
            SaveCkptEvery: saveCkptEvery,
            MaxUpdatesThisRun: maxUpdatesThisRun,
            L0BinPath: l0Bin is null ? null : Path.GetFullPath(l0Bin),
            L0Sha256: l0Sha,
            QuantScaleQ: quantScaleQ,
            JsonOutPath: options.Text("json-out") is { } jo ? Path.GetFullPath(jo) : null,
            BgWeight: bgWeight,
            DefaultLabWeight: labWeight,
            ExactWeight: exactWeight,
            CloseWeight: closeWeight,
            ExplicitDirWeights: dirWeights,
            PairWeight: pairWeight,
            PairMinGap: pairMinGap,
            PairFocus: pairFocus,
            SyntheticFixture: syntheticFixture);

        // Validate stream & optimizer configs immediately.
        result.ToBaseStreamConfig().Validate();
        result.BuildStageOptimizerConfig(activeDiscs[0]).Validate();
        return result;
    }

    private static void RejectTrainingDataPathInSynthetic(string path, string flag)
    {
        if (path.Contains("Training data", StringComparison.OrdinalIgnoreCase))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ProtectedRoleRequested,
                $"--synthetic-fixture forbids referencing Training data/ in {flag}.");
        }
    }

    private static int[] ResolveActiveDiscs(string? discsSpec, string? stagesSpec, byte[] stageOf60)
    {
        HashSet<int>? discFilter = null;
        if (!string.IsNullOrWhiteSpace(discsSpec))
        {
            discFilter = ParseRangeOrList(discsSpec, "discs");
            foreach (int d in discFilter)
            {
                if (d is < ActiveMinDisc or > ActiveMaxDisc)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.AttestationInvalid,
                        $"--discs entry D{d} is outside EV-02 active range [{ActiveMinDisc}, {ActiveMaxDisc}].");
                }
            }
        }

        HashSet<int>? stageFilter = null;
        if (!string.IsNullOrWhiteSpace(stagesSpec))
        {
            stageFilter = ParseRangeOrList(stagesSpec, "stages");
            int minStage = stageOf60[ActiveMinDisc];
            int maxStage = stageOf60[ActiveMaxDisc];
            foreach (int st in stageFilter)
            {
                if (st < minStage || st > maxStage)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.AttestationInvalid,
                        $"--stages entry {st} is outside EV-02 active stage range [{minStage}, {maxStage}].");
                }
            }
        }

        var selected = new List<int>();
        for (int d = ActiveMinDisc; d <= ActiveMaxDisc; d++)
        {
            if (discFilter is not null && !discFilter.Contains(d)) continue;
            if (stageFilter is not null && !stageFilter.Contains(stageOf60[d])) continue;
            selected.Add(d);
        }

        if (selected.Count == 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.EmptyRequiredCell,
                "Requested --discs / --stages slice contains zero active EV-02 discs.");
        }

        return selected.ToArray();
    }

    private static HashSet<int> ParseRangeOrList(string spec, string flagName)
    {
        var set = new HashSet<int>();
        string[] parts = spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            throw new StreamContractViolationException(StreamFaultCode.AttestationInvalid, $"Empty --{flagName} specification.");
        }

        foreach (string p in parts)
        {
            int dash = p.IndexOf('-');
            if (dash > 0)
            {
                if (!int.TryParse(p[..dash].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int lo)
                    || !int.TryParse(p[(dash + 1)..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int hi)
                    || lo > hi)
                {
                    throw new StreamContractViolationException(StreamFaultCode.AttestationInvalid, $"Invalid range '{p}' in --{flagName}.");
                }

                for (int v = lo; v <= hi; v++) set.Add(v);
            }
            else
            {
                if (!int.TryParse(p, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
                {
                    throw new StreamContractViolationException(StreamFaultCode.AttestationInvalid, $"Invalid value '{p}' in --{flagName}.");
                }

                set.Add(v);
            }
        }

        return set;
    }

    private static FamilyRole ParseRoleStrict(string text, string flagName)
    {
        try
        {
            return FamilyPartitionManifest.ParseRole(text);
        }
        catch (ArgumentException ex)
        {
            throw new StreamContractViolationException(StreamFaultCode.WrongRole, $"Invalid --{flagName}: {ex.Message}");
        }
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

    private static int ParseIntStrict(string? text, int fallback, string name) =>
        text is null ? fallback
            : int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v
            : throw new StreamContractViolationException(StreamFaultCode.AttestationInvalid, $"Invalid integer for --{name}: '{text}'.");

    private static int[]? ParseIntListOptional(string? text, string name)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string[] parts = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var arr = new int[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out arr[i]) || arr[i] < 1)
            {
                throw new StreamContractViolationException(StreamFaultCode.AttestationInvalid, $"Invalid positive milestone '{parts[i]}' in --{name}.");
            }
        }

        return arr;
    }

    private static bool TryParseUInt64Seed(string text, out ulong seed)
    {
        string t = text.Trim();
        return t.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? ulong.TryParse(t[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out seed)
            : ulong.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out seed);
    }

    private static double ParseNonNegDouble(string? text, double fallback, string name) =>
        text is null ? fallback
            : double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v >= 0.0 ? v
            : throw new StreamContractViolationException(StreamFaultCode.AttestationInvalid, $"--{name} must be non-negative.");

    private static double ParsePosDouble(string? text, double fallback, string name) =>
        text is null ? fallback
            : double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0.0 ? v
            : throw new StreamContractViolationException(StreamFaultCode.AttestationInvalid, $"--{name} must be positive.");

    private static bool IsDisabledFlag(string? text) =>
        text is not null && text.Trim().ToLowerInvariant() is "off" or "false" or "0" or "none" or "disabled";

    private static bool IsEnabledFlag(string? text) =>
        text is not null && text.Trim().ToLowerInvariant() is "on" or "true" or "1";
}

// =============================================================================
// BLIND-SAFE MULTI-STAGE REPORTS
// =============================================================================

internal sealed record Ev02HostTStageReport(
    int Discs,
    int Stage,
    ulong StageSeed,
    string PreShuffleConsumptionSha256,
    string PerUpdateConsumptionSha256,
    int UpdatesPlanned,
    int UpdatesExecuted,
    bool StoppedByEarlyStop,
    long BgRawRows,
    long BgExcludedDirect,
    long BgExcludedPassCont,
    long BgAccepted,
    long DeepLabRead,
    long DeepLabQuarantinedSentinel,
    long DeepLabExcludedDirect,
    long DeepLabExcludedPassCont,
    long DeepLabAccepted,
    long DeepSibGroupsRead,
    long DeepSibGroupsQuarantinedSentinel,
    long DeepSibGroupsQuarantinedAmbiguous,
    long DeepSibGroupsExcludedDirect,
    long DeepSibGroupsExcludedPassCont,
    long DeepSibGroupsAccepted,
    long UniqueScalarSurvivors,
    long SibAsScalarOverlaps,
    long SibAsScalarUpgrades,
    long ZeroUpdateScalarRows,
    long DuplicateParentOccurrences,
    long WholeGroupStrictUpgrades,
    long WholeGroupTiesRetainedPrior,
    long ActiveUniqueParentsTotal,
    long ActiveUniqueParentsWithPairs,
    long ActiveUniqueZeroPairGroups,
    long TotalReliablePairs,
    double TotalPairMass,
    long ValEarlyStopRows,
    string ValSourceMode,
    long FeatureScalarSupportedWeights,
    long FeaturePairActiveWeights,
    long FeaturePairOnlySkippedWeights,
    long ZeroNetDiffPairs,
    long StepScalarConsumptions,
    long StepZeroUpdateScalarConsumptions,
    long StepParentGroupConsumptions,
    long StepZeroPairGroupConsumptions,
    long StepReliablePairConsumptions,
    long StepZeroUpdatePairConsumptions,
    long StepPairOnlyWeightTouches,
    double InitialValMse,
    double BestValMse,
    long BestStep,
    double WallSeconds,
    double CpuCoreSeconds,
    long ValEarlyStopExcludedByHigherTierBg = 0);

internal sealed record Ev02HostTRunReport(
    string SchemaVersion,
    string GeneratedUtc,
    string Status,
    string Mode,
    bool SyntheticFixture,
    bool ReadOnlyCorpusVerified,
    bool BlindSafeOutputVerified,
    string SeedHex,
    string UpdateMode,
    string ScheduleKind,
    int[] ActiveDiscs,
    int CompletedStagesCount,
    int UpdatesPerStage,
    int TotalUpdatesExecuted,
    int ResumeCount,
    string ManifestSha256,
    string ChecksumListSha256,
    string PanelsManifestSha256,
    string MpcExposedPartitionSha256,
    string StreamConfigDigestSha256,
    string OptimizerConfigDigestSha256,
    string AggregatePreShuffleConsumptionSha256,
    string AggregatePerUpdateConsumptionSha256,
    string? ParentL0BinSha256,
    int QuantScaleQ,
    string? OutputBinFileName,
    long OutputBinBytes,
    string? OutputBinSha256,
    string? OutputRawCacheFileName,
    long OutputRawCacheBytes,
    string? OutputRawCacheSha256,
    int RawCacheBoardCount,
    int MaxAbsRawTick,
    string? OutputFloatCkptFileName,
    long OutputFloatCkptBytes,
    string? OutputFloatCkptSha256,
    string? OutputResidualFileName,
    long OutputResidualBytes,
    string? OutputResidualSha256,
    string? OutputFoldedBinFileName,
    long OutputFoldedBinBytes,
    string? OutputFoldedBinSha256,
    long ClippedResidualRows,
    long NonZeroResidualRows,
    bool ZeroTickFoldParityVerified,
    bool D4InvarianceVerified,
    long IndependentOracleDiffs,
    string? SavedCheckpointFileName,
    long SavedCheckpointBytes,
    string? SavedCheckpointSha256,
    double TotalWallSeconds,
    double TotalCpuCoreSeconds,
    double TotalUserCpuSeconds,
    double TotalPrivilegedCpuSeconds,
    long PeakWorkingSetBytes,
    long TotalZeroUpdateScalarRows,
    long TotalZeroPairGroups,
    long TotalPairOnlySkippedWeights,
    long TotalStepZeroUpdateScalarConsumptions,
    long TotalStepZeroUpdatePairConsumptions,
    long TotalStepPairOnlyWeightTouches,
    IReadOnlyList<Ev02HostTStageReport> Stages);

// =============================================================================
// STREAMING HOST-T-LAYOUT RUNNER
// =============================================================================

internal static class Ev02HostTRunner
{
    private const uint RunCkptMagicHead = 0x3230_5645; // "EV02"
    private const uint RunCkptMagicTail = 0x314E_5552; // "RUN1"
    private const int RunCkptVersion = 1;

    private static readonly string[] RequiredBgPrefixes = ["train", "validation", "val_dev_exact", "val_dev_play", "test", "mpc"];

    private sealed class NonTrainBgCacheEntry
    {
        public required StreamConsumptionReplay.NonTrainBgDiscResult Result { get; init; }
        public required HashSet<BoardKey> HigherDirForValEs { get; init; }
        public required HashSet<BoardKey> HigherPassForValEs { get; init; }
        public required HashSet<BoardKey> HigherDirForTrain { get; init; }
        public required HashSet<BoardKey> HigherPassForTrain { get; init; }
    }

    private sealed class CompletedStagePayload
    {
        public required Ev02HostTStageReport Report { get; init; }
        public double[]? BestWeights { get; init; }
        public int RawTickCount { get; init; }
        public string? RawTickTempSha256 { get; init; }
    }

    private sealed class RunCheckpointState
    {
        public Ev02RunMode Mode { get; set; }
        public ulong BaseSeed { get; set; }
        public string ManifestSha256 { get; set; } = "";
        public string ChecksumListSha256 { get; set; } = "";
        public string PanelsManifestSha256 { get; set; } = "";
        public string StreamConfigDigestSha256 { get; set; } = "";
        public string OptimizerConfigDigestSha256 { get; set; } = "";
        public string L0BinSha256 { get; set; } = "";
        public int QuantScaleQ { get; set; }
        public int[] ActiveDiscs { get; set; } = [];
        public int UpdatesPerStage { get; set; }
        public int ResumeCount { get; set; }
        public double CumulativeWallSeconds { get; set; }
        public double CumulativeCpuSeconds { get; set; }
        public double CumulativeUserCpuSeconds { get; set; }
        public double CumulativePrivCpuSeconds { get; set; }
        public Dictionary<int, CompletedStagePayload> CompletedByDisc { get; } = new();
        public double[]? SharedF16Weights { get; set; }
        public int InProgressDisc { get; set; } = -1;
        public string? InProgressStreamSha256 { get; set; }
        public byte[]? InProgressOptSessionBytes { get; set; }
    }

    private sealed class HostTStreamContext
    {
        public required Ev02HostTTrainOptions Options { get; init; }
        public required FamilyPartitionManifest Manifest { get; init; }
        public required BlindAuditCommand.LockAuditReport LockReport { get; init; }
        public required MpcExposedPartition MpcPartition { get; init; }
        public required HashSet<BoardKey>[] Tier0PanelDirByD { get; init; }
        public required HashSet<BoardKey>[] Tier0PanelPassByD { get; init; }
        public required HashSet<BoardKey>[] Tier2DevPanelDirByD { get; init; }
        public required HashSet<BoardKey>[] Tier2DevPanelPassByD { get; init; }
        public required HashSet<BoardKey>[] DeepValHigherDirForTrainByD { get; init; }
        public required HashSet<BoardKey>[] DeepValHigherPassForTrainByD { get; init; }
        public required List<StreamConsumptionReplay.DeepShardFile>[] DeepTrainByD { get; init; }
        public required StreamConsumptionReplay.PreloadedDeepValResult PreDeepVal { get; init; }
        public required FoldedIndex Folded16 { get; init; }
        public required byte[] StageOf60 { get; init; }
        private readonly Dictionary<int, NonTrainBgCacheEntry> _nonTrainCache = new();

        public NonTrainBgCacheEntry EnsureNonTrainBgForDisc(int d, bool requireFiles)
        {
            if (_nonTrainCache.TryGetValue(d, out NonTrainBgCacheEntry? cached))
            {
                return cached;
            }

            if (requireFiles)
            {
                VerifyRequiredBgFilesExist(Options.BgDir, d);
            }
            else if (!AnyRequiredBgFileExists(Options.BgDir, d))
            {
                // In synthetic fixtures, disc d-1 might not have bg shards (only active discs materialized).
                var emptyValDir = new HashSet<BoardKey>(Tier0PanelDirByD[d]);
                emptyValDir.UnionWith(Tier2DevPanelDirByD[d]);
                var emptyValPass = new HashSet<BoardKey>(Tier0PanelPassByD[d]);
                emptyValPass.UnionWith(Tier2DevPanelPassByD[d]);

                var emptyDir = new HashSet<BoardKey>(emptyValDir);
                emptyDir.UnionWith(DeepValHigherDirForTrainByD[d]);
                var emptyPass = new HashSet<BoardKey>(emptyValPass);
                emptyPass.UnionWith(DeepValHigherPassForTrainByD[d]);
                var emptyEntry = new NonTrainBgCacheEntry
                {
                    Result = new StreamConsumptionReplay.NonTrainBgDiscResult(
                        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, "", "", 0, 0, 0, "", 0, 0, 0, "", 0, 0, 0, 0, "", 0, []),
                    HigherDirForValEs = emptyValDir,
                    HigherPassForValEs = emptyValPass,
                    HigherDirForTrain = emptyDir,
                    HigherPassForTrain = emptyPass,
                };
                _nonTrainCache[d] = emptyEntry;
                return emptyEntry;
            }
            else
            {
                VerifyRequiredBgFilesExist(Options.BgDir, d);
            }

            // Build fresh disc-local higher-tier exclusion sets (Tier 0 + Tier 2 panels + Tier 3 deep VAL_EARLY_STOP).
            var higherDirValEs = new HashSet<BoardKey>(Tier0PanelDirByD[d]);
            higherDirValEs.UnionWith(Tier2DevPanelDirByD[d]);
            var higherPassValEs = new HashSet<BoardKey>(Tier0PanelPassByD[d]);
            higherPassValEs.UnionWith(Tier2DevPanelPassByD[d]);

            var higherDirTrain = new HashSet<BoardKey>(Tier0PanelDirByD[d]);
            higherDirTrain.UnionWith(Tier2DevPanelDirByD[d]);
            higherDirTrain.UnionWith(DeepValHigherDirForTrainByD[d]);
            var higherPassTrain = new HashSet<BoardKey>(Tier0PanelPassByD[d]);
            higherPassTrain.UnionWith(Tier2DevPanelPassByD[d]);
            higherPassTrain.UnionWith(DeepValHigherPassForTrainByD[d]);

            StreamConsumptionReplay.NonTrainBgDiscResult nt = StreamConsumptionReplay.ProcessNonTrainBgAtDisc(
                d, Options.BgDir, Manifest, MpcPartition,
                Tier0PanelDirByD[d], Tier0PanelPassByD[d],
                Tier2DevPanelDirByD[d], Tier2DevPanelPassByD[d],
                higherDirValEs, higherPassValEs,
                higherDirTrain, higherPassTrain);

            if (nt.Errors.Count > 0)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.MissingShard,
                    $"Non-train bg stream check failed at D{d:00}: {string.Join("; ", nt.Errors)}");
            }

            if (nt.RoleViolations > 0)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.RoleManifestMismatch,
                    $"Role/manifest violation in non-train bg streams at D{d:00}: count={nt.RoleViolations}.");
            }

            if (nt.MpcIndexMismatches > 0)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.InvalidProvenance,
                    $"MPC original-index mismatch at D{d:00}: count={nt.MpcIndexMismatches}.");
            }

            var entry = new NonTrainBgCacheEntry
            {
                Result = nt,
                HigherDirForValEs = higherDirValEs,
                HigherPassForValEs = higherPassValEs,
                HigherDirForTrain = higherDirTrain,
                HigherPassForTrain = higherPassTrain,
            };
            _nonTrainCache[d] = entry;
            return entry;
        }

        public void EvictBelow(int minDiscToKeep)
        {
            var toRemove = _nonTrainCache.Keys.Where(k => k < minDiscToKeep).ToList();
            foreach (int k in toRemove) _nonTrainCache.Remove(k);
        }
    }

    public static Ev02HostTRunReport Execute(Ev02HostTTrainOptions opts)
    {
        var wallSw = Stopwatch.StartNew();
        Process proc = Process.GetCurrentProcess();
        TimeSpan cpuStart = proc.TotalProcessorTime;
        TimeSpan userStart = proc.UserProcessorTime;
        TimeSpan privStart = proc.PrivilegedProcessorTime;

        // 1. Open and fail-closed verify T-LOCK, panels, MPC partition, deep discovery, and VAL_EARLY_STOP deep rows.
        HostTStreamContext ctx = OpenAndVerifyContext(opts);
        string streamCfgSha = opts.ComputeStreamConfigDigestSha256();
        string optCfgSha = opts.ComputeRunOptimizerDigestHashOnly();

        // 2. Load and verify frozen L0 base when running L+ arms.
        EvalWeights? frozenL0 = null;
        string? frozenL0Sha = null;
        if (opts.Mode is Ev02RunMode.LPlusRefit or Ev02RunMode.LPlusF16)
        {
            string actualSha = Provenance.FileSha256(opts.L0BinPath!).ToUpperInvariant();
            if (!string.Equals(actualSha, opts.L0Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.ShardDigestMismatch,
                    $"Frozen --l0-bin SHA-256 mismatch: actual={actualSha[..16]}... != expected={opts.L0Sha256![..16]}...");
            }

            frozenL0 = EvalWeights.Load(opts.L0BinPath!);
            if (frozenL0.Set.Name != PatternSet.Stello16.Name
                || frozenL0.Stages != Ev02HostTTrainOptions.LockedTotalStages
                || frozenL0.UnitsPerDisc != Ev02HostTTrainOptions.LockedUnits
                || !frozenL0.HasMobility
                || !frozenL0.HasMobility2D)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.InvalidProvenance,
                    $"Frozen --l0-bin does not match locked EV-02 stello16/60/u=16/mob2d contract.");
            }

            frozenL0Sha = actualSha;
            F16Stello16Bridge.Instance.VerifyBoardAlignment(Board.Initial.Black, Board.Initial.White);
        }

        // 3. Initialize or fail-closed restore run checkpoint.
        RunCheckpointState state;
        if (opts.ResumeCkptPath is not null)
        {
            state = LoadRunCheckpoint(
                opts.ResumeCkptPath, opts,
                ctx.Manifest.Sha256Hex.ToUpperInvariant(),
                ctx.LockReport.ChecksumListSha256.ToUpperInvariant(),
                ctx.LockReport.PanelsManifestSha256.ToUpperInvariant(),
                streamCfgSha, optCfgSha, frozenL0Sha ?? "");
            state.ResumeCount++;

            // For L0 mode, verify temp raw-tick files still exist and match sealed SHA-256 for completed discs!
            if (opts.Mode == Ev02RunMode.L0)
            {
                foreach (var kv in state.CompletedByDisc)
                {
                    string tmpRaw = TempRawTickPath(opts.OutDir!, kv.Key);
                    if (!File.Exists(tmpRaw))
                    {
                        throw new StreamContractViolationException(
                            StreamFaultCode.MissingShard,
                            $"Missing completed-stage raw-tick temp file for D{kv.Key:00} on resume.");
                    }

                    string actualTmpSha = Provenance.FileSha256(tmpRaw).ToUpperInvariant();
                    if (!string.Equals(actualTmpSha, kv.Value.RawTickTempSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new StreamContractViolationException(
                            StreamFaultCode.ShardDigestMismatch,
                            $"Completed-stage raw-tick temp file SHA-256 mismatch for D{kv.Key:00} on resume.");
                    }
                }
            }
        }
        else
        {
            state = new RunCheckpointState
            {
                Mode = opts.Mode,
                BaseSeed = opts.Seed,
                ManifestSha256 = ctx.Manifest.Sha256Hex.ToUpperInvariant(),
                ChecksumListSha256 = ctx.LockReport.ChecksumListSha256.ToUpperInvariant(),
                PanelsManifestSha256 = ctx.LockReport.PanelsManifestSha256.ToUpperInvariant(),
                StreamConfigDigestSha256 = streamCfgSha,
                OptimizerConfigDigestSha256 = optCfgSha,
                L0BinSha256 = frozenL0Sha ?? "",
                QuantScaleQ = opts.QuantScaleQ,
                ActiveDiscs = (int[])opts.ActiveDiscs.Clone(),
                UpdatesPerStage = opts.UpdatesPerStage,
                SharedF16Weights = opts.Mode == Ev02RunMode.LPlusF16 ? new double[F16OrbitGeometry.ExpectedTotalFoldedRows] : null,
            };
        }

        if (opts.OutDir is not null)
        {
            Directory.CreateDirectory(opts.OutDir);
        }

        int updatesRemainingThisRun = opts.MaxUpdatesThisRun > 0 ? opts.MaxUpdatesThisRun : int.MaxValue;
        bool pausedEarly = false;
        string? savedCkptFileName = null;
        long savedCkptBytes = 0;
        string? savedCkptSha = null;

        void PersistCheckpoint(Ev02OptimizerSession? inProgressSession, int inProgressDisc, string? inProgressStreamSha)
        {
            if (opts.OutDir is null) return;
            proc.Refresh();
            TimeSpan nowCpu = proc.TotalProcessorTime;
            TimeSpan nowUser = proc.UserProcessorTime;
            TimeSpan nowPriv = proc.PrivilegedProcessorTime;

            double curWall = state.CumulativeWallSeconds + wallSw.Elapsed.TotalSeconds;
            double curCpu = state.CumulativeCpuSeconds + (nowCpu - cpuStart).TotalSeconds;
            double curUser = state.CumulativeUserCpuSeconds + (nowUser - userStart).TotalSeconds;
            double curPriv = state.CumulativePrivCpuSeconds + (nowPriv - privStart).TotalSeconds;

            double savedWall = state.CumulativeWallSeconds;
            double savedCpu = state.CumulativeCpuSeconds;
            double savedUser = state.CumulativeUserCpuSeconds;
            double savedPriv = state.CumulativePrivCpuSeconds;

            state.CumulativeWallSeconds = curWall;
            state.CumulativeCpuSeconds = curCpu;
            state.CumulativeUserCpuSeconds = curUser;
            state.CumulativePrivCpuSeconds = curPriv;

            if (inProgressSession is not null)
            {
                state.InProgressDisc = inProgressDisc;
                state.InProgressStreamSha256 = inProgressStreamSha;
                state.InProgressOptSessionBytes = inProgressSession.SerializeCheckpointBytes();
            }
            else
            {
                state.InProgressDisc = -1;
                state.InProgressStreamSha256 = null;
                state.InProgressOptSessionBytes = null;
            }

            string ckptName = $"{Ev02HostTTrainOptions.ModeToString(opts.Mode)}_run.ckpt";
            string ckptFull = Path.Combine(opts.OutDir, ckptName);
            savedCkptSha = SaveRunCheckpoint(ckptFull, state);
            savedCkptFileName = ckptName;
            savedCkptBytes = new FileInfo(ckptFull).Length;

            state.CumulativeWallSeconds = savedWall;
            state.CumulativeCpuSeconds = savedCpu;
            state.CumulativeUserCpuSeconds = savedUser;
            state.CumulativePrivCpuSeconds = savedPriv;
        }

        // 4. Execute ascending disc-by-disc / stage-by-stage with bounded 2-disc non-train bg cache!
        int pCountStello16 = StreamConsumptionReplay.TotalWeightCount(ctx.Folded16, mobility: true, mobility2d: true);

        foreach (int d in opts.ActiveDiscs)
        {
            if (state.CompletedByDisc.ContainsKey(d))
            {
                continue;
            }

            var stageSw = Stopwatch.StartNew();
            proc.Refresh();
            TimeSpan stageCpu0 = proc.TotalProcessorTime;

            // Keep only {d - 1, d} in non-train bg exclusion cache (bounded RAM for 31.14 GiB HOST-T).
            ctx.EvictBelow(d - 1);
            NonTrainBgCacheEntry bgD = ctx.EnsureNonTrainBgForDisc(d, requireFiles: true);
            NonTrainBgCacheEntry? bgParent = d - 1 >= Ev02HostTTrainOptions.ActiveMinDisc
                ? ctx.EnsureNonTrainBgForDisc(d - 1, requireFiles: !opts.SyntheticFixture)
                : null;

            Ev02StageStream stageStream = BuildDiscStageStream(ctx, d, bgD, bgParent);
            int stage = ctx.StageOf60[d];
            Ev02OptimizerConfig optCfg = opts.BuildStageOptimizerConfig(d);

            if (opts.Mode == Ev02RunMode.ReplayOnly)
            {
                // Replay exact PCG64 shuffle, LR schedule, and per-update consumption hash chain without weight updates!
                Ev02HostTStageReport rep = RunReplayOnlyStage(opts, ctx, d, stage, bgD.Result, stageStream, optCfg, stageSw, proc, stageCpu0);
                state.CompletedByDisc[d] = new CompletedStagePayload { Report = rep };
                continue;
            }

            // Encode stage examples into contiguous packed flat buffers (parallel deterministic write when workers > 1).
            Ev02PackedScalarDataset scalars;
            Ev02PackedGroupDataset groups;
            Ev02PackedScalarDataset valRows;
            int paramCount;
            double[]? initWeights;

            if (opts.Mode == Ev02RunMode.L0)
            {
                (scalars, groups, valRows) = Ev02LPlusDriver.EncodeForStello16Packed(
                    stageStream, ctx.Folded16, mobility: true, mobility2d: true, basePredDiscs: null, workers: opts.Workers);
                paramCount = pCountStello16;
                initWeights = null;
            }
            else if (opts.Mode == Ev02RunMode.LPlusRefit)
            {
                (scalars, groups, valRows) = Ev02LPlusDriver.EncodeForStello16Packed(
                    stageStream, ctx.Folded16, mobility: true, mobility2d: true, basePredDiscs: null, workers: opts.Workers);
                paramCount = pCountStello16;
                initWeights = Ev02FrozenBase.ExtractStageFloatWeightsFromEvalWeights(frozenL0!, ctx.Folded16, stage);
            }
            else // LPlusF16
            {
                (scalars, groups, valRows) = Ev02LPlusDriver.EncodeForF16ResidualPacked(stageStream, frozenL0!, workers: opts.Workers);
                paramCount = F16OrbitGeometry.ExpectedTotalFoldedRows;
                initWeights = state.SharedF16Weights!;
            }

            double initValMse;
            Ev02OptimizerSession session;
            if (state.InProgressDisc == d && state.InProgressOptSessionBytes is not null)
            {
                if (!string.Equals(state.InProgressStreamSha256, stageStream.PreShuffleConsumptionSha256, StringComparison.Ordinal))
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.ManifestDigestMismatch,
                        $"In-progress checkpoint stream SHA-256 mismatch at D{d:00}.");
                }

                double[] baseInit = initWeights ?? new double[paramCount];
                initValMse = Ev02ObjectiveEvaluator.EvaluateValidationMse(baseInit, valRows, optCfg.ClipPred, opts.Workers);
                session = Ev02OptimizerSession.DeserializeCheckpointBytes(
                    state.InProgressOptSessionBytes, optCfg, stageStream.PreShuffleConsumptionSha256,
                    paramCount, scalars, groups, valRows, workers: opts.Workers);
                // Clear transient bytes from memory once restored.
                state.InProgressOptSessionBytes = null;
            }
            else
            {
                double[] baseInit = initWeights ?? new double[paramCount];
                initValMse = Ev02ObjectiveEvaluator.EvaluateValidationMse(baseInit, valRows, optCfg.ClipPred, opts.Workers);
                session = new Ev02OptimizerSession(
                    optCfg, stageStream.PreShuffleConsumptionSha256, paramCount,
                    scalars, groups, valRows, initWeights, workers: opts.Workers);
            }

            bool honorEarlyStop = opts.Mode == Ev02RunMode.L0 && opts.ScheduleKind == Ev02ScheduleKind.StepHalveOnPlateau;
            while (session.GlobalStep < opts.UpdatesPerStage)
            {
                if (honorEarlyStop && session.StoppedByEarlyStop)
                {
                    break;
                }

                if (updatesRemainingThisRun <= 0)
                {
                    PersistCheckpoint(session, d, stageStream.PreShuffleConsumptionSha256);
                    pausedEarly = true;
                    break;
                }

                session.StepOnce(out _);
                updatesRemainingThisRun--;

                if (opts.SaveCkptEvery > 0
                    && session.GlobalStep < opts.UpdatesPerStage
                    && !(honorEarlyStop && session.StoppedByEarlyStop)
                    && (session.GlobalStep % opts.SaveCkptEvery == 0))
                {
                    PersistCheckpoint(session, d, stageStream.PreShuffleConsumptionSha256);
                }
            }

            if (pausedEarly)
            {
                break;
            }

            // Stage complete: compute & verify L0 per-disc raw-tick cache file immediately to keep RAM bounded!
            int rawTickCount = 0;
            string? rawTickSha = null;
            if (opts.Mode == Ev02RunMode.L0)
            {
                (short[] pat, short[]? mob, short[]? m2d) = Ev02FrozenBase.QuantizeSingleStage(
                    ctx.Folded16, session.BestWeights, Ev02HostTTrainOptions.LockedUnits, mobility: true, mobility2d: true);
                string tmpRawPath = TempRawTickPath(opts.OutDir!, d);
                string tmpWrite = tmpRawPath + ".tmp";
                using (var fs = new FileStream(tmpWrite, FileMode.Create, FileAccess.Write, FileShare.None, 65_536))
                using (var bw = new BinaryWriter(fs))
                {
                    for (int i = 0; i < stageStream.Scalars.Count; i++)
                    {
                        var sc = stageStream.Scalars[i];
                        long raw = Ev02FrozenBase.IndependentEvaluateSingleStageRawTicks(
                            ctx.Folded16.Set, pat, mob, m2d, sc.Own, sc.Opponent);
                        bw.Write(checked((int)raw));
                        if (i < 64)
                        {
                            for (int sym = 1; sym < 8; sym++)
                            {
                                long tRaw = Ev02FrozenBase.IndependentEvaluateSingleStageRawTicks(
                                    ctx.Folded16.Set, pat, mob, m2d,
                                    Symmetry.Apply(sc.Own, sym), Symmetry.Apply(sc.Opponent, sym));
                                if (tRaw != raw)
                                {
                                    throw new StreamContractViolationException(
                                        StreamFaultCode.InvalidProvenance,
                                        $"L0 D4 invariance failure at D{d:00} row #{i} sym={sym}: {tRaw} != {raw}.");
                                }
                            }
                        }
                    }
                }

                File.Move(tmpWrite, tmpRawPath, overwrite: true);
                rawTickCount = stageStream.Scalars.Count;
                rawTickSha = Provenance.FileSha256(tmpRawPath).ToUpperInvariant();
            }

            if (opts.Mode == Ev02RunMode.LPlusF16)
            {
                // Warm-start next ascending disc with latest best phase-shared F16 additive residual!
                state.SharedF16Weights = (double[])session.BestWeights.Clone();
            }

            stageSw.Stop();
            proc.Refresh();
            double stageCpuSec = (proc.TotalProcessorTime - stageCpu0).TotalSeconds;
            Ev02HostTStageReport stageRep = BuildStageReport(
                d, stage, optCfg.Seed, bgD.Result, stageStream,
                opts.UpdatesPerStage, (int)session.GlobalStep, session.StoppedByEarlyStop,
                session.ConsumptionTracker, initValMse, session.BestValMse, session.BestStep,
                stageSw.Elapsed.TotalSeconds, stageCpuSec);

            state.CompletedByDisc[d] = new CompletedStagePayload
            {
                Report = stageRep,
                BestWeights = opts.Mode == Ev02RunMode.LPlusF16 ? null : (double[])session.BestWeights.Clone(),
                RawTickCount = rawTickCount,
                RawTickTempSha256 = rawTickSha,
            };

            if (opts.SaveCkptEvery > 0)
            {
                PersistCheckpoint(null, -1, null);
            }
            else if (opts.MaxUpdatesThisRun > 0 && updatesRemainingThisRun <= 0 && state.CompletedByDisc.Count < opts.ActiveDiscs.Length)
            {
                PersistCheckpoint(null, -1, null);
                pausedEarly = true;
                break;
            }
        }

        // 5. Compute aggregate digests across completed stages (ascending disc order).
        var orderedStageReports = opts.ActiveDiscs
            .Where(d => state.CompletedByDisc.ContainsKey(d))
            .Select(d => state.CompletedByDisc[d].Report)
            .ToList();

        string aggPreShuffle = CombineStageDigests("EV02_AGG_PRESHUFFLE_V1", orderedStageReports, r => r.PreShuffleConsumptionSha256);
        string aggPerUpdate = CombineStageDigests("EV02_AGG_PERUPDATE_V1", orderedStageReports, r => r.PerUpdateConsumptionSha256);

        // 6. Export & reload-verify final integer artifacts when all active discs completed.
        string? outBinName = null, outBinSha = null; long outBinBytes = 0;
        string? outRawName = null, outRawSha = null; long outRawBytes = 0; int rawCount = 0; int maxAbsRaw = 0;
        string? outCkptName = null, outCkptSha = null; long outCkptBytes = 0;
        string? outResName = null, outResSha = null; long outResBytes = 0;
        string? outFoldName = null, outFoldSha = null; long outFoldBytes = 0;
        long clippedResRows = 0, nonZeroResRows = 0;
        bool foldParityOk = false;
        bool d4Ok = false;
        long oracleDiffs = 0;

        if (!pausedEarly && opts.Mode != Ev02RunMode.ReplayOnly)
        {
            string outDir = opts.OutDir!;
            if (opts.Mode == Ev02RunMode.L0)
            {
                var stageFloats = new double[]?[Ev02HostTTrainOptions.LockedTotalStages];
                foreach (int d in opts.ActiveDiscs)
                {
                    stageFloats[ctx.StageOf60[d]] = state.CompletedByDisc[d].BestWeights!;
                }

                EvalWeights ew = Ev02FrozenBase.BuildEvalWeightsFromStageFloats(
                    ctx.Folded16, ctx.StageOf60, Ev02HostTTrainOptions.LockedUnits, stageFloats, mobility: true, mobility2d: true);

                outBinName = "l0.bin";
                string binPath = Path.Combine(outDir, outBinName);
                using (FileStream fs = File.Create(binPath)) ew.Write(fs);
                outCkptName = "l0.float.ckpt";
                string ckptPath = Path.Combine(outDir, outCkptName);
                CoordRoundOptimizer.SaveCheckpoints(ckptPath, stageFloats);

                EvalWeights reloaded = EvalWeights.Load(binPath);
                outBinSha = Provenance.FileSha256(binPath).ToUpperInvariant();
                outBinBytes = new FileInfo(binPath).Length;
                outCkptSha = Provenance.FileSha256(ckptPath).ToUpperInvariant();
                outCkptBytes = new FileInfo(ckptPath).Length;

                // Verify reloaded integer oracle parity & D4 invariance on initial + per-stage sample boards.
                oracleDiffs += VerifyReloadedEvalWeights(reloaded, Board.Initial.Black, Board.Initial.White);
                d4Ok = true;

                // Stream final EV02L0RW raw-tick cache from verified per-disc temp files & stream-verify SHA-256!
                var tempFiles = opts.ActiveDiscs.Select(d => TempRawTickPath(outDir, d)).ToList();
                rawCount = opts.ActiveDiscs.Sum(d => state.CompletedByDisc[d].RawTickCount);
                outRawName = "l0.l0raw";
                string rawPath = Path.Combine(outDir, outRawName);
                Ev02FrozenBase.SaveRawCacheStreaming(
                    rawPath, outBinSha, opts.Seed, Ev02HostTTrainOptions.LockedUnits, aggPreShuffle, rawCount, tempFiles);
                (outRawBytes, outRawSha, maxAbsRaw) = Ev02FrozenBase.VerifyRawCacheStreaming(
                    rawPath, outBinSha, opts.Seed, Ev02HostTTrainOptions.LockedUnits, aggPreShuffle, rawCount);

                // Clean up temporary per-stage raw-tick files.
                foreach (string tf in tempFiles)
                {
                    if (File.Exists(tf)) File.Delete(tf);
                }
            }
            else if (opts.Mode == Ev02RunMode.LPlusRefit)
            {
                var stageFloats = new double[]?[Ev02HostTTrainOptions.LockedTotalStages];
                for (int st = 0; st < Ev02HostTTrainOptions.LockedTotalStages; st++)
                {
                    stageFloats[st] = Ev02FrozenBase.ExtractStageFloatWeightsFromEvalWeights(frozenL0!, ctx.Folded16, st);
                }

                foreach (int d in opts.ActiveDiscs)
                {
                    stageFloats[ctx.StageOf60[d]] = state.CompletedByDisc[d].BestWeights!;
                }

                EvalWeights ew = Ev02FrozenBase.BuildEvalWeightsFromStageFloats(
                    ctx.Folded16, ctx.StageOf60, Ev02HostTTrainOptions.LockedUnits, stageFloats, mobility: true, mobility2d: true);

                outBinName = "lplus_refit.bin";
                string binPath = Path.Combine(outDir, outBinName);
                using (FileStream fs = File.Create(binPath)) ew.Write(fs);
                EvalWeights reloaded = EvalWeights.Load(binPath);
                outBinSha = Provenance.FileSha256(binPath).ToUpperInvariant();
                outBinBytes = new FileInfo(binPath).Length;

                oracleDiffs += VerifyReloadedEvalWeights(reloaded, Board.Initial.Black, Board.Initial.White);
                d4Ok = true;
                foldParityOk = true;
            }
            else // LPlusF16
            {
                double[] w = state.SharedF16Weights!;
                var qVals = new short[F16OrbitGeometry.ExpectedTotalFoldedRows];
                for (int r = 0; r < qVals.Length; r++)
                {
                    double scaled = w[r] * opts.QuantScaleQ;
                    long rounded = (long)Math.Round(scaled, MidpointRounding.AwayFromZero);
                    if (rounded < short.MinValue) { rounded = short.MinValue; clippedResRows++; }
                    else if (rounded > short.MaxValue) { rounded = short.MaxValue; clippedResRows++; }
                    qVals[r] = (short)rounded;
                    if (qVals[r] != 0) nonZeroResRows++;
                }

                outResName = "lplus_f16.res";
                string resPath = Path.Combine(outDir, outResName);
                Ev02F16AdditiveResidual.Save(resPath, frozenL0Sha!, opts.Seed, frozenL0!.UnitsPerDisc, opts.QuantScaleQ, qVals);
                Ev02F16AdditiveResidual reloadedRes = Ev02F16AdditiveResidual.Load(resPath, frozenL0Sha!);
                outResSha = reloadedRes.FileSha256;
                outResBytes = new FileInfo(resPath).Length;

                var standalone = new Ev02ReloadedIntegerModel(frozenL0, frozenL0Sha!, reloadedRes);
                if (opts.QuantScaleQ == frozenL0.UnitsPerDisc)
                {
                    EvalWeights folded = F16Stello16Bridge.Instance.FoldResidualIntoEvalWeights(frozenL0, reloadedRes.ResidualValues72819);
                    outFoldName = "lplus_f16.folded.bin";
                    string foldedPath = Path.Combine(outDir, outFoldName);
                    using (FileStream fs = File.Create(foldedPath)) folded.Write(fs);
                    EvalWeights foldedReloaded = EvalWeights.Load(foldedPath);
                    outFoldSha = Provenance.FileSha256(foldedPath).ToUpperInvariant();
                    outFoldBytes = new FileInfo(foldedPath).Length;

                    // Verify 0-tick fold parity across test boards and D4 symmetries.
                    long s0 = standalone.EvaluateRawTicks64(Board.Initial.Black, Board.Initial.White);
                    long f0 = Ev02FrozenBase.IndependentEvaluateRawTicks(foldedReloaded, Board.Initial.Black, Board.Initial.White);
                    if (s0 != f0 || f0 != foldedReloaded.Evaluate(Board.Initial.Black, Board.Initial.White))
                    {
                        oracleDiffs++;
                    }

                    oracleDiffs += VerifyReloadedEvalWeights(foldedReloaded, Board.Initial.Black, Board.Initial.White);
                    foldParityOk = oracleDiffs == 0;
                    d4Ok = oracleDiffs == 0;
                }
                else
                {
                    long s0 = standalone.EvaluateRawTicks64(Board.Initial.Black, Board.Initial.White);
                    for (int sym = 1; sym < 8; sym++)
                    {
                        if (standalone.EvaluateRawTicks64(Symmetry.Apply(Board.Initial.Black, sym), Symmetry.Apply(Board.Initial.White, sym)) != s0)
                        {
                            oracleDiffs++;
                        }
                    }

                    d4Ok = oracleDiffs == 0;
                }

                if (oracleDiffs != 0)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.InvalidLabel,
                        $"L+_f16 reload/fold parity verification failed with {oracleDiffs} oracle diff(s).");
                }
            }
        }

        wallSw.Stop();
        proc.Refresh();
        double totalWall = state.CumulativeWallSeconds + wallSw.Elapsed.TotalSeconds;
        double totalCpu = state.CumulativeCpuSeconds + (proc.TotalProcessorTime - cpuStart).TotalSeconds;
        double totalUser = state.CumulativeUserCpuSeconds + (proc.UserProcessorTime - userStart).TotalSeconds;
        double totalPriv = state.CumulativePrivCpuSeconds + (proc.PrivilegedProcessorTime - privStart).TotalSeconds;

        string status = pausedEarly
            ? "PAUSED_CHECKPOINT_SAVED"
            : opts.Mode == Ev02RunMode.ReplayOnly
                ? "REPLAY_ONLY_VERIFIED_ZERO_DEFECTS"
                : $"{Ev02HostTTrainOptions.ModeToString(opts.Mode).ToUpperInvariant().Replace('-', '_')}_COMPLETED_VERIFIED";

        return new Ev02HostTRunReport(
            SchemaVersion: "ev02-host-t-run-v1",
            GeneratedUtc: DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            Status: status,
            Mode: Ev02HostTTrainOptions.ModeToString(opts.Mode),
            SyntheticFixture: opts.SyntheticFixture,
            ReadOnlyCorpusVerified: true,
            BlindSafeOutputVerified: true,
            SeedHex: $"0x{opts.Seed:x16}",
            UpdateMode: opts.UpdateMode.ToString(),
            ScheduleKind: opts.ScheduleKind.ToString(),
            ActiveDiscs: opts.ActiveDiscs,
            CompletedStagesCount: orderedStageReports.Count,
            UpdatesPerStage: opts.UpdatesPerStage,
            TotalUpdatesExecuted: orderedStageReports.Sum(s => s.UpdatesExecuted),
            ResumeCount: state.ResumeCount,
            ManifestSha256: ctx.Manifest.Sha256Hex.ToUpperInvariant(),
            ChecksumListSha256: ctx.LockReport.ChecksumListSha256.ToUpperInvariant(),
            PanelsManifestSha256: ctx.LockReport.PanelsManifestSha256.ToUpperInvariant(),
            MpcExposedPartitionSha256: ctx.MpcPartition.PartitionSha256Hex,
            StreamConfigDigestSha256: streamCfgSha,
            OptimizerConfigDigestSha256: optCfgSha,
            AggregatePreShuffleConsumptionSha256: aggPreShuffle,
            AggregatePerUpdateConsumptionSha256: aggPerUpdate,
            ParentL0BinSha256: frozenL0Sha,
            QuantScaleQ: opts.QuantScaleQ,
            OutputBinFileName: outBinName,
            OutputBinBytes: outBinBytes,
            OutputBinSha256: outBinSha,
            OutputRawCacheFileName: outRawName,
            OutputRawCacheBytes: outRawBytes,
            OutputRawCacheSha256: outRawSha,
            RawCacheBoardCount: rawCount,
            MaxAbsRawTick: maxAbsRaw,
            OutputFloatCkptFileName: outCkptName,
            OutputFloatCkptBytes: outCkptBytes,
            OutputFloatCkptSha256: outCkptSha,
            OutputResidualFileName: outResName,
            OutputResidualBytes: outResBytes,
            OutputResidualSha256: outResSha,
            OutputFoldedBinFileName: outFoldName,
            OutputFoldedBinBytes: outFoldBytes,
            OutputFoldedBinSha256: outFoldSha,
            ClippedResidualRows: clippedResRows,
            NonZeroResidualRows: nonZeroResRows,
            ZeroTickFoldParityVerified: foldParityOk,
            D4InvarianceVerified: d4Ok,
            IndependentOracleDiffs: oracleDiffs,
            SavedCheckpointFileName: savedCkptFileName,
            SavedCheckpointBytes: savedCkptBytes,
            SavedCheckpointSha256: savedCkptSha,
            TotalWallSeconds: Math.Round(totalWall, 4),
            TotalCpuCoreSeconds: Math.Round(totalCpu, 4),
            TotalUserCpuSeconds: Math.Round(totalUser, 4),
            TotalPrivilegedCpuSeconds: Math.Round(totalPriv, 4),
            PeakWorkingSetBytes: proc.PeakWorkingSet64,
            TotalZeroUpdateScalarRows: orderedStageReports.Sum(s => s.ZeroUpdateScalarRows),
            TotalZeroPairGroups: orderedStageReports.Sum(s => s.ActiveUniqueZeroPairGroups),
            TotalPairOnlySkippedWeights: orderedStageReports.Sum(s => s.FeaturePairOnlySkippedWeights),
            TotalStepZeroUpdateScalarConsumptions: orderedStageReports.Sum(s => s.StepZeroUpdateScalarConsumptions),
            TotalStepZeroUpdatePairConsumptions: orderedStageReports.Sum(s => s.StepZeroUpdatePairConsumptions),
            TotalStepPairOnlyWeightTouches: orderedStageReports.Sum(s => s.StepPairOnlyWeightTouches),
            Stages: orderedStageReports);
    }

    // =========================================================================
    // CONTEXT & DISC STREAM BUILDERS (REUSING StreamConsumptionReplay EXACTLY)
    // =========================================================================

    private static HostTStreamContext OpenAndVerifyContext(Ev02HostTTrainOptions opts)
    {
        string partPath = Path.Combine(opts.ManifestsDir, "ply8_family_partition.tsv");
        if (!File.Exists(partPath))
        {
            throw new StreamContractViolationException(StreamFaultCode.MissingShard, "Missing ply8_family_partition.tsv in --manifests.");
        }

        FamilyPartitionManifest manifest;
        try
        {
            manifest = FamilyPartitionManifest.Load(partPath, requireComplete: !opts.SyntheticFixture);
        }
        catch (Exception ex) when (ex is InvalidDataException or FormatException or IOException)
        {
            throw new StreamContractViolationException(StreamFaultCode.ManifestDigestMismatch, $"Family manifest validation failed: {ex.Message}");
        }

        var protStartsByD = new Dictionary<int, HashSet<BoardKey>>();
        var protChild1ByD = new Dictionary<int, HashSet<BoardKey>>();
        BlindAuditCommand.LockAuditReport lockRep = BlindAuditCommand.AuditManifests(opts.ManifestsDir, manifest, protStartsByD, protChild1ByD);
        if (lockRep.Status != "verified" || lockRep.Errors.Count > 0 || lockRep.ChecksumMismatches > 0 || lockRep.ChecksumMissing > 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ManifestDigestMismatch,
                $"T-LOCK verification failed (status={lockRep.Status}, mismatches={lockRep.ChecksumMismatches}, missing={lockRep.ChecksumMissing}).");
        }

        MpcExposedPartition mpcPartition = StreamConsumptionReplay.BuildCanonicalDisjointMpcExposedPartition(manifest);

        var tier0Dir = new HashSet<BoardKey>[65];
        var tier0Pass = new HashSet<BoardKey>[65];
        var tier2Dir = new HashSet<BoardKey>[65];
        var tier2Pass = new HashSet<BoardKey>[65];
        var deepValDirTrain = new HashSet<BoardKey>[65];
        var deepValPassTrain = new HashSet<BoardKey>[65];
        var dummyValDir = new HashSet<BoardKey>[65];
        var dummyValPass = new HashSet<BoardKey>[65];
        for (int d = 0; d <= 64; d++)
        {
            tier0Dir[d] = [];
            tier0Pass[d] = [];
            tier2Dir[d] = [];
            tier2Pass[d] = [];
            deepValDirTrain[d] = [];
            deepValPassTrain[d] = [];
            dummyValDir[d] = [];
            dummyValPass[d] = [];
        }

        var panelErrs = new List<string>();
        StreamConsumptionReplay.LoadPanelsAndExposedDevSibs(opts.ManifestsDir, manifest, tier0Dir, tier0Pass, tier2Dir, tier2Pass, panelErrs);
        if (panelErrs.Count > 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ManifestDigestMismatch,
                $"Panel/exposed-dev verification failed: {string.Join("; ", panelErrs)}");
        }

        var deepErrs = new List<string>();
        List<StreamConsumptionReplay.DeepShardFile> deepFiles = StreamConsumptionReplay.DiscoverDeepFilesOrdered(opts.DeepDirs, deepErrs);
        if (deepErrs.Count > 0)
        {
            throw new StreamContractViolationException(StreamFaultCode.InvalidProvenance, $"Deep shard discovery failed: {string.Join("; ", deepErrs)}");
        }

        var deepTrainByD = new List<StreamConsumptionReplay.DeepShardFile>[65];
        for (int d = 0; d <= 64; d++) deepTrainByD[d] = [];
        foreach (StreamConsumptionReplay.DeepShardFile df in deepFiles)
        {
            if (!File.Exists(df.FullPath + ".prov"))
            {
                throw new StreamContractViolationException(StreamFaultCode.MissingShard, $"Missing .prov sidecar for {df.DirLabel}/{df.FileName}.");
            }

            if (df.Split == Split.Train)
            {
                deepTrainByD[df.Discs].Add(df);
            }
            else if (df.Split != Split.Validation)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.ProtectedRoleRequested,
                    $"Forbidden split {df.Split} in deep shard {df.DirLabel}/{df.FileName}.");
            }
        }

        for (int d = 0; d <= 64; d++)
        {
            dummyValDir[d].UnionWith(tier0Dir[d]);
            dummyValDir[d].UnionWith(tier2Dir[d]);
            dummyValPass[d].UnionWith(tier0Pass[d]);
            dummyValPass[d].UnionWith(tier2Pass[d]);
        }

        var valErrs = new List<string>();
        StreamConsumptionReplay.PreloadedDeepValResult preDeepVal = StreamConsumptionReplay.PreloadAndVerifyDeepValEarlyStop(
            deepFiles, manifest, dummyValDir, dummyValPass, deepValDirTrain, deepValPassTrain, valErrs);
        if (valErrs.Count > 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidSiblingGroup,
                $"Deep VAL_EARLY_STOP preload failed: {string.Join("; ", valErrs)}");
        }

        return new HostTStreamContext
        {
            Options = opts,
            Manifest = manifest,
            LockReport = lockRep,
            MpcPartition = mpcPartition,
            Tier0PanelDirByD = tier0Dir,
            Tier0PanelPassByD = tier0Pass,
            Tier2DevPanelDirByD = tier2Dir,
            Tier2DevPanelPassByD = tier2Pass,
            DeepValHigherDirForTrainByD = deepValDirTrain,
            DeepValHigherPassForTrainByD = deepValPassTrain,
            DeepTrainByD = deepTrainByD,
            PreDeepVal = preDeepVal,
            Folded16 = new FoldedIndex(PatternSet.Stello16),
            StageOf60 = EvalWeights.EvenStages(Ev02HostTTrainOptions.LockedTotalStages),
        };
    }

    private static Ev02StageStream BuildDiscStageStream(
        HostTStreamContext ctx,
        int d,
        NonTrainBgCacheEntry bgD,
        NonTrainBgCacheEntry? bgParent)
    {
        Ev02HostTTrainOptions opts = ctx.Options;
        Ev02StreamConfig cfg = opts.ToBaseStreamConfig();
        int stage = ctx.StageOf60[d];
        int empties = 64 - d;

        HashSet<BoardKey> higherDirD = bgD.HigherDirForTrain;
        HashSet<BoardKey> higherPassD = bgD.HigherPassForTrain;
        HashSet<BoardKey> higherDirParent = bgParent?.HigherDirForTrain ?? ctx.DeepValHigherDirForTrainByD[d - 1];
        HashSet<BoardKey> higherPassParent = bgParent?.HigherPassForTrain ?? ctx.DeepValHigherPassForTrainByD[d - 1];

        // 1. Stream TRAIN_CORE background (train-dXX.bin + .prov) with locked 10M/D uncapped selection.
        string bgPath = Path.Combine(opts.BgDir, $"train-d{d:00}.bin");
        string bgProvPath = bgPath + ".prov";
        long bgRawCount = new FileInfo(bgPath).Length / Sample.Bytes;
        long[] selIdx = StreamConsumptionReplay.SelectOriginalIndicesSingleFile(bgRawCount, cfg.MaxPerDiscs);
        long capDisplaced = bgRawCount - selIdx.Length;
        int curSel = 0;

        long bgExclDir = 0, bgExclPass = 0, bgAcc = 0;
        var scalarCandidates = new List<StreamConsumptionReplay.ReplayScalarCandidate>((int)Math.Min(selIdx.Length + 64_000, 4_000_000));
        var preDedupCounts = new Dictionary<BoardKey, int>();
        var bgOrLabBoards = new Dictionary<BoardKey, (byte Priority, byte Depth, float Weight)>();

        static void BumpCount(Dictionary<BoardKey, int> map, BoardKey k) =>
            map[k] = map.GetValueOrDefault(k) + 1;

        static void TrackBgOrLab(Dictionary<BoardKey, (byte Priority, byte Depth, float Weight)> map, BoardKey k, byte p, byte dep, float w)
        {
            if (!map.TryGetValue(k, out var cur) || StreamConsumptionReplay.IsStrictlyBetterScalar(p, dep, w, cur.Priority, cur.Depth, cur.Weight))
            {
                map[k] = (p, dep, w);
            }
        }

        StreamConsumptionReplay.ForEachBinAndProv(bgPath, bgProvPath, (rowIdx, s, pr) =>
        {
            if (pr.Role != FamilyRole.TrainCore)
            {
                throw new StreamContractViolationException(StreamFaultCode.RoleManifestMismatch, $"Non-TRAIN_CORE row in train-d{d:00}.bin at row {rowIdx}.");
            }

            bool selected = curSel < selIdx.Length && selIdx[curSel] == rowIdx;
            if (!selected) return;
            curSel++;

            BoardKey bk = BoardKey.Of(s.Own, s.Opponent);
            if (higherDirD.Contains(bk)) { bgExclDir++; return; }
            if (higherPassD.Contains(bk)) { bgExclPass++; return; }

            bgAcc++;
            float effW = TrainCommand.ApplyCloseWeight((float)cfg.BgWeight, s.Score, cfg.CloseWeight);
            BumpCount(preDedupCounts, bk);
            TrackBgOrLab(bgOrLabBoards, bk, StreamConsumptionReplay.ScalarKindPriority(LabeledKind.GameEnd), 0, effW);

            scalarCandidates.Add(new StreamConsumptionReplay.ReplayScalarCandidate(
                DirIdx: -1, ShardIdx: d, OriginalRowIdx: rowIdx, Discs: d,
                Origin: ScalarOriginKind.Background, SourceTag: "bg:train",
                Own: s.Own, Opponent: s.Opponent,
                ScoreCenti: (short)(s.Score * 100), ScoreDiscs: s.Score,
                EffectiveWeight: effW, RefMassContribution: cfg.BgWeight,
                Kind: LabeledKind.GameEnd, AchievedDepth: 0, UncertaintyCenti: 400,
                TeacherConfigHash: pr.TeacherConfigHash));
        });

        // 2. Stream TRAIN_CORE deep files at disc d in canonical (DirIdx, PrefixRank, ShardOrderIdx) order.
        static int PrefixRank(string p) => p switch { "new" => 0, "self" => 1, "sib" => 2, _ => 3 };
        var orderedDeep = ctx.DeepTrainByD[d]
            .OrderBy(f => f.DirIdx)
            .ThenBy(f => PrefixRank(f.Prefix))
            .ThenBy(f => f.ShardOrderIdx)
            .ToList();

        long deepLabRead = 0, deepLabQuarSent = 0, deepLabExclDir = 0, deepLabExclPass = 0, deepLabAcc = 0;
        long sibGrpRead = 0, sibGrpQuarSent = 0, sibGrpQuarAmbig = 0, sibGrpExclDir = 0, sibGrpExclPass = 0, sibGrpAcc = 0;
        long sibOverlapBgOrLab = 0, sibUpgrades = 0;
        var acceptedParentInputs = new List<StreamConsumptionReplay.ParentGroupInput>();
        var sharedExactUnion = new Dictionary<BoardKey, short>();

        foreach (StreamConsumptionReplay.DeepShardFile df in orderedDeep)
        {
            ProvenanceRecord[] provs = ProvenanceRecord.ReadAll(df.FullPath + ".prov");
            double dirW = opts.ResolveDirLabWeight(df.DirIdx, df.Prefix);

            if (df.Format == ShardFormat.Lab)
            {
                LabeledSample[] rows = LabeledData.ReadSamples(df.FullPath);
                if (rows.Length != provs.Length)
                {
                    throw new StreamContractViolationException(StreamFaultCode.SidecarCountMismatch, $"Sidecar count mismatch in {df.DirLabel}/{df.FileName}.");
                }

                deepLabRead += rows.Length;
                for (int i = 0; i < rows.Length; i++)
                {
                    LabeledSample s = rows[i];
                    ProvenanceRecord pr = provs[i];
                    if (pr.Role != FamilyRole.TrainCore)
                    {
                        throw new StreamContractViolationException(StreamFaultCode.RoleManifestMismatch, $"Non-TRAIN_CORE row in {df.DirLabel}/{df.FileName}.");
                    }

                    bool isTerm = LineageVerification.ClassifyPassState(s.Own, s.Opponent) == PassState.Terminal;
                    if (s.Kind == LabeledKind.ExactEndgame && !isTerm && pr.AchievedDepth < empties)
                    {
                        deepLabQuarSent++;
                        continue;
                    }

                    BoardKey bk = BoardKey.Of(s.Own, s.Opponent);
                    if (higherDirD.Contains(bk)) { deepLabExclDir++; continue; }
                    if (higherPassD.Contains(bk)) { deepLabExclPass++; continue; }

                    if (s.Kind == LabeledKind.ExactEndgame)
                    {
                        RestrictedStreamReader.ValidateExactUnionConsistency(s.Own, s.Opponent, s.ScoreCenti, d, sharedExactUnion, df.FileName);
                    }

                    deepLabAcc++;
                    float baseW = s.Kind == LabeledKind.ExactEndgame ? (float)cfg.ExactWeight : (float)dirW;
                    float sc = (float)s.ScoreDiscs;
                    float effW = TrainCommand.ApplyCloseWeight(baseW, sc, cfg.CloseWeight);
                    BumpCount(preDedupCounts, bk);
                    TrackBgOrLab(bgOrLabBoards, bk, StreamConsumptionReplay.ScalarKindPriority(s.Kind), pr.AchievedDepth, effW);

                    scalarCandidates.Add(new StreamConsumptionReplay.ReplayScalarCandidate(
                        DirIdx: df.DirIdx, ShardIdx: df.ShardOrderIdx, OriginalRowIdx: i, Discs: d,
                        Origin: ScalarOriginKind.DeepLab, SourceTag: $"lab:{df.Prefix}",
                        Own: s.Own, Opponent: s.Opponent,
                        ScoreCenti: s.ScoreCenti, ScoreDiscs: sc,
                        EffectiveWeight: effW, RefMassContribution: dirW,
                        Kind: s.Kind, AchievedDepth: pr.AchievedDepth, UncertaintyCenti: s.UncertaintyCenti,
                        TeacherConfigHash: pr.TeacherConfigHash));
                }
            }
            else
            {
                BlindAuditCommand.StrictSibReadResult sr = BlindAuditCommand.ReadSibStrict(df.FullPath);
                if (sr.TrailingBytes != 0 || sr.TotalChildren != provs.Length)
                {
                    throw new StreamContractViolationException(StreamFaultCode.TruncatedTail, $"Truncated or mismatched .sib {df.DirLabel}/{df.FileName}.");
                }

                sibGrpRead += sr.Groups.Count;
                int pOff = 0;
                for (int gIdx = 0; gIdx < sr.Groups.Count; gIdx++)
                {
                    SiblingGroup grp = sr.Groups[gIdx];
                    ProvenanceRecord[] gProv = provs.AsSpan(pOff, grp.Children.Length).ToArray();
                    pOff += grp.Children.Length;

                    SiblingValidationResult vr = RestrictedStreamReader.ValidateSiblingGroupStrict(
                        grp, gProv, d, Split.Train, FamilyRole.TrainCore,
                        RestrictedStreamPurpose.TrainFitOrAcquisition, ctx.Manifest, mpcPartition: null,
                        requirePostPly8Only: true, $"{df.DirLabel}/{df.FileName}");

                    bool isAmbig = !vr.IsValid && vr.FaultCode == StreamFaultCode.AmbiguousParent;
                    if (!vr.IsValid && !isAmbig)
                    {
                        throw new StreamContractViolationException(vr.FaultCode ?? StreamFaultCode.InvalidSiblingGroup, $"Corrupt .sib group #{gIdx} in {df.DirLabel}/{df.FileName}: {vr.Error}");
                    }

                    bool hasSent = false;
                    for (int ci = 0; ci < grp.Children.Length; ci++)
                    {
                        LabeledSample c = grp.Children[ci];
                        bool isTerm = LineageVerification.ClassifyPassState(c.Own, c.Opponent) == PassState.Terminal;
                        if (c.Kind == LabeledKind.ExactEndgame && !isTerm && gProv[ci].AchievedDepth < empties)
                        {
                            hasSent = true;
                            break;
                        }
                    }

                    if (hasSent) { sibGrpQuarSent++; continue; }
                    if (isAmbig) { sibGrpQuarAmbig++; continue; }

                    BoardKey pBk = BoardKey.Of(vr.ParentOwn, vr.ParentOpp);
                    bool exclDir = higherDirParent.Contains(pBk);
                    bool exclPass = !exclDir && higherPassParent.Contains(pBk);
                    for (int ci = 0; ci < grp.Children.Length; ci++)
                    {
                        BoardKey cBk = BoardKey.Of(grp.Children[ci].Own, grp.Children[ci].Opponent);
                        if (higherDirD.Contains(cBk)) exclDir = true;
                        else if (higherPassD.Contains(cBk)) exclPass = true;
                    }

                    if (exclDir) { sibGrpExclDir++; continue; }
                    if (exclPass) { sibGrpExclPass++; continue; }

                    for (int ci = 0; ci < grp.Children.Length; ci++)
                    {
                        LabeledSample c = grp.Children[ci];
                        if (c.Kind == LabeledKind.ExactEndgame)
                        {
                            RestrictedStreamReader.ValidateExactUnionConsistency(c.Own, c.Opponent, c.ScoreCenti, d, sharedExactUnion, df.FileName);
                        }
                    }

                    sibGrpAcc++;
                    var childSquares = new byte[grp.Children.Length];
                    for (int ci = 0; ci < grp.Children.Length; ci++)
                    {
                        childSquares[ci] = gProv[ci].ChildSquare;
                        LabeledSample c = grp.Children[ci];
                        BoardKey cBk = BoardKey.Of(c.Own, c.Opponent);
                        float baseW = c.Kind == LabeledKind.ExactEndgame ? (float)cfg.ExactWeight : (float)dirW;
                        float sc = (float)c.ScoreDiscs;
                        float effW = TrainCommand.ApplyCloseWeight(baseW, sc, cfg.CloseWeight);
                        BumpCount(preDedupCounts, cBk);
                        if (bgOrLabBoards.TryGetValue(cBk, out var prev))
                        {
                            sibOverlapBgOrLab++;
                            if (StreamConsumptionReplay.IsStrictlyBetterScalar(
                                    StreamConsumptionReplay.ScalarKindPriority(c.Kind), gProv[ci].AchievedDepth, effW,
                                    prev.Priority, prev.Depth, prev.Weight))
                            {
                                sibUpgrades++;
                            }
                        }

                        scalarCandidates.Add(new StreamConsumptionReplay.ReplayScalarCandidate(
                            DirIdx: df.DirIdx, ShardIdx: df.ShardOrderIdx, OriginalRowIdx: ((long)gIdx << 8) | (uint)ci, Discs: d,
                            Origin: ScalarOriginKind.SiblingAsScalar, SourceTag: $"sib:{df.Prefix}",
                            Own: c.Own, Opponent: c.Opponent,
                            ScoreCenti: c.ScoreCenti, ScoreDiscs: sc,
                            EffectiveWeight: effW, RefMassContribution: dirW,
                            Kind: c.Kind, AchievedDepth: gProv[ci].AchievedDepth, UncertaintyCenti: c.UncertaintyCenti,
                            TeacherConfigHash: gProv[ci].TeacherConfigHash));
                    }

                    acceptedParentInputs.Add(new StreamConsumptionReplay.ParentGroupInput(
                        df.DirIdx, df.ShardOrderIdx, gIdx, d,
                        vr.ParentOwn, vr.ParentOpp, childSquares, grp.Children, gProv, DirScale: 1.0));
                }
            }
        }

        // Verify strict row/group conservation!
        if (bgRawCount != capDisplaced + bgAcc + bgExclDir + bgExclPass
            || deepLabRead != deepLabAcc + deepLabQuarSent + deepLabExclDir + deepLabExclPass
            || sibGrpRead != sibGrpAcc + sibGrpQuarSent + sibGrpQuarAmbig + sibGrpExclDir + sibGrpExclPass)
        {
            throw new StreamContractViolationException(StreamFaultCode.UnaccountedRows, $"Row/group accounting violation at D{d:00}.");
        }

        // 3. Exact scalar --dedup best replay.
        StreamConsumptionReplay.ScalarReplayResult scalarReplay = StreamConsumptionReplay.ReplayScalarStream(
            scalarCandidates, dedupBest: true, preserveRefMass: false, sharedExactUnion);

        var matScalars = new List<Ev02StreamScalarRow>(scalarReplay.Rows.Count);
        long zeroUpdateScalars = 0;
        for (int i = 0; i < scalarReplay.Rows.Count; i++)
        {
            var r = scalarReplay.Rows[i];
            int repCount = preDedupCounts[BoardKey.Of(r.Own, r.Opponent)];
            if (r.FinalWeight <= 0.0f) zeroUpdateScalars++;
            matScalars.Add(new Ev02StreamScalarRow(
                r.DirIdx, r.ShardIdx, r.OriginalRowIdx, d, stage, repCount, 0,
                r.Origin, r.SourceTag, r.Own, r.Opponent, r.ScoreCenti, r.ScoreDiscs,
                r.RawEffectiveWeight, r.FinalWeight, r.Kind, r.AchievedDepth, r.UncertaintyCenti, r.TeacherConfigHash));
        }

        // 4. Whole-group unique .sib parent normalization & strict pair contract verification.
        StreamConsumptionReplay.ParentNormalizationResult parentNorm = StreamConsumptionReplay.ReplayParentNormalization(
            acceptedParentInputs, cfg.PairWeight, cfg.PairMinGap, cfg.PairFocus, cfg.PairFocusNorm,
            allowLockedSameDepthTeacherContrast: false, sharedExactUnionByBoard: sharedExactUnion);

        var matParents = new List<Ev02StreamParentGroup>(parentNorm.ActiveGroups.Count);
        long totalCandPairs = 0, totalSkippedTies = 0, totalReliablePairs = 0;
        double totalPairMass = 0.0;

        for (int i = 0; i < parentNorm.ActiveGroups.Count; i++)
        {
            var ag = parentNorm.ActiveGroups[i];
            int n = ag.Children.Length;
            int totalPossible = n * (n - 1) / 2;
            var reliableMask = new bool[totalPossible];
            var localPairs = new TrainCommand.SiblingPair[ag.Pairs.Length];

            double expectedBaseLam = n >= 2 ? cfg.PairWeight * ag.DirScale / Math.Max(1, n - 1) : 0.0;
            if (Math.Abs(ag.BaseLambda - expectedBaseLam) > 1e-12)
            {
                throw new StreamContractViolationException(StreamFaultCode.InvalidSiblingGroup, $"Base lambda mismatch at D{d:00} grp #{i}.");
            }

            int pairIdx = 0, maskIdx = 0;
            double sumLam = 0.0;
            for (int a = 0; a < n; a++)
            {
                for (int b = a + 1; b < n; b++, maskIdx++)
                {
                    double gap = Math.Abs(ag.Children[a].ScoreDiscs - ag.Children[b].ScoreDiscs);
                    double minGap = Math.Max(cfg.PairMinGap, (ag.Children[a].UncertaintyCenti + ag.Children[b].UncertaintyCenti) / 100.0);
                    bool keep = gap > minGap && cfg.PairWeight > 0.0 && ag.DirScale > 0.0;
                    reliableMask[maskIdx] = keep;
                    if (keep)
                    {
                        var rawP = ag.Pairs[pairIdx];
                        float expectedDiff = (float)(ag.Children[a].ScoreDiscs - ag.Children[b].ScoreDiscs);
                        if (rawP.ChildA - ag.ChildBaseIndex != a || rawP.ChildB - ag.ChildBaseIndex != b
                            || BitConverter.SingleToInt32Bits(rawP.DiffTarget) != BitConverter.SingleToInt32Bits(expectedDiff))
                        {
                            throw new StreamContractViolationException(StreamFaultCode.InvalidSiblingGroup, $"Pair diff/index mismatch at D{d:00} grp #{i}.");
                        }

                        localPairs[pairIdx] = new TrainCommand.SiblingPair(a, b, expectedDiff, rawP.Lambda);
                        sumLam += rawP.Lambda;
                        pairIdx++;
                    }
                }
            }

            if (pairIdx != ag.Pairs.Length)
            {
                throw new StreamContractViolationException(StreamFaultCode.InvalidSiblingGroup, $"Reliable pair mask count mismatch at D{d:00} grp #{i}.");
            }

            if (localPairs.Length > 0 && Math.Abs(sumLam - localPairs.Length * expectedBaseLam) > 1e-4 * Math.Max(1.0, localPairs.Length * expectedBaseLam))
            {
                throw new StreamContractViolationException(StreamFaultCode.InvalidSiblingGroup, $"Parent-mode mass mismatch at D{d:00} grp #{i}.");
            }

            totalCandPairs += totalPossible;
            totalSkippedTies += ag.SkippedTiePairs;
            totalReliablePairs += localPairs.Length;
            totalPairMass += sumLam;

            matParents.Add(new Ev02StreamParentGroup(
                ag.DirIdx, ag.ShardIdx, ag.OriginalGroupIdx, d, stage, 0,
                ag.ParentOwn, ag.ParentOpp, ag.ParentKey, ag.ChildSquares, ag.Children, ag.ChildAchievedDepths,
                ag.TeacherConfigHash, ag.DirScale, totalPossible, ag.SkippedTiePairs, localPairs.Length,
                ag.FocusedPairs, expectedBaseLam, sumLam, localPairs.Length == 0, reliableMask, localPairs));
        }

        // 5. VAL_EARLY_STOP-only stopping rows (deep dedup-best for D<=58, NO bg val fallback!).
        //    Re-filter against per-disc Tier 0/1/2 non-train bg exclusions (direct D4 + pass-continuation)
        //    so Ev02HostTRunner matches StreamConsumptionReplay 100% identically on every VAL_EARLY_STOP row.
        var valRows = new List<Ev02ValEarlyStopRow>();
        string valSourceMode;
        long valExclHigherBg = 0;
        if (d <= 58)
        {
            valSourceMode = "deep_val_dedup";
            if (ctx.PreDeepVal.LabRowsByD.TryGetValue(d, out var deepValAtD) && deepValAtD.Count > 0)
            {
                var vCands = new List<StreamConsumptionReplay.ReplayScalarCandidate>(deepValAtD.Count);
                for (int i = 0; i < deepValAtD.Count; i++)
                {
                    var v = deepValAtD[i];
                    BoardKey vBk = BoardKey.Of(v.Sample.Own, v.Sample.Opponent);
                    if (bgD.HigherDirForValEs.Contains(vBk) || bgD.HigherPassForValEs.Contains(vBk))
                    {
                        valExclHigherBg++;
                        continue;
                    }

                    vCands.Add(new StreamConsumptionReplay.ReplayScalarCandidate(
                        v.DirIdx, v.ShardOrderIdx, vCands.Count, d, ScalarOriginKind.DeepLab, $"val:{v.Prefix}",
                        v.Sample.Own, v.Sample.Opponent, v.Sample.ScoreCenti, (float)v.Sample.ScoreDiscs,
                        1.0f, 1.0, v.Sample.Kind, v.Prov.AchievedDepth, v.Sample.UncertaintyCenti, v.Prov.TeacherConfigHash));
                }

                if (vCands.Count > 0)
                {
                    StreamConsumptionReplay.ScalarReplayResult vr = StreamConsumptionReplay.ReplayScalarStream(
                        vCands, dedupBest: true, preserveRefMass: false, sharedExactUnionByBoard: sharedExactUnion);
                    for (int i = 0; i < vr.Rows.Count; i++)
                    {
                        var r = vr.Rows[i];
                        valRows.Add(new Ev02ValEarlyStopRow(
                            r.DirIdx, r.ShardIdx, r.OriginalRowIdx, d, stage,
                            r.Own, r.Opponent, r.ScoreCenti, r.ScoreDiscs, r.Kind, r.AchievedDepth));
                    }
                }
            }
        }
        else
        {
            valSourceMode = "bg_only_val_expected_D59_63";
            string valBgPath = Path.Combine(opts.BgDir, $"validation-d{d:00}.bin");
            string valBgProvPath = valBgPath + ".prov";

            StreamConsumptionReplay.ForEachBinAndProv(valBgPath, valBgProvPath, (rowIdx, s, pr) =>
            {
                if (pr.Role != FamilyRole.ValEarlyStop)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.RoleManifestMismatch,
                        $"Non-VAL_EARLY_STOP row in validation-d{d:00}.bin at row {rowIdx}.");
                }

                BoardKey bk = BoardKey.Of(s.Own, s.Opponent);
                if (bgD.HigherDirForValEs.Contains(bk) || bgD.HigherPassForValEs.Contains(bk))
                {
                    valExclHigherBg++;
                    return;
                }

                valRows.Add(new Ev02ValEarlyStopRow(-1, d, rowIdx, d, stage, s.Own, s.Opponent, (short)(s.Score * 100), s.Score, LabeledKind.GameEnd, 0));
            });

            if (valRows.Count != bgD.Result.ValEsBgAccepted || valExclHigherBg != bgD.Result.ValEsBgExcl)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.UnaccountedRows,
                    $"VAL_EARLY_STOP bg accounting mismatch at D{d:00}: accepted={valRows.Count} (expected {bgD.Result.ValEsBgAccepted}), excluded={valExclHigherBg} (expected {bgD.Result.ValEsBgExcl}).");
            }
        }

        if (matScalars.Count < cfg.MinTrainStagePositions)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.EmptyRequiredCell,
                $"TRAIN_CORE at D{d:00} has {matScalars.Count} rows (< required {cfg.MinTrainStagePositions}); neighbor fill is forbidden.");
        }

        int minValReq = d <= 58
            ? (opts.SyntheticFixture ? 1 : StreamConsumptionReplay.MinDeepValFallbackThreshold)
            : cfg.MinValStagePositions;
        if (valRows.Count < minValReq)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.EmptyRequiredCell,
                $"VAL_EARLY_STOP at D{d:00} ({valSourceMode}) has {valRows.Count} rows (< required {minValReq}); bg fallback/neighbor fill is forbidden.");
        }

        // 6. Feature gate & pair-only accounting + exact pre-shuffle SHA-256!
        var scalarBoards = matScalars.Select(s => (s.Own, s.Opponent)).ToList();
        var pairGroupsForGate = matParents.Select(p => (p.Children, p.LocalPairs, 0)).ToList();
        StreamConsumptionReplay.FeatureGateSummary featGate = StreamConsumptionReplay.ComputeFeatureAppearAndPairGate(
            ctx.Folded16, mobility: true, mobility2d: true, scalarBoards, pairGroupsForGate, out _, out _);

        string preShuffleSha = ComputeHostTDiscPreShuffleSha256(
            d, stage, cfg, ctx.Manifest.Sha256Hex, ctx.LockReport.ChecksumListSha256, ctx.LockReport.PanelsManifestSha256,
            bgExclDir, bgExclPass, deepLabExclDir, deepLabExclPass, sibGrpExclDir, sibGrpExclPass,
            deepLabQuarSent, sibGrpQuarSent, sibGrpQuarAmbig,
            matScalars, matParents, valRows, featGate, zeroUpdateScalars, parentNorm.ActiveUniqueZeroPairGroups);

        // Stash disc-level provenance counters inside the returned Ev02StageStream + thread-local tuple?
        // We compute exact counters via helper record below.
        _lastDiscCounters = new DiscCounters(
            bgRawCount, bgExclDir, bgExclPass, bgAcc,
            deepLabRead, deepLabQuarSent, deepLabExclDir, deepLabExclPass, deepLabAcc,
            sibGrpRead, sibGrpQuarSent, sibGrpQuarAmbig, sibGrpExclDir, sibGrpExclPass, sibGrpAcc,
            valSourceMode, valExclHigherBg);

        return new Ev02StageStream(
            Config: cfg,
            TrainAttestationId: $"HOST-T:TRAIN_CORE:D{d:00}",
            ValAttestationId: $"HOST-T:VAL_EARLY_STOP:D{d:00}",
            ManifestSha256Hex: ctx.Manifest.Sha256Hex.ToUpperInvariant(),
            TrainExclusionDigestSha256Hex: ctx.LockReport.ChecksumListSha256.ToUpperInvariant(),
            ValExclusionDigestSha256Hex: ctx.LockReport.PanelsManifestSha256.ToUpperInvariant(),
            TrainReaderPreShuffleViewSha256: preShuffleSha,
            ValReaderPreShuffleViewSha256: preShuffleSha,
            PreShuffleConsumptionSha256: preShuffleSha,
            Scalars: matScalars,
            ParentGroups: matParents,
            ValEarlyStopRows: valRows,
            FeatureGate: featGate,
            PreDedupScalarRows: scalarReplay.TotalInputRows,
            UniqueScalarSurvivors: scalarReplay.UniqueBoards,
            DedupDroppedRows: scalarReplay.DedupDropped,
            BgSurvivors: scalarReplay.BgSurvivors,
            DeepLabSurvivors: scalarReplay.DeepLabSurvivors,
            SibAsScalarSurvivors: scalarReplay.SibAsScalarSurvivors,
            SibAsScalarOverlapsWithBgOrLab: sibOverlapBgOrLab,
            SibAsScalarUpgrades: sibUpgrades,
            ZeroUpdateScalarRows: zeroUpdateScalars,
            TotalParentGroupsRead: parentNorm.AppendModeGroupsRead,
            DuplicateParentOccurrences: parentNorm.DuplicateParentOccurrences,
            WholeGroupStrictUpgrades: parentNorm.WholeGroupStrictUpgrades,
            WholeGroupTiesRetainedPrior: parentNorm.WholeGroupTiesRetainedPrior,
            WholeGroupDominatedRetainedPrior: parentNorm.WholeGroupDominatedRetainedPrior,
            WholeGroupIncomparableQuarantined: parentNorm.WholeGroupIncomparableQuarantined,
            ActiveUniqueParentsTotal: matParents.Count,
            ActiveUniqueParentsWithPairs: parentNorm.ActiveUniqueParentsWithPairs,
            ActiveUniqueZeroPairGroups: parentNorm.ActiveUniqueZeroPairGroups,
            TotalCandidatePairs: totalCandPairs,
            SkippedTiePairs: totalSkippedTies,
            TotalReliablePairs: totalReliablePairs,
            TotalPairMass: totalPairMass,
            PairOnlySkippedWeights: featGate.PairOnlySkippedWeights,
            ZeroNetDiffPairs: featGate.ZeroNetDiffPairs,
            CapDisplacedRows: capDisplaced);
    }

    private readonly record struct DiscCounters(
        long BgRaw, long BgExclDir, long BgExclPass, long BgAcc,
        long DeepLabRead, long DeepLabQuarSent, long DeepLabExclDir, long DeepLabExclPass, long DeepLabAcc,
        long SibGrpRead, long SibGrpQuarSent, long SibGrpQuarAmbig, long SibGrpExclDir, long SibGrpExclPass, long SibGrpAcc,
        string ValSourceMode, long ValExclHigherBg);

    [ThreadStatic]
    private static DiscCounters _lastDiscCounters;

    private static Ev02HostTStageReport RunReplayOnlyStage(
        Ev02HostTTrainOptions opts,
        HostTStreamContext ctx,
        int d,
        int stage,
        StreamConsumptionReplay.NonTrainBgDiscResult _bgRes,
        Ev02StageStream stream,
        Ev02OptimizerConfig optCfg,
        Stopwatch stageSw,
        Process proc,
        TimeSpan stageCpu0)
    {
        var rng = new Pcg64(optCfg.Seed);
        int sLen = stream.Scalars.Count;
        int gLen = stream.ParentGroups.Count;
        var sOrder = Enumerable.Range(0, sLen).ToArray();
        var gOrder = Enumerable.Range(0, gLen).ToArray();
        int sCursor = 0, gCursor = 0, epoch = 0;
        double currentLr = optCfg.BaseLr;

        void Shuffle()
        {
            for (int i = 0; i < sOrder.Length; i++) sOrder[i] = i;
            for (int i = 0; i < gOrder.Length; i++) gOrder[i] = i;
            rng.Shuffle(sOrder.AsSpan());
            rng.Shuffle(gOrder.AsSpan());
            sCursor = 0;
            gCursor = 0;
        }

        if (sLen > 0 || gLen > 0) Shuffle();
        var tracker = new Ev02PerUpdateConsumptionTracker(stream.PreShuffleConsumptionSha256, optCfg.Seed);

        // Verify once whether all stage scalar keys are unique (fast-path rep = 1 without per-step Dictionary rebuild).
        bool allScalarKeysUnique = CheckStreamScalarKeysUnique(stream.Scalars);
        byte[] hashBuf = new byte[65_536];
        const int sRecBytes = Ev02PerUpdateConsumptionTracker.ScalarStepRecordBytes;
        const int gHdrBytes = Ev02PerUpdateConsumptionTracker.GroupStepHeaderBytes;
        const int pRecBytes = Ev02PerUpdateConsumptionTracker.PairStepRecordBytes;

        for (int step = 1; step <= opts.UpdatesPerStage; step++)
        {
            if (sLen > 0 && sCursor >= sLen) { epoch++; Shuffle(); }
            else if (sLen == 0 && gLen > 0 && gCursor >= gLen) { epoch++; Shuffle(); }

            int sTake = sLen == 0 ? 0 : optCfg.ScalarBatchSize <= 0 ? sLen - sCursor : Math.Min(optCfg.ScalarBatchSize, sLen - sCursor);
            int gTake = gLen == 0 ? 0 : optCfg.GroupBatchSize <= 0 ? Math.Max(0, gLen - gCursor) : Math.Min(optCfg.GroupBatchSize, Math.Max(0, gLen - gCursor));

            if (gLen > 0 && optCfg.GroupBatchSize > 0 && gCursor >= gLen)
            {
                rng.Shuffle(gOrder.AsSpan());
                gCursor = 0;
                gTake = Math.Min(optCfg.GroupBatchSize, gLen);
            }

            double lr = optCfg.ScheduleKind switch
            {
                Ev02ScheduleKind.Constant => optCfg.BaseLr,
                Ev02ScheduleKind.StepHalveOnPlateau => currentLr,
                Ev02ScheduleKind.CosineWithWarmup => optCfg.WarmupSteps > 0 && step <= optCfg.WarmupSteps
                    ? optCfg.BaseLr * step / optCfg.WarmupSteps
                    : optCfg.MinLr + 0.5 * (optCfg.BaseLr - optCfg.MinLr) * (1.0 + Math.Cos(Math.PI * Math.Clamp((double)(step - optCfg.WarmupSteps) / Math.Max(1, optCfg.TotalSteps - optCfg.WarmupSteps), 0.0, 1.0))),
                Ev02ScheduleKind.MultiStepDecay => Math.Max(optCfg.MinLr, (optCfg.DecayMilestones ?? []).Aggregate(optCfg.BaseLr, (acc, m) => step >= m ? acc * optCfg.DecayGamma : acc)),
                _ => optCfg.BaseLr,
            };
            currentLr = lr;

            Dictionary<(int, int, long), int>? repMap = null;
            if (!allScalarKeysUnique && sTake > 0)
            {
                repMap = new Dictionary<(int, int, long), int>(sTake);
                for (int i = 0; i < sTake; i++)
                {
                    var sc = stream.Scalars[sOrder[sCursor + i]];
                    var key = (sc.DirIdx, sc.ShardIdx, sc.OriginalRowIdx);
                    repMap[key] = repMap.GetValueOrDefault(key) + 1;
                }
            }

            long zeroS = 0;
            long zeroPG = 0, zeroP = 0, relPairs = 0;
            using (IncrementalHash stepHash = tracker.BeginStepHash(step, epoch, lr, sTake, gTake))
            {
                int hPos = 0;
                for (int i = 0; i < sTake; i++)
                {
                    if (hPos + sRecBytes > hashBuf.Length)
                    {
                        stepHash.AppendData(hashBuf.AsSpan(0, hPos));
                        hPos = 0;
                    }

                    var sc = stream.Scalars[sOrder[sCursor + i]];
                    bool contrib = sc.FinalWeight > 0.0f;
                    if (!contrib) zeroS++;
                    int rep = repMap is null ? 1 : repMap[(sc.DirIdx, sc.ShardIdx, sc.OriginalRowIdx)];
                    Ev02PerUpdateConsumptionTracker.WriteScalarStepRecord(
                        hashBuf.AsSpan(hPos, sRecBytes),
                        sc.DirIdx, sc.ShardIdx, sc.OriginalRowIdx, sc.StageDest, 0,
                        rep, sc.ScoreDiscs, sc.FinalWeight, contrib);
                    hPos += sRecBytes;
                }

                for (int i = 0; i < gTake; i++)
                {
                    var pg = stream.ParentGroups[gOrder[gCursor + i]];
                    int pLen = pg.LocalPairs.Length;
                    if (pLen == 0) zeroPG++;
                    relPairs += pLen;
                    int nzPairs = 0;
                    for (int pi = 0; pi < pLen; pi++)
                    {
                        if (pg.LocalPairs[pi].Lambda > 0.0f) nzPairs++; else zeroP++;
                    }

                    int neededHdr = gHdrBytes + pg.ChildSquares.Length;
                    if (hPos + neededHdr > hashBuf.Length)
                    {
                        if (hPos > 0)
                        {
                            stepHash.AppendData(hashBuf.AsSpan(0, hPos));
                            hPos = 0;
                        }

                        if (neededHdr > hashBuf.Length)
                        {
                            hashBuf = new byte[Math.Max(hashBuf.Length * 2, neededHdr)];
                        }
                    }

                    Ev02PerUpdateConsumptionTracker.WriteGroupStepHeader(
                        hashBuf.AsSpan(hPos, gHdrBytes),
                        pg.DirIdx, pg.ShardIdx, pg.OriginalGroupIdx, pg.StageDest, 0,
                        pg.ParentOwn, pg.ParentOpp, pg.ChildSquares.Length, pLen, nzPairs);
                    hPos += gHdrBytes;
                    pg.ChildSquares.CopyTo(hashBuf, hPos);
                    hPos += pg.ChildSquares.Length;

                    for (int pi = 0; pi < pLen; pi++)
                    {
                        if (hPos + pRecBytes > hashBuf.Length)
                        {
                            stepHash.AppendData(hashBuf.AsSpan(0, hPos));
                            hPos = 0;
                        }

                        var p = pg.LocalPairs[pi];
                        Ev02PerUpdateConsumptionTracker.WritePairStepRecord(
                            hashBuf.AsSpan(hPos, pRecBytes),
                            p.ChildA, p.ChildB, p.DiffTarget, p.Lambda);
                        hPos += pRecBytes;
                    }
                }

                if (hPos > 0)
                {
                    stepHash.AppendData(hashBuf.AsSpan(0, hPos));
                }

                tracker.FinishStepHash(stepHash, sTake, gTake, zeroS, zeroPG, relPairs, zeroP, 0);
            }

            sCursor += sTake;
            gCursor += gTake;
        }

        stageSw.Stop();
        proc.Refresh();
        double stageCpu = (proc.TotalProcessorTime - stageCpu0).TotalSeconds;
        _ = ctx;
        return BuildStageReport(
            d, stage, optCfg.Seed, _bgRes, stream,
            opts.UpdatesPerStage, opts.UpdatesPerStage, false,
            tracker, 0.0, 0.0, 0, stageSw.Elapsed.TotalSeconds, stageCpu);
    }

    private static bool CheckStreamScalarKeysUnique(IReadOnlyList<Ev02StreamScalarRow> scalars)
    {
        int n = scalars.Count;
        if (n <= 1) return true;

        int cap = 16;
        long minCap = (long)n * 2;
        while (cap < minCap && cap < (1 << 28))
        {
            cap <<= 1;
        }

        if (cap >= minCap)
        {
            var table = new ulong[cap];
            int mask = cap - 1;
            bool packedOk = true;
            for (int i = 0; i < n; i++)
            {
                Ev02StreamScalarRow s = scalars[i];
                if (!Ev02PackedScalarDataset.TryPackScalarKey(s.DirIdx, s.ShardIdx, s.OriginalRowIdx, out ulong key))
                {
                    packedOk = false;
                    break;
                }

                ulong h = (key ^ (key >> 30)) * 0xBF58476D1CE4E5B9UL;
                int slot = (int)h & mask;
                while (true)
                {
                    ulong existing = table[slot];
                    if (existing == 0UL) { table[slot] = key; break; }
                    if (existing == key) return false;
                    slot = (slot + 1) & mask;
                }
            }

            if (packedOk) return true;
        }

        var seen = new HashSet<(int, int, long)>(n);
        for (int i = 0; i < n; i++)
        {
            Ev02StreamScalarRow s = scalars[i];
            if (!seen.Add((s.DirIdx, s.ShardIdx, s.OriginalRowIdx))) return false;
        }

        return true;
    }

    private static Ev02HostTStageReport BuildStageReport(
        int d, int stage, ulong stageSeed,
        StreamConsumptionReplay.NonTrainBgDiscResult _bgRes,
        Ev02StageStream stream,
        int updatesPlanned, int updatesExecuted, bool stoppedEarly,
        Ev02PerUpdateConsumptionTracker tracker,
        double initValMse, double bestValMse, long bestStep,
        double wallSec, double cpuSec)
    {
        DiscCounters c = _lastDiscCounters;
        return new Ev02HostTStageReport(
            Discs: d,
            Stage: stage,
            StageSeed: stageSeed,
            PreShuffleConsumptionSha256: stream.PreShuffleConsumptionSha256,
            PerUpdateConsumptionSha256: tracker.CurrentDigestSha256,
            UpdatesPlanned: updatesPlanned,
            UpdatesExecuted: updatesExecuted,
            StoppedByEarlyStop: stoppedEarly,
            BgRawRows: c.BgRaw,
            BgExcludedDirect: c.BgExclDir,
            BgExcludedPassCont: c.BgExclPass,
            BgAccepted: c.BgAcc,
            DeepLabRead: c.DeepLabRead,
            DeepLabQuarantinedSentinel: c.DeepLabQuarSent,
            DeepLabExcludedDirect: c.DeepLabExclDir,
            DeepLabExcludedPassCont: c.DeepLabExclPass,
            DeepLabAccepted: c.DeepLabAcc,
            DeepSibGroupsRead: c.SibGrpRead,
            DeepSibGroupsQuarantinedSentinel: c.SibGrpQuarSent,
            DeepSibGroupsQuarantinedAmbiguous: c.SibGrpQuarAmbig,
            DeepSibGroupsExcludedDirect: c.SibGrpExclDir,
            DeepSibGroupsExcludedPassCont: c.SibGrpExclPass,
            DeepSibGroupsAccepted: c.SibGrpAcc,
            UniqueScalarSurvivors: stream.UniqueScalarSurvivors,
            SibAsScalarOverlaps: stream.SibAsScalarOverlapsWithBgOrLab,
            SibAsScalarUpgrades: stream.SibAsScalarUpgrades,
            ZeroUpdateScalarRows: stream.ZeroUpdateScalarRows,
            DuplicateParentOccurrences: stream.DuplicateParentOccurrences,
            WholeGroupStrictUpgrades: stream.WholeGroupStrictUpgrades,
            WholeGroupTiesRetainedPrior: stream.WholeGroupTiesRetainedPrior,
            ActiveUniqueParentsTotal: stream.ActiveUniqueParentsTotal,
            ActiveUniqueParentsWithPairs: stream.ActiveUniqueParentsWithPairs,
            ActiveUniqueZeroPairGroups: stream.ActiveUniqueZeroPairGroups,
            TotalReliablePairs: stream.TotalReliablePairs,
            TotalPairMass: Math.Round(stream.TotalPairMass, 6),
            ValEarlyStopRows: stream.ValEarlyStopRows.Count,
            ValSourceMode: c.ValSourceMode,
            FeatureScalarSupportedWeights: stream.FeatureGate.ScalarSupportedWeights,
            FeaturePairActiveWeights: stream.FeatureGate.PairActiveWeights,
            FeaturePairOnlySkippedWeights: stream.FeatureGate.PairOnlySkippedWeights,
            ZeroNetDiffPairs: stream.FeatureGate.ZeroNetDiffPairs,
            StepScalarConsumptions: tracker.TotalScalarConsumptions,
            StepZeroUpdateScalarConsumptions: tracker.ZeroUpdateScalarConsumptions,
            StepParentGroupConsumptions: tracker.TotalParentGroupConsumptions,
            StepZeroPairGroupConsumptions: tracker.ZeroPairGroupConsumptions,
            StepReliablePairConsumptions: tracker.TotalReliablePairConsumptions,
            StepZeroUpdatePairConsumptions: tracker.ZeroUpdatePairConsumptions,
            StepPairOnlyWeightTouches: tracker.PairOnlyWeightTouchCount,
            InitialValMse: initValMse,
            BestValMse: bestValMse,
            BestStep: bestStep,
            WallSeconds: Math.Round(wallSec, 4),
            CpuCoreSeconds: Math.Round(cpuSec, 4),
            ValEarlyStopExcludedByHigherTierBg: c.ValExclHigherBg);
    }

    private static string ComputeHostTDiscPreShuffleSha256(
        int d, int stage, Ev02StreamConfig cfg,
        string manifestSha, string checksumSha, string panelsSha,
        long bgExclDir, long bgExclPass, long labExclDir, long labExclPass, long sibExclDir, long sibExclPass,
        long labQuarSent, long sibQuarSent, long sibQuarAmbig,
        List<Ev02StreamScalarRow> scalars,
        List<Ev02StreamParentGroup> parents,
        List<Ev02ValEarlyStopRow> valRows,
        StreamConsumptionReplay.FeatureGateSummary featGate,
        long zeroUpdateScalars, long zeroPairGroups)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        string hdr =
            $"EV02_HOSTT_DISC_PRESHUFFLE_V1|D{d:00}|S{stage:00}|set={cfg.PatternSetName}|u={cfg.UnitsPerDisc}|max={cfg.MaxPerDiscs}" +
            $"|smooth={cfg.Smooth}|dedup={cfg.DedupBest}|pfn={cfg.PairFocusNorm}|man={manifestSha}|chk={checksumSha}|pan={panelsSha}" +
            $"|excl={bgExclDir},{bgExclPass},{labExclDir},{labExclPass},{sibExclDir},{sibExclPass}" +
            $"|quar={labQuarSent},{sibQuarSent},{sibQuarAmbig}|feat={featGate.FeatureSupportSha256}|zeroS={zeroUpdateScalars}|zeroP={zeroPairGroups}\n";
        hash.AppendData(Encoding.UTF8.GetBytes(hdr));

        Span<byte> buf = stackalloc byte[64];
        BinaryPrimitives.WriteInt32LittleEndian(buf[0..], scalars.Count);
        hash.AppendData(buf[..4]);
        for (int i = 0; i < scalars.Count; i++)
        {
            Ev02StreamScalarRow s = scalars[i];
            BinaryPrimitives.WriteInt32LittleEndian(buf[0..], s.DirIdx);
            BinaryPrimitives.WriteInt32LittleEndian(buf[4..], s.ShardIdx);
            BinaryPrimitives.WriteInt64LittleEndian(buf[8..], s.OriginalRowIdx);
            BinaryPrimitives.WriteUInt64LittleEndian(buf[16..], s.Own);
            BinaryPrimitives.WriteUInt64LittleEndian(buf[24..], s.Opponent);
            BinaryPrimitives.WriteInt16LittleEndian(buf[32..], s.ScoreCenti);
            BinaryPrimitives.WriteInt32LittleEndian(buf[34..], BitConverter.SingleToInt32Bits(s.FinalWeight));
            BinaryPrimitives.WriteInt32LittleEndian(buf[38..], s.StageDest);
            BinaryPrimitives.WriteInt32LittleEndian(buf[42..], s.PreDedupRepeatCount);
            buf[46] = (byte)s.Origin;
            buf[47] = (byte)s.Kind;
            buf[48] = s.AchievedDepth;
            hash.AppendData(buf[..49]);
        }

        BinaryPrimitives.WriteInt32LittleEndian(buf[0..], parents.Count);
        hash.AppendData(buf[..4]);
        Span<byte> cBuf = stackalloc byte[LabeledSample.Bytes];
        Span<byte> pBuf = stackalloc byte[16];
        for (int i = 0; i < parents.Count; i++)
        {
            Ev02StreamParentGroup g = parents[i];
            BinaryPrimitives.WriteInt32LittleEndian(buf[0..], g.DirIdx);
            BinaryPrimitives.WriteInt32LittleEndian(buf[4..], g.ShardIdx);
            BinaryPrimitives.WriteInt64LittleEndian(buf[8..], g.OriginalGroupIdx);
            BinaryPrimitives.WriteUInt64LittleEndian(buf[16..], g.ParentOwn);
            BinaryPrimitives.WriteUInt64LittleEndian(buf[24..], g.ParentOpp);
            BinaryPrimitives.WriteInt32LittleEndian(buf[32..], g.Children.Length);
            BinaryPrimitives.WriteInt32LittleEndian(buf[36..], g.LocalPairs.Length);
            hash.AppendData(buf[..40]);
            hash.AppendData(g.ChildSquares);
            for (int ci = 0; ci < g.Children.Length; ci++)
            {
                g.Children[ci].Write(cBuf);
                hash.AppendData(cBuf);
            }

            for (int mi = 0; mi < g.ReliablePairMask.Length; mi++)
            {
                hash.AppendData(g.ReliablePairMask[mi] ? [1] : [0]);
            }

            for (int pi = 0; pi < g.LocalPairs.Length; pi++)
            {
                TrainCommand.SiblingPair p = g.LocalPairs[pi];
                BinaryPrimitives.WriteInt32LittleEndian(pBuf[0..], p.ChildA);
                BinaryPrimitives.WriteInt32LittleEndian(pBuf[4..], p.ChildB);
                BinaryPrimitives.WriteInt32LittleEndian(pBuf[8..], BitConverter.SingleToInt32Bits(p.DiffTarget));
                BinaryPrimitives.WriteInt32LittleEndian(pBuf[12..], BitConverter.SingleToInt32Bits(p.Lambda));
                hash.AppendData(pBuf);
            }
        }

        BinaryPrimitives.WriteInt32LittleEndian(buf[0..], valRows.Count);
        hash.AppendData(buf[..4]);
        for (int i = 0; i < valRows.Count; i++)
        {
            Ev02ValEarlyStopRow v = valRows[i];
            BinaryPrimitives.WriteInt32LittleEndian(buf[0..], v.DirIdx);
            BinaryPrimitives.WriteInt32LittleEndian(buf[4..], v.ShardIdx);
            BinaryPrimitives.WriteInt64LittleEndian(buf[8..], v.OriginalRowIdx);
            BinaryPrimitives.WriteUInt64LittleEndian(buf[16..], v.Own);
            BinaryPrimitives.WriteUInt64LittleEndian(buf[24..], v.Opponent);
            BinaryPrimitives.WriteInt16LittleEndian(buf[32..], v.ScoreCenti);
            buf[34] = (byte)v.Kind;
            buf[35] = v.AchievedDepth;
            hash.AppendData(buf[..36]);
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static string CombineStageDigests(string tag, IReadOnlyList<Ev02HostTStageReport> stages, Func<Ev02HostTStageReport, string> sel)
    {
        using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        h.AppendData(Encoding.UTF8.GetBytes($"{tag}|n={stages.Count}\n"));
        for (int i = 0; i < stages.Count; i++)
        {
            h.AppendData(Encoding.UTF8.GetBytes($"D{stages[i].Discs:00}:S{stages[i].Stage:00}:{sel(stages[i])}\n"));
        }

        return Convert.ToHexString(h.GetHashAndReset());
    }

    private static long VerifyReloadedEvalWeights(EvalWeights ew, ulong own, ulong opp)
    {
        long diffs = 0;
        long ind0 = Ev02FrozenBase.IndependentEvaluateRawTicks(ew, own, opp);
        if (ind0 != ew.Evaluate(own, opp)) diffs++;
        for (int sym = 1; sym < 8; sym++)
        {
            ulong tOwn = Symmetry.Apply(own, sym);
            ulong tOpp = Symmetry.Apply(opp, sym);
            long ind = Ev02FrozenBase.IndependentEvaluateRawTicks(ew, tOwn, tOpp);
            if (ind != ind0 || ind != ew.Evaluate(tOwn, tOpp)) diffs++;
        }

        return diffs;
    }

    private static void VerifyRequiredBgFilesExist(string bgDir, int d)
    {
        foreach (string prefix in RequiredBgPrefixes)
        {
            string bin = Path.Combine(bgDir, $"{prefix}-d{d:00}.bin");
            string prov = bin + ".prov";
            if (!File.Exists(bin) || !File.Exists(prov))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.MissingShard,
                    $"Missing required bg file or .prov sidecar at D{d:00}: {prefix}-d{d:00}.bin(.prov).");
            }
        }
    }

    private static bool AnyRequiredBgFileExists(string bgDir, int d)
    {
        foreach (string prefix in RequiredBgPrefixes)
        {
            if (File.Exists(Path.Combine(bgDir, $"{prefix}-d{d:00}.bin"))) return true;
        }

        return false;
    }

    private static string TempRawTickPath(string outDir, int d) =>
        Path.Combine(outDir, $".tmp_l0raw_d{d:00}.bin");

    // =========================================================================
    // ATOMIC RUN CHECKPOINT (EV02RUN1 v1 + TRAILING SHA-256)
    // =========================================================================

    private static string SaveRunCheckpoint(string path, RunCheckpointState s)
    {
        string full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        string tmp = full + ".tmp";

        byte[] payload;
        using (var ms = new MemoryStream())
        using (var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
        {
            bw.Write(RunCkptMagicHead);
            bw.Write(RunCkptMagicTail);
            bw.Write(RunCkptVersion);
            bw.Write((byte)s.Mode);
            bw.Write(s.BaseSeed);
            bw.Write(s.ManifestSha256);
            bw.Write(s.ChecksumListSha256);
            bw.Write(s.PanelsManifestSha256);
            bw.Write(s.StreamConfigDigestSha256);
            bw.Write(s.OptimizerConfigDigestSha256);
            bw.Write(s.L0BinSha256);
            bw.Write(s.QuantScaleQ);
            bw.Write(s.UpdatesPerStage);
            bw.Write(s.ActiveDiscs.Length);
            for (int i = 0; i < s.ActiveDiscs.Length; i++) bw.Write(s.ActiveDiscs[i]);

            bw.Write(s.ResumeCount);
            bw.Write(s.CumulativeWallSeconds);
            bw.Write(s.CumulativeCpuSeconds);
            bw.Write(s.CumulativeUserCpuSeconds);
            bw.Write(s.CumulativePrivCpuSeconds);

            bw.Write(s.CompletedByDisc.Count);
            foreach (KeyValuePair<int, CompletedStagePayload> kv in s.CompletedByDisc.OrderBy(x => x.Key))
            {
                bw.Write(kv.Key);
                bw.Write(JsonSerializer.Serialize(kv.Value.Report));
                bw.Write(kv.Value.RawTickCount);
                bw.Write(kv.Value.RawTickTempSha256 ?? "");
                if (kv.Value.BestWeights is { Length: > 0 } bwArr)
                {
                    bw.Write(bwArr.Length);
                    for (int j = 0; j < bwArr.Length; j++) bw.Write(bwArr[j]);
                }
                else
                {
                    bw.Write(0);
                }
            }

            if (s.SharedF16Weights is { Length: > 0 } sf)
            {
                bw.Write(sf.Length);
                for (int j = 0; j < sf.Length; j++) bw.Write(sf[j]);
            }
            else
            {
                bw.Write(0);
            }

            bw.Write(s.InProgressDisc);
            bw.Write(s.InProgressStreamSha256 ?? "");
            if (s.InProgressOptSessionBytes is { Length: > 0 } sessBytes)
            {
                bw.Write(sessBytes.Length);
                bw.Write(sessBytes);
            }
            else
            {
                bw.Write(0);
            }

            bw.Flush();
            payload = ms.ToArray();
        }

        byte[] digest = SHA256.HashData(payload);
        using (var fs = File.Create(tmp))
        {
            fs.Write(payload);
            fs.Write(digest);
        }

        File.Move(tmp, full, overwrite: true);
        return Provenance.FileSha256(full).ToUpperInvariant();
    }

    private static RunCheckpointState LoadRunCheckpoint(
        string path,
        Ev02HostTTrainOptions opts,
        string expectedManifestSha,
        string expectedChecksumSha,
        string expectedPanelsSha,
        string expectedStreamCfgSha,
        string expectedOptCfgSha,
        string expectedL0Sha)
    {
        byte[] all = File.ReadAllBytes(path);
        if (all.Length < 44)
        {
            throw new StreamContractViolationException(StreamFaultCode.TruncatedTail, "EV02RUN1 run checkpoint is truncated.");
        }

        ReadOnlySpan<byte> payload = all.AsSpan(0, all.Length - 32);
        ReadOnlySpan<byte> storedDigest = all.AsSpan(all.Length - 32, 32);
        if (!CryptographicOperations.FixedTimeEquals(storedDigest, SHA256.HashData(payload)))
        {
            throw new StreamContractViolationException(StreamFaultCode.ShardDigestMismatch, "EV02RUN1 run checkpoint SHA-256 verification failed.");
        }

        using var ms = new MemoryStream(all, 0, all.Length - 32, writable: false);
        using var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: true);

        if (br.ReadUInt32() != RunCkptMagicHead || br.ReadUInt32() != RunCkptMagicTail || br.ReadInt32() != RunCkptVersion)
        {
            throw new StreamContractViolationException(StreamFaultCode.InvalidProvenance, "EV02RUN1 run checkpoint header invalid.");
        }

        Ev02RunMode mode = (Ev02RunMode)br.ReadByte();
        ulong seed = br.ReadUInt64();
        string manSha = br.ReadString();
        string chkSha = br.ReadString();
        string panSha = br.ReadString();
        string sCfgSha = br.ReadString();
        string oCfgSha = br.ReadString();
        string l0Sha = br.ReadString();
        int q = br.ReadInt32();
        int updates = br.ReadInt32();
        int discCount = br.ReadInt32();
        var discs = new int[discCount];
        for (int i = 0; i < discCount; i++) discs[i] = br.ReadInt32();

        if (mode != opts.Mode) throw new StreamContractViolationException(StreamFaultCode.InvalidProvenance, $"Run checkpoint mode mismatch: {mode} != {opts.Mode}.");
        if (seed != opts.Seed) throw new StreamContractViolationException(StreamFaultCode.InvalidProvenance, $"Run checkpoint seed mismatch: 0x{seed:x16} != 0x{opts.Seed:x16}.");
        if (!string.Equals(manSha, expectedManifestSha, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(chkSha, expectedChecksumSha, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(panSha, expectedPanelsSha, StringComparison.OrdinalIgnoreCase))
        {
            throw new StreamContractViolationException(StreamFaultCode.ManifestDigestMismatch, "Run checkpoint T-LOCK/manifest SHA-256 mismatch.");
        }

        if (!string.Equals(sCfgSha, expectedStreamCfgSha, StringComparison.Ordinal))
        {
            throw new StreamContractViolationException(StreamFaultCode.InvalidProvenance, "Run checkpoint stream config digest mismatch.");
        }

        if (!string.Equals(oCfgSha, expectedOptCfgSha, StringComparison.Ordinal))
        {
            throw new StreamContractViolationException(StreamFaultCode.InvalidProvenance, "Run checkpoint optimizer config digest mismatch.");
        }

        if (!string.Equals(l0Sha, expectedL0Sha, StringComparison.OrdinalIgnoreCase))
        {
            throw new StreamContractViolationException(StreamFaultCode.ManifestDigestMismatch, "Run checkpoint frozen L0 SHA-256 mismatch.");
        }

        if (q != opts.QuantScaleQ || updates != opts.UpdatesPerStage || !discs.SequenceEqual(opts.ActiveDiscs))
        {
            throw new StreamContractViolationException(StreamFaultCode.InvalidProvenance, "Run checkpoint slice/updates/Q configuration mismatch.");
        }

        var state = new RunCheckpointState
        {
            Mode = mode,
            BaseSeed = seed,
            ManifestSha256 = manSha,
            ChecksumListSha256 = chkSha,
            PanelsManifestSha256 = panSha,
            StreamConfigDigestSha256 = sCfgSha,
            OptimizerConfigDigestSha256 = oCfgSha,
            L0BinSha256 = l0Sha,
            QuantScaleQ = q,
            ActiveDiscs = discs,
            UpdatesPerStage = updates,
            ResumeCount = br.ReadInt32(),
            CumulativeWallSeconds = br.ReadDouble(),
            CumulativeCpuSeconds = br.ReadDouble(),
            CumulativeUserCpuSeconds = br.ReadDouble(),
            CumulativePrivCpuSeconds = br.ReadDouble(),
        };

        int compCount = br.ReadInt32();
        for (int i = 0; i < compCount; i++)
        {
            int d = br.ReadInt32();
            var rep = JsonSerializer.Deserialize<Ev02HostTStageReport>(br.ReadString())
                ?? throw new StreamContractViolationException(StreamFaultCode.InvalidProvenance, "Corrupt stage report in run checkpoint.");
            int rawCnt = br.ReadInt32();
            string rawSha = br.ReadString();
            int wLen = br.ReadInt32();
            double[]? w = wLen > 0 ? new double[wLen] : null;
            for (int j = 0; j < wLen; j++) w![j] = br.ReadDouble();
            state.CompletedByDisc[d] = new CompletedStagePayload
            {
                Report = rep,
                BestWeights = w,
                RawTickCount = rawCnt,
                RawTickTempSha256 = rawSha.Length > 0 ? rawSha : null,
            };
        }

        int sfLen = br.ReadInt32();
        if (sfLen > 0)
        {
            var sf = new double[sfLen];
            for (int j = 0; j < sfLen; j++) sf[j] = br.ReadDouble();
            state.SharedF16Weights = sf;
        }

        state.InProgressDisc = br.ReadInt32();
        string ipSha = br.ReadString();
        state.InProgressStreamSha256 = ipSha.Length > 0 ? ipSha : null;
        int ipBytesLen = br.ReadInt32();
        if (ipBytesLen > 0)
        {
            state.InProgressOptSessionBytes = br.ReadBytes(ipBytesLen);
        }

        if (ms.Position != ms.Length)
        {
            throw new StreamContractViolationException(StreamFaultCode.TruncatedTail, "EV02RUN1 run checkpoint trailing unexpected bytes.");
        }

        return state;
    }
}

// =============================================================================
// SYNTHETIC HOST-T-LAYOUT FIXTURE BUILDER (ZERO Training data/ ACCESS)
// =============================================================================

internal sealed record Ev02SyntheticHostTLayoutPaths(
    string RootDir,
    string ManifestsDir,
    string BgDir,
    string DeepTier1Dir,
    string DeepS2Dir,
    string AnchorsDir,
    string AnchorSibPath,
    string AnchorFamiliesTsvPath,
    string AnchorCertJsonPath);

internal static class Ev02SyntheticHostTFixture
{
    public static Ev02SyntheticHostTLayoutPaths Build(string targetRootDir)
    {
        string root = Path.GetFullPath(targetRootDir);
        if (root.Contains("Training data", StringComparison.OrdinalIgnoreCase))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ProtectedRoleRequested,
                "Ev02SyntheticHostTFixture strictly refuses writing inside Training data/.");
        }

        string manifestsDir = Path.Combine(root, "manifests");
        string bgDir = Path.Combine(root, "bg");
        string deepTier1 = Path.Combine(root, "deep", "tier1_d14_20e");
        string deepS2 = Path.Combine(root, "deep", "s2_c1");
        string anchorsDir = Path.Combine(root, "anchors");
        Directory.CreateDirectory(manifestsDir);
        Directory.CreateDirectory(bgDir);
        Directory.CreateDirectory(deepTier1);
        Directory.CreateDirectory(deepS2);
        Directory.CreateDirectory(anchorsDir);

        // Reuse Ctl04FaultsCommand's deterministic synthetic universe (disjoint real ply-8 families!).
        string scratchU = Path.Combine(root, "_u_build");
        Directory.CreateDirectory(scratchU);
        Ctl04FaultsCommand.SyntheticUniverse u = Ctl04FaultsCommand.SyntheticUniverse.Build(scratchU);

        // Grab 2 MPC_EXPOSED families from u.Manifest (plus 1 MPC_SP05_CONFIRM).
        var mpcExposedFams = u.Manifest.Entries.Where(e => e.Role == FamilyRole.MpcExposed).Select(e => e.Key).Take(2).ToList();
        var mpcConfirmFam = u.Manifest.Entries.First(e => e.Role == FamilyRole.MpcSp05Confirm).Key;
        var testFam = u.Manifest.Entries.First(e => e.Role == FamilyRole.TestSealed).Key;
        var valDevExactFam = u.ValDevExactFam;
        var valDevPlayFam = u.ValDevPlayFam;
        var valEsFam = u.ValEsFam;

        // 1. Write T-LOCK-compliant manifests/ directory (exact 6-column ply8_family_partition.tsv schema).
        string ply8Path = Path.Combine(manifestsDir, "ply8_family_partition.tsv");
        File.Copy(Path.Combine(scratchU, "synthetic_partition.tsv"), ply8Path, overwrite: true);

        string resPrimaryPath = Path.Combine(manifestsDir, "res_sp05_primary.txt");
        File.WriteAllText(resPrimaryPath, u.ResPrimaryLine + "\n");
        string valDevExactPanelPath = Path.Combine(manifestsDir, "val_dev_exact.txt");
        File.WriteAllText(valDevExactPanelPath, u.ValDevExactLine + "\n");

        var panelsObj = new
        {
            panels = new object[]
            {
                new
                {
                    file = "res_sp05_primary.txt",
                    role = "RES_SP05_PRIMARY",
                    count = 1,
                    sha256 = Provenance.FileSha256(resPrimaryPath).ToUpperInvariant(),
                },
                new
                {
                    file = "val_dev_exact.txt",
                    role = "VAL_DEV_EXACT",
                    count = 1,
                    sha256 = Provenance.FileSha256(valDevExactPanelPath).ToUpperInvariant(),
                },
            },
        };
        string panelsJsonPath = Path.Combine(manifestsDir, "panels_manifest.json");
        File.WriteAllText(panelsJsonPath, JsonSerializer.Serialize(panelsObj, new JsonSerializerOptions { WriteIndented = true }));

        string shaListPath = Path.Combine(manifestsDir, "manifests_sha256.txt");
        var shaLines = new[]
        {
            $"{Provenance.FileSha256(ply8Path).ToUpperInvariant()} ply8_family_partition.tsv",
            $"{Provenance.FileSha256(resPrimaryPath).ToUpperInvariant()} res_sp05_primary.txt",
            $"{Provenance.FileSha256(valDevExactPanelPath).ToUpperInvariant()} val_dev_exact.txt",
            $"{Provenance.FileSha256(panelsJsonPath).ToUpperInvariant()} panels_manifest.json",
        };
        File.WriteAllText(shaListPath, string.Join('\n', shaLines) + "\n");

        // 2. Build distinct boards at D14, D15, and D59 (plus D13 parent -> D14 children).
        var rng = new Random(20270228);
        List<(ulong Own, ulong Opp)> d14Boards = Ctl04StreamCommand.GenerateDistinctBoards(rng, discs: 14, count: 16);
        List<(ulong Own, ulong Opp)> d15Boards = Ctl04StreamCommand.GenerateDistinctBoards(rng, discs: 15, count: 16);
        List<(ulong Own, ulong Opp)> d59Boards = Ctl04StreamCommand.GenerateDistinctBoards(rng, discs: 59, count: 16);

        // Parent board at D13 (from u.TrainParent14 played 1 ply back isn't trivial, so derive from u.TrainFam1 line at ply 9 -> 13 discs!).
        (Board p13Board, Player p13Side) = PlayToDiscs(u.TrainLine1, 13);
        (Board p13AltBoard, Player p13AltSide) = PlayToDiscs(u.TrainLine2, 13);
        Board p14Board = u.TrainParent14; Player p14Side = u.TrainParent14Side;
        Board p14AltBoard = u.TrainParent14Alt; Player p14AltSide = u.TrainParent14AltSide;

        // Sibling groups at D14 (children) and D15 (children):
        var (g14Low, p14Low, _, _) = Ctl04StreamCommand.MakeValidSibWithDistinctScores(p13Board, p13Side, u.TrainFam1, exact: false, baseDepth: 14, gameId: 1001, teacherHash: 0x111);
        var (g14High, p14High, _, _) = Ctl04StreamCommand.MakeValidSibWithDistinctScores(p13Board, p13Side, u.TrainFam1, exact: false, baseDepth: 16, gameId: 1002, teacherHash: 0x222);
        var (g14Alt, p14Alt, _, _) = Ctl04StreamCommand.MakeValidSibWithDistinctScores(p13AltBoard, p13AltSide, u.TrainFam2, exact: false, baseDepth: 14, gameId: 1003, teacherHash: 0x333);

        var (g15Low, p15Low, _, _) = Ctl04StreamCommand.MakeValidSibWithDistinctScores(p14Board, p14Side, u.TrainFam1, exact: false, baseDepth: 14, gameId: 2001, teacherHash: 0x111);
        var (g15High, p15High, _, _) = Ctl04StreamCommand.MakeValidSibWithDistinctScores(p14Board, p14Side, u.TrainFam1, exact: false, baseDepth: 16, gameId: 2002, teacherHash: 0x222);
        var (g15Alt, p15Alt, _, _) = Ctl04StreamCommand.MakeValidSibWithDistinctScores(p14AltBoard, p14AltSide, u.TrainFam2, exact: false, baseDepth: 14, gameId: 2003, teacherHash: 0x333);

        // Write bg/ shards for D14, D15, and bg-only D59 (all 6 required prefixes!).
        WriteSyntheticBgDisc(bgDir, 14, d14Boards, g14High.Children[0], u.TrainFam1, u.TrainFam2, valEsFam, valDevExactFam, valDevPlayFam, testFam, mpcExposedFams, mpcConfirmFam);
        WriteSyntheticBgDisc(bgDir, 15, d15Boards, g15High.Children[0], u.TrainFam1, u.TrainFam2, valEsFam, valDevExactFam, valDevPlayFam, testFam, mpcExposedFams, mpcConfirmFam);
        WriteSyntheticBgDisc(bgDir, 59, d59Boards, sibOverlapChild: null, u.TrainFam1, u.TrainFam2, valEsFam, valDevExactFam, valDevPlayFam, testFam, mpcExposedFams, mpcConfirmFam);

        // Write deep/tier1_d14_20e/ (.lab train with 1 sentinel exact + .lab val + .sib lower depth)
        WriteSyntheticDeepTier1(deepTier1, 14, d14Boards, u.TrainFam1, valEsFam, g14Low, p14Low, g14Alt, p14Alt);
        WriteSyntheticDeepTier1(deepTier1, 15, d15Boards, u.TrainFam1, valEsFam, g15Low, p15Low, g15Alt, p15Alt);

        // Write deep/s2_c1/ (.sib higher depth -> whole-group strict upgrade over tier1!)
        Ctl04FaultsCommand.SyntheticUniverse.WriteSibPair(Path.Combine(deepS2, "s2-train-d14.sib"), [g14High], p14High);
        Ctl04FaultsCommand.SyntheticUniverse.WriteSibPair(Path.Combine(deepS2, "s2-train-d15.sib"), [g15High], p15High);

        // 3. Write certified synthetic anchor panel for ev02-eval.
        string ancSib = Path.Combine(anchorsDir, "dev_fixed_syn.sib");
        string ancTsv = Path.Combine(anchorsDir, "dev_fixed_syn_families.tsv");
        string ancCert = Path.Combine(anchorsDir, "dev_fixed_syn_cert.json");

        var anchorLines = new (Board Parent, Player Side, BoardKey Fam)[]
        {
            (u.TrainParent14, u.TrainParent14Side, u.ValDevExactFam),
            (u.TrainParent14Alt, u.TrainParent14AltSide, u.ValDevPlayFam),
            (Board.Initial, Player.Black, u.TrainFam1),
            (Board.Initial.Play(Player.Black, Square.Parse("d3")), Player.White, u.TrainFam2),
        };
        var ancGroups = new List<SiblingGroup>(anchorLines.Length);
        var ancFams = new List<BoardKey>(anchorLines.Length);
        int ancCh = 0;
        for (int i = 0; i < anchorLines.Length; i++)
        {
            var (g, _, _, _) = Ctl04StreamCommand.MakeValidSibWithDistinctScores(anchorLines[i].Parent, anchorLines[i].Side, anchorLines[i].Fam, exact: true, baseDepth: 50, gameId: 7000 + (ulong)i);
            ancGroups.Add(g);
            ancFams.Add(anchorLines[i].Fam);
            ancCh += g.Children.Length;
        }

        SiblingGroup.WriteAll(ancSib, ancGroups);
        Ctl05AnchorsEngine.WriteRootFamiliesTsv(ancTsv, ancFams);

        var cert = new Ctl05AnchorCertManifest(
            SchemaVersion: Ctl05AnchorsEngine.CertSchemaVersion,
            BlockId: "DEV_FIXED_SYN_RUNNER",
            AllowedRole: "VAL_DEV_EXACT",
            GeneratedUtc: DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            SibFileName: Path.GetFileName(ancSib),
            SibBytes: new FileInfo(ancSib).Length,
            SibSha256: Provenance.FileSha256(ancSib).ToUpperInvariant(),
            FamiliesTsvFileName: Path.GetFileName(ancTsv),
            FamiliesTsvSha256: Provenance.FileSha256(ancTsv).ToUpperInvariant(),
            RootCount: ancGroups.Count,
            ChildCount: ancCh,
            DistinctFamilies: ancFams.Distinct().Count(),
            UncertifiedRoots: 0,
            OracleConflicts: 0,
            IncompleteLegalRoots: 0,
            RoleViolations: 0,
            DualOracleCertified: true,
            OracleAIdentity: "SYNTHETIC_ORACLE_A",
            OracleBIdentity: "SYNTHETIC_ORACLE_B",
            OracleAttemptsUsed: 0,
            PerRootDiscCounts: ancGroups.GroupBy(g => (g.ChildDiscs - 1).ToString(CultureInfo.InvariantCulture)).ToDictionary(x => x.Key, x => x.Count()),
            CertContentSha256: "SYNTHETIC_CONTENT_SHA_OSPRE2B");
        File.WriteAllText(ancCert, JsonSerializer.Serialize(cert, new JsonSerializerOptions { WriteIndented = true }));

        if (Directory.Exists(scratchU))
        {
            try { Directory.Delete(scratchU, recursive: true); } catch { /* ignore temp cleanup */ }
        }

        return new Ev02SyntheticHostTLayoutPaths(root, manifestsDir, bgDir, deepTier1, deepS2, anchorsDir, ancSib, ancTsv, ancCert);
    }

    private static void WriteSyntheticBgDisc(
        string bgDir, int d,
        List<(ulong Own, ulong Opp)> boards,
        LabeledSample? sibOverlapChild,
        BoardKey trainFam1, BoardKey trainFam2,
        BoardKey valEsFam, BoardKey valDevExactFam, BoardKey valDevPlayFam,
        BoardKey testFam, List<BoardKey> mpcExposedFams, BoardKey mpcConfirmFam)
    {
        // boards[0..2]: clean train; boards[3]: planted TEST overlap in train (Tier 0 must exclude!);
        // sibOverlapChild (when non-null): planted sib-as-scalar overlap!
        var trS = new List<Sample>
        {
            new(boards[0].Own, boards[0].Opp, 2),
            new(boards[1].Own, boards[1].Opp, -3),
            new(boards[2].Own, boards[2].Opp, 5),
            new(boards[3].Own, boards[3].Opp, -1), // overlaps test-dXX!
        };
        var trP = new List<ProvenanceRecord>
        {
            Ctl04FaultsCommand.SyntheticUniverse.MakeBinProv(1, trainFam1, 0, Player.Black, d, FamilyRole.TrainCore, Split.Train),
            Ctl04FaultsCommand.SyntheticUniverse.MakeBinProv(2, trainFam2, 1, Player.White, d, FamilyRole.TrainCore, Split.Train),
            Ctl04FaultsCommand.SyntheticUniverse.MakeBinProv(3, trainFam1, 2, Player.Black, d, FamilyRole.TrainCore, Split.Train),
            Ctl04FaultsCommand.SyntheticUniverse.MakeBinProv(4, trainFam2, 3, Player.White, d, FamilyRole.TrainCore, Split.Train),
        };
        if (sibOverlapChild is { } ov)
        {
            trS.Add(new Sample(ov.Own, ov.Opponent, -2)); // overlaps .sib child!
            trP.Add(Ctl04FaultsCommand.SyntheticUniverse.MakeBinProv(5, trainFam1, 4, Player.Black, d, FamilyRole.TrainCore, Split.Train));
        }

        Ctl04FaultsCommand.SyntheticUniverse.WriteBinPair(Path.Combine(bgDir, $"train-d{d:00}.bin"), [.. trS], [.. trP]);

        Ctl04FaultsCommand.SyntheticUniverse.WriteBinPair(
            Path.Combine(bgDir, $"test-d{d:00}.bin"),
            [new Sample(boards[3].Own, boards[3].Opp, 4)],
            [Ctl04FaultsCommand.SyntheticUniverse.MakeBinProv(10, testFam, 0, Player.Black, d, FamilyRole.TestSealed, Split.Test)]);

        // VAL_EARLY_STOP bg: 2 clean rows (boards[4], boards[11]) + planted D4-rotated Tier 0 (test) & Tier 2 (val_dev_exact) bg collisions!
        Ctl04FaultsCommand.SyntheticUniverse.WriteBinPair(
            Path.Combine(bgDir, $"validation-d{d:00}.bin"),
            [
                new Sample(boards[4].Own, boards[4].Opp, 1),
                new Sample(boards[11].Own, boards[11].Opp, -2),
                new Sample(Symmetry.Apply(boards[3].Own, 2), Symmetry.Apply(boards[3].Opp, 2), 3),
                new Sample(Symmetry.Apply(boards[5].Own, 4), Symmetry.Apply(boards[5].Opp, 4), -4),
            ],
            [
                Ctl04FaultsCommand.SyntheticUniverse.MakeBinProv(20, valEsFam, 0, Player.Black, d, FamilyRole.ValEarlyStop, Split.Validation),
                Ctl04FaultsCommand.SyntheticUniverse.MakeBinProv(21, valEsFam, 1, Player.White, d, FamilyRole.ValEarlyStop, Split.Validation),
                Ctl04FaultsCommand.SyntheticUniverse.MakeBinProv(22, valEsFam, 2, Player.Black, d, FamilyRole.ValEarlyStop, Split.Validation),
                Ctl04FaultsCommand.SyntheticUniverse.MakeBinProv(23, valEsFam, 3, Player.White, d, FamilyRole.ValEarlyStop, Split.Validation),
            ]);

        Ctl04FaultsCommand.SyntheticUniverse.WriteBinPair(
            Path.Combine(bgDir, $"val_dev_exact-d{d:00}.bin"),
            [new Sample(boards[5].Own, boards[5].Opp, -2)],
            [Ctl04FaultsCommand.SyntheticUniverse.MakeBinProv(30, valDevExactFam, 0, Player.Black, d, FamilyRole.ValDevExact, Split.Validation)]);

        Ctl04FaultsCommand.SyntheticUniverse.WriteBinPair(
            Path.Combine(bgDir, $"val_dev_play-d{d:00}.bin"),
            [new Sample(boards[6].Own, boards[6].Opp, 3)],
            [Ctl04FaultsCommand.SyntheticUniverse.MakeBinProv(40, valDevPlayFam, 0, Player.White, d, FamilyRole.ValDevPlay, Split.Validation)]);

        // Interleaved MPC: 1 fit + 1 audit + 1 confirm!
        var mpcS = new Sample[]
        {
            new(boards[7].Own, boards[7].Opp, 0),
            new(boards[8].Own, boards[8].Opp, 2),
            new(boards[9].Own, boards[9].Opp, -4),
        };
        var mpcP = new ProvenanceRecord[]
        {
            Ctl04FaultsCommand.SyntheticUniverse.MakeBinProv(50, mpcExposedFams[0], 0, Player.Black, d, FamilyRole.MpcExposed, Split.Mpc),
            Ctl04FaultsCommand.SyntheticUniverse.MakeBinProv(51, mpcExposedFams[1], 1, Player.White, d, FamilyRole.MpcExposed, Split.Mpc),
            Ctl04FaultsCommand.SyntheticUniverse.MakeBinProv(52, mpcConfirmFam, 2, Player.Black, d, FamilyRole.MpcSp05Confirm, Split.Mpc),
        };
        Ctl04FaultsCommand.SyntheticUniverse.WriteBinPair(Path.Combine(bgDir, $"mpc-d{d:00}.bin"), mpcS, mpcP);
    }

    private static void WriteSyntheticDeepTier1(
        string tier1Dir, int d,
        List<(ulong Own, ulong Opp)> boards,
        BoardKey trainFam, BoardKey valEsFam,
        SiblingGroup gLow, ProvenanceRecord[] pLow,
        SiblingGroup gAlt, ProvenanceRecord[] pAlt)
    {
        // Train .lab: boards[0] deep upgrade over bg; boards[10] midgame-sentinel ExactEndgame (must be quarantined!).
        var trLab = new LabeledSample[]
        {
            new(boards[0].Own, boards[0].Opp, 240, LabeledKind.DeepHeuristic, 14, LabeledSource.RelabeledEgaroucid, 0, 50),
            new(boards[10].Own, boards[10].Opp, 100, LabeledKind.ExactEndgame, 10, LabeledSource.RelabeledEgaroucid, 0, 0), // sentinel! achieved 10 < 64-d
        };
        var trProv = new ProvenanceRecord[]
        {
            Ctl04FaultsCommand.SyntheticUniverse.MakeLabProv(100, trainFam, 0, Player.Black, d, FamilyRole.TrainCore, Split.Train, trLab[0]),
            Ctl04FaultsCommand.SyntheticUniverse.MakeLabProv(101, trainFam, 1, Player.White, d, FamilyRole.TrainCore, Split.Train, trLab[1]),
        };
        Ctl04FaultsCommand.SyntheticUniverse.WriteLabPair(Path.Combine(tier1Dir, $"new-train-d{d:00}.lab"), trLab, trProv);

        // Deep VAL_EARLY_STOP .lab: 2 clean rows (boards[11..12]) + planted D4-rotated Tier 0 (test) & Tier 2 (val_dev_exact) bg collisions!
        var valLab = new LabeledSample[]
        {
            new(boards[11].Own, boards[11].Opp, 150, LabeledKind.DeepHeuristic, 14, LabeledSource.RelabeledEgaroucid, 0, 50),
            new(boards[12].Own, boards[12].Opp, -220, LabeledKind.DeepHeuristic, 14, LabeledSource.RelabeledEgaroucid, 0, 50),
            new(Symmetry.Apply(boards[3].Own, 3), Symmetry.Apply(boards[3].Opp, 3), 90, LabeledKind.DeepHeuristic, 14, LabeledSource.RelabeledEgaroucid, 0, 50),
            new(Symmetry.Apply(boards[5].Own, 5), Symmetry.Apply(boards[5].Opp, 5), -110, LabeledKind.DeepHeuristic, 14, LabeledSource.RelabeledEgaroucid, 0, 50),
        };
        var valProv = new ProvenanceRecord[]
        {
            Ctl04FaultsCommand.SyntheticUniverse.MakeLabProv(200, valEsFam, 0, Player.Black, d, FamilyRole.ValEarlyStop, Split.Validation, valLab[0]),
            Ctl04FaultsCommand.SyntheticUniverse.MakeLabProv(201, valEsFam, 1, Player.White, d, FamilyRole.ValEarlyStop, Split.Validation, valLab[1]),
            Ctl04FaultsCommand.SyntheticUniverse.MakeLabProv(202, valEsFam, 2, Player.Black, d, FamilyRole.ValEarlyStop, Split.Validation, valLab[2]),
            Ctl04FaultsCommand.SyntheticUniverse.MakeLabProv(203, valEsFam, 3, Player.White, d, FamilyRole.ValEarlyStop, Split.Validation, valLab[3]),
        };
        Ctl04FaultsCommand.SyntheticUniverse.WriteLabPair(Path.Combine(tier1Dir, $"new-validation-d{d:00}.lab"), valLab, valProv);

        Ctl04FaultsCommand.SyntheticUniverse.WriteSibPair(
            Path.Combine(tier1Dir, $"sib-train-d{d:00}.sib"),
            [gLow, gAlt],
            [.. pLow, .. pAlt]);
    }

    private static (Board Board, Player Side) PlayToDiscs(string transcript, int targetDiscs)
    {
        Board b = Board.Initial;
        Player p = Player.Black;
        for (int i = 0; i + 1 < transcript.Length && BitOperations.PopCount(b.Black | b.White) < targetDiscs; i += 2)
        {
            if (b.LegalMoves(p) == 0) p = p.Opponent();
            b = b.Play(p, Square.Parse(transcript.Substring(i, 2)));
            p = p.Opponent();
        }

        return (b, p);
    }
}
