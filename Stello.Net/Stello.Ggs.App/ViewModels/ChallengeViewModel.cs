using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Stello.Ggs.App.ViewModels;

/// <param name="IsAccepted">Some game of this kind gets past the opponent's formula, or may.</param>
public sealed record KindItem(GgsGameKind Kind, string Text, bool IsAccepted)
{
    public string Description => GameTypeHelp.For(Kind);
}

public sealed record ColorItem(char? Color, string Text);

/// <summary>The challenge window: starts with a request the opponent lets through and checks every change.</summary>
public sealed partial class ChallengeViewModel : ObservableObject
{
    private readonly GgsPlayerInfo _player;
    private readonly GgsPlayerInfo? _me;

    /// <param name="warning">Why the opponent's data may be out of date, or null.</param>
    public ChallengeViewModel(GgsPlayerInfo player, GgsPlayerInfo? me, GgsSettings settings, bool registered, string? warning = null)
    {
        Warning = warning;
        _player = player;
        _me = me;
        IsRegistered = registered;
        IReadOnlySet<GgsGameKind> kinds = GgsAcceptance.Kinds(player, me);
        Kinds = [.. GgsGameKinds.All.Select(k => new KindItem(k, KindText(k), kinds.Contains(k)))];

        GgsMatchType type = GgsMatchType.TryParse(settings.SeekType, out GgsMatchType t) && GgsAcceptPolicy.CheckType(t) is null ? t : GgsMatchType.Parse("8");
        GgsClock clock = GgsClock.TryParse(settings.SeekClock, out GgsClock c) && c.Main > TimeSpan.Zero ? c : GgsClock.Parse("05:00//02:00");
        (type, clock, bool rated) = GgsAcceptance.Suggest(player, me, type, clock, settings.AcceptRated, registered);
        GgsChallenge start = GgsChallenge.From(player.Login, type, clock, rated);
        Kind = Kinds.First(k => k.Kind == start.Kind);
        Color = Colors[0];
        Discs = start.Discs;
        Initial = start.Initial;
        Increment = start.Increment;
        Extension = start.Extension;
        OpponentInitial = start.OpponentInitial;
        OpponentIncrement = start.OpponentIncrement;
        OpponentExtension = start.OpponentExtension;
        Rated = start.Rated;
        Check();
    }

    public string Title => $"Challenge {_player.Login}";

    public string Description => _player.Description;

    public string Accepts => $"Accepts: {GgsAcceptance.Summarize(_player, _me)}";

    public string? Warning { get; }

    public bool HasWarning => Warning is not null;

    public bool IsRegistered { get; }

    public string RatedText => IsRegistered ? "Rated" : "Rated (only for a registered login; see the README)";

    public IReadOnlyList<KindItem> Kinds { get; }

    public IReadOnlyList<ColorItem> Colors { get; } = [new(null, "Either"), new('b', "Black"), new('w', "White")];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRandom), nameof(CanChooseColor))]
    public partial KindItem Kind { get; set; }

    [ObservableProperty]
    public partial ColorItem Color { get; set; }

    [ObservableProperty]
    public partial string Discs { get; set; }

    [ObservableProperty]
    public partial string Initial { get; set; }

    [ObservableProperty]
    public partial string Increment { get; set; }

    [ObservableProperty]
    public partial string Extension { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OwnClockForOpponent))]
    public partial bool SameClock { get; set; } = true;

    [ObservableProperty]
    public partial string OpponentInitial { get; set; }

    [ObservableProperty]
    public partial string OpponentIncrement { get; set; }

    [ObservableProperty]
    public partial string OpponentExtension { get; set; }

    [ObservableProperty]
    public partial bool Rated { get; set; }

    public bool IsRandom => Kind.Kind.IsRandom();

    public bool CanChooseColor => Kind.Kind == GgsGameKind.Standard;

    public bool OwnClockForOpponent => !SameClock;

    [ObservableProperty]
    public partial string Verdict { get; private set; } = "";

    /// <summary>True when the values are not valid or the server is certain to refuse.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSend))]
    public partial bool IsRefused { get; private set; }

    public bool CanSend => !IsRefused;

    /// <summary>The request as filled in, or null when it is not valid.</summary>
    public GgsAsk? Ask { get; private set; }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        // The constructor sets the values one by one; the check needs them all.
        if (OpponentExtension is not null && e.PropertyName is not (nameof(Verdict) or nameof(IsRefused) or nameof(CanSend)))
        {
            Check();
        }
    }

    private void Check()
    {
        var challenge = new GgsChallenge(_player.Login)
        {
            Kind = Kind.Kind,
            Discs = Discs,
            Color = CanChooseColor ? Color.Color : null,
            Initial = Initial,
            Increment = Increment,
            Extension = Extension,
            SameClock = SameClock,
            OpponentInitial = OpponentInitial,
            OpponentIncrement = OpponentIncrement,
            OpponentExtension = OpponentExtension,
            Rated = Rated && IsRegistered,
        };
        if (!challenge.TryBuild(out GgsAsk ask, out string error))
        {
            Ask = null;
            Verdict = error;
            IsRefused = true;
            return;
        }

        Ask = ask;
        GgsVerdict verdict = GgsAcceptance.Check(_player, _me, ask, ask.Rated);
        IsRefused = verdict.Kind == GgsVerdictKind.Refused;
        Verdict = verdict.Kind switch
        {
            GgsVerdictKind.Accepted => $"{_player.Login}'s rules let this request through. The player can still decline it.",
            GgsVerdictKind.Unknown => $"Can't tell whether {_player.Login}'s rules let this request through; you can try.",
            _ => $"{_player.Login} refuses this automatically because {string.Join("; ", verdict.Reasons)}."
                + (!ask.Rated && GgsAcceptance.Check(_player, _me, ask, rated: true).Kind == GgsVerdictKind.Accepted
                    ? IsRegistered ? " It fits as a rated game." : " It would fit as a rated game, once Stello's login is registered."
                    : ""),
        };
    }

    private static string KindText(GgsGameKind kind) => kind switch
    {
        GgsGameKind.Standard => "Standard (8)",
        GgsGameKind.Synchro => "Synchro: two games at once (s8)",
        GgsGameKind.Komi => "Komi (8k)",
        GgsGameKind.SynchroRandom => "Synchro, random start (s8r)",
        _ => "Komi, random start (8kr)",
    };
}
