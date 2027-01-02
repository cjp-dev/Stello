using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Stello.Engine;

namespace Stello.Trainer;

/// <summary>Blind-safe exclusion reason tags returned by <see cref="IBlindExclusionService"/>.</summary>
internal enum ExclusionReason : byte
{
    None = 0,
    NonPermittedRoleFamily = 1,
    ProtectedPanelStart = 2,
    ProtectedPanelChild1 = 3,
    CrossRoleBoardTransposition = 4,
    PassContinuationTransposition = 5,
    SiblingParentTransposition = 6,
    SiblingChildTransposition = 7,
    DisjointMpcHalfExclusion = 8,
    SiblingParentPassContinuationTransposition = 9,
    SiblingChildPassContinuationTransposition = 10,
}

/// <summary>
/// Blind-safe summary attestation for an immutable <see cref="IBlindExclusionService"/> instance.
/// Exposes only aggregate counts, categories, and SHA-256 digests — never protected board keys or paths.
/// </summary>
internal sealed record BlindExclusionAttestation(
    string AttestationId,
    string CustodianId,
    RestrictedStreamPurpose TargetPurpose,
    string ExclusionDigestSha256Hex,
    string ManifestSha256Hex,
    IReadOnlyList<string> CoveredCategories,
    int ExcludedFamilyCount,
    int ExcludedBoardCount,
    int ExcludedPassContinuationCount,
    bool CoversProtectedRoles,
    bool CoversCrossRoleEval,
    bool CoversProtectedPanelsAndChild1,
    bool CoversDisjointMpcOppositeHalf);

/// <summary>
/// Blind exclusion query interface consumed by <see cref="RestrictedStreamReader"/>.
/// Intentionally exposes ZERO enumeration or export of protected board keys, family keys, starts, or paths.
/// </summary>
internal interface IBlindExclusionService
{
    BlindExclusionAttestation Attestation { get; }
    bool IsActive { get; }

    void ValidateForPurpose(
        RestrictedStreamPurpose purpose,
        string expectedExclusionDigestSha256Hex,
        string expectedManifestSha256Hex);

    bool IsFamilyExcluded(BoardKey familyKey, out ExclusionReason reason);
    bool IsBoardExcluded(int discs, ulong own, ulong opp, out ExclusionReason reason);
    bool IsSiblingGroupExcluded(
        int childDiscs,
        ulong parentOwn,
        ulong parentOpp,
        ReadOnlySpan<LabeledSample> children,
        out ExclusionReason reason);

    bool IsSiblingGroupExcluded(
        int childDiscs,
        ReadOnlySpan<ulong> candidateParentOwns,
        ReadOnlySpan<ulong> candidateParentOpps,
        ReadOnlySpan<LabeledSample> children,
        out ExclusionReason reason);
}

/// <summary>
/// Custodian-attested strictly disjoint split of <see cref="FamilyRole.MpcExposed"/> families into separate
/// calibration Fit and calibration Audit partitions (zero overlap, zero confirmation/protected families).
/// </summary>
internal sealed class MpcExposedPartition
{
    private readonly HashSet<BoardKey> _fitFamilies;
    private readonly HashSet<BoardKey> _auditFamilies;

    private MpcExposedPartition(
        string partitionId,
        string custodianId,
        string manifestSha256Hex,
        string partitionSha256Hex,
        HashSet<BoardKey> fitFamilies,
        HashSet<BoardKey> auditFamilies)
    {
        PartitionId = partitionId;
        CustodianId = custodianId;
        ManifestSha256Hex = manifestSha256Hex;
        PartitionSha256Hex = partitionSha256Hex;
        _fitFamilies = fitFamilies;
        _auditFamilies = auditFamilies;
    }

    public string PartitionId { get; }
    public string CustodianId { get; }
    public string ManifestSha256Hex { get; }
    public string PartitionSha256Hex { get; }
    public int FitFamilyCount => _fitFamilies.Count;
    public int AuditFamilyCount => _auditFamilies.Count;

    public bool IsFitFamily(BoardKey familyKey) => _fitFamilies.Contains(familyKey);
    public bool IsAuditFamily(BoardKey familyKey) => _auditFamilies.Contains(familyKey);

