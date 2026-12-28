using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Stello.Ggs.App.ViewModels;

/// <summary>Which lines the console shows. Notes are Stello's own, with its errors.</summary>
public enum ConsoleFilter
{
    All,
    Sent,
    Received,
    Notes,
}

/// <summary>A line in the console; a message has one or more. A class, so that two equal lines are still two to select.</summary>
public sealed class ConsoleLine(GgsTraffic message, string text, bool isFirst)
{
    public GgsTraffic Message { get; } = message;

    public string Text { get; } = text;

    /// <summary>The first line of its message, which shows the time.</summary>
    public bool IsFirst { get; } = isFirst;

    public string Time { get; } = isFirst ? message.Time.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture) : "";

    public GgsTrafficKind Kind => Message.Kind;
}

/// <summary>The Console page: everything sent and received, the bot's notes, and a box for commands.</summary>
public sealed partial class ConsoleViewModel(Func<GgsBot?> bot, NoticeViewModel notice) : ObservableObject
{
    public const int MaxLines = 20000;

    private readonly List<ConsoleLine> _all = [];
    private readonly List<string> _history = [];
    private int _historyIndex;

    /// <summary>The lines that fit the filter and the search. A new collection when either changes.</summary>
    [ObservableProperty]
    public partial ObservableCollection<ConsoleLine> Lines { get; private set; } = [];

    [ObservableProperty]
    public partial ConsoleFilter Filter { get; set; }

    [ObservableProperty]
    public partial bool OnlyOthelloService { get; set; }

    [ObservableProperty]
    public partial string Search { get; set; } = "";

    [ObservableProperty]
    public partial string CountText { get; private set; } = "";

    [ObservableProperty]
    public partial string CommandText { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    public partial bool IsOnline { get; set; }

    /// <summary>Raised after lines were added to those that are shown.</summary>
    public event Action? LinesAdded;

    /// <summary>Raised when something couldn't be done.</summary>
    public event Action<string>? Failed;

    /// <summary>Asks the view to put a text on the clipboard; returns an error or null.</summary>
    public Func<string, string?>? SetClipboard { get; set; }

    /// <summary>Asks the view for a file to save to, from a proposed name; returns its path or null.</summary>
    public Func<string, string?>? ChooseFile { get; set; }

    public void Add(GgsTraffic traffic)
    {
        List<ConsoleLine> lines = [.. traffic.Text.Split('\n').Select((text, i) => new ConsoleLine(traffic, text, i == 0))];
        _all.AddRange(lines);
        while (_all.Count > MaxLines && !ReferenceEquals(_all[0].Message, traffic))
        {
            RemoveOldest();
        }

        int before = Lines.Count;
        foreach (ConsoleLine line in lines.Where(Fits))
        {
            Lines.Add(line);
        }

        UpdateCount();
        if (Lines.Count > before)
        {
            LinesAdded?.Invoke();
        }
    }

    /// <summary>Removes the filter and the search, so that an error the user asks for is among the lines.</summary>
    public void ShowAll()
    {
        Filter = ConsoleFilter.All;
        Search = "";
    }

    /// <summary>Up/Down in the command box.</summary>
    public void BrowseHistory(int direction)
    {
        if (_history.Count == 0)
        {
            return;
        }

        _historyIndex = Math.Clamp(_historyIndex + direction, 0, _history.Count);
        CommandText = _historyIndex < _history.Count ? _history[_historyIndex] : "";
    }

    /// <summary>Copies the selected lines, or all that are shown when none is selected.</summary>
    public void Copy(IEnumerable<ConsoleLine> selected)
    {
        var chosen = selected.ToHashSet();
        List<ConsoleLine> lines = [.. Lines.Where(l => chosen.Count == 0 || chosen.Contains(l))];
        if (lines.Count == 0 || SetClipboard is null)
        {
            return;
        }

        if (SetClipboard(TextOf(lines)) is string error)
        {
            Failed?.Invoke($"Could not copy: {error}");
            return;
        }

        notice.Show($"Copied {Count(lines.Count)}.", isError: false, DateTime.UtcNow);
    }

    [RelayCommand(CanExecute = nameof(IsOnline))]
    private void Send()
    {
        string line = CommandText.Trim();
        if (line.Length == 0)
        {
            return;
        }

        bot()?.SendCommand(line);
        _history.Remove(line);
        _history.Add(line);
        _historyIndex = _history.Count;
        CommandText = "";
    }

    /// <summary>Saves the lines that are shown.</summary>
    [RelayCommand]
    private void Save()
    {
        // The lines as they are now; more may arrive while the user chooses a file.
        List<ConsoleLine> lines = [.. Lines];
        if (ChooseFile?.Invoke($"GGS console {DateTime.Now.ToString("yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture)}.txt") is not string path)
        {
            return;
        }

        try
        {
            File.WriteAllText(path, TextOf(lines));
            notice.Show($"Saved {Count(lines.Count)} to {path}.", isError: false, DateTime.UtcNow);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Failed?.Invoke($"Could not save {path}: {ex.Message}");
        }
    }

    [RelayCommand]
    private void Clear()
    {
        _all.Clear();
        Lines.Clear();
        UpdateCount();
    }

    // A whole message, so that no line is left without its first.
    private void RemoveOldest()
    {
        GgsTraffic oldest = _all[0].Message;
        int count = _all.TakeWhile(l => ReferenceEquals(l.Message, oldest)).Count();
        _all.RemoveRange(0, count);
        while (Lines.Count > 0 && ReferenceEquals(Lines[0].Message, oldest))
        {
            Lines.RemoveAt(0);
        }
    }

    partial void OnFilterChanged(ConsoleFilter value) => Refill();

    partial void OnOnlyOthelloServiceChanged(bool value) => Refill();

    partial void OnSearchChanged(string value) => Refill();

    private void Refill()
    {
        Lines = [.. _all.Where(Fits)];
        UpdateCount();
    }

    private void UpdateCount() =>
        CountText = Lines.Count == _all.Count ? Count(_all.Count) : $"{Lines.Count} of {Count(_all.Count)}";

    private bool Fits(ConsoleLine line) =>
        Filter switch
        {
            ConsoleFilter.Sent => line.Kind == GgsTrafficKind.Sent,
            ConsoleFilter.Received => line.Kind == GgsTrafficKind.Received,
            ConsoleFilter.Notes => line.Kind is GgsTrafficKind.Note or GgsTrafficKind.Error,
            _ => true,
        }
        && (!OnlyOthelloService || line.Kind != GgsTrafficKind.Received || line.Message.Text.StartsWith("/os:", StringComparison.Ordinal))
        // The first line says what the lines found after it belong to.
        && (line.IsFirst ? line.Message.Text : line.Text).Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string Count(int lines) => lines == 1 ? "1 line" : $"{lines} lines";

    private static string TextOf(IEnumerable<ConsoleLine> lines)
    {
        var text = new StringBuilder();
        foreach (string line in lines.Select(l => l.Message.LogLine(l.Text)))
        {
            text.AppendLine(line);
        }

        return text.ToString();
    }
}
