using System.Windows;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.App.Views;

/// <summary>What GGS and Stello know about one player. It can stay open beside the main window.</summary>
public partial class PlayerDetailsWindow : Window
{
    public PlayerDetailsWindow(PlayerDetailsViewModel details)
    {
        InitializeComponent();
        DataContext = details;
        Loaded += async (_, _) => await details.LoadAsync();
    }
}
