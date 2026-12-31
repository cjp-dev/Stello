using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.App.Views;

/// <summary>The tournaments on GGS: who takes part, the crosstable and the games, and joining them.</summary>
public partial class TournamentsView : UserControl
{
    private const int FixedColumns = 5;

    private TournamentsViewModel? _tournaments;

    public TournamentsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_tournaments is not null)
            {
                _tournaments.PropertyChanged -= OnChanged;
            }

            _tournaments = DataContext as TournamentsViewModel;
            if (_tournaments is not null)
            {
                _tournaments.PropertyChanged += OnChanged;
                MakeColumns(_tournaments.Table);
            }
        };
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TournamentsViewModel.Table) && _tournaments is { } tournaments)
        {
            MakeColumns(tournaments.Table);
        }
    }

    /// <summary>A column for every player, in the order of the rows.</summary>
    private void MakeColumns(IReadOnlyList<CrossRow> table)
    {
        while (CrossTable.Columns.Count > FixedColumns + table.Count)
        {
            CrossTable.Columns.RemoveAt(CrossTable.Columns.Count - 1);
        }

        for (int i = 0; i < table.Count; i++)
        {
            if (FixedColumns + i == CrossTable.Columns.Count)
            {
                var content = new FrameworkElementFactory(typeof(ContentPresenter));
                content.SetBinding(ContentPresenter.ContentProperty, new Binding($"Cells[{i}]"));
                content.SetValue(ContentPresenter.ContentTemplateProperty, FindResource("CrossCell"));
                CrossTable.Columns.Add(new DataGridTemplateColumn
                {
                    Width = 70,
                    CellTemplate = new DataTemplate { VisualTree = content },
                    CellStyle = (Style)FindResource("CrossCellStyle"),
                    HeaderStyle = (Style)FindResource("CrossHeader"),
                });
            }

            CrossTable.Columns[FixedColumns + i].Header = table[i].Login;
        }
    }

    private void OnDoubleClick(object sender, MouseButtonEventArgs e) =>
        _tournaments?.DetailsCommand.Execute(RowClick.Item<object>(e) switch
        {
            EntrantRow entrant => entrant.Login,
            CrossRow row => row.Login,
            _ => null,
        });

    private void OnGameDoubleClick(object sender, MouseButtonEventArgs e) =>
        _tournaments?.ReplayCommand.Execute(RowClick.Item<TournamentGameRow>(e));
}
