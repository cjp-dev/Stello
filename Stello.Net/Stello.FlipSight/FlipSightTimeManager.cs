using Stello.Engine;

namespace Stello.FlipSight;

/// <summary>
/// Turns the clock of a FlipSight game into the time the engine may share over the rest of the game. A match against a bot
/// gives 60 seconds for 26 moves, and the site's clock also runs while a move travels there and back. That loss is measured,
/// and kept back for every move still to come. The idea and the numbers follow kuroobi's FlipSight bot.
/// </summary>
public sealed class FlipSightTimeManager
{
    /// <summary>Never used.</summary>
    public static readonly TimeSpan Reserve = TimeSpan.FromSeconds(2);

    /// <summary>The least that is kept back for each later move. On the real site a move lost 0.28 seconds.</summary>
    public static readonly TimeSpan LeastLoss = TimeSpan.FromSeconds(0.3);

    private static readonly TimeSpan MostLoss = TimeSpan.FromSeconds(5);

    private double _loss = 0.4;

    /// <summary>The time a move has lost on average, apart from the search.</summary>
    public TimeSpan Loss => TimeSpan.FromSeconds(_loss);

    /// <summary>A move cost this much of the clock although its search took only <paramref name="search"/>.</summary>
    public void Measure(TimeSpan used, TimeSpan search)
    {
        double lost = Math.Clamp((used - search).TotalSeconds, 0, MostLoss.TotalSeconds);
        _loss = (0.8 * _loss) + (0.2 * lost);
    }

    /// <param name="left">On Stello's clock now.</param>
    public TimeSpan TimeLeft(TimeSpan left, Board board)
    {
        int laterMoves = Math.Max(0, ((board.EmptyCount + 1) / 2) - 1);
        TimeSpan perMove = TimeSpan.FromSeconds(Math.Max(LeastLoss.TotalSeconds, _loss * 1.1));
        TimeSpan time = left - Reserve - (perMove * laterMoves);
        // When it gets tight, a small part of what is left: better a quick move than none.
        TimeSpan least = left > TimeSpan.Zero ? left * 0.05 : TimeSpan.Zero;
        least = TimeSpan.FromMilliseconds(Math.Clamp(least.TotalMilliseconds, 20, 300));
        return time > least ? time : least;
    }
}
