using Stello.Engine;

namespace Stello.Ggs.Tests;

/// <summary>Finding the games of a match: Stello's files, GGS's archive and the matches of a tournament.</summary>
public sealed class ReplayFetchTests : IDisposable
{
    private static readonly TimeSpan LookTimeout = TimeSpan.FromSeconds(8);

    private static readonly DateTime Time = new(2026, 12, 31, 7, 0, 0, DateTimeKind.Utc);

    private readonly string _folder = Directory.CreateTempSubdirectory("stello-replay").FullName;
    private readonly GgsResultStore _results = new();

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private GgsReplays Source(BotHarness? h, string login = "stello") => new(new GgsArchive(_folder), _results, () => h?.Bot, () => login);

    private static GgsMessage Answer(string start) => Capture.Load("capture-look.txt").Messages().First(m => m.Header.StartsWith("/os: " + start, StringComparison.Ordinal));

    private static GgsMatchResult Archived => GgsMatchResult.From(((GgsHistoryMessage)GgsParser.Parse(Answer("history"))!).Games[0], "alpha");

    [Fact]
    public async Task A_rated_match_comes_from_the_archive_once()
    {
        await using var h = new BotHarness();
        GgsReplays source = Source(h);
        Assert.Contains("Connect to GGS", (await source.LoadAsync(Archived)).Problem);

        await h.LoginAsync();
        Task<GgsReplay> load = source.LoadAsync(Archived);
        Assert.Equal(["tell /os look .3"], h.TakeSent());
        h.Connection.Deliver(Answer("look"));
        GgsReplay replay = await load;
        Assert.Null(replay.Problem);
        Assert.Equal(["charlie", "alpha"], replay.Games.Select(g => g.Black.Name));
// The history gives alpha's average: White in the first game, Black in the second.
        Assert.Equal(replay.Match!.Result, (-replay.Games[0].BlackResult + replay.Games[1].BlackResult) / 2);
        Assert.All(replay.Games, g =>
        {
            Board last = g.BoardAt(g.Moves.Count);
            Assert.True(last.IsGameOver);
            Assert.Equal(g.BlackResult, last.Count(Player.Black) - last.Count(Player.White));
            Assert.Null(g.ToMoveAt(g.Moves.Count));
            Assert.Null(g.ClockAt(Player.Black, 5));
        });

        Assert.Equal(replay.Games, (await source.LoadAsync(Archived)).Games);
        Assert.Empty(h.TakeSent());
    }

    [Fact]
    public async Task Matches_are_asked_for_one_at_a_time()
    {
        var time = new ManualTime();
        await using var h = new BotHarness(time: time);
        await h.LoginAsync();
        Task<GgsReplay> gone = h.Bot.FetchGameAsync(".99999", "a", "b"), slow = h.Bot.FetchGameAsync(".8", "a", "b"), good = h.Bot.FetchGameAsync(".3", "charlie", "alpha"), last = h.Bot.FetchGameAsync(".4", "a", "b");
        Assert.Equal(["tell /os look .99999"], h.TakeSent());
        h.Connection.Deliver(Answer("ERR no archived match '.99999'"));
        Assert.Contains("no such match", (await gone).Problem);
        Assert.Equal(["tell /os look .8"], h.TakeSent());

        // Another match's answer doesn't count.
        h.Connection.Deliver(Answer("look"));
        Assert.False(slow.IsCompleted);
        time.Fire(LookTimeout);
        Assert.Contains("did not send", (await slow).Problem);
        Assert.Equal(["tell /os look .3"], h.TakeSent());
        h.Connection.Deliver(Answer("look"));
        Assert.Equal(2, (await good).Games.Count);

        h.TakeSent();
        h.Connection.Close();
        Assert.Contains("lost", (await last).Problem);
        Assert.Empty(h.TakeSent());
    }

