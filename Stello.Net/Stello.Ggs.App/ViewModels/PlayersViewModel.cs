using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Stello.Ggs.App.ViewModels;

/// <summary>A line of the player list.</summary>
public sealed partial class PlayerRow(GgsPlayerInfo player, bool isMe, string accepts, bool isEngine, Action<PlayerRow> engineChanged) : ObservableObject
{
    public GgsPlayerInfo Player { get; } = player;

    public bool IsOther { get; } = !isMe;

    public string Login => Player.Login;

    public double? Rating => Player.Ratings.GetValueOrDefault("8")?.Rating;

    public double? RandomRating => Player.Ratings.GetValueOrDefault("8r")?.Rating;

    public string RatingText => Text("8");

    public string RandomRatingText => Text("8r");

    public string Status => Player.IsPlaying ? "playing" : Player.IsOpen ? "open" : "closed";

    public string Accepts { get; } = isMe ? "" : accepts;

    public string FormulaText => Player.Decline switch
    {
        null => "The settings of this player have not arrived.",
        "" => "No decline formula: the server passes every request on. The player can still decline it.",
        _ => $"The server refuses requests that match:\n{Player.Decline}",
    };

    public string Description => Player.Description;

    /// <summary>The user's mark; GGS itself does not say which players are programs.</summary>
    [ObservableProperty]
    public partial bool IsEngine { get; set; } = isEngine;

    partial void OnIsEngineChanged(bool value) => engineChanged(this);

    private string Text(string key) => Player.Ratings.GetValueOrDefault(key) is { } r
        ? string.Create(CultureInfo.CurrentCulture, $"{r.Rating:0} ±{r.Deviation:0}")
        : "–";
}

/// <summary>The Players tab: who is online, what they accept, and challenging them.</summary>
public sealed partial class PlayersViewModel(Func<GgsBot?> bot, Func<GgsSettings> settings, Action saveSettings) : ObservableObject
{
    private int _version = -1;
    private GgsBot? _shown;
    private List<PlayerRow> _all = [];

    public ObservableCollection<PlayerRow> Rows { get; } = [];

    [ObservableProperty]
    public partial bool OnlyEngines { get; set; } = settings().OnlyEngines;

    [ObservableProperty]
    public partial string UpdatedText { get; set; } = "Connect to see who is online.";

    /// <summary>Asks the view to open the challenge window; returns the request or null.</summary>
    public Func<ChallengeViewModel, GgsAsk?>? EditChallenge { get; set; }

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private void Refresh() => bot()?.RefreshPlayers();

    private bool CanRefresh() => bot() is { Status: GgsStatus.Ready, IsRefreshingPlayers: false };

    [RelayCommand(CanExecute = nameof(CanChallenge))]
    private void Challenge(PlayerRow? row)
    {
        if (row is null || bot() is not { } current)
        {
            return;
        }

        GgsPlayerInfo? me = _all.Find(r => !r.IsOther)?.Player;
        if (EditChallenge?.Invoke(new ChallengeViewModel(row.Player, me, settings(), current.IsRegistered)) is { } ask)
        {
            settings().SeekType = ask.Type.ToString();
            settings().SeekClock = ask.AskerClock!.ToString();
            saveSettings();
            current.Challenge(ask);
        }
    }

    // The server refuses requests to players who are closed or busy, and Stello plays one match at a time.
    private bool CanChallenge(PlayerRow? row) =>
        row is { IsOther: true, Player.IsOpen: true } && bot() is { Status: GgsStatus.Ready, IsPlaying: false, LearningStatus: null };

    /// <summary>The bot's state changed.</summary>
    public async Task UpdateAsync()
    {
        RefreshCommand.NotifyCanExecuteChanged();
        ChallengeCommand.NotifyCanExecuteChanged();
        GgsBot? current = bot();
        bool refreshing = current?.IsRefreshingPlayers ?? false;
        UpdatedText = refreshing ? "Asking GGS…"
            : current?.PlayersUpdated is { } updated ? $"{_all.Count(r => r.IsOther)} players, updated {updated.ToLocalTime():HH:mm:ss}"
            : current?.Status == GgsStatus.Ready ? "Press Refresh to see who is online." : "Connect to see who is online.";
        int version = current?.PlayersVersion ?? 0;
        if (refreshing || (version == _version && current == _shown))
        {
            return;
        }

        _version = version;
        _shown = current;
        IReadOnlyList<GgsPlayerInfo> players = current?.Players ?? [];
        GgsPlayerInfo? me = players.FirstOrDefault(p => p.Login == current?.Login);
        // Trying the formulas takes a moment; keep it off the UI thread.
        string[] accepts = await Task.Run(() => players.Select(p => GgsAcceptance.Summarize(p, me)).ToArray());
        if (version != _version || current != _shown)
        {
            return;
        }

        string[] engines = settings().EngineLogins;
        _all = [.. players
            .Select((p, i) => new PlayerRow(p, p == me, accepts[i], engines.Contains(p.Login), OnEngineChanged))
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

    private void OnEngineChanged(PlayerRow row)
    {
        // Settings share the array with their clones, so replace it.
        settings().EngineLogins = [.. settings().EngineLogins.Where(l => l != row.Login), .. row.IsEngine ? (string[])[row.Login] : []];
        saveSettings();
    }

    private void ShowRows()
    {
        Rows.Clear();
        foreach (PlayerRow row in _all.Where(r => !OnlyEngines || r.IsEngine || !r.IsOther))
        {
            Rows.Add(row);
        }
    }
}
