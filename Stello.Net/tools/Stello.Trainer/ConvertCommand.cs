using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Stello.BookTool;
using Stello.Engine;

namespace Stello.Trainer;

/// <summary>
/// convert: Egaroucid's training data (text) to <see cref="TrainingData"/> files. Two sources:
/// <list type="bullet">
/// <item><c>0001</c>: positions with the final score (or, up to 15 discs, a searched score), all kept (excluded when <c>--include-0001 off</c>).</item>
/// <item><c>v0002</c>: game records whose first N moves (the folder name) are random. The positions after the random
/// moves are kept, each with the game's final score, thinned so that each number of discs has about
/// <c>--cap</c> positions.</item>
/// </list>
/// Games (and, in 0001, lines) are split into training, validation and test by a hash or explicit family manifest,
/// so the output does not depend on the number of workers.
/// </summary>
internal static class ConvertCommand
{
    private const string Source1 = "Egaroucid_Train_Data/0001_egaroucid_7_5_1_lv17";
    private static readonly string[] Source2 =
    [
        "Egaroucid_Train_Data_v0002_0/0002_egaroucid_7_8_0_edax_4_5_5_lv11_0",
        "Egaroucid_Train_Data_v0002_1/0002_egaroucid_7_8_0_edax_4_5_5_lv11_1",
    ];

    private const int GamesPerFolder = 1_000_000;

    private static readonly string[] StreamOrder =
        ["train", "validation", "val_dev_exact", "val_dev_play", "test", "mpc"];

