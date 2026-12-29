using Stello.Engine;

namespace Stello.Ggs;

/// <summary>Stello's latest search in a game, for the display.</summary>
/// <param name="Empties">The empty squares of the position; a heuristic score with this depth is from a selective search to the end.</param>
/// <param name="SearchingToEnd">
/// The deepest midgame search is finished and the endgame search runs. It may not finish; until then the move, the score and
/// the depth are the midgame's, while the nodes and the time go on.
/// </param>
public sealed record GgsSearchStatus(
    bool Thinking, Move? Move, double EvalDiscs, ScoreKind Kind, int Depth, long Nodes, TimeSpan Elapsed, int Empties, bool SearchingToEnd = false);

/// <summary>Stello's search in the opponent's time, for the display.</summary>
/// <param name="Expected">The reply Stello expects, or null while it doesn't know.</param>
/// <param name="EvalDiscs">From Stello's point of view, like every other value.</param>
/// <param name="Empties">The empty squares of the position that is searched.</param>
public sealed record GgsPonderStatus(Move? Expected, double EvalDiscs, ScoreKind Kind, int Depth, long Nodes, TimeSpan Elapsed, int Empties);

/// <summary>A game Stello plays, as the bot knows it from the last join/update (a snapshot for the display).</summary>
/// <param name="StartToMove">Who made the first of the <paramref name="Moves"/>; the players take turns, since a pass is a move too.</param>
public sealed record GgsGameView(
    string Id,
    GgsMatchType Type,
    double? Komi,
    IReadOnlyList<GgsSide> Sides,
    Board Board,
    Player ToMove,
    Player? OurColor,
    IReadOnlyList<GgsMove> Moves,
    Move? LastMove,
    DateTime ClocksReceivedUtc,
    bool IsOver,
    double? BlackResult,
    GgsSearchStatus? Search,
    Player StartToMove = Player.Black,
    GgsPonderStatus? Ponder = null)
{
    /// <summary>Nobody's time runs, although a side is to move.</summary>
    public bool IsClockStopped { get; init; }

    /// <summary>Who made the move with this index in <see cref="Moves"/>.</summary>
    public Player MoverOf(int index) => index % 2 == 0 ? StartToMove : StartToMove.Opponent();
}

/// <summary>A finished game for the archive and book learning.</summary>
/// <param name="Complete">The move list is the whole game from <see cref="StartBoard"/> (no missed updates).</param>
/// <param name="BlackResult">Black's disc difference as GGS scored it (after a timeout or resignation too).</param>
public sealed record GgsGameRecord(
    string Id,
    GgsMatchType Type,
    double? Komi,
    GgsPlayer Black,
    GgsPlayer White,
    GgsClock? BlackClock,
    GgsClock? WhiteClock,
    Board StartBoard,
    Player StartToMove,
    IReadOnlyList<GgsMove> Moves,
    double? BlackResult,
    bool Rated,
    bool Complete,
    DateTime StartedUtc,
    string? StelloColorName)
{
    /// <summary>The game as it stood at the end, for the display.</summary>
    public GgsGameView? View { get; init; }

    /// <summary>Started from the standard position with Black to move: the opening book applies.</summary>
    public bool FromStandardStart => StartBoard == Board.Initial && StartToMove == Player.Black;
}

/// <summary>The bot's state of one game.</summary>
internal sealed class GgsGame(string id, int slot)
{
    public string Id { get; } = id;

    /// <summary>Which engine plays it: 0 for a single game and the first synchro game, 1 for the second.</summary>
    public int Slot { get; } = slot;

    public GgsMatchType Type { get; set; } = null!;

    public double? Komi { get; set; }

    public IReadOnlyList<GgsSide> Sides { get; set; } = [];

    public Board Board { get; set; }

    public Player ToMove { get; set; }

    public Board StartBoard { get; set; }

    public Player StartToMove { get; set; }

    public List<GgsMove> Moves { get; } = [];

    public int MoveNumber { get; set; }

    public bool Complete { get; set; } = true;

    public bool IsOver { get; set; }

    public double? BlackResult { get; set; }

    /// <summary>Who used the extension time first, and who also ran out of that.</summary>
    public string? Extension { get; set; }

    public string? OutOfTime { get; set; }

    /// <summary>When the clocks of the last join/update arrived (the display counts down from there).</summary>
    public DateTime ClocksReceivedUtc { get; set; }

    public long ReceivedTicks { get; set; }

    public DateTime StartedUtc { get; set; } = DateTime.UtcNow;

    /// <summary>The clock settings from the join's start (when the join carried them).</summary>
    public (GgsClock? Black, GgsClock? White) StartClocks { get; set; }

    /// <summary>A komi move was sent for this join (komi games before the komi is set).</summary>
    public bool KomiMoveSent { get; set; }

    public GgsSearchStatus? Search { get; set; }

    /// <summary>The search running for this game: the move number it answers and its cancellation.</summary>
    public (int MoveNumber, CancellationTokenSource Cancel, CancellationTokenSource MoveNow)? Thinking { get; set; }

    /// <summary>The search running in the opponent's time; null when it isn't.</summary>
    public GgsPonderStatus? Ponder { get; set; }

    public CancellationTokenSource? Pondering { get; set; }

    public Player? ColorOf(string login) => Sides.FirstOrDefault(s => s.Player.Name == login)?.Color;

    public GgsGameView View(string login) => new(
        Id,
        Type,
        Komi,
        Sides,
        Board,
        ToMove,
        ColorOf(login),
        [.. Moves],
        Moves.Count > 0 ? Moves[^1].Move : null,
        ClocksReceivedUtc,
        IsOver,
        BlackResult,
        Search,
        StartToMove,
        Ponder);

    public GgsGameRecord Record(bool rated, string login)
    {
        GgsSide? black = Sides.FirstOrDefault(s => s.Color == Player.Black) ?? Sides.ElementAtOrDefault(0);
        GgsSide? white = Sides.FirstOrDefault(s => s.Color == Player.White) ?? Sides.ElementAtOrDefault(1);
        string? stello = ColorOf(login) switch { Player.Black => "Black", Player.White => "White", _ => null };
        return new GgsGameRecord(
            Id,
            Type,
            Komi,
            black?.Player ?? new GgsPlayer("?", 0),
            white?.Player ?? new GgsPlayer("?", 0),
            StartClocks.Black,
            StartClocks.White,
            StartBoard,
            StartToMove,
            [.. Moves],
            BlackResult ?? (Board.IsGameOver ? Board.Count(Player.Black) - Board.Count(Player.White) : null),
            rated,
            Complete,
            StartedUtc,
            stello)
        {
            View = View(login),
        };
    }
}
