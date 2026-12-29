using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Stello.BookTool;
using Stello.Egaroucid;
using Stello.Engine;
using Stello.Engine.Evaluation;
using Stello.Engine.Search;
using Stello.Engine.V1;
using Board = Stello.Engine.Board;

namespace Stello.Benchmark;

/// <summary>The engine match (match) and its start positions (make-starts).</summary>
internal static class MatchCommands
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    public static int Match(Options options)
    {
        string folder = Path.Combine(Program.RepositoryFolder(), "Plans", "benchmark-results");
        return Match(options, folder, Program.Cancellable);
    }

    internal static int Match(Options options, string folder, Func<Action<CancellationToken>, bool> cancellable)
    {
        options.Allow("a", "b", "starts", "max-starts", "workers", "name", "resume");
        string sideAText = options.Text("a") ?? throw new ArgumentException("Give side A with --a, e.g. --a time-ms=100.");
        string sideBText = options.Text("b") ?? throw new ArgumentException("Give side B with --b, e.g. --b time-ms=200.");
        MatchSide a = ParseSide(sideAText);
        MatchSide b = ParseSide(sideBText);
        string? startsArg = options.Text("starts");
        string resolvedStartsPath = Path.GetFullPath(startsArg ?? Program.DataFile("starts-v6.txt"));
        string startsFileSha256 = FileSha256(resolvedStartsPath);
        List<string> starts = LoadStarts(startsArg);
        starts = starts.Take(options.Number("max-starts", starts.Count, 1, int.MaxValue)).ToList();
        StartLineRegistry.RegisterRange(starts);
        int workers = WorkerCount(options, a, b, ProcessorTopology.PhysicalCores);
        string name = options.Text("name") ?? $"{FileName(a.Name)}_vs_{FileName(b.Name)}";
        string basePath = Path.Combine(folder, $"match_{name}");
        string gamesPath = basePath + ".games.jsonl";
        string? engineDllSha256 = (UsesCurrentNativeStello(sideAText) || UsesCurrentNativeStello(sideBText))
            ? ResolveStagedNativeDllSha256()
            : null;
        string? evalASha256 = ResolveSideEvalSha256(sideAText);
        string? evalBSha256 = ResolveSideEvalSha256(sideBText);
        var settings = MatchRunSettings.Create(sideAText, sideBText, starts, engineDllSha256, evalASha256, evalBSha256);
        using MatchJournal journal = options.Flag("resume")
            ? MatchJournal.Resume(gamesPath, settings, starts)
            : MatchJournal.Create(gamesPath, settings, starts);

        Console.WriteLine($"match: A = {a.Name} ({Describe(a)}), B = {b.Name} ({Describe(b)})");
        // With threads=N sides, --workers × N should not exceed the cores (each game's engines search in turn).
        string threads = a.Limits.Threads == b.Limits.Threads
            ? $"{a.Limits.Threads} thread{(a.Limits.Threads == 1 ? "" : "s")} per engine"
            : $"{a.Limits.Threads} threads for A and {b.Limits.Threads} for B";
        Console.WriteLine($"{starts.Count:N0} start positions, 2 games each, {workers} games at a time, {threads}.");

        bool? largePagesA = UsesCurrentNativeStello(sideAText) ? Stello.Engine.SearchEngine.GetsLargePages(a.HashBits) : null;
        bool? largePagesB = UsesCurrentNativeStello(sideBText) ? Stello.Engine.SearchEngine.GetsLargePages(b.HashBits) : null;

        var pairs = journal.Pairs();
        var clock = Stopwatch.StartNew();
        bool completed = cancellable(token => new EngineMatch(a, b, workers).Play(
            starts,
            pair =>
            {
                pairs.Add(pair);
                if (pairs.Count % 10 == 0 || pairs.Count == starts.Count)
                {
                    MatchSummary sofar = MatchSummary.Of(pairs);
                    Console.WriteLine(
                        $"  [{2 * pairs.Count,5:N0}/{2 * starts.Count:N0}] B {sofar.PointsB:0.#}/{2 * pairs.Count} ({sofar.Score:P1}), " +
                        $"discs {sofar.AverageDiscsB:+0.0;-0.0;0.0}, {Program.Duration(clock.Elapsed)}");
                }
            },
            token,
            journal.AFirstGames(),
            journal.BFirstGames(),
            (startIndex, second, game) => journal.Append(new MatchGameRecord(
                MatchJournal.FormatVersion, settings, startIndex, second ? 1 : 0, starts[startIndex], MatchGameData.From(game)))));
        pairs = journal.Pairs();

        if (pairs.Count == 0)
        {
            Console.WriteLine("Stopped before a complete pair of games was finished. Completed games are saved in " + gamesPath);
            return 2;
        }

        var report = MatchReport.Of(
            a, b, pairs, clock.Elapsed,
            startsFile: resolvedStartsPath,
            startsSha256: startsFileSha256,
            engineDllSha256: engineDllSha256,
            evalASha256: evalASha256,
            evalBSha256: evalBSha256) with
        {
            LargePagesA = largePagesA,
            LargePagesB = largePagesB,
        };
        string markdown = report.Markdown(completed);
        Console.WriteLine();
        Console.WriteLine(markdown);

        Directory.CreateDirectory(folder);
        File.WriteAllText(basePath + ".md", markdown);
        File.WriteAllText(basePath + ".json", JsonSerializer.Serialize(report, Json));
        Console.WriteLine($"Saved to {basePath}.md and .json; completed games are in {gamesPath}");
        return completed ? 0 : 2;
    }

    public static int WorkerCount(Options options, MatchSide a, MatchSide b, Func<int> physicalCores)
    {
        if (options.Text("workers") is not null)
        {
            return options.Number("workers", 1, 1, 256);
        }

        return Math.Max(1, physicalCores() / Math.Max(a.Limits.Threads, b.Limits.Threads));
    }

    public static int MakeStarts(Options options)
    {
        options.Allow("book", "plies", "max-value", "prefix-free", "out");
        string bookPath = options.Text("book") ?? Program.DataFile("opening-book.txt");
        (int fromPly, int toPly) = Range(options.Text("plies") ?? "10-12");
        int maxValue = options.Number("max-value", 40, 0, 32000);
        bool prefixFree = options.Flag("prefix-free");
        string path = options.Text("out") ?? Program.DataFile("starts.txt");

        OpeningBook book = OpeningBook.Load(bookPath);
        var lines = BookTextFormat.Lines(book)
            .Where(line => line.Moves.Length >= 2 * fromPly && line.Moves.Length <= 2 * toPly)
            .Select(line => (line.Moves, Value: Value(book, line.Board, line.Player)))
            .Where(line => line.Value is { } value && Math.Abs(value) <= maxValue)
            .ToList();

        if (prefixFree)
        {
            var ancestors = new HashSet<string>(StringComparer.Ordinal);
            foreach ((string moves, _) in lines)
            {
                for (int len = 2; len < moves.Length; len += 2)
                {
                    ancestors.Add(moves[..len]);
                }
            }

            lines = lines.Where(line => !ancestors.Contains(line.Moves)).ToList();
        }

        // A fixed shuffle, so that the first N start positions (--max-starts N) mix the plies and the openings.
        var random = new Random(1);
        random.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(lines));

        var text = new StringBuilder();
        string prefixNote = prefixFree ? "prefix-free " : "";
        text.AppendLine(CultureInfo.InvariantCulture, $"# Start positions for match: the {prefixNote}book positions at ply {fromPly} to {toPly} whose best book move has a value");
        text.AppendLine(CultureInfo.InvariantCulture, $"# of at most {maxValue} either way (in evaluation units, for the side to move), from {Path.GetFileName(bookPath)}, in a fixed shuffled order.");
        text.AppendLine("# <line from d3> <value of the best book move>");
        foreach ((string moves, int? value) in lines)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"{moves} {value}");
        }

        File.WriteAllText(path, text.ToString());
        Console.WriteLine($"Wrote {lines.Count:N0} start positions to {path}.");
        return 0;
    }

    public static List<string> LoadStarts(string? path)
    {
        using StreamReader reader = File.OpenText(path ?? Program.DataFile("starts-v6.txt"));
        List<string> starts = BookMatch.ReadStarts(reader);
        return starts.Count > 0 ? starts : throw new ArgumentException("The start file holds no start positions.");
    }

    /// <summary>
    /// A side such as <c>time-ms=100</c>, <c>depth=8</c>, <c>game-s=60,hash-bits=20,name=new,opt=ybwc=off</c> or
    /// <c>engine=egaroucid,time-ms=100,book=on</c>. The engines are <c>stello</c> (the current C++ engine, the
    /// default), <c>stello-v6</c> (Stello 6.0 in C++, preserved), <c>stello-v5</c> (Stello 5.0 in C++, preserved), <c>stello-v4</c> (Stello 4.0 in C++, preserved),
    /// <c>stello-v3</c> (Stello 3.1 in Rust, preserved), <c>stello-v2</c> (Stello 2.0's C# engine, frozen),
    /// <c>stello-v1</c> (Stello 1, frozen), <c>stello-lib</c> (a separate native library), <c>edax</c> (native C Edax),
    /// <c>egaroucid</c> (the C# port), <c>egaroucid-cpp</c> (native C++ Egaroucid 7.8.4) and <c>egaroucid8-cpp</c> (native C++ Egaroucid 8.0.0).
    /// </summary>
    /// <exception cref="ArgumentException">The text is not a valid side.</exception>
    public static MatchSide ParseSide(string text, bool allowLibrary = true)
    {
        TimeControlMode? mode = null;
        int amount = 0;
        EngineKind engine = EngineKind.Stello;
        bool useBook = false;
        int? hashBits = null;
        int bookAccuracy = 0;
        int seed = 1;
        string? name = null;
        string? evalFile = null;
        string? bookFile = null;
        string? libraryFile = null;
        string? librarySha256 = null;
        int? softTimePercent = null;
        int? probCutPercent = null;
        int? stdLevel = null;
        int? solveEmpties = null;
        int threads = 1;
        bool selective = true;
        bool ybwc = true;
        bool timeStrict = true;
        var keys = new HashSet<string>();
        var searchOptionKeys = new HashSet<string>();
        foreach (string part in text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            string[] keyValue = part.Split('=', 2, StringSplitOptions.TrimEntries);
            string key = keyValue[0];
            string value = keyValue.Length == 2 ? keyValue[1] : throw new ArgumentException($"Expected key=value in the side \"{text}\": {part}");
            if (!keys.Add(key) && (key is "lib" or "sha256"))
            {
                throw new ArgumentException($"{key} is given more than once in the side \"{text}\".");
            }

            switch (key)
            {
                case "engine":
                    engine = value switch
                    {
                        "stello" => EngineKind.Stello,
                        "stello-v1" => EngineKind.StelloV1,
                        "stello-v2" => EngineKind.StelloV2,
                        "stello-v3" => EngineKind.StelloV3,
                        "stello-v4" => EngineKind.StelloV4,
                        "stello-v5" => EngineKind.StelloV5,
                        "stello-v6" => EngineKind.StelloV6,
                        "stello-lib" => EngineKind.StelloLibrary,
                        "edax" => EngineKind.Edax,
                        "edax-avx" => EngineKind.EdaxAvx,
                        "edax-fm" => EngineKind.EdaxFm,
                        "kuroobi" => EngineKind.Kuroobi,
                        "neural-reversi" => EngineKind.NeuralReversi,
                        "egaroucid" => EngineKind.Egaroucid,
                        "egaroucid-cpp" => EngineKind.EgaroucidCpp,
                        "egaroucid8-cpp" => EngineKind.Egaroucid8Cpp,
                        _ => throw new ArgumentException($"engine must be stello, stello-v6, stello-v5, stello-v4, stello-v3, stello-v2, stello-v1, stello-lib, edax, edax-avx, edax-fm, kuroobi, neural-reversi, egaroucid, egaroucid-cpp or egaroucid8-cpp in the side \"{text}\"."),
                    };
                    break;
                case "lib":
                    libraryFile = value;
                    break;
                case "sha256":
                    librarySha256 = value;
                    break;
                case "time-ms":
                    SetLimit(TimeControlMode.TimePerMove, Number(key, value, 1, 3_600_000));
                    break;
                case "game-s":
                    SetLimit(TimeControlMode.TimePerGame, Number(key, value, 1, 36_000));
                    break;
                case "depth":
                case "level":
                    SetLimit(TimeControlMode.FixedDepth, Number(key, value, 1, 60));
                    break;
                case "std-level":
                    int parsedStdLevel = Number(key, value, 1, 20);
                    SetLimit(TimeControlMode.FixedDepth, parsedStdLevel);
                    stdLevel = parsedStdLevel;
                    break;
                case "solve-empties":
                    solveEmpties = Number(key, value, 0, 60);
                    break;
                case "hash-bits":
                    hashBits = Number(key, value, 10, 27);
                    break;
                case "book":
                    useBook = value switch
                    {
                        "on" => true,
                        "off" => false,
                        _ => throw new ArgumentException($"book must be on or off in the side \"{text}\"."),
                    };
                    break;
                case "book-file":
                    bookFile = value;
                    useBook = true;
                    break;
                case "book-acc":
                    bookAccuracy = Number(key, value, 0, 10);
                    break;
                case "seed":
                    seed = Number(key, value, 0, int.MaxValue);
                    break;
                case "time-strict":
                    timeStrict = OnOff(key, value, text);
                    break;
                case "name":
                    name = value;
                    break;
                case "eval":
                    SetSearchOption(key, value);
                    break;
                case "soft-pct":
                    SetSearchOption(key, value);
                    break;
                case "mpc":
                    SetSearchOption(key, value);
                    break;
                case "selective":
                    SetSearchOption(key, value);
                    break;
                case "threads":
                    threads = Number(key, value, 1, SearchLimits.MaxThreads);
                    break;
                case "ybwc":
                    SetSearchOption(key, value);
                    break;
                case "opt":
                    string[] option = value.Split('=', 2, StringSplitOptions.TrimEntries);
                    if (option.Length != 2)
                    {
                        throw new ArgumentException($"opt must be key=value in the side \"{text}\".");
                    }

                    SetSearchOption(option[0], option[1]);
                    break;
                default:
                    throw new ArgumentException($"Unknown key in the side \"{text}\": {key}");
            }
        }

        bool egaroucid = engine == EngineKind.Egaroucid;
        bool egaroucidAny = engine is EngineKind.Egaroucid or EngineKind.EgaroucidCpp or EngineKind.Egaroucid8Cpp;
        bool library = engine == EngineKind.StelloLibrary;
        bool nativeRef = engine is EngineKind.StelloLibrary or EngineKind.StelloV3 or EngineKind.StelloV4 or EngineKind.StelloV5 or EngineKind.StelloV6;
        bool externalNative = engine is EngineKind.Edax or EngineKind.EdaxAvx or EngineKind.EdaxFm or EngineKind.Kuroobi or EngineKind.NeuralReversi or EngineKind.EgaroucidCpp or EngineKind.Egaroucid8Cpp;
        if (mode is null)
        {
            throw new ArgumentException($"The side \"{text}\" needs time-ms, game-s, {(egaroucidAny ? "level" : "depth")}.");
        }

        if (library && !allowLibrary)
        {
            throw new ArgumentException("engine=stello-lib is only supported by match --a and --b.");
        }

        if (nativeRef)
        {
            string label = engine switch
            {
                EngineKind.StelloV3 => "stello-v3",
                EngineKind.StelloV4 => "stello-v4",
                EngineKind.StelloV5 => "stello-v5",
                EngineKind.StelloV6 => "stello-v6",
                _ => "stello-lib",
            };
            bool allowEvalForGap = engine is (EngineKind.StelloV5 or EngineKind.StelloV6) && stdLevel is <= 6;
            string? unsupported = new[] { "book-file", "book-acc", "seed", "time-strict", "eval", "soft-pct", "mpc", "selective", "ybwc", "opt" }
                .Where(k => !(allowEvalForGap && k == "eval"))
                .FirstOrDefault(keys.Contains);
            if (unsupported is not null || useBook)
            {
                throw new ArgumentException($"engine={label} supports no book or search switches (side \"{text}\").");
            }

            if (library && (string.IsNullOrWhiteSpace(libraryFile) || string.IsNullOrWhiteSpace(librarySha256)))
            {
                throw new ArgumentException($"engine=stello-lib needs lib and sha256 in the side \"{text}\".");
            }
        }

        if (externalNative)
        {
            string label = engine switch
            {
                EngineKind.Edax => "edax",
                EngineKind.EdaxAvx => "edax-avx",
                EngineKind.EdaxFm => "edax-fm",
                EngineKind.Kuroobi => "kuroobi",
                EngineKind.NeuralReversi => "neural-reversi",
                EngineKind.Egaroucid8Cpp => "egaroucid8-cpp",
                _ => "egaroucid-cpp",
            };
            bool allowSelective = engine == EngineKind.Kuroobi && stdLevel is null;
            string? unsupported = new[] { "book-file", "book-acc", "seed", "time-strict", "eval", "soft-pct", "mpc", "selective", "ybwc", "opt" }
                .Where(k => !(allowSelective && k == "selective"))
                .FirstOrDefault(keys.Contains);
            if (unsupported is not null || useBook)
            {
                throw new ArgumentException($"engine={label} supports no book or search switches (side \"{text}\").");
            }
        }

        if (engine == EngineKind.NeuralReversi)
        {
            if (mode == TimeControlMode.TimePerMove && (amount < 1000 || amount % 1000 != 0))
            {
                throw new ArgumentException($"engine=neural-reversi only accepts whole-second time-ms (>= 1000 and multiple of 1000); got {amount} (side \"{text}\").");
            }

            if (mode == TimeControlMode.FixedDepth)
            {
                throw new ArgumentException($"engine=neural-reversi does not support depth or std-level (side \"{text}\").");
            }
        }

        if (engine == EngineKind.Kuroobi)
        {
            if (keys.Contains("hash-bits"))
            {
                throw new ArgumentException($"engine=kuroobi (kuroobi-gtp) has no hash-bits option (fixed {GtpMatchPlayer.DefaultKuroobiTotalHashMb} MiB: 64 MiB midgame + 128 MiB solver) (side \"{text}\").");
            }

            if (stdLevel is not null && keys.Contains("solve-empties"))
            {
                throw new ArgumentException($"solve-empties cannot be overridden when std-level is set for engine=kuroobi (side \"{text}\").");
            }
        }

        if (!library && (keys.Contains("lib") || keys.Contains("sha256")))
        {
            throw new ArgumentException($"lib and sha256 are only for engine=stello-lib (side \"{text}\").");
        }

        // Only native engines search with threads; the frozen C# engines and Egaroucid port use 1.
        if (keys.Contains("threads") && engine is not (EngineKind.Stello or EngineKind.StelloLibrary or EngineKind.StelloV3 or EngineKind.StelloV4 or EngineKind.StelloV5 or EngineKind.StelloV6 or EngineKind.Edax or EngineKind.EdaxAvx or EngineKind.EdaxFm or EngineKind.Kuroobi or EngineKind.NeuralReversi or EngineKind.EgaroucidCpp or EngineKind.Egaroucid8Cpp))
        {
            throw new ArgumentException($"threads is only for engine=stello, stello-v6, stello-v5, stello-v4, stello-v3, stello-lib, edax, edax-avx, edax-fm, kuroobi, neural-reversi, egaroucid-cpp or egaroucid8-cpp (side \"{text}\").");
        }

        if (keys.Contains("ybwc") && engine != EngineKind.Stello)
        {
            throw new ArgumentException($"ybwc is only for engine=stello (side \"{text}\").");
        }

        if (keys.Contains("opt") && engine != EngineKind.Stello)
        {
            throw new ArgumentException($"opt is only for engine=stello (side \"{text}\").");
        }

        foreach ((string key, bool allowed, string owner) in new[]
        {
            ("depth", !egaroucidAny && engine != EngineKind.NeuralReversi, "engine=stello, stello-v2, stello-v1, edax, edax-avx, edax-fm and kuroobi"),
            ("level", egaroucidAny, "engine=egaroucid, egaroucid-cpp and egaroucid8-cpp"),
            ("std-level", engine is EngineKind.Stello or EngineKind.StelloV6 or EngineKind.StelloV5 or EngineKind.Edax or EngineKind.EdaxAvx or EngineKind.EdaxFm or EngineKind.Kuroobi or EngineKind.Egaroucid or EngineKind.EgaroucidCpp or EngineKind.Egaroucid8Cpp,
                "engine=stello, stello-v6, stello-v5, edax, edax-avx, edax-fm, kuroobi, egaroucid, egaroucid-cpp and egaroucid8-cpp"),
            ("solve-empties", engine == EngineKind.Kuroobi, "engine=kuroobi"),
            ("book-acc", egaroucid, "engine=egaroucid"),
            ("seed", egaroucid, "engine=egaroucid"),
            ("eval", engine == EngineKind.Stello || (engine is (EngineKind.StelloV5 or EngineKind.StelloV6) && stdLevel is <= 6), "engine=stello"),
            ("book-file", !egaroucidAny && engine is not (EngineKind.Kuroobi or EngineKind.NeuralReversi), "engine=stello, stello-v2, stello-v1, edax, edax-avx and edax-fm"),
            ("time-strict", egaroucid, "engine=egaroucid"),
            ("soft-pct", engine == EngineKind.Stello, "engine=stello"),
            ("mpc", engine == EngineKind.Stello, "engine=stello"),
            ("selective", (engine == EngineKind.Stello || engine == EngineKind.Kuroobi) && stdLevel is null, "engine=stello and kuroobi"),
        })
        {
            if (keys.Contains(key) && !allowed)
            {
                throw new ArgumentException($"{key} is only for {owner} (side \"{text}\").");
            }
        }

        if (stdLevel is int stdLvl && engine is (EngineKind.StelloV5 or EngineKind.StelloV6) && stdLvl <= 6 && evalFile is null)
        {
            string engineLabel = engine == EngineKind.StelloV6 ? "stello-v6" : "stello-v5";
            string evalLabel = engine == EngineKind.StelloV6 ? "v6" : "v5";
            throw new ArgumentException($"engine={engineLabel} with std-level={stdLvl} needs eval=<{evalLabel}-eval.bin> for the C# midgame gap.");
        }

        SearchLimits limits = mode switch
        {
            TimeControlMode.TimePerMove => SearchLimits.TimePerMove(TimeSpan.FromMilliseconds(amount), useBook),
            TimeControlMode.TimePerGame => SearchLimits.TimePerGame(TimeSpan.FromSeconds(amount), useBook),
            _ => SearchLimits.FixedDepth(amount, useBook),
        } with { Threads = threads };
        string limitText = stdLevel is int levelNumber
            ? $"std-level {levelNumber} (exact <={StdLevelMatchPlayer.ExactSolveThreshold(levelNumber)}{(levelNumber <= 10 ? ", 100%" : ", selective")})"
            : mode switch
            {
                TimeControlMode.TimePerMove => $"{amount} ms/move",
                TimeControlMode.TimePerGame => $"{amount} s/game",
                _ => egaroucidAny ? $"level {amount}" : $"depth {amount}",
            };
        limitText += threads > 1 ? $", {threads} threads" : "";

        if (engine is EngineKind.Edax or EngineKind.EdaxAvx or EngineKind.EdaxFm)
        {
            EdaxVariant variant = engine switch
            {
                EngineKind.EdaxAvx => EdaxVariant.Avx,
                EngineKind.EdaxFm => EdaxVariant.Fm,
                _ => EdaxVariant.Standard,
            };
            int bits = hashBits ?? EdaxMatchPlayer.DefaultHashBits;
            if (bits > 26)
            {
                string variantName = variant switch
                {
                    EdaxVariant.Avx => "edax-avx",
                    EdaxVariant.Fm => "edax-fm",
                    _ => "edax",
                };
                throw new ArgumentException($"hash-bits for engine={variantName} is at most 26 (side \"{text}\").");
            }

            string exePath = EdaxMatchPlayer.ResolveExecutable(variant);
            string evalPath = EdaxMatchPlayer.ResolveEvalFile(variant);
            string label = variant switch
            {
                EdaxVariant.Avx => "Edax AVX 4.5.7 (native C)",
                EdaxVariant.Fm => "Edax FM 4.6 (native C, AVX-512)",
                _ => "Edax 4.7 (native C)",
            };
            string prov = variant == EdaxVariant.Fm
                ? $", bin SHA-256 {CachedFileSha256(exePath)[..12]}, eval SHA-256 {CachedFileSha256(evalPath)[..12]}"
                : "";
            return new MatchSide(name ?? text, limits, bits,
                CreatePlayer: () => new EdaxMatchPlayer(bits, threads, variant, exePath, evalPath),
                Description: $"{label}, {limitText}, hash bits {bits}, no book{prov}");
        }

        if (engine == EngineKind.Kuroobi)
        {
            string exePath = GtpMatchPlayer.ResolveExecutable(GtpEngineKind.Kuroobi);
            (string evalPath, string endgamePath) = GtpMatchPlayer.ResolveKuroobiWeights();
            int resolvedDepth = stdLevel ?? (mode == TimeControlMode.FixedDepth ? amount : 60);
            int resolvedSolveEmpties = stdLevel is int stdL
                ? StdLevelMatchPlayer.ExactSolveThreshold(stdL)
                : solveEmpties ?? (mode == TimeControlMode.FixedDepth ? amount : 20);
            bool resolvedSelective = stdLevel is int sl ? sl > 10 : selective;
            int? timePerMoveMs = mode == TimeControlMode.TimePerMove ? amount : null;
            var gtpOptions = new GtpEngineOptions(
                GtpEngineKind.Kuroobi,
                exePath,
                threads,
                HashSizeMb: GtpMatchPlayer.DefaultKuroobiTotalHashMb,
                EvalPath: evalPath,
                EndgamePath: endgamePath,
                FixedDepth: resolvedDepth,
                SolveEmpties: resolvedSolveEmpties,
                TimePerMoveMs: timePerMoveMs,
                Selective: resolvedSelective);
            string mpcNote = resolvedSelective ? "" : ", MPC off";
            string binSha = CachedFileSha256(exePath)[..12];
            string evalSha = CachedFileSha256(evalPath)[..12];
            string endSha = CachedFileSha256(endgamePath)[..12];
            return new MatchSide(name ?? text, limits, GtpMatchPlayer.DefaultKuroobiMidHashBits,
                CreatePlayer: () => new GtpMatchPlayer(gtpOptions),
                Description: $"Kuroobi (native Rust, GTP), {limitText}, solve-empties {resolvedSolveEmpties}{mpcNote}, " +
                             $"hash {GtpMatchPlayer.DefaultKuroobiTotalHashMb} MiB fixed (64 MiB mid + 128 MiB solve), no book, " +
                             $"bin SHA-256 {binSha}, eval SHA-256 {evalSha}/{endSha}");
        }

        if (engine == EngineKind.NeuralReversi)
        {
            string exePath = GtpMatchPlayer.ResolveExecutable(GtpEngineKind.NeuralReversi);
            int bits = hashBits ?? GtpMatchPlayer.DefaultNeuralReversiHashBits;
            int hashMb = GtpMatchPlayer.HashBitsToMb(bits);
            (string? evalFileNr, string? smallFileNr) = GtpMatchPlayer.FindNeuralReversiWeightFiles();
            var gtpOptions = new GtpEngineOptions(
                GtpEngineKind.NeuralReversi,
                exePath,
                threads,
                HashSizeMb: hashMb);
            string binSha = CachedFileSha256(exePath)[..12];
            string evalNote = evalFileNr is not null && smallFileNr is not null
                ? $", eval SHA-256 {CachedFileSha256(evalFileNr)[..12]}/{CachedFileSha256(smallFileNr)[..12]}"
                : ", eval embedded";
            return new MatchSide(name ?? text, limits, bits,
                CreatePlayer: () => new GtpMatchPlayer(gtpOptions),
                Description: $"neural-reversi 6.4.0 (native Rust, GTP), {limitText}, hash {hashMb} MiB, no book, bin SHA-256 {binSha}{evalNote}");
        }

        if (engine is EngineKind.EgaroucidCpp or EngineKind.Egaroucid8Cpp)
        {
            bool isV80 = engine == EngineKind.Egaroucid8Cpp;
            EgaroucidCppVersion version = isV80 ? EgaroucidCppVersion.V80 : EgaroucidCppVersion.V78;
            int bits = hashBits ?? (isV80 ? EgaroucidCppMatchPlayer.DefaultHashBitsV80 : EgaroucidCppMatchPlayer.DefaultHashBits);
            string runnerPath = EgaroucidCppMatchPlayer.ResolveRunnerExecutable(version);
            string resDir = EgaroucidCppMatchPlayer.ResolveResourceDirectory(version);
            if (isV80)
            {
                string binSha = CachedFileSha256(runnerPath)[..12];
                string evalSha = CachedFileSha256(Path.Combine(resDir, "eval.egev2"))[..12];
                string nnueSha = CachedFileSha256(Path.Combine(resDir, "nnue.egnn"))[..12];
                string mpcSha = CachedFileSha256(Path.Combine(resDir, "nnue_mpc.egnh"))[..12];
                string lazyLabel = stdLevel is not null ? ", MPC-off, lazy leaves" : "";
                return new MatchSide(name ?? text, limits, bits,
                    CreatePlayer: () => new EgaroucidCppMatchPlayer(bits, threads, version),
                    Description: $"Egaroucid 8.0.0 (native C++), {limitText}, table bits {bits}, no book{lazyLabel}, " +
                                 $"bin SHA-256 {binSha}, eval SHA-256 {evalSha}/{nnueSha}/{mpcSha}");
            }

            return new MatchSide(name ?? text, limits, bits,
                CreatePlayer: () => new EgaroucidCppMatchPlayer(bits, threads, version),
                Description: $"Egaroucid 7.8.4 (native C++), {limitText}, table bits {bits}, no book");
        }

        if (!egaroucid)
        {
            int bits = hashBits ?? SearchLimits.DefaultHashBits;
            if (bits > 26)
            {
                throw new ArgumentException($"hash-bits for Stello is at most 26 (side \"{text}\").");
            }

            // Stello 1 plays from the book it was made with; Stello 2's book was recalculated by Stello 2.
            OpeningBook? book = useBook
                ? OpeningBook.Load(bookFile ?? Program.DataFile(engine == EngineKind.StelloV1 ? "opening-book-stello1.txt" : "opening-book.txt"))
                : null;
            string description = $"{limitText}, hash bits {bits}, {(useBook ? "book" : "no book")}";
            return engine switch
            {
                EngineKind.StelloV1 => new MatchSide(name ?? text, limits, bits, CreatePlayer: () => new V1MatchPlayer(bits, book), Description: $"Stello 1, {description}"),
                EngineKind.StelloV2 => new MatchSide(name ?? text, limits, bits, CreatePlayer: () => new Stello.Engine.V2.V2MatchPlayer(bits, book), Description: $"Stello 2.0 (C#), {description}"),
                EngineKind.StelloV3 => ResolvedNativeSide(name ?? text, limits, bits, description, "Rust", StelloLibrary.ResolveV3()),
                EngineKind.StelloV4 => ResolvedNativeSide(name ?? text, limits, bits, description, "C++", StelloLibrary.ResolveV4()),
                EngineKind.StelloV5 => stdLevel is int v5StdLevel
                    ? StdLevelNativeRefSide(name ?? text, limits, bits, description, StelloLibrary.ResolveV5(), v5StdLevel, evalFile)
                    : ResolvedNativeSide(name ?? text, limits, bits, description, "C++", StelloLibrary.ResolveV5()),
                EngineKind.StelloV6 => stdLevel is int v6StdLevel
                    ? StdLevelNativeRefSide(name ?? text, limits, bits, description, StelloLibrary.ResolveV6(), v6StdLevel, evalFile)
                    : ResolvedNativeSide(name ?? text, limits, bits, description, "C++", StelloLibrary.ResolveV6()),
                EngineKind.StelloLibrary => StelloLibrarySide(name ?? text, limits, bits, description, libraryFile!, librarySha256!),
                _ => stdLevel is int stelloStdLevel
                    ? StdLevelStelloSide(name ?? text, limits, bits, book, description, evalFile, softTimePercent, probCutPercent, ybwc, stelloStdLevel)
                    : StelloSide(name ?? text, limits, bits, book, description, evalFile, softTimePercent, probCutPercent, selective, ybwc),
            };
        }

        // 2^21 slots of 24 bytes take as much memory as Stello's default: two tables of 2^19 slots of two 24-byte entries.
        int tableBits = hashBits ?? EgaroucidDefaultTableBits;
        if (tableBits > HashTables.DefaultHashLevel)
        {
            throw new ArgumentException($"hash-bits for engine=egaroucid is at most {HashTables.DefaultHashLevel} (side \"{text}\").");
        }

        LoadEgaroucid();
        Book? egaroucidBook = useBook ? EgaroucidResources.Book : null;
        if (useBook && egaroucidBook!.Count == 0)
        {
            throw new ArgumentException($"Egaroucid's book.egbk3 is not in {EgaroucidResources.LoadedDirectory}.");
        }

        return new MatchSide(name ?? text, limits, tableBits,
            CreatePlayer: () => new EgaroucidPlayer(tableBits, egaroucidBook, bookAccuracy, seed, timeStrict),
            Description: $"Egaroucid port, {limitText}, table bits {tableBits}, " +
                (useBook ? $"book (accuracy {bookAccuracy}, seed {seed})" : "no book") + $", strict time {(timeStrict ? "on" : "off")}");

        void SetLimit(TimeControlMode value, int number)
        {
            if (mode is not null)
            {
                throw new ArgumentException($"Give only one of time-ms, game-s and depth/level in the side \"{text}\".");
            }

            mode = value;
            amount = number;
        }

        void SetSearchOption(string key, string value)
        {
            if (!searchOptionKeys.Add(key))
            {
                throw new ArgumentException($"Search option {key} is given more than once in the side \"{text}\".");
            }

            switch (key)
            {
                case "eval":
                    evalFile = value;
                    break;
                case "soft-pct":
                    softTimePercent = Number(key, value, 1, 100);
                    break;
                case "mpc":
                    probCutPercent = Number(key, value, 1, 1000);
                    break;
                case "selective":
                    selective = OnOff(key, value, text);
                    break;
                case "ybwc":
                    ybwc = OnOff(key, value, text);
                    break;
                default:
                    throw new ArgumentException($"Unknown Stello search option in the side \"{text}\": {key}");
            }
        }
    }

    private static bool OnOff(string key, string value, string side) => value switch
    {
        "on" => true,
        "off" => false,
        _ => throw new ArgumentException($"{key} must be on or off in the side \"{side}\"."),
    };

    private static MatchSide ResolvedNativeSide(string name, SearchLimits limits, int bits, string description,
        string language, (string FullPath, string Hash, string VersionText) resolved) =>
        new(name, limits, bits,
            CreatePlayer: () => new StelloLibraryMatchPlayer(resolved.FullPath, resolved.Hash, bits),
            Description: $"Stello {resolved.VersionText} ({language}), {description}, SHA-256 {resolved.Hash}");

    private static MatchSide StdLevelNativeRefSide(string name, SearchLimits limits, int bits, string description,
        (string FullPath, string Hash, string VersionText) resolved, int level, string? evalFile)
    {
        EvalWeights? gapEval = level <= 6 && evalFile is not null ? PatternOptions(evalFile).Pattern : null;
        bool selective = level > 10;
        return new(name, limits, bits,
            CreatePlayer: () => new StdLevelMatchPlayer(
                new StelloLibraryMatchPlayer(resolved.FullPath, resolved.Hash, bits, selective), level, gapEval),
            Description: $"Stello {resolved.VersionText} (C++), {description}, SHA-256 {resolved.Hash}");
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Path, long Length, long LastWriteTicks), string> Sha256Cache = new();

    internal static string CachedFileSha256(string path)
    {
        string full = Path.GetFullPath(path);
        var info = new FileInfo(full);
        var key = (full, info.Length, info.LastWriteTimeUtc.Ticks);
        return Sha256Cache.GetOrAdd(key, static k => FileSha256(k.Path));
    }

    internal static string FileSha256(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    internal static string? ResolveStagedNativeDllSha256()
    {
        string fileName = OperatingSystem.IsWindows()
            ? "stello_engine.dll"
            : OperatingSystem.IsMacOS()
                ? "libstello_engine.dylib"
                : "libstello_engine.so";
        string path = Path.Combine(AppContext.BaseDirectory, fileName);
        return File.Exists(path) ? FileSha256(path) : null;
    }

    internal static bool UsesCurrentNativeStello(string sideText)
    {
        string engine = "stello";
        foreach (string part in sideText.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            string[] kv = part.Split('=', 2, StringSplitOptions.TrimEntries);
            if (kv.Length == 2 && kv[0] == "engine")
            {
                engine = kv[1];
            }
        }

        return engine == "stello";
    }

    internal static string? ResolveSideEvalSha256(string sideText)
    {
        string engine = "stello";
        string? evalFile = null;
        foreach (string part in sideText.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            string[] kv = part.Split('=', 2, StringSplitOptions.TrimEntries);
            if (kv.Length != 2) continue;
            if (kv[0] == "engine")
            {
                engine = kv[1];
            }
            else if (kv[0] == "eval")
            {
                evalFile = kv[1];
            }
            else if (kv[0] == "opt")
            {
                string[] opt = kv[1].Split('=', 2, StringSplitOptions.TrimEntries);
                if (opt.Length == 2 && opt[0] == "eval")
                {
                    evalFile = opt[1];
                }
            }
        }

        if (evalFile is not null)
        {
            string full = Path.GetFullPath(evalFile == "default" ? Program.DataFile("stello-eval.bin") : evalFile);
            return FileSha256(full);
        }

        if (engine == "edax-fm")
        {
            return CachedFileSha256(EdaxMatchPlayer.ResolveEvalFile(EdaxVariant.Fm));
        }

        if (engine == "kuroobi")
        {
            (string kEval, string kEnd) = GtpMatchPlayer.ResolveKuroobiWeights();
            return $"{CachedFileSha256(kEval)[..16]}/{CachedFileSha256(kEnd)[..16]}";
        }

        if (engine == "neural-reversi")
        {
            (string? nrEval, string? nrSmall) = GtpMatchPlayer.FindNeuralReversiWeightFiles();
            return nrEval is not null && nrSmall is not null
                ? $"{CachedFileSha256(nrEval)[..16]}/{CachedFileSha256(nrSmall)[..16]}"
                : "embedded";
        }

        if (engine == "egaroucid8-cpp")
        {
            string resDir = EgaroucidCppMatchPlayer.ResolveResourceDirectory(EgaroucidCppVersion.V80);
            return $"{CachedFileSha256(Path.Combine(resDir, "eval.egev2"))[..16]}/{CachedFileSha256(Path.Combine(resDir, "nnue.egnn"))[..16]}/{CachedFileSha256(Path.Combine(resDir, "nnue_mpc.egnh"))[..16]}";
        }

        return engine == "stello" ? "embedded" : null;
    }

    private static string FormatEvalDescription(string? evalFile)
    {
        if (evalFile is null)
        {
            return ", evaluation embedded";
        }

        string full = Path.GetFullPath(evalFile == "default" ? Program.DataFile("stello-eval.bin") : evalFile);
        string sha = File.Exists(full) ? FileSha256(full)[..12] : "missing";
        return $", evaluation {Path.GetFileName(full)} (SHA-256 {sha})";
    }

    private static MatchSide StdLevelStelloSide(string name, SearchLimits limits, int bits, OpeningBook? book, string description,
        string? evalFile, int? softTimePercent, int? probCutPercent, bool ybwc, int level)
    {
        bool selective = level > 10;
        SearchOptions options = PatternOptions(evalFile ?? "default") with
        {
            SoftTimePercent = softTimePercent,
            ProbCutPercent = probCutPercent,
            Selective = selective,
            Ybwc = ybwc,
        };
        EvalWeights? gapEval = level <= 6 ? options.Pattern : null;
        SearchOptions nativeOptions = evalFile is null or "default"
            ? SearchOptions.Default with { SoftTimePercent = softTimePercent, ProbCutPercent = probCutPercent, Selective = selective, Ybwc = ybwc }
            : options;
        string evalDesc = FormatEvalDescription(evalFile);
        return new(name, limits, bits, book,
            CreatePlayer: () => new StdLevelMatchPlayer(new StelloMatchPlayer(bits, book, nativeOptions), level, gapEval),
            Description: $"Stello, {description}{evalDesc}",
            Options: nativeOptions);
    }

    private static MatchSide StelloLibrarySide(string name, SearchLimits limits, int bits, string description, string path, string sha256)
    {
        using StelloLibrary library = StelloLibrary.Open(path, sha256);
        string fullPath = library.Path;
        string hash = library.Sha256;
        return new MatchSide(name, limits, bits,
            CreatePlayer: () => new StelloLibraryMatchPlayer(fullPath, hash, bits),
            Description: $"Stello library {library.VersionText}, {description}, SHA-256 {hash}");
    }

    /// <summary>A Stello side with its evaluation file and search switches.</summary>
    private static MatchSide StelloSide(string name, SearchLimits limits, int bits, OpeningBook? book, string description,
        string? evalFile, int? softTimePercent, int? probCutPercent, bool selective, bool ybwc)
    {
        SearchOptions options = (evalFile is null or "default" ? SearchOptions.Default : PatternOptions(evalFile)) with
        {
            SoftTimePercent = softTimePercent,
            ProbCutPercent = probCutPercent,
            Selective = selective,
            Ybwc = ybwc,
        };
        string evalDesc = FormatEvalDescription(evalFile);
        if (options == SearchOptions.Default)
        {
            return new MatchSide(name, limits, bits, book, Description: $"Stello, {description}{evalDesc}");
        }

        string extra = evalDesc
            + (softTimePercent is null ? "" : $", soft limit {softTimePercent} %")
            + (probCutPercent is null ? "" : $", Multi-ProbCut t = {probCutPercent / 100.0:0.00}")
            + (selective ? "" : ", Multi-ProbCut off")
            + (ybwc ? "" : ", YBWC off (Lazy SMP alone)");
        return new MatchSide(name, limits, bits, book, CreatePlayer: () => new StelloMatchPlayer(bits, book, options),
            Description: $"Stello, {description}{extra}", Options: options);
    }

    private static readonly Dictionary<string, SearchOptions> LoadedOptions = [];

    /// <summary>The search options with the pattern evaluation in <paramref name="evalFile"/>, loaded once per file.</summary>
    /// <exception cref="ArgumentException">The file does not exist or is not an evaluation file.</exception>
    /// <remarks><c>default</c> is Stello 2's evaluation, <c>Book/stello-eval.bin</c> (copied to the tool's Data folder).</remarks>
    public static SearchOptions PatternOptions(string evalFile)
    {
        string path = Path.GetFullPath(evalFile == "default" ? Program.DataFile("stello-eval.bin") : evalFile);
        lock (LoadedOptions)
        {
            if (!LoadedOptions.TryGetValue(path, out SearchOptions? options))
            {
                try
                {
                    options = new SearchOptions { Pattern = EvalWeights.Load(path) };
                }
                catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    throw new ArgumentException($"Cannot read the evaluation file {evalFile}: {exception.Message}", exception);
                }

                LoadedOptions.Add(path, options);
            }

            return options;
        }
    }

    /// <summary>The transposition table size of an Egaroucid side: as much memory as Stello 2.0's default hash size (48 MB; 3.0's slots of 64 bytes take 64 MB).</summary>
    public const int EgaroucidDefaultTableBits = 21;
    public const int Egaroucid8DefaultTableBits = 20;

    /// <summary>Loads Egaroucid's resources (see <see cref="EgaroucidResources.FindDirectory"/>) before the first Egaroucid search.</summary>
    /// <exception cref="ArgumentException">They were not found.</exception>
    public static void LoadEgaroucid()
    {
        try
        {
            EgaroucidResources.Load();
        }
        catch (DirectoryNotFoundException exception)
        {
            throw new ArgumentException(exception.Message, exception);
        }
    }

    public static string Describe(MatchSide side) => side.Description ?? (side.Limits.Mode switch
    {
        TimeControlMode.FixedDepth => $"depth {side.Limits.Depth}",
        TimeControlMode.TimePerMove => $"{side.Limits.Time.TotalMilliseconds:0} ms/move",
        TimeControlMode.TimePerGame => $"{side.Limits.Time.TotalSeconds:0} s/game",
        _ => "solve",
    }) + $", hash bits {side.HashBits}";

    private static int? Value(OpeningBook book, Board board, Player player) =>
        book.TryGetReplies(board, player, out List<BookEntry>? replies, out _) && replies.Count > 0 ? replies.Max(r => r.Value) : null;

    private static (int From, int To) Range(string text)
    {
        string[] parts = text.Split('-');
        return parts.Length is 1 or 2 && int.TryParse(parts[0], out int from) && int.TryParse(parts[^1], out int to) && from >= 1 && to >= from && to <= 60
            ? (from, to)
            : throw new ArgumentException("--plies must be a ply or a range such as 10-12.");
    }

    private static int Number(string key, string value, int min, int max) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number >= min && number <= max
            ? number
            : throw new ArgumentException($"{key} must be a whole number from {min} to {max}.");

    private static string FileName(string name) =>
        string.Concat(name.Select(c => char.IsLetterOrDigit(c) ? c : '-')).Trim('-');
}

