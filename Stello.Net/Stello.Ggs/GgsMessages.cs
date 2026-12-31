using Stello.Engine;

namespace Stello.Ggs;

/// <summary>
/// A message from GGS: its first line and the continuation lines that followed it (sent with a leading <c>|</c>,
/// stored here without it). Messages from the Othello service start with <c>/os: </c>.
/// </summary>
public sealed record GgsMessage(string Header, IReadOnlyList<string> Lines)
{
    /// <summary>
    /// GGS sends an empty line before what it did not send as a reply: messages from services and from people. It is the
    /// only difference between <c>ant: hello</c> and a line of a <c>help</c> or <c>finger</c> text.
    /// </summary>
    public bool AfterEmptyLine { get; init; }

    public bool IsFromOthelloService => Header.StartsWith("/os:", StringComparison.Ordinal);

    public IEnumerable<string> AllLines => Lines.Prepend(Header);

    /// <summary>The message as GGS sent it: the header, then each continuation line with its <c>|</c>.</summary>
    public override string ToString() => Lines.Count == 0 ? Header : string.Join('\n', AllLines.Select((l, i) => i == 0 ? l : "|" + l));
}

/// <summary>A player as GGS shows them: login and rating.</summary>
public sealed record GgsPlayer(string Name, double Rating);

/// <summary><c>/os: + match .9 2544 lynx 2505 kitty s8r20 R</c> and <c>/os: - match … +30.00</c>.</summary>
/// <param name="Rated">R (rated) or T (tournament) rather than U (unrated).</param>
/// <param name="Result">The match result for the first player (end message only).</param>
public sealed record GgsMatchMessage(bool Started, string Id, GgsPlayer First, GgsPlayer Second, GgsMatchType Type, bool Rated, double? Result)
{
    /// <summary>Part of a tournament: it can't be adjourned.</summary>
    public bool IsTournament { get; init; }

    /// <summary>The number of a rated game in the server's archive or among its adjourned games, e.g. <c>.123456</c> (end message only).</summary>
    public string? ArchiveId { get; init; }

    /// <summary>The player who adjourned the match, or whose connection was lost (end message only).</summary>
    public string? LeftBy { get; init; }

    public GgsPlayer Opponent(string login) => First.Name == login ? Second : First;

    public bool Includes(string login) => First.Name == login || Second.Name == login;
}

/// <summary><c>/os: +  .32 1720.0 stlcap1  02:00//02:00       s8 U 1720.0 stlcap2 [clock]</c> (or <c>-</c> when withdrawn).</summary>
/// <param name="Opponent">The challenged player, or null for a global request (<c>*</c>).</param>
/// <param name="OpponentClock">The challenged player's clock (the same as the challenger's unless given).</param>
/// <param name="Kind">R (rated), T (tournament), U (unrated) or S (continue a stored game).</param>
public sealed record GgsRequestMessage(
    bool Added,
    string Id,
    GgsPlayer Challenger,
    GgsClock ChallengerClock,
    GgsMatchType Type,
    char Kind,
    GgsPlayer? Opponent,
    GgsClock OpponentClock)
{
    public bool Rated => Kind is 'R' or 'T';

    public bool IsStored => Kind == 'S';
}

/// <summary>One side of a game in a join/update message.</summary>
/// <param name="Color">Black, White, or null before the colours of a komi game are set.</param>
public sealed record GgsSide(GgsPlayer Player, Player? Color, GgsClock Clock);

