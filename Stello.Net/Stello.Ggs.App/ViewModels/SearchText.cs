using System.Globalization;
using Stello.Engine;

namespace Stello.Ggs.App.ViewModels;

/// <summary>The line under a game that says what Stello thinks. The README's section "The search line" explains it.</summary>
public static class SearchText
{
    public static string Describe(GgsSearchStatus s)
    {
        string move = s.Move?.ToString() ?? "–";
        string eval = s.EvalDiscs.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture);
        if (s.Kind == ScoreKind.Book)
        {
            return $"Book: {move} ({eval})";
        }

        string what = What(s.Kind, s.EvalDiscs, s.Depth, s.Empties, s is { Thinking: true, SearchingToEnd: true });
        return $"{(s.Thinking ? "Thinking" : "Played")}: {move} {eval} ({what}{Work(s.Nodes, s.Elapsed)})";
    }

    /// <summary>The search in the opponent's time; the value is from Stello's point of view.</summary>
    public static string Describe(GgsPonderStatus p)
    {
        string expects = p.Expected is { } move ? $"expects {move}" : "all replies";
        string eval = p.Kind == ScoreKind.None ? "" : " " + p.EvalDiscs.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture);
        return $"Pondering: {expects}{eval} ({What(p.Kind, p.EvalDiscs, p.Depth, p.Empties, toEnd: false)}{Work(p.Nodes, p.Elapsed)})";
    }

    private static string What(ScoreKind kind, double eval, int depth, int empties, bool toEnd) => kind switch
    {
        ScoreKind.Exact when eval != 0 => $"exact, {depth} empties, ",
        ScoreKind.Exact or ScoreKind.WinLossDraw => $"{Proof(kind, eval)}, {depth} empties, ",
        ScoreKind.None => "",
        // The selective passes of the endgame search give an estimate, not a proof.
        _ when depth >= empties => $"selective to the end, {depth} empties, ",
        _ => $"depth {depth} selective{(toEnd ? ", now searching to the end" : "")}, ",
    };

    /// <summary>What a search to the end has proven, or an empty text. The value of a proven win or loss is still an estimate.</summary>
    internal static string Proof(ScoreKind kind, double eval) => kind switch
    {
        ScoreKind.Exact => eval == 0 ? "draw proven" : "solved",
        ScoreKind.WinLossDraw => eval > 0 ? "win proven" : "loss proven",
        _ => "",
    };

    private static string Work(long nodes, TimeSpan elapsed)
    {
        double seconds = elapsed.TotalSeconds;
        string nps = seconds > 0.01 ? $", {nodes / seconds / 1e6:0.0} Mn/s" : "";
        return $"{nodes:N0} nodes, {seconds:0.0} s{nps}";
    }
}
