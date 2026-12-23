using System.Diagnostics;
using Stello.Engine;

namespace Stello.BookTool;

/// <summary>The commands that run the engine for a long time: recalc and match. Ctrl+C stops them cleanly.</summary>
internal static class SearchCommands
{
    private static readonly int DefaultWorkers = Math.Max(1, Environment.ProcessorCount / 2);

    public static int Recalc(Options options)
    {
        options.Allow("time-s", "depth", "workers", "save-every", "hash-bits");
        string path = options[0];
        SearchLimits limits = options.Limits(SearchLimits.TimePerMove(TimeSpan.FromSeconds(60)));
        int workers = options.Number("workers", DefaultWorkers, 1, 256);
        int saveEvery = options.Number("save-every", 10, 1, 100_000);
        int hashBits = options.Number("hash-bits", 19, 10, 26);

        OpeningBook before = OpeningBook.Load(path);
        OpeningBook book = OpeningBook.Load(path);
        var recalculator = new BookRecalculator(book, limits, workers, hashBits);
        Console.WriteLine(
            $"{recalculator.LeafPositions:N0} leaf positions; {recalculator.ToSearch:N0} to search, " +
            $"{recalculator.LeafPositions - recalculator.ToSearch:N0} already good enough. " +
            $"{LimitText(limits)} per position, {workers} workers. Ctrl+C stops and saves; run again to continue.");

        var clock = Stopwatch.StartNew();
        TimeSpan searching = TimeSpan.Zero;
        bool completed = Cancellable(token => recalculator.Run(
            progress =>
            {
                searching += progress.Elapsed;
                TimeSpan left = searching / progress.Done * (progress.Total - progress.Done) / Math.Min(workers, progress.Total);
                Console.WriteLine(
                    $"[{progress.Done,6:N0}/{progress.Total:N0}] ply {progress.Ply,2} {progress.Line} {progress.Value,6} " +
                    $"{progress.Origin} d{progress.Effort.DepthReached} ({progress.Elapsed.TotalSeconds:0.0} s), left {Duration(left)}");
            },
            () => Program.WriteText(book, path),
            saveEvery,
            token));

        BookMinimax.Run(book);
        Program.WriteText(book, path);

        BookComparison comparison = BookComparison.Of(before, book);
        string reportPath = Path.ChangeExtension(path, ".report.txt");
        using (var writer = new StreamWriter(reportPath))
        {
            comparison.Write(writer, $"Recalculated {path} with {LimitText(limits)} per position ({DateTime.Now:yyyy-MM-dd HH:mm})");
        }

        Console.WriteLine(
            $"{(completed ? "Finished" : "Stopped")} after {Duration(clock.Elapsed)}. Values changed: {comparison.ValuesChanged:N0}; " +
            $"positions with another first move: {comparison.BestMoveChanges.Count:N0}. Report: {reportPath}.");
        Console.WriteLine("The values are backed up and sorted. Run build to update the binary book.");
        return completed ? 0 : 2;
    }

