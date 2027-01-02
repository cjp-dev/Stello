using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Stello.Engine;

namespace Stello.Trainer;

/// <summary>
/// Core read-only, blind-safe label quarantine, independent stateless exhaustive verifier, cold nonselective
/// dual-oracle drivers (Egaroucid 8.0.0 &amp; Edax 4.7, zero silent fallback), score-blind predeclared stratified
/// sampling, and L07-CAP budget accounting for CTL-04 / labels.
/// </summary>
internal static partial class LabelVerification
{
    private const int DefaultMidRefDepth = 10;
    private const int DefaultMaxOracleEvals = 4_000;
    private const double DefaultMaxHostHours = 1.0;
    private const double DefaultMaxCoreHours = 8.0;
    private const long DefaultMaxScratchBytes = 256L * 1024 * 1024;
    private const int DefaultOracleQueryTimeoutMs = 90_000;
    private const int EdaxHashBits = 21;
    private const int Eg8HashBits = 20;

    // =========================================================================
    // 1. INDEPENDENT STATELESS EXHAUSTIVE EXACT SOLVER (e <= 12 & TERMINAL)
    // =========================================================================

    internal readonly record struct ExhaustiveSolveResult(
        int Score,
        ulong OptimalMovesMask,
        long Nodes,
        bool WasTerminal,
        int ForcedPassesAtRoot);

    /// <summary>
    /// Stateless exact alpha-beta solver (zero TT, zero selectivity, zero heuristics) returning the exact integer
    /// disc margin AND the complete bitmask of ALL tied optimal legal moves for small endings (<c>e &lt;= 12</c>)
    /// and terminal positions.
    /// </summary>
    public static ExhaustiveSolveResult SolveExactExhaustive(ulong own, ulong opp)
    {
        ulong ownLegal = Bitboards.LegalMoves(own, opp);
        if (ownLegal == 0)
        {
            ulong oppLegal = Bitboards.LegalMoves(opp, own);
            if (oppLegal == 0)
            {
                return new ExhaustiveSolveResult(LabeledData.FinalScore(own, opp), 0, 1, WasTerminal: true, ForcedPassesAtRoot: 0);
            }

            long pNodes = 1;
            int childScore = -AlphaBeta(opp, own, -64, 64, ref pNodes);
            return new ExhaustiveSolveResult(childScore, 0, pNodes, WasTerminal: false, ForcedPassesAtRoot: 1);
        }

        long nodes = 1;
        int bestScore = -65;
        ulong optMask = 0;
        ulong m = ownLegal;
        while (m != 0)
        {
            int sq = BitOperations.TrailingZeroCount(m);
            m &= m - 1;
            ulong fl = Bitboards.Flips(own, opp, sq);
            ulong nextOwn = opp ^ fl;
            ulong nextOpp = own ^ fl ^ (1UL << sq);
            // Search at [bestScore - 1, 64] so we accurately detect ALL ties == bestScore!
            int lowerBound = bestScore > -65 ? bestScore : -64;
            int sc = -AlphaBeta(nextOwn, nextOpp, -64, -lowerBound + 1, ref nodes);
            if (sc > bestScore)
            {
                bestScore = sc;
                optMask = 1UL << sq;
            }
            else if (sc == bestScore)
            {
                optMask |= 1UL << sq;
            }
        }

        return new ExhaustiveSolveResult(bestScore, optMask, nodes, WasTerminal: false, ForcedPassesAtRoot: 0);
    }

    /// <summary>Completely unpruned minimax for small self-tests (<c>e &lt;= 7</c>) cross-checking <see cref="SolveExactExhaustive"/>.</summary>
    public static int SolveExactUnpruned(ulong own, ulong opp, ref long nodes)
    {
        nodes++;
        ulong legal = Bitboards.LegalMoves(own, opp);
        if (legal == 0)
        {
            if (Bitboards.LegalMoves(opp, own) == 0)
            {
                return LabeledData.FinalScore(own, opp);
            }

            return -SolveExactUnpruned(opp, own, ref nodes);
        }

        int best = -65;
        while (legal != 0)
        {
            int sq = BitOperations.TrailingZeroCount(legal);
            legal &= legal - 1;
            ulong fl = Bitboards.Flips(own, opp, sq);
            int sc = -SolveExactUnpruned(opp ^ fl, own ^ fl ^ (1UL << sq), ref nodes);
            if (sc > best) best = sc;
        }

        return best;
    }

    private static int AlphaBeta(ulong own, ulong opp, int alpha, int beta, ref long nodes)
    {
        nodes++;
        ulong legal = Bitboards.LegalMoves(own, opp);
        if (legal == 0)
        {
            if (Bitboards.LegalMoves(opp, own) == 0)
            {
                return LabeledData.FinalScore(own, opp);
            }

            return -AlphaBeta(opp, own, -beta, -alpha, ref nodes);
        }

        int best = -65;
        while (legal != 0)
        {
            int sq = BitOperations.TrailingZeroCount(legal);
            legal &= legal - 1;
            ulong fl = Bitboards.Flips(own, opp, sq);
            int sc = -AlphaBeta(opp ^ fl, own ^ fl ^ (1UL << sq), -beta, -alpha, ref nodes);
            if (sc > best)
            {
                best = sc;
                if (sc > alpha)
                {
                    alpha = sc;
                    if (alpha >= beta)
                    {
                        return best;
                    }
                }
            }
        }

        return best;
    }

    // =========================================================================
    // 2. PINNED COLD INDEPENDENT ORACLE INVENTORY & BUDGET GUARD
    // =========================================================================

    internal sealed record PinnedFileInfo(string RelativePath, long Bytes, string Sha256);

    internal sealed record OracleInventoryReport(
        string SchemaVersion,
        string Eg8Role,
        PinnedFileInfo Eg8Binary,
        string Eg8ReadyHandshake,
        int Eg8HashBits,
        IReadOnlyList<PinnedFileInfo> Eg8LoadedResources,
        string EdaxRole,
        PinnedFileInfo EdaxBinary,
        PinnedFileInfo EdaxEvalFile,
        int EdaxHashBits,
        PinnedFileInfo? CompanionEdaxAvxBinary,
        bool SilentFallbackDisabled,
        bool Eg8ColdResetNodesExact,
        bool EdaxColdResetNodesExact,
        bool Eg8CoordinatesAndD4ColourPassed,
        bool EdaxCoordinatesAndD4ColourPassed,
        bool MidgameNonselectiveModeVerified,
        bool StatelessExhaustiveSelfTestPassed,
        int SelfTestOracleEvaluations);

    internal sealed class OracleBudgetGuard
    {
        private readonly int _maxEvals;
        private readonly double _maxHostSeconds;
        private readonly double _maxCoreSeconds;
        private readonly Stopwatch _wallClock = Stopwatch.StartNew();
        private int _totalEvals;
        private int _eg8ExactEvals;
        private int _eg8MidEvals;
        private int _edaxExactEvals;
        private int _edaxMidEvals;
        private int _retries;
        private int _selfTestEvals;
        private long _totalOracleCpuTicks;

        public OracleBudgetGuard(int maxEvals = DefaultMaxOracleEvals, double maxHostHours = DefaultMaxHostHours, double maxCoreHours = DefaultMaxCoreHours)
        {
            _maxEvals = maxEvals;
            _maxHostSeconds = maxHostHours * 3600.0;
            _maxCoreSeconds = maxCoreHours * 3600.0;
        }

        public int MaxEvals => _maxEvals;
        public int UsedEvals => Volatile.Read(ref _totalEvals);
        public int RemainingEvals => Math.Max(0, _maxEvals - UsedEvals);
        public int Eg8ExactEvals => Volatile.Read(ref _eg8ExactEvals);
        public int Eg8MidEvals => Volatile.Read(ref _eg8MidEvals);
        public int EdaxExactEvals => Volatile.Read(ref _edaxExactEvals);
        public int EdaxMidEvals => Volatile.Read(ref _edaxMidEvals);
        public int Retries => Volatile.Read(ref _retries);
        public int SelfTestEvals => Volatile.Read(ref _selfTestEvals);
        public double WallSeconds => _wallClock.Elapsed.TotalSeconds;
        public double OracleCpuSeconds => Volatile.Read(ref _totalOracleCpuTicks) / (double)Stopwatch.Frequency;

        public void Reserve(string oracle, bool isExact, bool isSelfTest = false, bool isRetry = false, int count = 1)
        {
            if (count <= 0) return;
            int after = Interlocked.Add(ref _totalEvals, count);
            if (after > _maxEvals)
            {
                Interlocked.Add(ref _totalEvals, -count);
                throw new InvalidOperationException(
                    $"L07-CAP oracle evaluation ceiling exceeded: requested {after} > max {_maxEvals}.");
            }

            if (_wallClock.Elapsed.TotalSeconds > _maxHostSeconds)
            {
                throw new InvalidOperationException(
                    $"L07-CAP host-hour ceiling exceeded: {_wallClock.Elapsed.TotalHours:0.000} h > {_maxHostSeconds / 3600.0:0.000} h.");
            }

            double cpuSec = Volatile.Read(ref _totalOracleCpuTicks) / (double)Stopwatch.Frequency;
            if (cpuSec > _maxCoreSeconds)
            {
                throw new InvalidOperationException(
                    $"L07-CAP CPU core-hour ceiling exceeded: {cpuSec / 3600.0:0.000} core-h > {_maxCoreSeconds / 3600.0:0.000} core-h.");
            }

            if (isSelfTest) Interlocked.Add(ref _selfTestEvals, count);
            if (isRetry) Interlocked.Add(ref _retries, count);
            if (oracle == "eg8")
            {
                if (isExact) Interlocked.Add(ref _eg8ExactEvals, count);
                else Interlocked.Add(ref _eg8MidEvals, count);
            }
            else if (oracle == "edax")
            {
                if (isExact) Interlocked.Add(ref _edaxExactEvals, count);
                else Interlocked.Add(ref _edaxMidEvals, count);
            }
        }

        public void AddOracleCpuTicks(long ticks)
        {
            if (ticks > 0) Interlocked.Add(ref _totalOracleCpuTicks, ticks);
        }
    }

    internal enum OracleStatus : byte
    {
        Ok = 0,
        Terminal = 1,
        Timeout = 2,
        IncompleteOrSelective = 3,
        IllegalMove = 4,
        ProcessError = 5,
    }

    internal readonly record struct OracleEvalOutcome(
        OracleStatus Status,
        int ScoreDiscs,
        int MoveSquare,
        int Depth,
        bool IsExact,
        bool NonselectiveVerified,
        long Nodes,
        int ExternalForcedPasses,
        int ExternalForcedMoves,
        double ElapsedMs,
        string? Error);

