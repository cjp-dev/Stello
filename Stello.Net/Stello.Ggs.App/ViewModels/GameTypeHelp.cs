namespace Stello.Ggs.App.ViewModels;

/// <summary>
/// What the game types mean, for the mouseover popups in Settings and the challenge window. The rules are from the GGS
/// server (help "types" and "rating"); the README's section "Game types" has the longer version.
/// </summary>
public static class GameTypeHelp
{
    public const string Rated =
        "The result changes both players' GGS ratings, and winning by more discs counts for more.\n"
        + "Both players need a registered login. Games from the normal start position and random-start games have separate ratings.";

    public const string Unrated =
        "The result does not change any rating. Everyone can play unrated games, also with a login that is not registered.";

    public const string Standard =
        "One game from the normal start position. The player with most discs wins.\n"
        + "Colours are drawn at random, unless the challenger chooses one.";

    public const string Synchro =
        "Two games at the same time from the same start position, with the colours swapped. The match result is the average of the two, "
        + "so neither player gains from having the better colour.\n"
        + "Stello plays each game with half its threads.";

    public const string Komi =
        "One game in which the better colour has to win by more. Both players send their first move and the result they expect; the average is the komi. "
        + "The player who expected more for the side to move gets that colour, and must then win by more than the komi.\n"
        + "Example: Black is to move, and the players expect +4 and +2 for Black. The komi is 3. The first player gets Black and wins with a lead of more than 3 discs.";

    public const string Random =
        "The game starts from a random position with the given number of discs instead of the normal one, so opening books don't help.\n"
        + "The position may favour one colour. Random-start games are therefore always synchro or komi games.";

    public const string SynchroRandom =
        "Two games at the same time from the same random position, with the colours swapped. The match result is the average of the two, "
        + "so it doesn't matter if the position favours one colour.\n"
        + "Opening books don't help. Stello plays each game with half its threads.";

    public const string KomiRandom =
        "One game from a random position. Both players send their first move and the result they expect; the average is the komi. "
        + "The player who expected more for the side to move gets that colour, and must then win by more than the komi.\n"
        + "Opening books don't help.";

    public const string Stored =
        "A rated game that was adjourned, for example by a lost connection. GGS keeps it, and the same two players can continue it later. "
        + "Unrated games are not kept.";

    public const string Anti =
        "In an anti game the player with fewest discs wins. Stello always plays for most discs, so it can't play these.";

    public const string Discs =
        "Discs on the board in the random start position (4–60). More discs make a shorter game. Used only in random-start games.";

    public const string Color =
        "Can be chosen only in standard games. In synchro games you play both colours, and in komi games the expected results decide.";

    public static string For(GgsGameKind kind) => kind switch
    {
        GgsGameKind.Standard => Standard,
        GgsGameKind.Synchro => Synchro,
        GgsGameKind.Komi => Komi,
        GgsGameKind.SynchroRandom => SynchroRandom,
        _ => KomiRandom,
    };
}
