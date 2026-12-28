using System.Text.Json.Serialization;
using Stello.Engine;

namespace Stello.Ggs;

/// <summary>How a game ended.</summary>
public enum GgsEnding
{
    /// <summary>Not known: from <c>games.txt</c> or the server's history, which don't say.</summary>
    Unknown,

    PlayedOut,

    Resigned,

    /// <summary>The players agreed on the result (<c>score</c>).</summary>
    Agreed,

    /// <summary>Out of time, also of the extension: lost by 64.</summary>
    OutOfTime,

    /// <summary>Without a result.</summary>
    BrokenOff,
}

/// <summary>One game of a match, seen from Stello's side.</summary>
/// <param name="Black">Stello was Black; null when the colours were never set.</param>
/// <param name="Result">Stello's result in discs, or null without one.</param>
public sealed record GgsGameResult(bool? Black, double? Result, GgsEnding Ending)
{
    /// <summary>Who resigned or ran out of time.</summary>
    public string? By { get; init; }

    /// <summary>
    /// Who used the extension first. That player can't win any more: a won or drawn game counts as the smallest loss.
    /// </summary>
    public string? Extension { get; init; }

    /// <summary>The name of the GGF file in the games folder.</summary>
    public string? File { get; init; }
}

/// <summary>A match Stello played, seen from Stello's side: a line of the Results page.</summary>
/// <param name="Time">When it ended (UTC); for matches from <c>games.txt</c> when it started.</param>
/// <param name="Login">The login Stello played with.</param>
/// <param name="Type">The game type, e.g. <c>s8r20</c>, or <c>8k-3.5</c> with the komi.</param>
/// <param name="Result">Stello's result in discs, the average of a synchro match; null without one.</param>
public sealed record GgsMatchResult(DateTime Time, string Login, string Opponent, string Type, double? Result)
{
    /// <summary>Null when not known.</summary>
    public bool? Rated { get; init; }

    /// <summary>The number of a rated match in the server's archive, e.g. <c>.93715</c>.</summary>
    public string? ArchiveId { get; init; }

    /// <summary>The ratings before the match.</summary>
    public double? Rating { get; init; }

    public double? OpponentRating { get; init; }

    /// <summary>Stello's rating after a rated match, when the server told it.</summary>
    public double? NewRating { get; init; }

    public IReadOnlyList<GgsGameResult> Games { get; init; } = [];

    /// <summary>The rating it counts for (<c>8</c>, <c>8r</c>), or null for a type that can't be read.</summary>
    [JsonIgnore]
    public string? RatingKey => KeyOf(Type);

    /// <summary>The rating key of a type as the server's lists write it, with the komi and an end mark (<c>8k-3.5:l</c>).</summary>
    public static string? KeyOf(string type)
    {
        int end = type.AsSpan().IndexOfAny('+', '-', ':');
        return GgsMatchType.TryParse(end < 0 ? type : type[..end], out GgsMatchType parsed) ? parsed.RatingKey : null;
    }

    /// <summary>A line of the server's <c>history</c> as a result of <paramref name="login"/>.</summary>
    public static GgsMatchResult From(GgsHistoryGame game, string login)
    {
        bool first = game.First.Name == login;
        return new GgsMatchResult(game.Time, login, (first ? game.Second : game.First).Name, game.Type, first ? game.Result : -game.Result)
        {
            Rated = true,
            ArchiveId = game.Id,
            Rating = (first ? game.First : game.Second).Rating,
            OpponentRating = (first ? game.Second : game.First).Rating,
        };
    }

    internal static GgsGameResult From(GgsGame game, string login)
    {
        Player? color = game.ColorOf(login);
        double? result = game.BlackResult is double black && color is not null ? (color == Player.Black ? black : -black) : null;
        string? loser = result is null ? null : result < 0 ? login : game.Sides.FirstOrDefault(s => s.Player.Name != login)?.Player.Name;
        GgsEnding ending =
            result is null ? GgsEnding.BrokenOff
            : game.OutOfTime is not null ? GgsEnding.OutOfTime
            : game.Board.IsGameOver ? GgsEnding.PlayedOut
            // A resignation counts 64 discs before the komi is taken off.
            : Math.Abs(game.BlackResult!.Value + (game.Type.Komi ? game.Komi ?? 0 : 0)) == 64 ? GgsEnding.Resigned
            : GgsEnding.Agreed;
        return new GgsGameResult(color is null ? null : color == Player.Black, result, ending)
        {
            By = ending == GgsEnding.OutOfTime ? game.OutOfTime : ending == GgsEnding.Resigned ? loser : null,
            Extension = game.Extension,
        };
    }
}