    public static int Calclib(Options options)
    {
        options.Allow("time-s", "depth", "threshold", "max-ply", "max-adds", "workers", "save-every", "hash-bits", "fresh");
        string path = options[0];
        SearchLimits limits = options.Limits(SearchLimits.TimePerMove(TimeSpan.FromSeconds(60)));
        int threshold = options.Number("threshold", 100, 0, 100_000);
        int maxPly = options.Number("max-ply", 30, 1, 60);
        int maxAdds = options.Number("max-adds", 3, 1, 64);
        int workers = options.Number("workers", DefaultWorkers, 1, 256);
        int saveEvery = options.Number("save-every", 10, 1, 100_000);
        int hashBits = options.Number("hash-bits", 19, 10, 26);
        bool fresh = options.Flag("fresh");

        string donePath = path + ".calclib.done";
        string cachePath = path + ".devcache.txt";
        HashSet<BookKey> completedKeys = !fresh ? ReadBookKeys(donePath) : [];
        BookDeviationCache cache = !fresh ? BookDeviationCache.Load(cachePath) : new BookDeviationCache();

        OpeningBook before = OpeningBook.Load(path);
        OpeningBook book = OpeningBook.Load(path);
        var calclib = new BookCalclib(book, limits, threshold, maxPly, maxAdds, workers, hashBits, completedKeys, cache);
        Console.WriteLine(
            $"{calclib.CandidatePositions:N0} positions with unbooked moves (ply <= {maxPly}); " +
            $"{calclib.ToSearch:N0} to check ({completedKeys.Count:N0} already checked, {cache.Count:N0} cached deviations). " +
            $"{LimitText(limits)}/probe, threshold {threshold} cp, max {maxAdds} adds/pos, {workers} workers. Ctrl+C stops and saves.");

        var clock = Stopwatch.StartNew();
        TimeSpan searching = TimeSpan.Zero;
        int totalAdded = 0;
        bool completed = Cancellable(token => calclib.Run(
            progress =>
            {
                searching += progress.Elapsed;
                totalAdded += progress.Added;
                completedKeys.Add(progress.Key);
                TimeSpan left = searching / progress.Done * (progress.Total - progress.Done) / Math.Min(workers, progress.Total);
                string addedNote = progress.Added > 0
                    ? $" +{progress.Added} ({progress.BestAdded}:{progress.BestAddedValue})"
                    : "";
                Console.WriteLine(
                    $"[{progress.Done,5:N0}/{progress.Total:N0}] ply {progress.Ply,2} {progress.Line}{addedNote} ({progress.Elapsed.TotalSeconds:0.0} s), left {Duration(left)}");
            },
            () =>
            {
                Program.WriteText(book, path);
                WriteBookKeys(donePath, completedKeys);
                WriteCache(cachePath, cache);
            },
            saveEvery,
            token));

        BookMinimax.Run(book);
        Program.WriteText(book, path);
        WriteCache(cachePath, cache);

        if (completed)
        {
            File.Delete(donePath);
        }
        else
        {
            WriteBookKeys(donePath, completedKeys);
        }

        BookComparison comparison = BookComparison.Of(before, book);
        string reportPath = Path.ChangeExtension(path, ".calclib.report.txt");
        using (var writer = new StreamWriter(reportPath))
        {
            comparison.Write(writer, $"Calclib {path} with {LimitText(limits)}/probe, threshold {threshold} cp ({DateTime.Now:yyyy-MM-dd HH:mm})");
        }

        Console.WriteLine(
            $"{(completed ? "Finished" : "Stopped")} after {Duration(clock.Elapsed)}. Added moves: {totalAdded:N0}; " +
            $"values changed: {comparison.ValuesChanged:N0}; positions with another first move: {comparison.BestMoveChanges.Count:N0}; " +
            $"dev cache: {cache.Hits:N0} hits / {cache.Count:N0} entries. Report: {reportPath}.");
        Console.WriteLine("The values are backed up and sorted. Run build to update the binary book.");
        return completed ? 0 : 2;
    }

