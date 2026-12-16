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
/// cross-check (<c>edax-avx</c> / <c>egaroucid-cpp</c>) for Track A1.
/// </summary>
internal static class GenerateA1Command
{
    public static int Relabel(Options options)
    {
        options.Allow("data", "out", "min-discs", "max-discs", "train-per-discs", "val-per-discs", "test-per-discs",
            "mid-depth", "low-depth", "exact-empties", "workers", "hash-bits", "dedup-d4", "overwrite",
            "shard", "write-old", "skip-existing-dirs");
        string dataDir = options.Text("data") ?? Path.Combine(TrainerProgram.RepositoryFolder(), "Training data", "stello-bin-v6");
        string outDir = options.Text("out") ?? Path.Combine(TrainerProgram.RepositoryFolder(), "Training data", "stello-a1-v6");
        int minDiscs = options.Number("min-discs", 6, TrainingData.MinDiscs, TrainingData.MaxDiscs);
        int maxDiscs = options.Number("max-discs", 58, minDiscs, TrainingData.MaxDiscs);
        int trainCap = options.Number("train-per-discs", 150_000, 100, 10_000_000);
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

        if (!Directory.Exists(dataDir))
        {
            throw new ArgumentException($"Stage 0 data directory not found: {dataDir}");
        }

        Directory.CreateDirectory(outDir);
        Console.WriteLine($"relabel-a1: {dataDir} -> {outDir} (shard {shard}, write-old={writeOld}), d{minDiscs}..d{maxDiscs}, " +
            $"caps {trainCap:N0}/{valCap:N0}/{testCap:N0}, depth {midDepth} (low {lowDepth}), exact <= {exactEmpties}e, " +
            $"dedup-d4={dedupD4}, workers={workers}.");

        var clock = Stopwatch.StartNew();
        long totalRelabeled = 0;
        long totalForcedPasses = 0;
        long excludedLeakage = 0;

        Split[] splits = [Split.Test, Split.Validation, Split.Train];
        for (int d = minDiscs; d <= maxDiscs; d++)
        {
            HashSet<ulong>? testCanonical = LoadCanonicalHashSet(dataDir, Split.Test, d);
            HashSet<ulong>? mpcCanonical = LoadCanonicalHashSet(dataDir, Split.Mpc, d);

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
                if (!overwrite && File.Exists(newPath) && (!writeOld || File.Exists(oldPath)))
                {
                    continue;
                }

                HashSet<ulong>? seen = dedupD4 ? new HashSet<ulong>(targetCap) : null;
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
                            seen.Add(TrainingData.CanonicalBoardHash(es.Own, es.Opponent));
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
                                seen.Add(TrainingData.CanonicalBoardHash(es.Own, es.Opponent));
                            }
                        }
                    }
                }

                // Oversample raw binary load when dedup/exclusion/existing-shard skips drop already-seen boards.
                long rawLoadCap = dedupD4
                    ? Math.Min(10_000_000L, (targetCap + existingCount) * 2 + targetCap)
                    : (long)targetCap * 2;
                Sample[] raw = TrainingData.Load(dataDir, split, d, rawLoadCap);
                if (raw.Length == 0)
                {
                    continue;
                }

                var selected = new List<Sample>(Math.Min(raw.Length, targetCap));
                foreach (Sample s in raw)
                {
                    ulong h = TrainingData.CanonicalBoardHash(s.Own, s.Opponent);
                    if (split != Split.Test &&
                        ((testCanonical is not null && testCanonical.Contains(h)) ||
                         (mpcCanonical is not null && mpcCanonical.Contains(h))))
                    {
                        excludedLeakage++;
                        continue;
                    }

                    if (seen is not null && !seen.Add(h))
                    {
                        continue;
                    }

                    selected.Add(s);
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
                int forcedInSplit = 0;

                Parallel.For(0, selected.Count, new ParallelOptions { MaxDegreeOfParallelism = workers },
                    () => new SearchEngine(hashBits, SearchOptions.Default),
                    (i, _, engine) =>
                    {
                        Sample s = selected[i];
                        if (oldSamples is not null)
                        {
                            oldSamples[i] = LabeledSample.FromGameEnd(s, LabeledSource.RelabeledEgaroucid);
                        }

                        (short sc, LabeledKind kind, byte depthUsed, ushort unc, bool forcedPass) =
                            LabeledData.EvaluatePosition(engine, s.Own, s.Opponent, midDepth, lowDepth, exactEmpties);
                        if (forcedPass)
                        {
                            Interlocked.Increment(ref forcedInSplit);
                        }

                        newSamples[i] = new LabeledSample(
                            s.Own,
                            s.Opponent,
                            sc,
                            kind,
                            depthUsed,
                            forcedPass ? LabeledSource.ForcedPass : LabeledSource.RelabeledEgaroucid,
                            forcedPass ? (byte)1 : (byte)0,
                            unc);
                        return engine;
                    },
                    _ => { });

                if (oldSamples is not null)
                {
                    LabeledData.WriteSamples(oldPath, oldSamples);
                }

                LabeledData.WriteSamples(newPath, newSamples);
                totalRelabeled += selected.Count;
                totalForcedPasses += forcedInSplit;

                Console.WriteLine($"  d{d:00} {split,-10}: {selected.Count,7:N0} pos (forced {forcedInSplit,4:N0}), " +
                    $"cumul {totalRelabeled:N0}, {clock.Elapsed:h\\:mm\\:ss}");
            }
        }

        Console.WriteLine($"relabel-a1 done: {totalRelabeled:N0} positions ({totalForcedPasses:N0} forced pass, {excludedLeakage:N0} Split.Test/Mpc collisions skipped) in {clock.Elapsed:h\\:mm\\:ss}.");
        return 0;
    }

    public static int SelfPlay(Options options)
    {
        options.Allow("data", "out", "games", "min-discs", "max-discs", "roots-per-discs", "val-per-discs",
            "sibs-per-discs", "val-sibs-per-discs", "play-depth", "mid-depth", "low-depth", "sib-depth",
            "exact-empties", "sib-exact-empties", "workers", "hash-bits", "seed", "overwrite",
            "shard", "roots-per-game", "sibs-per-game", "dedup-existing-max-discs", "random-rate", "top2-rate");
        string dataDir = options.Text("data") ?? Path.Combine(TrainerProgram.RepositoryFolder(), "Training data", "stello-bin-v6");
        string outDir = options.Text("out") ?? Path.Combine(TrainerProgram.RepositoryFolder(), "Training data", "stello-a1-v6");
        int games = options.Number("games", 250_000, 100, 5_000_000);
        int minDiscs = options.Number("min-discs", 6, TrainingData.MinDiscs, 58);
        int maxDiscs = options.Number("max-discs", 57, minDiscs, 58);
        int trainRootsCap = options.Number("roots-per-discs", 45_000, 10, 2_000_000);
        int valRootsCap = options.Number("val-per-discs", 3_000, 0, 200_000);
        int trainSibsCap = options.Number("sibs-per-discs", 3_500, 0, 200_000);
        int valSibsCap = options.Number("val-sibs-per-discs", 300, 0, 50_000);
        int playDepth = options.Number("play-depth", 6, 2, 14);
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

        Directory.CreateDirectory(outDir);
        var clock = Stopwatch.StartNew();

        // Determine which disc counts still need writing when resuming (--overwrite off).
        var needRoots = new bool[TrainingData.MaxDiscs + 1];
        var needSibs = new bool[TrainingData.MaxDiscs + 1];
        bool anyNeeded = false;
        for (int d = minDiscs; d <= maxDiscs; d++)
        {
            bool haveRootTrain = File.Exists(LabeledData.LabShardPath(outDir, "self", Split.Train, d, shard));
            bool haveRootVal = valRootsCap == 0 || File.Exists(LabeledData.LabShardPath(outDir, "self", Split.Validation, d, shard));
            needRoots[d] = overwrite || !haveRootTrain || !haveRootVal;

            int sibChildDiscs = d + 1;
            bool needSibThisD = sibsPerGame > 0 && d >= 8 && d <= 55 && sibChildDiscs <= TrainingData.MaxDiscs && (trainSibsCap > 0 || valSibsCap > 0);
            bool haveSibTrain = trainSibsCap == 0 || File.Exists(LabeledData.SibShardPath(outDir, "sib", Split.Train, sibChildDiscs, shard));
            bool haveSibVal = valSibsCap == 0 || File.Exists(LabeledData.SibShardPath(outDir, "sib", Split.Validation, sibChildDiscs, shard));
            needSibs[d] = needSibThisD && (overwrite || !haveSibTrain || !haveSibVal);
            anyNeeded |= needRoots[d] || needSibs[d];
        }

        if (!anyNeeded)
        {
            Console.WriteLine($"selfplay-a1 (shard {shard}): all target files already exist (pass --overwrite on to regenerate).");
            return 0;
        }

        // Load all Stage 0 Split.Test + Split.Mpc D4-canonical hashes per disc count for zero-leakage exclusion.
        Console.WriteLine($"selfplay-a1 (shard {shard}): loading Stage 0 Split.Test + Split.Mpc exclusion sets from {dataDir}...");
        var excludedHashes = new HashSet<ulong>[TrainingData.MaxDiscs + 1];
        Parallel.For(TrainingData.MinDiscs, TrainingData.MaxDiscs + 1, new ParallelOptions { MaxDegreeOfParallelism = workers }, d =>
        {
            HashSet<ulong> set = LoadCanonicalHashSet(dataDir, Split.Test, d) ?? [];
            HashSet<ulong>? mpc = LoadCanonicalHashSet(dataDir, Split.Mpc, d);
            if (mpc is not null)
            {
                set.UnionWith(mpc);
            }

            excludedHashes[d] = set;
        });

        // Collect opening seeds from opening-book.txt and starts-v6.txt only on shard 0/1 to avoid duplicate book roots.
        List<(ulong Own, ulong Opp, Split? ForcedSplit, LabeledSource Source)> bookSeeds =
            shard <= 1 ? LoadOpeningSeeds(excludedHashes) : [];
        Console.WriteLine($"selfplay-a1 (shard {shard}, roots/g={rootsPerGame}, sibs/g={sibsPerGame}, rand={randomRate:0.00}, top2={top2Rate:0.00}): loaded {bookSeeds.Count:N0} unique book/start positions; simulating {games:N0} games at depth {playDepth} ({workers} workers)...");

        // Phase A: collect stratified candidate roots and candidate sibling parent boards per (split, discCount).
        // Indexing: split 0 = Train, 1 = Validation.
        var rootCandidates = new List<RootCandidate>[2, TrainingData.MaxDiscs + 1];
        var sibCandidates = new List<SibCandidate>[2, TrainingData.MaxDiscs + 1];
        var rootSeen = new HashSet<ulong>[2, TrainingData.MaxDiscs + 1];
        var sibSeen = new HashSet<ulong>[2, TrainingData.MaxDiscs + 1];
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
                            ulong h = TrainingData.CanonicalBoardHash(es.Own, es.Opponent);
                            rootSeen[si, d].Add(h);
                            sibSeen[si, d].Add(h);
                        }
                    }
                }
            }
        }

        // Seed OpeningBook roots + book sibling parents first (non-Test, D4 deduplicated).
        foreach ((ulong own, ulong opp, Split? forcedSplit, LabeledSource src) in bookSeeds)
        {
            int d = BitOperations.PopCount(own | opp);
            if (d < minDiscs || d > maxDiscs)
            {
                continue;
            }

            Split split = forcedSplit ?? TrainingData.SplitOfV6(TrainingData.CanonicalBoardHash(own, opp));
            if (split is not (Split.Train or Split.Validation))
            {
                continue;
            }

            int si = split == Split.Train ? 0 : 1;
            int rootCap = si == 0 ? trainRootsCap : valRootsCap;
            int sibCap = si == 0 ? trainSibsCap : valSibsCap;
            ulong ch = TrainingData.CanonicalBoardHash(own, opp);
            if (excludedHashes[d].Contains(ch))
            {
                continue;
            }

            if (needRoots[d] && rootCandidates[si, d].Count < rootCap && rootSeen[si, d].Add(ch))
            {
                rootCandidates[si, d].Add(new RootCandidate(own, opp, src));
            }

            ulong legal = Bitboards.LegalMoves(own, opp);
            if (needSibs[d] && BitOperations.PopCount(legal) >= 2 && sibCandidates[si, d].Count < sibCap && sibSeen[si, d].Add(ch))
            {
                if (!AnyChildInTest(own, opp, legal, excludedHashes[d + 1]))
                {
                    sibCandidates[si, d].Add(new SibCandidate(own, opp, IsBook: true));
                }
            }
        }

        // Play self-play games in batches, capturing early-game ply-8 family split and collecting candidates.
        int[] batchSize = [0];
        const int batchTarget = 4096;
        object lockObj = new();
        long gamesCompleted = 0;

        Parallel.For(0, (games + batchTarget - 1) / batchTarget, new ParallelOptions { MaxDegreeOfParallelism = workers },
            () => new SearchEngine(16, SearchOptions.Default),
            (batchIdx, _, engine) =>
            {
                int startGame = batchIdx * batchTarget;
                int endGame = Math.Min(games, startGame + batchTarget);
                var rng = new Random(HashCode.Combine(seed, shard, batchIdx));
                var localRoots = new List<(int SplitIdx, int Discs, ulong CanonicalHash, RootCandidate Candidate)>(batchTarget * Math.Min(rootsPerGame, 20));
                var localSibs = new List<(int SplitIdx, int Discs, ulong CanonicalHash, SibCandidate Candidate)>(batchTarget * Math.Max(1, sibsPerGame));

                for (int g = startGame; g < endGame; g++)
                {
                    PlayOneSelfPlayGame(engine, rng, g, playDepth, minDiscs, maxDiscs, rootsPerGame, sibsPerGame, localRoots, localSibs, excludedHashes, randomRate, top2Rate);
                }

                lock (lockObj)
                {
                    foreach (var item in localRoots)
                    {
                        if (!needRoots[item.Discs])
                        {
                            continue;
                        }

                        int cap = item.SplitIdx == 0 ? trainRootsCap : valRootsCap;
                        if (rootCandidates[item.SplitIdx, item.Discs].Count < cap &&
                            rootSeen[item.SplitIdx, item.Discs].Add(item.CanonicalHash))
                        {
                            rootCandidates[item.SplitIdx, item.Discs].Add(item.Candidate);
                        }
                    }

                    foreach (var item in localSibs)
                    {
                        if (!needSibs[item.Discs])
                        {
                            continue;
                        }

                        int cap = item.SplitIdx == 0 ? trainSibsCap : valSibsCap;
                        if (sibCandidates[item.SplitIdx, item.Discs].Count < cap &&
                            sibSeen[item.SplitIdx, item.Discs].Add(item.CanonicalHash))
                        {
                            sibCandidates[item.SplitIdx, item.Discs].Add(item.Candidate);
                        }
                    }

                    gamesCompleted += endGame - startGame;
                    batchSize[0]++;
                    if (batchSize[0] % 8 == 0 || gamesCompleted == games)
                    {
                        Console.WriteLine($"  playout: {gamesCompleted:N0}/{games:N0} games, {clock.Elapsed:h\\:mm\\:ss}");
                    }
                }

                return engine;
            },
            _ => { });

        // Free dedup hashsets and test exclusion hashsets once candidates are locked in.
        rootSeen = new HashSet<ulong>[0, 0];
        sibSeen = new HashSet<ulong>[0, 0];
        excludedHashes = [];

        // Phase B: evaluate roots & sibling groups disc-by-disc and write cleanly.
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
                    Parallel.For(0, roots.Count, new ParallelOptions { MaxDegreeOfParallelism = workers },
                        () => new SearchEngine(hashBits, SearchOptions.Default),
                        (i, _, engine) =>
                        {
                            RootCandidate rc = roots[i];
                            (short sc, LabeledKind kind, byte depthUsed, ushort unc, bool forcedPass) =
                                LabeledData.EvaluatePosition(engine, rc.Own, rc.Opp, midDepth, lowDepth, exactEmpties);
                            LabeledSource src = forcedPass && rc.Source == LabeledSource.SelfPlayRoot
                                ? LabeledSource.ForcedPass
                                : rc.Source;
                            labeled[i] = new LabeledSample(rc.Own, rc.Opp, sc, kind, depthUsed, src, forcedPass ? (byte)1 : (byte)0, unc);
                            return engine;
                        },
                        _ => { });

                    LabeledData.WriteSamples(LabeledData.LabShardPath(outDir, "self", split, d, shard), labeled);
                    totalSelfRoots += labeled.Length;
                }

                List<SibCandidate> sibs = sibCandidates[si, d];
                int childDiscs = d + 1;
                if (needSibs[d] && sibs.Count > 0 && childDiscs <= TrainingData.MaxDiscs)
                {
                    var groups = new SiblingGroup?[sibs.Count];
                    Parallel.For(0, sibs.Count, new ParallelOptions { MaxDegreeOfParallelism = workers },
                        () => new SearchEngine(hashBits, SearchOptions.Default),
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
                            int idx = 0;
                            ulong m = legal;
                            while (m != 0)
                            {
                                int sq = BitOperations.TrailingZeroCount(m);
                                m &= m - 1;
                                ulong flips = Bitboards.Flips(scnd.Own, scnd.Opp, sq);
                                ulong childOwn = scnd.Opp ^ flips;
                                ulong childOpp = scnd.Own ^ flips ^ (1UL << sq);
                                (short sc, LabeledKind kind, byte depthUsed, ushort unc, bool forcedPass) =
                                    LabeledData.EvaluatePosition(engine, childOwn, childOpp, sibDepth, Math.Min(lowDepth, sibDepth), sibExactEmpties);
                                children[idx++] = new LabeledSample(
                                    childOwn,
                                    childOpp,
                                    sc,
                                    kind,
                                    depthUsed,
                                    scnd.IsBook ? LabeledSource.OpeningBook : LabeledSource.SelfPlaySibling,
                                    forcedPass ? (byte)1 : (byte)0,
                                    unc);
                            }

                            groups[i] = new SiblingGroup((byte)childDiscs, scnd.IsBook ? (ushort)1 : (ushort)0, children);
                            return engine;
                        },
                        _ => { });

                    List<SiblingGroup> validGroups = groups.Where(g => g is not null).Cast<SiblingGroup>().ToList();
                    SiblingGroup.WriteAll(LabeledData.SibShardPath(outDir, "sib", split, childDiscs, shard), validGroups);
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
        options.Allow("data", "a1-dir", "count", "sib-roots", "mid-depth", "exact-empties", "workers", "out");
        string dataDir = options.Text("data") ?? Path.Combine(TrainerProgram.RepositoryFolder(), "Training data", "stello-bin-v6");
        string a1Dir = options.Text("a1-dir") ?? Path.Combine(TrainerProgram.RepositoryFolder(), "Training data", "stello-a1-v6");
        int count = options.Number("count", 2_000, 20, 20_000);
        int sibRootsCount = options.Number("sib-roots", 300, 0, 5_000);
        int midDepth = options.Number("mid-depth", 14, 4, 22);
        int exactEmpties = options.Number("exact-empties", 20, 0, 24);
        int workers = options.Number("workers", Math.Min(8, Environment.ProcessorCount), 1, 64);
        string? outPath = options.Text("out");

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
            throw new InvalidOperationException("crosscheck-a1 could not find egaroucid-runner / Egaroucid resources.");
        }

        // Gather stratified positions across d16..d50 from Validation/Test relabeled or Stage 0 data.
        var samples = new List<LabeledSample>(count);
        int[] targetDiscs = Enumerable.Range(16, 35).ToArray(); // d16..d50
        int perD = Math.Max(1, (count + targetDiscs.Length - 1) / targetDiscs.Length);
        foreach (int d in targetDiscs)
        {
            string p = LabeledData.LabPath(a1Dir, "new", Split.Validation, d);
            if (File.Exists(p))
            {
                samples.AddRange(LabeledData.ReadSamples(p, perD));
            }
            else
            {
                foreach (Sample s in TrainingData.Load(dataDir, Split.Validation, d, perD))
                {
                    samples.Add(LabeledSample.FromGameEnd(s));
                }
            }
        }

        if (samples.Count > count)
        {
            samples = samples.Take(count).ToList();
        }

        Console.WriteLine($"crosscheck-a1: comparing {samples.Count:N0} positions (d16..d50) + {sibRootsCount:N0} sibling roots at depth {midDepth} / exact <= {exactEmpties}e across Stello, Egaroucid C++, and Edax AVX...");
        var clock = Stopwatch.StartNew();

        double[] stelloDiscs = new double[samples.Count];
        double[] edaxDiscs = new double[samples.Count];
        double[] egDiscs = new double[samples.Count];
        bool[] isExactBucket = new bool[samples.Count];

        // 1. Stello Phase 5 clang-release engine.
        Parallel.For(0, samples.Count, new ParallelOptions { MaxDegreeOfParallelism = workers },
            () => new SearchEngine(20, SearchOptions.Default),
            (i, loopState, engine) =>
            {
                LabeledSample s = samples[i];
                (short sc, LabeledKind kind, _, _, _) = LabeledData.EvaluatePosition(engine, s.Own, s.Opponent, midDepth, midDepth, exactEmpties);
                stelloDiscs[i] = sc / 100.0;
                isExactBucket[i] = (64 - s.Discs) <= exactEmpties || kind == LabeledKind.ExactEndgame;
                return engine;
            },
            _ => { });
        Console.WriteLine($"  crosscheck Stello finished ({clock.Elapsed:h\\:mm\\:ss}).");

        // 2. Native Egaroucid C++ runner (exact bits reversed a1=63).
        Parallel.For(0, samples.Count, new ParallelOptions { MaxDegreeOfParallelism = workers },
            () => new EgaroucidDriver(egaroucidRunner, egaroucidRes, 20),
            (i, _, driver) =>
            {
                LabeledSample s = samples[i];
                egDiscs[i] = driver.EvaluateScore(s.Own, s.Opponent, midDepth, exactEmpties);
                return driver;
            },
            driver => driver.Dispose());
        Console.WriteLine($"  crosscheck Egaroucid C++ finished ({clock.Elapsed:h\\:mm\\:ss}).");

        // 3. Native Edax AVX (-xboard).
        Parallel.For(0, samples.Count, new ParallelOptions { MaxDegreeOfParallelism = workers },
            () => new EdaxDriver(edaxExe, edaxEval, 20),
            (i, _, driver) =>
            {
                LabeledSample s = samples[i];
                edaxDiscs[i] = driver.EvaluateScore(s.Own, s.Opponent, midDepth, exactEmpties);
                return driver;
            },
            driver => driver.Dispose());
        Console.WriteLine($"  crosscheck Edax AVX finished ({clock.Elapsed:h\\:mm\\:ss}).");

        var md = new StringBuilder();
        md.AppendLine($"### Track A1 Independent Teacher Cross-Check ({samples.Count:N0} positions, d16..d50)");
        md.AppendLine();
        md.AppendLine("| Comparison | Scope | N | MAE (discs) | Signed Bias (A - B) | Exact Discrepancies | Close (|y|<=12) MAE | Blowout (>12) MAE |");
        md.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|");

        AppendCrossStats(md, "Stello vs Edax AVX", samples.Count, stelloDiscs, edaxDiscs, isExactBucket);
        AppendCrossStats(md, "Stello vs Egaroucid C++", samples.Count, stelloDiscs, egDiscs, isExactBucket);
        AppendCrossStats(md, "Edax AVX vs Egaroucid C++", samples.Count, edaxDiscs, egDiscs, isExactBucket);

        // Sibling pairwise rank agreement on Validation sibling shards (preferring strictly Split.Validation).
        if (sibRootsCount > 0)
        {
            var valSibGroups = new List<SiblingGroup>();
            int sibPerD = Math.Max(1, (sibRootsCount + targetDiscs.Length - 1) / targetDiscs.Length);
            foreach (int d in targetDiscs)
            {
                valSibGroups.AddRange(LabeledData.ReadAllSibShards(a1Dir, "sib", Split.Validation, d, sibPerD));
            }

            if (valSibGroups.Count > 0)
            {
                var sampledGroups = valSibGroups.Take(sibRootsCount).ToList();
                MeasureTeacherRankAgreement(md, sampledGroups, midDepth, exactEmpties, workers, edaxExe, edaxEval, egaroucidRunner, egaroucidRes);
            }
            else
            {
                string sibPath = Path.Combine(a1Dir, "test-regret-v6.sib");
                if (File.Exists(sibPath))
                {
                    List<SiblingGroup> allGroups = SiblingGroup.ReadAll(sibPath);
                    int takeGroups = Math.Min(sibRootsCount, allGroups.Count);
                    var step = Math.Max(1, allGroups.Count / takeGroups);
                    var sampledGroups = allGroups.Where((_, idx) => idx % step == 0).Take(takeGroups).ToList();
                    MeasureTeacherRankAgreement(md, sampledGroups, midDepth, exactEmpties, workers, edaxExe, edaxEval, egaroucidRunner, egaroucidRes);
                }
            }
        }

        // Split leakage assertion check alongside cross-check!
        md.AppendLine();
        VerifySplitDisjointness(dataDir, a1Dir, md);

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
        options.Allow("data", "a1-dir", "check-mpc", "strict");
        string dataDir = options.Text("data") ?? Path.Combine(TrainerProgram.RepositoryFolder(), "Training data", "stello-bin-v6");
        string a1Dir = options.Text("a1-dir") ?? Path.Combine(TrainerProgram.RepositoryFolder(), "Training data", "stello-a1-v6");
        bool checkMpc = !(options.Text("check-mpc") ?? "on").Equals("off", StringComparison.OrdinalIgnoreCase);
        bool strict = !(options.Text("strict") ?? "on").Equals("off", StringComparison.OrdinalIgnoreCase);
        VerifySplitDisjointness(dataDir, a1Dir, md: null, checkMpc: checkMpc, throwOnOverlap: strict);
        return 0;
    }

    public static void VerifySplitDisjointness(
        string stage0Dir,
        string a1Dir,
        StringBuilder? md = null,
        bool checkMpc = true,
        bool throwOnOverlap = true)
    {
        long testOverlapTotal = 0;
        long mpcOverlapTotal = 0;
        long totalChecked = 0;
        for (int d = TrainingData.MinDiscs; d <= TrainingData.MaxDiscs; d++)
        {
            HashSet<ulong>? testSet = LoadCanonicalHashSet(stage0Dir, Split.Test, d);
            HashSet<ulong>? mpcSet = checkMpc ? LoadCanonicalHashSet(stage0Dir, Split.Mpc, d) : null;
            bool hasTest = testSet is { Count: > 0 };
            bool hasMpc = mpcSet is { Count: > 0 };
            if (!hasTest && !hasMpc)
            {
                continue;
            }

            foreach (Split sp in (Split[])[Split.Train, Split.Validation])
            {
                foreach (string prefix in (string[])["old", "new", "self"])
                {
                    foreach (string p in LabeledData.FindLabPaths(a1Dir, prefix, sp, d))
                    {
                        LabeledSample[] arr = LabeledData.ReadSamples(p);
                        totalChecked += arr.Length;
                        foreach (LabeledSample s in arr)
                        {
                            ulong h = TrainingData.CanonicalBoardHash(s.Own, s.Opponent);
                            if (hasTest && testSet!.Contains(h))
                            {
                                testOverlapTotal++;
                            }

                            if (hasMpc && mpcSet!.Contains(h))
                            {
                                mpcOverlapTotal++;
                            }
                        }
                    }
                }

                foreach (string sibP in LabeledData.FindSibPaths(a1Dir, "sib", sp, d))
                {
                    foreach (SiblingGroup g in SiblingGroup.ReadAll(sibP))
                    {
                        foreach (LabeledSample c in g.Children)
                        {
                            totalChecked++;
                            ulong h = TrainingData.CanonicalBoardHash(c.Own, c.Opponent);
                            if (hasTest && testSet!.Contains(h))
                            {
                                testOverlapTotal++;
                            }

                            if (hasMpc && mpcSet!.Contains(h))
                            {
                                mpcOverlapTotal++;
                            }
                        }
                    }
                }
            }
        }

        string line = checkMpc
            ? $"Split disjointness check: {testOverlapTotal:N0} Split.Test and {mpcOverlapTotal:N0} Split.Mpc D4-canonical overlaps across {totalChecked:N0} Train/Validation samples."
            : $"Split disjointness check: {testOverlapTotal:N0} D4-canonical overlaps with Stage-0 Split.Test across {totalChecked:N0} Train/Validation samples.";
        Console.WriteLine(line);
        md?.AppendLine(line);
        if (throwOnOverlap && (testOverlapTotal > 0 || (checkMpc && mpcOverlapTotal > 0)))
        {
            throw new InvalidOperationException(line);
        }
    }

    private sealed record RootCandidate(ulong Own, ulong Opp, LabeledSource Source);
    private sealed record SibCandidate(ulong Own, ulong Opp, bool IsBook);

    private static void PlayOneSelfPlayGame(
        SearchEngine engine,
        Random rng,
        int gameIdx,
        int playDepth,
        int minDiscs,
        int maxDiscs,
        int rootsPerGame,
        int sibsPerGame,
        List<(int SplitIdx, int Discs, ulong CanonicalHash, RootCandidate Candidate)> outRoots,
        List<(int SplitIdx, int Discs, ulong CanonicalHash, SibCandidate Candidate)> outSibs,
        HashSet<ulong>[] excludedHashes,
        double randomRate = 0.15,
        double top2Rate = 0.0)
    {
        Board board = Board.Initial;
        Player toMove = Player.Black;

        // Diverse initial random plies (0..12) so every game explores fresh regions.
        int randomPlies = (gameIdx % 7) * 2;
        var pathBoards = new List<(ulong Own, ulong Opp, int Discs, bool ForcedPass)>(62);
        ulong famOwn = board.Discs(Player.Black);
        ulong famOpp = board.Discs(Player.White);
        bool famCaptured = false;

        for (int ply = 0; !board.IsGameOver && ply < 64; ply++)
        {
            bool forcedPass = false;
            if (!board.HasLegalMove(toMove))
            {
                toMove = toMove.Opponent();
                forcedPass = true;
            }

            ulong own = board.Discs(toMove);
            ulong opp = board.Discs(toMove.Opponent());
            int discs = board.Count(Player.Black) + board.Count(Player.White);
            pathBoards.Add((own, opp, discs, forcedPass));

            if (!famCaptured && ply >= 8)
            {
                famOwn = own;
                famOpp = opp;
                famCaptured = true;
            }

            ulong legal = board.LegalMoves(toMove);
            int moveCount = BitOperations.PopCount(legal);
            Square chosen;
            double roll = rng.NextDouble();
            if (ply < randomPlies || moveCount == 1 || roll < randomRate)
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
        }

        if (!famCaptured && pathBoards.Count > 0)
        {
            (famOwn, famOpp, _, _) = pathBoards[^1];
        }

        Split split = TrainingData.SplitOfV6(TrainingData.CanonicalBoardHash(famOwn, famOpp));
        if (split is not (Split.Train or Split.Validation))
        {
            return;
        }

        int splitIdx = split == Split.Train ? 0 : 1;

        // Always keep every forced-pass position encountered, plus ~rootsPerGame stratified plies across early/mid/end,
        // and up to sibsPerGame distinct uniformly chosen sibling roots across the game so every disc count gets dense coverage.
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
            (ulong own, ulong opp, int discs, bool forcedPass) = pathBoards[i];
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

            ulong ch = TrainingData.CanonicalBoardHash(own, opp);
            if (excludedHashes[discs].Contains(ch))
            {
                continue;
            }

            if (takeRoot)
            {
                outRoots.Add((splitIdx, discs, ch, new RootCandidate(own, opp, forcedPass ? LabeledSource.ForcedPass : LabeledSource.SelfPlayRoot)));
            }

            if (takeSib)
            {
                ulong legal = Bitboards.LegalMoves(own, opp);
                if (BitOperations.PopCount(legal) >= 2 && !AnyChildInTest(own, opp, legal, excludedHashes[discs + 1]))
                {
                    outSibs.Add((splitIdx, discs, ch, new SibCandidate(own, opp, IsBook: false)));
                }
            }
        }
    }

    private static bool AnyChildInTest(ulong own, ulong opp, ulong legal, HashSet<ulong> childTestSet)
    {
        if (childTestSet.Count == 0)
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
            if (childTestSet.Contains(TrainingData.CanonicalBoardHash(cOwn, cOpp)))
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

    private static HashSet<ulong>? LoadCanonicalHashSet(string dir, Split split, int d)
    {
        string path = Path.Combine(dir, TrainingData.FileName(split, d));
        if (!File.Exists(path))
        {
            return null;
        }

        Sample[] arr = TrainingData.Load(dir, split, d);
        var set = new HashSet<ulong>(arr.Length);
        foreach (Sample s in arr)
        {
            set.Add(TrainingData.CanonicalBoardHash(s.Own, s.Opponent));
        }

        return set;
    }

    private static List<(ulong Own, ulong Opp, Split? ForcedSplit, LabeledSource Source)> LoadOpeningSeeds(HashSet<ulong>[] testHashes)
    {
        var seeds = new List<(ulong, ulong, Split?, LabeledSource)>();
        var seen = new HashSet<ulong>();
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
                    ulong ch = TrainingData.CanonicalBoardHash(own, opp);
                    if (!testHashes[d].Contains(ch) && seen.Add(ch))
                    {
                        Split split = TrainingData.SplitOfV6(TrainingData.CanonicalBoardHash(famOwn, famOpp));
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
                    ulong ch = TrainingData.CanonicalBoardHash(own, opp);
                    if (!testHashes[d].Contains(ch) && seen.Add(ch))
                    {
                        Split split = TrainingData.SplitOfV6(TrainingData.CanonicalBoardHash(famOwn, famOpp));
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
        string egRes)
    {
        int totalPairs = 0, stVsEdax = 0, stVsEg = 0, edaxVsEg = 0;
        object gate = new();

        Parallel.For(0, groups.Count, new ParallelOptions { MaxDegreeOfParallelism = workers },
            () => (new SearchEngine(18, SearchOptions.Default), new EdaxDriver(edaxExe, edaxEval, 18), new EgaroucidDriver(egRunner, egRes, 18)),
            (gi, loopState, state) =>
            {
                (SearchEngine st, EdaxDriver edax, EgaroucidDriver eg) = state;
                LabeledSample[] ch = groups[gi].Children;
                double[] stS = new double[ch.Length];
                double[] edS = new double[ch.Length];
                double[] egS = new double[ch.Length];

                for (int j = 0; j < ch.Length; j++)
                {
                    (short sc, _, _, _, _) = LabeledData.EvaluatePosition(st, ch[j].Own, ch[j].Opponent, midDepth, midDepth, exactEmpties);
                    stS[j] = -sc / 100.0;
                    edS[j] = -edax.EvaluateScore(ch[j].Own, ch[j].Opponent, midDepth, exactEmpties);
                    egS[j] = -eg.EvaluateScore(ch[j].Own, ch[j].Opponent, midDepth, exactEmpties);
                }

                int lp = 0, l1 = 0, l2 = 0, l3 = 0;
                for (int a = 0; a < ch.Length; a++)
                {
                    for (int b = a + 1; b < ch.Length; b++)
                    {
                        if (Math.Abs(edS[a] - edS[b]) < 1.0 && Math.Abs(egS[a] - egS[b]) < 1.0)
                        {
                            continue;
                        }

                        lp++;
                        bool oSt = stS[a] > stS[b];
                        bool oEd = edS[a] > edS[b];
                        bool oEg = egS[a] > egS[b];
                        if (oSt == oEd) l1++;
                        if (oSt == oEg) l2++;
                        if (oEd == oEg) l3++;
                    }
                }

                lock (gate)
                {
                    totalPairs += lp;
                    stVsEdax += l1;
                    stVsEg += l2;
                    edaxVsEg += l3;
                }

                return state;
            },
            state =>
            {
                state.Item2.Dispose();
                state.Item3.Dispose();
            });

        if (totalPairs > 0)
        {
            md.AppendLine();
            md.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"Sibling pairwise rank agreement ({groups.Count:N0} roots, {totalPairs:N0} non-tied pairs, gap >= 1.0): " +
                $"Stello vs Edax = {100.0 * stVsEdax / totalPairs:0.00} %, Stello vs Egaroucid = {100.0 * stVsEg / totalPairs:0.00} %, Edax vs Egaroucid = {100.0 * edaxVsEg / totalPairs:0.00} %."));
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
            OperatingSystem.IsWindows() ? "egaroucid-runner.exe" : "egaroucid-runner");
        return File.Exists(p) ? p : null;
    }

    private static string? FindEgaroucidResources()
    {
        string p = Path.Combine(TrainerProgram.RepositoryFolder(), "Egaroucid-main", "bin", "resources");
        return Directory.Exists(p) ? p : null;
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
            _proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start egaroucid-runner.");
            _proc.BeginErrorReadLine();
            _proc.StandardInput.WriteLine(string.Create(CultureInfo.InvariantCulture, $"init 1 {hashBits} {resDir}"));
            _proc.StandardInput.Flush();
            string? ready = _proc.StandardOutput.ReadLine();
            if (ready?.Trim() != "ready")
            {
                throw new InvalidOperationException($"egaroucid-runner init failed: {ready}");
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
                string? line = _proc.StandardOutput.ReadLine() ?? throw new InvalidOperationException("egaroucid-runner EOF");
                string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i + 1 < parts.Length; i++)
                {
                    if (parts[i] == "score" && double.TryParse(parts[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out double sc))
                    {
                        return sc * sign;
                    }
                }

                throw new InvalidOperationException($"Unexpected egaroucid-runner line: {line}");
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
