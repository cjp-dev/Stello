using System.Windows;
using System.Windows.Controls;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.App.Views;

/// <summary>The conversations, the messages of the selected one, and a box to write in.</summary>
public partial class ChatView : UserControl
{
    public ChatView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        IsVisibleChanged += (_, _) => ScrollToEnd();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is ChatViewModel old)
        {
            old.MessagesAdded -= ScrollToEnd;
        }

        if (e.NewValue is ChatViewModel chat)
        {
            chat.MessagesAdded += ScrollToEnd;
        }
    }

    private void ScrollToEnd()
    {
        if (MessageList.Items.Count > 0)
        {
            MessageList.ScrollIntoView(MessageList.Items[^1]);
        }
    }
}
