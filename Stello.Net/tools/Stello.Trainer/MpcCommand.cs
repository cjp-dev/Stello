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
/// mpc: the data for Multi-ProbCut. Test positions are searched without selectivity to every depth up to
/// <c>--max-depth</c>; the spread of deep minus shallow values gives the error model.
/// </summary>
internal static class MpcCommand
{
    private const int BucketDiscs = 4;
    private const int GameEnd = 32000;

    public static int Run(string[] args) => Run(Options.Parse(args));

    private static Split ResolveMpcSplit(string data, string? splitArg, int from, int to)
    {
        if (splitArg is not null)
        {
            Split explicitSplit = splitArg.ToLowerInvariant() switch
            {
                "mpc" => Split.Mpc,
                "test" => Split.Test,
                _ => throw new ArgumentException("--split must be mpc or test."),
            };
            if (explicitSplit == Split.Mpc && !HasAnyRows(data, Split.Mpc, from, to))
            {
                throw new InvalidDataException(
                    $"Split.Mpc has 0 rows in '{data}' for discs {from}..{to}. Refusing to fall back to Split.Test.");
            }

            return explicitSplit;
        }

        if (!HasAnyRows(data, Split.Mpc, from, to))
        {
            throw new InvalidDataException(
                $"Split.Mpc has 0 rows in '{data}' for discs {from}..{to}. Pass --split test explicitly if you intentionally want Split.Test.");
        }

        return Split.Mpc;
    }

    private static bool HasAnyRows(string data, Split split, int from, int to)
    {
        for (int d = from; d <= to; d++)
        {
            if (TrainingData.Count(data, split, d) > 0)
            {
                return true;
            }
        }

        return false;
    }

    private static HashSet<FamilyRole>? ParseAllowedRoles(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var set = new HashSet<FamilyRole>();
        foreach (string part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            set.Add(FamilyPartitionManifest.ParseRole(part));
        }

        return set;
    }

    private static List<Sample> LoadMpcPositions(
        string data,
        Split split,
        int from,
        int to,
        int perDiscs,
        FamilyPartitionManifest? manifest,
        HashSet<FamilyRole>? allowedRoles,
        out long totalEligible)
    {
        totalEligible = 0;
        var positions = new List<Sample>();
        bool needProv = allowedRoles is not null || manifest is not null;

        for (int discs = from; discs <= to; discs++)
        {
            string binPath = Path.Combine(data, TrainingData.FileName(split, discs));
            if (!File.Exists(binPath))
            {
                continue;
            }

            long totalInFile = TrainingData.Count(data, split, discs);
            if (totalInFile <= 0)
            {
                continue;
            }

            // When filtering by allowed roles, load all rows (up to 500k) so rare confirmation families are not missed.
            int cap = needProv ? 500_000 : 50_000;
            Sample[] raw = TrainingData.Load(data, split, discs, cap);
            ProvenanceRecord[]? prov = null;
            if (needProv)
            {
                string provPath = ProvenanceRecord.SidecarPath(binPath);
                prov = ProvenanceRecord.ReadAll(provPath);
                if (prov.Length != totalInFile)
                {
                    throw new InvalidDataException(
                        $"Provenance sidecar count mismatch for {binPath}: bin={totalInFile}, prov={prov.Length}.");
                }
            }

            var eligible = new List<Sample>();
            for (int i = 0; i < raw.Length; i++)
            {
                if (BitOperations.PopCount(Bitboards.LegalMoves(raw[i].Own, raw[i].Opponent)) < 2)
                {
                    continue;
                }

                if (prov is not null)
                {
                    FamilyRole role = prov[i].Role;
                    if (manifest is not null)
                    {
                        FamilyRole mRole = manifest.RoleOf(prov[i].FamilyKey);
                        if (mRole != role)
                        {
                            throw new InvalidDataException(
                                $"Provenance role mismatch in {binPath} row {i}: sidecar={role}, manifest={mRole}.");
                        }
                    }

                    if (allowedRoles is not null && !allowedRoles.Contains(role))
                    {
                        continue;
                    }
                }

                eligible.Add(raw[i]);
            }

            totalEligible += eligible.Count;
            if (eligible.Count == 0)
            {
                continue;
            }

            int step = Math.Max(1, eligible.Count / perDiscs);
            positions.AddRange(eligible.Where((_, i) => i % step == 0).Take(perDiscs));
        }

        if (positions.Count == 0)
        {
            throw new InvalidDataException(
                $"mpc: 0 eligible positions found in '{data}' (Split.{split}, discs {from}..{to}, allowedRoles={(allowedRoles is null ? "all" : string.Join(',', allowedRoles))}).");
        }

        return positions;
    }

