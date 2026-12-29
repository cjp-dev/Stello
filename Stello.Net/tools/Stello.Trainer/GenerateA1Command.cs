using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using Stello.BookTool;
using Stello.Engine;
using Stello.Engine.Evaluation;
using Stello.Engine.Search;

namespace Stello.Trainer;

/// <summary>
/// Stage 1A corpus generation, untouched regret-set builder, split leakage verifier, and independent teacher
/// cross-check (<c>edax-avx</c> / <c>egaroucid8-cpp</c>) for Track A1.
/// </summary>
internal static class GenerateA1Command
{
    public static int Relabel(Options options)
    {
        options.Allow("data", "out", "min-discs", "max-discs", "train-per-discs", "val-per-discs", "test-per-discs",
            "mid-depth", "low-depth", "exact-empties", "workers", "hash-bits", "dedup-d4", "overwrite",
            "shard", "write-old", "skip-existing-dirs",
            "family-manifest", "eval", "write-prov", "exclude-boards", "exact-timeout-s");
        string dataDir = options.Text("data") ?? Path.Combine(TrainerProgram.RepositoryFolder(), "Training data", "stello-bin-v6");
        string outDir = options.Text("out") ?? Path.Combine(TrainerProgram.RepositoryFolder(), "Training data", "stello-a1-v6");
        int minDiscs = options.Number("min-discs", 6, TrainingData.MinDiscs, TrainingData.MaxDiscs);
        int maxDiscs = options.Number("max-discs", 58, minDiscs, TrainingData.MaxDiscs);
        int trainCap = options.Number("train-per-discs", 150_000, 0, 10_000_000);
        int valCap = options.Number("val-per-discs", 10_000, 0, 1_000_000);
        int testCap = options.Number("test-per-discs", 10_000, 0, 1_000_000);
        int midDepth = options.Number("mid-depth", 14, 2, 24);
        int lowDepth = options.Number("low-depth", 12, 2, 24);
        int exactEmpties = options.Number("exact-empties", 20, 0, 26);
        int workers = options.Number("workers", Environment.ProcessorCount, 1, 256);
        int hashBits = options.Number("hash-bits", 20, 12, 26);
        bool dedupD4 = (options.Text("dedup-d4") ?? "on").Equals("on", StringComparison.OrdinalIgnoreCase);
        bool overwrite = (options.Text("overwrite") ?? "off").Equals("on", StringComparison.OrdinalIgnoreCase);
        int shard = options.Number("shard", 0, 0, 99);
        bool writeOld = (options.Text("write-old") ?? "on").Equals("on", StringComparison.OrdinalIgnoreCase);
        string[] skipExistingDirs = (options.Text("skip-existing-dirs") ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string? familyManifestPath = options.Text("family-manifest");
        FamilyPartitionManifest? familyManifest = familyManifestPath is not null
            ? FamilyPartitionManifest.Load(familyManifestPath, requireComplete: true)
            : null;
        string? evalPath = options.Text("eval");
        EvalWeights? customWeights = evalPath is not null ? EvalWeights.Load(evalPath) : null;
        SearchOptions searchOpts = customWeights is not null
            ? SearchOptions.Default with { Pattern = customWeights }
            : SearchOptions.Default;
        bool writeProv = (options.Text("write-prov") ?? (familyManifest is not null ? "on" : "off"))
            .Equals("on", StringComparison.OrdinalIgnoreCase);
        string[] excludeBoardFiles = (options.Text("exclude-boards") ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        HashSet<BoardKey> extraExcludedBoards = Provenance.LoadExcludedBoardKeys(excludeBoardFiles);
        int exactTimeoutSec = options.Number("exact-timeout-s", 0, 0, 3600);

        if (!Directory.Exists(dataDir))
        {
            throw new ArgumentException($"Stage 0 data directory not found: {dataDir}");
        }

        Directory.CreateDirectory(outDir);
        string evalSha = evalPath is not null ? Provenance.FileSha256(evalPath) : "embedded";
        ulong teacherHash = Provenance.ComputeConfigHash($"relabel|eval={evalSha}|mid={midDepth}|low={lowDepth}|exact={exactEmpties}|shard={shard}");
        Console.WriteLine($"relabel-a1: {dataDir} -> {outDir} (shard {shard}, write-old={writeOld}, write-prov={writeProv}, eval={evalSha[..Math.Min(12, evalSha.Length)]}), d{minDiscs}..d{maxDiscs}, " +
            $"caps {trainCap:N0}/{valCap:N0}/{testCap:N0}, depth {midDepth} (low {lowDepth}), exact <= {exactEmpties}e, " +
            $"dedup-d4={dedupD4}, workers={workers}.");

        var clock = Stopwatch.StartNew();
        long totalRelabeled = 0;
        long totalForcedPasses = 0;
        long totalTimeouts = 0;
        long excludedLeakage = 0;

        Split[] splits = [Split.Test, Split.Validation, Split.Train];
        for (int d = minDiscs; d <= maxDiscs; d++)
        {
            HashSet<BoardKey>? testCanonical = LoadCanonicalBoardSet(dataDir, Split.Test, d);
            HashSet<BoardKey>? mpcCanonical = LoadCanonicalBoardSet(dataDir, Split.Mpc, d);

            foreach (Split split in splits)
            {
                int targetCap = split switch
                {
                    Split.Train => trainCap,
                    Split.Validation => valCap,
                    Split.Test => testCap,
                    _ => 0,
                };
                if (targetCap <= 0)
                {
                    continue;
                }

                string oldPath = LabeledData.LabShardPath(outDir, "old", split, d, shard);
                string newPath = LabeledData.LabShardPath(outDir, "new", split, d, shard);
                string newProvPath = ProvenanceRecord.SidecarPath(newPath);
                if (!overwrite && File.Exists(newPath) && (!writeOld || File.Exists(oldPath)) && (!writeProv || File.Exists(newProvPath)))
                {
                    continue;
                }

                HashSet<BoardKey>? seen = dedupD4 ? new HashSet<BoardKey>(targetCap) : null;
                long existingCount = 0;
                if (seen is not null)
                {
                    string fullNewPath = Path.GetFullPath(newPath);
                    foreach (string existingPath in LabeledData.FindLabPaths(outDir, "new", split, d))
                    {
                        if (string.Equals(Path.GetFullPath(existingPath), fullNewPath, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        LabeledSample[] existing = LabeledData.ReadSamples(existingPath);
                        existingCount += existing.Length;
                        foreach (LabeledSample es in existing)
                        {
                            seen.Add(BoardKey.Of(es.Own, es.Opponent));
                        }
                    }

                    foreach (string skipDir in skipExistingDirs)
                    {
                        foreach (string existingPath in LabeledData.FindLabPaths(skipDir, "new", split, d))
                        {
                            LabeledSample[] existing = LabeledData.ReadSamples(existingPath);
                            existingCount += existing.Length;
                            foreach (LabeledSample es in existing)
                            {
                                seen.Add(BoardKey.Of(es.Own, es.Opponent));
                            }
                        }
                    }
                }

                // Oversample raw binary load when dedup/exclusion/existing-shard skips drop already-seen boards.
                long rawLoadCap = dedupD4
                    ? Math.Min(10_000_000L, (targetCap + existingCount) * 2 + targetCap)
                    : (long)targetCap * 2;
                string srcBinPath = Path.Combine(dataDir, TrainingData.FileName(split, d));
                if (!File.Exists(srcBinPath))
                {
                    continue;
                }

                Sample[] raw = TrainingData.Load(dataDir, split, d, rawLoadCap);
                if (raw.Length == 0)
                {
                    continue;
                }

                ProvenanceRecord[]? srcProv = null;
                if (writeProv)
                {
                    string srcProvPath = ProvenanceRecord.SidecarPath(srcBinPath);
                    if (!File.Exists(srcProvPath))
                    {
                        throw new FileNotFoundException($"--write-prov requires source provenance sidecar: {srcProvPath}", srcProvPath);
                    }

                    ProvenanceRecord[] allProv = ProvenanceRecord.ReadAll(srcProvPath);
                    long totalSrcRows = new FileInfo(srcBinPath).Length / Sample.Bytes;
                    if (allProv.Length != totalSrcRows)
                    {
                        throw new InvalidDataException($"Source sidecar mismatch for {srcBinPath}: data={totalSrcRows}, prov={allProv.Length}.");
                    }

                    srcProv = new ProvenanceRecord[raw.Length];
                    for (int i = 0; i < raw.Length; i++)
                    {
                        long srcIdx = raw.Length == totalSrcRows ? i : (long)i * totalSrcRows / raw.Length;
                        srcProv[i] = allProv[srcIdx];
                    }
                }

                var selected = new List<(Sample Sample, ProvenanceRecord Prov)>(Math.Min(raw.Length, targetCap));
                for (int ri = 0; ri < raw.Length; ri++)
                {
                    Sample s = raw[ri];
                    ProvenanceRecord pRec = srcProv is not null ? srcProv[ri] : default;
                    if (familyManifest is not null && srcProv is not null)
                    {
                        FamilyRole role = familyManifest.RoleOf(pRec.FamilyKey);
                        bool allowed = split switch
                        {
                            Split.Train => role == FamilyRole.TrainCore,
                            Split.Validation => role == FamilyRole.ValEarlyStop,
                            Split.Test => role == FamilyRole.TestSealed,
                            _ => false,
                        };
                        if (!allowed)
                        {
                            excludedLeakage++;
                            continue;
                        }
                    }

                    BoardKey bk = BoardKey.Of(s.Own, s.Opponent);
                    if (split != Split.Test &&
                        ((testCanonical is not null && testCanonical.Contains(bk)) ||
                         (mpcCanonical is not null && mpcCanonical.Contains(bk)) ||
                         extraExcludedBoards.Contains(bk)))
                    {
                        excludedLeakage++;
                        continue;
                    }

                    if (seen is not null && !seen.Add(bk))
                    {
                        continue;
                    }

                    selected.Add((s, pRec));
                    if (selected.Count >= targetCap)
                    {
                        break;
                    }
                }

                if (selected.Count == 0)
                {
                    continue;
                }

                LabeledSample[]? oldSamples = writeOld ? new LabeledSample[selected.Count] : null;
                var newSamples = new LabeledSample[selected.Count];
                ProvenanceRecord[]? newProv = writeProv ? new ProvenanceRecord[selected.Count] : null;
                int forcedInSplit = 0;
                int timeoutsInSplit = 0;

                Parallel.For(0, selected.Count, new ParallelOptions { MaxDegreeOfParallelism = workers },
                    () => new SearchEngine(hashBits, searchOpts),
                    (i, _, engine) =>
                    {
                        (Sample s, ProvenanceRecord srcP) = selected[i];
                        if (oldSamples is not null)
                        {
                            oldSamples[i] = LabeledSample.FromGameEnd(s, LabeledSource.RelabeledEgaroucid);
                        }

                        using CancellationTokenSource? cts = exactTimeoutSec > 0
                            ? new CancellationTokenSource(TimeSpan.FromSeconds(exactTimeoutSec))
                            : null;
                        LabeledData.EvalLabelResult res = LabeledData.EvaluatePositionStrict(
                            engine, s.Own, s.Opponent, midDepth, lowDepth, exactEmpties,
                            allowForcedShortcut: false, cancellationToken: cts?.Token ?? default);
                        if (res.HadForcedPass)
                        {
                            Interlocked.Increment(ref forcedInSplit);
                        }

                        if (res.TimedOut)
                        {
                            Interlocked.Increment(ref timeoutsInSplit);
                        }

                        LabeledSource srcTag = res.HadForcedPass ? LabeledSource.ForcedPass : LabeledSource.RelabeledEgaroucid;
                        newSamples[i] = new LabeledSample(
                            s.Own,
                            s.Opponent,
                            res.ScoreCenti,
                            res.Kind,
                            res.AchievedDepth,
                            srcTag,
                            (byte)((res.HadForcedPass ? 1 : 0) | (res.TimedOut ? 2 : 0)),
                            res.UncertaintyCenti);

                        if (newProv is not null)
                        {
                            newProv[i] = srcP with
                            {
                                TeacherConfigHash = teacherHash,
                                UncertaintyCenti = res.UncertaintyCenti,
                                RequestedDepth = res.RequestedDepth,
                                AchievedDepth = res.AchievedDepth,
                                Kind = (byte)res.Kind,
                                Source = (byte)srcTag,
                                Stage = (byte)d,
                                SplitId = (byte)split,
                                PassFlags = (byte)(srcP.PassFlags | (res.HadForcedPass ? 1 : 0)),
                            };
                        }

                        return engine;
                    },
                    _ => { });

                if (oldSamples is not null)
                {
                    LabeledData.WriteSamples(oldPath, oldSamples);
                }

                LabeledData.WriteSamples(newPath, newSamples);
                if (newProv is not null)
                {
                    ProvenanceRecord.WriteAll(newProvPath, newProv);
                }

                totalRelabeled += selected.Count;
                totalForcedPasses += forcedInSplit;
                totalTimeouts += timeoutsInSplit;

                Console.WriteLine($"  d{d:00} {split,-10}: {selected.Count,7:N0} pos (forced {forcedInSplit,4:N0}, to {timeoutsInSplit,3:N0}), " +
                    $"cumul {totalRelabeled:N0}, {clock.Elapsed:h\\:mm\\:ss}");
            }
        }

        Console.WriteLine($"relabel-a1 done: {totalRelabeled:N0} positions ({totalForcedPasses:N0} forced pass, {totalTimeouts:N0} timeouts, {excludedLeakage:N0} excluded) in {clock.Elapsed:h\\:mm\\:ss}.");
        return 0;
    }

    public static int SelfPlay(Options options)
    {
        options.Allow("data", "out", "games", "min-discs", "max-discs", "roots-per-discs", "val-per-discs",
            "sibs-per-discs", "val-sibs-per-discs", "play-depth", "mid-depth", "low-depth", "sib-depth",
            "exact-empties", "sib-exact-empties", "workers", "hash-bits", "seed", "overwrite",
            "shard", "roots-per-game", "sibs-per-game", "dedup-existing-max-discs", "random-rate", "top2-rate",
            "family-manifest", "eval", "book-seeds", "write-prov", "exclude-boards", "fixed-openings");
        string dataDir = options.Text("data") ?? Path.Combine(TrainerProgram.RepositoryFolder(), "Training data", "stello-bin-v6");
        string outDir = options.Text("out") ?? Path.Combine(TrainerProgram.RepositoryFolder(), "Training data", "stello-a1-v6");
        int games = options.Number("games", 250_000, 1, 5_000_000);
        int minDiscs = options.Number("min-discs", 6, TrainingData.MinDiscs, 58);
        int maxDiscs = options.Number("max-discs", 57, minDiscs, 58);
        int trainRootsCap = options.Number("roots-per-discs", 45_000, 0, 2_000_000);
        int valRootsCap = options.Number("val-per-discs", 3_000, 0, 200_000);
        int trainSibsCap = options.Number("sibs-per-discs", 3_500, 0, 200_000);
        int valSibsCap = options.Number("val-sibs-per-discs", 300, 0, 50_000);
        int playDepth = options.Number("play-depth", 6, 2, 16);
        int midDepth = options.Number("mid-depth", 14, 2, 24);
        int lowDepth = options.Number("low-depth", 12, 2, 24);
        int sibDepth = options.Number("sib-depth", 12, 2, 22);
        int exactEmpties = options.Number("exact-empties", 20, 0, 26);
        int sibExactEmpties = options.Number("sib-exact-empties", 18, 0, 24);
        int workers = options.Number("workers", Environment.ProcessorCount, 1, 256);
        int hashBits = options.Number("hash-bits", 20, 12, 26);
        int seed = options.Number("seed", 20261130, 1, int.MaxValue);
        bool overwrite = (options.Text("overwrite") ?? "off").Equals("on", StringComparison.OrdinalIgnoreCase);
        int shard = options.Number("shard", 0, 0, 99);
        int rootsPerGame = options.Number("roots-per-game", 6, 1, 40);
        int sibsPerGame = options.Number("sibs-per-game", 2, 0, 10);
        int dedupExistingMaxDiscs = options.Number("dedup-existing-max-discs", 16, 0, 64);
        double randomRate = double.Parse(options.Text("random-rate") ?? "0.15", CultureInfo.InvariantCulture);
        double top2Rate = double.Parse(options.Text("top2-rate") ?? "0.0", CultureInfo.InvariantCulture);
        string? familyManifestPath = options.Text("family-manifest");
        FamilyPartitionManifest? familyManifest = familyManifestPath is not null
            ? FamilyPartitionManifest.Load(familyManifestPath, requireComplete: true)
            : null;
        string? evalPath = options.Text("eval");
        EvalWeights? customWeights = evalPath is not null ? EvalWeights.Load(evalPath) : null;
        SearchOptions searchOpts = customWeights is not null
            ? SearchOptions.Default with { Pattern = customWeights }
            : SearchOptions.Default;
        string? bookSeedsArg = options.Text("book-seeds");
        bool useBookSeeds = bookSeedsArg is null
            ? (familyManifest is null && shard <= 1)
            : bookSeedsArg.Equals("on", StringComparison.OrdinalIgnoreCase);
        if (familyManifest is not null && useBookSeeds)
        {
            throw new ArgumentException("--book-seeds must be off when --family-manifest is active.");
        }

        bool writeProv = (options.Text("write-prov") ?? (familyManifest is not null ? "on" : "off"))
            .Equals("on", StringComparison.OrdinalIgnoreCase);
        string[] excludeBoardFiles = (options.Text("exclude-boards") ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        HashSet<BoardKey> extraExcludedBoards = Provenance.LoadExcludedBoardKeys(excludeBoardFiles);
        List<string>? fixedOpenings = null;
        if (options.Text("fixed-openings") is { } fixedOpenPath)
        {
            if (!File.Exists(fixedOpenPath))
            {
                throw new FileNotFoundException($"--fixed-openings file not found: {fixedOpenPath}", fixedOpenPath);
            }

            fixedOpenings = File.ReadLines(fixedOpenPath)
                .Select(l => l.Trim())
                .Where(l => l.Length > 0 && !l.StartsWith('#'))
                .Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0])
                .ToList();
            if (fixedOpenings.Count == 0)
            {
                throw new InvalidDataException($"--fixed-openings file {fixedOpenPath} contains no opening lines.");
            }
        }

        Directory.CreateDirectory(outDir);
        var clock = Stopwatch.StartNew();
        string evalSha = evalPath is not null ? Provenance.FileSha256(evalPath) : "embedded";
        ulong teacherHash = Provenance.ComputeConfigHash(
            $"selfplay|eval={evalSha}|play={playDepth}|mid={midDepth}|low={lowDepth}|sib={sibDepth}|exact={exactEmpties}|sibExact={sibExactEmpties}|rand={randomRate:R}|top2={top2Rate:R}|seed={seed}|shard={shard}");

        // Determine which disc counts still need writing when resuming (--overwrite off).
        var needRoots = new bool[TrainingData.MaxDiscs + 1];
        var needSibs = new bool[TrainingData.MaxDiscs + 1];
        bool anyNeeded = false;
        for (int d = minDiscs; d <= maxDiscs; d++)
        {
            string trRootP = LabeledData.LabShardPath(outDir, "self", Split.Train, d, shard);
            string vaRootP = LabeledData.LabShardPath(outDir, "self", Split.Validation, d, shard);
            bool haveRootTrain = trainRootsCap == 0 || (File.Exists(trRootP) && (!writeProv || File.Exists(ProvenanceRecord.SidecarPath(trRootP))));
            bool haveRootVal = valRootsCap == 0 || (File.Exists(vaRootP) && (!writeProv || File.Exists(ProvenanceRecord.SidecarPath(vaRootP))));
            needRoots[d] = overwrite || !haveRootTrain || !haveRootVal;

            int sibChildDiscs = d + 1;
            bool needSibThisD = sibsPerGame > 0 && d >= 8 && d <= 55 && sibChildDiscs <= TrainingData.MaxDiscs && (trainSibsCap > 0 || valSibsCap > 0);
            string trSibP = LabeledData.SibShardPath(outDir, "sib", Split.Train, sibChildDiscs, shard);
            string vaSibP = LabeledData.SibShardPath(outDir, "sib", Split.Validation, sibChildDiscs, shard);
            bool haveSibTrain = trainSibsCap == 0 || (File.Exists(trSibP) && (!writeProv || File.Exists(ProvenanceRecord.SidecarPath(trSibP))));
            bool haveSibVal = valSibsCap == 0 || (File.Exists(vaSibP) && (!writeProv || File.Exists(ProvenanceRecord.SidecarPath(vaSibP))));
            needSibs[d] = needSibThisD && (overwrite || !haveSibTrain || !haveSibVal);
            anyNeeded |= needRoots[d] || needSibs[d];
        }

        if (!anyNeeded)
        {
            Console.WriteLine($"selfplay-a1 (shard {shard}): all target files already exist (pass --overwrite on to regenerate).");
            return 0;
        }

        // Load all Stage 0 Split.Test + Split.Mpc exact D4-canonical boards per disc count for zero-leakage exclusion.
        Console.WriteLine($"selfplay-a1 (shard {shard}): loading Stage 0 Split.Test + Split.Mpc exclusion sets from {dataDir}...");
        var excludedBoards = new HashSet<BoardKey>[TrainingData.MaxDiscs + 1];
        Parallel.For(TrainingData.MinDiscs, TrainingData.MaxDiscs + 1, new ParallelOptions { MaxDegreeOfParallelism = workers }, d =>
        {
            HashSet<BoardKey> set = LoadCanonicalBoardSet(dataDir, Split.Test, d) ?? [];
            HashSet<BoardKey>? mpc = LoadCanonicalBoardSet(dataDir, Split.Mpc, d);
            if (mpc is not null)
            {
                set.UnionWith(mpc);
            }

            excludedBoards[d] = set;
        });

        List<(ulong Own, ulong Opp, Split? ForcedSplit, LabeledSource Source)> bookSeeds =
            useBookSeeds ? LoadOpeningSeeds(excludedBoards) : [];
        Console.WriteLine($"selfplay-a1 (shard {shard}, roots/g={rootsPerGame}, sibs/g={sibsPerGame}, rand={randomRate:0.00}, top2={top2Rate:0.00}, book-seeds={useBookSeeds}, write-prov={writeProv}, fixed-openings={fixedOpenings?.Count ?? 0}): loaded {bookSeeds.Count:N0} seeds; simulating {games:N0} games at depth {playDepth} ({workers} workers)...");

        // Phase A: collect stratified candidate roots and candidate sibling parent boards per (split, discCount).
        // Indexing: split 0 = Train, 1 = Validation.
        var rootCandidates = new List<RootCandidate>[2, TrainingData.MaxDiscs + 1];
        var sibCandidates = new List<SibCandidate>[2, TrainingData.MaxDiscs + 1];
        var rootSeen = new HashSet<BoardKey>[2, TrainingData.MaxDiscs + 1];
        var sibSeen = new HashSet<BoardKey>[2, TrainingData.MaxDiscs + 1];
        for (int s = 0; s < 2; s++)
        {
            for (int d = TrainingData.MinDiscs; d <= TrainingData.MaxDiscs; d++)
            {
                rootCandidates[s, d] = [];
                sibCandidates[s, d] = [];
                rootSeen[s, d] = [];
                sibSeen[s, d] = [];
            }
        }

        if (shard > 1 && dedupExistingMaxDiscs > 0)
        {
            int maxDedupD = Math.Min(maxDiscs, dedupExistingMaxDiscs);
            for (int d = minDiscs; d <= maxDedupD; d++)
            {
                foreach (Split split in (Split[])[Split.Train, Split.Validation])
                {
                    int si = split == Split.Train ? 0 : 1;
                    string currentSelf = Path.GetFullPath(LabeledData.LabShardPath(outDir, "self", split, d, shard));
                    foreach (string existingPath in LabeledData.FindLabPaths(outDir, "self", split, d))
                    {
                        if (string.Equals(Path.GetFullPath(existingPath), currentSelf, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        foreach (LabeledSample es in LabeledData.ReadSamples(existingPath))
                        {
                            BoardKey bk = BoardKey.Of(es.Own, es.Opponent);
                            rootSeen[si, d].Add(bk);
                            sibSeen[si, d].Add(bk);
                        }
                    }
                }
            }
        }

        // Optional legacy opening-book seed path (disabled when --family-manifest is used or --book-seeds off).
        foreach ((ulong own, ulong opp, Split? forcedSplit, LabeledSource src) in bookSeeds)
        {
            int d = BitOperations.PopCount(own | opp);
            if (d < minDiscs || d > maxDiscs)
            {
                continue;
            }

            BoardKey bk = BoardKey.Of(own, opp);
            Split split = forcedSplit ?? TrainingData.SplitOfV6(bk.FamilyHash);
            if (split is not (Split.Train or Split.Validation))
            {
                continue;
            }

            int si = split == Split.Train ? 0 : 1;
            int rootCap = si == 0 ? trainRootsCap : valRootsCap;
            int sibCap = si == 0 ? trainSibsCap : valSibsCap;
            if (excludedBoards[d].Contains(bk) || extraExcludedBoards.Contains(bk))
            {
                continue;
            }

            if (needRoots[d] && rootCandidates[si, d].Count < rootCap && rootSeen[si, d].Add(bk))
            {
                rootCandidates[si, d].Add(new RootCandidate(own, opp, src, 0, bk, (byte)(si == 0 ? FamilyRole.TrainCore : FamilyRole.ValEarlyStop), 0, 0, 0));
            }

            ulong legal = Bitboards.LegalMoves(own, opp);
            if (needSibs[d] && BitOperations.PopCount(legal) >= 2 && sibCandidates[si, d].Count < sibCap && sibSeen[si, d].Add(bk))
            {
                if (!AnyChildExcluded(own, opp, legal, excludedBoards[d + 1], extraExcludedBoards))
                {
                    sibCandidates[si, d].Add(new SibCandidate(own, opp, IsBook: true, 0, bk, (byte)(si == 0 ? FamilyRole.TrainCore : FamilyRole.ValEarlyStop), 0, 0, 0));
                }
            }
        }

        // Deterministic batched playout: each game g has its own keyed SplitMix64Rng, and admission/dedup runs in
        // strict ascending game index order so output is 100% invariant to --workers and process restarts!
        const int batchTarget = 2048;
        long gamesCompleted = 0;
        for (int batchStart = 0; batchStart < games; batchStart += batchTarget)
        {
            int batchLen = Math.Min(batchTarget, games - batchStart);
            var perGameRoots = new List<(int SplitIdx, int Discs, BoardKey Key, RootCandidate Candidate)>[batchLen];
            var perGameSibs = new List<(int SplitIdx, int Discs, BoardKey Key, SibCandidate Candidate)>[batchLen];

            Parallel.For(0, batchLen, new ParallelOptions { MaxDegreeOfParallelism = workers },
                () => new SearchEngine(16, searchOpts),
                (offset, _, engine) =>
                {
                    int g = batchStart + offset;
                    var rng = new SplitMix64Rng(TrainingData.Hash((ulong)seed, (ulong)shard, (ulong)g));
                    var lRoots = new List<(int SplitIdx, int Discs, BoardKey Key, RootCandidate Candidate)>(Math.Min(rootsPerGame + 4, 24));
                    var lSibs = new List<(int SplitIdx, int Discs, BoardKey Key, SibCandidate Candidate)>(Math.Max(1, sibsPerGame));
                    string? openingLine = fixedOpenings is not null ? fixedOpenings[g % fixedOpenings.Count] : null;
                    PlayOneSelfPlayGame(
                        engine, ref rng, g, shard, playDepth, minDiscs, maxDiscs, rootsPerGame, sibsPerGame,
                        lRoots, lSibs, excludedBoards, extraExcludedBoards, familyManifest, openingLine, randomRate, top2Rate);
                    perGameRoots[offset] = lRoots;
                    perGameSibs[offset] = lSibs;
                    return engine;
                },
                _ => { });

            for (int offset = 0; offset < batchLen; offset++)
            {
                foreach (var item in perGameRoots[offset])
                {
                    if (!needRoots[item.Discs])
                    {
                        continue;
                    }

                    int cap = item.SplitIdx == 0 ? trainRootsCap : valRootsCap;
                    if (rootCandidates[item.SplitIdx, item.Discs].Count < cap &&
                        rootSeen[item.SplitIdx, item.Discs].Add(item.Key))
                    {
                        rootCandidates[item.SplitIdx, item.Discs].Add(item.Candidate);
                    }
                }

                foreach (var item in perGameSibs[offset])
                {
                    if (!needSibs[item.Discs])
                    {
                        continue;
                    }

                    int cap = item.SplitIdx == 0 ? trainSibsCap : valSibsCap;
                    if (sibCandidates[item.SplitIdx, item.Discs].Count < cap &&
                        sibSeen[item.SplitIdx, item.Discs].Add(item.Key))
                    {
                        sibCandidates[item.SplitIdx, item.Discs].Add(item.Candidate);
                    }
                }
            }

            gamesCompleted += batchLen;
            if ((gamesCompleted % (batchTarget * 8) == 0) || gamesCompleted == games)
            {
                Console.WriteLine($"  playout: {gamesCompleted:N0}/{games:N0} games, {clock.Elapsed:h\\:mm\\:ss}");
            }
        }

        // Free dedup hashsets and test exclusion hashsets once candidates are locked in.
        rootSeen = new HashSet<BoardKey>[0, 0];
        sibSeen = new HashSet<BoardKey>[0, 0];
        excludedBoards = [];

        // Phase B: evaluate roots & sibling groups disc-by-disc and write cleanly with optional .prov sidecars.
        Console.WriteLine($"selfplay-a1 (shard {shard}): Phase A complete in {clock.Elapsed:h\\:mm\\:ss}; labeling candidates per disc count...");
        long totalSelfRoots = 0, totalSibGroups = 0, totalSibChildren = 0;

        for (int d = minDiscs; d <= maxDiscs; d++)
        {
            foreach (Split split in (Split[])[Split.Train, Split.Validation])
            {
                int si = split == Split.Train ? 0 : 1;
                List<RootCandidate> roots = rootCandidates[si, d];
                if (needRoots[d] && roots.Count > 0)
                {
                    var labeled = new LabeledSample[roots.Count];
                    ProvenanceRecord[]? rootProv = writeProv ? new ProvenanceRecord[roots.Count] : null;
                    Parallel.For(0, roots.Count, new ParallelOptions { MaxDegreeOfParallelism = workers },
                        () => new SearchEngine(hashBits, searchOpts),
                        (i, _, engine) =>
                        {
                            RootCandidate rc = roots[i];
                            LabeledData.EvalLabelResult res = LabeledData.EvaluatePositionStrict(
                                engine, rc.Own, rc.Opp, midDepth, lowDepth, exactEmpties, allowForcedShortcut: false);
                            LabeledSource src = res.HadForcedPass && rc.Source == LabeledSource.SelfPlayRoot
                                ? LabeledSource.ForcedPass
                                : rc.Source;
                            labeled[i] = new LabeledSample(
                                rc.Own, rc.Opp, res.ScoreCenti, res.Kind, res.AchievedDepth, src,
                                (byte)((res.HadForcedPass ? 1 : 0) | (res.TimedOut ? 2 : 0)), res.UncertaintyCenti);
                            if (rootProv is not null)
                            {
                                rootProv[i] = new ProvenanceRecord(
                                    GameId: rc.GameId,
                                    FamMinOwn: rc.FamKey.MinOwn,
                                    FamMinOpp: rc.FamKey.MinOpp,
                                    TeacherConfigHash: teacherHash,
                                    RootId: rc.RootId,
                                    SamplingProb: 1.0f,
                                    UncertaintyCenti: res.UncertaintyCenti,
                                    ChildSquare: ProvenanceRecord.RootChildSquare,
                                    ActualSide: rc.ActualSide,
                                    PassFlags: (byte)(rc.PassFlags | (res.HadForcedPass ? 1 : 0)),
                                    RequestedDepth: res.RequestedDepth,
                                    AchievedDepth: res.AchievedDepth,
                                    RoleId: rc.RoleId,
                                    Kind: (byte)res.Kind,
                                    Source: (byte)src,
                                    Stage: (byte)d,
                                    SplitId: (byte)split);
                            }

                            return engine;
                        },
                        _ => { });

                    string labPath = LabeledData.LabShardPath(outDir, "self", split, d, shard);
                    LabeledData.WriteSamples(labPath, labeled);
                    if (rootProv is not null)
                    {
                        ProvenanceRecord.WriteAll(ProvenanceRecord.SidecarPath(labPath), rootProv);
                    }

                    totalSelfRoots += labeled.Length;
                }

                List<SibCandidate> sibs = sibCandidates[si, d];
                int childDiscs = d + 1;
                if (needSibs[d] && sibs.Count > 0 && childDiscs <= TrainingData.MaxDiscs)
                {
                    var groups = new SiblingGroup?[sibs.Count];
                    var groupProvs = writeProv ? new ProvenanceRecord[]?[sibs.Count] : null;
                    Parallel.For(0, sibs.Count, new ParallelOptions { MaxDegreeOfParallelism = workers },
                        () => new SearchEngine(hashBits, searchOpts),
                        (i, _, engine) =>
                        {
                            SibCandidate scnd = sibs[i];
                            ulong legal = Bitboards.LegalMoves(scnd.Own, scnd.Opp);
                            int moveCount = BitOperations.PopCount(legal);
                            if (moveCount < 2)
                            {
                                return engine;
                            }

                            var children = new LabeledSample[moveCount];
                            ProvenanceRecord[]? childProv = writeProv ? new ProvenanceRecord[moveCount] : null;
                            int idx = 0;
                            ulong m = legal;
                            byte childSide = (byte)(scnd.ActualSide ^ 1);
                            while (m != 0)
                            {
                                int sq = BitOperations.TrailingZeroCount(m);
                                m &= m - 1;
                                ulong flips = Bitboards.Flips(scnd.Own, scnd.Opp, sq);
                                ulong childOwn = scnd.Opp ^ flips;
                                ulong childOpp = scnd.Own ^ flips ^ (1UL << sq);
                                LabeledData.EvalLabelResult res = LabeledData.EvaluatePositionStrict(
                                    engine, childOwn, childOpp, sibDepth, Math.Min(lowDepth, sibDepth), sibExactEmpties, allowForcedShortcut: false);
                                LabeledSource src = scnd.IsBook ? LabeledSource.OpeningBook : LabeledSource.SelfPlaySibling;
                                children[idx] = new LabeledSample(
                                    childOwn,
                                    childOpp,
                                    res.ScoreCenti,
                                    res.Kind,
                                    res.AchievedDepth,
                                    src,
                                    (byte)((res.HadForcedPass ? 1 : 0) | (res.TimedOut ? 2 : 0)),
                                    res.UncertaintyCenti);
                                if (childProv is not null)
                                {
                                    childProv[idx] = new ProvenanceRecord(
                                        GameId: scnd.GameId,
                                        FamMinOwn: scnd.FamKey.MinOwn,
                                        FamMinOpp: scnd.FamKey.MinOpp,
                                        TeacherConfigHash: teacherHash,
                                        RootId: scnd.RootId,
                                        SamplingProb: 1.0f,
                                        UncertaintyCenti: res.UncertaintyCenti,
                                        ChildSquare: (byte)sq,
                                        ActualSide: childSide,
                                        PassFlags: (byte)(scnd.PassFlags | (res.HadForcedPass ? 1 : 0)),
                                        RequestedDepth: res.RequestedDepth,
                                        AchievedDepth: res.AchievedDepth,
                                        RoleId: scnd.RoleId,
                                        Kind: (byte)res.Kind,
                                        Source: (byte)src,
                                        Stage: (byte)childDiscs,
                                        SplitId: (byte)split);
                                }

                                idx++;
                            }

                            groups[i] = new SiblingGroup((byte)childDiscs, scnd.IsBook ? (ushort)1 : (ushort)0, children);
                            if (groupProvs is not null)
                            {
                                groupProvs[i] = childProv;
                            }

                            return engine;
                        },
                        _ => { });

                    var validGroups = new List<SiblingGroup>(sibs.Count);
                    var flatProv = writeProv ? new List<ProvenanceRecord>() : null;
                    for (int i = 0; i < groups.Length; i++)
                    {
                        if (groups[i] is { } g)
                        {
                            validGroups.Add(g);
                            if (flatProv is not null && groupProvs![i] is { } cp)
                            {
                                flatProv.AddRange(cp);
                            }
                        }
                    }

                    string sibPath = LabeledData.SibShardPath(outDir, "sib", split, childDiscs, shard);
                    SiblingGroup.WriteAll(sibPath, validGroups);
                    if (flatProv is not null)
                    {
                        ProvenanceRecord.WriteAll(ProvenanceRecord.SidecarPath(sibPath), System.Runtime.InteropServices.CollectionsMarshal.AsSpan(flatProv));
                    }

                    totalSibGroups += validGroups.Count;
                    totalSibChildren += validGroups.Sum(g => g.Children.Length);
                }

                // Clear this disc slice immediately to release memory as we progress.
                rootCandidates[si, d].Clear();
                sibCandidates[si, d].Clear();
            }

            Console.WriteLine($"  d{d:00} flushed: cumul {totalSelfRoots:N0} self roots, {totalSibGroups:N0} sibling groups ({totalSibChildren:N0} children), {clock.Elapsed:h\\:mm\\:ss}");
        }

        Console.WriteLine($"selfplay-a1 (shard {shard}) done in {clock.Elapsed:h\\:mm\\:ss}.");
        return 0;
    }

    public static int RegretSet(Options options)
    {
        options.Allow("data", "out", "min-discs", "max-discs", "per-discs", "mid-depth", "exact-empties", "workers", "hash-bits");
        string dataDir = options.Text("data") ?? Path.Combine(TrainerProgram.RepositoryFolder(), "Training data", "stello-bin-v6");
        string outPath = options.Text("out") ?? Path.Combine(TrainerProgram.RepositoryFolder(), "Training data", "stello-a1-v6", "test-regret-v6.sib");
        int minDiscs = options.Number("min-discs", 12, TrainingData.MinDiscs, 58);
        int maxDiscs = options.Number("max-discs", 54, minDiscs, 58);
        int perDiscs = options.Number("per-discs", 35, 1, 5_000);
        int midDepth = options.Number("mid-depth", 16, 2, 24);
        int exactEmpties = options.Number("exact-empties", 22, 0, 26);
        int workers = options.Number("workers", Environment.ProcessorCount, 1, 256);
        int hashBits = options.Number("hash-bits", 20, 12, 26);

        var roots = new List<Sample>();
        for (int d = minDiscs; d <= maxDiscs; d++)
        {
            Sample[] raw = TrainingData.Load(dataDir, Split.Test, d, perDiscs * 6L);
            var seen = new HashSet<ulong>();
            int added = 0;
            foreach (Sample s in raw)
            {
                if (BitOperations.PopCount(Bitboards.LegalMoves(s.Own, s.Opponent)) < 2)
                {
                    continue;
                }

                if (!seen.Add(TrainingData.CanonicalBoardHash(s.Own, s.Opponent)))
                {
                    continue;
                }

                roots.Add(s);
                if (++added >= perDiscs)
                {
                    break;
                }
            }
        }

        Console.WriteLine($"regret-set-v6: evaluating all legal children of {roots.Count:N0} Stage-0 Split.Test roots (d{minDiscs}..d{maxDiscs}) at depth {midDepth} / exact <= {exactEmpties}e ({workers} workers)...");
        var clock = Stopwatch.StartNew();
        var groups = new SiblingGroup?[roots.Count];
        Parallel.For(0, roots.Count, new ParallelOptions { MaxDegreeOfParallelism = workers },
            () => new SearchEngine(hashBits, SearchOptions.Default),
            (i, _, engine) =>
            {
                Sample r = roots[i];
                ulong legal = Bitboards.LegalMoves(r.Own, r.Opponent);
                int count = BitOperations.PopCount(legal);
                var children = new LabeledSample[count];
                int idx = 0;
                ulong m = legal;
                while (m != 0)
                {
                    int sq = BitOperations.TrailingZeroCount(m);
                    m &= m - 1;
                    ulong flips = Bitboards.Flips(r.Own, r.Opponent, sq);
                    ulong childOwn = r.Opponent ^ flips;
                    ulong childOpp = r.Own ^ flips ^ (1UL << sq);
                    (short sc, LabeledKind kind, byte depthUsed, ushort unc, bool forcedPass) =
                        LabeledData.EvaluatePosition(engine, childOwn, childOpp, midDepth, midDepth, exactEmpties);
                    children[idx++] = new LabeledSample(
                        childOwn,
                        childOpp,
                        sc,
                        kind,
                        depthUsed,
                        LabeledSource.SelfPlaySibling,
                        forcedPass ? (byte)1 : (byte)0,
                        unc);
                }

                groups[i] = new SiblingGroup((byte)(r.Discs + 1), 0, children);
                return engine;
            },
            _ => { });

        List<SiblingGroup> finalGroups = groups.Where(g => g is not null).Cast<SiblingGroup>().ToList();
        SiblingGroup.WriteAll(outPath, finalGroups);
        Console.WriteLine($"regret-set-v6 done: wrote {finalGroups.Count:N0} roots ({finalGroups.Sum(g => g.Children.Length):N0} children) to {outPath} in {clock.Elapsed:h\\:mm\\:ss}.");
        return 0;
    }

    public static int CrossCheck(Options options)
    {
        options.Allow("data", "a1-dir", "count", "sib-roots", "mid-depth", "exact-empties", "workers", "out",
            "audit-stored", "seed", "tie-band", "split", "prefix");
        string dataDir = options.Text("data") ?? Path.Combine(TrainerProgram.RepositoryFolder(), "Training data", "stello-bin-v6");
        string a1Dir = options.Text("a1-dir") ?? Path.Combine(TrainerProgram.RepositoryFolder(), "Training data", "stello-a1-v6");
        int count = options.Number("count", 2_000, 20, 20_000);
        int sibRootsCount = options.Number("sib-roots", 300, 0, 5_000);
        int midDepth = options.Number("mid-depth", 14, 4, 22);
        int exactEmpties = options.Number("exact-empties", 20, 0, 24);
        int workers = options.Number("workers", Math.Min(8, Environment.ProcessorCount), 1, 64);
        bool auditStored = (options.Text("audit-stored") ?? "off").Equals("on", StringComparison.OrdinalIgnoreCase);
        int seed = options.Number("seed", 20261219, 1, int.MaxValue);
        double tieBand = double.Parse(options.Text("tie-band") ?? "1.0", CultureInfo.InvariantCulture);
        Split targetSplit = (options.Text("split") ?? "validation").ToLowerInvariant() switch
        {
            "train" => Split.Train,
            "validation" => Split.Validation,
            _ => throw new ArgumentException("--split must be train or validation."),
        };
        string[] prefixes = (options.Text("prefix") ?? "new,self").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string? outPath = options.Text("out");

        if (!Directory.Exists(a1Dir))
        {
            throw new DirectoryNotFoundException($"crosscheck-a1 directory not found: {a1Dir}");
        }

        string? edaxExe = FindEdaxAvx();
        string? edaxEval = FindEdaxEval();
        string? egaroucidRunner = FindEgaroucidRunner();
        string? egaroucidRes = FindEgaroucidResources();
        if (edaxExe is null || edaxEval is null)
        {
            throw new InvalidOperationException("crosscheck-a1 could not find Edax AVX executable / eval.dat.");
        }

        if (egaroucidRunner is null || egaroucidRes is null)
        {
            throw new InvalidOperationException("crosscheck-a1 could not find egaroucid8-runner / Egaroucid 8.0.0 resources.");
        }

        // Gather deterministic stratified positions strictly from the requested directory (no silent fallback to Stage 0 or Test!).
        var samples = new List<LabeledSample>(count);
        int[] targetDiscs = Enumerable.Range(12, 47).ToArray(); // d12..d58
        var rng = new SplitMix64Rng(TrainingData.Hash((ulong)seed, 0xA0D17UL));
        var poolByDisc = new List<LabeledSample>[65];
        for (int d = 0; d < 65; d++)
        {
            poolByDisc[d] = [];
        }

        bool foundBinOnly = false;
        foreach (int d in targetDiscs)
        {
            foreach (string pref in prefixes)
            {
                foreach (string p in LabeledData.FindLabPaths(a1Dir, pref, targetSplit, d))
                {
                    poolByDisc[d].AddRange(LabeledData.ReadSamples(p, 5_000));
                }
            }
        }

        if (poolByDisc.Sum(l => l.Count) == 0 && auditStored)
        {
            // Support auditing raw .bin files directly (e.g. sp05-bin-v7).
            foreach (int d in targetDiscs)
            {
                string binPath = Path.Combine(a1Dir, TrainingData.FileName(targetSplit, d));
                if (File.Exists(binPath))
                {
                    foundBinOnly = true;
                    foreach (Sample s in TrainingData.Load(a1Dir, targetSplit, d, 2_000))
                    {
                        poolByDisc[d].Add(LabeledSample.FromGameEnd(s));
                    }
                }
            }
        }

        int nonEmptyDiscs = targetDiscs.Count(d => poolByDisc[d].Count > 0);
        if (nonEmptyDiscs == 0)
        {
            throw new InvalidDataException($"crosscheck-a1 found 0 stored samples in {a1Dir} (split={targetSplit}, prefixes={string.Join(',', prefixes)}). No silent fallback allowed.");
        }

        int perD = Math.Max(1, (count + nonEmptyDiscs - 1) / nonEmptyDiscs);
        foreach (int d in targetDiscs)
        {
            List<LabeledSample> pool = poolByDisc[d];
            if (pool.Count == 0)
            {
                continue;
            }

            // Deterministic Fisher-Yates prefix sample of size min(perD, pool.Count).
            int take = Math.Min(perD, pool.Count);
            for (int i = 0; i < take; i++)
            {
                int j = i + rng.Next(pool.Count - i);
                (pool[i], pool[j]) = (pool[j], pool[i]);
                samples.Add(pool[i]);
            }
        }

        if (samples.Count > count)
        {
            samples = samples.Take(count).ToList();
        }

        // Validate basic legality invariants on all sampled stored boards.
        int illegalBoards = 0;
        int outOfRangeScores = 0;
        foreach (LabeledSample s in samples)
        {
            if ((s.Own & s.Opponent) != 0 || s.Discs < 4 || s.Discs > 64)
            {
                illegalBoards++;
            }

            if (s.ScoreCenti < -6400 || s.ScoreCenti > 6400)
            {
                outOfRangeScores++;
            }
        }

        Console.WriteLine($"crosscheck-a1 (audit-stored={auditStored}, binOnly={foundBinOnly}, split={targetSplit}): comparing {samples.Count:N0} positions + {sibRootsCount:N0} sibling roots (tieBand={tieBand:0.0}) across Stored/Stello, Egaroucid 8.0.0, and Edax AVX...");
        var clock = Stopwatch.StartNew();

        double[] storedDiscs = samples.Select(s => s.ScoreDiscs).ToArray();
        double[] stelloDiscs = new double[samples.Count];
        double[] edaxDiscs = new double[samples.Count];
        double[] egDiscs = new double[samples.Count];
        bool[] isExactBucket = new bool[samples.Count];

        if (auditStored)
        {
            for (int i = 0; i < samples.Count; i++)
            {
                stelloDiscs[i] = storedDiscs[i];
                isExactBucket[i] = samples[i].Kind == LabeledKind.ExactEndgame;
            }
        }
        else
        {
            Parallel.For(0, samples.Count, new ParallelOptions { MaxDegreeOfParallelism = workers },
                () => new SearchEngine(20, SearchOptions.Default),
                (i, _, engine) =>
                {
                    LabeledSample s = samples[i];
                    LabeledData.EvalLabelResult res = LabeledData.EvaluatePositionStrict(engine, s.Own, s.Opponent, midDepth, midDepth, exactEmpties, allowForcedShortcut: false);
                    stelloDiscs[i] = res.ScoreCenti / 100.0;
                    isExactBucket[i] = res.Kind == LabeledKind.ExactEndgame;
                    return engine;
                },
                _ => { });
            Console.WriteLine($"  crosscheck Stello finished ({clock.Elapsed:h\\:mm\\:ss}).");
        }

        Parallel.For(0, samples.Count, new ParallelOptions { MaxDegreeOfParallelism = workers },
            () => new EgaroucidDriver(egaroucidRunner, egaroucidRes, 20),
            (i, _, driver) =>
            {
                LabeledSample s = samples[i];
                int dEval = auditStored && s.Kind == LabeledKind.DeepHeuristic && s.Depth > 0 ? s.Depth : midDepth;
                int exLim = auditStored && s.Kind == LabeledKind.ExactEndgame ? 64 - s.Discs : exactEmpties;
                egDiscs[i] = driver.EvaluateScore(s.Own, s.Opponent, dEval, exLim);
                return driver;
            },
            driver => driver.Dispose());
        Console.WriteLine($"  crosscheck Egaroucid 8.0.0 finished ({clock.Elapsed:h\\:mm\\:ss}).");

        Parallel.For(0, samples.Count, new ParallelOptions { MaxDegreeOfParallelism = workers },
            () => new EdaxDriver(edaxExe, edaxEval, 20),
            (i, _, driver) =>
            {
                LabeledSample s = samples[i];
                int dEval = auditStored && s.Kind == LabeledKind.DeepHeuristic && s.Depth > 0 ? s.Depth : midDepth;
                int exLim = auditStored && s.Kind == LabeledKind.ExactEndgame ? 64 - s.Discs : exactEmpties;
                edaxDiscs[i] = driver.EvaluateScore(s.Own, s.Opponent, dEval, exLim);
                return driver;
            },
            driver => driver.Dispose());
        Console.WriteLine($"  crosscheck Edax AVX finished ({clock.Elapsed:h\\:mm\\:ss}).");

        var md = new StringBuilder();
        string lhsLabel = auditStored ? "Stored" : "Stello";
        md.AppendLine($"### Independent Teacher Cross-Check ({lhsLabel}, `{samples.Count:N0}` positions, dir=`{Path.GetFileName(a1Dir)}`, split=`{targetSplit}`)");
        md.AppendLine();
        md.AppendLine($"Integrity: illegalBoards=`{illegalBoards}`, outOfRangeScores=`{outOfRangeScores}`, exactRows=`{isExactBucket.Count(x => x):N0}`, heuristicOrGameEndRows=`{isExactBucket.Count(x => !x):N0}`.");
        md.AppendLine();
        md.AppendLine("| Comparison | Scope | N | MAE (discs) | Signed Bias (A - B) | Exact Discrepancies | Close (|y|<=12) MAE | Blowout (>12) MAE |");
        md.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|");

        AppendCrossStats(md, $"{lhsLabel} vs Edax AVX", samples.Count, stelloDiscs, edaxDiscs, isExactBucket);
        AppendCrossStats(md, $"{lhsLabel} vs Egaroucid 8.0.0", samples.Count, stelloDiscs, egDiscs, isExactBucket);
        AppendCrossStats(md, "Edax AVX vs Egaroucid 8.0.0", samples.Count, edaxDiscs, egDiscs, isExactBucket);

        // Sibling pairwise rank agreement strictly on requested split siblings (NEVER fall back to test-regret-v6.sib!).
        if (sibRootsCount > 0)
        {
            var sibGroups = new List<SiblingGroup>();
            foreach (int d in targetDiscs)
            {
                sibGroups.AddRange(LabeledData.ReadAllSibShards(a1Dir, "sib", targetSplit, d, 50));
            }

            if (sibGroups.Count == 0)
            {
                md.AppendLine();
                md.AppendLine($"Sibling audit: 0 `.sib` groups found in `{a1Dir}` for split `{targetSplit}` (no fallback to Test siblings).");
            }
            else
            {
                int takeG = Math.Min(sibRootsCount, sibGroups.Count);
                for (int i = 0; i < takeG; i++)
                {
                    int j = i + rng.Next(sibGroups.Count - i);
                    (sibGroups[i], sibGroups[j]) = (sibGroups[j], sibGroups[i]);
                }

                var sampledGroups = sibGroups.Take(takeG).ToList();
                MeasureTeacherRankAgreement(md, sampledGroups, midDepth, exactEmpties, workers, edaxExe, edaxEval, egaroucidRunner, egaroucidRes, auditStored, tieBand);
            }
        }

        string report = md.ToString();
        Console.WriteLine(report);
        if (outPath is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
            File.WriteAllText(outPath, report);
            Console.WriteLine($"Saved cross-check report to {outPath} in {clock.Elapsed:h\\:mm\\:ss}.");
        }

        return 0;
    }

    public static int VerifySplitCommand(Options options)
    {
        options.Allow("data", "a1-dir", "check-mpc", "strict", "family-manifest", "require-nonempty", "require-both-holdouts", "check-bin");
        string dataDir = options.Text("data") ?? Path.Combine(TrainerProgram.RepositoryFolder(), "Training data", "stello-bin-v6");
        string a1Dir = options.Text("a1-dir") ?? Path.Combine(TrainerProgram.RepositoryFolder(), "Training data", "stello-a1-v6");
        bool checkMpc = !(options.Text("check-mpc") ?? "on").Equals("off", StringComparison.OrdinalIgnoreCase);
        bool strict = !(options.Text("strict") ?? "on").Equals("off", StringComparison.OrdinalIgnoreCase);
        bool requireNonEmpty = !(options.Text("require-nonempty") ?? "on").Equals("off", StringComparison.OrdinalIgnoreCase);
        bool requireBothHoldouts = !(options.Text("require-both-holdouts") ?? (checkMpc ? "on" : "off")).Equals("off", StringComparison.OrdinalIgnoreCase);
        bool checkBin = (options.Text("check-bin") ?? (string.Equals(Path.GetFullPath(dataDir), Path.GetFullPath(a1Dir), StringComparison.OrdinalIgnoreCase) ? "on" : "off"))
            .Equals("on", StringComparison.OrdinalIgnoreCase);
        FamilyPartitionManifest? familyManifest = options.Text("family-manifest") is { } fmPath
            ? FamilyPartitionManifest.Load(fmPath, requireComplete: true)
            : null;
        VerifySplitDisjointness(dataDir, a1Dir, md: null, checkMpc: checkMpc, throwOnOverlap: strict,
            requireNonEmpty: requireNonEmpty, requireBothHoldouts: requireBothHoldouts,
            familyManifest: familyManifest, checkBinFiles: checkBin);
        return 0;
    }

    public static void VerifySplitDisjointness(
        string stage0Dir,
        string a1Dir,
        StringBuilder? md = null,
        bool checkMpc = true,
        bool throwOnOverlap = true,
        bool requireNonEmpty = true,
        bool requireBothHoldouts = false,
        FamilyPartitionManifest? familyManifest = null,
        bool checkBinFiles = false)
    {
        if (!Directory.Exists(stage0Dir))
        {
            throw new DirectoryNotFoundException($"Stage 0 holdout directory does not exist: {stage0Dir}");
        }

        if (!Directory.Exists(a1Dir))
        {
            throw new DirectoryNotFoundException($"Corpus directory to verify does not exist: {a1Dir}");
        }

        long testOverlapTotal = 0;
        long mpcOverlapTotal = 0;
        long familyViolationTotal = 0;
        long sibGroupViolationTotal = 0;
        long totalChecked = 0;
        long totalInventoried = 0;
        long accountedPrePly8 = 0;
        long totalTestBoards = 0;
        long totalMpcBoards = 0;

        for (int d = TrainingData.MinDiscs; d <= TrainingData.MaxDiscs; d++)
        {
            HashSet<BoardKey>? testSet = LoadCanonicalBoardSet(stage0Dir, Split.Test, d);
            HashSet<BoardKey>? mpcSet = checkMpc ? LoadCanonicalBoardSet(stage0Dir, Split.Mpc, d) : null;
            bool hasTest = testSet is { Count: > 0 };
            bool hasMpc = mpcSet is { Count: > 0 };
            if (hasTest) totalTestBoards += testSet!.Count;
            if (hasMpc) totalMpcBoards += mpcSet!.Count;

            long discRows = 0;
            void CheckSample(ulong own, ulong opp, Split sp, ProvenanceRecord? prov, ref bool groupBad)
            {
                discRows++;
                totalInventoried++;
                if (d < 12 && !hasTest && !hasMpc)
                {
                    accountedPrePly8++;
                    return;
                }

                if (!hasTest || (checkMpc && requireBothHoldouts && !hasMpc))
                {
                    throw new InvalidDataException($"Missing required holdout slice at d{d:00} in {stage0Dir} (hasTest={hasTest}, hasMpc={hasMpc}) while {a1Dir} has rows.");
                }

                totalChecked++;
                BoardKey bk = BoardKey.Of(own, opp);
                if (hasTest && testSet!.Contains(bk))
                {
                    testOverlapTotal++;
                    groupBad = true;
                }

                if (hasMpc && mpcSet!.Contains(bk))
                {
                    mpcOverlapTotal++;
                    groupBad = true;
                }

                if (familyManifest is not null && prov is { } pr)
                {
                    FamilyRole actualRole = familyManifest.RoleOf(pr.FamilyKey);
                    bool ok = sp == Split.Train ? actualRole == FamilyRole.TrainCore
                            : sp == Split.Validation ? actualRole == FamilyRole.ValEarlyStop
                            : false;
                    if (!ok)
                    {
                        familyViolationTotal++;
                        groupBad = true;
                    }
                }
            }

            foreach (Split sp in (Split[])[Split.Train, Split.Validation])
            {
                if (checkBinFiles)
                {
                    string binPath = Path.Combine(a1Dir, TrainingData.FileName(sp, d));
                    if (File.Exists(binPath))
                    {
                        Sample[] arr = TrainingData.Load(a1Dir, sp, d);
                        ProvenanceRecord[]? provs = null;
                        string provPath = ProvenanceRecord.SidecarPath(binPath);
                        if (familyManifest is not null)
                        {
                            provs = ProvenanceRecord.ReadAll(provPath);
                            if (provs.Length != arr.Length)
                            {
                                throw new InvalidDataException($"Sidecar count mismatch for {binPath}: data={arr.Length}, prov={provs.Length}.");
                            }
                        }

                        for (int i = 0; i < arr.Length; i++)
                        {
                            bool dummy = false;
                            CheckSample(arr[i].Own, arr[i].Opponent, sp, provs is null ? null : provs[i], ref dummy);
                        }
                    }
                }

                foreach (string prefix in (string[])["old", "new", "self"])
                {
                    foreach (string p in LabeledData.FindLabPaths(a1Dir, prefix, sp, d))
                    {
                        LabeledSample[] arr = LabeledData.ReadSamples(p);
                        ProvenanceRecord[]? provs = null;
                        string provPath = ProvenanceRecord.SidecarPath(p);
                        if (familyManifest is not null && (prefix != "old" || File.Exists(provPath)))
                        {
                            provs = ProvenanceRecord.ReadAll(provPath);
                            if (provs.Length != arr.Length)
                            {
                                throw new InvalidDataException($"Sidecar count mismatch for {p}: data={arr.Length}, prov={provs.Length}.");
                            }
                        }

                        for (int i = 0; i < arr.Length; i++)
                        {
                            bool dummy = false;
                            CheckSample(arr[i].Own, arr[i].Opponent, sp, provs is null ? null : provs[i], ref dummy);
                        }
                    }
                }

                foreach (string sibP in LabeledData.FindSibPaths(a1Dir, "sib", sp, d))
                {
                    List<SiblingGroup> groups = SiblingGroup.ReadAll(sibP);
                    int totalSibChildren = groups.Sum(g => g.Children.Length);
                    ProvenanceRecord[]? provs = null;
                    if (familyManifest is not null)
                    {
                        provs = ProvenanceRecord.ReadAll(ProvenanceRecord.SidecarPath(sibP));
                        if (provs.Length != totalSibChildren)
                        {
                            throw new InvalidDataException($"Sidecar count mismatch for {sibP}: children={totalSibChildren}, prov={provs.Length}.");
                        }
                    }

                    int pOff = 0;
                    foreach (SiblingGroup g in groups)
                    {
                        bool groupBad = false;
                        BoardKey? groupFam = null;
                        foreach (LabeledSample c in g.Children)
                        {
                            ProvenanceRecord? pr = provs is null ? null : provs[pOff++];
                            if (pr is { } pVal)
                            {
                                if (groupFam is null) groupFam = pVal.FamilyKey;
                                else if (groupFam.Value != pVal.FamilyKey)
                                {
                                    familyViolationTotal++;
                                    groupBad = true;
                                }
                            }

                            CheckSample(c.Own, c.Opponent, sp, pr, ref groupBad);
                        }

                        if (groupBad)
                        {
                            sibGroupViolationTotal++;
                        }
                    }
                }
            }
        }

        if (requireNonEmpty && totalChecked == 0)
        {
            throw new InvalidDataException($"Split disjointness check failed: 0 samples checked in {a1Dir} (inventoried={totalInventoried}, prePly8={accountedPrePly8}).");
        }

        if (requireNonEmpty && totalTestBoards == 0)
        {
            throw new InvalidDataException($"Split disjointness check failed: Stage 0 Split.Test is empty in {stage0Dir}.");
        }

        if (checkMpc && requireBothHoldouts && totalMpcBoards == 0)
        {
            throw new InvalidDataException($"Split disjointness check failed: Stage 0 Split.Mpc is empty in {stage0Dir}.");
        }

        if (totalInventoried != totalChecked + accountedPrePly8)
        {
            throw new InvalidDataException($"Unaccounted sample count: inventoried={totalInventoried}, checked={totalChecked}, prePly8={accountedPrePly8}.");
        }

        string line = checkMpc
            ? $"Split disjointness check: {testOverlapTotal:N0} Split.Test, {mpcOverlapTotal:N0} Split.Mpc, {familyViolationTotal:N0} family-role violations ({sibGroupViolationTotal:N0} sibling groups) across {totalChecked:N0} checked (+ {accountedPrePly8:N0} pre-ply-8 = {totalInventoried:N0} inventoried)."
            : $"Split disjointness check: {testOverlapTotal:N0} Split.Test, {familyViolationTotal:N0} family-role violations across {totalChecked:N0} checked (+ {accountedPrePly8:N0} pre-ply-8 = {totalInventoried:N0} inventoried).";
        Console.WriteLine(line);
        md?.AppendLine(line);
        if (throwOnOverlap && (testOverlapTotal > 0 || (checkMpc && mpcOverlapTotal > 0) || familyViolationTotal > 0))
        {
            throw new InvalidOperationException(line);
        }
    }

    private sealed record RootCandidate(
        ulong Own,
        ulong Opp,
        LabeledSource Source,
        ulong GameId,
        BoardKey FamKey,
        byte RoleId,
        uint RootId,
        byte ActualSide,
        byte PassFlags);

    private sealed record SibCandidate(
        ulong Own,
        ulong Opp,
        bool IsBook,
        ulong GameId,
        BoardKey FamKey,
        byte RoleId,
        uint RootId,
        byte ActualSide,
        byte PassFlags);

    private static void PlayOneSelfPlayGame(
        SearchEngine engine,
        ref SplitMix64Rng rng,
        int gameIdx,
        int shard,
        int playDepth,
        int minDiscs,
        int maxDiscs,
        int rootsPerGame,
        int sibsPerGame,
        List<(int SplitIdx, int Discs, BoardKey Key, RootCandidate Candidate)> outRoots,
        List<(int SplitIdx, int Discs, BoardKey Key, SibCandidate Candidate)> outSibs,
        HashSet<BoardKey>[] excludedBoards,
        HashSet<BoardKey> extraExcludedBoards,
        FamilyPartitionManifest? familyManifest,
        string? fixedOpeningLine,
        double randomRate = 0.15,
        double top2Rate = 0.0)
    {
        Board board = Board.Initial;
        Player toMove = Player.Black;

        int randomPlies = fixedOpeningLine is not null ? 0 : (gameIdx % 7) * 2;
        var pathBoards = new List<(ulong Own, ulong Opp, int Discs, bool ForcedPass, byte ActualSide, byte PassFlags)>(62);
        BoardKey famKey = BoardKey.Of(board.Discs(Player.Black), board.Discs(Player.White));
        bool famCaptured = false;
        bool passBeforeFam = false;
        int placements = 0;

        // Optional fixed opening prefix replay (for matched play-depth 8 vs 10 comparisons on identical ply-8 openings).
        if (fixedOpeningLine is not null)
        {
            int openingPlies = fixedOpeningLine.Length / 2;
            for (int op = 0; op < openingPlies && !board.IsGameOver; op++)
            {
                if (!board.HasLegalMove(toMove))
                {
                    toMove = toMove.Opponent();
                    if (!famCaptured) passBeforeFam = true;
                }

                if (!Square.TryParse(fixedOpeningLine.Substring(2 * op, 2).ToLowerInvariant(), out Square? sq) || !board.IsLegal(toMove, sq.Value))
                {
                    return;
                }

                board = board.Play(toMove, sq.Value);
                toMove = toMove.Opponent();
                placements++;
                if (!famCaptured && placements == Provenance.FamilyPly)
                {
                    famKey = BoardKey.Of(board.Discs(toMove), board.Discs(toMove.Opponent()));
                    famCaptured = true;
                }
            }
        }

        while (!board.IsGameOver && placements < 64)
        {
            bool forcedPass = false;
            if (!board.HasLegalMove(toMove))
            {
                toMove = toMove.Opponent();
                forcedPass = true;
                if (!famCaptured) passBeforeFam = true;
            }

            ulong own = board.Discs(toMove);
            ulong opp = board.Discs(toMove.Opponent());
            int discs = board.Count(Player.Black) + board.Count(Player.White);
            byte sideByte = toMove == Player.Black ? (byte)0 : (byte)1;
            byte pFlags = (byte)((forcedPass ? 1 : 0) | (passBeforeFam ? 2 : 0));
            pathBoards.Add((own, opp, discs, forcedPass, sideByte, pFlags));

            ulong legal = board.LegalMoves(toMove);
            int moveCount = BitOperations.PopCount(legal);
            Square chosen;
            double roll = rng.NextDouble();
            if (placements < randomPlies || moveCount == 1 || roll < randomRate)
            {
                int pick = rng.Next(moveCount);
                chosen = PickBit(legal, pick);
            }
            else
            {
                engine.ClearHash();
                SearchResult res = engine.Search(board, toMove, SearchLimits.FixedDepth(playDepth));
                chosen = res.Move.Square is { } mv && board.IsLegal(toMove, mv) ? mv : PickBit(legal, 0);
                if (top2Rate > 0.0 && moveCount >= 2 && roll < randomRate + top2Rate)
                {
                    ulong altLegal = legal & ~chosen.Bit;
                    if (altLegal != 0)
                    {
                        SearchResult res2 = engine.Search(
                            board,
                            toMove,
                            SearchLimits.FixedDepth(Math.Max(2, playDepth - 2)),
                            onlyMoves: altLegal);
                        if (res2.Move.Square is { } mv2 && board.IsLegal(toMove, mv2))
                        {
                            chosen = mv2;
                        }
                    }
                }
            }

            board = board.Play(toMove, chosen);
            toMove = toMove.Opponent();
            placements++;

            // Capture ply-8 family immediately after placement 8 in next-player perspective (before pass check),
            // matching ConvertCommand.cs:243 identically!
            if (!famCaptured && placements == Provenance.FamilyPly)
            {
                famKey = BoardKey.Of(board.Discs(toMove), board.Discs(toMove.Opponent()));
                famCaptured = true;
            }
        }

        if (!famCaptured)
        {
            famKey = BoardKey.Of(board.Discs(toMove), board.Discs(toMove.Opponent()));
        }

        int splitIdx;
        byte roleId;
        if (familyManifest is not null)
        {
            if (!familyManifest.TryGetEntry(famKey, out FamilyManifestEntry entry))
            {
                return;
            }

            if (entry.Role == FamilyRole.TrainCore)
            {
                splitIdx = 0;
                roleId = (byte)entry.Role;
            }
            else if (entry.Role == FamilyRole.ValEarlyStop)
            {
                splitIdx = 1;
                roleId = (byte)entry.Role;
            }
            else
            {
                return;
            }
        }
        else
        {
            Split split = TrainingData.SplitOfV6(famKey.FamilyHash);
            if (split is not (Split.Train or Split.Validation))
            {
                return;
            }

            splitIdx = split == Split.Train ? 0 : 1;
            roleId = (byte)(splitIdx == 0 ? FamilyRole.TrainCore : FamilyRole.ValEarlyStop);
        }

        ulong gameId = ((ulong)(uint)shard << 32) | (ulong)(uint)gameIdx;

        int step = Math.Max(1, pathBoards.Count / rootsPerGame);
        int phase = rng.Next(step);
        Span<int> sibIndices = stackalloc int[10];
        int sibPickCount = 0;
        if (sibsPerGame > 0 && pathBoards.Count > 0)
        {
            int attempts = Math.Min(pathBoards.Count * 3, sibsPerGame * 3);
            for (int a = 0; a < attempts && sibPickCount < sibsPerGame; a++)
            {
                int cand = rng.Next(pathBoards.Count);
                bool seenIdx = false;
                for (int k = 0; k < sibPickCount; k++)
                {
                    if (sibIndices[k] == cand)
                    {
                        seenIdx = true;
                        break;
                    }
                }

                if (!seenIdx)
                {
                    sibIndices[sibPickCount++] = cand;
                }
            }
        }

        for (int i = 0; i < pathBoards.Count; i++)
        {
            (ulong own, ulong opp, int discs, bool forcedPass, byte sideByte, byte pFlags) = pathBoards[i];
            if (discs < minDiscs || discs > maxDiscs)
            {
                continue;
            }

            bool takeRoot = forcedPass || (i % step == phase);
            bool takeSib = false;
            if (discs >= 8 && discs <= 55)
            {
                for (int k = 0; k < sibPickCount; k++)
                {
                    if (sibIndices[k] == i)
                    {
                        takeSib = true;
                        break;
                    }
                }
            }

            if (!takeRoot && !takeSib)
            {
                continue;
            }

            BoardKey bk = BoardKey.Of(own, opp);
            if (excludedBoards[discs].Contains(bk) || extraExcludedBoards.Contains(bk))
            {
                continue;
            }

            if (takeRoot)
            {
                outRoots.Add((splitIdx, discs, bk, new RootCandidate(own, opp, forcedPass ? LabeledSource.ForcedPass : LabeledSource.SelfPlayRoot, gameId, famKey, roleId, (uint)i, sideByte, pFlags)));
            }

            if (takeSib)
            {
                ulong legal = Bitboards.LegalMoves(own, opp);
                if (BitOperations.PopCount(legal) >= 2 && !AnyChildExcluded(own, opp, legal, excludedBoards[discs + 1], extraExcludedBoards))
                {
                    outSibs.Add((splitIdx, discs, bk, new SibCandidate(own, opp, IsBook: false, gameId, famKey, roleId, (uint)i, sideByte, pFlags)));
                }
            }
        }
    }

    private static bool AnyChildExcluded(ulong own, ulong opp, ulong legal, HashSet<BoardKey> childExcluded, HashSet<BoardKey> extraExcluded)
    {
        if (childExcluded.Count == 0 && extraExcluded.Count == 0)
        {
            return false;
        }

        ulong m = legal;
        while (m != 0)
        {
            int sq = BitOperations.TrailingZeroCount(m);
            m &= m - 1;
            ulong flips = Bitboards.Flips(own, opp, sq);
            ulong cOwn = opp ^ flips;
            ulong cOpp = own ^ flips ^ (1UL << sq);
            BoardKey ck = BoardKey.Of(cOwn, cOpp);
            if (childExcluded.Contains(ck) || extraExcluded.Contains(ck))
            {
                return true;
            }
        }

        return false;
    }

    private static Square PickBit(ulong mask, int index)
    {
        for (int k = 0; k < index; k++)
        {
            mask &= mask - 1;
        }

        return new Square(BitOperations.TrailingZeroCount(mask));
    }

    private static HashSet<BoardKey>? LoadCanonicalBoardSet(string dir, Split split, int d)
    {
        string path = Path.Combine(dir, TrainingData.FileName(split, d));
        if (!File.Exists(path))
        {
            return null;
        }

        Sample[] arr = TrainingData.Load(dir, split, d);
        var set = new HashSet<BoardKey>(arr.Length);
        foreach (Sample s in arr)
        {
            set.Add(BoardKey.Of(s.Own, s.Opponent));
        }

        return set;
    }

    private static List<(ulong Own, ulong Opp, Split? ForcedSplit, LabeledSource Source)> LoadOpeningSeeds(HashSet<BoardKey>[] excludedBoards)
    {
        var seeds = new List<(ulong, ulong, Split?, LabeledSource)>();
        var seen = new HashSet<BoardKey>();
        string repo = TrainerProgram.RepositoryFolder();

        string bookPath = Path.Combine(repo, "Stello.Net", "Book", "opening-book.txt");
        if (File.Exists(bookPath))
        {
            foreach (string raw in File.ReadLines(bookPath))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith('#'))
                {
                    continue;
                }

                string lineMoves = line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
                if (TryReplayLine(lineMoves, out ulong own, out ulong opp, out ulong famOwn, out ulong famOpp))
                {
                    int d = BitOperations.PopCount(own | opp);
                    BoardKey bk = BoardKey.Of(own, opp);
                    if (!excludedBoards[d].Contains(bk) && seen.Add(bk))
                    {
                        Split split = TrainingData.SplitOfV6(BoardKey.Of(famOwn, famOpp).FamilyHash);
                        seeds.Add((own, opp, split, LabeledSource.OpeningBook));
                    }
                }
            }
        }

        string startsPath = Path.Combine(repo, "Stello.Net", "tools", "Stello.Benchmark", "Data", "starts-v6.txt");
        if (File.Exists(startsPath))
        {
            foreach (string raw in File.ReadLines(startsPath))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith('#'))
                {
                    continue;
                }

                string lineMoves = line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
                if (TryReplayLine(lineMoves, out ulong own, out ulong opp, out ulong famOwn, out ulong famOpp))
                {
                    int d = BitOperations.PopCount(own | opp);
                    BoardKey bk = BoardKey.Of(own, opp);
                    if (!excludedBoards[d].Contains(bk) && seen.Add(bk))
                    {
                        Split split = TrainingData.SplitOfV6(BoardKey.Of(famOwn, famOpp).FamilyHash);
                        seeds.Add((own, opp, split, LabeledSource.OpeningBook));
                    }
                }
            }
        }

        return seeds;
    }

    private static bool TryReplayLine(string moves, out ulong own, out ulong opp, out ulong famOwn, out ulong famOpp)
    {
        Board board = Board.Initial;
        Player toMove = Player.Black;
        famOwn = board.Discs(Player.Black);
        famOpp = board.Discs(Player.White);
        bool famCaptured = false;

        if (moves.Length % 2 != 0)
        {
            own = opp = 0;
            return false;
        }

        for (int ply = 0; ply < moves.Length / 2; ply++)
        {
            if (!board.HasLegalMove(toMove))
            {
                toMove = toMove.Opponent();
            }

            if (!Square.TryParse(moves.Substring(2 * ply, 2).ToLowerInvariant(), out Square? sq) || !board.IsLegal(toMove, sq.Value))
            {
                own = opp = 0;
                return false;
            }

            board = board.Play(toMove, sq.Value);
            toMove = toMove.Opponent();
            if (!famCaptured && (ply + 1 >= 8 || ply + 1 == moves.Length / 2))
            {
                famOwn = board.Discs(toMove);
                famOpp = board.Discs(toMove.Opponent());
                famCaptured = true;
            }
        }

        if (!board.HasLegalMove(toMove) && board.HasLegalMove(toMove.Opponent()))
        {
            toMove = toMove.Opponent();
        }

        own = board.Discs(toMove);
        opp = board.Discs(toMove.Opponent());
        return true;
    }

    private static void AppendCrossStats(StringBuilder md, string name, int n, double[] a, double[] b, bool[] isExact)
    {
        double allAbs = 0, allBias = 0, closeAbs = 0, blowAbs = 0;
        int closeN = 0, blowN = 0, exactN = 0, exactDiff = 0;
        for (int i = 0; i < n; i++)
        {
            double diff = a[i] - b[i];
            if (isExact[i])
            {
                exactN++;
                if (Math.Abs(Math.Round(a[i]) - Math.Round(b[i])) > 0.5)
                {
                    exactDiff++;
                }
            }
            else
            {
                allAbs += Math.Abs(diff);
                allBias += diff;
                if (Math.Abs(b[i]) <= 12.0)
                {
                    closeAbs += Math.Abs(diff);
                    closeN++;
                }
                else
                {
                    blowAbs += Math.Abs(diff);
                    blowN++;
                }
            }
        }

        int midN = Math.Max(1, n - exactN);
        md.AppendLine(string.Create(CultureInfo.InvariantCulture,
            $"| {name} | Heuristic ({exactN:N0} exact excluded from MAE) | {n - exactN:N0} | {allAbs / midN:0.000} | {allBias / midN:+0.000;-0.000;0.000} | {exactDiff}/{exactN} | {(closeN > 0 ? closeAbs / closeN : 0):0.000} | {(blowN > 0 ? blowAbs / blowN : 0):0.000} |"));
    }

    private static void MeasureTeacherRankAgreement(
        StringBuilder md,
        List<SiblingGroup> groups,
        int midDepth,
        int exactEmpties,
        int workers,
        string edaxExe,
        string edaxEval,
        string egRunner,
        string egRes,
        bool auditStored = false,
        double tieBand = 1.0)
    {
        int pStEd = 0, aStEd = 0, tStEd = 0;
        int pStEg = 0, aStEg = 0, tStEg = 0;
        int pEdEg = 0, aEdEg = 0, tEdEg = 0;
        int totalRawPairs = 0;
        object gate = new();

        Parallel.For(0, groups.Count, new ParallelOptions { MaxDegreeOfParallelism = workers },
            () => (new SearchEngine(18, SearchOptions.Default), new EdaxDriver(edaxExe, edaxEval, 18), new EgaroucidDriver(egRunner, egRes, 18)),
            (gi, _, state) =>
            {
                (SearchEngine st, EdaxDriver edax, EgaroucidDriver eg) = state;
                LabeledSample[] ch = groups[gi].Children;
                double[] stS = new double[ch.Length];
                double[] edS = new double[ch.Length];
                double[] egS = new double[ch.Length];

                for (int j = 0; j < ch.Length; j++)
                {
                    if (auditStored)
                    {
                        stS[j] = -ch[j].ScoreDiscs;
                    }
                    else
                    {
                        LabeledData.EvalLabelResult r = LabeledData.EvaluatePositionStrict(st, ch[j].Own, ch[j].Opponent, midDepth, midDepth, exactEmpties, allowForcedShortcut: false);
                        stS[j] = -r.ScoreCenti / 100.0;
                    }

                    int dEval = auditStored && ch[j].Kind == LabeledKind.DeepHeuristic && ch[j].Depth > 0 ? ch[j].Depth : midDepth;
                    int exLim = auditStored && ch[j].Kind == LabeledKind.ExactEndgame ? 64 - ch[j].Discs : exactEmpties;
                    edS[j] = -edax.EvaluateScore(ch[j].Own, ch[j].Opponent, dEval, exLim);
                    egS[j] = -eg.EvaluateScore(ch[j].Own, ch[j].Opponent, dEval, exLim);
                }

                int lRaw = 0;
                int lp1 = 0, la1 = 0, lt1 = 0;
                int lp2 = 0, la2 = 0, lt2 = 0;
                int lp3 = 0, la3 = 0, lt3 = 0;
                for (int a = 0; a < ch.Length; a++)
                {
                    for (int b = a + 1; b < ch.Length; b++)
                    {
                        lRaw++;
                        double dSt = stS[a] - stS[b];
                        double dEd = edS[a] - edS[b];
                        double dEg = egS[a] - egS[b];

                        // Strict double-threshold check: BOTH compared teachers must exceed tieBand to score agreement!
                        if (Math.Abs(dSt) >= tieBand && Math.Abs(dEd) >= tieBand)
                        {
                            lp1++;
                            if ((dSt > 0) == (dEd > 0)) la1++;
                        }
                        else
                        {
                            lt1++;
                        }

                        if (Math.Abs(dSt) >= tieBand && Math.Abs(dEg) >= tieBand)
                        {
                            lp2++;
                            if ((dSt > 0) == (dEg > 0)) la2++;
                        }
                        else
                        {
                            lt2++;
                        }

                        if (Math.Abs(dEd) >= tieBand && Math.Abs(dEg) >= tieBand)
                        {
                            lp3++;
                            if ((dEd > 0) == (dEg > 0)) la3++;
                        }
                        else
                        {
                            lt3++;
                        }
                    }
                }

                lock (gate)
                {
                    totalRawPairs += lRaw;
                    pStEd += lp1; aStEd += la1; tStEd += lt1;
                    pStEg += lp2; aStEg += la2; tStEg += lt2;
                    pEdEg += lp3; aEdEg += la3; tEdEg += lt3;
                }

                return state;
            },
            state =>
            {
                state.Item2.Dispose();
                state.Item3.Dispose();
            });

        if (totalRawPairs > 0)
        {
            string lhs = auditStored ? "Stored" : "Stello";
            md.AppendLine();
            md.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"Sibling pairwise rank agreement ({groups.Count:N0} roots, {totalRawPairs:N0} total pairs, strict BOTH gaps >= {tieBand:0.0} discs):"));
            md.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"- {lhs} vs Edax AVX: {(pStEd > 0 ? 100.0 * aStEd / pStEd : 0):0.00} % ({aStEd:N0}/{pStEd:N0} decided, {pStEd - aStEd:N0} disagreed, {tStEd:N0} within tie band)"));
            md.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"- {lhs} vs Egaroucid 8.0.0: {(pStEg > 0 ? 100.0 * aStEg / pStEg : 0):0.00} % ({aStEg:N0}/{pStEg:N0} decided, {pStEg - aStEg:N0} disagreed, {tStEg:N0} within tie band)"));
            md.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"- Edax AVX vs Egaroucid 8.0.0: {(pEdEg > 0 ? 100.0 * aEdEg / pEdEg : 0):0.00} % ({aEdEg:N0}/{pEdEg:N0} decided, {pEdEg - aEdEg:N0} disagreed, {tEdEg:N0} within tie band)"));
        }
    }

    private static string? FindEdaxAvx()
    {
        string repo = TrainerProgram.RepositoryFolder();
        string avx = Path.Combine(repo, "edax-reversi-AVX-master", "bin", OperatingSystem.IsWindows() ? "wEdax-avx-native.exe" : "lEdax-avx-native");
        if (File.Exists(avx)) return avx;
        string std = Path.Combine(repo, "edax-reversi-master", "bin", OperatingSystem.IsWindows() ? "wEdax-native.exe" : "lEdax-native");
        return File.Exists(std) ? std : null;
    }

    private static string? FindEdaxEval()
    {
        string repo = TrainerProgram.RepositoryFolder();
        string p1 = Path.Combine(repo, "edax-reversi-AVX-master", "bin", "data", "eval.dat");
        if (File.Exists(p1)) return p1;
        string p2 = Path.Combine(repo, "edax-reversi-master", "bin", "data", "eval.dat");
        return File.Exists(p2) ? p2 : null;
    }

    private static string? FindEgaroucidRunner()
    {
        string p = Path.Combine(TrainerProgram.RepositoryFolder(), "Stello.Net", "tools", "Egaroucid.Runner", "bin",
            OperatingSystem.IsWindows() ? "egaroucid8-runner.exe" : "egaroucid8-runner");
        return File.Exists(p) ? p : null;
    }

    private static string? FindEgaroucidResources()
    {
        string p = Path.Combine(TrainerProgram.RepositoryFolder(), "Egaroucid-main", "bin", "resources");
        return File.Exists(Path.Combine(p, "nnue.egnn")) ? p : null;
    }

    private sealed class EgaroucidDriver : IDisposable
    {
        private readonly Process _proc;

        public EgaroucidDriver(string exe, string resDir, int hashBits)
        {
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                WorkingDirectory = Path.GetDirectoryName(exe) ?? ".",
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            _proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start egaroucid8-runner.");
            _proc.BeginErrorReadLine();
            _proc.StandardInput.WriteLine(string.Create(CultureInfo.InvariantCulture, $"init 1 {hashBits} {resDir}"));
            _proc.StandardInput.Flush();
            string? ready = _proc.StandardOutput.ReadLine();
            if (ready is null || !ready.StartsWith("ready engine=8.0 ", StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"egaroucid8-runner init failed: {ready}");
            }
        }

        public double EvaluateScore(ulong own, ulong opp, int midDepth, int exactEmpties)
        {
            int sign = 1;
            while (true)
            {
                int empties = 64 - BitOperations.PopCount(own | opp);
                ulong legal = Bitboards.LegalMoves(own, opp);
                if (legal == 0)
                {
                    if (Bitboards.LegalMoves(opp, own) == 0 || empties == 0)
                    {
                        return LabeledData.FinalScore(own, opp) * sign;
                    }

                    (own, opp) = (opp, own);
                    sign = -sign;
                    continue;
                }

                if (BitOperations.PopCount(legal) == 1)
                {
                    int sq = BitOperations.TrailingZeroCount(legal);
                    ulong flips = Bitboards.Flips(own, opp, sq);
                    ulong nextOwn = opp ^ flips;
                    ulong nextOpp = own ^ flips ^ (1UL << sq);
                    own = nextOwn;
                    opp = nextOpp;
                    sign = -sign;
                    continue;
                }

                _proc.StandardInput.WriteLine("clear");
                _proc.StandardInput.Flush();
                _ = _proc.StandardOutput.ReadLine();

                ulong ebOwn = ReverseBits(own);
                ulong ebOpp = ReverseBits(opp);
                string mode = empties <= exactEmpties
                    ? "solve"
                    : string.Create(CultureInfo.InvariantCulture, $"level {Math.Min(midDepth, Math.Max(1, empties - 1))}");
                _proc.StandardInput.WriteLine(string.Create(CultureInfo.InvariantCulture, $"go {ebOwn:x16} {ebOpp:x16} {mode}"));
                _proc.StandardInput.Flush();
                string? line = _proc.StandardOutput.ReadLine() ?? throw new InvalidOperationException("egaroucid8-runner EOF");
                string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i + 1 < parts.Length; i++)
                {
                    if (parts[i] == "score" && double.TryParse(parts[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out double sc))
                    {
                        return sc * sign;
                    }
                }

                throw new InvalidOperationException($"Unexpected egaroucid8-runner line: {line}");
            }
        }

        private static ulong ReverseBits(ulong x)
        {
            x = ((x >> 1) & 0x5555_5555_5555_5555UL) | ((x & 0x5555_5555_5555_5555UL) << 1);
            x = ((x >> 2) & 0x3333_3333_3333_3333UL) | ((x & 0x3333_3333_3333_3333UL) << 2);
            x = ((x >> 4) & 0x0F0F_0F0F_0F0F_0F0FUL) | ((x & 0x0F0F_0F0F_0F0F_0F0FUL) << 4);
            return System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(x);
        }

        public void Dispose()
        {
            try
            {
                if (!_proc.HasExited)
                {
                    _proc.StandardInput.WriteLine("quit");
                    _proc.StandardInput.Flush();
                    if (!_proc.WaitForExit(500)) _proc.Kill(entireProcessTree: true);
                }
            }
            catch { }
            _proc.Dispose();
        }
    }

    private sealed class EdaxDriver : IDisposable
    {
        private readonly Process _proc;

        public EdaxDriver(string exe, string evalPath, int hashBits)
        {
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                WorkingDirectory = Path.GetDirectoryName(exe) ?? ".",
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            psi.ArgumentList.Add("-xboard");
            psi.ArgumentList.Add("-q");
            psi.ArgumentList.Add("-book-usage");
            psi.ArgumentList.Add("off");
            psi.ArgumentList.Add("-ponder");
            psi.ArgumentList.Add("off");
            psi.ArgumentList.Add("-eval-file");
            psi.ArgumentList.Add(evalPath);
            psi.ArgumentList.Add("-h");
            psi.ArgumentList.Add(hashBits.ToString(CultureInfo.InvariantCulture));
            psi.ArgumentList.Add("-n");
            psi.ArgumentList.Add("1");

            _proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start Edax.");
            _proc.BeginErrorReadLine();
            _proc.StandardInput.WriteLine("xboard");
            _proc.StandardInput.WriteLine("protover 2");
            _proc.StandardInput.WriteLine("easy");
            _proc.StandardInput.WriteLine("post");
            _proc.StandardInput.WriteLine("force");
            _proc.StandardInput.WriteLine("ping 1");
            _proc.StandardInput.Flush();
            while (true)
            {
                string? l = _proc.StandardOutput.ReadLine() ?? throw new InvalidOperationException("Edax EOF at handshake.");
                if (l.Trim() == "pong 1") break;
            }
        }

        public double EvaluateScore(ulong own, ulong opp, int midDepth, int exactEmpties)
        {
            int sign = 1;
            while (true)
            {
                int empties = 64 - BitOperations.PopCount(own | opp);
                ulong legal = Bitboards.LegalMoves(own, opp);
                if (legal == 0)
                {
                    if (Bitboards.LegalMoves(opp, own) == 0 || empties == 0)
                    {
                        return LabeledData.FinalScore(own, opp) * sign;
                    }

                    (own, opp) = (opp, own);
                    sign = -sign;
                    continue;
                }

                if (BitOperations.PopCount(legal) == 1)
                {
                    int sq = BitOperations.TrailingZeroCount(legal);
                    ulong flips = Bitboards.Flips(own, opp, sq);
                    ulong nextOwn = opp ^ flips;
                    ulong nextOpp = own ^ flips ^ (1UL << sq);
                    own = nextOwn;
                    opp = nextOpp;
                    sign = -sign;
                    continue;
                }

                _proc.StandardInput.WriteLine("force");
                _proc.StandardInput.WriteLine($"setboard {ToFenBlackToMove(own, opp)}");
                _proc.StandardInput.WriteLine("st 86400");
                int depth = empties <= exactEmpties ? 60 : Math.Min(midDepth, Math.Max(1, empties - 1));
                _proc.StandardInput.WriteLine(string.Create(CultureInfo.InvariantCulture, $"sd {depth}"));
                _proc.StandardInput.WriteLine("go");
                _proc.StandardInput.Flush();

                double lastScore = 0;
                while (true)
                {
                    string? line = _proc.StandardOutput.ReadLine() ?? throw new InvalidOperationException("Edax EOF during search.");
                    string t = line.Trim();
                    if (t.StartsWith("move ", StringComparison.Ordinal))
                    {
                        break;
                    }

                    string[] parts = t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 4 &&
                        int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out _) &&
                        int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int scoreX100) &&
                        long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out _) &&
                        long.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                    {
                        lastScore = scoreX100 / 100.0;
                    }
                }

                _proc.StandardInput.WriteLine("force");
                return lastScore * sign;
            }
        }

        private static string ToFenBlackToMove(ulong black, ulong white)
        {
            var sb = new StringBuilder(80);
            for (int rank = 7; rank >= 0; rank--)
            {
                if (rank < 7) sb.Append('/');
                int empty = 0;
                for (int file = 0; file < 8; file++)
                {
                    ulong bit = 1UL << (8 * rank + file);
                    char c = (black & bit) != 0 ? 'p' : (white & bit) != 0 ? 'P' : '\0';
                    if (c == '\0')
                    {
                        empty++;
                    }
                    else
                    {
                        if (empty > 0) { sb.Append((char)('0' + empty)); empty = 0; }
                        sb.Append(c);
                    }
                }

                if (empty > 0) sb.Append((char)('0' + empty));
            }

            sb.Append(" b - - 0 1");
            return sb.ToString();
        }

        public void Dispose()
        {
            try
            {
                if (!_proc.HasExited)
                {
                    _proc.StandardInput.WriteLine("quit");
                    _proc.StandardInput.Flush();
                    if (!_proc.WaitForExit(500)) _proc.Kill(entireProcessTree: true);
                }
            }
            catch { }
            _proc.Dispose();
        }
    }
}