    public static int Expand(Options options)
    {
        options.Allow("time-s", "depth", "omega", "max-ply", "max-positions", "iterations", "max-time-min", "priority", "workers", "save-every", "hash-bits", "fresh");
        string path = options[0];
        SearchLimits limits = options.Limits(SearchLimits.TimePerMove(TimeSpan.FromSeconds(60)));
        int omega = options.Number("omega", 50, 0, 100_000);
        int maxPly = options.Number("max-ply", 28, 1, 60);
        int maxPositions = options.Number("max-positions", 6000, 1, 5_000_000);
        int maxIterations = options.Number("iterations", int.MaxValue, 1, int.MaxValue);
        TimeSpan? maxTime = options.Text("max-time-min") is not null
            ? TimeSpan.FromMinutes(options.Number("max-time-min", 60, 1, 100_000))
            : null;
        ExpandPriorityMode priorityMode = (options.Text("priority") ?? "doe").ToLowerInvariant() switch
        {
            "doe" => ExpandPriorityMode.Doe,
            "uncertainty" => ExpandPriorityMode.Uncertainty,
            string bad => throw new ArgumentException($"Unknown --priority '{bad}'; expected 'doe' or 'uncertainty'."),
        };
        int workers = options.Number("workers", DefaultWorkers, 1, 256);
        int saveEvery = options.Number("save-every", 10, 1, 100_000);
        int hashBits = options.Number("hash-bits", 19, 10, 26);
        bool fresh = options.Flag("fresh");

        string pendingPath = path + ".expand.pending";
        string cachePath = path + ".devcache.txt";
        HashSet<BookKey> pendingKeys = !fresh ? ReadBookKeys(pendingPath) : [];
        BookDeviationCache cache = !fresh ? BookDeviationCache.Load(cachePath) : new BookDeviationCache();

        OpeningBook before = OpeningBook.Load(path);
        OpeningBook book = OpeningBook.Load(path);
        var expander = new BookExpander(
            book, limits, omega, maxPly, maxPositions, maxIterations, maxTime, workers, hashBits, pendingKeys, cache, priorityMode);
        Console.WriteLine(
            $"Start: {book.PositionCount:N0} positions, target {maxPositions:N0}, omega {omega}, max-ply {maxPly}, priority {priorityMode.ToString().ToLowerInvariant()}, " +
            $"{LimitText(limits)}/step, {workers} workers ({pendingKeys.Count:N0} pending lazy deviations, {cache.Count:N0} cached). Ctrl+C stops and saves.");

        var clock = Stopwatch.StartNew();
        int leaves = 0, deviations = 0;
        bool completed = Cancellable(token => expander.Run(
            progress =>
            {
                if (progress.Kind == ExpandStepKind.Leaf) leaves++;
                else deviations++;
                string kindText = progress.Kind == ExpandStepKind.Leaf ? "leaf" : "dev ";
                string moveText = progress.Move?.ToString() ?? "--";
                Console.WriteLine(
                    $"[{progress.Positions,5:N0}/{progress.MaxPositions:N0}] {kindText} ply {progress.Ply,2} prio {progress.Priority,4} " +
                    $"{progress.Line} ({moveText}:{progress.Value} {progress.Origin}) ({progress.Elapsed.TotalSeconds:0.0} s)");
            },
            () =>
            {
                Program.WriteText(book, path);
                WriteBookKeys(pendingPath, expander.PendingDeviations);
                WriteCache(cachePath, cache);
            },
            saveEvery,
            token));

        BookMinimax.Run(book);
        Program.WriteText(book, path);
        WriteCache(cachePath, cache);

        if (completed && expander.PendingDeviations.Count == 0)
        {
            File.Delete(pendingPath);
        }
        else
        {
            WriteBookKeys(pendingPath, expander.PendingDeviations);
        }

        BookComparison comparison = BookComparison.Of(before, book);
        string reportPath = Path.ChangeExtension(path, ".expand.report.txt");
        using (var writer = new StreamWriter(reportPath))
        {
            comparison.Write(writer, $"Expanded {path} with {LimitText(limits)}/step, omega {omega}, max-ply {maxPly}, priority {priorityMode} ({DateTime.Now:yyyy-MM-dd HH:mm})");
        }

        Console.WriteLine(
            $"{(completed ? "Finished" : "Stopped")} after {Duration(clock.Elapsed)}: {book.PositionCount:N0} positions " +
            $"({leaves:N0} leaves, {deviations:N0} deviations), values changed: {comparison.ValuesChanged:N0}, " +
            $"first moves changed: {comparison.BestMoveChanges.Count:N0}; dev cache: {cache.Hits:N0} hits / {cache.Count:N0} entries. Report: {reportPath}.");
        Console.WriteLine("The values are backed up and sorted. Run build to update the binary book.");
        return completed ? 0 : 2;
    }

