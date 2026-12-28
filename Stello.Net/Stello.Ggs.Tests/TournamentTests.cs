using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.Tests;

/// <summary>What the tournament director /td says, and the Tournaments page made from it.</summary>
public class TournamentTests
{
    private static readonly DateTime Now = new(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc);

    private static GgsDirectorNews? Tell(GgsTournamentList list, string text)
    {
        var framer = new GgsFramer();
        List<GgsMessage> messages = framer.Push("\r\n" + text.ReplaceLineEndings("\r\n") + "\r\n");
        messages.AddRange(framer.Flush());
        return list.Apply(Assert.IsType<GgsDirectorMessage>(GgsParser.Parse(messages[^1])), Now);
    }

    private static GgsTournamentList Play(string capture, Action<GgsTournamentList, GgsDirectorNews>? each = null)
    {
        var list = new GgsTournamentList();
        foreach (GgsMessage message in Capture.Load(capture).Messages())
        {
            if (GgsParser.Parse(message) is GgsDirectorMessage director && list.Apply(director, Now) is { } news)
            {
                each?.Invoke(list, news);
            }
        }

        return list;
    }

    [Fact]
    public void Only_text_after_an_empty_line_is_from_the_director()
    {
        Assert.Null(GgsParser.Parse(new GgsMessage("/td: tournament 1 is cancelled", [])));
        Assert.IsType<GgsChatMessage>(GgsParser.Parse(new GgsMessage(".tourney ant: /td: tournament 1 is cancelled", []) { AfterEmptyLine = true }));
        Assert.IsType<GgsChatMessage>(GgsParser.Parse(new GgsMessage("ant: hello", ["/td: tournament 1 is cancelled"]) { AfterEmptyLine = true }));
        var message = Assert.IsType<GgsDirectorMessage>(GgsParser.Parse(new GgsMessage(".chat /td:", ["---- /td ----", "tournament 1 starting in 5 minutes", "more"]) { AfterEmptyLine = true }));
        Assert.Equal((".chat", "tournament 1 starting in 5 minutes"), (message.Channel, message.Text));
        Assert.Equal(["more"], message.Lines);
    }

    [Fact]
    public void Reads_a_real_finished_tournament()
    {
        var errors = new List<string>();
        GgsTournament t = Assert.Single(Play("capture-tournaments.txt", (_, news) =>
        {
            if (news.Error is not null)
            {
                errors.Add($"{news.Command}: {news.Error}");
            }
        }).Tournaments);
        Assert.Equal((1, GgsTournamentState.Over, "HCyrano", "/os", "s8r14", "3:00//0:20"), (t.Id, t.State, t.Director, t.Service, t.Type, t.Clock));
        Assert.Equal((false, 104, 104, "virtuost", 14), (t.IsSwiss, t.Rounds, t.RoundsPlayed, t.Winner, t.PlayerCount));
        Assert.Equal(14, t.Players.Count);
        Assert.Contains("ant", t.Players);
        Assert.Equal(104 * 7, t.Pairings.Count);
        Assert.All(t.Pairings, p => Assert.Equal(GgsPairingState.Finished, p.State));
        Assert.Equal(new GgsRanking("virtuost", 69, 35, 68, 1, 4.11, 0.5098), t.Ranking[0]);
        Assert.False(t.MissesResults);
        Assert.Equal(["sr: round does not exist", "finger: tournament id does not exist"], errors);
    }

