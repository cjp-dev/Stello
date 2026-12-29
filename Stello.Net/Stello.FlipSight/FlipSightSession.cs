using Stello.Ggs;

namespace Stello.FlipSight;

/// <summary>
/// Everything play on FlipSight needs, for the app: the bot with Stello's engines, the opening book (read only: the matches
/// start from random positions, so there is nothing to learn from them), the site's records in <c>flipsight/</c>, and a log.
/// </summary>
public sealed class FlipSightSession : IAsyncDisposable
{
    public const string Folder = "flipsight";

    private readonly StreamWriter? _log;
    private readonly Lock _logLock = new();

    /// <param name="dataFolder">The app's data folder, the same as for GGS.</param>
    /// <param name="shippedBookPath">The program's opening book, used if Stello has no copy of its own.</param>
    /// <param name="results">The records shown on the Results page.</param>
    /// <param name="engineFactory">Null for Stello's engine.</param>
    public FlipSightSession(
        FlipSightSettings settings,
        string dataFolder,
        string? shippedBookPath,
        FlipSightResultStore results,
        Func<IGgsEngine>? engineFactory = null,
        FlipSightTimings? timings = null)
    {
        GgsBookHolder books = GgsBookHolder.Load(Path.Combine(dataFolder, GgsSession.LearnedBookFile), shippedBookPath, out string bookNote);
        try
        {
            string logs = Path.Combine(dataFolder, "logs");
            Directory.CreateDirectory(logs);
            LogPath = Path.Combine(logs, $"flipsight-{DateTime.Now:yyyyMMdd-HHmmss}.log");
            _log = new StreamWriter(LogPath, append: true) { AutoFlush = true };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogPath = null;
        }

        Bot = new FlipSightBot(settings, engineFactory ?? (() => new StelloGgsEngine(Bot!.Settings.HashBits, books)), results, timings);
        Bot.Traffic += OnTraffic;
        BookNote = bookNote;
    }

    /// <summary>The bot's traffic, for the console. What the site sends is only in the log: it is long and hard to read.</summary>
    public event Action<GgsTraffic>? Traffic;

    public FlipSightBot Bot { get; }

    /// <summary>Which opening book Stello uses.</summary>
    public string BookNote { get; }

    public string? LogPath { get; }

    /// <summary>The file with the records in the app's data folder.</summary>
    public static string ResultsFile(string dataFolder) => Path.Combine(dataFolder, Folder, FlipSightResultStore.FileName);

    public async ValueTask DisposeAsync()
    {
        await Bot.DisposeAsync().ConfigureAwait(false);
        lock (_logLock)
        {
            _log?.Dispose();
        }
    }

    private void OnTraffic(GgsTraffic traffic)
    {
        lock (_logLock)
        {
            if (_log?.BaseStream is not null)
            {
                _log.WriteLine(traffic.LogLine(traffic.Text));
            }
        }

        if (traffic.Kind != GgsTrafficKind.Received)
        {
            Traffic?.Invoke(traffic);
        }
    }
}
