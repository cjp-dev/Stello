using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Stello.Engine;

namespace Stello.Trainer;

/// <summary>Exact D4-canonical board pair (own, opponent) in next-player perspective.</summary>
internal readonly record struct BoardKey(ulong MinOwn, ulong MinOpp) : IComparable<BoardKey>
{
    public ulong FamilyHash => TrainingData.Hash(MinOwn, MinOpp);

    public static BoardKey Of(ulong own, ulong opponent)
    {
        (ulong mo, ulong mp) = TrainingData.CanonicalBoard(own, opponent);
        return new BoardKey(mo, mp);
    }

    public int CompareTo(BoardKey other)
    {
        int c = MinOwn.CompareTo(other.MinOwn);
        return c != 0 ? c : MinOpp.CompareTo(other.MinOpp);
    }
}

/// <summary>Disjoint role assignment for all 67,245 reachable ply-8 side-relative D4 canonical families.</summary>
internal enum FamilyRole : byte
{
    TrainCore = 0,
    TrainExclBook = 1,
    ResSp05Pilot = 2,
    ResSp05Primary = 3,
    ResSp05Check = 4,
    ResSp05Quality = 5,
    ResSp06Pilot = 6,
    ResSp06Primary = 7,
    ResSp06Check = 8,
    ResSp06Quality = 9,
    Res05bPilot = 10,
    Res05bPrimary = 11,
    Res05bCheck = 12,
    Res05bQuality = 13,
    ValEarlyStop = 14,
    ValDevExact = 15,
    ValDevPlay = 16,
    ValExclBook = 17,
    TestSealed = 18,
    MpcExposed = 19,
    MpcSp05Confirm = 20,
    MpcSp06Confirm = 21,
    Mpc05bConfirm = 22,
}

/// <summary>Fixed 56-byte provenance sidecar record written 1-to-1 alongside .bin, .lab, and .sib rows.</summary>
internal readonly record struct ProvenanceRecord(
    ulong GameId,
    ulong FamMinOwn,
    ulong FamMinOpp,
    ulong TeacherConfigHash,
    uint RootId,
    float SamplingProb,
    ushort UncertaintyCenti,
    byte ChildSquare,
    byte ActualSide,
    byte PassFlags,
    byte RequestedDepth,
    byte AchievedDepth,
    byte RoleId,
    byte Kind,
    byte Source,
    byte Stage,
    byte SplitId,
    uint Reserved = 0)
{
    public const int Bytes = 56;
    public const byte RootChildSquare = 255;

    public BoardKey FamilyKey => new(FamMinOwn, FamMinOpp);
    public FamilyRole Role => (FamilyRole)RoleId;

    public void Write(Span<byte> dest)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(dest[0..], GameId);
        BinaryPrimitives.WriteUInt64LittleEndian(dest[8..], FamMinOwn);
        BinaryPrimitives.WriteUInt64LittleEndian(dest[16..], FamMinOpp);
        BinaryPrimitives.WriteUInt64LittleEndian(dest[24..], TeacherConfigHash);
        BinaryPrimitives.WriteUInt32LittleEndian(dest[32..], RootId);
        BinaryPrimitives.WriteSingleLittleEndian(dest[36..], SamplingProb);
        BinaryPrimitives.WriteUInt16LittleEndian(dest[40..], UncertaintyCenti);
        dest[42] = ChildSquare;
        dest[43] = ActualSide;
        dest[44] = PassFlags;
        dest[45] = RequestedDepth;
        dest[46] = AchievedDepth;
        dest[47] = RoleId;
        dest[48] = Kind;
        dest[49] = Source;
        dest[50] = Stage;
        dest[51] = SplitId;
        BinaryPrimitives.WriteUInt32LittleEndian(dest[52..], Reserved);
    }

    public static ProvenanceRecord Read(ReadOnlySpan<byte> src) => new(
        BinaryPrimitives.ReadUInt64LittleEndian(src[0..]),
        BinaryPrimitives.ReadUInt64LittleEndian(src[8..]),
        BinaryPrimitives.ReadUInt64LittleEndian(src[16..]),
        BinaryPrimitives.ReadUInt64LittleEndian(src[24..]),
        BinaryPrimitives.ReadUInt32LittleEndian(src[32..]),
        BinaryPrimitives.ReadSingleLittleEndian(src[36..]),
        BinaryPrimitives.ReadUInt16LittleEndian(src[40..]),
        src[42],
        src[43],
        src[44],
        src[45],
        src[46],
        src[47],
        src[48],
        src[49],
        src[50],
        src[51],
        BinaryPrimitives.ReadUInt32LittleEndian(src[52..]));

    public static string SidecarPath(string dataFilePath) => dataFilePath + ".prov";

    public static void WriteAll(string provPath, ReadOnlySpan<ProvenanceRecord> records)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(provPath))!);
        string tmp = provPath + ".tmp";
        using (var stream = new BufferedStream(File.Create(tmp), 1 << 20))
        {
            Span<byte> buf = stackalloc byte[Bytes];
            foreach (ProvenanceRecord r in records)
            {
                r.Write(buf);
                stream.Write(buf);
            }
        }

        File.Move(tmp, provPath, overwrite: true);
    }

    public static ProvenanceRecord[] ReadAll(string provPath)
    {
        if (!File.Exists(provPath))
        {
            throw new FileNotFoundException($"Missing provenance sidecar: {provPath}", provPath);
        }

        byte[] bytes = File.ReadAllBytes(provPath);
        if (bytes.Length % Bytes != 0)
        {
            throw new InvalidDataException($"Truncated provenance sidecar {provPath}: {bytes.Length} bytes is not a multiple of {Bytes}.");
        }

        int count = bytes.Length / Bytes;
        var records = new ProvenanceRecord[count];
        for (int i = 0; i < count; i++)
        {
            records[i] = Read(bytes.AsSpan(i * Bytes, Bytes));
        }

        return records;
    }

    public static long CountRecords(string provPath)
    {
        if (!File.Exists(provPath))
        {
            return -1;
        }

        long len = new FileInfo(provPath).Length;
        if (len % Bytes != 0)
        {
            throw new InvalidDataException($"Truncated provenance sidecar {provPath}: {len} bytes is not a multiple of {Bytes}.");
        }

        return len / Bytes;
    }
}