    private static (string ResolvedPath, long SizeBytes, string Sha256Hex) DescribeModel(string? modelPath)
    {
        if (modelPath is null)
        {
            string defaultPath = Path.Combine(TrainerProgram.RepositoryFolder(), "Stello.Net", "Book", "stello-eval.bin");
            if (File.Exists(defaultPath))
            {
                return (defaultPath + " (default)", new FileInfo(defaultPath).Length, Provenance.FileSha256(defaultPath));
            }

            return ("embedded-default", 0, "embedded");
        }

        string full = Path.GetFullPath(modelPath);
        return (full, new FileInfo(full).Length, Provenance.FileSha256(full));
    }

    public static int Run(Options options)
    {
        options.Allow("data", "from", "to", "per-discs", "max-depth", "workers", "out", "fit", "model", "split", "family-manifest", "allowed-roles");
        string data = options.Text("data") ?? TrainingData.DefaultFolder();
        int from = options.Number("from", 14, 8, 55);
        int to = options.Number("to", 52, from, 55);
        int perDiscs = options.Number("per-discs", 100, 1, 100_000);
        int maxDepth = options.Number("max-depth", 12, 1, 20);
        int workers = options.Number("workers", Environment.ProcessorCount, 1, 256);
        string output = options.Text("out") ?? Path.Combine(TrainerProgram.RepositoryFolder(), "Training data", "mpc-values.csv");
        string? modelPath = options.Text("model");
        FamilyPartitionManifest? manifest = options.Text("family-manifest") is { } mfPath
            ? FamilyPartitionManifest.Load(mfPath)
            : null;
        HashSet<FamilyRole>? allowedRoles = ParseAllowedRoles(options.Text("allowed-roles"));

        // --fit <csv>: only fit an existing file.
        if (options.Text("fit") is { } existing)
        {
            Fit(ReadValues(existing));
            return 0;
        }

        Split split = ResolveMpcSplit(data, options.Text("split"), from, to);
        string rolesText = allowedRoles is null ? "all" : string.Join(',', allowedRoles.OrderBy(r => (int)r));
        var modelInfo = DescribeModel(modelPath);
        List<Sample> positions = LoadMpcPositions(data, split, from, to, perDiscs, manifest, allowedRoles, out long totalEligible);

        Console.WriteLine($"mpc: model={modelInfo.ResolvedPath} ({modelInfo.SizeBytes:N0} B, sha256={modelInfo.Sha256Hex}), data={data}, split=Split.{split}, roles={rolesText}");
        Console.WriteLine($"mpc: eligible={totalEligible:N0}, sampled={positions.Count:N0} positions ({from}-{to} discs, depths 0-{maxDepth}, {workers} workers).");
        var values = new int[positions.Count][];
        var clock = Stopwatch.StartNew();
        int done = 0;
        EvalWeights weights = modelPath is null ? TrainerProgram.DefaultEvaluation() : EvalWeights.Load(modelPath);
        var options2 = SearchOptions.Default with { Selective = false, Pattern = modelPath is null ? null : weights };
        Parallel.For(0, positions.Count, new ParallelOptions { MaxDegreeOfParallelism = workers },
            () => new SearchEngine(18, options2),
            (i, _, engine) =>
            {
                Sample sample = positions[i];
                int empties = 64 - sample.Discs;
                int depth = Math.Min(maxDepth, empties - 8);
                var row = new int[depth + 1];
                row[0] = weights.Evaluate(sample.Own, sample.Opponent) * 100 / weights.UnitsPerDisc;
                engine.ClearHash();
                engine.IterationDone = (d, score) =>
                {
                    if (d <= depth)
                    {
                        row[d] = score;
                    }
                };
                engine.Search(new Board(sample.Own, sample.Opponent), Player.Black, SearchLimits.FixedDepth(depth));
                values[i] = row;
                int finished = Interlocked.Increment(ref done);
                if (finished % 200 == 0)
                {
                    Console.WriteLine($"  {finished:N0}/{positions.Count:N0}, {clock.Elapsed:m\\:ss}");
                }

                return engine;
            },
            _ => { });

        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"# model={modelInfo.ResolvedPath} bytes={modelInfo.SizeBytes} sha256={modelInfo.Sha256Hex}");
        text.AppendLine(CultureInfo.InvariantCulture, $"# data={data} split={split} allowed_roles={rolesText} manifest_sha256={manifest?.Sha256Hex ?? "none"}");
        text.AppendLine(CultureInfo.InvariantCulture, $"# eligible={totalEligible} sampled={positions.Count} solved={positions.Count} censored=0 discs={from}-{to} max_depth={maxDepth}");
        text.Append("discs,values (1/100 disc) for depth 0, 1, ...\n");
        for (int i = 0; i < positions.Count; i++)
        {
            text.Append(positions[i].Discs).Append(',').AppendJoin(',', values[i]).Append('\n');
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        File.WriteAllText(output, text.ToString());
        Console.WriteLine($"Wrote {output} in {clock.Elapsed:m\\:ss}.");
        Fit(ReadValues(output));
        return 0;
    }

