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

/// <summary>A conversation in the list: another player, or a channel.</summary>
public sealed partial class ConversationItem(string name) : ObservableObject
{
    public string Name { get; } = name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(HasUnread))]
    public partial int Unread { get; set; }

    public bool HasUnread => Unread > 0;

    public string Title => HasUnread ? $"{Name} ({Unread})" : Name;

    /// <summary>What the user has written but not sent.</summary>
    public string Draft { get; set; } = "";
}

/// <summary>The Chat page: the public channel and private conversations, also from earlier sessions.</summary>
/// <param name="store">The conversations of the current login. The bot uses the same store.</param>
public sealed partial class ChatViewModel(Func<GgsBot?> bot, Func<GgsChatStore> store, Func<GgsSettings> settings) : ObservableObject
{
    // Conversations the user started that have no messages yet.
    private readonly List<string> _started = [];
    private GgsChatStore? _shown;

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

    [RelayCommand(CanExecute = nameof(CanSend))]
    private void Send()
    {
        if (Selected is { } conversation && bot()?.SendChat(conversation.Name, Text) == true)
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

    /// <summary>The bot's state, the conversations or the settings changed.</summary>
    public void Update()
    {
        GgsChatStore current = store();
        if (current != _shown)
        {
            // Another login: its own conversations.
            _shown = current;
            _started.Clear();
            Selected = null;
            Conversations.Clear();
        }

        IReadOnlyList<string> saved = current.Conversations;
        _started.RemoveAll(saved.Contains);
        bool showPublic = settings().PublicChat || saved.Contains(GgsChat.PublicChannel);
        string[] names = [.. showPublic ? (string[])[GgsChat.PublicChannel] : [], .. _started, .. saved.Where(n => n != GgsChat.PublicChannel)];
        for (int i = 0; i < names.Length; i++)
        {
            ConversationItem? item = Conversations.FirstOrDefault(c => c.Name == names[i]);
            if (item is null)
            {
                Conversations.Insert(i, new ConversationItem(names[i]));
            }
            else if (Conversations.IndexOf(item) is var from && from != i)
            {
                Conversations.Move(from, i);
            }
        }

        while (Conversations.Count > names.Length)
        {
            Conversations.RemoveAt(Conversations.Count - 1);
        }

        Selected ??= Conversations.FirstOrDefault();
        ShowMessages();
        ShowHint();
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
        if (Conversations.All(c => c.Name != name))
        {
            _started.Insert(0, name);
            Update();
        }

        Selected = Conversations.First(c => c.Name == name);
    }

    private void ShowMessages()
    {
        GgsChatStore current = store();
        if (Selected is { } selected)
        {
            IReadOnlyList<GgsChatLine> lines = current.Lines(selected.Name);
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
                current.MarkRead(selected.Name, DateTime.UtcNow);
            }

            if (added)
            {
                MessagesAdded?.Invoke();
            }
        }

        foreach (ConversationItem conversation in Conversations)
        {
            conversation.Unread = current.Unread(conversation.Name);
        }

        Unread = Conversations.Sum(c => c.Unread);
    }

    private void ShowHint()
    {
        Hint = Problem() ?? "";
        SendCommand.NotifyCanExecuteChanged();
    }

    private string? Problem() =>
        bot()?.Status != GgsStatus.Ready ? "Connect to write."
        : Selected?.Name == GgsChat.PublicChannel && !settings().PublicChat ? "The public chat is turned off in GGS settings."
        : GgsChat.Check(Text.Trim());
}