    public static int ExitRepair(Options options)
    {
        options.Allow("exits", "max-steps", "max-ply", "threshold", "time-s", "depth", "workers", "save-every", "hash-bits", "fresh");
        string path = options[0];
        string exitsPath = options.Text("exits") ?? throw new ArgumentException("Specify --exits <exits.txt>.");
        int maxSteps = options.Number("max-steps", 200, 1, 100_000);
        int maxPly = options.Number("max-ply", 28, 1, 60);
        int threshold = options.Number("threshold", 100, 0, 100_000);
        SearchLimits limits = options.Limits(SearchLimits.TimePerMove(TimeSpan.FromSeconds(60)));
        int workers = options.Number("workers", DefaultWorkers, 1, 256);
        int saveEvery = options.Number("save-every", 10, 1, 100_000);
        int hashBits = options.Number("hash-bits", 19, 10, 26);
        bool fresh = options.Flag("fresh");

        string cachePath = path + ".devcache.txt";
        BookDeviationCache cache = !fresh ? BookDeviationCache.Load(cachePath) : new BookDeviationCache();

        List<ObservedExit> exits;
        using (StreamReader reader = File.OpenText(exitsPath))
        {
            exits = BookExitAnalyzer.ReadExits(reader);
        }

        OpeningBook before = OpeningBook.Load(path);
        OpeningBook book = OpeningBook.Load(path);
        var repair = new BookExitRepair(book, exits, limits, maxSteps, maxPly, threshold, workers, hashBits, cache);
        Console.WriteLine(
            $"Start: {book.PositionCount:N0} positions, {repair.TargetCount:N0} observed exits (max-ply {maxPly}, threshold {threshold} cp), " +
            $"{LimitText(limits)}/step, {workers} workers ({cache.Count:N0} cached). Ctrl+C stops and saves.");

        var clock = Stopwatch.StartNew();
        ExitRepairResult summary = default!;
        bool completed = Cancellable(token => summary = repair.Run(
            progress =>
            {
                string posFlag = progress.AddedPosition ? "+pos" : "    ";
                string chgFlag = progress.ChoiceChanged ? " [BEST CHANGED]" : "";
                Console.WriteLine(
                    $"[{progress.Done,4:N0}/{progress.Total:N0}] ply {progress.Ply,2} {posFlag} +{progress.AddedMoves}m {progress.Line}{chgFlag} ({progress.Elapsed.TotalSeconds:0.0} s)");
            },
            () =>
            {
                Program.WriteText(book, path);
                WriteCache(cachePath, cache);
            },
            saveEvery,
            token));

        BookMinimax.Run(book);
        Program.WriteText(book, path);
        WriteCache(cachePath, cache);

        BookComparison comparison = BookComparison.Of(before, book);
        string reportPath = Path.ChangeExtension(path, ".exitrepair.report.txt");
        using (var writer = new StreamWriter(reportPath))
        {
            comparison.Write(writer, $"ExitRepair {path} from {exitsPath} ({LimitText(limits)}/step, {DateTime.Now:yyyy-MM-dd HH:mm})");
        }

        Console.WriteLine(
            $"{(completed ? "Finished" : "Stopped")} after {Duration(clock.Elapsed)}: {book.PositionCount:N0} positions " +
            $"(+{summary?.AddedPositions ?? 0:N0} positions, +{summary?.AddedMoves ?? 0:N0} moves, {summary?.ChoiceChanges ?? 0:N0} choice changes); " +
            $"values changed: {comparison.ValuesChanged:N0}, first moves changed: {comparison.BestMoveChanges.Count:N0}; " +
            $"dev cache: {cache.Hits:N0} hits / {cache.Count:N0} entries. Report: {reportPath}.");
        Console.WriteLine("The values are backed up and sorted. Run build to update the binary book.");
        return completed ? 0 : 2;
    }

