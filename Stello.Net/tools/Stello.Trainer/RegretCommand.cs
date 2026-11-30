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
/// Evaluates an <see cref="EvalWeights"/> `.bin` file cleanly on fixed-depth full-width minimax (selective OFF)
/// move regret over <c>test-regret-v6.sib</c> and <c>midgame-exact.txt</c>, plus calibration error breakdown.
/// </summary>
internal static class RegretCommand
{
    public static int Run(Options options)
    {
        options.Allow("model", "regret-sib", "mid-exact", "depths", "workers", "max-groups", "lab-test", "out");
        string modelPath = options.Text("model") ?? throw new ArgumentException("eval-regret needs --model <file>.");
        string sibPath = options.Text("regret-sib")
            ?? Path.Combine(TrainerProgram.RepositoryFolder(), "Training data", "stello-a1-v6", "test-regret-v6.sib");
        string midExactPath = options.Text("mid-exact")
            ?? Path.Combine(TrainerProgram.RepositoryFolder(), "Stello.Net", "tools", "Stello.Benchmark", "Data", "midgame-exact.txt");
        int[] depths = ParseDepths(options.Text("depths") ?? "1,2,3");
        int workers = options.Number("workers", Environment.ProcessorCount, 1, 256);
        int maxGroups = options.Number("max-groups", 10_000, 1, 1_000_000);
        string? labTestDir = options.Text("lab-test");
        string? outPath = options.Text("out");

        EvalWeights weights = EvalWeights.Load(modelPath);
        Console.WriteLine($"eval-regret: {Path.GetFileName(modelPath)} ({weights.Set.Name}, stages={weights.Stages}, units={weights.UnitsPerDisc}, mob={weights.HasMobility})");

        var md = new StringBuilder();
        md.AppendLine($"### eval-regret: `{Path.GetFileName(modelPath)}` ({DateTime.Now:yyyy-MM-dd HH:mm})");
        md.AppendLine();

        var clock = Stopwatch.StartNew();

        // 1. Fixed-depth full-width (selective=off) regret on untouched Stage 0 Split.Test SiblingGroups.
        if (File.Exists(sibPath))
        {
            List<SiblingGroup> groups = SiblingGroup.ReadAll(sibPath, maxGroups);
            Console.WriteLine($"Loaded {groups.Count:N0} Stage-0 Split.Test regret roots from {sibPath}.");
            MeasureSiblingGroups("Stage-0 Split.Test", groups, weights, depths, workers, md);
        }
        else
        {
            Console.WriteLine($"Note: {sibPath} not found; skipping Stage-0 Split.Test SiblingGroups.");
        }

        // 2. Static calibration diagnostics (close vs mid vs blowout, saturation > +-64) on test-regret children or --lab-test.
        if (labTestDir is not null && Directory.Exists(labTestDir))
        {
            var labSamples = new List<LabeledSample>();
            for (int d = TrainingData.MinDiscs; d <= TrainingData.MaxDiscs; d++)
            {
                string p = LabeledData.LabPath(labTestDir, "new", Split.Test, d);
                if (File.Exists(p))
                {
                    labSamples.AddRange(LabeledData.ReadSamples(p, 5_000));
                }
            }

            if (labSamples.Count > 0)
            {
                MeasureStaticCalibration("Split.Test relabeled", labSamples, weights, md);
            }
        }

        // 3. Also evaluate on midgame-exact.txt if present (300 exact roots).
        if (File.Exists(midExactPath))
        {
            List<SiblingGroup> exactGroups = LoadMidgameExactAsSiblings(midExactPath);
            if (exactGroups.Count > 0)
            {
                MeasureSiblingGroups("midgame-exact.txt", exactGroups, weights, depths, workers, md);
            }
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
        StringBuilder md)
    {
        if (groups.Count == 0)
        {
            return;
        }

        // Static 1-ply ranking over children directly via weights.Evaluate (no SearchEngine move-order biases at d=1).
        double[] staticLoss = new double[groups.Count];
        int[] staticBest = new int[groups.Count];
        long pairsTotal = 0;
        long pairsAgree = 0;
        long ties = 0;

        for (int i = 0; i < groups.Count; i++)
        {
            LabeledSample[] ch = groups[i].Children;
            int bestTeacherIdx = 0;
            int bestTeacherVal = int.MinValue;
            for (int j = 0; j < ch.Length; j++)
            {
                int val = -ch[j].ScoreCenti;
                if (val > bestTeacherVal)
                {
                    bestTeacherVal = val;
                    bestTeacherIdx = j;
                }
            }

            int bestPredIdx = 0;
            double bestPredVal = double.NegativeInfinity;
            double[] pred = new double[ch.Length];
            for (int j = 0; j < ch.Length; j++)
            {
                pred[j] = -weights.Evaluate(ch[j].Own, ch[j].Opponent) / (double)weights.UnitsPerDisc;
                if (pred[j] > bestPredVal)
                {
                    bestPredVal = pred[j];
                    bestPredIdx = j;
                }
            }

            double chosenTeacher = -ch[bestPredIdx].ScoreCenti / 100.0;
            staticLoss[i] = (bestTeacherVal / 100.0) - chosenTeacher;
            staticBest[i] = Math.Abs(staticLoss[i]) < 1e-6 ? 1 : 0;

            for (int a = 0; a < ch.Length; a++)
            {
                for (int b = a + 1; b < ch.Length; b++)
                {
                    int gap = Math.Abs((-ch[a].ScoreCenti) - (-ch[b].ScoreCenti));
                    int minGap = Math.Max(100, ch[a].UncertaintyCenti + ch[b].UncertaintyCenti);
                    if (gap <= minGap)
                    {
                        ties++;
                        continue;
                    }

                    pairsTotal++;
                    bool tOrder = (-ch[a].ScoreCenti) > (-ch[b].ScoreCenti);
                    bool pOrder = pred[a] > pred[b];
                    if (tOrder == pOrder && Math.Abs(pred[a] - pred[b]) > 1e-9)
                    {
                        pairsAgree++;
                    }
                }
            }
        }

        double staticAvg = staticLoss.Average();
        double staticCi = Margin95(staticLoss, staticAvg);
        double staticTop1 = 100.0 * staticBest.Average();
        double pairAcc = pairsTotal > 0 ? 100.0 * pairsAgree / pairsTotal : 0.0;

        md.AppendLine($"#### {label} ({groups.Count:N0} roots)");
        md.AppendLine();
        md.AppendLine($"| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |");
        md.AppendLine($"|---|---:|---:|---:|---|");
        string sLine = string.Create(CultureInfo.InvariantCulture,
            $"| `0` (1-ply child eval) | {staticAvg:0.000} | ± {staticCi:0.000} | {staticTop1:0.00} % | Pairwise rank acc {pairAcc:0.00} % ({pairsAgree:N0}/{pairsTotal:N0}, {ties:N0} ties ignored) |");
        md.AppendLine(sLine);
        Console.WriteLine(sLine);

        // Fixed-depth full-width SearchEngine searches per root by reconstructing parent (or picking best move from children).
        // Wait: a SiblingGroup stores all child boards `(childOwn, childOpp)` cleanly! If the group holds all legal moves of
        // the root, searching each child at `depth - 1` under `selective=off` equals fixed-depth minimax depth `d`, EXCEPT
        // identical to a full root search with depth `d` and no root selectivity!
        SearchOptions opts = SearchOptions.Default with { Selective = false, Pattern = weights };
        foreach (int depth in depths)
        {
            double[] losses = new double[groups.Count];
            int[] hits = new int[groups.Count];
            Parallel.For(0, groups.Count, new ParallelOptions { MaxDegreeOfParallelism = workers },
                () => new SearchEngine(16, opts),
                (i, loopState, engine) =>
                {
                    LabeledSample[] ch = groups[i].Children;
                    int bestTeacherVal = ch.Max(c => -c.ScoreCenti);
                    int bestIdx = 0;
                    double bestScore = double.NegativeInfinity;
                    for (int j = 0; j < ch.Length; j++)
                    {
                        double s;
                        if (depth <= 1)
                        {
                            s = -weights.Evaluate(ch[j].Own, ch[j].Opponent) / (double)weights.UnitsPerDisc;
                        }
                        else
                        {
                            ulong childLegal = Bitboards.LegalMoves(ch[j].Own, ch[j].Opponent);
                            if (childLegal == 0)
                            {
                                (short passCenti, _, _, _, _) = LabeledData.EvaluatePosition(engine, ch[j].Own, ch[j].Opponent, depth - 1, depth - 1, 10);
                                s = -passCenti / 100.0;
                            }
                            else if (BitOperations.PopCount(childLegal) == 1)
                            {
                                (short forcedCenti, _, _, _, _) = LabeledData.EvaluatePosition(engine, ch[j].Own, ch[j].Opponent, depth - 1, depth - 1, 10);
                                s = -forcedCenti / 100.0;
                            }
                            else
                            {
                                engine.ClearHash();
                                SearchResult res = engine.Search(new Board(ch[j].Own, ch[j].Opponent), Player.Black, SearchLimits.FixedDepth(depth - 1));
                                (short c, _) = LabeledData.FromSearchResult(res);
                                s = -c / 100.0;
                            }
                        }

                        if (s > bestScore)
                        {
                            bestScore = s;
                            bestIdx = j;
                        }
                    }

                    losses[i] = (bestTeacherVal - (-ch[bestIdx].ScoreCenti)) / 100.0;
                    hits[i] = Math.Abs(losses[i]) < 1e-6 ? 1 : 0;
                    return engine;
                },
                _ => { });

            double avg = losses.Average();
            double ci = Margin95(losses, avg);
            double top1 = 100.0 * hits.Average();
            string dLine = string.Create(CultureInfo.InvariantCulture,
                $"| `d = {depth}` | {avg:0.000} | ± {ci:0.000} | {top1:0.00} % | Full-width child minimax (`selective=off`) |");
            md.AppendLine(dLine);
            Console.WriteLine(dLine);
        }

        md.AppendLine();
    }

    private static void MeasureStaticCalibration(string label, List<LabeledSample> samples, EvalWeights weights, StringBuilder md)
    {
        double sumAbs = 0, sumSq = 0;
        double closeAbs = 0, blowAbs = 0;
        int closeN = 0, blowN = 0, satCount = 0;

        foreach (LabeledSample s in samples)
        {
            double pred = weights.Evaluate(s.Own, s.Opponent) / (double)weights.UnitsPerDisc;
            if (Math.Abs(pred) > 64.0)
            {
                satCount++;
            }

            double clamped = Math.Clamp(pred, -64.0, 64.0);
            double err = clamped - s.ScoreDiscs;
            sumAbs += Math.Abs(err);
            sumSq += err * err;

            if (Math.Abs(s.ScoreDiscs) <= 16.0)
            {
                closeAbs += Math.Abs(err);
                closeN++;
            }
            else if (Math.Abs(s.ScoreDiscs) >= 32.0)
            {
                blowAbs += Math.Abs(err);
                blowN++;
            }
        }

        double mae = sumAbs / samples.Count;
        double rmse = Math.Sqrt(sumSq / samples.Count);
        double satPct = 100.0 * satCount / samples.Count;
        double closeMae = closeN > 0 ? closeAbs / closeN : 0;
        double blowMae = blowN > 0 ? blowAbs / blowN : 0;
        string summary = string.Create(CultureInfo.InvariantCulture,
            $"Static ({label}, {samples.Count:N0} pos): MAE {mae:0.0000}, RMSE {rmse:0.0000}, Close(|y|<=16) MAE {closeMae:0.0000}, Blowout(|y|>=32) MAE {blowMae:0.0000}, |pred|>64: {satPct:0.00} %");
        md.AppendLine(summary);
        md.AppendLine();
        Console.WriteLine(summary);
    }

    internal static List<SiblingGroup> LoadMidgameExactAsSiblings(string path)
    {
        var groups = new List<SiblingGroup>();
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
                // Parent sees move score sc => child to move sees -sc.
                children.Add(new LabeledSample(childOwn, childOpp, (short)(-sc * 100), LabeledKind.ExactEndgame, (byte)(64 - BitOperations.PopCount(childOwn | childOpp)), LabeledSource.OpeningBook, 0, 0));
            }

            if (children.Count >= 2)
            {
                groups.Add(new SiblingGroup((byte)(BitOperations.PopCount(own | opp) + 1), 0, children.ToArray()));
            }
        }

        return groups;
    }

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