    public static int Run(Options options)
    {
        options.Allow("data", "out", "cap", "workers", "max-files", "split-mode", "family-manifest", "include-0001", "scrub-holdouts");
        string data = options.Text("data") ?? Path.Combine(TrainerProgram.RepositoryFolder(), "Training data");
        string output = options.Text("out") ?? TrainingData.DefaultFolder();
        int cap = options.Number("cap", 10_000_000, 1000, 100_000_000);
        int workers = options.Number("workers", Environment.ProcessorCount, 1, 256);
        int maxFiles = options.Number("max-files", int.MaxValue, 1, int.MaxValue);
        string splitMode = options.Text("split-mode") ?? "legacy";
        bool v6Split = splitMode switch
        {
            "legacy" => false,
            "v6" => true,
            _ => throw new ArgumentException("--split-mode must be legacy or v6."),
        };
        string? familyManifestPath = options.Text("family-manifest");
        FamilyPartitionManifest? familyManifest = familyManifestPath is not null
            ? FamilyPartitionManifest.Load(familyManifestPath, requireComplete: true)
            : null;
        string? include0001Arg = options.Text("include-0001");
        bool include0001 = include0001Arg is null
            ? familyManifest is null
            : include0001Arg.ToLowerInvariant() switch
            {
                "on" => true,
                "off" => false,
                _ => throw new ArgumentException("--include-0001 must be on or off."),
            };
        if (familyManifest is not null && include0001)
        {
            throw new ArgumentException("0001 standalone positions lack ply-8 family transcripts and cannot be used with --family-manifest (set --include-0001 off).");
        }

        string? scrubArg = options.Text("scrub-holdouts");
        bool scrubHoldouts = scrubArg is null
            ? familyManifest is not null
            : scrubArg.ToLowerInvariant() switch
            {
                "on" => true,
                "off" => false,
                _ => throw new ArgumentException("--scrub-holdouts must be on or off."),
            };

        List<Job> jobs = FindJobs(data, maxFiles, include0001);
        if (jobs.Count == 0)
        {
            throw new ArgumentException($"No training data found in {data} (give the folder with --data).");
        }

        Directory.CreateDirectory(output);
        bool writeProv = familyManifest is not null;
        ulong configHash = Provenance.ComputeConfigHash($"convert|split={splitMode}|cap={cap}|include0001={include0001}|manifest={familyManifest?.Sha256Hex ?? "none"}");
        Console.WriteLine($"convert: {jobs.Count:N0} files from {data} to {output}, about {cap:N0} game positions per number of discs, split-mode {splitMode}, include-0001={include0001}, manifest={(familyManifest is null ? "none" : Path.GetFileName(familyManifestPath!))}, {workers} workers.");

        var writers = new Dictionary<(string Prefix, int Discs), BufferedStream>();
        var provWriters = new Dictionary<(string Prefix, int Discs), BufferedStream>();
        var counts = new Dictionary<(string Prefix, int Discs), long>();
        var roleGames = new long[Enum.GetValues<FamilyRole>().Length];
        var roleDroppedPositions = new long[Enum.GetValues<FamilyRole>().Length];
        var distinctFamsByStream = new Dictionary<string, HashSet<BoardKey>>(StringComparer.Ordinal);
        foreach (string s in StreamOrder)
        {
            distinctFamsByStream[s] = [];
        }

        var clock = Stopwatch.StartNew();
        long games = 0;
        long skipped = 0;
        long totalWritten = 0;
        try
        {
            for (int start = 0; start < jobs.Count; start += workers)
            {
                Job[] batch = jobs.Skip(start).Take(workers).ToArray();
                var results = new Result[batch.Length];
                Parallel.For(0, batch.Length, new ParallelOptions { MaxDegreeOfParallelism = workers },
                    i => results[i] = batch[i].RandomMoves < 0
                        ? ReadPositions(batch[i], v6Split)
                        : ReadGames(batch[i], cap, v6Split, familyManifest, configHash));

                // Written in the order of the files, so the output is the same for any number of workers.
                var buffer = new byte[Sample.Bytes];
                var provBuf = new byte[ProvenanceRecord.Bytes];
                foreach (Result result in results)
                {
                    games += result.Games;
                    skipped += result.Skipped;
                    if (result.RoleGames is not null)
                    {
                        for (int r = 0; r < roleGames.Length; r++)
                        {
                            roleGames[r] += result.RoleGames[r];
                            roleDroppedPositions[r] += result.RoleDroppedPositions![r];
                        }
                    }

                    foreach (EmittedRow item in result.Samples)
                    {
                        int discs = item.Sample.Discs;
                        var key = (item.Prefix, discs);
                        if (!writers.TryGetValue(key, out BufferedStream? writer))
                        {
                            string dataPath = Path.Combine(output, $"{item.Prefix}-d{discs:00}.bin");
                            writer = new BufferedStream(File.Create(dataPath), 1 << 20);
                            writers.Add(key, writer);
                            if (writeProv)
                            {
                                provWriters.Add(key, new BufferedStream(File.Create(ProvenanceRecord.SidecarPath(dataPath)), 1 << 20));
                            }
                        }

                        item.Sample.Write(buffer);
                        writer.Write(buffer);
                        if (writeProv)
                        {
                            item.Prov.Write(provBuf);
                            provWriters[key].Write(provBuf);
                            distinctFamsByStream[item.Prefix].Add(item.Prov.FamilyKey);
                        }

                        counts[key] = counts.TryGetValue(key, out long c) ? c + 1 : 1;
                        totalWritten++;
                    }
                }

                Console.WriteLine($"  {Math.Min(start + workers, jobs.Count):N0}/{jobs.Count:N0} files, {games:N0} games, " +
                    $"{totalWritten:N0} positions, {clock.Elapsed:h\\:mm\\:ss}");
            }
        }
        finally
        {
            foreach (BufferedStream writer in writers.Values)
            {
                writer.Dispose();
            }

            foreach (BufferedStream pw in provWriters.Values)
            {
                pw.Dispose();
            }
        }

        Dictionary<string, long>? scrubbedRows = null;
        if (scrubHoldouts)
        {
            scrubbedRows = ScrubHoldouts(output, writeProv, workers, counts, distinctFamsByStream);
        }

        string manifest = WriteManifests(output, counts, jobs.Count, games, skipped, cap, include0001, familyManifest, roleGames, roleDroppedPositions, distinctFamsByStream, scrubbedRows);
        Console.WriteLine(manifest);
        return 0;
    }

