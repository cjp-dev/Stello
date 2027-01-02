using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Stello.Engine;
using Stello.Engine.Evaluation;

namespace Stello.Trainer;

/// <summary>
/// Locked offline configuration for the EV-02 restricted training/replay stream pipeline.
/// Explicitly defaults to <c>--max-per-discs 10000000</c> (never the <c>2M</c> CLI default),
/// <c>--smooth 0</c>, <c>--dedup best</c>, whole-group unique <c>.sib</c> parents, <c>sib-as-scalar</c> ON,
/// <c>--preserve-ref-mass off</c>, <c>VAL_EARLY_STOP</c>-only stopping, and <c>pair-focus-norm parent</c>.
/// </summary>
internal sealed record Ev02StreamConfig(
    int MaxPerDiscs = StreamConsumptionReplay.UncappedBgMaxPerDiscs,
    int Smooth = 0,
    bool DedupBest = true,
    bool WholeGroupUniqueParents = true,
    bool SibAsScalar = true,
    bool PreserveRefMass = false,
    int Stages = 60,
    int UnitsPerDisc = 16,
    string PatternSetName = "stello16",
    bool Mobility = true,
    bool Mobility2D = true,
    double BgWeight = 1.0,
    double DefaultLabWeight = 4.0,
    double ExactWeight = 8.0,
    double CloseWeight = 0.5,
    double PairWeight = 1.0,
    double PairMinGap = 1.0,
    double PairFocus = 1.0,
    string PairFocusNorm = "parent",
    double ClipPred = 64.0,
    int MinTrainStagePositions = StreamConsumptionReplay.MinTrainStagePositions,
    int MinValStagePositions = StreamConsumptionReplay.MinValStagePositions,
    IReadOnlyDictionary<string, double>? PrefixWeights = null,
    IReadOnlyDictionary<string, double>? PrefixPairScales = null)
{
    public void Validate()
    {
        if (MaxPerDiscs <= 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                $"EV-02 --max-per-discs must be strictly positive (got {MaxPerDiscs}; default is {StreamConsumptionReplay.UncappedBgMaxPerDiscs}).");
        }

        if (Smooth < 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                $"EV-02 --smooth must be >= 0 (got {Smooth}; default is 0).");
        }

        if (Smooth != 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                $"EV-02 requires --smooth 0 (got {Smooth}); neighbor-stage smoothing is forbidden in EV-02.");
        }

        if (!DedupBest)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                "EV-02 requires --dedup best; disabling deduplication is forbidden in EV-02.");
        }

        if (!WholeGroupUniqueParents)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                "EV-02 requires whole-group unique .sib parents; append-mode duplicate parents are forbidden in active EV-02 fitting.");
        }

        if (Stages is < 1 or > 61)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                $"EV-02 stages must be in [1, 61], got {Stages}.");
        }

        if (UnitsPerDisc is < 1 or > 1024)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                $"EV-02 units-per-disc must be in [1, 1024], got {UnitsPerDisc}.");
        }

        if (PairFocusNorm is not ("parent" or "none"))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                $"EV-02 --pair-focus-norm must be 'parent' or 'none', got '{PairFocusNorm}'.");
        }

        if (BgWeight < 0.0 || DefaultLabWeight < 0.0 || ExactWeight < 0.0 || CloseWeight < 0.0 || PairWeight < 0.0 || PairMinGap < 0.0 || PairFocus <= 0.0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                "EV-02 objective weights and tolerances must be non-negative (pairFocus > 0).");
        }

        if (MinTrainStagePositions < 1 || MinValStagePositions < 1)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.EmptyRequiredCell,
                "EV-02 minimum train/val stage positions must be >= 1.");
        }
    }

    public double ResolveLabWeight(string prefix)
    {
        if (PrefixWeights is not null && PrefixWeights.TryGetValue(prefix, out double explicitW))
        {
            if (explicitW < 0.0)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.AttestationInvalid,
                    $"Negative prefix weight {explicitW} for '{prefix}'.");
            }

            return explicitW;
        }

        return prefix.StartsWith("s2", StringComparison.OrdinalIgnoreCase) ? 8.0 : DefaultLabWeight;
    }

    public double ResolvePairDirScale(string prefix)
    {
        if (PrefixPairScales is not null && PrefixPairScales.TryGetValue(prefix, out double explicitS))
        {
            if (explicitS < 0.0)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.AttestationInvalid,
                    $"Negative pair dirScale {explicitS} for '{prefix}'.");
            }

            return explicitS;
        }

        return 1.0;
    }
}

