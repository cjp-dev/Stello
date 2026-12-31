using System.Text.Json;
using Stello.Ggs.App.ViewModels;

namespace Stello.Ggs.Tests;

/// <summary>The second GGS login, which only chats, and the Chat page with both logins.</summary>
public sealed class ChatClientTests
{
    /// <summary>The chat login over a fake connection; every connection is a new one.</summary>
    private sealed class ChatHarness : IAsyncDisposable
    {
        public ChatHarness(GgsSettings? settings = null, TimeProvider? time = null)
        {
            Settings = settings ?? new GgsSettings();
            Settings.ChatLogin = "human";
            Settings.ChatPassword = "secret";
            Client = new GgsChatClient(Settings, () => Connection = new FakeConnection(), Store, time);
            Client.Traffic += Traffic.Add;
        }

        public GgsSettings Settings { get; }

        public GgsChatStore Store { get; } = new();

        public FakeConnection Connection { get; private set; } = new();

        public GgsChatClient Client { get; }

        public List<GgsTraffic> Traffic { get; } = [];

        public async Task LoginAsync(bool take = true)
        {
            await Client.ConnectAsync();
            LogIn();
            if (take)
            {
                TakeSent();
            }
        }

        public void LogIn()
        {
            Connection.Deliver(": Enter login (yours, or one you'd like to use).");
            Connection.Deliver(": Enter your password.");
            Connection.Deliver("READY");
        }

        public List<string> TakeSent()
        {
            List<string> sent = [.. Traffic.Where(t => t.Kind == GgsTrafficKind.Sent).Select(t => t.Text)];
            Traffic.Clear();
            return sent;
        }

        public ValueTask DisposeAsync() => Client.DisposeAsync();
    }

    private static ChatViewModel Page(BotHarness bot, ChatHarness chat, GgsSettings settings)
    {
        settings.Login = "stello";
        var page = new ChatViewModel(() => bot.Bot, () => bot.Chat, () => settings, () => chat.Client, () => settings.ChatLogin.Length > 0 ? chat.Store : null);
        page.Update();
        bot.Bot.StateChanged += page.Update;
        chat.Client.StateChanged += page.Update;
        return page;
    }

    [Fact]
    public async Task It_logs_in_and_is_closed_for_games()
    {
        await using var h = new ChatHarness();
        await h.LoginAsync(take: false);
        Assert.Equal((GgsStatus.Ready, "human"), (h.Client.Status, h.Client.Login));
        Assert.DoesNotContain(h.Traffic, t => t.Text.Contains("secret"));
        List<string> sent = h.TakeSent();
        Assert.Equal(["human", "********"], sent.Take(2));
        Assert.Contains("chann + .chat", sent);
        Assert.Contains("tell /os request -", sent);
        Assert.Contains("tell /os open 0", sent);

        // The service was gone for a while.
        h.Connection.Deliver(": + /os 1");
        Assert.Contains("tell /os open 0", h.TakeSent());
    }

    [Fact]
    public async Task It_never_accepts_a_game()
    {
        // The rules that make the bot accept are the bot's.
        await using var h = new ChatHarness(new GgsSettings { AutoAccept = true, AcceptGlobalRequests = true, ResumeAutomatically = true, AcceptInvitations = true });
        await h.LoginAsync();
        h.Connection.Deliver("/os: +  .50 1720.0 ant      05:00//02:00        8 U 1720.0 human");
        h.Connection.Deliver("/os: +  .51 1720.0 ant      05:00//02:00        8 U");
        h.Connection.Deliver("/os: -  .50 1720.0 ant      05:00//02:00        8 U 1720.0 human");
        h.Connection.Deliver("\nant: tell /td join 5");
        Assert.Equal(["tell /os decline .50"], h.TakeSent());
        Assert.Equal(["ant"], h.Store.Conversations);
    }

    [Fact]
    public async Task Messages_are_sent_received_and_marked()
    {
        await using var h = new ChatHarness();
        Assert.False(h.Client.SendChat("ant", "too early"));
        await h.LoginAsync();
        h.Connection.Deliver("\nant: hello");
        h.Connection.Deliver("\n.chat bee: anyone?");
        Assert.True(h.Client.SendChat("ant", " costs $x "));
        Assert.False(h.Client.SendChat("ant", "♥"));
        Assert.False(h.Client.SendChat("/os", "open 5"));
        Assert.Equal(["tell ant costs '$x"], h.TakeSent());
        h.Connection.Deliver(": ERR user 'ant' not found.");
        Assert.Equal([("ant", "hello", false), ("human", "costs $x", true)], h.Store.Lines("ant").Select(l => (l.From, l.Text, l.Undelivered)));
        Assert.Equal(1, h.Store.Unread(".chat"));
    }

