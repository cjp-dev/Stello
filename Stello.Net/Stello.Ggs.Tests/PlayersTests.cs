namespace Stello.Ggs.Tests;

/// <summary>The player list, from a session captured on skatgame.net on 2026-12-24 (real names and addresses replaced).</summary>
public class PlayersTests
{
    private static readonly string[] Online =
        ["stlcap1", "nyanyan3", "gothmog", "Rhapsody", "ohr", "scorp+", "HCyrano", "piglet", "ant", "ant+", "fly", "patzer", "viper", "OO7", "scorpion"];

    /// <summary>A bot that has replayed the captured replies to its own requests.</summary>
    internal static async Task<BotHarness> LoadedAsync(string login = "stlcap1", GgsSettings? settings = null)
    {
        var h = new BotHarness(login, settings);
        await h.LoginAsync();
        h.Bot.RefreshPlayers();
        foreach (GgsMessage message in Capture.Load("capture-players.txt").Messages())
        {
            h.Connection.Deliver(message);
        }

        h.TakeSent();
        return h;
    }

    [Fact]
    public async Task The_captured_players_are_listed_without_the_services()
    {
        await using BotHarness h = await LoadedAsync();
        IReadOnlyList<GgsPlayerInfo> players = h.Bot.Players;
        Assert.Equal(Online, players.Select(p => p.Login));
        Assert.False(h.Bot.IsRefreshingPlayers);
        Assert.NotNull(h.Bot.PlayersUpdated);
        Assert.All(players, p => Assert.NotNull(p.Decline));
        Assert.All(players, p => Assert.True(p.Decline == "" || p.Formula is not null, p.Decline));

        GgsPlayerInfo ant = players.Single(p => p.Login == "ant+");
        Assert.True(ant is { IsOpen: true, IsPlaying: false, Rated: true, Stored: 0 });
        Assert.Equal(new GgsRating(1471.7, 141.1), ant.Ratings["8"]);
        Assert.Equal(new GgsRating(1286.2, 219.2), ant.Ratings["8r"]);
        Assert.Equal("1-ply LOGISTELLO with 16 ply endgame-search", ant.Name);
        Assert.StartsWith("here is how I search: first I do a 1-ply search (with corner", ant.Info);

        Assert.False(players.Single(p => p.Login == "gothmog").IsOpen);
        Assert.Equal(1, players.Single(p => p.Login == "OO7").Stored);
        Assert.Equal(new GgsRating(2547.9, 25.7), players.Single(p => p.Login == "Rhapsody").Ratings["8r"]);
        Assert.Empty(players.Single(p => p.Login == "nyanyan3").Ratings);
        Assert.Equal("", players.Single(p => p.Login == "nyanyan3").Description);
    }

    [Fact]
    public void Who_lines_show_state_and_matches()
    {
        var who = (GgsWhoMessage)GgsParser.Parse(new GgsMessage("/os: who     4      change:    win    draw    loss         match(es)",
        [
            "ant+     - 1471.7@141.1 ->  +175.2  -235.3  -645.8 @279.5 .12 .15",
            "stello   - 1720.0@350.0                                    .12",
            "gone     x 1398.8@103.0 ->  +135.1  -323.9  -782.9 @289.6 .9",
            "viper    + 1655.5@ 97.0 ->  +292.7   -62.3  -417.3 @254.0 ",
        ]))!;
        Assert.Equal(["ant+", "stello", "gone", "viper"], who.Players.Select(p => p.Login));
        Assert.Equal("--x+", string.Concat(who.Players.Select(p => p.State)));
        Assert.Equal([".12", ".15"], who.Players[0].Matches);
        Assert.Equal([".12"], who.Players[1].Matches);
        Assert.Empty(who.Players[3].Matches);
    }

    [Fact]
    public async Task A_refresh_asks_in_groups_and_for_each_description_once()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();
        h.Bot.RefreshPlayers();
        h.Bot.RefreshPlayers();
        Assert.Equal(["tell /os who 8 a"], h.TakeSent());

