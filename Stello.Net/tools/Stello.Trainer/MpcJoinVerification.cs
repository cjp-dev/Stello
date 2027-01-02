using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Stello.Engine;

namespace Stello.Trainer;

/// <summary>
/// Single selected MPC calibration row with independently verified 1-to-1 original-index provenance reconciliation
/// (file, original sample index, original provenance index, board, family, side, D, split, role, and disjoint half).
/// </summary>
internal readonly record struct VerifiedMpcSelectionRow(
    string FileName,
    long SampleOriginalIndex,
    long ProvOriginalIndex,
    Sample Sample,
    ProvenanceRecord Prov,
    BoardKey FamilyKey,
    byte ActualSide,
    int Discs,
    Split Split,
    FamilyRole Role,
    string? MpcPartitionHalf);

/// <summary>Per-disc-count join verification and original-index reconciliation proof for a single <c>mpc-dXX.bin</c> shard.</summary>
internal sealed record MpcDiscJoinProof(
    int Discs,
    string FileName,
    string BinSha256Hex,
    string ProvSha256Hex,
    long TotalRows,
    long EligibleRows,
    int SelectedRows,
    long NonAllowedRoleFiltered,
    long OppositeHalfFiltered,
    long ExcludedRowsFiltered,
    long InsufficientMovesFiltered,
    long RoleTransitions,
    Dictionary<string, long> ObservedRoleCounts,
    bool ExceededLegacy500kCap,
    long Legacy500kBugIndexMismatches,
    bool IndexEqualityVerified,
    int ReconciledSelectedCount);

/// <summary>Complete verified MPC selection with 100% original-index equality proof across every selected row.</summary>
internal sealed record MpcJoinSelectionResult(
    IReadOnlyList<VerifiedMpcSelectionRow> SelectedRows,
    IReadOnlyList<MpcDiscJoinProof> PerDiscProofs,
    int FromDiscs,
    int ToDiscs,
    int PerDiscs,
    Split Split,
    string AllowedRoles,
    string ManifestSha256Hex,
    string? MpcPartitionId,
    string? MpcPartitionSha256Hex,
    string? MpcPartitionHalf,
    string? ExclusionDigestSha256Hex,
    long TotalRowsScanned,
    long TotalEligibleRows,
    long TotalNonAllowedRoleFiltered,
    long TotalOppositeHalfFiltered,
    long TotalExcludedRowsFiltered,
    long TotalInsufficientMovesFiltered,
    long TotalIndexMismatches,
    long TotalRoleViolations,
    bool JoinProofVerified,
    string SelectedIndicesDigestSha256Hex);

/// <summary>Parsed MPC CSV with explicit accounting for total data rows, active fit rows, and all-zero searched rows.</summary>
internal sealed record MpcCsvReadResult(
    List<(int Discs, int[] Values)> ActiveRows,
    int TotalDataRows,
    int AllZeroSearchedRows,
    Dictionary<int, int> AllZeroByDiscs,
    IReadOnlyDictionary<string, string> HeaderMetadata,
    string CsvSha256Hex);

/// <summary>
/// Full custodian-attested lineage, identity, index-equality, and censoring provenance proof required before
/// <c>mpc --fit &lt;csv&gt;</c> or <c>mpc-end --fit &lt;csv&gt;</c> may accept a CSV for calibration.
/// </summary>
internal sealed record MpcCsvLineageProof(
    string SchemaVersion,
    string Command,
    string AttestationId,
    string CustodianId,
    string ModelPath,
    long ModelBytes,
    string ModelSha256Hex,
    string Split,
    IReadOnlyList<string> AllowedRoles,
    string FamilyManifestSha256Hex,
    string? MpcPartitionId,
    string? MpcPartitionSha256Hex,
    string? MpcPartitionHalf,
    string? ExclusionDigestSha256Hex,
    int FromDiscs,
    int ToDiscs,
    int PerDiscs,
    int MaxDepth,
    int SolveSeconds,
    bool JoinProofVerified,
    long TotalIndexMismatches,
    long TotalRoleViolations,
    string SelectedIndicesDigestSha256Hex,
    long TotalEligibleRows,
    int TotalSampledRows,
    int TotalWrittenRows,
    int TotalActiveFitRows,
    int TotalAllZeroSearchedRows,
    int TotalCensoredTimeoutRows,
    int TotalNonExactRejectedRows,
    string CsvSha256Hex,
    IReadOnlyList<MpcDiscJoinProof> PerDiscJoinProofs,
    string ProofPayloadSha256Hex);

internal sealed record VerifiedMpcFitInput(
    MpcCsvLineageProof Proof,
    MpcCsvReadResult Csv);

/// <summary>JSON serialization and fail-closed verification for disjoint <see cref="MpcExposedPartition"/> files.</summary>
internal static class MpcExposedPartitionFile
{
    public const string CurrentSchemaVersion = "mpc-exposed-partition-v1";

    private sealed record FamilyKeyDto(
        [property: JsonPropertyName("min_own")] string MinOwn,
        [property: JsonPropertyName("min_opp")] string MinOpp);

    private sealed record PartitionFileDto(
        [property: JsonPropertyName("schema_version")] string SchemaVersion,
        [property: JsonPropertyName("partition_id")] string PartitionId,
        [property: JsonPropertyName("custodian_id")] string CustodianId,
        [property: JsonPropertyName("manifest_sha256")] string ManifestSha256,
        [property: JsonPropertyName("partition_sha256")] string PartitionSha256,
        [property: JsonPropertyName("fit_families")] List<FamilyKeyDto> FitFamilies,
        [property: JsonPropertyName("audit_families")] List<FamilyKeyDto> AuditFamilies);

    public static void Save(string path, MpcExposedPartition partition)
    {
        ArgumentNullException.ThrowIfNull(partition);
        List<FamilyKeyDto> fitList = partition
            .OppositeHalfFamiliesFor(RestrictedStreamPurpose.MpcExposedAudit)
            .OrderBy(k => k)
            .Select(k => new FamilyKeyDto(k.MinOwn.ToString("x16", CultureInfo.InvariantCulture), k.MinOpp.ToString("x16", CultureInfo.InvariantCulture)))
            .ToList();
        List<FamilyKeyDto> auditList = partition
            .OppositeHalfFamiliesFor(RestrictedStreamPurpose.MpcExposedFit)
            .OrderBy(k => k)
            .Select(k => new FamilyKeyDto(k.MinOwn.ToString("x16", CultureInfo.InvariantCulture), k.MinOpp.ToString("x16", CultureInfo.InvariantCulture)))
            .ToList();

        var dto = new PartitionFileDto(
            CurrentSchemaVersion,
            partition.PartitionId,
            partition.CustodianId,
            partition.ManifestSha256Hex,
            partition.PartitionSha256Hex,
            fitList,
            auditList);

        string fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, JsonSerializer.Serialize(dto, new JsonSerializerOptions { WriteIndented = true }));
    }

    public static MpcExposedPartition LoadVerified(string path, FamilyPartitionManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.MissingShard,
                "Disjoint MPC_EXPOSED partition file is missing.",
                path is null ? null : Path.GetFileName(path));
        }

        PartitionFileDto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<PartitionFileDto>(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.DisjointPartitionViolation,
                $"Malformed MPC_EXPOSED partition file: {ex.Message}",
                Path.GetFileName(path));
        }

        if (dto is null || !string.Equals(dto.SchemaVersion, CurrentSchemaVersion, StringComparison.Ordinal))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.DisjointPartitionViolation,
                $"Unsupported MPC_EXPOSED partition schema '{dto?.SchemaVersion ?? "null"}' (expected '{CurrentSchemaVersion}').",
                Path.GetFileName(path));
        }

        if (string.IsNullOrWhiteSpace(dto.ManifestSha256)
            || !string.Equals(dto.ManifestSha256, manifest.Sha256Hex, StringComparison.OrdinalIgnoreCase))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ManifestDigestMismatch,
                "MPC_EXPOSED partition manifest_sha256 does not match the loaded FamilyPartitionManifest.",
                Path.GetFileName(path));
        }

        if (dto.FitFamilies is null || dto.AuditFamilies is null)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.DisjointPartitionViolation,
                "MPC_EXPOSED partition file is missing fit_families or audit_families.",
                Path.GetFileName(path));
        }

        static List<BoardKey> ParseKeys(List<FamilyKeyDto> list, string halfName, string fileName)
        {
            var keys = new List<BoardKey>(list.Count);
            foreach (FamilyKeyDto item in list)
            {
                if (item is null
                    || !ulong.TryParse(item.MinOwn, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong own)
                    || !ulong.TryParse(item.MinOpp, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong opp))
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.DisjointPartitionViolation,
                        $"Invalid hex BoardKey entry in MPC_EXPOSED {halfName} partition.",
                        fileName);
                }

                keys.Add(new BoardKey(own, opp));
            }

            return keys;
        }

        string relName = Path.GetFileName(path);
        List<BoardKey> fitKeys = ParseKeys(dto.FitFamilies, "fit", relName);
        List<BoardKey> auditKeys = ParseKeys(dto.AuditFamilies, "audit", relName);

        MpcExposedPartition verified = MpcExposedPartition.CreateVerified(
            manifest,
            fitKeys,
            auditKeys,
            dto.CustodianId,
            dto.PartitionId);

        if (string.IsNullOrWhiteSpace(dto.PartitionSha256)
            || !string.Equals(dto.PartitionSha256, verified.PartitionSha256Hex, StringComparison.OrdinalIgnoreCase))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.DisjointPartitionViolation,
                "MPC_EXPOSED partition_sha256 does not match the computed partition digest.",
                relName);
        }

        return verified;
    }
}

