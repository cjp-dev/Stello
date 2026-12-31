using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stello.FlipSight;

namespace Stello.Ggs.App.ViewModels;

/// <summary>A match in the list of results.</summary>
public sealed record FlipSightResultRow(FlipSightRecord Match)
{
    public DateTime Time => Match.Time;

    public string TimeText => Match.Time.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    public string Opponent => Match.Opponent;

    public string OpponentText => Match.OpponentRating is double r ? $"{Opponent} ({Number(r)})" : Opponent;

    public string Type => Match.IsHuman ? "person" : Match.IsAutomatic ? "automatic" : "challenge";

    public string LimitText => $"{FlipSightMatchRow.Minutes(Match.TimeLimit)} min";

    public TimeSpan Limit => Match.TimeLimit;

    public string RatedText => Match.IsRated ? "rated" : "unrated";

    /// <summary>The disc totals of both games, Stello's first.</summary>
    public string DiscsText => !Match.IsVoid && Match.Discs is var (mine, theirs) ? $"{mine}–{theirs}" : "";

    public int? Result => Match.Difference;

    public string Outcome => Match.Outcome switch { "win" => "won", "loss" => "lost", "draw" => "drawn", "void" => "void", var other => other };

    public string RatingText => Match is { IsRated: true, RatingBefore: double before }
        ? Number(before) + (Match.RatingAfter is double after ? $" → {Number(after)}" : "")
        : "";

    /// <summary>Stello's colour and result in each game.</summary>
    public string GamesText => Match.IsVoid ? "" : string.Join(", ", Match.Games.Select(g => (g.StelloIsBlack ? "Black" : "White") + " " + ResultRow.Signed(g.Result)));

    public string Ending => Match.FinishReason switch
    {
        null => "",
        "discs" => "played out",
        var reason => FlipSightBot.ExplainFinish(reason),
    };

    public bool HasReplay => Match.Url?.StartsWith("https://", StringComparison.Ordinal) == true;

    private static string Number(double value) => value.ToString("0", CultureInfo.CurrentCulture);
}

/// <summary>The Results page of FlipSight: figures, the rating over time and every match, from the site's own records.</summary>
public sealed partial class FlipSightResultsViewModel(FlipSightResultStore store, Func<FlipSightBot?> bot) : ObservableObject
{
    /// <summary>The lines of the graph. Automatic matches of 3 minutes have a rating of their own.</summary>
    public static readonly IReadOnlyList<string> RatingKeys = ["1 min", "3 min"];

    private (int, long?)? _shown;

    public ObservableCollection<FlipSightResultRow> Rows { get; } = [];

    /// <summary>What to show: all matches, those against bots, or those against people.</summary>
    public IReadOnlyList<string> Kinds { get; } = ["All matches", "Against bots", "Against people"];

    [ObservableProperty]
    public partial int SelectedKind { get; set; }

    [ObservableProperty]
    public partial bool OnlyRated { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<ResultFigure> Figures { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRatings))]
    public partial IReadOnlyList<RatingSeries> Ratings { get; private set; } = [];

    public bool HasRatings => Ratings.Count > 0;

    /// <summary>Opens a page in the browser.</summary>
    public Action<string>? OpenPage { get; set; }

    /// <summary>Opens the window that replays a match.</summary>
    public Action<FlipSightRecord>? ShowReplay { get; set; }

    [RelayCommand]
    private void Replay(FlipSightResultRow? row)
    {
        if (row is not null)
        {
            ShowReplay?.Invoke(row.Match);
        }
    }

    [RelayCommand]
    private void OpenSite(FlipSightResultRow? row)
    {
        if (row is { HasReplay: true })
        {
            OpenPage?.Invoke(row.Match.Url!);
        }
    }

    /// <summary>There may be new results.</summary>
    public void Update()
    {
        var key = (store.Version, bot()?.Info?.Id);
        if (_shown != key)
        {
            _shown = key;
            Show();
        }
    }

    partial void OnSelectedKindChanged(int value) => Show();

    partial void OnOnlyRatedChanged(bool value) => Show();

    private void Show()
    {
        // Before the first connection it isn't known which bot the token belongs to: then the one that played last.
        long? own = bot()?.Info?.Id ?? store.Results().Select(r => r.Bot).FirstOrDefault();
        List<FlipSightRecord> matches = [.. store.Results(own).Where(m => SelectedKind switch { 1 => !m.IsHuman, 2 => m.IsHuman, _ => true })];
        Ratings = RatingSeries.From(
            matches.Where(m => m is { IsRated: true, IsHuman: false, IsVoid: false })
                .Select(m => (m.Time, (string?)RatingKeys[m.TimeLimit > FlipSightRecord.UsualTime ? 1 : 0], m.RatingBefore, m.RatingAfter, $"{m.Opponent}: {ResultRow.Signed(m.Difference)}")),
            null, RatingKeys);
        if (OnlyRated)
        {
            matches.RemoveAll(m => !m.IsRated);
        }

        Rows.Clear();
        foreach (FlipSightRecord match in matches)
        {
            Rows.Add(new FlipSightResultRow(match));
        }

        int won = matches.Count(m => m.Outcome == "win"), drawn = matches.Count(m => m.Outcome == "draw"), lost = matches.Count(m => m.Outcome == "loss"), played = won + drawn + lost;
        var figures = new List<ResultFigure>
        {
            new("Matches", played.ToString(CultureInfo.CurrentCulture)),
            new("Won – drawn – lost", $"{won} – {drawn} – {lost}"),
        };
        if (played > 0)
        {
            figures.Add(new("Score", ((won + (drawn / 2.0)) / played).ToString("P0", CultureInfo.CurrentCulture)));
            // A match against a bot is two games; the average is of games, so that both kinds can be compared.
            int[] games = [.. matches.Where(m => !m.IsVoid).SelectMany(m => m.Games).Select(g => g.Result)];
            if (games.Length > 0)
            {
                figures.Add(new("Average game", ResultRow.Signed(games.Average())));
            }
        }

        foreach (RatingSeries series in Ratings)
        {
            figures.Add(new($"Rating {series.Key}", series.Points[^1].Rating.ToString("0", CultureInfo.CurrentCulture)));
            figures.Add(new($"Best {series.Key}", series.Points.Max(p => p.Rating).ToString("0", CultureInfo.CurrentCulture)));
        }

        Figures = figures;
    }
}
