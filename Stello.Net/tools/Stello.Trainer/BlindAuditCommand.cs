using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Stello.BookTool;
using Stello.Engine;
using Stello.Engine.Evaluation;

namespace Stello.Trainer;

/// <summary>
/// Strictly read-only, blind-safe, fail-closed inventory, provenance, alignment, effective-yield, and reference-model
/// audit tool for clean SP05+ corpora (R10T / CTL-03 / CTL-04). Emits only permitted status, aggregates, and digests;
/// never prints raw rows, board keys, start lines, family keys, protected outcomes, or private absolute paths.
/// </summary>
internal static class BlindAuditCommand
{
    private static readonly string[] BgStreamOrder =
        ["train", "validation", "val_dev_exact", "val_dev_play", "test", "mpc"];

    private static readonly string[] RawV0002Folders =
    [
        "Egaroucid_Train_Data_v0002_0/0002_egaroucid_7_8_0_edax_4_5_5_lv11_0",
        "Egaroucid_Train_Data_v0002_1/0002_egaroucid_7_8_0_edax_4_5_5_lv11_1",
    ];

    internal readonly record struct MpcJoinStats(
        int Discs,
        long TotalRows,
        bool ExceedsCap,
        long SampledRows,
        long IndexMismatches,
        long RoleMismatches,
        long ConfirmAdmittedAsExposed,
        long ExposedDroppedAsConfirm,
        long RoleTransitions,
        Dictionary<string, long> RoleCounts);

    internal readonly record struct StrictSibReadResult(
        List<SiblingGroup> Groups,
        long TotalChildren,
        long TrailingBytes);

    internal readonly record struct ParentReconstructionResult(
        bool Success,
        ulong ParentOwn,
        ulong ParentOpp,
        int ValidCandidateCount,
        string? Error);

    internal readonly record struct LockAuditReport(
        string Status,
        string ChecksumListSha256,
        int ChecksumEntriesExpected,
        int ChecksumEntriesFound,
        int ChecksumEntriesVerified,
        int ChecksumMismatches,
        int ChecksumMissing,
        int TotalFilesInManifestDir,
        int UnlistedFilesCount,
        List<string> UnlistedFileSummaries,
        string PartitionSha256,
        int PartitionFamilies,
        Dictionary<string, int> PartitionRoleCounts,
        string PanelsManifestSha256,
        int PanelsChecked,
        long TotalPanelStarts,
        long TotalPanelDistinctFamilies,
        int PanelRoleViolations,
        int InterPanelFamilyOverlaps,
        int InterPanelBoardOverlaps,
        int ExposedDevSibGroups,
        long ExposedDevSibChildren,
        int ExposedDevSibErrors,
        List<Dictionary<string, object>> PanelSummaries,
        List<string> Errors);

    internal readonly record struct BgAuditReport(
        string Status,
        string ManifestTxtSha256,
        string ManifestJsonSha256,
        bool Include0001,
        int ConversionCap,
        long GamesReplayed,
        long LinesSkipped,
        int ExpectedPairs,
        int FoundDataFiles,
        int FoundProvFiles,
        int ExtraFilesCount,
        int MissingFilesCount,
        int DataHashMismatches,
        int ProvHashMismatches,
        int CountMismatches,
        int TruncatedFilesCount,
        long TotalRows,
        string ExpectedAllDataSha256,
        string ActualAllDataSha256,
        string ActualAllProvSha256,
        Dictionary<string, long> StreamRows,
        Dictionary<string, int> StreamFileCounts,
        List<string> Errors);

    internal readonly record struct DeepDirSummary(
        string Label,
        int TotalFiles,
        int LabFiles,
        int SibFiles,
        int ProvFiles,
        int UnexpectedSubdirs,
        int ExtraOrTmpFiles,
        int EmptyFiles,
        int TruncatedFiles,
        int TrailingByteSibFiles,
        int OrphanFiles,
        int SidecarCountMismatches,
        long LabRows,
        long SibGroups,
        long SibChildren,
        long TotalRecords,
        long TrainLabRows,
        long ValLabRows,
        long TrainSibGroups,
        long ValSibGroups,
        long TrainSibChildren,
        long ValSibChildren,
        int MinDiscs,
        int MaxDiscs,
        string OrderedUnionSha256,
        List<string> Errors);

    internal readonly record struct DeepAuditReport(
        string Status,
        List<DeepDirSummary> Directories,
        long TotalLabRows,
        long TotalSibGroups,
        long TotalSibChildren,
        long TotalRecords,
        string CombinedUnionSha256,
        List<string> Errors);

