using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Stello.FlipSight;

/// <summary>The site's answer to a request.</summary>
/// <param name="Status">The HTTP status; 0 when no answer came.</param>
/// <param name="Error">Why it failed: the site's own word (<c>illegal_move</c>), or what went wrong on the way.</param>
public sealed record FlipSightReply(int Status, JsonElement Json, string? Error, TimeSpan? RetryAfter = null)
{
    public bool IsOk => Error is null;

    /// <summary>The same request may succeed in a moment.</summary>
    public bool IsTransient => !IsOk && Status is 0 or 429 or >= 500;

    public bool IsTokenRefused => Status == 401;
}

/// <summary>
/// The site's bot API: small JSON requests. The token is only ever sent in the <c>Authorization</c> header, to the server it
/// belongs to (redirects are not followed), and it is taken out of every error text.
/// </summary>
public sealed class FlipSightApi : IDisposable
{
    public const string DefaultServer = "https://othelloclub.com";

    private const string ActionPath = "flipsight/bot_match_api.php";

    private const string StreamPath = "flipsight_api/bot-stream?state=1&moves=1";

    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(15);

    private readonly HttpClient _http;
    private readonly string _token;

    public FlipSightApi(string server, string token)
    {
        if (CheckServer(server) is { } problem)
        {
            throw new ArgumentException(problem, nameof(server));
        }

        if (CheckToken(token) is { } bad)
        {
            throw new ArgumentException(bad, nameof(token));
        }

        Server = new Uri(server.TrimEnd('/') + "/");
        _token = token;
        _http = new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.All,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2),
            UseCookies = false,
        })
        {
            BaseAddress = Server,
            Timeout = Timeout.InfiniteTimeSpan,
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("StelloBot/1.0");
    }

    public Uri Server { get; }

    /// <summary>Null if the token can be used with this server, otherwise what is wrong: it is never sent unencrypted over a network.</summary>
    public static string? CheckServer(string server) =>
        !Uri.TryCreate(server, UriKind.Absolute, out Uri? uri) || uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0
            ? "The FlipSight server must be an address like https://othelloclub.com."
            : uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback) ? null
            : "The FlipSight server must use https. Only a server on this computer may use http.";

    /// <summary>Null if the text can be a token, otherwise what is wrong. Never repeats the text.</summary>
    public static string? CheckToken(string? token) =>
        string.IsNullOrEmpty(token) ? "Paste the bot's connection token first."
        : token.Any(c => c is <= ' ' or > '~') ? "The token must be one word without spaces."
        : null;

    /// <summary>Accepts a match; it then starts.</summary>
    public Task<FlipSightReply> AcceptAsync(long match, CancellationToken cancellationToken = default) =>
        PostAsync(new JsonObject { ["action"] = "agent_accept", ["match_id"] = match }, null, cancellationToken);

    public Task<FlipSightReply> RejectAsync(long match, CancellationToken cancellationToken = default) =>
        PostAsync(new JsonObject { ["action"] = "agent_reject", ["match_id"] = match }, null, cancellationToken);

    /// <summary>Challenges a bot to a standard match; the answer has a <c>match_id</c>.</summary>
    public Task<FlipSightReply> ChallengeAsync(long bot, CancellationToken cancellationToken = default) =>
        PostAsync(new JsonObject { ["action"] = "agent_challenge", ["target_id"] = bot, ["game_mode"] = "std" }, null, cancellationToken);

    /// <summary>Tells the site about the engine. Without the number of threads the bot is shown as offline.</summary>
    public Task<FlipSightReply> EnvironmentAsync(JsonObject environment, CancellationToken cancellationToken = default) =>
        PostAsync(new JsonObject { ["action"] = "agent_environment", ["environment"] = environment }, null, cancellationToken);

    /// <summary>Sends a move for the position with the game's revision.</summary>
    /// <param name="eval">In discs from the mover's side; only for matches against bots.</param>
    public Task<FlipSightReply> MoveAsync(FlipSightMatch match, int leg, Stello.Engine.Square square, double? eval, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        var body = new JsonObject
        {
            ["action"] = "agent_move",
            ["match_id"] = match.Id,
            ["leg"] = leg,
            ["revision"] = match.Legs[leg].Revision,
            ["move"] = square.Index,
        };
        if (match.IsHuman)
        {
            body["round_no"] = match.RoundNumber;
            body["room_created_at"] = match.RoomCreatedAt;
        }
        else if (eval is double e)
        {
            body["eval"] = Math.Clamp(Math.Round(e, 2), -64, 64);
        }

        return PostAsync(body, timeout, cancellationToken);
    }

    /// <summary>The site's records of the bot's finished games, the oldest first: each a line of JSON.</summary>
    /// <param name="since">Only games that ended or changed at this time (Unix, ms) or later.</param>
    public async Task<(IReadOnlyList<string> Records, string? Error)> GamesAsync(long since, int max = 300, CancellationToken cancellationToken = default)
    {
        var body = new JsonObject { ["action"] = "agent_games", ["since"] = since, ["max"] = max };
        (int status, string text, string? error, _) = await SendAsync(() => Request(HttpMethod.Post, ActionPath, body), DefaultTimeout, cancellationToken).ConfigureAwait(false);
        return error is not null || status != 200
            ? ([], error ?? ErrorOf(status, text))
            : (text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), null);
    }

    /// <summary>
    /// The site's public list of bots, or a match as everyone sees it: what the site's own pages read, asked without the
    /// token. It is not part of the described API.
    /// </summary>
    public async Task<FlipSightReply> PublicStateAsync(long? match = null, CancellationToken cancellationToken = default)
    {
        string path = $"{ActionPath}?action=state{(match is long id ? $"&match_id={id}" : "")}";
        (int status, string text, string? error, TimeSpan? retry) =
            await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, path), DefaultTimeout, cancellationToken).ConfigureAwait(false);
        return Read(status, text, error, retry);
    }

    /// <summary>Opens the event stream. The caller disposes the response.</summary>
    internal Task<HttpResponseMessage> OpenStreamAsync(CancellationToken cancellationToken) =>
        _http.SendAsync(Request(HttpMethod.Get, StreamPath, null), HttpCompletionOption.ResponseHeadersRead, cancellationToken);

    /// <summary>What went wrong, in one line and without the token.</summary>
    internal string Describe(Exception ex)
    {
        string text = ex is HttpRequestException { InnerException: { } inner } ? inner.Message : ex.Message;
        return text.Replace(_token, "[token]", StringComparison.Ordinal).ReplaceLineEndings(" ");
    }

    public void Dispose() => _http.Dispose();

    private async Task<FlipSightReply> PostAsync(JsonObject body, TimeSpan? timeout, CancellationToken cancellationToken)
    {
        (int status, string text, string? error, TimeSpan? retry) =
            await SendAsync(() => Request(HttpMethod.Post, ActionPath, body), timeout ?? DefaultTimeout, cancellationToken).ConfigureAwait(false);
        return Read(status, text, error, retry);
    }

    private HttpRequestMessage Request(HttpMethod method, string path, JsonObject? body)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        if (body is not null)
        {
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        return request;
    }

    private async Task<(int Status, string Text, string? Error, TimeSpan? RetryAfter)> SendAsync(Func<HttpRequestMessage> create, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            using HttpRequestMessage request = create();
            using HttpResponseMessage response = await _http.SendAsync(request, limit.Token).ConfigureAwait(false);
            string text = await response.Content.ReadAsStringAsync(limit.Token).ConfigureAwait(false);
            return ((int)response.StatusCode, text, null, response.Headers.RetryAfter?.Delta);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (0, "", $"no answer within {timeout.TotalSeconds:0.#} s", null);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            return (0, "", Describe(ex), null);
        }
        catch (ObjectDisposedException)
        {
            return (0, "", "disconnected", null);
        }
    }

    private FlipSightReply Read(int status, string text, string? error, TimeSpan? retry)
    {
        if (error is not null)
        {
            return new FlipSightReply(0, default, error);
        }

        JsonElement json = default;
        try
        {
            using JsonDocument document = JsonDocument.Parse(text);
            json = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            // An error page.
        }

        if (status == 200 && json.Bool("ok") == true)
        {
            return new FlipSightReply(status, json, null);
        }

        if (json.Number("retry_after_sec") is double seconds)
        {
            retry = TimeSpan.FromSeconds(seconds);
        }

        return new FlipSightReply(status, json, json.Text("error")?.Replace(_token, "[token]", StringComparison.Ordinal) ?? $"HTTP {status}", retry);
    }

    private string ErrorOf(int status, string text) => Read(status, text, null, null).Error ?? $"HTTP {status}";
}
