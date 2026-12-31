using System.Globalization;
using System.Text.RegularExpressions;
using Stello.Engine;

namespace Stello.Ggs;

/// <summary>
/// Parses GGS messages (verbose mode, <c>tell /os client -</c>). The formats follow the GGS server source (GameLib
/// Game.C, Match.C, VC_Request.C, Othello Board::write) and sessions captured from skatgame.net.
/// </summary>
public static partial class GgsParser
{
    // The end of a finger reply that names logins GGS doesn't know: "finger ERR not found: a b".
    private const string NotFound = "ERR not found:";

    /// <summary>Returns the parsed message: one of the Ggs*Message records or a <see cref="GgsPrompt"/>; null if unknown.</summary>
    public static object? Parse(GgsMessage message)
    {
        string header = message.Header;
        if (header.StartsWith(": Enter login", StringComparison.Ordinal))
        {
            return GgsPrompt.Login;
        }

        if (header.StartsWith(": Enter your password", StringComparison.Ordinal))
        {
            return GgsPrompt.Password;
        }

        switch (header)
        {
            case "READY":
                return GgsPrompt.Ready;
            case "ALERT":
                return GgsPrompt.Alert;
            case ": + /os 1":
                return GgsPrompt.OthelloOn;
            case ": - /os 1":
                return GgsPrompt.OthelloOff;
        }

        if (header.StartsWith(": finger " + NotFound, StringComparison.Ordinal))
        {
            return new GgsNotFoundMessage(Words(header[(": finger " + NotFound).Length..]), FromOthelloService: false);
        }

        if (header.StartsWith(": ERR", StringComparison.Ordinal))
        {
            if (UndeliveredRegex().Match(header) is { Success: true } undelivered)
            {
                return new GgsUndeliveredMessage(undelivered.Groups[1].Value);
            }

            return new GgsErrorMessage(header[2..].Trim());
        }

        if (!message.IsFromOthelloService)
        {
            if (message.AfterEmptyLine && DirectorRegex().Match(header) is { Success: true } director)
            {
                // An announcement has an empty first line, and dashes around it.
                string[] lines = [.. message.Lines.Prepend(director.Groups[2].Value).SkipWhile(l => l.Trim(' ', '-').Length == 0 || l.StartsWith("---", StringComparison.Ordinal))];
                return new GgsDirectorMessage(director.Groups[1].Success ? director.Groups[1].Value : null, lines.FirstOrDefault("").Trim(), [.. lines.Skip(1)]);
            }

            return message.AfterEmptyLine && ChatRegex().Match(header) is { Success: true } chat
                ? new GgsChatMessage(
                    chat.Groups[1].Success ? chat.Groups[1].Value : null,
                    chat.Groups[2].Success ? chat.Groups[2].Value : chat.Groups[3].Value,
                    string.Join('\n', message.Lines.Prepend(chat.Groups[4].Value)))
                : null;
        }

        string body = header[4..].Trim();
        if (body.StartsWith("ERR", StringComparison.Ordinal))
        {
            return new GgsErrorMessage(body);
        }

        if (body.StartsWith("join ", StringComparison.Ordinal) || body.StartsWith("update ", StringComparison.Ordinal))
        {
            return TryParseBoard(message, out GgsBoardMessage? board) ? board : null;
        }

        if (body.StartsWith("+ match ", StringComparison.Ordinal) || body.StartsWith("- match ", StringComparison.Ordinal))
        {
            return ParseMatch(body);
        }

        if (body.StartsWith("+ ", StringComparison.Ordinal) || body.StartsWith("- ", StringComparison.Ordinal))
        {
            return ParseRequest(body);
        }

        if (body.StartsWith("end ", StringComparison.Ordinal))
        {
            Match m = EndRegex().Match(body);
            return m.Success && TryParseDouble(m.Groups[4].Value, out double result)
                ? new GgsGameEndMessage(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, result)
                : null;
        }

        if (body.StartsWith("who ", StringComparison.Ordinal))
        {
            return new GgsWhoMessage([.. message.Lines
                .Select(l => WhoRegex().Match(l))
                .Where(m => m.Success)
                .Select(m => new GgsWhoEntry(m.Groups[1].Value, m.Groups[2].Value[0], Rating(m.Groups[3], m.Groups[4]), Words(m.Groups[5].Value)))]);
        }

