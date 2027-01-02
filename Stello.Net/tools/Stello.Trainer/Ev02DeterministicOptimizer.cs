using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Stello.Trainer;

/// <summary>Optimizer update rule distinguishing true dense AdamW from touched-only row-step AdamW.</summary>
internal enum Ev02UpdateMode : byte
{
    DenseAdamW = 0,
    TouchedOnlyRowStepAdamW = 1,
}

/// <summary>Deterministic learning-rate schedule kinds verified by the EV-02 optimizer/restart harness.</summary>
internal enum Ev02ScheduleKind : byte
{
    Constant = 0,
    StepHalveOnPlateau = 1,
    CosineWithWarmup = 2,
    MultiStepDecay = 3,
}

/// <summary>Immutable optimizer configuration shared identically across matched EV-02 arms.</summary>
internal sealed record Ev02OptimizerConfig(
    ulong Seed,
    Ev02UpdateMode UpdateMode = Ev02UpdateMode.DenseAdamW,
    double Beta1 = 0.9,
    double Beta2 = 0.999,
    double Epsilon = 1e-8,
    double BaseLr = 0.05,
    double MinLr = 1e-4,
    Ev02ScheduleKind ScheduleKind = Ev02ScheduleKind.Constant,
    int WarmupSteps = 0,
    int TotalSteps = 100,
    int[]? DecayMilestones = null,
    double DecayGamma = 0.5,
    int Patience = 20,
    int MaxHalvings = 6,
    double WeightDecay = 0.0,
    double L2Prior = 0.0,
    double? ClipPred = 64.0,
    double? GradClipNorm = null,
    int ScalarBatchSize = 0,
    int GroupBatchSize = 0,
    bool EnableRandomD4Transforms = false)
{
    public void Validate()
    {
        if (Beta1 is <= 0.0 or >= 1.0 || Beta2 is <= 0.0 or >= 1.0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                $"Adam betas must lie strictly in (0, 1): beta1={Beta1}, beta2={Beta2}.");
        }

        if (Epsilon <= 0.0 || BaseLr <= 0.0 || MinLr < 0.0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                "Optimizer epsilon/baseLr must be positive and minLr non-negative.");
        }

        if (TotalSteps < 1 || WarmupSteps < 0 || Patience < 1 || MaxHalvings < 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                "Optimizer step/warmup/patience/halvings counts are invalid.");
        }

        if (WeightDecay < 0.0 || L2Prior < 0.0 || DecayGamma is <= 0.0 or > 1.0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                "Optimizer decay/prior/gamma parameters are invalid.");
        }

        if (ClipPred.HasValue && ClipPred.Value <= 0.0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                "Optimizer ClipPred must be strictly positive when specified.");
        }

        if (GradClipNorm.HasValue && GradClipNorm.Value <= 0.0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                "Optimizer GradClipNorm must be strictly positive when specified.");
        }
    }

    public string ComputeConfigDigestSha256()
    {
        string milestones = DecayMilestones is { Length: > 0 }
            ? string.Join(',', DecayMilestones)
            : "";
        string payload =
            $"EV02_OPT_CFG_V1|seed={Seed:x16}|mode={UpdateMode}|b1={Beta1:R}|b2={Beta2:R}|eps={Epsilon:R}" +
            $"|lr={BaseLr:R}|minLr={MinLr:R}|sched={ScheduleKind}|warm={WarmupSteps}|total={TotalSteps}" +
            $"|ms={milestones}|gamma={DecayGamma:R}|pat={Patience}|maxH={MaxHalvings}" +
            $"|wd={WeightDecay:R}|l2={L2Prior:R}|clipP={(ClipPred.HasValue ? ClipPred.Value.ToString("R") : "none")}" +
            $"|clipG={(GradClipNorm.HasValue ? GradClipNorm.Value.ToString("R") : "none")}" +
            $"|sbs={ScalarBatchSize}|gbs={GroupBatchSize}|d4={EnableRandomD4Transforms}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
    }
}

/// <summary>Scalar training/validation example supporting arbitrary repeated feature indices and fixed base prediction.</summary>
internal sealed record Ev02ScalarExample(
    int DirIdx,
    int ShardIdx,
    long OriginalRowIdx,
    int StageDest,
    int[] FeatureIndices,
    double BasePredDiscs,
    double TargetDiscs,
    double Weight,
    ulong Own = 0,
    ulong Opponent = 0);

/// <summary>Local reliable pair inside an <see cref="Ev02ParentGroupExample"/>.</summary>
internal readonly record struct Ev02LocalPair(
    int LocalA,
    int LocalB,
    double DiffTarget,
    double Lambda);

/// <summary>Whole-parent sibling group example supporting repeated feature indices and exact child/pair metadata.</summary>
internal sealed record Ev02ParentGroupExample(
    int DirIdx,
    int ShardIdx,
    long OriginalGroupIdx,
    int StageDest,
    ulong ParentOwn,
    ulong ParentOpp,
    byte[] ChildSquares,
    ulong[] ChildOwns,
    ulong[] ChildOpps,
    int[][] ChildFeatureIndices,
    double[] ChildBasePredDiscs,
    Ev02LocalPair[] Pairs);

/// <summary>Detailed result of evaluating one combined scalar + sibling batch objective and gradient.</summary>
internal sealed record Ev02BatchEvalResult(
    double Loss,
    double[] Gradient,
    bool[] ScalarTouched,
    bool[] PairTouched,
    bool[] AnyTouched,
    long ZeroUpdateScalarRows,
    long ZeroPairGroups,
    long ZeroUpdatePairs,
    long PairOnlyTouchedIndices,
    double PreClipGradNorm,
    bool WasGradClipped,
    Ev02ScalarStepEntry[] ScalarEntries,
    Ev02GroupStepEntry[] GroupEntries);

/// <summary>Compact 48-byte cache-line-friendly metadata for one packed scalar training/validation row.</summary>
internal readonly struct Ev02PackedScalarMeta
{
    public readonly int DirIdx;
    public readonly int ShardIdx;
    public readonly long OriginalRowIdx;
    public readonly int StageDest;
    public readonly int FeatureLen;
    public readonly double BasePredDiscs;
    public readonly double TargetDiscs;
    public readonly double Weight;

    public Ev02PackedScalarMeta(
        int dirIdx,
        int shardIdx,
        long originalRowIdx,
        int stageDest,
        int featureLen,
        double basePredDiscs,
        double targetDiscs,
        double weight)
    {
        DirIdx = dirIdx;
        ShardIdx = shardIdx;
        OriginalRowIdx = originalRowIdx;
        StageDest = stageDest;
        FeatureLen = featureLen;
        BasePredDiscs = basePredDiscs;
        TargetDiscs = targetDiscs;
        Weight = weight;
    }
}

/// <summary>
/// Contiguous flat-buffer representation of EV-02 scalar examples. Eliminates millions of per-row
/// heap objects and <c>int[]</c> pointer chases while preserving 100% identical indices and metadata.
/// </summary>
internal sealed class Ev02PackedScalarDataset
{
    public static Ev02PackedScalarDataset Empty { get; } = new([], [], 0, null, null);

    public Ev02PackedScalarDataset(
        Ev02PackedScalarMeta[] meta,
        int[] featureIndices,
        int fixedFeatureStride,
        int[]? featureOffsets = null,
        Ev02ScalarExample[]? sourceExamples = null)
    {
        Meta = meta;
        FeatureIndices = featureIndices;
        FixedFeatureStride = fixedFeatureStride;
        FeatureOffsets = featureOffsets;
        SourceExamples = sourceExamples;
    }

    public Ev02PackedScalarMeta[] Meta { get; }
    public int[] FeatureIndices { get; }
    /// <summary>When &gt; 0, every row has exactly this many features starting at <c>row * FixedFeatureStride</c>.</summary>
    public int FixedFeatureStride { get; }
    /// <summary>When <see cref="FixedFeatureStride"/> == 0, row <c>i</c> occupies <c>[FeatureOffsets[i] .. FeatureOffsets[i+1])</c>.</summary>
    public int[]? FeatureOffsets { get; }
    /// <summary>Optional original records retained only when dynamic D4 transforms are enabled.</summary>
    public Ev02ScalarExample[]? SourceExamples { get; }

    public int Count => Meta.Length;

    public ReadOnlySpan<int> GetFeatureSpan(int rowIndex)
    {
        if (FixedFeatureStride > 0)
        {
            return FeatureIndices.AsSpan(rowIndex * FixedFeatureStride, FixedFeatureStride);
        }

        if (FeatureOffsets is null)
        {
            return ReadOnlySpan<int>.Empty;
        }

        int start = FeatureOffsets[rowIndex];
        int len = FeatureOffsets[rowIndex + 1] - start;
        return FeatureIndices.AsSpan(start, len);
    }

    public static Ev02PackedScalarDataset FromExamples(
        ReadOnlySpan<Ev02ScalarExample> examples,
        Ev02ScalarExample[]? sourceExamples = null)
    {
        int n = examples.Length;
        if (n == 0)
        {
            return Empty;
        }

        var meta = new Ev02PackedScalarMeta[n];
        int firstLen = examples[0].FeatureIndices.Length;
        bool uniform = firstLen > 0;
        long totalFeats = 0;

        for (int i = 0; i < n; i++)
        {
            Ev02ScalarExample ex = examples[i];
            int flen = ex.FeatureIndices.Length;
            if (flen != firstLen)
            {
                uniform = false;
            }

            totalFeats += flen;
            meta[i] = new Ev02PackedScalarMeta(
                ex.DirIdx, ex.ShardIdx, ex.OriginalRowIdx, ex.StageDest, flen,
                ex.BasePredDiscs, ex.TargetDiscs, ex.Weight);
        }

        if (totalFeats > Array.MaxLength)
        {
            throw new InvalidOperationException($"Packed scalar feature count {totalFeats} exceeds Array.MaxLength.");
        }

        var flat = new int[(int)totalFeats];
        if (uniform)
        {
            for (int i = 0; i < n; i++)
            {
                examples[i].FeatureIndices.CopyTo(flat.AsSpan(i * firstLen, firstLen));
            }

            return new Ev02PackedScalarDataset(meta, flat, firstLen, null, sourceExamples);
        }

        var offsets = new int[n + 1];
        int pos = 0;
        for (int i = 0; i < n; i++)
        {
            offsets[i] = pos;
            int[] fi = examples[i].FeatureIndices;
            if (fi.Length > 0)
            {
                fi.CopyTo(flat.AsSpan(pos, fi.Length));
                pos += fi.Length;
            }
        }

        offsets[n] = pos;
        return new Ev02PackedScalarDataset(meta, flat, 0, offsets, sourceExamples);
    }

    internal static bool TryPackScalarKey(int dirIdx, int shardIdx, long origRowIdx, out ulong packed)
    {
        if (dirIdx >= -1 && dirIdx <= 126
            && shardIdx >= 0 && shardIdx <= 131_071
            && origRowIdx >= 0 && origRowIdx < (1L << 39))
        {
            packed = (1UL << 63)
                | ((ulong)(dirIdx + 1) << 56)
                | ((ulong)shardIdx << 39)
                | (ulong)origRowIdx;
            return true;
        }

        packed = 0;
        return false;
    }

    /// <summary>
    /// Checks once whether all rows have unique <c>(DirIdx, ShardIdx, OriginalRowIdx)</c> keys.
    /// Fast-paths via a compact open-addressed <c>ulong[]</c> hash table (zero per-entry heap overhead);
    /// if any duplicate exists (or keys fall outside bit-pack bounds), falls back to exact <see cref="Dictionary{TKey,TValue}"/>
    /// counting and populates <paramref name="fullBatchRepeats"/> indexed by original row index.
    /// </summary>
    public bool AnalyzeKeyUniqueness(out int[]? fullBatchRepeats)
    {
        int n = Meta.Length;
        if (n <= 1)
        {
            fullBatchRepeats = null;
            return true;
        }

        // Attempt lossless 64-bit key packing into an open-addressed table.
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
            bool foundDup = false;

            for (int i = 0; i < n; i++)
            {
                ref readonly Ev02PackedScalarMeta m = ref Meta[i];
                if (!TryPackScalarKey(m.DirIdx, m.ShardIdx, m.OriginalRowIdx, out ulong key))
                {
                    packedOk = false;
                    break;
                }

                ulong h = (key ^ (key >> 30)) * 0xBF58476D1CE4E5B9UL;
                int slot = (int)h & mask;
                while (true)
                {
                    ulong existing = table[slot];
                    if (existing == 0UL)
                    {
                        table[slot] = key;
                        break;
                    }

                    if (existing == key)
                    {
                        foundDup = true;
                        break;
                    }

                    slot = (slot + 1) & mask;
                }

                if (foundDup)
                {
                    break;
                }
            }

            if (packedOk && !foundDup)
            {
                fullBatchRepeats = null;
                return true;
            }
        }

        // Fallback: exact Dictionary counting across all rows.
        var counts = new Dictionary<(int DirIdx, int ShardIdx, long OrigRowIdx), int>(n);
        bool anyDup = false;
        for (int i = 0; i < n; i++)
        {
            ref readonly Ev02PackedScalarMeta m = ref Meta[i];
            var k = (m.DirIdx, m.ShardIdx, m.OriginalRowIdx);
            int next = counts.GetValueOrDefault(k) + 1;
            counts[k] = next;
            if (next > 1)
            {
                anyDup = true;
            }
        }

        if (!anyDup)
        {
            fullBatchRepeats = null;
            return true;
        }

        fullBatchRepeats = new int[n];
        for (int i = 0; i < n; i++)
        {
            ref readonly Ev02PackedScalarMeta m = ref Meta[i];
            fullBatchRepeats[i] = counts[(m.DirIdx, m.ShardIdx, m.OriginalRowIdx)];
        }

        return false;
    }

    /// <summary>Computes exact per-step repeat counts for a mini-batch slice when duplicates exist in the dataset.</summary>
    public int[] ComputeSliceRepeatCounts(int[]? order, int start, int count, ref int[]? reusableBuf)
    {
        if (reusableBuf is null || reusableBuf.Length < count)
        {
            reusableBuf = new int[count];
        }

        var counts = new Dictionary<(int DirIdx, int ShardIdx, long OrigRowIdx), int>(count);
        for (int pos = 0; pos < count; pos++)
        {
            int origIdx = order is not null ? order[start + pos] : start + pos;
            ref readonly Ev02PackedScalarMeta m = ref Meta[origIdx];
            var k = (m.DirIdx, m.ShardIdx, m.OriginalRowIdx);
            counts[k] = counts.GetValueOrDefault(k) + 1;
        }

        for (int pos = 0; pos < count; pos++)
        {
            int origIdx = order is not null ? order[start + pos] : start + pos;
            ref readonly Ev02PackedScalarMeta m = ref Meta[origIdx];
            reusableBuf[pos] = counts[(m.DirIdx, m.ShardIdx, m.OriginalRowIdx)];
        }

        return reusableBuf;
    }
}

/// <summary>Compact metadata for one packed parent sibling group.</summary>
internal readonly struct Ev02PackedGroupMeta
{
    public readonly int DirIdx;
    public readonly int ShardIdx;
    public readonly long OriginalGroupIdx;
    public readonly int StageDest;
    public readonly ulong ParentOwn;
    public readonly ulong ParentOpp;
    public readonly byte[] ChildSquares;

    public Ev02PackedGroupMeta(
        int dirIdx,
        int shardIdx,
        long originalGroupIdx,
        int stageDest,
        ulong parentOwn,
        ulong parentOpp,
        byte[] childSquares)
    {
        DirIdx = dirIdx;
        ShardIdx = shardIdx;
        OriginalGroupIdx = originalGroupIdx;
        StageDest = stageDest;
        ParentOwn = parentOwn;
        ParentOpp = parentOpp;
        ChildSquares = childSquares;
    }
}

/// <summary>
/// Contiguous flat-buffer representation of EV-02 parent sibling groups with precomputed per-pair
/// net feature difference flags (<see cref="PairHasNetDiff"/>), eliminating per-step <c>deltaScratch</c>
/// allocation and millions of redundant multiset-difference checks.
/// </summary>
internal sealed class Ev02PackedGroupDataset
{
    public static Ev02PackedGroupDataset Empty { get; } = new([], [], 0, null, [0], [], [], [], [0], null);

    public Ev02PackedGroupDataset(
        Ev02PackedGroupMeta[] meta,
        int[] childFeatureIndices,
        int fixedChildFeatureStride,
        int[]? childFeatureOffsets,
        int[] groupChildOffsets,
        double[] childBasePredDiscs,
        Ev02LocalPair[] pairs,
        byte[] pairHasNetDiff,
        int[] groupPairOffsets,
        Ev02ParentGroupExample[]? sourceGroups = null)
    {
        Meta = meta;
        ChildFeatureIndices = childFeatureIndices;
        FixedChildFeatureStride = fixedChildFeatureStride;
        ChildFeatureOffsets = childFeatureOffsets;
        GroupChildOffsets = groupChildOffsets;
        ChildBasePredDiscs = childBasePredDiscs;
        Pairs = pairs;
        PairHasNetDiff = pairHasNetDiff;
        GroupPairOffsets = groupPairOffsets;
        SourceGroups = sourceGroups;
    }

    public Ev02PackedGroupMeta[] Meta { get; }
    public int[] ChildFeatureIndices { get; }
    public int FixedChildFeatureStride { get; }
    public int[]? ChildFeatureOffsets { get; }
    public int[] GroupChildOffsets { get; }
    public double[] ChildBasePredDiscs { get; }
    public Ev02LocalPair[] Pairs { get; }
    public byte[] PairHasNetDiff { get; }
    public int[] GroupPairOffsets { get; }
    public Ev02ParentGroupExample[]? SourceGroups { get; }

    public int Count => Meta.Length;