    public static int Deviations(Options options)
    {
        options.Allow("time-s", "depth", "workers", "save-every", "hash-bits", "fresh");
        string path = options[0];
        SearchLimits limits = options.Limits(SearchLimits.TimePerMove(TimeSpan.FromSeconds(60)));
        int workers = options.Number("workers", DefaultWorkers, 1, 256);
        int saveEvery = options.Number("save-every", 10, 1, 100_000);
        int hashBits = options.Number("hash-bits", 19, 10, 26);
        bool fresh = options.Flag("fresh");

        string cachePath = path + ".devcache.txt";
        BookDeviationCache cache = !fresh ? BookDeviationCache.Load(cachePath) : new BookDeviationCache();

        OpeningBook book = OpeningBook.Load(path);
        BookStatistics before = BookAnalysis.Statistics(book);
        Console.WriteLine(
            $"Start: {before.Positions:N0} positions, {before.Deviations:N0}/{before.IncompletePositions:N0} deviations " +
            $"({before.MissingDeviations:N0} missing, {before.StaleDeviations:N0} stale, {before.BeatingDeviations:N0} beating), " +
            $"{LimitText(limits)}/probe, {workers} workers ({cache.Count:N0} cached). Ctrl+C stops and saves.");

        var filler = new BookDeviationFiller(book, limits, workers, hashBits, cache);
        var clock = Stopwatch.StartNew();
        DeviationFillResult? result = null;
        bool completed = Cancellable(token => result = filler.Run(
            p =>
            {
                string promo = p.Promoted ? " [PROMOTED]" : "";
                Console.WriteLine(
                    $"[p{p.Pass} {p.Done,5:N0}/{p.Total:N0}] ply {p.Ply,2} {p.Line} ~{p.Move}:{p.Value}{promo} ({p.Elapsed.TotalSeconds:0.0} s)");
            },
            () =>
            {
                Program.WriteText(book, path);
                WriteCache(cachePath, cache);
            },
            saveEvery,
            token));

        BookMinimax.Run(book);
        Program.WriteText(book, path);
        WriteCache(cachePath, cache);

        BookStatistics after = BookAnalysis.Statistics(book);
        Console.WriteLine(
            $"{(completed ? "Finished" : "Stopped")} after {Duration(clock.Elapsed)}: " +
            $"{after.Positions:N0} positions, {after.Moves:N0} moves, {after.Deviations:N0}/{after.IncompletePositions:N0} deviations " +
            $"({after.MissingDeviations:N0} missing, {after.StaleDeviations:N0} stale, {after.BeatingDeviations:N0} beating); " +
            $"searched {result?.Searched ?? 0:N0}, promoted {result?.Promoted ?? 0:N0}, linked {result?.LinkedKnown ?? 0:N0}, " +
            $"dev cache {cache.Hits:N0} hits / {cache.Count:N0} entries.");
        Console.WriteLine("Run build to update the binary book.");
        return completed ? 0 : 2;
    }

