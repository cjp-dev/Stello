namespace Stello.Ggs.Tests;

public class FormulaTests
{
    // Seen on skatgame.net in December 2026.
    private const string AntPlus = "!saved & (size!=8 | anti | mc!=? | (rand & (discs<14 | discs>20)) | (synchro & !rand) | mt1<60 | mm1!=0 | ml1==F | ot1 > 1800 | stored > 0) | !rated";
    private const string Piglet = "!saved & (size!=8 | anti | !synchro | !rand | mc!=? | discs<16 | discs>20 | mt1<200 | mm1!=0 | ml1==F | mt1 != ot1 | mt2 != ot2 |mt3 != ot3 | stored > 0 | md(+1.0) <= 0.0)";

    private const string AntPlusFinger = $"""
        /os: finger ant+
        |login  : ant+
        |dblen  : 100.0 = 1,074 / 1,074
        |level  : 1
        |open   : 1
        |client : +
        |trust  : +
        |rated  : +
        |bell   : -r -p -w -n -ns -nn -nt -ni -nr -nw -ta -to -tp
        |vt100  : -
        |hear   : +
        |play   : 
        |stored (-) : 0
        |notify (+) : 
        |track  (-) : 
        |ignore (-) : 
        |request(-) :  : 
        |watch  (-) : 
        |accept : 
        |decline: {AntPlus}
        |Type  Rating@StDev      Inactive       AScore    Win   Draw   Loss
        |8     1471.7@141.1=   4.01:28:24+@140.2 +14.5  95876   2976  42061
        |8r    1286.2@219.2=  82.20:11:03+@206.1  -5.2    730     26   1119
        """;

    private const string Misfit = "/os: ERR your request doesn't fit the opponent's formula.";

    private static GgsFormulaFacts Facts(string request, bool rated = true, int? stored = 0)
    {
        Assert.True(GgsAsk.TryParse($"tell /os ask {request} ant+", out GgsAsk ask), request);
        return new GgsFormulaFacts(ask, rated, stored);
    }

    private static GgsFormula Formula(string text)
    {
        Assert.True(GgsFormula.TryParse(text, out GgsFormula formula), text);
        return formula;
    }

    [Theory]
    [InlineData("8 05:00//02:00", false, "the game is unrated")]
    [InlineData("8 05:00//02:00", true, "")]
    [InlineData("s8r16 05:00//02:00", true, "")]
    [InlineData("s8 05:00//02:00", true, "it is a synchro game and it is not a random-start game")]
    [InlineData("s8r22 05:00//02:00", true, "it is a random-start game and the number of random discs (22) is over 20")]
    [InlineData("8 00:30//02:00", true, "their initial time (00:30) is under 01:00")]
    [InlineData("8 45:00//02:00 05:00//02:00", true, "your initial time (45:00) is over 30:00")]
    [InlineData("8b 00:30//02:00", false, "a colour is chosen; their initial time (00:30) is under 01:00; the game is unrated")]
    public void Ant_plus_refuses_for_the_right_reasons(string request, bool rated, string reasons)
    {
        GgsFormula formula = Formula(AntPlus);
        GgsFormulaFacts facts = Facts(request, rated);
        Assert.Equal(reasons.Length > 0, formula.Evaluate(facts));
        Assert.Equal(reasons, string.Join("; ", formula.Reasons(facts)));
    }

    [Fact]
    public void Rating_changes_are_known_only_for_unrated_games()
    {
        GgsFormula formula = Formula(Piglet);
        Assert.Null(formula.Evaluate(Facts("s8r16 05:00//02:00")));
        Assert.Equal(["the game is unrated, so no rating points are at stake"], formula.Reasons(Facts("s8r16 05:00//02:00", rated: false)));
        Assert.Equal(["it is not a synchro game", "it is not a random-start game"], formula.Reasons(Facts("8 05:00//02:00")));
    }

    [Theory]
    // & and | have the same precedence and group to the right.
    [InlineData("F & T | T", false)]
    [InlineData("T | F & F", true)]
    [InlineData("T & F | T", true)]
    [InlineData("!(rand | komi) & size == 8", true)]
    [InlineData("10 - 4 - 3 == 9", true)]
    [InlineData("2 * 3 + 4 == 14", true)]
    [InlineData("-mt1 / 60 == -5", true)]
    [InlineData("rnd(10) > 5", null)]
    [InlineData("rnd(10) > 5 | T", true)]
    [InlineData("rnd(10) > 5 & F", false)]
    [InlineData("or < 1500.0", null)]
    [InlineData("mt1 / 0 > 1", null)]
    [InlineData("ml1 == F", false)]
    [InlineData("mc == ?", true)]
    public void Formulas_evaluate_as_on_the_server(string text, bool? expected) =>
        Assert.Equal(expected, Formula(text).Evaluate(Facts("8 05:00//02:00")));

