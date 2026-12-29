using System.Diagnostics;
using System.Numerics;
using System.Text;
using Stello.BookTool;
using Stello.Engine;

namespace Stello.Benchmark;

/// <summary>
/// <c>ponder-replay</c>: what searching in the opponent's time is worth. In positions from played games, Stello's previous
/// move is searched, the ponder runs, the opponent's real reply is played and Stello's next search is timed.
/// </summary>
internal static class PonderCommands
{
    /// <summary>Below this share of the time per move a search is as good as instant; it keeps such times from deciding the average.</summary>
    private const double Floor = 0.01;

    /// <summary>The timed search may take this many times the time per move to reach the depth of the search without a ponder.</summary>
    private const int Patience = 4;

    /// <summary>The empties before the opponent's reply: from the opening to where Stello solves the game.</summary>
    private static readonly int[] Empties = [48, 44, 40, 36, 32, 28, 24, 20];

    /// <summary>The opponent is to move in <see cref="Board"/>; Stello came there from <see cref="Previous"/>.</summary>
    private sealed record Position(int Game, Board Previous, Board Board, Player Us, Move Reply);

    /// <param name="Seconds">Time to the depth reached without a ponder (at least <see cref="Floor"/>).</param>
    /// <param name="Depth">The depth at the time per move; the selective search to the end counts as all the empties, win/loss/draw one more and exact two more.</param>
    private readonly record struct Outcome(double Seconds, int Depth, bool Right);

    public static int Replay(Options options)
    {
        options.Allow("games", "starts", "max-starts", "opponent", "time-ms", "ponder-ms", "threads", "workers", "hash-bits", "clock-s", "positions", "synchro");
        int timeMs = options.Number("time-ms", 1000, 10, 600_000);
        int ponderMs = options.Number("ponder-ms", timeMs, 10, 600_000);
        int threads = options.Number("threads", 6, 1, SearchLimits.MaxThreads);
        int workers = options.Number("workers", Math.Max(1, Environment.ProcessorCount / threads), 1, 256);
        int hashBits = options.Number("hash-bits", 21, 10, 26);
        List<Position> positions = Positions(Games(options));
        if (options.Text("positions") is not null)
        {
            // An even choice, so that all stages of the game stay in it.
            int count = options.Number("positions", positions.Count, 1, positions.Count);
            positions = [.. Enumerable.Range(0, count).Select(i => positions[(int)((long)i * positions.Count / count)])];
        }

        bool synchro = options.Flag("synchro");
        if (options.Text("clock-s") is not null)
        {
            return Clock(positions, options.Number("clock-s", 60, 1, 3600), ponderMs, threads, workers, hashBits);
        }

        Console.WriteLine($"ponder-replay: {positions.Count} positions, {timeMs} ms per move, {ponderMs} ms ponder, {threads} threads, {workers} at a time, hash bits {hashBits}.");
        var results = new Outcome[2, positions.Count];
        var clock = Stopwatch.StartNew();
        if (synchro)
        {
            Console.WriteLine($"As in a synchro match: with a ponder, another engine searches on {threads} more threads all the time.");
        }

        bool completed = ForEach(positions, workers, hashBits, (engine, i, token) =>
        {
            int target = 0;
            for (int m = 0; m < 2; m++)
            {
                using OtherGame? other = synchro && m == 1 ? new OtherGame(positions[(i + positions.Count / 2) % positions.Count], threads, hashBits) : null;
                (results[m, i], int depth) = Measure(engine, positions[i], m == 1, timeMs, ponderMs, threads, target, token);
                target = m == 0 ? depth : target;
            }
        });
        if (!completed)
        {
            return 2;
        }

        Report(positions, results);
        Console.WriteLine($"Took {Program.Duration(clock.Elapsed)}.");
        return 0;
    }