    public static int Learn(Options options)
    {
        options.Allow("games", "time-s", "depth", "budget-min", "max-ply", "max-after-exit", "doe-steps", "omega", "threshold", "workers", "save-every", "hash-bits");
        string path = options[0];
        string gamesPath = options.Text("games") ?? throw new ArgumentException("Specify --games <ggf|txt|dir>.");
        SearchLimits limits = options.Limits(SearchLimits.TimePerMove(TimeSpan.FromSeconds(60)));
        TimeSpan? budget = options.Text("budget-min") is { } budgetText
            ? double.TryParse(budgetText, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out double mins) && mins > 0
                ? TimeSpan.FromMinutes(mins)
                : throw new ArgumentException("--budget-min must be a positive number of minutes.")
            : null;
        int maxPly = options.Number("max-ply", BookLearningOptions.Default.MaxGamePly, 1, 60);
        int? maxAfterExit = options.Text("max-after-exit") is { } afterText
            ? afterText.Equals("unlimited", StringComparison.OrdinalIgnoreCase)
                ? null
                : options.Number("max-after-exit", 10, 1, 60)
            : BookLearningOptions.Default.MaxPliesAfterBookExit;
        int doeSteps = options.Number("doe-steps", BookLearningOptions.Default.MaxDoeExpansions, 0, 10_000);
        int omega = options.Number("omega", BookLearningOptions.Default.Omega, 0, 100_000);
        int threshold = options.Number("threshold", BookLearningOptions.Default.DoeThreshold, 0, 100_000);
        int workers = options.Number("workers", DefaultWorkers, 1, 256);
        int saveEvery = options.Number("save-every", 1, 1, 100_000);
        int hashBits = options.Number("hash-bits", 19, 10, 26);

        (List<LearnedGame> games, int skipped) = BookGameReader.ReadPath(gamesPath);
        OpeningBook book = OpeningBook.Load(path);
        int posBefore = book.PositionCount;
        int movesBefore = book.NodeCount;
        int devsBefore = book.DeviationCount;

        var learningOptions = new BookLearningOptions(
            MaxGamePly: maxPly,
            MaxPliesAfterBookExit: maxAfterExit,
            Omega: omega,
            DoeThreshold: threshold,
            MaxDoeExpansions: doeSteps,
            Budget: budget);

        Console.WriteLine(
            $"Loaded {games.Count:N0} standard games ({skipped:N0} skipped) from {gamesPath}. " +
            $"Book: {posBefore:N0} positions, {movesBefore:N0} moves, {devsBefore:N0} deviations. " +
            $"{LimitText(limits)}/pos, {workers} workers, max-ply {maxPly}, after-exit {(maxAfterExit?.ToString() ?? "unlimited")}.");

        var clock = Stopwatch.StartNew();
        int learnedGames = 0;
        int totalSearches = 0;

        bool completed = Cancellable(token =>
        {
            var dummyEngine = new SearchEngine(hashBits);
            for (int i = 0; i < games.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                LearnedGame game = games[i];
                var learner = new BookLearner(book, dummyEngine, limits, new Random(0), learningOptions);
                int beforeNodes = book.NodeCount;
                learner.AddGame(game.Moves, game.Result);
                int initialSearches = learner.CountSearches();
                if (book.NodeCount == beforeNodes && initialSearches == 0)
                {
                    Console.WriteLine($"[{i + 1,4:N0}/{games.Count:N0}] {game.Source}: no new positions or searches.");
                    continue;
                }

                long gameStart = Stopwatch.GetTimestamp();
                learner.EvaluatePositionsInParallel(workers, hashBits, budget: budget, cancellationToken: token);
                learner.Minimax();
                learnedGames++;
                totalSearches += learner.PositionsEvaluated;
                Console.WriteLine(
                    $"[{i + 1,4:N0}/{games.Count:N0}] {game.Source}: +{book.NodeCount - beforeNodes} moves, " +
                    $"{learner.PositionsEvaluated:N0} searches ({Stopwatch.GetElapsedTime(gameStart).TotalSeconds:0.0} s), " +
                    $"book now {book.PositionCount:N0} pos / {book.NodeCount:N0} moves / {book.DeviationCount:N0} devs.");

                if (learnedGames % saveEvery == 0)
                {
                    Program.WriteText(book, path);
                }
            }
        });

        if (completed)
        {
            BookMinimax.Run(book);
        }
        else
        {
            new BookLearner(book, new SearchEngine(10), limits, new Random(0), learningOptions).MinimaxAfterStop();
        }

        Program.WriteText(book, path);
        Console.WriteLine(
            $"{(completed ? "Finished" : "Stopped")} after {Duration(clock.Elapsed)}: learned {learnedGames:N0}/{games.Count:N0} games " +
            $"({totalSearches:N0} searches); book {posBefore:N0} -> {book.PositionCount:N0} positions, " +
            $"{movesBefore:N0} -> {book.NodeCount:N0} moves, {devsBefore:N0} -> {book.DeviationCount:N0} deviations.");
        Console.WriteLine("Run build to update the binary book.");
        return completed ? 0 : 2;
    }

