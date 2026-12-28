namespace Stello.Ggs;

/// <summary>A player of the Othello service: the replies to <c>who</c>, <c>/os finger</c> and <c>finger</c> together.</summary>
public sealed record GgsPlayerInfo(string Login)
{
    /// <summary>In the Othello service at the last <c>who</c>; null when not known (not connected, or not asked yet).</summary>
    public bool? IsOnline { get; init; }

    /// <summary>Takes requests now (<c>+</c> in who): online and playing fewer games than its <c>open</c> value.</summary>
    public bool IsOpen { get; init; }

    public bool IsPlaying { get; init; }

    /// <summary>The player's <c>rated</c> setting: with <c>rated -</c> the server refuses rated requests.</summary>
    public bool Rated { get; init; } = true;

    /// <summary>Stored games with anyone, or null when unknown.</summary>
    public int? Stored { get; init; }

    /// <summary>The decline formula as text; empty when none is set, null while the finger has not arrived.</summary>
    public string? Decline
    {
        get;
        init
        {
            field = value;
            Formula = GgsFormula.TryParse(value ?? "", out GgsFormula formula) ? formula : null;
        }
    }

    /// <summary>The decline formula, or null when there is none or it can't be read.</summary>
    public GgsFormula? Formula { get; private init; }

    /// <summary>Ratings by type key (<c>8</c>, <c>8r</c>); a type without rated games is missing.</summary>
    public IReadOnlyDictionary<string, GgsRating> Ratings { get; init; } = new Dictionary<string, GgsRating>();

    /// <summary>When the settings and ratings were fetched (UTC), or null if they never were.</summary>
    public DateTime? Fetched { get; init; }

    /// <summary>The name and info text the player gave to GGS; the only hint whether it is a program.</summary>
    public string Name { get; init; } = "";

    public string Info { get; init; } = "";

    public string Description => Info.Length == 0 ? Name : Name.Length == 0 ? Info : $"{Name} — {Info}";

    /// <summary>The rating in games of <paramref name="type"/>, or null without rated games.</summary>
    public GgsRating? RatingFor(GgsMatchType type) => Ratings.GetValueOrDefault(type.RatingKey);
}

/// <summary>What <c>finger</c> of the GGS server itself says about a player.</summary>
/// <param name="Lines">The whole reply.</param>
public sealed record GgsProfile(string Login, string Name, string Info, IReadOnlyList<string> Lines)
{
    public string Description => Info.Length == 0 ? Name : Name.Length == 0 ? Info : $"{Name} — {Info}";
}

/// <summary>What GGS says about one player when asked; the parts that did not arrive are null.</summary>
public sealed record GgsPlayerDetails(string Login)
{
    public GgsHistoryMessage? History { get; init; }

    public GgsFingerMessage? Finger { get; init; }

    public GgsProfile? Profile { get; init; }

    /// <summary>False when GGS said that there is no such player.</summary>
    public bool IsKnown { get; init; } = true;

    /// <summary>GGS has answered everything.</summary>
    public bool IsComplete { get; init; }
}

/// <summary>
/// Collects the descriptions from a <c>finger</c> of the GGS server itself. Its lines are not continuation lines, so
/// each arrives as a message: <c>: finger</c>, <c>login  : ant+</c>, <c>name   : …</c>, <c>info   : …</c>, <c>info  : …</c>;
/// the next <c>: finger</c> or <c>READY</c> ends it.
/// </summary>
internal sealed class GgsDescriptionReader
{
    private string? _login;
    private string _name = "";
    private readonly List<string> _info = [];
    private readonly List<string> _lines = [];
    private bool _reading;

    /// <summary>Takes the next message; returns a description when one is complete.</summary>
    public GgsProfile? Add(string header)
    {
        bool starts = header == ": finger";
        if (starts || header == "READY")
        {
            GgsProfile? done = _reading && _login is not null ? new GgsProfile(_login, _name, string.Join(' ', _info), [.. _lines]) : null;
            _reading = starts;
            _login = null;
            _name = "";
            _info.Clear();
            _lines.Clear();
            return done;
        }

        if (_reading)
        {
            _lines.Add(header);
        }

        int colon = _reading ? header.IndexOf(':') : -1;
        if (colon > 0)
        {
            string value = header[(colon + 1)..].Trim();
            switch (header[..colon].Trim())
            {
                case "login":
                    _login = value;
                    break;
                case "name":
                    _name = value;
                    break;
                case "info" when value.Length > 0:
                    _info.Add(value);
                    break;
            }
        }

        return null;
    }
}
