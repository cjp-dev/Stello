using System.Windows;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.App.Views;

/// <summary>Sets the values of a challenge; the view model holds the request after OK.</summary>
public partial class ChallengeWindow : Window
{
    public ChallengeWindow(ChallengeViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnChallenge(object sender, RoutedEventArgs e) => DialogResult = true;
}
