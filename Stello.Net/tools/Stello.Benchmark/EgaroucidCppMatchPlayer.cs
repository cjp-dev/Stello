// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Globalization;
using Stello.Egaroucid;
using Stello.Engine;
using Board = Stello.Engine.Board;
using EgaroucidBoard = Stello.Egaroucid.Board;
using SearchResult = Stello.Engine.SearchResult;

namespace Stello.Benchmark;

/// <summary>Native C++ Egaroucid release supported by <c>Egaroucid.Runner</c>.</summary>
internal enum EgaroucidCppVersion
{
    /// <summary>Egaroucid 7.8.4 (<c>Egaroucid-main 7.8.2</c>, <c>egaroucid-runner</c>).</summary>
    V78,

    /// <summary>Egaroucid 8.0.0 (<c>Egaroucid-main</c>, <c>egaroucid8-runner</c>).</summary>
    V80,
}

/// <summary>
/// Native C++ Egaroucid (7.8.4 in <c>Egaroucid-main 7.8.2</c> or 8.0.0 in <c>Egaroucid-main</c> via
/// <c>Egaroucid.Runner</c>) as a persistent per-worker subprocess <see cref="IMatchPlayer"/>.
/// </summary>
internal sealed class EgaroucidCppMatchPlayer : IMatchPlayer, IDisposable
{
    public const int DefaultHashBits = MatchCommands.EgaroucidDefaultTableBits;
    public const int DefaultHashBitsV80 = MatchCommands.Egaroucid8DefaultTableBits;
    public const string RunnerEnvV78 = "EGAROUCID_RUNNER";
    public const string RunnerEnvV80 = "EGAROUCID8_RUNNER";
    public const string ResourcesEnvV80 = "EGAROUCID8_RESOURCES";

    private static readonly double[] SelectivityPercentageV78 = [74, 88, 93, 98, 99, 99.9, 100];
    private static readonly double[] SelectivityPercentageV80 = [74, 88, 93, 98, 99, 99.9, 99.99, 100];
    private static readonly string[] RequiredFilesV80 =
    [
        "eval.egev2",
        "nnue.egnn",
        "nnue_mpc.egnh",
        "offset0_16.egev2",
        "decay_half16.egev2",
        "eval_move_ordering_end.egev",
    ];

    private readonly EgaroucidCppVersion _version;
    private readonly int _hashBits;
    private readonly string _runnerName;
    private readonly string _runnerPath;
    private readonly string _resourceDir;
    private readonly List<string> _stderrTail = [];
    private readonly Lock _stderrLock = new();

    private Process? _process;
    private int _threads;
    private bool _disposed;

    public EgaroucidCppMatchPlayer(int hashBits = DefaultHashBits, int threads = 1, EgaroucidCppVersion version = EgaroucidCppVersion.V78)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(hashBits, 10);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(hashBits, 27);
        ArgumentOutOfRangeException.ThrowIfLessThan(threads, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(threads, SearchLimits.MaxThreads);

        _version = version;
        _hashBits = hashBits;
        _threads = threads;
        _runnerName = version == EgaroucidCppVersion.V80 ? "egaroucid8-runner" : "egaroucid-runner";
        _runnerPath = ResolveRunnerExecutable(version);
        _resourceDir = ResolveResourceDirectory(version);
        StartProcess();
    }

    public EgaroucidCppVersion Version => _version;
    public string RunnerPath => _runnerPath;
    public string ResourceDir => _resourceDir;

    public static string? FindRunnerExecutable(EgaroucidCppVersion version = EgaroucidCppVersion.V78)
    {
        string envName = version == EgaroucidCppVersion.V80 ? RunnerEnvV80 : RunnerEnvV78;
        string? fromEnv = Environment.GetEnvironmentVariable(envName);
        if (!string.IsNullOrWhiteSpace(fromEnv))
        {
            string full = Path.GetFullPath(fromEnv);
            return File.Exists(full) ? full : null;
        }

        string baseName = version == EgaroucidCppVersion.V80 ? "egaroucid8-runner" : "egaroucid-runner";
        string file = OperatingSystem.IsWindows() ? baseName + ".exe" : baseName;
        string candidate = Path.Combine(Program.RepositoryFolder(), "Stello.Net", "tools", "Egaroucid.Runner", "bin", file);
        return File.Exists(candidate) ? candidate : null;
    }

    public static string ResolveRunnerExecutable(EgaroucidCppVersion version = EgaroucidCppVersion.V78) =>
        FindRunnerExecutable(version) ?? throw new ArgumentException(
            version == EgaroucidCppVersion.V80
                ? $"Could not find egaroucid8-runner executable for engine=egaroucid8-cpp. Run Stello.Net/tools/Egaroucid.Runner/build.cmd v8 (or set {RunnerEnvV80})."
                : $"Could not find egaroucid-runner executable for engine=egaroucid-cpp. Run Stello.Net/tools/Egaroucid.Runner/build.cmd v7 (or set {RunnerEnvV78}).");

    public static bool IsV80ResourceDirectory(string directory) =>
        Directory.Exists(directory) && RequiredFilesV80.All(f => File.Exists(Path.Combine(directory, f)));

