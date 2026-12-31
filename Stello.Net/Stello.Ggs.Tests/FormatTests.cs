using Stello.Engine;

namespace Stello.Ggs.Tests;

public class FormatTests
{
    [Theory]
    [InlineData("45", 45)]
    [InlineData("02:00", 120)]
    [InlineData(" 05:00", 300)]
    [InlineData("1:00:00", 3600)]
    [InlineData("2.01:00:05", 2 * 86400 + 3605)]
    [InlineData("-00:05", -5)]
    public void Times_parse_like_the_server(string text, int seconds)
    {
        Assert.True(GgsTime.TryParse(text, out TimeSpan time));
        Assert.Equal(TimeSpan.FromSeconds(seconds), time);
    }

    [Theory]
    [InlineData("")]
    [InlineData("a:b")]
    [InlineData("1:2:3:4")]
    public void Bad_times_are_rejected(string text) => Assert.False(GgsTime.TryParse(text, out _));

    [Fact]
    public void Times_format_as_minutes_or_hours()
    {
        Assert.Equal("05:00", GgsTime.Format(TimeSpan.FromMinutes(5)));
        Assert.Equal("00:45", GgsTime.Format(TimeSpan.FromSeconds(45)));
        Assert.Equal("01:30:00", GgsTime.Format(TimeSpan.FromMinutes(90)));
    }

    [Fact]
    public void A_clock_setting_parses()
    {
        GgsClock clock = GgsClock.Parse("02:00//02:00");
        Assert.Equal(TimeSpan.FromMinutes(2), clock.Main);
        Assert.False(clock.Initial.Not);
        Assert.Equal(0, clock.Initial.Moves);
        Assert.Equal(TimeSpan.Zero, clock.Increment.Time);
        Assert.Equal(TimeSpan.FromMinutes(2), clock.Extension.Time);
        Assert.Equal("02:00//02:00", clock.FormatSetting());
    }

    [Fact]
    public void A_running_clock_parses()
    {
        // Join/update: "<time left>,<moves made>:<moves of the period>" per period.
        GgsClock clock = GgsClock.Parse("01:59,0:0//02:00,0:0");
        Assert.Equal(TimeSpan.FromSeconds(119), clock.Main);
        Assert.Equal(0, clock.Initial.Moves);
        Assert.Equal(TimeSpan.FromMinutes(2), clock.Extension.Time);
    }

    [Fact]
    public void Clock_flags_and_increments_parse()
    {
        // GGS help "clock": Go tournament and Bronstein examples.
        GgsClock go = GgsClock.Parse("30:00,N0//5:00,N10");
        Assert.True(go.Initial.Not);
        Assert.True(go.Extension.Not);
        Assert.Equal(10, go.Extension.Moves);

        GgsClock bronstein = GgsClock.Parse("2:00,0/12,N1/0");
        Assert.Equal(TimeSpan.FromSeconds(12), bronstein.Increment.Time);
        Assert.True(bronstein.Increment.Not);
        Assert.Equal(1, bronstein.Increment.Moves);
        Assert.Equal("02:00/00:12,N/00:00", bronstein.FormatSetting());

        GgsClock fischer = GgsClock.Parse("05:00,N0:0/00:10,N0:1/02:00,N0:0");
        Assert.Equal(TimeSpan.FromSeconds(10), fischer.Increment.Time);
    }

    [Theory]
    [InlineData("8", 8, false, false, 0, false, null)]
    [InlineData("S8R18", 8, true, false, 18, false, null)]
    [InlineData("s8r16", 8, true, false, 16, false, null)]
    [InlineData("10B", 10, false, false, 0, false, 'b')]
    [InlineData("6A", 6, false, false, 0, true, null)]
    [InlineData("88KR20", 88, false, true, 20, false, null)]
    [InlineData("14KR54A", 14, false, true, 54, true, null)]
    [InlineData("8k", 8, false, true, 0, false, null)]
    public void Game_types_follow_the_os_types_grammar(string text, int size, bool synchro, bool komi, int discs, bool anti, char? color)
    {
        GgsMatchType type = GgsMatchType.Parse(text);
        Assert.Equal(new GgsMatchType(size, synchro, komi, discs, anti, color), type);
        Assert.Equal(text.ToLowerInvariant(), type.ToString());
    }

    [Theory]
    [InlineData("7")]
    [InlineData("8x")]
    [InlineData("8r2")]
    [InlineData("s")]
    public void Bad_game_types_are_rejected(string text) => Assert.False(GgsMatchType.TryParse(text, out _));

    [Theory]
    [InlineData("D3", "d3", null, null)]
    [InlineData("d3/-2.00", "d3", -2.0, null)]
    [InlineData("E6/1.5/3.25", "e6", 1.5, 3.25)]
    [InlineData("pass", "pass", null, null)]
    [InlineData("PA", "pass", null, null)]
    public void Moves_parse_with_eval_and_time(string text, string move, double? eval, double? seconds)
    {
        Assert.True(GgsMove.TryParse(text, out GgsMove parsed));
        Assert.Equal(move, parsed.Move.ToString());
        Assert.Equal(eval, parsed.Eval);
        Assert.Equal(seconds, parsed.Seconds);
    }

