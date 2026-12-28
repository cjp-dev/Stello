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
        viewModel.ConsoleLineAdded += ScrollConsoleToEnd;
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
        MessageBox.Show(this, question, title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private void ScrollConsoleToEnd()
    {
        if (ConsoleList.Items.Count > 0)
        {
            ConsoleList.ScrollIntoView(ConsoleList.Items[^1]);
        }
    }

    private void OnCommandKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                if (_viewModel.SendCommand.CanExecute(null))
                {
                    _viewModel.SendCommand.Execute(null);
                }

                e.Handled = true;
                break;
            case Key.Up:
                _viewModel.BrowseHistory(-1);
                CommandBox.CaretIndex = CommandBox.Text.Length;
                e.Handled = true;
                break;
            case Key.Down:
                _viewModel.BrowseHistory(+1);
                CommandBox.CaretIndex = CommandBox.Text.Length;
                e.Handled = true;
                break;
        }
    }
}
