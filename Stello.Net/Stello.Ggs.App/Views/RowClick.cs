using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Stello.Ggs.App.Views;

internal static class RowClick
{
    /// <summary>The item of the row that was double-clicked; null for the header, empty space, buttons and check boxes.</summary>
    public static T? Item<T>(MouseButtonEventArgs e) where T : class
    {
        for (var element = e.OriginalSource as DependencyObject; element is not null; element = Parent(element))
        {
            switch (element)
            {
                case ButtonBase:
                    return null;
                case ListBoxItem item:
                    return item.DataContext as T;
                case DataGridRow row:
                    return row.Item as T;
            }
        }

        return null;
    }

    // Text inside a cell (a Run) is not a visual.
    private static DependencyObject? Parent(DependencyObject element) =>
        element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
}
