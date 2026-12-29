using System.Text.RegularExpressions;
using Stello.Engine;

namespace Stello.Ggs.Tests;

/// <summary>A captured session: what GGS sent (<c>&lt;&lt;</c>) and what the capture client sent (<c>&gt;&gt;</c>).</summary>
internal sealed partial record Capture(IReadOnlyList<(bool Received, string Line)> Lines)
{
    public static Capture Load(string name)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Data", name);
        var lines = new List<(bool, string)>();
        foreach (string raw in File.ReadLines(path))
        {
            Match m = LineRegex().Match(raw);
            if (m.Success)
            {
                lines.Add((m.Groups[1].Value == "<<", m.Groups[2].Value));
            }
        }

        return new Capture(lines);
    }

    /// <summary>The received text as GGS sent it (lines ending in CRLF).</summary>
    public string ReceivedText => string.Concat(Lines.Where(l => l.Received).Select(l => l.Line + "\r\n"));

    public IEnumerable<string> Sent => Lines.Where(l => !l.Received).Select(l => l.Line);

    /// <summary>Frames the received lines into messages.</summary>
    public List<GgsMessage> Messages()
    {
        var framer = new GgsFramer();
        var messages = framer.Push(ReceivedText);
        messages.AddRange(framer.Flush());
        return messages;
    }

    [GeneratedRegex(@"^\s*\d+\.\d+ (<<|>>) (.*)$")]
    private static partial Regex LineRegex();
}

/// <summary>An in-memory connection: tests deliver messages; the bot's sent lines are recorded.</summary>
internal sealed class FakeConnection : IGgsConnection
{
    public List<string> Sent { get; } = [];

    public event Action<GgsMessage>? MessageReceived;

    public event Action<Exception?>? Closed;

    public bool IsConnected { get; private set; }

    public Task ConnectAsync(string host, int port, CancellationToken cancellationToken)
    {
        IsConnected = true;
        return Task.CompletedTask;
    }

    public Task SendLineAsync(string line, CancellationToken cancellationToken = default)
    {
        lock (Sent)
        {
            Sent.Add(line);
        }

        return Task.CompletedTask;
    }

    public void Deliver(GgsMessage message) => MessageReceived?.Invoke(message);

    public void Deliver(string text)
    {
        var framer = new GgsFramer();
        foreach (GgsMessage message in framer.Push(text.Replace("\n", "\r\n") + "\r\n").Concat(framer.Flush()))
        {
            Deliver(message);
        }
    }

    public void Close(Exception? failure = null)
    {
        IsConnected = false;
        Closed?.Invoke(failure);
    }

    public ValueTask DisposeAsync()
    {
        IsConnected = false;
        return ValueTask.CompletedTask;
    }
}

/// <summary>An engine that plays scripted moves, or the first legal move, and records what it was asked.</summary>
internal sealed class FakeEngine : IGgsEngine
{
    public Queue<string> Script { get; } = new();

    public List<GgsThinkRequest> Requests { get; } = [];

    public int NewGames { get; private set; }

    public double Eval { get; set; } = 1.5;

    /// <summary>What a search reports before it ends, and what it then waits for.</summary>
    public GgsSearchStatus? Status { get; set; }

    public ManualResetEventSlim? Hold { get; set; }

    public void NewGame() => NewGames++;

    public List<GgsPonderRequest> Ponders { get; } = [];

    /// <summary>The ponders that were stopped before they ended by themselves.</summary>
    public int StoppedPonders { get; private set; }

    /// <summary>What a ponder reports; it then runs until it is stopped if <see cref="KeepPondering"/>.</summary>
    public GgsPonderStatus? PonderStatus { get; set; }

    public bool KeepPondering { get; set; }

    public Exception? PonderFailure { get; set; }

    public GgsPonderStatus? Ponder(GgsPonderRequest request, IProgress<GgsPonderStatus>? progress, CancellationToken cancellationToken)
    {
        Ponders.Add(request);
        if (PonderFailure is { } failure)
        {
            throw failure;
        }

        if (PonderStatus is { } status)
        {
            progress?.Report(status);
        }

        if (KeepPondering && cancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(10)))
        {
            StoppedPonders++;
        }

