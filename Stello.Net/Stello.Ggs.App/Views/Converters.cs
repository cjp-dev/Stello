using System.Globalization;
using System.Windows;
using System.Windows.Data;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.App.Views;

/// <summary>A page's icon: the shape named <c>Icon…</c> in the theme.</summary>
public sealed class PageIcon : IValueConverter
{
    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        Application.Current.TryFindResource("Icon" + value switch
        {
            // The pages of both servers look alike.
            AppPage.FlipSightMatches => AppPage.Games,
            AppPage.FlipSightBots => AppPage.Players,
            AppPage.FlipSightResults => AppPage.Results,
            _ => value,
        });

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Shows the page given as parameter while it is the current one. A hidden page keeps its state.</summary>
public sealed class PageVisibility : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is AppPage page && page == (AppPage)parameter ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>The most a window's content may take of the screen's working area, so that the title bar fits too.</summary>
public sealed class WindowHeight : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => Math.Max(300, (double)value - 48);

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>True for false: for the other one of two radio buttons.</summary>
public sealed class Not : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is false;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is false;
}

/// <summary>Ties a radio button to one value of an enum.</summary>
public sealed class EnumMatch : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => Equals(value, parameter);

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is true ? parameter : Binding.DoNothing;
}
