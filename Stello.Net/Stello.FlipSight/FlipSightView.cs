using Stello.Ggs;

namespace Stello.FlipSight;

public enum FlipSightStatus
{
    Disconnected,
    Connecting,
    Online,

    /// <summary>The connection was lost; Stello tries again.</summary>
    Reconnecting,

    /// <summary>The site doesn't know the token (any more).</summary>
    Refused,
}

/// <summary>A match as the bot knows it, for the display.</summary>
/// <param name="Games">
/// Two against a bot, one against a person. They have the form of GGS games, so that the same boards and graphs show them.
/// </param>
/// <param name="Outcome">Null while the match runs; then <c>win</c>, <c>loss</c>, <c>draw</c>, <c>aborted</c>, or an empty text if it isn't known.</param>
/// <param name="Result">Stello's lead in discs over all games of a match that has ended.</param>
public sealed record FlipSightMatchView(
    long Id,
    string Opponent,
    double? OpponentRating,
    bool IsAutomatic,
    bool IsRated,
    TimeSpan TimeLimit,
    DateTime StartedUtc,
    IReadOnlyList<GgsGameView> Games,
    string? Outcome = null,
    int? Result = null,
    string? FinishReason = null)
{
    public bool IsHuman => Id < 0;

    public bool IsOver => Outcome is not null;
}

/// <summary>A challenge of Stello's that has no answer yet.</summary>
public sealed record FlipSightOutstanding(long MatchId, long Bot, string Name, DateTime SentUtc);
