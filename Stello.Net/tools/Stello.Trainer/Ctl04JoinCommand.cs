using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Stello.BookTool;
using Stello.Engine;

namespace Stello.Trainer;

/// <summary>
/// Strictly synthetic-only boundary and fail-closed rehearsal command for CTL-04 / join (<c>ctl04-join</c>).
/// Operates exclusively inside an isolated temporary directory; performs ZERO reads from <c>Training data/</c>
/// or any protected panel/stream. Blocks unproved calibration prospectively without claiming past leakage.
/// </summary>
internal static class Ctl04JoinCommand
{
    internal sealed record JoinCaseRecord(
        string Id,
        string Category,
        string Kind,
        string ExpectedOutcome,
        string ActualOutcome,
        bool Passed,
        string Detail);

    internal sealed record JoinSuiteReport(
        string RunKind,
        string GeneratedUtc,
        double ElapsedSeconds,
        bool SyntheticInputsOnly,
        bool ClaimsPastLeakage,
        string PolicyNote,
        int TotalCases,
        int PositiveCases,
        int NegativeCases,
        int PassedCases,
        int FailedCases,
        int MissedDefects,
        IReadOnlyList<JoinCaseRecord> Cases);

    public static int Run(Options options)
    {
        options.Allow("json-out");
        string? jsonOut = options.Text("json-out");

        JoinSuiteReport report = ExecuteSyntheticSuite();

        Console.WriteLine(
            $"ctl04-join: {report.PassedCases}/{report.TotalCases} passed " +
            $"(positive={report.PositiveCases}, negative={report.NegativeCases}, failed={report.FailedCases}, missedDefects={report.MissedDefects}) " +
            $"in {report.ElapsedSeconds:0.00}s [synthetic_only={report.SyntheticInputsOnly}, claims_past_leakage={report.ClaimsPastLeakage}].");

        if (jsonOut is not null)
        {
            string fullOut = Path.GetFullPath(jsonOut);
            Directory.CreateDirectory(Path.GetDirectoryName(fullOut)!);
            File.WriteAllText(fullOut, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine($"ctl04-join: wrote synthetic report ({new FileInfo(fullOut).Length:N0} B).");
        }

        return report.FailedCases == 0 && report.MissedDefects == 0 ? 0 : 2;
    }

    internal static JoinSuiteReport ExecuteSyntheticSuite()
    {
        var sw = Stopwatch.StartNew();
        var cases = new List<JoinCaseRecord>();
        string root = Path.Combine(Path.GetTempPath(), "stello-ctl04-join-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            JoinSyntheticFixture fx = JoinSyntheticFixture.Build(root);

            void RecordPositive(string id, string category, Func<string> action)
            {
                try
                {
                    string detail = action();
                    cases.Add(new JoinCaseRecord(id, category, "positive", "ACCEPT", "ACCEPT", true, detail));
                }
                catch (Exception ex)
                {
                    cases.Add(new JoinCaseRecord(id, category, "positive", "ACCEPT", $"EXCEPTION:{ex.GetType().Name}", false, ex.Message));
                }
            }

            void RecordNegative(string id, string category, StreamFaultCode expectedCode, Action action)
            {
                try
                {
                    action();
                    cases.Add(new JoinCaseRecord(id, category, "negative", expectedCode.ToString(), "MISSED_GAP_ACCEPTED", false, "Planted defect was silently accepted."));
                }
                catch (StreamContractViolationException ex)
                {
                    bool ok = ex.FaultCode == expectedCode;
                    cases.Add(new JoinCaseRecord(id, category, "negative", expectedCode.ToString(), ex.FaultCode.ToString(), ok, ex.Message));
                }
                catch (Exception ex)
                {
                    cases.Add(new JoinCaseRecord(id, category, "negative", expectedCode.ToString(), $"WRONG_EX:{ex.GetType().Name}", false, ex.Message));
                }
            }

            // =========================================================================
            // 1. CLI ACCESS CONTROL & STRICT EXPLICIT OPTION ENFORCEMENT (mpc & mpc-end)
            // =========================================================================
            string dummyData = Path.Combine(root, "cli-dummy-data");
            Directory.CreateDirectory(dummyData);
            string dummyOut = Path.Combine(root, "cli-out.csv");

            RecordNegative("JOIN-CLI-01-MPC-IMPLICIT-NO-SPLIT", "cli_access", StreamFaultCode.MixedOrImplicitReaderRejected, () =>
                MpcCommand.Run(Options.Parse(["--data", dummyData, "--out", dummyOut, "--family-manifest", fx.ManifestPath, "--allowed-roles", "MPC_EXPOSED"])));

            RecordNegative("JOIN-CLI-02-MPC-END-IMPLICIT-NO-SPLIT", "cli_access", StreamFaultCode.MixedOrImplicitReaderRejected, () =>
                MpcCommand.RunEnd(Options.Parse(["--data", dummyData, "--out", dummyOut, "--family-manifest", fx.ManifestPath, "--allowed-roles", "MPC_EXPOSED"])));

            RecordNegative("JOIN-CLI-03-MPC-SPLIT-AUTO", "cli_access", StreamFaultCode.MixedOrImplicitReaderRejected, () =>
                MpcCommand.Run(Options.Parse(["--data", dummyData, "--out", dummyOut, "--split", "auto", "--family-manifest", fx.ManifestPath, "--allowed-roles", "MPC_EXPOSED"])));

            RecordNegative("JOIN-CLI-04-MPC-SPLIT-TEST", "cli_access", StreamFaultCode.ProtectedRoleRequested, () =>
                MpcCommand.Run(Options.Parse(["--data", dummyData, "--out", dummyOut, "--split", "test", "--family-manifest", fx.ManifestPath, "--allowed-roles", "MPC_EXPOSED"])));

            RecordNegative("JOIN-CLI-05-MPC-END-SPLIT-TEST", "cli_access", StreamFaultCode.ProtectedRoleRequested, () =>
                MpcCommand.RunEnd(Options.Parse(["--data", dummyData, "--out", dummyOut, "--split", "test", "--family-manifest", fx.ManifestPath, "--allowed-roles", "MPC_EXPOSED"])));

            RecordNegative("JOIN-CLI-06-MPC-IMPLICIT-NO-DATA", "cli_access", StreamFaultCode.MixedOrImplicitReaderRejected, () =>
                MpcCommand.Run(Options.Parse(["--out", dummyOut, "--split", "mpc", "--family-manifest", fx.ManifestPath, "--allowed-roles", "MPC_EXPOSED"])));

            RecordNegative("JOIN-CLI-07-MPC-IMPLICIT-NO-OUT", "cli_access", StreamFaultCode.MixedOrImplicitReaderRejected, () =>
                MpcCommand.Run(Options.Parse(["--data", dummyData, "--split", "mpc", "--family-manifest", fx.ManifestPath, "--allowed-roles", "MPC_EXPOSED"])));

            RecordNegative("JOIN-CLI-08-MPC-MISSING-MANIFEST", "cli_access", StreamFaultCode.MixedOrImplicitReaderRejected, () =>
                MpcCommand.Run(Options.Parse(["--data", dummyData, "--out", dummyOut, "--split", "mpc", "--allowed-roles", "MPC_EXPOSED"])));

            RecordNegative("JOIN-CLI-09-MPC-END-MISSING-MANIFEST", "cli_access", StreamFaultCode.MixedOrImplicitReaderRejected, () =>
                MpcCommand.RunEnd(Options.Parse(["--data", dummyData, "--out", dummyOut, "--split", "mpc", "--allowed-roles", "MPC_EXPOSED"])));

            RecordNegative("JOIN-CLI-10-MPC-MISSING-ALLOWED-ROLES", "cli_access", StreamFaultCode.MixedOrImplicitReaderRejected, () =>
                MpcCommand.Run(Options.Parse(["--data", dummyData, "--out", dummyOut, "--split", "mpc", "--family-manifest", fx.ManifestPath])));

            RecordNegative("JOIN-CLI-11-MPC-END-MISSING-ALLOWED-ROLES", "cli_access", StreamFaultCode.MixedOrImplicitReaderRejected, () =>
                MpcCommand.RunEnd(Options.Parse(["--data", dummyData, "--out", dummyOut, "--split", "mpc", "--family-manifest", fx.ManifestPath])));

            RecordNegative("JOIN-CLI-12-MPC-MIXED-EXPOSED-PLUS-CONFIRM", "cli_access", StreamFaultCode.ProtectedRoleRequested, () =>
                MpcCommand.Run(Options.Parse(["--data", dummyData, "--out", dummyOut, "--split", "mpc", "--family-manifest", fx.ManifestPath, "--allowed-roles", "MPC_EXPOSED,MPC_SP05_CONFIRM"])));

            RecordNegative("JOIN-CLI-13-MPC-CONFIRM-SP05-ONLY", "cli_access", StreamFaultCode.ProtectedRoleRequested, () =>
                MpcCommand.Run(Options.Parse(["--data", dummyData, "--out", dummyOut, "--split", "mpc", "--family-manifest", fx.ManifestPath, "--allowed-roles", "MPC_SP05_CONFIRM"])));

            RecordNegative("JOIN-CLI-14-MPC-CONFIRM-SP06-ONLY", "cli_access", StreamFaultCode.ProtectedRoleRequested, () =>
                MpcCommand.Run(Options.Parse(["--data", dummyData, "--out", dummyOut, "--split", "mpc", "--family-manifest", fx.ManifestPath, "--allowed-roles", "MPC_SP06_CONFIRM"])));

            RecordNegative("JOIN-CLI-15-MPC-CONFIRM-05B-ONLY", "cli_access", StreamFaultCode.ProtectedRoleRequested, () =>
                MpcCommand.Run(Options.Parse(["--data", dummyData, "--out", dummyOut, "--split", "mpc", "--family-manifest", fx.ManifestPath, "--allowed-roles", "MPC_05B_CONFIRM"])));

            RecordNegative("JOIN-CLI-16-MPC-TEST-SEALED-ROLE", "cli_access", StreamFaultCode.ProtectedRoleRequested, () =>
                MpcCommand.Run(Options.Parse(["--data", dummyData, "--out", dummyOut, "--split", "mpc", "--family-manifest", fx.ManifestPath, "--allowed-roles", "TEST_SEALED"])));

            RecordNegative("JOIN-CLI-17-MPC-RESERVE-ROLE", "cli_access", StreamFaultCode.ProtectedRoleRequested, () =>
                MpcCommand.Run(Options.Parse(["--data", dummyData, "--out", dummyOut, "--split", "mpc", "--family-manifest", fx.ManifestPath, "--allowed-roles", "RES_SP05_PRIMARY"])));

            RecordNegative("JOIN-CLI-18-MPC-MIXED-NONPROTECTED-ROLES", "cli_access", StreamFaultCode.MixedOrImplicitReaderRejected, () =>
                MpcCommand.Run(Options.Parse(["--data", dummyData, "--out", dummyOut, "--split", "mpc", "--family-manifest", fx.ManifestPath, "--allowed-roles", "MPC_EXPOSED,TRAIN_CORE"])));

            RecordNegative("JOIN-CLI-19-MPC-NON-MPC-ROLE-TRAIN", "cli_access", StreamFaultCode.WrongRole, () =>
                MpcCommand.Run(Options.Parse(["--data", dummyData, "--out", dummyOut, "--split", "mpc", "--family-manifest", fx.ManifestPath, "--allowed-roles", "TRAIN_CORE"])));

            RecordNegative("JOIN-CLI-20-MPC-DISABLE-EXCLUSIONS", "cli_access", StreamFaultCode.ExclusionsDisabledOrMissing, () =>
                MpcCommand.Run(Options.Parse(["--data", dummyData, "--out", dummyOut, "--split", "mpc", "--family-manifest", fx.ManifestPath, "--allowed-roles", "MPC_EXPOSED", "--disable-exclusions", "on"])));

            RecordNegative("JOIN-CLI-21-MPC-PRE-PLY8-REJECTED", "cli_access", StreamFaultCode.PrePly8Rejected, () =>
                MpcCommand.Run(Options.Parse(["--data", dummyData, "--out", dummyOut, "--split", "mpc", "--family-manifest", fx.ManifestPath, "--allowed-roles", "MPC_EXPOSED", "--from", "10", "--to", "14"])));

            RecordPositive("JOIN-CLI-22-INCOMPLETE-CLI-MANIFEST-FAILS-CLOSED", "cli_access", () =>
            {
                bool threw = false;
                try
                {
                    MpcCommand.Run(Options.Parse(["--data", dummyData, "--out", dummyOut, "--split", "mpc", "--family-manifest", fx.ManifestPath, "--allowed-roles", "MPC_EXPOSED", "--from", "20", "--to", "20"]));
                }
                catch (InvalidDataException)
                {
                    threw = true;
                }

                if (!threw)
                {
                    throw new InvalidOperationException("CLI MpcCommand.Run accepted an incomplete synthetic manifest (<67,245 entries).");
                }

                return "incomplete manifest rejected fail-closed on CLI (requireComplete=true)";
            });

            // =========================================================================
            // 2. BOUNDARY TESTS: ALTERNATING & BLOCKED ROLES BELOW / AT / ABOVE 500,000
            //    EXPLICITLY INCLUDING 500,002 WHERE BUGGY i=250,000 SELECTS BOARD 250,001
            // =========================================================================
            RecordPositive("JOIN-BND-01-BELOW-500K-ALTERNATING", "boundary_below_500k", () =>
                fx.RunBoundaryCase(root, "bnd-below-alt", discs: 20, totalRows: 10_000, perDiscs: 250,
                    roleAt: j => (j % 4) switch { 0 => FamilyRole.MpcExposed, 1 => FamilyRole.MpcSp05Confirm, 2 => FamilyRole.MpcSp06Confirm, _ => FamilyRole.Mpc05bConfirm },
                    expectedEligible: 2_500, expectedLegacyIndexMismatches: 0));

            RecordPositive("JOIN-BND-02-BELOW-500K-BLOCKED", "boundary_below_500k", () =>
                fx.RunBoundaryCase(root, "bnd-below-blk", discs: 20, totalRows: 10_000, perDiscs: 250,
                    roleAt: j => j < 5_000 ? FamilyRole.MpcSp05Confirm : FamilyRole.MpcExposed,
                    expectedEligible: 5_000, expectedLegacyIndexMismatches: 0,
                    expectedMinIndex: 5_000, expectedMaxIndex: 9_999));

            RecordPositive("JOIN-BND-03-AT-500K-ALTERNATING", "boundary_at_500k", () =>
                fx.RunBoundaryCase(root, "bnd-at-alt", discs: 20, totalRows: 500_000, perDiscs: 1_000,
                    roleAt: j => (j & 1) == 0 ? FamilyRole.MpcExposed : FamilyRole.MpcSp05Confirm,
                    expectedEligible: 250_000, expectedLegacyIndexMismatches: 0));

            RecordPositive("JOIN-BND-04-AT-500K-BLOCKED", "boundary_at_500k", () =>
                fx.RunBoundaryCase(root, "bnd-at-blk", discs: 20, totalRows: 500_000, perDiscs: 1_000,
                    roleAt: j => j < 250_000 ? FamilyRole.MpcSp05Confirm : FamilyRole.MpcExposed,
                    expectedEligible: 250_000, expectedLegacyIndexMismatches: 0,
                    expectedMinIndex: 250_000, expectedMaxIndex: 499_999));

            RecordPositive("JOIN-BND-05-500001-TAIL-EXPOSED-PAST-CAP", "boundary_above_500k", () =>
            {
                // R05-M exact 500,001 edge: legacy cap=500,000 has 0 mismatches on 0..499,999 but silently DROPS index 500,000!
                long legacyLast = MpcJoinVerification.ComputeLegacyBuggyStridedIndex(499_999, 500_001, 500_000);
                if (legacyLast != 499_999)
                {
                    throw new InvalidOperationException($"Expected legacy index(499999, 500001) == 499999, got {legacyLast}.");
                }

                return fx.RunBoundaryCase(root, "bnd-500001-tail", discs: 20, totalRows: 500_001, perDiscs: 10,
                    roleAt: j => j == 500_000 ? FamilyRole.MpcExposed : FamilyRole.MpcSp05Confirm,
                    expectedEligible: 1, expectedLegacyIndexMismatches: 0,
                    expectedMinIndex: 500_000, expectedMaxIndex: 500_000,
                    mustIncludeOrigIndex: 500_000);
            });

            RecordPositive("JOIN-BND-06-500002-ALTERNATING-SENTINEL-250000-VS-250001", "boundary_500002", () =>
            {
                // R05-M exact canonical boundary: N = 500,002 rows, alternating MPC_EXPOSED / MPC_SP05_CONFIRM.
                // Verify exact legacy bug arithmetic: i = 250,000 selects board j = 250,001 (confirm!) paired with prov[250,000] (exposed!).
                long legacyBefore = MpcJoinVerification.ComputeLegacyBuggyStridedIndex(249_999, 500_002, 500_000);
                long legacyAt250k = MpcJoinVerification.ComputeLegacyBuggyStridedIndex(250_000, 500_002, 500_000);
                if (legacyBefore != 249_999 || legacyAt250k != 250_001)
                {
                    throw new InvalidOperationException($"Legacy formula mismatch: i=249999->{legacyBefore}, i=250000->{legacyAt250k}.");
                }

                // With eligible=250,001 (indices 0,2,4,...,500000), index 250,000 is eligible slot k=125,000.
                // perDiscs=1,000 => step=floor(250,001/1,000)=250 => k=125,000 (500 * 250) is DIRECTLY selected and inspected!
                return fx.RunBoundaryCase(root, "bnd-500002-alt", discs: 20, totalRows: 500_002, perDiscs: 1_000,
                    roleAt: j => (j & 1) == 0 ? FamilyRole.MpcExposed : FamilyRole.MpcSp05Confirm,
                    expectedEligible: 250_001, expectedLegacyIndexMismatches: 250_000,
                    sentinelExposedIndex: 250_000, sentinelConfirmIndex: 250_001,
                    mustIncludeOrigIndex: 250_000);
            });

            RecordPositive("JOIN-BND-07-500002-BLOCKED-BOUNDARY-250000-VS-250001", "boundary_500002", () =>
            {
                // Blocked roles with transition RIGHT between 250,000 (MPC_EXPOSED) and 250,001 (MPC_SP05_CONFIRM).
                // Legacy bug at i=250,000 pairs exposed prov[250,000] with confirm board j=250,001!
                // Selecting all 250,001 eligible rows (step=1) reconciles every index 0..250,000 including exact boundary 250,000!
                return fx.RunBoundaryCase(root, "bnd-500002-blk", discs: 20, totalRows: 500_002, perDiscs: 250_001,
                    roleAt: j => j <= 250_000 ? FamilyRole.MpcExposed : FamilyRole.MpcSp05Confirm,
                    expectedEligible: 250_001, expectedLegacyIndexMismatches: 250_000,
                    expectedMinIndex: 0, expectedMaxIndex: 250_000,
                    sentinelExposedIndex: 250_000, sentinelConfirmIndex: 250_001,
                    mustIncludeOrigIndex: 250_000);
            });

            RecordPositive("JOIN-BND-08-ABOVE-500K-BLOCKED-CONFIRM-FIRST-EXPOSED-TAIL", "boundary_above_500k", () =>
                // 510,000 confirmation rows followed by 10,000 exposed rows (all past the old 500k cap!).
                fx.RunBoundaryCase(root, "bnd-520k-blk-tail", discs: 20, totalRows: 520_000, perDiscs: 500,
                    roleAt: j => j < 510_000
                        ? (j % 3) switch { 0 => FamilyRole.MpcSp05Confirm, 1 => FamilyRole.MpcSp06Confirm, _ => FamilyRole.Mpc05bConfirm }
                        : FamilyRole.MpcExposed,
                    expectedEligible: 10_000, expectedLegacyIndexMismatches: MpcJoinVerification.CountLegacyBuggyIndexMismatches(520_000),
                    expectedMinIndex: 510_000, expectedMaxIndex: 519_999));

            RecordPositive("JOIN-BND-09-ABOVE-500K-600K-4ROLE-ALTERNATING", "boundary_above_500k", () =>
                fx.RunBoundaryCase(root, "bnd-600k-alt4", discs: 20, totalRows: 600_000, perDiscs: 1_500,
                    roleAt: j => (j % 4) switch { 0 => FamilyRole.MpcExposed, 1 => FamilyRole.MpcSp05Confirm, 2 => FamilyRole.MpcSp06Confirm, _ => FamilyRole.Mpc05bConfirm },
                    expectedEligible: 150_000, expectedLegacyIndexMismatches: MpcJoinVerification.CountLegacyBuggyIndexMismatches(600_000)));

            // =========================================================================
            // 3. DISJOINT MPC_EXPOSED FIT / AUDIT PARTITION ISOLATION
            // =========================================================================
            RecordPositive("JOIN-PART-01-DISJOINT-FIT-AUDIT-ROUNDTRIP", "disjoint_partition", () =>
            {
                string dir = Path.Combine(root, "part-clean");
                Directory.CreateDirectory(dir);
                try
                {
                    fx.WriteMixedPartitionShard(dir, discs: 20, rowsPerBucket: 60);
                    string partPath = Path.Combine(dir, "mpc_partition.json");
                    MpcExposedPartitionFile.Save(partPath, fx.Partition);
                    MpcExposedPartition reloaded = MpcExposedPartitionFile.LoadVerified(partPath, fx.Manifest);

                    MpcJoinSelectionResult fitSel = MpcCommand.LoadVerifiedMpcPositions(
                        dir, Split.Mpc, 20, 20, perDiscs: 200, fx.Manifest, [FamilyRole.MpcExposed],
                        mpcPartition: reloaded, purpose: RestrictedStreamPurpose.MpcExposedFit);
                    MpcJoinSelectionResult auditSel = MpcCommand.LoadVerifiedMpcPositions(
                        dir, Split.Mpc, 20, 20, perDiscs: 200, fx.Manifest, [FamilyRole.MpcExposed],
                        mpcPartition: reloaded, purpose: RestrictedStreamPurpose.MpcExposedAudit);

                    MpcJoinVerification.VerifySelectedRowsReconciliation(dir, fx.Manifest, fitSel, reloaded, RestrictedStreamPurpose.MpcExposedFit);
                    MpcJoinVerification.VerifySelectedRowsReconciliation(dir, fx.Manifest, auditSel, reloaded, RestrictedStreamPurpose.MpcExposedAudit);

                    var fitFams = fitSel.SelectedRows.Select(r => r.FamilyKey).ToHashSet();
                    var auditFams = auditSel.SelectedRows.Select(r => r.FamilyKey).ToHashSet();
                    var fitIndices = fitSel.SelectedRows.Select(r => r.SampleOriginalIndex).ToHashSet();
                    var auditIndices = auditSel.SelectedRows.Select(r => r.SampleOriginalIndex).ToHashSet();

                    if (fitFams.Overlaps(auditFams) || fitIndices.Overlaps(auditIndices)
                        || fitSel.SelectedIndicesDigestSha256Hex == auditSel.SelectedIndicesDigestSha256Hex
                        || fitSel.SelectedRows.Count != 60 || auditSel.SelectedRows.Count != 60)
                    {
                        throw new InvalidOperationException("Fit and Audit selections are not strictly disjoint.");
                    }

                    return $"fit={fitSel.SelectedRows.Count}({fitSel.SelectedIndicesDigestSha256Hex[..12]}), audit={auditSel.SelectedRows.Count}({auditSel.SelectedIndicesDigestSha256Hex[..12]}), famOverlap=0, idxOverlap=0";
                }
                finally
                {
                    if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                }
            });

            RecordPositive("JOIN-PART-02-BLIND-EXCLUSION-CROSS-HALF-BOARD-DROP", "disjoint_partition", () =>
            {
                string dir = Path.Combine(root, "part-excl");
                Directory.CreateDirectory(dir);
                try
                {
                    fx.WriteMixedPartitionShard(dir, discs: 20, rowsPerBucket: 10);
                    // Exclude one Fit board (via D4 transpose!) via blind exclusion service.
                    Sample victim = fx.ExposedFitBoards[0];
                    ulong rotOwn = TrainingData.Transpose(victim.Own);
                    ulong rotOpp = TrainingData.Transpose(victim.Opponent);
                    AttestedBlindExclusionService excl = new CustodianBlindExclusionBuilder(RestrictedStreamPurpose.MpcExposedFit, fx.Manifest, fx.Partition)
                        .AttestProtectedPanelsAudited()
                        .AddDisjointMpcOppositeHalfBoard(rotOwn, rotOpp)
                        .Seal("CUSTODIAN-S", "MPC-FIT-EXCL-TEST");

                    MpcJoinSelectionResult fitSel = MpcCommand.LoadVerifiedMpcPositions(
                        dir, Split.Mpc, 20, 20, perDiscs: 100, fx.Manifest, [FamilyRole.MpcExposed],
                        mpcPartition: fx.Partition, purpose: RestrictedStreamPurpose.MpcExposedFit,
                        exclusionService: excl, expectedExclusionDigestSha256Hex: excl.Attestation.ExclusionDigestSha256Hex);

                    if (fitSel.TotalExcludedRowsFiltered <= 0 || fitSel.SelectedRows.Any(r => BoardKey.Of(r.Sample.Own, r.Sample.Opponent) == BoardKey.Of(victim.Own, victim.Opponent)))
                    {
                        throw new InvalidOperationException("Excluded D4-transposed board leaked into Fit selection.");
                    }

                    return $"excludedFiltered={fitSel.TotalExcludedRowsFiltered}, remainingFit={fitSel.SelectedRows.Count}";
                }
                finally
                {
                    if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                }
            });

            RecordNegative("JOIN-PART-03-OVERLAPPING-FIT-AUDIT-PARTITION", "disjoint_partition", StreamFaultCode.DisjointPartitionViolation, () =>
                MpcExposedPartition.CreateVerified(fx.Manifest, [fx.MpcFitFam1, fx.MpcAuditFam1], [fx.MpcAuditFam1], "CUSTODIAN-S", "BAD-OVERLAP"));

            RecordNegative("JOIN-PART-04-CONFIRM-ROLE-IN-PARTITION", "disjoint_partition", StreamFaultCode.ProtectedRoleRequested, () =>
                MpcExposedPartition.CreateVerified(fx.Manifest, [fx.MpcFitFam1, fx.MpcConfirmSp05Fam], [fx.MpcAuditFam1], "CUSTODIAN-S", "BAD-CONFIRM"));

            RecordNegative("JOIN-PART-05-PARTITION-WITHOUT-HALF", "disjoint_partition", StreamFaultCode.DisjointPartitionViolation, () =>
                MpcCommand.Run(Options.Parse(["--data", dummyData, "--out", dummyOut, "--split", "mpc", "--family-manifest", fx.ManifestPath, "--allowed-roles", "MPC_EXPOSED", "--mpc-partition", "part.json"])));

            RecordNegative("JOIN-PART-06-HALF-WITHOUT-PARTITION", "disjoint_partition", StreamFaultCode.DisjointPartitionViolation, () =>
                MpcCommand.Run(Options.Parse(["--data", dummyData, "--out", dummyOut, "--split", "mpc", "--family-manifest", fx.ManifestPath, "--allowed-roles", "MPC_EXPOSED", "--mpc-half", "fit"])));

            RecordNegative("JOIN-PART-07-TAMPERED-PARTITION-SHA256", "disjoint_partition", StreamFaultCode.DisjointPartitionViolation, () =>
            {
                string badPart = Path.Combine(root, "bad-part-sha.json");
                MpcExposedPartitionFile.Save(badPart, fx.Partition);
                string json = File.ReadAllText(badPart).Replace(fx.Partition.PartitionSha256Hex, new string('A', 64), StringComparison.OrdinalIgnoreCase);
                File.WriteAllText(badPart, json);
                MpcExposedPartitionFile.LoadVerified(badPart, fx.Manifest);
            });

            RecordNegative("JOIN-PART-08-UNMAPPED-MPC-EXPOSED-FAMILY", "disjoint_partition", StreamFaultCode.DisjointPartitionViolation, () =>
            {
                string dir = Path.Combine(root, "part-unmapped");
                Directory.CreateDirectory(dir);
                try
                {
                    // Partition only covers MpcFitFam1 + MpcAuditFam1, NOT MpcFitFam2!
                    MpcExposedPartition partialPart = MpcExposedPartition.CreateVerified(fx.Manifest, [fx.MpcFitFam1], [fx.MpcAuditFam1], "CUSTODIAN-S", "PARTIAL");
                    fx.WriteSimpleShard(dir, discs: 20, [(fx.ExposedFitBoards[0], fx.MpcFitFam2, FamilyRole.MpcExposed, 0)]);
                    MpcCommand.LoadVerifiedMpcPositions(dir, Split.Mpc, 20, 20, 10, fx.Manifest, [FamilyRole.MpcExposed], partialPart, RestrictedStreamPurpose.MpcExposedFit);
                }
                finally
                {
                    if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                }
            });

            // =========================================================================
            // 4. STRUCTURAL, SWAP, MISSING-D, EMPTY-STRATUM, AND TAIL FAULTS
            // =========================================================================
            RecordNegative("JOIN-FAULT-01-ATTESTED-EQUAL-LENGTH-SIDECAR-SWAP", "sidecar_swap", StreamFaultCode.EqualLengthSidecarSwap, () =>
            {
                string dir = Path.Combine(root, "swap-attested");
                Directory.CreateDirectory(dir);
                try
                {
                    fx.WriteSimpleShard(dir, 20, [
                        (fx.ExposedFitBoards[0], fx.MpcFitFam1, FamilyRole.MpcExposed, 0),
                        (fx.ConfirmBoards[0], fx.MpcConfirmSp05Fam, FamilyRole.MpcSp05Confirm, 0),
                    ]);
                    string binPath = Path.Combine(dir, "mpc-d20.bin");
                    string provPath = binPath + ".prov";
                    string origBinSha = Provenance.FileSha256(binPath);
                    string origProvSha = Provenance.FileSha256(provPath);
                    // Rewrite equal-length .prov with swapped row order!
                    ProvenanceRecord[] provs = ProvenanceRecord.ReadAll(provPath);
                    ProvenanceRecord.WriteAll(provPath, [provs[1], provs[0]]);
                    var attested = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["mpc-d20.bin"] = (origBinSha, origProvSha),
                    };
                    MpcCommand.LoadVerifiedMpcPositions(dir, Split.Mpc, 20, 20, 10, fx.Manifest, [FamilyRole.MpcExposed], attestedShardDigests: attested);
                }
                finally
                {
                    if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                }
            });

            RecordNegative("JOIN-FAULT-02-SEMANTIC-CROSS-D-EQUAL-LENGTH-SWAP", "sidecar_swap", StreamFaultCode.EqualLengthSidecarSwap, () =>
            {
                string dir = Path.Combine(root, "swap-cross-d");
                Directory.CreateDirectory(dir);
                try
                {
                    fx.WriteSimpleShard(dir, 20, [(fx.ExposedFitBoards[0], fx.MpcFitFam1, FamilyRole.MpcExposed, 0)]);
                    fx.WriteSimpleShard(dir, 22, [(fx.BoardD22, fx.MpcFitFam1, FamilyRole.MpcExposed, 0)]);
                    // Swap equal-length sidecar from D=22 onto D=20!
                    File.Copy(Path.Combine(dir, "mpc-d22.bin.prov"), Path.Combine(dir, "mpc-d20.bin.prov"), overwrite: true);
                    MpcCommand.LoadVerifiedMpcPositions(dir, Split.Mpc, 20, 20, 10, fx.Manifest, [FamilyRole.MpcExposed]);
                }
                finally
                {
                    if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                }
            });

            RecordNegative("JOIN-FAULT-03-SEMANTIC-FORMAT-EQUAL-LENGTH-SWAP", "sidecar_swap", StreamFaultCode.EqualLengthSidecarSwap, () =>
            {
                string dir = Path.Combine(root, "swap-format");
                Directory.CreateDirectory(dir);
                try
                {
                    fx.WriteSimpleShard(dir, 20, [(fx.ExposedFitBoards[0], fx.MpcFitFam1, FamilyRole.MpcExposed, 0)]);
                    string provPath = Path.Combine(dir, "mpc-d20.bin.prov");
                    ProvenanceRecord[] provs = ProvenanceRecord.ReadAll(provPath);
                    // Equal-length sidecar from a .lab/.sib file (Kind=DeepHeuristic, ChildSquare=12)
                    provs[0] = provs[0] with { Kind = (byte)LabeledKind.DeepHeuristic, ChildSquare = 12 };
                    ProvenanceRecord.WriteAll(provPath, provs);
                    MpcCommand.LoadVerifiedMpcPositions(dir, Split.Mpc, 20, 20, 10, fx.Manifest, [FamilyRole.MpcExposed]);
                }
                finally
                {
                    if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                }
            });

            RecordNegative("JOIN-FAULT-04-SEMANTIC-D12-EQUAL-LENGTH-SWAP", "sidecar_swap", StreamFaultCode.EqualLengthSidecarSwap, () =>
            {
                string dir = Path.Combine(root, "swap-d12");
                Directory.CreateDirectory(dir);
                try
                {
                    // At D=12, BoardKey(sample) must equal prov.FamilyKey; swapping equal-length prov from another ply-8 family fails semantically!
                    fx.WriteSimpleShard(dir, 12, [(fx.D12BoardFitFam1, fx.MpcFitFam2, FamilyRole.MpcExposed, 0)]);
                    MpcCommand.LoadVerifiedMpcPositions(dir, Split.Mpc, 12, 12, 10, fx.Manifest, [FamilyRole.MpcExposed]);
                }
                finally
                {
                    if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                }
            });

            RecordNegative("JOIN-FAULT-05-MISSING-REQUIRED-D-IN-RANGE", "missing_d", StreamFaultCode.MissingShard, () =>
            {
                string dir = Path.Combine(root, "missing-d");
                Directory.CreateDirectory(dir);
                try
                {
                    fx.WriteSimpleShard(dir, 20, [(fx.ExposedFitBoards[0], fx.MpcFitFam1, FamilyRole.MpcExposed, 0)]);
                    fx.WriteSimpleShard(dir, 22, [(fx.BoardD22, fx.MpcFitFam1, FamilyRole.MpcExposed, 0)]);
                    // D=21 is missing inside requested 20..22!
                    MpcCommand.LoadVerifiedMpcPositions(dir, Split.Mpc, 20, 22, 10, fx.Manifest, [FamilyRole.MpcExposed]);
                }
                finally
                {
                    if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                }
            });

            RecordNegative("JOIN-FAULT-06-MISSING-SIDECAR", "missing_d", StreamFaultCode.MissingShard, () =>
            {
                string dir = Path.Combine(root, "missing-prov");
                Directory.CreateDirectory(dir);
                try
                {
                    fx.WriteSimpleShard(dir, 20, [(fx.ExposedFitBoards[0], fx.MpcFitFam1, FamilyRole.MpcExposed, 0)]);
                    File.Delete(Path.Combine(dir, "mpc-d20.bin.prov"));
                    MpcCommand.LoadVerifiedMpcPositions(dir, Split.Mpc, 20, 20, 10, fx.Manifest, [FamilyRole.MpcExposed]);
                }
                finally
                {
                    if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                }
            });

            RecordNegative("JOIN-FAULT-07-EMPTY-ZERO-BYTE-SHARD", "empty_stratum", StreamFaultCode.EmptyRequiredCell, () =>
            {
                string dir = Path.Combine(root, "empty-zero");
                Directory.CreateDirectory(dir);
                try
                {
                    File.WriteAllBytes(Path.Combine(dir, "mpc-d20.bin"), []);
                    File.WriteAllBytes(Path.Combine(dir, "mpc-d20.bin.prov"), []);
                    MpcCommand.LoadVerifiedMpcPositions(dir, Split.Mpc, 20, 20, 10, fx.Manifest, [FamilyRole.MpcExposed]);
                }
                finally
                {
                    if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                }
            });

            RecordNegative("JOIN-FAULT-08-EMPTY-ELIGIBLE-STRATUM-ALL-CONFIRM", "empty_stratum", StreamFaultCode.EmptyRequiredCell, () =>
            {
                string dir = Path.Combine(root, "empty-all-confirm");
                Directory.CreateDirectory(dir);
                try
                {
                    fx.WriteSimpleShard(dir, 20, [(fx.ExposedFitBoards[0], fx.MpcFitFam1, FamilyRole.MpcExposed, 0)]);
                    fx.WriteSimpleShard(dir, 21, [(fx.BoardD21MultiMove, fx.MpcConfirmSp05Fam, FamilyRole.MpcSp05Confirm, 0)]);
                    MpcCommand.LoadVerifiedMpcPositions(dir, Split.Mpc, 20, 21, 10, fx.Manifest, [FamilyRole.MpcExposed]);
                }
                finally
                {
                    if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                }
            });

            RecordNegative("JOIN-FAULT-09-EMPTY-ELIGIBLE-STRATUM-ALL-LT2-MOVES", "empty_stratum", StreamFaultCode.EmptyRequiredCell, () =>
            {
                string dir = Path.Combine(root, "empty-lt2");
                Directory.CreateDirectory(dir);
                try
                {
                    fx.WriteSimpleShard(dir, 21, [(fx.BoardD21SingleMove, fx.MpcFitFam1, FamilyRole.MpcExposed, 0)]);
                    MpcCommand.LoadVerifiedMpcPositions(dir, Split.Mpc, 21, 21, 10, fx.Manifest, [FamilyRole.MpcExposed]);
                }
                finally
                {
                    if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                }
            });

            RecordNegative("JOIN-FAULT-10-EMPTY-ELIGIBLE-STRATUM-OPPOSITE-HALF-ONLY", "empty_stratum", StreamFaultCode.EmptyRequiredCell, () =>
            {
                string dir = Path.Combine(root, "empty-opp-half");
                Directory.CreateDirectory(dir);
                try
                {
                    fx.WriteSimpleShard(dir, 20, [(fx.ExposedAuditBoards[0], fx.MpcAuditFam1, FamilyRole.MpcExposed, 0)]);
                    MpcCommand.LoadVerifiedMpcPositions(dir, Split.Mpc, 20, 20, 10, fx.Manifest, [FamilyRole.MpcExposed], fx.Partition, RestrictedStreamPurpose.MpcExposedFit);
                }
                finally
                {
                    if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                }
            });

            RecordNegative("JOIN-FAULT-11-TRUNCATED-BIN-TAIL", "truncated_tail", StreamFaultCode.TruncatedTail, () =>
            {
                string dir = Path.Combine(root, "trunc-bin");
                Directory.CreateDirectory(dir);
                try
                {
                    fx.WriteSimpleShard(dir, 20, [(fx.ExposedFitBoards[0], fx.MpcFitFam1, FamilyRole.MpcExposed, 0)]);
                    AppendBytes(Path.Combine(dir, "mpc-d20.bin"), [0x42]);
                    MpcCommand.LoadVerifiedMpcPositions(dir, Split.Mpc, 20, 20, 10, fx.Manifest, [FamilyRole.MpcExposed]);
                }
                finally
                {
                    if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                }
            });

            RecordNegative("JOIN-FAULT-12-TRUNCATED-PROV-TAIL", "truncated_tail", StreamFaultCode.TruncatedTail, () =>
            {
                string dir = Path.Combine(root, "trunc-prov");
                Directory.CreateDirectory(dir);
                try
                {
                    fx.WriteSimpleShard(dir, 20, [(fx.ExposedFitBoards[0], fx.MpcFitFam1, FamilyRole.MpcExposed, 0)]);
                    AppendBytes(Path.Combine(dir, "mpc-d20.bin.prov"), [1, 2, 3, 4, 5, 6, 7]);
                    MpcCommand.LoadVerifiedMpcPositions(dir, Split.Mpc, 20, 20, 10, fx.Manifest, [FamilyRole.MpcExposed]);
                }
                finally
                {
                    if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                }
            });

            RecordNegative("JOIN-FAULT-13-SIDECAR-COUNT-MISMATCH", "truncated_tail", StreamFaultCode.SidecarCountMismatch, () =>
            {
                string dir = Path.Combine(root, "count-mismatch");
                Directory.CreateDirectory(dir);
                try
                {
                    fx.WriteSimpleShard(dir, 20, [
                        (fx.ExposedFitBoards[0], fx.MpcFitFam1, FamilyRole.MpcExposed, 0),
                        (fx.ExposedFitBoards[1], fx.MpcFitFam1, FamilyRole.MpcExposed, 0),
                    ]);
                    string provPath = Path.Combine(dir, "mpc-d20.bin.prov");
                    ProvenanceRecord[] provs = ProvenanceRecord.ReadAll(provPath);
                    ProvenanceRecord.WriteAll(provPath, provs.AsSpan(0, 1));
                    MpcCommand.LoadVerifiedMpcPositions(dir, Split.Mpc, 20, 20, 10, fx.Manifest, [FamilyRole.MpcExposed]);
                }
                finally
                {
                    if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                }
            });

            RecordNegative("JOIN-FAULT-14-NON-MPC-ROLE-IN-MPC-SHARD", "role_mismatch", StreamFaultCode.WrongRole, () =>
            {
                string dir = Path.Combine(root, "non-mpc-role");
                Directory.CreateDirectory(dir);
                try
                {
                    fx.WriteSimpleShard(dir, 20, [(fx.ExposedFitBoards[0], fx.TestSealedFam, FamilyRole.TestSealed, 0)]);
                    MpcCommand.LoadVerifiedMpcPositions(dir, Split.Mpc, 20, 20, 10, fx.Manifest, [FamilyRole.MpcExposed]);
                }
                finally
                {
                    if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                }
            });

            RecordNegative("JOIN-FAULT-15-SIDECAR-ROLE-DISAGREES-WITH-MANIFEST", "role_mismatch", StreamFaultCode.RoleManifestMismatch, () =>
            {
                string dir = Path.Combine(root, "role-manifest-mismatch");
                Directory.CreateDirectory(dir);
                try
                {
                    // Family is MPC_SP05_CONFIRM in manifest, but sidecar lies and claims MPC_EXPOSED!
                    fx.WriteSimpleShard(dir, 20, [(fx.ConfirmBoards[0], fx.MpcConfirmSp05Fam, FamilyRole.MpcExposed, 0)]);
                    MpcCommand.LoadVerifiedMpcPositions(dir, Split.Mpc, 20, 20, 10, fx.Manifest, [FamilyRole.MpcExposed]);
                }
                finally
                {
                    if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                }
            });

            RecordNegative("JOIN-FAULT-16-WRONG-SIDE-UNPLAYABLE-OWN", "wrong_side", StreamFaultCode.WrongSide, () =>
            {
                string dir = Path.Combine(root, "wrong-side");
                Directory.CreateDirectory(dir);
                try
                {
                    // Swap Own/Opponent on single-move board where Opp has 0 moves? Build explicit forced-pass board at D=21 (own=0 moves, opp=1 move)!
                    var badSide = new Sample(fx.BoardD21SingleMove.Opponent, fx.BoardD21SingleMove.Own, 0);
                    fx.WriteSimpleShard(dir, 21, [(badSide, fx.MpcFitFam1, FamilyRole.MpcExposed, 0)]);
                    MpcCommand.LoadVerifiedMpcPositions(dir, Split.Mpc, 21, 21, 10, fx.Manifest, [FamilyRole.MpcExposed]);
                }
                finally
                {
                    if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                }
            });

            // =========================================================================
            // 5. UNPROVED --fit <csv> BLOCKING, ATTESTED CSV ACCOUNTING & ScoreKind.Exact
            // =========================================================================
            (string validMidCsv, string validMidProof, string validEndCsv, string validEndProof) = fx.BuildSyntheticAttestedCsvPair(root);

            RecordNegative("JOIN-FIT-01-MPC-FIT-NO-PROOF-BLOCKED", "fit_provenance", StreamFaultCode.UnprovedCsvRejected, () =>
                MpcCommand.Run(Options.Parse(["--fit", validMidCsv])));

            RecordNegative("JOIN-FIT-02-MPC-END-FIT-NO-PROOF-BLOCKED", "fit_provenance", StreamFaultCode.UnprovedCsvRejected, () =>
                MpcCommand.RunEnd(Options.Parse(["--fit", validEndCsv])));

            RecordNegative("JOIN-FIT-03-FIT-MISSING-PROOF-FILE", "fit_provenance", StreamFaultCode.UnprovedCsvRejected, () =>
                MpcCommand.Run(Options.Parse(["--fit", validMidCsv, "--fit-proof", Path.Combine(root, "does-not-exist.proof.json")])));

            RecordNegative("JOIN-FIT-04-FIT-TAMPERED-CSV-SHA256", "fit_provenance", StreamFaultCode.UnprovedCsvRejected, () =>
            {
                string tamperedCsv = Path.Combine(root, "tampered-mid.csv");
                File.WriteAllText(tamperedCsv, File.ReadAllText(validMidCsv) + "\n20,10,20,30\n");
                MpcCommand.VerifyAttestedCsvForFit(tamperedCsv, validMidProof, "mpc", firstSearched: 1);
            });

            RecordNegative("JOIN-FIT-05-FIT-WRONG-COMMAND-PROOF", "fit_provenance", StreamFaultCode.UnprovedCsvRejected, () =>
                MpcCommand.VerifyAttestedCsvForFit(validMidCsv, validMidProof, "mpc-end", firstSearched: 2));

            RecordNegative("JOIN-FIT-06-FIT-CONFIRM-ROLE-IN-PROOF", "fit_provenance", StreamFaultCode.UnprovedCsvRejected, () =>
            {
                string badProof = fx.WriteMutatedProof(root, validMidProof, "bad-role.proof.json", p => p with { AllowedRoles = ["MPC_EXPOSED", "MPC_SP05_CONFIRM"] });
                MpcCommand.VerifyAttestedCsvForFit(validMidCsv, badProof, "mpc", firstSearched: 1);
            });

            RecordNegative("JOIN-FIT-07-FIT-INDEX-EQUALITY-FALSE-IN-PROOF", "fit_provenance", StreamFaultCode.UnprovedCsvRejected, () =>
            {
                string badProof = fx.WriteMutatedProof(root, validMidProof, "bad-idx.proof.json", p => p with { JoinProofVerified = false, TotalIndexMismatches = 1 });
                MpcCommand.VerifyAttestedCsvForFit(validMidCsv, badProof, "mpc", firstSearched: 1);
            });

            RecordNegative("JOIN-FIT-08-FIT-MISSING-REQUIRED-D-IN-PROOF", "fit_provenance", StreamFaultCode.UnprovedCsvRejected, () =>
            {
                string badProof = fx.WriteMutatedProof(root, validMidProof, "bad-d.proof.json", p => p with { ToDiscs = p.ToDiscs + 1 });
                MpcCommand.VerifyAttestedCsvForFit(validMidCsv, badProof, "mpc", firstSearched: 1);
            });

            RecordNegative("JOIN-FIT-09-FIT-CENSORING-ALLZERO-ACCOUNTING-MISMATCH", "fit_provenance", StreamFaultCode.UnprovedCsvRejected, () =>
            {
                string badProof = fx.WriteMutatedProof(root, validEndProof, "bad-censor.proof.json", p => p with { TotalAllZeroSearchedRows = 0, TotalActiveFitRows = p.TotalWrittenRows });
                MpcCommand.VerifyAttestedCsvForFit(validEndCsv, badProof, "mpc-end", firstSearched: 2);
            });

            RecordNegative("JOIN-FIT-10-FIT-UNSIGNED-OR-TAMPERED-PROOF-PAYLOAD", "fit_provenance", StreamFaultCode.UnprovedCsvRejected, () =>
            {
                string raw = File.ReadAllText(validMidProof);
                string badPath = Path.Combine(root, "bad-payload-sha.proof.json");
                // Tamper custodian without recomputing payload sha256.
                File.WriteAllText(badPath, raw.Replace("CUSTODIAN-S", "CUSTODIAN-EVIL", StringComparison.Ordinal));
                MpcCommand.VerifyAttestedCsvForFit(validMidCsv, badPath, "mpc", firstSearched: 1);
            });

            RecordNegative("JOIN-FIT-11-FIT-NON-EXACT-REJECTED-COUNT-NONZERO", "fit_provenance", StreamFaultCode.UnprovedCsvRejected, () =>
            {
                string badProof = fx.WriteMutatedProof(root, validEndProof, "bad-nonexact.proof.json", p => p with
                {
                    TotalSampledRows = p.TotalSampledRows + 1,
                    TotalNonExactRejectedRows = 1,
                });
                MpcCommand.VerifyAttestedCsvForFit(validEndCsv, badProof, "mpc-end", firstSearched: 2);
            });

            RecordPositive("JOIN-FIT-12-ATTESTED-SYNTHETIC-CSV-WITH-CENSORING-AND-ALLZERO-VERIFIED", "fit_provenance", () =>
            {
                VerifiedMpcFitInput mid = MpcCommand.VerifyAttestedCsvForFit(validMidCsv, validMidProof, "mpc", firstSearched: 1, fx.Manifest, fx.Partition, "Fit");
                VerifiedMpcFitInput end = MpcCommand.VerifyAttestedCsvForFit(validEndCsv, validEndProof, "mpc-end", firstSearched: 2, fx.Manifest, fx.Partition, "Fit");
                if (end.Csv.TotalDataRows != 4 || end.Csv.ActiveRows.Count != 3 || end.Csv.AllZeroSearchedRows != 1 || end.Proof.TotalCensoredTimeoutRows != 1)
                {
                    throw new InvalidOperationException("Unexpected endgame CSV censoring/all-zero accounting.");
                }

                return $"mid(written={mid.Csv.TotalDataRows},active={mid.Csv.ActiveRows.Count},allZero={mid.Csv.AllZeroSearchedRows}); end(sampled={end.Proof.TotalSampledRows},written={end.Csv.TotalDataRows},active={end.Csv.ActiveRows.Count},allZero={end.Csv.AllZeroSearchedRows},censored={end.Proof.TotalCensoredTimeoutRows})";
            });

            // ScoreKind.Exact assertions for mpc-end
            RecordPositive("JOIN-EXACT-01-ACCEPT-SCOREKIND-EXACT", "scorekind_exact", () =>
            {
                int s1 = MpcCommand.AssertExactEndgameSolveResult(new SearchResult(Move.Pass, -18, ScoreKind.Exact, 24, 100, 100, TimeSpan.Zero), 40, "mpc-d40.bin", 0);
                int s2 = MpcCommand.AssertExactEndgameSolveResult(new SearchResult(Move.Pass, 64, ScoreKind.Exact, 14, 100, 100, TimeSpan.Zero), 50, "mpc-d50.bin", 1);
                if (s1 != -18 || s2 != 64)
                {
                    throw new InvalidOperationException("Exact scores altered.");
                }

                return $"exact(-18, +64) accepted";
            });

            RecordNegative("JOIN-EXACT-02-REJECT-SCOREKIND-HEURISTIC", "scorekind_exact", StreamFaultCode.InvalidLabel, () =>
                MpcCommand.AssertExactEndgameSolveResult(new SearchResult(Move.Pass, 12, ScoreKind.Heuristic, 10, 100, 100, TimeSpan.Zero), 40, "mpc-d40.bin", 0));

            RecordNegative("JOIN-EXACT-03-REJECT-SCOREKIND-WLD", "scorekind_exact", StreamFaultCode.InvalidLabel, () =>
                MpcCommand.AssertExactEndgameSolveResult(new SearchResult(Move.Pass, 1, ScoreKind.WinLossDraw, 24, 100, 100, TimeSpan.Zero), 40, "mpc-d40.bin", 0));

            RecordNegative("JOIN-EXACT-04-REJECT-SCOREKIND-NONE", "scorekind_exact", StreamFaultCode.InvalidLabel, () =>
                MpcCommand.AssertExactEndgameSolveResult(new SearchResult(Move.Pass, 0, ScoreKind.None, 0, 0, 0, TimeSpan.Zero), 40, "mpc-d40.bin", 0));

            RecordNegative("JOIN-EXACT-05-REJECT-EXACT-OUT-OF-RANGE", "scorekind_exact", StreamFaultCode.InvalidLabel, () =>
                MpcCommand.AssertExactEndgameSolveResult(new SearchResult(Move.Pass, 65, ScoreKind.Exact, 24, 100, 100, TimeSpan.Zero), 40, "mpc-d40.bin", 0));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }

        sw.Stop();
        int posCount = cases.Count(c => c.Kind == "positive");
        int negCount = cases.Count(c => c.Kind == "negative");
        int passedCount = cases.Count(c => c.Passed);
        int failedCount = cases.Count - passedCount;
        int missedDefects = cases.Count(c => c.Kind == "negative" && c.ActualOutcome == "MISSED_GAP_ACCEPTED");

        return new JoinSuiteReport(
            RunKind: "CTL-04 / join synthetic boundary & fail-closed rehearsal",
            GeneratedUtc: DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            ElapsedSeconds: Math.Round(sw.Elapsed.TotalSeconds, 3),
            SyntheticInputsOnly: true,
            ClaimsPastLeakage: false,
            PolicyNote: "Blocks unproved calibration prospectively without claiming past leakage; R10T verified 0/52 sp05-bin-v7 Split.Mpc slices exceeded 500,000 rows (max 203,546 at D47, interleaved roles).",
            TotalCases: cases.Count,
            PositiveCases: posCount,
            NegativeCases: negCount,
            PassedCases: passedCount,
            FailedCases: failedCount,
            MissedDefects: missedDefects,
            Cases: cases);
    }