    [Fact]
    public void The_crosstable_adds_up_to_the_directors_ranking()
    {
        GgsTournament t = Play("capture-tournaments.txt").Tournaments[0];
        IReadOnlyList<CrossRow> table = TournamentsViewModel.MakeTable(t, "rho");
        IReadOnlyList<CrossRow> own = TournamentsViewModel.MakeTable(t with { Ranking = [] }, "rho");
        Assert.Equal(14, table.Count);
        foreach (CrossRow row in table)
        {
            Assert.Equal(row.Points, row.Cells.Sum(c => c.Points));
            Assert.Equal((row.Wins, row.Draws, row.Losses), (row.Cells.Sum(c => c.Wins), row.Cells.Sum(c => c.Draws), row.Cells.Sum(c => c.Losses)));
            Assert.Equal(row.Login == "rho", row.IsStello);
            Assert.Equal(row.Rank - 1, row.Cells.ToList().FindIndex(c => c.IsSelf));

            // Computed from the games alone, as while a tournament runs.
            CrossRow computed = own.Single(r => r.Login == row.Login);
            Assert.Equal((row.Points, row.Wins, row.Draws, row.Losses), (computed.Points, computed.Wins, computed.Draws, computed.Losses));
            Assert.Equal(row.Discs, computed.Discs, 0.0051);
        }
    }

    [Fact]
    public void Follows_two_tournaments_by_the_announcements()
    {
        var steps = new List<string>();
        GgsTournamentList list = Play("capture-local-tournament-watching.txt", (all, news) =>
        {
            GgsTournament? t = news.Id is { } id ? all.Find(id) : null;
            if (t is not null && (news.Started ?? news.Ended) is { } round)
            {
                steps.Add($"{t.Id}: {(news.Started is null ? "end" : "start")} {round} {t.State} {t.RoundsPlayed}/{t.Rounds}");
            }
            else if (news.IsOver)
            {
                steps.Add($"{t!.Id}: {t.State} {t.Winner}");
            }
        });

        // Round robin with three players: one round for everyone against everyone becomes three when it starts.
        Assert.Equal(
            ["1: start 1 Running 0/1", "1: end 1 Break 1/1", "1: start 2 Running 1/2", "1: end 2 Break 2/2", "1: start 3 Running 2/3", "1: end 3 Break 3/3", "1: Over ", "1: Over bravo"],
            steps.Where(s => s[0] == '1'));
        Assert.Equal(
            ["2: start 1 Running 0/3", "2: end 1 Break 1/3", "2: start 2 Running 1/3", "2: end 2 Break 2/3", "2: start 3 Running 2/3", "2: end 3 Break 3/3", "2: Over ", "2: Over stello"],
            steps.Where(s => s[0] == '2'));
        Assert.Equal("3: Cancelled ", Assert.Single(steps, s => s[0] == '3'));
        Assert.Equal([2, 1], list.Tournaments.Select(t => t.Id));

        GgsTournament robin = list.Find(1)!, swiss = list.Find(2)!;
        Assert.Equal(["alpha", "charlie", "bravo"], robin.Players);
        Assert.Equal((false, true), (robin.IsSwiss, swiss.IsSwiss));
        Assert.Equal(new GgsPairing(1, 1, "alpha", "", GgsPairingState.Bye, null), robin.Pairings[0]);
        Assert.Equal(new GgsPairing(3, 2, "alpha", "bravo", GgsPairingState.Finished, -17), robin.Pairings[^1]);

        // The points of a bye are in the ranking, but against nobody.
        Assert.Equal([3, 2, 1], TournamentsViewModel.MakeTable(robin, "").Select(r => r.Points));
        Assert.Equal([3, 2, 1], TournamentsViewModel.MakeTable(robin with { Ranking = [] }, "").Select(r => r.Points));
        Assert.Equal([3, 2, 1], TournamentsViewModel.MakeTable(swiss with { Ranking = [] }, "").Select(r => r.Points));
    }

    [Fact]
    public void A_running_round_has_matches_without_a_result()
    {
        GgsTournament? running = null;
        Play("capture-local-tournament-swiss.txt", (list, news) => running = news is { Command: "st" } ? list.Find(2) : running);
        Assert.Equal(new GgsPairing(3, 1, "delta", "stello", GgsPairingState.Playing, null), running!.Pairings[^2]);
        Assert.Equal((GgsTournamentState.Running, 3), (running.State, running.CurrentRound));
    }