    [Fact]
    public async Task Stellos_own_match_comes_from_its_files()
    {
        (GgsMatchResult match, IReadOnlyList<GgsGameRecord> games) = (await ReplayTests.CapturedAsync("capture-synchro-asker.txt", "stlcap1"))[0];
        var archive = new GgsArchive(_folder);
        match = match with { Rated = true, ArchiveId = ".77", Games = [.. match.Games.Zip(games, (g, r) => g with { File = Path.GetFileName(archive.Save(r).Path!) })] };
        _results.Add(match);
        GgsReplays source = Source(null, "stlcap1");
        Assert.Equal(2, (await source.LoadAsync(match)).Games.Count);

        // Also when it is opened from the opponent's history.
        var theirs = new GgsMatchResult(match.Time, match.Opponent, "stlcap1", match.Type, -match.Result) { Rated = true, ArchiveId = ".77" };
        GgsReplay replay = await source.LoadAsync(theirs);
        Assert.Equal(2, replay.Games.Count);
        Assert.Equal(match, replay.Match);
    }

    [Fact]
    public async Task What_is_missing_is_said()
    {
        GgsReplays source = Source(null);
        var match = new GgsMatchResult(Time, "stello", "ant", "8", 4) { Rated = false, Games = [new GgsGameResult(true, 4, GgsEnding.PlayedOut)] };
        Assert.Contains("only rated matches", (await source.LoadAsync(match)).Problem);
        Assert.Contains("number", (await source.LoadAsync(match with { Rated = true })).Problem);

        Directory.CreateDirectory(Path.Combine(_folder, "games"));
        File.WriteAllText(Path.Combine(_folder, "games", "x.ggf"), "(;GM[Othello]TY[8]BO[8 oops];)");
        Assert.Contains("can't be read", (await source.LoadAsync(match with { Games = [match.Games[0] with { File = "x.ggf" }] })).Problem);
    }

    [Fact]
    public void Pairings_are_matched_with_the_history()
    {
        GgsMatchResult Match(int minute, double result, string type = "s8r20", string opponent = "charlie") => new(Time.AddMinutes(minute), "alpha", opponent, type, result);
        GgsPairing Pair(int round, string first, string second, double result) => new(round, 1, first, second, GgsPairingState.Finished, result);
        GgsPairing[] pairings = [Pair(1, "alpha", "charlie", 5), Pair(2, "charlie", "alpha", -5), Pair(3, "alpha", "charlie", -2.5), Pair(4, "alpha", "bravo", 5)];
        var tournament = new GgsTournament(1) { Type = "S8R20", Pairings = pairings };
        GgsMatchResult[] history = [Match(1, 5), Match(2, 5), Match(3, -2.5), Match(4, 5, opponent: "bravo"), Match(5, 5, "8")];
        Assert.Equal([1, 2, 3, 4], pairings.Select(p => (GgsReplays.Find(history, tournament, p)!.Time - Time).Minutes));
        Assert.Null(GgsReplays.Find(history, tournament, Pair(1, "alpha", "charlie", 7)));
    }

    [Fact]
    public async Task A_tournament_match_of_others_is_looked_up_in_a_history()
    {
        await using var h = new BotHarness();
        var pairing = new GgsPairing(1, 1, "charlie", "alpha", GgsPairingState.Finished, -13);
        var tournament = new GgsTournament(1) { Type = "s8r20", Pairings = [pairing] };
        GgsReplays source = Source(h);
        Assert.Contains("not been played", (await source.LoadAsync(tournament, pairing with { State = GgsPairingState.Playing })).Problem);
        Assert.Contains("Connect to GGS", (await source.LoadAsync(tournament, pairing)).Problem);
        await h.LoginAsync();
        Task<GgsReplay> load = source.LoadAsync(tournament, pairing);

        // The first player's history no longer has it.
        foreach (string text in new[] { "/os: history 0 charlie", "/os: finger ERR not found: charlie", ": finger ERR not found: charlie" })
        {
            h.Connection.Deliver(text);
        }

        await Eventually(() => h.Sent.Contains("tell /os history alpha"));
        h.Connection.Deliver(Answer("history"));
        h.Connection.Deliver("/os: finger ERR not found: alpha");
        h.Connection.Deliver(": finger ERR not found: alpha");
        await Eventually(() => h.Sent.Contains("tell /os look .3"));
        h.Connection.Deliver(Answer("look"));
        Assert.Equal(2, (await load).Games.Count);
    }

    private static async Task Eventually(Func<bool> condition)
    {
        for (int i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }
}
