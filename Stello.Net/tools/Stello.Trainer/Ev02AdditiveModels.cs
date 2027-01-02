using System.Diagnostics;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Stello.Engine;
using Stello.Engine.Evaluation;

namespace Stello.Trainer;

/// <summary>
/// Verified 1-to-1 structural bridge between <see cref="F16OrbitGeometry"/>'s 72,819 dense folded rows
/// (<c>corner9</c>, <c>edge+2x</c>, <c>hv2</c>, <c>center10</c>) and <see cref="PatternSet.Stello16"/>
/// (shape indices 5, 8, 0, 13 respectively) plus <see cref="FoldedIndex"/>.
/// </summary>
internal sealed class F16Stello16Bridge
{
    public static F16Stello16Bridge Instance { get; } = new();

    private readonly int[] _orbitToShapeIdx;
    private readonly int[] _rowToShapeIdx;
    private readonly int[] _rowToRawRep;
    private readonly int[] _rowToFoldedWeightIdx;

    private F16Stello16Bridge()
    {
        F16OrbitGeometry geom = F16OrbitGeometry.Instance;
        PatternSet s16 = PatternSet.Stello16;
        var folded = new FoldedIndex(s16);

        _orbitToShapeIdx = new int[F16OrbitGeometry.OrbitCount];
        _rowToShapeIdx = new int[F16OrbitGeometry.ExpectedTotalFoldedRows];
        _rowToRawRep = new int[F16OrbitGeometry.ExpectedTotalFoldedRows];
        _rowToFoldedWeightIdx = new int[F16OrbitGeometry.ExpectedTotalFoldedRows];

        for (int o = 0; o < F16OrbitGeometry.OrbitCount; o++)
        {
            string name = geom.OrbitNames[o];
            int shapeIdx = -1;
            for (int si = 0; si < s16.Shapes.Count; si++)
            {
                if (string.Equals(s16.Shapes[si].Name, name, StringComparison.Ordinal))
                {
                    shapeIdx = si;
                    break;
                }
            }

            if (shapeIdx < 0)
            {
                throw new InvalidOperationException($"PatternSet.Stello16 missing orbit shape '{name}'.");
            }

            PatternShape sh = s16.Shapes[shapeIdx];
            int offset = geom.OrbitOffsets[o];
            int count = geom.OrbitFoldedCounts[o];
            if (sh.Representatives.Count != count)
            {
                throw new InvalidOperationException($"Representative count mismatch for '{name}': {sh.Representatives.Count} != {count}.");
            }

            _orbitToShapeIdx[o] = shapeIdx;
            for (int r = 0; r < count; r++)
            {
                int dense = offset + r;
                int rawRep = sh.Representatives[r];
                _rowToShapeIdx[dense] = shapeIdx;
                _rowToRawRep[dense] = rawRep;
                _rowToFoldedWeightIdx[dense] = folded.Of(s16.Offsets[shapeIdx] + rawRep);
            }
        }
    }

    public int ShapeIndexOfOrbit(int orbitIdx) => _orbitToShapeIdx[orbitIdx];
    public int ShapeIndexOfRow(int denseRow) => _rowToShapeIdx[denseRow];
    public int RawRepresentativeOfRow(int denseRow) => _rowToRawRep[denseRow];
    public int FoldedWeightIndexOfRow(int denseRow) => _rowToFoldedWeightIdx[denseRow];

    /// <summary>Self-verifies that the 16 F16 folded rows match the corresponding 16 features of <see cref="PatternSet.Stello16"/>.</summary>
    public void VerifyBoardAlignment(ulong own, ulong opp)
    {
        F16OrbitGeometry geom = F16OrbitGeometry.Instance;
        PatternSet s16 = PatternSet.Stello16;
        var folded = new FoldedIndex(s16);

        Span<int> f16Rows = stackalloc int[F16OrbitGeometry.OccurrenceCount];
        geom.ExtractOccurrences(own, opp, f16Rows);
        var f16Set = new List<int>(F16OrbitGeometry.OccurrenceCount);
        for (int i = 0; i < F16OrbitGeometry.OccurrenceCount; i++)
        {
            f16Set.Add(_rowToFoldedWeightIdx[f16Rows[i]]);
        }

        f16Set.Sort();

        var targetShapes = new HashSet<int>(_orbitToShapeIdx);
        Span<int> raw = stackalloc int[s16.FeatureCount];
        s16.Indices(own, opp, raw);
        var s16Set = new List<int>(F16OrbitGeometry.OccurrenceCount);
        for (int f = 0; f < s16.FeatureCount; f++)
        {
            PatternShape sh = s16.ShapeOf(f);
            int sIdx = -1;
            for (int si = 0; si < s16.Shapes.Count; si++)
            {
                if (ReferenceEquals(s16.Shapes[si], sh)) { sIdx = si; break; }
            }

            if (targetShapes.Contains(sIdx))
            {
                s16Set.Add(folded.Of(raw[f]));
            }
        }

        s16Set.Sort();
        if (f16Set.Count != s16Set.Count || !f16Set.SequenceEqual(s16Set))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                "F16OrbitGeometry <-> PatternSet.Stello16 alignment check failed.");
        }
    }

    /// <summary>
    /// Folds an <c>int16[72819]</c> same-16-occurrence additive residual (with <c>Q == UnitsPerDisc</c>)
    /// directly into a reloaded <see cref="EvalWeights"/> <c>STELLOEV v4</c> copy (fail-closed on Int16 overflow).
    /// </summary>
    public EvalWeights FoldResidualIntoEvalWeights(EvalWeights baseL0, ReadOnlySpan<short> residualTicks72819)
    {
        if (baseL0.Set.Name != PatternSet.Stello16.Name)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                $"F16 residual fold requires stello16 base, got '{baseL0.Set.Name}'.");
        }

        if (residualTicks72819.Length != F16OrbitGeometry.ExpectedTotalFoldedRows)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                $"F16 residual length must be {F16OrbitGeometry.ExpectedTotalFoldedRows}, got {residualTicks72819.Length}.");
        }

        PatternSet s16 = PatternSet.Stello16;
        // Precompute raw delta per shape offset.
        var deltaByRaw = new int[s16.RawSize];
        for (int dense = 0; dense < F16OrbitGeometry.ExpectedTotalFoldedRows; dense++)
        {
            int d = residualTicks72819[dense];
            if (d == 0) continue;
            int shIdx = _rowToShapeIdx[dense];
            int rawRep = _rowToRawRep[dense];
            PatternShape sh = s16.Shapes[shIdx];
            int shOff = s16.Offsets[shIdx];
            for (int raw = 0; raw < sh.Size; raw++)
            {
                if (sh.Fold[raw] == rawRep)
                {
                    deltaByRaw[shOff + raw] += d;
                }
            }
        }

        var stages = baseL0.Stages;
        var stageOf = Enumerable.Range(0, 65).Select(d => (byte)baseL0.StageOf(d)).ToArray();
        var newWeights = new short[stages][];
        short[][]? newMob = baseL0.HasMobility ? new short[stages][] : null;
        short[][]? newMob2d = baseL0.HasMobility2D ? new short[stages][] : null;

        for (int st = 0; st < stages; st++)
        {
            ReadOnlySpan<short> src = baseL0.StageWeights(st);
            var dst = new short[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                int sum = src[i] + deltaByRaw[i];
                if (sum < short.MinValue || sum > short.MaxValue)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.InvalidLabel,
                        $"Int16 overflow folding F16 residual into L0 stage {st} raw index {i}: {src[i]} + {deltaByRaw[i]} = {sum}.");
                }

                dst[i] = (short)sum;
            }

            newWeights[st] = dst;
            if (newMob is not null) newMob[st] = baseL0.StageMobilityWeights(st).ToArray();
            if (newMob2d is not null) newMob2d[st] = baseL0.StageMobility2DResiduals(st).ToArray();
        }

        return new EvalWeights(s16, stageOf, baseL0.UnitsPerDisc, newWeights, newMob, newMob2d);
    }
}

/// <summary>Record of a frozen reloaded <c>L0</c> base and its exact unrounded raw-sum cache.</summary>
internal sealed record Ev02FrozenBaseRecord(
    string ModelId,
    string PatternSetName,
    int Stages,
    int UnitsPerDisc,
    bool HasMobility,
    bool HasMobility2D,
    ulong Seed,
    string StreamPreShuffleSha256,
    long BinBytes,
    string BinSha256,
    long RawCacheBytes,
    string RawCacheSha256,
    long FloatCkptBytes,
    string FloatCkptSha256,
    int RawCacheBoardCount,
    int MaxAbsRawTick,
    bool D4InvarianceVerified,
    long IndependentOracleDiffs);

/// <summary>
/// Exports, reloads, and verifies frozen <c>L0</c> deployed integer bytes (<c>STELLOEV v4</c>, <c>stello16</c> + 2D mobility)
/// together with the exact unrounded integer raw-sum cache (<c>EV02L0RW</c>) per seed.
/// </summary>
internal static class Ev02FrozenBase
{
    private const uint RawMagicHead = 0x3230_5645; // "EV02"
    private const uint RawMagicTail = 0x5752_304C; // "L0RW"
    private const int RawVersion = 1;