    public IEnumerable<BoardKey> OppositeHalfFamiliesFor(RestrictedStreamPurpose purpose) => purpose switch
    {
        RestrictedStreamPurpose.MpcExposedFit => _auditFamilies,
        RestrictedStreamPurpose.MpcExposedAudit => _fitFamilies,
        _ => throw new StreamContractViolationException(
            StreamFaultCode.DisjointPartitionViolation,
            $"MpcExposedPartition is only valid for MpcExposedFit/MpcExposedAudit, not {purpose}."),
    };

    public void VerifyFamilyBelongsToHalf(RestrictedStreamPurpose purpose, BoardKey familyKey, string? relativeFile = null)
    {
        bool ok = purpose switch
        {
            RestrictedStreamPurpose.MpcExposedFit => _fitFamilies.Contains(familyKey),
            RestrictedStreamPurpose.MpcExposedAudit => _auditFamilies.Contains(familyKey),
            _ => false,
        };

        if (!ok)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.DisjointPartitionViolation,
                $"MPC_EXPOSED family does not belong to the attested disjoint {purpose} partition.",
                relativeFile);
        }
    }

    public static MpcExposedPartition CreateVerified(
        FamilyPartitionManifest manifest,
        IEnumerable<BoardKey> fitFamilies,
        IEnumerable<BoardKey> auditFamilies,
        string custodianId,
        string partitionId)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        if (string.IsNullOrWhiteSpace(custodianId) || string.IsNullOrWhiteSpace(partitionId))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                "MPC exposed partition requires non-empty custodianId and partitionId.");
        }

        var fitSet = new HashSet<BoardKey>();
        var auditSet = new HashSet<BoardKey>();

        void ValidateAndAdd(IEnumerable<BoardKey> source, HashSet<BoardKey> target, string halfName)
        {
            foreach (BoardKey fk in source)
            {
                if (!manifest.TryGetEntry(fk, out FamilyManifestEntry? entry))
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.RoleManifestMismatch,
                        $"MPC {halfName} family is absent from the family partition manifest.");
                }

                if (RestrictedReaderPolicy.IsProtectedRole(entry.Role))
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.ProtectedRoleRequested,
                        $"Protected role {FamilyPartitionManifest.FormatRole(entry.Role)} cannot enter MPC_EXPOSED {halfName} partition.");
                }

                if (entry.Role != FamilyRole.MpcExposed)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.WrongRole,
                        $"Role {FamilyPartitionManifest.FormatRole(entry.Role)} cannot enter MPC_EXPOSED {halfName} partition (expected MPC_EXPOSED).");
                }

                target.Add(fk);
            }
        }

        ValidateAndAdd(fitFamilies, fitSet, "fit");
        ValidateAndAdd(auditFamilies, auditSet, "audit");

        if (fitSet.Count == 0 || auditSet.Count == 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.DisjointPartitionViolation,
                $"MPC_EXPOSED fit/audit partition must have positive families on both halves (fit={fitSet.Count}, audit={auditSet.Count}).");
        }

        foreach (BoardKey fk in fitSet)
        {
            if (auditSet.Contains(fk))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.DisjointPartitionViolation,
                    "MPC_EXPOSED fit and audit partitions overlap on at least one family.");
            }
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes($"MPC_PARTITION_V1\n{partitionId}\n{custodianId}\n{manifest.Sha256Hex.ToUpperInvariant()}\nFIT\n"));
        Span<byte> buf = stackalloc byte[16];
        foreach (BoardKey fk in fitSet.OrderBy(k => k))
        {
            BinaryPrimitives.WriteUInt64LittleEndian(buf[0..], fk.MinOwn);
            BinaryPrimitives.WriteUInt64LittleEndian(buf[8..], fk.MinOpp);
            hash.AppendData(buf);
        }

        hash.AppendData(Encoding.UTF8.GetBytes("\nAUDIT\n"));
        foreach (BoardKey fk in auditSet.OrderBy(k => k))
        {
            BinaryPrimitives.WriteUInt64LittleEndian(buf[0..], fk.MinOwn);
            BinaryPrimitives.WriteUInt64LittleEndian(buf[8..], fk.MinOpp);
            hash.AppendData(buf);
        }

        string digest = Convert.ToHexString(hash.GetHashAndReset());
        return new MpcExposedPartition(partitionId, custodianId, manifest.Sha256Hex.ToUpperInvariant(), digest, fitSet, auditSet);
    }
}

