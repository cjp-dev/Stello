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

    // The GGF files of the match that is ending, by game (the bot reports a match right after its games).
    private readonly Dictionary<string, string> _savedFiles = [];

    /// <param name="dataFolder">The folder for the learned book, the games and the logs.</param>
    /// <param name="shippedBookPath">The program's opening book, used until Stello has learned its own copy.</param>
    /// <param name="connectionFactory">Null for TCP connections to GGS.</param>
    /// <param name="engineFactory">Null for Stello's engine (one per game of a synchro match).</param>
    /// <param name="learningLimits">
    /// The search per position when learning; null for the settings. With an <paramref name="engineFactory"/>, games
    /// are learned only if this is given.
    /// </param>
    /// <param name="players">The known opponents; null keeps them in memory only.</param>
    /// <param name="results">The matches played; null keeps them in memory only.</param>
    /// <param name="chat">The conversations of the login in <paramref name="settings"/>; null keeps them in memory only.</param>
    public GgsSession(
        GgsSettings settings,
        string dataFolder,
        string? shippedBookPath,
        Func<IGgsConnection>? connectionFactory = null,
        Func<int, IGgsEngine>? engineFactory = null,
        Func<SearchLimits>? learningLimits = null,
        GgsPlayerStore? players = null,
        GgsChatStore? chat = null,
        GgsResultStore? results = null)
    {
        Results = results ?? new GgsResultStore();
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
            engineFactory ?? (_ => new StelloGgsEngine(hashBits, Books)),
            players: players,
            chat: chat);
        Bot.Traffic += OnTraffic;
        Bot.GameFinished += OnGameFinished;
        Bot.MatchFinished += OnMatchFinished;
        Bot.HistoryReceived += OnHistoryReceived;

        if (settings.LearnFromGames && Books.Book is not null && (engineFactory is null || learningLimits is not null))
        {
            var learning = new GgsLearning(
                Books,
                Path.Combine(dataFolder, LearnedBookFile),
                learningLimits ?? LearningLimits,
                () => Bot.Settings.LearningWorkers,
                GgsSettings.LearningHashBits,
                () => TimeSpan.FromMinutes(Math.Clamp(Bot.Settings.LearningBudgetMinutes, 0.1, 120)));
            _learning = learning;
            learning.Status += text => Note(text);
            learning.Progress += p => Bot.SetLearningStatus(
                $"Learning {p.GameId}: {p.Searched}/{p.ToSearch} positions searched"
                + (p.Queued > 0 ? $", {p.Queued} more game(s) queued" : "")
                + " — new games wait until the book is updated");
            learning.Idle += () =>
            {
                if (learning.Pending == 0)
                {
                    Bot.SetLearningStatus(null);
                }
            };
            Bot.HoldsForLearning = GgsLearning.CanLearn;
            Bot.PlayingChanged += playing =>
            {
                if (playing)
                {
                    learning.Pause();
                }
                else
                {
                    learning.Resume();
                }
            };
        }

        Note(bookNote);
    }

    /// <summary>Bot traffic and the session's own notes (archive, learning), for the console.</summary>
    public event Action<GgsTraffic>? Traffic;

    public GgsBot Bot { get; }

    public GgsBookHolder Books { get; }

    public GgsResultStore Results { get; }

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

    // As the master book was made: a time per position, one thread per engine (several positions at once).
    private SearchLimits LearningLimits()
    {
        TimeSpan time = TimeSpan.FromSeconds(Math.Clamp(Bot.Settings.LearningSecondsPerMove, 0.1, 600));
        return SearchLimits.TimePerMove(time, useOpeningBook: false, GgsSettings.LearningHashBits);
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
            if (error is null)
            {
                _savedFiles[game.Id] = Path.GetFileName(path!);
            }

            Note(error is null ? $"Saved {path}." : $"Could not save game {game.Id}: {error}", error is null ? GgsTrafficKind.Note : GgsTrafficKind.Error);
        }

        if (_learning is null)
        {
            return;
        }

        if (settings.LearnFromGames && GgsLearning.CanLearn(game))
        {
            // The bot holds new games back from the end of the match; this covers a game that comes after learning
            // of an earlier one has already finished. The hold comes first, so a game learned at once releases it.
            if (Bot.LearningStatus is null)
            {
                Bot.SetLearningStatus("Learning the finished games");
            }

            if (_learning.Enqueue(game))
            {
                Note($"Game {game.Id} queued for book learning.");
            }
        }

        if (_learning.Pending == 0)
        {
            // Nothing (more) to learn: take games again.
            Bot.SetLearningStatus(null);
        }
    }

    private void OnMatchFinished(GgsMatchResult result, IReadOnlyList<GgsGameRecord> games)
    {
        if (games.Count == result.Games.Count)
        {
            result = result with { Games = [.. result.Games.Select((g, i) => g with { File = _savedFiles.GetValueOrDefault(games[i].Id) })] };
        }

        _savedFiles.Clear();
        Results.Add(result);
    }

    private void OnHistoryReceived(GgsHistoryMessage history)
    {
        if (history.Login == Bot.Login && Results.AddMissing(history) is > 0 and var added)
        {
            Note($"Added {added} rated {(added == 1 ? "match" : "matches")} from the server's history to the results.");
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
