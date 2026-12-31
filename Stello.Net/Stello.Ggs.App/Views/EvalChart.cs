using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.App.Views;

/// <summary>Both players' evaluations from Stello's side and their thinking times, by move. The pointer shows the nearest move.</summary>
public sealed class EvalChart : FrameworkElement
{
    public static readonly DependencyProperty HistoryProperty = DependencyProperty.Register(
        nameof(History), typeof(EvalHistory), typeof(EvalChart), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MarkedProperty = DependencyProperty.Register(
        nameof(Marked), typeof(int), typeof(EvalChart), new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    private double? _pointer;

    /// <summary>A move was clicked: its number.</summary>
    public event Action<int>? MoveClicked;

    /// <summary>The number of the move with a line through it; 0 for none.</summary>
    public int Marked
    {
        get => (int)GetValue(MarkedProperty);
        set => SetValue(MarkedProperty, value);
    }

    /// <summary>What the graph says without evaluations.</summary>
    public string EmptyText { get; set; } = "No evaluations yet";

    public EvalHistory? History
    {
        get => (EvalHistory?)GetValue(HistoryProperty);
        set => SetValue(HistoryProperty, value);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        _pointer = e.GetPosition(this).X;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _pointer = null;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (MoveClicked is not null && History is { } history
            && new EvalPlot(history, ActualWidth, ActualHeight).Nearest(e.GetPosition(this).X) is { } move)
        {
            MoveClicked(move.Number);
            e.Handled = true;
        }
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        // The background also makes the whole area react to the pointer.
        dc.DrawRoundedRectangle(ChartKit.Surface, null, new Rect(RenderSize), 6, 6);
        if (History is not { } history || new EvalPlot(history, ActualWidth, ActualHeight) is not { IsUsable: true } plot)
        {
            return;
        }

        double right = plot.Width - EvalPlot.Right;
        foreach ((double y, string text) in plot.EvalTicks)
        {
            double line = Math.Round(y) + 0.5;
            dc.DrawLine(text == "0" ? ChartKit.Zero : ChartKit.Grid, new Point(EvalPlot.Left, line), new Point(right, line));
            DrawLabel(dc, text, y);
        }

        foreach ((double x, string text) in plot.MoveTicks)
        {
            FormattedText label = ChartKit.Text(this, text, ChartKit.Muted);
            dc.DrawText(label, new Point(Math.Min(x - (label.Width / 2), plot.Width - label.Width), plot.StripBottom + 2));
        }

        double baseline = Math.Round(plot.StripBottom) + 0.5;
        dc.DrawLine(ChartKit.Grid, new Point(EvalPlot.Left, baseline), new Point(right, baseline));
        DrawLegend(dc, plot, history);

        if (Marked > 0)
        {
            double x = Math.Round(plot.X(Marked)) + 0.5;
            dc.DrawLine(ChartKit.Mark, new Point(x, EvalPlot.Top), new Point(x, plot.StripBottom));
        }

        EvalMove? pointed = _pointer is double pointer ? plot.Nearest(pointer) : null;
        if (pointed is not null)
        {
            double x = Math.Round(plot.X(pointed.Number)) + 0.5;
            dc.DrawLine(ChartKit.Crosshair, new Point(x, EvalPlot.Top), new Point(x, plot.StripBottom));
        }

        if (plot.Bars.Count > 0)
        {
            DrawLabel(dc, plot.TimeLimitText, plot.StripTop + 4);
            FormattedText title = ChartKit.Text(this, "Thinking time", ChartKit.Muted);
            dc.DrawText(title, new Point(EvalPlot.Left, plot.StripTop - title.Height - 1));
            foreach ((bool isStello, double x, double height) in plot.Bars)
            {
                dc.DrawRectangle(isStello ? ChartKit.Blue : ChartKit.Orange, null, new Rect(x - (plot.BarWidth / 2), plot.StripBottom - height, plot.BarWidth, height));
            }
        }

        foreach ((Brush color, IReadOnlyList<(double X, double Y)> points) in new[] { (ChartKit.Orange, plot.Opponent), (ChartKit.Blue, plot.Stello) })
        {
            ChartKit.DrawLine(dc, color, points);
            foreach ((double x, double y) in points)
            {
                dc.DrawEllipse(color, null, new Point(x, y), 2.5, 2.5);
            }
        }

        if (plot.Stello.Count + plot.Opponent.Count == 0)
        {
            FormattedText none = ChartKit.Text(this, EmptyText, ChartKit.Muted);
            dc.DrawText(none, new Point(EvalPlot.Left + ((plot.PlotWidth - none.Width) / 2), plot.Y(0) - none.Height - 3));
        }

        if (pointed is not null)
        {
            DrawReadout(dc, plot, pointed);
        }
    }

    private void DrawLabel(DrawingContext dc, string text, double y)
    {
        FormattedText label = ChartKit.Text(this, text, ChartKit.Muted);
        dc.DrawText(label, new Point(EvalPlot.Left - 6 - label.Width, y - (label.Height / 2)));
    }

    private void DrawLegend(DrawingContext dc, EvalPlot plot, EvalHistory history)
    {
        FormattedText stello = ChartKit.Text(this, history.Stello, ChartKit.Ink), opponent = ChartKit.Text(this, history.Opponent, ChartKit.Ink);
        double x = plot.Width - EvalPlot.Right - stello.Width - opponent.Width - 48 - 14;
        FormattedText title = ChartKit.Text(this, $"Evaluation for {history.Stello}", ChartKit.Muted);
        if (EvalPlot.Left + title.Width + 12 <= x)
        {
            dc.DrawText(title, new Point(EvalPlot.Left, 10 - (title.Height / 2)));
        }

        x = ChartKit.DrawKey(dc, ChartKit.Blue, stello, Math.Max(4, x), 10);
        ChartKit.DrawKey(dc, ChartKit.Orange, opponent, x + 14, 10);
    }

    private void DrawReadout(DrawingContext dc, EvalPlot plot, EvalMove move)
    {
        double x = plot.X(move.Number);
        if (move.Eval is double eval)
        {
            dc.DrawEllipse(move.IsStello ? ChartKit.Blue : ChartKit.Orange, ChartKit.Ring, new Point(x, plot.Y(eval)), 5, 5);
        }

        (string name, string value, string time) = plot.Describe(move);
        FormattedText[] lines =
        [
            ChartKit.Text(this, value, ChartKit.Ink, ChartKit.Strong),
            ChartKit.Text(this, name, ChartKit.Muted),
            .. time.Length > 0 ? (FormattedText[])[ChartKit.Text(this, time, ChartKit.Muted)] : [],
        ];
        double row = lines[0].Height + 1, width = 16 + lines.Max(l => l.Width), height = 10 + (row * lines.Length);
        double left = x + 12 + width <= plot.Width ? x + 12 : Math.Max(0, x - 12 - width);
        dc.DrawRoundedRectangle(ChartKit.Surface, ChartKit.Border, new Rect(left + 0.5, EvalPlot.Top + 0.5, width, height), 4, 4);
        for (int i = 0; i < lines.Length; i++)
        {
            dc.DrawText(lines[i], new Point(left + 8, EvalPlot.Top + 5 + (i * row)));
        }
    }
}
