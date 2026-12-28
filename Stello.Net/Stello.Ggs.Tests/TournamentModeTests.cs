namespace Stello.Ggs.Tests;

/// <summary>Taking part in tournaments: Stello takes no other games from joining until the tournament is over.</summary>
public class TournamentModeTests
{
    private const string Closed = "tell /os open 0", Open = "tell /os open 2";

    private const string List = "\n/td: tourneys: 1\n|   id director  game #pl   round start             clock       type\n";

    private static string Details(string players, string last = "round 1 begins in  4:10", string type = "s8r14", string director = "alpha", int id = 5) =>
        $"\n/td: finger: {id}\n|joining   : open\n|director  : {director}\n|service   : /os\n|rounds    : 0/2\n|style     : rrobin\n|clock     : 3:00//0:20\n|type      : {type}\n|players   : {players} \n|{last}";

    private static async Task<(BotHarness, List<GgsTraffic> Notes, List<bool> Busy)> JoinedAsync(GgsSettings? settings = null, TimeProvider? time = null)
    {
        var h = new BotHarness(settings: settings, time: time);
        var notes = new List<GgsTraffic>();
        var busy = new List<bool>();
        h.Bot.Traffic += t =>
        {
            if (t.Kind is GgsTrafficKind.Note or GgsTrafficKind.Error)
            {
                notes.Add(t);
            }
        };
        h.Bot.BusyChanged += busy.Add;
        await h.LoginAsync();
        h.Connection.Deliver(List + "|    5    alpha   /os   1   0/  2  4:10        3:00//0:20      s8r14");
        Assert.Equal(["tell /td finger 5"], h.TakeSent());
        h.Connection.Deliver(Details("1 ant"));
        h.Bot.JoinTournament(5);
        Assert.Equal(["tell /td join 5"], h.TakeSent());
        Assert.Null(h.Bot.CurrentTournament);
        notes.Clear();
        h.Connection.Deliver("\n.tourney /td: join: stello joins tournament 5");
        h.Connection.Deliver("\n/td: join: stello joins tournament 5");
        Assert.Equal(5, h.Bot.CurrentTournament);
        Assert.Equal([Closed], h.TakeSent());
        return (h, notes, busy);
    }

    [Fact]
    public async Task Listens_to_the_director_from_the_login()
    {
        await using var h = new BotHarness();
        await h.Bot.ConnectAsync();
        h.Connection.Deliver(": Enter login (yours, or one you'd like to use).");
        h.Connection.Deliver(": Enter your password.");
        h.Connection.Deliver("READY");
        Assert.Contains("chann + .tourney", h.Sent);
        Assert.Contains("tell /td tourneys", h.Sent);

        // What the director says is not chat; what people say there is.
        h.Connection.Deliver("\n.tourney /td: tournament 5 starts in  0:10");
        Assert.Empty(h.Chat.Lines(".tourney"));
        h.Connection.Deliver("\n.tourney ant: good luck");
        Assert.Single(h.Chat.Lines(".tourney"));
    }

    [Fact]
    public async Task Takes_no_other_games_and_says_so()
    {
        var (h, notes, _) = await JoinedAsync(new GgsSettings { ResumeAutomatically = true });
        await using var _h = h;
        Assert.Contains("takes no other games", Assert.Single(notes).Text);
        h.Bot.Seek("8", "05:00//02:00", null);
        h.Bot.Challenge(new GgsAsk(GgsMatchType.Parse("8"), GgsClock.Parse("05:00//02:00"), GgsClock.Parse("05:00//02:00"), "ant"));
        h.Bot.Resume(".5");
        h.Bot.AcceptRequest(".7");
        Assert.Empty(h.TakeSent());
        Assert.Equal(4, notes.Count(n => n.Kind == GgsTrafficKind.Error && n.Text.Contains("other games wait")));

        h.Connection.Deliver("/os: +  .7 1800.0 ant      05:00//02:00        8 U 1720.0 stello");
        List<string> sent = h.TakeSent();
        Assert.Equal("tell /os decline .7", sent[0]);
        Assert.Contains("tournament", sent[1]);
        Assert.Equal(2, sent.Count);
        h.Connection.Deliver("/os: -  .7 1800.0 ant      05:00//02:00        8 U 1720.0 stello");

        // The settings don't open it either.
        h.Bot.UpdateSettings(new GgsSettings { Open = 1 });
        Assert.Contains(Closed, h.TakeSent());
    }

