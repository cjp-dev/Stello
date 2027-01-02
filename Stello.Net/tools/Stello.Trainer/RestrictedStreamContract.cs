using System.Globalization;
using Stello.BookTool;

namespace Stello.Trainer;

/// <summary>
/// Single-purpose restricted stream roles permitted under the CTL-04 admission contract.
/// Every reader MUST bind to exactly one purpose; mixed or implicit readers are forbidden.
/// </summary>
internal enum RestrictedStreamPurpose
{
    TrainFitOrAcquisition,
    EarlyStopping,
    ExposedDevExactDecision,
    ExposedDevPlayDecision,
    MpcExposedFit,
    MpcExposedAudit,
}

internal enum ShardFormat
{
    Bin,
    Lab,
    Sib,
}

internal enum SentinelExactPolicy
{
    /// <summary>Default strict mode: reject any midgame-sentinel ExactEndgame (<c>AchievedDepth &lt; 64 - D</c>).</summary>
    FailClosed,

    /// <summary>Quarantine invalid scalar rows or whole sibling groups (for remediating historical SP05 rows in CTL-04).</summary>
    QuarantineRowOrWholeGroup,
}

internal enum AmbiguousParentPolicy
{
    /// <summary>Default strict mode: fail closed on any sibling group with non-unique inverse parent reconstruction.</summary>
    FailClosed,

    /// <summary>Quarantine mathematically ambiguous (>1 inverse parent) sibling groups while still failing on corrupt groups.</summary>
    QuarantineWholeGroup,
}

/// <summary>Typed fail-closed fault codes enforced by the CTL-04 restricted stream reader and policy layer.</summary>
internal enum StreamFaultCode
{
    MixedOrImplicitReaderRejected,
    ProtectedRoleRequested,
    ExclusionsDisabledOrMissing,
    AttestationInvalid,
    ManifestDigestMismatch,
    DisjointPartitionViolation,
    UnprovedCsvRejected,
    MissingShard,
    ExtraShard,
    ShardDigestMismatch,
    SidecarDigestMismatch,
    TruncatedTail,
    SidecarCountMismatch,
    EqualLengthSidecarSwap,
    EmptyRequiredCell,
    WrongSide,
    WrongRole,
    RoleManifestMismatch,
    ChildTransposition,
    IncompleteLegalMoveSet,
    DuplicateChildSquare,
    InvalidSiblingGroup,
    AmbiguousParent,
    ConflictingExacts,
    InvalidLabel,
    InvalidProvenance,
    PrePly8Rejected,
    UnaccountedRows,
}

/// <summary>
/// Blind-safe fail-closed exception raised whenever a stream input, sidecar, role, exclusion, or access request
/// violates the CTL-04 admission contract. Never embeds protected board keys, family keys, or raw private paths.
/// </summary>
internal sealed class StreamContractViolationException : Exception
{
    public StreamContractViolationException(StreamFaultCode faultCode, string message, string? relativeFile = null)
        : base($"[{faultCode}] {message}")
    {
        FaultCode = faultCode;
        RelativeFile = relativeFile;
    }

    public StreamFaultCode FaultCode { get; }
    public string? RelativeFile { get; }
}

/// <summary>Expected flat shard entry attested by the custodian (both data file and 1-to-1 .prov sidecar).</summary>
internal sealed record ExpectedShardSpec(
    string RelativePath,
    ShardFormat Format,
    string Prefix,
    Split ExpectedSplit,
    int Discs,
    long ExpectedRecords,
    long ExpectedGroups,
    string DataSha256Hex,
    string ProvSha256Hex);

/// <summary>Prespecified required (prefix, D, role, format) cell that must retain positive eligible accepted volume.</summary>
internal sealed record RequiredCellSpec(
    string Prefix,
    int Discs,
    FamilyRole Role,
    ShardFormat Format,
    long MinAcceptedCount = 1);

