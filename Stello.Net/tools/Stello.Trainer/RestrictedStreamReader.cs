using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Stello.Engine;

namespace Stello.Trainer;

internal readonly record struct AcceptedBinRow(
    int ShardIndex,
    long OriginalRowIndex,
    Sample Sample,
    ProvenanceRecord Prov);

internal readonly record struct AcceptedLabRow(
    int ShardIndex,
    long OriginalRowIndex,
    LabeledSample Sample,
    ProvenanceRecord Prov);

internal readonly record struct AcceptedSibGroup(
    int ShardIndex,
    long OriginalGroupIndex,
    SiblingGroup Group,
    ProvenanceRecord[] Provs,
    ulong ParentOwn,
    ulong ParentOpp);

internal sealed record CellAccounting(
    string Prefix,
    int Discs,
    FamilyRole Role,
    ShardFormat Format,
    long Expected,
    long Found,
    long Checked,
    long Accepted,
    long Excluded,
    long Quarantined);

internal sealed record RestrictedStreamReadResult(
    string AttestationId,
    string CustodianId,
    RestrictedStreamPurpose Purpose,
    FamilyRole AllowedRole,
    string ManifestSha256Hex,
    string ExclusionDigestSha256Hex,
    string PreShuffleViewSha256Hex,
    int ShardsExpected,
    int ShardsFound,
    int ShardsChecked,
    long TotalRowsChecked,
    long TotalRowsAccepted,
    long TotalRowsExcluded,
    long TotalRowsQuarantined,
    long TotalSibGroupsChecked,
    long TotalSibGroupsAccepted,
    long TotalSibGroupsExcluded,
    long TotalSibGroupsQuarantined,
    long UniqueExactBoardsVerified,
    IReadOnlyList<CellAccounting> Cells,
    IReadOnlyList<AcceptedBinRow> BinRows,
    IReadOnlyList<AcceptedLabRow> LabRows,
    IReadOnlyList<AcceptedSibGroup> SibGroups,
    IReadOnlyDictionary<string, long> DropReasonCounts);

internal readonly record struct SiblingValidationResult(
    bool IsValid,
    StreamFaultCode? FaultCode,
    ulong ParentOwn,
    ulong ParentOpp,
    int ValidCandidateCount,
    string? Error,
    ulong[]? CandidateParentOwns = null,
    ulong[]? CandidateParentOpps = null);