        if (body.StartsWith("top ", StringComparison.Ordinal))
        {
            return new GgsTopMessage([.. message.Lines
                .Select(l => TopRegex().Match(l))
                .Where(m => m.Success)
                .Select(m => new GgsTopEntry(m.Groups[1].Value, Rating(m.Groups[2], m.Groups[3])))]);
        }

        if (body.StartsWith("stored ", StringComparison.Ordinal))
        {
            return Words(body) is [_, _, var login]
                ? new GgsStoredMessage(login, [.. message.Lines
                    .Select(l => StoredRegex().Match(l))
                    .Where(m => m.Success)
                    .Select(m => new GgsStoredGame(m.Groups[1].Value, ParseDate(m.Groups[2].Value), m.Groups[3].Value, m.Groups[4].Value, m.Groups[5].Value))])
                : null;
        }

        if (body.StartsWith("history ", StringComparison.Ordinal))
        {
            return Words(body) is [_, _, var login]
                ? new GgsHistoryMessage(login, [.. message.Lines.Select(l => HistoryRegex().Match(l)).Where(m => m.Success).Select(ParseHistory).OfType<GgsHistoryGame>()])
                : null;
        }

        if (body == "look")
        {
            return new GgsLookMessage(string.Join('\n', message.Lines));
        }

        if (body.StartsWith("rating_update ", StringComparison.Ordinal))
        {
            return new GgsRatingUpdateMessage(Words(body)[1], message.Lines
                .Select(l => RatingUpdateRegex().Match(l))
                .Where(m => m.Success)
                .GroupBy(m => m.Groups[1].Value)
                .ToDictionary(g => g.Key, g => (Rating(g.First().Groups[2], g.First().Groups[3]), Rating(g.First().Groups[4], g.First().Groups[5]))));
        }

        if (body.StartsWith("dform ERR", StringComparison.Ordinal))
        {
            return new GgsErrorMessage(body);
        }

        if (body.StartsWith("finger " + NotFound, StringComparison.Ordinal))
        {
            return new GgsNotFoundMessage(Words(body[("finger " + NotFound).Length..]), FromOthelloService: true);
        }

        if (body.StartsWith("finger ", StringComparison.Ordinal))
        {
            return ParseFinger(message);
        }

        if (body.StartsWith("timeout ", StringComparison.Ordinal) || body.StartsWith("fatal-timeout ", StringComparison.Ordinal))
        {
            string[] words = Words(body);
            return words.Length >= 3 ? new GgsTimeoutMessage(words[1], words[2], words[0] == "fatal-timeout") : null;
        }

        return null;
    }

    /// <summary>The match id of a game id: <c>.31.0</c> → <c>.31</c>; <c>.26</c> → <c>.26</c>.</summary>
    public static string MatchIdOf(string gameId)
    {
        int second = gameId.IndexOf('.', 1);
        return second > 0 ? gameId[..second] : gameId;
    }

