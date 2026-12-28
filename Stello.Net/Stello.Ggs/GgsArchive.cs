using System.Globalization;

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

