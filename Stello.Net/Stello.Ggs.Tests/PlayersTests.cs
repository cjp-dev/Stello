namespace Stello.Ggs.Tests;

/// <summary>The player list, from a session captured on skatgame.net on 2026-12-24 (real names and addresses replaced).</summary>
public class PlayersTests
{
    private static readonly string[] Online =
        ["stlcap1", "nyanyan3", "gothmog", "Rhapsody", "ohr", "scorp+", "HCyrano", "piglet", "ant", "ant+", "fly", "patzer", "viper", "OO7", "scorpion"];

    /// <summary>A bot that has replayed the captured replies to its own requests.</summary>
    internal static async Task<BotHarness> LoadedAsync(string login = "stlcap1", GgsSettings? settings = null, TimeProvider? time = null, GgsPlayerStore? players = null)
    {
        var h = new BotHarness(login, settings, time, players);
        await h.LoginAsync();
        h.Bot.RefreshPlayers(GgsPlayersRefresh.Opened);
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
        Assert.Equal([new(1471.7, 141.1), GgsRating.New, new(1398.8, 103), new(1655.5, 97)], who.Players.Select(p => p.Rating));
    }

    [Fact]
    public void The_captured_top_list_and_missing_logins_are_read()
    {
        List<object?> parsed = [.. Capture.Load("capture-top.txt").Messages().Select(GgsParser.Parse)];
        GgsTopMessage top = Assert.Single(parsed.OfType<GgsTopMessage>());
        Assert.Equal(19, top.Players.Count);
        Assert.Equal(new GgsTopEntry("scorpion", new GgsRating(1929.5, 102.5)), top.Players[0]);
        Assert.Equal(new GgsTopEntry("OlivierF", new GgsRating(2041.2, 295.2)), top.Players[12]);
        Assert.Equal(["/os zzqq9", "ggs zzqq9", "/os zzqq8 zzqq9"],
            parsed.OfType<GgsNotFoundMessage>().Select(m => $"{(m.FromOthelloService ? "/os" : "ggs")} {string.Join(' ', m.Logins)}"));
        Assert.Equal(["Forest", "hksheep", "kuroobi", "sasihara"], parsed.OfType<GgsFingerMessage>().Select(f => f.Login));
    }

    private static string Who(params string[] lines) => $"/os: who     {lines.Length}\n" + string.Join('\n', lines.Select(l => "|" + l));

    private static string Top(params string[] logins) =>
        "/os: top       1744.6@295.0      Inactive       AScore    Win   Draw   Loss 19\n"
        + string.Join('\n', logins.Select((l, i) => $"|{i + 1,5} {l,-8} 1900.5@102.5=   4.03:33:43+@101.1 +14.2  56026   2262  42186"));

    /// <summary>Both fingers of these players.</summary>
    private static void Answer(BotHarness h, string decline, params string[] logins)
    {
        foreach (string login in logins)
        {
            h.Connection.Deliver($"/os: finger {login}\n|login  : {login}\n|decline: {decline}");
        }

        h.Connection.Deliver(string.Concat(logins.Select(l => $": finger\nlogin  : {l}\nname   : about {l}\n")) + "READY");
    }

