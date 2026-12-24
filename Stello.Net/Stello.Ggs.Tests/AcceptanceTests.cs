using Xunit.Abstractions;

namespace Stello.Ggs.Tests;

public class AcceptanceTests(ITestOutputHelper output)
{
    private static readonly GgsClock FiveMinutes = GgsClock.Parse("05:00//02:00");

    private static GgsPlayerInfo Player(string decline, params (string Key, GgsRating Rating)[] ratings) =>
        new("bob") { Decline = decline, Stored = 0, IsOpen = true, Ratings = ratings.ToDictionary(r => r.Key, r => r.Rating) };

    private static readonly GgsPlayerInfo Me = new("stello") { Decline = "", Stored = 0 };

    [Fact]
    public async Task Every_captured_player_has_a_summary()
    {
        await using BotHarness h = await PlayersTests.LoadedAsync();
        IReadOnlyList<GgsPlayerInfo> players = h.Bot.Players;
        GgsPlayerInfo me = players.Single(p => p.Login == "stlcap1");
        var summaries = players.ToDictionary(p => p.Login, p => GgsAcceptance.Summarize(p, me));
        foreach ((string login, string summary) in summaries)
        {
            output.WriteLine($"{login,-9} {summary}");
        }

        const string Usual = "8, 8k, s8r14–20, 8kr14–20 · 01:00–30:00";
        Assert.Equal(Usual + " · rated only", summaries["ant+"]);
        Assert.Equal(Usual, summaries["ant"]);
        // A narrow win against a new player (1720) would cost these two rating points.
        Assert.Equal("nothing at your rating; stronger players: s8r16–20 · from 03:20 · rated only", summaries["piglet"]);
        Assert.Equal("nothing at your rating; stronger players: s8r14–20 · from 01:00 · rated only", summaries["Rhapsody"]);
        GgsPlayerInfo strong = me with { Ratings = players.Single(p => p.Login == "Rhapsody").Ratings };
        Assert.Equal("s8r16–20 · from 03:20 · rated only", GgsAcceptance.Summarize(players.Single(p => p.Login == "piglet"), strong));
        Assert.Equal("nothing", summaries["HCyrano"]);
        Assert.Equal("8, s8, 8k, s8rn, 8krn", summaries["ohr"]);
        // It has a stored game, but not with a player who has none.
        Assert.Equal(Usual + " · rated only", summaries["OO7"]);
    }

    [Fact]
    public async Task Suggestions_pass_the_check_and_stay_near_the_preference()
    {
        await using BotHarness h = await PlayersTests.LoadedAsync();
        GgsPlayerInfo me = h.Bot.Players.Single(p => p.Login == "stlcap1");
        GgsPlayerInfo strong = me with { Ratings = h.Bot.Players.Single(p => p.Login == "Rhapsody").Ratings };
        foreach (GgsPlayerInfo player in h.Bot.Players)
        {
            foreach (string type in (string[])["8", "s8", "8k", "s8r40"])
            {
                foreach (string clock in (string[])["05:00//02:00", "00:10//00:10", "02:00:00//02:00"])
                {
                    (GgsMatchType t, GgsClock c, bool rated) = GgsAcceptance.Suggest(player, strong, GgsMatchType.Parse(type), GgsClock.Parse(clock), true, true);
                    GgsVerdictKind kind = GgsAcceptance.Check(player, strong, new GgsAsk(t, c, c, player.Login), rated).Kind;
                    Assert.True(kind == GgsVerdictKind.Accepted || player.Login == "HCyrano", $"{player.Login} {type} {clock} -> {t} {c} {rated}");
                }
            }
        }

        GgsPlayerInfo ant = h.Bot.Players.Single(p => p.Login == "ant+");
        Assert.Equal((GgsMatchType.Parse("8"), FiveMinutes, true), GgsAcceptance.Suggest(ant, me, GgsMatchType.Parse("8"), FiveMinutes, true, true));
        // Unregistered: the same game, unrated, so that only the rating is in the way.
        Assert.Equal((GgsMatchType.Parse("8"), FiveMinutes, false), GgsAcceptance.Suggest(ant, me, GgsMatchType.Parse("8"), FiveMinutes, true, false));

        GgsPlayerInfo piglet = h.Bot.Players.Single(p => p.Login == "piglet");
        GgsVerdict verdict = GgsAcceptance.Check(piglet, me, new GgsAsk(GgsMatchType.Parse("s8r16"), FiveMinutes, FiveMinutes, "piglet"), rated: true);
        Assert.Equal(["their rating change (-6.5) is at most 0"], verdict.Reasons);
        // Even when the rating is in the way, the suggestion is a game it plays.
        Assert.Equal((GgsMatchType.Parse("s8r16"), GgsClock.Parse("05:00//02:00"), true), GgsAcceptance.Suggest(piglet, me, GgsMatchType.Parse("8"), FiveMinutes, true, true));
        Assert.Equal([GgsGameKind.SynchroRandom], GgsAcceptance.Kinds(piglet, me));
    }

    [Theory]
    // Computed with the server's own Rating::rate and RegularBoardGame::score.
    [InlineData(1, 2350.0, 29.7, 1720, 350, -6.545110)]
    [InlineData(1, 2547.9, 25.7, 1720, 350, -7.875794)]
    [InlineData(1, 1471.7, 141.1, 1720, 350, 63.223013)]
    [InlineData(-10, 1720, 350, 2350.0, 29.7, 41.365769)]
    [InlineData(1, 2350.0, 29.7, 2400, 60, 9.104134)]
    public void Rating_changes_match_the_server(double result, double r1, double d1, double r2, double d2, double expected) =>
        Assert.Equal(expected, GgsFormula.RatingChange(result, new GgsRating(r1, d1), new GgsRating(r2, d2)), 4);