    private static void AppendBytes(string path, byte[] extra)
    {
        using var fs = new FileStream(path, FileMode.Append, FileAccess.Write);
        fs.Write(extra);
    }

    /// <summary>Deterministic generator of strictly synthetic legal Othello positions, ply-8 families, and shards for CTL-04 / join.</summary>
    internal sealed class JoinSyntheticFixture
    {
        public required string ManifestPath { get; init; }
        public required FamilyPartitionManifest Manifest { get; init; }
        public required MpcExposedPartition Partition { get; init; }

        public required BoardKey MpcFitFam1 { get; init; }
        public required BoardKey MpcFitFam2 { get; init; }
        public required BoardKey MpcAuditFam1 { get; init; }
        public required BoardKey MpcAuditFam2 { get; init; }
        public required BoardKey MpcConfirmSp05Fam { get; init; }
        public required BoardKey MpcConfirmSp06Fam { get; init; }
        public required BoardKey MpcConfirm05bFam { get; init; }
        public required BoardKey TrainFam { get; init; }
        public required BoardKey TestSealedFam { get; init; }

        public required Sample[] ExposedFitBoards { get; init; }
        public required Sample[] ExposedAuditBoards { get; init; }
        public required Sample[] ConfirmBoards { get; init; }
        public required Sample SentinelExposed250k { get; init; }
        public required Sample SentinelConfirm250k1 { get; init; }
        public required Sample D12BoardFitFam1 { get; init; }
        public required Sample BoardD21MultiMove { get; init; }
        public required Sample BoardD21SingleMove { get; init; }
        public required Sample BoardD22 { get; init; }