/// <summary>Deterministic SplitMix64 PRNG (never process-randomized).</summary>
internal struct SplitMix64Rng
{
    private ulong _state;

    public SplitMix64Rng(ulong seed) => _state = seed;

    public ulong NextUInt64()
    {
        ulong z = _state += 0x9E37_79B9_7F4A_7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58_476D_1CE4_E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D0_49BB_1331_11EBUL;
        return z ^ (z >> 31);
    }

    public double NextDouble() => (NextUInt64() >> 11) * (1.0 / (1UL << 53));

    public int Next(int maxExclusive)
    {
        if (maxExclusive <= 1)
        {
            return 0;
        }

        ulong bound = (ulong)maxExclusive;
        ulong threshold = (0UL - bound) % bound;
        while (true)
        {
            ulong r = NextUInt64();
            if (r >= threshold)
            {
                return (int)(r % bound);
            }
        }
    }
}

internal sealed record FamilyManifestEntry(
    ulong FamHash,
    BoardKey Key,
    Split V6Split,
    FamilyRole Role,
    string D3Line);

/// <summary>Loaded master partition over all 67,245 ply-8 side-relative D4 canonical families.</summary>
internal sealed class FamilyPartitionManifest
{
    public const int ExpectedTotalPly8Families = 67_245;

    private readonly Dictionary<BoardKey, FamilyManifestEntry> _entries;

    private FamilyPartitionManifest(Dictionary<BoardKey, FamilyManifestEntry> entries, string sha256Hex, string path)
    {
        _entries = entries;
        Sha256Hex = sha256Hex;
        SourcePath = path;
    }

    public string Sha256Hex { get; }
    public string SourcePath { get; }
    public int Count => _entries.Count;
    public IEnumerable<FamilyManifestEntry> Entries => _entries.Values;

    public bool TryGetEntry(BoardKey key, out FamilyManifestEntry entry) => _entries.TryGetValue(key, out entry!);

    public FamilyRole RoleOf(BoardKey key) =>
        _entries.TryGetValue(key, out FamilyManifestEntry? entry)
            ? entry.Role
            : throw new InvalidDataException($"BoardKey ({key.MinOwn:x16}, {key.MinOpp:x16}) not found in family manifest {SourcePath}.");

    public static bool IsMpcRole(FamilyRole role) =>
        role is FamilyRole.MpcExposed or FamilyRole.MpcSp05Confirm or FamilyRole.MpcSp06Confirm or FamilyRole.Mpc05bConfirm;

    public static bool IsReserveRole(FamilyRole role) =>
        role is >= FamilyRole.ResSp05Pilot and <= FamilyRole.Res05bQuality;

