using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stello.FlipSight;
using Stello.Ggs.App.Services;

namespace Stello.Ggs.App.ViewModels;

/// <summary>A match request in the list, with what Stello can do about it.</summary>
public sealed record RequestItem(GgsRequestMessage Request, bool IsOurs, bool IsForUs)
{
    public string Id => Request.Id;

    public string Text =>
        $"{Request.Id}  {Request.Challenger.Name} ({Request.Challenger.Rating:0}) → "
        + $"{Request.Opponent?.Name ?? "anyone"}  {Request.Type}  {Request.ChallengerClock}"
        + (Request.OpponentClock == Request.ChallengerClock ? "" : $" / {Request.OpponentClock}")
        + (Request.Rated ? "  rated" : Request.IsStored ? "  continue adjourned game" : "");

    public bool CanAnswer => !IsOurs;
}

/// <summary>The Stello GGS window: connection, settings, games, requests and the console.</summary>
public sealed partial class MainViewModel : ObservableObject, IAsyncDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _clock;
    private readonly Lock _refreshLock = new();
    private readonly List<PlayerDetailsViewModel> _details = [];
    private readonly GgsPlayerStore _players;
    private readonly GgsResultStore _results;
    private readonly GgsReplays _replays;
    private GgsChatStore _chat = new();
    private string _loadedLogin = "";

    // The login that only chats: its connection, and its conversations (null without such a login).
    private GgsChatClient? _client;
    private GgsChatStore? _clientChat;
    private string _loadedChatLogin = "";
    private SavedSettings _saved;
    private GgsSession? _session;
    private (string Login, int HashBits, bool Learn)? _sessionKey;
    private bool _refreshQueued;

    public MainViewModel(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _saved = SettingsStore.Load();
        Console = new ConsoleViewModel(() => _session?.Bot, Notice);
        Console.Failed += error => AddLine(new GgsTraffic(DateTime.UtcNow, GgsTrafficKind.Error, error));
        Chat = new ChatViewModel(() => _session?.Bot, () => _chat, () => _saved.Ggs, () => _client, () => _clientChat);
        Tournaments = new TournamentsViewModel(() => _session?.Bot);
        FlipSight = new FlipSightViewModel(_saved.FlipSight, new FlipSightHost(
            AppPaths.DataFolder, AppPaths.ShippedBookFile, SaveSettings, QueueRefresh, action => _dispatcher.BeginInvoke(action), AddLine, LeaveGgsAsync,
            pause => _session?.PauseLearning(pause)));
        Navigation = new NavigationViewModel(() => _session?.Bot, Chat, Tournaments, FlipSight);
        Games = new GamesViewModel(() => _session?.Bot);
        Figures = new StatusViewModel(() => _session?.Bot is { IsPlaying: true } bot ? bot.Games : FlipSight.Bot?.Matches.SelectMany(m => m.Games).ToList());
        SeekType = _saved.Ggs.SeekType;
        SeekClock = _saved.Ggs.SeekClock;
        AutoAccept = _saved.Ggs.AutoAccept;
        _players = GgsPlayerStore.Load(AppPaths.PlayersFile, out string? problem);
        _players.SaveFailed += error => _dispatcher.BeginInvoke(() => AddLine(new GgsTraffic(DateTime.UtcNow, GgsTrafficKind.Error, error)));
        Players = new PlayersViewModel(() => _session?.Bot, _players, () => _saved.Ggs, SaveSettings);
        Match = new MatchViewModel(() => _session?.Bot);
        _results = GgsResultStore.Load(AppPaths.ResultsFile, out string? resultsProblem);
        _results.SaveFailed += error => _dispatcher.BeginInvoke(() => AddLine(new GgsTraffic(DateTime.UtcNow, GgsTrafficKind.Error, error)));
        Results = new ResultsViewModel(() => _results, () => _session?.Bot.Login ?? _saved.Ggs.Login, () => _session?.Bot.OwnRatings);
        Players.ShowDetails = OpenDetails;
        Results.ShowDetails = OpenDetails;
        Tournaments.ShowDetails = OpenDetails;
        _replays = new GgsReplays(new GgsArchive(AppPaths.DataFolder), _results, () => _session?.Bot, () => _session?.Bot.Login ?? _saved.Ggs.Login);
        Results.ShowReplay = OpenReplay;
        Tournaments.ShowReplay = (tournament, pairing) => ShowReplay?.Invoke(
            ReplayViewModel.Tournament(tournament, pairing, () => _replays.LoadAsync(tournament, pairing), _session?.Bot.Login ?? _saved.Ggs.Login));
        Games.ShowReplay = row => ShowReplay?.Invoke(ReplayViewModel.Ggs((MatchRow)row));
        FlipSight.ShowReplay = replay => ShowReplay?.Invoke(replay);
        _clock = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background, (_, _) => TickClocks(), dispatcher);
        _clock.Start();
        AddLine(new GgsTraffic(DateTime.UtcNow, GgsTrafficKind.Note,
            $"Stello GGS. Data folder: {AppPaths.DataFolder}. For GGS, set your login in GGS settings and click Connect GGS. For FlipSight, see the page My bot."));
        if (problem is not null)
        {
            AddLine(new GgsTraffic(DateTime.UtcNow, GgsTrafficKind.Error, problem));
        }

        if (resultsProblem is not null)
        {
            AddLine(new GgsTraffic(DateTime.UtcNow, GgsTrafficKind.Error, resultsProblem));
        }

        _ = Players.UpdateAsync();
        LoadLogin();
    }

    public GamesViewModel Games { get; }

    /// <summary>The figures in the status bar.</summary>
    public StatusViewModel Figures { get; }

    public PlayersViewModel Players { get; }

    public TournamentsViewModel Tournaments { get; }

    public MatchViewModel Match { get; }

    public ChatViewModel Chat { get; }

    /// <summary>The other server: its connection and its four pages.</summary>
    public FlipSightViewModel FlipSight { get; }

    public ResultsViewModel Results { get; }

    public ConsoleViewModel Console { get; }

    /// <summary>The menu, and which page is shown.</summary>
    public NavigationViewModel Navigation { get; }

    /// <summary>The latest error or note, for the status bar.</summary>
    public NoticeViewModel Notice { get; } = new();

    public ObservableCollection<RequestItem> Requests { get; } = [];

    [ObservableProperty]
    public partial string StatusText { get; set; } = "Not connected";

    /// <summary>The server Stello is logged in to.</summary>
    [ObservableProperty]
    public partial string? ServerText { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand), nameof(DisconnectCommand), nameof(SeekCommand))]
    [NotifyPropertyChangedFor(nameof(IsOnline))]
    public partial GgsStatus Status { get; set; } = GgsStatus.Disconnected;

    /// <summary>The state of the login that only chats.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectChatCommand), nameof(DisconnectChatCommand))]
    [NotifyPropertyChangedFor(nameof(IsChatOnline))]
    public partial GgsStatus ChatStatus { get; set; } = GgsStatus.Disconnected;

    [ObservableProperty]
    public partial bool AutoAccept { get; set; }

    [ObservableProperty]
    public partial string SeekType { get; set; } = "8";

    [ObservableProperty]
    public partial string SeekClock { get; set; } = "05:00//02:00";

    [ObservableProperty]
    public partial string SeekOpponent { get; set; } = "";

    [ObservableProperty]
    public partial string MatchText { get; set; } = "No match";

    /// <summary>Why Stello takes no new games at the moment, or null.</summary>
    [ObservableProperty]
    public partial string? HoldText { get; private set; }

    /// <summary>Asks the view to open the settings dialog; returns the edited settings or null.</summary>
    public Func<SavedSettings, SavedSettings?>? EditSettings { get; set; }

    /// <summary>Asks the view to show the window about a player, or to bring it to the front if it is open.</summary>
    public Action<PlayerDetailsViewModel>? ShowDetails { get; set; }

    /// <summary>Asks the view to show the window that replays a match, or to bring it to the front if it is open.</summary>
    public Action<ReplayViewModel>? ShowReplay { get; set; }

    public SavedSettings Saved => _saved;

    /// <summary>Connected, or trying to be.</summary>
    public bool IsOnline => Status != GgsStatus.Disconnected;

    public bool IsChatOnline => ChatStatus != GgsStatus.Disconnected;

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task ConnectAsync()
    {
        GgsSettings settings = _saved.Ggs.Clone();
        if (settings.Login.Length is 0 or > GgsSettings.MaxLoginLength || settings.Password.Length == 0)
        {
            AddLine(new GgsTraffic(DateTime.UtcNow, GgsTrafficKind.Error, "Set a login (at most 8 characters) and a password in GGS settings first."));
            if (!OpenSettings())
            {
                return;
            }

            settings = _saved.Ggs.Clone();
        }

        if (IsChatOnline && GgsSettings.CheckLogins(settings.Login, _client!.Login) is { } same)
        {
            AddLine(new GgsTraffic(DateTime.UtcNow, GgsTrafficKind.Error, same));
            return;
        }

        if (await FlipSight.MakeWayAsync() is { } busy)
        {
            AddLine(new GgsTraffic(DateTime.UtcNow, GgsTrafficKind.Error, busy));
            return;
        }

        var key = (settings.Login, settings.HashBits, settings.LearnFromGames);
        if (_session is not null && _sessionKey != key)
        {
            await CloseSessionAsync();
        }

        if (_session is null)
        {
            LoadLogin();
            _session = new GgsSession(settings, AppPaths.DataFolder, AppPaths.ShippedBookFile, players: _players, chat: _chat, results: _results);
            _sessionKey = key;
            _session.Traffic += t => _dispatcher.BeginInvoke(() => AddLine(t));
            _session.Bot.StateChanged += QueueRefresh;
            _session.Bot.GameFinished += record => _dispatcher.BeginInvoke(() => Games.GameFinished(record));
            _session.Bot.MatchFinished += (result, records) => _dispatcher.BeginInvoke(() => Games.MatchFinished(result, records));
        }
        else
        {
            _session.Bot.UpdateSettings(settings);
        }

        await _session.Bot.ConnectAsync();
        Refresh();
    }

    private bool CanConnect() => !IsOnline;

    /// <summary>Stello plays on one server at a time: FlipSight is wanted now.</summary>
    private async Task<string?> LeaveGgsAsync()
    {
        if (_session?.Bot is not { } bot || !IsOnline)
        {
            return null;
        }

        if (bot.IsPlaying || bot.CurrentTournament is not null)
        {
            return $"Stello {(bot.IsPlaying ? "has a match running" : "takes part in a tournament")} on GGS. Connect to FlipSight when it is over.";
        }

        await bot.DisconnectAsync();
        Refresh();
        return null;
    }

    [RelayCommand(CanExecute = nameof(IsOnline))]
    private async Task DisconnectAsync()
    {
        if (_session is not null)
        {
            await _session.Bot.DisconnectAsync();
        }

        Refresh();
    }

    /// <summary>Connects the login that only chats. It stays connected whatever the bot does, also on FlipSight.</summary>
    [RelayCommand(CanExecute = nameof(CanConnectChat))]
    private async Task ConnectChatAsync()
    {
        if (_saved.Ggs is { ChatLogin.Length: 0 } or { ChatPassword.Length: 0 })
        {
            AddLine(new GgsTraffic(DateTime.UtcNow, GgsTrafficKind.Error, "Set the chat login and its password in GGS settings first."));
            if (!OpenSettings() || _saved.Ggs is { ChatLogin.Length: 0 } or { ChatPassword.Length: 0 })
            {
                return;
            }
        }

        GgsSettings settings = _saved.Ggs.Clone();
        // The bot may still be connected with the login it had before the settings were changed.
        if (GgsSettings.CheckLogins(IsOnline ? _session!.Bot.Login : settings.Login, settings.ChatLogin) is { } same)
        {
            AddLine(new GgsTraffic(DateTime.UtcNow, GgsTrafficKind.Error, same));
            return;
        }

        LoadChatLogin();
        if (_client is null)
        {
            _client = new GgsChatClient(settings, () => new GgsConnection(), _clientChat!);
            // The lines themselves are the bot's in the console; here only what happened.
            _client.Traffic += t =>
            {
                if (t.Kind is GgsTrafficKind.Note or GgsTrafficKind.Error)
                {
                    _dispatcher.BeginInvoke(() => AddLine(t with { Text = $"Chat login: {t.Text}" }));
                }
            };
            _client.StateChanged += QueueRefresh;
        }
        else
        {
            _client.UpdateSettings(settings);
        }

        await _client.ConnectAsync();
        Refresh();
    }

    private bool CanConnectChat() => !IsChatOnline;

    [RelayCommand(CanExecute = nameof(IsChatOnline))]
    private async Task DisconnectChatAsync()
    {
        if (_client is not null)
        {
            await _client.DisconnectAsync();
        }

        Refresh();
    }

    [RelayCommand]
    private void Settings() => OpenSettings();

    [RelayCommand(CanExecute = nameof(CanSeek))]
    private void Seek()
    {
        if (!GgsMatchType.TryParse(SeekType, out _) || !GgsClock.TryParse(SeekClock, out _))
        {
            AddLine(new GgsTraffic(DateTime.UtcNow, GgsTrafficKind.Error, "Seek: the type (e.g. 8, s8, 8k, s8r20) or the clock (e.g. 05:00//02:00) is not valid."));
            return;
        }

        _session?.Bot.Seek(SeekType, SeekClock, SeekOpponent);
        _saved.Ggs.SeekType = SeekType;
        _saved.Ggs.SeekClock = SeekClock;
        SaveSettings();
    }

    // No new games while the book learns the last ones or a tournament goes on.
    private bool CanSeek() => Status == GgsStatus.Ready && _session?.Bot is { LearningStatus: null, CurrentTournament: null };

    [RelayCommand]
    private void MoveNow() => _session?.Bot.MoveNow();

    [RelayCommand]
    private void Accept(RequestItem? item)
    {
        if (item is not null)
        {
            _session?.Bot.AcceptRequest(item.Id);
        }
    }

    [RelayCommand]
    private void Decline(RequestItem? item)
    {
        if (item is null)
        {
            return;
        }

        if (item.IsOurs)
        {
            _session?.Bot.SendCommand($"tell /os cancel {item.Id}");
        }
        else
        {
            _session?.Bot.DeclineRequest(item.Id);
        }
    }

    [RelayCommand]
    private void OpenGamesFolder() => OpenFolder(Path.Combine(AppPaths.DataFolder, "games"));

    [RelayCommand]
    private void OpenDataFolder() => OpenFolder(AppPaths.DataFolder);

    partial void OnAutoAcceptChanged(bool value)
    {
        _saved.Ggs.AutoAccept = value;
        SaveSettings();
        _session?.Bot.UpdateSettings(_saved.Ggs);
    }

    partial void OnStatusChanged(GgsStatus value)
    {
        Console.IsOnline = IsOnline;
        DisconnectCommand.NotifyCanExecuteChanged();
        if (value == GgsStatus.Ready)
        {
            // Every login, whichever page is open: new opponents are found and their data fetched.
            _session?.Bot.RefreshPlayers(GgsPlayersRefresh.Start);
        }
        else if (value == GgsStatus.Disconnected)
        {
            // The settings may have another login by now.
            LoadLogin();
        }
    }

    partial void OnChatStatusChanged(GgsStatus value)
    {
        if (value == GgsStatus.Disconnected)
        {
            LoadChatLogin();
        }
    }

    private void OpenDetails(string login)
    {
        PlayerDetailsViewModel? details = _details.Find(d => d.Login == login);
        if (details is null)
        {
            details = new PlayerDetailsViewModel(login, () => _session?.Bot, Players, () => _results.Results(_session?.Bot.Login ?? _saved.Ggs.Login), Chat.Open);
            details.ShowReplay = OpenReplay;
            _details.Add(details);
        }

        ShowDetails?.Invoke(details);
    }

    private void OpenReplay(GgsMatchResult match) => ShowReplay?.Invoke(ReplayViewModel.Ggs(match, _replays.LoadAsync));

    /// <summary>The window about a player was closed.</summary>
    public void CloseDetails(PlayerDetailsViewModel details) => _details.Remove(details);

    /// <summary>Logs out and stops the session; safe to wait for on the UI thread (it never resumes there).</summary>
    public async ValueTask DisposeAsync()
    {
        _clock.Stop();
        await FlipSight.DisposeAsync().ConfigureAwait(false);
        await Task.WhenAll(_session?.Bot.DisconnectAsync() ?? Task.CompletedTask, _client?.DisconnectAsync() ?? Task.CompletedTask).ConfigureAwait(false);
        await CloseSessionAsync().ConfigureAwait(false);
        if (_client is { } client)
        {
            await client.DisposeAsync().ConfigureAwait(false);
        }
    }

    private bool OpenSettings()
    {
        SavedSettings? edited = EditSettings?.Invoke(_saved);
        if (edited is null)
        {
            return false;
        }

        _saved = edited;
        AutoAccept = _saved.Ggs.AutoAccept;
        SeekType = _saved.Ggs.SeekType;
        SeekClock = _saved.Ggs.SeekClock;
        SaveSettings();
        _session?.Bot.UpdateSettings(_saved.Ggs);
        if (_session is not null && Status != GgsStatus.Disconnected
            && _sessionKey != (_saved.Ggs.Login, _saved.Ggs.HashBits, _saved.Ggs.LearnFromGames))
        {
            AddLine(new GgsTraffic(DateTime.UtcNow, GgsTrafficKind.Note, "The login, hash size and learning settings apply from the next Connect."));
        }

        _client?.UpdateSettings(_saved.Ggs);
        if (IsChatOnline && _client!.Login != _saved.Ggs.ChatLogin)
        {
            AddLine(new GgsTraffic(DateTime.UtcNow, GgsTrafficKind.Note, "The new chat login applies from the next Connect chat."));
        }

        LoadLogin();
        return true;
    }

    /// <summary>Each login has its own conversations and results; a running session keeps the login it connected with.</summary>
    private void LoadLogin()
    {
        LoadChatLogin();
        string login = _saved.Ggs.Login;
        if (login == _loadedLogin || Status != GgsStatus.Disconnected)
        {
            Chat.Update();
            Results.Update();
            return;
        }

        _loadedLogin = login;
        _chat = login.Length == 0 ? new GgsChatStore() : LoadChat(login);
        if (_results.Import(AppPaths.GamesList, login) is > 0 and var imported)
        {
            AddLine(new GgsTraffic(DateTime.UtcNow, GgsTrafficKind.Note, $"Added {imported} earlier {(imported == 1 ? "match" : "matches")} from games.txt to the results."));
        }

        Chat.Update();
        Results.Update();
    }

    /// <summary>The same for the chat login.</summary>
    private void LoadChatLogin()
    {
        string login = _saved.Ggs.ChatLogin;
        if (login == _loadedChatLogin || IsChatOnline)
        {
            return;
        }

        _loadedChatLogin = login;
        _clientChat = login.Length == 0 ? null : LoadChat(login);
        // It keeps the login it was made with.
        _ = _client?.DisposeAsync().AsTask();
        _client = null;
    }

    private GgsChatStore LoadChat(string login)
    {
        GgsChatStore chat = GgsChatStore.Load(AppPaths.ChatFile(login), out string? problem);
        chat.SaveFailed += error => _dispatcher.BeginInvoke(() => AddLine(new GgsTraffic(DateTime.UtcNow, GgsTrafficKind.Error, error)));
        if (problem is not null)
        {
            AddLine(new GgsTraffic(DateTime.UtcNow, GgsTrafficKind.Error, problem));
        }

        return chat;
    }

    private void SaveSettings()
    {
        if (SettingsStore.Save(_saved) is string error)
        {
            AddLine(new GgsTraffic(DateTime.UtcNow, GgsTrafficKind.Error, $"Could not save the settings: {error}"));
        }
    }

    private async Task CloseSessionAsync()
    {
        if (_session is { } session)
        {
            _session = null;
            _sessionKey = null;
            await session.DisposeAsync().ConfigureAwait(false);
        }
    }

    private void OpenFolder(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception)
        {
            AddLine(new GgsTraffic(DateTime.UtcNow, GgsTrafficKind.Error, $"Could not open {folder}: {ex.Message}"));
        }
    }

    private void QueueRefresh()
    {
        lock (_refreshLock)
        {
            if (_refreshQueued)
            {
                return;
            }

            _refreshQueued = true;
        }

        _dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            lock (_refreshLock)
            {
                _refreshQueued = false;
            }

            Refresh();
        });
    }

    private void Refresh()
    {
        GgsBot? bot = _session?.Bot;
        Status = bot?.Status ?? GgsStatus.Disconnected;
        ChatStatus = _client?.Status ?? GgsStatus.Disconnected;
        StatusText = Status switch
        {
            GgsStatus.Ready => $"Logged in as {bot!.Login}",
            GgsStatus.Connecting => "Connecting…",
            GgsStatus.LoggingIn => "Logging in…",
            GgsStatus.WaitingToReconnect => "Connection lost; reconnecting soon…",
            _ => "Not connected",
        };
        ServerText = Status == GgsStatus.Ready ? $"{_saved.Ggs.Host}:{_saved.Ggs.Port}" : null;
        SeekCommand.NotifyCanExecuteChanged();
        ConnectCommand.NotifyCanExecuteChanged();
        DisconnectCommand.NotifyCanExecuteChanged();

        _ = Players.UpdateAsync();
        Match.Update();
        Chat.Update();
        Results.Update();
        Tournaments.Update();
        _details.ForEach(d => d.Update());
        Games.Update();
        FlipSight.Update();
        Navigation.Update();

        GgsMatchMessage? match = bot?.CurrentMatch;
        HoldText = bot?.CurrentTournament is { } tournament ? $"Stello takes part in tournament {tournament} and takes no other games until it is over." : bot?.LearningStatus;
        MatchText = FlipSight.MatchText is { } flipSight ? flipSight
            : match is null ? (HoldText is null ? "No match" : $"No match — {HoldText}")
            : $"Match {match.Id}: {match.First.Name} ({match.First.Rating:0}) vs {match.Second.Name} ({match.Second.Rating:0}), "
              + $"{match.Type}{(match.Rated ? ", rated" : ", unrated")}";

        string login = bot?.Login ?? "";
        IReadOnlyList<GgsRequestMessage> requests = bot?.Requests ?? [];
        if (!requests.SequenceEqual(Requests.Select(r => r.Request)))
        {
            Requests.Clear();
            foreach (GgsRequestMessage r in requests)
            {
                Requests.Add(new RequestItem(r, r.Challenger.Name == login, r.Opponent?.Name == login || r.Opponent is null));
            }
        }
    }

    private void TickClocks()
    {
        DateTime now = DateTime.UtcNow;
        Games.Tick(now);
        FlipSight.Matches.Tick(now);
        Tournaments.Tick();
        Notice.Tick(now);
        Figures.Tick(now);
    }

    private void AddLine(GgsTraffic traffic)
    {
        Console.Add(traffic);
        if (traffic.Kind is GgsTrafficKind.Note or GgsTrafficKind.Error)
        {
            Notice.Show(traffic.Text, traffic.Kind == GgsTrafficKind.Error, DateTime.UtcNow);
        }

        if (traffic.Kind == GgsTrafficKind.Error)
        {
            // Null only for problems found while the program starts.
            Navigation?.ErrorAdded();
        }
    }
}
