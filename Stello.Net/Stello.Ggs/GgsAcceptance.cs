using System.Globalization;

namespace Stello.Ggs;

public enum GgsVerdictKind
{
    /// <summary>The server passes the request on; the player can still decline it.</summary>
    Accepted,

    /// <summary>The server refuses the request.</summary>
    Refused,

    /// <summary>It depends on something only the server knows.</summary>
    Unknown,
}

/// <param name="Reasons">Why the request is refused; each is enough by itself.</param>
public sealed record GgsVerdict(GgsVerdictKind Kind, IReadOnlyList<string> Reasons)
{
    public static readonly GgsVerdict Accepted = new(GgsVerdictKind.Accepted, []);
    public static readonly GgsVerdict Unknown = new(GgsVerdictKind.Unknown, []);

    public static GgsVerdict Refused(params IReadOnlyList<string> reasons) => new(GgsVerdictKind.Refused, reasons);
}

/// <summary>The kinds of game Stello can play on 8×8 (the server has no synchro komi games).</summary>
public enum GgsGameKind
{
    Standard,
    Synchro,
    Komi,
    SynchroRandom,
    KomiRandom,
}

public static class GgsGameKinds
{
    public const int MinDiscs = 4;
    public const int MaxDiscs = 60;

    public static IReadOnlyList<GgsGameKind> All { get; } = Enum.GetValues<GgsGameKind>();

    public static bool IsRandom(this GgsGameKind kind) => kind is GgsGameKind.SynchroRandom or GgsGameKind.KomiRandom;

    public static GgsMatchType ToType(this GgsGameKind kind, int discs = 0, char? color = null) => new(
        8,
        kind is GgsGameKind.Synchro or GgsGameKind.SynchroRandom,
        kind is GgsGameKind.Komi or GgsGameKind.KomiRandom,
        kind.IsRandom() ? discs : 0,
        false,
        kind == GgsGameKind.Standard ? color : null);

    public static GgsGameKind KindOf(GgsMatchType type) => (type.Synchro, type.Komi, type.Random) switch
    {
        (_, true, true) => GgsGameKind.KomiRandom,
        (_, true, false) => GgsGameKind.Komi,
        (_, false, true) => GgsGameKind.SynchroRandom,
        (true, false, false) => GgsGameKind.Synchro,
        _ => GgsGameKind.Standard,
    };
}

/// <summary>Works out which requests a player's settings and decline formula let through.</summary>
public static class GgsAcceptance
{
    private static readonly int[] UsualSeconds = [30, 60, 120, 180, 300, 600, 900, 1200, 1800, 3600];
    private static readonly int[] UsualDiscs = [16, 18, 20, 14, 12, 10, 8, 24, 32];
    private static readonly TimeSpan UsualExtension = TimeSpan.FromMinutes(2);

    /// <summary>Whether the server passes the request on, whatever the player is doing now.</summary>
    /// <param name="me">The asking player, or null when unknown (their rating and stored games are then unknown).</param>
    public static GgsVerdict Check(GgsPlayerInfo player, GgsPlayerInfo? me, GgsAsk ask, bool rated)
    {
        if (rated && !player.Rated)
        {
            return GgsVerdict.Refused("they don't play rated games");
        }

        switch (player.Decline)
        {
            case null:
                return GgsVerdict.Unknown;
            case "":
                return GgsVerdict.Accepted;
            case ['[', 'd', 'i', 's', 'a', 'b', 'l', 'e', 'd', ..]:
                return GgsVerdict.Refused("their decline formula is broken, and the server then refuses every request");
        }

        if (player.Formula is not { } formula)
        {
            return GgsVerdict.Unknown;
        }

        GgsFormulaFacts facts = Facts(player, me, ask, rated);
        return formula.Evaluate(facts) switch
        {
            true => GgsVerdict.Refused(formula.Reasons(facts)),
            false => GgsVerdict.Accepted,
            null => GgsVerdict.Unknown,
        };
    }

    public static GgsFormulaFacts Facts(GgsPlayerInfo player, GgsPlayerInfo? me, GgsAsk ask, bool rated) =>
        // Two players have no stored games together when one of them has none at all.
        new(ask, rated, player.Stored == 0 || me?.Stored == 0 ? 0 : null)
        {
            OwnerRating = player.Decline is null ? null : player.RatingFor(ask.Type) ?? GgsRating.New,
            AskerRating = me?.Decline is null ? null : me.RatingFor(ask.Type) ?? GgsRating.New,
        };