/// <summary>
/// Immutable, digest-sealed blind exclusion service built exclusively by <see cref="CustodianBlindExclusionBuilder"/>.
/// </summary>
internal sealed class AttestedBlindExclusionService : IBlindExclusionService
{
    private readonly Dictionary<BoardKey, ExclusionReason> _excludedFamilies;
    private readonly Dictionary<int, Dictionary<BoardKey, ExclusionReason>> _excludedBoardsByDiscs;

    internal AttestedBlindExclusionService(
        BlindExclusionAttestation attestation,
        Dictionary<BoardKey, ExclusionReason> excludedFamilies,
        Dictionary<int, Dictionary<BoardKey, ExclusionReason>> excludedBoardsByDiscs)
    {
        Attestation = attestation;
        _excludedFamilies = excludedFamilies;
        _excludedBoardsByDiscs = excludedBoardsByDiscs;
    }

    public BlindExclusionAttestation Attestation { get; }
    public bool IsActive => true;

    public void ValidateForPurpose(
        RestrictedStreamPurpose purpose,
        string expectedExclusionDigestSha256Hex,
        string expectedManifestSha256Hex)
    {
        if (!IsActive)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ExclusionsDisabledOrMissing,
                "Blind exclusion service is inactive.");
        }

        if (string.IsNullOrWhiteSpace(Attestation.AttestationId)
            || string.IsNullOrWhiteSpace(Attestation.CustodianId)
            || string.IsNullOrWhiteSpace(Attestation.ExclusionDigestSha256Hex))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ExclusionsDisabledOrMissing,
                "Blind exclusion service lacks a valid custodian attestation.");
        }

        if (Attestation.TargetPurpose != purpose)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ExclusionsDisabledOrMissing,
                $"Blind exclusion service target purpose {Attestation.TargetPurpose} does not match reader purpose {purpose}.");
        }

        if (!string.Equals(Attestation.ManifestSha256Hex, expectedManifestSha256Hex, StringComparison.OrdinalIgnoreCase))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ManifestDigestMismatch,
                "Blind exclusion service manifest SHA-256 does not match the reader manifest.");
        }

        if (string.IsNullOrWhiteSpace(expectedExclusionDigestSha256Hex)
            || !string.Equals(Attestation.ExclusionDigestSha256Hex, expectedExclusionDigestSha256Hex, StringComparison.OrdinalIgnoreCase))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ExclusionsDisabledOrMissing,
                "Blind exclusion service digest does not match the custodian-attested exclusion digest.");
        }

        if (!Attestation.CoversProtectedRoles || !Attestation.CoversProtectedPanelsAndChild1)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ExclusionsDisabledOrMissing,
                "Blind exclusion service does not attest full protected-role and panel/1-ply-child exclusion coverage.");
        }

        if (purpose == RestrictedStreamPurpose.TrainFitOrAcquisition && !Attestation.CoversCrossRoleEval)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ExclusionsDisabledOrMissing,
                "TRAIN_CORE blind exclusion service must cover cross-role evaluation boards (VAL_EARLY_STOP and VAL_DEV_*).");
        }

        if (RestrictedReaderPolicy.IsMpcPurpose(purpose) && !Attestation.CoversDisjointMpcOppositeHalf)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.DisjointPartitionViolation,
                $"{purpose} blind exclusion service must cover the opposite disjoint MPC_EXPOSED half.");
        }
    }

    public bool IsFamilyExcluded(BoardKey familyKey, out ExclusionReason reason)
    {
        if (_excludedFamilies.TryGetValue(familyKey, out reason))
        {
            return true;
        }

        reason = ExclusionReason.None;
        return false;
    }

    public bool IsBoardExcluded(int discs, ulong own, ulong opp, out ExclusionReason reason)
    {
        if (_excludedBoardsByDiscs.TryGetValue(discs, out Dictionary<BoardKey, ExclusionReason>? map))
        {
            BoardKey bk = BoardKey.Of(own, opp);
            if (map.TryGetValue(bk, out reason))
            {
                return true;
            }

            // Pass continuation check ONLY when one side must pass to the other (never exchange sides as a geometric symmetry!).
            ulong ownLegal = Bitboards.LegalMoves(own, opp);
            ulong oppLegal = Bitboards.LegalMoves(opp, own);
            if ((ownLegal == 0 && oppLegal != 0) || (ownLegal != 0 && oppLegal == 0))
            {
                BoardKey passKey = BoardKey.Of(opp, own);
                if (map.ContainsKey(passKey))
                {
                    reason = ExclusionReason.PassContinuationTransposition;
                    return true;
                }
            }
        }

        reason = ExclusionReason.None;
        return false;
    }

    public bool IsSiblingGroupExcluded(
        int childDiscs,
        ulong parentOwn,
        ulong parentOpp,
        ReadOnlySpan<LabeledSample> children,
        out ExclusionReason reason)
    {
        ReadOnlySpan<ulong> owns = [parentOwn];
        ReadOnlySpan<ulong> opps = [parentOpp];
        return IsSiblingGroupExcluded(childDiscs, owns, opps, children, out reason);
    }

    public bool IsSiblingGroupExcluded(
        int childDiscs,
        ReadOnlySpan<ulong> candidateParentOwns,
        ReadOnlySpan<ulong> candidateParentOpps,
        ReadOnlySpan<LabeledSample> children,
        out ExclusionReason reason)
    {
        int parentDiscs = childDiscs - 1;
        int parentCount = Math.Min(candidateParentOwns.Length, candidateParentOpps.Length);
        for (int p = 0; p < parentCount; p++)
        {
            if (IsBoardExcluded(parentDiscs, candidateParentOwns[p], candidateParentOpps[p], out ExclusionReason pReason))
            {
                reason = pReason == ExclusionReason.PassContinuationTransposition
                    ? ExclusionReason.SiblingParentPassContinuationTransposition
                    : ExclusionReason.SiblingParentTransposition;
                return true;
            }
        }

        for (int i = 0; i < children.Length; i++)
        {
            if (IsBoardExcluded(childDiscs, children[i].Own, children[i].Opponent, out ExclusionReason cReason))
            {
                reason = cReason == ExclusionReason.PassContinuationTransposition
                    ? ExclusionReason.SiblingChildPassContinuationTransposition
                    : ExclusionReason.SiblingChildTransposition;
                return true;
            }
        }

        reason = ExclusionReason.None;
        return false;
    }
}

