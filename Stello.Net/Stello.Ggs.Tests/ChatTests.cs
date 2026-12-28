using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.Tests;

/// <summary>Messages to and from people: the parser, the bot, the saved conversations and the Chat tab.</summary>
public sealed class ChatTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("stello-chat").FullName;

    private string FilePath => Path.Combine(_folder, "data", GgsChatStore.FileName("stello"));

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static GgsChatLine Line(string from, string text, int minute = 0, string? conversation = null) =>
        new(new DateTime(2026, 12, 28, 10, minute, 0, DateTimeKind.Utc), conversation ?? from, from, text);

    private static ChatViewModel Open(BotHarness h, GgsSettings? settings = null)
    {
        settings ??= new GgsSettings();
        var chat = new ChatViewModel(() => h.Bot, () => h.Chat, () => settings);
        chat.Update();
        h.Bot.StateChanged += chat.Update;
        return chat;
    }

    private static object? Parse(string text, bool afterEmptyLine = true)
    {
        var framer = new GgsFramer();
        List<GgsMessage> messages = framer.Push((afterEmptyLine ? "\r\n" : "READY\r\n") + text.Replace("\n", "\r\n") + "\r\n");
        messages.AddRange(framer.Flush());
        return GgsParser.Parse(messages[^1]);
    }

    [Fact]
    public void Only_text_after_an_empty_line_is_chat()
    {
        Assert.Equal(new GgsChatMessage(null, "ant", "hello: æøå"), Parse("ant: hello: æøå"));
        Assert.Equal(new GgsChatMessage(null, "ant", "one\ntwo"), Parse("ant: one\n|two"));
        Assert.Equal(new GgsChatMessage(null, "ant", ""), Parse("ant:"));
        Assert.Equal(new GgsChatMessage(".chat", "ant", "hello"), Parse(".chat ant: hello"));
        Assert.Equal(new GgsChatMessage(".chat", "/td", "a tournament"), Parse(".chat /td: a tournament"));

        Assert.Null(Parse("ant: hello", afterEmptyLine: false));
        Assert.Null(Parse("name   : ant"));
        Assert.Null(Parse("/td: hello"));
        Assert.Null(Parse(": + ant: x"));
        Assert.Null(Parse("no colon"));
    }

    [Fact]
    public void An_undelivered_message_is_recognized()
    {
        Assert.Equal(new GgsUndeliveredMessage("ant"), Parse(": ERR user 'ant' not found.", afterEmptyLine: false));
        Assert.Equal(new GgsUndeliveredMessage("ant"), Parse(": ERR 'ant' will not hear you.", afterEmptyLine: false));
        Assert.Equal(new GgsUndeliveredMessage(".chat"), Parse(": ERR you must listen to '.chat' if you want to talk on it.", afterEmptyLine: false));
        Assert.IsType<GgsErrorMessage>(Parse(": ERR something else", afterEmptyLine: false));
    }

    [Theory]
    [InlineData("it costs $5", "it costs $5")]
    [InlineData("it costs $5, or $x: more", "it costs '$5, or '$x: more")]
    [InlineData("$ and $- and $ninechars", "$ and $- and $ninechars")]
    [InlineData("say '$x", "say ''$x")]
    public void Variables_are_quoted(string text, string sent) => Assert.Equal(sent, GgsChat.Quote(text));

    [Fact]
    public void Text_GGS_cannot_carry_is_refused()
    {
        Assert.Null(GgsChat.Check("Tak for spillet, æøå é ß ½"));
        Assert.Contains("♥", GgsChat.Check("I ♥ Othello"));
        Assert.Contains("😀", GgsChat.Check("good game 😀"));
        Assert.Contains("new line", GgsChat.Check(@"a\b"));
        Assert.Contains("line breaks", GgsChat.Check("a\nb"));
        Assert.Contains("901", GgsChat.Check(new string('a', 901)));
        Assert.Null(GgsChat.Check(new string('a', 900)));

        Assert.True(GgsChat.IsTarget("ant+") && GgsChat.IsTarget(".chat"));
        Assert.DoesNotContain(true, new[] { "", "/os", "_admin", "a b", "a,b", "♥" }.Select(GgsChat.IsTarget));
    }

    [Fact]
    public async Task The_captured_messages_arrive_in_their_conversations()
    {
        await using var h = new BotHarness("stlcap1");
        await h.LoginAsync();
        Capture capture = Capture.Load("capture-chat.txt");
        foreach ((bool received, string line) in capture.Lines)
        {
            if (!received)
            {
                h.Bot.SendCommand(line);
            }
            else if (line.StartsWith("stlcap2:", StringComparison.Ordinal))
            {
                h.Connection.Deliver("\n" + line);
            }
            else if (line.Length > 0)
            {
                h.Connection.Deliver(line);
            }
        }

        IReadOnlyList<GgsChatLine> lines = h.Chat.Lines("stlcap2");
        Assert.Equal(["hej æøå, it costs $5 and $x: a|b\nc", "reply: with a colon", "are you there?"], lines.Select(l => l.Text));
        Assert.Equal([true, false, true], lines.Select(l => l.Sent));
        Assert.Equal([false, false, true], lines.Select(l => l.Undelivered));
        Assert.Equal(["stlcap2"], h.Chat.Conversations);
        Assert.Equal(capture.Sent.Count(), h.TakeSent().Count);
    }

    [Fact]
    public async Task Other_replies_do_not_become_messages()
    {
        foreach (string name in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Data"), "capture-*.txt").Select(f => Path.GetFileName(f)!))
        {
            await using var h = new BotHarness("stlcap1");
            await h.LoginAsync();
            foreach (GgsMessage message in Capture.Load(name).Messages().Where(m => !m.Header.Contains("Enter ")))
            {
                h.Connection.Deliver(message);
            }

            Assert.Equal(name == "capture-chat.txt" ? ["stlcap2"] : [], h.Chat.Conversations);
        }
    }

    [Fact]
    public async Task Stello_joins_the_public_chat_only_when_wanted()
    {
        var settings = new GgsSettings { PublicChat = false };
        await using var h = new BotHarness(settings: settings);
        await h.Bot.ConnectAsync();
        h.Connection.Deliver(": Enter your password.");
        h.Connection.Deliver("READY");
        Assert.Contains("chann - .chat", h.TakeSent());
        ChatViewModel chat = Open(h, settings);
        Assert.Empty(chat.Conversations);

        settings.PublicChat = true;
        h.Bot.UpdateSettings(settings);
        Assert.Equal(["chann + .chat"], h.TakeSent());
        Assert.Equal([".chat"], chat.Conversations.Select(c => c.Name));
        h.Bot.UpdateSettings(settings);
        Assert.Empty(h.TakeSent());
    }

    [Fact]
    public async Task Messages_are_sent_and_marked_when_they_do_not_arrive()
    {
        await using var h = new BotHarness();
        Assert.False(h.Bot.SendChat("ant", "too early"));
        await h.LoginAsync();
        Assert.True(h.Bot.SendChat("ant", " costs $x "));
        Assert.True(h.Bot.SendChat("ant", "second"));
        Assert.False(h.Bot.SendChat("ant", "♥"));
        Assert.False(h.Bot.SendChat("/os", "help"));
        Assert.Equal(["tell ant costs '$x", "tell ant second"], h.TakeSent());
        h.Connection.Deliver(": ERR user 'bee' not found.");
        Assert.DoesNotContain(h.Chat.Lines("ant"), l => l.Undelivered);
        h.Connection.Deliver(": ERR user 'ant' not found.");
        h.Connection.Deliver(": ERR user 'ant' not found.");
        h.Connection.Deliver(": ERR user 'ant' not found.");
        Assert.All(h.Chat.Lines("ant"), l => Assert.True(l.Undelivered));
        Assert.Equal("costs $x", h.Chat.Lines("ant")[0].Text);
    }

    [Fact]
    public async Task An_explained_decline_is_in_the_conversation_as_automatic()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();
        h.Connection.Deliver("/os: +  .50 1720.0 ant      05:00//02:00       10 U 1720.0 stello");
        GgsChatLine line = Assert.Single(h.Chat.Lines("ant"));
        Assert.True(line is { Automatic: true, Sent: true, From: "stello", Text: "I only play on an 8x8 board" });
        Assert.Equal("automatic", new ChatItem(line).Note);
        Assert.Equal(0, h.Chat.Unread("ant"));
    }

    [Fact]
    public void Conversations_are_saved_with_their_marks()
    {
        var store = new GgsChatStore(FilePath);
        store.Add(Line("ant", "hej æøå\nnext"));
        store.MarkRead("ant", DateTime.UtcNow);
        store.Add(Line("stello", "first", 1, "ant") with { Sent = true, Automatic = true });
        store.Add(Line("stello", "second", 2, "ant") with { Sent = true });
        store.MarkUndelivered("ant", DateTime.UtcNow);
        store.Add(Line("ant", "unread", 3));
        store.Add(Line("bee", "in public", 4, ".chat"));

        File.AppendAllText(FilePath, "{\"damaged\n[]\nnull\n{\"Conversation\":\"x\",\"Read\":true}\n{\"Time\":\"2026-12-28T11:00:00Z\",\"Conv");
        GgsChatStore loaded = GgsChatStore.Load(FilePath, out string? problem);
        Assert.Null(problem);
        Assert.Equal(store.Lines("ant"), loaded.Lines("ant"));
        Assert.True(loaded.Lines("ant")[2] is { Undelivered: true, Text: "second" });
        Assert.Equal([".chat", "ant"], loaded.Conversations);
        Assert.Equal((1, 1, 0), (loaded.Unread("ant"), loaded.Unread(".chat"), loaded.Unread("x")));

        // The line that was cut off does not swallow the next one.
        loaded.Add(Line("ant", "after", 5));
        Assert.Equal("after", GgsChatStore.Load(FilePath, out _).Lines("ant")[^1].Text);
    }

    [Fact]
    public void Only_the_newest_messages_are_kept()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        // Written directly: one line at a time is slow for this many.
        File.WriteAllLines(FilePath, Enumerable.Range(0, 3000).Select(i => $$"""{"Time":"2026-12-28T10:00:00Z","Conversation":"ant","From":"ant","Text":"{{i}}"}""")
            .Append("""{"Time":"2026-12-28T10:00:00Z","Conversation":"ant","Read":true}""")
            .Append("""{"Time":"2026-12-28T10:01:00Z","Conversation":"ant","From":"ant","Text":"new"}"""));
        GgsChatStore store = GgsChatStore.Load(FilePath, out _);
        Assert.Equal((GgsChatStore.MaxLines, "2001", "new"), (store.Lines("ant").Count, store.Lines("ant")[0].Text, store.Lines("ant")[^1].Text));
        Assert.Equal(GgsChatStore.MaxLines + 1, File.ReadAllLines(FilePath).Length);
        GgsChatStore again = GgsChatStore.Load(FilePath, out _);
        Assert.Equal(store.Lines("ant"), again.Lines("ant"));
        Assert.Equal((1, 1), (store.Unread("ant"), again.Unread("ant")));
    }

    [Fact]
    public void Problems_with_the_file_are_reported()
    {
        new GgsChatStore(FilePath).Add(Line("bee", "saved"));
        using FileStream locked = File.Open(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        GgsChatStore unreadable = GgsChatStore.Load(FilePath, out string? problem);
        Assert.Contains("not saved", problem);
        unreadable.Add(Line("ant", "in memory"));
        Assert.Equal(["ant"], unreadable.Conversations);

        var store = new GgsChatStore(FilePath);
        var errors = new List<string>();
        store.SaveFailed += errors.Add;
        store.Add(Line("ant", "one"));
        store.Add(Line("ant", "two"));
        Assert.Single(errors);
        Assert.Equal("chat-a_b_.jsonl", GgsChatStore.FileName("a*b+"));
    }

    [Fact]
    public async Task The_tab_shows_conversations_and_counts_unread_messages()
    {
        await using var h = new BotHarness();
        await h.LoginAsync();
        ChatViewModel chat = Open(h);
        Assert.Equal(".chat", chat.Selected!.Name);
        h.Connection.Deliver("\nant: hello");
        h.Connection.Deliver("\nbee: hi");
        h.Connection.Deliver("\n.chat cat: anyone?");
        Assert.Equal([".chat (1)", "bee (1)", "ant (1)"], chat.Conversations.Select(c => c.Title));
        Assert.Equal("Chat (3)", chat.Header);
        Assert.Equal("anyone?", Assert.Single(chat.Messages).Text);

        chat.IsShown = true;
        Assert.Equal("Chat (2)", chat.Header);
        chat.Selected = chat.Conversations.Single(c => c.Name == "ant");
        Assert.Equal("Chat (1)", chat.Header);
        h.Connection.Deliver("\nant: still there?");
        Assert.Equal(["hello", "still there?"], chat.Messages.Select(m => m.Text));
        Assert.Equal([".chat", "ant", "bee (1)"], chat.Conversations.Select(c => c.Title));
        Assert.Equal("ant", chat.Selected!.Name);
    }

    [Fact]
    public async Task The_tab_sends_and_keeps_drafts()
    {
        await using var h = new BotHarness();
        ChatViewModel chat = Open(h);
        chat.Text = "hello";
        Assert.False(chat.SendCommand.CanExecute(null));
        Assert.Equal("Connect to write.", chat.Hint);
        await h.LoginAsync();
        chat.Update();
        Assert.Equal("", chat.Hint);

        bool opened = false;
        chat.Opened += () => opened = true;
        chat.Open("ant");
        Assert.True(opened);
        Assert.Equal("", chat.Text);
        chat.Text = "I ♥ it";
        Assert.False(chat.SendCommand.CanExecute(null));
        Assert.Contains("♥", chat.Hint);
        chat.Text = "good game";
        chat.SendCommand.Execute(null);
        Assert.Equal(["tell ant good game"], h.TakeSent());
        Assert.Equal("", chat.Text);
        Assert.True(Assert.Single(chat.Messages).IsMine);
        h.Connection.Deliver(": ERR user 'ant' not found.");
        Assert.Equal("not delivered", Assert.Single(chat.Messages).Note);

        chat.Selected = chat.Conversations[0];
        Assert.Equal("hello", chat.Text);

        chat.NewLogin = "/os";
        Assert.False(chat.StartCommand.CanExecute(null));
        chat.NewLogin = " bee ";
        chat.StartCommand.Execute(null);
        Assert.Equal(("bee", ""), (chat.Selected!.Name, chat.NewLogin));
        Assert.Equal([".chat", "bee", "ant"], chat.Conversations.Select(c => c.Name));
    }

    [Fact]
    public async Task Another_login_has_its_own_conversations()
    {
        await using var h = new BotHarness();
        GgsChatStore store = h.Chat, other = new();
        store.Add(Line("ant", "hello"));
        other.Add(Line("bee", "hi"));
        var chat = new ChatViewModel(() => null, () => store, () => new GgsSettings());
        chat.Update();
        Assert.Equal([".chat", "ant"], chat.Conversations.Select(c => c.Name));
        store = other;
        chat.Update();
        Assert.Equal([".chat", "bee"], chat.Conversations.Select(c => c.Name));
    }
}