    private static HashSet<BookKey> ReadBookKeys(string path)
    {
        var keys = new HashSet<BookKey>();
        if (!File.Exists(path))
        {
            return keys;
        }

        foreach (string line in File.ReadLines(path))
        {
            string[] parts = line.Split(':');
            if (parts.Length == 3
                && ulong.TryParse(parts[0], System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out ulong b)
                && ulong.TryParse(parts[1], System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out ulong w)
                && Enum.TryParse(parts[2], out Player p))
            {
                keys.Add(new BookKey(b, w, p));
            }
        }

        return keys;
    }

    private static void WriteBookKeys(string path, IReadOnlyCollection<BookKey> keys)
    {
        if (keys.Count == 0)
        {
            File.Delete(path);
            return;
        }

        Program.WriteAtomically(path, stream =>
        {
            using var writer = new StreamWriter(stream);
            foreach (BookKey key in keys)
            {
                writer.WriteLine($"{key.Black:x16}:{key.White:x16}:{key.ToMove}");
            }
        });
    }

    private static void WriteCache(string path, BookDeviationCache cache)
    {
        if (cache.Count == 0)
        {
            return;
        }

        Program.WriteAtomically(path, stream =>
        {
            using var writer = new StreamWriter(stream);
            cache.Write(writer);
        });
    }

    public static int Match(Options options)
    {
        options.Allow("starts", "starts-ply", "max-starts", "log-games", "time-s", "depth", "workers", "threads", "hash-bits");
        OpeningBook bookA = OpeningBook.Load(options[0]);
        OpeningBook bookB = OpeningBook.Load(options[1]);
        // --threads: each engine's search threads (both books play with the same engine).
        int threads = options.Number("threads", 1, 1, SearchLimits.MaxThreads);
        SearchLimits limits = options.Limits(SearchLimits.FixedDepth(10)) with { Threads = threads };
        int workers = options.Number("workers", DefaultWorkers, 1, 256);
        int hashBits = options.Number("hash-bits", 19, 10, 26);
        string? logGamesPath = options.Text("log-games");

        List<string> starts = (options.Text("starts"), options.Text("starts-ply")) switch
        {
            (string file, null) => ReadStarts(file),
            (null, string) => BookMatch.StartsAtPly(bookB, options.Number("starts-ply", 1, 1, 60)),
            _ => throw new ArgumentException("Give either --starts <report.txt> or --starts-ply <ply>."),
        };
        starts = starts.Take(options.Number("max-starts", starts.Count, 1, int.MaxValue)).ToList();

        Console.WriteLine($"A: {options[0]}");
        Console.WriteLine($"B: {options[1]}");
        Console.WriteLine(
            $"{starts.Count:N0} start positions, 2 games each; {LimitText(limits)} per move, {workers} workers, " +
            $"{threads} thread{(threads == 1 ? "" : "s")} per engine.");

        var pairs = new List<MatchPair>();
        var clock = Stopwatch.StartNew();
        bool completed = Cancellable(token => new BookMatch(bookA, bookB, limits, workers, hashBits).Play(
            starts,
            pair =>
            {
                pairs.Add(pair);
                MatchSummary sofar = MatchSummary.Of(pairs);
                Console.WriteLine(
                    $"[{pairs.Count,5:N0}/{starts.Count:N0}] {pair.Start} B {pair.PointsB:0.0} " +
                    $"(discs for B: {pair.AFirst.DiscsB:+0;-0;0} and {pair.BFirst.DiscsB:+0;-0;0}), " +
                    $"B so far {sofar.Score:P1}");
            },
            token));

        MatchSummary summary = MatchSummary.Of(pairs);
        Console.WriteLine();
        Console.WriteLine(
            $"{(completed ? "Finished" : "Stopped")} after {Duration(clock.Elapsed)}: {summary.Pairs:N0} pairs. " +
            $"Book B scored {summary.PointsB:0.#} of {2 * summary.Pairs:N0} ({summary.Score:P1}, 95 % interval " +
            $"{summary.Low:P1} to {summary.High:P1}), {summary.AverageDiscsB:+0.0;-0.0;0.0} discs per game.");
        if (pairs.Count > 0)
        {
            double games = 2.0 * pairs.Count;
            double avgBookA = pairs.Sum(p => p.AFirst.BookMovesA + p.BFirst.BookMovesA) / games;
            double avgBookB = pairs.Sum(p => p.AFirst.BookMovesB + p.BFirst.BookMovesB) / games;
            double timeA = pairs.Sum(p => (p.AFirst.ElapsedA + p.BFirst.ElapsedA).TotalSeconds) / games;
            double timeB = pairs.Sum(p => (p.AFirst.ElapsedB + p.BFirst.ElapsedB).TotalSeconds) / games;
            Console.WriteLine(
                $"Book moves/game: A {avgBookA:0.00}, B {avgBookB:0.00} ({avgBookB - avgBookA:+0.00;-0.00;0.00}); " +
                $"search time/game: A {timeA:0.00} s, B {timeB:0.00} s (saved {timeA - timeB:+0.00;-0.00;0.00} s/game).");
        }

        if (logGamesPath is not null && pairs.Count > 0)
        {
            Program.WriteAtomically(logGamesPath, stream =>
            {
                using var writer = new StreamWriter(stream);
                foreach (MatchPair pair in pairs)
                {
                    WriteLoggedGame(writer, pair.Start, pair.AFirst);
                    WriteLoggedGame(writer, pair.Start, pair.BFirst);
                }
            });
            Console.WriteLine($"Wrote {2 * pairs.Count:N0} games to {logGamesPath}.");
        }

        Console.WriteLine(summary.Low > 0.5 ? "Book B is stronger."
            : summary.High < 0.5 ? "Book A is stronger."
            : "No significant difference.");

        List<MatchPair> lost = pairs.Where(pair => pair.PointsB < 1).ToList();
        if (lost.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine($"Pairs where book B lost points ({lost.Count:N0}):");
            foreach (MatchPair pair in lost)
            {
                Console.WriteLine($"  {pair.Start} B {pair.PointsB:0.0}");
            }
        }

        return completed ? 0 : 2;
    }

