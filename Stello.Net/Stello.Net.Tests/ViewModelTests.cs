using Stello.App.Models;
using Stello.App.ViewModels;
using Stello.Engine;

namespace Stello.Net.Tests;

public class AnalysisViewModelTests
{
    [Theory]
    [InlineData(123, ScoreKind.Heuristic, "+1.2 discs")]
    [InlineData(-46, ScoreKind.Heuristic, "-0.5 discs")]
    [InlineData(-4, ScoreKind.Heuristic, "0.0 discs")]
    [InlineData(1062, ScoreKind.Heuristic, "+10.6 discs")]
    [InlineData(32610, ScoreKind.Heuristic, "Win")]
    [InlineData(-32610, ScoreKind.Heuristic, "Loss")]
    [InlineData(1400, ScoreKind.WinLossDraw, "+14.0 discs, win proven")]
    [InlineData(-862, ScoreKind.WinLossDraw, "-8.6 discs, loss proven")]
    [InlineData(0, ScoreKind.Exact, "0 discs, draw proven")]
    [InlineData(12, ScoreKind.Exact, "+12 discs")]
    [InlineData(-39, ScoreKind.Book, "Book")]
    [InlineData(0, ScoreKind.None, "")]
    public void FormatScore(int score, ScoreKind kind, string expected)
    {
        Assert.Equal(expected, AnalysisViewModel.FormatScore(score, kind));
    }

    [Fact]
    public void Update_ShowsTheSearchProgress()
    {
        var analysis = new AnalysisViewModel();

        analysis.Update(new SearchInfo(5, Square.Parse("f5"), Square.Parse("d6"), 40, ScoreKind.Heuristic, 1234, 567, TimeSpan.FromSeconds(1.5)));

        Assert.Equal("f5", analysis.Move);
        Assert.Equal("5 plies", analysis.Depth);
        Assert.Equal("+0.4 discs", analysis.Score);
        Assert.Equal("d6", analysis.BestMove);
        Assert.Equal("0:01.5", analysis.Time);
    }

    [Fact]
    public void AProvenWin_KeepsTheEstimate()
    {
        var analysis = new AnalysisViewModel();
        Report(1400, ScoreKind.Heuristic);
        Assert.Equal(("+14.0 discs", "30 plies"), (analysis.Score, analysis.Depth));
        Report(-2, ScoreKind.WinLossDraw);
        Assert.Equal("+14.0 discs", analysis.Score);
        Report(2, ScoreKind.WinLossDraw);
        Assert.Equal(("+14.0 discs, win proven", "to the end (30 empty)"), (analysis.Score, analysis.Depth));
        Finish(2, ScoreKind.WinLossDraw);
        Assert.Equal("+14.0 discs, win proven", analysis.Score);

        // The next search has no estimate yet.
        analysis.Clear();
        Finish(-2, ScoreKind.WinLossDraw);
        Assert.Equal("Loss", analysis.Score);

        void Report(int score, ScoreKind kind) =>
            analysis.Update(new SearchInfo(30, Square.Parse("f5"), null, score, kind, 1, 1, TimeSpan.Zero));
        void Finish(int score, ScoreKind kind) =>
            analysis.Update(new SearchResult(new Move(Square.Parse("f5")), score, kind, 30, 1, 1, TimeSpan.Zero), TimeSpan.Zero);
    }

    [Fact]
    public void Clear_EmptiesAllFields()
    {
        var analysis = new AnalysisViewModel();
        analysis.Update(new SearchInfo(5, Square.Parse("f5"), null, 40, ScoreKind.Exact, 1, 1, TimeSpan.Zero));

        analysis.Clear();

        Assert.Equal("", analysis.Move);
        Assert.Equal("", analysis.Score);
        Assert.Equal("", analysis.Depth);
    }
}

public class SettingsViewModelTests
{
    [Fact]
    public void Mode_SelectsOneRadioButton()
    {
        var settings = new SettingsViewModel(GameSettings.Default);

        settings.IsFixedDepth = true;

        Assert.Equal(TimeControlMode.FixedDepth, settings.Mode);
        Assert.False(settings.IsTimePerGame);
        Assert.False(settings.IsTimePerMove);
    }

    [Fact]
    public void ToSettings_KeepsValuesInRange()
    {
        var settings = new SettingsViewModel(GameSettings.Default) { Depth = 99, SecondsPerMove = 0, MinutesPerGame = 30 };

        Assert.Equal(new GameSettings(TimeControlMode.TimePerGame, 20, 1, 30), settings.ToSettings());
    }

    [Theory]
    [InlineData(TimeControlMode.FixedDepth)]
    [InlineData(TimeControlMode.TimePerMove)]
    [InlineData(TimeControlMode.TimePerGame)]
    public void GameSettings_ToLimitsUsesTheMode(TimeControlMode mode)
    {
        var settings = new GameSettings(mode, 6, 7, 8);

        SearchLimits limits = settings.ToLimits(TimeSpan.FromMinutes(3));

        Assert.Equal(mode, limits.Mode);
        Assert.Equal(mode switch
        {
            TimeControlMode.FixedDepth => TimeSpan.Zero,
            TimeControlMode.TimePerMove => TimeSpan.FromSeconds(7),
            _ => TimeSpan.FromMinutes(3),
        }, limits.Time);
    }
}

public class AboutInfoTests
{
    [Fact]
    public void AboutInfo_ReportsVersionSevenAndNonEmptyText()
    {
        Assert.Equal("About Stello", AboutInfo.Title);
        Assert.Equal("Stello Version 7.0", AboutInfo.Version);
        Assert.False(string.IsNullOrWhiteSpace(AboutInfo.PictureCaption));
        Assert.Equal(4, AboutInfo.Paragraphs.Count);
        Assert.All(AboutInfo.Paragraphs, p => Assert.False(string.IsNullOrWhiteSpace(p)));
        Assert.Contains("C++20", AboutInfo.Paragraphs[2]);
    }
}
