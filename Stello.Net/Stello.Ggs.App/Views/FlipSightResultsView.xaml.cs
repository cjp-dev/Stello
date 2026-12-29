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
}
