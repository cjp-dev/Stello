using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.Tests;

/// <summary>The Players page and the challenge window without WPF: their view models with the captured players.</summary>
public class ViewModelTests
{
    private static async Task<(PlayersViewModel Players, GgsSettings Settings, List<int> Saves)> OpenAsync(BotHarness h, GgsSettings? settings = null)
    {
        settings ??= new GgsSettings();
        var saves = new List<int>();
        var players = new PlayersViewModel(() => h.Bot, h.Players, () => settings, () => saves.Add(1));
        await players.UpdateAsync();
        return (players, settings, saves);
    }

    /// <summary>Presses Challenge… and lets GGS answer with the captured settings.</summary>
    private static async Task ChallengeAsync(BotHarness h, PlayersViewModel players, string login)
    {
        players.ChallengeCommand.Execute(players.Rows.Single(r => r.Login == login));
        Assert.Equal([$"tell /os finger {login} {h.Bot.Login}"], h.TakeSent());
        foreach (GgsMessage message in Capture.Load("capture-players.txt").Messages()
            .Where(m => GgsParser.Parse(m) is GgsFingerMessage f && (f.Login == login || f.Login == h.Bot.Login)))
        {
            h.Connection.Deliver(message);
        }

        await players.ChallengeCommand.ExecutionTask!;
    }

    [Fact]
    public async Task The_list_is_sorted_by_rating_with_unrated_players_last()
    {
        await using BotHarness h = await PlayersTests.LoadedAsync();
        (PlayersViewModel players, _, _) = await OpenAsync(h);
        Assert.Equal(["piglet", "OO7", "scorpion", "ohr", "patzer", "viper", "scorp+", "HCyrano", "ant+", "fly", "ant", "Rhapsody", "gothmog", "nyanyan3", "stlcap1"],
            players.Rows.Select(r => r.Login));
        Assert.StartsWith("14 opponents, 14 online, 14 new · updated", players.UpdatedText);

        PlayerRow ant = players.Rows.Single(r => r.Login == "ant+");
        Assert.Equal("1472 ±141", ant.RatingText);
        Assert.Equal("open", ant.Status);
        Assert.EndsWith("rated only", ant.Accepts);
        Assert.Contains("| !rated", ant.FormulaText);
        Assert.True(players.ChallengeCommand.CanExecute(ant));
        Assert.False(players.ChallengeCommand.CanExecute(players.Rows.Single(r => r.Login == "gothmog")));
        Assert.False(players.ChallengeCommand.CanExecute(players.Rows.Single(r => r.Login == "stlcap1")));
        Assert.False(players.ChallengeCommand.CanExecute(null));

        h.Connection.Deliver("/os: + match .31 1720 ant 1720 stlcap1 8 U");
        Assert.False(players.ChallengeCommand.CanExecute(ant));
    }

    [Fact]
    public async Task The_chat_login_is_no_opponent()
    {
        await using BotHarness h = await PlayersTests.LoadedAsync();
        (PlayersViewModel players, GgsSettings settings, _) = await OpenAsync(h);
        settings.ChatLogin = "ant";
        await players.UpdateAsync();
        Assert.DoesNotContain(players.Rows, r => r.Login == "ant");
        Assert.StartsWith("13 opponents", players.UpdatedText);
        settings.ChatLogin = "";
        await players.UpdateAsync();
        Assert.Contains(players.Rows, r => r.Login == "ant");
    }

    [Fact]
    public async Task Engine_marks_are_saved_and_filter_the_list()
    {
        await using BotHarness h = await PlayersTests.LoadedAsync();
        (PlayersViewModel players, GgsSettings settings, List<int> saves) = await OpenAsync(h, new GgsSettings { EngineLogins = ["fly", "away"] });
        players.Rows.Single(r => r.Login == "ant+").IsEngine = true;
        Assert.Equal(["fly", "away", "ant+"], settings.EngineLogins);
        players.OnlyEngines = true;
        Assert.Equal(["ant+", "fly", "stlcap1"], players.Rows.Select(r => r.Login));
        players.Rows.Single(r => r.Login == "fly").IsEngine = false;
        Assert.Equal(["away", "ant+"], settings.EngineLogins);
        Assert.True(settings.OnlyEngines);
        Assert.Equal(3, saves.Count);

        // The next session shows the same.
        (players, _, _) = await OpenAsync(h, settings);
        Assert.Equal(["ant+", "stlcap1"], players.Rows.Select(r => r.Login));
    }

