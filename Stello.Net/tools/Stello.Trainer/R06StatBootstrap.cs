using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace Stello.Trainer;

/// <summary>
/// Exact canonical PCG64 (<c>PCG-XSL-RR-128/64</c>) PRNG seeded via the standard NumPy-compatible
/// <c>SeedSequence</c> pool mixer (128-bit state, 128-bit odd increment, multiplier
/// <c>0x2360ED051FC65DA44385DF649FCCF645</c>, unbiased rejection-sampled bounded integers).
/// Used for exact <c>R06-STAT</c> (<c>seed = 60607</c>, <c>100,000</c> draws) and deterministic
/// <c>OD-02</c> <c>RES_SP05_PILOT</c> / <c>DEV_ROT_0</c> partitioning.
/// </summary>
internal struct Pcg64
{
    public const ulong DefaultR06StatSeed = 60_607UL;
    public const int DefaultR06StatDraws = 100_000;

    private static readonly UInt128 Multiplier = new(0x2360_ED05_1FC6_5DA4UL, 0x4385_DF64_9FCC_F645UL);

    private UInt128 _state;
    private readonly UInt128 _inc;

    public Pcg64(ulong seed)
    {
        (UInt128 initState, UInt128 initSeq) = ExpandSeedSequence(seed);
        _state = UInt128.Zero;
        _inc = (initSeq << 1) | UInt128.One;
        Step();
        _state += initState;
        Step();
    }

    public Pcg64(UInt128 initState, UInt128 initSeq)
    {
        _state = UInt128.Zero;
        _inc = (initSeq << 1) | UInt128.One;
        Step();
        _state += initState;
        Step();
    }

    private Pcg64(UInt128 rawState, UInt128 rawInc, bool _)
    {
        _state = rawState;
        _inc = rawInc;
    }

    /// <summary>Exports the exact internal 128-bit state and odd increment for bit-identical restart.</summary>
    public readonly (UInt128 State, UInt128 Inc) ExportState() => (_state, _inc);

    /// <summary>Restores a <see cref="Pcg64"/> instance directly from exact exported <c>(state, inc)</c>.</summary>
    public static Pcg64 FromState(UInt128 state, UInt128 inc)
    {
        if ((inc & UInt128.One) != UInt128.One)
        {
            throw new ArgumentException("PCG64 increment must be odd.", nameof(inc));
        }

        return new Pcg64(state, inc, true);
    }

    private void Step()
    {
        _state = _state * Multiplier + _inc;
    }

    public ulong NextUInt64()
    {
        Step();
        ulong hi = (ulong)(_state >> 64);
        ulong lo = (ulong)_state;
        return BitOperations.RotateRight(hi ^ lo, (int)(hi >> 58));
    }

    public ulong NextBounded(ulong bound)
    {
        if (bound <= 1UL) return 0UL;
        ulong threshold = (0UL - bound) % bound;
        while (true)
        {
            ulong r = NextUInt64();
            if (r >= threshold)
            {
                return r % bound;
            }
        }
    }

    public int NextInt(int bound)
    {
        if (bound <= 0) throw new ArgumentOutOfRangeException(nameof(bound), "Bound must be positive.");
        return (int)NextBounded((ulong)bound);
    }

