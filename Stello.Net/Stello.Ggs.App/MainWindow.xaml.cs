using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using Stello.Ggs.App.Services;
using Stello.Ggs.App.ViewModels;
using Stello.Ggs.App.Views;

namespace Stello.Ggs.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly Dictionary<PlayerDetailsViewModel, PlayerDetailsWindow> _details = [];
    private readonly Dictionary<object, ReplayWindow> _replays = [];
    private bool _isLeaving;
    private bool _mayClose;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        viewModel.EditSettings = EditSettings;
        viewModel.Players.EditChallenge = EditChallenge;
        viewModel.Match.Confirm = Confirm;
        viewModel.FlipSight.Confirm = Confirm;
        viewModel.FlipSight.Results.OpenPage = OpenPage;
        viewModel.ShowDetails = ShowDetails;
        viewModel.ShowReplay = ShowReplay;
        viewModel.Console.SetClipboard = SetClipboard;
        viewModel.Console.ChooseFile = ChooseFile;
        viewModel.Chat.Opened += () => Activate();
    }

    /// <summary>FlipSight must know first that Stello takes no more matches. That takes a few seconds.</summary>
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_mayClose || e.Cancel || !_viewModel.FlipSight.IsOnline)
        {
            return;
        }

        e.Cancel = true;
        if (_isLeaving)
        {
            return;
        }

        _isLeaving = true;
        // A window can't be closed again before this call has returned.
        await System.Windows.Threading.Dispatcher.Yield();
        try
        {
            _mayClose = await _viewModel.FlipSight.MayCloseAsync();
        }
        finally
        {
            _isLeaving = false;
        }

        if (_mayClose)
        {
            Close();
        }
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

    private void ShowReplay(ReplayViewModel replay)
    {
        if (_replays.TryGetValue(replay.Key, out ReplayWindow? open))
        {
            open.Activate();
            return;
        }

        replay.OpenPage = OpenPage;
        replay.SetClipboard = SetClipboard;
        // No owner, so that the main window can be in front of it.
        var window = new ReplayWindow(replay);
        replay.ChooseFile = window.ChooseFile;
        _replays[replay.Key] = window;
        window.Closed += (_, _) => _replays.Remove(replay.Key);
        window.Show();
    }

    private bool Confirm(string title, string question) =>
        QuestionWindow.Ask(this, title, question, title);

    private static void OpenPage(string address)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = address, UseShellExecute = true });
        }
        catch (Win32Exception)
        {
            // No browser.
        }
    }

    private static string? SetClipboard(string text)
    {
        try
        {
            Clipboard.SetText(text);
            return null;
        }
        catch (ExternalException ex)
        {
            // Another program has the clipboard open.
            return ex.Message;
        }
    }

    private string? ChooseFile(string name)
    {
        var dialog = new SaveFileDialog { FileName = name, DefaultExt = ".txt", Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*" };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private void OnNoticeClick(object sender, MouseButtonEventArgs e)
    {
        _viewModel.Notice.Clear();
        _viewModel.Console.ShowAll();
        _viewModel.Navigation.Current = AppPage.Console;
    }
}
