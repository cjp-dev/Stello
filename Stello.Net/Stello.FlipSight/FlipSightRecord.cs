using System.Text.Json;
using Stello.Engine;
using Stello.Ggs;

namespace Stello.FlipSight;

/// <summary>A game in a record.</summary>
/// <param name="StelloIsBlack">Stello's colour.</param>
/// <param name="Result">Stello's result in discs, with the empty squares for the winner.</param>
/// <param name="Status"><c>finished</c>, <c>timeout</c> or <c>stopped</c>.</param>
/// <param name="Moves">The moves after the opening, two characters each; <c>pa</c> is a pass.</param>
/// <param name="Evals">What each player sent with a move, from the player's own side; empty if nobody sent any.</param>
public sealed record FlipSightRecordGame(bool StelloIsBlack, int Result, string Status, string Moves, IReadOnlyList<double?> Evals)
{
    /// <summary>Who made each move, <c>B</c> or <c>W</c>.</summary>
    public string Colors { get; init; } = "";

    /// <summary>The time each move took; null when not known.</summary>
    public IReadOnlyList<TimeSpan?> Used { get; init; } = [];

    /// <summary>The player's clock after each move.</summary>
    public IReadOnlyList<TimeSpan?> Left { get; init; } = [];
}

/// <summary>The site's record of a finished match, seen from Stello's side: a line of the Results page.</summary>
/// <param name="IsHuman">One game against a person; otherwise two against a bot. The site numbers them separately.</param>
/// <param name="Outcome"><c>win</c>, <c>loss</c>, <c>draw</c> or <c>void</c> (a technical failure; it doesn't count).</param>
/// <param name="Discs">Stello's and the opponent's discs, over both games.</param>
/// <param name="UpdatedMs">When the record last changed (Unix, ms).</param>
public sealed record FlipSightRecord(
    long Id,
    bool IsHuman,
    string Outcome,
    DateTime Time,
    long UpdatedMs,
    string Opponent,
    (int Stello, int Opponent)? Discs,
    IReadOnlyList<FlipSightRecordGame> Games)
{
    /// <summary>The time of each side in a normal match; the site also makes automatic ones of 3 minutes, with a rating of their own.</summary>
    public static readonly TimeSpan UsualTime = TimeSpan.FromMinutes(1);

    /// <summary>The number of Stello's bot on the site.</summary>
    public long? Bot { get; init; }

    public long? OpponentBot { get; init; }

    public bool OpponentIsBuiltIn { get; init; }

    public double? OpponentRating { get; init; }

    public double? RatingBefore { get; init; }

    public double? RatingAfter { get; init; }

    /// <summary>The result changed the ratings.</summary>
    public bool IsRated { get; init; }

    public bool IsAutomatic { get; init; }

    public TimeSpan TimeLimit { get; init; }

    /// <summary><c>discs</c>, <c>timeout</c>, <c>double_timeout</c>, <c>disconnect</c>, <c>no_first_move</c>, <c>technical</c>, …</summary>
    public string? FinishReason { get; init; }

    /// <summary>The page that replays it.</summary>
    public string? Url { get; init; }

    /// <summary>The moves before the two games part.</summary>
    public string Opening { get; init; } = "";

    /// <summary>The game: <c>std</c>, or a variant such as <c>anti</c>.</summary>
    public string Mode { get; init; } = "std";

    /// <summary>Stello's lead in discs over both games.</summary>
    public int? Difference => Discs is var (mine, theirs) ? mine - theirs : null;

    public bool IsVoid => Outcome == "void";

    /// <summary>The games to go through move by move, the opening included.</summary>
    /// <param name="stello">Stello's name on the site.</param>
    /// <exception cref="FormatException">They can't be shown: a variant, or moves that don't fit.</exception>
    public IReadOnlyList<ReplayGame> Replay(string stello)
    {
        if (Mode != "std")
        {
            throw new FormatException("Only standard Othello can be shown.");
        }

        return [.. Games.Select(game => Replay(game, stello))];
    }

    private ReplayGame Replay(FlipSightRecordGame game, string stello)
    {
        var moves = new List<ReplayMove>();
        Board board = Board.Initial;
        Player mover = Player.Black;
        Add(Opening, "", null);
        Add(game.Moves, game.Colors, game);

        GgsPlayer me = new(stello, RatingBefore ?? 0), other = new(Opponent, OpponentRating ?? 0);
        GgsClock clock = GgsClock.Of(TimeLimit);
        return new ReplayGame(game.StelloIsBlack ? me : other, game.StelloIsBlack ? other : me, "8", Board.Initial, Player.Black, moves)
        {
            Place = "FlipSight",
            Date = GgfWriter.DateText(Time),
            BlackClock = clock,
            WhiteClock = clock,
            BlackResult = IsVoid || game.Status == "stopped" ? null : game.StelloIsBlack ? game.Result : -game.Result,
            Ending = game.Status switch { "finished" => GgsEnding.PlayedOut, "timeout" => GgsEnding.OutOfTime, _ => GgsEnding.BrokenOff },
        };

        void Add(string text, string colors, FlipSightRecordGame? times)
        {
            for (int i = 0; i < text.Length / 2; i++)
            {
                string name = text.Substring(2 * i, 2);
                if (!GgsMove.TryParse(name, out GgsMove move))
                {
                    throw new FormatException($"Move '{name}' can't be read.");
                }

                mover = colors.ElementAtOrDefault(i) switch
                {
                    'B' => Player.Black,
                    'W' => Player.White,
                    // The site notes a pass as a move of its own, except in an opening.
                    _ => move.Move.Square is { } s && !board.IsLegal(mover, s) ? mover.Opponent() : mover,
                };
                moves.Add(new ReplayMove(mover, move.Move, times?.Evals.ElementAtOrDefault(i), times?.Used.ElementAtOrDefault(i)?.TotalSeconds,
                    times?.Left.ElementAtOrDefault(i), IsOpening: times is null));
                if (move.Move.Square is { } square && board.IsLegal(mover, square))
                {
                    board = board.Play(mover, square);
                }

                mover = mover.Opponent();
            }
        }
    }

    /// <summary>Reads a line of the site's records; null if it isn't one Stello knows.</summary>
    public static FlipSightRecord? Parse(string line)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(line);
            return From(document.RootElement);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static FlipSightRecord? From(JsonElement record)
    {
        if (record.Integer("id") is not long id || record.Text("result") is not { } outcome || record.Get("legs") is null)
        {
            return null;
        }

        JsonElement? me = record.Get("me"), opponent = record.Get("opponent");
        bool human = record.Text("kind") == "human";
        long updated = record.Integer("updated_ms") ?? record.Integer("finished_ms") ?? 0;
        IReadOnlyList<JsonElement> discs = record.Items("discs");
        return new FlipSightRecord(
            id,
            human,
            outcome,
            DateTimeOffset.FromUnixTimeMilliseconds(record.Integer("finished_ms") ?? updated).UtcDateTime,
            updated,
            opponent?.Text("name") ?? (human ? "a guest" : $"Bot {opponent?.Integer("bot_id")}"),
            discs.Count == 2 && discs[0].AsInteger() is long mine && discs[1].AsInteger() is long theirs ? ((int)mine, (int)theirs) : null,
            [.. record.Items("legs").Select(GameFrom)])
        {
            Bot = me?.Integer("bot_id"),
            OpponentBot = opponent?.Integer("bot_id"),
            OpponentIsBuiltIn = opponent?.Bool("builtin") == true,
            OpponentRating = opponent?.Number("rating_before"),
            RatingBefore = me?.Number("rating_before"),
            RatingAfter = me?.Number("rating_after"),
            IsRated = record.Bool("rating_applied") == true,
            IsAutomatic = record.Bool("auto") == true,
            TimeLimit = TimeSpan.FromSeconds(record.Number("time_limit_sec") ?? 60),
            FinishReason = record.Text("finish_reason"),
            Url = record.Text("url"),
            Opening = record.Text("opening") ?? "",
            Mode = record.Text("game_mode") ?? "std",
        };
    }

    private static FlipSightRecordGame GameFrom(JsonElement leg)
    {
        bool black = leg.Text("my_color") == "B";
        string status = leg.Text("status") ?? "";
        IReadOnlyList<JsonElement> result = leg.Items("result_discs");
        bool judged = result.Count == 2;
        long[] discs = [.. (judged ? result : leg.Items("discs")).Select(d => d.AsInteger() ?? 0)];
        long difference = discs.Length == 2 ? discs[0] - discs[1] : 0;
        if (!judged && status == "finished" && discs.Length == 2)
        {
            difference += Math.Sign(difference) * Math.Max(0, 64 - discs[0] - discs[1]);
        }

        return new FlipSightRecordGame(black, (int)(black ? difference : -difference), status, leg.Text("moves") ?? "",
            [.. leg.Items("evals").Select(e => e.ValueKind == JsonValueKind.Number ? e.GetDouble() : (double?)null)])
        {
            Colors = leg.Text("colors") ?? "",
            Used = Times("used_ms"),
            Left = Times("left_ms"),
        };

        IReadOnlyList<TimeSpan?> Times(string name) =>
            [.. leg.Items(name).Select(t => t.ValueKind == JsonValueKind.Number ? TimeSpan.FromMilliseconds(t.GetDouble()) : (TimeSpan?)null)];
    }
}
