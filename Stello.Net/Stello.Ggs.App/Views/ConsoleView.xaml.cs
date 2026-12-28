using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.App.Views;

/// <summary>The server traffic and the bot's notes, and a box for commands.</summary>
public partial class ConsoleView : UserControl
{
    private ScrollViewer? _scroll;
    private bool _follows = true;

    public ConsoleView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        IsVisibleChanged += (_, _) => Follow();
        Lines.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnScrollChanged));
    }

    private ConsoleViewModel? Console => (DataContext as MainViewModel)?.Console;

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is MainViewModel old)
        {
            old.Console.LinesAdded -= Follow;
            old.Console.PropertyChanged -= OnConsoleChanged;
        }

        if (e.NewValue is MainViewModel main)
        {
            main.Console.LinesAdded += Follow;
            main.Console.PropertyChanged += OnConsoleChanged;
        }
    }

    private void OnConsoleChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ConsoleViewModel.Lines))
        {
            // Another filter or search: from the newest line again.
            _follows = true;
            Follow();
        }
    }

    /// <summary>Shows the newest line, unless the user has scrolled up to read.</summary>
    private void Follow()
    {
        if (IsVisible && _follows)
        {
            _scroll?.ScrollToEnd();
        }
    }

    private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        _scroll ??= (ScrollViewer)e.OriginalSource;
        if (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0)
        {
            // Lines were added, or the window or the filter changed: not the user scrolling.
            Follow();
        }
        else if (e.VerticalChange != 0)
        {
            _follows = _scroll.VerticalOffset >= _scroll.ScrollableHeight - 0.5;
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
    }

    private void OnSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Console is { } console)
        {
            console.Search = "";
            e.Handled = true;
        }
    }

    private void OnCopy(object sender, RoutedEventArgs e) => Console?.Copy(Lines.SelectedItems.Cast<ConsoleLine>());

    private void OnCommandsClick(object sender, RoutedEventArgs e)
    {
        CommandsMenu.PlacementTarget = CommandsButton;
        CommandsMenu.Placement = PlacementMode.Top;
        CommandsMenu.IsOpen = true;
    }

    /// <summary>Puts the command in the box, with the part to fill in selected. It is sent with Enter.</summary>
    private void OnCommandPicked(object sender, RoutedEventArgs e)
    {
        if (Console is not { } console || (sender as FrameworkElement)?.DataContext is not ConsoleCommand command)
        {
            return;
        }

        console.CommandText = command.Text;
        // Once the menu has closed and given the focus back.
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            CommandBox.Focus();
            (int start, int length) = ConsoleCommands.ToFillIn(command.Text);
            CommandBox.Select(start, length);
        });
    }

    private void OnCommandKeyDown(object sender, KeyEventArgs e)
    {
        if (Console is not { } console)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Enter:
                if (console.SendCommand.CanExecute(null))
                {
                    console.SendCommand.Execute(null);
                }

                e.Handled = true;
                break;
            case Key.Up:
                console.BrowseHistory(-1);
                CommandBox.CaretIndex = CommandBox.Text.Length;
                e.Handled = true;
                break;
            case Key.Down:
                console.BrowseHistory(+1);
                CommandBox.CaretIndex = CommandBox.Text.Length;
                e.Handled = true;
                break;
        }
    }
}
