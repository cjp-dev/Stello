using System.Windows.Controls;
using System.Windows.Input;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.App.Views;

/// <summary>The known opponents, who is online, what they accept, and a button to challenge each.</summary>
public partial class PlayersView : UserControl
{
    public PlayersView() => InitializeComponent();

    private void OnDoubleClick(object sender, MouseButtonEventArgs e) =>
        (DataContext as PlayersViewModel)?.DetailsCommand.Execute(RowClick.Item<PlayerRow>(e));
}
