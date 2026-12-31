using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Stello.Ggs.App.ViewModels;

/// <summary>A line of the player list.</summary>
public sealed partial class PlayerRow(
    GgsPlayerInfo player,
    bool isMe,
    string accepts,
    bool isEngine,
    bool isVerified,
    Action<PlayerRow> engineChanged,
    Action<PlayerRow> verifiedChanged) : ObservableObject
{
    public GgsPlayerInfo Player { get; } = player;

    public bool IsOther { get; } = !isMe;

    public string Login => Player.Login;

    public double? Rating => Player.Ratings.GetValueOrDefault("8")?.Rating;

    public double? RandomRating => Player.Ratings.GetValueOrDefault("8r")?.Rating;

    public string RatingText => Text("8");

    public string RandomRatingText => Text("8r");

    public string Status => Player.IsOnline switch
    {
        null => "–",
        false => "offline",
        _ => Player.IsPlaying ? "playing" : Player.IsOpen ? "open" : "closed",
    };

    public string Accepts { get; } = isMe ? "" : accepts;

    public string FormulaText => Player.Decline switch
    {
        null => "The settings of this player have not arrived.",
        "" => "No decline formula: the server passes every request on. The player can still decline it.",
        _ => $"The server refuses requests that match:\n{Player.Decline}",
    } + (Player.Fetched is { } fetched ? $"\n\nFetched {fetched.ToLocalTime():g}." : "");

    public string Description => Player.Description;

    /// <summary>The user's mark; GGS itself does not say which players are programs.</summary>
    [ObservableProperty]
    public partial bool IsEngine { get; set; } = isEngine;

    /// <summary>The user has seen this opponent.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNew))]
    public partial bool IsVerified { get; set; } = isVerified;

    public bool IsNew => IsOther && !IsVerified;

    partial void OnIsEngineChanged(bool value) => engineChanged(this);

    partial void OnIsVerifiedChanged(bool value) => verifiedChanged(this);

    private string Text(string key) => Player.Ratings.GetValueOrDefault(key) is { } r
        ? string.Create(CultureInfo.CurrentCulture, $"{r.Rating:0} ±{r.Deviation:0}")
        : "–";
}

/// <summary>The Players page: the known opponents, who is online, what they accept, and challenging them.</summary>
/// <param name="store">The saved opponents, shown until there is a bot. The bot uses the same store.</param>
public sealed partial class PlayersViewModel(Func<GgsBot?> bot, GgsPlayerStore store, Func<GgsSettings> settings, Action saveSettings) : ObservableObject
{
    private int _version = -1;
    private GgsBot? _shown;
    private string _hidden = "";
    private List<PlayerRow> _all = [];

    public ObservableCollection<PlayerRow> Rows { get; } = [];

    [ObservableProperty]
    public partial bool OnlyEngines { get; set; } = settings().OnlyEngines;

    [ObservableProperty]
    public partial bool OnlyOnline { get; set; } = settings().OnlyOnline;

    [ObservableProperty]
    public partial string UpdatedText { get; set; } = "Connect to see who is online.";

    /// <summary>Asks the view to open the challenge window; returns the request or null.</summary>
    public Func<ChallengeViewModel, GgsAsk?>? EditChallenge { get; set; }

    /// <summary>Opens the window about a player.</summary>
    public Action<string>? ShowDetails { get; set; }

    /// <summary>A player's line, also when a filter hides it.</summary>
    public PlayerRow? Find(string login) => _all.Find(r => r.Login == login);

    [RelayCommand]
    private void Details(PlayerRow? row)
    {
        if (row is not null)
        {
            ShowDetails?.Invoke(row.Login);
        }
    }

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private void Refresh() => bot()?.RefreshPlayers(GgsPlayersRefresh.Full);

    private bool CanRefresh() => bot() is { Status: GgsStatus.Ready, IsRefreshingPlayers: false };

    [RelayCommand(CanExecute = nameof(CanChallenge))]
    private async Task ChallengeAsync(PlayerRow? row)
    {
        if (row is null || bot() is not { } current)
        {
            return;
        }

        // The saved data can be old, so the window opens with what GGS says now.
        bool arrived = await current.FetchPlayerAsync(row.Login);
        if (current.Status != GgsStatus.Ready)
        {
            return;
        }

        IReadOnlyList<GgsPlayerInfo> players = current.Players;
        GgsPlayerInfo player = players.FirstOrDefault(p => p.Login == row.Login) ?? row.Player;
        GgsPlayerInfo? me = players.FirstOrDefault(p => p.Login == current.Login);
        string? warning = arrived ? null
            : player.Fetched is { } fetched ? $"GGS did not send {player.Login}'s current settings; these are from {fetched.ToLocalTime():g}."
            : $"GGS did not send {player.Login}'s settings, so Stello can't check the request.";
        if (EditChallenge?.Invoke(new ChallengeViewModel(player, me, settings(), current.IsRegistered, warning)) is { } ask)
        {
            settings().SeekType = ask.Type.ToString();
            settings().SeekClock = ask.AskerClock!.ToString();
            saveSettings();
            current.Challenge(ask);
        }
    }

