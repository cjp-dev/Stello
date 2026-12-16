using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace Stello.Trainer;

/// <summary>
/// Coordinate-rounding hill-climb (<c>floor</c> vs <c>ceil</c> in <c>1/units</c> disc increments) over folded weights,
/// directly minimizing clamped <c>[-64, +64]</c> SSE on training rows while selecting the stopping sweep on validation.
/// </summary>
internal static class CoordRoundOptimizer
{
    public const double ClampLimit = 64.0;
    private const int MaxOptRows = 2_000_000;

    internal interface IEncodedRows
    {
        int Count { get; }
        int Features { get; }
        int[] FeatureBase { get; }
        float[] Scores { get; }
        float[]? RowWeights { get; }
        ReadOnlySpan<ushort> GetRow(int i);
    }

    public static (double[] RoundedWeights, double ValClampedMseBefore, double ValClampedMseAfter, int Flipped, int Sweeps)
        Optimize(
            int weightCount,
            double[] floatWeights,
            int units,
            IEncodedRows train,
            IEncodedRows validation,
            int maxOptRows = MaxOptRows,
            double l2Prior = 0.0,
            bool step2 = false)
    {
        var floorTick = new int[weightCount];
        var ceilTick = new int[weightCount];
        var curTick = new int[weightCount];
        var bestTick = new int[weightCount];

        int roundable = 0;
        for (int j = 0; j < weightCount; j++)
        {
            double scaled = floatWeights[j] * units;
            int lo = (int)Math.Floor(scaled);
            int hi = (int)Math.Ceiling(scaled);
            int nearest = (int)Math.Clamp(Math.Round(scaled, MidpointRounding.AwayFromZero), short.MinValue, short.MaxValue);
            if (step2 && Math.Abs(scaled) > 1e-12)
            {
                lo = Math.Clamp(nearest - 1, short.MinValue, short.MaxValue);
                hi = Math.Clamp(nearest + 1, short.MinValue, short.MaxValue);
            }
            else
            {
                lo = Math.Clamp(lo, short.MinValue, short.MaxValue);
                hi = Math.Clamp(hi, short.MinValue, short.MaxValue);
            }

            floorTick[j] = lo;
            ceilTick[j] = hi;
            curTick[j] = nearest;
            bestTick[j] = nearest;
            if (lo != hi)
            {
                roundable++;
            }
        }

        double[] valCur = TicksToDiscs(curTick, units);
        double valBefore = ClampedMse(valCur, validation);
        if (roundable == 0 || train.Count == 0)
        {
            return (valCur, valBefore, valBefore, 0, 0);
        }

        // Subsample evenly if train exceeds maxOptRows so CSR fits comfortably in RAM.
        int optCount = Math.Min(train.Count, maxOptRows);
        int[] rowMap = new int[optCount];
        for (int i = 0; i < optCount; i++)
        {
            rowMap[i] = optCount == train.Count ? i : (int)((long)i * train.Count / optCount);
        }

        int features = train.Features;
        int[] featureBase = train.FeatureBase;

        // Build CSR inverted index: per folded weight j, list of (optRow, multiplicity).
        var counts = new int[weightCount];
        Span<int> rowIdxBuf = stackalloc int[features];
        for (int oi = 0; oi < optCount; oi++)
        {
            ReadOnlySpan<ushort> row = train.GetRow(rowMap[oi]);
            for (int f = 0; f < features; f++)
            {
                int idx = featureBase[f] + row[f];
                bool seenEarlier = false;
                for (int prev = 0; prev < f; prev++)
                {
                    if (rowIdxBuf[prev] == idx)
                    {
                        seenEarlier = true;
                        break;
                    }
                }

                rowIdxBuf[f] = idx;
                if (!seenEarlier)
                {
                    counts[idx]++;
                }
            }
        }

        var offsets = new int[weightCount + 1];
        for (int j = 0; j < weightCount; j++)
        {
            offsets[j + 1] = offsets[j] + counts[j];
        }

        int totalEntries = offsets[weightCount];
        var csrRows = new int[totalEntries];
        var csrMult = new byte[totalEntries];
        var cursor = new int[weightCount];
        Array.Copy(offsets, cursor, weightCount);

        var pred = new double[optCount];
        var targets = new float[optCount];
        var rWeights = new float[optCount];
        float[]? srcW = train.RowWeights;
        double invUnits = 1.0 / units;

        for (int oi = 0; oi < optCount; oi++)
        {
            int srcRow = rowMap[oi];
            targets[oi] = train.Scores[srcRow];
            rWeights[oi] = srcW is null ? 1.0f : srcW[srcRow];
            ReadOnlySpan<ushort> row = train.GetRow(srcRow);

            double p = 0;
            for (int f = 0; f < features; f++)
            {
                int idx = featureBase[f] + row[f];
                rowIdxBuf[f] = idx;
                p += curTick[idx] * invUnits;
            }

            pred[oi] = p;

            for (int f = 0; f < features; f++)
            {
                int idx = rowIdxBuf[f];
                bool alreadyWritten = false;
                for (int prev = 0; prev < f; prev++)
                {
                    if (rowIdxBuf[prev] == idx)
                    {
                        alreadyWritten = true;
                        break;
                    }
                }

                if (alreadyWritten)
                {
                    continue;
                }

                int mult = 1;
                for (int nxt = f + 1; nxt < features; nxt++)
                {
                    if (rowIdxBuf[nxt] == idx)
                    {
                        mult++;
                    }
                }

                int pos = cursor[idx]++;
                csrRows[pos] = oi;
                csrMult[pos] = (byte)mult;
            }
        }

        double bestValMse = valBefore;
        int totalFlipped = 0;
        int sweeps = 0;
        const int maxSweeps = 10;

        for (int sweep = 1; sweep <= maxSweeps; sweep++)
        {
            int changedThisSweep = 0;
            for (int j = 0; j < weightCount; j++)
            {
                int lo = floorTick[j];
                int hi = ceilTick[j];
                if (lo == hi)
                {
                    continue;
                }

                int start = offsets[j];
                int end = offsets[j + 1];
                if (start == end)
                {
                    continue;
                }

                int cur = curTick[j];
                int bestAlt = cur;
                double bestDiff = -1e-12;
                double wRef = floatWeights[j];

                for (int cand = lo; cand <= hi; cand++)
                {
                    if (cand == cur) continue;
                    double delta = (cand - cur) * invUnits;
                    double diffSse = 0;
                    for (int e = start; e < end; e++)
                    {
                        int oi = csrRows[e];
                        double step = csrMult[e] * delta;
                        double pOld = pred[oi];
                        double pNew = pOld + step;
                        double t = targets[oi];
                        double eOld = Math.Clamp(pOld, -ClampLimit, ClampLimit) - t;
                        double eNew = Math.Clamp(pNew, -ClampLimit, ClampLimit) - t;
                        diffSse += rWeights[oi] * (eNew * eNew - eOld * eOld);
                    }

                    if (l2Prior > 0.0)
                    {
                        double dOld = cur * invUnits - wRef;
                        double dNew = cand * invUnits - wRef;
                        diffSse += l2Prior * (dNew * dNew - dOld * dOld);
                    }

                    if (diffSse < bestDiff)
                    {
                        bestDiff = diffSse;
                        bestAlt = cand;
                    }
                }

                if (bestAlt != cur)
                {
                    double delta = (bestAlt - cur) * invUnits;
                    curTick[j] = bestAlt;
                    for (int e = start; e < end; e++)
                    {
                        pred[csrRows[e]] += csrMult[e] * delta;
                    }

                    changedThisSweep++;
                }
            }

            sweeps = sweep;
            if (changedThisSweep == 0)
            {
                break;
            }

            double valAfterSweep = ClampedMse(TicksToDiscs(curTick, units), validation);
            if (valAfterSweep < bestValMse - 1e-12)
            {
                bestValMse = valAfterSweep;
                Array.Copy(curTick, bestTick, weightCount);
                totalFlipped += changedThisSweep;
            }
            else
            {
                break;
            }
        }

        int finalDiff = 0;
        for (int j = 0; j < weightCount; j++)
        {
            if (bestTick[j] != (int)Math.Clamp(Math.Round(floatWeights[j] * units, MidpointRounding.AwayFromZero), short.MinValue, short.MaxValue))
            {
                finalDiff++;
            }
        }

        return (TicksToDiscs(bestTick, units), valBefore, bestValMse, finalDiff, sweeps);
    }