    public static string? FindResourceDirectory(EgaroucidCppVersion version = EgaroucidCppVersion.V78)
    {
        if (version == EgaroucidCppVersion.V78)
        {
            return EgaroucidResources.FindDirectory();
        }

        string? fromEnv = Environment.GetEnvironmentVariable(ResourcesEnvV80);
        if (!string.IsNullOrEmpty(fromEnv))
        {
            return IsV80ResourceDirectory(fromEnv) ? Path.GetFullPath(fromEnv) : null;
        }

        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            string candidate = Path.Combine(directory.FullName, "Egaroucid-main", "bin", "resources");
            if (IsV80ResourceDirectory(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    public static string ResolveResourceDirectory(EgaroucidCppVersion version = EgaroucidCppVersion.V78) =>
        FindResourceDirectory(version) ?? throw new ArgumentException(
            version == EgaroucidCppVersion.V80
                ? $"Egaroucid 8.0.0 resources were not found (requires {string.Join(", ", RequiredFilesV80)}). Put Egaroucid 8.0.0 in <repo>/Egaroucid-main or set {ResourcesEnvV80}."
                : $"Egaroucid 7.8 resources were not found (must not contain nnue.egnn). Put Egaroucid 7.8 in <repo>/Egaroucid-main 7.8.2 or set {EgaroucidResources.EnvironmentVariable}.");

    public static (int Index, double Percentage) MapMpcLevel(EgaroucidCppVersion version, string text)
    {
        double[] table = version == EgaroucidCppVersion.V80 ? SelectivityPercentageV80 : SelectivityPercentageV78;
        string[] names = table.Select(p => p.ToString(CultureInfo.InvariantCulture)).ToArray();
        int idx = Array.IndexOf(names, text);
        if (idx >= 0)
        {
            return (idx, table[idx]);
        }

        throw new ArgumentException($"--mpc must be one of {string.Join(", ", names)} for Egaroucid {(version == EgaroucidCppVersion.V80 ? "8.0.0" : "7.8.4")}.");
    }

    public void NewGame()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        EnsureRunning();
        SendCommand(_process!, "clear", "ok");
    }

    public SearchResult ChooseMove(Board board, Player player, SearchLimits limits, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (limits.Threads != _threads)
        {
            _threads = limits.Threads;
            StopProcess();
        }

        EnsureRunning();
        string mode = limits.Mode switch
        {
            TimeControlMode.TimePerMove => string.Create(CultureInfo.InvariantCulture, $"movetime {Math.Max(1L, (long)Math.Round(limits.Time.TotalMilliseconds))}"),
            TimeControlMode.TimePerGame => string.Create(CultureInfo.InvariantCulture, $"gametime {Math.Max(1L, (long)Math.Round(limits.Time.TotalMilliseconds))}"),
            TimeControlMode.FixedDepth => string.Create(CultureInfo.InvariantCulture, $"level {limits.Depth}"),
            _ => "solve",
        };
        return ExecuteSearch(board, player, mode, cancellationToken);
    }

    public SearchResult SearchDepth(Board board, Player player, int depth, int mpcIndex, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        EnsureRunning();
        return ExecuteSearch(board, player, string.Create(CultureInfo.InvariantCulture, $"depth {depth} {mpcIndex}"), cancellationToken);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopProcess();
    }

    internal static SearchResult ParseResult(string line, Board board, Player player, TimeSpan elapsed, string runnerName = "egaroucid-runner")
    {
        string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 14 ||
            parts[0] != "bestmove" || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int policy) ||
            parts[2] != "score" || !int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int score) ||
            parts[4] != "depth" || !int.TryParse(parts[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out int depth) ||
            parts[6] != "prob" || !double.TryParse(parts[7], NumberStyles.Float, CultureInfo.InvariantCulture, out double prob) ||
            parts[8] != "end" || !int.TryParse(parts[9], NumberStyles.Integer, CultureInfo.InvariantCulture, out int isEnd) ||
            parts[10] != "nodes" || !long.TryParse(parts[11], NumberStyles.Integer, CultureInfo.InvariantCulture, out long nodes))
        {
            throw new InvalidOperationException($"Unexpected {runnerName} response: {line}");
        }

        if (!double.IsFinite(prob) || prob < 0.0 || prob > 100.0)
        {
            throw new InvalidOperationException($"{runnerName} returned invalid selectivity probability {parts[7]}: {line}");
        }

        if (policy is < 0 or >= Common.HW2)
        {
            throw new InvalidOperationException($"{runnerName} returned invalid move index {policy}.");
        }

        Square square = EgaroucidPlayer.ToSquare(policy);
        if (!board.IsLegal(player, square))
        {
            throw new InvalidOperationException($"{runnerName} returned illegal move {square} (policy {policy}).");
        }

        ScoreKind kind = isEnd != 0 && prob == 100.0 ? ScoreKind.Exact : ScoreKind.Heuristic;
        return new SearchResult(new Move(square), score, kind, Math.Max(0, depth), nodes, 0, elapsed);
    }

