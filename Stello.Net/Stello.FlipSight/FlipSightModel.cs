using System.Text.Json;
using Stello.Engine;

namespace Stello.FlipSight;

/// <summary>A bot as the site describes it: Stello's own, or one of the public list.</summary>
/// <param name="Rating">In matches of 1 minute a side.</param>
/// <param name="Threads">Threads for both games of a match together, as the bot reported them.</param>
/// <param name="IsBuiltIn">One of FlipSight's own bots: the site itself plays its moves.</param>
/// <param name="MaxGames">How many matches the bot plays at once (set on the site).</param>
/// <param name="IsPaused">The owner has paused its matches on the site.</param>
public sealed record FlipSightBotInfo(
    long Id,
    string Name,
    double? Rating,
    bool IsOnline,
    bool IsBuiltIn,
    int? Threads,
    int? MaxGames,
    int GamesNow,
    bool PlaysStandard,
    bool TakesChallenges,
    bool IsPaused,
    string? Processor)
{
    /// <summary>The standard deviation of the rating.</summary>
    public double? Deviation { get; init; }

    /// <summary>The rating in automatic matches of 3 minutes a side, which the site keeps apart; null when it gives none.</summary>
    public double? LongRating { get; init; }

    /// <summary>The standard deviation of <see cref="LongRating"/>.</summary>
    public double? LongDeviation { get; init; }

    public int? Wins { get; init; }

    public int? Losses { get; init; }

    public int? Draws { get; init; }

    /// <summary>The site matches the bot with others by itself.</summary>
    public bool AutoMatch { get; init; }

    public string? Owner { get; init; }

    /// <summary>What the owner wrote about it.</summary>
    public string? About { get; init; }

    public bool IsBusy => MaxGames is int max && GamesNow >= max;

    /// <summary>The rating that counts in a match.</summary>
    public double? RatingIn(FlipSightMatch match) => match.HasLongRating ? LongRating ?? Rating : Rating;

    /// <summary>With what only the public list has, or has newer.</summary>
    internal FlipSightBotInfo With(FlipSightBotInfo listed) => this with
    {
        Rating = listed.Rating ?? Rating,
        LongRating = listed.LongRating ?? LongRating,
        LongDeviation = listed.LongDeviation ?? LongDeviation,
        IsPaused = listed.IsPaused,
    };

    internal static FlipSightBotInfo? From(JsonElement bot)
    {
        if (bot.Integer("id") is not long id || bot.Bool("deleted") == true)
        {
            return null;
        }

        JsonElement? rating = bot.Get("rating"), longRating = bot.Get("variant_ratings")?.Get("std3"), env = bot.Get("env") ?? bot.Get("environment");
        return new FlipSightBotInfo(
            id,
            bot.Text("name") ?? $"Bot {id}",
            rating?.Number("rating"),
            bot.Bool("online") == true && bot.Bool("disabled") != true,
            bot.Bool("is_builtin") == true,
            (int?)env?.Integer("threads_total"),
            (int?)bot.Integer("max_games"),
            (int)(bot.Integer("games_now") ?? 0),
            bot.Items("supported_games").Any(g => g.ValueKind == JsonValueKind.String && g.GetString() == "std"),
            bot.Bool("accept_bot_challenges") != false,
            bot.Bool("match_paused") == true,
            env?.Text("cpu"))
        {
            Deviation = rating?.Number("rd"),
            LongRating = longRating?.Number("rating"),
            LongDeviation = longRating?.Number("rd"),
            Wins = (int?)rating?.Integer("wins"),
            Losses = (int?)rating?.Integer("losses"),
            Draws = (int?)rating?.Integer("draws"),
            AutoMatch = bot.Bool("auto_match") == true,
            Owner = bot.Text("owner_name"),
            About = bot.Text("bio"),
        };
    }
}

/// <summary>A move of a game.</summary>
/// <param name="Eval">What the mover sent with it, in discs from the mover's side.</param>
public sealed record FlipSightMove(Player Mover, Move Move, double? Eval);