    [Theory]
    [InlineData("")]
    [InlineData("rated &")]
    [InlineData("(rated")]
    [InlineData("rated rated")]
    [InlineData("rated # anti")]
    [InlineData("[disabled: invalid saved formula] rated")]
    public void Text_that_is_no_formula_is_refused(string text) => Assert.False(GgsFormula.TryParse(text, out _));

    [Fact]
    public void A_deeply_nested_formula_is_refused_not_a_stack_overflow()
    {
        Assert.False(GgsFormula.TryParse(new string('(', 60_000) + "T" + new string(')', 60_000), out _));
        Assert.False(GgsFormula.TryParse(new string('!', 60_000) + "T", out _));
        Assert.False(GgsFormula.TryParse(string.Concat(Enumerable.Repeat("T|", 30_000)) + "T", out _));
        Assert.True(GgsFormula.TryParse(new string('(', 50) + "T" + new string(')', 50), out _));
    }

    [Theory]
    [InlineData("tell /os ask 8 05:00//02:00 ant+", true)]
    [InlineData("t /os ask s8r16 ant+", true)]
    [InlineData("tell /os ask 8 05:00//02:00", false)]
    [InlineData("tell /os ask 8", false)]
    [InlineData("tell /os ask .42", false)]
    [InlineData("tell /os finger ant+", false)]
    public void Only_requests_to_a_player_are_tracked(string line, bool expected)
    {
        Assert.Equal(expected, GgsAsk.TryParse(line, out GgsAsk ask));
        if (expected)
        {
            Assert.Equal("ant+", ask.Opponent);
        }
    }

    [Fact]
    public async Task A_refused_seek_looks_up_the_formula_and_explains_it()
    {
        await using var h = new BotHarness();
        List<string> notes = Notes(h);
        await h.LoginAsync();
        h.Connection.Deliver("/os: ERR you are not registered.");
        notes.Clear();

        h.Bot.Seek("8", "05:00//02:00", "ant+");
        h.TakeSent();
        h.Connection.Deliver(Misfit);
        Assert.Equal(["tell /os finger ant+"], h.TakeSent());

        h.Connection.Deliver(AntPlusFinger);
        Assert.Equal(2, notes.Count);
        Assert.Equal("ant+ refuses this request automatically because the game is unrated.", notes[0]);
        Assert.StartsWith("As a rated game the same request would fit. Stello's login is not registered", notes[1]);

        // Once per refusal: a finger typed later is only shown.
        h.Connection.Deliver(AntPlusFinger);
        Assert.Equal(2, notes.Count);
        Assert.Empty(h.TakeSent());
    }

    [Fact]
    public async Task A_refused_console_request_of_a_registered_login_names_the_other_condition()
    {
        await using var h = new BotHarness();
        List<string> notes = Notes(h);
        await h.LoginAsync();
        notes.Clear();

        h.Bot.SendCommand("tell /os ask s8 05:00//02:00 ant+");
        h.TakeSent();
        h.Connection.Deliver(Misfit);
        h.Connection.Deliver(AntPlusFinger);
        Assert.Equal(["ant+ refuses this request automatically because it is a synchro game and it is not a random-start game."], notes);
    }

    [Fact]
    public async Task An_unclear_refusal_shows_the_formula()
    {
        await using var h = new BotHarness();
        List<string> notes = Notes(h);
        await h.LoginAsync();
        notes.Clear();

        h.Bot.Seek("8", "05:00//02:00", "bob");
        h.Connection.Deliver(Misfit);
        h.Connection.Deliver("/os: finger bob\n|login  : bob\n|stored (-) : 0\n|decline: or < 1500.0");
        Assert.Single(notes);
        Assert.EndsWith("Its decline formula: or < 1500.0", notes[0]);
    }

    [Fact]
    public async Task Other_errors_and_answered_requests_look_nothing_up()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();

        h.Bot.Seek("8", "05:00//02:00", "ant+");
        h.Connection.Deliver("/os: ERR ant+ is not open.");
        h.Connection.Deliver(Misfit);

        h.Bot.Seek("8", "05:00//02:00", "ant+");
        h.Connection.Deliver("/os: +  .32 1720.0 stello   05:00//02:00        8 U 1720.0 ant+");
        h.Connection.Deliver(Misfit);

        Assert.DoesNotContain(h.TakeSent(), s => s.Contains("finger", StringComparison.Ordinal));
    }

    private static List<string> Notes(BotHarness h)
    {
        var notes = new List<string>();
        h.Bot.Traffic += t =>
        {
            if (t.Kind is GgsTrafficKind.Note or GgsTrafficKind.Error)
            {
                notes.Add(t.Text);
            }
        };
        return notes;
    }
}
