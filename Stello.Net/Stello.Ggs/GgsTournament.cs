using System.Globalization;
using System.Text.RegularExpressions;

namespace Stello.Ggs;

public enum GgsTournamentState
{
    /// <summary>It has not started; players can join.</summary>
    Announced,

    /// <summary>A round is being played.</summary>
    Running,

    /// <summary>Between two rounds.</summary>
    Break,

    Over,

    Cancelled,

    /// <summary>The director program was restarted, and the tournament waits for its director to continue it.</summary>
    Interrupted,
}

/// <summary>A line of a tournament's ranking.</summary>
/// <param name="Points">1 for a win or a bye, ½ for a draw.</param>
/// <param name="Wins">Byes included.</param>
/// <param name="AverageDiscs">The result per round in discs.</param>
/// <param name="TieBreak">Decides between equal points: how strong the opponents were and how clear the wins.</param>
public sealed record GgsRanking(string Login, double Points, int Wins, int Draws, int Losses, double AverageDiscs, double TieBreak);

public enum GgsPairingState
{
    Unstarted,
    Playing,
    Finished,

    /// <summary>The first player has no opponent in this round and gets a point.</summary>
    Bye,
}

/// <summary>A match in a tournament's schedule.</summary>
/// <param name="First">Black (in the first game of a synchro match).</param>
/// <param name="Second">Empty for a bye.</param>
/// <param name="Result">In discs for the first player, the average of a synchro match; null while there is none.</param>
public sealed record GgsPairing(int Round, int Number, string First, string Second, GgsPairingState State, double? Result)
{
    public bool Includes(string login) => First == login || Second == login;

    /// <summary>The result from the side of <paramref name="login"/>.</summary>
    public double? ResultFor(string login) => First == login ? Result : -Result;
}

/// <summary>A tournament of the director program <c>/td</c>.</summary>
public sealed record GgsTournament(int Id)
{
    public GgsTournamentState State { get; init; }

    /// <summary>The player who created it and decides about it.</summary>
    public string Director { get; init; } = "";

    /// <summary>The game service, <c>/os</c> for Othello.</summary>
    public string Service { get; init; } = "";

    /// <summary>The game type as the director wrote it, e.g. <c>s8r14</c>.</summary>
    public string Type { get; init; } = "";

    public string Clock { get; init; } = "";

    /// <summary>Swiss pairs players with similar points round by round; round robin lets everyone meet everyone. Null when not known.</summary>
    public bool? IsSwiss { get; init; }

    /// <summary>
    /// The number of rounds. A round robin is announced with how often everyone meets everyone; when it starts, the
    /// server changes that to the real number of rounds.
    /// </summary>
    public int Rounds { get; init; }

    public int RoundsPlayed { get; init; }

    /// <summary>Who takes part, without a bye; empty until the details have arrived.</summary>
    public IReadOnlyList<string> Players { get; init; } = [];

    /// <summary>The number of players as the list gives it, used while <see cref="Players"/> is empty.</summary>
    public int ListedPlayers { get; init; }

    public int PlayerCount => Players.Count > 0 ? Players.Count : ListedPlayers;

    /// <summary>False when the director has closed it for new players; null when not known.</summary>
    public bool? IsOpen { get; init; }

    /// <summary>When the tournament or its next round starts (UTC).</summary>
    public DateTime? NextStart { get; init; }

    /// <summary>Since when the director lets no new round start (UTC).</summary>
    public DateTime? StoppedSince { get; init; }

    public string? Winner { get; init; }

    public IReadOnlyList<GgsRanking> Ranking { get; init; } = [];

    /// <summary>The schedule. A Swiss tournament has only the rounds that have started.</summary>
    public IReadOnlyList<GgsPairing> Pairings { get; init; } = [];

    /// <summary>The details (<c>finger</c>) have arrived.</summary>
    public bool HasDetails { get; init; }

    public bool HasStarted => State is GgsTournamentState.Running or GgsTournamentState.Break or GgsTournamentState.Over
        || (State == GgsTournamentState.Interrupted && RoundsPlayed > 0);

    /// <summary>It is announced or goes on.</summary>
    public bool IsLive => State is GgsTournamentState.Announced or GgsTournamentState.Running or GgsTournamentState.Break;