    [Fact]
    public async Task A_lost_connection_is_restored_but_not_after_a_wrong_password()
    {
        var time = new ManualTime();
        await using var h = new ChatHarness(time: time);
        await h.LoginAsync();
        FakeConnection first = h.Connection;
        first.Close(new IOException("gone"));
        Assert.Equal(GgsStatus.WaitingToReconnect, h.Client.Status);
        time.Fire(TimeSpan.FromSeconds(5));
        Assert.NotSame(first, h.Connection);
        h.LogIn();
        Assert.Equal(GgsStatus.Ready, h.Client.Status);
        h.TakeSent();
        time.FireAgain();
        Assert.Equal(["tell /os open 0"], h.TakeSent());

        await h.Client.DisconnectAsync();
        Assert.Equal(GgsStatus.Disconnected, h.Client.Status);
        Assert.Contains("quit", h.TakeSent());

        await h.Client.ConnectAsync();
        h.Connection.Deliver(": Enter login (yours, or one you'd like to use).");
        h.Connection.Deliver(": Enter your password.");
        h.Connection.Deliver(": ERR login incorrect");
        Assert.Contains(h.Traffic, t => t.Kind == GgsTrafficKind.Error && t.Text.StartsWith("Login failed", StringComparison.Ordinal));
        for (int i = 0; i < 100 && h.Client.Status != GgsStatus.Disconnected; i++)
        {
            await Task.Delay(20);
        }

        Assert.Equal(GgsStatus.Disconnected, h.Client.Status);
    }

    [Fact]
    public async Task Only_one_login_listens_to_the_public_channel()
    {
        await using var bot = new BotHarness();
        await using var chat = new ChatHarness();
        await bot.LoginAsync();
        ChatViewModel page = Page(bot, chat, chat.Settings);
        Assert.Empty(bot.TakeSent());
        bot.Connection.Deliver("\n.chat ant: first");

        await chat.LoginAsync();
        Assert.Equal(["chann - .chat"], bot.TakeSent());
        chat.Connection.Deliver("\n.chat ant: second");
        page.Selected = page.Conversations.Single(c => c.Name == ".chat");
        Assert.Equal(["first", "second"], page.Messages.Select(m => m.Text));
        Assert.Equal(2, page.Unread);
        page.IsShown = true;
        Assert.Equal((0, 0, 0), (page.Unread, bot.Chat.Unread(".chat"), chat.Store.Unread(".chat")));
        page.Text = "hi all";
        Assert.Equal("Sent as human", page.Sender);
        page.SendCommand.Execute(null);
        Assert.Equal(["tell .chat hi all"], chat.TakeSent());

        // The bot takes over again.
        await chat.Client.DisconnectAsync();
        Assert.Equal(["chann + .chat"], bot.TakeSent());
        Assert.Equal("Sent as stello", page.Sender);
        Assert.Equal(["first", "second", "hi all"], page.Messages.Select(m => m.Text));
    }

    [Fact]
    public async Task A_message_is_answered_with_the_login_it_came_to()
    {
        await using var bot = new BotHarness();
        await using var chat = new ChatHarness();
        ChatViewModel page = Page(bot, chat, chat.Settings);
        Assert.Equal([("bot", SectionState.Off), ("chat only", SectionState.Off)], page.Logins.Select(l => (l.Role, l.State)));
        Assert.Equal("Connect GGS or chat to write.", page.Hint);
        await bot.LoginAsync();
        await chat.LoginAsync();
        Assert.Equal([("bot", SectionState.On), ("chat only", SectionState.On)], page.Logins.Select(l => (l.Role, l.State)));

        Assert.Equal(["chann - .chat"], bot.TakeSent());

        // The same player writes to both.
        bot.Connection.Deliver("\nant: to the bot");
        chat.Connection.Deliver("\nant: to the human");
        Assert.Equal([("human", 1), ("stello", 1)], page.Conversations.Where(c => c.Name == "ant").Select(c => (c.Login!.Name, c.Unread)).Order());
        page.Selected = page.Conversations.Single(c => c.Name == "ant" && c.Login!.Name == "stello");
        page.Text = "I am a program";
        page.SendCommand.Execute(null);
        Assert.Equal(["tell ant I am a program"], bot.TakeSent());
        Assert.Empty(chat.TakeSent());
        Assert.Equal(["to the bot", "I am a program"], page.Messages.Select(m => m.Text));

        // From elsewhere in the app: the chat login's conversation, also a new one.
        page.Open("ant");
        Assert.Equal("human", page.Selected!.Login!.Name);
        page.Open("bee");
        page.Text = "hello";
        page.SendCommand.Execute(null);
        Assert.Equal(["tell bee hello"], chat.TakeSent());
        Assert.Equal(4, page.Conversations.Count);

        // That login is gone, but the conversation stays its own.
        await chat.Client.DisconnectAsync();
        Assert.Equal(("bee", "Connect chat to write as human."), (page.Selected!.Name, page.Hint));
        page.Open("bee");
        Assert.Equal("stello", page.Selected!.Login!.Name);
        Assert.Equal(5, page.Conversations.Count);
    }