/// <summary>
/// CTL-04 / join verification, original-index-preserving MPC loader, independent row reconciliation,
/// strict endgame exactness assertion, and attested CSV lineage verifier.
/// Blocking unproved calibration is a prospective fail-closed control, not a claim of past leakage.
/// </summary>
internal static class MpcJoinVerification
{
    public const string CsvProofSchemaVersion = "mpc-csv-lineage-proof-v1";
    public const int LegacyPreFilterCap = 500_000;
    private const int StreamChunkRows = 16_384;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    /// <summary>
    /// Pure arithmetic reproduction of the legacy M05-JOIN bug (<c>TrainingData.Load</c> striding
    /// <c>j = floor(i * N / take)</c> paired against consecutive <c>prov[i]</c>).
    /// Used exclusively for synthetic boundary verification and diagnostic reporting.
    /// </summary>
    public static long ComputeLegacyBuggyStridedIndex(long sampledIndex, long totalRows, long cap = LegacyPreFilterCap)
    {
        long take = Math.Min(totalRows, cap);
        return take == totalRows ? sampledIndex : sampledIndex * totalRows / take;
    }

    public static long CountLegacyBuggyIndexMismatches(long totalRows, long cap = LegacyPreFilterCap)
    {
        if (totalRows <= cap)
        {
            return 0;
        }

        long mismatches = 0;
        for (long i = 0; i < cap; i++)
        {
            if (ComputeLegacyBuggyStridedIndex(i, totalRows, cap) != i)
            {
                mismatches++;
            }
        }

        return mismatches;
    }

    public static string CompanionProofPath(string csvPath) => csvPath + ".proof.json";

    public static bool IsHex64(string? text)
    {
        if (text is null || text.Length != 64)
        {
            return false;
        }

        for (int i = 0; i < 64; i++)
        {
            char c = text[i];
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')))
            {
                return false;
            }
        }

        return true;
    }

    public static bool IsAllZeroSearchedSeries(ReadOnlySpan<int> values, int firstSearched)
    {
        if (firstSearched >= values.Length)
        {
            return true;
        }

        for (int i = firstSearched; i < values.Length; i++)
        {
            if (values[i] != 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Asserts that an endgame solve result returned by <c>SearchLimits.Solve</c> genuinely has
    /// <see cref="ScoreKind.Exact"/> (not merely <c>.Score</c>) and a valid disc difference in <c>[-64, +64]</c>.
    /// </summary>
    public static int AssertExactEndgameSolveResult(SearchResult result, int discs, string fileName, long originalIndex)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Kind != ScoreKind.Exact)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidLabel,
                $"mpc-end requires ScoreKind.Exact from SearchLimits.Solve, got ScoreKind.{result.Kind} (score={result.Score}, depth={result.Depth}) at '{fileName}' row {originalIndex} (D={discs}).",
                fileName);
        }