    internal sealed class DiscYieldSummary
    {
        public int Discs { get; init; }
        public long BgTrainStored { get; set; }
        public long BgTrainUnique { get; set; }
        public long BgTrainCap2MStored { get; set; }
        public long BgTrainCap2MUnique { get; set; }
        public long BgValStored { get; set; }
        public long BgValUnique { get; set; }
        public long DeepValLabRows { get; set; }
        public long DeepValUnique { get; set; }
        public long DeepTrainLabStored { get; set; }
        public long DeepTrainLabCap2M { get; set; }
        public long DeepTrainSibChildStored { get; set; }
        public long DeepTrainLabUnique { get; set; }
        public long DeepTrainAllUnique { get; set; }
        public long DeepTrainAllOverlapBg { get; set; }
        public long DeepTrainAllNewVsBg { get; set; }
        public long DeepTrainAllOverlapBgCap2M { get; set; }
        public long DeepTrainLabOverlapBg { get; set; }
        public long DeepTrainLabNewVsBg { get; set; }
        public long DeepTrainCrossDirDupLab { get; set; }
        public long DeepTrainCrossDirDupAll { get; set; }
        public long DeepTrainExactRows { get; set; }
        public long DeepTrainHeurRows { get; set; }
        public long DeepTrainBoundRows { get; set; }
        public long DeepTrainTimedOutRows { get; set; }
        public long DeepTrainForcedPassRows { get; set; }
        public long DeepTrainForcedCutoffCrossings { get; set; }
        public Dictionary<string, long> DeepTrainByDirStored { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, long> DeepTrainByDirUnique { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, long> DeepTrainByAchievedDepth { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, long> DeepTrainBySource { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, long> DeepTrainByTeacherHash { get; } = new(StringComparer.Ordinal);
        public long Dedup2MPreRows { get; set; }
        public long Dedup2MUniqueSurvivors { get; set; }
        public long Dedup2MDropped { get; set; }
        public long Dedup2MDeepSurvivors { get; set; }
        public long Dedup2MExactSurvivors { get; set; }
        public long Dedup2MHeurSurvivors { get; set; }
        public long Dedup2MBgSurvivors { get; set; }
        public long DedupUncappedPreRows { get; set; }
        public long DedupUncappedUniqueSurvivors { get; set; }
        public long DedupUncappedDropped { get; set; }
        public long DedupUncappedDeepSurvivors { get; set; }
        public long DedupUncappedExactSurvivors { get; set; }
        public long DedupUncappedHeurSurvivors { get; set; }
        public long DedupUncappedBgSurvivors { get; set; }
        public long SibTrainGroupsTotal { get; set; }
        public long SibTrainGroupsValid { get; set; }
        public long SibTrainGroupsInvalid { get; set; }
        public long SibTrainUniqueParents { get; set; }
        public long SibTrainRepeatedParents { get; set; }
        public long SibTrainZeroPairGroups { get; set; }
        public long SibTrainZeroPairUniqueParents { get; set; }
        public long SibTrainReliablePairsAll { get; set; }
        public long SibTrainReliablePairsUniqueParents { get; set; }
        public double SibTrainPairMassParentNormAll { get; set; }
        public double SibTrainPairMassParentNormUnique { get; set; }
        public double SibTrainPairMassUnweightedAll { get; set; }
        public long SibTrainChildOverlapLab { get; set; }
        public long SibTrainChildOverlapBg { get; set; }
        public int DeepTrainDistinctFamilies { get; set; }
        public double DeepTrainEffectiveFamilies { get; set; }
        public double DeepTrainMaxFamilyShare { get; set; }
        public int BgTrainDistinctFamilies { get; set; }
        public Dictionary<string, long> SibTrainGroupsByDir { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, long> SibTrainUniqueParentsByDir { get; } = new(StringComparer.Ordinal);
    }

    internal readonly record struct ProvAndYieldReport(
        string ProvStatus,
        string YieldStatus,
        long BgRowsChecked,
        long DeepRowsChecked,
        long ProvFieldErrors,
        long RoleManifestViolations,
        long CrossRoleBoardOverlapsTrainVsTest,
        long CrossRoleBoardOverlapsTrainVsMpc,
        long CrossRoleBoardOverlapsTrainVsValDev,
        long CrossRoleBoardOverlapsTrainVsValEarlyStop,
        long CrossRoleBoardOverlapsTrainVsProtectedPanels,
        long CrossRoleBoardOverlapsValVsProtected,
        long CrossRoleBoardOverlapsValDevExactVsPlay,
        long CrossRoleBoardOverlapsTestVsMpc,
        long ParentOverlapsVsProtected,
        Dictionary<string, long> OverlapBreakdown,
        long SibGroupsChecked,
        long SibGroupsValid,
        long SibGroupsAmbiguousParent,
        long SibGroupsCorrupt,
        long SibGroupsInvalid,
        long SibGroupFamilyInconsistencies,
        Dictionary<string, long> SibParentFailReasons,
        long ExactEndgameRowsChecked,
        long ExactEndgameUniqueBoards,
        long ExactEndgameConflicts,
        List<string> ExactConflictSummaries,
        long BoundRowsTotal,
        long TimedOutRowsTotal,
        long WinSentinelHeuristicAnomalies,
        int MpcDiscsChecked,
        int MpcDiscsAbove500k,
        long MpcMaxRowsPerDisc,
        int MpcMaxRowsDisc,
        long MpcTotalIndexMismatchesAtCap500k,
        long MpcTotalRoleMismatchesAtCap500k,
        long MpcTotalConfirmAdmittedAsExposedAtCap500k,
        long MpcTotalExposedDroppedAsConfirmAtCap500k,
        List<MpcJoinStats> MpcPerDisc,
        int TranscriptSpotCheckRequested,
        int TranscriptSpotCheckVerified,
        int TranscriptSpotCheckFailed,
        List<DiscYieldSummary> PerDiscYield,
        List<Dictionary<string, object>> Stage60Summaries,
        List<string> Errors);

    internal readonly record struct ModelInspection(
        string Label,
        bool Exists,
        long Bytes,
        string Sha256,
        string? FormatSummary,
        bool HasCheckpoint,
        bool HasRawCheckpoint,
        bool HasCounts,
        string? CheckpointSummary,
        string? Error);

    internal readonly record struct RefAuditReport(
        string Status,
        List<ModelInspection> Models,
        Dictionary<string, int> Sp05ModelsExtensionCounts,
        Dictionary<string, int> RootTrainingExtensionCounts,
        List<Dictionary<string, object>> RefDlls,
        List<string> Errors);

    public static int Run(Options options)
    {
        options.Allow(
            "manifests", "bg", "deep", "models", "root-models", "raw-v0002", "ref-dlls",
            "checks", "v0002-sample", "max-per-discs", "workers", "json-out");

        string repoRoot = TrainerProgram.RepositoryFolder();
        string trainingRoot = Path.Combine(repoRoot, "Training data");
        string manifestsDir = options.Text("manifests") ?? Path.Combine(trainingRoot, "sp05-manifests");
        string bgDir = options.Text("bg") ?? Path.Combine(trainingRoot, "sp05-bin-v7");
        string deepArg = options.Text("deep") ?? string.Join(';',
            Path.Combine(trainingRoot, "sp05-clean-r", "tier1_d14_20e"),
            Path.Combine(trainingRoot, "sp05-clean-r", "tier2_d16_21e"),
            Path.Combine(trainingRoot, "sp05-s2-c1"),
            Path.Combine(trainingRoot, "sp05-s2-c2"));
        string[] deepDirs = deepArg.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string rawV0002Root = options.Text("raw-v0002") ?? trainingRoot;
        string refDllsDir = options.Text("ref-dlls") ?? Path.Combine(repoRoot, "Stello.Cpp", "ref");
        string checksArg = options.Text("checks") ?? "lock,bg,deep,prov,yield,ref";
        HashSet<string> checks = checksArg.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => s.ToLowerInvariant())
            .ToHashSet(StringComparer.Ordinal);
        int v0002Sample = options.Number("v0002-sample", 1000, 0, 100_000);
        int maxPerDiscsDefault = options.Number("max-per-discs", 2_000_000, 1000, 100_000_000);
        int workers = options.Number("workers", Math.Clamp(Environment.ProcessorCount / 2, 1, 8), 1, 32);
        string? jsonOut = options.Text("json-out");

        var sw = Stopwatch.StartNew();
        Console.WriteLine($"blind-audit: checks=[{string.Join(',', checks.OrderBy(x => x))}], workers={workers}, capDefault={maxPerDiscsDefault:N0}, v0002Sample={v0002Sample}");

        FamilyPartitionManifest? manifest = null;
        var protectedPanelStartBoardsByD = new Dictionary<int, HashSet<BoardKey>>();
        var protectedPanelChild1BoardsByD = new Dictionary<int, HashSet<BoardKey>>();
        LockAuditReport? lockReport = null;
        BgAuditReport? bgReport = null;
        DeepAuditReport? deepReport = null;
        ProvAndYieldReport? provYieldReport = null;
        RefAuditReport? refReport = null;

        if (checks.Contains("lock") || checks.Contains("bg") || checks.Contains("prov") || checks.Contains("yield"))
        {
            string partPath = Path.Combine(manifestsDir, "ply8_family_partition.tsv");
            manifest = FamilyPartitionManifest.Load(partPath, requireComplete: true);
        }

        if (checks.Contains("lock"))
        {
            lockReport = AuditManifests(manifestsDir, manifest!, protectedPanelStartBoardsByD, protectedPanelChild1BoardsByD);
            Console.WriteLine($"[T-LOCK] status={lockReport.Value.Status} entries={lockReport.Value.ChecksumEntriesVerified}/{lockReport.Value.ChecksumEntriesExpected} families={lockReport.Value.PartitionFamilies:N0} panels={lockReport.Value.PanelsChecked} starts={lockReport.Value.TotalPanelStarts:N0} roleViol={lockReport.Value.PanelRoleViolations} interFamOvl={lockReport.Value.InterPanelFamilyOverlaps} interBoardOvl={lockReport.Value.InterPanelBoardOverlaps} ({sw.Elapsed:m\\:ss})");
        }
        else if (checks.Contains("prov") || checks.Contains("yield"))
        {
            _ = AuditManifests(manifestsDir, manifest!, protectedPanelStartBoardsByD, protectedPanelChild1BoardsByD);
        }

        if (checks.Contains("bg"))
        {
            bgReport = AuditBackground(bgDir, workers);
            Console.WriteLine($"[T-BG]   status={bgReport.Value.Status} pairs={bgReport.Value.FoundDataFiles}/{bgReport.Value.FoundProvFiles} rows={bgReport.Value.TotalRows:N0} dataHashErr={bgReport.Value.DataHashMismatches} provHashErr={bgReport.Value.ProvHashMismatches} allData={bgReport.Value.ActualAllDataSha256[..16]} allProv={bgReport.Value.ActualAllProvSha256[..16]} ({sw.Elapsed:m\\:ss})");
        }

        if (checks.Contains("deep"))
        {
            deepReport = AuditDeepFiles(deepDirs, workers);
            Console.WriteLine($"[T-DEEP] status={deepReport.Value.Status} lab={deepReport.Value.TotalLabRows:N0} sibGroups={deepReport.Value.TotalSibGroups:N0} sibChildren={deepReport.Value.TotalSibChildren:N0} total={deepReport.Value.TotalRecords:N0} unionSha={deepReport.Value.CombinedUnionSha256[..16]} ({sw.Elapsed:m\\:ss})");
        }

        if (checks.Contains("prov") || checks.Contains("yield"))
        {
            provYieldReport = AuditProvenanceAndYield(
                bgDir,
                deepDirs,
                manifest!,
                protectedPanelStartBoardsByD,
                rawV0002Root,
                v0002Sample,
                maxPerDiscsDefault,
                repoRoot,
                protectedPanelChild1BoardsByD);
            Console.WriteLine($"[T-PROV] status={provYieldReport.Value.ProvStatus} bgChecked={provYieldReport.Value.BgRowsChecked:N0} deepChecked={provYieldReport.Value.DeepRowsChecked:N0} provErr={provYieldReport.Value.ProvFieldErrors} roleViol={provYieldReport.Value.RoleManifestViolations} trVsTest={provYieldReport.Value.CrossRoleBoardOverlapsTrainVsTest} trVsMpc={provYieldReport.Value.CrossRoleBoardOverlapsTrainVsMpc} sibValid={provYieldReport.Value.SibGroupsValid:N0}/{provYieldReport.Value.SibGroupsChecked:N0} (ambig={provYieldReport.Value.SibGroupsAmbiguousParent},corrupt={provYieldReport.Value.SibGroupsCorrupt}) exactConflicts={provYieldReport.Value.ExactEndgameConflicts} mpcAbove500k={provYieldReport.Value.MpcDiscsAbove500k}/{provYieldReport.Value.MpcDiscsChecked} (max={provYieldReport.Value.MpcMaxRowsPerDisc:N0}@D{provYieldReport.Value.MpcMaxRowsDisc}) v0002Spot={provYieldReport.Value.TranscriptSpotCheckVerified}/{provYieldReport.Value.TranscriptSpotCheckRequested} ({sw.Elapsed:m\\:ss})");
            Console.WriteLine($"[T-YIELD] status={provYieldReport.Value.YieldStatus} discs={provYieldReport.Value.PerDiscYield.Count} ({sw.Elapsed:m\\:ss})");
        }

        if (checks.Contains("ref"))
        {
            refReport = AuditReferences(repoRoot, trainingRoot, refDllsDir);
            Console.WriteLine($"[T-REF]  status={refReport.Value.Status} models={refReport.Value.Models.Count} refDlls={refReport.Value.RefDlls.Count} ({sw.Elapsed:m\\:ss})");
        }

        var fullPayload = new Dictionary<string, object?>
        {
            ["generated_utc"] = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            ["elapsed_seconds"] = Math.Round(sw.Elapsed.TotalSeconds, 2),
            ["t_lock"] = lockReport,
            ["t_bg"] = bgReport,
            ["t_deep"] = deepReport,
            ["t_prov_yield"] = provYieldReport,
            ["t_ref"] = refReport,
        };

        if (jsonOut is not null)
        {
            string fullOut = Path.GetFullPath(jsonOut);
            Directory.CreateDirectory(Path.GetDirectoryName(fullOut)!);
            var jsonOpts = new JsonSerializerOptions { WriteIndented = true };
            File.WriteAllText(fullOut, JsonSerializer.Serialize(fullPayload, jsonOpts));
            Console.WriteLine($"blind-audit: wrote permitted aggregate JSON report ({new FileInfo(fullOut).Length:N0} B).");
        }

        bool anyFailed = (lockReport is { Status: not "verified" })
            || (bgReport is { Status: not "verified" })
            || (deepReport is { Status: not "verified" })
            || (provYieldReport is { ProvStatus: not "verified" } or { YieldStatus: not "verified" })
            || (refReport is { Status: not "verified" });

        return anyFailed ? 2 : 0;
    }

    /// <summary>Strict EOF-checked reader for .sib files: rejects any 1–3 trailing garbage bytes or truncated groups.</summary>
    internal static StrictSibReadResult ReadSibStrict(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Missing sibling file: {path}", path);
        }

        byte[] bytes = File.ReadAllBytes(path);
        var groups = new List<SiblingGroup>();
        int pos = 0;
        long totalChildren = 0;
        while (pos < bytes.Length)
        {
            if (pos + SiblingGroup.HeaderBytes > bytes.Length)
            {
                return new StrictSibReadResult(groups, totalChildren, bytes.Length - pos);
            }

            int count = bytes[pos];
            byte childDiscs = bytes[pos + 1];
            ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(pos + 2, 2));
            pos += SiblingGroup.HeaderBytes;
            if (count == 0 || pos + count * LabeledSample.Bytes > bytes.Length)
            {
                throw new InvalidDataException($"Truncated or zero-count SiblingGroup at byte {pos - SiblingGroup.HeaderBytes} in {Path.GetFileName(path)} (count={count}, remaining={bytes.Length - pos}).");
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

        return new StrictSibReadResult(groups, totalChildren, TrailingBytes: 0);
    }

    /// <summary>
    /// Exact bitboard reconstruction of the parent position from a <see cref="SiblingGroup"/> and its lockstep
    /// <see cref="ProvenanceRecord"/> slice. Verifies unique parent, exact legal move mask completeness, exact child
    /// bitboards after flips (common D4 orientation), and shared group provenance fields.
    /// </summary>
    internal static ParentReconstructionResult TryReconstructParent(
        SiblingGroup group,
        ReadOnlySpan<ProvenanceRecord> provs)
    {
        int n = group.Children.Length;
        if (n < 2)
        {
            return new ParentReconstructionResult(false, 0, 0, 0, $"Group has fewer than 2 children ({n}).");
        }

        if (provs.Length != n)
        {
            return new ParentReconstructionResult(false, 0, 0, 0, $"Provenance length {provs.Length} != child count {n}.");
        }

        ulong childSqMask = 0;
        ulong pOcc = 0;
        ulong sureOpp = 0;
        BoardKey firstFam = provs[0].FamilyKey;
        ulong firstGameId = provs[0].GameId;
        uint firstRootId = provs[0].RootId;
        byte firstSide = provs[0].ActualSide;

        for (int i = 0; i < n; i++)
        {
            LabeledSample c = group.Children[i];
            ProvenanceRecord pr = provs[i];
            if ((c.Own & c.Opponent) != 0)
            {
                return new ParentReconstructionResult(false, 0, 0, 0, $"Child {i} has overlapping own/opponent bitboards.");
            }

            if (c.Discs != group.ChildDiscs)
            {
                return new ParentReconstructionResult(false, 0, 0, 0, $"Child {i} discs {c.Discs} != header {group.ChildDiscs}.");
            }

            if (pr.ChildSquare >= 64)
            {
                return new ParentReconstructionResult(false, 0, 0, 0, $"Child {i} has invalid ChildSquare {pr.ChildSquare}.");
            }

            ulong sqBit = 1UL << pr.ChildSquare;
            if ((childSqMask & sqBit) != 0)
            {
                return new ParentReconstructionResult(false, 0, 0, 0, $"Duplicate ChildSquare {pr.ChildSquare} in group.");
            }

            childSqMask |= sqBit;

            // Placed disc must be set in child.Opponent and clear in child.Own.
            if ((c.Opponent & sqBit) == 0 || (c.Own & sqBit) != 0)
            {
                return new ParentReconstructionResult(false, 0, 0, 0, $"Child {i} placed square {pr.ChildSquare} inconsistent with bitboards.");
            }

            ulong occWithoutSq = (c.Own | c.Opponent) & ~sqBit;
            if (i == 0)
            {
                pOcc = occWithoutSq;
            }
            else if (occWithoutSq != pOcc)
            {
                return new ParentReconstructionResult(false, 0, 0, 0, $"Child {i} parent occupancy differs from child 0 (orientation/parent mismatch).");
            }

            if (pr.FamilyKey != firstFam || pr.GameId != firstGameId || pr.RootId != firstRootId || pr.ActualSide != firstSide)
            {
                return new ParentReconstructionResult(false, 0, 0, 0, $"Child {i} group provenance mismatch (fam/game/root/side).");
            }

            // Every disc still in child.Own MUST have been in parent.Opponent (moves only flip parent.Opponent -> child.Opponent).
            sureOpp |= c.Own;
        }

        if ((pOcc & childSqMask) != 0)
        {
            return new ParentReconstructionResult(false, 0, 0, 0, "Child square overlaps parent occupancy.");
        }

        if (BitOperations.PopCount(pOcc) + 1 != group.ChildDiscs)
        {
            return new ParentReconstructionResult(false, 0, 0, 0, "Parent disc count + 1 != childDiscs.");
        }

        ulong candOwn = pOcc & ~sureOpp;

        static bool MatchesAll(SiblingGroup grp, ulong sqMask, ReadOnlySpan<ProvenanceRecord> pSpan, ulong pOwn, ulong pOpp)
        {
            if (Bitboards.LegalMoves(pOwn, pOpp) != sqMask)
            {
                return false;
            }

            for (int i = 0; i < grp.Children.Length; i++)
            {
                int sq = pSpan[i].ChildSquare;
                ulong fl = Bitboards.Flips(pOwn, pOpp, sq);
                if (fl == 0)
                {
                    return false;
                }

                ulong expectedOwn = pOpp ^ fl;
                ulong expectedOpp = pOwn ^ fl ^ (1UL << sq);
                if (grp.Children[i].Own != expectedOwn || grp.Children[i].Opponent != expectedOpp)
                {
                    return false;
                }
            }

            return true;
        }

        if (MatchesAll(group, childSqMask, provs, candOwn, sureOpp))
        {
            return new ParentReconstructionResult(true, candOwn, sureOpp, 1, null);
        }

        // Rare case: one or more parent.Opponent discs were flipped by EVERY legal move in the group.
        // Any such disc must lie on a queen ray from EVERY legal move square in childSqMask.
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
        if (ambCount == 0 || ambCount > 16)
        {
            return new ParentReconstructionResult(false, 0, 0, 0, $"Parent reconstruction failed (ambiguous bits={ambCount}).");
        }

        Span<int> ambSquares = stackalloc int[ambCount];
        int k = 0;
        ulong a = ambiguous;
        while (a != 0)
        {
            ambSquares[k++] = BitOperations.TrailingZeroCount(a);
            a &= a - 1;
        }

        int found = 0;
        ulong foundOwn = 0, foundOpp = 0;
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

            ulong tryOwn = candOwn ^ flipToOpp;
            ulong tryOpp = sureOpp | flipToOpp;
            if (MatchesAll(group, childSqMask, provs, tryOwn, tryOpp))
            {
                found++;
                foundOwn = tryOwn;
                foundOpp = tryOpp;
            }
        }

        if (found == 1)
        {
            return new ParentReconstructionResult(true, foundOwn, foundOpp, 1, null);
        }

        return new ParentReconstructionResult(false, 0, 0, found, found == 0 ? "No valid parent reconstructs all children." : $"Ambiguous parent ({found} candidates).");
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

    /// <summary>
    /// Blindly measures M05-JOIN cap incidence and index/role misalignment between TrainingData.Load(cap)
    /// sampling <c>j = floor(i * N / take)</c> and MpcCommand's consecutive sidecar lookup <c>prov[i]</c>.
    /// </summary>
    internal static MpcJoinStats AuditMpcJoinAlignment(int discs, ReadOnlySpan<FamilyRole> roles, int cap = 500_000)
    {
        long n = roles.Length;
        var roleCounts = new Dictionary<string, long>(StringComparer.Ordinal);
        long transitions = 0;
        for (int i = 0; i < roles.Length; i++)
        {
            string name = FamilyPartitionManifest.FormatRole(roles[i]);
            roleCounts[name] = roleCounts.GetValueOrDefault(name) + 1;
            if (i > 0 && roles[i] != roles[i - 1])
            {
                transitions++;
            }
        }

        bool exceeds = n > cap;
        long take = Math.Min(n, cap);
        long indexMismatches = 0;
        long roleMismatches = 0;
        long confirmAdmitted = 0;
        long exposedDropped = 0;

        if (exceeds)
        {
            for (long i = 0; i < take; i++)
            {
                long j = i * n / take;
                if (j != i)
                {
                    indexMismatches++;
                    FamilyRole provRole = roles[(int)i];
                    FamilyRole boardRole = roles[(int)j];
                    if (provRole != boardRole)
                    {
                        roleMismatches++;
                        if (provRole == FamilyRole.MpcExposed && boardRole != FamilyRole.MpcExposed)
                        {
                            confirmAdmitted++;
                        }
                        else if (provRole != FamilyRole.MpcExposed && boardRole == FamilyRole.MpcExposed)
                        {
                            exposedDropped++;
                        }
                    }
                }
            }
        }

        return new MpcJoinStats(
            discs,
            n,
            exceeds,
            take,
            indexMismatches,
            roleMismatches,
            confirmAdmitted,
            exposedDropped,
            transitions,
            roleCounts);
    }

    internal static LockAuditReport AuditManifests(
        string manifestsDir,
        FamilyPartitionManifest manifest,
        Dictionary<int, HashSet<BoardKey>> protectedPanelStartBoardsByD,
        Dictionary<int, HashSet<BoardKey>>? protectedPanelChild1BoardsByD = null)
    {
        var errors = new List<string>();
        string listPath = Path.Combine(manifestsDir, "manifests_sha256.txt");
        if (!File.Exists(listPath))
        {
            errors.Add("Missing manifests_sha256.txt");
            return new LockAuditReport("missing", "", 0, 0, 0, 0, 0, 0, 0, [], manifest.Sha256Hex, manifest.Count, new(), "", 0, 0, 0, 0, 0, 0, 0, 0, 0, [], errors);
        }

        string listSha = Provenance.FileSha256(listPath);
        var listedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int expected = 0, found = 0, verified = 0, mismatches = 0, missing = 0;

        foreach (string raw in File.ReadLines(listPath))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2)
            {
                errors.Add("Malformed line in manifests_sha256.txt");
                continue;
            }

            expected++;
            string expectedHash = parts[0].ToUpperInvariant();
            string fileName = parts[1];
            listedNames.Add(fileName);
            string full = Path.Combine(manifestsDir, fileName);
            if (!File.Exists(full))
            {
                missing++;
                errors.Add($"Missing listed manifest file: {fileName}");
                continue;
            }

            found++;
            string actual = Provenance.FileSha256(full).ToUpperInvariant();
            if (actual == expectedHash)
            {
                verified++;
            }
            else
            {
                mismatches++;
                errors.Add($"SHA-256 mismatch for {fileName}: expected {expectedHash[..12]}..., got {actual[..12]}...");
            }
        }

        string[] allFiles = Directory.GetFiles(manifestsDir, "*", SearchOption.AllDirectories);
        var unlistedSummaries = new List<string>();
        foreach (string f in allFiles.OrderBy(x => x, StringComparer.Ordinal))
        {
            string rel = Path.GetRelativePath(manifestsDir, f);
            if (!listedNames.Contains(rel))
            {
                long len = new FileInfo(f).Length;
                string h = Provenance.FileSha256(f);
                unlistedSummaries.Add($"{rel} ({len:N0} B, sha256={h[..16]}...)");
            }
        }

        var roleCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (FamilyManifestEntry e in manifest.Entries)
        {
            string rn = FamilyPartitionManifest.FormatRole(e.Role);
            roleCounts[rn] = roleCounts.GetValueOrDefault(rn) + 1;
        }

        string panelsJsonPath = Path.Combine(manifestsDir, "panels_manifest.json");
        string panelsSha = File.Exists(panelsJsonPath) ? Provenance.FileSha256(panelsJsonPath) : "";
        int panelsChecked = 0;
        long totalPanelStarts = 0;
        int panelRoleViolations = 0;
        int interPanelFamOverlaps = 0;
        int interPanelBoardOverlaps = 0;
        var seenPanelFamilies = new HashSet<BoardKey>();
        var seenPanelBoards = new HashSet<BoardKey>();
        var panelSummaries = new List<Dictionary<string, object>>();

        if (File.Exists(panelsJsonPath))
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(panelsJsonPath));
            if (doc.RootElement.TryGetProperty("panels", out JsonElement panelsArr))
            {
                foreach (JsonElement p in panelsArr.EnumerateArray())
                {
                    string fileName = p.GetProperty("file").GetString() ?? "";
                    string roleText = p.GetProperty("role").GetString() ?? "";
                    int expectedCount = p.GetProperty("count").GetInt32();
                    string expectedSha = (p.GetProperty("sha256").GetString() ?? "").ToUpperInvariant();
                    FamilyRole expectedRole = FamilyPartitionManifest.ParseRole(roleText);
                    string full = Path.Combine(manifestsDir, fileName);
                    if (!File.Exists(full))
                    {
                        errors.Add($"Missing panel file listed in panels_manifest.json: {fileName}");
                        continue;
                    }

                    string actualSha = Provenance.FileSha256(full).ToUpperInvariant();
                    if (actualSha != expectedSha)
                    {
                        errors.Add($"Panel manifest SHA-256 mismatch for {fileName}.");
                    }

                    panelsChecked++;
                    int lines = 0;
                    int roleErr = 0;
                    int parseErr = 0;
                    var localFams = new HashSet<BoardKey>();
                    var localBoards = new HashSet<BoardKey>();
                    bool isProtected = FamilyPartitionManifest.IsReserveRole(expectedRole)
                        && expectedRole != FamilyRole.ResSp05Pilot;

                    foreach (string rawLine in File.ReadLines(full))
                    {
                        string trimmed = rawLine.Trim();
                        if (trimmed.Length == 0 || trimmed.StartsWith('#')) continue;
                        lines++;
                        string token = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
                        if (!Provenance.TryCapturePly8Family(token, out BoardKey famKey, out Board endBoard, out Player endPlayer))
                        {
                            parseErr++;
                            continue;
                        }

                        if (!manifest.TryGetEntry(famKey, out FamilyManifestEntry? entry) || entry.Role != expectedRole)
                        {
                            roleErr++;
                        }

                        if (localFams.Add(famKey))
                        {
                            if (!seenPanelFamilies.Add(famKey))
                            {
                                interPanelFamOverlaps++;
                            }
                        }

                        ulong own = endBoard.Discs(endPlayer);
                        ulong opp = endBoard.Discs(endPlayer.Opponent());
                        BoardKey bk = BoardKey.Of(own, opp);
                        if (localBoards.Add(bk))
                        {
                            if (!seenPanelBoards.Add(bk))
                            {
                                interPanelBoardOverlaps++;
                            }
                        }

                        if (isProtected)
                        {
                            AddBoardWithDiscs(protectedPanelStartBoardsByD, own, opp);
                            if (protectedPanelChild1BoardsByD is not null)
                            {
                                ulong lm = Bitboards.LegalMoves(own, opp);
                                while (lm != 0)
                                {
                                    int sq = BitOperations.TrailingZeroCount(lm);
                                    lm &= lm - 1;
                                    ulong fl = Bitboards.Flips(own, opp, sq);
                                    AddBoardWithDiscs(protectedPanelChild1BoardsByD, opp ^ fl, own ^ fl ^ (1UL << sq));
                                }
                            }
                        }
                    }

                    if (lines != expectedCount)
                    {
                        errors.Add($"Panel {fileName} line count {lines} != expected {expectedCount}.");
                    }

                    if (parseErr > 0)
                    {
                        errors.Add($"Panel {fileName} had {parseErr} unparseable lines.");
                    }

                    panelRoleViolations += roleErr;
                    totalPanelStarts += lines;
                    panelSummaries.Add(new Dictionary<string, object>
                    {
                        ["role"] = roleText,
                        ["expected_count"] = expectedCount,
                        ["actual_count"] = lines,
                        ["distinct_families"] = localFams.Count,
                        ["distinct_boards"] = localBoards.Count,
                        ["role_violations"] = roleErr,
                        ["sha256_prefix"] = actualSha[..16],
                        ["sha256_match"] = actualSha == expectedSha,
                    });
                }
            }
        }
        else
        {
            errors.Add("Missing panels_manifest.json");
        }

