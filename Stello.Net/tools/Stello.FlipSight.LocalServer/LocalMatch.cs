using System.Text.Json.Nodes;
using Stello.Engine;

namespace Stello.FlipSight.LocalServer;

/// <summary>A bot of the local server: one that connected with a token, or one the server plays itself.</summary>
internal sealed class LocalBot(int id, string name, bool isBuiltIn)
{
    public int Id { get; } = id;

    public string Name { get; } = name;

    public bool IsBuiltIn { get; } = isBuiltIn;

    public double Rating { get; set; } = 1500;

    private double? _longRating;

    /// <summary>The rating in matches of more than a minute.</summary>
    public double LongRating { get => _longRating ?? Rating + 100; set => _longRating = value; }

    public JsonObject? Environment { get; set; }

    /// <summary>The lines for the open stream; null without one.</summary>
    public System.Threading.Channels.Channel<string>? Stream { get; set; }

    /// <summary>When the stream was opened.</summary>
    public long OpenedMs { get; set; }

    /// <summary>When the stream was lost.</summary>
    public long LostMs { get; set; }

    public List<(long UpdatedMs, string Line)> Records { get; } = [];

    public bool Practice => Environment?["practice"]?.GetValue<bool>() == true;

    public bool IsOnline => IsBuiltIn || (Stream is not null && Environment?["threads_total"]?.GetValue<int>() is >= 1 and <= 8);

    /// <summary>The stream is open; the real site wants the number of threads too.</summary>
    public bool IsConnected => IsBuiltIn || Stream is not null;
}

/// <summary>A game as it stands after a number of moves.</summary>
internal sealed record LegState(Board Board, Player Turn, IReadOnlyList<(Player Mover, Move Move, double? Eval, long AtMs)> History, double Black, double White, long TurnStartedMs, long Revision)
{
    public double ClockOf(Player player) => player == Player.Black ? Black : White;
}

internal sealed class LocalLeg(LegState start, int blackParticipant)
{
    public LegState Now { get; set; } = start;

    /// <summary>What the opponent of the last mover sees while this game waits for the other one.</summary>
    public (int Participant, LegState Seen)? Hidden { get; set; }

    public int BlackParticipant { get; } = blackParticipant;

    public string Status { get; set; } = "active";

    public (int Black, int White)? Judged { get; set; }

    /// <summary>The moves each participant has been told.</summary>
    public int[] Told { get; } = [0, 0];

    public bool IsActive => Status == "active";

    public int ToMove => Now.Turn == Player.Black ? BlackParticipant : 1 - BlackParticipant;

    public LegState SeenBy(int participant) => Hidden is var (hidden, seen) && hidden == participant ? seen : Now;

    public (int Black, int White) Score
    {
        get
        {
            if (Judged is { } judged)
            {
                return judged;
            }

            int black = Now.Board.Count(Player.Black), white = Now.Board.Count(Player.White), empty = 64 - black - white;
            return Status != "finished" || black == white ? (black, white) : black > white ? (black + empty, white) : (black, white + empty);
        }
    }
}

internal sealed class LocalMatch
{
    public required int Id { get; init; }

    /// <summary>Null for a person.</summary>
    public required LocalBot?[] Players { get; init; }

    public required IReadOnlyList<Move> Opening { get; init; }

    public string Mode { get; init; } = "std";

    public double Seconds { get; init; }

    public bool Automatic { get; init; }

    public bool Rated { get; init; }

    public long ExpiresMs { get; init; }

    public string Status { get; set; } = "pending";

    public List<LocalLeg> Legs { get; } = [];

    public long Revision { get; set; }

    public long StartedMs { get; set; }

    public long FinishedMs { get; set; }

    /// <summary>When a skipped event is made up for; the real site does so within a few seconds.</summary>
    public long? ResendMs { get; set; }

    public string? FinishReason { get; set; }

    public int? Winner { get; set; }

    public int[] Totals { get; } = [0, 0];

    public double?[] Before { get; } = [null, null];

    public double?[] After { get; } = [null, null];

    public int Round { get; init; } = 1;

    public string RoomCreatedAt { get; init; } = "2026-12-29 12:00:00";

    public bool IsHuman => Id < 0;

    public JsonObject ToJson(int participant, bool withRecord = false)
    {
        var json = new JsonObject
        {
            ["id"] = Id,
            ["bot_a"] = Players[0]?.Id ?? 0,
            ["bot_b"] = Players[1]?.Id ?? 0,
            ["game_mode"] = Mode,
            ["time_limit_sec"] = Seconds,
            ["status"] = Status,
            ["auto"] = Automatic,
            ["ranked"] = Rated,
            ["expires_ms"] = ExpiresMs,
            ["rating_before"] = new JsonArray([.. Before.Select(r => (JsonNode?)r)]),
            ["rating_after"] = new JsonArray([.. After.Select(r => (JsonNode?)r)]),
            ["state"] = Legs.Count == 0 ? null : State(participant),
        };
        if (IsHuman)
        {
            json["kind"] = "human";
            json["room_id"] = -Id;
            json["round_no"] = Round;
            json["room_created_at"] = RoomCreatedAt;
        }

        if (withRecord)
        {
            json["record"] = Record(participant);
        }

        return json;
    }

