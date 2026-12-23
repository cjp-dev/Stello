using System.Globalization;
using System.Text.RegularExpressions;

namespace Stello.Engine;

/// <summary>A standard-start 8x8 game parsed from a GGF or text archive for offline book learning.</summary>
public sealed record LearnedGame(IReadOnlyList<Move> Moves, GameResult Result, string Source);

/// <summary>
/// Reads games for <c>Stello.BookTool learn --games &lt;ggf|txt|dir&gt;</c>: GGF files (single or multi-game, or a folder
/// of <c>*.ggf</c> files such as Stello GGS's <c>games/</c>), GGS <c>games.txt</c>, <c>BookTool match --log-games</c>,
/// and whitespace-separated <see cref="GameRecordFormat"/> lines. Non-standard starts, anti/random games, and
/// unplayable lines are skipped cleanly.
/// </summary>
public static partial class BookGameReader
{
    private const string StandardInitialBoard = "---------------------------O*------*O---------------------------";

    [GeneratedRegex(@"\(;(.*?);\)", RegexOptions.Singleline)]
    private static partial Regex GgfGamePattern();

    [GeneratedRegex(@"([A-Za-z]+)\[([^\]]*)\]")]
    private static partial Regex GgfTagPattern();

    public static (List<LearnedGame> Games, int Skipped) ReadPath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (Directory.Exists(path))
        {
            var all = new List<LearnedGame>();
            int skipped = 0;
            foreach (string file in Directory.GetFiles(path, "*.ggf").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                (List<LearnedGame> g, int s) = ReadFile(file);
                all.AddRange(g);
                skipped += s;
            }

            return (all, skipped);
        }

        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Games file or folder not found: {path}", path);
        }

        return ReadFile(path);
    }

    public static (List<LearnedGame> Games, int Skipped) ReadFile(string path)
    {
        string text = File.ReadAllText(path);
        string source = Path.GetFileName(path);
        if (path.EndsWith(".ggf", StringComparison.OrdinalIgnoreCase) || text.TrimStart().StartsWith("(;", StringComparison.Ordinal))
        {
            return ParseGgf(text, source);
        }

        return ParseText(text, source);
    }

    public static (List<LearnedGame> Games, int Skipped) ParseGgf(string content, string source = "ggf")
    {
        var games = new List<LearnedGame>();
        int skipped = 0;

        foreach (Match gameMatch in GgfGamePattern().Matches(content))
        {
            string body = gameMatch.Groups[1].Value;
            var moves = new List<Move>();
            double? blackResult = null;
            bool skip = false;

            foreach (Match tagMatch in GgfTagPattern().Matches(body))
            {
                string key = tagMatch.Groups[1].Value;
                string value = tagMatch.Groups[2].Value.Trim();

                switch (key)
                {
                    case "GM":
                        if (!value.Equals("Othello", StringComparison.OrdinalIgnoreCase))
                        {
                            skip = true;
                        }

                        break;
                    case "TY":
                        if (!IsStandardEightByEightType(value))
                        {
                            skip = true;
                        }

                        break;
                    case "BO":
                        if (!IsStandardStartBoardTag(value))
                        {
                            skip = true;
                        }

                        break;
                    case "RE":
                        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double r))
                        {
                            blackResult = r;
                        }

                        break;
                    case "B":
                    case "W":
                        string moveToken = value.Split('/')[0].Trim();
                        if (TryParseCompactMove(moveToken, out Move parsed))
                        {
                            moves.Add(parsed);
                        }
                        else
                        {
                            skip = true;
                        }

                        break;
                }

                if (skip)
                {
                    break;
                }
            }

            if (skip || !TryValidateAndResolveResult(moves, blackResult, out GameResult result))
            {
                skipped++;
                continue;
            }

            games.Add(new LearnedGame(moves, result, $"{source}#{games.Count + skipped + 1}"));
        }

        return (games, skipped);
    }

    public static (List<LearnedGame> Games, int Skipped) ParseText(string content, string source = "txt")
    {
        var games = new List<LearnedGame>();
        int skipped = 0;
        int lineNumber = 0;

        using var reader = new StringReader(content);
        while (reader.ReadLine() is { } raw)
        {
            lineNumber++;
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            if (TryParseTextLine(line, out List<Move>? moves, out GameResult result))
            {
                games.Add(new LearnedGame(moves!, result, $"{source}:{lineNumber}"));
            }
            else
            {
                skipped++;
            }
        }

        return (games, skipped);
    }

    private static bool TryParseTextLine(string line, out List<Move>? moves, out GameResult result)
    {
        moves = null;
        result = GameResult.Draw;
        string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return false;
        }

        // Format 1: GGS games.txt: "2026-12-20 10:02 .31.0 s8 stlcap2-stlcap1 +2 e6d6c3..."
        if (parts.Length >= 7 && parts[0].Length == 10 && parts[0][4] == '-' && parts[0][7] == '-')
        {
            if (!IsStandardEightByEightType(parts[3]))
            {
                return false;
            }

            string moveStream = parts[6];
            if (moveStream.Contains(':', StringComparison.Ordinal))
            {
                return false;
            }

            double? blackResult = double.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out double r) ? r : null;
            if (!TryParseCompactMoveStream(moveStream, out List<Move>? parsed))
            {
                return false;
            }

            if (!TryValidateAndResolveResult(parsed!, blackResult, out result))
            {
                return false;
            }

            moves = parsed;
            return true;
        }

        // Format 2: BookTool match --log-games: "<compactMoves> <int discsBlack>"
        if (parts.Length == 2
            && parts[0].Length >= 4
            && parts[0].Length % 2 == 0
            && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double loggedResult)
            && TryParseCompactMoveStream(parts[0], out List<Move>? loggedMoves)
            && TryValidateAndResolveResult(loggedMoves!, loggedResult, out result))
        {
            moves = loggedMoves;
            return true;
        }

        // Format 3: Single compact move stream with no trailing result (infer from completed game).
        if (parts.Length == 1
            && parts[0].Length >= 4
            && parts[0].Length % 2 == 0
            && TryParseCompactMoveStream(parts[0], out List<Move>? compactMoves)
            && TryValidateAndResolveResult(compactMoves!, null, out result))
        {
            moves = compactMoves;
            return true;
        }

        // Format 4: Whitespace-separated moves (optionally ending with numeric Black result).
        double? trailingResult = null;
        int moveTokenCount = parts.Length;
        if (parts.Length >= 3 && double.TryParse(parts[^1], NumberStyles.Float, CultureInfo.InvariantCulture, out double tr))
        {
            trailingResult = tr;
            moveTokenCount--;
        }

        var spacedMoves = new List<Move>(moveTokenCount);
        for (int i = 0; i < moveTokenCount; i++)
        {
            if (!TryParseCompactMove(parts[i], out Move mv))
            {
                return false;
            }

            spacedMoves.Add(mv);
        }

        if (!TryValidateAndResolveResult(spacedMoves, trailingResult, out result))
        {
            return false;
        }

        moves = spacedMoves;
        return true;
    }

    private static bool TryParseCompactMoveStream(string stream, out List<Move>? moves)
    {
        moves = null;
        if (stream.Length < 4 || stream.Length % 2 != 0)
        {
            return false;
        }

        var list = new List<Move>(stream.Length / 2);
        for (int i = 0; i < stream.Length; i += 2)
        {
            if (!TryParseCompactMove(stream.Substring(i, 2), out Move mv))
            {
                return false;
            }

            list.Add(mv);
        }

        moves = list;
        return true;
    }

    private static bool TryParseCompactMove(string token, out Move move)
    {
        if (token.Equals("PA", StringComparison.OrdinalIgnoreCase)
            || token.Equals("PASS", StringComparison.OrdinalIgnoreCase)
            || token == "--")
        {
            move = Move.Pass;
            return true;
        }

        if (Square.TryParse(token.ToLowerInvariant(), out Square? square))
        {
            move = new Move(square.Value);
            return true;
        }

        move = default;
        return false;
    }

    private static bool TryValidateAndResolveResult(List<Move> moves, double? blackResult, out GameResult result)
    {
        result = GameResult.Draw;
        if (moves.Count < 2 || moves[0].IsPass)
        {
            return false;
        }

        Board board = Board.Initial;
        Player player = Player.Black;
        foreach (Move mv in moves)
        {
            if (!OpeningBook.IsLegal(board, player, mv))
            {
                return false;
            }

            (board, player) = OpeningBook.Play(board, player, mv);
        }

        if (blackResult is { } r)
        {
            result = r > 0 ? GameResult.BlackWins : r < 0 ? GameResult.WhiteWins : GameResult.Draw;
            return true;
        }

        if (!board.IsGameOver)
        {
            return false;
        }

        int diff = board.Count(Player.Black) - board.Count(Player.White);
        result = diff > 0 ? GameResult.BlackWins : diff < 0 ? GameResult.WhiteWins : GameResult.Draw;
        return true;
    }

    private static bool IsStandardEightByEightType(string type)
    {
        string lower = type.Trim().ToLowerInvariant();
        if (lower.Length == 0 || lower.Contains('a') || lower.Contains('r'))
        {
            return false;
        }

        // Standard 8x8 types: "8", "8k", "s8", "s8k", "8b", "8w", etc. (not 10, 88, 6, 4).
        int idx = lower.StartsWith('s') ? 1 : 0;
        if (idx >= lower.Length || lower[idx] != '8')
        {
            return false;
        }

        return idx + 1 >= lower.Length || !char.IsAsciiDigit(lower[idx + 1]);
    }

    private static bool IsStandardStartBoardTag(string bo)
    {
        string[] parts = bo.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 3
            && parts[0] == "8"
            && parts[1] == StandardInitialBoard
            && parts[2] == "*";
    }
}
