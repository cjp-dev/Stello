using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.Tests;

/// <summary>The Players tab and the challenge window without WPF: their view models with the captured players.</summary>
public class ViewModelTests
{
    private static async Task<(PlayersViewModel Players, GgsSettings Settings, List<int> Saves)> OpenAsync(BotHarness h, GgsSettings? settings = null)
    {
        settings ??= new GgsSettings();
        var saves = new List<int>();
        var players = new PlayersViewModel(() => h.Bot, () => settings, () => saves.Add(1));
        await players.UpdateAsync();
        return (players, settings, saves);
    }

    [Fact]
    public async Task The_list_is_sorted_by_rating_with_unrated_players_last()
    {
        await using BotHarness h = await PlayersTests.LoadedAsync();
        (PlayersViewModel players, _, _) = await OpenAsync(h);
        Assert.Equal(["piglet", "OO7", "scorpion", "ohr", "patzer", "viper", "scorp+", "HCyrano", "ant+", "fly", "ant", "Rhapsody", "gothmog", "nyanyan3", "stlcap1"],
            players.Rows.Select(r => r.Login));
        Assert.StartsWith("14 players, updated", players.UpdatedText);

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
    public async Task Refresh_shows_its_progress_and_a_lost_connection_empties_the_list()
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
        Assert.Empty(players.Rows);
        Assert.StartsWith("Connect", players.UpdatedText);
    }

    [Fact]
    public async Task An_unregistered_login_sees_that_only_the_rating_is_in_the_way()
    {
        await using BotHarness h = await PlayersTests.LoadedAsync();
        h.Connection.Deliver("/os: ERR you are not registered.");
        (PlayersViewModel players, _, _) = await OpenAsync(h);
        ChallengeViewModel? shown = null;
        players.EditChallenge = c => { shown = c; return null; };
        players.ChallengeCommand.Execute(players.Rows.Single(r => r.Login == "ant+"));

        Assert.NotNull(shown);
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
        players.ChallengeCommand.Execute(players.Rows.Single(r => r.Login == "ant+"));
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
}
