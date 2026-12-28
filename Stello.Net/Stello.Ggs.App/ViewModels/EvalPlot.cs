using System.Globalization;
using Stello.Engine;

namespace Stello.Ggs.App.ViewModels;

/// <summary>A move in the graph.</summary>
/// <param name="Number">1 for the first move of the game.</param>
/// <param name="Eval">
/// The evaluation the player sent, turned to Stello's side; null if there was none. GGS also leaves out an evaluation of
/// exactly 0.
/// </param>
/// <param name="Seconds">The time the player reported for the move.</param>
public sealed record EvalMove(int Number, bool IsStello, string Move, double? Eval, double? Seconds);

/// <summary>The evaluations and thinking times of a game.</summary>
/// <param name="Length">The number of moves if every empty square is filled; the axis goes this far.</param>
public sealed record EvalHistory(string Stello, string Opponent, int Length, IReadOnlyList<EvalMove> Moves)
{
    public static EvalHistory From(GgsGameView view, string stello, string opponent)
    {
        // Before the colours of a komi game are set, the moves belong to nobody.
        Player? mine = view.OurColor;
        EvalMove[] moves = mine is null ? [] : [.. view.Moves.Select((m, i) =>
        {
            bool own = view.MoverOf(i) == mine;
            return new EvalMove(i + 1, own, m.Move.Square?.ToString() ?? "pass", own ? m.Eval : -m.Eval, m.Seconds);
        })];
        return new EvalHistory(stello, opponent, view.Moves.Count + view.Board.EmptyCount, moves);
    }

    public bool Equals(EvalHistory? other) =>
        other is not null && (Stello, Opponent, Length) == (other.Stello, other.Opponent, other.Length) && Moves.SequenceEqual(other.Moves);

    public override int GetHashCode() => HashCode.Combine(Stello, Opponent, Length, Moves.Count);
}

/// <summary>
/// The geometry of the evaluation graph of a given size. The evaluations are at the top, and the thinking times are a strip
/// of their own below them with the same move axis, because two scales in one graph are easily misread.
/// </summary>
public sealed class EvalPlot
{
    public const double Left = 38, Right = 10, Top = 22, Bottom = 18, StripHeight = 26, StripGap = 22;

    private static readonly double[] EvalLimits = [4, 8, 12, 16, 24, 32, 48, 64];

    private static readonly double[] TimeLimits = [1, 2, 5, 10, 20, 30, 60, 120, 300, 600, 1200, 1800, 3600];

    private readonly EvalHistory _history;
    private readonly double _limit = 4, _seconds = 1;

    public EvalPlot(EvalHistory history, double width, double height)
    {
        _history = history;
        Width = width;
        Height = height;
        if (width <= Left + Right + 20 || EvalBottom - Top < 20 || history.Length == 0)
        {
            return;
        }

        IsUsable = true;
        double largest = history.Moves.Max(m => Math.Abs(m.Eval ?? 0) as double?) ?? 0;
        _limit = EvalLimits.FirstOrDefault(l => l >= largest, 64);
        double longest = history.Moves.Max(m => m.Seconds) ?? 0;
        _seconds = TimeLimits.FirstOrDefault(l => l >= longest, Math.Max(3600, longest));

        double[] ticks = EvalBottom - Top >= 70 ? [_limit, _limit / 2, 0, -_limit / 2, -_limit] : [_limit, 0, -_limit];
        EvalTicks = [.. ticks.Select(t => (Y(t), GameViewModel.Text(t)))];
        int step = PlotWidth / history.Length * 5 >= 26 ? 5 : 10;
        MoveTicks = [.. Enumerable.Range(0, (history.Length / step) + 1).Select(i => Math.Max(1, i * step)).Distinct()
            .Select(n => (X(n), n.ToString(CultureInfo.CurrentCulture)))];
        TimeLimitText = Seconds(_seconds);
        Stello = Points(true);
        Opponent = Points(false);
        Bars = [.. history.Moves.Where(m => m.Seconds > 0).Select(m =>
            (m.IsStello, X(m.Number), Math.Max(1, m.Seconds!.Value / _seconds * StripHeight)))];
    }

    public double Width { get; }

    public double Height { get; }

    /// <summary>There is room for a graph.</summary>
    public bool IsUsable { get; }

    public double PlotWidth => Width - Left - Right;

    public double EvalBottom => StripTop - StripGap;

    public double StripTop => StripBottom - StripHeight;

    public double StripBottom => Height - Bottom;

    /// <summary>The width of a bar, with some space to the next.</summary>
    public double BarWidth => Math.Max(1, (PlotWidth / Math.Max(1, _history.Length)) - 2);

    public IReadOnlyList<(double Y, string Text)> EvalTicks { get; } = [];

    public IReadOnlyList<(double X, string Text)> MoveTicks { get; } = [];

    /// <summary>The time a bar of the full height stands for.</summary>
    public string TimeLimitText { get; } = "";

    public IReadOnlyList<(double X, double Y)> Stello { get; } = [];

    public IReadOnlyList<(double X, double Y)> Opponent { get; } = [];

    /// <summary>The thinking times: the middle of each bar, and its height.</summary>
    public IReadOnlyList<(bool IsStello, double X, double Height)> Bars { get; } = [];

    public double X(int number) => Left + ((number - 0.5) / _history.Length * PlotWidth);

    public double Y(double eval) => Top + ((_limit - eval) / (2 * _limit) * (EvalBottom - Top));

    /// <summary>The move nearest to the pointer.</summary>
    public EvalMove? Nearest(double x) => IsUsable ? _history.Moves.MinBy(m => Math.Abs(X(m.Number) - x)) : null;

    /// <summary>The texts for a move: which one, the evaluation, and the time.</summary>
    public (string Move, string Eval, string Time) Describe(EvalMove move) => (
        $"Move {move.Number}: {move.Move} by {(move.IsStello ? _history.Stello : _history.Opponent)}",
        move.Eval is null ? "no evaluation" : $"{GameViewModel.Text(move.Eval)} for {_history.Stello}",
        move.Seconds is double s ? Seconds(s) : "");

    private static string Seconds(double seconds) =>
        seconds < 60 ? $"{seconds.ToString(seconds < 10 ? "0.#" : "0", CultureInfo.CurrentCulture)} s" : $"{(int)seconds / 60}:{(int)seconds % 60:00}";

    private List<(double, double)> Points(bool stello) =>
        [.. _history.Moves.Where(m => m.IsStello == stello && m.Eval is not null).Select(m => (X(m.Number), Y(Math.Clamp(m.Eval!.Value, -64, 64))))];
}