    internal static void VerifyReadyHandshake(string line, EgaroucidCppVersion version, string runnerName)
    {
        string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || parts[0] != "ready")
        {
            throw new InvalidOperationException($"{runnerName} returned unexpected ready line: \"{line}\".");
        }

        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string part in parts[1..])
        {
            int eq = part.IndexOf('=');
            if (eq > 0 && eq < part.Length - 1)
            {
                fields[part[..eq]] = part[(eq + 1)..];
            }
        }

        string expectedEngine = version == EgaroucidCppVersion.V80 ? "8.0" : "7.8";
        string expectedMpc100 = version == EgaroucidCppVersion.V80 ? "7" : "6";
        string expectedNnue = version == EgaroucidCppVersion.V80 ? "1" : "0";
        if (!fields.TryGetValue("engine", out string? engine) || engine != expectedEngine ||
            !fields.TryGetValue("mpc100", out string? mpc100) || mpc100 != expectedMpc100 ||
            !fields.TryGetValue("nnue", out string? nnue) || nnue != expectedNnue)
        {
            throw new InvalidOperationException(
                $"{runnerName} identity mismatch: expected engine={expectedEngine} mpc100={expectedMpc100} nnue={expectedNnue}, got \"{line}\".");
        }
    }

    private SearchResult ExecuteSearch(Board board, Player player, string modeAndArgs, CancellationToken cancellationToken)
    {
        Process process = _process!;
        EgaroucidBoard eb = EgaroucidPlayer.ToEgaroucid(board, player);
        using CancellationTokenRegistration cancelReg = cancellationToken.Register(KillQuietly);
        try
        {
            long started = Stopwatch.GetTimestamp();
            string command = string.Create(CultureInfo.InvariantCulture, $"go {eb.Player:x16} {eb.Opponent:x16} {modeAndArgs}");
            process.StandardInput.WriteLine(command);
            process.StandardInput.Flush();

            string? line = process.StandardOutput.ReadLine();
            TimeSpan elapsed = Stopwatch.GetElapsedTime(started);
            if (line is null)
            {
                cancellationToken.ThrowIfCancellationRequested();
                throw new InvalidOperationException($"{_runnerName} exited unexpectedly during search.{StderrSummary()}");
            }

            return ParseResult(line, board, player, elapsed, _runnerName);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
    }

    private void StartProcess()
    {
        var psi = new ProcessStartInfo
        {
            FileName = _runnerPath,
            WorkingDirectory = Path.GetDirectoryName(_runnerPath) ?? Program.RepositoryFolder(),
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        var process = new Process { StartInfo = psi };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                lock (_stderrLock)
                {
                    if (_stderrTail.Count >= 20)
                    {
                        _stderrTail.RemoveAt(0);
                    }

                    _stderrTail.Add(e.Data);
                }
            }
        };

        if (!process.Start())
        {
            process.Dispose();
            throw new InvalidOperationException($"Failed to start {_runnerName} process: {_runnerPath}");
        }

        process.BeginErrorReadLine();
        _process = process;
        string ready = SendCommandAndRead(process, string.Create(CultureInfo.InvariantCulture, $"init {_threads} {_hashBits} {_resourceDir}"));
        try
        {
            VerifyReadyHandshake(ready, _version, _runnerName);
        }
        catch
        {
            StopProcess();
            throw;
        }
    }

    private void EnsureRunning()
    {
        if (_process is null || _process.HasExited)
        {
            _process?.Dispose();
            _process = null;
            StartProcess();
        }
    }

    private void StopProcess()
    {
        Process? process = _process;
        _process = null;
        if (process is null)
        {
            return;
        }

        try
        {
            if (!process.HasExited)
            {
                try
                {
                    process.StandardInput.WriteLine("quit");
                    process.StandardInput.Flush();
                    if (!process.WaitForExit(1000))
                    {
                        process.Kill(entireProcessTree: true);
                        process.WaitForExit(1000);
                    }
                }
                catch
                {
                    try { process.Kill(entireProcessTree: true); } catch { }
                }
            }
        }
        finally
        {
            process.Dispose();
        }
    }

    private string SendCommandAndRead(Process process, string command)
    {
        process.StandardInput.WriteLine(command);
        process.StandardInput.Flush();
        string? line = process.StandardOutput.ReadLine();
        if (line is null)
        {
            throw new InvalidOperationException($"{_runnerName} failed on \"{command}\" (got \"<eof>\").{StderrSummary()}");
        }

        return line.Trim();
    }

    private void SendCommand(Process process, string command, string expected)
    {
        string line = SendCommandAndRead(process, command);
        if (line != expected)
        {
            throw new InvalidOperationException($"{_runnerName} failed on \"{command}\" (got \"{line}\").{StderrSummary()}");
        }
    }

    private void KillQuietly()
    {
        try
        {
            if (_process is { HasExited: false } p)
            {
                p.Kill(entireProcessTree: true);
            }
        }
        catch
        {
        }
    }

    private string StderrSummary()
    {
        lock (_stderrLock)
        {
            return _stderrTail.Count == 0 ? "" : $" Stderr: {string.Join(" | ", _stderrTail)}";
        }
    }
}
