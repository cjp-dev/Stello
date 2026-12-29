using System.Text.Json;
using Stello.Engine;

namespace Stello.FlipSight;

/// <summary>A game in a record.</summary>
/// <param name="StelloIsBlack">Stello's colour.</param>
/// <param name="Result">Stello's result in discs, with the empty squares for the winner.</param>
/// <param name="Status"><c>finished</c>, <c>timeout</c> or <c>stopped</c>.</param>
/// <param name="Moves">The moves after the opening, two characters each; <c>pa</c> is a pass.</param>
/// <param name="Evals">What each player sent with a move, from the player's own side; empty if nobody sent any.</param>
public sealed record FlipSightRecordGame(bool StelloIsBlack, int Result, string Status, string Moves, IReadOnlyList<double?> Evals);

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

    /// <summary>Stello's lead in discs over both games.</summary>
    public int? Difference => Discs is var (mine, theirs) ? mine - theirs : null;

    public bool IsVoid => Outcome == "void";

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
            [.. leg.Items("evals").Select(e => e.ValueKind == JsonValueKind.Number ? e.GetDouble() : (double?)null)]);
    }
}