    [Theory]
    [InlineData("\n.tourney /td: tournament 5 is over. \n|tell /td r 5 for final rankings, or", "is over")]
    [InlineData("\n.tourney /td: tournament 5 is cancelled", "is cancelled")]
    [InlineData("\n/td: withdraw: stello withdrawn from tournament 5", "goes on without Stello")]
    [InlineData("\n/td: ERR 1: tourneys: no tournaments have been scheduled", "is cancelled")]
    [InlineData("\n/td: tourneys: 0\n|   id director", "is cancelled")]
    [InlineData("\n: ERR '/td' not found.", "is interrupted")]
    public async Task Takes_games_again_when_the_tournament_ends(string message, string note)
    {
        var (h, notes, busy) = await JoinedAsync();
        await using var _h = h;
        // A global request that came in between is considered now.
        h.Bot.UpdateSettings(new GgsSettings { AcceptGlobalRequests = true });
        h.Connection.Deliver("/os: +  .7 1800.0 ant      05:00//02:00        8 U *      *");
        h.TakeSent();
        h.Connection.Deliver(message);
        Assert.Null(h.Bot.CurrentTournament);
        List<string> sent = h.TakeSent();
        Assert.Contains(Open, sent);
        Assert.Contains("tell /os accept .7", sent);
        Assert.Contains(notes, n => n.Text.StartsWith($"Tournament 5 {note}; Stello takes other games again", StringComparison.Ordinal));
        Assert.Equal([true, false], busy);
    }

    [Fact]
    public async Task Plays_the_rounds_of_a_tournament_one_after_the_other()
    {
        await using var h = new BotHarness();
        var results = new List<GgsMatchResult>();
        var busy = new List<bool>();
        h.Bot.MatchFinished += (r, _) => results.Add(r);
        h.Bot.BusyChanged += busy.Add;
        await h.LoginAsync();
        bool between = false;
        foreach (GgsMessage message in Capture.Load("capture-local-tournament-playing.txt").Messages())
        {
            h.Connection.Deliver(message);
            if (message.Header == ".tourney /td: tournament 2 round 3 starts in  0:00")
            {
                between = true;
                Assert.Equal(2, h.Bot.CurrentTournament);
                Assert.True(h.Bot.IsBusy);
                Assert.False(h.Bot.IsPlaying);
                Assert.DoesNotContain(h.TakeSent(), s => s.StartsWith("tell /os open", StringComparison.Ordinal) && s != Closed);
            }
        }

        Assert.True(between);
        Assert.Null(h.Bot.CurrentTournament);
        Assert.Equal([("echo", 10.0), ("delta", 18.0)], results.Select(r => (r.Opponent, r.Result!.Value)));
        Assert.Equal(Open, h.TakeSent().Last(s => s.StartsWith("tell /os open", StringComparison.Ordinal)));
        Assert.Equal([true, false], busy);
    }

    [Fact]
    public async Task A_match_that_starts_before_the_last_one_is_over_stays()
    {
        var (h, _, _) = await JoinedAsync();
        await using var _h = h;
        h.Connection.Deliver("/os: + match .3 1720 stello 2027 echo 8b T");
        h.Bot.Adjourn();
        Assert.DoesNotContain(h.TakeSent(), s => s.Contains("break", StringComparison.Ordinal));
        h.Connection.Deliver("/os: + match .5 1413 delta 2271 stello 8b T");
        h.Connection.Deliver("/os: - match .3 2271 stello 1653 echo 8b T +10.00  .3");
        Assert.Equal(".5", h.Bot.CurrentMatch!.Id);
        h.Connection.Deliver("/os: - match .5 1418 delta 2265 stello 8b T -18.00  .5");
        Assert.Null(h.Bot.CurrentMatch);
        Assert.DoesNotContain(Open, h.TakeSent());
    }

    [Fact]
    public async Task Warns_when_another_match_is_running()
    {
        await using var h = new BotHarness();
        var errors = new List<string>();
        h.Bot.Traffic += t =>
        {
            if (t.Kind == GgsTrafficKind.Error)
            {
                errors.Add(t.Text);
            }
        };
        await h.LoginAsync();
        h.Connection.Deliver("/os: + match .1 1720 stello 2027 echo 8 R");
        h.Connection.Deliver(Details("2 ant stello"));
        Assert.Contains("may still go on", Assert.Single(errors));
        h.Connection.Deliver("/os: - match .1 1720 stello 2027 echo 8 R +10.00  .3");
        Assert.DoesNotContain(Open, h.TakeSent());
        Assert.True(h.Bot.IsBusy);
    }

