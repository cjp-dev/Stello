using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.App.Views;

/// <summary>The server traffic and the bot's notes, and a box for commands.</summary>
public partial class ConsoleView : UserControl
{
    public ConsoleView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        IsVisibleChanged += (_, _) => ScrollToEnd();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is MainViewModel old)
        {
            old.ConsoleLineAdded -= ScrollToEnd;
        }

        if (e.NewValue is MainViewModel main)
        {
            main.ConsoleLineAdded += ScrollToEnd;
        }
    }

    private void ScrollToEnd()
    {
        if (IsVisible && Lines.Items.Count > 0)
        {
            Lines.ScrollIntoView(Lines.Items[^1]);
        }
    }

    private void OnCommandKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not MainViewModel main)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Enter:
                if (main.SendCommand.CanExecute(null))
                {
                    main.SendCommand.Execute(null);
                }

                e.Handled = true;
                break;
            case Key.Up:
                main.BrowseHistory(-1);
                CommandBox.CaretIndex = CommandBox.Text.Length;
                e.Handled = true;
                break;
            case Key.Down:
                main.BrowseHistory(+1);
                CommandBox.CaretIndex = CommandBox.Text.Length;
                e.Handled = true;
                break;
        }
    }
}
