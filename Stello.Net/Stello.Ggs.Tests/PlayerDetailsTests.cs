using System.Globalization;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.Tests;

/// <summary>What GGS says about one player, and the window that shows it.</summary>
public class PlayerDetailsTests
{
    private static readonly TimeSpan DetailsTimeout = TimeSpan.FromSeconds(5);

    private static void Replay(BotHarness h, Func<GgsMessage, bool>? where = null)
    {
        foreach (GgsMessage message in Capture.Load("capture-history.txt").Messages().Where(where ?? (_ => true)))
        {
            h.Connection.Deliver(message);
        }
    }

    private static (PlayerDetailsViewModel Details, PlayersViewModel Players, List<string> Chats) Open(BotHarness h, string login, GgsResultStore? results = null)
    {
        var settings = new GgsSettings();
        var chats = new List<string>();
        var players = new PlayersViewModel(() => h.Bot, h.Players, () => settings, () => { });
        return (new PlayerDetailsViewModel(login, () => h.Bot, players, () => results?.Results(h.Bot.Login) ?? [], chats.Add), players, chats);
    }

    [Fact]
    public async Task Everything_about_a_player_is_fetched()
    {
        await using var h = new BotHarness("stlcap1");
        Assert.False((await h.Bot.FetchDetailsAsync("ant")).IsComplete);
        await h.LoginAsync();
        Task<GgsPlayerDetails> fetch = h.Bot.FetchDetailsAsync("ant");
        Assert.Equal(["tell /os history ant", "tell /os finger ant", "finger ant"], h.TakeSent());
        Replay(h);
        Assert.True(fetch.IsCompleted);
        GgsPlayerDetails details = await fetch;
        Assert.True(details is { IsComplete: true, IsKnown: true });
        Assert.Equal(32, details.History!.Games.Count);
        Assert.Equal(new GgsRating(1762.1, 138.4), details.Finger!.Ratings["8r"]);
        Assert.Contains("client : +", details.Finger.Lines);
        Assert.StartsWith("1-ply LOGISTELLO — here is how I search", details.Profile!.Description);
        Assert.Contains("groups(-) : _client", details.Profile.Lines);
        Assert.DoesNotContain(details.Profile.Lines, l => l.Contains("stlcap1"));
        Assert.Empty(h.TakeSent());
    }

    [Fact]
    public async Task What_has_arrived_is_shown_when_the_time_is_up_or_the_connection_is_lost()
    {
        var time = new ManualTime();
        await using var h = new BotHarness("stlcap1", time: time);
        await h.LoginAsync();
        Task<GgsPlayerDetails> fetch = h.Bot.FetchDetailsAsync("ant");
        Replay(h, m => m.Header.StartsWith("/os: history", StringComparison.Ordinal));
        Assert.False(fetch.IsCompleted);
        time.Fire(DetailsTimeout);
        Assert.True(await fetch is { IsComplete: false, History.Games.Count: 32, Finger: null, Profile: null });

        fetch = h.Bot.FetchDetailsAsync("ant");
        h.Connection.Close();
        Assert.True(await fetch is { IsComplete: false, History: null });
    }

