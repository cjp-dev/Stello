using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using Stello.Engine.Evaluation;

namespace Stello.Trainer;

/// <summary>
/// Exact 72,819-row F16 / W32 orbit geometry and 120-unordered-pair joint support indexer
/// derived directly from <see cref="PatternSet.Stello16"/>:
/// <list type="bullet">
/// <item><c>corner9</c>: 4 placements, 19,683 raw -> 10,206 folded rows</item>
/// <item><c>edge+2x</c>: 4 placements, 59,049 raw -> 29,646 folded rows</item>
/// <item><c>hv2</c>: 4 placements, 6,561 raw -> 3,321 folded rows</item>
/// <item><c>center10</c>: 4 placements, 59,049 raw -> 29,646 folded rows</item>
/// </list>
/// Totals: 16 occurrences, 72,819 folded rows (144,342 raw), 120 unordered occurrence pairs per evaluation.
/// Indexing is strictly semantic (<c>shape_id + folded_representative</c>) and 100% D4-invariant on both
/// the 16-occurrence folded-row multiset and the 120-unordered-pair multiset.
/// </summary>
internal sealed class F16OrbitGeometry
{
    public const int OrbitCount = 4;
    public const int OccurrenceCount = 16;
    public const int PairCount = 120; // 16 * 15 / 2
    public const int ExpectedTotalFoldedRows = 72_819;
    public const int ExpectedTotalRawRows = 144_342;

    private static readonly string[] OrbitShapeNames = ["corner9", "edge+2x", "hv2", "center10"];
    private static readonly int[] ExpectedOrbitFoldedSizes = [10_206, 29_646, 3_321, 29_646];
    private static readonly int[] ExpectedOrbitRawSizes = [19_683, 59_049, 6_561, 59_049];

    public static F16OrbitGeometry Instance { get; } = new();

    private readonly PatternShape[] _shapes;
    private readonly int[][] _rawToDenseFolded;
    private readonly (int OrbitIdx, PatternShape Shape, int Symmetry)[] _occurrences;
    private readonly int[] _activeSymmetries;
    private readonly int[] _orbitOffsets;
    private readonly int[] _orbitFoldedCounts;
    private readonly int[] _orbitRawCounts;
    private readonly byte[] _rowToOrbit;

    private F16OrbitGeometry()
    {
        PatternSet s16 = PatternSet.Stello16;
        _shapes = new PatternShape[OrbitCount];
        _rawToDenseFolded = new int[OrbitCount][];
        _orbitOffsets = new int[OrbitCount];
        _orbitFoldedCounts = new int[OrbitCount];
        _orbitRawCounts = new int[OrbitCount];

        var occList = new List<(int OrbitIdx, PatternShape Shape, int Symmetry)>(OccurrenceCount);
        int offset = 0;

        for (int o = 0; o < OrbitCount; o++)
        {
            string targetName = OrbitShapeNames[o];
            PatternShape shape = s16.Shapes.FirstOrDefault(sh => sh.Name == targetName)
                ?? throw new InvalidOperationException($"PatternSet.Stello16 missing required F16 orbit shape '{targetName}'.");

            if (shape.Placements.Count != 4)
            {
                throw new InvalidOperationException($"F16 orbit '{targetName}' expected 4 placements, got {shape.Placements.Count}.");
            }

            if (shape.Size != ExpectedOrbitRawSizes[o] || shape.Representatives.Count != ExpectedOrbitFoldedSizes[o])
            {
                throw new InvalidOperationException(
                    $"F16 orbit '{targetName}' geometry mismatch: raw={shape.Size} (exp {ExpectedOrbitRawSizes[o]}), folded={shape.Representatives.Count} (exp {ExpectedOrbitFoldedSizes[o]}).");
            }

            _shapes[o] = shape;
            _orbitOffsets[o] = offset;
            _orbitFoldedCounts[o] = shape.Representatives.Count;
            _orbitRawCounts[o] = shape.Size;

            var repToLocal = new Dictionary<int, int>(shape.Representatives.Count);
            for (int r = 0; r < shape.Representatives.Count; r++)
            {
                repToLocal[shape.Representatives[r]] = r;
            }

            var rawToDense = new int[shape.Size];
            for (int raw = 0; raw < shape.Size; raw++)
            {
                int rep = shape.Fold[raw];
                rawToDense[raw] = offset + repToLocal[rep];
            }

            _rawToDenseFolded[o] = rawToDense;
            foreach (int sym in shape.Placements)
            {
                occList.Add((o, shape, sym));
            }

            offset += shape.Representatives.Count;
        }

        if (offset != ExpectedTotalFoldedRows)
        {
            throw new InvalidOperationException($"F16 total folded rows mismatch: {offset} != {ExpectedTotalFoldedRows}.");
        }

        if (occList.Count != OccurrenceCount)
        {
            throw new InvalidOperationException($"F16 total occurrences mismatch: {occList.Count} != {OccurrenceCount}.");
        }

        _occurrences = occList.ToArray();
        _activeSymmetries = _occurrences.Select(x => x.Symmetry).Distinct().Order().ToArray();

        _rowToOrbit = new byte[ExpectedTotalFoldedRows];
        for (int o = 0; o < OrbitCount; o++)
        {
            int start = _orbitOffsets[o];
            int len = _orbitFoldedCounts[o];
            Array.Fill(_rowToOrbit, (byte)o, start, len);
        }

        GeometrySha256 = ComputeGeometryDigest();
    }

