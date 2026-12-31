using System.Globalization;
using System.Runtime.CompilerServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stello.FlipSight;

namespace Stello.Ggs.App.ViewModels;

/// <summary>A choice in a list on the page My bot.</summary>
public sealed record FlipSightChoice<T>(T Value, string Text);

/// <summary>What the FlipSight pages need from the rest of the app.</summary>
/// <param name="Save">Saves the settings (they are changed in place).</param>
/// <param name="Changed">The bot's state changed, on any thread: call <see cref="FlipSightViewModel.Update"/> on the UI thread.</param>
/// <param name="Post">Runs something on the UI thread.</param>
/// <param name="Add">A line for the console and the status bar (on the UI thread).</param>
/// <param name="LeaveGgs">Disconnects from GGS; returns why that isn't possible, or null.</param>
/// <param name="PauseLearning">A match starts (true) or is over: learning GGS games into the book waits for it.</param>
public sealed record FlipSightHost(
    string DataFolder,
    string? ShippedBook,
    Action Save,
    Action Changed,
    Action<Action> Post,
    Action<GgsTraffic> Add,
    Func<Task<string?>> LeaveGgs,
    Action<bool> PauseLearning)
{
    /// <summary>Null for Stello's engine.</summary>
    public Func<IGgsEngine>? Engines { get; init; }

    public FlipSightTimings? Timings { get; init; }
}

/// <summary>Play on FlipSight: the connection and the page My bot, and what the other three pages show.</summary>
public sealed partial class FlipSightViewModel : ObservableObject, IAsyncDisposable
{
    private readonly FlipSightHost _host;
    private readonly FlipSightSettings _settings;
    private readonly FlipSightResultStore _results;
    private FlipSightSession? _session;
    private (string Server, string Token) _sessionKey;
    private bool _changing;

    public FlipSightViewModel(FlipSightSettings settings, FlipSightHost host)
    {
        _host = host;
        _settings = settings;
        _results = FlipSightResultStore.Load(FlipSightSession.ResultsFile(host.DataFolder), out string? problem);
        _results.SaveFailed += error => host.Post(() => Fail(error));
        Matches = new FlipSightMatchesViewModel(() => Bot);
        Bots = new FlipSightBotsViewModel(() => Bot, Fail);
        Results = new FlipSightResultsViewModel(_results, () => Bot);
        Results.ShowReplay = Replay;
        Matches.ShowReplay = row => ReplayRow((FlipSightMatchRow)row);
        if (problem is not null)
        {
            Fail(problem);
        }

        Update();
    }

    /// <summary>Opens the window that replays a match.</summary>
    public Action<ReplayViewModel>? ShowReplay { get; set; }

    private void Replay(FlipSightRecord match) =>
        ShowReplay?.Invoke(ReplayViewModel.FlipSight(match, Bot?.Info?.Name ?? FlipSightBot.EngineName));

    /// <summary>A match of this session: the site's record of it has the clocks too.</summary>
    private void ReplayRow(FlipSightMatchRow row)
    {
        if (row.RecordIn(_results.Results()) is { } match)
        {
            Replay(match);
        }
        else
        {
            Fail("FlipSight has not sent the record of this match yet. Try again in a moment.");
        }
    }

    public FlipSightBot? Bot => _session?.Bot;

    public FlipSightMatchesViewModel Matches { get; }

    public FlipSightBotsViewModel Bots { get; }

    public FlipSightResultsViewModel Results { get; }

    /// <summary>Asks the user a question with yes or no: the title and the question.</summary>
    public Func<string, string, bool>? Confirm { get; set; }