/// <summary>Materialized scalar training example bound to its exact restricted-stream origin metadata.</summary>
internal sealed record Ev02StreamScalarRow(
    int DirIdx,
    int ShardIdx,
    long OriginalRowIdx,
    int Discs,
    int StageDest,
    int PreDedupRepeatCount,
    int TransformSym,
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

/// <summary>Materialized whole-group unique sibling parent bound to exact child squares, reliable pairs, and mass invariants.</summary>
internal sealed record Ev02StreamParentGroup(
    int DirIdx,
    int ShardIdx,
    long OriginalGroupIdx,
    int ChildDiscs,
    int StageDest,
    int GroupTransformSym,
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
    bool[] ReliablePairMask,
    TrainCommand.SiblingPair[] LocalPairs);

/// <summary>Materialized early-stopping validation row sourced strictly from <see cref="FamilyRole.ValEarlyStop"/>.</summary>
internal sealed record Ev02ValEarlyStopRow(
    int DirIdx,
    int ShardIdx,
    long OriginalRowIdx,
    int Discs,
    int StageDest,
    ulong Own,
    ulong Opponent,
    short ScoreCenti,
    float ScoreDiscs,
    LabeledKind Kind,
    byte AchievedDepth);

/// <summary>Immutable EV-02 restricted stream snapshot with full accounting and pre-shuffle cryptographic digest.</summary>
internal sealed record Ev02StageStream(
    Ev02StreamConfig Config,
    string TrainAttestationId,
    string ValAttestationId,
    string ManifestSha256Hex,
    string TrainExclusionDigestSha256Hex,
    string ValExclusionDigestSha256Hex,
    string TrainReaderPreShuffleViewSha256,
    string ValReaderPreShuffleViewSha256,
    string PreShuffleConsumptionSha256,
    IReadOnlyList<Ev02StreamScalarRow> Scalars,
    IReadOnlyList<Ev02StreamParentGroup> ParentGroups,
    IReadOnlyList<Ev02ValEarlyStopRow> ValEarlyStopRows,
    StreamConsumptionReplay.FeatureGateSummary FeatureGate,
    long PreDedupScalarRows,
    long UniqueScalarSurvivors,
    long DedupDroppedRows,
    long BgSurvivors,
    long DeepLabSurvivors,
    long SibAsScalarSurvivors,
    long SibAsScalarOverlapsWithBgOrLab,
    long SibAsScalarUpgrades,
    long ZeroUpdateScalarRows,
    long TotalParentGroupsRead,
    long DuplicateParentOccurrences,
    long WholeGroupStrictUpgrades,
    long WholeGroupTiesRetainedPrior,
    long WholeGroupDominatedRetainedPrior,
    long WholeGroupIncomparableQuarantined,
    long ActiveUniqueParentsTotal,
    long ActiveUniqueParentsWithPairs,
    long ActiveUniqueZeroPairGroups,
    long TotalCandidatePairs,
    long SkippedTiePairs,
    long TotalReliablePairs,
    double TotalPairMass,
    long PairOnlySkippedWeights,
    long ZeroNetDiffPairs,
    long CapDisplacedRows);

/// <summary>
/// Offline EV-02 stream loader wired strictly through <see cref="RestrictedStreamReader"/>.
/// Never weakens or bypasses blind exclusions; rejects non-<c>VAL_EARLY_STOP</c> stopping views,
/// protected roles, implicit directories, cap/smooth/dedup violations, and any pair-math discrepancy.
/// </summary>
internal static class Ev02StreamLoader
{
    public static Ev02StageStream LoadStageRestricted(
        string trainRootDir,
        RestrictedStreamAttestation? trainAttestation,
        IBlindExclusionService? trainExclusions,
        string valRootDir,
        RestrictedStreamAttestation? valAttestation,
        IBlindExclusionService? valExclusions,
        FamilyPartitionManifest? manifest,
        Ev02StreamConfig? config = null,
        MpcExposedPartition? unusedMpcGuard = null)
    {
        Ev02StreamConfig cfg = config ?? new Ev02StreamConfig();
        cfg.Validate();

        if (trainAttestation is null)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.MixedOrImplicitReaderRejected,
                "EV-02 train stream requires an explicit custodian RestrictedStreamAttestation.");
        }

        if (valAttestation is null)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.MixedOrImplicitReaderRejected,
                "EV-02 VAL_EARLY_STOP stream requires an explicit custodian RestrictedStreamAttestation.");
        }

        if (trainAttestation.Purpose != RestrictedStreamPurpose.TrainFitOrAcquisition)
        {
            throw new StreamContractViolationException(
                RestrictedReaderPolicy.IsProtectedRole(RestrictedReaderPolicy.AllowedRoleFor(trainAttestation.Purpose))
                    ? StreamFaultCode.ProtectedRoleRequested
                    : StreamFaultCode.WrongRole,
                $"EV-02 train stream requires Purpose=TrainFitOrAcquisition (TRAIN_CORE), got {trainAttestation.Purpose}.");
        }

        if (valAttestation.Purpose != RestrictedStreamPurpose.EarlyStopping)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.WrongRole,
                $"EV-02 stopping stream strictly requires Purpose=EarlyStopping (VAL_EARLY_STOP only), got {valAttestation.Purpose}.");
        }

        if (unusedMpcGuard is not null)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.DisjointPartitionViolation,
                "MPC partition is forbidden in EV-02 training/early-stopping streams.");
        }

        if (trainExclusions is null || !trainExclusions.IsActive || trainAttestation.DisableExclusionsRequested)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ExclusionsDisabledOrMissing,
                "EV-02 train stream requires an active IBlindExclusionService; disabling exclusions is forbidden.");
        }

        if (valExclusions is null || !valExclusions.IsActive || valAttestation.DisableExclusionsRequested)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ExclusionsDisabledOrMissing,
                "EV-02 VAL_EARLY_STOP stream requires an active IBlindExclusionService; disabling exclusions is forbidden.");
        }

        // Read both streams strictly through the fail-closed RestrictedStreamReader.
        RestrictedStreamReadResult trainRead = RestrictedStreamReader.Read(
            trainRootDir, trainAttestation, manifest, trainExclusions);
        RestrictedStreamReadResult valRead = RestrictedStreamReader.Read(
            valRootDir, valAttestation, manifest, valExclusions);

        byte[] stageOf = EvalWeights.EvenStages(cfg.Stages);
        PatternSet patternSet = PatternSet.ByName(cfg.PatternSetName);
        var folded = new FoldedIndex(patternSet);

        // Apply explicit per-disc cap (default 10,000,000) via independent index selection!
        long capDisplaced = 0;
        var selectedBinRows = new List<AcceptedBinRow>(trainRead.BinRows.Count);
        foreach (var grp in trainRead.BinRows.GroupBy(r => r.ShardIndex).OrderBy(g => g.Key))
        {
            ExpectedShardSpec spec = trainAttestation.ExpectedShards[grp.Key];
            var rowsInShard = grp.OrderBy(r => r.OriginalRowIndex).ToList();
            long[] keep = StreamConsumptionReplay.SelectOriginalIndicesSingleFile(rowsInShard.Count, cfg.MaxPerDiscs);
            capDisplaced += rowsInShard.Count - keep.Length;
            for (int k = 0; k < keep.Length; k++)
            {
                selectedBinRows.Add(rowsInShard[(int)keep[k]]);
            }

            _ = spec;
        }

        var selectedLabRows = new List<AcceptedLabRow>(trainRead.LabRows.Count);
        foreach (var grp in trainRead.LabRows.GroupBy(r => r.ShardIndex).OrderBy(g => g.Key))
        {
            var rowsInShard = grp.OrderBy(r => r.OriginalRowIndex).ToList();
            long[] keep = StreamConsumptionReplay.SelectOriginalIndicesSingleFile(rowsInShard.Count, cfg.MaxPerDiscs);
            capDisplaced += rowsInShard.Count - keep.Length;
            for (int k = 0; k < keep.Length; k++)
            {
                selectedLabRows.Add(rowsInShard[(int)keep[k]]);
            }
        }

        // Build ordered scalar candidates + track pre-dedup repeat counts and sib-as-scalar overlap.
        var scalarCandidates = new List<StreamConsumptionReplay.ReplayScalarCandidate>(
            selectedBinRows.Count + selectedLabRows.Count + (cfg.SibAsScalar ? trainRead.SibGroups.Sum(g => g.Group.Children.Length) : 0));
        var preDedupCounts = new Dictionary<BoardKey, int>();
        var bgOrLabBoards = new Dictionary<BoardKey, (byte Priority, byte Depth, float Weight)>();

        static void BumpCount(Dictionary<BoardKey, int> map, BoardKey k) =>
            map[k] = map.GetValueOrDefault(k) + 1;

        static void TrackBgOrLab(Dictionary<BoardKey, (byte Priority, byte Depth, float Weight)> map, BoardKey k, byte p, byte d, float w)
        {
            if (!map.TryGetValue(k, out var cur) || StreamConsumptionReplay.IsStrictlyBetterScalar(p, d, w, cur.Priority, cur.Depth, cur.Weight))
            {
                map[k] = (p, d, w);
            }
        }

        foreach (AcceptedBinRow b in selectedBinRows)
        {
            ExpectedShardSpec spec = trainAttestation.ExpectedShards[b.ShardIndex];
            float effW = TrainCommand.ApplyCloseWeight((float)cfg.BgWeight, b.Sample.Score, cfg.CloseWeight);
            BoardKey bk = BoardKey.Of(b.Sample.Own, b.Sample.Opponent);
            BumpCount(preDedupCounts, bk);
            TrackBgOrLab(bgOrLabBoards, bk, StreamConsumptionReplay.ScalarKindPriority(LabeledKind.GameEnd), 0, effW);

            scalarCandidates.Add(new StreamConsumptionReplay.ReplayScalarCandidate(
                DirIdx: -1,
                ShardIdx: b.ShardIndex,
                OriginalRowIdx: b.OriginalRowIndex,
                Discs: spec.Discs,
                Origin: ScalarOriginKind.Background,
                SourceTag: $"bg:{spec.Prefix}",
                Own: b.Sample.Own,
                Opponent: b.Sample.Opponent,
                ScoreCenti: (short)(b.Sample.Score * 100),
                ScoreDiscs: b.Sample.Score,
                EffectiveWeight: effW,
                RefMassContribution: cfg.BgWeight,
                Kind: LabeledKind.GameEnd,
                AchievedDepth: 0,
                UncertaintyCenti: 0,
                TeacherConfigHash: b.Prov.TeacherConfigHash));
        }

        foreach (AcceptedLabRow l in selectedLabRows)
        {
            ExpectedShardSpec spec = trainAttestation.ExpectedShards[l.ShardIndex];
            double dirW = cfg.ResolveLabWeight(spec.Prefix);
            float baseW = l.Sample.Kind == LabeledKind.ExactEndgame ? (float)cfg.ExactWeight : (float)dirW;
            float sc = (float)l.Sample.ScoreDiscs;
            float effW = TrainCommand.ApplyCloseWeight(baseW, sc, cfg.CloseWeight);
            BoardKey bk = BoardKey.Of(l.Sample.Own, l.Sample.Opponent);
            BumpCount(preDedupCounts, bk);
            TrackBgOrLab(bgOrLabBoards, bk, StreamConsumptionReplay.ScalarKindPriority(l.Sample.Kind), l.Prov.AchievedDepth, effW);

            scalarCandidates.Add(new StreamConsumptionReplay.ReplayScalarCandidate(
                DirIdx: l.ShardIndex,
                ShardIdx: l.ShardIndex,
                OriginalRowIdx: l.OriginalRowIndex,
                Discs: spec.Discs,
                Origin: ScalarOriginKind.DeepLab,
                SourceTag: $"lab:{spec.Prefix}",
                Own: l.Sample.Own,
                Opponent: l.Sample.Opponent,
                ScoreCenti: l.Sample.ScoreCenti,
                ScoreDiscs: sc,
                EffectiveWeight: effW,
                RefMassContribution: dirW,
                Kind: l.Sample.Kind,
                AchievedDepth: l.Prov.AchievedDepth,
                UncertaintyCenti: l.Sample.UncertaintyCenti,
                TeacherConfigHash: l.Prov.TeacherConfigHash));
        }

        long sibOverlapBgOrLab = 0;
        long sibUpgrades = 0;
        if (cfg.SibAsScalar)
        {
            foreach (AcceptedSibGroup sg in trainRead.SibGroups)
            {
                ExpectedShardSpec spec = trainAttestation.ExpectedShards[sg.ShardIndex];
                double dirW = cfg.ResolveLabWeight(spec.Prefix);
                for (int ci = 0; ci < sg.Group.Children.Length; ci++)
                {
                    LabeledSample c = sg.Group.Children[ci];
                    ProvenanceRecord cp = sg.Provs[ci];
                    float baseW = c.Kind == LabeledKind.ExactEndgame ? (float)cfg.ExactWeight : (float)dirW;
                    float sc = (float)c.ScoreDiscs;
                    float effW = TrainCommand.ApplyCloseWeight(baseW, sc, cfg.CloseWeight);
                    BoardKey bk = BoardKey.Of(c.Own, c.Opponent);
                    BumpCount(preDedupCounts, bk);
                    if (bgOrLabBoards.TryGetValue(bk, out var prev))
                    {
                        sibOverlapBgOrLab++;
                        if (StreamConsumptionReplay.IsStrictlyBetterScalar(
                                StreamConsumptionReplay.ScalarKindPriority(c.Kind), cp.AchievedDepth, effW,
                                prev.Priority, prev.Depth, prev.Weight))
                        {
                            sibUpgrades++;
                        }
                    }

                    scalarCandidates.Add(new StreamConsumptionReplay.ReplayScalarCandidate(
                        DirIdx: sg.ShardIndex,
                        ShardIdx: sg.ShardIndex,
                        OriginalRowIdx: sg.OriginalGroupIndex * 64L + ci,
                        Discs: spec.Discs,
                        Origin: ScalarOriginKind.SiblingAsScalar,
                        SourceTag: $"sib:{spec.Prefix}",
                        Own: c.Own,
                        Opponent: c.Opponent,
                        ScoreCenti: c.ScoreCenti,
                        ScoreDiscs: sc,
                        EffectiveWeight: effW,
                        RefMassContribution: dirW,
                        Kind: c.Kind,
                        AchievedDepth: cp.AchievedDepth,
                        UncertaintyCenti: c.UncertaintyCenti,
                        TeacherConfigHash: cp.TeacherConfigHash));
                }
            }
        }

        // Exact replay of scalar --dedup best & exact union consistency.
        var sharedExactUnion = new Dictionary<BoardKey, short>();
        StreamConsumptionReplay.ScalarReplayResult scalarReplay = StreamConsumptionReplay.ReplayScalarStream(
            scalarCandidates, dedupBest: cfg.DedupBest, preserveRefMass: cfg.PreserveRefMass, sharedExactUnion);

        var materializedScalars = new List<Ev02StreamScalarRow>(scalarReplay.Rows.Count);
        long zeroUpdateScalars = 0;
        for (int i = 0; i < scalarReplay.Rows.Count; i++)
        {
            var r = scalarReplay.Rows[i];
            int repeatCount = preDedupCounts[BoardKey.Of(r.Own, r.Opponent)];
            if (r.FinalWeight <= 0.0f)
            {
                zeroUpdateScalars++;
            }

            materializedScalars.Add(new Ev02StreamScalarRow(
                DirIdx: r.DirIdx,
                ShardIdx: r.ShardIdx,
                OriginalRowIdx: r.OriginalRowIdx,
                Discs: r.Discs,
                StageDest: stageOf[r.Discs],
                PreDedupRepeatCount: repeatCount,
                TransformSym: 0,
                Origin: r.Origin,
                SourceTag: r.SourceTag,
                Own: r.Own,
                Opponent: r.Opponent,
                ScoreCenti: r.ScoreCenti,
                ScoreDiscs: r.ScoreDiscs,
                RawEffectiveWeight: r.RawEffectiveWeight,
                FinalWeight: r.FinalWeight,
                Kind: r.Kind,
                AchievedDepth: r.AchievedDepth,
                UncertaintyCenti: r.UncertaintyCenti,
                TeacherConfigHash: r.TeacherConfigHash));
        }

        // Build whole-group unique parent normalization from accepted .sib groups.
        var parentInputs = new List<StreamConsumptionReplay.ParentGroupInput>(trainRead.SibGroups.Count);
        for (int gi = 0; gi < trainRead.SibGroups.Count; gi++)
        {
            AcceptedSibGroup sg = trainRead.SibGroups[gi];
            ExpectedShardSpec spec = trainAttestation.ExpectedShards[sg.ShardIndex];
            byte[] childSquares = sg.Provs.Select(p => p.ChildSquare).ToArray();
            parentInputs.Add(new StreamConsumptionReplay.ParentGroupInput(
                DirIdx: sg.ShardIndex,
                ShardIdx: sg.ShardIndex,
                OriginalGroupIdx: sg.OriginalGroupIndex,
                ChildDiscs: sg.Group.ChildDiscs,
                ParentOwn: sg.ParentOwn,
                ParentOpp: sg.ParentOpp,
                ChildSquares: childSquares,
                Children: sg.Group.Children,
                Provs: sg.Provs,
                DirScale: cfg.ResolvePairDirScale(spec.Prefix)));
        }

        StreamConsumptionReplay.ParentNormalizationResult parentNorm = StreamConsumptionReplay.ReplayParentNormalization(
            parentInputs,
            cfg.PairWeight,
            cfg.PairMinGap,
            cfg.PairFocus,
            cfg.PairFocusNorm,
            allowLockedSameDepthTeacherContrast: false,
            sharedExactUnionByBoard: sharedExactUnion);

        // Select whole-group unique parents and independently re-verify every reliable pair contract invariant.
        IReadOnlyList<StreamConsumptionReplay.MaterializedParentGroup> activeGroups = parentNorm.ActiveGroups;
        var materializedParents = new List<Ev02StreamParentGroup>(activeGroups.Count);
        long totalCandPairs = 0;
        long totalSkippedTies = 0;
        long totalReliablePairs = 0;
        double totalPairMass = 0.0;

        for (int i = 0; i < activeGroups.Count; i++)
        {
            var ag = activeGroups[i];
            int n = ag.Children.Length;
            int totalPossible = n * (n - 1) / 2;
            var reliableMask = new bool[totalPossible];
            var localPairs = new TrainCommand.SiblingPair[ag.Pairs.Length];

            // Re-assert parent ranking by -y and strict gap > max(pairMinGap, (uncA+uncB)/100).
            double bestParentScore = double.NegativeInfinity;
            for (int c = 0; c < n; c++)
            {
                double ps = -ag.Children[c].ScoreDiscs;
                if (ps > bestParentScore) bestParentScore = ps;
            }

            double expectedBaseLambda = n >= 2 ? cfg.PairWeight * ag.DirScale / Math.Max(1, n - 1) : 0.0;
            if (Math.Abs(ag.BaseLambda - expectedBaseLambda) > 1e-12)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.InvalidSiblingGroup,
                    $"Base lambda mismatch on parent group #{i}: got {ag.BaseLambda}, expected {expectedBaseLambda}.");
            }

            int pairIdx = 0;
            int maskIdx = 0;
            double sumLambda = 0.0;
            for (int a = 0; a < n; a++)
            {
                for (int b = a + 1; b < n; b++, maskIdx++)
                {
                    double gap = Math.Abs(ag.Children[a].ScoreDiscs - ag.Children[b].ScoreDiscs);
                    double minGap = Math.Max(cfg.PairMinGap, (ag.Children[a].UncertaintyCenti + ag.Children[b].UncertaintyCenti) / 100.0);
                    bool shouldKeep = gap > minGap && cfg.PairWeight > 0.0 && ag.DirScale > 0.0;
                    reliableMask[maskIdx] = shouldKeep;
                    if (shouldKeep)
                    {
                        if (pairIdx >= ag.Pairs.Length)
                        {
                            throw new StreamContractViolationException(
                                StreamFaultCode.InvalidSiblingGroup,
                                $"Reliable pair count mismatch on parent group #{i}.");
                        }

                        var rawP = ag.Pairs[pairIdx];
                        int locA = rawP.ChildA - ag.ChildBaseIndex;
                        int locB = rawP.ChildB - ag.ChildBaseIndex;
                        float expectedDiff = (float)(ag.Children[a].ScoreDiscs - ag.Children[b].ScoreDiscs);
                        if (locA != a || locB != b || BitConverter.SingleToInt32Bits(rawP.DiffTarget) != BitConverter.SingleToInt32Bits(expectedDiff))
                        {
                            throw new StreamContractViolationException(
                                StreamFaultCode.InvalidSiblingGroup,
                                $"Pair target/index mismatch on parent group #{i} pair ({a},{b}).");
                        }

                        localPairs[pairIdx] = new TrainCommand.SiblingPair(locA, locB, expectedDiff, rawP.Lambda);
                        sumLambda += rawP.Lambda;
                        pairIdx++;
                    }
                }
            }

            if (pairIdx != ag.Pairs.Length)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.InvalidSiblingGroup,
                    $"Reliable pair mask count ({pairIdx}) != materialized pairs ({ag.Pairs.Length}) on group #{i}.");
            }

            if (cfg.PairFocusNorm == "parent" && localPairs.Length > 0)
            {
                double expectedGroupMass = localPairs.Length * expectedBaseLambda;
                if (Math.Abs(sumLambda - expectedGroupMass) > 1e-4 * Math.Max(1.0, expectedGroupMass))
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.InvalidSiblingGroup,
                        $"Parent-mode retained-count mass mismatch on group #{i}: got {sumLambda}, expected {expectedGroupMass}.");
                }
            }

            totalCandPairs += totalPossible;
            totalSkippedTies += ag.SkippedTiePairs;
            totalReliablePairs += localPairs.Length;
            totalPairMass += sumLambda;

            materializedParents.Add(new Ev02StreamParentGroup(
                DirIdx: ag.DirIdx,
                ShardIdx: ag.ShardIdx,
                OriginalGroupIdx: ag.OriginalGroupIdx,
                ChildDiscs: ag.ChildDiscs,
                StageDest: stageOf[ag.ChildDiscs],
                GroupTransformSym: 0,
                ParentOwn: ag.ParentOwn,
                ParentOpp: ag.ParentOpp,
                ParentKey: ag.ParentKey,
                ChildSquares: ag.ChildSquares,
                Children: ag.Children,
                ChildAchievedDepths: ag.ChildAchievedDepths,
                TeacherConfigHash: ag.TeacherConfigHash,
                DirScale: ag.DirScale,
                TotalCandidatePairs: totalPossible,
                SkippedTiePairs: ag.SkippedTiePairs,
                RetainedReliablePairs: localPairs.Length,
                FocusedPairs: ag.FocusedPairs,
                BaseLambda: expectedBaseLambda,
                PairMass: sumLambda,
                IsZeroPairGroup: localPairs.Length == 0,
                ReliablePairMask: reliableMask,
                LocalPairs: localPairs));
        }

        // Materialize VAL_EARLY_STOP-only rows (strictly no bg fallback or neighbor fill!).
        var valRows = new List<Ev02ValEarlyStopRow>(valRead.BinRows.Count + valRead.LabRows.Count);
        foreach (AcceptedBinRow vb in valRead.BinRows)
        {
            ExpectedShardSpec spec = valAttestation.ExpectedShards[vb.ShardIndex];
            valRows.Add(new Ev02ValEarlyStopRow(
                DirIdx: -1,
                ShardIdx: vb.ShardIndex,
                OriginalRowIdx: vb.OriginalRowIndex,
                Discs: spec.Discs,
                StageDest: stageOf[spec.Discs],
                Own: vb.Sample.Own,
                Opponent: vb.Sample.Opponent,
                ScoreCenti: (short)(vb.Sample.Score * 100),
                ScoreDiscs: vb.Sample.Score,
                Kind: LabeledKind.GameEnd,
                AchievedDepth: 0));
        }

        foreach (AcceptedLabRow vl in valRead.LabRows)
        {
            ExpectedShardSpec spec = valAttestation.ExpectedShards[vl.ShardIndex];
            valRows.Add(new Ev02ValEarlyStopRow(
                DirIdx: vl.ShardIndex,
                ShardIdx: vl.ShardIndex,
                OriginalRowIdx: vl.OriginalRowIndex,
                Discs: spec.Discs,
                StageDest: stageOf[spec.Discs],
                Own: vl.Sample.Own,
                Opponent: vl.Sample.Opponent,
                ScoreCenti: vl.Sample.ScoreCenti,
                ScoreDiscs: (float)vl.Sample.ScoreDiscs,
                Kind: vl.Sample.Kind,
                AchievedDepth: vl.Prov.AchievedDepth));
        }

        if (materializedScalars.Count < cfg.MinTrainStagePositions)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.EmptyRequiredCell,
                $"EV-02 train stream has {materializedScalars.Count} accepted scalar rows (< required {cfg.MinTrainStagePositions}); neighbor fill is forbidden.");
        }

        if (valRows.Count < cfg.MinValStagePositions)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.EmptyRequiredCell,
                $"EV-02 VAL_EARLY_STOP stream has {valRows.Count} accepted rows (< required {cfg.MinValStagePositions}); bg fallback/neighbor fill is forbidden.");
        }

        // Exact optimizer-facing feature-gate & pair-only skipped weight accounting.
        var scalarBoards = materializedScalars.Select(s => (s.Own, s.Opponent)).ToList();
        var pairGroupsForGate = materializedParents.Select(p => (p.Children, p.LocalPairs, 0)).ToList();
        StreamConsumptionReplay.FeatureGateSummary featGate = StreamConsumptionReplay.ComputeFeatureAppearAndPairGate(
            folded, cfg.Mobility, cfg.Mobility2D, scalarBoards, pairGroupsForGate, out _, out _);

        string preShuffleSha = ComputePreShuffleConsumptionSha256(
            cfg,
            trainRead,
            valRead,
            materializedScalars,
            materializedParents,
            valRows,
            featGate,
            zeroUpdateScalars,
            parentNorm.ActiveUniqueZeroPairGroups);

        return new Ev02StageStream(
            Config: cfg,
            TrainAttestationId: trainRead.AttestationId,
            ValAttestationId: valRead.AttestationId,
            ManifestSha256Hex: trainRead.ManifestSha256Hex,
            TrainExclusionDigestSha256Hex: trainRead.ExclusionDigestSha256Hex,
            ValExclusionDigestSha256Hex: valRead.ExclusionDigestSha256Hex,
            TrainReaderPreShuffleViewSha256: trainRead.PreShuffleViewSha256Hex,
            ValReaderPreShuffleViewSha256: valRead.PreShuffleViewSha256Hex,
            PreShuffleConsumptionSha256: preShuffleSha,
            Scalars: materializedScalars,
            ParentGroups: materializedParents,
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
            ActiveUniqueParentsTotal: materializedParents.Count,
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

    private static string ComputePreShuffleConsumptionSha256(
        Ev02StreamConfig cfg,
        RestrictedStreamReadResult trainRead,
        RestrictedStreamReadResult valRead,
        IReadOnlyList<Ev02StreamScalarRow> scalars,
        IReadOnlyList<Ev02StreamParentGroup> parents,
        IReadOnlyList<Ev02ValEarlyStopRow> valRows,
        StreamConsumptionReplay.FeatureGateSummary featGate,
        long zeroUpdateScalars,
        long zeroPairGroups)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        string header =
            $"EV02_PRE_SHUFFLE_V1|set={cfg.PatternSetName}|stages={cfg.Stages}|u={cfg.UnitsPerDisc}|mob={cfg.Mobility}|mob2d={cfg.Mobility2D}" +
            $"|max={cfg.MaxPerDiscs}|smooth={cfg.Smooth}|dedup={cfg.DedupBest}|wg={cfg.WholeGroupUniqueParents}|sas={cfg.SibAsScalar}" +
            $"|refMass={cfg.PreserveRefMass}|pw={cfg.PairWeight:R}|pmg={cfg.PairMinGap:R}|pf={cfg.PairFocus:R}|pfn={cfg.PairFocusNorm}" +
            $"|man={trainRead.ManifestSha256Hex}|texcl={trainRead.ExclusionDigestSha256Hex}|vexcl={valRead.ExclusionDigestSha256Hex}" +
            $"|feat={featGate.FeatureSupportSha256}|zeroS={zeroUpdateScalars}|zeroP={zeroPairGroups}|poSkip={featGate.PairOnlySkippedWeights}\n";
        hash.AppendData(Encoding.UTF8.GetBytes(header));

        Span<byte> buf = stackalloc byte[80];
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
            buf[46] = (byte)s.TransformSym;
            buf[47] = (byte)s.Origin;
            buf[48] = (byte)s.Kind;
            buf[49] = s.AchievedDepth;
            hash.AppendData(buf[..50]);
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
            BinaryPrimitives.WriteInt32LittleEndian(buf[16..], g.StageDest);
            buf[20] = (byte)g.GroupTransformSym;
            BinaryPrimitives.WriteUInt64LittleEndian(buf[21..], g.ParentOwn);
            BinaryPrimitives.WriteUInt64LittleEndian(buf[29..], g.ParentOpp);
            BinaryPrimitives.WriteInt32LittleEndian(buf[37..], g.Children.Length);
            BinaryPrimitives.WriteInt32LittleEndian(buf[41..], g.ReliablePairMask.Length);
            BinaryPrimitives.WriteInt32LittleEndian(buf[45..], g.LocalPairs.Length);
            hash.AppendData(buf[..49]);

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
            BinaryPrimitives.WriteInt32LittleEndian(buf[16..], v.StageDest);
            BinaryPrimitives.WriteUInt64LittleEndian(buf[20..], v.Own);
            BinaryPrimitives.WriteUInt64LittleEndian(buf[28..], v.Opponent);
            BinaryPrimitives.WriteInt16LittleEndian(buf[36..], v.ScoreCenti);
            buf[38] = (byte)v.Kind;
            buf[39] = v.AchievedDepth;
            hash.AppendData(buf[..40]);
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }
}

