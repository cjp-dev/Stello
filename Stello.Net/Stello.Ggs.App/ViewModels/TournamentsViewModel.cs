using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Stello.Ggs.App.ViewModels;

/// <summary>A tournament in the list.</summary>
public sealed partial class TournamentItem(int id) : ObservableObject
{
    public const string Coming = "NOW AND COMING";
    public const string Finished = "FINISHED";

    public int Id { get; } = id;

    public string Title => $"Tournament {Id}";

    /// <summary>The heading it stands under.</summary>
    [ObservableProperty]
    public partial string Group { get; internal set; } = Coming;

    [ObservableProperty]
    public partial string Type { get; internal set; } = "";

    /// <summary>When it starts, how far it is, or who won.</summary>
    [ObservableProperty]
    public partial string Text { get; internal set; } = "";

    [ObservableProperty]
    public partial bool IsJoined { get; internal set; }
}

/// <summary>Someone who takes part in a tournament that has not started.</summary>
public sealed record EntrantRow(string Login, double? Rating, bool? IsOnline, bool IsStello)
{
    public string RatingText => Rating?.ToString("0", CultureInfo.CurrentCulture) ?? "";

    public string OnlineText => IsOnline switch { true => "online", false => "offline", null => "" };
}

/// <summary>What a player scored against one opponent.</summary>
/// <param name="IsSelf">The player's own column.</param>
public sealed record CrossCell(string Player, string Opponent, int Wins, int Draws, int Losses, double Discs, bool IsSelf)
{
    public int Games => Wins + Draws + Losses;

    public double Points => Wins + Draws / 2.0;

    public string Text => Games == 0 ? "" : Points.ToString("0.#", CultureInfo.CurrentCulture);

    public bool IsGood => Games > 0 && Wins > Losses;

    public bool IsBad => Games > 0 && Wins < Losses;

    public string? Hint => Games == 0
        ? null
        : $"{Player} against {Opponent}: {Wins} won, {Draws} drawn, {Losses} lost, average {ResultRow.Signed(Discs / Games)} discs. Click to see the games.";
}

/// <summary>A player's line in the crosstable.</summary>
/// <param name="Cells">One for every player, in the order of the lines.</param>
public sealed record CrossRow(int Rank, string Login, double Points, int Wins, int Draws, int Losses, double Discs, bool IsStello, IReadOnlyList<CrossCell> Cells)
{
    public string PointsText => Points.ToString("0.0", CultureInfo.CurrentCulture);

    public string WonText => $"{Wins}–{Draws}–{Losses}";

    public string DiscsText => Discs.ToString("+0.0;−0.0;0.0", CultureInfo.CurrentCulture);
}

/// <summary>A match of a tournament.</summary>
public sealed record TournamentGameRow(GgsPairing Pairing, bool IsStello)
{
    public int Round => Pairing.Round;

    public string Black => Pairing.First;

    public string White => Pairing.State == GgsPairingState.Bye ? "–" : Pairing.Second;

    public double? Result => Pairing.Result;

    public string ResultText => Pairing.State switch
    {
        GgsPairingState.Bye => "no opponent",
        GgsPairingState.Playing => "playing",
        GgsPairingState.Unstarted => "",
        _ => ResultRow.Signed(Pairing.Result) is { Length: > 0 } text ? text : "0",
    };

    public string Winner => Pairing.Result switch { > 0 => Pairing.First, < 0 => Pairing.Second, 0 => "drawn", _ => "" };
}

/// <summary>The Tournaments page: the tournaments of GGS's director <c>/td</c>, their tables and games, and joining them.</summary>
public sealed partial class TournamentsViewModel(Func<GgsBot?> bot, TimeProvider? time = null) : ObservableObject
{
    public const string Everyone = "Everyone";
    public const string AllRounds = "All rounds";

    // How often the results of the round being played are asked for while the page is shown: the director only tells
    // them when the round has ended.
    private static readonly TimeSpan RoundInterval = TimeSpan.FromSeconds(30);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private (GgsBot?, int Version, GgsStatus?, int Players, string? Login)? _shown;
    private long _roundAsked;
    private bool _updating;

