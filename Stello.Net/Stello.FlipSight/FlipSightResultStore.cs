namespace Stello.FlipSight;

/// <summary>
/// The site's records of the matches of Stello's bots, kept in a file as the site wrote them (or only in memory without one): a line of
/// JSON for each. A record that has changed on the site is added again; the last one counts. Thread-safe.
/// </summary>
public sealed class FlipSightResultStore
{
    public const string FileName = "games.jsonl";

    private readonly Lock _lock = new();
    private readonly Dictionary<(bool Human, long Id), FlipSightRecord> _records = [];
    private readonly string? _path;

    /// <param name="path">The file to add to; null keeps the records in memory only.</param>
    public FlipSightResultStore(string? path = null) => _path = path;

    /// <summary>A record could not be saved (raised on the thread that saved it).</summary>
    public event Action<string>? SaveFailed;

    /// <summary>Changes with every new record.</summary>
    public int Version { get; private set; }

    /// <summary>The time of a bot's newest record (Unix, ms), 0 without one: the site is asked for what came after it.</summary>
    public long NewestMs(long? bot)
    {
        lock (_lock)
        {
            return _records.Values.Where(r => r.Bot == bot).Select(r => r.UpdatedMs).DefaultIfEmpty().Max();
        }
    }

    /// <summary>
    /// Reads the saved records; damaged lines are skipped. A file that can't be opened is left alone, and nothing is added to
    /// it. <paramref name="problem"/> says so.
    /// </summary>
    public static FlipSightResultStore Load(string path, out string? problem)
    {
        problem = null;
        try
        {
            var store = new FlipSightResultStore(path);
            if (File.Exists(path))
            {
                string text = File.ReadAllText(path);
                foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    store.Take(line);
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
            problem = $"The FlipSight results in {path} could not be read: {ex.Message} New results are not saved.";
            return new FlipSightResultStore();
        }
    }

    /// <summary>The matches of a bot (null: of all), the newest first.</summary>
    public IReadOnlyList<FlipSightRecord> Results(long? bot = null)
    {
        lock (_lock)
        {
            return [.. _records.Values.Where(r => bot is null || r.Bot == bot).OrderByDescending(r => r.Time).ThenByDescending(r => r.Id)];
        }
    }

    public bool Contains(bool human, long id)
    {
        lock (_lock)
        {
            return _records.ContainsKey((human, id));
        }
    }

    /// <summary>Adds the records that are new or have changed; returns those.</summary>
    public IReadOnlyList<FlipSightRecord> Add(IEnumerable<string> lines)
    {
        var added = new List<FlipSightRecord>();
        string? error = null;
        lock (_lock)
        {
            var text = new List<string>();
            foreach (string line in lines)
            {
                if (Take(line) is { } record)
                {
                    added.Add(record);
                    text.Add(line.ReplaceLineEndings(" "));
                }
            }

            if (added.Count == 0)
            {
                return added;
            }

            Version++;
            if (_path is not null)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
                    File.AppendAllLines(_path, text);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    error = $"Could not save the FlipSight results: {ex.Message}";
                }
            }
        }

        if (error is not null)
        {
            SaveFailed?.Invoke(error);
        }

        return added;
    }

    private FlipSightRecord? Take(string line)
    {
        if (FlipSightRecord.Parse(line) is not { } record)
        {
            return null;
        }

        if (_records.TryGetValue((record.IsHuman, record.Id), out FlipSightRecord? known) && known.UpdatedMs >= record.UpdatedMs)
        {
            return null;
        }

        _records[(record.IsHuman, record.Id)] = record;
        return record;
    }
}