    /// <summary>Deterministic Fisher-Yates shuffle in place using this PCG64 stream.</summary>
    public void Shuffle<T>(Span<T> items)
    {
        for (int i = items.Length - 1; i > 0; i--)
        {
            int j = NextInt(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }

    /// <summary>
    /// Exact NumPy <c>SeedSequence(seed).generate_state(4, dtype=uint64)</c> expansion into
    /// <c>(initState, initSeq)</c> 128-bit values for canonical PCG64 initialization.
    /// </summary>
    internal static (UInt128 InitState, UInt128 InitSeq) ExpandSeedSequence(ulong seed)
    {
        const uint InitA = 0x43b0d7e5U;
        const uint MultA = 0x931e8875U;
        const uint InitB = 0x8b51f9ddU;
        const uint MultB = 0x58f38dedU;
        const uint MixMultL = 0xca01f9ddU;
        const uint MixMultR = 0x4973f715U;
        const int XShift = 16;

        uint lo32 = (uint)(seed & 0xFFFF_FFFFUL);
        uint hi32 = (uint)(seed >> 32);
        Span<uint> entropy = hi32 != 0 ? [lo32, hi32] : [lo32];

        uint hashConst = InitA;
        uint HashMix(uint value)
        {
            value ^= hashConst;
            hashConst *= MultA;
            value *= hashConst;
            value ^= value >> XShift;
            return value;
        }

        static uint Mix(uint x, uint y)
        {
            uint result = MixMultL * x - MixMultR * y;
            result ^= result >> XShift;
            return result;
        }

        Span<uint> pool = stackalloc uint[4];
        for (int i = 0; i < 4; i++)
        {
            pool[i] = HashMix(i < entropy.Length ? entropy[i] : 0U);
        }

        for (int iSrc = 0; iSrc < 4; iSrc++)
        {
            for (int iDst = 0; iDst < 4; iDst++)
            {
                if (iSrc != iDst)
                {
                    pool[iDst] = Mix(pool[iDst], HashMix(pool[iSrc]));
                }
            }
        }

        for (int iSrc = 4; iSrc < entropy.Length; iSrc++)
        {
            for (int iDst = 0; iDst < 4; iDst++)
            {
                pool[iDst] = Mix(pool[iDst], HashMix(entropy[iSrc]));
            }
        }

        // Generate 8 uint32 words -> 4 uint64 words -> two 128-bit values (big-endian pair matching NumPy PCG64)
        Span<uint> words = stackalloc uint[8];
        uint genConst = InitB;
        for (int i = 0; i < 8; i++)
        {
            uint v = pool[i & 3];
            v ^= genConst;
            genConst *= MultB;
            v *= genConst;
            v ^= v >> XShift;
            words[i] = v;
        }

        ulong s0 = ((ulong)words[1] << 32) | words[0];
        ulong s1 = ((ulong)words[3] << 32) | words[2];
        ulong s2 = ((ulong)words[5] << 32) | words[4];
        ulong s3 = ((ulong)words[7] << 32) | words[6];

        return (new UInt128(s0, s1), new UInt128(s2, s3));
    }
}

/// <summary>
/// Single observation belonging to a ply-8 D4 canonical family and frozen stratum for <c>R06-STAT</c>.
/// </summary>
internal readonly record struct R06Observation(
    string FamilyKey,
    string StratumKey,
    double ValueA,
    double ValueB = 0.0,
    double Weight = 1.0);

internal sealed record R06FamilySummary(
    string StratumKey,
    string FamilyKey,
    int ObservationCount,
    double TotalWeight,
    double MeanA,
    double MeanB,
    double MeanDiff);

internal sealed record R06StatSummary(
    string MetricName,
    ulong Seed,
    int Draws,
    int MultiplicityM,
    double AdjustedConfidenceLevel,
    int DistinctStrata,
    int DistinctFamilies,
    int TotalObservations,
    double EffectiveFamilies,
    double MaxSingleFamilyShare,
    double PointEqualFamilyA,
    double PointEqualFamilyB,
    double PointEqualFamilyDiff,
    double PointObservationWeightedDiff,
    double BootstrapMeanDiff,
    double BootstrapStandardError,
    double Ci95Lower,
    double Ci95Upper,
    double AdjustedCiLower,
    double AdjustedCiUpper,
    double LeaveLargestWeightFamilyOutDiff,
    string LargestWeightFamilyDigest,
    double LeaveMostInfluentialFamilyOutMinDiff,
    string MostInfluentialFamilyDigest,
    bool IsDegenerate);

/// <summary>
/// Exact <c>R06-STAT</c> ply-8 family-clustered stratified bootstrap engine:
/// averages within original ply-8 D4 family, gives equal family weight within frozen strata (and reports
/// observation/start-weighted sensitivity), sorts strata and family keys lexicographically, resamples whole
/// families within strata jointly across arms using <see cref="Pcg64"/> (<c>seed = 60607</c>, <c>100,000</c> draws),
/// computes differences inside every draw, extracts central percentile <c>1 - 0.05/m</c> intervals (linear
/// interpolation), and computes exact leave-largest-family-out and effective-family concentration diagnostics.
/// </summary>
internal static class R06StatBootstrap
{
    public static R06StatSummary Compute(
        string metricName,
        IReadOnlyList<R06Observation> observations,
        int multiplicityM = 6,
        int draws = Pcg64.DefaultR06StatDraws,
        ulong seed = Pcg64.DefaultR06StatSeed,
        IReadOnlyCollection<string>? requiredStrata = null,
        IReadOnlyDictionary<string, double>? frozenStratumWeights = null)
    {
        if (observations is null || observations.Count == 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.EmptyRequiredCell,
                $"R06-STAT metric '{metricName}' received 0 observations.");
        }

        if (multiplicityM < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(multiplicityM), "Multiplicity m must be >= 1.");
        }

        if (draws < 100)
        {
            throw new ArgumentOutOfRangeException(nameof(draws), "Bootstrap draws must be >= 100.");
        }

        // Group observations by (StratumKey, FamilyKey)
        var byStratum = new SortedDictionary<string, SortedDictionary<string, (int Count, double W, double SumWA, double SumWB)>>(StringComparer.Ordinal);
        double obsTotalW = 0.0, obsSumWA = 0.0, obsSumWB = 0.0;

        foreach (R06Observation obs in observations)
        {
            if (string.IsNullOrWhiteSpace(obs.FamilyKey))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.InvalidProvenance,
                    $"R06-STAT metric '{metricName}' contains an observation with empty FamilyKey.");
            }