    public static FamilyPartitionManifest Load(string path, bool requireComplete = true)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Family partition manifest not found: {path}", path);
        }

        string sha = Provenance.FileSha256(path);
        var map = new Dictionary<BoardKey, FamilyManifestEntry>(ExpectedTotalPly8Families);
        int lineNo = 0;
        foreach (string raw in File.ReadLines(path))
        {
            lineNo++;
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith("fam_hash", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string[] parts = line.Split('\t');
            if (parts.Length < 5)
            {
                throw new InvalidDataException($"Invalid family manifest line {lineNo} in {path}: expected >= 5 tab columns.");
            }

            ulong famHash = ulong.Parse(parts[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            ulong minOwn = ulong.Parse(parts[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            ulong minOpp = ulong.Parse(parts[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            Split v6Split = Enum.Parse<Split>(parts[3], ignoreCase: true);
            FamilyRole role = ParseRole(parts[4]);
            string d3Line = parts.Length >= 6 ? parts[5] : "";

            var key = new BoardKey(minOwn, minOpp);
            if (key.FamilyHash != famHash)
            {
                throw new InvalidDataException($"Family hash mismatch on line {lineNo} in {path}: expected {key.FamilyHash:x16}, got {famHash:x16}.");
            }

            if (!map.TryAdd(key, new FamilyManifestEntry(famHash, key, v6Split, role, d3Line)))
            {
                throw new InvalidDataException($"Duplicate ply-8 BoardKey ({minOwn:x16}, {minOpp:x16}) on line {lineNo} in {path}.");
            }
        }

        if (requireComplete && map.Count != ExpectedTotalPly8Families)
        {
            throw new InvalidDataException($"Family manifest {path} has {map.Count:N0} entries, expected {ExpectedTotalPly8Families:N0}.");
        }

        return new FamilyPartitionManifest(map, sha, path);
    }

    public static FamilyRole ParseRole(string text) => text.Trim().ToUpperInvariant() switch
    {
        "TRAIN_CORE" or "TRAINCORE" => FamilyRole.TrainCore,
        "TRAIN_EXCL_BOOK" or "TRAINEXCLBOOK" => FamilyRole.TrainExclBook,
        "RES_SP05_PILOT" or "RESSP05PILOT" => FamilyRole.ResSp05Pilot,
        "RES_SP05_PRIMARY" or "RESSP05PRIMARY" => FamilyRole.ResSp05Primary,
        "RES_SP05_CHECK" or "RESSP05CHECK" => FamilyRole.ResSp05Check,
        "RES_SP05_QUALITY" or "RESSP05QUALITY" => FamilyRole.ResSp05Quality,
        "RES_SP06_PILOT" or "RESSP06PILOT" => FamilyRole.ResSp06Pilot,
        "RES_SP06_PRIMARY" or "RESSP06PRIMARY" => FamilyRole.ResSp06Primary,
        "RES_SP06_CHECK" or "RESSP06CHECK" => FamilyRole.ResSp06Check,
        "RES_SP06_QUALITY" or "RESSP06QUALITY" => FamilyRole.ResSp06Quality,
        "RES_05B_PILOT" or "RES05BPILOT" => FamilyRole.Res05bPilot,
        "RES_05B_PRIMARY" or "RES05BPRIMARY" => FamilyRole.Res05bPrimary,
        "RES_05B_CHECK" or "RES05BCHECK" => FamilyRole.Res05bCheck,
        "RES_05B_QUALITY" or "RES05BQUALITY" => FamilyRole.Res05bQuality,
        "VAL_EARLY_STOP" or "VALEARLYSTOP" => FamilyRole.ValEarlyStop,
        "VAL_DEV_EXACT" or "VALDEVEXACT" => FamilyRole.ValDevExact,
        "VAL_DEV_PLAY" or "VALDEVPLAY" => FamilyRole.ValDevPlay,
        "VAL_EXCL_BOOK" or "VALEXCLBOOK" => FamilyRole.ValExclBook,
        "TEST_SEALED" or "TESTSEALED" => FamilyRole.TestSealed,
        "MPC_EXPOSED" or "MPCEXPOSED" => FamilyRole.MpcExposed,
        "MPC_SP05_CONFIRM" or "MPCSP05CONFIRM" => FamilyRole.MpcSp05Confirm,
        "MPC_SP06_CONFIRM" or "MPCSP06CONFIRM" => FamilyRole.MpcSp06Confirm,
        "MPC_05B_CONFIRM" or "MPC05BCONFIRM" => FamilyRole.Mpc05bConfirm,
        _ => throw new ArgumentException($"Unknown FamilyRole '{text}'."),
    };

    public static string FormatRole(FamilyRole role) => role switch
    {
        FamilyRole.TrainCore => "TRAIN_CORE",
        FamilyRole.TrainExclBook => "TRAIN_EXCL_BOOK",
        FamilyRole.ResSp05Pilot => "RES_SP05_PILOT",
        FamilyRole.ResSp05Primary => "RES_SP05_PRIMARY",
        FamilyRole.ResSp05Check => "RES_SP05_CHECK",
        FamilyRole.ResSp05Quality => "RES_SP05_QUALITY",
        FamilyRole.ResSp06Pilot => "RES_SP06_PILOT",
        FamilyRole.ResSp06Primary => "RES_SP06_PRIMARY",
        FamilyRole.ResSp06Check => "RES_SP06_CHECK",
        FamilyRole.ResSp06Quality => "RES_SP06_QUALITY",
        FamilyRole.Res05bPilot => "RES_05B_PILOT",
        FamilyRole.Res05bPrimary => "RES_05B_PRIMARY",
        FamilyRole.Res05bCheck => "RES_05B_CHECK",
        FamilyRole.Res05bQuality => "RES_05B_QUALITY",
        FamilyRole.ValEarlyStop => "VAL_EARLY_STOP",
        FamilyRole.ValDevExact => "VAL_DEV_EXACT",
        FamilyRole.ValDevPlay => "VAL_DEV_PLAY",
        FamilyRole.ValExclBook => "VAL_EXCL_BOOK",
        FamilyRole.TestSealed => "TEST_SEALED",
        FamilyRole.MpcExposed => "MPC_EXPOSED",
        FamilyRole.MpcSp05Confirm => "MPC_SP05_CONFIRM",
        FamilyRole.MpcSp06Confirm => "MPC_SP06_CONFIRM",
        FamilyRole.Mpc05bConfirm => "MPC_05B_CONFIRM",
        _ => throw new ArgumentOutOfRangeException(nameof(role)),
    };
}

internal static class Provenance
{
    public const int FamilyPly = 8;

    public static string FileSha256(string path)
    {
        using FileStream fs = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(fs));
    }

    public static ulong ComputeConfigHash(string text)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return BinaryPrimitives.ReadUInt64LittleEndian(hash);
    }

    /// <summary>
    /// Replays a move transcript (e.g. <c>d3c5...</c>) and captures the canonical ply-8 family key immediately after
    /// placement 8 in next-player perspective (before checking/swapping for a forced pass), matching ConvertCommand.
    /// </summary>
    public static bool TryCapturePly8Family(string moves, out BoardKey famKey, out Board endBoard, out Player endPlayer)
    {
        famKey = default;
        endBoard = Board.Initial;
        endPlayer = Player.Black;
        if (moves.Length < 2 || moves.Length % 2 != 0)
        {
            return false;
        }

        Board board = Board.Initial;
        Player toMove = Player.Black;
        bool captured = false;
        int totalPlies = moves.Length / 2;
        for (int ply = 0; ply < totalPlies; ply++)
        {
            if (!board.HasLegalMove(toMove))
            {
                toMove = toMove.Opponent();
            }

            if (!Square.TryParse(moves.Substring(2 * ply, 2).ToLowerInvariant(), out Square? sq) || !board.IsLegal(toMove, sq.Value))
            {
                return false;
            }

            board = board.Play(toMove, sq.Value);
            toMove = toMove.Opponent();
            if (!captured && (ply + 1 >= FamilyPly || ply + 1 == totalPlies))
            {
                famKey = BoardKey.Of(board.Discs(toMove), board.Discs(toMove.Opponent()));
                captured = true;
            }
        }

        if (!board.HasLegalMove(toMove) && board.HasLegalMove(toMove.Opponent()))
        {
            toMove = toMove.Opponent();
        }

        endBoard = board;
        endPlayer = toMove;
        return captured;
    }

    /// <summary>Loads canonical board keys from start-line files (and their 1-ply children) for explicit board-level exclusion.</summary>
    public static HashSet<BoardKey> LoadExcludedBoardKeys(IEnumerable<string> paths)
    {
        var set = new HashSet<BoardKey>();
        foreach (string path in paths)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                continue;
            }

            if (!File.Exists(path))
            {
                throw new FileNotFoundException($"Excluded boards/starts file not found: {path}", path);
            }

            foreach (string raw in File.ReadLines(path))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith('#'))
                {
                    continue;
                }

                string firstToken = line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
                if (TryCapturePly8Family(firstToken, out _, out Board board, out Player player))
                {
                    ulong own = board.Discs(player);
                    ulong opp = board.Discs(player.Opponent());
                    set.Add(BoardKey.Of(own, opp));
                    ulong legal = Bitboards.LegalMoves(own, opp);
                    ulong m = legal;
                    while (m != 0)
                    {
                        int sq = BitOperations.TrailingZeroCount(m);
                        m &= m - 1;
                        ulong fl = Bitboards.Flips(own, opp, sq);
                        set.Add(BoardKey.Of(opp ^ fl, own ^ fl ^ (1UL << sq)));
                    }
                }
            }
        }

        return set;
    }
}
