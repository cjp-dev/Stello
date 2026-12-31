using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using GameShell;
using Microsoft.JSInterop;
using Stello.App.Models;
using Stello.Engine;
using Stello.Web.Services;
using Stello.Web.Worker;

namespace Stello.Net.Tests;

public sealed class WebHostTests
{
    private static readonly ThreadCounts SingleThread = new(1, 1);

    [Fact]
    public void LocalStorageBookStore_Load_ReturnsNullOnJsSecurityException()
    {
        var js = new FakeJsRuntime { ThrowOnInvoke = new JSException("SecurityError: localStorage disabled") };
        var store = new LocalStorageBookStore(js);

        Assert.Null(store.Load());
    }

    [Fact]
    public void BrowserDialogService_Beep_SwallowsJsException()
    {
        var js = new FakeJsRuntime { ThrowOnInvoke = new JSException("AudioContext blocked") };
        var dialogs = new BrowserDialogService(js, new ShellDialogs(), SingleThread);

        Exception? ex = Record.Exception(() => dialogs.Beep());
        Assert.Null(ex);
    }

    [Fact]
    public async Task BrowserGameFileService_SaveAsync_WrapsJsExceptionInIoException()
    {
        var js = new FakeJsRuntime { ThrowOnInvokeAsync = new JSException("Download blocked") };
        var dialogs = new BrowserDialogService(js, new ShellDialogs(), SingleThread);
        var files = new BrowserGameFileService(js, dialogs);

        await Assert.ThrowsAsync<IOException>(() => files.SaveAsync("d3 c5", "game.stello", askForName: false));
    }

    [Fact]
    public void EngineProtocol_MoveNowResult_RejectsIllegalReportedMove()
    {
        var staleIllegal = new SearchInfo(6, Square.Parse("a1"), Square.Parse("h8"), 120, ScoreKind.Heuristic, 100, 90, TimeSpan.FromMilliseconds(5));
        SearchResult res = EngineProtocol.MoveNowResult(Board.Initial, Player.Black, staleIllegal, (staleIllegal.Score, staleIllegal.Kind), TimeSpan.FromMilliseconds(10));

        Assert.NotNull(res.Move.Square);
        Assert.True(Board.Initial.IsLegal(Player.Black, res.Move.Square.Value));
    }

    [Fact]
    public void EngineProtocol_MoveNowResult_CallsNothingProvenInTheMiddleOfAProof()
    {
        var losing = new SearchInfo(24, Square.Parse("d3"), Square.Parse("d3"), -2, ScoreKind.WinLossDraw, 100, 90, TimeSpan.Zero);
        SearchResult stopped = EngineProtocol.MoveNowResult(Board.Initial, Player.Black, losing, (600, ScoreKind.Heuristic), TimeSpan.Zero);
        Assert.Equal((600, ScoreKind.Heuristic), (stopped.Score, stopped.Kind));
        stopped = EngineProtocol.MoveNowResult(Board.Initial, Player.Black, losing, (600, ScoreKind.WinLossDraw), TimeSpan.Zero);
        Assert.Equal((1, ScoreKind.WinLossDraw), (stopped.Score, stopped.Kind));
    }