    /// <summary>
    /// The requests a player lets through, e.g. <c>8, s8r14–20 · 01:00–30:00 · rated only</c>. Found by trying requests
    /// against the formula, with equal clocks.
    /// </summary>
    public static string Summarize(GgsPlayerInfo player, GgsPlayerInfo? me)
    {
        if (player.Decline is null)
        {
            return "?";
        }

        int[] seconds = Seconds(player);
        var accepted = new List<(GgsGameKind Kind, int Discs, int Seconds, bool Rated)>();
        bool unknown = false;
        foreach (bool rated in (bool[])[true, false])
        {
            foreach ((GgsGameKind kind, int discs) in Games(player))
            {
                foreach (int time in seconds)
                {
                    GgsVerdictKind verdict = Try(player, me, kind, discs, time, rated);
                    if (verdict == GgsVerdictKind.Accepted)
                    {
                        accepted.Add((kind, discs, time, rated));
                    }

                    unknown |= verdict == GgsVerdictKind.Unknown;
                }
            }
        }

        if (accepted.Count == 0)
        {
            // Some programs only play when a narrow win doesn't cost them rating points: say what a stronger player gets.
            if (me is not null && AsStrongAs(player, me) is { } equal && Summarize(player, equal) is ['8' or 's', ..] stronger)
            {
                return $"nothing at your rating; stronger players: {stronger}";
            }

            return unknown ? "depends on more than the request (see the formula)" : "nothing";
        }

        var types = new List<string>();
        foreach (var group in accepted.GroupBy(a => a.Kind).OrderBy(g => g.Key))
        {
            var first = group.First();
            types.Add(group.Key.IsRandom()
                ? $"{(group.Key == GgsGameKind.SynchroRandom ? "s8r" : "8kr")}{Ranges(player, me, group.Key, first.Seconds, first.Rated)}"
                : group.Key.ToType().ToString());
        }

        int min = accepted.Min(a => a.Seconds), max = accepted.Max(a => a.Seconds);
        string time1 = GgsTime.Format(TimeSpan.FromSeconds(min)), time2 = GgsTime.Format(TimeSpan.FromSeconds(max));
        string? times = (min == seconds[0], max == seconds[^1]) switch
        {
            (true, true) => null,
            (true, false) => $"up to {time2}",
            (false, true) => $"from {time1}",
            _ => $"{time1}–{time2}",
        };
        string? ratedText = accepted.TrueForAll(a => a.Rated) ? "rated only" : accepted.TrueForAll(a => !a.Rated) ? "unrated only" : null;
        return string.Join(" · ", new[] { string.Join(", ", types), times, ratedText }.Where(t => t is not null));
    }

    /// <summary>The kinds of game that are accepted with some clock and number of discs, or may be.</summary>
    public static IReadOnlySet<GgsGameKind> Kinds(GgsPlayerInfo player, GgsPlayerInfo? me)
    {
        int[] seconds = Seconds(player);
        HashSet<GgsGameKind> kinds = Games(player)
            .Where(g => seconds.Any(s =>
                Try(player, me, g.Kind, g.Discs, s, true) != GgsVerdictKind.Refused
                || Try(player, me, g.Kind, g.Discs, s, false) != GgsVerdictKind.Refused))
            .Select(g => g.Kind)
            .ToHashSet();
        return kinds.Count == 0 && me is not null && AsStrongAs(player, me) is { } stronger ? Kinds(player, stronger) : kinds;
    }

