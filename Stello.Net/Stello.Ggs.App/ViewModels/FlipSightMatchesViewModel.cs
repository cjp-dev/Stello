using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using Stello.FlipSight;

namespace Stello.Ggs.App.ViewModels;

/// <summary>A match on FlipSight: two games against a bot, whose discs count together, or one against a person.</summary>
public sealed class FlipSightMatchRow(FlipSightMatchView match, string stello) : MatchRowBase(
    stello, match.Opponent, TypeOf(match), InfoOf(match), match.StartedUtc)
{
    public long Id { get; } = match.Id;

    public DateTime Started { get; } = match.StartedUtc;

    /// <summary>The site numbers games against people differently in its records, so those are found by the opponent and the time.</summary>
    internal FlipSightRecord? RecordIn(IReadOnlyList<FlipSightRecord> records) => match.IsHuman
        ? records.Where(r => r.IsHuman && r.Opponent == Opponent && r.Time >= Started).MinBy(r => r.Time)
        : records.FirstOrDefault(r => !r.IsHuman && r.Id == Id);

    internal void Update(FlipSightMatchView view)
    {
        // The name of a new bot arrives a moment later.
        Opponent = view.Opponent;
        UpdateGames(view.Games);
        double[] values = [.. Games.Select(g => g.Value).OfType<double>()];
        Show(view.IsOver ? view.Result : values.Length == Games.Count && values.Length > 0 ? values.Sum() : null);
        if (view.IsOver)
        {
            IsRunning = false;
            StateText = (view.Outcome switch { "win" => "won", "loss" => "lost", "draw" => "drawn", "aborted" => "aborted", _ => "over" })
                + (view.FinishReason is { } reason and not "discs" ? $", {FlipSightBot.ExplainFinish(reason)}" : "");
        }
    }

    private static string TypeOf(FlipSightMatchView match) => match.IsHuman ? "person" : $"{Minutes(match.TimeLimit)} min";

    private static string InfoOf(FlipSightMatchView match) =>
        (match.IsHuman ? "one game against a person" : match.IsAutomatic ? "automatic match" : "challenge")
        + $" · {Minutes(match.TimeLimit)} min a side"
        + (match.IsHuman ? "" : match.IsRated ? " · rated" : " · unrated")
        + $" · {Math.Abs(match.Id)}";

    internal static string Minutes(TimeSpan time) => time.TotalMinutes.ToString("0.#", CultureInfo.CurrentCulture);
}

/// <summary>The Matches page of FlipSight.</summary>
public sealed partial class FlipSightMatchesViewModel(Func<FlipSightBot?> bot) : MatchListViewModel
{
    public override string EmptyText => "No match yet. Click Connect FlipSight, then challenge a bot in Bots or wait for an automatic match.";

    /// <summary>The bot's state changed.</summary>
    public void Update()
    {
        foreach (FlipSightMatchView match in bot()?.Matches ?? [])
        {
            Show(match);
        }
    }

    /// <summary>A match has ended.</summary>
    public void MatchFinished(FlipSightMatchView match) => Show(match);

    [RelayCommand]
    private void MoveNow() => bot()?.MoveNow();

    private void Show(FlipSightMatchView match)
    {
        // A person's next game in the same room has the same number.
        FlipSightMatchRow? row = _all.OfType<FlipSightMatchRow>().FirstOrDefault(r => r.Id == match.Id && r.Started == match.StartedUtc);
        if (row is null)
        {
            row = new FlipSightMatchRow(match, bot()?.Info?.Name ?? FlipSightBot.EngineName);
            Add(row);
        }

        // An update from before the end may come after it.
        if (row.IsRunning)
        {
            row.Update(match);
        }
    }
}