/// <summary>
/// Immutable custodian attestation binding one single-purpose restricted view to its exact manifest digest,
/// blind exclusion digest, flat shard inventory, required non-empty cells, and optional disjoint MPC partition.
/// </summary>
internal sealed record RestrictedStreamAttestation(
    string AttestationId,
    string CustodianId,
    RestrictedStreamPurpose Purpose,
    string ManifestSha256Hex,
    string ExclusionDigestSha256Hex,
    IReadOnlyList<ExpectedShardSpec> ExpectedShards,
    IReadOnlyList<RequiredCellSpec> RequiredCells,
    string? MpcPartitionSha256Hex = null,
    bool RequirePostPly8Only = true,
    SentinelExactPolicy SentinelExactMode = SentinelExactPolicy.FailClosed,
    AmbiguousParentPolicy AmbiguousParentMode = AmbiguousParentPolicy.FailClosed,
    bool DisableExclusionsRequested = false,
    bool AllowExtraFilesRequested = false);

/// <summary>
/// Central CTL-04 access-control policy enforcing strict role separation, rejecting mixed or implicit readers,
/// rejecting disabling/removing exclusions, and blocking unproved CSV or protected-split routes.
/// </summary>
internal static class RestrictedReaderPolicy
{
    public static FamilyRole AllowedRoleFor(RestrictedStreamPurpose purpose) => purpose switch
    {
        RestrictedStreamPurpose.TrainFitOrAcquisition => FamilyRole.TrainCore,
        RestrictedStreamPurpose.EarlyStopping => FamilyRole.ValEarlyStop,
        RestrictedStreamPurpose.ExposedDevExactDecision => FamilyRole.ValDevExact,
        RestrictedStreamPurpose.ExposedDevPlayDecision => FamilyRole.ValDevPlay,
        RestrictedStreamPurpose.MpcExposedFit => FamilyRole.MpcExposed,
        RestrictedStreamPurpose.MpcExposedAudit => FamilyRole.MpcExposed,
        _ => throw new StreamContractViolationException(
            StreamFaultCode.MixedOrImplicitReaderRejected,
            $"Unsupported restricted stream purpose '{purpose}'."),
    };

    public static Split ExpectedSplitFor(RestrictedStreamPurpose purpose) => purpose switch
    {
        RestrictedStreamPurpose.TrainFitOrAcquisition => Split.Train,
        RestrictedStreamPurpose.EarlyStopping => Split.Validation,
        RestrictedStreamPurpose.ExposedDevExactDecision => Split.Validation,
        RestrictedStreamPurpose.ExposedDevPlayDecision => Split.Validation,
        RestrictedStreamPurpose.MpcExposedFit => Split.Mpc,
        RestrictedStreamPurpose.MpcExposedAudit => Split.Mpc,
        _ => throw new StreamContractViolationException(
            StreamFaultCode.MixedOrImplicitReaderRejected,
            $"Unsupported restricted stream purpose '{purpose}'."),
    };

    public static bool IsMpcPurpose(RestrictedStreamPurpose purpose) =>
        purpose is RestrictedStreamPurpose.MpcExposedFit or RestrictedStreamPurpose.MpcExposedAudit;

    public static bool IsExposedDevPurpose(RestrictedStreamPurpose purpose) =>
        purpose is RestrictedStreamPurpose.ExposedDevExactDecision or RestrictedStreamPurpose.ExposedDevPlayDecision;

    public static bool IsProtectedRole(FamilyRole role) => role switch
    {
        FamilyRole.TestSealed => true,
        FamilyRole.MpcSp05Confirm or FamilyRole.MpcSp06Confirm or FamilyRole.Mpc05bConfirm => true,
        FamilyRole.TrainExclBook or FamilyRole.ValExclBook => true,
        _ when FamilyPartitionManifest.IsReserveRole(role) => true,
        _ => false,
    };

    /// <summary>
    /// Enforces strict 1-to-1 purpose-to-role separation: rejects empty/implicit role lists, mixed multi-role
    /// lists, any protected role, and any role not matching the single role authorized for <paramref name="purpose"/>.
    /// </summary>
    public static FamilyRole ValidateRoleRequest(
        RestrictedStreamPurpose purpose,
        IReadOnlyCollection<FamilyRole>? requestedRoles)
    {
        if (requestedRoles is null || requestedRoles.Count == 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.MixedOrImplicitReaderRejected,
                $"Implicit or empty role list is forbidden for restricted purpose {purpose}.");
        }

