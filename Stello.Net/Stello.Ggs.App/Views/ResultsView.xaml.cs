using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.App.Views;

/// <summary>How Stello has done on GGS: numbers, the rating graph and the matches.</summary>
public partial class ResultsView : UserControl
{
    public ResultsView() => InitializeComponent();

    private void OnDoubleClick(object sender, MouseButtonEventArgs e) =>
        (DataContext as ResultsViewModel)?.ReplayCommand.Execute(RowClick.Item<ResultRow>(e));

    private void OnReplay(object sender, RoutedEventArgs e) =>
        (DataContext as ResultsViewModel)?.ReplayCommand.Execute((sender as FrameworkElement)?.DataContext as ResultRow);

    private void OnDetails(object sender, RoutedEventArgs e) =>
        (DataContext as ResultsViewModel)?.DetailsCommand.Execute((sender as FrameworkElement)?.DataContext as ResultRow);
}