    [Fact]
    public void Reads_the_announcement_the_details_and_changes_before_the_start()
    {
        var list = new GgsTournamentList();
        Tell(list, ".chat /td: \n|---------------- /td --------------\n|tournament 31 starting in 5 minutes\n|(8x8 SynchroRand Reversi clock: 3:00//0:20, 8 rounds rrobin)\n|to play: tell /td join 31");
        GgsTournament t = list.Find(31)!;
        Assert.Equal((GgsTournamentState.Announced, "3:00//0:20", 8, false, true), (t.State, t.Clock, t.Rounds, t.IsSwiss, t.IsOpen));
        Assert.Equal(Now.AddMinutes(5), t.NextStart);

        Tell(list, ".tourney /td: join: ant joins tournament 31");
        Tell(list, "/td: join: ant joins tournament 31");
        Tell(list, ".tourney /td: join: rho joins tournament 31");
        Assert.Equal(["ant", "rho"], list.Find(31)!.Players);
        Tell(list, "/td: withdraw: rho withdrawn from tournament 31");
        Assert.Equal(["ant"], list.Find(31)!.Players);

        Tell(list, ".tourney /td: tournament 31 is closed (joining the tournament is not possible)");
        Tell(list, ".tourney /td: tournament 31 stopped (new rounds will not start until the director unstops the tournament)");
        Assert.True(list.Find(31) is { IsOpen: false, StoppedSince: not null });
        Tell(list, ".tourney /td: tournament 31 is open (joining the tournament is possible)");
        Tell(list, ".tourney /td: tournament 31 unstopped");
        Assert.True(list.Find(31) is { IsOpen: true, StoppedSince: null });

        Tell(list, ".tourney /td: tournament 31 starts in  2:00");
        Assert.Equal(Now.AddMinutes(2), list.Find(31)!.NextStart);
        Tell(list, "/td: tournament 31 is cancelled.");
        Assert.Equal(GgsTournamentState.Cancelled, list.Find(31)!.State);
    }

    [Fact]
    public void The_list_replaces_what_was_known()
    {
        var list = new GgsTournamentList();
        const string Head = "/td: tourneys: 2\n|   id director  game #pl   round start             clock       type\n";
        Tell(list, Head + "|   31  HCondor   /os  14   4/104  now         3:00//0:20      s8r14\n|   32    alpha   /os   3   0/  3  104:05        1:00//0:20          8");
        Assert.Equal((GgsTournamentState.Running, 4, 104, 5), (list.Find(31)!.State, list.Find(31)!.RoundsPlayed, list.Find(31)!.Rounds, list.Find(31)!.CurrentRound));
        Assert.Equal(Now.AddSeconds(104 * 60 + 5), list.Find(32)!.NextStart);

        Tell(list, "/td: finger: 32\n|t stello finger: \n|id        : 32\n|joining   : open\n|director  : alpha\n|players   : 3 ant rho (bye) \n|round 1 begins in  1:00");
        Assert.Equal(["ant", "rho"], list.Find(32)!.Players);

        // 31 is gone, and 32 is another tournament: the director program lost its list and counts again.
        Tell(list, "/td: tourneys: 1\n|   32     beta   /os   0   0/  1  awaiting restore         5:00//2:00      s8");
        Assert.Null(list.Find(31));
        Assert.True(list.Find(32) is { Director: "beta", State: GgsTournamentState.Interrupted, Players.Count: 0, NextStart: null });
        Assert.Equal("tourneys", Tell(list, "/td: ERR 1: tourneys: no tournaments have been scheduled")!.Command);
    }

