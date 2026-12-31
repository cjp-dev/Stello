using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.App.Views;

/// <summary>Replays a finished match move by move. It can stay open beside the main window.</summary>
public partial class ReplayWindow : Window
{
    private readonly ReplayViewModel _replay;

    public ReplayWindow(ReplayViewModel replay)
    {
        InitializeComponent();
        _replay = replay;
        DataContext = replay;
        var clock = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Background, (_, _) => replay.Tick(DateTime.UtcNow), Dispatcher);
        clock.Start();
        Closed += (_, _) => clock.Stop();
        Loaded += async (_, _) => await replay.LoadAsync();
    }

    internal string? ChooseFile(string name)
    {
        var dialog = new SaveFileDialog { FileName = name, DefaultExt = ".ggf", Filter = "GGF files (*.ggf)|*.ggf|All files (*.*)|*.*" };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        // The list of speeds uses the same keys.
        if (Keyboard.Modifiers != ModifierKeys.None || e.OriginalSource is ComboBox or ComboBoxItem)
        {
            return;
        }

        ICommand? command = e.Key switch
        {
            Key.Left => _replay.BackCommand,
            Key.Right => _replay.ForwardCommand,
            Key.Home => _replay.FirstCommand,
            Key.End => _replay.LastCommand,
            Key.Space => _replay.PlayCommand,
            _ => null,
        };
        if (command is null)
        {
            return;
        }

        e.Handled = true;
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }
    }

    private void OnChartLoaded(object sender, RoutedEventArgs e)
    {
        var chart = (EvalChart)sender;
        chart.MoveClicked -= OnMoveClicked;
        chart.MoveClicked += OnMoveClicked;
    }

    private void OnMoveClicked(int number)
    {
        if (_replay.IsPlaying)
        {
            _replay.PlayCommand.Execute(null);
        }

        _replay.GoTo(number);
    }
}
