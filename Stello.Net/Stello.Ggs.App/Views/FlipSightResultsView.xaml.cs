using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.App.Views;

/// <summary>How Stello has done on FlipSight: numbers, the rating graph and the matches.</summary>
public partial class FlipSightResultsView : UserControl
{
    public FlipSightResultsView() => InitializeComponent();

    private void OnDoubleClick(object sender, MouseButtonEventArgs e) =>
        (DataContext as FlipSightResultsViewModel)?.ReplayCommand.Execute(RowClick.Item<FlipSightResultRow>(e));

    private void OnReplay(object sender, RoutedEventArgs e) =>
        (DataContext as FlipSightResultsViewModel)?.ReplayCommand.Execute((sender as FrameworkElement)?.DataContext as FlipSightResultRow);

    private void OnSite(object sender, RoutedEventArgs e) =>
        (DataContext as FlipSightResultsViewModel)?.OpenSiteCommand.Execute((sender as FrameworkElement)?.DataContext as FlipSightResultRow);
}