    public static double[] TicksToDiscs(int[] ticks, int units)
    {
        var result = new double[ticks.Length];
        double inv = 1.0 / units;
        for (int i = 0; i < ticks.Length; i++)
        {
            result[i] = ticks[i] * inv;
        }

        return result;
    }

    public static double ClampedMse(double[] weights, IEncodedRows data)
    {
        if (data.Count == 0)
        {
            return 0;
        }

        double sum = 0;
        int features = data.Features;
        int[] fb = data.FeatureBase;
        for (int i = 0; i < data.Count; i++)
        {
            ReadOnlySpan<ushort> row = data.GetRow(i);
            double pred = 0;
            for (int f = 0; f < features; f++)
            {
                pred += weights[fb[f] + row[f]];
            }

            double err = Math.Clamp(pred, -ClampLimit, ClampLimit) - data.Scores[i];
            sum += err * err;
        }

        return sum / data.Count;
    }

    public static void SaveCheckpoints(string path, double[]?[] trained)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string tmp = path + ".tmp";
        using (var fs = new BinaryWriter(File.Create(tmp)))
        {
            fs.Write((byte)'S');
            fs.Write((byte)'R');
            fs.Write((byte)'N');
            fs.Write((byte)'D');
            fs.Write(1);
            fs.Write(trained.Length);
            for (int s = 0; s < trained.Length; s++)
            {
                double[]? arr = trained[s];
                fs.Write(arr is not null);
                if (arr is not null)
                {
                    fs.Write(arr.Length);
                    for (int j = 0; j < arr.Length; j++)
                    {
                        fs.Write(arr[j]);
                    }
                }
            }
        }

