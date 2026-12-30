using System.Diagnostics;
using System.Net;
using System.Text.Json;

namespace Stello.FlipSight;

/// <summary>The waiting times of the event stream, as the site asks for them. Tests use shorter ones.</summary>
public sealed record FlipSightTimings
{
    /// <summary>The site sends something every 10 s at least; after this long without anything the connection is stuck.</summary>
    public TimeSpan Silence { get; init; } = TimeSpan.FromSeconds(15);

    public TimeSpan FirstDelay { get; init; } = TimeSpan.FromSeconds(1);

    public TimeSpan LongestDelay { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Before connecting again when the site says that the token is used somewhere else, doubled each time it does.</summary>
    public TimeSpan ReplacedDelay { get; init; } = TimeSpan.FromSeconds(30);

    public TimeSpan LongestReplacedDelay { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>The site leaves a bot out of its automatic matches after more than 10 connections in this time.</summary>
    public TimeSpan ConnectionWindow { get; init; } = TimeSpan.FromMinutes(10);

    public int ConnectionsPerWindow { get; init; } = 9;

    /// <summary>A move the site has accepted must come back as an event within this time.</summary>
    public TimeSpan Echo { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>How often the bot looks after everything that has no event.</summary>
    public TimeSpan Tick { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <summary>The list of bots is read this often at most.</summary>
    public TimeSpan BotList { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Between two requests for game records (the site allows one per 5 s).</summary>
    public TimeSpan Records { get; init; } = TimeSpan.FromSeconds(6);

    /// <summary>Between two automatic challenges.</summary>
    public TimeSpan Challenge { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>Between two looks at a match as everyone sees it, for the opponent's evaluations.</summary>
    public TimeSpan PublicMatch { get; init; } = TimeSpan.FromSeconds(1.5);

    /// <summary>
    /// Stello takes no matches this long after connecting. The site can start one at once and end it 0.2 s later as lost by
    /// disconnecting; one that started after 35 s went well.
    /// </summary>
    public TimeSpan Settle { get; init; } = TimeSpan.FromSeconds(35);

    /// <summary>Stello stays this long after telling the site that it takes no more matches, because one may just have started.</summary>
    public TimeSpan Leave { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Stello leaves after this long if the site can't be told.</summary>
    public TimeSpan LeaveLimit { get; init; } = TimeSpan.FromSeconds(10);
}

/// <summary>
/// The site's events, one JSON object per line. Connects again when the connection is lost or silent, slower each time, and
/// not more often than the site likes, unless a match runs: 30 seconds without a connection lose that.
/// </summary>
/// <param name="onEvent">An event (raised on the reading thread; the element is only valid during the call).</param>
/// <param name="onDown">The connection has ended, with the reason and the time to the next try.</param>
/// <param name="isUrgent">A match runs.</param>
internal sealed class FlipSightStream(FlipSightApi api, FlipSightTimings timings, Action<JsonElement> onEvent, Action<string, TimeSpan> onDown, Func<bool> isUrgent)
{
    private readonly Queue<long> _connections = new();
    private readonly Lock _lock = new();
    private CancellationTokenSource? _current;
    private string? _resync;
    private int _replaced;

    /// <summary>Connects again now, to get the whole state.</summary>
    public void Resync(string reason)
    {
        lock (_lock)
        {
            _resync ??= reason;
            _current?.Cancel();
        }
    }

    /// <summary>Reads until cancelled, or until the site refuses the token: then it returns why.</summary>
    public async Task<string?> RunAsync(CancellationToken cancellationToken)
    {
        TimeSpan delay = timings.FirstDelay;
        while (true)
        {
            await WaitForTurnAsync(cancellationToken).ConfigureAwait(false);
            long started = Stopwatch.GetTimestamp();
            (string reason, bool connected, bool refused, string? closing) = await ReadAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (refused)
            {
                return reason;
            }

            string? resync;
            lock (_lock)
            {
                (resync, _resync) = (_resync, null);
            }

            // One that broke off at once doesn't count as a success, or an event that never fits would bring a storm of connections.
            bool lasted = connected && Stopwatch.GetElapsedTime(started) > timings.FirstDelay * 3;
            if (lasted)
            {
                delay = timings.FirstDelay;
            }

            TimeSpan wait;
            if (closing == "replaced")
            {
                wait = timings.ReplacedDelay * Math.Pow(2, Math.Min(_replaced++, 10));
                wait = wait < timings.LongestReplacedDelay ? wait : timings.LongestReplacedDelay;
                reason = "another program connected with this bot's token; use the token in one place only";
            }
            else if (lasted && (resync is not null || closing is "overflow" or "server_shutdown"))
            {
                (reason, wait) = (resync ?? $"the site closed the connection: {closing}", timings.FirstDelay / 5);
            }
            else
            {
                reason = resync ?? reason;
                wait = delay * (1 + (Random.Shared.NextDouble() / 2));
                delay = delay * 2 < timings.LongestDelay ? delay * 2 : timings.LongestDelay;
            }

            if (closing != "replaced" && Stopwatch.GetElapsedTime(started) > timings.ConnectionWindow)
            {
                _replaced = 0;
            }

            onDown(reason, wait);
            await Task.Delay(wait, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task WaitForTurnAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            while (_connections.Count > 0 && Stopwatch.GetElapsedTime(_connections.Peek()) > timings.ConnectionWindow)
            {
                _connections.Dequeue();
            }

            if (_connections.Count < timings.ConnectionsPerWindow || isUrgent())
            {
                break;
            }

            await Task.Delay(timings.FirstDelay, cancellationToken).ConfigureAwait(false);
        }

        _connections.Enqueue(Stopwatch.GetTimestamp());
    }

    private async Task<(string Reason, bool Connected, bool Refused, string? Closing)> ReadAsync(CancellationToken cancellationToken)
    {
        using var current = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        lock (_lock)
        {
            // What was asked for before this connection is answered by it.
            _resync = null;
            _current = current;
        }

        bool connected = false;
        try
        {
            current.CancelAfter(timings.Silence);
            using HttpResponseMessage response = await api.OpenStreamAsync(current.Token).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return (response.StatusCode == HttpStatusCode.Unauthorized ? "the site doesn't know this token" : "the site refused the connection (HTTP 403)", false, true, null);
            }

            if (!response.IsSuccessStatusCode)
            {
                return ($"HTTP {(int)response.StatusCode}", false, false, null);
            }

            using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(current.Token).ConfigureAwait(false));
            while (await reader.ReadLineAsync(current.Token).ConfigureAwait(false) is { } line)
            {
                current.CancelAfter(timings.Silence);
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                using JsonDocument document = JsonDocument.Parse(line);
                JsonElement message = document.RootElement;
                switch (message.Text("type"))
                {
                    case "closing":
                        return ("closed by the site", connected, false, message.Text("reason") ?? "");
                    case "state" when message.Bool("ok") == false:
                        string error = message.Text("error") ?? "state unavailable";
                        return error == "invalid bot credential" ? ("the site doesn't know this token", false, true, null) : (error, false, false, null);
                    case "state":
                        connected = true;
                        break;
                }

                onEvent(message);
            }

            return ("closed by the site", connected, false, null);
        }
        catch (OperationCanceledException)
        {
            return ($"nothing came for {timings.Silence.TotalSeconds:0.#} s", connected, false, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException)
        {
            return (ex is JsonException ? "an unreadable line" : api.Describe(ex), connected, false, null);
        }
        finally
        {
            lock (_lock)
            {
                _current = null;
            }
        }
    }
}