    public int TotalFoldedRows => ExpectedTotalFoldedRows;
    public int TotalRawRows => ExpectedTotalRawRows;
    public IReadOnlyList<string> OrbitNames => OrbitShapeNames;
    public IReadOnlyList<int> OrbitOffsets => _orbitOffsets;
    public IReadOnlyList<int> OrbitFoldedCounts => _orbitFoldedCounts;
    public IReadOnlyList<int> OrbitRawCounts => _orbitRawCounts;
    public string GeometrySha256 { get; }

    public int OrbitOfRow(int rowId) => _rowToOrbit[rowId];

    /// <summary>Packs an unordered pair of folded row IDs into a canonical 64-bit key (<c>min &lt;= max</c>).</summary>
    public static ulong PackUnorderedPair(int rowA, int rowB)
    {
        uint lo = (uint)(rowA <= rowB ? rowA : rowB);
        uint hi = (uint)(rowA <= rowB ? rowB : rowA);
        return ((ulong)lo << 17) | hi;
    }

    public static (int MinRow, int MaxRow) UnpackUnorderedPair(ulong pairKey) =>
        ((int)(pairKey >> 17), (int)(pairKey & 0x1FFFFUL));

    public bool IsWithinOrbitPair(ulong pairKey)
    {
        (int lo, int hi) = UnpackUnorderedPair(pairKey);
        return _rowToOrbit[lo] == _rowToOrbit[hi];
    }

    /// <summary>
    /// Extracts the 16 folded F16 row IDs (in <c>[0, 72818]</c>) for side-relative board <c>(own, opponent)</c>.
    /// </summary>
    public void ExtractOccurrences(ulong own, ulong opponent, Span<int> foldedRows16)
    {
        if (foldedRows16.Length < OccurrenceCount)
        {
            throw new ArgumentException($"Expected destination span of length >= {OccurrenceCount}.", nameof(foldedRows16));
        }

        Span<ulong> tOwn = stackalloc ulong[Symmetry.Count];
        Span<ulong> tOpp = stackalloc ulong[Symmetry.Count];
        foreach (int sym in _activeSymmetries)
        {
            tOwn[sym] = Symmetry.Apply(own, sym);
            tOpp[sym] = Symmetry.Apply(opponent, sym);
        }

        for (int i = 0; i < OccurrenceCount; i++)
        {
            (int orbitIdx, PatternShape shape, int sym) = _occurrences[i];
            int raw = shape.Index(tOwn[sym], tOpp[sym]);
            foldedRows16[i] = _rawToDenseFolded[orbitIdx][raw];
        }
    }

    /// <summary>
    /// Extracts the 16 folded F16 row IDs sorted in non-decreasing order (100% D4-invariant multiset).
    /// </summary>
    public void ExtractSortedOccurrences(ulong own, ulong opponent, Span<int> sortedRows16)
    {
        ExtractOccurrences(own, opponent, sortedRows16);
        sortedRows16[..OccurrenceCount].Sort();
    }

    /// <summary>
    /// Extracts all 120 unordered pairs of occurrences from 16 folded row IDs as canonical keys
    /// <c>(minRow &lt;&lt; 17) | maxRow</c> (including self-pairs <c>(r, r)</c> when two distinct placements
    /// yield the same folded row on a symmetric board), sorted in non-decreasing order (100% D4-invariant).
    /// </summary>
    public static void ExtractSortedUnorderedPairs(ReadOnlySpan<int> foldedRows16, Span<ulong> pairKeys120)
    {
        if (foldedRows16.Length < OccurrenceCount)
        {
            throw new ArgumentException($"Expected >= {OccurrenceCount} folded rows.", nameof(foldedRows16));
        }

        if (pairKeys120.Length < PairCount)
        {
            throw new ArgumentException($"Expected destination span of length >= {PairCount}.", nameof(pairKeys120));
        }

        int k = 0;
        for (int i = 0; i < OccurrenceCount; i++)
        {
            int ri = foldedRows16[i];
            for (int j = i + 1; j < OccurrenceCount; j++)
            {
                pairKeys120[k++] = PackUnorderedPair(ri, foldedRows16[j]);
            }
        }

        pairKeys120[..PairCount].Sort();
    }

