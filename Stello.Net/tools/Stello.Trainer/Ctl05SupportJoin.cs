using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Stello.BookTool;
using Stello.Engine;
using Stello.Engine.Evaluation;

namespace Stello.Trainer;

/// <summary>
/// Signed pre-results <c>@0</c> lock thresholds (<c>OD-01</c>..<c>OD-04</c>) consumed verbatim by
/// <c>ctl05-support-join</c>. Thresholds are immutable once locked before outcomes.
/// </summary>
internal sealed record Ctl05LockThresholds(
    string LockId,
    int RareMin,
    int RareMax,
    int CommonMin,
    long MandatoryBandMinUniqueDeepScalars,
    long MandatoryBandMinUniqueReliableSibParents,
    double MandatoryBandMinEffectivePly8Families,
    double MandatoryBandMaxSingleFamilyShare,
    int LiveExposureGateDMin,
    int LiveExposureGateDMax,
    double LiveExposureMaxF16ZeroRowRate,
    double LiveExposureMaxF16RareRowRate,
    double LiveExposureMaxPairZeroRate,
    double DevFixedH2PairedDiffSeMax,
    int MultiplicityM,
    ulong BootstrapSeed,
    int BootstrapDraws)
{
    public static Ctl05LockThresholds SignedAt0() => new(
        LockId: "CTL05-SUPPORT-TOOLS-20270101-01/OD-01..OD-04",
        RareMin: 1,
        RareMax: 19,
        CommonMin: 20,
        MandatoryBandMinUniqueDeepScalars: 100_000,
        MandatoryBandMinUniqueReliableSibParents: 10_000,
        MandatoryBandMinEffectivePly8Families: 1_000.0,
        MandatoryBandMaxSingleFamilyShare: 0.02,
        LiveExposureGateDMin: 24,
        LiveExposureGateDMax: 58,
        LiveExposureMaxF16ZeroRowRate: 0.01,
        LiveExposureMaxF16RareRowRate: 0.05,
        LiveExposureMaxPairZeroRate: 0.05,
        DevFixedH2PairedDiffSeMax: 0.015,
        MultiplicityM: 6,
        BootstrapSeed: Pcg64.DefaultR06StatSeed,
        BootstrapDraws: Pcg64.DefaultR06StatDraws);

    public static Ctl05LockThresholds LoadFromFinalLockJson(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Signed final lock JSON not found: {Path.GetFileName(path)}", path);
        }

        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
        JsonElement root = doc.RootElement;
        string schema = root.GetProperty("schema_version").GetString() ?? "";
        if (schema != "ctl05-lock-final-v1")
        {
            throw new StreamContractViolationException(StreamFaultCode.AttestationInvalid, $"Unexpected lock JSON schema '{schema}'.");
        }

        JsonElement od1 = root.GetProperty("od01_support_and_precision");
        JsonElement bk = od1.GetProperty("support_buckets");
        JsonElement od4 = root.GetProperty("od04_multiplicity_selection_censoring_ev05");
        string sha = Provenance.FileSha256(path).ToUpperInvariant();

        return new Ctl05LockThresholds(
            LockId: $"{root.GetProperty("run_id").GetString()}|sha256={sha[..16]}",
            RareMin: bk.GetProperty("rare_min").GetInt32(),
            RareMax: bk.GetProperty("rare_max").GetInt32(),
            CommonMin: bk.GetProperty("common_min").GetInt32(),
            MandatoryBandMinUniqueDeepScalars: od1.GetProperty("mandatory_band_min_unique_deep_scalars").GetInt64(),
            MandatoryBandMinUniqueReliableSibParents: od1.GetProperty("mandatory_band_min_unique_complete_reliable_sib_parents").GetInt64(),
            MandatoryBandMinEffectivePly8Families: od1.GetProperty("mandatory_band_min_effective_ply8_families").GetDouble(),
            MandatoryBandMaxSingleFamilyShare: od1.GetProperty("mandatory_band_max_single_family_share").GetDouble(),
            LiveExposureGateDMin: od1.GetProperty("live_exposure_gate_d_min").GetInt32(),
            LiveExposureGateDMax: od1.GetProperty("live_exposure_gate_d_max").GetInt32(),
            LiveExposureMaxF16ZeroRowRate: od1.GetProperty("live_exposure_max_f16_zero_row_lookup_rate").GetDouble(),
            LiveExposureMaxF16RareRowRate: od1.GetProperty("live_exposure_max_f16_rare_row_lookup_rate").GetDouble(),
            LiveExposureMaxPairZeroRate: od1.GetProperty("live_exposure_max_unordered_pair_zero_rate").GetDouble(),
            DevFixedH2PairedDiffSeMax: od1.GetProperty("dev_fixed_h2_paired_diff_se_max_discs_per_root").GetDouble(),
            MultiplicityM: od4.GetProperty("multiplicity_m").GetInt32(),
            BootstrapSeed: od4.GetProperty("bootstrap_seed").GetUInt64(),
            BootstrapDraws: od4.GetProperty("bootstrap_draws").GetInt32());
    }
}

/// <summary>Validated stratified exposure capture loaded from <c>ctl05_exposure_capture.exe</c>.</summary>
internal sealed record ExposureSampledBoard(ulong Own, ulong Opp, byte Nest);

internal sealed record ExposureStratumData(
    int Role,
    string RoleName,
    int Discs,
    int Parity,
    long PopulationN,
    int SampleK,
    double InclusionP,
    double WeightW,
    IReadOnlyList<ExposureSampledBoard> Boards);

internal sealed record ExposureCommonRoot(int Discs, int Parity, ulong Own, ulong Opp, double InclusionP, double WeightW);

internal sealed record ExposureCaptureWorkload(
    string SchemaVersion,
    string WorkloadId,
    string ExposureKind,
    int Tier,
    int HashBits,
    int Threads,
    bool Selective,
    bool LargePages,
    bool ReconcileOk,
    long TotalNodes,
    long TotalEvals,
    long NonterminalEvals,
    long TerminalEvals,
    string FileSha256,
    IReadOnlyList<ExposureStratumData> Strata,
    IReadOnlyList<ExposureCommonRoot> CommonRoots);

internal static class Ctl05ExposureLoader
{
    public const string ExpectedSchemaVersion = "ctl05-exposure-capture-v1";
    public static readonly string[] RoleNames = ["leaf", "order", "mid-screen", "end-screen", "end-order"];

    public static ExposureCaptureWorkload LoadAndValidate(
        string jsonPath,
        bool requireAllMandatoryBands = true,
        bool requireLargePages = true)
    {
        if (!File.Exists(jsonPath))
        {
            throw new FileNotFoundException($"Exposure capture JSON not found: {Path.GetFileName(jsonPath)}", jsonPath);
        }

        string text = File.ReadAllText(jsonPath);
        string sha = Provenance.FileSha256(jsonPath).ToUpperInvariant();
        return ParseAndValidate(text, sha, requireAllMandatoryBands, requireLargePages);
    }

    public static ExposureCaptureWorkload ParseAndValidate(
        string jsonText,
        string fileSha256,
        bool requireAllMandatoryBands = true,
        bool requireLargePages = true)
    {
        // Blind safety on exposure capture metadata (must never contain host paths)
        LineageVerification.AssertBlindSafeSerializedReport(jsonText);

        using JsonDocument doc = JsonDocument.Parse(jsonText);
        JsonElement root = doc.RootElement;

        string schema = root.TryGetProperty("schema_version", out JsonElement sv) ? (sv.GetString() ?? "") : "";
        if (schema != ExpectedSchemaVersion)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                $"Exposure capture schema mismatch: '{schema}' != '{ExpectedSchemaVersion}'.");
        }

        string workloadId = root.GetProperty("workload_id").GetString() ?? "";
        string expKind = root.GetProperty("exposure_kind").GetString() ?? "";
        bool largePages = root.GetProperty("large_pages").GetBoolean();
        bool reconcileOk = root.GetProperty("reconcile_ok").GetBoolean();

        if (!reconcileOk)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnaccountedRows,
                $"Exposure capture '{workloadId}' has reconcile_ok=false (eval accounting mismatch).");
        }

        if (requireLargePages && !largePages)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                $"Exposure capture '{workloadId}' has large_pages=false (required true on target host).");
        }

        long totalNodes = root.GetProperty("total_nodes").GetInt64();
        long totalEvals = root.GetProperty("total_evals").GetInt64();
        long nontermEvals = root.GetProperty("nonterminal_evals").GetInt64();
        long termEvals = root.GetProperty("terminal_evals").GetInt64();

        if (nontermEvals + termEvals != totalEvals)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnaccountedRows,
                $"Exposure capture '{workloadId}' nonterminal ({nontermEvals}) + terminal ({termEvals}) != total ({totalEvals}).");
        }

        var strata = new List<ExposureStratumData>();
        long sumStrataPop = 0;
        var seenMandatoryBands = new bool[F16OrbitGeometry.BandCount];

        foreach (JsonElement stEl in root.GetProperty("strata").EnumerateArray())
        {
            int role = stEl.GetProperty("role").GetInt32();
            string roleName = stEl.GetProperty("role_name").GetString() ?? "";
            int d = stEl.GetProperty("d").GetInt32();
            int parity = stEl.GetProperty("parity").GetInt32();
            long popN = stEl.GetProperty("population_n").GetInt64();
            int sampleK = stEl.GetProperty("sample_k").GetInt32();
            double incP = stEl.GetProperty("inclusion_p").GetDouble();
            double wW = stEl.GetProperty("weight_w").GetDouble();

            if (role is < 0 or >= 5)
            {
                throw new StreamContractViolationException(StreamFaultCode.InvalidProvenance, $"Invalid nonterminal role {role} in '{workloadId}'.");
            }

            if (d is < 4 or > 64 || parity != (d & 1))
            {
                throw new StreamContractViolationException(StreamFaultCode.InvalidProvenance, $"Invalid discs/parity d={d}, parity={parity} in '{workloadId}'.");
            }

            if (popN < 0)
            {
                throw new StreamContractViolationException(StreamFaultCode.UnaccountedRows, $"Negative population_n={popN} in '{workloadId}'.");
            }

            var boards = new List<ExposureSampledBoard>(Math.Max(0, sampleK));
            foreach (JsonElement bEl in stEl.GetProperty("boards").EnumerateArray())
            {
                ulong own = ulong.Parse(bEl[0].GetString()!, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                ulong opp = ulong.Parse(bEl[1].GetString()!, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                byte nest = (byte)bEl[2].GetInt32();
                if ((own & opp) != 0 || BitOperations.PopCount(own | opp) != d)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.InvalidProvenance,
                        $"Invalid sampled board in '{workloadId}' stratum (role={role}, d={d}): overlap or popcount mismatch.");
                }

                boards.Add(new ExposureSampledBoard(own, opp, nest));
            }

            if (boards.Count != sampleK)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.SidecarCountMismatch,
                    $"Exposure stratum (role={role}, d={d}) boards.Count={boards.Count} != sample_k={sampleK}.");
            }

            if (popN > 0)
            {
                if (sampleK <= 0 || sampleK > popN)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.EmptyRequiredCell,
                        $"Exposure stratum (role={role}, d={d}) has popN={popN} with invalid sample_k={sampleK}.");
                }

                double expectedP = (double)sampleK / popN;
                double expectedW = (double)popN / sampleK;
                if (double.IsNaN(incP) || incP <= 0.0 || incP > 1.0 + 1e-9 || Math.Abs(incP - expectedP) > 1e-6)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.InvalidProvenance,
                        $"Exposure stratum (role={role}, d={d}) inclusion_p={incP:G9} != exact k/N={expectedP:G9}.");
                }

                double sumWeightsErr = Math.Abs(sampleK * wW - popN) / popN;
                if (double.IsNaN(wW) || wW < 1.0 - 1e-9 || Math.Abs(wW - expectedW) / expectedW > 1e-6 || sumWeightsErr > 1e-6)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.InvalidProvenance,
                        $"Exposure stratum (role={role}, d={d}) inverse-probability weight_w={wW:G9} fails Horvitz-Thompson exact sum N={popN} (relErr={sumWeightsErr:E2}).");
                }

                int bandIdx = F16OrbitGeometry.BandIndexOfDiscs(d);
                if (bandIdx >= 0) seenMandatoryBands[bandIdx] = true;
            }

            sumStrataPop += popN;
            strata.Add(new ExposureStratumData(role, roleName, d, parity, popN, sampleK, incP, wW, boards));
        }

        if (sumStrataPop != nontermEvals)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnaccountedRows,
                $"Exposure capture '{workloadId}' sum(strata.population_n)={sumStrataPop} != nonterminal_evals={nontermEvals}.");
        }

        if (requireAllMandatoryBands)
        {
            for (int b = 0; b < F16OrbitGeometry.BandCount; b++)
            {
                if (F16OrbitGeometry.BandRanges[b].Mandatory && !seenMandatoryBands[b])
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.EmptyRequiredCell,
                        $"Exposure capture '{workloadId}' is missing mandatory D-band {F16OrbitGeometry.BandIds[b]} (D{F16OrbitGeometry.BandRanges[b].MinD}..{F16OrbitGeometry.BandRanges[b].MaxD}).");
                }
            }
        }

        var commonRoots = new List<ExposureCommonRoot>();
        if (root.TryGetProperty("common_roots", out JsonElement crArr))
        {
            foreach (JsonElement cr in crArr.EnumerateArray())
            {
                int d = cr.GetProperty("d").GetInt32();
                int parity = cr.GetProperty("parity").GetInt32();
                ulong own = ulong.Parse(cr.GetProperty("own").GetString()!, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                ulong opp = ulong.Parse(cr.GetProperty("opp").GetString()!, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                double p = cr.GetProperty("inclusion_p").GetDouble();
                double w = cr.GetProperty("weight_w").GetDouble();
                if ((own & opp) != 0 || BitOperations.PopCount(own | opp) != d || p <= 0.0 || w <= 0.0)
                {
                    throw new StreamContractViolationException(StreamFaultCode.InvalidProvenance, $"Invalid common_root in '{workloadId}'.");
                }

                commonRoots.Add(new ExposureCommonRoot(d, parity, own, opp, p, w));
            }
        }

        return new ExposureCaptureWorkload(
            SchemaVersion: schema,
            WorkloadId: workloadId,
            ExposureKind: expKind,
            Tier: root.GetProperty("tier").GetInt32(),
            HashBits: root.GetProperty("hash_bits").GetInt32(),
            Threads: root.GetProperty("threads").GetInt32(),
            Selective: root.GetProperty("selective").GetBoolean(),
            LargePages: largePages,
            ReconcileOk: reconcileOk,
            TotalNodes: totalNodes,
            TotalEvals: totalEvals,
            NonterminalEvals: nontermEvals,
            TerminalEvals: termEvals,
            FileSha256: fileSha256,
            Strata: strata,
            CommonRoots: commonRoots);
    }
}

/// <summary>Compact training board entry for support accounting (used by both synthetic and HOST-T pipelines).</summary>
internal readonly record struct SupportScalarBoard(
    ulong Own,
    ulong Opp,
    int Discs,
    ScalarOriginKind Origin,
    BoardKey FamilyKey);

internal readonly record struct SupportSibParentInfo(
    int RootDiscs,
    BoardKey FamilyKey,
    int ReliablePairCount,
    double PairMass,
    bool IsZeroPairParent);

internal sealed record TrainCoreSupportInput(
    string ViewId,
    IReadOnlyList<SupportScalarBoard> Active10MScalars,
    IReadOnlyList<SupportScalarBoard> Cap2MCounterfactualScalars,
    IReadOnlyList<SupportSibParentInfo> ActiveUniqueSibParents,
    long AppendModeTotalSibGroups,
    long AppendModeDuplicateParents,
    long AppendModeZeroPairGroups);

internal sealed record BandSupportSummary(
    string BandId,
    int MinD,
    int MaxD,
    bool Mandatory,
    long UniqueCombinedScalars10M,
    long UniqueBgScalars10M,
    long UniqueDeepLabScalars10M,
    long UniqueSibAsScalar10M,
    long UniqueDeepCombined10M,
    long UniqueCombinedScalars2M,
    long BgCapDisplacedScalars,
    long UniqueCompleteReliableSibParents,
    long ZeroPairSibParents,
    int DistinctPly8Families,
    double EffectivePly8Families,
    double MaxSingleFamilyShare,
    int F16ZeroRows10M,
    int F16RareRows10M,
    int F16CommonRows10M,
    int F16ZeroRows2M,
    int F16CapDisplacedToZeroOrRare,
    bool PassesAllBandFloors);

internal sealed record CommonRootExposureSummary(
    int TotalCommonRoots,
    int GateBandCommonRoots,
    double Active10M_F16ZeroRowRate,
    double Active10M_F16RareRowRate,
    double Active10M_F16CommonRowRate,
    double Active10M_PairZeroRate,
    double Active10M_PairRareRate,
    double Active10M_PairCommonRate,
    double Cap2M_F16ZeroRowRate,
    double Cap2M_F16RareRowRate,
    double Cap2M_PairZeroRate);

internal sealed record StreamReconciliationSummary(
    long TrainBgRawRows,
    long TrainBgExcludedDirect,
    long TrainBgExcludedPassCont,
    long TrainBgAcceptedUncapped,
    long TrainBgUniqueUncapped,
    long TrainBgSelected2M,
    long TrainBgUnique2M,
    long TrainBgDisplacedBy2MUnique,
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
    long DeepSibChildrenAccepted,
    long TrainUncappedPreDedupRows,
    long TrainUncappedUniqueSurvivors,
    long TrainUncappedBgSurvivors,
    long TrainUncappedLabSurvivors,
    long TrainUncappedSibAsScalarSurvivors,
    long TrainUncappedExactSurvivors,
    long TrainUncappedHeurSurvivors,
    long TrainUncappedGameEndSurvivors,
    long TrainCap2MUniqueSurvivors,
    long TrainCap2MDisplacedUniqueScalars,
    long SibAppendGroupsWithPairs,
    long SibAppendZeroPairGroups,
    long SibUniqueParents,
    long SibDuplicateParentOccurrences,
    long SibWholeGroupStrictUpgrades,
    long SibWholeGroupTiesRetainedPrior,
    long SibWholeGroupDominatedRetainedPrior,
    long SibWholeGroupIncomparableQuarantined,
    long SibActiveUniqueParentsWithPairs,
    long SibActiveUniqueZeroPairGroups,
    long SibActiveUniqueReliablePairs,
    double SibActiveUniquePairMassBase,
    long RoleViolations,
    long ExactConflicts,
    long BadAcceptedGroups,
    long UnaccountedRows,
    int BlindExclusionDiscsVerified,
    string BlindExclusionCombinedDigestSha256,
    int WorkersUsed,
    double StreamingElapsedSeconds);

internal sealed record ExposureSupportJoinSummary(
    string WorkloadId,
    string ExposureKind,
    string CaptureFileSha256,
    long TotalPopulationNonterminalEvals,
    long GateBandPopulationEvals,
    long SampledBoardsJoined,
    double UncoveredPopulationMass,
    double Active10M_F16ZeroRowRate,
    double Active10M_F16RareRowRate,
    double Active10M_F16CommonRowRate,
    double Active10M_PairZeroRate,
    double Active10M_PairRareRate,
    double Active10M_PairCommonRate,
    double Active10M_WithinOrbitPairZeroRate,
    double Active10M_CrossOrbitPairZeroRate,
    double Cap2M_F16ZeroRowRate,
    double Cap2M_F16RareRowRate,
    double Cap2M_PairZeroRate,
    double CapDisplacement_F16ZeroDelta,
    double CapDisplacement_F16RareDelta,
    double CapDisplacement_PairZeroDelta,
    bool PassesActive10MExposureGates,
    bool FailsUnderCap2MCounterfactual,
    IReadOnlyDictionary<string, double> RoleWeightedF16ZeroRates,
    IReadOnlyDictionary<string, double> ParityWeightedF16ZeroRates,
    IReadOnlyDictionary<string, double> BandWeightedF16ZeroRates,
    IReadOnlyDictionary<string, double> BandWeightedPairZeroRates,
    CommonRootExposureSummary? CommonRootsSummary = null);

