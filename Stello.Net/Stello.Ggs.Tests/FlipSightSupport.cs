using System.Collections.Concurrent;
using System.Diagnostics;
using Stello.FlipSight;
using Stello.FlipSight.LocalServer;

namespace Stello.Ggs.Tests;

/// <summary>A FlipSight bot with fake engines, connected to a server of its own on this computer.</summary>
internal sealed class FlipSightHarness : IAsyncDisposable
{
    public const string Token = "fsbm_stello";

    /// <summary>The site's waiting times, much shorter.</summary>
    public static readonly FlipSightTimings Fast = new()
    {
        Silence = TimeSpan.FromSeconds(1),
        FirstDelay = TimeSpan.FromMilliseconds(20),
        LongestDelay = TimeSpan.FromMilliseconds(200),
        ReplacedDelay = TimeSpan.FromMilliseconds(400),
        Tick = TimeSpan.FromMilliseconds(10),
        Echo = TimeSpan.FromMilliseconds(300),
        Records = TimeSpan.FromMilliseconds(50),
        Challenge = TimeSpan.FromMilliseconds(20),
        PublicMatch = TimeSpan.FromMilliseconds(10),
        Settle = TimeSpan.FromMilliseconds(30),
        Leave = TimeSpan.FromMilliseconds(100),
        LeaveLimit = TimeSpan.FromSeconds(1),
        ConnectionsPerWindow = 1000,
    };

    private FlipSightHarness(FlipSightLocalServer server, FlipSightSettings? settings, FlipSightTimings? timings, Func<IGgsEngine>? engines, FlipSightResultStore? results)
    {
        Server = server;
        settings ??= new FlipSightSettings { Ponder = false };
        settings.Server = server.Address;
        settings.Token = settings.Token.Length == 0 ? Token : settings.Token;
        Bot = new FlipSightBot(settings, () =>
        {
            IGgsEngine engine = engines?.Invoke() ?? new FakeEngine();
            Engines.Add(engine);
            return engine;
        }, results, timings ?? Fast);
        Bot.Traffic += Traffic.Enqueue;
        Bot.MatchFinished += Finished.Enqueue;
        Bot.PlayingChanged += Playing.Enqueue;
    }

    public FlipSightLocalServer Server { get; }

    public FlipSightBot Bot { get; }

    public ConcurrentBag<IGgsEngine> Engines { get; } = [];

    public ConcurrentQueue<GgsTraffic> Traffic { get; } = new();

    public ConcurrentQueue<FlipSightMatchView> Finished { get; } = new();

    public ConcurrentQueue<bool> Playing { get; } = new();

    public IEnumerable<string> Errors => Traffic.Where(t => t.Kind == GgsTrafficKind.Error).Select(t => t.Text);

    public IEnumerable<string> Notes => Traffic.Where(t => t.Kind == GgsTrafficKind.Note).Select(t => t.Text);

    public static async Task<FlipSightHarness> StartAsync(FlipSightSettings? settings = null, LocalServerOptions? options = null, FlipSightTimings? timings = null,
        Func<IGgsEngine>? engines = null, FlipSightResultStore? results = null) =>
        new(await FlipSightLocalServer.StartAsync(options ?? new LocalServerOptions { Delay = TimeSpan.FromMilliseconds(1), Ping = TimeSpan.FromMilliseconds(200) }), settings, timings, engines, results);

    public static async Task<FlipSightHarness> OnlineAsync(FlipSightSettings? settings = null, LocalServerOptions? options = null, FlipSightTimings? timings = null,
        Func<IGgsEngine>? engines = null, FlipSightResultStore? results = null)
    {
        FlipSightHarness h = await StartAsync(settings, options, timings, engines, results);
        Assert.Null(h.Bot.Connect());
        await h.Until(() => h.Bot is { IsReady: true, BotsVersion: > 0 }, "online");
        return h;
    }

    public async Task Until(Func<bool> condition, string what, double seconds = 20)
    {
        long started = Stopwatch.GetTimestamp();
        while (!condition())
        {
            Assert.True(Stopwatch.GetElapsedTime(started).TotalSeconds < seconds,
                $"Waited in vain: {what}. Status {Bot.Status}, log:\n{string.Join('\n', Traffic.Where(t => t.Kind is GgsTrafficKind.Note or GgsTrafficKind.Error).TakeLast(25).Select(t => $"{t.Time:ss.fff} {t.Text}"))}\n{string.Join('\n', Server.Actions.TakeLast(15))}");
            await Task.Delay(5);
        }
    }

    /// <summary>Waits for the end of the next match.</summary>
    public async Task<FlipSightMatchView> NextFinishAsync(int before = 0)
    {
        await Until(() => Finished.Count > before, "the end of the match");
        return Finished.ElementAt(before);
    }

    public async ValueTask DisposeAsync()
    {
        await Bot.DisposeAsync();
        await Server.DisposeAsync();
    }
}
