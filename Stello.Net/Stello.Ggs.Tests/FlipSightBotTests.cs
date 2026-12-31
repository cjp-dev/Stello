using System.Text.Json.Nodes;
using Stello.Engine;
using Stello.FlipSight;
using Stello.FlipSight.LocalServer;

namespace Stello.Ggs.Tests;

/// <summary>Whole matches on the server on this computer.</summary>
public class FlipSightBotTests
{
    [Fact]
    public async Task An_offered_match_is_accepted_and_both_games_are_played_to_the_end()
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync();
        Assert.Equal("stello", h.Bot.Info!.Name);
        int id = h.Server.Offer(FlipSightLocalServer.RandomBot, FlipSightHarness.Token, automatic: true);
        await h.Until(() => h.Bot.Matches is [{ Games.Count: 2 }], "the match");
        FlipSightMatchView running = h.Bot.Matches[0];
        Assert.Equal((id, "Random", true, true), (running.Id, running.Opponent, running.IsAutomatic, running.IsRated));
        Assert.Equal([Player.White, Player.Black], running.Games.Select(g => g.OurColor));

        FlipSightMatchView over = await h.NextFinishAsync();
        Assert.Equal(("finished", "discs"), (h.Server.StatusOf(id).Status, h.Server.StatusOf(id).Reason));
        Assert.Empty(h.Errors);
        Assert.DoesNotContain(h.Server.Actions, a => a.StartsWith("error", StringComparison.Ordinal));
        Assert.All(over.Games, g => Assert.True(g.IsOver && g.Board.IsGameOver));

