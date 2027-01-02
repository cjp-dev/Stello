using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Stello.BookTool;
using Stello.Engine;

namespace Stello.Trainer;

/// <summary>
/// Strict blind-safety guard for CTL-05 serialized reports and manifests.
/// Enforces <see cref="LineageVerification.AssertBlindSafeSerializedReport"/> plus drive-letter/UNC/Unix
/// absolute-path rejection and raw 64-character Othello board rejection.
/// </summary>
internal static partial class Ctl05BlindSafety
{
    [GeneratedRegex(@"(?:[A-Za-z]:[/\\]|\\\\[A-Za-z0-9_.\-]+|/home/|/Users/)")]
    private static partial Regex AbsolutePathRegex();

    [GeneratedRegex(@"[XO\-]{64}")]
    private static partial Regex RawBoard64Regex();

    public static void AssertBlindSafeReport(string jsonText)
    {
        LineageVerification.AssertBlindSafeSerializedReport(jsonText);

        if (AbsolutePathRegex().IsMatch(jsonText))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                "Blind-safety check failed: serialized CTL-05 report contains an absolute host/network path.");
        }

        if (RawBoard64Regex().IsMatch(jsonText))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                "Blind-safety check failed: serialized CTL-05 report contains a raw 64-character Othello board.");
        }
    }
}

/// <summary>Per-chunk oracle attempt and CPU telemetry for parallel cold dual-oracle certification.</summary>
internal readonly record struct OracleChunkTelemetry(
    int TotalCalls,
    int Eg8Calls,
    int EdaxCalls,
    int Retries,
    double OracleCpuCoreSeconds);

/// <summary>Pluggable dual independent exact oracle interface for anchor certification.</summary>
internal interface IExactDualOracle
{
    string OracleAIdentity { get; }
    string OracleBIdentity { get; }
    int Workers => 1;
    int TotalOracleCalls { get; }
    int Eg8Calls => 0;
    int EdaxCalls => 0;
    int Retries => 0;
    double OracleCpuCoreSeconds => 0.0;

    (LabelVerification.OracleEvalOutcome[] A, LabelVerification.OracleEvalOutcome[] B) EvaluateExactBatch(
        IReadOnlyList<(ulong Own, ulong Opp)> boards);

    (LabelVerification.OracleEvalOutcome[] A, LabelVerification.OracleEvalOutcome[] B, OracleChunkTelemetry Telemetry) EvaluateExactChunk(
        int workerIndex,
        IReadOnlyList<(ulong Own, ulong Opp)> boards)
    {
        var sw = Stopwatch.StartNew();
        (LabelVerification.OracleEvalOutcome[] a, LabelVerification.OracleEvalOutcome[] b) = EvaluateExactBatch(boards);
        sw.Stop();
        int nonTermA = 0, nonTermB = 0;
        for (int i = 0; i < a.Length; i++) if (a[i].Status != LabelVerification.OracleStatus.Terminal) nonTermA++;
        for (int i = 0; i < b.Length; i++) if (b[i].Status != LabelVerification.OracleStatus.Terminal) nonTermB++;
        return (a, b, new OracleChunkTelemetry(nonTermA + nonTermB, nonTermA, nonTermB, 0, sw.Elapsed.TotalSeconds));
    }
}

/// <summary>
/// Production cold nonselective dual-oracle adapter reusing CTL-04's pinned Egaroucid 8.0.0 and Edax 4.7 drivers
/// (<see cref="LabelVerification.StrictEgaroucid8Driver"/> and <see cref="LabelVerification.StrictEdax47Driver"/>)
/// under an explicit <see cref="LabelVerification.OracleBudgetGuard"/> (zero silent fallback).
/// Supports <c>--workers N</c> independent 1-thread cold oracle instances (O-S-2027-01-01-23).
/// </summary>
internal sealed class ColdDualOraclePair : IExactDualOracle, IDisposable
{
    private readonly string _eg8ExePath;
    private readonly string _eg8ResDir;
    private readonly string _edaxExePath;
    private readonly string _edaxEvalPath;
    private readonly LabelVerification.OracleBudgetGuard _budget;
    private readonly int _workers;
    private readonly LabelVerification.StrictEgaroucid8Driver?[] _eg8Pool;
    private readonly LabelVerification.StrictEdax47Driver?[] _edaxPool;
    private readonly object[] _workerLocks;

    public ColdDualOraclePair(
        string eg8ExePath,
        string eg8ResDir,
        string edaxExePath,
        string edaxEvalPath,
        LabelVerification.OracleBudgetGuard budget,
        string eg8Sha256,
        string edaxSha256,
        int workers = 8)
    {
        _eg8ExePath = eg8ExePath;
        _eg8ResDir = eg8ResDir;
        _edaxExePath = edaxExePath;
        _edaxEvalPath = edaxEvalPath;
        _budget = budget;
        _workers = Math.Clamp(workers, 1, 16);
        _eg8Pool = new LabelVerification.StrictEgaroucid8Driver?[_workers];
        _edaxPool = new LabelVerification.StrictEdax47Driver?[_workers];
        _workerLocks = new object[_workers];
        for (int i = 0; i < _workers; i++)
        {
            _workerLocks[i] = new object();
        }

        OracleAIdentity = $"Egaroucid-8.0.0 (sha256={eg8Sha256[..16]}, cold clear, mpc100, 1t)";
        OracleBIdentity = $"Edax-4.7 (sha256={edaxSha256[..16]}, cold search_cleanup, nonselective, 1t)";
    }

    public string OracleAIdentity { get; }
    public string OracleBIdentity { get; }
    public int Workers => _workers;
    public int TotalOracleCalls => _budget.UsedEvals;
    public int Eg8Calls => _budget.Eg8ExactEvals;
    public int EdaxCalls => _budget.EdaxExactEvals;
    public int Retries => _budget.Retries;
    public double OracleCpuCoreSeconds => _budget.OracleCpuSeconds;

    public (LabelVerification.OracleEvalOutcome[] A, LabelVerification.OracleEvalOutcome[] B) EvaluateExactBatch(
        IReadOnlyList<(ulong Own, ulong Opp)> boards)
    {
        (LabelVerification.OracleEvalOutcome[] a, LabelVerification.OracleEvalOutcome[] b, _) = EvaluateExactChunk(0, boards);
        return (a, b);
    }

    public (LabelVerification.OracleEvalOutcome[] A, LabelVerification.OracleEvalOutcome[] B, OracleChunkTelemetry Telemetry) EvaluateExactChunk(
        int workerIndex,
        IReadOnlyList<(ulong Own, ulong Opp)> boards)
    {
        int slot = ((workerIndex % _workers) + _workers) % _workers;
        lock (_workerLocks[slot])
        {
            LabelVerification.StrictEgaroucid8Driver eg8 = _eg8Pool[slot]
                ??= new LabelVerification.StrictEgaroucid8Driver(_eg8ExePath, _eg8ResDir);
            LabelVerification.StrictEdax47Driver edax = _edaxPool[slot]
                ??= new LabelVerification.StrictEdax47Driver(_edaxExePath, _edaxEvalPath);

            var aOut = new LabelVerification.OracleEvalOutcome[boards.Count];
            int eg8NonTerm = 0;
            var swEg8 = Stopwatch.StartNew();
            for (int i = 0; i < boards.Count; i++)
            {
                aOut[i] = eg8.Evaluate(boards[i].Own, boards[i].Opp, exactSolve: true, midRefDepth: 0, _budget, timeoutMs: 300_000);
                if (aOut[i].Status != LabelVerification.OracleStatus.Terminal)
                {
                    eg8NonTerm++;
                }
            }

            swEg8.Stop();

            int edaxNonTerm = 0;
            for (int i = 0; i < boards.Count; i++)
            {
                if (!LabelVerification.NormalizeForExternalOracle(boards[i].Own, boards[i].Opp, walkForcedMovesWhileEmptiesAbove: 22).IsTerminal)
                {
                    edaxNonTerm++;
                }
            }

            var swEdax = Stopwatch.StartNew();
            LabelVerification.OracleEvalOutcome[] bOut = edax.EvaluateBatch(boards, exactSolve: true, midRefDepth: 0, _budget, perBatchTimeoutMs: 600_000);
            swEdax.Stop();

            double coreSec = swEg8.Elapsed.TotalSeconds + swEdax.Elapsed.TotalSeconds;
            var telemetry = new OracleChunkTelemetry(eg8NonTerm + edaxNonTerm, eg8NonTerm, edaxNonTerm, 0, coreSec);
            return (aOut, bOut, telemetry);
        }
    }

    public void Dispose()
    {
        for (int i = 0; i < _eg8Pool.Length; i++)
        {
            try { _eg8Pool[i]?.Dispose(); } catch { }
            _eg8Pool[i] = null;
        }
    }
}

/// <summary>
/// Strictly synthetic exact dual oracle backed by <see cref="LabelVerification.SolveExactExhaustive"/>
/// for small endings (zero external binaries, zero Training data access) with optional planted defects
/// for fail-closed negative rehearsal.
/// </summary>
internal sealed class SyntheticExhaustiveDualOracle : IExactDualOracle
{
    private readonly int _plantedConflictIdx;
    private readonly int _plantedTimeoutIdx;
    private readonly int _plantedSelectiveIdx;
    private int _calls;

    public SyntheticExhaustiveDualOracle(
        int plantedConflictIdx = -1,
        int plantedTimeoutIdx = -1,
        int plantedSelectiveIdx = -1)
    {
        _plantedConflictIdx = plantedConflictIdx;
        _plantedTimeoutIdx = plantedTimeoutIdx;
        _plantedSelectiveIdx = plantedSelectiveIdx;
    }

    public string OracleAIdentity => "SyntheticExhaustive-A (stateless exact)";
    public string OracleBIdentity => "SyntheticExhaustive-B (independent exact)";
    public int TotalOracleCalls => Volatile.Read(ref _calls);
    public int Eg8Calls => Volatile.Read(ref _calls) / 2;
    public int EdaxCalls => Volatile.Read(ref _calls) / 2;

    public (LabelVerification.OracleEvalOutcome[] A, LabelVerification.OracleEvalOutcome[] B) EvaluateExactBatch(
        IReadOnlyList<(ulong Own, ulong Opp)> boards)
    {
        var a = new LabelVerification.OracleEvalOutcome[boards.Count];
        var b = new LabelVerification.OracleEvalOutcome[boards.Count];

        for (int i = 0; i < boards.Count; i++)
        {
            var solved = LabelVerification.SolveExactExhaustive(boards[i].Own, boards[i].Opp);
            int empties = 64 - BitOperations.PopCount(boards[i].Own | boards[i].Opp);
            int mv = solved.OptimalMovesMask != 0 ? BitOperations.TrailingZeroCount(solved.OptimalMovesMask) : -1;
            var status = solved.WasTerminal ? LabelVerification.OracleStatus.Terminal : LabelVerification.OracleStatus.Ok;

            a[i] = new LabelVerification.OracleEvalOutcome(status, solved.Score, mv, empties, true, true, solved.Nodes, solved.ForcedPassesAtRoot, 0, 0.01, null);
            b[i] = new LabelVerification.OracleEvalOutcome(status, solved.Score, mv, empties, true, true, solved.Nodes, solved.ForcedPassesAtRoot, 0, 0.01, null);

            if (i == _plantedConflictIdx)
            {
                b[i] = b[i] with { ScoreDiscs = b[i].ScoreDiscs + 2 };
            }

            if (i == _plantedTimeoutIdx)
            {
                b[i] = b[i] with { Status = LabelVerification.OracleStatus.Timeout, NonselectiveVerified = false, Error = "Planted oracle timeout" };
            }

            if (i == _plantedSelectiveIdx)
            {
                a[i] = a[i] with { Status = LabelVerification.OracleStatus.IncompleteOrSelective, NonselectiveVerified = false, Error = "Planted selective oracle reply" };
            }

            Interlocked.Add(ref _calls, 2);
        }

        return (a, b);
    }
}

/// <summary>Blind-safe atomic chunk record persisted for fail-closed resume checkpointing (O-S-2027-01-01-23).</summary>
internal sealed record AnchorChunkCheckpointRecord(
    int ChunkIndex,
    int BoardOffset,
    int BoardCount,
    string BoardsDigestSha256,
    int[] CertifiedScoresDiscs,
    int ChunkOracleCalls,
    int ChunkEg8Calls,
    int ChunkEdaxCalls,
    int ChunkRetries,
    double ChunkOracleCpuCoreSeconds);

/// <summary>Blind-safe atomic chunked resume checkpoint manifest for <see cref="Ctl05AnchorsEngine.CertifySiblingAnchors"/>.</summary>
internal sealed record Ctl05AnchorResumeCheckpoint(
    string SchemaVersion,
    string BlockId,
    string AllowedRole,
    string UpdatedUtc,
    string InputSibSha256,
    string FamiliesTsvSha256,
    int RootCount,
    int ChildCount,
    int ChunkSize,
    int TotalChunks,
    string OracleAIdentity,
    string OracleBIdentity,
    bool VerifyStoredScoresMatchOracle,
    int AccumulatedOracleAttempts,
    int AccumulatedEg8Attempts,
    int AccumulatedEdaxAttempts,
    int AccumulatedRetries,
    double AccumulatedWallSeconds,
    double AccumulatedOracleCpuCoreSeconds,
    Dictionary<int, AnchorChunkCheckpointRecord> CompletedChunks);

