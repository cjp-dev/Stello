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

        string what = s.Kind switch
        {
            ScoreKind.Exact => $"exact, {s.Depth} empties, ",
            ScoreKind.WinLossDraw => $"win/loss/draw, {s.Depth} empties, ",
            ScoreKind.None => "",
            // The selective passes of the endgame search give an estimate, not a proof.
            _ when s.Depth >= s.Empties => $"selective to the end, {s.Depth} empties, ",
            _ => $"depth {s.Depth} selective{(s is { Thinking: true, SearchingToEnd: true } ? ", now searching to the end" : "")}, ",
        };
        double seconds = s.Elapsed.TotalSeconds;
        string nps = seconds > 0.01 ? $", {s.Nodes / seconds / 1e6:0.0} Mn/s" : "";
        return $"{(s.Thinking ? "Thinking" : "Played")}: {move} {eval} ({what}{s.Nodes:N0} nodes, {seconds:0.0} s{nps})";
    }
}
