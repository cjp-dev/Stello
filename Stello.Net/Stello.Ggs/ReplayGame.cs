using Stello.Engine;

namespace Stello.Ggs;

/// <summary>A move of a finished game.</summary>
/// <param name="Eval">What the player sent with it, in discs from the player's own side.</param>
/// <param name="Seconds">The time it took.</param>
/// <param name="Left">The player's clock after it; null when not known.</param>
/// <param name="IsOpening">Given by the server, not played.</param>
public sealed record ReplayMove(Player Mover, Move Move, double? Eval, double? Seconds, TimeSpan? Left = null, bool IsOpening = false);

/// <summary>A finished game to go through move by move, wherever it comes from: a GGF text, <c>games.txt</c> or FlipSight.</summary>
public sealed class ReplayGame
{
    private readonly Board[] _boards;

    /// <exception cref="FormatException">A move is not legal.</exception>
    public ReplayGame(GgsPlayer black, GgsPlayer white, string type, Board startBoard, Player startToMove, IReadOnlyList<ReplayMove> moves)
    {
        (Black, White, Type, StartToMove, Moves) = (black, white, type, startToMove, moves);
        _boards = new Board[moves.Count + 1];
        _boards[0] = startBoard;
        for (int i = 0; i < moves.Count; i++)
        {
            Board board = _boards[i];
            if (moves[i].Move.Square is not { } square)
            {
                _boards[i + 1] = board;
            }
            else if (board.IsLegal(moves[i].Mover, square))
            {
                _boards[i + 1] = board.Play(moves[i].Mover, square);
            }
            else
            {
                throw new FormatException($"Move {i + 1}, {square}, is not legal.");
            }
        }
    }

    public GgsPlayer Black { get; }

    public GgsPlayer White { get; }

    /// <summary>The game type as the server writes it, e.g. <c>s8r20</c>.</summary>
    public string Type { get; }

    public Player StartToMove { get; }

    public IReadOnlyList<ReplayMove> Moves { get; }

    public Board StartBoard => _boards[0];

    /// <summary>GGF's place: the server.</summary>
    public string Place { get; init; } = GgfWriter.GgsPlace;

    /// <summary>GGF's date.</summary>
    public string Date { get; init; } = "";

    public double? Komi { get; init; }

    public GgsClock? BlackClock { get; init; }

    public GgsClock? WhiteClock { get; init; }

    /// <summary>Black's result in discs as the server scored it; null without one.</summary>
    public double? BlackResult { get; init; }

    public GgsEnding Ending { get; init; }

    /// <summary>The position after so many moves; 0 is the start.</summary>
    public Board BoardAt(int moves) => _boards[moves];

    /// <summary>Who is to move after so many moves; null when the game is over there.</summary>
    public Player? ToMoveAt(int moves)
    {
        if (moves < Moves.Count)
        {
            return Moves[moves].Mover;
        }

        Player next = moves == 0 ? StartToMove : Moves[moves - 1].Mover.Opponent();
        return _boards[moves].IsGameOver || Ending != GgsEnding.Unknown || BlackResult is not null ? null : next;
    }

    /// <summary>A player's clock after so many moves; null when not known.</summary>
    public TimeSpan? ClockAt(Player player, int moves)
    {
        for (int i = moves - 1; i >= 0; i--)
        {
            if (Moves[i].Mover == player && Moves[i].Left is { } left)
            {
                return left;
            }
        }

        return Moves.Any(m => m.Left is not null) ? (player == Player.Black ? BlackClock : WhiteClock)?.Main : null;
    }

    public static ReplayGame From(GgsGameRecord game)
    {
        Player mover = game.StartToMove;
        var moves = new List<ReplayMove>();
        foreach (GgsMove move in game.Moves)
        {
            moves.Add(new ReplayMove(mover, move.Move, move.Eval, move.Seconds));
            mover = mover.Opponent();
        }

        return new ReplayGame(game.Black, game.White, game.Type.ToString(), game.StartBoard, game.StartToMove, WithClocks(moves, game.BlackClock, game.WhiteClock))
        {
            Date = GgfWriter.DateText(game.StartedUtc),
            Komi = game.Komi,
            BlackClock = game.BlackClock,
            WhiteClock = game.WhiteClock,
            BlackResult = game.BlackResult,
        };
    }

    /// <summary>
    /// Works out the clocks from the settings and the times of the moves, by GGS's rules (help "clock"). GGS leaves out times
    /// under 5 ms; without any times the clocks stay unknown.
    /// </summary>
    internal static IReadOnlyList<ReplayMove> WithClocks(IReadOnlyList<ReplayMove> moves, GgsClock? black, GgsClock? white)
    {
        if (!moves.Any(m => m.Seconds is not null))
        {
            return moves;
        }

        var clocks = new Dictionary<Player, RunningClock?>
        {
            [Player.Black] = black is null ? null : new RunningClock(black),
            [Player.White] = white is null ? null : new RunningClock(white),
        };
        return [.. moves.Select(m => m with { Left = clocks[m.Mover]?.Move(m.Seconds ?? 0) })];
    }

    private sealed class RunningClock(GgsClock setting)
    {
        private double _left = setting.Initial.Time.TotalSeconds, _sinceIncrement;
        private int _moves, _movesSinceIncrement;
        private bool _inExtension;

        /// <summary>The clock after a move that took so long.</summary>
        public TimeSpan Move(double seconds)
        {
            _left -= seconds;
            _sinceIncrement += seconds;
            _moves++;
            _movesSinceIncrement++;

            // The extension comes when the time or the moves of the period are used up, and again after its own moves.
            GgsClockPeriod period = _inExtension ? setting.Extension : setting.Initial;
            if ((period.Moves != 0 && _moves >= period.Moves) || (!_inExtension && _left < 0))
            {
                _left = (setting.Extension.Not ? 0 : _left) + setting.Extension.Time.TotalSeconds;
                _inExtension = true;
                _moves = 0;
            }

            if (_movesSinceIncrement >= Math.Max(1, setting.Increment.Moves))
            {
                double increment = setting.Increment.Time.TotalSeconds;
                _left += setting.Increment.Not ? Math.Min(increment, _sinceIncrement) : increment;
                _movesSinceIncrement = 0;
                _sinceIncrement = 0;
            }

            return TimeSpan.FromSeconds(Math.Max(0, _left));
        }
    }
}
