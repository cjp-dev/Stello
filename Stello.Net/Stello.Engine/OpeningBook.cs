using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Stello.Engine;

/// <summary>A book move and its value from the book.</summary>
public readonly record struct BookMove(Square Square, int Value);

/// <summary>
/// The opening book: the book moves and their values for every book position. A position is stored once,
/// whatever move order and whichever of Black's four (symmetric) first moves led to it.
/// </summary>
/// <remarks>
/// A position is keyed by its canonical form: of the four symmetries that keep the start position, the one that
/// gives the smallest bitboards. Its moves are stored in that frame. All lines start after Black's first move,
/// written as d3. Files: <see cref="BookBinaryFormat"/> for the apps, <see cref="BookTextFormat"/> for the master
/// book in git, and the C++ "OPENING" file, which is only read (<see cref="LegacyBookFormat"/>).
/// </remarks>
public sealed class OpeningBook
{
    /// <summary>
    /// Bumped by hand when a change to the evaluation or the search changes the values it finds. Versions 3 and 4 are
    /// Stello 2.0, whose heuristic values are in 1/100 disc: 3 the first 2.0 release, 4 with the phase 5 search
    /// (docs chapters 22 and 23). Version 5 is Stello 5.0 (C++ search, egaroucid16 + mobility evaluation).
    /// Version 6 is Stello 6.0 (Phase 2–5 speed/search/endgame + Tier 2 stello16 + 2D mobility evaluation).
    /// Version 7 is Stello 7.0 (Phase 1–5 engine speed, search, linear P5.1 evaluation, SP04, and format v3 deviations).
    /// </summary>
    internal const int EngineVersion = 7;

    internal const Player RootPlayer = Player.White;

    private static readonly Square[] FirstMoves = [Square.Parse("d3"), Square.Parse("c4"), Square.Parse("f5"), Square.Parse("e6")];

    private readonly Dictionary<BookKey, List<BookEntry>> _positions = [];
    private readonly Dictionary<BookKey, BookDeviation> _deviations = [];

    private OpeningBook()
    {
    }

    // The symmetries that keep the start position (C++: convop). Each one is its own inverse.
    internal enum Symmetry
    {
        Identity,
        MainDiagonal,
        AntiDiagonal,
        HalfTurn,
    }

    /// <summary>The position after d3, where every line of the book starts.</summary>
    internal static Board RootBoard { get; } = Board.Initial.Play(Player.Black, Square.Parse("d3"));

    /// <summary>The number of book moves.</summary>
    public int NodeCount => _positions.Values.Sum(replies => replies.Count);

    /// <summary>The number of positions with book moves.</summary>
    public int PositionCount => _positions.Count;

    /// <summary>The number of positions with a recorded best unbooked move (deviation).</summary>
    internal int DeviationCount => _deviations.Count;

    /// <summary>A book without any lines, to be filled by book learning.</summary>
    public static OpeningBook CreateEmpty() => new();

    /// <summary>Reads a book in the binary or the text format, or the C++ "OPENING" file.</summary>
    /// <exception cref="InvalidDataException">The data is not a valid opening book.</exception>
    public static OpeningBook Load(Stream stream)
    {
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        byte[] data = buffer.ToArray();

        if (BookBinaryFormat.IsBinary(data))
        {
            return BookBinaryFormat.Read(data);
        }

        return BookTextFormat.IsText(data)
            ? BookTextFormat.Read(new StringReader(Encoding.UTF8.GetString(data)))
            : LegacyBookFormat.Read(data);
    }

    /// <inheritdoc cref="Load(Stream)"/>
    public static OpeningBook Load(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Load(stream);
    }

    /// <summary>Writes the book in the binary format.</summary>
    public void Save(Stream stream) => BookBinaryFormat.Write(this, stream);

    /// <inheritdoc cref="Save(Stream)"/>
    public void Save(string path)
    {
        using FileStream stream = File.Create(path);
        Save(stream);
    }

