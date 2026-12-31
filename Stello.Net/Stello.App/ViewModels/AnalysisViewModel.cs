using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Stello.Engine;

namespace Stello.App.ViewModels;

/// <summary>The search shown while the computer thinks (C++: CAnalyse, IDD_ANALYSE).</summary>
public sealed partial class AnalysisViewModel : ObservableObject
{
    private const int WinScore = 32600;

    private SteadyScore _steady = new();

    public event Action? Updated;

    [ObservableProperty]
    private string _move = "";

    [ObservableProperty]
    private string _depth = "";

    [ObservableProperty]
    private string _score = "";

    [ObservableProperty]
    private string _bestMove = "";

    [ObservableProperty]
    private string _nodes = "";

    [ObservableProperty]
    private string _speed = "";

    [ObservableProperty]
    private string _time = "";

    /// <summary>Empties the panel for a new search.</summary>
    public void Clear()
    {
        _steady = new SteadyScore();
        Move = Depth = Score = BestMove = Nodes = Speed = Time = "";
        Updated?.Invoke();
    }

    public void Update(SearchInfo info)
    {
        Move = info.CurrentMove.ToString();
        ShowScore(_steady.Update(info.Score, info.Kind), info.Depth);
        BestMove = info.BestMove?.ToString() ?? "";
        Nodes = info.Nodes.ToString("N0", CultureInfo.CurrentCulture);
        Speed = FormatSpeed(info.Nodes, info.Elapsed);
        Time = FormatTime(info.Elapsed);
        Updated?.Invoke();
    }

    public void Update(SearchResult result, TimeSpan elapsed)
    {
        Move = result.Move.ToString();
        BestMove = result.Move.ToString();
        ShowScore(_steady.Finish(result.Score, result.Kind), result.Depth);
        Nodes = result.Nodes.ToString("N0", CultureInfo.CurrentCulture);
        Speed = FormatSpeed(result.Nodes, elapsed);
        Time = FormatTime(elapsed);
        Updated?.Invoke();
    }

    private void ShowScore((int Score, ScoreKind Kind) shown, int depth)
    {
        Depth = FormatDepth(depth, shown.Kind);
        Score = FormatScore(shown.Score, shown.Kind, _steady.HasEstimate);
    }

    private static string FormatSpeed(long nodes, TimeSpan elapsed)
    {
        if (elapsed.TotalSeconds >= 0.05 && nodes > 0)
        {
            double nps = nodes / elapsed.TotalSeconds;
            return $"{((long)nps):N0} nps";
        }
        return "";
    }

    /// <param name="score">As <see cref="SteadyScore"/> gives it.</param>
    /// <param name="hasEstimate">Whether the score of a proven win or loss is an estimate, or only its sign is known.</param>
    public static string FormatScore(int score, ScoreKind kind, bool hasEstimate = true) => kind switch
    {
        ScoreKind.None => "",
        ScoreKind.Book => "Book",
        ScoreKind.WinLossDraw when hasEstimate && score != 0 => $"{HeuristicDiscs(score)}, {(score > 0 ? "win" : "loss")} proven",
        ScoreKind.WinLossDraw => score > 0 ? "Win" : score < 0 ? "Loss" : "Draw",
        ScoreKind.Exact when score == 0 => "0 discs, draw proven",
        ScoreKind.Exact => $"{score:+0;-0;0} discs",
        _ when score > WinScore => "Win",
        _ when score < -WinScore => "Loss",
        _ => HeuristicDiscs(score),
    };

    // The search's heuristic scores are in 1/100 disc; shown in discs with one decimal.
    private static string HeuristicDiscs(int score)
    {
        double discs = Math.Round(score / 100.0, 1, MidpointRounding.AwayFromZero);
        if (discs == 0)
        {
            discs = 0; // no "-0.0"
        }

        return discs.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + " discs";
    }

    private static string FormatDepth(int depth, ScoreKind kind) => kind switch
    {
        ScoreKind.None or ScoreKind.Book => "",
        ScoreKind.Heuristic => $"{depth} plies",
        _ => $"to the end ({depth} empty)",
    };

    private static string FormatTime(TimeSpan elapsed) => elapsed.ToString(@"m\:ss\.f", CultureInfo.CurrentCulture);
}