        public required HashSet<BoardKey> GroundTruthExposedBoardKeys { get; init; }
        public required HashSet<BoardKey> GroundTruthConfirmBoardKeys { get; init; }

        public static JoinSyntheticFixture Build(string root)
        {
            // Discover 9 distinct legal ply-8 families and distinct legal D=20, D=21, D=22 Othello boards.
            List<(BoardKey FamKey, Board D12Board, Player D12Side, string Line)> fams = CollectDistinctPly8Families(9);
            List<Sample> d20Boards = CollectDistinctLegalBoards(discs: 20, count: 14, minLegalMoves: 2);
            List<Sample> d21Boards = CollectDistinctLegalBoards(discs: 21, count: 2, minLegalMoves: 2);
            List<Sample> d22Boards = CollectDistinctLegalBoards(discs: 22, count: 2, minLegalMoves: 2);

            // Exact D=21 single-legal-move board (own=bits 0..19 = 20 discs, opp=bit 24 (a4) = 1 disc -> only a5 (32) legal).
            ulong singleOwn = 0x0000_0000_000F_FFFFUL;
            ulong singleOpp = 1UL << 24;
            if (BitOperations.PopCount(singleOwn | singleOpp) != 21 || BitOperations.PopCount(Bitboards.LegalMoves(singleOwn, singleOpp)) != 1)
            {
                throw new InvalidOperationException("Failed to verify synthetic D=21 single-legal-move board.");
            }

            // Assign positive scores to exposed boards and negative scores to confirm boards as an extra orthogonal witness.
            Sample[] exposedFit =
            [
                d20Boards[0] with { Score = 2 },
                d20Boards[1] with { Score = 4 },
                d20Boards[2] with { Score = 6 },
            ];
            Sample[] exposedAudit =
            [
                d20Boards[3] with { Score = 8 },
                d20Boards[4] with { Score = 10 },
                d20Boards[5] with { Score = 12 },
            ];
            Sample[] confirmBoards =
            [
                d20Boards[6] with { Score = -2 },
                d20Boards[7] with { Score = -4 },
                d20Boards[8] with { Score = -6 },
                d20Boards[9] with { Score = -8 },
            ];
            Sample sentinelExposed = d20Boards[10] with { Score = 14 };
            Sample sentinelConfirm = d20Boards[11] with { Score = -14 };

            var exposedKeys = new HashSet<BoardKey>(
                exposedFit.Concat(exposedAudit).Append(sentinelExposed).Select(s => BoardKey.Of(s.Own, s.Opponent)));
            var confirmKeys = new HashSet<BoardKey>(
                confirmBoards.Append(sentinelConfirm).Select(s => BoardKey.Of(s.Own, s.Opponent)));
            if (exposedKeys.Overlaps(confirmKeys))
            {
                throw new InvalidOperationException("Synthetic exposed and confirmation board sets must be disjoint.");
            }

            string mfPath = Path.Combine(root, "synthetic_ply8_manifest.tsv");
            var lines = new List<string>
            {
                "fam_hash\tmin_own\tmin_opp\tv6_split\trole\td3_line",
                ManifestLine(fams[0].FamKey, Split.Mpc, FamilyRole.MpcExposed, fams[0].Line),
                ManifestLine(fams[1].FamKey, Split.Mpc, FamilyRole.MpcExposed, fams[1].Line),
                ManifestLine(fams[2].FamKey, Split.Mpc, FamilyRole.MpcExposed, fams[2].Line),
                ManifestLine(fams[3].FamKey, Split.Mpc, FamilyRole.MpcExposed, fams[3].Line),
                ManifestLine(fams[4].FamKey, Split.Mpc, FamilyRole.MpcSp05Confirm, fams[4].Line),
                ManifestLine(fams[5].FamKey, Split.Mpc, FamilyRole.MpcSp06Confirm, fams[5].Line),
                ManifestLine(fams[6].FamKey, Split.Mpc, FamilyRole.Mpc05bConfirm, fams[6].Line),
                ManifestLine(fams[7].FamKey, Split.Train, FamilyRole.TrainCore, fams[7].Line),
                ManifestLine(fams[8].FamKey, Split.Test, FamilyRole.TestSealed, fams[8].Line),
            };
            File.WriteAllLines(mfPath, lines);
            FamilyPartitionManifest manifest = FamilyPartitionManifest.Load(mfPath, requireComplete: false);

            MpcExposedPartition partition = MpcExposedPartition.CreateVerified(
                manifest,
                fitFamilies: [fams[0].FamKey, fams[1].FamKey],
                auditFamilies: [fams[2].FamKey, fams[3].FamKey],
                custodianId: "CUSTODIAN-S",
                partitionId: "SYN-MPC-PART-01");

            Sample d12Sample = new(
                fams[0].D12Board.Discs(fams[0].D12Side),
                fams[0].D12Board.Discs(fams[0].D12Side.Opponent()),
                0);

            return new JoinSyntheticFixture
            {
                ManifestPath = mfPath,
                Manifest = manifest,
                Partition = partition,
                MpcFitFam1 = fams[0].FamKey,
                MpcFitFam2 = fams[1].FamKey,
                MpcAuditFam1 = fams[2].FamKey,
                MpcAuditFam2 = fams[3].FamKey,
                MpcConfirmSp05Fam = fams[4].FamKey,
                MpcConfirmSp06Fam = fams[5].FamKey,
                MpcConfirm05bFam = fams[6].FamKey,
                TrainFam = fams[7].FamKey,
                TestSealedFam = fams[8].FamKey,
                ExposedFitBoards = exposedFit,
                ExposedAuditBoards = exposedAudit,
                ConfirmBoards = confirmBoards,
                SentinelExposed250k = sentinelExposed,
                SentinelConfirm250k1 = sentinelConfirm,
                D12BoardFitFam1 = d12Sample,
                BoardD21MultiMove = d21Boards[0] with { Score = 2 },
                BoardD21SingleMove = new Sample(singleOwn, singleOpp, 0),
                BoardD22 = d22Boards[0] with { Score = 2 },
                GroundTruthExposedBoardKeys = exposedKeys,
                GroundTruthConfirmBoardKeys = confirmKeys,
            };
        }