    public ReadOnlySpan<int> GetChildFeatureSpan(int globalChildIdx)
    {
        if (FixedChildFeatureStride > 0)
        {
            return ChildFeatureIndices.AsSpan(globalChildIdx * FixedChildFeatureStride, FixedChildFeatureStride);
        }

        if (ChildFeatureOffsets is null)
        {
            return ReadOnlySpan<int>.Empty;
        }

        int start = ChildFeatureOffsets[globalChildIdx];
        int len = ChildFeatureOffsets[globalChildIdx + 1] - start;
        return ChildFeatureIndices.AsSpan(start, len);
    }

    /// <summary>
    /// Exact multiset difference check: returns <c>true</c> iff there exists any feature index <c>idx</c>
    /// such that <c>count(idx in fA) != count(idx in fB)</c>. Stack-allocated for <c>n &lt;= 128</c>.
    /// </summary>
    public static bool HasNetFeatureDiff(ReadOnlySpan<int> fA, ReadOnlySpan<int> fB)
    {
        if (fA.Length != fB.Length)
        {
            return true;
        }

        int n = fA.Length;
        if (n == 0)
        {
            return false;
        }

        bool sameOrder = true;
        for (int i = 0; i < n; i++)
        {
            if (fA[i] != fB[i])
            {
                sameOrder = false;
                break;
            }
        }

        if (sameOrder)
        {
            return false;
        }

        if (n <= 128)
        {
            Span<int> sA = stackalloc int[n];
            Span<int> sB = stackalloc int[n];
            fA.CopyTo(sA);
            fB.CopyTo(sB);
            sA.Sort();
            sB.Sort();
            return !sA.SequenceEqual(sB);
        }

        int[] hA = fA.ToArray();
        int[] hB = fB.ToArray();
        Array.Sort(hA);
        Array.Sort(hB);
        return !hA.AsSpan().SequenceEqual(hB.AsSpan());
    }

    public static Ev02PackedGroupDataset FromExamples(
        ReadOnlySpan<Ev02ParentGroupExample> groups,
        Ev02ParentGroupExample[]? sourceGroups = null,
        int workers = 1)
    {
        int gCount = groups.Length;
        if (gCount == 0)
        {
            return Empty;
        }

        var meta = new Ev02PackedGroupMeta[gCount];
        var groupChildOffsets = new int[gCount + 1];
        var groupPairOffsets = new int[gCount + 1];

        int totalChildren = 0;
        int totalPairs = 0;
        long totalChildFeats = 0;
        int firstStride = -1;
        bool uniform = true;

        for (int g = 0; g < gCount; g++)
        {
            Ev02ParentGroupExample grp = groups[g];
            meta[g] = new Ev02PackedGroupMeta(
                grp.DirIdx, grp.ShardIdx, grp.OriginalGroupIdx, grp.StageDest,
                grp.ParentOwn, grp.ParentOpp, grp.ChildSquares);

            groupChildOffsets[g] = totalChildren;
            groupPairOffsets[g] = totalPairs;

            int cCount = grp.ChildFeatureIndices.Length;
            totalChildren += cCount;
            totalPairs += grp.Pairs.Length;

            for (int c = 0; c < cCount; c++)
            {
                int fl = grp.ChildFeatureIndices[c].Length;
                if (firstStride < 0)
                {
                    firstStride = fl;
                    if (fl == 0) uniform = false;
                }
                else if (fl != firstStride)
                {
                    uniform = false;
                }

                totalChildFeats += fl;
            }
        }

        groupChildOffsets[gCount] = totalChildren;
        groupPairOffsets[gCount] = totalPairs;

        if (totalChildFeats > Array.MaxLength)
        {
            throw new InvalidOperationException($"Packed group feature count {totalChildFeats} exceeds Array.MaxLength.");
        }

        int fixedStride = (uniform && firstStride > 0) ? firstStride : 0;
        var flatFeats = new int[(int)totalChildFeats];
        int[]? childOffsets = fixedStride == 0 ? new int[totalChildren + 1] : null;
        var childBasePreds = new double[totalChildren];
        var flatPairs = new Ev02LocalPair[totalPairs];
        var pairHasNetDiff = new byte[totalPairs];

        int featPos = 0;
        for (int g = 0; g < gCount; g++)
        {
            Ev02ParentGroupExample grp = groups[g];
            int cBase = groupChildOffsets[g];
            int cCount = grp.ChildFeatureIndices.Length;
            for (int c = 0; c < cCount; c++)
            {
                int globalC = cBase + c;
                childBasePreds[globalC] = grp.ChildBasePredDiscs[c];
                int[] cf = grp.ChildFeatureIndices[c];
                if (childOffsets is not null)
                {
                    childOffsets[globalC] = featPos;
                }

                if (cf.Length > 0)
                {
                    cf.CopyTo(flatFeats.AsSpan(featPos, cf.Length));
                    featPos += cf.Length;
                }
            }

            int pBase = groupPairOffsets[g];
            for (int pi = 0; pi < grp.Pairs.Length; pi++)
            {
                flatPairs[pBase + pi] = grp.Pairs[pi];
            }
        }

        if (childOffsets is not null)
        {
            childOffsets[totalChildren] = featPos;
        }

        var dataset = new Ev02PackedGroupDataset(
            meta, flatFeats, fixedStride, childOffsets, groupChildOffsets,
            childBasePreds, flatPairs, pairHasNetDiff, groupPairOffsets, sourceGroups);

        // Precompute PairHasNetDiff once across all groups (deterministic parallel write).
        if (totalPairs > 0)
        {
            if (workers > 1 && gCount >= 256)
            {
                Parallel.For(0, gCount, new ParallelOptions { MaxDegreeOfParallelism = workers }, g =>
                {
                    int cBase = groupChildOffsets[g];
                    int pStart = groupPairOffsets[g];
                    int pEnd = groupPairOffsets[g + 1];
                    for (int p = pStart; p < pEnd; p++)
                    {
                        Ev02LocalPair lp = flatPairs[p];
                        ReadOnlySpan<int> fA = dataset.GetChildFeatureSpan(cBase + lp.LocalA);
                        ReadOnlySpan<int> fB = dataset.GetChildFeatureSpan(cBase + lp.LocalB);
                        pairHasNetDiff[p] = HasNetFeatureDiff(fA, fB) ? (byte)1 : (byte)0;
                    }
                });
            }
            else
            {
                for (int g = 0; g < gCount; g++)
                {
                    int cBase = groupChildOffsets[g];
                    int pStart = groupPairOffsets[g];
                    int pEnd = groupPairOffsets[g + 1];
                    for (int p = pStart; p < pEnd; p++)
                    {
                        Ev02LocalPair lp = flatPairs[p];
                        ReadOnlySpan<int> fA = dataset.GetChildFeatureSpan(cBase + lp.LocalA);
                        ReadOnlySpan<int> fB = dataset.GetChildFeatureSpan(cBase + lp.LocalB);
                        pairHasNetDiff[p] = HasNetFeatureDiff(fA, fB) ? (byte)1 : (byte)0;
                    }
                }
            }
        }

        return dataset;
    }
}

/// <summary>Reusable per-block accumulator slot for deterministic ring-buffer parallel evaluation.</summary>
internal sealed class Ev02EvalBlockSlot
{
    public double[] Grad { get; }
    public bool[] Touched { get; }
    public byte[]? ScalarHashBytes { get; set; }
    public byte[]? GroupHashBytes { get; set; }
    public Ev02ScalarStepEntry[]? ScalarEntries { get; set; }
    public Ev02GroupStepEntry[]? GroupEntries { get; set; }
    public double Loss;
    public long ZeroUpdateScalarRows;
    public long ZeroPairGroups;
    public long ZeroUpdatePairs;
    public long ReliablePairs;
    public int HashByteLen;
    public int EntryCount;

    public Ev02EvalBlockSlot(int parameterCount)
    {
        Grad = new double[parameterCount];
        Touched = new bool[parameterCount];
    }

    public byte[] EnsureScalarHashBuffer(int minBytes)
    {
        if (ScalarHashBytes is null || ScalarHashBytes.Length < minBytes)
        {
            ScalarHashBytes = new byte[minBytes];
        }

        return ScalarHashBytes;
    }

    public byte[] EnsureGroupHashBuffer(int minBytes)
    {
        if (GroupHashBytes is null || GroupHashBytes.Length < minBytes)
        {
            int nextSize = GroupHashBytes is null ? Math.Max(4096, minBytes) : Math.Max(GroupHashBytes.Length * 2, minBytes);
            GroupHashBytes = new byte[nextSize];
        }

        return GroupHashBytes;
    }

    public Ev02ScalarStepEntry[] EnsureScalarEntries(int minCount)
    {
        if (ScalarEntries is null || ScalarEntries.Length < minCount)
        {
            ScalarEntries = new Ev02ScalarStepEntry[minCount];
        }

        return ScalarEntries;
    }

    public Ev02GroupStepEntry[] EnsureGroupEntries(int minCount)
    {
        if (GroupEntries is null || GroupEntries.Length < minCount)
        {
            GroupEntries = new Ev02GroupStepEntry[minCount];
        }

        return GroupEntries;
    }
}

/// <summary>Reusable zero-allocation per-step evaluation workspace owned by an <see cref="Ev02OptimizerSession"/>.</summary>
internal sealed class Ev02EvalWorkspace
{
    public Ev02EvalWorkspace(int parameterCount)
    {
        ParameterCount = parameterCount;
        Grad = new double[parameterCount];
        ScalarTouched = new bool[parameterCount];
        PairTouched = new bool[parameterCount];
        AnyTouched = new bool[parameterCount];
        SingleBlockHashBuf = new byte[65_536];
    }

    public int ParameterCount { get; }
    public double[] Grad { get; }
    public bool[] ScalarTouched { get; }
    public bool[] PairTouched { get; }
    public bool[] AnyTouched { get; }
    public byte[] SingleBlockHashBuf { get; set; }
    public Ev02EvalBlockSlot[]? Slots { get; private set; }
    public bool[]? BlockReadyFlags { get; private set; }
    public int[]? MiniBatchRepeatBuf;

    public Ev02EvalBlockSlot[] EnsureSlots(int count)
    {
        if (Slots is null || Slots.Length < count)
        {
            int prev = Slots?.Length ?? 0;
            var next = new Ev02EvalBlockSlot[count];
            if (Slots is not null)
            {
                Array.Copy(Slots, next, prev);
            }

            for (int i = prev; i < count; i++)
            {
                next[i] = new Ev02EvalBlockSlot(ParameterCount);
            }

            Slots = next;
        }

        return Slots;
    }

    public bool[] EnsureBlockReadyFlags(int numBlocks)
    {
        if (BlockReadyFlags is null || BlockReadyFlags.Length < numBlocks)
        {
            BlockReadyFlags = new bool[numBlocks];
        }
        else
        {
            Array.Clear(BlockReadyFlags, 0, numBlocks);
        }

        return BlockReadyFlags;
    }
}

/// <summary>
/// Exact combined scalar + sibling-difference objective evaluator and gradient computer.
/// Matches central finite differences across repeated feature indices, prediction clamping,
/// zero-weight rows, zero-pair groups, and L2 / global grad-norm clipping.
/// Uses fixed deterministic block partitioning (<see cref="ScalarBlockSize"/> = 65,536,
/// <see cref="GroupBlockSize"/> = 256, <see cref="ValidationBlockSize"/> = 16,384) reduced in
/// strict ascending block order so outputs are 100% bit-for-bit identical across all worker counts.
/// </summary>
internal static class Ev02ObjectiveEvaluator
{
    public const int ScalarBlockSize = 65_536;
    public const int GroupBlockSize = 256;
    public const int ValidationBlockSize = 16_384;

    public static Ev02BatchEvalResult EvaluateBatch(
        int parameterCount,
        ReadOnlySpan<double> weights,
        ReadOnlySpan<Ev02ScalarExample> scalars,
        ReadOnlySpan<Ev02ParentGroupExample> groups,
        double l2Prior,
        double? clipPred,
        double? gradClipNorm,
        Ev02UpdateMode updateMode,
        ReadOnlySpan<int> scalarTransforms = default,
        ReadOnlySpan<int> groupTransforms = default,
        Func<Ev02ScalarExample, int, int[]>? scalarTransformIndices = null,
        Func<Ev02ParentGroupExample, int, (ulong ParentOwn, ulong ParentOpp, byte[] ChildSquares, int[][] ChildFeatures)>? groupTransformData = null,
        int workers = 1)
    {
        Ev02ScalarExample[]? srcScalars = scalarTransformIndices is not null && scalars.Length > 0 ? scalars.ToArray() : null;
        Ev02ParentGroupExample[]? srcGroups = groupTransformData is not null && groups.Length > 0 ? groups.ToArray() : null;

        Ev02PackedScalarDataset packedScalars = Ev02PackedScalarDataset.FromExamples(scalars, srcScalars);
        Ev02PackedGroupDataset packedGroups = Ev02PackedGroupDataset.FromExamples(groups, srcGroups, workers);

        bool allUnique = packedScalars.AnalyzeKeyUniqueness(out int[]? repeatCounts);

        int[]? sTransforms = scalarTransforms.Length == scalars.Length && scalars.Length > 0 ? scalarTransforms.ToArray() : null;
        int[]? gTransforms = groupTransforms.Length == groups.Length && groups.Length > 0 ? groupTransforms.ToArray() : null;

        double[] weightsArr = weights.ToArray();
        var workspace = new Ev02EvalWorkspace(parameterCount);

        return EvaluateBatchPacked(
            parameterCount: parameterCount,
            weights: weightsArr,
            scalars: packedScalars,
            scalarOrder: null,
            scalarStart: 0,
            scalarCount: packedScalars.Count,
            scalarTransformsByOrigIdx: null,
            scalarTransformsByPos: sTransforms,
            allScalarKeysUnique: allUnique,
            fullBatchRepeatByOrigIdx: repeatCounts,
            sliceRepeatByPos: null,
            groups: packedGroups,
            groupOrder: null,
            groupStart: 0,
            groupCount: packedGroups.Count,
            groupTransformsByOrigIdx: null,
            groupTransformsByPos: gTransforms,
            l2Prior: l2Prior,
            clipPred: clipPred,
            gradClipNorm: gradClipNorm,
            updateMode: updateMode,
            workspace: workspace,
            stepHash: null,
            buildEntries: true,
            workers: workers,
            scalarTransformIndices: scalarTransformIndices,
            groupTransformData: groupTransformData,
            reliablePairsCount: out _);
    }

