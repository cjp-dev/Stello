using System.Globalization;

namespace Stello.Ggs;

/// <summary>One period of a GGS clock: a time and its flags (GGS help "clock").</summary>
/// <param name="Time">The period's time, or the time left in a running clock.</param>
/// <param name="Not">The <c>N</c> flag: initial time "not loss", increment "not additive", extension "not add".</param>
/// <param name="Moves">Moves for the period (0 = the rest of the game; increment: every that many moves).</param>
public readonly record struct GgsClockPeriod(TimeSpan Time, bool Not, int Moves);

/// <summary>
/// A GGS clock: <c>ini[,[N]m1]/[inc[,[N]m2]]/[ext[,[N]m3]]</c>. A clock setting (in requests and at the start of a game)
/// and a running clock (in join/update messages, e.g. <c>01:59,0:0//02:00,0:0</c>, where the time is the time left and
/// <c>c:m</c> is the moves made and the period's moves) use the same shape.
/// </summary>
public sealed record GgsClock(GgsClockPeriod Initial, GgsClockPeriod Increment, GgsClockPeriod Extension)
{
    /// <summary>The time left (running clock) or the initial time (setting).</summary>
    public TimeSpan Main => Initial.Time;

    public static bool TryParse(string? text, out GgsClock clock)
    {
        clock = null!;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string[] fields = text.Trim().Split('/');
        if (fields.Length != 3
            || !TryParsePeriod(fields[0], defaultMoves: 0, out GgsClockPeriod initial)
            || !TryParsePeriod(fields[1], defaultMoves: 1, out GgsClockPeriod increment)
            || !TryParsePeriod(fields[2], defaultMoves: 0, out GgsClockPeriod extension))
        {
            return false;
        }

        clock = new GgsClock(initial, increment, extension);
        return true;
    }

    public static GgsClock Parse(string text) =>
        TryParse(text, out GgsClock clock) ? clock : throw new FormatException($"Not a GGS clock: '{text}'.");

    /// <summary>A simple clock setting: <paramref name="initial"/> for the game, optional increment and extension.</summary>
    public static GgsClock Of(TimeSpan initial, TimeSpan increment = default, TimeSpan extension = default) =>
        new(new GgsClockPeriod(initial, false, 0), new GgsClockPeriod(increment, false, 1), new GgsClockPeriod(extension, false, 0));

    /// <summary>The setting in the form <c>ask</c> takes, e.g. <c>05:00//02:00</c>.</summary>
    public string FormatSetting()
    {
        string Period(GgsClockPeriod period, int defaultMoves, bool omitZero)
        {
            if (omitZero && period.Time == TimeSpan.Zero)
            {
                return "";
            }

            string text = GgsTime.Format(period.Time);
            if (period.Not || period.Moves != defaultMoves)
            {
                text += "," + (period.Not ? "N" : "") + (period.Moves != defaultMoves ? period.Moves.ToString(CultureInfo.InvariantCulture) : "");
            }

            return text;
        }

        return Period(Initial, 0, false) + "/" + Period(Increment, 1, true) + "/" + Period(Extension, 0, false);
    }

    public override string ToString() => FormatSetting();

    private static bool TryParsePeriod(string field, int defaultMoves, out GgsClockPeriod period)
    {
        period = new GgsClockPeriod(TimeSpan.Zero, false, defaultMoves);
        field = field.Trim();
        if (field.Length == 0)
        {
            return true;
        }

        int comma = field.IndexOf(',');
        string time = comma < 0 ? field : field[..comma];
        if (!GgsTime.TryParse(time, out TimeSpan span))
        {
            return false;
        }

        bool not = false;
        int moves = defaultMoves;
        if (comma >= 0)
        {
            string rest = field[(comma + 1)..].Trim();
            if (rest.StartsWith('N'))
            {
                not = true;
                rest = rest[1..];
            }

            // A running clock writes "<moves made>:<moves of the period>"; a setting writes just the period's moves.
            int colon = rest.IndexOf(':');
            if (colon >= 0)
            {
                rest = rest[(colon + 1)..];
            }

            if (rest.Length > 0 && !int.TryParse(rest, NumberStyles.None, CultureInfo.InvariantCulture, out moves))
            {
                return false;
            }
        }

        period = new GgsClockPeriod(span, not, moves);
        return true;
    }
}