    /// <summary>Known from an earlier session: ant and fly.</summary>
    private static async Task<GgsPlayerStore> KnownAsync()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();
        h.Bot.RefreshPlayers(GgsPlayersRefresh.Opened);
        h.Connection.Deliver(Who("stello   + 1720.0@350.0", "ant      + 1219.2@ 97.3", "fly      + 1398.8@103.1"));
        Answer(h, "anti", "stello", "ant", "fly");
        Assert.False(h.Bot.IsRefreshingPlayers);
        return h.Players;
    }

    [Theory]
    [InlineData(GgsPlayersRefresh.Opened, "stello new", "stello new")]
    [InlineData(GgsPlayersRefresh.Start, "stello new topper", "stello new topper")]
    [InlineData(GgsPlayersRefresh.Full, "stello ant new topper", "stello ant new topper")]
    public async Task Only_new_opponents_are_asked_about_except_by_refresh(GgsPlayersRefresh kind, string fingers, string descriptions)
    {
        await using var h = new BotHarness(players: await KnownAsync());
        await h.LoginAsync();
        h.Bot.RefreshPlayers(kind);
        h.Bot.RefreshPlayers(kind);
        bool top = kind != GgsPlayersRefresh.Opened;
        Assert.Equal(top ? ["tell /os who 8 a", "tell /os top 8 40"] : ["tell /os who 8 a"], h.TakeSent());

        h.Connection.Deliver(Who("/ams     - 1720.0@350.0", "stello   + 1720.0@350.0", "ant      - 1300.0@ 90.0 .12", "new      + 1720.0@350.0"));
        if (top)
        {
            Assert.Empty(h.TakeSent());
            h.Connection.Deliver(Top("fly", "topper", "stello"));
        }

        Assert.Equal([$"tell /os finger {fingers}", $"finger {descriptions}"], h.TakeSent());
        Assert.True(h.Bot.IsRefreshingPlayers);
        Answer(h, "komi", fingers.Split(' '));
        Assert.False(h.Bot.IsRefreshingPlayers);
        Assert.NotNull(h.Bot.PlayersUpdated);

        Dictionary<string, GgsPlayerInfo> players = h.Bot.Players.ToDictionary(p => p.Login);
        Assert.Equal(top ? ["stello", "ant", "fly", "new", "topper"] : ["stello", "ant", "fly", "new"], h.Bot.Players.Select(p => p.Login));
        Assert.True(players["ant"] is { IsOnline: true, IsPlaying: true, IsOpen: false });
        Assert.True(players["fly"] is { IsOnline: false, IsOpen: false, Decline: "anti", Description: "about fly" });
        Assert.True(players["new"] is { IsOnline: true, IsOpen: true, Decline: "komi", Description: "about new" });
        Assert.Empty(players["new"].Ratings);
        Assert.Equal(kind == GgsPlayersRefresh.Full ? "komi" : "anti", players["ant"].Decline);
        if (top)
        {
            Assert.True(players["topper"] is { IsOnline: false, Decline: "komi" });
            Assert.Equal(1900.5, players["fly"].Ratings["8"].Rating);
        }

        if (kind != GgsPlayersRefresh.Full)
        {
            Assert.Equal(new GgsRating(1300, 90), players["ant"].Ratings["8"]);
        }

        // Now they are all known.
        h.Bot.RefreshPlayers(GgsPlayersRefresh.Opened);
        h.Connection.Deliver(Who("stello   + 1720.0@350.0", "new      + 1720.0@350.0"));
        Assert.Equal(["tell /os who 8 a", "tell /os finger stello"], h.TakeSent());
    }

    [Fact]
    public async Task A_refresh_asks_in_groups()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();
        h.Bot.RefreshPlayers(GgsPlayersRefresh.Full);
        // The top list can also be the first to arrive.
        h.Connection.Deliver(Top("p1", "p2"));
        string[] logins = ["stello", .. Enumerable.Range(1, 25).Select(i => $"p{i}")];
        h.Connection.Deliver(Who([.. logins.Select(l => $"{l,-8} + 1720.0@350.0 ->  +1.0    +0.0  -1.0 @290.2")]));
        string first = string.Join(' ', logins[..20]), second = string.Join(' ', logins[20..]);
        Assert.Equal(["tell /os who 8 a", "tell /os top 8 40", $"tell /os finger {first}", $"tell /os finger {second}", $"finger {first}", $"finger {second}"],
            h.TakeSent());
        Answer(h, "", logins);
        Assert.False(h.Bot.IsRefreshingPlayers);
    }

    [Fact]
    public async Task Players_who_are_not_found_are_not_waited_for()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();
        h.Bot.RefreshPlayers(GgsPlayersRefresh.Opened);
        h.Connection.Deliver(Who("ant      + 1720.0@350.0", "guest1   + 1720.0@350.0"));
        Answer(h, "", "stello", "ant");
        Assert.True(h.Bot.IsRefreshingPlayers);
        h.Connection.Deliver("/os: finger ERR not found: guest1");
        Assert.True(h.Bot.IsRefreshingPlayers);
        h.Connection.Deliver(": finger ERR not found: guest1\nREADY");
        Assert.False(h.Bot.IsRefreshingPlayers);
        Assert.Null(h.Bot.Players.Single(p => p.Login == "guest1").Fetched);
    }

    [Fact]
    public async Task A_refresh_without_an_answer_ends()
    {
        var time = new ManualTime();
        await using var h = new BotHarness(time: time);
        await h.LoginAsync();
        h.Bot.RefreshPlayers(GgsPlayersRefresh.Start);
        Assert.True(h.Bot.IsRefreshingPlayers);
        time.Fire(TimeSpan.FromSeconds(10));
        Assert.False(h.Bot.IsRefreshingPlayers);
        Assert.Null(h.Bot.PlayersUpdated);
        h.TakeSent();

        // No top list, and one player left before the finger: the others are shown.
        h.Bot.RefreshPlayers(GgsPlayersRefresh.Start);
        h.Connection.Deliver(Who("ant      + 1720.0@350.0", "gone     + 1720.0@350.0"));
        time.Fire(TimeSpan.FromSeconds(10));
        Assert.Equal("tell /os finger stello ant gone", h.TakeSent()[2]);
        int restarts = time.Restarts;
        Answer(h, "anti", "stello", "ant");
        Assert.True(time.Restarts > restarts);
        Assert.True(h.Bot.IsRefreshingPlayers);
        time.Fire(TimeSpan.FromSeconds(10));
        Assert.False(h.Bot.IsRefreshingPlayers);
        Assert.NotNull(h.Bot.PlayersUpdated);
        Assert.Equal(["anti", "anti", null], h.Bot.Players.Select(p => p.Decline));

        // It is asked about again.
        h.Bot.RefreshPlayers(GgsPlayersRefresh.Opened);
        h.Connection.Deliver(Who("ant      + 1720.0@350.0"));
        Assert.Equal(["tell /os who 8 a", "tell /os finger stello gone", "finger gone"], h.TakeSent());
    }

    [Fact]
    public async Task A_lost_connection_keeps_the_list_but_not_who_is_online()
    {
        await using BotHarness h = await LoadedAsync();
        Assert.All(h.Bot.Players, p => Assert.True(p.IsOnline));
        int version = h.Bot.PlayersVersion;
        Task<bool> fetch = h.Bot.FetchPlayerAsync("ant");
        h.Connection.Close();
        Assert.Equal(Online, h.Bot.Players.Select(p => p.Login));
        Assert.All(h.Bot.Players, p => Assert.True(p is { IsOnline: null, IsOpen: false }));
        Assert.NotEqual(version, h.Bot.PlayersVersion);
        Assert.Null(h.Bot.PlayersUpdated);
        Assert.False(await fetch);
        Assert.False(await h.Bot.FetchPlayerAsync("ant"));
    }

    [Fact]
    public async Task One_player_can_be_fetched()
    {
        var time = new ManualTime();
        await using var h = new BotHarness(time: time, players: await KnownAsync());
        await h.LoginAsync();
        Task<bool> fetch = h.Bot.FetchPlayerAsync("ant");
        Assert.Equal(["tell /os finger ant stello"], h.TakeSent());
        h.Connection.Deliver("/os: finger ant\n|login  : ant\n|decline: size!=8");
        Assert.False(fetch.IsCompleted);
        h.Connection.Deliver("/os: finger stello\n|login  : stello\n|decline: ");
        Assert.True(await fetch);
        Assert.Equal("size!=8", h.Bot.Players.Single(p => p.Login == "ant").Decline);

        fetch = h.Bot.FetchPlayerAsync("ant");
        time.Fire(TimeSpan.FromSeconds(3));
        Assert.False(await fetch);

        fetch = h.Bot.FetchPlayerAsync("ant");
        h.Connection.Deliver("/os: finger ERR not found: ant");
        Assert.False(await fetch);
    }

    [Fact]
    public async Task A_finger_from_the_console_updates_only_known_opponents()
    {
        await using var h = new BotHarness(players: await KnownAsync());
        await h.LoginAsync();
        Answer(h, "size!=8", "ant", "stranger");
        Assert.Equal(["ant", "fly"], h.Players.Players.Select(p => p.Login));
        Assert.Equal("size!=8", h.Players.Players[0].Decline);
    }

    [Fact]
    public async Task The_list_is_saved_when_a_refresh_ends()
    {
        string folder = Directory.CreateTempSubdirectory("stello-players-").FullName;
        try
        {
            string path = Path.Combine(folder, GgsPlayerStore.FileName);
            await using BotHarness h = await LoadedAsync(players: new GgsPlayerStore(path));
            IReadOnlyList<GgsSavedPlayer> saved = GgsPlayerStore.Load(path, out _).Players;
            Assert.Equal(Online[1..], saved.Select(p => p.Login));
            Assert.All(saved, p => Assert.True(p is { Fetched: not null, Name: not null, LastOnline: not null, Verified: false }));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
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
}