    internal static Ev02BatchEvalResult EvaluateBatchPacked(
        int parameterCount,
        double[] weights,
        Ev02PackedScalarDataset scalars,
        int[]? scalarOrder,
        int scalarStart,
        int scalarCount,
        byte[]? scalarTransformsByOrigIdx,
        int[]? scalarTransformsByPos,
        bool allScalarKeysUnique,
        int[]? fullBatchRepeatByOrigIdx,
        int[]? sliceRepeatByPos,
        Ev02PackedGroupDataset groups,
        int[]? groupOrder,
        int groupStart,
        int groupCount,
        byte[]? groupTransformsByOrigIdx,
        int[]? groupTransformsByPos,
        double l2Prior,
        double? clipPred,
        double? gradClipNorm,
        Ev02UpdateMode updateMode,
        Ev02EvalWorkspace workspace,
        IncrementalHash? stepHash,
        bool buildEntries,
        int workers,
        Func<Ev02ScalarExample, int, int[]>? scalarTransformIndices,
        Func<Ev02ParentGroupExample, int, (ulong ParentOwn, ulong ParentOpp, byte[] ChildSquares, int[][] ChildFeatures)>? groupTransformData,
        out long reliablePairsCount)
    {
        int effWorkers = Math.Max(1, workers);
        double[] grad = workspace.Grad;
        bool[] scalarTouched = workspace.ScalarTouched;
        bool[] pairTouched = workspace.PairTouched;
        bool[] anyTouched = workspace.AnyTouched;

        Ev02ScalarStepEntry[] scalarEntries = buildEntries ? new Ev02ScalarStepEntry[scalarCount] : [];
        Ev02GroupStepEntry[] groupEntries = buildEntries ? new Ev02GroupStepEntry[groupCount] : [];

        double loss = 0.0;
        long zeroUpdateScalars = 0;
        long zeroPairGroups = 0;
        long zeroUpdatePairs = 0;
        long totalReliablePairs = 0;

        double clipLimit = clipPred ?? double.PositiveInfinity;
        bool hasClip = clipPred.HasValue;

        // ---------------------------------------------------------------------
        // 1. Scalar terms: fixed deterministic blocks of ScalarBlockSize (65,536)
        // ---------------------------------------------------------------------
        int numScalarBlocks = scalarCount == 0 ? 0 : (scalarCount + ScalarBlockSize - 1) / ScalarBlockSize;
        if (numScalarBlocks == 0)
        {
            Array.Clear(grad);
            Array.Clear(scalarTouched);
        }
        else if (numScalarBlocks == 1)
        {
            Array.Clear(grad);
            Array.Clear(scalarTouched);
            EvaluateScalarRangeSingleBlock(
                weights, scalars, scalarOrder, scalarStart, 0, scalarCount,
                scalarTransformsByOrigIdx, scalarTransformsByPos,
                allScalarKeysUnique, fullBatchRepeatByOrigIdx, sliceRepeatByPos,
                hasClip, clipLimit, scalarTransformIndices,
                grad, scalarTouched,
                stepHash, workspace.SingleBlockHashBuf,
                buildEntries ? scalarEntries : null,
                out double blockLoss, out long blockZeroScalars);
            loss += blockLoss;
            zeroUpdateScalars += blockZeroScalars;
        }
        else if (effWorkers == 1)
        {
            Ev02EvalBlockSlot slot = workspace.EnsureSlots(1)[0];
            if (stepHash is not null)
            {
                slot.EnsureScalarHashBuffer(ScalarBlockSize * Ev02PerUpdateConsumptionTracker.ScalarStepRecordBytes);
            }

            if (buildEntries)
            {
                slot.EnsureScalarEntries(ScalarBlockSize);
            }

            for (int b = 0; b < numScalarBlocks; b++)
            {
                int posStart = b * ScalarBlockSize;
                int posEnd = Math.Min(posStart + ScalarBlockSize, scalarCount);
                EvaluateScalarRangeIntoSlot(
                    weights, scalars, scalarOrder, scalarStart, posStart, posEnd,
                    scalarTransformsByOrigIdx, scalarTransformsByPos,
                    allScalarKeysUnique, fullBatchRepeatByOrigIdx, sliceRepeatByPos,
                    hasClip, clipLimit, scalarTransformIndices,
                    slot, writeHashBytes: stepHash is not null, buildEntries: buildEntries);

                AccumulateGrad(grad, slot.Grad, copyInsteadOfAdd: b == 0);
                AccumulateTouched(scalarTouched, slot.Touched, copyInsteadOfOr: b == 0);
                loss += slot.Loss;
                zeroUpdateScalars += slot.ZeroUpdateScalarRows;

                if (stepHash is not null && slot.HashByteLen > 0)
                {
                    stepHash.AppendData(slot.ScalarHashBytes.AsSpan(0, slot.HashByteLen));
                }

                if (buildEntries && slot.EntryCount > 0)
                {
                    Array.Copy(slot.ScalarEntries!, 0, scalarEntries, posStart, slot.EntryCount);
                }
            }
        }
        else
        {
            int workerCount = Math.Min(effWorkers, numScalarBlocks);
            int slotCount = Math.Min(numScalarBlocks, workerCount + 2);
            Ev02EvalBlockSlot[] slots = workspace.EnsureSlots(slotCount);
            bool[] blockReady = workspace.EnsureBlockReadyFlags(numScalarBlocks);

            for (int s = 0; s < slotCount; s++)
            {
                if (stepHash is not null)
                {
                    slots[s].EnsureScalarHashBuffer(ScalarBlockSize * Ev02PerUpdateConsumptionTracker.ScalarStepRecordBytes);
                }

                if (buildEntries)
                {
                    slots[s].EnsureScalarEntries(ScalarBlockSize);
                }
            }

            object sync = new();
            int nextBlock = 0;
            int nextToReduce = 0;
            bool cancelled = false;
            ExceptionDispatchInfo? workerError = null;

            var tasks = new Task[workerCount];
            for (int w = 0; w < workerCount; w++)
            {
                tasks[w] = Task.Run(() =>
                {
                    try
                    {
                        while (true)
                        {
                            int b;
                            lock (sync)
                            {
                                while (nextBlock - nextToReduce >= slotCount && !cancelled)
                                {
                                    Monitor.Wait(sync);
                                }

                                if (cancelled || nextBlock >= numScalarBlocks)
                                {
                                    return;
                                }

                                b = nextBlock++;
                            }

                            int posStart = b * ScalarBlockSize;
                            int posEnd = Math.Min(posStart + ScalarBlockSize, scalarCount);
                            Ev02EvalBlockSlot slot = slots[b % slotCount];
                            EvaluateScalarRangeIntoSlot(
                                weights, scalars, scalarOrder, scalarStart, posStart, posEnd,
                                scalarTransformsByOrigIdx, scalarTransformsByPos,
                                allScalarKeysUnique, fullBatchRepeatByOrigIdx, sliceRepeatByPos,
                                hasClip, clipLimit, scalarTransformIndices,
                                slot, writeHashBytes: stepHash is not null, buildEntries: buildEntries);

                            lock (sync)
                            {
                                blockReady[b] = true;
                                if (b == nextToReduce)
                                {
                                    Monitor.PulseAll(sync);
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        lock (sync)
                        {
                            workerError ??= ExceptionDispatchInfo.Capture(ex);
                            cancelled = true;
                            Monitor.PulseAll(sync);
                        }
                    }
                });
            }

            // Main thread reduces blocks in strict ascending order 0 .. numScalarBlocks - 1,
            // overlapping SIMD grad reduction + SHA-256 hashing with parallel worker compute.
            for (int b = 0; b < numScalarBlocks; b++)
            {
                lock (sync)
                {
                    while (!blockReady[b] && !cancelled)
                    {
                        Monitor.Wait(sync);
                    }

                    if (cancelled)
                    {
                        break;
                    }
                }

                Ev02EvalBlockSlot slot = slots[b % slotCount];
                AccumulateGrad(grad, slot.Grad, copyInsteadOfAdd: b == 0);
                AccumulateTouched(scalarTouched, slot.Touched, copyInsteadOfOr: b == 0);
                loss += slot.Loss;
                zeroUpdateScalars += slot.ZeroUpdateScalarRows;

                if (stepHash is not null && slot.HashByteLen > 0)
                {
                    stepHash.AppendData(slot.ScalarHashBytes.AsSpan(0, slot.HashByteLen));
                }

                if (buildEntries && slot.EntryCount > 0)
                {
                    Array.Copy(slot.ScalarEntries!, 0, scalarEntries, b * ScalarBlockSize, slot.EntryCount);
                }

                lock (sync)
                {
                    nextToReduce = b + 1;
                    Monitor.PulseAll(sync);
                }
            }

            Task.WaitAll(tasks);
            workerError?.Throw();
        }

        // ---------------------------------------------------------------------
        // 2. Sibling pair terms: fixed deterministic blocks of GroupBlockSize (256)
        // ---------------------------------------------------------------------
        int numGroupBlocks = groupCount == 0 ? 0 : (groupCount + GroupBlockSize - 1) / GroupBlockSize;
        if (numGroupBlocks == 0)
        {
            Array.Clear(pairTouched);
        }
        else if (numGroupBlocks == 1)
        {
            Array.Clear(pairTouched);
            EvaluateGroupRangeSingleBlock(
                weights, groups, groupOrder, groupStart, 0, groupCount,
                groupTransformsByOrigIdx, groupTransformsByPos,
                hasClip, clipLimit, groupTransformData,
                grad, pairTouched,
                stepHash, workspace,
                buildEntries ? groupEntries : null,
                ref loss, out long gZeroGroups, out long gZeroPairs, out long gRelPairs);
            zeroPairGroups += gZeroGroups;
            zeroUpdatePairs += gZeroPairs;
            totalReliablePairs += gRelPairs;
        }
        else if (effWorkers == 1)
        {
            Ev02EvalBlockSlot slot = workspace.EnsureSlots(1)[0];
            if (buildEntries)
            {
                slot.EnsureGroupEntries(GroupBlockSize);
            }

            for (int b = 0; b < numGroupBlocks; b++)
            {
                int posStart = b * GroupBlockSize;
                int posEnd = Math.Min(posStart + GroupBlockSize, groupCount);
                EvaluateGroupRangeIntoSlot(
                    weights, groups, groupOrder, groupStart, posStart, posEnd,
                    groupTransformsByOrigIdx, groupTransformsByPos,
                    hasClip, clipLimit, groupTransformData,
                    slot, writeHashBytes: stepHash is not null, buildEntries: buildEntries);

                AccumulateGrad(grad, slot.Grad, copyInsteadOfAdd: false);
                AccumulateTouched(pairTouched, slot.Touched, copyInsteadOfOr: b == 0);
                loss += slot.Loss;
                zeroPairGroups += slot.ZeroPairGroups;
                zeroUpdatePairs += slot.ZeroUpdatePairs;
                totalReliablePairs += slot.ReliablePairs;

                if (stepHash is not null && slot.HashByteLen > 0)
                {
                    stepHash.AppendData(slot.GroupHashBytes.AsSpan(0, slot.HashByteLen));
                }

                if (buildEntries && slot.EntryCount > 0)
                {
                    Array.Copy(slot.GroupEntries!, 0, groupEntries, posStart, slot.EntryCount);
                }
            }
        }
        else
        {
            int workerCount = Math.Min(effWorkers, numGroupBlocks);
            int slotCount = Math.Min(numGroupBlocks, workerCount + 2);
            Ev02EvalBlockSlot[] slots = workspace.EnsureSlots(slotCount);
            bool[] blockReady = workspace.EnsureBlockReadyFlags(numGroupBlocks);

            if (buildEntries)
            {
                for (int s = 0; s < slotCount; s++)
                {
                    slots[s].EnsureGroupEntries(GroupBlockSize);
                }
            }

            object sync = new();
            int nextBlock = 0;
            int nextToReduce = 0;
            bool cancelled = false;
            ExceptionDispatchInfo? workerError = null;

            var tasks = new Task[workerCount];
            for (int w = 0; w < workerCount; w++)
            {
                tasks[w] = Task.Run(() =>
                {
                    try
                    {
                        while (true)
                        {
                            int b;
                            lock (sync)
                            {
                                while (nextBlock - nextToReduce >= slotCount && !cancelled)
                                {
                                    Monitor.Wait(sync);
                                }

                                if (cancelled || nextBlock >= numGroupBlocks)
                                {
                                    return;
                                }

                                b = nextBlock++;
                            }

                            int posStart = b * GroupBlockSize;
                            int posEnd = Math.Min(posStart + GroupBlockSize, groupCount);
                            Ev02EvalBlockSlot slot = slots[b % slotCount];
                            EvaluateGroupRangeIntoSlot(
                                weights, groups, groupOrder, groupStart, posStart, posEnd,
                                groupTransformsByOrigIdx, groupTransformsByPos,
                                hasClip, clipLimit, groupTransformData,
                                slot, writeHashBytes: stepHash is not null, buildEntries: buildEntries);

                            lock (sync)
                            {
                                blockReady[b] = true;
                                if (b == nextToReduce)
                                {
                                    Monitor.PulseAll(sync);
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        lock (sync)
                        {
                            workerError ??= ExceptionDispatchInfo.Capture(ex);
                            cancelled = true;
                            Monitor.PulseAll(sync);
                        }
                    }
                });
            }

            for (int b = 0; b < numGroupBlocks; b++)
            {
                lock (sync)
                {
                    while (!blockReady[b] && !cancelled)
                    {
                        Monitor.Wait(sync);
                    }

                    if (cancelled)
                    {
                        break;
                    }
                }

                Ev02EvalBlockSlot slot = slots[b % slotCount];
                AccumulateGrad(grad, slot.Grad, copyInsteadOfAdd: false);
                AccumulateTouched(pairTouched, slot.Touched, copyInsteadOfOr: b == 0);
                loss += slot.Loss;
                zeroPairGroups += slot.ZeroPairGroups;
                zeroUpdatePairs += slot.ZeroUpdatePairs;
                totalReliablePairs += slot.ReliablePairs;

                if (stepHash is not null && slot.HashByteLen > 0)
                {
                    stepHash.AppendData(slot.GroupHashBytes.AsSpan(0, slot.HashByteLen));
                }

                if (buildEntries && slot.EntryCount > 0)
                {
                    Array.Copy(slot.GroupEntries!, 0, groupEntries, b * GroupBlockSize, slot.EntryCount);
                }

                lock (sync)
                {
                    nextToReduce = b + 1;
                    Monitor.PulseAll(sync);
                }
            }

            Task.WaitAll(tasks);
            workerError?.Throw();
        }

        // ---------------------------------------------------------------------
        // 3. Combine anyTouched, apply L2 prior, count pair-only touches, and compute global L2 norm
        //    (single sequential pass in strict 0..P-1 order -> ~0.25 ms, 100% bit-identical).
        // ---------------------------------------------------------------------
        bool isDense = updateMode == Ev02UpdateMode.DenseAdamW;
        long pairOnlyCount = 0;
        double normSq = 0.0;

        for (int j = 0; j < parameterCount; j++)
        {
            bool st = scalarTouched[j];
            bool pt = pairTouched[j];
            bool at = st | pt;
            anyTouched[j] = at;

            if (pt && !st)
            {
                pairOnlyCount++;
            }

            if (l2Prior > 0.0)
            {
                double wj = weights[j];
                loss += 0.5 * l2Prior * wj * wj;
                if (isDense || at)
                {
                    grad[j] += l2Prior * wj;
                }
            }

            if (isDense || at)
            {
                double gj = grad[j];
                normSq += gj * gj;
            }
        }

        double preClipNorm = Math.Sqrt(normSq);
        bool wasClipped = false;
        if (gradClipNorm.HasValue && preClipNorm > gradClipNorm.Value)
        {
            double scale = gradClipNorm.Value / preClipNorm;
            for (int j = 0; j < parameterCount; j++)
            {
                if (isDense || anyTouched[j])
                {
                    grad[j] *= scale;
                }
            }

            wasClipped = true;
        }

        reliablePairsCount = totalReliablePairs;

        return new Ev02BatchEvalResult(
            Loss: loss,
            Gradient: grad,
            ScalarTouched: scalarTouched,
            PairTouched: pairTouched,
            AnyTouched: anyTouched,
            ZeroUpdateScalarRows: zeroUpdateScalars,
            ZeroPairGroups: zeroPairGroups,
            ZeroUpdatePairs: zeroUpdatePairs,
            PairOnlyTouchedIndices: pairOnlyCount,
            PreClipGradNorm: preClipNorm,
            WasGradClipped: wasClipped,
            ScalarEntries: scalarEntries,
            GroupEntries: groupEntries);
    }

    private static void EvaluateScalarRangeSingleBlock(
        double[] weights,
        Ev02PackedScalarDataset scalars,
        int[]? scalarOrder,
        int scalarStart,
        int posStart,
        int posEnd,
        byte[]? scalarTransformsByOrigIdx,
        int[]? scalarTransformsByPos,
        bool allScalarKeysUnique,
        int[]? fullBatchRepeatByOrigIdx,
        int[]? sliceRepeatByPos,
        bool hasClip,
        double clipLimit,
        Func<Ev02ScalarExample, int, int[]>? scalarTransformIndices,
        double[] grad,
        bool[] touched,
        IncrementalHash? stepHash,
        byte[] hashBuf,
        Ev02ScalarStepEntry[]? scalarEntries,
        out double loss,
        out long zeroUpdateScalars)
    {
        Ev02PackedScalarMeta[] metaArr = scalars.Meta;
        int[] flatFeats = scalars.FeatureIndices;
        int fixedStride = scalars.FixedFeatureStride;
        int[]? featOffsets = scalars.FeatureOffsets;
        Ev02ScalarExample[]? srcExamples = scalars.SourceExamples;

        double localLoss = 0.0;
        long localZero = 0;
        int hashPos = 0;
        const int recBytes = Ev02PerUpdateConsumptionTracker.ScalarStepRecordBytes;

        for (int pos = posStart; pos < posEnd; pos++)
        {
            int origIdx = scalarOrder is not null ? scalarOrder[scalarStart + pos] : pos;
            ref readonly Ev02PackedScalarMeta m = ref metaArr[origIdx];

            int sym = scalarTransformsByOrigIdx is not null
                ? scalarTransformsByOrigIdx[origIdx]
                : scalarTransformsByPos is not null
                    ? scalarTransformsByPos[pos]
                    : 0;

            ReadOnlySpan<int> feat;
            if (sym != 0 && scalarTransformIndices is not null && srcExamples is not null)
            {
                feat = scalarTransformIndices(srcExamples[origIdx], sym);
            }
            else if (fixedStride > 0)
            {
                feat = flatFeats.AsSpan(origIdx * fixedStride, fixedStride);
            }
            else if (featOffsets is not null)
            {
                int off = featOffsets[origIdx];
                feat = flatFeats.AsSpan(off, featOffsets[origIdx + 1] - off);
            }
            else
            {
                feat = ReadOnlySpan<int>.Empty;
            }

            double rawPred = m.BasePredDiscs;
            for (int f = 0; f < feat.Length; f++)
            {
                rawPred += weights[feat[f]];
            }

            double pred = hasClip ? Math.Clamp(rawPred, -clipLimit, clipLimit) : rawPred;
            double diff = pred - m.TargetDiscs;
            double w = m.Weight;
            if (w > 0.0)
            {
                localLoss += 0.5 * w * diff * diff;
            }

            bool insideClamp = !hasClip || (rawPred >= -clipLimit && rawPred <= clipLimit);
            bool contributed = w > 0.0 && feat.Length > 0 && insideClamp;
            if (!contributed)
            {
                localZero++;
            }

            if (w > 0.0 && insideClamp)
            {
                double gPred = w * diff;
                for (int f = 0; f < feat.Length; f++)
                {
                    int idx = feat[f];
                    grad[idx] += gPred;
                    touched[idx] = true;
                }
            }

            int rep = allScalarKeysUnique
                ? 1
                : sliceRepeatByPos is not null
                    ? sliceRepeatByPos[pos]
                    : fullBatchRepeatByOrigIdx![origIdx];

            if (stepHash is not null)
            {
                if (hashPos + recBytes > hashBuf.Length)
                {
                    stepHash.AppendData(hashBuf.AsSpan(0, hashPos));
                    hashPos = 0;
                }

                Ev02PerUpdateConsumptionTracker.WriteScalarStepRecord(
                    hashBuf.AsSpan(hashPos, recBytes),
                    m.DirIdx, m.ShardIdx, m.OriginalRowIdx, m.StageDest,
                    sym, rep, m.TargetDiscs, w, contributed);
                hashPos += recBytes;
            }

            if (scalarEntries is not null)
            {
                scalarEntries[pos] = new Ev02ScalarStepEntry(
                    m.DirIdx, m.ShardIdx, m.OriginalRowIdx, m.StageDest,
                    sym, rep, m.TargetDiscs, w, contributed);
            }
        }

        if (stepHash is not null && hashPos > 0)
        {
            stepHash.AppendData(hashBuf.AsSpan(0, hashPos));
        }

        loss = localLoss;
        zeroUpdateScalars = localZero;
    }

    private static void EvaluateScalarRangeIntoSlot(
        double[] weights,
        Ev02PackedScalarDataset scalars,
        int[]? scalarOrder,
        int scalarStart,
        int posStart,
        int posEnd,
        byte[]? scalarTransformsByOrigIdx,
        int[]? scalarTransformsByPos,
        bool allScalarKeysUnique,
        int[]? fullBatchRepeatByOrigIdx,
        int[]? sliceRepeatByPos,
        bool hasClip,
        double clipLimit,
        Func<Ev02ScalarExample, int, int[]>? scalarTransformIndices,
        Ev02EvalBlockSlot slot,
        bool writeHashBytes,
        bool buildEntries)
    {
        double[] grad = slot.Grad;
        bool[] touched = slot.Touched;
        Array.Clear(grad);
        Array.Clear(touched);

        Ev02PackedScalarMeta[] metaArr = scalars.Meta;
        int[] flatFeats = scalars.FeatureIndices;
        int fixedStride = scalars.FixedFeatureStride;
        int[]? featOffsets = scalars.FeatureOffsets;
        Ev02ScalarExample[]? srcExamples = scalars.SourceExamples;
        byte[]? hashBuf = writeHashBytes ? slot.ScalarHashBytes : null;
        Ev02ScalarStepEntry[]? entries = buildEntries ? slot.ScalarEntries : null;

        double localLoss = 0.0;
        long localZero = 0;
        int hashPos = 0;
        int entryPos = 0;
        const int recBytes = Ev02PerUpdateConsumptionTracker.ScalarStepRecordBytes;

        bool fastUniformNoTransform = fixedStride > 0
            && scalarTransformsByOrigIdx is null
            && scalarTransformsByPos is null
            && scalarTransformIndices is null;

        if (fastUniformNoTransform)
        {
            // Hot path for all EV-02 stello16+mob2d (stride=67) and F16 (stride=16) fits.
            for (int pos = posStart; pos < posEnd; pos++)
            {
                int origIdx = scalarOrder is not null ? scalarOrder[scalarStart + pos] : pos;
                ref readonly Ev02PackedScalarMeta m = ref metaArr[origIdx];

                ReadOnlySpan<int> feat = flatFeats.AsSpan(origIdx * fixedStride, fixedStride);
                double rawPred = m.BasePredDiscs;
                for (int f = 0; f < feat.Length; f++)
                {
                    rawPred += weights[feat[f]];
                }

                double pred = hasClip ? Math.Clamp(rawPred, -clipLimit, clipLimit) : rawPred;
                double diff = pred - m.TargetDiscs;
                double w = m.Weight;
                if (w > 0.0)
                {
                    localLoss += 0.5 * w * diff * diff;
                }

                bool insideClamp = !hasClip || (rawPred >= -clipLimit && rawPred <= clipLimit);
                bool contributed = w > 0.0 && insideClamp;
                if (!contributed)
                {
                    localZero++;
                }
                else
                {
                    double gPred = w * diff;
                    for (int f = 0; f < feat.Length; f++)
                    {
                        int idx = feat[f];
                        grad[idx] += gPred;
                        touched[idx] = true;
                    }
                }

                int rep = allScalarKeysUnique
                    ? 1
                    : sliceRepeatByPos is not null
                        ? sliceRepeatByPos[pos]
                        : fullBatchRepeatByOrigIdx![origIdx];

                if (hashBuf is not null)
                {
                    Ev02PerUpdateConsumptionTracker.WriteScalarStepRecord(
                        hashBuf.AsSpan(hashPos, recBytes),
                        m.DirIdx, m.ShardIdx, m.OriginalRowIdx, m.StageDest,
                        0, rep, m.TargetDiscs, w, contributed);
                    hashPos += recBytes;
                }

                if (entries is not null)
                {
                    entries[entryPos++] = new Ev02ScalarStepEntry(
                        m.DirIdx, m.ShardIdx, m.OriginalRowIdx, m.StageDest,
                        0, rep, m.TargetDiscs, w, contributed);
                }
            }
        }
        else
        {
            for (int pos = posStart; pos < posEnd; pos++)
            {
                int origIdx = scalarOrder is not null ? scalarOrder[scalarStart + pos] : pos;
                ref readonly Ev02PackedScalarMeta m = ref metaArr[origIdx];

                int sym = scalarTransformsByOrigIdx is not null
                    ? scalarTransformsByOrigIdx[origIdx]
                    : scalarTransformsByPos is not null
                        ? scalarTransformsByPos[pos]
                        : 0;

                ReadOnlySpan<int> feat;
                if (sym != 0 && scalarTransformIndices is not null && srcExamples is not null)
                {
                    feat = scalarTransformIndices(srcExamples[origIdx], sym);
                }
                else if (fixedStride > 0)
                {
                    feat = flatFeats.AsSpan(origIdx * fixedStride, fixedStride);
                }
                else if (featOffsets is not null)
                {
                    int off = featOffsets[origIdx];
                    feat = flatFeats.AsSpan(off, featOffsets[origIdx + 1] - off);
                }
                else
                {
                    feat = ReadOnlySpan<int>.Empty;
                }

                double rawPred = m.BasePredDiscs;
                for (int f = 0; f < feat.Length; f++)
                {
                    rawPred += weights[feat[f]];
                }

                double pred = hasClip ? Math.Clamp(rawPred, -clipLimit, clipLimit) : rawPred;
                double diff = pred - m.TargetDiscs;
                double w = m.Weight;
                if (w > 0.0)
                {
                    localLoss += 0.5 * w * diff * diff;
                }

                bool insideClamp = !hasClip || (rawPred >= -clipLimit && rawPred <= clipLimit);
                bool contributed = w > 0.0 && feat.Length > 0 && insideClamp;
                if (!contributed)
                {
                    localZero++;
                }

                if (w > 0.0 && insideClamp)
                {
                    double gPred = w * diff;
                    for (int f = 0; f < feat.Length; f++)
                    {
                        int idx = feat[f];
                        grad[idx] += gPred;
                        touched[idx] = true;
                    }
                }

                int rep = allScalarKeysUnique
                    ? 1
                    : sliceRepeatByPos is not null
                        ? sliceRepeatByPos[pos]
                        : fullBatchRepeatByOrigIdx![origIdx];

                if (hashBuf is not null)
                {
                    Ev02PerUpdateConsumptionTracker.WriteScalarStepRecord(
                        hashBuf.AsSpan(hashPos, recBytes),
                        m.DirIdx, m.ShardIdx, m.OriginalRowIdx, m.StageDest,
                        sym, rep, m.TargetDiscs, w, contributed);
                    hashPos += recBytes;
                }

                if (entries is not null)
                {
                    entries[entryPos++] = new Ev02ScalarStepEntry(
                        m.DirIdx, m.ShardIdx, m.OriginalRowIdx, m.StageDest,
                        sym, rep, m.TargetDiscs, w, contributed);
                }
            }
        }

        slot.Loss = localLoss;
        slot.ZeroUpdateScalarRows = localZero;
        slot.HashByteLen = hashPos;
        slot.EntryCount = entryPos;
    }

    private static void EvaluateGroupRangeSingleBlock(
        double[] weights,
        Ev02PackedGroupDataset groups,
        int[]? groupOrder,
        int groupStart,
        int posStart,
        int posEnd,
        byte[]? groupTransformsByOrigIdx,
        int[]? groupTransformsByPos,
        bool hasClip,
        double clipLimit,
        Func<Ev02ParentGroupExample, int, (ulong ParentOwn, ulong ParentOpp, byte[] ChildSquares, int[][] ChildFeatures)>? groupTransformData,
        double[] grad,
        bool[] pairTouched,
        IncrementalHash? stepHash,
        Ev02EvalWorkspace workspace,
        Ev02GroupStepEntry[]? groupEntries,
        ref double loss,
        out long zeroPairGroups,
        out long zeroUpdatePairs,
        out long reliablePairs)
    {
        Ev02PackedGroupMeta[] metaArr = groups.Meta;
        int[] groupChildOffsets = groups.GroupChildOffsets;
        int[] groupPairOffsets = groups.GroupPairOffsets;
        double[] childBasePreds = groups.ChildBasePredDiscs;
        Ev02LocalPair[] flatPairs = groups.Pairs;
        byte[] pairHasNetDiff = groups.PairHasNetDiff;
        Ev02ParentGroupExample[]? srcGroups = groups.SourceGroups;

        double localLoss = loss;
        long localZeroGroups = 0;
        long localZeroPairs = 0;
        long localRelPairs = 0;

        byte[] hashBuf = workspace.SingleBlockHashBuf;
        int hashPos = 0;
        const int gHdrBytes = Ev02PerUpdateConsumptionTracker.GroupStepHeaderBytes;
        const int pRecBytes = Ev02PerUpdateConsumptionTracker.PairStepRecordBytes;

        Span<double> stackChildPred = stackalloc double[64];
        Span<bool> stackChildInside = stackalloc bool[64];

        for (int pos = posStart; pos < posEnd; pos++)
        {
            int origIdx = groupOrder is not null ? groupOrder[groupStart + pos] : pos;
            ref readonly Ev02PackedGroupMeta gm = ref metaArr[origIdx];

            int sym = groupTransformsByOrigIdx is not null
                ? groupTransformsByOrigIdx[origIdx]
                : groupTransformsByPos is not null
                    ? groupTransformsByPos[pos]
                    : 0;

            int cBase = groupChildOffsets[origIdx];
            int cEnd = groupChildOffsets[origIdx + 1];
            int childCount = cEnd - cBase;
            int pBase = groupPairOffsets[origIdx];
            int pEnd = groupPairOffsets[origIdx + 1];
            int pairCount = pEnd - pBase;

            ulong pOwn = gm.ParentOwn;
            ulong pOpp = gm.ParentOpp;
            byte[] cSquares = gm.ChildSquares;
            int[][]? transformedChildFeats = null;

            if (sym != 0 && groupTransformData is not null && srcGroups is not null)
            {
                (pOwn, pOpp, cSquares, transformedChildFeats) = groupTransformData(srcGroups[origIdx], sym);
                childCount = transformedChildFeats.Length;
            }

            Span<double> childPred = childCount <= 64 ? stackChildPred[..childCount] : new double[childCount];
            Span<bool> childInside = childCount <= 64 ? stackChildInside[..childCount] : new bool[childCount];

            for (int c = 0; c < childCount; c++)
            {
                double p = childBasePreds[cBase + c];
                ReadOnlySpan<int> cf = transformedChildFeats is not null
                    ? transformedChildFeats[c]
                    : groups.GetChildFeatureSpan(cBase + c);
                for (int f = 0; f < cf.Length; f++)
                {
                    p += weights[cf[f]];
                }

                childPred[c] = hasClip ? Math.Clamp(p, -clipLimit, clipLimit) : p;
                childInside[c] = !hasClip || (p >= -clipLimit && p <= clipLimit);
            }

            if (pairCount == 0)
            {
                localZeroGroups++;
            }

            localRelPairs += pairCount;
            int nonZeroDiffPairsInGroup = 0;
            Ev02PairStepEntry[]? pairEntries = groupEntries is not null ? new Ev02PairStepEntry[pairCount] : null;

            for (int pi = 0; pi < pairCount; pi++)
            {
                Ev02LocalPair pair = flatPairs[pBase + pi];
                if (pairEntries is not null)
                {
                    pairEntries[pi] = new Ev02PairStepEntry(pair.LocalA, pair.LocalB, pair.DiffTarget, pair.Lambda);
                }

                ReadOnlySpan<int> fA = transformedChildFeats is not null
                    ? transformedChildFeats[pair.LocalA]
                    : groups.GetChildFeatureSpan(cBase + pair.LocalA);
                ReadOnlySpan<int> fB = transformedChildFeats is not null
                    ? transformedChildFeats[pair.LocalB]
                    : groups.GetChildFeatureSpan(cBase + pair.LocalB);

                bool anyNetDiff = transformedChildFeats is not null
                    ? Ev02PackedGroupDataset.HasNetFeatureDiff(fA, fB)
                    : pairHasNetDiff[pBase + pi] != 0;

                if (pair.Lambda > 0.0)
                {
                    double diff = (childPred[pair.LocalA] - childPred[pair.LocalB]) - pair.DiffTarget;
                    localLoss += 0.5 * pair.Lambda * diff * diff;

                    bool gAOk = childInside[pair.LocalA];
                    bool gBOk = childInside[pair.LocalB];
                    if (anyNetDiff && (gAOk || gBOk))
                    {
                        nonZeroDiffPairsInGroup++;
                    }
                    else
                    {
                        localZeroPairs++;
                    }

                    if (gAOk)
                    {
                        double gA = pair.Lambda * diff;
                        for (int f = 0; f < fA.Length; f++)
                        {
                            int idx = fA[f];
                            grad[idx] += gA;
                            pairTouched[idx] = true;
                        }
                    }

                    if (gBOk)
                    {
                        double gB = -pair.Lambda * diff;
                        for (int f = 0; f < fB.Length; f++)
                        {
                            int idx = fB[f];
                            grad[idx] += gB;
                            pairTouched[idx] = true;
                        }
                    }
                }
                else
                {
                    localZeroPairs++;
                }
            }

            if (stepHash is not null)
            {
                int needed = gHdrBytes + cSquares.Length;
                if (hashPos + needed > hashBuf.Length)
                {
                    if (hashPos > 0)
                    {
                        stepHash.AppendData(hashBuf.AsSpan(0, hashPos));
                        hashPos = 0;
                    }

                    if (needed > hashBuf.Length)
                    {
                        hashBuf = new byte[Math.Max(hashBuf.Length * 2, needed)];
                        workspace.SingleBlockHashBuf = hashBuf;
                    }
                }

                Ev02PerUpdateConsumptionTracker.WriteGroupStepHeader(
                    hashBuf.AsSpan(hashPos, gHdrBytes),
                    gm.DirIdx, gm.ShardIdx, gm.OriginalGroupIdx, gm.StageDest, sym,
                    pOwn, pOpp, cSquares.Length, pairCount, nonZeroDiffPairsInGroup);
                hashPos += gHdrBytes;
                cSquares.CopyTo(hashBuf, hashPos);
                hashPos += cSquares.Length;

                for (int pi = 0; pi < pairCount; pi++)
                {
                    if (hashPos + pRecBytes > hashBuf.Length)
                    {
                        stepHash.AppendData(hashBuf.AsSpan(0, hashPos));
                        hashPos = 0;
                    }

                    Ev02LocalPair pair = flatPairs[pBase + pi];
                    Ev02PerUpdateConsumptionTracker.WritePairStepRecord(
                        hashBuf.AsSpan(hashPos, pRecBytes),
                        pair.LocalA, pair.LocalB, pair.DiffTarget, pair.Lambda);
                    hashPos += pRecBytes;
                }
            }

            if (groupEntries is not null)
            {
                groupEntries[pos] = new Ev02GroupStepEntry(
                    gm.DirIdx, gm.ShardIdx, gm.OriginalGroupIdx, gm.StageDest, sym,
                    pOwn, pOpp, cSquares, pairEntries!, nonZeroDiffPairsInGroup);
            }
        }

        if (stepHash is not null && hashPos > 0)
        {
            stepHash.AppendData(hashBuf.AsSpan(0, hashPos));
        }

        loss = localLoss;
        zeroPairGroups = localZeroGroups;
        zeroUpdatePairs = localZeroPairs;
        reliablePairs = localRelPairs;
    }

    private static void EvaluateGroupRangeIntoSlot(
        double[] weights,
        Ev02PackedGroupDataset groups,
        int[]? groupOrder,
        int groupStart,
        int posStart,
        int posEnd,
        byte[]? groupTransformsByOrigIdx,
        int[]? groupTransformsByPos,
        bool hasClip,
        double clipLimit,
        Func<Ev02ParentGroupExample, int, (ulong ParentOwn, ulong ParentOpp, byte[] ChildSquares, int[][] ChildFeatures)>? groupTransformData,
        Ev02EvalBlockSlot slot,
        bool writeHashBytes,
        bool buildEntries)
    {
        double[] grad = slot.Grad;
        bool[] pairTouched = slot.Touched;
        Array.Clear(grad);
        Array.Clear(pairTouched);

        Ev02PackedGroupMeta[] metaArr = groups.Meta;
        int[] groupChildOffsets = groups.GroupChildOffsets;
        int[] groupPairOffsets = groups.GroupPairOffsets;
        double[] childBasePreds = groups.ChildBasePredDiscs;
        Ev02LocalPair[] flatPairs = groups.Pairs;
        byte[] pairHasNetDiff = groups.PairHasNetDiff;
        Ev02ParentGroupExample[]? srcGroups = groups.SourceGroups;
        Ev02GroupStepEntry[]? entries = buildEntries ? slot.GroupEntries : null;

        const int gHdrBytes = Ev02PerUpdateConsumptionTracker.GroupStepHeaderBytes;
        const int pRecBytes = Ev02PerUpdateConsumptionTracker.PairStepRecordBytes;

        byte[]? hashBuf = null;
        if (writeHashBytes)
        {
            int totalBytesNeeded = 0;
            for (int pos = posStart; pos < posEnd; pos++)
            {
                int origIdx = groupOrder is not null ? groupOrder[groupStart + pos] : pos;
                int pCount = groupPairOffsets[origIdx + 1] - groupPairOffsets[origIdx];
                totalBytesNeeded += gHdrBytes + metaArr[origIdx].ChildSquares.Length + pCount * pRecBytes;
            }

            hashBuf = slot.EnsureGroupHashBuffer(totalBytesNeeded);
        }

        double localLoss = 0.0;
        long localZeroGroups = 0;
        long localZeroPairs = 0;
        long localRelPairs = 0;
        int hashPos = 0;
        int entryPos = 0;

        Span<double> stackChildPred = stackalloc double[64];
        Span<bool> stackChildInside = stackalloc bool[64];

        for (int pos = posStart; pos < posEnd; pos++)
        {
            int origIdx = groupOrder is not null ? groupOrder[groupStart + pos] : pos;
            ref readonly Ev02PackedGroupMeta gm = ref metaArr[origIdx];

            int sym = groupTransformsByOrigIdx is not null
                ? groupTransformsByOrigIdx[origIdx]
                : groupTransformsByPos is not null
                    ? groupTransformsByPos[pos]
                    : 0;

            int cBase = groupChildOffsets[origIdx];
            int cEnd = groupChildOffsets[origIdx + 1];
            int childCount = cEnd - cBase;
            int pBase = groupPairOffsets[origIdx];
            int pEnd = groupPairOffsets[origIdx + 1];
            int pairCount = pEnd - pBase;

            ulong pOwn = gm.ParentOwn;
            ulong pOpp = gm.ParentOpp;
            byte[] cSquares = gm.ChildSquares;
            int[][]? transformedChildFeats = null;

            if (sym != 0 && groupTransformData is not null && srcGroups is not null)
            {
                (pOwn, pOpp, cSquares, transformedChildFeats) = groupTransformData(srcGroups[origIdx], sym);
                childCount = transformedChildFeats.Length;
            }

            Span<double> childPred = childCount <= 64 ? stackChildPred[..childCount] : new double[childCount];
            Span<bool> childInside = childCount <= 64 ? stackChildInside[..childCount] : new bool[childCount];

            for (int c = 0; c < childCount; c++)
            {
                double p = childBasePreds[cBase + c];
                ReadOnlySpan<int> cf = transformedChildFeats is not null
                    ? transformedChildFeats[c]
                    : groups.GetChildFeatureSpan(cBase + c);
                for (int f = 0; f < cf.Length; f++)
                {
                    p += weights[cf[f]];
                }

                childPred[c] = hasClip ? Math.Clamp(p, -clipLimit, clipLimit) : p;
                childInside[c] = !hasClip || (p >= -clipLimit && p <= clipLimit);
            }

            if (pairCount == 0)
            {
                localZeroGroups++;
            }

            localRelPairs += pairCount;
            int nonZeroDiffPairsInGroup = 0;
            Ev02PairStepEntry[]? pairEntries = entries is not null ? new Ev02PairStepEntry[pairCount] : null;

            for (int pi = 0; pi < pairCount; pi++)
            {
                Ev02LocalPair pair = flatPairs[pBase + pi];
                if (pairEntries is not null)
                {
                    pairEntries[pi] = new Ev02PairStepEntry(pair.LocalA, pair.LocalB, pair.DiffTarget, pair.Lambda);
                }

                ReadOnlySpan<int> fA = transformedChildFeats is not null
                    ? transformedChildFeats[pair.LocalA]
                    : groups.GetChildFeatureSpan(cBase + pair.LocalA);
                ReadOnlySpan<int> fB = transformedChildFeats is not null
                    ? transformedChildFeats[pair.LocalB]
                    : groups.GetChildFeatureSpan(cBase + pair.LocalB);

                bool anyNetDiff = transformedChildFeats is not null
                    ? Ev02PackedGroupDataset.HasNetFeatureDiff(fA, fB)
                    : pairHasNetDiff[pBase + pi] != 0;

                if (pair.Lambda > 0.0)
                {
                    double diff = (childPred[pair.LocalA] - childPred[pair.LocalB]) - pair.DiffTarget;
                    localLoss += 0.5 * pair.Lambda * diff * diff;

                    bool gAOk = childInside[pair.LocalA];
                    bool gBOk = childInside[pair.LocalB];
                    if (anyNetDiff && (gAOk || gBOk))
                    {
                        nonZeroDiffPairsInGroup++;
                    }
                    else
                    {
                        localZeroPairs++;
                    }

                    if (gAOk)
                    {
                        double gA = pair.Lambda * diff;
                        for (int f = 0; f < fA.Length; f++)
                        {
                            int idx = fA[f];
                            grad[idx] += gA;
                            pairTouched[idx] = true;
                        }
                    }

                    if (gBOk)
                    {
                        double gB = -pair.Lambda * diff;
                        for (int f = 0; f < fB.Length; f++)
                        {
                            int idx = fB[f];
                            grad[idx] += gB;
                            pairTouched[idx] = true;
                        }
                    }
                }
                else
                {
                    localZeroPairs++;
                }
            }

            if (hashBuf is not null)
            {
                int needed = hashPos + gHdrBytes + cSquares.Length + pairCount * pRecBytes;
                if (needed > hashBuf.Length)
                {
                    byte[] grown = new byte[Math.Max(hashBuf.Length * 2, needed)];
                    Buffer.BlockCopy(hashBuf, 0, grown, 0, hashPos);
                    slot.GroupHashBytes = grown;
                    hashBuf = grown;
                }

                Ev02PerUpdateConsumptionTracker.WriteGroupStepHeader(
                    hashBuf.AsSpan(hashPos, gHdrBytes),
                    gm.DirIdx, gm.ShardIdx, gm.OriginalGroupIdx, gm.StageDest, sym,
                    pOwn, pOpp, cSquares.Length, pairCount, nonZeroDiffPairsInGroup);
                hashPos += gHdrBytes;
                cSquares.CopyTo(hashBuf, hashPos);
                hashPos += cSquares.Length;

                for (int pi = 0; pi < pairCount; pi++)
                {
                    Ev02LocalPair pair = flatPairs[pBase + pi];
                    Ev02PerUpdateConsumptionTracker.WritePairStepRecord(
                        hashBuf.AsSpan(hashPos, pRecBytes),
                        pair.LocalA, pair.LocalB, pair.DiffTarget, pair.Lambda);
                    hashPos += pRecBytes;
                }
            }

            if (entries is not null)
            {
                entries[entryPos++] = new Ev02GroupStepEntry(
                    gm.DirIdx, gm.ShardIdx, gm.OriginalGroupIdx, gm.StageDest, sym,
                    pOwn, pOpp, cSquares, pairEntries!, nonZeroDiffPairsInGroup);
            }
        }

        slot.Loss = localLoss;
        slot.ZeroPairGroups = localZeroGroups;
        slot.ZeroUpdatePairs = localZeroPairs;
        slot.ReliablePairs = localRelPairs;
        slot.HashByteLen = hashPos;
        slot.EntryCount = entryPos;
    }

    private static void AccumulateGrad(double[] dstGrad, double[] srcGrad, bool copyInsteadOfAdd)
    {
        int len = dstGrad.Length;
        if (copyInsteadOfAdd)
        {
            Array.Copy(srcGrad, dstGrad, len);
            return;
        }

        int j = 0;
        if (Vector.IsHardwareAccelerated)
        {
            int vCount = Vector<double>.Count;
            int limit = len - vCount;
            for (; j <= limit; j += vCount)
            {
                var va = new Vector<double>(dstGrad, j);
                var vb = new Vector<double>(srcGrad, j);
                (va + vb).CopyTo(dstGrad, j);
            }
        }

        for (; j < len; j++)
        {
            dstGrad[j] += srcGrad[j];
        }
    }

    private static void AccumulateTouched(bool[] dstTouched, bool[] srcTouched, bool copyInsteadOfOr)
    {
        int len = dstTouched.Length;
        if (copyInsteadOfOr)
        {
            Array.Copy(srcTouched, dstTouched, len);
            return;
        }

        ReadOnlySpan<byte> srcB = MemoryMarshal.Cast<bool, byte>(srcTouched.AsSpan());
        Span<byte> dstB = MemoryMarshal.Cast<bool, byte>(dstTouched.AsSpan());
        int k = 0;
        if (Vector.IsHardwareAccelerated)
        {
            int vCount = Vector<byte>.Count;
            int limit = len - vCount;
            for (; k <= limit; k += vCount)
            {
                var va = new Vector<byte>(dstB.Slice(k, vCount));
                var vb = new Vector<byte>(srcB.Slice(k, vCount));
                (va | vb).CopyTo(dstB.Slice(k, vCount));
            }
        }

        for (; k < len; k++)
        {
            dstB[k] |= srcB[k];
        }
    }

    public static double EvaluateValidationMse(
        ReadOnlySpan<double> weights,
        ReadOnlySpan<Ev02ScalarExample> valExamples,
        double? clipPred,
        int workers = 1)
    {
        if (valExamples.Length == 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.EmptyRequiredCell,
                "VAL_EARLY_STOP validation set is empty.");
        }

        int n = valExamples.Length;
        double clipLimit = clipPred ?? double.PositiveInfinity;
        bool hasClip = clipPred.HasValue;

        if (n <= ValidationBlockSize)
        {
            double sqSum = 0.0;
            double wSum = 0.0;
            for (int i = 0; i < n; i++)
            {
                Ev02ScalarExample ex = valExamples[i];
                double p = ex.BasePredDiscs;
                int[] feat = ex.FeatureIndices;
                for (int f = 0; f < feat.Length; f++)
                {
                    p += weights[feat[f]];
                }

                if (hasClip)
                {
                    p = Math.Clamp(p, -clipLimit, clipLimit);
                }

                double d = p - ex.TargetDiscs;
                double rw = ex.Weight > 0.0 ? ex.Weight : 1.0;
                sqSum += rw * d * d;
                wSum += rw;
            }

            return sqSum / wSum;
        }

        Ev02PackedScalarDataset packed = Ev02PackedScalarDataset.FromExamples(valExamples);
        return EvaluateValidationMse(weights.ToArray(), packed, clipPred, workers);
    }

    internal static double EvaluateValidationMse(
        double[] weights,
        Ev02PackedScalarDataset valExamples,
        double? clipPred,
        int workers = 1)
    {
        int n = valExamples.Count;
        if (n == 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.EmptyRequiredCell,
                "VAL_EARLY_STOP validation set is empty.");
        }

        double clipLimit = clipPred ?? double.PositiveInfinity;
        bool hasClip = clipPred.HasValue;
        Ev02PackedScalarMeta[] metaArr = valExamples.Meta;
        int[] flatFeats = valExamples.FeatureIndices;
        int fixedStride = valExamples.FixedFeatureStride;
        int[]? featOffsets = valExamples.FeatureOffsets;

        void EvalValRange(int start, int end, out double localSq, out double localW)
        {
            double sq = 0.0;
            double ws = 0.0;
            if (fixedStride > 0)
            {
                for (int i = start; i < end; i++)
                {
                    ref readonly Ev02PackedScalarMeta m = ref metaArr[i];
                    double p = m.BasePredDiscs;
                    ReadOnlySpan<int> feat = flatFeats.AsSpan(i * fixedStride, fixedStride);
                    for (int f = 0; f < feat.Length; f++)
                    {
                        p += weights[feat[f]];
                    }

                    if (hasClip)
                    {
                        p = Math.Clamp(p, -clipLimit, clipLimit);
                    }

                    double d = p - m.TargetDiscs;
                    double rw = m.Weight > 0.0 ? m.Weight : 1.0;
                    sq += rw * d * d;
                    ws += rw;
                }
            }
            else
            {
                for (int i = start; i < end; i++)
                {
                    ref readonly Ev02PackedScalarMeta m = ref metaArr[i];
                    double p = m.BasePredDiscs;
                    ReadOnlySpan<int> feat = featOffsets is not null
                        ? flatFeats.AsSpan(featOffsets[i], featOffsets[i + 1] - featOffsets[i])
                        : ReadOnlySpan<int>.Empty;
                    for (int f = 0; f < feat.Length; f++)
                    {
                        p += weights[feat[f]];
                    }

                    if (hasClip)
                    {
                        p = Math.Clamp(p, -clipLimit, clipLimit);
                    }

                    double d = p - m.TargetDiscs;
                    double rw = m.Weight > 0.0 ? m.Weight : 1.0;
                    sq += rw * d * d;
                    ws += rw;
                }
            }

            localSq = sq;
            localW = ws;
        }

        int numBlocks = (n + ValidationBlockSize - 1) / ValidationBlockSize;
        if (numBlocks == 1)
        {
            EvalValRange(0, n, out double sqSum, out double wSum);
            return sqSum / wSum;
        }

        var blockSq = new double[numBlocks];
        var blockW = new double[numBlocks];
        if (workers > 1)
        {
            Parallel.For(0, numBlocks, new ParallelOptions { MaxDegreeOfParallelism = workers }, b =>
            {
                int start = b * ValidationBlockSize;
                int end = Math.Min(start + ValidationBlockSize, n);
                EvalValRange(start, end, out blockSq[b], out blockW[b]);
            });
        }
        else
        {
            for (int b = 0; b < numBlocks; b++)
            {
                int start = b * ValidationBlockSize;
                int end = Math.Min(start + ValidationBlockSize, n);
                EvalValRange(start, end, out blockSq[b], out blockW[b]);
            }
        }

        double totalSq = 0.0;
        double totalW = 0.0;
        for (int b = 0; b < numBlocks; b++)
        {
            totalSq += blockSq[b];
            totalW += blockW[b];
        }

        return totalSq / totalW;
    }
}

/// <summary>
/// Deterministic EV-02 optimizer session supporting both true <see cref="Ev02UpdateMode.DenseAdamW"/>
/// and <see cref="Ev02UpdateMode.TouchedOnlyRowStepAdamW"/>, full schedule/clipping/decay fidelity,
/// exact PCG64 sampler/RNG/transform/cursor tracking, per-update consumption hash chain,
/// strict worker-count bit-invariance, and atomic SHA-256-sealed binary checkpointing for bit-identical interrupted restarts.
/// </summary>
internal sealed class Ev02OptimizerSession
{
    private const uint CheckpointMagic = 0x5450_4B43; // "CKPT"
    private const uint CheckpointMagicHead = 0x3230_5645; // "EV02"
    private const int CheckpointVersion = 1;
    private const int BiasCorrectionCacheCap = 4096;
    private const int AdamWParallelChunkSize = 16_384;

    private Pcg64 _rng;
    private readonly Ev02PackedScalarDataset _trainScalars;
    private readonly Ev02PackedGroupDataset _trainGroups;
    private readonly Ev02PackedScalarDataset _valEarlyStop;
    private readonly bool _allScalarKeysUnique;
    private readonly int[]? _fullBatchRepeatCounts;
    private readonly Ev02EvalWorkspace _workspace;
    private readonly double[] _bc1Cache;
    private readonly double[] _bc2Cache;
    private int _bcCachedUpTo;
    private readonly Func<Ev02ScalarExample, int, int[]>? _scalarTransformIndices;
    private readonly Func<Ev02ParentGroupExample, int, (ulong ParentOwn, ulong ParentOpp, byte[] ChildSquares, int[][] ChildFeatures)>? _groupTransformData;

    public Ev02OptimizerSession(
        Ev02OptimizerConfig config,
        string streamPreShuffleSha256,
        int parameterCount,
        Ev02ScalarExample[] trainScalars,
        Ev02ParentGroupExample[] trainGroups,
        Ev02ScalarExample[] valEarlyStop,
        double[]? initialWeights = null,
        Func<Ev02ScalarExample, int, int[]>? scalarTransformIndices = null,
        Func<Ev02ParentGroupExample, int, (ulong ParentOwn, ulong ParentOpp, byte[] ChildSquares, int[][] ChildFeatures)>? groupTransformData = null,
        int workers = 1)
        : this(
            config,
            streamPreShuffleSha256,
            parameterCount,
            Ev02PackedScalarDataset.FromExamples(trainScalars, scalarTransformIndices is not null ? trainScalars : null),
            Ev02PackedGroupDataset.FromExamples(trainGroups, groupTransformData is not null ? trainGroups : null, workers),
            Ev02PackedScalarDataset.FromExamples(valEarlyStop),
            initialWeights,
            scalarTransformIndices,
            groupTransformData,
            workers,
            skipInitialSetup: false)
    {
    }

    internal Ev02OptimizerSession(
        Ev02OptimizerConfig config,
        string streamPreShuffleSha256,
        int parameterCount,
        Ev02PackedScalarDataset trainScalars,
        Ev02PackedGroupDataset trainGroups,
        Ev02PackedScalarDataset valEarlyStop,
        double[]? initialWeights = null,
        Func<Ev02ScalarExample, int, int[]>? scalarTransformIndices = null,
        Func<Ev02ParentGroupExample, int, (ulong ParentOwn, ulong ParentOpp, byte[] ChildSquares, int[][] ChildFeatures)>? groupTransformData = null,
        int workers = 1,
        bool skipInitialSetup = false)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Validate();
        if (parameterCount < 1) throw new ArgumentOutOfRangeException(nameof(parameterCount));
        if (string.IsNullOrWhiteSpace(streamPreShuffleSha256)) throw new ArgumentException("Stream pre-shuffle SHA-256 is required.", nameof(streamPreShuffleSha256));
        if (valEarlyStop.Count == 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.EmptyRequiredCell,
                "EV-02 optimizer requires non-empty VAL_EARLY_STOP validation rows.");
        }

        Config = config;
        ConfigDigestSha256 = config.ComputeConfigDigestSha256();
        StreamDigestSha256 = streamPreShuffleSha256.ToUpperInvariant();
        ParameterCount = parameterCount;
        Workers = Math.Max(1, workers);
        _trainScalars = trainScalars;
        _trainGroups = trainGroups;
        _valEarlyStop = valEarlyStop;
        _scalarTransformIndices = scalarTransformIndices;
        _groupTransformData = groupTransformData;
        _workspace = new Ev02EvalWorkspace(parameterCount);

        _allScalarKeysUnique = _trainScalars.AnalyzeKeyUniqueness(out _fullBatchRepeatCounts);

        int bcSize = Math.Min(Math.Max(config.TotalSteps + 16, 256), BiasCorrectionCacheCap);
        _bc1Cache = new double[bcSize];
        _bc2Cache = new double[bcSize];
        _bcCachedUpTo = 0;

        Weights = initialWeights is not null ? (double[])initialWeights.Clone() : new double[parameterCount];
        if (Weights.Length != parameterCount)
        {
            throw new ArgumentException($"Initial weights length ({Weights.Length}) != parameterCount ({parameterCount}).", nameof(initialWeights));
        }

        BestWeights = (double[])Weights.Clone();
        M = new double[parameterCount];
        V = new double[parameterCount];
        RowSteps = new long[parameterCount];

        GlobalStep = 0;
        Epoch = 0;
        CurrentLr = config.BaseLr;
        PlateauCount = 0;
        Halvings = 0;
        BestStep = 0;

        _rng = new Pcg64(config.Seed);
        ScalarOrder = new int[trainScalars.Count];
        GroupOrder = new int[trainGroups.Count];
        ScalarTransforms = new byte[trainScalars.Count];
        GroupTransforms = new byte[trainGroups.Count];
        ScalarCursor = 0;
        GroupCursor = 0;

        if (!skipInitialSetup)
        {
            BestValMse = Ev02ObjectiveEvaluator.EvaluateValidationMse(BestWeights, _valEarlyStop, config.ClipPred, Workers);
            if (trainScalars.Count > 0 || trainGroups.Count > 0)
            {
                ShuffleEpochOrders();
            }
        }

        ConsumptionTracker = new Ev02PerUpdateConsumptionTracker(StreamDigestSha256, config.Seed);
    }

    public Ev02OptimizerConfig Config { get; }
    public string ConfigDigestSha256 { get; }
    public string StreamDigestSha256 { get; }
    public int ParameterCount { get; }
    public int Workers { get; }
    public double[] Weights { get; private set; }
    public double[] BestWeights { get; private set; }
    public double[] M { get; private set; }
    public double[] V { get; private set; }
    public long[] RowSteps { get; private set; }
    public long GlobalStep { get; private set; }
    public int Epoch { get; private set; }
    public double CurrentLr { get; private set; }
    public int PlateauCount { get; private set; }
    public int Halvings { get; private set; }
    public double BestValMse { get; private set; }
    public long BestStep { get; private set; }
    public int[] ScalarOrder { get; private set; }
    public int[] GroupOrder { get; private set; }
    public byte[] ScalarTransforms { get; private set; }
    public byte[] GroupTransforms { get; private set; }
    public int ScalarCursor { get; private set; }
    public int GroupCursor { get; private set; }
    public bool StoppedByEarlyStop { get; private set; }
    public Ev02PerUpdateConsumptionTracker ConsumptionTracker { get; }
    public (UInt128 State, UInt128 Inc) RngState => _rng.ExportState();

    public double ComputeScheduledLr(long nextStepIndex)
    {
        return Config.ScheduleKind switch
        {
            Ev02ScheduleKind.Constant => Config.BaseLr,
            Ev02ScheduleKind.StepHalveOnPlateau => CurrentLr,
            Ev02ScheduleKind.CosineWithWarmup => ComputeCosineWithWarmupLr(nextStepIndex),
            Ev02ScheduleKind.MultiStepDecay => ComputeMultiStepLr(nextStepIndex),
            _ => Config.BaseLr,
        };
    }

    private double ComputeCosineWithWarmupLr(long step1Based)
    {
        if (Config.WarmupSteps > 0 && step1Based <= Config.WarmupSteps)
        {
            return Config.BaseLr * (double)step1Based / Config.WarmupSteps;
        }

        int decaySteps = Math.Max(1, Config.TotalSteps - Config.WarmupSteps);
        double progress = Math.Clamp((double)(step1Based - Config.WarmupSteps) / decaySteps, 0.0, 1.0);
        return Config.MinLr + 0.5 * (Config.BaseLr - Config.MinLr) * (1.0 + Math.Cos(Math.PI * progress));
    }

    private double ComputeMultiStepLr(long step1Based)
    {
        double lr = Config.BaseLr;
        if (Config.DecayMilestones is { Length: > 0 } milestones)
        {
            for (int i = 0; i < milestones.Length; i++)
            {
                if (step1Based >= milestones[i])
                {
                    lr *= Config.DecayGamma;
                }
            }
        }

        return Math.Max(Config.MinLr, lr);
    }

    private void ShuffleEpochOrders()
    {
        for (int i = 0; i < ScalarOrder.Length; i++) ScalarOrder[i] = i;
        for (int i = 0; i < GroupOrder.Length; i++) GroupOrder[i] = i;

        _rng.Shuffle(ScalarOrder.AsSpan());
        _rng.Shuffle(GroupOrder.AsSpan());

        if (Config.EnableRandomD4Transforms)
        {
            for (int i = 0; i < ScalarTransforms.Length; i++) ScalarTransforms[i] = (byte)_rng.NextInt(8);
            for (int i = 0; i < GroupTransforms.Length; i++) GroupTransforms[i] = (byte)_rng.NextInt(8);
        }
        else
        {
            Array.Clear(ScalarTransforms);
            Array.Clear(GroupTransforms);
        }

        ScalarCursor = 0;
        GroupCursor = 0;
    }

    private void EnsureBiasCorrectionCacheUpTo(long maxStep)
    {
        int target = (int)Math.Min(maxStep, _bc1Cache.Length - 1);
        double b1 = Config.Beta1;
        double b2 = Config.Beta2;
        while (_bcCachedUpTo < target)
        {
            _bcCachedUpTo++;
            _bc1Cache[_bcCachedUpTo] = 1.0 - Math.Pow(b1, _bcCachedUpTo);
            _bc2Cache[_bcCachedUpTo] = 1.0 - Math.Pow(b2, _bcCachedUpTo);
        }
    }

    public Ev02BatchEvalResult StepOnce(out double valMseAfter)
    {
        if (ScalarOrder.Length > 0 && ScalarCursor >= ScalarOrder.Length)
        {
            Epoch++;
            ShuffleEpochOrders();
        }
        else if (ScalarOrder.Length == 0 && GroupOrder.Length > 0 && GroupCursor >= GroupOrder.Length)
        {
            Epoch++;
            ShuffleEpochOrders();
        }

        int sTake = ScalarOrder.Length == 0
            ? 0
            : Config.ScalarBatchSize <= 0
                ? ScalarOrder.Length - ScalarCursor
                : Math.Min(Config.ScalarBatchSize, ScalarOrder.Length - ScalarCursor);

        int gTake = GroupOrder.Length == 0
            ? 0
            : Config.GroupBatchSize <= 0
                ? (GroupCursor >= GroupOrder.Length ? 0 : GroupOrder.Length - GroupCursor)
                : Math.Min(Config.GroupBatchSize, Math.Max(0, GroupOrder.Length - GroupCursor));

        // If scalar batches wrap slower than group batches in mini-batch mode, advance group epoch independently.
        if (GroupOrder.Length > 0 && Config.GroupBatchSize > 0 && GroupCursor >= GroupOrder.Length)
        {
            _rng.Shuffle(GroupOrder.AsSpan());
            if (Config.EnableRandomD4Transforms)
            {
                for (int i = 0; i < GroupTransforms.Length; i++) GroupTransforms[i] = (byte)_rng.NextInt(8);
            }

            GroupCursor = 0;
            gTake = Math.Min(Config.GroupBatchSize, GroupOrder.Length);
        }

        int sStart = ScalarCursor;
        int gStart = GroupCursor;
        ScalarCursor += sTake;
        GroupCursor += gTake;

        long nextStep = GlobalStep + 1;
        double lr = ComputeScheduledLr(nextStep);
        CurrentLr = lr;

        int[]? sliceRepeats = null;
        int[]? fullRepeats = null;
        if (!_allScalarKeysUnique && sTake > 0)
        {
            if (sStart == 0 && sTake == _trainScalars.Count)
            {
                fullRepeats = _fullBatchRepeatCounts;
            }
            else
            {
                sliceRepeats = _trainScalars.ComputeSliceRepeatCounts(ScalarOrder, sStart, sTake, ref _workspace.MiniBatchRepeatBuf);
            }
        }

        byte[]? sTransforms = Config.EnableRandomD4Transforms ? ScalarTransforms : null;
        byte[]? gTransforms = Config.EnableRandomD4Transforms ? GroupTransforms : null;

        Ev02BatchEvalResult eval;
        long reliablePairsInStep;
        using (IncrementalHash stepHash = ConsumptionTracker.BeginStepHash(nextStep, Epoch, lr, sTake, gTake))
        {
            eval = Ev02ObjectiveEvaluator.EvaluateBatchPacked(
                parameterCount: ParameterCount,
                weights: Weights,
                scalars: _trainScalars,
                scalarOrder: ScalarOrder,
                scalarStart: sStart,
                scalarCount: sTake,
                scalarTransformsByOrigIdx: sTransforms,
                scalarTransformsByPos: null,
                allScalarKeysUnique: _allScalarKeysUnique,
                fullBatchRepeatByOrigIdx: fullRepeats,
                sliceRepeatByPos: sliceRepeats,
                groups: _trainGroups,
                groupOrder: GroupOrder,
                groupStart: gStart,
                groupCount: gTake,
                groupTransformsByOrigIdx: gTransforms,
                groupTransformsByPos: null,
                l2Prior: Config.L2Prior,
                clipPred: Config.ClipPred,
                gradClipNorm: Config.GradClipNorm,
                updateMode: Config.UpdateMode,
                workspace: _workspace,
                stepHash: stepHash,
                buildEntries: false,
                workers: Workers,
                scalarTransformIndices: _scalarTransformIndices,
                groupTransformData: _groupTransformData,
                reliablePairsCount: out reliablePairsInStep);

            GlobalStep = nextStep;
            ApplyAdamWUpdate(eval.Gradient, eval.AnyTouched, lr);

            ConsumptionTracker.FinishStepHash(
                stepHash,
                sTake,
                gTake,
                eval.ZeroUpdateScalarRows,
                eval.ZeroPairGroups,
                reliablePairsInStep,
                eval.ZeroUpdatePairs,
                eval.PairOnlyTouchedIndices);
        }

        valMseAfter = Ev02ObjectiveEvaluator.EvaluateValidationMse(Weights, _valEarlyStop, Config.ClipPred, Workers);
        if (valMseAfter < BestValMse)
        {
            BestValMse = valMseAfter;
            BestStep = GlobalStep;
            Array.Copy(Weights, BestWeights, ParameterCount);
            PlateauCount = 0;
        }
        else
        {
            PlateauCount++;
            if (Config.ScheduleKind == Ev02ScheduleKind.StepHalveOnPlateau && PlateauCount >= Config.Patience)
            {
                PlateauCount = 0;
                Halvings++;
                if (Halvings > Config.MaxHalvings)
                {
                    StoppedByEarlyStop = true;
                }
                else
                {
                    CurrentLr = Math.Max(Config.MinLr, CurrentLr * 0.5);
                }
            }
        }

        return eval;
    }

    private void ApplyAdamWUpdate(double[] grad, bool[] anyTouched, double lr)
    {
        double b1 = Config.Beta1;
        double b2 = Config.Beta2;
        double oneMinusB1 = 1.0 - b1;
        double oneMinusB2 = 1.0 - b2;
        double eps = Config.Epsilon;
        double decayFactor = 1.0 - lr * Config.WeightDecay;
        int pCount = ParameterCount;
        double[] weights = Weights;
        double[] m = M;
        double[] v = V;
        long[] rowSteps = RowSteps;
        long globalStep = GlobalStep;

        if (Config.UpdateMode == Ev02UpdateMode.DenseAdamW)
        {
            double bc1 = 1.0 - Math.Pow(b1, globalStep);
            double bc2 = 1.0 - Math.Pow(b2, globalStep);
            if (Workers > 1 && pCount >= AdamWParallelChunkSize * 2)
            {
                int chunks = (pCount + AdamWParallelChunkSize - 1) / AdamWParallelChunkSize;
                Parallel.For(0, chunks, new ParallelOptions { MaxDegreeOfParallelism = Workers }, c =>
                {
                    int start = c * AdamWParallelChunkSize;
                    int end = Math.Min(start + AdamWParallelChunkSize, pCount);
                    for (int j = start; j < end; j++)
                    {
                        double gj = grad[j];
                        double mj = b1 * m[j] + oneMinusB1 * gj;
                        double vj = b2 * v[j] + oneMinusB2 * gj * gj;
                        m[j] = mj;
                        v[j] = vj;
                        rowSteps[j] = globalStep;
                        double mHat = mj / bc1;
                        double vHat = vj / bc2;
                        weights[j] = weights[j] * decayFactor - lr * mHat / (Math.Sqrt(vHat) + eps);
                    }
                });
            }
            else
            {
                for (int j = 0; j < pCount; j++)
                {
                    double gj = grad[j];
                    double mj = b1 * m[j] + oneMinusB1 * gj;
                    double vj = b2 * v[j] + oneMinusB2 * gj * gj;
                    m[j] = mj;
                    v[j] = vj;
                    rowSteps[j] = globalStep;
                    double mHat = mj / bc1;
                    double vHat = vj / bc2;
                    weights[j] = weights[j] * decayFactor - lr * mHat / (Math.Sqrt(vHat) + eps);
                }
            }
        }
        else
        {
            EnsureBiasCorrectionCacheUpTo(globalStep);
            int cachedUpTo = _bcCachedUpTo;
            double[] bc1Cache = _bc1Cache;
            double[] bc2Cache = _bc2Cache;

            if (Workers > 1 && pCount >= AdamWParallelChunkSize * 2)
            {
                int chunks = (pCount + AdamWParallelChunkSize - 1) / AdamWParallelChunkSize;
                Parallel.For(0, chunks, new ParallelOptions { MaxDegreeOfParallelism = Workers }, c =>
                {
                    int start = c * AdamWParallelChunkSize;
                    int end = Math.Min(start + AdamWParallelChunkSize, pCount);
                    for (int j = start; j < end; j++)
                    {
                        if (!anyTouched[j])
                        {
                            continue;
                        }

                        long rStep = ++rowSteps[j];
                        double gj = grad[j];
                        double mj = b1 * m[j] + oneMinusB1 * gj;
                        double vj = b2 * v[j] + oneMinusB2 * gj * gj;
                        m[j] = mj;
                        v[j] = vj;
                        double bc1 = rStep <= cachedUpTo ? bc1Cache[(int)rStep] : 1.0 - Math.Pow(b1, rStep);
                        double bc2 = rStep <= cachedUpTo ? bc2Cache[(int)rStep] : 1.0 - Math.Pow(b2, rStep);
                        double mHat = mj / bc1;
                        double vHat = vj / bc2;
                        weights[j] = weights[j] * decayFactor - lr * mHat / (Math.Sqrt(vHat) + eps);
                    }
                });
            }
            else
            {
                for (int j = 0; j < pCount; j++)
                {
                    if (!anyTouched[j])
                    {
                        continue;
                    }

                    long rStep = ++rowSteps[j];
                    double gj = grad[j];
                    double mj = b1 * m[j] + oneMinusB1 * gj;
                    double vj = b2 * v[j] + oneMinusB2 * gj * gj;
                    m[j] = mj;
                    v[j] = vj;
                    double bc1 = rStep <= cachedUpTo ? bc1Cache[(int)rStep] : 1.0 - Math.Pow(b1, rStep);
                    double bc2 = rStep <= cachedUpTo ? bc2Cache[(int)rStep] : 1.0 - Math.Pow(b2, rStep);
                    double mHat = mj / bc1;
                    double vHat = vj / bc2;
                    weights[j] = weights[j] * decayFactor - lr * mHat / (Math.Sqrt(vHat) + eps);
                }
            }
        }
    }

    public int RunSteps(int count, bool honorEarlyStop = false)
    {
        int executed = 0;
        for (int i = 0; i < count; i++)
        {
            if (honorEarlyStop && StoppedByEarlyStop)
            {
                break;
            }

            StepOnce(out _);
            executed++;
        }

        return executed;
    }

    /// <summary>Serializes all optimizer, sampler, RNG, cursor, and consumption state with a trailing 32-byte SHA-256.</summary>
    public byte[] SerializeCheckpointBytes()
    {
        byte[] payload;
        using (var ms = new MemoryStream())
        using (var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
        {
            bw.Write(CheckpointMagicHead);
            bw.Write(CheckpointMagic);
            bw.Write(CheckpointVersion);
            bw.Write(ConfigDigestSha256);
            bw.Write(StreamDigestSha256);
            bw.Write(Config.Seed);
            bw.Write((byte)Config.UpdateMode);
            bw.Write(ParameterCount);
            bw.Write(GlobalStep);
            bw.Write(Epoch);
            bw.Write(CurrentLr);
            bw.Write(PlateauCount);
            bw.Write(Halvings);
            bw.Write(BestValMse);
            bw.Write(BestStep);
            bw.Write(StoppedByEarlyStop);

            (UInt128 rngState, UInt128 rngInc) = _rng.ExportState();
            bw.Write((ulong)(rngState >> 64));
            bw.Write((ulong)rngState);
            bw.Write((ulong)(rngInc >> 64));
            bw.Write((ulong)rngInc);

            bw.Write(ScalarCursor);
            bw.Write(GroupCursor);
            bw.Write(ScalarOrder.Length);
            for (int i = 0; i < ScalarOrder.Length; i++) bw.Write(ScalarOrder[i]);
            bw.Write(GroupOrder.Length);
            for (int i = 0; i < GroupOrder.Length; i++) bw.Write(GroupOrder[i]);
            bw.Write(ScalarTransforms.Length);
            bw.Write(ScalarTransforms);
            bw.Write(GroupTransforms.Length);
            bw.Write(GroupTransforms);

            bw.Write(ConsumptionTracker.ExportHashChain());
            bw.Write(ConsumptionTracker.TotalSteps);
            bw.Write(ConsumptionTracker.TotalScalarConsumptions);
            bw.Write(ConsumptionTracker.ZeroUpdateScalarConsumptions);
            bw.Write(ConsumptionTracker.TotalParentGroupConsumptions);
            bw.Write(ConsumptionTracker.ZeroPairGroupConsumptions);
            bw.Write(ConsumptionTracker.TotalReliablePairConsumptions);
            bw.Write(ConsumptionTracker.ZeroUpdatePairConsumptions);
            bw.Write(ConsumptionTracker.PairOnlyWeightTouchCount);

            for (int j = 0; j < ParameterCount; j++) bw.Write(Weights[j]);
            for (int j = 0; j < ParameterCount; j++) bw.Write(BestWeights[j]);
            for (int j = 0; j < ParameterCount; j++) bw.Write(M[j]);
            for (int j = 0; j < ParameterCount; j++) bw.Write(V[j]);
            for (int j = 0; j < ParameterCount; j++) bw.Write(RowSteps[j]);
            bw.Flush();
            payload = ms.ToArray();
        }

        byte[] digest = SHA256.HashData(payload);
        var result = new byte[payload.Length + digest.Length];
        Buffer.BlockCopy(payload, 0, result, 0, payload.Length);
        Buffer.BlockCopy(digest, 0, result, payload.Length, digest.Length);
        return result;
    }

    /// <summary>Atomically writes a SHA-256-sealed binary checkpoint of all optimizer, sampler, RNG, cursor, and consumption state.</summary>
    public string SaveCheckpoint(string path)
    {
        string full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        string tmp = full + ".tmp";

        byte[] fullBytes = SerializeCheckpointBytes();
        File.WriteAllBytes(tmp, fullBytes);
        File.Move(tmp, full, overwrite: true);
        return Convert.ToHexString(SHA256.HashData(fullBytes));
    }

    /// <summary>
    /// Fail-closed checkpoint reload. Verifies trailing SHA-256, header, config/stream/seed/mode identity,
    /// parameter count, array lengths, and cursors. NEVER silently resets optimizer moments or RNG.
    /// </summary>
    public static Ev02OptimizerSession LoadCheckpoint(
        string path,
        Ev02OptimizerConfig expectedConfig,
        string expectedStreamPreShuffleSha256,
        int expectedParameterCount,
        Ev02ScalarExample[] trainScalars,
        Ev02ParentGroupExample[] trainGroups,
        Ev02ScalarExample[] valEarlyStop,
        Func<Ev02ScalarExample, int, int[]>? scalarTransformIndices = null,
        Func<Ev02ParentGroupExample, int, (ulong ParentOwn, ulong ParentOpp, byte[] ChildSquares, int[][] ChildFeatures)>? groupTransformData = null,
        int workers = 1)
    {
        if (!File.Exists(path))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.MissingShard,
                "EV-02 optimizer checkpoint file does not exist.");
        }

        byte[] all = File.ReadAllBytes(path);
        return DeserializeCheckpointBytes(
            all, expectedConfig, expectedStreamPreShuffleSha256, expectedParameterCount,
            trainScalars, trainGroups, valEarlyStop, scalarTransformIndices, groupTransformData, workers);
    }

    internal static Ev02OptimizerSession LoadCheckpoint(
        string path,
        Ev02OptimizerConfig expectedConfig,
        string expectedStreamPreShuffleSha256,
        int expectedParameterCount,
        Ev02PackedScalarDataset trainScalars,
        Ev02PackedGroupDataset trainGroups,
        Ev02PackedScalarDataset valEarlyStop,
        Func<Ev02ScalarExample, int, int[]>? scalarTransformIndices = null,
        Func<Ev02ParentGroupExample, int, (ulong ParentOwn, ulong ParentOpp, byte[] ChildSquares, int[][] ChildFeatures)>? groupTransformData = null,
        int workers = 1)
    {
        if (!File.Exists(path))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.MissingShard,
                "EV-02 optimizer checkpoint file does not exist.");
        }

