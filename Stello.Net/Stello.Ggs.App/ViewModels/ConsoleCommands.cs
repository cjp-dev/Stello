using System.Text.RegularExpressions;

namespace Stello.Ggs.App.ViewModels;

/// <summary>
/// A GGS command to choose from the list. A part in <c>&lt; &gt;</c> is for the user to fill in. The first command of a group
/// has its name.
/// </summary>
public sealed record ConsoleCommand(string Group, string Text, string Help);

/// <summary>The common GGS commands, from GGS's own <c>help cmds</c>, <c>tell /os help cmds</c> and <c>tell /td help</c>.</summary>
public static partial class ConsoleCommands
{
    public static IReadOnlyList<ConsoleCommand> All { get; } =
    [
        new("Players", "tell /os who 8", "Who is online, with their ratings for 8"),
        new("", "tell /os top 8 20", "The 20 best ratings for 8; also 8r"),
        new("", "tell /os rank 8 <player>", "A player's place in that list"),
        new("", "tell /os finger <player>", "Ratings, settings and formulas of a player"),
        new("", "finger <player>", "The account, and when the player was last online"),
        new("Games", "tell /os match", "The matches being played now"),
        new("", "tell /os request", "The open requests"),
        new("", "tell /os ask 8 05:00//02:00 <player>", "Ask a player for a game"),
        new("", "tell /os history <player>", "A player's latest games, with their numbers"),
        new("", "tell /os stored <player>", "A player's adjourned games, with their numbers"),
        new("", "tell /os look <number>", "The moves of a game from one of those lists"),
        new("Tournaments", "tell /td tourneys", "The tournaments"),
        new("", "tell /td rankings <tournament>", "The ranking of a tournament"),
        new("Help", "tell /os help cmds", "All commands of the Othello service"),
        new("", "tell /os help types", "The game types"),
        new("", "tell /td help", "The commands for tournaments"),
        new("", "help cmds", "All commands of GGS itself"),
        new("", "group _admin", "The admins who are online"),
    ];

    /// <summary>Where the part to fill in is, or the end of the text.</summary>
    public static (int Start, int Length) ToFillIn(string text)
    {
        Match m = PlaceholderRegex().Match(text);
        return m.Success ? (m.Index, m.Length) : (text.Length, 0);
    }

    [GeneratedRegex("<[^<>]+>")]
    private static partial Regex PlaceholderRegex();
}