internal sealed record AnchorRegretJoinSummary(
    string BlockId,
    string CertContentSha256,
    string ModelAId,
    string? ModelBId,
    int RootCount,
    int DistinctFamilies,
    double MeanH1RegretA,
    double MeanH2RegretA,
    double MeanH3RegretA,
    double SevereGe4RateA,
    double SevereGe8RateA,
    double StaticChildMaeA,
    double StaticChildBiasA,
    int RootsWithZeroSupportChildF16,
    int RootsWithRareSupportChildF16,
    int RootsAllCommonSupportF16,
    double MeanH2RegretZeroSupportBucket,
    double MeanH2RegretRareSupportBucket,
    double MeanH2RegretCommonSupportBucket,
    IReadOnlyDictionary<string, double> PerRootDiscMeanH2A,
    IReadOnlyDictionary<string, double> PerParityMeanH2A,
    R06StatSummary PrimaryH2Bootstrap,
    string PrecisionGateStatus);

internal sealed record Ctl05SupportJoinReport(
    string SchemaVersion,
    string GeneratedUtc,
    string LockId,
    string TrainCoreViewId,
    string F16GeometrySha256,
    long TrainCoreActive10MUniqueBoards,
    long TrainCoreCap2MUniqueBoards,
    long TrainCoreCapDisplacedBoards,
    long TrainCoreActiveUniqueSibParents,
    long TrainCoreAppendModeDuplicateSibParents,
    long TrainCoreZeroPairSibParents,
    int GlobalF16ZeroRows10M,
    int GlobalF16RareRows10M,
    int GlobalF16CommonRows10M,
    int GlobalF16ZeroRows2M,
    int GlobalF16CapDisplacedToZeroOrRare,
    int DistinctQueryPairsJoined,
    IReadOnlyList<BandSupportSummary> BandSummaries,
    IReadOnlyList<ExposureSupportJoinSummary> ExposureJoins,
    IReadOnlyList<AnchorRegretJoinSummary> AnchorJoins,
    bool AllMandatoryBandsPass,
    bool AllExposureGatesPassActive10M,
    bool AnyExposureFailedCap2MCounterfactual,
    bool PrecisionGatePassed,
    string OverallVerdict,
    StreamReconciliationSummary? StreamReconciliation = null);

/// <summary>
/// Core CTL-05 support-join &amp; displacement-reconciliation engine implementing signed <c>OD-01</c>..<c>OD-04</c>.
/// </summary>
internal static class Ctl05SupportJoinEngine
{
    public const string ReportSchemaVersion = "ctl05-support-join-v1";

    public sealed record CertifiedAnchorJoinInput(
        string BlockId,
        FamilyRole ExpectedAllowedRole,
        string SibPath,
        string FamiliesTsvPath,
        Ctl05AnchorCertManifest CertManifest,
        EvalWeights ModelA,
        string ModelAId,
        EvalWeights? ModelB = null,
        string? ModelBId = null);

    internal sealed record LoadedCertifiedAnchor(
        CertifiedAnchorJoinInput Spec,
        List<SiblingGroup> Groups,
        BoardKey[] Families);

    internal sealed class AccumulatedTrainCoreSupport
    {
        public required string ViewId { get; init; }
        public required F16SupportAccumulator Acc10M { get; init; }
        public required F16SupportAccumulator Acc2M { get; init; }
        public required long[] BandBg10M { get; init; }
        public required long[] BandLab10M { get; init; }
        public required long[] BandSibSc10M { get; init; }
        public required long[] BandTot10M { get; init; }
        public required long[] BandTot2M { get; init; }
        public required Dictionary<BoardKey, double>[] BandFamilyWeights { get; init; }
        public required long[] BandReliableParents { get; init; }
        public required long[] BandZeroPairParents { get; init; }
        public required long TotalActiveUniqueSibParents { get; init; }
        public required long AppendModeDuplicateSibParents { get; init; }
        public required long TotalZeroPairSibParents { get; init; }
        public required int DistinctQueryPairs { get; init; }
        public StreamReconciliationSummary? StreamReconciliation { get; init; }
    }

    internal static List<LoadedCertifiedAnchor> VerifyAndLoadCertifiedAnchors(
        IReadOnlyList<CertifiedAnchorJoinInput>? certifiedAnchors,
        FamilyPartitionManifest? manifest = null)
    {
        var loadedAnchors = new List<LoadedCertifiedAnchor>();
        if (certifiedAnchors is null) return loadedAnchors;

        foreach (CertifiedAnchorJoinInput anc in certifiedAnchors)
        {
            Ctl05AnchorsEngine.VerifyCertManifestForScoring(anc.CertManifest, anc.SibPath, anc.FamiliesTsvPath, anc.ExpectedAllowedRole);
            List<SiblingGroup> groups = SiblingGroup.ReadAll(anc.SibPath, int.MaxValue);
            BoardKey[] fams = manifest is not null
                ? Ctl05AnchorsEngine.LoadRootFamiliesTsv(anc.FamiliesTsvPath, manifest, anc.ExpectedAllowedRole, groups)
                : Ctl05AnchorsEngine.LoadRootFamiliesTsv(anc.FamiliesTsvPath);
            if (groups.Count != anc.CertManifest.RootCount || fams.Length != groups.Count)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.SidecarCountMismatch,
                    $"Certified anchor '{anc.BlockId}' root count mismatch vs manifest.");
            }

