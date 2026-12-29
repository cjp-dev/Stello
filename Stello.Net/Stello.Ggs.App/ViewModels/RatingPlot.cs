using System.Globalization;

namespace Stello.Ggs.App.ViewModels;

/// <summary>A player's rating after a match (UTC), with a text about the match.</summary>
public sealed record RatingPoint(DateTime Time, double Rating, string Match);

/// <summary>The ratings of one type, <c>8</c> or <c>8r</c> on GGS, <c>1 min</c> or <c>3 min</c> on FlipSight, oldest first.</summary>
public sealed record RatingSeries(string Key, IReadOnlyList<RatingPoint> Points)
{
    /// <summary>The types in the graph, in the order of their colours. The others are rare, and Stello doesn't play them.</summary>
    public static readonly IReadOnlyList<string> Keys = ["8", "8r"];

    /// <summary>
    /// The ratings after each match. Most lists only have the rating before a match: the rating after one is then that before
    /// the next, and after the last one it is the current rating.
    /// </summary>
    /// <param name="keys">The types to show, in the order of their colours; null for those of GGS.</param>
    public static IReadOnlyList<RatingSeries> From(
        IEnumerable<(DateTime Time, string? Key, double? Before, double? After, string Match)> matches, IReadOnlyDictionary<string, GgsRating>? current, IReadOnlyList<string>? keys = null)
    {
        var all = matches.OrderBy(m => m.Time).ToList();
        var series = new List<RatingSeries>();
        foreach (string key in keys ?? Keys)
        {
            var own = all.Where(m => m.Key == key).ToList();
            var points = new List<RatingPoint>();
            for (int i = 0; i < own.Count; i++)
            {
                double? rating = own[i].After ?? (i + 1 < own.Count ? own[i + 1].Before : current?.GetValueOrDefault(key)?.Rating);
                if (rating is double r)
                {
                    points.Add(new RatingPoint(own[i].Time, r, own[i].Match));
                }
            }

            if (points.Count > 0)
            {
                series.Add(new RatingSeries(key, points));
            }
        }

        return series;
    }
}

/// <summary>What the graph shows at a point in time.</summary>
public sealed record RatingReadout(double X, DateTime Time, string Match, IReadOnlyList<(string Key, double Y, double Rating)> Values);

/// <summary>The geometry of a rating graph of a given size: where the lines, the axes and the labels go.</summary>
public sealed class RatingPlot
{
    public const double Left = 44, Right = 64, Top = 24, Bottom = 22;

    private const double LabelHeight = 14, LabelWidth = 68;

    private static readonly double[] RatingSteps = [5, 10, 25, 50, 100, 200, 500, 1000];

    private static readonly TimeSpan[] TimeSteps =
    [
        TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromHours(1), TimeSpan.FromHours(3), TimeSpan.FromHours(6), TimeSpan.FromHours(12),
        .. new[] { 1, 2, 3, 7, 14, 30, 61, 91, 182, 365, 730, 1825 }.Select(d => TimeSpan.FromDays(d)),
    ];

    private readonly IReadOnlyList<RatingSeries> _series;
    private readonly DateTime _start;
    private readonly double _seconds, _low, _high;

    /// <param name="zone">The time zone of the axis; null for the computer's.</param>
    public RatingPlot(IReadOnlyList<RatingSeries> series, double width, double height, TimeZoneInfo? zone = null)
    {
        zone ??= TimeZoneInfo.Local;
        _series = series;
        Width = width;
        Height = height;
        if (series.Count == 0 || PlotWidth <= 0 || PlotHeight <= 0)
        {
            return;
        }

        IEnumerable<RatingPoint> points = series.SelectMany(s => s.Points);
        DateTime start = points.Min(p => p.Time), end = points.Max(p => p.Time);
        if (end - start < TimeSpan.FromMinutes(10))
        {
            // One match, or a few in a row: leave some time around them.
            start = start.AddMinutes(-30);
            end = end.AddMinutes(30);
        }

        _start = start;
        _seconds = (end - start).TotalSeconds;

        double low = points.Min(p => p.Rating), high = points.Max(p => p.Rating);
        double step = RatingSteps.FirstOrDefault(s => Math.Ceiling(high / s) - Math.Floor(low / s) <= 5, RatingSteps[^1]);
        _low = Math.Floor(low / step) * step;
        _high = Math.Ceiling(high / step) * step;
        if (_high == _low)
        {
            _low -= step;
            _high += step;
        }

        RatingTicks = [.. Enumerable.Range(0, (int)Math.Round((_high - _low) / step) + 1)
            .Select(i => _low + (i * step))
            .Select(r => (Y(r), r.ToString("0", CultureInfo.CurrentCulture)))];
        TimeTicks = FindTimeTicks(start, end, zone);
        Lines = [.. series.Select(s => (s.Key, (IReadOnlyList<(double, double)>)[.. s.Points.Select(p => (X(p.Time), Y(p.Rating)))]))];
        EndLabels = FindEndLabels();
    }

