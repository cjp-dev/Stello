using System.Text.Json;
using System.Text.Json.Serialization;

namespace Stello.Ggs;

/// <summary>What is remembered about an opponent between sessions. Times are UTC.</summary>
public sealed record GgsSavedPlayer(string Login)
{
    /// <summary>The name and info text given to GGS; the name is null until the description has been fetched.</summary>
    public string? Name { get; init; }

    public string Info { get; init; } = "";

    public bool Rated { get; init; } = true;

    public int? Stored { get; init; }

    /// <summary>The decline formula; empty when none is set, null until it has been fetched.</summary>
    public string? Decline { get; init; }

    public IReadOnlyDictionary<string, GgsRating> Ratings { get; init; } = new Dictionary<string, GgsRating>();

    /// <summary>The user has seen this opponent; the others are new.</summary>
    public bool Verified { get; init; }

    public DateTime FirstSeen { get; init; }

    public DateTime? LastOnline { get; init; }

    /// <summary>When the settings (formula, ratings, stored games) were fetched; null = never, so they are asked for next time.</summary>
    public DateTime? Fetched { get; init; }

    /// <param name="isOnline">Null when unknown.</param>
    /// <param name="entry">The player's line in <c>who</c>, when online.</param>
    public GgsPlayerInfo ToInfo(bool? isOnline = null, GgsWhoEntry? entry = null) => new(Login)
    {
        IsOnline = isOnline,
        IsOpen = entry?.State == '+',
        IsPlaying = entry?.Matches.Count > 0,
        Rated = Rated,
        Stored = Stored,
        Decline = Decline,
        Ratings = Ratings,
        Name = Name ?? "",
        Info = Info,
        Fetched = Fetched,
    };

    internal GgsSavedPlayer With(GgsFingerMessage finger, DateTime now) => this with
    {
        Rated = finger.Rated,
        Stored = finger.Stored,
        Decline = finger.Decline,
        Ratings = finger.Ratings,
        Fetched = now,
    };

    /// <summary>With the current <c>8</c> rating from <c>who</c> or <c>top</c>, which show players without rated games as 1720@350.</summary>
    internal GgsSavedPlayer With(GgsRating rating) => rating == GgsRating.New
        ? this
        : this with { Ratings = new Dictionary<string, GgsRating>(Ratings) { ["8"] = rating } };
}

/// <summary>
/// The opponents Stello knows, kept in a file between sessions (or only in memory without one). Thread-safe.
/// </summary>
public sealed class GgsPlayerStore
{
    public const string FileName = "players.json";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    private readonly Lock _lock = new();
    private readonly Dictionary<string, GgsSavedPlayer> _players = [];
    private readonly string? _path;
    private bool _changed;

    /// <param name="path">The file to save to; null keeps the list in memory only.</param>
    public GgsPlayerStore(string? path = null) => _path = path;

    /// <summary>The list could not be saved (raised on the thread that saved it).</summary>
    public event Action<string>? SaveFailed;

    /// <summary>Changes when opponents or their data do, but not with the user's own <see cref="GgsSavedPlayer.Verified"/> marks.</summary>
    public int Version { get; private set; }

    /// <summary>Everyone, in the order they were first seen.</summary>
    public IReadOnlyList<GgsSavedPlayer> Players
    {
        get
        {
            lock (_lock)
            {
                return [.. _players.Values];
            }
        }
    }

    /// <summary>
    /// Reads the saved list. A damaged file is kept as <c>players.json.bad</c> and the list starts empty; a file that
    /// can't be opened is left alone, and nothing is saved over it. <paramref name="problem"/> says so.
    /// </summary>
    public static GgsPlayerStore Load(string path, out string? problem)
    {
        problem = null;
        try
        {
            var store = new GgsPlayerStore(path);
            if (File.Exists(path))
            {
                foreach (GgsSavedPlayer? player in JsonSerializer.Deserialize<GgsSavedPlayer?[]>(File.ReadAllText(path), Json) ?? [])
                {
                    store._players[player?.Login ?? throw new JsonException("An opponent is missing.")] = player;
                }
            }

            return store;
        }
        catch (JsonException ex)
        {
            try
            {
                File.Move(path, path + ".bad", overwrite: true);
                problem = $"The opponent list {path} is damaged ({ex.Message}). It was renamed to {Path.GetFileName(path)}.bad, and a new list is started.";
                return new GgsPlayerStore(path);
            }
            catch (Exception moving) when (moving is IOException or UnauthorizedAccessException)
            {
                problem = $"The opponent list {path} is damaged and could not be renamed: {moving.Message} Changes to the list are not saved.";
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            problem = $"The opponent list {path} could not be read: {ex.Message} Changes to the list are not saved.";
        }

        return new GgsPlayerStore();
    }

    public bool Contains(string login)
    {
        lock (_lock)
        {
            return _players.ContainsKey(login);
        }
    }

    public bool IsVerified(string login)
    {
        lock (_lock)
        {
            return _players.TryGetValue(login, out GgsSavedPlayer? player) && player.Verified;
        }
    }

    /// <summary>Changes an opponent's data, adding the opponent as new if needed. Saved by the next <see cref="Save"/>.</summary>
    internal void Update(string login, DateTime now, Func<GgsSavedPlayer, GgsSavedPlayer> change)
    {
        lock (_lock)
        {
            _players[login] = change(_players.GetValueOrDefault(login) ?? new GgsSavedPlayer(login) { FirstSeen = now });
            _changed = true;
            Version++;
        }
    }

    /// <summary>Sets the user's mark for known opponents and saves the list.</summary>
    public void SetVerified(IEnumerable<string> logins, bool verified)
    {
        lock (_lock)
        {
            foreach (string login in logins)
            {
                if (_players.TryGetValue(login, out GgsSavedPlayer? player) && player.Verified != verified)
                {
                    _players[login] = player with { Verified = verified };
                    _changed = true;
                }
            }
        }

        Save();
    }

    /// <summary>Saves the list if it changed since the last time.</summary>
    public void Save()
    {
        string? error = null;
        lock (_lock)
        {
            if (!_changed || _path is null)
            {
                return;
            }

            _changed = false;
            try
            {
                // Replace the old file only when the new one is complete.
                string temporary = _path + ".tmp";
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
                File.WriteAllText(temporary, JsonSerializer.Serialize(_players.Values.ToArray(), Json));
                File.Move(temporary, _path, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                error = ex.Message;
            }
        }

        if (error is not null)
        {
            SaveFailed?.Invoke($"Could not save the opponent list: {error}");
        }
    }
}