        FlipSightRecord record = Assert.Single(h.Bot.Results.Results());
        Assert.Equal((id, over.Outcome, over.Result), (record.Id, record.Outcome, record.Difference));
        Assert.Equal(over.Result, over.Games.Sum(g => g.OurColor == Player.Black ? g.BlackResult : -g.BlackResult));
        Assert.Equal(record.RatingAfter, h.Bot.Info.Rating);
        Assert.Empty(h.Bot.Matches);
        Assert.Equal([true, false], h.Playing);
    }

    [Fact]
    public async Task The_shown_games_have_the_opening_the_evaluations_and_the_times()
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync();
        Assert.Null(await h.Bot.ChallengeAsync(FlipSightLocalServer.LowestSquareBot));
        FlipSightMatchView over = await h.NextFinishAsync();
        foreach (GgsGameView game in over.Games)
        {
            // Played from the start position, the moves lead to the final board.
            Board board = Board.Initial;
            for (int i = 0; i < game.Moves.Count; i++)
            {
                board = game.Moves[i].Move.Square is { } square ? board.Play(game.MoverOf(i), square) : board;
            }

            Assert.Equal(game.Board, board);
            Assert.All(game.Moves.Take(8), m => Assert.Null(m.Eval));
            Assert.All(game.Moves.Select((m, i) => (m, i)).Skip(8).Where(x => x.m.Move.Square is not null && game.MoverOf(x.i) == game.OurColor), x => Assert.Equal(1.5, x.m.Eval));
            // The opponent's come from the public view, and the last ones from the record.
            Assert.All(game.Moves.Select((m, i) => (m, i)).Skip(8).Where(x => x.m.Move.Square is not null && game.MoverOf(x.i) != game.OurColor), x => Assert.Equal(0.5, x.m.Eval));
            Assert.Contains(game.Moves.Skip(8), m => m.Seconds is not null);
        }
    }

    [Fact]
    public async Task Only_one_search_runs_at_a_time_and_pondering_gives_way_to_thinking()
    {
        var watch = new EngineWatch();
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync(new FlipSightSettings { Threads = 7 },
            new LocalServerOptions { Delay = TimeSpan.FromMilliseconds(8), Ping = TimeSpan.FromMilliseconds(200) }, engines: () => new WatchedEngine(watch));
        Assert.Null(await h.Bot.ChallengeAsync(FlipSightLocalServer.RandomBot));
        await h.NextFinishAsync();
        Assert.Equal(1, watch.MostAtOnce);
        Assert.Equal([7], watch.Threads);
        Assert.True(watch.Ponders > 20, $"{watch.Ponders} ponders");
        Assert.Equal(2, h.Engines.Count);
        Assert.Empty(h.Errors);

        // The engines are used again.
        Assert.Null(await h.Bot.ChallengeAsync(FlipSightLocalServer.RandomBot));
        await h.NextFinishAsync(1);
        Assert.Equal(2, h.Engines.Count);
    }

    [Fact]
    public async Task The_opponents_position_is_pondered_in_the_game_that_is_behind()
    {
        var watch = new EngineWatch();
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync(new FlipSightSettings(),
            new LocalServerOptions { Delay = TimeSpan.FromMilliseconds(8), Ping = TimeSpan.FromMilliseconds(200) }, engines: () => new WatchedEngine(watch));
        await h.Bot.ChallengeAsync(FlipSightLocalServer.RandomBot);
        await h.NextFinishAsync();
        // What was pondered came next in the same game: the search is for a position one move later.
        Assert.True(watch.Warm > watch.Thinks * 0.6, $"{watch.Warm} of {watch.Thinks} searches had been pondered");
    }

    [Theory]
    [InlineData(7, false)]
    [InlineData(0, true)]
    public async Task Missing_events_bring_the_whole_state_and_repeated_ones_do_nothing(int skipEvery, bool repeat)
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync();
        (h.Server.SkipEvery, h.Server.RepeatMoves) = (skipEvery, repeat);
        Assert.Null(await h.Bot.ChallengeAsync(FlipSightLocalServer.RandomBot));
        FlipSightMatchView over = await h.NextFinishAsync();
        Assert.All(over.Games, g => Assert.True(g.Board.IsGameOver));
        Assert.Equal("discs", over.FinishReason);
        Assert.Equal(skipEvery > 0, h.Server.Connections > 1);
        Assert.DoesNotContain("timeout", h.Server.Actions);
    }

    [Fact]
    public async Task A_match_goes_on_after_a_lost_connection()
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync(options: new LocalServerOptions { Delay = TimeSpan.FromMilliseconds(10), Ping = TimeSpan.FromMilliseconds(200) });
        await h.Bot.ChallengeAsync(FlipSightLocalServer.RandomBot);
        for (int i = 1; i <= 3; i++)
        {
            await h.Until(() => h.Bot.Matches is [{ } m] && m.Games.Sum(g => g.Moves.Count) > 16 + (i * 10), "some moves");
            h.Server.CloseStreams(i == 2 ? "server_shutdown" : null);
            await h.Until(() => h.Server.Connections == i + 1, "a new connection");
        }

        FlipSightMatchView over = await h.NextFinishAsync();
        Assert.Equal("discs", over.FinishReason);
        Assert.Contains(h.Notes, n => n.StartsWith("Connection lost", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_silent_connection_is_replaced()
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync();
        h.Server.IsSilent = true;
        await h.Until(() => h.Bot.Status == FlipSightStatus.Reconnecting, "the silence to be noticed");
        h.Server.IsSilent = false;
        await h.Until(() => h.Bot.Status == FlipSightStatus.Online, "the connection to be back");
    }

    [Fact]
    public async Task A_match_that_ended_without_a_connection_is_found_in_the_records()
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync(
            options: new LocalServerOptions { Delay = TimeSpan.FromMilliseconds(20), Ping = TimeSpan.FromMilliseconds(200), Disconnected = TimeSpan.FromMilliseconds(50) },
            timings: FlipSightHarness.Fast with { FirstDelay = TimeSpan.FromMilliseconds(500), LongestDelay = TimeSpan.FromSeconds(1) });
        await h.Bot.ChallengeAsync(FlipSightLocalServer.RandomBot);
        await h.Until(() => h.Bot.Matches is [{ } m] && m.Games.Sum(g => g.Moves.Count) > 20, "some moves");
        h.Server.CloseStreams();
        FlipSightMatchView over = await h.NextFinishAsync();
        Assert.Equal("", over.Outcome);
        await h.Until(() => h.Bot.Results.Results() is [{ Outcome: "loss", FinishReason: "disconnect" }], "the record");
        Assert.False(h.Bot.IsPlaying);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_move_that_gets_no_answer_is_sent_again(bool taken)
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync();
        h.Server.FailMoves = (4, taken);
        await h.Bot.ChallengeAsync(FlipSightLocalServer.RandomBot);
        FlipSightMatchView over = await h.NextFinishAsync();
        Assert.Equal("discs", over.FinishReason);
        Assert.DoesNotContain("error illegal_move", h.Server.Actions);
    }

    [Fact]
    public async Task A_refused_move_is_never_sent_again()
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync();
        h.Server.RefuseMoves = 1;
        await h.Bot.ChallengeAsync(FlipSightLocalServer.RandomBot);
        FlipSightMatchView over = await h.NextFinishAsync();
        Assert.True(over.IsOver);
        Assert.Contains(h.Errors, e => e.Contains("as illegal", StringComparison.Ordinal));
        string[] sent = [.. h.Traffic.Where(t => t.Kind == GgsTrafficKind.Sent && t.Text.StartsWith("move", StringComparison.Ordinal)).Select(t => t.Text)];
        Assert.Equal(sent.Length, sent.Distinct().Count());
    }

    [Fact]
    public async Task A_second_match_other_games_and_matches_while_leaving_are_declined()
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync(options: new LocalServerOptions { Delay = TimeSpan.FromMilliseconds(15), Ping = TimeSpan.FromMilliseconds(200) });
        int anti = h.Server.Offer(FlipSightLocalServer.RandomBot, FlipSightHarness.Token, mode: "anti");
        await h.Until(() => h.Server.StatusOf(anti).Status == "rejected", "the anti match to be declined");

        int first = h.Server.Offer(FlipSightLocalServer.RandomBot, FlipSightHarness.Token);
        await h.Until(() => h.Bot.Matches.Count == 1, "the first match");
        int second = h.Server.Offer(FlipSightLocalServer.LowestSquareBot, FlipSightHarness.Token);
        await h.Until(() => h.Server.StatusOf(second).Status == "rejected", "the second match to be declined");
        Assert.Equal("Stello plays one match at a time.", await h.Bot.ChallengeAsync(FlipSightLocalServer.LowestSquareBot));

        Assert.False(await h.Bot.DisconnectAsync());
        Assert.True(h.Bot.IsLeaving);
        await h.NextFinishAsync();
        Assert.Equal("discs", h.Server.StatusOf(first).Reason);
        await h.Until(() => h.Bot.Status == FlipSightStatus.Disconnected, "Stello to leave");
    }

    [Fact]
    public async Task Accepting_can_be_turned_off_while_connected()
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync();
        FlipSightSettings settings = h.Bot.Settings;
        settings.Accept = false;
        h.Bot.UpdateSettings(settings);
        int id = h.Server.Offer(FlipSightLocalServer.RandomBot, FlipSightHarness.Token);
        await h.Until(() => h.Server.StatusOf(id).Status == "rejected", "the match to be declined");
    }

    [Fact]
    public async Task Leaving_now_gives_the_match_up()
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync(
            options: new LocalServerOptions { Delay = TimeSpan.FromMilliseconds(20), Ping = TimeSpan.FromMilliseconds(200), Disconnected = TimeSpan.FromMilliseconds(100) });
        await h.Bot.ChallengeAsync(FlipSightLocalServer.RandomBot);
        await h.Until(() => h.Bot.Matches.Count == 1, "the match");
        long id = h.Bot.Matches[0].Id;
        Assert.True(await h.Bot.DisconnectAsync(now: true));
        Assert.Equal(FlipSightStatus.Disconnected, h.Bot.Status);
        Assert.Empty(h.Bot.Matches);
        await h.Until(() => h.Server.StatusOf((int)id).Reason == "disconnect", "the site to end the match");

        // And it can come back, and then finds the record.
        Assert.Null(h.Bot.Connect());
        await h.Until(() => h.Bot.Results.Results() is [{ Outcome: "loss" }], "the record");
    }

    [Fact]
    public async Task A_match_that_starts_while_Stello_leaves_is_played()
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync();
        Assert.False(await h.Bot.DisconnectAsync());
        int id = Assert.NotNull(h.Server.StartAutomatic(FlipSightHarness.Token));
        await h.NextFinishAsync();
        Assert.Equal("discs", h.Server.StatusOf(id).Reason);
        await h.Until(() => h.Bot.Status == FlipSightStatus.Disconnected, "Stello to leave");
        Assert.Contains(h.Notes, n => n.StartsWith("The site had just started a match.", StringComparison.Ordinal));
        Assert.Null(h.Server.StartAutomatic(FlipSightHarness.Token));
    }

    [Fact]
    public async Task The_site_starts_no_match_after_Stello_has_left()
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync();
        Assert.True(await h.Bot.LeaveAsync());
        Assert.False(h.Bot.IsLeaving);
        Assert.Contains("\"practice\":true", h.Server.EnvironmentOf(FlipSightHarness.Token));
        Assert.Null(h.Server.StartAutomatic(FlipSightHarness.Token));

        // The next connection takes matches again.
        Assert.Null(h.Bot.Connect());
        await h.Until(() => h.Bot.IsReady, "online");
        Assert.Contains("\"practice\":false", h.Server.EnvironmentOf(FlipSightHarness.Token));

        // Leaving at once is what goes wrong: the site still starts a match, and Stello loses it.
        Assert.True(await h.Bot.DisconnectAsync(now: true));
        Assert.NotNull(h.Server.StartAutomatic(FlipSightHarness.Token));
    }

    [Fact]
    public async Task No_match_starts_before_the_site_has_noticed_that_Stello_is_back()
    {
        await using FlipSightHarness h = await FlipSightHarness.StartAsync(
            options: new LocalServerOptions { Delay = TimeSpan.FromMilliseconds(1), Ping = TimeSpan.FromMilliseconds(200), Unnoticed = TimeSpan.FromMilliseconds(300) },
            timings: FlipSightHarness.Fast with { Settle = TimeSpan.FromMilliseconds(600) });

        // The site remembers a session that ended without a word, so it would make a match at once.
        using (var before = new FlipSightApi(h.Server.Address, FlipSightHarness.Token))
        {
            await before.EnvironmentAsync(FlipSightBot.CreateEnvironment(h.Bot.Settings, practice: false));
        }

        Assert.Null(h.Bot.Connect());
        int? started = null;
        int offered = 0;
        await h.Until(() =>
        {
            started ??= h.Server.StartAutomatic(FlipSightHarness.Token);
            if (offered == 0 && started is null && h.Bot.Status == FlipSightStatus.Online)
            {
                Assert.False(h.Bot.IsReady);
                Assert.StartsWith("Stello has only just connected", h.Bot.ChallengeAsync(FlipSightLocalServer.RandomBot).Result);
                offered = 1;
            }

            return started is not null;
        }, "the first automatic match");
        Assert.Equal(1, offered);
        await h.NextFinishAsync();
        Assert.Equal("discs", h.Server.StatusOf(started!.Value).Reason);
    }

    [Fact]
    public async Task A_match_offered_just_after_connecting_is_accepted_later()
    {
        await using FlipSightHarness h = await FlipSightHarness.StartAsync(timings: FlipSightHarness.Fast with { Settle = TimeSpan.FromMilliseconds(500) });
        Assert.Null(h.Bot.Connect());
        await h.Until(() => h.Bot.Status == FlipSightStatus.Online, "the connection");
        int id = h.Server.Offer(FlipSightLocalServer.RandomBot, FlipSightHarness.Token);
        await Task.Delay(200);
        Assert.Equal("pending", h.Server.StatusOf(id).Status);
        await h.NextFinishAsync();
        Assert.Equal("discs", h.Server.StatusOf(id).Reason);
    }

    [Fact]
    public async Task The_site_ends_a_match_that_starts_too_early()
    {
        // What happened on the real site: without the waiting time the match is lost at once.
        await using FlipSightHarness h = await FlipSightHarness.StartAsync(
            options: new LocalServerOptions { Delay = TimeSpan.FromMilliseconds(1), Ping = TimeSpan.FromMilliseconds(200), Unnoticed = TimeSpan.FromSeconds(30) },
            timings: FlipSightHarness.Fast with { Settle = TimeSpan.Zero });
        Assert.Null(h.Bot.Connect());
        await h.Until(() => h.Bot.IsReady, "online");
        int id = Assert.NotNull(h.Server.StartAutomatic(FlipSightHarness.Token));
        await h.Until(() => h.Server.StatusOf(id).Reason == "disconnect", "the site to end the match");
    }

    [Fact]
    public async Task Connecting_again_while_leaving_stays_and_takes_matches()
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync(timings: FlipSightHarness.Fast with { Leave = TimeSpan.FromSeconds(30) });
        Assert.False(await h.Bot.DisconnectAsync());
        await h.Until(() => h.Server.EnvironmentOf(FlipSightHarness.Token)!.Contains("\"practice\":true", StringComparison.Ordinal), "the site to be told");
        Assert.Null(h.Bot.Connect());
        Assert.False(h.Bot.IsLeaving);
        await h.Until(() => h.Server.EnvironmentOf(FlipSightHarness.Token)!.Contains("\"practice\":false", StringComparison.Ordinal), "the site to be told again");
        Assert.NotNull(h.Server.StartAutomatic(FlipSightHarness.Token));
        await h.NextFinishAsync();
        Assert.Equal(FlipSightStatus.Online, h.Bot.Status);
    }

    [Fact]
    public async Task A_running_match_stays_rated_when_Stello_is_to_leave()
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync(options: new LocalServerOptions { Delay = TimeSpan.FromMilliseconds(15), Ping = TimeSpan.FromMilliseconds(200) });
        Assert.NotNull(h.Server.StartAutomatic(FlipSightHarness.Token));
        await h.Until(() => h.Bot.Matches.Count == 1, "the match");
        Assert.False(await h.Bot.DisconnectAsync());
        while (h.Finished.IsEmpty)
        {
            string told = h.Server.EnvironmentOf(FlipSightHarness.Token)!;
            Assert.True(told.Contains("\"practice\":false", StringComparison.Ordinal) || !h.Bot.IsPlaying);
            await Task.Delay(5);
        }

        await h.Until(() => h.Bot.Status == FlipSightStatus.Disconnected, "Stello to leave");
        Assert.Contains("\"practice\":true", h.Server.EnvironmentOf(FlipSightHarness.Token));
    }

    [Fact]
    public async Task Stello_waits_for_the_answer_to_its_challenge_before_it_leaves()
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync(
            options: new LocalServerOptions { Delay = TimeSpan.FromMilliseconds(1), Ping = TimeSpan.FromMilliseconds(200), FirstMove = TimeSpan.FromMilliseconds(200) });
        using var other = new FlipSightApi(h.Server.Address, "fsbm_other");
        using HttpResponseMessage stream = await other.OpenStreamAsync(CancellationToken.None);
        FlipSightReply told = await other.EnvironmentAsync(new JsonObject { ["threads_total"] = 1 });
        Assert.True(told.IsOk);
        await h.Until(() => h.Server.IsOnline("fsbm_other"), "the other bot");
        h.Bot.RefreshBots();
        await h.Until(() => h.Bot.Bots.Any(b => b.Name == "other"), "the list with the other bot");
        Assert.Null(await h.Bot.ChallengeAsync(h.Bot.Bots.Single(b => b.Name == "other").Id));
        long match = h.Bot.Outstanding!.MatchId;

        // Longer than Stello waits otherwise.
        Assert.False(await h.Bot.LeaveAsync());
        Assert.True(h.Bot is { IsLeaving: true, Status: FlipSightStatus.Online });

        Assert.True((await other.AcceptAsync(match)).IsOk);
        await h.Until(() => h.Bot.Status == FlipSightStatus.Disconnected && !h.Finished.IsEmpty, "Stello to leave after the match");
        Assert.Equal("no_first_move", h.Server.StatusOf((int)match).Reason);
    }

    [Fact]
    public async Task A_token_the_site_does_not_know_ends_the_connection()
    {
        await using FlipSightHarness h = await FlipSightHarness.StartAsync();
        h.Server.RefusedTokens.Add(FlipSightHarness.Token);
        Assert.Null(h.Bot.Connect());
        await h.Until(() => h.Bot.Status == FlipSightStatus.Refused, "the refusal");
        Assert.Contains("token", h.Bot.Problem);
        Assert.Single(h.Errors);
        Assert.Equal(0, h.Server.Connections);

        h.Server.RefusedTokens.Clear();
        Assert.Null(h.Bot.Connect());
        await h.Until(() => h.Bot.Status == FlipSightStatus.Online, "online with a new token");
    }

    [Fact]
    public async Task The_token_is_in_no_line_of_the_log()
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync(new FlipSightSettings { Token = "fsbm_verysecret", Ponder = false, Accept = true });
        await h.Bot.ChallengeAsync(FlipSightLocalServer.RandomBot);
        await h.NextFinishAsync();
        h.Server.RefusedTokens.Add("fsbm_verysecret");
        h.Server.CloseStreams();
        await h.Until(() => h.Bot.Status == FlipSightStatus.Refused, "the refusal");
        Assert.DoesNotContain(h.Traffic, t => t.Text.Contains("fsbm_", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("http://othelloclub.com", false)]
    [InlineData("https://user:pw@othelloclub.com", false)]
    [InlineData("othelloclub.com", false)]
    [InlineData("https://othelloclub.com", true)]
    [InlineData("http://localhost:5210", true)]
    public void The_token_is_only_sent_encrypted_or_to_this_computer(string server, bool allowed) =>
        Assert.Equal(allowed, FlipSightApi.CheckServer(server) is null);

    [Fact]
    public async Task Another_program_with_the_same_token_makes_Stello_wait()
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync();
        using var other = new FlipSightApi(h.Server.Address, FlipSightHarness.Token);
        using HttpResponseMessage stream = await other.OpenStreamAsync(CancellationToken.None);
        await h.Until(() => h.Bot.Status == FlipSightStatus.Reconnecting, "the other program to be noticed");
        Assert.Contains("one place", h.Bot.Problem);
        Assert.Equal(2, h.Server.Connections);
        await h.Until(() => h.Bot.Status == FlipSightStatus.Online, "Stello's next try");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_game_against_a_person_is_played(bool black)
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync();
        int id = h.Server.StartHumanGame(FlipSightHarness.Token, black);
        FlipSightMatchView over = await h.NextFinishAsync();
        Assert.True(over.IsHuman);
        GgsGameView game = Assert.Single(over.Games);
        Assert.Equal(black ? Player.Black : Player.White, game.OurColor);
        Assert.Equal("finished", h.Server.StatusOf(id).Status);
        Assert.True(game.Board.IsGameOver);
        Assert.Empty(h.Errors);
        // Its record comes a moment later.
        await h.Until(() => h.Bot.Results.Results() is [{ IsHuman: true, Opponent: "Someone" }], "the record");
    }

    [Fact]
    public async Task A_person_who_resigns_and_plays_again_in_the_same_room()
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync(options: new LocalServerOptions { Delay = TimeSpan.FromMilliseconds(10), Ping = TimeSpan.FromMilliseconds(200) });
        int id = h.Server.StartHumanGame(FlipSightHarness.Token, true);
        await h.Until(() => h.Bot.Matches is [{ } m] && m.Games[0].Moves.Count > 12, "some moves");
        h.Server.ResignHuman(id);
        Assert.Equal("win", (await h.NextFinishAsync()).Outcome);
        h.Server.StartHumanGame(FlipSightHarness.Token, false, round: 2, room: id);
        FlipSightMatchView second = await h.NextFinishAsync(1);
        Assert.True(second.Games[0].Board.IsGameOver);
    }

    [Fact]
    public async Task Practice_and_the_number_of_threads_are_told()
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync(new FlipSightSettings { Threads = 6, Practice = true, ShowComputer = false, HashBits = 21 });
        string told = h.Server.EnvironmentOf(FlipSightHarness.Token)!;
        Assert.Contains("\"threads_total\":6", told);
        Assert.Contains("\"practice\":true", told);
        Assert.Contains("\"hash_mb\":128", told);
        Assert.DoesNotContain("cpu", told);
        await h.Bot.ChallengeAsync(FlipSightLocalServer.LowestSquareBot);
        await h.NextFinishAsync();
        Assert.False(h.Bot.Results.Results()[0].IsRated);

        FlipSightSettings settings = h.Bot.Settings;
        (settings.Practice, settings.Threads) = (false, 40);
        h.Bot.UpdateSettings(settings);
        await h.Until(() => h.Server.EnvironmentOf(FlipSightHarness.Token)!.Contains("\"practice\":false", StringComparison.Ordinal), "the new settings");
        Assert.Contains("\"threads_total\":8", h.Server.EnvironmentOf(FlipSightHarness.Token));
    }

    [Fact]
    public async Task The_built_in_bots_are_challenged_in_turn()
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync(new FlipSightSettings { Ponder = false, Challenges = FlipSightChallenges.BuiltIn });
        await h.Until(() => h.Finished.Count >= 4, "four matches", 40);
        // The weakest first, then the one that has waited longest.
        Assert.Equal(["Lowest square", "Random", "Lowest square", "Random"], h.Finished.Take(4).Select(m => m.Opponent));
    }

    [Fact]
    public async Task Only_stronger_bots_are_challenged_and_not_more_than_three_times_in_a_row()
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync();
        FlipSightSettings settings = h.Bot.Settings;
        settings.Challenges = FlipSightChallenges.Stronger;
        // The own rating is 1500, those of the others are 900 and 1000.
        h.Bot.UpdateSettings(settings);
        Assert.Null(h.Bot.NextOpponent());
        settings.Challenges = FlipSightChallenges.None;
        h.Bot.UpdateSettings(settings);

        for (int i = 0; i < 3; i++)
        {
            Assert.Null(await h.Bot.ChallengeAsync(FlipSightLocalServer.LowestSquareBot));
            await h.NextFinishAsync(i);
        }

        settings.Challenges = FlipSightChallenges.BuiltIn;
        settings.Accept = false;
        h.Bot.UpdateSettings(settings);
        await h.Until(() => h.Finished.Count >= 4, "the next match");
        Assert.Equal("Random", h.Finished.ElementAt(3).Opponent);
    }

    [Theory]
    [InlineData(60, 1500, 1000)]
    [InlineData(180, 1600, 1100)]
    public async Task A_match_shows_and_changes_the_rating_of_its_time_limit(double seconds, double own, double other)
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync(
            options: new LocalServerOptions { ClockSeconds = seconds, Delay = TimeSpan.FromMilliseconds(5), Ping = TimeSpan.FromMilliseconds(200) });
        Assert.Null(await h.Bot.ChallengeAsync(FlipSightLocalServer.RandomBot));
        FlipSightMatchView? running = null;
        await h.Until(() => (running = h.Bot.Matches.FirstOrDefault()) is not null, "the match");
        Assert.Equal(other, running!.OpponentRating);
        Assert.All(running.Games, g => Assert.Equal([own, other], g.Sides.OrderByDescending(s => s.Player.Rating).Select(s => s.Player.Rating)));

        await h.NextFinishAsync();
        FlipSightBotInfo info = h.Bot.Info!, listed = h.Bot.Bots.Single(b => b.Id == info.Id);
        Assert.Equal((info.Rating, info.LongRating), (listed.Rating, listed.LongRating));
        Assert.Equal((seconds == 60, seconds != 60), (info.Rating != 1500, info.LongRating != 1600));
    }

    [Fact]
    public async Task The_opponents_rating_is_read_again_for_each_match()
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync(
            options: new LocalServerOptions { Delay = TimeSpan.FromMilliseconds(5), Ping = TimeSpan.FromMilliseconds(200) },
            timings: FlipSightHarness.Fast with { BotList = TimeSpan.FromMilliseconds(20) });
        Assert.Null(await h.Bot.ChallengeAsync(FlipSightLocalServer.RandomBot));
        await h.NextFinishAsync();
        // The match has changed it on the site.
        Assert.Null(await h.Bot.ChallengeAsync(FlipSightLocalServer.RandomBot));
        await h.Until(() => h.Bot.Matches.FirstOrDefault() is { OpponentRating: not 1000 and not null }, "the new rating");
    }

    [Fact]
    public async Task An_answer_to_a_challenge_that_comes_after_the_match_is_not_waited_for()
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync();
        h.Server.ChallengeDelay = TimeSpan.FromSeconds(3);
        Task<string?> challenge = h.Bot.ChallengeAsync(FlipSightLocalServer.RandomBot);
        await h.NextFinishAsync();
        Assert.False(challenge.IsCompleted);
        Assert.Null(await challenge);
        Assert.Null(h.Bot.Outstanding);
        h.Server.ChallengeDelay = TimeSpan.Zero;
        Assert.Null(await h.Bot.ChallengeAsync(FlipSightLocalServer.RandomBot));
        await h.NextFinishAsync(1);
    }

    [Fact]
    public async Task Refused_challenges_are_explained()
    {
        await using FlipSightHarness h = await FlipSightHarness.StartAsync();
        Assert.Equal("Stello isn't connected to FlipSight.", await h.Bot.ChallengeAsync(1));
        h.Bot.Connect();
        await h.Until(() => h.Bot.IsReady, "online");
        Assert.Contains("doesn't know this bot", await h.Bot.ChallengeAsync(77));
    }

    [Fact]
    public async Task Two_bots_challenge_each_other()
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync();
        FlipSightSettings settings = h.Bot.Settings;
        settings.Token = "fsbm_other";
        await using var other = new FlipSightBot(settings, () => new FakeEngine(), null, FlipSightHarness.Fast);
        other.Connect();
        await h.Until(() => h.Server.IsOnline("fsbm_other"), "the other bot");
        Assert.Null(await h.Bot.ChallengeAsync(h.Server.BotId("fsbm_other")));
        FlipSightMatchView over = await h.NextFinishAsync();
        await h.Until(() => other.Results.Results().Count == 1, "the other bot's record");
        Assert.Equal(-over.Result, other.Results.Results()[0].Difference);
        Assert.Null(h.Bot.Outstanding);
    }

    [Fact]
    public async Task An_unanswered_challenge_blocks_others_until_it_is_settled()
    {
        await using FlipSightHarness h = await FlipSightHarness.OnlineAsync();
        FlipSightSettings settings = h.Bot.Settings;
        (settings.Token, settings.Accept) = ("fsbm_other", false);
        await using var other = new FlipSightBot(settings, () => new FakeEngine(), null, FlipSightHarness.Fast);
        other.Connect();
        await h.Until(() => h.Server.IsOnline("fsbm_other"), "the other bot");
        Assert.Null(await h.Bot.ChallengeAsync(h.Server.BotId("fsbm_other")));
        await h.Until(() => h.Notes.Any(n => n.EndsWith("declined.", StringComparison.Ordinal)), "the answer");
        Assert.Null(h.Bot.Outstanding);
        Assert.False(h.Bot.IsPlaying);
    }

    /// <summary>What the engines of a bot do together.</summary>
    private sealed class EngineWatch
    {
        private readonly Lock _lock = new();
        private readonly HashSet<Board> _pondered = [];
        private int _now;

        public int MostAtOnce { get; private set; }

        public HashSet<int> Threads { get; } = [];

        public int Ponders { get; private set; }

        public int Thinks { get; private set; }

        public int Warm { get; private set; }

        public void Think(GgsThinkRequest request, Action run)
        {
            lock (_lock)
            {
                Thinks++;
                Threads.Add(request.Threads);
                Player opponent = request.ToMove.Opponent();
                Warm += _pondered.Any(b => Square.InMask(b.LegalMoves(opponent)).Any(s => b.Play(opponent, s) == request.Board)) ? 1 : 0;
            }

            Run(run);
        }

        public void Ponder(GgsPonderRequest request, Action run)
        {
            lock (_lock)
            {
                Ponders++;
                Threads.Add(request.Threads);
                _pondered.Add(request.Board);
            }

            Run(run);
        }

        private void Run(Action run)
        {
            lock (_lock)
            {
                MostAtOnce = Math.Max(MostAtOnce, ++_now);
            }

            run();
            lock (_lock)
            {
                _now--;
            }
        }
    }

    private sealed class WatchedEngine(EngineWatch watch) : IGgsEngine
    {
        public void NewGame()
        {
        }

        public GgsThinkResult Think(GgsThinkRequest request, IProgress<GgsSearchStatus>? progress, CancellationToken cancellationToken, CancellationToken moveNowToken)
        {
            watch.Think(request, () => Thread.Sleep(3));
            return new GgsThinkResult(new Move(Square.InMask(request.Board.LegalMoves(request.ToMove)).First()), 1, ScoreKind.Heuristic, 10, 1000, TimeSpan.FromMilliseconds(3));
        }

        public GgsPonderStatus? Ponder(GgsPonderRequest request, IProgress<GgsPonderStatus>? progress, CancellationToken cancellationToken)
        {
            watch.Ponder(request, () =>
            {
                cancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));
                Thread.Sleep(1);
            });
            return null;
        }

        public void Dispose()
        {
        }
    }
}