/// <summary>
/// Per-update streaming SHA-256 consumption hash chain. Records ordered IDs, targets, weights,
/// stage destinations, repeat counts, transforms, parent boundaries, child squares, reliable pair masks/lambdas,
/// and exact zero-update / pair-only row counts across every optimizer step, and serializes/restores identically
/// across interrupted restarts.
/// </summary>
internal sealed class Ev02PerUpdateConsumptionTracker
{
    public const int ScalarStepRecordBytes = 45;
    public const int GroupStepHeaderBytes = 52;
    public const int PairStepRecordBytes = 24;
    private const int StreamBufferBytes = 65_536;

    private byte[] _chainState;

    public Ev02PerUpdateConsumptionTracker(string preShuffleSha256Hex, ulong seed)
    {
        _chainState = SHA256.HashData(Encoding.UTF8.GetBytes($"EV02_PER_UPDATE_V1|{preShuffleSha256Hex}|{seed:x16}"));
    }

    public long TotalSteps { get; private set; }
    public long TotalScalarConsumptions { get; private set; }
    public long ZeroUpdateScalarConsumptions { get; private set; }
    public long TotalParentGroupConsumptions { get; private set; }
    public long ZeroPairGroupConsumptions { get; private set; }
    public long TotalReliablePairConsumptions { get; private set; }
    public long ZeroUpdatePairConsumptions { get; private set; }
    public long PairOnlyWeightTouchCount { get; private set; }

