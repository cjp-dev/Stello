using System.Text.Json;
using Stello.Engine;
using Stello.FlipSight;

namespace Stello.Ggs.Tests;

/// <summary>Following the site's events, the clock and the records.</summary>
public class FlipSightStateTests
{
    // The start position in the site's numbers: Stello's bot 5 is black in the first game.
    private static string Match(string status = "running", int revision = 0, int leg = 0, string history = "", string board = Start, int turn = 1, string extra = "") => $$"""
        {"type":"match","match":{"id":9,"bot_a":5,"bot_b":6,"game_mode":"std","status":"{{status}}","time_limit_sec":60,"state":{"revision":{{revision}},
        "legs":[{"board":[{{board}}],"turn":{{turn}},"black_participant":0,"clocks_ms":[60000,60000],"turn_started_ms":1000,"revision":{{leg}},"status":"active","history":[{{history}}]}]}{{extra}} } }
        """;

    private const string Start = "0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,2,1,0,0,0,0,0,0,1,2,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0";

    private static string Moves(int index, string moves, int turn, int revision, int match = 9, int leg = 0) =>
        $$"""{"type":"move","match_id":{{match}},"leg":{{leg}},"index":{{index}},"moves":[{{moves}}],"turn":{{turn}},"revision":{{revision}},"clocks_ms":[59000,58000],"turn_started_ms":2000}""";

    private static FlipSightChange Apply(FlipSightState state, string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        return state.Apply(document.RootElement);
    }

    private static FlipSightState Running()
    {
        var state = new FlipSightState();
        Assert.True(Apply(state, Match()).Changed);
        return state;
    }

    [Fact]
    public void Moves_are_played_on_the_known_board()
    {
        FlipSightState state = Running();
        Assert.Equal(Board.Initial, state.Match(9)!.Legs[0].Board);
        Assert.Equal(new FlipSightChange(true), Apply(state, Moves(0, "\"f5\"", 2, 1)));
        Assert.Equal(new FlipSightChange(true), Apply(state, Moves(1, "\"d6\",\"C3\"", 2, 3)));
        FlipSightLeg leg = state.Match(9)!.Legs[0];
        Assert.Equal(["f5", "d6", "c3"], leg.History.Select(m => m.Move.ToString()));
        Assert.Equal((Player.White, 3L, TimeSpan.FromSeconds(59), 2000d), (leg.Turn, leg.Revision, leg.Clocks.Black, leg.TurnStartedMs));
        Assert.Equal(7, leg.Board.Count(Player.Black) + leg.Board.Count(Player.White));
    }

    [Fact]
    public void Known_moves_are_skipped_and_the_rest_is_played()
    {
        FlipSightState state = Running();
        Apply(state, Moves(0, "\"f5\"", 2, 1));
        Assert.Equal(default, Apply(state, Moves(0, "\"f5\"", 2, 1)));
        Assert.True(Apply(state, Moves(0, "\"f5\",\"d6\"", 1, 2)).Changed);
        Assert.Equal(2, state.Match(9)!.Legs[0].History.Count);
    }

    [Theory]
    [InlineData(1, "\"d6\"", 1, 2, 9, 0, "missing")]
    [InlineData(0, "\"a1\"", 2, 1, 9, 0, "not legal")]
    [InlineData(0, "\"pass\"", 2, 1, 9, 0, "not legal")]
    [InlineData(0, "\"z9\"", 2, 1, 9, 0, "unreadable")]
    [InlineData(0, "\"f5\"", 1, 1, 9, 0, "side to move")]
    [InlineData(0, "\"f5\"", 2, 1, 8, 0, "unknown match")]
    [InlineData(0, "\"f5\"", 2, 1, 9, 1, "isn't running")]
    [InlineData(0, "\"f5\"", 2, -1, 9, 0, "older")]
    [InlineData(0, "", 2, 1, 9, 0, "expected fields")]
    public void A_move_that_does_not_fit_changes_nothing(int index, string moves, int turn, int revision, int match, int leg, string problem)
    {
        FlipSightState state = Running();
        FlipSightMatch before = state.Match(9)!;
        FlipSightChange change = Apply(state, Moves(index, moves, turn, revision, match, leg));
        Assert.False(change.Changed);
        Assert.Contains(problem, change.Problem);
        Assert.Same(before, state.Match(9));
    }