    /// <summary>
    /// Finds a book move for <paramref name="player"/> (C++: getlib). Black's first move is chosen at random;
    /// later the first move in book order is used.
    /// </summary>
    public bool TryGetMove(Board board, Player player, Random random, out BookMove move)
    {
        ArgumentNullException.ThrowIfNull(random);

        if (board == Board.Initial && player == Player.Black)
        {
            move = new BookMove(FirstMoves[random.Next(FirstMoves.Length)], 0);
            return true;
        }

        if (TryGetReplies(board, player, out List<BookEntry>? replies, out Symmetry symmetry))
        {
            foreach (BookEntry reply in replies)
            {
                if (reply.Move.Square is { } square)
                {
                    move = new BookMove(Transform(square, symmetry), reply.Value);
                    return true;
                }
            }
        }

        move = default;
        return false;
    }

    /// <summary>The book moves in the position, and the symmetry between the board and the book's frame.</summary>
    internal bool TryGetReplies(Board board, Player player, [NotNullWhen(true)] out List<BookEntry>? replies, out Symmetry symmetry)
    {
        (BookKey key, symmetry) = Canonical(board, player);
        return _positions.TryGetValue(key, out replies);
    }

    internal bool Contains(Board board, Player player) => _positions.ContainsKey(Canonical(board, player).Key);

    internal bool Contains(BookKey key) => _positions.ContainsKey(key);

    internal bool TryGetReplies(BookKey key, [NotNullWhen(true)] out List<BookEntry>? replies) =>
        _positions.TryGetValue(key, out replies);

    internal List<BookEntry> GetOrAddReplies(Board board, Player player, out Symmetry symmetry)
    {
        (BookKey key, symmetry) = Canonical(board, player);
        if (!_positions.TryGetValue(key, out List<BookEntry>? replies))
        {
            replies = [];
            _positions.Add(key, replies);
        }

        return replies;
    }

    internal bool TryGetDeviation(BookKey key, out BookDeviation deviation) =>
        _deviations.TryGetValue(key, out deviation);

    internal bool TryGetDeviation(Board board, Player player, out BookDeviation deviation, out Symmetry symmetry)
    {
        (BookKey key, symmetry) = Canonical(board, player);
        return _deviations.TryGetValue(key, out deviation);
    }

    internal void SetDeviation(BookKey key, BookDeviation deviation)
    {
        if (!_positions.TryGetValue(key, out List<BookEntry>? replies))
        {
            throw new InvalidOperationException("Cannot set a deviation on a position that is not in the book.");
        }

        if (!BookEntry.IsSearchOrigin(deviation.Origin))
        {
            throw new InvalidOperationException("A deviation must have a searched origin (Heuristic, WinLossDraw, or Exact).");
        }

        if (replies.Exists(e => e.Move == new Move(deviation.Move)))
        {
            throw new InvalidOperationException("A deviation move cannot already be a book move.");
        }

        _deviations[key] = deviation;
    }

    internal void SetDeviation(Board board, Player player, Square move, short value, BookOrigin origin, BookEffort effort)
    {
        (BookKey key, Symmetry symmetry) = Canonical(board, player);
        SetDeviation(key, new BookDeviation(Transform(move, symmetry), value, origin, effort));
    }

    internal void ClearDeviation(BookKey key) => _deviations.Remove(key);

    internal void ClearDeviation(Board board, Player player) => _deviations.Remove(Canonical(board, player).Key);

    /// <summary>
    /// Drops a position's deviation only when its own move becomes a book move; adding any other move keeps it valid.
    /// </summary>
    internal void InvalidateDeviationIfBooked(BookKey key, Move canonicalMove)
    {
        if (_deviations.TryGetValue(key, out BookDeviation dev) && new Move(dev.Move) == canonicalMove)
        {
            _deviations.Remove(key);
        }
    }

