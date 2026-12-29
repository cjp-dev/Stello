using System.Windows;
using System.Windows.Controls;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.App.Views;

/// <summary>The page My bot: the connection to FlipSight and how Stello plays there.</summary>
public partial class FlipSightBotView : UserControl
{
    public FlipSightBotView() => InitializeComponent();

    private void OnSaveToken(object sender, RoutedEventArgs e)
    {
        if ((DataContext as FlipSightViewModel)?.SaveToken(Token.Password) == true)
        {
            Token.Clear();
        }
    }

    private void OnManageClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is FlipSightViewModel page)
        {
            page.Results.OpenPage?.Invoke(page.ManagePage);
        }
    }
}