    internal static Dictionary<string, long> ScrubHoldouts(
        string output,
        bool hasProv,
        int workers,
        Dictionary<(string Prefix, int Discs), long> counts,
        Dictionary<string, HashSet<BoardKey>> distinctFamsByStream)
    {
        var clock = Stopwatch.StartNew();
        var scrubbedTotals = new Dictionary<string, long>(StringComparer.Ordinal)
        {
            ["val_dev_exact"] = 0,
            ["val_dev_play"] = 0,
            ["validation"] = 0,
            ["train"] = 0,
        };
        object gate = new();

        if (hasProv)
        {
            foreach (string p in (string[])["val_dev_exact", "val_dev_play", "validation", "train"])
            {
                if (distinctFamsByStream.TryGetValue(p, out HashSet<BoardKey>? famSet))
                {
                    famSet.Clear();
                }
            }
        }

        static HashSet<BoardKey> LoadStreamBoardKeys(string outputDir, string prefix, int discs)
        {
            string binPath = Path.Combine(outputDir, $"{prefix}-d{discs:00}.bin");
            var set = new HashSet<BoardKey>();
            if (!File.Exists(binPath))
            {
                return set;
            }

            using var stream = new BufferedStream(File.OpenRead(binPath), 1 << 20);
            Span<byte> buf = stackalloc byte[Sample.Bytes];
            while (true)
            {
                int read = ReadExactlyOrZero(stream, buf);
                if (read == 0) break;
                Sample s = Sample.Read(buf);
                set.Add(BoardKey.Of(s.Own, s.Opponent));
            }

            return set;
        }

        static int ReadExactlyOrZero(Stream stream, Span<byte> buffer)
        {
            int total = 0;
            while (total < buffer.Length)
            {
                int n = stream.Read(buffer[total..]);
                if (n == 0)
                {
                    if (total == 0) return 0;
                    throw new EndOfStreamException($"Unexpected EOF after {total}/{buffer.Length} bytes.");
                }

                total += n;
            }

            return total;
        }

        static (long Kept, long Removed, HashSet<BoardKey> SurvivingFams, HashSet<BoardKey> SurvivingBoards) ScrubOneStream(
            string outputDir,
            string prefix,
            int discs,
            bool hasProvSidecar,
            HashSet<BoardKey> forbidden,
            bool collectBoards)
        {
            string binPath = Path.Combine(outputDir, $"{prefix}-d{discs:00}.bin");
            var survivingFams = new HashSet<BoardKey>();
            var survivingBoards = new HashSet<BoardKey>();
            if (!File.Exists(binPath))
            {
                return (0, 0, survivingFams, survivingBoards);
            }

            string provPath = ProvenanceRecord.SidecarPath(binPath);
            string tmpBin = binPath + ".scrub.tmp";
            string tmpProv = provPath + ".scrub.tmp";
            long kept = 0;
            long removed = 0;

            using (var inBin = new BufferedStream(File.OpenRead(binPath), 1 << 20))
            using (var outBin = new BufferedStream(File.Create(tmpBin), 1 << 20))
            using (BufferedStream? inProv = hasProvSidecar ? new BufferedStream(File.OpenRead(provPath), 1 << 20) : null)
            using (BufferedStream? outProv = hasProvSidecar ? new BufferedStream(File.Create(tmpProv), 1 << 20) : null)
            {
                Span<byte> sBuf = stackalloc byte[Sample.Bytes];
                Span<byte> pBuf = stackalloc byte[ProvenanceRecord.Bytes];
                while (true)
                {
                    int r = ReadExactlyOrZero(inBin, sBuf);
                    if (r == 0) break;
                    if (inProv is not null)
                    {
                        int pr = ReadExactlyOrZero(inProv, pBuf);
                        if (pr == 0)
                        {
                            throw new InvalidDataException($"Provenance sidecar shorter than data file: {provPath}");
                        }
                    }

                    Sample s = Sample.Read(sBuf);
                    BoardKey bk = BoardKey.Of(s.Own, s.Opponent);
                    if (forbidden.Contains(bk))
                    {
                        removed++;
                        continue;
                    }

                    outBin.Write(sBuf);
                    if (outProv is not null)
                    {
                        outProv.Write(pBuf);
                        ProvenanceRecord prec = ProvenanceRecord.Read(pBuf);
                        survivingFams.Add(prec.FamilyKey);
                    }

                    if (collectBoards)
                    {
                        survivingBoards.Add(bk);
                    }

                    kept++;
                }

                if (inProv is not null && ReadExactlyOrZero(inProv, pBuf) != 0)
                {
                    throw new InvalidDataException($"Provenance sidecar longer than data file: {provPath}");
                }
            }

            File.Move(tmpBin, binPath, overwrite: true);
            if (hasProvSidecar)
            {
                File.Move(tmpProv, provPath, overwrite: true);
            }

            return (kept, removed, survivingFams, survivingBoards);
        }

        int par = Math.Clamp(workers, 1, 4);
        Parallel.For(TrainingData.MinDiscs, TrainingData.MaxDiscs + 1, new ParallelOptions { MaxDegreeOfParallelism = par }, d =>
        {
            HashSet<BoardKey> holdout = LoadStreamBoardKeys(output, "test", d);
            holdout.UnionWith(LoadStreamBoardKeys(output, "mpc", d));

            // 1. Scrub val_dev_exact & val_dev_play against test + mpc; add surviving boards to holdout.
            var devBoards = new HashSet<BoardKey>();
            foreach (string devPrefix in (string[])["val_dev_exact", "val_dev_play"])
            {
                var (kept, removed, fams, boards) = ScrubOneStream(output, devPrefix, d, hasProv, holdout, collectBoards: true);
                devBoards.UnionWith(boards);
                lock (gate)
                {
                    if (counts.ContainsKey((devPrefix, d)) || kept > 0) counts[(devPrefix, d)] = kept;
                    scrubbedTotals[devPrefix] += removed;
                    if (hasProv && distinctFamsByStream.TryGetValue(devPrefix, out HashSet<BoardKey>? dst)) dst.UnionWith(fams);
                }
            }

            holdout.UnionWith(devBoards);

            // 2. Scrub validation against test + mpc + val_dev_*; add surviving boards to holdout.
            var (valKept, valRemoved, valFams, valBoards) = ScrubOneStream(output, "validation", d, hasProv, holdout, collectBoards: true);
            lock (gate)
            {
                if (counts.ContainsKey(("validation", d)) || valKept > 0) counts[("validation", d)] = valKept;
                scrubbedTotals["validation"] += valRemoved;
                if (hasProv && distinctFamsByStream.TryGetValue("validation", out HashSet<BoardKey>? dst)) dst.UnionWith(valFams);
            }

            holdout.UnionWith(valBoards);

            // 3. Scrub train against test + mpc + val_dev_* + validation.
            var (trKept, trRemoved, trFams, _) = ScrubOneStream(output, "train", d, hasProv, holdout, collectBoards: false);
            lock (gate)
            {
                if (counts.ContainsKey(("train", d)) || trKept > 0) counts[("train", d)] = trKept;
                scrubbedTotals["train"] += trRemoved;
                if (hasProv && distinctFamsByStream.TryGetValue("train", out HashSet<BoardKey>? dst)) dst.UnionWith(trFams);
            }
        });

        string summary = string.Join(", ", scrubbedTotals.Select(kv => $"{kv.Key}={kv.Value:N0}"));
        Console.WriteLine($"convert scrub-holdouts done in {clock.Elapsed:m\\:ss}: removed {summary}.");
        return scrubbedTotals;
    }