    public JsonObject Record(int participant)
    {
        LocalBot? me = Players[participant], other = Players[1 - participant];
        string result = Status == "aborted" ? "void" : Winner is null ? "draw" : Winner == participant ? "win" : "loss";
        return new JsonObject
        {
            ["format"] = 1,
            ["kind"] = IsHuman ? "human" : "bot",
            ["id"] = Math.Abs(Id),
            ["url"] = $"http://localhost/flipsight/lab/{Math.Abs(Id)}",
            ["game_mode"] = Mode,
            ["opening_mode"] = IsHuman ? "xot" : "random12",
            ["board_size"] = 8,
            ["time_limit_sec"] = Seconds,
            ["auto"] = Automatic,
            ["ranked"] = Rated,
            ["rating_applied"] = Rated && Status == "finished",
            ["status"] = Status,
            ["finish_reason"] = FinishReason,
            ["result"] = result,
            ["started_ms"] = IsHuman ? null : StartedMs,
            ["finished_ms"] = FinishedMs,
            ["updated_ms"] = FinishedMs,
            ["me"] = new JsonObject { ["bot_id"] = me?.Id, ["name"] = me?.Name, ["rating_before"] = Before[participant], ["rating_after"] = After[participant] },
            ["opponent"] = other is null
                ? new JsonObject { ["kind"] = "human", ["player_id"] = "someone", ["name"] = "Someone" }
                : new JsonObject { ["kind"] = "bot", ["bot_id"] = other.Id, ["builtin"] = other.IsBuiltIn, ["name"] = other.Name, ["rating_before"] = Before[1 - participant], ["rating_after"] = After[1 - participant] },
            ["discs"] = new JsonArray(Totals[participant], Totals[1 - participant]),
            ["opening"] = string.Concat(Opening.Select(Short)),
            ["legs"] = new JsonArray([.. Legs.Select(leg => (JsonNode)new JsonObject
            {
                ["my_color"] = leg.BlackParticipant == participant ? "B" : "W",
                ["status"] = leg.Status,
                ["discs"] = new JsonArray(leg.Now.Board.Count(Player.Black), leg.Now.Board.Count(Player.White)),
                ["result_discs"] = leg.Judged is var (b, w) ? new JsonArray(b, w) : null,
                ["moves"] = string.Concat(leg.Now.History.Select(m => Short(m.Move))),
                ["evals"] = new JsonArray([.. leg.Now.History.Select(m => (JsonNode?)m.Eval)]),
            })]),
        };
    }

    private JsonObject State(int participant) => new()
    {
        ["version"] = 1,
        ["status"] = Status == "running" ? "active" : Status,
        ["game_mode"] = Mode,
        ["board_size"] = 8,
        ["blocked_squares"] = new JsonArray(),
        ["time_limit_sec"] = Seconds,
        ["revision"] = Revision,
        ["opening_moves"] = new JsonArray([.. (IsHuman ? [] : Opening).Select(m => (JsonNode)Number(m))]),
        ["totals"] = new JsonArray(Totals[0], Totals[1]),
        ["winner"] = Winner,
        ["finish_reason"] = FinishReason,
        ["started_ms"] = StartedMs,
        ["legs"] = new JsonArray([.. Legs.Select(leg => (JsonNode)LegJson(leg, leg.SeenBy(participant), participant))]),
    };

    private JsonObject LegJson(LocalLeg leg, LegState seen, int participant)
    {
        var json = new JsonObject
        {
            ["board"] = new JsonArray([.. Enumerable.Range(0, 64).Select(i => (JsonNode)(seen.Board[new Square(i)] switch { Player.Black => 1, Player.White => 2, _ => 0 }))]),
            ["turn"] = seen.Turn == Player.Black ? 1 : 2,
            ["black_participant"] = leg.BlackParticipant,
            ["clocks_ms"] = new JsonArray(Math.Round(seen.Black), Math.Round(seen.White)),
            ["turn_started_ms"] = seen.TurnStartedMs,
            ["revision"] = seen.Revision,
            ["status"] = leg.Status,
            ["discs"] = new JsonArray(seen.Board.Count(Player.Black), seen.Board.Count(Player.White)),
            // Whole matches carry no evaluations here, so that Stello has to read them where everyone sees them.
            ["history"] = new JsonArray([.. seen.History.Select(m =>
            {
                var move = new JsonObject { ["color"] = m.Mover == Player.Black ? 1 : 2, ["move"] = Number(m.Move), ["at_ms"] = m.AtMs };
                if (participant < 0 && m.Eval is double eval)
                {
                    move["eval"] = eval;
                }

                return (JsonNode)move;
            })]),
        };
        if (leg.Judged is var (b, w))
        {
            json["result_discs"] = new JsonArray(b, w);
        }

        return json;
    }

    public static int Number(Move move) => move.Square?.Index ?? -1;

    private static string Short(Move move) => move.Square?.ToString() ?? "pa";
}
