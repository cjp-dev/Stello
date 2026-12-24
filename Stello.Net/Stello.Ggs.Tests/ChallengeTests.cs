namespace Stello.Ggs.Tests;

public class ChallengeTests
{
    private static GgsAsk Build(GgsChallenge challenge)
    {
        Assert.True(challenge.TryBuild(out GgsAsk ask, out string error), error);
        return ask;
    }

    private static List<string> Errors(BotHarness h)
    {
        var errors = new List<string>();
        h.Bot.Traffic += t => { if (t.Kind == GgsTrafficKind.Error) errors.Add(t.Text); };
        return errors;
    }

    [Fact]
    public async Task A_challenge_sends_the_request_it_shows()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();
        var c = new GgsChallenge("ant+") { Rated = true };
        h.Bot.Challenge(Build(c));
        h.Bot.Challenge(Build(c with { Kind = GgsGameKind.SynchroRandom, Discs = "18", Increment = "00:05" }));
        h.Bot.Challenge(Build(c with { Color = 'b', SameClock = false, OpponentInitial = "01:30:00", Extension = "" }));
        h.Bot.Challenge(Build(c with { Kind = GgsGameKind.KomiRandom, Color = 'w' }));
        Assert.Equal(
            ["tell /os ask 8 05:00//02:00 ant+", "tell /os ask s8r18 05:00/00:05/02:00 ant+",
             "tell /os ask 8b 05:00//00:00 01:30:00//02:00 ant+", "tell /os ask 8kr16 05:00//02:00 ant+"],
            h.TakeSent());
    }

    [Theory]
    [InlineData(true, true, "")]
    [InlineData(true, false, "-+")]
    [InlineData(false, true, "+-")]
    [InlineData(false, false, "")]
    public async Task Rated_is_switched_only_for_the_request(bool setting, bool rated, string switches)
    {
        await using var h = new BotHarness(settings: new GgsSettings { AcceptRated = setting });
        await h.LoginAsync();
        h.Bot.Challenge(Build(new GgsChallenge("bob") { Rated = rated }));
        string[] expected = switches.Length == 0
            ? ["tell /os ask 8 05:00//02:00 bob"]
            : [$"tell /os rated {switches[0]}", "tell /os ask 8 05:00//02:00 bob", $"tell /os rated {switches[1]}"];
        Assert.Equal(expected, h.TakeSent());
    }

    [Fact]
    public async Task An_unregistered_login_never_asks_for_rated_games()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();
        h.Connection.Deliver("/os: ERR you are not registered.");
        Assert.False(h.Bot.IsRegistered);
        h.Bot.Challenge(Build(new GgsChallenge("bob") { Rated = true }));
        Assert.Equal(["tell /os ask 8 05:00//02:00 bob"], h.TakeSent());
    }

    [Fact]
    public async Task A_refused_unrated_challenge_of_a_registered_login_is_explained()
    {
        await using var h = new BotHarness();
        var notes = new List<string>();
        await h.LoginAsync();
        h.Bot.Traffic += t => { if (t.Kind == GgsTrafficKind.Note) notes.Add(t.Text); };
        h.Bot.Challenge(Build(new GgsChallenge("bob") { Rated = false }));
        h.TakeSent();
        h.Connection.Deliver("/os: ERR your request doesn't fit the opponent's formula.");
        Assert.Equal(["tell /os finger bob"], h.TakeSent());
        h.Connection.Deliver("/os: finger bob\n|login  : bob\n|rated  : +\n|stored (-) : 0\n|decline: !rated");
        Assert.Equal("bob refuses this request automatically because the game is unrated.", notes[0]);
        Assert.Contains("Tick Rated", notes[1]);
    }

    [Fact]
    public async Task No_challenge_during_a_match()
    {
        await using var h = new BotHarness();
        List<string> errors = Errors(h);
        await h.LoginAsync();
        h.Connection.Deliver("/os: + match .31 1720 ant 1720 stello 8 U");
        h.TakeSent();
        h.Bot.Challenge(Build(new GgsChallenge("bob")));
        Assert.Empty(h.TakeSent());
        Assert.Single(errors);
    }

    [Theory]
    [InlineData("5", "", "", false)]
    [InlineData("00:00", "", "", false)]
    [InlineData("", "", "", false)]
    [InlineData("05:00", "abc", "", false)]
    [InlineData("-05:00", "", "", false)]
    [InlineData("05:00", "0", "", true)]
    [InlineData("01:00:00", "00:10", "02:00", true)]
    public void Clocks_are_checked(string initial, string increment, string extension, bool valid)
    {
        var challenge = new GgsChallenge("bob") { Initial = initial, Increment = increment, Extension = extension };
        Assert.Equal(valid, challenge.TryBuild(out _, out string error));
        Assert.Equal(valid, error.Length == 0);
    }

    [Fact]
    public void Random_discs_are_checked_only_for_random_games()
    {
        Assert.False(new GgsChallenge("bob") { Kind = GgsGameKind.SynchroRandom, Discs = "3" }.TryBuild(out _, out _));
        Assert.True(new GgsChallenge("bob") { Kind = GgsGameKind.Synchro, Discs = "3" }.TryBuild(out _, out _));
        GgsAsk ask = Build(GgsChallenge.From("bob", GgsMatchType.Parse("s8r20"), GgsClock.Parse("01:05:00/00:03/02:00"), true));
        Assert.Equal(("s8r20", "01:05:00/00:03/02:00", true), (ask.Type.ToString(), ask.AskerClock!.ToString(), ask.Rated));
    }

    [Fact]
    public async Task The_own_formula_is_sent_only_when_it_was_set_here()
    {
        await using var h = new BotHarness();
        List<string> errors = Errors(h);
        await h.LoginAsync();
        GgsSettings settings = h.Bot.Settings;
        settings.DeclineFormula = " anti |\n !rated ";
        h.Bot.UpdateSettings(settings);
        Assert.Contains("tell /os dform anti | !rated", h.TakeSent());
        h.Bot.UpdateSettings(settings);
        Assert.Empty(h.TakeSent());

        h.Connection.Deliver("/os: dform ERR O2.e{REAL}!={INT}\"\"");
        Assert.Contains("does not accept Stello's decline formula", Assert.Single(errors));

        settings.DeclineFormula = "";
        h.Bot.UpdateSettings(settings);
        Assert.Contains("tell /os dform F", h.TakeSent());

        // The service coming back sends the options again.
        h.Connection.Deliver(": + /os 1");
        Assert.Contains("tell /os dform F", h.TakeSent());
    }
}