    public static int BandIndexOfDiscs(int discs) => discs switch
    {
        >= 12 and <= 15 => 0, // B1
        >= 16 and <= 23 => 1, // B2
        >= 24 and <= 31 => 2, // B3 (mandatory)
        >= 32 and <= 39 => 3, // B4 (mandatory)
        >= 40 and <= 44 => 4, // B5 (mandatory)
        >= 45 and <= 52 => 5, // B6 (mandatory)
        >= 53 and <= 58 => 6, // B7 (mandatory)
        >= 59 and <= 63 => 7, // B8 (bg-only boundary)
        _ => -1,
    };

    public const int BandCount = 8;
    public static readonly string[] BandIds = ["B1", "B2", "B3", "B4", "B5", "B6", "B7", "B8"];
    public static readonly (int MinD, int MaxD, bool Mandatory)[] BandRanges =
    [
        (12, 15, false),
        (16, 23, false),
        (24, 31, true),
        (32, 39, true),
        (40, 44, true),
        (45, 52, true),
        (53, 58, true),
        (59, 63, false),
    ];

    private string ComputeGeometryDigest()
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> buf = stackalloc byte[4];
        for (int o = 0; o < OrbitCount; o++)
        {
            int[] map = _rawToDenseFolded[o];
            BinaryPrimitives.WriteInt32LittleEndian(buf, map.Length);
            sha.AppendData(buf);
            for (int i = 0; i < map.Length; i++)
            {
                BinaryPrimitives.WriteInt32LittleEndian(buf, map[i]);
                sha.AppendData(buf);
            }
        }

        return Convert.ToHexString(sha.GetHashAndReset());
    }
}

/// <summary>
/// Compact, query-driven exact 120-pair TRAIN_CORE support index with per-row 64-bit partner bloom filtering
/// and open-addressed hash table so 276M+ training boards can be joined against millions of exposure/anchor
/// query pairs in O(query pairs) memory with 100% exact board-appearance and per-band counts.
/// </summary>
internal sealed class QueryPairSupportIndex
{
    private const ulong EmptyKey = ulong.MaxValue;

    private readonly ulong[] _keys;
    private readonly int[] _slots;
    private readonly int _mask;
    private readonly ulong[] _rowPartnerBloom;
    private readonly ulong[] _slotToKey;
    private readonly long[] _globalBoardCounts;
    private readonly long[] _globalOccurrenceCounts;
    private readonly long[,] _bandBoardCounts;

    public QueryPairSupportIndex(IEnumerable<ulong> distinctQueryPairKeys)
    {
        var unique = new HashSet<ulong>(distinctQueryPairKeys);
        int count = unique.Count;
        _slotToKey = new ulong[count];
        unique.CopyTo(_slotToKey);
        Array.Sort(_slotToKey);

        int cap = 16;
        while (cap < count * 2 + 16)
        {
            cap <<= 1;
        }

        _mask = cap - 1;
        _keys = new ulong[cap];
        _slots = new int[cap];
        Array.Fill(_keys, EmptyKey);
        Array.Fill(_slots, -1);

        _rowPartnerBloom = new ulong[F16OrbitGeometry.ExpectedTotalFoldedRows];
        for (int s = 0; s < count; s++)
        {
            ulong key = _slotToKey[s];
            (int lo, int hi) = F16OrbitGeometry.UnpackUnorderedPair(key);
            _rowPartnerBloom[lo] |= 1UL << (hi & 63);

            int idx = MixHash(key) & _mask;
            while (_keys[idx] != EmptyKey)
            {
                idx = (idx + 1) & _mask;
            }

            _keys[idx] = key;
            _slots[idx] = s;
        }

        _globalBoardCounts = new long[count];
        _globalOccurrenceCounts = new long[count];
        _bandBoardCounts = new long[F16OrbitGeometry.BandCount, count];
    }

    public int QueryPairCount => _slotToKey.Length;

