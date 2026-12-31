using System.Threading.Channels;

namespace Stello.Ggs;

/// <summary>
/// The app's second GGS login (<see cref="GgsSettings.ChatLogin"/>), for writing with people while the bot plays. It takes
/// no games: it is closed for requests, and declines one that arrives anyway. Thread-safe; events are raised on worker
/// threads.
/// </summary>
public sealed class GgsChatClient : IAsyncDisposable
{
    private readonly Func<IGgsConnection> _connectionFactory;
    private readonly TimeProvider _time;
    private readonly GgsSentChat _chat;
    private readonly Lock _lock = new();

    private GgsSettings _settings;
    private IGgsConnection? _connection;
    private Channel<string>? _outbox;
    private ITimer? _keepAlive;
    private ITimer? _reconnect;
    private int _reconnectAttempt;
    private bool _userDisconnected;
    private bool _passwordSent;
    private bool _wasLoggedIn;

    /// <param name="chat">The conversations of the chat login.</param>
    public GgsChatClient(GgsSettings settings, Func<IGgsConnection> connectionFactory, GgsChatStore chat, TimeProvider? time = null)
    {
        _settings = settings.Clone();
        Login = settings.ChatLogin;
        _connectionFactory = connectionFactory;
        _time = time ?? TimeProvider.System;
        _chat = new GgsSentChat(chat, _time);
    }

    /// <summary>What happened to the connection; the traffic itself with the kinds Sent and Received.</summary>
    public event Action<GgsTraffic>? Traffic;

    /// <summary>The status or a conversation changed.</summary>
    public event Action? StateChanged;

    public string Login { get; }

    public GgsStatus Status { get; private set; }

    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            if (Status is GgsStatus.Connecting or GgsStatus.LoggingIn or GgsStatus.Ready)
            {
                return;
            }

