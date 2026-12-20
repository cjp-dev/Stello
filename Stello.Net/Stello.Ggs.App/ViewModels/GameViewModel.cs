using System.Collections.ObjectModel;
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
}

/// <summary>A game Stello plays: board, players and running clocks, moves and Stello's search.</summary>
public sealed partial class GameViewModel : ObservableObject
{
    private GgsGameView _view;

    public GameViewModel(GgsGameView view)
    {
        _view = view;
        Squares = new ObservableCollection<SquareViewModel>(Enumerable.Range(0, 64).Select(i => new SquareViewModel(new Square(i))));
        Update(view);
    }

    public string Id => _view.Id;

    public ObservableCollection<SquareViewModel> Squares { get; }

    [ObservableProperty]
    public partial string Title { get; set; } = "";

    [ObservableProperty]
    public partial string BlackName { get; set; } = "";

    [ObservableProperty]
    public partial string WhiteName { get; set; } = "";

    [ObservableProperty]
    public partial string BlackClock { get; set; } = "";

    [ObservableProperty]
    public partial string WhiteClock { get; set; } = "";

    [ObservableProperty]
    public partial bool BlackToMove { get; set; }

    [ObservableProperty]
    public partial bool WhiteToMove { get; set; }

    [ObservableProperty]
    public partial string Score { get; set; } = "";

    [ObservableProperty]
    public partial string MoveList { get; set; } = "";

    [ObservableProperty]
    public partial string SearchInfo { get; set; } = "";

    [ObservableProperty]
    public partial string Status { get; set; } = "";

    public void Update(GgsGameView view)
    {
        _view = view;
        string komi = view.Komi is double k ? $", komi {k.ToString("0.##", CultureInfo.InvariantCulture)}" : "";
        Title = $"Game {view.Id} — {view.Type}{komi}";
        GgsSide? black = view.Sides.FirstOrDefault(s => s.Color == Player.Black);
        GgsSide? white = view.Sides.FirstOrDefault(s => s.Color == Player.White);
        BlackName = black is null ? "? (colours not set)" : Describe(black, view);
        WhiteName = white is null ? "?" : Describe(white, view);
        BlackToMove = !view.IsOver && view.ToMove == Player.Black;
        WhiteToMove = !view.IsOver && view.ToMove == Player.White;
        Score = $"{view.Board.Count(Player.Black)} – {view.Board.Count(Player.White)}";

        for (int i = 0; i < 64; i++)
        {
            Squares[i].Disc = view.Board[new Square(i)];
            Squares[i].IsLastMove = view.LastMove?.Square?.Index == i;
        }

        MoveList = string.Join(' ', view.Moves.Select((m, i) => (i % 10 == 0 && i > 0 ? "\n" : "") + (m.Move.Square?.ToString() ?? "pass")));
        SearchInfo = view.Search is { } s ? DescribeSearch(s) : "";
        Status = view.IsOver
            ? $"Game over{(view.BlackResult is double r ? $": Black {r.ToString("+0.##;-0.##;0", CultureInfo.InvariantCulture)}" : "")}"
            : view.OurColor == view.ToMove ? "Stello to move" : "Opponent to move";
        Tick(DateTime.UtcNow);
    }

    /// <summary>The match is over: the clocks stop and the result is shown until the next match.</summary>
    public void Finish(double? blackResult)
    {
        _view = _view with { IsOver = true, BlackResult = blackResult ?? _view.BlackResult, Search = _view.Search is { } s ? s with { Thinking = false } : null };
        Update(_view);
    }

    /// <summary>Counts down the clock of the side to move since the last message.</summary>
    public void Tick(DateTime utcNow)
    {
        TimeSpan elapsed = utcNow - _view.ClocksReceivedUtc;
        foreach (GgsSide side in _view.Sides)
        {
            TimeSpan left = side.Clock.Main;
            if (!_view.IsOver && side.Color == _view.ToMove)
            {
                left -= elapsed;
            }

            string text = FormatClock(left);
            if (side.Color == Player.Black)
            {
                BlackClock = text;
            }
            else if (side.Color == Player.White)
            {
                WhiteClock = text;
            }
        }
    }

    private static string Describe(GgsSide side, GgsGameView view) =>
        $"{side.Player.Name} ({side.Player.Rating.ToString("0", CultureInfo.InvariantCulture)})"
        + (side.Color is { } c && c == view.OurColor ? "  ← Stello" : "");

    private static string FormatClock(TimeSpan left)
    {
        string sign = left < TimeSpan.Zero ? "-" : "";
        left = left.Duration();
        return left.TotalHours >= 1
            ? $"{sign}{(int)left.TotalHours}:{left.Minutes:00}:{left.Seconds:00}"
            : $"{sign}{left.Minutes:00}:{left.Seconds:00}";
    }

    private static string DescribeSearch(GgsSearchStatus s)
    {
        string move = s.Move?.ToString() ?? "–";
        if (s.Kind == ScoreKind.Book)
        {
            return $"Book: {move} ({s.EvalDiscs.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture)})";
        }

        string what = s.Kind switch
        {
            ScoreKind.Exact => $"exact, {s.Depth} empties",
            ScoreKind.WinLossDraw => $"win/loss/draw, {s.Depth} empties",
            ScoreKind.None => "",
            _ => $"depth {s.Depth}",
        };
        double seconds = s.Elapsed.TotalSeconds;
        string nps = seconds > 0.01 ? $", {s.Nodes / seconds / 1e6:0.0} Mn/s" : "";
        return $"{(s.Thinking ? "Thinking" : "Played")}: {move} "
            + $"{s.EvalDiscs.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture)} ({what}{(what.Length > 0 ? ", " : "")}"
            + $"{s.Nodes:N0} nodes, {seconds:0.0} s{nps})";
    }
}