/// <summary>
/// Custodian-side builder for <see cref="AttestedBlindExclusionService"/>.
/// Enforces asymmetric role protection ("never drop an evaluation case to rescue Train"), side-relative D4
/// canonicalization without exchanging sides, pass-continuation expansion, and protected panel + 1-ply child expansion.
/// </summary>
internal sealed class CustodianBlindExclusionBuilder
{
    private readonly RestrictedStreamPurpose _targetPurpose;
    private readonly FamilyRole _allowedRole;
    private readonly FamilyPartitionManifest _manifest;
    private readonly MpcExposedPartition? _mpcPartition;
    private readonly Dictionary<BoardKey, ExclusionReason> _excludedFamilies = new();
    private readonly Dictionary<int, Dictionary<BoardKey, ExclusionReason>> _excludedBoardsByDiscs = new();
    private readonly HashSet<string> _categories = new(StringComparer.Ordinal);
    private int _passContinuationCount;
    private bool _markedProtectedRoles;
    private bool _markedCrossRoleEval;
    private bool _markedProtectedPanelsAndChild1;
    private bool _markedDisjointMpcOppositeHalf;

    public CustodianBlindExclusionBuilder(
        RestrictedStreamPurpose targetPurpose,
        FamilyPartitionManifest manifest,
        MpcExposedPartition? mpcPartition = null)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        _targetPurpose = targetPurpose;
        _allowedRole = RestrictedReaderPolicy.AllowedRoleFor(targetPurpose);
        _manifest = manifest;
        _mpcPartition = mpcPartition;

