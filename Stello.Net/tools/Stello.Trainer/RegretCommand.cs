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
/// Shared tie-neutral regret scorer and cold, nonselective fixed-placement minimax reference.
/// </summary>
internal static class RegretMetrics
{
    public const int WinScore = LabeledData.WinScoreSentinel; // 32600
    public const int Inf = 1_000_000;

    public readonly record struct RootScore(double LossDiscs, double BestCredit, int TieCount);

    /// <summary>
    /// Tie-neutral top-prediction regret: averages true disc loss across all children tied for the maximum predicted
    /// score, and awards fractional best credit. 100% invariant to child order.
    /// </summary>
    public static RootScore ScoreRoot(ReadOnlySpan<int> predValues, ReadOnlySpan<int> trueCentiValues)
    {
        if (predValues.Length == 0 || predValues.Length != trueCentiValues.Length)
        {
            throw new ArgumentException("predValues and trueCentiValues must be non-empty and equal length.");
        }

        int bestTrue = int.MinValue;
        int bestPred = int.MinValue;
        for (int i = 0; i < predValues.Length; i++)
        {
            if (trueCentiValues[i] > bestTrue) bestTrue = trueCentiValues[i];
            if (predValues[i] > bestPred) bestPred = predValues[i];
        }

        double lossSum = 0;
        int bestHits = 0;
        int ties = 0;
        for (int i = 0; i < predValues.Length; i++)
        {
            if (predValues[i] == bestPred)
            {
                ties++;
                int diff = bestTrue - trueCentiValues[i];
                lossSum += diff / 100.0;
                if (diff == 0) bestHits++;
            }
        }

        return new RootScore(lossSum / ties, bestHits / (double)ties, ties);
    }

    public static RootScore ScoreRoot(ReadOnlySpan<double> predValues, ReadOnlySpan<int> trueCentiValues, double eps = 1e-9)
    {
        if (predValues.Length == 0 || predValues.Length != trueCentiValues.Length)
        {
            throw new ArgumentException("predValues and trueCentiValues must be non-empty and equal length.");
        }

        int bestTrue = int.MinValue;
        double bestPred = double.NegativeInfinity;
        for (int i = 0; i < predValues.Length; i++)
        {
            if (trueCentiValues[i] > bestTrue) bestTrue = trueCentiValues[i];
            if (predValues[i] > bestPred) bestPred = predValues[i];
        }

        double lossSum = 0;
        int bestHits = 0;
        int ties = 0;
        for (int i = 0; i < predValues.Length; i++)
        {
            if (predValues[i] >= bestPred - eps)
            {
                ties++;
                int diff = bestTrue - trueCentiValues[i];
                lossSum += diff / 100.0;
                if (diff == 0) bestHits++;
            }
        }

        return new RootScore(lossSum / ties, bestHits / (double)ties, ties);
    }

    public static int TerminalScore(ulong own, ulong opponent)
    {
        int diff = LabeledData.FinalScore(own, opponent);
        return diff > 0 ? WinScore + diff : diff < 0 ? -(WinScore - diff) : 0;
    }

    public static int ClampPatternCenti(EvalWeights weights, ulong own, ulong opponent)
    {
        if (own == 0) return -(WinScore + 64);
        if (opponent == 0) return WinScore + 64;
        int raw = weights.Evaluate(own, opponent);
        int centi = raw * 100 / weights.UnitsPerDisc;
        return Math.Clamp(centi, -6400, 6400);
    }

    /// <summary>
    /// Cold, nonselective fixed-placement alpha-beta minimax reference in exact centidiscs:
    /// - Every legal placement (including forced 1-move) consumes exactly 1 ply.
    /// - A pass reverses sign without consuming a ply.
    /// - Double pass or 0 empties scores exact terminal (<see cref="TerminalScore"/>).
    /// - Leaf (<paramref name="depth"/> == 0) evaluates via <see cref="ClampPatternCenti"/> (with wipeout check).
    /// </summary>
    public static int FixedPlacementMinimax(EvalWeights weights, ulong own, ulong opponent, int depth, int alpha = -Inf, int beta = Inf)
    {
        if (own == 0) return -(WinScore + 64);
        if (opponent == 0) return WinScore + 64;

        ulong legal = Bitboards.LegalMoves(own, opponent);
        if (legal == 0)
        {
            if (Bitboards.LegalMoves(opponent, own) == 0)
            {
                return TerminalScore(own, opponent);
            }

            // Pass reverses perspective without consuming a ply.
            return -FixedPlacementMinimax(weights, opponent, own, depth, -beta, -alpha);
        }

        if (depth <= 0)
        {
            return ClampPatternCenti(weights, own, opponent);
        }

        int best = -Inf;
        ulong m = legal;
        while (m != 0)
        {
            int sq = BitOperations.TrailingZeroCount(m);
            m &= m - 1;
            ulong flips = Bitboards.Flips(own, opponent, sq);
            ulong cOwn = opponent ^ flips;
            ulong cOpp = own ^ flips ^ (1UL << sq);
            int score = -FixedPlacementMinimax(weights, cOwn, cOpp, depth - 1, -beta, -alpha);
            if (score > best)
            {
                best = score;
                if (best > alpha)
                {
                    alpha = best;
                    if (alpha >= beta)
                    {
                        break;
                    }
                }
            }
        }

        return best;
    }

