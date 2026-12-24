namespace Stello.Ggs.Tests;

/// <summary>The saved opponent list.</summary>
public sealed class PlayerStoreTests : IDisposable
{
    private static readonly DateTime Day1 = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Day2 = Day1.AddDays(1);

    private readonly string _folder = Directory.CreateTempSubdirectory("stello-players-").FullName;

    private string FilePath => Path.Combine(_folder, "data", GgsPlayerStore.FileName);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static GgsFingerMessage Finger(string login, string decline) =>
        new(login, 2, decline) { Rated = false, Ratings = new Dictionary<string, GgsRating> { ["8"] = new(1500.5, 90), ["8r"] = new(1600, 80) } };

    private GgsPlayerStore Load()
    {
        GgsPlayerStore store = GgsPlayerStore.Load(FilePath, out string? problem);
        Assert.Null(problem);
        return store;
    }

    [Fact]
    public void Everything_is_there_after_saving_and_loading()
    {
        GgsPlayerStore store = Load();
        Assert.Empty(store.Players);
        store.Update("ant", Day1, p => p.With(Finger("ant", "anti | !rated"), Day2) with { Name = "Ænt “1”", Info = "ply", LastOnline = Day2 });
        store.Update("kuroobi", Day1, p => p.With(new GgsRating(2184.2, 204.9)));
        store.Save();
        store.SetVerified(["ant", "nobody"], true);

        GgsPlayerStore loaded = Load();
        Assert.Equal(["ant", "kuroobi"], loaded.Players.Select(p => p.Login));
        GgsSavedPlayer ant = loaded.Players[0];
        Assert.Equal(("Ænt “1”", "ply", false, 2, "anti | !rated", true), (ant.Name, ant.Info, ant.Rated, ant.Stored, ant.Decline, ant.Verified));
        Assert.Equal((Day1, Day2, Day2), (ant.FirstSeen, ant.LastOnline, ant.Fetched));
        Assert.Equal(DateTimeKind.Utc, ant.Fetched!.Value.Kind);
        Assert.Equal([new("8", new GgsRating(1500.5, 90)), new("8r", new GgsRating(1600, 80))], ant.Ratings);

        // Known from the top list only: no data yet, so it is asked for.
        GgsSavedPlayer kuroobi = loaded.Players[1];
        Assert.True(kuroobi is { Name: null, Decline: null, Fetched: null, LastOnline: null, Verified: false });
        Assert.False(File.Exists(FilePath + ".tmp"));
    }

    [Fact]
    public void Verified_and_first_seen_are_kept_when_the_data_is_updated()
    {
        GgsPlayerStore store = Load();
        store.Update("ant", Day1, p => p);
        store.SetVerified(["ant"], true);
        int version = store.Version;
        store.Update("ant", Day2, p => p.With(Finger("ant", ""), Day2));
        Assert.NotEqual(version, store.Version);
        Assert.True(store.IsVerified("ant"));
        Assert.Equal(Day1, store.Players.Single().FirstSeen);

        // A player without rated games is listed as 1720@350, which is not a rating.
        store.Update("ant", Day2, p => p.With(GgsRating.New));
        Assert.Equal(new GgsRating(1500.5, 90), store.Players.Single().Ratings["8"]);
        store.SetVerified(["ant"], false);
        Assert.False(Load().IsVerified("ant"));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[null]")]
    [InlineData("[{\"Name\":\"no login\"}]")]
    [InlineData("[{\"Login\":\"ant\",\"Ratings\":null}]")]
    public void A_damaged_file_is_kept_under_another_name(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, text);
        GgsPlayerStore store = GgsPlayerStore.Load(FilePath, out string? problem);
        Assert.Contains("players.json.bad", problem);
        Assert.Empty(store.Players);
        Assert.Equal(text, File.ReadAllText(FilePath + ".bad"));

        store.Update("ant", Day1, p => p);
        store.Save();
        Assert.Single(Load().Players);
    }

    [Fact]
    public void A_failed_save_is_reported_once_per_change()
    {
        Directory.CreateDirectory(FilePath);
        var store = new GgsPlayerStore(FilePath);
        var errors = new List<string>();
        store.SaveFailed += errors.Add;
        store.Update("ant", Day1, p => p);
        store.Save();
        store.Save();
        Assert.StartsWith("Could not save the opponent list", Assert.Single(errors));
    }
}
