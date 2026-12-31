using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Stello.Ggs.App.ViewModels;

/// <summary>A match in the list.</summary>
public sealed record ResultRow(GgsMatchResult Match)
{
    public DateTime Time => Match.Time;

    public string TimeText => Match.Time.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    public string Opponent => Match.Opponent;

    public string OpponentText => Match.OpponentRating is double r ? $"{Opponent} ({Number(r)})" : Opponent;

    public string Type => Match.Type;

    public string RatedText => Match.Rated switch { true => "rated", false => "unrated", null => "" };

    public double? Result => Match.Result;

    public string ResultText => Signed(Match.Result) is { Length: > 0 } text ? text : "broken off";

    public string Outcome => Match.Result switch { null => "", > 0 => "won", < 0 => "lost", _ => "drawn" };

    /// <summary>Stello's rating, e.g. <c>1720 → 1745</c>.</summary>
    public string RatingText => Match is { Rated: true, Rating: double before }
        ? Number(before) + (Match.NewRating is double after ? $" → {Number(after)}" : "")
        : "";

    /// <summary>Both games of a synchro match, or the colour in a single game.</summary>
    public string GamesText => string.Join(", ", Match.Games.Where(g => g.Black is not null).Select(g =>
        (g.Black == true ? "Black" : "White") + (Match.Games.Count > 1 ? " " + (g.Result is null ? "–" : Signed(g.Result)) : "")));

    public string Ending => string.Join("; ", Match.Games.Select(EndingOf).Where(t => t.Length > 0).Distinct());

    /// <summary><c>5 matches: 3 won, 1 drawn, 1 lost, average +4.2</c>; those without a result are not counted.</summary>
    internal static string Summary(IReadOnlyList<GgsMatchResult> matches)
    {
        double[] results = [.. matches.Select(m => m.Result).OfType<double>()];
        return $"{results.Length} {(results.Length == 1 ? "match" : "matches")}"
            + (results.Length == 0 ? "" : $": {results.Count(r => r > 0)} won, {results.Count(r => r == 0)} drawn, {results.Count(r => r < 0)} lost, average {Signed(results.Average())}");
    }

    internal static string Signed(double? value) => value?.ToString("+0.#;−0.#;0", CultureInfo.CurrentCulture) ?? "";

    private static string Number(double value) => value.ToString("0", CultureInfo.CurrentCulture);

    internal static string EndingOf(GgsGameResult game)
    {
        string text = game.Ending switch
        {
            GgsEnding.PlayedOut => "played out",
            GgsEnding.Resigned => $"{game.By} resigned",
            GgsEnding.Agreed => "agreed",
            GgsEnding.OutOfTime => $"{game.By} ran out of time",
            _ => "",
        };
        return game.Extension is null || game.Ending == GgsEnding.OutOfTime ? text : $"{text}, {game.Extension} used the extension".TrimStart(',', ' ');
    }
}

/// <summary>A number over the list.</summary>
public sealed record ResultFigure(string Label, string Value);

/// <summary>The Results page: how Stello has done, its rating over time, and every match.</summary>
/// <param name="ratings">Stello's current ratings, or null while they are not known.</param>
public sealed partial class ResultsViewModel(Func<GgsResultStore> store, Func<string> login, Func<IReadOnlyDictionary<string, GgsRating>?> ratings) : ObservableObject
{
    private (GgsResultStore, int, string, IReadOnlyDictionary<string, GgsRating>?)? _shown;

    /// <summary>The rating types to choose from.</summary>
    public IReadOnlyList<string> Types { get; } = ["All types", .. RatingSeries.Keys];

    [ObservableProperty]
    public partial int SelectedType { get; set; }

    [ObservableProperty]
    public partial bool OnlyRated { get; set; }

    public ObservableCollection<ResultRow> Rows { get; } = [];

    /// <summary>Opens the window about a player.</summary>
    public Action<string>? ShowDetails { get; set; }

    /// <summary>Opens the window that replays a match.</summary>
    public Action<GgsMatchResult>? ShowReplay { get; set; }

    [RelayCommand]
    private void Replay(ResultRow? row)
    {
        if (row is not null)
        {
            ShowReplay?.Invoke(row.Match);
        }
    }

    [RelayCommand]
    private void Details(ResultRow? row)
    {
        if (row is not null)
        {
            ShowDetails?.Invoke(row.Opponent);
        }
    }

    [ObservableProperty]
    public partial IReadOnlyList<ResultFigure> Figures { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRatings))]
    public partial IReadOnlyList<RatingSeries> Ratings { get; private set; } = [];

    public bool HasRatings => Ratings.Count > 0;

    /// <summary>The results or the ratings may have changed.</summary>
    public void Update()
    {
        GgsResultStore current = store();
        var key = (current, current.Version, login(), ratings());
        if (_shown != key)
        {
            _shown = key;
            Show();
        }
    }

    partial void OnSelectedTypeChanged(int value) => Show();

    partial void OnOnlyRatedChanged(bool value) => Show();

    private void Show()
    {
        string? type = SelectedType <= 0 ? null : Types[SelectedType];
        List<GgsMatchResult> matches = [.. store().Results(login()).Where(m => type is null || m.RatingKey == type)];
        Ratings = RatingSeries.From(
            matches.Where(m => m.Rated == true && m.Result is not null)
                .Select(m => (m.Time, m.RatingKey, m.Rating, m.NewRating, $"{m.Type} against {m.Opponent}: {ResultRow.Signed(m.Result)}")),
            ratings());

        if (OnlyRated)
        {
            matches.RemoveAll(m => m.Rated != true);
        }

        Rows.Clear();
        foreach (GgsMatchResult match in matches)
        {
            Rows.Add(new ResultRow(match));
        }

        double[] results = [.. matches.Select(m => m.Result).OfType<double>()];
        int won = results.Count(r => r > 0), drawn = results.Count(r => r == 0), lost = results.Count(r => r < 0);
        var figures = new List<ResultFigure>
        {
            new("Matches", results.Length.ToString(CultureInfo.CurrentCulture)),
            new("Won – drawn – lost", $"{won} – {drawn} – {lost}"),
        };
        if (results.Length > 0)
        {
            figures.Add(new("Score", ((won + (drawn / 2.0)) / results.Length).ToString("P0", CultureInfo.CurrentCulture)));
            figures.Add(new("Average result", ResultRow.Signed(results.Average())));
        }

        figures.AddRange(Ratings.Select(s => new ResultFigure($"Best rating {s.Key}", s.Points.Max(p => p.Rating).ToString("0", CultureInfo.CurrentCulture))));
        Figures = figures;
    }
}
