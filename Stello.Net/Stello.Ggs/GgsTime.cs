using System.Globalization;

namespace Stello.Ggs;

/// <summary>GGS times: <c>[-][days.][[HH:]MM:]SS</c> (server HHMMSS::print / HHMMSS::parse).</summary>
public static class GgsTime
{
    public static bool TryParse(ReadOnlySpan<char> text, out TimeSpan time)
    {
        time = TimeSpan.Zero;
        text = text.Trim();
        bool negative = text.StartsWith("-");
        if (negative)
        {
            text = text[1..];
        }

        if (text.IsEmpty)
        {
            return false;
        }

        long days = 0;
        int dot = text.IndexOf('.');
        if (dot >= 0)
        {
            if (!long.TryParse(text[..dot], NumberStyles.None, CultureInfo.InvariantCulture, out days))
            {
                return false;
            }

            text = text[(dot + 1)..];
        }

        long seconds = 0;
        int parts = 0;
        foreach (Range range in text.Split(':'))
        {
            if (++parts > 3 || !long.TryParse(text[range], NumberStyles.None, CultureInfo.InvariantCulture, out long part))
            {
                return false;
            }

            seconds = seconds * 60 + part;
        }

        seconds += days * 86400;
        time = TimeSpan.FromSeconds(negative ? -seconds : seconds);
        return true;
    }

    // At 10:24 UTC on 28 December 2026 the server said 04:24 CST.
    private static readonly TimeZoneInfo? ServerZone = TimeZoneInfo.TryFindSystemTimeZoneById("America/Chicago", out TimeZoneInfo? zone) ? zone : null;

    /// <summary>A date from <c>stored</c> or <c>history</c>, which the server writes in its own time zone (US Central), as UTC.</summary>
    public static DateTime FromServer(DateTime date)
    {
        date = DateTime.SpecifyKind(date, DateTimeKind.Unspecified);
        // The hour that is skipped in spring does not occur in the server's dates, but don't fail on it.
        return ServerZone is null || ServerZone.IsInvalidTime(date)
            ? DateTime.SpecifyKind(date.AddHours(6), DateTimeKind.Utc)
            : TimeZoneInfo.ConvertTimeToUtc(date, ServerZone);
    }

    /// <summary><c>MM:SS</c>, or <c>HH:MM:SS</c> from one hour, as the server prints a clock setting.</summary>
    public static string Format(TimeSpan time)
    {
        long total = (long)Math.Round(Math.Abs(time.TotalSeconds));
        string sign = time < TimeSpan.Zero ? "-" : "";
        long hours = total / 3600;
        long minutes = total / 60 % 60;
        long seconds = total % 60;
        return hours > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{sign}{hours:00}:{minutes:00}:{seconds:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{sign}{minutes:00}:{seconds:00}");
    }
}
