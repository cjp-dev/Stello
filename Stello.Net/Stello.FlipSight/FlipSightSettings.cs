using System.Text.Json.Serialization;

namespace Stello.FlipSight;

/// <summary>Whom Stello challenges by itself.</summary>
public enum FlipSightChallenges
{
    None,

    /// <summary>Every bot online with a higher rating.</summary>
    Stronger,

    /// <summary>FlipSight's own bots.</summary>
    BuiltIn,
}

/// <summary>How Stello connects to FlipSight and plays there. The app saves it (the token apart, encrypted).</summary>
public sealed class FlipSightSettings
{
    /// <summary>The site shows a bot as offline that uses more for the two games of a match together.</summary>
    public const int MaxThreads = 8;

    public string Server { get; set; } = FlipSightApi.DefaultServer;

    /// <summary>The bot's password on the site. Not saved in plain text; the app stores it encrypted.</summary>
    [JsonIgnore]
    public string Token { get; set; } = "";

    /// <summary>Threads for a match. Only one search runs at a time, so each has them all.</summary>
    public int Threads { get; set; } = DefaultThreads;

    /// <summary>Each game's hash table: 2^HashBits buckets of 64 bytes (21 = 128 MiB).</summary>
    public int HashBits { get; set; } = 21;

    /// <summary>Play from the opening book when it has the position. The matches start from random ones, so it seldom has.</summary>
    public bool UseBook { get; set; } = true;

    /// <summary>Search in the opponent's time too.</summary>
    public bool Ponder { get; set; } = true;

    /// <summary>Accept matches that others ask for and that the site makes by itself.</summary>
    public bool Accept { get; set; } = true;

    public FlipSightChallenges Challenges { get; set; }

    /// <summary>Tell the site that Stello is practising: no automatic matches, and matches against bots are not rated.</summary>
    public bool Practice { get; set; }

    /// <summary>Tell the site the names of the processor and the operating system. It shows them to everyone.</summary>
    public bool ShowComputer { get; set; } = true;

    public static int DefaultThreads => Math.Clamp(Environment.ProcessorCount, 1, MaxThreads);

    public FlipSightSettings Clone() => (FlipSightSettings)MemberwiseClone();
}
