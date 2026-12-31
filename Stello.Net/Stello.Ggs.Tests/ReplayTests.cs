using Stello.Engine;
using Stello.FlipSight;

namespace Stello.Ggs.Tests;

/// <summary>Reading finished games: GGF, games.txt and FlipSight's records.</summary>
public sealed class ReplayTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("stello-replay").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>The finished games of a captured session, with their matches.</summary>
    internal static async Task<List<(GgsMatchResult Match, IReadOnlyList<GgsGameRecord> Games)>> CapturedAsync(string capture, string login)
    {
        await using var h = new BotHarness(login);
        await h.LoginAsync();
        var matches = new List<(GgsMatchResult, IReadOnlyList<GgsGameRecord>)>();
        h.Bot.MatchFinished += (result, games) => matches.Add((result, games));
        foreach (GgsMessage message in Capture.Load(capture).Messages().Where(m => !m.Header.Contains("Enter ")))
        {
            h.Connection.Deliver(message);
        }

        return matches;
    }

    [Theory]
    [InlineData("capture-8-8k.txt", "stlcap1")]
    [InlineData("capture-synchro-asker.txt", "stlcap1")]
    [InlineData("capture-synchro-acceptor.txt", "stlcap2")]
    [InlineData("capture-break-resign.txt", "stlcap2")]
    [InlineData("capture-timeout.txt", "stlcap1")]
    public async Task Written_games_are_read_back_unchanged(string capture, string login)
    {
        List<(GgsMatchResult, IReadOnlyList<GgsGameRecord> Games)> matches = await CapturedAsync(capture, login);
        GgsGameRecord[] records = [.. matches.SelectMany(m => m.Games)];
        Assert.NotEmpty(records);
        foreach (GgsGameRecord record in records)
        {
            string text = GgfWriter.Write(record);
            ReplayGame game = Assert.Single(GgfReader.Read(text));
            Assert.Equal(text, GgfWriter.Write(game));
            Assert.Equal((record.Black.Name, record.White.Name, record.Komi, record.StartBoard, record.StartToMove), (game.Black.Name, game.White.Name, game.Komi, game.StartBoard, game.StartToMove));
            Assert.Equal(record.Moves.Select(m => m.Move), game.Moves.Select(m => m.Move));
            Board last = game.BoardAt(game.Moves.Count);
            Assert.Equal(record.View!.Board, last);
            if (last.IsGameOver)
            {
                // In one capture a login plays itself, so the server's result can be either side's.
                double result = last.Count(Player.Black) - last.Count(Player.White) - (record.Komi ?? 0);
                Assert.Equal(record.Black.Name == record.White.Name ? Math.Abs(result) : result, record.Black.Name == record.White.Name ? Math.Abs(record.BlackResult!.Value) : record.BlackResult);
            }
        }
    }

    [Fact]
    public void An_archived_synchro_match_has_two_games()
    {
        // From the server's source: `2 ` and both games, with the ending after the result and komi bids it adds.
        const string Start = "BO[8 -------- -------- -------- ---O*--- ---*O--- -------- -------- -------- *]";
        IReadOnlyList<ReplayGame> games = GgfReader.Read(
            $"|2 (;GM[Othello]PC[GGS/os]DT[2026.12.22_06:15:14.CST]PB[a]PW[b]RB[2474.1]RW[2360]TB[05:00//02:00]TW[01:00/00:10/02:00]TY[s8]RE[-64.000:t]{Start}B[d3//2.00]W[c5/-1.5/65.00];)"
            + $"(;GM[Othello]PC[GGS/os]DT[x]PB[b]PW[a]TI[05:00//02:00]TY[s8k]KB[d3/2]KW[d3/4]KM[-3.500]RE[+64.000:r]{Start}B[F5];)");
        Assert.Equal(["a", "b"], games.Select(g => g.Black.Name));
        Assert.Equal([GgsEnding.OutOfTime, GgsEnding.Resigned], games.Select(g => g.Ending));
        Assert.Equal([-64, 64], games.Select(g => g.BlackResult));
        Assert.Equal(-3.5, games[1].Komi);
        Assert.Equal(new ReplayMove(Player.White, Move.TryParse("c5", out Move? c5) ? c5.Value : default, -1.5, 65, TimeSpan.FromSeconds(125)), games[0].Moves[1]);
        Assert.Equal(TimeSpan.FromMinutes(1), games[0].ClockAt(Player.White, 1));
        Assert.Equal(TimeSpan.FromSeconds(298), games[0].ClockAt(Player.Black, 2));
        Assert.Null(games[1].ClockAt(Player.Black, 1));
    }

    [Theory]
    [InlineData("01:00//02:00", new double[] { 10, 60, 5 }, new double[] { 50, 110, 105 })]
    [InlineData("01:00//02:00,N", new double[] { 10, 60 }, new double[] { 50, 120 })]
    [InlineData("01:00/00:05/00:00", new double[] { 10, 2 }, new double[] { 55, 58 })]
    [InlineData("01:00/00:05,N/00:00", new double[] { 10, 2 }, new double[] { 55, 55 })]
    [InlineData("01:00/00:05,2/00:00", new double[] { 10, 2 }, new double[] { 50, 53 })]
    [InlineData("01:00,2/00:00/00:30,3", new double[] { 10, 10, 1, 1, 1 }, new double[] { 50, 70, 69, 68, 97 })]
    [InlineData("01:00//00:00", new double[] { 61 }, new double[] { 0 })]
    public void Clocks_follow_the_rules_of_GGS(string setting, double[] seconds, double[] left)
    {
        ReplayMove[] moves = [.. seconds.Select(s => new ReplayMove(Player.Black, Move.Pass, null, s))];
        Assert.Equal(left, ReplayGame.WithClocks(moves, GgsClock.Parse(setting), null).Select(m => m.Left!.Value.TotalSeconds));
    }

    [Theory]
    [InlineData("(;GM[Othello]TY[10]BO[10 ---- *];)", "8×8")]
    [InlineData("(;GM[Amazons]TY[10]BO[10 ---- *];)", "Amazons")]
    [InlineData("(;GM[Othello]TY[8];)", "start position")]
    [InlineData("(;GM[Othello]TY[8]BO[8 ---------------------------O*------*O--------------------------- *]B[a1];)", "not legal")]
    [InlineData("(;GM[Othello]TY[8]BO[8 ---------------------------O*------*O--------------------------- *]B[z9];)", "can't be read")]
    public void Games_that_cannot_be_shown_say_why(string text, string reason) =>
        Assert.Contains(reason, Assert.Throws<FormatException>(() => GgfReader.Read(text)).Message);

    [Fact]
    public void Text_without_a_game_has_none() => Assert.Empty(GgfReader.Read("look ERR no archived match '.1' found."));

    [Theory]
    [InlineData("capture-synchro-asker.txt", "stlcap1")]
    [InlineData("capture-8-8k.txt", "stlcap1")]
    public async Task Saved_matches_load_from_their_files_or_from_games_txt(string capture, string login)
    {
        var archive = new GgsArchive(_folder);
        List<(GgsMatchResult Match, IReadOnlyList<GgsGameRecord> Games)> matches = await CapturedAsync(capture, login);
        List<(GgsMatchResult Match, IReadOnlyList<GgsGameRecord> Games)> played = [];
        foreach ((GgsMatchResult match, IReadOnlyList<GgsGameRecord> games) in matches.Where(m => m.Match.Result is not null))
        {
            string[] files = [.. games.Select(g => Path.GetFileName(archive.Save(g).Path!))];
            played.Add((match with { Games = [.. match.Games.Select((g, i) => g with { File = files[i] })] }, games));
        }

        foreach ((GgsMatchResult match, IReadOnlyList<GgsGameRecord> games) in played)
        {
            Assert.Equal(games.Select(g => GgfWriter.Write(g)), archive.Load(match).Select(GgfWriter.Write));
        }

        // A result made from games.txt finds the files by the start and the players, and without them the moves.
        List<GgsMatchResult> old = GgsResultStore.ParseGames(File.ReadLines(Path.Combine(_folder, GgsArchive.ListFile)), login);
        Assert.Equal(played.Count, old.Count);
        Assert.All(old, m => Assert.NotEmpty(archive.Load(m)[0].Date));
        Assert.Equal(old.Select(m => m.Games.Count), old.Select(m => archive.Load(m).Count));
        Directory.Delete(archive.GamesFolder, recursive: true);
        foreach (GgsMatchResult match in old)
        {
            IReadOnlyList<ReplayGame> games = archive.Load(match);
            Assert.Equal(match.Games.Count, games.Count);
            Assert.All(games.Zip(match.Games), g =>
            {
                Assert.Equal(g.Second.Black, g.First.Black.Name == login);
                Assert.Equal(g.Second.Result, g.Second.Black == true ? g.First.BlackResult : -g.First.BlackResult);
            });
        }

        Assert.Empty(archive.Load(played[0].Match));
    }

    [Fact]
    public void FlipSight_records_become_games_with_opening_and_clocks()
    {
        FlipSightRecord record = FlipSightRecord.Parse("""
            {"kind":"bot","id":7,"result":"win","finished_ms":1799999965481,"time_limit_sec":60,"game_mode":"std","me":{"bot_id":93,"rating_before":1500},"opponent":{"name":"Ethan","rating_before":2017.4},
            "discs":[70,58],"opening":"e6f6d3e7f5e3f7c4","legs":[
            {"my_color":"W","status":"finished","discs":[28,36],"colors":"BWB","moves":"f3f4c3","used_ms":[63,1111,null],"left_ms":[59937,58889,59882],"evals":[null,-1.5,null]},
            {"my_color":"B","status":"stopped","discs":[37,27],"moves":"f3"}]}
            """)!;
        IReadOnlyList<ReplayGame> games = record.Replay("Stello");
        Assert.Equal(["Ethan", "Stello"], games.Select(g => g.Black.Name));
        Assert.Equal([11, 9], games.Select(g => g.Moves.Count));
        Assert.Equal(8, games[0].Moves.Count(m => m.IsOpening));
        Assert.Equal(12, games[0].BoardAt(8).Count(Player.Black) + games[0].BoardAt(8).Count(Player.White));
        Assert.Equal((-1.5, 1.111, TimeSpan.FromMilliseconds(58889)), (games[0].Moves[9].Eval!.Value, games[0].Moves[9].Seconds!.Value, games[0].Moves[9].Left!.Value));
        Assert.Equal(TimeSpan.FromMinutes(1), games[0].ClockAt(Player.White, 9));
        Assert.Equal((-8, null), (games[0].BlackResult, games[1].BlackResult));
        Assert.Equal(GgfWriter.Write(games[0]).Length, GgfWriter.Write(GgfReader.Read(GgfWriter.Write(games[0]))[0]).Length);
        Assert.Throws<FormatException>(() => (record with { Mode = "anti" }).Replay("Stello"));
    }
}