    private readonly record struct EmittedRow(string Prefix, Sample Sample, ProvenanceRecord Prov);

    /// <param name="RandomMoves">The number of random opening moves of a game file, or −1 for a file of positions.</param>
    private sealed record Job(string Path, int FileId, int RandomMoves);

    private sealed record Result(List<EmittedRow> Samples, long Games, long Skipped, long[]? RoleGames = null, long[]? RoleDroppedPositions = null);

    private static List<Job> FindJobs(string data, int maxFiles, bool include0001)
    {
        var jobs = new List<Job>();
        if (include0001)
        {
            string folder1 = Path.Combine(data, Source1);
            if (Directory.Exists(folder1))
            {
                jobs.AddRange(Directory.GetFiles(folder1, "*.txt").Order(StringComparer.Ordinal).Take(maxFiles)
                    .Select(path => new Job(path, 0, -1)));
            }
        }

        foreach (string source in Source2)
        {
            string folder = Path.Combine(data, source);
            if (!Directory.Exists(folder))
            {
                continue;
            }

            foreach (string moveFolder in Directory.GetDirectories(folder)
                .Where(d => int.TryParse(Path.GetFileName(d), CultureInfo.InvariantCulture, out _))
                .OrderBy(d => int.Parse(Path.GetFileName(d), CultureInfo.InvariantCulture)))
            {
                int randomMoves = int.Parse(Path.GetFileName(moveFolder), CultureInfo.InvariantCulture);
                jobs.AddRange(Directory.GetFiles(moveFolder, "*.txt").Order(StringComparer.Ordinal).Take(maxFiles)
                    .Select(path => new Job(path, 0, randomMoves)));
            }
        }

        return jobs.Select((job, i) => job with { FileId = i + 1 }).ToList();
    }

