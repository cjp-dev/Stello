using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Stello.Ggs.App.Views;

/// <summary>The colours and the small parts that the graphs share.</summary>
internal static class ChartKit
{
    /// <summary>The two series colours; checked against <see cref="Surface"/> for colour blindness and contrast.</summary>
    public static readonly Brush Blue = Frozen("#338CED"), Orange = Frozen("#E76624");

    public static readonly Brush Ink = Frozen("#ECEEF0"), Muted = Frozen("#9AA1AB"), Surface = Frozen("#1F2328");

    public static readonly Pen Grid = FrozenPen("#343A42", 1), Zero = FrozenPen("#5A626C", 1), Crosshair = FrozenPen("#7A828C", 1), Ring = FrozenPen("#1F2328", 2), Border = FrozenPen("#4A525C", 1), Mark = FrozenPen("#ECEEF0", 1);

    public static readonly Typeface Face = new("Segoe UI"), Strong = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    public static FormattedText Text(Visual visual, string text, Brush brush, Typeface? face = null) => new(
        text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face ?? Face, 11, brush, VisualTreeHelper.GetDpi(visual).PixelsPerDip);

    public static Pen LinePen(Brush color)
    {
        var pen = new Pen(color, 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        return pen;
    }

    public static void DrawLine(DrawingContext dc, Brush color, IReadOnlyList<(double X, double Y)> points)
    {
        if (points.Count < 2)
        {
            return;
        }

        var geometry = new StreamGeometry();
        using (StreamGeometryContext context = geometry.Open())
        {
            context.BeginFigure(new Point(points[0].X, points[0].Y), isFilled: false, isClosed: false);
            context.PolyLineTo([.. points.Skip(1).Select(p => new Point(p.X, p.Y))], isStroked: true, isSmoothJoin: true);
        }

        geometry.Freeze();
        dc.DrawGeometry(null, LinePen(color), geometry);
    }

    /// <summary>A piece of the line and its text, centred on <paramref name="y"/>; returns where the text ends.</summary>
    public static double DrawKey(DrawingContext dc, Brush color, FormattedText text, double x, double y)
    {
        dc.DrawLine(LinePen(color), new Point(x + 1, y), new Point(x + 17, y));
        dc.DrawText(text, new Point(x + 24, y - (text.Height / 2)));
        return x + 24 + text.Width;
    }

    private static Brush Frozen(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }

    private static Pen FrozenPen(string color, double width)
    {
        var pen = new Pen(Frozen(color), width);
        pen.Freeze();
        return pen;
    }
}