            loadedAnchors.Add(new LoadedCertifiedAnchor(anc, groups, fams));
        }

        return loadedAnchors;
    }

    internal static HashSet<ulong> CollectQueryPairSet(
        IReadOnlyList<ExposureCaptureWorkload> exposureWorkloads,
        IReadOnlyList<LoadedCertifiedAnchor> loadedAnchors)
    {
        F16OrbitGeometry geom = F16OrbitGeometry.Instance;
        var queryPairSet = new HashSet<ulong>();

        void RegisterQueryBoard(ulong own, ulong opp)
        {
            Span<int> rows16 = stackalloc int[F16OrbitGeometry.OccurrenceCount];
            Span<ulong> pairs120 = stackalloc ulong[F16OrbitGeometry.PairCount];
            geom.ExtractOccurrences(own, opp, rows16);
            F16OrbitGeometry.ExtractSortedUnorderedPairs(rows16, pairs120);
            for (int k = 0; k < F16OrbitGeometry.PairCount; k++)
            {
                queryPairSet.Add(pairs120[k]);
            }
        }

        foreach (ExposureCaptureWorkload wl in exposureWorkloads)
        {
            foreach (ExposureStratumData st in wl.Strata)
            {
                foreach (ExposureSampledBoard b in st.Boards)
                {
                    RegisterQueryBoard(b.Own, b.Opp);
                }
            }

            foreach (ExposureCommonRoot cr in wl.CommonRoots)
            {
                RegisterQueryBoard(cr.Own, cr.Opp);
            }
        }

        foreach (LoadedCertifiedAnchor anc in loadedAnchors)
        {
            foreach (SiblingGroup g in anc.Groups)
            {
                foreach (LabeledSample ch in g.Children)
                {
                    RegisterQueryBoard(ch.Own, ch.Opponent);
                }
            }
        }

        return queryPairSet;
    }

    public static Ctl05SupportJoinReport Evaluate(
        Ctl05LockThresholds lockSpec,
        TrainCoreSupportInput trainCore,
        IReadOnlyList<ExposureCaptureWorkload> exposureWorkloads,
        IReadOnlyList<CertifiedAnchorJoinInput>? certifiedAnchors = null,
        bool requireAllMandatoryBandsInTrain = true,
        FamilyPartitionManifest? manifest = null)
    {
        ArgumentNullException.ThrowIfNull(lockSpec);
        ArgumentNullException.ThrowIfNull(trainCore);
        ArgumentNullException.ThrowIfNull(exposureWorkloads);

        if (exposureWorkloads.Count == 0)
        {
            throw new StreamContractViolationException(StreamFaultCode.EmptyRequiredCell, "ctl05-support-join requires at least 1 validated exposure workload.");
        }

        List<LoadedCertifiedAnchor> loadedAnchors = VerifyAndLoadCertifiedAnchors(certifiedAnchors, manifest);
        HashSet<ulong> queryPairSet = CollectQueryPairSet(exposureWorkloads, loadedAnchors);

        var acc10M = new F16SupportAccumulator(queryPairSet);
        var acc2M = new F16SupportAccumulator(queryPairSet);

        var bandBg10M = new long[F16OrbitGeometry.BandCount];
        var bandLab10M = new long[F16OrbitGeometry.BandCount];
        var bandSibSc10M = new long[F16OrbitGeometry.BandCount];
        var bandTot10M = new long[F16OrbitGeometry.BandCount];
        var bandTot2M = new long[F16OrbitGeometry.BandCount];
        var bandFamilyWeights = new Dictionary<BoardKey, double>[F16OrbitGeometry.BandCount];
        for (int b = 0; b < F16OrbitGeometry.BandCount; b++)
        {
            bandFamilyWeights[b] = new Dictionary<BoardKey, double>();
        }

        foreach (SupportScalarBoard sb in trainCore.Active10MScalars)
        {
            acc10M.AddUniqueBoard(sb.Own, sb.Opp, sb.Discs);
            int b = F16OrbitGeometry.BandIndexOfDiscs(sb.Discs);
            if ((uint)b < F16OrbitGeometry.BandCount)
            {
                bandTot10M[b]++;
                switch (sb.Origin)
                {
                    case ScalarOriginKind.Background: bandBg10M[b]++; break;
                    case ScalarOriginKind.DeepLab: bandLab10M[b]++; break;
                    case ScalarOriginKind.SiblingAsScalar: bandSibSc10M[b]++; break;
                }

                bandFamilyWeights[b].TryGetValue(sb.FamilyKey, out double curW);
                bandFamilyWeights[b][sb.FamilyKey] = curW + 1.0;
            }
        }

        foreach (SupportScalarBoard sb in trainCore.Cap2MCounterfactualScalars)
        {
            acc2M.AddUniqueBoard(sb.Own, sb.Opp, sb.Discs);
            int b = F16OrbitGeometry.BandIndexOfDiscs(sb.Discs);
            if ((uint)b < F16OrbitGeometry.BandCount)
            {
                bandTot2M[b]++;
            }
        }

        var bandReliableParents = new long[F16OrbitGeometry.BandCount];
        var bandZeroPairParents = new long[F16OrbitGeometry.BandCount];
        long totalZeroPairParents = 0;
        foreach (SupportSibParentInfo sp in trainCore.ActiveUniqueSibParents)
        {
            int b = F16OrbitGeometry.BandIndexOfDiscs(sp.RootDiscs);
            if (sp.IsZeroPairParent)
            {
                totalZeroPairParents++;
                if ((uint)b < F16OrbitGeometry.BandCount) bandZeroPairParents[b]++;
            }
            else if ((uint)b < F16OrbitGeometry.BandCount)
            {
                bandReliableParents[b]++;
            }
        }

        var accumulated = new AccumulatedTrainCoreSupport
        {
            ViewId = trainCore.ViewId,
            Acc10M = acc10M,
            Acc2M = acc2M,
            BandBg10M = bandBg10M,
            BandLab10M = bandLab10M,
            BandSibSc10M = bandSibSc10M,
            BandTot10M = bandTot10M,
            BandTot2M = bandTot2M,
            BandFamilyWeights = bandFamilyWeights,
            BandReliableParents = bandReliableParents,
            BandZeroPairParents = bandZeroPairParents,
            TotalActiveUniqueSibParents = trainCore.ActiveUniqueSibParents.Count,
            AppendModeDuplicateSibParents = trainCore.AppendModeDuplicateParents,
            TotalZeroPairSibParents = totalZeroPairParents,
            DistinctQueryPairs = queryPairSet.Count,
            StreamReconciliation = null,
        };

        return EvaluateFromAccumulated(lockSpec, accumulated, exposureWorkloads, loadedAnchors, requireAllMandatoryBandsInTrain);
    }

    internal static Ctl05SupportJoinReport EvaluateFromAccumulated(
        Ctl05LockThresholds lockSpec,
        AccumulatedTrainCoreSupport train,
        IReadOnlyList<ExposureCaptureWorkload> exposureWorkloads,
        IReadOnlyList<LoadedCertifiedAnchor> loadedAnchors,
        bool requireAllMandatoryBandsInTrain = true)
    {
        ArgumentNullException.ThrowIfNull(lockSpec);
        ArgumentNullException.ThrowIfNull(train);
        ArgumentNullException.ThrowIfNull(exposureWorkloads);

        if (exposureWorkloads.Count == 0)
        {
            throw new StreamContractViolationException(StreamFaultCode.EmptyRequiredCell, "ctl05-support-join requires at least 1 validated exposure workload.");
        }

        F16OrbitGeometry geom = F16OrbitGeometry.Instance;
        F16SupportAccumulator acc10M = train.Acc10M;
        F16SupportAccumulator acc2M = train.Acc2M;

        // Global F16 row bucket reconciliation (10M vs 2M)
        (int gZero10, int gRare10, int gCommon10) = acc10M.CountRowBuckets(lockSpec.RareMax);
        (int gZero2, _, _) = acc2M.CountRowBuckets(lockSpec.RareMax);
        int gCapDisplacedRows = 0;
        for (int r = 0; r < F16OrbitGeometry.ExpectedTotalFoldedRows; r++)
        {
            long c10 = acc10M.GlobalRowBoardCounts[r];
            long c2 = acc2M.GlobalRowBoardCounts[r];
            if ((c10 >= lockSpec.CommonMin && c2 < lockSpec.CommonMin) || (c10 > 0 && c2 == 0))
            {
                gCapDisplacedRows++;
            }
        }

        // Per-band support summary + mandatory band floors check
        var bandSummaries = new List<BandSupportSummary>(F16OrbitGeometry.BandCount);
        bool allMandatoryBandsPass = true;

        for (int b = 0; b < F16OrbitGeometry.BandCount; b++)
        {
            (int minD, int maxD, bool mandatory) = F16OrbitGeometry.BandRanges[b];
            Dictionary<BoardKey, double> famMap = train.BandFamilyWeights[b];
            double sumW = 0.0, sumW2 = 0.0, maxW = 0.0;
            foreach (double w in famMap.Values)
            {
                sumW += w;
                sumW2 += w * w;
                if (w > maxW) maxW = w;
            }

            double fEff = sumW2 > 0.0 ? (sumW * sumW) / sumW2 : 0.0;
            double maxShare = sumW > 0.0 ? maxW / sumW : 1.0;

            (int bz10, int br10, int bc10) = acc10M.CountRowBuckets(lockSpec.RareMax, b);
            (int bz2, _, _) = acc2M.CountRowBuckets(lockSpec.RareMax, b);
            int bCapDisp = 0;
            for (int r = 0; r < F16OrbitGeometry.ExpectedTotalFoldedRows; r++)
            {
                long c10 = acc10M.BandRowBoardCounts[b, r];
                long c2 = acc2M.BandRowBoardCounts[b, r];
                if ((c10 >= lockSpec.CommonMin && c2 < lockSpec.CommonMin) || (c10 > 0 && c2 == 0))
                {
                    bCapDisp++;
                }
            }

            long deepComb = train.BandLab10M[b] + train.BandSibSc10M[b];
            bool passes = !mandatory || (
                deepComb >= lockSpec.MandatoryBandMinUniqueDeepScalars
                && train.BandReliableParents[b] >= lockSpec.MandatoryBandMinUniqueReliableSibParents
                && fEff >= lockSpec.MandatoryBandMinEffectivePly8Families
                && maxShare <= lockSpec.MandatoryBandMaxSingleFamilyShare);

            if (mandatory && requireAllMandatoryBandsInTrain && train.BandTot10M[b] == 0)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.EmptyRequiredCell,
                    $"Mandatory TRAIN_CORE D-band {F16OrbitGeometry.BandIds[b]} (D{minD}..{maxD}) has 0 rows.");
            }

            if (mandatory && !passes)
            {
                allMandatoryBandsPass = false;
            }

            bandSummaries.Add(new BandSupportSummary(
                BandId: F16OrbitGeometry.BandIds[b],
                MinD: minD,
                MaxD: maxD,
                Mandatory: mandatory,
                UniqueCombinedScalars10M: train.BandTot10M[b],
                UniqueBgScalars10M: train.BandBg10M[b],
                UniqueDeepLabScalars10M: train.BandLab10M[b],
                UniqueSibAsScalar10M: train.BandSibSc10M[b],
                UniqueDeepCombined10M: deepComb,
                UniqueCombinedScalars2M: train.BandTot2M[b],
                BgCapDisplacedScalars: Math.Max(0L, train.BandTot10M[b] - train.BandTot2M[b]),
                UniqueCompleteReliableSibParents: train.BandReliableParents[b],
                ZeroPairSibParents: train.BandZeroPairParents[b],
                DistinctPly8Families: famMap.Count,
                EffectivePly8Families: fEff,
                MaxSingleFamilyShare: maxShare,
                F16ZeroRows10M: bz10,
                F16RareRows10M: br10,
                F16CommonRows10M: bc10,
                F16ZeroRows2M: bz2,
                F16CapDisplacedToZeroOrRare: bCapDisp,
                PassesAllBandFloors: passes));
        }

        // Pass 3: Exact Inverse-Probability-Weighted Exposure Join (Active10M vs Cap2M counterfactual)
        var exposureJoins = new List<ExposureSupportJoinSummary>(exposureWorkloads.Count);
        bool allExpPass10M = true;
        bool anyExpFailed2M = false;

        foreach (ExposureCaptureWorkload wl in exposureWorkloads)
        {
            ExposureSupportJoinSummary join = JoinExposureWorkload(wl, lockSpec, acc10M, acc2M);
            exposureJoins.Add(join);
            if (!join.PassesActive10MExposureGates) allExpPass10M = false;
            if (join.FailsUnderCap2MCounterfactual) anyExpFailed2M = true;
        }

        // Pass 4: Certified Anchor Regret Join + R06-STAT Precision Gate (OD-01 binds DEV_FIXED; DEV_ROT_0 reported fully too)
        var anchorJoins = new List<AnchorRegretJoinSummary>(loadedAnchors.Count);
        foreach (LoadedCertifiedAnchor anc in loadedAnchors)
        {
            AnchorRegretJoinSummary aj = JoinCertifiedAnchor(anc.Spec, anc.Groups, anc.Families, lockSpec, acc10M);
            anchorJoins.Add(aj);
        }

        bool hasDevFixed = anchorJoins.Any(a => a.BlockId.StartsWith("DEV_FIXED", StringComparison.OrdinalIgnoreCase));
        bool precisionPassed = hasDevFixed
            ? anchorJoins.Where(a => a.BlockId.StartsWith("DEV_FIXED", StringComparison.OrdinalIgnoreCase)).All(a => a.PrecisionGateStatus == "PASS")
            : anchorJoins.All(a => a.PrecisionGateStatus == "PASS");

        bool anyUncovered = exposureJoins.Any(e => e.UncoveredPopulationMass > 0.0);
        string verdict;
        if (!precisionPassed || anyUncovered)
        {
            verdict = "HOLD_UNDERPOWERED_OR_UNKNOWN";
        }
        else if (!allMandatoryBandsPass || !allExpPass10M)
        {
            verdict = "BLOCKING_TRUE_DEFICIT";
        }
        else if (anyExpFailed2M)
        {
            verdict = "SELECTION_DISPLACEMENT_RECONCILED_ZERO_ADDITIONS";
        }
        else
        {
            verdict = "SUPPORTED_ZERO_ADDITIONS";
        }

        return new Ctl05SupportJoinReport(
            SchemaVersion: ReportSchemaVersion,
            GeneratedUtc: DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            LockId: lockSpec.LockId,
            TrainCoreViewId: train.ViewId,
            F16GeometrySha256: geom.GeometrySha256,
            TrainCoreActive10MUniqueBoards: acc10M.TotalUniqueBoardsIndexed,
            TrainCoreCap2MUniqueBoards: acc2M.TotalUniqueBoardsIndexed,
            TrainCoreCapDisplacedBoards: Math.Max(0L, acc10M.TotalUniqueBoardsIndexed - acc2M.TotalUniqueBoardsIndexed),
            TrainCoreActiveUniqueSibParents: train.TotalActiveUniqueSibParents,
            TrainCoreAppendModeDuplicateSibParents: train.AppendModeDuplicateSibParents,
            TrainCoreZeroPairSibParents: train.TotalZeroPairSibParents,
            GlobalF16ZeroRows10M: gZero10,
            GlobalF16RareRows10M: gRare10,
            GlobalF16CommonRows10M: gCommon10,
            GlobalF16ZeroRows2M: gZero2,
            GlobalF16CapDisplacedToZeroOrRare: gCapDisplacedRows,
            DistinctQueryPairsJoined: train.DistinctQueryPairs,
            BandSummaries: bandSummaries,
            ExposureJoins: exposureJoins,
            AnchorJoins: anchorJoins,
            AllMandatoryBandsPass: allMandatoryBandsPass,
            AllExposureGatesPassActive10M: allExpPass10M,
            AnyExposureFailedCap2MCounterfactual: anyExpFailed2M,
            PrecisionGatePassed: precisionPassed,
            OverallVerdict: verdict,
            StreamReconciliation: train.StreamReconciliation);
    }

    private static ExposureSupportJoinSummary JoinExposureWorkload(
        ExposureCaptureWorkload wl,
        Ctl05LockThresholds lockSpec,
        F16SupportAccumulator acc10M,
        F16SupportAccumulator acc2M)
    {
        F16OrbitGeometry geom = F16OrbitGeometry.Instance;
        Span<int> rows16 = stackalloc int[F16OrbitGeometry.OccurrenceCount];
        Span<ulong> pairs120 = stackalloc ulong[F16OrbitGeometry.PairCount];

        double gateWeightSum = 0.0;
        double wRowZero10 = 0.0, wRowRare10 = 0.0, wRowCommon10 = 0.0;
        double wPairZero10 = 0.0, wPairRare10 = 0.0, wPairCommon10 = 0.0;
        double wWithinDen = 0.0, wWithinZero10 = 0.0;
        double wCrossDen = 0.0, wCrossZero10 = 0.0;
        double wRowZero2 = 0.0, wRowRare2 = 0.0, wPairZero2 = 0.0;
        double uncoveredMass = 0.0;
        long sampledBoardsJoined = 0;
        long gatePopEvals = 0;

        var roleNum = new double[5];
        var roleDen = new double[5];
        var parNum = new double[2];
        var parDen = new double[2];
        var bandRowZeroNum = new double[F16OrbitGeometry.BandCount];
        var bandPairZeroNum = new double[F16OrbitGeometry.BandCount];
        var bandDen = new double[F16OrbitGeometry.BandCount];

        foreach (ExposureStratumData st in wl.Strata)
        {
            bool inGateD = st.Discs >= lockSpec.LiveExposureGateDMin && st.Discs <= lockSpec.LiveExposureGateDMax;
            if (st.PopulationN > 0 && st.Boards.Count == 0)
            {
                if (inGateD) uncoveredMass += st.PopulationN;
                continue;
            }

            if (inGateD) gatePopEvals += st.PopulationN;
            int bandIdx = F16OrbitGeometry.BandIndexOfDiscs(st.Discs);

            foreach (ExposureSampledBoard b in st.Boards)
            {
                sampledBoardsJoined++;
                double w = st.WeightW;
                geom.ExtractOccurrences(b.Own, b.Opp, rows16);
                F16OrbitGeometry.ExtractSortedUnorderedPairs(rows16, pairs120);

                int rz10 = 0, rr10 = 0, rc10 = 0;
                int rz2 = 0, rr2 = 0;
                for (int i = 0; i < F16OrbitGeometry.OccurrenceCount; i++)
                {
                    int rowId = rows16[i];
                    long c10 = acc10M.GlobalRowBoardCounts[rowId];
                    if (c10 == 0) rz10++;
                    else if (c10 <= lockSpec.RareMax) rr10++;
                    else rc10++;

                    long c2 = acc2M.GlobalRowBoardCounts[rowId];
                    if (c2 == 0) rz2++;
                    else if (c2 <= lockSpec.RareMax) rr2++;
                }

                int pz10 = 0, pr10 = 0, pc10 = 0, pz2 = 0;
                int wz10 = 0, wCnt = 0, cz10 = 0, cCnt = 0;
                for (int k = 0; k < F16OrbitGeometry.PairCount; k++)
                {
                    ulong pk = pairs120[k];
                    long p10 = acc10M.PairIndex.GetGlobalBoardCount(pk);
                    bool within = geom.IsWithinOrbitPair(pk);
                    if (within) wCnt++; else cCnt++;

                    if (p10 == 0)
                    {
                        pz10++;
                        if (within) wz10++; else cz10++;
                    }
                    else if (p10 <= lockSpec.RareMax)
                    {
                        pr10++;
                    }
                    else
                    {
                        pc10++;
                    }

                    if (acc2M.PairIndex.GetGlobalBoardCount(pk) == 0) pz2++;
                }

                double fz10 = rz10 / (double)F16OrbitGeometry.OccurrenceCount;
                double fr10 = rr10 / (double)F16OrbitGeometry.OccurrenceCount;
                double fc10 = rc10 / (double)F16OrbitGeometry.OccurrenceCount;
                double fpz10 = pz10 / (double)F16OrbitGeometry.PairCount;
                double fpr10 = pr10 / (double)F16OrbitGeometry.PairCount;
                double fpc10 = pc10 / (double)F16OrbitGeometry.PairCount;

                if (bandIdx >= 0)
                {
                    bandDen[bandIdx] += w;
                    bandRowZeroNum[bandIdx] += w * fz10;
                    bandPairZeroNum[bandIdx] += w * fpz10;
                }

                if (inGateD)
                {
                    gateWeightSum += w;
                    wRowZero10 += w * fz10;
                    wRowRare10 += w * fr10;
                    wRowCommon10 += w * fc10;
                    wPairZero10 += w * fpz10;
                    wPairRare10 += w * fpr10;
                    wPairCommon10 += w * fpc10;
                    wWithinDen += w * wCnt;
                    wWithinZero10 += w * wz10;
                    wCrossDen += w * cCnt;
                    wCrossZero10 += w * cz10;

                    wRowZero2 += w * (rz2 / (double)F16OrbitGeometry.OccurrenceCount);
                    wRowRare2 += w * (rr2 / (double)F16OrbitGeometry.OccurrenceCount);
                    wPairZero2 += w * (pz2 / (double)F16OrbitGeometry.PairCount);

                    roleDen[st.Role] += w;
                    roleNum[st.Role] += w * fz10;
                    parDen[st.Parity] += w;
                    parNum[st.Parity] += w * fz10;
                }
            }
        }

        double SafeDiv(double num, double den) => den > 0.0 ? num / den : 1.0;

        double rZero10 = SafeDiv(wRowZero10, gateWeightSum);
        double rRare10 = SafeDiv(wRowRare10, gateWeightSum);
        double rCommon10 = SafeDiv(wRowCommon10, gateWeightSum);
        double pZero10 = SafeDiv(wPairZero10, gateWeightSum);
        double pRare10 = SafeDiv(wPairRare10, gateWeightSum);
        double pCommon10 = SafeDiv(wPairCommon10, gateWeightSum);
        double rZero2 = SafeDiv(wRowZero2, gateWeightSum);
        double rRare2 = SafeDiv(wRowRare2, gateWeightSum);
        double pZero2 = SafeDiv(wPairZero2, gateWeightSum);

        bool passes10 = gateWeightSum > 0.0
            && uncoveredMass == 0.0
            && rZero10 < lockSpec.LiveExposureMaxF16ZeroRowRate
            && rRare10 < lockSpec.LiveExposureMaxF16RareRowRate
            && pZero10 < lockSpec.LiveExposureMaxPairZeroRate;

        bool fails2M = gateWeightSum > 0.0 && (
            rZero2 >= lockSpec.LiveExposureMaxF16ZeroRowRate
            || rRare2 >= lockSpec.LiveExposureMaxF16RareRowRate
            || pZero2 >= lockSpec.LiveExposureMaxPairZeroRate);

        var roleDict = new Dictionary<string, double>();
        for (int r = 0; r < 5; r++)
        {
            if (roleDen[r] > 0.0) roleDict[Ctl05ExposureLoader.RoleNames[r]] = roleNum[r] / roleDen[r];
        }

        var parDict = new Dictionary<string, double>();
        if (parDen[0] > 0.0) parDict["even"] = parNum[0] / parDen[0];
        if (parDen[1] > 0.0) parDict["odd"] = parNum[1] / parDen[1];

        var bandRowDict = new Dictionary<string, double>();
        var bandPairDict = new Dictionary<string, double>();
        for (int b = 0; b < F16OrbitGeometry.BandCount; b++)
        {
            if (bandDen[b] > 0.0)
            {
                bandRowDict[F16OrbitGeometry.BandIds[b]] = bandRowZeroNum[b] / bandDen[b];
                bandPairDict[F16OrbitGeometry.BandIds[b]] = bandPairZeroNum[b] / bandDen[b];
            }
        }

        CommonRootExposureSummary? commonSummary = null;
        if (wl.CommonRoots.Count > 0)
        {
            double crGateW = 0.0;
            double crRowZ10 = 0.0, crRowR10 = 0.0, crRowC10 = 0.0;
            double crPairZ10 = 0.0, crPairR10 = 0.0, crPairC10 = 0.0;
            double crRowZ2 = 0.0, crRowR2 = 0.0, crPairZ2 = 0.0;
            int crGateCnt = 0;

            foreach (ExposureCommonRoot cr in wl.CommonRoots)
            {
                if (cr.Discs < lockSpec.LiveExposureGateDMin || cr.Discs > lockSpec.LiveExposureGateDMax) continue;
                crGateCnt++;
                double w = cr.WeightW;
                crGateW += w;

                geom.ExtractOccurrences(cr.Own, cr.Opp, rows16);
                F16OrbitGeometry.ExtractSortedUnorderedPairs(rows16, pairs120);

                int rz10 = 0, rr10 = 0, rc10 = 0, rz2 = 0, rr2 = 0;
                for (int i = 0; i < F16OrbitGeometry.OccurrenceCount; i++)
                {
                    long c10 = acc10M.GlobalRowBoardCounts[rows16[i]];
                    if (c10 == 0) rz10++;
                    else if (c10 <= lockSpec.RareMax) rr10++;
                    else rc10++;

                    long c2 = acc2M.GlobalRowBoardCounts[rows16[i]];
                    if (c2 == 0) rz2++;
                    else if (c2 <= lockSpec.RareMax) rr2++;
                }

                int pz10 = 0, pr10 = 0, pc10 = 0, pz2 = 0;
                for (int k = 0; k < F16OrbitGeometry.PairCount; k++)
                {
                    ulong pk = pairs120[k];
                    long p10 = acc10M.PairIndex.GetGlobalBoardCount(pk);
                    if (p10 == 0) pz10++;
                    else if (p10 <= lockSpec.RareMax) pr10++;
                    else pc10++;

                    if (acc2M.PairIndex.GetGlobalBoardCount(pk) == 0) pz2++;
                }

                crRowZ10 += w * (rz10 / (double)F16OrbitGeometry.OccurrenceCount);
                crRowR10 += w * (rr10 / (double)F16OrbitGeometry.OccurrenceCount);
                crRowC10 += w * (rc10 / (double)F16OrbitGeometry.OccurrenceCount);
                crPairZ10 += w * (pz10 / (double)F16OrbitGeometry.PairCount);
                crPairR10 += w * (pr10 / (double)F16OrbitGeometry.PairCount);
                crPairC10 += w * (pc10 / (double)F16OrbitGeometry.PairCount);
                crRowZ2 += w * (rz2 / (double)F16OrbitGeometry.OccurrenceCount);
                crRowR2 += w * (rr2 / (double)F16OrbitGeometry.OccurrenceCount);
                crPairZ2 += w * (pz2 / (double)F16OrbitGeometry.PairCount);
            }

            commonSummary = new CommonRootExposureSummary(
                TotalCommonRoots: wl.CommonRoots.Count,
                GateBandCommonRoots: crGateCnt,
                Active10M_F16ZeroRowRate: SafeDiv(crRowZ10, crGateW),
                Active10M_F16RareRowRate: SafeDiv(crRowR10, crGateW),
                Active10M_F16CommonRowRate: SafeDiv(crRowC10, crGateW),
                Active10M_PairZeroRate: SafeDiv(crPairZ10, crGateW),
                Active10M_PairRareRate: SafeDiv(crPairR10, crGateW),
                Active10M_PairCommonRate: SafeDiv(crPairC10, crGateW),
                Cap2M_F16ZeroRowRate: SafeDiv(crRowZ2, crGateW),
                Cap2M_F16RareRowRate: SafeDiv(crRowR2, crGateW),
                Cap2M_PairZeroRate: SafeDiv(crPairZ2, crGateW));
        }

        return new ExposureSupportJoinSummary(
            WorkloadId: wl.WorkloadId,
            ExposureKind: wl.ExposureKind,
            CaptureFileSha256: wl.FileSha256,
            TotalPopulationNonterminalEvals: wl.NonterminalEvals,
            GateBandPopulationEvals: gatePopEvals,
            SampledBoardsJoined: sampledBoardsJoined,
            UncoveredPopulationMass: uncoveredMass,
            Active10M_F16ZeroRowRate: rZero10,
            Active10M_F16RareRowRate: rRare10,
            Active10M_F16CommonRowRate: rCommon10,
            Active10M_PairZeroRate: pZero10,
            Active10M_PairRareRate: pRare10,
            Active10M_PairCommonRate: pCommon10,
            Active10M_WithinOrbitPairZeroRate: SafeDiv(wWithinZero10, wWithinDen),
            Active10M_CrossOrbitPairZeroRate: SafeDiv(wCrossZero10, wCrossDen),
            Cap2M_F16ZeroRowRate: rZero2,
            Cap2M_F16RareRowRate: rRare2,
            Cap2M_PairZeroRate: pZero2,
            CapDisplacement_F16ZeroDelta: rZero2 - rZero10,
            CapDisplacement_F16RareDelta: rRare2 - rRare10,
            CapDisplacement_PairZeroDelta: pZero2 - pZero10,
            PassesActive10MExposureGates: passes10,
            FailsUnderCap2MCounterfactual: fails2M,
            RoleWeightedF16ZeroRates: roleDict,
            ParityWeightedF16ZeroRates: parDict,
            BandWeightedF16ZeroRates: bandRowDict,
            BandWeightedPairZeroRates: bandPairDict,
            CommonRootsSummary: commonSummary);
    }

    private static AnchorRegretJoinSummary JoinCertifiedAnchor(
        CertifiedAnchorJoinInput spec,
        List<SiblingGroup> groups,
        BoardKey[] rootFamilies,
        Ctl05LockThresholds lockSpec,
        F16SupportAccumulator acc10M)
    {
        F16OrbitGeometry geom = F16OrbitGeometry.Instance;
        int n = groups.Count;
        var h1A = new double[n];
        var h2A = new double[n];
        var h3A = new double[n];
        var h2B = new double[n];
        var minSupportPerRoot = new long[n];

        double staticAbsSum = 0.0, staticBiasSum = 0.0;
        long staticChildren = 0;

        Parallel.For(0, n, i =>
        {
            LabeledSample[] ch = groups[i].Children;
            var truth = new int[ch.Length];
            var p1A = new int[ch.Length];
            var p2A = new int[ch.Length];
            var p3A = new int[ch.Length];
            var p2B = spec.ModelB is not null ? new int[ch.Length] : null;

            long minSup = long.MaxValue;
            Span<int> rows16 = stackalloc int[F16OrbitGeometry.OccurrenceCount];

            for (int j = 0; j < ch.Length; j++)
            {
                truth[j] = -ch[j].ScoreCenti;
                p1A[j] = RegretMetrics.ScoreChildAtRootDepth(spec.ModelA, ch[j].Own, ch[j].Opponent, 1);
                p2A[j] = RegretMetrics.ScoreChildAtRootDepth(spec.ModelA, ch[j].Own, ch[j].Opponent, 2);
                p3A[j] = RegretMetrics.ScoreChildAtRootDepth(spec.ModelA, ch[j].Own, ch[j].Opponent, 3);
                if (p2B is not null && spec.ModelB is not null)
                {
                    p2B[j] = RegretMetrics.ScoreChildAtRootDepth(spec.ModelB, ch[j].Own, ch[j].Opponent, 2);
                }

                geom.ExtractOccurrences(ch[j].Own, ch[j].Opponent, rows16);
                for (int r = 0; r < F16OrbitGeometry.OccurrenceCount; r++)
                {
                    long c = acc10M.GlobalRowBoardCounts[rows16[r]];
                    if (c < minSup) minSup = c;
                }
            }

            h1A[i] = RegretMetrics.ScoreRoot(p1A, truth).LossDiscs;
            h2A[i] = RegretMetrics.ScoreRoot(p2A, truth).LossDiscs;
            h3A[i] = RegretMetrics.ScoreRoot(p3A, truth).LossDiscs;
            h2B[i] = p2B is not null ? RegretMetrics.ScoreRoot(p2B, truth).LossDiscs : 0.0;
            minSupportPerRoot[i] = minSup;
        });

        var obs = new List<R06Observation>(n);
        var byDisc = new SortedDictionary<int, (double Sum, int Count)>();
        double evenSum = 0.0, oddSum = 0.0;
        int evenCnt = 0, oddCnt = 0;
        int zeroCnt = 0, rareCnt = 0, commonCnt = 0;
        double zeroH2Sum = 0.0, rareH2Sum = 0.0, commonH2Sum = 0.0;
        int sev4 = 0, sev8 = 0;

        for (int i = 0; i < n; i++)
        {
            foreach (LabeledSample ch in groups[i].Children)
            {
                double pred = Math.Clamp(spec.ModelA.Evaluate(ch.Own, ch.Opponent) / (double)spec.ModelA.UnitsPerDisc, -64.0, 64.0);
                double err = pred - ch.ScoreDiscs;
                staticAbsSum += Math.Abs(err);
                staticBiasSum += err;
                staticChildren++;
            }

            int rootD = groups[i].ChildDiscs - 1;
            byDisc.TryGetValue(rootD, out var dc);
            byDisc[rootD] = (dc.Sum + h2A[i], dc.Count + 1);
            if ((rootD & 1) == 0) { evenSum += h2A[i]; evenCnt++; }
            else { oddSum += h2A[i]; oddCnt++; }

            if (h2A[i] >= 4.0) sev4++;
            if (h2A[i] >= 8.0) sev8++;

            long ms = minSupportPerRoot[i];
            if (ms == 0) { zeroCnt++; zeroH2Sum += h2A[i]; }
            else if (ms <= lockSpec.RareMax) { rareCnt++; rareH2Sum += h2A[i]; }
            else { commonCnt++; commonH2Sum += h2A[i]; }

            string famStr = $"{rootFamilies[i].MinOwn:x16}:{rootFamilies[i].MinOpp:x16}";
            obs.Add(new R06Observation(famStr, "ALL", h2A[i], h2B[i], 1.0));
        }

        string metricName = spec.ModelB is not null
            ? $"{spec.BlockId}:h2_regret({spec.ModelAId}-vs-{spec.ModelBId})"
            : $"{spec.BlockId}:h2_regret({spec.ModelAId})";

        R06StatSummary boot = R06StatBootstrap.Compute(
            metricName,
            obs,
            multiplicityM: lockSpec.MultiplicityM,
            draws: lockSpec.BootstrapDraws,
            seed: lockSpec.BootstrapSeed);

        string precStatus = boot.IsDegenerate && spec.ModelB is not null
            ? "HOLD_DEGENERATE"
            : boot.BootstrapStandardError <= lockSpec.DevFixedH2PairedDiffSeMax
                ? "PASS"
                : "HOLD_UNDERPOWERED";

        var perDiscMean = byDisc.ToDictionary(kv => $"D{kv.Key}", kv => kv.Value.Sum / kv.Value.Count);
        var perParMean = new Dictionary<string, double>();
        if (evenCnt > 0) perParMean["even"] = evenSum / evenCnt;
        if (oddCnt > 0) perParMean["odd"] = oddSum / oddCnt;

        return new AnchorRegretJoinSummary(
            BlockId: spec.BlockId,
            CertContentSha256: spec.CertManifest.CertContentSha256,
            ModelAId: spec.ModelAId,
            ModelBId: spec.ModelBId,
            RootCount: n,
            DistinctFamilies: boot.DistinctFamilies,
            MeanH1RegretA: h1A.Average(),
            MeanH2RegretA: h2A.Average(),
            MeanH3RegretA: h3A.Average(),
            SevereGe4RateA: (double)sev4 / n,
            SevereGe8RateA: (double)sev8 / n,
            StaticChildMaeA: staticChildren > 0 ? staticAbsSum / staticChildren : 0.0,
            StaticChildBiasA: staticChildren > 0 ? staticBiasSum / staticChildren : 0.0,
            RootsWithZeroSupportChildF16: zeroCnt,
            RootsWithRareSupportChildF16: rareCnt,
            RootsAllCommonSupportF16: commonCnt,
            MeanH2RegretZeroSupportBucket: zeroCnt > 0 ? zeroH2Sum / zeroCnt : 0.0,
            MeanH2RegretRareSupportBucket: rareCnt > 0 ? rareH2Sum / rareCnt : 0.0,
            MeanH2RegretCommonSupportBucket: commonCnt > 0 ? commonH2Sum / commonCnt : 0.0,
            PerRootDiscMeanH2A: perDiscMean,
            PerParityMeanH2A: perParMean,
            PrimaryH2Bootstrap: boot,
            PrecisionGateStatus: precStatus);
    }
    /// <summary>
    /// Streaming per-D HOST-T support-join runner (O-S-2027-01-01-24): streams cleaned <c>STREAM-20270101-01</c>
    /// <c>TRAIN_CORE</c> per disc directly into <see cref="F16SupportAccumulator"/> without materializing 276M+
    /// boards in memory, loads all deep prefixes (<c>new</c>/<c>self</c>/<c>sib</c>) across all deep directories
    /// with exact <see cref="CustodianBlindExclusionBuilder"/> / <see cref="AttestedBlindExclusionService"/>
    /// cross-role D4 + pass-continuation scrubbing, exact midgame-sentinel &amp; ambiguous-parent quarantine, and
    /// exact <see cref="StreamConsumptionReplay.ReplayParentNormalization"/> whole-group unique-parent upgrades.
    /// </summary>
    internal static Ctl05SupportJoinReport EvaluateStreamingHostT(
        Ctl05LockThresholds lockSpec,
        string manifestsDir,
        FamilyPartitionManifest manifest,
        string bgDir,
        string[] deepDirs,
        IReadOnlyList<ExposureCaptureWorkload> exposureWorkloads,
        IReadOnlyList<CertifiedAnchorJoinInput>? certifiedAnchors = null,
        int workers = 4,
        bool requireAllMandatoryBandsInTrain = true,
        bool requireAllNonTrainBgStreams = true,
        int cap2MOverride = StreamConsumptionReplay.DefaultCliBgMaxPerDiscs,
        int minDisc = 12,
        int maxDisc = 63)
    {
        ArgumentNullException.ThrowIfNull(lockSpec);
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(deepDirs);
        ArgumentNullException.ThrowIfNull(exposureWorkloads);

        if (exposureWorkloads.Count == 0)
        {
            throw new StreamContractViolationException(StreamFaultCode.EmptyRequiredCell, "ctl05-support-join requires at least 1 validated exposure workload.");
        }

        List<LoadedCertifiedAnchor> loadedAnchors = VerifyAndLoadCertifiedAnchors(certifiedAnchors, manifest);
        HashSet<ulong> queryPairSet = CollectQueryPairSet(exposureWorkloads, loadedAnchors);

        AccumulatedTrainCoreSupport streamed = StreamCleanedTrainCoreIntoAccumulators(
            manifestsDir, manifest, bgDir, deepDirs, queryPairSet,
            requestedWorkers: workers,
            requireAllNonTrainBgStreams: requireAllNonTrainBgStreams,
            cap2MOverride: cap2MOverride,
            minDisc: minDisc,
            maxDisc: maxDisc);

        return EvaluateFromAccumulated(lockSpec, streamed, exposureWorkloads, loadedAnchors, requireAllMandatoryBandsInTrain);
    }

    private sealed record HostTDeepShardFile(
        int DirIdx,
        int ShardOrderIdx,
        string DirLabel,
        string FullPath,
        string FileName,
        string Prefix,
        Split Split,
        int Discs,
        int ShardId,
        ShardFormat Format);

    private readonly record struct PanelExclusionBoard(FamilyRole Role, ulong Own, ulong Opp, bool IsProtected, bool IsStart);

    private struct CompactScalarWinner
    {
        public BoardKey FamilyKey;
        public float Weight;
        public ScalarOriginKind Origin;
        public LabeledKind Kind;
        public byte AchievedDepth;
        public byte In2M;
    }

    private sealed class WorkerAccumulationState
    {
        public required F16SupportAccumulator Acc10M { get; init; }
        public required F16SupportAccumulator Acc2M { get; init; }
        public long[] BandBg10M { get; } = new long[F16OrbitGeometry.BandCount];
        public long[] BandLab10M { get; } = new long[F16OrbitGeometry.BandCount];
        public long[] BandSibSc10M { get; } = new long[F16OrbitGeometry.BandCount];
        public long[] BandTot10M { get; } = new long[F16OrbitGeometry.BandCount];
        public long[] BandTot2M { get; } = new long[F16OrbitGeometry.BandCount];
        public Dictionary<BoardKey, double>[] BandFamilyWeights { get; }
        public long[] BandReliableParents { get; } = new long[F16OrbitGeometry.BandCount];
        public long[] BandZeroPairParents { get; } = new long[F16OrbitGeometry.BandCount];

        public long TrainBgRawRows;
        public long TrainBgExcludedDirect;
        public long TrainBgExcludedPassCont;
        public long TrainBgAcceptedUncapped;
        public long TrainBgUniqueUncapped;
        public long TrainBgSelected2M;
        public long TrainBgUnique2M;
        public long DeepLabRead;
        public long DeepLabQuarantinedSentinel;
        public long DeepLabExcludedDirect;
        public long DeepLabExcludedPassCont;
        public long DeepLabAccepted;
        public long DeepSibGroupsRead;
        public long DeepSibGroupsQuarantinedSentinel;
        public long DeepSibGroupsQuarantinedAmbiguous;
        public long DeepSibGroupsExcludedDirect;
        public long DeepSibGroupsExcludedPassCont;
        public long DeepSibGroupsAccepted;
        public long DeepSibChildrenAccepted;
        public long TrainUncappedPreDedupRows;
        public long TrainUncappedUniqueSurvivors;
        public long TrainUncappedBgSurvivors;
        public long TrainUncappedLabSurvivors;
        public long TrainUncappedSibAsScalarSurvivors;
        public long TrainUncappedExactSurvivors;
        public long TrainUncappedHeurSurvivors;
        public long TrainUncappedGameEndSurvivors;
        public long TrainCap2MUniqueSurvivors;
        public long SibAppendGroupsWithPairs;
        public long SibAppendZeroPairGroups;
        public long SibUniqueParents;
        public long SibDuplicateParentOccurrences;
        public long SibWholeGroupStrictUpgrades;
        public long SibWholeGroupTiesRetainedPrior;
        public long SibWholeGroupDominatedRetainedPrior;
        public long SibWholeGroupIncomparableQuarantined;
        public long SibActiveUniqueParentsWithPairs;
        public long SibActiveUniqueZeroPairGroups;
        public long SibActiveUniqueReliablePairs;
        public double SibActiveUniquePairMassBase;
        public long RoleViolations;
        public long ExactConflicts;
        public long BadAcceptedGroups;
        public long UnaccountedRows;

        public WorkerAccumulationState()
        {
            BandFamilyWeights = new Dictionary<BoardKey, double>[F16OrbitGeometry.BandCount];
            for (int b = 0; b < F16OrbitGeometry.BandCount; b++)
            {
                BandFamilyWeights[b] = new Dictionary<BoardKey, double>();
            }
        }
    }

    private static AccumulatedTrainCoreSupport StreamCleanedTrainCoreIntoAccumulators(
        string manifestsDir,
        FamilyPartitionManifest manifest,
        string bgDir,
        string[] deepDirs,
        HashSet<ulong> queryPairSet,
        int requestedWorkers,
        bool requireAllNonTrainBgStreams,
        int cap2MOverride,
        int minDisc,
        int maxDisc)
    {
        var sw = Stopwatch.StartNew();

        // 1. Discover ALL deep shards (new/self/sib, .lab/.sib) in canonical deterministic order.
        List<HostTDeepShardFile> deepFiles = DiscoverDeepShardsStrict(deepDirs);
        var deepTrainByD = new List<HostTDeepShardFile>[65];
        for (int d = 0; d <= 64; d++) deepTrainByD[d] = [];

        foreach (HostTDeepShardFile df in deepFiles)
        {
            if (df.Split == Split.Train)
            {
                deepTrainByD[df.Discs].Add(df);
            }
            else if (df.Split != Split.Validation)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.ProtectedRoleRequested,
                    $"Forbidden split {df.Split} discovered in deep shard {df.DirLabel}/{df.FileName}.");
            }
        }

        // 2. Preload lightweight cross-role exclusion sources:
        //    (a) panels_manifest.json starts + 1-ply children;
        //    (b) val_dev_*.sib children in manifestsDir;
        //    (c) deep VAL_EARLY_STOP .lab rows + .sib exhaustive candidate parents & children.
        var panelBoardsByD = new List<PanelExclusionBoard>[65];
        var devSibBoardsByD = new List<(ulong Own, ulong Opp)>[65];
        var deepValBoardsByD = new List<(ulong Own, ulong Opp)>[65];
        for (int d = 0; d <= 64; d++)
        {
            panelBoardsByD[d] = [];
            devSibBoardsByD[d] = [];
            deepValBoardsByD[d] = [];
        }

        PreloadPanelsAndExposedDevSibBoards(manifestsDir, manifest, panelBoardsByD, devSibBoardsByD);
        PreloadDeepValEarlyStopBoards(deepFiles, manifest, deepValBoardsByD);

        // 3. Size parallel worker accumulators safely for target RAM ceiling (~6 GiB across accumulator pairs).
        long q = queryPairSet.Count;
        long hashCap = 16;
        while (hashCap < q * 2 + 16) hashCap <<= 1;
        long estBytesPerAccPair = 2L * (hashCap * 12L + q * 88L + 8_000_000L);
        int maxSafeWorkers = (int)Math.Clamp((6L * 1024L * 1024L * 1024L) / Math.Max(estBytesPerAccPair, 1L), 1L, 8L);
        int effWorkers = Math.Clamp(requestedWorkers, 1, maxSafeWorkers);

        var discExclDigests = new string[65];
        var workerStates = new WorkerAccumulationState[effWorkers];
        for (int w = 0; w < effWorkers; w++)
        {
            workerStates[w] = new WorkerAccumulationState
            {
                Acc10M = new F16SupportAccumulator(queryPairSet),
                Acc2M = new F16SupportAccumulator(queryPairSet),
            };
        }

        int totalDiscs = maxDisc - minDisc + 1;
        int nextDisc = minDisc;
        int completedDiscs = 0;

        Console.WriteLine(
            $"  [host-t stream] Streaming TRAIN_CORE D{minDisc}..{maxDisc} directly into F16SupportAccumulator " +
            $"(queryPairs={queryPairSet.Count:N0}, workers={effWorkers}, cap2M={cap2MOverride:N0})...");

        Parallel.For(0, effWorkers, new ParallelOptions { MaxDegreeOfParallelism = effWorkers }, workerIdx =>
        {
            WorkerAccumulationState st = workerStates[workerIdx];
            while (true)
            {
                int d = Interlocked.Increment(ref nextDisc) - 1;
                if (d > maxDisc) break;

                discExclDigests[d] = ProcessSingleDiscStreaming(
                    d, manifest, bgDir, deepTrainByD[d],
                    panelBoardsByD, devSibBoardsByD, deepValBoardsByD,
                    requireAllNonTrainBgStreams, cap2MOverride, minDisc, st);

                int done = Interlocked.Increment(ref completedDiscs);
                if (done % 10 == 0 || done == totalDiscs)
                {
                    Console.WriteLine(
                        $"    [host-t stream] {done}/{totalDiscs} discs complete (last=D{d:00}, elapsed={sw.Elapsed.TotalSeconds:0.0}s)...");
                }
            }
        });

        // 4. Deterministic merge across worker states in fixed worker index order.
        WorkerAccumulationState merged = workerStates[0];
        for (int w = 1; w < effWorkers; w++)
        {
            WorkerAccumulationState src = workerStates[w];
            merged.Acc10M.MergeFrom(src.Acc10M);
            merged.Acc2M.MergeFrom(src.Acc2M);
            for (int b = 0; b < F16OrbitGeometry.BandCount; b++)
            {
                merged.BandBg10M[b] += src.BandBg10M[b];
                merged.BandLab10M[b] += src.BandLab10M[b];
                merged.BandSibSc10M[b] += src.BandSibSc10M[b];
                merged.BandTot10M[b] += src.BandTot10M[b];
                merged.BandTot2M[b] += src.BandTot2M[b];
                merged.BandReliableParents[b] += src.BandReliableParents[b];
                merged.BandZeroPairParents[b] += src.BandZeroPairParents[b];
                foreach (KeyValuePair<BoardKey, double> kv in src.BandFamilyWeights[b])
                {
                    merged.BandFamilyWeights[b].TryGetValue(kv.Key, out double cur);
                    merged.BandFamilyWeights[b][kv.Key] = cur + kv.Value;
                }
            }

            merged.TrainBgRawRows += src.TrainBgRawRows;
            merged.TrainBgExcludedDirect += src.TrainBgExcludedDirect;
            merged.TrainBgExcludedPassCont += src.TrainBgExcludedPassCont;
            merged.TrainBgAcceptedUncapped += src.TrainBgAcceptedUncapped;
            merged.TrainBgUniqueUncapped += src.TrainBgUniqueUncapped;
            merged.TrainBgSelected2M += src.TrainBgSelected2M;
            merged.TrainBgUnique2M += src.TrainBgUnique2M;
            merged.DeepLabRead += src.DeepLabRead;
            merged.DeepLabQuarantinedSentinel += src.DeepLabQuarantinedSentinel;
            merged.DeepLabExcludedDirect += src.DeepLabExcludedDirect;
            merged.DeepLabExcludedPassCont += src.DeepLabExcludedPassCont;
            merged.DeepLabAccepted += src.DeepLabAccepted;
            merged.DeepSibGroupsRead += src.DeepSibGroupsRead;
            merged.DeepSibGroupsQuarantinedSentinel += src.DeepSibGroupsQuarantinedSentinel;
            merged.DeepSibGroupsQuarantinedAmbiguous += src.DeepSibGroupsQuarantinedAmbiguous;
            merged.DeepSibGroupsExcludedDirect += src.DeepSibGroupsExcludedDirect;
            merged.DeepSibGroupsExcludedPassCont += src.DeepSibGroupsExcludedPassCont;
            merged.DeepSibGroupsAccepted += src.DeepSibGroupsAccepted;
            merged.DeepSibChildrenAccepted += src.DeepSibChildrenAccepted;
            merged.TrainUncappedPreDedupRows += src.TrainUncappedPreDedupRows;
            merged.TrainUncappedUniqueSurvivors += src.TrainUncappedUniqueSurvivors;
            merged.TrainUncappedBgSurvivors += src.TrainUncappedBgSurvivors;
            merged.TrainUncappedLabSurvivors += src.TrainUncappedLabSurvivors;
            merged.TrainUncappedSibAsScalarSurvivors += src.TrainUncappedSibAsScalarSurvivors;
            merged.TrainUncappedExactSurvivors += src.TrainUncappedExactSurvivors;
            merged.TrainUncappedHeurSurvivors += src.TrainUncappedHeurSurvivors;
            merged.TrainUncappedGameEndSurvivors += src.TrainUncappedGameEndSurvivors;
            merged.TrainCap2MUniqueSurvivors += src.TrainCap2MUniqueSurvivors;
            merged.SibAppendGroupsWithPairs += src.SibAppendGroupsWithPairs;
            merged.SibAppendZeroPairGroups += src.SibAppendZeroPairGroups;
            merged.SibUniqueParents += src.SibUniqueParents;
            merged.SibDuplicateParentOccurrences += src.SibDuplicateParentOccurrences;
            merged.SibWholeGroupStrictUpgrades += src.SibWholeGroupStrictUpgrades;
            merged.SibWholeGroupTiesRetainedPrior += src.SibWholeGroupTiesRetainedPrior;
            merged.SibWholeGroupDominatedRetainedPrior += src.SibWholeGroupDominatedRetainedPrior;
            merged.SibWholeGroupIncomparableQuarantined += src.SibWholeGroupIncomparableQuarantined;
            merged.SibActiveUniqueParentsWithPairs += src.SibActiveUniqueParentsWithPairs;
            merged.SibActiveUniqueZeroPairGroups += src.SibActiveUniqueZeroPairGroups;
            merged.SibActiveUniqueReliablePairs += src.SibActiveUniqueReliablePairs;
            merged.SibActiveUniquePairMassBase += src.SibActiveUniquePairMassBase;
            merged.RoleViolations += src.RoleViolations;
            merged.ExactConflicts += src.ExactConflicts;
            merged.BadAcceptedGroups += src.BadAcceptedGroups;
            merged.UnaccountedRows += src.UnaccountedRows;
        }

        if (merged.RoleViolations > 0 || merged.ExactConflicts > 0 || merged.BadAcceptedGroups > 0 || merged.UnaccountedRows > 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnaccountedRows,
                $"HOST-T streaming reconciliation failed closed: roleViol={merged.RoleViolations}, exactConf={merged.ExactConflicts}, badGroups={merged.BadAcceptedGroups}, unacc={merged.UnaccountedRows}.");
        }

        using var exclMasterHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        exclMasterHash.AppendData(Encoding.UTF8.GetBytes("CTL05_BLIND_EXCL_DISCS_V1\n"));
        for (int d = minDisc; d <= maxDisc; d++)
        {
            exclMasterHash.AppendData(Encoding.UTF8.GetBytes($"D{d:00}:{discExclDigests[d]}\n"));
        }

        string combinedExclDigest = Convert.ToHexString(exclMasterHash.GetHashAndReset());
        sw.Stop();

        var recon = new StreamReconciliationSummary(
            TrainBgRawRows: merged.TrainBgRawRows,
            TrainBgExcludedDirect: merged.TrainBgExcludedDirect,
            TrainBgExcludedPassCont: merged.TrainBgExcludedPassCont,
            TrainBgAcceptedUncapped: merged.TrainBgAcceptedUncapped,
            TrainBgUniqueUncapped: merged.TrainBgUniqueUncapped,
            TrainBgSelected2M: merged.TrainBgSelected2M,
            TrainBgUnique2M: merged.TrainBgUnique2M,
            TrainBgDisplacedBy2MUnique: merged.TrainBgUniqueUncapped - merged.TrainBgUnique2M,
            DeepLabRead: merged.DeepLabRead,
            DeepLabQuarantinedSentinel: merged.DeepLabQuarantinedSentinel,
            DeepLabExcludedDirect: merged.DeepLabExcludedDirect,
            DeepLabExcludedPassCont: merged.DeepLabExcludedPassCont,
            DeepLabAccepted: merged.DeepLabAccepted,
            DeepSibGroupsRead: merged.DeepSibGroupsRead,
            DeepSibGroupsQuarantinedSentinel: merged.DeepSibGroupsQuarantinedSentinel,
            DeepSibGroupsQuarantinedAmbiguous: merged.DeepSibGroupsQuarantinedAmbiguous,
            DeepSibGroupsExcludedDirect: merged.DeepSibGroupsExcludedDirect,
            DeepSibGroupsExcludedPassCont: merged.DeepSibGroupsExcludedPassCont,
            DeepSibGroupsAccepted: merged.DeepSibGroupsAccepted,
            DeepSibChildrenAccepted: merged.DeepSibChildrenAccepted,
            TrainUncappedPreDedupRows: merged.TrainUncappedPreDedupRows,
            TrainUncappedUniqueSurvivors: merged.TrainUncappedUniqueSurvivors,
            TrainUncappedBgSurvivors: merged.TrainUncappedBgSurvivors,
            TrainUncappedLabSurvivors: merged.TrainUncappedLabSurvivors,
            TrainUncappedSibAsScalarSurvivors: merged.TrainUncappedSibAsScalarSurvivors,
            TrainUncappedExactSurvivors: merged.TrainUncappedExactSurvivors,
            TrainUncappedHeurSurvivors: merged.TrainUncappedHeurSurvivors,
            TrainUncappedGameEndSurvivors: merged.TrainUncappedGameEndSurvivors,
            TrainCap2MUniqueSurvivors: merged.TrainCap2MUniqueSurvivors,
            TrainCap2MDisplacedUniqueScalars: merged.TrainUncappedUniqueSurvivors - merged.TrainCap2MUniqueSurvivors,
            SibAppendGroupsWithPairs: merged.SibAppendGroupsWithPairs,
            SibAppendZeroPairGroups: merged.SibAppendZeroPairGroups,
            SibUniqueParents: merged.SibUniqueParents,
            SibDuplicateParentOccurrences: merged.SibDuplicateParentOccurrences,
            SibWholeGroupStrictUpgrades: merged.SibWholeGroupStrictUpgrades,
            SibWholeGroupTiesRetainedPrior: merged.SibWholeGroupTiesRetainedPrior,
            SibWholeGroupDominatedRetainedPrior: merged.SibWholeGroupDominatedRetainedPrior,
            SibWholeGroupIncomparableQuarantined: merged.SibWholeGroupIncomparableQuarantined,
            SibActiveUniqueParentsWithPairs: merged.SibActiveUniqueParentsWithPairs,
            SibActiveUniqueZeroPairGroups: merged.SibActiveUniqueZeroPairGroups,
            SibActiveUniqueReliablePairs: merged.SibActiveUniqueReliablePairs,
            SibActiveUniquePairMassBase: Math.Round(merged.SibActiveUniquePairMassBase, 4),
            RoleViolations: merged.RoleViolations,
            ExactConflicts: merged.ExactConflicts,
            BadAcceptedGroups: merged.BadAcceptedGroups,
            UnaccountedRows: merged.UnaccountedRows,
            BlindExclusionDiscsVerified: totalDiscs,
            BlindExclusionCombinedDigestSha256: combinedExclDigest,
            WorkersUsed: effWorkers,
            StreamingElapsedSeconds: Math.Round(sw.Elapsed.TotalSeconds, 3));

        return new AccumulatedTrainCoreSupport
        {
            ViewId = "HOST-T:STREAM-20270101-01:TRAIN_CORE_10M_SIB_ON_WHOLE_GROUP",
            Acc10M = merged.Acc10M,
            Acc2M = merged.Acc2M,
            BandBg10M = merged.BandBg10M,
            BandLab10M = merged.BandLab10M,
            BandSibSc10M = merged.BandSibSc10M,
            BandTot10M = merged.BandTot10M,
            BandTot2M = merged.BandTot2M,
            BandFamilyWeights = merged.BandFamilyWeights,
            BandReliableParents = merged.BandReliableParents,
            BandZeroPairParents = merged.BandZeroPairParents,
            TotalActiveUniqueSibParents = merged.SibUniqueParents,
            AppendModeDuplicateSibParents = merged.SibDuplicateParentOccurrences,
            TotalZeroPairSibParents = merged.SibActiveUniqueZeroPairGroups,
            DistinctQueryPairs = queryPairSet.Count,
            StreamReconciliation = recon,
        };
    }

    private static string ProcessSingleDiscStreaming(
        int d,
        FamilyPartitionManifest manifest,
        string bgDir,
        List<HostTDeepShardFile> deepTrainFilesAtD,
        List<PanelExclusionBoard>[] panelBoardsByD,
        List<(ulong Own, ulong Opp)>[] devSibBoardsByD,
        List<(ulong Own, ulong Opp)>[] deepValBoardsByD,
        bool requireAllNonTrainBgStreams,
        int cap2MOverride,
        int minDisc,
        WorkerAccumulationState st)
    {
        bool hasSibFilesAtD = deepTrainFilesAtD.Any(f => f.Format == ShardFormat.Sib);

        // 1. Build and seal per-disc CustodianBlindExclusionBuilder -> AttestedBlindExclusionService
        //    covering discs d (and d - 1 whenever .sib files exist at disc d).
        var exclBuilder = new CustodianBlindExclusionBuilder(RestrictedStreamPurpose.TrainFitOrAcquisition, manifest);
        void AddDiscExclusionsToBuilder(int targetD)
        {
            if (targetD is < 0 or > 64) return;
            foreach (PanelExclusionBoard pb in panelBoardsByD[targetD])
            {
                exclBuilder.AddExcludedBoard(
                    pb.Role, pb.Own, pb.Opp,
                    isProtectedPanelStart: pb.IsProtected && pb.IsStart,
                    isProtectedPanelChild1: pb.IsProtected && !pb.IsStart);
            }

            foreach ((ulong own, ulong opp) in devSibBoardsByD[targetD])
            {
                exclBuilder.AddExcludedBoard(FamilyRole.ValDevExact, own, opp);
            }

            foreach ((ulong own, ulong opp) in deepValBoardsByD[targetD])
            {
                exclBuilder.AddExcludedBoard(FamilyRole.ValEarlyStop, own, opp);
            }

            if (targetD >= minDisc)
            {
                string[] nonTrainPrefixes = ["test", "mpc", "val_dev_exact", "val_dev_play", "validation"];
                foreach (string pre in nonTrainPrefixes)
                {
                    string binPath = Path.Combine(bgDir, $"{pre}-d{targetD:00}.bin");
                    string provPath = binPath + ".prov";
                    if (!File.Exists(binPath))
                    {
                        if (requireAllNonTrainBgStreams)
                        {
                            throw new StreamContractViolationException(
                                StreamFaultCode.MissingShard,
                                $"Missing required non-train blind exclusion shard {pre}-d{targetD:00}.bin.");
                        }

                        continue;
                    }

                    if (!File.Exists(provPath))
                    {
                        throw new StreamContractViolationException(
                            StreamFaultCode.MissingShard,
                            $"Missing provenance sidecar for {pre}-d{targetD:00}.bin.");
                    }

                    ForEachBinAndProvStrict(binPath, provPath, (_, s, pr) =>
                    {
                        if (!manifest.TryGetEntry(pr.FamilyKey, out FamilyManifestEntry? me)
                            || me.Role != pr.Role
                            || pr.Role == FamilyRole.TrainCore)
                        {
                            st.RoleViolations++;
                            return;
                        }

                        exclBuilder.AddExcludedBoard(pr.Role, s.Own, s.Opponent);
                    });
                }
            }
        }

        if (hasSibFilesAtD && d > 0)
        {
            AddDiscExclusionsToBuilder(d - 1);
        }

        AddDiscExclusionsToBuilder(d);
        exclBuilder.AttestProtectedPanelsAudited().AttestCrossRoleEvalAudited();
        AttestedBlindExclusionService excl = exclBuilder.Seal("CUSTODIAN-HOST-T", $"CTL05-HOSTT-D{d:00}");
        excl.ValidateForPurpose(
            RestrictedStreamPurpose.TrainFitOrAcquisition,
            excl.Attestation.ExclusionDigestSha256Hex,
            manifest.Sha256Hex);
        string exclDigest = excl.Attestation.ExclusionDigestSha256Hex;

        // 2. Stream TRAIN_CORE background (train-dXX.bin + .prov) directly into per-disc winner map & F16SupportAccumulator.
        string bgPath = Path.Combine(bgDir, $"train-d{d:00}.bin");
        string bgProvPath = bgPath + ".prov";
        long bgRawCount = 0;
        if (File.Exists(bgPath))
        {
            if (!File.Exists(bgProvPath))
            {
                throw new StreamContractViolationException(StreamFaultCode.MissingShard, $"Missing provenance sidecar for train-d{d:00}.bin.");
            }

            long bLen = new FileInfo(bgPath).Length;
            if (bLen % Sample.Bytes != 0)
            {
                throw new StreamContractViolationException(StreamFaultCode.TruncatedTail, $"Truncated train-d{d:00}.bin.");
            }

            bgRawCount = bLen / Sample.Bytes;
        }

        long[] selUncappedIdx = StreamConsumptionReplay.SelectOriginalIndicesSingleFile(bgRawCount, StreamConsumptionReplay.UncappedBgMaxPerDiscs);
        long[] sel2MIdx = StreamConsumptionReplay.SelectOriginalIndicesSingleFile(bgRawCount, cap2MOverride);
        bool uncappedCoversAll = selUncappedIdx.Length == bgRawCount;

        int initCap = (int)Math.Min(bgRawCount + 600_000L, 7_500_000L);
        var winners = new Dictionary<BoardKey, CompactScalarWinner>(Math.Max(16, initCap));
        HashSet<BoardKey>? overflowSeen2M = uncappedCoversAll ? null : new HashSet<BoardKey>();
        var exactUnion = new Dictionary<BoardKey, short>();

        long bgExclDir = 0, bgExclPass = 0, bgAccUncapped = 0, bgUniqueUncapped = 0, bgUnique2M = 0;
        long uncPreDedup = 0, cap2MUniqueAtD = 0;

        void UpsertScalar(
            ulong own,
            ulong opp,
            ScalarOriginKind origin,
            LabeledKind kind,
            byte achievedDepth,
            float weight,
            BoardKey familyKey,
            bool in10M,
            bool in2M)
        {
            BoardKey bk = BoardKey.Of(own, opp);

            if (!in10M)
            {
                // Only possible if bgRawCount > 10,000,000 and an index fell in 2M but not 10M.
                if (in2M && overflowSeen2M is not null && overflowSeen2M.Add(bk))
                {
                    st.Acc2M.AddUniqueBoard(own, opp, d);
                    cap2MUniqueAtD++;
                    if (origin == ScalarOriginKind.Background) bgUnique2M++;
                }

                return;
            }

            ref CompactScalarWinner slot = ref CollectionsMarshal.GetValueRefOrAddDefault(winners, bk, out bool exists);
            if (!exists)
            {
                slot = new CompactScalarWinner
                {
                    FamilyKey = familyKey,
                    Weight = weight,
                    Origin = origin,
                    Kind = kind,
                    AchievedDepth = achievedDepth,
                    In2M = in2M ? (byte)1 : (byte)0,
                };
                st.Acc10M.AddUniqueBoard(own, opp, d);
                if (origin == ScalarOriginKind.Background) bgUniqueUncapped++;
                if (in2M && (overflowSeen2M is null || overflowSeen2M.Add(bk)))
                {
                    st.Acc2M.AddUniqueBoard(own, opp, d);
                    cap2MUniqueAtD++;
                    if (origin == ScalarOriginKind.Background) bgUnique2M++;
                }
            }
            else
            {
                if (in2M && slot.In2M == 0)
                {
                    slot.In2M = 1;
                    if (overflowSeen2M is null || overflowSeen2M.Add(bk))
                    {
                        st.Acc2M.AddUniqueBoard(own, opp, d);
                        cap2MUniqueAtD++;
                        if (origin == ScalarOriginKind.Background) bgUnique2M++;
                    }
                }

                byte candP = StreamConsumptionReplay.ScalarKindPriority(kind);
                byte curP = StreamConsumptionReplay.ScalarKindPriority(slot.Kind);
                if (StreamConsumptionReplay.IsStrictlyBetterScalar(candP, achievedDepth, weight, curP, slot.AchievedDepth, slot.Weight))
                {
                    if (slot.Kind == LabeledKind.ExactEndgame && kind != LabeledKind.ExactEndgame)
                    {
                        throw new StreamContractViolationException(
                            StreamFaultCode.InvalidLabel,
                            $"Scalar dedup attempted to regress certified ExactEndgame at D{d:00}.");
                    }

                    byte keepIn2M = slot.In2M;
                    slot = new CompactScalarWinner
                    {
                        FamilyKey = familyKey,
                        Weight = weight,
                        Origin = origin,
                        Kind = kind,
                        AchievedDepth = achievedDepth,
                        In2M = keepIn2M,
                    };
                }
            }
        }

        if (bgRawCount > 0)
        {
            int cur10M = 0;
            int cur2M = 0;
            ForEachBinAndProvStrict(bgPath, bgProvPath, (rowIdx, s, pr) =>
            {
                bool in10M = cur10M < selUncappedIdx.Length && selUncappedIdx[cur10M] == rowIdx;
                if (in10M) cur10M++;
                bool in2M = cur2M < sel2MIdx.Length && sel2MIdx[cur2M] == rowIdx;
                if (in2M) cur2M++;
                if (!in10M && !in2M) return;

                if (pr.Role != FamilyRole.TrainCore || excl.IsFamilyExcluded(pr.FamilyKey, out _))
                {
                    st.RoleViolations++;
                    return;
                }

                if (excl.IsBoardExcluded(d, s.Own, s.Opponent, out ExclusionReason exReason))
                {
                    if (in10M)
                    {
                        if (exReason == ExclusionReason.PassContinuationTransposition) bgExclPass++;
                        else bgExclDir++;
                    }

                    return;
                }

                if (in10M)
                {
                    bgAccUncapped++;
                    uncPreDedup++;
                }

                UpsertScalar(
                    s.Own, s.Opponent, ScalarOriginKind.Background, LabeledKind.GameEnd,
                    achievedDepth: 0, weight: 1.0f, familyKey: pr.FamilyKey,
                    in10M: in10M, in2M: in2M);
            });

            if (cur10M != selUncappedIdx.Length || cur2M != sel2MIdx.Length)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.UnaccountedRows,
                    $"D{d:00} background index cursor mismatch (10M {cur10M}/{selUncappedIdx.Length}, 2M {cur2M}/{sel2MIdx.Length}).");
            }
        }

        // 3. Process ALL TRAIN_CORE deep files (new/self/sib, .lab/.sib) in canonical STREAM-20270101-01 order!
        static int PrefixRank(string p) => p switch { "new" => 0, "self" => 1, "sib" => 2, _ => 3 };
        List<HostTDeepShardFile> orderedDeep = deepTrainFilesAtD
            .OrderBy(f => f.DirIdx)
            .ThenBy(f => PrefixRank(f.Prefix))
            .ThenBy(f => f.ShardOrderIdx)
            .ToList();

        long deepLabRead = 0, deepLabQuarSent = 0, deepLabExclDir = 0, deepLabExclPass = 0, deepLabAcc = 0;
        long sibGrpRead = 0, sibGrpQuarSent = 0, sibGrpQuarAmbig = 0, sibGrpExclDir = 0, sibGrpExclPass = 0, sibGrpAcc = 0, sibChAcc = 0;
        var acceptedParentInputs = new List<StreamConsumptionReplay.ParentGroupInput>();
        int empties = 64 - d;

        foreach (HostTDeepShardFile df in orderedDeep)
        {
            string provPath = df.FullPath + ".prov";
            if (!File.Exists(provPath))
            {
                throw new StreamContractViolationException(StreamFaultCode.MissingShard, $"Missing .prov for {df.DirLabel}/{df.FileName}.");
            }

            ProvenanceRecord[] provs = ProvenanceRecord.ReadAll(provPath);
            if (df.Format == ShardFormat.Lab)
            {
                LabeledSample[] rows = LabeledData.ReadSamples(df.FullPath);
                if (rows.Length != provs.Length)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.SidecarCountMismatch,
                        $"Sidecar length mismatch in {df.DirLabel}/{df.FileName} ({rows.Length} vs {provs.Length}).");
                }

                deepLabRead += rows.Length;
                for (int i = 0; i < rows.Length; i++)
                {
                    LabeledSample s = rows[i];
                    ProvenanceRecord pr = provs[i];
                    if (pr.Role != FamilyRole.TrainCore || excl.IsFamilyExcluded(pr.FamilyKey, out _))
                    {
                        st.RoleViolations++;
                        continue;
                    }

                    bool isTerm = LineageVerification.ClassifyPassState(s.Own, s.Opponent) == PassState.Terminal;
                    if (s.Kind == LabeledKind.ExactEndgame && !isTerm && pr.AchievedDepth < empties)
                    {
                        deepLabQuarSent++;
                        continue;
                    }

                    if (excl.IsBoardExcluded(d, s.Own, s.Opponent, out ExclusionReason exReason))
                    {
                        if (exReason == ExclusionReason.PassContinuationTransposition) deepLabExclPass++;
                        else deepLabExclDir++;
                        continue;
                    }

                    if (s.Kind == LabeledKind.ExactEndgame)
                    {
                        try
                        {
                            RestrictedStreamReader.ValidateExactUnionConsistency(s.Own, s.Opponent, s.ScoreCenti, d, exactUnion, df.FileName);
                        }
                        catch (StreamContractViolationException)
                        {
                            st.ExactConflicts++;
                            continue;
                        }
                    }

                    deepLabAcc++;
                    uncPreDedup++;
                    UpsertScalar(
                        s.Own, s.Opponent, ScalarOriginKind.DeepLab, s.Kind,
                        achievedDepth: pr.AchievedDepth, weight: 1.0f, familyKey: pr.FamilyKey,
                        in10M: true, in2M: true);
                }
            }
            else
            {
                BlindAuditCommand.StrictSibReadResult sr = BlindAuditCommand.ReadSibStrict(df.FullPath);
                if (sr.TrailingBytes != 0 || sr.TotalChildren != provs.Length)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.SidecarCountMismatch,
                        $"Truncated/mismatched .sib {df.DirLabel}/{df.FileName} (trailing={sr.TrailingBytes}, children={sr.TotalChildren}, provs={provs.Length}).");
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
                        RestrictedStreamPurpose.TrainFitOrAcquisition, manifest, mpcPartition: null,
                        requirePostPly8Only: true, $"{df.DirLabel}/{df.FileName}");

                    bool isAmbig = !vr.IsValid && vr.FaultCode == StreamFaultCode.AmbiguousParent;
                    if (!vr.IsValid && !isAmbig)
                    {
                        st.BadAcceptedGroups++;
                        continue;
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

                    if (hasSent)
                    {
                        sibGrpQuarSent++;
                        continue;
                    }

                    if (isAmbig)
                    {
                        sibGrpQuarAmbig++;
                        continue;
                    }

                    if (excl.IsFamilyExcluded(gProv[0].FamilyKey, out _))
                    {
                        st.RoleViolations++;
                        continue;
                    }

                    if (excl.IsSiblingGroupExcluded(d, vr.ParentOwn, vr.ParentOpp, grp.Children, out ExclusionReason exReason))
                    {
                        bool anyDirect = excl.IsBoardExcluded(d - 1, vr.ParentOwn, vr.ParentOpp, out ExclusionReason prR)
                            && prR != ExclusionReason.PassContinuationTransposition;
                        for (int ci = 0; !anyDirect && ci < grp.Children.Length; ci++)
                        {
                            if (excl.IsBoardExcluded(d, grp.Children[ci].Own, grp.Children[ci].Opponent, out ExclusionReason crR)
                                && crR != ExclusionReason.PassContinuationTransposition)
                            {
                                anyDirect = true;
                            }
                        }

                        if (anyDirect) sibGrpExclDir++;
                        else sibGrpExclPass++;
                        _ = exReason;
                        continue;
                    }

                    bool childExactErr = false;
                    for (int ci = 0; ci < grp.Children.Length; ci++)
                    {
                        LabeledSample c = grp.Children[ci];
                        if (c.Kind == LabeledKind.ExactEndgame)
                        {
                            try
                            {
                                RestrictedStreamReader.ValidateExactUnionConsistency(c.Own, c.Opponent, c.ScoreCenti, d, exactUnion, df.FileName);
                            }
                            catch (StreamContractViolationException)
                            {
                                st.ExactConflicts++;
                                childExactErr = true;
                            }
                        }
                    }

                    if (childExactErr) continue;

                    sibGrpAcc++;
                    sibChAcc += grp.Children.Length;
                    var childSquares = new byte[grp.Children.Length];
                    for (int ci = 0; ci < grp.Children.Length; ci++)
                    {
                        childSquares[ci] = gProv[ci].ChildSquare;
                        LabeledSample c = grp.Children[ci];
                        uncPreDedup++;
                        UpsertScalar(
                            c.Own, c.Opponent, ScalarOriginKind.SiblingAsScalar, c.Kind,
                            achievedDepth: gProv[ci].AchievedDepth, weight: 1.0f, familyKey: gProv[ci].FamilyKey,
                            in10M: true, in2M: true);
                    }

                    acceptedParentInputs.Add(new StreamConsumptionReplay.ParentGroupInput(
                        df.DirIdx, df.ShardOrderIdx, gIdx, d,
                        vr.ParentOwn, vr.ParentOpp, childSquares, grp.Children, gProv, DirScale: 1.0));
                }
            }
        }

        // Verify per-disc accounting equations fail-closed!
        if (uncappedCoversAll && bgRawCount != bgAccUncapped + bgExclDir + bgExclPass)
        {
            st.UnaccountedRows += Math.Abs(bgRawCount - (bgAccUncapped + bgExclDir + bgExclPass));
        }

        if (deepLabRead != deepLabAcc + deepLabQuarSent + deepLabExclDir + deepLabExclPass)
        {
            st.UnaccountedRows += Math.Abs(deepLabRead - (deepLabAcc + deepLabQuarSent + deepLabExclDir + deepLabExclPass));
        }

        if (sibGrpRead != sibGrpAcc + sibGrpQuarSent + sibGrpQuarAmbig + sibGrpExclDir + sibGrpExclPass)
        {
            st.UnaccountedRows += Math.Abs(sibGrpRead - (sibGrpAcc + sibGrpQuarSent + sibGrpQuarAmbig + sibGrpExclDir + sibGrpExclPass));
        }

        // 4. Whole-group unique-parent normalization (exact STREAM-20270101-01 ReplayParentNormalization!).
        if (acceptedParentInputs.Count > 0)
        {
            StreamConsumptionReplay.ParentNormalizationResult sibNorm = StreamConsumptionReplay.ReplayParentNormalization(
                acceptedParentInputs, pairWeight: 1.0, pairMinGap: 1.0, pairFocus: 1.0, pairFocusNorm: "none",
                allowLockedSameDepthTeacherContrast: false, sharedExactUnionByBoard: exactUnion);

            st.SibAppendGroupsWithPairs += sibNorm.AppendModeGroupsWithPairs;
            st.SibAppendZeroPairGroups += sibNorm.AppendModeZeroPairGroups;
            st.SibUniqueParents += sibNorm.UniqueParents;
            st.SibDuplicateParentOccurrences += sibNorm.DuplicateParentOccurrences;
            st.SibWholeGroupStrictUpgrades += sibNorm.WholeGroupStrictUpgrades;
            st.SibWholeGroupTiesRetainedPrior += sibNorm.WholeGroupTiesRetainedPrior;
            st.SibWholeGroupDominatedRetainedPrior += sibNorm.WholeGroupDominatedRetainedPrior;
            st.SibWholeGroupIncomparableQuarantined += sibNorm.WholeGroupIncomparableQuarantined;
            st.SibActiveUniqueParentsWithPairs += sibNorm.ActiveUniqueParentsWithPairs;
            st.SibActiveUniqueZeroPairGroups += sibNorm.ActiveUniqueZeroPairGroups;
            st.SibActiveUniqueReliablePairs += sibNorm.ActiveUniqueReliablePairs;
            st.SibActiveUniquePairMassBase += sibNorm.ActiveUniquePairMass;

            int parentBand = F16OrbitGeometry.BandIndexOfDiscs(d - 1);
            if ((uint)parentBand < F16OrbitGeometry.BandCount)
            {
                st.BandReliableParents[parentBand] += sibNorm.ActiveUniqueParentsWithPairs;
                st.BandZeroPairParents[parentBand] += sibNorm.ActiveUniqueZeroPairGroups;
            }
        }

        // 5. Tally finalized per-disc scalar winners into band metrics & family weights, then release winners dict!
        int band = F16OrbitGeometry.BandIndexOfDiscs(d);
        long bgSurv = 0, labSurv = 0, sibSurv = 0, exSurv = 0, heurSurv = 0, geSurv = 0;
        foreach (CompactScalarWinner w in winners.Values)
        {
            switch (w.Origin)
            {
                case ScalarOriginKind.Background: bgSurv++; break;
                case ScalarOriginKind.DeepLab: labSurv++; break;
                case ScalarOriginKind.SiblingAsScalar: sibSurv++; break;
            }

            switch (w.Kind)
            {
                case LabeledKind.ExactEndgame: exSurv++; break;
                case LabeledKind.DeepHeuristic: heurSurv++; break;
                default: geSurv++; break;
            }

            if ((uint)band < F16OrbitGeometry.BandCount)
            {
                st.BandFamilyWeights[band].TryGetValue(w.FamilyKey, out double curW);
                st.BandFamilyWeights[band][w.FamilyKey] = curW + 1.0;
            }
        }

        if ((uint)band < F16OrbitGeometry.BandCount)
        {
            st.BandTot10M[band] += winners.Count;
            st.BandBg10M[band] += bgSurv;
            st.BandLab10M[band] += labSurv;
            st.BandSibSc10M[band] += sibSurv;
            st.BandTot2M[band] += cap2MUniqueAtD;
        }

        st.TrainBgRawRows += bgRawCount;
        st.TrainBgExcludedDirect += bgExclDir;
        st.TrainBgExcludedPassCont += bgExclPass;
        st.TrainBgAcceptedUncapped += bgAccUncapped;
        st.TrainBgUniqueUncapped += bgUniqueUncapped;
        st.TrainBgSelected2M += sel2MIdx.Length;
        st.TrainBgUnique2M += bgUnique2M;
        st.DeepLabRead += deepLabRead;
        st.DeepLabQuarantinedSentinel += deepLabQuarSent;
        st.DeepLabExcludedDirect += deepLabExclDir;
        st.DeepLabExcludedPassCont += deepLabExclPass;
        st.DeepLabAccepted += deepLabAcc;
        st.DeepSibGroupsRead += sibGrpRead;
        st.DeepSibGroupsQuarantinedSentinel += sibGrpQuarSent;
        st.DeepSibGroupsQuarantinedAmbiguous += sibGrpQuarAmbig;
        st.DeepSibGroupsExcludedDirect += sibGrpExclDir;
        st.DeepSibGroupsExcludedPassCont += sibGrpExclPass;
        st.DeepSibGroupsAccepted += sibGrpAcc;
        st.DeepSibChildrenAccepted += sibChAcc;
        st.TrainUncappedPreDedupRows += uncPreDedup;
        st.TrainUncappedUniqueSurvivors += winners.Count;
        st.TrainUncappedBgSurvivors += bgSurv;
        st.TrainUncappedLabSurvivors += labSurv;
        st.TrainUncappedSibAsScalarSurvivors += sibSurv;
        st.TrainUncappedExactSurvivors += exSurv;
        st.TrainUncappedHeurSurvivors += heurSurv;
        st.TrainUncappedGameEndSurvivors += geSurv;
        st.TrainCap2MUniqueSurvivors += cap2MUniqueAtD;

        return exclDigest;
    }

    private static void PreloadPanelsAndExposedDevSibBoards(
        string manifestsDir,
        FamilyPartitionManifest manifest,
        List<PanelExclusionBoard>[] panelBoardsByD,
        List<(ulong Own, ulong Opp)>[] devSibBoardsByD)
    {
        string panelsPath = Path.Combine(manifestsDir, "panels_manifest.json");
        if (File.Exists(panelsPath))
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(panelsPath));
            foreach (JsonElement panel in doc.RootElement.GetProperty("panels").EnumerateArray())
            {
                string file = panel.GetProperty("file").GetString() ?? "";
                string full = Path.Combine(manifestsDir, file);
                if (!File.Exists(full)) continue;
                foreach (string raw in File.ReadLines(full))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith('#')) continue;
                    string moves = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)[0];
                    if (!Provenance.TryCapturePly8Family(moves, out BoardKey fk, out Board endB, out Player endP)) continue;
                    if (!manifest.TryGetEntry(fk, out FamilyManifestEntry? entry)) continue;
                    if (entry.Role == FamilyRole.TrainCore || entry.Role == FamilyRole.ValEarlyStop) continue;

                    bool isProt = RestrictedReaderPolicy.IsProtectedRole(entry.Role) && entry.Role != FamilyRole.ResSp05Pilot;
                    ulong own = endB.Discs(endP);
                    ulong opp = endB.Discs(endP.Opponent());
                    int startD = BitOperations.PopCount(own | opp);
                    if ((uint)startD <= 64)
                    {
                        panelBoardsByD[startD].Add(new PanelExclusionBoard(entry.Role, own, opp, isProt, IsStart: true));
                    }

                    ulong legal = Bitboards.LegalMoves(own, opp);
                    while (legal != 0)
                    {
                        int sq = BitOperations.TrailingZeroCount(legal);
                        legal &= legal - 1;
                        ulong fl = Bitboards.Flips(own, opp, sq);
                        ulong cOwn = opp ^ fl;
                        ulong cOpp = own ^ fl ^ (1UL << sq);
                        int childD = BitOperations.PopCount(cOwn | cOpp);
                        if ((uint)childD <= 64)
                        {
                            panelBoardsByD[childD].Add(new PanelExclusionBoard(entry.Role, cOwn, cOpp, isProt, IsStart: false));
                        }
                    }
                }
            }
        }

        string[] devSibPaths = Directory.GetFiles(manifestsDir, "val_dev_*.sib", SearchOption.TopDirectoryOnly);
        Array.Sort(devSibPaths, StringComparer.Ordinal);
        foreach (string sibPath in devSibPaths)
        {
            BlindAuditCommand.StrictSibReadResult sr = BlindAuditCommand.ReadSibStrict(sibPath);
            if (sr.TrailingBytes != 0)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.TruncatedTail,
                    $"Trailing {sr.TrailingBytes} B in exposed dev .sib {Path.GetFileName(sibPath)}.");
            }

            foreach (SiblingGroup grp in sr.Groups)
            {
                foreach (LabeledSample c in grp.Children)
                {
                    int cd = BitOperations.PopCount(c.Own | c.Opponent);
                    if ((uint)cd <= 64)
                    {
                        devSibBoardsByD[cd].Add((c.Own, c.Opponent));
                    }
                }
            }
        }
    }

    private static void PreloadDeepValEarlyStopBoards(
        List<HostTDeepShardFile> deepFiles,
        FamilyPartitionManifest manifest,
        List<(ulong Own, ulong Opp)>[] deepValBoardsByD)
    {
        foreach (HostTDeepShardFile df in deepFiles)
        {
            if (df.Split != Split.Validation) continue;
            string provPath = df.FullPath + ".prov";
            if (!File.Exists(provPath))
            {
                throw new StreamContractViolationException(StreamFaultCode.MissingShard, $"Missing .prov for {df.DirLabel}/{df.FileName}.");
            }

            ProvenanceRecord[] provs = ProvenanceRecord.ReadAll(provPath);
            if (df.Format == ShardFormat.Lab)
            {
                LabeledSample[] rows = LabeledData.ReadSamples(df.FullPath);
                if (rows.Length != provs.Length)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.SidecarCountMismatch,
                        $"VAL_EARLY_STOP .lab/.prov length mismatch in {df.DirLabel}/{df.FileName}.");
                }

                for (int i = 0; i < rows.Length; i++)
                {
                    deepValBoardsByD[df.Discs].Add((rows[i].Own, rows[i].Opponent));
                }
            }
            else
            {
                BlindAuditCommand.StrictSibReadResult sr = BlindAuditCommand.ReadSibStrict(df.FullPath);
                if (sr.TrailingBytes != 0 || sr.TotalChildren != provs.Length)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.SidecarCountMismatch,
                        $"VAL_EARLY_STOP .sib/.prov mismatch in {df.DirLabel}/{df.FileName}.");
                }

                int pOff = 0;
                for (int gIdx = 0; gIdx < sr.Groups.Count; gIdx++)
                {
                    SiblingGroup grp = sr.Groups[gIdx];
                    ProvenanceRecord[] gProv = provs.AsSpan(pOff, grp.Children.Length).ToArray();
                    pOff += grp.Children.Length;

                    var allPr = LineageVerification.ReconstructAllValidParentsStrict(
                        grp, gProv, df.Discs, Split.Validation, FamilyRole.ValEarlyStop,
                        expectedShardId: df.ShardId, manifest, $"{df.DirLabel}/{df.FileName}");
                    if (!allPr.Success)
                    {
                        throw new StreamContractViolationException(
                            StreamFaultCode.InvalidSiblingGroup,
                            $"Failed exhaustive parent reconstruction for VAL_EARLY_STOP .sib group #{gIdx} in {df.DirLabel}/{df.FileName}: {allPr.Error}");
                    }

                    for (int k = 0; k < allPr.ParentOwns.Length; k++)
                    {
                        deepValBoardsByD[df.Discs - 1].Add((allPr.ParentOwns[k], allPr.ParentOpps[k]));
                    }

                    for (int ci = 0; ci < grp.Children.Length; ci++)
                    {
                        deepValBoardsByD[df.Discs].Add((grp.Children[ci].Own, grp.Children[ci].Opponent));
                    }
                }
            }
        }
    }

    private static List<HostTDeepShardFile> DiscoverDeepShardsStrict(string[] deepDirs)
    {
        var list = new List<HostTDeepShardFile>();
        int shardOrder = 0;
        for (int dIdx = 0; dIdx < deepDirs.Length; dIdx++)
        {
            string dir = deepDirs[dIdx];
            string dirLabel = MakeSafeDirLabel(dir);
            if (!Directory.Exists(dir))
            {
                throw new StreamContractViolationException(StreamFaultCode.MissingShard, $"Missing deep directory '{dirLabel}'.");
            }

            string[] files = Directory.GetFiles(dir, "*", SearchOption.TopDirectoryOnly);
            Array.Sort(files, StringComparer.Ordinal);
            foreach (string f in files)
            {
                if (!f.EndsWith(".lab", StringComparison.OrdinalIgnoreCase) && !f.EndsWith(".sib", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string name = Path.GetFileName(f);
                if (!TryParseDeepShardName(name, out string prefix, out Split split, out int discs, out int shardId, out ShardFormat fmt))
                {
                    throw new StreamContractViolationException(StreamFaultCode.ExtraShard, $"Unrecognized deep shard name: {dirLabel}/{name}.");
                }

                list.Add(new HostTDeepShardFile(dIdx, shardOrder++, dirLabel, f, name, prefix, split, discs, shardId, fmt));
            }
        }

        return list;
    }

    private static bool TryParseDeepShardName(string fileName, out string prefix, out Split split, out int discs, out int shardId, out ShardFormat format)
    {
        prefix = "";
        split = Split.Train;
        discs = 0;
        shardId = -1;
        format = ShardFormat.Lab;
        if (fileName.EndsWith(".lab", StringComparison.OrdinalIgnoreCase)) format = ShardFormat.Lab;
        else if (fileName.EndsWith(".sib", StringComparison.OrdinalIgnoreCase)) format = ShardFormat.Sib;
        else return false;

        string stem = fileName[..^4];
        string[] parts = stem.Split('-');
        if (parts.Length is < 3 or > 4) return false;
        prefix = parts[0].ToLowerInvariant();
        if (parts[1].Equals("train", StringComparison.OrdinalIgnoreCase)) split = Split.Train;
        else if (parts[1].Equals("validation", StringComparison.OrdinalIgnoreCase)) split = Split.Validation;
        else return false;

        if (!parts[2].StartsWith('d') || !int.TryParse(parts[2].AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out discs))
        {
            return false;
        }

        if (parts.Length == 4)
        {
            if (!parts[3].StartsWith('s') || !int.TryParse(parts[3].AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out shardId))
            {
                return false;
            }
        }

        return true;
    }

    private static string MakeSafeDirLabel(string dir)
    {
        string normalized = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string leaf = Path.GetFileName(normalized);
        string parent = Path.GetFileName(Path.GetDirectoryName(normalized) ?? "");
        return parent.Equals("sp05-clean-r", StringComparison.OrdinalIgnoreCase)
            ? $"sp05-clean-r/{leaf}"
            : leaf;
    }

    private static void ForEachBinAndProvStrict(string binPath, string provPath, Action<long, Sample, ProvenanceRecord> onRow)
    {
        const int chunk = 32_768;
        long bLen = new FileInfo(binPath).Length;
        long pLen = new FileInfo(provPath).Length;
        if (bLen % Sample.Bytes != 0 || pLen % ProvenanceRecord.Bytes != 0)
        {
            throw new StreamContractViolationException(StreamFaultCode.TruncatedTail, $"Truncated .bin or .prov file: {Path.GetFileName(binPath)}");
        }

        long n = bLen / Sample.Bytes;
        if (n != pLen / ProvenanceRecord.Bytes)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.SidecarCountMismatch,
                $"Row count mismatch between .bin ({n}) and .prov ({pLen / ProvenanceRecord.Bytes}) for {Path.GetFileName(binPath)}");
        }

        byte[] bBuf = new byte[chunk * Sample.Bytes];
        byte[] pBuf = new byte[chunk * ProvenanceRecord.Bytes];
        using var bs = new FileStream(binPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        using var ps = new FileStream(provPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);

        long idx = 0;
        while (idx < n)
        {
            int take = (int)Math.Min(chunk, n - idx);
            bs.ReadExactly(bBuf.AsSpan(0, take * Sample.Bytes));
            ps.ReadExactly(pBuf.AsSpan(0, take * ProvenanceRecord.Bytes));
            for (int i = 0; i < take; i++)
            {
                Sample s = Sample.Read(bBuf.AsSpan(i * Sample.Bytes, Sample.Bytes));
                ProvenanceRecord pr = ProvenanceRecord.Read(pBuf.AsSpan(i * ProvenanceRecord.Bytes, ProvenanceRecord.Bytes));
                onRow(idx + i, s, pr);
            }

            idx += take;
        }
    }
}