    /// <summary>Lines of 64 squares a1, b1, … h8 (X = side to move, O = opponent, - = empty), a space and the score.</summary>
    private static Result ReadPositions(Job job, bool v6Split)
    {
        var samples = new List<EmittedRow>();
        long skipped = 0;
        long line = 0;
        foreach (string text in File.ReadLines(job.Path))
        {
            line++;
            if (text.Length < 66 || text[64] != ' '
                || !int.TryParse(text.AsSpan(65), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int score)
                || score is < -64 or > 64)
            {
                skipped++;
                continue;
            }

            ulong own = 0;
            ulong opponent = 0;
            for (int square = 0; square < 64; square++)
            {
                switch (text[square])
                {
                    case 'X':
                        own |= 1UL << square;
                        break;
                    case 'O':
                        opponent |= 1UL << square;
                        break;
                }
            }

            Split split = v6Split
                ? TrainingData.SplitOfV6(TrainingData.CanonicalBoardHash(own, opponent))
                : TrainingData.SplitOf(TrainingData.Hash((ulong)job.FileId, (ulong)line));
            samples.Add(new EmittedRow(split.ToString().ToLowerInvariant(), new Sample(own, opponent, (sbyte)score), default));
        }

        return new Result(samples, 0, skipped);
    }

    private static (string? Prefix, Split Split) RouteRole(FamilyRole role) => role switch
    {
        FamilyRole.TrainCore => ("train", Split.Train),
        FamilyRole.ValEarlyStop => ("validation", Split.Validation),
        FamilyRole.ValDevExact => ("val_dev_exact", Split.Validation),
        FamilyRole.ValDevPlay => ("val_dev_play", Split.Validation),
        FamilyRole.TestSealed => ("test", Split.Test),
        FamilyRole.MpcExposed or FamilyRole.MpcSp05Confirm or FamilyRole.MpcSp06Confirm or FamilyRole.Mpc05bConfirm => ("mpc", Split.Mpc),
        _ => (null, Split.Train), // Drop Res*, TrainExclBook, ValExclBook
    };