        public static string WriteFullCompleteSyntheticManifest(string path, JoinSyntheticFixture fx)
        {
            var sb = new StringBuilder(FamilyPartitionManifest.ExpectedTotalPly8Families * 72);
            sb.AppendLine("fam_hash\tmin_own\tmin_opp\tv6_split\trole\td3_line");
            var used = new HashSet<BoardKey>();
            foreach (FamilyManifestEntry entry in fx.Manifest.Entries)
            {
                used.Add(entry.Key);
                sb.AppendLine(ManifestLine(entry.Key, entry.V6Split, entry.Role, entry.D3Line));
            }

            int remaining = FamilyPartitionManifest.ExpectedTotalPly8Families - used.Count;
            ulong counter = 1;
            for (int i = 0; i < remaining; i++)
            {
                BoardKey k;
                do
                {
                    k = new BoardKey(counter, 0x8000_0000_0000_0000UL | counter);
                    counter++;
                }
                while (!used.Add(k));

                sb.AppendLine(ManifestLine(k, Split.Train, FamilyRole.TrainCore, "d3c5f6f5e6c6"));
            }

            File.WriteAllText(path, sb.ToString());
            return path;
        }

        public string RunBoundaryCase(
            string root,
            string caseName,
            int discs,
            long totalRows,
            int perDiscs,
            Func<long, FamilyRole> roleAt,
            long expectedEligible,
            long expectedLegacyIndexMismatches,
            long? expectedMinIndex = null,
            long? expectedMaxIndex = null,
            long? sentinelExposedIndex = null,
            long? sentinelConfirmIndex = null,
            long? mustIncludeOrigIndex = null)
        {
            string dir = Path.Combine(root, caseName);
            Directory.CreateDirectory(dir);
            try
            {
                string binPath = Path.Combine(dir, TrainingData.FileName(Split.Mpc, discs));
                string provPath = ProvenanceRecord.SidecarPath(binPath);
                WriteStreamedSyntheticMpcShard(binPath, provPath, discs, totalRows, roleAt, sentinelExposedIndex, sentinelConfirmIndex);

                MpcJoinSelectionResult sel = MpcCommand.LoadVerifiedMpcPositions(
                    dir, Split.Mpc, discs, discs, perDiscs, Manifest, [FamilyRole.MpcExposed]);

                // Independently re-open raw .bin and .prov on disk and verify 100% 8-field reconciliation + digest!
                MpcJoinVerification.VerifySelectedRowsReconciliation(dir, Manifest, sel);

                MpcDiscJoinProof dp = sel.PerDiscProofs[0];
                if (dp.TotalRows != totalRows || dp.EligibleRows != expectedEligible)
                {
                    throw new InvalidOperationException($"Row count mismatch: total={dp.TotalRows} (exp {totalRows}), eligible={dp.EligibleRows} (exp {expectedEligible}).");
                }

                if (dp.Legacy500kBugIndexMismatches != expectedLegacyIndexMismatches)
                {
                    throw new InvalidOperationException($"Legacy mismatch diagnostic={dp.Legacy500kBugIndexMismatches} != expected {expectedLegacyIndexMismatches}.");
                }

                if (!sel.JoinProofVerified || sel.TotalIndexMismatches != 0 || sel.TotalRoleViolations != 0)
                {
                    throw new InvalidOperationException("Selection join proof did not verify clean.");
                }

                bool sawMustInclude = mustIncludeOrigIndex is null;
                foreach (VerifiedMpcSelectionRow row in sel.SelectedRows)
                {
                    if (row.SampleOriginalIndex != row.ProvOriginalIndex)
                    {
                        throw new InvalidOperationException($"Selected row index mismatch: sample={row.SampleOriginalIndex} != prov={row.ProvOriginalIndex}.");
                    }

                    if (roleAt(row.SampleOriginalIndex) != FamilyRole.MpcExposed)
                    {
                        throw new InvalidOperationException($"Selected original index {row.SampleOriginalIndex} is NOT MPC_EXPOSED by ground truth!");
                    }

                    BoardKey bk = BoardKey.Of(row.Sample.Own, row.Sample.Opponent);
                    if (!GroundTruthExposedBoardKeys.Contains(bk) || GroundTruthConfirmBoardKeys.Contains(bk))
                    {
                        throw new InvalidOperationException($"GROUND-TRUTH LEAK: selected board at original index {row.SampleOriginalIndex} is a confirmation board!");
                    }

                    if (expectedMinIndex.HasValue && row.SampleOriginalIndex < expectedMinIndex.Value)
                    {
                        throw new InvalidOperationException($"Selected index {row.SampleOriginalIndex} < expectedMinIndex {expectedMinIndex.Value}.");
                    }

                    if (expectedMaxIndex.HasValue && row.SampleOriginalIndex > expectedMaxIndex.Value)
                    {
                        throw new InvalidOperationException($"Selected index {row.SampleOriginalIndex} > expectedMaxIndex {expectedMaxIndex.Value}.");
                    }

                    if (sentinelExposedIndex.HasValue && row.SampleOriginalIndex == sentinelExposedIndex.Value && row.Sample != SentinelExposed250k)
                    {
                        throw new InvalidOperationException($"Index {sentinelExposedIndex.Value} did NOT pair with SentinelExposed250k!");
                    }

                    if (sentinelConfirmIndex.HasValue && row.Sample == SentinelConfirm250k1)
                    {
                        throw new InvalidOperationException($"Sentinel confirmation board from index {sentinelConfirmIndex.Value} leaked into selection!");
                    }

                    if (mustIncludeOrigIndex.HasValue && row.SampleOriginalIndex == mustIncludeOrigIndex.Value)
                    {
                        sawMustInclude = true;
                    }
                }

                if (!sawMustInclude)
                {
                    throw new InvalidOperationException($"Expected original index {mustIncludeOrigIndex} to be directly selected and verified.");
                }

                return $"N={totalRows:N0}, eligible={dp.EligibleRows:N0}, selected={sel.SelectedRows.Count:N0}, confirmFiltered={dp.NonAllowedRoleFiltered:N0}, legacyBugMismatches={dp.Legacy500kBugIndexMismatches:N0}, fixedMismatches=0, groundTruthConfirmLeaks=0, digest={sel.SelectedIndicesDigestSha256Hex[..12]}";
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            }
        }