/// <summary>One of the two games of a match against a bot, or the only one against a person.</summary>
/// <param name="BlackParticipant">0 or 1: who plays Black.</param>
/// <param name="Clocks">The times left of Black and White at the start of the turn.</param>
/// <param name="TurnStartedMs">When the turn started, by the site's clock.</param>
/// <param name="Revision">The number of the position; a move is sent for one.</param>
/// <param name="ResultDiscs">The score of a game lost on time, instead of the discs on the board.</param>
public sealed record FlipSightLeg(
    Board Board,
    Player Turn,
    int BlackParticipant,
    (TimeSpan Black, TimeSpan White) Clocks,
    long TurnStartedMs,
    long Revision,
    string Status,
    IReadOnlyList<FlipSightMove> History,
    (int Black, int White)? ResultDiscs)
{
    public bool IsActive => Status is "active" or "running" or "playing";

    public Player ColorOf(int participant) => participant == BlackParticipant ? Player.Black : Player.White;

    public TimeSpan ClockOf(Player player) => player == Player.Black ? Clocks.Black : Clocks.White;

    /// <summary>Black's result in discs; the empty squares of a finished game go to the winner.</summary>
    public int BlackResult
    {
        get
        {
            if (ResultDiscs is var (b, w))
            {
                return b - w;
            }

            int difference = Board.Count(Player.Black) - Board.Count(Player.White);
            return Board.IsGameOver ? difference + (Math.Sign(difference) * Board.EmptyCount) : difference;
        }
    }

    internal static FlipSightLeg? From(JsonElement leg, int index)
    {
        ulong black = 0, white = 0;
        IReadOnlyList<JsonElement> squares = leg.Items("board");
        if (squares.Count != 64 || PlayerOf(leg.Integer("turn")) is not { } turn)
        {
            return null;
        }

        for (int i = 0; i < 64; i++)
        {
            switch (squares[i].AsInteger())
            {
                case 1:
                    black |= 1UL << i;
                    break;
                case 2:
                    white |= 1UL << i;
                    break;
                case 0:
                    break;
                default:
                    return null;
            }
        }

        var history = new List<FlipSightMove>();
        foreach (JsonElement move in leg.Items("history"))
        {
            if (PlayerOf(move.Integer("color")) is not { } mover || MoveOf(move.Integer("move")) is not { } played)
            {
                return null;
            }

            history.Add(new FlipSightMove(mover, played, move.Number("eval")));
        }

        IReadOnlyList<JsonElement> clocks = leg.Items("clocks_ms"), result = leg.Items("result_discs");
        return new FlipSightLeg(
            new Board(black, white),
            turn,
            // Participant 0 is Black in the first game and White in the second.
            (int)(leg.Integer("black_participant") ?? index),
            ClocksOf(clocks) ?? default,
            leg.Integer("turn_started_ms") ?? 0,
            leg.Integer("revision") ?? 0,
            leg.Text("status") ?? "",
            history,
            result.Count == 2 && result[0].AsInteger() is long b && result[1].AsInteger() is long w ? ((int)b, (int)w) : null);
    }

    internal static Player? PlayerOf(long? color) => color switch { 1 => Player.Black, 2 => Player.White, _ => null };

    /// <summary>a1 = 0, b1 = 1, …, h8 = 63, as Stello's squares; -1 is a pass.</summary>
    internal static Move? MoveOf(long? square) => square switch
    {
        -1 => Move.Pass,
        >= 0 and < 64 => new Move(new Square((int)square.Value)),
        _ => null,
    };

    internal static (TimeSpan, TimeSpan)? ClocksOf(IReadOnlyList<JsonElement> clocks) =>
        clocks.Count == 2 && clocks[0].AsNumber() is double black && clocks[1].AsNumber() is double white
            ? (TimeSpan.FromMilliseconds(black), TimeSpan.FromMilliseconds(white)) : null;
}

/// <summary>A match Stello is in, or is asked to play.</summary>
/// <param name="Id">Negative for a game against a person.</param>
/// <param name="BotA">Participant 0; 0 for a person.</param>
/// <param name="Status"><c>pending</c>, <c>running</c>, <c>finished</c>, <c>aborted</c>, <c>rejected</c> or <c>expired</c>.</param>
/// <param name="Legs">Empty until the match runs, and for games Stello can't play.</param>
/// <param name="Opening">The random moves before a match against a bot, the same in both games.</param>
/// <param name="RecordJson">The site's record of a match that has ended, as it came.</param>
public sealed record FlipSightMatch(
    long Id,
    long BotA,
    long BotB,
    string Mode,
    string Status,
    IReadOnlyList<FlipSightLeg> Legs,
    IReadOnlyList<Move> Opening,
    long Revision,
    string? RecordJson)
{
    /// <summary>The site made the match by itself.</summary>
    public bool IsAutomatic { get; init; }

    public bool IsRated { get; init; }

    public TimeSpan TimeLimit { get; init; }

    public long? RoundNumber { get; init; }

    public string? RoomCreatedAt { get; init; }

    public string? FinishReason { get; init; }

    /// <summary>The winning participant; null for a draw and while the match runs.</summary>
    public int? Winner { get; init; }

    public bool IsHuman => Id < 0;

    /// <summary>It counts for the rating of matches of 3 minutes, not for the usual one.</summary>
    public bool HasLongRating => !IsHuman && TimeLimit > FlipSightRecord.UsualTime;

    public bool IsPending => Status == "pending";

    public bool IsRunning => Status == "running";

    public bool IsOver => !IsPending && !IsRunning;

    public bool IsStandard => Mode is "std" or "";

    /// <summary>0 or 1, or null if the bot isn't in it.</summary>
    public int? ParticipantOf(long bot) => BotA == bot ? 0 : BotB == bot ? 1 : null;

    public long Opponent(long bot) => BotA == bot ? BotB : BotA;

    internal static FlipSightMatch? From(JsonElement match)
    {
        if (match.Integer("id") is not long id || id == 0 || match.Text("status") is not { } status)
        {
            return null;
        }

        JsonElement? state = match.Get("state");
        string mode = state?.Text("game_mode") ?? match.Text("game_mode") ?? "std";
        bool playable = mode == "std" && (state?.Integer("board_size") ?? 8) == 8 && state?.Items("blocked_squares").Count is null or 0;
        IReadOnlyList<JsonElement> games = playable ? state?.Items("legs") ?? [] : [];
        FlipSightLeg[] legs = [.. games.Select(FlipSightLeg.From).OfType<FlipSightLeg>()];
        return new FlipSightMatch(
            id,
            match.Integer("bot_a") ?? 0,
            match.Integer("bot_b") ?? 0,
            mode,
            status,
            // Half a match can't be played, so one unreadable game drops both.
            legs.Length == games.Count ? legs : [],
            [.. (state?.Items("opening_moves") ?? []).Select(m => FlipSightLeg.MoveOf(m.AsInteger())).OfType<Move>()],
            state?.Integer("revision") ?? -1,
            match.Get("record")?.GetRawText())
        {
            IsAutomatic = match.Bool("auto") == true,
            IsRated = match.Bool("ranked") == true,
            TimeLimit = TimeSpan.FromSeconds(state?.Number("time_limit_sec") ?? match.Number("time_limit_sec") ?? 60),
            RoundNumber = match.Integer("round_no"),
            RoomCreatedAt = match.Text("room_created_at"),
            FinishReason = state?.Text("finish_reason"),
            Winner = (int?)state?.Integer("winner"),
        };
    }
}