    internal static bool TryParseDouble(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    private static string[] Words(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    // |login  : ant+      |stored (-) : 0      |decline: !saved & (size!=8 | anti) | !rated
    private static GgsFingerMessage? ParseFinger(GgsMessage message)
    {
        string? Field(string name) => message.Lines
            .Where(l => l.StartsWith(name, StringComparison.Ordinal) && l.Contains(':'))
            .Select(l => l[(l.IndexOf(':') + 1)..].Trim())
            .FirstOrDefault();

        return Field("login") is { Length: > 0 } login && Field("decline") is { } decline
            ? new GgsFingerMessage(login, int.TryParse(Field("stored"), NumberStyles.None, CultureInfo.InvariantCulture, out int stored) ? stored : null, decline)
            {
                Rated = Field("rated") != "-",
                Lines = message.Lines,
                Ratings = message.Lines
                    .Select(l => RatingRegex().Match(l))
                    .Where(m => m.Success)
                    .GroupBy(m => m.Groups[1].Value)
                    .ToDictionary(g => g.Key, g => Rating(g.First().Groups[2], g.First().Groups[3])),
            }
            : null;
    }

    private static GgsRating Rating(Group rating, Group deviation) => new(
        double.Parse(rating.Value, NumberStyles.Float, CultureInfo.InvariantCulture),
        double.Parse(deviation.Value, NumberStyles.Float, CultureInfo.InvariantCulture));

    // "24 Dec 2026 14:03:10" on the server's own clock.
    private static DateTime? ParseDate(string text) =>
        DateTime.TryParseExact(string.Join(' ', Words(text)), "d MMM yyyy HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date)
            ? GgsTime.FromServer(date)
            : null;

    private static GgsHistoryGame? ParseHistory(Match m) =>
        ParseDate(m.Groups[2].Value) is { } time
            && TryParseDouble(m.Groups[3].Value, out double r1)
            && TryParseDouble(m.Groups[5].Value, out double r2)
            && TryParseDouble(m.Groups[7].Value, out double result)
            ? new GgsHistoryGame(m.Groups[1].Value, time, new GgsPlayer(m.Groups[4].Value, r1), new GgsPlayer(m.Groups[6].Value, r2), result, m.Groups[8].Value)
            : null;

    // + match .9 2544 lynx 2505 kitty s8r20 R            - match .9 2544 lynx 2505 kitty s8r20 R +30.00 [.archived]
    //                                                    - match .9 2544 lynx 2505 kitty s8r20 R kitty left [.stored]     - match … aborted
    private static GgsMatchMessage? ParseMatch(string body)
    {
        string[] w = Words(body);
        if (w.Length < 8
            || !TryParseDouble(w[3], out double r1)
            || !TryParseDouble(w[5], out double r2)
            || !GgsMatchType.TryParse(w[7], out GgsMatchType type))
        {
            return null;
        }

        bool started = w[0] == "+";
        bool rated = w.Length > 8 && w[8] is "R" or "T";
        double? result = !started && w.Length > 9 && TryParseDouble(w[9], out double r) ? r : null;
        return new GgsMatchMessage(started, w[2], new GgsPlayer(w[4], r1), new GgsPlayer(w[6], r2), type, rated, result)
        {
            IsTournament = w.Length > 8 && w[8] == "T",
            ArchiveId = !started && w.Length > 10 && w[^1].StartsWith('.') ? w[^1] : null,
            LeftBy = !started && w.Length > 10 && w[10] == "left" ? w[9] : null,
        };
    }

    // +  .32 1720.0 stlcap1  02:00//02:00       s8 U 1720.0 stlcap2 [02:00//02:00]
    // +  .40 1720.0 stlcap1  02:00//02:00        8 U *      *
    private static GgsRequestMessage? ParseRequest(string body)
    {
        string[] w = Words(body);
        if (w.Length < 8
            || !w[1].StartsWith('.')
            || !TryParseDouble(w[2], out double r1)
            || !GgsClock.TryParse(w[4], out GgsClock clock1)
            || !GgsMatchType.TryParse(w[5], out GgsMatchType type)
            || w[6].Length != 1)
        {
            return null;
        }

        GgsPlayer? opponent = null;
        int next = 9;
        if (w[7] == "*")
        {
            // A global request: "*      *".
            next = w.Length > 8 && w[8] == "*" ? 9 : 8;
        }
        else if (w.Length >= 9 && TryParseDouble(w[7], out double r2))
        {
            opponent = new GgsPlayer(w[8], r2);
        }
        else
        {
            return null;
        }

        GgsClock clock2 = clock1;
        if (w.Length > next && GgsClock.TryParse(w[next], out GgsClock c2))
        {
            clock2 = c2;
        }

        return new GgsRequestMessage(w[0] == "+", w[1], new GgsPlayer(w[3], r1), clock1, type, w[6][0], opponent, clock2);
    }

    /// <summary>
    /// A join/update message. The layout (Game::mssg_join, Game::write_update, Board::write):
    /// <code>
    /// /os: join .26 8 K?                 /os: update .26 8 K?
    /// |0 move(s)                         |  1: E6
    /// |  0: PASS                         |stlcap1  (1720.0 *) 02:00,1:0//02:00,1:0
    /// |stlcap1  (1720.0 *) 01:59,0:0//02:00,0:0
    /// |stlcap1  (1720.0 O) 02:00,0:0//02:00,0:0
    /// |
    /// |   A B C D E F G H
    /// | 1 - - - - - - - - 1
    /// …  (8 rows)
    /// |   A B C D E F G H
    /// |
    /// |* to move
    /// </code>
    /// A join after moves has "N move(s)", the clock settings, the start position, moves 1..N-1, then the update part
    /// (move N, the running clocks and the current position).
    /// </summary>
    public static bool TryParseBoard(GgsMessage message, out GgsBoardMessage? board)
    {
        board = null;
        Match head = BoardHeaderRegex().Match(message.Header);
        if (!head.Success || !GgsMatchType.TryParse(head.Groups[3].Value, out GgsMatchType type))
        {
            return false;
        }

        bool isJoin = head.Groups[1].Value == "join";
        double? komi = head.Groups[4].Value != "?" && TryParseDouble(head.Groups[4].Value, out double k) ? k : null;

        var sections = new List<(List<GgsSide> Sides, Board Board, Player ToMove)>();
        var moves = new List<(int Number, GgsMove Move)>();
        var sides = new List<GgsSide>();
        var rows = new List<string>();
        int? declaredMoves = null;

        foreach (string line in message.Lines)
        {
            Match m;
            if ((m = MoveCountRegex().Match(line)).Success)
            {
                declaredMoves = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            }
            else if ((m = MoveLineRegex().Match(line)).Success)
            {
                int number = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                if (number > 0)
                {
                    if (!GgsMove.TryParse(m.Groups[2].Value, out GgsMove move))
                    {
                        return false;
                    }

                    moves.Add((number, move));
                }
            }
            else if ((m = SideRegex().Match(line)).Success)
            {
                if (!TryParseDouble(m.Groups[2].Value, out double rating) || !GgsClock.TryParse(m.Groups[4].Value, out GgsClock clock))
                {
                    return false;
                }

                Player? color = m.Groups[3].Value switch { "*" => Player.Black, "O" => Player.White, _ => null };
                sides.Add(new GgsSide(new GgsPlayer(m.Groups[1].Value, rating), color, clock));
            }
            else if ((m = RowRegex().Match(line)).Success)
            {
                rows.Add(m.Groups[2].Value);
            }
            else if ((m = ToMoveRegex().Match(line)).Success)
            {
                if (rows.Count != 8 || sides.Count != 2)
                {
                    return false;
                }

                sections.Add(([.. sides], ToBoard(rows), m.Groups[1].Value == "*" ? Player.Black : Player.White));
                sides.Clear();
                rows.Clear();
            }
        }

        if (sections.Count == 0 || (isJoin && declaredMoves is null))
        {
            return false;
        }

        var current = sections[^1];
        Board? startBoard = null;
        Player? startToMove = null;
        IReadOnlyList<GgsSide>? startSides = null;
        if (isJoin)
        {
            (startBoard, startToMove) = declaredMoves > 0 && sections.Count >= 2
                ? (sections[0].Board, sections[0].ToMove)
                : (current.Board, current.ToMove);
            startSides = declaredMoves > 0 && sections.Count >= 2 ? sections[0].Sides : null;
            if (moves.Count != declaredMoves)
            {
                return false;
            }
        }

        int moveNumber = moves.Count > 0 ? moves[^1].Number : 0;
        board = new GgsBoardMessage(
            isJoin,
            head.Groups[2].Value,
            type,
            komi,
            current.Sides,
            current.Board,
            current.ToMove,
            startBoard,
            startToMove,
            startSides,
            moves.Select(m => m.Move).ToList(),
            moveNumber);
        return true;
    }

    private static Board ToBoard(List<string> rows)
    {
        ulong black = 0, white = 0;
        for (int row = 0; row < 8; row++)
        {
            for (int column = 0; column < 8; column++)
            {
                char c = rows[row][1 + 2 * column];
                ulong bit = Square.At(column, row).Bit;
                if (c == '*')
                {
                    black |= bit;
                }
                else if (c == 'O')
                {
                    white |= bit;
                }
            }
        }

        return new Board(black, white);
    }

    // "user 'x' not found." also answers other commands with a login; the bot only uses it after a tell.
    [GeneratedRegex(@"^: ERR (?:user |you must listen to )?'(\S+)' (?:not found|will not hear you|if you want to talk)")]
    private static partial Regex UndeliveredRegex();

    // Services (/td, /ams) and GGS itself (": …") don't chat, except in a channel.
    [GeneratedRegex(@"^(?:(\.\S+) ([^\s:]+)|([^\s:/.][^\s:]*)): ?(.*)$")]
    private static partial Regex ChatRegex();

    // /td: tourneys: 1       .tourney /td: starting round 1 of tournament 2
    [GeneratedRegex(@"^(?:(\.\S+) )?/td: ?(.*)$")]
    private static partial Regex DirectorRegex();

    // .123456   24 Dec 2026 14:03:10 ant      stello   s8:l
    [GeneratedRegex(@"^(\.\S+)\s+(\d+ \w{3} \d{4} \d\d:\d\d:\d\d)\s+(\S+)\s+(\S+)\s+([^\s:]+)")]
    private static partial Regex StoredRegex();

    // .93715   22 Dec 2026 06:15:14 2474 Forest   2360 piglet     +5.0 s8r16
    [GeneratedRegex(@"^(\.\S+)\s+(\d+ \w{3} \d{4} \d\d:\d\d:\d\d)\s+(\S+)\s+(\S+)\s+(\S+)\s+(\S+)\s+(\S+)\s+([^\s:]+)")]
    private static partial Regex HistoryRegex();

    // stello   1720.00 @ 350.00   +25.12 -> 1745.12 @ 301.50
    [GeneratedRegex(@"^(\S+)\s+(\S+)\s*@\s*(\S+)\s+\S+\s*->\s*(\S+)\s*@\s*(\S+)")]
    private static partial Regex RatingUpdateRegex();

    // ant+     + 1471.7@141.1 ->  +175.2  -235.3  -645.8 @279.5 .12 .15        (our own line has no "-> …" part)
    [GeneratedRegex(@"^(\S+)\s+([-+x])\s+(-?\d+(?:\.\d+)?)@\s*(\d+(?:\.\d+)?)(?:\s*->.*?@\s*[\d.]+)?(.*)$")]
    private static partial Regex WhoRegex();

    //    4 kuroobi  2184.2@204.9= 146.07:13:20+@179.3 +36.0      6      0      0
    [GeneratedRegex(@"^\s*\d+\s+(\S+)\s+(-?\d+(?:\.\d+)?)@\s*(\d+(?:\.\d+)?)=")]
    private static partial Regex TopRegex();

    // 8r    1286.2@219.2=  82.20:27:41+@206.1  -5.2    730     26   1119
    [GeneratedRegex(@"^(\d+[ra]*)\s+(-?\d+(?:\.\d+)?)@\s*(\d+(?:\.\d+)?)=")]
    private static partial Regex RatingRegex();

    [GeneratedRegex(@"^/os: (join|update) (\S+) (\S+) K(\S+)\s*$")]
    private static partial Regex BoardHeaderRegex();

    [GeneratedRegex(@"^(\d+) move\(s\)\s*$")]
    private static partial Regex MoveCountRegex();

    [GeneratedRegex(@"^\s*(\d+): (\S+)\s*$")]
    private static partial Regex MoveLineRegex();

    // "stlcap1  (1720.0 *) 01:59,0:0//02:00,0:0" — the rating is %6.1f, so it may be padded inside the brackets.
    [GeneratedRegex(@"^(\S+)\s+\(\s*(-?\d+(?:\.\d+)?)\s+([*O?])\)\s+(\S+)\s*$")]
    private static partial Regex SideRegex();

    // " 1 - - - O * - - - 1 " — the row number on both sides, a space before every square.
    [GeneratedRegex(@"^\s*([1-8])((?: [-*O]){8}) +[1-8]\s*$")]
    private static partial Regex RowRegex();

    [GeneratedRegex(@"^([*O]) to move\s*$")]
    private static partial Regex ToMoveRegex();

    // end .31.0 ( stlcap1 vs. stlcap2 ) -0.00
    [GeneratedRegex(@"^end (\S+) \( (\S+) vs\. (\S+) \) ([-+]?\d+(?:\.\d+)?)")]
    private static partial Regex EndRegex();
}
