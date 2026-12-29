using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stello.FlipSight;

namespace Stello.Ggs.App.ViewModels;

/// <summary>A page of the main window.</summary>
public enum AppPage
{
    Games,
    Lobby,
    Players,
    Tournaments,
    Results,
    Chat,
    Console,
    FlipSightMatches,
    FlipSightBots,
    FlipSightResults,
    FlipSightBot,
}

/// <summary>The dot at a section's title.</summary>
public enum SectionState
{
    Off,
    Connecting,
    On,
}

/// <summary>A line of the menu.</summary>
public sealed partial class NavigationItem(AppPage page, string title) : ObservableObject
{
    public AppPage Page { get; } = page;

    public string Title { get; } = title;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>What waits there or goes on there; 0 shows no number.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCount))]
    public partial int Count { get; set; }

    public bool HasCount => Count > 0;

    /// <summary>Something went wrong that the user hasn't seen.</summary>
    [ObservableProperty]
    public partial bool HasAlert { get; set; }
}

/// <summary>A part of the menu: one server and its pages.</summary>
public sealed partial class NavigationSection(string title, params NavigationItem[] items) : ObservableObject
{
    public string Title { get; } = title;

    public IReadOnlyList<NavigationItem> Items { get; } = items;

    [ObservableProperty]
    public partial SectionState State { get; set; }
}

/// <summary>The menu at the left: which page is shown, and what each page wants to tell.</summary>
public sealed partial class NavigationViewModel : ObservableObject
{
    private readonly Func<GgsBot?> _bot;
    private readonly ChatViewModel _chat;
    private readonly TournamentsViewModel _tournaments;
    private readonly FlipSightViewModel? _flipSight;
    private readonly NavigationSection _ggs, _flipSightSection;
    private string? _shownMatch;
    private long? _shownFlipSightMatch;

    public NavigationViewModel(Func<GgsBot?> bot, ChatViewModel chat, TournamentsViewModel tournaments, FlipSightViewModel? flipSight = null)
    {
        _bot = bot;
        _chat = chat;
        _tournaments = tournaments;
        _flipSight = flipSight;
        _ggs = new NavigationSection("GGS",
            new NavigationItem(AppPage.Games, "Games") { IsSelected = true },
            new NavigationItem(AppPage.Lobby, "Lobby"),
            new NavigationItem(AppPage.Players, "Players"),
            new NavigationItem(AppPage.Tournaments, "Tournaments"),
            new NavigationItem(AppPage.Results, "Results"),
            new NavigationItem(AppPage.Chat, "Chat"),
            new NavigationItem(AppPage.Console, "Console"));
        _flipSightSection = new NavigationSection("FlipSight",
            new NavigationItem(AppPage.FlipSightMatches, "Matches"),
            new NavigationItem(AppPage.FlipSightBots, "Bots"),
            new NavigationItem(AppPage.FlipSightResults, "Results"),
            new NavigationItem(AppPage.FlipSightBot, "My bot"));
        Sections = [_ggs, _flipSightSection];
        flipSight?.SettingsNeeded += () => Current = AppPage.FlipSightBot;
        chat.Opened += () => Current = AppPage.Chat;
        chat.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ChatViewModel.Unread))
            {
                this[AppPage.Chat].Count = chat.Unread;
            }
        };
    }

    public IReadOnlyList<NavigationSection> Sections { get; }

    [ObservableProperty]
    public partial AppPage Current { get; set; }

    public NavigationItem this[AppPage page] => Sections.SelectMany(s => s.Items).First(i => i.Page == page);

    [RelayCommand]
    private void Show(NavigationItem? item)
    {
        if (item is not null)
        {
            Current = item.Page;
        }
    }

    /// <summary>An error was written to the console.</summary>
    public void ErrorAdded() => this[AppPage.Console].HasAlert = Current != AppPage.Console;

    /// <summary>The bot's state changed.</summary>
    public void Update()
    {
        GgsBot? bot = _bot();
        _ggs.State = bot?.Status switch
        {
            GgsStatus.Ready => SectionState.On,
            null or GgsStatus.Disconnected => SectionState.Off,
            _ => SectionState.Connecting,
        };

        string? match = bot?.CurrentMatch?.Id;
        // Not from the page of the tournament the match belongs to: there would be a jump in every round.
        if (match is not null && match != _shownMatch && !(bot!.CurrentMatch is { IsTournament: true } && Current == AppPage.Tournaments))
        {
            Current = AppPage.Games;
        }

        _shownMatch = match;
        this[AppPage.Games].Count = match is null ? 0 : 1;
        this[AppPage.Lobby].Count = bot?.Requests.Count(r => r.Challenger.Name != bot.Login) ?? 0;
        this[AppPage.Tournaments].Count = _tournaments.OpenCount;
        this[AppPage.Chat].Count = _chat.Unread;
        UpdateFlipSight();
    }

    private void UpdateFlipSight()
    {
        FlipSightBot? bot = _flipSight?.Bot;
        _flipSightSection.State = bot?.Status switch
        {
            FlipSightStatus.Online => SectionState.On,
            FlipSightStatus.Connecting or FlipSightStatus.Reconnecting => SectionState.Connecting,
            _ => SectionState.Off,
        };
        IReadOnlyList<FlipSightMatchView> matches = bot?.Matches ?? [];
        long? match = matches.Count > 0 ? matches[0].Id : null;
        if (match is not null && match != _shownFlipSightMatch)
        {
            // Automatic matches can follow each other all day: only the first one after another page brings its boards up.
            Current = Current is AppPage.FlipSightResults or AppPage.FlipSightBot && _shownFlipSightMatch is not null ? Current : AppPage.FlipSightMatches;
        }

        _shownFlipSightMatch = match ?? _shownFlipSightMatch;
        this[AppPage.FlipSightMatches].Count = matches.Count;
        this[AppPage.FlipSightBot].HasAlert = bot?.Status == FlipSightStatus.Refused;
    }

    partial void OnCurrentChanged(AppPage value)
    {
        foreach (NavigationItem item in Sections.SelectMany(s => s.Items))
        {
            item.IsSelected = item.Page == value;
        }

        if (value == AppPage.Players)
        {
            _bot()?.RefreshPlayers(GgsPlayersRefresh.Opened);
        }

        if (value == AppPage.Console)
        {
            this[AppPage.Console].HasAlert = false;
        }

        _chat.IsShown = value == AppPage.Chat;
        _tournaments.IsShown = value == AppPage.Tournaments;
        _flipSight?.Bots.IsShown = value == AppPage.FlipSightBots;
    }
}