    [Fact]
    public void Unknown_lines_do_no_harm()
    {
        var list = new GgsTournamentList();
        Assert.Null(Tell(list, "/td: something new"));
        Assert.Null(Tell(list, "/td: finger: abc\n|id : 7"));
        Assert.Null(Tell(list, ".tourney /td: "));
        Tell(list, "/td: tourneys: 1\n|nonsense\n|  1 x\n|99999999999999 a /os 1 1/1 now 1:00//0:20 8");
        Assert.DoesNotContain(list.Tournaments, t => t.Id > 0);
        Tell(list, "/td: finger: 7\n|rounds    : a/b\n|players   :\n|round 1 begins in soon\n|x");
        Assert.True(list.Find(7) is { HasDetails: true, PlayerCount: 0 });
        Tell(list, "/td: rankings: tournament 7\n|garbage\n| 1.0 ( 1  0  0) {  24.00 }     echo [nan]");
        Assert.Equal("echo", Assert.Single(list.Find(7)!.Ranking).Login);
    }

    [Theory]
    [InlineData("s8r14", "/os", true, GgsTournamentState.Announced, null, null)]
    [InlineData("s8r14", "/os", false, GgsTournamentState.Announced, null, "registered")]
    [InlineData("10", "/os", true, GgsTournamentState.Announced, null, "8×8")]
    [InlineData("8a", "/os", true, GgsTournamentState.Announced, null, "anti")]
    [InlineData("8", "/ams", true, GgsTournamentState.Announced, null, "Othello")]
    [InlineData("8", "/os", true, GgsTournamentState.Running, false, "has started")]
    [InlineData("8", "/os", true, GgsTournamentState.Running, true, null)]
    [InlineData("8", "/os", true, GgsTournamentState.Over, true, "is over")]
    [InlineData("8", "/os", true, GgsTournamentState.Interrupted, true, "waits")]
    public void Says_why_Stello_cannot_join(string type, string service, bool registered, GgsTournamentState state, bool? swiss, string? reason)
    {
        var t = new GgsTournament(1) { Type = type, Service = service, State = state, IsSwiss = swiss };
        string? found = GgsTournamentList.CheckJoin(t, registered);
        if (reason is null)
        {
            Assert.Null(found);
        }
        else
        {
            Assert.Contains(reason, found);
        }

        Assert.NotNull(GgsTournamentList.CheckJoin(t with { IsOpen = false }, registered));
    }

    [Fact]
    public void Tournaments_must_fit_the_rules_for_games()
    {
        var t = new GgsTournament(1) { Type = "s8r14", Clock = "3:00//0:20" };
        Assert.Null(GgsAcceptPolicy.CheckTournament(t, new GgsSettings()));
        Assert.Contains("unrated", GgsAcceptPolicy.CheckTournament(t, new GgsSettings { AcceptRated = false }));
        Assert.Contains("synchro", GgsAcceptPolicy.CheckTournament(t, new GgsSettings { AcceptSynchro = false }));
        Assert.Contains("at least", GgsAcceptPolicy.CheckTournament(t, new GgsSettings { MinTime = TimeSpan.FromMinutes(5) }));
        Assert.Contains("at most", GgsAcceptPolicy.CheckTournament(t, new GgsSettings { MaxTime = TimeSpan.FromMinutes(2) }));
        Assert.Contains("clock", GgsAcceptPolicy.CheckTournament(t with { Clock = "?" }, new GgsSettings()));
        Assert.Contains("8x8", GgsAcceptPolicy.CheckTournament(t with { Type = "10" }, new GgsSettings()));
        Assert.NotNull(GgsAcceptPolicy.CheckTournament(t with { Type = "" }, new GgsSettings()));
    }

    [Theory]
    [InlineData("tell /td join 5", 5)]
    [InlineData(" t /td j 17 ", 17)]
    [InlineData("tell /td join 5; quit", null)]
    [InlineData("please tell /td join 5", null)]
    [InlineData("tell /td join", null)]
    [InlineData("tell /td join 99999999999", null)]
    [InlineData("tell /td join 5\ntell /os open 9", null)]
    public void Only_the_command_itself_is_an_invitation(string text, int? id) => Assert.Equal(id, GgsTournamentList.ParseInvitation(text));