    /// <summary>Scores one child board from the parent's perspective at total root depth <paramref name="rootDepth"/> (d >= 1).</summary>
    public static int ScoreChildAtRootDepth(EvalWeights weights, ulong childOwn, ulong childOpp, int rootDepth) =>
        -FixedPlacementMinimax(weights, childOwn, childOpp, Math.Max(0, rootDepth - 1));
}

/// <summary>
/// Evaluates an <see cref="EvalWeights"/> `.bin` file cleanly on tie-neutral fixed-placement minimax (selective OFF)
/// move regret and optional actual native-engine choice, plus static calibration breakdown.
/// </summary>
internal static class RegretCommand
{
    public sealed record ExactRootEntry(
        string Id,
        Board Board,
        Player Player,
        Square[] Moves,
        SiblingGroup Group);

    public static int Run(Options options)
    {
        options.Allow("model", "regret-sib", "mid-exact", "depths", "workers", "max-groups", "lab-test", "out",
            "only-exact", "per-root-out", "actual-choice");
        string modelPath = options.Text("model") ?? throw new ArgumentException("eval-regret needs --model <file>.");
        bool onlyExact = (options.Text("only-exact") ?? "off").Equals("on", StringComparison.OrdinalIgnoreCase);
        bool actualChoice = (options.Text("actual-choice") ?? "off").Equals("on", StringComparison.OrdinalIgnoreCase);
        string? sibPath = options.Text("regret-sib");
        if (sibPath is null && !onlyExact)
        {
            string defaultSib = Path.Combine(TrainerProgram.RepositoryFolder(), "Training data", "stello-a1-v6", "test-regret-v6.sib");
            if (File.Exists(defaultSib))
            {
                sibPath = defaultSib;
            }
        }

        string? midExactPath = options.Text("mid-exact");
        if (midExactPath is null && sibPath is null)
        {
            midExactPath = Path.Combine(TrainerProgram.RepositoryFolder(), "Stello.Net", "tools", "Stello.Benchmark", "Data", "midgame-exact.txt");
        }

        int[] depths = ParseDepths(options.Text("depths") ?? "1,2,3");
        int workers = options.Number("workers", Environment.ProcessorCount, 1, 256);
        int maxGroups = options.Number("max-groups", 10_000, 1, 1_000_000);
        string? labTestDir = options.Text("lab-test");
        string? outPath = options.Text("out");
        string? perRootOut = options.Text("per-root-out");

        if (!File.Exists(modelPath))
        {
            throw new FileNotFoundException($"Model file not found: {modelPath}", modelPath);
        }

        EvalWeights weights = EvalWeights.Load(modelPath);
        string modelSha = Provenance.FileSha256(modelPath);
        Console.WriteLine($"eval-regret: {Path.GetFileName(modelPath)} (SHA-256 {modelSha[..12]}..., {weights.Set.Name}, stages={weights.Stages}, units={weights.UnitsPerDisc}, mob={weights.HasMobility})");

        var md = new StringBuilder();
        md.AppendLine($"### eval-regret: `{Path.GetFileName(modelPath)}` (`SHA-256 {modelSha}`, {DateTime.Now:yyyy-MM-dd HH:mm})");
        md.AppendLine();

        var clock = Stopwatch.StartNew();
        bool evaluatedAny = false;

        if (sibPath is not null)
        {
            if (!File.Exists(sibPath))
            {
                throw new FileNotFoundException($"Sibling regret file not found: {sibPath}", sibPath);
            }

            List<SiblingGroup> groups = SiblingGroup.ReadAll(sibPath, maxGroups);
            if (onlyExact)
            {
                groups = groups.Where(g => g.Children.Length >= 2 && g.Children.All(c => c.Kind == LabeledKind.ExactEndgame)).ToList();
            }

            if (groups.Count == 0)
            {
                throw new InvalidDataException($"Sibling regret file {sibPath} contains 0 {(onlyExact ? "exact " : "")}roots.");
            }

            Console.WriteLine($"Loaded {groups.Count:N0} {(onlyExact ? "exact " : "")}sibling regret roots from {sibPath}.");
            MeasureSiblingGroups(Path.GetFileName(sibPath), groups, weights, depths, workers, md,
                perRootOut: midExactPath is null ? perRootOut : null, exactEntries: null, actualChoice: false);
            evaluatedAny = true;
        }

        if (labTestDir is not null)
        {
            if (!Directory.Exists(labTestDir))
            {
                throw new DirectoryNotFoundException($"--lab-test directory not found: {labTestDir}");
            }

            var labSamples = new List<LabeledSample>();
            for (int d = TrainingData.MinDiscs; d <= TrainingData.MaxDiscs; d++)
            {
                string p = LabeledData.LabPath(labTestDir, "new", Split.Test, d);
                if (File.Exists(p))
                {
                    labSamples.AddRange(LabeledData.ReadSamples(p, 5_000));
                }
            }

            if (labSamples.Count == 0)
            {
                throw new InvalidDataException($"No Split.Test relabeled samples found in {labTestDir}.");
            }

            MeasureStaticCalibration(Path.GetFileName(labTestDir), labSamples, weights, md);
            evaluatedAny = true;
        }

        if (midExactPath is not null)
        {
            if (!File.Exists(midExactPath))
            {
                throw new FileNotFoundException($"Exact panel file not found: {midExactPath}", midExactPath);
            }

            List<ExactRootEntry> exactEntries = LoadMidgameExactEntries(midExactPath);
            if (exactEntries.Count == 0)
            {
                throw new InvalidDataException($"Exact panel file {midExactPath} contains 0 valid multi-move roots.");
            }

            if (exactEntries.Count > maxGroups)
            {
                exactEntries = exactEntries.Take(maxGroups).ToList();
            }

            List<SiblingGroup> exactGroups = exactEntries.Select(e => e.Group).ToList();
            MeasureSiblingGroups(Path.GetFileName(midExactPath), exactGroups, weights, depths, workers, md, perRootOut, exactEntries, actualChoice);
            evaluatedAny = true;
        }

        if (!evaluatedAny)
        {
            throw new ArgumentException("eval-regret found no evaluation panel to score (provide --mid-exact or --regret-sib).");
        }

        Console.WriteLine($"Done in {clock.Elapsed:h\\:mm\\:ss}.");
        if (outPath is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
            File.WriteAllText(outPath, md.ToString());
            Console.WriteLine($"Saved report to {outPath}.");
        }

        return 0;
    }

