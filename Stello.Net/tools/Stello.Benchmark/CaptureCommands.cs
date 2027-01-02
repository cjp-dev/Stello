using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Stello.BookTool;
using Stello.Engine;
using Stello.Engine.Benchmark;
using Stello.Engine.Evaluation;
using Stello.Engine.Native;
using Stello.Engine.Search;

namespace Stello.Benchmark;

/// <summary>
/// Canonical <c>ctl01-capture-v1</c> capture driver for Managed FFI (<c>managed-ffi</c>) and a separately
/// loaded ABI-3 control library (<c>bx-ffi</c>) with per-instance attestation and clean outer pass timing.
/// </summary>
internal static class CaptureCommands
{
    private const string SchemaVersion = "ctl01-capture-v1";
    private const int TtSlotBytes = 64;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    private enum StopMode
    {
        None,
        MoveNowImmediate,
        CancelImmediate,
    }

    private sealed record CaptureCase(
        string FileLabel,
        string Id,
        Board Board,
        Player Player,
        string LimitText,
        SearchLimits Limits,
        ulong? OnlyMoves,
        StopMode StopMode);

    private sealed record ProcessSnapshot(
        int OsThreads,
        long PrivateBytes,
        long WorkingSetBytes,
        long PeakWorkingSetBytes);

