using System.Windows;
using Stello.Ggs.App.Services;

namespace Stello.Ggs.App.Views;

/// <summary>Edits a copy of the settings; <see cref="Result"/> holds them after OK.</summary>
public partial class SettingsWindow : Window
{
    private readonly SettingsForm _form;

    public SettingsWindow(SavedSettings current)
    {
        InitializeComponent();
        _form = new SettingsForm(current);
        DataContext = _form;
        Password.Password = current.Ggs.Password;
        ChatPassword.Password = current.Ggs.ChatPassword;
        ShowFormulaEffect();
    }

    public SavedSettings? Result { get; private set; }

    private void OnFormulaFromRules(object sender, RoutedEventArgs e) => Formula.Text = _form.FormulaFromRules();

    private void OnFormulaChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => ShowFormulaEffect();

    private void ShowFormulaEffect() => FormulaEffect.Text = _form?.FormulaEffect(Formula.Text) ?? "";

    private void OnOk(object sender, RoutedEventArgs e)
    {
        string? error = _form.Validate();
        if (error is not null)
        {
            QuestionWindow.Tell(this, Title, error);
            return;
        }

        Result = _form.ToSettings(Password.Password, ChatPassword.Password);
        DialogResult = true;
    }
}

/// <summary>The settings as the dialog binds them (clock limits in minutes).</summary>
public sealed class SettingsForm(SavedSettings current)
{
    private readonly GgsSettings _ggs = current.Ggs.Clone();

    public string Host { get => _ggs.Host; set => _ggs.Host = value.Trim(); }

    public int Port { get => _ggs.Port; set => _ggs.Port = value; }

    public string Login { get => _ggs.Login; set => _ggs.Login = value.Trim(); }

    public string ChatLogin { get => _ggs.ChatLogin; set => _ggs.ChatLogin = value.Trim(); }

    public bool RememberPassword { get; set; } = current.RememberPassword;

    public bool PublicChat { get => _ggs.PublicChat; set => _ggs.PublicChat = value; }

    public bool AutoReconnect { get => _ggs.AutoReconnect; set => _ggs.AutoReconnect = value; }

    public int Threads { get => _ggs.Threads; set => _ggs.Threads = value; }

    public int HashBits { get => _ggs.HashBits; set => _ggs.HashBits = value; }

    public bool UseBook { get => _ggs.UseBook; set => _ggs.UseBook = value; }

    public bool Ponder { get => _ggs.Ponder; set => _ggs.Ponder = value; }

    public bool SaveGames { get => _ggs.SaveGames; set => _ggs.SaveGames = value; }

    public bool LearnFromGames { get => _ggs.LearnFromGames; set => _ggs.LearnFromGames = value; }

    public double LearningSecondsPerMove { get => _ggs.LearningSecondsPerMove; set => _ggs.LearningSecondsPerMove = value; }

    public int LearningWorkers { get => _ggs.LearningWorkers; set => _ggs.LearningWorkers = value; }

    public double LearningBudgetMinutes { get => _ggs.LearningBudgetMinutes; set => _ggs.LearningBudgetMinutes = value; }

    public int Open { get => _ggs.Open; set => _ggs.Open = value; }

    public double MinMinutes { get => _ggs.MinTime.TotalMinutes; set => _ggs.MinTime = TimeSpan.FromMinutes(value); }

    public double MaxMinutes { get => _ggs.MaxTime.TotalMinutes; set => _ggs.MaxTime = TimeSpan.FromMinutes(value); }

    public bool RequireEqualClocks { get => _ggs.RequireEqualClocks; set => _ggs.RequireEqualClocks = value; }

    public bool ExplainDeclines { get => _ggs.ExplainDeclines; set => _ggs.ExplainDeclines = value; }

    public bool AutoAccept { get => _ggs.AutoAccept; set => _ggs.AutoAccept = value; }

    public bool AcceptGlobalRequests { get => _ggs.AcceptGlobalRequests; set => _ggs.AcceptGlobalRequests = value; }

    public bool AcceptRated { get => _ggs.AcceptRated; set => _ggs.AcceptRated = value; }

    public bool AcceptUnrated { get => _ggs.AcceptUnrated; set => _ggs.AcceptUnrated = value; }

    public bool AcceptSynchro { get => _ggs.AcceptSynchro; set => _ggs.AcceptSynchro = value; }

    public bool AcceptKomi { get => _ggs.AcceptKomi; set => _ggs.AcceptKomi = value; }

    public bool AcceptRandom { get => _ggs.AcceptRandom; set => _ggs.AcceptRandom = value; }

    public bool AcceptInvitations { get => _ggs.AcceptInvitations; set => _ggs.AcceptInvitations = value; }

    public bool ResumeAutomatically { get => _ggs.ResumeAutomatically; set => _ggs.ResumeAutomatically = value; }

    /// <summary>The formula as typed.</summary>
    public string DeclineFormula { get; set; } = current.Ggs.DeclineFormula ?? "";

    public string FormulaFromRules() => GgsAcceptPolicy.ToFormula(_ggs);

    /// <summary>What others can ask Stello for with this formula.</summary>
    public string FormulaEffect(string text)
    {
        text = text.Trim();
        if (text.Length == 0)
        {
            return _ggs.DeclineFormula is null
                ? "Not set here; a formula already stored on the server stays as it is."
                : "GGS refuses nothing; Stello applies the rules above itself.";
        }

        return GgsFormula.TryParse(text, out _)
            ? $"Others can ask for: {GgsAcceptance.Summarize(new GgsPlayerInfo(Login) { Decline = text, Rated = AcceptRated, Stored = 0 }, null)}"
            : "This is not a valid formula.";
    }

    public string? Validate()
    {
        if (DeclineFormula.Trim().Length > 0 && !GgsFormula.TryParse(DeclineFormula, out _))
        {
            return "The decline formula is not valid.";
        }

        if (Host.Length == 0)
        {
            return "Enter the server's host name.";
        }

        if (Port is < 1 or > 65535)
        {
            return "The port must be 1–65535.";
        }

        if (GgsSettings.CheckLogins(Login, ChatLogin) is { } problem)
        {
            return problem;
        }

        if (Threads is < 1 or > 256)
        {
            return "Threads must be 1–256.";
        }

        if (HashBits is < 16 or > 24)
        {
            return "Hash bits must be 16–24.";
        }

        if (Open is < 0 or > 10)
        {
            return "Open must be 0–10.";
        }

        if (MinMinutes < 0 || MaxMinutes < MinMinutes)
        {
            return "The clock limits must satisfy 0 ≤ minimum ≤ maximum.";
        }

        if (LearningSecondsPerMove is < 0.1 or > 600)
        {
            return "Learning seconds per position must be 0.1–600.";
        }

        if (LearningWorkers is < 1 or > 256)
        {
            return "Positions learned at once must be 1–256.";
        }

        if (LearningBudgetMinutes is < 0.1 or > 120)
        {
            return "Learning budget per game must be 0.1–120 minutes.";
        }

        return null;
    }

    public SavedSettings ToSettings(string password, string chatPassword)
    {
        GgsSettings ggs = _ggs.Clone();
        ggs.Password = password;
        ggs.ChatPassword = chatPassword;
        // Stays null (the formula on the server is left alone) until one is entered here.
        ggs.DeclineFormula = DeclineFormula.Trim() is { Length: > 0 } text ? text : _ggs.DeclineFormula is null ? null : "";
        return new SavedSettings { Ggs = ggs, RememberPassword = RememberPassword, FlipSight = current.FlipSight };
    }
}
