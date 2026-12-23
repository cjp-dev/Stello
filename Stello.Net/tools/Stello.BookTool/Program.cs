using System.Globalization;
using System.Text;
using Stello.Engine;

namespace Stello.BookTool;

/// <summary>Command line tool for the opening book (docs chapter 12).</summary>
internal static class Program
{
    private const string Usage = """
        Usage: Stello.BookTool <command> [arguments]

          import <OPENING> <book.txt>      Convert the C++ book file to the text book.
          format <book.txt>                Rewrite the text book in its normal form (after editing it by hand).
          build <book.txt> <book.bin>      Build the binary book used by the apps from the text book.
          verify <book.txt> [<book.bin>]   Check the text book, and that the binary book holds the same book.
          stats <book>                     Statistics for a book file (text, binary or C++).
          trim <book.txt> [--hero-loss 100] [--opp-loss <N|unlimited>] [--max-ply 30] [--dry-run]
                                           Prune unreachable branches and over-deep tails from the book.
          repair <book.txt> [--dry-run]    Downgrade solved leaf entries whose recorded depth is shallower than the child position's empty count.
          recalc <book.txt> [--time-s 60 | --depth N] [--workers N] [--save-every 10] [--hash-bits 19]
                                           Search the leaves again; writes <book>.report.txt.
          calclib <book.txt> [--time-s 60 | --depth N] [--threshold 100] [--max-ply 30] [--max-adds 3] [--workers N] [--save-every 10] [--hash-bits 19] [--fresh]
                                           Search unbooked legal moves (`onlyMoves`) and add moves within threshold.
          expand <book.txt> [--time-s 60 | --depth N] [--omega 50] [--max-ply 28] [--max-positions 6000] [--iterations N] [--max-time-min M] [--priority doe|uncertainty] [--workers N] [--save-every 10] [--hash-bits 19] [--fresh]
                                           Expand promising leaves with Lincke Drop-Out Expansion (DOE) or uncertainty priority.
          fill <book.txt> [--verify-beats] [--bridges] [--max-ply 28] [--max-bridges 500] [--time-s 60 | --depth N] [--workers N] [--hash-bits 19] [--fresh] [--dry-run]
                                           Link unlisted moves whose child positions already exist in the book, and optionally evaluate 1-missing-position bridges offline.
          deviations <book.txt> [--time-s 60 | --depth N] [--workers N] [--save-every 10] [--hash-bits 19] [--fresh]
                                           Populate missing/stale deviations and resolve beating deviations without adding positions.
          learn <book.txt> --games <ggf|txt|dir> [--time-s 60 | --depth N] [--budget-min M] [--max-ply 36] [--max-after-exit 10] [--doe-steps 8] [--omega 50] [--threshold 100] [--workers N] [--save-every 1] [--hash-bits 19]
                                           Learn archived standard games into the book using the deviation-aware learner.
          make-panel <ply> --out <panel.txt> [--max-starts N] [--seed 1] [--split-dev <dev.txt>] [--split-eval <eval.txt>]
                                           Enumerate symmetry-deduplicated shallow openings independent of any book.
          exits <book.txt> --games <games.txt> [--out <exits.txt>] [--top 30]
                                           Aggregate first off-book exits and re-entries by canonical position.
          exit-repair <book.txt> --exits <exits.txt> [--max-steps 200] [--max-ply 28] [--threshold 100] [--time-s 60 | --depth N] [--workers N] [--save-every 10] [--hash-bits 19] [--fresh]
                                           Expand and verify frequently reached off-book exits.
          compare <old book> <new book> [--out <report.txt>]
                                           Report the values and first moves that changed.
          match <book A> <book B> (--starts <report.txt> | --starts-ply N) [--max-starts N] [--log-games <games.txt>]
                [--depth 10 | --time-s S] [--workers N] [--threads 1] [--hash-bits 19]
                                           Play the books against each other, two games per start position.
                                           --threads: each engine's search threads (1-256); keep workers × threads
                                           within the cores.

        Ctrl+C stops recalc and match cleanly. --workers is the number of physical cores by default.
        """;

