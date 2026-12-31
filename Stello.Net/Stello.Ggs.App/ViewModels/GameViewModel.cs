using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Stello.Engine;

namespace Stello.Ggs.App.ViewModels;

/// <summary>One square of a board view.</summary>
public sealed partial class SquareViewModel(Square square) : ObservableObject
{
    public Square Square { get; } = square;

    public string Name { get; } = square.ToString().ToUpperInvariant();

    [ObservableProperty]
    public partial Player? Disc { get; set; }

    [ObservableProperty]
    public partial bool IsLastMove { get; set; }

    /// <summary>The side to move can play here.</summary>
    [ObservableProperty]
    public partial bool IsLegal { get; set; }

    /// <summary>The value of the best move so far, on its square while Stello thinks; otherwise empty.</summary>
    [ObservableProperty]
    public partial string BestValue { get; set; } = "";

    /// <summary>How the value was found, e.g. <c>depth 27</c>.</summary>
    [ObservableProperty]
    public partial string BestNote { get; set; } = "";
}

/// <summary>A player's row at the board.</summary>
public sealed partial class PlayerLine : ObservableObject
{
    /// <summary>Null before the colours of a komi game are set.</summary>
    [ObservableProperty]
    public partial Player? Color { get; set; }

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial string Rating { get; set; } = "";

    [ObservableProperty]
    public partial string Clock { get; set; } = "";

    /// <summary>The latest evaluation the player sent, from the player's own side, and what Stello's search has proven.</summary>
    [ObservableProperty]
    public partial string Eval { get; set; } = "";

    [ObservableProperty]
    public partial bool IsToMove { get; set; }
}

/// <summary>A game Stello plays or has played: board, players and running clocks, moves and Stello's search.</summary>
public sealed partial class GameViewModel : ObservableObject
{
    private readonly string _login;
    private GgsGameView _view;

    /// <param name="login">Stello's login.</param>
    public GameViewModel(GgsGameView view, string login)
    {
        _view = view;
        _login = login;
        Squares = [.. Enumerable.Range(0, 64).Select(i => new SquareViewModel(new Square(i)))];
        Update(view);
    }

    public string Id => _view.Id;

    public IReadOnlyList<SquareViewModel> Squares { get; }

    /// <summary>The row above the board.</summary>
    public PlayerLine Opponent { get; } = new();

    /// <summary>The row below the board.</summary>
    public PlayerLine Stello { get; } = new();

    [ObservableProperty]
    public partial string MoveList { get; private set; } = "";

    [ObservableProperty]
    public partial string SearchInfo { get; private set; } = "";

    /// <summary>The discs, and whose turn it is or how the game ended.</summary>
    [ObservableProperty]
    public partial string Status { get; private set; } = "";

    /// <summary>What the game is worth now in discs from Stello's side: the result, or the latest evaluation.</summary>
    [ObservableProperty]
    public partial double? Value { get; private set; }

    /// <summary>The graph's data; a new object only when a move was made, not for every step of the search.</summary>
    [ObservableProperty]
    public partial EvalHistory? Evals { get; private set; }