            if (double.IsNaN(obs.Weight) || double.IsInfinity(obs.Weight) || obs.Weight <= 0.0)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.InvalidProvenance,
                    $"R06-STAT metric '{metricName}' contains invalid non-positive observation weight {obs.Weight}.");
            }

            if (double.IsNaN(obs.ValueA) || double.IsInfinity(obs.ValueA) || double.IsNaN(obs.ValueB) || double.IsInfinity(obs.ValueB))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.InvalidLabel,
                    $"R06-STAT metric '{metricName}' contains NaN/Infinity value.");
            }

            string stratum = string.IsNullOrEmpty(obs.StratumKey) ? "ALL" : obs.StratumKey;
            if (!byStratum.TryGetValue(stratum, out var famMap))
            {
                famMap = new SortedDictionary<string, (int, double, double, double)>(StringComparer.Ordinal);
                byStratum[stratum] = famMap;
            }

            famMap.TryGetValue(obs.FamilyKey, out var cur);
            famMap[obs.FamilyKey] = (
                cur.Count + 1,
                cur.W + obs.Weight,
                cur.SumWA + obs.Weight * obs.ValueA,
                cur.SumWB + obs.Weight * obs.ValueB);

            obsTotalW += obs.Weight;
            obsSumWA += obs.Weight * obs.ValueA;
            obsSumWB += obs.Weight * obs.ValueB;
        }

        if (requiredStrata is not null)
        {
            foreach (string req in requiredStrata)
            {
                if (!byStratum.TryGetValue(req, out var fm) || fm.Count < 2)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.EmptyRequiredCell,
                        $"R06-STAT required stratum '{req}' is missing or has < 2 distinct families (found {fm?.Count ?? 0}).");
                }
            }
        }

        // Build sorted per-stratum family arrays and frozen stratum weights
        int sCount = byStratum.Count;
        string[] stratumNames = new string[sCount];
        R06FamilySummary[][] stratumFamilies = new R06FamilySummary[sCount][];
        double[] stratumWeights = new double[sCount];
        double weightSum = 0.0;
        int totalFamilies = 0;

        int si = 0;
        foreach (KeyValuePair<string, SortedDictionary<string, (int Count, double W, double SumWA, double SumWB)>> kv in byStratum)
        {
            if (kv.Value.Count < 2)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.EmptyRequiredCell,
                    $"R06-STAT stratum '{kv.Key}' has only {kv.Value.Count} family (< 2 required for non-degenerate family clustering).");
            }

            stratumNames[si] = kv.Key;
            var arr = new R06FamilySummary[kv.Value.Count];
            int fi = 0;
            foreach (KeyValuePair<string, (int Count, double W, double SumWA, double SumWB)> fk in kv.Value)
            {
                double meanA = fk.Value.SumWA / fk.Value.W;
                double meanB = fk.Value.SumWB / fk.Value.W;
                arr[fi++] = new R06FamilySummary(kv.Key, fk.Key, fk.Value.Count, fk.Value.W, meanA, meanB, meanA - meanB);
            }

            stratumFamilies[si] = arr;
            totalFamilies += arr.Length;
            double sw = frozenStratumWeights is not null && frozenStratumWeights.TryGetValue(kv.Key, out double explicitW)
                ? explicitW
                : arr.Length;
            if (sw <= 0.0)
            {
                throw new ArgumentException($"Stratum weight for '{kv.Key}' must be positive.");
            }

            stratumWeights[si] = sw;
            weightSum += sw;
            si++;
        }

        for (int s = 0; s < sCount; s++)
        {
            stratumWeights[s] /= weightSum;
        }

        // Point estimates (equal families within stratum, weighted across strata)
        double pointA = 0.0, pointB = 0.0;
        for (int s = 0; s < sCount; s++)
        {
            R06FamilySummary[] fams = stratumFamilies[s];
            double sA = 0.0, sB = 0.0;
            for (int f = 0; f < fams.Length; f++)
            {
                sA += fams[f].MeanA;
                sB += fams[f].MeanB;
            }

            pointA += stratumWeights[s] * (sA / fams.Length);
            pointB += stratumWeights[s] * (sB / fams.Length);
        }

        double pointDiff = pointA - pointB;
        double obsWeightedDiff = (obsSumWA - obsSumWB) / obsTotalW;

        // Effective families & max single-family share across global distinct families (weight-based)
        var globalFamWeight = new SortedDictionary<string, double>(StringComparer.Ordinal);
        for (int s = 0; s < sCount; s++)
        {
            foreach (R06FamilySummary fam in stratumFamilies[s])
            {
                globalFamWeight.TryGetValue(fam.FamilyKey, out double cur);
                globalFamWeight[fam.FamilyKey] = cur + fam.TotalWeight;
            }
        }

        double sumW = 0.0, sumW2 = 0.0, maxW = 0.0;
        string largestWeightFam = "";
        foreach (KeyValuePair<string, double> kv in globalFamWeight)
        {
            sumW += kv.Value;
            sumW2 += kv.Value * kv.Value;
            if (kv.Value > maxW)
            {
                maxW = kv.Value;
                largestWeightFam = kv.Key;
            }
        }

        double fEff = sumW2 > 0.0 ? (sumW * sumW) / sumW2 : 0.0;
        double maxShare = sumW > 0.0 ? maxW / sumW : 1.0;

        // Leave-largest-weight-family-out AND leave-most-influential-family-out (min remaining diff)
        double ComputeWithoutFamily(string excludedFam)
        {
            double acc = 0.0;
            double activeSW = 0.0;
            for (int s = 0; s < sCount; s++)
            {
                R06FamilySummary[] fams = stratumFamilies[s];
                double dSum = 0.0;
                int kept = 0;
                for (int f = 0; f < fams.Length; f++)
                {
                    if (fams[f].FamilyKey == excludedFam) continue;
                    dSum += fams[f].MeanDiff;
                    kept++;
                }

                if (kept > 0)
                {
                    acc += stratumWeights[s] * (dSum / kept);
                    activeSW += stratumWeights[s];
                }
            }

            return activeSW > 0.0 ? acc / activeSW : 0.0;
        }

        double llfoLargestWeight = ComputeWithoutFamily(largestWeightFam);
        double minRemainingDiff = double.PositiveInfinity;
        string mostInfluentialFam = largestWeightFam;
        foreach (string famKey in globalFamWeight.Keys)
        {
            double rem = ComputeWithoutFamily(famKey);
            if (rem < minRemainingDiff)
            {
                minRemainingDiff = rem;
                mostInfluentialFam = famKey;
            }
        }

        // Exact R06-STAT stratified whole-family bootstrap (PCG64 seed=60607, 100,000 draws)
        // Differences computed INSIDE each draw!
        double[][] famA = new double[sCount][];
        double[][] famB = new double[sCount][];
        for (int s = 0; s < sCount; s++)
        {
            int n = stratumFamilies[s].Length;
            famA[s] = new double[n];
            famB[s] = new double[n];
            for (int f = 0; f < n; f++)
            {
                famA[s][f] = stratumFamilies[s][f].MeanA;
                famB[s][f] = stratumFamilies[s][f].MeanB;
            }
        }

        var rng = new Pcg64(seed);
        var bootDiffs = new double[draws];
        double sumBoot = 0.0;

        for (int b = 0; b < draws; b++)
        {
            double drawA = 0.0;
            double drawB = 0.0;
            for (int s = 0; s < sCount; s++)
            {
                double[] aArr = famA[s];
                double[] bArr = famB[s];
                int n = aArr.Length;
                double sA = 0.0;
                double sB = 0.0;
                for (int k = 0; k < n; k++)
                {
                    int idx = rng.NextInt(n);
                    sA += aArr[idx];
                    sB += bArr[idx];
                }

                double w = stratumWeights[s] / n;
                drawA += w * sA;
                drawB += w * sB;
            }

            double diff = drawA - drawB;
            bootDiffs[b] = diff;
            sumBoot += diff;
        }

        double bootMean = sumBoot / draws;
        double varSum = 0.0;
        for (int b = 0; b < draws; b++)
        {
            double d = bootDiffs[b] - bootMean;
            varSum += d * d;
        }

        double bootSe = Math.Sqrt(varSum / (draws - 1));
        Array.Sort(bootDiffs);

        double alphaAdj = 0.05 / multiplicityM;
        double ci95Lo = LinearPercentile(bootDiffs, 0.025);
        double ci95Hi = LinearPercentile(bootDiffs, 0.975);
        double adjLo = LinearPercentile(bootDiffs, alphaAdj * 0.5);
        double adjHi = LinearPercentile(bootDiffs, 1.0 - alphaAdj * 0.5);
        bool degenerate = Math.Abs(adjHi - adjLo) <= 1e-15 && bootSe <= 1e-15;

        return new R06StatSummary(
            MetricName: metricName,
            Seed: seed,
            Draws: draws,
            MultiplicityM: multiplicityM,
            AdjustedConfidenceLevel: 1.0 - alphaAdj,
            DistinctStrata: sCount,
            DistinctFamilies: globalFamWeight.Count,
            TotalObservations: observations.Count,
            EffectiveFamilies: fEff,
            MaxSingleFamilyShare: maxShare,
            PointEqualFamilyA: pointA,
            PointEqualFamilyB: pointB,
            PointEqualFamilyDiff: pointDiff,
            PointObservationWeightedDiff: obsWeightedDiff,
            BootstrapMeanDiff: bootMean,
            BootstrapStandardError: bootSe,
            Ci95Lower: ci95Lo,
            Ci95Upper: ci95Hi,
            AdjustedCiLower: adjLo,
            AdjustedCiUpper: adjHi,
            LeaveLargestWeightFamilyOutDiff: llfoLargestWeight,
            LargestWeightFamilyDigest: HashFamilyKeyBlindSafe(largestWeightFam),
            LeaveMostInfluentialFamilyOutMinDiff: minRemainingDiff,
            MostInfluentialFamilyDigest: HashFamilyKeyBlindSafe(mostInfluentialFam),
            IsDegenerate: degenerate);
    }

    internal static string HashFamilyKeyBlindSafe(string familyKey)
    {
        byte[] digest = SHA256.HashData(Encoding.UTF8.GetBytes(familyKey));
        return Convert.ToHexString(digest)[..16];
    }

    internal static double LinearPercentile(double[] sorted, double p)
    {
        if (sorted.Length == 0) return 0.0;
        if (sorted.Length == 1) return sorted[0];
        double clamped = Math.Clamp(p, 0.0, 1.0);
        double pos = clamped * (sorted.Length - 1);
        int lo = (int)Math.Floor(pos);
        int hi = Math.Min(sorted.Length - 1, lo + 1);
        double frac = pos - lo;
        return sorted[lo] + frac * (sorted[hi] - sorted[lo]);
    }
}
