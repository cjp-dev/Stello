using System.Globalization;
using System.Text;
using Stello.Engine;

namespace Stello.Ggs;

/// <summary>
/// Writes a game in GGF, the format of GGS's game archives (server Game::write_ggf), which NBoard and other Othello
/// programs read: <c>(;GM[Othello]PC[GGS/os]DT[…]PB[…]PW[…]RB[…]RW[…]TI[…]TY[8]RE[+4.000]BO[8 … *]B[d3//1.23]…;)</c>.
/// </summary>
public static class GgfWriter
{
    /// <summary>The place of games on GGS's Othello service.</summary>
    public const string GgsPlace = "GGS/os";

    public static string Write(GgsGameRecord game) => Write(ReplayGame.From(game));

    public static string Write(ReplayGame game)
    {
        var text = new StringBuilder();
        CultureInfo inv = CultureInfo.InvariantCulture;
        text.Append("(;GM[Othello]PC[").Append(game.Place).Append("]DT[").Append(game.Date).Append(']')
            .Append("PB[").Append(Safe(game.Black.Name)).Append(']')
            .Append("PW[").Append(Safe(game.White.Name)).Append(']')
            .Append("RB[").Append(game.Black.Rating.ToString("0.00", inv)).Append(']')
            .Append("RW[").Append(game.White.Rating.ToString("0.00", inv)).Append(']');

        string? blackClock = game.BlackClock?.FormatSetting();
        string? whiteClock = game.WhiteClock?.FormatSetting();
        if (blackClock is not null && whiteClock is not null && blackClock != whiteClock)
        {
            text.Append("TB[").Append(blackClock).Append("]TW[").Append(whiteClock).Append(']');
        }
        else if ((blackClock ?? whiteClock) is string clock)
        {
            text.Append("TI[").Append(clock).Append(']');
        }

        text.Append("TY[").Append(game.Type).Append(']');
        if (game.Komi is double komi)
        {
            text.Append("KM[").Append(komi.ToString("0.000", inv)).Append(']');
        }

        text.Append("RE[").Append(game.BlackResult is double r ? r.ToString("+0.000;-0.000;0.000", inv) : "?")
            .Append(game.Ending switch { GgsEnding.Resigned => ":r", GgsEnding.Agreed => ":s", GgsEnding.OutOfTime => ":t", _ => "" }).Append(']');
        text.Append("BO[8 ").Append(BoardText(game.StartBoard)).Append(' ').Append(game.StartToMove == Player.Black ? '*' : 'O').Append(']');
        foreach (ReplayMove move in game.Moves)
        {
            text.Append(move.Mover == Player.Black ? 'B' : 'W').Append('[').Append(MoveText(move)).Append(']');
        }

        return text.Append(";)").ToString();
    }

    public static string DateText(DateTime utc) => utc.ToString("yyyy.MM.dd_HH:mm:ss", CultureInfo.InvariantCulture) + ".UTC";

    /// <summary>GGF has no way to write these in a name.</summary>
    private static string Safe(string name) => string.Concat(name.Select(c => c is '[' or ']' or ';' ? '_' : c));

    /// <summary>The 64 squares row by row: <c>*</c> Black, <c>O</c> White, <c>-</c> empty.</summary>
    public static string BoardText(Board board)
    {
        var text = new StringBuilder(64);
        for (int index = 0; index < 64; index++)
        {
            text.Append(board[new Square(index)] switch
            {
                Player.Black => '*',
                Player.White => 'O',
                _ => '-',
            });
        }

        return text.ToString();
    }

    private static string MoveText(ReplayMove move)
    {
        string square = move.Move.Square is { } s ? s.ToString().ToUpperInvariant() : "PA";
        CultureInfo inv = CultureInfo.InvariantCulture;
        string eval = move.Eval is double e ? e.ToString("0.00", inv) : "";
        string time = move.Seconds is double t ? t.ToString("0.00", inv) : "";
        return time.Length > 0 ? $"{square}/{eval}/{time}" : eval.Length > 0 ? $"{square}/{eval}" : square;
    }
}
