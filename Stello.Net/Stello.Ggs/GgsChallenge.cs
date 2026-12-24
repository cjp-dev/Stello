namespace Stello.Ggs;

/// <summary>A challenge as the user fills it in: checks the values, says whether the opponent lets it through.</summary>
public sealed record GgsChallenge(string Opponent)
{
    public GgsGameKind Kind { get; init; }

    /// <summary>Discs of a random start position.</summary>
    public string Discs { get; init; } = "16";

    /// <summary>The colour asked for in a standard game: <c>b</c>, <c>w</c>, or null for either.</summary>
    public char? Color { get; init; }

    public string Initial { get; init; } = "05:00";

    public string Increment { get; init; } = "00:00";

    public string Extension { get; init; } = "02:00";

    public bool SameClock { get; init; } = true;

    public string OpponentInitial { get; init; } = "05:00";

    public string OpponentIncrement { get; init; } = "00:00";

    public string OpponentExtension { get; init; } = "02:00";

    public bool Rated { get; init; }

    public static GgsChallenge From(string opponent, GgsMatchType type, GgsClock clock, bool rated)
    {
        string initial = GgsTime.Format(clock.Initial.Time), increment = GgsTime.Format(clock.Increment.Time), extension = GgsTime.Format(clock.Extension.Time);
        return new GgsChallenge(opponent)
        {
            Kind = GgsGameKinds.KindOf(type),
            Discs = (type.Random ? type.RandomDiscs : 16).ToString(System.Globalization.CultureInfo.InvariantCulture),
            Color = type.Color,
            Initial = initial,
            Increment = increment,
            Extension = extension,
            OpponentInitial = initial,
            OpponentIncrement = increment,
            OpponentExtension = extension,
            Rated = rated,
        };
    }

    /// <summary>The request, or why the values are not valid.</summary>
    public bool TryBuild(out GgsAsk ask, out string error)
    {
        ask = null!;
        int discs = 0;
        if (Kind.IsRandom() && (!int.TryParse(Discs, out discs) || discs is < GgsGameKinds.MinDiscs or > GgsGameKinds.MaxDiscs))
        {
            error = $"The number of random discs must be {GgsGameKinds.MinDiscs}–{GgsGameKinds.MaxDiscs}.";
            return false;
        }

        if (!TryClock(Initial, Increment, Extension, out GgsClock mine))
        {
            error = "Your clock is not valid. Use minutes:seconds, e.g. 05:00; the initial time can't be zero.";
            return false;
        }

        GgsClock theirs = mine;
        if (!SameClock && !TryClock(OpponentInitial, OpponentIncrement, OpponentExtension, out theirs))
        {
            error = "The opponent's clock is not valid. Use minutes:seconds, e.g. 05:00; the initial time can't be zero.";
            return false;
        }

        error = "";
        ask = new GgsAsk(Kind.ToType(discs, Color), mine, theirs, Opponent) { Rated = Rated };
        return true;
    }

    private static bool TryClock(string initial, string increment, string extension, out GgsClock clock)
    {
        clock = null!;
        if (!Time(initial, out TimeSpan ini) || ini == TimeSpan.Zero || !Time(increment, out TimeSpan inc) || !Time(extension, out TimeSpan ext))
        {
            return false;
        }

        clock = GgsClock.Of(ini, inc, ext);
        return true;

        static bool Time(string text, out TimeSpan time)
        {
            time = TimeSpan.Zero;
            // A bare number would mean seconds on GGS; asking for the colon avoids a 5-second game.
            return text.Trim() is "" or "0"
                || (text.Contains(':') && GgsTime.TryParse(text, out time) && time >= TimeSpan.Zero && time <= TimeSpan.FromHours(24));
        }
    }
}
