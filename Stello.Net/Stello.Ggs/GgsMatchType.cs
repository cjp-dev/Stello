using System.Globalization;
using System.Text;

namespace Stello.Ggs;

/// <summary>
/// An Othello game type: <c>[S]&lt;board&gt;[K][R&lt;n&gt;][A][B|W]</c> (GGS help "types"). The server prints it lower case,
/// e.g. <c>s8r20</c>; requests are accepted in either case.
/// </summary>
public sealed record GgsMatchType(int Size, bool Synchro, bool Komi, int RandomDiscs, bool Anti, char? Color)
{
    public bool Random => RandomDiscs > 0;

    /// <summary>A standard 8×8 board (88 is the 10×10 octagon).</summary>
    public bool IsEightByEight => Size == 8;

    /// <summary>The key the server rates this type under: <c>8</c>, <c>8r</c>, <c>8a</c> (synchro and komi don't matter).</summary>
    public string RatingKey => Size.ToString(CultureInfo.InvariantCulture) + (Random ? "r" : "") + (Anti ? "a" : "");

    /// <summary>Two games are played at once: synchro, and random games that are not komi games.</summary>
    public bool HasTwoGames => Synchro;

    public static bool TryParse(string? text, out GgsMatchType type)
    {
        type = null!;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string s = text.Trim().ToLowerInvariant();
        int i = 0;
        bool synchro = false;
        if (s[i] == 's')
        {
            synchro = true;
            i++;
        }

        int start = i;
        while (i < s.Length && char.IsAsciiDigit(s[i]))
        {
            i++;
        }

        if (!int.TryParse(s.AsSpan(start, i - start), NumberStyles.None, CultureInfo.InvariantCulture, out int size)
            || size is not (4 or 6 or 8 or 10 or 12 or 14 or 88))
        {
            return false;
        }

        bool komi = false, anti = false;
        int discs = 0;
        char? color = null;
        while (i < s.Length)
        {
            char c = s[i++];
            switch (c)
            {
                case 'k':
                    komi = true;
                    break;
                case 'a':
                    anti = true;
                    break;
                case 'b' or 'w':
                    color = c;
                    break;
                case 'r':
                    start = i;
                    while (i < s.Length && char.IsAsciiDigit(s[i]))
                    {
                        i++;
                    }

                    if (!int.TryParse(s.AsSpan(start, i - start), NumberStyles.None, CultureInfo.InvariantCulture, out discs) || discs < 4)
                    {
                        return false;
                    }

                    break;
                default:
                    return false;
            }
        }

        type = new GgsMatchType(size, synchro, komi, discs, anti, color);
        return true;
    }

    public static GgsMatchType Parse(string text) =>
        TryParse(text, out GgsMatchType type) ? type : throw new FormatException($"Not a GGS Othello game type: '{text}'.");

    public override string ToString()
    {
        var text = new StringBuilder();
        if (Synchro)
        {
            text.Append('s');
        }

        text.Append(Size.ToString(CultureInfo.InvariantCulture));
        if (Komi)
        {
            text.Append('k');
        }

        if (Random)
        {
            text.Append('r').Append(RandomDiscs.ToString(CultureInfo.InvariantCulture));
        }

        if (Anti)
        {
            text.Append('a');
        }

        if (Color is char c)
        {
            text.Append(c);
        }

        return text.ToString();
    }
}