/// <summary>Blind-safe signed dual-oracle certification manifest for an exposed exact development anchor.</summary>
internal sealed record Ctl05AnchorCertManifest(
    string SchemaVersion,
    string BlockId,
    string AllowedRole,
    string GeneratedUtc,
    string SibFileName,
    long SibBytes,
    string SibSha256,
    string FamiliesTsvFileName,
    string FamiliesTsvSha256,
    int RootCount,
    int ChildCount,
    int DistinctFamilies,
    int UncertifiedRoots,
    int OracleConflicts,
    int IncompleteLegalRoots,
    int RoleViolations,
    bool DualOracleCertified,
    string OracleAIdentity,
    string OracleBIdentity,
    int OracleAttemptsUsed,
    IReadOnlyDictionary<string, int> PerRootDiscCounts,
    string CertContentSha256,
    int WorkersUsed = 1,
    int ChunkSizeUsed = 32,
    int TotalChunks = 0,
    int ResumedChunks = 0,
    int ExecutedChunks = 0,
    int Eg8AttemptsUsed = 0,
    int EdaxAttemptsUsed = 0,
    int RetriesUsed = 0,
    double ElapsedWallSeconds = 0.0,
    double OracleCpuCoreSeconds = 0.0);

internal sealed record Ctl05PilotSplitResult(
    string SchemaVersion,
    string GeneratedUtc,
    string SourceRole,
    ulong Seed,
    string RngAlgorithm,
    int TotalPilotFamilies,
    int DevRot1Count,
    int DevRot2Count,
    int TeachQualPoolCount,
    int PairwiseOverlaps,
    string DevRot1DigestSha256,
    string DevRot2DigestSha256,
    string TeachQualPoolDigestSha256,
    string CombinedSplitSha256,
    IReadOnlyList<BoardKey> DevRot1Keys,
    IReadOnlyList<BoardKey> DevRot2Keys,
    IReadOnlyList<BoardKey> TeachQualPoolKeys);

internal sealed record Ctl05PilotSplitBlindReport(
    string SchemaVersion,
    string GeneratedUtc,
    string SourceRole,
    ulong Seed,
    string RngAlgorithm,
    int TotalPilotFamilies,
    int DevRot1Count,
    int DevRot2Count,
    int TeachQualPoolCount,
    int PairwiseOverlaps,
    string DevRot1DigestSha256,
    string DevRot2DigestSha256,
    string TeachQualPoolDigestSha256,
    string CombinedSplitSha256);

/// <summary>
/// Read-only, blind-safe anchor certification and deterministic exposed-block partitioning engine
/// implementing signed <c>OD-02</c> and <c>OD-04</c> censoring rules (0 missing/uncertified roots permitted).
/// </summary>
internal static class Ctl05AnchorsEngine
{
    public const string CertSchemaVersion = "ctl05-anchor-cert-v1";
    public const string PilotSplitSchemaVersion = "ctl05-pilot-split-v1";
    public const string CheckpointSchemaVersion = "ctl05-anchor-checkpoint-v1";
    public const int DefaultChunkSize = 32;

    /// <summary>
    /// Deterministically partitions <see cref="FamilyRole.ResSp05Pilot"/> families (500 in production)
    /// via sorted canonical <see cref="BoardKey"/> + <see cref="Pcg64"/> (<c>seed = 60607</c>) into
    /// disjoint <c>DEV_ROT_1</c> (200), <c>DEV_ROT_2</c> (200), and <c>TEACH_QUAL_POOL</c> (100).
    /// Strictly excludes all protected roles and fails closed on count mismatch or overlap.
    /// </summary>
    public static Ctl05PilotSplitResult SplitPilotFamiliesDeterministic(
        FamilyPartitionManifest manifest,
        int devRot1Count = 200,
        int devRot2Count = 200,
        int teachQualCount = 100,
        ulong seed = Pcg64.DefaultR06StatSeed)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        int expectedTotal = devRot1Count + devRot2Count + teachQualCount;

        var pilotKeys = new List<BoardKey>(expectedTotal);
        foreach (FamilyManifestEntry entry in manifest.Entries)
        {
            if (entry.Role == FamilyRole.ResSp05Pilot)
            {
                pilotKeys.Add(entry.Key);
            }
        }

