using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stello.Engine;
using Stello.FlipSight;

namespace Stello.Ggs.App.ViewModels;

/// <summary>A move in the list of moves.</summary>
/// <param name="number">1 for the first move of the game.</param>
public sealed partial class ReplayMoveItem(int number, ReplayMove move) : ObservableObject
{
    public int Number { get; } = number;

    public string Text { get; } = move.Move.Square?.ToString() ?? "pass";

    public string Info { get; } = $"Move {number} by {(move.Mover == Player.Black ? "Black" : "White")}{(move.IsOpening ? ", given by the server" : "")}";

    /// <summary>Given by the server, not played.</summary>
    public bool IsOpening { get; } = move.IsOpening;

    /// <summary>The board shows the position after this move.</summary>
    [ObservableProperty]
    public partial bool IsCurrent { get; internal set; }
}

/// <summary>One board of the viewer.</summary>
public sealed class ReplayGameViewModel : ObservableObject
{
    private readonly ReplayGame _game;
    private readonly Player _bottom;
    private readonly string _ending;
    private ReplayMoveItem? _current;
    private int _position = -1;

    /// <param name="player">Whose side is at the bottom and whose evaluations go up in the graph; Black if this isn't one of the players.</param>
    /// <param name="ending">How the game ended, when more is known than the game says.</param>
    public ReplayGameViewModel(ReplayGame game, string? player, string? ending = null)
    {
        _game = game;
        _bottom = player == game.White.Name && player != game.Black.Name ? Player.White : Player.Black;
        _ending = ending ?? EndingOf(game);
        Squares = [.. Enumerable.Range(0, 64).Select(i => new SquareViewModel(new Square(i)))];
        Moves = [.. game.Moves.Select((m, i) => new ReplayMoveItem(i + 1, m))];
        Fill(Top, _bottom.Opponent());
        Fill(Bottom, _bottom);
        Evals = new EvalHistory(Bottom.Name, Top.Name, game.Moves.Count + game.BoardAt(game.Moves.Count).EmptyCount, [.. game.Moves
            .Select((m, i) => (Move: m, Number: i + 1)).Where(m => !m.Move.IsOpening)
            .Select(m => new EvalMove(m.Number, m.Move.Mover == _bottom, m.Move.Move.Square?.ToString() ?? "pass",
                m.Move.Mover == _bottom ? m.Move.Eval : -m.Move.Eval, m.Move.Seconds))]);
        Show(0);

        void Fill(PlayerLine line, Player color)
        {
            GgsPlayer p = color == Player.Black ? game.Black : game.White;
            line.Color = color;
            line.Name = p.Name;
            line.Rating = p.Rating is not 0 ? p.Rating.ToString("0", CultureInfo.CurrentCulture) : "";
        }
    }

    public IReadOnlyList<SquareViewModel> Squares { get; }

    public PlayerLine Top { get; } = new();

    public PlayerLine Bottom { get; } = new();

    public IReadOnlyList<ReplayMoveItem> Moves { get; }

    public EvalHistory Evals { get; }

    /// <summary>The number of moves on the board.</summary>
    public int Position => _position;

    /// <summary>The discs, and whose turn it is or how the game ended.</summary>
    public string Status { get; private set; } = "";

    /// <summary>Shows the position after so many moves; the last one if the game is shorter.</summary>
    internal void Show(int moves)
    {
        moves = Math.Clamp(moves, 0, Moves.Count);
        if (moves == _position)
        {
            return;
        }

        _position = moves;
        Board board = _game.BoardAt(moves);
        Player? toMove = _game.ToMoveAt(moves);
        ulong legal = toMove is { } side ? board.LegalMoves(side) : 0;
        int last = moves > 0 ? _game.Moves[moves - 1].Move.Square?.Index ?? -1 : -1;
        for (int i = 0; i < 64; i++)
        {
            SquareViewModel square = Squares[i];
            square.Disc = board[square.Square];
            square.IsLastMove = last == i;
            square.IsLegal = (legal & square.Square.Bit) != 0;
        }

        ShowPlayer(Top, _bottom.Opponent());
        ShowPlayer(Bottom, _bottom);
        _current?.IsCurrent = false;
        _current = moves > 0 ? Moves[moves - 1] : null;
        _current?.IsCurrent = true;
        Status = $"Black {board.Count(Player.Black)} – {board.Count(Player.White)} White · "
            + (toMove is null ? _ending : toMove == Player.Black ? "Black to move" : "White to move");
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(Position));