        byte[] all = File.ReadAllBytes(path);
        return DeserializeCheckpointBytes(
            all, expectedConfig, expectedStreamPreShuffleSha256, expectedParameterCount,
            trainScalars, trainGroups, valEarlyStop, scalarTransformIndices, groupTransformData, workers);
    }

    /// <summary>Fail-closed deserialization of an <c>EV02CKPT</c> v1 byte array sealed with trailing SHA-256.</summary>
    public static Ev02OptimizerSession DeserializeCheckpointBytes(
        byte[] all,
        Ev02OptimizerConfig expectedConfig,
        string expectedStreamPreShuffleSha256,
        int expectedParameterCount,
        Ev02ScalarExample[] trainScalars,
        Ev02ParentGroupExample[] trainGroups,
        Ev02ScalarExample[] valEarlyStop,
        Func<Ev02ScalarExample, int, int[]>? scalarTransformIndices = null,
        Func<Ev02ParentGroupExample, int, (ulong ParentOwn, ulong ParentOpp, byte[] ChildSquares, int[][] ChildFeatures)>? groupTransformData = null,
        int workers = 1)
    {
        return DeserializeCheckpointBytes(
            all,
            expectedConfig,
            expectedStreamPreShuffleSha256,
            expectedParameterCount,
            Ev02PackedScalarDataset.FromExamples(trainScalars, scalarTransformIndices is not null ? trainScalars : null),
            Ev02PackedGroupDataset.FromExamples(trainGroups, groupTransformData is not null ? trainGroups : null, workers),
            Ev02PackedScalarDataset.FromExamples(valEarlyStop),
            scalarTransformIndices,
            groupTransformData,
            workers);
    }

    internal static Ev02OptimizerSession DeserializeCheckpointBytes(
        byte[] all,
        Ev02OptimizerConfig expectedConfig,
        string expectedStreamPreShuffleSha256,
        int expectedParameterCount,
        Ev02PackedScalarDataset trainScalars,
        Ev02PackedGroupDataset trainGroups,
        Ev02PackedScalarDataset valEarlyStop,
        Func<Ev02ScalarExample, int, int[]>? scalarTransformIndices = null,
        Func<Ev02ParentGroupExample, int, (ulong ParentOwn, ulong ParentOpp, byte[] ChildSquares, int[][] ChildFeatures)>? groupTransformData = null,
        int workers = 1)
    {
        if (all.Length < 44)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.TruncatedTail,
                $"EV-02 optimizer checkpoint is truncated ({all.Length} B).");
        }

        ReadOnlySpan<byte> payload = all.AsSpan(0, all.Length - 32);
        ReadOnlySpan<byte> storedDigest = all.AsSpan(all.Length - 32, 32);
        byte[] actualDigest = SHA256.HashData(payload);
        if (!CryptographicOperations.FixedTimeEquals(storedDigest, actualDigest))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ShardDigestMismatch,
                "EV-02 optimizer checkpoint SHA-256 integrity check failed (corrupt or tampered state).");
        }

        using var ms = new MemoryStream(all, 0, all.Length - 32, writable: false);
        using var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: true);

        if (br.ReadUInt32() != CheckpointMagicHead || br.ReadUInt32() != CheckpointMagic)
        {
            throw new StreamContractViolationException(StreamFaultCode.InvalidProvenance, "EV-02 checkpoint magic header invalid.");
        }

        int ver = br.ReadInt32();
        if (ver != CheckpointVersion)
        {
            throw new StreamContractViolationException(StreamFaultCode.InvalidProvenance, $"Unsupported EV-02 checkpoint version {ver}.");
        }

        string cfgSha = br.ReadString();
        string streamSha = br.ReadString();
        ulong seed = br.ReadUInt64();
        Ev02UpdateMode mode = (Ev02UpdateMode)br.ReadByte();
        int pCount = br.ReadInt32();

        if (seed != expectedConfig.Seed)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                $"EV-02 checkpoint seed mismatch: stored={seed:x16} != expected={expectedConfig.Seed:x16}.");
        }

        if (mode != expectedConfig.UpdateMode)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                $"EV-02 checkpoint update-mode mismatch: stored={mode} != expected={expectedConfig.UpdateMode}.");
        }

        if (!string.Equals(cfgSha, expectedConfig.ComputeConfigDigestSha256(), StringComparison.Ordinal))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                "EV-02 checkpoint optimizer-config digest mismatch (refusing silent reset).");
        }

        if (!string.Equals(streamSha, expectedStreamPreShuffleSha256.ToUpperInvariant(), StringComparison.Ordinal))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ManifestDigestMismatch,
                "EV-02 checkpoint stream pre-shuffle digest mismatch.");
        }

        if (pCount != expectedParameterCount)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                $"EV-02 checkpoint parameter count mismatch: stored={pCount} != expected={expectedParameterCount}.");
        }

        var session = new Ev02OptimizerSession(
            expectedConfig, expectedStreamPreShuffleSha256, expectedParameterCount,
            trainScalars, trainGroups, valEarlyStop, initialWeights: null,
            scalarTransformIndices, groupTransformData, workers, skipInitialSetup: true);

        session.GlobalStep = br.ReadInt64();
        session.Epoch = br.ReadInt32();
        session.CurrentLr = br.ReadDouble();
        session.PlateauCount = br.ReadInt32();
        session.Halvings = br.ReadInt32();
        session.BestValMse = br.ReadDouble();
        session.BestStep = br.ReadInt64();
        session.StoppedByEarlyStop = br.ReadBoolean();

        ulong rsHi = br.ReadUInt64(), rsLo = br.ReadUInt64();
        ulong riHi = br.ReadUInt64(), riLo = br.ReadUInt64();
        session._rng = Pcg64.FromState(new UInt128(rsHi, rsLo), new UInt128(riHi, riLo));

        session.ScalarCursor = br.ReadInt32();
        session.GroupCursor = br.ReadInt32();

        int sOrdLen = br.ReadInt32();
        if (sOrdLen != trainScalars.Count)
        {
            throw new StreamContractViolationException(StreamFaultCode.InvalidProvenance, "Checkpoint ScalarOrder length mismatch.");
        }

        var sOrd = new int[sOrdLen];
        for (int i = 0; i < sOrdLen; i++) sOrd[i] = br.ReadInt32();
        session.ScalarOrder = sOrd;

        int gOrdLen = br.ReadInt32();
        if (gOrdLen != trainGroups.Count)
        {
            throw new StreamContractViolationException(StreamFaultCode.InvalidProvenance, "Checkpoint GroupOrder length mismatch.");
        }

        var gOrd = new int[gOrdLen];
        for (int i = 0; i < gOrdLen; i++) gOrd[i] = br.ReadInt32();
        session.GroupOrder = gOrd;

        int sTrLen = br.ReadInt32();
        if (sTrLen != trainScalars.Count)
        {
            throw new StreamContractViolationException(StreamFaultCode.InvalidProvenance, "Checkpoint ScalarTransforms length mismatch.");
        }

        session.ScalarTransforms = br.ReadBytes(sTrLen);

        int gTrLen = br.ReadInt32();
        if (gTrLen != trainGroups.Count)
        {
            throw new StreamContractViolationException(StreamFaultCode.InvalidProvenance, "Checkpoint GroupTransforms length mismatch.");
        }

        session.GroupTransforms = br.ReadBytes(gTrLen);

        if (session.ScalarCursor < 0 || session.ScalarCursor > sOrdLen || session.GroupCursor < 0 || session.GroupCursor > gOrdLen)
        {
            throw new StreamContractViolationException(StreamFaultCode.InvalidProvenance, "Checkpoint sampler cursor out of bounds.");
        }

        byte[] chain = br.ReadBytes(32);
        long cSteps = br.ReadInt64();
        long cScalars = br.ReadInt64();
        long cZeroScalars = br.ReadInt64();
        long cGroups = br.ReadInt64();
        long cZeroPairGroups = br.ReadInt64();
        long cPairs = br.ReadInt64();
        long cZeroPairs = br.ReadInt64();
        long cPairOnly = br.ReadInt64();
        session.ConsumptionTracker.RestoreState(chain, cSteps, cScalars, cZeroScalars, cGroups, cZeroPairGroups, cPairs, cZeroPairs, cPairOnly);

        for (int j = 0; j < pCount; j++) session.Weights[j] = br.ReadDouble();
        for (int j = 0; j < pCount; j++) session.BestWeights[j] = br.ReadDouble();
        for (int j = 0; j < pCount; j++) session.M[j] = br.ReadDouble();
        for (int j = 0; j < pCount; j++) session.V[j] = br.ReadDouble();
        for (int j = 0; j < pCount; j++) session.RowSteps[j] = br.ReadInt64();

        if (ms.Position != ms.Length)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.TruncatedTail,
                $"EV-02 checkpoint has trailing unexpected bytes ({ms.Length - ms.Position} B).");
        }

        return session;
    }

    public static bool AreStatesBitIdentical(Ev02OptimizerSession a, Ev02OptimizerSession b, out string? diffReason)
    {
        if (a.ParameterCount != b.ParameterCount) { diffReason = "ParameterCount mismatch"; return false; }
        if (a.GlobalStep != b.GlobalStep) { diffReason = $"GlobalStep {a.GlobalStep} != {b.GlobalStep}"; return false; }
        if (a.Epoch != b.Epoch) { diffReason = $"Epoch {a.Epoch} != {b.Epoch}"; return false; }
        if (BitConverter.DoubleToInt64Bits(a.CurrentLr) != BitConverter.DoubleToInt64Bits(b.CurrentLr)) { diffReason = "CurrentLr mismatch"; return false; }
        if (a.PlateauCount != b.PlateauCount || a.Halvings != b.Halvings || a.BestStep != b.BestStep) { diffReason = "Schedule/patience mismatch"; return false; }
        if (BitConverter.DoubleToInt64Bits(a.BestValMse) != BitConverter.DoubleToInt64Bits(b.BestValMse)) { diffReason = "BestValMse mismatch"; return false; }
        if (a.RngState != b.RngState) { diffReason = "PCG64 RNG state mismatch"; return false; }
        if (a.ScalarCursor != b.ScalarCursor || a.GroupCursor != b.GroupCursor) { diffReason = "Cursor mismatch"; return false; }
        if (!a.ScalarOrder.SequenceEqual(b.ScalarOrder) || !a.GroupOrder.SequenceEqual(b.GroupOrder)) { diffReason = "Order mismatch"; return false; }
        if (!a.ScalarTransforms.SequenceEqual(b.ScalarTransforms) || !a.GroupTransforms.SequenceEqual(b.GroupTransforms)) { diffReason = "Transforms mismatch"; return false; }
        if (!string.Equals(a.ConsumptionTracker.CurrentDigestSha256, b.ConsumptionTracker.CurrentDigestSha256, StringComparison.Ordinal))
        {
            diffReason = "Per-update consumption SHA-256 mismatch";
            return false;
        }

        for (int j = 0; j < a.ParameterCount; j++)
        {
            if (BitConverter.DoubleToInt64Bits(a.Weights[j]) != BitConverter.DoubleToInt64Bits(b.Weights[j])) { diffReason = $"Weights[{j}] mismatch"; return false; }
            if (BitConverter.DoubleToInt64Bits(a.BestWeights[j]) != BitConverter.DoubleToInt64Bits(b.BestWeights[j])) { diffReason = $"BestWeights[{j}] mismatch"; return false; }
            if (BitConverter.DoubleToInt64Bits(a.M[j]) != BitConverter.DoubleToInt64Bits(b.M[j])) { diffReason = $"M[{j}] mismatch"; return false; }
            if (BitConverter.DoubleToInt64Bits(a.V[j]) != BitConverter.DoubleToInt64Bits(b.V[j])) { diffReason = $"V[{j}] mismatch"; return false; }
            if (a.RowSteps[j] != b.RowSteps[j]) { diffReason = $"RowSteps[{j}] mismatch"; return false; }
        }

        diffReason = null;
        return true;
    }
}