    [Fact]
    public async Task Refresh_shows_its_progress_and_a_lost_connection_keeps_the_list()
    {
        await using BotHarness h = await PlayersTests.LoadedAsync();
        (PlayersViewModel players, _, _) = await OpenAsync(h);
        players.RefreshCommand.Execute(null);
        await players.UpdateAsync();
        Assert.Equal("Asking GGS…", players.UpdatedText);
        Assert.False(players.RefreshCommand.CanExecute(null));
        Assert.Equal(15, players.Rows.Count);

        h.Connection.Close();
        await players.UpdateAsync();
        Assert.Equal(15, players.Rows.Count);
        Assert.All(players.Rows, r => Assert.Equal("–", r.Status));
        Assert.All(players.Rows, r => Assert.False(players.ChallengeCommand.CanExecute(r)));
        Assert.Equal("14 opponents, 14 new · Connect to see who is online.", players.UpdatedText);
    }

    [Fact]
    public async Task An_unregistered_login_sees_that_only_the_rating_is_in_the_way()
    {
        await using BotHarness h = await PlayersTests.LoadedAsync();
        h.Connection.Deliver("/os: ERR you are not registered.");
        (PlayersViewModel players, _, _) = await OpenAsync(h);
        ChallengeViewModel? shown = null;
        players.EditChallenge = c => { shown = c; return null; };
        await ChallengeAsync(h, players, "ant+");

        Assert.NotNull(shown);
        Assert.False(shown.HasWarning);
        Assert.False(shown.CanSend);
        Assert.False(shown.Rated);
        Assert.Equal("ant+ refuses this automatically because the game is unrated. It would fit as a rated game, once Stello's login is registered.", shown.Verdict);
        Assert.Empty(h.TakeSent());
    }

    [Fact]
    public async Task A_challenge_is_checked_while_it_is_edited_and_then_sent()
    {
        await using BotHarness h = await PlayersTests.LoadedAsync();
        (PlayersViewModel players, GgsSettings settings, _) = await OpenAsync(h);
        players.EditChallenge = c =>
        {
            Assert.True(c is { CanSend: true, Rated: true, Initial: "05:00", Extension: "02:00" });
            Assert.Equal(GgsGameKind.Standard, c.Kind.Kind);
            Assert.Equal([true, false, true, true, true], c.Kinds.Select(k => k.IsAccepted));
            Assert.Equal(5, c.Kinds.Select(k => k.Description).Distinct().Count());

            c.Initial = "0";
            Assert.False(c.CanSend);
            Assert.Null(c.Ask);
            c.Initial = "45:00";
            Assert.Contains("your initial time (45:00) is over 30:00", c.Verdict);
            c.Initial = "10:00";
            Assert.True(c.CanSend);
            c.Kind = c.Kinds.Single(k => k.Kind == GgsGameKind.Synchro);
            Assert.False(c.CanSend);
            c.Kind = c.Kinds.Single(k => k.Kind == GgsGameKind.SynchroRandom);
            Assert.True(c is { CanSend: true, IsRandom: true, CanChooseColor: false });
            c.Discs = "24";
            Assert.Contains("the number of random discs (24) is over 20", c.Verdict);
            c.Discs = "18";
            return c.Ask;
        };
        await ChallengeAsync(h, players, "ant+");
        Assert.Equal(["tell /os ask s8r18 10:00//02:00 ant+"], h.TakeSent());
        Assert.Equal(("s8r18", "10:00//02:00"), (settings.SeekType, settings.SeekClock));
    }

    [Fact]
    public async Task Every_captured_player_can_be_opened()
    {
        await using BotHarness h = await PlayersTests.LoadedAsync();
        (PlayersViewModel players, GgsSettings settings, _) = await OpenAsync(h);
        foreach (PlayerRow row in players.Rows)
        {
            var challenge = new ChallengeViewModel(row.Player, players.Rows.Single(r => !r.IsOther).Player, settings, registered: true);
            // HCyrano refuses everything; a new login's rating is too low for piglet and Rhapsody.
            Assert.True(challenge.CanSend == row.Login is not ("HCyrano" or "piglet" or "Rhapsody"), $"{row.Login}: {challenge.Verdict}");
            if (row.Login == "HCyrano")
            {
                Assert.Equal("HCyrano refuses this automatically because every request is refused.", challenge.Verdict);
            }
        }
    }

    [Fact]
    public async Task New_opponents_are_marked_until_verified()
    {
        await using BotHarness h = await PlayersTests.LoadedAsync();
        (PlayersViewModel players, GgsSettings settings, _) = await OpenAsync(h, new GgsSettings { EngineLogins = ["ant", "ant+"] });
        Assert.All(players.Rows, r => Assert.Equal(r.IsOther, r.IsNew));

        PlayerRow fly = players.Rows.Single(r => r.Login == "fly");
        var changed = new List<string?>();
        fly.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        fly.IsVerified = true;
        Assert.Contains(nameof(PlayerRow.IsNew), changed);
        Assert.False(fly.IsNew);
        Assert.True(h.Players.IsVerified("fly"));
        Assert.StartsWith("14 opponents, 14 online, 13 new", players.UpdatedText);

        // Only the opponents shown.
        players.OnlyEngines = true;
        players.VerifyAllCommand.Execute(null);
        Assert.False(players.VerifyAllCommand.CanExecute(null));
        players.OnlyEngines = false;
        Assert.True(players.VerifyAllCommand.CanExecute(null));
        Assert.Equal(["ant", "ant+", "fly"], players.Rows.Where(r => r.IsVerified).Select(r => r.Login).Order(StringComparer.Ordinal));

        fly.IsVerified = false;
        Assert.False(h.Players.IsVerified("fly"));
        players.VerifyAllCommand.Execute(null);
        Assert.StartsWith("14 opponents, 14 online, 0 new", players.UpdatedText);

        // Still so after the next refresh.
        (players, _, _) = await OpenAsync(h, settings);
        Assert.DoesNotContain(players.Rows, r => r.IsNew);
    }