/// <summary>
/// Custodian-attested, strictly single-purpose, fail-closed stream reader for CTL-04.
/// Enforces flat shard inventory (expected = found = checked), exact EOF framing (including 1–3 trailing .sib bytes),
/// paired data/sidecar SHA-256 and semantic alignment, strict single-role separation, mandatory non-removable
/// <see cref="IBlindExclusionService"/>, exact sibling parent/mask/orientation reconstruction, strict label validation,
/// global exact-score conflict detection across the union (including D4 rotations and pass continuations), and
/// per-cell positive accepted denominators.
/// </summary>
internal static class RestrictedStreamReader
{
    public static RestrictedStreamReadResult Read(
        string rootDirectory,
        RestrictedStreamAttestation? attestation,
        FamilyPartitionManifest? manifest,
        IBlindExclusionService? exclusionService,
        MpcExposedPartition? mpcPartition = null,
        Dictionary<BoardKey, short>? sharedExactUnionByBoard = null)
    {
        // 1. Fail-closed attestation, policy, manifest, partition, and mandatory exclusion preconditions.
        if (string.IsNullOrWhiteSpace(rootDirectory))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.MixedOrImplicitReaderRejected,
                "Implicit or empty stream root directory is forbidden.");
        }

        if (!Directory.Exists(rootDirectory))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.MissingShard,
                "Attested stream root directory does not exist.");
        }

        if (attestation is null)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.MixedOrImplicitReaderRejected,
                "Unattested stream read is forbidden; supply a custodian RestrictedStreamAttestation.");
        }

        if (attestation.DisableExclusionsRequested)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ExclusionsDisabledOrMissing,
                "Disabling or removing exclusions in a restricted stream attestation is forbidden.");
        }

        if (attestation.AllowExtraFilesRequested)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ExtraShard,
                "Allowing unlisted/extra files in a restricted stream attestation is forbidden.");
        }

        if (string.IsNullOrWhiteSpace(attestation.AttestationId) || string.IsNullOrWhiteSpace(attestation.CustodianId))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                "RestrictedStreamAttestation requires non-empty AttestationId and CustodianId.");
        }

        FamilyRole allowedRole = RestrictedReaderPolicy.AllowedRoleFor(attestation.Purpose);
        Split expectedSplit = RestrictedReaderPolicy.ExpectedSplitFor(attestation.Purpose);
        RestrictedReaderPolicy.ValidateRoleRequest(attestation.Purpose, [allowedRole]);

        if (manifest is null)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.MixedOrImplicitReaderRejected,
                "FamilyPartitionManifest is required for every restricted stream read.");
        }

        if (string.IsNullOrWhiteSpace(attestation.ManifestSha256Hex)
            || !string.Equals(manifest.Sha256Hex, attestation.ManifestSha256Hex, StringComparison.OrdinalIgnoreCase))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ManifestDigestMismatch,
                "Loaded FamilyPartitionManifest SHA-256 does not match the custodian attestation.");
        }

        if (exclusionService is null)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ExclusionsDisabledOrMissing,
                "IBlindExclusionService is mandatory and cannot be null or removed.");
        }

        exclusionService.ValidateForPurpose(
            attestation.Purpose,
            attestation.ExclusionDigestSha256Hex,
            manifest.Sha256Hex);

        if (RestrictedReaderPolicy.IsMpcPurpose(attestation.Purpose))
        {
            if (mpcPartition is null || string.IsNullOrWhiteSpace(attestation.MpcPartitionSha256Hex))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.DisjointPartitionViolation,
                    $"{attestation.Purpose} requires a verified disjoint MpcExposedPartition and attested partition digest.");
            }

            if (!string.Equals(mpcPartition.ManifestSha256Hex, manifest.Sha256Hex, StringComparison.OrdinalIgnoreCase))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.ManifestDigestMismatch,
                    "MpcExposedPartition manifest SHA-256 does not match the loaded manifest.");
            }

            if (!string.Equals(mpcPartition.PartitionSha256Hex, attestation.MpcPartitionSha256Hex, StringComparison.OrdinalIgnoreCase))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.DisjointPartitionViolation,
                    "MpcExposedPartition digest does not match the custodian attestation.");
            }
        }
        else if (mpcPartition is not null || !string.IsNullOrWhiteSpace(attestation.MpcPartitionSha256Hex))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.DisjointPartitionViolation,
                $"MpcExposedPartition is forbidden for non-MPC purpose {attestation.Purpose}.");
        }

        if (attestation.ExpectedShards is null || attestation.ExpectedShards.Count == 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.EmptyRequiredCell,
                "Attestation has 0 expected shards.");
        }

        if (attestation.RequiredCells is null || attestation.RequiredCells.Count == 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.EmptyRequiredCell,
                "Attestation has 0 required cells.");
        }

        foreach (RequiredCellSpec cell in attestation.RequiredCells)
        {
            RestrictedReaderPolicy.ValidateRoleRequest(attestation.Purpose, [cell.Role]);
            if (cell.MinAcceptedCount < 1)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.EmptyRequiredCell,
                    $"Required cell ({cell.Prefix}, D{cell.Discs:00}, {cell.Format}) must require MinAcceptedCount >= 1.");
            }

            if (attestation.RequirePostPly8Only && cell.Discs < 12)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.PrePly8Rejected,
                    $"Required cell ({cell.Prefix}, D{cell.Discs:00}) violates post-ply-8 requirement (D >= 12).");
            }
        }

        var expectedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var provHashToShard = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < attestation.ExpectedShards.Count; i++)
        {
            ExpectedShardSpec spec = attestation.ExpectedShards[i];
            if (string.IsNullOrWhiteSpace(spec.RelativePath)
                || spec.RelativePath.Contains('/')
                || spec.RelativePath.Contains('\\')
                || spec.RelativePath.Contains("..", StringComparison.Ordinal))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.AttestationInvalid,
                    $"Expected shard entry #{i} must be a flat file name with no directory traversal.",
                    spec.RelativePath);
            }

            string expectedExt = spec.Format switch
            {
                ShardFormat.Bin => ".bin",
                ShardFormat.Lab => ".lab",
                ShardFormat.Sib => ".sib",
                _ => throw new StreamContractViolationException(StreamFaultCode.AttestationInvalid, "Unknown ShardFormat."),
            };
            if (!spec.RelativePath.EndsWith(expectedExt, StringComparison.OrdinalIgnoreCase))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.AttestationInvalid,
                    $"Shard '{spec.RelativePath}' extension does not match format {spec.Format}.",
                    spec.RelativePath);
            }

            if (spec.ExpectedSplit != expectedSplit)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.WrongRole,
                    $"Shard '{spec.RelativePath}' declares Split.{spec.ExpectedSplit}, incompatible with purpose {attestation.Purpose} (expected Split.{expectedSplit}).",
                    spec.RelativePath);
            }

            if (attestation.RequirePostPly8Only && spec.Discs < 12)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.PrePly8Rejected,
                    $"Shard '{spec.RelativePath}' has D={spec.Discs} < 12 (pre-ply-8 rejected).",
                    spec.RelativePath);
            }

            if (spec.ExpectedRecords <= 0 || (spec.Format == ShardFormat.Sib && spec.ExpectedGroups <= 0))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.EmptyRequiredCell,
                    $"Shard '{spec.RelativePath}' declares non-positive expected volume (records={spec.ExpectedRecords}, groups={spec.ExpectedGroups}).",
                    spec.RelativePath);
            }

            if (!expectedFiles.Add(spec.RelativePath))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.AttestationInvalid,
                    $"Duplicate expected shard '{spec.RelativePath}' in attestation.",
                    spec.RelativePath);
            }

            expectedFiles.Add(spec.RelativePath + ".prov");
            if (!string.IsNullOrWhiteSpace(spec.ProvSha256Hex))
            {
                provHashToShard.TryAdd(spec.ProvSha256Hex.ToUpperInvariant(), spec.RelativePath);
            }
        }

        // 2. Flat directory audit: zero subdirs, zero missing shards/sidecars, zero extra/orphan/tmp files.
        string[] subdirs = Directory.GetDirectories(rootDirectory, "*", SearchOption.AllDirectories);
        if (subdirs.Length > 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ExtraShard,
                $"Flat corpus directory contains {subdirs.Length} unexpected subdirectory(ies).");
        }

        string[] actualFiles = Directory.GetFiles(rootDirectory, "*", SearchOption.TopDirectoryOnly);
        var actualNameSet = new HashSet<string>(actualFiles.Select(Path.GetFileName)!, StringComparer.OrdinalIgnoreCase);

        foreach (ExpectedShardSpec spec in attestation.ExpectedShards)
        {
            if (!actualNameSet.Contains(spec.RelativePath))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.MissingShard,
                    $"Missing expected shard '{spec.RelativePath}'.",
                    spec.RelativePath);
            }

            string provName = spec.RelativePath + ".prov";
            if (!actualNameSet.Contains(provName))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.MissingShard,
                    $"Missing expected provenance sidecar '{provName}'.",
                    provName);
            }
        }

        foreach (string diskFile in actualFiles.OrderBy(f => f, StringComparer.Ordinal))
        {
            string name = Path.GetFileName(diskFile);
            if (!expectedFiles.Contains(name))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.ExtraShard,
                    $"Unexpected extra or orphan file '{name}' not in custodian attestation.",
                    name);
            }
        }

        // 3. Per-shard EOF framing, digest verification, semantic lineage/side/role/label validation,
        //    blind exclusions, and union exact-score conflict detection.
        var cellTrackers = new Dictionary<(string Prefix, int Discs, ShardFormat Format), CellMutable>();
        var binRows = new List<AcceptedBinRow>();
        var labRows = new List<AcceptedLabRow>();
        var sibGroups = new List<AcceptedSibGroup>();
        var exactUnionByBoard = sharedExactUnionByBoard ?? new Dictionary<BoardKey, short>();
        var dropReasons = new Dictionary<string, long>(StringComparer.Ordinal);

        long totalRowsChecked = 0, totalRowsAccepted = 0, totalRowsExcluded = 0, totalRowsQuarantined = 0;
        long totalSibGroupsChecked = 0, totalSibGroupsAccepted = 0, totalSibGroupsExcluded = 0, totalSibGroupsQuarantined = 0;

        static void IncDrop(Dictionary<string, long> map, string key, long delta = 1) =>
            map[key] = map.GetValueOrDefault(key) + delta;

        for (int shardIdx = 0; shardIdx < attestation.ExpectedShards.Count; shardIdx++)
        {
            ExpectedShardSpec spec = attestation.ExpectedShards[shardIdx];
            string dataPath = Path.Combine(rootDirectory, spec.RelativePath);
            string provPath = dataPath + ".prov";

            var cellKey = (spec.Prefix, spec.Discs, spec.Format);
            if (!cellTrackers.TryGetValue(cellKey, out CellMutable? cell))
            {
                cell = new CellMutable(spec.Prefix, spec.Discs, allowedRole, spec.Format);
                cellTrackers[cellKey] = cell;
            }

            long expectedCellUnits = spec.Format == ShardFormat.Sib ? spec.ExpectedGroups : spec.ExpectedRecords;
            cell.Expected += expectedCellUnits;

            byte[] dataBytes = File.ReadAllBytes(dataPath);
            byte[] provBytes = File.ReadAllBytes(provPath);
            if (dataBytes.Length == 0 || provBytes.Length == 0)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.EmptyRequiredCell,
                    $"Shard '{spec.RelativePath}' or its sidecar is empty (data={dataBytes.Length} B, prov={provBytes.Length} B).",
                    spec.RelativePath);
            }

            ProvenanceRecord[] provs = ReadProvStrict(provBytes, spec.RelativePath + ".prov");

            switch (spec.Format)
            {
                case ShardFormat.Bin:
                {
                    Sample[] samples = ReadBinStrict(dataBytes, spec.RelativePath);
                    CheckCountsAndDigests(spec, samples.Length, 0, provs.Length, dataBytes, provBytes, provHashToShard);
                    cell.Found += samples.Length;

                    for (int rowIdx = 0; rowIdx < samples.Length; rowIdx++)
                    {
                        Sample s = samples[rowIdx];
                        ProvenanceRecord pr = provs[rowIdx];
                        totalRowsChecked++;
                        cell.Checked++;

                        ValidateBinRow(
                            s,
                            pr,
                            spec.Discs,
                            expectedSplit,
                            allowedRole,
                            attestation.Purpose,
                            manifest,
                            mpcPartition,
                            attestation.RequirePostPly8Only,
                            spec.RelativePath,
                            rowIdx);

                        if (exclusionService.IsFamilyExcluded(pr.FamilyKey, out ExclusionReason famReason))
                        {
                            throw new StreamContractViolationException(
                                StreamFaultCode.WrongRole,
                                $"Family excluded ({famReason}) in '{spec.RelativePath}' row {rowIdx}.",
                                spec.RelativePath);
                        }

                        if (exclusionService.IsBoardExcluded(spec.Discs, s.Own, s.Opponent, out ExclusionReason boardReason))
                        {
                            totalRowsExcluded++;
                            cell.Excluded++;
                            IncDrop(dropReasons, boardReason.ToString());
                            continue;
                        }

                        totalRowsAccepted++;
                        cell.Accepted++;
                        binRows.Add(new AcceptedBinRow(shardIdx, rowIdx, s, pr));
                    }

                    break;
                }

                case ShardFormat.Lab:
                {
                    LabeledSample[] samples = ReadLabStrict(dataBytes, spec.RelativePath);
                    CheckCountsAndDigests(spec, samples.Length, 0, provs.Length, dataBytes, provBytes, provHashToShard);
                    cell.Found += samples.Length;

                    for (int rowIdx = 0; rowIdx < samples.Length; rowIdx++)
                    {
                        LabeledSample s = samples[rowIdx];
                        ProvenanceRecord pr = provs[rowIdx];
                        totalRowsChecked++;
                        cell.Checked++;

                        LabelValidationOutcome outcome = ValidateLabRow(
                            s,
                            pr,
                            spec.Discs,
                            expectedSplit,
                            allowedRole,
                            attestation.Purpose,
                            manifest,
                            mpcPartition,
                            attestation.RequirePostPly8Only,
                            attestation.SentinelExactMode,
                            spec.RelativePath,
                            rowIdx);

                        if (outcome == LabelValidationOutcome.QuarantinedSentinelExact)
                        {
                            totalRowsQuarantined++;
                            cell.Quarantined++;
                            IncDrop(dropReasons, "MidgameSentinelExactQuarantined");
                            continue;
                        }

                        if (exclusionService.IsFamilyExcluded(pr.FamilyKey, out ExclusionReason famReason))
                        {
                            throw new StreamContractViolationException(
                                StreamFaultCode.WrongRole,
                                $"Family excluded ({famReason}) in '{spec.RelativePath}' row {rowIdx}.",
                                spec.RelativePath);
                        }

                        if (exclusionService.IsBoardExcluded(spec.Discs, s.Own, s.Opponent, out ExclusionReason boardReason))
                        {
                            totalRowsExcluded++;
                            cell.Excluded++;
                            IncDrop(dropReasons, boardReason.ToString());
                            continue;
                        }

                        if (s.Kind == LabeledKind.ExactEndgame)
                        {
                            ValidateExactUnionConsistency(s.Own, s.Opponent, s.ScoreCenti, spec.Discs, exactUnionByBoard, spec.RelativePath);
                        }

                        totalRowsAccepted++;
                        cell.Accepted++;
                        labRows.Add(new AcceptedLabRow(shardIdx, rowIdx, s, pr));
                    }

                    break;
                }

                case ShardFormat.Sib:
                {
                    (List<SiblingGroup> groups, long totalChildren) = ReadSibStrictBytes(dataBytes, spec.RelativePath);
                    CheckCountsAndDigests(spec, totalChildren, groups.Count, provs.Length, dataBytes, provBytes, provHashToShard);
                    cell.Found += groups.Count;

                    int pOff = 0;
                    for (int gIdx = 0; gIdx < groups.Count; gIdx++)
                    {
                        SiblingGroup grp = groups[gIdx];
                        ProvenanceRecord[] gProv = provs.AsSpan(pOff, grp.Children.Length).ToArray();
                        pOff += grp.Children.Length;

                        totalSibGroupsChecked++;
                        totalRowsChecked += grp.Children.Length;
                        cell.Checked++;

                        SiblingValidationResult sibRes = ValidateSiblingGroupStrict(
                            grp,
                            gProv,
                            spec.Discs,
                            expectedSplit,
                            allowedRole,
                            attestation.Purpose,
                            manifest,
                            mpcPartition,
                            attestation.RequirePostPly8Only,
                            spec.RelativePath);

                        if (!sibRes.IsValid)
                        {
                            if (sibRes.FaultCode == StreamFaultCode.AmbiguousParent
                                && attestation.AmbiguousParentMode == AmbiguousParentPolicy.QuarantineWholeGroup)
                            {
                                totalSibGroupsQuarantined++;
                                totalRowsQuarantined += grp.Children.Length;
                                cell.Quarantined++;
                                IncDrop(dropReasons, "AmbiguousParentQuarantined");
                                continue;
                            }

                            throw new StreamContractViolationException(
                                sibRes.FaultCode ?? StreamFaultCode.InvalidSiblingGroup,
                                sibRes.Error ?? $"Invalid sibling group #{gIdx} in '{spec.RelativePath}'.",
                                spec.RelativePath);
                        }

                        bool groupQuarantined = false;
                        for (int ci = 0; ci < grp.Children.Length; ci++)
                        {
                            LabelValidationOutcome childOutcome = ValidateLabeledRecordSemantics(
                                grp.Children[ci],
                                gProv[ci],
                                spec.Discs,
                                isSiblingChild: true,
                                attestation.SentinelExactMode,
                                spec.RelativePath,
                                ci);
                            if (childOutcome == LabelValidationOutcome.QuarantinedSentinelExact)
                            {
                                groupQuarantined = true;
                            }
                        }

                        if (groupQuarantined)
                        {
                            totalSibGroupsQuarantined++;
                            totalRowsQuarantined += grp.Children.Length;
                            cell.Quarantined++;
                            IncDrop(dropReasons, "MidgameSentinelExactGroupQuarantined");
                            continue;
                        }

                        if (exclusionService.IsFamilyExcluded(gProv[0].FamilyKey, out ExclusionReason famReason))
                        {
                            throw new StreamContractViolationException(
                                StreamFaultCode.WrongRole,
                                $"Sibling group #{gIdx} family excluded ({famReason}) in '{spec.RelativePath}'.",
                                spec.RelativePath);
                        }

                        if (exclusionService.IsSiblingGroupExcluded(spec.Discs, sibRes.ParentOwn, sibRes.ParentOpp, grp.Children, out ExclusionReason grpReason))
                        {
                            totalSibGroupsExcluded++;
                            totalRowsExcluded += grp.Children.Length;
                            cell.Excluded++;
                            IncDrop(dropReasons, grpReason.ToString());
                            continue;
                        }

                        for (int ci = 0; ci < grp.Children.Length; ci++)
                        {
                            LabeledSample c = grp.Children[ci];
                            if (c.Kind == LabeledKind.ExactEndgame)
                            {
                                ValidateExactUnionConsistency(c.Own, c.Opponent, c.ScoreCenti, spec.Discs, exactUnionByBoard, spec.RelativePath);
                            }
                        }

                        totalSibGroupsAccepted++;
                        totalRowsAccepted += grp.Children.Length;
                        cell.Accepted++;
                        sibGroups.Add(new AcceptedSibGroup(shardIdx, gIdx, grp, gProv, sibRes.ParentOwn, sibRes.ParentOpp));
                    }

                    break;
                }
            }
        }

        // 4. Reconcile exact accounting invariants and verify every required cell is strictly non-empty.
        if (totalRowsChecked != totalRowsAccepted + totalRowsExcluded + totalRowsQuarantined
            || totalSibGroupsChecked != totalSibGroupsAccepted + totalSibGroupsExcluded + totalSibGroupsQuarantined)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnaccountedRows,
                "Row or sibling group accounting reconciliation failed.");
        }

        var cellResults = new List<CellAccounting>(cellTrackers.Count);
        foreach (CellMutable c in cellTrackers.Values.OrderBy(x => x.Prefix, StringComparer.Ordinal).ThenBy(x => x.Discs).ThenBy(x => x.Format))
        {
            if (c.Expected != c.Found || c.Found != c.Checked || c.Checked != c.Accepted + c.Excluded + c.Quarantined)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.UnaccountedRows,
                    $"Cell ({c.Prefix}, D{c.Discs:00}, {c.Format}) accounting mismatch: expected={c.Expected}, found={c.Found}, checked={c.Checked}, acc+excl+quar={c.Accepted + c.Excluded + c.Quarantined}.");
            }

            cellResults.Add(new CellAccounting(c.Prefix, c.Discs, c.Role, c.Format, c.Expected, c.Found, c.Checked, c.Accepted, c.Excluded, c.Quarantined));
        }

        foreach (RequiredCellSpec req in attestation.RequiredCells)
        {
            var key = (req.Prefix, req.Discs, req.Format);
            if (!cellTrackers.TryGetValue(key, out CellMutable? got) || got.Checked <= 0 || got.Accepted < req.MinAcceptedCount)
            {
                long checkedVal = got?.Checked ?? 0;
                long acceptedVal = got?.Accepted ?? 0;
                throw new StreamContractViolationException(
                    StreamFaultCode.EmptyRequiredCell,
                    $"Required cell ({req.Prefix}, D{req.Discs:00}, {FamilyPartitionManifest.FormatRole(req.Role)}, {req.Format}) is empty or underfilled: checked={checkedVal}, accepted={acceptedVal}, required>={req.MinAcceptedCount}.");
            }
        }

        string preShuffleDigest = ComputePreShuffleViewDigest(attestation, binRows, labRows, sibGroups);

        return new RestrictedStreamReadResult(
            AttestationId: attestation.AttestationId,
            CustodianId: attestation.CustodianId,
            Purpose: attestation.Purpose,
            AllowedRole: allowedRole,
            ManifestSha256Hex: manifest.Sha256Hex.ToUpperInvariant(),
            ExclusionDigestSha256Hex: exclusionService.Attestation.ExclusionDigestSha256Hex.ToUpperInvariant(),
            PreShuffleViewSha256Hex: preShuffleDigest,
            ShardsExpected: attestation.ExpectedShards.Count,
            ShardsFound: attestation.ExpectedShards.Count,
            ShardsChecked: attestation.ExpectedShards.Count,
            TotalRowsChecked: totalRowsChecked,
            TotalRowsAccepted: totalRowsAccepted,
            TotalRowsExcluded: totalRowsExcluded,
            TotalRowsQuarantined: totalRowsQuarantined,
            TotalSibGroupsChecked: totalSibGroupsChecked,
            TotalSibGroupsAccepted: totalSibGroupsAccepted,
            TotalSibGroupsExcluded: totalSibGroupsExcluded,
            TotalSibGroupsQuarantined: totalSibGroupsQuarantined,
            UniqueExactBoardsVerified: exactUnionByBoard.Count,
            Cells: cellResults,
            BinRows: binRows,
            LabRows: labRows,
            SibGroups: sibGroups,
            DropReasonCounts: dropReasons);
    }

    /// <summary>
    /// Validates a single data+sidecar shard pair purely semantically (without relying on attested file SHA-256),
    /// proving that equal-length sidecar swaps, wrong sides, wrong roles, child transpositions, incomplete legal
    /// move sets, partial tails, and conflicting exacts fail closed even before/without file hashing.
    /// </summary>
    public static void ValidateShardPairSemantics(
        string dataPath,
        string provPath,
        ShardFormat format,
        RestrictedStreamPurpose purpose,
        int expectedDiscs,
        FamilyPartitionManifest manifest,
        IBlindExclusionService exclusionService,
        MpcExposedPartition? mpcPartition = null,
        bool requirePostPly8Only = true,
        SentinelExactPolicy sentinelPolicy = SentinelExactPolicy.FailClosed,
        AmbiguousParentPolicy ambiguousPolicy = AmbiguousParentPolicy.FailClosed)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        if (exclusionService is null || !exclusionService.IsActive)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ExclusionsDisabledOrMissing,
                "Active IBlindExclusionService is required.");
        }

        string relName = Path.GetFileName(dataPath);
        if (!File.Exists(dataPath) || !File.Exists(provPath))
        {
            throw new StreamContractViolationException(StreamFaultCode.MissingShard, $"Missing data or sidecar file '{relName}'.", relName);
        }

        byte[] dataBytes = File.ReadAllBytes(dataPath);
        byte[] provBytes = File.ReadAllBytes(provPath);
        if (dataBytes.Length == 0 || provBytes.Length == 0)
        {
            throw new StreamContractViolationException(StreamFaultCode.EmptyRequiredCell, $"Empty shard or sidecar '{relName}'.", relName);
        }

        ProvenanceRecord[] provs = ReadProvStrict(provBytes, relName + ".prov");
        FamilyRole allowedRole = RestrictedReaderPolicy.AllowedRoleFor(purpose);
        Split expectedSplit = RestrictedReaderPolicy.ExpectedSplitFor(purpose);
        var exactUnion = new Dictionary<BoardKey, short>();

        switch (format)
        {
            case ShardFormat.Bin:
            {
                Sample[] samples = ReadBinStrict(dataBytes, relName);
                if (samples.Length != provs.Length)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.SidecarCountMismatch,
                        $"Sidecar count mismatch for '{relName}': data={samples.Length}, prov={provs.Length}.",
                        relName);
                }

                for (int i = 0; i < samples.Length; i++)
                {
                    ValidateBinRow(samples[i], provs[i], expectedDiscs, expectedSplit, allowedRole, purpose, manifest, mpcPartition, requirePostPly8Only, relName, i);
                }

                break;
            }

            case ShardFormat.Lab:
            {
                LabeledSample[] samples = ReadLabStrict(dataBytes, relName);
                if (samples.Length != provs.Length)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.SidecarCountMismatch,
                        $"Sidecar count mismatch for '{relName}': data={samples.Length}, prov={provs.Length}.",
                        relName);
                }

                for (int i = 0; i < samples.Length; i++)
                {
                    LabelValidationOutcome outcome = ValidateLabRow(samples[i], provs[i], expectedDiscs, expectedSplit, allowedRole, purpose, manifest, mpcPartition, requirePostPly8Only, sentinelPolicy, relName, i);
                    if (outcome == LabelValidationOutcome.Accepted && samples[i].Kind == LabeledKind.ExactEndgame)
                    {
                        ValidateExactUnionConsistency(samples[i].Own, samples[i].Opponent, samples[i].ScoreCenti, expectedDiscs, exactUnion, relName);
                    }
                }

                break;
            }

            case ShardFormat.Sib:
            {
                (List<SiblingGroup> groups, long totalChildren) = ReadSibStrictBytes(dataBytes, relName);
                if (totalChildren != provs.Length)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.SidecarCountMismatch,
                        $"Sidecar count mismatch for '{relName}': children={totalChildren}, prov={provs.Length}.",
                        relName);
                }

                int pOff = 0;
                foreach (SiblingGroup grp in groups)
                {
                    ReadOnlySpan<ProvenanceRecord> gProv = provs.AsSpan(pOff, grp.Children.Length);
                    pOff += grp.Children.Length;

                    SiblingValidationResult res = ValidateSiblingGroupStrict(grp, gProv, expectedDiscs, expectedSplit, allowedRole, purpose, manifest, mpcPartition, requirePostPly8Only, relName);
                    if (!res.IsValid)
                    {
                        if (res.FaultCode == StreamFaultCode.AmbiguousParent && ambiguousPolicy == AmbiguousParentPolicy.QuarantineWholeGroup)
                        {
                            continue;
                        }

                        throw new StreamContractViolationException(res.FaultCode ?? StreamFaultCode.InvalidSiblingGroup, res.Error ?? "Invalid sibling group.", relName);
                    }

                    bool quarantined = false;
                    for (int ci = 0; ci < grp.Children.Length; ci++)
                    {
                        if (ValidateLabeledRecordSemantics(grp.Children[ci], gProv[ci], expectedDiscs, isSiblingChild: true, sentinelPolicy, relName, ci) == LabelValidationOutcome.QuarantinedSentinelExact)
                        {
                            quarantined = true;
                        }
                    }

                    if (!quarantined)
                    {
                        for (int ci = 0; ci < grp.Children.Length; ci++)
                        {
                            if (grp.Children[ci].Kind == LabeledKind.ExactEndgame)
                            {
                                ValidateExactUnionConsistency(grp.Children[ci].Own, grp.Children[ci].Opponent, grp.Children[ci].ScoreCenti, expectedDiscs, exactUnion, relName);
                            }
                        }
                    }
                }

                break;
            }
        }
    }

    internal static SiblingValidationResult ValidateSiblingGroupStrict(
        SiblingGroup group,
        ReadOnlySpan<ProvenanceRecord> provs,
        int expectedDiscs,
        Split expectedSplit,
        FamilyRole allowedRole,
        RestrictedStreamPurpose purpose,
        FamilyPartitionManifest manifest,
        MpcExposedPartition? mpcPartition,
        bool requirePostPly8Only,
        string relativeFile)
    {
        int n = group.Children.Length;
        if (n < 2)
        {
            return new SiblingValidationResult(false, StreamFaultCode.IncompleteLegalMoveSet, 0, 0, 0,
                $"Sibling group in '{relativeFile}' has fewer than 2 children ({n}).");
        }

        if (provs.Length != n)
        {
            return new SiblingValidationResult(false, StreamFaultCode.SidecarCountMismatch, 0, 0, 0,
                $"Sibling provenance slice length {provs.Length} != child count {n} in '{relativeFile}'.");
        }

        if (group.ChildDiscs != expectedDiscs)
        {
            return new SiblingValidationResult(false, StreamFaultCode.InvalidSiblingGroup, 0, 0, 0,
                $"Sibling group header ChildDiscs={group.ChildDiscs} != expected D={expectedDiscs} in '{relativeFile}'.");
        }

        if (requirePostPly8Only && expectedDiscs < 12)
        {
            return new SiblingValidationResult(false, StreamFaultCode.PrePly8Rejected, 0, 0, 0,
                $"Pre-ply-8 sibling group D={expectedDiscs} rejected in '{relativeFile}'.");
        }

        BoardKey firstFam = provs[0].FamilyKey;
        ulong firstGameId = provs[0].GameId;
        uint firstRootId = provs[0].RootId;
        byte firstSide = provs[0].ActualSide;

        // First validate per-child provenance, side, role, metadata alignment, and square uniqueness.
        ulong childSqMask = 0;
        var childParentOccs = new ulong[n];
        int wrongSideSwapCount = 0;
        int missingSquareCount = 0;

        for (int i = 0; i < n; i++)
        {
            LabeledSample c = group.Children[i];
            ProvenanceRecord pr = provs[i];

            if ((c.Own & c.Opponent) != 0)
            {
                return new SiblingValidationResult(false, StreamFaultCode.InvalidSiblingGroup, 0, 0, 0,
                    $"Sibling child {i} has overlapping bitboards in '{relativeFile}'.");
            }

            if (c.Discs != expectedDiscs)
            {
                return new SiblingValidationResult(false, StreamFaultCode.InvalidSiblingGroup, 0, 0, 0,
                    $"Sibling child {i} discs={c.Discs} != expected D={expectedDiscs} in '{relativeFile}'.");
            }

            if (pr.Stage != expectedDiscs)
            {
                return new SiblingValidationResult(false, StreamFaultCode.EqualLengthSidecarSwap, 0, 0, 0,
                    $"Sibling child {i} sidecar Stage={pr.Stage} != expected D={expectedDiscs} (equal-length sidecar swap) in '{relativeFile}'.");
            }

            if (pr.SplitId != (byte)expectedSplit)
            {
                return new SiblingValidationResult(false, StreamFaultCode.WrongRole, 0, 0, 0,
                    $"Sibling child {i} SplitId={pr.SplitId} != expected Split.{expectedSplit} in '{relativeFile}'.");
            }

            if (pr.ActualSide > 1)
            {
                return new SiblingValidationResult(false, StreamFaultCode.WrongSide, 0, 0, 0,
                    $"Sibling child {i} has invalid ActualSide={pr.ActualSide} in '{relativeFile}'.");
            }

            if (pr.ActualSide != firstSide)
            {
                return new SiblingValidationResult(false, StreamFaultCode.WrongSide, 0, 0, 0,
                    $"Sibling child {i} ActualSide={pr.ActualSide} disagrees with group ActualSide={firstSide} in '{relativeFile}'.");
            }

            ValidateRoleAndManifest(pr, allowedRole, purpose, manifest, mpcPartition, relativeFile);

            if (pr.FamilyKey != firstFam || pr.GameId != firstGameId || pr.RootId != firstRootId)
            {
                return new SiblingValidationResult(false, StreamFaultCode.InvalidSiblingGroup, 0, 0, 0,
                    $"Sibling child {i} group provenance mismatch (family/game/root) in '{relativeFile}'.");
            }

            if (pr.Kind != (byte)c.Kind || pr.Source != (byte)c.Source || pr.AchievedDepth != c.Depth || pr.UncertaintyCenti != c.UncertaintyCenti)
            {
                return new SiblingValidationResult(false, StreamFaultCode.EqualLengthSidecarSwap, 0, 0, 0,
                    $"Sibling child {i} sidecar metadata disagrees with sample (kind/source/depth/uncertainty) in '{relativeFile}'.");
            }

            if (pr.ChildSquare >= 64)
            {
                return new SiblingValidationResult(false, StreamFaultCode.EqualLengthSidecarSwap, 0, 0, 0,
                    $"Sibling child {i} has non-child ChildSquare={pr.ChildSquare} in '{relativeFile}'.");
            }

            ulong sqBit = 1UL << pr.ChildSquare;
            if ((childSqMask & sqBit) != 0)
            {
                return new SiblingValidationResult(false, StreamFaultCode.DuplicateChildSquare, 0, 0, 0,
                    $"Duplicate ChildSquare {pr.ChildSquare} in sibling group in '{relativeFile}'.");
            }

            childSqMask |= sqBit;
            childParentOccs[i] = (c.Own | c.Opponent) & ~sqBit;

            if ((c.Own & sqBit) != 0 && (c.Opponent & sqBit) == 0)
            {
                wrongSideSwapCount++;
            }
            else if ((c.Opponent & sqBit) == 0)
            {
                missingSquareCount++;
            }
        }

        // Check whether all children agree on parent occupancy and have their placed square in Opponent.
        bool occAllMatch = true;
        ulong pOcc = childParentOccs[0];
        for (int i = 1; i < n; i++)
        {
            if (childParentOccs[i] != pOcc)
            {
                occAllMatch = false;
                break;
            }
        }

        // Swapping (Own, Opponent) preserves occupancy; D4-transposing a child breaks common occupancy.
        // Check child transposition first when occupancies disagree!
        if (!occAllMatch && LooksLikeChildTransposition(group, provs, childParentOccs))
        {
            return new SiblingValidationResult(false, StreamFaultCode.ChildTransposition, 0, 0, 0,
                $"Sibling child bitboard is D4-transposed relative to its parent/siblings in '{relativeFile}'.");
        }

        if (wrongSideSwapCount > 0)
        {
            return new SiblingValidationResult(false, StreamFaultCode.WrongSide, 0, 0, 0,
                $"Sibling child stored in swapped/parent-to-move perspective (placed square found in Own instead of Opponent) in '{relativeFile}'.");
        }

        if (missingSquareCount > 0 || !occAllMatch)
        {
            if (LooksLikeChildTransposition(group, provs, childParentOccs))
            {
                return new SiblingValidationResult(false, StreamFaultCode.ChildTransposition, 0, 0, 0,
                    $"Sibling child bitboard is D4-transposed relative to its parent/siblings in '{relativeFile}'.");
            }

            if (missingSquareCount > 0)
            {
                return new SiblingValidationResult(false, StreamFaultCode.EqualLengthSidecarSwap, 0, 0, 0,
                    $"Sibling child placed square missing from child bitboard (sidecar swap or corrupt square) in '{relativeFile}'.");
            }

            return new SiblingValidationResult(false, StreamFaultCode.ChildTransposition, 0, 0, 0,
                $"Sibling children disagree on common parent occupancy/orientation in '{relativeFile}'.");
        }

        if ((pOcc & childSqMask) != 0 || BitOperations.PopCount(pOcc) + 1 != expectedDiscs)
        {
            return new SiblingValidationResult(false, StreamFaultCode.InvalidSiblingGroup, 0, 0, 0,
                $"Sibling parent occupancy conflicts with child squares or disc count in '{relativeFile}'.");
        }

        // Reconstruct candidate parent(s): first try sureOpp = union(child.Own), then ambiguous queen-ray bits.
        ulong sureOpp = 0;
        for (int i = 0; i < n; i++)
        {
            sureOpp |= group.Children[i].Own;
        }

        ulong candOwn = pOcc & ~sureOpp;

        static bool MatchesPresentChildren(SiblingGroup grp, ReadOnlySpan<ProvenanceRecord> pSpan, ulong pOwn, ulong pOpp)
        {
            for (int i = 0; i < grp.Children.Length; i++)
            {
                int sq = pSpan[i].ChildSquare;
                ulong fl = Bitboards.Flips(pOwn, pOpp, sq);
                if (fl == 0)
                {
                    return false;
                }

                if (grp.Children[i].Own != (pOpp ^ fl) || grp.Children[i].Opponent != (pOwn ^ fl ^ (1UL << sq)))
                {
                    return false;
                }
            }

            return true;
        }

        var validParentOwns = new List<ulong>(4);
        var validParentOpps = new List<ulong>(4);
        bool foundIncompleteParent = false;

        void EvaluateCandidate(ReadOnlySpan<ProvenanceRecord> pSpan, ulong tryOwn, ulong tryOpp)
        {
            if (!MatchesPresentChildren(group, pSpan, tryOwn, tryOpp))
            {
                return;
            }

            ulong legal = Bitboards.LegalMoves(tryOwn, tryOpp);
            if (legal == childSqMask)
            {
                validParentOwns.Add(tryOwn);
                validParentOpps.Add(tryOpp);
            }
            else if ((legal & childSqMask) == childSqMask && (legal & ~childSqMask) != 0)
            {
                foundIncompleteParent = true;
            }
        }

        EvaluateCandidate(provs, candOwn, sureOpp);

        // Exhaustive common queen-ray enumeration (CTL-04 / labels fix: NO mask=0 short-circuit!).
        // Even when mask=0 matches, flipping discs on the intersection of all children's queen rays can yield
        // additional mathematically valid inverse parents (all 389 ambiguous .sib groups detected exhaustively).
        ulong commonRayMask = ulong.MaxValue;
        ulong m = childSqMask;
        while (m != 0)
        {
            int sq = BitOperations.TrailingZeroCount(m);
            m &= m - 1;
            commonRayMask &= QueenRayMask(sq);
        }

        ulong ambiguous = candOwn & commonRayMask;
        int ambCount = BitOperations.PopCount(ambiguous);
        if (ambCount > 16)
        {
            return new SiblingValidationResult(false, StreamFaultCode.InvalidSiblingGroup, 0, 0, 0,
                $"Sibling group common-ray ambiguity count {ambCount} exceeds exhaustive limit 16 in '{relativeFile}'.");
        }

        if (ambCount > 0)
        {
            Span<int> ambSquares = stackalloc int[ambCount];
            int k = 0;
            ulong a = ambiguous;
            while (a != 0)
            {
                ambSquares[k++] = BitOperations.TrailingZeroCount(a);
                a &= a - 1;
            }

            int limit = 1 << ambCount;
            for (int mask = 1; mask < limit; mask++)
            {
                ulong flipToOpp = 0;
                for (int b = 0; b < ambCount; b++)
                {
                    if (((mask >> b) & 1) != 0)
                    {
                        flipToOpp |= 1UL << ambSquares[b];
                    }
                }

                EvaluateCandidate(provs, candOwn ^ flipToOpp, sureOpp | flipToOpp);
            }
        }

        int exactCompleteCount = validParentOwns.Count;
        if (exactCompleteCount == 1)
        {
            // Verify forced-pass flag consistency on every child of the reconstructed parent.
            for (int i = 0; i < n; i++)
            {
                LabeledSample c = group.Children[i];
                if (Bitboards.LegalMoves(c.Own, c.Opponent) == 0 && Bitboards.LegalMoves(c.Opponent, c.Own) != 0 && (c.Flags & 1) == 0)
                {
                    return new SiblingValidationResult(false, StreamFaultCode.WrongSide, 0, 0, 0,
                        $"Sibling child {i} has 0 legal moves (forced pass to opponent) without forced-pass flag in '{relativeFile}'.");
                }
            }

            return new SiblingValidationResult(true, null, validParentOwns[0], validParentOpps[0], 1, null,
                validParentOwns.ToArray(), validParentOpps.ToArray());
        }

        if (exactCompleteCount > 1)
        {
            return new SiblingValidationResult(false, StreamFaultCode.AmbiguousParent, 0, 0, exactCompleteCount,
                $"Sibling group has ambiguous inverse parent ({exactCompleteCount} candidates) in '{relativeFile}'.",
                validParentOwns.ToArray(), validParentOpps.ToArray());
        }

        if (foundIncompleteParent)
        {
            return new SiblingValidationResult(false, StreamFaultCode.IncompleteLegalMoveSet, 0, 0, 0,
                $"Sibling group has incomplete legal move set (one or more legal moves of reconstructed parent are missing) in '{relativeFile}'.");
        }

        // Check if one child was independently D4-transformed even though occupancy matched (symmetric parent).
        if (LooksLikeSymmetricParentChildTransposition(group, provs))
        {
            return new SiblingValidationResult(false, StreamFaultCode.ChildTransposition, 0, 0, 0,
                $"Sibling child is D4-transposed relative to its symmetric parent in '{relativeFile}'.");
        }

        return new SiblingValidationResult(false, StreamFaultCode.InvalidSiblingGroup, 0, 0, 0,
            $"No valid parent reconstructs all sibling children in '{relativeFile}'.");
    }

    internal static void ValidateExactUnionConsistency(
        ulong own,
        ulong opp,
        short scoreCenti,
        int discs,
        Dictionary<BoardKey, short> exactUnionByBoard,
        string relativeFile)
    {
        BoardKey bk = BoardKey.Of(own, opp);
        if (exactUnionByBoard.TryGetValue(bk, out short existing))
        {
            if (existing != scoreCenti)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.ConflictingExacts,
                    $"Conflicting ExactEndgame scores at D{discs:00} ({existing} vs {scoreCenti} cd) — union halted.",
                    relativeFile);
            }
        }
        else
        {
            exactUnionByBoard[bk] = scoreCenti;
        }

        // Pass-continuation mathematical identity: when one side has 0 legal moves and the other has >= 1,
        // Exact(own, opp) == -Exact(opp, own).
        ulong ownLegal = Bitboards.LegalMoves(own, opp);
        ulong oppLegal = Bitboards.LegalMoves(opp, own);
        if ((ownLegal == 0 && oppLegal != 0) || (ownLegal != 0 && oppLegal == 0))
        {
            BoardKey passKey = BoardKey.Of(opp, own);
            short negated = (short)-scoreCenti;
            if (exactUnionByBoard.TryGetValue(passKey, out short passExisting))
            {
                if (passExisting != negated)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.ConflictingExacts,
                        $"Conflicting ExactEndgame pass-continuation scores at D{discs:00} (expected {negated} cd, observed {passExisting} cd) — union halted.",
                        relativeFile);
                }
            }
            else
            {
                exactUnionByBoard[passKey] = negated;
            }
        }
    }

    private enum LabelValidationOutcome
    {
        Accepted,
        QuarantinedSentinelExact,
    }

    private static void CheckCountsAndDigests(
        ExpectedShardSpec spec,
        long actualRecords,
        long actualGroups,
        long provCount,
        byte[] dataBytes,
        byte[] provBytes,
        Dictionary<string, string> provHashToShard)
    {
        if (actualRecords != provCount)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.SidecarCountMismatch,
                $"Sidecar count mismatch for '{spec.RelativePath}': data={actualRecords}, prov={provCount}.",
                spec.RelativePath);
        }

        if (actualRecords != spec.ExpectedRecords || (spec.Format == ShardFormat.Sib && actualGroups != spec.ExpectedGroups))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.SidecarCountMismatch,
                $"Shard '{spec.RelativePath}' counts (records={actualRecords}, groups={actualGroups}) do not match attestation (records={spec.ExpectedRecords}, groups={spec.ExpectedGroups}).",
                spec.RelativePath);
        }

        string actualDataSha = Convert.ToHexString(SHA256.HashData(dataBytes));
        if (!string.Equals(actualDataSha, spec.DataSha256Hex, StringComparison.OrdinalIgnoreCase))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ShardDigestMismatch,
                $"Data SHA-256 mismatch for '{spec.RelativePath}'.",
                spec.RelativePath);
        }

        string actualProvSha = Convert.ToHexString(SHA256.HashData(provBytes));
        if (!string.Equals(actualProvSha, spec.ProvSha256Hex, StringComparison.OrdinalIgnoreCase))
        {
            if (provHashToShard.TryGetValue(actualProvSha, out string? otherShard)
                && !string.Equals(otherShard, spec.RelativePath, StringComparison.OrdinalIgnoreCase))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.EqualLengthSidecarSwap,
                    $"Equal-length sidecar swap detected: '{spec.RelativePath}.prov' matches attested sidecar of '{otherShard}'.",
                    spec.RelativePath + ".prov");
            }

            throw new StreamContractViolationException(
                StreamFaultCode.SidecarDigestMismatch,
                $"Provenance sidecar SHA-256 mismatch for '{spec.RelativePath}.prov'.",
                spec.RelativePath + ".prov");
        }
    }

    private static ProvenanceRecord[] ReadProvStrict(byte[] bytes, string relativeFile)
    {
        if (bytes.Length % ProvenanceRecord.Bytes != 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.TruncatedTail,
                $"Truncated provenance sidecar '{relativeFile}': {bytes.Length} B is not a multiple of {ProvenanceRecord.Bytes} B (rem={bytes.Length % ProvenanceRecord.Bytes}).",
                relativeFile);
        }

        int count = bytes.Length / ProvenanceRecord.Bytes;
        var records = new ProvenanceRecord[count];
        for (int i = 0; i < count; i++)
        {
            records[i] = ProvenanceRecord.Read(bytes.AsSpan(i * ProvenanceRecord.Bytes, ProvenanceRecord.Bytes));
        }

        return records;
    }

    private static Sample[] ReadBinStrict(byte[] bytes, string relativeFile)
    {
        if (bytes.Length % Sample.Bytes != 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.TruncatedTail,
                $"Truncated .bin file '{relativeFile}': {bytes.Length} B is not a multiple of {Sample.Bytes} B (rem={bytes.Length % Sample.Bytes}).",
                relativeFile);
        }

        int count = bytes.Length / Sample.Bytes;
        var result = new Sample[count];
        for (int i = 0; i < count; i++)
        {
            result[i] = Sample.Read(bytes.AsSpan(i * Sample.Bytes, Sample.Bytes));
        }

        return result;
    }

    private static LabeledSample[] ReadLabStrict(byte[] bytes, string relativeFile)
    {
        if (bytes.Length % LabeledSample.Bytes != 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.TruncatedTail,
                $"Truncated .lab file '{relativeFile}': {bytes.Length} B is not a multiple of {LabeledSample.Bytes} B (rem={bytes.Length % LabeledSample.Bytes}).",
                relativeFile);
        }

        int count = bytes.Length / LabeledSample.Bytes;
        var result = new LabeledSample[count];
        for (int i = 0; i < count; i++)
        {
            result[i] = LabeledSample.Read(bytes.AsSpan(i * LabeledSample.Bytes, LabeledSample.Bytes));
        }

        return result;
    }

    private static (List<SiblingGroup> Groups, long TotalChildren) ReadSibStrictBytes(byte[] bytes, string relativeFile)
    {
        var groups = new List<SiblingGroup>();
        int pos = 0;
        long totalChildren = 0;
        while (pos < bytes.Length)
        {
            if (pos + SiblingGroup.HeaderBytes > bytes.Length)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.TruncatedTail,
                    $"Trailing {bytes.Length - pos} byte(s) at EOF of '{relativeFile}'.",
                    relativeFile);
            }

            int count = bytes[pos];
            byte childDiscs = bytes[pos + 1];
            ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(pos + 2, 2));
            pos += SiblingGroup.HeaderBytes;
            if (count == 0)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.TruncatedTail,
                    $"Zero-count sibling group header at byte {pos - SiblingGroup.HeaderBytes} in '{relativeFile}'.",
                    relativeFile);
            }

            if (pos + count * LabeledSample.Bytes > bytes.Length)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.TruncatedTail,
                    $"Truncated sibling group payload at byte {pos - SiblingGroup.HeaderBytes} in '{relativeFile}' (count={count}, remaining={bytes.Length - pos} B).",
                    relativeFile);
            }

            var children = new LabeledSample[count];
            for (int i = 0; i < count; i++)
            {
                children[i] = LabeledSample.Read(bytes.AsSpan(pos, LabeledSample.Bytes));
                pos += LabeledSample.Bytes;
            }

            groups.Add(new SiblingGroup(childDiscs, flags, children));
            totalChildren += count;
        }

        return (groups, totalChildren);
    }

    private static void ValidateRoleAndManifest(
        ProvenanceRecord pr,
        FamilyRole allowedRole,
        RestrictedStreamPurpose purpose,
        FamilyPartitionManifest manifest,
        MpcExposedPartition? mpcPartition,
        string relativeFile)
    {
        if (!Enum.IsDefined(pr.Role))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.WrongRole,
                $"Undefined RoleId={pr.RoleId} in '{relativeFile}'.",
                relativeFile);
        }

        if (!manifest.TryGetEntry(pr.FamilyKey, out FamilyManifestEntry? entry))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.RoleManifestMismatch,
                $"Provenance family key absent from loaded FamilyPartitionManifest in '{relativeFile}'.",
                relativeFile);
        }

        if (entry.Role != pr.Role)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.RoleManifestMismatch,
                $"Sidecar role {FamilyPartitionManifest.FormatRole(pr.Role)} disagrees with manifest role {FamilyPartitionManifest.FormatRole(entry.Role)} in '{relativeFile}'.",
                relativeFile);
        }

        if (pr.Role != allowedRole)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.WrongRole,
                $"Forbidden role {FamilyPartitionManifest.FormatRole(pr.Role)} encountered in {purpose} stream (expected {FamilyPartitionManifest.FormatRole(allowedRole)}) in '{relativeFile}'.",
                relativeFile);
        }

        if (mpcPartition is not null)
        {
            mpcPartition.VerifyFamilyBelongsToHalf(purpose, pr.FamilyKey, relativeFile);
        }
    }

    private static void ValidateBinRow(
        Sample s,
        ProvenanceRecord pr,
        int expectedDiscs,
        Split expectedSplit,
        FamilyRole allowedRole,
        RestrictedStreamPurpose purpose,
        FamilyPartitionManifest manifest,
        MpcExposedPartition? mpcPartition,
        bool requirePostPly8Only,
        string relativeFile,
        int rowIdx)
    {
        if ((s.Own & s.Opponent) != 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                $"Overlapping bitboards in '{relativeFile}' row {rowIdx}.",
                relativeFile);
        }

        if (s.Discs != expectedDiscs)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                $"Sample discs={s.Discs} != expected D={expectedDiscs} in '{relativeFile}' row {rowIdx}.",
                relativeFile);
        }

        if (requirePostPly8Only && s.Discs < 12)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.PrePly8Rejected,
                $"Pre-ply-8 sample D={s.Discs} rejected in '{relativeFile}' row {rowIdx}.",
                relativeFile);
        }

        if (pr.Stage != expectedDiscs)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.EqualLengthSidecarSwap,
                $"Sidecar Stage={pr.Stage} != expected D={expectedDiscs} in '{relativeFile}' row {rowIdx}.",
                relativeFile);
        }

        if (pr.SplitId != (byte)expectedSplit)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.WrongRole,
                $"Sidecar SplitId={pr.SplitId} != expected Split.{expectedSplit} in '{relativeFile}' row {rowIdx}.",
                relativeFile);
        }

        if (pr.Kind != (byte)LabeledKind.GameEnd
            || pr.Source != (byte)LabeledSource.RelabeledEgaroucid
            || pr.ChildSquare != ProvenanceRecord.RootChildSquare)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.EqualLengthSidecarSwap,
                $"Sidecar kind/source/childSquare mismatch for .bin row {rowIdx} in '{relativeFile}'.",
                relativeFile);
        }

        if (pr.ActualSide > 1)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.WrongSide,
                $"Invalid ActualSide={pr.ActualSide} in '{relativeFile}' row {rowIdx}.",
                relativeFile);
        }

        if (s.Score is < -64 or > 64)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidLabel,
                $"Out-of-range GameEnd score {s.Score} in '{relativeFile}' row {rowIdx}.",
                relativeFile);
        }

        ValidateRoleAndManifest(pr, allowedRole, purpose, manifest, mpcPartition, relativeFile);

        // Side-to-move validity on GameEnd .bin rows (ConvertCommand passes before recording).
        ulong ownLegal = Bitboards.LegalMoves(s.Own, s.Opponent);
        ulong oppLegal = Bitboards.LegalMoves(s.Opponent, s.Own);
        if (ownLegal == 0)
        {
            if (oppLegal != 0)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.WrongSide,
                    $"Unplayable side to move in .bin row {rowIdx} (own has 0 legal moves while opponent has moves) in '{relativeFile}'.",
                    relativeFile);
            }

            int exactFinal = LabeledData.FinalScore(s.Own, s.Opponent);
            if (s.Score != exactFinal)
            {
                StreamFaultCode code = (exactFinal != 0 && s.Score == -exactFinal)
                    ? StreamFaultCode.WrongSide
                    : StreamFaultCode.InvalidLabel;
                throw new StreamContractViolationException(
                    code,
                    $"Terminal .bin score {s.Score} disagrees with FinalScore {exactFinal} in '{relativeFile}' row {rowIdx}.",
                    relativeFile);
            }
        }

        // Exact D == 12 ply-8 invariant for ConvertCommand .bin rows.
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
                        $"D12 row {rowIdx} with PassFlags=0 must have ActualSide=0 (Black), got {pr.ActualSide} in '{relativeFile}'.",
                        relativeFile);
                }

                if (BoardKey.Of(s.Own, s.Opponent) != pr.FamilyKey)
                {
                    if (BoardKey.Of(s.Opponent, s.Own) == pr.FamilyKey)
                    {
                        throw new StreamContractViolationException(
                            StreamFaultCode.WrongSide,
                            $"D12 row {rowIdx} board sides are swapped relative to ply-8 FamilyKey in '{relativeFile}'.",
                            relativeFile);
                    }

                    throw new StreamContractViolationException(
                        StreamFaultCode.EqualLengthSidecarSwap,
                        $"D12 row {rowIdx} board does not match sidecar ply-8 FamilyKey (sidecar swap) in '{relativeFile}'.",
                        relativeFile);
                }
            }
            else if (forcedPassAtD12 && !passBeforeFam)
            {
                if (pr.ActualSide != 1)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.WrongSide,
                        $"D12 forced-pass row {rowIdx} with passBeforeFam=0 must have ActualSide=1 (White), got {pr.ActualSide} in '{relativeFile}'.",
                        relativeFile);
                }

                if (BoardKey.Of(s.Opponent, s.Own) != pr.FamilyKey)
                {
                    StreamFaultCode code = BoardKey.Of(s.Own, s.Opponent) == pr.FamilyKey
                        ? StreamFaultCode.WrongSide
                        : StreamFaultCode.EqualLengthSidecarSwap;
                    throw new StreamContractViolationException(
                        code,
                        $"D12 forced-pass row {rowIdx} pre-pass board disagrees with sidecar ply-8 FamilyKey in '{relativeFile}'.",
                        relativeFile);
                }
            }
        }
    }

    private static LabelValidationOutcome ValidateLabRow(
        LabeledSample s,
        ProvenanceRecord pr,
        int expectedDiscs,
        Split expectedSplit,
        FamilyRole allowedRole,
        RestrictedStreamPurpose purpose,
        FamilyPartitionManifest manifest,
        MpcExposedPartition? mpcPartition,
        bool requirePostPly8Only,
        SentinelExactPolicy sentinelPolicy,
        string relativeFile,
        int rowIdx)
    {
        if ((s.Own & s.Opponent) != 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                $"Overlapping bitboards in '{relativeFile}' row {rowIdx}.",
                relativeFile);
        }

        if (s.Discs != expectedDiscs)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                $"LabeledSample discs={s.Discs} != expected D={expectedDiscs} in '{relativeFile}' row {rowIdx}.",
                relativeFile);
        }

        if (requirePostPly8Only && s.Discs < 12)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.PrePly8Rejected,
                $"Pre-ply-8 labeled sample D={s.Discs} rejected in '{relativeFile}' row {rowIdx}.",
                relativeFile);
        }

        if (pr.Stage != expectedDiscs)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.EqualLengthSidecarSwap,
                $"Sidecar Stage={pr.Stage} != expected D={expectedDiscs} in '{relativeFile}' row {rowIdx}.",
                relativeFile);
        }

        if (pr.SplitId != (byte)expectedSplit)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.WrongRole,
                $"Sidecar SplitId={pr.SplitId} != expected Split.{expectedSplit} in '{relativeFile}' row {rowIdx}.",
                relativeFile);
        }

        if (pr.ChildSquare != ProvenanceRecord.RootChildSquare)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.EqualLengthSidecarSwap,
                $"Non-root ChildSquare={pr.ChildSquare} in .lab sidecar '{relativeFile}' row {rowIdx}.",
                relativeFile);
        }

        if (pr.ActualSide > 1)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.WrongSide,
                $"Invalid ActualSide={pr.ActualSide} in '{relativeFile}' row {rowIdx}.",
                relativeFile);
        }

        ValidateRoleAndManifest(pr, allowedRole, purpose, manifest, mpcPartition, relativeFile);

        if (pr.Kind != (byte)s.Kind || pr.Source != (byte)s.Source || pr.AchievedDepth != s.Depth || pr.UncertaintyCenti != s.UncertaintyCenti)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.EqualLengthSidecarSwap,
                $"Sidecar metadata (kind/source/depth/uncertainty) disagrees with .lab row {rowIdx} in '{relativeFile}'.",
                relativeFile);
        }

        ulong ownLegal = Bitboards.LegalMoves(s.Own, s.Opponent);
        ulong oppLegal = Bitboards.LegalMoves(s.Opponent, s.Own);
        if (ownLegal == 0 && oppLegal != 0 && (s.Flags & 1) == 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.WrongSide,
                $"Non-pass .lab row {rowIdx} has 0 legal moves for Own while Opponent has legal moves in '{relativeFile}'.",
                relativeFile);
        }

        if (expectedDiscs == 12 && pr.PassFlags == 0)
        {
            if (pr.ActualSide != 0)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.WrongSide,
                    $"D12 .lab row {rowIdx} with PassFlags=0 must have ActualSide=0 (Black), got {pr.ActualSide} in '{relativeFile}'.",
                    relativeFile);
            }

            if (BoardKey.Of(s.Own, s.Opponent) != pr.FamilyKey)
            {
                StreamFaultCode code = BoardKey.Of(s.Opponent, s.Own) == pr.FamilyKey
                    ? StreamFaultCode.WrongSide
                    : StreamFaultCode.EqualLengthSidecarSwap;
                throw new StreamContractViolationException(
                    code,
                    $"D12 .lab row {rowIdx} board disagrees with sidecar ply-8 FamilyKey in '{relativeFile}'.",
                    relativeFile);
            }
        }

        return ValidateLabeledRecordSemantics(s, pr, expectedDiscs, isSiblingChild: false, sentinelPolicy, relativeFile, rowIdx);
    }

    private static LabelValidationOutcome ValidateLabeledRecordSemantics(
        LabeledSample s,
        ProvenanceRecord pr,
        int expectedDiscs,
        bool isSiblingChild,
        SentinelExactPolicy sentinelPolicy,
        string relativeFile,
        int index)
    {
        if (!Enum.IsDefined(s.Kind) || !Enum.IsDefined(s.Source))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidLabel,
                $"Undefined LabeledKind or LabeledSource in '{relativeFile}' index {index}.",
                relativeFile);
        }

        if (s.ScoreCenti is < -6400 or > 6400)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidLabel,
                $"Out-of-range ScoreCenti={s.ScoreCenti} in '{relativeFile}' index {index}.",
                relativeFile);
        }

        // Reject Bound and TimedOut labels before selection.
        if (s.Kind == LabeledKind.Bound)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidLabel,
                $"Bound label is forbidden in '{relativeFile}' index {index}.",
                relativeFile);
        }

        if ((s.Flags & 2) != 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidLabel,
                $"Timed-out/cancelled label (Flags={s.Flags}) is forbidden in '{relativeFile}' index {index}.",
                relativeFile);
        }

        ulong ownLegal = Bitboards.LegalMoves(s.Own, s.Opponent);
        ulong oppLegal = Bitboards.LegalMoves(s.Opponent, s.Own);
        bool isTerminal = ownLegal == 0 && oppLegal == 0;

        if (s.Kind == LabeledKind.ExactEndgame)
        {
            if (s.ScoreCenti % 100 != 0)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.InvalidLabel,
                    $"ExactEndgame row has non-integer-disc ScoreCenti={s.ScoreCenti} in '{relativeFile}' index {index}.",
                    relativeFile);
            }

            if (isTerminal)
            {
                int expectedFinalCenti = LabeledData.FinalScore(s.Own, s.Opponent) * 100;
                if (s.ScoreCenti != expectedFinalCenti)
                {
                    StreamFaultCode code = (expectedFinalCenti != 0 && s.ScoreCenti == -expectedFinalCenti)
                        ? StreamFaultCode.WrongSide
                        : StreamFaultCode.InvalidLabel;
                    throw new StreamContractViolationException(
                        code,
                        $"Terminal ExactEndgame score {s.ScoreCenti} cd disagrees with FinalScore {expectedFinalCenti} cd in '{relativeFile}' index {index}.",
                        relativeFile);
                }
            }

            int empties = 64 - expectedDiscs;
            if (!isTerminal && pr.AchievedDepth < empties)
            {
                if (sentinelPolicy == SentinelExactPolicy.QuarantineRowOrWholeGroup)
                {
                    return LabelValidationOutcome.QuarantinedSentinelExact;
                }

                throw new StreamContractViolationException(
                    StreamFaultCode.InvalidLabel,
                    $"Midgame-sentinel ExactEndgame row detected (AchievedDepth={pr.AchievedDepth} < 64-D={empties}, sib={isSiblingChild}) in '{relativeFile}' index {index}.",
                    relativeFile);
            }
        }
        else if (s.Kind == LabeledKind.DeepHeuristic && pr.AchievedDepth == 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidLabel,
                $"DeepHeuristic row has AchievedDepth=0 in '{relativeFile}' index {index}.",
                relativeFile);
        }

        return LabelValidationOutcome.Accepted;
    }

    private static bool LooksLikeChildTransposition(
        SiblingGroup group,
        ReadOnlySpan<ProvenanceRecord> provs,
        ulong[] childParentOccs)
    {
        int n = group.Children.Length;

        // Find the most frequent parent occupancy across children (handles both child-0 transposed and child-i transposed).
        ulong majorityOcc = childParentOccs[0];
        int bestCount = 0;
        for (int i = 0; i < n; i++)
        {
            int c = 0;
            for (int j = 0; j < n; j++)
            {
                if (childParentOccs[j] == childParentOccs[i]) c++;
            }

            if (c > bestCount)
            {
                bestCount = c;
                majorityOcc = childParentOccs[i];
            }
        }

        // Test whether any dissenting child becomes aligned with majorityOcc (or child 1's occ for n==2) under a non-identity D4 transform.
        for (int i = 0; i < n; i++)
        {
            ulong targetOcc = n == 2 ? childParentOccs[1 - i] : majorityOcc;
            LabeledSample c = group.Children[i];
            ulong sqBit = 1UL << provs[i].ChildSquare;
            bool alreadyGood = (c.Opponent & sqBit) != 0 && (c.Own & sqBit) == 0 && childParentOccs[i] == targetOcc;
            if (alreadyGood) continue;

            for (int sym = 1; sym < 8; sym++)
            {
                ulong tOwn = ApplyD4(c.Own, sym);
                ulong tOpp = ApplyD4(c.Opponent, sym);
                // Case 1: ChildSquare remained in original orientation, child bitboard was D4-transformed.
                if ((tOpp & sqBit) != 0 && (tOwn & sqBit) == 0 && (((tOwn | tOpp) & ~sqBit) == targetOcc))
                {
                    return true;
                }

                // Case 2: Both child bitboard and ChildSquare were D4-transformed together.
                ulong tSqBit = ApplyD4(sqBit, sym);
                if ((tOpp & tSqBit) != 0 && (tOwn & tSqBit) == 0 && (((tOwn | tOpp) & ~tSqBit) == targetOcc))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool LooksLikeSymmetricParentChildTransposition(
        SiblingGroup group,
        ReadOnlySpan<ProvenanceRecord> provs)
    {
        // Even if the parent occupancy is D4-symmetric, if replacing child i by one of its 7 non-identity D4
        // transforms produces a valid parent reconstruction, child i was D4-transposed.
        int n = group.Children.Length;
        var clone = (LabeledSample[])group.Children.Clone();
        for (int i = 0; i < n; i++)
        {
            LabeledSample orig = group.Children[i];
            ulong sqBit = 1UL << provs[i].ChildSquare;
            for (int sym = 1; sym < 8; sym++)
            {
                ulong tOwn = ApplyD4(orig.Own, sym);
                ulong tOpp = ApplyD4(orig.Opponent, sym);
                if ((tOpp & sqBit) == 0 || (tOwn & sqBit) != 0)
                {
                    continue;
                }

                clone[i] = orig with { Own = tOwn, Opponent = tOpp };
                var testGrp = new SiblingGroup(group.ChildDiscs, group.Flags, clone);
                if (BlindAuditCommand.TryReconstructParent(testGrp, provs).Success)
                {
                    return true;
                }
            }

            clone[i] = orig;
        }

        return false;
    }

    internal static ulong ApplyD4(ulong b, int sym)
    {
        if ((sym & 4) != 0) b = TrainingData.Transpose(b);
        if ((sym & 1) != 0) b = TrainingData.FlipHorizontal(b);
        if ((sym & 2) != 0) b = TrainingData.FlipVertical(b);
        return b;
    }

    private static ulong QueenRayMask(int sq)
    {
        int r0 = sq >> 3;
        int c0 = sq & 7;
        ulong mask = 0;
        ReadOnlySpan<int> dr = [-1, -1, -1, 0, 0, 1, 1, 1];
        ReadOnlySpan<int> dc = [-1, 0, 1, -1, 1, -1, 0, 1];
        for (int d = 0; d < 8; d++)
        {
            int r = r0 + dr[d];
            int c = c0 + dc[d];
            while (r is >= 0 and < 8 && c is >= 0 and < 8)
            {
                mask |= 1UL << ((r << 3) | c);
                r += dr[d];
                c += dc[d];
            }
        }

        return mask;
    }

    private static string ComputePreShuffleViewDigest(
        RestrictedStreamAttestation attestation,
        List<AcceptedBinRow> binRows,
        List<AcceptedLabRow> labRows,
        List<AcceptedSibGroup> sibGroups)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(
            $"CTL04_VIEW_V1\n{attestation.AttestationId}\n{attestation.Purpose}\n{attestation.ManifestSha256Hex.ToUpperInvariant()}\n{attestation.ExclusionDigestSha256Hex.ToUpperInvariant()}\n"));

        Span<byte> bBuf = stackalloc byte[Sample.Bytes];
        Span<byte> lBuf = stackalloc byte[LabeledSample.Bytes];
        Span<byte> pBuf = stackalloc byte[ProvenanceRecord.Bytes];
        Span<byte> idxBuf = stackalloc byte[12];

        foreach (AcceptedBinRow r in binRows)
        {
            BinaryPrimitives.WriteInt32LittleEndian(idxBuf[0..], r.ShardIndex);
            BinaryPrimitives.WriteInt64LittleEndian(idxBuf[4..], r.OriginalRowIndex);
            r.Sample.Write(bBuf);
            r.Prov.Write(pBuf);
            hash.AppendData(idxBuf);
            hash.AppendData(bBuf);
            hash.AppendData(pBuf);
        }

        foreach (AcceptedLabRow r in labRows)
        {
            BinaryPrimitives.WriteInt32LittleEndian(idxBuf[0..], r.ShardIndex);
            BinaryPrimitives.WriteInt64LittleEndian(idxBuf[4..], r.OriginalRowIndex);
            r.Sample.Write(lBuf);
            r.Prov.Write(pBuf);
            hash.AppendData(idxBuf);
            hash.AppendData(lBuf);
            hash.AppendData(pBuf);
        }

        Span<byte> grpHead = stackalloc byte[20];
        foreach (AcceptedSibGroup g in sibGroups)
        {
            BinaryPrimitives.WriteInt32LittleEndian(idxBuf[0..], g.ShardIndex);
            BinaryPrimitives.WriteInt64LittleEndian(idxBuf[4..], g.OriginalGroupIndex);
            BinaryPrimitives.WriteUInt64LittleEndian(grpHead[0..], g.ParentOwn);
            BinaryPrimitives.WriteUInt64LittleEndian(grpHead[8..], g.ParentOpp);
            BinaryPrimitives.WriteInt32LittleEndian(grpHead[16..], g.Group.Children.Length);
            hash.AppendData(idxBuf);
            hash.AppendData(grpHead);
            for (int i = 0; i < g.Group.Children.Length; i++)
            {
                g.Group.Children[i].Write(lBuf);
                g.Provs[i].Write(pBuf);
                hash.AppendData(lBuf);
                hash.AppendData(pBuf);
            }
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private sealed class CellMutable(string prefix, int discs, FamilyRole role, ShardFormat format)
    {
        public string Prefix { get; } = prefix;
        public int Discs { get; } = discs;
        public FamilyRole Role { get; } = role;
        public ShardFormat Format { get; } = format;
        public long Expected;
        public long Found;
        public long Checked;
        public long Accepted;
        public long Excluded;
        public long Quarantined;
    }
}
