using CommunityToolkit.Mvvm.ComponentModel;

namespace Stello.Ggs.App.ViewModels;

/// <summary>The latest error or note from the console, shown in the status bar for a short time.</summary>
public sealed partial class NoticeViewModel : ObservableObject
{
    public static readonly TimeSpan Duration = TimeSpan.FromSeconds(10);

    private DateTime _until;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown))]
    public partial string Text { get; private set; } = "";

    [ObservableProperty]
    public partial bool IsError { get; private set; }

    public bool IsShown => Text.Length > 0;

    /// <summary>A note doesn't take the place of an error that is still shown.</summary>
    public void Show(string text, bool isError, DateTime now)
    {
        if (!isError && IsError && IsShown && now < _until)
        {
            return;
        }

        IsError = isError;
        Text = text;
        _until = now + Duration;
    }

    public void Tick(DateTime now)
    {
        if (now >= _until)
        {
            Clear();
        }
    }

    public void Clear() => Text = "";
}