    /// <summary>
    /// Completely independent 64-bit integer evaluator computing the exact unrounded raw tick sum
    /// directly from pattern + 1D mobility + 2D mobility residual tables (does NOT call <see cref="EvalWeights.Evaluate"/>).
    /// </summary>
    public static long IndependentEvaluateRawTicks(EvalWeights weights, ulong own, ulong opp)
    {
        PatternSet set = weights.Set;
        Span<int> indices = stackalloc int[set.FeatureCount];
        set.Indices(own, opp, indices);
        int discs = BitOperations.PopCount(own | opp);
        int stage = weights.StageOf(discs);

        ReadOnlySpan<short> pat = weights.StageWeights(stage);
        long sum = 0L;
        for (int i = 0; i < indices.Length; i++)
        {
            sum += pat[indices[i]];
        }

        if (weights.HasMobility)
        {
            ReadOnlySpan<short> mob = weights.StageMobilityWeights(stage);
            int om = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(own, opp)));
            int pm = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(opp, own)));
            sum += mob[om];
            sum += mob[EvalWeights.MobilitySlotsPerSide + pm];
            if (weights.HasMobility2D)
            {
                ReadOnlySpan<short> m2d = weights.StageMobility2DResiduals(stage);
                int binIdx = EvalWeights.CoarseMobBin(om) * EvalWeights.Mobility2DBins + EvalWeights.CoarseMobBin(pm);
                sum += m2d[binIdx];
            }
        }

        return sum;
    }

    public static short RoundAwayToInt16(double value, int units)
    {
        double scaled = value * units;
        long rounded = (long)Math.Round(scaled, MidpointRounding.AwayFromZero);
        if (rounded < short.MinValue || rounded > short.MaxValue)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidLabel,
                $"Int16 overflow exporting trained weight ({value} * {units} = {rounded}).");
        }

        return (short)rounded;
    }

    public static EvalWeights BuildEvalWeightsFromStageFloats(
        FoldedIndex folded,
        byte[] stageOf,
        int units,
        double[]?[] stageFloats,
        bool mobility,
        bool mobility2d)
    {
        int stages = stageFloats.Length;
        bool[] done = Enumerable.Range(0, stages).Select(s => stageFloats[s] is not null).ToArray();
        if (!done.Any(x => x))
        {
            throw new StreamContractViolationException(StreamFaultCode.EmptyRequiredCell, "No trained stages available to export.");
        }

        var wByStage = new short[stages][];
        short[][]? mByStage = mobility ? new short[stages][] : null;
        short[][]? m2ByStage = mobility2d ? new short[stages][] : null;

        for (int st = 0; st < stages; st++)
        {
            int src = TrainCommand.PickNearestTrainedStage(st, done);
            double[] vec = stageFloats[src]!;
            var table = new short[folded.Set.RawSize];
            for (int s = 0; s < folded.Set.Shapes.Count; s++)
            {
                PatternShape sh = folded.Set.Shapes[s];
                int off = folded.Set.Offsets[s];
                for (int raw = 0; raw < sh.Size; raw++)
                {
                    int wIdx = folded.Of(off + raw);
                    table[off + raw] = RoundAwayToInt16(vec[wIdx], units);
                }
            }

            wByStage[st] = table;

            if (mByStage is not null)
            {
                var mob = new short[EvalWeights.MobilityWeightsPerStage];
                for (int i = 0; i < mob.Length; i++)
                {
                    mob[i] = RoundAwayToInt16(vec[folded.Count + i], units);
                }

                mByStage[st] = mob;
            }

            if (m2ByStage is not null)
            {
                var m2 = new short[EvalWeights.Mobility2DResidualsPerStage];
                int baseIdx = folded.Count + EvalWeights.MobilityWeightsPerStage;
                for (int i = 0; i < m2.Length; i++)
                {
                    m2[i] = RoundAwayToInt16(vec[baseIdx + i], units);
                }

                m2ByStage[st] = m2;
            }
        }

        return new EvalWeights(folded.Set, stageOf, units, wByStage, mByStage, m2ByStage);
    }

    public static (Ev02FrozenBaseRecord Record, EvalWeights ReloadedModel, int[] ReloadedRawTicks) ExportAndVerifyFrozenL0(
        string modelId,
        string outDir,
        ulong seed,
        string streamPreShuffleSha256,
        EvalWeights weightsToExport,
        double[]?[] preQuantFloatWeights,
        IReadOnlyList<(ulong Own, ulong Opp)> boardsForRawCache)
    {
        Directory.CreateDirectory(outDir);
        string binPath = Path.Combine(outDir, $"{modelId}.bin");
        string rawPath = Path.Combine(outDir, $"{modelId}.l0raw");
        string ckptPath = Path.Combine(outDir, $"{modelId}.float.ckpt");

        using (FileStream fs = File.Create(binPath))
        {
            weightsToExport.Write(fs);
        }

        CoordRoundOptimizer.SaveCheckpoints(ckptPath, preQuantFloatWeights);

        // Reload strictly from disk and verify exact integer raw ticks + D4 invariance!
        EvalWeights reloaded = EvalWeights.Load(binPath);
        string binSha = Provenance.FileSha256(binPath).ToUpperInvariant();
        long binBytes = new FileInfo(binPath).Length;

        var rawTicks = new int[boardsForRawCache.Count];
        long oracleDiffs = 0;
        int maxAbsRaw = 0;
        for (int i = 0; i < boardsForRawCache.Count; i++)
        {
            (ulong own, ulong opp) = boardsForRawCache[i];
            long ind = IndependentEvaluateRawTicks(reloaded, own, opp);
            int ev = reloaded.Evaluate(own, opp);
            if (ind != ev) oracleDiffs++;
            rawTicks[i] = checked((int)ind);
            int abs = Math.Abs(rawTicks[i]);
            if (abs > maxAbsRaw) maxAbsRaw = abs;

            // Verify 8-symmetry D4 invariance on the first 64 boards (or all if smaller).
            if (i < 64)
            {
                for (int sym = 1; sym < 8; sym++)
                {
                    ulong tOwn = Symmetry.Apply(own, sym);
                    ulong tOpp = Symmetry.Apply(opp, sym);
                    long tInd = IndependentEvaluateRawTicks(reloaded, tOwn, tOpp);
                    if (tInd != ind)
                    {
                        throw new StreamContractViolationException(
                            StreamFaultCode.InvalidProvenance,
                            $"Frozen L0 D4 invariance failure at board #{i} sym={sym}: {tInd} != {ind}.");
                    }
                }
            }
        }

        if (oracleDiffs != 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidLabel,
                $"Frozen L0 independent raw-sum oracle mismatch count: {oracleDiffs}.");
        }

        SaveRawCache(rawPath, binSha, seed, reloaded.UnitsPerDisc, streamPreShuffleSha256, rawTicks);
        int[] reloadedRaw = LoadAndVerifyRawCache(rawPath, binSha, seed, reloaded.UnitsPerDisc, streamPreShuffleSha256, boardsForRawCache.Count);

        string rawSha = Provenance.FileSha256(rawPath).ToUpperInvariant();
        long rawBytes = new FileInfo(rawPath).Length;
        string ckptSha = Provenance.FileSha256(ckptPath).ToUpperInvariant();
        long ckptBytes = new FileInfo(ckptPath).Length;

        var rec = new Ev02FrozenBaseRecord(
            ModelId: modelId,
            PatternSetName: reloaded.Set.Name,
            Stages: reloaded.Stages,
            UnitsPerDisc: reloaded.UnitsPerDisc,
            HasMobility: reloaded.HasMobility,
            HasMobility2D: reloaded.HasMobility2D,
            Seed: seed,
            StreamPreShuffleSha256: streamPreShuffleSha256.ToUpperInvariant(),
            BinBytes: binBytes,
            BinSha256: binSha,
            RawCacheBytes: rawBytes,
            RawCacheSha256: rawSha,
            FloatCkptBytes: ckptBytes,
            FloatCkptSha256: ckptSha,
            RawCacheBoardCount: reloadedRaw.Length,
            MaxAbsRawTick: maxAbsRaw,
            D4InvarianceVerified: true,
            IndependentOracleDiffs: oracleDiffs);

        return (rec, reloaded, reloadedRaw);
    }

    /// <summary>Quantizes a single stage's float parameter vector into raw pattern and optional 1D/2D mobility Int16 tables.</summary>
    public static (short[] Pattern, short[]? Mobility, short[]? Mobility2D) QuantizeSingleStage(
        FoldedIndex folded,
        double[] stageVec,
        int units,
        bool mobility,
        bool mobility2d)
    {
        var table = new short[folded.Set.RawSize];
        for (int s = 0; s < folded.Set.Shapes.Count; s++)
        {
            PatternShape sh = folded.Set.Shapes[s];
            int off = folded.Set.Offsets[s];
            for (int raw = 0; raw < sh.Size; raw++)
            {
                int wIdx = folded.Of(off + raw);
                table[off + raw] = RoundAwayToInt16(stageVec[wIdx], units);
            }
        }

        short[]? mob = null;
        if (mobility)
        {
            mob = new short[EvalWeights.MobilityWeightsPerStage];
            for (int i = 0; i < mob.Length; i++)
            {
                mob[i] = RoundAwayToInt16(stageVec[folded.Count + i], units);
            }
        }

        short[]? m2 = null;
        if (mobility2d)
        {
            m2 = new short[EvalWeights.Mobility2DResidualsPerStage];
            int baseIdx = folded.Count + EvalWeights.MobilityWeightsPerStage;
            for (int i = 0; i < m2.Length; i++)
            {
                m2[i] = RoundAwayToInt16(stageVec[baseIdx + i], units);
            }
        }

        return (table, mob, m2);
    }

    /// <summary>Independent 64-bit integer evaluator over a single stage's quantized Int16 tables.</summary>
    public static long IndependentEvaluateSingleStageRawTicks(
        PatternSet set,
        ReadOnlySpan<short> pat,
        ReadOnlySpan<short> mob,
        ReadOnlySpan<short> mob2d,
        ulong own,
        ulong opp)
    {
        Span<int> indices = stackalloc int[set.FeatureCount];
        set.Indices(own, opp, indices);
        long sum = 0L;
        for (int i = 0; i < indices.Length; i++)
        {
            sum += pat[indices[i]];
        }

        if (!mob.IsEmpty)
        {
            int om = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(own, opp)));
            int pm = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(opp, own)));
            sum += mob[om];
            sum += mob[EvalWeights.MobilitySlotsPerSide + pm];
            if (!mob2d.IsEmpty)
            {
                int binIdx = EvalWeights.CoarseMobBin(om) * EvalWeights.Mobility2DBins + EvalWeights.CoarseMobBin(pm);
                sum += mob2d[binIdx];
            }
        }

        return sum;
    }

    /// <summary>
    /// Streams exact <c>EV02L0RW</c> v1 format from per-stage raw Int32 tick temp files without loading all
    /// boards or raw ticks into RAM simultaneously. Writes atomically via <c>.tmp</c> + <see cref="File.Move"/>.
    /// </summary>
    public static void SaveRawCacheStreaming(
        string path,
        string l0BinSha256,
        ulong seed,
        int unitsPerDisc,
        string streamSha256,
        int totalCount,
        IEnumerable<string> perStageRawTickTempFiles)
    {
        string full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        string tmp = full + ".tmp";

        byte[] header;
        using (var ms = new MemoryStream())
        using (var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
        {
            bw.Write(RawMagicHead);
            bw.Write(RawMagicTail);
            bw.Write(RawVersion);
            bw.Write(l0BinSha256.ToUpperInvariant());
            bw.Write(seed);
            bw.Write(unitsPerDisc);
            bw.Write(streamSha256.ToUpperInvariant());
            bw.Write(totalCount);
            bw.Flush();
            header = ms.ToArray();
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long bytesWritten = 0;
        byte[] buf = new byte[65_536];
        using (var outFs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 65_536))
        {
            outFs.Write(header);
            hash.AppendData(header);

            foreach (string stageFile in perStageRawTickTempFiles)
            {
                using var inFs = new FileStream(stageFile, FileMode.Open, FileAccess.Read, FileShare.Read, 65_536);
                int read;
                while ((read = inFs.Read(buf, 0, buf.Length)) > 0)
                {
                    outFs.Write(buf, 0, read);
                    hash.AppendData(buf.AsSpan(0, read));
                    bytesWritten += read;
                }
            }

            long expectedBytes = (long)totalCount * sizeof(int);
            if (bytesWritten != expectedBytes)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.UnaccountedRows,
                    $"Streaming L0_raw byte count mismatch: wrote {bytesWritten} B, expected {expectedBytes} B ({totalCount} ints).");
            }

            byte[] digest = hash.GetHashAndReset();
            outFs.Write(digest);
        }

        File.Move(tmp, full, overwrite: true);
    }

    /// <summary>
    /// Streams and cryptographically verifies an <c>EV02L0RW</c> v1 cache file without loading the full file into RAM.
    /// </summary>
    public static (long Bytes, string Sha256, int MaxAbsRawTick) VerifyRawCacheStreaming(
        string path,
        string expectedL0BinSha256,
        ulong expectedSeed,
        int expectedUnitsPerDisc,
        string expectedStreamSha256,
        int expectedCount)
    {
        var fi = new FileInfo(path);
        if (!fi.Exists || fi.Length < 44)
        {
            throw new StreamContractViolationException(StreamFaultCode.TruncatedTail, "L0_raw cache file missing or truncated.");
        }

        long payloadLen = fi.Length - 32;
        using var fileHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var payloadHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65_536);

        // Parse header via bounded read (header is always < 1 KiB).
        int hdrMax = (int)Math.Min(payloadLen, 1024);
        byte[] hdrBuf = new byte[hdrMax];
        int hdrRead = 0;
        while (hdrRead < hdrMax)
        {
            int r = fs.Read(hdrBuf, hdrRead, hdrMax - hdrRead);
            if (r == 0) break;
            hdrRead += r;
        }

        string l0Sha;
        ulong seed;
        int u;
        string streamSha;
        int count;
        long hdrEnd;
        using (var ms = new MemoryStream(hdrBuf, 0, hdrRead, writable: false))
        using (var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: true))
        {
            if (br.ReadUInt32() != RawMagicHead || br.ReadUInt32() != RawMagicTail || br.ReadInt32() != RawVersion)
            {
                throw new StreamContractViolationException(StreamFaultCode.InvalidProvenance, "L0_raw cache header invalid.");
            }

            l0Sha = br.ReadString();
            seed = br.ReadUInt64();
            u = br.ReadInt32();
            streamSha = br.ReadString();
            count = br.ReadInt32();
            hdrEnd = ms.Position;
        }

        if (!string.Equals(l0Sha, expectedL0BinSha256, StringComparison.OrdinalIgnoreCase)
            || seed != expectedSeed
            || u != expectedUnitsPerDisc
            || !string.Equals(streamSha, expectedStreamSha256, StringComparison.OrdinalIgnoreCase)
            || count != expectedCount)
        {
            throw new StreamContractViolationException(StreamFaultCode.ManifestDigestMismatch, "L0_raw cache binding mismatch.");
        }

        long expectedPayloadLen = hdrEnd + (long)count * sizeof(int);
        if (payloadLen != expectedPayloadLen)
        {
            throw new StreamContractViolationException(StreamFaultCode.TruncatedTail, "L0_raw cache payload length mismatch.");
        }

        fileHash.AppendData(hdrBuf.AsSpan(0, (int)hdrEnd));
        payloadHash.AppendData(hdrBuf.AsSpan(0, (int)hdrEnd));

        int maxAbs = 0;
        byte[] carry = new byte[4];
        int carryLen = 0;

        void ProcessTickBytes(ReadOnlySpan<byte> data)
        {
            fileHash.AppendData(data);
            payloadHash.AppendData(data);
            int pos = 0;
            if (carryLen > 0)
            {
                int need = 4 - carryLen;
                int take = Math.Min(need, data.Length);
                data[..take].CopyTo(carry.AsSpan(carryLen));
                carryLen += take;
                pos += take;
                if (carryLen == 4)
                {
                    int v = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(carry);
                    int abs = v == int.MinValue ? int.MaxValue : Math.Abs(v);
                    if (abs > maxAbs) maxAbs = abs;
                    carryLen = 0;
                }
            }

            while (pos + 4 <= data.Length)
            {
                int v = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(data.Slice(pos, 4));
                int abs = v == int.MinValue ? int.MaxValue : Math.Abs(v);
                if (abs > maxAbs) maxAbs = abs;
                pos += 4;
            }

            if (pos < data.Length)
            {
                data[pos..].CopyTo(carry);
                carryLen = data.Length - pos;
            }
        }

        if (hdrRead > hdrEnd)
        {
            ProcessTickBytes(hdrBuf.AsSpan((int)hdrEnd, hdrRead - (int)hdrEnd));
        }

        long remaining = payloadLen - hdrRead;
        byte[] buf = new byte[65_536];
        while (remaining > 0)
        {
            int toRead = (int)Math.Min(buf.Length, remaining);
            int got = fs.Read(buf, 0, toRead);
            if (got == 0)
            {
                throw new StreamContractViolationException(StreamFaultCode.TruncatedTail, "L0_raw cache unexpected EOF.");
            }

            ProcessTickBytes(buf.AsSpan(0, got));
            remaining -= got;
        }

        byte[] storedDigest = new byte[32];
        int dGot = 0;
        while (dGot < 32)
        {
            int r = fs.Read(storedDigest, dGot, 32 - dGot);
            if (r == 0) throw new StreamContractViolationException(StreamFaultCode.TruncatedTail, "L0_raw cache digest truncated.");
            dGot += r;
        }

        fileHash.AppendData(storedDigest);
        byte[] actualPayloadDigest = payloadHash.GetHashAndReset();
        if (!CryptographicOperations.FixedTimeEquals(storedDigest, actualPayloadDigest))
        {
            throw new StreamContractViolationException(StreamFaultCode.ShardDigestMismatch, "L0_raw cache SHA-256 verification failed.");
        }

        return (fi.Length, Convert.ToHexString(fileHash.GetHashAndReset()), maxAbs);
    }

    public static void SaveRawCache(
        string path,
        string l0BinSha256,
        ulong seed,
        int unitsPerDisc,
        string streamSha256,
        ReadOnlySpan<int> rawTicks)
    {
        string full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        string tmp = full + ".tmp";

        byte[] payload;
        using (var ms = new MemoryStream())
        using (var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
        {
            bw.Write(RawMagicHead);
            bw.Write(RawMagicTail);
            bw.Write(RawVersion);
            bw.Write(l0BinSha256.ToUpperInvariant());
            bw.Write(seed);
            bw.Write(unitsPerDisc);
            bw.Write(streamSha256.ToUpperInvariant());
            bw.Write(rawTicks.Length);
            for (int i = 0; i < rawTicks.Length; i++)
            {
                bw.Write(rawTicks[i]);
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
    }

    public static int[] LoadAndVerifyRawCache(
        string path,
        string expectedL0BinSha256,
        ulong expectedSeed,
        int expectedUnitsPerDisc,
        string expectedStreamSha256,
        int expectedCount)
    {
        byte[] all = File.ReadAllBytes(path);
        if (all.Length < 44)
        {
            throw new StreamContractViolationException(StreamFaultCode.TruncatedTail, "L0_raw cache file truncated.");
        }

        ReadOnlySpan<byte> payload = all.AsSpan(0, all.Length - 32);
        ReadOnlySpan<byte> stored = all.AsSpan(all.Length - 32, 32);
        if (!CryptographicOperations.FixedTimeEquals(stored, SHA256.HashData(payload)))
        {
            throw new StreamContractViolationException(StreamFaultCode.ShardDigestMismatch, "L0_raw cache SHA-256 verification failed.");
        }

        using var ms = new MemoryStream(all, 0, all.Length - 32, writable: false);
        using var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: true);

        if (br.ReadUInt32() != RawMagicHead || br.ReadUInt32() != RawMagicTail || br.ReadInt32() != RawVersion)
        {
            throw new StreamContractViolationException(StreamFaultCode.InvalidProvenance, "L0_raw cache header invalid.");
        }

        string l0Sha = br.ReadString();
        ulong seed = br.ReadUInt64();
        int u = br.ReadInt32();
        string streamSha = br.ReadString();
        int count = br.ReadInt32();

        if (!string.Equals(l0Sha, expectedL0BinSha256, StringComparison.OrdinalIgnoreCase)
            || seed != expectedSeed
            || u != expectedUnitsPerDisc
            || !string.Equals(streamSha, expectedStreamSha256, StringComparison.OrdinalIgnoreCase)
            || count != expectedCount)
        {
            throw new StreamContractViolationException(StreamFaultCode.ManifestDigestMismatch, "L0_raw cache binding mismatch.");
        }

        var ticks = new int[count];
        for (int i = 0; i < count; i++) ticks[i] = br.ReadInt32();
        if (ms.Position != ms.Length)
        {
            throw new StreamContractViolationException(StreamFaultCode.TruncatedTail, "L0_raw cache trailing bytes detected.");
        }

        return ticks;
    }

    public static double[] ExtractStageFloatWeightsFromEvalWeights(EvalWeights weights, FoldedIndex folded, int stage)
    {
        int total = folded.Count
            + (weights.HasMobility ? EvalWeights.MobilityWeightsPerStage : 0)
            + (weights.HasMobility2D ? EvalWeights.Mobility2DResidualsPerStage : 0);
        var vec = new double[total];
        double invU = 1.0 / weights.UnitsPerDisc;
        ReadOnlySpan<short> pat = weights.StageWeights(stage);

        for (int s = 0; s < folded.Set.Shapes.Count; s++)
        {
            PatternShape sh = folded.Set.Shapes[s];
            int off = folded.Set.Offsets[s];
            foreach (int rep in sh.Representatives)
            {
                vec[folded.Of(off + rep)] = pat[off + rep] * invU;
            }
        }

        if (weights.HasMobility)
        {
            ReadOnlySpan<short> mob = weights.StageMobilityWeights(stage);
            for (int i = 0; i < mob.Length; i++) vec[folded.Count + i] = mob[i] * invU;
        }

        if (weights.HasMobility2D)
        {
            ReadOnlySpan<short> m2 = weights.StageMobility2DResiduals(stage);
            int baseIdx = folded.Count + EvalWeights.MobilityWeightsPerStage;
            for (int i = 0; i < m2.Length; i++) vec[baseIdx + i] = m2[i] * invU;
        }

        return vec;
    }
}

/// <summary>Standalone checksummed binary residual table (<c>EV02LPR1</c>) for same-16-occurrence <c>L+</c> additive control.</summary>
internal sealed record Ev02F16AdditiveResidual(
    string L0BinSha256,
    string F16GeometrySha256,
    ulong Seed,
    int UnitsPerDisc,
    int QuantScaleQ,
    short[] ResidualValues72819,
    string FileSha256)
{
    private const uint MagicHead = 0x3230_5645; // "EV02"
    private const uint MagicTail = 0x3152_504C; // "LPR1"
    private const int Version = 1;

    public static string Save(
        string path,
        string l0BinSha256,
        ulong seed,
        int unitsPerDisc,
        int quantScaleQ,
        ReadOnlySpan<short> values72819)
    {
        if (values72819.Length != F16OrbitGeometry.ExpectedTotalFoldedRows)
        {
            throw new ArgumentException($"Expected {F16OrbitGeometry.ExpectedTotalFoldedRows} rows.", nameof(values72819));
        }

        if (unitsPerDisc < 1 || quantScaleQ < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(quantScaleQ));
        }

        string full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        string tmp = full + ".tmp";

        byte[] payload;
        using (var ms = new MemoryStream())
        using (var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
        {
            bw.Write(MagicHead);
            bw.Write(MagicTail);
            bw.Write(Version);
            bw.Write(l0BinSha256.ToUpperInvariant());
            bw.Write(F16OrbitGeometry.Instance.GeometrySha256.ToUpperInvariant());
            bw.Write(seed);
            bw.Write(unitsPerDisc);
            bw.Write(quantScaleQ);
            bw.Write(values72819.Length);
            for (int i = 0; i < values72819.Length; i++)
            {
                bw.Write(values72819[i]);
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

    public static Ev02F16AdditiveResidual Load(string path, string expectedL0BinSha256)
    {
        byte[] all = File.ReadAllBytes(path);
        if (all.Length < 44)
        {
            throw new StreamContractViolationException(StreamFaultCode.TruncatedTail, "EV02LPR1 residual file truncated.");
        }

        ReadOnlySpan<byte> payload = all.AsSpan(0, all.Length - 32);
        ReadOnlySpan<byte> stored = all.AsSpan(all.Length - 32, 32);
        if (!CryptographicOperations.FixedTimeEquals(stored, SHA256.HashData(payload)))
        {
            throw new StreamContractViolationException(StreamFaultCode.ShardDigestMismatch, "EV02LPR1 SHA-256 mismatch.");
        }

        using var ms = new MemoryStream(all, 0, all.Length - 32, writable: false);
        using var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: true);

        if (br.ReadUInt32() != MagicHead || br.ReadUInt32() != MagicTail || br.ReadInt32() != Version)
        {
            throw new StreamContractViolationException(StreamFaultCode.InvalidProvenance, "EV02LPR1 header invalid.");
        }

        string l0Sha = br.ReadString();
        string geomSha = br.ReadString();
        ulong seed = br.ReadUInt64();
        int u = br.ReadInt32();
        int q = br.ReadInt32();
        int len = br.ReadInt32();

        if (!string.Equals(l0Sha, expectedL0BinSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ManifestDigestMismatch,
                "EV02LPR1 residual is bound to a different L0 base SHA-256.");
        }

        if (!string.Equals(geomSha, F16OrbitGeometry.Instance.GeometrySha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                "EV02LPR1 F16 geometry SHA-256 mismatch.");
        }

        if (len != F16OrbitGeometry.ExpectedTotalFoldedRows)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                $"EV02LPR1 row count mismatch: {len} != {F16OrbitGeometry.ExpectedTotalFoldedRows}.");
        }

        var values = new short[len];
        for (int i = 0; i < len; i++) values[i] = br.ReadInt16();
        if (ms.Position != ms.Length)
        {
            throw new StreamContractViolationException(StreamFaultCode.TruncatedTail, "EV02LPR1 trailing bytes detected.");
        }

        return new Ev02F16AdditiveResidual(
            l0Sha.ToUpperInvariant(),
            geomSha.ToUpperInvariant(),
            seed,
            u,
            q,
            values,
            Convert.ToHexString(SHA256.HashData(all)));
    }
}

/// <summary>Result record emitted by the budget-matched <c>L+</c> additive control driver.</summary>
internal sealed record Ev02LPlusControlResult(
    string ArmName,
    string ParentL0BinSha256,
    ulong Seed,
    int UpdateBudget,
    int UpdatesExecuted,
    long ScalarConsumptions,
    long ParentGroupConsumptions,
    long ReliablePairConsumptions,
    double WallSeconds,
    double InitialValMse,
    double BestValMse,
    long BestStep,
    string PreShuffleConsumptionSha256,
    string PerUpdateConsumptionSha256,
    string OutputArtifactSha256,
    long OutputArtifactBytes,
    string? FoldedBinSha256,
    long ClippedResidualRows,
    long NonZeroResidualRows,
    int QuantScaleQ,
    bool ZeroTickFoldParityVerified);

/// <summary>
/// Budget-matched <c>L+</c> additive control driver implementing BOTH required controls from frozen <c>L0_raw</c>:
/// <list type="bullet">
/// <item><c>L+_refit</c>: additive-only refit of full <c>stello16 + 1D/2D mobility</c> starting from reloaded frozen <c>L0</c>.</item>
/// <item><c>L+_f16_residual</c>: same-16-occurrence (72,819-row) additive residual over fixed unrounded <c>L0_raw</c>,
/// matching <c>F16 K8</c> / <c>W32</c>'s exact occurrences, objective, seed, and update budget.</item>
/// </list>
/// </summary>
internal static class Ev02LPlusDriver
{
    public static (Ev02ScalarExample[] Scalars, Ev02ParentGroupExample[] Groups, Ev02ScalarExample[] ValRows)
        EncodeForStello16(
            Ev02StageStream stream,
            FoldedIndex folded,
            bool mobility,
            bool mobility2d,
            Func<ulong, ulong, double>? basePredDiscs = null,
            int workers = 1)
    {
        int patFeats = folded.Set.FeatureCount;
        int totalFeats = patFeats + (mobility ? 2 : 0) + (mobility2d ? 1 : 0);
        int mobBaseOwn = folded.Count;
        int mobBaseOpp = folded.Count + EvalWeights.MobilitySlotsPerSide;
        int mob2dBase = folded.Count + EvalWeights.MobilityWeightsPerStage;

        int[] EncodeOne(ulong own, ulong opp)
        {
            Span<int> raw = stackalloc int[patFeats];
            folded.Set.Indices(own, opp, raw);
            var idx = new int[totalFeats];
            for (int f = 0; f < patFeats; f++) idx[f] = folded.Of(raw[f]);
            if (mobility)
            {
                int om = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(own, opp)));
                int pm = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(opp, own)));
                idx[patFeats] = mobBaseOwn + om;
                idx[patFeats + 1] = mobBaseOpp + pm;
                if (mobility2d)
                {
                    idx[patFeats + 2] = mob2dBase + EvalWeights.CoarseMobBin(om) * EvalWeights.Mobility2DBins + EvalWeights.CoarseMobBin(pm);
                }
            }

            return idx;
        }

        var scalars = new Ev02ScalarExample[stream.Scalars.Count];
        if (workers > 1 && scalars.Length >= 1024)
        {
            Parallel.For(0, scalars.Length, new ParallelOptions { MaxDegreeOfParallelism = workers }, i =>
            {
                var s = stream.Scalars[i];
                scalars[i] = new Ev02ScalarExample(
                    s.DirIdx, s.ShardIdx, s.OriginalRowIdx, s.StageDest,
                    EncodeOne(s.Own, s.Opponent),
                    basePredDiscs is null ? 0.0 : basePredDiscs(s.Own, s.Opponent),
                    s.ScoreDiscs, s.FinalWeight, s.Own, s.Opponent);
            });
        }
        else
        {
            for (int i = 0; i < scalars.Length; i++)
            {
                var s = stream.Scalars[i];
                scalars[i] = new Ev02ScalarExample(
                    s.DirIdx, s.ShardIdx, s.OriginalRowIdx, s.StageDest,
                    EncodeOne(s.Own, s.Opponent),
                    basePredDiscs is null ? 0.0 : basePredDiscs(s.Own, s.Opponent),
                    s.ScoreDiscs, s.FinalWeight, s.Own, s.Opponent);
            }
        }

        var groups = new Ev02ParentGroupExample[stream.ParentGroups.Count];
        if (workers > 1 && groups.Length >= 256)
        {
            Parallel.For(0, groups.Length, new ParallelOptions { MaxDegreeOfParallelism = workers }, g =>
            {
                var pg = stream.ParentGroups[g];
                int n = pg.Children.Length;
                var cOwns = new ulong[n];
                var cOpps = new ulong[n];
                var cFeats = new int[n][];
                var cBase = new double[n];
                for (int c = 0; c < n; c++)
                {
                    cOwns[c] = pg.Children[c].Own;
                    cOpps[c] = pg.Children[c].Opponent;
                    cFeats[c] = EncodeOne(cOwns[c], cOpps[c]);
                    cBase[c] = basePredDiscs is null ? 0.0 : basePredDiscs(cOwns[c], cOpps[c]);
                }

                var pairs = pg.LocalPairs
                    .Select(p => new Ev02LocalPair(p.ChildA, p.ChildB, p.DiffTarget, p.Lambda))
                    .ToArray();
                groups[g] = new Ev02ParentGroupExample(
                    pg.DirIdx, pg.ShardIdx, pg.OriginalGroupIdx, pg.StageDest,
                    pg.ParentOwn, pg.ParentOpp, pg.ChildSquares, cOwns, cOpps, cFeats, cBase, pairs);
            });
        }
        else
        {
            for (int g = 0; g < groups.Length; g++)
            {
                var pg = stream.ParentGroups[g];
                int n = pg.Children.Length;
                var cOwns = new ulong[n];
                var cOpps = new ulong[n];
                var cFeats = new int[n][];
                var cBase = new double[n];
                for (int c = 0; c < n; c++)
                {
                    cOwns[c] = pg.Children[c].Own;
                    cOpps[c] = pg.Children[c].Opponent;
                    cFeats[c] = EncodeOne(cOwns[c], cOpps[c]);
                    cBase[c] = basePredDiscs is null ? 0.0 : basePredDiscs(cOwns[c], cOpps[c]);
                }

                var pairs = pg.LocalPairs
                    .Select(p => new Ev02LocalPair(p.ChildA, p.ChildB, p.DiffTarget, p.Lambda))
                    .ToArray();
                groups[g] = new Ev02ParentGroupExample(
                    pg.DirIdx, pg.ShardIdx, pg.OriginalGroupIdx, pg.StageDest,
                    pg.ParentOwn, pg.ParentOpp, pg.ChildSquares, cOwns, cOpps, cFeats, cBase, pairs);
            }
        }

        var valRows = new Ev02ScalarExample[stream.ValEarlyStopRows.Count];
        for (int i = 0; i < stream.ValEarlyStopRows.Count; i++)
        {
            var v = stream.ValEarlyStopRows[i];
            valRows[i] = new Ev02ScalarExample(
                v.DirIdx, v.ShardIdx, v.OriginalRowIdx, v.StageDest,
                EncodeOne(v.Own, v.Opponent),
                basePredDiscs is null ? 0.0 : basePredDiscs(v.Own, v.Opponent),
                v.ScoreDiscs, 1.0, v.Own, v.Opponent);
        }

        return (scalars, groups, valRows);
    }

    public static (Ev02ScalarExample[] Scalars, Ev02ParentGroupExample[] Groups, Ev02ScalarExample[] ValRows)
        EncodeForF16Residual(Ev02StageStream stream, EvalWeights frozenL0, int workers = 1)
    {
        F16OrbitGeometry geom = F16OrbitGeometry.Instance;
        double invU = 1.0 / frozenL0.UnitsPerDisc;

        int[] EncodeF16(ulong own, ulong opp)
        {
            Span<int> rows = stackalloc int[F16OrbitGeometry.OccurrenceCount];
            geom.ExtractOccurrences(own, opp, rows);
            return rows[..F16OrbitGeometry.OccurrenceCount].ToArray();
        }

        double BaseDiscs(ulong own, ulong opp) =>
            Ev02FrozenBase.IndependentEvaluateRawTicks(frozenL0, own, opp) * invU;

        var scalars = new Ev02ScalarExample[stream.Scalars.Count];
        if (workers > 1 && scalars.Length >= 1024)
        {
            Parallel.For(0, scalars.Length, new ParallelOptions { MaxDegreeOfParallelism = workers }, i =>
            {
                var s = stream.Scalars[i];
                scalars[i] = new Ev02ScalarExample(
                    s.DirIdx, s.ShardIdx, s.OriginalRowIdx, s.StageDest,
                    EncodeF16(s.Own, s.Opponent),
                    BaseDiscs(s.Own, s.Opponent),
                    s.ScoreDiscs, s.FinalWeight, s.Own, s.Opponent);
            });
        }
        else
        {
            for (int i = 0; i < scalars.Length; i++)
            {
                var s = stream.Scalars[i];
                scalars[i] = new Ev02ScalarExample(
                    s.DirIdx, s.ShardIdx, s.OriginalRowIdx, s.StageDest,
                    EncodeF16(s.Own, s.Opponent),
                    BaseDiscs(s.Own, s.Opponent),
                    s.ScoreDiscs, s.FinalWeight, s.Own, s.Opponent);
            }
        }

        var groups = new Ev02ParentGroupExample[stream.ParentGroups.Count];
        if (workers > 1 && groups.Length >= 256)
        {
            Parallel.For(0, groups.Length, new ParallelOptions { MaxDegreeOfParallelism = workers }, g =>
            {
                var pg = stream.ParentGroups[g];
                int n = pg.Children.Length;
                var cOwns = new ulong[n];
                var cOpps = new ulong[n];
                var cFeats = new int[n][];
                var cBase = new double[n];
                for (int c = 0; c < n; c++)
                {
                    cOwns[c] = pg.Children[c].Own;
                    cOpps[c] = pg.Children[c].Opponent;
                    cFeats[c] = EncodeF16(cOwns[c], cOpps[c]);
                    cBase[c] = BaseDiscs(cOwns[c], cOpps[c]);
                }

                var pairs = pg.LocalPairs
                    .Select(p => new Ev02LocalPair(p.ChildA, p.ChildB, p.DiffTarget, p.Lambda))
                    .ToArray();
                groups[g] = new Ev02ParentGroupExample(
                    pg.DirIdx, pg.ShardIdx, pg.OriginalGroupIdx, pg.StageDest,
                    pg.ParentOwn, pg.ParentOpp, pg.ChildSquares, cOwns, cOpps, cFeats, cBase, pairs);
            });
        }
        else
        {
            for (int g = 0; g < groups.Length; g++)
            {
                var pg = stream.ParentGroups[g];
                int n = pg.Children.Length;
                var cOwns = new ulong[n];
                var cOpps = new ulong[n];
                var cFeats = new int[n][];
                var cBase = new double[n];
                for (int c = 0; c < n; c++)
                {
                    cOwns[c] = pg.Children[c].Own;
                    cOpps[c] = pg.Children[c].Opponent;
                    cFeats[c] = EncodeF16(cOwns[c], cOpps[c]);
                    cBase[c] = BaseDiscs(cOwns[c], cOpps[c]);
                }

                var pairs = pg.LocalPairs
                    .Select(p => new Ev02LocalPair(p.ChildA, p.ChildB, p.DiffTarget, p.Lambda))
                    .ToArray();
                groups[g] = new Ev02ParentGroupExample(
                    pg.DirIdx, pg.ShardIdx, pg.OriginalGroupIdx, pg.StageDest,
                    pg.ParentOwn, pg.ParentOpp, pg.ChildSquares, cOwns, cOpps, cFeats, cBase, pairs);
            }
        }

        var valRows = new Ev02ScalarExample[stream.ValEarlyStopRows.Count];
        for (int i = 0; i < stream.ValEarlyStopRows.Count; i++)
        {
            var v = stream.ValEarlyStopRows[i];
            valRows[i] = new Ev02ScalarExample(
                v.DirIdx, v.ShardIdx, v.OriginalRowIdx, v.StageDest,
                EncodeF16(v.Own, v.Opponent),
                BaseDiscs(v.Own, v.Opponent),
                v.ScoreDiscs, 1.0, v.Own, v.Opponent);
        }

        return (scalars, groups, valRows);
    }

    internal static (Ev02PackedScalarDataset Scalars, Ev02PackedGroupDataset Groups, Ev02PackedScalarDataset ValRows)
        EncodeForStello16Packed(
            Ev02StageStream stream,
            FoldedIndex folded,
            bool mobility,
            bool mobility2d,
            Func<ulong, ulong, double>? basePredDiscs = null,
            int workers = 1)
    {
        int patFeats = folded.Set.FeatureCount;
        int totalFeats = patFeats + (mobility ? 2 : 0) + (mobility2d ? 1 : 0);
        int mobBaseOwn = folded.Count;
        int mobBaseOpp = folded.Count + EvalWeights.MobilitySlotsPerSide;
        int mob2dBase = folded.Count + EvalWeights.MobilityWeightsPerStage;

        void EncodeOneInto(ulong own, ulong opp, Span<int> dst)
        {
            Span<int> raw = stackalloc int[patFeats];
            folded.Set.Indices(own, opp, raw);
            for (int f = 0; f < patFeats; f++) dst[f] = folded.Of(raw[f]);
            if (mobility)
            {
                int om = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(own, opp)));
                int pm = Math.Min(EvalWeights.MobilitySlotsPerSide - 1, BitOperations.PopCount(Bitboards.LegalMoves(opp, own)));
                dst[patFeats] = mobBaseOwn + om;
                dst[patFeats + 1] = mobBaseOpp + pm;
                if (mobility2d)
                {
                    dst[patFeats + 2] = mob2dBase + EvalWeights.CoarseMobBin(om) * EvalWeights.Mobility2DBins + EvalWeights.CoarseMobBin(pm);
                }
            }
        }

        // 1. Packed scalars (zero per-row heap objects / int[] allocations).
        int sCount = stream.Scalars.Count;
        Ev02PackedScalarDataset packedScalars;
        if (sCount == 0)
        {
            packedScalars = Ev02PackedScalarDataset.Empty;
        }
        else
        {
            long totalScalarInts = (long)sCount * totalFeats;
            if (totalScalarInts > Array.MaxLength)
            {
                throw new InvalidOperationException($"Packed stello16 scalar features ({totalScalarInts}) exceed Array.MaxLength.");
            }

            var sMeta = new Ev02PackedScalarMeta[sCount];
            var sFlat = new int[(int)totalScalarInts];
            IReadOnlyList<Ev02StreamScalarRow> srcScalars = stream.Scalars;

            if (workers > 1 && sCount >= 1024)
            {
                Parallel.For(0, sCount, new ParallelOptions { MaxDegreeOfParallelism = workers }, i =>
                {
                    Ev02StreamScalarRow s = srcScalars[i];
                    EncodeOneInto(s.Own, s.Opponent, sFlat.AsSpan(i * totalFeats, totalFeats));
                    double basePred = basePredDiscs is null ? 0.0 : basePredDiscs(s.Own, s.Opponent);
                    sMeta[i] = new Ev02PackedScalarMeta(
                        s.DirIdx, s.ShardIdx, s.OriginalRowIdx, s.StageDest, totalFeats,
                        basePred, s.ScoreDiscs, s.FinalWeight);
                });
            }
            else
            {
                for (int i = 0; i < sCount; i++)
                {
                    Ev02StreamScalarRow s = srcScalars[i];
                    EncodeOneInto(s.Own, s.Opponent, sFlat.AsSpan(i * totalFeats, totalFeats));
                    double basePred = basePredDiscs is null ? 0.0 : basePredDiscs(s.Own, s.Opponent);
                    sMeta[i] = new Ev02PackedScalarMeta(
                        s.DirIdx, s.ShardIdx, s.OriginalRowIdx, s.StageDest, totalFeats,
                        basePred, s.ScoreDiscs, s.FinalWeight);
                }
            }

            packedScalars = new Ev02PackedScalarDataset(sMeta, sFlat, totalFeats);
        }

        // 2. Packed parent sibling groups with precomputed PairHasNetDiff.
        int gCount = stream.ParentGroups.Count;
        Ev02PackedGroupDataset packedGroups;
        if (gCount == 0)
        {
            packedGroups = Ev02PackedGroupDataset.Empty;
        }
        else
        {
            IReadOnlyList<Ev02StreamParentGroup> srcGroups = stream.ParentGroups;
            var gMeta = new Ev02PackedGroupMeta[gCount];
            var gChildOffsets = new int[gCount + 1];
            var gPairOffsets = new int[gCount + 1];
            int totalChildren = 0;
            int totalPairs = 0;
            for (int g = 0; g < gCount; g++)
            {
                Ev02StreamParentGroup pg = srcGroups[g];
                gMeta[g] = new Ev02PackedGroupMeta(
                    pg.DirIdx, pg.ShardIdx, pg.OriginalGroupIdx, pg.StageDest,
                    pg.ParentOwn, pg.ParentOpp, pg.ChildSquares);
                gChildOffsets[g] = totalChildren;
                gPairOffsets[g] = totalPairs;
                totalChildren += pg.Children.Length;
                totalPairs += pg.LocalPairs.Length;
            }

            gChildOffsets[gCount] = totalChildren;
            gPairOffsets[gCount] = totalPairs;

            var childFlat = new int[checked(totalChildren * totalFeats)];
            var childBase = new double[totalChildren];
            var flatPairs = new Ev02LocalPair[totalPairs];
            var pairHasNetDiff = new byte[totalPairs];

            void EncodeGroup(int g)
            {
                Ev02StreamParentGroup pg = srcGroups[g];
                int cBase = gChildOffsets[g];
                int n = pg.Children.Length;
                for (int c = 0; c < n; c++)
                {
                    ulong cOwn = pg.Children[c].Own;
                    ulong cOpp = pg.Children[c].Opponent;
                    EncodeOneInto(cOwn, cOpp, childFlat.AsSpan((cBase + c) * totalFeats, totalFeats));
                    childBase[cBase + c] = basePredDiscs is null ? 0.0 : basePredDiscs(cOwn, cOpp);
                }

                int pBase = gPairOffsets[g];
                for (int pi = 0; pi < pg.LocalPairs.Length; pi++)
                {
                    TrainCommand.SiblingPair lp = pg.LocalPairs[pi];
                    flatPairs[pBase + pi] = new Ev02LocalPair(lp.ChildA, lp.ChildB, lp.DiffTarget, lp.Lambda);
                    ReadOnlySpan<int> fA = childFlat.AsSpan((cBase + lp.ChildA) * totalFeats, totalFeats);
                    ReadOnlySpan<int> fB = childFlat.AsSpan((cBase + lp.ChildB) * totalFeats, totalFeats);
                    pairHasNetDiff[pBase + pi] = Ev02PackedGroupDataset.HasNetFeatureDiff(fA, fB) ? (byte)1 : (byte)0;
                }
            }

            if (workers > 1 && gCount >= 256)
            {
                Parallel.For(0, gCount, new ParallelOptions { MaxDegreeOfParallelism = workers }, EncodeGroup);
            }
            else
            {
                for (int g = 0; g < gCount; g++) EncodeGroup(g);
            }

            packedGroups = new Ev02PackedGroupDataset(
                gMeta, childFlat, totalFeats, null, gChildOffsets,
                childBase, flatPairs, pairHasNetDiff, gPairOffsets);
        }

        // 3. Packed VAL_EARLY_STOP rows.
        int vCount = stream.ValEarlyStopRows.Count;
        Ev02PackedScalarDataset packedVal;
        if (vCount == 0)
        {
            packedVal = Ev02PackedScalarDataset.Empty;
        }
        else
        {
            var vMeta = new Ev02PackedScalarMeta[vCount];
            var vFlat = new int[checked(vCount * totalFeats)];
            IReadOnlyList<Ev02ValEarlyStopRow> srcVal = stream.ValEarlyStopRows;

            if (workers > 1 && vCount >= 1024)
            {
                Parallel.For(0, vCount, new ParallelOptions { MaxDegreeOfParallelism = workers }, i =>
                {
                    Ev02ValEarlyStopRow v = srcVal[i];
                    EncodeOneInto(v.Own, v.Opponent, vFlat.AsSpan(i * totalFeats, totalFeats));
                    double basePred = basePredDiscs is null ? 0.0 : basePredDiscs(v.Own, v.Opponent);
                    vMeta[i] = new Ev02PackedScalarMeta(
                        v.DirIdx, v.ShardIdx, v.OriginalRowIdx, v.StageDest, totalFeats,
                        basePred, v.ScoreDiscs, 1.0);
                });
            }
            else
            {
                for (int i = 0; i < vCount; i++)
                {
                    Ev02ValEarlyStopRow v = srcVal[i];
                    EncodeOneInto(v.Own, v.Opponent, vFlat.AsSpan(i * totalFeats, totalFeats));
                    double basePred = basePredDiscs is null ? 0.0 : basePredDiscs(v.Own, v.Opponent);
                    vMeta[i] = new Ev02PackedScalarMeta(
                        v.DirIdx, v.ShardIdx, v.OriginalRowIdx, v.StageDest, totalFeats,
                        basePred, v.ScoreDiscs, 1.0);
                }
            }

            packedVal = new Ev02PackedScalarDataset(vMeta, vFlat, totalFeats);
        }

        return (packedScalars, packedGroups, packedVal);
    }

    internal static (Ev02PackedScalarDataset Scalars, Ev02PackedGroupDataset Groups, Ev02PackedScalarDataset ValRows)
        EncodeForF16ResidualPacked(Ev02StageStream stream, EvalWeights frozenL0, int workers = 1)
    {
        F16OrbitGeometry geom = F16OrbitGeometry.Instance;
        double invU = 1.0 / frozenL0.UnitsPerDisc;
        const int totalFeats = F16OrbitGeometry.OccurrenceCount;

        double BaseDiscs(ulong own, ulong opp) =>
            Ev02FrozenBase.IndependentEvaluateRawTicks(frozenL0, own, opp) * invU;

        // 1. Packed scalars.
        int sCount = stream.Scalars.Count;
        Ev02PackedScalarDataset packedScalars;
        if (sCount == 0)
        {
            packedScalars = Ev02PackedScalarDataset.Empty;
        }
        else
        {
            var sMeta = new Ev02PackedScalarMeta[sCount];
            var sFlat = new int[checked(sCount * totalFeats)];
            IReadOnlyList<Ev02StreamScalarRow> srcScalars = stream.Scalars;

            if (workers > 1 && sCount >= 1024)
            {
                Parallel.For(0, sCount, new ParallelOptions { MaxDegreeOfParallelism = workers }, i =>
                {
                    Ev02StreamScalarRow s = srcScalars[i];
                    geom.ExtractOccurrences(s.Own, s.Opponent, sFlat.AsSpan(i * totalFeats, totalFeats));
                    sMeta[i] = new Ev02PackedScalarMeta(
                        s.DirIdx, s.ShardIdx, s.OriginalRowIdx, s.StageDest, totalFeats,
                        BaseDiscs(s.Own, s.Opponent), s.ScoreDiscs, s.FinalWeight);
                });
            }
            else
            {
                for (int i = 0; i < sCount; i++)
                {
                    Ev02StreamScalarRow s = srcScalars[i];
                    geom.ExtractOccurrences(s.Own, s.Opponent, sFlat.AsSpan(i * totalFeats, totalFeats));
                    sMeta[i] = new Ev02PackedScalarMeta(
                        s.DirIdx, s.ShardIdx, s.OriginalRowIdx, s.StageDest, totalFeats,
                        BaseDiscs(s.Own, s.Opponent), s.ScoreDiscs, s.FinalWeight);
                }
            }

            packedScalars = new Ev02PackedScalarDataset(sMeta, sFlat, totalFeats);
        }

        // 2. Packed groups.
        int gCount = stream.ParentGroups.Count;
        Ev02PackedGroupDataset packedGroups;
        if (gCount == 0)
        {
            packedGroups = Ev02PackedGroupDataset.Empty;
        }
        else
        {
            IReadOnlyList<Ev02StreamParentGroup> srcGroups = stream.ParentGroups;
            var gMeta = new Ev02PackedGroupMeta[gCount];
            var gChildOffsets = new int[gCount + 1];
            var gPairOffsets = new int[gCount + 1];
            int totalChildren = 0;
            int totalPairs = 0;
            for (int g = 0; g < gCount; g++)
            {
                Ev02StreamParentGroup pg = srcGroups[g];
                gMeta[g] = new Ev02PackedGroupMeta(
                    pg.DirIdx, pg.ShardIdx, pg.OriginalGroupIdx, pg.StageDest,
                    pg.ParentOwn, pg.ParentOpp, pg.ChildSquares);
                gChildOffsets[g] = totalChildren;
                gPairOffsets[g] = totalPairs;
                totalChildren += pg.Children.Length;
                totalPairs += pg.LocalPairs.Length;
            }

            gChildOffsets[gCount] = totalChildren;
            gPairOffsets[gCount] = totalPairs;

            var childFlat = new int[checked(totalChildren * totalFeats)];
            var childBase = new double[totalChildren];
            var flatPairs = new Ev02LocalPair[totalPairs];
            var pairHasNetDiff = new byte[totalPairs];

            void EncodeGroup(int g)
            {
                Ev02StreamParentGroup pg = srcGroups[g];
                int cBase = gChildOffsets[g];
                int n = pg.Children.Length;
                for (int c = 0; c < n; c++)
                {
                    ulong cOwn = pg.Children[c].Own;
                    ulong cOpp = pg.Children[c].Opponent;
                    geom.ExtractOccurrences(cOwn, cOpp, childFlat.AsSpan((cBase + c) * totalFeats, totalFeats));
                    childBase[cBase + c] = BaseDiscs(cOwn, cOpp);
                }

                int pBase = gPairOffsets[g];
                for (int pi = 0; pi < pg.LocalPairs.Length; pi++)
                {
                    TrainCommand.SiblingPair lp = pg.LocalPairs[pi];
                    flatPairs[pBase + pi] = new Ev02LocalPair(lp.ChildA, lp.ChildB, lp.DiffTarget, lp.Lambda);
                    ReadOnlySpan<int> fA = childFlat.AsSpan((cBase + lp.ChildA) * totalFeats, totalFeats);
                    ReadOnlySpan<int> fB = childFlat.AsSpan((cBase + lp.ChildB) * totalFeats, totalFeats);
                    pairHasNetDiff[pBase + pi] = Ev02PackedGroupDataset.HasNetFeatureDiff(fA, fB) ? (byte)1 : (byte)0;
                }
            }

            if (workers > 1 && gCount >= 256)
            {
                Parallel.For(0, gCount, new ParallelOptions { MaxDegreeOfParallelism = workers }, EncodeGroup);
            }
            else
            {
                for (int g = 0; g < gCount; g++) EncodeGroup(g);
            }

            packedGroups = new Ev02PackedGroupDataset(
                gMeta, childFlat, totalFeats, null, gChildOffsets,
                childBase, flatPairs, pairHasNetDiff, gPairOffsets);
        }

        // 3. Packed VAL_EARLY_STOP rows.
        int vCount = stream.ValEarlyStopRows.Count;
        Ev02PackedScalarDataset packedVal;
        if (vCount == 0)
        {
            packedVal = Ev02PackedScalarDataset.Empty;
        }
        else
        {
            var vMeta = new Ev02PackedScalarMeta[vCount];
            var vFlat = new int[checked(vCount * totalFeats)];
            IReadOnlyList<Ev02ValEarlyStopRow> srcVal = stream.ValEarlyStopRows;

            if (workers > 1 && vCount >= 1024)
            {
                Parallel.For(0, vCount, new ParallelOptions { MaxDegreeOfParallelism = workers }, i =>
                {
                    Ev02ValEarlyStopRow v = srcVal[i];
                    geom.ExtractOccurrences(v.Own, v.Opponent, vFlat.AsSpan(i * totalFeats, totalFeats));
                    vMeta[i] = new Ev02PackedScalarMeta(
                        v.DirIdx, v.ShardIdx, v.OriginalRowIdx, v.StageDest, totalFeats,
                        BaseDiscs(v.Own, v.Opponent), v.ScoreDiscs, 1.0);
                });
            }
            else
            {
                for (int i = 0; i < vCount; i++)
                {
                    Ev02ValEarlyStopRow v = srcVal[i];
                    geom.ExtractOccurrences(v.Own, v.Opponent, vFlat.AsSpan(i * totalFeats, totalFeats));
                    vMeta[i] = new Ev02PackedScalarMeta(
                        v.DirIdx, v.ShardIdx, v.OriginalRowIdx, v.StageDest, totalFeats,
                        BaseDiscs(v.Own, v.Opponent), v.ScoreDiscs, 1.0);
                }
            }

            packedVal = new Ev02PackedScalarDataset(vMeta, vFlat, totalFeats);
        }

        return (packedScalars, packedGroups, packedVal);
    }

    public static (Ev02LPlusControlResult Result, EvalWeights ReloadedModel) FitLPlusAdditiveRefit(
        string outDir,
        string armName,
        EvalWeights frozenL0,
        string frozenL0BinSha256,
        int targetStage,
        Ev02StageStream stream,
        Ev02OptimizerConfig optConfig,
        int extraUpdateBudget,
        string? resumeCkptPath = null,
        int workers = 1)
    {
        if (extraUpdateBudget < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(extraUpdateBudget));
        }

        var sw = Stopwatch.StartNew();
        var folded = new FoldedIndex(frozenL0.Set);
        int pCount = StreamConsumptionReplay.TotalWeightCount(folded, frozenL0.HasMobility, frozenL0.HasMobility2D);
        double[] initW = Ev02FrozenBase.ExtractStageFloatWeightsFromEvalWeights(frozenL0, folded, targetStage);

        var (scalars, groups, valRows) = EncodeForStello16Packed(stream, folded, frozenL0.HasMobility, frozenL0.HasMobility2D, workers: workers);
        double initValMse = Ev02ObjectiveEvaluator.EvaluateValidationMse(initW, valRows, optConfig.ClipPred, workers);

        Ev02OptimizerSession session = resumeCkptPath is not null
            ? Ev02OptimizerSession.LoadCheckpoint(resumeCkptPath, optConfig, stream.PreShuffleConsumptionSha256, pCount, scalars, groups, valRows, workers: workers)
            : new Ev02OptimizerSession(optConfig, stream.PreShuffleConsumptionSha256, pCount, scalars, groups, valRows, initW, workers: workers);

        int remaining = Math.Max(0, extraUpdateBudget - (int)session.GlobalStep);
        session.RunSteps(remaining, honorEarlyStop: false);

        // Export reloaded STELLOEV v4 .bin with targetStage replaced by best checkpoint weights.
        int stages = frozenL0.Stages;
        var stageOf = Enumerable.Range(0, 65).Select(d => (byte)frozenL0.StageOf(d)).ToArray();
        var stageFloats = new double[]?[stages];
        for (int st = 0; st < stages; st++)
        {
            stageFloats[st] = st == targetStage
                ? session.BestWeights
                : Ev02FrozenBase.ExtractStageFloatWeightsFromEvalWeights(frozenL0, folded, st);
        }

        EvalWeights exported = Ev02FrozenBase.BuildEvalWeightsFromStageFloats(
            folded, stageOf, frozenL0.UnitsPerDisc, stageFloats, frozenL0.HasMobility, frozenL0.HasMobility2D);
        Directory.CreateDirectory(outDir);
        string binPath = Path.Combine(outDir, $"{armName}.bin");
        using (FileStream fs = File.Create(binPath))
        {
            exported.Write(fs);
        }

        EvalWeights reloaded = EvalWeights.Load(binPath);
        string binSha = Provenance.FileSha256(binPath).ToUpperInvariant();
        long binBytes = new FileInfo(binPath).Length;
        sw.Stop();

        var res = new Ev02LPlusControlResult(
            ArmName: armName,
            ParentL0BinSha256: frozenL0BinSha256.ToUpperInvariant(),
            Seed: optConfig.Seed,
            UpdateBudget: extraUpdateBudget,
            UpdatesExecuted: (int)session.GlobalStep,
            ScalarConsumptions: session.ConsumptionTracker.TotalScalarConsumptions,
            ParentGroupConsumptions: session.ConsumptionTracker.TotalParentGroupConsumptions,
            ReliablePairConsumptions: session.ConsumptionTracker.TotalReliablePairConsumptions,
            WallSeconds: Math.Round(sw.Elapsed.TotalSeconds, 4),
            InitialValMse: initValMse,
            BestValMse: session.BestValMse,
            BestStep: session.BestStep,
            PreShuffleConsumptionSha256: stream.PreShuffleConsumptionSha256,
            PerUpdateConsumptionSha256: session.ConsumptionTracker.CurrentDigestSha256,
            OutputArtifactSha256: binSha,
            OutputArtifactBytes: binBytes,
            FoldedBinSha256: binSha,
            ClippedResidualRows: 0,
            NonZeroResidualRows: session.BestWeights.Count(w => Math.Abs(w) > 0.0),
            QuantScaleQ: frozenL0.UnitsPerDisc,
            ZeroTickFoldParityVerified: true);

        return (res, reloaded);
    }

    public static (Ev02LPlusControlResult Result, Ev02F16AdditiveResidual ReloadedResidual, EvalWeights? FoldedReloaded)
        FitLPlusSame16OccurrenceResidual(
            string outDir,
            string armName,
            EvalWeights frozenL0,
            string frozenL0BinSha256,
            Ev02StageStream stream,
            Ev02OptimizerConfig optConfig,
            int extraUpdateBudget,
            int quantScaleQ = -1,
            string? resumeCkptPath = null,
            int workers = 1)
    {
        if (extraUpdateBudget < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(extraUpdateBudget));
        }

        int effectiveQ = quantScaleQ > 0 ? quantScaleQ : frozenL0.UnitsPerDisc;
        var sw = Stopwatch.StartNew();
        int pCount = F16OrbitGeometry.ExpectedTotalFoldedRows;

        var (scalars, groups, valRows) = EncodeForF16ResidualPacked(stream, frozenL0, workers: workers);
        double[] zeroInit = new double[pCount];
        double initValMse = Ev02ObjectiveEvaluator.EvaluateValidationMse(zeroInit, valRows, optConfig.ClipPred, workers);

        Ev02OptimizerSession session = resumeCkptPath is not null
            ? Ev02OptimizerSession.LoadCheckpoint(resumeCkptPath, optConfig, stream.PreShuffleConsumptionSha256, pCount, scalars, groups, valRows, workers: workers)
            : new Ev02OptimizerSession(optConfig, stream.PreShuffleConsumptionSha256, pCount, scalars, groups, valRows, zeroInit, workers: workers);

        int remaining = Math.Max(0, extraUpdateBudget - (int)session.GlobalStep);
        session.RunSteps(remaining, honorEarlyStop: false);

        // Quantize residual table cleanly.
        var qVals = new short[pCount];
        long clipped = 0;
        long nonZero = 0;
        for (int r = 0; r < pCount; r++)
        {
            double scaled = session.BestWeights[r] * effectiveQ;
            long rounded = (long)Math.Round(scaled, MidpointRounding.AwayFromZero);
            if (rounded < short.MinValue) { rounded = short.MinValue; clipped++; }
            else if (rounded > short.MaxValue) { rounded = short.MaxValue; clipped++; }
            qVals[r] = (short)rounded;
            if (qVals[r] != 0) nonZero++;
        }

        Directory.CreateDirectory(outDir);
        string resPath = Path.Combine(outDir, $"{armName}.res");
        Ev02F16AdditiveResidual.Save(resPath, frozenL0BinSha256, optConfig.Seed, frozenL0.UnitsPerDisc, effectiveQ, qVals);
        Ev02F16AdditiveResidual reloadedRes = Ev02F16AdditiveResidual.Load(resPath, frozenL0BinSha256);

        EvalWeights? foldedReloaded = null;
        string? foldedSha = null;
        bool foldParityOk = false;
        if (effectiveQ == frozenL0.UnitsPerDisc)
        {
            EvalWeights folded = F16Stello16Bridge.Instance.FoldResidualIntoEvalWeights(frozenL0, reloadedRes.ResidualValues72819);
            string foldedPath = Path.Combine(outDir, $"{armName}.folded.bin");
            using (FileStream fs = File.Create(foldedPath))
            {
                folded.Write(fs);
            }

            foldedReloaded = EvalWeights.Load(foldedPath);
            foldedSha = Provenance.FileSha256(foldedPath).ToUpperInvariant();

            // Verify 0-tick difference between standalone L0_raw + residual and folded EvalWeights!
            var standaloneScorer = new Ev02ReloadedIntegerModel(frozenL0, frozenL0BinSha256, reloadedRes);
            int checkLimit = Math.Min(stream.Scalars.Count, 128);
            for (int i = 0; i < checkLimit; i++)
            {
                long sTicks = standaloneScorer.EvaluateRawTicks64(stream.Scalars[i].Own, stream.Scalars[i].Opponent);
                long fTicks = Ev02FrozenBase.IndependentEvaluateRawTicks(foldedReloaded, stream.Scalars[i].Own, stream.Scalars[i].Opponent);
                if (sTicks != fTicks || fTicks != foldedReloaded.Evaluate(stream.Scalars[i].Own, stream.Scalars[i].Opponent))
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.InvalidLabel,
                        $"L+_f16_residual fold parity failed at board #{i}: standalone={sTicks} vs folded={fTicks}.");
                }
            }

            foldParityOk = true;
        }

        sw.Stop();
        var res = new Ev02LPlusControlResult(
            ArmName: armName,
            ParentL0BinSha256: frozenL0BinSha256.ToUpperInvariant(),
            Seed: optConfig.Seed,
            UpdateBudget: extraUpdateBudget,
            UpdatesExecuted: (int)session.GlobalStep,
            ScalarConsumptions: session.ConsumptionTracker.TotalScalarConsumptions,
            ParentGroupConsumptions: session.ConsumptionTracker.TotalParentGroupConsumptions,
            ReliablePairConsumptions: session.ConsumptionTracker.TotalReliablePairConsumptions,
            WallSeconds: Math.Round(sw.Elapsed.TotalSeconds, 4),
            InitialValMse: initValMse,
            BestValMse: session.BestValMse,
            BestStep: session.BestStep,
            PreShuffleConsumptionSha256: stream.PreShuffleConsumptionSha256,
            PerUpdateConsumptionSha256: session.ConsumptionTracker.CurrentDigestSha256,
            OutputArtifactSha256: reloadedRes.FileSha256,
            OutputArtifactBytes: new FileInfo(resPath).Length,
            FoldedBinSha256: foldedSha,
            ClippedResidualRows: clipped,
            NonZeroResidualRows: nonZero,
            QuantScaleQ: effectiveQ,
            ZeroTickFoldParityVerified: foldParityOk);

        return (res, reloadedRes, foldedReloaded);
    }
}

