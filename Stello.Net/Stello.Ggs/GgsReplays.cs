namespace Stello.Ggs;

/// <summary>The games of a match to replay, or why there are none.</summary>
public sealed record GgsReplay(IReadOnlyList<ReplayGame> Games, string? Problem = null)
{
    /// <summary>The match, when it was looked up; it knows more than the games (ratings, how they ended).</summary>
    public GgsMatchResult? Match { get; init; }

    public static GgsReplay Fail(string problem) => new([], problem);

    /// <summary>Reads GGF.</summary>
    public static GgsReplay Read(string text)
    {
        try
        {
            IReadOnlyList<ReplayGame> games = GgfReader.Read(text);
            return games.Count > 0 ? new GgsReplay(games) : Fail("GGS sent no game.");
        }
        catch (FormatException ex)
        {
            return Fail(ex.Message);
        }
    }
}

/// <summary>
/// Finds the games of a match: in Stello's own files, otherwise in GGS's archive, which has the rated matches of all players.
/// Fetched ones are kept until the program ends.
/// </summary>
/// <param name="bot">The running bot, or null.</param>
/// <param name="login">Stello's login.</param>
public sealed class GgsReplays(GgsArchive archive, GgsResultStore results, Func<GgsBot?> bot, Func<string> login)
{
    private readonly Dictionary<string, GgsReplay> _fetched = [];

    /// <param name="match">A match of Stello's, or one of another player from the server's history.</param>
    public async Task<GgsReplay> LoadAsync(GgsMatchResult match)
    {
        GgsMatchResult own = Own(match);
        try
        {
            if (archive.Load(own) is { Count: > 0 } saved)
            {
                return new GgsReplay(saved) { Match = own };
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
        {
            // The archive may still have it.
            if (own.ArchiveId is null)
            {
                return GgsReplay.Fail($"The saved game can't be read: {ex.Message}");
            }
        }

        if (own.ArchiveId is not { } id)
        {
            return GgsReplay.Fail(own.Rated == true
                ? "The match is not saved on this computer, and its number in GGS's archive is not known."
                : "The match is not saved on this computer, and GGS keeps only rated matches.");
        }

        if (_fetched.TryGetValue(id, out GgsReplay? known))
        {
            return known with { Match = own };
        }

        GgsReplay replay = bot() is { } running
            ? await running.FetchGameAsync(id, own.Login, own.Opponent)
            : GgsReplay.Fail("This match has to be fetched from GGS. Connect to GGS first.");
        if (replay.Games.Count > 0)
        {
            _fetched[id] = replay;
        }

        return replay with { Match = own };
    }

    /// <summary>A match of a tournament. The schedule has no archive number, so that is looked up in the players' histories.</summary>
    public async Task<GgsReplay> LoadAsync(GgsTournament tournament, GgsPairing pairing)
    {
        if (pairing.State != GgsPairingState.Finished || pairing.Result is null)
        {
            return GgsReplay.Fail("This match has not been played to an end.");
        }

        string me = login();
        if (pairing.Includes(me) && Find(results.Results(me), tournament, pairing) is { } own)
        {
            return await LoadAsync(own);
        }

        if (bot() is not { Status: GgsStatus.Ready } running)
        {
            return GgsReplay.Fail("This match has to be fetched from GGS. Connect to GGS first.");
        }

        foreach (string player in new[] { pairing.First, pairing.Second })
        {
            GgsHistoryMessage? history = (await running.FetchDetailsAsync(player)).History;
            if (history is not null && Find([.. history.Games.Select(g => GgsMatchResult.From(g, player))], tournament, pairing) is { } found)
            {
                return await LoadAsync(found);
            }
        }

        return GgsReplay.Fail("The match is not among the players' latest matches on GGS.");
    }

    /// <summary>
    /// The match of a pairing: the same players, type and result. If the two have met several times with the same result, the
    /// matches are taken in the order of the rounds, from the latest back.
    /// </summary>
    internal static GgsMatchResult? Find(IReadOnlyList<GgsMatchResult> matches, GgsTournament tournament, GgsPairing pairing)
    {
        int later = tournament.Pairings.Count(p => p.Round > pairing.Round && p.State == GgsPairingState.Finished
            && p.Includes(pairing.First) && p.Includes(pairing.Second) && Same(p.ResultFor(pairing.First), pairing.Result));
        string? type = Plain(tournament.Type);
        return matches
            .Where(m => (m.Login == pairing.First ? m.Opponent == pairing.Second && Same(m.Result, pairing.Result)
                    : m.Login == pairing.Second && m.Opponent == pairing.First && Same(-m.Result, pairing.Result))
                && (type is null || Plain(m.Type) == type))
            .OrderByDescending(m => m.Time).ElementAtOrDefault(later);

        // Both are rounded differently.
        static bool Same(double? a, double? b) => a is { } x && b is { } y && Math.Abs(x - y) < 0.06;

        // Without the komi of the match.
        static string? Plain(string type)
        {
            int end = type.AsSpan().IndexOfAny('+', '-', ':');
            return GgsMatchType.TryParse(end < 0 ? type : type[..end], out GgsMatchType parsed) ? parsed.ToString() : null;
        }
    }

    /// <summary>The same match among Stello's results, which know its files; otherwise the match itself.</summary>
    private GgsMatchResult Own(GgsMatchResult match)
    {
        string me = login();
        return match.ArchiveId is not { } id || match.Games.Count > 0 || (match.Login != me && match.Opponent != me)
            ? match
            : results.Results(me).FirstOrDefault(r => r.ArchiveId == id) ?? match;
    }
}
