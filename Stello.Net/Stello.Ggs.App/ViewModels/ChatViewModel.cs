using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Stello.Ggs.App.ViewModels;

/// <summary>A message on the screen.</summary>
public sealed record ChatItem(GgsChatLine Line)
{
    public string From => Line.From;

    public string Text => Line.Text;

    public bool IsMine => Line.Sent;

    public bool IsUndelivered => Line.Undelivered;

    public string Time
    {
        get
        {
            DateTime local = Line.Time.ToLocalTime();
            return local.ToString(local.Date == DateTime.Now.Date ? "t" : "g", CultureInfo.CurrentCulture);
        }
    }

    public string Note => Line.Undelivered ? "not delivered" : Line.Automatic ? "automatic" : "";
}

/// <summary>One of the app's two GGS logins on the Chat page: the bot, or the one that only chats.</summary>
public sealed partial class ChatLoginItem : ObservableObject
{
    private readonly Func<string> _name;
    private readonly Func<GgsStatus> _status;
    private readonly Func<GgsChatStore?> _store;
    private readonly Func<string, string, bool> _send;

    internal ChatLoginItem(string role, string connect, Func<string> name, Func<GgsStatus> status, Func<GgsChatStore?> store, Func<string, string, bool> send)
    {
        Role = role;
        Connect = connect;
        _name = name;
        _status = status;
        _store = store;
        _send = send;
    }

    /// <summary>What the login is for.</summary>
    public string Role { get; }

    /// <summary>The menu's button that connects it.</summary>
    public string Connect { get; }

    [ObservableProperty]
    public partial string Name { get; private set; } = "";

    [ObservableProperty]
    public partial SectionState State { get; private set; }

    internal bool IsReady => State == SectionState.On;

    /// <summary>Null when there is no such login.</summary>
    internal GgsChatStore? Store { get; private set; }

    internal bool Send(string target, string text) => _send(target, text);

    internal void Update()
    {
        Name = _name();
        Store = _store();
        State = Store is null ? SectionState.Off : _status() switch
        {
            GgsStatus.Ready => SectionState.On,
            GgsStatus.Disconnected => SectionState.Off,
            _ => SectionState.Connecting,
        };
    }
}

/// <summary>A conversation in the list: another player, or a channel.</summary>
public sealed partial class ConversationItem(string name) : ObservableObject
{
    public string Name { get; } = name;

    /// <summary>Whose conversation it is: messages are sent with this login.</summary>
    [ObservableProperty]
    public partial ChatLoginItem? Login { get; internal set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(HasUnread))]
    public partial int Unread { get; set; }

    public bool HasUnread => Unread > 0;

    public string Title => HasUnread ? $"{Name} ({Unread})" : Name;

    /// <summary>What the user has written but not sent.</summary>
    public string Draft { get; set; } = "";

    internal bool IsPublic => Name == GgsChat.PublicChannel;

    /// <summary>Started by the user, without messages yet.</summary>
    internal bool IsNew { get; set; }
}

/// <summary>
/// The Chat page: the public channel and the private conversations of both GGS logins, also from earlier sessions. New
/// conversations and the public channel use the chat login while it is connected, otherwise the bot.
/// </summary>
public sealed partial class ChatViewModel : ObservableObject
{
    private readonly Func<GgsBot?> _bot;
    private readonly Func<GgsSettings> _settings;
    private readonly ChatLoginItem _botLogin, _chatLogin;

    // Conversations the user started that have no messages yet.
    private readonly List<string> _started = [];
    private (GgsChatStore? Bot, GgsChatStore? Chat) _shown;

    /// <param name="store">The conversations of the bot's current login. The bot uses the same store.</param>
    /// <param name="client">The connection of the chat login.</param>
    /// <param name="clientStore">Its conversations, or null when no chat login is set.</param>
    public ChatViewModel(
        Func<GgsBot?> bot, Func<GgsChatStore> store, Func<GgsSettings> settings, Func<GgsChatClient?>? client = null, Func<GgsChatStore?>? clientStore = null)
    {
        _bot = bot;
        _settings = settings;
        // A connection keeps the login it was made with.
        _botLogin = new ChatLoginItem("bot", "Connect GGS", () => bot() is { Status: not GgsStatus.Disconnected } b ? b.Login : settings().Login,
            () => bot()?.Status ?? GgsStatus.Disconnected, store, (target, text) => bot()?.SendChat(target, text) == true);
        _chatLogin = new ChatLoginItem("chat only", "Connect chat", () => client?.Invoke() is { Status: not GgsStatus.Disconnected } c ? c.Login : settings().ChatLogin,
            () => client?.Invoke()?.Status ?? GgsStatus.Disconnected, () => clientStore?.Invoke(), (target, text) => client?.Invoke()?.SendChat(target, text) == true);
    }