    public int TryFindSlot(ulong pairKey)
    {
        if (_slotToKey.Length == 0) return -1;
        int idx = MixHash(pairKey) & _mask;
        while (true)
        {
            ulong k = _keys[idx];
            if (k == pairKey) return _slots[idx];
            if (k == EmptyKey) return -1;
            idx = (idx + 1) & _mask;
        }
    }

    public long GetGlobalBoardCount(ulong pairKey)
    {
        int slot = TryFindSlot(pairKey);
        return slot >= 0 ? _globalBoardCounts[slot] : 0L;
    }

    public long GetGlobalOccurrenceCount(ulong pairKey)
    {
        int slot = TryFindSlot(pairKey);
        return slot >= 0 ? _globalOccurrenceCounts[slot] : 0L;
    }

    public long GetBandBoardCount(int bandIdx, ulong pairKey)
    {
        if ((uint)bandIdx >= F16OrbitGeometry.BandCount) return 0L;
        int slot = TryFindSlot(pairKey);
        return slot >= 0 ? _bandBoardCounts[bandIdx, slot] : 0L;
    }

    /// <summary>
    /// Updates exact query-pair board and occurrence counts from one unique TRAIN_CORE board's sorted 16 folded rows.
    /// Distinct pairs on the board increment <c>_globalBoardCounts</c> by 1 (never inflated by symmetric multiplicity),
    /// while <c>_globalOccurrenceCounts</c> tracks total pair multiplicity across all 120 occurrence pairs.
    /// </summary>
    public void AddSortedBoardRows(ReadOnlySpan<int> sortedRows16, int bandIdx)
    {
        if (_slotToKey.Length == 0) return;

        // Deduplicate sortedRows16 into unique rows + multiplicities (m <= 16).
        Span<int> uRow = stackalloc int[F16OrbitGeometry.OccurrenceCount];
        Span<int> uMult = stackalloc int[F16OrbitGeometry.OccurrenceCount];
        int m = 0;
        for (int i = 0; i < F16OrbitGeometry.OccurrenceCount; i++)
        {
            int r = sortedRows16[i];
            if (m > 0 && uRow[m - 1] == r)
            {
                uMult[m - 1]++;
            }
            else
            {
                uRow[m] = r;
                uMult[m] = 1;
                m++;
            }
        }

        bool validBand = (uint)bandIdx < F16OrbitGeometry.BandCount;
        for (int i = 0; i < m; i++)
        {
            int ri = uRow[i];
            ulong bloom = _rowPartnerBloom[ri];
            if (bloom == 0UL) continue;

            int ci = uMult[i];
            if (ci >= 2 && (bloom & (1UL << (ri & 63))) != 0UL)
            {
                ulong selfKey = F16OrbitGeometry.PackUnorderedPair(ri, ri);
                int slot = TryFindSlot(selfKey);
                if (slot >= 0)
                {
                    _globalBoardCounts[slot]++;
                    _globalOccurrenceCounts[slot] += (long)ci * (ci - 1) / 2;
                    if (validBand) _bandBoardCounts[bandIdx, slot]++;
                }
            }

            for (int j = i + 1; j < m; j++)
            {
                int rj = uRow[j];
                if ((bloom & (1UL << (rj & 63))) == 0UL) continue;
                ulong key = F16OrbitGeometry.PackUnorderedPair(ri, rj);
                int slot = TryFindSlot(key);
                if (slot >= 0)
                {
                    _globalBoardCounts[slot]++;
                    _globalOccurrenceCounts[slot] += (long)ci * uMult[j];
                    if (validBand) _bandBoardCounts[bandIdx, slot]++;
                }
            }
        }
    }

    public void MergeFrom(QueryPairSupportIndex other)
    {
        if (other._slotToKey.Length != _slotToKey.Length)
        {
            throw new InvalidOperationException("Cannot merge QueryPairSupportIndex instances with different query sets.");
        }

        for (int s = 0; s < _slotToKey.Length; s++)
        {
            _globalBoardCounts[s] += other._globalBoardCounts[s];
            _globalOccurrenceCounts[s] += other._globalOccurrenceCounts[s];
        }

        for (int b = 0; b < F16OrbitGeometry.BandCount; b++)
        {
            for (int s = 0; s < _slotToKey.Length; s++)
            {
                _bandBoardCounts[b, s] += other._bandBoardCounts[b, s];
            }
        }
    }

    private static int MixHash(ulong key)
    {
        ulong z = (key ^ (key >> 30)) * 0xBF58_476D_1CE4_E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D0_49BB_1331_11EBUL;
        return (int)(z ^ (z >> 31));
    }
}