    /// <summary>The tournaments: announced and running ones first.</summary>
    public ObservableCollection<TournamentItem> Items { get; } = [];

    [ObservableProperty]
    public partial TournamentItem? Selected { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTournament))]
    public partial GgsTournament? Tournament { get; private set; }

    public bool HasTournament => Tournament is not null;

    /// <summary>Said instead of a tournament when there is none to show.</summary>
    [ObservableProperty]
    public partial string EmptyText { get; private set; } = "";

    /// <summary>E.g. <c>running · Stello takes part</c>.</summary>
    [ObservableProperty]
    public partial string StateText { get; private set; } = "";

    /// <summary>The type, clock and rounds in words.</summary>
    [ObservableProperty]
    public partial string RulesText { get; private set; } = "";

    /// <summary>When it starts, or how far the round is.</summary>
    [ObservableProperty]
    public partial string RoundText { get; private set; } = "";

    /// <summary>The part of the rounds that is finished, 0–100.</summary>
    [ObservableProperty]
    public partial double Progress { get; private set; }

    [ObservableProperty]
    public partial bool HasStarted { get; private set; }

    /// <summary>Why the director or Stello refused to join or leave this tournament.</summary>
    [ObservableProperty]
    public partial string? Problem { get; private set; }

    /// <summary>What it means that Stello takes part.</summary>
    [ObservableProperty]
    public partial string? HoldText { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<EntrantRow> Entrants { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<CrossRow> Table { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<TournamentGameRow> Games { get; private set; } = [];

    /// <summary>The games are shown, not the crosstable.</summary>
    [ObservableProperty]
    public partial bool ShowsGames { get; set; }

    /// <summary>The players to filter the games by; the first choice is everyone.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> Players { get; private set; } = [Everyone];

    [ObservableProperty]
    public partial IReadOnlyList<string> Rounds { get; private set; } = [AllRounds];

    [ObservableProperty]
    public partial string Player { get; set; } = Everyone;

    [ObservableProperty]
    public partial string Opponent { get; set; } = Everyone;

    [ObservableProperty]
    public partial string Round { get; set; } = AllRounds;

    /// <summary>What the chosen player scored in the games shown.</summary>
    [ObservableProperty]
    public partial string GamesSummary { get; private set; } = "";

    [ObservableProperty]
    public partial bool CanLeave { get; private set; }

    [ObservableProperty]
    public partial bool OffersJoin { get; private set; }

    /// <summary>Why Join is disabled, or what it does.</summary>
    [ObservableProperty]
    public partial string JoinHint { get; private set; } = "";

    /// <summary>Tournaments that take players, for the menu.</summary>
    public int OpenCount => bot() is { Status: GgsStatus.Ready } current ? current.Tournaments.Count(t => t.State == GgsTournamentState.Announced && t.IsOpen != false) : 0;

    /// <summary>The page is on the screen.</summary>
    public bool IsShown
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            if (value)
            {
                Refresh();
            }
        }
    }

    /// <summary>Opens the window about a player.</summary>
    public Action<string>? ShowDetails { get; set; }

    /// <summary>Opens the window that replays a match.</summary>
    public Action<GgsTournament, GgsPairing>? ShowReplay { get; set; }

    [RelayCommand]
    private void Replay(TournamentGameRow? row)
    {
        if (row is { Pairing.State: GgsPairingState.Finished } && Tournament is { } tournament)
        {
            ShowReplay?.Invoke(tournament, row.Pairing);
        }
    }

    /// <summary>The bot's state changed.</summary>
    public void Update()
    {
        GgsBot? current = bot();
        var key = (current, current?.TournamentsVersion ?? 0, current?.Status, current?.PlayersVersion ?? 0, current?.Login);
        if (_shown == key)
        {
            return;
        }

        _shown = key;
        ShowList(current);
        ShowTournament();
    }

    /// <summary>Counts down, and asks for the round's results from time to time.</summary>
    public void Tick()
    {
        if (!IsShown || bot() is not { } current)
        {
            return;
        }

        IReadOnlyList<GgsTournament> tournaments = current.Tournaments;
        foreach (TournamentItem item in Items)
        {
            if (tournaments.FirstOrDefault(t => t.Id == item.Id) is { NextStart: not null } tournament)
            {
                item.Text = Describe(tournament);
            }
        }

        if (Tournament is { NextStart: not null } shown)
        {
            RoundText = DescribeRound(shown);
        }

        if (Tournament is { State: GgsTournamentState.Running } running && _time.GetElapsedTime(_roundAsked) >= RoundInterval)
        {
            _roundAsked = _time.GetTimestamp();
            current.RefreshRound(running.Id);
        }
    }

    [RelayCommand]
    private void Refresh()
    {
        bot()?.RefreshTournaments();
        if (Selected is { } item)
        {
            bot()?.OpenTournament(item.Id);
        }

        _roundAsked = _time.GetTimestamp();
    }

    [RelayCommand(CanExecute = nameof(CanJoin))]
    private void Join()
    {
        if (Tournament is { } tournament)
        {
            bot()?.JoinTournament(tournament.Id);
        }
    }

    private bool CanJoin() => OffersJoin && Tournament is { } tournament && bot()?.CheckJoin(tournament) is null;

    [RelayCommand(CanExecute = nameof(CanLeave))]
    private void Withdraw()
    {
        if (Tournament is { } tournament)
        {
            bot()?.WithdrawTournament(tournament.Id);
        }
    }

    /// <summary>A click in the crosstable: the games between the two players.</summary>
    [RelayCommand]
    private void ShowCell(CrossCell? cell)
    {
        if (cell is not { Games: > 0 })
        {
            return;
        }

        Filter(cell.Player, cell.Opponent);
    }

    /// <summary>A click on a name in the crosstable: the games of that player.</summary>
    [RelayCommand]
    private void ShowPlayer(CrossRow? row)
    {
        if (row is not null)
        {
            Filter(row.Login, Everyone);
        }
    }

    [RelayCommand]
    private void Details(string? login)
    {
        if (login is { Length: > 0 })
        {
            ShowDetails?.Invoke(login);
        }
    }

    private void Filter(string player, string opponent)
    {
        _updating = true;
        Round = AllRounds;
        Player = player;
        Opponent = opponent;
        _updating = false;
        ShowGames();
        ShowsGames = true;
    }

    partial void OnSelectedChanged(TournamentItem? value)
    {
        if (_updating)
        {
            return;
        }

        if (value is not null)
        {
            bot()?.OpenTournament(value.Id);
            _roundAsked = _time.GetTimestamp();
        }

        ShowTournament();
    }

    partial void OnPlayerChanged(string value) => ShowGames();

    partial void OnOpponentChanged(string value) => ShowGames();

    partial void OnRoundChanged(string value) => ShowGames();

    private void ShowList(GgsBot? current)
    {
        // The tournaments of an earlier session stay on the page after it ended.
        IReadOnlyList<GgsTournament> tournaments = current?.Tournaments ?? [];
        List<GgsTournament> ordered = [.. tournaments.Where(t => !IsFinished(t)).OrderBy(t => t.HasStarted ? 0 : 1).ThenBy(t => t.Id), .. tournaments.Where(IsFinished)];
        int? selected = Selected?.Id;
        _updating = true;
        var items = Items.ToDictionary(i => i.Id);
        if (!ordered.Select(t => t.Id).SequenceEqual(Items.Select(i => i.Id)))
        {
            Items.Clear();
            foreach (GgsTournament tournament in ordered)
            {
                TournamentItem item = items.GetValueOrDefault(tournament.Id) ?? new TournamentItem(tournament.Id);
                Fill(item, tournament, current!);
                Items.Add(item);
            }
        }
        else
        {
            foreach (GgsTournament tournament in ordered)
            {
                Fill(items[tournament.Id], tournament, current!);
            }
        }

        Selected = Items.FirstOrDefault(i => i.Id == selected);
        _updating = false;
        if (Selected is null && Items.Count > 0)
        {
            // Stello's own tournament, else the first one.
            Selected = Items.FirstOrDefault(i => i.IsJoined) ?? Items[0];
        }

        EmptyText = Items.Count > 0
            ? "Choose a tournament."
            : current is not { Status: GgsStatus.Ready }
                ? "Connect to see the tournaments on GGS."
                : current.IsDirectorMissing
                    ? "GGS's tournament director is not there at the moment."
                    : current.TournamentsUpdated is null
                        ? "Asking GGS for its tournaments…"
                        : "There are no tournaments on GGS at the moment. They are usually announced a few minutes to half an hour before they start.";
    }

    private static bool IsFinished(GgsTournament t) => t.State is GgsTournamentState.Over or GgsTournamentState.Cancelled;

    private void Fill(TournamentItem item, GgsTournament tournament, GgsBot current)
    {
        item.Group = IsFinished(tournament) ? TournamentItem.Finished : TournamentItem.Coming;
        item.Type = tournament.Type;
        item.Text = Describe(tournament);
        item.IsJoined = tournament.Includes(current.Login) && !IsFinished(tournament);
    }

    private void ShowTournament()
    {
        GgsBot? current = bot();
        GgsTournament? before = Tournament;
        GgsTournament? t = Selected is { } item ? current?.Tournaments.FirstOrDefault(x => x.Id == item.Id) : null;
        Tournament = t;
        if (t is null || current is null)
        {
            return;
        }

        string me = current.Login;
        bool joined = t.Includes(me);
        HasStarted = t.HasStarted;
        StateText = DescribeState(t) + (joined && !IsFinished(t) ? " · Stello takes part" : joined ? " · Stello took part" : "");
        RulesText = DescribeRules(t);
        RoundText = DescribeRound(t);
        Progress = t.Rounds > 0 ? 100.0 * t.RoundsPlayed / t.Rounds : 0;
        Problem = current.TournamentProblem is { } problem && problem.Id == t.Id ? problem.Text : null;
        HoldText = current.CurrentTournament == t.Id
            ? "Stello takes no other games until this tournament is over. Every match starts by itself; stay connected, because the clocks run in any case."
            : null;

        bool canChange = t.IsLive && (!t.HasStarted || t.IsSwiss == true);
        OffersJoin = !joined && !IsFinished(t);
        CanLeave = joined && canChange && current.Status == GgsStatus.Ready;
        JoinHint = joined
            ? CanLeave ? "Leave the tournament" : "Nobody can leave a round robin tournament after it has started"
            : current.CheckJoin(t) ?? "Let Stello play in this tournament. It takes no other games until the tournament is over.";
        JoinCommand.NotifyCanExecuteChanged();
        WithdrawCommand.NotifyCanExecuteChanged();

        IReadOnlyList<GgsPlayerInfo> players = current.Players;
        string ratingKey = GgsMatchType.TryParse(t.Type, out GgsMatchType type) ? type.RatingKey : "8";
        Entrants = [.. t.Players.Select(p =>
        {
            GgsPlayerInfo? info = players.FirstOrDefault(i => i.Login == p);
            double? rating = info?.Ratings.TryGetValue(ratingKey, out GgsRating? r) == true ? r.Rating : null;
            return new EntrantRow(p, rating, info?.IsOnline, p == me);
        }).OrderByDescending(e => e.Rating ?? 0).ThenBy(e => e.Login, StringComparer.OrdinalIgnoreCase)];

        if (before?.Id != t.Id || !ReferenceEquals(before.Pairings, t.Pairings) || !ReferenceEquals(before.Ranking, t.Ranking) || !ReferenceEquals(before.Players, t.Players))
        {
            Table = MakeTable(t, me);
            List<string> names = [Everyone, .. Table.Select(r => r.Login).Order(StringComparer.OrdinalIgnoreCase)];
            List<string> rounds = [AllRounds, .. t.Pairings.Select(p => p.Round).Distinct().Order().Select(r => $"Round {r}")];
            _updating = true;
            string player = Player, opponent = Opponent, round = Round;
            bool same = before?.Id == t.Id;
            if (!names.SequenceEqual(Players))
            {
                Players = names;
            }

            if (!rounds.SequenceEqual(Rounds))
            {
                Rounds = rounds;
            }

            Player = same && names.Contains(player) ? player : Everyone;
            Opponent = same && names.Contains(opponent) ? opponent : Everyone;
            Round = same && rounds.Contains(round) ? round : AllRounds;
            _updating = false;
            ShowGames();
        }
    }

    private void ShowGames()
    {
        if (_updating || Tournament is not { } t)
        {
            return;
        }

        string me = bot()?.Login ?? "";
        // A choice is null for a moment while its list is replaced.
        string? player = Player is null or Everyone ? null : Player, opponent = Opponent is null or Everyone ? null : Opponent;
        (player, opponent) = (player ?? opponent, player is null ? null : opponent);
        List<GgsPairing> games = [.. t.Pairings.Where(p =>
            (Round is null or AllRounds || $"Round {p.Round}" == Round)
            && (player is null || p.Includes(player))
            && (opponent is null || p.Includes(opponent)))];
        Games = [.. games.Select(p => new TournamentGameRow(p, p.Includes(me)))];
        if (player is null)
        {
            GamesSummary = "";
            return;
        }

        double[] results = [.. games.Select(g => g.ResultFor(player)).OfType<double>()];
        GamesSummary = $"{player}{(opponent is null ? "" : $" against {opponent}")}: {results.Count(r => r > 0)} won, {results.Count(r => r == 0)} drawn, {results.Count(r => r < 0)} lost"
            + (results.Length == 0 ? "" : $", average {ResultRow.Signed(results.Average())} discs");
    }

    /// <summary>The crosstable, in the director's order. While that has not arrived, the order comes from the games.</summary>
    internal static IReadOnlyList<CrossRow> MakeTable(GgsTournament t, string me)
    {
        var cells = new Dictionary<(string, string), CrossCell>();
        var byes = new Dictionary<string, int>();
        foreach (GgsPairing p in t.Pairings)
        {
            if (p.State == GgsPairingState.Bye)
            {
                byes[p.First] = byes.GetValueOrDefault(p.First) + (p.Round <= t.RoundsPlayed ? 1 : 0);
            }
            else if (p.Result is double result)
            {
                Add(p.First, p.Second, result);
                Add(p.Second, p.First, -result);
            }
        }

        IEnumerable<GgsRanking> ranking = t.Ranking;
        HashSet<string> ranked = [.. t.Ranking.Select(r => r.Login)];
        IEnumerable<string> others = t.Players.Concat(t.Pairings.SelectMany(p => new[] { p.First, p.Second })).Where(p => p.Length > 0 && !ranked.Contains(p)).Distinct();
        List<GgsRanking> rows = [.. ranking, .. others.Select(FromGames).OrderByDescending(r => r.Points).ThenByDescending(r => r.AverageDiscs).ThenBy(r => r.Login, StringComparer.OrdinalIgnoreCase)];
        return [.. rows.Select((r, i) => new CrossRow(i + 1, r.Login, r.Points, r.Wins, r.Draws, r.Losses, r.AverageDiscs, r.Login == me,
            [.. rows.Select(o => o.Login == r.Login
                ? new CrossCell(r.Login, r.Login, 0, 0, 0, 0, IsSelf: true)
                : cells.GetValueOrDefault((r.Login, o.Login)) ?? new CrossCell(r.Login, o.Login, 0, 0, 0, 0, IsSelf: false))]))];

        void Add(string player, string opponent, double result)
        {
            CrossCell old = cells.GetValueOrDefault((player, opponent)) ?? new CrossCell(player, opponent, 0, 0, 0, 0, IsSelf: false);
            cells[(player, opponent)] = old with
            {
                Wins = old.Wins + (result > 0 ? 1 : 0),
                Draws = old.Draws + (result == 0 ? 1 : 0),
                Losses = old.Losses + (result < 0 ? 1 : 0),
                Discs = old.Discs + result,
            };
        }

        GgsRanking FromGames(string player)
        {
            List<CrossCell> own = [.. cells.Values.Where(c => c.Player == player)];
            int bye = byes.GetValueOrDefault(player), wins = own.Sum(c => c.Wins) + bye, draws = own.Sum(c => c.Draws), losses = own.Sum(c => c.Losses);
            int games = wins + draws + losses;
            return new GgsRanking(player, wins + draws / 2.0, wins, draws, losses, games == 0 ? 0 : own.Sum(c => c.Discs) / games, 0);
        }
    }

    private static string DescribeState(GgsTournament t) => t.State switch
    {
        GgsTournamentState.Announced => t.IsOpen == false ? "closed for new players" : "takes players",
        GgsTournamentState.Running or GgsTournamentState.Break => "running",
        GgsTournamentState.Over => "finished",
        GgsTournamentState.Cancelled => "cancelled",
        _ => "interrupted",
    };

    private string Describe(GgsTournament t) => t.State switch
    {
        GgsTournamentState.Announced => StartText(t),
        GgsTournamentState.Running or GgsTournamentState.Break => $"round {t.CurrentRound} of {t.Rounds}",
        GgsTournamentState.Over => t.Winner is null ? "finished" : $"winner {t.Winner}",
        GgsTournamentState.Cancelled => "cancelled",
        _ => "waits for its director",
    };

    private string StartText(GgsTournament t) => t.StoppedSince is not null ? "held by its director" : t.NextStart is { } start ? $"starts in {Left(start)}" : "announced";

    private string DescribeRound(GgsTournament t)
    {
        switch (t.State)
        {
            case GgsTournamentState.Announced:
                return char.ToUpper(StartText(t)[0], CultureInfo.CurrentCulture) + StartText(t)[1..];

            case GgsTournamentState.Running:
                List<GgsPairing> games = [.. t.Pairings.Where(p => p.Round == t.CurrentRound && p.State != GgsPairingState.Bye)];
                return $"Round {t.CurrentRound} of {t.Rounds}"
                    + (games.Count == 0 ? "" : $" · {games.Count(p => p.State == GgsPairingState.Finished)} of {games.Count} matches finished");

            case GgsTournamentState.Break:
                return $"{t.RoundsPlayed} of {t.Rounds} rounds played · " + (t.StoppedSince is not null
                    ? "the next one is held by the director"
                    : t.NextStart is { } next ? $"round {t.CurrentRound} starts in {Left(next)}" : "a moment until the next one");

            case GgsTournamentState.Over:
                return $"{t.Rounds} {(t.Rounds == 1 ? "round" : "rounds")}" + (t.Winner is null ? "" : $" · won by {t.Winner}");

            case GgsTournamentState.Cancelled:
                return "The tournament was cancelled";

            default:
                return $"{t.RoundsPlayed} of {t.Rounds} rounds played · waits for its director to continue it";
        }
    }

    private static string DescribeRules(GgsTournament t)
    {
        var parts = new List<string> { t.Type, t.Clock };
        if (t.IsSwiss is { } swiss)
        {
            // Before the start a round robin only says how often everyone meets everyone.
            parts.Add(swiss
                ? $"Swiss system, {t.Rounds} rounds"
                : t.HasStarted
                    ? $"round robin, {t.Rounds} rounds"
                    : t.Rounds == 1 ? "round robin, everyone meets everyone once" : $"round robin, everyone meets everyone {t.Rounds} times");
        }

        parts.Add($"{t.PlayerCount} {(t.PlayerCount == 1 ? "player" : "players")}");
        if (t.Director.Length > 0)
        {
            parts.Add($"director {t.Director}");
        }

        return string.Join(" · ", parts.Where(p => p.Length > 0));
    }

    private string Left(DateTime start)
    {
        TimeSpan left = start - _time.GetUtcNow().UtcDateTime;
        return left <= TimeSpan.Zero ? "a moment" : $"{(int)left.TotalMinutes}:{left.Seconds:00}";
    }
}
