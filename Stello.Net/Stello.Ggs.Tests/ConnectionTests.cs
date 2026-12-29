using Stello.Engine;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Stello.Ggs.Tests;

public class ConnectionTests
{
    [Fact]
    public async Task A_loopback_server_session_frames_messages_and_receives_lines()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var received = new List<GgsMessage>();
        var closed = new TaskCompletionSource<Exception?>();
        await using var connection = new GgsConnection();
        connection.MessageReceived += m =>
        {
            lock (received)
            {
                received.Add(m);
            }
        };
        connection.Closed += e => closed.TrySetResult(e);

        Task<TcpClient> accepting = listener.AcceptTcpClientAsync();
        await connection.ConnectAsync("localhost", port, CancellationToken.None);
        using TcpClient server = await accepting;
        NetworkStream stream = server.GetStream();
        var reader = new StreamReader(stream, Encoding.Latin1);

        // The banner, then the login prompt without a newline (as Central sends it).
        await Write(stream, "\r\nGeneric Game Server (GGS) \r\n\r\n: Enter login (yours, or one you'd like to use).");
        await WaitFor(() => Count(received) == 2);
        Assert.Equal(GgsPrompt.Login, GgsParser.Parse(received[1]));

        await connection.SendLineAsync("stello");
        Assert.Equal("stello", await reader.ReadLineAsync());

        // A board message split over several writes is still one message.
        string join = string.Concat(Capture.Load("capture-8-8k.txt").Lines
            .SkipWhile(l => !l.Line.StartsWith("/os: join .26", StringComparison.Ordinal))
            .TakeWhile(l => l.Line != "READY")
            .Select(l => l.Line + "\r\n"));
        await Write(stream, join[..40]);
        await Task.Delay(30);
        await Write(stream, join[40..] + "READY\r\n");
        await WaitFor(() => Count(received) == 4);
        Assert.IsType<GgsBoardMessage>(GgsParser.Parse(received[2]));
        Assert.Equal(GgsPrompt.Ready, GgsParser.Parse(received[3]));

