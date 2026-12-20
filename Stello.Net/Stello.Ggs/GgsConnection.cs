using System.Net.Sockets;
using System.Text;

namespace Stello.Ggs;

/// <summary>The line connection to GGS that <see cref="GgsBot"/> uses; faked in tests.</summary>
public interface IGgsConnection : IAsyncDisposable
{
    /// <summary>A complete message arrived (raised on the connection's reader task).</summary>
    event Action<GgsMessage>? MessageReceived;

    /// <summary>The connection closed; the exception if it failed.</summary>
    event Action<Exception?>? Closed;

    bool IsConnected { get; }

    Task ConnectAsync(string host, int port, CancellationToken cancellationToken);

    /// <summary>Sends one line (a newline is added).</summary>
    Task SendLineAsync(string line, CancellationToken cancellationToken = default);
}

/// <summary>A TCP connection to GGS (IPv4 or IPv6) with a background reader that frames the text into messages.</summary>
public sealed class GgsConnection : IGgsConnection
{
    /// <summary>How long the connection must be quiet before a pending message is completed.</summary>
    public static readonly TimeSpan QuietTime = TimeSpan.FromMilliseconds(120);

    private static readonly Encoding Latin1 = Encoding.Latin1;

    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private TcpClient? _client;
    private NetworkStream? _stream;
    private CancellationTokenSource? _readCancel;
    private Task? _reader;

    public event Action<GgsMessage>? MessageReceived;

    public event Action<Exception?>? Closed;

    /// <summary>Raw text as received, for the session log.</summary>
    public event Action<string>? TextReceived;

    public bool IsConnected => _client?.Connected == true;

    public async Task ConnectAsync(string host, int port, CancellationToken cancellationToken)
    {
        if (_client is not null)
        {
            throw new InvalidOperationException("Already connected.");
        }

        var client = new TcpClient(AddressFamily.InterNetworkV6) { NoDelay = true };
        client.Client.DualMode = true;
        try
        {
            await client.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            client.Dispose();
            throw;
        }

        _client = client;
        _stream = client.GetStream();
        _readCancel = new CancellationTokenSource();
        _reader = Task.Run(() => ReadLoopAsync(_stream, _readCancel.Token));
    }

    public async Task SendLineAsync(string line, CancellationToken cancellationToken = default)
    {
        NetworkStream stream = _stream ?? throw new InvalidOperationException("Not connected.");
        byte[] bytes = Latin1.GetBytes(line + "\n");
        await _sendLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        _readCancel?.Cancel();
        _client?.Dispose();
        if (_reader is not null)
        {
            try
            {
                await _reader.ConfigureAwait(false);
            }
            catch (Exception)
            {
                // The reader reports its end through Closed.
            }
        }

        _readCancel?.Dispose();
        _client = null;
        _stream = null;
    }

    private async Task ReadLoopAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        var framer = new GgsFramer();
        byte[] buffer = new byte[16384];
        Exception? failure = null;
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                // Never cancel a socket read just to time it out: wait for it beside a short delay instead, and
                // complete the pending message when the connection stays quiet.
                Task<int> reading = stream.ReadAsync(buffer, cancellationToken).AsTask();
                while (framer.HasPending
                    && await Task.WhenAny(reading, Task.Delay(QuietTime, cancellationToken)).ConfigureAwait(false) != reading)
                {
                    Deliver(framer.Flush());
                }

                int read = await reading.ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                string text = Latin1.GetString(buffer, 0, read);
                TextReceived?.Invoke(text);
                Deliver(framer.Push(text));
            }

            Deliver(framer.Flush());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
        {
            failure = cancellationToken.IsCancellationRequested ? null : ex;
        }

        Closed?.Invoke(failure);
    }

    private void Deliver(List<GgsMessage> messages)
    {
        foreach (GgsMessage message in messages)
        {
            MessageReceived?.Invoke(message);
        }
    }
}