    [Fact]
    public async Task A_conversation_without_messages_follows_the_connected_login()
    {
        await using var bot = new BotHarness();
        await using var chat = new ChatHarness();
        chat.Store.Add(new GgsChatLine(DateTime.UtcNow, "ant", "ant", "earlier"));
        ChatViewModel page = Page(bot, chat, chat.Settings);
        page.Open("ant");
        Assert.Equal("human", page.Selected!.Login!.Name);
        page.Open("bee");
        page.Text = "draft";
        Assert.Equal("stello", page.Selected!.Login!.Name);
        await chat.LoginAsync();
        Assert.Equal(("bee", "human", "draft"), (page.Selected!.Name, page.Selected.Login!.Name, page.Text));
        page.SendCommand.Execute(null);
        Assert.Equal(["tell bee draft"], chat.TakeSent());
        Assert.Single(page.Messages);
        Assert.Equal([".chat", "bee", "ant"], page.Conversations.Select(c => c.Name));
    }

    [Fact]
    public async Task The_two_logins_write_to_each_other()
    {
        await using var bot = new BotHarness();
        await using var chat = new ChatHarness();
        ChatViewModel page = Page(bot, chat, chat.Settings);
        await bot.LoginAsync();
        await chat.LoginAsync();
        page.Open("stello");
        page.Text = "are you there?";
        page.SendCommand.Execute(null);
        bot.Connection.Deliver("\nhuman: are you there?");
        Assert.Equal(["human as stello", "stello as human"], page.Conversations.Where(c => !c.Name.StartsWith('.')).Select(c => $"{c.Name} as {c.Login!.Name}").Order());
        Assert.Equal(1, page.Unread);
    }

    [Fact]
    public async Task Without_a_chat_login_the_page_is_the_bots()
    {
        await using var bot = new BotHarness();
        await using var chat = new ChatHarness();
        ChatViewModel page = Page(bot, chat, new GgsSettings());
        await bot.LoginAsync();
        page.Update();
        Assert.False(page.HasTwoLogins);
        Assert.Empty(page.Logins);
        Assert.Equal(("", ""), (page.Hint, page.Sender));
        Assert.Empty(bot.TakeSent());
    }

    [Fact]
    public void The_logins_are_checked_and_old_settings_still_work()
    {
        Assert.Null(GgsSettings.CheckLogins("stello", "human"));
        Assert.Null(GgsSettings.CheckLogins("stello", ""));
        Assert.Null(GgsSettings.CheckLogins("", ""));
        Assert.Contains("8 characters", GgsSettings.CheckLogins("stello", "ninechars"));
        Assert.Contains("no spaces", GgsSettings.CheckLogins("stello", "a b"));
        Assert.Contains("another login", GgsSettings.CheckLogins("stello", "Stello"));

        GgsSettings old = JsonSerializer.Deserialize<GgsSettings>("""{"Login":"stello","AcceptRated":false,"DeclineFormula":"anti"}""")!;
        Assert.Equal(("stello", "", false, "anti"), (old.Login, old.ChatLogin, old.AcceptRated, old.DeclineFormula));
        string saved = JsonSerializer.Serialize(new GgsSettings { ChatLogin = "human", ChatPassword = "hidden", Password = "hidden" });
        Assert.Contains("human", saved);
        Assert.DoesNotContain("hidden", saved);
    }
}