        if (pilotKeys.Count != expectedTotal)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.RoleManifestMismatch,
                $"Expected exactly {expectedTotal} RES_SP05_PILOT families, found {pilotKeys.Count}.");
        }

        pilotKeys.Sort(); // Deterministic canonical BoardKey order before shuffle!
        BoardKey[] shuffled = pilotKeys.ToArray();
        var rng = new Pcg64(seed);
        rng.Shuffle(shuffled.AsSpan());

        BoardKey[] rot1 = shuffled[..devRot1Count];
        BoardKey[] rot2 = shuffled[devRot1Count..(devRot1Count + devRot2Count)];
        BoardKey[] qual = shuffled[(devRot1Count + devRot2Count)..];

        Array.Sort(rot1);
        Array.Sort(rot2);
        Array.Sort(qual);

        // Verify exact pairwise disjointness
        var seen = new HashSet<BoardKey>(expectedTotal);
        int overlaps = 0;
        foreach (BoardKey k in rot1) if (!seen.Add(k)) overlaps++;
        foreach (BoardKey k in rot2) if (!seen.Add(k)) overlaps++;
        foreach (BoardKey k in qual) if (!seen.Add(k)) overlaps++;

        if (overlaps != 0 || seen.Count != expectedTotal)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.DisjointPartitionViolation,
                $"RES_SP05_PILOT deterministic split detected {overlaps} overlapping families.");
        }

        string d1 = HashSortedKeys(rot1);
        string d2 = HashSortedKeys(rot2);
        string dq = HashSortedKeys(qual);
        string combined = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{d1}|{d2}|{dq}|{seed}")));

        return new Ctl05PilotSplitResult(
            SchemaVersion: PilotSplitSchemaVersion,
            GeneratedUtc: DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            SourceRole: FamilyPartitionManifest.FormatRole(FamilyRole.ResSp05Pilot),
            Seed: seed,
            RngAlgorithm: "PCG64-XSL-RR-128/64 (NumPy SeedSequence)",
            TotalPilotFamilies: expectedTotal,
            DevRot1Count: rot1.Length,
            DevRot2Count: rot2.Length,
            TeachQualPoolCount: qual.Length,
            PairwiseOverlaps: overlaps,
            DevRot1DigestSha256: d1,
            DevRot2DigestSha256: d2,
            TeachQualPoolDigestSha256: dq,
            CombinedSplitSha256: combined,
            DevRot1Keys: rot1,
            DevRot2Keys: rot2,
            TeachQualPoolKeys: qual);
    }

    public static Ctl05PilotSplitBlindReport ToBlindReport(Ctl05PilotSplitResult r) => new(
        r.SchemaVersion, r.GeneratedUtc, r.SourceRole, r.Seed, r.RngAlgorithm,
        r.TotalPilotFamilies, r.DevRot1Count, r.DevRot2Count, r.TeachQualPoolCount,
        r.PairwiseOverlaps, r.DevRot1DigestSha256, r.DevRot2DigestSha256,
        r.TeachQualPoolDigestSha256, r.CombinedSplitSha256);

    /// <summary>
    /// Parses a root-to-family mapping TSV matching a <c>.sib</c> file 1-to-1. Supports:
    /// <list type="bullet">
    /// <item>Explicit canonical key TSV: <c>root_idx\tfam_min_own\tfam_min_opp</c> or <c>root_idx\tfam_hash\tfam_min_own\tfam_min_opp</c>;</item>
    /// <item>SP05 indexed TSV (<c>val_dev_exact_1000_families.tsv</c>): <c>root_idx\tfamily_idx\tempties\tdiscs\tchild_count</c>
    /// mapped against sorted <paramref name="indexedRole"/> entries in <paramref name="manifest"/> (or deterministic ordered
    /// surrogate keys <c>(0, famIdx)</c> when <paramref name="manifest"/> is omitted after manifest verification).</item>
    /// </list>
    /// </summary>
    public static BoardKey[] LoadRootFamiliesTsv(string tsvPath) =>
        LoadRootFamiliesTsv(tsvPath, manifest: null, indexedRole: null, expectedGroups: null);

    public static BoardKey[] LoadRootFamiliesTsv(
        string tsvPath,
        FamilyPartitionManifest? manifest,
        FamilyRole? indexedRole,
        IReadOnlyList<SiblingGroup>? expectedGroups = null)
    {
        if (!File.Exists(tsvPath))
        {
            throw new FileNotFoundException($"Anchor families TSV not found: {Path.GetFileName(tsvPath)}", tsvPath);
        }

        string[] rawLines = File.ReadAllLines(tsvPath);
        string? headerLine = null;
        foreach (string raw in rawLines)
        {
            string trimmed = raw.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#')) continue;
            if (trimmed.StartsWith("root_idx", StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith("group_idx", StringComparison.OrdinalIgnoreCase))
            {
                headerLine = trimmed;
            }

            break;
        }

        bool isSp05IndexedFormat = false;
        if (headerLine is not null)
        {
            string[] hdrCols = headerLine.Split('\t');
            if (hdrCols.Length >= 5
                && hdrCols[0].Equals("root_idx", StringComparison.OrdinalIgnoreCase)
                && hdrCols[1].Equals("family_idx", StringComparison.OrdinalIgnoreCase)
                && hdrCols[2].Equals("empties", StringComparison.OrdinalIgnoreCase)
                && hdrCols[3].Equals("discs", StringComparison.OrdinalIgnoreCase)
                && hdrCols[4].Equals("child_count", StringComparison.OrdinalIgnoreCase))
            {
                isSp05IndexedFormat = true;
            }
        }

        if (isSp05IndexedFormat)
        {
            BoardKey[]? roleKeys = null;
            if (manifest is not null && indexedRole is not null)
            {
                if (RestrictedReaderPolicy.IsProtectedRole(indexedRole.Value)
                    || indexedRole.Value is not (FamilyRole.ValDevExact or FamilyRole.ValDevPlay))
                {
                    throw new StreamContractViolationException(
                        RestrictedReaderPolicy.IsProtectedRole(indexedRole.Value)
                            ? StreamFaultCode.ProtectedRoleRequested
                            : StreamFaultCode.WrongRole,
                        $"Indexed families TSV is permitted only for VAL_DEV_EXACT or VAL_DEV_PLAY, not {FamilyPartitionManifest.FormatRole(indexedRole.Value)}.");
                }

                roleKeys = manifest.Entries
                    .Where(e => e.Role == indexedRole.Value)
                    .Select(e => e.Key)
                    .OrderBy(k => k)
                    .ToArray();
            }

            var indexedKeys = new List<BoardKey>();
            int lineNo = 0;
            int rowIdx = 0;
            foreach (string raw in rawLines)
            {
                lineNo++;
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith('#')
                    || line.StartsWith("root_idx", StringComparison.OrdinalIgnoreCase)
                    || line.StartsWith("group_idx", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string[] parts = line.Split('\t');
                if (parts.Length < 5
                    || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int rIdx)
                    || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int famIdx)
                    || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int empties)
                    || !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out int discs)
                    || !int.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out int childCount)
                    || rIdx != rowIdx
                    || empties + discs != 64
                    || childCount < 1)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.InvalidProvenance,
                        $"Malformed SP05 indexed families TSV line {lineNo} (expected contiguous root_idx/family_idx/empties/discs/child_count).");
                }

                if (expectedGroups is not null)
                {
                    if (rowIdx >= expectedGroups.Count
                        || expectedGroups[rowIdx].ChildDiscs != discs + 1
                        || expectedGroups[rowIdx].Children.Length != childCount)
                    {
                        throw new StreamContractViolationException(
                            StreamFaultCode.SidecarCountMismatch,
                            $"SP05 indexed families TSV line {lineNo} disagrees with .sib group #{rowIdx} (discs/child_count mismatch).");
                    }
                }

                if (roleKeys is not null)
                {
                    if (famIdx < 0 || famIdx >= roleKeys.Length)
                    {
                        throw new StreamContractViolationException(
                            StreamFaultCode.RoleManifestMismatch,
                            $"SP05 indexed families TSV line {lineNo} family_idx={famIdx} out of range [0, {roleKeys.Length - 1}].");
                    }

                    indexedKeys.Add(roleKeys[famIdx]);
                }
                else
                {
                    indexedKeys.Add(new BoardKey(0UL, (ulong)famIdx));
                }

                rowIdx++;
            }

            return indexedKeys.ToArray();
        }

        var keys = new List<BoardKey>();
        int expLineNo = 0;
        foreach (string raw in rawLines)
        {
            expLineNo++;
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith("root_idx", StringComparison.OrdinalIgnoreCase)
                || line.StartsWith("group_idx", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string[] parts = line.Split('\t');
            if (parts.Length < 3)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.InvalidProvenance,
                    $"Malformed families TSV line {expLineNo}: expected >= 3 tab columns.");
            }

            // Support both (idx, minOwn, minOpp, ...) and (idx, famHash, minOwn, minOpp, ...)
            ulong minOwn, minOpp;
            if (parts.Length >= 4
                && ulong.TryParse(parts[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong p1)
                && ulong.TryParse(parts[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong p2)
                && ulong.TryParse(parts[3], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong p3)
                && new BoardKey(p2, p3).FamilyHash == p1)
            {
                minOwn = p2;
                minOpp = p3;
            }
            else
            {
                minOwn = ulong.Parse(parts[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                minOpp = ulong.Parse(parts[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            }

            keys.Add(new BoardKey(minOwn, minOpp));
        }

        return keys.ToArray();
    }

    public static void WriteRootFamiliesTsv(string tsvPath, IReadOnlyList<BoardKey> rootFamilies)
    {
        string full = Path.GetFullPath(tsvPath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var lines = new List<string>(rootFamilies.Count + 1)
        {
            "root_idx\tfam_hash\tfam_min_own\tfam_min_opp",
        };
        for (int i = 0; i < rootFamilies.Count; i++)
        {
            BoardKey fk = rootFamilies[i];
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{i}\t{fk.FamilyHash:x16}\t{fk.MinOwn:x16}\t{fk.MinOpp:x16}"));
        }

        string tmp = $"{full}.tmp.{Environment.ProcessId}.{Guid.NewGuid():N}";
        File.WriteAllLines(tmp, lines);
        File.Move(tmp, full, overwrite: true);
    }

    /// <summary>
    /// Cold dual-oracle exact certification of an exposed development <c>.sib</c> anchor file with optional
    /// multi-worker parallelization (<paramref name="workers"/>, 1t per cold oracle instance) and atomic
    /// chunked resume checkpointing (<paramref name="checkpointPath"/>, O-S-2027-01-01-23).
    /// Enforces:
    /// <list type="bullet">
    /// <item>Allowed role strictly in {<see cref="FamilyRole.ValDevExact"/>, <see cref="FamilyRole.ValDevPlay"/>};</item>
    /// <item>100% of roots belong to the single allowed role (zero protected or Train/EarlyStop leaks);</item>
    /// <item>100% of roots have a unique mathematically valid parent with 100% complete legal moves (zero missing or duplicate children);</item>
    /// <item>100% of children are solved exact and nonselective by BOTH independent oracles with 0 disagreements (0 missing/uncertified roots per OD-04);</item>
    /// <item>Optionally writes a freshly certified <c>.sib</c> file atomically when building new exact anchors (<c>DEV_ROT_0</c>).</item>
    /// </list>
    /// </summary>
    public static Ctl05AnchorCertManifest CertifySiblingAnchors(
        string blockId,
        FamilyRole allowedRole,
        string sibPath,
        string familiesTsvPath,
        FamilyPartitionManifest manifest,
        IExactDualOracle dualOracle,
        bool verifyStoredScoresMatchOracle = true,
        string? writeCertifiedSibPath = null,
        int workers = 1,
        int chunkSize = DefaultChunkSize,
        string? checkpointPath = null,
        Action<int, int, int, int, double, double>? onChunkCompleted = null)
    {
        if (allowedRole is not (FamilyRole.ValDevExact or FamilyRole.ValDevPlay))
        {
            throw new StreamContractViolationException(
                RestrictedReaderPolicy.IsProtectedRole(allowedRole)
                    ? StreamFaultCode.ProtectedRoleRequested
                    : StreamFaultCode.WrongRole,
                $"Anchor certification is permitted ONLY for VAL_DEV_EXACT or VAL_DEV_PLAY, never {FamilyPartitionManifest.FormatRole(allowedRole)}.");
        }

        if (!File.Exists(sibPath))
        {
            throw new FileNotFoundException($"Anchor .sib file not found: {Path.GetFileName(sibPath)}", sibPath);
        }

        if (chunkSize < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(chunkSize), "chunkSize must be >= 1.");
        }

        var sessionSw = Stopwatch.StartNew();
        List<SiblingGroup> groups = SiblingGroup.ReadAll(sibPath, int.MaxValue);
        BoardKey[] rootFamilies = LoadRootFamiliesTsv(familiesTsvPath, manifest, allowedRole, expectedGroups: groups);
        if (groups.Count == 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.EmptyRequiredCell,
                $"Anchor block '{blockId}' contains 0 sibling groups.");
        }

        if (groups.Count != rootFamilies.Length)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.SidecarCountMismatch,
                $"Anchor block '{blockId}' root count mismatch: .sib has {groups.Count}, families TSV has {rootFamilies.Length}.");
        }

        var distinctFams = new HashSet<BoardKey>();
        var perDisc = new SortedDictionary<int, int>();
        var allChildBoards = new List<(ulong Own, ulong Opp)>();
        var boardToRootChild = new List<(int RootIdx, int ChildIdx)>();
        var childSlicePerRoot = new (int Offset, int Count)[groups.Count];

        for (int g = 0; g < groups.Count; g++)
        {
            BoardKey fk = rootFamilies[g];
            if (!manifest.TryGetEntry(fk, out FamilyManifestEntry? entry))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.RoleManifestMismatch,
                    $"Anchor block '{blockId}' root #{g} family is absent from family partition manifest.");
            }

            if (RestrictedReaderPolicy.IsProtectedRole(entry.Role))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.ProtectedRoleRequested,
                    $"Anchor block '{blockId}' root #{g} belongs to protected role {FamilyPartitionManifest.FormatRole(entry.Role)}.");
            }

            if (entry.Role != allowedRole)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.WrongRole,
                    $"Anchor block '{blockId}' root #{g} role {FamilyPartitionManifest.FormatRole(entry.Role)} != allowed {FamilyPartitionManifest.FormatRole(allowedRole)}.");
            }

            distinctFams.Add(fk);
            SiblingGroup grp = groups[g];
            if (grp.Children.Length < 1)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.IncompleteLegalMoveSet,
                    $"Anchor block '{blockId}' root #{g} has 0 children.");
            }

            // Verify unique parent and 100% complete legal move set (zero missing/duplicate children)
            var recon = ReconstructParentFromChildrenNoProv(grp, blockId, g);
            if (!recon.Success)
            {
                throw new StreamContractViolationException(
                    recon.FaultCode ?? StreamFaultCode.IncompleteLegalMoveSet,
                    $"Anchor block '{blockId}' root #{g} failed strict legal-child completeness check: {recon.Error}");
            }

            int rootDiscs = grp.ChildDiscs - 1;
            ulong parentLegal = Bitboards.LegalMoves(recon.ParentOwns[0], recon.ParentOpps[0]);
            if (BitOperations.PopCount(parentLegal) != grp.Children.Length)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.IncompleteLegalMoveSet,
                    $"Anchor block '{blockId}' root #{g} has {grp.Children.Length} children but parent has {BitOperations.PopCount(parentLegal)} legal moves.");
            }

            perDisc.TryGetValue(rootDiscs, out int dc);
            perDisc[rootDiscs] = dc + 1;

            int offset = allChildBoards.Count;
            for (int c = 0; c < grp.Children.Length; c++)
            {
                allChildBoards.Add((grp.Children[c].Own, grp.Children[c].Opponent));
                boardToRootChild.Add((g, c));
            }

            childSlicePerRoot[g] = (offset, grp.Children.Length);
        }

        string inputSibSha = Provenance.FileSha256(sibPath).ToUpperInvariant();
        string tsvSha = Provenance.FileSha256(familiesTsvPath).ToUpperInvariant();
        string roleName = FamilyPartitionManifest.FormatRole(allowedRole);

        int totalBoards = allChildBoards.Count;
        int effectiveChunkSize = Math.Min(chunkSize, Math.Max(1, totalBoards));
        int totalChunks = (totalBoards + effectiveChunkSize - 1) / effectiveChunkSize;
        var chunkRanges = new (int Offset, int Count)[totalChunks];
        var chunkDigests = new string[totalChunks];
        for (int c = 0; c < totalChunks; c++)
        {
            int off = c * effectiveChunkSize;
            int cnt = Math.Min(effectiveChunkSize, totalBoards - off);
            chunkRanges[c] = (off, cnt);
            chunkDigests[c] = HashChunkBoards(allChildBoards, off, cnt);
        }

        var completedChunks = new Dictionary<int, AnchorChunkCheckpointRecord>(totalChunks);
        int resumedAttempts = 0;
        int resumedEg8 = 0;
        int resumedEdax = 0;
        int resumedRetries = 0;
        double resumedWallSec = 0.0;
        double resumedCoreSec = 0.0;
        string? fullCheckpointPath = checkpointPath is not null ? Path.GetFullPath(checkpointPath) : null;

        // Fail-closed load & strict verification of any existing atomic resume checkpoint.
        if (fullCheckpointPath is not null && File.Exists(fullCheckpointPath))
        {
            Ctl05AnchorResumeCheckpoint ckpt = JsonSerializer.Deserialize<Ctl05AnchorResumeCheckpoint>(File.ReadAllText(fullCheckpointPath))
                ?? throw new StreamContractViolationException(StreamFaultCode.AttestationInvalid, "Resume checkpoint JSON deserialized to null.");

            if (ckpt.SchemaVersion != CheckpointSchemaVersion)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.AttestationInvalid,
                    $"Resume checkpoint schema mismatch: '{ckpt.SchemaVersion}' != '{CheckpointSchemaVersion}'.");
            }

            if (!string.Equals(ckpt.BlockId, blockId, StringComparison.Ordinal)
                || !string.Equals(ckpt.AllowedRole, roleName, StringComparison.Ordinal)
                || ckpt.VerifyStoredScoresMatchOracle != verifyStoredScoresMatchOracle
                || ckpt.RootCount != groups.Count
                || ckpt.ChildCount != totalBoards
                || ckpt.ChunkSize != effectiveChunkSize
                || ckpt.TotalChunks != totalChunks)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.AttestationInvalid,
                    $"Resume checkpoint metadata mismatch for block '{blockId}'.");
            }

            if (!string.Equals(ckpt.InputSibSha256, inputSibSha, StringComparison.OrdinalIgnoreCase))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.ShardDigestMismatch,
                    $"Resume checkpoint input .sib SHA-256 mismatch for '{blockId}'.");
            }

            if (!string.Equals(ckpt.FamiliesTsvSha256, tsvSha, StringComparison.OrdinalIgnoreCase))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.SidecarDigestMismatch,
                    $"Resume checkpoint families TSV SHA-256 mismatch for '{blockId}'.");
            }

            if (!string.Equals(ckpt.OracleAIdentity, dualOracle.OracleAIdentity, StringComparison.Ordinal)
                || !string.Equals(ckpt.OracleBIdentity, dualOracle.OracleBIdentity, StringComparison.Ordinal))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.AttestationInvalid,
                    $"Resume checkpoint oracle identity mismatch for '{blockId}'.");
            }

            if (ckpt.CompletedChunks is null)
            {
                throw new StreamContractViolationException(StreamFaultCode.AttestationInvalid, "Resume checkpoint CompletedChunks is null.");
            }

            foreach ((int cIdx, AnchorChunkCheckpointRecord rec) in ckpt.CompletedChunks)
            {
                if (cIdx < 0 || cIdx >= totalChunks || rec.ChunkIndex != cIdx)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.AttestationInvalid,
                        $"Resume checkpoint contains out-of-range chunk index {cIdx}/{totalChunks}.");
                }

                (int expOff, int expCnt) = chunkRanges[cIdx];
                if (rec.BoardOffset != expOff || rec.BoardCount != expCnt || rec.CertifiedScoresDiscs is null || rec.CertifiedScoresDiscs.Length != expCnt)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.AttestationInvalid,
                        $"Resume checkpoint chunk #{cIdx} slice/score length mismatch.");
                }

                if (!string.Equals(rec.BoardsDigestSha256, chunkDigests[cIdx], StringComparison.OrdinalIgnoreCase))
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.ShardDigestMismatch,
                        $"Resume checkpoint chunk #{cIdx} board digest mismatch.");
                }

                for (int j = 0; j < expCnt; j++)
                {
                    int sc = rec.CertifiedScoresDiscs[j];
                    if (sc is < -64 or > 64)
                    {
                        throw new StreamContractViolationException(
                            StreamFaultCode.InvalidLabel,
                            $"Resume checkpoint chunk #{cIdx} contains out-of-range score {sc}.");
                    }

                    if (verifyStoredScoresMatchOracle)
                    {
                        (int gIdx, int chIdx) = boardToRootChild[expOff + j];
                        LabeledSample stored = groups[gIdx].Children[chIdx];
                        short certifiedCenti = checked((short)(sc * 100));
                        if (stored.Kind != LabeledKind.ExactEndgame || stored.ScoreCenti != certifiedCenti)
                        {
                            throw new StreamContractViolationException(
                                StreamFaultCode.ConflictingExacts,
                                $"Resume checkpoint chunk #{cIdx} root #{gIdx} child #{chIdx} stored label ({stored.Kind}, {stored.ScoreCenti} cd) disagrees with checkpointed exact ({certifiedCenti} cd).");
                        }
                    }
                }

                completedChunks[cIdx] = rec;
                resumedAttempts += rec.ChunkOracleCalls;
                resumedEg8 += rec.ChunkEg8Calls;
                resumedEdax += rec.ChunkEdaxCalls;
                resumedRetries += rec.ChunkRetries;
                resumedCoreSec += rec.ChunkOracleCpuCoreSeconds;
            }

            resumedWallSec = Math.Max(0.0, ckpt.AccumulatedWallSeconds);
        }

        int resumedChunkCount = completedChunks.Count;
        int[] pendingChunks = Enumerable.Range(0, totalChunks).Where(c => !completedChunks.ContainsKey(c)).ToArray();

        int effectiveWorkers = Math.Clamp(workers, 1, 16);
        int activeWorkerCount = Math.Min(effectiveWorkers, Math.Max(1, pendingChunks.Length));
        int executedChunksInSession = 0;
        int completedBoardsCount = completedChunks.Values.Sum(r => r.BoardCount);
        int sessionChunkAttempts = 0;
        int sessionChunkEg8 = 0;
        int sessionChunkEdax = 0;
        int sessionChunkRetries = 0;
        double sessionChunkCoreSec = 0.0;

        int nextPendingPos = 0;
        long checkpointWriteSeq = 0;
        object stateLock = new();
        Exception? firstFailure = null;
        using var cts = new CancellationTokenSource();

        void PersistCheckpointLocked()
        {
            if (fullCheckpointPath is null) return;
            var snapshot = new Dictionary<int, AnchorChunkCheckpointRecord>(completedChunks);
            var ckptObj = new Ctl05AnchorResumeCheckpoint(
                SchemaVersion: CheckpointSchemaVersion,
                BlockId: blockId,
                AllowedRole: roleName,
                UpdatedUtc: DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                InputSibSha256: inputSibSha,
                FamiliesTsvSha256: tsvSha,
                RootCount: groups.Count,
                ChildCount: totalBoards,
                ChunkSize: effectiveChunkSize,
                TotalChunks: totalChunks,
                OracleAIdentity: dualOracle.OracleAIdentity,
                OracleBIdentity: dualOracle.OracleBIdentity,
                VerifyStoredScoresMatchOracle: verifyStoredScoresMatchOracle,
                AccumulatedOracleAttempts: resumedAttempts + sessionChunkAttempts,
                AccumulatedEg8Attempts: resumedEg8 + sessionChunkEg8,
                AccumulatedEdaxAttempts: resumedEdax + sessionChunkEdax,
                AccumulatedRetries: resumedRetries + sessionChunkRetries,
                AccumulatedWallSeconds: resumedWallSec + sessionSw.Elapsed.TotalSeconds,
                AccumulatedOracleCpuCoreSeconds: resumedCoreSec + sessionChunkCoreSec,
                CompletedChunks: snapshot);

            string ckptJson = JsonSerializer.Serialize(ckptObj);
            Ctl05BlindSafety.AssertBlindSafeReport(ckptJson);
            Directory.CreateDirectory(Path.GetDirectoryName(fullCheckpointPath)!);
            long seq = Interlocked.Increment(ref checkpointWriteSeq);
            string tmpPath = $"{fullCheckpointPath}.tmp.{Environment.ProcessId}.{seq}";
            try
            {
                using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 65_536, FileOptions.WriteThrough))
                using (var writer = new StreamWriter(fs, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
                {
                    writer.Write(ckptJson);
                    writer.Flush();
                    fs.Flush(flushToDisk: true);
                }

                File.Move(tmpPath, fullCheckpointPath, overwrite: true);
            }
            finally
            {
                if (File.Exists(tmpPath))
                {
                    try { File.Delete(tmpPath); } catch { }
                }
            }
        }

        if (pendingChunks.Length > 0)
        {
            var workerTasks = new Task[activeWorkerCount];
            for (int w = 0; w < activeWorkerCount; w++)
            {
                int workerId = w;
                workerTasks[w] = Task.Run(() =>
                {
                    while (!cts.IsCancellationRequested)
                    {
                        int pos = Interlocked.Increment(ref nextPendingPos) - 1;
                        if (pos >= pendingChunks.Length)
                        {
                            break;
                        }

                        int cIdx = pendingChunks[pos];
                        (int off, int cnt) = chunkRanges[cIdx];
                        var chunkBoards = new (ulong Own, ulong Opp)[cnt];
                        for (int j = 0; j < cnt; j++)
                        {
                            chunkBoards[j] = allChildBoards[off + j];
                        }

                        try
                        {
                            (LabelVerification.OracleEvalOutcome[] outA, LabelVerification.OracleEvalOutcome[] outB, OracleChunkTelemetry tel) =
                                dualOracle.EvaluateExactChunk(workerId, chunkBoards);

                            if (outA.Length != cnt || outB.Length != cnt)
                            {
                                throw new StreamContractViolationException(
                                    StreamFaultCode.UnaccountedRows,
                                    $"Dual oracle returned incomplete chunk #{cIdx} ({outA.Length}/{outB.Length} vs expected {cnt}).");
                            }

                            var certifiedScores = new int[cnt];
                            for (int j = 0; j < cnt; j++)
                            {
                                (int gIdx, int chIdx) = boardToRootChild[off + j];
                                LabelVerification.OracleEvalOutcome a = outA[j];
                                LabelVerification.OracleEvalOutcome b = outB[j];

                                bool aOk = a.Status is LabelVerification.OracleStatus.Ok or LabelVerification.OracleStatus.Terminal
                                    && a.IsExact && a.NonselectiveVerified;
                                bool bOk = b.Status is LabelVerification.OracleStatus.Ok or LabelVerification.OracleStatus.Terminal
                                    && b.IsExact && b.NonselectiveVerified;
                                if (!aOk || !bOk)
                                {
                                    throw new StreamContractViolationException(
                                        StreamFaultCode.InvalidLabel,
                                        $"Anchor block '{blockId}' root #{gIdx} child #{chIdx} failed cold nonselective exact oracle certification (A={a.Status}/exact={a.IsExact}/nonsel={a.NonselectiveVerified}, B={b.Status}/exact={b.IsExact}/nonsel={b.NonselectiveVerified}).");
                                }

                                if (a.ScoreDiscs != b.ScoreDiscs)
                                {
                                    throw new StreamContractViolationException(
                                        StreamFaultCode.ConflictingExacts,
                                        $"Anchor block '{blockId}' root #{gIdx} child #{chIdx} dual-oracle exact conflict: {dualOracle.OracleAIdentity}={a.ScoreDiscs} vs {dualOracle.OracleBIdentity}={b.ScoreDiscs}.");
                                }

                                if (a.ScoreDiscs is < -64 or > 64)
                                {
                                    throw new StreamContractViolationException(
                                        StreamFaultCode.InvalidLabel,
                                        $"Anchor block '{blockId}' root #{gIdx} child #{chIdx} certified score {a.ScoreDiscs} out of [-64, 64].");
                                }

                                short certifiedCenti = checked((short)(a.ScoreDiscs * 100));
                                if (verifyStoredScoresMatchOracle)
                                {
                                    LabeledSample stored = groups[gIdx].Children[chIdx];
                                    if (stored.Kind != LabeledKind.ExactEndgame || stored.ScoreCenti != certifiedCenti)
                                    {
                                        throw new StreamContractViolationException(
                                            StreamFaultCode.ConflictingExacts,
                                            $"Anchor block '{blockId}' root #{gIdx} child #{chIdx} stored label ({stored.Kind}, {stored.ScoreCenti} cd) disagrees with dual-oracle certified exact ({certifiedCenti} cd).");
                                    }
                                }

                                certifiedScores[j] = a.ScoreDiscs;
                            }

                            var rec = new AnchorChunkCheckpointRecord(
                                ChunkIndex: cIdx,
                                BoardOffset: off,
                                BoardCount: cnt,
                                BoardsDigestSha256: chunkDigests[cIdx],
                                CertifiedScoresDiscs: certifiedScores,
                                ChunkOracleCalls: tel.TotalCalls,
                                ChunkEg8Calls: tel.Eg8Calls,
                                ChunkEdaxCalls: tel.EdaxCalls,
                                ChunkRetries: tel.Retries,
                                ChunkOracleCpuCoreSeconds: tel.OracleCpuCoreSeconds);

                            int doneChunksNow;
                            int doneBoardsNow;
                            double wallNow;
                            double coreNow;
                            lock (stateLock)
                            {
                                completedChunks[cIdx] = rec;
                                executedChunksInSession++;
                                completedBoardsCount += cnt;
                                sessionChunkAttempts += tel.TotalCalls;
                                sessionChunkEg8 += tel.Eg8Calls;
                                sessionChunkEdax += tel.EdaxCalls;
                                sessionChunkRetries += tel.Retries;
                                sessionChunkCoreSec += tel.OracleCpuCoreSeconds;
                                PersistCheckpointLocked();
                                doneChunksNow = completedChunks.Count;
                                doneBoardsNow = completedBoardsCount;
                                wallNow = sessionSw.Elapsed.TotalSeconds;
                                coreNow = resumedCoreSec + sessionChunkCoreSec;
                            }

                            onChunkCompleted?.Invoke(doneChunksNow, totalChunks, doneBoardsNow, totalBoards, wallNow, coreNow);
                        }
                        catch (Exception ex)
                        {
                            Interlocked.CompareExchange(ref firstFailure, ex, null);
                            cts.Cancel();
                            break;
                        }
                    }
                });
            }

            Task.WhenAll(workerTasks).GetAwaiter().GetResult();
            if (firstFailure is not null)
            {
                ExceptionDispatchInfo.Capture(firstFailure).Throw();
            }
        }

        if (completedChunks.Count != totalChunks)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnaccountedRows,
                $"Anchor block '{blockId}' completed {completedChunks.Count}/{totalChunks} chunks.");
        }

        var allCertifiedScores = new int[totalBoards];
        for (int c = 0; c < totalChunks; c++)
        {
            AnchorChunkCheckpointRecord rec = completedChunks[c];
            Array.Copy(rec.CertifiedScoresDiscs, 0, allCertifiedScores, rec.BoardOffset, rec.BoardCount);
        }

        var certifiedGroups = writeCertifiedSibPath is not null ? new List<SiblingGroup>(groups.Count) : null;
        if (certifiedGroups is not null)
        {
            for (int g = 0; g < groups.Count; g++)
            {
                (int offset, int count) = childSlicePerRoot[g];
                SiblingGroup grp = groups[g];
                var outChildren = new LabeledSample[count];
                for (int c = 0; c < count; c++)
                {
                    short certifiedCenti = checked((short)(allCertifiedScores[offset + c] * 100));
                    int childEmpties = 64 - BitOperations.PopCount(grp.Children[c].Own | grp.Children[c].Opponent);
                    outChildren[c] = new LabeledSample(
                        grp.Children[c].Own,
                        grp.Children[c].Opponent,
                        certifiedCenti,
                        LabeledKind.ExactEndgame,
                        (byte)childEmpties,
                        grp.Children[c].Source,
                        grp.Children[c].Flags,
                        UncertaintyCenti: 0);
                }

                certifiedGroups.Add(new SiblingGroup(grp.ChildDiscs, grp.Flags, outChildren));
            }
        }

        string effectiveSibPath = sibPath;
        if (writeCertifiedSibPath is not null && certifiedGroups is not null)
        {
            string fullOutSib = Path.GetFullPath(writeCertifiedSibPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullOutSib)!);
            string tmpOutSib = $"{fullOutSib}.tmp.{Environment.ProcessId}.{Guid.NewGuid():N}";
            try
            {
                SiblingGroup.WriteAll(tmpOutSib, certifiedGroups);
                File.Move(tmpOutSib, fullOutSib, overwrite: true);
            }
            finally
            {
                if (File.Exists(tmpOutSib))
                {
                    try { File.Delete(tmpOutSib); } catch { }
                }
            }

            effectiveSibPath = fullOutSib;
        }

        sessionSw.Stop();
        int totalOracleAttempts = resumedAttempts + Math.Max(dualOracle.TotalOracleCalls, sessionChunkAttempts);
        int totalEg8Attempts = resumedEg8 + Math.Max(dualOracle.Eg8Calls, sessionChunkEg8);
        int totalEdaxAttempts = resumedEdax + Math.Max(dualOracle.EdaxCalls, sessionChunkEdax);
        int totalRetries = resumedRetries + Math.Max(dualOracle.Retries, sessionChunkRetries);
        double totalWallSec = resumedWallSec + sessionSw.Elapsed.TotalSeconds;
        double totalCoreSec = resumedCoreSec + (dualOracle.OracleCpuCoreSeconds > 0.0 ? dualOracle.OracleCpuCoreSeconds : sessionChunkCoreSec);

        string sibSha = Provenance.FileSha256(effectiveSibPath).ToUpperInvariant();
        long sibBytes = new FileInfo(effectiveSibPath).Length;
        var perDiscStr = perDisc.ToDictionary(kv => kv.Key.ToString(CultureInfo.InvariantCulture), kv => kv.Value);
        string contentSha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{CertSchemaVersion}|{blockId}|{roleName}|{sibSha}|{tsvSha}|{groups.Count}|{totalBoards}|{distinctFams.Count}|0|0|0|0")));

        var cert = new Ctl05AnchorCertManifest(
            SchemaVersion: CertSchemaVersion,
            BlockId: blockId,
            AllowedRole: roleName,
            GeneratedUtc: DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            SibFileName: Path.GetFileName(effectiveSibPath),
            SibBytes: sibBytes,
            SibSha256: sibSha,
            FamiliesTsvFileName: Path.GetFileName(familiesTsvPath),
            FamiliesTsvSha256: tsvSha,
            RootCount: groups.Count,
            ChildCount: totalBoards,
            DistinctFamilies: distinctFams.Count,
            UncertifiedRoots: 0,
            OracleConflicts: 0,
            IncompleteLegalRoots: 0,
            RoleViolations: 0,
            DualOracleCertified: true,
            OracleAIdentity: dualOracle.OracleAIdentity,
            OracleBIdentity: dualOracle.OracleBIdentity,
            OracleAttemptsUsed: totalOracleAttempts,
            PerRootDiscCounts: perDiscStr,
            CertContentSha256: contentSha,
            WorkersUsed: effectiveWorkers,
            ChunkSizeUsed: effectiveChunkSize,
            TotalChunks: totalChunks,
            ResumedChunks: resumedChunkCount,
            ExecutedChunks: executedChunksInSession,
            Eg8AttemptsUsed: totalEg8Attempts,
            EdaxAttemptsUsed: totalEdaxAttempts,
            RetriesUsed: totalRetries,
            ElapsedWallSeconds: Math.Round(totalWallSec, 3),
            OracleCpuCoreSeconds: Math.Round(totalCoreSec, 3));

        string json = JsonSerializer.Serialize(cert, new JsonSerializerOptions { WriteIndented = true });
        Ctl05BlindSafety.AssertBlindSafeReport(json);
        return cert;
    }

    /// <summary>
    /// Strict fail-closed verification of a loaded <see cref="Ctl05AnchorCertManifest"/> before any scoring or
    /// support join is permitted on an anchor file. Rejects uncertified manifests, nonzero conflicts/missing roots,
    /// protected roles, and file digest mismatches.
    /// </summary>
    public static void VerifyCertManifestForScoring(
        Ctl05AnchorCertManifest? cert,
        string sibPath,
        string familiesTsvPath,
        FamilyRole expectedAllowedRole)
    {
        if (cert is null)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                "Anchor scoring rejected: missing dual-oracle certification manifest (OD-02/OD-04 require certified anchors before scoring).");
        }

        if (cert.SchemaVersion != CertSchemaVersion)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                $"Anchor certification schema mismatch: '{cert.SchemaVersion}' != '{CertSchemaVersion}'.");
        }

        if (!cert.DualOracleCertified
            || cert.UncertifiedRoots != 0
            || cert.OracleConflicts != 0
            || cert.IncompleteLegalRoots != 0
            || cert.RoleViolations != 0
            || cert.RootCount <= 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidLabel,
                $"Anchor block '{cert.BlockId}' is NOT cleanly dual-oracle certified (certified={cert.DualOracleCertified}, uncertified={cert.UncertifiedRoots}, conflicts={cert.OracleConflicts}, incomplete={cert.IncompleteLegalRoots}, roleViol={cert.RoleViolations}).");
        }

        FamilyRole declaredRole = FamilyPartitionManifest.ParseRole(cert.AllowedRole);
        if (RestrictedReaderPolicy.IsProtectedRole(declaredRole) || declaredRole != expectedAllowedRole)
        {
            throw new StreamContractViolationException(
                RestrictedReaderPolicy.IsProtectedRole(declaredRole) ? StreamFaultCode.ProtectedRoleRequested : StreamFaultCode.WrongRole,
                $"Anchor block '{cert.BlockId}' role '{cert.AllowedRole}' does not match expected '{FamilyPartitionManifest.FormatRole(expectedAllowedRole)}'.");
        }

        string actualSibSha = Provenance.FileSha256(sibPath).ToUpperInvariant();
        if (!string.Equals(actualSibSha, cert.SibSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ShardDigestMismatch,
                $"Anchor .sib digest mismatch for '{cert.BlockId}': file {actualSibSha[..16]} != certified {cert.SibSha256[..16]}.");
        }

        string actualTsvSha = Provenance.FileSha256(familiesTsvPath).ToUpperInvariant();
        if (!string.Equals(actualTsvSha, cert.FamiliesTsvSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.SidecarDigestMismatch,
                $"Anchor families TSV digest mismatch for '{cert.BlockId}': file {actualTsvSha[..16]} != certified {cert.FamiliesTsvSha256[..16]}.");
        }
    }

    /// <summary>
    /// Deterministically selects one legal multi-move root per <c>(family, targetDisc)</c> across
    /// <paramref name="targetDiscs"/> (e.g. <c>D39/41/43</c> for <c>DEV_ROT_0</c>) from eligible
    /// <paramref name="allowedRole"/> candidate boards using sorted canonical keys + <see cref="Pcg64"/>
    /// (<c>seed = 60607</c>), expands all legal children, and certifies with <paramref name="dualOracle"/>.
    /// </summary>
    public static Ctl05AnchorCertManifest BuildAndCertifyDeterministicAnchorBlock(
        string blockId,
        FamilyRole allowedRole,
        IReadOnlyList<(BoardKey FamilyKey, ulong Own, ulong Opp)> candidateRoots,
        int[] targetDiscs,
        FamilyPartitionManifest manifest,
        IExactDualOracle dualOracle,
        string outSibPath,
        string outFamiliesTsvPath,
        ulong seed = Pcg64.DefaultR06StatSeed,
        int workers = 1,
        int chunkSize = DefaultChunkSize,
        string? checkpointPath = null,
        Action<int, int, int, int, double, double>? onChunkCompleted = null)
    {
        if (allowedRole is not (FamilyRole.ValDevExact or FamilyRole.ValDevPlay))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.WrongRole,
                $"Deterministic anchor build permitted only for VAL_DEV_EXACT or VAL_DEV_PLAY, not {FamilyPartitionManifest.FormatRole(allowedRole)}.");
        }

        var allowedFams = manifest.Entries
            .Where(e => e.Role == allowedRole)
            .Select(e => e.Key)
            .OrderBy(k => k)
            .ToArray();

        if (allowedFams.Length == 0)
        {
            throw new StreamContractViolationException(StreamFaultCode.EmptyRequiredCell, $"No families found for role {allowedRole}.");
        }

        var targetSet = new HashSet<int>(targetDiscs);
        var buckets = new Dictionary<(BoardKey Fam, int Discs), List<(ulong Own, ulong Opp)>>();
        foreach ((BoardKey fk, ulong own, ulong opp) in candidateRoots)
        {
            if ((own & opp) != 0) continue;
            int d = BitOperations.PopCount(own | opp);
            if (!targetSet.Contains(d)) continue;
            ulong legal = Bitboards.LegalMoves(own, opp);
            if (BitOperations.PopCount(legal) < 2) continue;
            if (!manifest.TryGetEntry(fk, out FamilyManifestEntry? entry) || entry.Role != allowedRole)
            {
                continue;
            }

            var bk = (fk, d);
            if (!buckets.TryGetValue(bk, out var list))
            {
                list = new List<(ulong, ulong)>();
                buckets[bk] = list;
            }

            list.Add((own, opp));
        }

        var rng = new Pcg64(seed);
        var selectedGroups = new List<SiblingGroup>(allowedFams.Length * targetDiscs.Length);
        var selectedFamilies = new List<BoardKey>(allowedFams.Length * targetDiscs.Length);

        foreach (BoardKey fk in allowedFams)
        {
            foreach (int td in targetDiscs.Order())
            {
                if (!buckets.TryGetValue((fk, td), out var cands) || cands.Count == 0)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.EmptyRequiredCell,
                        $"Missing eligible multi-move root for {blockId} family at D={td}.");
                }

                // Deterministic canonical sort of candidates before PCG64 draw
                cands.Sort((x, y) =>
                {
                    int c1 = x.Own.CompareTo(y.Own);
                    return c1 != 0 ? c1 : x.Opp.CompareTo(y.Opp);
                });

                (ulong own, ulong opp) = cands[rng.NextInt(cands.Count)];
                ulong legal = Bitboards.LegalMoves(own, opp);
                var children = new List<LabeledSample>(BitOperations.PopCount(legal));
                ulong m = legal;
                while (m != 0)
                {
                    int sq = BitOperations.TrailingZeroCount(m);
                    m &= m - 1;
                    ulong fl = Bitboards.Flips(own, opp, sq);
                    ulong cOwn = opp ^ fl;
                    ulong cOpp = own ^ fl ^ (1UL << sq);
                    children.Add(new LabeledSample(cOwn, cOpp, 0, LabeledKind.ExactEndgame, (byte)(64 - (td + 1)), LabeledSource.SelfPlaySibling, 0, 0));
                }

                selectedGroups.Add(new SiblingGroup((byte)(td + 1), 0, children.ToArray()));
                selectedFamilies.Add(fk);
            }
        }

        string uncertSibPath = outSibPath + ".uncert.tmp";
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outSibPath))!);
        SiblingGroup.WriteAll(uncertSibPath, selectedGroups);
        WriteRootFamiliesTsv(outFamiliesTsvPath, selectedFamilies);
        try
        {
            return CertifySiblingAnchors(
                blockId, allowedRole, uncertSibPath, outFamiliesTsvPath,
                manifest, dualOracle, verifyStoredScoresMatchOracle: false, writeCertifiedSibPath: outSibPath,
                workers: workers, chunkSize: chunkSize, checkpointPath: checkpointPath, onChunkCompleted: onChunkCompleted);
        }
        finally
        {
            if (File.Exists(uncertSibPath)) File.Delete(uncertSibPath);
        }
    }

    private static AllParentsReconstructionResult ReconstructParentFromChildrenNoProv(
        SiblingGroup group,
        string blockId,
        int rootIndex)
    {
        int n = group.Children.Length;
        if (n < 2)
        {
            return new AllParentsReconstructionResult(false, StreamFaultCode.IncompleteLegalMoveSet, [], [],
                $"Anchor '{blockId}' root #{rootIndex} has fewer than 2 children ({n}).");
        }

        int expectedDiscs = group.ChildDiscs;
        if (expectedDiscs < 12)
        {
            return new AllParentsReconstructionResult(false, StreamFaultCode.PrePly8Rejected, [], [],
                $"Anchor '{blockId}' root #{rootIndex} has pre-ply-8 ChildDiscs={expectedDiscs}.");
        }

        ulong occ0 = group.Children[0].Own | group.Children[0].Opponent;
        ulong occ1 = group.Children[1].Own | group.Children[1].Opponent;
        ulong pOcc = occ0 & occ1;
        if (BitOperations.PopCount(pOcc) + 1 != expectedDiscs)
        {
            return new AllParentsReconstructionResult(false, StreamFaultCode.InvalidSiblingGroup, [], [],
                $"Anchor '{blockId}' root #{rootIndex} children do not share a common parent occupancy.");
        }

        var childSquares = new int[n];
        ulong childSqMask = 0;
        ulong sureOpp = 0;
        for (int i = 0; i < n; i++)
        {
            LabeledSample c = group.Children[i];
            if ((c.Own & c.Opponent) != 0 || c.Discs != expectedDiscs)
            {
                return new AllParentsReconstructionResult(false, StreamFaultCode.InvalidSiblingGroup, [], [],
                    $"Anchor '{blockId}' root #{rootIndex} child #{i} bitboard invalid.");
            }

            ulong diff = (c.Own | c.Opponent) ^ pOcc;
            if (BitOperations.PopCount(diff) != 1 || (pOcc & diff) != 0)
            {
                return new AllParentsReconstructionResult(false, StreamFaultCode.ChildTransposition, [], [],
                    $"Anchor '{blockId}' root #{rootIndex} child #{i} differs from parent occupancy by != 1 square.");
            }

            if ((c.Opponent & diff) == 0)
            {
                return new AllParentsReconstructionResult(false, StreamFaultCode.WrongSide, [], [],
                    $"Anchor '{blockId}' root #{rootIndex} child #{i} played square is not in Opponent bitboard.");
            }

            if ((childSqMask & diff) != 0)
            {
                return new AllParentsReconstructionResult(false, StreamFaultCode.DuplicateChildSquare, [], [],
                    $"Anchor '{blockId}' root #{rootIndex} duplicate child square.");
            }

            childSqMask |= diff;
            childSquares[i] = BitOperations.TrailingZeroCount(diff);
            sureOpp |= c.Own;
        }

        ulong candOwn = pOcc & ~sureOpp;
        var validOwns = new List<ulong>(4);
        var validOpps = new List<ulong>(4);
        bool foundIncomplete = false;

        bool MatchesAll(ulong tryOwn, ulong tryOpp)
        {
            for (int i = 0; i < n; i++)
            {
                int sq = childSquares[i];
                ulong fl = Bitboards.Flips(tryOwn, tryOpp, sq);
                if (fl == 0) return false;
                if (group.Children[i].Own != (tryOpp ^ fl) || group.Children[i].Opponent != (tryOwn ^ fl ^ (1UL << sq)))
                {
                    return false;
                }
            }

            return true;
        }

        void TryCand(ulong tryOwn, ulong tryOpp)
        {
            if (!MatchesAll(tryOwn, tryOpp)) return;
            ulong legal = Bitboards.LegalMoves(tryOwn, tryOpp);
            if (legal == childSqMask)
            {
                validOwns.Add(tryOwn);
                validOpps.Add(tryOpp);
            }
            else if ((legal & childSqMask) == childSqMask && (legal & ~childSqMask) != 0)
            {
                foundIncomplete = true;
            }
        }

        TryCand(candOwn, sureOpp);

        // Inspect discs lying on the intersection of queen rays from all played squares (possible all-flipped discs).
        ulong commonRay = ulong.MaxValue;
        for (int i = 0; i < n; i++)
        {
            commonRay &= QueenRayMask(childSquares[i]);
        }

        ulong ambiguous = candOwn & commonRay;
        int ambCount = BitOperations.PopCount(ambiguous);
        if (ambCount is > 0 and <= 16)
        {
            Span<int> ambSq = stackalloc int[ambCount];
            int k = 0;
            ulong a = ambiguous;
            while (a != 0)
            {
                ambSq[k++] = BitOperations.TrailingZeroCount(a);
                a &= a - 1;
            }

            int limit = 1 << ambCount;
            for (int mask = 1; mask < limit; mask++)
            {
                ulong flip = 0;
                for (int b = 0; b < ambCount; b++)
                {
                    if (((mask >> b) & 1) != 0) flip |= 1UL << ambSq[b];
                }

                TryCand(candOwn ^ flip, sureOpp | flip);
            }
        }

        if (validOwns.Count == 0)
        {
            return new AllParentsReconstructionResult(
                false,
                foundIncomplete ? StreamFaultCode.IncompleteLegalMoveSet : StreamFaultCode.InvalidSiblingGroup,
                [], [],
                foundIncomplete
                    ? $"Anchor '{blockId}' root #{rootIndex} is missing legal child moves."
                    : $"Anchor '{blockId}' root #{rootIndex} has no valid Othello parent matching all children.");
        }

        return new AllParentsReconstructionResult(true, null, validOwns.ToArray(), validOpps.ToArray(), null);
    }

    private static ulong QueenRayMask(int sq)
    {
        int r0 = sq >> 3, c0 = sq & 7;
        ulong mask = 0;
        ReadOnlySpan<(int dr, int dc)> dirs = [(-1, -1), (-1, 0), (-1, 1), (0, -1), (0, 1), (1, -1), (1, 0), (1, 1)];
        foreach ((int dr, int dc) in dirs)
        {
            int r = r0 + dr, c = c0 + dc;
            while (r is >= 0 and < 8 && c is >= 0 and < 8)
            {
                mask |= 1UL << (r * 8 + c);
                r += dr;
                c += dc;
            }
        }

        return mask;
    }

    private static string HashSortedKeys(BoardKey[] sortedKeys)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> buf = stackalloc byte[16];
        foreach (BoardKey k in sortedKeys)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(buf[0..], k.MinOwn);
            BinaryPrimitives.WriteUInt64LittleEndian(buf[8..], k.MinOpp);
            sha.AppendData(buf);
        }

        return Convert.ToHexString(sha.GetHashAndReset());
    }

    private static string HashChunkBoards(IReadOnlyList<(ulong Own, ulong Opp)> boards, int offset, int count)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> buf = stackalloc byte[16];
        for (int i = 0; i < count; i++)
        {
            (ulong own, ulong opp) = boards[offset + i];
            BinaryPrimitives.WriteUInt64LittleEndian(buf[0..], own);
            BinaryPrimitives.WriteUInt64LittleEndian(buf[8..], opp);
            sha.AppendData(buf);
        }

        return Convert.ToHexString(sha.GetHashAndReset());
    }
}

