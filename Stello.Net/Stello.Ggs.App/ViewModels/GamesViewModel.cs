using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Stello.Ggs.App.ViewModels;

/// <summary>A match of this session with its boards, on GGS or FlipSight.</summary>
/// <param name="stello">Stello's name on the server.</param>
public abstract partial class MatchRowBase(string stello, string opponent, string type, string info, DateTime started) : ObservableObject
{
    public ObservableCollection<GameViewModel> Games { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    public partial string Opponent { get; protected set; } = opponent;

    public string Type { get; } = type;

    public string Title => $"{stello} vs {Opponent}";

    public string Info { get; } = info;

    public string TimeText { get; } = started.ToLocalTime().ToString("t", CultureInfo.CurrentCulture);

    [ObservableProperty]
    public partial bool IsRunning { get; protected set; } = true;

    /// <summary>The result, or how the match stands, in discs from Stello's side.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGood), nameof(IsBad))]
    public partial double? Value { get; private set; }

    public bool IsGood => Value > 0;

    public bool IsBad => Value < 0;

    /// <summary><see cref="Value"/>, or how the match ended without a result.</summary>
    [ObservableProperty]
    public partial string ValueText { get; private set; } = "";

    [ObservableProperty]
    public partial string StateText { get; protected set; } = "running";

    protected void UpdateGames(IReadOnlyList<GgsGameView> views)
    {
        foreach (GgsGameView view in views)
        {
            if (Games.FirstOrDefault(g => g.Id == view.Id) is { } game)
            {
                game.Update(view);
            }
            else
            {
                Games.Insert(Games.Count(g => string.CompareOrdinal(g.Id, view.Id) < 0), new GameViewModel(view, stello));
            }
        }
    }

    protected void Show(double? value)
    {
        Value = value;
        ValueText = GameViewModel.Text(value);
    }
}

/// <summary>A match on GGS: one game, or the two of a synchro match, whose value is their average.</summary>
public sealed partial class MatchRow(GgsMatchMessage match, string login, DateTime started) : MatchRowBase(
    login, match.Opponent(login).Name, match.Type.ToString(), $"{match.Type} · {(match.Rated ? "rated" : "unrated")} · {match.Id}", started)
{
    public string Login { get; } = login;

    public GgsMatchMessage Match { get; } = match;

    /// <summary>The match as the results have it; null before its end, and when it was adjourned.</summary>
    public GgsMatchResult? Result { get; private set; }

    /// <summary>The games that have ended, to replay them.</summary>
    public IReadOnlyList<GgsGameRecord> Records { get; private set; } = [];

    internal void Update(IReadOnlyList<GgsGameView> views)
    {
        UpdateGames(views);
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
        Records = [.. Records.Where(r => r.Id != record.Id).Append(record).OrderBy(r => r.Id, StringComparer.Ordinal)];
    }

    /// <summary>GGS reported the result; null when the match was broken off.</summary>
    internal void Finish(GgsMatchResult match)
    {
        double? result = match.Result;
        Result = match;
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
}

public enum MatchFilter
{
    All,
    Running,
    Over,
}

/// <summary>The matches since the app started, and the boards of the selected one.</summary>
public abstract partial class MatchListViewModel : ObservableObject
{
    // Newest first.
    private protected readonly List<MatchRowBase> _all = [];

    /// <summary>
    /// The matches the filter lets through, newest first. A match that ends stays in the list of running ones until the
    /// filter is changed or the next match starts, so that its last position stays on screen.
    /// </summary>
    public ObservableCollection<MatchRowBase> Rows { get; } = [];

    [ObservableProperty]
    public partial MatchFilter Filter { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected))]
    public partial MatchRowBase? Selected { get; set; }

    public bool HasSelected => Selected is not null;

    /// <summary>Opens the window that replays a match.</summary>
    public Action<MatchRowBase>? ShowReplay { get; set; }

    [RelayCommand]
    private void Replay(MatchRowBase? row)
    {
        if (row is { IsRunning: false })
        {
            ShowReplay?.Invoke(row);
        }
    }

    /// <summary>No match at all, not just none that the filter lets through.</summary>
    [ObservableProperty]
    public partial bool IsEmpty { get; private set; } = true;

    /// <summary>What to do about an empty page.</summary>
    public abstract string EmptyText { get; }

    /// <summary>Counts the clocks down.</summary>
    public void Tick(DateTime utcNow)
    {
        foreach (GameViewModel game in _all.Where(r => r.IsRunning).SelectMany(r => r.Games))
        {
            game.Tick(utcNow);
        }
    }

    /// <summary>A match has started: it is shown.</summary>
    private protected void Add(MatchRowBase row)
    {
        _all.Insert(0, row);
        IsEmpty = false;
        if (Filter == MatchFilter.Over)
        {
            Filter = MatchFilter.All;
        }

        ShowRows(row);
    }

    partial void OnFilterChanged(MatchFilter value) => ShowRows(Selected is { } s && Passes(s) ? s : null);

    private bool Passes(MatchRowBase row) => Filter switch
    {
        MatchFilter.Running => row.IsRunning,
        MatchFilter.Over => !row.IsRunning,
        _ => true,
    };

    private void ShowRows(MatchRowBase? selected)
    {
        // The list box clears the selection when its row disappears, so it is set again afterwards.
        Rows.Clear();
        foreach (MatchRowBase row in _all.Where(Passes))
        {
            Rows.Add(row);
        }

        Selected = selected ?? Rows.FirstOrDefault();
    }
}

/// <summary>The Games page of GGS.</summary>
public sealed class GamesViewModel(Func<GgsBot?> bot) : MatchListViewModel
{
    // GGS uses its match numbers again, so a row is known by its match, not by the number.
    private MatchRow? _running;

    public override string EmptyText => "No match yet. Click Connect GGS, then wait for a request, seek a game in Lobby or challenge someone in Players.";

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
            Add(_running);
        }

        _running?.Update([.. current!.Games.Where(g => GgsParser.MatchIdOf(g.Id) == match!.Id)]);
    }

    /// <summary>A game of a match has ended, perhaps because the match was adjourned.</summary>
    public void GameFinished(GgsGameRecord record) => Find([record])?.Finish(record);

    /// <summary>A match has ended for good.</summary>
    public void MatchFinished(GgsMatchResult result, IReadOnlyList<GgsGameRecord> records) => Find(records)?.Finish(result);

    // These events come before the update in which the match is gone, so it is nearly always the running one.
    private MatchRow? Find(IReadOnlyList<GgsGameRecord> records)
    {
        if (records.Count == 0)
        {
            // The connection was lost.
            return _running;
        }

        string id = GgsParser.MatchIdOf(records[0].Id);
        return _running?.Match.Id == id ? _running : _all.OfType<MatchRow>().FirstOrDefault(r => r.Match.Id == id);
    }
}