        void ShowPlayer(PlayerLine line, Player color)
        {
            line.IsToMove = toMove == color;
            line.Clock = _game.ClockAt(color, moves) is { } clock ? GameViewModel.FormatClock(clock) : "";
            double? eval = _game.Moves.Take(moves).LastOrDefault(m => m.Mover == color && m.Eval is not null)?.Eval;
            line.Eval = eval is null ? "" : $"Eval {GameViewModel.Text(eval)}";
        }
    }

    /// <summary>The moves as other programs read them, without passes.</summary>
    internal string Transcript => string.Concat(_game.Moves.Select(m => m.Move.Square?.ToString() ?? ""));

    internal string Ggf => GgfWriter.Write(_game);

    private static string EndingOf(ReplayGame game)
    {
        string result = game.BlackResult switch
        {
            null => "no result",
            0 => "drawn",
            > 0 and var r => $"{game.Black.Name} won by {r.ToString("0.#", CultureInfo.CurrentCulture)}",
            double r => $"{game.White.Name} won by {(-r).ToString("0.#", CultureInfo.CurrentCulture)}",
        };
        string? loser = game.BlackResult switch { < 0 => game.Black.Name, > 0 => game.White.Name, _ => null };
        return "game over, " + result + (loser is null ? "" : game.Ending switch
        {
            GgsEnding.Resigned => $", {loser} resigned",
            GgsEnding.OutOfTime => $", {loser} ran out of time",
            GgsEnding.Agreed => ", agreed",
            _ => "",
        });
    }
}

/// <summary>The window that replays a finished match: the boards of its games step together.</summary>
public sealed partial class ReplayViewModel : ObservableObject
{
    private static readonly double[] SecondsPerMove = [2, 1, 0.5, 0.2];

    private readonly Func<Task<GgsReplay>> _load;
    private readonly Func<GgsReplay, string?> _player;
    private DateTime _nextMove;
    private string _fileName = "match";

    /// <param name="key">Which match it is, so that it isn't opened twice.</param>
    /// <param name="details">The match in a line, as far as it is known before the games are.</param>
    /// <param name="player">Whose side is at the bottom.</param>
    private ReplayViewModel(object key, string title, string details, Func<Task<GgsReplay>> load, Func<GgsReplay, string?> player)
    {
        (Key, Title, Details, _load, _player) = (key, title, details, load, player);
    }

    public object Key { get; }

    public string Title { get; }

    /// <summary>The type, rated or not, the rating change and how the match ended.</summary>
    [ObservableProperty]
    public partial string Details { get; private set; }

    /// <summary>That the games are being fetched, or why there are none.</summary>
    [ObservableProperty]
    public partial string LoadText { get; private set; } = "";

