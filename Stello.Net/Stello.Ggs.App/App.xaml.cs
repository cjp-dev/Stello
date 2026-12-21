using System.Windows;
using System.Windows.Threading;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.App;

public partial class App : Application
{
    private MainViewModel? _viewModel;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;
        _viewModel = new MainViewModel(Dispatcher);
        MainWindow = new MainWindow(_viewModel);
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Log out and stop the engines and book learning before the process ends.
        _viewModel?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(5));
        base.OnExit(e);
    }

    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show($"Unexpected error:\n\n{e.Exception.Message}", "Stello GGS", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