    // ---- the page ---------------------------------------------------------------------------------------------

    private static void Replay(BotHarness h, string capture, Func<string, bool>? until = null)
    {
        foreach (GgsMessage message in Capture.Load(capture).Messages())
        {
            h.Connection.Deliver(message);
            if (until?.Invoke(message.Header) == true)
            {
                return;
            }
        }
    }

    [Fact]
    public async Task The_page_shows_a_finished_tournament()
    {
        await using var h = new BotHarness("rho");
        var page = new TournamentsViewModel(() => h.Bot);
        page.Update();
        Assert.Equal("Connect to see the tournaments on GGS.", page.EmptyText);
        await h.LoginAsync();
        page.Update();
        Assert.StartsWith("Asking GGS", page.EmptyText);

        h.Connection.Deliver("\n/td: tourneys: 1\n|   id director  game #pl   round start             clock       type\n|    1  HCyrano   /os  14 104/104  done        3:00//0:20      s8r14   Winner: virtuost");
        Assert.Empty(h.TakeSent());
        page.Update();

        // The first one is chosen, and its data asked for.
        Assert.Equal(["tell /td finger 1", "tell /td rankings 1", "tell /td st 1"], h.TakeSent());
        Assert.Equal((TournamentItem.Finished, "winner virtuost", "s8r14", false), (page.Selected!.Group, page.Selected.Text, page.Selected.Type, page.Selected.IsJoined));
        Replay(h, "capture-tournaments.txt");
        page.Update();
        Assert.True(page is { HasTournament: true, HasStarted: true, OffersJoin: false, CanLeave: false, Progress: 100, Problem: null, HoldText: null });
        Assert.Equal("finished · Stello took part", page.StateText);
        Assert.Equal("s8r14 · 3:00//0:20 · round robin, 104 rounds · 14 players · director HCyrano", page.RulesText);
        Assert.Equal(14, page.Table.Count);
        Assert.Equal(728, page.Games.Count);
        Assert.Equal((15, 105), (page.Players.Count, page.Rounds.Count));

        CrossRow stello = page.Table.Single(r => r.IsStello);
        CrossCell cell = stello.Cells.Single(c => c.Opponent == "virtuost");
        page.ShowCellCommand.Execute(cell);
        Assert.True(page.ShowsGames);
        Assert.Equal(cell.Games, page.Games.Count);
        Assert.Equal(8, page.Games.Count);
        Assert.StartsWith($"rho against virtuost: {cell.Wins} won, {cell.Draws} drawn, {cell.Losses} lost", page.GamesSummary);

        page.ShowPlayerCommand.Execute(stello);
        Assert.Equal(104, page.Games.Count);
        page.Round = "Round 104";
        Assert.True(Assert.Single(page.Games).IsStello);
        page.Player = TournamentsViewModel.Everyone;
        Assert.Equal((7, ""), (page.Games.Count, page.GamesSummary));

        // The choices stay when new data arrives.
        h.Connection.Deliver("\n/td: rankings: tournament 1\n|69.0 (35 68  1) {   4.11 } virtuost [0.5098]");
        page.Update();
        Assert.Equal(("Round 104", 7, 14), (page.Round, page.Games.Count, page.Table.Count));
    }