    /// <summary>What happened to the latest copy or save.</summary>
    [ObservableProperty]
    public partial string Message { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasGames))]
    [NotifyCanExecuteChangedFor(nameof(CopyMovesCommand), nameof(CopyGgfCommand), nameof(SaveCommand), nameof(PlayCommand))]
    public partial IReadOnlyList<ReplayGameViewModel> Games { get; private set; } = [];

    public bool HasGames => Games.Count > 0;

    /// <summary>The number of moves shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PositionText))]
    [NotifyCanExecuteChangedFor(nameof(FirstCommand), nameof(BackCommand), nameof(ForwardCommand), nameof(LastCommand))]
    public partial int Position { get; private set; }

    /// <summary>The number of moves of the longest game.</summary>
    public int Length => Games.Count == 0 ? 0 : Games.Max(g => g.Moves.Count);

    public string PositionText => HasGames ? $"Move {Position} of {Length}" : "";

    [ObservableProperty]
    public partial bool IsPlaying { get; private set; }

    public IReadOnlyList<string> Speeds { get; } = ["Slow", "Normal", "Fast", "Very fast"];

    [ObservableProperty]
    public partial int Speed { get; set; } = 1;

    /// <summary>The site's page of the match, or null.</summary>
    public string? Page { get; private init; }

    public bool HasPage => Page is not null;

    /// <summary>Opens a page in the browser.</summary>
    public Action<string>? OpenPage { get; set; }

    /// <summary>Puts a text on the clipboard; returns what went wrong, or null.</summary>
    public Func<string, string?>? SetClipboard { get; set; }

    /// <summary>Asks for a file to save to, with a name to start from.</summary>
    public Func<string, string?>? ChooseFile { get; set; }

    /// <summary>A match on GGS, of Stello or of another player.</summary>
    public static ReplayViewModel Ggs(GgsMatchResult match, Func<GgsMatchResult, Task<GgsReplay>> load) => new(
        (object?)match.ArchiveId ?? (match.Time, match.Opponent), $"{match.Login} vs {match.Opponent}", DetailsOf(match), () => load(match), replay => replay.Match?.Login ?? match.Login);

    /// <summary>A match on GGS that has just been played.</summary>
    public static ReplayViewModel Ggs(MatchRow row) => new(
        row, row.Title, row.Result is { } match ? DetailsOf(match) : $"{row.Info} · {row.StateText}", () => Task.FromResult(Try(() => row.Records.Select(ReplayGame.From))), _ => row.Login);

    /// <summary>A match of a tournament.</summary>
    /// <param name="login">Stello's login.</param>
    public static ReplayViewModel Tournament(GgsTournament tournament, GgsPairing pairing, Func<Task<GgsReplay>> load, string login) => new(
        (tournament.Id, pairing.Round, pairing.Number), $"{pairing.First} vs {pairing.Second}",
        $"Tournament {tournament.Id}, round {pairing.Round} · {tournament.Type}", load, _ => pairing.Includes(login) ? login : pairing.First);

    /// <summary>A match on FlipSight.</summary>
    /// <param name="stello">Stello's name on the site.</param>
    public static ReplayViewModel FlipSight(FlipSightRecord match, string stello)
    {
        var row = new FlipSightResultRow(match);
        return new((match.IsHuman, match.Id), $"{stello} vs {match.Opponent}",
            Join($"{row.LimitText} a side", row.Type, row.RatedText, row.RatingText.Length > 0 ? $"rating {row.RatingText}" : "", $"{stello} {row.Outcome} {row.DiscsText}".TrimEnd(), row.Ending, row.TimeText),
            () => Task.FromResult(Try(() => match.Replay(stello))), _ => stello)
        {
            Page = row.HasReplay ? match.Url : null,
        };
    }

    /// <summary>Gets the games; again with the same button if that failed.</summary>
    [RelayCommand]
    public async Task LoadAsync()
    {
        if (HasGames)
        {
            return;
        }

        LoadText = "Getting the match…";
        GgsReplay replay = await _load();
        LoadText = replay.Problem ?? "";
        if (replay.Match is { } match)
        {
            Details = DetailsOf(match);
        }

        if (replay.Games.Count == 0)
        {
            return;
        }

        string? player = _player(replay);
        IReadOnlyList<GgsGameResult> results = replay.Match?.Games ?? [];
        Games = [.. replay.Games.Select((g, i) => new ReplayGameViewModel(g, player,
            results.Count == replay.Games.Count && results[i].Ending is not (GgsEnding.Unknown or GgsEnding.PlayedOut) ? Ending(g, results[i]) : null))];
        ReplayGame first = replay.Games[0];
        _fileName = string.Concat($"{first.Date.Split('_')[0].Replace(".", "", StringComparison.Ordinal)}_{first.Black.Name}-{first.White.Name}"
            .Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_')).Trim('_');
        OnPropertyChanged(nameof(Length));
        // The server gave the opening; the game begins after it.
        GoTo(first.Moves.TakeWhile(m => m.IsOpening).Count());
        OnPropertyChanged(nameof(PositionText));
    }

    /// <summary>Shows the position after so many moves.</summary>
    public void GoTo(int moves)
    {
        Position = Math.Clamp(moves, 0, Length);
        foreach (ReplayGameViewModel game in Games)
        {
            game.Show(Position);
        }

        if (Position == Length)
        {
            IsPlaying = false;
        }
    }

    /// <summary>A click on a move.</summary>
    [RelayCommand]
    private void Show(ReplayMoveItem? move)
    {
        if (move is not null)
        {
            IsPlaying = false;
            GoTo(move.Number);
        }
    }

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void First() => Step(0);

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back() => Step(Position - 1);

    [RelayCommand(CanExecute = nameof(CanGoForward))]
    private void Forward() => Step(Position + 1);

    [RelayCommand(CanExecute = nameof(CanGoForward))]
    private void Last() => Step(Length);

    private bool CanGoBack() => Position > 0;

    private bool CanGoForward() => Position < Length;

    private void Step(int moves)
    {
        IsPlaying = false;
        GoTo(moves);
    }

    /// <summary>Starts or stops the replay; at the end it starts again from the beginning.</summary>
    [RelayCommand(CanExecute = nameof(HasGames))]
    private void Play()
    {
        if (!IsPlaying && Position == Length)
        {
            GoTo(0);
        }

        IsPlaying = !IsPlaying;
        _nextMove = default;
    }

    partial void OnSpeedChanged(int value) => _nextMove = default;

    /// <summary>Makes the next move of a running replay when it is time.</summary>
    public void Tick(DateTime utcNow)
    {
        if (!IsPlaying)
        {
            return;
        }

        if (_nextMove != default && utcNow >= _nextMove)
        {
            GoTo(Position + 1);
            _nextMove = default;
        }

        if (_nextMove == default)
        {
            _nextMove = utcNow.AddSeconds(SecondsPerMove[Math.Clamp(Speed, 0, SecondsPerMove.Length - 1)]);
        }
    }

    [RelayCommand(CanExecute = nameof(HasGames))]
    private void CopyMoves() => Copy(string.Join(Environment.NewLine, Games.Select(g => g.Transcript)), "the moves");

    [RelayCommand(CanExecute = nameof(HasGames))]
    private void CopyGgf() => Copy(GgfText, "the match as GGF");

    [RelayCommand(CanExecute = nameof(HasGames))]
    private void Save()
    {
        if (ChooseFile?.Invoke($"{_fileName}.ggf") is not { } path)
        {
            return;
        }

        try
        {
            File.WriteAllText(path, GgfText + Environment.NewLine);
            Message = $"Saved to {path}.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Message = $"Could not save the match: {ex.Message}";
        }
    }

    [RelayCommand]
    private void OpenSite()
    {
        if (Page is { } page)
        {
            OpenPage?.Invoke(page);
        }
    }

    private string GgfText => string.Join(Environment.NewLine, Games.Select(g => g.Ggf));

    private void Copy(string text, string what) =>
        Message = SetClipboard?.Invoke(text) is { } error ? $"Could not copy: {error}" : $"Copied {what}.";

    private static GgsReplay Try(Func<IEnumerable<ReplayGame>> games)
    {
        try
        {
            ReplayGame[] read = [.. games()];
            return read.Length > 0 ? new GgsReplay(read) : GgsReplay.Fail("No moves were played.");
        }
        catch (FormatException ex)
        {
            return GgsReplay.Fail(ex.Message);
        }
    }

    private static string DetailsOf(GgsMatchResult match)
    {
        var row = new ResultRow(match);
        return Join(row.Type, row.RatedText, row.RatingText.Length > 0 ? $"rating {row.RatingText}" : "", $"{match.Login} {row.Outcome} {row.ResultText}".Replace("  ", " ", StringComparison.Ordinal), row.Ending, row.TimeText);
    }

    private static string Ending(ReplayGame game, GgsGameResult result)
    {
        string text = ResultRow.EndingOf(result);
        return "game over, " + (game.BlackResult is { } black
            ? $"{(black > 0 ? game.Black.Name : game.White.Name)} won by {Math.Abs(black).ToString("0.#", CultureInfo.CurrentCulture)}" : "no result")
            + (text.Length > 0 ? $", {text}" : "");
    }

    private static string Join(params string[] parts) => string.Join(" · ", parts.Where(p => p.Length > 0));
}
