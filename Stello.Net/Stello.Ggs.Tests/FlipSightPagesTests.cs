using System.Collections.Concurrent;
using Stello.Engine;
using Stello.FlipSight;
using Stello.FlipSight.LocalServer;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.Tests;

/// <summary>The FlipSight pages of the app, connected to the server on this computer.</summary>
public class FlipSightPagesTests
{
    [Fact]
    public async Task A_match_from_connecting_to_the_results()
    {
        await using Pages p = await Pages.StartAsync();
        Assert.Equal(("Not connected", false), (p.App.StatusText, p.App.HasToken));
        await p.Do(() => p.App.ConnectCommand.ExecuteAsync(null));
        Assert.Contains("token", p.Lines.Single(l => l.Kind == GgsTrafficKind.Error).Text);
        Assert.True(p.SettingsNeeded);

        Assert.False(p.App.SaveToken("two words"));
        Assert.True(p.App.SaveToken("  fsbm_stello\n"));
        await p.Do(() => p.App.ConnectCommand.ExecuteAsync(null));
        await p.Until(() => p.App.StatusText == "Online as stello" && p.App.Bots.Rows.Count > 0 && p.App.Bot!.IsReady);
        Assert.Contains(p.App.Figures, f => f is { Label: "Rating 1 min", Value: "1500 ±80" });
        Assert.Contains(p.App.Figures, f => f is { Label: "Rating 3 min", Value: "1600 ±90" });

        p.App.Bots.IsShown = true;
        FlipSightBotRow random = p.App.Bots.Rows.Single(r => r.Name == "Random"), me = p.App.Bots.Rows.Single(r => r.IsMe);
        Assert.Equal(("FlipSight", "online", null), (random.OwnerText, random.Status, random.Obstacle));
        Assert.Equal(("1500 ±80", "1600 ±90"), (me.RatingText, me.LongRatingText));
        Assert.Equal("This is Stello.", me.Obstacle);
        Assert.False(p.App.Bots.ChallengeCommand.CanExecute(me));
        Assert.True(p.App.Bots.ChallengeCommand.CanExecute(random));
        await p.Do(() => p.App.Bots.ChallengeCommand.ExecuteAsync(random));
        await p.Until(() => p.App.Matches.Rows.Count == 1);
        MatchRowBase row = p.App.Matches.Selected!;
        Assert.Equal(("stello vs Random", "1 min", 2), (row.Title, row.Type, row.Games.Count));

        await p.Until(() => !row.IsRunning && p.App.Results.Rows.Count == 1);
        FlipSightResultRow result = p.App.Results.Rows[0];
        Assert.Equal(row.Value, result.Result);
        Assert.Equal(result.Outcome, row.StateText);
        Assert.Equal(row.Value, row.Games.Sum(g => g.Value));
        Assert.Equal("1 min", Assert.Single(p.App.Results.Ratings).Key);
        Assert.Equal(("challenge", "rated", "played out", false), (result.Type, result.RatedText, result.Ending, result.HasReplay));
        Assert.Equal([true, false], p.Learning);
        Assert.DoesNotContain(p.Lines, l => l.Text.Contains("fsbm_", StringComparison.Ordinal) || l.Kind == GgsTrafficKind.Received);

        // The records are still there without a connection, and after a restart.
        var again = new FlipSightViewModel(new FlipSightSettings(), p.Host);
        Assert.Single(again.Results.Rows);
        string log = File.ReadAllText(Directory.GetFiles(Path.Combine(p.Host.DataFolder, "logs")).Single());
        Assert.Contains("move", log);
        Assert.DoesNotContain("fsbm_", log);
    }

    [Fact]
    public async Task One_server_at_a_time()
    {
        await using Pages p = await Pages.StartAsync(token: true, delay: 20);
        p.GgsBusy = "GGS is busy.";
        await p.Do(() => p.App.ConnectCommand.ExecuteAsync(null));
        Assert.False(p.App.IsOnline);
        Assert.Contains(p.Lines, l => l.Text == "FlipSight: GGS is busy.");
        Assert.Null(await p.App.MakeWayAsync());

        p.GgsBusy = null;
        await p.Do(() => p.App.ConnectCommand.ExecuteAsync(null));
        await p.Until(() => p.App.Status == FlipSightStatus.Online && p.App.Bots.Rows.Count > 0);
        Assert.Null(await p.App.MakeWayAsync());
        Assert.Equal(FlipSightStatus.Disconnected, p.App.Status);

        await p.Do(() => p.App.ConnectCommand.ExecuteAsync(null));
        await p.Until(() => p.App.Status == FlipSightStatus.Online && p.App.Bot!.IsReady);
        Assert.Null(await p.App.Bot!.ChallengeAsync(FlipSightLocalServer.RandomBot));
        await p.Until(() => p.App.Matches.Rows.Count == 1);
        Assert.Contains("match running on FlipSight", await p.App.MakeWayAsync());
        Assert.True(p.App.IsOnline);
    }