        server.Close();
        Assert.Null(await closed.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    private static int Count(List<GgsMessage> messages)
    {
        lock (messages)
        {
            return messages.Count;
        }
    }

    private static async Task Write(NetworkStream stream, string text)
    {
        await stream.WriteAsync(Encoding.Latin1.GetBytes(text));
        await stream.FlushAsync();
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (int i = 0; i < 300 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }
}

public class SessionTests
{
    [Fact]
    public async Task Learning_holds_new_games_back_until_the_book_is_in_use_even_when_a_game_adds_nothing()
    {
        string folder = Path.Combine(Path.GetTempPath(), "stello-ggs-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var connection = new FakeConnection();
            var sent = new List<string>();
            var settings = new GgsSettings { Login = "stlcap1", Password = "x", AutoAccept = false, SaveGames = false, LearningWorkers = 4 };
            string shipped = Path.Combine(AppContext.BaseDirectory, "Data", "opening-book.bin");
            await using (var session = new GgsSession(
                settings, folder, shipped, () => connection, _ => new FakeEngine(), () => SearchLimits.FixedDepth(2, useOpeningBook: false)))
            {
                session.Bot.ThinkRunner = action =>
                {
                    action();
                    return Task.CompletedTask;
                };
                session.Bot.Traffic += t =>
                {
                    if (t.Kind == GgsTrafficKind.Sent && t.Text.StartsWith("tell /os open", StringComparison.Ordinal))
                    {
                        lock (sent)
                        {
                            sent.Add(t.Text);
                        }
                    }
                };
                await session.Bot.ConnectAsync();
                List<GgsMessage> messages = Capture.Load("capture-8-8k.txt").Messages().ToList();
                List<GgsMessage> matches = messages.SkipWhile(m => !m.Header.Contains("+ match .26", StringComparison.Ordinal)).ToList();

                // Both games are learned (the second match came in during learning, as in the capture).
                foreach (GgsMessage message in messages)
                {
                    connection.Deliver(message);
                }

                await WaitFor(() => session.Bot.LearningStatus is null && session.LearningPending == 0);
                Assert.True(File.Exists(Path.Combine(folder, GgsSession.LearnedBookFile)));
                lock (sent)
                {
                    Assert.Contains("tell /os open 0", sent);
                    Assert.Equal("tell /os open 2", sent[^1]);
                    sent.Clear();
                }

                // The same games again add nothing: learning ends at once and Stello takes games again.
                foreach (GgsMessage message in matches)
                {
                    connection.Deliver(message);
                }

                await WaitFor(() => session.Bot.LearningStatus is null && session.LearningPending == 0);
                await Task.Delay(200);
                Assert.Null(session.Bot.LearningStatus);
                lock (sent)
                {
                    Assert.Equal("tell /os open 2", sent[^1]);
                }
            }
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Learning_waits_for_a_match_on_the_other_server()
    {
        string folder = Directory.CreateTempSubdirectory("stello-ggs-test").FullName;
        try
        {
            var connection = new FakeConnection();
            var settings = new GgsSettings { Login = "stlcap1", Password = "x", AutoAccept = false, SaveGames = false, LearningWorkers = 4 };
            await using var session = new GgsSession(
                settings, folder, Path.Combine(AppContext.BaseDirectory, "Data", "opening-book.bin"), () => connection, _ => new FakeEngine(), () => SearchLimits.FixedDepth(2, useOpeningBook: false));
            session.Bot.ThinkRunner = action =>
            {
                action();
                return Task.CompletedTask;
            };
            await session.Bot.ConnectAsync();
            session.PauseLearning(true);
            foreach (GgsMessage message in Capture.Load("capture-8-8k.txt").Messages())
            {
                connection.Deliver(message);
            }

            // The end of the match on GGS doesn't start it: a match on FlipSight still runs.
            int waiting = session.LearningPending;
            Assert.True(waiting > 0);
            await Task.Delay(500);
            Assert.Equal(waiting, session.LearningPending);
            Assert.False(File.Exists(Path.Combine(folder, GgsSession.LearnedBookFile)));

            session.PauseLearning(false);
            await WaitFor(() => session.LearningPending == 0);
            Assert.True(File.Exists(Path.Combine(folder, GgsSession.LearnedBookFile)));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (int i = 0; i < 600 && !condition(); i++)
        {
            await Task.Delay(50);
        }

        Assert.True(condition());
    }

    [Fact]
    public async Task A_finished_game_is_saved_as_ggf_and_logged()
    {
        string folder = Path.Combine(Path.GetTempPath(), "stello-ggs-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var connection = new FakeConnection();
            var engine = new FakeEngine();
            var settings = new GgsSettings { Login = "stlcap1", Password = "x", AutoAccept = false };
            await using (var session = new GgsSession(settings, folder, null, () => connection, _ => engine))
            {
                session.Bot.ThinkRunner = action =>
                {
                    action();
                    return Task.CompletedTask;
                };
                await session.Bot.ConnectAsync();
                foreach (GgsMessage message in Capture.Load("capture-8-8k.txt").Messages())
                {
                    connection.Deliver(message);
                }

                Assert.NotNull(session.LogPath);
            }

            string[] games = Directory.GetFiles(Path.Combine(folder, "games"), "*.ggf");
            Assert.Equal(2, games.Length);
            string ggf = File.ReadAllText(games.Single(g => g.Contains("_26_", StringComparison.Ordinal)));
            Assert.StartsWith("(;GM[Othello]PC[GGS/os]", ggf);
            Assert.Contains("PB[stlcap1]PW[stlcap1]", ggf);
            Assert.Contains("TY[8]RE[-20.000]", ggf);
            Assert.Contains("B[E6]W[D6]", ggf);

            string komi = File.ReadAllText(games.Single(g => g.Contains("_17_", StringComparison.Ordinal)));
            Assert.Contains("KM[-2.000]", komi);
            Assert.Contains("B[D3/-2.00]", komi);

            Assert.Equal(2, File.ReadAllLines(Path.Combine(folder, "games.txt")).Length);
            string log = File.ReadAllText(Directory.GetFiles(Path.Combine(folder, "logs")).Single());
            Assert.Contains("<< /os: + match .26", log);
            Assert.DoesNotContain(">> x" + Environment.NewLine, log);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