            _userDisconnected = false;
            _wasLoggedIn = false;
            _reconnect?.Dispose();
            _reconnect = null;
        }

        await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DisconnectAsync()
    {
        IGgsConnection? connection;
        lock (_lock)
        {
            _userDisconnected = true;
            _reconnect?.Dispose();
            _reconnect = null;
            connection = _connection;
            if (Status == GgsStatus.Ready)
            {
                Enqueue("quit");
            }
        }

        if (connection is not null)
        {
            // Give the outbox a moment to send "quit".
            await Task.Delay(TimeSpan.FromMilliseconds(300)).ConfigureAwait(false);
            await CloseConnectionAsync(connection).ConfigureAwait(false);
            OnClosed(connection, null);
        }

        lock (_lock)
        {
            if (_connection is null)
            {
                Status = GgsStatus.Disconnected;
            }
        }

        StateChanged?.Invoke();
    }

    /// <summary>Changes the settings. Another login needs another client; another password applies from the next connect.</summary>
    public void UpdateSettings(GgsSettings settings)
    {
        lock (_lock)
        {
            GgsSettings old = _settings;
            _settings = settings.Clone();
            if (Status != GgsStatus.Disconnected || settings.ChatLogin != Login)
            {
                _settings.ChatPassword = old.ChatPassword;
            }

            if (Status == GgsStatus.Ready && old.PublicChat != settings.PublicChat)
            {
                SendChannelSetup();
            }
        }
    }

    /// <summary>
    /// Sends a message to a player or a channel; it is added to the conversation. False when it wasn't sent: the login is
    /// not connected, or GGS can't carry the text (<see cref="GgsChat.Check"/>).
    /// </summary>
    public bool SendChat(string target, string text)
    {
        lock (_lock)
        {
            text = text.Trim();
            if (Status != GgsStatus.Ready || text.Length == 0 || !GgsChat.IsTarget(target) || GgsChat.Check(text) is not null)
            {
                return false;
            }

            Enqueue($"tell {target} {GgsChat.Quote(text)}");
            _chat.Sent(Login, target, text, automatic: false);
        }

        StateChanged?.Invoke();
        return true;
    }

    public async ValueTask DisposeAsync()
    {
        IGgsConnection? connection;
        lock (_lock)
        {
            _userDisconnected = true;
            _reconnect?.Dispose();
            _keepAlive?.Dispose();
            connection = _connection;
        }

        if (connection is not null)
        {
            await CloseConnectionAsync(connection).ConfigureAwait(false);
        }
    }

    private async Task OpenConnectionAsync(CancellationToken cancellationToken)
    {
        IGgsConnection connection = _connectionFactory();
        var outbox = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });
        string host;
        int port;
        lock (_lock)
        {
            host = _settings.Host;
            port = _settings.Port;
            _connection = connection;
            _outbox = outbox;
            _passwordSent = false;
            Status = GgsStatus.Connecting;
        }

        StateChanged?.Invoke();
        Note($"Connecting to {host}:{port} as {Login}…");
        connection.MessageReceived += message => OnMessage(connection, message);
        connection.Closed += failure => OnClosed(connection, failure);
        try
        {
            await connection.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            Note($"Could not connect: {ex.Message}", GgsTrafficKind.Error);
            OnClosed(connection, ex);
            return;
        }

        lock (_lock)
        {
            if (_connection == connection && Status == GgsStatus.Connecting)
            {
                Status = GgsStatus.LoggingIn;
            }
        }

        StateChanged?.Invoke();
        _ = Task.Run(() => PumpOutboxAsync(connection, outbox));
    }

    private async Task PumpOutboxAsync(IGgsConnection connection, Channel<string> outbox)
    {
        try
        {
            await foreach (string line in outbox.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                await connection.SendLineAsync(line).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            Note($"Send failed: {ex.Message}", GgsTrafficKind.Error);
        }
    }

    private static async Task CloseConnectionAsync(IGgsConnection connection)
    {
        try
        {
            await connection.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Closing anyway.
        }
    }

    private void OnClosed(IGgsConnection connection, Exception? failure)
    {
        lock (_lock)
        {
            if (_connection != connection)
            {
                return;
            }

            _connection = null;
            _outbox?.Writer.TryComplete();
            _outbox = null;
            _keepAlive?.Dispose();
            _keepAlive = null;
            _chat.Forget();
            // Reconnect only a session that was logged in (not a wrong host, port or password).
            if (!_userDisconnected && _settings.AutoReconnect && _wasLoggedIn)
            {
                TimeSpan delay = GgsBot.ReconnectDelays[Math.Min(_reconnectAttempt, GgsBot.ReconnectDelays.Length - 1)];
                _reconnectAttempt++;
                Status = GgsStatus.WaitingToReconnect;
                _reconnect?.Dispose();
                _reconnect = _time.CreateTimer(_ => _ = ReconnectAsync(), null, delay, Timeout.InfiniteTimeSpan);
                Note($"Connection closed{(failure is null ? "" : ": " + failure.Message)}; reconnecting in {delay.TotalSeconds:0} s.", GgsTrafficKind.Error);
            }
            else
            {
                Status = GgsStatus.Disconnected;
                Note(failure is null ? "Disconnected." : $"Disconnected: {failure.Message}", failure is null ? GgsTrafficKind.Note : GgsTrafficKind.Error);
            }
        }

        _ = CloseConnectionAsync(connection);
        StateChanged?.Invoke();
    }

    private async Task ReconnectAsync()
    {
        lock (_lock)
        {
            if (_userDisconnected || Status != GgsStatus.WaitingToReconnect)
            {
                return;
            }
        }

        await OpenConnectionAsync(CancellationToken.None).ConfigureAwait(false);
    }

    private void OnMessage(IGgsConnection connection, GgsMessage message)
    {
        Raise(GgsTrafficKind.Received, message.ToString());
        bool changed;
        lock (_lock)
        {
            if (_connection != connection)
            {
                return;
            }

            changed = Handle(GgsParser.Parse(message));
        }

        if (changed)
        {
            StateChanged?.Invoke();
        }
    }

    private bool Handle(object? parsed)
    {
        switch (parsed)
        {
            case GgsPrompt.Login:
                Enqueue(Login);
                return false;

            case GgsPrompt.Password:
                _passwordSent = true;
                Enqueue(_settings.ChatPassword, secret: true);
                return false;

            case GgsPrompt.Ready when Status == GgsStatus.LoggingIn && _passwordSent:
                OnLoggedIn();
                return true;

            case GgsErrorMessage error when Status == GgsStatus.LoggingIn && _passwordSent:
                Note($"Login failed: {error.Text}", GgsTrafficKind.Error);
                _userDisconnected = true;
                _ = Task.Run(DisconnectAsync);
                return true;

            case GgsPrompt.OthelloOn when Status == GgsStatus.Ready:
                CloseForGames();
                return false;

            case GgsRequestMessage { Added: true } request when Status == GgsStatus.Ready && request.Opponent?.Name == Login:
                Enqueue($"tell /os decline {request.Id}");
                return false;

            case GgsChatMessage chat when Status == GgsStatus.Ready:
                _chat.Received(chat);
                return true;

            case GgsUndeliveredMessage undelivered:
                return _chat.Undelivered(undelivered);

            default:
                return false;
        }
    }

    private void OnLoggedIn()
    {
        Status = GgsStatus.Ready;
        _wasLoggedIn = true;
        _reconnectAttempt = 0;
        Note($"Logged in as {Login}.");
        foreach (string line in GgsBot.SessionSetup)
        {
            Enqueue(line);
        }

        SendChannelSetup();
        CloseForGames();
        _keepAlive?.Dispose();
        _keepAlive = _time.CreateTimer(_ => KeepAlive(), null, _settings.KeepAliveInterval, _settings.KeepAliveInterval);
    }

    private void SendChannelSetup() => Enqueue(GgsChat.ChannelSetup(_settings.PublicChat));

    /// <summary>GGS itself then refuses the requests to this login. Requests are read in the bot's format.</summary>
    private void CloseForGames()
    {
        Enqueue("tell /os client -");
        Enqueue("tell /os request -");
        Enqueue("tell /os open 0");
    }

    private void KeepAlive()
    {
        lock (_lock)
        {
            if (Status == GgsStatus.Ready)
            {
                Enqueue("tell /os open 0");
            }
        }
    }

    private void Enqueue(string line, bool secret = false)
    {
        if (_outbox is not null)
        {
            _outbox.Writer.TryWrite(line);
            Raise(GgsTrafficKind.Sent, secret ? "********" : line);
        }
    }

    private void Note(string text, GgsTrafficKind kind = GgsTrafficKind.Note) => Raise(kind, text);

    private void Raise(GgsTrafficKind kind, string text) => Traffic?.Invoke(new GgsTraffic(_time.GetUtcNow().UtcDateTime, kind, text));
}
