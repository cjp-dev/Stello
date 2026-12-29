using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.App.Views;

/// <summary>Ratings over time, a line for each type. The pointer shows the nearest match and the ratings at that time.</summary>
public sealed class RatingChart : FrameworkElement
{
    public static readonly DependencyProperty SeriesProperty = DependencyProperty.Register(
        nameof(Series), typeof(IReadOnlyList<RatingSeries>), typeof(RatingChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    // A colour belongs to a type, also when the other type is not shown.
    private static readonly Dictionary<string, Brush> Colors = new()
    {
        ["8"] = ChartKit.Blue, ["8r"] = ChartKit.Orange,
        ["1 min"] = ChartKit.Blue, ["3 min"] = ChartKit.Orange,
    };

    private static readonly Dictionary<string, string> Names = new()
    {
        ["8"] = "8 (normal start)", ["8r"] = "8r (random start)",
        ["1 min"] = "1 minute a side", ["3 min"] = "3 minutes a side (automatic matches)",
    };

    private double? _pointer;

    public IReadOnlyList<RatingSeries>? Series
    {
        get => (IReadOnlyList<RatingSeries>?)GetValue(SeriesProperty);
        set => SetValue(SeriesProperty, value);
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

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        // The background also makes the whole area react to the pointer.
        dc.DrawRectangle(ChartKit.Surface, null, new Rect(RenderSize));
        var plot = new RatingPlot(Series ?? [], ActualWidth, ActualHeight);
        if (plot.Lines.Count == 0)
        {
            return;
        }

        foreach ((double y, string text) in plot.RatingTicks)
        {
            double line = Math.Round(y) + 0.5;
            dc.DrawLine(ChartKit.Grid, new Point(RatingPlot.Left, line), new Point(plot.Width - RatingPlot.Right, line));
            FormattedText label = Text(text, ChartKit.Muted);
            dc.DrawText(label, new Point(RatingPlot.Left - 6 - label.Width, y - (label.Height / 2)));
        }

        foreach ((double x, string text) in plot.TimeTicks)
        {
            FormattedText label = Text(text, ChartKit.Muted);
            dc.DrawText(label, new Point(Math.Clamp(x - (label.Width / 2), 0, plot.Width - label.Width), plot.Height - RatingPlot.Bottom + 5));
        }

        if (plot.Lines.Count > 1)
        {
            double x = RatingPlot.Left;
            foreach ((string key, _) in plot.Lines)
            {
                x = ChartKit.DrawKey(dc, Colors[key], Text(Names[key], ChartKit.Ink), x, 10) + 16;
            }
        }

        RatingReadout? readout = _pointer is double pointer ? plot.Nearest(pointer) : null;
        if (readout is not null)
        {
            double x = Math.Round(readout.X) + 0.5;
            dc.DrawLine(ChartKit.Crosshair, new Point(x, RatingPlot.Top), new Point(x, plot.Height - RatingPlot.Bottom));
        }

        foreach ((string key, IReadOnlyList<(double X, double Y)> points) in plot.Lines)
        {
            ChartKit.DrawLine(dc, Colors[key], points);
            dc.DrawEllipse(Colors[key], ChartKit.Ring, new Point(points[^1].X, points[^1].Y), 5, 5);
        }

        foreach ((double x, double y, string text) in plot.EndLabels)
        {
            FormattedText label = Text(text, ChartKit.Ink);
            dc.DrawText(label, new Point(x, y - (label.Height / 2)));
        }

        if (readout is not null)
        {
            DrawReadout(dc, plot, readout);
        }
    }

    private void DrawReadout(DrawingContext dc, RatingPlot plot, RatingReadout readout)
    {
        foreach ((string key, double y, _) in readout.Values)
        {
            dc.DrawEllipse(Colors[key], ChartKit.Ring, new Point(readout.X, y), 5, 5);
        }

        FormattedText time = Text(readout.Time.ToLocalTime().ToString("g", CultureInfo.CurrentCulture), ChartKit.Muted), match = Text(readout.Match, ChartKit.Muted);
        var values = readout.Values.Select(v => (v.Key, Value: Text(v.Rating.ToString("0", CultureInfo.CurrentCulture), ChartKit.Ink, ChartKit.Strong), Name: Text(v.Key, ChartKit.Muted))).ToList();
        double row = time.Height + 2;
        double width = 16 + Math.Max(Math.Max(time.Width, match.Width), values.Max(v => 24 + v.Value.Width + 6 + v.Name.Width));
        double height = 12 + (row * (2 + values.Count));
        double left = readout.X + 12 + width <= plot.Width ? readout.X + 12 : Math.Max(0, readout.X - 12 - width);
        double top = Math.Clamp(RatingPlot.Top + 4, 0, Math.Max(0, plot.Height - height));
        dc.DrawRoundedRectangle(ChartKit.Surface, ChartKit.Border, new Rect(left + 0.5, top + 0.5, width, height), 4, 4);
        double y2 = top + 6;
        foreach ((string key, FormattedText value, FormattedText name) in values)
        {
            double x = ChartKit.DrawKey(dc, Colors[key], value, left + 8, y2 + (row / 2) - 1);
            dc.DrawText(name, new Point(x + 6, y2));
            y2 += row;
        }

        dc.DrawText(match, new Point(left + 8, y2));
        dc.DrawText(time, new Point(left + 8, y2 + row));
    }

    private FormattedText Text(string text, Brush brush, Typeface? face = null) => ChartKit.Text(this, text, brush, face);
}
