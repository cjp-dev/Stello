using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.Tests;

/// <summary>Adjourning, resigning and resuming a match, by the bot and by the buttons.</summary>
public class AdjournTests
{
    private const string Stored = "/os: stored 2 stello\n"
        + "|.123456   3 Dec 2026 09:03:10     ant      stello   s8:l\n"
        + "|.123460   24 Dec 2026 14:03:10    stello   OO7      8k-3.5:l";

    private static async Task<BotHarness> PlayingAsync(string end = "R", GgsSettings? settings = null)
    {
        var h = new BotHarness(settings: settings);
        await h.LoginAsync();
        h.Connection.Deliver($"/os: + match .8 1720 stello 1800 ant s8 {end}");
        h.TakeSent();
        return h;
    }

    private static MatchViewModel Open(BotHarness h, bool answer, List<string>? asked = null)
    {
        var match = new MatchViewModel(() => h.Bot) { Confirm = (_, question) => { asked?.Add(question); return answer; } };
        match.Update();
        return match;
    }

    [Fact]
    public void Match_ends_and_stored_games_parse()
    {
        GgsMatchMessage Parse(string text) => (GgsMatchMessage)GgsParser.Parse(new GgsMessage(text, []))!;
        Assert.True(Parse("/os: - match .9 2544 lynx 2505 kitty s8r20 R +30.00  .77") is { Result: 30, ArchiveId: ".77", LeftBy: null, Rated: true, IsTournament: false });
        Assert.True(Parse("/os: - match .9 2544 lynx 2505 kitty s8r20 R kitty left .78") is { Result: null, ArchiveId: ".78", LeftBy: "kitty" });
        Assert.True(Parse("/os: - match .9 2544 lynx 2505 kitty s8r20 U kitty left") is { Result: null, ArchiveId: null, LeftBy: "kitty", Rated: false });
        Assert.True(Parse("/os: - match .9 2544 lynx 2505 kitty s8r20 U aborted") is { Result: null, ArchiveId: null, LeftBy: null });
        Assert.True(Parse("/os: + match .9 2544 lynx 2505 kitty s8r20 T") is { IsTournament: true, Rated: true });

        string[] lines = [.. Stored.Split('\n')];
        var stored = (GgsStoredMessage)GgsParser.Parse(new GgsMessage(lines[0], [.. lines[1..].Select(l => l[1..])]))!;
        Assert.Equal("stello", stored.Login);
        Assert.Equal(new GgsStoredGame(".123456", new DateTime(2026, 12, 3, 15, 3, 10), "ant", "stello", "s8"), stored.Games[0]);
        Assert.Equal(("OO7", "8k-3.5"), (stored.Games[1].Opponent("stello"), stored.Games[1].Type));
        Assert.Null(GgsParser.Parse(new GgsMessage("/os: stored ERR not found: x", [])));
    }

    [Fact]
    public async Task A_match_can_be_adjourned_and_resigned_after_a_question()
    {
        await using BotHarness h = await PlayingAsync();
        var asked = new List<string>();
        MatchViewModel match = Open(h, answer: false, asked);
        Assert.True(match.IsPlaying);
        match.AdjournCommand.Execute(null);
        match.ResignCommand.Execute(null);
        Assert.Contains("resume it later", asked[0]);
        Assert.Contains("both games", asked[1]);
        Assert.Empty(h.TakeSent());

        match = Open(h, answer: true);
        match.AdjournCommand.Execute(null);
        match.ResignCommand.Execute(null);
        Assert.Equal(["tell /os break .8", "tell /os resign .8"], h.TakeSent());

        h.Connection.Deliver("/os: - match .8 1720 stello 1800 ant s8 R stello left .123456");
        Assert.Equal(["tell /os open 2", "tell /os stored"], h.TakeSent());
        match.Update();
        Assert.False(match.IsPlaying);
        Assert.False(match.ResignCommand.CanExecute(null));
        h.Bot.Resign();
        h.Bot.Adjourn();
        Assert.Empty(h.TakeSent());
    }

    [Fact]
    public async Task An_unrated_match_is_not_kept_and_a_tournament_match_cannot_be_adjourned()
    {
        await using (BotHarness h = await PlayingAsync("U"))
        {
            var asked = new List<string>();
            Open(h, answer: false, asked).AdjournCommand.Execute(null);
            Assert.Contains("can't be resumed", asked.Single());
        }

        await using (BotHarness h = await PlayingAsync("T"))
        {
            MatchViewModel match = Open(h, answer: true);
            Assert.False(match.AdjournCommand.CanExecute(null));
            Assert.True(match.ResignCommand.CanExecute(null));
            h.Bot.Adjourn();
            Assert.Empty(h.TakeSent());
        }
    }

