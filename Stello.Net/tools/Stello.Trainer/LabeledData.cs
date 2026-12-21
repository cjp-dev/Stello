using System.Buffers.Binary;
using System.Numerics;
using Stello.Engine;

namespace Stello.Trainer;

internal enum LabeledKind : byte
{
    GameEnd = 0,
    DeepHeuristic = 1,
    ExactEndgame = 2,
    Bound = 3,
}

internal enum LabeledSource : byte
{
    RelabeledEgaroucid = 0,
    SelfPlayRoot = 1,
    SelfPlaySibling = 2,
    OpeningBook = 3,
    ForcedPass = 4,
}

/// <summary>
/// Rich 24-byte training sample storing sub-disc score (1/100 disc), provenance kind, teacher depth, source tag,
/// and estimated uncertainty in 1/100 disc.
/// </summary>
internal readonly record struct LabeledSample(
    ulong Own,
    ulong Opponent,
    short ScoreCenti,
    LabeledKind Kind,
    byte Depth,
    LabeledSource Source,
    byte Flags,
    ushort UncertaintyCenti,
    ushort Reserved = 0)
{
    public const int Bytes = 24;

    public int Discs => BitOperations.PopCount(Own | Opponent);

    public double ScoreDiscs => ScoreCenti / 100.0;

    public void Write(Span<byte> dest)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(dest, Own);
        BinaryPrimitives.WriteUInt64LittleEndian(dest[8..], Opponent);
        BinaryPrimitives.WriteInt16LittleEndian(dest[16..], ScoreCenti);
        dest[18] = (byte)Kind;
        dest[19] = Depth;
        dest[20] = (byte)Source;
        dest[21] = Flags;
        BinaryPrimitives.WriteUInt16LittleEndian(dest[22..], UncertaintyCenti);
    }

    public static LabeledSample Read(ReadOnlySpan<byte> src) => new(
        BinaryPrimitives.ReadUInt64LittleEndian(src),
        BinaryPrimitives.ReadUInt64LittleEndian(src[8..]),
        BinaryPrimitives.ReadInt16LittleEndian(src[16..]),
        (LabeledKind)src[18],
        src[19],
        (LabeledSource)src[20],
        src[21],
        BinaryPrimitives.ReadUInt16LittleEndian(src[22..]));

    public static LabeledSample FromGameEnd(Sample s, LabeledSource source = LabeledSource.RelabeledEgaroucid) => new(
        s.Own, s.Opponent, (short)(s.Score * 100), LabeledKind.GameEnd, 0, source, 0, 400);
}

/// <summary>
/// A search root's labeled legal child positions (each stored in child-to-move perspective). The entire group belongs
/// to a single Stage 0 split.
/// </summary>
internal sealed record SiblingGroup(byte ChildDiscs, ushort Flags, LabeledSample[] Children)
{
    public const int HeaderBytes = 4;

    public static void WriteAll(string path, IEnumerable<SiblingGroup> groups)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string tmp = path + ".tmp";
        using (var stream = new BufferedStream(File.Create(tmp), 1 << 20))
        {
            Span<byte> header = stackalloc byte[HeaderBytes];
            Span<byte> row = stackalloc byte[LabeledSample.Bytes];
            foreach (SiblingGroup g in groups)
            {
                if (g.Children.Length == 0 || g.Children.Length > byte.MaxValue)
                {
                    continue;
                }

                header[0] = (byte)g.Children.Length;
                header[1] = g.ChildDiscs;
                BinaryPrimitives.WriteUInt16LittleEndian(header[2..], g.Flags);
                stream.Write(header);
                foreach (LabeledSample child in g.Children)
                {
                    child.Write(row);
                    stream.Write(row);
                }
            }
        }

        File.Move(tmp, path, overwrite: true);
    }

    public static List<SiblingGroup> ReadAll(string path, long maxGroups = long.MaxValue)
    {
        var result = new List<SiblingGroup>();
        if (!File.Exists(path))
        {
            return result;
        }

        byte[] bytes = File.ReadAllBytes(path);
        int pos = 0;
        while (pos + HeaderBytes <= bytes.Length && result.Count < maxGroups)
        {
            int count = bytes[pos];
            byte childDiscs = bytes[pos + 1];
            ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(pos + 2, 2));
            pos += HeaderBytes;
            if (pos + count * LabeledSample.Bytes > bytes.Length)
            {
                throw new InvalidDataException($"Truncated SiblingGroup record in {path}.");
            }

            var children = new LabeledSample[count];
            for (int i = 0; i < count; i++)
            {
                children[i] = LabeledSample.Read(bytes.AsSpan(pos, LabeledSample.Bytes));
                pos += LabeledSample.Bytes;
            }

            result.Add(new SiblingGroup(childDiscs, flags, children));
        }

        return result;
    }
}