        public void WriteStreamedSyntheticMpcShard(
            string binPath,
            string provPath,
            int discs,
            long totalRows,
            Func<long, FamilyRole> roleAt,
            long? sentinelExposedIndex = null,
            long? sentinelConfirmIndex = null)
        {
            const int chunk = 16_384;
            byte[] binBuf = new byte[chunk * Sample.Bytes];
            byte[] provBuf = new byte[chunk * ProvenanceRecord.Bytes];

            using var binFs = new FileStream(binPath, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 18);
            using var provFs = new FileStream(provPath, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 18);

            long cursor = 0;
            while (cursor < totalRows)
            {
                int n = (int)Math.Min(chunk, totalRows - cursor);
                for (int k = 0; k < n; k++)
                {
                    long j = cursor + k;
                    FamilyRole role = roleAt(j);
                    Sample s;
                    BoardKey fam;
                    if (sentinelExposedIndex.HasValue && j == sentinelExposedIndex.Value)
                    {
                        s = SentinelExposed250k;
                        fam = MpcFitFam1;
                    }
                    else if (sentinelConfirmIndex.HasValue && j == sentinelConfirmIndex.Value)
                    {
                        s = SentinelConfirm250k1;
                        fam = MpcConfirmSp05Fam;
                    }
                    else if (role == FamilyRole.MpcExposed)
                    {
                        s = ExposedFitBoards[j % ExposedFitBoards.Length];
                        fam = (j & 2) == 0 ? MpcFitFam1 : MpcFitFam2;
                    }
                    else
                    {
                        s = ConfirmBoards[j % ConfirmBoards.Length];
                        fam = role switch
                        {
                            FamilyRole.MpcSp05Confirm => MpcConfirmSp05Fam,
                            FamilyRole.MpcSp06Confirm => MpcConfirmSp06Fam,
                            _ => MpcConfirm05bFam,
                        };
                    }

                    var pr = MakeBinProv(gameId: (ulong)(j + 1), fam, role, discs, actualSide: (byte)(j & 1));
                    s.Write(binBuf.AsSpan(k * Sample.Bytes, Sample.Bytes));
                    pr.Write(provBuf.AsSpan(k * ProvenanceRecord.Bytes, ProvenanceRecord.Bytes));
                }

                binFs.Write(binBuf, 0, n * Sample.Bytes);
                provFs.Write(provBuf, 0, n * ProvenanceRecord.Bytes);
                cursor += n;
            }
        }