    /// <summary>Whether Stello's clock use stays in bounds after a ponder: the time per move in time-per-game mode.</summary>
    private static int Clock(List<Position> positions, int gameSeconds, int ponderMs, int threads, int workers, int hashBits)
    {
        Console.WriteLine($"ponder-replay: time used with {gameSeconds} s left for the game, {positions.Count} positions, {ponderMs} ms ponder, {threads} threads.");
        var used = new double[2, positions.Count];
        if (!ForEach(positions, workers, hashBits, (engine, i, token) =>
        {
            Position p = positions[i];
            SearchLimits limits = SearchLimits.TimePerGame(TimeSpan.FromSeconds(gameSeconds), false, engine.HashBits) with { Threads = threads };
            for (int m = 0; m < 2; m++)
            {
                engine.ClearHash();
                engine.Search(p.Previous, p.Us, limits, cancellationToken: token);
                Ponder(engine, p, m == 1, ponderMs, threads, token);
                (Board board, _) = After(p);
                used[m, i] = engine.Search(board, p.Us, limits, cancellationToken: token).Elapsed.TotalSeconds;
            }
        }))
        {
            return 2;
        }

        Console.WriteLine("| Ponder | Average s | 95th percentile | Longest | Longest at |");
        Console.WriteLine("|---|---:|---:|---:|---:|");
        for (int m = 0; m < 2; m++)
        {
            double[] row = [.. Enumerable.Range(0, positions.Count).Select(i => used[m, i])];
            int longest = Array.IndexOf(row, row.Max());
            Console.WriteLine($"| {(m == 1 ? "yes" : "no")} | {row.Average():0.00} | {row.Order().ElementAt((int)(row.Length * 0.95)):0.00} | {row[longest]:0.00} | {positions[longest].Board.EmptyCount} empties |");
        }

        return 0;
    }

    /// <summary><c>ponder-load</c>: how much a thinking engine slows down when a second engine ponders on as many threads.</summary>
    public static int Load(Options options)
    {
        options.Allow("games", "starts", "max-starts", "opponent", "time-ms", "threads", "positions");
        int timeMs = options.Number("time-ms", 1000, 10, 600_000);
        int threads = options.Number("threads", Math.Max(1, Environment.ProcessorCount / 2), 1, SearchLimits.MaxThreads);
        List<Position> positions = [.. Positions(Games(options)).Where(p => p.Board.EmptyCount >= 28)];
        positions = [.. positions.Take(options.Number("positions", 20, 1, int.MaxValue))];
        SearchLimits limits = SearchLimits.TimePerMove(TimeSpan.FromMilliseconds(timeMs), false, 21) with { Threads = threads };
        var thinking = new SearchEngine(21);
        var pondering = new SearchEngine(21);
        var speeds = new List<(double Alone, double Both)>();
        for (int i = 0; i < positions.Count; i++)
        {
            Position p = positions[i];
            Position other = positions[(i + 1) % positions.Count];
            double[] speed = new double[2];
            // The order alternates, so a processor that gets warm hits both alike.
            foreach (int both in i % 2 == 0 ? new[] { 0, 1 } : [1, 0])
            {
                thinking.ClearHash();
                pondering.ClearHash();
                using var stop = new CancellationTokenSource();
                Task ponder = both == 0 ? Task.CompletedTask
                    : Task.Run(() => Ponderer.Run(pondering, other.Board, other.Us.Opponent(), threads, null, stop.Token));
                SearchResult result = thinking.Search(p.Previous, p.Us, limits);
                stop.Cancel();
                ponder.Wait();
                speed[both] = result.Nodes / result.Elapsed.TotalSeconds / 1e6;
            }

            speeds.Add((speed[0], speed[1]));
        }

        double ratio = Math.Exp(speeds.Average(s => Math.Log(s.Both / s.Alone)));
        Console.WriteLine($"ponder-load: {positions.Count} positions, {timeMs} ms, 2 × {threads} threads of {Environment.ProcessorCount}: alone {speeds.Average(s => s.Alone):0.0} Mn/s, "
            + $"with the other half pondering {speeds.Average(s => s.Both):0.0} Mn/s ({ratio - 1:+0.0 %;-0.0 %}).");
        return 0;
    }

    private static (Outcome Outcome, int Depth) Measure(
        SearchEngine engine, Position p, bool pondering, int timeMs, int ponderMs, int threads, int target, CancellationToken cancellationToken)
    {
        engine.ClearHash();
        SearchLimits limits = SearchLimits.TimePerMove(TimeSpan.FromMilliseconds(timeMs), false, engine.HashBits) with { Threads = threads };
        engine.Search(p.Previous, p.Us, limits, cancellationToken: cancellationToken);
        PonderInfo? ponder = Ponder(engine, p, pondering, ponderMs, threads, cancellationToken);

        (Board board, int empties) = After(p);
        // The finished depths of one long search, with their times. It ends when both answers are known.
        var done = new List<(int Depth, double Ms)>();
        using var enough = new CancellationTokenSource();
        long started = Stopwatch.GetTimestamp();
        double Ms() => Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        void Reached(int depth)
        {
            if (done.Count == 0 || depth > done[^1].Depth)
            {
                done.Add((depth, Ms()));
            }

            Check();
        }

        void Check()
        {
            if (Ms() >= timeMs && done.Count > 0 && done[^1].Depth >= target)
            {
                enough.Cancel();
            }
        }

        using var timer = new Timer(_ => enough.Cancel(), null, Patience * timeMs, Timeout.Infinite);
        engine.IterationDone = (depth, _) => Reached(depth);
        SearchResult result = engine.Search(
            board, p.Us, SearchLimits.TimePerMove(TimeSpan.FromMilliseconds(2 * Patience * timeMs), false, engine.HashBits) with { Threads = threads },
            // A stage of the endgame search is finished when the next one reports: the selective searches to the end, then
            // win/loss/draw, then exact.
            new Callback(info => { if (info.Kind == ScoreKind.WinLossDraw) Reached(empties); else if (info.Kind == ScoreKind.Exact) Reached(empties + 1); else Check(); }),
            cancellationToken, enough.Token);
        engine.IterationDone = null;
        double total = Ms();
        if (result.Kind == ScoreKind.Exact)
        {
            done.Add((empties + 2, total));
        }

        int depthAtTime = done.Where(d => d.Ms <= timeMs).Select(d => d.Depth).DefaultIfEmpty(0).Max();
        int goal = pondering ? target : depthAtTime;
        double ms = done.Where(d => d.Depth >= goal).Select(d => d.Ms).DefaultIfEmpty(total).Min();
        return (new Outcome(Math.Max(ms, Floor * timeMs) / 1000, depthAtTime, ponder?.Expected == p.Reply.Square), depthAtTime);
    }

