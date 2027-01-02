using System.Globalization;
using Stello.BookTool;

namespace Stello.Benchmark;

/// <summary>Command line tool that measures the engine: matches between engines and speed benchmarks (docs chapter 17).</summary>
internal static class Program
{
    private const string Usage = """
        Usage: Stello.Benchmark <command> [options]

          match --a <side> --b <side> [--starts <file>] [--max-starts N] [--workers N] [--name <name>] [--resume] [--trace <file.csv>]
                                    Play side A against side B, two games per start position with the colours swapped.
                                    Append each finished game to match_<name>.games.jsonl; --resume continues a compatible match.
                                    --trace writes a line per move: clock left, time used, depth, solved or not.
                                    A side is a list such as "time-ms=100", "depth=8", "game-s=60,hash-bits=20,name=new"
                                    or "engine=stello-v6,time-ms=100": engine (stello = current C++ engine, stello-v6 = C++ 6.0,
                                    stello-v5 = C++ 5.0, stello-v4 = C++ 4.0, stello-v3 = Rust 3.1, stello-v2 = Stello 2.0 in C#, stello-v1 = Stello 1,
                                    stello-lib = a separate native library, edax = native C Edax, edax-avx = native C Edax AVX,
                                    edax-fm = native C Edax FM 4.6, kuroobi = native Rust Kuroobi (GTP),
                                    neural-reversi = native Rust neural-reversi (GTP),
                                    or egaroucid8-cpp = native C++ Egaroucid 8.0.0), time-ms (per move),
                                    game-s (per game), depth (Stello/Edax/Kuroobi), solve-empties (Kuroobi: exact solve threshold),
                                    or level (Egaroucid), eval (Stello: another pattern evaluation file), soft-pct (1-100),
                                    mpc (Multi-ProbCut t × 100), and opt (repeatable Stello search switches, e.g. opt=selective=off,
                                    opt=soft-pct=80, opt=mpc=150, opt=ybwc=off), ponder (current Stello:
                                    on = search in the other side's time as on GGS; busy = the same work without using it, a fair
                                    opponent for on; off), threads (native engines: 1-256 threads sharing the
                                    hash tables, 1), ybwc (current Stello: on/off, on; off = Lazy SMP alone), hash-bits (Stello 19;
                                    Edax 21; Egaroucid 20 = 32 MiB), book (on/off, off), book-file (Stello: another text book,
                                    turns the book on), name.
                                    stello-lib requires lib=<absolute path> and sha256=<file SHA-256>; its file name must differ from
                                    the current native library. Match only; supports threads and hash-bits, but no book or search switches.
                                    Default --starts is Data/starts-v6.txt.
                                    --workers (1-256) overrides the default: max(1, physical cores / max(side threads)).
          solve-bench [--engine stello|stello-v6|stello-v5|stello-v4|stello-v3|stello-v2|stello-v1|edax|edax-avx|edax-fm|egaroucid8-cpp] [--eval <file>] [--positions <file>] [--from 40] [--to 44] [--passes 1] [--hash-bits N]
                      [--threads N] [--out <file.json>] [--compare <file.json>]
                                    Solve the FFO positions exactly: score check, nodes, time to solve.
                                    Select an inclusive numeric ID range, e.g. --from 50 --to 59 for FFO #50–#59.
          mid-bench [--engine stello|stello-v6|stello-v5|stello-v4|stello-v3|stello-v2|stello-v1|edax|edax-avx|edax-fm|egaroucid8-cpp] [--eval <file>] [--side <Stello side keys>] [--positions <file>] [--depth 10] [--mpc 100 | --level L] [--passes 3]
                    [--hash-bits N] [--selective on|off] [--probcut-pct N] [--threads N] [--out <file.json>] [--compare <file.json>]
                                    Search the midgame positions to a fixed depth: nodes, move and score of each search, speed.
                                    --mpc (Egaroucid's selectivity: 74, 88, 93, 98, 99, 99.9, 99.99 or 100) and --level are for Egaroucid.
                                    --selective (Multi-ProbCut) and --probcut-pct (its t × 100) are for stello and stello-v2, as in `stello mid-bench`.
                                    --threads (both benches, stello only, 1-256, default 1): threads sharing the hash tables; with more than 1 the nodes vary.
          make-exact [--starts <file>] [--from 20] [--games 100] [--depth 6] [--empties 28,26,24] [--workers N] [--out <file>]
                                    Write positions from Stello's games with every move solved exactly by Stello's endgame
                                    solver (Data/midgame-exact.txt). An existing file is continued.
          mid-quality [--positions <file>] [--times 50,200,1000] [--engines stello,stello-v2,stello-v1 | --sides "<side>;<side>"]
                      [--workers N] [--max-positions N]
                                    The discs each engine's move loses against perfect play, at fixed time per move.
          make-starts [--book <book.txt>] [--plies 10-12] [--max-value 40] [--prefix-free] [--out <file>]
                                    Write balanced start positions for match from the opening book.
          parity-data [--out <folder>] [--games 30] [--seed 1] [--eval <file>]
                                    Write the fixtures that the C++ engine (Stello.Cpp/tests/data by default) is
                                    checked against: positions with legal moves, flips and Stello 2.0's evaluation, the pattern
                                    sets, and perft counts.
          parity-data --midgame <file> [--count 1000] [--seed 1] [--min-empties 16]
                                    Write random midgame positions for parity runs of mid-bench: one random position from each
                                    of --count random games, with at least --min-empties empty squares and two legal moves.
          parity-data --endgame <file> [--count 500] [--seed 1] [--min-empties 14] [--max-empties 24] [--pass-within 0]
                                    Write random endgame positions for parity runs of solve-bench: from random games, one random
                                    position with --min-empties to --max-empties empty squares and two legal moves, until there
                                    are --count; with --pass-within N, only where the game has a pass within N plies.
          parity-data --split <folder>|default [--max-per-discs 20000|all] [--eval <file>]
                                    Stello 2.0's evaluation over the trainer's test split (default: Training data/stello-bin):
                                    the count and FNV-1a checksums to compare with `stello eval-split`, and the speed.
          make-positions [--starts <file>] [--games 20] [--depth 6] [--empties 48,42,36,30,26] [--out <file>]
                                    Write the midgame positions for mid-bench from games the engine plays against itself.
          ponder-replay --games <file> [--max-starts 16] [--opponent <side>] [--time-ms 1000] [--ponder-ms N] [--threads 6]
                    [--workers N] [--hash-bits 21] [--positions N] [--synchro] [--clock-s N]
                                    What searching in the opponent's time gains: in positions from the games in the file (played
                                    first against --opponent if it doesn't exist), the time Stello's next search needs to reach
                                    the depth it reaches without a ponder. --synchro: another engine searches on as many threads
                                    while Stello ponders and searches, as in the other game of a synchro match.
                                    --clock-s: instead the time used with N s left for the game.
          ponder-load --games <file> [--time-ms 1000] [--threads N] [--positions 20]
                                    How much a thinking engine slows down when a second one ponders on as many threads.
          capture --path managed-ffi|bx-ffi [--library <abs> --library-sha256 <hex>] --eval-mode file|embedded [--eval <file>]
                  [--suite r06-par|custom] [--midgame <file>] [--ffo <file>] [--cases <tsv>] [--hash-bits 19] [--threads 1]
                  [--selective on|off] [--probcut-pct 100] [--ybwc on|off] [--state cold|retained] [--run-id <id>] --out <file.json>
                                    Capture canonical ctl01-capture-v1 results with per-instance attestation.

        Egaroucid 8.0.0 resources are read from Egaroucid-main/bin/resources in the repository, or from $EGAROUCID8_RESOURCES.
        The default files are in the Data folder next to the tool. match and mid-quality write their results to
        Plans/benchmark-results.
        --compare reports whether every search visited the same nodes and found the same move and score as in the saved
        file (the check that a change kept the search unchanged), and the time against the saved time.
        Ctrl+C stops match cleanly and reports the games played so far; a later --resume continues from the game log.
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
                "match" => ["resume"],
                "make-starts" => ["prefix-free"],
                "ponder-replay" => ["synchro"],
                _ => [],
            };
            Options options = Options.Parse(args[1..], flags);
            if (options.Positional.Count != 0)
            {
                return Fail(Usage);
            }

            return args[0] switch
            {
                "match" => MatchCommands.Match(options),
                "make-starts" => MatchCommands.MakeStarts(options),
                "solve-bench" => BenchCommands.SolveBench(options),
                "mid-bench" => BenchCommands.MidBench(options),
                "make-positions" => BenchCommands.MakePositions(options),
                "make-exact" => QualityCommands.MakeExact(options),
                "mid-quality" => QualityCommands.MidQuality(options),
                "parity-data" => ParityCommands.ParityData(options),
                "ponder-replay" => PonderCommands.Replay(options),
                "ponder-load" => PonderCommands.Load(options),
                "capture" => CaptureCommands.Capture(options),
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

    /// <summary>A file in the Data folder next to the tool.</summary>
    public static string DataFile(string name) => Path.Combine(AppContext.BaseDirectory, "Data", name);

    /// <summary>The Stello repository folder: the first folder above the current folder or the tool with Stello.Net/Stello.Net.slnx.</summary>
    public static string RepositoryFolder()
    {
        foreach (string start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
        {
            for (DirectoryInfo? folder = new(start); folder is not null; folder = folder.Parent)
            {
                if (File.Exists(Path.Combine(folder.FullName, "Stello.Net", "Stello.Net.slnx")))
                {
                    return folder.FullName;
                }
            }
        }

        return Environment.CurrentDirectory;
    }

    /// <summary>Runs <paramref name="work"/>; Ctrl+C cancels its token. Returns false if Ctrl+C stopped the work.</summary>
    public static bool Cancellable(Action<CancellationToken> work)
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

    public static string Duration(TimeSpan time) =>
        time.TotalHours >= 1 ? $"{(int)time.TotalHours}h {time.Minutes:00}m" : $"{time.Minutes}m {time.Seconds:00}s";

    private static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        return 1;
    }
}