    public string CurrentDigestSha256 => Convert.ToHexString(_chainState);

    public static void WriteScalarStepRecord(
        Span<byte> dst,
        int dirIdx,
        int shardIdx,
        long originalRowIdx,
        int stageDest,
        int transformSym,
        int repeatCountInStep,
        double targetDiscs,
        double weight,
        bool contributedUpdate)
    {
        BinaryPrimitives.WriteInt32LittleEndian(dst[0..], dirIdx);
        BinaryPrimitives.WriteInt32LittleEndian(dst[4..], shardIdx);
        BinaryPrimitives.WriteInt64LittleEndian(dst[8..], originalRowIdx);
        BinaryPrimitives.WriteInt32LittleEndian(dst[16..], stageDest);
        BinaryPrimitives.WriteInt32LittleEndian(dst[20..], transformSym);
        BinaryPrimitives.WriteInt32LittleEndian(dst[24..], repeatCountInStep);
        BinaryPrimitives.WriteInt64LittleEndian(dst[28..], BitConverter.DoubleToInt64Bits(targetDiscs));
        BinaryPrimitives.WriteInt64LittleEndian(dst[36..], BitConverter.DoubleToInt64Bits(weight));
        dst[44] = contributedUpdate ? (byte)1 : (byte)0;
    }

