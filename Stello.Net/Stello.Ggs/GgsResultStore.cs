using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Stello.Ggs;

/// <summary>
/// The matches Stello has played on GGS, kept in a file between sessions (or only in memory without one): a line of JSON
/// for each match. Thread-safe.
/// </summary>
public sealed class GgsResultStore
{
    public const string FileName = "results.jsonl";

    // A match in games.txt has its start time, and its end is in the server's history.
    private static readonly TimeSpan LongestMatch = TimeSpan.FromHours(4);

    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly Lock _lock = new();
    private readonly List<GgsMatchResult> _results = [];
    private readonly string? _path;

    /// <param name="path">The file to add to; null keeps the results in memory only.</param>
    public GgsResultStore(string? path = null) => _path = path;

    /// <summary>A result could not be saved (raised on the thread that saved it).</summary>
    public event Action<string>? SaveFailed;

    /// <summary>Changes with every new result.</summary>
    public int Version { get; private set; }

    /// <summary>
    /// Reads the saved results; damaged lines are skipped. A file that can't be opened is left alone, and nothing is added
    /// to it. <paramref name="problem"/> says so.
    /// </summary>
    public static GgsResultStore Load(string path, out string? problem)
    {
        problem = null;
        try
        {
            var store = new GgsResultStore(path);
            if (File.Exists(path))
            {
                string text = File.ReadAllText(path);
                foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    try
                    {
                        if (JsonSerializer.Deserialize<GgsMatchResult>(line, Json) is { } result)
                        {
                            store._results.Add(result);
                        }
                    }
                    catch (JsonException)
                    {
                        // Skip it.
                    }
                }

                if (text.Length > 0 && !text.EndsWith('\n'))
                {
                    // End a line that was cut off, so that it doesn't damage the next one.
                    File.AppendAllText(path, "\n");
                }
            }

            return store;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            problem = $"The results in {path} could not be read: {ex.Message} New results are not saved.";
            return new GgsResultStore();
        }
    }

    /// <summary>The matches of a login, the newest first.</summary>
    public IReadOnlyList<GgsMatchResult> Results(string login)
    {
        lock (_lock)
        {
            return [.. _results.Where(r => r.Login == login).OrderByDescending(r => r.Time)];
        }
    }

    public void Add(GgsMatchResult result) => AddRange([result]);

    /// <summary>Adds the rated matches of the server's history that are missing, and returns how many there were.</summary>
    public int AddMissing(GgsHistoryMessage history)
    {
        List<GgsMatchResult> missing;
        lock (_lock)
        {
            missing = [.. history.Games.Select(g => GgsMatchResult.From(g, history.Login)).Where(g => !_results.Exists(r => IsSame(r, g))).OrderBy(g => g.Time)];
        }

        AddRange(missing);
        return missing.Count;
    }

    /// <summary>
    /// Adds the matches in <c>games.txt</c> for a login without any results: those from before there was a results file. Returns
    /// how many there were.
    /// </summary>
    public int Import(string gamesFile, string login)
    {
        if (login.Length == 0 || Results(login).Count > 0)
        {
            return 0;
        }

        try
        {
            List<GgsMatchResult> results = File.Exists(gamesFile) ? ParseGames(File.ReadLines(gamesFile), login) : [];
            AddRange(results);
            return results.Count;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SaveFailed?.Invoke($"Could not read the earlier games in {gamesFile}: {ex.Message}");
            return 0;
        }
    }

    /// <summary>Lines of <see cref="GgsArchive.Transcript"/> as matches; the two games of a synchro match follow each other.</summary>
    internal static List<GgsMatchResult> ParseGames(IEnumerable<string> lines, string login)
    {
        var results = new List<GgsMatchResult>();
        string? openMatch = null;
        foreach (string line in lines)
        {
            // 2026-12-20 10:02 .31.0 s8 stlcap2-stlcap1 +2 e6d6c3…
            string[] w = line.Split(' ', 7);
            if (w.Length < 6
                || !DateTime.TryParseExact($"{w[0]} {w[1]}", "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime time)
                || !GgsMatchType.TryParse(w[3], out GgsMatchType type))
            {
                continue;
            }

            // Logins can contain a hyphen, so split at the known one.
            string players = w[4];
            bool black = players.StartsWith(login + "-", StringComparison.Ordinal);
            if (!black && !players.EndsWith("-" + login, StringComparison.Ordinal))
            {
                continue;
            }

            string opponent = black ? players[(login.Length + 1)..] : players[..^(login.Length + 1)];
            double? result = GgsParser.TryParseDouble(w[5], out double r) ? (black ? r : -r) : null;
            var game = new GgsGameResult(black, result, result is null ? GgsEnding.BrokenOff : GgsEnding.Unknown);
            string match = GgsParser.MatchIdOf(w[2]);
            if (type.Synchro && match == openMatch && results[^1].Opponent == opponent)
            {
                GgsMatchResult first = results[^1];
                results[^1] = first with { Result = (first.Result + result) / 2, Games = [.. first.Games, game] };
                openMatch = null;
            }
            else
            {
                results.Add(new GgsMatchResult(time, login, opponent, w[3], result) { Games = [game] });
                openMatch = type.Synchro ? match : null;
            }
        }

        return results;
    }

    private static bool IsSame(GgsMatchResult saved, GgsMatchResult archived) =>
        saved.ArchiveId is not null
            ? saved.ArchiveId == archived.ArchiveId
            : saved.Rated != false && saved.Login == archived.Login && saved.Opponent == archived.Opponent && saved.RatingKey == archived.RatingKey
                && saved.Result is double a && archived.Result is double b && Math.Abs(a - b) < 0.06
                && archived.Time - saved.Time is var after && after > -TimeSpan.FromMinutes(5) && after < LongestMatch;

    private void AddRange(IReadOnlyList<GgsMatchResult> results)
    {
        if (results.Count == 0)
        {
            return;
        }

        string? error = null;
        lock (_lock)
        {
            _results.AddRange(results);
            Version++;
            if (_path is not null)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
                    File.AppendAllText(_path, string.Concat(results.Select(r => JsonSerializer.Serialize(r, Json) + "\n")));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    error = ex.Message;
                }
            }
        }

        if (error is not null)
        {
            SaveFailed?.Invoke($"Could not save the result: {error}");
        }
    }
}