    /// <summary>
    /// mpc-end: the data for Multi-ProbCut in the endgame solver. Test positions are solved exactly and searched without
    /// selectivity to every depth up to <c>--max-depth</c>; the spread of the exact score minus the shallow value gives
    /// the error model of the solver's cuts.
    /// </summary>
    public static int RunEnd(Options options)
    {
        options.Allow("data", "from", "to", "per-discs", "max-depth", "workers", "out", "fit", "solve-s", "model", "split", "family-manifest", "allowed-roles");
        string data = options.Text("data") ?? TrainingData.DefaultFolder();
        int solveSeconds = options.Number("solve-s", 60, 1, 86_400);
        int from = options.Number("from", 38, 30, 50);
        int to = options.Number("to", 50, from, 50);
        int perDiscs = options.Number("per-discs", 100, 1, 100_000);
        int maxDepth = options.Number("max-depth", 10, 1, 20);
        int workers = options.Number("workers", Environment.ProcessorCount, 1, 256);
        string output = options.Text("out") ?? Path.Combine(TrainerProgram.RepositoryFolder(), "Training data", "mpc-end-values.csv");
        string? modelPath = options.Text("model");
        FamilyPartitionManifest? manifest = options.Text("family-manifest") is { } mfPath
            ? FamilyPartitionManifest.Load(mfPath)
            : null;
        HashSet<FamilyRole>? allowedRoles = ParseAllowedRoles(options.Text("allowed-roles"));

        if (options.Text("fit") is { } existing)
        {
            FitEnd(ReadValues(existing, firstSearched: 2));
            return 0;
        }

        Split split = ResolveMpcSplit(data, options.Text("split"), from, to);
        string rolesText = allowedRoles is null ? "all" : string.Join(',', allowedRoles.OrderBy(r => (int)r));
        var modelInfo = DescribeModel(modelPath);
        List<Sample> positions = LoadMpcPositions(data, split, from, to, perDiscs, manifest, allowedRoles, out long totalEligible);

        Console.WriteLine($"mpc-end: model={modelInfo.ResolvedPath} ({modelInfo.SizeBytes:N0} B, sha256={modelInfo.Sha256Hex}), data={data}, split=Split.{split}, roles={rolesText}");
        Console.WriteLine($"mpc-end: eligible={totalEligible:N0}, sampled={positions.Count:N0} positions ({from}-{to} discs, depths 0-{maxDepth} + exact, {workers} workers).");
        var values = new int[]?[positions.Count];
        var clock = Stopwatch.StartNew();
        int done = 0;
        int skipped = 0;
        EvalWeights weights = modelPath is null ? TrainerProgram.DefaultEvaluation() : EvalWeights.Load(modelPath);
        var plain = SearchOptions.Default with { Selective = false, Pattern = modelPath is null ? null : weights };

        // The slowest (fewest discs) first, so the workers finish together.
        int[] order = Enumerable.Range(0, positions.Count).OrderBy(i => positions[i].Discs).ToArray();
        Parallel.ForEach(order, new ParallelOptions { MaxDegreeOfParallelism = workers },
            () => new SearchEngine(20, plain),
            (i, _, engine) =>
            {
                Sample sample = positions[i];
                int empties = 64 - sample.Discs;
                int depth = Math.Min(maxDepth, empties - 8);
                var row = new int[depth + 2];
                var board = new Board(sample.Own, sample.Opponent);
                row[1] = weights.Evaluate(sample.Own, sample.Opponent) * 100 / weights.UnitsPerDisc;
                engine.ClearHash();
                engine.IterationDone = (d, score) =>
                {
                    if (d <= depth)
                    {
                        row[d + 1] = score;
                    }
                };
                engine.Search(board, Player.Black, SearchLimits.FixedDepth(depth));
                engine.IterationDone = null;
                engine.ClearHash();
                // A few positions take very long to solve; they are left out (and counted).
                using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(solveSeconds));
                try
                {
                    row[0] = engine.Search(board, Player.Black, SearchLimits.Solve, cancellationToken: limit.Token).Score;
                    values[i] = row;
                }
                catch (OperationCanceledException)
                {
                    Interlocked.Increment(ref skipped);
                }

                int finished = Interlocked.Increment(ref done);
                if (finished % 100 == 0)
                {
                    Console.WriteLine($"  {finished:N0}/{positions.Count:N0}, {clock.Elapsed:h\\:mm\\:ss}");
                }

                return engine;
            },
            _ => { });