        public void WriteMixedPartitionShard(string dir, int discs, int rowsPerBucket)
        {
            var rows = new List<(Sample Sample, BoardKey Fam, FamilyRole Role, byte Side)>(rowsPerBucket * 3);
            for (int i = 0; i < rowsPerBucket; i++)
            {
                rows.Add((ExposedFitBoards[i % ExposedFitBoards.Length], i % 2 == 0 ? MpcFitFam1 : MpcFitFam2, FamilyRole.MpcExposed, (byte)(i & 1)));
                rows.Add((ExposedAuditBoards[i % ExposedAuditBoards.Length], i % 2 == 0 ? MpcAuditFam1 : MpcAuditFam2, FamilyRole.MpcExposed, (byte)(i & 1)));
                rows.Add((ConfirmBoards[i % ConfirmBoards.Length], MpcConfirmSp05Fam, FamilyRole.MpcSp05Confirm, (byte)(i & 1)));
            }

            WriteSimpleShard(dir, discs, rows);
        }

        public void WriteSimpleShard(string dir, int discs, IReadOnlyList<(Sample Sample, BoardKey Fam, FamilyRole Role, byte Side)> rows)
        {
            string binPath = Path.Combine(dir, TrainingData.FileName(Split.Mpc, discs));
            string provPath = ProvenanceRecord.SidecarPath(binPath);
            byte[] binBytes = new byte[rows.Count * Sample.Bytes];
            var provs = new ProvenanceRecord[rows.Count];
            for (int i = 0; i < rows.Count; i++)
            {
                rows[i].Sample.Write(binBytes.AsSpan(i * Sample.Bytes, Sample.Bytes));
                provs[i] = MakeBinProv((ulong)(i + 1), rows[i].Fam, rows[i].Role, discs, rows[i].Side);
            }

            File.WriteAllBytes(binPath, binBytes);
            ProvenanceRecord.WriteAll(provPath, provs);
        }

