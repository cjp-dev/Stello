using System.Globalization;
using Stello.Engine;
using Stello.FlipSight;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.Tests;

/// <summary>The window that replays a match.</summary>
public sealed class ReplayViewTests
{
    private const string Record = """
        {"kind":"bot","id":7,"url":"https://example.org/7","result":"win","finish_reason":"discs","finished_ms":1799999965481,"time_limit_sec":60,"rating_applied":true,"me":{"bot_id":93,"rating_before":1500,"rating_after":1512},"opponent":{"name":"Ethan","rating_before":2017.4},
        "discs":[70,58],"opening":"e6f6d3e7f5e3f7c4","legs":[
        {"my_color":"W","status":"finished","discs":[28,36],"colors":"BWB","moves":"f3f4c3","used_ms":[63,1111,500],"left_ms":[59937,58889,59437],"evals":[2.5,-1.5,null]},
        {"my_color":"B","status":"finished","discs":[37,27],"moves":"f3"}]}
        """;

    public ReplayViewTests() => CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

    private static async Task<ReplayViewModel> OpenAsync()
    {
        var replay = ReplayViewModel.FlipSight(FlipSightRecord.Parse(Record)!, "Stello");
        await replay.LoadAsync();
        return replay;
    }

    [Fact]
    public async Task A_match_starts_after_its_opening_with_Stello_at_the_bottom()
    {
        ReplayViewModel replay = await OpenAsync();
        Assert.Equal("Stello vs Ethan", replay.Title);
        Assert.StartsWith("1 min a side · challenge · rated · rating 1500 → 1512 · Stello won 70–58 · played out · ", replay.Details);
        Assert.Equal(("Move 8 of 11", ""), (replay.PositionText, replay.LoadText));
        ReplayGameViewModel game = replay.Games[0];
        Assert.Equal(("Stello", Player.White, "1500", "01:00", ""), (game.Bottom.Name, game.Bottom.Color, game.Bottom.Rating, game.Bottom.Clock, game.Bottom.Eval));
        Assert.Equal(("Ethan", true), (game.Top.Name, game.Top.IsToMove));
        Assert.Equal(12, game.Squares.Count(s => s.Disc is not null));
        Assert.Contains(game.Squares, s => s.IsLegal);
        Assert.EndsWith("Black to move", game.Status);

        // Evaluations are from Stello's side, and the opening has none.
        Assert.Equal([(9, -2.5), (10, -1.5), (11, null)], game.Evals.Moves.Select(m => (m.Number, m.Eval)));
        Assert.Equal((Player.Black, 9), (replay.Games[1].Bottom.Color, replay.Games[1].Moves.Count));
    }

    [Fact]
    public async Task The_boards_step_together()
    {
        ReplayViewModel replay = await OpenAsync();
        replay.ForwardCommand.Execute(null);
        replay.ForwardCommand.Execute(null);
        Assert.Equal((10, 10, 9), (replay.Position, replay.Games[0].Position, replay.Games[1].Position));
        ReplayGameViewModel game = replay.Games[0];
        Assert.Equal(("00:58", "Eval −1.5", "00:59"), (game.Bottom.Clock, game.Bottom.Eval, game.Top.Clock));
        Assert.Equal("F4", Assert.Single(game.Squares, s => s.IsLastMove).Name);
        Assert.Equal("f4", Assert.Single(game.Moves, m => m.IsCurrent).Text);
        Assert.Contains("game over, Stello won by 10", replay.Games[1].Status);

        replay.LastCommand.Execute(null);
        Assert.Equal((11, false, true), (replay.Position, replay.ForwardCommand.CanExecute(null), replay.BackCommand.CanExecute(null)));
        Assert.All(replay.Games, g => Assert.False(g.Top.IsToMove || g.Bottom.IsToMove));
        replay.FirstCommand.Execute(null);
        Assert.Equal((0, false), (replay.Position, replay.BackCommand.CanExecute(null)));
        Assert.All(replay.Games, g => Assert.DoesNotContain(g.Moves, m => m.IsCurrent));
        replay.ShowCommand.Execute(game.Moves[4]);
        Assert.Equal(5, replay.Position);
        replay.GoTo(99);
        Assert.Equal(11, replay.Position);
    }

    [Fact]
    public async Task A_replay_plays_by_itself_until_the_end()
    {
        ReplayViewModel replay = await OpenAsync();
        DateTime now = DateTime.UtcNow;
        replay.Tick(now);
        Assert.Equal(8, replay.Position);
        replay.PlayCommand.Execute(null);
        replay.Tick(now);
        replay.Tick(now.AddSeconds(0.9));
        Assert.Equal(8, replay.Position);
        replay.Tick(now.AddSeconds(1));
        Assert.Equal((9, true), (replay.Position, replay.IsPlaying));

        // A step by hand stops it.
        replay.BackCommand.Execute(null);
        Assert.False(replay.IsPlaying);
        replay.Speed = 3;
        replay.PlayCommand.Execute(null);
        for (int i = 0; i < 10; i++)
        {
            replay.Tick(now.AddSeconds(2 + (i * 0.2)));
        }

        Assert.Equal((11, false), (replay.Position, replay.IsPlaying));
        replay.PlayCommand.Execute(null);
        Assert.Equal((0, true), (replay.Position, replay.IsPlaying));
        replay.PlayCommand.Execute(null);
        Assert.False(replay.IsPlaying);
    }