    private static void MeasureSiblingGroups(
        string label,
        List<SiblingGroup> groups,
        EvalWeights weights,
        int[] depths,
        int workers,
        StringBuilder md,
        string? perRootOut,
        List<ExactRootEntry>? exactEntries,
        bool actualChoice)
    {
        if (groups.Count == 0)
        {
            return;
        }

        // Static child calibration (MAE/RMSE/bias/saturation/close/blowout) over all children in groups.
        var allChildren = groups.SelectMany(g => g.Children).ToList();
        MeasureStaticCalibration($"{label} children", allChildren, weights, md);

        md.AppendLine($"#### {label} ({groups.Count:N0} roots, tie-neutral fixed-placement `selective=off`)");
        md.AppendLine();
        md.AppendLine("| Depth | Mode | Avg regret (discs) | 95 % CI | Best credit % | Severe `>=4d` / `>=8d` | `p95` / `max` | Ties |");
        md.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|");

        var perRootLines = perRootOut is not null ? new List<string>(groups.Count * depths.Length + 1) : null;
        perRootLines?.Add("root_idx\troot_id\tdiscs\tdepth\tmode\tloss_discs\tbest_credit\ttie_count");

        SearchOptions nativeOpts = SearchOptions.Default with { Selective = false, Pattern = weights };
        foreach (int depth in depths)
        {
            var scores = new RegretMetrics.RootScore[groups.Count];
            Parallel.For(0, groups.Count, new ParallelOptions { MaxDegreeOfParallelism = workers }, i =>
            {
                LabeledSample[] ch = groups[i].Children;
                var pred = new int[ch.Length];
                var truth = new int[ch.Length];
                for (int j = 0; j < ch.Length; j++)
                {
                    truth[j] = -ch[j].ScoreCenti;
                    pred[j] = RegretMetrics.ScoreChildAtRootDepth(weights, ch[j].Own, ch[j].Opponent, depth);
                }

                scores[i] = RegretMetrics.ScoreRoot(pred, truth);
            });

            AppendRegretRow(md, depth, "tie-neutral", scores);
            if (perRootLines is not null)
            {
                for (int i = 0; i < groups.Count; i++)
                {
                    string rid = exactEntries is not null ? exactEntries[i].Id : $"r{i}";
                    int parentDiscs = groups[i].ChildDiscs - 1;
                    perRootLines.Add(string.Create(CultureInfo.InvariantCulture,
                        $"{i}\t{rid}\t{parentDiscs}\t{depth}\ttie_neutral\t{scores[i].LossDiscs:0.0000}\t{scores[i].BestCredit:0.0000}\t{scores[i].TieCount}"));
                }
            }

            if (actualChoice && exactEntries is not null)
            {
                var actualScores = new RegretMetrics.RootScore[exactEntries.Count];
                Parallel.For(0, exactEntries.Count, new ParallelOptions { MaxDegreeOfParallelism = workers },
                    () => new SearchEngine(16, nativeOpts),
                    (i, _, engine) =>
                    {
                        ExactRootEntry e = exactEntries[i];
                        engine.ClearHash();
                        SearchResult res = engine.Search(e.Board, e.Player, SearchLimits.FixedDepth(depth));
                        int bestTrue = e.Group.Children.Max(c => -c.ScoreCenti);
                        int chosenIdx = res.Move.Square is { } sq ? Array.IndexOf(e.Moves, sq) : -1;
                        if (chosenIdx < 0)
                        {
                            throw new InvalidOperationException($"Engine returned illegal/missing move for exact root {e.Id}.");
                        }

                        double loss = (bestTrue - (-e.Group.Children[chosenIdx].ScoreCenti)) / 100.0;
                        actualScores[i] = new RegretMetrics.RootScore(loss, Math.Abs(loss) < 1e-6 ? 1.0 : 0.0, 1);
                        return engine;
                    },
                    _ => { });

                AppendRegretRow(md, depth, "engine-actual", actualScores);
                if (perRootLines is not null)
                {
                    for (int i = 0; i < exactEntries.Count; i++)
                    {
                        int parentDiscs = exactEntries[i].Group.ChildDiscs - 1;
                        perRootLines.Add(string.Create(CultureInfo.InvariantCulture,
                            $"{i}\t{exactEntries[i].Id}\t{parentDiscs}\t{depth}\tengine_actual\t{actualScores[i].LossDiscs:0.0000}\t{actualScores[i].BestCredit:0.0000}\t1"));
                    }
                }
            }
        }

        md.AppendLine();
        if (perRootOut is not null && perRootLines is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(perRootOut))!);
            File.WriteAllLines(perRootOut, perRootLines);
        }
    }

    private static void AppendRegretRow(StringBuilder md, int depth, string mode, RegretMetrics.RootScore[] scores)
    {
        double[] losses = scores.Select(s => s.LossDiscs).ToArray();
        double avg = losses.Average();
        double ci = Margin95(losses, avg);
        double bestCredit = 100.0 * scores.Average(s => s.BestCredit);
        double sev4 = 100.0 * losses.Count(x => x >= 4.0) / losses.Length;
        double sev8 = 100.0 * losses.Count(x => x >= 8.0) / losses.Length;
        double[] sorted = (double[])losses.Clone();
        Array.Sort(sorted);
        double p95 = sorted[Math.Min(sorted.Length - 1, (int)(0.95 * sorted.Length))];
        double max = sorted[^1];
        int tiedRoots = scores.Count(s => s.TieCount > 1);
        string line = string.Create(CultureInfo.InvariantCulture,
            $"| `d = {depth}` | {mode} | {avg:0.000} | ± {ci:0.000} | {bestCredit:0.00} % | {sev4:0.0}% / {sev8:0.0}% | {p95:0.0} / {max:0.0} | {tiedRoots} |");
        md.AppendLine(line);
        Console.WriteLine(line);
    }

    private static void MeasureStaticCalibration(string label, List<LabeledSample> samples, EvalWeights weights, StringBuilder md)
    {
        if (samples.Count == 0) return;
        double sumAbs = 0, sumSq = 0, sumBias = 0;
        double closeAbs = 0, blowAbs = 0, oddAbs = 0, evenAbs = 0;
        int closeN = 0, blowN = 0, oddN = 0, evenN = 0, satCount = 0;

        foreach (LabeledSample s in samples)
        {
            double pred = weights.Evaluate(s.Own, s.Opponent) / (double)weights.UnitsPerDisc;
            if (Math.Abs(pred) > 64.0) satCount++;

            double clamped = Math.Clamp(pred, -64.0, 64.0);
            double err = clamped - s.ScoreDiscs;
            double ae = Math.Abs(err);
            sumAbs += ae;
            sumSq += err * err;
            sumBias += err;

            if (Math.Abs(s.ScoreDiscs) <= 16.0) { closeAbs += ae; closeN++; }
            else if (Math.Abs(s.ScoreDiscs) >= 32.0) { blowAbs += ae; blowN++; }

            if ((s.Discs & 1) == 1) { oddAbs += ae; oddN++; }
            else { evenAbs += ae; evenN++; }
        }

        double mae = sumAbs / samples.Count;
        double rmse = Math.Sqrt(sumSq / samples.Count);
        double bias = sumBias / samples.Count;
        double satPct = 100.0 * satCount / samples.Count;
        double closeMae = closeN > 0 ? closeAbs / closeN : 0;
        double blowMae = blowN > 0 ? blowAbs / blowN : 0;
        double oddMae = oddN > 0 ? oddAbs / oddN : 0;
        double evenMae = evenN > 0 ? evenAbs / evenN : 0;
        string summary = string.Create(CultureInfo.InvariantCulture,
            $"Static ({label}, {samples.Count:N0} pos): MAE {mae:0.0000}, RMSE {rmse:0.0000}, Bias {bias:+0.0000;-0.0000;0.0000}, Close(|y|<=16) {closeMae:0.0000}, Blowout(|y|>=32) {blowMae:0.0000}, Odd/Even {oddMae:0.000}/{evenMae:0.000}, |pred|>64: {satPct:0.00} %");
        md.AppendLine(summary);
        md.AppendLine();
        Console.WriteLine(summary);
    }

    internal static List<ExactRootEntry> LoadMidgameExactEntries(string path)
    {
        var entries = new List<ExactRootEntry>();
        foreach (string raw in File.ReadLines(path))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            string[] parts = line.Split(';', StringSplitOptions.TrimEntries);
            if (parts.Length < 3)
            {
                continue;
            }

            string[] head = parts[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (head.Length < 3 || head[1].Length != 64)
            {
                continue;
            }

            ulong black = 0, white = 0;
            for (int i = 0; i < 64; i++)
            {
                if (head[1][i] == 'X') black |= 1UL << i;
                else if (head[1][i] == 'O') white |= 1UL << i;
            }

            Player side = head[2] == "O" ? Player.White : Player.Black;
            ulong own = side == Player.Black ? black : white;
            ulong opp = side == Player.Black ? white : black;

            var children = new List<LabeledSample>();
            var moves = new List<Square>();
            for (int pi = 1; pi < parts.Length; pi++)
            {
                string token = parts[pi];
                int sep = token.IndexOf(':');
                if (sep <= 0) continue;
                if (!Square.TryParse(token[..sep].ToLowerInvariant(), out Square? sq)) continue;
                if (!int.TryParse(token[(sep + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int sc)) continue;
                ulong flips = Bitboards.Flips(own, opp, sq.Value.Index);
                if (flips == 0) continue;
                ulong childOwn = opp ^ flips;
                ulong childOpp = own ^ flips ^ sq.Value.Bit;
                moves.Add(sq.Value);
                children.Add(new LabeledSample(childOwn, childOpp, (short)(-sc * 100), LabeledKind.ExactEndgame, (byte)(64 - BitOperations.PopCount(childOwn | childOpp)), LabeledSource.OpeningBook, 0, 0));
            }

            if (children.Count >= 2)
            {
                var board = new Board(black, white);
                entries.Add(new ExactRootEntry(head[0], board, side, moves.ToArray(), new SiblingGroup((byte)(BitOperations.PopCount(own | opp) + 1), 0, children.ToArray())));
            }
        }

        return entries;
    }

    internal static List<SiblingGroup> LoadMidgameExactAsSiblings(string path) =>
        LoadMidgameExactEntries(path).Select(e => e.Group).ToList();

    private static int[] ParseDepths(string text) =>
        text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) && v is >= 1 and <= 12
                ? v
                : throw new ArgumentException($"Invalid depth '{s}' in --depths (expected 1..12)."))
            .Distinct()
            .Order()
            .ToArray();

    private static double Margin95(double[] values, double mean)
    {
        if (values.Length <= 1) return 0;
        double sumSq = 0;
        foreach (double x in values)
        {
            double d = x - mean;
            sumSq += d * d;
        }

        return 1.96 * Math.Sqrt(sumSq / (values.Length - 1) / values.Length);
    }
}
