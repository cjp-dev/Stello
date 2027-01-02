using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Stello.BookTool;
using Stello.Engine;

namespace Stello.Trainer;

/// <summary>
/// Strictly synthetic-only fail-closed rehearsal command for CTL-04 / faults (<c>ctl04-faults</c>).
/// Operates exclusively inside an isolated temporary directory; performs ZERO reads from <c>Training data/</c>
/// or any protected panel/stream.
/// </summary>
internal static class Ctl04FaultsCommand
{
    internal sealed record FaultCaseRecord(
        string Id,
        string Category,
        string Kind,
        string ExpectedOutcome,
        string ActualOutcome,
        bool Passed,
        string Detail);

    internal sealed record FaultSuiteReport(
        string RunKind,
        string GeneratedUtc,
        double ElapsedSeconds,
        bool SyntheticInputsOnly,
        int TotalCases,
        int PositiveCases,
        int NegativeCases,
        int PassedCases,
        int FailedCases,
        int MissedDefects,
        IReadOnlyList<FaultCaseRecord> Cases);

    public static int Run(Options options)
    {
        options.Allow("json-out");
        string? jsonOut = options.Text("json-out");

        FaultSuiteReport report = ExecuteSyntheticSuite();

        Console.WriteLine(
            $"ctl04-faults: {report.PassedCases}/{report.TotalCases} passed " +
            $"(positive={report.PositiveCases}, negative={report.NegativeCases}, failed={report.FailedCases}, missedDefects={report.MissedDefects}) " +
            $"in {report.ElapsedSeconds:0.00}s [synthetic_only={report.SyntheticInputsOnly}].");

        if (jsonOut is not null)
        {
            string fullOut = Path.GetFullPath(jsonOut);
            Directory.CreateDirectory(Path.GetDirectoryName(fullOut)!);
            File.WriteAllText(fullOut, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine($"ctl04-faults: wrote synthetic report ({new FileInfo(fullOut).Length:N0} B).");
        }

        return report.FailedCases == 0 && report.MissedDefects == 0 ? 0 : 2;
    }

    internal static FaultSuiteReport ExecuteSyntheticSuite()
    {
        var sw = Stopwatch.StartNew();
        var cases = new List<FaultCaseRecord>();
        string root = Path.Combine(Path.GetTempPath(), "stello-ctl04-faults-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            // Build deterministic synthetic universe of real legal Othello positions and disjoint roles.
            SyntheticUniverse u = SyntheticUniverse.Build(root);

            void RecordPositive(string id, string category, Func<string> action)
            {
                try
                {
                    string detail = action();
                    cases.Add(new FaultCaseRecord(id, category, "positive", "ACCEPT", "ACCEPT", true, detail));
                }
                catch (Exception ex)
                {
                    cases.Add(new FaultCaseRecord(id, category, "positive", "ACCEPT", $"EXCEPTION:{ex.GetType().Name}", false, ex.Message));
                }
            }

            void RecordNegative(string id, string category, StreamFaultCode expectedCode, Action action)
            {
                try
                {
                    action();
                    cases.Add(new FaultCaseRecord(id, category, "negative", expectedCode.ToString(), "MISSED_GAP_ACCEPTED", false, "Planted defect was silently accepted."));
                }
                catch (StreamContractViolationException ex)
                {
                    bool ok = ex.FaultCode == expectedCode;
                    cases.Add(new FaultCaseRecord(id, category, "negative", expectedCode.ToString(), ex.FaultCode.ToString(), ok, ex.Message));
                }
                catch (Exception ex)
                {
                    cases.Add(new FaultCaseRecord(id, category, "negative", expectedCode.ToString(), $"WRONG_EX:{ex.GetType().Name}", false, ex.Message));
                }
            }

            // =========================================================================
            // A. POSITIVE CONTROLS (ALL 6 SINGLE-PURPOSE RESTRICTED VIEWS + INVARIANTS)
            // =========================================================================
            RecordPositive("POS-01-TRAIN-CORE-CLEAN", "role_separation", () =>
            {
                RestrictedStreamReadResult res = u.ReadCleanTrainCore();
                if (res.AllowedRole != FamilyRole.TrainCore || res.TotalRowsAccepted <= 0 || res.TotalSibGroupsAccepted <= 0)
                {
                    throw new InvalidOperationException("Unexpected TRAIN_CORE clean read counts.");
                }

                return $"shards={res.ShardsChecked}/{res.ShardsExpected}, rowsAcc={res.TotalRowsAccepted}, sibAcc={res.TotalSibGroupsAccepted}, viewSha={res.PreShuffleViewSha256Hex[..16]}";
            });

            RecordPositive("POS-02-VAL-EARLY-STOP-CLEAN", "role_separation", () =>
            {
                RestrictedStreamReadResult res = u.ReadCleanPurpose(RestrictedStreamPurpose.EarlyStopping, u.ValEsLine, FamilyRole.ValEarlyStop, Split.Validation, "validation");
                return $"role={res.AllowedRole}, rowsAcc={res.TotalRowsAccepted}, viewSha={res.PreShuffleViewSha256Hex[..16]}";
            });

            RecordPositive("POS-03-EXPOSED-DEV-EXACT-CLEAN", "role_separation", () =>
            {
                RestrictedStreamReadResult res = u.ReadCleanPurpose(RestrictedStreamPurpose.ExposedDevExactDecision, u.ValDevExactLine, FamilyRole.ValDevExact, Split.Validation, "val_dev_exact");
                return $"role={res.AllowedRole}, rowsAcc={res.TotalRowsAccepted}, viewSha={res.PreShuffleViewSha256Hex[..16]}";
            });

            RecordPositive("POS-04-EXPOSED-DEV-PLAY-CLEAN", "role_separation", () =>
            {
                RestrictedStreamReadResult res = u.ReadCleanPurpose(RestrictedStreamPurpose.ExposedDevPlayDecision, u.ValDevPlayLine, FamilyRole.ValDevPlay, Split.Validation, "val_dev_play");
                return $"role={res.AllowedRole}, rowsAcc={res.TotalRowsAccepted}, viewSha={res.PreShuffleViewSha256Hex[..16]}";
            });

            RecordPositive("POS-05-MPC-EXPOSED-FIT-AND-AUDIT-DISJOINT", "role_separation", () =>
            {
                RestrictedStreamReadResult fit = u.ReadCleanMpcHalf(RestrictedStreamPurpose.MpcExposedFit);
                RestrictedStreamReadResult audit = u.ReadCleanMpcHalf(RestrictedStreamPurpose.MpcExposedAudit);
                if (fit.PreShuffleViewSha256Hex == audit.PreShuffleViewSha256Hex)
                {
                    throw new InvalidOperationException("Disjoint MPC fit/audit views must have distinct digests.");
                }

                return $"fitRows={fit.TotalRowsAccepted}({fit.PreShuffleViewSha256Hex[..12]}), auditRows={audit.TotalRowsAccepted}({audit.PreShuffleViewSha256Hex[..12]})";
            });

            RecordPositive("POS-06-SYMMETRIC-PARENT-D4-EQUIV-CHILDREN", "sibling_validation", () =>
            {
                // Initial board has 4 legal moves whose children are pairwise D4-equivalent in common orientation: MUST be accepted!
                Board b = Board.Initial;
                var (grp, provs, _, _) = SyntheticUniverse.MakeValidSibGroup(b, Player.Black, u.TrainFam1, FamilyRole.TrainCore, Split.Train, exact: false);
                SiblingValidationResult vr = RestrictedStreamReader.ValidateSiblingGroupStrict(
                    grp, provs, expectedDiscs: 5, Split.Train, FamilyRole.TrainCore,
                    RestrictedStreamPurpose.TrainFitOrAcquisition, u.Manifest, mpcPartition: null,
                    requirePostPly8Only: false, "sym-parent.sib");
                if (!vr.IsValid)
                {
                    throw new InvalidOperationException($"Symmetric parent should be accepted: {vr.Error}");
                }

                return $"valid=true, children={grp.Children.Length}, distinctCanonical={grp.Children.Select(c => BoardKey.Of(c.Own, c.Opponent)).Distinct().Count()}";
            });

            RecordPositive("POS-07-BLIND-EXCLUSION-DROPS-TRAIN-TRANSPOSITION-AND-WHOLE-GROUP", "blind_exclusion", () =>
            {
                RestrictedStreamReadResult res = u.ReadTrainCoreWithCrossRoleBoardTransposition();
                if (res.TotalRowsExcluded <= 0 || res.TotalSibGroupsExcluded != 1 || res.TotalRowsAccepted <= 0 || res.TotalSibGroupsAccepted != 1)
                {
                    throw new InvalidOperationException($"Unexpected exclusion counts: rowsExcl={res.TotalRowsExcluded}, sibExcl={res.TotalSibGroupsExcluded}, sibAcc={res.TotalSibGroupsAccepted}.");
                }

                return $"rowsExcl={res.TotalRowsExcluded}, sibExcl={res.TotalSibGroupsExcluded}, sibAcc={res.TotalSibGroupsAccepted}, reasons=[{string.Join(',', res.DropReasonCounts.Keys.OrderBy(x => x))}]";
            });

            RecordPositive("POS-08-PASS-CONTINUATION-EXCLUDED-NONPASS-NOT-SWAPPED", "blind_exclusion", () =>
            {
                // Forced-pass board (own has 0 moves, opp has moves) excludes pass continuation (opp, own);
                // non-pass board (both sides have legal moves) NEVER excludes (opp, own)!
                var b = new CustodianBlindExclusionBuilder(RestrictedStreamPurpose.TrainFitOrAcquisition, u.Manifest)
                    .AttestProtectedPanelsAudited()
                    .AttestCrossRoleEvalAudited();
                // Forced-pass: own=b1(1), opp=a1(0) -> own has 0 moves, opp can play c1(2).
                ulong passOwn = 1UL << 1;
                ulong passOpp = 1UL << 0;
                // Non-pass: initial board played 1 ply -> both sides have legal moves, asymmetric own/opp.
                Board bNonPass = Board.Initial.Play(Player.Black, Square.Parse("d3"));
                ulong npOwn = bNonPass.White;
                ulong npOpp = bNonPass.Black;
                b.AddExcludedBoard(FamilyRole.ValDevExact, passOwn, passOpp);
                b.AddExcludedBoard(FamilyRole.ValDevExact, npOwn, npOpp);
                AttestedBlindExclusionService svc = b.Seal("CUSTODIAN-S", "EXCL-PASS-TEST");

                if (!svc.IsBoardExcluded(2, passOpp, passOwn, out ExclusionReason r1) || r1 != ExclusionReason.PassContinuationTransposition)
                {
                    throw new InvalidOperationException("Pass continuation was not excluded.");
                }

                if (svc.IsBoardExcluded(5, npOpp, npOwn, out _))
                {
                    throw new InvalidOperationException("Non-pass board spuriously excluded side-swapped (opp, own)!");
                }

                return $"passExcluded={r1}, nonPassSwapExcluded=false";
            });

            RecordPositive("POS-09-SENTINEL-QUARANTINE-POLICY-DROPS-WHOLE-GROUP", "label_validation", () =>
            {
                RestrictedStreamReadResult res = u.ReadTrainCoreWithSentinelExact(SentinelExactPolicy.QuarantineRowOrWholeGroup);
                if (res.TotalSibGroupsQuarantined != 1 || res.TotalRowsQuarantined <= 0 || res.TotalSibGroupsAccepted != 1)
                {
                    throw new InvalidOperationException($"Expected 1 quarantined sentinel group and 1 accepted group; got quar={res.TotalSibGroupsQuarantined}, acc={res.TotalSibGroupsAccepted}.");
                }

                return $"quarantinedGroups={res.TotalSibGroupsQuarantined}, quarantinedRows={res.TotalRowsQuarantined}, acceptedGroups={res.TotalSibGroupsAccepted}";
            });

            // =========================================================================
            // B. NEGATIVE CASES — ROLE SEPARATION, MIXED/IMPLICIT READERS & EXCLUSIONS
            // =========================================================================
            RecordNegative("NEG-01-PROTECTED-ROLE-TEST-SEALED", "role_separation", StreamFaultCode.ProtectedRoleRequested, () =>
                RestrictedReaderPolicy.ValidateRoleRequest(RestrictedStreamPurpose.TrainFitOrAcquisition, [FamilyRole.TestSealed]));

            RecordNegative("NEG-02-PROTECTED-ROLE-RESERVE-PRIMARY", "role_separation", StreamFaultCode.ProtectedRoleRequested, () =>
                RestrictedReaderPolicy.ValidateRoleRequest(RestrictedStreamPurpose.ExposedDevPlayDecision, [FamilyRole.ResSp05Primary]));

            RecordNegative("NEG-03-PROTECTED-ROLE-MPC-CONFIRM", "role_separation", StreamFaultCode.ProtectedRoleRequested, () =>
                RestrictedReaderPolicy.ValidateRoleRequest(RestrictedStreamPurpose.MpcExposedFit, [FamilyRole.MpcSp05Confirm]));

            RecordNegative("NEG-04-MIXED-ROLES-TRAIN-PLUS-VAL", "role_separation", StreamFaultCode.MixedOrImplicitReaderRejected, () =>
                RestrictedReaderPolicy.ValidateRoleRequest(RestrictedStreamPurpose.TrainFitOrAcquisition, [FamilyRole.TrainCore, FamilyRole.ValEarlyStop]));

            RecordNegative("NEG-05-MIXED-ROLES-DEV-EXACT-PLUS-PLAY", "role_separation", StreamFaultCode.MixedOrImplicitReaderRejected, () =>
                RestrictedReaderPolicy.ValidateRoleRequest(RestrictedStreamPurpose.ExposedDevExactDecision, [FamilyRole.ValDevExact, FamilyRole.ValDevPlay]));

            RecordNegative("NEG-06-IMPLICIT-EMPTY-ROLES", "role_separation", StreamFaultCode.MixedOrImplicitReaderRejected, () =>
                RestrictedReaderPolicy.ValidateRoleRequest(RestrictedStreamPurpose.TrainFitOrAcquisition, []));

            RecordNegative("NEG-07-ROLE-PURPOSE-MISMATCH-VAL-FOR-TRAIN", "role_separation", StreamFaultCode.WrongRole, () =>
                RestrictedReaderPolicy.ValidateRoleRequest(RestrictedStreamPurpose.TrainFitOrAcquisition, [FamilyRole.ValEarlyStop]));

            RecordNegative("NEG-08-CMD-REJECT-REPORT", "mixed_or_implicit", StreamFaultCode.MixedOrImplicitReaderRejected, () =>
                RestrictedReaderPolicy.ValidateCommandAccess("report", Options.Parse(["--model", "m.bin"])));

            RecordNegative("NEG-09-CMD-REJECT-REGRET-SET-V6", "mixed_or_implicit", StreamFaultCode.ProtectedRoleRequested, () =>
                RestrictedReaderPolicy.ValidateCommandAccess("regret-set-v6", Options.Parse([])));

            RecordNegative("NEG-10-CMD-REJECT-IMPLICIT-EVAL-REGRET", "mixed_or_implicit", StreamFaultCode.MixedOrImplicitReaderRejected, () =>
                RestrictedReaderPolicy.ValidateCommandAccess("eval-regret", Options.Parse(["--model", "m.bin"])));

            RecordNegative("NEG-11-CMD-REJECT-EVAL-REGRET-LAB-TEST", "mixed_or_implicit", StreamFaultCode.ProtectedRoleRequested, () =>
                RestrictedReaderPolicy.ValidateCommandAccess("eval-regret", Options.Parse(["--model", "m.bin", "--lab-test", "x"])));

            RecordNegative("NEG-12-CMD-REJECT-MPC-SPLIT-TEST", "mixed_or_implicit", StreamFaultCode.ProtectedRoleRequested, () =>
                RestrictedReaderPolicy.ValidateCommandAccess("mpc", Options.Parse(["--split", "test", "--family-manifest", "m.tsv", "--allowed-roles", "MPC_EXPOSED"])));

            RecordNegative("NEG-13-CMD-REJECT-MPC-IMPLICIT-NO-ROLES", "mixed_or_implicit", StreamFaultCode.MixedOrImplicitReaderRejected, () =>
                RestrictedReaderPolicy.ValidateCommandAccess("mpc", Options.Parse(["--split", "mpc", "--family-manifest", "m.tsv"])));

            RecordNegative("NEG-14-CMD-REJECT-MPC-FIT-UNPROVED-CSV", "mixed_or_implicit", StreamFaultCode.UnprovedCsvRejected, () =>
                RestrictedReaderPolicy.ValidateCommandAccess("mpc", Options.Parse(["--fit", "unproved.csv"])));

            RecordNegative("NEG-15-CMD-REJECT-TRAIN-DISABLE-EXCLUSIONS", "exclusions", StreamFaultCode.ExclusionsDisabledOrMissing, () =>
                RestrictedReaderPolicy.ValidateCommandAccess("train", Options.Parse(["--data", "d", "--exclude-splits", "off"])));

            RecordNegative("NEG-16-CMD-REJECT-TRAIN-IMPLICIT-DATA", "mixed_or_implicit", StreamFaultCode.MixedOrImplicitReaderRejected, () =>
                RestrictedReaderPolicy.ValidateCommandAccess("train", Options.Parse(["--exclude-boards", "b.txt"])));

            RecordNegative("NEG-17-READER-REJECT-NULL-EXCLUSION-SERVICE", "exclusions", StreamFaultCode.ExclusionsDisabledOrMissing, () =>
                u.ReadTrainCoreWithMutatedArgs(exclusionOverride: null, useOverrideExclusion: true));

            RecordNegative("NEG-18-READER-REJECT-DISABLE-EXCLUSIONS-FLAG", "exclusions", StreamFaultCode.ExclusionsDisabledOrMissing, () =>
                u.ReadTrainCoreWithMutatedAttestation(a => a with { DisableExclusionsRequested = true }));

            RecordNegative("NEG-19-READER-REJECT-WRONG-EXCLUSION-DIGEST", "exclusions", StreamFaultCode.ExclusionsDisabledOrMissing, () =>
                u.ReadTrainCoreWithMutatedAttestation(a => a with { ExclusionDigestSha256Hex = new string('0', 64) }));

            RecordNegative("NEG-20-READER-REJECT-WRONG-PURPOSE-EXCLUSION", "exclusions", StreamFaultCode.ExclusionsDisabledOrMissing, () =>
            {
                AttestedBlindExclusionService valSvc = new CustodianBlindExclusionBuilder(RestrictedStreamPurpose.EarlyStopping, u.Manifest)
                    .AttestProtectedPanelsAudited()
                    .Seal("CUSTODIAN-S", "WRONG-PURPOSE");
                u.ReadTrainCoreWithMutatedArgs(exclusionOverride: valSvc, useOverrideExclusion: true);
            });

            RecordNegative("NEG-21-ASYMMETRIC-EVAL-CANNOT-EXCLUDE-TRAIN", "exclusions", StreamFaultCode.WrongRole, () =>
            {
                var builder = new CustodianBlindExclusionBuilder(RestrictedStreamPurpose.EarlyStopping, u.Manifest);
                builder.AddExcludedBoard(FamilyRole.TrainCore, u.TrainBoard14Own, u.TrainBoard14Opp);
            });

            RecordNegative("NEG-22-MPC-OVERLAPPING-FIT-AUDIT-PARTITION", "role_separation", StreamFaultCode.DisjointPartitionViolation, () =>
                MpcExposedPartition.CreateVerified(u.Manifest, [u.MpcFitFam, u.MpcAuditFam], [u.MpcAuditFam], "CUSTODIAN-S", "BAD-OVERLAP"));

            RecordNegative("NEG-23-MPC-CONFIRM-ROLE-IN-EXPOSED-PARTITION", "role_separation", StreamFaultCode.ProtectedRoleRequested, () =>
                MpcExposedPartition.CreateVerified(u.Manifest, [u.MpcFitFam, u.MpcConfirmFam], [u.MpcAuditFam], "CUSTODIAN-S", "BAD-CONFIRM"));

            RecordNegative("NEG-24-MANIFEST-DIGEST-MISMATCH", "attestation", StreamFaultCode.ManifestDigestMismatch, () =>
                u.ReadTrainCoreWithMutatedAttestation(a => a with { ManifestSha256Hex = new string('F', 64) }));

            // =========================================================================
            // C. NEGATIVE CASES — ALL PLANTED SYNTHETIC DATA / LINEAGE / LABEL DEFECTS
            // =========================================================================
            RecordNegative("NEG-25-MISSING-DATA-SHARD", "missing_shard", StreamFaultCode.MissingShard, () =>
                u.RunOnClonedTrainFixture("missing-data", (dir, _) => File.Delete(Path.Combine(dir, "train-d14.bin"))));

            RecordNegative("NEG-26-MISSING-SIDECAR-SHARD", "missing_shard", StreamFaultCode.MissingShard, () =>
                u.RunOnClonedTrainFixture("missing-prov", (dir, _) => File.Delete(Path.Combine(dir, "new-train-d14.lab.prov"))));

            RecordNegative("NEG-27-EXTRA-UNLISTED-SHARD", "extra_shard", StreamFaultCode.ExtraShard, () =>
                u.RunOnClonedTrainFixture("extra-shard", (dir, _) => File.Copy(Path.Combine(dir, "train-d14.bin"), Path.Combine(dir, "train-d14-extra.bin"))));

            RecordNegative("NEG-28-EXTRA-ORPHAN-TMP-FILE", "extra_shard", StreamFaultCode.ExtraShard, () =>
                u.RunOnClonedTrainFixture("extra-tmp", (dir, _) => File.WriteAllBytes(Path.Combine(dir, "stale.lab.tmp"), [1, 2, 3])));

            RecordNegative("NEG-29-EXTRA-UNEXPECTED-SUBDIR", "extra_shard", StreamFaultCode.ExtraShard, () =>
                u.RunOnClonedTrainFixture("extra-subdir", (dir, _) => Directory.CreateDirectory(Path.Combine(dir, "nested"))));

            RecordNegative("NEG-30-EMPTY-REQUIRED-CELL-ZERO-BYTE-SHARD", "empty_cell", StreamFaultCode.EmptyRequiredCell, () =>
                u.RunOnClonedTrainFixture("empty-bytes", (dir, _) => File.WriteAllBytes(Path.Combine(dir, "train-d14.bin"), [])));

            RecordNegative("NEG-31-EMPTY-REQUIRED-CELL-MISSING-D", "empty_cell", StreamFaultCode.EmptyRequiredCell, () =>
                u.ReadTrainCoreWithMutatedAttestation(a => a with
                {
                    RequiredCells = [.. a.RequiredCells, new RequiredCellSpec("train", 20, FamilyRole.TrainCore, ShardFormat.Bin, 1)],
                }));

            RecordNegative("NEG-32-EMPTY-REQUIRED-CELL-ALL-ROWS-EXCLUDED", "empty_cell", StreamFaultCode.EmptyRequiredCell, () =>
                u.ReadTrainCoreWithAllBinRowsExcluded());

            RecordNegative("NEG-33-TRUNCATED-TAIL-BIN", "truncated_tail", StreamFaultCode.TruncatedTail, () =>
                u.RunOnClonedTrainFixture("trunc-bin", (dir, _) => AppendBytes(Path.Combine(dir, "train-d14.bin"), [0xAA, 0xBB, 0xCC])));

            RecordNegative("NEG-34-TRUNCATED-TAIL-LAB", "truncated_tail", StreamFaultCode.TruncatedTail, () =>
                u.RunOnClonedTrainFixture("trunc-lab", (dir, _) => AppendBytes(Path.Combine(dir, "new-train-d14.lab"), [0x01, 0x02, 0x03, 0x04, 0x05])));

            RecordNegative("NEG-35-TRUNCATED-TAIL-PROV", "truncated_tail", StreamFaultCode.TruncatedTail, () =>
                u.RunOnClonedTrainFixture("trunc-prov", (dir, _) => AppendBytes(Path.Combine(dir, "train-d14.bin.prov"), [0xFF, 0xEE])));

            RecordNegative("NEG-36-TRUNCATED-TAIL-SIB-PAYLOAD", "truncated_tail", StreamFaultCode.TruncatedTail, () =>
                u.RunOnClonedTrainFixture("trunc-sib-payload", (dir, _) =>
                {
                    string p = Path.Combine(dir, "sib-train-d15.sib");
                    byte[] b = File.ReadAllBytes(p);
                    File.WriteAllBytes(p, b[..^7]);
                }));

            RecordNegative("NEG-37-TRAILING-1-BYTE-SIB", "truncated_tail", StreamFaultCode.TruncatedTail, () =>
                u.RunOnClonedTrainFixture("trail-sib-1", (dir, _) => AppendBytes(Path.Combine(dir, "sib-train-d15.sib"), [0x01])));

            RecordNegative("NEG-38-TRAILING-2-BYTES-SIB", "truncated_tail", StreamFaultCode.TruncatedTail, () =>
                u.RunOnClonedTrainFixture("trail-sib-2", (dir, _) => AppendBytes(Path.Combine(dir, "sib-train-d15.sib"), [0xDE, 0xAD])));

            RecordNegative("NEG-39-TRAILING-3-BYTES-SIB", "truncated_tail", StreamFaultCode.TruncatedTail, () =>
                u.RunOnClonedTrainFixture("trail-sib-3", (dir, _) => AppendBytes(Path.Combine(dir, "sib-train-d15.sib"), [0x01, 0x02, 0x03])));

            RecordNegative("NEG-40-EQUAL-LENGTH-SIDECAR-SWAP-ATTESTED", "sidecar_swap", StreamFaultCode.EqualLengthSidecarSwap, () =>
                u.RunEqualLengthAttestedSidecarSwap());

            RecordNegative("NEG-41-EQUAL-LENGTH-SIDECAR-SWAP-SEMANTIC-CROSS-D", "sidecar_swap", StreamFaultCode.EqualLengthSidecarSwap, () =>
                u.RunSemanticCrossDSidecarSwap());

            RecordNegative("NEG-42-EQUAL-LENGTH-SIDECAR-SWAP-SEMANTIC-LAB-META", "sidecar_swap", StreamFaultCode.EqualLengthSidecarSwap, () =>
                u.RunSemanticSameDLabSidecarSwap());

            RecordNegative("NEG-43-EQUAL-LENGTH-SIDECAR-SWAP-SEMANTIC-SIB", "sidecar_swap", StreamFaultCode.EqualLengthSidecarSwap, () =>
                u.RunSemanticSameDSibSidecarSwap());

            RecordNegative("NEG-44-EQUAL-LENGTH-SIDECAR-SWAP-SEMANTIC-D12-BIN", "sidecar_swap", StreamFaultCode.EqualLengthSidecarSwap, () =>
                u.RunSemanticD12BinSidecarSwap());

            RecordNegative("NEG-45-WRONG-SIDE-INVALID-ACTUAL-SIDE", "wrong_side", StreamFaultCode.WrongSide, () =>
                u.RunWrongSideInvalidByte());

            RecordNegative("NEG-46-WRONG-SIDE-SIB-SWAPPED-PERSPECTIVE", "wrong_side", StreamFaultCode.WrongSide, () =>
                u.RunWrongSideSibSwappedPerspective());

            RecordNegative("NEG-47-WRONG-SIDE-SIB-GROUP-DISAGREE", "wrong_side", StreamFaultCode.WrongSide, () =>
                u.RunWrongSideSibGroupDisagreement());

            RecordNegative("NEG-48-WRONG-SIDE-BIN-FORCED-PASS-SWAPPED", "wrong_side", StreamFaultCode.WrongSide, () =>
                u.RunWrongSideBinForcedPassSwapped());

            RecordNegative("NEG-49-WRONG-SIDE-D12-PARITY-VIOLATION", "wrong_side", StreamFaultCode.WrongSide, () =>
                u.RunWrongSideD12ParityViolation());

            RecordNegative("NEG-50-WRONG-SIDE-TERMINAL-SCORE-SIGN-INVERSION", "wrong_side", StreamFaultCode.WrongSide, () =>
                u.RunWrongSideTerminalSignInversion());

            RecordNegative("NEG-51-CHILD-TRANSPOSITION-SINGLE-CHILD-FLIP", "child_transposition", StreamFaultCode.ChildTransposition, () =>
                u.RunChildTranspositionFlip());

            RecordNegative("NEG-52-CHILD-TRANSPOSITION-CHILD0-TRANSPOSE", "child_transposition", StreamFaultCode.ChildTransposition, () =>
                u.RunChildTranspositionChild0());

            RecordNegative("NEG-53-INCOMPLETE-LEGAL-MOVE-SET-DROP-ONE", "incomplete_legal_set", StreamFaultCode.IncompleteLegalMoveSet, () =>
                u.RunIncompleteLegalMoveSetDropOne());

            RecordNegative("NEG-54-INCOMPLETE-LEGAL-MOVE-SET-SINGLE-CHILD", "incomplete_legal_set", StreamFaultCode.IncompleteLegalMoveSet, () =>
                u.RunIncompleteLegalMoveSetSingleChild());

            RecordNegative("NEG-55-DUPLICATE-CHILD-SQUARE", "incomplete_legal_set", StreamFaultCode.DuplicateChildSquare, () =>
                u.RunDuplicateChildSquare());

            RecordNegative("NEG-56-WRONG-ROLE-VAL-IN-TRAIN", "wrong_role", StreamFaultCode.WrongRole, () =>
                u.RunWrongRoleInTrain(u.ValEsFam, FamilyRole.ValEarlyStop));

            RecordNegative("NEG-57-WRONG-ROLE-TEST-SEALED-IN-TRAIN", "wrong_role", StreamFaultCode.WrongRole, () =>
                u.RunWrongRoleInTrain(u.TestFam, FamilyRole.TestSealed));

            RecordNegative("NEG-58-WRONG-ROLE-MANIFEST-VS-SIDECAR-MISMATCH", "wrong_role", StreamFaultCode.RoleManifestMismatch, () =>
                u.RunRoleManifestMismatch());

            RecordNegative("NEG-59-WRONG-ROLE-MPC-AUDIT-IN-MPC-FIT", "wrong_role", StreamFaultCode.DisjointPartitionViolation, () =>
                u.RunMpcAuditRowInMpcFit());

            RecordNegative("NEG-60-WRONG-ROLE-MPC-CONFIRM-IN-MPC-FIT", "wrong_role", StreamFaultCode.WrongRole, () =>
                u.RunMpcConfirmRowInMpcFit());

            RecordNegative("NEG-61-WRONG-ROLE-DEV-PLAY-IN-DEV-EXACT", "wrong_role", StreamFaultCode.WrongRole, () =>
                u.RunDevPlayRowInDevExact());

            RecordNegative("NEG-62-CONFLICTING-EXACTS-SAME-BOARD-TWO-SHARDS", "conflicting_exacts", StreamFaultCode.ConflictingExacts, () =>
                u.RunConflictingExactsTwoShards());

            RecordNegative("NEG-63-CONFLICTING-EXACTS-D4-ROTATED-LAB-VS-SIB", "conflicting_exacts", StreamFaultCode.ConflictingExacts, () =>
                u.RunConflictingExactsD4RotatedLabVsSib());

            RecordNegative("NEG-64-CONFLICTING-EXACTS-PASS-CONTINUATION-SIGN", "conflicting_exacts", StreamFaultCode.ConflictingExacts, () =>
                u.RunConflictingExactsPassContinuation());

            RecordNegative("NEG-65-INVALID-LABEL-MIDGAME-SENTINEL-EXACT", "invalid_label", StreamFaultCode.InvalidLabel, () =>
                u.ReadTrainCoreWithSentinelExact(SentinelExactPolicy.FailClosed));

            RecordNegative("NEG-66-INVALID-LABEL-BOUND-AND-TIMEOUT", "invalid_label", StreamFaultCode.InvalidLabel, () =>
                u.RunInvalidLabelBound());

            RecordNegative("NEG-67-PRE-PLY8-REJECTED", "lineage", StreamFaultCode.PrePly8Rejected, () =>
                u.RunPrePly8Rejected());

            int pos = cases.Count(c => c.Kind == "positive");
            int neg = cases.Count(c => c.Kind == "negative");
            int passed = cases.Count(c => c.Passed);
            int failed = cases.Count - passed;
            int missed = cases.Count(c => c.Kind == "negative" && c.ActualOutcome == "MISSED_GAP_ACCEPTED");

            return new FaultSuiteReport(
                RunKind: "CTL-04 / faults (synthetic fail-closed rehearsal)",
                GeneratedUtc: DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                ElapsedSeconds: Math.Round(sw.Elapsed.TotalSeconds, 3),
                SyntheticInputsOnly: true,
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
                Directory.Delete(root, recursive: true);
            }
        }
    }

    private static void AppendBytes(string path, byte[] extra)
    {
        using var fs = new FileStream(path, FileMode.Append, FileAccess.Write);
        fs.Write(extra);
    }

    /// <summary>Self-contained synthetic Othello corpus and manifest builder (zero Training data/ reads).</summary>
    internal sealed class SyntheticUniverse
    {
        public required string Root { get; init; }
        public required string ManifestPath { get; init; }
        public required FamilyPartitionManifest Manifest { get; init; }
        public required MpcExposedPartition MpcPartition { get; init; }

        public required string TrainLine1 { get; init; }
        public required string TrainLine2 { get; init; }
        public required string ValEsLine { get; init; }
        public required string ValDevExactLine { get; init; }
        public required string ValDevPlayLine { get; init; }
        public required string TestLine { get; init; }
        public required string MpcFitLine { get; init; }
        public required string MpcAuditLine { get; init; }
        public required string MpcConfirmLine { get; init; }
        public required string ResPrimaryLine { get; init; }

        public required BoardKey TrainFam1 { get; init; }
        public required BoardKey TrainFam2 { get; init; }
        public required BoardKey ValEsFam { get; init; }
        public required BoardKey ValDevExactFam { get; init; }
        public required BoardKey ValDevPlayFam { get; init; }
        public required BoardKey TestFam { get; init; }
        public required BoardKey MpcFitFam { get; init; }
        public required BoardKey MpcAuditFam { get; init; }
        public required BoardKey MpcConfirmFam { get; init; }
        public required BoardKey ResPrimaryFam { get; init; }

        public required ulong TrainBoard14Own { get; init; }
        public required ulong TrainBoard14Opp { get; init; }
        public required Board TrainParent14 { get; init; }
        public required Player TrainParent14Side { get; init; }
        public required Board TrainParent14Alt { get; init; }
        public required Player TrainParent14AltSide { get; init; }

        public required string CleanTrainDir { get; init; }
        public required RestrictedStreamAttestation CleanTrainAttestation { get; init; }
        public required AttestedBlindExclusionService CleanTrainExclusion { get; init; }

        public static SyntheticUniverse Build(string root)
        {
            // Find 10 real 10-ply legal lines with pairwise distinct ply-8 D4 canonical families AND distinct D14 boards.
            List<(string Line10, BoardKey Fam8, Board Board12, Player Side12, Board Board14, Player Side14)> found = CollectDistinctLines(10);

            var lines = found.Select(x => x.Line10).ToArray();
            var fams = found.Select(x => x.Fam8).ToArray();
            var roles = new (Split Split, FamilyRole Role)[]
            {
                (Split.Train, FamilyRole.TrainCore),
                (Split.Train, FamilyRole.TrainCore),
                (Split.Validation, FamilyRole.ValEarlyStop),
                (Split.Validation, FamilyRole.ValDevExact),
                (Split.Validation, FamilyRole.ValDevPlay),
                (Split.Test, FamilyRole.TestSealed),
                (Split.Mpc, FamilyRole.MpcExposed),
                (Split.Mpc, FamilyRole.MpcExposed),
                (Split.Mpc, FamilyRole.MpcSp05Confirm),
                (Split.Train, FamilyRole.ResSp05Primary),
            };

            string mfPath = Path.Combine(root, "synthetic_partition.tsv");
            var mfLines = new List<string> { "fam_hash\tmin_own\tmin_opp\tv6_split\trole\td3_line" };
            for (int i = 0; i < 10; i++)
            {
                mfLines.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{fams[i].FamilyHash:x16}\t{fams[i].MinOwn:x16}\t{fams[i].MinOpp:x16}\t{roles[i].Split}\t{FamilyPartitionManifest.FormatRole(roles[i].Role)}\t{lines[i][..16]}"));
            }

            File.WriteAllLines(mfPath, mfLines);
            FamilyPartitionManifest manifest = FamilyPartitionManifest.Load(mfPath, requireComplete: false);
            MpcExposedPartition mpcPartition = MpcExposedPartition.CreateVerified(manifest, [fams[6]], [fams[7]], "CUSTODIAN-SYN", "MPC-PART-SYN-01");

            // Build clean TRAIN_CORE directory with .bin (D14), .lab (D14), and .sib (D15 from parent D14).
            string cleanTrainDir = Path.Combine(root, "clean_train");
            Directory.CreateDirectory(cleanTrainDir);

            Board b0 = found[0].Board14;
            Player s0 = found[0].Side14;
            Board b1 = found[1].Board14;
            Player s1 = found[1].Side14;

            var binSamples = new[]
            {
                new Sample(b0.Discs(s0), b0.Discs(s0.Opponent()), 2),
                new Sample(b1.Discs(s1), b1.Discs(s1.Opponent()), -4),
            };
            var binProvs = new[]
            {
                MakeBinProv(1, fams[0], 0, s0, 14, FamilyRole.TrainCore, Split.Train),
                MakeBinProv(2, fams[1], 1, s1, 14, FamilyRole.TrainCore, Split.Train),
            };
            WriteBinPair(Path.Combine(cleanTrainDir, "train-d14.bin"), binSamples, binProvs);

            var labSamples = new[]
            {
                new LabeledSample(b0.Discs(s0), b0.Discs(s0.Opponent()), 250, LabeledKind.DeepHeuristic, 14, LabeledSource.RelabeledEgaroucid, 0, 75),
                new LabeledSample(b1.Discs(s1), b1.Discs(s1.Opponent()), -300, LabeledKind.DeepHeuristic, 14, LabeledSource.RelabeledEgaroucid, 0, 75),
            };
            var labProvs = new[]
            {
                MakeLabProv(10, fams[0], 0, s0, 14, FamilyRole.TrainCore, Split.Train, labSamples[0]),
                MakeLabProv(11, fams[1], 1, s1, 14, FamilyRole.TrainCore, Split.Train, labSamples[1]),
            };
            WriteLabPair(Path.Combine(cleanTrainDir, "new-train-d14.lab"), labSamples, labProvs);

            var (sib0, sibP0, _, _) = MakeValidSibGroup(b0, s0, fams[0], FamilyRole.TrainCore, Split.Train, exact: false, gameId: 100, rootId: 1);
            var (sib1, sibP1, _, _) = MakeValidSibGroup(b1, s1, fams[1], FamilyRole.TrainCore, Split.Train, exact: false, gameId: 101, rootId: 2);
            WriteSibPair(Path.Combine(cleanTrainDir, "sib-train-d15.sib"), [sib0, sib1], [.. sibP0, .. sibP1]);

            AttestedBlindExclusionService cleanExcl = new CustodianBlindExclusionBuilder(RestrictedStreamPurpose.TrainFitOrAcquisition, manifest)
                .AddProtectedPanelStartTranscript(FamilyRole.ResSp05Primary, lines[9])
                .AddExcludedBoard(FamilyRole.ValDevExact, found[3].Board14.Discs(found[3].Side14), found[3].Board14.Discs(found[3].Side14.Opponent()))
                .AddExcludedBoard(FamilyRole.ValEarlyStop, found[2].Board14.Discs(found[2].Side14), found[2].Board14.Discs(found[2].Side14.Opponent()))
                .Seal("CUSTODIAN-SYN", "EXCL-TRAIN-CLEAN");

            RestrictedStreamAttestation cleanAtt = BuildAttestation(
                "ATT-TRAIN-CLEAN", "CUSTODIAN-SYN", RestrictedStreamPurpose.TrainFitOrAcquisition,
                manifest, cleanExcl, cleanTrainDir,
                [
                    ("train-d14.bin", ShardFormat.Bin, "train", Split.Train, 14, 2, 0),
                    ("new-train-d14.lab", ShardFormat.Lab, "new", Split.Train, 14, 2, 0),
                    ("sib-train-d15.sib", ShardFormat.Sib, "sib", Split.Train, 15, sibP0.Length + sibP1.Length, 2),
                ],
                [
                    new RequiredCellSpec("train", 14, FamilyRole.TrainCore, ShardFormat.Bin, 1),
                    new RequiredCellSpec("new", 14, FamilyRole.TrainCore, ShardFormat.Lab, 1),
                    new RequiredCellSpec("sib", 15, FamilyRole.TrainCore, ShardFormat.Sib, 1),
                ]);

            return new SyntheticUniverse
            {
                Root = root,
                ManifestPath = mfPath,
                Manifest = manifest,
                MpcPartition = mpcPartition,
                TrainLine1 = lines[0],
                TrainLine2 = lines[1],
                ValEsLine = lines[2],
                ValDevExactLine = lines[3],
                ValDevPlayLine = lines[4],
                TestLine = lines[5],
                MpcFitLine = lines[6],
                MpcAuditLine = lines[7],
                MpcConfirmLine = lines[8],
                ResPrimaryLine = lines[9],
                TrainFam1 = fams[0],
                TrainFam2 = fams[1],
                ValEsFam = fams[2],
                ValDevExactFam = fams[3],
                ValDevPlayFam = fams[4],
                TestFam = fams[5],
                MpcFitFam = fams[6],
                MpcAuditFam = fams[7],
                MpcConfirmFam = fams[8],
                ResPrimaryFam = fams[9],
                TrainBoard14Own = b0.Discs(s0),
                TrainBoard14Opp = b0.Discs(s0.Opponent()),
                TrainParent14 = b0,
                TrainParent14Side = s0,
                TrainParent14Alt = b1,
                TrainParent14AltSide = s1,
                CleanTrainDir = cleanTrainDir,
                CleanTrainAttestation = cleanAtt,
                CleanTrainExclusion = cleanExcl,
            };
        }

        public RestrictedStreamReadResult ReadCleanTrainCore() =>
            RestrictedStreamReader.Read(CleanTrainDir, CleanTrainAttestation, Manifest, CleanTrainExclusion);

        public RestrictedStreamReadResult ReadTrainCoreWithMutatedAttestation(Func<RestrictedStreamAttestation, RestrictedStreamAttestation> mutate) =>
            RestrictedStreamReader.Read(CleanTrainDir, mutate(CleanTrainAttestation), Manifest, CleanTrainExclusion);

        public RestrictedStreamReadResult ReadTrainCoreWithMutatedArgs(IBlindExclusionService? exclusionOverride, bool useOverrideExclusion) =>
            RestrictedStreamReader.Read(CleanTrainDir, CleanTrainAttestation, Manifest, useOverrideExclusion ? exclusionOverride : CleanTrainExclusion);

        public RestrictedStreamReadResult ReadCleanPurpose(
            RestrictedStreamPurpose purpose,
            string transcript10,
            FamilyRole role,
            Split split,
            string prefix)
        {
            string dir = MakeSubDir($"clean-{purpose}");
            Provenance.TryCapturePly8Family(transcript10, out BoardKey fam, out Board b, out Player side);
            int d = BitOperations.PopCount(b.Black | b.White);
            var s = new Sample(b.Discs(side), b.Discs(side.Opponent()), 2);
            var p = MakeBinProv(1, fam, 0, side, d, role, split);
            string file = $"{prefix}-d{d:00}.bin";
            WriteBinPair(Path.Combine(dir, file), [s], [p]);

            var eb = new CustodianBlindExclusionBuilder(purpose, Manifest).AttestProtectedPanelsAudited();
            if (purpose == RestrictedStreamPurpose.TrainFitOrAcquisition) eb.AttestCrossRoleEvalAudited();
            AttestedBlindExclusionService excl = eb.Seal("CUSTODIAN-SYN", $"EXCL-{purpose}");

            RestrictedStreamAttestation att = BuildAttestation(
                $"ATT-{purpose}", "CUSTODIAN-SYN", purpose, Manifest, excl, dir,
                [(file, ShardFormat.Bin, prefix, split, d, 1, 0)],
                [new RequiredCellSpec(prefix, d, role, ShardFormat.Bin, 1)]);

            return RestrictedStreamReader.Read(dir, att, Manifest, excl);
        }

        public RestrictedStreamReadResult ReadCleanMpcHalf(RestrictedStreamPurpose purpose)
        {
            string dir = MakeSubDir($"clean-{purpose}");
            string line = purpose == RestrictedStreamPurpose.MpcExposedFit ? MpcFitLine : MpcAuditLine;
            Provenance.TryCapturePly8Family(line, out BoardKey fam, out Board b, out Player side);
            int d = BitOperations.PopCount(b.Black | b.White);
            var s = new Sample(b.Discs(side), b.Discs(side.Opponent()), 0);
            var p = MakeBinProv(1, fam, 0, side, d, FamilyRole.MpcExposed, Split.Mpc);
            string file = $"mpc-d{d:00}.bin";
            WriteBinPair(Path.Combine(dir, file), [s], [p]);

            AttestedBlindExclusionService excl = new CustodianBlindExclusionBuilder(purpose, Manifest, MpcPartition)
                .AttestProtectedPanelsAudited()
                .Seal("CUSTODIAN-SYN", $"EXCL-{purpose}");

            RestrictedStreamAttestation att = BuildAttestation(
                $"ATT-{purpose}", "CUSTODIAN-SYN", purpose, Manifest, excl, dir,
                [(file, ShardFormat.Bin, "mpc", Split.Mpc, d, 1, 0)],
                [new RequiredCellSpec("mpc", d, FamilyRole.MpcExposed, ShardFormat.Bin, 1)],
                mpcPartitionSha: MpcPartition.PartitionSha256Hex);

            return RestrictedStreamReader.Read(dir, att, Manifest, excl, MpcPartition);
        }

        public RestrictedStreamReadResult ReadTrainCoreWithCrossRoleBoardTransposition()
        {
            // Exclude TrainParent14Alt board (via D4-transposed VAL_DEV_EXACT board) -> drops 1 .bin row, 1 .lab row, AND whole sib1 group!
            AttestedBlindExclusionService excl = new CustodianBlindExclusionBuilder(RestrictedStreamPurpose.TrainFitOrAcquisition, Manifest)
                .AttestProtectedPanelsAudited()
                .AttestCrossRoleEvalAudited()
                .AddExcludedBoard(
                    FamilyRole.ValDevExact,
                    TrainingData.FlipHorizontal(TrainParent14Alt.Discs(TrainParent14AltSide)),
                    TrainingData.FlipHorizontal(TrainParent14Alt.Discs(TrainParent14AltSide.Opponent())))
                .Seal("CUSTODIAN-SYN", "EXCL-TRANSP-01");

            RestrictedStreamAttestation att = CleanTrainAttestation with
            {
                ExclusionDigestSha256Hex = excl.Attestation.ExclusionDigestSha256Hex,
            };

            return RestrictedStreamReader.Read(CleanTrainDir, att, Manifest, excl);
        }

        public void ReadTrainCoreWithAllBinRowsExcluded()
        {
            AttestedBlindExclusionService excl = new CustodianBlindExclusionBuilder(RestrictedStreamPurpose.TrainFitOrAcquisition, Manifest)
                .AttestProtectedPanelsAudited()
                .AttestCrossRoleEvalAudited()
                .AddExcludedBoard(FamilyRole.ValDevExact, TrainParent14.Discs(TrainParent14Side), TrainParent14.Discs(TrainParent14Side.Opponent()))
                .AddExcludedBoard(FamilyRole.ValDevExact, TrainParent14Alt.Discs(TrainParent14AltSide), TrainParent14Alt.Discs(TrainParent14AltSide.Opponent()))
                .Seal("CUSTODIAN-SYN", "EXCL-ALL-BIN");

            RestrictedStreamAttestation att = CleanTrainAttestation with
            {
                ExclusionDigestSha256Hex = excl.Attestation.ExclusionDigestSha256Hex,
            };

            RestrictedStreamReader.Read(CleanTrainDir, att, Manifest, excl);
        }

        public void RunOnClonedTrainFixture(string tag, Action<string, RestrictedStreamAttestation> tamper)
        {
            string dir = MakeSubDir(tag);
            foreach (string f in Directory.GetFiles(CleanTrainDir))
            {
                File.Copy(f, Path.Combine(dir, Path.GetFileName(f)));
            }

            tamper(dir, CleanTrainAttestation);
            RestrictedStreamReader.Read(dir, CleanTrainAttestation, Manifest, CleanTrainExclusion);
        }

        public void RunEqualLengthAttestedSidecarSwap()
        {
            string dir = MakeSubDir("eq-swap-att");
            var s1 = new LabeledSample(TrainBoard14Own, TrainBoard14Opp, 200, LabeledKind.DeepHeuristic, 14, LabeledSource.RelabeledEgaroucid, 0, 75);
            var s2 = new LabeledSample(TrainParent14Alt.Discs(TrainParent14AltSide), TrainParent14Alt.Discs(TrainParent14AltSide.Opponent()), -200, LabeledKind.DeepHeuristic, 14, LabeledSource.RelabeledEgaroucid, 0, 75);
            var p1 = MakeLabProv(1, TrainFam1, 0, TrainParent14Side, 14, FamilyRole.TrainCore, Split.Train, s1);
            var p2 = MakeLabProv(2, TrainFam2, 1, TrainParent14AltSide, 14, FamilyRole.TrainCore, Split.Train, s2);
            string f1 = Path.Combine(dir, "new-train-d14-s01.lab");
            string f2 = Path.Combine(dir, "new-train-d14-s02.lab");
            WriteLabPair(f1, [s1], [p1]);
            WriteLabPair(f2, [s2], [p2]);

            RestrictedStreamAttestation att = BuildAttestation(
                "ATT-EQ-SWAP", "CUSTODIAN-SYN", RestrictedStreamPurpose.TrainFitOrAcquisition,
                Manifest, CleanTrainExclusion, dir,
                [
                    ("new-train-d14-s01.lab", ShardFormat.Lab, "new", Split.Train, 14, 1, 0),
                    ("new-train-d14-s02.lab", ShardFormat.Lab, "new", Split.Train, 14, 1, 0),
                ],
                [new RequiredCellSpec("new", 14, FamilyRole.TrainCore, ShardFormat.Lab, 1)]);

            // Swap equal-length .prov files AFTER sealing attestation!
            byte[] prov1 = File.ReadAllBytes(f1 + ".prov");
            byte[] prov2 = File.ReadAllBytes(f2 + ".prov");
            File.WriteAllBytes(f1 + ".prov", prov2);
            File.WriteAllBytes(f2 + ".prov", prov1);

            RestrictedStreamReader.Read(dir, att, Manifest, CleanTrainExclusion);
        }

        public void RunSemanticCrossDSidecarSwap()
        {
            string dir = MakeSubDir("sem-swap-d");
            var s14 = new Sample(TrainBoard14Own, TrainBoard14Opp, 2);
            var p16 = MakeBinProv(1, TrainFam1, 0, TrainParent14Side, 16, FamilyRole.TrainCore, Split.Train);
            string p = Path.Combine(dir, "train-d14.bin");
            WriteBinPair(p, [s14], [p16]);
            RestrictedStreamReader.ValidateShardPairSemantics(p, p + ".prov", ShardFormat.Bin, RestrictedStreamPurpose.TrainFitOrAcquisition, 14, Manifest, CleanTrainExclusion);
        }

        public void RunSemanticSameDLabSidecarSwap()
        {
            string dir = MakeSubDir("sem-swap-lab");
            var s14 = new LabeledSample(TrainBoard14Own, TrainBoard14Opp, 200, LabeledKind.DeepHeuristic, 14, LabeledSource.RelabeledEgaroucid, 0, 75);
            var s16 = s14 with { Depth = 16, UncertaintyCenti = 50 };
            var p16 = MakeLabProv(2, TrainFam2, 1, TrainParent14AltSide, 14, FamilyRole.TrainCore, Split.Train, s16);
            string p = Path.Combine(dir, "new-train-d14.lab");
            WriteLabPair(p, [s14], [p16]);
            RestrictedStreamReader.ValidateShardPairSemantics(p, p + ".prov", ShardFormat.Lab, RestrictedStreamPurpose.TrainFitOrAcquisition, 14, Manifest, CleanTrainExclusion);
        }

        public void RunSemanticSameDSibSidecarSwap()
        {
            string dir = MakeSubDir("sem-swap-sib");
            // Find two distinct parents at the same disc count with the exact same number of legal moves!
            (Board pA, Player sA, Board pB, Player sB) = FindEqualMoveCountParents(TrainParent14, TrainParent14Side, TrainParent14Alt, TrainParent14AltSide);
            int childDiscs = BitOperations.PopCount(pA.Black | pA.White) + 1;
            var (gA, _, _, _) = MakeValidSibGroup(pA, sA, TrainFam1, FamilyRole.TrainCore, Split.Train, exact: false);
            var (_, provB, _, _) = MakeValidSibGroup(pB, sB, TrainFam2, FamilyRole.TrainCore, Split.Train, exact: false);
            string p = Path.Combine(dir, $"sib-train-d{childDiscs:00}.sib");
            WriteSibPair(p, [gA], provB);
            RestrictedStreamReader.ValidateShardPairSemantics(p, p + ".prov", ShardFormat.Sib, RestrictedStreamPurpose.TrainFitOrAcquisition, childDiscs, Manifest, CleanTrainExclusion);
        }

        public void RunSemanticD12BinSidecarSwap()
        {
            string dir = MakeSubDir("sem-swap-d12");
            Provenance.TryCapturePly8Family(TrainLine1[..16], out BoardKey fam1, out Board b12a, out Player s12a);
            Provenance.TryCapturePly8Family(TrainLine2[..16], out BoardKey fam2, out _, out _);
            var s = new Sample(b12a.Discs(s12a), b12a.Discs(s12a.Opponent()), 2);
            // Sidecar belongs to TrainLine2 (same D=12, same role, same split, same side=0, different ply-8 game!).
            var swappedProv = MakeBinProv(2, fam2, 0, Player.Black, 12, FamilyRole.TrainCore, Split.Train);
            string p = Path.Combine(dir, "train-d12.bin");
            WriteBinPair(p, [s], [swappedProv]);
            RestrictedStreamReader.ValidateShardPairSemantics(p, p + ".prov", ShardFormat.Bin, RestrictedStreamPurpose.TrainFitOrAcquisition, 12, Manifest, CleanTrainExclusion);
        }

        public void RunWrongSideInvalidByte()
        {
            string dir = MakeSubDir("wrong-side-byte");
            var s = new Sample(TrainBoard14Own, TrainBoard14Opp, 2);
            var p = MakeBinProv(1, TrainFam1, 0, TrainParent14Side, 14, FamilyRole.TrainCore, Split.Train) with { ActualSide = 2 };
            ReadSingleBinAsAttested(dir, "train-d14.bin", 14, [s], [p]);
        }

        public void RunWrongSideSibSwappedPerspective()
        {
            string dir = MakeSubDir("wrong-side-sib-swap");
            var (grp, provs, _, _) = MakeValidSibGroup(TrainParent14, TrainParent14Side, TrainFam1, FamilyRole.TrainCore, Split.Train, exact: false);
            var bad = (LabeledSample[])grp.Children.Clone();
            bad[0] = bad[0] with { Own = bad[0].Opponent, Opponent = bad[0].Own };
            ReadSingleSibAsAttested(dir, "sib-train-d15.sib", 15, [new SiblingGroup(grp.ChildDiscs, grp.Flags, bad)], provs);
        }

        public void RunWrongSideSibGroupDisagreement()
        {
            string dir = MakeSubDir("wrong-side-sib-disagree");
            var (grp, provs, _, _) = MakeValidSibGroup(TrainParent14, TrainParent14Side, TrainFam1, FamilyRole.TrainCore, Split.Train, exact: false);
            provs[1] = provs[1] with { ActualSide = (byte)(provs[0].ActualSide ^ 1) };
            ReadSingleSibAsAttested(dir, "sib-train-d15.sib", 15, [grp], provs);
        }

        public void RunWrongSideBinForcedPassSwapped()
        {
            string dir = MakeSubDir("wrong-side-bin-pass");
            // Construct 14-disc board where Own has 0 legal moves and Opp has legal moves (wrong side stored!).
            // Corner block: Opp at a1..a8 (8 discs) + b1..b4 (4 discs), Own at b5, b6 (2 discs) -> wait: test legal moves explicitly!
            // Simpler: Own = 12 discs in corner/top-left block with no adjacent opp? Even simpler:
            // Opp = a1..h1 (row 0, 8 discs) + a2..d2 (4 discs) = 12 discs; Own = e2, f2 (2 discs) -> Own has 0 moves if Opp surrounds? No, Own at a1 (corner) + 11 discs?
            // Exact verified construction: Own = a1..d1 + a2..d2 + a3..c3 (11 discs) + h8? Let's put Own = b1..g1 (6) + b2..g2 (6) = 12 discs?
            // Easiest guaranteed 14-disc forced-pass board:
            // Opp = row 0 (a1..h1 = 8 discs) | a2 | h2 (10 discs? No: put Opp at a1..g1 (7), a2..f2 (6) = 13 discs, Own at h1 (1 disc) ->
            // Own at h1 is adjacent to g1(Opp) -> flips g1..b1 into a1? No, a1 is Opp! Wait: if a1 is empty, Own at h1 plays a1!
            // So put Opp at a1 (corner) + b1..g1 + a2..f2 (13 discs), Own at h1 (1 disc): Own at h1 has NO empty beyond Opp, so Own has 0 legal moves;
            // Opp at f2/g1/etc. plays h2 (15) flipping? No, h1 is corner, can't flip h1!
            // Put Own at g1 (bit 6) and Opp at a1..f1 (6) + a2..g2 (7) = 13 discs -> total 14 discs!
            // Check: Own={g1(6)}, Opp={a1..f1, a2..g2}.
            // Can Own(g1) play? Neighbors of g1 in Opp: f1(5)->e1..a1(no empty!), f2(13)->e3(empty! Wait f2->e3 is legal for Own!).
            // Put Own={b1(1), c1(2), ..., g1(6)} (6 discs) + {b2..g2} (6 discs) = 12 discs, Opp={a1(0), h1(7)} = 2 discs -> wait: Opp at a1 flips b1..g1 into h1? No h1 is Opp!
            // Use bitboards directly: Own = a1..a8 (col 0, 8 discs) | b1..b5 (5 discs) = 13 discs, Opp = c1 (1 disc) -> wait:
            // Opp at c1 can flip b1 into a1? No a1 is Own! Swap Own & Opp:
            // Put Opp = a1 (0), Own = b1..g1 (6) + b2..g2 (6) + a2 (1) = 13 discs -> total 14 discs!
            // Check LegalMoves(Own, Opp): Opp has ONLY a1(0) (corner!), so Own CANNOT flank Opp -> Own has ZERO legal moves!
            // Check LegalMoves(Opp, Own): Opp at a1(0) flanks b1..g1 -> h1(7) IS LEGAL! And flanks a2 -> a3(16) IS LEGAL!
            ulong opp = 1UL << 0; // a1 (1 disc)
            ulong own = ((1UL << 1) | (1UL << 2) | (1UL << 3) | (1UL << 4) | (1UL << 5) | (1UL << 6)) // b1..g1 (6)
                      | ((1UL << 8) | (1UL << 9) | (1UL << 10) | (1UL << 11) | (1UL << 12) | (1UL << 13) | (1UL << 14)); // a2..g2 (7) -> total 13 Own + 1 Opp = 14 discs!
            if (BitOperations.PopCount(own | opp) != 14 || Bitboards.LegalMoves(own, opp) != 0 || Bitboards.LegalMoves(opp, own) == 0)
            {
                throw new InvalidOperationException("Failed to construct 14-disc forced-pass test board.");
            }

            var s = new Sample(own, opp, 2);
            var p = MakeBinProv(1, TrainFam1, 0, Player.Black, 14, FamilyRole.TrainCore, Split.Train);
            ReadSingleBinAsAttested(dir, "train-d14.bin", 14, [s], [p]);
        }

        public void RunWrongSideD12ParityViolation()
        {
            string dir = MakeSubDir("wrong-side-d12");
            Provenance.TryCapturePly8Family(TrainLine1[..16], out BoardKey fam, out Board b12, out Player s12);
            var s = new Sample(b12.Discs(s12), b12.Discs(s12.Opponent()), 2);
            // PassFlags=0 at D=12 requires ActualSide=0 (Black), plant ActualSide=1 (White)!
            var p = MakeBinProv(1, fam, 0, Player.White, 12, FamilyRole.TrainCore, Split.Train);
            ReadSingleBinAsAttested(dir, "train-d12.bin", 12, [s], [p]);
        }

        public void RunWrongSideTerminalSignInversion()
        {
            string dir = MakeSubDir("wrong-side-term");
            // 14-disc double-pass terminal board: Own = 10 isolated discs on rank 0/1, Opp = 4 isolated discs on rank 7 (zero legal moves for either!).
            ulong own = 0x0000_0000_0000_03FFUL; // 10 discs (bits 0..9)
            ulong opp = 0xF000_0000_0000_0000UL; // 4 discs (bits 60..63)
            int finalScore = LabeledData.FinalScore(own, opp); // +56
            // Plant negated score (-5600 instead of +5600)!
            var s = new LabeledSample(own, opp, (short)(-finalScore * 100), LabeledKind.ExactEndgame, 50, LabeledSource.RelabeledEgaroucid, 0, 0);
            var p = MakeLabProv(1, TrainFam1, 0, Player.Black, 14, FamilyRole.TrainCore, Split.Train, s);
            ReadSingleLabAsAttested(dir, "new-train-d14.lab", 14, [s], [p]);
        }

        public void RunChildTranspositionFlip()
        {
            string dir = MakeSubDir("child-transp-flip");
            var (grp, provs, _, _) = MakeValidSibGroup(TrainParent14, TrainParent14Side, TrainFam1, FamilyRole.TrainCore, Split.Train, exact: false);
            var bad = (LabeledSample[])grp.Children.Clone();
            bad[1] = bad[1] with
            {
                Own = TrainingData.FlipHorizontal(bad[1].Own),
                Opponent = TrainingData.FlipHorizontal(bad[1].Opponent),
            };
            ReadSingleSibAsAttested(dir, "sib-train-d15.sib", 15, [new SiblingGroup(grp.ChildDiscs, grp.Flags, bad)], provs);
        }

        public void RunChildTranspositionChild0()
        {
            string dir = MakeSubDir("child-transp-0");
            var (grp, provs, _, _) = MakeValidSibGroup(TrainParent14, TrainParent14Side, TrainFam1, FamilyRole.TrainCore, Split.Train, exact: false);
            var bad = (LabeledSample[])grp.Children.Clone();
            bad[0] = bad[0] with
            {
                Own = TrainingData.Transpose(bad[0].Own),
                Opponent = TrainingData.Transpose(bad[0].Opponent),
            };
            ReadSingleSibAsAttested(dir, "sib-train-d15.sib", 15, [new SiblingGroup(grp.ChildDiscs, grp.Flags, bad)], provs);
        }

        public void RunIncompleteLegalMoveSetDropOne()
        {
            string dir = MakeSubDir("incomplete-legal-drop1");
            var (grp, provs, _, _) = MakeValidSibGroup(TrainParent14, TrainParent14Side, TrainFam1, FamilyRole.TrainCore, Split.Train, exact: false);
            var incomplete = new SiblingGroup(grp.ChildDiscs, grp.Flags, grp.Children[..^1]);
            ReadSingleSibAsAttested(dir, "sib-train-d15.sib", 15, [incomplete], provs[..^1]);
        }

        public void RunIncompleteLegalMoveSetSingleChild()
        {
            string dir = MakeSubDir("incomplete-legal-1child");
            var (grp, provs, _, _) = MakeValidSibGroup(TrainParent14, TrainParent14Side, TrainFam1, FamilyRole.TrainCore, Split.Train, exact: false);
            var single = new SiblingGroup(grp.ChildDiscs, grp.Flags, grp.Children[..1]);
            ReadSingleSibAsAttested(dir, "sib-train-d15.sib", 15, [single], provs[..1]);
        }

        public void RunDuplicateChildSquare()
        {
            string dir = MakeSubDir("dup-child-sq");
            var (grp, provs, _, _) = MakeValidSibGroup(TrainParent14, TrainParent14Side, TrainFam1, FamilyRole.TrainCore, Split.Train, exact: false);
            var badChildren = (LabeledSample[])grp.Children.Clone();
            badChildren[^1] = badChildren[0];
            provs[^1] = provs[0];
            ReadSingleSibAsAttested(dir, "sib-train-d15.sib", 15, [new SiblingGroup(grp.ChildDiscs, grp.Flags, badChildren)], provs);
        }

        public void RunWrongRoleInTrain(BoardKey badFam, FamilyRole badRole)
        {
            string dir = MakeSubDir($"wrong-role-{badRole}");
            var s = new Sample(TrainBoard14Own, TrainBoard14Opp, 2);
            var p = MakeBinProv(1, badFam, 0, TrainParent14Side, 14, badRole, Split.Train);
            ReadSingleBinAsAttested(dir, "train-d14.bin", 14, [s], [p]);
        }

        public void RunRoleManifestMismatch()
        {
            string dir = MakeSubDir("role-manifest-mismatch");
            var s = new Sample(TrainBoard14Own, TrainBoard14Opp, 2);
            // Family is TestSealed in manifest, but sidecar lies and claims TrainCore!
            var p = MakeBinProv(1, TestFam, 0, TrainParent14Side, 14, FamilyRole.TrainCore, Split.Train);
            ReadSingleBinAsAttested(dir, "train-d14.bin", 14, [s], [p]);
        }

        public void RunMpcAuditRowInMpcFit()
        {
            string dir = MakeSubDir("mpc-audit-in-fit");
            Provenance.TryCapturePly8Family(MpcAuditLine, out BoardKey auditFam, out Board b, out Player side);
            int d = BitOperations.PopCount(b.Black | b.White);
            var s = new Sample(b.Discs(side), b.Discs(side.Opponent()), 0);
            var p = MakeBinProv(1, auditFam, 0, side, d, FamilyRole.MpcExposed, Split.Mpc);
            string file = $"mpc-d{d:00}.bin";
            WriteBinPair(Path.Combine(dir, file), [s], [p]);

            AttestedBlindExclusionService excl = new CustodianBlindExclusionBuilder(RestrictedStreamPurpose.MpcExposedFit, Manifest, MpcPartition)
                .AttestProtectedPanelsAudited()
                .Seal("CUSTODIAN-SYN", "EXCL-MPC-FIT-BAD");

            RestrictedStreamAttestation att = BuildAttestation(
                "ATT-MPC-FIT-BAD", "CUSTODIAN-SYN", RestrictedStreamPurpose.MpcExposedFit, Manifest, excl, dir,
                [(file, ShardFormat.Bin, "mpc", Split.Mpc, d, 1, 0)],
                [new RequiredCellSpec("mpc", d, FamilyRole.MpcExposed, ShardFormat.Bin, 1)],
                mpcPartitionSha: MpcPartition.PartitionSha256Hex);

            RestrictedStreamReader.Read(dir, att, Manifest, excl, MpcPartition);
        }

        public void RunMpcConfirmRowInMpcFit()
        {
            string dir = MakeSubDir("mpc-confirm-in-fit");
            Provenance.TryCapturePly8Family(MpcConfirmLine, out BoardKey confFam, out Board b, out Player side);
            int d = BitOperations.PopCount(b.Black | b.White);
            var s = new Sample(b.Discs(side), b.Discs(side.Opponent()), 0);
            var p = MakeBinProv(1, confFam, 0, side, d, FamilyRole.MpcSp05Confirm, Split.Mpc);
            string file = $"mpc-d{d:00}.bin";
            WriteBinPair(Path.Combine(dir, file), [s], [p]);

            AttestedBlindExclusionService excl = new CustodianBlindExclusionBuilder(RestrictedStreamPurpose.MpcExposedFit, Manifest, MpcPartition)
                .AttestProtectedPanelsAudited()
                .Seal("CUSTODIAN-SYN", "EXCL-MPC-CONF-BAD");

            RestrictedStreamAttestation att = BuildAttestation(
                "ATT-MPC-CONF-BAD", "CUSTODIAN-SYN", RestrictedStreamPurpose.MpcExposedFit, Manifest, excl, dir,
                [(file, ShardFormat.Bin, "mpc", Split.Mpc, d, 1, 0)],
                [new RequiredCellSpec("mpc", d, FamilyRole.MpcExposed, ShardFormat.Bin, 1)],
                mpcPartitionSha: MpcPartition.PartitionSha256Hex);

            RestrictedStreamReader.Read(dir, att, Manifest, excl, MpcPartition);
        }

        public void RunDevPlayRowInDevExact()
        {
            string dir = MakeSubDir("dev-play-in-exact");
            Provenance.TryCapturePly8Family(ValDevPlayLine, out BoardKey playFam, out Board b, out Player side);
            int d = BitOperations.PopCount(b.Black | b.White);
            var s = new Sample(b.Discs(side), b.Discs(side.Opponent()), 2);
            var p = MakeBinProv(1, playFam, 0, side, d, FamilyRole.ValDevPlay, Split.Validation);
            string file = $"val_dev_exact-d{d:00}.bin";
            WriteBinPair(Path.Combine(dir, file), [s], [p]);

            AttestedBlindExclusionService excl = new CustodianBlindExclusionBuilder(RestrictedStreamPurpose.ExposedDevExactDecision, Manifest)
                .AttestProtectedPanelsAudited()
                .Seal("CUSTODIAN-SYN", "EXCL-DEV-EXACT-BAD");

            RestrictedStreamAttestation att = BuildAttestation(
                "ATT-DEV-EXACT-BAD", "CUSTODIAN-SYN", RestrictedStreamPurpose.ExposedDevExactDecision, Manifest, excl, dir,
                [(file, ShardFormat.Bin, "val_dev_exact", Split.Validation, d, 1, 0)],
                [new RequiredCellSpec("val_dev_exact", d, FamilyRole.ValDevExact, ShardFormat.Bin, 1)]);

            RestrictedStreamReader.Read(dir, att, Manifest, excl);
        }

        public void RunConflictingExactsTwoShards()
        {
            string dir = MakeSubDir("conflict-exact-2shards");
            var s1 = new LabeledSample(TrainBoard14Own, TrainBoard14Opp, 200, LabeledKind.ExactEndgame, 50, LabeledSource.RelabeledEgaroucid, 0, 0);
            var s2 = new LabeledSample(TrainBoard14Own, TrainBoard14Opp, -200, LabeledKind.ExactEndgame, 50, LabeledSource.SelfPlayRoot, 0, 0);
            var p1 = MakeLabProv(1, TrainFam1, 0, TrainParent14Side, 14, FamilyRole.TrainCore, Split.Train, s1);
            var p2 = MakeLabProv(2, TrainFam1, 1, TrainParent14Side, 14, FamilyRole.TrainCore, Split.Train, s2);
            WriteLabPair(Path.Combine(dir, "new-train-d14.lab"), [s1], [p1]);
            WriteLabPair(Path.Combine(dir, "self-train-d14.lab"), [s2], [p2]);

            RestrictedStreamAttestation att = BuildAttestation(
                "ATT-CONF-2S", "CUSTODIAN-SYN", RestrictedStreamPurpose.TrainFitOrAcquisition, Manifest, CleanTrainExclusion, dir,
                [
                    ("new-train-d14.lab", ShardFormat.Lab, "new", Split.Train, 14, 1, 0),
                    ("self-train-d14.lab", ShardFormat.Lab, "self", Split.Train, 14, 1, 0),
                ],
                [new RequiredCellSpec("new", 14, FamilyRole.TrainCore, ShardFormat.Lab, 1)]);

            RestrictedStreamReader.Read(dir, att, Manifest, CleanTrainExclusion);
        }

        public void RunConflictingExactsD4RotatedLabVsSib()
        {
            string dir = MakeSubDir("conflict-exact-d4");
            var (grp, sibProvs, _, _) = MakeValidSibGroup(TrainParent14, TrainParent14Side, TrainFam1, FamilyRole.TrainCore, Split.Train, exact: true);
            LabeledSample child0 = grp.Children[0];
            // Create a D4-rotated copy of child0 in a .lab shard with a DIFFERENT exact score!
            var rotatedLab = new LabeledSample(
                TrainingData.FlipVertical(TrainingData.Transpose(child0.Own)),
                TrainingData.FlipVertical(TrainingData.Transpose(child0.Opponent)),
                (short)(child0.ScoreCenti + 200),
                LabeledKind.ExactEndgame,
                (byte)(64 - 15),
                LabeledSource.RelabeledEgaroucid,
                child0.Flags,
                0);
            var labProv = MakeLabProv(99, TrainFam1, 0, Player.White, 15, FamilyRole.TrainCore, Split.Train, rotatedLab);
            WriteLabPair(Path.Combine(dir, "new-train-d15.lab"), [rotatedLab], [labProv]);
            WriteSibPair(Path.Combine(dir, "sib-train-d15.sib"), [grp], sibProvs);

            RestrictedStreamAttestation att = BuildAttestation(
                "ATT-CONF-D4", "CUSTODIAN-SYN", RestrictedStreamPurpose.TrainFitOrAcquisition, Manifest, CleanTrainExclusion, dir,
                [
                    ("new-train-d15.lab", ShardFormat.Lab, "new", Split.Train, 15, 1, 0),
                    ("sib-train-d15.sib", ShardFormat.Sib, "sib", Split.Train, 15, sibProvs.Length, 1),
                ],
                [
                    new RequiredCellSpec("new", 15, FamilyRole.TrainCore, ShardFormat.Lab, 1),
                    new RequiredCellSpec("sib", 15, FamilyRole.TrainCore, ShardFormat.Sib, 1),
                ]);

            RestrictedStreamReader.Read(dir, att, Manifest, CleanTrainExclusion);
        }

        public void RunConflictingExactsPassContinuation()
        {
            string dir = MakeSubDir("conflict-exact-pass");
            // 14-disc forced-pass board: Own has 0 legal moves, Opp has legal moves.
            ulong opp = 1UL << 0;
            ulong own = ((1UL << 1) | (1UL << 2) | (1UL << 3) | (1UL << 4) | (1UL << 5) | (1UL << 6))
                      | ((1UL << 8) | (1UL << 9) | (1UL << 10) | (1UL << 11) | (1UL << 12) | (1UL << 13) | (1UL << 14));
            // Forced-pass board (own, opp) with Flags=1 claims Exact +400;
            // its pass continuation (opp, own) MUST be -400, so planting +400 is a mathematical exact conflict!
            var sPass = new LabeledSample(own, opp, 400, LabeledKind.ExactEndgame, 50, LabeledSource.ForcedPass, Flags: 1, UncertaintyCenti: 0);
            var sCont = new LabeledSample(opp, own, 400, LabeledKind.ExactEndgame, 50, LabeledSource.RelabeledEgaroucid, Flags: 0, UncertaintyCenti: 0);
            var p1 = MakeLabProv(1, TrainFam1, 0, Player.Black, 14, FamilyRole.TrainCore, Split.Train, sPass) with { PassFlags = 1 };
            var p2 = MakeLabProv(2, TrainFam1, 1, Player.White, 14, FamilyRole.TrainCore, Split.Train, sCont);
            ReadSingleLabAsAttested(dir, "new-train-d14.lab", 14, [sPass, sCont], [p1, p2]);
        }

        public RestrictedStreamReadResult ReadTrainCoreWithSentinelExact(SentinelExactPolicy policy)
        {
            string dir = MakeSubDir($"sentinel-{policy}");
            var (goodGrp, goodProvs, _, _) = MakeValidSibGroup(TrainParent14, TrainParent14Side, TrainFam1, FamilyRole.TrainCore, Split.Train, exact: false, gameId: 1, rootId: 1);
            var (badGrp, badProvs, _, _) = MakeValidSibGroup(TrainParent14Alt, TrainParent14AltSide, TrainFam2, FamilyRole.TrainCore, Split.Train, exact: false, gameId: 2, rootId: 2);
            // Plant selective midgame WinScoreSentinel ExactEndgame (AchievedDepth=14 < 64-15=49) on child 0 of badGrp!
            badGrp.Children[0] = badGrp.Children[0] with { Kind = LabeledKind.ExactEndgame, ScoreCenti = 6400, Depth = 14, UncertaintyCenti = 0 };
            badProvs[0] = badProvs[0] with { Kind = (byte)LabeledKind.ExactEndgame, AchievedDepth = 14, UncertaintyCenti = 0 };

            ProvenanceRecord[] allProvs = [.. goodProvs, .. badProvs];
            WriteSibPair(Path.Combine(dir, "sib-train-d15.sib"), [goodGrp, badGrp], allProvs);

            RestrictedStreamAttestation att = BuildAttestation(
                $"ATT-SENTINEL-{policy}", "CUSTODIAN-SYN", RestrictedStreamPurpose.TrainFitOrAcquisition, Manifest, CleanTrainExclusion, dir,
                [("sib-train-d15.sib", ShardFormat.Sib, "sib", Split.Train, 15, allProvs.Length, 2)],
                [new RequiredCellSpec("sib", 15, FamilyRole.TrainCore, ShardFormat.Sib, 1)],
                sentinelPolicy: policy);

            return RestrictedStreamReader.Read(dir, att, Manifest, CleanTrainExclusion);
        }

        public void RunInvalidLabelBound()
        {
            string dir = MakeSubDir("invalid-bound");
            var s = new LabeledSample(TrainBoard14Own, TrainBoard14Opp, 200, LabeledKind.Bound, 14, LabeledSource.RelabeledEgaroucid, Flags: 2, UncertaintyCenti: 6400);
            var p = MakeLabProv(1, TrainFam1, 0, TrainParent14Side, 14, FamilyRole.TrainCore, Split.Train, s);
            ReadSingleLabAsAttested(dir, "new-train-d14.lab", 14, [s], [p]);
        }

        public void RunPrePly8Rejected()
        {
            string dir = MakeSubDir("pre-ply8");
            Board b = Board.Initial.Play(Player.Black, Square.Parse("d3"));
            var s = new Sample(b.White, b.Black, 0);
            var p = MakeBinProv(1, TrainFam1, 0, Player.White, 5, FamilyRole.TrainCore, Split.Train);
            ReadSingleBinAsAttested(dir, "train-d05.bin", 5, [s], [p]);
        }

        private void ReadSingleBinAsAttested(string dir, string file, int d, Sample[] samples, ProvenanceRecord[] provs)
        {
            WriteBinPair(Path.Combine(dir, file), samples, provs);
            RestrictedStreamAttestation att = BuildAttestation(
                "ATT-SINGLE-BIN", "CUSTODIAN-SYN", RestrictedStreamPurpose.TrainFitOrAcquisition, Manifest, CleanTrainExclusion, dir,
                [(file, ShardFormat.Bin, "train", Split.Train, d, samples.Length, 0)],
                [new RequiredCellSpec("train", d, FamilyRole.TrainCore, ShardFormat.Bin, 1)]);
            RestrictedStreamReader.Read(dir, att, Manifest, CleanTrainExclusion);
        }

        private void ReadSingleLabAsAttested(string dir, string file, int d, LabeledSample[] samples, ProvenanceRecord[] provs)
        {
            WriteLabPair(Path.Combine(dir, file), samples, provs);
            RestrictedStreamAttestation att = BuildAttestation(
                "ATT-SINGLE-LAB", "CUSTODIAN-SYN", RestrictedStreamPurpose.TrainFitOrAcquisition, Manifest, CleanTrainExclusion, dir,
                [(file, ShardFormat.Lab, "new", Split.Train, d, samples.Length, 0)],
                [new RequiredCellSpec("new", d, FamilyRole.TrainCore, ShardFormat.Lab, 1)]);
            RestrictedStreamReader.Read(dir, att, Manifest, CleanTrainExclusion);
        }

        private void ReadSingleSibAsAttested(string dir, string file, int d, SiblingGroup[] groups, ProvenanceRecord[] provs)
        {
            WriteSibPair(Path.Combine(dir, file), groups, provs);
            RestrictedStreamAttestation att = BuildAttestation(
                "ATT-SINGLE-SIB", "CUSTODIAN-SYN", RestrictedStreamPurpose.TrainFitOrAcquisition, Manifest, CleanTrainExclusion, dir,
                [(file, ShardFormat.Sib, "sib", Split.Train, d, provs.Length, groups.Length)],
                [new RequiredCellSpec("sib", d, FamilyRole.TrainCore, ShardFormat.Sib, 1)]);
            RestrictedStreamReader.Read(dir, att, Manifest, CleanTrainExclusion);
        }

        private string MakeSubDir(string name)
        {
            string p = Path.Combine(Root, name + "-" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(p);
            return p;
        }

        public static RestrictedStreamAttestation BuildAttestation(
            string id,
            string custodian,
            RestrictedStreamPurpose purpose,
            FamilyPartitionManifest manifest,
            IBlindExclusionService exclusion,
            string dir,
            (string File, ShardFormat Format, string Prefix, Split Split, int Discs, long Records, long Groups)[] shards,
            RequiredCellSpec[] requiredCells,
            string? mpcPartitionSha = null,
            SentinelExactPolicy sentinelPolicy = SentinelExactPolicy.FailClosed)
        {
            var specs = new List<ExpectedShardSpec>(shards.Length);
            foreach (var s in shards)
            {
                string dataPath = Path.Combine(dir, s.File);
                string provPath = dataPath + ".prov";
                specs.Add(new ExpectedShardSpec(
                    s.File,
                    s.Format,
                    s.Prefix,
                    s.Split,
                    s.Discs,
                    s.Records,
                    s.Groups,
                    Provenance.FileSha256(dataPath),
                    Provenance.FileSha256(provPath)));
            }

            return new RestrictedStreamAttestation(
                AttestationId: id,
                CustodianId: custodian,
                Purpose: purpose,
                ManifestSha256Hex: manifest.Sha256Hex,
                ExclusionDigestSha256Hex: exclusion.Attestation.ExclusionDigestSha256Hex,
                ExpectedShards: specs,
                RequiredCells: requiredCells,
                MpcPartitionSha256Hex: mpcPartitionSha,
                RequirePostPly8Only: true,
                SentinelExactMode: sentinelPolicy);
        }

        public static (SiblingGroup Group, ProvenanceRecord[] Provs, ulong ParentOwn, ulong ParentOpp) MakeValidSibGroup(
            Board board,
            Player parentSide,
            BoardKey famKey,
            FamilyRole role,
            Split split,
            bool exact,
            ulong gameId = 42,
            uint rootId = 7)
        {
            ulong pOwn = board.Discs(parentSide);
            ulong pOpp = board.Discs(parentSide.Opponent());
            ulong legal = Bitboards.LegalMoves(pOwn, pOpp);
            int count = BitOperations.PopCount(legal);
            byte childDiscs = (byte)(BitOperations.PopCount(pOwn | pOpp) + 1);
            byte childSide = parentSide == Player.Black ? (byte)1 : (byte)0;
            byte depth = exact ? (byte)(64 - childDiscs) : (byte)14;
            LabeledKind kind = exact ? LabeledKind.ExactEndgame : LabeledKind.DeepHeuristic;
            ushort unc = exact ? (ushort)0 : (ushort)75;

            var children = new LabeledSample[count];
            var provs = new ProvenanceRecord[count];
            ulong m = legal;
            int idx = 0;
            while (m != 0)
            {
                int sq = BitOperations.TrailingZeroCount(m);
                m &= m - 1;
                ulong fl = Bitboards.Flips(pOwn, pOpp, sq);
                ulong cOwn = pOpp ^ fl;
                ulong cOpp = pOwn ^ fl ^ (1UL << sq);
                bool childPass = Bitboards.LegalMoves(cOwn, cOpp) == 0 && Bitboards.LegalMoves(cOpp, cOwn) != 0;
                byte flags = childPass ? (byte)1 : (byte)0;
                short sc = (short)((idx % 5 - 2) * 200);
                children[idx] = new LabeledSample(cOwn, cOpp, sc, kind, depth, LabeledSource.SelfPlaySibling, flags, unc);
                provs[idx] = new ProvenanceRecord(
                    GameId: gameId,
                    FamMinOwn: famKey.MinOwn,
                    FamMinOpp: famKey.MinOpp,
                    TeacherConfigHash: 0x1234_5678_9ABC_DEF0UL,
                    RootId: rootId,
                    SamplingProb: 1.0f,
                    UncertaintyCenti: unc,
                    ChildSquare: (byte)sq,
                    ActualSide: childSide,
                    PassFlags: flags,
                    RequestedDepth: depth,
                    AchievedDepth: depth,
                    RoleId: (byte)role,
                    Kind: (byte)kind,
                    Source: (byte)LabeledSource.SelfPlaySibling,
                    Stage: childDiscs,
                    SplitId: (byte)split);
                idx++;
            }

            return (new SiblingGroup(childDiscs, 0, children), provs, pOwn, pOpp);
        }

        public static ProvenanceRecord MakeBinProv(ulong gameId, BoardKey fam, uint rootId, Player side, int d, FamilyRole role, Split split) =>
            new(
                GameId: gameId,
                FamMinOwn: fam.MinOwn,
                FamMinOpp: fam.MinOpp,
                TeacherConfigHash: 0x0002_0000_0000_0001UL,
                RootId: rootId,
                SamplingProb: 1.0f,
                UncertaintyCenti: 400,
                ChildSquare: ProvenanceRecord.RootChildSquare,
                ActualSide: side == Player.Black ? (byte)0 : (byte)1,
                PassFlags: 0,
                RequestedDepth: 0,
                AchievedDepth: 0,
                RoleId: (byte)role,
                Kind: (byte)LabeledKind.GameEnd,
                Source: (byte)LabeledSource.RelabeledEgaroucid,
                Stage: (byte)d,
                SplitId: (byte)split);

        public static ProvenanceRecord MakeLabProv(ulong gameId, BoardKey fam, uint rootId, Player side, int d, FamilyRole role, Split split, LabeledSample s) =>
            new(
                GameId: gameId,
                FamMinOwn: fam.MinOwn,
                FamMinOpp: fam.MinOpp,
                TeacherConfigHash: 0x1234_5678_9ABC_DEF0UL,
                RootId: rootId,
                SamplingProb: 1.0f,
                UncertaintyCenti: s.UncertaintyCenti,
                ChildSquare: ProvenanceRecord.RootChildSquare,
                ActualSide: side == Player.Black ? (byte)0 : (byte)1,
                PassFlags: (byte)(s.Flags & 1),
                RequestedDepth: s.Depth,
                AchievedDepth: s.Depth,
                RoleId: (byte)role,
                Kind: (byte)s.Kind,
                Source: (byte)s.Source,
                Stage: (byte)d,
                SplitId: (byte)split);

        public static void WriteBinPair(string binPath, Sample[] samples, ProvenanceRecord[] provs)
        {
            byte[] buf = new byte[samples.Length * Sample.Bytes];
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i].Write(buf.AsSpan(i * Sample.Bytes, Sample.Bytes));
            }

            File.WriteAllBytes(binPath, buf);
            ProvenanceRecord.WriteAll(ProvenanceRecord.SidecarPath(binPath), provs);
        }

        public static void WriteLabPair(string labPath, LabeledSample[] samples, ProvenanceRecord[] provs)
        {
            LabeledData.WriteSamples(labPath, samples);
            ProvenanceRecord.WriteAll(ProvenanceRecord.SidecarPath(labPath), provs);
        }

        public static void WriteSibPair(string sibPath, SiblingGroup[] groups, ProvenanceRecord[] provs)
        {
            SiblingGroup.WriteAll(sibPath, groups);
            ProvenanceRecord.WriteAll(ProvenanceRecord.SidecarPath(sibPath), provs);
        }

        private static List<(string Line10, BoardKey Fam8, Board Board12, Player Side12, Board Board14, Player Side14)> CollectDistinctLines(int needed)
        {
            var results = new List<(string, BoardKey, Board, Player, Board, Player)>();
            var seenFams = new HashSet<BoardKey>();
            var seenBoards14 = new HashSet<BoardKey>();
            var rng = new SplitMix64Rng(0x4354_4C30_3400_0001UL);

            for (int attempt = 0; attempt < 50_000 && results.Count < needed; attempt++)
            {
                Board b = Board.Initial;
                Player p = Player.Black;
                var sb = new StringBuilder(20);
                BoardKey fam8 = default;
                Board b12 = default;
                Player s12 = Player.Black;
                bool ok = true;

                for (int ply = 0; ply < 10; ply++)
                {
                    ulong legal = b.LegalMoves(p);
                    if (legal == 0)
                    {
                        ok = false;
                        break;
                    }

                    int cnt = BitOperations.PopCount(legal);
                    int pick = ply == 0 ? 0 : rng.Next(cnt);
                    int sqIdx = 0;
                    ulong m = legal;
                    for (int k = 0; k <= pick; k++)
                    {
                        sqIdx = BitOperations.TrailingZeroCount(m);
                        m &= m - 1;
                    }

                    var sq = new Square(sqIdx);
                    sb.Append(sq.ToString());
                    b = b.Play(p, sq);
                    p = p.Opponent();

                    if (ply == 7)
                    {
                        if (b.LegalMoves(p) == 0)
                        {
                            ok = false;
                            break;
                        }

                        fam8 = BoardKey.Of(b.Discs(p), b.Discs(p.Opponent()));
                        b12 = b;
                        s12 = p;
                    }
                }

                if (!ok) continue;
                int moves14 = BitOperations.PopCount(b.LegalMoves(p));
                if (moves14 < 4) continue;

                BoardKey bk14 = BoardKey.Of(b.Discs(p), b.Discs(p.Opponent()));
                if (!seenFams.Add(fam8)) continue;
                if (!seenBoards14.Add(bk14)) continue;

                results.Add((sb.ToString(), fam8, b12, s12, b, p));
            }

            if (results.Count < needed)
            {
                throw new InvalidOperationException($"Only found {results.Count}/{needed} distinct synthetic lines.");
            }

            return results;
        }

        private static (Board PA, Player SA, Board PB, Player SB) FindEqualMoveCountParents(Board startA, Player sideA, Board startB, Player sideB)
        {
            var byMoveCount = new Dictionary<int, (Board B, Player S, ulong Mask)>();
            foreach (var (start, side) in ((Board, Player)[])[(startA, sideA), (startB, sideB)])
            {
                ulong lm = start.LegalMoves(side);
                while (lm != 0)
                {
                    int sq = BitOperations.TrailingZeroCount(lm);
                    lm &= lm - 1;
                    Board child = start.Play(side, new Square(sq));
                    Player next = side.Opponent();
                    ulong cm = child.LegalMoves(next);
                    int cnt = BitOperations.PopCount(cm);
                    if (cnt < 3) continue;
                    if (byMoveCount.TryGetValue(cnt, out var prev) && prev.Mask != cm)
                    {
                        return (prev.B, prev.S, child, next);
                    }

                    byMoveCount[cnt] = (child, next, cm);
                }
            }

            throw new InvalidOperationException("Failed to find two sibling parents with equal legal move count and distinct masks.");
        }
    }
}