    public static void WriteGroupStepHeader(
        Span<byte> dst,
        int dirIdx,
        int shardIdx,
        long originalGroupIdx,
        int stageDest,
        int groupTransformSym,
        ulong parentOwn,
        ulong parentOpp,
        int childSquaresLength,
        int pairsLength,
        int nonZeroDiffPairsInGroup)
    {
        BinaryPrimitives.WriteInt32LittleEndian(dst[0..], dirIdx);
        BinaryPrimitives.WriteInt32LittleEndian(dst[4..], shardIdx);
        BinaryPrimitives.WriteInt64LittleEndian(dst[8..], originalGroupIdx);
        BinaryPrimitives.WriteInt32LittleEndian(dst[16..], stageDest);
        BinaryPrimitives.WriteInt32LittleEndian(dst[20..], groupTransformSym);
        BinaryPrimitives.WriteUInt64LittleEndian(dst[24..], parentOwn);
        BinaryPrimitives.WriteUInt64LittleEndian(dst[32..], parentOpp);
        BinaryPrimitives.WriteInt32LittleEndian(dst[40..], childSquaresLength);
        BinaryPrimitives.WriteInt32LittleEndian(dst[44..], pairsLength);
        BinaryPrimitives.WriteInt32LittleEndian(dst[48..], nonZeroDiffPairsInGroup);
    }