    [Fact]
    public void A_move_that_differs_from_the_known_one_is_a_problem()
    {
        FlipSightState state = Running();
        Apply(state, Moves(0, "\"f5\"", 2, 1));
        Assert.Contains("differs", Apply(state, Moves(0, "\"d3\"", 2, 1)).Problem);
    }

    [Fact]
    public void An_older_match_does_not_replace_a_newer_one()
    {
        FlipSightState state = Running();
        Apply(state, Moves(0, "\"f5\"", 2, 1));
        Assert.False(Apply(state, Match()).Changed);
        Assert.Single(state.Match(9)!.Legs[0].History);
        Assert.True(Apply(state, Match("finished", 5, 1)).Changed);
        Assert.False(Apply(state, Match("running", 5, 1)).Changed);
        Assert.True(state.Match(9)!.IsOver);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"type":"match"}""")]
    [InlineData("""{"type":"match","match":{"id":"x"}}""")]
    [InlineData("""{"type":"match","match":7}""")]
    [InlineData("""{"type":"state","ok":true,"bot":3,"matches":[1,null,{"id":2}]}""")]
    [InlineData("""{"type":"news","text":"hello"}""")]
    [InlineData("""{"type":7}""")]
    public void Strange_events_do_no_harm(string json)
    {
        FlipSightState state = Running();
        Apply(state, json);
        Assert.Null(state.Bot);
    }

    [Fact]
    public void Evaluations_from_the_public_view_stay_when_the_whole_match_comes_again()
    {
        FlipSightState state = Running();
        Apply(state, Moves(0, "\"f5\"", 2, 1));
        var seen = new FlipSightState();
        Apply(seen, Match(revision: 1, leg: 1, history: """{"color":1,"move":37,"eval":-2.5}"""));
        Assert.True(state.AddEvals(seen.Match(9)!));
        Assert.False(state.AddEvals(seen.Match(9)!));
        Assert.Equal(-2.5, state.Match(9)!.Legs[0].History[0].Eval);
        Apply(state, Match(revision: 1, leg: 1, history: """{"color":1,"move":37}"""));
        Assert.Equal(-2.5, state.Match(9)!.Legs[0].History[0].Eval);
    }

    // ---- the clock

    [Fact]
    public void Time_is_kept_back_for_every_later_move()
    {
        var time = new FlipSightTimeManager();
        Board opening = WithDiscs(12);
        // 26 moves: 2 s in reserve, and for each of the other 25 a tenth more than the 0.4 s expected before anything is measured.
        Assert.Equal(60 - 2 - 11, time.TimeLeft(TimeSpan.FromSeconds(60), opening).TotalSeconds, 3);
        for (int i = 0; i < 60; i++)
        {
            time.Measure(TimeSpan.FromSeconds(2.1), TimeSpan.FromSeconds(2));
        }

        // On a fast connection at least 0.3 s for each.
        Assert.Equal(60 - 2 - 7.5, time.TimeLeft(TimeSpan.FromSeconds(60), opening).TotalSeconds, 3);
        for (int i = 0; i < 60; i++)
        {
            time.Measure(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(2));
        }

        Assert.Equal(1, time.Loss.TotalSeconds, 2);
        Assert.Equal(60 - 2 - 27.5, time.TimeLeft(TimeSpan.FromSeconds(60), opening).TotalSeconds, 1);
        // The last move has only the reserve to keep.
        Assert.Equal(3, time.TimeLeft(TimeSpan.FromSeconds(5), WithDiscs(63)).TotalSeconds, 3);
    }

    [Theory]
    [InlineData(4, 200)]
    [InlineData(1, 50)]
    [InlineData(0.1, 20)]
    [InlineData(-3, 20)]
    public void A_nearly_empty_clock_gives_a_quick_move(double left, double expected) =>
        Assert.Equal(expected, new FlipSightTimeManager().TimeLeft(TimeSpan.FromSeconds(left), WithDiscs(12)).TotalMilliseconds, 3);

    [Fact]
    public void One_bad_measurement_does_not_take_the_time_away()
    {
        var time = new FlipSightTimeManager();
        time.Measure(TimeSpan.FromSeconds(50), TimeSpan.FromSeconds(1));
        time.Measure(TimeSpan.Zero, TimeSpan.FromSeconds(4));
        Assert.InRange(time.Loss.TotalSeconds, 0, 1.4);
    }

    private static Board WithDiscs(int discs)
    {
        ulong all = discs == 64 ? ulong.MaxValue : (1UL << discs) - 1;
        return new Board(all & 0x5555555555555555, all & 0xAAAAAAAAAAAAAAAA);
    }

    // ---- records

    internal static string Record(long id, long updated = 5000, string result = "win", string kind = "bot", int time = 60, double before = 1500, double after = 1510, string name = "Rival") => $$"""
        {"format":1,"kind":"{{kind}}","id":{{id}},"url":"https://othelloclub.com/x/{{id}}","result":"{{result}}","time_limit_sec":{{time}},"auto":true,"rating_applied":true,"finish_reason":"discs",
        "finished_ms":{{updated}},"updated_ms":{{updated}},"me":{"bot_id":5,"rating_before":{{before}},"rating_after":{{after}}},"opponent":{"bot_id":6,"builtin":true,"name":"{{name}}","rating_before":1600},
        "discs":[70,58],"opening":"f5d6","legs":[{"my_color":"B","status":"finished","discs":[40,20],"moves":"c3"},{"my_color":"W","status":"timeout","discs":[30,30],"result_discs":[0,64],"moves":"pa"}]}
        """.ReplaceLineEndings("");

    [Fact]
    public void A_record_is_read_from_Stellos_side()
    {
        FlipSightRecord record = FlipSightRecord.Parse(Record(7))!;
        Assert.Equal((7, "win", "Rival", 12, true, true, 1500, 1510), (record.Id, record.Outcome, record.Opponent, record.Difference, record.OpponentIsBuiltIn, record.IsRated, record.RatingBefore, record.RatingAfter));
        // The empty squares belong to the winner; the second game was lost on time by black.
        Assert.Equal([(true, 24), (false, 64)], record.Games.Select(g => (g.StelloIsBlack, g.Result)));
        Assert.Null(FlipSightRecord.Parse("{\"format\":1"));
        Assert.Null(FlipSightRecord.Parse("[]"));
    }

    [Fact]
    public void Records_are_kept_in_a_file_and_changed_ones_replace_the_old()
    {
        string folder = Directory.CreateTempSubdirectory("flipsight").FullName;
        try
        {
            string path = Path.Combine(folder, "sub", FlipSightResultStore.FileName);
            FlipSightResultStore store = FlipSightResultStore.Load(path, out string? problem);
            Assert.Null(problem);
            Assert.Equal(2, store.Add([Record(1, 1000), Record(2, 2000), "nonsense"]).Count);
            Assert.Empty(store.Add([Record(1, 1000)]));
            Assert.Single(store.Add([Record(1, 3000, "loss")]));
            // People's games have numbers of their own.
            Assert.Single(store.Add([Record(1, 1500, kind: "human")]));
            File.AppendAllText(path, "{\"cut");

            FlipSightResultStore again = FlipSightResultStore.Load(path, out _);
            Assert.Equal([(1, false, "loss"), (2, false, "win"), (1, true, "win")], again.Results().Select(r => (r.Id, r.IsHuman, r.Outcome)));
            Assert.Equal(3000, again.NewestMs(5));
            again.Add([Record(3, 4000)]);
            Assert.Equal(4, FlipSightResultStore.Load(path, out _).Results().Count);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
