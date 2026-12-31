using System.Windows.Controls;
using System.Windows.Input;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.App.Views;

/// <summary>The matches of this session and the boards of the selected one, for both servers (a MatchListViewModel).</summary>
public partial class MatchesView : UserControl
{
    public MatchesView() => InitializeComponent();

    private void OnDoubleClick(object sender, MouseButtonEventArgs e) =>
        (DataContext as MatchListViewModel)?.ReplayCommand.Execute(RowClick.Item<MatchRowBase>(e));
}