/// <summary>The engine of a match side or benchmark.</summary>
internal enum EngineKind
{
    /// <summary>Stello.Engine: the current C++ 4.0 engine.</summary>
    Stello,

    /// <summary>Stello.Engine.V1: Stello 1, frozen as the baseline.</summary>
    StelloV1,

    /// <summary>Stello.Engine.V2: Stello 2.0's C# engine, frozen as a baseline.</summary>
    StelloV2,

    /// <summary>Stello.Rust 3.1 (<c>stello_engine_v3</c>), preserved as the 3.1 baseline.</summary>
    StelloV3,

    /// <summary>Stello.Cpp 4.0 (<c>stello_engine_v4</c>), preserved as the 4.0 baseline.</summary>
    StelloV4,

    /// <summary>Stello.Cpp 5.0 (<c>stello_engine_v5</c>), preserved as the 5.0 baseline.</summary>
    StelloV5,

    /// <summary>Stello.Cpp 6.0 (<c>stello_engine_v6</c>), preserved as the 6.0 baseline.</summary>
    StelloV6,

    /// <summary>A separately loaded Stello native library.</summary>
    StelloLibrary,

    /// <summary>Native C Edax (<c>edax-reversi-master</c>).</summary>
    Edax,

    /// <summary>Native C Edax AVX (<c>edax-reversi-AVX-master</c>).</summary>
    EdaxAvx,

    /// <summary>Native C Edax FM 4.6 (<c>edax-fm-reversi-master</c>).</summary>
    EdaxFm,

    /// <summary>Native Rust Kuroobi (<c>kuroobi-main</c> via <c>kuroobi-gtp</c>).</summary>
    Kuroobi,

    /// <summary>Native Rust neural-reversi (<c>neural-reversi-main</c> via <c>cli gtp</c>).</summary>
    NeuralReversi,

    /// <summary>Egaroucid.Engine: the port of Egaroucid 7.9.</summary>
    Egaroucid,

    /// <summary>Native C++ Egaroucid 7.8.4 (<c>Egaroucid-main 7.8.2</c> via <c>Egaroucid.Runner</c>).</summary>
    EgaroucidCpp,

    /// <summary>Native C++ Egaroucid 8.0.0 (<c>Egaroucid-main</c> via <c>Egaroucid.Runner</c>).</summary>
    Egaroucid8Cpp,
}