    /// <summary>Game records such as <c>f5d6c3…</c>, one per line, replayed with passes where needed.</summary>
    private static Result ReadGames(Job job, int cap, bool v6Split, FamilyPartitionManifest? manifest, ulong configHash)
    {
        const int familyPly = 8;
        var samples = new List<EmittedRow>();
        var positions = new List<(ulong Own, ulong Opponent, Player ToMove, byte PassFlags)>(60);
        long[]? roleGames = manifest is not null ? new long[Enum.GetValues<FamilyRole>().Length] : null;
        long[]? roleDropped = manifest is not null ? new long[Enum.GetValues<FamilyRole>().Length] : null;
        long games = 0;
        long skipped = 0;
        long gameIndex = 0;
        foreach (string text in File.ReadLines(job.Path))
        {
            gameIndex++;
            string record = text.Trim();
            if (record.Length == 0)
            {
                continue;
            }

            positions.Clear();
            Board board = Board.Initial;
            Player toMove = Player.Black;
            ulong famOwn = board.Discs(Player.Black);
            ulong famOpp = board.Discs(Player.White);
            bool famCaptured = false;
            bool passOccurredBeforeFam = false;
            bool valid = record.Length % 2 == 0;
            for (int ply = 0; valid && ply < record.Length / 2; ply++)
            {
                bool forcedPass = false;
                if (!board.HasLegalMove(toMove))
                {
                    toMove = toMove.Opponent();
                    forcedPass = true;
                    if (!famCaptured)
                    {
                        passOccurredBeforeFam = true;
                    }
                }

                if (!Square.TryParse(record.Substring(2 * ply, 2).ToLowerInvariant(), out Square? square) || !board.IsLegal(toMove, square.Value))
                {
                    valid = false;
                    break;
                }

                if (ply >= job.RandomMoves)
                {
                    byte pflags = (byte)((forcedPass ? 1 : 0) | (passOccurredBeforeFam ? 2 : 0));
                    positions.Add((board.Discs(toMove), board.Discs(toMove.Opponent()), toMove, pflags));
                }

                board = board.Play(toMove, square.Value);
                toMove = toMove.Opponent();
                if (!famCaptured && (ply + 1 >= familyPly || ply + 1 == record.Length / 2))
                {
                    famOwn = board.Discs(toMove);
                    famOpp = board.Discs(toMove.Opponent());
                    famCaptured = true;
                }
            }

            if (!valid || !board.IsGameOver)
            {
                skipped++;
                continue;
            }

            games++;
            BoardKey famKey = BoardKey.Of(famOwn, famOpp);
            string? prefix;
            Split split;
            FamilyRole role = FamilyRole.TrainCore;
            if (manifest is not null)
            {
                role = manifest.RoleOf(famKey);
                roleGames![(int)role]++;
                (prefix, split) = RouteRole(role);
                if (prefix is null)
                {
                    roleDropped![(int)role] += positions.Count;
                    continue;
                }
            }
            else
            {
                split = v6Split
                    ? TrainingData.SplitOfV6(famKey.FamilyHash)
                    : TrainingData.SplitOf(TrainingData.Hash((ulong)job.FileId, (ulong)gameIndex));
                prefix = split.ToString().ToLowerInvariant();
            }

            ulong gameId = ((ulong)(uint)job.FileId << 32) | (ulong)(uint)gameIndex;
            int black = FinalScore(board);
            uint rootIdx = 0;
            foreach ((ulong own, ulong opponent, Player player, byte pflags) in positions)
            {
                // Positions with d discs come from the folders with at most d − 4 random moves (from 8 on).
                int discs = System.Numerics.BitOperations.PopCount(own | opponent);
                double available = Math.Max(1, discs - 4 - 8 + 1) * (double)GamesPerFolder;
                double keep = Math.Min(1, cap / available);
                if (keep < 1 && TrainingData.Hash((ulong)job.FileId, (ulong)gameIndex, (ulong)discs) >= keep * ulong.MaxValue)
                {
                    continue;
                }

                var sample = new Sample(own, opponent, (sbyte)(player == Player.Black ? black : -black));
                var prov = manifest is null
                    ? default
                    : new ProvenanceRecord(
                        GameId: gameId,
                        FamMinOwn: famKey.MinOwn,
                        FamMinOpp: famKey.MinOpp,
                        TeacherConfigHash: configHash,
                        RootId: rootIdx++,
                        SamplingProb: (float)keep,
                        UncertaintyCenti: 400,
                        ChildSquare: ProvenanceRecord.RootChildSquare,
                        ActualSide: player == Player.Black ? (byte)0 : (byte)1,
                        PassFlags: pflags,
                        RequestedDepth: 0,
                        AchievedDepth: 0,
                        RoleId: (byte)role,
                        Kind: (byte)LabeledKind.GameEnd,
                        Source: (byte)LabeledSource.RelabeledEgaroucid,
                        Stage: (byte)discs,
                        SplitId: (byte)split);
                samples.Add(new EmittedRow(prefix, sample, prov));
            }
        }

        return new Result(samples, games, skipped, roleGames, roleDropped);
    }

    /// <summary>Black's discs minus White's at the end, with the empty squares given to the winner.</summary>
    private static int FinalScore(Board board)
    {
        int black = board.Count(Player.Black);
        int white = board.Count(Player.White);
        int empty = 64 - black - white;
        return black > white ? black - white + empty : black < white ? black - white - empty : 0;
    }