    public static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        if (args.Length == 0)
        {
            return Fail(Usage);
        }

        try
        {
            string[] flags = args[0] switch
            {
                "trim" or "repair" => ["dry-run"],
                "fill" => ["dry-run", "verify-beats", "bridges", "fresh"],
                "calclib" or "expand" or "exit-repair" or "deviations" => ["fresh"],
                _ => [],
            };
            Options options = Options.Parse(args[1..], flags);
            if (args[0] is not ("trim" or "repair" or "fill" or "deviations" or "learn" or "make-panel" or "exits" or "exit-repair" or "recalc" or "calclib" or "expand" or "compare" or "match"))
            {
                options.Allow();
            }

            return (args[0], options.Positional.Count) switch
            {
                ("import", 2) => Import(options[0], options[1]),
                ("format", 1) => Import(options[0], options[0]),
                ("build", 2) => Build(options[0], options[1]),
                ("verify", 1) => Verify(options[0], null),
                ("verify", 2) => Verify(options[0], options[1]),
                ("stats", 1) => Stats(options[0]),
                ("trim", 1) => Trim(options),
                ("repair", 1) => Repair(options),
                ("fill", 1) => Fill(options),
                ("deviations", 1) => SearchCommands.Deviations(options),
                ("learn", 1) => SearchCommands.Learn(options),
                ("make-panel", 1) => MakePanel(options),
                ("exits", 1) => Exits(options),
                ("exit-repair", 1) => SearchCommands.ExitRepair(options),
                ("recalc", 1) => SearchCommands.Recalc(options),
                ("calclib", 1) => SearchCommands.Calclib(options),
                ("expand", 1) => SearchCommands.Expand(options),
                ("compare", 2) => Compare(options),
                ("match", 2) => SearchCommands.Match(options),
                _ => Fail(Usage),
            };
        }
        catch (ArgumentException exception)
        {
            return Fail(exception.Message);
        }
        catch (Exception exception) when (exception is InvalidDataException or FormatException or IOException or UnauthorizedAccessException)
        {
            return Fail(exception.Message);
        }
    }

    /// <summary>Writes the text book (to a temporary file first).</summary>
    public static void WriteText(OpeningBook book, string path) =>
        WriteAtomically(path, stream =>
        {
            using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            BookTextFormat.Write(book, writer);
        });

    private static int Import(string sourcePath, string textPath)
    {
        OpeningBook book = OpeningBook.Load(sourcePath);
        WriteText(book, textPath);
        Console.WriteLine($"Wrote {book.PositionCount:N0} positions and {book.NodeCount:N0} moves to {textPath}.");
        return 0;
    }

    private static int Compare(Options options)
    {
        options.Allow("out");
        BookComparison comparison = BookComparison.Of(OpeningBook.Load(options[0]), OpeningBook.Load(options[1]));
        string title = $"Comparison of {options[0]} (old) and {options[1]} (new)";
        if (options.Text("out") is { } path)
        {
            using var writer = new StreamWriter(path);
            comparison.Write(writer, title);
            Console.WriteLine($"Wrote {path}.");
        }
        else
        {
            comparison.Write(Console.Out, title);
        }

        return 0;
    }

    private static int Build(string textPath, string binaryPath)
    {
        OpeningBook book = OpeningBook.Load(textPath);
        WriteAtomically(binaryPath, book.Save);
        Console.WriteLine($"Built {binaryPath} ({new FileInfo(binaryPath).Length:N0} bytes, {book.PositionCount:N0} positions, {book.NodeCount:N0} moves).");
        return 0;
    }

    private static int Verify(string textPath, string? binaryPath)
    {
        string text = File.ReadAllText(textPath).Replace("\r\n", "\n", StringComparison.Ordinal);
        OpeningBook book = BookTextFormat.Read(new StringReader(text));
        string normal = ToText(book);
        int errors = 0;
        int warnings = 0;

        Console.WriteLine($"{textPath}: {book.PositionCount:N0} positions, {book.NodeCount:N0} moves, every move legal and every position reached from d3.");
        if (text != normal)
        {
            Console.WriteLine("Warning: the file is not in the normal form (header, order of the lines, or the line that keys a position); run format.");
            warnings++;
        }

        BookConsistency consistency = BookAnalysis.Consistency(book);
        if (consistency.NotBackedUp.Count > 0)
        {
            warnings++;
            Report("Warning: moves whose value is not backed up from the position after them", consistency.NotBackedUp);
        }

        if (consistency.NotSorted.Count > 0)
        {
            warnings++;
            Report("Warning: positions whose moves are not sorted best first", consistency.NotSorted);
        }

        IReadOnlyList<string> unsupportedProofs = BookAnalysis.UnsupportedProofs(book);
        if (unsupportedProofs.Count > 0)
        {
            warnings++;
            Report("Warning: solved leaf entries with unsupported inherited depth", unsupportedProofs);
        }

        IReadOnlyList<string> staleDeviations = BookAnalysis.StaleDeviations(book);
        if (staleDeviations.Count > 0)
        {
            warnings++;
            Report("Warning: stale or invalid deviations", staleDeviations);
        }

        IReadOnlyList<string> beatingDeviations = BookAnalysis.BeatingDeviations(book);
        if (beatingDeviations.Count > 0)
        {
            warnings++;
            Report("Warning: deviations beating the best book move", beatingDeviations);
        }

        List<BookFillLink> unlinked = BookFiller.FindUnlinkedKnownChildren(book);
        if (unlinked.Count > 0)
        {
            warnings++;
            Report(
                "Warning: unlinked moves whose child positions already exist in the book",
                unlinked.Select(l => $"{l.Line} {BookTextFormat.MoveText(l.Move)}").ToList());
        }

        BookStatistics stats = BookAnalysis.Statistics(book);
        Console.WriteLine(
            $"Deviations: {stats.Deviations:N0} / {stats.IncompletePositions:N0} incomplete positions ({stats.MissingDeviations:N0} missing).");

        if (binaryPath is not null)
        {
            if (ToText(OpeningBook.Load(binaryPath)) == normal)
            {
                Console.WriteLine($"{binaryPath} holds the same book.");
            }
            else
            {
                Console.WriteLine($"Error: {binaryPath} does not hold the same book; run build again.");
                errors++;
            }
        }

        return errors == 0 && warnings == 0 ? 0 : 1;
    }

    private static int Stats(string path)
    {
        OpeningBook book = OpeningBook.Load(path);
        BookStatistics stats = BookAnalysis.Statistics(book);

        Console.WriteLine($"Positions:            {stats.Positions:N0}");
        Console.WriteLine($"Moves:                {stats.Moves:N0}");
        Console.WriteLine($"Leaf moves:           {stats.LeafMoves:N0}");
        Console.WriteLine($"Passes:               {stats.PassMoves:N0}");
        Console.WriteLine($"Longest line:         {stats.LongestLine} plies");
        Console.WriteLine($"Incomplete positions: {stats.IncompletePositions:N0}");
        Console.WriteLine($"Deviations:           {stats.Deviations:N0} (missing {stats.MissingDeviations:N0}, stale {stats.StaleDeviations:N0}, beating {stats.BeatingDeviations:N0})");
        Console.WriteLine($"Preferred-leaf exits: {stats.PreferredLeafExits:N0}");
        Console.WriteLine($"Unlinked known links: {stats.UnlinkedKnownChildren:N0}");
        Console.WriteLine($"Direct proofs:        Exact {stats.DirectExact:N0}, WinLossDraw {stats.DirectWinLossDraw:N0}");
        Console.WriteLine($"Unsupported proofs:   {stats.UnsupportedProofs:N0}");
        Console.WriteLine($"Replies to d3:        {string.Join(", ", stats.RootMoves.Select(m => $"{m.Move} ({m.Value}, {m.Origin})"))}");

        Console.WriteLine();
        Console.WriteLine("Origin of the values:");
        foreach ((BookOrigin origin, int count) in stats.Origins)
        {
            Console.WriteLine($"  {origin,-12} {count,8:N0}");
        }

        Console.WriteLine();
        Console.WriteLine("Search limit of the searched values:");
        foreach ((string limit, int count) in stats.Limits)
        {
            Console.WriteLine($"  {(limit == "-" ? "unknown" : limit),-12} {count,8:N0}");
        }

        Console.WriteLine();
        Console.WriteLine("Ply  Positions  Leaf moves   (d3 is ply 1; a position counts at its shortest line)");
        foreach ((int ply, int positions, int leaves) in stats.PerPly)
        {
            Console.WriteLine($"{ply,3}  {positions,9:N0}  {leaves,10:N0}");
        }

        return 0;
    }

    private static int Trim(Options options)
    {
        options.Allow("hero-loss", "opp-loss", "max-ply", "dry-run");
        string path = options[0];
        int heroLoss = options.Number("hero-loss", 100, 0, 100_000);
        int? oppLoss = ParseOppLoss(options.Text("opp-loss"));
        int maxPly = options.Number("max-ply", 30, 1, 60);
        bool dryRun = options.Flag("dry-run");

        OpeningBook book = OpeningBook.Load(path);
        BookTrimResult result = BookTrimmer.Trim(book, heroLoss, oppLoss, maxPly);
        BookStatistics stats = BookAnalysis.Statistics(result.Book);

        string oppText = oppLoss is { } opp ? opp.ToString(CultureInfo.InvariantCulture) : "unlimited";
        Console.WriteLine(
            $"{(dryRun ? "Dry run" : "Trimmed")} {path} (hero-loss={heroLoss}, opp-loss={oppText}, max-ply={maxPly}):");
        Console.WriteLine(
            $"  Positions:     {result.PositionsBefore:N0} -> {result.PositionsAfter:N0}");
        Console.WriteLine(
            $"  Moves:         {result.MovesBefore:N0} -> {result.MovesAfter:N0}");
        Console.WriteLine(
            $"  Leaf moves:    {result.LeavesBefore:N0} -> {result.LeavesAfter:N0}");
        Console.WriteLine(
            $"  Severed edges: {result.SeveredEdges:N0}");
        Console.WriteLine(
            $"  Longest line:  {stats.LongestLine} plies");
        Console.WriteLine(
            $"  Replies to d3: {string.Join(", ", stats.RootMoves.Select(m => $"{m.Move} ({m.Value}, {m.Origin})"))}");

        if (!dryRun)
        {
            WriteText(result.Book, path);
            Console.WriteLine($"Wrote {path}. Run build to update the binary book.");
        }

        return 0;
    }

    private static int Repair(Options options)
    {
        options.Allow("dry-run");
        string path = options[0];
        bool dryRun = options.Flag("dry-run");

        OpeningBook book = OpeningBook.Load(path);
        BookRepairResult result = BookTrimmer.RepairUnsupportedProofs(book);
        Console.WriteLine(
            $"{(dryRun ? "Dry run repair" : "Repaired")} {result.Repaired:N0} unsupported proof entries " +
            $"({result.RepairedExact:N0} Exact, {result.RepairedWinLossDraw:N0} WinLossDraw).");

        if (!dryRun && result.Repaired > 0)
        {
            WriteText(book, path);
            Console.WriteLine($"Wrote {path}. Run build to update the binary book.");
        }

        return 0;
    }

    private static int Fill(Options options)
    {
        options.Allow("verify-beats", "bridges", "max-ply", "max-bridges", "workers", "time-s", "depth", "hash-bits", "fresh", "dry-run");
        string path = options[0];
        bool dryRun = options.Flag("dry-run");
        bool verifyBeats = options.Flag("verify-beats");
        bool bridges = options.Flag("bridges");
        bool fresh = options.Flag("fresh");
        int maxPly = options.Number("max-ply", 28, 1, 60);
        int maxBridges = options.Number("max-bridges", 500, 1, 100_000);
        int workers = options.Number("workers", Math.Max(1, Environment.ProcessorCount / 2), 1, 256);
        int hashBits = options.Number("hash-bits", SearchLimits.DefaultHashBits, 10, 26);
        SearchLimits? limits = (verifyBeats || bridges) ? options.Limits(SearchLimits.TimePerMove(TimeSpan.FromSeconds(60))) : null;

        string cachePath = path + ".devcache.txt";
        BookDeviationCache cache = !fresh ? BookDeviationCache.Load(cachePath) : new BookDeviationCache();

        OpeningBook book = OpeningBook.Load(path);
        BookFillResult result = BookFiller.Fill(book, limits, hashBits, dryRun, cache);
        Console.WriteLine(
            $"{(dryRun ? "Dry run fill" : "Filled")} {path}: {result.Links.Count:N0} unlinked known children " +
            $"({result.BeatBest:N0} beat current best).");
        bool modified = false;
        if (!dryRun)
        {
            Console.WriteLine(
                $"  Linked: {result.Linked:N0}, verified promoted: {result.VerifiedPromoted:N0}, verified rejected: {result.VerifiedRejected:N0}.");
            modified |= result.Linked > 0;
        }
        else if (result.BeatBest > 0)
        {
            foreach (BookFillLink link in result.Links.Where(l => l.BeatsBest).Take(10))
            {
                Console.WriteLine($"  Beat candidate: {link.Line} {link.Move} ({link.BackedUpValue} > {link.PreviousBestValue})");
            }
        }

        if (bridges)
        {
            BookBridgeFillResult bridgeResult = BookFiller.FillBridges(
                book, limits!, maxPly, maxBridges, workers, hashBits, dryRun, cache);
            BookBridgeStats diag = bridgeResult.Diagnostics;
            Console.WriteLine($"Offline 1-missing-position bridges (max-ply={maxPly}):");
            Console.WriteLine($"  Off-book moves:       {diag.TotalOffBookMoves:N0} (ply 1-8 unbooked: {diag.Ply1To8OffBookMoves:N0})");
            Console.WriteLine($"  Total bridges:        {diag.TotalBridges:N0} (ply 1-8 unbooked: {diag.Ply1To8Bridges:N0})");
            Console.WriteLine($"  Preferred-leaf exits: {diag.PreferredLeafExits:N0} (with bridge: {diag.PreferredLeafBridges:N0})");
            Console.WriteLine($"  Promising bridges:    {diag.PromisingBridges:N0} (known replies do not refute parent best)");
            if (!dryRun)
            {
                Console.WriteLine(
                    $"  Evaluated: {bridgeResult.Evaluated:N0}, verified added: {bridgeResult.VerifiedAdded:N0}, verified rejected: {bridgeResult.VerifiedRejected:N0}.");
                modified |= bridgeResult.VerifiedAdded > 0;
            }
            else if (diag.PromisingBridges > 0)
            {
                foreach (BookBridgeCandidate cand in diag.Candidates.Where(c => c.CanImproveParent).Take(10))
                {
                    Console.WriteLine(
                        $"  Promising bridge: {cand.ParentLine} {cand.Move1} (ply {cand.BridgePly}, upper {cand.ParentUpperBound} > best {cand.ParentBestValue}, {cand.KnownBookReplies} book replies)");
                }
            }
        }

        if (!dryRun && modified)
        {
            WriteText(book, path);
            if (cache.Count > 0)
            {
                WriteAtomically(cachePath, stream =>
                {
                    using var writer = new StreamWriter(stream);
                    cache.Write(writer);
                });
            }

            Console.WriteLine($"Wrote {path}. Run build to update the binary book.");
        }

        return 0;
    }

    private static int MakePanel(Options options)
    {
        options.Allow("out", "max-starts", "seed", "split-dev", "split-eval");
        if (!int.TryParse(options[0], NumberStyles.None, CultureInfo.InvariantCulture, out int ply)
            || ply < 1
            || ply > BookPanel.MaxSupportedPly)
        {
            throw new ArgumentException($"ply must be between 1 and {BookPanel.MaxSupportedPly}.");
        }

        string outPath = options.Text("out") ?? throw new ArgumentException("Specify --out <panel.txt>.");
        int? maxStarts = options.Text("max-starts") is not null
            ? options.Number("max-starts", 1, 1, int.MaxValue)
            : null;
        int seed = options.Number("seed", 1, 0, int.MaxValue);

        List<string> lines = BookPanel.Generate(ply, maxStarts, seed);
        WritePanelFile(outPath, $"# Stello canonical ply-{ply} panel ({lines.Count} positions, seed={seed})", lines);
        Console.WriteLine($"Wrote {lines.Count:N0} canonical ply-{ply} starts to {outPath}.");

        string? splitDev = options.Text("split-dev");
        string? splitEval = options.Text("split-eval");
        if (splitDev is not null || splitEval is not null)
        {
            (List<string> dev, List<string> eval) = BookPanel.SplitByFamily(lines);
            if (splitDev is not null)
            {
                WritePanelFile(splitDev, $"# Stello ply-{ply} dev split ({dev.Count} positions)", dev);
            }

            if (splitEval is not null)
            {
                WritePanelFile(splitEval, $"# Stello ply-{ply} eval split ({eval.Count} positions)", eval);
            }

            Console.WriteLine($"Family-disjoint split: dev {dev.Count:N0}, eval {eval.Count:N0}.");
        }

        return 0;
    }

    private static int Exits(Options options)
    {
        options.Allow("games", "out", "top");
        OpeningBook book = OpeningBook.Load(options[0]);
        string gamesPath = options.Text("games") ?? throw new ArgumentException("Specify --games <games.txt>.");
        int top = options.Number("top", 30, 1, 100_000);

        List<(string MoveLine, int DiscsBlack)> games = BookExitAnalyzer.ReadGames(gamesPath);
        List<ObservedExit> exits = BookExitAnalyzer.Analyze(book, games);

        if (options.Text("out") is { } outPath)
        {
            WriteAtomically(outPath, stream =>
            {
                using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                BookExitAnalyzer.WriteExits(writer, exits);
            });
            Console.WriteLine($"Wrote {exits.Count:N0} canonical exits from {games.Count:N0} games to {outPath}.");
        }

        Console.WriteLine($"Top {Math.Min(top, exits.Count):N0} observed exits from {games.Count:N0} games ({exits.Count:N0} unique):");
        foreach (ObservedExit exit in exits.Take(top))
        {
            string kind = exit.IsLeafExit ? "leaf" : "dev ";
            Console.WriteLine(
                $"  {exit.Count,4:N0}x (re {exit.Reentries,3:N0}) [{kind}] ply {exit.Ply,2} avg {exit.AvgDiscsForMover,+6:0.00}  {exit.Line}");
        }

        return 0;
    }

    private static void WritePanelFile(string path, string header, IReadOnlyList<string> lines) =>
        WriteAtomically(path, stream =>
        {
            using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            writer.WriteLine(header);
            foreach (string line in lines)
            {
                writer.WriteLine(line);
            }
        });

    private static int? ParseOppLoss(string? text)
    {
        if (text is null || text.Equals("unlimited", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value <= 100_000
            ? value
            : throw new ArgumentException("--opp-loss must be a whole number from 0 to 100000, or 'unlimited'.");
    }

    private static string ToText(OpeningBook book)
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        BookTextFormat.Write(book, writer);
        return writer.ToString();
    }

    private static void Report(string title, IReadOnlyList<string> items)
    {
        if (items.Count == 0)
        {
            return;
        }

        Console.WriteLine($"{title}: {items.Count:N0}, e.g.");
        foreach (string item in items.Take(10))
        {
            Console.WriteLine($"  {item}");
        }
    }

    // A temporary file first, so a failed write never leaves a half-written book.
    public static void WriteAtomically(string path, Action<Stream> write)
    {
        string temporary = path + ".tmp";
        using (FileStream stream = File.Create(temporary))
        {
            write(stream);
        }

        // A virus scanner or indexer can hold the file for a moment just after it was written.
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temporary, path, overwrite: true);
                return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException && attempt < 20)
            {
                Thread.Sleep(100);
            }
        }
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        return 1;
    }
}