/// <summary>
/// Independent widened 64-bit integer scorer over a reloaded <c>STELLOEV v4</c> base and optional
/// reloaded <c>EV02LPR1</c> same-16-occurrence additive residual.
/// </summary>
internal sealed class Ev02ReloadedIntegerModel
{
    public Ev02ReloadedIntegerModel(EvalWeights baseModel, string baseBinSha256, Ev02F16AdditiveResidual? residual = null)
    {
        BaseModel = baseModel;
        BaseBinSha256 = baseBinSha256.ToUpperInvariant();
        Residual = residual;

        if (residual is not null)
        {
            if (!string.Equals(residual.L0BinSha256, BaseBinSha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.ManifestDigestMismatch,
                    "Residual L0 base SHA-256 does not match loaded base model.");
            }

            if (residual.UnitsPerDisc != baseModel.UnitsPerDisc)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.InvalidProvenance,
                    $"Residual unitsPerDisc ({residual.UnitsPerDisc}) != base ({baseModel.UnitsPerDisc}).");
            }
        }
    }

    public EvalWeights BaseModel { get; }
    public string BaseBinSha256 { get; }
    public Ev02F16AdditiveResidual? Residual { get; }
    public int UnitsPerDisc => BaseModel.UnitsPerDisc;
    public string EffectiveModelSha256 => Residual is null ? BaseBinSha256 : $"{BaseBinSha256}+{Residual.FileSha256}";

    /// <summary>Round-half-away-from-zero signed 64-bit integer division matching I04-F numerical contract.</summary>
    public static long RoundAwayDiv(long numerator, long denominator)
    {
        if (denominator <= 0) throw new ArgumentOutOfRangeException(nameof(denominator));
        if (numerator == 0) return 0;
        long sign = numerator < 0 ? -1L : 1L;
        long absN = numerator < 0 ? -numerator : numerator;
        long q = (absN + (denominator / 2L)) / denominator;
        return sign * q;
    }

    public long EvaluateRawTicks64(ulong own, ulong opp)
    {
        long baseTicks = Ev02FrozenBase.IndependentEvaluateRawTicks(BaseModel, own, opp);
        if (Residual is null)
        {
            if (baseTicks != BaseModel.Evaluate(own, opp))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.InvalidLabel,
                    $"Independent integer oracle mismatch on base model: {baseTicks} != {BaseModel.Evaluate(own, opp)}.");
            }

            return baseTicks;
        }

        Span<int> rows = stackalloc int[F16OrbitGeometry.OccurrenceCount];
        F16OrbitGeometry.Instance.ExtractOccurrences(own, opp, rows);
        long sumZ = 0L;
        short[] rv = Residual.ResidualValues72819;
        for (int i = 0; i < F16OrbitGeometry.OccurrenceCount; i++)
        {
            sumZ += rv[rows[i]];
        }

        long deltaTicks = Residual.QuantScaleQ == UnitsPerDisc
            ? sumZ
            : RoundAwayDiv(checked(sumZ * UnitsPerDisc), Residual.QuantScaleQ);

        return checked(baseTicks + deltaTicks);
    }

    public int EvaluateClampedCenti(ulong own, ulong opp)
    {
        if (own == 0) return -(RegretMetrics.WinScore + 64);
        if (opp == 0) return RegretMetrics.WinScore + 64;
        long raw = EvaluateRawTicks64(own, opp);
        long centi = checked(raw * 100L) / UnitsPerDisc;
        return (int)Math.Clamp(centi, -6400L, 6400L);
    }

    /// <summary>
    /// Independent cold, nonselective fixed-placement alpha-beta minimax matching <see cref="RegretMetrics.FixedPlacementMinimax"/>:
    /// forced placement consumes 1 ply, pass reverses sign without consuming a ply, terminal/wipeout scored first.
    /// </summary>
    public int FixedPlacementMinimax(ulong own, ulong opp, int depth, int alpha = -RegretMetrics.Inf, int beta = RegretMetrics.Inf)
    {
        if (own == 0) return -(RegretMetrics.WinScore + 64);
        if (opp == 0) return RegretMetrics.WinScore + 64;

        ulong legal = Bitboards.LegalMoves(own, opp);
        if (legal == 0)
        {
            if (Bitboards.LegalMoves(opp, own) == 0)
            {
                return RegretMetrics.TerminalScore(own, opp);
            }

            return -FixedPlacementMinimax(opp, own, depth, -beta, -alpha);
        }

        if (depth <= 0)
        {
            return EvaluateClampedCenti(own, opp);
        }

        int best = -RegretMetrics.Inf;
        ulong m = legal;
        while (m != 0)
        {
            int sq = BitOperations.TrailingZeroCount(m);
            m &= m - 1;
            ulong flips = Bitboards.Flips(own, opp, sq);
            ulong cOwn = opp ^ flips;
            ulong cOpp = own ^ flips ^ (1UL << sq);
            int score = -FixedPlacementMinimax(cOwn, cOpp, depth - 1, -beta, -alpha);
            if (score > best)
            {
                best = score;
                if (best > alpha)
                {
                    alpha = best;
                    if (alpha >= beta) break;
                }
            }
        }

        return best;
    }

    public int ScoreChildAtRootDepth(ulong childOwn, ulong childOpp, int rootDepth) =>
        -FixedPlacementMinimax(childOwn, childOpp, Math.Max(0, rootDepth - 1));
}