    private static string WriteManifests(
        string output,
        Dictionary<(string Prefix, int Discs), long> counts,
        int files,
        long games,
        long skipped,
        int cap,
        bool include0001,
        FamilyPartitionManifest? familyManifest,
        long[] roleGames,
        long[] roleDroppedPositions,
        Dictionary<string, HashSet<BoardKey>> distinctFamsByStream,
        Dictionary<string, long>? scrubbedRows)
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"# Stello training data, converted from Egaroucid's training data ({DateTime.Now:yyyy-MM-dd HH:mm}).");
        text.AppendLine("# Do not commit or redistribute: the terms of the source data forbid it.");
        text.AppendLine(CultureInfo.InvariantCulture, $"# {files:N0} files, {games:N0} games replayed, {skipped:N0} lines skipped, cap {cap:N0} per number of discs, include-0001={include0001}.");
        if (scrubbedRows is not null)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"# scrub-holdouts: {string.Join(", ", scrubbedRows.Select(kv => $"{kv.Key}={kv.Value:N0}"))}");
        }
        if (familyManifest is not null)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"# family-manifest: {familyManifest.SourcePath} (SHA-256 {familyManifest.Sha256Hex}, {familyManifest.Count:N0} ply-8 families)");
        }

        text.AppendLine("# file positions sha256");
        using var hashAll = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var jsonFiles = new List<object>();

        foreach (string prefix in StreamOrder)
        {
            for (int discs = TrainingData.MinDiscs; discs <= TrainingData.MaxDiscs; discs++)
            {
                if (!counts.TryGetValue((prefix, discs), out long count) || count == 0)
                {
                    continue;
                }

                string name = $"{prefix}-d{discs:00}.bin";
                string fullPath = Path.Combine(output, name);
                string sha = Provenance.FileSha256(fullPath).ToLowerInvariant();
                hashAll.AppendData(Convert.FromHexString(sha));
                text.AppendLine(CultureInfo.InvariantCulture, $"{name} {count} {sha}");

                string? provSha = null;
                long provCount = 0;
                if (familyManifest is not null)
                {
                    string provPath = ProvenanceRecord.SidecarPath(fullPath);
                    provCount = ProvenanceRecord.CountRecords(provPath);
                    if (provCount != count)
                    {
                        throw new InvalidDataException($"Sidecar count mismatch for {name}: data={count}, prov={provCount}.");
                    }

                    provSha = Provenance.FileSha256(provPath).ToLowerInvariant();
                }

                jsonFiles.Add(new { file = name, prefix, discs, positions = count, sha256 = sha, prov_records = provCount, prov_sha256 = provSha });
            }
        }

        string allHash = Convert.ToHexStringLower(hashAll.GetHashAndReset());
        text.AppendLine(CultureInfo.InvariantCulture, $"# all {allHash}");
        string txt = text.ToString();
        File.WriteAllText(Path.Combine(output, "manifest.txt"), txt);

        if (familyManifest is not null)
        {
            var roleSummary = new Dictionary<string, object>();
            foreach (FamilyRole role in Enum.GetValues<FamilyRole>())
            {
                roleSummary[FamilyPartitionManifest.FormatRole(role)] = new
                {
                    games = roleGames[(int)role],
                    dropped_positions = roleDroppedPositions[(int)role],
                };
            }

            var streamSummary = distinctFamsByStream.ToDictionary(
                kv => kv.Key,
                kv => (object)new
                {
                    distinct_families = kv.Value.Count,
                    positions = counts.Where(c => c.Key.Prefix == kv.Key).Sum(c => c.Value),
                });

            var jsonObj = new
            {
                created = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                files_processed = files,
                games_replayed = games,
                lines_skipped = skipped,
                cap_per_discs = cap,
                include_0001 = include0001,
                family_manifest_path = familyManifest.SourcePath,
                family_manifest_sha256 = familyManifest.Sha256Hex,
                all_data_sha256 = allHash,
                streams = streamSummary,
                scrubbed_rows = scrubbedRows,
                roles = roleSummary,
                files = jsonFiles,
            };
            File.WriteAllText(
                Path.Combine(output, "manifest.json"),
                JsonSerializer.Serialize(jsonObj, new JsonSerializerOptions { WriteIndented = true }));
        }

        return txt;
    }
}