    [Fact]
    public async Task A_lost_connection_does_not_end_the_tournament()
    {
        var time = new ManualTime();
        var (h, _, busy) = await JoinedAsync(time: time);
        await using var _h = h;
        h.Connection.Close(new IOException("lost"));
        Assert.Equal(5, h.Bot.CurrentTournament);
        time.Fire(TimeSpan.FromSeconds(5));
        await Task.Delay(50);
        h.Connection.Deliver(": Enter login (yours, or one you'd like to use).");
        h.Connection.Deliver(": Enter your password.");
        h.Connection.Deliver("READY");
        List<string> sent = h.TakeSent();
        Assert.Contains(Closed, sent);
        Assert.DoesNotContain(Open, sent);
        Assert.Equal([true], busy);

        // It ended meanwhile.
        h.Connection.Deliver(List + "|    5    alpha   /os   2   2/  2  done        3:00//0:20      s8r14   Winner: ant");
        Assert.Null(h.Bot.CurrentTournament);
        Assert.Contains(Open, h.TakeSent());
        Assert.Equal([true, false], busy);
    }

    [Fact]
    public async Task Is_in_the_tournament_again_after_a_restart()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();
        h.Connection.Deliver(List + "|    5    alpha   /os   2   1/  2  now         3:00//0:20      s8r14");
        h.Connection.Deliver(Details("2 ant stello", "round 2 is being played "));
        Assert.Equal(5, h.Bot.CurrentTournament);
        Assert.Contains(Closed, h.TakeSent());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Plays_on_after_a_lost_connection(bool restarted)
    {
        // At the login GGS sends the board of the running match, but not that it started.
        const string Board = "\n/os: join .2 8 K?\n|0 move(s)\n|stello   (2037.8 *) 00:25//00:10\n|alpha    (1839.4 O) 00:25//00:10\n|\n|   A B C D E F G H\n"
            + "| 1 - - - - - - - - 1 \n| 2 - - - - - - - - 2 \n| 3 - - - - - - - - 3 \n| 4 - - - O * - - - 4 \n| 5 - - - * O - - - 5 \n| 6 - - - - - - - - 6 \n| 7 - - - - - - - - 7 \n| 8 - - - - - - - - 8 \n"
            + "|   A B C D E F G H\n|\n|* to move";
        BotHarness h;
        if (restarted)
        {
            h = new BotHarness();
            await h.LoginAsync();
            h.Connection.Deliver(Board);
            Assert.Null(h.Bot.CurrentMatch);
            Assert.Single(h.TakeSent(), s => s.StartsWith("tell /os play .2", StringComparison.Ordinal));
            h.Connection.Deliver(Details("2 alpha stello", "round 2 is being played "));
        }
        else
        {
            (h, _, _) = await JoinedAsync();
            h.Connection.Deliver(Board);
            Assert.Single(h.TakeSent(), s => s.StartsWith("tell /os play .2", StringComparison.Ordinal));
        }

        await using var _h = h;
        Assert.True(h.Bot.CurrentMatch is { Id: ".2", IsTournament: true, Rated: true } match && match.Opponent("stello").Name == "alpha");
        h.Connection.Deliver("/os: - match .2 1674 alpha 2195 stello 8b T -64.00  .2");
        Assert.Null(h.Bot.CurrentMatch);
        Assert.Equal(5, h.Bot.CurrentTournament);
        Assert.Single(h.Finished);
    }

    [Fact]
    public async Task Disconnecting_ends_it()
    {
        var (h, _, busy) = await JoinedAsync();
        await using var _h = h;
        Task disconnect = h.Bot.DisconnectAsync();
        h.Connection.Close();
        await disconnect;
        Assert.Null(h.Bot.CurrentTournament);
        Assert.Equal([true, false], busy);
    }

    [Fact]
    public async Task Disconnecting_while_waiting_to_reconnect_ends_it()
    {
        var (h, _, busy) = await JoinedAsync(time: new ManualTime());
        await using var _h = h;
        h.Connection.Close(new IOException("lost"));
        await h.Bot.DisconnectAsync();
        Assert.Null(h.Bot.CurrentTournament);
        Assert.Equal([true, false], busy);
    }

    [Fact]
    public async Task Asks_for_the_list_from_time_to_time()
    {
        var time = new ManualTime();
        var (h, _, _) = await JoinedAsync(time: time);
        await using var _h = h;
        time.Fire(TimeSpan.FromSeconds(60));
        Assert.DoesNotContain("tell /td tourneys", h.TakeSent());
        time.Skip(TimeSpan.FromMinutes(5));
        time.FireAgain();
        List<string> sent = h.TakeSent();
        Assert.Contains("tell /td tourneys", sent);
        Assert.Contains(Closed, sent);
    }

