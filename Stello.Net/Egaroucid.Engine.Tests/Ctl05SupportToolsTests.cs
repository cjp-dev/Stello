extern alias Trainer;

using System.Numerics;
using System.Text.Json;
using Stello.Engine;
using Stello.Engine.Evaluation;
using Xunit;
using TAnchorCert = Trainer::Stello.Trainer.Ctl05AnchorCertManifest;
using TAnchorCkpt = Trainer::Stello.Trainer.Ctl05AnchorResumeCheckpoint;
using TAnchorsCmd = Trainer::Stello.Trainer.Ctl05AnchorsCommand;
using TAnchorsEng = Trainer::Stello.Trainer.Ctl05AnchorsEngine;
using TBlindSafety = Trainer::Stello.Trainer.Ctl05BlindSafety;
using TBoardKey = Trainer::Stello.Trainer.BoardKey;
using TCtl04Stream = Trainer::Stello.Trainer.Ctl04StreamCommand;
using TDualOracle = Trainer::Stello.Trainer.IExactDualOracle;
using TExpLoader = Trainer::Stello.Trainer.Ctl05ExposureLoader;
using TF16Acc = Trainer::Stello.Trainer.F16SupportAccumulator;
using TF16Geom = Trainer::Stello.Trainer.F16OrbitGeometry;
using TFamilyManifest = Trainer::Stello.Trainer.FamilyPartitionManifest;
using TFamilyRole = Trainer::Stello.Trainer.FamilyRole;
using TFaultCode = Trainer::Stello.Trainer.StreamFaultCode;
using TFaultEx = Trainer::Stello.Trainer.StreamContractViolationException;
using TLabelVer = Trainer::Stello.Trainer.LabelVerification;
using TLabeledKind = Trainer::Stello.Trainer.LabeledKind;
using TLabeledSample = Trainer::Stello.Trainer.LabeledSample;
using TLabeledSource = Trainer::Stello.Trainer.LabeledSource;
using TLockSpec = Trainer::Stello.Trainer.Ctl05LockThresholds;
using TOracleChunkTel = Trainer::Stello.Trainer.OracleChunkTelemetry;
using TOrigin = Trainer::Stello.Trainer.ScalarOriginKind;
using TPcg64 = Trainer::Stello.Trainer.Pcg64;
using TProvRec = Trainer::Stello.Trainer.ProvenanceRecord;
using TR06Boot = Trainer::Stello.Trainer.R06StatBootstrap;
using TR06Obs = Trainer::Stello.Trainer.R06Observation;
using TSample = Trainer::Stello.Trainer.Sample;
using TSibGroup = Trainer::Stello.Trainer.SiblingGroup;
using TSplit = Trainer::Stello.Trainer.Split;
using TSupBoard = Trainer::Stello.Trainer.SupportScalarBoard;
using TSupCmd = Trainer::Stello.Trainer.Ctl05SupportJoinCommand;
using TSupEng = Trainer::Stello.Trainer.Ctl05SupportJoinEngine;
using TSupInput = Trainer::Stello.Trainer.TrainCoreSupportInput;
using TSupParent = Trainer::Stello.Trainer.SupportSibParentInfo;
using TSupReport = Trainer::Stello.Trainer.Ctl05SupportJoinReport;
using TSynthOracle = Trainer::Stello.Trainer.SyntheticExhaustiveDualOracle;
using TTrainer = Trainer::Stello.Trainer.TrainerProgram;

namespace Egaroucid.Engine.Tests;