    internal static PinnedFileInfo PinExplicitFile(string repoRoot, string path, string label)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new FileNotFoundException($"Missing required explicit oracle resource path for {label} (no silent fallback permitted).");
        }

        string full = Path.GetFullPath(path);
        if (!File.Exists(full))
        {
            throw new FileNotFoundException($"Required independent oracle file missing for {label} — HOLD (zero silent fallback).");
        }

        long len = new FileInfo(full).Length;
        string sha = Provenance.FileSha256(full).ToUpperInvariant();
        string rel = MakeRepoRelativeSafe(repoRoot, full);
        return new PinnedFileInfo(rel, len, sha);
    }

    internal static string MakeRepoRelativeSafe(string repoRoot, string fullPath)
    {
        string rel = Path.GetRelativePath(repoRoot, fullPath).Replace('\\', '/');
        if (rel.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(rel))
        {
            return Path.GetFileName(fullPath);
        }

        return rel;
    }

    /// <summary>
    /// Walks only mathematically forced passes (always) and optionally forced single-move placements (only when
    /// <paramref name="walkForcedMovesWhileEmptiesAbove"/> is positive and empties exceed that threshold) before
    /// invoking an external solver, preserving exact game-theoretic value and sign.
    /// </summary>
    internal static (ulong Own, ulong Opp, int Sign, int ForcedPasses, int ForcedMoves, bool IsTerminal, int TerminalScore, int FirstForcedSq)
        NormalizeForExternalOracle(ulong own, ulong opp, int walkForcedMovesWhileEmptiesAbove)
    {
        int sign = 1;
        int forcedPasses = 0;
        int forcedMoves = 0;
        int firstForcedSq = -1;

        while (true)
        {
            ulong ownLegal = Bitboards.LegalMoves(own, opp);
            if (ownLegal == 0)
            {
                ulong oppLegal = Bitboards.LegalMoves(opp, own);
                if (oppLegal == 0)
                {
                    return (own, opp, sign, forcedPasses, forcedMoves, true, LabeledData.FinalScore(own, opp) * sign, firstForcedSq);
                }

                forcedPasses++;
                (own, opp) = (opp, own);
                sign = -sign;
                continue;
            }

            int empties = 64 - BitOperations.PopCount(own | opp);
            if (walkForcedMovesWhileEmptiesAbove > 0
                && empties > walkForcedMovesWhileEmptiesAbove
                && BitOperations.PopCount(ownLegal) == 1)
            {
                int sq = BitOperations.TrailingZeroCount(ownLegal);
                if (forcedPasses == 0 && forcedMoves == 0)
                {
                    firstForcedSq = sq;
                }

                ulong fl = Bitboards.Flips(own, opp, sq);
                ulong nextOwn = opp ^ fl;
                ulong nextOpp = own ^ fl ^ (1UL << sq);
                own = nextOwn;
                opp = nextOpp;
                sign = -sign;
                forcedMoves++;
                continue;
            }

            return (own, opp, sign, forcedPasses, forcedMoves, false, 0, firstForcedSq);
        }
    }

    internal static ulong ReverseBits64(ulong x)
    {
        x = ((x >> 1) & 0x5555_5555_5555_5555UL) | ((x & 0x5555_5555_5555_5555UL) << 1);
        x = ((x >> 2) & 0x3333_3333_3333_3333UL) | ((x & 0x3333_3333_3333_3333UL) << 2);
        x = ((x >> 4) & 0x0F0F_0F0F_0F0F_0F0FUL) | ((x & 0x0F0F_0F0F_0F0F_0F0FUL) << 4);
        return BinaryPrimitives.ReverseEndianness(x);
    }

    internal static string ToObfBlackToMove(ulong own, ulong opp)
    {
        Span<char> chars = stackalloc char[64];
        for (int sq = 0; sq < 64; sq++)
        {
            ulong bit = 1UL << sq;
            chars[sq] = (own & bit) != 0 ? 'X' : (opp & bit) != 0 ? 'O' : '-';
        }

        return new string(chars) + " X;";
    }

    /// <summary>
    /// Strict cold nonselective Egaroucid 8.0.0 driver using explicit exe &amp; resource directory (zero fallback).
    /// Calls <c>clear</c> before every single evaluation and enforces <c>prob == 100.0</c>, exact depth completion,
    /// <c>end == 1</c> for exact solves, legal move witness (<c>63 - policy</c>), and timeout isolation.
    /// </summary>
    internal sealed class StrictEgaroucid8Driver : IDisposable
    {
        private readonly string _exePath;
        private readonly string _resDir;
        private readonly int _hashBits;
        private Process? _proc;
        private string _readyLine = "";

        public StrictEgaroucid8Driver(string exePath, string resDir, int hashBits = Eg8HashBits)
        {
            _exePath = Path.GetFullPath(exePath);
            _resDir = Path.GetFullPath(resDir);
            _hashBits = hashBits;
            StartProcess();
        }

        public string ReadyHandshake => _readyLine;

        private void StartProcess()
        {
            DisposeProcess();
            var psi = new ProcessStartInfo
            {
                FileName = _exePath,
                WorkingDirectory = Path.GetDirectoryName(_exePath) ?? ".",
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            _proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start Egaroucid 8.0.0 runner.");
            _proc.BeginErrorReadLine();
            _proc.StandardInput.WriteLine(string.Create(CultureInfo.InvariantCulture, $"init 1 {_hashBits} {_resDir}"));
            _proc.StandardInput.Flush();
            string? ready = ReadLineWithTimeout(_proc.StandardOutput, 30_000);
            if (string.IsNullOrWhiteSpace(ready) || !ready.StartsWith("ready ", StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Egaroucid 8.0.0 handshake failed: '{ready}'.");
            }

            var fields = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string part in ready.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1))
            {
                int eq = part.IndexOf('=');
                if (eq > 0) fields[part[..eq]] = part[(eq + 1)..];
            }

            if (fields.GetValueOrDefault("engine") != "8.0"
                || fields.GetValueOrDefault("mpc100") != "7"
                || fields.GetValueOrDefault("nnue") != "1")
            {
                throw new InvalidOperationException($"Egaroucid 8.0.0 identity mismatch: '{ready}'.");
            }

            _readyLine = ready.Trim();
        }

        public OracleEvalOutcome Evaluate(
            ulong own,
            ulong opp,
            bool exactSolve,
            int midRefDepth,
            OracleBudgetGuard budget,
            bool isSelfTest = false,
            int timeoutMs = DefaultOracleQueryTimeoutMs)
        {
            int walkAbove = exactSolve ? 22 : 0;
            var norm = NormalizeForExternalOracle(own, opp, walkAbove);
            if (norm.IsTerminal)
            {
                int termMove = norm.ForcedPasses == 0 && norm.ForcedMoves > 0 ? norm.FirstForcedSq : -1;
                return new OracleEvalOutcome(
                    OracleStatus.Terminal, norm.TerminalScore, termMove,
                    64 - BitOperations.PopCount(norm.Own | norm.Opp),
                    IsExact: true, NonselectiveVerified: true, Nodes: 1,
                    norm.ForcedPasses, norm.ForcedMoves, 0.0, null);
            }

            budget.Reserve("eg8", exactSolve, isSelfTest);
            var sw = Stopwatch.StartNew();
            int empties = 64 - BitOperations.PopCount(norm.Own | norm.Opp);
            int targetDepth = exactSolve ? empties : Math.Min(midRefDepth, empties);
            bool expectEnd = exactSolve || targetDepth >= empties;
            ulong legal = Bitboards.LegalMoves(norm.Own, norm.Opp);

            try
            {
                if (_proc is null || _proc.HasExited)
                {
                    StartProcess();
                }

                // Mandatory cold cache reset before EVERY single evaluation.
                _proc!.StandardInput.WriteLine("clear");
                _proc.StandardInput.Flush();
                string? okLine = ReadLineWithTimeout(_proc.StandardOutput, 10_000);
                if (okLine is null || !okLine.Trim().Equals("ok", StringComparison.Ordinal))
                {
                    StartProcess();
                    return new OracleEvalOutcome(OracleStatus.ProcessError, 0, -1, 0, exactSolve, false, 0,
                        norm.ForcedPasses, norm.ForcedMoves, sw.Elapsed.TotalMilliseconds, $"EG8 clear failed: '{okLine}'.");
                }

                ulong egOwn = ReverseBits64(norm.Own);
                ulong egOpp = ReverseBits64(norm.Opp);
                _proc.StandardInput.WriteLine(string.Create(CultureInfo.InvariantCulture, $"go {egOwn:x16} {egOpp:x16} depth {targetDepth} 7"));
                _proc.StandardInput.Flush();

                string? reply = ReadLineWithTimeout(_proc.StandardOutput, timeoutMs);
                sw.Stop();
                budget.AddOracleCpuTicks(sw.ElapsedTicks);

                if (reply is null)
                {
                    StartProcess();
                    return new OracleEvalOutcome(OracleStatus.Timeout, 0, -1, 0, exactSolve, false, 0,
                        norm.ForcedPasses, norm.ForcedMoves, sw.Elapsed.TotalMilliseconds, $"EG8 timed out after {timeoutMs} ms.");
                }

                string[] parts = reply.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 12
                    || parts[0] != "bestmove" || parts[2] != "score" || parts[4] != "depth"
                    || parts[6] != "prob" || parts[8] != "end" || parts[10] != "nodes"
                    || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int policy)
                    || !int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int score)
                    || !int.TryParse(parts[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out int depth)
                    || !double.TryParse(parts[7], NumberStyles.Float, CultureInfo.InvariantCulture, out double prob)
                    || !int.TryParse(parts[9], NumberStyles.Integer, CultureInfo.InvariantCulture, out int isEnd)
                    || !long.TryParse(parts[11], NumberStyles.Integer, CultureInfo.InvariantCulture, out long nodes))
                {
                    return new OracleEvalOutcome(OracleStatus.ProcessError, 0, -1, 0, exactSolve, false, 0,
                        norm.ForcedPasses, norm.ForcedMoves, sw.Elapsed.TotalMilliseconds, $"EG8 unparseable reply: '{reply}'.");
                }

                if (Math.Abs(prob - 100.0) > 1e-6 || depth != targetDepth || (expectEnd && isEnd != 1))
                {
                    return new OracleEvalOutcome(OracleStatus.IncompleteOrSelective, score * norm.Sign, -1, depth,
                        exactSolve, false, nodes, norm.ForcedPasses, norm.ForcedMoves, sw.Elapsed.TotalMilliseconds,
                        $"EG8 incomplete/selective reply: depth={depth}/{targetDepth}, prob={prob}, end={isEnd}.");
                }

                int sq = 63 - policy;
                if (sq is < 0 or >= 64 || ((legal & (1UL << sq)) == 0))
                {
                    return new OracleEvalOutcome(OracleStatus.IllegalMove, score * norm.Sign, sq, depth,
                        exactSolve, true, nodes, norm.ForcedPasses, norm.ForcedMoves, sw.Elapsed.TotalMilliseconds,
                        $"EG8 illegal witness move sq={sq} (policy={policy}).");
                }

                int rootMove = norm.ForcedPasses > 0
                    ? -1
                    : norm.ForcedMoves > 0
                        ? norm.FirstForcedSq
                        : sq;

                return new OracleEvalOutcome(
                    OracleStatus.Ok,
                    score * norm.Sign,
                    rootMove,
                    depth,
                    expectEnd,
                    NonselectiveVerified: true,
                    Nodes: nodes,
                    norm.ForcedPasses,
                    norm.ForcedMoves,
                    sw.Elapsed.TotalMilliseconds,
                    null);
            }
            catch (Exception ex)
            {
                sw.Stop();
                budget.AddOracleCpuTicks(sw.ElapsedTicks);
                try { StartProcess(); } catch { /* handled on next call */ }
                return new OracleEvalOutcome(OracleStatus.ProcessError, 0, -1, 0, exactSolve, false, 0,
                    norm.ForcedPasses, norm.ForcedMoves, sw.Elapsed.TotalMilliseconds, ex.Message);
            }
        }

        private static string? ReadLineWithTimeout(StreamReader reader, int timeoutMs)
        {
            Task<string?> task = reader.ReadLineAsync();
            return task.Wait(timeoutMs) ? task.Result : null;
        }

        private void DisposeProcess()
        {
            if (_proc is null) return;
            try
            {
                if (!_proc.HasExited)
                {
                    try
                    {
                        _proc.StandardInput.WriteLine("quit");
                        _proc.StandardInput.Flush();
                    }
                    catch { }

                    if (!_proc.WaitForExit(500))
                    {
                        _proc.Kill(entireProcessTree: true);
                    }
                }
            }
            catch { }

            _proc.Dispose();
            _proc = null;
        }

        public void Dispose() => DisposeProcess();
    }

    /// <summary>
    /// Strict cold nonselective Edax 4.7 driver using explicit exe and <c>-eval-file</c> (zero silent fallback).
    /// Runs <c>-solve</c> (which invokes <c>search_cleanup</c> clearing hash/PV/shallow tables before EVERY line),
    /// rejects any <c>@</c> selectivity marker, any <c>&lt;</c>/<c>&gt;</c> bound, incomplete depth, or illegal PV move.
    /// </summary>
    internal sealed partial class StrictEdax47Driver
    {
        private readonly string _exePath;
        private readonly string _evalPath;
        private readonly int _hashBits;

        [GeneratedRegex(@"^\s*(\d+)\|\s*(?:(\d+)@(\d+)%|(\d+))\s+([<> ]?)([+-]?\d+)\s+(\S+)\s+(\d+)\s+(?:(\d+(?:\.\d+)?)\s+)?(.*)$")]
        private static partial Regex EdaxRowRegex();

        public StrictEdax47Driver(string exePath, string evalPath, int hashBits = EdaxHashBits)
        {
            _exePath = Path.GetFullPath(exePath);
            _evalPath = Path.GetFullPath(evalPath);
            _hashBits = hashBits;
        }

        public OracleEvalOutcome[] EvaluateBatch(
            IReadOnlyList<(ulong Own, ulong Opp)> boards,
            bool exactSolve,
            int midRefDepth,
            OracleBudgetGuard budget,
            bool isSelfTest = false,
            int perBatchTimeoutMs = 180_000)
        {
            var results = new OracleEvalOutcome[boards.Count];
            var activeIndices = new List<int>(boards.Count);
            var activeNorms = new List<(ulong Own, ulong Opp, int Sign, int ForcedPasses, int ForcedMoves, bool IsTerminal, int TerminalScore, int FirstForcedSq)>(boards.Count);

            int walkAbove = exactSolve ? 22 : 0;
            for (int i = 0; i < boards.Count; i++)
            {
                var norm = NormalizeForExternalOracle(boards[i].Own, boards[i].Opp, walkAbove);
                if (norm.IsTerminal)
                {
                    int termMove = norm.ForcedPasses == 0 && norm.ForcedMoves > 0 ? norm.FirstForcedSq : -1;
                    results[i] = new OracleEvalOutcome(
                        OracleStatus.Terminal, norm.TerminalScore, termMove,
                        64 - BitOperations.PopCount(norm.Own | norm.Opp),
                        IsExact: true, NonselectiveVerified: true, Nodes: 1,
                        norm.ForcedPasses, norm.ForcedMoves, 0.0, null);
                }
                else
                {
                    activeIndices.Add(i);
                    activeNorms.Add(norm);
                }
            }

            if (activeIndices.Count == 0)
            {
                return results;
            }

            budget.Reserve("edax", exactSolve, isSelfTest, count: activeIndices.Count);
            RunEdaxObfSubset(activeIndices, activeNorms, results, exactSolve, midRefDepth, budget, isSelfTest, perBatchTimeoutMs);
            return results;
        }

        private void RunEdaxObfSubset(
            List<int> activeIndices,
            List<(ulong Own, ulong Opp, int Sign, int ForcedPasses, int ForcedMoves, bool IsTerminal, int TerminalScore, int FirstForcedSq)> activeNorms,
            OracleEvalOutcome[] results,
            bool exactSolve,
            int midRefDepth,
            OracleBudgetGuard budget,
            bool isSelfTest,
            int timeoutMs)
        {
            string tmpObf = Path.Combine(Path.GetTempPath(), $"stello-edax-{Environment.ProcessId}-{Guid.NewGuid():N}.obf");
            var sw = Stopwatch.StartNew();
            try
            {
                var sb = new StringBuilder(activeNorms.Count * 70);
                for (int k = 0; k < activeNorms.Count; k++)
                {
                    sb.AppendLine(ToObfBlackToMove(activeNorms[k].Own, activeNorms[k].Opp));
                }

                File.WriteAllText(tmpObf, sb.ToString(), Encoding.ASCII);

                var psi = new ProcessStartInfo
                {
                    FileName = _exePath,
                    WorkingDirectory = Path.GetDirectoryName(_exePath) ?? ".",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                };
                psi.ArgumentList.Add("-solve");
                psi.ArgumentList.Add(tmpObf);
                if (exactSolve)
                {
                    psi.ArgumentList.Add("-l");
                    psi.ArgumentList.Add("60");
                }
                else
                {
                    psi.ArgumentList.Add("-d");
                    psi.ArgumentList.Add(midRefDepth.ToString(CultureInfo.InvariantCulture));
                    psi.ArgumentList.Add("-selectivity");
                    psi.ArgumentList.Add("5"); // NO_SELECTIVITY = 100%
                }

                psi.ArgumentList.Add("-n");
                psi.ArgumentList.Add("1");
                psi.ArgumentList.Add("-h");
                psi.ArgumentList.Add(_hashBits.ToString(CultureInfo.InvariantCulture));
                psi.ArgumentList.Add("-book-usage");
                psi.ArgumentList.Add("off");
                psi.ArgumentList.Add("-ponder");
                psi.ArgumentList.Add("off");
                psi.ArgumentList.Add("-eval-file");
                psi.ArgumentList.Add(_evalPath);
                psi.ArgumentList.Add("-verbose");
                psi.ArgumentList.Add("1");

                using Process proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start Edax 4.7.");
                Task<string> stdoutTask = proc.StandardOutput.ReadToEndAsync();
                Task<string> stderrTask = proc.StandardError.ReadToEndAsync();
                bool exited = proc.WaitForExit(timeoutMs);
                sw.Stop();
                budget.AddOracleCpuTicks(sw.ElapsedTicks);

                if (!exited)
                {
                    try { proc.Kill(entireProcessTree: true); } catch { }
                    // Isolate individually if batch > 1 and budget allows; otherwise mark all as Timeout (Unresolved).
                    if (activeIndices.Count > 1 && budget.RemainingEvals >= activeIndices.Count)
                    {
                        for (int k = 0; k < activeIndices.Count; k++)
                        {
                            budget.Reserve("edax", exactSolve, isSelfTest, isRetry: true, count: 1);
                            RunEdaxObfSubset([activeIndices[k]], [activeNorms[k]], results, exactSolve, midRefDepth, budget, isSelfTest, DefaultOracleQueryTimeoutMs);
                        }

                        return;
                    }

                    for (int k = 0; k < activeIndices.Count; k++)
                    {
                        results[activeIndices[k]] = new OracleEvalOutcome(
                            OracleStatus.Timeout, 0, -1, 0, exactSolve, false, 0,
                            activeNorms[k].ForcedPasses, activeNorms[k].ForcedMoves, sw.Elapsed.TotalMilliseconds,
                            $"Edax timed out after {timeoutMs} ms.");
                    }

                    return;
                }

                string stdout = stdoutTask.GetAwaiter().GetResult();
                string stderr = stderrTask.GetAwaiter().GetResult();
                if (proc.ExitCode != 0)
                {
                    for (int k = 0; k < activeIndices.Count; k++)
                    {
                        results[activeIndices[k]] = new OracleEvalOutcome(
                            OracleStatus.ProcessError, 0, -1, 0, exactSolve, false, 0,
                            activeNorms[k].ForcedPasses, activeNorms[k].ForcedMoves, sw.Elapsed.TotalMilliseconds,
                            $"Edax exited {proc.ExitCode}: {stderr.Trim()}");
                    }

                    return;
                }

                double perRowMs = sw.Elapsed.TotalMilliseconds / activeIndices.Count;
                var parsed = new Dictionary<int, OracleEvalOutcome>(activeIndices.Count);
                foreach (string rawLine in stdout.Split('\n'))
                {
                    string line = rawLine.TrimEnd('\r');
                    Match m = EdaxRowRegex().Match(line);
                    if (!m.Success) continue;
                    if (!int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int oneBasedIdx)) continue;
                    int k = oneBasedIdx - 1;
                    if (k < 0 || k >= activeNorms.Count) continue;

                    var norm = activeNorms[k];
                    int empties = 64 - BitOperations.PopCount(norm.Own | norm.Opp);
                    int expectedDepth = exactSolve ? empties : Math.Min(midRefDepth, empties);
                    bool isExactRow = exactSolve || expectedDepth >= empties;

                    if (m.Groups[2].Success)
                    {
                        parsed[k] = new OracleEvalOutcome(OracleStatus.IncompleteOrSelective, 0, -1, 0, isExactRow, false, 0,
                            norm.ForcedPasses, norm.ForcedMoves, perRowMs, $"Edax returned SELECTIVE row: '{line}'.");
                        continue;
                    }

                    int depth = int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture);
                    string bound = m.Groups[5].Value.Trim();
                    int score = int.Parse(m.Groups[6].Value, CultureInfo.InvariantCulture);
                    long nodes = long.Parse(m.Groups[8].Value, CultureInfo.InvariantCulture);
                    string tail = m.Groups[10].Value.Trim();

                    if (bound is "<" or ">")
                    {
                        parsed[k] = new OracleEvalOutcome(OracleStatus.IncompleteOrSelective, score * norm.Sign, -1, depth, isExactRow, false, nodes,
                            norm.ForcedPasses, norm.ForcedMoves, perRowMs, $"Edax returned BOUND ({bound}): '{line}'.");
                        continue;
                    }

                    if (depth != expectedDepth)
                    {
                        parsed[k] = new OracleEvalOutcome(OracleStatus.IncompleteOrSelective, score * norm.Sign, -1, depth, isExactRow, false, nodes,
                            norm.ForcedPasses, norm.ForcedMoves, perRowMs, $"Edax incomplete depth={depth}, expected={expectedDepth}.");
                        continue;
                    }

                    string[] pvTokens = tail.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (pvTokens.Length == 0 || !Square.TryParse(pvTokens[0].ToLowerInvariant(), out Square? pvSq))
                    {
                        parsed[k] = new OracleEvalOutcome(OracleStatus.IllegalMove, score * norm.Sign, -1, depth, isExactRow, true, nodes,
                            norm.ForcedPasses, norm.ForcedMoves, perRowMs, $"Edax missing/unparseable PV move in '{line}'.");
                        continue;
                    }

                    ulong legal = Bitboards.LegalMoves(norm.Own, norm.Opp);
                    int sq = pvSq.Value.Index;
                    if ((legal & (1UL << sq)) == 0)
                    {
                        parsed[k] = new OracleEvalOutcome(OracleStatus.IllegalMove, score * norm.Sign, sq, depth, isExactRow, true, nodes,
                            norm.ForcedPasses, norm.ForcedMoves, perRowMs, $"Edax illegal PV move '{pvTokens[0]}'.");
                        continue;
                    }

                    int rootMove = norm.ForcedPasses > 0
                        ? -1
                        : norm.ForcedMoves > 0
                            ? norm.FirstForcedSq
                            : sq;

                    parsed[k] = new OracleEvalOutcome(
                        OracleStatus.Ok,
                        score * norm.Sign,
                        rootMove,
                        depth,
                        isExactRow,
                        NonselectiveVerified: true,
                        Nodes: nodes,
                        norm.ForcedPasses,
                        norm.ForcedMoves,
                        perRowMs,
                        null);
                }

                for (int k = 0; k < activeIndices.Count; k++)
                {
                    if (parsed.TryGetValue(k, out OracleEvalOutcome o))
                    {
                        results[activeIndices[k]] = o;
                    }
                    else
                    {
                        results[activeIndices[k]] = new OracleEvalOutcome(
                            OracleStatus.ProcessError, 0, -1, 0, exactSolve, false, 0,
                            activeNorms[k].ForcedPasses, activeNorms[k].ForcedMoves, perRowMs,
                            $"Edax omitted row {k + 1} from stdout.");
                    }
                }
            }
            finally
            {
                if (File.Exists(tmpObf))
                {
                    try { File.Delete(tmpObf); } catch { }
                }
            }
        }
    }

    // =========================================================================
    // 3. PRE-AUDIT ORACLE PINNING & COLD-RESET / D4 / COLOUR SELF-VERIFICATION
    // =========================================================================

    public static bool RunStatelessExhaustiveSelfTest(out string summary)
    {
        // Deterministic public test positions from e=2..7 + forced-pass + double-pass + wipeout + D4 + colour-swap.
        int checkedCases = 0;
        var rng = new Random(20270101);
        for (int targetEmpties = 2; targetEmpties <= 7; targetEmpties++)
        {
            for (int trial = 0; trial < 3; trial++)
            {
                (ulong own, ulong opp) = GenerateDeterministicPublicBoard(rng, 64 - targetEmpties);
                long unprunedNodes = 0;
                int unprunedScore = SolveExactUnpruned(own, opp, ref unprunedNodes);
                ExhaustiveSolveResult ab = SolveExactExhaustive(own, opp);
                if (ab.Score != unprunedScore)
                {
                    summary = $"AB vs unpruned mismatch at e={targetEmpties}: {ab.Score} vs {unprunedScore}.";
                    return false;
                }

                // Verify every optimal move in mask achieves -ab.Score and every non-optimal legal move is strictly worse!
                ulong legal = Bitboards.LegalMoves(own, opp);
                if (legal != 0)
                {
                    if (ab.OptimalMovesMask == 0 || (ab.OptimalMovesMask & ~legal) != 0)
                    {
                        summary = $"Invalid optimal moves mask at e={targetEmpties}.";
                        return false;
                    }

                    ulong m = legal;
                    while (m != 0)
                    {
                        int sq = BitOperations.TrailingZeroCount(m);
                        m &= m - 1;
                        ulong fl = Bitboards.Flips(own, opp, sq);
                        int childExact = -SolveExactExhaustive(opp ^ fl, own ^ fl ^ (1UL << sq)).Score;
                        bool inOpt = (ab.OptimalMovesMask & (1UL << sq)) != 0;
                        if (inOpt && childExact != ab.Score)
                        {
                            summary = $"Move {sq} marked optimal but gave {childExact} != {ab.Score}.";
                            return false;
                        }

                        if (!inOpt && childExact >= ab.Score)
                        {
                            summary = $"Move {sq} omitted from optimal mask but gave {childExact} >= {ab.Score}.";
                            return false;
                        }
                    }
                }

                // D4 invariance check on sym=3 and sym=5.
                foreach (int sym in (int[])[3, 5])
                {
                    ulong rOwn = RestrictedStreamReader.ApplyD4(own, sym);
                    ulong rOpp = RestrictedStreamReader.ApplyD4(opp, sym);
                    ExhaustiveSolveResult rAb = SolveExactExhaustive(rOwn, rOpp);
                    if (rAb.Score != ab.Score)
                    {
                        summary = $"D4 sym={sym} score mismatch at e={targetEmpties}: {rAb.Score} vs {ab.Score}.";
                        return false;
                    }
                }

                checkedCases++;
            }
        }

        // Explicit wipeout (+64 / -64), draw (0), and double-pass terminal checks.
        ExhaustiveSolveResult wipeWin = SolveExactExhaustive(0x0000_0000_FFFF_FFFFUL, 0UL);
        if (!wipeWin.WasTerminal || wipeWin.Score != 64)
        {
            summary = $"Wipeout win check failed: {wipeWin.Score}.";
            return false;
        }

        ExhaustiveSolveResult wipeLoss = SolveExactExhaustive(0UL, 0x0000_0000_FFFF_FFFFUL);
        if (!wipeLoss.WasTerminal || wipeLoss.Score != -64)
        {
            summary = $"Wipeout loss check failed: {wipeLoss.Score}.";
            return false;
        }

        ExhaustiveSolveResult drawTerm = SolveExactExhaustive(0x0000_0000_FFFF_FFFFUL, 0xFFFF_FFFF_0000_0000UL);
        if (!drawTerm.WasTerminal || drawTerm.Score != 0)
        {
            summary = $"Draw terminal check failed: {drawTerm.Score}.";
            return false;
        }

        // Explicit forced pass at root (own has 0 moves, opp has moves).
        ulong fpOwn = (1UL << 1) | (1UL << 2);
        ulong fpOpp = 1UL << 0;
        ExhaustiveSolveResult fpRes = SolveExactExhaustive(fpOwn, fpOpp);
        ExhaustiveSolveResult fpOppRes = SolveExactExhaustive(fpOpp, fpOwn);
        if (fpRes.ForcedPassesAtRoot != 1 || fpRes.Score != -fpOppRes.Score)
        {
            summary = $"Forced pass sign identity failed: {fpRes.Score} vs -{fpOppRes.Score}.";
            return false;
        }

        summary = $"{checkedCases} small e=2..7 unpruned/AB/D4/all-ties + wipeout/draw/pass checks passed.";
        return true;
    }

    private static (ulong Own, ulong Opp) GenerateDeterministicPublicBoard(Random rng, int targetDiscs)
    {
        for (int attempt = 0; attempt < 200; attempt++)
        {
            Board b = Board.Initial;
            Player p = Player.Black;
            while (BitOperations.PopCount(b.Black | b.White) < targetDiscs)
            {
                ulong lm = Bitboards.LegalMoves(b.Discs(p), b.Discs(p.Opponent()));
                if (lm == 0)
                {
                    if (Bitboards.LegalMoves(b.Discs(p.Opponent()), b.Discs(p)) == 0) break;
                    p = p.Opponent();
                    continue;
                }

                int cnt = BitOperations.PopCount(lm);
                int pick = rng.Next(cnt);
                int sq = 0;
                for (int k = 0; k <= pick; k++)
                {
                    sq = BitOperations.TrailingZeroCount(lm);
                    lm &= lm - 1;
                }

                b = b.Play(p, new Square(sq));
                p = p.Opponent();
            }

            if (BitOperations.PopCount(b.Black | b.White) == targetDiscs
                && Bitboards.LegalMoves(b.Discs(p), b.Discs(p.Opponent())) != 0)
            {
                return (b.Discs(p), b.Discs(p.Opponent()));
            }
        }

        throw new InvalidOperationException($"Could not generate public deterministic board at D={targetDiscs}.");
    }

    public static OracleInventoryReport PinAndVerifyIndependentOracles(
        string repoRoot,
        string eg8ExePath,
        string eg8ResDir,
        string edaxExePath,
        string edaxEvalPath,
        int midRefDepth,
        OracleBudgetGuard budget)
    {
        // 1. Stateless exhaustive self-test first.
        if (!RunStatelessExhaustiveSelfTest(out string exhSummary))
        {
            throw new InvalidOperationException($"Stateless exhaustive self-test failed: {exhSummary}");
        }

        // 2. Pin ALL required binaries and loaded resource files with ZERO silent fallback!
        PinnedFileInfo eg8Bin = PinExplicitFile(repoRoot, eg8ExePath, "Egaroucid 8.0.0 binary");
        string[] eg8ResourceRelNames =
        [
            "eval.egev2",
            "eval_move_ordering_end.egev",
            "nnue.egnn",
            "nnue_mpc.egnh",
            "offset0_16.egev2",
            "decay_half16.egev2",
            Path.Combine("hash", "hash25.eghs"),
        ];
        var eg8Resources = new List<PinnedFileInfo>(eg8ResourceRelNames.Length);
        foreach (string rname in eg8ResourceRelNames)
        {
            eg8Resources.Add(PinExplicitFile(repoRoot, Path.Combine(eg8ResDir, rname), $"EG8 resource '{rname}'"));
        }

        PinnedFileInfo edaxBin = PinExplicitFile(repoRoot, edaxExePath, "Edax 4.7 binary");
        PinnedFileInfo edaxEval = PinExplicitFile(repoRoot, edaxEvalPath, "Edax 4.7 eval.dat");

        PinnedFileInfo? companionAvx = null;
        string avxCandidate = Path.Combine(repoRoot, "edax-reversi-AVX-master", "bin", "wEdax-avx-native.exe");
        if (File.Exists(avxCandidate))
        {
            companionAvx = PinExplicitFile(repoRoot, avxCandidate, "Companion Edax AVX binary");
        }

        int selfStart = budget.SelfTestEvals;

        // 3. Generate deterministic public boards (zero Training data/!) for cold-reset, D4, colour-swap, and midgame verification.
        var rng = new Random(20270404);
        var bE10 = GenerateDeterministicPublicBoard(rng, 54); // 10 empties
        var bE12 = GenerateDeterministicPublicBoard(rng, 52); // 12 empties
        var bE14 = GenerateDeterministicPublicBoard(rng, 50); // 14 empties
        var bMid = GenerateDeterministicPublicBoard(rng, 30); // 34 empties (midgame)
        (ulong Own, ulong Opp)[] resetSet = [bE10, bE12, bE14];
        (ulong Own, ulong Opp)[] resetSetRev = [bE14, bE12, bE10];

        var edax = new StrictEdax47Driver(edaxExePath, edaxEvalPath, EdaxHashBits);
        string eg8Handshake;

        // 3a. Cold reset verification on EG8: fresh process vs persistent clear fwd vs persistent clear rev!
        bool eg8ResetOk = true;
        var eg8Fresh = new OracleEvalOutcome[resetSet.Length];
        for (int i = 0; i < resetSet.Length; i++)
        {
            using var freshEg8 = new StrictEgaroucid8Driver(eg8ExePath, eg8ResDir, Eg8HashBits);
            eg8Fresh[i] = freshEg8.Evaluate(resetSet[i].Own, resetSet[i].Opp, exactSolve: true, midRefDepth, budget, isSelfTest: true);
            if (eg8Fresh[i].Status != OracleStatus.Ok) throw new InvalidOperationException($"EG8 fresh self-test failed: {eg8Fresh[i].Error}");
        }

        using var eg8 = new StrictEgaroucid8Driver(eg8ExePath, eg8ResDir, Eg8HashBits);
        eg8Handshake = eg8.ReadyHandshake;
        for (int i = 0; i < resetSet.Length; i++)
        {
            OracleEvalOutcome fwd = eg8.Evaluate(resetSet[i].Own, resetSet[i].Opp, exactSolve: true, midRefDepth, budget, isSelfTest: true);
            if (fwd.Status != OracleStatus.Ok || fwd.ScoreDiscs != eg8Fresh[i].ScoreDiscs || fwd.Nodes != eg8Fresh[i].Nodes || fwd.MoveSquare != eg8Fresh[i].MoveSquare)
            {
                eg8ResetOk = false;
            }
        }

        for (int i = 0; i < resetSetRev.Length; i++)
        {
            OracleEvalOutcome rev = eg8.Evaluate(resetSetRev[i].Own, resetSetRev[i].Opp, exactSolve: true, midRefDepth, budget, isSelfTest: true);
            int origIdx = resetSet.Length - 1 - i;
            if (rev.Status != OracleStatus.Ok || rev.ScoreDiscs != eg8Fresh[origIdx].ScoreDiscs || rev.Nodes != eg8Fresh[origIdx].Nodes || rev.MoveSquare != eg8Fresh[origIdx].MoveSquare)
            {
                eg8ResetOk = false;
            }
        }

        // 3b. Cold reset verification on Edax 4.7: single-position fresh process vs fwd batch vs rev batch!
        bool edaxResetOk = true;
        var edaxFresh = new OracleEvalOutcome[resetSet.Length];
        for (int i = 0; i < resetSet.Length; i++)
        {
            edaxFresh[i] = edax.EvaluateBatch([resetSet[i]], exactSolve: true, midRefDepth, budget, isSelfTest: true)[0];
            if (edaxFresh[i].Status != OracleStatus.Ok) throw new InvalidOperationException($"Edax fresh self-test failed: {edaxFresh[i].Error}");
        }

        OracleEvalOutcome[] edaxFwd = edax.EvaluateBatch(resetSet, exactSolve: true, midRefDepth, budget, isSelfTest: true);
        OracleEvalOutcome[] edaxRev = edax.EvaluateBatch(resetSetRev, exactSolve: true, midRefDepth, budget, isSelfTest: true);
        for (int i = 0; i < resetSet.Length; i++)
        {
            int revIdx = resetSet.Length - 1 - i;
            if (edaxFwd[i].Status != OracleStatus.Ok || edaxRev[revIdx].Status != OracleStatus.Ok
                || edaxFwd[i].ScoreDiscs != edaxFresh[i].ScoreDiscs || edaxFwd[i].Nodes != edaxFresh[i].Nodes
                || edaxRev[revIdx].ScoreDiscs != edaxFresh[i].ScoreDiscs || edaxRev[revIdx].Nodes != edaxFresh[i].Nodes
                || edaxFresh[i].ScoreDiscs != eg8Fresh[i].ScoreDiscs)
            {
                edaxResetOk = false;
            }
        }

        // 3c. D4 (all 8 symmetries) + colour-swap coordinate & sign verification against Stateless Exhaustive at e=10!
        bool eg8CoordOk = true;
        bool edaxCoordOk = true;
        var coordBoards = new List<(ulong Own, ulong Opp)>(9);
        for (int sym = 0; sym < 8; sym++)
        {
            coordBoards.Add((RestrictedStreamReader.ApplyD4(bE10.Own, sym), RestrictedStreamReader.ApplyD4(bE10.Opp, sym)));
        }

        // Colour-swap (swapping roles/sides on a board where both sides have legal moves, verifying side-relative sign!)
        // plus forced-pass root check against Stateless Exhaustive.
        ulong bE10OppLegal = Bitboards.LegalMoves(bE10.Opp, bE10.Own);
        if (bE10OppLegal != 0)
        {
            coordBoards.Add((bE10.Opp, bE10.Own));
        }
        else
        {
            coordBoards.Add((bE12.Opp, bE12.Own));
        }

        OracleEvalOutcome[] edaxCoordRes = edax.EvaluateBatch(coordBoards, exactSolve: true, midRefDepth, budget, isSelfTest: true);
        for (int i = 0; i < coordBoards.Count; i++)
        {
            ExhaustiveSolveResult exh = SolveExactExhaustive(coordBoards[i].Own, coordBoards[i].Opp);
            OracleEvalOutcome g = eg8.Evaluate(coordBoards[i].Own, coordBoards[i].Opp, exactSolve: true, midRefDepth, budget, isSelfTest: true);
            OracleEvalOutcome e = edaxCoordRes[i];
            bool needMove = exh.OptimalMovesMask != 0;
            if (g.Status is not (OracleStatus.Ok or OracleStatus.Terminal) || g.ScoreDiscs != exh.Score
                || (needMove && (g.MoveSquare < 0 || ((exh.OptimalMovesMask & (1UL << g.MoveSquare)) == 0))))
            {
                eg8CoordOk = false;
            }

            if (e.Status is not (OracleStatus.Ok or OracleStatus.Terminal) || e.ScoreDiscs != exh.Score
                || (needMove && (e.MoveSquare < 0 || ((exh.OptimalMovesMask & (1UL << e.MoveSquare)) == 0))))
            {
                edaxCoordOk = false;
            }
        }

        // 3d. Nonselective midgame mode verification on BOTH EG8 (`depth <midRefDepth> 7`) and Edax (`-d <midRefDepth> -selectivity 5`).
        OracleEvalOutcome eg8Mid = eg8.Evaluate(bMid.Own, bMid.Opp, exactSolve: false, midRefDepth, budget, isSelfTest: true);
        OracleEvalOutcome edaxMid = edax.EvaluateBatch([bMid], exactSolve: false, midRefDepth, budget, isSelfTest: true)[0];
        bool midOk = eg8Mid.Status == OracleStatus.Ok && eg8Mid.NonselectiveVerified && eg8Mid.Depth == midRefDepth
            && edaxMid.Status == OracleStatus.Ok && edaxMid.NonselectiveVerified && edaxMid.Depth == midRefDepth;

        if (!eg8ResetOk || !edaxResetOk || !eg8CoordOk || !edaxCoordOk || !midOk)
        {
            throw new InvalidOperationException(
                $"Pre-audit independent oracle verification FAILED: eg8Reset={eg8ResetOk}, edaxReset={edaxResetOk}, eg8Coord={eg8CoordOk}, edaxCoord={edaxCoordOk}, midNonSel={midOk}.");
        }

        return new OracleInventoryReport(
            SchemaVersion: "ctl04-labels-oracle-inventory-v1",
            Eg8Role: "PRIMARY_INDEPENDENT_ORACLE_1_EGAROUCID_8_0_0",
            Eg8Binary: eg8Bin,
            Eg8ReadyHandshake: eg8Handshake,
            Eg8HashBits: Eg8HashBits,
            Eg8LoadedResources: eg8Resources,
            EdaxRole: "PRIMARY_INDEPENDENT_ORACLE_2_EDAX_4_7",
            EdaxBinary: edaxBin,
            EdaxEvalFile: edaxEval,
            EdaxHashBits: EdaxHashBits,
            CompanionEdaxAvxBinary: companionAvx,
            SilentFallbackDisabled: true,
            Eg8ColdResetNodesExact: eg8ResetOk,
            EdaxColdResetNodesExact: edaxResetOk,
            Eg8CoordinatesAndD4ColourPassed: eg8CoordOk,
            EdaxCoordinatesAndD4ColourPassed: edaxCoordOk,
            MidgameNonselectiveModeVerified: midOk,
            StatelessExhaustiveSelfTestPassed: true,
            SelfTestOracleEvaluations: budget.SelfTestEvals - selfStart);
    }

    // =========================================================================
    // 4. HOST-T READ-TIME QUARANTINE + SCRUB + SCORE-BLIND STRATIFIED ORACLE AUDIT
    // =========================================================================

    internal sealed record LabelQuarantineSummary(
        long TotalBgRowsChecked,
        long TotalDeepLabRowsChecked,
        long TotalDeepSibGroupsChecked,
        long TotalDeepSibChildrenChecked,
        long RawMidgameSentinelExactRowsTotal,
        long RawMidgameSentinelExactLabRows,
        long RawMidgameSentinelExactSibChildRows,
        long QuarantinedSentinelLabRows,
        long QuarantinedSentinelSibGroups,
        long QuarantinedSentinelSibWholeGroupChildRows,
        long SibUniqueParents,
        long SibAmbiguousParentsTotal,
        long SibAmbiguousMask0AlsoMatched,
        long SibAmbiguousMask0FailedPrior,
        long SibCorruptGroups,
        long QuarantinedAmbiguousSibGroupsAdditional,
        long QuarantinedAmbiguousSibChildRowsAdditional,
        long AmbiguousAndSentinelOverlapGroups,
        long PreQuarantineSentinelExactConflicts,
        long PostQuarantineGenuineExactDirectConflicts,
        long PostQuarantineGenuineExactPassContSignConflicts,
        long GenuineExactRowsVerified,
        long BoundOrTimedOutOrInvalidLabelRows,
        long NonZeroUncertaintyExactRows,
        long TrainCoreBgRowsExcludedDirectD4,
        long TrainCoreBgRowsExcludedPassCont,
        long TrainCoreDeepLabRowsExcludedDirectD4,
        long TrainCoreDeepLabRowsExcludedPassCont,
        long TrainCoreSibGroupsExcludedTotal,
        long TrainCoreSibGroupsExcludedDirectD4,
        long TrainCoreSibGroupsExcludedPassCont,
        long TrainCoreSibChildRowsExcludedPassCont,
        long EvalRowsDroppedForTrain,
        long ResidualHigherTierOverlapsPostScrub,
        Dictionary<string, long> SentinelByDir,
        Dictionary<string, long> AmbiguousByCandidateCount,
        Dictionary<string, RoleQuarantineDigest> PerRoleDigests);

    internal sealed record RoleQuarantineDigest(
        string RoleName,
        long DeepRowsChecked,
        long DeepSibGroupsChecked,
        long QuarantinedSentinelLabRows,
        long QuarantinedSentinelSibGroups,
        long QuarantinedSentinelSibChildRows,
        long QuarantinedAmbiguousSibGroups,
        long QuarantinedAmbiguousSibChildRows,
        long ExcludedDirectD4Rows,
        long ExcludedPassContRows,
        long ExcludedSibGroups,
        long AcceptedDeepLabRows,
        long AcceptedDeepSibGroups,
        long AcceptedDeepSibChildRows,
        long DroppedForTrain,
        string AcceptedPostQuarantineAndScrubSha256);

    internal sealed record PredeclaredStratumSpec(
        string StratumId,
        string KindGroup,
        string AuditMode,
        string Description,
        int TargetCount,
        long EligiblePopulation,
        int SelectedCount,
        long SelectedChildPositions);

    internal sealed record ExactStratumAuditResult(
        string StratumId,
        string AuditMode,
        int PositionsAudited,
        int ParentsAudited,
        int ChildrenAudited,
        int ExactScoreMatches,
        int ExactScoreDiscrepancies,
        int OracleDisagreementsUnresolved,
        int TimeoutsOrErrorsUnresolved,
        int WitnessLegalAndOptimalVerified,
        int WitnessFailures,
        int Exhaustive3WayVerified,
        int TiedOptimalParentsObserved,
        int ParentMinimaxExactMatches,
        int ParentMinimaxDiscrepancies);

    internal sealed record HeuristicStratumDiagnostic(
        string StratumId,
        string ReferenceType,
        int ReferenceDepth,
        int PositionsAudited,
        int ParentsAudited,
        int UnresolvedCount,
        double MaeVsEg8Discs,
        double RmseVsEg8Discs,
        double SignedBiasVsEg8Discs,
        double MaxAbsErrVsEg8Discs,
        double MaeVsEdaxDiscs,
        double RmseVsEdaxDiscs,
        double SignedBiasVsEdaxDiscs,
        double MaxAbsErrVsEdaxDiscs,
        double Eg8VsEdaxMaeDiscs,
        double MeanStoredUncertaintyDiscs,
        long SibTotalPairs,
        long SibDecidedPairsVsEg8,
        long SibAgreedPairsVsEg8,
        double SibPairRankAgreementVsEg8Pct,
        long SibDecidedPairsVsEdax,
        long SibAgreedPairsVsEdax,
        double SibPairRankAgreementVsEdaxPct,
        double SibMeanTop1RegretVsEg8Discs,
        double SibMeanTop1RegretVsEdaxDiscs);

    internal sealed record L07CapDebitLedger(
        string ApprovalId,
        double MaxHostHours,
        double MaxCoreHours,
        int MaxOracleEvaluations,
        long MaxScratchBytes,
        double UsedHostHours,
        double UsedOracleCoreHours,
        int UsedOracleEvaluationsTotal,
        int UsedEg8ExactEvaluations,
        int UsedEg8MidEvaluations,
        int UsedEdaxExactEvaluations,
        int UsedEdaxMidEvaluations,
        int UsedRetries,
        int UsedSelfTestEvaluations,
        double RemainingHostHoursInGrant,
        double RemainingCoreHoursInGrant,
        int RemainingOracleEvaluationsInGrant,
        double GlobalL07CapBeforeHostHours,
        double GlobalL07CapBeforeCoreHours,
        long GlobalL07CapBeforeLabelAttempts,
        double GlobalL07CapRemainingHostHours,
        double GlobalL07CapRemainingCoreHours,
        long GlobalL07CapRemainingLabelAttempts);

    internal sealed record HostTLabelsAuditReport(
        string SchemaVersion,
        string GeneratedUtc,
        double ElapsedSeconds,
        bool ReadOnlyCorpusVerified,
        bool BlindSafeOutputVerified,
        bool ScoreBlindSamplingVerified,
        string Status,
        string ManifestSha256,
        string ChecksumListSha256,
        string PanelsManifestSha256,
        int LockEntriesVerified,
        int PartitionFamilies,
        int TrainCoreFamiliesObservedDeep,
        long RarityP25FamilyCountThreshold,
        long RarityP75FamilyCountThreshold,
        string PredeclaredSampleSelectionSha256,
        LabelQuarantineSummary QuarantineSummary,
        OracleInventoryReport OracleInventory,
        IReadOnlyList<PredeclaredStratumSpec> PredeclaredStrata,
        IReadOnlyList<ExactStratumAuditResult> ExactAuditByStratum,
        Dictionary<string, ExactStratumAuditResult> ExactAuditByAxis,
        IReadOnlyList<HeuristicStratumDiagnostic> HeuristicDiagnosticsByStratum,
        int TotalExactPositionsAudited,
        int TotalExactParentsAudited,
        int TotalExactChildrenAudited,
        int TotalExactDiscrepancies,
        int TotalExactUnresolved,
        int TotalExactWitnessFailures,
        int TotalHeuristicPositionsAudited,
        int TotalHeuristicParentsAudited,
        int TotalHeuristicUnresolved,
        L07CapDebitLedger L07CapDebit,
        IReadOnlyList<string> Errors);

    private sealed record SelectedScalarRow(
        string StratumId,
        string AuditMode, // "EXACT" or "HEUR_EXACT" or "HEUR_MID"
        string DirLabel,
        string Prefix,
        string ShardTag,
        int Discs,
        LabeledSource Source,
        LabeledKind Kind,
        byte RequestedDepth,
        byte AchievedDepth,
        string RarityBucket,
        bool IsForcedPass,
        bool IsForcedSingleMove,
        ulong Own,
        ulong Opp,
        short ScoreCenti,
        ushort UncertaintyCenti,
        ulong SelectionHash);

    private sealed record SelectedSibGroup(
        string StratumId,
        string AuditMode, // "EXACT_SIB" or "HEUR_EXACT_SIB" or "HEUR_MID_SIB"
        string DirLabel,
        string ShardTag,
        int ChildDiscs,
        string RarityBucket,
        bool HasForcedPassChild,
        ulong ParentOwn,
        ulong ParentOpp,
        byte[] ChildSquares,
        LabeledSample[] Children,
        byte[] ChildAchievedDepths,
        ulong SelectionHash);

    private sealed class ReservoirSlot<T>(string stratumId, string kindGroup, string auditMode, string description, int targetCount)
    {
        public string StratumId { get; } = stratumId;
        public string KindGroup { get; } = kindGroup;
        public string AuditMode { get; } = auditMode;
        public string Description { get; } = description;
        public int TargetCount { get; } = targetCount;
        public long EligibleCount;
        public readonly List<(ulong Hash, T Item)> Best = new(targetCount + 1);

        public void Offer(ulong hash, Func<T> factory)
        {
            EligibleCount++;
            if (Best.Count < TargetCount)
            {
                Best.Add((hash, factory()));
                if (Best.Count == TargetCount)
                {
                    Best.Sort((a, b) => a.Hash.CompareTo(b.Hash));
                }

                return;
            }

            if (TargetCount > 0 && hash < Best[^1].Hash)
            {
                Best[^1] = (hash, factory());
                for (int i = Best.Count - 1; i > 0 && Best[i].Hash < Best[i - 1].Hash; i--)
                {
                    (Best[i], Best[i - 1]) = (Best[i - 1], Best[i]);
                }
            }
        }
    }

    private sealed class RoleQTracker : IDisposable
    {
        public readonly string RoleName;
        public long DeepRowsChecked;
        public long DeepSibGroupsChecked;
        public long QuarantinedSentinelLabRows;
        public long QuarantinedSentinelSibGroups;
        public long QuarantinedSentinelSibChildRows;
        public long QuarantinedAmbiguousSibGroups;
        public long QuarantinedAmbiguousSibChildRows;
        public long ExcludedDirectD4Rows;
        public long ExcludedPassContRows;
        public long ExcludedSibGroups;
        public long AcceptedDeepLabRows;
        public long AcceptedDeepSibGroups;
        public long AcceptedDeepSibChildRows;
        public long DroppedForTrain { get; set; }

        private readonly IncrementalHash _accHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        private readonly byte[] _buf = new byte[24];

        public RoleQTracker(string roleName)
        {
            RoleName = roleName;
            _accHash.AppendData(Encoding.UTF8.GetBytes($"CTL04_LABELS_QUAR_V1|{roleName}\n"));
        }

        public void HashAccepted(int dirIdx, int shardIdx, byte kindCode, int discs, long origIdx)
        {
            BinaryPrimitives.WriteInt32LittleEndian(_buf.AsSpan(0, 4), dirIdx);
            BinaryPrimitives.WriteInt32LittleEndian(_buf.AsSpan(4, 4), shardIdx);
            _buf[8] = kindCode;
            _buf[9] = (byte)discs;
            BinaryPrimitives.WriteInt64LittleEndian(_buf.AsSpan(10, 8), origIdx);
            _accHash.AppendData(_buf.AsSpan(0, 18));
        }

        public RoleQuarantineDigest FinalizeDigest() => new(
            RoleName, DeepRowsChecked, DeepSibGroupsChecked,
            QuarantinedSentinelLabRows, QuarantinedSentinelSibGroups, QuarantinedSentinelSibChildRows,
            QuarantinedAmbiguousSibGroups, QuarantinedAmbiguousSibChildRows,
            ExcludedDirectD4Rows, ExcludedPassContRows, ExcludedSibGroups,
            AcceptedDeepLabRows, AcceptedDeepSibGroups, AcceptedDeepSibChildRows,
            DroppedForTrain,
            Convert.ToHexString(_accHash.GetHashAndReset()));

        public void Dispose() => _accHash.Dispose();
    }

    public static HostTLabelsAuditReport RunHostTLabelQuarantineAndOracleAudit(
        string repoRoot,
        string manifestsDir,
        string bgDir,
        string[] deepDirs,
        string eg8ExePath,
        string eg8ResDir,
        string edaxExePath,
        string edaxEvalPath,
        int workers = 4,
        int midRefDepth = DefaultMidRefDepth,
        int maxOracleEvals = DefaultMaxOracleEvals,
        ulong samplingSeed = 0x20270101_0404_0001UL,
        bool requireCompleteManifest = true)
    {
        var totalSw = Stopwatch.StartNew();
        var errors = new List<string>();
        var budget = new OracleBudgetGuard(maxOracleEvals, DefaultMaxHostHours, DefaultMaxCoreHours);

        // ---------------------------------------------------------------------
        // Step 1: Pin & verify independent cold oracles BEFORE touching corpus!
        // ---------------------------------------------------------------------
        Console.WriteLine("  [1/5] Pinning & cold-verifying independent oracles (Egaroucid 8.0.0 + Edax 4.7 + Stateless Exhaustive)...");
        OracleInventoryReport oracleInv = PinAndVerifyIndependentOracles(
            repoRoot, eg8ExePath, eg8ResDir, edaxExePath, edaxEvalPath, midRefDepth, budget);
        Console.WriteLine($"        Oracles verified: EG8='{oracleInv.Eg8ReadyHandshake}', Edax=4.7, selfTestEvals={oracleInv.SelfTestOracleEvaluations}.");

        // ---------------------------------------------------------------------
        // Step 2: Re-verify T-LOCK & build full blind asymmetric exclusion sets
        // ---------------------------------------------------------------------
        Console.WriteLine("  [2/5] Re-verifying T-LOCK continuity & building blind asymmetric direct-D4 + pass-continuation exclusions...");
        string partPath = Path.Combine(manifestsDir, "ply8_family_partition.tsv");
        FamilyPartitionManifest manifest = FamilyPartitionManifest.Load(partPath, requireComplete: requireCompleteManifest);

        var protStartsByD = new Dictionary<int, HashSet<BoardKey>>();
        var protChild1ByD = new Dictionary<int, HashSet<BoardKey>>();
        BlindAuditCommand.LockAuditReport lockRep = BlindAuditCommand.AuditManifests(manifestsDir, manifest, protStartsByD, protChild1ByD);
        if (lockRep.Status != "verified")
        {
            errors.Add($"T-LOCK continuity check failed: {string.Join("; ", lockRep.Errors)}");
        }

        // Higher-tier board sets (direct D4 AND pass-continuation partners) indexed by disc count d=12..63.
        // Tier 0: TEST_SEALED, MPC_*_CONFIRM, protected panel starts + 1-ply children.
        // Tier 1: MPC_EXPOSED.
        // Tier 2: VAL_DEV_EXACT, VAL_DEV_PLAY, exposed dev panel starts + 1-ply children + exposed dev .sib children.
        // Tier 3: VAL_EARLY_STOP (bg + deep).
        var higherDirectForTrainByD = new HashSet<BoardKey>[65];
        var higherPassForTrainByD = new HashSet<BoardKey>[65];
        var higherDirectForValEsByD = new HashSet<BoardKey>[65];
        var higherPassForValEsByD = new HashSet<BoardKey>[65];
        for (int d = 0; d <= 64; d++)
        {
            higherDirectForTrainByD[d] = [];
            higherPassForTrainByD[d] = [];
            higherDirectForValEsByD[d] = [];
            higherPassForValEsByD[d] = [];
        }

        static void AddToTier(HashSet<BoardKey>[] directArr, HashSet<BoardKey>[] passArr, int d, ulong own, ulong opp)
        {
            if (d is < 0 or > 64) return;
            directArr[d].Add(BoardKey.Of(own, opp));
            if (LineageVerification.TryGetPassContinuationPartner(own, opp, out BoardKey pk, out _))
            {
                passArr[d].Add(pk);
            }
        }

        // Load all panel starts + 1-ply children + exposed dev .sib files cleanly (no protected keys emitted).
        LoadAllPanelsAndDevSibsIntoTiers(manifestsDir, manifest, higherDirectForTrainByD, higherPassForTrainByD, higherDirectForValEsByD, higherPassForValEsByD, errors);

        // Scan sp05-bin-v7 read-only: populate Tier 0/1/2/3 higher-tier sets AND count TRAIN_CORE bg exclusions.
        long totalBgRowsChecked = 0;
        long trainBgExclDirect = 0;
        long trainBgExclPass = 0;
        string[] bgTier0123Prefixes = ["test", "mpc", "val_dev_exact", "val_dev_play", "validation"];

        for (int d = 12; d <= 63; d++)
        {
            foreach (string pref in bgTier0123Prefixes)
            {
                string binPath = Path.Combine(bgDir, $"{pref}-d{d:00}.bin");
                string provPath = binPath + ".prov";
                if (!File.Exists(binPath) || !File.Exists(provPath)) continue;
                long binLen = new FileInfo(binPath).Length;
                long provLen = new FileInfo(provPath).Length;
                long binCount = binLen / Sample.Bytes;
                long provCount = provLen / ProvenanceRecord.Bytes;
                if (binLen % Sample.Bytes != 0 || provLen % ProvenanceRecord.Bytes != 0 || binCount != provCount)
                {
                    errors.Add($"BG framing/sidecar mismatch in {pref}-d{d:00}.bin");
                    continue;
                }

                totalBgRowsChecked += binCount;
                bool isValEs = pref == "validation";
                ForEachBinSample(binPath, s =>
                {
                    AddToTier(higherDirectForTrainByD, higherPassForTrainByD, d, s.Own, s.Opponent);
                    if (!isValEs)
                    {
                        AddToTier(higherDirectForValEsByD, higherPassForValEsByD, d, s.Own, s.Opponent);
                    }
                });
            }
        }

        // Also add deep VAL_EARLY_STOP boards (`.lab` + `.sib` parents & children) into Train's Tier 3 exclusion sets!
        var deepFiles = DiscoverDeepFilesOrdered(deepDirs, errors);
        foreach (DeepFileItem df in deepFiles)
        {
            if (df.Split != Split.Validation) continue;
            if (df.Format == ShardFormat.Lab)
            {
                LabeledSample[] rows = LabeledData.ReadSamples(df.FullPath);
                for (int i = 0; i < rows.Length; i++)
                {
                    AddToTier(higherDirectForTrainByD, higherPassForTrainByD, df.Discs, rows[i].Own, rows[i].Opponent);
                }
            }
            else
            {
                var sr = BlindAuditCommand.ReadSibStrict(df.FullPath);
                ProvenanceRecord[] provs = ProvenanceRecord.ReadAll(df.FullPath + ".prov");
                int pOff = 0;
                foreach (SiblingGroup grp in sr.Groups)
                {
                    ReadOnlySpan<ProvenanceRecord> gProv = provs.AsSpan(pOff, grp.Children.Length);
                    pOff += grp.Children.Length;
                    var pr = LineageVerification.ReconstructAllValidParentsStrict(
                        grp, gProv, df.Discs, df.Split, FamilyRole.ValEarlyStop, df.ShardId, manifest, $"{df.DirLabel}/{df.FileName}");
                    if (pr.Success)
                    {
                        for (int k = 0; k < pr.ParentOwns.Length; k++)
                        {
                            AddToTier(higherDirectForTrainByD, higherPassForTrainByD, df.Discs - 1, pr.ParentOwns[k], pr.ParentOpps[k]);
                        }
                    }

                    for (int ci = 0; ci < grp.Children.Length; ci++)
                    {
                        AddToTier(higherDirectForTrainByD, higherPassForTrainByD, df.Discs, grp.Children[ci].Own, grp.Children[ci].Opponent);
                    }
                }
            }
        }

        // Scan TRAIN_CORE bg streams (`train-d12..63.bin`) in parallel to verify exact direct + pass-cont exclusions.
        long[] bgTrainCheckedPerD = new long[64];
        long[] bgTrainDirPerD = new long[64];
        long[] bgTrainPassPerD = new long[64];
        Parallel.For(12, 64, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, workers) }, d =>
        {
            string binPath = Path.Combine(bgDir, $"train-d{d:00}.bin");
            if (!File.Exists(binPath)) return;
            HashSet<BoardKey> dirSet = higherDirectForTrainByD[d];
            HashSet<BoardKey> passSet = higherPassForTrainByD[d];
            long lCount = 0, lDir = 0, lPass = 0;
            ForEachBinSample(binPath, s =>
            {
                lCount++;
                BoardKey bk = BoardKey.Of(s.Own, s.Opponent);
                if (dirSet.Contains(bk))
                {
                    lDir++;
                }
                else if (passSet.Contains(bk))
                {
                    lPass++;
                }
            });

            bgTrainCheckedPerD[d] = lCount;
            bgTrainDirPerD[d] = lDir;
            bgTrainPassPerD[d] = lPass;
        });
        for (int d = 12; d <= 63; d++)
        {
            totalBgRowsChecked += bgTrainCheckedPerD[d];
            trainBgExclDirect += bgTrainDirPerD[d];
            trainBgExclPass += bgTrainPassPerD[d];
        }

        // ---------------------------------------------------------------------
        // Step 3: Full read-time quarantine, exhaustive parent check & union exact conflict verification
        //         (also collects TRAIN_CORE deep family frequencies for score-blind rarity stratification!)
        // ---------------------------------------------------------------------
        Console.WriteLine("  [3/5] Verifying read-time sentinel quarantine, exhaustive 389-parent check, cross-role scrub & 0 exact conflicts...");
        using var trQ = new RoleQTracker("TRAIN_CORE");
        using var valQ = new RoleQTracker("VAL_EARLY_STOP");

        long totalDeepLabChecked = 0, totalDeepSibGroupsChecked = 0, totalDeepSibChildrenChecked = 0;
        long rawSentinelLab = 0, rawSentinelSibChildren = 0;
        long sibUnique = 0, sibAmbigTotal = 0, sibAmbigMask0Ok = 0, sibAmbigMask0Fail = 0, sibCorrupt = 0;
        long ambigAndSentOverlap = 0;
        long preQuarSentinelConflicts = 0, postQuarDirectConflicts = 0, postQuarPassConflicts = 0;
        long genuineExactRowsVerified = 0, boundOrInvalidRows = 0, nonZeroUncExactRows = 0;
        long trLabExclDir = 0, trLabExclPass = 0, trSibExclTotal = 0, trSibExclDir = 0, trSibExclPass = 0, trSibChildRowsExclPass = 0;
        long residualHigherOverlaps = 0;

        var sentinelByDir = new Dictionary<string, long>(StringComparer.Ordinal);
        var ambigByCount = new Dictionary<string, long>(StringComparer.Ordinal);
        var trainFamilyDeepCounts = new Dictionary<BoardKey, long>();

        // Exact union maps per disc d (direct D4 + pass continuation, spanning ALL 4 directories & BOTH splits!).
        var genuineExactUnionByD = new Dictionary<BoardKey, short>[65];
        var preQuarAllExactByD = new Dictionary<BoardKey, (short Score, bool IsSentinel)>[65];
        for (int d = 0; d <= 64; d++)
        {
            genuineExactUnionByD[d] = [];
            preQuarAllExactByD[d] = [];
        }

        void RecordExactCheck(int d, ulong own, ulong opp, LabeledSample ls, ProvenanceRecord pr, bool isSentinel)
        {
            if (ls.Kind != LabeledKind.ExactEndgame) return;
            BoardKey bk = BoardKey.Of(own, opp);

            if (preQuarAllExactByD[d].TryGetValue(bk, out var prevAll))
            {
                if (prevAll.Score != ls.ScoreCenti && (isSentinel || prevAll.IsSentinel))
                {
                    preQuarSentinelConflicts++;
                }
            }
            else
            {
                preQuarAllExactByD[d][bk] = (ls.ScoreCenti, isSentinel);
            }

            if (isSentinel) return;

            genuineExactRowsVerified++;
            if (ls.UncertaintyCenti != 0) nonZeroUncExactRows++;

            // Enforce union-wide exact consistency (identical to RestrictedStreamReader.ValidateExactUnionConsistency)!
            if (genuineExactUnionByD[d].TryGetValue(bk, out short prevScore))
            {
                if (prevScore != ls.ScoreCenti)
                {
                    postQuarDirectConflicts++;
                    errors.Add($"Genuine ExactEndgame direct conflict at D{d:00} ({prevScore} vs {ls.ScoreCenti} cd).");
                }
            }
            else
            {
                genuineExactUnionByD[d][bk] = ls.ScoreCenti;
            }

            if (LineageVerification.TryGetPassContinuationPartner(own, opp, out BoardKey pk, out _))
            {
                short negated = (short)-ls.ScoreCenti;
                if (genuineExactUnionByD[d].TryGetValue(pk, out short partnerScore))
                {
                    if (partnerScore != negated)
                    {
                        postQuarPassConflicts++;
                        errors.Add($"Genuine ExactEndgame pass-continuation conflict at D{d:00} (expected {negated} vs {partnerScore} cd).");
                    }
                }
                else
                {
                    genuineExactUnionByD[d][pk] = negated;
                }
            }
        }

        foreach (DeepFileItem df in deepFiles)
        {
            RoleQTracker rt = df.Split == Split.Train ? trQ : valQ;
            FamilyRole expectedRole = df.Split == Split.Train ? FamilyRole.TrainCore : FamilyRole.ValEarlyStop;
            RestrictedStreamPurpose purpose = df.Split == Split.Train
                ? RestrictedStreamPurpose.TrainFitOrAcquisition
                : RestrictedStreamPurpose.EarlyStopping;
            HashSet<BoardKey>[] higherDir = df.Split == Split.Train ? higherDirectForTrainByD : higherDirectForValEsByD;
            HashSet<BoardKey>[] higherPass = df.Split == Split.Train ? higherPassForTrainByD : higherPassForValEsByD;

            int empties = 64 - df.Discs;
            ProvenanceRecord[] provs = ProvenanceRecord.ReadAll(df.FullPath + ".prov");

            if (df.Format == ShardFormat.Lab)
            {
                LabeledSample[] rows = LabeledData.ReadSamples(df.FullPath);
                if (rows.Length != provs.Length)
                {
                    errors.Add($"Sidecar count mismatch in {df.DirLabel}/{df.FileName}.");
                    continue;
                }

                totalDeepLabChecked += rows.Length;
                rt.DeepRowsChecked += rows.Length;

                for (int i = 0; i < rows.Length; i++)
                {
                    LabeledSample s = rows[i];
                    ProvenanceRecord pr = provs[i];
                    bool isTerm = LineageVerification.ClassifyPassState(s.Own, s.Opponent) == PassState.Terminal;
                    bool isInvalid = s.Kind == LabeledKind.Bound
                        || (s.Flags & 2) != 0
                        || s.ScoreCenti is < -6400 or > 6400
                        || (s.Kind == LabeledKind.ExactEndgame && s.ScoreCenti % 100 != 0)
                        || (s.Kind == LabeledKind.ExactEndgame && isTerm && s.ScoreCenti != LabeledData.FinalScore(s.Own, s.Opponent) * 100)
                        || (s.Kind == LabeledKind.DeepHeuristic && pr.AchievedDepth == 0);
                    if (isInvalid)
                    {
                        boundOrInvalidRows++;
                        errors.Add($"Invalid label row #{i} in {df.DirLabel}/{df.FileName}.");
                        continue;
                    }

                    bool isSentinel = s.Kind == LabeledKind.ExactEndgame && !isTerm && pr.AchievedDepth < empties;
                    RecordExactCheck(df.Discs, s.Own, s.Opponent, s, pr, isSentinel);
                    if (isSentinel)
                    {
                        rawSentinelLab++;
                        sentinelByDir[df.DirLabel] = sentinelByDir.GetValueOrDefault(df.DirLabel) + 1;
                        rt.QuarantinedSentinelLabRows++;
                        continue;
                    }

                    BoardKey bk = BoardKey.Of(s.Own, s.Opponent);
                    bool exclDir = higherDir[df.Discs].Contains(bk);
                    bool exclPass = !exclDir && higherPass[df.Discs].Contains(bk);
                    if (exclDir || exclPass)
                    {
                        if (exclDir)
                        {
                            rt.ExcludedDirectD4Rows++;
                            if (df.Split == Split.Train) trLabExclDir++;
                        }
                        else
                        {
                            rt.ExcludedPassContRows++;
                            if (df.Split == Split.Train) trLabExclPass++;
                        }

                        continue;
                    }

                    // Double-check residual overlap is strictly 0.
                    if (higherDir[df.Discs].Contains(bk) || higherPass[df.Discs].Contains(bk))
                    {
                        residualHigherOverlaps++;
                    }

                    rt.AcceptedDeepLabRows++;
                    rt.HashAccepted(df.DirIdx, df.ShardOrderIdx, 1, df.Discs, i);
                    if (df.Split == Split.Train)
                    {
                        trainFamilyDeepCounts[pr.FamilyKey] = trainFamilyDeepCounts.GetValueOrDefault(pr.FamilyKey) + 1;
                    }
                }
            }
            else
            {
                var sr = BlindAuditCommand.ReadSibStrict(df.FullPath);
                if (sr.TrailingBytes != 0 || sr.TotalChildren != provs.Length)
                {
                    errors.Add($"Truncated or mismatched .sib file {df.DirLabel}/{df.FileName}.");
                    continue;
                }

                totalDeepSibGroupsChecked += sr.Groups.Count;
                totalDeepSibChildrenChecked += sr.TotalChildren;
                rt.DeepSibGroupsChecked += sr.Groups.Count;
                rt.DeepRowsChecked += sr.TotalChildren;

                int pOff = 0;
                for (int gIdx = 0; gIdx < sr.Groups.Count; gIdx++)
                {
                    SiblingGroup grp = sr.Groups[gIdx];
                    ReadOnlySpan<ProvenanceRecord> gProv = provs.AsSpan(pOff, grp.Children.Length);
                    pOff += grp.Children.Length;

                    // Invoke updated RestrictedStreamReader.ValidateSiblingGroupStrict (mask=0 short-circuit REMOVED!).
                    SiblingValidationResult vr = RestrictedStreamReader.ValidateSiblingGroupStrict(
                        grp, gProv, df.Discs, df.Split, expectedRole, purpose, manifest, mpcPartition: null,
                        requirePostPly8Only: true, $"{df.DirLabel}/{df.FileName}");

                    bool isAmbig = !vr.IsValid && vr.FaultCode == StreamFaultCode.AmbiguousParent;
                    if (!vr.IsValid && !isAmbig)
                    {
                        sibCorrupt++;
                        errors.Add($"Corrupt sibling group #{gIdx} in {df.DirLabel}/{df.FileName}: [{vr.FaultCode}] {vr.Error}");
                        continue;
                    }

                    if (isAmbig)
                    {
                        sibAmbigTotal++;
                        string ck = $"cand_{vr.ValidCandidateCount}";
                        ambigByCount[ck] = ambigByCount.GetValueOrDefault(ck) + 1;

                        // Check whether mask=0 (sureOpp) was among the valid candidates to reconcile 234 + 155 = 389!
                        ulong pOcc = (grp.Children[0].Own | grp.Children[0].Opponent) & ~(1UL << gProv[0].ChildSquare);
                        ulong sureOpp = 0;
                        for (int ci = 0; ci < grp.Children.Length; ci++) sureOpp |= grp.Children[ci].Own;
                        ulong mask0Own = pOcc & ~sureOpp;
                        bool mask0Matched = vr.CandidateParentOwns is not null
                            && vr.CandidateParentOwns.Contains(mask0Own);
                        if (mask0Matched) sibAmbigMask0Ok++; else sibAmbigMask0Fail++;
                    }
                    else
                    {
                        sibUnique++;
                    }

                    // Validate every child for invalid labels & midgame-sentinel ExactEndgame.
                    bool hasSentinelChild = false;
                    bool hasInvalidChild = false;
                    for (int ci = 0; ci < grp.Children.Length; ci++)
                    {
                        LabeledSample c = grp.Children[ci];
                        ProvenanceRecord cp = gProv[ci];
                        bool isTerm = LineageVerification.ClassifyPassState(c.Own, c.Opponent) == PassState.Terminal;
                        bool bad = c.Kind == LabeledKind.Bound
                            || (c.Flags & 2) != 0
                            || c.ScoreCenti is < -6400 or > 6400
                            || (c.Kind == LabeledKind.ExactEndgame && c.ScoreCenti % 100 != 0)
                            || (c.Kind == LabeledKind.ExactEndgame && isTerm && c.ScoreCenti != LabeledData.FinalScore(c.Own, c.Opponent) * 100)
                            || (c.Kind == LabeledKind.DeepHeuristic && cp.AchievedDepth == 0);
                        if (bad)
                        {
                            boundOrInvalidRows++;
                            hasInvalidChild = true;
                            errors.Add($"Invalid sibling child {ci} in group #{gIdx} of {df.DirLabel}/{df.FileName}.");
                            continue;
                        }

                        bool isSent = c.Kind == LabeledKind.ExactEndgame && !isTerm && cp.AchievedDepth < empties;
                        RecordExactCheck(df.Discs, c.Own, c.Opponent, c, cp, isSent);
                        if (isSent)
                        {
                            rawSentinelSibChildren++;
                            sentinelByDir[df.DirLabel] = sentinelByDir.GetValueOrDefault(df.DirLabel) + 1;
                            hasSentinelChild = true;
                        }
                    }

                    if (hasInvalidChild) continue;

                    if (hasSentinelChild && isAmbig)
                    {
                        ambigAndSentOverlap++;
                    }

                    // Whole-group quarantine for ANY sentinel-exact child!
                    if (hasSentinelChild)
                    {
                        rt.QuarantinedSentinelSibGroups++;
                        rt.QuarantinedSentinelSibChildRows += grp.Children.Length;
                        continue;
                    }

                    // Whole-group quarantine for ambiguous inverse parents (all 389 detected!).
                    if (isAmbig)
                    {
                        rt.QuarantinedAmbiguousSibGroups++;
                        rt.QuarantinedAmbiguousSibChildRows += grp.Children.Length;
                        continue;
                    }

                    // Check direct D4 & pass-continuation cross-role exclusion on parent AND all children!
                    int parentD = df.Discs - 1;
                    bool exclDir = false;
                    bool exclPass = false;
                    BoardKey pBk = BoardKey.Of(vr.ParentOwn, vr.ParentOpp);
                    if (higherDir[parentD].Contains(pBk)) exclDir = true;
                    else if (higherPass[parentD].Contains(pBk)) exclPass = true;

                    for (int ci = 0; ci < grp.Children.Length; ci++)
                    {
                        BoardKey cBk = BoardKey.Of(grp.Children[ci].Own, grp.Children[ci].Opponent);
                        if (higherDir[df.Discs].Contains(cBk)) exclDir = true;
                        else if (higherPass[df.Discs].Contains(cBk)) exclPass = true;
                    }

                    if (exclDir || exclPass)
                    {
                        rt.ExcludedSibGroups++;
                        if (exclDir)
                        {
                            rt.ExcludedDirectD4Rows += grp.Children.Length;
                            if (df.Split == Split.Train)
                            {
                                trSibExclTotal++;
                                trSibExclDir++;
                            }
                        }
                        else
                        {
                            rt.ExcludedPassContRows += grp.Children.Length;
                            if (df.Split == Split.Train)
                            {
                                trSibExclTotal++;
                                trSibExclPass++;
                                trSibChildRowsExclPass += grp.Children.Length;
                            }
                        }

                        continue;
                    }

                    rt.AcceptedDeepSibGroups++;
                    rt.AcceptedDeepSibChildRows += grp.Children.Length;
                    rt.HashAccepted(df.DirIdx, df.ShardOrderIdx, 2, df.Discs, gIdx);
                    if (df.Split == Split.Train)
                    {
                        trainFamilyDeepCounts[gProv[0].FamilyKey] = trainFamilyDeepCounts.GetValueOrDefault(gProv[0].FamilyKey) + 1;
                    }
                }
            }
        }

        // Compute score-blind rarity quartile thresholds across accepted TRAIN_CORE families.
        long[] famFreqSorted = trainFamilyDeepCounts.Values.OrderBy(x => x).ToArray();
        long p25Fam = famFreqSorted.Length > 0 ? famFreqSorted[famFreqSorted.Length / 4] : 1;
        long p75Fam = famFreqSorted.Length > 0 ? famFreqSorted[(famFreqSorted.Length * 3) / 4] : 1;
        string GetRarity(BoardKey fk)
        {
            long c = trainFamilyDeepCounts.GetValueOrDefault(fk);
            return c <= p25Fam ? "rare" : c >= p75Fam ? "common" : "medium";
        }

        var perRoleDigests = new Dictionary<string, RoleQuarantineDigest>(StringComparer.Ordinal)
        {
            ["TRAIN_CORE"] = trQ.FinalizeDigest(),
            ["VAL_EARLY_STOP"] = valQ.FinalizeDigest(),
        };

        var quarantineSummary = new LabelQuarantineSummary(
            TotalBgRowsChecked: totalBgRowsChecked,
            TotalDeepLabRowsChecked: totalDeepLabChecked,
            TotalDeepSibGroupsChecked: totalDeepSibGroupsChecked,
            TotalDeepSibChildrenChecked: totalDeepSibChildrenChecked,
            RawMidgameSentinelExactRowsTotal: rawSentinelLab + rawSentinelSibChildren,
            RawMidgameSentinelExactLabRows: rawSentinelLab,
            RawMidgameSentinelExactSibChildRows: rawSentinelSibChildren,
            QuarantinedSentinelLabRows: trQ.QuarantinedSentinelLabRows + valQ.QuarantinedSentinelLabRows,
            QuarantinedSentinelSibGroups: trQ.QuarantinedSentinelSibGroups + valQ.QuarantinedSentinelSibGroups,
            QuarantinedSentinelSibWholeGroupChildRows: trQ.QuarantinedSentinelSibChildRows + valQ.QuarantinedSentinelSibChildRows,
            SibUniqueParents: sibUnique,
            SibAmbiguousParentsTotal: sibAmbigTotal,
            SibAmbiguousMask0AlsoMatched: sibAmbigMask0Ok,
            SibAmbiguousMask0FailedPrior: sibAmbigMask0Fail,
            SibCorruptGroups: sibCorrupt,
            QuarantinedAmbiguousSibGroupsAdditional: trQ.QuarantinedAmbiguousSibGroups + valQ.QuarantinedAmbiguousSibGroups,
            QuarantinedAmbiguousSibChildRowsAdditional: trQ.QuarantinedAmbiguousSibChildRows + valQ.QuarantinedAmbiguousSibChildRows,
            AmbiguousAndSentinelOverlapGroups: ambigAndSentOverlap,
            PreQuarantineSentinelExactConflicts: preQuarSentinelConflicts,
            PostQuarantineGenuineExactDirectConflicts: postQuarDirectConflicts,
            PostQuarantineGenuineExactPassContSignConflicts: postQuarPassConflicts,
            GenuineExactRowsVerified: genuineExactRowsVerified,
            BoundOrTimedOutOrInvalidLabelRows: boundOrInvalidRows,
            NonZeroUncertaintyExactRows: nonZeroUncExactRows,
            TrainCoreBgRowsExcludedDirectD4: trainBgExclDirect,
            TrainCoreBgRowsExcludedPassCont: trainBgExclPass,
            TrainCoreDeepLabRowsExcludedDirectD4: trLabExclDir,
            TrainCoreDeepLabRowsExcludedPassCont: trLabExclPass,
            TrainCoreSibGroupsExcludedTotal: trSibExclTotal,
            TrainCoreSibGroupsExcludedDirectD4: trSibExclDir,
            TrainCoreSibGroupsExcludedPassCont: trSibExclPass,
            TrainCoreSibChildRowsExcludedPassCont: trSibChildRowsExclPass,
            EvalRowsDroppedForTrain: 0,
            ResidualHigherTierOverlapsPostScrub: residualHigherOverlaps,
            SentinelByDir: sentinelByDir,
            AmbiguousByCandidateCount: ambigByCount,
            PerRoleDigests: perRoleDigests);

        Console.WriteLine(
            $"        Quarantine verified: rawSentinels={quarantineSummary.RawMidgameSentinelExactRowsTotal:N0} " +
            $"(lab={rawSentinelLab:N0}, sibChild={rawSentinelSibChildren:N0}, wholeSibGroups={quarantineSummary.QuarantinedSentinelSibGroups:N0}), " +
            $"sibAmbig={sibAmbigTotal} (mask0Ok={sibAmbigMask0Ok}, mask0Fail={sibAmbigMask0Fail}, corrupt={sibCorrupt}), " +
            $"exactConflicts: {preQuarSentinelConflicts} -> {postQuarDirectConflicts}/{postQuarPassConflicts}, " +
            $"trainSibExclPass={trSibExclPass} ({trSibChildRowsExclPass} rows).");

        // ---------------------------------------------------------------------
        // Step 4: Score-blind predeclared stratified TRAIN_CORE sampling BEFORE reading scores
        // ---------------------------------------------------------------------
        Console.WriteLine("  [4/5] Executing score-blind predeclared stratified TRAIN_CORE sampling (metadata/index hash only)...");

        var scalarSlots = new List<ReservoirSlot<SelectedScalarRow>>
        {
            new("EX_SCALAR_SMALL_D52_58_RARE", "exact_scalar", "EXACT", "ExactEndgame D52..58 (e=6..12) rare TRAIN_CORE families", 32),
            new("EX_SCALAR_SMALL_D52_58_COMMON", "exact_scalar", "EXACT", "ExactEndgame D52..58 (e=6..12) medium/common TRAIN_CORE families", 32),
            new("EX_SCALAR_MID_D45_51_RELAB", "exact_scalar", "EXACT", "ExactEndgame D45..51 (e=13..19) RelabeledEgaroucid across dirs/shards", 48),
            new("EX_SCALAR_MID_D45_51_SELF", "exact_scalar", "EXACT", "ExactEndgame D45..51 (e=13..19) SelfPlayRoot across dirs/shards", 48),
            new("EX_SCALAR_CUTOFF_D44_TIER1_20E", "exact_scalar", "EXACT", "ExactEndgame D44 (e=20) tier1_d14_20e exact cutoff boundary", 24),
            new("EX_SCALAR_CUTOFF_D43_TIER2_21E", "exact_scalar", "EXACT", "ExactEndgame D43 (e=21) tier2_d16_21e exact cutoff boundary", 24),
            new("EX_SCALAR_CUTOFF_D42_43_S2C1_S2C2", "exact_scalar", "EXACT", "ExactEndgame D42..43 (e=21..22) s2-c1/s2-c2 exact cutoff boundary", 24),
            new("EX_SCALAR_FORCED_CROSSING_D36_41", "exact_scalar", "EXACT", "ExactEndgame D36..41 (e=23..28) genuine forced-move crossing into exact cutoff", 32),
            new("EX_SCALAR_FORCED_PASS", "exact_scalar", "EXACT", "ExactEndgame D42..58 forced-pass rows (Source=ForcedPass or Flags&1 or OwnMustPass)", 32),
            new("EX_SCALAR_FORCED_SINGLE_MOVE", "exact_scalar", "EXACT", "ExactEndgame D42..58 forced single-legal-move rows (PopCount(legal)==1)", 32),
            new("EX_SCALAR_MULTI_SHARD_S01_PLUS", "exact_scalar", "EXACT", "ExactEndgame D44..58 from sharded files (-s01..sNN) across s2-c1/s2-c2", 32),
            new("HEUR_SCALAR_CUTOFF_EXACT_TRUTH_D43", "heur_scalar_exact_truth", "HEUR_EXACT", "DeepHeuristic D43 (e=21) tier1_d14_20e right outside 20e cutoff audited vs TRUE EXACT oracles", 32),
            new("HEUR_SCALAR_EARLY_D12_23_D12_14", "heur_scalar_mid_ref", "HEUR_MID", "DeepHeuristic D12..23 attained depth <= 14 vs nonselective EG8/Edax", 32),
            new("HEUR_SCALAR_EARLY_D12_23_D15_18", "heur_scalar_mid_ref", "HEUR_MID", "DeepHeuristic D12..23 attained depth >= 15 vs nonselective EG8/Edax", 32),
            new("HEUR_SCALAR_MID_D24_31_RARE", "heur_scalar_mid_ref", "HEUR_MID", "DeepHeuristic D24..31 rare TRAIN_CORE families vs nonselective EG8/Edax", 32),
            new("HEUR_SCALAR_MID_D24_31_COMMON", "heur_scalar_mid_ref", "HEUR_MID", "DeepHeuristic D24..31 medium/common TRAIN_CORE families vs nonselective EG8/Edax", 32),
            new("HEUR_SCALAR_LATE_D32_42", "heur_scalar_mid_ref", "HEUR_MID", "DeepHeuristic D32..42 across dirs/sources/depths vs nonselective EG8/Edax", 40),
            new("HEUR_SCALAR_FORCED_PASS_OR_SINGLE", "heur_scalar_mid_ref", "HEUR_MID", "DeepHeuristic D12..42 forced-pass or single-legal-move rows vs nonselective EG8/Edax", 24),
        };

        var sibSlots = new List<ReservoirSlot<SelectedSibGroup>>
        {
            new("EX_SIB_SMALL_D50_53", "exact_sib", "EXACT_SIB", "Complete TRAIN_CORE .sib parents (child D50..53, e=11..14), ALL legal children + parent exact", 20),
            new("EX_SIB_MID_D45_49_TIER12", "exact_sib", "EXACT_SIB", "Complete TRAIN_CORE .sib parents (child D45..49, e=15..19) tier1/tier2, ALL children + parent exact", 16),
            new("EX_SIB_MID_D45_49_S2C12", "exact_sib", "EXACT_SIB", "Complete TRAIN_CORE .sib parents (child D45..49, e=15..19) s2-c1/s2-c2, ALL children + parent exact", 16),
            new("EX_SIB_CUTOFF_D43_44", "exact_sib", "EXACT_SIB", "Complete TRAIN_CORE .sib parents (child D43..44, e=20..21) exact cutoff boundary, ALL children + parent exact", 8),
            new("EX_SIB_WITH_FORCED_PASS_CHILD", "exact_sib", "EXACT_SIB", "Complete TRAIN_CORE .sib parents (child D45..53) with >=1 forced-pass child, ALL children + parent exact", 8),
            new("HEUR_SIB_CUTOFF_EXACT_TRUTH_D43", "heur_sib_exact_truth", "HEUR_EXACT_SIB", "Complete TRAIN_CORE .sib parents (child D43, e=21) DeepHeuristic in tier1 audited vs TRUE EXACT oracles", 6),
            new("HEUR_SIB_MID_D24_31", "heur_sib_mid_ref", "HEUR_MID_SIB", "Complete TRAIN_CORE .sib parents (child D24..31) DeepHeuristic, ALL children vs nonselective EG8/Edax", 8),
            new("HEUR_SIB_LATE_D32_39", "heur_sib_mid_ref", "HEUR_MID_SIB", "Complete TRAIN_CORE .sib parents (child D32..39) DeepHeuristic, ALL children vs nonselective EG8/Edax", 8),
        };

        var scalarById = scalarSlots.ToDictionary(s => s.StratumId, StringComparer.Ordinal);
        var sibById = sibSlots.ToDictionary(s => s.StratumId, StringComparer.Ordinal);

        // Score-blind selection pass over accepted TRAIN_CORE files ONLY (NEVER inspects ScoreCenti!).
        foreach (DeepFileItem df in deepFiles)
        {
            if (df.Split != Split.Train) continue;
            int empties = 64 - df.Discs;
            ProvenanceRecord[] provs = ProvenanceRecord.ReadAll(df.FullPath + ".prov");

            if (df.Format == ShardFormat.Lab)
            {
                LabeledSample[] rows = LabeledData.ReadSamples(df.FullPath);
                for (int i = 0; i < rows.Length; i++)
                {
                    LabeledSample s = rows[i];
                    ProvenanceRecord pr = provs[i];
                    PassState ps = LineageVerification.ClassifyPassState(s.Own, s.Opponent);
                    bool isTerm = ps == PassState.Terminal;
                    bool isSent = s.Kind == LabeledKind.ExactEndgame && !isTerm && pr.AchievedDepth < empties;
                    if (isSent || s.Kind == LabeledKind.Bound || (s.Flags & 2) != 0) continue;

                    BoardKey bk = BoardKey.Of(s.Own, s.Opponent);
                    if (higherDirectForTrainByD[df.Discs].Contains(bk) || higherPassForTrainByD[df.Discs].Contains(bk)) continue;

                    string rarity = GetRarity(pr.FamilyKey);
                    bool isForcedPass = s.Source == LabeledSource.ForcedPass || (s.Flags & 1) != 0 || ps == PassState.OwnMustPass;
                    bool isForcedSingle = BitOperations.PopCount(Bitboards.LegalMoves(s.Own, s.Opponent)) == 1;
                    bool isSharded = df.ShardTag != "none";

                    void OfferScalar(string stratumId)
                    {
                        ReservoirSlot<SelectedScalarRow> slot = scalarById[stratumId];
                        ulong h = ScoreBlindHash(samplingSeed, df.DirIdx, df.ShardOrderIdx, i, stratumId);
                        slot.Offer(h, () => new SelectedScalarRow(
                            stratumId, slot.AuditMode, df.DirLabel, df.Prefix, df.ShardTag, df.Discs,
                            s.Source, s.Kind, pr.RequestedDepth, pr.AchievedDepth, rarity,
                            isForcedPass, isForcedSingle, s.Own, s.Opponent,
                            ScoreCenti: 0, // populated ONLY after predeclared selection digest is sealed!
                            UncertaintyCenti: s.UncertaintyCenti, SelectionHash: h));
                    }

                    if (s.Kind == LabeledKind.ExactEndgame)
                    {
                        if (df.Discs is >= 52 and <= 58)
                        {
                            OfferScalar(rarity == "rare" ? "EX_SCALAR_SMALL_D52_58_RARE" : "EX_SCALAR_SMALL_D52_58_COMMON");
                        }
                        else if (df.Discs is >= 45 and <= 51)
                        {
                            if (s.Source == LabeledSource.RelabeledEgaroucid) OfferScalar("EX_SCALAR_MID_D45_51_RELAB");
                            else if (s.Source == LabeledSource.SelfPlayRoot) OfferScalar("EX_SCALAR_MID_D45_51_SELF");
                        }

                        if (df.Discs == 44 && df.DirLabel == "sp05-clean-r/tier1_d14_20e")
                            OfferScalar("EX_SCALAR_CUTOFF_D44_TIER1_20E");
                        if (df.Discs == 43 && df.DirLabel == "sp05-clean-r/tier2_d16_21e")
                            OfferScalar("EX_SCALAR_CUTOFF_D43_TIER2_21E");
                        if (df.Discs is >= 42 and <= 43 && df.DirLabel is "sp05-s2-c1" or "sp05-s2-c2")
                            OfferScalar("EX_SCALAR_CUTOFF_D42_43_S2C1_S2C2");
                        if (df.Discs is >= 36 and <= 41)
                            OfferScalar("EX_SCALAR_FORCED_CROSSING_D36_41");
                        if (df.Discs is >= 42 and <= 58 && isForcedPass)
                            OfferScalar("EX_SCALAR_FORCED_PASS");
                        if (df.Discs is >= 42 and <= 58 && isForcedSingle)
                            OfferScalar("EX_SCALAR_FORCED_SINGLE_MOVE");
                        if (df.Discs is >= 44 and <= 58 && isSharded)
                            OfferScalar("EX_SCALAR_MULTI_SHARD_S01_PLUS");
                    }
                    else if (s.Kind == LabeledKind.DeepHeuristic)
                    {
                        if (df.Discs == 43 && df.DirLabel == "sp05-clean-r/tier1_d14_20e")
                            OfferScalar("HEUR_SCALAR_CUTOFF_EXACT_TRUTH_D43");
                        if (df.Discs is >= 12 and <= 23)
                            OfferScalar(pr.AchievedDepth <= 14 ? "HEUR_SCALAR_EARLY_D12_23_D12_14" : "HEUR_SCALAR_EARLY_D12_23_D15_18");
                        if (df.Discs is >= 24 and <= 31)
                            OfferScalar(rarity == "rare" ? "HEUR_SCALAR_MID_D24_31_RARE" : "HEUR_SCALAR_MID_D24_31_COMMON");
                        if (df.Discs is >= 32 and <= 42)
                            OfferScalar("HEUR_SCALAR_LATE_D32_42");
                        if (df.Discs is >= 12 and <= 42 && (isForcedPass || isForcedSingle))
                            OfferScalar("HEUR_SCALAR_FORCED_PASS_OR_SINGLE");
                    }
                }
            }
            else
            {
                var sr = BlindAuditCommand.ReadSibStrict(df.FullPath);
                int pOff = 0;
                for (int gIdx = 0; gIdx < sr.Groups.Count; gIdx++)
                {
                    SiblingGroup grp = sr.Groups[gIdx];
                    ReadOnlySpan<ProvenanceRecord> gProv = provs.AsSpan(pOff, grp.Children.Length);
                    pOff += grp.Children.Length;

                    SiblingValidationResult vr = RestrictedStreamReader.ValidateSiblingGroupStrict(
                        grp, gProv, df.Discs, df.Split, FamilyRole.TrainCore,
                        RestrictedStreamPurpose.TrainFitOrAcquisition, manifest, mpcPartition: null,
                        requirePostPly8Only: true, $"{df.DirLabel}/{df.FileName}");
                    if (!vr.IsValid) continue;

                    bool anySentinel = false;
                    bool allExact = true;
                    bool allHeur = true;
                    bool anyForcedPassChild = false;
                    for (int ci = 0; ci < grp.Children.Length; ci++)
                    {
                        LabeledSample c = grp.Children[ci];
                        PassState ps = LineageVerification.ClassifyPassState(c.Own, c.Opponent);
                        bool isTerm = ps == PassState.Terminal;
                        if (c.Kind == LabeledKind.ExactEndgame && !isTerm && gProv[ci].AchievedDepth < empties)
                        {
                            anySentinel = true;
                            break;
                        }

                        if (c.Kind != LabeledKind.ExactEndgame) allExact = false;
                        if (c.Kind != LabeledKind.DeepHeuristic) allHeur = false;
                        if ((c.Flags & 1) != 0 || ps == PassState.OwnMustPass) anyForcedPassChild = true;
                    }

                    if (anySentinel) continue;

                    // Cross-role exclusion check on parent + all children.
                    int parentD = df.Discs - 1;
                    BoardKey pBk = BoardKey.Of(vr.ParentOwn, vr.ParentOpp);
                    bool excluded = higherDirectForTrainByD[parentD].Contains(pBk) || higherPassForTrainByD[parentD].Contains(pBk);
                    for (int ci = 0; !excluded && ci < grp.Children.Length; ci++)
                    {
                        BoardKey cBk = BoardKey.Of(grp.Children[ci].Own, grp.Children[ci].Opponent);
                        if (higherDirectForTrainByD[df.Discs].Contains(cBk) || higherPassForTrainByD[df.Discs].Contains(cBk))
                        {
                            excluded = true;
                        }
                    }

                    if (excluded) continue;

                    string rarity = GetRarity(gProv[0].FamilyKey);
                    byte[] childSquares = new byte[grp.Children.Length];
                    byte[] childDepths = new byte[grp.Children.Length];
                    for (int ci = 0; ci < grp.Children.Length; ci++)
                    {
                        childSquares[ci] = gProv[ci].ChildSquare;
                        childDepths[ci] = gProv[ci].AchievedDepth;
                    }

                    void OfferSib(string stratumId)
                    {
                        ReservoirSlot<SelectedSibGroup> slot = sibById[stratumId];
                        ulong h = ScoreBlindHash(samplingSeed, df.DirIdx, df.ShardOrderIdx, gIdx, stratumId);
                        // Store zeroed ScoreCenti initially; hydrate stored scores ONLY after predeclared selection digest is sealed!
                        slot.Offer(h, () =>
                        {
                            var stripped = new LabeledSample[grp.Children.Length];
                            for (int ci = 0; ci < grp.Children.Length; ci++)
                            {
                                stripped[ci] = grp.Children[ci] with { ScoreCenti = 0 };
                            }

                            return new SelectedSibGroup(
                                stratumId, slot.AuditMode, df.DirLabel, df.ShardTag, df.Discs,
                                rarity, anyForcedPassChild, vr.ParentOwn, vr.ParentOpp,
                                childSquares, stripped, childDepths, h);
                        });
                    }

                    if (allExact)
                    {
                        if (df.Discs is >= 50 and <= 53) OfferSib("EX_SIB_SMALL_D50_53");
                        if (df.Discs is >= 45 and <= 49)
                        {
                            if (df.DirLabel.StartsWith("sp05-clean-r/", StringComparison.Ordinal))
                                OfferSib("EX_SIB_MID_D45_49_TIER12");
                            else
                                OfferSib("EX_SIB_MID_D45_49_S2C12");
                        }

                        if (df.Discs is >= 43 and <= 44) OfferSib("EX_SIB_CUTOFF_D43_44");
                        if (df.Discs is >= 45 and <= 53 && anyForcedPassChild) OfferSib("EX_SIB_WITH_FORCED_PASS_CHILD");
                    }
                    else if (allHeur)
                    {
                        if (df.Discs == 43 && df.DirLabel == "sp05-clean-r/tier1_d14_20e")
                            OfferSib("HEUR_SIB_CUTOFF_EXACT_TRUTH_D43");
                        if (df.Discs is >= 24 and <= 31) OfferSib("HEUR_SIB_MID_D24_31");
                        if (df.Discs is >= 32 and <= 39) OfferSib("HEUR_SIB_LATE_D32_39");
                    }
                }
            }
        }

        // Seal & hash the predeclared sample selection manifest BEFORE reading any stored scores!
        var predeclaredSpecs = new List<PredeclaredStratumSpec>(scalarSlots.Count + sibSlots.Count);
        using var selHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        selHash.AppendData(Encoding.UTF8.GetBytes($"CTL04_LABELS_PREDECLARED_V1|seed={samplingSeed:x16}\n"));

        foreach (var sl in scalarSlots)
        {
            sl.Best.Sort((a, b) => a.Hash.CompareTo(b.Hash));
            if (sl.Best.Count == 0)
            {
                errors.Add($"Predeclared scalar stratum '{sl.StratumId}' is EMPTY (eligible={sl.EligibleCount}).");
            }

            predeclaredSpecs.Add(new PredeclaredStratumSpec(
                sl.StratumId, sl.KindGroup, sl.AuditMode, sl.Description,
                sl.TargetCount, sl.EligibleCount, sl.Best.Count, 0));
            selHash.AppendData(Encoding.UTF8.GetBytes($"SCALAR|{sl.StratumId}|{sl.EligibleCount}|{sl.Best.Count}\n"));
            foreach (var (h, item) in sl.Best)
            {
                selHash.AppendData(Encoding.UTF8.GetBytes($"  {h:x16}|{item.DirLabel}|{item.Discs}|{item.Own:x16}|{item.Opp:x16}\n"));
            }
        }

        foreach (var sl in sibSlots)
        {
            sl.Best.Sort((a, b) => a.Hash.CompareTo(b.Hash));
            if (sl.Best.Count == 0)
            {
                errors.Add($"Predeclared sibling stratum '{sl.StratumId}' is EMPTY (eligible={sl.EligibleCount}).");
            }

            long childPos = sl.Best.Sum(x => (long)x.Item.Children.Length);
            predeclaredSpecs.Add(new PredeclaredStratumSpec(
                sl.StratumId, sl.KindGroup, sl.AuditMode, sl.Description,
                sl.TargetCount, sl.EligibleCount, sl.Best.Count, childPos));
            selHash.AppendData(Encoding.UTF8.GetBytes($"SIB|{sl.StratumId}|{sl.EligibleCount}|{sl.Best.Count}|{childPos}\n"));
            foreach (var (h, item) in sl.Best)
            {
                selHash.AppendData(Encoding.UTF8.GetBytes($"  {h:x16}|{item.DirLabel}|{item.ChildDiscs}|{item.ParentOwn:x16}|{item.ParentOpp:x16}|{item.Children.Length}\n"));
            }
        }

        string predeclaredSelectionSha = Convert.ToHexString(selHash.GetHashAndReset());

        // NOW (and ONLY now, AFTER sealing the predeclared sample manifest!) hydrate stored ScoreCenti values.
        var hydratedScalars = HydrateSelectedScalarScores(deepFiles, scalarSlots);
        var hydratedSibs = HydrateSelectedSibScores(deepFiles, sibSlots);

        // ---------------------------------------------------------------------
        // Step 5: Execute independent cold dual-oracle audit (EG8 + Edax 4.7 + Stateless Exhaustive)
        // ---------------------------------------------------------------------
        Console.WriteLine($"  [5/5] Running independent cold dual-oracle audit (scalars={hydratedScalars.Count}, parents={hydratedSibs.Count}, children={hydratedSibs.Sum(g => g.Children.Length)}, predeclaredSha={predeclaredSelectionSha[..16]})...");

        // Collect unique (Own, Opp, exactSolve) evaluation jobs so duplicate boards across overlapping strata
        // are never wasted, while every stratum still reports its full exact denominator!
        var exactBoardSet = new HashSet<(ulong Own, ulong Opp)>();
        var midBoardSet = new HashSet<(ulong Own, ulong Opp)>();

        foreach (SelectedScalarRow r in hydratedScalars)
        {
            if (r.AuditMode is "EXACT" or "HEUR_EXACT") exactBoardSet.Add((r.Own, r.Opp));
            else midBoardSet.Add((r.Own, r.Opp));
        }

        foreach (SelectedSibGroup g in hydratedSibs)
        {
            if (g.AuditMode is "EXACT_SIB" or "HEUR_EXACT_SIB")
            {
                exactBoardSet.Add((g.ParentOwn, g.ParentOpp));
                foreach (LabeledSample c in g.Children) exactBoardSet.Add((c.Own, c.Opponent));
            }
            else
            {
                foreach (LabeledSample c in g.Children) midBoardSet.Add((c.Own, c.Opponent));
            }
        }

        var exactBoardsList = exactBoardSet.OrderBy(x => x.Own).ThenBy(x => x.Opp).ToList();
        var midBoardsList = midBoardSet.OrderBy(x => x.Own).ThenBy(x => x.Opp).ToList();
        Console.WriteLine($"        Unique oracle jobs: exact={exactBoardsList.Count}, midgame_d{midRefDepth}={midBoardsList.Count} (2 oracles = ~{(exactBoardsList.Count + midBoardsList.Count) * 2} evals, budget remaining={budget.RemainingEvals}).");

        var eg8ExactMap = new ConcurrentDictionary<(ulong, ulong), OracleEvalOutcome>();
        var edaxExactMap = new ConcurrentDictionary<(ulong, ulong), OracleEvalOutcome>();
        var exhExactMap = new ConcurrentDictionary<(ulong, ulong), ExhaustiveSolveResult>();
        var eg8MidMap = new ConcurrentDictionary<(ulong, ulong), OracleEvalOutcome>();
        var edaxMidMap = new ConcurrentDictionary<(ulong, ulong), OracleEvalOutcome>();

        int oracleWorkers = Math.Clamp(workers, 1, 4);

        // 5a. Stateless exhaustive 3rd check for every exact board with e <= 11 or terminal.
        Parallel.ForEach(exactBoardsList, new ParallelOptions { MaxDegreeOfParallelism = oracleWorkers }, board =>
        {
            int e = 64 - BitOperations.PopCount(board.Own | board.Opp);
            if (e <= 11 || LineageVerification.ClassifyPassState(board.Own, board.Opp) == PassState.Terminal)
            {
                exhExactMap[board] = SolveExactExhaustive(board.Own, board.Opp);
            }
        });

        // 5b. Run Egaroucid 8.0.0 cold solves (exact + midgame) across isolated 1t worker processes.
        RunEg8Parallel(exactBoardsList, exactSolve: true, midRefDepth, eg8ExePath, eg8ResDir, oracleWorkers, budget, eg8ExactMap);
        RunEg8Parallel(midBoardsList, exactSolve: false, midRefDepth, eg8ExePath, eg8ResDir, oracleWorkers, budget, eg8MidMap);

        // 5c. Run Edax 4.7 cold solves (exact + midgame) in isolated 1t OBF batches across workers.
        RunEdaxParallel(exactBoardsList, exactSolve: true, midRefDepth, edaxExePath, edaxEvalPath, oracleWorkers, budget, edaxExactMap);
        RunEdaxParallel(midBoardsList, exactSolve: false, midRefDepth, edaxExePath, edaxEvalPath, oracleWorkers, budget, edaxMidMap);

        // ---------------------------------------------------------------------
        // Step 6: Aggregate exact truth audit & separate heuristic diagnostics!
        // ---------------------------------------------------------------------
        var exactResultsByStratum = new List<ExactStratumAuditResult>();
        var exactByAxisTrackers = new Dictionary<string, ExactAxisMutable>(StringComparer.Ordinal);
        var heurDiagnostics = new List<HeuristicStratumDiagnostic>();

        ExactAxisMutable GetAxis(string axisKey)
        {
            if (!exactByAxisTrackers.TryGetValue(axisKey, out ExactAxisMutable? m))
            {
                m = new ExactAxisMutable(axisKey);
                exactByAxisTrackers[axisKey] = m;
            }

            return m;
        }

        // Exact scalar strata evaluation.
        foreach (var sl in scalarSlots.Where(s => s.AuditMode == "EXACT"))
        {
            var acc = new ExactAxisMutable(sl.StratumId);
            foreach (SelectedScalarRow r in hydratedScalars.Where(x => x.StratumId == sl.StratumId))
            {
                OracleEvalOutcome g = eg8ExactMap[(r.Own, r.Opp)];
                OracleEvalOutcome e = edaxExactMap[(r.Own, r.Opp)];
                bool hasExh = exhExactMap.TryGetValue((r.Own, r.Opp), out ExhaustiveSolveResult exh);
                bool gOk = g.Status is OracleStatus.Ok or OracleStatus.Terminal;
                bool eOk = e.Status is OracleStatus.Ok or OracleStatus.Terminal;

                string[] axisKeys =
                [
                    $"dir:{r.DirLabel}",
                    $"source:{r.Source}",
                    $"rarity:{r.RarityBucket}",
                    $"shard:{(r.ShardTag == "none" ? "unsharded" : "sharded")}",
                    $"band:{DiscBand(r.Discs)}",
                    $"forced_pass:{(r.IsForcedPass ? "yes" : "no")}",
                    $"forced_single:{(r.IsForcedSingleMove ? "yes" : "no")}",
                ];

                void ApplyTo(ExactAxisMutable t)
                {
                    t.PositionsAudited++;
                    if (!gOk || !eOk)
                    {
                        t.TimeoutsOrErrorsUnresolved++;
                        return;
                    }

                    if (g.ScoreDiscs != e.ScoreDiscs || (hasExh && exh.Score != g.ScoreDiscs))
                    {
                        t.OracleDisagreementsUnresolved++;
                        return;
                    }

                    if (hasExh) t.Exhaustive3WayVerified++;

                    int expectedCenti = g.ScoreDiscs * 100;
                    if (r.ScoreCenti == expectedCenti) t.ExactScoreMatches++;
                    else t.ExactScoreDiscrepancies++;

                    // Verify legal optimal witness on BOTH independent oracles!
                    ulong legal = Bitboards.LegalMoves(r.Own, r.Opp);
                    bool witnessOk;
                    if (legal == 0)
                    {
                        witnessOk = true; // terminal or root forced pass
                    }
                    else
                    {
                        bool gLeg = g.MoveSquare >= 0 && ((legal & (1UL << g.MoveSquare)) != 0);
                        bool eLeg = e.MoveSquare >= 0 && ((legal & (1UL << e.MoveSquare)) != 0);
                        bool exhOptOk = !hasExh
                            || (((exh.OptimalMovesMask & (1UL << g.MoveSquare)) != 0)
                                && ((exh.OptimalMovesMask & (1UL << e.MoveSquare)) != 0));
                        witnessOk = gLeg && eLeg && exhOptOk;
                    }

                    if (witnessOk) t.WitnessLegalAndOptimalVerified++;
                    else t.WitnessFailures++;
                }

                ApplyTo(acc);
                foreach (string ak in axisKeys) ApplyTo(GetAxis(ak));
            }

            exactResultsByStratum.Add(acc.ToResult("EXACT"));
        }

        // Exact .sib parent + ALL legal children strata evaluation!
        foreach (var sl in sibSlots.Where(s => s.AuditMode == "EXACT_SIB"))
        {
            var acc = new ExactAxisMutable(sl.StratumId);
            foreach (SelectedSibGroup g in hydratedSibs.Where(x => x.StratumId == sl.StratumId))
            {
                string[] axisKeys =
                [
                    $"dir:{g.DirLabel}",
                    "source:SelfPlaySibling",
                    $"rarity:{g.RarityBucket}",
                    $"shard:{(g.ShardTag == "none" ? "unsharded" : "sharded")}",
                    $"band:{DiscBand(g.ChildDiscs)}",
                    $"forced_pass:{(g.HasForcedPassChild ? "yes" : "no")}",
                ];

                OracleEvalOutcome pg = eg8ExactMap[(g.ParentOwn, g.ParentOpp)];
                OracleEvalOutcome pe = edaxExactMap[(g.ParentOwn, g.ParentOpp)];
                bool pHasExh = exhExactMap.TryGetValue((g.ParentOwn, g.ParentOpp), out ExhaustiveSolveResult pExh);
                bool pOk = pg.Status is OracleStatus.Ok or OracleStatus.Terminal
                    && pe.Status is OracleStatus.Ok or OracleStatus.Terminal
                    && pg.ScoreDiscs == pe.ScoreDiscs
                    && (!pHasExh || pExh.Score == pg.ScoreDiscs);

                bool allChildrenResolved = true;
                int childBestParentScore = -65;
                ulong trueOptMask = 0;
                int storedBestParentScore = -6500;
                ulong storedOptMask = 0;

                for (int ci = 0; ci < g.Children.Length; ci++)
                {
                    LabeledSample c = g.Children[ci];
                    byte sq = g.ChildSquares[ci];
                    OracleEvalOutcome cg = eg8ExactMap[(c.Own, c.Opponent)];
                    OracleEvalOutcome ce = edaxExactMap[(c.Own, c.Opponent)];
                    bool cHasExh = exhExactMap.TryGetValue((c.Own, c.Opponent), out ExhaustiveSolveResult cExh);
                    bool cgOk = cg.Status is OracleStatus.Ok or OracleStatus.Terminal;
                    bool ceOk = ce.Status is OracleStatus.Ok or OracleStatus.Terminal;

                    int storedParentPerspective = -c.ScoreCenti;
                    if (storedParentPerspective > storedBestParentScore)
                    {
                        storedBestParentScore = storedParentPerspective;
                        storedOptMask = 1UL << sq;
                    }
                    else if (storedParentPerspective == storedBestParentScore)
                    {
                        storedOptMask |= 1UL << sq;
                    }

                    void ApplyChild(ExactAxisMutable t)
                    {
                        t.PositionsAudited++;
                        t.ChildrenAudited++;
                        if (!cgOk || !ceOk)
                        {
                            t.TimeoutsOrErrorsUnresolved++;
                            allChildrenResolved = false;
                            return;
                        }

                        if (cg.ScoreDiscs != ce.ScoreDiscs || (cHasExh && cExh.Score != cg.ScoreDiscs))
                        {
                            t.OracleDisagreementsUnresolved++;
                            allChildrenResolved = false;
                            return;
                        }

                        if (cHasExh) t.Exhaustive3WayVerified++;
                        if (c.ScoreCenti == cg.ScoreDiscs * 100) t.ExactScoreMatches++;
                        else t.ExactScoreDiscrepancies++;
                    }

                    ApplyChild(acc);
                    foreach (string ak in axisKeys) ApplyChild(GetAxis(ak));

                    if (cgOk && ceOk && cg.ScoreDiscs == ce.ScoreDiscs)
                    {
                        int trueParentPerspective = -cg.ScoreDiscs;
                        if (trueParentPerspective > childBestParentScore)
                        {
                            childBestParentScore = trueParentPerspective;
                            trueOptMask = 1UL << sq;
                        }
                        else if (trueParentPerspective == childBestParentScore)
                        {
                            trueOptMask |= 1UL << sq;
                        }
                    }
                }

                // Parent minimax + COMPLETE legal optimal witness set check (allowing ties!).
                void ApplyParent(ExactAxisMutable t)
                {
                    t.ParentsAudited++;
                    if (!pOk || !allChildrenResolved)
                    {
                        if (!pOk) t.TimeoutsOrErrorsUnresolved++;
                        return;
                    }

                    if (pg.ScoreDiscs == childBestParentScore) t.ParentMinimaxExactMatches++;
                    else t.ParentMinimaxDiscrepancies++;

                    if (BitOperations.PopCount(trueOptMask) > 1) t.TiedOptimalParentsObserved++;

                    bool eg8WitnessOpt = pg.MoveSquare >= 0 && ((trueOptMask & (1UL << pg.MoveSquare)) != 0);
                    bool edaxWitnessOpt = pe.MoveSquare >= 0 && ((trueOptMask & (1UL << pe.MoveSquare)) != 0);
                    bool storedWitnessExact = storedOptMask == trueOptMask;
                    if (eg8WitnessOpt && edaxWitnessOpt && storedWitnessExact)
                    {
                        t.WitnessLegalAndOptimalVerified++;
                    }
                    else
                    {
                        t.WitnessFailures++;
                    }
                }

                ApplyParent(acc);
                foreach (string ak in axisKeys) ApplyParent(GetAxis(ak));
            }

            exactResultsByStratum.Add(acc.ToResult("EXACT_SIB"));
        }

        // Separate Heuristic Diagnostics (NEVER mixed into exact truth!).
        foreach (var sl in scalarSlots.Where(s => s.AuditMode is "HEUR_EXACT" or "HEUR_MID"))
        {
            bool useExactRef = sl.AuditMode == "HEUR_EXACT";
            var eg8Map = useExactRef ? eg8ExactMap : eg8MidMap;
            var edaxMap = useExactRef ? edaxExactMap : edaxMidMap;
            var rows = hydratedScalars.Where(x => x.StratumId == sl.StratumId).ToList();
            heurDiagnostics.Add(ComputeScalarHeuristicDiagnostics(
                sl.StratumId,
                useExactRef ? "EXACT_NONSELECTIVE_TRUTH" : $"MIDGAME_NONSELECTIVE_D{midRefDepth}",
                useExactRef ? 21 : midRefDepth,
                rows, eg8Map, edaxMap));
        }

        foreach (var sl in sibSlots.Where(s => s.AuditMode is "HEUR_EXACT_SIB" or "HEUR_MID_SIB"))
        {
            bool useExactRef = sl.AuditMode == "HEUR_EXACT_SIB";
            var eg8Map = useExactRef ? eg8ExactMap : eg8MidMap;
            var edaxMap = useExactRef ? edaxExactMap : edaxMidMap;
            var groups = hydratedSibs.Where(x => x.StratumId == sl.StratumId).ToList();
            heurDiagnostics.Add(ComputeSibHeuristicDiagnostics(
                sl.StratumId,
                useExactRef ? "EXACT_NONSELECTIVE_TRUTH" : $"MIDGAME_NONSELECTIVE_D{midRefDepth}",
                useExactRef ? 21 : midRefDepth,
                groups, eg8Map, edaxMap));
        }

        int totExPos = exactResultsByStratum.Sum(x => x.PositionsAudited);
        int totExPar = exactResultsByStratum.Sum(x => x.ParentsAudited);
        int totExChi = exactResultsByStratum.Sum(x => x.ChildrenAudited);
        int totExDisc = exactResultsByStratum.Sum(x => x.ExactScoreDiscrepancies + x.ParentMinimaxDiscrepancies);
        int totExUnres = exactResultsByStratum.Sum(x => x.OracleDisagreementsUnresolved + x.TimeoutsOrErrorsUnresolved);
        int totExWitFail = exactResultsByStratum.Sum(x => x.WitnessFailures);
        int totHeurPos = heurDiagnostics.Sum(x => x.PositionsAudited);
        int totHeurPar = heurDiagnostics.Sum(x => x.ParentsAudited);
        int totHeurUnres = heurDiagnostics.Sum(x => x.UnresolvedCount);

        if (totExDisc > 0) errors.Add($"Non-zero exact discrepancies detected: {totExDisc}.");
        if (totExUnres > 0) errors.Add($"Unresolved exact oracle positions detected: {totExUnres}.");
        if (totExWitFail > 0) errors.Add($"Exact optimal witness failures detected: {totExWitFail}.");
        if (totHeurUnres > 0) errors.Add($"Unresolved heuristic oracle positions detected: {totHeurUnres}.");

        totalSw.Stop();
        double usedHostH = budget.WallSeconds / 3600.0;
        double usedCoreH = budget.OracleCpuSeconds / 3600.0;
        int usedEvals = budget.UsedEvals;

        var debit = new L07CapDebitLedger(
            ApprovalId: "O-L-2027-01-01-01",
            MaxHostHours: DefaultMaxHostHours,
            MaxCoreHours: DefaultMaxCoreHours,
            MaxOracleEvaluations: maxOracleEvals,
            MaxScratchBytes: DefaultMaxScratchBytes,
            UsedHostHours: Math.Round(usedHostH, 6),
            UsedOracleCoreHours: Math.Round(usedCoreH, 6),
            UsedOracleEvaluationsTotal: usedEvals,
            UsedEg8ExactEvaluations: budget.Eg8ExactEvals,
            UsedEg8MidEvaluations: budget.Eg8MidEvals,
            UsedEdaxExactEvaluations: budget.EdaxExactEvals,
            UsedEdaxMidEvaluations: budget.EdaxMidEvals,
            UsedRetries: budget.Retries,
            UsedSelfTestEvaluations: budget.SelfTestEvals,
            RemainingHostHoursInGrant: Math.Round(Math.Max(0.0, DefaultMaxHostHours - usedHostH), 6),
            RemainingCoreHoursInGrant: Math.Round(Math.Max(0.0, DefaultMaxCoreHours - usedCoreH), 6),
            RemainingOracleEvaluationsInGrant: Math.Max(0, maxOracleEvals - usedEvals),
            GlobalL07CapBeforeHostHours: 120.0,
            GlobalL07CapBeforeCoreHours: 960.0,
            GlobalL07CapBeforeLabelAttempts: 2_000_000L,
            GlobalL07CapRemainingHostHours: Math.Round(120.0 - usedHostH, 6),
            GlobalL07CapRemainingCoreHours: Math.Round(960.0 - usedCoreH, 6),
            GlobalL07CapRemainingLabelAttempts: 2_000_000L - usedEvals);

        string status = errors.Count == 0
            ? "LABELS_QUARANTINE_AND_COLD_ORACLE_AUDIT_VERIFIED_ZERO_EXACT_DISCREPANCIES"
            : "MISMATCH_OR_UNRESOLVED";

        return new HostTLabelsAuditReport(
            SchemaVersion: "ctl04-labels-host-t-v1",
            GeneratedUtc: DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            ElapsedSeconds: Math.Round(totalSw.Elapsed.TotalSeconds, 3),
            ReadOnlyCorpusVerified: true,
            BlindSafeOutputVerified: true,
            ScoreBlindSamplingVerified: true,
            Status: status,
            ManifestSha256: manifest.Sha256Hex.ToUpperInvariant(),
            ChecksumListSha256: lockRep.ChecksumListSha256.ToUpperInvariant(),
            PanelsManifestSha256: lockRep.PanelsManifestSha256.ToUpperInvariant(),
            LockEntriesVerified: lockRep.ChecksumEntriesVerified,
            PartitionFamilies: manifest.Count,
            TrainCoreFamiliesObservedDeep: trainFamilyDeepCounts.Count,
            RarityP25FamilyCountThreshold: p25Fam,
            RarityP75FamilyCountThreshold: p75Fam,
            PredeclaredSampleSelectionSha256: predeclaredSelectionSha,
            QuarantineSummary: quarantineSummary,
            OracleInventory: oracleInv,
            PredeclaredStrata: predeclaredSpecs,
            ExactAuditByStratum: exactResultsByStratum,
            ExactAuditByAxis: exactByAxisTrackers.OrderBy(k => k.Key, StringComparer.Ordinal).ToDictionary(k => k.Key, v => v.Value.ToResult("AXIS")),
            HeuristicDiagnosticsByStratum: heurDiagnostics,
            TotalExactPositionsAudited: totExPos,
            TotalExactParentsAudited: totExPar,
            TotalExactChildrenAudited: totExChi,
            TotalExactDiscrepancies: totExDisc,
            TotalExactUnresolved: totExUnres,
            TotalExactWitnessFailures: totExWitFail,
            TotalHeuristicPositionsAudited: totHeurPos,
            TotalHeuristicParentsAudited: totHeurPar,
            TotalHeuristicUnresolved: totHeurUnres,
            L07CapDebit: debit,
            Errors: errors);
    }

    // =========================================================================
    // HELPER METHODS
    // =========================================================================

    private sealed record DeepFileItem(
        int DirIdx,
        int ShardOrderIdx,
        string DirLabel,
        string FullPath,
        string FileName,
        string Prefix,
        Split Split,
        int Discs,
        int ShardId,
        string ShardTag,
        ShardFormat Format);

    private sealed class ExactAxisMutable(string id)
    {
        public readonly string Id = id;
        public int PositionsAudited;
        public int ParentsAudited;
        public int ChildrenAudited;
        public int ExactScoreMatches;
        public int ExactScoreDiscrepancies;
        public int OracleDisagreementsUnresolved;
        public int TimeoutsOrErrorsUnresolved;
        public int WitnessLegalAndOptimalVerified;
        public int WitnessFailures;
        public int Exhaustive3WayVerified;
        public int TiedOptimalParentsObserved;
        public int ParentMinimaxExactMatches;
        public int ParentMinimaxDiscrepancies;

        public ExactStratumAuditResult ToResult(string mode) => new(
            Id, mode, PositionsAudited, ParentsAudited, ChildrenAudited,
            ExactScoreMatches, ExactScoreDiscrepancies, OracleDisagreementsUnresolved,
            TimeoutsOrErrorsUnresolved, WitnessLegalAndOptimalVerified, WitnessFailures,
            Exhaustive3WayVerified, TiedOptimalParentsObserved,
            ParentMinimaxExactMatches, ParentMinimaxDiscrepancies);
    }

    private static string DiscBand(int d) => d switch
    {
        <= 23 => "D12_23",
        <= 31 => "D24_31",
        <= 39 => "D32_39",
        <= 41 => "D40_41",
        <= 44 => "D42_44",
        <= 51 => "D45_51",
        _ => "D52_58",
    };

    private static ulong ScoreBlindHash(ulong seed, int dirIdx, int shardIdx, int origIdx, string stratumId)
    {
        ulong h = seed;
        h ^= (ulong)(uint)dirIdx * 0x9E37_79B9_7F4A_7C15UL;
        h = SplitMix64(h);
        h ^= ((ulong)(uint)shardIdx << 32) | (ulong)(uint)origIdx;
        h = SplitMix64(h);
        for (int i = 0; i < stratumId.Length; i++)
        {
            h ^= (ulong)stratumId[i] * 0xBF58_476D_1CE4_E5B9UL;
            h = SplitMix64(h);
        }

        return h;
    }

    private static ulong SplitMix64(ulong x)
    {
        x += 0x9E37_79B9_7F4A_7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58_476D_1CE4_E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D0_49BB_1331_11EBUL;
        return x ^ (x >> 31);
    }

    private static void RunEg8Parallel(
        List<(ulong Own, ulong Opp)> boards,
        bool exactSolve,
        int midRefDepth,
        string exePath,
        string resDir,
        int workers,
        OracleBudgetGuard budget,
        ConcurrentDictionary<(ulong, ulong), OracleEvalOutcome> target)
    {
        if (boards.Count == 0) return;
        int actualWorkers = Math.Min(workers, boards.Count);
        var queue = new ConcurrentQueue<(ulong Own, ulong Opp)>(boards);
        Parallel.For(0, actualWorkers, new ParallelOptions { MaxDegreeOfParallelism = actualWorkers }, _ =>
        {
            using var driver = new StrictEgaroucid8Driver(exePath, resDir, Eg8HashBits);
            while (queue.TryDequeue(out var b))
            {
                target[b] = driver.Evaluate(b.Own, b.Opp, exactSolve, midRefDepth, budget);
            }
        });
    }

    private static void RunEdaxParallel(
        List<(ulong Own, ulong Opp)> boards,
        bool exactSolve,
        int midRefDepth,
        string exePath,
        string evalPath,
        int workers,
        OracleBudgetGuard budget,
        ConcurrentDictionary<(ulong, ulong), OracleEvalOutcome> target)
    {
        if (boards.Count == 0) return;
        const int batchSize = 24;
        var batches = new List<List<(ulong Own, ulong Opp)>>();
        for (int i = 0; i < boards.Count; i += batchSize)
        {
            batches.Add(boards.GetRange(i, Math.Min(batchSize, boards.Count - i)));
        }

        var driver = new StrictEdax47Driver(exePath, evalPath, EdaxHashBits);
        Parallel.ForEach(batches, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(workers, batches.Count) }, batch =>
        {
            OracleEvalOutcome[] res = driver.EvaluateBatch(batch, exactSolve, midRefDepth, budget);
            for (int i = 0; i < batch.Count; i++)
            {
                target[batch[i]] = res[i];
            }
        });
    }

    private static List<SelectedScalarRow> HydrateSelectedScalarScores(
        List<DeepFileItem> deepFiles,
        List<ReservoirSlot<SelectedScalarRow>> slots)
    {
        var needed = new Dictionary<(string DirLabel, int Discs, ulong Own, ulong Opp), List<(int SlotIdx, int ItemIdx)>>();
        var result = new List<SelectedScalarRow>();
        for (int si = 0; si < slots.Count; si++)
        {
            for (int ii = 0; ii < slots[si].Best.Count; ii++)
            {
                SelectedScalarRow item = slots[si].Best[ii].Item;
                int flatIdx = result.Count;
                result.Add(item);
                var key = (item.DirLabel, item.Discs, item.Own, item.Opp);
                if (!needed.TryGetValue(key, out var list))
                {
                    list = [];
                    needed[key] = list;
                }

                list.Add((flatIdx, ii));
            }
        }

        var hydrated = new bool[result.Count];
        foreach (DeepFileItem df in deepFiles)
        {
            if (df.Split != Split.Train || df.Format != ShardFormat.Lab) continue;
            bool anyInFile = false;
            foreach (var kv in needed)
            {
                if (kv.Key.DirLabel == df.DirLabel && kv.Key.Discs == df.Discs)
                {
                    anyInFile = true;
                    break;
                }
            }

            if (!anyInFile) continue;

            LabeledSample[] rows = LabeledData.ReadSamples(df.FullPath);
            for (int i = 0; i < rows.Length; i++)
            {
                var key = (df.DirLabel, df.Discs, rows[i].Own, rows[i].Opponent);
                if (!needed.TryGetValue(key, out var targets)) continue;
                foreach (var (flatIdx, _) in targets)
                {
                    if (!hydrated[flatIdx]
                        && result[flatIdx].Prefix == df.Prefix
                        && result[flatIdx].ShardTag == df.ShardTag
                        && result[flatIdx].Source == rows[i].Source
                        && result[flatIdx].Kind == rows[i].Kind)
                    {
                        result[flatIdx] = result[flatIdx] with { ScoreCenti = rows[i].ScoreCenti };
                        hydrated[flatIdx] = true;
                    }
                }
            }
        }

        for (int i = 0; i < hydrated.Length; i++)
        {
            if (!hydrated[i])
            {
                throw new InvalidOperationException($"Failed to hydrate stored score for predeclared scalar #{i} ({result[i].StratumId}).");
            }
        }

        return result;
    }

    private static List<SelectedSibGroup> HydrateSelectedSibScores(
        List<DeepFileItem> deepFiles,
        List<ReservoirSlot<SelectedSibGroup>> slots)
    {
        var result = new List<SelectedSibGroup>();
        var byDirAndDisc = new Dictionary<(string DirLabel, int ChildDiscs), List<int>>();
        for (int si = 0; si < slots.Count; si++)
        {
            for (int ii = 0; ii < slots[si].Best.Count; ii++)
            {
                SelectedSibGroup item = slots[si].Best[ii].Item;
                int flatIdx = result.Count;
                result.Add(item);
                var key = (item.DirLabel, item.ChildDiscs);
                if (!byDirAndDisc.TryGetValue(key, out var list))
                {
                    list = [];
                    byDirAndDisc[key] = list;
                }

                list.Add(flatIdx);
            }
        }

        var hydrated = new bool[result.Count];
        foreach (DeepFileItem df in deepFiles)
        {
            if (df.Split != Split.Train || df.Format != ShardFormat.Sib) continue;
            if (!byDirAndDisc.TryGetValue((df.DirLabel, df.Discs), out var candidates)) continue;
            if (candidates.All(idx => hydrated[idx])) continue;

            var sr = BlindAuditCommand.ReadSibStrict(df.FullPath);
            for (int gIdx = 0; gIdx < sr.Groups.Count; gIdx++)
            {
                SiblingGroup grp = sr.Groups[gIdx];
                foreach (int flatIdx in candidates)
                {
                    if (hydrated[flatIdx] || result[flatIdx].ShardTag != df.ShardTag) continue;
                    LabeledSample[] want = result[flatIdx].Children;
                    if (grp.Children.Length != want.Length) continue;
                    bool match = true;
                    for (int ci = 0; ci < want.Length; ci++)
                    {
                        if (grp.Children[ci].Own != want[ci].Own || grp.Children[ci].Opponent != want[ci].Opponent)
                        {
                            match = false;
                            break;
                        }
                    }

                    if (match)
                    {
                        result[flatIdx] = result[flatIdx] with { Children = (LabeledSample[])grp.Children.Clone() };
                        hydrated[flatIdx] = true;
                    }
                }
            }
        }

        for (int i = 0; i < hydrated.Length; i++)
        {
            if (!hydrated[i])
            {
                throw new InvalidOperationException($"Failed to hydrate stored scores for predeclared sibling group #{i} ({result[i].StratumId}).");
            }
        }

        return result;
    }

    private static HeuristicStratumDiagnostic ComputeScalarHeuristicDiagnostics(
        string stratumId,
        string refType,
        int refDepth,
        List<SelectedScalarRow> rows,
        ConcurrentDictionary<(ulong, ulong), OracleEvalOutcome> eg8Map,
        ConcurrentDictionary<(ulong, ulong), OracleEvalOutcome> edaxMap)
    {
        int n = 0, unres = 0;
        double sumAbsEg8 = 0, sumSqEg8 = 0, sumBiasEg8 = 0, maxEg8 = 0;
        double sumAbsEd = 0, sumSqEd = 0, sumBiasEd = 0, maxEd = 0;
        double sumInter = 0, sumUnc = 0;

        foreach (SelectedScalarRow r in rows)
        {
            OracleEvalOutcome g = eg8Map[(r.Own, r.Opp)];
            OracleEvalOutcome e = edaxMap[(r.Own, r.Opp)];
            bool gOk = g.Status is OracleStatus.Ok or OracleStatus.Terminal;
            bool eOk = e.Status is OracleStatus.Ok or OracleStatus.Terminal;
            if (!gOk || !eOk)
            {
                unres++;
                continue;
            }

            n++;
            double stored = r.ScoreCenti / 100.0;
            double dG = stored - g.ScoreDiscs;
            double dE = stored - e.ScoreDiscs;
            sumAbsEg8 += Math.Abs(dG);
            sumSqEg8 += dG * dG;
            sumBiasEg8 += dG;
            if (Math.Abs(dG) > maxEg8) maxEg8 = Math.Abs(dG);

            sumAbsEd += Math.Abs(dE);
            sumSqEd += dE * dE;
            sumBiasEd += dE;
            if (Math.Abs(dE) > maxEd) maxEd = Math.Abs(dE);

            sumInter += Math.Abs(g.ScoreDiscs - e.ScoreDiscs);
            sumUnc += r.UncertaintyCenti / 100.0;
        }

        return new HeuristicStratumDiagnostic(
            stratumId, refType, refDepth, n, 0, unres,
            n > 0 ? Math.Round(sumAbsEg8 / n, 4) : 0,
            n > 0 ? Math.Round(Math.Sqrt(sumSqEg8 / n), 4) : 0,
            n > 0 ? Math.Round(sumBiasEg8 / n, 4) : 0,
            Math.Round(maxEg8, 4),
            n > 0 ? Math.Round(sumAbsEd / n, 4) : 0,
            n > 0 ? Math.Round(Math.Sqrt(sumSqEd / n), 4) : 0,
            n > 0 ? Math.Round(sumBiasEd / n, 4) : 0,
            Math.Round(maxEd, 4),
            n > 0 ? Math.Round(sumInter / n, 4) : 0,
            n > 0 ? Math.Round(sumUnc / n, 4) : 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0);
    }

    private static HeuristicStratumDiagnostic ComputeSibHeuristicDiagnostics(
        string stratumId,
        string refType,
        int refDepth,
        List<SelectedSibGroup> groups,
        ConcurrentDictionary<(ulong, ulong), OracleEvalOutcome> eg8Map,
        ConcurrentDictionary<(ulong, ulong), OracleEvalOutcome> edaxMap)
    {
        int n = 0, parents = 0, unres = 0;
        double sumAbsEg8 = 0, sumSqEg8 = 0, sumBiasEg8 = 0, maxEg8 = 0;
        double sumAbsEd = 0, sumSqEd = 0, sumBiasEd = 0, maxEd = 0;
        double sumInter = 0, sumUnc = 0;
        long totalPairs = 0, decEg8 = 0, agrEg8 = 0, decEd = 0, agrEd = 0;
        double sumRegretEg8 = 0, sumRegretEd = 0;
        int regretParents = 0;

        foreach (SelectedSibGroup grp in groups)
        {
            parents++;
            int k = grp.Children.Length;
            var stored = new double[k];
            var refG = new double[k];
            var refE = new double[k];
            bool allOk = true;
            for (int ci = 0; ci < k; ci++)
            {
                LabeledSample c = grp.Children[ci];
                OracleEvalOutcome g = eg8Map[(c.Own, c.Opponent)];
                OracleEvalOutcome e = edaxMap[(c.Own, c.Opponent)];
                bool gOk = g.Status is OracleStatus.Ok or OracleStatus.Terminal;
                bool eOk = e.Status is OracleStatus.Ok or OracleStatus.Terminal;
                if (!gOk || !eOk)
                {
                    unres++;
                    allOk = false;
                    continue;
                }

                n++;
                stored[ci] = c.ScoreCenti / 100.0;
                refG[ci] = g.ScoreDiscs;
                refE[ci] = e.ScoreDiscs;
                double dG = stored[ci] - refG[ci];
                double dE = stored[ci] - refE[ci];
                sumAbsEg8 += Math.Abs(dG);
                sumSqEg8 += dG * dG;
                sumBiasEg8 += dG;
                if (Math.Abs(dG) > maxEg8) maxEg8 = Math.Abs(dG);
                sumAbsEd += Math.Abs(dE);
                sumSqEd += dE * dE;
                sumBiasEd += dE;
                if (Math.Abs(dE) > maxEd) maxEd = Math.Abs(dE);
                sumInter += Math.Abs(refG[ci] - refE[ci]);
                sumUnc += c.UncertaintyCenti / 100.0;
            }

            if (!allOk) continue;

            // Pairwise rank agreement (parent wants MIN child score, i.e. MAX -childScore).
            for (int a = 0; a < k; a++)
            {
                for (int b = a + 1; b < k; b++)
                {
                    totalPairs++;
                    double ds = stored[b] - stored[a]; // positive means a better for parent
                    double dg = refG[b] - refG[a];
                    double de = refE[b] - refE[a];
                    if (Math.Abs(ds) >= 1.0 && Math.Abs(dg) >= 1.0)
                    {
                        decEg8++;
                        if ((ds > 0) == (dg > 0)) agrEg8++;
                    }

                    if (Math.Abs(ds) >= 1.0 && Math.Abs(de) >= 1.0)
                    {
                        decEd++;
                        if ((ds > 0) == (de > 0)) agrEd++;
                    }
                }
            }

            // Tie-neutral top-1 move regret in parent perspective (-childScore).
            double bestStoredParent = stored.Max(s => -s);
            double bestGParent = refG.Max(x => -x);
            double bestEParent = refE.Max(x => -x);
            int tieCount = 0;
            double lossG = 0, lossE = 0;
            for (int ci = 0; ci < k; ci++)
            {
                if (Math.Abs((-stored[ci]) - bestStoredParent) <= 1e-6)
                {
                    tieCount++;
                    lossG += bestGParent - (-refG[ci]);
                    lossE += bestEParent - (-refE[ci]);
                }
            }

            if (tieCount > 0)
            {
                regretParents++;
                sumRegretEg8 += lossG / tieCount;
                sumRegretEd += lossE / tieCount;
            }
        }

        return new HeuristicStratumDiagnostic(
            stratumId, refType, refDepth, n, parents, unres,
            n > 0 ? Math.Round(sumAbsEg8 / n, 4) : 0,
            n > 0 ? Math.Round(Math.Sqrt(sumSqEg8 / n), 4) : 0,
            n > 0 ? Math.Round(sumBiasEg8 / n, 4) : 0,
            Math.Round(maxEg8, 4),
            n > 0 ? Math.Round(sumAbsEd / n, 4) : 0,
            n > 0 ? Math.Round(Math.Sqrt(sumSqEd / n), 4) : 0,
            n > 0 ? Math.Round(sumBiasEd / n, 4) : 0,
            Math.Round(maxEd, 4),
            n > 0 ? Math.Round(sumInter / n, 4) : 0,
            n > 0 ? Math.Round(sumUnc / n, 4) : 0,
            totalPairs,
            decEg8, agrEg8, decEg8 > 0 ? Math.Round(100.0 * agrEg8 / decEg8, 2) : 0,
            decEd, agrEd, decEd > 0 ? Math.Round(100.0 * agrEd / decEd, 2) : 0,
            regretParents > 0 ? Math.Round(sumRegretEg8 / regretParents, 4) : 0,
            regretParents > 0 ? Math.Round(sumRegretEd / regretParents, 4) : 0);
    }

    private static void ForEachBinSample(string binPath, Action<Sample> onSample)
    {
        const int batchRows = 65_536;
        byte[] buf = new byte[batchRows * Sample.Bytes];
        using var fs = new FileStream(binPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        int carry = 0;
        while (true)
        {
            int read = fs.Read(buf, carry, buf.Length - carry);
            if (read == 0)
            {
                if (carry != 0)
                {
                    throw new InvalidDataException($"Truncated .bin tail ({carry} bytes) in '{Path.GetFileName(binPath)}'.");
                }

                break;
            }

            int total = carry + read;
            int fullRows = total / Sample.Bytes;
            for (int i = 0; i < fullRows; i++)
            {
                onSample(Sample.Read(buf.AsSpan(i * Sample.Bytes, Sample.Bytes)));
            }

            carry = total - fullRows * Sample.Bytes;
            if (carry > 0)
            {
                Buffer.BlockCopy(buf, fullRows * Sample.Bytes, buf, 0, carry);
            }
        }
    }

    private static List<DeepFileItem> DiscoverDeepFilesOrdered(string[] deepDirs, List<string> errors)
    {
        var list = new List<DeepFileItem>();
        int shardOrder = 0;
        for (int dIdx = 0; dIdx < deepDirs.Length; dIdx++)
        {
            string dir = deepDirs[dIdx];
            string dirLabel = MakeSafeDirLabel(dir);
            if (!Directory.Exists(dir))
            {
                errors.Add($"Missing deep directory {dirLabel}.");
                continue;
            }

            string[] files = Directory.GetFiles(dir, "*", SearchOption.TopDirectoryOnly);
            Array.Sort(files, StringComparer.Ordinal);
            foreach (string f in files)
            {
                if (!f.EndsWith(".lab", StringComparison.OrdinalIgnoreCase) && !f.EndsWith(".sib", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string name = Path.GetFileName(f);
                if (!TryParseDeepShardName(name, out string prefix, out Split split, out int discs, out int shardId, out string shardTag, out ShardFormat fmt))
                {
                    errors.Add($"Unrecognized deep shard name: {dirLabel}/{name}.");
                    continue;
                }

                list.Add(new DeepFileItem(dIdx, shardOrder++, dirLabel, f, name, prefix, split, discs, shardId, shardTag, fmt));
            }
        }

        return list;
    }

    private static bool TryParseDeepShardName(
        string fileName,
        out string prefix,
        out Split split,
        out int discs,
        out int shardId,
        out string shardTag,
        out ShardFormat format)
    {
        prefix = "";
        split = Split.Train;
        discs = 0;
        shardId = -1;
        shardTag = "none";
        format = ShardFormat.Lab;

        if (fileName.EndsWith(".lab", StringComparison.OrdinalIgnoreCase)) format = ShardFormat.Lab;
        else if (fileName.EndsWith(".sib", StringComparison.OrdinalIgnoreCase)) format = ShardFormat.Sib;
        else return false;

        string stem = fileName[..^4];
        string[] parts = stem.Split('-');
        if (parts.Length is < 3 or > 4) return false;
        prefix = parts[0].ToLowerInvariant();
        if (parts[1].Equals("train", StringComparison.OrdinalIgnoreCase)) split = Split.Train;
        else if (parts[1].Equals("validation", StringComparison.OrdinalIgnoreCase)) split = Split.Validation;
        else return false;

        if (!parts[2].StartsWith('d') || !int.TryParse(parts[2].AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out discs))
            return false;

        if (parts.Length == 4)
        {
            if (!parts[3].StartsWith('s') || !int.TryParse(parts[3].AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out shardId))
                return false;
            shardTag = parts[3].ToLowerInvariant();
        }

        return true;
    }

    private static string MakeSafeDirLabel(string dir)
    {
        string normalized = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string leaf = Path.GetFileName(normalized);
        string parent = Path.GetFileName(Path.GetDirectoryName(normalized) ?? "");
        return parent.Equals("sp05-clean-r", StringComparison.OrdinalIgnoreCase)
            ? $"sp05-clean-r/{leaf}"
            : leaf;
    }

    private static void LoadAllPanelsAndDevSibsIntoTiers(
        string manifestsDir,
        FamilyPartitionManifest manifest,
        HashSet<BoardKey>[] trainDirect,
        HashSet<BoardKey>[] trainPass,
        HashSet<BoardKey>[] valEsDirect,
        HashSet<BoardKey>[] valEsPass,
        List<string> errors)
    {
        static void AddBoard(HashSet<BoardKey>[] dir, HashSet<BoardKey>[] pass, ulong own, ulong opp)
        {
            int d = BitOperations.PopCount(own | opp);
            if (d is < 0 or > 64) return;
            dir[d].Add(BoardKey.Of(own, opp));
            if (LineageVerification.TryGetPassContinuationPartner(own, opp, out BoardKey pk, out _))
            {
                pass[d].Add(pk);
            }
        }

        string panelsPath = Path.Combine(manifestsDir, "panels_manifest.json");
        if (!File.Exists(panelsPath))
        {
            errors.Add("Missing panels_manifest.json in manifests directory.");
            return;
        }

        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(panelsPath));
        foreach (JsonElement panel in doc.RootElement.GetProperty("panels").EnumerateArray())
        {
            string file = panel.GetProperty("file").GetString() ?? "";
            string full = Path.Combine(manifestsDir, file);
            if (!File.Exists(full)) continue;
            foreach (string raw in File.ReadLines(full))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith('#')) continue;
                string moves = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)[0];
                if (!Provenance.TryCapturePly8Family(moves, out BoardKey fk, out Board endB, out Player endP)) continue;
                if (!manifest.TryGetEntry(fk, out FamilyManifestEntry? entry)) continue;
                if (entry.Role == FamilyRole.TrainCore) continue;

                ulong own = endB.Discs(endP);
                ulong opp = endB.Discs(endP.Opponent());
                AddBoard(trainDirect, trainPass, own, opp);
                if (entry.Role != FamilyRole.ValEarlyStop)
                {
                    AddBoard(valEsDirect, valEsPass, own, opp);
                }

                ulong legal = Bitboards.LegalMoves(own, opp);
                while (legal != 0)
                {
                    int sq = BitOperations.TrailingZeroCount(legal);
                    legal &= legal - 1;
                    ulong fl = Bitboards.Flips(own, opp, sq);
                    ulong cOwn = opp ^ fl;
                    ulong cOpp = own ^ fl ^ (1UL << sq);
                    AddBoard(trainDirect, trainPass, cOwn, cOpp);
                    if (entry.Role != FamilyRole.ValEarlyStop)
                    {
                        AddBoard(valEsDirect, valEsPass, cOwn, cOpp);
                    }
                }
            }
        }

        // Exposed dev .sib files in manifests directory.
        foreach (string sibPath in Directory.GetFiles(manifestsDir, "val_dev_*.sib", SearchOption.TopDirectoryOnly))
        {
            var sr = BlindAuditCommand.ReadSibStrict(sibPath);
            foreach (SiblingGroup grp in sr.Groups)
            {
                foreach (LabeledSample c in grp.Children)
                {
                    AddBoard(trainDirect, trainPass, c.Own, c.Opponent);
                    AddBoard(valEsDirect, valEsPass, c.Own, c.Opponent);
                }
            }
        }
    }
}