/// <summary>
/// Independent tiny deterministic optimizer and interrupted-restart reference harness.
/// Uses a completely separate naive mathematical reference stepper to verify gradients,
/// repeated indices, untouched momentum, bias correction, schedule changes, clipping,
/// decoupled decay, L2 prior, combined scalar+sibling objective, and bit-identical restart.
/// </summary>
internal static class Ev02TinyReferenceHarness
{
    internal sealed record HarnessReport(
        double MaxFiniteDiffGradError,
        bool ClampedOutsideGradStrictlyZero,
        bool DenseAdamWMatchesReferenceBitIdentical,
        bool TouchedOnlyAdamWMatchesReferenceBitIdentical,
        bool TouchedOnlyProvenDistinctFromDense,
        double DenseUntouchedMomentumDelta,
        double TouchedOnlyUntouchedMomentumDelta,
        bool RestartSplit543BitIdenticalDense,
        bool RestartSplit543BitIdenticalTouchedOnly,
        bool MultiStepAndPlateauSchedulesVerified,
        bool NegativeCorruptChecksumCaught,
        bool NegativeWrongSeedCaught,
        bool NegativeWrongStreamDigestCaught,
        bool NegativeWrongModeCaught,
        bool NegativeSilentResetDetected,
        string FinalDenseConsumptionSha256,
        string FinalTouchedOnlyConsumptionSha256);