        string[] logins = [.. Enumerable.Range(1, 25).Select(i => $"p{i}")];
        string who = "/os: who    27\n|/ams     - 1720.0@350.0 ->  +1.0    +0.0  -1.0 @290.2\n"
            + string.Join('\n', logins.Select(l => $"|{l,-8} + 1720.0@350.0 ->  +1.0    +0.0  -1.0 @290.2"));
        h.Connection.Deliver(who);
        string first = string.Join(' ', logins[..20]), second = string.Join(' ', logins[20..]);
        Assert.Equal([$"tell /os finger {first}", $"tell /os finger {second}", $"finger {first}", $"finger {second}"], h.TakeSent());

        foreach (string login in logins)
        {
            Assert.True(h.Bot.IsRefreshingPlayers);
            h.Connection.Deliver($"/os: finger {login}\n|login  : {login}\n|decline: ");
        }

        Assert.False(h.Bot.IsRefreshingPlayers);
        h.Connection.Deliver(": finger\nlogin  : p1\nname   : One\n: finger\nlogin  : p2\nname   : \ninfo   : two\nREADY");
        Assert.Equal("One", h.Bot.Players[0].Description);
        Assert.Equal("two", h.Bot.Players[1].Description);

        h.Bot.RefreshPlayers();
        h.Connection.Deliver(who);
        Assert.Equal(["tell /os who 8 a", $"tell /os finger {first}", $"tell /os finger {second}", $"finger {string.Join(' ', logins[2..22])}", $"finger {string.Join(' ', logins[22..])}"],
            h.TakeSent());
    }

    [Fact]
    public async Task A_refresh_without_an_answer_ends()
    {
        var time = new ManualTime();
        await using var h = new BotHarness(time: time);
        await h.LoginAsync();
        h.Bot.RefreshPlayers();
        Assert.True(h.Bot.IsRefreshingPlayers);
        time.Fire(TimeSpan.FromSeconds(10));
        Assert.False(h.Bot.IsRefreshingPlayers);
        Assert.Null(h.Bot.PlayersUpdated);

        // One player left before the finger: the others are shown.
        h.Bot.RefreshPlayers();
        h.Connection.Deliver("/os: who     2\n|ant      + 1720.0@350.0\n|gone     + 1720.0@350.0");
        h.Connection.Deliver("/os: finger ant\n|login  : ant\n|decline: anti");
        time.Fire(TimeSpan.FromSeconds(10));
        Assert.False(h.Bot.IsRefreshingPlayers);
        Assert.NotNull(h.Bot.PlayersUpdated);
        Assert.Equal(["anti", null], h.Bot.Players.Select(p => p.Decline));
    }

    [Fact]
    public async Task A_lost_connection_empties_the_list()
    {
        await using BotHarness h = await LoadedAsync();
        int version = h.Bot.PlayersVersion;
        h.Connection.Close();
        Assert.Empty(h.Bot.Players);
        Assert.NotEqual(version, h.Bot.PlayersVersion);
    }

    [Fact]
    public void Engine_marks_and_the_formula_are_saved_and_cloned()
    {
        var settings = new GgsSettings { EngineLogins = ["ant+"], OnlyEngines = true, DeclineFormula = "anti" };
        GgsSettings clone = settings.Clone();
        clone.EngineLogins = [.. clone.EngineLogins, "fly"];
        Assert.Equal(["ant+"], settings.EngineLogins);

        var loaded = System.Text.Json.JsonSerializer.Deserialize<GgsSettings>(System.Text.Json.JsonSerializer.Serialize(clone))!;
        Assert.Equal(["ant+", "fly"], loaded.EngineLogins);
        Assert.True(loaded.OnlyEngines);
        Assert.Equal("anti", loaded.DeclineFormula);
        Assert.Null(System.Text.Json.JsonSerializer.Deserialize<GgsSettings>("{}")!.DeclineFormula);
    }

    /// <summary>Real time, but one-shot timers fire only when told to.</summary>
    private sealed class ManualTime : TimeProvider
    {
        private readonly List<(TimeSpan Due, TimerCallback Callback, object? State, ManualTimer Timer)> _timers = [];

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer();
            _timers.Add((dueTime, callback, state, timer));
            return timer;
        }

        public void Fire(TimeSpan due)
        {
            foreach (var (_, callback, state, timer) in _timers.Where(t => t.Due == due && !t.Timer.Disposed).ToList())
            {
                timer.Dispose();
                callback(state);
            }
        }

        private sealed class ManualTimer : ITimer
        {
            public bool Disposed { get; private set; }

            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose() => Disposed = true;

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
