// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using Stello.Engine;

namespace Stello.Benchmark;

internal enum GtpEngineKind
{
    Kuroobi,
    NeuralReversi,
}

internal sealed record GtpEngineOptions(
    GtpEngineKind Kind,
    string ExecutablePath,
    int Threads,
    int HashSizeMb = 32,
    string? EvalPath = null,
    string? EndgamePath = null,
    int FixedDepth = 60,
    int SolveEmpties = 20,
    int? TimePerMoveMs = null,
    bool Selective = true,
    IReadOnlyList<string>? CustomArguments = null);

/// <summary>
/// Maps start-position boards (and their 1-ply legal continuations) back to their exact move history from
/// <see cref="Board.Initial"/> so GTP engines without <c>setboard</c> (Kuroobi) can replay any start line.
/// </summary>
internal static class StartLineRegistry
{
    private static readonly ConcurrentDictionary<(Board Board, Player Player), (Player Player, Square? Move)[]> Lines = new();

    public static void RegisterRange(IEnumerable<string> startLines)
    {
        foreach (string line in startLines)
        {
            Register(line);
        }
    }

    public static void Register(string startLine)
    {
        Board board = Board.Initial;
        Player player = Player.Black;
        var history = new List<(Player Player, Square? Move)>(startLine.Length / 2 + 2);

        for (int i = 0; i < startLine.Length; i += 2)
        {
            while (!board.HasLegalMove(player) && board.HasLegalMove(player.Opponent()))
            {
                history.Add((player, null));
                player = player.Opponent();
            }

            Square sq = Square.Parse(startLine.Substring(i, 2));
            history.Add((player, sq));
            board = board.Play(player, sq);
            player = player.Opponent();
        }

        while (!board.HasLegalMove(player) && !board.IsGameOver)
        {
            history.Add((player, null));
            player = player.Opponent();
        }

        (Player Player, Square? Move)[] baseSeq = history.ToArray();
        Lines[(board, player)] = baseSeq;

        // Register 1-ply replies as well so Side B can sync immediately after Side A's first move from the start.
        foreach (Square reply in Square.InMask(board.LegalMoves(player)))
        {
            Board nextBoard = board.Play(player, reply);
            Player nextPlayer = player.Opponent();
            var childHistory = new List<(Player Player, Square? Move)>(baseSeq.Length + 2);
            childHistory.AddRange(baseSeq);
            childHistory.Add((player, reply));
            Lines.TryAdd((nextBoard, nextPlayer), childHistory.ToArray());

            while (!nextBoard.HasLegalMove(nextPlayer) && !nextBoard.IsGameOver)
            {
                childHistory.Add((nextPlayer, null));
                nextPlayer = nextPlayer.Opponent();
                Lines.TryAdd((nextBoard, nextPlayer), childHistory.ToArray());
            }
        }
    }

    public static bool TryGetMoves(Board board, Player player, out (Player Player, Square? Move)[]? moves) =>
        Lines.TryGetValue((board, player), out moves);

    public static void Clear() => Lines.Clear();
}

/// <summary>
/// Shared GTP v2 subprocess <see cref="IMatchPlayer"/> for Kuroobi (<c>kuroobi-gtp</c>) and
/// neural-reversi (<c>cli gtp</c>). Always runs with opening books disabled.
/// </summary>
internal sealed class GtpMatchPlayer : IMatchPlayer, IDisposable
{
    public const int DefaultNeuralReversiHashBits = 21;
    public const int DefaultNeuralReversiHashMb = 32;
    public const int DefaultKuroobiMidHashBits = 22;
    public const int DefaultKuroobiSolverHashBits = 22;
    public const int DefaultKuroobiTotalHashMb = 192; // 64 MiB midgame (2^22 * 16 B) + 128 MiB solver (2^22 * 32 B)

    private readonly GtpEngineOptions _options;
    private readonly List<string> _stderrTail = [];
    private readonly Lock _stderrLock = new();

    private Process? _process;
    private bool _synced;
    private bool _sentTimeSettings;
    private int _sentTimePerMoveSec;
    private int _sentMainGameSec;
    private Board _board;
    private Player _player;
    private bool _disposed;