internal static class LabeledData
{
    public const int WinScoreSentinel = 32600;

    public static string SplitPrefix(Split split) => split.ToString().ToLowerInvariant();

    public static string LabPath(string folder, string prefix, Split split, int discs) =>
        Path.Combine(folder, $"{prefix}-{SplitPrefix(split)}-d{discs:00}.lab");

    public static string SibPath(string folder, string prefix, Split split, int discs) =>
        Path.Combine(folder, $"{prefix}-{SplitPrefix(split)}-d{discs:00}.sib");

    public static string LabShardPath(string folder, string prefix, Split split, int discs, int shard) =>
        shard <= 0
            ? LabPath(folder, prefix, split, discs)
            : Path.Combine(folder, $"{prefix}-{SplitPrefix(split)}-d{discs:00}-s{shard:00}.lab");

    public static string SibShardPath(string folder, string prefix, Split split, int discs, int shard) =>
        shard <= 0
            ? SibPath(folder, prefix, split, discs)
            : Path.Combine(folder, $"{prefix}-{SplitPrefix(split)}-d{discs:00}-s{shard:00}.sib");

    public static List<string> FindLabPaths(string folder, string prefix, Split split, int discs) =>
        FindShardedPaths(folder, LabPath(folder, prefix, split, discs), $"{prefix}-{SplitPrefix(split)}-d{discs:00}-s*.lab");

    public static List<string> FindSibPaths(string folder, string prefix, Split split, int discs) =>
        FindShardedPaths(folder, SibPath(folder, prefix, split, discs), $"{prefix}-{SplitPrefix(split)}-d{discs:00}-s*.sib");

    private static List<string> FindShardedPaths(string folder, string legacyPath, string shardPattern)
    {
        var paths = new List<string>();
        if (File.Exists(legacyPath))
        {
            paths.Add(legacyPath);
        }

        if (Directory.Exists(folder))
        {
            string[] shards = Directory.GetFiles(folder, shardPattern);
            Array.Sort(shards, StringComparer.Ordinal);
            foreach (string s in shards)
            {
                if (!s.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
                {
                    paths.Add(s);
                }
            }
        }

        return paths;
    }

    public static LabeledSample[] ReadAllShards(string folder, string prefix, Split split, int discs, long max = long.MaxValue)
    {
        List<string> paths = FindLabPaths(folder, prefix, split, discs);
        if (paths.Count == 0 || max <= 0)
        {
            return [];
        }

        if (paths.Count == 1)
        {
            return ReadSamples(paths[0], max);
        }

        var counts = new long[paths.Count];
        long total = 0;
        for (int i = 0; i < paths.Count; i++)
        {
            counts[i] = new FileInfo(paths[i]).Length / LabeledSample.Bytes;
            total += counts[i];
        }

        if (total == 0)
        {
            return [];
        }

        if (total <= max)
        {
            var all = new LabeledSample[total];
            int offset = 0;
            for (int i = 0; i < paths.Count; i++)
            {
                LabeledSample[] part = ReadSamples(paths[i]);
                part.CopyTo(all, offset);
                offset += part.Length;
            }

            return all;
        }

        var combined = new List<LabeledSample>((int)Math.Min(max, int.MaxValue));
        long remainingMax = max;
        long remainingTotal = total;
        for (int i = 0; i < paths.Count && remainingMax > 0 && remainingTotal > 0; i++)
        {
            long quota = i == paths.Count - 1
                ? Math.Min(counts[i], remainingMax)
                : Math.Min(counts[i], (long)Math.Round(counts[i] * ((double)remainingMax / remainingTotal)));
            if (quota > 0)
            {
                combined.AddRange(ReadSamples(paths[i], quota));
                remainingMax -= quota;
            }

            remainingTotal -= counts[i];
        }

        return combined.ToArray();
    }

    public static List<SiblingGroup> ReadAllSibShards(string folder, string prefix, Split split, int discs, long maxGroups = long.MaxValue)
    {
        var result = new List<SiblingGroup>();
        if (maxGroups <= 0)
        {
            return result;
        }

        foreach (string path in FindSibPaths(folder, prefix, split, discs))
        {
            long need = maxGroups - result.Count;
            if (need <= 0)
            {
                break;
            }

            result.AddRange(SiblingGroup.ReadAll(path, need));
        }

        return result;
    }

    public static void WriteSamples(string path, ReadOnlySpan<LabeledSample> samples)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string tmp = path + ".tmp";
        using (var stream = new BufferedStream(File.Create(tmp), 1 << 20))
        {
            Span<byte> buf = stackalloc byte[LabeledSample.Bytes];
            foreach (LabeledSample s in samples)
            {
                s.Write(buf);
                stream.Write(buf);
            }
        }

        File.Move(tmp, path, overwrite: true);
    }

