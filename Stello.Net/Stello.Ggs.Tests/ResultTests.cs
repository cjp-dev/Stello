using System.Globalization;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.Tests;

/// <summary>Finished matches: how the bot reports them, the results file, the Results tab and the rating graph.</summary>
public sealed class ResultTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("stello-results").FullName;

    private string FilePath => Path.Combine(_folder, "data", GgsResultStore.FileName);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static async Task<(BotHarness, List<GgsMatchResult>)> ReplayAsync(string capture, string login)
    {
        var h = new BotHarness(login);
        await h.LoginAsync();
        var results = new List<GgsMatchResult>();
        h.Bot.MatchFinished += (result, games) =>
        {
            Assert.Equal(result.Games.Count, games.Count);
            results.Add(result);
        };
        foreach (GgsMessage message in Capture.Load(capture).Messages().Where(m => !m.Header.Contains("Enter ")))
        {
            h.Connection.Deliver(message);
        }

        return (h, results);
    }

    private static GgsMatchResult Rated(int day, double before, double? after, string type = "8", double result = 4, string? id = null) =>
        new(new DateTime(2026, 12, day, 12, 0, 0, DateTimeKind.Utc), "stello", "ant", type, result) { Rated = true, Rating = before, NewRating = after, ArchiveId = id };

    private static string Board(string id, string black, string white) =>
        $"/os: join {id} 8 K?\n|0 move(s)\n|{black,-8} (1720.0 *) 02:00,0:0//02:00,0:0\n|{white,-8} (1800.0 O) 02:00,0:0//02:00,0:0\n|\n|   A B C D E F G H\n"
        + "| 1 - - - - - - - - 1 \n| 2 - - - - - - - - 2 \n| 3 - - - - - - - - 3 \n| 4 - - - O * - - - 4 \n| 5 - - - * O - - - 5 \n"
        + "| 6 - - - - - - - - 6 \n| 7 - - - - - - - - 7 \n| 8 - - - - - - - - 8 \n|   A B C D E F G H\n|\n|* to move";

    [Fact]
    public void History_and_rating_updates_parse()
    {
        List<GgsHistoryMessage> lists = [.. Capture.Load("capture-history.txt").Messages().Select(GgsParser.Parse).OfType<GgsHistoryMessage>()];
        Assert.Equal([("stlcap1", 0), ("Forest", 32), ("OO7", 32), ("ant", 32)], lists.Select(l => (l.Login, l.Games.Count)));
        Assert.Contains(
            new GgsHistoryGame(".93715", new DateTime(2026, 12, 22, 12, 15, 14, DateTimeKind.Utc), new GgsPlayer("Forest", 2474), new GgsPlayer("piglet", 2360), 5, "s8r16"),
            lists[1].Games);

        // From the server's source: unregistered logins can't play rated games.
        var update = (GgsRatingUpdateMessage)GgsParser.Parse(new GgsMessage("/os: rating_update .9",
            ["stello   1720.00 @ 350.00   +25.12 -> 1745.12 @ 301.50", "ant      1219.20 @  98.60    -3.00 -> 1216.20 @  98.10"]))!;
        Assert.Equal(".9", update.MatchId);
        Assert.Equal((new GgsRating(1720, 350), new GgsRating(1745.12, 301.5)), update.Players["stello"]);
        Assert.Equal(new GgsRating(1216.2, 98.1), update.Players["ant"].After);
    }

    [Fact]
    public void Server_dates_are_US_Central_time()
    {
        Assert.Equal(new DateTime(2026, 12, 28, 10, 24, 47), GgsTime.FromServer(new DateTime(2026, 12, 28, 4, 24, 47)));
        Assert.Equal(new DateTime(2026, 7, 1, 9, 0, 0), GgsTime.FromServer(new DateTime(2026, 7, 1, 4, 0, 0)));
        Assert.Equal(DateTimeKind.Utc, GgsTime.FromServer(new DateTime(2026, 3, 8, 2, 30, 0)).Kind);
    }

    [Fact]
    public async Task Captured_matches_are_reported_from_Stellos_side()
    {
        (BotHarness h, List<GgsMatchResult> results) = await ReplayAsync("capture-break-resign.txt", "stlcap2");
        await using (h)
        {
            Assert.Equal([null, -64], results.Select(r => r.Result));
            Assert.All(results, r => Assert.True(r is { Opponent: "stlcap1", Login: "stlcap2", Rated: false, Rating: 1720, NewRating: null, Type: "8b", RatingKey: "8" }));
            Assert.Equal(GgsEnding.BrokenOff, Assert.Single(results[0].Games).Ending);
            Assert.Equal(new GgsGameResult(false, -64, GgsEnding.Resigned) { By = "stlcap2" }, Assert.Single(results[1].Games));
        }

        (h, results) = await ReplayAsync("capture-synchro-asker.txt", "stlcap1");
        await using (h)
        {
            Assert.Equal([-1, -15], results.Select(r => r.Result));
            Assert.All(results, r =>
            {
                Assert.Equal(2, r.Games.Count);
                Assert.Equal(r.Result, r.Games.Average(g => g.Result));
                Assert.NotEqual(r.Games[0].Black, r.Games[1].Black);
                Assert.All(r.Games, g => Assert.Equal(GgsEnding.PlayedOut, g.Ending));
            });
        }

        (h, results) = await ReplayAsync("capture-8-8k.txt", "stlcap1");
        await using (h)
        {
            Assert.All(results, r => Assert.NotNull(r.Result));
            Assert.Contains(results, r => r.Type.StartsWith("8k", StringComparison.Ordinal) && r.Type.Length > 2 && r.RatingKey == "8");
        }
    }

    [Fact]
    public async Task Rated_matches_have_new_ratings_and_extensions_are_noted()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();
        var results = new List<GgsMatchResult>();
        h.Bot.MatchFinished += (r, _) => results.Add(r);

        h.Connection.Deliver("/os: + match .8 1720 stello 1800 ant 8 R");
        h.Connection.Deliver(Board(".8", "ant", "stello"));
        h.Connection.Deliver("/os: timeout .8 ant (*)");
        h.Connection.Deliver("/os: timeout .8 stello (O)");
        h.Connection.Deliver("/os: fatal-timeout .8 ant (*)");
        h.Connection.Deliver("/os: rating_update .8\n|stello    1720.40 @ 350.00   +80.00 -> 1800.40 @ 300.00\n|ant       1800.00 @  90.00    -9.00 -> 1791.00 @  89.00");
        h.Connection.Deliver("/os: - match .8 1720 stello 1800 ant 8 R +64.00  .94001");
        GgsMatchResult won = Assert.Single(results);
        Assert.True(won is { Result: 64, Rated: true, ArchiveId: ".94001", Rating: 1720.4, NewRating: 1800.4, OpponentRating: 1800 });
        Assert.Equal(new GgsGameResult(false, 64, GgsEnding.OutOfTime) { By = "ant", Extension = "ant" }, Assert.Single(won.Games));

        // Adjourned: not a result. Aborted: broken off.
        h.Connection.Deliver("/os: + match .9 1720 stello 1800 ant 8 R");
        h.Connection.Deliver("/os: - match .9 1720 stello 1800 ant 8 R ant left .94002");
        Assert.Single(results);
        h.Connection.Deliver("/os: + match .10 1720 stello 1800 ant 8 R");
        h.Connection.Deliver("/os: - match .10 1720 stello 1800 ant 8 R aborted");
        Assert.Null(results[1].Result);

        // An unrated match ends when the connection is lost; a rated one is kept by GGS.
        h.Connection.Deliver("/os: + match .11 1720 stello 1800 ant 8 R");
        h.Connection.Close(new IOException("lost"));
        Assert.Equal(2, results.Count);
    }

    [Fact]
    public async Task A_lost_connection_ends_an_unrated_match()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();
        var results = new List<GgsMatchResult>();
        h.Bot.MatchFinished += (r, _) => results.Add(r);
        h.Connection.Deliver("/os: + match .11 1720 stello 1800 ant 8 U");
        h.Connection.Deliver(Board(".11", "stello", "ant"));
        h.Connection.Close(new IOException("lost"));
        Assert.True(Assert.Single(results) is { Result: null, Opponent: "ant", Rated: false });
        Assert.Equal(new GgsGameResult(true, null, GgsEnding.BrokenOff), Assert.Single(results[0].Games));
    }

    [Fact]
    public async Task A_session_saves_the_match_with_its_files()
    {
        string data = Path.GetDirectoryName(FilePath)!;
        var connection = new FakeConnection();
        var store = new GgsResultStore(FilePath);
        await using (var session = new GgsSession(new GgsSettings { Login = "stello", Password = "x", LearnFromGames = false }, data, null, () => connection, _ => new FakeEngine(), results: store))
        {
            await session.Bot.ConnectAsync();
            connection.Deliver(": Enter your password.");
            connection.Deliver("READY");
            connection.Deliver("/os: history 1 stello\n|.93999   22 Dec 2026 06:15:14 1720 stello   2360 ant        -5.0 8k-3.5");
            connection.Deliver("/os: + match .8 1720 stello 1800 ant 8 U");
            connection.Deliver(Board(".8", "ant", "stello"));
            connection.Deliver("/os: - match .8 1720 stello 1800 ant 8 U +64.00");
        }

        IReadOnlyList<GgsMatchResult> saved = GgsResultStore.Load(FilePath, out string? problem).Results("stello");
        Assert.Null(problem);
        Assert.Equal([64, -5], saved.Select(r => r.Result));
        Assert.Equal(".93999", saved[1].ArchiveId);
        GgsGameResult game = Assert.Single(saved[0].Games);
        Assert.True(File.Exists(Path.Combine(data, "games", game.File!)));
        Assert.Equal((GgsEnding.Resigned, "ant"), (game.Ending, game.By));
    }

    [Fact]
    public void Results_are_saved_and_missing_ones_come_from_the_history()
    {
        var store = new GgsResultStore(FilePath);
        store.Add(Rated(20, 1720, 1745, id: ".1") with { Games = [new GgsGameResult(true, 4, GgsEnding.PlayedOut) { Extension = "ant", File = "a.ggf" }] });
        // From games.txt: the start time, and no archive number.
        store.Add(new GgsMatchResult(new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc), "stello", "bee", "s8", -3));
        File.AppendAllText(FilePath, "{\"Time\":\"x\"}\n{\"Login\":null}\ngarbage");
        GgsResultStore loaded = GgsResultStore.Load(FilePath, out _);
        Assert.Equal(2, loaded.Results("stello").Count);
        Assert.Equivalent(store.Results("stello"), loaded.Results("stello"), strict: true);

        GgsPlayer me = new("stello", 1745);
        var history = new GgsHistoryMessage("stello",
        [
            new GgsHistoryGame(".1", new DateTime(2026, 12, 20, 12, 0, 1, DateTimeKind.Utc), me, new GgsPlayer("ant", 1200), 4, "8"),
            new GgsHistoryGame(".2", new DateTime(2026, 12, 21, 12, 20, 0, DateTimeKind.Utc), new GgsPlayer("bee", 1800), me, 3, "s8"),
            new GgsHistoryGame(".3", new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc), new GgsPlayer("bee", 1800), me, 7, "s8r20"),
        ]);
        Assert.Equal(1, loaded.AddMissing(history));
        Assert.Equal(0, loaded.AddMissing(history));
        GgsMatchResult added = GgsResultStore.Load(FilePath, out _).Results("stello")[0];
        Assert.True(added is { ArchiveId: ".3", Opponent: "bee", Result: -7, Rating: 1745, OpponentRating: 1800, Rated: true, RatingKey: "8r" });

        using FileStream locked = File.Open(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        GgsResultStore.Load(FilePath, out string? problem);
        Assert.Contains("not saved", problem);
        string? error = null;
        loaded.SaveFailed += e => error = e;
        loaded.Add(Rated(23, 1, 2));
        Assert.Contains("Could not save", error);
    }

    [Fact]
    public void Earlier_games_are_imported_once()
    {
        string list = Path.Combine(_folder, GgsArchive.ListFile);
        File.WriteAllLines(list,
        [
            "2026-12-20 10:02 .31.0 s8 ant-stello +2 e6d6c3",
            "2026-12-20 10:02 .31.1 s8 stello-ant +7 e6f4c3",
            "2026-12-20 11:00 .31.0 s8r20 stello-a-b -4 8 --- *:e6",
            "2026-12-20 11:30 .5 8 a-b-stello ? e6",
            "2026-12-20 11:40 .6 8 ant-bee +2 e6",
            "damaged",
        ]);
        var store = new GgsResultStore(FilePath);
        Assert.Equal(3, store.Import(list, "stello"));
        Assert.Equal(0, store.Import(list, "stello"));
        IReadOnlyList<GgsMatchResult> results = store.Results("stello");
        Assert.Equal([("a-b", null), ("a-b", -4), ("ant", 2.5)], results.Select(r => (r.Opponent, r.Result)));
        Assert.Equal([false, true], results[2].Games.Select(g => g.Black!.Value));
        Assert.Null(results[2].Rated);
        Assert.Equal(new DateTime(2026, 12, 20, 10, 2, 0, DateTimeKind.Utc), results[2].Time);
        Assert.Equal(1, store.Import(list, "bee"));
        Assert.Equal(0, new GgsResultStore().Import(Path.Combine(_folder, "none.txt"), "stello"));
    }

    [Fact]
    public void The_tab_filters_and_sums_up()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var store = new GgsResultStore();
        store.Add(Rated(20, 1720, 1745));
        store.Add(Rated(21, 1700, null, "s8r20", -10));
        store.Add(Rated(22, 1745, 1730, "8", 0));
        store.Add(new GgsMatchResult(new DateTime(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc), "stello", "bee", "s8", 3)
        {
            Rated = false,
            Rating = 1720,
            Games =
            [
                new GgsGameResult(true, 10, GgsEnding.PlayedOut),
                new GgsGameResult(false, -4, GgsEnding.PlayedOut) { Extension = "stello" },
            ],
        });
        store.Add(new GgsMatchResult(new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc), "stello", "bee", "8", null) { Rated = false });
        IReadOnlyDictionary<string, GgsRating>? current = null;
        var view = new ResultsViewModel(() => store, () => "stello", () => current);
        view.Update();
        Assert.Equal(["", "won", "drawn", "lost", "won"], view.Rows.Select(r => r.Outcome));
        Assert.Equal("broken off", view.Rows[0].ResultText);
        Assert.Equal(("Black +10, White −4", "played out; played out, stello used the extension", ""), (view.Rows[1].GamesText, view.Rows[1].Ending, view.Rows[1].RatingText));
        Assert.Equal("1720 → 1745", view.Rows[4].RatingText);
        Assert.Equal(["Matches 4", "Won – drawn – lost 2 – 1 – 1", "Score 62 %", "Average result −0.8", "Best rating 8 1745"], view.Figures.Select(f => $"{f.Label} {f.Value}"));
        Assert.Equal(["8"], view.Ratings.Select(s => s.Key));

        // The rating after the last random-start match is the current one.
        current = new Dictionary<string, GgsRating> { ["8r"] = new(1655, 200) };
        view.Update();
        Assert.Equal([1745, 1730], view.Ratings[0].Points.Select(p => p.Rating));
        Assert.Equal(1655, Assert.Single(view.Ratings[1].Points).Rating);

        view.SelectedType = 2;
        Assert.Equal("lost", Assert.Single(view.Rows).Outcome);
        Assert.Equal(["8r"], view.Ratings.Select(s => s.Key));
        view.SelectedType = 1;
        view.OnlyRated = true;
        Assert.Equal(2, view.Rows.Count);

        store = new GgsResultStore();
        view.Update();
        Assert.Empty(view.Rows);
        Assert.False(view.HasRatings);
        Assert.Equal(["Matches 0", "Won – drawn – lost 0 – 0 – 0"], view.Figures.Select(f => $"{f.Label} {f.Value}"));
    }

    [Fact]
    public void The_graph_fits_its_area()
    {
        GgsHistoryMessage[] lists = [.. Capture.Load("capture-history.txt").Messages().Select(GgsParser.Parse).OfType<GgsHistoryMessage>().Where(l => l.Games.Count > 0)];
        foreach (GgsHistoryMessage list in lists)
        {
            IReadOnlyList<RatingSeries> series = RatingSeries.From(
                list.Games.Select(g => GgsMatchResult.From(g, list.Login)).Select(m => (m.Time, m.RatingKey, m.Rating, m.NewRating, m.Opponent)), null);
            foreach ((double width, double height) in new[] { (900.0, 180.0), (300.0, 120.0) })
            {
                var plot = new RatingPlot(series, width, height, TimeZoneInfo.Utc);
                Assert.InRange(plot.RatingTicks.Count, 2, 7);
                Assert.InRange(plot.TimeTicks.Count, 1, 8);
                Assert.Equal(plot.RatingTicks.Count, plot.RatingTicks.Select(t => t.Text).Distinct().Count());
                Assert.All(plot.Lines.SelectMany(l => l.Points), p =>
                {
                    Assert.InRange(p.X, RatingPlot.Left - 0.01, width - RatingPlot.Right + 0.01);
                    Assert.InRange(p.Y, RatingPlot.Top - 0.01, height - RatingPlot.Bottom + 0.01);
                });
                Assert.All(plot.TimeTicks.Zip(plot.TimeTicks.Skip(1)), t => Assert.True(t.Second.X - t.First.X >= 40, $"{t}"));
                RatingReadout last = plot.Nearest(10_000)!;
                Assert.Equal(plot.Lines.Max(l => l.Points[^1].X), last.X);
                Assert.Equal(plot.Lines.Count, last.Values.Count);
            }
        }
    }

    [Fact]
    public void The_graph_handles_one_match_and_none()
    {
        Assert.Null(new RatingPlot([], 500, 200).Nearest(5));
        RatingSeries one = new("8", [new RatingPoint(new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc), 1720, "m")]);
        Assert.Empty(new RatingPlot([one], 50, 200).Lines);
        var plot = new RatingPlot([one, one with { Key = "8r" }], 500, 200, TimeZoneInfo.Utc);
        Assert.Equal(RatingPlot.Left + (plot.PlotWidth / 2), plot.Lines[0].Points[0].X, 3);
        Assert.Equal(14, Math.Abs(plot.EndLabels[0].Y - plot.EndLabels[1].Y), 3);
        Assert.Equal(2, plot.Nearest(0)!.Values.Count);
    }
}