    [Fact]
    public async Task The_page_shows_a_coming_tournament()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();
        var page = new TournamentsViewModel(() => h.Bot);
        string? shown = null;
        page.ShowDetails = login => shown = login;
        h.Connection.Deliver("\n/td: tourneys: 1\n|    5    alpha   /os   2   0/  2  4:10        3:00//0:20      s8r14");
        h.Connection.Deliver("\n/td: finger: 5\n|joining   : open\n|director  : alpha\n|service   : /os\n|rounds    : 0/2\n|style     : rrobin\n|clock     : 3:00//0:20\n|type      : s8r14\n|players   : 2 ant rho \n|round 1 begins in  4:10");
        page.Update();
        Assert.True(page is { HasStarted: false, OffersJoin: true, OpenCount: 1 });
        Assert.Equal("takes players", page.StateText);
        Assert.StartsWith("Starts in 4:", page.RoundText);
        Assert.StartsWith("starts in 4:", page.Selected!.Text);
        Assert.Contains("everyone meets everyone 2 times", page.RulesText);
        Assert.Equal(["ant", "rho"], page.Entrants.Select(e => e.Login));
        Assert.True(page.JoinCommand.CanExecute(null));
        page.DetailsCommand.Execute("ant");
        Assert.Equal("ant", shown);

        h.TakeSent();
        page.JoinCommand.Execute(null);
        Assert.Equal(["tell /td join 5"], h.TakeSent());
        h.Connection.Deliver("\n/td: ERR 5: join: you need to be registered");
        page.Update();
        Assert.Equal("Only a registered login can join a tournament.", page.Problem);

        page.JoinCommand.Execute(null);
        h.Connection.Deliver("\n.tourney /td: join: stello joins tournament 5");
        page.Update();
        Assert.True(page is { OffersJoin: false, CanLeave: true, Problem: null, HoldText: not null, Selected.IsJoined: true, OpenCount: 1 });
        h.TakeSent();
        page.WithdrawCommand.Execute(null);
        Assert.Equal(["tell /td withdraw 5"], h.TakeSent());

        // Not registered: Join says why it is disabled.
        h.Connection.Deliver("\n/td: withdraw: stello withdrawn from tournament 5");
        h.Connection.Deliver("/os: ERR you are not registered");
        page.Update();
        Assert.False(page.JoinCommand.CanExecute(null));
        Assert.Contains("registered login", page.JoinHint);

        h.Connection.Deliver("\n/td: tourneys: 0");
        page.Update();
        Assert.True(page is { HasTournament: false, Selected: null, OpenCount: 0 });
        Assert.StartsWith("There are no tournaments", page.EmptyText);
    }

    [Fact]
    public async Task The_page_follows_a_running_round()
    {
        var time = new ManualTime();
        await using var h = new BotHarness("oscar", time: time);
        await h.LoginAsync();
        var page = new TournamentsViewModel(() => h.Bot);
        Replay(h, "capture-local-tournament-swiss.txt", header => header == ".tourney /td: starting round 3 of tournament 2");
        page.Update();
        page.Selected = page.Items.Single(i => i.Id == 2);
        h.TakeSent();
        page.IsShown = true;
        Assert.Equal(["tell /td tourneys", "tell /td finger 2", "tell /td rankings 2", "tell /td st 2"], h.TakeSent());
        h.Connection.Deliver("\n/td: sr: schedule for round 3 in tournament 2:\n|\n|round   3:\n|  3.1     delta   stello       ?\n|  3.2      echo rests");
        page.Update();
        Assert.Equal("Round 3 of 3 · 0 of 1 matches finished", page.RoundText);
        Assert.Equal(("playing", "no opponent"), (page.Games[^2].ResultText, page.Games[^1].ResultText));
        h.Connection.Deliver("\n.tourney /td: ending round 3 of tournament 2\n|\n|round   3:\n|  3.1     delta   stello   -18.0\n|  3.2      echo rests");
        Assert.Contains("tell /td rankings 2", h.TakeSent());
        h.Connection.Deliver("\n/td: rankings: tournament 2\n| 3.0 ( 3  0  0) {   9.33 }   stello [0.5117]\n| 2.0 ( 2  0  1) {   4.67 }     echo [0.5195]\n| 1.0 ( 1  0  2) { -14.00 }    delta [0.5273]");
        page.Update();
        Assert.Equal("stello", page.Games[^2].Winner);
        Assert.Equal((3.0, "stello"), (page.Table[0].Points, page.Table[0].Login));
    }
}