    [Fact]
    public async Task Learning_waits_until_the_tournament_is_over()
    {
        var (h, _, _) = await JoinedAsync();
        await using var _h = h;
        h.Bot.SetLearningStatus("Learning");
        h.Bot.SetLearningStatus(null);
        Assert.DoesNotContain(Open, h.TakeSent());
        h.Bot.SetLearningStatus("Learning");
        h.TakeSent();
        h.Connection.Deliver("\n.tourney /td: tournament 5 is over. ");
        Assert.DoesNotContain(Open, h.TakeSent());
        h.Bot.SetLearningStatus(null);
        Assert.Contains(Open, h.TakeSent());
    }

    [Fact]
    public async Task Does_not_join_a_second_tournament()
    {
        var (h, _, _) = await JoinedAsync();
        await using var _h = h;
        h.Connection.Deliver("\n/td: tourneys: 2\n|    5    alpha   /os   2   0/  2  4:10        3:00//0:20      s8r14\n|    6    beta   /os   2   0/  2  4:10        3:00//0:20      8");
        h.TakeSent();
        h.Bot.JoinTournament(6);
        Assert.Empty(h.TakeSent());
        Assert.Equal((6, true), (h.Bot.TournamentProblem!.Value.Id, h.Bot.TournamentProblem.Value.Text.Contains("already takes part in tournament 5")));
    }

    // ---- invitations ------------------------------------------------------------------------------------------

    private static async Task<(List<string> Sent, List<string> Notes)> InviteAsync(string from, string details, bool accept = true, string text = "tell /td join 5")
    {
        await using var h = new BotHarness(settings: new GgsSettings { AcceptInvitations = accept });
        var notes = new List<string>();
        await h.LoginAsync();
        h.Bot.Traffic += t =>
        {
            if (t.Kind == GgsTrafficKind.Note)
            {
                notes.Add(t.Text);
            }
        };
        h.Connection.Deliver($"\n{from}: {text}");
        h.Connection.Deliver(List + "|    5    alpha   /os   1   0/  2  4:10        3:00//0:20      s8r14");
        h.Connection.Deliver(details);
        // The same details later don't count as an invitation.
        h.Connection.Deliver(details);
        return (h.TakeSent(), notes);
    }

    [Fact]
    public async Task Follows_the_invitation_of_the_director()
    {
        (List<string> sent, List<string> notes) = await InviteAsync("alpha", Details("1 ant"));
        Assert.Equal(["tell /td tourneys", "tell /td finger 5", "tell /td join 5"], sent);
        Assert.Contains("its director alpha invites", Assert.Single(notes));
    }

    [Fact]
    public async Task Ignores_every_other_invitation()
    {
        foreach ((string from, string details, string reason) in new[]
        {
            ("ant", Details("1 ant"), "is not its director"),
            ("alpha", Details("1 ant", type: "10"), "8×8"),
            ("alpha", Details("1 ant").Replace("open", "closed"), "closed"),
            ("alpha", Details("2 ant stello"), "already takes part"),
            ("alpha", Details("1 ant").Replace("3:00//", "0:10//"), "at least"),
        })
        {
            (List<string> sent, List<string> notes) = await InviteAsync(from, details);
            Assert.DoesNotContain(sent, s => s.StartsWith("tell /td join", StringComparison.Ordinal));
            Assert.Contains(notes, n => n.StartsWith("Not joining tournament 5", StringComparison.Ordinal) && n.Contains(reason));
        }

        // Turned off (the default), another number, or in a channel.
        (List<string> off, List<string> told) = await InviteAsync("alpha", Details("1 ant"), accept: false);
        Assert.Equal(["tell /td finger 5"], off);
        Assert.Contains("You can join it under Tournaments", Assert.Single(told));
        (List<string> other, List<string> none) = await InviteAsync("alpha", Details("1 ant"), text: "tell /td join 6");
        Assert.DoesNotContain(other, s => s.StartsWith("tell /td join", StringComparison.Ordinal));
        Assert.Contains("there is no such tournament", Assert.Single(none));
        (List<string> channel, _) = await InviteAsync(".chat alpha", Details("1 ant"));
        Assert.Equal(["tell /td finger 5"], channel);
        Assert.False(new GgsSettings().AcceptInvitations);
    }
}
