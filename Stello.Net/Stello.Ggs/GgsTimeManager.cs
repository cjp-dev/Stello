using Stello.Engine;

namespace Stello.Ggs;

/// <summary>
/// Turns the clock GGS reports into the time the engine may share over the rest of the game. The margins follow
/// Edax's GGS client (keep 10 s above a minute, 2 s above 10 s) so that network delays and the server's own clock
/// never run Stello out of time; an increment adds most of what it will give over the remaining moves.
/// </summary>
public static class GgsTimeManager
{
    /// <summary>The least time a search is given.</summary>
    public static readonly TimeSpan Minimum = TimeSpan.FromMilliseconds(300);

    public static TimeSpan TimeLeft(GgsClock clock, Board board)
    {
        TimeSpan left = clock.Initial.Time;
        if (left <= TimeSpan.Zero)
        {
            // The initial time is used up: GGS runs the extension time (Othello: a soft timeout loses minimally).
            left = clock.Extension.Time;
        }

        if (left > TimeSpan.FromSeconds(60))
        {
            left -= TimeSpan.FromSeconds(10);
        }
        else if (left > TimeSpan.FromSeconds(10))
        {
            left -= TimeSpan.FromSeconds(2);
        }
        else
        {
            left -= left * 0.2;
        }

        GgsClockPeriod increment = clock.Increment;
        if (increment.Time > TimeSpan.Zero && increment.Moves > 0)
        {
            // About half of the empty squares are ours to fill; count 80 % of the increment they will add.
            int ownMoves = (board.EmptyCount + 1) / 2;
            left += increment.Time * (0.8 * ownMoves / increment.Moves);
        }

        return left < Minimum ? Minimum : left;
    }
}