    /// <summary>The page My bot is needed: something has to be set there.</summary>
    public event Action? SettingsNeeded;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOnline))]
    public partial FlipSightStatus Status { get; private set; }

    /// <summary>Connected, or trying to be.</summary>
    public bool IsOnline => Status is FlipSightStatus.Connecting or FlipSightStatus.Online or FlipSightStatus.Reconnecting;

    /// <summary>For the status bar, e.g. <c>Online as Stello</c>.</summary>
    [ObservableProperty]
    public partial string StatusText { get; private set; } = "";

    /// <summary>The match for the status bar; null without one.</summary>
    [ObservableProperty]
    public partial string? MatchText { get; private set; }

    /// <summary>More about the state, for the page.</summary>
    [ObservableProperty]
    public partial string Detail { get; private set; } = "";

    [ObservableProperty]
    public partial bool IsProblem { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<ResultFigure> Figures { get; private set; } = [];

    /// <summary>What the button does: a second click while leaving gives the match up.</summary>
    [ObservableProperty]
    public partial string DisconnectText { get; private set; } = "Disconnect";

    // ---- the settings; each is saved and used at once

    public static IReadOnlyList<int> ThreadChoices { get; } = [.. Enumerable.Range(1, FlipSightSettings.MaxThreads)];

    public static IReadOnlyList<FlipSightChoice<int>> HashChoices { get; } = [.. Enumerable.Range(18, 7).Select(bits => new FlipSightChoice<int>(bits, $"{(1L << bits) * 64 / (1 << 20)} MB"))];

    public static IReadOnlyList<FlipSightChoice<FlipSightChallenges>> ChallengeChoices { get; } =
    [
        new(FlipSightChallenges.None, "Off"),
        new(FlipSightChallenges.Stronger, "All bots online with a higher rating"),
        new(FlipSightChallenges.BuiltIn, "FlipSight's own bots, the weakest first"),
    ];

    public int Threads { get => Math.Clamp(_settings.Threads, 1, FlipSightSettings.MaxThreads); set => Change(() => _settings.Threads = value); }

    public int HashBits { get => _settings.HashBits; set => Change(() => _settings.HashBits = value); }

    public bool UseBook { get => _settings.UseBook; set => Change(() => _settings.UseBook = value); }

    public bool Ponder { get => _settings.Ponder; set => Change(() => _settings.Ponder = value); }

    public bool Accept { get => _settings.Accept; set => Change(() => _settings.Accept = value); }

    public FlipSightChallenges Challenges { get => _settings.Challenges; set => Change(() => _settings.Challenges = value); }

    public bool Practice { get => _settings.Practice; set => Change(() => _settings.Practice = value); }

    public bool ShowComputer { get => _settings.ShowComputer; set => Change(() => _settings.ShowComputer = value); }

    public string Server { get => _settings.Server; set => Change(() => _settings.Server = value.Trim()); }

    public bool HasToken => _settings.Token.Length > 0;

    public string TokenText => HasToken ? "A token is saved, encrypted for your Windows user." : "No token yet.";

    /// <summary>The site's page with the bots of the user: there the token is made, and the games are chosen.</summary>
    public string ManagePage => $"{FlipSightApi.DefaultServer}/en/flipsight/lab";

    /// <summary>Takes the token the user pasted; returns whether it can be one.</summary>
    public bool SaveToken(string token)
    {
        token = token.Trim();
        if (FlipSightApi.CheckToken(token) is { } problem)
        {
            Fail(problem);
            return false;
        }

        SetToken(token);
        if (IsOnline)
        {
            Say("The new token is used from the next connection.");
        }

        return true;
    }

    [RelayCommand]
    private void RemoveToken() => SetToken("");

    // ---- the connection

    [RelayCommand]
    private async Task ConnectAsync()
    {
        if (_changing)
        {
            return;
        }

        _changing = true;
        try
        {
            if (Bot is { IsLeaving: true } leaving)
            {
                leaving.Connect();
                return;
            }

            if (IsOnline)
            {
                return;
            }

            if ((FlipSightApi.CheckToken(_settings.Token) ?? FlipSightApi.CheckServer(_settings.Server)) is { } missing)
            {
                Fail(missing);
                SettingsNeeded?.Invoke();
                return;
            }

            if (await _host.LeaveGgs() is { } problem)
            {
                Fail(problem);
                return;
            }

            if (_session is not null && _sessionKey != (_settings.Server, _settings.Token))
            {
                await CloseAsync();
            }

            if (_session is null)
            {
                Open();
            }
            else
            {
                _session.Bot.UpdateSettings(_settings);
            }

            if (_session!.Bot.Connect() is { } wrong)
            {
                Fail(wrong);
            }
        }
        finally
        {
            _changing = false;
            Update();
        }
    }

    [RelayCommand]
    private async Task DisconnectAsync()
    {
        if (Bot is not { } bot)
        {
            return;
        }

        bool now = false;
        if (bot.IsLeaving)
        {
            now = Confirm?.Invoke("Disconnect", (bot.IsPlaying ? "A match is running. If Stello disconnects now, it loses the match after 30 seconds."
                : "Stello disconnects by itself in a moment. If it disconnects now and the site has just started a match, it loses that match.") + "\n\nDisconnect now?") == true;
            if (!now)
            {
                return;
            }
        }

        if (!await bot.DisconnectAsync(now))
        {
            Say(LeavingText(bot));
        }

        Update();
    }

    private static string LeavingText(FlipSightBot bot) =>
        bot.IsPlaying ? "Stello disconnects when the running match is over."
        : bot.Outstanding is { } waiting ? $"Stello disconnects when {waiting.Name} has answered the challenge."
        : "Stello takes no more matches and disconnects in a few seconds.";

    /// <summary>The program is about to close: disconnects, and asks if a match would be lost.</summary>
    /// <returns>Whether it may close.</returns>
    public async Task<bool> MayCloseAsync()
    {
        if (Bot is not { } bot || !IsOnline)
        {
            return true;
        }

        if (!bot.IsPlaying)
        {
            Task<bool> leaving = bot.LeaveAsync();
            Update();
            if (await leaving)
            {
                Update();
                return true;
            }

            if (!bot.IsPlaying && !bot.IsLeaving)
            {
                // Connected again meanwhile.
                return false;
            }
        }

        return Confirm?.Invoke("Close Stello GGS", (bot.IsPlaying ? "A match is running on FlipSight. If Stello GGS closes now, Stello loses it after 30 seconds."
            : "Stello waits for the answer to a challenge on FlipSight. If Stello GGS closes now and the other bot accepts, Stello loses the match.") + "\n\nClose anyway?") == true;
    }

    /// <summary>GGS is wanted instead: disconnects, unless a match runs. Then it returns that.</summary>
    public async Task<string?> MakeWayAsync()
    {
        if (Bot is not { } bot || !IsOnline)
        {
            return null;
        }

        if (bot.IsPlaying)
        {
            return "Stello has a match running on FlipSight. Connect to GGS when it is over.";
        }

        Task<bool> leaving = bot.LeaveAsync();
        Update();
        bool left = await leaving;
        Update();
        return left ? null
            : bot.IsPlaying ? "A match on FlipSight had just started. Connect to GGS when it is over."
            : "Stello has not left FlipSight yet. Connect to GGS when it has.";
    }

    /// <summary>The bot's state changed (call it on the UI thread).</summary>
    public void Update()
    {
        FlipSightBot? bot = Bot;
        Status = bot?.Status ?? FlipSightStatus.Disconnected;
        string name = bot?.Info?.Name ?? FlipSightBot.EngineName;
        IReadOnlyList<FlipSightMatchView> matches = bot?.Matches ?? [];
        StatusText = Status switch
        {
            FlipSightStatus.Connecting => "Connecting…",
            FlipSightStatus.Online => bot!.IsLeaving ? (matches.Count > 0 ? "Leaving after the match" : "Leaving…") : $"Online as {name}",
            FlipSightStatus.Reconnecting => "Connection lost; trying again…",
            FlipSightStatus.Refused => "Token refused",
            _ => "Not connected",
        };
        MatchText = matches.Count == 0 ? null
            : $"FlipSight: {name} vs {matches[0].Opponent}{(matches[0].OpponentRating is double r ? $" ({r.ToString("0", CultureInfo.CurrentCulture)})" : "")}, "
              + $"{FlipSightMatchRow.Minutes(matches[0].TimeLimit)} min a side{(matches[0].IsHuman ? "" : matches[0].IsRated ? ", rated" : ", unrated")}";
        DisconnectText = bot is { IsLeaving: true } ? "Disconnect now" : "Disconnect";
        IsProblem = Status is FlipSightStatus.Refused or FlipSightStatus.Reconnecting;
        Detail = Status switch
        {
            FlipSightStatus.Refused => $"FlipSight says: {bot!.Problem}. Get a new token on the bot's page and paste it here.",
            FlipSightStatus.Reconnecting => bot!.Problem ?? "",
            FlipSightStatus.Online when bot!.Info is { PlaysStandard: false } => "Standard Othello is not selected for this bot. Select it under Manage on the bot's page.",
            FlipSightStatus.Online when bot!.Info is { IsPaused: true } => "The site has paused the bot's automatic matches.",
            FlipSightStatus.Online when bot!.IsLeaving => LeavingText(bot),
            FlipSightStatus.Online when matches.Count > 0 => "Playing.",
            FlipSightStatus.Online when bot!.Outstanding is { } waiting => $"Waiting for {waiting.Name}'s answer.",
            FlipSightStatus.Online when !bot!.IsReady => "Just connected. Stello takes matches in about half a minute.",
            FlipSightStatus.Online => "Waiting for a match.",
            FlipSightStatus.Connecting => "",
            _ => "Stello plays on FlipSight or on GGS, one at a time.",
        };
        IsProblem |= Status == FlipSightStatus.Online && bot!.Info is { PlaysStandard: false };
        Figures = bot?.Info is not { } info ? [] :
        [
            new("Bot", info.Name),
            new("Rating", info.Rating is double rating ? rating.ToString("0", CultureInfo.CurrentCulture) + (info.Deviation is double d ? $" ±{d.ToString("0", CultureInfo.CurrentCulture)}" : "") : "–"),
            .. info is { Wins: int won, Losses: int lost } ? new ResultFigure[] { new("Won – drawn – lost", $"{won} – {info.Draws ?? 0} – {lost}") } : [],
            new("Automatic matches", info.AutoMatch ? "on" : "off"),
            new("Lost per move", $"{bot.MoveLoss.TotalSeconds.ToString("0.00", CultureInfo.CurrentCulture)} s"),
        ];
        Matches.Update();
        Bots.Update();
        Results.Update();
    }

    /// <summary>Disconnects at once; safe to wait for on the UI thread.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_session is { } session)
        {
            _session = null;
            await session.DisposeAsync().ConfigureAwait(false);
        }
    }

    private void Open()
    {
        var session = new FlipSightSession(_settings, _host.DataFolder, _host.ShippedBook, _results, _host.Engines, _host.Timings);
        _session = session;
        _sessionKey = (_settings.Server, _settings.Token);
        // A name before each line, because the console also shows GGS.
        session.Traffic += t => _host.Post(() => _host.Add(t with { Text = $"FlipSight: {t.Text}" }));
        session.Bot.StateChanged += _host.Changed;
        session.Bot.MatchFinished += match => _host.Post(() => Matches.MatchFinished(match));
        session.Bot.PlayingChanged += _host.PauseLearning;
        Say(session.BookNote);
    }

    private async Task CloseAsync()
    {
        if (_session is { } session)
        {
            _session = null;
            await session.DisposeAsync();
        }
    }

    private void SetToken(string token)
    {
        _settings.Token = token;
        _host.Save();
        OnPropertyChanged(nameof(HasToken));
        OnPropertyChanged(nameof(TokenText));
    }

    private void Change(Action change, [CallerMemberName] string? name = null)
    {
        change();
        OnPropertyChanged(name);
        _host.Save();
        Bot?.UpdateSettings(_settings);
    }

    private void Say(string text) => _host.Add(new GgsTraffic(DateTime.UtcNow, GgsTrafficKind.Note, $"FlipSight: {text}"));

    private void Fail(string text) => _host.Add(new GgsTraffic(DateTime.UtcNow, GgsTrafficKind.Error, $"FlipSight: {text}"));
}