    /// <summary>The two logins with their state; empty when there is no chat login, because then all is the bot's.</summary>
    public ObservableCollection<ChatLoginItem> Logins { get; } = [];

    /// <summary>Conversations are marked with their login.</summary>
    [ObservableProperty]
    public partial bool HasTwoLogins { get; private set; }

    /// <summary>The public channel first, then the latest message first.</summary>
    public ObservableCollection<ConversationItem> Conversations { get; } = [];

    public ObservableCollection<ChatItem> Messages { get; } = [];

    [ObservableProperty]
    public partial ConversationItem? Selected { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    public partial string Text { get; set; } = "";

    /// <summary>Why the text can't be sent, or empty.</summary>
    [ObservableProperty]
    public partial string Hint { get; private set; } = "";

    /// <summary>With two logins: who the message is from.</summary>
    [ObservableProperty]
    public partial string Sender { get; private set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial string NewLogin { get; set; } = "";

    /// <summary>Messages the user hasn't seen, in all conversations.</summary>
    [ObservableProperty]
    public partial int Unread { get; private set; }

    /// <summary>The page is open, so the messages of the selected conversation are being read.</summary>
    [ObservableProperty]
    public partial bool IsShown { get; set; }

    /// <summary>Messages were added at the end (the view scrolls to them).</summary>
    public event Action? MessagesAdded;

    /// <summary>A conversation was opened from another place in the app: the page is shown.</summary>
    public event Action? Opened;

    /// <summary>The login for the public channel and new conversations.</summary>
    private ChatLoginItem Writer => _chatLogin.IsReady ? _chatLogin : _botLogin;

    [RelayCommand(CanExecute = nameof(CanSend))]
    private void Send()
    {
        if (Selected is { Login: { } login } conversation && login.Send(conversation.Name, Text))
        {
            Text = "";
            Update();
        }
    }

    private bool CanSend() => Selected is not null && Text.Trim().Length > 0 && Problem() is null;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private void Start()
    {
        Select(NewLogin.Trim());
        NewLogin = "";
    }

    private bool CanStart() => GgsChat.IsTarget(NewLogin.Trim());

    /// <summary>Shows the conversation with a player, a new one if needed.</summary>
    public void Open(string login)
    {
        Select(login);
        Opened?.Invoke();
    }

    /// <summary>The state of a login, the conversations or the settings changed.</summary>
    public void Update()
    {
        _botLogin.Update();
        _chatLogin.Update();
        _bot()?.SetPublicChatElsewhere(_chatLogin.IsReady);
        HasTwoLogins = _chatLogin.Store is not null;
        if (HasTwoLogins != Logins.Count > 0)
        {
            Logins.Clear();
            foreach (ChatLoginItem login in HasTwoLogins ? [_botLogin, _chatLogin] : Array.Empty<ChatLoginItem>())
            {
                Logins.Add(login);
            }
        }

        if (_shown != (_botLogin.Store, _chatLogin.Store))
        {
            // Another login: its own conversations.
            _shown = (_botLogin.Store, _chatLogin.Store);
            _started.Clear();
            Selected = null;
            Conversations.Clear();
        }

        UpdateConversations();
        ShowMessages();
        ShowHint();
    }

    private void UpdateConversations()
    {
        string? selected = Selected?.Name;
        var saved = new[] { _botLogin, _chatLogin }
            .SelectMany(login => (login.Store?.Latest ?? []).Select(t => (Login: login, Name: t.Conversation, t.Time)))
            .OrderByDescending(t => t.Time)
            .ToList();
        _started.RemoveAll(name => saved.Exists(t => t.Name == name && t.Login == Writer));
        bool showPublic = _settings().PublicChat || saved.Exists(t => t.Name == GgsChat.PublicChannel);
        List<(ChatLoginItem Login, string Name, bool IsNew)> wanted =
        [
            .. showPublic ? new[] { (Writer, GgsChat.PublicChannel, false) } : [],
            .. _started.Select(name => (Writer, name, true)),
            .. saved.Where(t => t.Name != GgsChat.PublicChannel).Select(t => (t.Login, t.Name, false)),
        ];
        for (int i = 0; i < wanted.Count; i++)
        {
            (ChatLoginItem login, string name, bool isNew) = wanted[i];
            ConversationItem? item = Conversations.Skip(i).FirstOrDefault(c => c.Name == name && (c.IsPublic || c.Login == login || (c.IsNew && isNew)));
            if (item is null)
            {
                Conversations.Insert(i, item = new ConversationItem(name));
            }
            else if (Conversations.IndexOf(item) is var from && from != i)
            {
                Conversations.Move(from, i);
            }

            item.Login = login;
            item.IsNew = isNew;
        }

        while (Conversations.Count > wanted.Count)
        {
            Conversations.RemoveAt(Conversations.Count - 1);
        }

        if (Selected is null || !Conversations.Contains(Selected))
        {
            Selected = Conversations.FirstOrDefault(c => c.Name == selected) ?? Conversations.FirstOrDefault();
        }
    }

    partial void OnSelectedChanged(ConversationItem? oldValue, ConversationItem? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.Draft = Text;
        }

        Text = newValue?.Draft ?? "";
        Messages.Clear();
        ShowMessages();
        ShowHint();
    }

    partial void OnTextChanged(string value) => ShowHint();

    partial void OnIsShownChanged(bool value) => ShowMessages();

    private void Select(string name)
    {
        if (Find(name) is not { } found)
        {
            _started.Insert(0, name);
            Update();
            found = Find(name)!;
        }

        Selected = found;
    }

    /// <summary>The conversation that <see cref="Writer"/> has with a player; if nobody is connected, also one of the other login.</summary>
    private ConversationItem? Find(string name) =>
        Conversations.FirstOrDefault(c => c.Name == name && c.Login == Writer) ?? (Writer.IsReady ? null : Conversations.FirstOrDefault(c => c.Name == name));

    /// <summary>The public channel is one conversation: only one login listens to it at a time.</summary>
    private IEnumerable<GgsChatStore> Stores(ConversationItem conversation) =>
        (conversation.IsPublic ? [_botLogin.Store, _chatLogin.Store] : new[] { conversation.Login?.Store }).OfType<GgsChatStore>();

    private void ShowMessages()
    {
        if (Selected is { } selected)
        {
            GgsChatStore[] stores = [.. Stores(selected)];
            IReadOnlyList<GgsChatLine> lines = stores.Length == 1 ? stores[0].Lines(selected.Name) : [.. stores.SelectMany(s => s.Lines(selected.Name)).OrderBy(l => l.Time)];
            bool added = lines.Count > Messages.Count;
            for (int i = 0; i < lines.Count; i++)
            {
                if (i == Messages.Count)
                {
                    Messages.Add(new ChatItem(lines[i]));
                }
                else if (Messages[i].Line != lines[i])
                {
                    added |= i == lines.Count - 1;
                    Messages[i] = new ChatItem(lines[i]);
                }
            }

            if (IsShown)
            {
                foreach (GgsChatStore store in stores)
                {
                    store.MarkRead(selected.Name, DateTime.UtcNow);
                }
            }

            if (added)
            {
                MessagesAdded?.Invoke();
            }
        }

        foreach (ConversationItem conversation in Conversations)
        {
            conversation.Unread = Stores(conversation).Sum(s => s.Unread(conversation.Name));
        }

        Unread = Conversations.Sum(c => c.Unread);
    }

    private void ShowHint()
    {
        Hint = Problem() ?? "";
        Sender = HasTwoLogins && Hint.Length == 0 && Selected?.Login is { } login ? $"Sent as {login.Name}" : "";
        SendCommand.NotifyCanExecuteChanged();
    }

    private string? Problem()
    {
        if (Selected is not { Login: { } login } conversation || !login.IsReady)
        {
            return !HasTwoLogins ? "Connect to write."
                : Selected is { IsPublic: false, IsNew: false, Login: { } own } ? $"{own.Connect} to write as {own.Name}."
                : "Connect GGS or chat to write.";
        }

        return conversation.IsPublic && !_settings().PublicChat ? "The public chat is turned off in GGS settings." : GgsChat.Check(Text.Trim());
    }
}
