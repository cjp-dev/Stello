using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stello.FlipSight;

namespace Stello.Ggs.App.ViewModels;

/// <summary>A line of the list of bots.</summary>
public sealed record FlipSightBotRow(FlipSightBotInfo Bot, bool IsMe)
{
    public string Name => Bot.Name;

    public double? Rating => Bot.Rating;

    public string RatingText => Text(Bot.Rating, Bot.Deviation);

    /// <summary>In matches of 3 minutes.</summary>
    public double? LongRating => Bot.LongRating;

    public string LongRatingText => Text(Bot.LongRating, Bot.LongDeviation);

    public string Status => !Bot.IsOnline ? "offline" : Bot.IsBusy ? "playing" : Bot.IsPaused ? "paused" : "online";

    /// <summary>Free bots first.</summary>
    public int StatusOrder => !Bot.IsOnline ? 3 : Bot.IsPaused ? 2 : Bot.IsBusy ? 1 : 0;

    public int Threads => Bot.Threads ?? 0;

    public string ThreadsText => Bot.Threads?.ToString(CultureInfo.CurrentCulture) ?? "";

    public string OwnerText => IsMe ? "you" : Bot.IsBuiltIn ? "FlipSight" : Bot.Owner ?? "";

    public string Record => Bot is { Wins: int w, Losses: int l } ? $"{w} – {Bot.Draws ?? 0} – {l}" : "";

    public int Played => (Bot.Wins ?? 0) + (Bot.Losses ?? 0) + (Bot.Draws ?? 0);

    public string About => Bot.About ?? "";

    /// <summary>The first line of it: some are long.</summary>
    public string ShortAbout => About.Split('\n', 2)[0].Trim();

    /// <summary>Why it can't be challenged at all; null when it can.</summary>
    public string? Obstacle =>
        IsMe ? "This is Stello."
        : !Bot.IsOnline ? "Offline."
        : !Bot.PlaysStandard ? "It doesn't play standard Othello."
        : !Bot.TakesChallenges ? "It takes no challenges from bots."
        : null;

    public bool CanChallenge => Obstacle is null;

    internal static string Text(double? rating, double? deviation) => rating is double r
        ? r.ToString("0", CultureInfo.CurrentCulture) + (deviation is double d ? $" ±{d.ToString("0", CultureInfo.CurrentCulture)}" : "")
        : "–";
}

/// <summary>The Bots page: who is on the site, and challenging them.</summary>
public sealed partial class FlipSightBotsViewModel(Func<FlipSightBot?> bot, Action<string> fail) : ObservableObject
{
    private (FlipSightBot?, int, long?) _shown = (null, -1, null);
    private List<FlipSightBotRow> _all = [];

    public ObservableCollection<FlipSightBotRow> Rows { get; } = [];

    [ObservableProperty]
    public partial bool OnlyOnline { get; set; } = true;

    [ObservableProperty]
    public partial string Search { get; set; } = "";

    [ObservableProperty]
    public partial string Text { get; private set; } = "Connect to see the bots.";

    /// <summary>The page is open: then the list is read again every minute.</summary>
    [ObservableProperty]
    public partial bool IsShown { get; set; }

    [RelayCommand(CanExecute = nameof(IsOnline))]
    private void Refresh() => bot()?.RefreshBots();

    private bool IsOnline() => bot()?.Status == FlipSightStatus.Online;

    [RelayCommand(CanExecute = nameof(CanChallenge))]
    private async Task ChallengeAsync(FlipSightBotRow? row)
    {
        if (row is not null && bot() is { } current && await current.ChallengeAsync(row.Bot.Id) is { } problem)
        {
            fail(problem);
        }
    }

    private bool CanChallenge(FlipSightBotRow? row) =>
        row is { CanChallenge: true } && bot() is { IsReady: true, IsPlaying: false, IsLeaving: false, Outstanding: null };

    /// <summary>The bot's state changed.</summary>
    public void Update()
    {
        FlipSightBot? current = bot();
        current?.WatchBots = IsShown;
        RefreshCommand.NotifyCanExecuteChanged();
        ChallengeCommand.NotifyCanExecuteChanged();
        var key = (current, current?.BotsVersion ?? 0, current?.Info?.Id);
        if (key != _shown)
        {
            _shown = key;
            _all = [.. (current?.Bots ?? [])
                .Select(b => new FlipSightBotRow(b, b.Id == current!.Info?.Id))
                .OrderByDescending(r => r.Rating ?? double.MinValue)
                .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)];
            ShowRows();
        }

        Text = current is null || _all.Count == 0 ? "Connect to see the bots."
            : $"{_all.Count} bots, {_all.Count(r => r.Bot.IsOnline)} online"
              + (current.BotsReadUtc is { } read ? $" · updated {read.ToLocalTime():HH:mm:ss}" : "")
              + (current.Outstanding is { } waiting ? $" · waiting for {waiting.Name}'s answer" : "");
    }

    partial void OnIsShownChanged(bool value) => Update();

    partial void OnOnlyOnlineChanged(bool value) => ShowRows();

    partial void OnSearchChanged(string value) => ShowRows();

    private void ShowRows()
    {
        string search = Search.Trim();
        Rows.Clear();
        foreach (FlipSightBotRow row in _all.Where(r => r.IsMe || !OnlyOnline || r.Bot.IsOnline)
            .Where(r => search.Length == 0 || r.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase) || r.OwnerText.Contains(search, StringComparison.CurrentCultureIgnoreCase)))
        {
            Rows.Add(row);
        }
    }
}