/// <summary>
/// Strictly synthetic fail-closed unit tests for CTL-05 / support tooling (O-S-2027-01-01-22):
/// <list type="bullet">
/// <item>Exact 72,819-row F16/W32 folding &amp; 100% D4 invariance (16 occurrences &amp; 120 unordered pairs);</item>
/// <item>Exact 120-pair joint support accounting including symmetric self-pairs vs brute force;</item>
/// <item>Cap-displacement (2M/D vs 10M/D) vs true-deficit separation &amp; repeat/zero-pair parent accounting;</item>
/// <item>Exact inverse-probability (Horvitz-Thompson) exposure weighting &amp; weight-corruption rejection;</item>
/// <item>Exact R06-STAT PCG64 (seed=60607, 100,000 draws, m=6 =&gt; 99.167% CI) family-clustered CI &amp; LLFO;</item>
/// <item>Deterministic RES_SP05_PILOT 500 -&gt; 200/200/100 split &amp; cold dual-oracle exact anchor certification;</item>
/// <item>Blind-safety enforcement &amp; fail-closed rejection of missing cells, uncertified anchors, protected leaks, and private-path leaks.</item>
/// </list>
/// ZERO reads from <c>Training data/</c> or any protected corpus/panel.
/// </summary>
public sealed class Ctl05SupportToolsTests
{
    private static string CreateTempDir()
    {
        string path = Path.Combine(Path.GetTempPath(), "stello-ctl05-unit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public void FullSyntheticSupportJoinSuite_PassesAllPositiveAndNegativeCasesWithZeroMissedDefects()
    {
        TSupCmd.SupportSyntheticSuiteReport report = TSupCmd.ExecuteSyntheticSuite();
        Assert.True(report.SyntheticInputsOnly);
        Assert.True(report.BlindSafeOutputVerified);
        Assert.True(report.PositiveCases >= 6);
        Assert.True(report.NegativeCases >= 6);
        Assert.Equal(0, report.MissedDefects);
        Assert.Equal(0, report.FailedCases);
        Assert.Equal(report.TotalCases, report.PassedCases);

        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        TBlindSafety.AssertBlindSafeReport(json);
    }

    [Fact]
    public void FullSyntheticAnchorsSuite_PassesAllPositiveAndNegativeCasesWithZeroMissedDefects()
    {
        TAnchorsCmd.AnchorSyntheticSuiteReport report = TAnchorsCmd.ExecuteSyntheticSuite();
        Assert.True(report.SyntheticInputsOnly);
        Assert.True(report.BlindSafeOutputVerified);
        Assert.True(report.PositiveCases >= 3);
        Assert.True(report.NegativeCases >= 7);
        Assert.Equal(0, report.MissedDefects);
        Assert.Equal(0, report.FailedCases);
        Assert.Equal(report.TotalCases, report.PassedCases);

        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        TBlindSafety.AssertBlindSafeReport(json);
    }

    [Fact]
    public void F16OrbitGeometry_Exact72819FoldedRows_AndD4InvarianceAcrossAll8Symmetries()
    {
        TF16Geom geom = TF16Geom.Instance;
        Assert.Equal(72_819, geom.TotalFoldedRows);
        Assert.Equal(144_342, geom.TotalRawRows);
        Assert.Equal([10_206, 29_646, 3_321, 29_646], geom.OrbitFoldedCounts);
        Assert.Equal([19_683, 59_049, 6_561, 59_049], geom.OrbitRawCounts);

        var rng = new Random(60607);
        var boards = new List<(ulong Own, ulong Opp)>
        {
            (Board.Initial.Discs(Player.Black), Board.Initial.Discs(Player.White)),
        };
        boards.AddRange(TCtl04Stream.GenerateDistinctBoards(rng, discs: 24, count: 25));
        boards.AddRange(TCtl04Stream.GenerateDistinctBoards(rng, discs: 40, count: 25));
        boards.AddRange(TCtl04Stream.GenerateDistinctBoards(rng, discs: 54, count: 25));

        Span<int> r0 = stackalloc int[16];
        Span<int> rs = stackalloc int[16];
        Span<ulong> p0 = stackalloc ulong[120];
        Span<ulong> ps = stackalloc ulong[120];

        foreach ((ulong own, ulong opp) in boards)
        {
            geom.ExtractSortedOccurrences(own, opp, r0);
            TF16Geom.ExtractSortedUnorderedPairs(r0, p0);

            for (int i = 0; i < 16; i++)
            {
                Assert.InRange(r0[i], 0, 72_818);
            }

            for (int sym = 1; sym < 8; sym++)
            {
                ulong sOwn = Symmetry.Apply(own, sym);
                ulong sOpp = Symmetry.Apply(opp, sym);
                geom.ExtractSortedOccurrences(sOwn, sOpp, rs);
                TF16Geom.ExtractSortedUnorderedPairs(rs, ps);

                Assert.True(r0.SequenceEqual(rs), $"16-row folded multiset differed under symmetry {sym}.");
                Assert.True(p0.SequenceEqual(ps), $"120-pair multiset differed under symmetry {sym}.");
            }
        }
    }

    [Fact]
    public void QueryPairSupportIndex_MatchesBruteForceExactCounts_IncludingBandAndSelfPairs()
    {
        TF16Geom geom = TF16Geom.Instance;
        var rng = new Random(90909);
        var boards = new List<(ulong Own, ulong Opp, int Discs)>
        {
            (Board.Initial.Discs(Player.Black), Board.Initial.Discs(Player.White), 28), // triggers self-pairs
        };
        foreach (var b in TCtl04Stream.GenerateDistinctBoards(rng, discs: 28, count: 30)) boards.Add((b.Own, b.Opp, 28));
        foreach (var b in TCtl04Stream.GenerateDistinctBoards(rng, discs: 46, count: 30)) boards.Add((b.Own, b.Opp, 46));

        var queryKeys = new HashSet<ulong>();
        Span<int> r16 = stackalloc int[16];
        Span<ulong> p120 = stackalloc ulong[120];
        foreach (var b in boards.Take(15))
        {
            geom.ExtractOccurrences(b.Own, b.Opp, r16);
            TF16Geom.ExtractSortedUnorderedPairs(r16, p120);
            foreach (ulong pk in p120) queryKeys.Add(pk);
        }

        // Also include an unseen board's pairs to verify exact 0 counts
        var unseen = TCtl04Stream.GenerateDistinctBoards(rng, discs: 50, count: 2);
        foreach (var u in unseen)
        {
            geom.ExtractOccurrences(u.Own, u.Opp, r16);
            TF16Geom.ExtractSortedUnorderedPairs(r16, p120);
            foreach (ulong pk in p120) queryKeys.Add(pk);
        }

        var acc1 = new TF16Acc(queryKeys);
        var acc2 = new TF16Acc(queryKeys);
        var bruteGlobal = new Dictionary<ulong, long>();
        var bruteBandB3 = new Dictionary<ulong, long>();
        var bruteBandB6 = new Dictionary<ulong, long>();

        for (int idx = 0; idx < boards.Count; idx++)
        {
            var b = boards[idx];
            if (idx % 2 == 0) acc1.AddUniqueBoard(b.Own, b.Opp, b.Discs);
            else acc2.AddUniqueBoard(b.Own, b.Opp, b.Discs);

            geom.ExtractOccurrences(b.Own, b.Opp, r16);
            TF16Geom.ExtractSortedUnorderedPairs(r16, p120);
            var uniq = new HashSet<ulong>();
            foreach (ulong pk in p120)
            {
                if (uniq.Add(pk))
                {
                    bruteGlobal[pk] = bruteGlobal.GetValueOrDefault(pk) + 1;
                    if (b.Discs == 28) bruteBandB3[pk] = bruteBandB3.GetValueOrDefault(pk) + 1;
                    if (b.Discs == 46) bruteBandB6[pk] = bruteBandB6.GetValueOrDefault(pk) + 1;
                }
            }
        }

        // Verify exact MergeFrom equivalence too!
        acc1.MergeFrom(acc2);
        Assert.Equal(boards.Count, acc1.TotalUniqueBoardsIndexed);

        foreach (ulong pk in queryKeys)
        {
            Assert.Equal(bruteGlobal.GetValueOrDefault(pk), acc1.PairIndex.GetGlobalBoardCount(pk));
            Assert.Equal(bruteBandB3.GetValueOrDefault(pk), acc1.PairIndex.GetBandBoardCount(2, pk)); // B3 = idx 2
            Assert.Equal(bruteBandB6.GetValueOrDefault(pk), acc1.PairIndex.GetBandBoardCount(5, pk)); // B6 = idx 5
        }
    }

    [Fact]
    public void Pcg64AndR06StatBootstrap_DeterministicExact100kDraws_M6AdjustedCI_AndLeaveLargestFamilyOut()
    {
        // Verify deterministic PCG64 stream repeatability and zero-bias bounded draws
        var r1 = new TPcg64(60_607UL);
        var r2 = new TPcg64(60_607UL);
        for (int i = 0; i < 64; i++)
        {
            Assert.Equal(r1.NextUInt64(), r2.NextUInt64());
        }

        // Build stratified observations across 2 strata x 30 families with one dominant-weight family
        var obs = new List<TR06Obs>();
        for (int s = 0; s < 2; s++)
        {
            string st = s == 0 ? "odd" : "even";
            for (int f = 0; f < 30; f++)
            {
                string fk = $"fam_{s}_{f:00}";
                int count = (s == 0 && f == 0) ? 12 : 2;
                double valA = (s == 0 && f == 0) ? 0.60 : (0.12 + (f % 4) * 0.01);
                double valB = 0.04;
                for (int c = 0; c < count; c++)
                {
                    obs.Add(new TR06Obs(fk, st, valA, valB, 1.0));
                }
            }
        }

        var sumForward = TR06Boot.Compute("paired_test", obs, multiplicityM: 6, draws: 100_000, seed: 60_607, requiredStrata: ["odd", "even"]);
        var sumReversed = TR06Boot.Compute("paired_test", obs.AsEnumerable().Reverse().ToList(), multiplicityM: 6, draws: 100_000, seed: 60_607, requiredStrata: ["odd", "even"]);

        // Bit-identical under arbitrary input permutation because keys and strata are sorted lexicographically!
        Assert.Equal(sumForward.PointEqualFamilyDiff, sumReversed.PointEqualFamilyDiff);
        Assert.Equal(sumForward.BootstrapStandardError, sumReversed.BootstrapStandardError);
        Assert.Equal(sumForward.AdjustedCiLower, sumReversed.AdjustedCiLower);
        Assert.Equal(sumForward.AdjustedCiUpper, sumReversed.AdjustedCiUpper);
        Assert.Equal(100_000, sumForward.Draws);
        Assert.Equal(60_607UL, sumForward.Seed);
        Assert.Equal(6, sumForward.MultiplicityM);
        Assert.Equal(1.0 - 0.05 / 6.0, sumForward.AdjustedConfidenceLevel, 12);
        Assert.True(sumForward.AdjustedCiLower < sumForward.Ci95Lower);
        Assert.True(sumForward.AdjustedCiUpper > sumForward.Ci95Upper);
        Assert.True(sumForward.LeaveLargestWeightFamilyOutDiff < sumForward.PointEqualFamilyDiff);
        Assert.Equal(TR06Boot.HashFamilyKeyBlindSafe("fam_0_00"), sumForward.LargestWeightFamilyDigest);
        Assert.False(sumForward.IsDegenerate);

        // Missing required stratum MUST fail closed!
        var exMiss = Assert.Throws<TFaultEx>(() =>
            TR06Boot.Compute("missing_stratum", obs, multiplicityM: 6, draws: 1_000, seed: 60_607, requiredStrata: ["odd", "even", "missing_d43"]));
        Assert.Equal(TFaultCode.EmptyRequiredCell, exMiss.FaultCode);
    }

    [Fact]
    public void SignedFinalLockJson_LoadsVerbatimWithAllOD01ToOD04Bindings()
    {
        string repoRoot = TTrainer.RepositoryFolder();
        string lockPath = Path.Combine(repoRoot, "scratch", "ctl05-support", "CTL05-SUPPORT-TOOLS-20270101-01", "round0_lock_final.json");
        Assert.True(File.Exists(lockPath), "Final signed lock JSON must exist.");

        TLockSpec spec = TLockSpec.LoadFromFinalLockJson(lockPath);
        Assert.Equal(1, spec.RareMin);
        Assert.Equal(19, spec.RareMax);
        Assert.Equal(20, spec.CommonMin);
        Assert.Equal(100_000, spec.MandatoryBandMinUniqueDeepScalars);
        Assert.Equal(10_000, spec.MandatoryBandMinUniqueReliableSibParents);
        Assert.Equal(1_000.0, spec.MandatoryBandMinEffectivePly8Families, 9);
        Assert.Equal(0.02, spec.MandatoryBandMaxSingleFamilyShare, 9);
        Assert.Equal(24, spec.LiveExposureGateDMin);
        Assert.Equal(58, spec.LiveExposureGateDMax);
        Assert.Equal(0.01, spec.LiveExposureMaxF16ZeroRowRate, 9);
        Assert.Equal(0.05, spec.LiveExposureMaxF16RareRowRate, 9);
        Assert.Equal(0.05, spec.LiveExposureMaxPairZeroRate, 9);
        Assert.Equal(0.015, spec.DevFixedH2PairedDiffSeMax, 9);
        Assert.Equal(6, spec.MultiplicityM);
        Assert.Equal(60_607UL, spec.BootstrapSeed);
        Assert.Equal(100_000, spec.BootstrapDraws);
    }

    [Fact]
    public void FailClosedGuards_RejectUncertifiedAnchor_ProtectedLeak_CorruptedWeight_MissingCell_AndPrivatePaths()
    {
        string dir = CreateTempDir();
        try
        {
            // 1. Private path leaks (Windows drive, UNC, Unix home, Training data) + raw 64-char board
            Assert.Equal(TFaultCode.AttestationInvalid, Assert.Throws<TFaultEx>(() => TBlindSafety.AssertBlindSafeReport("{\"p\":\"C:\\\\Udvikling\\\\foo\"}")).FaultCode);
            Assert.Equal(TFaultCode.AttestationInvalid, Assert.Throws<TFaultEx>(() => TBlindSafety.AssertBlindSafeReport("{\"p\":\"Training data/sp05\"}")).FaultCode);
            Assert.Equal(TFaultCode.AttestationInvalid, Assert.Throws<TFaultEx>(() => TBlindSafety.AssertBlindSafeReport("{\"p\":\"\\\\\\\\host\\\\share\\\\x\"}")).FaultCode);
            Assert.Equal(TFaultCode.AttestationInvalid, Assert.Throws<TFaultEx>(() => TBlindSafety.AssertBlindSafeReport("{\"b\":\"--------------------------------XO------OX----------------------\"}")).FaultCode);

            // 2. Uncertified / digest-tampered anchor rejection before scoring
            var rng = new Random(4242);
            var fams = TAnchorsCmd.GenerateSyntheticPly8Families(rng, 4);
            string manPath = Path.Combine(dir, "m.tsv");
            File.WriteAllLines(manPath, [
                "fam_hash\tmin_own\tmin_opp\tv6_split\trole\td3_line",
                $"{fams[0].FamilyHash:x16}\t{fams[0].MinOwn:x16}\t{fams[0].MinOpp:x16}\tValidation\tVAL_DEV_EXACT\ts",
                $"{fams[1].FamilyHash:x16}\t{fams[1].MinOwn:x16}\t{fams[1].MinOpp:x16}\tValidation\tVAL_DEV_EXACT\ts",
                $"{fams[2].FamilyHash:x16}\t{fams[2].MinOwn:x16}\t{fams[2].MinOpp:x16}\tTest\tTEST_SEALED\ts",
                $"{fams[3].FamilyHash:x16}\t{fams[3].MinOwn:x16}\t{fams[3].MinOpp:x16}\tValidation\tRES_SP05_PRIMARY\ts",
            ]);
            var manifest = TFamilyManifest.Load(manPath, requireComplete: false);
            var roots = TAnchorsCmd.GenerateMultiMoveEndgameRoots(rng, 58, 2);
            string sib = Path.Combine(dir, "a.sib");
            string tsv = Path.Combine(dir, "a.tsv");
            TAnchorsCmd.WriteSibFile(sib, roots.Select(r => TAnchorsCmd.BuildSolvedExactGroup(r.Own, r.Opp)).ToList());
            TAnchorsEng.WriteRootFamiliesTsv(tsv, [fams[0], fams[1]]);

            TAnchorCert cert = TAnchorsEng.CertifySiblingAnchors("DEV_FIXED", TFamilyRole.ValDevExact, sib, tsv, manifest, new TSynthOracle());
            TAnchorsEng.VerifyCertManifestForScoring(cert, sib, tsv, TFamilyRole.ValDevExact);

            // Tampering with .sib digest fails closed!
            var tamperedCert = cert with { SibSha256 = new string('0', 64) };
            Assert.Equal(TFaultCode.ShardDigestMismatch, Assert.Throws<TFaultEx>(() =>
                TAnchorsEng.VerifyCertManifestForScoring(tamperedCert, sib, tsv, TFamilyRole.ValDevExact)).FaultCode);

            // Injecting RES_SP05_PRIMARY protected family fails closed!
            string badTsv = Path.Combine(dir, "bad_res.tsv");
            TAnchorsEng.WriteRootFamiliesTsv(badTsv, [fams[0], fams[3]]);
            Assert.Equal(TFaultCode.ProtectedRoleRequested, Assert.Throws<TFaultEx>(() =>
                TAnchorsEng.CertifySiblingAnchors("DEV_FIXED", TFamilyRole.ValDevExact, sib, badTsv, manifest, new TSynthOracle())).FaultCode);

            // 3. Exposure capture with large_pages=false fails closed when requireLargePages=true
            string badLpJson = JsonSerializer.Serialize(new
            {
                schema_version = TExpLoader.ExpectedSchemaVersion,
                workload_id = "bad_lp",
                exposure_kind = "public_suite",
                tier = 2,
                hash_bits = 19,
                threads = 1,
                selective = true,
                large_pages = false,
                reconcile_ok = true,
                total_nodes = 100L,
                total_evals = 50L,
                nonterminal_evals = 50L,
                terminal_evals = 0L,
                strata = Array.Empty<object>(),
            });
            Assert.Equal(TFaultCode.AttestationInvalid, Assert.Throws<TFaultEx>(() =>
                TExpLoader.ParseAndValidate(badLpJson, "ABCD", requireAllMandatoryBands: false, requireLargePages: true)).FaultCode);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private sealed class InterruptingSyntheticDualOracle(int failAfterChunks) : TDualOracle
    {
        private readonly TSynthOracle _inner = new();
        private int _chunksStarted;

        public string OracleAIdentity => _inner.OracleAIdentity;
        public string OracleBIdentity => _inner.OracleBIdentity;
        public int TotalOracleCalls => _inner.TotalOracleCalls;
        public int Eg8Calls => _inner.Eg8Calls;
        public int EdaxCalls => _inner.EdaxCalls;

        public (TLabelVer.OracleEvalOutcome[] A, TLabelVer.OracleEvalOutcome[] B) EvaluateExactBatch(
            IReadOnlyList<(ulong Own, ulong Opp)> boards)
        {
            int seq = Interlocked.Increment(ref _chunksStarted);
            if (seq > failAfterChunks)
            {
                throw new IOException($"Simulated mid-run interruption on chunk #{seq}.");
            }

            return _inner.EvaluateExactBatch(boards);
        }
    }

    [Fact]
    public void ParallelWorkersAtomicChunkedResumeAndSp05IndexedFamiliesTsv_ExactMatchAndFailClosed()
    {
        string dir = CreateTempDir();
        try
        {
            var rng = new Random(20270523);
            TBoardKey[] fams = TAnchorsCmd.GenerateSyntheticPly8Families(rng, 24);
            string manPath = Path.Combine(dir, "partition.tsv");
            var manLines = new List<string>(25) { "fam_hash\tmin_own\tmin_opp\tv6_split\trole\td3_line" };
            for (int i = 0; i < 20; i++)
            {
                manLines.Add($"{fams[i].FamilyHash:x16}\t{fams[i].MinOwn:x16}\t{fams[i].MinOpp:x16}\tValidation\tVAL_DEV_EXACT\ts");
            }

            for (int i = 20; i < 24; i++)
            {
                manLines.Add($"{fams[i].FamilyHash:x16}\t{fams[i].MinOwn:x16}\t{fams[i].MinOpp:x16}\tTest\tTEST_SEALED\ts");
            }

            File.WriteAllLines(manPath, manLines);
            TFamilyManifest manifest = TFamilyManifest.Load(manPath, requireComplete: false);

            var roots57 = TAnchorsCmd.GenerateMultiMoveEndgameRoots(rng, targetDiscs: 57, count: 12);
            var roots58 = TAnchorsCmd.GenerateMultiMoveEndgameRoots(rng, targetDiscs: 58, count: 12);
            var groups = new List<TSibGroup>(24);
            var indexedTsvLines = new List<string>(25) { "root_idx\tfamily_idx\tempties\tdiscs\tchild_count" };
            for (int i = 0; i < 24; i++)
            {
                (ulong own, ulong opp) = i < 12 ? roots57[i] : roots58[i - 12];
                TSibGroup grp = TAnchorsCmd.BuildSolvedExactGroup(own, opp);
                groups.Add(grp);
                int rootDiscs = grp.ChildDiscs - 1;
                indexedTsvLines.Add($"{i}\t{i % 20}\t{64 - rootDiscs}\t{rootDiscs}\t{grp.Children.Length}");
            }

            string sibPath = Path.Combine(dir, "dev_fixed_indexed.sib");
            string indexedTsvPath = Path.Combine(dir, "dev_fixed_indexed_families.tsv");
            TAnchorsCmd.WriteSibFile(sibPath, groups);
            File.WriteAllLines(indexedTsvPath, indexedTsvLines);

            // 1. Verify SP05 indexed TSV loads identically with 1-arg (Ctl05SupportJoin) and manifest-bound overloads
            TBoardKey[] surrogateKeys = TAnchorsEng.LoadRootFamiliesTsv(indexedTsvPath);
            Assert.Equal(24, surrogateKeys.Length);
            Assert.Equal(20, surrogateKeys.Distinct().Count());
            TBoardKey[] resolvedKeys = TAnchorsEng.LoadRootFamiliesTsv(indexedTsvPath, manifest, TFamilyRole.ValDevExact, groups);
            Assert.Equal(24, resolvedKeys.Length);
            Assert.Equal(20, resolvedKeys.Distinct().Count());
            Assert.Equal(fams[0], resolvedKeys[0]);
            Assert.Equal(fams[0], resolvedKeys[20]);

            // 2. Single-worker baseline vs 4-worker parallel certification produces bit-identical CertContentSha256
            const int chunkSize = 7;
            TAnchorCert cert1w = TAnchorsEng.CertifySiblingAnchors(
                "DEV_FIXED", TFamilyRole.ValDevExact, sibPath, indexedTsvPath, manifest,
                new TSynthOracle(), verifyStoredScoresMatchOracle: true, workers: 1, chunkSize: chunkSize);
            TAnchorCert cert4w = TAnchorsEng.CertifySiblingAnchors(
                "DEV_FIXED", TFamilyRole.ValDevExact, sibPath, indexedTsvPath, manifest,
                new TSynthOracle(), verifyStoredScoresMatchOracle: true, workers: 4, chunkSize: chunkSize);

            Assert.True(cert4w.DualOracleCertified);
            Assert.Equal(cert1w.CertContentSha256, cert4w.CertContentSha256);
            Assert.Equal(cert1w.ChildCount, cert4w.ChildCount);
            Assert.Equal(24, cert4w.RootCount);
            Assert.Equal(20, cert4w.DistinctFamilies);
            Assert.Equal(4, cert4w.WorkersUsed);
            Assert.Equal(0, cert4w.ResumedChunks);
            Assert.Equal(cert4w.TotalChunks, cert4w.ExecutedChunks);
            Assert.True(cert4w.TotalChunks >= 8);

            // 3. Atomic chunked interruption + clean parallel resume
            string ckptPath = Path.Combine(dir, "anchor_resume.ckpt.json");
            var interruptOracle = new InterruptingSyntheticDualOracle(failAfterChunks: 3);
            Assert.Throws<IOException>(() =>
                TAnchorsEng.CertifySiblingAnchors(
                    "DEV_FIXED", TFamilyRole.ValDevExact, sibPath, indexedTsvPath, manifest,
                    interruptOracle, verifyStoredScoresMatchOracle: true, workers: 1, chunkSize: chunkSize, checkpointPath: ckptPath));

            Assert.True(File.Exists(ckptPath), "Atomic resume checkpoint must exist after mid-run interruption.");
            Assert.Empty(Directory.GetFiles(dir, "*.tmp.*"));
            string ckptJson = File.ReadAllText(ckptPath);
            TBlindSafety.AssertBlindSafeReport(ckptJson);
            TAnchorCkpt? partialCkpt = JsonSerializer.Deserialize<TAnchorCkpt>(ckptJson);
            Assert.NotNull(partialCkpt);
            Assert.Equal(3, partialCkpt!.CompletedChunks.Count);

            var resumeOracle = new TSynthOracle();
            TAnchorCert certResumed = TAnchorsEng.CertifySiblingAnchors(
                "DEV_FIXED", TFamilyRole.ValDevExact, sibPath, indexedTsvPath, manifest,
                resumeOracle, verifyStoredScoresMatchOracle: true, workers: 4, chunkSize: chunkSize, checkpointPath: ckptPath);

            Assert.True(certResumed.DualOracleCertified);
            Assert.Equal(cert1w.CertContentSha256, certResumed.CertContentSha256);
            Assert.Equal(3, certResumed.ResumedChunks);
            Assert.Equal(cert1w.TotalChunks - 3, certResumed.ExecutedChunks);
            Assert.True(resumeOracle.TotalOracleCalls < cert1w.ChildCount * 2, "Resume must skip already-certified chunks.");
            Assert.Equal(cert1w.OracleAttemptsUsed, certResumed.OracleAttemptsUsed);
            TAnchorsEng.VerifyCertManifestForScoring(certResumed, sibPath, indexedTsvPath, TFamilyRole.ValDevExact);

            // 4. Fail-closed checkpoint tamper & SP05 indexed TSV mismatch rejection
            TAnchorCkpt fullCkpt = JsonSerializer.Deserialize<TAnchorCkpt>(File.ReadAllText(ckptPath))!;
            string badDigestCkpt = Path.Combine(dir, "bad_digest.ckpt.json");
            File.WriteAllText(badDigestCkpt, JsonSerializer.Serialize(fullCkpt with { InputSibSha256 = new string('F', 64) }));
            Assert.Equal(TFaultCode.ShardDigestMismatch, Assert.Throws<TFaultEx>(() =>
                TAnchorsEng.CertifySiblingAnchors("DEV_FIXED", TFamilyRole.ValDevExact, sibPath, indexedTsvPath, manifest,
                    new TSynthOracle(), workers: 2, chunkSize: chunkSize, checkpointPath: badDigestCkpt)).FaultCode);

            string badOracleCkpt = Path.Combine(dir, "bad_oracle.ckpt.json");
            File.WriteAllText(badOracleCkpt, JsonSerializer.Serialize(fullCkpt with { OracleAIdentity = "Tampered-Oracle-A" }));
            Assert.Equal(TFaultCode.AttestationInvalid, Assert.Throws<TFaultEx>(() =>
                TAnchorsEng.CertifySiblingAnchors("DEV_FIXED", TFamilyRole.ValDevExact, sibPath, indexedTsvPath, manifest,
                    new TSynthOracle(), workers: 2, chunkSize: chunkSize, checkpointPath: badOracleCkpt)).FaultCode);

            var badChunkMap = new Dictionary<int, Trainer::Stello.Trainer.AnchorChunkCheckpointRecord>(fullCkpt.CompletedChunks);
            badChunkMap[0] = badChunkMap[0] with { BoardsDigestSha256 = new string('A', 64) };
            string badChunkCkpt = Path.Combine(dir, "bad_chunk.ckpt.json");
            File.WriteAllText(badChunkCkpt, JsonSerializer.Serialize(fullCkpt with { CompletedChunks = badChunkMap }));
            Assert.Equal(TFaultCode.ShardDigestMismatch, Assert.Throws<TFaultEx>(() =>
                TAnchorsEng.CertifySiblingAnchors("DEV_FIXED", TFamilyRole.ValDevExact, sibPath, indexedTsvPath, manifest,
                    new TSynthOracle(), workers: 2, chunkSize: chunkSize, checkpointPath: badChunkCkpt)).FaultCode);

            string badIndexedTsv = Path.Combine(dir, "bad_indexed.tsv");
            var badLines = indexedTsvLines.ToList();
            badLines[1] = "0\t999\t7\t57\t" + groups[0].Children.Length; // out-of-range family_idx
            File.WriteAllLines(badIndexedTsv, badLines);
            Assert.Equal(TFaultCode.RoleManifestMismatch, Assert.Throws<TFaultEx>(() =>
                TAnchorsEng.LoadRootFamiliesTsv(badIndexedTsv, manifest, TFamilyRole.ValDevExact, groups)).FaultCode);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void StreamingHostTSupportJoin_FullPrefixesBlindExclusionsWholeGroupUpgradesAndMultiAnchor_ExactAndDeterministic()
    {
        string dir = CreateTempDir();
        try
        {
            string manifestsDir = Path.Combine(dir, "manifests");
            string bgDir = Path.Combine(dir, "bg");
            string tier1Dir = Path.Combine(dir, "tier1");
            string tier2Dir = Path.Combine(dir, "tier2");
            Directory.CreateDirectory(manifestsDir);
            Directory.CreateDirectory(bgDir);
            Directory.CreateDirectory(tier1Dir);
            Directory.CreateDirectory(tier2Dir);

            var rng = new Random(20270524);
            TBoardKey[] fams = TAnchorsCmd.GenerateSyntheticPly8Families(rng, 40);
            // 0..19 TrainCore, 20..25 ValDevExact, 26..31 ValDevPlay, 32..35 ValEarlyStop, 36..37 TestSealed, 38..39 MpcExposed
            string partPath = Path.Combine(manifestsDir, "ply8_family_partition.tsv");
            var manLines = new List<string>(41) { "fam_hash\tmin_own\tmin_opp\tv6_split\trole\td3_line" };
            for (int i = 0; i < 40; i++)
            {
                (string sp, string role) = i switch
                {
                    < 20 => ("Train", "TRAIN_CORE"),
                    < 26 => ("Validation", "VAL_DEV_EXACT"),
                    < 32 => ("Validation", "VAL_DEV_PLAY"),
                    < 36 => ("Validation", "VAL_EARLY_STOP"),
                    < 38 => ("Test", "TEST_SEALED"),
                    _ => ("Mpc", "MPC_EXPOSED"),
                };
                manLines.Add($"{fams[i].FamilyHash:x16}\t{fams[i].MinOwn:x16}\t{fams[i].MinOpp:x16}\t{sp}\t{role}\tsynth");
            }

            File.WriteAllLines(partPath, manLines);
            TFamilyManifest manifest = TFamilyManifest.Load(partPath, requireComplete: false);

            static void WriteBinAndProv(string path, IReadOnlyList<(TSample Sample, TProvRec Prov)> items)
            {
                byte[] bBytes = new byte[items.Count * TSample.Bytes];
                var provs = new TProvRec[items.Count];
                for (int i = 0; i < items.Count; i++)
                {
                    items[i].Sample.Write(bBytes.AsSpan(i * TSample.Bytes, TSample.Bytes));
                    provs[i] = items[i].Prov;
                }

                File.WriteAllBytes(path, bBytes);
                TProvRec.WriteAll(path + ".prov", provs);
            }

            static void WriteLabAndProv(string path, IReadOnlyList<(TLabeledSample Sample, TProvRec Prov)> items)
            {
                byte[] lBytes = new byte[items.Count * TLabeledSample.Bytes];
                var provs = new TProvRec[items.Count];
                for (int i = 0; i < items.Count; i++)
                {
                    items[i].Sample.Write(lBytes.AsSpan(i * TLabeledSample.Bytes, TLabeledSample.Bytes));
                    provs[i] = items[i].Prov;
                }

                File.WriteAllBytes(path, lBytes);
                TProvRec.WriteAll(path + ".prov", provs);
            }

            static void WriteSibAndProv(string path, IReadOnlyList<(TSibGroup Group, TProvRec[] Provs)> items)
            {
                TAnchorsCmd.WriteSibFile(path, items.Select(x => x.Group).ToList());
                var allProvs = items.SelectMany(x => x.Provs).ToArray();
                TProvRec.WriteAll(path + ".prov", allProvs);
            }

            static TProvRec MakeProv(TBoardKey fk, TFamilyRole role, TSplit split, byte discs, byte childSq, byte depth, byte kind, byte source, ushort uncCenti, ulong gameId, uint rootId) =>
                new(
                    GameId: gameId,
                    FamMinOwn: fk.MinOwn,
                    FamMinOpp: fk.MinOpp,
                    TeacherConfigHash: 0xABCD_1234UL,
                    RootId: rootId,
                    SamplingProb: 1.0f,
                    UncertaintyCenti: uncCenti,
                    ChildSquare: childSq,
                    ActualSide: 0,
                    PassFlags: 0,
                    RequestedDepth: depth,
                    AchievedDepth: depth,
                    RoleId: (byte)role,
                    Kind: kind,
                    Source: source,
                    Stage: discs,
                    SplitId: (byte)split);

            // Populate disc 56 (B7) and disc 57 (B7):
            // - At D=56: 21 train bg rows (1 of which is a D4-rotated copy of a TEST_SEALED board -> must be scrubbed!),
            //   plus new-train-d56.lab (4 valid + 1 midgame sentinel exact + 1 cross-role VAL_EARLY_STOP board),
            //   plus self-train-d56.lab (3 valid boards — verifying `self` prefix is loaded!).
            // - At D=57: sib-train-d57.sib in tier1 (parent A at depth 14, parent B at depth 14, sentinel parent C),
            //   and sib-train-d57.sib in tier2 (D4-rotated parent A upgraded to depth 16 -> whole-group strict upgrade!,
            //   plus identical tied parent B -> tie retained prior!).
            var bgD56Boards = TCtl04Stream.GenerateDistinctBoards(rng, discs: 56, count: 32);
            var testBoard56 = bgD56Boards[0];
            var valEsBoard56 = bgD56Boards[1];
            var trainBgList56 = new List<(TSample, TProvRec)>();
            // Plant D4-rotated copy of testBoard56 at index 0 -> BlindExclusionService must scrub it!
            trainBgList56.Add((
                new TSample(Symmetry.Apply(testBoard56.Own, 3), Symmetry.Apply(testBoard56.Opp, 3), 4),
                MakeProv(fams[0], TFamilyRole.TrainCore, TSplit.Train, 56, 255, 0, 0, 0, 400, 1, 1)));
            for (int i = 2; i < 22; i++)
            {
                trainBgList56.Add((
                    new TSample(bgD56Boards[i].Own, bgD56Boards[i].Opp, (sbyte)(i % 5)),
                    MakeProv(fams[i % 20], TFamilyRole.TrainCore, TSplit.Train, 56, 255, 0, 0, 0, 400, (ulong)(i + 10), 1)));
            }

            WriteBinAndProv(Path.Combine(bgDir, "train-d56.bin"), trainBgList56);
            WriteBinAndProv(Path.Combine(bgDir, "test-d56.bin"), [
                (new TSample(testBoard56.Own, testBoard56.Opp, 2), MakeProv(fams[36], TFamilyRole.TestSealed, TSplit.Test, 56, 255, 0, 0, 0, 400, 900, 1)),
            ]);
            WriteBinAndProv(Path.Combine(bgDir, "validation-d56.bin"), [
                (new TSample(valEsBoard56.Own, valEsBoard56.Opp, -2), MakeProv(fams[32], TFamilyRole.ValEarlyStop, TSplit.Validation, 56, 255, 0, 0, 0, 400, 901, 1)),
            ]);

            // Deep new-train-d56.lab in tier1 (4 clean + 1 sentinel ExactEndgame with AchievedDepth=4 < 8 + 1 D4-rotated VAL_EARLY_STOP board)
            var labNewList = new List<(TLabeledSample, TProvRec)>();
            for (int i = 22; i < 26; i++)
            {
                var b = bgD56Boards[i];
                labNewList.Add((
                    new TLabeledSample(b.Own, b.Opp, 200, TLabeledKind.DeepHeuristic, 14, TLabeledSource.RelabeledEgaroucid, 0, 50),
                    MakeProv(fams[i % 20], TFamilyRole.TrainCore, TSplit.Train, 56, 255, 14, (byte)TLabeledKind.DeepHeuristic, (byte)TLabeledSource.RelabeledEgaroucid, 50, (ulong)(200 + i), 1)));
            }

            // Planted sentinel ExactEndgame (D=56 => empties=8, AchievedDepth=4 < 8)
            var sentBoard56 = bgD56Boards[26];
            labNewList.Add((
                new TLabeledSample(sentBoard56.Own, sentBoard56.Opp, 32600, TLabeledKind.ExactEndgame, 4, TLabeledSource.RelabeledEgaroucid, 0, 0),
                MakeProv(fams[1], TFamilyRole.TrainCore, TSplit.Train, 56, 255, 4, (byte)TLabeledKind.ExactEndgame, (byte)TLabeledSource.RelabeledEgaroucid, 0, 299, 1)));
            // Planted cross-role D4 transposition of VAL_EARLY_STOP board
            labNewList.Add((
                new TLabeledSample(Symmetry.Apply(valEsBoard56.Own, 5), Symmetry.Apply(valEsBoard56.Opp, 5), 100, TLabeledKind.DeepHeuristic, 14, TLabeledSource.RelabeledEgaroucid, 0, 50),
                MakeProv(fams[2], TFamilyRole.TrainCore, TSplit.Train, 56, 255, 14, (byte)TLabeledKind.DeepHeuristic, (byte)TLabeledSource.RelabeledEgaroucid, 50, 300, 1)));
            WriteLabAndProv(Path.Combine(tier1Dir, "new-train-d56.lab"), labNewList);

            // Deep self-train-d56.lab in tier2 (3 distinct boards proving `self` prefix is ingested!)
            var labSelfList = new List<(TLabeledSample, TProvRec)>();
            for (int i = 27; i < 30; i++)
            {
                var b = bgD56Boards[i];
                labSelfList.Add((
                    new TLabeledSample(b.Own, b.Opp, -150, TLabeledKind.DeepHeuristic, 16, TLabeledSource.SelfPlayRoot, 0, 40),
                    MakeProv(fams[i % 20], TFamilyRole.TrainCore, TSplit.Train, 56, 255, 16, (byte)TLabeledKind.DeepHeuristic, (byte)TLabeledSource.SelfPlayRoot, 40, (ulong)(400 + i), 1)));
            }

            WriteLabAndProv(Path.Combine(tier2Dir, "self-train-d56.lab"), labSelfList);

            // Build complete valid sibling groups at ChildDiscs=57 (RootDiscs=56) for `sib` prefix across tier1 & tier2
            static (TSibGroup Group, TProvRec[] Provs) BuildSynthSibWithProv(
                ulong pOwn, ulong pOpp, TBoardKey fk, byte depth, TLabeledKind kind, ulong gameId, uint rootId, int sym = 0, bool forceSentinelFirstChild = false)
            {
                ulong tOwn = Symmetry.Apply(pOwn, sym);
                ulong tOpp = Symmetry.Apply(pOpp, sym);
                ulong legal = Bitboards.LegalMoves(tOwn, tOpp);
                var children = new List<TLabeledSample>();
                var provs = new List<TProvRec>();
                int ci = 0;
                ulong m = legal;
                while (m != 0)
                {
                    int sq = BitOperations.TrailingZeroCount(m);
                    m &= m - 1;
                    ulong fl = Bitboards.Flips(tOwn, tOpp, sq);
                    ulong cOwn = tOpp ^ fl;
                    ulong cOpp = tOwn ^ fl ^ (1UL << sq);
                    short sc = (short)((ci * 300) - 400);
                    bool makeSent = forceSentinelFirstChild && ci == 0;
                    TLabeledKind ck = makeSent ? TLabeledKind.ExactEndgame : kind;
                    byte cd = makeSent ? (byte)2 : depth;
                    children.Add(new TLabeledSample(cOwn, cOpp, sc, ck, cd, TLabeledSource.SelfPlaySibling, 0, 0));
                    provs.Add(MakeProv(fk, TFamilyRole.TrainCore, TSplit.Train, 57, (byte)sq, cd, (byte)ck, (byte)TLabeledSource.SelfPlaySibling, 0, gameId, rootId));
                    ci++;
                }

                return (new TSibGroup(57, 0, children.ToArray()), provs.ToArray());
            }

            var sibRoots56 = TAnchorsCmd.GenerateMultiMoveEndgameRoots(rng, targetDiscs: 56, count: 6)
                .Where(r => BitOperations.PopCount(Bitboards.LegalMoves(r.Own, r.Opp)) >= 3)
                .Take(3)
                .ToList();
            Assert.Equal(3, sibRoots56.Count);

            // tier1: root0 (depth 14), root1 (depth 14), root2 (sentinel child -> quarantined!)
            WriteSibAndProv(Path.Combine(tier1Dir, "sib-train-d57.sib"), [
                BuildSynthSibWithProv(sibRoots56[0].Own, sibRoots56[0].Opp, fams[3], depth: 14, TLabeledKind.DeepHeuristic, 501, 1, sym: 0),
                BuildSynthSibWithProv(sibRoots56[1].Own, sibRoots56[1].Opp, fams[4], depth: 14, TLabeledKind.DeepHeuristic, 502, 1, sym: 0),
                BuildSynthSibWithProv(sibRoots56[2].Own, sibRoots56[2].Opp, fams[5], depth: 14, TLabeledKind.DeepHeuristic, 503, 1, sym: 0, forceSentinelFirstChild: true),
            ]);

            // tier2: D4-rotated root0 upgraded to depth 16 (whole-group strict upgrade!), plus D4-rotated root1 tied at depth 14 (tie retained prior!)
            WriteSibAndProv(Path.Combine(tier2Dir, "sib-train-d57.sib"), [
                BuildSynthSibWithProv(sibRoots56[0].Own, sibRoots56[0].Opp, fams[3], depth: 16, TLabeledKind.DeepHeuristic, 601, 1, sym: 2),
                BuildSynthSibWithProv(sibRoots56[1].Own, sibRoots56[1].Opp, fams[4], depth: 14, TLabeledKind.DeepHeuristic, 602, 1, sym: 4),
            ]);

            // Create TWO certified anchors (DEV_FIXED with SP05 indexed TSV + DEV_ROT_0 with explicit family TSV)
            var ancRoots58 = TAnchorsCmd.GenerateMultiMoveEndgameRoots(rng, targetDiscs: 58, count: 12);
            string anc1Sib = Path.Combine(dir, "dev_fixed.sib");
            string anc1Tsv = Path.Combine(dir, "dev_fixed_families.tsv");
            string anc1CertPath = Path.Combine(dir, "dev_fixed_cert.json");
            var anc1Groups = ancRoots58.Take(6).Select(r => TAnchorsCmd.BuildSolvedExactGroup(r.Own, r.Opp)).ToList();
            TAnchorsCmd.WriteSibFile(anc1Sib, anc1Groups);
            var anc1Lines = new List<string> { "root_idx\tfamily_idx\tempties\tdiscs\tchild_count" };
            for (int i = 0; i < 6; i++)
            {
                anc1Lines.Add($"{i}\t{i}\t6\t58\t{anc1Groups[i].Children.Length}");
            }

            File.WriteAllLines(anc1Tsv, anc1Lines);
            TAnchorCert cert1 = TAnchorsEng.CertifySiblingAnchors("DEV_FIXED", TFamilyRole.ValDevExact, anc1Sib, anc1Tsv, manifest, new TSynthOracle());
            File.WriteAllText(anc1CertPath, JsonSerializer.Serialize(cert1));

            string anc2Sib = Path.Combine(dir, "dev_rot_0.sib");
            string anc2Tsv = Path.Combine(dir, "dev_rot_0_families.tsv");
            string anc2CertPath = Path.Combine(dir, "dev_rot_0_cert.json");
            var anc2Groups = ancRoots58.Skip(6).Take(6).Select(r => TAnchorsCmd.BuildSolvedExactGroup(r.Own, r.Opp)).ToList();
            TAnchorsCmd.WriteSibFile(anc2Sib, anc2Groups);
            TAnchorsEng.WriteRootFamiliesTsv(anc2Tsv, fams[26..32]);
            TAnchorCert cert2 = TAnchorsEng.CertifySiblingAnchors("DEV_ROT_0", TFamilyRole.ValDevPlay, anc2Sib, anc2Tsv, manifest, new TSynthOracle());
            File.WriteAllText(anc2CertPath, JsonSerializer.Serialize(cert2));

            // Parse ';'-separated multiple anchors + verify fail-closed mismatch rejection
            string evalBinPath = Path.Combine(TTrainer.RepositoryFolder(), "Stello.Net", "Book", "stello-eval.bin");
            var parsedAnchors = TSupCmd.ParseCertifiedAnchorsArgs(
                $"{anc1Sib};{anc2Sib}", $"{anc1Tsv};{anc2Tsv}", $"{anc1CertPath};{anc2CertPath}", evalBinPath);
            Assert.Equal(2, parsedAnchors.Count);
            Assert.Equal("DEV_FIXED", parsedAnchors[0].BlockId);
            Assert.Equal("DEV_ROT_0", parsedAnchors[1].BlockId);

            Assert.Equal(TFaultCode.SidecarCountMismatch, Assert.Throws<TFaultEx>(() =>
                TSupCmd.ParseCertifiedAnchorsArgs($"{anc1Sib};{anc2Sib}", anc1Tsv, $"{anc1CertPath};{anc2CertPath}", evalBinPath)).FaultCode);

            // Build synthetic exposure workload with common_roots + strata at D=56
            string expJson = JsonSerializer.Serialize(new
            {
                schema_version = TExpLoader.ExpectedSchemaVersion,
                workload_id = "synth_stream_wl",
                exposure_kind = "public_suite",
                tier = 2,
                hash_bits = 19,
                threads = 1,
                selective = true,
                large_pages = true,
                reconcile_ok = true,
                total_nodes = 1000L,
                total_evals = 1000L,
                nonterminal_evals = 1000L,
                terminal_evals = 0L,
                strata = new object[]
                {
                    new
                    {
                        role = 0,
                        role_name = "leaf",
                        d = 56,
                        parity = 0,
                        population_n = 1000L,
                        sample_k = 2,
                        inclusion_p = 2.0 / 1000.0,
                        weight_w = 500.0,
                        boards = new[]
                        {
                            new object[] { $"{bgD56Boards[2].Own:x16}", $"{bgD56Boards[2].Opp:x16}", 0 },
                            new object[] { $"{bgD56Boards[27].Own:x16}", $"{bgD56Boards[27].Opp:x16}", 0 },
                        },
                    },
                },
                common_roots = new object[]
                {
                    new { d = 56, parity = 0, own = $"{bgD56Boards[22].Own:x16}", opp = $"{bgD56Boards[22].Opp:x16}", inclusion_p = 1.0, weight_w = 1.0 },
                },
            });
            var wl = TExpLoader.ParseAndValidate(expJson, "5555", requireAllMandatoryBands: false, requireLargePages: true);

            var synthLock = TLockSpec.SignedAt0() with { BootstrapDraws = 1_000, DevFixedH2PairedDiffSeMax = 10.0 };

            // Run streaming EvaluateStreamingHostT with workers=1 AND workers=2 (cap2MOverride=6 to force cap displacement!)
            TSupReport rep1w = TSupEng.EvaluateStreamingHostT(
                synthLock, manifestsDir, manifest, bgDir, [tier1Dir, tier2Dir], [wl], parsedAnchors,
                workers: 1, requireAllMandatoryBandsInTrain: false, requireAllNonTrainBgStreams: false,
                cap2MOverride: 6, minDisc: 56, maxDisc: 57);

            TSupReport rep2w = TSupEng.EvaluateStreamingHostT(
                synthLock, manifestsDir, manifest, bgDir, [tier1Dir, tier2Dir], [wl], parsedAnchors,
                workers: 2, requireAllMandatoryBandsInTrain: false, requireAllNonTrainBgStreams: false,
                cap2MOverride: 6, minDisc: 56, maxDisc: 57);

            Assert.NotNull(rep1w.StreamReconciliation);
            Assert.NotNull(rep2w.StreamReconciliation);
            var rec = rep1w.StreamReconciliation!;

            // Verify exact scrubbing, quarantine, full prefixes (new + self + sib), cap displacement, and whole-group upgrades!
            Assert.Equal(21, rec.TrainBgRawRows);
            Assert.Equal(1, rec.TrainBgExcludedDirect); // D4-rotated testBoard56 scrubbed!
            Assert.Equal(20, rec.TrainBgAcceptedUncapped);
            Assert.Equal(9, rec.DeepLabRead); // 6 in new-train-d56 + 3 in self-train-d56
            Assert.Equal(1, rec.DeepLabQuarantinedSentinel);
            Assert.Equal(1, rec.DeepLabExcludedDirect); // D4-rotated valEsBoard56 scrubbed!
            Assert.Equal(7, rec.DeepLabAccepted); // 4 new + 3 self
            Assert.Equal(5, rec.DeepSibGroupsRead); // 3 in tier1 + 2 in tier2
            Assert.Equal(1, rec.DeepSibGroupsQuarantinedSentinel);
            Assert.Equal(4, rec.DeepSibGroupsAccepted);
            Assert.Equal(2, rec.SibUniqueParents);
            Assert.Equal(2, rec.SibDuplicateParentOccurrences);
            Assert.Equal(1, rec.SibWholeGroupStrictUpgrades); // tier2 depth 16 upgraded tier1 depth 14!
            Assert.Equal(1, rec.SibWholeGroupTiesRetainedPrior); // tier2 depth 14 tied tier1 depth 14!
            Assert.Equal(0, rec.SibWholeGroupDominatedRetainedPrior);
            Assert.Equal(0, rec.SibWholeGroupIncomparableQuarantined);
            Assert.Equal(0, rec.RoleViolations);
            Assert.Equal(0, rec.ExactConflicts);
            Assert.Equal(0, rec.BadAcceptedGroups);
            Assert.Equal(0, rec.UnaccountedRows);
            Assert.True(rec.TrainCap2MDisplacedUniqueScalars > 0);
            Assert.NotNull(rep1w.ExposureJoins[0].CommonRootsSummary);
            Assert.Equal(1, rep1w.ExposureJoins[0].CommonRootsSummary!.GateBandCommonRoots);

            // Both certified anchors joined!
            Assert.Equal(2, rep1w.AnchorJoins.Count);
            Assert.Equal("DEV_FIXED", rep1w.AnchorJoins[0].BlockId);
            Assert.Equal("DEV_ROT_0", rep1w.AnchorJoins[1].BlockId);
            Assert.Equal(6, rep1w.AnchorJoins[0].RootCount);
            Assert.Equal(6, rep1w.AnchorJoins[1].RootCount);

            // 1w vs 2w streaming determinism (bit-identical counts, digests, exposure rates, and anchor scores)!
            Assert.Equal(rep1w.TrainCoreActive10MUniqueBoards, rep2w.TrainCoreActive10MUniqueBoards);
            Assert.Equal(rep1w.TrainCoreCap2MUniqueBoards, rep2w.TrainCoreCap2MUniqueBoards);
            Assert.Equal(rep1w.GlobalF16ZeroRows10M, rep2w.GlobalF16ZeroRows10M);
            Assert.Equal(rep1w.GlobalF16RareRows10M, rep2w.GlobalF16RareRows10M);
            Assert.Equal(rep1w.GlobalF16CommonRows10M, rep2w.GlobalF16CommonRows10M);
            Assert.Equal(rec.BlindExclusionCombinedDigestSha256, rep2w.StreamReconciliation!.BlindExclusionCombinedDigestSha256);
            Assert.Equal(rep1w.ExposureJoins[0].Active10M_F16ZeroRowRate, rep2w.ExposureJoins[0].Active10M_F16ZeroRowRate);
            Assert.Equal(rep1w.ExposureJoins[0].Active10M_PairZeroRate, rep2w.ExposureJoins[0].Active10M_PairZeroRate);
            Assert.Equal(rep1w.AnchorJoins[0].PrimaryH2Bootstrap.BootstrapStandardError, rep2w.AnchorJoins[0].PrimaryH2Bootstrap.BootstrapStandardError);
            Assert.Equal(rep1w.AnchorJoins[1].PrimaryH2Bootstrap.BootstrapStandardError, rep2w.AnchorJoins[1].PrimaryH2Bootstrap.BootstrapStandardError);

            // Verify serialized report is 100% blind-safe!
            string json = JsonSerializer.Serialize(rep1w, new JsonSerializerOptions { WriteIndented = true });
            TBlindSafety.AssertBlindSafeReport(json);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