    public GtpMatchPlayer(GtpEngineOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.Threads, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.Threads, SearchLimits.MaxThreads);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.SolveEmpties, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.SolveEmpties, 60);

        if (options.Kind == GtpEngineKind.Kuroobi && options.CustomArguments is null)
        {
            ValidateReadableFile(options.EvalPath, "Kuroobi eval.zst");
            ValidateReadableFile(options.EndgamePath, "Kuroobi endgame.zst");
        }

        if (string.IsNullOrWhiteSpace(options.ExecutablePath) || !File.Exists(options.ExecutablePath))
        {
            throw new ArgumentException($"GTP engine executable does not exist: {options.ExecutablePath}");
        }

        _options = options;
        StartProcess();
    }

    public static string? FindExecutable(GtpEngineKind kind)
    {
        string envVar = kind == GtpEngineKind.Kuroobi ? "KUROOBI_GTP_BIN" : "NEURAL_REVERSI_BIN";
        string? fromEnv = Environment.GetEnvironmentVariable(envVar);
        if (!string.IsNullOrWhiteSpace(fromEnv))
        {
            string full = Path.GetFullPath(fromEnv);
            return File.Exists(full) ? full : null;
        }

        string repo = Program.RepositoryFolder();
        string exe = OperatingSystem.IsWindows() ? ".exe" : "";
        string candidate = kind == GtpEngineKind.Kuroobi
            ? Path.Combine(repo, "kuroobi-main", "target", "release", $"kuroobi-gtp{exe}")
            : Path.Combine(repo, "neural-reversi-main", "target", "release", $"cli{exe}");
        return File.Exists(candidate) ? candidate : null;
    }

    public static string ResolveExecutable(GtpEngineKind kind) =>
        FindExecutable(kind) ?? throw new ArgumentException(
            kind == GtpEngineKind.Kuroobi
                ? "Could not find kuroobi-gtp executable for engine=kuroobi. Build kuroobi-main with " +
                  "`cargo build --release --bin kuroobi-gtp` (or set KUROOBI_GTP_BIN)."
                : "Could not find neural-reversi cli executable for engine=neural-reversi. Build neural-reversi-main with " +
                  "`cargo build --release -p cli` (or set NEURAL_REVERSI_BIN).");

    public static (string EvalPath, string EndgamePath) ResolveKuroobiWeights()
    {
        string repo = Program.RepositoryFolder();
        string evalEnv = Environment.GetEnvironmentVariable("KUROOBI_EVAL") ?? "";
        string endgameEnv = Environment.GetEnvironmentVariable("KUROOBI_ENDGAME") ?? "";
        string evalPath = !string.IsNullOrWhiteSpace(evalEnv)
            ? Path.GetFullPath(evalEnv)
            : Path.Combine(repo, "kuroobi-main", "weights", "eval.zst");
        string endgamePath = !string.IsNullOrWhiteSpace(endgameEnv)
            ? Path.GetFullPath(endgameEnv)
            : Path.Combine(repo, "kuroobi-main", "weights", "endgame.zst");

        return (
            ValidateReadableFile(evalPath, "Kuroobi eval.zst"),
            ValidateReadableFile(endgamePath, "Kuroobi endgame.zst"));
    }

    public static (string? EvalPath, string? EndgamePath) FindNeuralReversiWeightFiles()
    {
        string repo = Program.RepositoryFolder();
        string main = Path.Combine(repo, "neural-reversi-main", "eval-e6bbc4f6.zst");
        string small = Path.Combine(repo, "neural-reversi-main", "eval_sm-e6bbc4f6.zst");
        return (File.Exists(main) ? main : null, File.Exists(small) ? small : null);
    }

    public static int HashBitsToMb(int hashBits)
    {
        if (hashBits is < 16 or > 26)
        {
            throw new ArgumentException($"hash-bits for engine=neural-reversi must be between 16 (1 MB) and 26 (1024 MB), not {hashBits}.");
        }

        return 1 << (hashBits - 16);
    }

    public static string ValidateReadableFile(string? path, string label)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException($"{label} path is empty.");
        }

        string full = Path.GetFullPath(path);
        if (!File.Exists(full))
        {
            throw new ArgumentException($"{label} file is missing at {full}.");
        }

        long length = new FileInfo(full).Length;
        if (length == 0)
        {
            throw new ArgumentException($"{label} file at {full} is empty.");
        }

        try
        {
            using FileStream stream = File.OpenRead(full);
            Span<byte> probe = stackalloc byte[1];
            _ = stream.Read(probe);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ArgumentException($"{label} file at {full} is not readable: {ex.Message}", ex);
        }

        return full;
    }

    public static string[] BuildArguments(GtpEngineOptions options)
    {
        if (options.CustomArguments is not null)
        {
            return [.. options.CustomArguments];
        }

        if (options.Kind == GtpEngineKind.Kuroobi)
        {
            var args = new List<string>
            {
                "--no-book",
                "-t", options.Threads.ToString(CultureInfo.InvariantCulture),
                "-l", options.FixedDepth.ToString(CultureInfo.InvariantCulture),
                "--solve-empties", options.SolveEmpties.ToString(CultureInfo.InvariantCulture),
            };
            if (!options.Selective)
            {
                args.Add("--no-mpc");
            }

            if (options.TimePerMoveMs is int timeMs && timeMs > 0)
            {
                args.Add("--time-ms");
                args.Add(timeMs.ToString(CultureInfo.InvariantCulture));
            }

            if (!string.IsNullOrWhiteSpace(options.EvalPath))
            {
                args.Add("--eval");
                args.Add(options.EvalPath);
            }

            if (!string.IsNullOrWhiteSpace(options.EndgamePath))
            {
                args.Add("--endgame");
                args.Add(options.EndgamePath);
            }

            return [.. args];
        }
        else
        {
            var args = new List<string>
            {
                "gtp",
                "--threads", options.Threads.ToString(CultureInfo.InvariantCulture),
                "--hash-size", options.HashSizeMb.ToString(CultureInfo.InvariantCulture),
            };
            if (!string.IsNullOrWhiteSpace(options.EvalPath))
            {
                args.Add("--eval-file");
                args.Add(options.EvalPath);
            }

            if (!string.IsNullOrWhiteSpace(options.EndgamePath))
            {
                args.Add("--eval-sm-file");
                args.Add(options.EndgamePath);
            }

            return [.. args];
        }
    }

    /// <summary>
    /// Formats a position for neural-reversi's <c>setboard &lt;64-chars&gt; &lt;b|w&gt;</c> command
    /// (<c>X</c> = Black, <c>O</c> = White, <c>-</c> = empty, A1..H8 row-major).
    /// </summary>
    public static string ToSetboardString(Board board, Player toMove)
    {
        Span<char> chars = stackalloc char[64];
        for (int i = 0; i < 64; i++)
        {
            ulong bit = 1UL << i;
            chars[i] = (board.Black & bit) != 0 ? 'X'
                : (board.White & bit) != 0 ? 'O'
                : '-';
        }

        string side = toMove == Player.Black ? "b" : "w";
        return $"{new string(chars)} {side}";
    }

    public static bool TryFindMoveSequence(
        Board current,
        Player currentPlayer,
        Board target,
        Player targetPlayer,
        List<(Player Player, Square? Move)> moves,
        int maxPlies,
        bool requireTargetPlayerPass = false)
    {
        if (current == target && currentPlayer == targetPlayer)
        {
            return true;
        }

        if (maxPlies <= 0)
        {
            return false;
        }

        ulong currentAll = current.Black | current.White;
        ulong targetAll = target.Black | target.White;
        if ((targetAll & currentAll) != currentAll)
        {
            return false;
        }

        ulong added = targetAll & ~currentAll;
        if (BitOperations.PopCount(added) > maxPlies)
        {
            return false;
        }

        if (!current.HasLegalMove(currentPlayer))
        {
            if (!current.HasLegalMove(currentPlayer.Opponent()))
            {
                return false;
            }

            moves.Add((currentPlayer, null));
            if (TryFindMoveSequence(current, currentPlayer.Opponent(), target, targetPlayer, moves, maxPlies - 1, requireTargetPlayerPass))
            {
                return true;
            }

            moves.RemoveAt(moves.Count - 1);
            return false;
        }

        if (requireTargetPlayerPass && currentPlayer == targetPlayer)
        {
            return false;
        }

        ulong candidates = current.LegalMoves(currentPlayer) & added;
        foreach (Square sq in Square.InMask(candidates))
        {
            Board next = current.Play(currentPlayer, sq);
            moves.Add((currentPlayer, sq));
            if (TryFindMoveSequence(next, currentPlayer.Opponent(), target, targetPlayer, moves, maxPlies - 1, requireTargetPlayerPass))
            {
                return true;
            }

            moves.RemoveAt(moves.Count - 1);
        }

        return false;
    }

    public void NewGame()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _synced = false;
        _sentTimeSettings = false;
        _sentTimePerMoveSec = 0;
        _sentMainGameSec = 0;
    }

    public SearchResult ChooseMove(Board board, Player player, SearchLimits limits, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (limits.Threads != _options.Threads)
        {
            throw new InvalidOperationException($"{_options.Kind} player was started with {_options.Threads} threads, not {limits.Threads}.");
        }

        EnsureRunning();
        Process process = _process!;

        using CancellationTokenRegistration cancelReg = cancellationToken.Register(KillQuietly);
        try
        {
            SyncBoard(process, board, player, cancellationToken);
            SendLimits(process, player, limits, cancellationToken);

            long started = Stopwatch.GetTimestamp();
            string reply = SendCommand(process, $"genmove {ColorToken(player)}", cancellationToken).Trim();
            TimeSpan elapsed = Stopwatch.GetElapsedTime(started);

            if (reply.Equals("pass", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"{_options.Kind} returned \"pass\" when legal moves exist for {player}.");
            }

            if (!Square.TryParse(reply, out Square? parsed) || parsed is null || !board.IsLegal(player, parsed.Value))
            {
                throw new InvalidOperationException($"{_options.Kind} returned invalid or illegal move \"{reply}\" for {player}.");
            }

            _board = board.Play(player, parsed.Value);
            _player = player.Opponent();
            _synced = true;

            return new SearchResult(new Move(parsed.Value), 0, ScoreKind.Heuristic, 0, 0, 0, elapsed);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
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
                    if (!process.WaitForExit(2000))
                    {
                        process.Kill(entireProcessTree: true);
                        process.WaitForExit(2000);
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

    private void StartProcess()
    {
        string[] args = BuildArguments(_options);
        var psi = new ProcessStartInfo
        {
            FileName = _options.ExecutablePath,
            WorkingDirectory = Path.GetDirectoryName(_options.ExecutablePath) ?? Program.RepositoryFolder(),
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (string arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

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
            throw new InvalidOperationException($"Failed to start {_options.Kind} GTP process: {_options.ExecutablePath}");
        }

        process.BeginErrorReadLine();
        _process = process;

        try
        {
            _ = SendCommand(process, "protocol_version", CancellationToken.None);
            _ = SendCommand(process, "name", CancellationToken.None);
            _ = SendCommand(process, "version", CancellationToken.None);
            _ = SendCommand(process, "boardsize 8", CancellationToken.None);
            _ = SendCommand(process, "clear_board", CancellationToken.None);
            _board = Board.Initial;
            _player = Player.Black;
            _synced = false;
            _sentTimeSettings = false;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private void EnsureRunning()
    {
        if (_process is null || _process.HasExited)
        {
            _process?.Dispose();
            _process = null;
            _synced = false;
            _sentTimeSettings = false;
            StartProcess();
        }
    }

    private void SyncBoard(Process process, Board board, Player player, CancellationToken cancellationToken)
    {
        if (_synced)
        {
            var delta = new List<(Player Player, Square? Move)>(16);
            bool found = (_player != player && TryFindMoveSequence(_board, _player, board, player, delta, maxPlies: 64, requireTargetPlayerPass: true))
                || TryFindMoveSequence(_board, _player, board, player, delta, maxPlies: 6);
            if (found)
            {
                ReplayMoves(process, delta, cancellationToken);
                _board = board;
                _player = player;
                return;
            }
        }

        _ = SendCommand(process, "clear_board", cancellationToken);
        _sentTimeSettings = false;
        _board = Board.Initial;
        _player = Player.Black;

        if (board == Board.Initial && player == Player.Black)
        {
            _synced = true;
            return;
        }

        if (_options.Kind == GtpEngineKind.NeuralReversi)
        {
            _ = SendCommand(process, $"setboard {ToSetboardString(board, player)}", cancellationToken);
            _board = board;
            _player = player;
            _synced = true;
            return;
        }

        // Kuroobi has no setboard: look up the registered start line, else bounded DFS from initial board.
        if (StartLineRegistry.TryGetMoves(board, player, out (Player Player, Square? Move)[]? registered) && registered is not null)
        {
            ReplayMoves(process, registered, cancellationToken);
            _board = board;
            _player = player;
            _synced = true;
            return;
        }

        var fromInitial = new List<(Player Player, Square? Move)>(14);
        if (TryFindMoveSequence(Board.Initial, Player.Black, board, player, fromInitial, maxPlies: 14))
        {
            ReplayMoves(process, fromInitial, cancellationToken);
            _board = board;
            _player = player;
            _synced = true;
            return;
        }

        throw new InvalidOperationException(
            $"Cannot sync {_options.Kind} board (no setboard command and position was not registered from a start line).");
    }

    private void ReplayMoves(Process process, IReadOnlyList<(Player Player, Square? Move)> moves, CancellationToken cancellationToken)
    {
        foreach ((Player movePlayer, Square? move) in moves)
        {
            string vertex = move is { } sq ? sq.ToString() : "pass";
            _ = SendCommand(process, $"play {ColorToken(movePlayer)} {vertex}", cancellationToken);
        }
    }

    private void SendLimits(Process process, Player player, SearchLimits limits, CancellationToken cancellationToken)
    {
        if (_options.Kind == GtpEngineKind.Kuroobi)
        {
            if (limits.Mode == TimeControlMode.TimePerGame)
            {
                if (!_sentTimeSettings)
                {
                    _sentMainGameSec = Math.Max(1, (int)Math.Ceiling(limits.Time.TotalSeconds));
                    _ = SendCommand(process, string.Create(CultureInfo.InvariantCulture, $"time_settings {_sentMainGameSec} 0 0"), cancellationToken);
                    _sentTimeSettings = true;
                }

                double rem = Math.Max(0.0, limits.Time.TotalSeconds);
                _ = SendCommand(process, string.Create(CultureInfo.InvariantCulture, $"time_left {ColorToken(player)} {rem:0.###} 0"), cancellationToken);
            }

            return;
        }

        // neural-reversi
        switch (limits.Mode)
        {
            case TimeControlMode.TimePerMove:
            {
                // WarmUpLimits passes 100 ms; real match moves are strictly validated to whole seconds in ParseSide.
                int secs = limits.Time.TotalMilliseconds < 1000
                    ? 1
                    : Math.Max(1, (int)Math.Round(limits.Time.TotalSeconds));
                if (!_sentTimeSettings || _sentTimePerMoveSec != secs)
                {
                    _ = SendCommand(process, string.Create(CultureInfo.InvariantCulture, $"time_settings 0 {secs} 0"), cancellationToken);
                    _sentTimeSettings = true;
                    _sentTimePerMoveSec = secs;
                }

                break;
            }
            case TimeControlMode.TimePerGame:
            {
                if (!_sentTimeSettings)
                {
                    _sentMainGameSec = Math.Max(1, (int)Math.Ceiling(limits.Time.TotalSeconds));
                    _ = SendCommand(process, string.Create(CultureInfo.InvariantCulture, $"time_settings {_sentMainGameSec} 0 0"), cancellationToken);
                    _sentTimeSettings = true;
                }

                int rem = limits.Time.TotalSeconds <= 0 ? 0 : Math.Max(1, (int)Math.Floor(limits.Time.TotalSeconds));
                _ = SendCommand(process, string.Create(CultureInfo.InvariantCulture, $"time_left {ColorToken(player)} {rem} 0"), cancellationToken);
                break;
            }
            default:
                throw new InvalidOperationException($"Unsupported time control mode {limits.Mode} for neural-reversi.");
        }
    }

    private string SendCommand(Process process, string command, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        process.StandardInput.WriteLine(command);
        process.StandardInput.Flush();

        string? header;
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            header = process.StandardOutput.ReadLine();
            if (header is null)
            {
                cancellationToken.ThrowIfCancellationRequested();
                throw new InvalidOperationException($"{_options.Kind} exited unexpectedly waiting for reply to \"{command}\".{StderrSummary()}");
            }
        } while (header.Length == 0);

        bool isSuccess = header[0] == '=';
        bool isError = header[0] == '?';
        if (!isSuccess && !isError)
        {
            throw new InvalidOperationException($"{_options.Kind} returned malformed GTP response \"{header}\" to \"{command}\".{StderrSummary()}");
        }

        string firstBody = header.Length > 1 ? header[1..].TrimStart() : "";
        int spaceAfterId = 0;
        while (spaceAfterId < firstBody.Length && char.IsAsciiDigit(firstBody[spaceAfterId]))
        {
            spaceAfterId++;
        }

        if (spaceAfterId > 0 && (spaceAfterId == firstBody.Length || char.IsWhiteSpace(firstBody[spaceAfterId])))
        {
            firstBody = firstBody[spaceAfterId..].TrimStart();
        }

        var body = new StringBuilder(firstBody);
        while (true)
        {
            string? line = process.StandardOutput.ReadLine();
            if (line is null)
            {
                throw new InvalidOperationException($"{_options.Kind} closed stdout before terminating GTP response to \"{command}\".{StderrSummary()}");
            }

            if (line.Length == 0)
            {
                break;
            }

            if (body.Length > 0)
            {
                body.Append('\n');
            }

            body.Append(line);
        }

        if (isError)
        {
            throw new InvalidOperationException($"{_options.Kind} rejected GTP command \"{command}\": {body}{StderrSummary()}");
        }

        return body.ToString();
    }

    private static string ColorToken(Player player) => player == Player.Black ? "b" : "w";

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