    [Fact]
    public async Task Moves_and_GGF_can_be_taken_along()
    {
        ReplayViewModel replay = await OpenAsync();
        var copied = new List<string>();
        replay.SetClipboard = text => { copied.Add(text); return copied.Count > 2 ? "in use" : null; };
        replay.CopyMovesCommand.Execute(null);
        Assert.Equal("Copied the moves.", replay.Message);
        replay.CopyGgfCommand.Execute(null);
        Assert.Equal(["e6f6d3e7f5e3f7c4f3f4c3", "e6f6d3e7f5e3f7c4f3"], copied[0].Split(Environment.NewLine));
        Assert.Equal(["Ethan", "Stello"], GgfReader.Read(copied[1]).Select(g => g.Black.Name));
        replay.CopyGgfCommand.Execute(null);
        Assert.Equal("Could not copy: in use", replay.Message);

        string folder = Directory.CreateTempSubdirectory("stello-replay").FullName;
        try
        {
            replay.ChooseFile = name => Path.Combine(folder, name);
            replay.SaveCommand.Execute(null);
            string file = Assert.Single(Directory.GetFiles(folder));
            Assert.Equal("20270115_Ethan-Stello.ggf", Path.GetFileName(file));
            Assert.Equal(2, GgfReader.Read(File.ReadAllText(file)).Count);
            replay.ChooseFile = _ => folder;
            replay.SaveCommand.Execute(null);
            Assert.StartsWith("Could not save", replay.Message);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }

        string? opened = null;
        replay.OpenPage = page => opened = page;
        replay.OpenSiteCommand.Execute(null);
        Assert.Equal("https://example.org/7", opened);
    }

    [Fact]
    public async Task A_match_that_cannot_be_shown_can_be_tried_again()
    {
        (GgsMatchResult match, IReadOnlyList<GgsGameRecord> games) = (await ReplayTests.CapturedAsync("capture-timeout.txt", "stlcap1"))[0];
        bool connected = false;
        ReplayViewModel replay = ReplayViewModel.Ggs(match, m => Task.FromResult(connected ? new GgsReplay([.. games.Select(ReplayGame.From)]) { Match = m } : GgsReplay.Fail("Connect first.")));
        await replay.LoadAsync();
        Assert.Equal(("Connect first.", false, ""), (replay.LoadText, replay.HasGames, replay.PositionText));
        Assert.False(replay.SaveCommand.CanExecute(null));
        connected = true;
        await replay.LoadCommand.ExecuteAsync(null);
        Assert.Equal(("", true), (replay.LoadText, replay.HasGames));
        Assert.Equal("stlcap1", replay.Games[0].Bottom.Name);
        replay.LastCommand.Execute(null);
        Assert.Contains("ran out of time", replay.Games[0].Status);
        Assert.False(replay.HasPage);
    }

    [Fact]
    public async Task Finished_matches_open_from_the_lists()
    {
        await using var h = new BotHarness("stlcap1");
        await h.LoginAsync();
        var games = new GamesViewModel(() => h.Bot);
        h.Bot.StateChanged += games.Update;
        h.Bot.GameFinished += games.GameFinished;
        h.Bot.MatchFinished += games.MatchFinished;
        var opened = new List<ReplayViewModel>();
        games.ShowReplay = row => opened.Add(ReplayViewModel.Ggs((MatchRow)row));
        bool triedRunning = false;
        foreach (GgsMessage message in Capture.Load("capture-synchro-asker.txt").Messages().Where(m => !m.Header.Contains("Enter ")))
        {
            h.Connection.Deliver(message);
            if (!triedRunning && games.Rows.Count > 0)
            {
                games.ReplayCommand.Execute(games.Rows[0]);
                triedRunning = true;
            }
        }

        Assert.Empty(opened);
        games.ReplayCommand.Execute(games.Rows[0]);
        ReplayViewModel replay = Assert.Single(opened);
        await replay.LoadAsync();
        Assert.Equal(2, replay.Games.Count);
        Assert.All(replay.Games, g => Assert.Equal("stlcap1", g.Bottom.Name));
        Assert.Contains("unrated", replay.Details);
        replay.LastCommand.Execute(null);
        Assert.All(replay.Games, g => Assert.Contains("game over", g.Status));

        FlipSightRecord record = FlipSightRecord.Parse(Record)!;
        FlipSightRecord? shown = null;
        var results = new FlipSightResultsViewModel(new FlipSightResultStore(), () => null) { ShowReplay = r => shown = r };
        results.ReplayCommand.Execute(new FlipSightResultRow(record));
        Assert.Same(record, shown);
    }
}