    [Fact]
    public async Task Disconnecting_waits_for_the_match_and_a_second_click_asks()
    {
        await using Pages p = await Pages.StartAsync(token: true, delay: 20);
        await p.Do(() => p.App.ConnectCommand.ExecuteAsync(null));
        await p.Until(() => p.App.Status == FlipSightStatus.Online && p.App.Bot!.IsReady);
        await p.App.Bot!.ChallengeAsync(FlipSightLocalServer.RandomBot);
        await p.Until(() => p.App.Matches.Rows.Count == 1);
        await p.Do(() => p.App.DisconnectCommand.ExecuteAsync(null));
        Assert.Equal(("Disconnect now", "Leaving after the match"), (p.App.DisconnectText, p.App.StatusText));

        // Connect takes it back.
        await p.Do(() => p.App.ConnectCommand.ExecuteAsync(null));
        Assert.Equal("Disconnect", p.App.DisconnectText);

        await p.Do(() => p.App.DisconnectCommand.ExecuteAsync(null));
        await p.Do(() => p.App.DisconnectCommand.ExecuteAsync(null));
        Assert.Equal(1, p.Asked);
        Assert.True(p.App.IsOnline);
        p.Answer = true;
        await p.Do(() => p.App.DisconnectCommand.ExecuteAsync(null));
        Assert.Equal(FlipSightStatus.Disconnected, p.App.Status);
        await p.Until(() => !p.App.Matches.Rows[0].IsRunning);
        Assert.Equal("over", p.App.Matches.Rows[0].StateText);
    }

    [Fact]
    public async Task Disconnecting_closing_and_GGS_wait_for_a_match_that_just_started()
    {
        await using Pages p = await Pages.StartAsync(token: true, delay: 5);
        Assert.True(await p.App.MayCloseAsync());
        await p.Do(() => p.App.ConnectCommand.ExecuteAsync(null));
        await p.Until(() => p.App.Bot!.IsReady);
        await p.Do(() => p.App.DisconnectCommand.ExecuteAsync(null));
        Assert.Equal(("Leaving…", "Disconnect now"), (p.App.StatusText, p.App.DisconnectText));
        Assert.Contains("in a few seconds", p.App.Detail);
        await p.Until(() => p.App.Status == FlipSightStatus.Disconnected);
        Assert.Equal(0, p.Asked);

        await p.Do(() => p.App.ConnectCommand.ExecuteAsync(null));
        await p.Until(() => p.App.Bot!.IsReady);
        Task<string?> way = p.App.MakeWayAsync();
        Assert.NotNull(p.Server.StartAutomatic("fsbm_stello"));
        Assert.Contains("had just started", await way);
        await p.Until(() => p.App.Status == FlipSightStatus.Disconnected);

        await p.Do(() => p.App.ConnectCommand.ExecuteAsync(null));
        await p.Until(() => p.App.Bot!.IsReady);
        Assert.NotNull(p.Server.StartAutomatic("fsbm_stello"));
        await p.Until(() => p.App.Bot!.IsPlaying);
        Assert.False(await p.App.MayCloseAsync());
        Assert.Equal((1, false), (p.Asked, p.App.Bot!.IsLeaving));
        await p.Until(() => !p.App.Bot!.IsPlaying);
        Assert.True(await p.App.MayCloseAsync());
        Assert.Equal((1, FlipSightStatus.Disconnected), (p.Asked, p.App.Status));
    }

