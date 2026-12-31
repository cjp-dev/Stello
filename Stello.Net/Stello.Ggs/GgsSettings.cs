namespace Stello.Ggs;

/// <summary>How the bot connects, plays and which requests it accepts. The app saves it (the password apart, encrypted).</summary>
public sealed class GgsSettings
{
    public const string DefaultHost = "skatgame.net";
    public const int DefaultPort = 5000;

    /// <summary>GGS logins have at most 8 characters.</summary>
    public const int MaxLoginLength = 8;

    public string Host { get; set; } = DefaultHost;

    public int Port { get; set; } = DefaultPort;

    public string Login { get; set; } = "";

    /// <summary>Not saved in plain text; the app stores it encrypted.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Password { get; set; } = "";

    /// <summary>The second login, which only chats (<see cref="GgsChatClient"/>); empty without one.</summary>
    public string ChatLogin { get; set; } = "";

    /// <summary>Stored in the same way as <see cref="Password"/>.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string ChatPassword { get; set; } = "";

    /// <summary>Threads for a search (each game of a synchro match gets half).</summary>
    public int Threads { get; set; } = Math.Max(1, Environment.ProcessorCount);

    /// <summary>Each engine's hash table: 2^HashBits buckets of 64 bytes (21 = 128 MiB).</summary>
    public int HashBits { get; set; } = 21;

    /// <summary>Play book moves in games from the standard start position.</summary>
    public bool UseBook { get; set; } = true;

    /// <summary>Search in the opponent's time too, so that Stello's next search starts with much of its work done.</summary>
    public bool Ponder { get; set; } = true;

    /// <summary>Accept match requests that fit the rules below without asking.</summary>
    public bool AutoAccept { get; set; } = true;

    /// <summary>Also accept global requests (to anyone with <c>request +</c>), not only those addressed to us.</summary>
    public bool AcceptGlobalRequests { get; set; }

    /// <summary>The <c>open</c> value while not playing: how many games others may ask for (0 = no requests).</summary>
    public int Open { get; set; } = 2;

    public bool AcceptRated { get; set; } = true;

    public bool AcceptUnrated { get; set; } = true;

    public bool AcceptSynchro { get; set; } = true;

    public bool AcceptKomi { get; set; } = true;

    public bool AcceptRandom { get; set; } = true;

    /// <summary>
    /// Continue adjourned (stored) games when asked, and ask to continue them (<c>tell /os continue</c>). Off by default: an
    /// opponent who is losing can leave, analyse the position for as long as they like and then come back.
    /// </summary>
    public bool ResumeAutomatically { get; set; }

    /// <summary>
    /// Join a tournament when its director sends Stello the command to join (<c>tell /td join 5</c>), if its type and
    /// clock fit the rules for games.
    /// </summary>
    public bool AcceptInvitations { get; set; }

