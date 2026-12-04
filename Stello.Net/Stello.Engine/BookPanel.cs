using System.Numerics;

namespace Stello.Engine;

/// <summary>
/// Generates independent, symmetry-deduplicated shallow opening panels and family-disjoint dev/eval splits
/// (Phase 7 Item 3B / Gate P7, <c>Stello.BookTool make-panel</c>).
/// </summary>
internal static class BookPanel
{
    public const int MaxSupportedPly = 10;

    /// <summary>
    /// Enumerates every canonical position reachable in <paramref name="ply"/> legal plies from the start position
    /// (counting <c>d3</c> as ply 1), optionally sampling <paramref name="maxStarts"/> deterministically.
    /// </summary>
    public static List<string> Generate(int ply, int? maxStarts = null, int seed = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(ply, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(ply, MaxSupportedPly);
        if (maxStarts is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxStarts), "maxStarts must be positive.");
        }

        var level = new Dictionary<BookKey, (string Line, Board Board, Player Player)>
        {
            [OpeningBook.Canonical(OpeningBook.RootBoard, OpeningBook.RootPlayer).Key] =
                ("d3", OpeningBook.RootBoard, OpeningBook.RootPlayer),
        };

        for (int currentPly = 1; currentPly < ply; currentPly++)
        {
            var next = new Dictionary<BookKey, (string Line, Board Board, Player Player)>();
            foreach ((string line, Board board, Player player) in level.Values.OrderBy(v => v.Line, StringComparer.Ordinal))
            {
                ulong legal = board.LegalMoves(player);
                if (legal == 0)
                {
                    if (!board.HasLegalMove(player.Opponent()))
                    {
                        continue;
                    }

                    (Board child, Player opp) = OpeningBook.Play(board, player, Move.Pass);
                    AddUnique(next, line + "--", child, opp);
                    continue;
                }

                foreach (Square sq in Square.InMask(legal))
                {
                    var move = new Move(sq);
                    (Board child, Player opp) = OpeningBook.Play(board, player, move);
                    AddUnique(next, line + sq, child, opp);
                }
            }

            level = next;
        }

        List<string> lines = level.Values.Select(v => v.Line).OrderBy(l => l, StringComparer.Ordinal).ToList();
        if (maxStarts is { } limit && limit < lines.Count)
        {
            var random = new Random(seed);
            for (int i = lines.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (lines[i], lines[j]) = (lines[j], lines[i]);
            }

            lines = lines.Take(limit).OrderBy(l => l, StringComparer.Ordinal).ToList();
        }

        return lines;
    }

    /// <summary>
    /// Partitions <paramref name="starts"/> into two disjoint lists with zero overlapping canonical opening families
    /// at <paramref name="familyPly"/>.
    /// </summary>
    public static (List<string> Dev, List<string> Eval) SplitByFamily(IReadOnlyList<string> starts, int familyPly = 3)
    {
        ArgumentNullException.ThrowIfNull(starts);
        ArgumentOutOfRangeException.ThrowIfLessThan(familyPly, 1);

        var groups = new Dictionary<BookKey, List<string>>();
        foreach (string line in starts)
        {
            BookKey familyKey = FamilyKey(line, familyPly);
            if (!groups.TryGetValue(familyKey, out List<string>? bucket))
            {
                bucket = [];
                groups.Add(familyKey, bucket);
            }

            bucket.Add(line);
        }

        List<List<string>> orderedFamilies = groups.Values
            .Select(g => g.OrderBy(s => s, StringComparer.Ordinal).ToList())
            .OrderBy(g => g[0], StringComparer.Ordinal)
            .ToList();

        var dev = new List<string>();
        var eval = new List<string>();
        for (int i = 0; i < orderedFamilies.Count; i++)
        {
            (i % 2 == 0 ? dev : eval).AddRange(orderedFamilies[i]);
        }

        return (dev, eval);
    }

    private static BookKey FamilyKey(string line, int familyPly)
    {
        int prefixPlies = Math.Min(familyPly, line.Length / 2);
        Board board = Board.Initial;
        Player player = Player.Black;
        for (int i = 0; i < prefixPlies; i++)
        {
            string token = line.Substring(2 * i, 2);
            Move move = token == "--" ? Move.Pass : new Move(Square.Parse(token));
            (board, player) = OpeningBook.Play(board, player, move);
        }

        return OpeningBook.Canonical(board, player).Key;
    }

    private static void AddUnique(
        Dictionary<BookKey, (string Line, Board Board, Player Player)> next,
        string candidateLine,
        Board child,
        Player opponent)
    {
        if (child.IsGameOver)
        {
            return;
        }

        BookKey key = OpeningBook.Canonical(child, opponent).Key;
        if (!next.TryGetValue(key, out (string Line, Board Board, Player Player) existing)
            || string.CompareOrdinal(candidateLine, existing.Line) < 0)
        {
            next[key] = (candidateLine, child, opponent);
        }
    }
}