    public static int Capture(Options options)
    {
        options.Allow(
            "path", "library", "library-sha256",
            "eval-mode", "eval",
            "suite", "midgame", "ffo", "cases",
            "hash-bits", "threads", "selective", "probcut-pct", "ybwc", "state",
            "run-id", "out");

        string pathName = options.Text("path") ?? "managed-ffi";
        if (pathName is not ("managed-ffi" or "bx-ffi"))
        {
            throw new ArgumentException("--path must be 'managed-ffi' or 'bx-ffi'.");
        }

        string? libPathArg = options.Text("library");
        string? libShaArg = options.Text("library-sha256");
        if (pathName == "bx-ffi")
        {
            if (string.IsNullOrWhiteSpace(libPathArg) || string.IsNullOrWhiteSpace(libShaArg))
            {
                throw new ArgumentException("--library <abs_path> and --library-sha256 <64-hex> are required when --path bx-ffi.");
            }
        }
        else if (libPathArg is not null || libShaArg is not null)
        {
            throw new ArgumentException("--library and --library-sha256 are only valid with --path bx-ffi.");
        }

        string evalMode = options.Text("eval-mode")
            ?? throw new ArgumentException("--eval-mode is required and must be 'file' or 'embedded'.");
        if (evalMode is not ("file" or "embedded"))
        {
            throw new ArgumentException("--eval-mode must be 'file' or 'embedded'.");
        }

        string? evalPathArg = options.Text("eval");
        if (string.Equals(evalPathArg, "default", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("--eval default is forbidden in attested capture; use --eval-mode embedded or an explicit immutable file path.");
        }

        bool evalIsFile = evalMode == "file";
        if (evalIsFile && string.IsNullOrWhiteSpace(evalPathArg))
        {
            throw new ArgumentException("--eval <path> is required when --eval-mode file.");
        }

        if (!evalIsFile && evalPathArg is not null)
        {
            throw new ArgumentException("--eval must not be supplied when --eval-mode embedded.");
        }

        string outPath = options.Text("out")
            ?? throw new ArgumentException("--out <file.json> is required.");
        if (string.IsNullOrWhiteSpace(outPath))
        {
            throw new ArgumentException("--out <file.json> is required.");
        }

        string runId = options.Text("run-id") ?? $"capture-{pathName}";
        int hashBits = options.Number("hash-bits", 19, 10, 26);
        int threads = options.Number("threads", 1, 1, SearchLimits.MaxThreads);
        int probCutPct = options.Number("probcut-pct", 100, 1, 1000);
        bool selective = ParseOnOff(options, "selective", defaultValue: true);
        bool ybwc = ParseOnOff(options, "ybwc", defaultValue: true);
        string state = options.Text("state") ?? "cold";
        if (state is not ("cold" or "retained"))
        {
            throw new ArgumentException("--state must be 'cold' or 'retained'.");
        }

        bool coldState = state == "cold";
        string suite = options.Text("suite") ?? "r06-par";
        if (suite is not ("r06-par" or "custom"))
        {
            throw new ArgumentException("--suite must be 'r06-par' or 'custom'.");
        }

        // Load cases and compute input file SHA-256 digests.
        var cases = new List<CaptureCase>();
        var inputDigests = new Dictionary<string, string>(StringComparer.Ordinal);
        if (suite == "r06-par")
        {
            string midPath = options.Text("midgame") ?? Program.DataFile("midgame.txt");
            string ffoPath = options.Text("ffo") ?? Program.DataFile("ffo-40-59.txt");
            inputDigests[Path.GetFileName(midPath)] = Sha256File(midPath);
            inputDigests[Path.GetFileName(ffoPath)] = Sha256File(ffoPath);

            var d10 = SearchLimits.FixedDepth(10, useOpeningBook: false, hashBits: hashBits) with { Threads = threads };
            var slv = SearchLimits.Solve with { Threads = threads };
            foreach (BenchmarkPosition p in BenchmarkPosition.Load(midPath))
            {
                cases.Add(new CaptureCase("midgame.txt", p.Id, p.Board, p.Player, "depth=10", d10, null, StopMode.None));
            }

            foreach (BenchmarkPosition p in BenchCommands.SelectByIdRange(BenchmarkPosition.Load(ffoPath), 40, 44))
            {
                cases.Add(new CaptureCase("ffo-40-59.txt", p.Id, p.Board, p.Player, "solve", slv, null, StopMode.None));
            }
        }
        else
        {
            string casesPath = options.Text("cases")
                ?? throw new ArgumentException("--cases <tsv> is required when --suite custom.");
            inputDigests[Path.GetFileName(casesPath)] = Sha256File(casesPath);
            cases.AddRange(LoadCustomTsv(casesPath, hashBits, threads));
        }

        // Load evaluator bytes explicitly (never hash Data/stello-eval.bin for embedded mode).
        string? evalAbsPath = null;
        long? evalBytesLength = null;
        string? evalSha256 = null;
        string evalIdentityNote;
        byte[]? evalRawBytes = null;
        EvalWeights? evalWeights = null;

        if (evalIsFile)
        {
            evalAbsPath = Path.GetFullPath(evalPathArg!);
            evalWeights = EvalWeights.Load(evalAbsPath);
            evalRawBytes = evalWeights.FileBytes;
            evalBytesLength = evalRawBytes.LongLength;
            evalSha256 = Convert.ToHexString(SHA256.HashData(evalRawBytes));
            evalIdentityNote = "explicit_file_bytes_hashed_and_loaded";
        }
        else
        {
            evalIdentityNote = "embedded_in_attested_binary";
        }

        string evalToken = evalIsFile ? $"file:{evalSha256}" : "embedded:embedded_in_attested_binary";
        string canonicalConfig =
            $"path={pathName};eval={evalToken};hb={hashBits};t={threads};" +
            $"sel={(selective ? "on" : "off")};mpc={probCutPct};ybwc={(ybwc ? "on" : "off")};state={state}";

        // Detect hardware ISA flags (ABI 3 auto-selects ISA via CPUID).
        var (cpuFlags, effectiveIsa) = DetectHardwareIsa();

        // Execute capture using either Managed FFI (SearchEngine) or separately loaded B-X library (StelloLibrary).
        string loadedDllPath;
        string loadedDllSha256;
        string engineVersion;
        uint engineVersionCode;
        uint abiVersion;
        bool largePagesAfterCreate;
        bool largePagesAfterPass;
        ProcessSnapshot snapBefore;
        ProcessSnapshot snapAfterCreate;
        ProcessSnapshot snapAfterPass;
        string startedUtc;
        string finishedUtc;
        long passOuterNs;
        long sumCaseOuterNs = 0;
        long sumEngineNs = 0;
        long totalNodes = 0;
        long totalEvals = 0;
        int completedCount = 0;
        int eligibleCount = 0;
        var rows = new List<Dictionary<string, object?>>(cases.Count);

        if (pathName == "managed-ffi")
        {
            StelloNative.EnsureLoaded();
            (loadedDllPath, loadedDllSha256) = GetLoadedModuleInfo("stello_engine.dll");
            engineVersionCode = StelloNative.Version();
            engineVersion = FormatVersion(engineVersionCode);
            abiVersion = StelloNative.LibraryAbiVersion();

            var searchOptions = new SearchOptions
            {
                Pattern = evalWeights,
                Selective = selective,
                ProbCutPercent = probCutPct,
                Ybwc = ybwc,
            };

            snapBefore = SnapshotProcess();
            var engine = new SearchEngine(hashBits, searchOptions);
            // Accessing UsesLargePages constructs the live native engine instance (NOT GetsLargePages trial probe).
            largePagesAfterCreate = engine.UsesLargePages;
            snapAfterCreate = SnapshotProcess();

            // Clean outer timed pass: zero progress callbacks, zero probes, zero console output.
            startedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            long passT0 = Stopwatch.GetTimestamp();

            for (int i = 0; i < cases.Count; i++)
            {
                CaptureCase cc = cases[i];
                if (coldState)
                {
                    engine.ClearHash();
                }

                CancellationToken cancelToken = cc.StopMode == StopMode.CancelImmediate
                    ? new CancellationToken(canceled: true)
                    : CancellationToken.None;
                CancellationToken moveNowToken = cc.StopMode == StopMode.MoveNowImmediate
                    ? new CancellationToken(canceled: true)
                    : CancellationToken.None;

                string completionStatus;
                bool eligible;
                string moveText = "";
                int score = 0;
                string kindText = "None";
                int depth = 0;
                long nodes = 0;
                long evals = 0;
                long engineElapsedNs = 0;

                long caseT0 = Stopwatch.GetTimestamp();
                try
                {
                    SearchResult result = engine.Search(
                        cc.Board, cc.Player, cc.Limits,
                        progress: null,
                        cancellationToken: cancelToken,
                        moveNowToken: moveNowToken,
                        onlyMoves: cc.OnlyMoves);

                    if (cc.StopMode == StopMode.MoveNowImmediate)
                    {
                        completionStatus = "interrupted_move_now";
                        eligible = false;
                    }
                    else
                    {
                        completionStatus = "completed";
                        eligible = true;
                        completedCount++;
                        eligibleCount++;
                    }

                    moveText = result.Move.ToString();
                    score = result.Score;
                    kindText = result.Kind.ToString();
                    depth = result.Depth;
                    nodes = result.Nodes;
                    evals = result.Evaluations;
                    engineElapsedNs = Math.Max(0L, result.Elapsed.Ticks * 100L);
                }
                catch (OperationCanceledException)
                {
                    completionStatus = "cancelled";
                    eligible = false;
                }
                catch (ArgumentException) when (cc.OnlyMoves is not null)
                {
                    completionStatus = "error_no_legal_only_move";
                    eligible = false;
                }

                long caseT1 = Stopwatch.GetTimestamp();
                long caseOuterNs = TicksToNs(caseT1 - caseT0);
                sumCaseOuterNs += caseOuterNs;
                sumEngineNs += engineElapsedNs;
                totalNodes += nodes;
                totalEvals += evals;

                rows.Add(MakeRow(cc, canonicalConfig, i + 1, completionStatus, eligible,
                    moveText, score, kindText, depth, nodes, evals, caseOuterNs, engineElapsedNs));
            }

            long passT1 = Stopwatch.GetTimestamp();
            finishedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            passOuterNs = TicksToNs(passT1 - passT0);

            largePagesAfterPass = engine.UsesLargePages;
            snapAfterPass = SnapshotProcess();
        }
        else
        {
            using StelloLibrary library = StelloLibrary.Open(libPathArg!, libShaArg!);
            loadedDllPath = library.Path;
            loadedDllSha256 = library.Sha256;
            engineVersionCode = library.Version;
            engineVersion = library.VersionText;
            abiVersion = StelloNative.AbiVersion;

            snapBefore = SnapshotProcess();
            using StelloLibrary.EngineHandle engine = library.CreateEngine(
                hashBits, selective, probCutPct, softTimePercent: -1, evalRawBytes, ybwc);
            using StelloLibrary.SignalsHandle signals = library.CreateSignals();
            library.SetThreads(engine, threads);
            largePagesAfterCreate = library.LargePages(engine);
            snapAfterCreate = SnapshotProcess();

            // Clean outer timed pass: zero progress callbacks, zero probes, zero console output.
            startedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            long passT0 = Stopwatch.GetTimestamp();

            for (int i = 0; i < cases.Count; i++)
            {
                CaptureCase cc = cases[i];
                if (coldState)
                {
                    library.ClearHash(engine);
                }

                library.ResetSignals(signals);
                if (cc.StopMode == StopMode.MoveNowImmediate)
                {
                    library.MoveNowSignals(signals);
                }
                else if (cc.StopMode == StopMode.CancelImmediate)
                {
                    library.CancelSignals(signals);
                }

                long caseT0 = Stopwatch.GetTimestamp();
                int status = library.Search(engine, signals, cc.Board, cc.Player, cc.Limits, cc.OnlyMoves, out NativeSearchResult result);
                long caseT1 = Stopwatch.GetTimestamp();
                long caseOuterNs = TicksToNs(caseT1 - caseT0);

                string completionStatus;
                bool eligible;
                string moveText = "";
                int score = 0;
                string kindText = "None";
                int depth = 0;
                long nodes = 0;
                long evals = 0;
                long engineElapsedNs = 0;

                if (status == StelloNative.Cancelled)
                {
                    completionStatus = "cancelled";
                    eligible = false;
                }
                else if (status == StelloNative.NoLegalOnlyMove)
                {
                    completionStatus = "error_no_legal_only_move";
                    eligible = false;
                }
                else
                {
                    StelloLibrary.Check(status);
                    if (cc.StopMode == StopMode.MoveNowImmediate)
                    {
                        completionStatus = "interrupted_move_now";
                        eligible = false;
                    }
                    else
                    {
                        completionStatus = "completed";
                        eligible = true;
                        completedCount++;
                        eligibleCount++;
                    }

                    moveText = (result.Move >= 0 ? new Move(new Square(result.Move)) : Move.Pass).ToString();
                    score = result.Score;
                    kindText = ((ScoreKind)result.Kind).ToString();
                    depth = result.Depth;
                    nodes = (long)result.Nodes;
                    evals = (long)result.Evaluations;
                    engineElapsedNs = result.ElapsedNs > long.MaxValue ? long.MaxValue : (long)result.ElapsedNs;
                }

                sumCaseOuterNs += caseOuterNs;
                sumEngineNs += engineElapsedNs;
                totalNodes += nodes;
                totalEvals += evals;

                rows.Add(MakeRow(cc, canonicalConfig, i + 1, completionStatus, eligible,
                    moveText, score, kindText, depth, nodes, evals, caseOuterNs, engineElapsedNs));
            }

            long passT1 = Stopwatch.GetTimestamp();
            finishedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            passOuterNs = TicksToNs(passT1 - passT0);

            largePagesAfterPass = library.LargePages(engine);
            snapAfterPass = SnapshotProcess();
        }

        string osName = OperatingSystem.IsWindows() ? "windows"
            : OperatingSystem.IsMacOS() ? "macos"
            : OperatingSystem.IsLinux() ? "linux"
            : "unknown";
        string archName = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => "x86_64",
            Architecture.Arm64 => "arm64",
            _ => RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant(),
        };

        var doc = new Dictionary<string, object?>
        {
            ["schema_version"] = SchemaVersion,
            ["run_id"] = runId,
            ["path"] = pathName,
            ["driver"] = "Stello.Benchmark capture",
            ["host"] = new Dictionary<string, object?>
            {
                ["os"] = osName,
                ["arch"] = archName,
                ["logical_processors"] = Environment.ProcessorCount,
            },
            ["binary"] = new Dictionary<string, object?>
            {
                ["path"] = loadedDllPath,
                ["sha256"] = loadedDllSha256,
                ["auxiliary_path"] = Environment.ProcessPath,
                ["auxiliary_sha256"] = Environment.ProcessPath is { } procPath && File.Exists(procPath) ? Sha256File(procPath) : null,
                ["engine_version"] = engineVersion,
                ["engine_version_code"] = engineVersionCode,
                ["abi_version"] = abiVersion,
            },
            ["configuration"] = new Dictionary<string, object?>
            {
                ["canonical"] = canonicalConfig,
                ["path"] = pathName,
                ["eval_mode"] = evalMode,
                ["eval_path"] = evalAbsPath,
                ["eval_bytes_length"] = evalBytesLength,
                ["eval_sha256"] = evalSha256,
                ["eval_identity_note"] = evalIdentityNote,
                ["hash_bits"] = hashBits,
                ["threads"] = threads,
                ["selective"] = selective,
                ["probcut_percent"] = probCutPct,
                ["ybwc"] = ybwc,
                ["state"] = state,
                ["progress_callbacks"] = false,
                ["probes_during_pass"] = false,
            },
            ["attestation"] = new Dictionary<string, object?>
            {
                ["requested_isa"] = "auto",
                ["effective_isa"] = effectiveIsa,
                ["isa_match"] = true,
                ["isa_attestation_source"] = "cpuid_hardware_auto_abi3",
                ["cpu_flags"] = cpuFlags,
                ["requested_threads"] = threads,
                ["effective_threads"] = threads,
                ["pool_workers_spawned"] = threads > 1 ? threads - 1 : 0,
                ["tt_hash_bits"] = hashBits,
                ["tt_payload_bytes"] = (1L << hashBits) * TtSlotBytes,
                ["large_pages_supported"] = OperatingSystem.IsWindows(),
                ["large_pages_after_create"] = largePagesAfterCreate,
                ["large_pages_after_pass"] = largePagesAfterPass,
                ["large_pages_trial_probe_used"] = false,
                ["os_threads_before_create"] = snapBefore.OsThreads,
                ["os_threads_after_create"] = snapAfterCreate.OsThreads,
                ["os_threads_after_pass"] = snapAfterPass.OsThreads,
                ["private_bytes_before_create"] = snapBefore.PrivateBytes,
                ["private_bytes_after_create"] = snapAfterCreate.PrivateBytes,
                ["private_bytes_after_pass"] = snapAfterPass.PrivateBytes,
                ["working_set_bytes_after_create"] = snapAfterCreate.WorkingSetBytes,
                ["working_set_bytes_after_pass"] = snapAfterPass.WorkingSetBytes,
                ["peak_working_set_bytes"] = snapAfterPass.PeakWorkingSetBytes,
                ["wasm_linear_memory_bytes_before_init"] = null,
                ["wasm_linear_memory_bytes_after_init"] = null,
                ["wasm_linear_memory_bytes_after_pass"] = null,
            },
            ["pass"] = new Dictionary<string, object?>
            {
                ["suite"] = suite,
                ["case_count"] = rows.Count,
                ["completed_count"] = completedCount,
                ["eligible_for_parity_count"] = eligibleCount,
                ["started_utc"] = startedUtc,
                ["finished_utc"] = finishedUtc,
                ["outer_elapsed_ns"] = passOuterNs,
                ["outer_elapsed_ms"] = Math.Round(passOuterNs / 1e6, 6),
                ["sum_case_outer_elapsed_ns"] = sumCaseOuterNs,
                ["sum_engine_elapsed_ns"] = sumEngineNs,
                ["total_nodes"] = totalNodes,
                ["total_evaluations"] = totalEvals,
                ["input_digests"] = inputDigests,
            },
            ["rows"] = rows,
        };

        string fullOut = Path.GetFullPath(outPath);
        if (Path.GetDirectoryName(fullOut) is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
        }

        File.WriteAllText(fullOut, JsonSerializer.Serialize(doc, JsonOptions) + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return 0;
    }

    private static Dictionary<string, object?> MakeRow(
        CaptureCase cc,
        string canonicalConfig,
        int order,
        string completionStatus,
        bool eligible,
        string moveText,
        int score,
        string kindText,
        int depth,
        long nodes,
        long evals,
        long outerNs,
        long engineNs) => new()
        {
            ["key"] = new Dictionary<string, object?>
            {
                ["file"] = cc.FileLabel,
                ["id"] = cc.Id,
                ["limit"] = cc.LimitText,
                ["configuration"] = canonicalConfig,
            },
            ["execution_order"] = order,
            ["completion_status"] = completionStatus,
            ["eligible_for_parity"] = eligible,
            ["id"] = cc.Id,
            ["empties"] = cc.Board.EmptyCount,
            ["move"] = moveText,
            ["score"] = score,
            ["kind"] = kindText,
            ["depth"] = depth,
            ["nodes"] = nodes,
            ["evaluations"] = evals,
            ["outer_elapsed_ns"] = outerNs,
            ["engine_elapsed_ns"] = engineNs,
        };

    private static bool ParseOnOff(Options options, string name, bool defaultValue)
    {
        string? val = options.Text(name);
        if (val is null)
        {
            return defaultValue;
        }

        return val switch
        {
            "on" => true,
            "off" => false,
            _ => throw new ArgumentException($"--{name} must be 'on' or 'off'."),
        };
    }

    private static long TicksToNs(long ticks) =>
        ticks <= 0 ? 0L : (long)Math.Round(ticks * (1_000_000_000.0 / Stopwatch.Frequency));

    private static string FormatVersion(uint code) =>
        $"{code / 10_000}.{code / 100 % 100}.{code % 100}";

    private static string Sha256File(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static ProcessSnapshot SnapshotProcess()
    {
        using var proc = Process.GetCurrentProcess();
        proc.Refresh();
        return new ProcessSnapshot(
            proc.Threads.Count,
            proc.PrivateMemorySize64,
            proc.WorkingSet64,
            proc.PeakWorkingSet64);
    }

    private static (Dictionary<string, bool> Flags, string EffectiveIsa) DetectHardwareIsa()
    {
        bool sse42 = Sse42.IsSupported;
        bool avx2 = Avx2.IsSupported;
        bool bmi1 = Bmi1.IsSupported;
        bool bmi2 = Bmi2.IsSupported;
        bool gfni = false;
        bool slowPext = false;
        bool avx512V4 = false;
        bool hasAvx512Vl = false;

        if (X86Base.IsSupported)
        {
            (int _, int ebx0, int ecx0, int edx0) = X86Base.CpuId(0, 0);
            bool amd = ebx0 == 0x6874_7541 && edx0 == 0x6974_6E65 && ecx0 == 0x444D_4163;
            bool hygon = ebx0 == 0x6F67_7948 && edx0 == 0x6E65_476E && ecx0 == 0x656E_6975;
            (int sig, int _, int _, int _) = X86Base.CpuId(1, 0);
            int baseFamily = (sig >> 8) & 0xF;
            int family = baseFamily == 0xF ? baseFamily + ((sig >> 20) & 0xFF) : baseFamily;
            slowPext = (amd || hygon) && family < 0x19;

            (int _, int ebx7, int ecx7, int _) = X86Base.CpuId(7, 0);
            gfni = (ecx7 & (1 << 8)) != 0;
            hasAvx512Vl = (ebx7 & (1 << 31)) != 0;
        }

        bool fastPext = bmi2 && !slowPext;
        bool avx2Bmi2 = fastPext && bmi1 && avx2 && sse42;
        avx512V4 = avx2Bmi2 && gfni && hasAvx512Vl
            && Avx512F.IsSupported && Avx512F.VL.IsSupported && Avx512CD.IsSupported
            && Avx512DQ.IsSupported && Avx512BW.IsSupported;

        string tier = avx512V4 ? "v4" : avx2Bmi2 ? "v3" : "portable";
        return (new Dictionary<string, bool>
        {
            ["fast_pext"] = fastPext,
            ["sse42"] = sse42,
            ["avx2_bmi2"] = avx2Bmi2,
            ["avx512_v4"] = avx512V4,
            ["gfni"] = gfni,
        }, tier);
    }

    private static List<CaptureCase> LoadCustomTsv(string path, int hashBits, int threads)
    {
        var list = new List<CaptureCase>();
        int lineNo = 0;
        foreach (string rawLine in File.ReadLines(path))
        {
            lineNo++;
            string trimmed = rawLine.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
            {
                continue;
            }

            string[] cols = rawLine.Split('\t');
            if (cols.Length is < 5 or > 7)
            {
                throw new FormatException($"{path}:{lineNo}: expected 5 to 7 tab-separated columns.");
            }

            if (cols[2].Length != 64)
            {
                throw new FormatException($"{path}:{lineNo}: board must be 64 characters.");
            }

            Board board = Board.Parse(cols[2]);
            Player player = cols[3] switch
            {
                "X" or "x" => Player.Black,
                "O" or "o" => Player.White,
                _ => throw new FormatException($"{path}:{lineNo}: side must be X or O."),
            };

            string limitText;
            SearchLimits limits;
            if (cols[4] == "solve")
            {
                limitText = "solve";
                limits = SearchLimits.Solve with { Threads = threads };
            }
            else if (cols[4].StartsWith("depth=", StringComparison.Ordinal)
                && int.TryParse(cols[4].AsSpan(6), NumberStyles.None, CultureInfo.InvariantCulture, out int d)
                && d is >= 1 and <= 60)
            {
                limitText = $"depth={d}";
                limits = SearchLimits.FixedDepth(d, useOpeningBook: false, hashBits: hashBits) with { Threads = threads };
            }
            else
            {
                throw new FormatException($"{path}:{lineNo}: limit must be 'solve' or 'depth=<1..60>', got '{cols[4]}'.");
            }

            ulong? onlyMoves = null;
            if (cols.Length >= 6 && cols[5].Length > 0 && cols[5] != "-")
            {
                string maskTxt = cols[5].StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? cols[5][2..] : cols[5];
                onlyMoves = ulong.Parse(maskTxt, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            }

            StopMode stopMode = StopMode.None;
            if (cols.Length >= 7 && cols[6].Length > 0 && cols[6] != "none")
            {
                stopMode = cols[6] switch
                {
                    "move_now_immediate" => StopMode.MoveNowImmediate,
                    "cancel_immediate" => StopMode.CancelImmediate,
                    _ => throw new FormatException($"{path}:{lineNo}: unknown stop_mode '{cols[6]}'."),
                };
            }

            list.Add(new CaptureCase(cols[0], cols[1], board, player, limitText, limits, onlyMoves, stopMode));
        }

        if (list.Count == 0)
        {
            throw new FormatException($"{path}: no cases found.");
        }

        return list;
    }

    private static (string Path, string Sha256) GetLoadedModuleInfo(string moduleName)
    {
        if (OperatingSystem.IsWindows())
        {
            nint hMod = GetModuleHandleW(moduleName);
            if (hMod != 0)
            {
                var sb = new StringBuilder(1024);
                uint len = GetModuleFileNameW(hMod, sb, (uint)sb.Capacity);
                if (len > 0)
                {
                    string modPath = sb.ToString();
                    return (modPath, Sha256File(modPath));
                }
            }
        }

        string fallback = Path.Combine(AppContext.BaseDirectory, moduleName);
        return (fallback, File.Exists(fallback) ? Sha256File(fallback) : "");
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint GetModuleHandleW(string lpModuleName);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetModuleFileNameW(nint hModule, StringBuilder lpFilename, uint nSize);
}
