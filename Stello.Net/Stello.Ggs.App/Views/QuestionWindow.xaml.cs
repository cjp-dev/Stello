using System.Windows;

namespace Stello.Ggs.App.Views;

/// <summary>A question or a message in the app's own colours; a Windows message box is always light.</summary>
public partial class QuestionWindow : Window
{
    private QuestionWindow(Window owner, string title, string text)
    {
        InitializeComponent();
        Owner = owner;
        Title = title;
        Message.Text = text;
    }

    /// <summary>Asks before doing something. Enter and Escape both answer no.</summary>
    /// <param name="action">The text on the button that does it.</param>
    public static bool Ask(Window owner, string title, string question, string action)
    {
        var window = new QuestionWindow(owner, title, question);
        window.Yes.Content = action;
        window.No.Content = "Cancel";
        return window.ShowDialog() == true;
    }

    public static void Tell(Window owner, string title, string text)
    {
        var window = new QuestionWindow(owner, title, text);
        window.Yes.Visibility = Visibility.Collapsed;
        window.No.Content = "OK";
        window.ShowDialog();
    }

    private void OnYes(object sender, RoutedEventArgs e) => DialogResult = true;
}
