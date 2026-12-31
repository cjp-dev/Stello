using System.Globalization;
using Stello.Engine;

namespace Stello.Ggs;

/// <summary>
/// Keeps the games Stello played on GGS: each as a GGF file in the games folder and one line per game in
/// <c>games.txt</c> (date, id, type, players, result, moves).
/// </summary>
public sealed class GgsArchive(string folder)
{
    /// <summary>The list with one line per game.</summary>
    public const string ListFile = "games.txt";

    public string Folder { get; } = folder;

    public string GamesFolder => Path.Combine(Folder, "games");

    /// <summary>Saves the game; returns the GGF file's path, or the error. Never throws for I/O.</summary>
    public (string? Path, string? Error) Save(GgsGameRecord game)
    {
        string? path = null;
        try
        {
            Directory.CreateDirectory(GamesFolder);
            string name = $"{game.StartedUtc:yyyyMMdd-HHmmss}_{Sanitize(game.Id)}_{Sanitize(game.Black.Name)}-{Sanitize(game.White.Name)}.ggf";
            path = Path.Combine(GamesFolder, name);
            File.WriteAllText(path, GgfWriter.Write(game) + Environment.NewLine);
            File.AppendAllText(Path.Combine(Folder, ListFile), Transcript(game) + Environment.NewLine);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (path, ex.Message);
        }

        return (path, null);
    }

    /// <summary>
    /// The games of a match Stello played, from their GGF files; without those from <c>games.txt</c>, which has only the moves.
    /// Empty if nothing is saved here.
    /// </summary>
    /// <exception cref="FormatException">A saved game can't be read.</exception>
    /// <exception cref="IOException">The files can't be read.</exception>
    public IReadOnlyList<ReplayGame> Load(GgsMatchResult match)
    {
        if (match.Games.Count > 0 && match.Games.All(g => g.File is not null && File.Exists(PathOf(g.File))))
        {
            return [.. match.Games.SelectMany(g => GgfReader.Read(File.ReadAllText(PathOf(g.File!))))];
        }

        // Matches from games.txt have no file names, and their time is the start's minute.
        string list = Path.Combine(Folder, ListFile);
        if (match.Rated is not null || !File.Exists(list))
        {
            return [];
        }

        string start = match.Time.ToString("yyyy-MM-dd HH:mm ", CultureInfo.InvariantCulture);
        List<string[]> lines = [.. File.ReadLines(list).SkipWhile(l => !l.StartsWith(start, StringComparison.Ordinal))
            .Select(l => l.Split(' ', 7)).Where(w => w.Length == 7)
            .SkipWhile(w => w[3] != match.Type || !IsOf(w[4], match))];
        return lines.Count == 0 ? [] : [.. lines
            .TakeWhile(w => GgsParser.MatchIdOf(w[2]) == GgsParser.MatchIdOf(lines[0][2]) && IsOf(w[4], match)).Take(match.Games.Count)
            .Select(w => FromFile(w) ?? FromTranscript(w, match))];

        string PathOf(string name) => Path.Combine(GamesFolder, Path.GetFileName(name));

        ReplayGame? FromFile(string[] w)
        {
            string day = w[0].Replace("-", "", StringComparison.Ordinal), minute = w[1].Replace(":", "", StringComparison.Ordinal);
            string? path = Directory.Exists(GamesFolder)
                ? Directory.EnumerateFiles(GamesFolder, $"{day}-{minute}??_{Sanitize(w[2])}_{Sanitize(w[4])}.ggf").FirstOrDefault()
                : null;
            return path is null ? null : GgfReader.Read(File.ReadAllText(path)).FirstOrDefault();
        }
    }

    private static bool IsOf(string players, GgsMatchResult match) =>
        players == $"{match.Login}-{match.Opponent}" || players == $"{match.Opponent}-{match.Login}";

    private static ReplayGame FromTranscript(string[] w, GgsMatchResult match)
    {
        bool black = w[4] == $"{match.Login}-{match.Opponent}";
        GgsPlayer me = new(match.Login, match.Rating ?? 0), other = new(match.Opponent, match.OpponentRating ?? 0);
        int colon = w[6].IndexOf(':');
        Board board = colon < 0 ? Board.Initial : GgfReader.ParseSquares(w[6][..colon]);
        string moves = w[6][(colon + 1)..];
        double? result = GgsParser.TryParseDouble(w[5], out double r) ? r : null;

        // The line doesn't say who began in another start position: whoever fits the first moves.
        foreach (Player first in new[] { Player.Black, Player.White })
        {
            try
            {
                var list = new List<ReplayMove>();
                Player mover = first;
                for (int i = 0; i + 1 < moves.Length; i += 2)
                {
                    if (!GgsMove.TryParse(moves.Substring(i, 2), out GgsMove move))
                    {
                        break;
                    }

                    list.Add(new ReplayMove(mover, move.Move, null, null));
                    mover = mover.Opponent();
                }

                return new ReplayGame(black ? me : other, black ? other : me, w[3], board, first, list)
                {
                    Date = $"{w[0].Replace('-', '.')}_{w[1]}:00.UTC",
                    BlackResult = result,
                };
            }
            catch (FormatException) when (first == Player.Black)
            {
            }
        }

        throw new FormatException("The saved moves don't fit the start position.");
    }

    /// <summary><c>2026-12-20 10:02 .31.0 s8 stlcap2-stlcap1 +2 e6d6c3…</c>.</summary>
    public static string Transcript(GgsGameRecord game)
    {
        CultureInfo inv = CultureInfo.InvariantCulture;
        string result = game.BlackResult is double r ? r.ToString("+0.##;-0.##;0", inv) : "?";
        string moves = string.Concat(game.Moves.Select(m => m.Move.Square?.ToString() ?? "PA"));
        return string.Join(' ',
            game.StartedUtc.ToString("yyyy-MM-dd HH:mm", inv),
            game.Id,
            game.Type.ToString(),
            $"{game.Black.Name}-{game.White.Name}",
            result,
            game.FromStandardStart ? moves : $"{GgfWriter.BoardText(game.StartBoard)}:{moves}");
    }

    internal static string Sanitize(string text) =>
        string.Concat(text.Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_')).Trim('.');
}