        public (string MidCsv, string MidProof, string EndCsv, string EndProof) BuildSyntheticAttestedCsvPair(string root)
        {
            string dataDir = Path.Combine(root, "attested-csv-data");
            Directory.CreateDirectory(dataDir);
            WriteMixedPartitionShard(dataDir, discs: 20, rowsPerBucket: 5);

            MpcJoinSelectionResult sel = MpcCommand.LoadVerifiedMpcPositions(
                dataDir, Split.Mpc, 20, 20, perDiscs: 5, Manifest, [FamilyRole.MpcExposed],
                Partition, RestrictedStreamPurpose.MpcExposedFit);

            string modelSha = new string('B', 64);

            // 1. Midgame attested synthetic CSV: 5 sampled, 5 written, 4 active, 1 all-zero searched, 0 censored.
            string midCsv = Path.Combine(root, "syn-mid.csv");
            var midSb = new StringBuilder();
            midSb.AppendLine($"# model=synthetic-eval.bin bytes=1024 sha256={modelSha}");
            midSb.AppendLine($"# data={dataDir} split=Mpc allowed_roles=MPC_EXPOSED manifest_sha256={Manifest.Sha256Hex} mpc_partition_sha256={Partition.PartitionSha256Hex} mpc_half=Fit selected_indices_sha256={sel.SelectedIndicesDigestSha256Hex} index_equality_proven=true");
            midSb.AppendLine($"# eligible={sel.TotalEligibleRows} sampled=5 written=5 active_fit=4 all_zero_searched=1 censored=0 non_exact_rejected=0 discs=20-20 max_depth=4");
            midSb.AppendLine("discs,values (1/100 disc) for depth 0, 1, ...");
            midSb.AppendLine("20,10,15,20,25,30");
            midSb.AppendLine("20,-10,-12,-18,-22,-25");
            midSb.AppendLine("20,5,12,8,14,19");
            midSb.AppendLine("20,-4,-8,-6,-11,-15");
            midSb.AppendLine("20,12,0,0,0,0"); // Explicit all-zero searched row!
            File.WriteAllText(midCsv, midSb.ToString());

            MpcJoinVerification.BuildAndSaveCsvLineageProof(
                midCsv, "mpc", "ATTEST-MID-01", "CUSTODIAN-S", "synthetic-eval.bin", 1024, modelSha,
                sel, maxDepth: 4, solveSeconds: 0,
                writtenRows: 5, activeFitRows: 4, allZeroSearchedRows: 1, censoredTimeoutRows: 0, nonExactRejectedRows: 0);
            string midProof = MpcJoinVerification.CompanionProofPath(midCsv);

            // 2. Endgame attested synthetic CSV: 5 sampled, 4 written, 3 active, 1 all-zero searched, 1 censored timeout, 0 non-exact!
            string endCsv = Path.Combine(root, "syn-end.csv");
            var endSb = new StringBuilder();
            endSb.AppendLine($"# model=synthetic-eval.bin bytes=1024 sha256={modelSha}");
            endSb.AppendLine($"# data={dataDir} split=Mpc allowed_roles=MPC_EXPOSED manifest_sha256={Manifest.Sha256Hex} mpc_partition_sha256={Partition.PartitionSha256Hex} mpc_half=Fit selected_indices_sha256={sel.SelectedIndicesDigestSha256Hex} index_equality_proven=true");
            endSb.AppendLine($"# eligible={sel.TotalEligibleRows} sampled=5 written=4 active_fit=3 all_zero_searched=1 censored=1 non_exact_rejected=0 solve_s=60 discs=20-20 max_depth=4");
            endSb.AppendLine("discs,exact (discs),values (1/100 disc) for depth 0, 1, ...");
            endSb.AppendLine("20,4,10,150,200,250,300");
            endSb.AppendLine("20,-6,-10,-120,-180,-220,-250");
            endSb.AppendLine("20,2,5,120,80,140,190");
            endSb.AppendLine("20,0,12,0,0,0,0"); // Explicit all-zero searched row!
            File.WriteAllText(endCsv, endSb.ToString());

            MpcJoinVerification.BuildAndSaveCsvLineageProof(
                endCsv, "mpc-end", "ATTEST-END-01", "CUSTODIAN-S", "synthetic-eval.bin", 1024, modelSha,
                sel, maxDepth: 4, solveSeconds: 60,
                writtenRows: 4, activeFitRows: 3, allZeroSearchedRows: 1, censoredTimeoutRows: 1, nonExactRejectedRows: 0);
            string endProof = MpcJoinVerification.CompanionProofPath(endCsv);

            return (midCsv, midProof, endCsv, endProof);
        }