    [Fact]
    public void A_formula_on_the_rating_change_depends_on_the_opponent()
    {
        // A narrow win against a much weaker player costs a strong one rating points.
        GgsPlayerInfo strong = Player("md(+1.0) <= 0.0", ("8", new GgsRating(2400, 30)));
        var ask = new GgsAsk(GgsMatchType.Parse("8"), FiveMinutes, FiveMinutes, "bob");
        GgsPlayerInfo weak = Me with { Ratings = new Dictionary<string, GgsRating> { ["8"] = new(1200, 40) } };
        GgsPlayerInfo equal = Me with { Ratings = new Dictionary<string, GgsRating> { ["8"] = new(2400, 40) } };
        GgsVerdict verdict = GgsAcceptance.Check(strong, weak, ask, rated: true);
        Assert.Equal(GgsVerdictKind.Refused, verdict.Kind);
        Assert.StartsWith("their rating change (-", Assert.Single(verdict.Reasons));
        Assert.Equal(GgsVerdictKind.Accepted, GgsAcceptance.Check(strong, equal, ask, rated: true).Kind);
        Assert.Equal(GgsVerdictKind.Unknown, GgsAcceptance.Check(strong, null, ask, rated: true).Kind);
        Assert.Equal(GgsVerdictKind.Refused, GgsAcceptance.Check(strong, equal, ask, rated: false).Kind);
        Assert.Equal(["your rating (1200) is under 1500"], GgsAcceptance.Check(Player("or < 1500.0"), weak, ask, true).Reasons);
    }

    [Fact]
    public void Settings_other_than_the_formula_count_too()
    {
        var ask = new GgsAsk(GgsMatchType.Parse("8"), FiveMinutes, FiveMinutes, "bob");
        GgsPlayerInfo unrated = Player("") with { Rated = false };
        Assert.Equal(["they don't play rated games"], GgsAcceptance.Check(unrated, Me, ask, rated: true).Reasons);
        Assert.Equal(GgsVerdictKind.Accepted, GgsAcceptance.Check(unrated, Me, ask, rated: false).Kind);
        Assert.EndsWith("unrated only", GgsAcceptance.Summarize(unrated, Me));
        Assert.Equal(GgsVerdictKind.Refused, GgsAcceptance.Check(Player("[disabled: division by zero] mt1/0 > 1"), Me, ask, false).Kind);
        Assert.Equal(GgsVerdictKind.Unknown, GgsAcceptance.Check(Player("new_word > 1"), Me, ask, false).Kind);
        Assert.Equal("depends on more than the request (see the formula)", GgsAcceptance.Summarize(Player("rnd(10) > 5"), Me));
        Assert.Equal("?", GgsAcceptance.Summarize(new GgsPlayerInfo("bob"), Me));
    }

    [Theory]
    [InlineData(true, true, true, true, true, true, true)]
    [InlineData(false, true, true, true, true, true, true)]
    [InlineData(true, false, true, true, true, true, true)]
    [InlineData(true, true, false, true, true, true, true)]
    [InlineData(true, true, true, false, true, true, true)]
    [InlineData(true, true, true, true, false, true, true)]
    [InlineData(true, true, true, true, true, false, true)]
    [InlineData(true, true, true, true, true, true, false)]
    [InlineData(false, false, false, false, true, false, false)]
    public void The_formula_from_the_settings_refuses_what_Stello_would_decline(
        bool synchro, bool komi, bool random, bool rated, bool unrated, bool equalClocks, bool stored)
    {
        var settings = new GgsSettings
        {
            AcceptSynchro = synchro, AcceptKomi = komi, AcceptRandom = random, AcceptRated = rated, AcceptUnrated = unrated,
            RequireEqualClocks = equalClocks, ResumeStoredGames = stored,
        };
        GgsPlayerInfo stello = new("stello") { Decline = GgsAcceptPolicy.ToFormula(settings), Stored = 0, Rated = true };
        Assert.NotNull(stello.Formula);
        foreach (string type in (string[])["8", "s8", "8k", "s8r16", "8kr20", "8b", "10", "8a", "s88"])
        {
            foreach ((string asker, string mine) in ((string, string)[])[("05:00//02:00", "05:00//02:00"), ("00:59//02:00", "00:59//02:00"),
                ("01:00//02:00", "01:00//02:00"), ("01:00:00//02:00", "01:00:00//02:00"), ("01:00:01//02:00", "01:00:01//02:00"), ("10:00//02:00", "05:00//02:00"), ("05:00//02:00", "10:00//02:00")])
            {
                foreach (char kind in "RU")
                {
                    GgsMatchType t = GgsMatchType.Parse(type);
                    GgsClock a = GgsClock.Parse(asker), m = GgsClock.Parse(mine);
                    var request = new GgsRequestMessage(true, ".1", new GgsPlayer("bob", 1720), a, t, kind, new GgsPlayer("stello", 1720), m);
                    bool accepted = GgsAcceptPolicy.Check(request, settings) is null;
                    GgsVerdictKind verdict = GgsAcceptance.Check(stello, null, new GgsAsk(t, a, m, "stello"), kind == 'R').Kind;
                    Assert.True(accepted == (verdict == GgsVerdictKind.Accepted), $"{type} {asker} {mine} {kind}: policy {accepted}, formula {verdict}");
                }
            }
        }
    }
}