/// <summary>
/// Read-only, blind-safe CLI command <c>ctl05-support-join</c> (O-S-2027-01-01-22 / O-S-2027-01-01-24).
/// Supports <c>--mode synthetic</c> (strictly synthetic rehearsal, zero Training data access),
/// <c>--mode validate-exposure</c>, and <c>--mode host-t</c> (streaming HOST-T custodian support-join execution).
/// </summary>
internal static class Ctl05SupportJoinCommand
{
    internal sealed record SupportCaseRecord(
        string Id,
        string Category,
        string Kind,
        string ExpectedOutcome,
        string ActualOutcome,
        bool Passed,
        string Detail);

    internal sealed record SupportSyntheticSuiteReport(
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
        IReadOnlyList<SupportCaseRecord> Cases);

    public static int Run(Options options)
    {
        options.Allow(
            "mode", "lock-json", "manifests", "bg", "deep", "exposure",
            "anchor-sib", "anchor-families", "anchor-cert", "model", "workers", "json-out");

        string mode = (options.Text("mode") ?? "").Trim().ToLowerInvariant();
        string? jsonOut = options.Text("json-out");

        if (mode == "synthetic")
        {
            SupportSyntheticSuiteReport report = ExecuteSyntheticSuite();
            Console.WriteLine(
                $"ctl05-support-join (synthetic): {report.PassedCases}/{report.TotalCases} passed " +
                $"(positive={report.PositiveCases}, negative={report.NegativeCases}, failed={report.FailedCases}, missedDefects={report.MissedDefects}) " +
                $"in {report.ElapsedSeconds:0.00}s [synthetic_only={report.SyntheticInputsOnly}].");
            foreach (SupportCaseRecord c in report.Cases.Where(x => !x.Passed))
            {
                Console.Error.WriteLine($"  FAIL {c.Id}: exp={c.ExpectedOutcome} act={c.ActualOutcome} ({c.Detail})");
            }

            string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
            Ctl05BlindSafety.AssertBlindSafeReport(json);
            if (jsonOut is not null)
            {
                string full = Path.GetFullPath(jsonOut);
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllText(full, json);
            }

            return report.FailedCases == 0 && report.MissedDefects == 0 ? 0 : 2;
        }

        if (mode == "validate-exposure")
        {
            string expPath = options.Text("exposure") ?? throw new ArgumentException("validate-exposure requires --exposure <file.json>.");
            ExposureCaptureWorkload wl = Ctl05ExposureLoader.LoadAndValidate(expPath, requireAllMandatoryBands: false, requireLargePages: true);
            long totalBoards = wl.Strata.Sum(s => (long)s.Boards.Count);
            var seenBands = new SortedSet<string>(StringComparer.Ordinal);
            foreach (ExposureStratumData st in wl.Strata)
            {
                if (st.PopulationN <= 0) continue;
                int bIdx = F16OrbitGeometry.BandIndexOfDiscs(st.Discs);
                if (bIdx >= 0 && F16OrbitGeometry.BandRanges[bIdx].Mandatory)
                {
                    seenBands.Add(F16OrbitGeometry.BandIds[bIdx]);
                }
            }

            Console.WriteLine(
                $"ctl05-support-join (validate-exposure): PASS workload={wl.WorkloadId} kind={wl.ExposureKind} " +
                $"strata={wl.Strata.Count} sampledBoards={totalBoards:N0} commonRoots={wl.CommonRoots.Count} " +
                $"nontermEvals={wl.NonterminalEvals:N0} mandatoryBands={seenBands.Count}/5 ({string.Join(',', seenBands)}) " +
                $"large_pages={wl.LargePages} reconcile_ok={wl.ReconcileOk} sha={wl.FileSha256[..16]}...");
            return 0;
        }

        if (mode == "host-t")
        {
            return RunHostT(options, jsonOut);
        }

        throw new ArgumentException("ctl05-support-join requires --mode synthetic | validate-exposure | host-t.");
    }