/// <summary>
/// Accumulates exact 72,819-row F16/W32 single-row support (board appearances + occurrence appearances, global,
/// per D-band B1..B8, and per parity) together with query-driven 120-pair joint support.
/// </summary>
internal sealed class F16SupportAccumulator
{
    private readonly F16OrbitGeometry _geom = F16OrbitGeometry.Instance;
    public long[] GlobalRowBoardCounts { get; } = new long[F16OrbitGeometry.ExpectedTotalFoldedRows];
    public long[] GlobalRowOccurrenceCounts { get; } = new long[F16OrbitGeometry.ExpectedTotalFoldedRows];
    public long[,] BandRowBoardCounts { get; } = new long[F16OrbitGeometry.BandCount, F16OrbitGeometry.ExpectedTotalFoldedRows];
    public long[,] ParityRowBoardCounts { get; } = new long[2, F16OrbitGeometry.ExpectedTotalFoldedRows];
    public QueryPairSupportIndex PairIndex { get; }
    public long TotalUniqueBoardsIndexed { get; private set; }

    public F16SupportAccumulator(IEnumerable<ulong> distinctQueryPairKeys)
    {
        PairIndex = new QueryPairSupportIndex(distinctQueryPairKeys);
    }

    public void AddUniqueBoard(ulong own, ulong opp, int discs)
    {
        Span<int> sorted = stackalloc int[F16OrbitGeometry.OccurrenceCount];
        _geom.ExtractSortedOccurrences(own, opp, sorted);
        int band = F16OrbitGeometry.BandIndexOfDiscs(discs);
        int parity = discs & 1;

        int prev = -1;
        for (int i = 0; i < F16OrbitGeometry.OccurrenceCount; i++)
        {
            int r = sorted[i];
            GlobalRowOccurrenceCounts[r]++;
            if (r != prev)
            {
                GlobalRowBoardCounts[r]++;
                ParityRowBoardCounts[parity, r]++;
                if ((uint)band < F16OrbitGeometry.BandCount)
                {
                    BandRowBoardCounts[band, r]++;
                }

                prev = r;
            }
        }

        PairIndex.AddSortedBoardRows(sorted, band);
        TotalUniqueBoardsIndexed++;
    }

    public void MergeFrom(F16SupportAccumulator other)
    {
        for (int r = 0; r < F16OrbitGeometry.ExpectedTotalFoldedRows; r++)
        {
            GlobalRowBoardCounts[r] += other.GlobalRowBoardCounts[r];
            GlobalRowOccurrenceCounts[r] += other.GlobalRowOccurrenceCounts[r];
            ParityRowBoardCounts[0, r] += other.ParityRowBoardCounts[0, r];
            ParityRowBoardCounts[1, r] += other.ParityRowBoardCounts[1, r];
        }

        for (int b = 0; b < F16OrbitGeometry.BandCount; b++)
        {
            for (int r = 0; r < F16OrbitGeometry.ExpectedTotalFoldedRows; r++)
            {
                BandRowBoardCounts[b, r] += other.BandRowBoardCounts[b, r];
            }
        }

        PairIndex.MergeFrom(other.PairIndex);
        TotalUniqueBoardsIndexed += other.TotalUniqueBoardsIndexed;
    }

    public (int ZeroRows, int RareRows, int CommonRows) CountRowBuckets(int rareMax = 19, int bandIdx = -1)
    {
        int zero = 0, rare = 0, common = 0;
        for (int r = 0; r < F16OrbitGeometry.ExpectedTotalFoldedRows; r++)
        {
            long c = bandIdx < 0 ? GlobalRowBoardCounts[r] : BandRowBoardCounts[bandIdx, r];
            if (c == 0) zero++;
            else if (c <= rareMax) rare++;
            else common++;
        }

        return (zero, rare, common);
    }

    public (int ZeroRows, int RareRows, int CommonRows) CountOrbitBuckets(int orbitIdx, int rareMax = 19, int bandIdx = -1)
    {
        int start = _geom.OrbitOffsets[orbitIdx];
        int end = start + _geom.OrbitFoldedCounts[orbitIdx];
        int zero = 0, rare = 0, common = 0;
        for (int r = start; r < end; r++)
        {
            long c = bandIdx < 0 ? GlobalRowBoardCounts[r] : BandRowBoardCounts[bandIdx, r];
            if (c == 0) zero++;
            else if (c <= rareMax) rare++;
            else common++;
        }

        return (zero, rare, common);
    }
}