    public double Width { get; }

    public double Height { get; }

    public double PlotWidth => Width - Left - Right;

    public double PlotHeight => Height - Top - Bottom;

    /// <summary>The horizontal grid lines.</summary>
    public IReadOnlyList<(double Y, string Text)> RatingTicks { get; } = [];

    public IReadOnlyList<(double X, string Text)> TimeTicks { get; } = [];

    public IReadOnlyList<(string Key, IReadOnlyList<(double X, double Y)> Points)> Lines { get; } = [];

    /// <summary>The latest rating of each type, to the right of the end of its line (Y is the middle of the text).</summary>
    public IReadOnlyList<(double X, double Y, string Text)> EndLabels { get; } = [];

    /// <summary>The match nearest to the pointer, and every type's rating at that time.</summary>
    public RatingReadout? Nearest(double x)
    {
        if (Lines.Count == 0)
        {
            return null;
        }

        RatingPoint nearest = _series.SelectMany(s => s.Points).MinBy(p => Math.Abs(X(p.Time) - x))!;
        return new RatingReadout(X(nearest.Time), nearest.Time, nearest.Match,
            [.. _series
                .Select(s => (s.Key, Point: s.Points.LastOrDefault(p => p.Time <= nearest.Time)))
                .Where(v => v.Point is not null)
                .Select(v => (v.Key, Y(v.Point!.Rating), v.Point.Rating))]);
    }

    private double X(DateTime time) => Left + ((time - _start).TotalSeconds / _seconds * PlotWidth);

    private double Y(double rating) => Top + ((_high - rating) / (_high - _low) * PlotHeight);

    private List<(double, string)> FindTimeTicks(DateTime start, DateTime end, TimeZoneInfo zone)
    {
        // A label needs some 80 pixels.
        double room = Math.Clamp(Math.Floor(PlotWidth / 80), 1, 7);
        TimeSpan step = TimeSteps.FirstOrDefault(s => (end - start) / s <= room, TimeSteps[^1]);
        DateTime from = TimeZoneInfo.ConvertTimeFromUtc(start, zone), to = TimeZoneInfo.ConvertTimeFromUtc(end, zone);
        // Days start at the first midnight, hours at a full one.
        DateTime tick = from.Date + (step >= TimeSpan.FromDays(1) ? TimeSpan.FromDays(Math.Ceiling(from.TimeOfDay.TotalDays)) : step * Math.Ceiling(from.TimeOfDay / step));
        bool severalYears = from.Year != to.Year;
        var ticks = new List<(double, string)>();
        for (; tick <= to; tick += step)
        {
            if (!zone.IsInvalidTime(tick))
            {
                string text = tick.TimeOfDay == TimeSpan.Zero
                    ? tick.ToString(severalYears ? "d MMM yy" : "d MMM", CultureInfo.CurrentCulture)
                    : tick.ToString("t", CultureInfo.CurrentCulture);
                ticks.Add((X(TimeZoneInfo.ConvertTimeToUtc(tick, zone)), text));
            }
        }

        if (ticks.Count == 0)
        {
            ticks.Add((X(end), to.ToString("g", CultureInfo.CurrentCulture)));
        }

        return ticks;
    }

    private List<(double, double, string)> FindEndLabels()
    {
        var labels = new List<(double X, double Y, string Text)>();
        foreach ((RatingSeries series, (_, IReadOnlyList<(double X, double Y)> points)) in _series.Zip(Lines))
        {
            string text = $"{series.Key}: {series.Points[^1].Rating.ToString("0", CultureInfo.CurrentCulture)}";
            labels.Add((points[^1].X + 8, points[^1].Y, text));
        }

        if (labels.Count == 2 && Math.Abs(labels[0].X - labels[1].X) < LabelWidth && Math.Abs(labels[0].Y - labels[1].Y) < LabelHeight)
        {
            // Move them just far enough apart to be read.
            double middle = (labels[0].Y + labels[1].Y) / 2, sign = labels[0].Y <= labels[1].Y ? -1 : 1;
            labels[0] = labels[0] with { Y = middle + (sign * LabelHeight / 2) };
            labels[1] = labels[1] with { Y = middle - (sign * LabelHeight / 2) };
        }

        return labels;
    }
}