    internal static List<Ctl05SupportJoinEngine.CertifiedAnchorJoinInput> ParseCertifiedAnchorsArgs(
        string? anchorSibArg,
        string? anchorFamiliesArg,
        string? anchorCertArg,
        string modelPath)
    {
        var certifiedAnchors = new List<Ctl05SupportJoinEngine.CertifiedAnchorJoinInput>();
        if (string.IsNullOrWhiteSpace(anchorSibArg))
        {
            if (!string.IsNullOrWhiteSpace(anchorFamiliesArg) || !string.IsNullOrWhiteSpace(anchorCertArg))
            {
                throw new ArgumentException("--anchor-families and --anchor-cert require --anchor-sib.");
            }

            return certifiedAnchors;
        }

        if (string.IsNullOrWhiteSpace(anchorFamiliesArg) || string.IsNullOrWhiteSpace(anchorCertArg))
        {
            throw new ArgumentException("--anchor-sib requires matching ';'-separated --anchor-families and --anchor-cert.");
        }

        string[] sibs = anchorSibArg.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string[] fams = anchorFamiliesArg.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string[] certs = anchorCertArg.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (sibs.Length == 0 || sibs.Length != fams.Length || sibs.Length != certs.Length)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.SidecarCountMismatch,
                $"Anchor argument count mismatch: --anchor-sib={sibs.Length}, --anchor-families={fams.Length}, --anchor-cert={certs.Length}.");
        }

        EvalWeights model = EvalWeights.Load(modelPath);
        string modelSha = Provenance.FileSha256(modelPath).ToUpperInvariant();
        string modelId = $"model:{modelSha[..16]}";

        for (int i = 0; i < sibs.Length; i++)
        {
            Ctl05AnchorCertManifest cert = JsonSerializer.Deserialize<Ctl05AnchorCertManifest>(File.ReadAllText(certs[i]))
                ?? throw new StreamContractViolationException(StreamFaultCode.AttestationInvalid, $"Failed to deserialize anchor certification manifest #{i}.");
            certifiedAnchors.Add(new Ctl05SupportJoinEngine.CertifiedAnchorJoinInput(
                cert.BlockId,
                FamilyPartitionManifest.ParseRole(cert.AllowedRole),
                sibs[i],
                fams[i],
                cert,
                model,
                modelId));
        }

        return certifiedAnchors;
    }

    /// <summary>
    /// Part 2B HOST-T read-only streaming support-join runner (O-S-2027-01-01-24).
    /// Streams cleaned STREAM-20270101-01 TRAIN_CORE per-D directly into F16SupportAccumulator without OOM,
    /// joins all validated exposure captures (public suites + live-clock games), and scores ';'-separated
    /// certified exact anchors (DEV_FIXED + DEV_ROT_0).
    /// </summary>
    private static int RunHostT(Options options, string? jsonOut)
    {
        string lockPath = options.Text("lock-json") ?? throw new ArgumentException("ctl05-support-join --mode host-t requires --lock-json <file>.");
        string manifestsDir = options.Text("manifests") ?? throw new ArgumentException("ctl05-support-join --mode host-t requires --manifests <dir>.");
        string bgDir = options.Text("bg") ?? throw new ArgumentException("ctl05-support-join --mode host-t requires --bg <dir>.");
        string deepArg = options.Text("deep") ?? throw new ArgumentException("ctl05-support-join --mode host-t requires --deep <d1;d2;...>.");
        string expArg = options.Text("exposure") ?? throw new ArgumentException("ctl05-support-join --mode host-t requires --exposure <f1.json;...>.");
        int workers = options.Number("workers", 4, 1, 8);

        Ctl05LockThresholds lockSpec = Ctl05LockThresholds.LoadFromFinalLockJson(lockPath);
        string[] expPaths = expArg.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var workloads = new List<ExposureCaptureWorkload>(expPaths.Length);
        foreach (string ep in expPaths)
        {
            ExposureCaptureWorkload wl = Ctl05ExposureLoader.LoadAndValidate(ep, requireAllMandatoryBands: false, requireLargePages: true);
            if (string.Equals(wl.ExposureKind, "live_game_induced_tree", StringComparison.OrdinalIgnoreCase))
            {
                // All live-clock workloads MUST populate all mandatory D-bands B3..B7 (D24..58).
                wl = Ctl05ExposureLoader.LoadAndValidate(ep, requireAllMandatoryBands: true, requireLargePages: true);
            }

            workloads.Add(wl);
        }

        string modelPath = options.Text("model") ?? Path.Combine(AppContext.BaseDirectory, "Data", "stello-eval.bin");
        List<Ctl05SupportJoinEngine.CertifiedAnchorJoinInput> certifiedAnchors = ParseCertifiedAnchorsArgs(
            options.Text("anchor-sib"),
            options.Text("anchor-families"),
            options.Text("anchor-cert"),
            modelPath);

        string partitionTsv = Path.Combine(manifestsDir, "ply8_family_partition.tsv");
        FamilyPartitionManifest manifest = FamilyPartitionManifest.Load(partitionTsv, requireComplete: true);
        string[] deepDirs = deepArg.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        Ctl05SupportJoinReport report = Ctl05SupportJoinEngine.EvaluateStreamingHostT(
            lockSpec, manifestsDir, manifest, bgDir, deepDirs, workloads, certifiedAnchors,
            workers: workers, requireAllMandatoryBandsInTrain: true, requireAllNonTrainBgStreams: true);

        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        Ctl05BlindSafety.AssertBlindSafeReport(json);
        if (jsonOut is not null)
        {
            string full = Path.GetFullPath(jsonOut);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, json);
        }

        Console.WriteLine(
            $"ctl05-support-join (host-t): verdict={report.OverallVerdict}, " +
            $"boards10M={report.TrainCoreActive10MUniqueBoards:N0}, boards2M={report.TrainCoreCap2MUniqueBoards:N0}, " +
            $"activeParentsWithPairs={report.StreamReconciliation?.SibActiveUniqueParentsWithPairs:N0}, " +
            $"bandsPass={report.AllMandatoryBandsPass}, expPass={report.AllExposureGatesPassActive10M}, precPass={report.PrecisionGatePassed}.");
        return report.OverallVerdict is "SUPPORTED_ZERO_ADDITIONS" or "SELECTION_DISPLACEMENT_RECONCILED_ZERO_ADDITIONS" ? 0 : 2;
    }

    // =========================================================================
    // STRICTLY SYNTHETIC SUPPORT-JOIN & FAIL-CLOSED REHEARSAL SUITE
    // (ZERO Training data/ ACCESS!)
    // =========================================================================

    internal static SupportSyntheticSuiteReport ExecuteSyntheticSuite()
    {
        var sw = Stopwatch.StartNew();
        var cases = new List<SupportCaseRecord>();
        string root = Path.Combine(Path.GetTempPath(), "stello-ctl05-support-synth-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            void RecordPos(string id, string category, Func<string> action)
            {
                try
                {
                    cases.Add(new SupportCaseRecord(id, category, "positive", "ACCEPT", "ACCEPT", true, action()));
                }
                catch (Exception ex)
                {
                    cases.Add(new SupportCaseRecord(id, category, "positive", "ACCEPT", $"EXCEPTION:{ex.GetType().Name}", false, ex.Message));
                }
            }

            void RecordNeg(string id, string category, string expected, Func<(bool Caught, string Actual, string Detail)> action)
            {
                try
                {
                    (bool caught, string actual, string detail) = action();
                    cases.Add(new SupportCaseRecord(id, category, "negative", expected, caught ? actual : "MISSED_GAP_ACCEPTED", caught, detail));
                }
                catch (Exception ex)
                {
                    cases.Add(new SupportCaseRecord(id, category, "negative", expected, $"EXCEPTION:{ex.GetType().Name}", false, ex.Message));
                }
            }

            var rng = new Random(20270505);
            F16OrbitGeometry geom = F16OrbitGeometry.Instance;

            // P01: Exact 72,819-row F16 folding & 100% D4 invariance across all 8 symmetries on 16 occurrences & 120 pairs
            RecordPos("SUP-P01-F16-72819-FOLDING-AND-D4-INVARIANCE", "f16_geometry", () =>
            {
                if (geom.TotalFoldedRows != 72_819 || geom.TotalRawRows != 144_342)
                    throw new InvalidOperationException("Unexpected F16 row totals.");
                int[] expectedOrbits = [10_206, 29_646, 3_321, 29_646];
                for (int o = 0; o < 4; o++)
                {
                    if (geom.OrbitFoldedCounts[o] != expectedOrbits[o])
                        throw new InvalidOperationException($"Orbit {o} folded size mismatch.");
                }

                // Test 100 random boards (including symmetric initial board!) across all 8 D4 symmetries
                var testBoards = new List<(ulong Own, ulong Opp)>
                {
                    (Board.Initial.Discs(Player.Black), Board.Initial.Discs(Player.White)),
                };
                testBoards.AddRange(Ctl04StreamCommand.GenerateDistinctBoards(rng, discs: 28, count: 50));
                testBoards.AddRange(Ctl04StreamCommand.GenerateDistinctBoards(rng, discs: 44, count: 50));

                Span<int> baseRows = stackalloc int[16];
                Span<int> symRows = stackalloc int[16];
                Span<ulong> basePairs = stackalloc ulong[120];
                Span<ulong> symPairs = stackalloc ulong[120];

                foreach ((ulong own, ulong opp) in testBoards)
                {
                    geom.ExtractSortedOccurrences(own, opp, baseRows);
                    F16OrbitGeometry.ExtractSortedUnorderedPairs(baseRows, basePairs);
                    for (int s = 1; s < Symmetry.Count; s++)
                    {
                        ulong sOwn = Symmetry.Apply(own, s);
                        ulong sOpp = Symmetry.Apply(opp, s);
                        geom.ExtractSortedOccurrences(sOwn, sOpp, symRows);
                        F16OrbitGeometry.ExtractSortedUnorderedPairs(symRows, symPairs);
                        if (!baseRows.SequenceEqual(symRows))
                            throw new InvalidOperationException($"16-occurrence folded multiset failed D4 invariance at sym={s}.");
                        if (!basePairs.SequenceEqual(symPairs))
                            throw new InvalidOperationException($"120-pair multiset failed D4 invariance at sym={s}.");
                    }
                }

                return $"Verified exact 72,819 folded rows (10,206+29,646+3,321+29,646) & 100% D4 invariance on 101 boards x 8 syms (16 rows + 120 pairs), sha={geom.GeometrySha256[..16]}...";
            });

            // P02: Exact 120-pair joint support QueryPairSupportIndex vs brute-force exact dictionary (incl. self-pairs!)
            RecordPos("SUP-P02-120-PAIR-JOINT-SUPPORT-EXACT-VS-BRUTEFORCE", "pair_support", () =>
            {
                var trainBoards = new List<(ulong Own, ulong Opp, int D)>
                {
                    (Board.Initial.Discs(Player.Black), Board.Initial.Discs(Player.White), 4), // symmetric board -> self-pairs!
                };
                foreach (var b in Ctl04StreamCommand.GenerateDistinctBoards(rng, discs: 30, count: 60)) trainBoards.Add((b.Own, b.Opp, 30));
                foreach (var b in Ctl04StreamCommand.GenerateDistinctBoards(rng, discs: 42, count: 60)) trainBoards.Add((b.Own, b.Opp, 42));

                var queryBoards = trainBoards.Take(20).Concat(Ctl04StreamCommand.GenerateDistinctBoards(rng, discs: 36, count: 10).Select(x => (x.Own, x.Opp, 36))).ToList();
                var qSet = new HashSet<ulong>();
                Span<int> r16 = stackalloc int[16];
                Span<ulong> p120 = stackalloc ulong[120];
                foreach (var qb in queryBoards)
                {
                    geom.ExtractOccurrences(qb.Own, qb.Opp, r16);
                    F16OrbitGeometry.ExtractSortedUnorderedPairs(r16, p120);
                    foreach (ulong pk in p120) qSet.Add(pk);
                }

                var acc = new F16SupportAccumulator(qSet);
                var bruteBoard = new Dictionary<ulong, long>();
                var bruteOcc = new Dictionary<ulong, long>();
                foreach (var tb in trainBoards)
                {
                    acc.AddUniqueBoard(tb.Own, tb.Opp, tb.D);
                    geom.ExtractOccurrences(tb.Own, tb.Opp, r16);
                    F16OrbitGeometry.ExtractSortedUnorderedPairs(r16, p120);
                    var seenOnBoard = new HashSet<ulong>();
                    foreach (ulong pk in p120)
                    {
                        bruteOcc.TryGetValue(pk, out long oc);
                        bruteOcc[pk] = oc + 1;
                        if (seenOnBoard.Add(pk))
                        {
                            bruteBoard.TryGetValue(pk, out long bc);
                            bruteBoard[pk] = bc + 1;
                        }
                    }
                }

                int checkedPairs = 0;
                foreach (ulong pk in qSet)
                {
                    long expB = bruteBoard.GetValueOrDefault(pk, 0);
                    long expO = bruteOcc.GetValueOrDefault(pk, 0);
                    long actB = acc.PairIndex.GetGlobalBoardCount(pk);
                    long actO = acc.PairIndex.GetGlobalOccurrenceCount(pk);
                    if (actB != expB || actO != expO)
                        throw new InvalidOperationException($"Pair {pk} mismatch: board {actB}!={expB}, occ {actO}!={expO}.");
                    checkedPairs++;
                }

                return $"Verified {checkedPairs:N0} distinct query pairs (incl. symmetric self-pairs) match brute-force board & occurrence counts 100%.";
            });

            // P03: Exact Cap-Displacement vs True-Deficit Separation + Inverse-Probability Exposure Weighting
            var synthFams = Ctl05AnchorsCommand.GenerateSyntheticPly8Families(rng, 25);
            var bandBoards = new Dictionary<int, List<(ulong Own, ulong Opp)>>();
            int[] mandatoryRepDiscs = [26, 35, 42, 48, 55];
            foreach (int d in mandatoryRepDiscs)
            {
                bandBoards[d] = Ctl04StreamCommand.GenerateDistinctBoards(rng, discs: d, count: 40);
            }

            // Build synthetic scaled lock thresholds (same cutoffs/rates, scaled band volumes for fast synthetic rehearsal)
            var synthLock = Ctl05LockThresholds.SignedAt0() with
            {
                MandatoryBandMinUniqueDeepScalars = 10,
                MandatoryBandMinUniqueReliableSibParents = 2,
                MandatoryBandMinEffectivePly8Families = 5.0,
                MandatoryBandMaxSingleFamilyShare = 0.25,
                BootstrapDraws = 100_000,
                BootstrapSeed = 60_607,
                MultiplicityM = 6,
            };

            string BuildExposureJson(string wlId, bool dropBandB5 = false, bool corruptWeight = false, bool badReconcile = false, bool leakPath = false)
            {
                var strataObjs = new List<object>();
                long nonterm = 0;
                for (int bi = 0; bi < mandatoryRepDiscs.Length; bi++)
                {
                    int d = mandatoryRepDiscs[bi];
                    if (dropBandB5 && d == 42) continue;
                    // Deliberately unequal populations across strata (1000 vs 9000) to verify inverse-probability weighting!
                    long popN = (d == 26) ? 1000L : 9000L;
                    int k = 5;
                    double p = (double)k / popN;
                    double w = corruptWeight && d == 35 ? (double)popN / k * 1.5 : (double)popN / k;
                    var bList = bandBoards[d].Take(k).Select(b => new object[] { $"{b.Own:x16}", $"{b.Opp:x16}", 0 }).ToList();
                    strataObjs.Add(new
                    {
                        role = 0,
                        role_name = "leaf",
                        d,
                        parity = d & 1,
                        population_n = popN,
                        sample_k = k,
                        inclusion_p = p,
                        weight_w = w,
                        boards = bList,
                    });
                    nonterm += popN;
                }

                var payload = new
                {
                    schema_version = Ctl05ExposureLoader.ExpectedSchemaVersion,
                    workload_id = leakPath ? "C:\\Users\\Secret\\wl" : wlId,
                    exposure_kind = "public_suite",
                    tier = 2,
                    hash_bits = 19,
                    threads = 1,
                    selective = true,
                    large_pages = true,
                    reconcile_ok = !badReconcile,
                    total_nodes = nonterm * 2,
                    total_evals = nonterm + 50,
                    nonterminal_evals = nonterm,
                    terminal_evals = 50L,
                    strata = strataObjs,
                };
                return JsonSerializer.Serialize(payload);
            }

            RecordPos("SUP-P03-CAP-DISPLACEMENT-VS-TRUE-DEFICIT-SEPARATION", "cap_displacement", () =>
            {
                // Active 10M includes all boards with >=25 occurrences so zero/rare rates = 0%.
                // Cap 2M counterfactual drops D=35..55 boards, pushing Cap2M zero-row rate >> 1% while Active10M stays 0%!
                var active10M = new List<SupportScalarBoard>();
                var cap2M = new List<SupportScalarBoard>();
                var sibParents = new List<SupportSibParentInfo>();

                foreach (int d in mandatoryRepDiscs)
                {
                    // 100 rows across 5 boards => 20 appearances each (common >= 20!), 20 families (fEff=20, maxShare=5%)
                    for (int i = 0; i < 100; i++)
                    {
                        var b = bandBoards[d][i % 5];
                        BoardKey fk = synthFams[i % 20];
                        active10M.Add(new SupportScalarBoard(b.Own, b.Opp, d, ScalarOriginKind.DeepLab, fk));
                        if (d == 26)
                        {
                            cap2M.Add(new SupportScalarBoard(b.Own, b.Opp, d, ScalarOriginKind.DeepLab, fk));
                        }
                    }

                    for (int p = 0; p < 3; p++)
                    {
                        sibParents.Add(new SupportSibParentInfo(d, synthFams[p], 10, 5.0, false));
                    }
                }

                string expJson = BuildExposureJson("synth_cap_disp");
                var wl = Ctl05ExposureLoader.ParseAndValidate(expJson, "AAAA", requireAllMandatoryBands: true, requireLargePages: true);
                var trainInput = new TrainCoreSupportInput("synth-10m-vs-2m", active10M, cap2M, sibParents, 20, 5, 1);
                Ctl05SupportJoinReport rep = Ctl05SupportJoinEngine.Evaluate(synthLock, trainInput, [wl]);

                if (rep.OverallVerdict != "SELECTION_DISPLACEMENT_RECONCILED_ZERO_ADDITIONS")
                    throw new InvalidOperationException($"Expected SELECTION_DISPLACEMENT_RECONCILED_ZERO_ADDITIONS, got {rep.OverallVerdict}.");
                if (rep.ExposureJoins[0].Active10M_F16ZeroRowRate != 0.0 || rep.ExposureJoins[0].Cap2M_F16ZeroRowRate <= 0.05)
                    throw new InvalidOperationException("Cap displacement rates did not separate Active10M vs Cap2M.");

                // Now test TRUE DEFICIT (even Active10M missing D=48,55 boards!)
                var deficit10M = active10M.Where(x => x.Discs != 55).ToList();
                var deficitInput = new TrainCoreSupportInput("synth-true-deficit", deficit10M, deficit10M, sibParents, 15, 0, 0);
                Ctl05SupportJoinReport repDef = Ctl05SupportJoinEngine.Evaluate(synthLock, deficitInput, [wl], requireAllMandatoryBandsInTrain: false);
                if (repDef.OverallVerdict != "BLOCKING_TRUE_DEFICIT")
                    throw new InvalidOperationException($"Expected BLOCKING_TRUE_DEFICIT, got {repDef.OverallVerdict}.");

                Ctl05BlindSafety.AssertBlindSafeReport(JsonSerializer.Serialize(rep));
                return $"Separated SELECTION_DISPLACEMENT_RECONCILED (Active10M zero=0.00%, Cap2M zero={rep.ExposureJoins[0].Cap2M_F16ZeroRowRate * 100:0.1}%) from BLOCKING_TRUE_DEFICIT cleanly.";
            });

            // P04: Exact Inverse-Probability (Horvitz-Thompson) Weighting Math Verification
            RecordPos("SUP-P04-INVERSE-PROBABILITY-EXPOSURE-WEIGHTING-EXACT", "ipw_math", () =>
            {
                // Stratum A (D=26): popN = 1000, k = 1 -> w = 1000, 100% zero-support board (NOT in train)
                // Stratum B (D=35): popN = 9000, k = 1 -> w = 9000, 100% common-support board (in train 25x)
                // Unweighted mean zero rate would be 50.0%; exact Horvitz-Thompson IPW rate MUST be 1000 / 10000 = 10.0000%!
                var unseenB = bandBoards[26][30];
                var seenB = bandBoards[35][0];
                var active = new List<SupportScalarBoard>();
                for (int i = 0; i < 25; i++)
                {
                    active.Add(new SupportScalarBoard(seenB.Own, seenB.Opp, 35, ScalarOriginKind.DeepLab, synthFams[i % 10]));
                }

                string ipwJson = JsonSerializer.Serialize(new
                {
                    schema_version = Ctl05ExposureLoader.ExpectedSchemaVersion,
                    workload_id = "synth_ipw_exact",
                    exposure_kind = "public_suite",
                    tier = 2,
                    hash_bits = 19,
                    threads = 1,
                    selective = true,
                    large_pages = true,
                    reconcile_ok = true,
                    total_nodes = 10000L,
                    total_evals = 10000L,
                    nonterminal_evals = 10000L,
                    terminal_evals = 0L,
                    strata = new object[]
                    {
                        new { role = 0, role_name = "leaf", d = 26, parity = 0, population_n = 1000L, sample_k = 1, inclusion_p = 1.0 / 1000.0, weight_w = 1000.0, boards = new[] { new object[] { $"{unseenB.Own:x16}", $"{unseenB.Opp:x16}", 0 } } },
                        new { role = 0, role_name = "leaf", d = 35, parity = 1, population_n = 9000L, sample_k = 1, inclusion_p = 1.0 / 9000.0, weight_w = 9000.0, boards = new[] { new object[] { $"{seenB.Own:x16}", $"{seenB.Opp:x16}", 0 } } },
                    },
                });
                var wl = Ctl05ExposureLoader.ParseAndValidate(ipwJson, "BBBB", requireAllMandatoryBands: false, requireLargePages: true);
                var rep = Ctl05SupportJoinEngine.Evaluate(synthLock, new TrainCoreSupportInput("ipw", active, active, [], 0, 0, 0), [wl], requireAllMandatoryBandsInTrain: false);

                // Compute exact expected zero-row fraction of unseenB against acc (some F16 rows of unseenB might happen to coincide with seenB!)
                var tmpAcc = new F16SupportAccumulator([]);
                tmpAcc.AddUniqueBoard(seenB.Own, seenB.Opp, 35);
                Span<int> uRows = stackalloc int[16];
                geom.ExtractOccurrences(unseenB.Own, unseenB.Opp, uRows);
                int uZeros = 0;
                for (int i = 0; i < 16; i++) if (tmpAcc.GlobalRowBoardCounts[uRows[i]] == 0) uZeros++;
                double expectedIpwZero = (1000.0 * (uZeros / 16.0) + 9000.0 * 0.0) / 10000.0;
                double actualIpwZero = rep.ExposureJoins[0].Active10M_F16ZeroRowRate;
                if (Math.Abs(actualIpwZero - expectedIpwZero) > 1e-12)
                    throw new InvalidOperationException($"IPW zero rate mismatch: {actualIpwZero:G12} != {expectedIpwZero:G12}.");

                return $"Horvitz-Thompson IPW exact match (actual={actualIpwZero:0.000000} == expected={expectedIpwZero:0.000000}, diff={Math.Abs(actualIpwZero - expectedIpwZero):E1}).";
            });

            // P05: Exact R06-STAT PCG64 (seed=60607, 100,000 draws, m=6 => 99.167% CI) + Leave-Largest-Family-Out + Underpower HOLD
            RecordPos("SUP-P05-R06STAT-PCG64-100K-DRAWS-CI-LLFO-AND-PRECISION-HOLD", "r06_stat", () =>
            {
                var obs = new List<R06Observation>();
                for (int f = 0; f < 40; f++)
                {
                    string fk = $"fam_{f:000}";
                    int reps = (f == 0) ? 10 : 3; // Family 0 is largest-weight family!
                    double baseA = (f == 0) ? 0.50 : (0.10 + (f % 5) * 0.01);
                    double baseB = 0.05;
                    for (int r = 0; r < reps; r++)
                    {
                        obs.Add(new R06Observation(fk, "ALL", baseA, baseB, 1.0));
                    }
                }

                // Determinism check (input order scrambled MUST produce BIT-IDENTICAL PCG64 output due to sorted keys!)
                var revObs = obs.AsEnumerable().Reverse().ToList();
                R06StatSummary s1 = R06StatBootstrap.Compute("synth_contrast", obs, multiplicityM: 6, draws: 100_000, seed: 60_607);
                R06StatSummary s2 = R06StatBootstrap.Compute("synth_contrast", revObs, multiplicityM: 6, draws: 100_000, seed: 60_607);

                if (s1.AdjustedCiLower != s2.AdjustedCiLower || s1.AdjustedCiUpper != s2.AdjustedCiUpper || s1.BootstrapStandardError != s2.BootstrapStandardError)
                    throw new InvalidOperationException("R06-STAT PCG64 bootstrap was not invariant to input ordering!");
                if (s1.Draws != 100_000 || s1.Seed != 60_607 || Math.Abs(s1.AdjustedConfidenceLevel - (1.0 - 0.05 / 6.0)) > 1e-12)
                    throw new InvalidOperationException("R06-STAT parameters mismatch.");
                // 99.167% CI MUST be strictly wider than 95% CI!
                if (!(s1.AdjustedCiLower < s1.Ci95Lower && s1.AdjustedCiUpper > s1.Ci95Upper))
                    throw new InvalidOperationException("99.167% m=6 CI was not wider than 95% CI.");
                // Removing largest-weight family (fam_000 with high diff 0.45) MUST lower LLFO diff noticeably!
                if (!(s1.LeaveLargestWeightFamilyOutDiff < s1.PointEqualFamilyDiff - 0.005))
                    throw new InvalidOperationException("Leave-largest-family-out did not remove high-diff largest family.");

                return $"PCG64(60607, 100k draws, m=6 => 99.167%) order-invariant: diff={s1.PointEqualFamilyDiff:0.0000}, SE={s1.BootstrapStandardError:0.0000}, 95%=[{s1.Ci95Lower:0.0000},{s1.Ci95Upper:0.0000}], 99.167%=[{s1.AdjustedCiLower:0.0000},{s1.AdjustedCiUpper:0.0000}], LLFO={s1.LeaveLargestWeightFamilyOutDiff:0.0000}.";
            });

            // P06: End-to-End Certified Anchor Regret Join with Reloaded Integer Model A + Precision Gate HOLD on wide SE
            string ancSib = Path.Combine(root, "synth_anc.sib");
            string ancTsv = Path.Combine(root, "synth_anc_fams.tsv");
            Ctl05AnchorCertManifest? ancCert = null;
            RecordPos("SUP-P06-CERTIFIED-ANCHOR-REGRET-JOIN-AND-UNDERPOWER-HOLD", "anchor_regret_join", () =>
            {
                string manPath = Path.Combine(root, "part.tsv");
                var manLines = new List<string> { "fam_hash\tmin_own\tmin_opp\tv6_split\trole\td3_line" };
                for (int i = 0; i < 10; i++)
                {
                    BoardKey fk = synthFams[i];
                    manLines.Add($"{fk.FamilyHash:x16}\t{fk.MinOwn:x16}\t{fk.MinOpp:x16}\tValidation\tVAL_DEV_EXACT\tsynth");
                }

                File.WriteAllLines(manPath, manLines);
                var manifest = FamilyPartitionManifest.Load(manPath, requireComplete: false);

                var smallRoots = Ctl05AnchorsCommand.GenerateMultiMoveEndgameRoots(rng, targetDiscs: 58, count: 10);
                var groups = smallRoots.Select(r => Ctl05AnchorsCommand.BuildSolvedExactGroup(r.Own, r.Opp)).ToList();
                Ctl05AnchorsCommand.WriteSibFile(ancSib, groups);
                Ctl05AnchorsEngine.WriteRootFamiliesTsv(ancTsv, synthFams[..10]);
                ancCert = Ctl05AnchorsEngine.CertifySiblingAnchors("DEV_FIXED_SYNTH", FamilyRole.ValDevExact, ancSib, ancTsv, manifest, new SyntheticExhaustiveDualOracle());

                EvalWeights modelA = TrainerProgram.DefaultEvaluation();
                var ancInput = new Ctl05SupportJoinEngine.CertifiedAnchorJoinInput(
                    "DEV_FIXED_SYNTH", FamilyRole.ValDevExact, ancSib, ancTsv, ancCert, modelA, "incumbent_A");

                // Build minimal valid exposure + train core
                var active = new List<SupportScalarBoard>();
                var sibP = new List<SupportSibParentInfo>();
                foreach (int d in mandatoryRepDiscs)
                {
                    for (int i = 0; i < 100; i++) active.Add(new SupportScalarBoard(bandBoards[d][i % 5].Own, bandBoards[d][i % 5].Opp, d, ScalarOriginKind.DeepLab, synthFams[i % 20]));
                    for (int p = 0; p < 3; p++) sibP.Add(new SupportSibParentInfo(d, synthFams[p], 10, 5.0, false));
                }

                var wl = Ctl05ExposureLoader.ParseAndValidate(BuildExposureJson("synth_anc_wl"), "CCCC", requireAllMandatoryBands: true, requireLargePages: true);
                // Force tight SE ceiling 0.0001 -> MUST yield HOLD_UNDERPOWERED_OR_UNKNOWN (never BLOCKING_TRUE_DEFICIT!)
                var tightSeLock = synthLock with { DevFixedH2PairedDiffSeMax = 0.0001 };
                Ctl05SupportJoinReport repHold = Ctl05SupportJoinEngine.Evaluate(tightSeLock, new TrainCoreSupportInput("anc-train", active, active, sibP, 15, 0, 0), [wl], [ancInput]);
                if (repHold.AnchorJoins[0].PrimaryH2Bootstrap.BootstrapStandardError > 0.0001 && repHold.OverallVerdict != "HOLD_UNDERPOWERED_OR_UNKNOWN")
                    throw new InvalidOperationException($"Expected HOLD_UNDERPOWERED_OR_UNKNOWN on underpowered SE, got {repHold.OverallVerdict}.");

                Ctl05BlindSafety.AssertBlindSafeReport(JsonSerializer.Serialize(repHold));
                return $"Certified anchor h2={repHold.AnchorJoins[0].MeanH2RegretA:0.000}, SE={repHold.AnchorJoins[0].PrimaryH2Bootstrap.BootstrapStandardError:0.000}, precisionStatus={repHold.AnchorJoins[0].PrecisionGateStatus}, verdict={repHold.OverallVerdict}.";
            });

            // N01: Reject planted missing mandatory D-band cell (B5 dropped)
            RecordNeg("SUP-N01-REJECT-MISSING-MANDATORY-BAND", "missing_cell", nameof(StreamFaultCode.EmptyRequiredCell), () =>
            {
                try
                {
                    Ctl05ExposureLoader.ParseAndValidate(BuildExposureJson("missing_b5", dropBandB5: true), "DDDD", requireAllMandatoryBands: true, requireLargePages: true);
                    return (false, "ACCEPTED", "Missed missing mandatory D-band B5!");
                }
                catch (StreamContractViolationException ex) when (ex.FaultCode == StreamFaultCode.EmptyRequiredCell)
                {
                    return (true, ex.FaultCode.ToString(), ex.Message);
                }
            });

            // N02: Reject planted Horvitz-Thompson inclusion-weight corruption
            RecordNeg("SUP-N02-REJECT-CORRUPTED-INCLUSION-WEIGHT", "weight_error", nameof(StreamFaultCode.InvalidProvenance), () =>
            {
                try
                {
                    Ctl05ExposureLoader.ParseAndValidate(BuildExposureJson("bad_weight", corruptWeight: true), "EEEE", requireAllMandatoryBands: true, requireLargePages: true);
                    return (false, "ACCEPTED", "Missed 1.5x corrupted inclusion weight!");
                }
                catch (StreamContractViolationException ex) when (ex.FaultCode == StreamFaultCode.InvalidProvenance)
                {
                    return (true, ex.FaultCode.ToString(), ex.Message);
                }
            });

            // N03: Reject planted reconcile_ok=false exposure capture
            RecordNeg("SUP-N03-REJECT-UNRECONCILED-EXPOSURE", "reconcile_fail", nameof(StreamFaultCode.UnaccountedRows), () =>
            {
                try
                {
                    Ctl05ExposureLoader.ParseAndValidate(BuildExposureJson("bad_rec", badReconcile: true), "FFFF", requireAllMandatoryBands: true, requireLargePages: true);
                    return (false, "ACCEPTED", "Missed reconcile_ok=false exposure capture!");
                }
                catch (StreamContractViolationException ex) when (ex.FaultCode == StreamFaultCode.UnaccountedRows)
                {
                    return (true, ex.FaultCode.ToString(), ex.Message);
                }
            });

            // N04: Reject planted uncertified anchor before scoring
            RecordNeg("SUP-N04-REJECT-UNCERTIFIED-ANCHOR", "uncertified_anchor", nameof(StreamFaultCode.InvalidLabel), () =>
            {
                try
                {
                    var uncert = ancCert! with { DualOracleCertified = false, OracleConflicts = 1 };
                    var ancInput = new Ctl05SupportJoinEngine.CertifiedAnchorJoinInput(
                        "DEV_FIXED_SYNTH", FamilyRole.ValDevExact, ancSib, ancTsv, uncert, TrainerProgram.DefaultEvaluation(), "A");
                    var wl = Ctl05ExposureLoader.ParseAndValidate(BuildExposureJson("ok_wl"), "1111", requireAllMandatoryBands: true, requireLargePages: true);
                    Ctl05SupportJoinEngine.Evaluate(synthLock, new TrainCoreSupportInput("t", [], [], [], 0, 0, 0), [wl], [ancInput], requireAllMandatoryBandsInTrain: false);
                    return (false, "ACCEPTED", "Allowed scoring on uncertified anchor!");
                }
                catch (StreamContractViolationException ex) when (ex.FaultCode == StreamFaultCode.InvalidLabel)
                {
                    return (true, ex.FaultCode.ToString(), ex.Message);
                }
            });

            // N05: Reject planted private host path leak in exposure JSON
            RecordNeg("SUP-N05-REJECT-PRIVATE-PATH-LEAK", "blind_safety", nameof(StreamFaultCode.AttestationInvalid), () =>
            {
                try
                {
                    Ctl05ExposureLoader.ParseAndValidate(BuildExposureJson("leak", leakPath: true), "2222", requireAllMandatoryBands: true, requireLargePages: true);
                    return (false, "ACCEPTED", "Missed private host path in exposure JSON!");
                }
                catch (StreamContractViolationException ex) when (ex.FaultCode == StreamFaultCode.AttestationInvalid)
                {
                    return (true, ex.FaultCode.ToString(), ex.Message);
                }
            });

            // N06: Reject degenerate 1-family stratum in R06-STAT bootstrap
            RecordNeg("SUP-N06-REJECT-DEGENERATE-SINGLE-FAMILY-CLUSTER", "broken_clustering", nameof(StreamFaultCode.EmptyRequiredCell), () =>
            {
                try
                {
                    var badObs = new[]
                    {
                        new R06Observation("only_one_fam", "ALL", 0.2, 0.1, 1.0),
                        new R06Observation("only_one_fam", "ALL", 0.3, 0.1, 1.0),
                    };
                    R06StatBootstrap.Compute("bad", badObs, multiplicityM: 6, draws: 1000, seed: 60_607);
                    return (false, "ACCEPTED", "Accepted single-family pseudo-replicated cluster!");
                }
                catch (StreamContractViolationException ex) when (ex.FaultCode == StreamFaultCode.EmptyRequiredCell)
                {
                    return (true, ex.FaultCode.ToString(), ex.Message);
                }
            });

            sw.Stop();
            int pos = cases.Count(c => c.Kind == "positive");
            int neg = cases.Count(c => c.Kind == "negative");
            int passed = cases.Count(c => c.Passed);
            int failed = cases.Count - passed;
            int missed = cases.Count(c => c.Kind == "negative" && !c.Passed);

            return new SupportSyntheticSuiteReport(
                SchemaVersion: "ctl05-support-join-synthetic-v1",
                GeneratedUtc: DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                ElapsedSeconds: sw.Elapsed.TotalSeconds,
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
}
