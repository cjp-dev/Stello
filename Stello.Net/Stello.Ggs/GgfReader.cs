using System.Globalization;
using System.Text.RegularExpressions;
using Stello.Engine;

namespace Stello.Ggs;

/// <summary>
/// Reads games in GGF (see <see cref="GgfWriter"/>): Stello's own files, and what GGS's archive sends, where a synchro match is
/// <c>2 (;…;)(;…;)</c>.
/// </summary>
public static partial class GgfReader
{
    /// <summary>The games in the text; none if there is no GGF in it.</summary>
    /// <exception cref="FormatException">A game that can't be shown: another board, or something that isn't right.</exception>
    public static IReadOnlyList<ReplayGame> Read(string text) =>
        [.. GameRegex().Matches(text).Select(m => ReadGame(m.Groups[1].Value))];

    private static ReplayGame ReadGame(string text)
    {
        var values = new Dictionary<string, string>();
        var moves = new List<ReplayMove>();
        foreach (Match m in PropertyRegex().Matches(text))
        {
            (string name, string value) = (m.Groups[1].Value, m.Groups[2].Value.Trim());
            if (name is "B" or "W")
            {
                if (!GgsMove.TryParse(value, out GgsMove move))
                {
                    throw new FormatException($"Move {moves.Count + 1}, '{value}', can't be read.");
                }

                moves.Add(new ReplayMove(name == "B" ? Player.Black : Player.White, move.Move, move.Eval, move.Seconds));
            }
            else
            {
                values.TryAdd(name, value);
            }
        }

        if (values.GetValueOrDefault("GM") is { } game && !game.Equals("Othello", StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException($"This is a game of {game}.");
        }

        (Board board, Player toMove) = ReadBoard(values.GetValueOrDefault("BO"));
        GgsClock? both = Clock("TI"), black = Clock("TB") ?? both, white = Clock("TW") ?? both;
        string[] result = (values.GetValueOrDefault("RE") ?? "?").Split(':');
        double? blackResult = Number(result[0]);
        return new ReplayGame(PlayerOf("PB", "RB"), PlayerOf("PW", "RW"), values.GetValueOrDefault("TY") ?? "8", board, toMove, ReplayGame.WithClocks(moves, black, white))
        {
            Place = values.GetValueOrDefault("PC") ?? "",
            Date = values.GetValueOrDefault("DT") ?? "",
            Komi = Number(values.GetValueOrDefault("KM")),
            BlackClock = black,
            WhiteClock = white,
            BlackResult = blackResult,
            Ending = result.ElementAtOrDefault(1) switch
            {
                "r" => GgsEnding.Resigned,
                "s" => GgsEnding.Agreed,
                "t" => GgsEnding.OutOfTime,
                _ => GgsEnding.Unknown,
            },
        };

        GgsClock? Clock(string name) => GgsClock.TryParse(values.GetValueOrDefault(name), out GgsClock clock) ? clock : null;

        GgsPlayer PlayerOf(string name, string rating) =>
            new(values.GetValueOrDefault(name) is { Length: > 0 } login ? login : "?", Number(values.GetValueOrDefault(rating)) ?? 0);
    }

    /// <summary><c>8 --…-- *</c>: the size, the squares row by row and who is to move, with spaces anywhere.</summary>
    private static (Board, Player) ReadBoard(string? text)
    {
        string[] words = (text ?? "").Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 2 && words[0] != "8")
        {
            throw new FormatException("Only games on the 8×8 board can be shown.");
        }

        string squares = words.Length == 2 ? string.Concat(words[1].Where(c => !char.IsWhiteSpace(c))) : "";
        if (squares.Length != 65)
        {
            throw new FormatException("The start position can't be read.");
        }

        return (ParseSquares(squares), squares[64] == '*' ? Player.Black : Player.White);
    }

    /// <summary>The counterpart of <see cref="GgfWriter.BoardText"/>.</summary>
    internal static Board ParseSquares(string squares)
    {
        ulong black = 0, white = 0;
        for (int i = 0; i < Math.Min(64, squares.Length); i++)
        {
            ulong bit = 1UL << i;
            _ = squares[i] switch
            {
                '*' => black |= bit,
                'O' or 'o' => white |= bit,
                _ => 0UL,
            };
        }

        return new Board(black, white);
    }

    private static double? Number(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : null;

    [GeneratedRegex(@"\(;(.*?);\)", RegexOptions.Singleline)]
    private static partial Regex GameRegex();

    [GeneratedRegex(@"([A-Z]+)\s*\[([^\]]*)\]")]
    private static partial Regex PropertyRegex();
}
