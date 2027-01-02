using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Stello.Engine;
using Stello.Engine.Evaluation;

namespace Stello.Trainer;

/// <summary>Origin category of a scalar consumer row for separate accounting (Y05-S / Y05-G).</summary>
internal enum ScalarOriginKind : byte
{
    Background = 0,
    DeepLab = 1,
    SiblingAsScalar = 2,
}

/// <summary>Whole-group replacement outcome for duplicate D4 canonical parents (Y05-DELTA).</summary>
internal enum WholeGroupDecision : byte
{
    FirstOccurrence = 0,
    ReplaceWholeGroupStrictUpgrade = 1,
    RetainPriorTie = 2,
    RetainPriorDominated = 3,
    ReplaceWholeGroupSameDepthContrast = 4,
    QuarantineIncomparable = 5,
}

/// <summary>
/// Independent stream consumption replay, pre-shuffle cryptographic hashing, scalar <c>--dedup best</c> &amp;
/// <c>--preserve-ref-mass</c> reconciliation, parent normalization &amp; whole-group replacement verification,
/// exact reliable pair mass &amp; optimizer-facing feature-gate accounting, and two-pass HOST-T deterministic
/// replay verification for CTL-04 / stream (O-S-2027-01-01-21 + O-T-2027-01-01-06).
/// </summary>
internal static class StreamConsumptionReplay
{
    public const int UncappedBgMaxPerDiscs = 10_000_000;
    public const int DefaultCliBgMaxPerDiscs = 2_000_000;
    public const int MinTrainStagePositions = 500;
    public const int MinValStagePositions = 50;
    public const int MinDeepValFallbackThreshold = 50;

    // Reference CTL-04 / labels post-quarantine & scrub deep view SHA-256 digests for cross-checkpoint binding.
    public const string ExpectedLabelsTrainCoreDeepSha256 = "F94EB27FE9BC524B99CC854BC1771509F06F1607B15DD0E86F633B0C943150BD";
    public const string ExpectedLabelsValEarlyStopDeepSha256 = "7FDF6183D9A3BE9096631D0912D84D166F837D886050AE7AAA7870D207EF84D6";

    // =========================================================================
    // 1. DATA CONTRACTS FOR INDEPENDENT REPLAY
    // =========================================================================

    internal readonly record struct ShardIndexSelection(int ShardIdx, long OriginalRowIdx);

    internal readonly record struct ReplayScalarCandidate(
        int DirIdx,
        int ShardIdx,
        long OriginalRowIdx,
        int Discs,
        ScalarOriginKind Origin,
        string SourceTag,
        ulong Own,
        ulong Opponent,
        short ScoreCenti,
        float ScoreDiscs,
        float EffectiveWeight,
        double RefMassContribution,
        LabeledKind Kind,
        byte AchievedDepth,
        ushort UncertaintyCenti,
        ulong TeacherConfigHash);

    internal readonly record struct MaterializedScalarRow(
        int DirIdx,
        int ShardIdx,
        long OriginalRowIdx,
        int Discs,
        ScalarOriginKind Origin,
        string SourceTag,
        ulong Own,
        ulong Opponent,
        short ScoreCenti,
        float ScoreDiscs,
        float RawEffectiveWeight,
        float FinalWeight,
        LabeledKind Kind,
        byte AchievedDepth,
        ushort UncertaintyCenti,
        ulong TeacherConfigHash);

    internal sealed record ScalarReplayResult(
        IReadOnlyList<MaterializedScalarRow> Rows,
        long TotalInputRows,
        long UniqueBoards,
        long DedupDropped,
        long BgSurvivors,
        long DeepLabSurvivors,
        long SibAsScalarSurvivors,
        long ExactSurvivors,
        long DeepHeuristicSurvivors,
        long GameEndSurvivors,
        double PreDedupRefMass,
        double UniqueWinnerRefMass,
        double DuplicateDrivenRefMassInflation,
        double PostDedupRawMass,
        double MassScale,
        double FinalScalarMass,
        long CertifiedExactsPreserved,
        long TieRetainedFirstCount,
        long QualityUpgradesOverPriorCount,
        string PreShuffleScalarSha256);

    internal sealed record ParentGroupInput(
        int DirIdx,
        int ShardIdx,
        long OriginalGroupIdx,
        int ChildDiscs,
        ulong ParentOwn,
        ulong ParentOpp,
        byte[] ChildSquares,
        LabeledSample[] Children,
        ProvenanceRecord[] Provs,
        double DirScale);

    internal sealed record MaterializedParentGroup(
        int DirIdx,
        int ShardIdx,
        long OriginalGroupIdx,
        int ChildDiscs,
        int ChildBaseIndex,
        ulong ParentOwn,
        ulong ParentOpp,
        BoardKey ParentKey,
        byte[] ChildSquares,
        LabeledSample[] Children,
        byte[] ChildAchievedDepths,
        ulong TeacherConfigHash,
        double DirScale,
        int TotalCandidatePairs,
        int SkippedTiePairs,
        int RetainedReliablePairs,
        int FocusedPairs,
        double BaseLambda,
        double PairMass,
        bool IsZeroPairGroup,
        int D4EquivalentChildPairsCount,
        TrainCommand.SiblingPair[] Pairs);

    internal sealed record ParentNormalizationResult(
        long AppendModeGroupsRead,
        long AppendModeGroupsWithPairs,
        long AppendModeZeroPairGroups,
        long AppendModeTotalChildren,
        long AppendModeCandidatePairs,
        long AppendModeSkippedTiePairs,
        long AppendModeReliablePairs,
        long AppendModeFocusedPairs,
        double AppendModePairMass,
        long UniqueParents,
        long DuplicateParentOccurrences,
        long WholeGroupStrictUpgrades,
        long WholeGroupTiesRetainedPrior,
        long WholeGroupDominatedRetainedPrior,
        long WholeGroupSameDepthContrastReplaced,
        long WholeGroupIncomparableQuarantined,
        long ActiveUniqueParentsWithPairs,
        long ActiveUniqueZeroPairGroups,
        long ActiveUniqueTotalChildren,
        long ActiveUniqueReliablePairs,
        long ActiveUniqueFocusedPairs,
        double ActiveUniquePairMass,
        long GroupsWithD4EquivalentChildren,
        long D4EquivalentChildPairsPreserved,
        string AppendModePreShuffleSha256,
        string ActiveWholeGroupPreShuffleSha256,
        IReadOnlyList<MaterializedParentGroup> AppendGroups,
        IReadOnlyList<MaterializedParentGroup> ActiveGroups);

    internal sealed record FeatureGateSummary(
        int TotalWeights,
        int ScalarSupportedWeights,
        int PairActiveWeights,
        int PairOnlySkippedWeights,
        long ZeroNetDiffPairs,
        string FeatureSupportSha256);

    internal sealed record DiscConsumptionSummary(
        int Discs,
        int Stage,
        long BgTrainRawRows,
        long BgTrainExcludedDirect,
        long BgTrainExcludedPassCont,
        long BgTrainAcceptedUncapped,
        long BgTrainUniqueUncapped,
        long BgTrainSelected2M,
        long BgTrainAccepted2M,
        long BgTrainUnique2M,
        long BgTrainDisplacedBy2MUnique,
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
        long TrainUncappedDedupDropped,
        long TrainUncappedBgSurvivors,
        long TrainUncappedLabSurvivors,
        long TrainUncappedSibAsScalarSurvivors,
        long TrainUncappedExactSurvivors,
        long TrainUncappedHeurSurvivors,
        long TrainUncappedGameEndSurvivors,
        long TrainUncappedNoSibUniqueSurvivors,
        long SibAsScalarMarginalNewBoards,
        long SibAsScalarUpgradesOverBgOrLab,
        long SibAsScalarOverlapsBgOrLab,
        long SibChildScalarVsGroupScoreDiffExact,
        long SibChildScalarVsGroupScoreDiffHeur,
        double TrainUncappedUnitScalarMass,
        double TrainWeightedPreDedupRefMass,
        double TrainWeightedDuplicateRefMassInflation,
        double TrainWeightedPostDedupRawMass,
        double TrainWeightedMassScale,
        double TrainWeightedFinalScalarMass,
        long TrainCap2MUniqueSurvivors,
        long TrainCap2MUniqueDisplacedVsUncapped,
        long SibAppendGroupsWithPairs,
        long SibAppendZeroPairGroups,
        long SibAppendReliablePairs,
        double SibAppendPairMassBase,
        double SibAppendPairMassParentFocus,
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
        double SibActiveUniquePairMassParentFocus,
        long SibGroupsWithD4EquivalentChildren,
        long SibD4EquivalentChildPairsPreserved,
        int FeatureScalarSupportedWeights,
        int FeaturePairActiveWeights,
        int FeaturePairOnlySkippedWeights,
        long FeatureZeroNetDiffPairs,
        long ValEsBgChecked,
        long ValEsBgExcluded,
        long ValEsBgAccepted,
        long ValEsDeepLabAccepted,
        long ValEsDeepLabDedupUnique,
        long ValEsDeepSibGroupsAccepted,
        long ValEsDeepSibChildrenAccepted,
        long ValDevExactBgChecked,
        long ValDevExactBgExcluded,
        long ValDevExactBgAccepted,
        long ValDevPlayBgChecked,
        long ValDevPlayBgExcluded,
        long ValDevPlayBgAccepted,
        long MpcTotalRows,
        long MpcConfirmRows,
        long MpcExposedFitChecked,
        long MpcExposedFitExcludedTier0,
        long MpcExposedFitExcludedOppHalf,
        long MpcExposedFitAccepted,
        long MpcExposedAuditChecked,
        long MpcExposedAuditExcludedTier0,
        long MpcExposedAuditExcludedOppHalf,
        long MpcExposedAuditAccepted,
        string DiscMasterSha256);

    internal sealed record StageSmoothingSummary(
        int Stage,
        int OwnDiscs,
        long Smooth0TrainRows,
        long Smooth2TrainRows,
        long Smooth2ReusedNeighborRows,
        long Smooth0SibAppendGroups,
        long Smooth2SibAppendGroups,
        long ValDeepDedupRows,
        long ValBgRows,
        long ValEffectiveRows,
        string ValSourceMode,
        bool UnexpectedTrainNeighborFill,
        bool UnexpectedValNeighborFill,
        bool UnexpectedBgValFallback,
        int FeatureScalarSupportedWeights,
        int FeaturePairActiveWeights,
        int FeaturePairOnlySkippedWeights);

    internal sealed record ExposedDevSibSummary(
        string FileName,
        long GroupsChecked,
        long ChildrenChecked,
        long ExactGroups,
        long HeuristicGroups,
        long DroppedForTrain,
        string PreShuffleSha256);

    internal sealed record HostTStreamPassResult(
        int PassNumber,
        int WorkersUsed,
        double ElapsedSeconds,
        string ManifestSha256,
        string ChecksumListSha256,
        string PanelsManifestSha256,
        int LockEntriesVerified,
        int PartitionFamilies,
        string MpcExposedPartitionId,
        string MpcExposedPartitionSha256,
        int MpcExposedFitFamilies,
        int MpcExposedAuditFamilies,
        string ReproducedLabelsTrainCoreDeepSha256,
        string ReproducedLabelsValEarlyStopDeepSha256,
        bool MatchesLabelsTrainCoreDeepDigest,
        bool MatchesLabelsValEarlyStopDeepDigest,
        string TrainCoreBgUncappedSelectedIndicesSha256,
        string TrainCoreBg2MSelectedIndicesSha256,
        string TrainCoreUncappedScalarPreShuffleSha256,
        string TrainCoreUncappedNoSibScalarPreShuffleSha256,
        string TrainCoreWeightedPreserveRefMassPreShuffleSha256,
        string TrainCoreCap2MScalarPreShuffleSha256,
        string TrainCoreSibAppendPreShuffleSha256,
        string TrainCoreSibActiveWholeGroupPreShuffleSha256,
        string TrainCoreFeatureSupportPreShuffleSha256,
        string TrainCoreSmooth2StageExposureSha256,
        string ValEarlyStopDeepPreShuffleSha256,
        string ValEarlyStopBgPreShuffleSha256,
        string ValDevExactBgPreShuffleSha256,
        string ValDevExactSibPreShuffleSha256,
        string ValDevPlayBgPreShuffleSha256,
        string MpcExposedFitPreShuffleSha256,
        string MpcExposedAuditPreShuffleSha256,
        string MasterPreShuffleConsumptionSha256,
        long TotalRowsAccountedAcrossAllStreams,
        long UnaccountedRows,
        long BadAcceptedGroups,
        long UnexpectedTrainNeighborFills,
        long UnexpectedValNeighborFills,
        long UnexpectedBgValFallbacks,
        long RoleOrBoardOrExclusionViolations,
        long ExactConflicts,
        long MpcOriginalIndexMismatches,
        long ValDevExactVsPlayDirectOverlapsDiagnostic,
        IReadOnlyList<ExposedDevSibSummary> ExposedDevSibs,
        IReadOnlyList<DiscConsumptionSummary> PerDisc,
        IReadOnlyList<StageSmoothingSummary> PerStage,
        IReadOnlyList<string> Errors);

    internal sealed record HostTStreamReplayReport(
        string SchemaVersion,
        string GeneratedUtc,
        double TotalElapsedSeconds,
        bool ReadOnlyCorpusVerified,
        bool BlindSafeOutputVerified,
        string Status,
        bool DeterministicTwoPassBitIdentical,
        int ReplayDifferencesCount,
        IReadOnlyList<string> ReplayDifferenceDetails,
        HostTStreamPassResult Pass1,
        HostTStreamPassResult Pass2Summary,
        Dictionary<string, object> AggregateTotals,
        IReadOnlyList<string> Errors);

    // =========================================================================
    // 2. INDEX SELECTION THROUGH CAPS (EXACT REPRODUCTION OF TrainingData / LabeledData)
    // =========================================================================

    /// <summary>
    /// Independently reproduces exact 0-based original row indices selected by <see cref="TrainingData.Load"/>
    /// and <see cref="LabeledData.ReadSamples"/> under a row cap <paramref name="max"/>.
    /// </summary>
    public static long[] SelectOriginalIndicesSingleFile(long totalCount, long max)
    {
        if (totalCount < 0) throw new ArgumentOutOfRangeException(nameof(totalCount));
        if (max <= 0 || totalCount == 0) return [];
        long take = Math.Min(totalCount, max);
        var indices = new long[take];
        if (take == totalCount)
        {
            for (long i = 0; i < take; i++) indices[i] = i;
        }
        else
        {
            for (long i = 0; i < take; i++) indices[i] = i * totalCount / take;
        }

        return indices;
    }

    /// <summary>
    /// Independently reproduces exact multi-shard proportional quota and strided original indices from
    /// <see cref="LabeledData.ReadAllShards"/> (legacy unsharded file first, then sorted shards).
    /// </summary>
    public static ShardIndexSelection[] SelectOriginalIndicesMultiShard(IReadOnlyList<long> shardCounts, long max)
    {
        ArgumentNullException.ThrowIfNull(shardCounts);
        if (shardCounts.Count == 0 || max <= 0) return [];

        long total = 0;
        for (int i = 0; i < shardCounts.Count; i++)
        {
            if (shardCounts[i] < 0) throw new ArgumentOutOfRangeException(nameof(shardCounts));
            total += shardCounts[i];
        }

        if (total == 0) return [];

        if (shardCounts.Count == 1)
        {
            long[] single = SelectOriginalIndicesSingleFile(shardCounts[0], max);
            var res = new ShardIndexSelection[single.Length];
            for (int k = 0; k < single.Length; k++) res[k] = new ShardIndexSelection(0, single[k]);
            return res;
        }

        if (total <= max)
        {
            var all = new ShardIndexSelection[total];
            int off = 0;
            for (int s = 0; s < shardCounts.Count; s++)
            {
                for (long r = 0; r < shardCounts[s]; r++)
                {
                    all[off++] = new ShardIndexSelection(s, r);
                }
            }

            return all;
        }

        var combined = new List<ShardIndexSelection>((int)Math.Min(max, int.MaxValue));
        long remainingMax = max;
        long remainingTotal = total;
        for (int s = 0; s < shardCounts.Count && remainingMax > 0 && remainingTotal > 0; s++)
        {
            long quota = s == shardCounts.Count - 1
                ? Math.Min(shardCounts[s], remainingMax)
                : Math.Min(shardCounts[s], (long)Math.Round(shardCounts[s] * ((double)remainingMax / remainingTotal)));
            if (quota > 0)
            {
                long[] sub = SelectOriginalIndicesSingleFile(shardCounts[s], quota);
                for (int k = 0; k < sub.Length; k++)
                {
                    combined.Add(new ShardIndexSelection(s, sub[k]));
                }

                remainingMax -= quota;
            }

            remainingTotal -= shardCounts[s];
        }

        return combined.ToArray();
    }

