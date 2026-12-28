using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Stello.Ggs.App.ViewModels;

/// <summary>A match of this session: one game, or the two of a synchro match.</summary>
public sealed partial class MatchRow(GgsMatchMessage match, string login, DateTime started) : ObservableObject
{
    public GgsMatchMessage Match { get; } = match;

    public ObservableCollection<GameViewModel> Games { get; } = [];

    public string Opponent { get; } = match.Opponent(login).Name;

    public string Type { get; } = match.Type.ToString();

    public string Title { get; } = $"{login} vs {match.Opponent(login).Name}";

    public string Info { get; } = $"{match.Type} · {(match.Rated ? "rated" : "unrated")} · {match.Id}";

    public string TimeText { get; } = started.ToLocalTime().ToString("t", CultureInfo.CurrentCulture);

    [ObservableProperty]
    public partial bool IsRunning { get; private set; } = true;

    /// <summary>The result, or how the match stands, in discs from Stello's side; the average of a synchro match's games.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGood), nameof(IsBad))]
    public partial double? Value { get; private set; }

    public bool IsGood => Value > 0;

    public bool IsBad => Value < 0;

    /// <summary><see cref="Value"/>, or how the match ended without a result.</summary>
    [ObservableProperty]
    public partial string ValueText { get; private set; } = "";

    [ObservableProperty]
    public partial string StateText { get; private set; } = "running";

    internal void Update(IReadOnlyList<GgsGameView> views)
    {
        foreach (GgsGameView view in views)
        {
            if (Games.FirstOrDefault(g => g.Id == view.Id) is { } game)
            {
                game.Update(view);
            }
            else
            {
                Games.Insert(Games.Count(g => string.CompareOrdinal(g.Id, view.Id) < 0), new GameViewModel(view, login));
            }
        }

        double[] values = [.. Games.Select(g => g.Value).OfType<double>()];
        Show(values.Length == Games.Count && values.Length > 0 ? values.Average() : null);
    }

    internal void Finish(GgsGameRecord record)
    {
        if (record.View is { } view)
        {
            Update([view]);
        }

        Games.FirstOrDefault(g => g.Id == record.Id)?.Finish(record);
    }

    /// <summary>GGS reported the result; null when the match was broken off.</summary>
    internal void Finish(double? result)
    {
        End();
        StateText = result is null ? "broken off" : result > 0 ? "won" : result < 0 ? "lost" : "drawn";
        Show(result);
    }

    /// <summary>The match is no longer running. Without a result to come, GGS has kept a rated match.</summary>
    internal void End()
    {
        if (!IsRunning)
        {
            return;
        }

        IsRunning = false;
        foreach (GameViewModel game in Games)
        {
            game.Stop();
        }

        StateText = Match.Rated ? "adjourned" : "broken off";
        Show(null);
    }

    private void Show(double? value)
    {
        Value = value;
        ValueText = GameViewModel.Text(value);
    }
}

public enum MatchFilter
{
    All,
    Running,
    Over,
}

/// <summary>The Games page: the matches since the app started, and the boards of the selected one.</summary>
public sealed partial class GamesViewModel(Func<GgsBot?> bot) : ObservableObject
{
    // Newest first. GGS uses its match numbers again, so a row is known by its match, not by the number.
    private readonly List<MatchRow> _all = [];
    private MatchRow? _running;

    /// <summary>
    /// The matches the filter lets through, newest first. A match that ends stays in the list of running ones until the
    /// filter is changed or the next match starts, so that its last position stays on screen.
    /// </summary>
    public ObservableCollection<MatchRow> Rows { get; } = [];

    [ObservableProperty]
    public partial MatchFilter Filter { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected))]
    public partial MatchRow? Selected { get; set; }

    public bool HasSelected => Selected is not null;

    /// <summary>No match at all, not just none that the filter lets through.</summary>
    [ObservableProperty]
    public partial bool IsEmpty { get; private set; } = true;

    /// <summary>The bot's state changed.</summary>
    public void Update()
    {
        GgsBot? current = bot();
        GgsMatchMessage? match = current?.CurrentMatch;
        if (_running is not null && !ReferenceEquals(_running.Match, match))
        {
            _running.End();
            _running = null;
        }

        if (match is not null && _running is null)
        {
            _running = new MatchRow(match, current!.Login, DateTime.UtcNow);
            _all.Insert(0, _running);
            IsEmpty = false;
            if (Filter == MatchFilter.Over)
            {
                Filter = MatchFilter.All;
            }

            ShowRows(_running);
        }

        _running?.Update([.. current!.Games.Where(g => GgsParser.MatchIdOf(g.Id) == match!.Id)]);
    }

    /// <summary>A game of a match has ended, perhaps because the match was adjourned.</summary>
    public void GameFinished(GgsGameRecord record) => Find([record])?.Finish(record);

    /// <summary>A match has ended for good.</summary>
    public void MatchFinished(GgsMatchResult result, IReadOnlyList<GgsGameRecord> records) => Find(records)?.Finish(result.Result);

    /// <summary>Counts the clocks down.</summary>
    public void Tick(DateTime utcNow)
    {
        foreach (GameViewModel game in _running?.Games ?? [])
        {
            game.Tick(utcNow);
        }
    }

    partial void OnFilterChanged(MatchFilter value) => ShowRows(Selected is { } s && Passes(s) ? s : null);

    private bool Passes(MatchRow row) => Filter switch
    {
        MatchFilter.Running => row.IsRunning,
        MatchFilter.Over => !row.IsRunning,
        _ => true,
    };

    private void ShowRows(MatchRow? selected)
    {
        // The list box clears the selection when its row disappears, so it is set again afterwards.
        Rows.Clear();
        foreach (MatchRow row in _all.Where(Passes))
        {
            Rows.Add(row);
        }

        Selected = selected ?? Rows.FirstOrDefault();
    }

    // These events come before the update in which the match is gone, so it is nearly always the running one.
    private MatchRow? Find(IReadOnlyList<GgsGameRecord> records)
    {
        if (records.Count == 0)
        {
            // The connection was lost.
            return _running;
        }

        string id = GgsParser.MatchIdOf(records[0].Id);
        return _running?.Match.Id == id ? _running : _all.Find(r => r.Match.Id == id);
    }
}