    /// <summary>
    /// The preferred request if it is let through, otherwise the nearest one that is: the same clock with another
    /// type first, then other clocks. If nothing fits as an unrated game and <paramref name="canRate"/> is false, a
    /// request that would fit as a rated game, so that only the rating is in the way.
    /// </summary>
    public static (GgsMatchType Type, GgsClock Clock, bool Rated) Suggest(
        GgsPlayerInfo player, GgsPlayerInfo? me, GgsMatchType preferredType, GgsClock preferredClock, bool preferRated, bool canRate)
    {
        List<GgsMatchType> types =
        [
            preferredType with { Color = null },
            .. Games(player).OrderBy(g => g.Kind != GgsGameKinds.KindOf(preferredType)).Select(g => g.Kind.ToType(g.Discs)),
        ];
        double wanted = Math.Max(1, preferredClock.Main.TotalSeconds);
        List<GgsClock> clocks =
        [
            preferredClock,
            .. Seconds(player).OrderBy(s => Math.Abs(Math.Log(s / wanted))).Select(s => GgsClock.Of(TimeSpan.FromSeconds(s), extension: UsualExtension)),
        ];
        bool[] ratings = canRate ? [preferRated, !preferRated] : [false, true];
        foreach (GgsVerdictKind kind in (GgsVerdictKind[])[GgsVerdictKind.Accepted, GgsVerdictKind.Unknown])
        {
            foreach (bool rated in ratings)
            {
                foreach (GgsClock clock in clocks)
                {
                    foreach (GgsMatchType type in types)
                    {
                        if (Check(player, me, new GgsAsk(type, clock, clock, player.Login), rated).Kind == kind)
                        {
                            return (type, clock, rated && canRate);
                        }
                    }
                }
            }
        }

        // Only the rating is in the way: the request it would take from a stronger player.
        return me is not null && AsStrongAs(player, me) is { } stronger
            ? Suggest(player, stronger, preferredType, preferredClock, preferRated, canRate)
            : (types[0], preferredClock, preferRated && canRate);
    }

    /// <summary><paramref name="me"/> with the player's own ratings, or null if it has them already.</summary>
    private static GgsPlayerInfo? AsStrongAs(GgsPlayerInfo player, GgsPlayerInfo me) =>
        ReferenceEquals(me.Ratings, player.Ratings) ? null : me with { Ratings = player.Ratings };

    private static GgsVerdictKind Try(GgsPlayerInfo player, GgsPlayerInfo? me, GgsGameKind kind, int discs, int seconds, bool rated)
    {
        GgsClock clock = GgsClock.Of(TimeSpan.FromSeconds(seconds), extension: UsualExtension);
        return Check(player, me, new GgsAsk(kind.ToType(discs), clock, clock, player.Login), rated).Kind;
    }

    /// <summary>Usual times, and those just below, at and above each number in the formula, where its answer can change.</summary>
    private static int[] Seconds(GgsPlayerInfo player) =>
        [.. UsualSeconds.Concat(Around(player, 10, 6 * 3600)).Distinct().Order()];

    /// <summary>One game of each kind; random games with the usual discs and those around the formula's numbers.</summary>
    private static IEnumerable<(GgsGameKind Kind, int Discs)> Games(GgsPlayerInfo player)
    {
        int[] discs = [.. UsualDiscs.Concat(Around(player, GgsGameKinds.MinDiscs, GgsGameKinds.MaxDiscs)).Distinct()];
        return GgsGameKinds.All.SelectMany(k => k.IsRandom() ? discs.Select(d => (k, d)) : [(k, 0)]);
    }

    private static IEnumerable<int> Around(GgsPlayerInfo player, int min, int max) =>
        (player.Formula?.Integers ?? [])
            .Where(n => n >= min - 1 && n <= max + 1)
            .SelectMany(n => (int[])[(int)n - 1, (int)n, (int)n + 1])
            .Where(n => n >= min && n <= max)
            // A hostile formula could hold thousands of numbers.
            .Distinct()
            .Take(60);

    /// <summary>The accepted numbers of random discs: <c>14–20</c>, or <c>n</c> when all are.</summary>
    private static string Ranges(GgsPlayerInfo player, GgsPlayerInfo? me, GgsGameKind kind, int seconds, bool rated)
    {
        var ranges = new List<(int From, int To)>();
        for (int discs = GgsGameKinds.MinDiscs; discs <= GgsGameKinds.MaxDiscs; discs++)
        {
            if (Try(player, me, kind, discs, seconds, rated) != GgsVerdictKind.Accepted)
            {
                continue;
            }

            if (ranges.Count > 0 && ranges[^1].To == discs - 1)
            {
                ranges[^1] = (ranges[^1].From, discs);
            }
            else
            {
                ranges.Add((discs, discs));
            }
        }

        return ranges is [(GgsGameKinds.MinDiscs, GgsGameKinds.MaxDiscs)]
            ? "n"
            : string.Join('+', ranges.Select(r => r.From == r.To
                ? r.From.ToString(CultureInfo.InvariantCulture)
                : string.Create(CultureInfo.InvariantCulture, $"{r.From}–{r.To}")));
    }
}