    public static void WritePairStepRecord(
        Span<byte> dst,
        int localA,
        int localB,
        double diffTarget,
        double lambda)
    {
        BinaryPrimitives.WriteInt32LittleEndian(dst[0..], localA);
        BinaryPrimitives.WriteInt32LittleEndian(dst[4..], localB);
        BinaryPrimitives.WriteInt64LittleEndian(dst[8..], BitConverter.DoubleToInt64Bits(diffTarget));
        BinaryPrimitives.WriteInt64LittleEndian(dst[16..], BitConverter.DoubleToInt64Bits(lambda));
    }

    /// <summary>
    /// Begins streaming a step's exact SHA-256 consumption hash (bit-identical to <see cref="RecordStep"/>).
    /// Caller owns disposal of the returned <see cref="IncrementalHash"/> and must finalize via <see cref="FinishStepHash"/>.
    /// </summary>
    public IncrementalHash BeginStepHash(
        long stepIndex,
        int epoch,
        double learningRate,
        int scalarCount,
        int groupCount)
    {
        var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(_chainState);

        Span<byte> hdr = stackalloc byte[28];
        BinaryPrimitives.WriteInt64LittleEndian(hdr[0..], stepIndex);
        BinaryPrimitives.WriteInt32LittleEndian(hdr[8..], epoch);
        BinaryPrimitives.WriteInt64LittleEndian(hdr[12..], BitConverter.DoubleToInt64Bits(learningRate));
        BinaryPrimitives.WriteInt32LittleEndian(hdr[20..], scalarCount);
        BinaryPrimitives.WriteInt32LittleEndian(hdr[24..], groupCount);
        hash.AppendData(hdr);
        return hash;
    }