    // The server refuses requests to players who are closed or busy, and Stello plays one match at a time.
    private bool CanChallenge(PlayerRow? row) =>
        row is { IsOther: true, Player.IsOpen: true } && bot() is { Status: GgsStatus.Ready, IsPlaying: false, LearningStatus: null, CurrentTournament: null };

    /// <summary>The bot's state changed.</summary>
    public async Task UpdateAsync()
    {
        RefreshCommand.NotifyCanExecuteChanged();
        ChallengeCommand.NotifyCanExecuteChanged();
        GgsBot? current = bot();
        bool refreshing = current?.IsRefreshingPlayers ?? false;
        ShowSummary();
        int version = current?.PlayersVersion ?? store.Version;
        if (refreshing || (version == _version && current == _shown && settings().ChatLogin == _hidden))
        {
            return;
        }

        _version = version;
        _shown = current;
        _hidden = settings().ChatLogin;
        // The chat login takes no games, so it is no opponent.
        IReadOnlyList<GgsPlayerInfo> players =
            [.. (current?.Players ?? store.Players.Where(p => p.Login != settings().Login).Select(p => p.ToInfo())).Where(p => p.Login != _hidden || p.Login == current?.Login)];
        GgsPlayerInfo? me = players.FirstOrDefault(p => p.Login == current?.Login);
        // Trying the formulas takes a moment; keep it off the UI thread.
        string[] accepts = await Task.Run(() => players.Select(p => GgsAcceptance.Summarize(p, me)).ToArray());
        if (version != _version || current != _shown)
        {
            return;
        }

        string[] engines = settings().EngineLogins;
        _all = [.. players
            .Select((p, i) => new PlayerRow(p, p == me, accepts[i], engines.Contains(p.Login), store.IsVerified(p.Login), OnEngineChanged, OnVerifiedChanged))
            .OrderByDescending(r => r.Rating ?? double.MinValue)
            .ThenByDescending(r => r.RandomRating ?? double.MinValue)
            .ThenBy(r => r.Login, StringComparer.OrdinalIgnoreCase)];
        ShowRows();
        await UpdateAsync();
    }

    partial void OnOnlyEnginesChanged(bool value)
    {
        settings().OnlyEngines = value;
        saveSettings();
        ShowRows();
    }

    partial void OnOnlyOnlineChanged(bool value)
    {
        settings().OnlyOnline = value;
        saveSettings();
        ShowRows();
    }

    /// <summary>Marks the opponents shown, so a filter limits it.</summary>
    [RelayCommand(CanExecute = nameof(CanVerifyAll))]
    private void VerifyAll()
    {
        PlayerRow[] rows = [.. Rows.Where(r => r.IsNew)];
        // All at once first: the file is then written once, not for every row.
        store.SetVerified(rows.Select(r => r.Login), true);
        foreach (PlayerRow row in rows)
        {
            row.IsVerified = true;
        }
    }

    private bool CanVerifyAll() => Rows.Any(r => r.IsNew);

    private void OnVerifiedChanged(PlayerRow row)
    {
        store.SetVerified([row.Login], row.IsVerified);
        VerifyAllCommand.NotifyCanExecuteChanged();
        ShowSummary();
    }

    private void OnEngineChanged(PlayerRow row)
    {
        // Settings share the array with their clones, so replace it.
        settings().EngineLogins = [.. settings().EngineLogins.Where(l => l != row.Login), .. row.IsEngine ? (string[])[row.Login] : []];
        saveSettings();
    }

    private void ShowRows()
    {
        Rows.Clear();
        // Before the first answer it isn't known who is online, so nobody is hidden for being offline.
        foreach (PlayerRow row in _all.Where(r => !r.IsOther || ((!OnlyEngines || r.IsEngine) && (!OnlyOnline || r.Player.IsOnline != false))))
        {
            Rows.Add(row);
        }

        VerifyAllCommand.NotifyCanExecuteChanged();
    }

    private void ShowSummary()
    {
        GgsBot? current = bot();
        bool ready = current?.Status == GgsStatus.Ready;
        int others = _all.Count(r => r.IsOther), online = _all.Count(r => r is { IsOther: true, Player.IsOnline: true }), added = _all.Count(r => r.IsNew);
        string opponents = others == 1 ? "1 opponent" : $"{others} opponents";
        UpdatedText = current?.IsRefreshingPlayers == true ? "Asking GGS…"
            : current?.PlayersUpdated is { } updated ? $"{opponents}, {online} online, {added} new · updated {updated.ToLocalTime():HH:mm:ss}"
            : (others == 0 ? "" : $"{opponents}, {added} new · ") + (ready ? "Press Refresh to see who is online." : "Connect to see who is online.");
    }
}