        int solved = positions.Count - skipped;
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"# model={modelInfo.ResolvedPath} bytes={modelInfo.SizeBytes} sha256={modelInfo.Sha256Hex}");
        text.AppendLine(CultureInfo.InvariantCulture, $"# data={data} split={split} allowed_roles={rolesText} manifest_sha256={manifest?.Sha256Hex ?? "none"}");
        text.AppendLine(CultureInfo.InvariantCulture, $"# eligible={totalEligible} sampled={positions.Count} solved={solved} censored={skipped} solve_s={solveSeconds} discs={from}-{to} max_depth={maxDepth}");
        text.Append("discs,exact (discs),values (1/100 disc) for depth 0, 1, ...\n");
        for (int i = 0; i < positions.Count; i++)
        {
            if (values[i] is { } row)
            {
                text.Append(positions[i].Discs).Append(',').AppendJoin(',', row).Append('\n');
            }
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        File.WriteAllText(output, text.ToString());
        Console.WriteLine($"Wrote {output} in {clock.Elapsed:h\\:mm\\:ss}; solved={solved:N0}, censored={skipped:N0} (>{solveSeconds} s).");
        FitEnd(ReadValues(output, firstSearched: 2));
        return 0;
    }

    // Egaroucid's shallow depth in the endgame: about a third of the empty squares, with the same parity.
    public static int EndShallowDepth(int empties) => ((empties / 3) & ~1) + (empties & 1);

    // Rows of mpc-end: Values[0] is the exact score in discs, Values[1 + d] the value at depth d in 1/100 disc.
    private static void FitEnd(List<(int Discs, int[] Values)> rows)
    {
        int maxDepth = rows.Max(r => r.Values.Length - 2);
        var sum = new double[65, maxDepth + 1];
        var square = new double[65, maxDepth + 1];
        var count = new int[65, maxDepth + 1];
        foreach ((int discs, int[] values) in rows)
        {
            for (int d = 0; d + 1 < values.Length; d++)
            {
                int value = values[d + 1];
                if (Math.Abs(value) >= GameEnd)
                {
                    continue;
                }

                double difference = values[0] - value / 100.0;
                sum[discs, d] += difference;
                square[discs, d] += difference * difference;
                count[discs, d]++;
            }
        }

        double Sigma(int n, int d) => Math.Sqrt(square[n, d] / count[n, d]);

        Console.WriteLine();
        Console.WriteLine("σ of exact − shallow (discs), by empty squares (rows) and shallow depth (columns); * = Egaroucid's depth:");
        Console.WriteLine("| Empties |" + string.Concat(Enumerable.Range(0, maxDepth + 1).Select(d => $" {d} |")));
        Console.WriteLine("|---|" + string.Concat(Enumerable.Repeat("---:|", maxDepth + 1)));
        for (int discs = 0; discs <= 64; discs++)
        {
            if (count[discs, 0] == 0)
            {
                continue;
            }

            int empties = 64 - discs;
            var line = new StringBuilder($"| {empties} |");
            for (int d = 0; d <= maxDepth; d++)
            {
                line.Append(count[discs, d] >= 20
                    ? string.Create(CultureInfo.InvariantCulture, $" {Sigma(discs, d):0.00}{(d == EndShallowDepth(empties) ? "*" : "")} |")
                    : " |");
            }

            Console.WriteLine(line);
        }

        // σ ≈ c0 + c1 x + c2 x² + c3 s with x = discs / 64, over every cell with enough data, weighted by its count.
        var features = new List<double[]>();
        var targets = new List<double>();
        var weights = new List<double>();
        for (int discs = 0; discs <= 64; discs++)
        {
            for (int d = 1; d <= maxDepth; d++)
            {
                if (count[discs, d] >= 20)
                {
                    double x = discs / 64.0;
                    features.Add([1, x, x * x, d]);
                    targets.Add(Sigma(discs, d));
                    weights.Add(count[discs, d]);
                }
            }
        }

        if (features.Count < 4)
        {
            Console.WriteLine("Too few positions per cell to fit.");
            return;
        }

        double[] c = LeastSquares(features, targets, weights);
        (double avgRel, double worstRel) = RelativeFitError(c, features, targets, weights);

        Console.WriteLine();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Fit (quadratic): σ = {c[0]:0.0000} + {c[1]:0.0000} x + {c[2]:0.0000} x² + {c[3]:0.0000} s  (x = discs / 64, s = shallow depth, depth >= 1)"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Relative error (quadratic): {avgRel:P1} on average, {worstRel:P1} at worst, over {features.Count} cells."));

        var linFeatures = features.Select(f => new[] { f[0], f[1], f[3] }).ToList();
        double[] cl = LeastSquares(linFeatures, targets, weights);
        (double linAvg, double linWorst) = RelativeFitError(cl, linFeatures, targets, weights);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Fit (linear):    σ = {cl[0]:0.0000} + {cl[1]:0.0000} x + {cl[2]:0.0000} s  (matches engine.cpp form)"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Relative error (linear):    {linAvg:P1} on average, {linWorst:P1} at worst, over {features.Count} cells."));

        int all = 0;
        double mean = 0;
        for (int discs = 0; discs <= 64; discs++)
        {
            for (int d = 1; d <= maxDepth; d++)
            {
                mean += sum[discs, d];
                all += count[discs, d];
            }
        }

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Mean of exact − shallow: {mean / all:0.00} discs"));

        var endSamples = new List<(double Err, double ShippedSigma, double QuadSigma, double LinSigma)>();
        foreach ((int discs, int[] values) in rows)
        {
            int s = EndShallowDepth(64 - discs);
            if (s < 1 || s + 1 >= values.Length || Math.Abs(values[s + 1]) >= GameEnd)
            {
                continue;
            }

            double err = Math.Abs(values[0] - values[s + 1] / 100.0);
            double x = discs / 64.0;
            double shipped = Math.Max(2.0, 8.0571 - 1.8599 * x - 0.3890 * s);
            double quad = Math.Max(2.0, c[0] + c[1] * x + c[2] * x * x + c[3] * s);
            double lin = Math.Max(2.0, cl[0] + cl[1] * x + cl[2] * s);
            endSamples.Add((err, shipped, quad, lin));
        }

        PrintTailExceedances("Endgame tail exceedance (active EndShallowDepth)", endSamples.Count,
            [
                ("shipped engine.cpp", endSamples.Select(e => (e.Err, e.ShippedSigma))),
                ("fitted (quadratic)", endSamples.Select(e => (e.Err, e.QuadSigma))),
                ("fitted (linear)", endSamples.Select(e => (e.Err, e.LinSigma))),
            ]);
    }

    // Rows whose searched values are all 0 come from positions with a single legal move, which the engine plays without
    // a search (files written before such positions were skipped); they are left out.
    private static List<(int Discs, int[] Values)> ReadValues(string path, int firstSearched = 1) =>
        File.ReadLines(path)
            .Where(line => !string.IsNullOrWhiteSpace(line) && !line.StartsWith('#'))
            .Skip(1)
            .Select(line => line.Split(','))
            .Select(parts => (int.Parse(parts[0], CultureInfo.InvariantCulture), parts.Skip(1).Select(p => int.Parse(p, CultureInfo.InvariantCulture)).ToArray()))
            .Where(row => row.Item2.Skip(firstSearched).Any(v => v != 0))
            .ToList();

    // Egaroucid's shallow depth for a deep one: about half, with the same parity (multi_probcut.hpp).
    public static int ShallowDepth(int depth) => ((depth / 2) & ~1) + (depth & 1);

    private static void Fit(List<(int Discs, int[] Values)> rows)
    {
        int maxDepth = rows.Max(r => r.Values.Length - 1);
        int buckets = 64 / BucketDiscs + 1;

        // sums[bucket, shallow, deep] of (deep - shallow) and its square, in discs.
        var sum = new double[buckets, maxDepth + 1, maxDepth + 1];
        var square = new double[buckets, maxDepth + 1, maxDepth + 1];
        var count = new int[buckets, maxDepth + 1, maxDepth + 1];
        foreach ((int discs, int[] values) in rows)
        {
            int bucket = discs / BucketDiscs;
            for (int deep = 1; deep < values.Length; deep++)
            {
                for (int shallow = 0; shallow < deep; shallow++)
                {
                    // A forced game end found by the search is not an evaluation error; Multi-ProbCut skips those.
                    if (Math.Abs(values[deep]) >= GameEnd || Math.Abs(values[shallow]) >= GameEnd)
                    {
                        continue;
                    }

                    double difference = (values[deep] - values[shallow]) / 100.0;
                    sum[bucket, shallow, deep] += difference;
                    square[bucket, shallow, deep] += difference * difference;
                    count[bucket, shallow, deep]++;
                }
            }
        }

        double Sigma(int b, int s, int d) => Math.Sqrt(square[b, s, d] / count[b, s, d]);

        Console.WriteLine();
        Console.WriteLine("σ of deep − shallow (discs) for Egaroucid's shallow depth, by discs (rows) and deep depth (columns):");
        var header = new StringBuilder("| Discs |");
        for (int d = 2; d <= maxDepth; d++)
        {
            header.Append(CultureInfo.InvariantCulture, $" {ShallowDepth(d)}→{d} |");
        }

        Console.WriteLine(header);
        Console.WriteLine("|---|" + string.Concat(Enumerable.Repeat("---:|", maxDepth - 1)));
        for (int b = 0; b < buckets; b++)
        {
            if (count[b, 0, 1] == 0)
            {
                continue;
            }

            var line = new StringBuilder(string.Create(CultureInfo.InvariantCulture, $"| {b * BucketDiscs}-{b * BucketDiscs + BucketDiscs - 1} |"));
            for (int d = 2; d <= maxDepth; d++)
            {
                int s = ShallowDepth(d);
                line.Append(count[b, s, d] >= 20 ? string.Create(CultureInfo.InvariantCulture, $" {Sigma(b, s, d):0.00} |") : " |");
            }

            Console.WriteLine(line);
        }

        // Least squares: σ ≈ c0 + c1 x + c2 x² + c3 s + c4 d with x = discs / 64, over every cell with enough data,
        // weighted by its count.
        var features = new List<double[]>();
        var targets = new List<double>();
        var weights = new List<double>();
        for (int b = 0; b < buckets; b++)
        {
            for (int d = 2; d <= maxDepth; d++)
            {
                int s = ShallowDepth(d);
                if (count[b, s, d] >= 20)
                {
                    double x = (b * BucketDiscs + BucketDiscs / 2.0) / 64.0;
                    features.Add([1, x, x * x, s, d]);
                    targets.Add(Sigma(b, s, d));
                    weights.Add(count[b, s, d]);
                }
            }
        }

        if (features.Count < 5)
        {
            Console.WriteLine("Too few positions per cell to fit (at least 20 per group of 4 disc counts are needed).");
            return;
        }

        double[] c = LeastSquares(features, targets, weights);
        (double avgRel, double worstRel) = RelativeFitError(c, features, targets, weights);

        Console.WriteLine();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Fit: σ = {c[0]:0.0000} + {c[1]:0.0000} x + {c[2]:0.0000} x² + {c[3]:0.0000} s + {c[4]:0.0000} d  (x = discs / 64, s and d in plies)"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Relative error: {avgRel:P1} on average, {worstRel:P1} at worst, over {features.Count} cells."));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Mean of deep − shallow over all cells: {Enumerable.Range(0, buckets).Sum(b => Enumerable.Range(2, maxDepth - 1).Sum(d => sum[b, ShallowDepth(d), d])) / Enumerable.Range(0, buckets).Sum(b => Enumerable.Range(2, maxDepth - 1).Sum(d => count[b, ShallowDepth(d), d])):0.00} discs"));

        var midSamples = new List<(double Err, double ShippedSigma, double FittedSigma)>();
        foreach ((int discs, int[] values) in rows)
        {
            double x = discs / 64.0;
            for (int deep = 2; deep < values.Length; deep++)
            {
                int shallow = ShallowDepth(deep);
                if (Math.Abs(values[deep]) >= GameEnd || Math.Abs(values[shallow]) >= GameEnd)
                {
                    continue;
                }

                double err = Math.Abs((values[deep] - values[shallow]) / 100.0);
                double shipped = Math.Max(0.5, 0.9972 + 5.1252 * x - 2.8746 * x * x - 0.5219 * shallow + 0.2280 * deep);
                double fitted = Math.Max(0.5, c[0] + c[1] * x + c[2] * x * x + c[3] * shallow + c[4] * deep);
                midSamples.Add((err, shipped, fitted));
            }
        }

        PrintTailExceedances("Midgame tail exceedance (active ShallowDepth)", midSamples.Count,
            [
                ("shipped engine.cpp", midSamples.Select(m => (m.Err, m.ShippedSigma))),
                ("fitted", midSamples.Select(m => (m.Err, m.FittedSigma))),
            ]);

        Console.WriteLine();
        Console.WriteLine("Per-(shallow, deep) linear fits: σ ≈ a + b x  (x = discs / 64, d >= 2)");
        for (int d = 2; d <= maxDepth; d++)
        {
            int s = ShallowDepth(d);
            var pairFeatures = new List<double[]>();
            var pairTargets = new List<double>();
            var pairWeights = new List<double>();
            for (int b = 0; b < buckets; b++)
            {
                if (count[b, s, d] >= 20)
                {
                    double x = (b * BucketDiscs + BucketDiscs / 2.0) / 64.0;
                    pairFeatures.Add([1, x]);
                    pairTargets.Add(Sigma(b, s, d));
                    pairWeights.Add(count[b, s, d]);
                }
            }

            if (pairFeatures.Count < 2)
            {
                continue;
            }

            double[] pc = LeastSquares(pairFeatures, pairTargets, pairWeights);
            double pairTotal = 0;
            double pairWorst = 0;
            for (int i = 0; i < pairFeatures.Count; i++)
            {
                double predicted = pc[0] + pc[1] * pairFeatures[i][1];
                double relative = Math.Abs(predicted - pairTargets[i]) / pairTargets[i];
                pairWorst = Math.Max(pairWorst, relative);
                pairTotal += relative * pairWeights[i];
            }

            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  d={d,2} ({s,2}→{d,2}): a = {pc[0]:0.0000}, b = {pc[1]:0.0000}  (avg {pairTotal / pairWeights.Sum():P1}, worst {pairWorst:P1}, {pairFeatures.Count} cells)"));
        }
    }

    private static (double AvgRelativeError, double WorstRelativeError) RelativeFitError(
        double[] coeffs, List<double[]> features, List<double> targets, List<double> weights)
    {
        double total = 0;
        double worst = 0;
        double wSum = weights.Sum();
        for (int i = 0; i < features.Count; i++)
        {
            double predicted = 0;
            for (int k = 0; k < coeffs.Length; k++)
            {
                predicted += coeffs[k] * features[i][k];
            }

            double relative = Math.Abs(predicted - targets[i]) / targets[i];
            worst = Math.Max(worst, relative);
            total += relative * weights[i];
        }

        return (wSum > 0 ? total / wSum : 0, worst);
    }

    private static void PrintTailExceedances(
        string title,
        int n,
        (string Name, IEnumerable<(double Err, double Sigma)> Items)[] series)
    {
        if (n <= 0)
        {
            return;
        }

        double[] thresholds = [1.65, 1.96, 2.33, 2.58];
        Console.WriteLine();
        Console.WriteLine($"{title} (n = {n:N0}, |err| > t*σ for t = 1.65 / 1.96 / 2.33 / 2.58):");
        foreach ((string name, IEnumerable<(double Err, double Sigma)> items) in series)
        {
            var counts = new int[thresholds.Length];
            foreach ((double err, double sigma) in items)
            {
                for (int ti = 0; ti < thresholds.Length; ti++)
                {
                    if (err > thresholds[ti] * sigma)
                    {
                        counts[ti]++;
                    }
                }
            }

            string pcts = string.Join(" / ", counts.Select(c => string.Create(CultureInfo.InvariantCulture, $"{100.0 * c / n:0.00} %")));
            Console.WriteLine($"  {name,-20}: {pcts}");
        }
    }

    private static double[] LeastSquares(List<double[]> features, List<double> targets, List<double> weights)
    {
        int n = features[0].Length;
        var a = new double[n, n + 1];
        for (int i = 0; i < features.Count; i++)
        {
            for (int j = 0; j < n; j++)
            {
                for (int k = 0; k < n; k++)
                {
                    a[j, k] += weights[i] * features[i][j] * features[i][k];
                }

                a[j, n] += weights[i] * features[i][j] * targets[i];
            }
        }

        // Gaussian elimination with partial pivoting.
        for (int col = 0; col < n; col++)
        {
            int pivot = col;
            for (int row = col + 1; row < n; row++)
            {
                if (Math.Abs(a[row, col]) > Math.Abs(a[pivot, col]))
                {
                    pivot = row;
                }
            }

            for (int k = 0; k <= n; k++)
            {
                (a[col, k], a[pivot, k]) = (a[pivot, k], a[col, k]);
            }

            for (int row = 0; row < n; row++)
            {
                if (row != col)
                {
                    double factor = a[row, col] / a[col, col];
                    for (int k = col; k <= n; k++)
                    {
                        a[row, k] -= factor * a[col, k];
                    }
                }
            }
        }

        return Enumerable.Range(0, n).Select(i => a[i, n] / a[i, i]).ToArray();
    }
}
