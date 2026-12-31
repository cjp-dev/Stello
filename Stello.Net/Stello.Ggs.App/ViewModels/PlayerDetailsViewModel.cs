using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Stello.Ggs.App.ViewModels;

/// <summary>The window about one player: status, matches against Stello, the latest rated matches and the profile.</summary>
/// <param name="players">The Players page, which knows the player and can challenge them.</param>
/// <param name="results">Stello's matches with the current login.</param>
/// <param name="openChat">Shows the conversation with a player.</param>
public sealed partial class PlayerDetailsViewModel(
    string login, Func<GgsBot?> bot, PlayersViewModel players, Func<IReadOnlyList<GgsMatchResult>> results, Action<string> openChat) : ObservableObject
{
    private GgsPlayerDetails? _details;
    private int _against = -1;
    private bool _isLoading;

    public string Login { get; } = login;

    public string Title => $"{Login} — player details";

    [ObservableProperty]
    public partial string Status { get; private set; } = "";

    [ObservableProperty]
    public partial string RatingText { get; private set; } = "";

    [ObservableProperty]
    public partial string Description { get; private set; } = "";

    [ObservableProperty]
    public partial string Accepts { get; private set; } = "";

    /// <summary>Whether GGS has answered.</summary>
    [ObservableProperty]
    public partial string LoadText { get; private set; } = "";

    /// <summary>The matches between the player and Stello, from Stello's side.</summary>
    public ObservableCollection<ResultRow> AgainstStello { get; } = [];

    [ObservableProperty]
    public partial string AgainstText { get; private set; } = "";

    /// <summary>The player's latest rated matches, from the player's side.</summary>
    public ObservableCollection<ResultRow> Recent { get; } = [];

    [ObservableProperty]
    public partial string RecentText { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRatings))]
    public partial IReadOnlyList<RatingSeries> Ratings { get; private set; } = [];

    public bool HasRatings => Ratings.Count > 0;

    /// <summary>All that GGS and its Othello service say about the player.</summary>
    [ObservableProperty]
    public partial string Profile { get; private set; } = "";

    /// <summary>Asks GGS for the details; shows what has arrived after at most 5 seconds.</summary>
    public async Task LoadAsync()
    {
        if (_isLoading || bot() is not { Status: GgsStatus.Ready } current)
        {
            Update();
            return;
        }

        _isLoading = true;
        Update();
        GgsPlayerDetails details = await current.FetchDetailsAsync(Login);
        _isLoading = false;
        // Keep what was shown before if GGS did not answer this time.
        _details = new GgsPlayerDetails(Login)
        {
            History = details.History ?? _details?.History,
            Finger = details.Finger ?? _details?.Finger,
            Profile = details.Profile ?? _details?.Profile,
            IsKnown = details.IsKnown,
            IsComplete = details.IsComplete,
        };
        ShowDetails(_details);
        Update();
    }

    /// <summary>The bot's state, the list of players or the results changed.</summary>
    public void Update()
    {
        PlayerRow? row = players.Find(Login);
        Status = row?.Status ?? "–";
        Accepts = row is { Accepts.Length: > 0 } ? $"Accepts: {row.Accepts}" : "";
        Description = row?.Description is { Length: > 0 } text ? text : _details?.Profile?.Description ?? "";
        IReadOnlyDictionary<string, GgsRating> ratings = CurrentRatings(row);
        RatingText = ratings.Count == 0 ? "No rated games"
            : string.Join("   ", ratings.Select(r => string.Create(CultureInfo.CurrentCulture, $"{r.Key}: {r.Value.Rating:0} ±{r.Value.Deviation:0}")));
        LoadText = _isLoading ? "Asking GGS…"
            : bot()?.Status != GgsStatus.Ready ? "Connect to see the latest matches and the profile."
            : _details is null ? ""
            : !_details.IsKnown ? $"GGS doesn't know {Login}."
            : _details.IsComplete ? "" : "GGS did not send everything; press Refresh to ask again.";

        ShowAgainst();
        RefreshCommand.NotifyCanExecuteChanged();
        ChallengeCommand.NotifyCanExecuteChanged();
        ChatCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private Task RefreshAsync()
    {
        // The status comes from the list of who is online.
        bot()?.RefreshPlayers(GgsPlayersRefresh.Opened);
        return LoadAsync();
    }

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

    private bool CanRefresh() => !_isLoading && bot()?.Status == GgsStatus.Ready;

    [RelayCommand(CanExecute = nameof(CanChallenge))]
    private void Challenge() => players.ChallengeCommand.Execute(players.Find(Login));

    private bool CanChallenge() => players.Find(Login) is { } row && players.ChallengeCommand.CanExecute(row);

    [RelayCommand(CanExecute = nameof(CanChat))]
    private void Chat() => openChat(Login);

    private bool CanChat() => players.Find(Login)?.IsOther != false;

    private IReadOnlyDictionary<string, GgsRating> CurrentRatings(PlayerRow? row) =>
        _details?.Finger?.Ratings ?? row?.Player.Ratings ?? new Dictionary<string, GgsRating>();

    private void ShowDetails(GgsPlayerDetails details)
    {
        if (details.History is { } history)
        {
            List<GgsMatchResult> matches = [.. history.Games.Select(g => GgsMatchResult.From(g, Login)).OrderByDescending(m => m.Time)];
            Recent.Clear();
            foreach (GgsMatchResult match in matches)
            {
                Recent.Add(new ResultRow(match));
            }

            RecentText = matches.Count == 0 ? $"{Login} has played no rated matches." : ResultRow.Summary(matches);
            Ratings = RatingSeries.From(
                matches.Select(m => (m.Time, m.RatingKey, m.Rating, m.NewRating, $"{m.Type} against {m.Opponent}: {ResultRow.Signed(m.Result)}")),
                CurrentRatings(null));
        }

        var profile = new List<string>();
        if (details.Profile is { } general)
        {
            profile.AddRange(["GGS", .. general.Lines, ""]);
        }

        if (details.Finger is { } finger)
        {
            profile.AddRange(["Othello service", .. finger.Lines]);
        }

        Profile = string.Join(Environment.NewLine, profile);
    }

    private void ShowAgainst()
    {
        List<GgsMatchResult> matches = [.. results().Where(m => m.Opponent == Login)];
        if (matches.Count == _against)
        {
            return;
        }

        _against = matches.Count;
        AgainstStello.Clear();
        foreach (GgsMatchResult match in matches)
        {
            AgainstStello.Add(new ResultRow(match));
        }

        AgainstText = matches.Count == 0 ? $"Stello has not played against {Login} yet." : ResultRow.Summary(matches);
    }
}