    /// <summary>Finalizes a streamed step hash started by <see cref="BeginStepHash"/> and updates all 8 counters.</summary>
    public void FinishStepHash(
        IncrementalHash hash,
        int scalarCount,
        int groupCount,
        long zeroUpdateScalarsInStep,
        long zeroPairGroupsInStep,
        long reliablePairsInStep,
        long zeroUpdatePairsInStep,
        long pairOnlyTouchesInStep)
    {
        _chainState = hash.GetHashAndReset();

        TotalSteps++;
        TotalScalarConsumptions += scalarCount;
        ZeroUpdateScalarConsumptions += zeroUpdateScalarsInStep;
        TotalParentGroupConsumptions += groupCount;
        ZeroPairGroupConsumptions += zeroPairGroupsInStep;
        TotalReliablePairConsumptions += reliablePairsInStep;
        ZeroUpdatePairConsumptions += zeroUpdatePairsInStep;
        PairOnlyWeightTouchCount += pairOnlyTouchesInStep;
    }

    public void RecordStep(
        long stepIndex,
        int epoch,
        double learningRate,
        ReadOnlySpan<Ev02ScalarStepEntry> scalars,
        ReadOnlySpan<Ev02GroupStepEntry> groups,
        long zeroUpdateScalarsInStep,
        long zeroPairGroupsInStep,
        long zeroUpdatePairsInStep,
        long pairOnlyTouchesInStep)
    {
        using IncrementalHash hash = BeginStepHash(stepIndex, epoch, learningRate, scalars.Length, groups.Length);

        byte[] buf = new byte[StreamBufferBytes];
        int pos = 0;

        for (int i = 0; i < scalars.Length; i++)
        {
            if (pos + ScalarStepRecordBytes > buf.Length)
            {
                hash.AppendData(buf.AsSpan(0, pos));
                pos = 0;
            }

            ref readonly Ev02ScalarStepEntry s = ref scalars[i];
            WriteScalarStepRecord(
                buf.AsSpan(pos, ScalarStepRecordBytes),
                s.DirIdx, s.ShardIdx, s.OriginalRowIdx, s.StageDest,
                s.TransformSym, s.RepeatCountInStep, s.TargetDiscs, s.Weight, s.ContributedUpdate);
            pos += ScalarStepRecordBytes;
        }

        long reliablePairs = 0;
        for (int i = 0; i < groups.Length; i++)
        {
            ref readonly Ev02GroupStepEntry g = ref groups[i];
            int grpHeaderAndSquares = GroupStepHeaderBytes + g.ChildSquares.Length;
            if (pos + grpHeaderAndSquares > buf.Length)
            {
                if (pos > 0)
                {
                    hash.AppendData(buf.AsSpan(0, pos));
                    pos = 0;
                }

                if (grpHeaderAndSquares > buf.Length)
                {
                    buf = new byte[Math.Max(buf.Length * 2, grpHeaderAndSquares)];
                }
            }

            WriteGroupStepHeader(
                buf.AsSpan(pos, GroupStepHeaderBytes),
                g.DirIdx, g.ShardIdx, g.OriginalGroupIdx, g.StageDest, g.GroupTransformSym,
                g.ParentOwn, g.ParentOpp, g.ChildSquares.Length, g.Pairs.Length, g.NonZeroDiffPairsInGroup);
            pos += GroupStepHeaderBytes;
            g.ChildSquares.CopyTo(buf, pos);
            pos += g.ChildSquares.Length;

            reliablePairs += g.Pairs.Length;
            for (int pi = 0; pi < g.Pairs.Length; pi++)
            {
                if (pos + PairStepRecordBytes > buf.Length)
                {
                    hash.AppendData(buf.AsSpan(0, pos));
                    pos = 0;
                }

                ref readonly Ev02PairStepEntry p = ref g.Pairs[pi];
                WritePairStepRecord(buf.AsSpan(pos, PairStepRecordBytes), p.LocalA, p.LocalB, p.DiffTarget, p.Lambda);
                pos += PairStepRecordBytes;
            }
        }

        if (pos > 0)
        {
            hash.AppendData(buf.AsSpan(0, pos));
        }

        FinishStepHash(
            hash,
            scalars.Length,
            groups.Length,
            zeroUpdateScalarsInStep,
            zeroPairGroupsInStep,
            reliablePairs,
            zeroUpdatePairsInStep,
            pairOnlyTouchesInStep);
    }