    public static LabeledSample[] ReadSamples(string path, long max = long.MaxValue)
    {
        if (!File.Exists(path))
        {
            return [];
        }

        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length % LabeledSample.Bytes != 0)
        {
            throw new InvalidDataException($"Truncated labeled data file {path}: {bytes.Length} bytes is not a multiple of {LabeledSample.Bytes}.");
        }

        long total = bytes.Length / LabeledSample.Bytes;
        long take = Math.Min(total, max);
        var result = new LabeledSample[take];
        for (long i = 0; i < take; i++)
        {
            long src = take == total ? i : i * total / take;
            result[i] = LabeledSample.Read(bytes.AsSpan((int)(src * LabeledSample.Bytes), LabeledSample.Bytes));
        }

        return result;
    }

    public static (short ScoreCenti, LabeledKind Kind) FromSearchResult(SearchResult result)
    {
        if (result.Kind == ScoreKind.Exact)
        {
            int c = Math.Clamp(result.Score * 100, -6400, 6400);
            return ((short)c, LabeledKind.ExactEndgame);
        }

        if (result.Score >= WinScoreSentinel - 64)
        {
            return ((short)Math.Clamp((result.Score - WinScoreSentinel) * 100, -6400, 6400), LabeledKind.ExactEndgame);
        }

        if (result.Score <= -WinScoreSentinel + 64)
        {
            return ((short)Math.Clamp((result.Score + WinScoreSentinel) * 100, -6400, 6400), LabeledKind.ExactEndgame);
        }

        return ((short)Math.Clamp(result.Score, -6400, 6400), LabeledKind.DeepHeuristic);
    }

    public readonly record struct EvalLabelResult(
        short ScoreCenti,
        LabeledKind Kind,
        byte RequestedDepth,
        byte AchievedDepth,
        ushort UncertaintyCenti,
        bool HadForcedPass,
        bool TimedOut);

    /// <summary>
    /// Strict teacher evaluation: records requested vs achieved depth, never tags non-Exact or canceled/timed-out
    /// solver outputs as <see cref="LabeledKind.ExactEndgame"/>, and optionally charges 1 ply per forced placement.
    /// </summary>
    public static EvalLabelResult EvaluatePositionStrict(
        SearchEngine engine,
        ulong own,
        ulong opponent,
        int midDepth,
        int lowDiscDepth,
        int exactEmpties,
        bool allowForcedShortcut = false,
        CancellationToken cancellationToken = default)
    {
        int sign = 1;
        bool forcedPass = false;
        int initEmpties = 64 - BitOperations.PopCount(own | opponent);
        int initDiscs = 64 - initEmpties;
        byte requestedDepth = (byte)(initEmpties <= exactEmpties
            ? initEmpties
            : Math.Min(initDiscs < 12 ? lowDiscDepth : midDepth, Math.Max(1, initEmpties - 9)));
        int forcedSteps = 0;

        while (true)
        {
            int empties = 64 - BitOperations.PopCount(own | opponent);
            ulong legal = Bitboards.LegalMoves(own, opponent);
            if (legal == 0)
            {
                ulong oppLegal = Bitboards.LegalMoves(opponent, own);
                if (oppLegal == 0 || empties == 0)
                {
                    int finalDiff = FinalScore(own, opponent) * sign;
                    return new EvalLabelResult((short)Math.Clamp(finalDiff * 100, -6400, 6400), LabeledKind.ExactEndgame, requestedDepth, (byte)empties, 0, forcedPass, false);
                }

                forcedPass = true;
                (own, opponent) = (opponent, own);
                sign = -sign;
                continue;
            }

            if (empties <= exactEmpties)
            {
                var board = new Board(own, opponent);
                try
                {
                    engine.ClearHash();
                    SearchResult res = engine.Search(board, Player.Black, SearchLimits.Solve, cancellationToken: cancellationToken);
                    if (res.Kind != ScoreKind.Exact)
                    {
                        short fallbackCenti = (short)Math.Clamp((res.Kind == ScoreKind.Heuristic ? res.Score : res.Score * 100) * sign, -6400, 6400);
                        return new EvalLabelResult(fallbackCenti, LabeledKind.Bound, requestedDepth, (byte)Math.Clamp(res.Depth, 0, 64), 6400, forcedPass, TimedOut: true);
                    }

                    int c = Math.Clamp(res.Score * 100 * sign, -6400, 6400);
                    return new EvalLabelResult((short)c, LabeledKind.ExactEndgame, requestedDepth, (byte)empties, 0, forcedPass, false);
                }
                catch (OperationCanceledException)
                {
                    return new EvalLabelResult(0, LabeledKind.Bound, requestedDepth, 0, 6400, forcedPass, TimedOut: true);
                }
            }

            if (BitOperations.PopCount(legal) == 1)
            {
                int sq = BitOperations.TrailingZeroCount(legal);
                ulong flips = Bitboards.Flips(own, opponent, sq);
                ulong nextOwn = opponent ^ flips;
                ulong nextOpp = own ^ flips ^ (1UL << sq);
                own = nextOwn;
                opponent = nextOpp;
                sign = -sign;
                if (!allowForcedShortcut)
                {
                    forcedSteps++;
                }

                continue;
            }

            int discs = 64 - empties;
            int baseDepth = discs < 12 ? lowDiscDepth : midDepth;
            int depth = Math.Min(baseDepth, Math.Max(1, empties - 9));
            if (!allowForcedShortcut && forcedSteps > 0)
            {
                depth = Math.Max(1, depth - forcedSteps);
            }

            engine.ClearHash();
            SearchResult midRes = engine.Search(new Board(own, opponent), Player.Black, SearchLimits.FixedDepth(depth), cancellationToken: cancellationToken);
            (short rawCenti, LabeledKind kind) = FromSearchResult(midRes);
            if (midRes.Kind != ScoreKind.Exact && kind == LabeledKind.ExactEndgame && Math.Abs(midRes.Score) < WinScoreSentinel - 64)
            {
                kind = LabeledKind.DeepHeuristic;
            }

            short finalCenti = (short)Math.Clamp(rawCenti * sign, -6400, 6400);
            int achieved = midRes.Depth > 0 ? midRes.Depth : depth;
            ushort unc = kind == LabeledKind.ExactEndgame
                ? (ushort)0
                : (ushort)(achieved >= 18 ? 40 : achieved >= 16 ? 50 : achieved >= 14 ? 75 : achieved >= 12 ? 100 : 150);
            return new EvalLabelResult(finalCenti, kind, requestedDepth, (byte)Math.Clamp(achieved, 0, 64), unc, forcedPass, false);
        }
    }

    /// <summary>
    /// Evaluates an arbitrary bitboard position accurately: handles passes, terminal boards, and forced 1-move chains
    /// without ever hitting <see cref="ScoreKind.None"/>, then invokes fixed-depth or exact <see cref="SearchEngine"/>.
    /// </summary>
    public static (short ScoreCenti, LabeledKind Kind, byte DepthUsed, ushort UncertaintyCenti, bool HadForcedPass) EvaluatePosition(
        SearchEngine engine,
        ulong own,
        ulong opponent,
        int midDepth,
        int lowDiscDepth,
        int exactEmpties)
    {
        EvalLabelResult r = EvaluatePositionStrict(engine, own, opponent, midDepth, lowDiscDepth, exactEmpties, allowForcedShortcut: true);
        return (r.ScoreCenti, r.Kind, r.AchievedDepth, r.UncertaintyCenti, r.HadForcedPass);
    }

    public static int FinalScore(ulong own, ulong opponent)
    {
        int oc = BitOperations.PopCount(own);
        int pc = BitOperations.PopCount(opponent);
        int empty = 64 - oc - pc;
        return oc > pc ? oc - pc + empty : oc < pc ? oc - pc - empty : 0;
    }
}