    // Returns false if Ctrl+C stopped the work.
    private static bool Cancellable(Action<CancellationToken> work)
    {
        using var cancel = new CancellationTokenSource();
        ConsoleCancelEventHandler handler = (_, e) =>
        {
            e.Cancel = true;
            Console.WriteLine("Stopping...");
            cancel.Cancel();
        };

        Console.CancelKeyPress += handler;
        try
        {
            work(cancel.Token);
            return true;
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            return false;
        }
        finally
        {
            Console.CancelKeyPress -= handler;
        }
    }

    private static void WriteLoggedGame(TextWriter writer, string start, MatchGame game)
    {
        string tail = string.Concat(game.Moves.Select(BookTextFormat.MoveText));
        int discsBlack = game.ColourB == Player.Black ? game.DiscsB : -game.DiscsB;
        writer.WriteLine($"{start}{tail} {discsBlack}");
    }

    private static List<string> ReadStarts(string path)
    {
        using StreamReader reader = File.OpenText(path);
        return BookMatch.ReadStarts(reader);
    }

    private static string LimitText(SearchLimits limits) => limits.Mode switch
    {
        TimeControlMode.FixedDepth => $"depth {limits.Depth}",
        _ => $"{limits.Time.TotalSeconds:0.##} s",
    };

    private static string Duration(TimeSpan time) =>
        time.TotalHours >= 1 ? $"{(int)time.TotalHours}h {time.Minutes:00}m" : $"{time.Minutes}m {time.Seconds:00}s";
}
