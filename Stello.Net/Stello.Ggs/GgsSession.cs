using System.Globalization;
using Stello.Engine;

namespace Stello.Ggs;

/// <summary>
/// Everything a GGS session needs, for the app: the bot with Stello's engines, the opening book (Stello's own learned
/// copy, or the shipped book until the first game is learned), the game archive, book learning between matches and a
/// log of the whole session's traffic. The data folder holds <c>book.bin</c>, <c>games/</c>, <c>games.txt</c> and
/// <c>logs/</c>.
/// </summary>
public sealed class GgsSession : IAsyncDisposable
{
    public const string LearnedBookFile = "book.bin";

    private readonly GgsArchive _archive;
    private readonly GgsLearning? _learning;
    private readonly StreamWriter? _log;
    private readonly Lock _logLock = new();

    /// <param name="dataFolder">The folder for the learned book, the games and the logs.</param>
    /// <param name="shippedBookPath">The program's opening book, used until Stello has learned its own copy.</param>
    /// <param name="connectionFactory">Null for TCP connections to GGS.</param>
    /// <param name="engineFactory">Null for Stello's engine (one per game of a synchro match).</param>
    public GgsSession(
        GgsSettings settings,
        string dataFolder,
        string? shippedBookPath,
        Func<IGgsConnection>? connectionFactory = null,
        Func<int, IGgsEngine>? engineFactory = null)
    {
        DataFolder = dataFolder;
        Directory.CreateDirectory(dataFolder);
        Books = new GgsBookHolder(LoadBook(Path.Combine(dataFolder, LearnedBookFile), shippedBookPath, out string bookNote));
        _archive = new GgsArchive(dataFolder);

        try
        {
            string logs = Path.Combine(dataFolder, "logs");
            Directory.CreateDirectory(logs);
            LogPath = Path.Combine(logs, $"{DateTime.Now:yyyyMMdd-HHmmss}.log");
            _log = new StreamWriter(LogPath, append: true) { AutoFlush = true };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogPath = null;
        }

        int hashBits = settings.HashBits;
        Bot = new GgsBot(
            settings,
            connectionFactory ?? (() => new GgsConnection()),
            engineFactory ?? (_ => new StelloGgsEngine(hashBits, Books)));
        Bot.Traffic += OnTraffic;
        Bot.GameFinished += OnGameFinished;

        if (settings.LearnFromGames && Books.Book is not null && engineFactory is null)
        {
            _learning = new GgsLearning(Books, Path.Combine(dataFolder, LearnedBookFile), LearningLimits, hashBits);
            _learning.Status += text => Note(text);
            Bot.PlayingChanged += playing =>
            {
                if (playing)
                {
                    _learning.Pause();
                }
                else
                {
                    _learning.Resume();
                }
            };
        }

        Note(bookNote);
    }

    /// <summary>Bot traffic and the session's own notes (archive, learning), for the console.</summary>
    public event Action<GgsTraffic>? Traffic;

    public GgsBot Bot { get; }

    public GgsBookHolder Books { get; }

    public string DataFolder { get; }

    public string? LogPath { get; }

    public string GamesFolder => _archive.GamesFolder;

    public int LearningPending => _learning?.Pending ?? 0;

    public async ValueTask DisposeAsync()
    {
        await Bot.DisposeAsync().ConfigureAwait(false);
        if (_learning is not null)
        {
            await _learning.DisposeAsync().ConfigureAwait(false);
        }

        lock (_logLock)
        {
            _log?.Dispose();
        }
    }

    private SearchLimits LearningLimits()
    {
        GgsSettings settings = Bot.Settings;
        TimeSpan time = TimeSpan.FromSeconds(Math.Clamp(settings.LearningSecondsPerMove, 0.1, 600));
        return SearchLimits.TimePerMove(time, useOpeningBook: false, settings.HashBits) with
        {
            Threads = Math.Clamp(settings.Threads, 1, SearchLimits.MaxThreads),
        };
    }

    private static OpeningBook? LoadBook(string learnedPath, string? shippedPath, out string note)
    {
        foreach (string? path in new[] { learnedPath, shippedPath })
        {
            if (path is null || !File.Exists(path))
            {
                continue;
            }

            try
            {
                OpeningBook book = OpeningBook.Load(path);
                note = $"Opening book: {path} ({book.NodeCount:N0} moves).";
                return book;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                note = $"The opening book {path} could not be read: {ex.Message}";
            }
        }

        note = "No opening book was found; Stello searches every move.";
        return null;
    }

    private void OnGameFinished(GgsGameRecord game)
    {
        GgsSettings settings = Bot.Settings;
        string result = game.BlackResult is double r ? r.ToString("+0.##;-0.##;0", CultureInfo.InvariantCulture) : "?";
        Note($"Game {game.Id} over: {game.Black.Name} (Black) {result} {game.White.Name} (White).");
        if (settings.SaveGames)
        {
            (string? path, string? error) = _archive.Save(game);
            Note(error is null ? $"Saved {path}." : $"Could not save game {game.Id}: {error}", error is null ? GgsTrafficKind.Note : GgsTrafficKind.Error);
        }

        if (_learning is not null && settings.LearnFromGames && _learning.Enqueue(game))
        {
            Note($"Game {game.Id} queued for book learning.");
        }
    }

    private void Note(string text, GgsTrafficKind kind = GgsTrafficKind.Note) =>
        OnTraffic(new GgsTraffic(DateTime.UtcNow, kind, text));

    private void OnTraffic(GgsTraffic traffic)
    {
        lock (_logLock)
        {
            if (_log is not null)
            {
                string prefix = traffic.Kind switch
                {
                    GgsTrafficKind.Received => "<<",
                    GgsTrafficKind.Sent => ">>",
                    GgsTrafficKind.Error => "!!",
                    _ => "--",
                };
                string time = traffic.Time.ToLocalTime().ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
                foreach (string line in traffic.Text.Split('\n'))
                {
                    _log.WriteLine($"{time} {prefix} {line}");
                }
            }
        }

        Traffic?.Invoke(traffic);
    }
}
