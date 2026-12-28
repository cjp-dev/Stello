using System.Windows.Controls;
using System.Windows.Input;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.App.Views;

/// <summary>How Stello has done on GGS: numbers, the rating graph and the matches.</summary>
public partial class ResultsView : UserControl
{
    public ResultsView() => InitializeComponent();

    private void OnDoubleClick(object sender, MouseButtonEventArgs e) =>
        (DataContext as ResultsViewModel)?.DetailsCommand.Execute(RowClick.Item<ResultRow>(e));
}
