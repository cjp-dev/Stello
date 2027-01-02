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
            if (count == 0)
            {
                throw new InvalidDataException($"Zero-count SiblingGroup header at byte {pos - HeaderBytes} in {path}.");
            }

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

        if (result.Count < maxGroups && pos != bytes.Length)
        {
            throw new InvalidDataException($"Trailing {bytes.Length - pos} byte(s) at EOF of {path}.");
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

    /// <summary>Typed fail-closed rejection reason for strict search-to-label conversion and replay.</summary>
    public enum LabelRejectReason : byte
    {
        None = 0,
        InvalidBoard = 1,
        BoundOrNonExactSolve = 2,
        WldOnly = 3,
        Timeout = 4,
        Cancelled = 5,
        Placeholder = 6,
        UnsupportedWinSentinel = 7,
        UnsupportedBook = 8,
        OutOfRangeScore = 9,
        IncompleteOrMissingDepth = 10,
        IllegalOrMissingWitness = 11,
        UnknownScoreKind = 12,
    }

    /// <summary>
    /// Strict search-to-label conversion (CTL-04 / labels fix):
    /// NEVER tags non-Exact, selective midgame <see cref="WinScoreSentinel"/>, <see cref="ScoreKind.WinLossDraw"/>,
    /// <see cref="ScoreKind.None"/> (placeholder), <see cref="ScoreKind.Book"/>, out-of-range, missing-depth, or
    /// pass/missing-witness search outputs as <see cref="LabeledKind.ExactEndgame"/> (or <see cref="LabeledKind.DeepHeuristic"/>).
    /// Converts exact disc margins to centidiscs exactly once and preserves valid heuristic centidiscs without rescaling.
    /// </summary>
    public static (short ScoreCenti, LabeledKind Kind) FromSearchResult(SearchResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return TryClassifySearchResult(
            result,
            legalMask: null,
            expectedExactEmpties: null,
            requireExact: false,
            minRequiredDepth: 1,
            out short scoreCenti,
            out LabeledKind kind,
            out _)
            ? (scoreCenti, kind)
            : ((short)0, LabeledKind.Bound);
    }

    /// <summary>
    /// Strictly validates a <see cref="SearchResult"/> against completion, units, sentinel range, depth, and optional
    /// legal optimal move witness before permitting conversion to <see cref="LabeledKind.ExactEndgame"/> or
    /// <see cref="LabeledKind.DeepHeuristic"/>.
    /// </summary>
    public static bool TryClassifySearchResult(
        SearchResult result,
        ulong? legalMask,
        int? expectedExactEmpties,
        bool requireExact,
        int minRequiredDepth,
        out short scoreCenti,
        out LabeledKind kind,
        out LabelRejectReason rejectReason)
    {
        ArgumentNullException.ThrowIfNull(result);
        scoreCenti = 0;
        kind = LabeledKind.Bound;

        if (!Enum.IsDefined(result.Kind))
        {
            rejectReason = LabelRejectReason.UnknownScoreKind;
            return false;
        }

        switch (result.Kind)
        {
            case ScoreKind.None:
                rejectReason = LabelRejectReason.Placeholder;
                return false;

            case ScoreKind.WinLossDraw:
                rejectReason = LabelRejectReason.WldOnly;
                return false;

            case ScoreKind.Book:
                rejectReason = LabelRejectReason.UnsupportedBook;
                return false;

            case ScoreKind.Exact:
            {
                if (result.Score is < -64 or > 64)
                {
                    rejectReason = LabelRejectReason.OutOfRangeScore;
                    return false;
                }

                if (result.Depth <= 0 || (expectedExactEmpties.HasValue && result.Depth != expectedExactEmpties.Value))
                {
                    rejectReason = LabelRejectReason.IncompleteOrMissingDepth;
                    return false;
                }

                if (result.Move.Square is not { } moveSq
                    || (legalMask.HasValue && ((legalMask.Value & (1UL << moveSq.Index)) == 0)))
                {
                    rejectReason = LabelRejectReason.IllegalOrMissingWitness;
                    return false;
                }

                // Exact disc margin converted ONCE to centidiscs.
                scoreCenti = (short)(result.Score * 100);
                kind = LabeledKind.ExactEndgame;
                rejectReason = LabelRejectReason.None;
                return true;
            }

            case ScoreKind.Heuristic:
            {
                if (Math.Abs(result.Score) >= WinScoreSentinel - 64)
                {
                    // Selective midgame WinScoreSentinel (or +/-INFINITY_SCORE): NEVER tag ExactEndgame or DeepHeuristic!
                    rejectReason = LabelRejectReason.UnsupportedWinSentinel;
                    return false;
                }

                if (requireExact)
                {
                    rejectReason = LabelRejectReason.BoundOrNonExactSolve;
                    return false;
                }

                if (result.Score is < -6400 or > 6400)
                {
                    rejectReason = LabelRejectReason.OutOfRangeScore;
                    return false;
                }

                int requiredDepth = Math.Max(1, minRequiredDepth);
                if (result.Depth <= 0 || result.Depth < requiredDepth)
                {
                    rejectReason = LabelRejectReason.IncompleteOrMissingDepth;
                    return false;
                }

                if (result.Move.Square is not { } moveSq
                    || (legalMask.HasValue && ((legalMask.Value & (1UL << moveSq.Index)) == 0)))
                {
                    rejectReason = LabelRejectReason.IllegalOrMissingWitness;
                    return false;
                }

                // Heuristic score is ALREADY in centidiscs — do NOT rescale.
                scoreCenti = (short)result.Score;
                kind = LabeledKind.DeepHeuristic;
                rejectReason = LabelRejectReason.None;
                return true;
            }

            default:
                rejectReason = LabelRejectReason.UnknownScoreKind;
                return false;
        }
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
    /// Complete strict label-replay certificate recording nominal/requested/submitted/returned/attained depth,
    /// actual search entry empties, forced-pass and forced-move counts, exact/terminal crossings, final perspective
    /// sign, legal optimal move witness, completion status, and typed fail-closed rejection reason.
    /// </summary>
    public readonly record struct StrictLabelReplayResult(
        short ScoreCenti,
        LabeledKind Kind,
        bool IsAccepted,
        LabelRejectReason RejectReason,
        int InitialDiscs,
        int InitialEmpties,
        byte NominalRequestedDepth,
        byte RequestedDepth,
        int EntryEmpties,
        byte SubmittedDepth,
        byte ReturnedDepth,
        byte AchievedDepth,
        int ForcedPassCount,
        int ForcedMoveCount,
        int FinalSign,
        bool CrossedIntoExact,
        bool CrossedIntoTerminal,
        bool SolvedAtCutoffBeforeForced,
        bool WasTerminal,
        byte WitnessSquare,
        ScoreKind RawSearchKind,
        int RawSearchScore,
        ushort UncertaintyCenti,
        bool HadForcedPass,
        bool TimedOut)
    {
        public EvalLabelResult ToEvalLabelResult() => new(
            ScoreCenti,
            Kind,
            RequestedDepth,
            AchievedDepth,
            UncertaintyCenti,
            HadForcedPass,
            TimedOut);
    }

    /// <summary>
    /// Strict teacher evaluation with full replay certificate:
    /// (1) terminal/pass first (passes negate sign with zero depth charge),
    /// (2) exact solve at/below <paramref name="exactEmpties"/> BEFORE forced-move placement,
    /// (3) above cutoff each forced placement negates sign and charges 1 ply against ordinary depth (floor 1),
    /// (4) ordinary depth capped at <c>max(1, e - 9)</c>,
    /// (5) fail-closed rejection of bounds, WLD-only, timeouts, cancellations, placeholders, unsupported win sentinels,
    ///     missing/incomplete depth, and illegal/missing witnesses.
    /// </summary>
    public static StrictLabelReplayResult EvaluatePositionStrictDetailed(
        SearchEngine engine,
        ulong own,
        ulong opponent,
        int midDepth,
        int lowDiscDepth,
        int exactEmpties,
        bool allowForcedShortcut = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(engine);
        return EvaluatePositionStrictDetailed(
            (curOwn, curOpp, limits, ct) =>
            {
                engine.ClearHash();
                return engine.Search(new Board(curOwn, curOpp), Player.Black, limits, cancellationToken: ct);
            },
            own,
            opponent,
            midDepth,
            lowDiscDepth,
            exactEmpties,
            allowForcedShortcut,
            cancellationToken);
    }

    /// <summary>
    /// Deterministic, search-backend-independent strict label replay (injectable solver delegate for unit testing
    /// and replay verification of every edge case, sentinel, cancellation, timeout, witness, and depth-cap rule).
    /// </summary>
    public static StrictLabelReplayResult EvaluatePositionStrictDetailed(
        Func<ulong, ulong, SearchLimits, CancellationToken, SearchResult> searchFunc,
        ulong own,
        ulong opponent,
        int midDepth,
        int lowDiscDepth,
        int exactEmpties,
        bool allowForcedShortcut = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(searchFunc);
        if ((own & opponent) != 0)
        {
            return new StrictLabelReplayResult(
                ScoreCenti: 0, Kind: LabeledKind.Bound, IsAccepted: false, RejectReason: LabelRejectReason.InvalidBoard,
                InitialDiscs: 0, InitialEmpties: 0, NominalRequestedDepth: 0, RequestedDepth: 0, EntryEmpties: 0,
                SubmittedDepth: 0, ReturnedDepth: 0, AchievedDepth: 0, ForcedPassCount: 0, ForcedMoveCount: 0,
                FinalSign: 1, CrossedIntoExact: false, CrossedIntoTerminal: false, SolvedAtCutoffBeforeForced: false,
                WasTerminal: false, WitnessSquare: ProvenanceRecord.RootChildSquare, RawSearchKind: ScoreKind.None,
                RawSearchScore: 0, UncertaintyCenti: 6400, HadForcedPass: false, TimedOut: false);
        }

        int initDiscs = BitOperations.PopCount(own | opponent);
        int initEmpties = 64 - initDiscs;
        int nominalBase = initDiscs < 12 ? lowDiscDepth : midDepth;
        byte nominalDepth = (byte)Math.Clamp(nominalBase, 0, 64);
        bool initWasExactCutoff = initEmpties <= exactEmpties;
        byte requestedDepth = (byte)(initWasExactCutoff
            ? initEmpties
            : Math.Min(nominalBase, Math.Max(1, initEmpties - 9)));

        int sign = 1;
        int forcedPassCount = 0;
        int forcedMoveCount = 0;

        while (true)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                int curE = 64 - BitOperations.PopCount(own | opponent);
                return new StrictLabelReplayResult(
                    ScoreCenti: 0, Kind: LabeledKind.Bound, IsAccepted: false, RejectReason: LabelRejectReason.Cancelled,
                    InitialDiscs: initDiscs, InitialEmpties: initEmpties, NominalRequestedDepth: nominalDepth,
                    RequestedDepth: requestedDepth, EntryEmpties: curE, SubmittedDepth: 0, ReturnedDepth: 0,
                    AchievedDepth: 0, ForcedPassCount: forcedPassCount, ForcedMoveCount: forcedMoveCount,
                    FinalSign: sign, CrossedIntoExact: false, CrossedIntoTerminal: false, SolvedAtCutoffBeforeForced: false,
                    WasTerminal: false, WitnessSquare: ProvenanceRecord.RootChildSquare, RawSearchKind: ScoreKind.None,
                    RawSearchScore: 0, UncertaintyCenti: 6400, HadForcedPass: forcedPassCount > 0, TimedOut: true);
            }

            int empties = 64 - BitOperations.PopCount(own | opponent);
            ulong legal = Bitboards.LegalMoves(own, opponent);

            // Rule 1: Terminal / Pass FIRST.
            if (legal == 0)
            {
                ulong oppLegal = Bitboards.LegalMoves(opponent, own);
                if (oppLegal == 0 || empties == 0)
                {
                    int finalDiff = FinalScore(own, opponent) * sign;
                    short termCenti = (short)Math.Clamp(finalDiff * 100, -6400, 6400);
                    return new StrictLabelReplayResult(
                        ScoreCenti: termCenti, Kind: LabeledKind.ExactEndgame, IsAccepted: true, RejectReason: LabelRejectReason.None,
                        InitialDiscs: initDiscs, InitialEmpties: initEmpties, NominalRequestedDepth: nominalDepth,
                        RequestedDepth: requestedDepth, EntryEmpties: empties, SubmittedDepth: 0, ReturnedDepth: (byte)empties,
                        AchievedDepth: (byte)empties, ForcedPassCount: forcedPassCount, ForcedMoveCount: forcedMoveCount,
                        FinalSign: sign, CrossedIntoExact: false, CrossedIntoTerminal: forcedMoveCount > 0 || forcedPassCount > 0,
                        SolvedAtCutoffBeforeForced: false, WasTerminal: true, WitnessSquare: ProvenanceRecord.RootChildSquare,
                        RawSearchKind: ScoreKind.Exact, RawSearchScore: finalDiff, UncertaintyCenti: 0,
                        HadForcedPass: forcedPassCount > 0, TimedOut: false);
                }

                // One-sided forced pass: swap sides, negate sign, ZERO forced-move depth charge.
                forcedPassCount++;
                (own, opponent) = (opponent, own);
                sign = -sign;
                continue;
            }

            // Rule 2: Exact solve at/below cutoff BEFORE forced-move placement.
            if (empties <= exactEmpties)
            {
                bool solvedBeforeForced = BitOperations.PopCount(legal) == 1;
                bool crossedExact = !initWasExactCutoff && forcedMoveCount > 0;
                try
                {
                    SearchResult res = searchFunc(own, opponent, SearchLimits.Solve, cancellationToken);
                    if (!TryClassifySearchResult(
                            res,
                            legalMask: legal,
                            expectedExactEmpties: empties,
                            requireExact: true,
                            minRequiredDepth: empties,
                            out short rawCenti,
                            out LabeledKind kind,
                            out LabelRejectReason rejectReason))
                    {
                        bool timedOut = rejectReason is LabelRejectReason.Timeout or LabelRejectReason.Cancelled
                            or LabelRejectReason.BoundOrNonExactSolve or LabelRejectReason.WldOnly
                            or LabelRejectReason.IncompleteOrMissingDepth or LabelRejectReason.Placeholder;
                        return new StrictLabelReplayResult(
                            ScoreCenti: 0, Kind: LabeledKind.Bound, IsAccepted: false, RejectReason: rejectReason,
                            InitialDiscs: initDiscs, InitialEmpties: initEmpties, NominalRequestedDepth: nominalDepth,
                            RequestedDepth: requestedDepth, EntryEmpties: empties, SubmittedDepth: (byte)empties,
                            ReturnedDepth: (byte)Math.Clamp(res.Depth, 0, 64), AchievedDepth: 0,
                            ForcedPassCount: forcedPassCount, ForcedMoveCount: forcedMoveCount, FinalSign: sign,
                            CrossedIntoExact: crossedExact, CrossedIntoTerminal: false,
                            SolvedAtCutoffBeforeForced: solvedBeforeForced, WasTerminal: false,
                            WitnessSquare: ProvenanceRecord.RootChildSquare, RawSearchKind: res.Kind,
                            RawSearchScore: res.Score, UncertaintyCenti: 6400, HadForcedPass: forcedPassCount > 0,
                            TimedOut: timedOut);
                    }

                    short finalCenti = (short)Math.Clamp(rawCenti * sign, -6400, 6400);
                    return new StrictLabelReplayResult(
                        ScoreCenti: finalCenti, Kind: kind, IsAccepted: true, RejectReason: LabelRejectReason.None,
                        InitialDiscs: initDiscs, InitialEmpties: initEmpties, NominalRequestedDepth: nominalDepth,
                        RequestedDepth: requestedDepth, EntryEmpties: empties, SubmittedDepth: (byte)empties,
                        ReturnedDepth: (byte)res.Depth, AchievedDepth: (byte)empties,
                        ForcedPassCount: forcedPassCount, ForcedMoveCount: forcedMoveCount, FinalSign: sign,
                        CrossedIntoExact: crossedExact, CrossedIntoTerminal: false,
                        SolvedAtCutoffBeforeForced: solvedBeforeForced, WasTerminal: false,
                        WitnessSquare: (byte)res.Move.Square!.Value.Index, RawSearchKind: res.Kind,
                        RawSearchScore: res.Score, UncertaintyCenti: 0, HadForcedPass: forcedPassCount > 0,
                        TimedOut: false);
                }
                catch (OperationCanceledException)
                {
                    return new StrictLabelReplayResult(
                        ScoreCenti: 0, Kind: LabeledKind.Bound, IsAccepted: false, RejectReason: LabelRejectReason.Cancelled,
                        InitialDiscs: initDiscs, InitialEmpties: initEmpties, NominalRequestedDepth: nominalDepth,
                        RequestedDepth: requestedDepth, EntryEmpties: empties, SubmittedDepth: (byte)empties,
                        ReturnedDepth: 0, AchievedDepth: 0, ForcedPassCount: forcedPassCount,
                        ForcedMoveCount: forcedMoveCount, FinalSign: sign, CrossedIntoExact: crossedExact,
                        CrossedIntoTerminal: false, SolvedAtCutoffBeforeForced: solvedBeforeForced, WasTerminal: false,
                        WitnessSquare: ProvenanceRecord.RootChildSquare, RawSearchKind: ScoreKind.None,
                        RawSearchScore: 0, UncertaintyCenti: 6400, HadForcedPass: forcedPassCount > 0, TimedOut: true);
                }
            }

            // Rule 3: Forced-move placement ABOVE cutoff (charges 1 ply per forced move when strict).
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
                    forcedMoveCount++;
                }

                continue;
            }

            // Rule 4: Ordinary midgame search with cap max(1, e - 9) and strict forced-move charge (floor 1).
            int discs = 64 - empties;
            int baseDepth = discs < 12 ? lowDiscDepth : midDepth;
            int depth = Math.Min(baseDepth, Math.Max(1, empties - 9));
            if (!allowForcedShortcut && forcedMoveCount > 0)
            {
                depth = Math.Max(1, depth - forcedMoveCount);
            }

            try
            {
                SearchResult midRes = searchFunc(own, opponent, SearchLimits.FixedDepth(depth, useOpeningBook: false), cancellationToken);
                if (!TryClassifySearchResult(
                        midRes,
                        legalMask: legal,
                        expectedExactEmpties: empties,
                        requireExact: false,
                        minRequiredDepth: depth,
                        out short rawCenti,
                        out LabeledKind kind,
                        out LabelRejectReason rejectReason))
                {
                    bool timedOut = rejectReason is LabelRejectReason.Timeout or LabelRejectReason.Cancelled
                        or LabelRejectReason.IncompleteOrMissingDepth or LabelRejectReason.Placeholder;
                    return new StrictLabelReplayResult(
                        ScoreCenti: 0, Kind: LabeledKind.Bound, IsAccepted: false, RejectReason: rejectReason,
                        InitialDiscs: initDiscs, InitialEmpties: initEmpties, NominalRequestedDepth: nominalDepth,
                        RequestedDepth: requestedDepth, EntryEmpties: empties, SubmittedDepth: (byte)depth,
                        ReturnedDepth: (byte)Math.Clamp(midRes.Depth, 0, 64), AchievedDepth: 0,
                        ForcedPassCount: forcedPassCount, ForcedMoveCount: forcedMoveCount, FinalSign: sign,
                        CrossedIntoExact: false, CrossedIntoTerminal: false, SolvedAtCutoffBeforeForced: false,
                        WasTerminal: false, WitnessSquare: ProvenanceRecord.RootChildSquare, RawSearchKind: midRes.Kind,
                        RawSearchScore: midRes.Score, UncertaintyCenti: 6400, HadForcedPass: forcedPassCount > 0,
                        TimedOut: timedOut);
                }

                // Never allow ExactEndgame when midgame depth did not solve to empties.
                if (kind == LabeledKind.ExactEndgame && midRes.Depth != empties)
                {
                    return new StrictLabelReplayResult(
                        ScoreCenti: 0, Kind: LabeledKind.Bound, IsAccepted: false, RejectReason: LabelRejectReason.IncompleteOrMissingDepth,
                        InitialDiscs: initDiscs, InitialEmpties: initEmpties, NominalRequestedDepth: nominalDepth,
                        RequestedDepth: requestedDepth, EntryEmpties: empties, SubmittedDepth: (byte)depth,
                        ReturnedDepth: (byte)Math.Clamp(midRes.Depth, 0, 64), AchievedDepth: 0,
                        ForcedPassCount: forcedPassCount, ForcedMoveCount: forcedMoveCount, FinalSign: sign,
                        CrossedIntoExact: false, CrossedIntoTerminal: false, SolvedAtCutoffBeforeForced: false,
                        WasTerminal: false, WitnessSquare: ProvenanceRecord.RootChildSquare, RawSearchKind: midRes.Kind,
                        RawSearchScore: midRes.Score, UncertaintyCenti: 6400, HadForcedPass: forcedPassCount > 0,
                        TimedOut: false);
                }

                short finalCenti = (short)Math.Clamp(rawCenti * sign, -6400, 6400);
                int achieved = midRes.Depth;
                ushort unc = kind == LabeledKind.ExactEndgame
                    ? (ushort)0
                    : (ushort)(achieved >= 18 ? 40 : achieved >= 16 ? 50 : achieved >= 14 ? 75 : achieved >= 12 ? 100 : 150);
                return new StrictLabelReplayResult(
                    ScoreCenti: finalCenti, Kind: kind, IsAccepted: true, RejectReason: LabelRejectReason.None,
                    InitialDiscs: initDiscs, InitialEmpties: initEmpties, NominalRequestedDepth: nominalDepth,
                    RequestedDepth: requestedDepth, EntryEmpties: empties, SubmittedDepth: (byte)depth,
                    ReturnedDepth: (byte)Math.Clamp(midRes.Depth, 0, 64), AchievedDepth: (byte)Math.Clamp(achieved, 0, 64),
                    ForcedPassCount: forcedPassCount, ForcedMoveCount: forcedMoveCount, FinalSign: sign,
                    CrossedIntoExact: kind == LabeledKind.ExactEndgame, CrossedIntoTerminal: false,
                    SolvedAtCutoffBeforeForced: false, WasTerminal: false,
                    WitnessSquare: (byte)midRes.Move.Square!.Value.Index, RawSearchKind: midRes.Kind,
                    RawSearchScore: midRes.Score, UncertaintyCenti: unc, HadForcedPass: forcedPassCount > 0,
                    TimedOut: false);
            }
            catch (OperationCanceledException)
            {
                return new StrictLabelReplayResult(
                    ScoreCenti: 0, Kind: LabeledKind.Bound, IsAccepted: false, RejectReason: LabelRejectReason.Cancelled,
                    InitialDiscs: initDiscs, InitialEmpties: initEmpties, NominalRequestedDepth: nominalDepth,
                    RequestedDepth: requestedDepth, EntryEmpties: empties, SubmittedDepth: (byte)depth,
                    ReturnedDepth: 0, AchievedDepth: 0, ForcedPassCount: forcedPassCount,
                    ForcedMoveCount: forcedMoveCount, FinalSign: sign, CrossedIntoExact: false,
                    CrossedIntoTerminal: false, SolvedAtCutoffBeforeForced: false, WasTerminal: false,
                    WitnessSquare: ProvenanceRecord.RootChildSquare, RawSearchKind: ScoreKind.None,
                    RawSearchScore: 0, UncertaintyCenti: 6400, HadForcedPass: forcedPassCount > 0, TimedOut: true);
            }
        }
    }

    /// <summary>
    /// Strict teacher evaluation: records requested vs achieved depth, never tags non-Exact, selective win sentinels,
    /// WLD-only, placeholder, missing-depth, or canceled/timed-out solver outputs as <see cref="LabeledKind.ExactEndgame"/>,
    /// and optionally charges 1 ply per forced placement above the exact cutoff.
    /// </summary>
    public static EvalLabelResult EvaluatePositionStrict(
        SearchEngine engine,
        ulong own,
        ulong opponent,
        int midDepth,
        int lowDiscDepth,
        int exactEmpties,
        bool allowForcedShortcut = false,
        CancellationToken cancellationToken = default) =>
        EvaluatePositionStrictDetailed(
            engine, own, opponent, midDepth, lowDiscDepth, exactEmpties, allowForcedShortcut, cancellationToken)
        .ToEvalLabelResult();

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
