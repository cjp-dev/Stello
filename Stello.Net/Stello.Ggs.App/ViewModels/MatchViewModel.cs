using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Stello.Ggs.App.ViewModels;

/// <summary>An adjourned game in the list.</summary>
public sealed record AdjournedItem(GgsStoredGame Game, string Login)
{
    public string Text => $"{Game.Opponent(Login)}  {Game.Type}" + (Game.Time is { } time ? $"  {time.ToLocalTime():g}" : "");
}

/// <summary>Ending the running match, and the adjourned games that can be resumed.</summary>
public sealed partial class MatchViewModel(Func<GgsBot?> bot) : ObservableObject
{
    /// <summary>Asks the view for a yes or no: title and question.</summary>
    public Func<string, string, bool>? Confirm { get; set; }

    public ObservableCollection<AdjournedItem> Adjourned { get; } = [];

    [ObservableProperty]
    public partial bool IsPlaying { get; private set; }

    [ObservableProperty]
    public partial bool HasAdjourned { get; private set; }

    [RelayCommand(CanExecute = nameof(CanAdjourn))]
    private void Adjourn()
    {
        if (bot() is not { CurrentMatch: { } match } current)
        {
            return;
        }

        string opponent = match.Opponent(current.Login).Name;
        if (Ask("Adjourn the match", match.Rated
            ? $"Adjourn the match against {opponent}?\n\nGGS keeps it, and you can both resume it later. There is no deadline."
            : $"End the match against {opponent} without a result?\n\nIt is unrated, and GGS keeps only rated matches: it can't be resumed.", match))
        {
            current.Adjourn();
        }
    }

    private bool CanAdjourn() => bot() is { Status: GgsStatus.Ready, CurrentMatch.IsTournament: false };

    [RelayCommand(CanExecute = nameof(CanResign))]
    private void Resign()
    {
        if (bot() is not { CurrentMatch: { } match } current)
        {
            return;
        }

        string opponent = match.Opponent(current.Login).Name;
        if (Ask("Resign", $"Resign against {opponent}?\n\n"
            + (match.Type.Synchro ? "Stello loses both games with the largest possible score." : "Stello loses with the largest possible score."), match))
        {
            current.Resign();
        }
    }

    private bool CanResign() => bot() is { Status: GgsStatus.Ready, CurrentMatch: not null };

    [RelayCommand(CanExecute = nameof(CanResume))]
    private void Resume(AdjournedItem? item)
    {
        if (item is not null)
        {
            bot()?.Resume(item.Game.Id);
        }
    }

    private bool CanResume(AdjournedItem? item) => bot() is { Status: GgsStatus.Ready, IsPlaying: false, LearningStatus: null, CurrentTournament: null };

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private void RefreshAdjourned() => bot()?.RefreshAdjourned();

    private bool CanRefresh() => bot() is { Status: GgsStatus.Ready };

    /// <summary>The bot's state changed.</summary>
    public void Update()
    {
        GgsBot? current = bot();
        IsPlaying = current?.CurrentMatch is not null;
        IReadOnlyList<GgsStoredGame> games = current?.Adjourned ?? [];
        if (!games.SequenceEqual(Adjourned.Select(a => a.Game)))
        {
            Adjourned.Clear();
            foreach (GgsStoredGame game in games)
            {
                Adjourned.Add(new AdjournedItem(game, current!.Login));
            }
        }

        HasAdjourned = Adjourned.Count > 0;
        AdjournCommand.NotifyCanExecuteChanged();
        ResignCommand.NotifyCanExecuteChanged();
        ResumeCommand.NotifyCanExecuteChanged();
        RefreshAdjournedCommand.NotifyCanExecuteChanged();
    }

    // The match may end, and even the next one start, while the question is open.
    private bool Ask(string title, string question, GgsMatchMessage match) =>
        Confirm?.Invoke(title, question) == true && bot()?.CurrentMatch?.Id == match.Id;
}