    public byte[] ExportHashChain() => (byte[])_chainState.Clone();

    public void RestoreState(
        byte[] chainState,
        long totalSteps,
        long totalScalarConsumptions,
        long zeroUpdateScalarConsumptions,
        long totalParentGroupConsumptions,
        long zeroPairGroupConsumptions,
        long totalReliablePairConsumptions,
        long zeroUpdatePairConsumptions,
        long pairOnlyWeightTouchCount)
    {
        if (chainState is null || chainState.Length != 32)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                "Per-update consumption hash chain state must be exactly 32 bytes.");
        }

        _chainState = (byte[])chainState.Clone();
        TotalSteps = totalSteps;
        TotalScalarConsumptions = totalScalarConsumptions;
        ZeroUpdateScalarConsumptions = zeroUpdateScalarConsumptions;
        TotalParentGroupConsumptions = totalParentGroupConsumptions;
        ZeroPairGroupConsumptions = zeroPairGroupConsumptions;
        TotalReliablePairConsumptions = totalReliablePairConsumptions;
        ZeroUpdatePairConsumptions = zeroUpdatePairConsumptions;
        PairOnlyWeightTouchCount = pairOnlyWeightTouchCount;
    }
}

internal readonly record struct Ev02ScalarStepEntry(
    int DirIdx,
    int ShardIdx,
    long OriginalRowIdx,
    int StageDest,
    int TransformSym,
    int RepeatCountInStep,
    double TargetDiscs,
    double Weight,
    bool ContributedUpdate);

internal readonly record struct Ev02PairStepEntry(
    int LocalA,
    int LocalB,
    double DiffTarget,
    double Lambda);

internal readonly record struct Ev02GroupStepEntry(
    int DirIdx,
    int ShardIdx,
    long OriginalGroupIdx,
    int StageDest,
    int GroupTransformSym,
    ulong ParentOwn,
    ulong ParentOpp,
    byte[] ChildSquares,
    Ev02PairStepEntry[] Pairs,
    int NonZeroDiffPairsInGroup);