/// <summary>A move in a game record: the square or a pass, with the eval and time the player sent.</summary>
public sealed record GgsMove(Move Move, double? Eval, double? Seconds)
{
    /// <summary>Parses <c>D3</c>, <c>d3/-2.00</c>, <c>pass</c>, <c>PA</c>, <c>E6/1.5/3.20</c>.</summary>
    public static bool TryParse(string text, out GgsMove move)
    {
        move = null!;
        string[] parts = text.Trim().Split('/');
        Move m;
        if (parts[0].ToLowerInvariant() is "pa" or "pass" or "ps")
        {
            m = Move.Pass;
        }
        else if (Square.TryParse(parts[0], out Square? square))
        {
            m = new Move(square.Value);
        }
        else
        {
            return false;
        }

        double? eval = parts.Length > 1 && GgsParser.TryParseDouble(parts[1], out double e) ? e : null;
        double? seconds = parts.Length > 2 && GgsParser.TryParseDouble(parts[2], out double s) ? s : null;
        move = new GgsMove(m, eval, seconds);
        return true;
    }
}

/// <summary>
/// <c>/os: join|update &lt;game&gt; &lt;type&gt; K&lt;komi|?&gt;</c> with the position, sides and clocks. A join carries the
/// whole game (start position and moves); an update only the last move and the new position. Synchro games have the
/// ids <c>.N.0</c> and <c>.N.1</c>.
/// </summary>
/// <param name="Komi">The komi, or null while it is not set (the server writes <c>K?</c> in every non-komi game too).</param>
/// <param name="Sides">Both sides with their running clocks, in the order the server lists them (Black first once colours are set).</param>
/// <param name="StartBoard">The start position (join only; the current one when no move has been played).</param>
/// <param name="StartSides">The sides with the clock settings, from a join after moves (null otherwise).</param>
/// <param name="Moves">All moves (join) or the last move (update).</param>
/// <param name="MoveNumber">The number of moves played.</param>
public sealed record GgsBoardMessage(
    bool IsJoin,
    string GameId,
    GgsMatchType Type,
    double? Komi,
    IReadOnlyList<GgsSide> Sides,
    Board Board,
    Player ToMove,
    Board? StartBoard,
    Player? StartToMove,
    IReadOnlyList<GgsSide>? StartSides,
    IReadOnlyList<GgsMove> Moves,
    int MoveNumber)
{
    /// <summary>The match id: <c>.31</c> for the games <c>.31.0</c> and <c>.31.1</c>.</summary>
    public string MatchId => GgsParser.MatchIdOf(GameId);

    public GgsSide? SideOf(string login) => Sides.FirstOrDefault(s => s.Player.Name == login);

    public GgsSide? SideWithColor(Player color) => Sides.FirstOrDefault(s => s.Color == color);
}

/// <summary><c>/os: end .31.0 ( stlcap1 vs. stlcap2 ) -2.00</c>: one game of a match ended; result for the first player.</summary>
public sealed record GgsGameEndMessage(string GameId, string FirstName, string SecondName, double Result);

/// <summary><c>/os: timeout .21 stlcap1 (*)</c> or <c>fatal-timeout</c>.</summary>
public sealed record GgsTimeoutMessage(string GameId, string Login, bool Fatal);

/// <summary>An adjourned game: <c>.123456   24 Dec 2026 14:03:10 ant      stello   s8:l</c>.</summary>
/// <param name="Time">When it was adjourned (UTC).</param>
public sealed record GgsStoredGame(string Id, DateTime? Time, string First, string Second, string Type)
{
    public string Opponent(string login) => First == login ? Second : First;
}

/// <summary><c>/os: stored 2 stello</c>: a player's adjourned games.</summary>
public sealed record GgsStoredMessage(string Login, IReadOnlyList<GgsStoredGame> Games);

/// <summary>A rated match: <c>.93715   22 Dec 2026 06:15:14 2474 Forest   2360 piglet     +5.0 s8r16</c>.</summary>
/// <param name="Time">When it ended (UTC).</param>
/// <param name="First">The players with their ratings before the match.</param>
/// <param name="Result">The result for the first player; for a synchro match the average.</param>
public sealed record GgsHistoryGame(string Id, DateTime Time, GgsPlayer First, GgsPlayer Second, double Result, string Type);