        if (result.Score is < -64 or > 64)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidLabel,
                $"mpc-end exact disc score {result.Score} is out of valid range [-64, +64] at '{fileName}' row {originalIndex} (D={discs}).",
                fileName);
        }

        return result.Score;
    }

    /// <summary>
    /// Pairs every board with its exact original-index provenance record in 1-to-1 streaming lockstep BEFORE
    /// any role filtering or striding, rejects missing required D, truncated tails, equal-length sidecar swaps,
    /// wrong sides/roles, and empty eligible strata, supports disjoint <see cref="MpcExposedPartition"/> halves,
    /// and independently reconciles file, original index, board, family, side, D, split, and role on every selected row.
    /// </summary>
    public static MpcJoinSelectionResult LoadVerifiedMpcPositions(
        string dataDir,
        Split split,
        int from,
        int to,
        int perDiscs,
        FamilyPartitionManifest? manifest,
        IReadOnlyCollection<FamilyRole>? allowedRoles,
        MpcExposedPartition? mpcPartition = null,
        RestrictedStreamPurpose purpose = RestrictedStreamPurpose.MpcExposedFit,
        IBlindExclusionService? exclusionService = null,
        string? expectedExclusionDigestSha256Hex = null,
        IReadOnlyDictionary<string, (string BinSha256, string ProvSha256)>? attestedShardDigests = null,
        bool requirePostPly8Only = true)
    {
        // 1. Fail-closed preconditions (zero file I/O before access contract passes).
        if (string.IsNullOrWhiteSpace(dataDir))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.MixedOrImplicitReaderRejected,
                "Explicit --data folder is required for MPC position loading (implicit defaults are forbidden).");
        }

        if (split == Split.Test)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ProtectedRoleRequested,
                "Split.Test is forbidden for MPC calibration.");
        }

        if (split != Split.Mpc)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.MixedOrImplicitReaderRejected,
                $"MPC loading requires Split.Mpc, got Split.{split}.");
        }

        if (!RestrictedReaderPolicy.IsMpcPurpose(purpose))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.WrongRole,
                $"MPC loading requires MpcExposedFit or MpcExposedAudit purpose, got {purpose}.");
        }

        FamilyRole validatedRole = RestrictedReaderPolicy.ValidateRoleRequest(purpose, allowedRoles);
        if (validatedRole != FamilyRole.MpcExposed)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.WrongRole,
                $"MPC loading permits only MPC_EXPOSED, got {FamilyPartitionManifest.FormatRole(validatedRole)}.");
        }

        if (manifest is null)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.MixedOrImplicitReaderRejected,
                "Explicit --family-manifest is required for MPC position loading.");
        }

        if (requirePostPly8Only && from < 12)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.PrePly8Rejected,
                $"Pre-ply-8 disc count D={from} < 12 is rejected for MPC calibration.");
        }

        if (to < from || to > TrainingData.MaxDiscs)
        {
            throw new ArgumentOutOfRangeException(nameof(to), $"Invalid disc range {from}..{to}.");
        }

        if (perDiscs < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(perDiscs), "perDiscs must be >= 1.");
        }

        if (mpcPartition is not null
            && !string.Equals(mpcPartition.ManifestSha256Hex, manifest.Sha256Hex, StringComparison.OrdinalIgnoreCase))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ManifestDigestMismatch,
                "MpcExposedPartition manifest SHA-256 does not match the loaded FamilyPartitionManifest.");
        }

        if (exclusionService is not null)
        {
            if (expectedExclusionDigestSha256Hex is not null)
            {
                exclusionService.ValidateForPurpose(purpose, expectedExclusionDigestSha256Hex, manifest.Sha256Hex);
            }
            else
            {
                exclusionService.ValidateForPurpose(purpose, exclusionService.Attestation.ExclusionDigestSha256Hex, manifest.Sha256Hex);
            }
        }

        if (!Directory.Exists(dataDir))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.MissingShard,
                "MPC data directory does not exist.");
        }

        string? activeHalfLabel = mpcPartition is null
            ? null
            : purpose == RestrictedStreamPurpose.MpcExposedFit ? "Fit" : "Audit";

        var provHashToExpectedFile = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (attestedShardDigests is not null)
        {
            foreach (KeyValuePair<string, (string BinSha256, string ProvSha256)> kv in attestedShardDigests)
            {
                if (!string.IsNullOrWhiteSpace(kv.Value.ProvSha256))
                {
                    provHashToExpectedFile.TryAdd(kv.Value.ProvSha256.ToUpperInvariant(), kv.Key);
                }
            }
        }

        var selectedRows = new List<VerifiedMpcSelectionRow>();
        var perDiscProofs = new List<MpcDiscJoinProof>(to - from + 1);
        using var selectedDigestHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        selectedDigestHash.AppendData(Encoding.UTF8.GetBytes(
            $"MPC_JOIN_SELECTION_V1\n{manifest.Sha256Hex.ToUpperInvariant()}\n{mpcPartition?.PartitionSha256Hex ?? "none"}\n{activeHalfLabel ?? "unpartitioned"}\n"));

        long grandScanned = 0;
        long grandEligible = 0;
        long grandNonAllowedRole = 0;
        long grandOppositeHalf = 0;
        long grandExcluded = 0;
        long grandInsufficientMoves = 0;

        byte[] binChunk = new byte[StreamChunkRows * Sample.Bytes];
        byte[] provChunk = new byte[StreamChunkRows * ProvenanceRecord.Bytes];
        Span<byte> singleBin = stackalloc byte[Sample.Bytes];
        Span<byte> singleProv = stackalloc byte[ProvenanceRecord.Bytes];

        for (int discs = from; discs <= to; discs++)
        {
            string fileName = TrainingData.FileName(Split.Mpc, discs);
            string binPath = Path.Combine(dataDir, fileName);
            string provPath = ProvenanceRecord.SidecarPath(binPath);

            // Missing required D or missing sidecar MUST fail closed (never silently skipped).
            if (!File.Exists(binPath))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.MissingShard,
                    $"Missing required MPC shard '{fileName}' for D={discs} (requested range {from}..{to}).",
                    fileName);
            }

            if (!File.Exists(provPath))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.MissingShard,
                    $"Missing required MPC provenance sidecar '{fileName}.prov' for D={discs}.",
                    fileName + ".prov");
            }

            long binLen = new FileInfo(binPath).Length;
            long provLen = new FileInfo(provPath).Length;
            if (binLen == 0 || provLen == 0)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.EmptyRequiredCell,
                    $"Empty required MPC shard or sidecar for D={discs}: bin={binLen} B, prov={provLen} B.",
                    fileName);
            }

            if (binLen % Sample.Bytes != 0)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.TruncatedTail,
                    $"Truncated MPC .bin shard '{fileName}': {binLen} B is not a multiple of {Sample.Bytes}.",
                    fileName);
            }

            if (provLen % ProvenanceRecord.Bytes != 0)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.TruncatedTail,
                    $"Truncated MPC .prov sidecar '{fileName}.prov': {provLen} B is not a multiple of {ProvenanceRecord.Bytes}.",
                    fileName + ".prov");
            }

            long totalBinRows = binLen / Sample.Bytes;
            long totalProvRows = provLen / ProvenanceRecord.Bytes;
            if (totalBinRows != totalProvRows)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.SidecarCountMismatch,
                    $"MPC sidecar count mismatch for '{fileName}': bin={totalBinRows}, prov={totalProvRows}.",
                    fileName);
            }

            // Pass 1: stream EVERY row j in [0, totalBinRows) in exact 1-to-1 lockstep BEFORE filtering or striding.
            var eligibleOrigIndices = new List<long>();
            var observedRoles = new Dictionary<string, long>(StringComparer.Ordinal);
            long nonAllowedRoleFiltered = 0;
            long oppositeHalfFiltered = 0;
            long excludedRowsFiltered = 0;
            long insufficientMovesFiltered = 0;
            long roleTransitions = 0;
            FamilyRole? prevRole = null;

            using var binHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var provHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

            using (var binStream = new FileStream(binPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 18, FileOptions.SequentialScan))
            using (var provStream = new FileStream(provPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 18, FileOptions.SequentialScan))
            {
                long rowCursor = 0;
                while (rowCursor < totalBinRows)
                {
                    int rowsToRead = (int)Math.Min(StreamChunkRows, totalBinRows - rowCursor);
                    int binBytesExpected = rowsToRead * Sample.Bytes;
                    int provBytesExpected = rowsToRead * ProvenanceRecord.Bytes;

                    ReadExactBytes(binStream, binChunk.AsSpan(0, binBytesExpected), fileName);
                    ReadExactBytes(provStream, provChunk.AsSpan(0, provBytesExpected), fileName + ".prov");

                    binHash.AppendData(binChunk.AsSpan(0, binBytesExpected));
                    provHash.AppendData(provChunk.AsSpan(0, provBytesExpected));

                    for (int k = 0; k < rowsToRead; k++)
                    {
                        long origIdx = rowCursor + k;
                        Sample s = Sample.Read(binChunk.AsSpan(k * Sample.Bytes, Sample.Bytes));
                        ProvenanceRecord pr = ProvenanceRecord.Read(provChunk.AsSpan(k * ProvenanceRecord.Bytes, ProvenanceRecord.Bytes));

                        FamilyRole verifiedRole = ValidatePairedMpcBinRow(
                            s,
                            pr,
                            discs,
                            manifest,
                            requirePostPly8Only,
                            fileName,
                            origIdx,
                            out ulong ownLegal);

                        string roleName = FamilyPartitionManifest.FormatRole(verifiedRole);
                        observedRoles[roleName] = observedRoles.GetValueOrDefault(roleName) + 1;
                        if (prevRole.HasValue && prevRole.Value != verifiedRole)
                        {
                            roleTransitions++;
                        }

                        prevRole = verifiedRole;

                        // Role filter (applied strictly AFTER 1-to-1 pairing with exact origIdx!).
                        if (verifiedRole != FamilyRole.MpcExposed)
                        {
                            nonAllowedRoleFiltered++;
                            continue;
                        }

                        // Disjoint MPC_EXPOSED fit/audit partition filter.
                        if (mpcPartition is not null)
                        {
                            bool inFit = mpcPartition.IsFitFamily(pr.FamilyKey);
                            bool inAudit = mpcPartition.IsAuditFamily(pr.FamilyKey);
                            if (!inFit && !inAudit)
                            {
                                throw new StreamContractViolationException(
                                    StreamFaultCode.DisjointPartitionViolation,
                                    $"MPC_EXPOSED family at '{fileName}' row {origIdx} is absent from the attested disjoint fit/audit partition.",
                                    fileName);
                            }

                            bool inActiveHalf = purpose == RestrictedStreamPurpose.MpcExposedFit ? inFit : inAudit;
                            if (!inActiveHalf)
                            {
                                oppositeHalfFiltered++;
                                continue;
                            }
                        }

                        // Optional custodian blind exclusion service (cross-role/panel/opposite-half board isolation).
                        if (exclusionService is not null)
                        {
                            if (exclusionService.IsFamilyExcluded(pr.FamilyKey, out _)
                                || exclusionService.IsBoardExcluded(discs, s.Own, s.Opponent, out _))
                            {
                                excludedRowsFiltered++;
                                continue;
                            }
                        }

                        // MPC calibration requires >= 2 legal moves (single-move forced positions have no search branching).
                        if (BitOperations.PopCount(ownLegal) < 2)
                        {
                            insufficientMovesFiltered++;
                            continue;
                        }

                        eligibleOrigIndices.Add(origIdx);
                    }

                    rowCursor += rowsToRead;
                }

                // Exact EOF verification: no unread trailing bytes.
                if (binStream.Position != binLen || binStream.ReadByte() != -1)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.TruncatedTail,
                        $"Unexpected extra bytes beyond expected EOF in '{fileName}'.",
                        fileName);
                }

                if (provStream.Position != provLen || provStream.ReadByte() != -1)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.TruncatedTail,
                        $"Unexpected extra bytes beyond expected EOF in '{fileName}.prov'.",
                        fileName + ".prov");
                }
            }

            string binSha = Convert.ToHexString(binHash.GetHashAndReset());
            string provSha = Convert.ToHexString(provHash.GetHashAndReset());

            // Attested digest verification (catches equal-length same-D sidecar swaps immediately).
            if (attestedShardDigests is not null && attestedShardDigests.TryGetValue(fileName, out (string BinSha256, string ProvSha256) attested))
            {
                if (!string.Equals(provSha, attested.ProvSha256, StringComparison.OrdinalIgnoreCase))
                {
                    string extra = provHashToExpectedFile.TryGetValue(provSha, out string? otherShard)
                        ? $" (sidecar digest matches '{otherShard}.prov')"
                        : "";
                    throw new StreamContractViolationException(
                        StreamFaultCode.EqualLengthSidecarSwap,
                        $"MPC sidecar digest mismatch / equal-length swap on '{fileName}.prov'{extra}.",
                        fileName + ".prov");
                }

                if (!string.Equals(binSha, attested.BinSha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.ShardDigestMismatch,
                        $"MPC shard digest mismatch on '{fileName}'.",
                        fileName);
                }
            }

            // Fail closed on empty eligible stratum for ANY required D.
            if (eligibleOrigIndices.Count == 0)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.EmptyRequiredCell,
                    $"MPC stratum D={discs} ('{fileName}') has 0 eligible MPC_EXPOSED positions (scanned={totalBinRows}, confirmFiltered={nonAllowedRoleFiltered}, oppositeHalf={oppositeHalfFiltered}, excluded={excludedRowsFiltered}, lt2Moves={insufficientMovesFiltered}).",
                    fileName);
            }

            // Stride deterministically over the verified, 1-to-1-paired original indices.
            int step = Math.Max(1, eligibleOrigIndices.Count / perDiscs);
            var selectedOrigIndices = new List<long>(Math.Min(perDiscs, eligibleOrigIndices.Count));
            for (int k = 0; k < eligibleOrigIndices.Count && selectedOrigIndices.Count < perDiscs; k += step)
            {
                selectedOrigIndices.Add(eligibleOrigIndices[k]);
            }

            // Pass 2: Independently re-read every selected original index from BOTH .bin and .prov and reconcile
            // ALL 8 contract fields: file, original index (j == provIndex), board, family, side, D, split, and role.
            int reconciledCount = 0;
            using (var binVerify = new FileStream(binPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16))
            using (var provVerify = new FileStream(provPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16))
            {
                foreach (long origIdx in selectedOrigIndices)
                {
                    long sampleOrigIdx = origIdx;
                    long provOrigIdx = origIdx;
                    long binPos = sampleOrigIdx * Sample.Bytes;
                    long provPos = provOrigIdx * ProvenanceRecord.Bytes;
                    if (binVerify.Position != binPos)
                    {
                        binVerify.Seek(binPos, SeekOrigin.Begin);
                    }

                    if (provVerify.Position != provPos)
                    {
                        provVerify.Seek(provPos, SeekOrigin.Begin);
                    }

                    ReadExactBytes(binVerify, singleBin, fileName);
                    ReadExactBytes(provVerify, singleProv, fileName + ".prov");

                    Sample s = Sample.Read(singleBin);
                    ProvenanceRecord pr = ProvenanceRecord.Read(singleProv);

                    VerifiedMpcSelectionRow row = ReconcileSelectedRow(
                        fileName,
                        sampleOrigIdx,
                        provOrigIdx,
                        totalBinRows,
                        s,
                        pr,
                        discs,
                        manifest,
                        mpcPartition,
                        purpose,
                        activeHalfLabel,
                        requirePostPly8Only);

                    AppendSelectedRowToDigest(selectedDigestHash, row);
                    selectedRows.Add(row);
                    reconciledCount++;
                }
            }

            if (reconciledCount != selectedOrigIndices.Count || reconciledCount == 0)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.UnaccountedRows,
                    $"Reconciliation count mismatch on '{fileName}': reconciled={reconciledCount}, selected={selectedOrigIndices.Count}.",
                    fileName);
            }

            long legacyBugMismatches = CountLegacyBuggyIndexMismatches(totalBinRows, LegacyPreFilterCap);
            perDiscProofs.Add(new MpcDiscJoinProof(
                Discs: discs,
                FileName: fileName,
                BinSha256Hex: binSha,
                ProvSha256Hex: provSha,
                TotalRows: totalBinRows,
                EligibleRows: eligibleOrigIndices.Count,
                SelectedRows: reconciledCount,
                NonAllowedRoleFiltered: nonAllowedRoleFiltered,
                OppositeHalfFiltered: oppositeHalfFiltered,
                ExcludedRowsFiltered: excludedRowsFiltered,
                InsufficientMovesFiltered: insufficientMovesFiltered,
                RoleTransitions: roleTransitions,
                ObservedRoleCounts: observedRoles,
                ExceededLegacy500kCap: totalBinRows > LegacyPreFilterCap,
                Legacy500kBugIndexMismatches: legacyBugMismatches,
                IndexEqualityVerified: true,
                ReconciledSelectedCount: reconciledCount));

            grandScanned += totalBinRows;
            grandEligible += eligibleOrigIndices.Count;
            grandNonAllowedRole += nonAllowedRoleFiltered;
            grandOppositeHalf += oppositeHalfFiltered;
            grandExcluded += excludedRowsFiltered;
            grandInsufficientMoves += insufficientMovesFiltered;
        }

        string selectedDigest = Convert.ToHexString(selectedDigestHash.GetHashAndReset());
        return new MpcJoinSelectionResult(
            SelectedRows: selectedRows,
            PerDiscProofs: perDiscProofs,
            FromDiscs: from,
            ToDiscs: to,
            PerDiscs: perDiscs,
            Split: Split.Mpc,
            AllowedRoles: FamilyPartitionManifest.FormatRole(FamilyRole.MpcExposed),
            ManifestSha256Hex: manifest.Sha256Hex.ToUpperInvariant(),
            MpcPartitionId: mpcPartition?.PartitionId,
            MpcPartitionSha256Hex: mpcPartition?.PartitionSha256Hex,
            MpcPartitionHalf: activeHalfLabel,
            ExclusionDigestSha256Hex: exclusionService?.Attestation.ExclusionDigestSha256Hex,
            TotalRowsScanned: grandScanned,
            TotalEligibleRows: grandEligible,
            TotalNonAllowedRoleFiltered: grandNonAllowedRole,
            TotalOppositeHalfFiltered: grandOppositeHalf,
            TotalExcludedRowsFiltered: grandExcluded,
            TotalInsufficientMovesFiltered: grandInsufficientMoves,
            TotalIndexMismatches: 0,
            TotalRoleViolations: 0,
            JoinProofVerified: true,
            SelectedIndicesDigestSha256Hex: selectedDigest);
    }

    /// <summary>
    /// Independently re-opens the raw <c>.bin</c> and <c>.prov</c> shards on disk and verifies 100% original-index
    /// equality and 8-field reconciliation (file, index, board, family, side, D, split, role) plus selection digest
    /// for every row in <paramref name="selection"/>.
    /// </summary>
    public static void VerifySelectedRowsReconciliation(
        string dataDir,
        FamilyPartitionManifest manifest,
        MpcJoinSelectionResult selection,
        MpcExposedPartition? mpcPartition = null,
        RestrictedStreamPurpose purpose = RestrictedStreamPurpose.MpcExposedFit,
        bool requirePostPly8Only = true)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(selection);

        if (!selection.JoinProofVerified || selection.TotalIndexMismatches != 0 || selection.TotalRoleViolations != 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                "Selection does not attest a clean join proof.");
        }

        if (!string.Equals(selection.ManifestSha256Hex, manifest.Sha256Hex, StringComparison.OrdinalIgnoreCase))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ManifestDigestMismatch,
                "Selection manifest SHA-256 disagrees with the loaded manifest.");
        }

        if (selection.SelectedRows.Count == 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.EmptyRequiredCell,
                "Selection contains 0 rows.");
        }

        string? expectedHalf = mpcPartition is null
            ? null
            : purpose == RestrictedStreamPurpose.MpcExposedFit ? "Fit" : "Audit";
        if (!string.Equals(selection.MpcPartitionHalf, expectedHalf, StringComparison.Ordinal))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.DisjointPartitionViolation,
                $"Selection partition half '{selection.MpcPartitionHalf ?? "none"}' disagrees with expected '{expectedHalf ?? "none"}'.");
        }

        using var recomputedHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        recomputedHash.AppendData(Encoding.UTF8.GetBytes(
            $"MPC_JOIN_SELECTION_V1\n{manifest.Sha256Hex.ToUpperInvariant()}\n{mpcPartition?.PartitionSha256Hex ?? "none"}\n{expectedHalf ?? "unpartitioned"}\n"));

        Span<byte> singleBin = stackalloc byte[Sample.Bytes];
        Span<byte> singleProv = stackalloc byte[ProvenanceRecord.Bytes];

        foreach (IGrouping<string, VerifiedMpcSelectionRow> fileGroup in selection.SelectedRows.GroupBy(r => r.FileName, StringComparer.Ordinal))
        {
            string binPath = Path.Combine(dataDir, fileGroup.Key);
            string provPath = ProvenanceRecord.SidecarPath(binPath);
            if (!File.Exists(binPath) || !File.Exists(provPath))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.MissingShard,
                    $"Missing shard or sidecar during independent reconciliation: '{fileGroup.Key}'.",
                    fileGroup.Key);
            }

            long binLen = new FileInfo(binPath).Length;
            long provLen = new FileInfo(provPath).Length;
            if (binLen % Sample.Bytes != 0 || provLen % ProvenanceRecord.Bytes != 0)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.TruncatedTail,
                    $"Truncated file during independent reconciliation: '{fileGroup.Key}'.",
                    fileGroup.Key);
            }

            long totalRows = binLen / Sample.Bytes;
            if (totalRows != provLen / ProvenanceRecord.Bytes)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.SidecarCountMismatch,
                    $"Sidecar count mismatch during independent reconciliation: '{fileGroup.Key}'.",
                    fileGroup.Key);
            }

            using var binStream = new FileStream(binPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
            using var provStream = new FileStream(provPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);

            foreach (VerifiedMpcSelectionRow claimed in fileGroup)
            {
                if (claimed.SampleOriginalIndex != claimed.ProvOriginalIndex)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.InvalidProvenance,
                        $"Original index mismatch in '{fileGroup.Key}': sampleIdx={claimed.SampleOriginalIndex} != provIdx={claimed.ProvOriginalIndex}.",
                        fileGroup.Key);
                }

                if (claimed.SampleOriginalIndex < 0 || claimed.SampleOriginalIndex >= totalRows)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.InvalidProvenance,
                        $"Out-of-bounds original index {claimed.SampleOriginalIndex} in '{fileGroup.Key}' (rows={totalRows}).",
                        fileGroup.Key);
                }

                long binPos = claimed.SampleOriginalIndex * Sample.Bytes;
                long provPos = claimed.ProvOriginalIndex * ProvenanceRecord.Bytes;
                if (binStream.Position != binPos)
                {
                    binStream.Seek(binPos, SeekOrigin.Begin);
                }

                if (provStream.Position != provPos)
                {
                    provStream.Seek(provPos, SeekOrigin.Begin);
                }

                ReadExactBytes(binStream, singleBin, fileGroup.Key);
                ReadExactBytes(provStream, singleProv, fileGroup.Key + ".prov");

                Sample diskSample = Sample.Read(singleBin);
                ProvenanceRecord diskProv = ProvenanceRecord.Read(singleProv);

                if (diskSample != claimed.Sample || diskProv != claimed.Prov)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.EqualLengthSidecarSwap,
                        $"Disk bytes at original index {claimed.SampleOriginalIndex} of '{fileGroup.Key}' disagree with claimed selection row.",
                        fileGroup.Key);
                }

                VerifiedMpcSelectionRow verified = ReconcileSelectedRow(
                    fileGroup.Key,
                    claimed.SampleOriginalIndex,
                    claimed.ProvOriginalIndex,
                    totalRows,
                    diskSample,
                    diskProv,
                    claimed.Discs,
                    manifest,
                    mpcPartition,
                    purpose,
                    expectedHalf,
                    requirePostPly8Only);

                if (verified != claimed)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.InvalidProvenance,
                        $"Reconciled metadata disagrees with claimed selection row at index {claimed.SampleOriginalIndex} of '{fileGroup.Key}'.",
                        fileGroup.Key);
                }
            }
        }

        // Hash in exact selection order so order-sensitive digest matches bit-for-bit.
        foreach (VerifiedMpcSelectionRow row in selection.SelectedRows)
        {
            AppendSelectedRowToDigest(recomputedHash, row);
        }

        string actualDigest = Convert.ToHexString(recomputedHash.GetHashAndReset());
        if (!string.Equals(actualDigest, selection.SelectedIndicesDigestSha256Hex, StringComparison.OrdinalIgnoreCase))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                "Recomputed selected-indices digest disagrees with selection.SelectedIndicesDigestSha256Hex.");
        }
    }

    public static MpcCsvReadResult ReadValuesWithAccounting(string csvPath, int firstSearched)
    {
        if (string.IsNullOrWhiteSpace(csvPath) || !File.Exists(csvPath))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                "MPC CSV file does not exist.");
        }

        string csvSha = Provenance.FileSha256(csvPath);
        var headerMeta = new Dictionary<string, string>(StringComparer.Ordinal);
        var activeRows = new List<(int Discs, int[] Values)>();
        var allZeroByDiscs = new Dictionary<int, int>();
        int totalDataRows = 0;
        int allZeroCount = 0;
        bool sawColumnHeader = false;
        int lineNo = 0;

        foreach (string rawLine in File.ReadLines(csvPath))
        {
            lineNo++;
            string line = rawLine.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (line.StartsWith('#'))
            {
                ParseHeaderKeyValues(line[1..], headerMeta);
                continue;
            }

            if (!sawColumnHeader)
            {
                sawColumnHeader = true;
                if (!line.StartsWith("discs,", StringComparison.OrdinalIgnoreCase))
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.UnprovedCsvRejected,
                        $"Unexpected MPC CSV column header at line {lineNo}.");
                }

                continue;
            }

            string[] parts = line.Split(',');
            if (parts.Length < firstSearched + 2)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.UnprovedCsvRejected,
                    $"Malformed MPC CSV row at line {lineNo}: expected >= {firstSearched + 2} columns, got {parts.Length}.");
            }

            if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int discs)
                || discs is < 12 or > 64)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.UnprovedCsvRejected,
                    $"Invalid disc count '{parts[0]}' in MPC CSV line {lineNo}.");
            }

            var values = new int[parts.Length - 1];
            for (int i = 0; i < values.Length; i++)
            {
                if (!int.TryParse(parts[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out values[i]))
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.UnprovedCsvRejected,
                        $"Invalid integer value '{parts[i + 1]}' in MPC CSV line {lineNo}.");
                }
            }

            totalDataRows++;
            if (IsAllZeroSearchedSeries(values, firstSearched))
            {
                allZeroCount++;
                allZeroByDiscs[discs] = allZeroByDiscs.GetValueOrDefault(discs) + 1;
            }
            else
            {
                activeRows.Add((discs, values));
            }
        }

        if (!sawColumnHeader)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                "MPC CSV is missing its column header.");
        }

        return new MpcCsvReadResult(activeRows, totalDataRows, allZeroCount, allZeroByDiscs, headerMeta, csvSha);
    }

    public static MpcCsvLineageProof BuildAndSaveCsvLineageProof(
        string csvPath,
        string command,
        string attestationId,
        string custodianId,
        string modelPath,
        long modelBytes,
        string modelSha256Hex,
        MpcJoinSelectionResult selection,
        int maxDepth,
        int solveSeconds,
        int writtenRows,
        int activeFitRows,
        int allZeroSearchedRows,
        int censoredTimeoutRows,
        int nonExactRejectedRows)
    {
        if (!IsHex64(modelSha256Hex) || modelBytes <= 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                $"Cannot attest MPC CSV proof without a verified model file digest (bytes={modelBytes}, sha256={modelSha256Hex}).");
        }

        string csvSha = Provenance.FileSha256(csvPath);
        var draft = new MpcCsvLineageProof(
            SchemaVersion: CsvProofSchemaVersion,
            Command: command,
            AttestationId: attestationId,
            CustodianId: custodianId,
            ModelPath: modelPath,
            ModelBytes: modelBytes,
            ModelSha256Hex: modelSha256Hex.ToUpperInvariant(),
            Split: selection.Split.ToString(),
            AllowedRoles: [selection.AllowedRoles],
            FamilyManifestSha256Hex: selection.ManifestSha256Hex.ToUpperInvariant(),
            MpcPartitionId: selection.MpcPartitionId,
            MpcPartitionSha256Hex: selection.MpcPartitionSha256Hex?.ToUpperInvariant(),
            MpcPartitionHalf: selection.MpcPartitionHalf,
            ExclusionDigestSha256Hex: selection.ExclusionDigestSha256Hex?.ToUpperInvariant(),
            FromDiscs: selection.FromDiscs,
            ToDiscs: selection.ToDiscs,
            PerDiscs: selection.PerDiscs,
            MaxDepth: maxDepth,
            SolveSeconds: solveSeconds,
            JoinProofVerified: selection.JoinProofVerified,
            TotalIndexMismatches: selection.TotalIndexMismatches,
            TotalRoleViolations: selection.TotalRoleViolations,
            SelectedIndicesDigestSha256Hex: selection.SelectedIndicesDigestSha256Hex.ToUpperInvariant(),
            TotalEligibleRows: selection.TotalEligibleRows,
            TotalSampledRows: selection.SelectedRows.Count,
            TotalWrittenRows: writtenRows,
            TotalActiveFitRows: activeFitRows,
            TotalAllZeroSearchedRows: allZeroSearchedRows,
            TotalCensoredTimeoutRows: censoredTimeoutRows,
            TotalNonExactRejectedRows: nonExactRejectedRows,
            CsvSha256Hex: csvSha.ToUpperInvariant(),
            PerDiscJoinProofs: selection.PerDiscProofs,
            ProofPayloadSha256Hex: "");

        string payloadSha = ComputeProofPayloadSha256(draft);
        MpcCsvLineageProof finalProof = draft with { ProofPayloadSha256Hex = payloadSha };

        string proofPath = CompanionProofPath(csvPath);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(proofPath))!);
        File.WriteAllText(proofPath, JsonSerializer.Serialize(finalProof, JsonOptions));
        return finalProof;
    }

    /// <summary>
    /// Fail-closed gate for <c>mpc --fit &lt;csv&gt;</c> and <c>mpc-end --fit &lt;csv&gt;</c>.
    /// Blocks all unproved or inherited CSV files unless full attested lineage, identity, index-equality,
    /// CSV digest, and explicit censoring/all-zero provenance verify 100%.
    /// Blocking unproved calibration is a prospective control, not a claim of past leakage.
    /// </summary>
    public static VerifiedMpcFitInput VerifyAttestedCsvForFit(
        string csvPath,
        string? proofPath,
        string expectedCommand,
        int firstSearched,
        FamilyPartitionManifest? cliManifest = null,
        MpcExposedPartition? cliPartition = null,
        string? cliHalf = null)
    {
        if (string.IsNullOrWhiteSpace(csvPath) || !File.Exists(csvPath))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                "MPC --fit CSV file is missing or empty.");
        }

        if (string.IsNullOrWhiteSpace(proofPath))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                $"Unproved '{expectedCommand} --fit <csv>' calibration is blocked: supply --fit-proof <proof.json> binding attested lineage, original-index join, model/manifest digests, and explicit censoring/all-zero accounting (no inherited CSV shortcut).");
        }

        if (!File.Exists(proofPath))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                $"MPC --fit-proof file does not exist: '{Path.GetFileName(proofPath)}'.");
        }

        MpcCsvLineageProof? proof;
        try
        {
            proof = JsonSerializer.Deserialize<MpcCsvLineageProof>(File.ReadAllText(proofPath), JsonOptions);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                $"Malformed MPC --fit-proof JSON: {ex.Message}");
        }

        if (proof is null || !string.Equals(proof.SchemaVersion, CsvProofSchemaVersion, StringComparison.Ordinal))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                $"Invalid MPC --fit-proof schema '{proof?.SchemaVersion ?? "null"}' (expected '{CsvProofSchemaVersion}').");
        }

        if (!string.Equals(proof.Command, expectedCommand, StringComparison.Ordinal))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                $"MPC --fit-proof command '{proof.Command}' does not match '{expectedCommand}'.");
        }

        if (string.IsNullOrWhiteSpace(proof.AttestationId) || string.IsNullOrWhiteSpace(proof.CustodianId))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                "MPC --fit-proof lacks custodian attestation_id or custodian_id.");
        }

        if (!IsHex64(proof.ModelSha256Hex) || proof.ModelBytes <= 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                "MPC --fit-proof lacks a verified 64-hex model SHA-256 and positive byte length.");
        }

        if (!string.Equals(proof.Split, "Mpc", StringComparison.Ordinal))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                $"MPC --fit-proof split '{proof.Split}' is forbidden (must be Mpc).");
        }

        if (proof.AllowedRoles is null
            || proof.AllowedRoles.Count != 1
            || !string.Equals(proof.AllowedRoles[0], "MPC_EXPOSED", StringComparison.Ordinal))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                $"MPC --fit-proof allowed_roles must be strictly [MPC_EXPOSED], got [{string.Join(',', proof.AllowedRoles ?? [])}].");
        }

        if (!IsHex64(proof.FamilyManifestSha256Hex))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                "MPC --fit-proof lacks a valid 64-hex family_manifest_sha256_hex.");
        }

        if (cliManifest is not null
            && !string.Equals(proof.FamilyManifestSha256Hex, cliManifest.Sha256Hex, StringComparison.OrdinalIgnoreCase))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                "MPC --fit-proof manifest SHA-256 disagrees with the supplied --family-manifest.");
        }

        if (proof.MpcPartitionSha256Hex is not null || proof.MpcPartitionHalf is not null || proof.MpcPartitionId is not null)
        {
            if (string.IsNullOrWhiteSpace(proof.MpcPartitionId)
                || !IsHex64(proof.MpcPartitionSha256Hex)
                || proof.MpcPartitionHalf is not ("Fit" or "Audit"))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.UnprovedCsvRejected,
                    "MPC --fit-proof has incomplete or invalid disjoint MPC partition metadata.");
            }
        }

        if (cliPartition is not null)
        {
            if (!string.Equals(proof.MpcPartitionSha256Hex, cliPartition.PartitionSha256Hex, StringComparison.OrdinalIgnoreCase))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.UnprovedCsvRejected,
                    "MPC --fit-proof partition digest disagrees with the supplied --mpc-partition.");
            }

            if (cliHalf is not null && !string.Equals(proof.MpcPartitionHalf, cliHalf, StringComparison.OrdinalIgnoreCase))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.UnprovedCsvRejected,
                    $"MPC --fit-proof partition half '{proof.MpcPartitionHalf}' disagrees with --mpc-half '{cliHalf}'.");
            }
        }

        if (!proof.JoinProofVerified
            || proof.TotalIndexMismatches != 0
            || proof.TotalRoleViolations != 0
            || !IsHex64(proof.SelectedIndicesDigestSha256Hex))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                $"MPC --fit-proof failed join attestation (verified={proof.JoinProofVerified}, idxMismatches={proof.TotalIndexMismatches}, roleViolations={proof.TotalRoleViolations}).");
        }

        if (proof.FromDiscs < 12 || proof.ToDiscs < proof.FromDiscs || proof.ToDiscs > 64)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                $"MPC --fit-proof declares invalid disc range {proof.FromDiscs}..{proof.ToDiscs}.");
        }

        // Verify per-disc proofs cover every required D in [FromDiscs, ToDiscs] with zero missing D and 100% index equality.
        if (proof.PerDiscJoinProofs is null || proof.PerDiscJoinProofs.Count != proof.ToDiscs - proof.FromDiscs + 1)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                $"MPC --fit-proof per-disc coverage count {proof.PerDiscJoinProofs?.Count ?? 0} does not cover every required D in {proof.FromDiscs}..{proof.ToDiscs}.");
        }

        var seenDiscs = new HashSet<int>();
        long sumSelected = 0;
        long sumEligible = 0;
        foreach (MpcDiscJoinProof dp in proof.PerDiscJoinProofs)
        {
            if (dp.Discs < proof.FromDiscs || dp.Discs > proof.ToDiscs || !seenDiscs.Add(dp.Discs))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.UnprovedCsvRejected,
                    $"MPC --fit-proof has duplicate or out-of-range disc entry D={dp.Discs}.");
            }

            if (!dp.IndexEqualityVerified
                || dp.ReconciledSelectedCount != dp.SelectedRows
                || dp.SelectedRows <= 0
                || dp.EligibleRows <= 0
                || dp.TotalRows <= 0
                || !IsHex64(dp.BinSha256Hex)
                || !IsHex64(dp.ProvSha256Hex))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.UnprovedCsvRejected,
                    $"MPC --fit-proof disc D={dp.Discs} failed original-index or digest attestation.");
            }

            sumSelected += dp.SelectedRows;
            sumEligible += dp.EligibleRows;
        }

        if (sumSelected != proof.TotalSampledRows || sumEligible != proof.TotalEligibleRows)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                $"MPC --fit-proof totals disagree with per-disc proofs (sampled={proof.TotalSampledRows} vs {sumSelected}, eligible={proof.TotalEligibleRows} vs {sumEligible}).");
        }

        if (proof.TotalSampledRows <= 0
            || proof.TotalWrittenRows < 0
            || proof.TotalActiveFitRows <= 0
            || proof.TotalAllZeroSearchedRows < 0
            || proof.TotalCensoredTimeoutRows < 0
            || proof.TotalNonExactRejectedRows < 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                "MPC --fit-proof contains invalid or non-positive accounting counts.");
        }

        if (proof.TotalNonExactRejectedRows != 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                $"MPC --fit-proof records {proof.TotalNonExactRejectedRows} non-exact solve rejection(s); unproved or non-exact calibration rows are blocked.");
        }

        if (expectedCommand == "mpc" && proof.TotalCensoredTimeoutRows != 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                $"Midgame mpc --fit-proof cannot carry endgame censoring (censored={proof.TotalCensoredTimeoutRows}).");
        }

        if (proof.TotalSampledRows != proof.TotalWrittenRows + proof.TotalCensoredTimeoutRows + proof.TotalNonExactRejectedRows)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                $"MPC --fit-proof fails sample conservation: sampled={proof.TotalSampledRows} != written({proof.TotalWrittenRows}) + censored({proof.TotalCensoredTimeoutRows}) + nonExact({proof.TotalNonExactRejectedRows}).");
        }

        if (proof.TotalWrittenRows != proof.TotalActiveFitRows + proof.TotalAllZeroSearchedRows)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                $"MPC --fit-proof fails row conservation: written={proof.TotalWrittenRows} != activeFit({proof.TotalActiveFitRows}) + allZeroSearched({proof.TotalAllZeroSearchedRows}).");
        }

        // Verify proof payload self-digest before reading CSV.
        string expectedPayloadSha = ComputeProofPayloadSha256(proof);
        if (!IsHex64(proof.ProofPayloadSha256Hex)
            || !string.Equals(proof.ProofPayloadSha256Hex, expectedPayloadSha, StringComparison.OrdinalIgnoreCase))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                "MPC --fit-proof payload digest mismatch (proof file tampered or unsigned).");
        }

        // Parse CSV and reconcile digest, header metadata, total rows, active fit rows, and all-zero searched rows.
        MpcCsvReadResult csv = ReadValuesWithAccounting(csvPath, firstSearched);

        if (!IsHex64(proof.CsvSha256Hex)
            || !string.Equals(csv.CsvSha256Hex, proof.CsvSha256Hex, StringComparison.OrdinalIgnoreCase))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                "MPC CSV SHA-256 does not match --fit-proof csv_sha256_hex (tampered or mismatched CSV).");
        }

        if (csv.TotalDataRows != proof.TotalWrittenRows
            || csv.AllZeroSearchedRows != proof.TotalAllZeroSearchedRows
            || csv.ActiveRows.Count != proof.TotalActiveFitRows)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                $"MPC CSV row accounting disagrees with --fit-proof: csv(total={csv.TotalDataRows}, active={csv.ActiveRows.Count}, allZero={csv.AllZeroSearchedRows}) vs proof(written={proof.TotalWrittenRows}, active={proof.TotalActiveFitRows}, allZero={proof.TotalAllZeroSearchedRows}).");
        }

        foreach ((int discs, _) in csv.ActiveRows)
        {
            if (discs < proof.FromDiscs || discs > proof.ToDiscs)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.UnprovedCsvRejected,
                    $"MPC CSV contains row with D={discs} outside attested range {proof.FromDiscs}..{proof.ToDiscs}.");
            }
        }

        // Cross-check key CSV comment headers against proof fields.
        VerifyCsvHeaderField(csv.HeaderMetadata, "split", "Mpc");
        VerifyCsvHeaderField(csv.HeaderMetadata, "allowed_roles", "MPC_EXPOSED");
        VerifyCsvHeaderField(csv.HeaderMetadata, "manifest_sha256", proof.FamilyManifestSha256Hex, ignoreCase: true);
        VerifyCsvHeaderField(csv.HeaderMetadata, "selected_indices_sha256", proof.SelectedIndicesDigestSha256Hex, ignoreCase: true);
        VerifyCsvHeaderField(csv.HeaderMetadata, "sampled", proof.TotalSampledRows.ToString(CultureInfo.InvariantCulture));
        VerifyCsvHeaderField(csv.HeaderMetadata, "written", proof.TotalWrittenRows.ToString(CultureInfo.InvariantCulture));
        VerifyCsvHeaderField(csv.HeaderMetadata, "active_fit", proof.TotalActiveFitRows.ToString(CultureInfo.InvariantCulture));
        VerifyCsvHeaderField(csv.HeaderMetadata, "all_zero_searched", proof.TotalAllZeroSearchedRows.ToString(CultureInfo.InvariantCulture));
        VerifyCsvHeaderField(csv.HeaderMetadata, "censored", proof.TotalCensoredTimeoutRows.ToString(CultureInfo.InvariantCulture));
        VerifyCsvHeaderField(csv.HeaderMetadata, "non_exact_rejected", proof.TotalNonExactRejectedRows.ToString(CultureInfo.InvariantCulture));
        VerifyCsvHeaderField(csv.HeaderMetadata, "index_equality_proven", "true");

        return new VerifiedMpcFitInput(proof, csv);
    }

    internal static string ComputeProofPayloadSha256(MpcCsvLineageProof proof)
    {
        MpcCsvLineageProof canonical = proof with { ProofPayloadSha256Hex = "" };
        string json = JsonSerializer.Serialize(canonical, JsonOptions);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
    }

    private static void VerifyCsvHeaderField(
        IReadOnlyDictionary<string, string> meta,
        string key,
        string expected,
        bool ignoreCase = false)
    {
        if (!meta.TryGetValue(key, out string? actual)
            || !string.Equals(actual, expected, ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                $"MPC CSV header metadata '{key}'='{actual ?? "<missing>"}' disagrees with attested proof '{expected}'.");
        }
    }

    private static void ParseHeaderKeyValues(string commentBody, Dictionary<string, string> map)
    {
        foreach (string token in commentBody.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = token.IndexOf('=');
            if (eq > 0 && eq < token.Length - 1)
            {
                string key = token[..eq].Trim();
                string val = token[(eq + 1)..].Trim();
                map[key] = val;
            }
        }
    }

    private static FamilyRole ValidatePairedMpcBinRow(
        Sample s,
        ProvenanceRecord pr,
        int expectedDiscs,
        FamilyPartitionManifest manifest,
        bool requirePostPly8Only,
        string fileName,
        long rowIdx,
        out ulong ownLegal)
    {
        if ((s.Own & s.Opponent) != 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                $"Overlapping bitboards in '{fileName}' row {rowIdx}.",
                fileName);
        }

        if (s.Discs != expectedDiscs)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                $"Sample discs={s.Discs} != expected D={expectedDiscs} in '{fileName}' row {rowIdx}.",
                fileName);
        }

        if (requirePostPly8Only && s.Discs < 12)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.PrePly8Rejected,
                $"Pre-ply-8 sample D={s.Discs} rejected in '{fileName}' row {rowIdx}.",
                fileName);
        }

        if (pr.Stage != expectedDiscs)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.EqualLengthSidecarSwap,
                $"Sidecar Stage={pr.Stage} != expected D={expectedDiscs} (equal-length sidecar swap) in '{fileName}' row {rowIdx}.",
                fileName);
        }

        if (pr.Kind != (byte)LabeledKind.GameEnd
            || pr.Source != (byte)LabeledSource.RelabeledEgaroucid
            || pr.ChildSquare != ProvenanceRecord.RootChildSquare)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.EqualLengthSidecarSwap,
                $"Sidecar kind/source/childSquare mismatch for .bin row {rowIdx} in '{fileName}'.",
                fileName);
        }

        if (pr.SplitId != (byte)Split.Mpc)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.WrongRole,
                $"Sidecar SplitId={pr.SplitId} != Split.Mpc in '{fileName}' row {rowIdx}.",
                fileName);
        }

        if (pr.ActualSide > 1)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.WrongSide,
                $"Invalid ActualSide={pr.ActualSide} in '{fileName}' row {rowIdx}.",
                fileName);
        }

        if (s.Score is < -64 or > 64)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidLabel,
                $"Out-of-range GameEnd score {s.Score} in '{fileName}' row {rowIdx}.",
                fileName);
        }

        if (!Enum.IsDefined(pr.Role))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                $"Undefined FamilyRole byte {pr.RoleId} in '{fileName}' row {rowIdx}.",
                fileName);
        }

        if (!manifest.TryGetEntry(pr.FamilyKey, out FamilyManifestEntry? entry))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.RoleManifestMismatch,
                $"FamilyKey at '{fileName}' row {rowIdx} is absent from FamilyPartitionManifest.",
                fileName);
        }

        if (entry.Role != pr.Role)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.RoleManifestMismatch,
                $"Sidecar role {FamilyPartitionManifest.FormatRole(pr.Role)} disagrees with manifest role {FamilyPartitionManifest.FormatRole(entry.Role)} in '{fileName}' row {rowIdx}.",
                fileName);
        }

        if (!FamilyPartitionManifest.IsMpcRole(entry.Role))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.WrongRole,
                $"Non-MPC role {FamilyPartitionManifest.FormatRole(entry.Role)} found inside Split.Mpc shard '{fileName}' row {rowIdx}.",
                fileName);
        }

        ownLegal = Bitboards.LegalMoves(s.Own, s.Opponent);
        ulong oppLegal = Bitboards.LegalMoves(s.Opponent, s.Own);
        if (ownLegal == 0)
        {
            if (oppLegal != 0)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.WrongSide,
                    $"Unplayable side to move in '{fileName}' row {rowIdx} (own has 0 legal moves while opponent has moves).",
                    fileName);
            }

            int exactFinal = LabeledData.FinalScore(s.Own, s.Opponent);
            if (s.Score != exactFinal)
            {
                StreamFaultCode code = (exactFinal != 0 && s.Score == -exactFinal)
                    ? StreamFaultCode.WrongSide
                    : StreamFaultCode.InvalidLabel;
                throw new StreamContractViolationException(
                    code,
                    $"Terminal score {s.Score} disagrees with FinalScore {exactFinal} in '{fileName}' row {rowIdx}.",
                    fileName);
            }
        }

        // Exact D == 12 ply-8 invariant (detects side swaps and same-D equal-length sidecar swaps semantically).
        if (expectedDiscs == 12)
        {
            bool forcedPassAtD12 = (pr.PassFlags & 1) != 0;
            bool passBeforeFam = (pr.PassFlags & 2) != 0;
            if (!forcedPassAtD12 && !passBeforeFam)
            {
                if (pr.ActualSide != 0)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.WrongSide,
                        $"D12 row {rowIdx} with PassFlags=0 must have ActualSide=0 (Black), got {pr.ActualSide} in '{fileName}'.",
                        fileName);
                }

                if (BoardKey.Of(s.Own, s.Opponent) != pr.FamilyKey)
                {
                    StreamFaultCode code = BoardKey.Of(s.Opponent, s.Own) == pr.FamilyKey
                        ? StreamFaultCode.WrongSide
                        : StreamFaultCode.EqualLengthSidecarSwap;
                    throw new StreamContractViolationException(
                        code,
                        $"D12 row {rowIdx} board disagrees with sidecar ply-8 FamilyKey in '{fileName}'.",
                        fileName);
                }
            }
            else if (forcedPassAtD12 && !passBeforeFam)
            {
                if (pr.ActualSide != 1)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.WrongSide,
                        $"D12 forced-pass row {rowIdx} with passBeforeFam=0 must have ActualSide=1 (White), got {pr.ActualSide} in '{fileName}'.",
                        fileName);
                }

                if (BoardKey.Of(s.Opponent, s.Own) != pr.FamilyKey)
                {
                    StreamFaultCode code = BoardKey.Of(s.Own, s.Opponent) == pr.FamilyKey
                        ? StreamFaultCode.WrongSide
                        : StreamFaultCode.EqualLengthSidecarSwap;
                    throw new StreamContractViolationException(
                        code,
                        $"D12 forced-pass row {rowIdx} pre-pass board disagrees with sidecar ply-8 FamilyKey in '{fileName}'.",
                        fileName);
                }
            }
        }

        return entry.Role;
    }

    private static VerifiedMpcSelectionRow ReconcileSelectedRow(
        string fileName,
        long sampleOrigIdx,
        long provOrigIdx,
        long totalRowsInFile,
        Sample s,
        ProvenanceRecord pr,
        int expectedDiscs,
        FamilyPartitionManifest manifest,
        MpcExposedPartition? mpcPartition,
        RestrictedStreamPurpose purpose,
        string? activeHalfLabel,
        bool requirePostPly8Only)
    {
        if (sampleOrigIdx != provOrigIdx || sampleOrigIdx < 0 || sampleOrigIdx >= totalRowsInFile)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                $"Original-index reconciliation failed on '{fileName}': sampleIdx={sampleOrigIdx}, provIdx={provOrigIdx}, totalRows={totalRowsInFile}.",
                fileName);
        }

        FamilyRole verifiedRole = ValidatePairedMpcBinRow(
            s,
            pr,
            expectedDiscs,
            manifest,
            requirePostPly8Only,
            fileName,
            sampleOrigIdx,
            out ulong ownLegal);

        if (verifiedRole != FamilyRole.MpcExposed)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ProtectedRoleRequested,
                $"Selected row {sampleOrigIdx} in '{fileName}' resolved to forbidden role {FamilyPartitionManifest.FormatRole(verifiedRole)} (expected MPC_EXPOSED).",
                fileName);
        }

        if (BitOperations.PopCount(ownLegal) < 2)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                $"Selected row {sampleOrigIdx} in '{fileName}' has fewer than 2 legal moves.",
                fileName);
        }

        mpcPartition?.VerifyFamilyBelongsToHalf(purpose, pr.FamilyKey, fileName);

        return new VerifiedMpcSelectionRow(
            FileName: fileName,
            SampleOriginalIndex: sampleOrigIdx,
            ProvOriginalIndex: provOrigIdx,
            Sample: s,
            Prov: pr,
            FamilyKey: pr.FamilyKey,
            ActualSide: pr.ActualSide,
            Discs: expectedDiscs,
            Split: Split.Mpc,
            Role: verifiedRole,
            MpcPartitionHalf: activeHalfLabel);
    }

    private static void AppendSelectedRowToDigest(IncrementalHash hash, VerifiedMpcSelectionRow row)
    {
        hash.AppendData(Encoding.UTF8.GetBytes(row.FileName));
        hash.AppendData([(byte)'\0']);
        Span<byte> buf = stackalloc byte[56];
        BinaryPrimitives.WriteInt64LittleEndian(buf[0..], row.SampleOriginalIndex);
        BinaryPrimitives.WriteInt64LittleEndian(buf[8..], row.ProvOriginalIndex);
        BinaryPrimitives.WriteUInt64LittleEndian(buf[16..], row.Sample.Own);
        BinaryPrimitives.WriteUInt64LittleEndian(buf[24..], row.Sample.Opponent);
        BinaryPrimitives.WriteUInt64LittleEndian(buf[32..], row.FamilyKey.MinOwn);
        BinaryPrimitives.WriteUInt64LittleEndian(buf[40..], row.FamilyKey.MinOpp);
        buf[48] = (byte)row.Sample.Score;
        buf[49] = row.ActualSide;
        buf[50] = (byte)row.Discs;
        buf[51] = (byte)row.Split;
        buf[52] = (byte)row.Role;
        buf[53] = row.MpcPartitionHalf switch { "Fit" => 1, "Audit" => 2, _ => 0 };
        buf[54] = 0;
        buf[55] = 0;
        hash.AppendData(buf);
    }

    private static void ReadExactBytes(Stream stream, Span<byte> destination, string relativeFile)
    {
        int offset = 0;
        while (offset < destination.Length)
        {
            int read = stream.Read(destination[offset..]);
            if (read == 0)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.TruncatedTail,
                    $"Unexpected EOF while reading '{relativeFile}' (read {offset} of {destination.Length} bytes).",
                    relativeFile);
            }

            offset += read;
        }
    }
}