/// <summary>
/// Read-only, blind-safe CLI command <c>ctl05-anchors</c> (O-S-2027-01-01-22).
/// Supports <c>--mode synthetic</c> (Part 1 strictly synthetic rehearsal, zero Training data access) and
/// <c>--mode split-pilot-host-t | certify-host-t | build-rot0-host-t</c> (Part 2 HOST-T execution).
/// </summary>
internal static class Ctl05AnchorsCommand
{
    internal sealed record AnchorCaseRecord(
        string Id,
        string Category,
        string Kind,
        string ExpectedOutcome,
        string ActualOutcome,
        bool Passed,
        string Detail);

    internal sealed record AnchorSyntheticSuiteReport(
        string SchemaVersion,
        string GeneratedUtc,
        double ElapsedSeconds,
        bool SyntheticInputsOnly,
        bool BlindSafeOutputVerified,
        int TotalCases,
        int PositiveCases,
        int NegativeCases,
        int PassedCases,
        int FailedCases,
        int MissedDefects,
        IReadOnlyList<AnchorCaseRecord> Cases);

    public static int Run(Options options)
    {
        options.Allow(
            "mode", "manifests", "sib", "families", "block-id", "allowed-role",
            "bg", "eg8-exe", "eg8-resources", "edax-exe", "edax-eval",
            "max-oracle-evals", "max-host-hours", "max-core-hours",
            "workers", "chunk-size", "checkpoint",
            "out-sib", "out-families", "json-out");

        string mode = (options.Text("mode") ?? "").Trim().ToLowerInvariant();
        string? jsonOut = options.Text("json-out");

        if (mode == "synthetic")
        {
            AnchorSyntheticSuiteReport report = ExecuteSyntheticSuite();
            Console.WriteLine(
                $"ctl05-anchors (synthetic): {report.PassedCases}/{report.TotalCases} passed " +
                $"(positive={report.PositiveCases}, negative={report.NegativeCases}, failed={report.FailedCases}, missedDefects={report.MissedDefects}) " +
                $"in {report.ElapsedSeconds:0.00}s [synthetic_only={report.SyntheticInputsOnly}].");
            foreach (AnchorCaseRecord c in report.Cases.Where(x => !x.Passed))
            {
                Console.Error.WriteLine($"  FAIL {c.Id}: exp={c.ExpectedOutcome} act={c.ActualOutcome} ({c.Detail})");
            }

            string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
            Ctl05BlindSafety.AssertBlindSafeReport(json);
            if (jsonOut is not null)
            {
                string full = Path.GetFullPath(jsonOut);
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllText(full, json);
            }

            return report.FailedCases == 0 && report.MissedDefects == 0 ? 0 : 2;
        }

        if (mode == "split-pilot-host-t")
        {
            string manifestsDir = options.Text("manifests")
                ?? throw new ArgumentException("split-pilot-host-t requires explicit --manifests <dir>.");
            string partitionTsv = Path.Combine(manifestsDir, "ply8_family_partition.tsv");
            FamilyPartitionManifest manifest = FamilyPartitionManifest.Load(partitionTsv, requireComplete: true);
            Ctl05PilotSplitResult split = Ctl05AnchorsEngine.SplitPilotFamiliesDeterministic(manifest, 200, 200, 100, Pcg64.DefaultR06StatSeed);
            Ctl05PilotSplitBlindReport blind = Ctl05AnchorsEngine.ToBlindReport(split);
            string json = JsonSerializer.Serialize(blind, new JsonSerializerOptions { WriteIndented = true });
            Ctl05BlindSafety.AssertBlindSafeReport(json);
            if (jsonOut is not null)
            {
                string full = Path.GetFullPath(jsonOut);
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllText(full, json);
            }

            Console.WriteLine($"ctl05-anchors (split-pilot-host-t): 500 -> {split.DevRot1Count}/{split.DevRot2Count}/{split.TeachQualPoolCount}, overlaps={split.PairwiseOverlaps}, sha={split.CombinedSplitSha256[..16]}...");
            return 0;
        }

        if (mode == "certify-host-t")
        {
            string manifestsDir = options.Text("manifests") ?? throw new ArgumentException("certify-host-t requires --manifests <dir>.");
            string sibPath = options.Text("sib") ?? throw new ArgumentException("certify-host-t requires --sib <file>.");
            string famPath = options.Text("families") ?? throw new ArgumentException("certify-host-t requires --families <tsv>.");
            string blockId = options.Text("block-id") ?? "DEV_FIXED";
            FamilyRole allowedRole = FamilyPartitionManifest.ParseRole(options.Text("allowed-role") ?? "VAL_DEV_EXACT");
            string eg8Exe = options.Text("eg8-exe") ?? throw new ArgumentException("certify-host-t requires --eg8-exe <path>.");
            string eg8Res = options.Text("eg8-resources") ?? throw new ArgumentException("certify-host-t requires --eg8-resources <dir>.");
            string edaxExe = options.Text("edax-exe") ?? throw new ArgumentException("certify-host-t requires --edax-exe <path>.");
            string edaxEval = options.Text("edax-eval") ?? throw new ArgumentException("certify-host-t requires --edax-eval <path>.");
            int maxEvals = options.Number("max-oracle-evals", 25_000, 1, 200_000);
            double maxHostHours = ParseDoubleOption(options, "max-host-hours", 1.5, 0.01, 24.0);
            double maxCoreHours = ParseDoubleOption(options, "max-core-hours", 12.0, 0.01, 192.0);
            int workers = options.Number("workers", 8, 1, 16);
            int chunkSize = options.Number("chunk-size", Ctl05AnchorsEngine.DefaultChunkSize, 1, 512);
            string? checkpointPath = options.Text("checkpoint");
            string? outSib = options.Text("out-sib");

            string repoRoot = TrainerProgram.RepositoryFolder();
            var eg8Info = LabelVerification.PinExplicitFile(repoRoot, eg8Exe, "EG8 binary");
            var edaxInfo = LabelVerification.PinExplicitFile(repoRoot, edaxExe, "Edax 4.7 binary");
            _ = LabelVerification.PinExplicitFile(repoRoot, edaxEval, "Edax eval.dat");

            FamilyPartitionManifest manifest = FamilyPartitionManifest.Load(Path.Combine(manifestsDir, "ply8_family_partition.tsv"), requireComplete: true);
            var budget = new LabelVerification.OracleBudgetGuard(maxEvals, maxHostHours: maxHostHours, maxCoreHours: maxCoreHours);
            using var oracle = new ColdDualOraclePair(eg8Exe, eg8Res, edaxExe, edaxEval, budget, eg8Info.Sha256, edaxInfo.Sha256, workers: workers);

            Console.WriteLine($"ctl05-anchors (certify-host-t): starting {blockId} (workers={workers}, chunkSize={chunkSize}, maxEvals={maxEvals}, maxHostH={maxHostHours:0.##}, maxCoreH={maxCoreHours:0.##}, checkpoint={(checkpointPath is not null ? "on" : "off")})...");
            int progressStride = 16;
            Ctl05AnchorCertManifest cert = Ctl05AnchorsEngine.CertifySiblingAnchors(
                blockId, allowedRole, sibPath, famPath, manifest, oracle,
                verifyStoredScoresMatchOracle: outSib is null, writeCertifiedSibPath: outSib,
                workers: workers, chunkSize: chunkSize, checkpointPath: checkpointPath,
                onChunkCompleted: (doneChunks, totChunks, doneBoards, totBoards, wallSec, coreSec) =>
                {
                    if (doneChunks == totChunks || doneChunks % progressStride == 0)
                    {
                        double pct = 100.0 * doneBoards / Math.Max(1, totBoards);
                        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                            $"  [{blockId}] chunks {doneChunks}/{totChunks} ({pct:F1}%) | boards {doneBoards:N0}/{totBoards:N0} | budgetCalls={budget.UsedEvals:N0} | wall={wallSec:F1}s | core={coreSec:F1}s"));
                    }
                });