/// <summary><c>/os: history 32 ant</c>: a player's latest rated matches, at most 32, not strictly by date.</summary>
public sealed record GgsHistoryMessage(string Login, IReadOnlyList<GgsHistoryGame> Games);

/// <summary><c>/os: rating_update .9</c>: both players' ratings before and after a rated match, sent just before its end.</summary>
public sealed record GgsRatingUpdateMessage(string MatchId, IReadOnlyDictionary<string, (GgsRating Before, GgsRating After)> Players);

/// <summary><c>/os: finger ant+</c>: the parts of a player's Othello settings Stello uses.</summary>
/// <param name="Stored">The player's stored games (with anyone), or null when not shown.</param>
/// <param name="Decline">The decline formula: requests that match it are refused by the server. Empty when not set.</param>
public sealed record GgsFingerMessage(string Login, int? Stored, string Decline)
{
    /// <summary>The player's <c>rated</c> setting; true when not shown.</summary>
    public bool Rated { get; init; } = true;

    /// <summary>Everything the reply says.</summary>
    public IReadOnlyList<string> Lines { get; init; } = [];

    /// <summary>The player's ratings by type key; types without rated games are missing.</summary>
    public IReadOnlyDictionary<string, GgsRating> Ratings { get; init; } = new Dictionary<string, GgsRating>();
}

/// <summary>A Glicko rating: the estimate and its deviation (with the inactive time already added).</summary>
public sealed record GgsRating(double Rating, double Deviation)
{
    /// <summary>What the server gives a player without rated games.</summary>
    public static readonly GgsRating New = new(1720, 350);
}

/// <summary>A line of <c>tell /os who 8 a</c>.</summary>
/// <param name="State"><c>+</c> takes requests, <c>-</c> does not (closed or busy), <c>x</c> has disconnected.</param>
public sealed record GgsWhoEntry(string Login, char State, GgsRating Rating, IReadOnlyList<string> Matches);

/// <summary><c>/os: who</c>: everyone in the Othello service, the server's own services (<c>/ams</c>) included.</summary>
public sealed record GgsWhoMessage(IReadOnlyList<GgsWhoEntry> Players);

/// <summary>A line of <c>tell /os top 8 40</c>.</summary>
public sealed record GgsTopEntry(string Login, GgsRating Rating);

/// <summary><c>/os: top</c>: the best players by rating, offline ones included (at most 64).</summary>
public sealed record GgsTopMessage(IReadOnlyList<GgsTopEntry> Players);

/// <summary><c>finger ERR not found: a b</c>, from the Othello service or from GGS itself: these logins don't exist.</summary>
public sealed record GgsNotFoundMessage(IReadOnlyList<string> Logins, bool FromOthelloService);

/// <summary>
/// <c>ant: hello</c> (to Stello) or <c>.chat ant: hello</c> (in a channel), after an empty line; more lines follow after
/// <c>|</c>.
/// </summary>
/// <param name="Channel">The channel with its dot, or null for a private message.</param>
public sealed record GgsChatMessage(string? Channel, string From, string Text);

/// <summary>A <c>tell</c> did not arrive: the player is not on GGS or ignores Stello, or Stello is not in the channel.</summary>
public sealed record GgsUndeliveredMessage(string Target);

/// <summary><c>/os: ERR …</c> or <c>: ERR …</c>.</summary>
public sealed record GgsErrorMessage(string Text);

/// <summary>
/// An archived match (<c>tell /os look .93715</c>) as GGF, both games of a synchro match. It doesn't say which match it is.
/// </summary>
public sealed record GgsLookMessage(string Text);

/// <summary>Central's prompts and status lines that need no parsing beyond recognising them.</summary>
public enum GgsPrompt
{
    Login,
    Password,
    Ready,
    Alert,
    /// <summary><c>: + /os 1</c>: the Othello service is connected.</summary>
    OthelloOn,
    /// <summary><c>: - /os 1</c>.</summary>
    OthelloOff,
}
