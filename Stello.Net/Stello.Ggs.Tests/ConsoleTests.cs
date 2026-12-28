using System.Text.RegularExpressions;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.Tests;

/// <summary>The Console page: filter, search, copy, save, the commands sent and the common ones.</summary>
public sealed class ConsoleTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("stello-console").FullName;
    private readonly NoticeViewModel _notice = new();

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static GgsTraffic Traffic(GgsTrafficKind kind, string text) =>
        new(new DateTime(2026, 12, 28, 10, 0, 0, DateTimeKind.Local), kind, text);

    private ConsoleViewModel Sample()
    {
        var console = new ConsoleViewModel(() => null, _notice);
        console.Add(Traffic(GgsTrafficKind.Note, "Opening book: 12 moves."));
        console.Add(Traffic(GgsTrafficKind.Sent, "tell /os who 8"));
        console.Add(Traffic(GgsTrafficKind.Received, "/os: who 8\n|ant   1800\n|Forest 1700"));
        console.Add(Traffic(GgsTrafficKind.Received, ".chat ant: hello"));
        console.Add(Traffic(GgsTrafficKind.Error, "Send failed: ant is gone"));
        return console;
    }

    private static string[] Shown(ConsoleViewModel console) => [.. console.Lines.Where(l => l.IsFirst).Select(l => l.Text)];

    [Fact]
    public void The_filter_shows_what_was_sent_received_or_noted()
    {
        ConsoleViewModel console = Sample();
        Assert.Equal(7, console.Lines.Count);
        Assert.Equal("7 lines", console.CountText);

        console.Filter = ConsoleFilter.Sent;
        Assert.Equal(["tell /os who 8"], Shown(console));
        Assert.Equal("1 of 7 lines", console.CountText);

        console.Filter = ConsoleFilter.Received;
        Assert.Equal(["/os: who 8", ".chat ant: hello"], Shown(console));
        console.OnlyOthelloService = true;
        Assert.Equal(["/os: who 8"], Shown(console));

        console.Filter = ConsoleFilter.Notes;
        Assert.Equal(["Opening book: 12 moves.", "Send failed: ant is gone"], Shown(console));

        // Only what GGS sends can be from a service.
        console.Filter = ConsoleFilter.All;
        Assert.Equal(["Opening book: 12 moves.", "tell /os who 8", "/os: who 8", "Send failed: ant is gone"], Shown(console));
    }

    [Fact]
    public void The_search_finds_lines_in_any_case_and_works_with_the_filter()
    {
        ConsoleViewModel console = Sample();
        // With the first line of the message, which says what it is about.
        console.Search = " FOREST ";
        Assert.Equal(["/os: who 8", "|Forest 1700"], console.Lines.Select(l => l.Text));
        console.Search = "who";
        Assert.Equal(["tell /os who 8", "/os: who 8"], console.Lines.Select(l => l.Text));

        console.Search = "ant";
        Assert.Equal(["/os: who 8", ".chat ant: hello", "Send failed: ant is gone"], Shown(console));
        console.Filter = ConsoleFilter.Received;
        Assert.Equal(["/os: who 8", ".chat ant: hello"], Shown(console));

        console.ShowAll();
        Assert.Equal(7, console.Lines.Count);
        Assert.Equal("", console.Search);
    }

    [Fact]
    public void New_lines_are_shown_only_when_they_fit()
    {
        ConsoleViewModel console = Sample();
        int added = 0;
        console.LinesAdded += () => added++;
        console.Search = "ant";
        console.Add(Traffic(GgsTrafficKind.Received, "bee: hi"));
        Assert.Equal((4, 0), (console.Lines.Count, added));
        Assert.Equal("4 of 8 lines", console.CountText);
        console.Add(Traffic(GgsTrafficKind.Received, "ant: hi"));
        Assert.Equal((5, 1), (console.Lines.Count, added));
    }

    [Fact]
    public void The_oldest_lines_are_dropped_also_from_a_filtered_list()
    {
        var console = new ConsoleViewModel(() => null, _notice);
        console.Filter = ConsoleFilter.Sent;
        for (int i = 0; i < ConsoleViewModel.MaxLines + 10; i++)
        {
            console.Add(Traffic(i % 2 == 0 ? GgsTrafficKind.Sent : GgsTrafficKind.Received, $"{i}"));
        }

        Assert.Equal("10", console.Lines[0].Text);
        Assert.Equal(ConsoleViewModel.MaxLines / 2, console.Lines.Count);
        string[] before = Shown(console);
        console.ShowAll();
        Assert.Equal(ConsoleViewModel.MaxLines, console.Lines.Count);
        console.Filter = ConsoleFilter.Sent;
        Assert.Equal(before, Shown(console));
    }

    [Fact]
    public void A_message_is_dropped_as_a_whole()
    {
        ConsoleViewModel console = Sample();
        console.ClearCommand.Execute(null);
        Assert.Empty(console.Lines);
        console.Add(Traffic(GgsTrafficKind.Received, "/os: who 8\n|ant\n|bee"));
        console.Add(Traffic(GgsTrafficKind.Received, string.Join('\n', Enumerable.Repeat("|row", ConsoleViewModel.MaxLines - 2))));
        Assert.Equal(ConsoleViewModel.MaxLines - 2, console.Lines.Count);
        Assert.True(console.Lines[0].IsFirst);

        // One larger than the console is still shown.
        console.Add(Traffic(GgsTrafficKind.Received, string.Join('\n', Enumerable.Repeat("|row", ConsoleViewModel.MaxLines + 5))));
        Assert.Equal(ConsoleViewModel.MaxLines + 5, console.Lines.Count);
    }

    [Fact]
    public void Copy_takes_the_selected_lines_in_their_order_or_else_all_shown()
    {
        ConsoleViewModel console = Sample();
        string copied = "";
        console.SetClipboard = text =>
        {
            copied = text;
            return null;
        };
        console.Copy([console.Lines[4], console.Lines[2], console.Lines[1]]);
        Assert.Equal(
            ["10:00:00.000 >> tell /os who 8", "10:00:00.000 << /os: who 8", "10:00:00.000 << |Forest 1700", ""],
            copied.Split(Environment.NewLine));
        Assert.Equal("Copied 3 lines.", _notice.Text);

        console.Filter = ConsoleFilter.Notes;
        console.Copy([]);
        Assert.Equal(["10:00:00.000 -- Opening book: 12 moves.", "10:00:00.000 !! Send failed: ant is gone", ""], copied.Split(Environment.NewLine));
    }

    [Fact]
    public void Of_two_equal_lines_only_the_selected_one_is_copied()
    {
        ConsoleViewModel console = Sample();
        console.Add(Traffic(GgsTrafficKind.Sent, "tell /os who 8"));
        Assert.Equal(console.Lines[1].Text, console.Lines[7].Text);
        console.SetClipboard = _ => null;
        console.Copy([console.Lines[7]]);
        Assert.Equal("Copied 1 line.", _notice.Text);
    }

    [Fact]
    public void A_clipboard_in_use_is_reported()
    {
        ConsoleViewModel console = Sample();
        string? problem = null;
        console.Failed += text => problem = text;
        console.SetClipboard = _ => "in use";
        console.Copy([]);
        Assert.Equal("Could not copy: in use", problem);
        Assert.False(_notice.IsShown);
    }

    [Fact]
    public void Save_writes_the_lines_that_are_shown()
    {
        ConsoleViewModel console = Sample();
        console.Filter = ConsoleFilter.Sent;
        string path = Path.Combine(_folder, "console.txt");
        console.ChooseFile = name =>
        {
            Assert.Matches(@"^GGS console \d{4}-\d\d-\d\d \d{6}\.txt$", name);
            console.Add(Traffic(GgsTrafficKind.Sent, "sent while the user chooses"));
            return path;
        };
        console.SaveCommand.Execute(null);
        Assert.Equal(["10:00:00.000 >> tell /os who 8"], File.ReadAllLines(path));
        Assert.Equal($"Saved 1 line to {path}.", _notice.Text);

        // Cancelled.
        File.Delete(path);
        console.ChooseFile = _ => null;
        console.SaveCommand.Execute(null);
        Assert.Empty(Directory.GetFiles(_folder));

        string? problem = null;
        console.Failed += text => problem = text;
        console.ChooseFile = _ => _folder;
        console.SaveCommand.Execute(null);
        Assert.StartsWith($"Could not save {_folder}: ", problem);
    }

    [Fact]
    public async Task Commands_are_sent_and_kept_for_the_arrow_keys()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();
        h.TakeSent();
        var console = new ConsoleViewModel(() => h.Bot, _notice) { CommandText = " tell /os who 8 " };
        Assert.False(console.SendCommand.CanExecute(null));
        console.IsOnline = true;
        console.SendCommand.Execute(null);
        console.CommandText = "who";
        console.SendCommand.Execute(null);
        Assert.Equal("", console.CommandText);
        Assert.Equal(["tell /os who 8", "who"], h.TakeSent());

        console.BrowseHistory(-1);
        Assert.Equal("who", console.CommandText);
        console.BrowseHistory(-1);
        Assert.Equal("tell /os who 8", console.CommandText);
        console.BrowseHistory(+1);
        console.BrowseHistory(+1);
        Assert.Equal("", console.CommandText);
    }

    [Theory]
    [InlineData("passw new old", "passw ********")]
    [InlineData(" : passw new old stello", " : passw ********")]
    [InlineData("passw", "passw")]
    [InlineData("tell ant passw is a command", "tell ant passw is a command")]
    public async Task A_new_password_is_not_shown(string typed, string shown)
    {
        await using var h = new BotHarness();
        await h.LoginAsync();
        h.TakeSent();
        var traffic = new List<GgsTraffic>();
        h.Bot.Traffic += traffic.Add;
        h.Bot.SendCommand(typed);
        Assert.Equal([shown.Trim()], traffic.Where(t => t.Kind == GgsTrafficKind.Sent).Select(t => t.Text.Trim()));

        // GGS gets it as typed, from another thread.
        Assert.True(SpinWait.SpinUntil(() =>
        {
            lock (h.Connection.Sent)
            {
                return h.Connection.Sent.Contains(typed);
            }
        }, TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void The_common_commands_have_at_most_one_part_to_fill_in()
    {
        Assert.Equal(["Players", "Games", "Tournaments", "Help"], ConsoleCommands.All.Select(c => c.Group).Where(g => g.Length > 0));
        Assert.All(ConsoleCommands.All, c =>
        {
            Assert.True(Regex.Count(c.Text, "<") <= 1, c.Text);
            (int start, int length) = ConsoleCommands.ToFillIn(c.Text);
            // It comes last, so nothing has to be typed after it.
            Assert.Equal(c.Text.Length, start + length);
        });
        Assert.Equal("<player>", "tell /os finger <player>".Substring(ConsoleCommands.ToFillIn("tell /os finger <player>").Start));
        Assert.Equal((3, 0), ConsoleCommands.ToFillIn("who"));
    }
}