    [Fact]
    public async Task WebEngineHost_IgnoresStaleProgressIds_AndCancelsImmediatelyDuringMoveNowGraceWindow()
    {
        var js = new FakeJsRuntime();
        var store = new LocalStorageBookStore(js);
        var book = OpeningBook.CreateEmpty();
        var host = new WebEngineHost(js, store, book, SingleThread, startThreads: 1);

        // First search: verifies stale progress IDs are dropped while active searchId progress is forwarded.
        var reports = new List<SearchInfo>();
        IProgress<SearchInfo> progress = new Progress<SearchInfo>(reports.Add);
        js.Client.OnSearch = (_, searchId) =>
        {
            host.OnProgress(searchId - 1, EngineProtocol.WriteProgress(new SearchInfo(1, Square.Parse("a1"), Square.Parse("a1"), -999, ScoreKind.Heuristic, 1, 1, TimeSpan.Zero)));
            host.OnProgress(searchId, EngineProtocol.WriteProgress(new SearchInfo(4, Square.Parse("d3"), Square.Parse("d3"), 50, ScoreKind.Heuristic, 10, 5, TimeSpan.FromMilliseconds(2))));
            return Task.FromResult(EngineProtocol.WriteResult(new SearchResult(new Move(Square.Parse("d3")), 50, ScoreKind.Heuristic, 4, 10, 5, TimeSpan.FromMilliseconds(2))));
        };

        SearchResult first = await host.ChooseMoveAsync(
            Board.Initial,
            Player.Black,
            SearchLimits.FixedDepth(4, useOpeningBook: false),
            progress,
            CancellationToken.None,
            CancellationToken.None);

        Assert.Equal(new Move(Square.Parse("d3")), first.Move);
        await Task.Delay(25);
        Assert.All(reports, r => Assert.Equal(4, r.Depth));

        // Second search: trigger MoveNow, then cancel immediately during 300ms grace window.
        var pendingSearch = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        js.Client.Signals.Clear();
        js.Client.OnSearch = (_, _) => pendingSearch.Task;

        using var cancel = new CancellationTokenSource();
        using var moveNow = new CancellationTokenSource();
        Task<SearchResult> searchTask = host.ChooseMoveAsync(
            Board.Initial,
            Player.Black,
            SearchLimits.FixedDepth(10, useOpeningBook: false),
            null,
            cancel.Token,
            moveNow.Token);

        await Task.Delay(20);
        moveNow.Cancel();
        await Task.Delay(15);
        cancel.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await searchTask.WaitAsync(TimeSpan.FromMilliseconds(200)));
        Assert.Equal([1, 2], js.Client.Signals);
    }

    [Fact]
    public async Task StartupBook_LoadsShippedBookWhenEmpty_AndPreservesSavedUserBookOnUpgrade()
    {
        byte[] shippedBytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Data", "OPENING"));
        int httpRequests = 0;
        var handler = new StubHttpMessageHandler(_ =>
        {
            httpRequests++;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(shippedBytes) };
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://stello.test/") };
        var js = new FakeJsRuntime();
        var store = new LocalStorageBookStore(js);

        // Fresh install: empty localStorage falls back to data/OPENING.bin without overwriting storage.
        var freshStartup = new StartupBook(http, store);
        await freshStartup.LoadAsync();
        Assert.Null(freshStartup.Notice);
        Assert.Equal(1, httpRequests);
        Assert.Equal(10_010, freshStartup.Book.PositionCount);
        Assert.False(js.Storage.ContainsKey("stello.book"));

        // Upgrade with saved user games: preserves localStorage book without hitting HTTP or overwriting it.
        OpeningBook userBook = OpeningBook.Load(new MemoryStream(Encoding.UTF8.GetBytes("# Stello opening book, format 2\nd3 c5:123:H\n")));
        Assert.True(store.Save(userBook));
        string savedPayload = js.Storage["stello.book"];
        int requestsBeforeUpgrade = httpRequests;

        var upgradeStartup = new StartupBook(http, store);
        await upgradeStartup.LoadAsync();
        Assert.Null(upgradeStartup.Notice);
        Assert.Equal(requestsBeforeUpgrade, httpRequests);
        Assert.Equal(savedPayload, js.Storage["stello.book"]);
        Assert.Equal(1, upgradeStartup.Book.PositionCount);
        Assert.True(upgradeStartup.Book.TryGetMove(GameRecordFormat.Parse("d3").Board, Player.White, new Random(0), out BookMove move));
        Assert.Equal(Square.Parse("c5"), move.Square);
        Assert.Equal(123, move.Value);

        // Upgrade from a legacy STBK format-2 binary user book stored in localStorage preserves user games cleanly.
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
        {
            w.Write("STBK"u8);
            w.Write((byte)2);
            w.Write(1);
            w.Write(1);
            w.Write((byte)1);
            w.Write((byte)Square.Parse("c3").Index);
            w.Write((short)321);
            w.Write((byte)1); // Heuristic
            w.Write((byte)1); // Time
            w.Write7BitEncodedInt(60_000);
            w.Write((byte)16);
            w.Write((byte)6);
            w.Write7BitEncodedInt(0);
        }

        js.Storage["stello.book"] = Convert.ToBase64String(ms.ToArray());
        var v2Upgrade = new StartupBook(http, store);
        await v2Upgrade.LoadAsync();
        Assert.Null(v2Upgrade.Notice);
        Assert.Equal(1, v2Upgrade.Book.PositionCount);
        Assert.True(v2Upgrade.Book.TryGetMove(GameRecordFormat.Parse("d3").Board, Player.White, new Random(0), out BookMove v2Move));
        Assert.Equal(Square.Parse("c3"), v2Move.Square);
        Assert.Equal(321, v2Move.Value);
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }

    private sealed class FakeJsRuntime : IJSInProcessRuntime
    {
        public FakeClient Client { get; } = new();
        public Dictionary<string, string> Storage { get; } = new(StringComparer.Ordinal);
        public JSException? ThrowOnInvoke { get; init; }
        public JSException? ThrowOnInvokeAsync { get; init; }

        public TResult Invoke<TResult>(string identifier, params object?[]? args)
        {
            if (ThrowOnInvoke is not null)
            {
                throw ThrowOnInvoke;
            }
            if (identifier == "localStorage.getItem" && args is [string getKey])
            {
                return Storage.TryGetValue(getKey, out string? value) ? (TResult)(object)value : default!;
            }
            if (identifier == "localStorage.setItem" && args is [string setKey, string setValue])
            {
                Storage[setKey] = setValue;
                return default!;
            }
            return default!;
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            if (ThrowOnInvokeAsync is not null)
            {
                throw ThrowOnInvokeAsync;
            }
            if (identifier == "import" && typeof(TValue) == typeof(IJSInProcessObjectReference))
            {
                return ValueTask.FromResult((TValue)(object)Client);
            }
            return ValueTask.FromResult(default(TValue)!);
        }
    }

    private sealed class FakeClient : IJSInProcessObjectReference
    {
        public List<int> Signals { get; } = [];
        public Func<string, long, Task<string>>? OnSearch { get; set; }

        public TValue Invoke<TValue>(string identifier, params object?[]? args)
        {
            if (identifier == "signal" && args is [int code] && typeof(TValue) == typeof(bool))
            {
                Signals.Add(code);
                return (TValue)(object)true;
            }
            return default!;
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public async ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            if (identifier == "start" && typeof(TValue) == typeof(string))
            {
                return (TValue)(object)"5.0";
            }
            if (identifier == "call" && args is ["search", string reqJson, long searchId] && typeof(TValue) == typeof(string))
            {
                string res = OnSearch is not null
                    ? await OnSearch(reqJson, searchId)
                    : EngineProtocol.WriteResult(new SearchResult(new Move(Square.Parse("d3")), 0, ScoreKind.None, 1, 1, 1, TimeSpan.Zero));
                return (TValue)(object)res;
            }
            return default!;
        }

        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