        File.Move(tmp, path, overwrite: true);
    }

    public static double[]?[] LoadCheckpoints(string path)
    {
        using var fs = new BinaryReader(File.OpenRead(path));
        if (fs.ReadByte() != 'S' || fs.ReadByte() != 'R' || fs.ReadByte() != 'N' || fs.ReadByte() != 'D')
        {
            throw new InvalidDataException($"Invalid checkpoint header in {path}.");
        }

        int ver = fs.ReadInt32();
        if (ver != 1)
        {
            throw new InvalidDataException($"Unsupported checkpoint version {ver} in {path}.");
        }

        int stages = fs.ReadInt32();
        var result = new double[]?[stages];
        for (int s = 0; s < stages; s++)
        {
            if (fs.ReadBoolean())
            {
                int len = fs.ReadInt32();
                var arr = new double[len];
                for (int j = 0; j < len; j++)
                {
                    arr[j] = fs.ReadDouble();
                }

                result[s] = arr;
            }
        }

        return result;
    }

    public static void SaveCounts(string path, int[]?[] counts)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string tmp = path + ".tmp";
        using (var fs = new BinaryWriter(File.Create(tmp)))
        {
            fs.Write((byte)'S');
            fs.Write((byte)'C');
            fs.Write((byte)'N');
            fs.Write((byte)'T');
            fs.Write(1);
            fs.Write(counts.Length);
            for (int s = 0; s < counts.Length; s++)
            {
                int[]? arr = counts[s];
                fs.Write(arr is not null);
                if (arr is not null)
                {
                    fs.Write(arr.Length);
                    for (int j = 0; j < arr.Length; j++)
                    {
                        fs.Write(arr[j]);
                    }
                }
            }
        }

        File.Move(tmp, path, overwrite: true);
    }

    public static int[]?[] LoadCounts(string path)
    {
        using var fs = new BinaryReader(File.OpenRead(path));
        if (fs.ReadByte() != 'S' || fs.ReadByte() != 'C' || fs.ReadByte() != 'N' || fs.ReadByte() != 'T')
        {
            throw new InvalidDataException($"Invalid counts header in {path}.");
        }

        int ver = fs.ReadInt32();
        if (ver != 1)
        {
            throw new InvalidDataException($"Unsupported counts version {ver} in {path}.");
        }

        int stages = fs.ReadInt32();
        var result = new int[]?[stages];
        for (int s = 0; s < stages; s++)
        {
            if (fs.ReadBoolean())
            {
                int len = fs.ReadInt32();
                var arr = new int[len];
                for (int j = 0; j < len; j++)
                {
                    arr[j] = fs.ReadInt32();
                }

                result[s] = arr;
            }
        }

        return result;
    }
}