        foreach (FamilyRole r in requestedRoles)
        {
            if (IsProtectedRole(r))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.ProtectedRoleRequested,
                    $"Protected role {FamilyPartitionManifest.FormatRole(r)} is forbidden in restricted reader (purpose={purpose}).");
            }
        }

        var distinct = new HashSet<FamilyRole>(requestedRoles);
        if (distinct.Count > 1)
        {
            string joined = string.Join(',', distinct.OrderBy(x => (int)x).Select(FamilyPartitionManifest.FormatRole));
            throw new StreamContractViolationException(
                StreamFaultCode.MixedOrImplicitReaderRejected,
                $"Mixed multi-role reader [{joined}] is forbidden (purpose={purpose}).");
        }

        FamilyRole only = distinct.First();
        FamilyRole required = AllowedRoleFor(purpose);
        if (only != required)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.WrongRole,
                $"Role {FamilyPartitionManifest.FormatRole(only)} is not permitted for purpose {purpose} (expected {FamilyPartitionManifest.FormatRole(required)}).");
        }

        return only;
    }

    /// <summary>
    /// Rejects unproved CSV files (e.g. <c>mpc --fit &lt;csv&gt;</c> without custodian attestation binding lineage).
    /// </summary>
    public static void RejectUnprovedCsv(string? csvPath, RestrictedStreamAttestation? attestation)
    {
        if (string.IsNullOrWhiteSpace(csvPath))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                "CSV path is missing or empty.");
        }

        if (attestation is null || string.IsNullOrWhiteSpace(attestation.AttestationId) || string.IsNullOrWhiteSpace(attestation.ManifestSha256Hex))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnprovedCsvRejected,
                "Unproved CSV input is forbidden under CTL-04 without a custodian-attested lineage manifest.");
        }

        throw new StreamContractViolationException(
            StreamFaultCode.UnprovedCsvRejected,
            "Direct CSV shortcut is forbidden under CTL-04 restricted mode; replay verified binary rows with original-index provenance.");
    }

    /// <summary>
    /// Rejects banned legacy, mixed, implicit, protected-split, or exclusion-disabling CLI invocations under CTL-04.
    /// </summary>
    public static void ValidateCommandAccess(string commandName, Options options)
    {
        if (string.IsNullOrWhiteSpace(commandName))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.MixedOrImplicitReaderRejected,
                "Empty command name is forbidden.");
        }

        string cmd = commandName.Trim().ToLowerInvariant();

        // Global ban on attempting to remove/disable exclusions on any command.
        if (IsExplicitlyDisabled(options.Text("exclude-splits"))
            || IsExplicitlyEnabled(options.Text("disable-exclusions"))
            || IsExplicitlyEnabled(options.Text("no-exclusions")))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ExclusionsDisabledOrMissing,
                $"Command '{cmd}' attempted to disable or remove exclusions, which is forbidden.");
        }

        switch (cmd)
        {
            case "report":
                throw new StreamContractViolationException(
                    StreamFaultCode.MixedOrImplicitReaderRejected,
                    "'report' reads Split.Test directly and is forbidden as a development route.");

            case "regret-set-v6":
                throw new StreamContractViolationException(
                    StreamFaultCode.ProtectedRoleRequested,
                    "'regret-set-v6' reads Split.Test and is forbidden as a development route.");

            case "eval-regret":
                if (options.Text("lab-test") is not null)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.ProtectedRoleRequested,
                        "'eval-regret --lab-test' reads Split.Test and is forbidden.");
                }

                string? sib = options.Text("regret-sib");
                string? midExact = options.Text("mid-exact");
                if (sib is null && midExact is null)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.MixedOrImplicitReaderRejected,
                        "'eval-regret' without explicit exposed development input is forbidden (no implicit test-regret-v6.sib fallback).");
                }

                if (sib is not null && sib.Contains("test-regret", StringComparison.OrdinalIgnoreCase))
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.ProtectedRoleRequested,
                        "'eval-regret' may not read Test-derived regret sets.");
                }

                break;

            case "mpc":
            case "mpc-end":
                if (options.Text("fit") is { } fitCsv)
                {
                    string? fitProof = options.Text("fit-proof");
                    if (string.IsNullOrWhiteSpace(fitProof))
                    {
                        RejectUnprovedCsv(fitCsv, attestation: null);
                    }

                    MpcJoinVerification.VerifyAttestedCsvForFit(fitCsv, fitProof, cmd, cmd == "mpc-end" ? 2 : 1);
                    break;
                }

                string? splitArg = options.Text("split");
                if (string.IsNullOrWhiteSpace(splitArg))
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.MixedOrImplicitReaderRejected,
                        $"'{cmd}' requires explicit --split mpc (implicit split is forbidden).");
                }

                if (splitArg.Equals("test", StringComparison.OrdinalIgnoreCase))
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.ProtectedRoleRequested,
                        $"'{cmd} --split test' is forbidden.");
                }

                if (!splitArg.Equals("mpc", StringComparison.OrdinalIgnoreCase))
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.MixedOrImplicitReaderRejected,
                        $"'{cmd}' requires --split mpc, got '{splitArg}'.");
                }

                if (string.IsNullOrWhiteSpace(options.Text("family-manifest")))
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.MixedOrImplicitReaderRejected,
                        $"'{cmd}' requires explicit --family-manifest.");
                }

                string? rolesArg = options.Text("allowed-roles");
                if (string.IsNullOrWhiteSpace(rolesArg))
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.MixedOrImplicitReaderRejected,
                        $"'{cmd}' requires explicit --allowed-roles MPC_EXPOSED (mixed Split.Mpc roles are forbidden).");
                }

                FamilyRole[] parsedRoles;
                try
                {
                    parsedRoles = rolesArg
                        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .Select(FamilyPartitionManifest.ParseRole)
                        .ToArray();
                }
                catch (ArgumentException ex)
                {
                    throw new StreamContractViolationException(StreamFaultCode.WrongRole, ex.Message);
                }

                ValidateRoleRequest(RestrictedStreamPurpose.MpcExposedFit, parsedRoles);
                break;

            case "train":
                if (string.IsNullOrWhiteSpace(options.Text("data")) && string.IsNullOrWhiteSpace(options.Text("lab-data")))
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.MixedOrImplicitReaderRejected,
                        "'train' requires explicit attested data path (implicit Training data/ default is forbidden).");
                }

                if (string.IsNullOrWhiteSpace(options.Text("exclude-boards"))
                    && !IsExplicitlyEnabled(options.Text("exclude-splits")))
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.ExclusionsDisabledOrMissing,
                        "'train' requires active exclusions; omitting exclusions is forbidden.");
                }

                break;

            case "relabel-a1":
            case "selfplay-a1":
                if (string.IsNullOrWhiteSpace(options.Text("data")))
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.MixedOrImplicitReaderRejected,
                        $"'{cmd}' requires explicit --data (implicit Training data/ default is forbidden).");
                }

                if (string.IsNullOrWhiteSpace(options.Text("family-manifest")))
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.MixedOrImplicitReaderRejected,
                        $"'{cmd}' requires explicit --family-manifest.");
                }

                if (options.Text("test-per-discs") is { } tpd
                    && int.TryParse(tpd, NumberStyles.Integer, CultureInfo.InvariantCulture, out int testCount)
                    && testCount > 0)
                {
                    throw new StreamContractViolationException(
                        StreamFaultCode.ProtectedRoleRequested,
                        $"'{cmd}' with --test-per-discs > 0 is forbidden.");
                }

                break;
        }
    }

    private static bool IsExplicitlyDisabled(string? text) =>
        text is not null && text.Trim().ToLowerInvariant() is "off" or "false" or "0" or "none" or "disabled";

    private static bool IsExplicitlyEnabled(string? text) =>
        text is not null && text.Trim().ToLowerInvariant() is "on" or "true" or "1" or "auto" or "test,mpc";
}