    [Fact]
    public async Task The_answer_does_not_hit_the_next_match()
    {
        await using BotHarness h = await PlayingAsync();
        var match = new MatchViewModel(() => h.Bot)
        {
            Confirm = (_, _) =>
            {
                h.Connection.Deliver("/os: - match .8 1720 stello 1800 ant s8 R +2.00 .5");
                h.Connection.Deliver("/os: + match .9 1720 stello 1800 bob 8 R");
                h.TakeSent();
                return true;
            },
        };
        match.ResignCommand.Execute(null);
        Assert.Empty(h.TakeSent());
    }

    [Fact]
    public async Task Adjourned_games_are_listed_and_resumed_by_hand()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();
        h.Connection.Deliver(Stored);
        h.Connection.Deliver("/os: stored 1 ant\n|.9   24 Dec 2026 14:03:10    ant   OO7      8:l");
        MatchViewModel match = Open(h, answer: true);
        Assert.Equal(["ant", "OO7"], match.Adjourned.Select(a => a.Game.Opponent("stello")));
        Assert.StartsWith("ant  s8  ", match.Adjourned[0].Text);
        Assert.True(match.HasAdjourned);

        match.ResumeCommand.Execute(match.Adjourned[1]);
        match.RefreshAdjournedCommand.Execute(null);
        Assert.Equal(["tell /os ask .123460", "tell /os stored"], h.TakeSent());

        h.Connection.Deliver("/os: + match .8 1720 stello 1800 ant 8 R");
        Assert.False(match.ResumeCommand.CanExecute(match.Adjourned[1]));
        h.TakeSent();
        h.Bot.Resume(".123460");
        Assert.Empty(h.TakeSent());

        h.Connection.Deliver("/os: stored 0 stello");
        match.Update();
        Assert.False(match.HasAdjourned);
        h.Connection.Deliver(Stored);
        h.Connection.Close();
        match.Update();
        Assert.Empty(match.Adjourned);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_request_to_continue_a_game_is_left_for_the_user_unless_automatic(bool automatic)
    {
        await using var h = new BotHarness(settings: new GgsSettings { ResumeAutomatically = automatic });
        await h.LoginAsync();
        h.Connection.Deliver("/os: +  .61 1800.0 ant      05:00//02:00        8 S 1720.0 stello");
        Assert.Equal(automatic ? ["tell /os accept .61"] : [], h.TakeSent());
        Assert.True(h.Bot.Requests.Single().IsStored);
        if (!automatic)
        {
            h.Bot.AcceptRequest(".61");
            Assert.Equal(["tell /os accept .61"], h.TakeSent());
        }
    }

    [Fact]
    public async Task Automatic_resuming_waits_when_the_user_adjourned_the_match()
    {
        await using BotHarness h = await PlayingAsync(settings: new GgsSettings { ResumeAutomatically = true });
        h.Bot.SetLearningStatus("learning");
        h.Connection.Deliver("/os: - match .8 1720 stello 1800 ant s8 R ant left .5");
        h.TakeSent();
        h.Bot.SetLearningStatus(null);
        Assert.Equal(["tell /os open 2", "tell /os continue"], h.TakeSent());

        h.Connection.Deliver("/os: + match .9 1720 stello 1800 ant s8 R");
        h.Bot.Adjourn();
        h.Bot.SetLearningStatus("learning");
        h.Connection.Deliver("/os: - match .9 1720 stello 1800 ant s8 R stello left .5");
        h.TakeSent();
        h.Bot.SetLearningStatus(null);
        Assert.Equal(["tell /os open 2"], h.TakeSent());
    }

    [Fact]
    public void The_old_setting_is_not_carried_over()
    {
        var old = System.Text.Json.JsonSerializer.Deserialize<GgsSettings>("{\"ResumeStoredGames\":true,\"Open\":3}")!;
        Assert.Equal((3, false), (old.Open, old.ResumeAutomatically));
        Assert.StartsWith("!saved & (", GgsAcceptPolicy.ToFormula(old));
    }

    [Fact]
    public async Task The_captured_break_and_resign_end_the_matches()
    {
        await using var h = new BotHarness("stlcap1");
        await h.LoginAsync();
        var notes = new List<string>();
        h.Bot.Traffic += t => { if (t.Kind == GgsTrafficKind.Note) { notes.Add(t.Text); } };
        foreach (GgsMessage message in Capture.Load("capture-break-resign.txt").Messages())
        {
            h.Connection.Deliver(message);
        }

        Assert.False(h.Bot.IsPlaying);
        Assert.Contains("Match .26 between stlcap1 and stlcap2 ended without a result: stlcap1 left.", notes);
        Assert.Contains("Match .17 ended: stlcap1 +64.00 against stlcap2.", notes);
        Assert.Equal([null, 64], h.Finished.Select(g => g.BlackResult));
        Assert.Empty(h.Bot.Adjourned);
    }
}