        public string WriteMutatedProof(string root, string sourceProofPath, string targetName, Func<MpcCsvLineageProof, MpcCsvLineageProof> mutator)
        {
            var opts = new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
            MpcCsvLineageProof orig = JsonSerializer.Deserialize<MpcCsvLineageProof>(File.ReadAllText(sourceProofPath), opts)!;
            MpcCsvLineageProof mutated = mutator(orig);
            string recomputed = MpcJoinVerification.ComputeProofPayloadSha256(mutated);
            MpcCsvLineageProof resigned = mutated with { ProofPayloadSha256Hex = recomputed };
            string outPath = Path.Combine(root, targetName);
            File.WriteAllText(outPath, JsonSerializer.Serialize(resigned, opts));
            return outPath;
        }

        private static ProvenanceRecord MakeBinProv(ulong gameId, BoardKey fam, FamilyRole role, int discs, byte actualSide) =>
            new(
                GameId: gameId,
                FamMinOwn: fam.MinOwn,
                FamMinOpp: fam.MinOpp,
                TeacherConfigHash: 0x0102030405060708UL,
                RootId: 0,
                SamplingProb: 1.0f,
                UncertaintyCenti: 400,
                ChildSquare: ProvenanceRecord.RootChildSquare,
                ActualSide: actualSide,
                PassFlags: 0,
                RequestedDepth: 0,
                AchievedDepth: 0,
                RoleId: (byte)role,
                Kind: (byte)LabeledKind.GameEnd,
                Source: (byte)LabeledSource.RelabeledEgaroucid,
                Stage: (byte)discs,
                SplitId: (byte)Split.Mpc);

        private static string ManifestLine(BoardKey key, Split split, FamilyRole role, string line) =>
            string.Create(CultureInfo.InvariantCulture,
                $"{key.FamilyHash:x16}\t{key.MinOwn:x16}\t{key.MinOpp:x16}\t{split}\t{FamilyPartitionManifest.FormatRole(role)}\t{line}");

        private static List<(BoardKey FamKey, Board D12Board, Player D12Side, string Line)> CollectDistinctPly8Families(int targetCount)
        {
            var results = new List<(BoardKey, Board, Player, string)>(targetCount);
            var seen = new HashSet<BoardKey>();
            var rng = new SplitMix64Rng(2027010118UL);

            while (results.Count < targetCount)
            {
                Board b = Board.Initial;
                Player p = Player.Black;
                var line = new StringBuilder(16);
                bool ok = true;
                for (int ply = 0; ply < 8; ply++)
                {
                    ulong lm = Bitboards.LegalMoves(b.Discs(p), b.Discs(p.Opponent()));
                    if (lm == 0)
                    {
                        ok = false;
                        break;
                    }

                    int sq = PickNthBit(lm, rng.Next(BitOperations.PopCount(lm)));
                    var sqObj = new Square(sq);
                    line.Append(sqObj.ToString());
                    b = b.Play(p, sqObj);
                    p = p.Opponent();
                }

                if (!ok || !b.HasLegalMove(p) || BitOperations.PopCount(Bitboards.LegalMoves(b.Discs(p), b.Discs(p.Opponent()))) < 2)
                {
                    continue;
                }

                BoardKey fk = BoardKey.Of(b.Discs(p), b.Discs(p.Opponent()));
                if (seen.Add(fk))
                {
                    results.Add((fk, b, p, line.ToString()));
                }
            }

            return results;
        }

        private static List<Sample> CollectDistinctLegalBoards(int discs, int count, int minLegalMoves)
        {
            var list = new List<Sample>(count);
            var seen = new HashSet<BoardKey>();
            var rng = new SplitMix64Rng(0xC710_4000_0000_0000UL | (uint)discs);
            int targetPlies = discs - 4;

            while (list.Count < count)
            {
                Board b = Board.Initial;
                Player p = Player.Black;
                bool ok = true;
                for (int ply = 0; ply < targetPlies; ply++)
                {
                    ulong lm = Bitboards.LegalMoves(b.Discs(p), b.Discs(p.Opponent()));
                    if (lm == 0)
                    {
                        p = p.Opponent();
                        lm = Bitboards.LegalMoves(b.Discs(p), b.Discs(p.Opponent()));
                        if (lm == 0)
                        {
                            ok = false;
                            break;
                        }
                    }

                    int sq = PickNthBit(lm, rng.Next(BitOperations.PopCount(lm)));
                    b = b.Play(p, new Square(sq));
                    p = p.Opponent();
                }

                if (!ok)
                {
                    continue;
                }

                ulong own = b.Discs(p);
                ulong opp = b.Discs(p.Opponent());
                if (BitOperations.PopCount(own | opp) != discs)
                {
                    continue;
                }

                if (BitOperations.PopCount(Bitboards.LegalMoves(own, opp)) < minLegalMoves)
                {
                    continue;
                }

                BoardKey bk = BoardKey.Of(own, opp);
                if (seen.Add(bk))
                {
                    list.Add(new Sample(own, opp, 0));
                }
            }

            return list;
        }

        private static int PickNthBit(ulong mask, int index)
        {
            int sq = 0;
            for (int k = 0; k <= index; k++)
            {
                sq = BitOperations.TrailingZeroCount(mask);
                mask &= mask - 1;
            }

            return sq;
        }
    }
}