    /// <summary>The round that is played, or the next one; the last one when it is over.</summary>
    public int CurrentRound => Math.Clamp(RoundsPlayed + 1, 1, Math.Max(1, Rounds));

    public bool Includes(string login) => Players.Contains(login);

    /// <summary>The schedule doesn't have all results of the rounds that have ended.</summary>
    internal bool MissesResults =>
        Enumerable.Range(1, RoundsPlayed).Except(Pairings.Where(p => p.State is GgsPairingState.Finished or GgsPairingState.Bye).Select(p => p.Round)).Any()
        || Pairings.Any(p => p.Round <= RoundsPlayed && (p.State is GgsPairingState.Playing or GgsPairingState.Unstarted));
}

/// <summary>
/// A message from <c>/td</c>: an answer or news for one player (<c>/td: …</c>), or news in a channel
/// (<c>.tourney /td: …</c>, <c>.chat /td: …</c>).
/// </summary>
/// <param name="Channel">Null for a message to Stello alone.</param>
/// <param name="Text">The first line that says something, without the sender.</param>
/// <param name="Lines">The lines after it.</param>
public sealed record GgsDirectorMessage(string? Channel, string Text, IReadOnlyList<string> Lines);

/// <summary>What a message from the director was about.</summary>
/// <param name="Command">The command it answers (<c>tourneys</c>, <c>join</c>…), or null for news.</param>
/// <param name="Id">The tournament, if it names one.</param>
/// <param name="Error">Why the director refused the command.</param>
public sealed record GgsDirectorNews(string? Command, int? Id, string? Error)
{
    /// <summary>The round that has just started.</summary>
    public int? Started { get; init; }

    /// <summary>The round that has just ended.</summary>
    public int? Ended { get; init; }

    public bool IsOver { get; init; }
}

/// <summary>
/// The tournaments of the director program <c>/td</c>, kept up to date by its messages. The texts are those of the GGS
/// source (Service/TD), seen from skatgame.net and from a server of our own.
/// </summary>
public sealed partial class GgsTournamentList
{
    /// <summary>The director program's login.</summary>
    public const string Director = "/td";

    /// <summary>Where it tells about joins, rounds and results.</summary>
    public const string Channel = ".tourney";

    private const string OthelloService = "/os";

    private readonly SortedDictionary<int, GgsTournament> _tournaments = [];

    /// <summary>The newest first.</summary>
    public IReadOnlyList<GgsTournament> Tournaments => [.. _tournaments.Values.Reverse()];

    public GgsTournament? Find(int id) => _tournaments.GetValueOrDefault(id);

    public void Clear() => _tournaments.Clear();

    /// <summary>The director program is not there: nothing it runs goes on.</summary>
    public void Interrupt()
    {
        foreach (GgsTournament t in _tournaments.Values.Where(t => t.IsLive).ToList())
        {
            _tournaments[t.Id] = t with { State = GgsTournamentState.Interrupted, NextStart = null };
        }
    }

    /// <summary>Updates the list; returns what the message was about, or null if it says nothing about tournaments.</summary>
    public GgsDirectorNews? Apply(GgsDirectorMessage message, DateTime now)
    {
        string text = message.Text;
        if (message.Channel is null && ErrorRegex().Match(text) is { Success: true } error)
        {
            return new GgsDirectorNews(error.Groups[1].Value, null, error.Groups[2].Value);
        }

        Match answer = AnswerRegex().Match(text);
        if (message.Channel is null && answer.Success)
        {
            string command = answer.Groups[1].Value, rest = answer.Groups[2].Value;
            switch (command)
            {
                case "tourneys":
                    ApplyList(message.Lines, now);
                    return new GgsDirectorNews(command, null, null);

                case "finger":
                    return int.TryParse(rest, NumberStyles.None, CultureInfo.InvariantCulture, out int fingered)
                        ? Update(fingered, t => ApplyDetails(t, message.Lines, now), new GgsDirectorNews(command, fingered, null))
                        : null;

                case "rankings" when IdIn(rest) is int ranked:
                    return Update(ranked, t => t with { Ranking = [.. message.Lines.Select(ParseRanking).OfType<GgsRanking>()] }, new GgsDirectorNews(command, ranked, null));

                case "st" when IdIn(rest) is int scheduled:
                    return Update(scheduled, t => t with { Pairings = ParsePairings(message.Lines) }, new GgsDirectorNews(command, scheduled, null));

                case "sr" when IdIn(rest) is int partly:
                    return Update(partly, t => Merge(t, ParsePairings(message.Lines)), new GgsDirectorNews(command, partly, null));

                case "sp":
                case "help":
                case "rules":
                    return new GgsDirectorNews(command, null, null);
            }
        }

        return ApplyNews(text, message.Lines, now);
    }

