using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.Tests;

/// <summary>The menu at the left and the notices in the status bar.</summary>
public class NavigationTests
{
    private static NavigationViewModel Open(BotHarness h, out ChatViewModel chat)
    {
        var settings = new GgsSettings();
        ChatViewModel opened = chat = new ChatViewModel(() => h.Bot, () => h.Chat, () => settings);
        var navigation = new NavigationViewModel(() => h.Bot, chat, new TournamentsViewModel(() => h.Bot));
        h.Bot.StateChanged += () =>
        {
            opened.Update();
            navigation.Update();
        };
        opened.Update();
        navigation.Update();
        return navigation;
    }

    [Fact]
    public async Task The_sections_list_the_pages_and_the_dot_shows_the_connection()
    {
        await using var h = new BotHarness();
        NavigationViewModel navigation = Open(h, out _);
        Assert.Equal(["GGS: Games Lobby Players Tournaments Results Chat Console", "FlipSight: Matches Bots Results My bot"],
            navigation.Sections.Select(s => $"{s.Title}: {string.Join(' ', s.Items.Select(i => i.Title))}"));
        NavigationSection ggs = navigation.Sections[0];
        Assert.Equal(SectionState.Off, ggs.State);

        await h.Bot.ConnectAsync();
        Assert.Equal(SectionState.Connecting, ggs.State);
        await h.LoginAsync();
        Assert.Equal(SectionState.On, ggs.State);
        Assert.Equal(SectionState.Off, navigation.Sections[1].State);

        h.Connection.Close(new IOException("lost"));
        Assert.Equal(SectionState.Connecting, ggs.State);
        await h.Bot.DisconnectAsync();
        Assert.Equal(SectionState.Off, ggs.State);
    }

    [Fact]
    public async Task Lobby_counts_the_requests_of_others()
    {
        await using var h = new BotHarness(settings: new GgsSettings { AutoAccept = false });
        await h.LoginAsync();
        NavigationViewModel navigation = Open(h, out _);
        NavigationItem lobby = navigation[AppPage.Lobby];
        Assert.False(lobby.HasCount);
        h.Connection.Deliver("/os: +  .61 1800.0 ant      05:00//02:00        8 U 1720.0 stello");
        h.Connection.Deliver("/os: +  .62 1720.0 stello   05:00//02:00        8 U 1800.0 bee");
        Assert.Equal(2, h.Bot.Requests.Count);
        Assert.Equal(1, lobby.Count);
        Assert.Equal(AppPage.Games, navigation.Current);

        h.Connection.Deliver("/os: -  .61 1800.0 ant      05:00//02:00        8 U 1720.0 stello");
        Assert.False(lobby.HasCount);
    }

    [Fact]
    public async Task A_new_match_opens_Games_once()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();
        NavigationViewModel navigation = Open(h, out _);
        navigation.ShowCommand.Execute(navigation[AppPage.Results]);
        Assert.Equal([AppPage.Results], navigation.Sections.SelectMany(s => s.Items).Where(i => i.IsSelected).Select(i => i.Page));

        h.Connection.Deliver("/os: + match .31 1720 ant 1720 stello 8 U");
        Assert.Equal(AppPage.Games, navigation.Current);
        Assert.Equal(1, navigation[AppPage.Games].Count);

        // The user may look elsewhere while the match runs.
        navigation.Current = AppPage.Console;
        navigation.Update();
        Assert.Equal(AppPage.Console, navigation.Current);

        h.Connection.Deliver("/os: - match .31 1720 ant 1720 stello 8 U +4.0");
        Assert.Equal(0, navigation[AppPage.Games].Count);
        Assert.Equal(AppPage.Console, navigation.Current);

        // GGS uses the numbers again.
        h.Connection.Deliver("/os: + match .31 1720 bee 1720 stello 8 U");
        Assert.Equal(AppPage.Games, navigation.Current);
    }

    [Fact]
    public async Task Opening_Players_asks_who_is_online()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();
        NavigationViewModel navigation = Open(h, out _);
        navigation.Current = AppPage.Results;
        Assert.Empty(h.TakeSent());
        navigation.Current = AppPage.Players;
        Assert.Equal(["tell /os who 8 a"], h.TakeSent());
    }

    [Fact]
    public async Task Chat_shows_unread_messages_until_the_page_is_open()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();
        NavigationViewModel navigation = Open(h, out ChatViewModel chat);
        h.Connection.Deliver("\nant: hello");
        Assert.Equal(1, navigation[AppPage.Chat].Count);

        // From Players or a player's window.
        chat.Open("ant");
        Assert.Equal(AppPage.Chat, navigation.Current);
        Assert.False(navigation[AppPage.Chat].HasCount);

        navigation.Current = AppPage.Games;
        h.Connection.Deliver("\nant: still there?");
        Assert.Equal(1, navigation[AppPage.Chat].Count);
    }

    [Fact]
    public async Task Console_shows_a_dot_for_errors_not_seen()
    {
        await using var h = new BotHarness();
        NavigationViewModel navigation = Open(h, out _);
        NavigationItem console = navigation[AppPage.Console];
        navigation.ErrorAdded();
        Assert.True(console.HasAlert);
        navigation.Current = AppPage.Console;
        Assert.False(console.HasAlert);
        navigation.ErrorAdded();
        Assert.False(console.HasAlert);
        navigation.Current = AppPage.Games;
        Assert.False(console.HasAlert);
    }

    [Fact]
    public void A_notice_is_shown_for_ten_seconds_and_errors_come_first()
    {
        var notice = new NoticeViewModel();
        var start = new DateTime(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc);
        notice.Show("Logged in.", isError: false, start);
        notice.Show("Send failed.", isError: true, start.AddSeconds(1));
        notice.Show("Saved.", isError: false, start.AddSeconds(2));
        Assert.Equal(("Send failed.", true), (notice.Text, notice.IsError));

        notice.Tick(start.AddSeconds(10.9));
        Assert.True(notice.IsShown);
        notice.Tick(start.AddSeconds(11));
        Assert.False(notice.IsShown);

        notice.Show("Saved.", isError: false, start.AddSeconds(12));
        Assert.Equal(("Saved.", false), (notice.Text, notice.IsError));
        notice.Show("Send failed.", isError: true, start.AddSeconds(13));
        Assert.True(notice.IsError);
        notice.Clear();
        notice.Show("Saved.", isError: false, start.AddSeconds(14));
        Assert.Equal("Saved.", notice.Text);
    }
}