    [Fact]
    public async Task An_unknown_player_is_answered_at_once()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();
        Task<GgsPlayerDetails> fetch = h.Bot.FetchDetailsAsync("zzqq9");
        h.Connection.Deliver("/os: history ERR not found: zzqq9");
        h.Connection.Deliver("/os: finger ERR not found: zzqq9");
        Assert.False(fetch.IsCompleted);
        h.Connection.Deliver(": finger ERR not found: zzqq9");
        Assert.True(await fetch is { IsComplete: true, IsKnown: false });
    }

    [Fact]
    public async Task The_window_shows_the_player()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        await using BotHarness h = await PlayersTests.LoadedAsync();
        var results = new GgsResultStore();
        results.Add(new GgsMatchResult(new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc), "stlcap1", "ant", "8", 6));
        results.Add(new GgsMatchResult(new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc), "stlcap1", "OO7", "8", 6));
        (PlayerDetailsViewModel details, PlayersViewModel players, List<string> chats) = Open(h, "ant", results);
        await players.UpdateAsync();

        Task load = details.LoadAsync();
        Assert.Equal("Asking GGS…", details.LoadText);
        Assert.False(details.RefreshCommand.CanExecute(null));
        Assert.Equal("open", details.Status);
        Replay(h);
        await load;
        await players.UpdateAsync();
        details.Update();

        Assert.Equal("", details.LoadText);
        Assert.Equal("8: 1219 ±99   8r: 1762 ±138", details.RatingText);
        Assert.StartsWith("1-ply LOGISTELLO", details.Description);
        Assert.StartsWith("Accepts: 8", details.Accepts);
        Assert.Equal(32, details.Recent.Count);
        Assert.Equal(details.Recent.Select(r => r.Time).OrderDescending(), details.Recent.Select(r => r.Time));
        Assert.StartsWith("32 matches: ", details.RecentText);
        Assert.Equal("1 match: 1 won, 0 drawn, 0 lost, average +6", details.AgainstText);
        Assert.Single(details.AgainstStello);
        // The rating after the last match of each type is the current one.
        Assert.Equal([("8", 1219.2), ("8r", 1762.1)], details.Ratings.Select(s => (s.Key, s.Points[^1].Rating)));
        Assert.Equal(32, details.Ratings.Sum(s => s.Points.Count));
        Assert.Contains("Othello service", details.Profile);

        Assert.True(details.ChallengeCommand.CanExecute(null));
        ChallengeViewModel? challenge = null;
        players.EditChallenge = c => { challenge = c; return null; };
        h.TakeSent();
        details.ChallengeCommand.Execute(null);
        Assert.Equal(["tell /os finger ant stlcap1"], h.TakeSent());
        details.ChatCommand.Execute(null);
        Assert.Equal(["ant"], chats);

        Task refresh = details.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(["tell /os who 8 a", "tell /os history ant", "tell /os finger ant", "finger ant"], h.TakeSent());
        h.Connection.Close();
        await refresh;
        Assert.Equal(32, details.Recent.Count);
        Assert.Equal("Connect to see the latest matches and the profile.", details.LoadText);
        Assert.False(details.ChallengeCommand.CanExecute(null));
    }

    [Fact]
    public async Task A_player_who_is_not_in_the_list_can_be_shown()
    {
        await using var h = new BotHarness("stlcap1");
        await h.LoginAsync();
        (PlayerDetailsViewModel details, _, _) = Open(h, "zzqq9");
        Task load = details.LoadAsync();
        h.Connection.Deliver("/os: finger ERR not found: zzqq9");
        h.Connection.Deliver(": finger ERR not found: zzqq9");
        await load;
        Assert.Equal("GGS doesn't know zzqq9.", details.LoadText);
        Assert.Equal(("–", "No rated games", "Stello has not played against zzqq9 yet."), (details.Status, details.RatingText, details.AgainstText));
        Assert.False(details.ChallengeCommand.CanExecute(null));
    }

    [Fact]
    public async Task Both_lists_open_the_window()
    {
        await using BotHarness h = await PlayersTests.LoadedAsync();
        (_, PlayersViewModel players, _) = Open(h, "ant");
        await players.UpdateAsync();
        var opened = new List<string>();
        players.ShowDetails = opened.Add;
        players.DetailsCommand.Execute(players.Find("ant"));
        players.DetailsCommand.Execute(null);
        var results = new ResultsViewModel(() => new GgsResultStore(), () => "", () => null) { ShowDetails = opened.Add };
        results.DetailsCommand.Execute(new ResultRow(new GgsMatchResult(DateTime.UtcNow, "stello", "bee", "8", 2)));
        results.DetailsCommand.Execute(null);
        Assert.Equal(["ant", "bee"], opened);
    }
}