/// <summary>Complete blind-safe anchor regret report matching DEV_FIXED / DEV_ROT_0 h2 tie-neutral contract.</summary>
internal sealed record Ev02AnchorScoreReport(
    string BlockId,
    string AllowedRole,
    string CertContentSha256,
    string ModelAId,
    string ModelASha256,
    string? ModelBId,
    string? ModelBSha256,
    int RootCount,
    int DistinctFamilies,
    double MeanH1RegretA,
    double MeanH2RegretA,
    double MeanH3RegretA,
    double MeanH2BestCreditA,
    double MeanH2TieCountA,
    double SevereGe4RateA,
    double SevereGe8RateA,
    int WldReversalsVsB,
    int RepairsVsB,
    int RegressionsVsB,
    double StaticChildMaeA,
    double StaticChildRmseA,
    double StaticChildBiasA,
    double StaticChildClippedRateA,
    long LeafOracleDiffs,
    IReadOnlyDictionary<string, double> PerStratumMeanH2A,
    IReadOnlyDictionary<string, double> PerStratumMeanDiffOldMinusNew,
    R06StatSummary PrimaryH2Bootstrap,
    R06StatSummary? SevereGe8Bootstrap,
    string PrecisionStatus);

/// <summary>
/// Independent reloaded integer anchor scorer enforcing <see cref="Ctl05AnchorsEngine.VerifyCertManifestForScoring"/>,
/// exact-only children, h1/h2/h3 tie-neutral regret (child negated once), and <see cref="R06StatBootstrap"/>
/// (<c>PCG64</c>, <c>seed = 60607</c>, <c>m = 6</c>).
/// </summary>
internal static class Ev02IntegerScorer
{
    public static Ev02AnchorScoreReport EvaluateCertifiedAnchor(
        string sibPath,
        string familiesTsvPath,
        string certJsonPath,
        FamilyRole expectedAllowedRole,
        string modelAId,
        Ev02ReloadedIntegerModel modelA,
        string? modelBId = null,
        Ev02ReloadedIntegerModel? modelB = null,
        int bootstrapDraws = Pcg64.DefaultR06StatDraws,
        int multiplicityM = 6,
        double pairedSeCeiling = 0.06)
    {
        if (RestrictedReaderPolicy.IsProtectedRole(expectedAllowedRole))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ProtectedRoleRequested,
                $"Protected role {FamilyPartitionManifest.FormatRole(expectedAllowedRole)} is forbidden in EV-02 anchor scoring.");
        }

        if (!File.Exists(certJsonPath))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                "Anchor scoring requires an explicit dual-oracle certification manifest JSON.");
        }

        Ctl05AnchorCertManifest? cert = JsonSerializer.Deserialize<Ctl05AnchorCertManifest>(File.ReadAllText(certJsonPath));
        Ctl05AnchorsEngine.VerifyCertManifestForScoring(cert, sibPath, familiesTsvPath, expectedAllowedRole);

        List<SiblingGroup> groups = SiblingGroup.ReadAll(sibPath, Math.Max(10_000, cert!.RootCount + 10));
        if (groups.Count != cert.RootCount)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnaccountedRows,
                $"Anchor root count mismatch: .sib has {groups.Count}, cert declares {cert.RootCount}.");
        }

        BoardKey[] families = Ctl05AnchorsEngine.LoadRootFamiliesTsv(familiesTsvPath, manifest: null, indexedRole: null, expectedGroups: groups);
        int n = groups.Count;

        // Require 100% ExactEndgame children (never proxy labels on binding anchor contract).
        for (int i = 0; i < n; i++)
        {
            if (groups[i].Children.Length < 2)
            {
                throw new StreamContractViolationException(StreamFaultCode.IncompleteLegalMoveSet, $"Anchor root #{i} has < 2 children.");
            }

            foreach (LabeledSample ch in groups[i].Children)
            {
                if (ch.Kind != LabeledKind.ExactEndgame)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.InvalidLabel,
                        $"Anchor root #{i} contains non-ExactEndgame child ({ch.Kind}).");
                }
            }
        }

        var h1A = new double[n];
        var h2A = new double[n];
        var h3A = new double[n];
        var h2CreditA = new double[n];
        var h2TiesA = new double[n];
        var h2B = new double[n];
        var sev4A = new double[n];
        var sev8A = new double[n];
        var sev8B = new double[n];
        long leafOracleDiffs = 0;

        for (int i = 0; i < n; i++)
        {
            LabeledSample[] ch = groups[i].Children;
            var truth = new int[ch.Length];
            var p1A = new int[ch.Length];
            var p2A = new int[ch.Length];
            var p3A = new int[ch.Length];
            var p2B = modelB is not null ? new int[ch.Length] : null;

            for (int j = 0; j < ch.Length; j++)
            {
                truth[j] = -ch[j].ScoreCenti;
                p1A[j] = modelA.ScoreChildAtRootDepth(ch[j].Own, ch[j].Opponent, 1);
                p2A[j] = modelA.ScoreChildAtRootDepth(ch[j].Own, ch[j].Opponent, 2);
                p3A[j] = modelA.ScoreChildAtRootDepth(ch[j].Own, ch[j].Opponent, 3);

                // Cross-check exact leaf parity against EvalWeights when base-only model.
                if (modelA.Residual is null)
                {
                    int refP2 = RegretMetrics.ScoreChildAtRootDepth(modelA.BaseModel, ch[j].Own, ch[j].Opponent, 2);
                    if (refP2 != p2A[j]) leafOracleDiffs++;
                }

                if (p2B is not null && modelB is not null)
                {
                    p2B[j] = modelB.ScoreChildAtRootDepth(ch[j].Own, ch[j].Opponent, 2);
                    if (modelB.Residual is null)
                    {
                        int refB = RegretMetrics.ScoreChildAtRootDepth(modelB.BaseModel, ch[j].Own, ch[j].Opponent, 2);
                        if (refB != p2B[j]) leafOracleDiffs++;
                    }
                }
            }

            var r1 = RegretMetrics.ScoreRoot(p1A, truth);
            var r2 = RegretMetrics.ScoreRoot(p2A, truth);
            var r3 = RegretMetrics.ScoreRoot(p3A, truth);
            h1A[i] = r1.LossDiscs;
            h2A[i] = r2.LossDiscs;
            h3A[i] = r3.LossDiscs;
            h2CreditA[i] = r2.BestCredit;
            h2TiesA[i] = r2.TieCount;
            sev4A[i] = h2A[i] >= 4.0 ? 1.0 : 0.0;
            sev8A[i] = h2A[i] >= 8.0 ? 1.0 : 0.0;

            if (p2B is not null)
            {
                var rB = RegretMetrics.ScoreRoot(p2B, truth);
                h2B[i] = rB.LossDiscs;
                sev8B[i] = h2B[i] >= 8.0 ? 1.0 : 0.0;
            }
        }

        if (leafOracleDiffs != 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidLabel,
                $"Independent integer scorer detected {leafOracleDiffs} minimax leaf discrepancy(ies) vs EvalWeights.");
        }

        double staticAbs = 0.0, staticSq = 0.0, staticBias = 0.0;
        long staticClipped = 0, staticN = 0;
        int wldRev = 0, repairs = 0, regressions = 0;

        var obs = new List<R06Observation>(n);
        var sev8Obs = new List<R06Observation>(n);
        var byStratum = new SortedDictionary<string, (double SumA, double SumDiff, int Count)>(StringComparer.Ordinal);

        void AddStratum(string key, double lossA, double diffOldMinusNew)
        {
            byStratum.TryGetValue(key, out var cur);
            byStratum[key] = (cur.SumA + lossA, cur.SumDiff + diffOldMinusNew, cur.Count + 1);
        }

        for (int i = 0; i < n; i++)
        {
            foreach (LabeledSample ch in groups[i].Children)
            {
                double rawDiscs = modelA.EvaluateRawTicks64(ch.Own, ch.Opponent) / (double)modelA.UnitsPerDisc;
                if (Math.Abs(rawDiscs) > 64.0) staticClipped++;
                double pred = Math.Clamp(rawDiscs, -64.0, 64.0);
                double err = pred - ch.ScoreDiscs;
                staticAbs += Math.Abs(err);
                staticSq += err * err;
                staticBias += err;
                staticN++;
            }

            // Convention: g = old_loss - new_loss (when modelB is old baseline and modelA is new candidate).
            double oldLoss = modelB is not null ? h2B[i] : 0.0;
            double diff = modelB is not null ? oldLoss - h2A[i] : h2A[i];

            if (modelB is not null)
            {
                if (h2A[i] < h2B[i] - 1e-9) repairs++;
                else if (h2A[i] > h2B[i] + 1e-9) regressions++;

                int bestTrue = groups[i].Children.Max(c => -c.ScoreCenti);
                int signA = Math.Sign(bestTrue - (int)Math.Round(h2A[i] * 100.0));
                int signB = Math.Sign(bestTrue - (int)Math.Round(h2B[i] * 100.0));
                if (signA != signB) wldRev++;
            }

            int rootD = groups[i].ChildDiscs - 1;
            string par = (rootD & 1) == 0 ? "even" : "odd";
            AddStratum($"D{rootD}", h2A[i], diff);
            AddStratum(par, h2A[i], diff);

            string famKey = $"{families[i].MinOwn:x16}:{families[i].MinOpp:x16}";
            if (modelB is not null)
            {
                obs.Add(new R06Observation(famKey, "ALL", h2B[i], h2A[i], 1.0));
                sev8Obs.Add(new R06Observation(famKey, "ALL", sev8A[i], sev8B[i], 1.0));
            }
            else
            {
                obs.Add(new R06Observation(famKey, "ALL", h2A[i], 0.0, 1.0));
            }
        }

        string metricName = modelB is not null
            ? $"{cert.BlockId}:h2_gain({modelBId}-minus-{modelAId})"
            : $"{cert.BlockId}:h2_regret({modelAId})";

        R06StatSummary primary = R06StatBootstrap.Compute(
            metricName, obs, multiplicityM: multiplicityM, draws: bootstrapDraws, seed: Pcg64.DefaultR06StatSeed);
        R06StatSummary? sev8Boot = modelB is not null
            ? R06StatBootstrap.Compute($"{cert.BlockId}:sev8_delta({modelAId}-minus-{modelBId})", sev8Obs, multiplicityM: multiplicityM, draws: bootstrapDraws, seed: Pcg64.DefaultR06StatSeed)
            : null;

        string precStatus = primary.IsDegenerate && modelB is not null
            ? "HOLD_DEGENERATE"
            : primary.BootstrapStandardError <= pairedSeCeiling
                ? "PASS"
                : "HOLD_UNDERPOWERED";

        return new Ev02AnchorScoreReport(
            BlockId: cert.BlockId,
            AllowedRole: cert.AllowedRole,
            CertContentSha256: cert.CertContentSha256,
            ModelAId: modelAId,
            ModelASha256: modelA.EffectiveModelSha256,
            ModelBId: modelBId,
            ModelBSha256: modelB?.EffectiveModelSha256,
            RootCount: n,
            DistinctFamilies: primary.DistinctFamilies,
            MeanH1RegretA: h1A.Average(),
            MeanH2RegretA: h2A.Average(),
            MeanH3RegretA: h3A.Average(),
            MeanH2BestCreditA: h2CreditA.Average(),
            MeanH2TieCountA: h2TiesA.Average(),
            SevereGe4RateA: sev4A.Average(),
            SevereGe8RateA: sev8A.Average(),
            WldReversalsVsB: wldRev,
            RepairsVsB: repairs,
            RegressionsVsB: regressions,
            StaticChildMaeA: staticN > 0 ? staticAbs / staticN : 0.0,
            StaticChildRmseA: staticN > 0 ? Math.Sqrt(staticSq / staticN) : 0.0,
            StaticChildBiasA: staticN > 0 ? staticBias / staticN : 0.0,
            StaticChildClippedRateA: staticN > 0 ? (double)staticClipped / staticN : 0.0,
            LeafOracleDiffs: leafOracleDiffs,
            PerStratumMeanH2A: byStratum.ToDictionary(kv => kv.Key, kv => kv.Value.SumA / kv.Value.Count),
            PerStratumMeanDiffOldMinusNew: byStratum.ToDictionary(kv => kv.Key, kv => kv.Value.SumDiff / kv.Value.Count),
            PrimaryH2Bootstrap: primary,
            SevereGe8Bootstrap: sev8Boot,
            PrecisionStatus: precStatus);
    }
}