    [Fact]
    public async Task Settings_are_saved_and_used_at_once()
    {
        await using Pages p = await Pages.StartAsync(token: true);
        await p.Do(() => p.App.ConnectCommand.ExecuteAsync(null));
        await p.Until(() => p.App.Status == FlipSightStatus.Online);
        p.Saved = 0;
        (p.App.Threads, p.App.Practice, p.App.Challenges) = (3, true, FlipSightChallenges.None);
        Assert.Equal(3, p.Saved);
        Assert.Equal((3, true), (p.App.Bot!.Settings.Threads, p.App.Bot.Settings.Practice));
        await p.Until(() => p.Server.EnvironmentOf("fsbm_stello")?.Contains("\"threads_total\":3", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task The_menu_follows_the_match_and_the_connection()
    {
        await using Pages p = await Pages.StartAsync(token: true, delay: 10);
        var chat = new ChatViewModel(() => null, () => new GgsChatStore(), () => new GgsSettings());
        var navigation = new NavigationViewModel(() => null, chat, new TournamentsViewModel(() => null), p.App);
        p.AfterUpdate = navigation.Update;
        NavigationSection section = navigation.Sections[1];
        Assert.Equal(["Matches", "Bots", "Results", "My bot"], section.Items.Select(i => i.Title));
        navigation.Current = AppPage.FlipSightBots;
        Assert.True(p.App.Bots.IsShown);
        await p.Do(() => p.App.ConnectCommand.ExecuteAsync(null));
        await p.Until(() => section.State == SectionState.On && p.App.Bot!.IsReady);
        await p.App.Bot!.ChallengeAsync(FlipSightLocalServer.RandomBot);
        await p.Until(() => navigation[AppPage.FlipSightMatches].Count == 1);
        Assert.Equal(AppPage.FlipSightMatches, navigation.Current);
        Assert.False(p.App.Bots.IsShown);

        // The user looks at the results: the next match doesn't take the page away.
        navigation.Current = AppPage.FlipSightResults;
        await p.Until(() => navigation[AppPage.FlipSightMatches].Count == 0);
        await p.App.Bot!.ChallengeAsync(FlipSightLocalServer.RandomBot);
        await p.Until(() => navigation[AppPage.FlipSightMatches].Count == 1);
        Assert.Equal(AppPage.FlipSightResults, navigation.Current);
    }

    [Fact]
    public void The_results_have_two_ratings_and_can_be_filtered()
    {
        var store = new FlipSightResultStore();
        store.Add([
            FlipSightStateTests.Record(1, 1_000_000, before: 1500, after: 1510), FlipSightStateTests.Record(2, 2_000_000, "loss", before: 1510, after: 1495),
            FlipSightStateTests.Record(3, 3_000_000, time: 180, before: 1500, after: 1520), FlipSightStateTests.Record(1, 4_000_000, kind: "human", name: "Someone"),
            FlipSightStateTests.Record(4, 5_000_000, "void", before: 1495, after: 1495),
        ]);
        var results = new FlipSightResultsViewModel(store, () => null);
        results.Update();
        Assert.Equal(["void", "won", "won", "lost", "won"], results.Rows.Select(r => r.Outcome));
        Assert.Equal([("1 min", 1495), ("3 min", 1520)], results.Ratings.Select(s => (s.Key, s.Points[^1].Rating)));
        Assert.Contains(results.Figures, f => f is { Label: "Won – drawn – lost", Value: "3 – 0 – 1" });
        Assert.Contains(results.Figures, f => f is { Label: "Best 1 min", Value: "1510" });
        results.SelectedKind = 2;
        Assert.Equal("Someone", Assert.Single(results.Rows).Opponent);
        results.SelectedKind = 1;
        Assert.Equal(4, results.Rows.Count);
        Assert.Equal(["", "70–58"], results.Rows.Take(2).Select(r => r.DiscsText));
        string? opened = null;
        FlipSightRecord? replayed = null;
        results.OpenPage = page => opened = page;
        results.ShowReplay = match => replayed = match;
        results.ReplayCommand.Execute(results.Rows[0]);
        Assert.Same(results.Rows[0].Match, replayed);
        Assert.Null(opened);
        results.OpenSiteCommand.Execute(results.Rows[0]);
        Assert.Equal("https://othelloclub.com/x/4", opened);
    }

    /// <summary>The app around the pages; one lock stands for the UI thread.</summary>
    private sealed class Pages : IAsyncDisposable
    {
        private readonly BlockingCollection<Action> _posted = [];

        private Pages(FlipSightLocalServer server, bool token)
        {
            Server = server;
            Host = new FlipSightHost(
                Directory.CreateTempSubdirectory("flipsight").FullName, null, () => Saved++, () => _posted.Add(Refresh), _posted.Add, Lines.Add,
                () => Task.FromResult(GgsBusy), pause => _posted.Add(() => Learning.Add(pause)))
            {
                Engines = () => new FakeEngine(),
                Timings = FlipSightHarness.Fast,
            };
            App = new FlipSightViewModel(new FlipSightSettings { Server = server.Address, Token = token ? "fsbm_stello" : "", Ponder = false }, Host)
            {
                Confirm = (_, _) =>
                {
                    Asked++;
                    return Answer;
                },
            };
            App.SettingsNeeded += () => SettingsNeeded = true;
        }

        public FlipSightLocalServer Server { get; }

        public FlipSightHost Host { get; }

        public FlipSightViewModel App { get; }

        public List<GgsTraffic> Lines { get; } = [];

        public List<bool> Learning { get; } = [];

        public string? GgsBusy { get; set; }

        public bool SettingsNeeded { get; private set; }

        public int Saved { get; set; }

        public int Asked { get; private set; }

        public bool Answer { get; set; }

        public Action? AfterUpdate { get; set; }

        public static async Task<Pages> StartAsync(bool token = false, int delay = 1) =>
            new(await FlipSightLocalServer.StartAsync(new LocalServerOptions { Delay = TimeSpan.FromMilliseconds(delay), Ping = TimeSpan.FromMilliseconds(200) }), token);

        public async Task Do(Func<Task> action)
        {
            await action();
            Run();
        }

        public async Task Until(Func<bool> condition)
        {
            DateTime end = DateTime.UtcNow.AddSeconds(20);
            for (Run(); !condition(); Run())
            {
                Assert.True(DateTime.UtcNow < end, $"Waited in vain. {App.StatusText}\n{string.Join('\n', Lines.TakeLast(15).Select(l => l.Text))}");
                await Task.Delay(5);
            }
        }

        public async ValueTask DisposeAsync()
        {
            await App.DisposeAsync();
            await Server.DisposeAsync();
            Directory.Delete(Host.DataFolder, true);
        }

        private void Refresh()
        {
            App.Update();
            AfterUpdate?.Invoke();
        }

        private void Run()
        {
            while (_posted.TryTake(out Action? action))
            {
                action();
            }
        }
    }
}
