using System.Windows;
using System.Windows.Input;
using Stello.Ggs.App.Services;
using Stello.Ggs.App.ViewModels;
using Stello.Ggs.App.Views;

namespace Stello.Ggs.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly Dictionary<PlayerDetailsViewModel, PlayerDetailsWindow> _details = [];

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        viewModel.EditSettings = EditSettings;
        viewModel.Players.EditChallenge = EditChallenge;
        viewModel.Match.Confirm = Confirm;
        viewModel.ShowDetails = ShowDetails;
        viewModel.Chat.Opened += () => Activate();
    }

    private SavedSettings? EditSettings(SavedSettings current)
    {
        var dialog = new SettingsWindow(current) { Owner = this };
        return dialog.ShowDialog() == true ? dialog.Result : null;
    }

    private GgsAsk? EditChallenge(ChallengeViewModel challenge)
    {
        var dialog = new ChallengeWindow(challenge) { Owner = this };
        return dialog.ShowDialog() == true ? challenge.Ask : null;
    }

    private void ShowDetails(PlayerDetailsViewModel details)
    {
        if (_details.TryGetValue(details, out PlayerDetailsWindow? open))
        {
            open.Activate();
            return;
        }

        var window = new PlayerDetailsWindow(details) { Owner = this };
        _details[details] = window;
        window.Closed += (_, _) =>
        {
            _details.Remove(details);
            _viewModel.CloseDetails(details);
        };
        window.Show();
    }

    private bool Confirm(string title, string question) =>
        QuestionWindow.Ask(this, title, question, title);

    private void OnNoticeClick(object sender, MouseButtonEventArgs e)
    {
        _viewModel.Notice.Clear();
        _viewModel.Navigation.Current = AppPage.Console;
    }
}