    [Fact]
    public void Moves_are_sent_upper_case_with_eval_and_time()
    {
        var result = new GgsThinkResult(new Move(Square.At(3, 2)), 1.234, ScoreKind.Heuristic, 12, 100, TimeSpan.Zero);
        Assert.Equal("D3/1.23/2.50", GgsBot.FormatMove(result, 2.5, komiMove: false));
        Assert.Equal("pass", GgsBot.FormatMove(result with { Move = Move.Pass }, 1, false));

        // GGS takes an eval of 0 as no eval, which a komi move must have.
        Assert.Equal("D3/0.01/0.00", GgsBot.FormatMove(result with { EvalDiscs = 0 }, 0, komiMove: true));
    }

    [Theory]
    [InlineData(1234, ScoreKind.Heuristic, 12.34)]
    [InlineData(-50, ScoreKind.Book, -0.5)]
    [InlineData(32610, ScoreKind.Heuristic, 10)]
    [InlineData(-32604, ScoreKind.Heuristic, -4)]
    [InlineData(6, ScoreKind.Exact, 6)]
    [InlineData(1437, ScoreKind.WinLossDraw, 14.37)]
    public void Scores_convert_to_discs(int score, ScoreKind kind, double discs) =>
        Assert.Equal(discs, GgsScore.ToDiscs(score, kind));

    [Fact]
    public void Time_left_keeps_safety_margins()
    {
        Board board = Board.Initial;
        Assert.Equal(TimeSpan.FromSeconds(110), GgsTimeManager.TimeLeft(GgsClock.Parse("02:00//02:00"), board));
        Assert.Equal(TimeSpan.FromSeconds(28), GgsTimeManager.TimeLeft(GgsClock.Parse("00:30//02:00"), board));
        Assert.Equal(TimeSpan.FromSeconds(4), GgsTimeManager.TimeLeft(GgsClock.Parse("00:05//02:00"), board));
        Assert.Equal(GgsTimeManager.Minimum, GgsTimeManager.TimeLeft(GgsClock.Parse("00:00//00:00"), board));

        // Initial time used up: the extension time is shared instead.
        Assert.Equal(TimeSpan.FromSeconds(110), GgsTimeManager.TimeLeft(GgsClock.Parse("00:00//02:00"), board));

        // 60 empty squares: 30 own moves, 80 % of a 2 s increment each.
        Assert.Equal(TimeSpan.FromSeconds(290 + 48), GgsTimeManager.TimeLeft(GgsClock.Parse("05:00/00:02/00:00"), board));
    }

    [Fact]
    public void The_ggf_record_matches_the_server_format()
    {
        var record = new GgsGameRecord(
            ".26",
            GgsMatchType.Parse("8"),
            null,
            new GgsPlayer("stello", 1720),
            new GgsPlayer("ant", 1650.5),
            GgsClock.Parse("02:00//02:00"),
            GgsClock.Parse("02:00//02:00"),
            Board.Initial,
            Player.Black,
            [new GgsMove(new Move(Square.At(4, 5)), 1.5, 0.25), new GgsMove(Move.Pass, null, null)],
            4,
            false,
            false,
            new DateTime(2026, 12, 20, 10, 2, 3, DateTimeKind.Utc),
            "Black");

        Assert.Equal(
            "(;GM[Othello]PC[GGS/os]DT[2026.12.20_10:02:03.UTC]PB[stello]PW[ant]RB[1720.00]RW[1650.50]TI[02:00//02:00]TY[8]RE[+4.000]"
            + "BO[8 ---------------------------O*------*O--------------------------- *]B[E6/1.50/0.25]W[PA];)",
            GgfWriter.Write(record));
    }

    [Fact]
    public void Only_complete_standard_games_are_learned()
    {
        var record = new GgsGameRecord(".1", GgsMatchType.Parse("8"), null, new("a", 0), new("b", 0), null, null,
            Board.Initial, Player.Black, [new(new Move(Square.At(3, 2)), null, null), new(new Move(Square.At(2, 4)), null, null)],
            2, false, true, DateTime.UtcNow, null);
        Assert.True(GgsLearning.CanLearn(record));
        Assert.False(GgsLearning.CanLearn(record with { Complete = false }));
        Assert.False(GgsLearning.CanLearn(record with { BlackResult = null }));
        Assert.False(GgsLearning.CanLearn(record with { Type = GgsMatchType.Parse("s8r16") }));
        Assert.False(GgsLearning.CanLearn(record with { Type = GgsMatchType.Parse("8a") }));
        Assert.False(GgsLearning.CanLearn(record with { StartBoard = Board.Initial.Play(Player.Black, Square.At(3, 2)) }));
    }
}