        if (RestrictedReaderPolicy.IsMpcPurpose(targetPurpose))
        {
            if (mpcPartition is null)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.DisjointPartitionViolation,
                    $"{targetPurpose} requires a verified MpcExposedPartition.");
            }

            if (!string.Equals(mpcPartition.ManifestSha256Hex, manifest.Sha256Hex, StringComparison.OrdinalIgnoreCase))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.ManifestDigestMismatch,
                    "MpcExposedPartition manifest SHA-256 does not match the FamilyPartitionManifest.");
            }
        }
        else if (mpcPartition is not null)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.DisjointPartitionViolation,
                $"MpcExposedPartition must only be supplied for MPC_EXPOSED purposes, not {targetPurpose}.");
        }

        // Automatically exclude every family whose manifest role != _allowedRole.
        foreach (FamilyManifestEntry entry in manifest.Entries)
        {
            if (entry.Role != _allowedRole)
            {
                _excludedFamilies[entry.Key] = ExclusionReason.NonPermittedRoleFamily;
            }
        }

        _categories.Add("NON_PERMITTED_ROLES");
        _markedProtectedRoles = true;

        if (_mpcPartition is not null)
        {
            foreach (BoardKey oppositeFk in _mpcPartition.OppositeHalfFamiliesFor(targetPurpose))
            {
                _excludedFamilies[oppositeFk] = ExclusionReason.DisjointMpcHalfExclusion;
            }

            _categories.Add("DISJOINT_MPC_OPPOSITE_HALF");
            _markedDisjointMpcOppositeHalf = true;
        }
    }

    /// <summary>Marks that custodian verified and loaded all protected-panel starts and 1-ply children (even if 0 for a tiny synthetic set).</summary>
    public CustodianBlindExclusionBuilder AttestProtectedPanelsAudited()
    {
        _markedProtectedPanelsAndChild1 = true;
        _categories.Add("PROTECTED_PANEL_STARTS_AND_CHILD1");
        return this;
    }

    /// <summary>Marks that custodian verified and loaded all cross-role evaluation boards for TRAIN_CORE isolation.</summary>
    public CustodianBlindExclusionBuilder AttestCrossRoleEvalAudited()
    {
        _markedCrossRoleEval = true;
        _categories.Add("CROSS_ROLE_EVAL_BOARDS");
        return this;
    }

    /// <summary>
    /// Registers an excluded board from <paramref name="sourceRole"/>.
    /// Enforces asymmetric protection: evaluation purposes REJECT adding <see cref="FamilyRole.TrainCore"/> boards
    /// so an evaluation case is never dropped to rescue Train.
    /// </summary>
    public CustodianBlindExclusionBuilder AddExcludedBoard(
        FamilyRole sourceRole,
        ulong own,
        ulong opp,
        bool isProtectedPanelStart = false,
        bool isProtectedPanelChild1 = false)
    {
        ValidateAsymmetricSourceRole(sourceRole);

        if ((own & opp) != 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                "Excluded board has overlapping own/opponent bitboards.");
        }

        ExclusionReason reason = isProtectedPanelStart
            ? ExclusionReason.ProtectedPanelStart
            : isProtectedPanelChild1
                ? ExclusionReason.ProtectedPanelChild1
                : ExclusionReason.CrossRoleBoardTransposition;

        AddBoardAndPassContinuation(own, opp, reason);

        if (isProtectedPanelStart || isProtectedPanelChild1)
        {
            _markedProtectedPanelsAndChild1 = true;
            _categories.Add("PROTECTED_PANEL_STARTS_AND_CHILD1");
        }

        if (sourceRole is FamilyRole.ValEarlyStop or FamilyRole.ValDevExact or FamilyRole.ValDevPlay)
        {
            _markedCrossRoleEval = true;
            _categories.Add("CROSS_ROLE_EVAL_BOARDS");
        }

        _categories.Add("ROLE_" + FamilyPartitionManifest.FormatRole(sourceRole));
        return this;
    }

    /// <summary>Registers a board belonging to the opposite disjoint half of MPC_EXPOSED.</summary>
    public CustodianBlindExclusionBuilder AddDisjointMpcOppositeHalfBoard(ulong own, ulong opp)
    {
        if (!RestrictedReaderPolicy.IsMpcPurpose(_targetPurpose))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.DisjointPartitionViolation,
                $"Opposite MPC half boards can only be added for MPC purposes, not {_targetPurpose}.");
        }

        if ((own & opp) != 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                "Excluded MPC board has overlapping own/opponent bitboards.");
        }

        AddBoardAndPassContinuation(own, opp, ExclusionReason.DisjointMpcHalfExclusion);
        _markedDisjointMpcOppositeHalf = true;
        _categories.Add("DISJOINT_MPC_OPPOSITE_HALF");
        return this;
    }

    /// <summary>
    /// Replays a protected panel start transcript and adds both the start board and all 1-ply legal children
    /// (plus pass continuations) to the blind exclusion set.
    /// </summary>
    public CustodianBlindExclusionBuilder AddProtectedPanelStartTranscript(FamilyRole sourceRole, string moves)
    {
        if (!RestrictedReaderPolicy.IsProtectedRole(sourceRole))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.WrongRole,
                $"Protected panel start transcript requires a protected role, got {FamilyPartitionManifest.FormatRole(sourceRole)}.");
        }

        if (!Provenance.TryCapturePly8Family(moves, out BoardKey famKey, out Board endBoard, out Player endPlayer))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.InvalidProvenance,
                "Failed to replay protected panel start transcript.");
        }

        if (!_manifest.TryGetEntry(famKey, out FamilyManifestEntry? entry) || entry.Role != sourceRole)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.RoleManifestMismatch,
                $"Protected panel start transcript family does not match expected role {FamilyPartitionManifest.FormatRole(sourceRole)}.");
        }

        ulong own = endBoard.Discs(endPlayer);
        ulong opp = endBoard.Discs(endPlayer.Opponent());
        AddExcludedBoard(sourceRole, own, opp, isProtectedPanelStart: true);

        ulong legal = Bitboards.LegalMoves(own, opp);
        while (legal != 0)
        {
            int sq = BitOperations.TrailingZeroCount(legal);
            legal &= legal - 1;
            ulong fl = Bitboards.Flips(own, opp, sq);
            AddExcludedBoard(sourceRole, opp ^ fl, own ^ fl ^ (1UL << sq), isProtectedPanelChild1: true);
        }

        return this;
    }

    public AttestedBlindExclusionService Seal(string custodianId, string attestationId)
    {
        if (string.IsNullOrWhiteSpace(custodianId) || string.IsNullOrWhiteSpace(attestationId))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                "Sealing a blind exclusion service requires non-empty custodianId and attestationId.");
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        string[] sortedCats = _categories.OrderBy(c => c, StringComparer.Ordinal).ToArray();
        hash.AppendData(Encoding.UTF8.GetBytes(
            $"BLIND_EXCL_V1\n{attestationId}\n{custodianId}\n{_targetPurpose}\n{_manifest.Sha256Hex.ToUpperInvariant()}\n{string.Join(',', sortedCats)}\nFAM\n"));

        Span<byte> keyBuf = stackalloc byte[17];
        foreach (KeyValuePair<BoardKey, ExclusionReason> kv in _excludedFamilies.OrderBy(x => x.Key))
        {
            BinaryPrimitives.WriteUInt64LittleEndian(keyBuf[0..], kv.Key.MinOwn);
            BinaryPrimitives.WriteUInt64LittleEndian(keyBuf[8..], kv.Key.MinOpp);
            keyBuf[16] = (byte)kv.Value;
            hash.AppendData(keyBuf);
        }

        hash.AppendData(Encoding.UTF8.GetBytes("\nBOARDS\n"));
        int totalBoards = 0;
        Span<byte> discBuf = stackalloc byte[4];
        foreach (int d in _excludedBoardsByDiscs.Keys.OrderBy(x => x))
        {
            BinaryPrimitives.WriteInt32LittleEndian(discBuf, d);
            hash.AppendData(discBuf);
            foreach (KeyValuePair<BoardKey, ExclusionReason> kv in _excludedBoardsByDiscs[d].OrderBy(x => x.Key))
            {
                BinaryPrimitives.WriteUInt64LittleEndian(keyBuf[0..], kv.Key.MinOwn);
                BinaryPrimitives.WriteUInt64LittleEndian(keyBuf[8..], kv.Key.MinOpp);
                keyBuf[16] = (byte)kv.Value;
                hash.AppendData(keyBuf);
                totalBoards++;
            }
        }

        string digest = Convert.ToHexString(hash.GetHashAndReset());
        var attestation = new BlindExclusionAttestation(
            AttestationId: attestationId,
            CustodianId: custodianId,
            TargetPurpose: _targetPurpose,
            ExclusionDigestSha256Hex: digest,
            ManifestSha256Hex: _manifest.Sha256Hex.ToUpperInvariant(),
            CoveredCategories: sortedCats,
            ExcludedFamilyCount: _excludedFamilies.Count,
            ExcludedBoardCount: totalBoards,
            ExcludedPassContinuationCount: _passContinuationCount,
            CoversProtectedRoles: _markedProtectedRoles,
            CoversCrossRoleEval: _markedCrossRoleEval,
            CoversProtectedPanelsAndChild1: _markedProtectedPanelsAndChild1,
            CoversDisjointMpcOppositeHalf: _markedDisjointMpcOppositeHalf);

        // Deep-copy tables so subsequent builder calls cannot mutate a sealed service.
        var famCopy = new Dictionary<BoardKey, ExclusionReason>(_excludedFamilies);
        var boardCopy = new Dictionary<int, Dictionary<BoardKey, ExclusionReason>>(_excludedBoardsByDiscs.Count);
        foreach (KeyValuePair<int, Dictionary<BoardKey, ExclusionReason>> kv in _excludedBoardsByDiscs)
        {
            boardCopy[kv.Key] = new Dictionary<BoardKey, ExclusionReason>(kv.Value);
        }

        return new AttestedBlindExclusionService(attestation, famCopy, boardCopy);
    }

    private void ValidateAsymmetricSourceRole(FamilyRole sourceRole)
    {
        if (sourceRole == _allowedRole)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.WrongRole,
                $"Cannot add target role {FamilyPartitionManifest.FormatRole(sourceRole)} into its own exclusion set (use AddDisjointMpcOppositeHalfBoard for disjoint MPC halves).");
        }

        // Never drop an evaluation case to rescue Train (or drop exposed dev to rescue EarlyStopping).
        if (_targetPurpose == RestrictedStreamPurpose.EarlyStopping && sourceRole == FamilyRole.TrainCore)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.WrongRole,
                "Forbidden asymmetric exclusion: VAL_EARLY_STOP may never exclude boards from TRAIN_CORE.");
        }

        if (RestrictedReaderPolicy.IsExposedDevPurpose(_targetPurpose)
            && sourceRole is FamilyRole.TrainCore or FamilyRole.ValEarlyStop)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.WrongRole,
                $"Forbidden asymmetric exclusion: {_targetPurpose} may never exclude boards from {FamilyPartitionManifest.FormatRole(sourceRole)}.");
        }

        if (RestrictedReaderPolicy.IsMpcPurpose(_targetPurpose)
            && sourceRole is FamilyRole.TrainCore or FamilyRole.ValEarlyStop or FamilyRole.ValDevExact or FamilyRole.ValDevPlay)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.WrongRole,
                $"Forbidden asymmetric exclusion: {_targetPurpose} may never exclude boards from lower-tier {FamilyPartitionManifest.FormatRole(sourceRole)}.");
        }
    }

    private void AddBoardAndPassContinuation(ulong own, ulong opp, ExclusionReason reason)
    {
        int d = BitOperations.PopCount(own | opp);
        if (!_excludedBoardsByDiscs.TryGetValue(d, out Dictionary<BoardKey, ExclusionReason>? map))
        {
            map = new Dictionary<BoardKey, ExclusionReason>();
            _excludedBoardsByDiscs[d] = map;
        }

        BoardKey bk = BoardKey.Of(own, opp);
        if (!map.ContainsKey(bk))
        {
            map[bk] = reason;
        }

        // Add pass continuation ONLY when one side has 0 legal moves and the other has >=1 legal move.
        // Never treat (opp, own) as a geometric D4 symmetry when both sides have legal moves!
        ulong ownLegal = Bitboards.LegalMoves(own, opp);
        ulong oppLegal = Bitboards.LegalMoves(opp, own);
        if ((ownLegal == 0 && oppLegal != 0) || (ownLegal != 0 && oppLegal == 0))
        {
            BoardKey passKey = BoardKey.Of(opp, own);
            if (!map.ContainsKey(passKey))
            {
                map[passKey] = ExclusionReason.PassContinuationTransposition;
                _passContinuationCount++;
            }
        }
    }
}