    [Fact]
    public async Task Offline_opponents_can_be_hidden()
    {
        await using BotHarness h = await PlayersTests.LoadedAsync();
        (PlayersViewModel players, GgsSettings settings, List<int> saves) = await OpenAsync(h);
        h.Bot.RefreshPlayers(GgsPlayersRefresh.Opened);
        h.Connection.Deliver("/os: who     2\n|ant      + 1219.2@ 97.3\n|fly      - 1398.8@103.1 .12");
        h.Connection.Deliver("/os: finger stlcap1\n|login  : stlcap1\n|decline: ");
        await players.UpdateAsync();
        Assert.StartsWith("14 opponents, 2 online", players.UpdatedText);
        Assert.Equal(("open", "playing", "offline"), (Status("ant"), Status("fly"), Status("viper")));
        Assert.False(players.ChallengeCommand.CanExecute(players.Rows.Single(r => r.Login == "viper")));

        players.OnlyOnline = true;
        Assert.Equal(["fly", "ant", "stlcap1"], players.Rows.Select(r => r.Login));
        Assert.True(settings.OnlyOnline);
        Assert.Single(saves);

        // Not known who is online: nobody is hidden.
        h.Connection.Close();
        await players.UpdateAsync();
        Assert.Equal(15, players.Rows.Count);

        string Status(string login) => players.Rows.Single(r => r.Login == login).Status;
    }

    [Fact]
    public async Task The_saved_list_is_shown_before_connecting()
    {
        await using BotHarness h = await PlayersTests.LoadedAsync();
        h.Players.SetVerified(["ant"], true);
        var settings = new GgsSettings { Login = "viper" };
        var players = new PlayersViewModel(() => null, h.Players, () => settings, () => { });
        await players.UpdateAsync();
        Assert.Equal(13, players.Rows.Count);
        Assert.DoesNotContain(players.Rows, r => r.Login is "stlcap1" or "viper");
        Assert.Equal("13 opponents, 12 new · Connect to see who is online.", players.UpdatedText);
        PlayerRow ant = players.Rows.Single(r => r.Login == "ant+");
        Assert.Equal(("1472 ±141", "–"), (ant.RatingText, ant.Status));
        Assert.Contains("Fetched ", ant.FormulaText);
        Assert.False(players.ChallengeCommand.CanExecute(ant));
        Assert.False(players.RefreshCommand.CanExecute(null));

        players = new PlayersViewModel(() => null, new GgsPlayerStore(), () => settings, () => { });
        await players.UpdateAsync();
        Assert.Empty(players.Rows);
        Assert.Equal("Connect to see who is online.", players.UpdatedText);
    }

    [Fact]
    public async Task A_challenge_uses_the_current_settings_or_says_that_they_are_old()
    {
        var time = new ManualTime();
        await using BotHarness h = await PlayersTests.LoadedAsync(time: time);
        (PlayersViewModel players, _, _) = await OpenAsync(h);
        ChallengeViewModel? shown = null;
        players.EditChallenge = c => { shown = c; return null; };
        PlayerRow ant = players.Rows.Single(r => r.Login == "ant");

        players.ChallengeCommand.Execute(ant);
        Assert.False(players.ChallengeCommand.CanExecute(ant));
        Assert.Null(shown);
        h.Connection.Deliver("/os: finger ant\n|login  : ant\n|decline: T");
        h.Connection.Deliver("/os: finger stlcap1\n|login  : stlcap1\n|decline: ");
        await players.ChallengeCommand.ExecutionTask!;
        Assert.True(shown is { HasWarning: false, CanSend: false });

        shown = null;
        players.ChallengeCommand.Execute(ant);
        time.Fire(TimeSpan.FromSeconds(3));
        await players.ChallengeCommand.ExecutionTask!;
        Assert.StartsWith("GGS did not send ant's current settings; these are from ", shown!.Warning);
        Assert.False(shown.CanSend);

        // The connection is lost while waiting: no window.
        shown = null;
        players.ChallengeCommand.Execute(ant);
        h.Connection.Close();
        await players.ChallengeCommand.ExecutionTask!;
        Assert.Null(shown);
    }
}
