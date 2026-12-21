using System.Buffers.Binary;
using System.Numerics;

namespace Stello.Trainer;

/// <summary>One training position: the discs of the side to move and of the opponent, and the final score.</summary>
/// <param name="Score">The disc difference at the end of the game for the side to move (empty squares to the winner).</param>
internal readonly record struct Sample(ulong Own, ulong Opponent, sbyte Score)
{
    public const int Bytes = 17;

    public int Discs => BitOperations.PopCount(Own | Opponent);

    public void Write(Span<byte> destination)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(destination, Own);
        BinaryPrimitives.WriteUInt64LittleEndian(destination[8..], Opponent);
        destination[16] = (byte)Score;
    }

    public static Sample Read(ReadOnlySpan<byte> source) => new(
        BinaryPrimitives.ReadUInt64LittleEndian(source),
        BinaryPrimitives.ReadUInt64LittleEndian(source[8..]),
        (sbyte)source[16]);
}

/// <summary>Which part of the data a game belongs to.</summary>
internal enum Split
{
    Train,
    Validation,
    Test,
    Mpc,
}

/// <summary>
/// The converted training data: one file of <see cref="Sample"/>s per split and number of discs, such as
/// <c>train-d20.bin</c>. It is made from Egaroucid's training data and must not be redistributed or committed.
/// </summary>
internal static class TrainingData
{
    public const int MinDiscs = 4;
    public const int MaxDiscs = 64;

    public static string DefaultFolder() => Path.Combine(TrainerProgram.RepositoryFolder(), "Training data", "stello-bin");

    public static string FileName(Split split, int discs) => $"{split.ToString().ToLowerInvariant()}-d{discs:00}.bin";

    public static long Count(string folder, Split split, int discs)
    {
        var file = new FileInfo(Path.Combine(folder, FileName(split, discs)));
        return file.Exists ? file.Length / Sample.Bytes : 0;
    }

    /// <summary>
    /// The samples of one split and number of discs. With <paramref name="max"/>, an evenly spread subset (every k-th
    /// sample), because the files are in the order of the source files.
    /// </summary>
    public static Sample[] Load(string folder, Split split, int discs, long max = long.MaxValue)
    {
        string path = Path.Combine(folder, FileName(split, discs));
        if (!File.Exists(path))
        {
            return [];
        }

        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length % Sample.Bytes != 0)
        {
            throw new InvalidDataException($"Truncated training data file {path}: {bytes.Length} bytes is not a multiple of {Sample.Bytes}.");
        }

        long count = bytes.Length / Sample.Bytes;
        long take = Math.Min(count, max);
        var samples = new Sample[take];
        for (long i = 0; i < take; i++)
        {
            long source = take == count ? i : i * count / take;
            samples[i] = Sample.Read(bytes.AsSpan((int)(source * Sample.Bytes), Sample.Bytes));
        }

        return samples;
    }

    /// <summary>A deterministic hash of a few numbers, for splitting and sampling (SplitMix64 steps).</summary>
    public static ulong Hash(ulong a, ulong b = 0, ulong c = 0)
    {
        ulong x = Mix(a ^ 0x9E37_79B9_7F4A_7C15UL);
        x = Mix(x ^ b);
        return Mix(x ^ c);
    }

    /// <summary>The split of a game: 2 % validation, 2 % test, the rest training (legacy split).</summary>
    public static Split SplitOf(ulong gameHash) => (gameHash % 50) switch
    {
        0 => Split.Validation,
        1 => Split.Test,
        _ => Split.Train,
    };

    /// <summary>
    /// Stage 0 disjoint split (Phase 6): 2 % validation, 2 % untouched decision/eval test, 2 % MPC calibration,
    /// and 94 % training, keyed by symmetry-invariant opening family hash.
    /// </summary>
    public static Split SplitOfV6(ulong familyHash) => (familyHash % 100) switch
    {
        < 2 => Split.Validation,
        < 4 => Split.Test,
        < 6 => Split.Mpc,
        _ => Split.Train,
    };

    public static ulong FlipVertical(ulong b) => BinaryPrimitives.ReverseEndianness(b);

    public static ulong FlipHorizontal(ulong b)
    {
        b = ((b >> 1) & 0x5555_5555_5555_5555UL) | ((b & 0x5555_5555_5555_5555UL) << 1);
        b = ((b >> 2) & 0x3333_3333_3333_3333UL) | ((b & 0x3333_3333_3333_3333UL) << 2);
        return ((b >> 4) & 0x0F0F_0F0F_0F0F_0F0FUL) | ((b & 0x0F0F_0F0F_0F0F_0F0FUL) << 4);
    }

    public static ulong Transpose(ulong b)
    {
        ulong t = (b ^ (b >> 7)) & 0x00AA_00AA_00AA_00AAUL;
        b ^= t ^ (t << 7);
        t = (b ^ (b >> 14)) & 0x0000_CCCC_0000_CCCCUL;
        b ^= t ^ (t << 14);
        t = (b ^ (b >> 28)) & 0x0000_0000_F0F0_F0F0UL;
        return b ^ t ^ (t << 28);
    }

    /// <summary>Lexicographically minimum (own, opp) across all 8 dihedral (D4) board symmetries.</summary>
    public static (ulong Own, ulong Opponent) CanonicalBoard(ulong own, ulong opponent)
    {
        ulong minOwn = own;
        ulong minOpp = opponent;

        void Consider(ulong o, ulong p)
        {
            if (o < minOwn || (o == minOwn && p < minOpp))
            {
                minOwn = o;
                minOpp = p;
            }
        }

        ulong fhOwn = FlipHorizontal(own), fhOpp = FlipHorizontal(opponent);
        Consider(fhOwn, fhOpp);
        Consider(FlipVertical(own), FlipVertical(opponent));
        Consider(FlipVertical(fhOwn), FlipVertical(fhOpp));

        ulong tOwn = Transpose(own), tOpp = Transpose(opponent);
        Consider(tOwn, tOpp);
        ulong tfhOwn = FlipHorizontal(tOwn), tfhOpp = FlipHorizontal(tOpp);
        Consider(tfhOwn, tfhOpp);
        Consider(FlipVertical(tOwn), FlipVertical(tOpp));
        Consider(FlipVertical(tfhOwn), FlipVertical(tfhOpp));

        return (minOwn, minOpp);
    }

    /// <summary>Symmetry-invariant hash of a position across all 8 D4 symmetries.</summary>
    public static ulong CanonicalBoardHash(ulong own, ulong opponent)
    {
        (ulong minOwn, ulong minOpp) = CanonicalBoard(own, opponent);
        return Hash(minOwn, minOpp);
    }

    private static ulong Mix(ulong x)
    {
        x += 0x9E37_79B9_7F4A_7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58_476D_1CE4_E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D0_49BB_1331_11EBUL;
        return x ^ (x >> 31);
    }
}
