using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Stello.Ggs.App.ViewModels;

/// <summary>The figures in the status bar: Stello's search, and what the program uses of the computer.</summary>
/// <param name="games">The games Stello plays, on GGS or FlipSight.</param>
/// <param name="usage">The program's processor time so far and its memory in bytes; null reads them from Windows.</param>
public sealed partial class StatusViewModel(Func<IReadOnlyList<GgsGameView>?> games, Func<(TimeSpan Processor, long Memory)>? usage = null, int? processors = null) : ObservableObject
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private readonly Func<(TimeSpan Processor, long Memory)> _usage = usage ?? ReadUsage;
    private readonly int _processors = processors ?? Environment.ProcessorCount;
    private (DateTime Time, TimeSpan Processor)? _last;

    /// <summary>There is a search to show, a running one or the last one of the match.</summary>
    [ObservableProperty]
    public partial bool HasSearch { get; private set; }

    [ObservableProperty]
    public partial bool IsThinking { get; private set; }

    /// <summary>Only the opponent is to move, and Stello searches in that time.</summary>
    [ObservableProperty]
    public partial bool IsPondering { get; private set; }

    [ObservableProperty]
    public partial string Time { get; private set; } = "";

    [ObservableProperty]
    public partial string Nodes { get; private set; } = "";

    [ObservableProperty]
    public partial string Speed { get; private set; } = "";

    /// <summary>The share of the whole computer, 0–100.</summary>
    [ObservableProperty]
    public partial double Cpu { get; private set; }

    [ObservableProperty]
    public partial string CpuText { get; private set; } = "–";

    [ObservableProperty]
    public partial string Memory { get; private set; } = "–";

    /// <summary>Updates the figures, once a second at most.</summary>
    public void Tick(DateTime now)
    {
        // The computer's clock may have been set back.
        if (_last is { } last && now >= last.Time && now - last.Time < Interval)
        {
            return;
        }

        ShowSearch();
        (TimeSpan processor, long memory) = _usage();
        if (_last is { } before && now > before.Time)
        {
            Cpu = Math.Clamp((processor - before.Processor) / (now - before.Time) / _processors * 100, 0, 100);
            CpuText = $"{Cpu.ToString("0", CultureInfo.CurrentCulture)} %";
        }

        _last = (now, processor);
        Memory = memory >= 1L << 30
            ? $"{(memory / (double)(1L << 30)).ToString("0.0", CultureInfo.CurrentCulture)} GB"
            : $"{(memory / (double)(1L << 20)).ToString("0", CultureInfo.CurrentCulture)} MB";
    }

    private void ShowSearch()
    {
        GgsGameView[] running = [.. (games() ?? []).Where(g => !g.IsOver)];
        GgsSearchStatus[] all = [.. running.Select(g => g.Search).OfType<GgsSearchStatus>()];
        GgsSearchStatus[] thinking = [.. all.Where(s => s.Thinking)];
        (long Nodes, TimeSpan Elapsed)[] pondering = [.. running.Select(g => g.Ponder).OfType<GgsPonderStatus>().Select(p => (p.Nodes, p.Elapsed))];
        // The two games of a synchro match can search at the same time: then the figures are for both together.
        (long Nodes, TimeSpan Elapsed)[] shown = [.. thinking.Select(s => (s.Nodes, s.Elapsed)), .. pondering];
        if (shown.Length == 0)
        {
            shown = [.. all.Where(s => s.Nodes > 0).TakeLast(1).Select(s => (s.Nodes, s.Elapsed))];
        }

        IsThinking = thinking.Length > 0;
        IsPondering = !IsThinking && pondering.Length > 0;
        HasSearch = shown.Length > 0;
        if (HasSearch)
        {
            Time = $"{shown.Max(s => s.Elapsed).TotalSeconds.ToString("0.0", CultureInfo.CurrentCulture)} s";
            Nodes = Millions(shown.Sum(s => s.Nodes));
            double speed = shown.Where(s => s.Elapsed > TimeSpan.FromMilliseconds(10)).Sum(s => s.Nodes / s.Elapsed.TotalSeconds);
            Speed = speed > 0 ? $"{Millions(speed)}/s" : "–";
        }
    }

    private static string Millions(double count) => $"{(count / 1e6).ToString(count < 100e6 ? "0.0" : "N0", CultureInfo.CurrentCulture)} M";

    private static (TimeSpan, long) ReadUsage()
    {
        // Private memory, because the hash table's large pages don't count in the working set.
        using var process = Process.GetCurrentProcess();
        return (process.TotalProcessorTime, process.PrivateMemorySize64);
    }
}