    /// <summary>Stello's initial time must be at least this…</summary>
    public TimeSpan MinTime { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>…and at most this.</summary>
    public TimeSpan MaxTime { get; set; } = TimeSpan.FromMinutes(60);

    /// <summary>Decline requests where the opponent gets more time than Stello.</summary>
    public bool RequireEqualClocks { get; set; } = true;

    /// <summary>Tell the challenger why a request was declined.</summary>
    public bool ExplainDeclines { get; set; } = true;

    /// <summary>Listen to and write in GGS's public channel <c>.chat</c>.</summary>
    public bool PublicChat { get; set; } = true;

    public bool AutoReconnect { get; set; } = true;

    /// <summary>Save every finished game as GGF in the games folder.</summary>
    public bool SaveGames { get; set; } = true;

    /// <summary>
    /// Learn finished standard games into Stello's own copy of the opening book. Learning starts when the match ends,
    /// and Stello takes no new games until the updated book is in use.
    /// </summary>
    public bool LearnFromGames { get; set; } = true;

    /// <summary>The search per new book position while learning (the master book: 60 s, one thread).</summary>
    public double LearningSecondsPerMove { get; set; } = 60;

    /// <summary>Positions searched at once while learning, one thread each (the book tool's default: half the logical processors).</summary>
    public int LearningWorkers { get; set; } = DefaultLearningWorkers;

    /// <summary>Time budget per learned game in minutes (hold stays within this budget plus one search).</summary>
    public double LearningBudgetMinutes { get; set; } = 3;

    public static int DefaultLearningWorkers => Math.Max(1, Environment.ProcessorCount / 2);

    /// <summary>Hash table size of each learning engine (the book tool's default).</summary>
    public const int LearningHashBits = 19;

    /// <summary>
    /// Stello's own decline formula (<c>dform</c>): the server refuses requests it matches. Null leaves the one stored on
    /// the server alone; empty removes it.
    /// </summary>
    public string? DeclineFormula { get; set; }

    /// <summary>Logins the user marked as programs in the player list. Replace the array to change it: clones share it.</summary>
    public string[] EngineLogins { get; set; } = [];

    /// <summary>Show only the marked programs in the player list.</summary>
    public bool OnlyEngines { get; set; }

    /// <summary>Hide the players who are offline in the player list.</summary>
    public bool OnlyOnline { get; set; }

    public TimeSpan KeepAliveInterval { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>Default game type and clock for the Seek button.</summary>
    public string SeekType { get; set; } = "8";

    public string SeekClock { get; set; } = "05:00//02:00";

    public GgsSettings Clone() => (GgsSettings)MemberwiseClone();

    /// <summary>Null if the bot and the chat login can be used together (either may be empty), otherwise the reason.</summary>
    public static string? CheckLogins(string login, string chatLogin)
    {
        if (new[] { login, chatLogin }.Any(l => l.Length > MaxLoginLength || l.Any(char.IsWhiteSpace)))
        {
            return $"A login has at most {MaxLoginLength} characters and no spaces.";
        }

        // Each login's conversations are in a file with its name, and Windows ignores case there.
        return login.Length > 0 && string.Equals(GgsChatStore.FileName(login), GgsChatStore.FileName(chatLogin), StringComparison.OrdinalIgnoreCase)
            ? "The chat login must be another login than the bot's."
            : null;
    }
}

/// <summary>Decides which match requests the bot accepts.</summary>
public static class GgsAcceptPolicy
{
    /// <summary>
    /// Null if Stello can play this game type at all, otherwise the reason: the engine plays only 8×8 Othello and
    /// always tries to win discs, so other board sizes and anti games are never played (not even when asked for).
    /// </summary>
    public static string? CheckType(GgsMatchType type)
    {
        if (!type.IsEightByEight)
        {
            return "I only play on an 8x8 board";
        }

        return type.Anti ? "I don't play anti games" : null;
    }

    /// <summary>
    /// The rules of <see cref="Check"/> as a decline formula, so that the server refuses what Stello would decline.
    /// <c>&amp;</c> and <c>|</c> group to the right: <c>!saved &amp; a | b</c> is <c>!saved &amp; (a | b)</c>.
    /// </summary>
    public static string ToFormula(GgsSettings settings)
    {
        static string Seconds(TimeSpan time) => ((long)time.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);

        List<string> refused = ["size != 8", "anti"];
        if (!settings.AcceptSynchro)
        {
            refused.Add("synchro");
        }

        if (!settings.AcceptKomi)
        {
            refused.Add("komi");
        }

        if (!settings.AcceptRandom)
        {
            refused.Add("rand");
        }

        if (!settings.AcceptRated)
        {
            refused.Add("rated");
        }

        if (!settings.AcceptUnrated)
        {
            refused.Add("!rated");
        }

        refused.Add($"mt1 < {Seconds(settings.MinTime)}");
        refused.Add($"mt1 > {Seconds(settings.MaxTime)}");
        if (settings.RequireEqualClocks)
        {
            refused.Add("ot1 > mt1");
        }

        string rules = string.Join(" | ", refused);
        // Requests to continue an adjourned game always come through: the user or the settings decide about them.
        return $"!saved & ({rules})";
    }

    /// <summary>Null if the request is acceptable, otherwise the reason (as told to the challenger).</summary>
    public static string? Check(GgsRequestMessage request, GgsSettings settings)
    {
        if (request.IsStored)
        {
            return null;
        }

        // The challenged player's clock is the second one.
        TimeSpan mine = request.OpponentClock.Main;
        return CheckRules(request.Type, request.Rated, mine, settings)
            ?? (settings.RequireEqualClocks && request.ChallengerClock.Main > mine ? "I only play games with equal clocks" : null);
    }

    /// <summary>Null if a tournament's games fit the rules for games, otherwise the reason.</summary>
    public static string? CheckTournament(GgsTournament tournament, GgsSettings settings)
    {
        if (!GgsMatchType.TryParse(tournament.Type, out GgsMatchType type))
        {
            return $"I don't know the game type {tournament.Type}";
        }

        return GgsClock.TryParse(tournament.Clock, out GgsClock clock)
            ? CheckRules(type, rated: true, clock.Main, settings)
            : $"I can't read the clock {tournament.Clock}";
    }

    private static string? CheckRules(GgsMatchType type, bool rated, TimeSpan mine, GgsSettings settings)
    {
        if (CheckType(type) is { } unplayable)
        {
            return unplayable;
        }

        if (type.Synchro && !settings.AcceptSynchro)
        {
            return "I don't play synchro games";
        }

        if (type.Komi && !settings.AcceptKomi)
        {
            return "I don't play komi games";
        }

        if (type.Random && !settings.AcceptRandom)
        {
            return "I don't play rand games";
        }

        if (rated ? !settings.AcceptRated : !settings.AcceptUnrated)
        {
            return rated ? "I only play unrated games" : "I only play rated games";
        }

        if (mine < settings.MinTime)
        {
            return $"My clock must be at least {GgsTime.Format(settings.MinTime)}";
        }

        return mine > settings.MaxTime ? $"My clock can be at most {GgsTime.Format(settings.MaxTime)}" : null;
    }
}