    private GgsDirectorNews? ApplyNews(string text, IReadOnlyList<string> lines, DateTime now)
    {
        if (IdIn(text) is not int id)
        {
            return null;
        }

        var news = new GgsDirectorNews(null, id, null);
        Match m;
        if ((m = JoinRegex().Match(text)).Success)
        {
            string player = m.Groups[1].Value;
            return Update(id, t => t.Includes(player) ? t : t with { Players = [.. t.Players, player], ListedPlayers = t.ListedPlayers + 1 }, news with { Command = "join" });
        }

        if ((m = WithdrawRegex().Match(text)).Success)
        {
            string player = m.Groups[1].Value;
            return Update(
                id,
                t => t with { Players = [.. t.Players.Where(p => p != player)], ListedPlayers = t.Includes(player) ? t.ListedPlayers - 1 : t.ListedPlayers },
                news with { Command = "withdraw" });
        }

        if ((m = StartingInRegex().Match(text)).Success)
        {
            // "tournament 31 starting in 5 minutes" and "(8x8 SynchroRand Reversi clock: 3:00//0:20, 8 rounds rrobin)"
            DateTime start = now.AddMinutes(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
            Match rules = lines.Select(l => RulesRegex().Match(l)).FirstOrDefault(r => r.Success) ?? Match.Empty;
            return Update(
                id,
                t => new GgsTournament(id)
                {
                    NextStart = start,
                    IsOpen = true,
                    Clock = rules.Groups[1].Value,
                    Rounds = rules.Success ? int.Parse(rules.Groups[2].Value, CultureInfo.InvariantCulture) : 0,
                    IsSwiss = rules.Success ? rules.Groups[3].Value == "swiss" : null,
                },
                news with { Command = "new" });
        }

        if ((m = StartsInRegex().Match(text)).Success)
        {
            bool first = !m.Groups[1].Success;
            return Update(
                id,
                t => t with
                {
                    State = first ? GgsTournamentState.Announced : GgsTournamentState.Break,
                    RoundsPlayed = first ? 0 : Number(m.Groups[1]) - 1,
                    NextStart = now + ParseTime(m.Groups[2].Value),
                },
                news);
        }

        if ((m = RoundRegex().Match(text)).Success)
        {
            int round = Number(m.Groups[2]);
            if (m.Groups[1].Value == "starting")
            {
                return Update(
                    id,
                    t => t with
                    {
                        State = GgsTournamentState.Running,
                        RoundsPlayed = round - 1,
                        Rounds = Math.Max(t.Rounds, round),
                        NextStart = null,
                        StoppedSince = null,
                        Pairings = [.. t.Pairings.Select(p => p.Round == round && p.State == GgsPairingState.Unstarted ? p with { State = GgsPairingState.Playing } : p)],
                    },
                    news with { Started = round });
            }

            return Update(
                id,
                t => Merge(t, ParsePairings(lines)) with { State = GgsTournamentState.Break, RoundsPlayed = round, Rounds = Math.Max(t.Rounds, round), NextStart = null },
                news with { Ended = round });
        }

        if ((m = WinnerRegex().Match(text)).Success)
        {
            return Update(id, t => Over(t) with { Winner = m.Groups[1].Value }, news with { IsOver = true });
        }

        if ((m = StateRegex().Match(text)).Success)
        {
            switch (m.Groups[1].Value)
            {
                case "is over":
                    return Update(id, Over, news with { IsOver = true });
                case "is cancelled":
                    return _tournaments.ContainsKey(id) ? Update(id, t => t with { State = GgsTournamentState.Cancelled, NextStart = null }, news with { IsOver = true }) : news;
                case "is open":
                    return Update(id, t => t with { IsOpen = true }, news);
                case "is closed":
                    return Update(id, t => t with { IsOpen = false }, news);
                case "stopped":
                    return Update(id, t => t with { StoppedSince = t.StoppedSince ?? now }, news);
                case "unstopped":
                    return Update(id, t => t with { StoppedSince = null }, news);
            }
        }

        return news;
    }

    private static GgsTournament Over(GgsTournament t) =>
        t with { State = GgsTournamentState.Over, RoundsPlayed = Math.Max(t.Rounds, t.RoundsPlayed), NextStart = null, StoppedSince = null };

    private GgsDirectorNews Update(int id, Func<GgsTournament, GgsTournament> change, GgsDirectorNews news)
    {
        _tournaments[id] = change(_tournaments.GetValueOrDefault(id) ?? new GgsTournament(id));
        return news;
    }

    /// <summary>The whole list: what is missing in it is gone.</summary>
    private void ApplyList(IReadOnlyList<string> lines, DateTime now)
    {
        var listed = new HashSet<int>();
        foreach (Match m in lines.Select(l => ListRegex().Match(l)).Where(m => m.Success))
        {
            int id = Number(m.Groups[1]), played = Number(m.Groups[5]), rounds = Number(m.Groups[6]);
            string director = m.Groups[2].Value, service = m.Groups[3].Value, start = m.Groups[7].Value, clock = m.Groups[8].Value, type = m.Groups[9].Value;
            listed.Add(id);
            GgsTournament? old = _tournaments.GetValueOrDefault(id);
            // The server starts counting again when it loses its list: the same number is then another tournament.
            if (old is null
                || (old.Director.Length > 0 && (old.Director, old.Service, old.Clock, old.Type) != (director, service, clock, type))
                || old.RoundsPlayed > played + 1)
            {
                old = new GgsTournament(id);
            }

            GgsTournamentState state = start switch
            {
                "now" => GgsTournamentState.Running,
                "done" => GgsTournamentState.Over,
                "awaiting restore" => GgsTournamentState.Interrupted,
                _ => played == 0 ? GgsTournamentState.Announced : GgsTournamentState.Break,
            };
            _tournaments[id] = old with
            {
                Director = director,
                Service = service,
                Clock = clock,
                Type = type,
                ListedPlayers = Number(m.Groups[4]),
                RoundsPlayed = played,
                Rounds = rounds,
                State = state,
                NextStart = state is GgsTournamentState.Announced or GgsTournamentState.Break ? now + ParseTime(start) : null,
                Winner = m.Groups[10].Success ? m.Groups[10].Value : old.Winner,
            };
        }

        foreach (int id in _tournaments.Keys.Where(id => !listed.Contains(id)).ToList())
        {
            _tournaments.Remove(id);
        }
    }

    private static GgsTournament ApplyDetails(GgsTournament t, IReadOnlyList<string> lines, DateTime now)
    {
        t = t with { HasDetails = true };
        bool stopped = false;
        foreach (string line in lines)
        {
            Match m;
            if ((m = FieldRegex().Match(line)).Success)
            {
                string value = m.Groups[2].Value;
                string[] words = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                t = m.Groups[1].Value switch
                {
                    "joining" => t with { IsOpen = value == "open" },
                    "director" => t with { Director = value },
                    "service" => t with { Service = value },
                    "style" => t with { IsSwiss = value == "swiss" },
                    "clock" => t with { Clock = value },
                    "type" => t with { Type = value },
                    "rounds" when value.Split('/') is [var played, var all] && int.TryParse(played, out int p) && int.TryParse(all, out int r) => t with { RoundsPlayed = p, Rounds = r },
                    // The one in brackets was added to make the number even: ant, or "(bye)" for nobody.
                    "players" => t with { Players = [.. words.Skip(1).Where(w => w != "(bye)").Select(w => w.Trim('(', ')'))] },
                    _ => t,
                };
            }
            else if (line.Trim() == "stopped")
            {
                stopped = true;
            }
            else if (line.StartsWith("tournament has finished", StringComparison.Ordinal))
            {
                t = Over(t);
            }
            else if (line.StartsWith("round ", StringComparison.Ordinal) && t.State != GgsTournamentState.Interrupted)
            {
                t = line.Contains(" is being played", StringComparison.Ordinal)
                    ? t with { State = GgsTournamentState.Running, NextStart = null }
                    : (m = BeginsInRegex().Match(line)).Success
                        ? t with { State = t.RoundsPlayed == 0 ? GgsTournamentState.Announced : GgsTournamentState.Break, NextStart = now + ParseTime(m.Groups[1].Value) }
                        : t;
            }
        }

        return t with { StoppedSince = stopped ? t.StoppedSince ?? now : null };
    }

    private static GgsRanking? ParseRanking(string line) =>
        RankingRegex().Match(line) is { Success: true } m
            ? new GgsRanking(m.Groups[6].Value, Real(m.Groups[1]), Number(m.Groups[2]), Number(m.Groups[3]), Number(m.Groups[4]), Real(m.Groups[5]), Real(m.Groups[7]))
            : null;

    private static List<GgsPairing> ParsePairings(IReadOnlyList<string> lines)
    {
        var pairings = new List<GgsPairing>();
        foreach (string line in lines)
        {
            Match m;
            if ((m = ByeRegex().Match(line)).Success)
            {
                pairings.Add(new GgsPairing(Number(m.Groups[1]), Number(m.Groups[2]), m.Groups[3].Value, "", GgsPairingState.Bye, null));
            }
            else if ((m = PairingRegex().Match(line)).Success)
            {
                string result = m.Groups[5].Value;
                double? discs = double.TryParse(result, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : null;
                GgsPairingState state = discs is not null ? GgsPairingState.Finished : result == "?" ? GgsPairingState.Playing : GgsPairingState.Unstarted;
                pairings.Add(new GgsPairing(Number(m.Groups[1]), Number(m.Groups[2]), m.Groups[3].Value, m.Groups[4].Value, state, discs));
            }
        }

        return pairings;
    }

    private static GgsTournament Merge(GgsTournament t, List<GgsPairing> pairings)
    {
        var rounds = pairings.Select(p => p.Round).ToHashSet();
        return t with { Pairings = [.. t.Pairings.Where(p => !rounds.Contains(p.Round)).Concat(pairings).OrderBy(p => p.Round).ThenBy(p => p.Number)] };
    }

    /// <summary>The tournament a message asks Stello to join: the command itself, as directors send it to players.</summary>
    internal static int? ParseInvitation(string text) =>
        InvitationRegex().Match(text) is { Success: true } m && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int id) ? id : null;

    /// <summary>
    /// Why Stello can't join a tournament, as a sentence; null when it can try. Says nothing about whether Stello wants to:
    /// that is <see cref="GgsAcceptPolicy.CheckTournament"/>.
    /// </summary>
    public static string? CheckJoin(GgsTournament t, bool isRegistered)
    {
        if (t.State is GgsTournamentState.Over or GgsTournamentState.Cancelled)
        {
            return "The tournament is over.";
        }

        if (t.State == GgsTournamentState.Interrupted)
        {
            return "The tournament waits for its director to continue it.";
        }

        if (t.HasStarted && t.IsSwiss != true)
        {
            return "The tournament has started; nobody can join it now.";
        }

        if (t.IsOpen == false)
        {
            return "The director has closed the tournament for new players.";
        }

        if (t.Service.Length > 0 && t.Service != OthelloService)
        {
            return "This is not an Othello tournament.";
        }

        if (GgsMatchType.TryParse(t.Type, out GgsMatchType type) && GgsAcceptPolicy.CheckType(type) is not null)
        {
            return type.Anti ? "Stello can't play anti games." : "Stello only plays on an 8×8 board.";
        }

        return isRegistered ? null : "Tournament games are rated, so only a registered login can join. A GGS admin registers logins (type: group _admin in the console).";
    }

    /// <summary>The director's refusal in plain words.</summary>
    internal static string Explain(string error) => error switch
    {
        "you need to be registered" => "Only a registered login can join a tournament.",
        "can't issue command after tournament starts" => "The tournament has started; nobody can join or leave it now.",
        "tournament is closed" => "The director has closed the tournament for new players.",
        "player has been banned" => "The director does not let this login take part.",
        "tournament id does not exist" or "no tournaments have been scheduled" => "The tournament no longer exists.",
        "the tournament is over" => "The tournament is over.",
        "player is not in the tournament" => "Stello is not in this tournament.",
        "restore this tournament first" => "The tournament waits for its director to continue it.",
        _ => $"The tournament director says: {error}.",
    };

    private static int? IdIn(string text) => TournamentRegex().Match(text) is { Success: true } m ? Number(m.Groups[1]) : null;

    private static int Number(Group group) => int.TryParse(group.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : 0;

    private static double Real(Group group) => double.TryParse(group.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : 0;

    // Minutes and seconds, "104:05".
    private static TimeSpan ParseTime(string text) =>
        text.Trim().Split(':') is [var m, var s] && int.TryParse(m, out int minutes) && int.TryParse(s, out int seconds) ? new TimeSpan(0, minutes, seconds) : TimeSpan.Zero;

    [GeneratedRegex(@"\btournament (\d{1,9})\b")]
    private static partial Regex TournamentRegex();

    // ERR 5: join: you need to be registered
    [GeneratedRegex(@"^ERR \d+: (\S+): (.*)$")]
    private static partial Regex ErrorRegex();

    [GeneratedRegex(@"^(\w+): ?(.*)$")]
    private static partial Regex AnswerRegex();

    [GeneratedRegex(@"^(?:join: )?(\S+) joins tournament ")]
    private static partial Regex JoinRegex();

    [GeneratedRegex(@"^(?:withdraw: |ban: )?(\S+) withdrawn from tournament ")]
    private static partial Regex WithdrawRegex();

    [GeneratedRegex(@"^tournament \d+ starting in (\d{1,4}) minutes")]
    private static partial Regex StartingInRegex();

    // (8x8 SynchroRand Reversi clock: 3:00//0:20, 8 rounds rrobin)
    [GeneratedRegex(@"clock: ([^,\s]+), (\d{1,6}) rounds (rrobin|swiss)\)")]
    private static partial Regex RulesRegex();

    // tournament 31 starts in  1:00       tournament 31 round 2 starts in  1:00
    [GeneratedRegex(@"^tournament \d+ (?:round (\d+) )?starts in\s+(\d+:\d\d)")]
    private static partial Regex StartsInRegex();

    [GeneratedRegex(@"^(starting|ending) round (\d+) of tournament ")]
    private static partial Regex RoundRegex();

    [GeneratedRegex(@"^Congratulations to (\S+), winner of tournament ")]
    private static partial Regex WinnerRegex();

    [GeneratedRegex(@"^tournament \d+ (is over|is cancelled|is open|is closed|stopped|unstopped)")]
    private static partial Regex StateRegex();

    //    31  HCondor   /os  14   4/104  now         3:00//0:20      s8r14   Winner: heron
    [GeneratedRegex(@"^\s*(\d+)\s+(\S+)\s+(\S+)\s+(\d+)\s+(\d+)/\s*(\d+)\s+(awaiting restore|now|done|\d+:\d\d)\s+(\S+)\s+(\S+)(?:\s+Winner:\s*(\S+))?")]
    private static partial Regex ListRegex();

    [GeneratedRegex(@"^(\w+)\s*: ?(.*?)\s*$")]
    private static partial Regex FieldRegex();

    [GeneratedRegex(@"^round \d+ begins in\s+(\d+:\d\d)")]
    private static partial Regex BeginsInRegex();

    // 69.0 (35 68  1) {   4.11 } virtuost [0.5098]
    [GeneratedRegex(@"^\s*([\d.]+)\s*\(\s*(\d+)\s+(\d+)\s+(\d+)\)\s*\{\s*(-?[\d.]+)\s*\}\s*(\S+)\s*\[(\S+)\]")]
    private static partial Regex RankingRegex();

    // "  1.1   stello2    alpha       ?", with "unstarted", "?" or "+2.0" at the end
    [GeneratedRegex(@"^\s*(\d+)\.(\d+)\s+(\S+)\s+(\S+)\s+(\S+)\s*$")]
    private static partial Regex PairingRegex();

    [GeneratedRegex(@"^\s*(\d+)\.(\d+)\s+(\S+)\s+(?:rests|bye)\s*$")]
    private static partial Regex ByeRegex();

    [GeneratedRegex(@"^\s*t(?:ell)?\s+/td\s+j(?:oin)?\s+(\d{1,9})\s*$")]
    private static partial Regex InvitationRegex();
}
