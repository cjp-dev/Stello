using System.Text.RegularExpressions;

namespace Stello.Ggs;

/// <summary>A message in a conversation. Times are UTC.</summary>
/// <param name="Conversation">The other player's login, or a channel such as <c>.chat</c>.</param>
/// <param name="From">Who wrote it.</param>
/// <param name="Text">The text; a message of several lines has them separated by <c>\n</c>.</param>
public sealed record GgsChatLine(DateTime Time, string Conversation, string From, string Text)
{
    /// <summary>Written by the user or by Stello, not received.</summary>
    public bool Sent { get; init; }

    /// <summary>Stello wrote it by itself, to explain why it declined a request.</summary>
    public bool Automatic { get; init; }

    /// <summary>GGS said that the message did not arrive.</summary>
    public bool Undelivered { get; init; }
}

/// <summary>
/// Writes a connection's messages to its login's conversations, and marks those that GGS refuses a moment later. Used
/// under the connection's lock.
/// </summary>
internal sealed class GgsSentChat(GgsChatStore store, TimeProvider time)
{
    // GGS answers a tell at once; an error that comes later is about something else.
    private static readonly TimeSpan UndeliveredTimeout = TimeSpan.FromSeconds(10);

    // The messages sent a moment ago, which GGS may still refuse.
    private readonly List<(string Target, long Ticks)> _sent = [];

    public void Received(GgsChatMessage chat) =>
        store.Add(new GgsChatLine(time.GetUtcNow().UtcDateTime, chat.Channel ?? chat.From, chat.From, chat.Text));

    public void Sent(string login, string target, string text, bool automatic)
    {
        store.Add(new GgsChatLine(time.GetUtcNow().UtcDateTime, target, login, text) { Sent = true, Automatic = automatic });
        _sent.RemoveAll(s => time.GetElapsedTime(s.Ticks) > UndeliveredTimeout);
        _sent.Add((target, time.GetTimestamp()));
    }

    /// <summary>False if the error is not about a message sent a moment ago.</summary>
    public bool Undelivered(GgsUndeliveredMessage message)
    {
        int index = _sent.FindLastIndex(s => s.Target == message.Target && time.GetElapsedTime(s.Ticks) <= UndeliveredTimeout);
        if (index < 0)
        {
            return false;
        }

        _sent.RemoveAt(index);
        store.MarkUndelivered(message.Target, time.GetUtcNow().UtcDateTime);
        return true;
    }

    /// <summary>The connection is closed: no more answers come.</summary>
    public void Forget() => _sent.Clear();
}

/// <summary>What GGS does with the text of a <c>tell</c> (Central's EXE_Client.C and SET_Alias.C).</summary>
public static partial class GgsChat
{
    public const string PublicChannel = ".chat";

    /// <summary>GGS stops handling <c>$</c> in lines of more than 1024 characters.</summary>
    public const int MaxLength = 900;

    /// <summary>Joins or leaves the public channel. Said either way: a new login already listens to it, and GGS remembers what it was last told.</summary>
    internal static string ChannelSetup(bool listen) => $"chann {(listen ? '+' : '-')} {PublicChannel}";

    /// <summary>Null if GGS can carry the text unchanged, otherwise why not.</summary>
    public static string? Check(string text)
    {
        if (text.Contains('\\'))
        {
            return @"GGS can't carry the character \ (it starts a new line there).";
        }

        foreach (System.Text.Rune rune in text.EnumerateRunes())
        {
            if (rune.Value > 0xFF)
            {
                return $"GGS can't carry the character {rune} (only Western European letters and signs).";
            }

            if (System.Text.Rune.IsControl(rune))
            {
                return "GGS can't carry tabs and line breaks.";
            }
        }

        return text.Length > MaxLength ? $"The message is too long: {text.Length} characters, at most {MaxLength}." : null;
    }

    /// <summary>
    /// Quotes what GGS would take for a variable: it replaces <c>$name</c> (up to the next space, 1–8 characters, not a
    /// number) with the variable's value, unless there is a <c>'</c> before it, which it removes.
    /// </summary>
    public static string Quote(string text) => VariableRegex().Replace(text, m => IsVariable(m.Groups[1].Value) ? "'" + m.Value : m.Value);

    /// <summary>True for a login or channel that can be written to: one word, not one of GGS's services or groups.</summary>
    public static bool IsTarget(string target) =>
        target.Length > 0 && target[0] is not ('/' or '_' or ':') && !target.Any(c => char.IsWhiteSpace(c) || c is ',' or '$' or '\\' or > (char)0xFF);

    /// <summary>The conversations and the text of a <c>tell</c> typed in the console, or null if it is another command or for a service.</summary>
    internal static (string[] Targets, string Text)? ParseTell(string line)
    {
        Match m = TellRegex().Match(line);
        if (!m.Success)
        {
            return null;
        }

        string[] targets = [.. m.Groups[1].Value.Split(',').Where(IsTarget)];
        return targets.Length == 0 ? null : (targets, m.Groups[2].Value.Replace('\\', '\n'));
    }

    // Digits alone are an argument number, which is left as it is; "-" too. A digit with a sign or a comma is a name.
    private static bool IsVariable(string name) =>
        name.Length is > 0 and <= 8 && name != "-" && name.All(c => c is > ' ' and <= '~') && !name.All(char.IsAsciiDigit);

    [GeneratedRegex(@"\$(\S*)")]
    private static partial Regex VariableRegex();

    [GeneratedRegex(@"^\s*tell\s+(\S+)\s+(.*\S)\s*$", RegexOptions.Singleline)]
    private static partial Regex TellRegex();
}