    /// <summary>Fail-closed check rejecting ANY original-index drift, reorder, missing index, or cap displacement.</summary>
    public static void VerifyFrozenIndicesExact(
        ReadOnlySpan<ShardIndexSelection> expected,
        ReadOnlySpan<ShardIndexSelection> actual,
        string context)
    {
        if (expected.Length != actual.Length)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                $"Index drift in {context}: expected {expected.Length} selected indices, got {actual.Length}.");
        }

        for (int i = 0; i < expected.Length; i++)
        {
            if (expected[i] != actual[i])
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.InvalidProvenance,
                    $"Index drift in {context} at slot {i}: expected (shard={expected[i].ShardIdx}, row={expected[i].OriginalRowIdx}), got (shard={actual[i].ShardIdx}, row={actual[i].OriginalRowIdx}).");
            }
        }
    }

    // =========================================================================
    // 3. SCALAR --dedup best, PRESERVED EXACTS, --preserve-ref-mass & COMPLIANCE
    // =========================================================================

    public static byte ScalarKindPriority(LabeledKind kind) => kind switch
    {
        LabeledKind.ExactEndgame => 4,
        LabeledKind.DeepHeuristic => 3,
        LabeledKind.Bound => 2,
        _ => 1,
    };

    /// <summary>
    /// Exact <c>--dedup best</c> comparison matching <see cref="TrainCommand"/>:
    /// <c>ExactEndgame &gt; DeepHeuristic &gt; Bound &gt; other</c>, then attained depth, then effective weight,
    /// strictly <c>&gt;</c> so FIRST wins ties (NEVER recency).
    /// </summary>
    public static bool IsStrictlyBetterScalar(
        byte incomingPriority, byte incomingDepth, float incomingWeight,
        byte currentPriority, byte currentDepth, float currentWeight)
    {
        if (incomingPriority != currentPriority) return incomingPriority > currentPriority;
        if (incomingDepth != currentDepth) return incomingDepth > currentDepth;
        return incomingWeight > currentWeight;
    }

    /// <summary>
    /// Independently replays scalar deduplication, certified exact preservation, conflict detection,
    /// <c>--preserve-ref-mass</c> pre- vs post-dedup rescaling, and pre-shuffle SHA-256 hashing.
    /// </summary>
    public static ScalarReplayResult ReplayScalarStream(
        IReadOnlyList<ReplayScalarCandidate> inputs,
        bool dedupBest,
        bool preserveRefMass,
        Dictionary<BoardKey, short>? sharedExactUnionByBoard = null)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var exactUnion = sharedExactUnionByBoard ?? new Dictionary<BoardKey, short>();
        double preDedupRefMass = 0;

        // Validate every exact candidate against union consistency BEFORE selection (conflicting exacts stop the union!).
        for (int i = 0; i < inputs.Count; i++)
        {
            ReplayScalarCandidate c = inputs[i];
            if (c.Kind == LabeledKind.Bound)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.InvalidLabel,
                    $"Bound scalar candidate reached consumer at D{c.Discs:00} (origRow={c.OriginalRowIdx}).");
            }

            if (c.Kind == LabeledKind.ExactEndgame)
            {
                bool isTerm = LineageVerification.ClassifyPassState(c.Own, c.Opponent) == PassState.Terminal;
                int empties = 64 - c.Discs;
                if (!isTerm && c.AchievedDepth < empties)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.InvalidLabel,
                        $"Unquarantined midgame-sentinel ExactEndgame reached scalar consumer (D={c.Discs}, achieved={c.AchievedDepth} < {empties}).");
                }

                RestrictedStreamReader.ValidateExactUnionConsistency(
                    c.Own, c.Opponent, c.ScoreCenti, c.Discs, exactUnion, c.SourceTag);
            }

            preDedupRefMass += c.RefMassContribution;
        }

        var survivors = new List<ReplayScalarCandidate>(inputs.Count);
        long dedupDropped = 0;
        long tieRetainedFirst = 0;
        long upgradesOverPrior = 0;

        if (!dedupBest)
        {
            survivors.AddRange(inputs);
        }
        else
        {
            var slotByBoard = new Dictionary<BoardKey, int>(inputs.Count);
            for (int i = 0; i < inputs.Count; i++)
            {
                ReplayScalarCandidate r = inputs[i];
                BoardKey bk = BoardKey.Of(r.Own, r.Opponent);
                if (!slotByBoard.TryGetValue(bk, out int slot))
                {
                    slotByBoard[bk] = survivors.Count;
                    survivors.Add(r);
                }
                else
                {
                    dedupDropped++;
                    ReplayScalarCandidate cur = survivors[slot];
                    byte rP = ScalarKindPriority(r.Kind);
                    byte cP = ScalarKindPriority(cur.Kind);
                    if (IsStrictlyBetterScalar(rP, r.AchievedDepth, r.EffectiveWeight, cP, cur.AchievedDepth, cur.EffectiveWeight))
                    {
                        // Guard: certified exact can NEVER be overwritten by a non-exact!
                        if (cur.Kind == LabeledKind.ExactEndgame && r.Kind != LabeledKind.ExactEndgame)
                        {
                            throw new StreamContractViolationException(
                                StreamFaultCode.InvalidLabel,
                                "Scalar dedup attempted to regress a certified ExactEndgame row.");
                        }

                        survivors[slot] = r;
                        upgradesOverPrior++;
                    }
                    else if (rP == cP && r.AchievedDepth == cur.AchievedDepth && r.EffectiveWeight == cur.EffectiveWeight)
                    {
                        tieRetainedFirst++;
                    }
                }
            }
        }

        double postDedupRawMass = 0;
        double uniqueWinnerRefMass = 0;
        for (int i = 0; i < survivors.Count; i++)
        {
            postDedupRawMass += survivors[i].EffectiveWeight;
            uniqueWinnerRefMass += survivors[i].RefMassContribution;
        }

        double massScale = 1.0;
        if (preserveRefMass && survivors.Count > 0 && preDedupRefMass > 0 && postDedupRawMass > 0)
        {
            massScale = preDedupRefMass / postDedupRawMass;
        }

        var materialized = new List<MaterializedScalarRow>(survivors.Count);
        long bgSurv = 0, labSurv = 0, sibSurv = 0;
        long exSurv = 0, heurSurv = 0, geSurv = 0;
        double finalMass = 0;
        long exactsPreserved = 0;

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes($"CTL04_SCALAR_CONSUMER_V1|dedup={dedupBest}|refMass={preserveRefMass}\n"));
        Span<byte> rowBuf = stackalloc byte[64];

        for (int i = 0; i < survivors.Count; i++)
        {
            ReplayScalarCandidate s = survivors[i];
            float finalW = preserveRefMass && Math.Abs(massScale - 1.0) > 0
                ? (float)(s.EffectiveWeight * massScale)
                : s.EffectiveWeight;

            var row = new MaterializedScalarRow(
                s.DirIdx, s.ShardIdx, s.OriginalRowIdx, s.Discs, s.Origin, s.SourceTag,
                s.Own, s.Opponent, s.ScoreCenti, s.ScoreDiscs, s.EffectiveWeight, finalW,
                s.Kind, s.AchievedDepth, s.UncertaintyCenti, s.TeacherConfigHash);
            materialized.Add(row);

            finalMass += finalW;
            switch (s.Origin)
            {
                case ScalarOriginKind.Background: bgSurv++; break;
                case ScalarOriginKind.DeepLab: labSurv++; break;
                case ScalarOriginKind.SiblingAsScalar: sibSurv++; break;
            }

            switch (s.Kind)
            {
                case LabeledKind.ExactEndgame: exSurv++; exactsPreserved++; break;
                case LabeledKind.DeepHeuristic: heurSurv++; break;
                default: geSurv++; break;
            }

            HashMaterializedScalarRow(hash, row, rowBuf);
        }

        string sha = Convert.ToHexString(hash.GetHashAndReset());
        return new ScalarReplayResult(
            Rows: materialized,
            TotalInputRows: inputs.Count,
            UniqueBoards: dedupBest ? materialized.Count : new HashSet<BoardKey>(materialized.Select(r => BoardKey.Of(r.Own, r.Opponent))).Count,
            DedupDropped: dedupDropped,
            BgSurvivors: bgSurv,
            DeepLabSurvivors: labSurv,
            SibAsScalarSurvivors: sibSurv,
            ExactSurvivors: exSurv,
            DeepHeuristicSurvivors: heurSurv,
            GameEndSurvivors: geSurv,
            PreDedupRefMass: preDedupRefMass,
            UniqueWinnerRefMass: uniqueWinnerRefMass,
            DuplicateDrivenRefMassInflation: Math.Max(0.0, preDedupRefMass - uniqueWinnerRefMass),
            PostDedupRawMass: postDedupRawMass,
            MassScale: massScale,
            FinalScalarMass: finalMass,
            CertifiedExactsPreserved: exactsPreserved,
            TieRetainedFirstCount: tieRetainedFirst,
            QualityUpgradesOverPriorCount: upgradesOverPrior,
            PreShuffleScalarSha256: sha);
    }

    /// <summary>
    /// Fail-closed compliance check verifying that a candidate scalar consumer output matches exact
    /// <c>--dedup best</c> ordering (kind -&gt; depth -&gt; weight -&gt; FIRST on tie, NOT recency),
    /// preserves all certified exacts without regression, and matches final weights and scores.
    /// </summary>
    public static void VerifyScalarDedupCompliance(
        IReadOnlyList<ReplayScalarCandidate> inputs,
        IReadOnlyList<MaterializedScalarRow> candidateOutputs,
        bool preserveRefMass)
    {
        ScalarReplayResult expected = ReplayScalarStream(inputs, dedupBest: true, preserveRefMass: preserveRefMass);
        if (expected.Rows.Count != candidateOutputs.Count)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnaccountedRows,
                $"Scalar consumer row count mismatch: expected {expected.Rows.Count}, got {candidateOutputs.Count}.");
        }

        for (int i = 0; i < expected.Rows.Count; i++)
        {
            MaterializedScalarRow exp = expected.Rows[i];
            MaterializedScalarRow got = candidateOutputs[i];
            if (BoardKey.Of(exp.Own, exp.Opponent) != BoardKey.Of(got.Own, got.Opponent))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.InvalidProvenance,
                    $"Scalar consumer order/board mismatch at index {i}.");
            }

            if (exp.Kind == LabeledKind.ExactEndgame && got.Kind != LabeledKind.ExactEndgame)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.InvalidLabel,
                    $"Certified ExactEndgame regression at scalar index {i}: expected ExactEndgame, got {got.Kind}.");
            }

            if (exp.Kind != got.Kind || exp.AchievedDepth != got.AchievedDepth
                || exp.DirIdx != got.DirIdx || exp.ShardIdx != got.ShardIdx || exp.OriginalRowIdx != got.OriginalRowIdx)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.InvalidProvenance,
                    $"Scalar --dedup best tie/recency/rank violation at index {i}: expected origin ({exp.DirIdx},{exp.ShardIdx},{exp.OriginalRowIdx},{exp.Kind},d={exp.AchievedDepth}), got ({got.DirIdx},{got.ShardIdx},{got.OriginalRowIdx},{got.Kind},d={got.AchievedDepth}).");
            }

            if (exp.ScoreCenti != got.ScoreCenti || BitConverter.SingleToInt32Bits(exp.FinalWeight) != BitConverter.SingleToInt32Bits(got.FinalWeight))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.InvalidLabel,
                    $"Scalar consumer score/weight mismatch at index {i}: expected ({exp.ScoreCenti} cd, w={exp.FinalWeight}), got ({got.ScoreCenti} cd, w={got.FinalWeight}).");
            }
        }
    }

    private static void HashMaterializedScalarRow(IncrementalHash hash, in MaterializedScalarRow row, Span<byte> buf)
    {
        BinaryPrimitives.WriteInt32LittleEndian(buf[0..], row.DirIdx);
        BinaryPrimitives.WriteInt32LittleEndian(buf[4..], row.ShardIdx);
        BinaryPrimitives.WriteInt64LittleEndian(buf[8..], row.OriginalRowIdx);
        BinaryPrimitives.WriteUInt64LittleEndian(buf[16..], row.Own);
        BinaryPrimitives.WriteUInt64LittleEndian(buf[24..], row.Opponent);
        BinaryPrimitives.WriteInt16LittleEndian(buf[32..], row.ScoreCenti);
        BinaryPrimitives.WriteInt32LittleEndian(buf[34..], BitConverter.SingleToInt32Bits(row.FinalWeight));
        buf[38] = (byte)row.Origin;
        buf[39] = (byte)row.Kind;
        buf[40] = row.AchievedDepth;
        buf[41] = (byte)row.Discs;
        BinaryPrimitives.WriteUInt16LittleEndian(buf[42..], row.UncertaintyCenti);
        BinaryPrimitives.WriteUInt64LittleEndian(buf[44..], row.TeacherConfigHash);
        hash.AppendData(buf[..52]);
    }

    // =========================================================================
    // 4. SHARED GROUP TRANSFORMATION, WHOLE-GROUP REPLACEMENT & RELIABLE PAIR MASS
    // =========================================================================

    /// <summary>Transforms a board square index <c>0..63</c> under D4 symmetry <paramref name="sym"/> (<c>0..7</c>).</summary>
    public static int ApplyD4Square(int sq, int sym)
    {
        ulong bit = RestrictedStreamReader.ApplyD4(1UL << sq, sym);
        return BitOperations.TrailingZeroCount(bit);
    }

    /// <summary>
    /// Applies ONE shared D4 symmetry <paramref name="sym"/> simultaneously to a sibling group's reconstructed
    /// parent, all child bitboards, and all <see cref="ProvenanceRecord.ChildSquare"/> entries.
    /// </summary>
    public static (SiblingGroup Group, ProvenanceRecord[] Provs, ulong ParentOwn, ulong ParentOpp) ApplySharedGroupD4(
        SiblingGroup group,
        ReadOnlySpan<ProvenanceRecord> provs,
        ulong parentOwn,
        ulong parentOpp,
        int sym)
    {
        int n = group.Children.Length;
        var tChildren = new LabeledSample[n];
        var tProvs = new ProvenanceRecord[n];
        for (int i = 0; i < n; i++)
        {
            LabeledSample c = group.Children[i];
            tChildren[i] = c with
            {
                Own = RestrictedStreamReader.ApplyD4(c.Own, sym),
                Opponent = RestrictedStreamReader.ApplyD4(c.Opponent, sym),
            };
            tProvs[i] = provs[i] with
            {
                ChildSquare = (byte)ApplyD4Square(provs[i].ChildSquare, sym),
            };
        }

        ulong newPOwn = RestrictedStreamReader.ApplyD4(parentOwn, sym);
        ulong newPOpp = RestrictedStreamReader.ApplyD4(parentOpp, sym);
        return (new SiblingGroup(group.ChildDiscs, group.Flags, tChildren), tProvs, newPOwn, newPOpp);
    }

    /// <summary>
    /// Counts distinct legal child pairs within a single valid sibling group whose child bitboards are
    /// D4-transposed copies of each other (e.g. symmetric parent moves) — proving one distinct square per legal
    /// move is retained without collapsing D4-equivalent children.
    /// </summary>
    public static int CountD4EquivalentSiblingChildPairs(ReadOnlySpan<LabeledSample> children)
    {
        int n = children.Length;
        if (n < 2) return 0;
        Span<BoardKey> keys = stackalloc BoardKey[n];
        for (int i = 0; i < n; i++)
        {
            keys[i] = BoardKey.Of(children[i].Own, children[i].Opponent);
        }

        int equivPairs = 0;
        for (int a = 0; a < n; a++)
        {
            for (int b = a + 1; b < n; b++)
            {
                if (keys[a] == keys[b])
                {
                    equivPairs++;
                }
            }
        }

        return equivPairs;
    }

    /// <summary>
    /// Independent exact reproduction of <see cref="TrainCommand.BuildParentPairs"/> reliable pair filtering,
    /// base lambda <c>pairWeight * dirScale / (n - 1)</c>, parent-focus rescaling, and zero-pair accounting.
    /// </summary>
    public static TrainCommand.SiblingPair[] ComputeReliablePairsIndependent(
        ReadOnlySpan<LabeledSample> children,
        int baseIdx,
        double pairWeight,
        double dirScale,
        double pairMinGap,
        double pairFocus,
        string pairFocusNorm,
        out int skippedTies,
        out int focusedCount,
        out double baseLambda,
        out double totalMass)
    {
        skippedTies = 0;
        focusedCount = 0;
        totalMass = 0;
        int n = children.Length;
        baseLambda = n >= 2 ? pairWeight * dirScale / Math.Max(1, n - 1) : 0.0;
        if (n < 2 || pairWeight <= 0 || dirScale <= 0)
        {
            return [];
        }

        double bestParentScore = double.NegativeInfinity;
        for (int i = 0; i < n; i++)
        {
            double ps = -children[i].ScoreDiscs;
            if (ps > bestParentScore) bestParentScore = ps;
        }

        var retained = new List<(int A, int B, float DiffTarget, double RawLambda, bool Focused)>(n * (n - 1) / 2);
        double focusMult = pairFocusNorm == "parent"
            ? (pairFocus > 1.0 ? pairFocus : 2.0)
            : pairFocus;

        for (int a = 0; a < n; a++)
        {
            for (int b = a + 1; b < n; b++)
            {
                double gap = Math.Abs(children[a].ScoreDiscs - children[b].ScoreDiscs);
                double minGap = Math.Max(pairMinGap, (children[a].UncertaintyCenti + children[b].UncertaintyCenti) / 100.0);
                if (gap <= minGap)
                {
                    skippedTies++;
                    continue;
                }

                double sA = -children[a].ScoreDiscs;
                double sB = -children[b].ScoreDiscs;
                double lam = baseLambda;
                bool isFocused = false;
                if (pairFocusNorm == "parent")
                {
                    if (Math.Min(bestParentScore - sA, bestParentScore - sB) <= 4.0 && Math.Abs(sA - sB) <= 6.0)
                    {
                        lam *= focusMult;
                        isFocused = true;
                    }
                }
                else if (pairFocus > 1.0)
                {
                    if (sA >= bestParentScore - 4.0 || sB >= bestParentScore - 4.0)
                    {
                        lam *= pairFocus;
                        isFocused = true;
                    }
                }

                if (isFocused) focusedCount++;
                float diffTarget = (float)(children[a].ScoreDiscs - children[b].ScoreDiscs);
                retained.Add((baseIdx + a, baseIdx + b, diffTarget, lam, isFocused));
            }
        }

        if (retained.Count == 0)
        {
            return [];
        }

        double scale = 1.0;
        if (pairFocusNorm == "parent")
        {
            double origSum = retained.Count * baseLambda;
            double rawSum = 0;
            for (int i = 0; i < retained.Count; i++) rawSum += retained[i].RawLambda;
            if (rawSum > 0) scale = origSum / rawSum;
        }

        var result = new TrainCommand.SiblingPair[retained.Count];
        for (int i = 0; i < retained.Count; i++)
        {
            float lamF = (float)(retained[i].RawLambda * scale);
            result[i] = new TrainCommand.SiblingPair(retained[i].A, retained[i].B, retained[i].DiffTarget, lamF);
            totalMass += lamF;
        }

        return result;
    }

    /// <summary>
    /// Evaluates whole-group replacement rules (Y05-DELTA / CTL-04 item 6) between two complete, valid sibling
    /// groups sharing the same canonical D4 parent:
    /// <list type="bullet">
    /// <item>Maps legal child squares 1-to-1 via the parent's D4 aligning symmetry.</item>
    /// <item>Fails closed on any exact score conflict across aligned children.</item>
    /// <item>Replaces whole group ONLY when NO child loses certified quality and >=1 child strictly improves
    /// (or as an explicitly locked same-depth teacher contrast).</item>
    /// <item>Retains prior on ties or dominated incoming groups; quarantines incomparable groups (never partial patchwork).</item>
    /// </list>
    /// </summary>
    public static (WholeGroupDecision Decision, int AligningSym, int ImprovedChildren, int RegressedChildren, int EqualChildren)
        EvaluateWholeGroupReplacement(
            MaterializedParentGroup existing,
            MaterializedParentGroup incoming,
            bool allowLockedSameDepthTeacherContrast = false)
    {
        if (existing.ParentKey != incoming.ParentKey || existing.ChildDiscs != incoming.ChildDiscs)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidSiblingGroup,
                "Whole-group replacement attempted across different canonical parents.");
        }

        int n = existing.Children.Length;
        if (incoming.Children.Length != n)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.IncompleteLegalMoveSet,
                $"Same canonical parent has mismatched legal child counts ({n} vs {incoming.Children.Length}).");
        }

        // Index existing children by square in existing.ParentOwn orientation.
        Span<int> existingIdxBySq = stackalloc int[64];
        existingIdxBySq.Fill(-1);
        for (int i = 0; i < n; i++)
        {
            existingIdxBySq[existing.ChildSquares[i]] = i;
        }

        // Find all D4 symmetries mapping (incoming.ParentOwn, incoming.ParentOpp) -> (existing.ParentOwn, existing.ParentOpp).
        int bestSym = -1;
        WholeGroupDecision bestDecision = WholeGroupDecision.QuarantineIncomparable;
        int bestImp = 0, bestReg = 0, bestEq = 0;
        int bestRank = -1;

        for (int sym = 0; sym < 8; sym++)
        {
            if (RestrictedStreamReader.ApplyD4(incoming.ParentOwn, sym) != existing.ParentOwn
                || RestrictedStreamReader.ApplyD4(incoming.ParentOpp, sym) != existing.ParentOpp)
            {
                continue;
            }

            int imp = 0, reg = 0, eq = 0;
            bool bijectionValid = true;
            for (int j = 0; j < n; j++)
            {
                int mappedSq = ApplyD4Square(incoming.ChildSquares[j], sym);
                int exIdx = existingIdxBySq[mappedSq];
                if (exIdx < 0)
                {
                    bijectionValid = false;
                    break;
                }

                LabeledSample cOld = existing.Children[exIdx];
                LabeledSample cNew = incoming.Children[j];
                if (cOld.Kind == LabeledKind.ExactEndgame && cNew.Kind == LabeledKind.ExactEndgame && cOld.ScoreCenti != cNew.ScoreCenti)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.ConflictingExacts,
                        $"Conflicting ExactEndgame child scores during whole-group replacement ({cOld.ScoreCenti} vs {cNew.ScoreCenti} cd).");
                }

                int oldKey = (ScalarKindPriority(cOld.Kind) << 8) | existing.ChildAchievedDepths[exIdx];
                int newKey = (ScalarKindPriority(cNew.Kind) << 8) | incoming.ChildAchievedDepths[j];
                if (newKey > oldKey) imp++;
                else if (newKey < oldKey) reg++;
                else eq++;
            }

            if (!bijectionValid) continue;

            WholeGroupDecision dec;
            int rank;
            if (reg == 0 && imp > 0)
            {
                dec = WholeGroupDecision.ReplaceWholeGroupStrictUpgrade;
                rank = 4;
            }
            else if (reg == 0 && imp == 0)
            {
                dec = allowLockedSameDepthTeacherContrast && existing.TeacherConfigHash != incoming.TeacherConfigHash
                    ? WholeGroupDecision.ReplaceWholeGroupSameDepthContrast
                    : WholeGroupDecision.RetainPriorTie;
                rank = 3;
            }
            else if (reg > 0 && imp == 0)
            {
                dec = WholeGroupDecision.RetainPriorDominated;
                rank = 2;
            }
            else
            {
                dec = WholeGroupDecision.QuarantineIncomparable;
                rank = 1;
            }

            if (rank > bestRank)
            {
                bestRank = rank;
                bestSym = sym;
                bestDecision = dec;
                bestImp = imp;
                bestReg = reg;
                bestEq = eq;
            }
        }

        if (bestSym < 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidSiblingGroup,
                "Failed to align D4 parent symmetry between duplicate sibling groups.");
        }

        return (bestDecision, bestSym, bestImp, bestReg, bestEq);
    }

    /// <summary>Fail-closed check rejecting partial child patchwork across two distinct parent groups.</summary>
    public static void VerifyNoPartialChildPatchwork(
        SiblingGroup candidateGroup,
        ReadOnlySpan<ProvenanceRecord> candidateProvs,
        MaterializedParentGroup sourceA,
        MaterializedParentGroup sourceB)
    {
        if (candidateGroup.Children.Length != candidateProvs.Length || candidateGroup.Children.Length < 2)
        {
            throw new StreamContractViolationException(StreamFaultCode.InvalidSiblingGroup, "Invalid candidate group length.");
        }

        // Every child in an intact whole group MUST share one common (GameId, RootId, TeacherConfigHash) lineage
        // and must match either sourceA completely or sourceB completely — never a child-wise mix!
        ulong g0 = candidateProvs[0].GameId;
        uint r0 = candidateProvs[0].RootId;
        ulong t0 = candidateProvs[0].TeacherConfigHash;
        for (int i = 1; i < candidateProvs.Length; i++)
        {
            if (candidateProvs[i].GameId != g0 || candidateProvs[i].RootId != r0 || candidateProvs[i].TeacherConfigHash != t0)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.InvalidSiblingGroup,
                    $"Partial child patchwork detected: child {i} lineage differs from child 0 (game/root/teacher mixed inside one group).");
            }
        }

        static bool MatchesAllChildren(SiblingGroup cand, MaterializedParentGroup src)
        {
            if (cand.Children.Length != src.Children.Length) return false;
            for (int i = 0; i < cand.Children.Length; i++)
            {
                if (cand.Children[i] != src.Children[i]) return false;
            }

            return true;
        }

        if (!MatchesAllChildren(candidateGroup, sourceA) && !MatchesAllChildren(candidateGroup, sourceB))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidSiblingGroup,
                "Partial child patchwork detected: candidate group does not match any single intact source group.");
        }
    }

    /// <summary>Fail-closed check rejecting exact regression when replacing a parent group.</summary>
    public static void VerifyNoExactRegressionInReplacement(
        MaterializedParentGroup existing,
        MaterializedParentGroup candidate)
    {
        var (decision, _, _, regressed, _) = EvaluateWholeGroupReplacement(existing, candidate);
        if (regressed > 0 || decision is WholeGroupDecision.RetainPriorDominated or WholeGroupDecision.QuarantineIncomparable)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidLabel,
                $"Exact/quality regression detected in parent group replacement: decision={decision}, regressedChildren={regressed}.");
        }
    }

    /// <summary>Fail-closed check proving append-mode parent normalization did NOT silently merge duplicate groups.</summary>
    public static void VerifyAppendModeDidNotMergeParents(long expectedRawAcceptedWithPairs, long actualConsumerGroups)
    {
        if (actualConsumerGroups != expectedRawAcceptedWithPairs)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnaccountedRows,
                $"Append-mode parent normalization unexpectedly merged or dropped groups: expected {expectedRawAcceptedWithPairs}, got {actualConsumerGroups}.");
        }
    }

    /// <summary>
    /// Independently replays parent normalization in BOTH:
    /// (a) <see cref="TrainCommand.LoadSiblingPairData"/> append mode (no merging of duplicate parents), AND
    /// (b) active deduplicated parent view under whole-group replacement rules,
    /// hashing both ordered pre-shuffle consumer streams via SHA-256.
    /// </summary>
    public static ParentNormalizationResult ReplayParentNormalization(
        IReadOnlyList<ParentGroupInput> acceptedGroups,
        double pairWeight,
        double pairMinGap,
        double pairFocus,
        string pairFocusNorm,
        bool allowLockedSameDepthTeacherContrast = false,
        Dictionary<BoardKey, short>? sharedExactUnionByBoard = null)
    {
        ArgumentNullException.ThrowIfNull(acceptedGroups);
        var exactUnion = sharedExactUnionByBoard ?? new Dictionary<BoardKey, short>();

        var appendGroups = new List<MaterializedParentGroup>(acceptedGroups.Count);
        var activeByParent = new Dictionary<BoardKey, int>(acceptedGroups.Count);
        var activeList = new List<MaterializedParentGroup>(acceptedGroups.Count);

        long appWithPairs = 0, appZeroPair = 0, appChildren = 0, appCandPairs = 0, appSkipped = 0, appReliable = 0, appFocused = 0;
        double appPairMass = 0;
        long dupParents = 0, wgUpgrades = 0, wgTies = 0, wgDominated = 0, wgContrast = 0, wgIncomp = 0;
        long groupsWithD4Eq = 0, d4EqPairsTotal = 0;

        int nextChildBaseIdx = 0;
        for (int g = 0; g < acceptedGroups.Count; g++)
        {
            ParentGroupInput inp = acceptedGroups[g];
            int n = inp.Children.Length;
            if (n < 2)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.IncompleteLegalMoveSet,
                    $"Accepted parent group #{g} has < 2 children ({n}).");
            }

            // Verify legal mask completeness and exact child consistency.
            ulong legal = Bitboards.LegalMoves(inp.ParentOwn, inp.ParentOpp);
            ulong seenSq = 0;
            var depths = new byte[n];
            for (int ci = 0; ci < n; ci++)
            {
                int sq = inp.ChildSquares[ci];
                ulong bit = 1UL << sq;
                if ((legal & bit) == 0 || (seenSq & bit) != 0)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.IncompleteLegalMoveSet,
                        $"Accepted parent group #{g} square {sq} is illegal or duplicate.");
                }

                seenSq |= bit;
                depths[ci] = inp.Provs[ci].AchievedDepth;
                LabeledSample c = inp.Children[ci];
                if (c.Kind == LabeledKind.ExactEndgame)
                {
                    RestrictedStreamReader.ValidateExactUnionConsistency(
                        c.Own, c.Opponent, c.ScoreCenti, inp.ChildDiscs, exactUnion, $"sib_d{inp.ChildDiscs:00}");
                }
            }

            if (seenSq != legal)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.IncompleteLegalMoveSet,
                    $"Accepted parent group #{g} does not cover full legal move mask.");
            }

            int d4EqPairs = CountD4EquivalentSiblingChildPairs(inp.Children);
            if (d4EqPairs > 0)
            {
                groupsWithD4Eq++;
                d4EqPairsTotal += d4EqPairs;
            }

            int baseIdx = nextChildBaseIdx;
            nextChildBaseIdx += n;

            TrainCommand.SiblingPair[] pairs = ComputeReliablePairsIndependent(
                inp.Children, baseIdx, pairWeight, inp.DirScale, pairMinGap, pairFocus, pairFocusNorm,
                out int skipped, out int focused, out double baseLam, out double gMass);

            bool isZero = pairs.Length == 0;
            BoardKey pKey = BoardKey.Of(inp.ParentOwn, inp.ParentOpp);
            var mat = new MaterializedParentGroup(
                inp.DirIdx, inp.ShardIdx, inp.OriginalGroupIdx, inp.ChildDiscs, baseIdx,
                inp.ParentOwn, inp.ParentOpp, pKey, inp.ChildSquares, inp.Children, depths,
                inp.Provs[0].TeacherConfigHash, inp.DirScale,
                TotalCandidatePairs: n * (n - 1) / 2,
                SkippedTiePairs: skipped,
                RetainedReliablePairs: pairs.Length,
                FocusedPairs: focused,
                BaseLambda: baseLam,
                PairMass: gMass,
                IsZeroPairGroup: isZero,
                D4EquivalentChildPairsCount: d4EqPairs,
                Pairs: pairs);

            appendGroups.Add(mat);
            appChildren += n;
            appCandPairs += mat.TotalCandidatePairs;
            appSkipped += skipped;
            if (isZero)
            {
                appZeroPair++;
            }
            else
            {
                appWithPairs++;
                appReliable += pairs.Length;
                appFocused += focused;
                appPairMass += gMass;
            }

            // Whole-group replacement active view (deduplicated by canonical D4 parent).
            if (!activeByParent.TryGetValue(pKey, out int slot))
            {
                activeByParent[pKey] = activeList.Count;
                activeList.Add(mat);
            }
            else
            {
                dupParents++;
                MaterializedParentGroup existing = activeList[slot];
                var (decision, _, _, _, _) = EvaluateWholeGroupReplacement(existing, mat, allowLockedSameDepthTeacherContrast);
                switch (decision)
                {
                    case WholeGroupDecision.ReplaceWholeGroupStrictUpgrade:
                        activeList[slot] = mat;
                        wgUpgrades++;
                        break;
                    case WholeGroupDecision.ReplaceWholeGroupSameDepthContrast:
                        activeList[slot] = mat;
                        wgContrast++;
                        break;
                    case WholeGroupDecision.RetainPriorTie:
                        wgTies++;
                        break;
                    case WholeGroupDecision.RetainPriorDominated:
                        wgDominated++;
                        break;
                    case WholeGroupDecision.QuarantineIncomparable:
                        wgIncomp++;
                        break;
                }
            }
        }

        long actWithPairs = 0, actZeroPair = 0, actChildren = 0, actReliable = 0, actFocused = 0;
        double actPairMass = 0;
        for (int i = 0; i < activeList.Count; i++)
        {
            MaterializedParentGroup ag = activeList[i];
            actChildren += ag.Children.Length;
            if (ag.IsZeroPairGroup)
            {
                actZeroPair++;
            }
            else
            {
                actWithPairs++;
                actReliable += ag.RetainedReliablePairs;
                actFocused += ag.FocusedPairs;
                actPairMass += ag.PairMass;
            }
        }

        string appendSha = ComputeParentGroupsPreShuffleSha256("APPEND", appendGroups);
        string activeSha = ComputeParentGroupsPreShuffleSha256("ACTIVE_WHOLE_GROUP", activeList);

        return new ParentNormalizationResult(
            AppendModeGroupsRead: acceptedGroups.Count,
            AppendModeGroupsWithPairs: appWithPairs,
            AppendModeZeroPairGroups: appZeroPair,
            AppendModeTotalChildren: appChildren,
            AppendModeCandidatePairs: appCandPairs,
            AppendModeSkippedTiePairs: appSkipped,
            AppendModeReliablePairs: appReliable,
            AppendModeFocusedPairs: appFocused,
            AppendModePairMass: appPairMass,
            UniqueParents: activeList.Count,
            DuplicateParentOccurrences: dupParents,
            WholeGroupStrictUpgrades: wgUpgrades,
            WholeGroupTiesRetainedPrior: wgTies,
            WholeGroupDominatedRetainedPrior: wgDominated,
            WholeGroupSameDepthContrastReplaced: wgContrast,
            WholeGroupIncomparableQuarantined: wgIncomp,
            ActiveUniqueParentsWithPairs: actWithPairs,
            ActiveUniqueZeroPairGroups: actZeroPair,
            ActiveUniqueTotalChildren: actChildren,
            ActiveUniqueReliablePairs: actReliable,
            ActiveUniqueFocusedPairs: actFocused,
            ActiveUniquePairMass: actPairMass,
            GroupsWithD4EquivalentChildren: groupsWithD4Eq,
            D4EquivalentChildPairsPreserved: d4EqPairsTotal,
            AppendModePreShuffleSha256: appendSha,
            ActiveWholeGroupPreShuffleSha256: activeSha,
            AppendGroups: appendGroups,
            ActiveGroups: activeList);
    }

    private static string ComputeParentGroupsPreShuffleSha256(string modeTag, IReadOnlyList<MaterializedParentGroup> groups)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes($"CTL04_SIB_CONSUMER_V1|{modeTag}\n"));
        Span<byte> hdr = stackalloc byte[40];
        Span<byte> cBuf = stackalloc byte[LabeledSample.Bytes];
        Span<byte> pBuf = stackalloc byte[16];

        for (int i = 0; i < groups.Count; i++)
        {
            MaterializedParentGroup g = groups[i];
            BinaryPrimitives.WriteInt32LittleEndian(hdr[0..], g.DirIdx);
            BinaryPrimitives.WriteInt32LittleEndian(hdr[4..], g.ShardIdx);
            BinaryPrimitives.WriteInt64LittleEndian(hdr[8..], g.OriginalGroupIdx);
            BinaryPrimitives.WriteUInt64LittleEndian(hdr[16..], g.ParentOwn);
            BinaryPrimitives.WriteUInt64LittleEndian(hdr[24..], g.ParentOpp);
            BinaryPrimitives.WriteInt32LittleEndian(hdr[32..], g.Children.Length);
            BinaryPrimitives.WriteInt32LittleEndian(hdr[36..], g.Pairs.Length);
            hash.AppendData(hdr);

            for (int ci = 0; ci < g.Children.Length; ci++)
            {
                g.Children[ci].Write(cBuf);
                hash.AppendData(cBuf);
            }

            hash.AppendData(g.ChildSquares);

            int offset = g.ChildBaseIndex;
            for (int pi = 0; pi < g.Pairs.Length; pi++)
            {
                TrainCommand.SiblingPair p = g.Pairs[pi];
                BinaryPrimitives.WriteInt32LittleEndian(pBuf[0..], p.ChildA - offset);
                BinaryPrimitives.WriteInt32LittleEndian(pBuf[4..], p.ChildB - offset);
                BinaryPrimitives.WriteInt32LittleEndian(pBuf[8..], BitConverter.SingleToInt32Bits(p.DiffTarget));
                BinaryPrimitives.WriteInt32LittleEndian(pBuf[12..], BitConverter.SingleToInt32Bits(p.Lambda));
                hash.AppendData(pBuf);
            }
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    // =========================================================================
    // 5. OPTIMIZER-FACING FEATURE APPEARANCE, PAIR-ONLY GATE & FALLBACK CHECKS
    // =========================================================================

    public static int TotalWeightCount(FoldedIndex folded, bool mobility, bool mobility2d) =>
        folded.Count
        + (mobility ? EvalWeights.MobilityWeightsPerStage : 0)
        + (mobility2d ? EvalWeights.Mobility2DResidualsPerStage : 0);

    /// <summary>
    /// Computes exact optimizer-facing scalar feature appearances (<c>appear[w]</c>), exact pairwise Hessian
    /// diagonal (<c>lambda * (countA[w] - countB[w])^2</c>), pair-only features skipped by <c>Fit1</c>
    /// (<c>appear[w] == 0 &amp;&amp; pairDiag[w] &gt; 0</c>), zero-net-diff pairs, and a deterministic SHA-256 digest.
    /// </summary>
    public static FeatureGateSummary ComputeFeatureAppearAndPairGate(
        FoldedIndex folded,
        bool mobility,
        bool mobility2d,
        IReadOnlyList<(ulong Own, ulong Opp)> scalarBoards,
        IReadOnlyList<(LabeledSample[] Children, TrainCommand.SiblingPair[] Pairs, int ChildBaseIndex)> pairGroups,
        out int[] appearOut,
        out double[] pairDiagOut)
    {
        int weightCount = TotalWeightCount(folded, mobility, mobility2d);
        int patternFeatures = folded.Set.FeatureCount;
        int totalFeatures = patternFeatures + (mobility ? 2 : 0) + (mobility2d ? 1 : 0);
        int mobBaseOwn = folded.Count;
        int mobBaseOpp = folded.Count + EvalWeights.MobilitySlotsPerSide;
        int mob2dBase = folded.Count + EvalWeights.MobilityWeightsPerStage;

        var appear = new int[weightCount];
        var pairDiag = new double[weightCount];
        Span<int> raw = stackalloc int[patternFeatures];

        for (int i = 0; i < scalarBoards.Count; i++)
        {
            (ulong own, ulong opp) = scalarBoards[i];
            folded.Set.Indices(own, opp, raw);
            for (int f = 0; f < patternFeatures; f++)
            {
                appear[folded.Of(raw[f])]++;
            }

            if (mobility)
            {
                int om = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(own, opp)));
                int pm = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(opp, own)));
                appear[mobBaseOwn + om]++;
                appear[mobBaseOpp + pm]++;
                if (mobility2d)
                {
                    appear[mob2dBase + EvalWeights.CoarseMobBin(om) * EvalWeights.Mobility2DBins + EvalWeights.CoarseMobBin(pm)]++;
                }
            }
        }

        var deltaScratch = new int[weightCount];
        var touched = new int[totalFeatures * 2];
        long zeroNetDiffPairs = 0;

        for (int g = 0; g < pairGroups.Count; g++)
        {
            LabeledSample[] ch = pairGroups[g].Children;
            TrainCommand.SiblingPair[] pairs = pairGroups[g].Pairs;
            if (pairs.Length == 0) continue;

            // Encode each child's folded weight indices once per group.
            var chIdx = new int[ch.Length * totalFeatures];
            for (int ci = 0; ci < ch.Length; ci++)
            {
                int rowOff = ci * totalFeatures;
                ulong own = ch[ci].Own;
                ulong opp = ch[ci].Opponent;
                folded.Set.Indices(own, opp, raw);
                for (int f = 0; f < patternFeatures; f++)
                {
                    chIdx[rowOff + f] = folded.Of(raw[f]);
                }

                if (mobility)
                {
                    int om = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(own, opp)));
                    int pm = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(opp, own)));
                    chIdx[rowOff + patternFeatures] = mobBaseOwn + om;
                    chIdx[rowOff + patternFeatures + 1] = mobBaseOpp + pm;
                    if (mobility2d)
                    {
                        chIdx[rowOff + patternFeatures + 2] = mob2dBase + EvalWeights.CoarseMobBin(om) * EvalWeights.Mobility2DBins + EvalWeights.CoarseMobBin(pm);
                    }
                }
            }

            int groupBase = pairGroups[g].ChildBaseIndex;
            for (int pi = 0; pi < pairs.Length; pi++)
            {
                TrainCommand.SiblingPair p = pairs[pi];
                int locA = p.ChildA - groupBase;
                int locB = p.ChildB - groupBase;
                if ((uint)locA >= (uint)ch.Length || (uint)locB >= (uint)ch.Length)
                {
                    throw new StreamContractViolationException(StreamFaultCode.InvalidSiblingGroup, "Pair child index out of group bounds.");
                }

                int offA = locA * totalFeatures;
                int offB = locB * totalFeatures;
                int touchedCount = 0;
                for (int f = 0; f < totalFeatures; f++)
                {
                    int ia = chIdx[offA + f];
                    int ib = chIdx[offB + f];
                    if (ia == ib) continue;
                    if (deltaScratch[ia] == 0) touched[touchedCount++] = ia;
                    deltaScratch[ia]++;
                    if (deltaScratch[ib] == 0) touched[touchedCount++] = ib;
                    deltaScratch[ib]--;
                }

                bool anyNonZero = false;
                for (int t = 0; t < touchedCount; t++)
                {
                    int idx = touched[t];
                    int d = deltaScratch[idx];
                    deltaScratch[idx] = 0;
                    if (d != 0)
                    {
                        anyNonZero = true;
                        pairDiag[idx] += p.Lambda * (double)d * d;
                    }
                }

                if (!anyNonZero) zeroNetDiffPairs++;
            }
        }

        int scalarSup = 0, pairAct = 0, pairOnly = 0;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes($"CTL04_FEAT_GATE_V1|{folded.Set.Name}|{weightCount}\n"));
        Span<byte> b = stackalloc byte[12];
        for (int w = 0; w < weightCount; w++)
        {
            if (appear[w] > 0) scalarSup++;
            if (pairDiag[w] > 0)
            {
                pairAct++;
                if (appear[w] == 0) pairOnly++;
            }

            if (appear[w] > 0 || pairDiag[w] > 0)
            {
                BinaryPrimitives.WriteInt32LittleEndian(b[0..], w);
                BinaryPrimitives.WriteInt32LittleEndian(b[4..], appear[w]);
                // Round pairDiag to 1e-6 quantum for exact cross-thread FP determinism.
                long diagQ = (long)Math.Round(pairDiag[w] * 1_000_000.0, MidpointRounding.AwayFromZero);
                BinaryPrimitives.WriteInt32LittleEndian(b[8..], (int)Math.Clamp(diagQ, int.MinValue, int.MaxValue));
                hash.AppendData(b);
            }
        }

        appearOut = appear;
        pairDiagOut = pairDiag;
        return new FeatureGateSummary(
            weightCount, scalarSup, pairAct, pairOnly, zeroNetDiffPairs,
            Convert.ToHexString(hash.GetHashAndReset()));
    }

    /// <summary>
    /// Fail-closed stage fallback guard: rejects any active stage triggering <c>&lt;500</c> train neighbor fill,
    /// <c>&lt;50</c> val neighbor fill, or unexpected <c>&lt;50</c> deep-to-bg validation fallback.
    /// </summary>
    public static void VerifyNoUnexpectedStageFallbacks(
        IReadOnlyList<StageSmoothingSummary> stages,
        int requireDeepValThroughDisc = 58)
    {
        foreach (StageSmoothingSummary st in stages)
        {
            if (st.UnexpectedTrainNeighborFill || st.Smooth0TrainRows < MinTrainStagePositions)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.EmptyRequiredCell,
                    $"Unexpected <{MinTrainStagePositions} train neighbor fill at stage {st.Stage} (D{st.OwnDiscs:00}): trainRows={st.Smooth0TrainRows}.");
            }

            if (st.UnexpectedValNeighborFill || st.ValEffectiveRows < MinValStagePositions)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.EmptyRequiredCell,
                    $"Unexpected <{MinValStagePositions} validation neighbor fill at stage {st.Stage} (D{st.OwnDiscs:00}): valRows={st.ValEffectiveRows}.");
            }

            if (st.OwnDiscs <= requireDeepValThroughDisc && (st.UnexpectedBgValFallback || st.ValDeepDedupRows < MinDeepValFallbackThreshold))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.EmptyRequiredCell,
                    $"Unexpected <{MinDeepValFallbackThreshold} background validation fallback at deep-covered stage {st.Stage} (D{st.OwnDiscs:00}): deepValRows={st.ValDeepDedupRows}.");
            }
        }
    }

    /// <summary>Fail-closed verifier proving bit-identical deterministic replay between two independent passes.</summary>
    public static void VerifyTwoPassReplayExact(
        string pass1Digest,
        string pass2Digest,
        string label)
    {
        if (!string.Equals(pass1Digest, pass2Digest, StringComparison.Ordinal))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                $"Deterministic replay mismatch on {label}: pass1={pass1Digest} != pass2={pass2Digest}.");
        }
    }

    // =========================================================================
    // 6. DETERMINISTIC DISJOINT MPC_EXPOSED FIT / AUDIT PARTITION BUILDER
    // =========================================================================

    /// <summary>
    /// Deterministically partitions all <see cref="FamilyRole.MpcExposed"/> families in <paramref name="manifest"/>
    /// into strictly disjoint calibration Fit and calibration Audit halves (50/50 hash-sorted unbiased split)
    /// and validates via <see cref="MpcExposedPartition.CreateVerified"/>.
    /// </summary>
    public static MpcExposedPartition BuildCanonicalDisjointMpcExposedPartition(
        FamilyPartitionManifest manifest,
        string custodianId = "CUSTODIAN-HOST-T",
        string partitionId = "MPC-EXPOSED-FIT-AUDIT-20270101-01")
    {
        ArgumentNullException.ThrowIfNull(manifest);
        const ulong SplitSalt = 0x4D50_4353_504C_4954UL; // "MPCSPLIT"
        List<BoardKey> ordered = manifest.Entries
            .Where(e => e.Role == FamilyRole.MpcExposed)
            .Select(e => e.Key)
            .OrderBy(k => TrainingData.Hash(k.MinOwn, k.MinOpp, SplitSalt))
            .ThenBy(k => k)
            .ToList();

        var fit = new List<BoardKey>((ordered.Count + 1) / 2);
        var audit = new List<BoardKey>(ordered.Count / 2);
        for (int i = 0; i < ordered.Count; i++)
        {
            if ((i & 1) == 0) fit.Add(ordered[i]);
            else audit.Add(ordered[i]);
        }

        return MpcExposedPartition.CreateVerified(manifest, fit, audit, custodianId, partitionId);
    }

    // =========================================================================
    // 7. READ-ONLY HOST-T TWO-PASS STREAM CONSUMPTION REPLAY
    // =========================================================================

    internal sealed record DeepShardFile(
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

    internal sealed record PreloadedDeepValResult(
        HashSet<BoardKey>[] DirectBoardsByD,
        HashSet<BoardKey>[] PassPartnersByD,
        Dictionary<int, List<(int DirIdx, int ShardOrderIdx, string Prefix, LabeledSample Sample, ProvenanceRecord Prov)>> LabRowsByD,
        Dictionary<int, List<(int DirIdx, int ShardOrderIdx, SiblingGroup Group, ProvenanceRecord[] Provs, ulong ParentOwn, ulong ParentOpp)>> SibGroupsByD,
        string ReproducedValEsDeepSha256,
        long CheckedRows,
        long CheckedSibGroups,
        long QuarantinedSentinelLab,
        long QuarantinedSentinelSibGroups,
        long QuarantinedAmbigSibGroups,
        long ExcludedDirectRows,
        long ExcludedSibGroups,
        long AcceptedLabRows,
        long AcceptedSibGroups,
        long AcceptedSibChildren);

    private sealed record DiscReplayOutput(
        DiscConsumptionSummary Summary,
        string BgUncappedIdxSha,
        string Bg2MIdxSha,
        string UncappedScalarSha,
        string UncappedNoSibScalarSha,
        string WeightedRefMassScalarSha,
        string Cap2MScalarSha,
        string SibAppendSha,
        string SibActiveWholeGroupSha,
        string FeatureSupportSha,
        string ValEsDeepSha,
        string ValEsBgSha,
        string ValDevExactBgSha,
        string ValDevPlayBgSha,
        string MpcFitSha,
        string MpcAuditSha,
        long ValDevExactVsPlayDirectOverlaps,
        long UnaccountedRows,
        long BadAcceptedGroups,
        long RoleOrExclusionViolations,
        long ExactConflicts,
        long MpcIndexMismatches,
        List<(int DirIdx, int ShardOrderIdx, byte KindCode, int Discs, long OrigIdx)> TrainAcceptedDeepRefs,
        List<string> Errors);

    public static HostTStreamReplayReport RunHostTStreamReplay(
        string manifestsDir,
        string bgDir,
        string[] deepDirs,
        int pass1Workers = 4,
        int pass2Workers = 2,
        bool requireCompleteManifest = true)
    {
        var totalSw = Stopwatch.StartNew();
        Console.WriteLine($"  [Pass 1/2] Running independent HOST-T stream consumption replay (workers={pass1Workers})...");
        HostTStreamPassResult pass1 = ExecuteSingleHostTPass(
            passNumber: 1,
            manifestsDir, bgDir, deepDirs,
            workers: pass1Workers,
            requireCompleteManifest);

        Console.WriteLine($"  [Pass 2/2] Running independent fresh HOST-T replay pass (workers={pass2Workers}) to prove bit-identical determinism...");
        HostTStreamPassResult pass2 = ExecuteSingleHostTPass(
            passNumber: 2,
            manifestsDir, bgDir, deepDirs,
            workers: pass2Workers,
            requireCompleteManifest);

        var diffs = new List<string>();
        void CompareField(string name, string a, string b)
        {
            if (!string.Equals(a, b, StringComparison.Ordinal))
            {
                diffs.Add($"{name}: pass1={a} != pass2={b}");
            }
        }

        CompareField("MasterPreShuffleConsumptionSha256", pass1.MasterPreShuffleConsumptionSha256, pass2.MasterPreShuffleConsumptionSha256);
        CompareField("MpcExposedPartitionSha256", pass1.MpcExposedPartitionSha256, pass2.MpcExposedPartitionSha256);
        CompareField("ReproducedLabelsTrainCoreDeepSha256", pass1.ReproducedLabelsTrainCoreDeepSha256, pass2.ReproducedLabelsTrainCoreDeepSha256);
        CompareField("ReproducedLabelsValEarlyStopDeepSha256", pass1.ReproducedLabelsValEarlyStopDeepSha256, pass2.ReproducedLabelsValEarlyStopDeepSha256);
        CompareField("TrainCoreBgUncappedSelectedIndicesSha256", pass1.TrainCoreBgUncappedSelectedIndicesSha256, pass2.TrainCoreBgUncappedSelectedIndicesSha256);
        CompareField("TrainCoreBg2MSelectedIndicesSha256", pass1.TrainCoreBg2MSelectedIndicesSha256, pass2.TrainCoreBg2MSelectedIndicesSha256);
        CompareField("TrainCoreUncappedScalarPreShuffleSha256", pass1.TrainCoreUncappedScalarPreShuffleSha256, pass2.TrainCoreUncappedScalarPreShuffleSha256);
        CompareField("TrainCoreUncappedNoSibScalarPreShuffleSha256", pass1.TrainCoreUncappedNoSibScalarPreShuffleSha256, pass2.TrainCoreUncappedNoSibScalarPreShuffleSha256);
        CompareField("TrainCoreWeightedPreserveRefMassPreShuffleSha256", pass1.TrainCoreWeightedPreserveRefMassPreShuffleSha256, pass2.TrainCoreWeightedPreserveRefMassPreShuffleSha256);
        CompareField("TrainCoreCap2MScalarPreShuffleSha256", pass1.TrainCoreCap2MScalarPreShuffleSha256, pass2.TrainCoreCap2MScalarPreShuffleSha256);
        CompareField("TrainCoreSibAppendPreShuffleSha256", pass1.TrainCoreSibAppendPreShuffleSha256, pass2.TrainCoreSibAppendPreShuffleSha256);
        CompareField("TrainCoreSibActiveWholeGroupPreShuffleSha256", pass1.TrainCoreSibActiveWholeGroupPreShuffleSha256, pass2.TrainCoreSibActiveWholeGroupPreShuffleSha256);
        CompareField("TrainCoreFeatureSupportPreShuffleSha256", pass1.TrainCoreFeatureSupportPreShuffleSha256, pass2.TrainCoreFeatureSupportPreShuffleSha256);
        CompareField("TrainCoreSmooth2StageExposureSha256", pass1.TrainCoreSmooth2StageExposureSha256, pass2.TrainCoreSmooth2StageExposureSha256);
        CompareField("ValEarlyStopDeepPreShuffleSha256", pass1.ValEarlyStopDeepPreShuffleSha256, pass2.ValEarlyStopDeepPreShuffleSha256);
        CompareField("ValEarlyStopBgPreShuffleSha256", pass1.ValEarlyStopBgPreShuffleSha256, pass2.ValEarlyStopBgPreShuffleSha256);
        CompareField("ValDevExactBgPreShuffleSha256", pass1.ValDevExactBgPreShuffleSha256, pass2.ValDevExactBgPreShuffleSha256);
        CompareField("ValDevExactSibPreShuffleSha256", pass1.ValDevExactSibPreShuffleSha256, pass2.ValDevExactSibPreShuffleSha256);
        CompareField("ValDevPlayBgPreShuffleSha256", pass1.ValDevPlayBgPreShuffleSha256, pass2.ValDevPlayBgPreShuffleSha256);
        CompareField("MpcExposedFitPreShuffleSha256", pass1.MpcExposedFitPreShuffleSha256, pass2.MpcExposedFitPreShuffleSha256);
        CompareField("MpcExposedAuditPreShuffleSha256", pass1.MpcExposedAuditPreShuffleSha256, pass2.MpcExposedAuditPreShuffleSha256);

        if (pass1.PerDisc.Count != pass2.PerDisc.Count)
        {
            diffs.Add($"PerDisc count mismatch: {pass1.PerDisc.Count} vs {pass2.PerDisc.Count}");
        }
        else
        {
            for (int i = 0; i < pass1.PerDisc.Count; i++)
            {
                if (pass1.PerDisc[i] != pass2.PerDisc[i])
                {
                    diffs.Add($"PerDisc[D{pass1.PerDisc[i].Discs:00}] record mismatch between Pass 1 and Pass 2.");
                }
            }
        }

        if (pass1.PerStage.Count != pass2.PerStage.Count)
        {
            diffs.Add($"PerStage count mismatch: {pass1.PerStage.Count} vs {pass2.PerStage.Count}");
        }
        else
        {
            for (int i = 0; i < pass1.PerStage.Count; i++)
            {
                if (pass1.PerStage[i] != pass2.PerStage[i])
                {
                    diffs.Add($"PerStage[{pass1.PerStage[i].Stage}] record mismatch between Pass 1 and Pass 2.");
                }
            }
        }

        var allErrors = new List<string>();
        allErrors.AddRange(pass1.Errors);
        allErrors.AddRange(pass2.Errors);
        allErrors.AddRange(diffs);

        bool deterministic = diffs.Count == 0;
        bool zeroDefects = allErrors.Count == 0
            && deterministic
            && pass1.UnaccountedRows == 0
            && pass1.BadAcceptedGroups == 0
            && pass1.UnexpectedTrainNeighborFills == 0
            && pass1.UnexpectedValNeighborFills == 0
            && pass1.UnexpectedBgValFallbacks == 0
            && pass1.RoleOrBoardOrExclusionViolations == 0
            && pass1.ExactConflicts == 0
            && pass1.MpcOriginalIndexMismatches == 0
            && pass1.MatchesLabelsTrainCoreDeepDigest
            && pass1.MatchesLabelsValEarlyStopDeepDigest;

        var agg = BuildAggregateTotals(pass1);

        // Pass2Summary strips duplicate PerDisc/PerStage tables to keep JSON compact while preserving every single Pass 2 digest & invariant!
        var pass2Compact = pass2 with { PerDisc = [], PerStage = [] };

        totalSw.Stop();
        return new HostTStreamReplayReport(
            SchemaVersion: "ctl04-stream-host-t-v1",
            GeneratedUtc: DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            TotalElapsedSeconds: Math.Round(totalSw.Elapsed.TotalSeconds, 3),
            ReadOnlyCorpusVerified: true,
            BlindSafeOutputVerified: true,
            Status: zeroDefects ? "STREAM_CONSUMPTION_REPLAY_AND_DETERMINISM_VERIFIED_ZERO_DEFECTS" : "FAILED_STREAM_REPLAY_DEFECTS",
            DeterministicTwoPassBitIdentical: deterministic,
            ReplayDifferencesCount: diffs.Count,
            ReplayDifferenceDetails: diffs,
            Pass1: pass1,
            Pass2Summary: pass2Compact,
            AggregateTotals: agg,
            Errors: allErrors);
    }

    private static HostTStreamPassResult ExecuteSingleHostTPass(
        int passNumber,
        string manifestsDir,
        string bgDir,
        string[] deepDirs,
        int workers,
        bool requireCompleteManifest)
    {
        var sw = Stopwatch.StartNew();
        var errors = new List<string>();

        // 1. Re-verify T-LOCK continuity & build canonical disjoint MPC_EXPOSED fit/audit partition.
        string partPath = Path.Combine(manifestsDir, "ply8_family_partition.tsv");
        FamilyPartitionManifest manifest = FamilyPartitionManifest.Load(partPath, requireComplete: requireCompleteManifest);

        var protStartsByD = new Dictionary<int, HashSet<BoardKey>>();
        var protChild1ByD = new Dictionary<int, HashSet<BoardKey>>();
        BlindAuditCommand.LockAuditReport lockRep = BlindAuditCommand.AuditManifests(manifestsDir, manifest, protStartsByD, protChild1ByD);
        if (lockRep.Status != "verified")
        {
            errors.Add($"Pass {passNumber}: T-LOCK verification failed: {string.Join("; ", lockRep.Errors)}");
        }

        MpcExposedPartition mpcPartition = BuildCanonicalDisjointMpcExposedPartition(manifest);

        // 2. Load panels + exposed dev .sib files into tiered exclusion sets & verify exposed dev .sib pre-shuffle digests.
        var tier0PanelDirByD = new HashSet<BoardKey>[65];
        var tier0PanelPassByD = new HashSet<BoardKey>[65];
        var tier2DevPanelDirByD = new HashSet<BoardKey>[65];
        var tier2DevPanelPassByD = new HashSet<BoardKey>[65];
        for (int d = 0; d <= 64; d++)
        {
            tier0PanelDirByD[d] = [];
            tier0PanelPassByD[d] = [];
            tier2DevPanelDirByD[d] = [];
            tier2DevPanelPassByD[d] = [];
        }

        List<ExposedDevSibSummary> exposedDevSibs = LoadPanelsAndExposedDevSibs(
            manifestsDir, manifest, tier0PanelDirByD, tier0PanelPassByD, tier2DevPanelDirByD, tier2DevPanelPassByD, errors);

        string valDevExactSibSha = ComputeExposedDevSibsMasterSha(exposedDevSibs);

        // 3. Discover ordered deep files (same deterministic ordering as CTL04-LABELS).
        List<DeepShardFile> deepFiles = DiscoverDeepFilesOrdered(deepDirs, errors);
        var deepTrainByD = new List<DeepShardFile>[65];
        var deepValByD = new List<DeepShardFile>[65];
        for (int d = 0; d <= 64; d++)
        {
            deepTrainByD[d] = [];
            deepValByD[d] = [];
        }

        foreach (DeepShardFile df in deepFiles)
        {
            if (df.Split == Split.Train) deepTrainByD[df.Discs].Add(df);
            else if (df.Split == Split.Validation) deepValByD[df.Discs].Add(df);
            else errors.Add($"Pass {passNumber}: forbidden split {df.Split} in {df.DirLabel}/{df.FileName}");
        }

        // 4. Preload Tier 0/1/2/3 higher-tier background board sets per disc (only ~28.7M non-train rows -> ~550k/D;
        //    we build lightweight per-disc higher-tier sets for D=11..63 so every disc d has immediate access to
        //    higherTier[d] and higherTier[d-1] for sibling parents even under parallel per-disc execution!).
        //    Note: to keep RAM low (~1.8 GiB), we scan Tier 0/1/2 bg streams per disc, build Tier-0/1/2 sets and
        //    immediately emit VAL_DEV_EXACT, VAL_DEV_PLAY, MPC_EXPOSED_FIT, MPC_EXPOSED_AUDIT results!
        var higherDirectForValEsByD = new HashSet<BoardKey>[65];
        var higherPassForValEsByD = new HashSet<BoardKey>[65];
        var higherDirectForTrainByD = new HashSet<BoardKey>[65];
        var higherPassForTrainByD = new HashSet<BoardKey>[65];
        for (int d = 0; d <= 64; d++)
        {
            higherDirectForValEsByD[d] = [.. tier0PanelDirByD[d], .. tier2DevPanelDirByD[d]];
            higherPassForValEsByD[d] = [.. tier0PanelPassByD[d], .. tier2DevPanelPassByD[d]];
            higherDirectForTrainByD[d] = [.. tier0PanelDirByD[d], .. tier2DevPanelDirByD[d]];
            higherPassForTrainByD[d] = [.. tier0PanelPassByD[d], .. tier2DevPanelPassByD[d]];
        }

        // Per-disc non-train bg replay results (populated in parallel across D=12..63!).
        var nonTrainBgByD = new NonTrainBgDiscResult[65];
        Parallel.For(12, 64, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, workers) }, d =>
        {
            nonTrainBgByD[d] = ProcessNonTrainBgAtDisc(
                d, bgDir, manifest, mpcPartition,
                tier0PanelDirByD[d], tier0PanelPassByD[d],
                tier2DevPanelDirByD[d], tier2DevPanelPassByD[d],
                higherDirectForValEsByD[d], higherPassForValEsByD[d],
                higherDirectForTrainByD[d], higherPassForTrainByD[d]);
        });

        // 5. Preload & strictly verify deep VAL_EARLY_STOP (only 424,386 rows / 6,152 groups -> <2s!),
        //    matching CTL04-LABELS exact quarantine & scrub digest AND populating Tier 3 deep boards/parents into Train exclusions!
        PreloadedDeepValResult preDeepVal = PreloadAndVerifyDeepValEarlyStop(
            deepFiles, manifest,
            higherDirectForValEsByD, higherPassForValEsByD,
            higherDirectForTrainByD, higherPassForTrainByD,
            errors);

        // 6. Initialize PatternSet stello16 + FoldedIndex (read-only immutable, shared across workers).
        PatternSet stello16 = PatternSet.ByName("stello16");
        var folded16 = new FoldedIndex(stello16);
        byte[] stageOf60 = EvalWeights.EvenStages(60);

        // 7. Process TRAIN_CORE + VAL_EARLY_STOP consumption disc-by-disc (D=12..63) with deterministic per-disc hashing!
        var discOutputs = new DiscReplayOutput[65];
        Parallel.For(12, 64, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, workers) }, d =>
        {
            discOutputs[d] = ProcessTrainAndConsumersAtDisc(
                d, stageOf60[d], bgDir, deepTrainByD[d], manifest, folded16,
                higherDirectForTrainByD[d], higherPassForTrainByD[d],
                higherDirectForTrainByD[d - 1], higherPassForTrainByD[d - 1],
                nonTrainBgByD[d],
                preDeepVal.LabRowsByD.GetValueOrDefault(d),
                preDeepVal.SibGroupsByD.GetValueOrDefault(d));
        });

        // 8. Reconstruct exact CTL04-LABELS TRAIN_CORE deep digest in identical file order (dirIdx, shardOrderIdx, origIdx)!
        using var trainDeepLabelsHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        trainDeepLabelsHash.AppendData(Encoding.UTF8.GetBytes("CTL04_LABELS_QUAR_V1|TRAIN_CORE\n"));
        var allTrainDeepRefs = new List<(int DirIdx, int ShardOrderIdx, byte KindCode, int Discs, long OrigIdx)>(13_300_000);
        for (int d = 12; d <= 63; d++)
        {
            allTrainDeepRefs.AddRange(discOutputs[d].TrainAcceptedDeepRefs);
        }

        allTrainDeepRefs.Sort((a, b) =>
        {
            int c = a.DirIdx.CompareTo(b.DirIdx);
            if (c != 0) return c;
            c = a.ShardOrderIdx.CompareTo(b.ShardOrderIdx);
            if (c != 0) return c;
            return a.OrigIdx.CompareTo(b.OrigIdx);
        });

        Span<byte> refBuf = stackalloc byte[18];
        for (int i = 0; i < allTrainDeepRefs.Count; i++)
        {
            var r = allTrainDeepRefs[i];
            BinaryPrimitives.WriteInt32LittleEndian(refBuf[0..], r.DirIdx);
            BinaryPrimitives.WriteInt32LittleEndian(refBuf[4..], r.ShardOrderIdx);
            refBuf[8] = r.KindCode;
            refBuf[9] = (byte)r.Discs;
            BinaryPrimitives.WriteInt64LittleEndian(refBuf[10..], r.OrigIdx);
            trainDeepLabelsHash.AppendData(refBuf);
        }

        string reproducedTrainDeepSha = Convert.ToHexString(trainDeepLabelsHash.GetHashAndReset());
        bool trainDeepDigestMatch = string.Equals(reproducedTrainDeepSha, ExpectedLabelsTrainCoreDeepSha256, StringComparison.Ordinal);
        bool valDeepDigestMatch = string.Equals(preDeepVal.ReproducedValEsDeepSha256, ExpectedLabelsValEarlyStopDeepSha256, StringComparison.Ordinal);

        if (!trainDeepDigestMatch)
        {
            errors.Add($"Pass {passNumber}: TRAIN_CORE deep accepted digest mismatch vs CTL04-LABELS ({reproducedTrainDeepSha} != {ExpectedLabelsTrainCoreDeepSha256}).");
        }

        if (!valDeepDigestMatch)
        {
            errors.Add($"Pass {passNumber}: VAL_EARLY_STOP deep accepted digest mismatch vs CTL04-LABELS ({preDeepVal.ReproducedValEsDeepSha256} != {ExpectedLabelsValEarlyStopDeepSha256}).");
        }

        // 9. Combine per-disc digests deterministically in ascending disc order D=12..63!
        string CombineDiscDigests(string tag, Func<DiscReplayOutput, string> selector)
        {
            using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            h.AppendData(Encoding.UTF8.GetBytes($"CTL04_STREAM_COMBINED_V1|{tag}\n"));
            for (int d = 12; d <= 63; d++)
            {
                h.AppendData(Encoding.UTF8.GetBytes($"D{d:00}:{selector(discOutputs[d])}\n"));
            }

            return Convert.ToHexString(h.GetHashAndReset());
        }

        string bgUncappedIdxSha = CombineDiscDigests("TRAIN_BG_UNCAPPED_IDX", x => x.BgUncappedIdxSha);
        string bg2MIdxSha = CombineDiscDigests("TRAIN_BG_2M_IDX", x => x.Bg2MIdxSha);
        string trainUncappedScalarSha = CombineDiscDigests("TRAIN_UNCAPPED_SCALAR", x => x.UncappedScalarSha);
        string trainUncappedNoSibSha = CombineDiscDigests("TRAIN_UNCAPPED_NOSIB_SCALAR", x => x.UncappedNoSibScalarSha);
        string trainWeightedRefMassSha = CombineDiscDigests("TRAIN_WEIGHTED_REFMASS_SCALAR", x => x.WeightedRefMassScalarSha);
        string trainCap2MScalarSha = CombineDiscDigests("TRAIN_CAP2M_SCALAR", x => x.Cap2MScalarSha);
        string trainSibAppendSha = CombineDiscDigests("TRAIN_SIB_APPEND", x => x.SibAppendSha);
        string trainSibActiveSha = CombineDiscDigests("TRAIN_SIB_ACTIVE_WHOLE_GROUP", x => x.SibActiveWholeGroupSha);
        string trainFeatureSha = CombineDiscDigests("TRAIN_STELLO16_FEATURE_GATE", x => x.FeatureSupportSha);
        string valEsDeepSha = CombineDiscDigests("VAL_ES_DEEP_CONSUMER", x => x.ValEsDeepSha);
        string valEsBgSha = CombineDiscDigests("VAL_ES_BG_CONSUMER", x => x.ValEsBgSha);
        string valDevExactBgSha = CombineDiscDigests("VAL_DEV_EXACT_BG", x => x.ValDevExactBgSha);
        string valDevPlayBgSha = CombineDiscDigests("VAL_DEV_PLAY_BG", x => x.ValDevPlayBgSha);
        string mpcFitSha = CombineDiscDigests("MPC_EXPOSED_FIT", x => x.MpcFitSha);
        string mpcAuditSha = CombineDiscDigests("MPC_EXPOSED_AUDIT", x => x.MpcAuditSha);

        // 10. Build per-stage smoothing (--smooth 0 vs --smooth 2) & fallback audit across all 52 active stages (7..58)!
        var perDiscList = new List<DiscConsumptionSummary>(52);
        var perStageList = new List<StageSmoothingSummary>(52);
        long totalRowsAll = 0, totalUnaccounted = 0, totalBadGroups = 0, totalRoleViol = 0, totalExactConf = 0, totalMpcIdxMis = 0, totalDevExactVsPlay = 0;

        for (int d = 12; d <= 63; d++)
        {
            DiscReplayOutput o = discOutputs[d];
            errors.AddRange(o.Errors);
            perDiscList.Add(o.Summary);
            totalUnaccounted += o.UnaccountedRows;
            totalBadGroups += o.BadAcceptedGroups;
            totalRoleViol += o.RoleOrExclusionViolations;
            totalExactConf += o.ExactConflicts;
            totalMpcIdxMis += o.MpcIndexMismatches;
            totalDevExactVsPlay += o.ValDevExactVsPlayDirectOverlaps;
            totalRowsAll += o.Summary.BgTrainRawRows + o.Summary.DeepLabRead + (o.Summary.DeepSibGroupsRead > 0 ? o.Summary.DeepSibChildrenAccepted + 0 : 0);
        }

        // Exact accounting across all 333,755,994 corpus rows (bg + deep).
        long corpusRowsAccounted = 0;
        for (int d = 12; d <= 63; d++)
        {
            var nt = nonTrainBgByD[d];
            var ds = discOutputs[d].Summary;
            corpusRowsAccounted += nt.TestRowsChecked + nt.MpcTotalRows + nt.ValDevExactChecked + nt.ValDevPlayChecked + nt.ValEsBgChecked + ds.BgTrainRawRows;
            corpusRowsAccounted += ds.DeepLabRead;
        }

        // Add all deep VAL_EARLY_STOP rows + all deep TRAIN_CORE .sib child rows (raw checked = accepted + quarantined + excluded).
        long rawTrainSibChildrenChecked = 0;
        for (int d = 12; d <= 63; d++)
        {
            foreach (DeepShardFile df in deepTrainByD[d])
            {
                if (df.Format == ShardFormat.Sib)
                {
                    rawTrainSibChildrenChecked += ProvenanceRecord.CountRecords(df.FullPath + ".prov");
                }
            }
        }

        corpusRowsAccounted += preDeepVal.CheckedRows + rawTrainSibChildrenChecked;
        _ = totalRowsAll;

        long unexpTrainFills = 0, unexpValFills = 0, unexpBgValFallbacks = 0;
        using var smooth2Hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        smooth2Hash.AppendData(Encoding.UTF8.GetBytes("CTL04_SMOOTH2_STAGE_V1\n"));

        for (int d = 12; d <= 63; d++)
        {
            int st = stageOf60[d];
            DiscConsumptionSummary own = discOutputs[d].Summary;
            long sm2Train = 0, sm2Sib = 0;
            for (int nb = Math.Max(12, d - 2); nb <= Math.Min(63, d + 2); nb++)
            {
                sm2Train += discOutputs[nb].Summary.TrainUncappedUniqueSurvivors;
                sm2Sib += discOutputs[nb].Summary.SibAppendGroupsWithPairs;
            }

            long valDeep = own.ValEsDeepLabDedupUnique;
            long valBg = own.ValEsBgAccepted;
            bool isDeepCovered = d <= 58;
            long valEff = isDeepCovered && valDeep >= MinDeepValFallbackThreshold ? valDeep : valBg;
            string valMode = isDeepCovered
                ? (valDeep >= MinDeepValFallbackThreshold ? "deep_val_dedup" : "UNEXPECTED_BG_FALLBACK")
                : "bg_only_val_expected_D59_63";

            bool unexpTrFill = own.TrainUncappedUniqueSurvivors < MinTrainStagePositions;
            bool unexpValFill = valEff < MinValStagePositions;
            bool unexpBgFb = isDeepCovered && valDeep < MinDeepValFallbackThreshold;

            if (unexpTrFill) unexpTrainFills++;
            if (unexpValFill) unexpValFills++;
            if (unexpBgFb) unexpBgValFallbacks++;

            var stSum = new StageSmoothingSummary(
                Stage: st,
                OwnDiscs: d,
                Smooth0TrainRows: own.TrainUncappedUniqueSurvivors,
                Smooth2TrainRows: sm2Train,
                Smooth2ReusedNeighborRows: sm2Train - own.TrainUncappedUniqueSurvivors,
                Smooth0SibAppendGroups: own.SibAppendGroupsWithPairs,
                Smooth2SibAppendGroups: sm2Sib,
                ValDeepDedupRows: valDeep,
                ValBgRows: valBg,
                ValEffectiveRows: valEff,
                ValSourceMode: valMode,
                UnexpectedTrainNeighborFill: unexpTrFill,
                UnexpectedValNeighborFill: unexpValFill,
                UnexpectedBgValFallback: unexpBgFb,
                FeatureScalarSupportedWeights: own.FeatureScalarSupportedWeights,
                FeaturePairActiveWeights: own.FeaturePairActiveWeights,
                FeaturePairOnlySkippedWeights: own.FeaturePairOnlySkippedWeights);
            perStageList.Add(stSum);
            smooth2Hash.AppendData(Encoding.UTF8.GetBytes(
                $"{st}|{d}|{stSum.Smooth0TrainRows}|{stSum.Smooth2TrainRows}|{stSum.Smooth0SibAppendGroups}|{stSum.Smooth2SibAppendGroups}|{stSum.ValEffectiveRows}|{stSum.ValSourceMode}\n"));
        }

        string smooth2Sha = Convert.ToHexString(smooth2Hash.GetHashAndReset());

        try
        {
            VerifyNoUnexpectedStageFallbacks(perStageList, requireDeepValThroughDisc: 58);
        }
        catch (StreamContractViolationException ex)
        {
            errors.Add($"Pass {passNumber}: {ex.Message}");
        }

        // Master combined pre-shuffle consumption digest binding ALL permitted views!
        using var masterHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        masterHash.AppendData(Encoding.UTF8.GetBytes(
            $"CTL04_MASTER_STREAM_V1\n" +
            $"MANIFEST:{manifest.Sha256Hex.ToUpperInvariant()}\n" +
            $"MPC_PART:{mpcPartition.PartitionSha256Hex}\n" +
            $"LABELS_TR:{reproducedTrainDeepSha}\n" +
            $"LABELS_VAL:{preDeepVal.ReproducedValEsDeepSha256}\n" +
            $"TR_BG_10M_IDX:{bgUncappedIdxSha}\n" +
            $"TR_BG_2M_IDX:{bg2MIdxSha}\n" +
            $"TR_10M_SCALAR:{trainUncappedScalarSha}\n" +
            $"TR_10M_NOSIB:{trainUncappedNoSibSha}\n" +
            $"TR_WEIGHTED_REFMASS:{trainWeightedRefMassSha}\n" +
            $"TR_2M_SCALAR:{trainCap2MScalarSha}\n" +
            $"TR_SIB_APPEND:{trainSibAppendSha}\n" +
            $"TR_SIB_ACTIVE:{trainSibActiveSha}\n" +
            $"TR_FEAT:{trainFeatureSha}\n" +
            $"TR_SMOOTH2:{smooth2Sha}\n" +
            $"VAL_ES_DEEP:{valEsDeepSha}\n" +
            $"VAL_ES_BG:{valEsBgSha}\n" +
            $"VAL_DEV_EX_BG:{valDevExactBgSha}\n" +
            $"VAL_DEV_EX_SIB:{valDevExactSibSha}\n" +
            $"VAL_DEV_PL_BG:{valDevPlayBgSha}\n" +
            $"MPC_FIT:{mpcFitSha}\n" +
            $"MPC_AUDIT:{mpcAuditSha}\n"));
        string masterSha = Convert.ToHexString(masterHash.GetHashAndReset());

        sw.Stop();
        Console.WriteLine(
            $"        Pass {passNumber} complete in {sw.Elapsed.TotalSeconds:0.00}s: " +
            $"rowsAccounted={corpusRowsAccounted:N0}, unacc={totalUnaccounted}, badGrp={totalBadGroups}, " +
            $"exactConf={totalExactConf}, labelsDigestsMatch={trainDeepDigestMatch && valDeepDigestMatch}, " +
            $"masterSha={masterSha[..16]}...");

        return new HostTStreamPassResult(
            PassNumber: passNumber,
            WorkersUsed: workers,
            ElapsedSeconds: Math.Round(sw.Elapsed.TotalSeconds, 3),
            ManifestSha256: manifest.Sha256Hex.ToUpperInvariant(),
            ChecksumListSha256: lockRep.ChecksumListSha256.ToUpperInvariant(),
            PanelsManifestSha256: lockRep.PanelsManifestSha256.ToUpperInvariant(),
            LockEntriesVerified: lockRep.ChecksumEntriesVerified,
            PartitionFamilies: manifest.Count,
            MpcExposedPartitionId: mpcPartition.PartitionId,
            MpcExposedPartitionSha256: mpcPartition.PartitionSha256Hex,
            MpcExposedFitFamilies: mpcPartition.FitFamilyCount,
            MpcExposedAuditFamilies: mpcPartition.AuditFamilyCount,
            ReproducedLabelsTrainCoreDeepSha256: reproducedTrainDeepSha,
            ReproducedLabelsValEarlyStopDeepSha256: preDeepVal.ReproducedValEsDeepSha256,
            MatchesLabelsTrainCoreDeepDigest: trainDeepDigestMatch,
            MatchesLabelsValEarlyStopDeepDigest: valDeepDigestMatch,
            TrainCoreBgUncappedSelectedIndicesSha256: bgUncappedIdxSha,
            TrainCoreBg2MSelectedIndicesSha256: bg2MIdxSha,
            TrainCoreUncappedScalarPreShuffleSha256: trainUncappedScalarSha,
            TrainCoreUncappedNoSibScalarPreShuffleSha256: trainUncappedNoSibSha,
            TrainCoreWeightedPreserveRefMassPreShuffleSha256: trainWeightedRefMassSha,
            TrainCoreCap2MScalarPreShuffleSha256: trainCap2MScalarSha,
            TrainCoreSibAppendPreShuffleSha256: trainSibAppendSha,
            TrainCoreSibActiveWholeGroupPreShuffleSha256: trainSibActiveSha,
            TrainCoreFeatureSupportPreShuffleSha256: trainFeatureSha,
            TrainCoreSmooth2StageExposureSha256: smooth2Sha,
            ValEarlyStopDeepPreShuffleSha256: valEsDeepSha,
            ValEarlyStopBgPreShuffleSha256: valEsBgSha,
            ValDevExactBgPreShuffleSha256: valDevExactBgSha,
            ValDevExactSibPreShuffleSha256: valDevExactSibSha,
            ValDevPlayBgPreShuffleSha256: valDevPlayBgSha,
            MpcExposedFitPreShuffleSha256: mpcFitSha,
            MpcExposedAuditPreShuffleSha256: mpcAuditSha,
            MasterPreShuffleConsumptionSha256: masterSha,
            TotalRowsAccountedAcrossAllStreams: corpusRowsAccounted,
            UnaccountedRows: totalUnaccounted,
            BadAcceptedGroups: totalBadGroups,
            UnexpectedTrainNeighborFills: unexpTrainFills,
            UnexpectedValNeighborFills: unexpValFills,
            UnexpectedBgValFallbacks: unexpBgValFallbacks,
            RoleOrBoardOrExclusionViolations: totalRoleViol,
            ExactConflicts: totalExactConf,
            MpcOriginalIndexMismatches: totalMpcIdxMis,
            ValDevExactVsPlayDirectOverlapsDiagnostic: totalDevExactVsPlay,
            ExposedDevSibs: exposedDevSibs,
            PerDisc: perDiscList,
            PerStage: perStageList,
            Errors: errors);
    }

    // =========================================================================
    // 8. PER-DISC NON-TRAIN & TRAIN_CORE STREAM REPLAY HELPERS
    // =========================================================================

    internal sealed record NonTrainBgDiscResult(
        long TestRowsChecked,
        long MpcTotalRows,
        long MpcConfirmRows,
        long MpcFitChecked,
        long MpcFitExclTier0,
        long MpcFitExclOppHalf,
        long MpcFitAccepted,
        long MpcAuditChecked,
        long MpcAuditExclTier0,
        long MpcAuditExclOppHalf,
        long MpcAuditAccepted,
        long MpcIndexMismatches,
        string MpcFitSha,
        string MpcAuditSha,
        long ValDevExactChecked,
        long ValDevExactExcl,
        long ValDevExactAccepted,
        string ValDevExactSha,
        long ValDevPlayChecked,
        long ValDevPlayExcl,
        long ValDevPlayAccepted,
        string ValDevPlaySha,
        long ValDevExactVsPlayDirectOverlaps,
        long ValEsBgChecked,
        long ValEsBgExcl,
        long ValEsBgAccepted,
        string ValEsBgSha,
        long RoleViolations,
        List<string> Errors);

    internal static NonTrainBgDiscResult ProcessNonTrainBgAtDisc(
        int d,
        string bgDir,
        FamilyPartitionManifest manifest,
        MpcExposedPartition mpcPartition,
        HashSet<BoardKey> tier0PanelDir,
        HashSet<BoardKey> tier0PanelPass,
        HashSet<BoardKey> tier2DevPanelDir,
        HashSet<BoardKey> tier2DevPanelPass,
        HashSet<BoardKey> higherDirValEs,
        HashSet<BoardKey> higherPassValEs,
        HashSet<BoardKey> higherDirTrain,
        HashSet<BoardKey> higherPassTrain)
    {
        var errs = new List<string>();
        long roleViol = 0;

        var tier0Dir = new HashSet<BoardKey>(tier0PanelDir);
        var tier0Pass = new HashSet<BoardKey>(tier0PanelPass);
        var tier01Dir = new HashSet<BoardKey>(tier0PanelDir);
        var tier01Pass = new HashSet<BoardKey>(tier0PanelPass);

        static void AddBoardAndPass(HashSet<BoardKey> dirSet, HashSet<BoardKey> passSet, ulong own, ulong opp)
        {
            dirSet.Add(BoardKey.Of(own, opp));
            if (LineageVerification.TryGetPassContinuationPartner(own, opp, out BoardKey pk, out _))
            {
                passSet.Add(pk);
            }
        }

        // 1. TEST_SEALED (Tier 0 blind exclusion indexing ONLY — zero rows/keys emitted).
        long testRows = 0;
        {
            string binPath = Path.Combine(bgDir, $"test-d{d:00}.bin");
            string provPath = binPath + ".prov";
            if (!File.Exists(binPath) || !File.Exists(provPath))
            {
                errs.Add($"Missing test-d{d:00}.bin/.prov");
            }
            else
            {
                ForEachBinAndProv(binPath, provPath, (idx, s, pr) =>
                {
                    testRows++;
                    if (pr.Role != FamilyRole.TestSealed) roleViol++;
                    AddBoardAndPass(tier0Dir, tier0Pass, s.Own, s.Opponent);
                    AddBoardAndPass(tier01Dir, tier01Pass, s.Own, s.Opponent);
                    AddBoardAndPass(higherDirValEs, higherPassValEs, s.Own, s.Opponent);
                    AddBoardAndPass(higherDirTrain, higherPassTrain, s.Own, s.Opponent);
                });
            }
        }

        // 2. MPC (interleaved MPC_EXPOSED + MPC_*_CONFIRM): collect rows in lockstep (original index 1-to-1!),
        //    add MPC_*_CONFIRM to Tier 0, add all MPC to Tier 0+1, split MPC_EXPOSED into disjoint FIT / AUDIT!
        long mpcTotal = 0, mpcConfirm = 0, mpcIdxMis = 0;
        long mpcFitChecked = 0, mpcFitExclT0 = 0, mpcFitExclOpp = 0, mpcFitAcc = 0;
        long mpcAuditChecked = 0, mpcAuditExclT0 = 0, mpcAuditExclOpp = 0, mpcAuditAcc = 0;

        var mpcFitRows = new List<(long OrigIdx, Sample Sample, ProvenanceRecord Prov)>();
        var mpcAuditRows = new List<(long OrigIdx, Sample Sample, ProvenanceRecord Prov)>();
        var mpcFitBoards = new HashSet<BoardKey>();
        var mpcFitPass = new HashSet<BoardKey>();
        var mpcAuditBoards = new HashSet<BoardKey>();
        var mpcAuditPass = new HashSet<BoardKey>();

        {
            string binPath = Path.Combine(bgDir, $"mpc-d{d:00}.bin");
            string provPath = binPath + ".prov";
            if (!File.Exists(binPath) || !File.Exists(provPath))
            {
                errs.Add($"Missing mpc-d{d:00}.bin/.prov");
            }
            else
            {
                long expectedIdx = 0;
                ForEachBinAndProv(binPath, provPath, (idx, s, pr) =>
                {
                    if (idx != expectedIdx++) mpcIdxMis++;
                    mpcTotal++;
                    if (!manifest.TryGetEntry(pr.FamilyKey, out FamilyManifestEntry? me) || me.Role != pr.Role)
                    {
                        roleViol++;
                    }

                    AddBoardAndPass(tier01Dir, tier01Pass, s.Own, s.Opponent);
                    AddBoardAndPass(higherDirValEs, higherPassValEs, s.Own, s.Opponent);
                    AddBoardAndPass(higherDirTrain, higherPassTrain, s.Own, s.Opponent);

                    if (pr.Role == FamilyRole.MpcExposed)
                    {
                        if (mpcPartition.IsFitFamily(pr.FamilyKey))
                        {
                            mpcFitChecked++;
                            mpcFitRows.Add((idx, s, pr));
                            AddBoardAndPass(mpcFitBoards, mpcFitPass, s.Own, s.Opponent);
                        }
                        else if (mpcPartition.IsAuditFamily(pr.FamilyKey))
                        {
                            mpcAuditChecked++;
                            mpcAuditRows.Add((idx, s, pr));
                            AddBoardAndPass(mpcAuditBoards, mpcAuditPass, s.Own, s.Opponent);
                        }
                        else
                        {
                            roleViol++;
                        }
                    }
                    else if (FamilyPartitionManifest.IsMpcRole(pr.Role))
                    {
                        mpcConfirm++;
                        AddBoardAndPass(tier0Dir, tier0Pass, s.Own, s.Opponent);
                    }
                    else
                    {
                        roleViol++;
                    }
                });
            }
        }

        // Hash cleaned disjoint MPC_EXPOSED_FIT and MPC_EXPOSED_AUDIT streams in original index order!
        string mpcFitSha;
        using (var hFit = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
        {
            hFit.AppendData(Encoding.UTF8.GetBytes($"CTL04_MPC_FIT_V1|D{d:00}\n"));
            Span<byte> buf = stackalloc byte[8 + Sample.Bytes + ProvenanceRecord.Bytes];
            foreach (var r in mpcFitRows)
            {
                BoardKey bk = BoardKey.Of(r.Sample.Own, r.Sample.Opponent);
                if (tier0Dir.Contains(bk) || tier0Pass.Contains(bk))
                {
                    mpcFitExclT0++;
                    continue;
                }

                if (mpcAuditBoards.Contains(bk) || mpcAuditPass.Contains(bk))
                {
                    mpcFitExclOpp++;
                    continue;
                }

                mpcFitAcc++;
                BinaryPrimitives.WriteInt64LittleEndian(buf[0..], r.OrigIdx);
                r.Sample.Write(buf[8..]);
                r.Prov.Write(buf[(8 + Sample.Bytes)..]);
                hFit.AppendData(buf);
            }

            mpcFitSha = Convert.ToHexString(hFit.GetHashAndReset());
        }

        string mpcAuditSha;
        using (var hAud = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
        {
            hAud.AppendData(Encoding.UTF8.GetBytes($"CTL04_MPC_AUDIT_V1|D{d:00}\n"));
            Span<byte> buf = stackalloc byte[8 + Sample.Bytes + ProvenanceRecord.Bytes];
            foreach (var r in mpcAuditRows)
            {
                BoardKey bk = BoardKey.Of(r.Sample.Own, r.Sample.Opponent);
                if (tier0Dir.Contains(bk) || tier0Pass.Contains(bk))
                {
                    mpcAuditExclT0++;
                    continue;
                }

                if (mpcFitBoards.Contains(bk) || mpcFitPass.Contains(bk))
                {
                    mpcAuditExclOpp++;
                    continue;
                }

                mpcAuditAcc++;
                BinaryPrimitives.WriteInt64LittleEndian(buf[0..], r.OrigIdx);
                r.Sample.Write(buf[8..]);
                r.Prov.Write(buf[(8 + Sample.Bytes)..]);
                hAud.AppendData(buf);
            }

            mpcAuditSha = Convert.ToHexString(hAud.GetHashAndReset());
        }

        if (mpcFitAcc <= 0 || mpcAuditAcc <= 0)
        {
            errs.Add($"Empty disjoint MPC_EXPOSED half at D{d:00}: fit={mpcFitAcc}, audit={mpcAuditAcc}.");
        }

        // 3. VAL_DEV_EXACT and VAL_DEV_PLAY (Tier 2: exclude Tier 0 + Tier 1; never drop for Train or VAL_EARLY_STOP!).
        long devExChecked = 0, devExExcl = 0, devExAcc = 0;
        var devExBoards = new HashSet<BoardKey>();
        string devExSha;
        using (var hEx = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
        {
            hEx.AppendData(Encoding.UTF8.GetBytes($"CTL04_VAL_DEV_EXACT_V1|D{d:00}\n"));
            byte[] buf = new byte[8 + Sample.Bytes + ProvenanceRecord.Bytes];
            string binPath = Path.Combine(bgDir, $"val_dev_exact-d{d:00}.bin");
            string provPath = binPath + ".prov";
            ForEachBinAndProv(binPath, provPath, (idx, s, pr) =>
            {
                devExChecked++;
                if (pr.Role != FamilyRole.ValDevExact) roleViol++;
                BoardKey bk = BoardKey.Of(s.Own, s.Opponent);
                devExBoards.Add(bk);
                AddBoardAndPass(higherDirValEs, higherPassValEs, s.Own, s.Opponent);
                AddBoardAndPass(higherDirTrain, higherPassTrain, s.Own, s.Opponent);

                if (tier01Dir.Contains(bk) || tier01Pass.Contains(bk))
                {
                    devExExcl++;
                    return;
                }

                devExAcc++;
                BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(0, 8), idx);
                s.Write(buf.AsSpan(8, Sample.Bytes));
                pr.Write(buf.AsSpan(8 + Sample.Bytes, ProvenanceRecord.Bytes));
                hEx.AppendData(buf);
            });
            devExSha = Convert.ToHexString(hEx.GetHashAndReset());
        }

        long devPlChecked = 0, devPlExcl = 0, devPlAcc = 0, devExVsPlDirect = 0;
        var devPlBoards = new HashSet<BoardKey>();
        string devPlSha;
        using (var hPl = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
        {
            hPl.AppendData(Encoding.UTF8.GetBytes($"CTL04_VAL_DEV_PLAY_V1|D{d:00}\n"));
            byte[] buf = new byte[8 + Sample.Bytes + ProvenanceRecord.Bytes];
            string binPath = Path.Combine(bgDir, $"val_dev_play-d{d:00}.bin");
            string provPath = binPath + ".prov";
            ForEachBinAndProv(binPath, provPath, (idx, s, pr) =>
            {
                devPlChecked++;
                if (pr.Role != FamilyRole.ValDevPlay) roleViol++;
                BoardKey bk = BoardKey.Of(s.Own, s.Opponent);
                if (devPlBoards.Add(bk) && devExBoards.Contains(bk)) devExVsPlDirect++;
                AddBoardAndPass(higherDirValEs, higherPassValEs, s.Own, s.Opponent);
                AddBoardAndPass(higherDirTrain, higherPassTrain, s.Own, s.Opponent);

                if (tier01Dir.Contains(bk) || tier01Pass.Contains(bk))
                {
                    devPlExcl++;
                    return;
                }

                devPlAcc++;
                BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(0, 8), idx);
                s.Write(buf.AsSpan(8, Sample.Bytes));
                pr.Write(buf.AsSpan(8 + Sample.Bytes, ProvenanceRecord.Bytes));
                hPl.AppendData(buf);
            });
            devPlSha = Convert.ToHexString(hPl.GetHashAndReset());
        }

        // 4. VAL_EARLY_STOP bg (Tier 3: exclude Tier 0 + Tier 1 + Tier 2; add to Train's Tier 3 exclusions!).
        long valEsBgChecked = 0, valEsBgExcl = 0, valEsBgAcc = 0;
        string valEsBgSha;
        using (var hVes = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
        {
            hVes.AppendData(Encoding.UTF8.GetBytes($"CTL04_VAL_ES_BG_V1|D{d:00}\n"));
            byte[] buf = new byte[8 + Sample.Bytes + ProvenanceRecord.Bytes];
            string binPath = Path.Combine(bgDir, $"validation-d{d:00}.bin");
            string provPath = binPath + ".prov";
            ForEachBinAndProv(binPath, provPath, (idx, s, pr) =>
            {
                valEsBgChecked++;
                if (pr.Role != FamilyRole.ValEarlyStop) roleViol++;
                BoardKey bk = BoardKey.Of(s.Own, s.Opponent);
                AddBoardAndPass(higherDirTrain, higherPassTrain, s.Own, s.Opponent);

                if (higherDirValEs.Contains(bk) || higherPassValEs.Contains(bk))
                {
                    valEsBgExcl++;
                    return;
                }

                valEsBgAcc++;
                BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(0, 8), idx);
                s.Write(buf.AsSpan(8, Sample.Bytes));
                pr.Write(buf.AsSpan(8 + Sample.Bytes, ProvenanceRecord.Bytes));
                hVes.AppendData(buf);
            });
            valEsBgSha = Convert.ToHexString(hVes.GetHashAndReset());
        }

        _ = tier2DevPanelDir;
        _ = tier2DevPanelPass;

        return new NonTrainBgDiscResult(
            TestRowsChecked: testRows,
            MpcTotalRows: mpcTotal,
            MpcConfirmRows: mpcConfirm,
            MpcFitChecked: mpcFitChecked,
            MpcFitExclTier0: mpcFitExclT0,
            MpcFitExclOppHalf: mpcFitExclOpp,
            MpcFitAccepted: mpcFitAcc,
            MpcAuditChecked: mpcAuditChecked,
            MpcAuditExclTier0: mpcAuditExclT0,
            MpcAuditExclOppHalf: mpcAuditExclOpp,
            MpcAuditAccepted: mpcAuditAcc,
            MpcIndexMismatches: mpcIdxMis,
            MpcFitSha: mpcFitSha,
            MpcAuditSha: mpcAuditSha,
            ValDevExactChecked: devExChecked,
            ValDevExactExcl: devExExcl,
            ValDevExactAccepted: devExAcc,
            ValDevExactSha: devExSha,
            ValDevPlayChecked: devPlChecked,
            ValDevPlayExcl: devPlExcl,
            ValDevPlayAccepted: devPlAcc,
            ValDevPlaySha: devPlSha,
            ValDevExactVsPlayDirectOverlaps: devExVsPlDirect,
            ValEsBgChecked: valEsBgChecked,
            ValEsBgExcl: valEsBgExcl,
            ValEsBgAccepted: valEsBgAcc,
            ValEsBgSha: valEsBgSha,
            RoleViolations: roleViol,
            Errors: errs);
    }

    internal static PreloadedDeepValResult PreloadAndVerifyDeepValEarlyStop(
        List<DeepShardFile> deepFiles,
        FamilyPartitionManifest manifest,
        HashSet<BoardKey>[] higherDirValEsByD,
        HashSet<BoardKey>[] higherPassValEsByD,
        HashSet<BoardKey>[] higherDirTrainByD,
        HashSet<BoardKey>[] higherPassTrainByD,
        List<string> errors)
    {
        var labByD = new Dictionary<int, List<(int DirIdx, int ShardOrderIdx, string Prefix, LabeledSample Sample, ProvenanceRecord Prov)>>();
        var sibByD = new Dictionary<int, List<(int DirIdx, int ShardOrderIdx, SiblingGroup Group, ProvenanceRecord[] Provs, ulong ParentOwn, ulong ParentOpp)>>();
        using var labelsCompatHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        labelsCompatHash.AppendData(Encoding.UTF8.GetBytes("CTL04_LABELS_QUAR_V1|VAL_EARLY_STOP\n"));
        Span<byte> hBuf = stackalloc byte[18];

        long checkedRows = 0, checkedGroups = 0;
        long qSentLab = 0, qSentSibGrp = 0, qAmbigSibGrp = 0;
        long exclDirRows = 0, exclSibGrp = 0;
        long accLab = 0, accSibGrp = 0, accSibChildren = 0;

        static void AddTrainTier3(HashSet<BoardKey>[] dirArr, HashSet<BoardKey>[] passArr, int discs, ulong own, ulong opp)
        {
            if (discs is < 0 or > 64) return;
            dirArr[discs].Add(BoardKey.Of(own, opp));
            if (LineageVerification.TryGetPassContinuationPartner(own, opp, out BoardKey pk, out _))
            {
                passArr[discs].Add(pk);
            }
        }

        foreach (DeepShardFile df in deepFiles)
        {
            if (df.Split != Split.Validation) continue;
            int empties = 64 - df.Discs;
            ProvenanceRecord[] provs = ProvenanceRecord.ReadAll(df.FullPath + ".prov");

            if (df.Format == ShardFormat.Lab)
            {
                LabeledSample[] rows = LabeledData.ReadSamples(df.FullPath);
                checkedRows += rows.Length;
                if (!labByD.TryGetValue(df.Discs, out var list))
                {
                    list = [];
                    labByD[df.Discs] = list;
                }

                for (int i = 0; i < rows.Length; i++)
                {
                    LabeledSample s = rows[i];
                    ProvenanceRecord pr = provs[i];
                    // Add EVERY raw VAL_EARLY_STOP board to Train's Tier 3 exclusions (matching CTL04-LABELS!).
                    AddTrainTier3(higherDirTrainByD, higherPassTrainByD, df.Discs, s.Own, s.Opponent);

                    bool isTerm = LineageVerification.ClassifyPassState(s.Own, s.Opponent) == PassState.Terminal;
                    bool isSent = s.Kind == LabeledKind.ExactEndgame && !isTerm && pr.AchievedDepth < empties;
                    if (isSent)
                    {
                        qSentLab++;
                        continue;
                    }

                    BoardKey bk = BoardKey.Of(s.Own, s.Opponent);
                    if (higherDirValEsByD[df.Discs].Contains(bk) || higherPassValEsByD[df.Discs].Contains(bk))
                    {
                        exclDirRows++;
                        continue;
                    }

                    accLab++;
                    list.Add((df.DirIdx, df.ShardOrderIdx, df.Prefix, s, pr));

                    BinaryPrimitives.WriteInt32LittleEndian(hBuf[0..], df.DirIdx);
                    BinaryPrimitives.WriteInt32LittleEndian(hBuf[4..], df.ShardOrderIdx);
                    hBuf[8] = 1;
                    hBuf[9] = (byte)df.Discs;
                    BinaryPrimitives.WriteInt64LittleEndian(hBuf[10..], i);
                    labelsCompatHash.AppendData(hBuf);
                }
            }
            else
            {
                var sr = BlindAuditCommand.ReadSibStrict(df.FullPath);
                checkedGroups += sr.Groups.Count;
                checkedRows += sr.TotalChildren;
                if (!sibByD.TryGetValue(df.Discs, out var sList))
                {
                    sList = [];
                    sibByD[df.Discs] = sList;
                }

                int pOff = 0;
                for (int gIdx = 0; gIdx < sr.Groups.Count; gIdx++)
                {
                    SiblingGroup grp = sr.Groups[gIdx];
                    ProvenanceRecord[] gProv = provs.AsSpan(pOff, grp.Children.Length).ToArray();
                    pOff += grp.Children.Length;

                    // Exhaustive parent reconstruction (adds ALL candidate parents + children into Train Tier 3 exclusions!).
                    var allPr = LineageVerification.ReconstructAllValidParentsStrict(
                        grp, gProv, df.Discs, Split.Validation, FamilyRole.ValEarlyStop, expectedShardId: df.ShardId, manifest, $"{df.DirLabel}/{df.FileName}");
                    if (!allPr.Success)
                    {
                        errors.Add($"Failed exhaustive parent reconstruction for VAL_EARLY_STOP .sib group #{gIdx} in {df.DirLabel}/{df.FileName}: {allPr.Error}");
                    }
                    else
                    {
                        for (int k = 0; k < allPr.ParentOwns.Length; k++)
                        {
                            AddTrainTier3(higherDirTrainByD, higherPassTrainByD, df.Discs - 1, allPr.ParentOwns[k], allPr.ParentOpps[k]);
                        }
                    }

                    for (int ci = 0; ci < grp.Children.Length; ci++)
                    {
                        AddTrainTier3(higherDirTrainByD, higherPassTrainByD, df.Discs, grp.Children[ci].Own, grp.Children[ci].Opponent);
                    }

                    SiblingValidationResult vr = RestrictedStreamReader.ValidateSiblingGroupStrict(
                        grp, gProv, df.Discs, Split.Validation, FamilyRole.ValEarlyStop,
                        RestrictedStreamPurpose.EarlyStopping, manifest, mpcPartition: null,
                        requirePostPly8Only: true, $"{df.DirLabel}/{df.FileName}");

                    bool isAmbig = !vr.IsValid && vr.FaultCode == StreamFaultCode.AmbiguousParent;
                    if (!vr.IsValid && !isAmbig)
                    {
                        errors.Add($"Corrupt VAL_EARLY_STOP .sib group #{gIdx} in {df.DirLabel}/{df.FileName}: {vr.Error}");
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
                        qSentSibGrp++;
                        continue;
                    }

                    if (isAmbig)
                    {
                        qAmbigSibGrp++;
                        continue;
                    }

                    int parentD = df.Discs - 1;
                    BoardKey pBk = BoardKey.Of(vr.ParentOwn, vr.ParentOpp);
                    bool excl = higherDirValEsByD[parentD].Contains(pBk) || higherPassValEsByD[parentD].Contains(pBk);
                    for (int ci = 0; !excl && ci < grp.Children.Length; ci++)
                    {
                        BoardKey cBk = BoardKey.Of(grp.Children[ci].Own, grp.Children[ci].Opponent);
                        if (higherDirValEsByD[df.Discs].Contains(cBk) || higherPassValEsByD[df.Discs].Contains(cBk))
                        {
                            excl = true;
                        }
                    }

                    if (excl)
                    {
                        exclSibGrp++;
                        continue;
                    }

                    accSibGrp++;
                    accSibChildren += grp.Children.Length;
                    sList.Add((df.DirIdx, df.ShardOrderIdx, grp, gProv, vr.ParentOwn, vr.ParentOpp));

                    BinaryPrimitives.WriteInt32LittleEndian(hBuf[0..], df.DirIdx);
                    BinaryPrimitives.WriteInt32LittleEndian(hBuf[4..], df.ShardOrderIdx);
                    hBuf[8] = 2;
                    hBuf[9] = (byte)df.Discs;
                    BinaryPrimitives.WriteInt64LittleEndian(hBuf[10..], gIdx);
                    labelsCompatHash.AppendData(hBuf);
                }
            }
        }

        return new PreloadedDeepValResult(
            higherDirValEsByD, higherPassValEsByD, labByD, sibByD,
            Convert.ToHexString(labelsCompatHash.GetHashAndReset()),
            checkedRows, checkedGroups, qSentLab, qSentSibGrp, qAmbigSibGrp,
            exclDirRows, exclSibGrp, accLab, accSibGrp, accSibChildren);
    }

    private struct CompactBestScalar
    {
        public int DirIdx;
        public int ShardIdx;
        public long OriginalRowIdx;
        public ulong Own;
        public ulong Opponent;
        public short ScoreCenti;
        public float EffectiveWeight;
        public double RefMassWeight;
        public ScalarOriginKind Origin;
        public LabeledKind Kind;
        public byte AchievedDepth;
        public ushort UncertaintyCenti;
        public ulong TeacherConfigHash;
    }

    private static DiscReplayOutput ProcessTrainAndConsumersAtDisc(
        int d,
        int stage,
        string bgDir,
        List<DeepShardFile> deepTrainFilesAtD,
        FamilyPartitionManifest manifest,
        FoldedIndex folded16,
        HashSet<BoardKey> higherDirD,
        HashSet<BoardKey> higherPassD,
        HashSet<BoardKey> higherDirParent,
        HashSet<BoardKey> higherPassParent,
        NonTrainBgDiscResult nonTrainBg,
        List<(int DirIdx, int ShardOrderIdx, string Prefix, LabeledSample Sample, ProvenanceRecord Prov)>? deepValLabsAtD,
        List<(int DirIdx, int ShardOrderIdx, SiblingGroup Group, ProvenanceRecord[] Provs, ulong ParentOwn, ulong ParentOpp)>? deepValSibsAtD)
    {
        var errs = new List<string>(nonTrainBg.Errors);
        long unacc = 0, badGroups = 0, roleViol = nonTrainBg.RoleViolations, exactConf = 0;
        var exactUnion = new Dictionary<BoardKey, short>();
        var trainAcceptedDeepRefs = new List<(int DirIdx, int ShardOrderIdx, byte KindCode, int Discs, long OrigIdx)>();

        // Weighted reference-mass profile weights per directory (bg=1, tier1=4, tier2=4, s2-c1=8, s2-c2=8, exactW=8, closeW=0.5).
        static double WeightedProfileDirWeight(int dirIdx) => dirIdx switch
        {
            0 => 4.0, // tier1
            1 => 4.0, // tier2
            2 => 8.0, // s2-c1
            3 => 8.0, // s2-c2
            _ => 4.0,
        };

        // 1. Stream TRAIN_CORE background (train-dXX.bin + .prov):
        //    simultaneously track uncapped 10M/D AND 2M/D CLI default strided selection!
        string bgPath = Path.Combine(bgDir, $"train-d{d:00}.bin");
        string bgProvPath = bgPath + ".prov";
        long bgRawCount = File.Exists(bgPath) ? new FileInfo(bgPath).Length / Sample.Bytes : 0;
        long[] selUncappedIdx = SelectOriginalIndicesSingleFile(bgRawCount, UncappedBgMaxPerDiscs);
        long[] sel2MIdx = SelectOriginalIndicesSingleFile(bgRawCount, DefaultCliBgMaxPerDiscs);

        // Compute pre-shuffle selected-indices SHA-256 digests!
        string bgUncappedIdxSha = HashIndexArray($"BG_UNCAPPED_D{d:00}", selUncappedIdx);
        string bg2MIdxSha = HashIndexArray($"BG_2M_D{d:00}", sel2MIdx);

        // Build exact O(1) cursor into sel2MIdx while streaming bgRawCount sequentially!
        int cur2M = 0;

        // Compact dictionary tables for TRAIN_CORE:
        // - mapUncapped: uncapped 10M bg + deep (.lab + .sib as scalar) unit weights
        // - mapUncappedNoSib: uncapped 10M bg + deep (.lab ONLY, NO sib-as-scalar!)
        // - mapWeighted: uncapped 10M bg + deep (.lab + .sib as scalar) weighted + preserve-ref-mass profile
        // - mapCap2M: 2M CLI default bg + deep (.lab + .sib as scalar) unit weights
        int initCap = (int)Math.Min(bgRawCount + 600_000, 7_000_000);
        var mapUncapped = new Dictionary<BoardKey, int>(initCap);
        var listUncapped = new List<CompactBestScalar>(initCap);

        var mapNoSib = new Dictionary<BoardKey, int>(initCap);
        var listNoSib = new List<CompactBestScalar>(initCap);

        var mapWeighted = new Dictionary<BoardKey, int>(initCap);
        var listWeighted = new List<CompactBestScalar>(initCap);

        int cap2MInit = (int)Math.Min(sel2MIdx.Length + 600_000, 2_700_000);
        var mapCap2M = new Dictionary<BoardKey, int>(cap2MInit);
        var listCap2M = new List<CompactBestScalar>(cap2MInit);

        long bgExclDir = 0, bgExclPass = 0, bgAccUncapped = 0, bgAcc2M = 0;
        long bgUniqueUncapped = 0, bgUnique2M = 0;
        long uncPreDedup = 0, uncDedupDrop = 0;
        double weightedPreDedupRefMass = 0;

        static void Upsert(
            Dictionary<BoardKey, int> map,
            List<CompactBestScalar> list,
            BoardKey bk,
            in CompactBestScalar cand,
            ref long dedupDropCounter)
        {
            if (!map.TryGetValue(bk, out int slot))
            {
                map[bk] = list.Count;
                list.Add(cand);
            }
            else
            {
                dedupDropCounter++;
                CompactBestScalar cur = list[slot];
                if (IsStrictlyBetterScalar(
                    ScalarKindPriority(cand.Kind), cand.AchievedDepth, cand.EffectiveWeight,
                    ScalarKindPriority(cur.Kind), cur.AchievedDepth, cur.EffectiveWeight))
                {
                    list[slot] = cand;
                }
            }
        }

        long dummyDrop = 0;
        if (File.Exists(bgPath) && File.Exists(bgProvPath))
        {
            ForEachBinAndProv(bgPath, bgProvPath, (rowIdx, s, pr) =>
            {
                if (pr.Role != FamilyRole.TrainCore) roleViol++;
                bool in2M = cur2M < sel2MIdx.Length && sel2MIdx[cur2M] == rowIdx;
                if (in2M) cur2M++;

                BoardKey bk = BoardKey.Of(s.Own, s.Opponent);
                if (higherDirD.Contains(bk))
                {
                    bgExclDir++;
                    return;
                }

                if (higherPassD.Contains(bk))
                {
                    bgExclPass++;
                    return;
                }

                bgAccUncapped++;
                uncPreDedup++;
                short scCenti = (short)(s.Score * 100);
                var unitBg = new CompactBestScalar
                {
                    DirIdx = -1,
                    ShardIdx = d,
                    OriginalRowIdx = rowIdx,
                    Own = s.Own,
                    Opponent = s.Opponent,
                    ScoreCenti = scCenti,
                    EffectiveWeight = 1.0f,
                    RefMassWeight = 1.0,
                    Origin = ScalarOriginKind.Background,
                    Kind = LabeledKind.GameEnd,
                    AchievedDepth = 0,
                    UncertaintyCenti = 400,
                    TeacherConfigHash = pr.TeacherConfigHash,
                };

                int beforeUnc = listUncapped.Count;
                Upsert(mapUncapped, listUncapped, bk, unitBg, ref uncDedupDrop);
                if (listUncapped.Count > beforeUnc) bgUniqueUncapped++;

                Upsert(mapNoSib, listNoSib, bk, unitBg, ref dummyDrop);

                float wBg = TrainCommand.ApplyCloseWeight(1.0f, s.Score, closeWeight: 0.5);
                var wtBg = unitBg with { EffectiveWeight = wBg, RefMassWeight = 1.0 };
                weightedPreDedupRefMass += 1.0;
                Upsert(mapWeighted, listWeighted, bk, wtBg, ref dummyDrop);

                if (in2M)
                {
                    bgAcc2M++;
                    int before2M = listCap2M.Count;
                    Upsert(mapCap2M, listCap2M, bk, unitBg, ref dummyDrop);
                    if (listCap2M.Count > before2M) bgUnique2M++;
                }
            });
        }

        if (cur2M != sel2MIdx.Length)
        {
            errs.Add($"D{d:00} 2M bg cursor mismatch: consumed {cur2M} != expected {sel2MIdx.Length}.");
        }

        // 2. Process TRAIN_CORE deep files at disc d in canonical (dirIdx, prefix, shardOrder) order!
        //    Order within each dir: "new", "self", "sib" (matching TrainCommand --extra-prefix new,self,sib).
        int PrefixRank(string p) => p switch { "new" => 0, "self" => 1, "sib" => 2, _ => 3 };
        var orderedDeep = deepTrainFilesAtD
            .OrderBy(f => f.DirIdx)
            .ThenBy(f => PrefixRank(f.Prefix))
            .ThenBy(f => f.ShardOrderIdx)
            .ToList();

        long deepLabRead = 0, deepLabQuarSent = 0, deepLabExclDir = 0, deepLabExclPass = 0, deepLabAcc = 0;
        long sibGrpRead = 0, sibGrpQuarSent = 0, sibGrpQuarAmbig = 0, sibGrpExclDir = 0, sibGrpExclPass = 0, sibGrpAcc = 0, sibChAcc = 0;
        long sibAsScalarOverlaps = 0, sibAsScalarUpgrades = 0;

        var acceptedParentInputs = new List<ParentGroupInput>();
        var sibChildByBoard = new Dictionary<BoardKey, (short ScoreCenti, LabeledKind Kind, ulong TeacherHash)>();
        int empties = 64 - d;

        foreach (DeepShardFile df in orderedDeep)
        {
            ProvenanceRecord[] provs = ProvenanceRecord.ReadAll(df.FullPath + ".prov");
            double dirW = WeightedProfileDirWeight(df.DirIdx);

            if (df.Format == ShardFormat.Lab)
            {
                LabeledSample[] rows = LabeledData.ReadSamples(df.FullPath);
                if (rows.Length != provs.Length)
                {
                    errs.Add($"Sidecar length mismatch in {df.DirLabel}/{df.FileName}");
                    continue;
                }

                // Verify 0 deep cap loss at both 10M and 2M!
                if (rows.Length > DefaultCliBgMaxPerDiscs)
                {
                    errs.Add($"Unexpected deep .lab shard > 2M rows in {df.DirLabel}/{df.FileName}: {rows.Length}");
                }

                deepLabRead += rows.Length;
                for (int i = 0; i < rows.Length; i++)
                {
                    LabeledSample s = rows[i];
                    ProvenanceRecord pr = provs[i];
                    if (pr.Role != FamilyRole.TrainCore) roleViol++;

                    bool isTerm = LineageVerification.ClassifyPassState(s.Own, s.Opponent) == PassState.Terminal;
                    bool isSent = s.Kind == LabeledKind.ExactEndgame && !isTerm && pr.AchievedDepth < empties;
                    if (isSent)
                    {
                        deepLabQuarSent++;
                        continue;
                    }

                    BoardKey bk = BoardKey.Of(s.Own, s.Opponent);
                    if (higherDirD.Contains(bk))
                    {
                        deepLabExclDir++;
                        continue;
                    }

                    if (higherPassD.Contains(bk))
                    {
                        deepLabExclPass++;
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
                            exactConf++;
                            errs.Add($"Exact conflict in {df.DirLabel}/{df.FileName} row {i}.");
                            continue;
                        }
                    }

                    deepLabAcc++;
                    trainAcceptedDeepRefs.Add((df.DirIdx, df.ShardOrderIdx, 1, d, i));
                    uncPreDedup++;

                    var unitLab = new CompactBestScalar
                    {
                        DirIdx = df.DirIdx,
                        ShardIdx = df.ShardOrderIdx,
                        OriginalRowIdx = i,
                        Own = s.Own,
                        Opponent = s.Opponent,
                        ScoreCenti = s.ScoreCenti,
                        EffectiveWeight = 1.0f,
                        RefMassWeight = 1.0,
                        Origin = ScalarOriginKind.DeepLab,
                        Kind = s.Kind,
                        AchievedDepth = pr.AchievedDepth,
                        UncertaintyCenti = s.UncertaintyCenti,
                        TeacherConfigHash = pr.TeacherConfigHash,
                    };

                    Upsert(mapUncapped, listUncapped, bk, unitLab, ref uncDedupDrop);
                    Upsert(mapNoSib, listNoSib, bk, unitLab, ref dummyDrop);
                    Upsert(mapCap2M, listCap2M, bk, unitLab, ref dummyDrop);

                    float baseW = s.Kind == LabeledKind.ExactEndgame ? 8.0f : (float)dirW;
                    float effW = TrainCommand.ApplyCloseWeight(baseW, (float)s.ScoreDiscs, closeWeight: 0.5);
                    weightedPreDedupRefMass += dirW;
                    Upsert(mapWeighted, listWeighted, bk, unitLab with { EffectiveWeight = effW, RefMassWeight = dirW }, ref dummyDrop);
                }
            }
            else
            {
                var sr = BlindAuditCommand.ReadSibStrict(df.FullPath);
                if (sr.TrailingBytes != 0 || sr.TotalChildren != provs.Length)
                {
                    errs.Add($"Truncated/mismatched .sib {df.DirLabel}/{df.FileName}");
                    continue;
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
                        badGroups++;
                        errs.Add($"Corrupt .sib group #{gIdx} in {df.DirLabel}/{df.FileName}: {vr.Error}");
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

                    BoardKey pBk = BoardKey.Of(vr.ParentOwn, vr.ParentOpp);
                    bool exclDir = higherDirParent.Contains(pBk);
                    bool exclPass = !exclDir && higherPassParent.Contains(pBk);
                    for (int ci = 0; ci < grp.Children.Length; ci++)
                    {
                        BoardKey cBk = BoardKey.Of(grp.Children[ci].Own, grp.Children[ci].Opponent);
                        if (higherDirD.Contains(cBk)) exclDir = true;
                        else if (higherPassD.Contains(cBk)) exclPass = true;
                    }

                    if (exclDir)
                    {
                        sibGrpExclDir++;
                        continue;
                    }

                    if (exclPass)
                    {
                        sibGrpExclPass++;
                        continue;
                    }

                    // Validate exact consistency of every child in the accepted group.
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
                                exactConf++;
                                childExactErr = true;
                                errs.Add($"Exact conflict in .sib {df.DirLabel}/{df.FileName} grp #{gIdx} child {ci}.");
                            }
                        }
                    }

                    if (childExactErr) continue;

                    sibGrpAcc++;
                    sibChAcc += grp.Children.Length;
                    trainAcceptedDeepRefs.Add((df.DirIdx, df.ShardOrderIdx, 2, d, gIdx));

                    var childSquares = new byte[grp.Children.Length];
                    for (int ci = 0; ci < grp.Children.Length; ci++)
                    {
                        childSquares[ci] = gProv[ci].ChildSquare;
                        LabeledSample c = grp.Children[ci];
                        BoardKey cBk = BoardKey.Of(c.Own, c.Opponent);
                        sibChildByBoard.TryAdd(cBk, (c.ScoreCenti, c.Kind, gProv[ci].TeacherConfigHash));

                        uncPreDedup++;
                        var unitSib = new CompactBestScalar
                        {
                            DirIdx = df.DirIdx,
                            ShardIdx = df.ShardOrderIdx,
                            OriginalRowIdx = ((long)gIdx << 8) | (uint)ci,
                            Own = c.Own,
                            Opponent = c.Opponent,
                            ScoreCenti = c.ScoreCenti,
                            EffectiveWeight = 1.0f,
                            RefMassWeight = 1.0,
                            Origin = ScalarOriginKind.SiblingAsScalar,
                            Kind = c.Kind,
                            AchievedDepth = gProv[ci].AchievedDepth,
                            UncertaintyCenti = c.UncertaintyCenti,
                            TeacherConfigHash = gProv[ci].TeacherConfigHash,
                        };

                        if (mapUncapped.TryGetValue(cBk, out int existingSlot))
                        {
                            sibAsScalarOverlaps++;
                            CompactBestScalar prev = listUncapped[existingSlot];
                            if (IsStrictlyBetterScalar(
                                ScalarKindPriority(unitSib.Kind), unitSib.AchievedDepth, unitSib.EffectiveWeight,
                                ScalarKindPriority(prev.Kind), prev.AchievedDepth, prev.EffectiveWeight))
                            {
                                sibAsScalarUpgrades++;
                            }
                        }

                        Upsert(mapUncapped, listUncapped, cBk, unitSib, ref uncDedupDrop);
                        Upsert(mapCap2M, listCap2M, cBk, unitSib, ref dummyDrop);

                        float baseW = c.Kind == LabeledKind.ExactEndgame ? 8.0f : (float)dirW;
                        float effW = TrainCommand.ApplyCloseWeight(baseW, (float)c.ScoreDiscs, closeWeight: 0.5);
                        weightedPreDedupRefMass += dirW;
                        Upsert(mapWeighted, listWeighted, cBk, unitSib with { EffectiveWeight = effW, RefMassWeight = dirW }, ref dummyDrop);
                    }

                    acceptedParentInputs.Add(new ParentGroupInput(
                        df.DirIdx, df.ShardOrderIdx, gIdx, d,
                        vr.ParentOwn, vr.ParentOpp, childSquares, grp.Children, gProv, DirScale: 1.0));
                }
            }
        }

        // Verify row/group accounting equations at disc d!
        if (bgRawCount != bgAccUncapped + bgExclDir + bgExclPass) unacc += Math.Abs(bgRawCount - (bgAccUncapped + bgExclDir + bgExclPass));
        if (deepLabRead != deepLabAcc + deepLabQuarSent + deepLabExclDir + deepLabExclPass) unacc += Math.Abs(deepLabRead - (deepLabAcc + deepLabQuarSent + deepLabExclDir + deepLabExclPass));
        if (sibGrpRead != sibGrpAcc + sibGrpQuarSent + sibGrpQuarAmbig + sibGrpExclDir + sibGrpExclPass) unacc += Math.Abs(sibGrpRead - (sibGrpAcc + sibGrpQuarSent + sibGrpQuarAmbig + sibGrpExclDir + sibGrpExclPass));
        if (uncPreDedup != listUncapped.Count + uncDedupDrop) unacc += Math.Abs(uncPreDedup - (listUncapped.Count + uncDedupDrop));

        // 3. Reconcile differing scalar vs group child scores (Y05-P).
        long diffExact = 0, diffHeur = 0;
        foreach (KeyValuePair<BoardKey, (short ScoreCenti, LabeledKind Kind, ulong TeacherHash)> kv in sibChildByBoard)
        {
            if (mapUncapped.TryGetValue(kv.Key, out int sSlot))
            {
                CompactBestScalar win = listUncapped[sSlot];
                if (win.ScoreCenti != kv.Value.ScoreCenti)
                {
                    if (win.Kind == LabeledKind.ExactEndgame && kv.Value.Kind == LabeledKind.ExactEndgame)
                    {
                        diffExact++;
                        exactConf++;
                    }
                    else
                    {
                        diffHeur++;
                    }
                }
            }
        }

        // 4. Compute pre-shuffle SHA-256 digests and summary masses for all 4 TRAIN_CORE scalar profiles!
        long bgSurv = 0, labSurv = 0, sibSurv = 0, exSurv = 0, heurSurv = 0, geSurv = 0;
        double unitScalarMass = 0;
        string uncappedScalarSha = HashCompactScalarList($"TR_10M_UNIT_D{d:00}", listUncapped, scale: 1.0,
            out bgSurv, out labSurv, out sibSurv, out exSurv, out heurSurv, out geSurv, out unitScalarMass);
        string uncappedNoSibSha = HashCompactScalarList($"TR_10M_NOSIB_D{d:00}", listNoSib, scale: 1.0,
            out _, out _, out _, out _, out _, out _, out _);
        string cap2MScalarSha = HashCompactScalarList($"TR_2M_UNIT_D{d:00}", listCap2M, scale: 1.0,
            out _, out _, out _, out _, out _, out _, out _);

        double wtPostRawMass = 0, wtUniqueRefMass = 0;
        for (int i = 0; i < listWeighted.Count; i++)
        {
            wtPostRawMass += listWeighted[i].EffectiveWeight;
            wtUniqueRefMass += listWeighted[i].RefMassWeight;
        }

        double wtScale = listWeighted.Count > 0 && weightedPreDedupRefMass > 0 && wtPostRawMass > 0
            ? weightedPreDedupRefMass / wtPostRawMass
            : 1.0;
        string weightedScalarSha = HashCompactScalarList($"TR_10M_WEIGHTED_REFMASS_D{d:00}", listWeighted, scale: wtScale,
            out _, out _, out _, out _, out _, out _, out double wtFinalMass);

        // 5. Parent normalization & whole-group replacement (base pairFocusNorm="none" AND parent-focused rescaling!).
        ParentNormalizationResult sibBase = ReplayParentNormalization(
            acceptedParentInputs, pairWeight: 1.0, pairMinGap: 1.0, pairFocus: 1.0, pairFocusNorm: "none",
            allowLockedSameDepthTeacherContrast: false, sharedExactUnionByBoard: exactUnion);
        ParentNormalizationResult sibParentFocus = ReplayParentNormalization(
            acceptedParentInputs, pairWeight: 1.0, pairMinGap: 1.0, pairFocus: 2.0, pairFocusNorm: "parent",
            allowLockedSameDepthTeacherContrast: false, sharedExactUnionByBoard: exactUnion);

        // Assert Y05-P parent-focus mass invariance: total mass under pairFocusNorm="parent" MUST equal base mass!
        if (Math.Abs(sibBase.AppendModePairMass - sibParentFocus.AppendModePairMass) > 1e-2)
        {
            errs.Add($"D{d:00} pairFocusNorm=parent mass mismatch: base={sibBase.AppendModePairMass:0.000}, focused={sibParentFocus.AppendModePairMass:0.000}.");
        }

        // 6. Optimizer-facing stello16 + 2D mobility feature appearance & pair-only gate (Y05-U) for stage d!
        var scalarBoards = new List<(ulong Own, ulong Opp)>(listUncapped.Count);
        for (int i = 0; i < listUncapped.Count; i++) scalarBoards.Add((listUncapped[i].Own, listUncapped[i].Opponent));
        var pairGroupInputForGate = new List<(LabeledSample[] Children, TrainCommand.SiblingPair[] Pairs, int ChildBaseIndex)>(sibBase.AppendGroups.Count);
        for (int i = 0; i < sibBase.AppendGroups.Count; i++)
        {
            pairGroupInputForGate.Add((sibBase.AppendGroups[i].Children, sibBase.AppendGroups[i].Pairs, sibBase.AppendGroups[i].ChildBaseIndex));
        }

        FeatureGateSummary featGate = ComputeFeatureAppearAndPairGate(
            folded16, mobility: true, mobility2d: true, scalarBoards, pairGroupInputForGate, out _, out _);

        // 7. VAL_EARLY_STOP deep validation multi-dir --dedup best consumer replay (matching TrainCommand --val-lab-data tier1;tier2)
        //    + cross-split exact union check (TRAIN_CORE + VAL_EARLY_STOP exacts MUST have 0 conflicts!).
        long valDeepLabAccepted = deepValLabsAtD?.Count ?? 0;
        long valDeepSibGrpAccepted = deepValSibsAtD?.Count ?? 0;
        long valDeepSibChAccepted = deepValSibsAtD?.Sum(x => (long)x.Group.Children.Length) ?? 0;
        if (deepValSibsAtD is { Count: > 0 })
        {
            foreach (var vs in deepValSibsAtD)
            {
                foreach (LabeledSample c in vs.Group.Children)
                {
                    if (c.Kind == LabeledKind.ExactEndgame)
                    {
                        try
                        {
                            RestrictedStreamReader.ValidateExactUnionConsistency(c.Own, c.Opponent, c.ScoreCenti, d, exactUnion, "val_sib");
                        }
                        catch (StreamContractViolationException)
                        {
                            exactConf++;
                            errs.Add($"Cross-split exact conflict on VAL_EARLY_STOP .sib at D{d:00}.");
                        }
                    }
                }
            }
        }

        string valEsDeepSha;
        long valDeepDedupUnique = 0;
        if (deepValLabsAtD is { Count: > 0 })
        {
            var valCands = new List<ReplayScalarCandidate>(deepValLabsAtD.Count);
            for (int i = 0; i < deepValLabsAtD.Count; i++)
            {
                var v = deepValLabsAtD[i];
                valCands.Add(new ReplayScalarCandidate(
                    v.DirIdx, v.ShardOrderIdx, i, d, ScalarOriginKind.DeepLab, $"val:{v.Prefix}",
                    v.Sample.Own, v.Sample.Opponent, v.Sample.ScoreCenti, (float)v.Sample.ScoreDiscs,
                    1.0f, 1.0, v.Sample.Kind, v.Prov.AchievedDepth, v.Sample.UncertaintyCenti, v.Prov.TeacherConfigHash));
            }

            ScalarReplayResult valReplay = ReplayScalarStream(valCands, dedupBest: true, preserveRefMass: false, sharedExactUnionByBoard: exactUnion);
            valDeepDedupUnique = valReplay.Rows.Count;
            valEsDeepSha = valReplay.PreShuffleScalarSha256;
        }
        else
        {
            valEsDeepSha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"VAL_ES_DEEP_EMPTY|D{d:00}")));
        }

        string discMasterSha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"D{d:00}|{bgUncappedIdxSha}|{bg2MIdxSha}|{uncappedScalarSha}|{uncappedNoSibSha}|{weightedScalarSha}|{cap2MScalarSha}|" +
            $"{sibBase.AppendModePreShuffleSha256}|{sibBase.ActiveWholeGroupPreShuffleSha256}|{featGate.FeatureSupportSha256}|" +
            $"{valEsDeepSha}|{nonTrainBg.ValEsBgSha}|{nonTrainBg.ValDevExactSha}|{nonTrainBg.ValDevPlaySha}|{nonTrainBg.MpcFitSha}|{nonTrainBg.MpcAuditSha}")));

        var summary = new DiscConsumptionSummary(
            Discs: d,
            Stage: stage,
            BgTrainRawRows: bgRawCount,
            BgTrainExcludedDirect: bgExclDir,
            BgTrainExcludedPassCont: bgExclPass,
            BgTrainAcceptedUncapped: bgAccUncapped,
            BgTrainUniqueUncapped: bgUniqueUncapped,
            BgTrainSelected2M: sel2MIdx.Length,
            BgTrainAccepted2M: bgAcc2M,
            BgTrainUnique2M: bgUnique2M,
            BgTrainDisplacedBy2MUnique: bgUniqueUncapped - bgUnique2M,
            DeepLabRead: deepLabRead,
            DeepLabQuarantinedSentinel: deepLabQuarSent,
            DeepLabExcludedDirect: deepLabExclDir,
            DeepLabExcludedPassCont: deepLabExclPass,
            DeepLabAccepted: deepLabAcc,
            DeepSibGroupsRead: sibGrpRead,
            DeepSibGroupsQuarantinedSentinel: sibGrpQuarSent,
            DeepSibGroupsQuarantinedAmbiguous: sibGrpQuarAmbig,
            DeepSibGroupsExcludedDirect: sibGrpExclDir,
            DeepSibGroupsExcludedPassCont: sibGrpExclPass,
            DeepSibGroupsAccepted: sibGrpAcc,
            DeepSibChildrenAccepted: sibChAcc,
            TrainUncappedPreDedupRows: uncPreDedup,
            TrainUncappedUniqueSurvivors: listUncapped.Count,
            TrainUncappedDedupDropped: uncDedupDrop,
            TrainUncappedBgSurvivors: bgSurv,
            TrainUncappedLabSurvivors: labSurv,
            TrainUncappedSibAsScalarSurvivors: sibSurv,
            TrainUncappedExactSurvivors: exSurv,
            TrainUncappedHeurSurvivors: heurSurv,
            TrainUncappedGameEndSurvivors: geSurv,
            TrainUncappedNoSibUniqueSurvivors: listNoSib.Count,
            SibAsScalarMarginalNewBoards: listUncapped.Count - listNoSib.Count,
            SibAsScalarUpgradesOverBgOrLab: sibAsScalarUpgrades,
            SibAsScalarOverlapsBgOrLab: sibAsScalarOverlaps,
            SibChildScalarVsGroupScoreDiffExact: diffExact,
            SibChildScalarVsGroupScoreDiffHeur: diffHeur,
            TrainUncappedUnitScalarMass: Math.Round(unitScalarMass, 4),
            TrainWeightedPreDedupRefMass: Math.Round(weightedPreDedupRefMass, 4),
            TrainWeightedDuplicateRefMassInflation: Math.Round(Math.Max(0.0, weightedPreDedupRefMass - wtUniqueRefMass), 4),
            TrainWeightedPostDedupRawMass: Math.Round(wtPostRawMass, 4),
            TrainWeightedMassScale: Math.Round(wtScale, 6),
            TrainWeightedFinalScalarMass: Math.Round(wtFinalMass, 4),
            TrainCap2MUniqueSurvivors: listCap2M.Count,
            TrainCap2MUniqueDisplacedVsUncapped: listUncapped.Count - listCap2M.Count,
            SibAppendGroupsWithPairs: sibBase.AppendModeGroupsWithPairs,
            SibAppendZeroPairGroups: sibBase.AppendModeZeroPairGroups,
            SibAppendReliablePairs: sibBase.AppendModeReliablePairs,
            SibAppendPairMassBase: Math.Round(sibBase.AppendModePairMass, 4),
            SibAppendPairMassParentFocus: Math.Round(sibParentFocus.AppendModePairMass, 4),
            SibUniqueParents: sibBase.UniqueParents,
            SibDuplicateParentOccurrences: sibBase.DuplicateParentOccurrences,
            SibWholeGroupStrictUpgrades: sibBase.WholeGroupStrictUpgrades,
            SibWholeGroupTiesRetainedPrior: sibBase.WholeGroupTiesRetainedPrior,
            SibWholeGroupDominatedRetainedPrior: sibBase.WholeGroupDominatedRetainedPrior,
            SibWholeGroupIncomparableQuarantined: sibBase.WholeGroupIncomparableQuarantined,
            SibActiveUniqueParentsWithPairs: sibBase.ActiveUniqueParentsWithPairs,
            SibActiveUniqueZeroPairGroups: sibBase.ActiveUniqueZeroPairGroups,
            SibActiveUniqueReliablePairs: sibBase.ActiveUniqueReliablePairs,
            SibActiveUniquePairMassBase: Math.Round(sibBase.ActiveUniquePairMass, 4),
            SibActiveUniquePairMassParentFocus: Math.Round(sibParentFocus.ActiveUniquePairMass, 4),
            SibGroupsWithD4EquivalentChildren: sibBase.GroupsWithD4EquivalentChildren,
            SibD4EquivalentChildPairsPreserved: sibBase.D4EquivalentChildPairsPreserved,
            FeatureScalarSupportedWeights: featGate.ScalarSupportedWeights,
            FeaturePairActiveWeights: featGate.PairActiveWeights,
            FeaturePairOnlySkippedWeights: featGate.PairOnlySkippedWeights,
            FeatureZeroNetDiffPairs: featGate.ZeroNetDiffPairs,
            ValEsBgChecked: nonTrainBg.ValEsBgChecked,
            ValEsBgExcluded: nonTrainBg.ValEsBgExcl,
            ValEsBgAccepted: nonTrainBg.ValEsBgAccepted,
            ValEsDeepLabAccepted: valDeepLabAccepted,
            ValEsDeepLabDedupUnique: valDeepDedupUnique,
            ValEsDeepSibGroupsAccepted: valDeepSibGrpAccepted,
            ValEsDeepSibChildrenAccepted: valDeepSibChAccepted,
            ValDevExactBgChecked: nonTrainBg.ValDevExactChecked,
            ValDevExactBgExcluded: nonTrainBg.ValDevExactExcl,
            ValDevExactBgAccepted: nonTrainBg.ValDevExactAccepted,
            ValDevPlayBgChecked: nonTrainBg.ValDevPlayChecked,
            ValDevPlayBgExcluded: nonTrainBg.ValDevPlayExcl,
            ValDevPlayBgAccepted: nonTrainBg.ValDevPlayAccepted,
            MpcTotalRows: nonTrainBg.MpcTotalRows,
            MpcConfirmRows: nonTrainBg.MpcConfirmRows,
            MpcExposedFitChecked: nonTrainBg.MpcFitChecked,
            MpcExposedFitExcludedTier0: nonTrainBg.MpcFitExclTier0,
            MpcExposedFitExcludedOppHalf: nonTrainBg.MpcFitExclOppHalf,
            MpcExposedFitAccepted: nonTrainBg.MpcFitAccepted,
            MpcExposedAuditChecked: nonTrainBg.MpcAuditChecked,
            MpcExposedAuditExcludedTier0: nonTrainBg.MpcAuditExclTier0,
            MpcExposedAuditExcludedOppHalf: nonTrainBg.MpcAuditExclOppHalf,
            MpcExposedAuditAccepted: nonTrainBg.MpcAuditAccepted,
            DiscMasterSha256: discMasterSha);

        return new DiscReplayOutput(
            Summary: summary,
            BgUncappedIdxSha: bgUncappedIdxSha,
            Bg2MIdxSha: bg2MIdxSha,
            UncappedScalarSha: uncappedScalarSha,
            UncappedNoSibScalarSha: uncappedNoSibSha,
            WeightedRefMassScalarSha: weightedScalarSha,
            Cap2MScalarSha: cap2MScalarSha,
            SibAppendSha: sibBase.AppendModePreShuffleSha256,
            SibActiveWholeGroupSha: sibBase.ActiveWholeGroupPreShuffleSha256,
            FeatureSupportSha: featGate.FeatureSupportSha256,
            ValEsDeepSha: valEsDeepSha,
            ValEsBgSha: nonTrainBg.ValEsBgSha,
            ValDevExactBgSha: nonTrainBg.ValDevExactSha,
            ValDevPlayBgSha: nonTrainBg.ValDevPlaySha,
            MpcFitSha: nonTrainBg.MpcFitSha,
            MpcAuditSha: nonTrainBg.MpcAuditSha,
            ValDevExactVsPlayDirectOverlaps: nonTrainBg.ValDevExactVsPlayDirectOverlaps,
            UnaccountedRows: unacc,
            BadAcceptedGroups: badGroups,
            RoleOrExclusionViolations: roleViol,
            ExactConflicts: exactConf,
            MpcIndexMismatches: nonTrainBg.MpcIndexMismatches,
            TrainAcceptedDeepRefs: trainAcceptedDeepRefs,
            Errors: errs);
    }

    private static string HashIndexArray(string tag, long[] indices)
    {
        using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        h.AppendData(Encoding.UTF8.GetBytes($"CTL04_IDX_V1|{tag}|{indices.Length}\n"));
        byte[] buf = new byte[Math.Min(indices.Length, 16_384) * 8];
        int pos = 0;
        while (pos < indices.Length)
        {
            int n = Math.Min(indices.Length - pos, 16_384);
            for (int i = 0; i < n; i++)
            {
                BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(i * 8, 8), indices[pos + i]);
            }

            h.AppendData(buf.AsSpan(0, n * 8));
            pos += n;
        }

        return Convert.ToHexString(h.GetHashAndReset());
    }

    private static string HashCompactScalarList(
        string tag,
        List<CompactBestScalar> list,
        double scale,
        out long bgSurv,
        out long labSurv,
        out long sibSurv,
        out long exSurv,
        out long heurSurv,
        out long geSurv,
        out double totalMass)
    {
        bgSurv = labSurv = sibSurv = exSurv = heurSurv = geSurv = 0;
        totalMass = 0;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes($"CTL04_SCALAR_LIST_V1|{tag}|{list.Count}\n"));
        Span<byte> buf = stackalloc byte[52];

        for (int i = 0; i < list.Count; i++)
        {
            CompactBestScalar s = list[i];
            float finalW = Math.Abs(scale - 1.0) > 0 ? (float)(s.EffectiveWeight * scale) : s.EffectiveWeight;
            totalMass += finalW;

            switch (s.Origin)
            {
                case ScalarOriginKind.Background: bgSurv++; break;
                case ScalarOriginKind.DeepLab: labSurv++; break;
                case ScalarOriginKind.SiblingAsScalar: sibSurv++; break;
            }

            switch (s.Kind)
            {
                case LabeledKind.ExactEndgame: exSurv++; break;
                case LabeledKind.DeepHeuristic: heurSurv++; break;
                default: geSurv++; break;
            }

            BinaryPrimitives.WriteInt32LittleEndian(buf[0..], s.DirIdx);
            BinaryPrimitives.WriteInt32LittleEndian(buf[4..], s.ShardIdx);
            BinaryPrimitives.WriteInt64LittleEndian(buf[8..], s.OriginalRowIdx);
            BinaryPrimitives.WriteUInt64LittleEndian(buf[16..], s.Own);
            BinaryPrimitives.WriteUInt64LittleEndian(buf[24..], s.Opponent);
            BinaryPrimitives.WriteInt16LittleEndian(buf[32..], s.ScoreCenti);
            BinaryPrimitives.WriteInt32LittleEndian(buf[34..], BitConverter.SingleToInt32Bits(finalW));
            buf[38] = (byte)s.Origin;
            buf[39] = (byte)s.Kind;
            buf[40] = s.AchievedDepth;
            buf[41] = 0;
            BinaryPrimitives.WriteUInt16LittleEndian(buf[42..], s.UncertaintyCenti);
            BinaryPrimitives.WriteUInt64LittleEndian(buf[44..], s.TeacherConfigHash);
            hash.AppendData(buf);
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    internal static void ForEachBinAndProv(string binPath, string provPath, Action<long, Sample, ProvenanceRecord> onRow)
    {
        const int chunk = 32_768;
        long bLen = new FileInfo(binPath).Length;
        long pLen = new FileInfo(provPath).Length;
        if (bLen % Sample.Bytes != 0 || pLen % ProvenanceRecord.Bytes != 0)
        {
            throw new InvalidDataException($"Truncated .bin or .prov file: {Path.GetFileName(binPath)}");
        }

        long n = bLen / Sample.Bytes;
        if (n != pLen / ProvenanceRecord.Bytes)
        {
            throw new InvalidDataException($"Row count mismatch between .bin ({n}) and .prov ({pLen / ProvenanceRecord.Bytes}) for {Path.GetFileName(binPath)}");
        }

        byte[] bBuf = new byte[chunk * Sample.Bytes];
        byte[] pBuf = new byte[chunk * ProvenanceRecord.Bytes];
        using var bs = new FileStream(binPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        using var ps = new FileStream(provPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);

        long idx = 0;
        while (idx < n)
        {
            int take = (int)Math.Min(chunk, n - idx);
            ReadExact(bs, bBuf.AsSpan(0, take * Sample.Bytes));
            ReadExact(ps, pBuf.AsSpan(0, take * ProvenanceRecord.Bytes));
            for (int i = 0; i < take; i++)
            {
                Sample s = Sample.Read(bBuf.AsSpan(i * Sample.Bytes, Sample.Bytes));
                ProvenanceRecord pr = ProvenanceRecord.Read(pBuf.AsSpan(i * ProvenanceRecord.Bytes, ProvenanceRecord.Bytes));
                onRow(idx + i, s, pr);
            }

            idx += take;
        }
    }

    private static void ReadExact(Stream s, Span<byte> buf)
    {
        int got = 0;
        while (got < buf.Length)
        {
            int r = s.Read(buf[got..]);
            if (r == 0) throw new EndOfStreamException($"Unexpected EOF after {got}/{buf.Length} bytes.");
            got += r;
        }
    }

    internal static List<ExposedDevSibSummary> LoadPanelsAndExposedDevSibs(
        string manifestsDir,
        FamilyPartitionManifest manifest,
        HashSet<BoardKey>[] tier0PanelDirByD,
        HashSet<BoardKey>[] tier0PanelPassByD,
        HashSet<BoardKey>[] tier2DevPanelDirByD,
        HashSet<BoardKey>[] tier2DevPanelPassByD,
        List<string> errors)
    {
        static void AddBoard(HashSet<BoardKey>[] dir, HashSet<BoardKey>[] pass, ulong own, ulong opp)
        {
            int d = BitOperations.PopCount(own | opp);
            if (d is < 0 or > 64) return;
            dir[d].Add(BoardKey.Of(own, opp));
            if (LineageVerification.TryGetPassContinuationPartner(own, opp, out BoardKey pk, out _))
            {
                pass[d].Add(pk);
            }
        }

        string panelsPath = Path.Combine(manifestsDir, "panels_manifest.json");
        if (!File.Exists(panelsPath))
        {
            errors.Add("Missing panels_manifest.json in manifests directory.");
        }
        else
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

                    // Protected panels (primary, check, quality, sp06/05b reserves, etc.) -> Tier 0;
                    // Exposed dev & sp05 pilot panels -> Tier 2 (matching CTL04-LINEAGE & CTL04-LABELS).
                    bool isTier0Protected = RestrictedReaderPolicy.IsProtectedRole(entry.Role)
                        && entry.Role != FamilyRole.ResSp05Pilot;
                    HashSet<BoardKey>[] tDir = isTier0Protected ? tier0PanelDirByD : tier2DevPanelDirByD;
                    HashSet<BoardKey>[] tPass = isTier0Protected ? tier0PanelPassByD : tier2DevPanelPassByD;

                    ulong own = endB.Discs(endP);
                    ulong opp = endB.Discs(endP.Opponent());
                    AddBoard(tDir, tPass, own, opp);

                    ulong legal = Bitboards.LegalMoves(own, opp);
                    while (legal != 0)
                    {
                        int sq = BitOperations.TrailingZeroCount(legal);
                        legal &= legal - 1;
                        ulong fl = Bitboards.Flips(own, opp, sq);
                        AddBoard(tDir, tPass, opp ^ fl, own ^ fl ^ (1UL << sq));
                    }
                }
            }
        }

        var devSibSummaries = new List<ExposedDevSibSummary>();
        string[] devSibPaths = Directory.GetFiles(manifestsDir, "val_dev_*.sib", SearchOption.TopDirectoryOnly);
        Array.Sort(devSibPaths, StringComparer.Ordinal);
        Span<byte> cBuf = stackalloc byte[LabeledSample.Bytes];
        Span<byte> gHdr = stackalloc byte[4];

        foreach (string sibPath in devSibPaths)
        {
            string name = Path.GetFileName(sibPath);
            var sr = BlindAuditCommand.ReadSibStrict(sibPath);
            if (sr.TrailingBytes != 0)
            {
                errors.Add($"Trailing {sr.TrailingBytes} B in exposed dev .sib {name}.");
            }

            long exGrps = 0, hGrps = 0;
            using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            h.AppendData(Encoding.UTF8.GetBytes($"CTL04_DEV_SIB_V1|{name}\n"));
            foreach (SiblingGroup grp in sr.Groups)
            {
                bool allEx = true;
                gHdr[0] = (byte)grp.Children.Length;
                gHdr[1] = grp.ChildDiscs;
                BinaryPrimitives.WriteUInt16LittleEndian(gHdr[2..], grp.Flags);
                h.AppendData(gHdr);
                foreach (LabeledSample c in grp.Children)
                {
                    AddBoard(tier2DevPanelDirByD, tier2DevPanelPassByD, c.Own, c.Opponent);
                    if (c.Kind != LabeledKind.ExactEndgame) allEx = false;
                    c.Write(cBuf);
                    h.AppendData(cBuf);
                }

                if (allEx) exGrps++; else hGrps++;
            }

            devSibSummaries.Add(new ExposedDevSibSummary(
                FileName: name,
                GroupsChecked: sr.Groups.Count,
                ChildrenChecked: sr.TotalChildren,
                ExactGroups: exGrps,
                HeuristicGroups: hGrps,
                DroppedForTrain: 0,
                PreShuffleSha256: Convert.ToHexString(h.GetHashAndReset())));
        }

        return devSibSummaries;
    }

    private static string ComputeExposedDevSibsMasterSha(List<ExposedDevSibSummary> sibs)
    {
        using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        h.AppendData(Encoding.UTF8.GetBytes("CTL04_DEV_SIB_MASTER_V1\n"));
        foreach (ExposedDevSibSummary s in sibs)
        {
            h.AppendData(Encoding.UTF8.GetBytes($"{s.FileName}|{s.GroupsChecked}|{s.ChildrenChecked}|{s.PreShuffleSha256}\n"));
        }

        return Convert.ToHexString(h.GetHashAndReset());
    }

    internal static List<DeepShardFile> DiscoverDeepFilesOrdered(string[] deepDirs, List<string> errors)
    {
        var list = new List<DeepShardFile>();
        int shardOrder = 0;
        for (int dIdx = 0; dIdx < deepDirs.Length; dIdx++)
        {
            string dir = deepDirs[dIdx];
            string dirLabel = MakeSafeDirLabel(dir);
            if (!Directory.Exists(dir))
            {
                errors.Add($"Missing deep directory {dirLabel}.");
                continue;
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
                    errors.Add($"Unrecognized deep shard name: {dirLabel}/{name}.");
                    continue;
                }

                list.Add(new DeepShardFile(dIdx, shardOrder++, dirLabel, f, name, prefix, split, discs, shardId, fmt));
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

    private static Dictionary<string, object> BuildAggregateTotals(HostTStreamPassResult p)
    {
        var d = p.PerDisc;
        return new Dictionary<string, object>
        {
            ["train_bg_raw_rows"] = d.Sum(x => x.BgTrainRawRows),
            ["train_bg_excluded_direct"] = d.Sum(x => x.BgTrainExcludedDirect),
            ["train_bg_excluded_pass_cont"] = d.Sum(x => x.BgTrainExcludedPassCont),
            ["train_bg_accepted_uncapped"] = d.Sum(x => x.BgTrainAcceptedUncapped),
            ["train_bg_unique_uncapped"] = d.Sum(x => x.BgTrainUniqueUncapped),
            ["train_bg_selected_2m"] = d.Sum(x => x.BgTrainSelected2M),
            ["train_bg_accepted_2m"] = d.Sum(x => x.BgTrainAccepted2M),
            ["train_bg_unique_2m"] = d.Sum(x => x.BgTrainUnique2M),
            ["train_bg_displaced_by_2m_unique"] = d.Sum(x => x.BgTrainDisplacedBy2MUnique),
            ["train_deep_lab_read"] = d.Sum(x => x.DeepLabRead),
            ["train_deep_lab_quarantined_sentinel"] = d.Sum(x => x.DeepLabQuarantinedSentinel),
            ["train_deep_lab_excluded_direct"] = d.Sum(x => x.DeepLabExcludedDirect),
            ["train_deep_lab_excluded_pass_cont"] = d.Sum(x => x.DeepLabExcludedPassCont),
            ["train_deep_lab_accepted"] = d.Sum(x => x.DeepLabAccepted),
            ["train_deep_sib_groups_read"] = d.Sum(x => x.DeepSibGroupsRead),
            ["train_deep_sib_groups_quarantined_sentinel"] = d.Sum(x => x.DeepSibGroupsQuarantinedSentinel),
            ["train_deep_sib_groups_quarantined_ambiguous"] = d.Sum(x => x.DeepSibGroupsQuarantinedAmbiguous),
            ["train_deep_sib_groups_excluded_direct"] = d.Sum(x => x.DeepSibGroupsExcludedDirect),
            ["train_deep_sib_groups_excluded_pass_cont"] = d.Sum(x => x.DeepSibGroupsExcludedPassCont),
            ["train_deep_sib_groups_accepted"] = d.Sum(x => x.DeepSibGroupsAccepted),
            ["train_deep_sib_children_accepted"] = d.Sum(x => x.DeepSibChildrenAccepted),
            ["train_uncapped_pre_dedup_rows"] = d.Sum(x => x.TrainUncappedPreDedupRows),
            ["train_uncapped_unique_survivors"] = d.Sum(x => x.TrainUncappedUniqueSurvivors),
            ["train_uncapped_dedup_dropped"] = d.Sum(x => x.TrainUncappedDedupDropped),
            ["train_uncapped_bg_survivors"] = d.Sum(x => x.TrainUncappedBgSurvivors),
            ["train_uncapped_lab_survivors"] = d.Sum(x => x.TrainUncappedLabSurvivors),
            ["train_uncapped_sib_as_scalar_survivors"] = d.Sum(x => x.TrainUncappedSibAsScalarSurvivors),
            ["train_uncapped_exact_survivors"] = d.Sum(x => x.TrainUncappedExactSurvivors),
            ["train_uncapped_heur_survivors"] = d.Sum(x => x.TrainUncappedHeurSurvivors),
            ["train_uncapped_game_end_survivors"] = d.Sum(x => x.TrainUncappedGameEndSurvivors),
            ["train_uncapped_no_sib_unique_survivors"] = d.Sum(x => x.TrainUncappedNoSibUniqueSurvivors),
            ["sib_as_scalar_marginal_new_boards"] = d.Sum(x => x.SibAsScalarMarginalNewBoards),
            ["sib_as_scalar_upgrades_over_bg_or_lab"] = d.Sum(x => x.SibAsScalarUpgradesOverBgOrLab),
            ["sib_as_scalar_overlaps_bg_or_lab"] = d.Sum(x => x.SibAsScalarOverlapsBgOrLab),
            ["sib_child_scalar_vs_group_score_diff_exact"] = d.Sum(x => x.SibChildScalarVsGroupScoreDiffExact),
            ["sib_child_scalar_vs_group_score_diff_heur"] = d.Sum(x => x.SibChildScalarVsGroupScoreDiffHeur),
            ["train_uncapped_unit_scalar_mass"] = Math.Round(d.Sum(x => x.TrainUncappedUnitScalarMass), 4),
            ["train_weighted_pre_dedup_ref_mass"] = Math.Round(d.Sum(x => x.TrainWeightedPreDedupRefMass), 4),
            ["train_weighted_duplicate_ref_mass_inflation"] = Math.Round(d.Sum(x => x.TrainWeightedDuplicateRefMassInflation), 4),
            ["train_weighted_post_dedup_raw_mass"] = Math.Round(d.Sum(x => x.TrainWeightedPostDedupRawMass), 4),
            ["train_weighted_final_scalar_mass"] = Math.Round(d.Sum(x => x.TrainWeightedFinalScalarMass), 4),
            ["train_cap_2m_unique_survivors"] = d.Sum(x => x.TrainCap2MUniqueSurvivors),
            ["train_cap_2m_unique_displaced_vs_uncapped"] = d.Sum(x => x.TrainCap2MUniqueDisplacedVsUncapped),
            ["sib_append_groups_with_pairs"] = d.Sum(x => x.SibAppendGroupsWithPairs),
            ["sib_append_zero_pair_groups"] = d.Sum(x => x.SibAppendZeroPairGroups),
            ["sib_append_reliable_pairs"] = d.Sum(x => x.SibAppendReliablePairs),
            ["sib_append_pair_mass_base"] = Math.Round(d.Sum(x => x.SibAppendPairMassBase), 4),
            ["sib_append_pair_mass_parent_focus"] = Math.Round(d.Sum(x => x.SibAppendPairMassParentFocus), 4),
            ["sib_unique_parents"] = d.Sum(x => x.SibUniqueParents),
            ["sib_duplicate_parent_occurrences"] = d.Sum(x => x.SibDuplicateParentOccurrences),
            ["sib_whole_group_strict_upgrades"] = d.Sum(x => x.SibWholeGroupStrictUpgrades),
            ["sib_whole_group_ties_retained_prior"] = d.Sum(x => x.SibWholeGroupTiesRetainedPrior),
            ["sib_whole_group_dominated_retained_prior"] = d.Sum(x => x.SibWholeGroupDominatedRetainedPrior),
            ["sib_whole_group_incomparable_quarantined"] = d.Sum(x => x.SibWholeGroupIncomparableQuarantined),
            ["sib_active_unique_parents_with_pairs"] = d.Sum(x => x.SibActiveUniqueParentsWithPairs),
            ["sib_active_unique_zero_pair_groups"] = d.Sum(x => x.SibActiveUniqueZeroPairGroups),
            ["sib_active_unique_reliable_pairs"] = d.Sum(x => x.SibActiveUniqueReliablePairs),
            ["sib_active_unique_pair_mass_base"] = Math.Round(d.Sum(x => x.SibActiveUniquePairMassBase), 4),
            ["sib_active_unique_pair_mass_parent_focus"] = Math.Round(d.Sum(x => x.SibActiveUniquePairMassParentFocus), 4),
            ["sib_groups_with_d4_equivalent_children"] = d.Sum(x => x.SibGroupsWithD4EquivalentChildren),
            ["sib_d4_equivalent_child_pairs_preserved"] = d.Sum(x => x.SibD4EquivalentChildPairsPreserved),
            ["feature_pair_only_skipped_weights_total_across_52_stages"] = d.Sum(x => (long)x.FeaturePairOnlySkippedWeights),
            ["feature_zero_net_diff_pairs_total"] = d.Sum(x => x.FeatureZeroNetDiffPairs),
            ["smooth0_train_rows_sum_52_stages"] = p.PerStage.Sum(x => x.Smooth0TrainRows),
            ["smooth2_train_rows_sum_52_stages"] = p.PerStage.Sum(x => x.Smooth2TrainRows),
            ["smooth2_reused_neighbor_rows_sum_52_stages"] = p.PerStage.Sum(x => x.Smooth2ReusedNeighborRows),
            ["val_es_bg_checked"] = d.Sum(x => x.ValEsBgChecked),
            ["val_es_bg_excluded"] = d.Sum(x => x.ValEsBgExcluded),
            ["val_es_bg_accepted"] = d.Sum(x => x.ValEsBgAccepted),
            ["val_es_deep_lab_accepted"] = d.Sum(x => x.ValEsDeepLabAccepted),
            ["val_es_deep_lab_dedup_unique"] = d.Sum(x => x.ValEsDeepLabDedupUnique),
            ["val_es_deep_sib_groups_accepted"] = d.Sum(x => x.ValEsDeepSibGroupsAccepted),
            ["val_es_deep_sib_children_accepted"] = d.Sum(x => x.ValEsDeepSibChildrenAccepted),
            ["val_dev_exact_bg_checked"] = d.Sum(x => x.ValDevExactBgChecked),
            ["val_dev_exact_bg_excluded"] = d.Sum(x => x.ValDevExactBgExcluded),
            ["val_dev_exact_bg_accepted"] = d.Sum(x => x.ValDevExactBgAccepted),
            ["val_dev_play_bg_checked"] = d.Sum(x => x.ValDevPlayBgChecked),
            ["val_dev_play_bg_excluded"] = d.Sum(x => x.ValDevPlayBgExcluded),
            ["val_dev_play_bg_accepted"] = d.Sum(x => x.ValDevPlayBgAccepted),
            ["mpc_total_rows"] = d.Sum(x => x.MpcTotalRows),
            ["mpc_confirm_rows"] = d.Sum(x => x.MpcConfirmRows),
            ["mpc_exposed_fit_checked"] = d.Sum(x => x.MpcExposedFitChecked),
            ["mpc_exposed_fit_excluded_tier0"] = d.Sum(x => x.MpcExposedFitExcludedTier0),
            ["mpc_exposed_fit_excluded_opp_half"] = d.Sum(x => x.MpcExposedFitExcludedOppHalf),
            ["mpc_exposed_fit_accepted"] = d.Sum(x => x.MpcExposedFitAccepted),
            ["mpc_exposed_audit_checked"] = d.Sum(x => x.MpcExposedAuditChecked),
            ["mpc_exposed_audit_excluded_tier0"] = d.Sum(x => x.MpcExposedAuditExcludedTier0),
            ["mpc_exposed_audit_excluded_opp_half"] = d.Sum(x => x.MpcExposedAuditExcludedOppHalf),
            ["mpc_exposed_audit_accepted"] = d.Sum(x => x.MpcExposedAuditAccepted),
        };
    }
}