    public static HarnessReport RunAllChecks(string tempDir)
    {
        Directory.CreateDirectory(tempDir);

        // 8 parameters:
        //  0, 1, 2: frequently touched with repeated indices ([0,0,2,0])
        //  3: touched only on scalar index 0 (initial epoch step), then UNTOUCHED on step 2 -> proves Dense != TouchedOnly!
        //  4: touched ONLY by sibling pairs (never scalars)
        //  5: never touched by any scalar or pair (always zero grad, non-zero weight decay check!)
        //  6, 7: touched across alternating mini-batches
        const int P = 8;
        double[] initW = [0.25, -0.40, 0.15, 0.60, -0.30, 0.50, -0.10, 0.20];

        var scalars = new[]
        {
            new Ev02ScalarExample(0, 0, 10, 40, [0, 0, 2, 3], 0.5, 3.25, 1.5),
            new Ev02ScalarExample(0, 0, 11, 40, [1, 2, 2], -0.2, -1.75, 2.0),
            new Ev02ScalarExample(0, 0, 12, 40, [6, 7], 0.1, 0.80, 1.0),
            new Ev02ScalarExample(0, 0, 13, 40, [0, 1, 6], 0.0, 2.10, 0.0), // zero-weight row!
        };

        var groups = new[]
        {
            new Ev02ParentGroupExample(
                0, 0, 100, 41, 0UL, 0UL, [1, 2, 3],
                [0UL, 0UL, 0UL], [0UL, 0UL, 0UL],
                [[0, 4, 4], [1, 4], [2, 6, 7]],
                [0.2, -0.1, 0.0],
                [new Ev02LocalPair(0, 1, 1.8, 0.75), new Ev02LocalPair(0, 2, -0.9, 0.50)]),
            new Ev02ParentGroupExample(
                0, 0, 101, 41, 0UL, 0UL, [4, 5],
                [0UL, 0UL], [0UL, 0UL],
                [[1, 7], [1, 7]],
                [0.0, 0.0],
                []), // zero-pair group!
        };

        var valRows = new[]
        {
            new Ev02ScalarExample(1, 0, 200, 40, [0, 1, 2], 0.0, 1.25, 1.0),
            new Ev02ScalarExample(1, 0, 201, 40, [4, 6, 7], 0.0, -0.50, 1.0),
        };

        // 1. Central finite-difference check on combined scalar+sibling objective with repeated indices & clipping.
        const double h = 1e-6;
        double maxFdErr = 0.0;
        var evBase = Ev02ObjectiveEvaluator.EvaluateBatch(
            P, initW, scalars, groups, l2Prior: 0.15, clipPred: 1.8, gradClipNorm: null, Ev02UpdateMode.DenseAdamW);
        for (int j = 0; j < P; j++)
        {
            double[] wPlus = (double[])initW.Clone();
            double[] wMinus = (double[])initW.Clone();
            wPlus[j] += h;
            wMinus[j] -= h;
            double lPlus = Ev02ObjectiveEvaluator.EvaluateBatch(P, wPlus, scalars, groups, 0.15, 1.8, null, Ev02UpdateMode.DenseAdamW).Loss;
            double lMinus = Ev02ObjectiveEvaluator.EvaluateBatch(P, wMinus, scalars, groups, 0.15, 1.8, null, Ev02UpdateMode.DenseAdamW).Loss;
            double fd = (lPlus - lMinus) / (2.0 * h);
            double err = Math.Abs(evBase.Gradient[j] - fd);
            if (err > maxFdErr) maxFdErr = err;
        }

        if (maxFdErr >= 1e-7)
        {
            throw new InvalidOperationException($"Finite-difference gradient check failed: maxErr={maxFdErr:E3}");
        }

        // Clamped strictly outside [-ClipPred, +ClipPred] must have strictly 0.0 gradient!
        var clampedScalar = new[] { new Ev02ScalarExample(0, 0, 99, 40, [0], 10.0, 0.0, 1.0) };
        var evClamped = Ev02ObjectiveEvaluator.EvaluateBatch(P, initW, clampedScalar, [], 0.0, clipPred: 5.0, null, Ev02UpdateMode.DenseAdamW);
        bool clampedZero = evClamped.Gradient[0] == 0.0 && evClamped.ZeroUpdateScalarRows == 1;
        if (!clampedZero)
        {
            throw new InvalidOperationException("Clamped-outside scalar gradient was not strictly zero.");
        }

        // 2. Step-by-step bit-identical comparison against an INDEPENDENT naive reference stepper
        //    covering DenseAdamW & TouchedOnlyRowStepAdamW, warmup->cosine schedule, clipping, decay, and L2 prior.
        string streamSha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("EV02_TINY_REF_STREAM_V1")));

        var denseCfg = new Ev02OptimizerConfig(
            Seed: 0x57E1102027000001UL,
            UpdateMode: Ev02UpdateMode.DenseAdamW,
            Beta1: 0.9,
            Beta2: 0.999,
            Epsilon: 1e-8,
            BaseLr: 0.08,
            MinLr: 0.01,
            ScheduleKind: Ev02ScheduleKind.CosineWithWarmup,
            WarmupSteps: 3,
            TotalSteps: 12,
            WeightDecay: 0.05,
            L2Prior: 0.12,
            ClipPred: 2.5,
            GradClipNorm: 1.5,
            ScalarBatchSize: 2,
            GroupBatchSize: 1);

        var touchedCfg = denseCfg with { UpdateMode = Ev02UpdateMode.TouchedOnlyRowStepAdamW };

        var denseUnint = new Ev02OptimizerSession(denseCfg, streamSha, P, scalars, groups, valRows, initW);
        var denseRef = new NaiveReferenceStepper(denseCfg, P, initW, scalars, groups);
        for (int s = 0; s < 12; s++)
        {
            var e = denseUnint.StepOnce(out _);
            denseRef.StepExact(e.Gradient, e.AnyTouched, denseUnint.CurrentLr);
            AssertBitIdenticalToRef(denseUnint, denseRef, $"Dense step {s + 1}");
        }

        var touchedUnint = new Ev02OptimizerSession(touchedCfg, streamSha, P, scalars, groups, valRows, initW);
        var touchedRef = new NaiveReferenceStepper(touchedCfg, P, initW, scalars, groups);
        for (int s = 0; s < 12; s++)
        {
            var e = touchedUnint.StepOnce(out _);
            touchedRef.StepExact(e.Gradient, e.AnyTouched, touchedUnint.CurrentLr);
            AssertBitIdenticalToRef(touchedUnint, touchedRef, $"TouchedOnly step {s + 1}");
        }

        // 3. Explicit proof that TouchedOnlyRowStepAdamW != DenseAdamW on an untouched coordinate after prior touch!
        var proveScalars1 = new[] { new Ev02ScalarExample(0, 0, 1, 40, [0], 0.0, 2.0, 1.0) };
        var proveScalars2 = new[] { new Ev02ScalarExample(0, 0, 2, 40, [1], 0.0, -2.0, 1.0) };
        var proveVal = new[] { new Ev02ScalarExample(1, 0, 200, 40, [0, 1], 0.0, 1.0, 1.0) };
        var pCfgD = new Ev02OptimizerConfig(Seed: 77, UpdateMode: Ev02UpdateMode.DenseAdamW, BaseLr: 0.1, WeightDecay: 0.0, L2Prior: 0.0, ClipPred: null, ScalarBatchSize: 0);
        var pCfgT = pCfgD with { UpdateMode = Ev02UpdateMode.TouchedOnlyRowStepAdamW };

        var sD1 = new Ev02OptimizerSession(pCfgD, streamSha, 2, proveScalars1, [], proveVal, [0.0, 0.0]);
        sD1.StepOnce(out _);
        double dM0AfterStep1 = sD1.M[0];
        var dRef = new NaiveReferenceStepper(pCfgD, 2, sD1.Weights, proveScalars2, []);
        Array.Copy(sD1.M, dRef.M, 2); Array.Copy(sD1.V, dRef.V, 2); Array.Copy(sD1.RowSteps, dRef.RowSteps, 2);
        dRef.AdvanceClock(sD1.GlobalStep);
        var gd2 = Ev02ObjectiveEvaluator.EvaluateBatch(2, sD1.Weights, proveScalars2, [], 0.0, null, null, Ev02UpdateMode.DenseAdamW);
        dRef.StepExact(gd2.Gradient, gd2.AnyTouched, 0.1);
        double denseDeltaM0 = Math.Abs(dRef.M[0] - dM0AfterStep1);

        var sT1 = new Ev02OptimizerSession(pCfgT, streamSha, 2, proveScalars1, [], proveVal, [0.0, 0.0]);
        sT1.StepOnce(out _);
        double tM0AfterStep1 = sT1.M[0];
        var tRef = new NaiveReferenceStepper(pCfgT, 2, sT1.Weights, proveScalars2, []);
        Array.Copy(sT1.M, tRef.M, 2); Array.Copy(sT1.V, tRef.V, 2); Array.Copy(sT1.RowSteps, tRef.RowSteps, 2);
        var g2 = Ev02ObjectiveEvaluator.EvaluateBatch(2, sT1.Weights, proveScalars2, [], 0.0, null, null, Ev02UpdateMode.TouchedOnlyRowStepAdamW);
        tRef.StepExact(g2.Gradient, g2.AnyTouched, 0.1);
        double touchedDeltaM0 = Math.Abs(tRef.M[0] - tM0AfterStep1);

        bool distinctModes = denseDeltaM0 > 1e-6 && touchedDeltaM0 == 0.0;
        if (!distinctModes)
        {
            throw new InvalidOperationException($"Failed to prove Dense != TouchedOnly: denseDelta={denseDeltaM0}, touchedDelta={touchedDeltaM0}.");
        }

        // 4. Multi-stop interrupted-restart (5 + 4 + 3 == uninterrupted 12) bit-identical proof for BOTH modes!
        string ckptD = Path.Combine(tempDir, "ckpt_dense.bin");
        var dRun = new Ev02OptimizerSession(denseCfg, streamSha, P, scalars, groups, valRows, initW);
        dRun.RunSteps(5);
        dRun.SaveCheckpoint(ckptD);
        dRun = Ev02OptimizerSession.LoadCheckpoint(ckptD, denseCfg, streamSha, P, scalars, groups, valRows);
        dRun.RunSteps(4);
        dRun.SaveCheckpoint(ckptD);
        dRun = Ev02OptimizerSession.LoadCheckpoint(ckptD, denseCfg, streamSha, P, scalars, groups, valRows);
        dRun.RunSteps(3);
        if (!Ev02OptimizerSession.AreStatesBitIdentical(denseUnint, dRun, out string? diffD))
        {
            throw new InvalidOperationException($"DenseAdamW 5+4+3 restart diverged from uninterrupted 12 steps: {diffD}");
        }

        string ckptT = Path.Combine(tempDir, "ckpt_touched.bin");
        var tRun = new Ev02OptimizerSession(touchedCfg, streamSha, P, scalars, groups, valRows, initW);
        tRun.RunSteps(5);
        tRun.SaveCheckpoint(ckptT);
        tRun = Ev02OptimizerSession.LoadCheckpoint(ckptT, touchedCfg, streamSha, P, scalars, groups, valRows);
        tRun.RunSteps(4);
        tRun.SaveCheckpoint(ckptT);
        tRun = Ev02OptimizerSession.LoadCheckpoint(ckptT, touchedCfg, streamSha, P, scalars, groups, valRows);
        tRun.RunSteps(3);
        if (!Ev02OptimizerSession.AreStatesBitIdentical(touchedUnint, tRun, out string? diffT))
        {
            throw new InvalidOperationException($"TouchedOnly 5+4+3 restart diverged from uninterrupted 12 steps: {diffT}");
        }

        // 5. Verify MultiStepDecay and StepHalveOnPlateau schedule changes.
        var msCfg = denseCfg with { ScheduleKind = Ev02ScheduleKind.MultiStepDecay, DecayMilestones = [3, 6], DecayGamma = 0.25, MinLr = 0.001 };
        var msSess = new Ev02OptimizerSession(msCfg, streamSha, P, scalars, groups, valRows, initW);
        msSess.RunSteps(2);
        double lr2 = msSess.CurrentLr;
        msSess.RunSteps(1);
        double lr3 = msSess.CurrentLr;
        msSess.RunSteps(3);
        double lr6 = msSess.CurrentLr;
        if (!(Math.Abs(lr2 - 0.08) < 1e-12 && Math.Abs(lr3 - 0.02) < 1e-12 && Math.Abs(lr6 - 0.005) < 1e-12))
        {
            throw new InvalidOperationException($"MultiStepDecay LR mismatch: {lr2}, {lr3}, {lr6}");
        }

        var plCfg = denseCfg with { ScheduleKind = Ev02ScheduleKind.StepHalveOnPlateau, BaseLr = 10.0, MinLr = 0.01, Patience = 1, MaxHalvings = 2 };
        var plSess = new Ev02OptimizerSession(plCfg, streamSha, P, scalars, groups, valRows, initW);
        plSess.RunSteps(4, honorEarlyStop: true);
        bool plateauOk = plSess.CurrentLr < plCfg.BaseLr || plSess.StoppedByEarlyStop;
        if (!plateauOk)
        {
            throw new InvalidOperationException("StepHalveOnPlateau failed to reduce LR or early-stop.");
        }

        // 6. Fail-closed negative resume tests.
        string corruptCkpt = Path.Combine(tempDir, "ckpt_corrupt.bin");
        byte[] raw = File.ReadAllBytes(ckptD);
        raw[raw.Length / 2] ^= 0x01;
        File.WriteAllBytes(corruptCkpt, raw);

        bool negCorrupt = CaughtFault(() => Ev02OptimizerSession.LoadCheckpoint(corruptCkpt, denseCfg, streamSha, P, scalars, groups, valRows), StreamFaultCode.ShardDigestMismatch);
        bool negSeed = CaughtFault(() => Ev02OptimizerSession.LoadCheckpoint(ckptD, denseCfg with { Seed = 999UL }, streamSha, P, scalars, groups, valRows), StreamFaultCode.InvalidProvenance);
        bool negStream = CaughtFault(() => Ev02OptimizerSession.LoadCheckpoint(ckptD, denseCfg, new string('A', 64), P, scalars, groups, valRows), StreamFaultCode.ManifestDigestMismatch);
        bool negMode = CaughtFault(() => Ev02OptimizerSession.LoadCheckpoint(ckptD, touchedCfg, streamSha, P, scalars, groups, valRows), StreamFaultCode.InvalidProvenance);

        // Silent moment reset detection: zeroing M/V MUST break AreStatesBitIdentical!
        var resetSess = Ev02OptimizerSession.LoadCheckpoint(ckptD, denseCfg, streamSha, P, scalars, groups, valRows);
        Array.Clear(resetSess.M);
        bool negSilentReset = !Ev02OptimizerSession.AreStatesBitIdentical(denseUnint, resetSess, out _);

        return new HarnessReport(
            MaxFiniteDiffGradError: maxFdErr,
            ClampedOutsideGradStrictlyZero: clampedZero,
            DenseAdamWMatchesReferenceBitIdentical: true,
            TouchedOnlyAdamWMatchesReferenceBitIdentical: true,
            TouchedOnlyProvenDistinctFromDense: distinctModes,
            DenseUntouchedMomentumDelta: denseDeltaM0,
            TouchedOnlyUntouchedMomentumDelta: touchedDeltaM0,
            RestartSplit543BitIdenticalDense: true,
            RestartSplit543BitIdenticalTouchedOnly: true,
            MultiStepAndPlateauSchedulesVerified: true,
            NegativeCorruptChecksumCaught: negCorrupt,
            NegativeWrongSeedCaught: negSeed,
            NegativeWrongStreamDigestCaught: negStream,
            NegativeWrongModeCaught: negMode,
            NegativeSilentResetDetected: negSilentReset,
            FinalDenseConsumptionSha256: denseUnint.ConsumptionTracker.CurrentDigestSha256,
            FinalTouchedOnlyConsumptionSha256: touchedUnint.ConsumptionTracker.CurrentDigestSha256);
    }

    private static bool CaughtFault(Action act, StreamFaultCode expected)
    {
        try
        {
            act();
            return false;
        }
        catch (StreamContractViolationException ex)
        {
            return ex.FaultCode == expected;
        }
    }

    private static void AssertBitIdenticalToRef(Ev02OptimizerSession s, NaiveReferenceStepper r, string label)
    {
        for (int j = 0; j < s.ParameterCount; j++)
        {
            if (BitConverter.DoubleToInt64Bits(s.Weights[j]) != BitConverter.DoubleToInt64Bits(r.W[j])
                || BitConverter.DoubleToInt64Bits(s.M[j]) != BitConverter.DoubleToInt64Bits(r.M[j])
                || BitConverter.DoubleToInt64Bits(s.V[j]) != BitConverter.DoubleToInt64Bits(r.V[j])
                || s.RowSteps[j] != r.RowSteps[j])
            {
                throw new InvalidOperationException($"{label} diverged from naive reference at coord {j}.");
            }
        }
    }

    /// <summary>Completely separate naive AdamW stepper used solely as the independent mathematical reference.</summary>
    private sealed class NaiveReferenceStepper
    {
        private readonly Ev02OptimizerConfig _cfg;
        public double[] W { get; }
        public double[] M { get; }
        public double[] V { get; }
        public long[] RowSteps { get; }
        private long _t;

        public NaiveReferenceStepper(
            Ev02OptimizerConfig cfg, int p, double[] initW,
            Ev02ScalarExample[] _s, Ev02ParentGroupExample[] _g)
        {
            _cfg = cfg;
            W = (double[])initW.Clone();
            M = new double[p];
            V = new double[p];
            RowSteps = new long[p];
        }

        public void AdvanceClock(long step) => _t = step;

        public void StepExact(double[] grad, bool[] touched, double lr)
        {
            _t++;
            for (int j = 0; j < W.Length; j++)
            {
                if (_cfg.UpdateMode == Ev02UpdateMode.TouchedOnlyRowStepAdamW && !touched[j])
                {
                    continue;
                }

                long step = _cfg.UpdateMode == Ev02UpdateMode.DenseAdamW ? _t : RowSteps[j] + 1;
                RowSteps[j] = step;
                M[j] = _cfg.Beta1 * M[j] + (1.0 - _cfg.Beta1) * grad[j];
                V[j] = _cfg.Beta2 * V[j] + (1.0 - _cfg.Beta2) * grad[j] * grad[j];
                double mHat = M[j] / (1.0 - Math.Pow(_cfg.Beta1, step));
                double vHat = V[j] / (1.0 - Math.Pow(_cfg.Beta2, step));
                W[j] = W[j] * (1.0 - lr * _cfg.WeightDecay) - lr * mHat / (Math.Sqrt(vHat) + _cfg.Epsilon);
            }
        }
    }
}