        return PonderStatus;
    }

    public GgsThinkResult Think(GgsThinkRequest request, IProgress<GgsSearchStatus>? progress, CancellationToken cancellationToken, CancellationToken moveNowToken)
    {
        Requests.Add(request);
        if (Status is { } status)
        {
            progress?.Report(status);
        }

        Hold?.Wait(TimeSpan.FromSeconds(10), CancellationToken.None);
        Move move;
        if (Script.TryDequeue(out string? next))
        {
            Assert.True(Move.TryParse(next, out Move? scripted), next);
            move = scripted.Value;
        }
        else
        {
            ulong legal = request.Board.LegalMoves(request.ToMove);
            move = legal == 0 ? Move.Pass : new Move(new Square(System.Numerics.BitOperations.TrailingZeroCount(legal)));
        }

        Assert.True(move.IsPass || request.Board.IsLegal(request.ToMove, move.Square!.Value), $"{move} is not legal");
        return new GgsThinkResult(move, Eval, ScoreKind.Heuristic, 10, 1000, TimeSpan.FromMilliseconds(5));
    }

    public void Dispose()
    {
    }
}

/// <summary>A bot logged in as <paramref name="login"/> over a fake connection, with searches run inline.</summary>
internal sealed class BotHarness : IAsyncDisposable
{
    public BotHarness(string login = "stello", GgsSettings? settings = null, TimeProvider? time = null, GgsPlayerStore? players = null, GgsChatStore? chat = null)
    {
        settings ??= new GgsSettings();
        settings.Login = login;
        settings.Password = "secret";
        Bot = new GgsBot(settings, () => Connection, slot => Engines[slot], time, Players = players ?? new GgsPlayerStore(), Chat = chat ?? new GgsChatStore()) { ThinkRunner = action => { action(); return Task.CompletedTask; } };
        Bot.Traffic += t =>
        {
            if (t.Kind == GgsTrafficKind.Sent)
            {
                lock (Sent)
                {
                    Sent.Add(t.Text);
                }
            }
        };
        Bot.GameFinished += Finished.Add;
    }

    public FakeConnection Connection { get; } = new();

    public FakeEngine[] Engines { get; } = [new FakeEngine(), new FakeEngine()];

    public GgsBot Bot { get; }

    /// <summary>The known opponents; share it with another harness to test a second session.</summary>
    public GgsPlayerStore Players { get; }

    /// <summary>The conversations.</summary>
    public GgsChatStore Chat { get; }

    public List<string> Sent { get; } = [];

    public List<GgsGameRecord> Finished { get; } = [];

    public async Task LoginAsync()
    {
        await Bot.ConnectAsync();
        Connection.Deliver(": Enter login (yours, or one you'd like to use).");
        Connection.Deliver(": Enter your password.");
        Connection.Deliver("READY");
        Sent.Clear();
    }

    public List<string> TakeSent()
    {
        lock (Sent)
        {
            List<string> sent = [.. Sent];
            Sent.Clear();
            return sent;
        }
    }

    public ValueTask DisposeAsync() => Bot.DisposeAsync();
}

/// <summary>Real time, but one-shot timers fire only when told to.</summary>
internal sealed class ManualTime : TimeProvider
{
    private readonly List<ManualTimer> _timers = [];

    private TimeSpan _skipped;

    /// <summary>Lets time pass without firing timers.</summary>
    public void Skip(TimeSpan time) => _skipped += time;

    public override long GetTimestamp() => base.GetTimestamp() + (long)(_skipped.TotalSeconds * TimestampFrequency);

    /// <summary>Fires the timers that repeat.</summary>
    public void FireAgain()
    {
        foreach (ManualTimer timer in _timers.Where(t => t.Repeats).ToList())
        {
            timer.Run();
        }
    }

    /// <summary>How often a timer was started again before it fired.</summary>
    public int Restarts { get; private set; }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, () => callback(state)) { Due = dueTime, Repeats = period > TimeSpan.Zero };
        _timers.Add(timer);
        return timer;
    }

    public void Fire(TimeSpan due)
    {
        foreach (ManualTimer timer in _timers.Where(t => t.Due == due).ToList())
        {
            timer.Due = null;
            timer.Run();
        }
    }

    private sealed class ManualTimer(ManualTime time, Action run) : ITimer
    {
        /// <summary>Null when fired or disposed.</summary>
        public TimeSpan? Due { get; set; }

        public bool Repeats { get; set; }

        public Action Run { get; } = run;

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            time.Restarts++;
            Due = dueTime;
            return true;
        }

        public void Dispose()
        {
            Due = null;
            Repeats = false;
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