    public void Update(GgsGameView view)
    {
        _view = view;
        bool thinking = view.Search is { Thinking: true } && !view.IsOver;
        Player? mine = view.OurColor;
        ShowPlayer(Stello, view.Sides.FirstOrDefault(s => s.Player.Name == _login), StelloEval(view), view.Search is { } own ? SearchText.Proof(own.Kind, own.EvalDiscs) : "");
        ShowPlayer(Opponent, view.Sides.FirstOrDefault(s => s.Player.Name != _login), LastEval(view, mine?.Opponent()));

        ulong legal = view.IsOver ? 0 : view.Board.LegalMoves(view.ToMove);
        for (int i = 0; i < 64; i++)
        {
            SquareViewModel square = Squares[i];
            square.Disc = view.Board[square.Square];
            square.IsLastMove = view.LastMove?.Square?.Index == i;
            square.IsLegal = (legal & square.Square.Bit) != 0;
            bool best = thinking && view.Search!.Move?.Square?.Index == i;
            square.BestValue = best ? Text(view.Search!.EvalDiscs) : "";
            square.BestNote = best ? Note(view.Search!) : "";
        }

        MoveList = string.Join(' ', view.Moves.Select(m => m.Move.Square?.ToString() ?? "pass"));
        // A search that the end of the game cut short has no move to show.
        SearchInfo = view.Search is { } s && (thinking || !s.Thinking) ? SearchText.Describe(s) : "";
        if (view.Ponder is { } ponder && !view.IsOver)
        {
            SearchInfo += (SearchInfo.Length > 0 ? "\n" : "") + SearchText.Describe(ponder);
        }

        Status = $"Black {view.Board.Count(Player.Black)} – {view.Board.Count(Player.White)} White · {view.Moves.Count} {(view.Moves.Count == 1 ? "move" : "moves")} · "
            + (view.IsOver ? Result(view) is double r ? $"game over, Stello {Text(r)}" : "stopped"
                : mine is null ? "the colours are not set yet"
                : mine == view.ToMove ? "Stello to move" : "opponent to move")
            + (view.Komi is double k ? $" · komi {k.ToString("0.##", CultureInfo.CurrentCulture)}" : "");
        Value = view.IsOver && Result(view) is double result ? result : StelloEval(view) ?? -LastEval(view, mine?.Opponent());
        Evals = EvalHistory.From(view, Stello.Name, Opponent.Name);
        Tick(DateTime.UtcNow);
    }

    /// <summary>The match is over: the clocks stop, and the final position and the result stay.</summary>
    public void Finish(GgsGameRecord record) =>
        Update((record.View ?? _view) with { IsOver = true, BlackResult = record.BlackResult });

    /// <summary>The match was stopped before the end.</summary>
    public void Stop() => Update(_view with { IsOver = true });

    /// <summary>Counts down the clock of the side to move since the last message.</summary>
    public void Tick(DateTime utcNow)
    {
        TimeSpan elapsed = utcNow - _view.ClocksReceivedUtc;
        foreach (GgsSide side in _view.Sides)
        {
            TimeSpan left = side.Clock.Main;
            if (!_view.IsOver && !_view.IsClockStopped && side.Color == _view.ToMove)
            {
                left -= elapsed;
            }

            (side.Player.Name == _login ? Stello : Opponent).Clock = FormatClock(left);
        }
    }

    /// <summary><c>+4.4</c>, with one decimal at most.</summary>
    internal static string Text(double? discs) => discs?.ToString("+0.#;−0.#;0", CultureInfo.CurrentCulture) ?? "";

    private void ShowPlayer(PlayerLine line, GgsSide? side, double? eval, string proof = "")
    {
        line.Color = side?.Color;
        line.Name = side?.Player.Name ?? "?";
        line.Rating = side?.Player.Rating is double and not 0 and var rating ? rating.ToString("0", CultureInfo.CurrentCulture) : "";
        line.Eval = eval is null ? "" : $"Eval {Text(eval)}{(proof.Length > 0 ? $" · {proof}" : "")}";
        line.IsToMove = !_view.IsOver && side?.Color == _view.ToMove;
    }

    /// <summary>The running search if it has found something, otherwise what Stello sent with its last move.</summary>
    private static double? StelloEval(GgsGameView view) =>
        view.Search is { } s && s.Kind != ScoreKind.None ? s.EvalDiscs : LastEval(view, view.OurColor);

    private static double? LastEval(GgsGameView view, Player? player)
    {
        for (int i = view.Moves.Count - 1; i >= 0; i--)
        {
            if (view.MoverOf(i) == player && view.Moves[i].Eval is double eval)
            {
                return eval;
            }
        }

        return null;
    }

    private static double? Result(GgsGameView view) => view.OurColor switch
    {
        Player.Black => view.BlackResult,
        Player.White => -view.BlackResult,
        _ => null,
    };

    private static string Note(GgsSearchStatus s) => s.Kind switch
    {
        ScoreKind.Exact or ScoreKind.WinLossDraw => SearchText.Proof(s.Kind, s.EvalDiscs),
        ScoreKind.Book => "book",
        ScoreKind.None => "",
        _ => s.Depth > 0 ? $"depth {s.Depth}" : "",
    };

    internal static string FormatClock(TimeSpan left)
    {
        string sign = left < TimeSpan.Zero ? "-" : "";
        left = left.Duration();
        return left.TotalHours >= 1
            ? $"{sign}{(int)left.TotalHours}:{left.Minutes:00}:{left.Seconds:00}"
            : $"{sign}{left.Minutes:00}:{left.Seconds:00}";
    }
}