        // Check exposed dev .sib files for EOF integrity and matching family TSVs (root_idx, family_idx, empties, discs, child_count).
        int devSibGroups = 0;
        long devSibChildren = 0;
        int devSibErrors = 0;
        var devSibByFile = new Dictionary<string, List<SiblingGroup>>(StringComparer.OrdinalIgnoreCase);
        foreach (string sibName in (string[])["val_dev_exact_1000.sib", "val_dev_mid_600.sib", "val_dev_exact_pilot96.sib"])
        {
            string p = Path.Combine(manifestsDir, sibName);
            if (!File.Exists(p)) continue;
            try
            {
                StrictSibReadResult sr = ReadSibStrict(p);
                if (sr.TrailingBytes != 0)
                {
                    devSibErrors++;
                    errors.Add($"Exposed dev sib {sibName} has {sr.TrailingBytes} trailing bytes.");
                }

                devSibByFile[sibName] = sr.Groups;
                devSibGroups += sr.Groups.Count;
                devSibChildren += sr.TotalChildren;
            }
            catch (Exception ex)
            {
                devSibErrors++;
                errors.Add($"Exposed dev sib {sibName} failed strict read: {ex.Message}");
            }
        }

        int valDevExactFamCount = roleCounts.GetValueOrDefault("VAL_DEV_EXACT");
        foreach (var (tsvName, sibName) in ((string, string)[])[
            ("val_dev_exact_1000_families.tsv", "val_dev_exact_1000.sib"),
            ("val_dev_mid_600_families.tsv", "val_dev_mid_600.sib")])
        {
            string p = Path.Combine(manifestsDir, tsvName);
            if (!File.Exists(p) || !devSibByFile.TryGetValue(sibName, out List<SiblingGroup>? groups)) continue;
            int rowIdx = 0;
            int bad = 0;
            foreach (string rawLine in File.ReadLines(p))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith('#') || line.StartsWith("root_idx", StringComparison.OrdinalIgnoreCase)) continue;
                string[] parts = line.Split('\t');
                if (parts.Length < 5
                    || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int rIdx)
                    || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int famIdx)
                    || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int empties)
                    || !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out int discs)
                    || !int.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out int childCount)
                    || rIdx != rowIdx
                    || famIdx < 0 || famIdx >= valDevExactFamCount
                    || empties + discs != 64
                    || rowIdx >= groups.Count
                    || groups[rowIdx].Children.Length != childCount
                    || groups[rowIdx].ChildDiscs != discs + 1)
                {
                    bad++;
                }

                rowIdx++;
            }

            if (rowIdx != groups.Count)
            {
                bad++;
            }

            if (bad > 0)
            {
                devSibErrors += bad;
                errors.Add($"Dev families TSV {tsvName} had {bad} alignment/index mismatches against {sibName}.");
            }
        }

        string status = errors.Count == 0 && mismatches == 0 && missing == 0 && panelRoleViolations == 0 && interPanelFamOverlaps == 0 && interPanelBoardOverlaps == 0
            ? "verified"
            : "mismatch";

        return new LockAuditReport(
            status,
            listSha,
            expected,
            found,
            verified,
            mismatches,
            missing,
            allFiles.Length,
            unlistedSummaries.Count,
            unlistedSummaries,
            manifest.Sha256Hex,
            manifest.Count,
            roleCounts,
            panelsSha,
            panelsChecked,
            totalPanelStarts,
            seenPanelFamilies.Count,
            panelRoleViolations,
            interPanelFamOverlaps,
            interPanelBoardOverlaps,
            devSibGroups,
            devSibChildren,
            devSibErrors,
            panelSummaries,
            errors);
    }

    private static void AddBoardWithDiscs(Dictionary<int, HashSet<BoardKey>> map, ulong own, ulong opp)
    {
        int d = BitOperations.PopCount(own | opp);
        if (!map.TryGetValue(d, out HashSet<BoardKey>? set))
        {
            set = new HashSet<BoardKey>();
            map[d] = set;
        }

        set.Add(BoardKey.Of(own, opp));
    }

    internal static BgAuditReport AuditBackground(string bgDir, int workers)
    {
        var errors = new List<string>();
        string txtPath = Path.Combine(bgDir, "manifest.txt");
        string jsonPath = Path.Combine(bgDir, "manifest.json");
        if (!File.Exists(txtPath) || !File.Exists(jsonPath))
        {
            errors.Add("Missing manifest.txt or manifest.json in background directory.");
            return new BgAuditReport("missing", "", "", false, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, "", "", "", new(), new(), errors);
        }

        string txtSha = Provenance.FileSha256(txtPath);
        string jsonSha = Provenance.FileSha256(jsonPath);

        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
        JsonElement root = doc.RootElement;
        bool include0001 = root.GetProperty("include_0001").GetBoolean();
        int cap = root.GetProperty("cap_per_discs").GetInt32();
        long gamesReplayed = root.GetProperty("games_replayed").GetInt64();
        long linesSkipped = root.GetProperty("lines_skipped").GetInt64();
        string expectedAllData = root.GetProperty("all_data_sha256").GetString() ?? "";

        var fileEntries = new List<(string File, string Prefix, int Discs, long Positions, string Sha256, long ProvRecords, string ProvSha256)>();
        foreach (JsonElement f in root.GetProperty("files").EnumerateArray())
        {
            fileEntries.Add((
                f.GetProperty("file").GetString() ?? "",
                f.GetProperty("prefix").GetString() ?? "",
                f.GetProperty("discs").GetInt32(),
                f.GetProperty("positions").GetInt64(),
                (f.GetProperty("sha256").GetString() ?? "").ToLowerInvariant(),
                f.GetProperty("prov_records").GetInt64(),
                (f.GetProperty("prov_sha256").GetString() ?? "").ToLowerInvariant()));
        }

        var expectedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "manifest.txt", "manifest.json" };
        foreach (var e in fileEntries)
        {
            expectedNames.Add(e.File);
            expectedNames.Add(e.File + ".prov");
        }

        string[] diskFiles = Directory.GetFiles(bgDir, "*", SearchOption.AllDirectories);
        int extraFiles = 0;
        foreach (string df in diskFiles)
        {
            string rel = Path.GetRelativePath(bgDir, df);
            if (!expectedNames.Contains(rel))
            {
                extraFiles++;
                errors.Add($"Unexpected extra file in bg dir: {rel}");
            }
        }

        var results = new (bool DataExists, bool ProvExists, bool DataHashOk, bool ProvHashOk, bool CountOk, bool Truncated, long Rows, string ActualDataSha, string ActualProvSha)[fileEntries.Count];
        Parallel.For(0, fileEntries.Count, new ParallelOptions { MaxDegreeOfParallelism = workers }, i =>
        {
            var e = fileEntries[i];
            string dataPath = Path.Combine(bgDir, e.File);
            string provPath = dataPath + ".prov";
            bool dEx = File.Exists(dataPath);
            bool pEx = File.Exists(provPath);
            if (!dEx || !pEx)
            {
                results[i] = (dEx, pEx, false, false, false, false, 0, "", "");
                return;
            }

            long dLen = new FileInfo(dataPath).Length;
            long pLen = new FileInfo(provPath).Length;
            bool trunc = (dLen % Sample.Bytes != 0) || (pLen % ProvenanceRecord.Bytes != 0);
            long dRows = dLen / Sample.Bytes;
            long pRows = pLen / ProvenanceRecord.Bytes;
            bool cntOk = !trunc && dRows == e.Positions && pRows == e.ProvRecords && dRows == pRows;

            string dSha = Provenance.FileSha256(dataPath).ToLowerInvariant();
            string pSha = Provenance.FileSha256(provPath).ToLowerInvariant();
            results[i] = (true, true, dSha == e.Sha256, pSha == e.ProvSha256, cntOk, trunc, dRows, dSha, pSha);
        });

        int foundData = 0, foundProv = 0, missingFiles = 0, dataHashErr = 0, provHashErr = 0, countErr = 0, truncErr = 0;
        long totalRows = 0;
        var streamRows = new Dictionary<string, long>(StringComparer.Ordinal);
        var streamCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        using var hashAllData = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var hashAllProv = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        for (int i = 0; i < fileEntries.Count; i++)
        {
            var e = fileEntries[i];
            var r = results[i];
            if (r.DataExists) foundData++; else { missingFiles++; errors.Add($"Missing bg data file: {e.File}"); }
            if (r.ProvExists) foundProv++; else { missingFiles++; errors.Add($"Missing bg prov file: {e.File}.prov"); }
            if (r.DataExists && !r.DataHashOk) { dataHashErr++; errors.Add($"Data SHA-256 mismatch: {e.File}"); }
            if (r.ProvExists && !r.ProvHashOk) { provHashErr++; errors.Add($"Prov SHA-256 mismatch: {e.File}.prov"); }
            if (r.Truncated) { truncErr++; errors.Add($"Truncated file pair: {e.File}"); }
            if (r.DataExists && r.ProvExists && !r.CountOk) { countErr++; errors.Add($"Row count mismatch: {e.File}"); }

            if (r.ActualDataSha.Length == 64) hashAllData.AppendData(Convert.FromHexString(r.ActualDataSha));
            if (r.ActualProvSha.Length == 64) hashAllProv.AppendData(Convert.FromHexString(r.ActualProvSha));

            totalRows += r.Rows;
            streamRows[e.Prefix] = streamRows.GetValueOrDefault(e.Prefix) + r.Rows;
            streamCounts[e.Prefix] = streamCounts.GetValueOrDefault(e.Prefix) + 1;
        }

        string actualAllData = Convert.ToHexStringLower(hashAllData.GetHashAndReset());
        string actualAllProv = Convert.ToHexStringLower(hashAllProv.GetHashAndReset());
        if (!string.Equals(actualAllData, expectedAllData, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add($"Combined all_data_sha256 mismatch: expected {expectedAllData[..16]}..., got {actualAllData[..16]}...");
        }

        if (include0001)
        {
            errors.Add("include_0001 is true (expected false for v0002-only conversion).");
        }

        string status = errors.Count == 0 && missingFiles == 0 && extraFiles == 0 && dataHashErr == 0 && provHashErr == 0 && countErr == 0 && truncErr == 0
            ? "verified"
            : "mismatch";

        return new BgAuditReport(
            status,
            txtSha,
            jsonSha,
            include0001,
            cap,
            gamesReplayed,
            linesSkipped,
            fileEntries.Count,
            foundData,
            foundProv,
            extraFiles,
            missingFiles,
            dataHashErr,
            provHashErr,
            countErr,
            truncErr,
            totalRows,
            expectedAllData,
            actualAllData,
            actualAllProv,
            streamRows,
            streamCounts,
            errors);
    }

    internal static DeepAuditReport AuditDeepFiles(string[] deepDirs, int workers)
    {
        var dirSummaries = new List<DeepDirSummary>();
        var allErrors = new List<string>();
        long totalLab = 0, totalSibGroups = 0, totalSibChildren = 0;
        using var combinedHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        foreach (string dir in deepDirs)
        {
            string label = MakeSafeDeepLabel(dir);
            var errs = new List<string>();
            if (!Directory.Exists(dir))
            {
                errs.Add($"Missing deep directory: {label}");
                allErrors.AddRange(errs);
                dirSummaries.Add(new DeepDirSummary(label, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, "", errs));
                continue;
            }

            string[] subdirs = Directory.GetDirectories(dir, "*", SearchOption.AllDirectories);
            string[] files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories);
            Array.Sort(files, StringComparer.Ordinal);

            var dataFiles = new List<string>();
            var provSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int labFiles = 0, sibFiles = 0, provFiles = 0, extraOrTmp = 0, emptyFiles = 0;

            foreach (string f in files)
            {
                if (new FileInfo(f).Length == 0) emptyFiles++;
                if (f.EndsWith(".lab", StringComparison.OrdinalIgnoreCase))
                {
                    labFiles++;
                    dataFiles.Add(f);
                }
                else if (f.EndsWith(".sib", StringComparison.OrdinalIgnoreCase))
                {
                    sibFiles++;
                    dataFiles.Add(f);
                }
                else if (f.EndsWith(".lab.prov", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".sib.prov", StringComparison.OrdinalIgnoreCase))
                {
                    provFiles++;
                    provSet.Add(f);
                }
                else
                {
                    extraOrTmp++;
                    errs.Add($"Unexpected/extra file in {label}: {Path.GetRelativePath(dir, f)}");
                }
            }

            var expectedProvs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string df in dataFiles)
            {
                expectedProvs.Add(df + ".prov");
            }

            int orphans = 0;
            foreach (string df in dataFiles)
            {
                if (!provSet.Contains(df + ".prov"))
                {
                    orphans++;
                    errs.Add($"Missing .prov sidecar in {label}: {Path.GetFileName(df)}.prov");
                }
            }

            foreach (string pf in provSet)
            {
                if (!expectedProvs.Contains(pf))
                {
                    orphans++;
                    errs.Add($"Orphan .prov sidecar in {label}: {Path.GetFileName(pf)}");
                }
            }

            var fileHashes = new string[files.Length];
            Parallel.For(0, files.Length, new ParallelOptions { MaxDegreeOfParallelism = workers }, i =>
            {
                fileHashes[i] = Provenance.FileSha256(files[i]).ToLowerInvariant();
            });

            using var dirHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            for (int i = 0; i < files.Length; i++)
            {
                string rel = Path.GetRelativePath(dir, files[i]).Replace('\\', '/');
                byte[] rec = Encoding.UTF8.GetBytes($"{rel}\t{fileHashes[i]}\n");
                dirHash.AppendData(rec);
            }

            string dirUnionSha = Convert.ToHexStringLower(dirHash.GetHashAndReset());
            combinedHash.AppendData(Encoding.UTF8.GetBytes($"{label}\t{dirUnionSha}\n"));

            int truncCount = 0, trailingSibCount = 0, sidecarMismatch = 0;
            long dirLab = 0, dirSibG = 0, dirSibC = 0;
            long trLab = 0, valLab = 0, trSibG = 0, valSibG = 0, trSibC = 0, valSibC = 0;
            int minD = int.MaxValue, maxD = 0;

            foreach (string df in dataFiles)
            {
                string name = Path.GetFileName(df);
                bool isTrain = name.Contains("-train-", StringComparison.OrdinalIgnoreCase);
                bool isVal = name.Contains("-validation-", StringComparison.OrdinalIgnoreCase);
                if (TryParseDiscsFromFileName(name, out int dVal))
                {
                    if (dVal < minD) minD = dVal;
                    if (dVal > maxD) maxD = dVal;
                }

                string provPath = df + ".prov";
                long provRows = -1;
                if (File.Exists(provPath))
                {
                    long pLen = new FileInfo(provPath).Length;
                    if (pLen % ProvenanceRecord.Bytes != 0)
                    {
                        truncCount++;
                        errs.Add($"Truncated .prov in {label}: {Path.GetFileName(provPath)}");
                    }
                    else
                    {
                        provRows = pLen / ProvenanceRecord.Bytes;
                    }
                }

                if (df.EndsWith(".lab", StringComparison.OrdinalIgnoreCase))
                {
                    long len = new FileInfo(df).Length;
                    if (len % LabeledSample.Bytes != 0)
                    {
                        truncCount++;
                        errs.Add($"Truncated .lab in {label}: {name}");
                        continue;
                    }

                    long rows = len / LabeledSample.Bytes;
                    dirLab += rows;
                    if (isTrain) trLab += rows; else if (isVal) valLab += rows;
                    if (provRows >= 0 && provRows != rows)
                    {
                        sidecarMismatch++;
                        errs.Add($"Sidecar count mismatch in {label}: {name} ({rows} vs {provRows})");
                    }
                }
                else
                {
                    try
                    {
                        StrictSibReadResult sr = ReadSibStrict(df);
                        if (sr.TrailingBytes != 0)
                        {
                            trailingSibCount++;
                            truncCount++;
                            errs.Add($"Trailing {sr.TrailingBytes} bytes in .sib in {label}: {name}");
                        }

                        dirSibG += sr.Groups.Count;
                        dirSibC += sr.TotalChildren;
                        if (isTrain) { trSibG += sr.Groups.Count; trSibC += sr.TotalChildren; }
                        else if (isVal) { valSibG += sr.Groups.Count; valSibC += sr.TotalChildren; }
                        if (provRows >= 0 && provRows != sr.TotalChildren)
                        {
                            sidecarMismatch++;
                            errs.Add($"Sidecar count mismatch in {label}: {name} ({sr.TotalChildren} vs {provRows})");
                        }
                    }
                    catch (Exception ex)
                    {
                        truncCount++;
                        errs.Add($"Strict .sib read error in {label}/{name}: {ex.Message}");
                    }
                }
            }

            if (subdirs.Length > 0)
            {
                errs.Add($"Unexpected {subdirs.Length} subdirectory(ies) in flat deep dir {label}.");
            }

            allErrors.AddRange(errs);
            totalLab += dirLab;
            totalSibGroups += dirSibG;
            totalSibChildren += dirSibC;

            dirSummaries.Add(new DeepDirSummary(
                label,
                files.Length,
                labFiles,
                sibFiles,
                provFiles,
                subdirs.Length,
                extraOrTmp,
                emptyFiles,
                truncCount,
                trailingSibCount,
                orphans,
                sidecarMismatch,
                dirLab,
                dirSibG,
                dirSibC,
                dirLab + dirSibC,
                trLab,
                valLab,
                trSibG,
                valSibG,
                trSibC,
                valSibC,
                minD == int.MaxValue ? 0 : minD,
                maxD,
                dirUnionSha,
                errs));
        }

        string combinedSha = Convert.ToHexStringLower(combinedHash.GetHashAndReset());
        string status = allErrors.Count == 0 ? "verified" : "mismatch";

        return new DeepAuditReport(
            status,
            dirSummaries,
            totalLab,
            totalSibGroups,
            totalSibChildren,
            totalLab + totalSibChildren,
            combinedSha,
            allErrors);
    }

    private readonly record struct BestScalarEntry(byte KindPriority, byte Depth, float Weight, bool IsDeep, LabeledKind Kind);

    private static byte KindPriorityOf(LabeledKind kind) => kind switch
    {
        LabeledKind.ExactEndgame => 4,
        LabeledKind.DeepHeuristic => 3,
        LabeledKind.Bound => 2,
        _ => 1,
    };

    private readonly record struct ExactRecordMeta(
        short ScoreCenti,
        string OriginLabel,
        byte ReqDepth,
        byte AchDepth,
        byte Flags,
        byte Source,
        ulong TeacherHash);

    internal static ProvAndYieldReport AuditProvenanceAndYield(
        string bgDir,
        string[] deepDirs,
        FamilyPartitionManifest manifest,
        Dictionary<int, HashSet<BoardKey>> protectedPanelStartBoardsByD,
        string rawV0002Root,
        int v0002SampleCount,
        int maxPerDiscsDefault,
        string repoRoot,
        Dictionary<int, HashSet<BoardKey>>? protectedPanelChild1BoardsByD = null)
    {
        var errors = new List<string>();
        var overlapBreakdown = new Dictionary<string, long>(StringComparer.Ordinal);
        var sibFailReasons = new Dictionary<string, long>(StringComparer.Ordinal);
        var exactConflictSummaries = new List<string>();
        static void IncOvl(Dictionary<string, long> map, string key) => map[key] = map.GetValueOrDefault(key) + 1;

        long bgRowsChecked = 0, deepRowsChecked = 0, provFieldErrors = 0, roleViolations = 0;
        long ovlTrTest = 0, ovlTrMpc = 0, ovlTrValDev = 0, ovlTrValEs = 0, ovlTrPanels = 0;
        long ovlValProt = 0, ovlDevExactPlay = 0, ovlTestMpc = 0, ovlParentProt = 0;
        long sibGroupsChecked = 0, sibGroupsValid = 0, sibGroupsAmbiguous = 0, sibGroupsCorrupt = 0, sibGroupsInvalid = 0, sibGroupFamInc = 0;
        long exactRowsChecked = 0, exactUniqueBoards = 0, exactConflicts = 0;
        long boundRowsTotal = 0, timedOutRowsTotal = 0, winSentinelAnomalies = 0;

        int mpcDiscsChecked = 0, mpcDiscsAbove500k = 0, mpcMaxDisc = 0;
        long mpcMaxRows = 0, mpcIdxMis = 0, mpcRoleMis = 0, mpcConfAdm = 0, mpcExpDrop = 0;
        var mpcPerDisc = new List<MpcJoinStats>();
        var perDiscYield = new List<DiscYieldSummary>();

        HashSet<BoardKey>? prevTestBoards = null;
        HashSet<BoardKey>? prevMpcBoards = null;
        HashSet<BoardKey>? prevValDevBoards = null;
        HashSet<BoardKey>? prevPanelStartBoards = null;
        HashSet<BoardKey>? prevPanelChild1Boards = null;

        // Read A's stage map for 60-stage summary.
        byte[] stageOfDiscs = EvalWeights.EvenStages(60);
        string evalAPath = Path.Combine(repoRoot, "Stello.Net", "Book", "stello-eval.bin");
        if (File.Exists(evalAPath))
        {
            EvalWeights evalA = EvalWeights.Load(evalAPath);
            stageOfDiscs = new byte[65];
            for (int d = 0; d <= 64; d++) stageOfDiscs[d] = (byte)evalA.StageOf(d);
        }

        byte[] sBufArr = new byte[Sample.Bytes];
        byte[] pBufArr = new byte[ProvenanceRecord.Bytes];

        for (int d = TrainingData.MinDiscs; d <= TrainingData.MaxDiscs; d++)
        {
            bool anyAtD = File.Exists(Path.Combine(bgDir, $"train-d{d:00}.bin"))
                || File.Exists(Path.Combine(bgDir, $"test-d{d:00}.bin"))
                || File.Exists(Path.Combine(bgDir, $"mpc-d{d:00}.bin"))
                || deepDirs.Any(dir =>
                    LabeledData.FindLabPaths(dir, "new", Split.Train, d).Count > 0
                    || LabeledData.FindLabPaths(dir, "self", Split.Train, d).Count > 0
                    || LabeledData.FindLabPaths(dir, "old", Split.Train, d).Count > 0
                    || LabeledData.FindSibPaths(dir, "sib", Split.Train, d).Count > 0
                    || LabeledData.FindLabPaths(dir, "new", Split.Validation, d).Count > 0
                    || LabeledData.FindLabPaths(dir, "self", Split.Validation, d).Count > 0
                    || LabeledData.FindSibPaths(dir, "sib", Split.Validation, d).Count > 0);
            if (!anyAtD)
            {
                prevTestBoards = null;
                prevMpcBoards = null;
                prevValDevBoards = null;
                prevPanelStartBoards = protectedPanelStartBoardsByD.TryGetValue(d, out HashSet<BoardKey>? pb0s) ? pb0s : null;
                prevPanelChild1Boards = protectedPanelChild1BoardsByD is not null && protectedPanelChild1BoardsByD.TryGetValue(d, out HashSet<BoardKey>? pb0c) ? pb0c : null;
                continue;
            }

            var testBoards = new HashSet<BoardKey>();
            var mpcBoards = new HashSet<BoardKey>();
            var valDevExactBoards = new HashSet<BoardKey>();
            var valDevPlayBoards = new HashSet<BoardKey>();
            var valEsBoards = new HashSet<BoardKey>();
            HashSet<BoardKey>? panelStartBoards = protectedPanelStartBoardsByD.TryGetValue(d, out HashSet<BoardKey>? pbs) ? pbs : null;
            HashSet<BoardKey>? panelChild1Boards = protectedPanelChild1BoardsByD is not null && protectedPanelChild1BoardsByD.TryGetValue(d, out HashSet<BoardKey>? pbc) ? pbc : null;

            // 1. Protected bg streams: test, mpc (with M05-JOIN audit), val_dev_exact, val_dev_play.
            ScanBgStream(bgDir, "test", Split.Test, d, manifest, expectedRole: FamilyRole.TestSealed, collectBoards: testBoards,
                ref bgRowsChecked, ref provFieldErrors, ref roleViolations, mpcRolesOut: null);

            var mpcRoles = new List<FamilyRole>();
            ScanBgStream(bgDir, "mpc", Split.Mpc, d, manifest, expectedRole: null, collectBoards: mpcBoards,
                ref bgRowsChecked, ref provFieldErrors, ref roleViolations, mpcRolesOut: mpcRoles);
            if (mpcRoles.Count > 0)
            {
                MpcJoinStats ms = AuditMpcJoinAlignment(d, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(mpcRoles), 500_000);
                mpcPerDisc.Add(ms);
                mpcDiscsChecked++;
                if (ms.ExceedsCap) mpcDiscsAbove500k++;
                if (ms.TotalRows > mpcMaxRows) { mpcMaxRows = ms.TotalRows; mpcMaxDisc = d; }
                mpcIdxMis += ms.IndexMismatches;
                mpcRoleMis += ms.RoleMismatches;
                mpcConfAdm += ms.ConfirmAdmittedAsExposed;
                mpcExpDrop += ms.ExposedDroppedAsConfirm;
            }

            foreach (BoardKey bk in testBoards)
            {
                if (mpcBoards.Contains(bk)) ovlTestMpc++;
            }

            ScanBgStream(bgDir, "val_dev_exact", Split.Validation, d, manifest, expectedRole: FamilyRole.ValDevExact, collectBoards: valDevExactBoards,
                ref bgRowsChecked, ref provFieldErrors, ref roleViolations, mpcRolesOut: null);
            ScanBgStream(bgDir, "val_dev_play", Split.Validation, d, manifest, expectedRole: FamilyRole.ValDevPlay, collectBoards: valDevPlayBoards,
                ref bgRowsChecked, ref provFieldErrors, ref roleViolations, mpcRolesOut: null);

            foreach (BoardKey bk in valDevExactBoards)
            {
                if (valDevPlayBoards.Contains(bk)) ovlDevExactPlay++;
                if (testBoards.Contains(bk) || mpcBoards.Contains(bk)) ovlValProt++;
            }

            foreach (BoardKey bk in valDevPlayBoards)
            {
                if (testBoards.Contains(bk) || mpcBoards.Contains(bk)) ovlValProt++;
            }

            var dy = new DiscYieldSummary { Discs = d };

            // 2. VAL_EARLY_STOP (bg + deep).
            long bgValStored = ScanBgStream(bgDir, "validation", Split.Validation, d, manifest, expectedRole: FamilyRole.ValEarlyStop, collectBoards: valEsBoards,
                ref bgRowsChecked, ref provFieldErrors, ref roleViolations, mpcRolesOut: null);
            dy.BgValStored = bgValStored;
            dy.BgValUnique = valEsBoards.Count;

            foreach (BoardKey bk in valEsBoards)
            {
                if (testBoards.Contains(bk)) { ovlValProt++; IncOvl(overlapBreakdown, "bg_val_vs_test"); }
                if (mpcBoards.Contains(bk)) { ovlValProt++; IncOvl(overlapBreakdown, "bg_val_vs_mpc"); }
                if (valDevExactBoards.Contains(bk) || valDevPlayBoards.Contains(bk)) { ovlValProt++; IncOvl(overlapBreakdown, "bg_val_vs_valdev"); }
                if (panelStartBoards is not null && panelStartBoards.Contains(bk)) { ovlValProt++; IncOvl(overlapBreakdown, "bg_val_vs_panel_start"); }
                if (panelChild1Boards is not null && panelChild1Boards.Contains(bk)) { ovlValProt++; IncOvl(overlapBreakdown, "bg_val_vs_panel_child1"); }
            }

            var exactScoreByBoard = new Dictionary<BoardKey, ExactRecordMeta>();
            var deepValUnique = new HashSet<BoardKey>();
            foreach (string dir in deepDirs)
            {
                string vDirLabel = MakeSafeDeepLabel(dir);
                foreach (string prefix in (string[])["old", "new", "self"])
                {
                    foreach (string p in LabeledData.FindLabPaths(dir, prefix, Split.Validation, d))
                    {
                        LabeledSample[] arr = LabeledData.ReadSamples(p);
                        ProvenanceRecord[] provs = ProvenanceRecord.ReadAll(ProvenanceRecord.SidecarPath(p));
                        for (int i = 0; i < arr.Length; i++)
                        {
                            deepRowsChecked++;
                            ValidateDeepRecord(arr[i], provs[i], d, Split.Validation, FamilyRole.ValEarlyStop, manifest,
                                ref provFieldErrors, ref roleViolations, ref boundRowsTotal, ref timedOutRowsTotal, ref winSentinelAnomalies);
                            BoardKey bk = BoardKey.Of(arr[i].Own, arr[i].Opponent);
                            deepValUnique.Add(bk);
                            valEsBoards.Add(bk);
                            dy.DeepValLabRows++;
                            if (testBoards.Contains(bk)) { ovlValProt++; IncOvl(overlapBreakdown, "deep_val_vs_test"); }
                            if (mpcBoards.Contains(bk)) { ovlValProt++; IncOvl(overlapBreakdown, "deep_val_vs_mpc"); }
                            if (valDevExactBoards.Contains(bk) || valDevPlayBoards.Contains(bk)) { ovlValProt++; IncOvl(overlapBreakdown, "deep_val_vs_valdev"); }
                            if (panelStartBoards is not null && panelStartBoards.Contains(bk)) { ovlValProt++; IncOvl(overlapBreakdown, "deep_val_vs_panel_start"); }
                            if (panelChild1Boards is not null && panelChild1Boards.Contains(bk)) { ovlValProt++; IncOvl(overlapBreakdown, "deep_val_vs_panel_child1"); }

                            CheckExactScore(arr[i], provs[i], bk, d, $"{vDirLabel}/{prefix}/val", exactScoreByBoard, ref exactRowsChecked, ref exactConflicts, exactConflictSummaries);
                        }
                    }
                }

                foreach (string sibP in LabeledData.FindSibPaths(dir, "sib", Split.Validation, d))
                {
                    StrictSibReadResult sr = ReadSibStrict(sibP);
                    ProvenanceRecord[] provs = ProvenanceRecord.ReadAll(ProvenanceRecord.SidecarPath(sibP));
                    int pOff = 0;
                    foreach (SiblingGroup g in sr.Groups)
                    {
                        ReadOnlySpan<ProvenanceRecord> gProv = provs.AsSpan(pOff, g.Children.Length);
                        pOff += g.Children.Length;
                        sibGroupsChecked++;
                        ParentReconstructionResult pr = TryReconstructParent(g, gProv);
                        if (pr.Success)
                        {
                            sibGroupsValid++;
                            BoardKey pk = BoardKey.Of(pr.ParentOwn, pr.ParentOpp);
                            CheckParentProtOverlap(pk, prevTestBoards, prevMpcBoards, prevValDevBoards, prevPanelStartBoards, prevPanelChild1Boards, "val_parent", ref ovlParentProt, overlapBreakdown);
                        }
                        else
                        {
                            sibGroupsInvalid++;
                            if (pr.ValidCandidateCount > 1) sibGroupsAmbiguous++; else sibGroupsCorrupt++;
                            string reason = pr.Error ?? "unknown";
                            sibFailReasons[reason] = sibFailReasons.GetValueOrDefault(reason) + 1;
                        }

                        for (int ci = 0; ci < g.Children.Length; ci++)
                        {
                            deepRowsChecked++;
                            LabeledSample c = g.Children[ci];
                            ValidateDeepRecord(c, gProv[ci], d, Split.Validation, FamilyRole.ValEarlyStop, manifest,
                                ref provFieldErrors, ref roleViolations, ref boundRowsTotal, ref timedOutRowsTotal, ref winSentinelAnomalies);
                            BoardKey bk = BoardKey.Of(c.Own, c.Opponent);
                            valEsBoards.Add(bk);
                            if (testBoards.Contains(bk)) { ovlValProt++; IncOvl(overlapBreakdown, "deep_val_sib_vs_test"); }
                            if (mpcBoards.Contains(bk)) { ovlValProt++; IncOvl(overlapBreakdown, "deep_val_sib_vs_mpc"); }
                            if (valDevExactBoards.Contains(bk) || valDevPlayBoards.Contains(bk)) { ovlValProt++; IncOvl(overlapBreakdown, "deep_val_sib_vs_valdev"); }
                            if (panelStartBoards is not null && panelStartBoards.Contains(bk)) { ovlValProt++; IncOvl(overlapBreakdown, "deep_val_sib_vs_panel_start"); }
                            if (panelChild1Boards is not null && panelChild1Boards.Contains(bk)) { ovlValProt++; IncOvl(overlapBreakdown, "deep_val_sib_vs_panel_child1"); }

                            CheckExactScore(c, gProv[ci], bk, d, $"{vDirLabel}/sib/val", exactScoreByBoard, ref exactRowsChecked, ref exactConflicts, exactConflictSummaries);
                        }
                    }
                }
            }

            dy.DeepValUnique = deepValUnique.Count;

            // 3. TRAIN_CORE background at D (streaming exact validation + cap 2M vs uncapped tracking).
            var bgTrainUnique = new HashSet<BoardKey>();
            var bgTrainCap2MUnique = new HashSet<BoardKey>();
            var bgTrainFamilies = new HashSet<BoardKey>();
            var dedupUncapped = new Dictionary<BoardKey, BestScalarEntry>();
            var dedup2M = new Dictionary<BoardKey, BestScalarEntry>();

            string trBinPath = Path.Combine(bgDir, $"train-d{d:00}.bin");
            if (File.Exists(trBinPath))
            {
                string trProvPath = ProvenanceRecord.SidecarPath(trBinPath);
                long nTotal = new FileInfo(trBinPath).Length / Sample.Bytes;
                long take2M = Math.Min(nTotal, maxPerDiscsDefault);
                dy.BgTrainStored = nTotal;
                dy.BgTrainCap2MStored = take2M;

                long nextCapIdx = 0;
                long nextCapTarget = take2M == nTotal ? 0 : 0;

                using var bs = new BufferedStream(File.OpenRead(trBinPath), 1 << 20);
                using var ps = new BufferedStream(File.OpenRead(trProvPath), 1 << 20);
                Span<byte> sBuf = sBufArr;
                Span<byte> pBuf = pBufArr;

                for (long rowIdx = 0; rowIdx < nTotal; rowIdx++)
                {
                    ReadExactly(bs, sBuf);
                    ReadExactly(ps, pBuf);
                    Sample s = Sample.Read(sBuf);
                    ProvenanceRecord pr = ProvenanceRecord.Read(pBuf);
                    bgRowsChecked++;

                    if ((s.Own & s.Opponent) != 0 || s.Discs != d || pr.Stage != d || pr.SplitId != (byte)Split.Train
                        || pr.Kind != (byte)LabeledKind.GameEnd || pr.Source != (byte)LabeledSource.RelabeledEgaroucid)
                    {
                        provFieldErrors++;
                    }

                    if (pr.Role != FamilyRole.TrainCore || !manifest.TryGetEntry(pr.FamilyKey, out FamilyManifestEntry? me) || me.Role != FamilyRole.TrainCore)
                    {
                        roleViolations++;
                    }

                    BoardKey bk = BoardKey.Of(s.Own, s.Opponent);
                    if (testBoards.Contains(bk)) { ovlTrTest++; IncOvl(overlapBreakdown, "bg_tr_vs_test"); }
                    if (mpcBoards.Contains(bk)) { ovlTrMpc++; IncOvl(overlapBreakdown, "bg_tr_vs_mpc"); }
                    if (valDevExactBoards.Contains(bk) || valDevPlayBoards.Contains(bk)) { ovlTrValDev++; IncOvl(overlapBreakdown, "bg_tr_vs_valdev"); }
                    if (valEsBoards.Contains(bk)) { ovlTrValEs++; IncOvl(overlapBreakdown, "bg_tr_vs_vales"); }
                    if (panelStartBoards is not null && panelStartBoards.Contains(bk)) { ovlTrPanels++; IncOvl(overlapBreakdown, "bg_tr_vs_panel_start"); }
                    if (panelChild1Boards is not null && panelChild1Boards.Contains(bk)) { ovlTrPanels++; IncOvl(overlapBreakdown, "bg_tr_vs_panel_child1"); }

                    bgTrainUnique.Add(bk);
                    bgTrainFamilies.Add(pr.FamilyKey);
                    dy.DedupUncappedPreRows++;
                    ApplyDedupBest(dedupUncapped, bk, new BestScalarEntry(1, 0, 1.0f, IsDeep: false, LabeledKind.GameEnd), ref dy);

                    bool in2M = false;
                    if (take2M == nTotal)
                    {
                        in2M = true;
                    }
                    else if (nextCapIdx < take2M && rowIdx == nextCapTarget)
                    {
                        in2M = true;
                        nextCapIdx++;
                        if (nextCapIdx < take2M)
                        {
                            nextCapTarget = nextCapIdx * nTotal / take2M;
                        }
                    }

                    if (in2M)
                    {
                        bgTrainCap2MUnique.Add(bk);
                        dy.Dedup2MPreRows++;
                        ApplyDedupBest2M(dedup2M, bk, new BestScalarEntry(1, 0, 1.0f, IsDeep: false, LabeledKind.GameEnd), dy);
                    }
                }
            }

            dy.BgTrainUnique = bgTrainUnique.Count;
            dy.BgTrainCap2MUnique = bgTrainCap2MUnique.Count;
            dy.BgTrainDistinctFamilies = bgTrainFamilies.Count;

            // 4. TRAIN_CORE deep corpora at D (all 4 dirs: .lab + .sib).
            var deepLabUnique = new HashSet<BoardKey>();
            var deepAllUnique = new HashSet<BoardKey>();
            var deepFamCounts = new Dictionary<BoardKey, long>();
            var sibUniqueParentsUnion = new HashSet<BoardKey>();

            foreach (string dir in deepDirs)
            {
                string dirLabel = MakeSafeDeepLabel(dir);
                var dirUnique = new HashSet<BoardKey>();
                var dirUniqueParents = new HashSet<BoardKey>();
                long dirStored = 0;
                long dirSibGroups = 0;

                foreach (string prefix in (string[])["old", "new", "self"])
                {
                    List<string> paths = LabeledData.FindLabPaths(dir, prefix, Split.Train, d);
                    if (paths.Count == 0) continue;

                    // Compute TrainCommand / LabeledData.ReadAllShards proportional quota at maxPerDiscsDefault.
                    var shardCounts = paths.Select(p => new FileInfo(p).Length / LabeledSample.Bytes).ToArray();
                    long prefixTotal = shardCounts.Sum();
                    var shardQuotas = ComputeProportionalQuotas(shardCounts, maxPerDiscsDefault);

                    for (int pi = 0; pi < paths.Count; pi++)
                    {
                        LabeledSample[] arr = LabeledData.ReadSamples(paths[pi]);
                        ProvenanceRecord[] provs = ProvenanceRecord.ReadAll(ProvenanceRecord.SidecarPath(paths[pi]));
                        long quota = shardQuotas[pi];
                        long nextQ = 0;
                        long nextQTarget = 0;

                        for (int i = 0; i < arr.Length; i++)
                        {
                            deepRowsChecked++;
                            LabeledSample s = arr[i];
                            ProvenanceRecord pr = provs[i];
                            ValidateDeepRecord(s, pr, d, Split.Train, FamilyRole.TrainCore, manifest,
                                ref provFieldErrors, ref roleViolations, ref boundRowsTotal, ref timedOutRowsTotal, ref winSentinelAnomalies);

                            BoardKey bk = BoardKey.Of(s.Own, s.Opponent);
                            if (testBoards.Contains(bk)) { ovlTrTest++; IncOvl(overlapBreakdown, "deep_lab_vs_test"); }
                            if (mpcBoards.Contains(bk)) { ovlTrMpc++; IncOvl(overlapBreakdown, "deep_lab_vs_mpc"); }
                            if (valDevExactBoards.Contains(bk) || valDevPlayBoards.Contains(bk)) { ovlTrValDev++; IncOvl(overlapBreakdown, "deep_lab_vs_valdev"); }
                            if (valEsBoards.Contains(bk)) { ovlTrValEs++; IncOvl(overlapBreakdown, "deep_lab_vs_vales"); }
                            if (panelStartBoards is not null && panelStartBoards.Contains(bk)) { ovlTrPanels++; IncOvl(overlapBreakdown, "deep_lab_vs_panel_start"); }
                            if (panelChild1Boards is not null && panelChild1Boards.Contains(bk)) { ovlTrPanels++; IncOvl(overlapBreakdown, "deep_lab_vs_panel_child1"); }

                            CheckExactScore(s, pr, bk, d, $"{dirLabel}/{prefix}/train", exactScoreByBoard, ref exactRowsChecked, ref exactConflicts, exactConflictSummaries);

                            dirStored++;
                            dy.DeepTrainLabStored++;
                            TrackDeepStats(dy, s, pr, d);

                            if (!deepLabUnique.Add(bk)) dy.DeepTrainCrossDirDupLab++;
                            if (!deepAllUnique.Add(bk)) dy.DeepTrainCrossDirDupAll++;
                            dirUnique.Add(bk);
                            deepFamCounts[pr.FamilyKey] = deepFamCounts.GetValueOrDefault(pr.FamilyKey) + 1;

                            var entry = new BestScalarEntry(KindPriorityOf(s.Kind), s.Depth, 1.0f, IsDeep: true, s.Kind);
                            dy.DedupUncappedPreRows++;
                            ApplyDedupBest(dedupUncapped, bk, entry, ref dy);

                            bool inCap = false;
                            if (quota >= arr.Length)
                            {
                                inCap = true;
                            }
                            else if (nextQ < quota && i == nextQTarget)
                            {
                                inCap = true;
                                nextQ++;
                                if (nextQ < quota)
                                {
                                    nextQTarget = nextQ * arr.Length / quota;
                                }
                            }

                            if (inCap)
                            {
                                dy.DeepTrainLabCap2M++;
                                dy.Dedup2MPreRows++;
                                ApplyDedupBest2M(dedup2M, bk, entry, dy);
                            }
                        }
                    }
                }

                // .sib groups at D (children have D discs, reconstructed parent has D-1 discs).
                foreach (string sibP in LabeledData.FindSibPaths(dir, "sib", Split.Train, d))
                {
                    StrictSibReadResult sr = ReadSibStrict(sibP);
                    ProvenanceRecord[] provs = ProvenanceRecord.ReadAll(ProvenanceRecord.SidecarPath(sibP));
                    int pOff = 0;
                    foreach (SiblingGroup g in sr.Groups)
                    {
                        ReadOnlySpan<ProvenanceRecord> gProv = provs.AsSpan(pOff, g.Children.Length);
                        pOff += g.Children.Length;
                        sibGroupsChecked++;
                        dirSibGroups++;
                        dy.SibTrainGroupsTotal++;

                        ParentReconstructionResult pr = TryReconstructParent(g, gProv);
                        bool isNewParentUnion = false;
                        if (pr.Success)
                        {
                            sibGroupsValid++;
                            dy.SibTrainGroupsValid++;
                            BoardKey parentKey = BoardKey.Of(pr.ParentOwn, pr.ParentOpp);
                            dirUniqueParents.Add(parentKey);
                            isNewParentUnion = sibUniqueParentsUnion.Add(parentKey);
                            if (isNewParentUnion) dy.SibTrainUniqueParents++; else dy.SibTrainRepeatedParents++;

                            CheckParentProtOverlap(parentKey, prevTestBoards, prevMpcBoards, prevValDevBoards, prevPanelStartBoards, prevPanelChild1Boards, "tr_parent", ref ovlParentProt, overlapBreakdown);
                        }
                        else
                        {
                            sibGroupsInvalid++;
                            dy.SibTrainGroupsInvalid++;
                            if (pr.ValidCandidateCount > 1) sibGroupsAmbiguous++; else sibGroupsCorrupt++;
                            string reason = pr.Error ?? "unknown";
                            sibFailReasons[reason] = sibFailReasons.GetValueOrDefault(reason) + 1;
                            if (pr.Error is not null && pr.Error.Contains("provenance mismatch", StringComparison.OrdinalIgnoreCase))
                            {
                                sibGroupFamInc++;
                            }
                        }

                        // Compute reliable pairs & pair mass (matching TrainCommand.BuildParentPairs).
                        double baseLambda = 1.0 / Math.Max(1, g.Children.Length - 1);
                        List<TrainCommand.SiblingPair> pairsParentNorm = TrainCommand.BuildParentPairs(
                            g, 0, baseLambda, pairMinGap: 1.0, pairFocus: 2.0, pairFocusNorm: "parent", out _);
                        List<TrainCommand.SiblingPair> pairsUnweighted = TrainCommand.BuildParentPairs(
                            g, 0, baseLambda, pairMinGap: 1.0, pairFocus: 1.0, pairFocusNorm: "none", out _);

                        if (pairsParentNorm.Count == 0)
                        {
                            dy.SibTrainZeroPairGroups++;
                            if (isNewParentUnion) dy.SibTrainZeroPairUniqueParents++;
                        }
                        else
                        {
                            double massP = 0, massU = 0;
                            foreach (var pair in pairsParentNorm) massP += pair.Lambda;
                            foreach (var pair in pairsUnweighted) massU += pair.Lambda;
                            dy.SibTrainReliablePairsAll += pairsParentNorm.Count;
                            dy.SibTrainPairMassParentNormAll += massP;
                            dy.SibTrainPairMassUnweightedAll += massU;
                            if (isNewParentUnion)
                            {
                                dy.SibTrainReliablePairsUniqueParents += pairsParentNorm.Count;
                                dy.SibTrainPairMassParentNormUnique += massP;
                            }
                        }

                        for (int ci = 0; ci < g.Children.Length; ci++)
                        {
                            deepRowsChecked++;
                            LabeledSample c = g.Children[ci];
                            ProvenanceRecord cp = gProv[ci];
                            ValidateDeepRecord(c, cp, d, Split.Train, FamilyRole.TrainCore, manifest,
                                ref provFieldErrors, ref roleViolations, ref boundRowsTotal, ref timedOutRowsTotal, ref winSentinelAnomalies);

                            BoardKey bk = BoardKey.Of(c.Own, c.Opponent);
                            if (testBoards.Contains(bk)) { ovlTrTest++; IncOvl(overlapBreakdown, "deep_sib_vs_test"); }
                            if (mpcBoards.Contains(bk)) { ovlTrMpc++; IncOvl(overlapBreakdown, "deep_sib_vs_mpc"); }
                            if (valDevExactBoards.Contains(bk) || valDevPlayBoards.Contains(bk)) { ovlTrValDev++; IncOvl(overlapBreakdown, "deep_sib_vs_valdev"); }
                            if (valEsBoards.Contains(bk)) { ovlTrValEs++; IncOvl(overlapBreakdown, "deep_sib_vs_vales"); }
                            if (panelStartBoards is not null && panelStartBoards.Contains(bk)) { ovlTrPanels++; IncOvl(overlapBreakdown, "deep_sib_vs_panel_start"); }
                            if (panelChild1Boards is not null && panelChild1Boards.Contains(bk)) { ovlTrPanels++; IncOvl(overlapBreakdown, "deep_sib_vs_panel_child1"); }

                            CheckExactScore(c, cp, bk, d, $"{dirLabel}/sib/train", exactScoreByBoard, ref exactRowsChecked, ref exactConflicts, exactConflictSummaries);

                            dirStored++;
                            dy.DeepTrainSibChildStored++;
                            TrackDeepStats(dy, c, cp, d);

                            if (deepLabUnique.Contains(bk)) dy.SibTrainChildOverlapLab++;
                            if (bgTrainUnique.Contains(bk)) dy.SibTrainChildOverlapBg++;

                            if (!deepAllUnique.Add(bk)) dy.DeepTrainCrossDirDupAll++;
                            dirUnique.Add(bk);
                            deepFamCounts[cp.FamilyKey] = deepFamCounts.GetValueOrDefault(cp.FamilyKey) + 1;

                            // Note: TrainCommand also includes sib children as scalars when extra-prefix includes "sib".
                            var entry = new BestScalarEntry(KindPriorityOf(c.Kind), c.Depth, 1.0f, IsDeep: true, c.Kind);
                            dy.DedupUncappedPreRows++;
                            ApplyDedupBest(dedupUncapped, bk, entry, ref dy);
                            dy.Dedup2MPreRows++;
                            ApplyDedupBest2M(dedup2M, bk, entry, dy);
                        }
                    }
                }

                dy.DeepTrainByDirStored[dirLabel] = dirStored;
                dy.DeepTrainByDirUnique[dirLabel] = dirUnique.Count;
                dy.SibTrainGroupsByDir[dirLabel] = dirSibGroups;
                dy.SibTrainUniqueParentsByDir[dirLabel] = dirUniqueParents.Count;
            }

            exactUniqueBoards += exactScoreByBoard.Count;

            dy.DeepTrainLabUnique = deepLabUnique.Count;
            dy.DeepTrainAllUnique = deepAllUnique.Count;
            foreach (BoardKey bk in deepLabUnique)
            {
                if (bgTrainUnique.Contains(bk)) dy.DeepTrainLabOverlapBg++; else dy.DeepTrainLabNewVsBg++;
            }

            foreach (BoardKey bk in deepAllUnique)
            {
                if (bgTrainUnique.Contains(bk)) dy.DeepTrainAllOverlapBg++; else dy.DeepTrainAllNewVsBg++;
                if (bgTrainCap2MUnique.Contains(bk)) dy.DeepTrainAllOverlapBgCap2M++;
            }

            FinalizeDedupCounts(dedup2M, out long u2, out long d2, out long e2, out long h2, out long b2);
            dy.Dedup2MUniqueSurvivors = u2;
            dy.Dedup2MDeepSurvivors = d2;
            dy.Dedup2MExactSurvivors = e2;
            dy.Dedup2MHeurSurvivors = h2;
            dy.Dedup2MBgSurvivors = b2;

            FinalizeDedupCounts(dedupUncapped, out long uu, out long du, out long eu, out long hu, out long bu);
            dy.DedupUncappedUniqueSurvivors = uu;
            dy.DedupUncappedDeepSurvivors = du;
            dy.DedupUncappedExactSurvivors = eu;
            dy.DedupUncappedHeurSurvivors = hu;
            dy.DedupUncappedBgSurvivors = bu;

            dy.DeepTrainDistinctFamilies = deepFamCounts.Count;
            if (deepFamCounts.Count > 0)
            {
                double sumW = 0, sumW2 = 0, maxW = 0;
                foreach (long w in deepFamCounts.Values)
                {
                    sumW += w;
                    sumW2 += (double)w * w;
                    if (w > maxW) maxW = w;
                }

                dy.DeepTrainEffectiveFamilies = sumW2 > 0 ? (sumW * sumW) / sumW2 : 0;
                dy.DeepTrainMaxFamilyShare = sumW > 0 ? maxW / sumW : 0;
            }

            perDiscYield.Add(dy);

            // Preserve protected board sets at D for parent overlap check at D+1.
            prevTestBoards = testBoards;
            prevMpcBoards = mpcBoards;
            var vdUnion = new HashSet<BoardKey>(valDevExactBoards.Count + valDevPlayBoards.Count);
            vdUnion.UnionWith(valDevExactBoards);
            vdUnion.UnionWith(valDevPlayBoards);
            prevValDevBoards = vdUnion;
            prevPanelStartBoards = panelStartBoards;
            prevPanelChild1Boards = panelChild1Boards;
        }

        // Build 60-stage summary (matching EvalWeights stage map) to spot any stage < 500 train or < 50 val.
        var stageSummaries = new List<Dictionary<string, object>>();
        var yieldByD = perDiscYield.ToDictionary(x => x.Discs);
        for (int st = 0; st < 60; st++)
        {
            var discsInStage = new List<int>();
            for (int d = 4; d <= 64; d++)
            {
                if (stageOfDiscs[d] == st) discsInStage.Add(d);
            }

            long trUncapped = 0, tr2M = 0, trDeep = 0, valBg = 0, valDeep = 0, sibUnique = 0;
            foreach (int d in discsInStage)
            {
                if (yieldByD.TryGetValue(d, out DiscYieldSummary? dy))
                {
                    trUncapped += dy.DedupUncappedUniqueSurvivors;
                    tr2M += dy.Dedup2MUniqueSurvivors;
                    trDeep += dy.DeepTrainAllUnique;
                    valBg += dy.BgValUnique;
                    valDeep += dy.DeepValUnique;
                    sibUnique += dy.SibTrainUniqueParents;
                }
            }

            stageSummaries.Add(new Dictionary<string, object>
            {
                ["stage"] = st,
                ["discs"] = discsInStage.Count == 1 ? $"D{discsInStage[0]}" : $"D{discsInStage.First()}..D{discsInStage.Last()}",
                ["train_unique_2m"] = tr2M,
                ["train_unique_uncapped"] = trUncapped,
                ["train_deep_unique"] = trDeep,
                ["val_bg_unique"] = valBg,
                ["val_deep_unique"] = valDeep,
                ["sib_unique_parents"] = sibUnique,
                ["val_deep_below_50"] = valDeep < 50,
            });
        }

        // 5. Optional v0002 raw transcript replay spot-check strictly on TRAIN_CORE rows.
        int spotVerified = 0, spotFailed = 0;
        if (v0002SampleCount > 0)
        {
            (spotVerified, spotFailed) = AuditV0002TranscriptSpotCheck(rawV0002Root, bgDir, manifest, v0002SampleCount, seed: 0x5231_3054UL, errors);
        }

        if (provFieldErrors > 0) errors.Add($"Provenance field errors: {provFieldErrors}");
        if (roleViolations > 0) errors.Add($"Role/manifest violations: {roleViolations}");
        if (ovlTrTest > 0 || ovlTrMpc > 0 || ovlTrValDev > 0 || ovlTrValEs > 0 || ovlTrPanels > 0 || ovlValProt > 0 || ovlDevExactPlay > 0 || ovlTestMpc > 0 || ovlParentProt > 0)
        {
            errors.Add($"Cross-role D4 board overlaps detected: trTest={ovlTrTest}, trMpc={ovlTrMpc}, trValDev={ovlTrValDev}, trValEs={ovlTrValEs}, trPanels={ovlTrPanels}, valProt={ovlValProt}, devExPlay={ovlDevExactPlay}, testMpc={ovlTestMpc}, parentProt={ovlParentProt}");
        }

        if (sibGroupsCorrupt > 0) errors.Add($"Corrupt/invalid sibling groups: {sibGroupsCorrupt}");
        if (exactConflicts > 0) errors.Add($"Conflicting ExactEndgame labels: {exactConflicts}");
        if (spotFailed > 0) errors.Add($"v0002 transcript spot-check failures: {spotFailed}/{v0002SampleCount}");

        string provStatus = errors.Count == 0 ? "verified" : "mismatch";
        string yieldStatus = (provFieldErrors == 0 && roleViolations == 0 && exactConflicts == 0 && sibGroupsCorrupt == 0) ? "verified" : "mismatch";

        return new ProvAndYieldReport(
            provStatus,
            yieldStatus,
            bgRowsChecked,
            deepRowsChecked,
            provFieldErrors,
            roleViolations,
            ovlTrTest,
            ovlTrMpc,
            ovlTrValDev,
            ovlTrValEs,
            ovlTrPanels,
            ovlValProt,
            ovlDevExactPlay,
            ovlTestMpc,
            ovlParentProt,
            overlapBreakdown,
            sibGroupsChecked,
            sibGroupsValid,
            sibGroupsAmbiguous,
            sibGroupsCorrupt,
            sibGroupsInvalid,
            sibGroupFamInc,
            sibFailReasons,
            exactRowsChecked,
            exactUniqueBoards,
            exactConflicts,
            exactConflictSummaries,
            boundRowsTotal,
            timedOutRowsTotal,
            winSentinelAnomalies,
            mpcDiscsChecked,
            mpcDiscsAbove500k,
            mpcMaxRows,
            mpcMaxDisc,
            mpcIdxMis,
            mpcRoleMis,
            mpcConfAdm,
            mpcExpDrop,
            mpcPerDisc,
            v0002SampleCount,
            spotVerified,
            spotFailed,
            perDiscYield,
            stageSummaries,
            errors);
    }

    private static void CheckParentProtOverlap(
        BoardKey parentKey,
        HashSet<BoardKey>? prevTest,
        HashSet<BoardKey>? prevMpc,
        HashSet<BoardKey>? prevValDev,
        HashSet<BoardKey>? prevPanelStart,
        HashSet<BoardKey>? prevPanelChild1,
        string prefix,
        ref long total,
        Dictionary<string, long> breakdown)
    {
        if (prevTest is not null && prevTest.Contains(parentKey)) { total++; breakdown[$"{prefix}_vs_test"] = breakdown.GetValueOrDefault($"{prefix}_vs_test") + 1; }
        if (prevMpc is not null && prevMpc.Contains(parentKey)) { total++; breakdown[$"{prefix}_vs_mpc"] = breakdown.GetValueOrDefault($"{prefix}_vs_mpc") + 1; }
        if (prevValDev is not null && prevValDev.Contains(parentKey)) { total++; breakdown[$"{prefix}_vs_valdev"] = breakdown.GetValueOrDefault($"{prefix}_vs_valdev") + 1; }
        if (prevPanelStart is not null && prevPanelStart.Contains(parentKey)) { total++; breakdown[$"{prefix}_vs_panel_start"] = breakdown.GetValueOrDefault($"{prefix}_vs_panel_start") + 1; }
        if (prevPanelChild1 is not null && prevPanelChild1.Contains(parentKey)) { total++; breakdown[$"{prefix}_vs_panel_child1"] = breakdown.GetValueOrDefault($"{prefix}_vs_panel_child1") + 1; }
    }

    private static long ScanBgStream(
        string bgDir,
        string prefix,
        Split expectedSplit,
        int d,
        FamilyPartitionManifest manifest,
        FamilyRole? expectedRole,
        HashSet<BoardKey> collectBoards,
        ref long bgRowsChecked,
        ref long provFieldErrors,
        ref long roleViolations,
        List<FamilyRole>? mpcRolesOut)
    {
        string binPath = Path.Combine(bgDir, $"{prefix}-d{d:00}.bin");
        if (!File.Exists(binPath)) return 0;
        string provPath = ProvenanceRecord.SidecarPath(binPath);
        long n = new FileInfo(binPath).Length / Sample.Bytes;
        using var bs = new BufferedStream(File.OpenRead(binPath), 1 << 20);
        using var ps = new BufferedStream(File.OpenRead(provPath), 1 << 20);
        Span<byte> sBuf = stackalloc byte[Sample.Bytes];
        Span<byte> pBuf = stackalloc byte[ProvenanceRecord.Bytes];

        for (long i = 0; i < n; i++)
        {
            ReadExactly(bs, sBuf);
            ReadExactly(ps, pBuf);
            Sample s = Sample.Read(sBuf);
            ProvenanceRecord pr = ProvenanceRecord.Read(pBuf);
            bgRowsChecked++;

            if ((s.Own & s.Opponent) != 0 || s.Discs != d || pr.Stage != d || pr.SplitId != (byte)expectedSplit
                || pr.Kind != (byte)LabeledKind.GameEnd || pr.Source != (byte)LabeledSource.RelabeledEgaroucid)
            {
                provFieldErrors++;
            }

            bool roleOk = manifest.TryGetEntry(pr.FamilyKey, out FamilyManifestEntry? me) && me.Role == pr.Role;
            if (expectedRole.HasValue)
            {
                roleOk = roleOk && pr.Role == expectedRole.Value;
            }
            else if (expectedSplit == Split.Mpc)
            {
                roleOk = roleOk && FamilyPartitionManifest.IsMpcRole(pr.Role);
            }

            if (!roleOk)
            {
                roleViolations++;
            }

            mpcRolesOut?.Add(pr.Role);
            collectBoards.Add(BoardKey.Of(s.Own, s.Opponent));
        }

        return n;
    }

    private static void ValidateDeepRecord(
        LabeledSample s,
        ProvenanceRecord pr,
        int d,
        Split expectedSplit,
        FamilyRole expectedRole,
        FamilyPartitionManifest manifest,
        ref long provFieldErrors,
        ref long roleViolations,
        ref long boundRowsTotal,
        ref long timedOutRowsTotal,
        ref long winSentinelAnomalies)
    {
        if ((s.Own & s.Opponent) != 0 || s.Discs != d || pr.Stage != d || pr.SplitId != (byte)expectedSplit
            || pr.Kind != (byte)s.Kind || pr.Source != (byte)s.Source || pr.AchievedDepth != s.Depth
            || pr.UncertaintyCenti != s.UncertaintyCenti || Math.Abs(s.ScoreCenti) > 6400)
        {
            provFieldErrors++;
        }

        if (pr.Role != expectedRole || !manifest.TryGetEntry(pr.FamilyKey, out FamilyManifestEntry? me) || me.Role != expectedRole)
        {
            roleViolations++;
        }

        if (s.Kind == LabeledKind.Bound) boundRowsTotal++;
        if ((s.Flags & 2) != 0) timedOutRowsTotal++;
        if (s.Kind == LabeledKind.ExactEndgame && (s.ScoreCenti % 100 != 0))
        {
            winSentinelAnomalies++;
        }
    }

    private static void CheckExactScore(
        LabeledSample s,
        ProvenanceRecord pr,
        BoardKey bk,
        int d,
        string originLabel,
        Dictionary<BoardKey, ExactRecordMeta> exactScoreByBoard,
        ref long exactRowsChecked,
        ref long exactConflicts,
        List<string> conflictSummaries)
    {
        if (s.Kind != LabeledKind.ExactEndgame) return;
        exactRowsChecked++;
        if (exactScoreByBoard.TryGetValue(bk, out ExactRecordMeta prev))
        {
            if (prev.ScoreCenti != s.ScoreCenti)
            {
                exactConflicts++;
                if (conflictSummaries.Count < 50)
                {
                    conflictSummaries.Add(
                        $"D{d:00} | first=({prev.OriginLabel}, sc={prev.ScoreCenti}, req={prev.ReqDepth}, ach={prev.AchDepth}, fl={prev.Flags}, src={prev.Source}, th={prev.TeacherHash:x16}) vs second=({originLabel}, sc={s.ScoreCenti}, req={pr.RequestedDepth}, ach={pr.AchievedDepth}, fl={s.Flags}, src={(byte)s.Source}, th={pr.TeacherConfigHash:x16})");
                }
            }
        }
        else
        {
            exactScoreByBoard[bk] = new ExactRecordMeta(s.ScoreCenti, originLabel, pr.RequestedDepth, pr.AchievedDepth, s.Flags, (byte)s.Source, pr.TeacherConfigHash);
        }
    }

    private static void TrackDeepStats(DiscYieldSummary dy, LabeledSample s, ProvenanceRecord pr, int d)
    {
        switch (s.Kind)
        {
            case LabeledKind.ExactEndgame: dy.DeepTrainExactRows++; break;
            case LabeledKind.DeepHeuristic: dy.DeepTrainHeurRows++; break;
            case LabeledKind.Bound: dy.DeepTrainBoundRows++; break;
        }

        if ((s.Flags & 2) != 0) dy.DeepTrainTimedOutRows++;
        if ((s.Flags & 1) != 0) dy.DeepTrainForcedPassRows++;
        int empties = 64 - d;
        if (s.Kind == LabeledKind.ExactEndgame && pr.RequestedDepth < empties)
        {
            // Requested ordinary search but forced move chain crossed into exact endgame cutoff.
            dy.DeepTrainForcedCutoffCrossings++;
        }

        string depthBucket = s.Kind == LabeledKind.ExactEndgame
            ? "exact"
            : s.Kind == LabeledKind.Bound
                ? "bound"
                : $"d{s.Depth:00}";
        dy.DeepTrainByAchievedDepth[depthBucket] = dy.DeepTrainByAchievedDepth.GetValueOrDefault(depthBucket) + 1;
        string srcName = s.Source.ToString();
        dy.DeepTrainBySource[srcName] = dy.DeepTrainBySource.GetValueOrDefault(srcName) + 1;
        string th = $"{pr.TeacherConfigHash:x16}";
        dy.DeepTrainByTeacherHash[th] = dy.DeepTrainByTeacherHash.GetValueOrDefault(th) + 1;
    }

    private static void ApplyDedupBest(Dictionary<BoardKey, BestScalarEntry> map, BoardKey bk, BestScalarEntry r, ref DiscYieldSummary dy)
    {
        if (!map.TryGetValue(bk, out BestScalarEntry cur))
        {
            map[bk] = r;
            return;
        }

        dy.DedupUncappedDropped++;
        if (IsBetterScalar(r, cur))
        {
            map[bk] = r;
        }
    }

    private static void ApplyDedupBest2M(Dictionary<BoardKey, BestScalarEntry> map, BoardKey bk, BestScalarEntry r, DiscYieldSummary dy)
    {
        if (!map.TryGetValue(bk, out BestScalarEntry cur))
        {
            map[bk] = r;
            return;
        }

        dy.Dedup2MDropped++;
        if (IsBetterScalar(r, cur))
        {
            map[bk] = r;
        }
    }

    private static bool IsBetterScalar(BestScalarEntry r, BestScalarEntry cur) =>
        r.KindPriority > cur.KindPriority
        || (r.KindPriority == cur.KindPriority && r.Depth > cur.Depth)
        || (r.KindPriority == cur.KindPriority && r.Depth == cur.Depth && r.Weight > cur.Weight);

    private static void FinalizeDedupCounts(
        Dictionary<BoardKey, BestScalarEntry> map,
        out long unique,
        out long deep,
        out long exact,
        out long heur,
        out long bg)
    {
        unique = map.Count;
        deep = 0; exact = 0; heur = 0; bg = 0;
        foreach (BestScalarEntry e in map.Values)
        {
            if (e.IsDeep)
            {
                deep++;
                if (e.Kind == LabeledKind.ExactEndgame) exact++;
                else if (e.Kind == LabeledKind.DeepHeuristic) heur++;
            }
            else
            {
                bg++;
            }
        }
    }

    private static long[] ComputeProportionalQuotas(long[] counts, long max)
    {
        var quotas = new long[counts.Length];
        long total = counts.Sum();
        if (total <= max)
        {
            Array.Copy(counts, quotas, counts.Length);
            return quotas;
        }

        long remainingMax = max;
        long remainingTotal = total;
        for (int i = 0; i < counts.Length && remainingMax > 0 && remainingTotal > 0; i++)
        {
            quotas[i] = i == counts.Length - 1
                ? Math.Min(counts[i], remainingMax)
                : Math.Min(counts[i], (long)Math.Round(counts[i] * ((double)remainingMax / remainingTotal)));
            remainingMax -= quotas[i];
            remainingTotal -= counts[i];
        }

        return quotas;
    }

    private static (int Verified, int Failed) AuditV0002TranscriptSpotCheck(
        string rawDataRoot,
        string bgDir,
        FamilyPartitionManifest manifest,
        int sampleCount,
        ulong seed,
        List<string> errors)
    {
        // Build exact ConvertCommand.FindJobs fileId -> (path, randomMoves) map.
        var jobs = new List<(string Path, int FileId, int RandomMoves)>();
        foreach (string rel in RawV0002Folders)
        {
            string folder = Path.Combine(rawDataRoot, rel);
            if (!Directory.Exists(folder)) continue;
            foreach (string moveFolder in Directory.GetDirectories(folder)
                .Where(d => int.TryParse(Path.GetFileName(d), CultureInfo.InvariantCulture, out _))
                .OrderBy(d => int.Parse(Path.GetFileName(d), CultureInfo.InvariantCulture)))
            {
                int rm = int.Parse(Path.GetFileName(moveFolder), CultureInfo.InvariantCulture);
                foreach (string f in Directory.GetFiles(moveFolder, "*.txt").Order(StringComparer.Ordinal))
                {
                    jobs.Add((f, jobs.Count + 1, rm));
                }
            }
        }

        if (jobs.Count == 0)
        {
            errors.Add("v0002 raw source folders not found for transcript spot-check.");
            return (0, sampleCount);
        }

        var jobById = jobs.ToDictionary(j => j.FileId);
        var rng = new SplitMix64Rng(seed);
        var samplesByFile = new Dictionary<int, List<(int LineNo, int Discs, Sample Sample, ProvenanceRecord Prov)>>();

        int perDisc = Math.Max(1, sampleCount / 52);
        int picked = 0;
        byte[] spotSBuf = new byte[Sample.Bytes];
        byte[] spotPBuf = new byte[ProvenanceRecord.Bytes];
        for (int d = 12; d <= 63 && picked < sampleCount; d++)
        {
            string binPath = Path.Combine(bgDir, $"train-d{d:00}.bin");
            string provPath = ProvenanceRecord.SidecarPath(binPath);
            if (!File.Exists(binPath) || !File.Exists(provPath)) continue;
            long count = new FileInfo(binPath).Length / Sample.Bytes;
            if (count <= 0) continue;

            int want = d == 63 ? sampleCount - picked : Math.Min(perDisc, sampleCount - picked);
            using var bf = File.OpenRead(binPath);
            using var pf = File.OpenRead(provPath);
            Span<byte> sBuf = spotSBuf;
            Span<byte> pBuf = spotPBuf;

            for (int k = 0; k < want; k++)
            {
                long idx = (long)(rng.NextUInt64() % (ulong)count);
                bf.Seek(idx * Sample.Bytes, SeekOrigin.Begin);
                pf.Seek(idx * ProvenanceRecord.Bytes, SeekOrigin.Begin);
                ReadExactly(bf, sBuf);
                ReadExactly(pf, pBuf);
                Sample s = Sample.Read(sBuf);
                ProvenanceRecord pr = ProvenanceRecord.Read(pBuf);
                int fileId = (int)(pr.GameId >> 32);
                int lineNo = (int)(pr.GameId & 0xFFFFFFFFUL);
                if (!samplesByFile.TryGetValue(fileId, out var list))
                {
                    list = [];
                    samplesByFile[fileId] = list;
                }

                list.Add((lineNo, d, s, pr));
                picked++;
            }
        }

        int verified = 0, failed = 0;
        foreach (var (fileId, list) in samplesByFile)
        {
            if (!jobById.TryGetValue(fileId, out var job))
            {
                failed += list.Count;
                continue;
            }

            var wantedLines = list.Select(x => x.LineNo).ToHashSet();
            var lineText = new Dictionary<int, string>();
            int curLine = 0;
            foreach (string raw in File.ReadLines(job.Path))
            {
                curLine++;
                if (wantedLines.Contains(curLine))
                {
                    lineText[curLine] = raw.Trim();
                    if (lineText.Count == wantedLines.Count) break;
                }
            }

            foreach (var item in list)
            {
                if (!lineText.TryGetValue(item.LineNo, out string? record) || record.Length == 0 || record.Length % 2 != 0)
                {
                    failed++;
                    continue;
                }

                // Replay identically to ConvertCommand.ReadGames.
                Board board = Board.Initial;
                Player toMove = Player.Black;
                ulong famOwn = board.Discs(Player.Black);
                ulong famOpp = board.Discs(Player.White);
                bool famCaptured = false;
                bool passBeforeFam = false;
                bool valid = true;
                var positions = new List<(ulong Own, ulong Opp, Player ToMove, byte PassFlags)>(60);

                for (int ply = 0; ply < record.Length / 2; ply++)
                {
                    bool forcedPass = false;
                    if (!board.HasLegalMove(toMove))
                    {
                        toMove = toMove.Opponent();
                        forcedPass = true;
                        if (!famCaptured) passBeforeFam = true;
                    }

                    if (!Square.TryParse(record.Substring(2 * ply, 2).ToLowerInvariant(), out Square? sq) || !board.IsLegal(toMove, sq.Value))
                    {
                        valid = false;
                        break;
                    }

                    if (ply >= job.RandomMoves)
                    {
                        byte pflags = (byte)((forcedPass ? 1 : 0) | (passBeforeFam ? 2 : 0));
                        positions.Add((board.Discs(toMove), board.Discs(toMove.Opponent()), toMove, pflags));
                    }

                    board = board.Play(toMove, sq.Value);
                    toMove = toMove.Opponent();
                    if (!famCaptured && (ply + 1 >= Provenance.FamilyPly || ply + 1 == record.Length / 2))
                    {
                        famOwn = board.Discs(toMove);
                        famOpp = board.Discs(toMove.Opponent());
                        famCaptured = true;
                    }
                }

                if (!valid || !board.IsGameOver)
                {
                    failed++;
                    continue;
                }

                BoardKey famKey = BoardKey.Of(famOwn, famOpp);
                if (famKey != item.Prov.FamilyKey || manifest.RoleOf(famKey) != FamilyRole.TrainCore)
                {
                    failed++;
                    continue;
                }

                int blackFinal = LabeledData.FinalScore(board.Discs(Player.Black), board.Discs(Player.White));
                bool matchedRow = false;
                foreach (var pos in positions)
                {
                    int discs = BitOperations.PopCount(pos.Own | pos.Opp);
                    if (discs != item.Discs) continue;
                    sbyte sc = (sbyte)(pos.ToMove == Player.Black ? blackFinal : -blackFinal);
                    byte side = pos.ToMove == Player.Black ? (byte)0 : (byte)1;
                    if (pos.Own == item.Sample.Own && pos.Opp == item.Sample.Opponent && sc == item.Sample.Score
                        && side == item.Prov.ActualSide && pos.PassFlags == item.Prov.PassFlags)
                    {
                        matchedRow = true;
                        break;
                    }
                }

                if (matchedRow) verified++; else failed++;
            }
        }

        return (verified, failed);
    }

    internal static RefAuditReport AuditReferences(string repoRoot, string trainingRoot, string refDllsDir)
    {
        var errors = new List<string>();
        var models = new List<ModelInspection>();

        var modelTargets = new (string Label, string BinPath, string? CkptPath)[]
        {
            ("A_tracked", Path.Combine(repoRoot, "Stello.Net", "Book", "stello-eval.bin"), null),
            ("A_training_copy", Path.Combine(trainingRoot, "p51-s16-t3pure-k50mh.bin"), Path.Combine(trainingRoot, "p51-s16-t3pure.ckpt")),
            ("R_clean", Path.Combine(trainingRoot, "sp05-models", "r_clean_s16_k50mh.bin"), Path.Combine(trainingRoot, "sp05-models", "r_clean_s16.ckpt")),
            ("C2_shrunk", Path.Combine(trainingRoot, "sp05-models", "s2_c2_supm1_k30mh.bin"), Path.Combine(trainingRoot, "sp05-models", "s2_c2.ckpt")),
            ("Tier2", Path.Combine(trainingRoot, "t2-a2-blended10m-k30.bin"), Path.Combine(trainingRoot, "t2-a2-blended10m-full.ckpt")),
            ("stello17", Path.Combine(trainingRoot, "p51-s17-t3pure-k30s1.bin"), Path.Combine(trainingRoot, "p51-s17-t3pure.ckpt")),
        };

        foreach (var (label, binPath, ckptPath) in modelTargets)
        {
            if (!File.Exists(binPath))
            {
                models.Add(new ModelInspection(label, false, 0, "", null, false, false, false, null, "File not found"));
                errors.Add($"Missing reference model {label}");
                continue;
            }

            long len = new FileInfo(binPath).Length;
            string sha = Provenance.FileSha256(binPath);
            string? fmtSummary = null;
            string? err = null;
            try
            {
                EvalWeights w = EvalWeights.Load(binPath);
                fmtSummary = $"set={w.Set.Name}, stages={w.Stages}, u={w.UnitsPerDisc}, mob={w.HasMobility}, mob2d={w.HasMobility2D}";
            }
            catch (Exception ex)
            {
                err = ex.Message;
                errors.Add($"Failed to decode {label}: {ex.Message}");
            }

            bool hasCkpt = ckptPath is not null && File.Exists(ckptPath);
            bool hasRaw = ckptPath is not null && File.Exists(ckptPath + ".raw");
            bool hasCounts = ckptPath is not null && File.Exists(ckptPath + ".counts");
            string? ckptSummary = null;
            if (hasCkpt || hasRaw || hasCounts)
            {
                var parts = new List<string>();
                if (hasCkpt) parts.Add(InspectCheckpointHeader(ckptPath!, "ckpt"));
                if (hasRaw) parts.Add(InspectCheckpointHeader(ckptPath! + ".raw", "raw"));
                if (hasCounts) parts.Add(InspectCountsHeader(ckptPath! + ".counts"));
                ckptSummary = string.Join("; ", parts);
            }

            models.Add(new ModelInspection(label, true, len, sha, fmtSummary, hasCkpt, hasRaw, hasCounts, ckptSummary, err));
        }

        // Verify A tracked == A training copy.
        if (models.Count >= 2 && models[0].Exists && models[1].Exists && models[0].Sha256 != models[1].Sha256)
        {
            errors.Add("Tracked stello-eval.bin SHA-256 differs from p51-s16-t3pure-k50mh.bin.");
        }

        var sp05ModelsExt = CountExtensions(Path.Combine(trainingRoot, "sp05-models"));
        var rootTrainingExt = CountExtensions(trainingRoot);

        var refDlls = new List<Dictionary<string, object>>();
        if (Directory.Exists(refDllsDir))
        {
            foreach (string dll in Directory.GetFiles(refDllsDir, "*.dll").Order(StringComparer.Ordinal))
            {
                refDlls.Add(new Dictionary<string, object>
                {
                    ["name"] = Path.GetFileName(dll),
                    ["bytes"] = new FileInfo(dll).Length,
                    ["sha256"] = Provenance.FileSha256(dll),
                });
            }
        }

        string status = errors.Count == 0 ? "verified" : "mismatch";
        return new RefAuditReport(status, models, sp05ModelsExt, rootTrainingExt, refDlls, errors);
    }

    private static string InspectCheckpointHeader(string path, string tag)
    {
        try
        {
            using var br = new BinaryReader(File.OpenRead(path));
            byte b0 = br.ReadByte(), b1 = br.ReadByte(), b2 = br.ReadByte(), b3 = br.ReadByte();
            int ver = br.ReadInt32();
            int stages = br.ReadInt32();
            int nonNull = 0, firstLen = 0;
            for (int s = 0; s < stages; s++)
            {
                if (br.ReadBoolean())
                {
                    int len = br.ReadInt32();
                    if (firstLen == 0) firstLen = len;
                    nonNull++;
                    br.BaseStream.Seek((long)len * sizeof(double), SeekOrigin.Current);
                }
            }

            bool exactEof = br.BaseStream.Position == br.BaseStream.Length;
            string magic = Encoding.ASCII.GetString([b0, b1, b2, b3]);
            return $"{tag}:{magic}v{ver}({nonNull}/{stages}x{firstLen},eof={exactEof})";
        }
        catch (Exception ex)
        {
            return $"{tag}:ERR({ex.Message})";
        }
    }

    private static string InspectCountsHeader(string path)
    {
        try
        {
            using var br = new BinaryReader(File.OpenRead(path));
            byte b0 = br.ReadByte(), b1 = br.ReadByte(), b2 = br.ReadByte(), b3 = br.ReadByte();
            int ver = br.ReadInt32();
            int stages = br.ReadInt32();
            int nonNull = 0, firstLen = 0;
            for (int s = 0; s < stages; s++)
            {
                if (br.ReadBoolean())
                {
                    int len = br.ReadInt32();
                    if (firstLen == 0) firstLen = len;
                    nonNull++;
                    br.BaseStream.Seek((long)len * sizeof(int), SeekOrigin.Current);
                }
            }

            bool exactEof = br.BaseStream.Position == br.BaseStream.Length;
            string magic = Encoding.ASCII.GetString([b0, b1, b2, b3]);
            return $"counts:{magic}v{ver}({nonNull}/{stages}x{firstLen},eof={exactEof})";
        }
        catch (Exception ex)
        {
            return $"counts:ERR({ex.Message})";
        }
    }

    private static Dictionary<string, int> CountExtensions(string dir)
    {
        var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(dir)) return result;
        foreach (string f in Directory.GetFiles(dir))
        {
            string ext = Path.GetExtension(f).ToLowerInvariant();
            if (string.IsNullOrEmpty(ext)) ext = "(none)";
            result[ext] = result.GetValueOrDefault(ext) + 1;
        }

        return result;
    }

    private static string MakeSafeDeepLabel(string dir)
    {
        string normalized = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string leaf = Path.GetFileName(normalized);
        string parent = Path.GetFileName(Path.GetDirectoryName(normalized) ?? "");
        return parent.Equals("sp05-clean-r", StringComparison.OrdinalIgnoreCase)
            ? $"sp05-clean-r/{leaf}"
            : leaf;
    }

    private static bool TryParseDiscsFromFileName(string fileName, out int discs)
    {
        discs = 0;
        int idx = fileName.IndexOf("-d", StringComparison.OrdinalIgnoreCase);
        if (idx < 0 || idx + 4 > fileName.Length) return false;
        return int.TryParse(fileName.AsSpan(idx + 2, 2), NumberStyles.None, CultureInfo.InvariantCulture, out discs);
    }

    private static void ReadExactly(Stream stream, Span<byte> buffer)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int n = stream.Read(buffer[total..]);
            if (n == 0)
            {
                throw new EndOfStreamException($"Unexpected EOF after {total}/{buffer.Length} bytes.");
            }

            total += n;
        }
    }
}