    internal bool AddReply(BookKey key, BookEntry entry)
    {
        if (!_positions.TryGetValue(key, out List<BookEntry>? replies))
        {
            throw new InvalidOperationException("Cannot add a reply to a position that is not in the book.");
        }

        if (replies.Exists(e => e.Move == entry.Move))
        {
            return false;
        }

        replies.Add(entry);
        InvalidateDeviationIfBooked(key, entry.Move);
        return true;
    }

    internal bool AddReply(Board board, Player player, BookEntry entry) =>
        AddReply(Canonical(board, player).Key, entry);

    internal bool HasCurrentDeviation(BookKey key, Board board, Player player, Symmetry symmetry)
    {
        if (!_positions.TryGetValue(key, out List<BookEntry>? replies))
        {
            return false;
        }

        ulong inBook = 0;
        foreach (BookEntry entry in replies)
        {
            if (Transform(entry.Move, symmetry).Square is { } sq)
            {
                inBook |= sq.Bit;
            }
        }

        ulong unbooked = board.LegalMoves(player) & ~inBook;
        if (unbooked == 0)
        {
            return true;
        }

        if (!_deviations.TryGetValue(key, out BookDeviation dev))
        {
            return false;
        }

        Square realSquare = Transform(dev.Move, symmetry);
        return BookEntry.IsSearchOrigin(dev.Origin)
            && dev.Effort.EngineVersion == EngineVersion
            && !BookTrimmer.IsUnsupportedProof(dev.Origin, dev.Effort, board.EmptyCount - 1)
            && (unbooked & realSquare.Bit) != 0;
    }

    /// <summary>Maps a move between the board and the book's frame (both ways, as every symmetry is its own inverse).</summary>
    internal static Move Transform(Move move, Symmetry symmetry) =>
        move.Square is { } square ? new Move(Transform(square, symmetry)) : move;

    internal static (Board Board, Player Player) Play(Board board, Player player, Move move) =>
        move.Square is { } square ? (board.Play(player, square), player.Opponent()) : (board, player.Opponent());

    /// <summary>A legal square, or a pass when the player has no move but the opponent has.</summary>
    internal static bool IsLegal(Board board, Player player, Move move) =>
        move.Square is { } square
            ? board.IsLegal(player, square)
            : !board.HasLegalMove(player) && board.HasLegalMove(player.Opponent());

    internal static (BookKey Key, Symmetry Symmetry) Canonical(Board board, Player player)
    {
        Board best = board;
        Symmetry bestSymmetry = Symmetry.Identity;
        for (Symmetry symmetry = Symmetry.MainDiagonal; symmetry <= Symmetry.HalfTurn; symmetry++)
        {
            Board transformed = Transform(board, symmetry);
            if (transformed.Black < best.Black || (transformed.Black == best.Black && transformed.White < best.White))
            {
                best = transformed;
                bestSymmetry = symmetry;
            }
        }

        return (new BookKey(best.Black, best.White, player), bestSymmetry);
    }

    internal static Square Transform(Square square, Symmetry symmetry) => symmetry switch
    {
        Symmetry.MainDiagonal => Square.At(square.Row, square.Column),
        Symmetry.AntiDiagonal => Square.At(7 - square.Row, 7 - square.Column),
        Symmetry.HalfTurn => Square.At(7 - square.Column, 7 - square.Row),
        _ => square,
    };

    internal static Board Transform(Board board, Symmetry symmetry) => symmetry == Symmetry.Identity
        ? board
        : new Board(Transform(board.Black, symmetry), Transform(board.White, symmetry));

    private static ulong Transform(ulong bits, Symmetry symmetry)
    {
        ulong result = 0;
        foreach (Square square in Square.InMask(bits))
        {
            result |= Transform(square, symmetry).Bit;
        }

        return result;
    }
}

/// <summary>A position in its canonical form (see <see cref="OpeningBook"/>).</summary>
internal readonly record struct BookKey(ulong Black, ulong White, Player ToMove);