            string json = JsonSerializer.Serialize(cert, new JsonSerializerOptions { WriteIndented = true });
            Ctl05BlindSafety.AssertBlindSafeReport(json);
            if (jsonOut is not null)
            {
                string full = Path.GetFullPath(jsonOut);
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllText(full, json);
            }

            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"ctl05-anchors (certify-host-t): {cert.BlockId} CERTIFIED ({cert.RootCount} roots, {cert.ChildCount} children, " +
                $"oracleCalls={cert.OracleAttemptsUsed} [eg8={cert.Eg8AttemptsUsed}, edax={cert.EdaxAttemptsUsed}, retries={cert.RetriesUsed}], " +
                $"workers={cert.WorkersUsed}, chunks={cert.ExecutedChunks}+{cert.ResumedChunks}resumed/{cert.TotalChunks}, " +
                $"wall={cert.ElapsedWallSeconds:F2}s, core={cert.OracleCpuCoreSeconds:F2}s, 0 conflicts)."));
            return 0;
        }

        if (mode == "build-rot0-host-t")
        {
            string manifestsDir = options.Text("manifests") ?? throw new ArgumentException("build-rot0-host-t requires --manifests <dir>.");
            string bgDir = options.Text("bg") ?? throw new ArgumentException("build-rot0-host-t requires --bg <dir>.");
            string outSib = options.Text("out-sib") ?? throw new ArgumentException("build-rot0-host-t requires --out-sib <file>.");
            string outFam = options.Text("out-families") ?? throw new ArgumentException("build-rot0-host-t requires --out-families <tsv>.");
            string eg8Exe = options.Text("eg8-exe") ?? throw new ArgumentException("build-rot0-host-t requires --eg8-exe <path>.");
            string eg8Res = options.Text("eg8-resources") ?? throw new ArgumentException("build-rot0-host-t requires --eg8-resources <dir>.");
            string edaxExe = options.Text("edax-exe") ?? throw new ArgumentException("build-rot0-host-t requires --edax-exe <path>.");
            string edaxEval = options.Text("edax-eval") ?? throw new ArgumentException("build-rot0-host-t requires --edax-eval <path>.");
            int maxEvals = options.Number("max-oracle-evals", 20_000, 1, 200_000);
            double maxHostHours = ParseDoubleOption(options, "max-host-hours", 1.5, 0.01, 24.0);
            double maxCoreHours = ParseDoubleOption(options, "max-core-hours", 12.0, 0.01, 192.0);
            int workers = options.Number("workers", 8, 1, 16);
            int chunkSize = options.Number("chunk-size", Ctl05AnchorsEngine.DefaultChunkSize, 1, 512);
            string? checkpointPath = options.Text("checkpoint");

            string repoRoot = TrainerProgram.RepositoryFolder();
            var eg8Info = LabelVerification.PinExplicitFile(repoRoot, eg8Exe, "EG8 binary");
            var edaxInfo = LabelVerification.PinExplicitFile(repoRoot, edaxExe, "Edax 4.7 binary");
            _ = LabelVerification.PinExplicitFile(repoRoot, edaxEval, "Edax eval.dat");

            FamilyPartitionManifest manifest = FamilyPartitionManifest.Load(Path.Combine(manifestsDir, "ply8_family_partition.tsv"), requireComplete: true);
            int[] targetDiscs = [39, 41, 43];
            var candidates = new List<(BoardKey FamilyKey, ulong Own, ulong Opp)>();
            foreach (int d in targetDiscs)
            {
                string binPath = Path.Combine(bgDir, $"val_dev_play-d{d:00}.bin");
                string provPath = ProvenanceRecord.SidecarPath(binPath);
                byte[] binBytes = File.ReadAllBytes(binPath);
                if (binBytes.Length % Sample.Bytes != 0)
                {
                    throw new StreamContractViolationException(StreamFaultCode.TruncatedTail, $"val_dev_play-d{d:00}.bin truncated.");
                }

                int rowCount = binBytes.Length / Sample.Bytes;
                var samples = new Sample[rowCount];
                for (int i = 0; i < rowCount; i++)
                {
                    samples[i] = Sample.Read(binBytes.AsSpan(i * Sample.Bytes, Sample.Bytes));
                }

                ProvenanceRecord[] provs = ProvenanceRecord.ReadAll(provPath);
                if (samples.Length != provs.Length)
                {
                    throw new StreamContractViolationException(StreamFaultCode.SidecarCountMismatch, $"val_dev_play-d{d:00}.bin/.prov count mismatch.");
                }

                for (int i = 0; i < samples.Length; i++)
                {
                    if (provs[i].Role == FamilyRole.ValDevPlay)
                    {
                        candidates.Add((provs[i].FamilyKey, samples[i].Own, samples[i].Opponent));
                    }
                }
            }

            var budget = new LabelVerification.OracleBudgetGuard(maxEvals, maxHostHours: maxHostHours, maxCoreHours: maxCoreHours);
            using var oracle = new ColdDualOraclePair(eg8Exe, eg8Res, edaxExe, edaxEval, budget, eg8Info.Sha256, edaxInfo.Sha256, workers: workers);

            Console.WriteLine($"ctl05-anchors (build-rot0-host-t): starting DEV_ROT_0 (workers={workers}, chunkSize={chunkSize}, maxEvals={maxEvals}, maxHostH={maxHostHours:0.##}, maxCoreH={maxCoreHours:0.##}, checkpoint={(checkpointPath is not null ? "on" : "off")})...");
            int progressStride = 16;
            Ctl05AnchorCertManifest cert = Ctl05AnchorsEngine.BuildAndCertifyDeterministicAnchorBlock(
                "DEV_ROT_0", FamilyRole.ValDevPlay, candidates, targetDiscs, manifest, oracle, outSib, outFam,
                seed: Pcg64.DefaultR06StatSeed, workers: workers, chunkSize: chunkSize, checkpointPath: checkpointPath,
                onChunkCompleted: (doneChunks, totChunks, doneBoards, totBoards, wallSec, coreSec) =>
                {
                    if (doneChunks == totChunks || doneChunks % progressStride == 0)
                    {
                        double pct = 100.0 * doneBoards / Math.Max(1, totBoards);
                        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                            $"  [DEV_ROT_0] chunks {doneChunks}/{totChunks} ({pct:F1}%) | boards {doneBoards:N0}/{totBoards:N0} | budgetCalls={budget.UsedEvals:N0} | wall={wallSec:F1}s | core={coreSec:F1}s"));
                    }
                });

            string json = JsonSerializer.Serialize(cert, new JsonSerializerOptions { WriteIndented = true });
            Ctl05BlindSafety.AssertBlindSafeReport(json);
            if (jsonOut is not null)
            {
                string full = Path.GetFullPath(jsonOut);
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllText(full, json);
            }

            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"ctl05-anchors (build-rot0-host-t): DEV_ROT_0 BUILT & CERTIFIED ({cert.RootCount} roots, {cert.ChildCount} children, " +
                $"oracleCalls={cert.OracleAttemptsUsed} [eg8={cert.Eg8AttemptsUsed}, edax={cert.EdaxAttemptsUsed}, retries={cert.RetriesUsed}], " +
                $"workers={cert.WorkersUsed}, chunks={cert.ExecutedChunks}+{cert.ResumedChunks}resumed/{cert.TotalChunks}, " +
                $"wall={cert.ElapsedWallSeconds:F2}s, core={cert.OracleCpuCoreSeconds:F2}s, 0 conflicts)."));
            return 0;
        }

        throw new ArgumentException("ctl05-anchors requires --mode synthetic | split-pilot-host-t | certify-host-t | build-rot0-host-t.");
    }

    private static double ParseDoubleOption(Options options, string name, double defaultValue, double min, double max)
    {
        string? raw = options.Text(name);
        if (raw is null) return defaultValue;
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || double.IsNaN(v) || double.IsInfinity(v) || v < min || v > max)
        {
            throw new ArgumentException($"--{name} must be a finite number in [{min}, {max}], got '{raw}'.");
        }

        return v;
    }

    // =========================================================================
    // STRICTLY SYNTHETIC ANCHOR CERTIFICATION & FAIL-CLOSED REHEARSAL SUITE
    // (ZERO Training data/ ACCESS, ZERO REAL ORACLE SOLVES ON REAL CORPUS!)
    // =========================================================================

    internal static AnchorSyntheticSuiteReport ExecuteSyntheticSuite()
    {
        var sw = Stopwatch.StartNew();
        var cases = new List<AnchorCaseRecord>();
        string root = Path.Combine(Path.GetTempPath(), "stello-ctl05-anchors-synth-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            void RecordPos(string id, string category, Func<string> action)
            {
                try
                {
                    cases.Add(new AnchorCaseRecord(id, category, "positive", "ACCEPT", "ACCEPT", true, action()));
                }
                catch (Exception ex)
                {
                    cases.Add(new AnchorCaseRecord(id, category, "positive", "ACCEPT", $"EXCEPTION:{ex.GetType().Name}", false, ex.Message));
                }
            }

            void RecordNeg(string id, string category, string expected, Func<(bool Caught, string Actual, string Detail)> action)
            {
                try
                {
                    (bool caught, string actual, string detail) = action();
                    cases.Add(new AnchorCaseRecord(id, category, "negative", expected, caught ? actual : "MISSED_GAP_ACCEPTED", caught, detail));
                }
                catch (Exception ex)
                {
                    cases.Add(new AnchorCaseRecord(id, category, "negative", expected, $"EXCEPTION:{ex.GetType().Name}", false, ex.Message));
                }
            }

            // Build a synthetic family partition manifest with 500 RES_SP05_PILOT, 10 VAL_DEV_EXACT, 10 VAL_DEV_PLAY, 5 TEST_SEALED, 5 RES_SP05_PRIMARY
            var rng = new Random(20270501);
            var synthFams = GenerateSyntheticPly8Families(rng, 530);
            string manifestPath = Path.Combine(root, "synth_partition.tsv");
            var manifestLines = new List<string>(531) { "fam_hash\tmin_own\tmin_opp\tv6_split\trole\td3_line" };
            var pilotFams = synthFams[0..500];
            var devExactFams = synthFams[500..510];
            var devPlayFams = synthFams[510..520];
            var testFams = synthFams[520..525];
            var resPrimFams = synthFams[525..530];

            void AddRoleLines(BoardKey[] keys, Split sp, FamilyRole role)
            {
                foreach (BoardKey k in keys)
                {
                    manifestLines.Add($"{k.FamilyHash:x16}\t{k.MinOwn:x16}\t{k.MinOpp:x16}\t{sp}\t{FamilyPartitionManifest.FormatRole(role)}\tsynth");
                }
            }

            AddRoleLines(pilotFams, Split.Validation, FamilyRole.ResSp05Pilot);
            AddRoleLines(devExactFams, Split.Validation, FamilyRole.ValDevExact);
            AddRoleLines(devPlayFams, Split.Validation, FamilyRole.ValDevPlay);
            AddRoleLines(testFams, Split.Test, FamilyRole.TestSealed);
            AddRoleLines(resPrimFams, Split.Validation, FamilyRole.ResSp05Primary);
            File.WriteAllLines(manifestPath, manifestLines);
            FamilyPartitionManifest manifest = FamilyPartitionManifest.Load(manifestPath, requireComplete: false);

            // Generate small exact-solvable roots (D=57/58/59 => e=5..7) for instant stateless exhaustive dual oracle
            var smallRoots57 = GenerateMultiMoveEndgameRoots(rng, targetDiscs: 57, count: 15);
            var smallRoots58 = GenerateMultiMoveEndgameRoots(rng, targetDiscs: 58, count: 15);
            var smallRoots59 = GenerateMultiMoveEndgameRoots(rng, targetDiscs: 59, count: 15);

            // P01: Deterministic RES_SP05_PILOT 500 -> 200/200/100 split via sorted keys + PCG64(60607)
            RecordPos("ANC-P01-PILOT-500-DETERMINISTIC-PCG64-SPLIT", "pilot_split", () =>
            {
                var s1 = Ctl05AnchorsEngine.SplitPilotFamiliesDeterministic(manifest, 200, 200, 100, Pcg64.DefaultR06StatSeed);
                var s2 = Ctl05AnchorsEngine.SplitPilotFamiliesDeterministic(manifest, 200, 200, 100, Pcg64.DefaultR06StatSeed);
                if (s1.CombinedSplitSha256 != s2.CombinedSplitSha256 || s1.PairwiseOverlaps != 0)
                    throw new InvalidOperationException("Pilot split non-deterministic or overlapping.");
                if (s1.DevRot1Count != 200 || s1.DevRot2Count != 200 || s1.TeachQualPoolCount != 100)
                    throw new InvalidOperationException("Pilot split block counts mismatch.");
                Ctl05BlindSafety.AssertBlindSafeReport(JsonSerializer.Serialize(Ctl05AnchorsEngine.ToBlindReport(s1)));
                return $"500 -> 200/200/100 deterministic PCG64(60607), 0 overlaps, sha={s1.CombinedSplitSha256[..16]}...";
            });

            // P02: Full dual-oracle exact certification of synthetic DEV_FIXED anchor
            string devFixedSib = Path.Combine(root, "dev_fixed.sib");
            string devFixedTsv = Path.Combine(root, "dev_fixed_families.tsv");
            Ctl05AnchorCertManifest? validCert = null;
            RecordPos("ANC-P02-DUAL-ORACLE-CERTIFY-DEV-FIXED", "dual_oracle_cert", () =>
            {
                var groups = new List<SiblingGroup>();
                var fams = new List<BoardKey>();
                for (int i = 0; i < 10; i++)
                {
                    groups.Add(BuildSolvedExactGroup(smallRoots57[i].Own, smallRoots57[i].Opp));
                    fams.Add(devExactFams[i]);
                }

                WriteSibFile(devFixedSib, groups);
                Ctl05AnchorsEngine.WriteRootFamiliesTsv(devFixedTsv, fams);
                var oracle = new SyntheticExhaustiveDualOracle();
                validCert = Ctl05AnchorsEngine.CertifySiblingAnchors("DEV_FIXED", FamilyRole.ValDevExact, devFixedSib, devFixedTsv, manifest, oracle);
                Ctl05AnchorsEngine.VerifyCertManifestForScoring(validCert, devFixedSib, devFixedTsv, FamilyRole.ValDevExact);
                return $"Certified {validCert.RootCount} roots / {validCert.ChildCount} legal children across {validCert.DistinctFamilies} families ({validCert.OracleAttemptsUsed} dual-oracle calls, 0 conflicts).";
            });

            // P03: Deterministic DEV_ROT_0 construction & certification (3 roots/family across 3 D values)
            RecordPos("ANC-P03-BUILD-AND-CERTIFY-DEV-ROT0", "rot0_build", () =>
            {
                var candidates = new List<(BoardKey, ulong, ulong)>();
                for (int i = 0; i < devPlayFams.Length; i++)
                {
                    candidates.Add((devPlayFams[i], smallRoots57[i].Own, smallRoots57[i].Opp));
                    candidates.Add((devPlayFams[i], smallRoots58[i].Own, smallRoots58[i].Opp));
                    candidates.Add((devPlayFams[i], smallRoots59[i].Own, smallRoots59[i].Opp));
                }

                string rotSib = Path.Combine(root, "dev_rot_0.sib");
                string rotTsv = Path.Combine(root, "dev_rot_0_families.tsv");
                var oracle = new SyntheticExhaustiveDualOracle();
                var cert = Ctl05AnchorsEngine.BuildAndCertifyDeterministicAnchorBlock(
                    "DEV_ROT_0", FamilyRole.ValDevPlay, candidates, [57, 58, 59], manifest, oracle, rotSib, rotTsv, Pcg64.DefaultR06StatSeed);
                Ctl05AnchorsEngine.VerifyCertManifestForScoring(cert, rotSib, rotTsv, FamilyRole.ValDevPlay);
                if (cert.RootCount != 30 || cert.DistinctFamilies != 10)
                    throw new InvalidOperationException($"Unexpected DEV_ROT_0 shape: {cert.RootCount} roots / {cert.DistinctFamilies} fams.");
                return $"Built & dual-oracle certified DEV_ROT_0: {cert.RootCount} roots (3/fam across D57/58/59), {cert.ChildCount} children, 0 conflicts.";
            });

            // N01: Reject planted oracle disagreement (EG8 != Edax)
            RecordNeg("ANC-N01-REJECT-DUAL-ORACLE-CONFLICT", "oracle_conflict", nameof(StreamFaultCode.ConflictingExacts), () =>
            {
                try
                {
                    var conflictOracle = new SyntheticExhaustiveDualOracle(plantedConflictIdx: 2);
                    Ctl05AnchorsEngine.CertifySiblingAnchors("DEV_FIXED", FamilyRole.ValDevExact, devFixedSib, devFixedTsv, manifest, conflictOracle);
                    return (false, "ACCEPTED", "Missed planted 2-disc dual-oracle disagreement!");
                }
                catch (StreamContractViolationException ex) when (ex.FaultCode == StreamFaultCode.ConflictingExacts)
                {
                    return (true, ex.FaultCode.ToString(), ex.Message);
                }
            });

            // N02: Reject planted timeout / uncertified child
            RecordNeg("ANC-N02-REJECT-UNCERTIFIED-TIMEOUT-CHILD", "oracle_timeout", nameof(StreamFaultCode.InvalidLabel), () =>
            {
                try
                {
                    var timeoutOracle = new SyntheticExhaustiveDualOracle(plantedTimeoutIdx: 1);
                    Ctl05AnchorsEngine.CertifySiblingAnchors("DEV_FIXED", FamilyRole.ValDevExact, devFixedSib, devFixedTsv, manifest, timeoutOracle);
                    return (false, "ACCEPTED", "Missed planted oracle timeout!");
                }
                catch (StreamContractViolationException ex) when (ex.FaultCode == StreamFaultCode.InvalidLabel)
                {
                    return (true, ex.FaultCode.ToString(), ex.Message);
                }
            });

            // N03: Reject planted selective oracle reply
            RecordNeg("ANC-N03-REJECT-SELECTIVE-ORACLE-REPLY", "oracle_selective", nameof(StreamFaultCode.InvalidLabel), () =>
            {
                try
                {
                    var selOracle = new SyntheticExhaustiveDualOracle(plantedSelectiveIdx: 0);
                    Ctl05AnchorsEngine.CertifySiblingAnchors("DEV_FIXED", FamilyRole.ValDevExact, devFixedSib, devFixedTsv, manifest, selOracle);
                    return (false, "ACCEPTED", "Missed planted selective reply!");
                }
                catch (StreamContractViolationException ex) when (ex.FaultCode == StreamFaultCode.InvalidLabel)
                {
                    return (true, ex.FaultCode.ToString(), ex.Message);
                }
            });

            // N04: Reject planted incomplete legal child set (1 legal child dropped)
            RecordNeg("ANC-N04-REJECT-INCOMPLETE-LEGAL-CHILDREN", "incomplete_children", nameof(StreamFaultCode.IncompleteLegalMoveSet), () =>
            {
                string badSib = Path.Combine(root, "bad_incomp.sib");
                string badTsv = Path.Combine(root, "bad_incomp.tsv");
                var g0 = BuildSolvedExactGroup(smallRoots57[0].Own, smallRoots57[0].Opp);
                var dropped = new SiblingGroup(g0.ChildDiscs, g0.Flags, g0.Children[..^1]);
                WriteSibFile(badSib, [dropped]);
                Ctl05AnchorsEngine.WriteRootFamiliesTsv(badTsv, [devExactFams[0]]);
                try
                {
                    Ctl05AnchorsEngine.CertifySiblingAnchors("DEV_FIXED", FamilyRole.ValDevExact, badSib, badTsv, manifest, new SyntheticExhaustiveDualOracle());
                    return (false, "ACCEPTED", "Missed dropped legal child!");
                }
                catch (StreamContractViolationException ex) when (ex.FaultCode is StreamFaultCode.IncompleteLegalMoveSet or StreamFaultCode.InvalidSiblingGroup)
                {
                    return (true, ex.FaultCode.ToString(), ex.Message);
                }
            });

            // N05: Reject planted protected TEST_SEALED or RES_SP05_PRIMARY family leak
            RecordNeg("ANC-N05-REJECT-PROTECTED-FAMILY-LEAK", "protected_leak", nameof(StreamFaultCode.ProtectedRoleRequested), () =>
            {
                string leakTsv = Path.Combine(root, "leak_test_sealed.tsv");
                var fams = Enumerable.Repeat(devExactFams[0], 9).Append(testFams[0]).ToArray();
                Ctl05AnchorsEngine.WriteRootFamiliesTsv(leakTsv, fams);
                try
                {
                    Ctl05AnchorsEngine.CertifySiblingAnchors("DEV_FIXED", FamilyRole.ValDevExact, devFixedSib, leakTsv, manifest, new SyntheticExhaustiveDualOracle());
                    return (false, "ACCEPTED", "Missed TEST_SEALED family leak into DEV_FIXED!");
                }
                catch (StreamContractViolationException ex) when (ex.FaultCode == StreamFaultCode.ProtectedRoleRequested)
                {
                    return (true, ex.FaultCode.ToString(), ex.Message);
                }
            });

            // N06: Reject uncertified / tampered anchor cert manifest before scoring
            RecordNeg("ANC-N06-REJECT-UNCERTIFIED-OR-TAMPERED-MANIFEST", "uncertified_anchor", nameof(StreamFaultCode.InvalidLabel), () =>
            {
                try
                {
                    var badCert = validCert! with { DualOracleCertified = false, UncertifiedRoots = 1 };
                    Ctl05AnchorsEngine.VerifyCertManifestForScoring(badCert, devFixedSib, devFixedTsv, FamilyRole.ValDevExact);
                    return (false, "ACCEPTED", "Accepted uncertified anchor manifest!");
                }
                catch (StreamContractViolationException ex) when (ex.FaultCode == StreamFaultCode.InvalidLabel)
                {
                    return (true, ex.FaultCode.ToString(), ex.Message);
                }
            });

            // N07: Reject planted private host path & raw 64-char board leak in blind-safety guard
            RecordNeg("ANC-N07-REJECT-PRIVATE-PATH-AND-RAW-BOARD-LEAK", "blind_safety", nameof(StreamFaultCode.AttestationInvalid), () =>
            {
                bool caughtPath = false, caughtBoard = false;
                try
                {
                    Ctl05BlindSafety.AssertBlindSafeReport("{\"path\":\"D:\\\\Secret\\\\Training data\\\\foo.sib\"}");
                }
                catch (StreamContractViolationException ex) when (ex.FaultCode == StreamFaultCode.AttestationInvalid)
                {
                    caughtPath = true;
                }

                try
                {
                    Ctl05BlindSafety.AssertBlindSafeReport("{\"board\":\"" + new string('X', 32) + new string('O', 32) + "\"}");
                }
                catch (StreamContractViolationException ex) when (ex.FaultCode == StreamFaultCode.AttestationInvalid)
                {
                    caughtBoard = true;
                }

                return (caughtPath && caughtBoard, caughtPath && caughtBoard ? nameof(StreamFaultCode.AttestationInvalid) : "PARTIAL",
                    $"caughtPath={caughtPath}, caughtBoard={caughtBoard}");
            });

            sw.Stop();
            int pos = cases.Count(c => c.Kind == "positive");
            int neg = cases.Count(c => c.Kind == "negative");
            int passed = cases.Count(c => c.Passed);
            int failed = cases.Count - passed;
            int missed = cases.Count(c => c.Kind == "negative" && !c.Passed);

            return new AnchorSyntheticSuiteReport(
                SchemaVersion: "ctl05-anchors-synthetic-v1",
                GeneratedUtc: DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                ElapsedSeconds: sw.Elapsed.TotalSeconds,
                SyntheticInputsOnly: true,
                BlindSafeOutputVerified: true,
                TotalCases: cases.Count,
                PositiveCases: pos,
                NegativeCases: neg,
                PassedCases: passed,
                FailedCases: failed,
                MissedDefects: missed,
                Cases: cases);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                try { Directory.Delete(root, recursive: true); } catch { }
            }
        }
    }

    internal static BoardKey[] GenerateSyntheticPly8Families(Random rng, int count)
    {
        var seen = new HashSet<BoardKey>(count);
        while (seen.Count < count)
        {
            Board b = Board.Initial;
            Player p = Player.Black;
            bool ok = true;
            for (int ply = 0; ply < 8; ply++)
            {
                ulong leg = Bitboards.LegalMoves(b.Discs(p), b.Discs(p.Opponent()));
                if (leg == 0)
                {
                    p = p.Opponent();
                    leg = Bitboards.LegalMoves(b.Discs(p), b.Discs(p.Opponent()));
                    if (leg == 0) { ok = false; break; }
                }

                int cnt = BitOperations.PopCount(leg);
                int pick = rng.Next(cnt);
                int sq = 0;
                ulong m = leg;
                for (int k = 0; k <= pick; k++)
                {
                    sq = BitOperations.TrailingZeroCount(m);
                    m &= m - 1;
                }

                b = b.Play(p, new Square((byte)sq));
                p = p.Opponent();
            }

            if (ok)
            {
                seen.Add(BoardKey.Of(b.Discs(p), b.Discs(p.Opponent())));
            }
        }

        return seen.OrderBy(k => k).ToArray();
    }

    internal static List<(ulong Own, ulong Opp)> GenerateMultiMoveEndgameRoots(Random rng, int targetDiscs, int count)
    {
        var seen = new HashSet<BoardKey>(count);
        var list = new List<(ulong Own, ulong Opp)>(count);
        int tries = 0;
        while (list.Count < count && tries < count * 500)
        {
            tries++;
            Board b = Board.Initial;
            Player p = Player.Black;
            while (BitOperations.PopCount(b.Discs(Player.Black) | b.Discs(Player.White)) < targetDiscs)
            {
                ulong leg = Bitboards.LegalMoves(b.Discs(p), b.Discs(p.Opponent()));
                if (leg == 0)
                {
                    p = p.Opponent();
                    leg = Bitboards.LegalMoves(b.Discs(p), b.Discs(p.Opponent()));
                    if (leg == 0) break;
                }

                int cnt = BitOperations.PopCount(leg);
                int pick = rng.Next(cnt);
                int sq = 0;
                ulong m = leg;
                for (int k = 0; k <= pick; k++)
                {
                    sq = BitOperations.TrailingZeroCount(m);
                    m &= m - 1;
                }

                b = b.Play(p, new Square((byte)sq));
                p = p.Opponent();
            }

            ulong own = b.Discs(p);
            ulong opp = b.Discs(p.Opponent());
            if (BitOperations.PopCount(own | opp) == targetDiscs && BitOperations.PopCount(Bitboards.LegalMoves(own, opp)) >= 2)
            {
                if (seen.Add(BoardKey.Of(own, opp)))
                {
                    list.Add((own, opp));
                }
            }
        }

        if (list.Count < count)
        {
            throw new InvalidOperationException($"Could only generate {list.Count}/{count} synthetic roots at D={targetDiscs}.");
        }

        return list;
    }

    internal static SiblingGroup BuildSolvedExactGroup(ulong parentOwn, ulong parentOpp)
    {
        ulong legal = Bitboards.LegalMoves(parentOwn, parentOpp);
        var children = new List<LabeledSample>(BitOperations.PopCount(legal));
        int childDiscs = BitOperations.PopCount(parentOwn | parentOpp) + 1;
        ulong m = legal;
        while (m != 0)
        {
            int sq = BitOperations.TrailingZeroCount(m);
            m &= m - 1;
            ulong fl = Bitboards.Flips(parentOwn, parentOpp, sq);
            ulong cOwn = parentOpp ^ fl;
            ulong cOpp = parentOwn ^ fl ^ (1UL << sq);
            var solved = LabelVerification.SolveExactExhaustive(cOwn, cOpp);
            children.Add(new LabeledSample(
                cOwn, cOpp, checked((short)(solved.Score * 100)),
                LabeledKind.ExactEndgame, (byte)(64 - childDiscs),
                LabeledSource.SelfPlaySibling, 0, 0));
        }

        return new SiblingGroup((byte)childDiscs, 0, children.ToArray());
    }

    internal static void WriteSibFile(string path, IReadOnlyList<SiblingGroup> groups) =>
        SiblingGroup.WriteAll(path, groups);
}