    private static PonderInfo? Ponder(SearchEngine engine, Position p, bool pondering, int ponderMs, int threads, CancellationToken cancellationToken)
    {
        if (!pondering)
        {
            return null;
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        stop.CancelAfter(ponderMs);
        PonderInfo? result = Ponderer.Run(engine, p.Board, p.Us.Opponent(), threads, null, stop.Token);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }

    private static void Report(List<Position> positions, Outcome[,] results)
    {
        double Mean(int m, IEnumerable<int> set) => Math.Exp(set.Average(i => Math.Log(results[m, i].Seconds)));
        int[] all = [.. Enumerable.Range(0, positions.Count)];
        (double low, double high) = Interval(positions, i => Math.Log(results[1, i].Seconds / results[0, i].Seconds));
        Console.WriteLine();
        Console.WriteLine($"Time to the depth reached without a ponder: {Mean(0, all):0.000} s without, {Mean(1, all):0.000} s with ({Mean(1, all) / Mean(0, all):P0}, 95 % interval {low:P0} – {high:P0}).");
        Console.WriteLine($"Average depth at equal time: {all.Average(i => results[0, i].Depth):0.00} without, {all.Average(i => results[1, i].Depth):0.00} with.");
        Console.WriteLine();
        Console.WriteLine("| Positions | Number | Time with a ponder |");
        Console.WriteLine("|---|---:|---:|");
        foreach (IGrouping<bool, int> group in all.GroupBy(i => results[1, i].Right).OrderByDescending(g => g.Key))
        {
            Console.WriteLine($"| Guess {(group.Key ? "right" : "wrong")} | {group.Count()} | {Mean(1, group) / Mean(0, group):P0} |");
        }

        foreach (IGrouping<int, int> group in all.GroupBy(i => positions[i].Board.EmptyCount / 4 * 4).OrderByDescending(g => g.Key))
        {
            Console.WriteLine($"| {group.Key}–{group.Key + 3} empties | {group.Count()} | {Mean(1, group) / Mean(0, group):P0} |");
        }
    }

    /// <summary>The 95 % interval of a mean ratio, resampling whole games (positions of one game are alike).</summary>
    private static (double Low, double High) Interval(List<Position> positions, Func<int, double> log)
    {
        double[][] games = [.. Enumerable.Range(0, positions.Count).GroupBy(i => positions[i].Game).Select(g => g.Select(log).ToArray())];
        var random = new Random(1);
        var means = new double[2000];
        for (int s = 0; s < means.Length; s++)
        {
            double[][] sample = [.. games.Select(_ => games[random.Next(games.Length)])];
            means[s] = Math.Exp(sample.Sum(g => g.Sum()) / sample.Sum(g => g.Length));
        }

        Array.Sort(means);
        return (means[(int)(means.Length * 0.025)], means[(int)(means.Length * 0.975)]);
    }

    private static bool ForEach(List<Position> positions, int workers, int hashBits, Action<SearchEngine, int, CancellationToken> work)
    {
        int next = -1;
        int done = 0;
        return Program.Cancellable(token => ParallelWork.Run(workers, () =>
        {
            var engine = new SearchEngine(hashBits);
            int i;
            while ((i = Interlocked.Increment(ref next)) < positions.Count)
            {
                work(engine, i, token);
                int count = Interlocked.Increment(ref done);
                if (count % 40 == 0)
                {
                    Console.WriteLine($"  {count}/{positions.Count}");
                }
            }
        }, token));
    }

    private static (Board Board, int Empties) After(Position p)
    {
        Board board = p.Board.Play(p.Us.Opponent(), p.Reply.Square!.Value);
        return (board, board.EmptyCount);
    }

    /// <summary>The opponent's replies in the games, one for each number of <see cref="Empties"/>, where both sides have a choice.</summary>
    private static List<Position> Positions(IReadOnlyList<(string Start, Player Us, Move[] Moves)> games)
    {
        var positions = new List<Position>();
        for (int g = 0; g < games.Count; g++)
        {
            (Board board, Player toMove) = BookTextFormat.Replay(games[g].Start);
            Player us = games[g].Us;
            Board? previous = null;
            int band = 0;
            foreach (Move move in games[g].Moves)
            {
                if (toMove == us)
                {
                    previous = Choices(board, us) ? board : null;
                }
                else if (band < Empties.Length && board.EmptyCount <= Empties[band] && move.Square is { } reply
                    && previous is { } before && Choices(board, toMove) && Choices(board.Play(toMove, reply), us))
                {
                    positions.Add(new Position(g, before, board, us, move));
                    while (band < Empties.Length && board.EmptyCount <= Empties[band])
                    {
                        band++;
                    }
                }

                board = move.Square is { } square ? board.Play(toMove, square) : board;
                toMove = toMove.Opponent();
            }
        }

        return positions;

        static bool Choices(Board board, Player player) => BitOperations.PopCount(board.LegalMoves(player)) >= 2;
    }

    /// <summary>
    /// The games in the file <c>--games</c>, a line "start colour moves" each. Without the file they are played first: Stello
    /// against <c>--opponent</c>, two games from each of <c>--max-starts</c> positions.
    /// </summary>
    private static List<(string Start, Player Us, Move[] Moves)> Games(Options options)
    {
        string path = options.Text("games") ?? throw new ArgumentException("Give the games file with --games; it is made if it doesn't exist.");
        if (!File.Exists(path))
        {
            MatchSide stello = MatchCommands.ParseSide("time-ms=200,threads=2,hash-bits=20,name=Stello");
            MatchSide opponent = MatchCommands.ParseSide(options.Text("opponent") ?? "engine=egaroucid8-cpp,time-ms=200,threads=2,name=opponent");
            List<string> starts = [.. MatchCommands.LoadStarts(options.Text("starts")).Take(options.Number("max-starts", 16, 1, 10_000))];
            Console.WriteLine($"Playing {2 * starts.Count} games against {opponent.Description ?? opponent.Name} for {path}.");
            var text = new StringBuilder($"# Games for ponder-replay: Stello against {opponent.Description}. <start> <Stello's colour> <moves>\n");
            if (!Program.Cancellable(token =>
            {
                foreach (MatchPair pair in new EngineMatch(stello, opponent, Math.Max(1, Environment.ProcessorCount / 4)).Play(starts, null, token))
                {
                    foreach (MatchGame game in new[] { pair.AFirst, pair.BFirst })
                    {
                        text.Append($"{pair.Start} {game.ColourB.Opponent()} {string.Join(',', game.Moves)}\n");
                    }
                }
            }))
            {
                throw new ArgumentException("Stopped before the games were played.");
            }

            File.WriteAllText(path, text.ToString());
        }

        return [.. File.ReadLines(path).Where(line => line.Length > 0 && line[0] != '#').Select(line =>
        {
            string[] parts = line.Split(' ');
            return (parts[0], Enum.Parse<Player>(parts[1]), parts[2].Split(',').Select(m => Move.TryParse(m, out Move? move) ? move.Value : throw new FormatException($"{m} is not a move.")).ToArray());
        })];
    }

    /// <summary>The other game of a synchro match: an engine that searches until it is disposed.</summary>
    private sealed class OtherGame : IDisposable
    {
        [ThreadStatic]
        private static SearchEngine? _engine;

        private readonly CancellationTokenSource _stop = new();
        private readonly Task _search;

        public OtherGame(Position p, int threads, int hashBits)
        {
            SearchEngine engine = _engine ??= new SearchEngine(hashBits);
            engine.ClearHash();
            _search = Task.Run(() =>
            {
                while (!_stop.IsCancellationRequested)
                {
                    engine.ClearHash();
                    Ponderer.Run(engine, p.Board, p.Us.Opponent(), threads, null, _stop.Token);
                }
            });
        }

        public void Dispose()
        {
            _stop.Cancel();
            _search.Wait();
            _stop.Dispose();
        }
    }

    private sealed class Callback(Action<SearchInfo> action) : IProgress<SearchInfo>
    {
        public void Report(SearchInfo value) => action(value);
    }
}
