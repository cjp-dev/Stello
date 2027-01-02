extern alias Trainer;

using System.Numerics;
using Stello.Benchmark;
using Stello.Engine;
using Stello.Engine.Evaluation;
using Xunit;

namespace Egaroucid.Engine.Tests;

public sealed class Sp05AuditTests
{
    private static string CreateTempDir()
    {
        string path = Path.Combine(Path.GetTempPath(), "stello-sp05-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static EvalWeights MakeSyntheticWeights(int seed = 1337)
    {
        var rng = new Random(seed);
        PatternSet set = PatternSet.Classic11;
        byte[] stageOf = EvalWeights.EvenStages(4);
        var weights = new short[4][];
        var mob = new short[4][];
        for (int s = 0; s < 4; s++)
        {
            weights[s] = new short[set.RawSize];
            for (int i = 0; i < set.RawSize; i++)
            {
                weights[s][i] = (short)rng.Next(-32, 33);
            }

            mob[s] = new short[EvalWeights.MobilityWeightsPerStage];
            for (int i = 0; i < mob[s].Length; i++)
            {
                mob[s][i] = (short)rng.Next(-16, 17);
            }
        }

        return new EvalWeights(set, stageOf, 16, weights, mob);
    }

    private static int BruteForceFixedPlacementMinimax(EvalWeights weights, ulong own, ulong opp, int depth)
    {
        if (own == 0) return -(Trainer::Stello.Trainer.RegretMetrics.WinScore + 64);
        if (opp == 0) return Trainer::Stello.Trainer.RegretMetrics.WinScore + 64;

        ulong legal = Bitboards.LegalMoves(own, opp);
        if (legal == 0)
        {
            if (Bitboards.LegalMoves(opp, own) == 0)
            {
                return Trainer::Stello.Trainer.RegretMetrics.TerminalScore(own, opp);
            }

            return -BruteForceFixedPlacementMinimax(weights, opp, own, depth);
        }

        if (depth <= 0)
        {
            return Trainer::Stello.Trainer.RegretMetrics.ClampPatternCenti(weights, own, opp);
        }

        int best = int.MinValue;
        ulong m = legal;
        while (m != 0)
        {
            int sq = BitOperations.TrailingZeroCount(m);
            m &= m - 1;
            ulong flips = Bitboards.Flips(own, opp, sq);
            ulong cOwn = opp ^ flips;
            ulong cOpp = own ^ flips ^ (1UL << sq);
            int score = -BruteForceFixedPlacementMinimax(weights, cOwn, cOpp, depth - 1);
            if (score > best) best = score;
        }

        return best;
    }

    // 1. VerifySplitDisjointness failure modes + pre-ply-8 reconciliation
    [Fact]
    public void VerifySplitDisjointness_FailsLoudlyOnMissingEmptyTruncatedAndReconcilesPrePly8()
    {
        string temp = CreateTempDir();
        try
        {
            string stage0 = Path.Combine(temp, "stage0");
            string a1 = Path.Combine(temp, "a1");
            string missing = Path.Combine(temp, "does-not-exist");

            // Missing directories fail loudly
            Assert.Throws<DirectoryNotFoundException>(() =>
                Trainer::Stello.Trainer.GenerateA1Command.VerifySplitDisjointness(missing, a1));
            Directory.CreateDirectory(stage0);
            Assert.Throws<DirectoryNotFoundException>(() =>
                Trainer::Stello.Trainer.GenerateA1Command.VerifySplitDisjointness(stage0, missing));

            // Empty corpus (0 samples) fails loudly when requireNonEmpty=true
            Directory.CreateDirectory(a1);
            Assert.Throws<InvalidDataException>(() =>
                Trainer::Stello.Trainer.GenerateA1Command.VerifySplitDisjointness(stage0, a1, requireNonEmpty: true));

            // Write valid d=20 lab shard + d=6 pre-ply-8 lab shard
            static Trainer::Stello.Trainer.LabeledSample MakeSample(ulong own, ulong opp) =>
                new(own, opp, 100, Trainer::Stello.Trainer.LabeledKind.DeepHeuristic, 14, Trainer::Stello.Trainer.LabeledSource.RelabeledEgaroucid, 0, 50);

            string p6 = Trainer::Stello.Trainer.LabeledData.LabShardPath(a1, "self", Trainer::Stello.Trainer.Split.Train, 6, 0);
            string p20 = Trainer::Stello.Trainer.LabeledData.LabShardPath(a1, "self", Trainer::Stello.Trainer.Split.Train, 20, 0);
            Trainer::Stello.Trainer.LabeledData.WriteSamples(p6, [MakeSample(0x0000001808000000UL, 0x0000000010180000UL)]);
            Trainer::Stello.Trainer.LabeledData.WriteSamples(p20, [MakeSample(0x00003C3C3C3C0000UL, 0x00000000000000FFUL)]);

            // Missing Test/Mpc holdout at d=20 fails loudly when requireBothHoldouts=true
            Assert.Throws<InvalidDataException>(() =>
                Trainer::Stello.Trainer.GenerateA1Command.VerifySplitDisjointness(stage0, a1, checkMpc: true, throwOnOverlap: false, requireBothHoldouts: true));

            // Populate disjoint Test & Mpc at d=20
            var buf = new byte[Trainer::Stello.Trainer.Sample.Bytes];
            new Trainer::Stello.Trainer.Sample(1UL << 10, 1UL << 11, 0).Write(buf);
            File.WriteAllBytes(Path.Combine(stage0, Trainer::Stello.Trainer.TrainingData.FileName(Trainer::Stello.Trainer.Split.Test, 20)), buf);
            new Trainer::Stello.Trainer.Sample(1UL << 12, 1UL << 13, 0).Write(buf);
            File.WriteAllBytes(Path.Combine(stage0, Trainer::Stello.Trainer.TrainingData.FileName(Trainer::Stello.Trainer.Split.Mpc, 20)), buf);

            // Now passes and reconciles inventoried == checked + accountedPrePly8 (2 == 1 + 1)
            Trainer::Stello.Trainer.GenerateA1Command.VerifySplitDisjointness(stage0, a1, checkMpc: true, throwOnOverlap: false, requireBothHoldouts: true);

            // Truncated .lab file fails loudly
            File.WriteAllBytes(p20, new byte[Trainer::Stello.Trainer.LabeledSample.Bytes + 3]);
            Assert.Throws<InvalidDataException>(() =>
                Trainer::Stello.Trainer.GenerateA1Command.VerifySplitDisjointness(stage0, a1, checkMpc: true, throwOnOverlap: false, requireBothHoldouts: true));
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        }
    }

    // 2. EvalVal empty-dir / missing-dir failure
    [Fact]
    public void EvalVal_FailsLoudlyOnMissingOrEmptyValidationDirectory()
    {
        string temp = CreateTempDir();
        try
        {
            string modelPath = Path.Combine(temp, "model.bin");
            using (FileStream fs = File.Create(modelPath))
            {
                MakeSyntheticWeights().Write(fs);
            }

            string missingDir = Path.Combine(temp, "missing");
            Assert.Throws<DirectoryNotFoundException>(() =>
                Trainer::Stello.Trainer.ValAuditCommand.RunEvalVal(Trainer::Stello.BookTool.Options.Parse(
                    ["--model", modelPath, "--val-dir", missingDir, "--max-sib-per-discs", "0"])));

            string emptyDir = Path.Combine(temp, "empty");
            Directory.CreateDirectory(emptyDir);
            Assert.Throws<InvalidDataException>(() =>
                Trainer::Stello.Trainer.ValAuditCommand.RunEvalVal(Trainer::Stello.BookTool.Options.Parse(
                    ["--model", modelPath, "--val-dir", emptyDir, "--max-sib-per-discs", "0"])));
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        }
    }

    // 3. RegretMetrics.ScoreRoot shuffle invariance + FixedPlacementMinimax vs brute-force exhaustive oracle
    [Fact]
    public void RegretMetrics_ScoreRootIsOrderInvariantAndMinimaxMatchesBruteForceOracle()
    {
        // Tied top predictions: 3 children tied at pred=500 with true scores [400, 400, 100], plus a non-top child pred=200, true=400.
        // Expected: bestTrue=400, tied losses = [0, 0, 3.0], mean loss = 1.0, bestCredit = 2/3, tieCount = 3.
        int[] basePred = [500, 500, 500, 200];
        int[] baseTrue = [400, 400, 100, 400];
        int[][] perms =
        [
            [0, 1, 2, 3],
            [2, 1, 0, 3],
            [3, 2, 0, 1],
            [1, 3, 2, 0],
        ];
        foreach (int[] p in perms)
        {
            int[] pr = p.Select(i => basePred[i]).ToArray();
            int[] tr = p.Select(i => baseTrue[i]).ToArray();
            var rsInt = Trainer::Stello.Trainer.RegretMetrics.ScoreRoot(pr, tr);
            Assert.Equal(3, rsInt.TieCount);
            Assert.InRange(Math.Abs(rsInt.LossDiscs - 1.0), 0, 1e-12);
            Assert.InRange(Math.Abs(rsInt.BestCredit - (2.0 / 3.0)), 0, 1e-12);

            double[] prD = pr.Select(x => (double)x).ToArray();
            var rsDbl = Trainer::Stello.Trainer.RegretMetrics.ScoreRoot(prD, tr);
            Assert.Equal(3, rsDbl.TieCount);
            Assert.InRange(Math.Abs(rsDbl.LossDiscs - 1.0), 0, 1e-12);
            Assert.InRange(Math.Abs(rsDbl.BestCredit - (2.0 / 3.0)), 0, 1e-12);
        }

        EvalWeights weights = MakeSyntheticWeights(42);

        // Case A: Midgame position at depths 1, 2, 3
        Board start = Board.Initial;
        var b1 = start.Play(Player.Black, Square.Parse("d3"))
                      .Play(Player.White, Square.Parse("c5"))
                      .Play(Player.Black, Square.Parse("f6"));
        foreach (int depth in new[] { 1, 2, 3 })
        {
            int ab = Trainer::Stello.Trainer.RegretMetrics.FixedPlacementMinimax(weights, b1.White, b1.Black, depth);
            int bf = BruteForceFixedPlacementMinimax(weights, b1.White, b1.Black, depth);
            Assert.Equal(bf, ab);
        }

        // Case B: Forced pass (own has 0 legal moves, opp has legal moves) — pass must NOT consume a ply!
        // Construct clean pass: own = b1 (bit 1), opp = a1 (bit 0) -> own has NO legal moves; opp at a1 can play c1 (bit 2) flipping b1!
        ulong passOwn = 1UL << 1;
        ulong passOpp = 1UL << 0;
        Assert.Equal(0UL, Bitboards.LegalMoves(passOwn, passOpp));
        Assert.NotEqual(0UL, Bitboards.LegalMoves(passOpp, passOwn));
        foreach (int depth in new[] { 1, 2 })
        {
            int ab = Trainer::Stello.Trainer.RegretMetrics.FixedPlacementMinimax(weights, passOwn, passOpp, depth);
            int bf = BruteForceFixedPlacementMinimax(weights, passOwn, passOpp, depth);
            Assert.Equal(bf, ab);
            // Passing reverses sign and keeps remaining depth unchanged
            int oppDirect = Trainer::Stello.Trainer.RegretMetrics.FixedPlacementMinimax(weights, passOpp, passOwn, depth);
            Assert.Equal(-oppDirect, ab);
        }

        // Case C: Forced 1-move placement MUST consume 1 ply (both wipeout and non-wipeout)!
        ulong f1Own = 1UL << 0;
        ulong f1Opp = 1UL << 1;
        Assert.Equal(1, BitOperations.PopCount(Bitboards.LegalMoves(f1Own, f1Opp)));
        int abForced = Trainer::Stello.Trainer.RegretMetrics.FixedPlacementMinimax(weights, f1Own, f1Opp, 1);
        int bfForced = BruteForceFixedPlacementMinimax(weights, f1Own, f1Opp, 1);
        Assert.Equal(bfForced, abForced);
        Assert.Equal(Trainer::Stello.Trainer.RegretMetrics.WinScore + 64, abForced);

        // Non-wipeout forced 1-move placement: own={a1,d4}, opp={b1,e4,d5,c4} -> wait: let's construct explicitly:
        // own = a1 (0), opp = b1 (1) | b2 (9) | c2 (10) -> own has ONLY legal move c1 (2) (since d2/a3 not reachable? Wait: a1->b2->c3 is legal too!).
        // Better: own = a1 (0), opp = b1 (1) | h8 (63) -> own has ONLY legal move c1 (2)! After c1, own={a1,b1,c1}, opp={h8} (non-wipeout, opp has 0 moves -> double pass? Give opp g8/f8 or a2/a3!).
        // own = a1 (0) | a4 (24), opp = b1 (1) | h8 (63) | a5 (32) -> Wait: a4->a5->a6 would also be legal.
        // Simplest exact non-wipeout forced 1-move:
        // own = a1 (0), opp = b1 (1) | d1 (3) | e1 (4) -> own has ONLY legal move c1 (2)!
        // After c1, own={a1,b1,c1}, opp={d1,e1} -> opp (d1,e1) has legal move f1? No, opp at d1 flips c1,b1,a1? No, a1 is corner!
        // Put opp at b1 (1) | c2 (10) | d1 (3) -> after own plays c1 (2): cOwn (opp) = {c2, d1}, cOpp (own) = {a1, b1, c1}; cOwn has legal moves? d1->c1->b1->a1 no, c2->b1? no.
        // Put own = a1 (0), opp = b1 (1) | d1 (3) | c2 (10) | d3 (19):
        // Legal for own (only a1): b1->c1 (2)! (No diagonal a1->b2 since b2 empty; no vertical a1->a2 since a2 empty).
        // After c1 (2): nextOwn = {d1, c2, d3}, nextOpp = {a1, b1, c1}.
        // Legal for nextOwn: c2->b1? No; d1->c1,b1->a1? No; put nextOwn at b2 (9) no that makes a1->b2->c3 legal.
        // Put nextOwn at d2 (11): from d2 (11), diagonal d2->c1->b0? no. Put nextOwn at c3 (18) + c2 (10)? No, c2 is nextOwn, c1 is nextOpp -> c3 is empty? Wait: c2 nextOwn, c1 nextOpp -> no!
        // Put nextOwn at e2 (12)? Even simpler: own = a1 (0), opp = b1 (1) | b3 (17) | c3 (18) | d3 (19):
        // Wait: after c1 (2), nextOpp = {a1,b1,c1}. If nextOwn has {b3, c3, d3} and we also put b2 in nextOpp? Wait: own={a1, c2 (10)}? Let's just use own={a1 (0)}, opp={b1 (1), b2 (9)?? No}.
        // Actually: own = b1 (1), opp = c1 (2) | d1 (3) | a2 (8) -> wait: own has legal moves a1? No (a1 not flipping c1); d1? No; e1 (4)! Only e1 (4) is legal for own!
        // Let's verify: own = b1 (1), opp = c1 (2) | d1 (3) | f2 (13).
        // Legal for own (b1): right -> c1, d1 -> e1 (4) is legal! Any other neighbor of b1: a1(empty), a2(empty), b2(empty), c2(empty). So ONLY e1 (4) is legal!
        // After own plays e1 (4): nextOpp = {b1,c1,d1,e1}, nextOwn = {f2}. Still no move for nextOwn.
        // Add opp at e2 (12) -> neighbor of b1 is NOT e2, so own STILL has ONLY e1 (4)! Wait: after e1 (4), nextOpp = {b1,c1,d1,e1}, nextOwn = {e2, f2} -> nextOwn at e2 cannot flip e1 (no e0).
        // Add opp at f1 (5)?? No, then e1 isn't empty? No, f1 is after e1! If opp = {c1, d1, f1}, own at b1 still flips c1,d1 -> e1 (4)!Wait: e1 is empty, so b1->c1,d1->e1 is legal!
        // And after own plays e1: nextOpp = {b1,c1,d1,e1}, nextOwn = {f1} -> NOW nextOwn at f1 flips e1,d1,c1,b1 -> a1 (0) IS LEGAL!
        ulong nfOwn = 1UL << 1; // b1
        ulong nfOpp = (1UL << 2) | (1UL << 3) | (1UL << 5); // c1, d1, f1
        Assert.Equal(1, BitOperations.PopCount(Bitboards.LegalMoves(nfOwn, nfOpp)));
        int abNf1 = Trainer::Stello.Trainer.RegretMetrics.FixedPlacementMinimax(weights, nfOwn, nfOpp, 1);
        int bfNf1 = BruteForceFixedPlacementMinimax(weights, nfOwn, nfOpp, 1);
        Assert.Equal(bfNf1, abNf1);
        // At depth=1, forced move e1 consumes the 1 ply -> leaf evaluated statically (NOT wipeout +WinScore)!
        Assert.InRange(abNf1, -6400, 6400);
        // At depth=2, forced move e1 consumes 1 ply, then opp plays a1 (wipeout) -> exact loss -(WinScore+64)!
        int abNf2 = Trainer::Stello.Trainer.RegretMetrics.FixedPlacementMinimax(weights, nfOwn, nfOpp, 2);
        int bfNf2 = BruteForceFixedPlacementMinimax(weights, nfOwn, nfOpp, 2);
        Assert.Equal(bfNf2, abNf2);
        Assert.Equal(-(Trainer::Stello.Trainer.RegretMetrics.WinScore + 64), abNf2);

        // Case D: Wipeout and double-pass terminal
        Assert.Equal(-(Trainer::Stello.Trainer.RegretMetrics.WinScore + 64),
            Trainer::Stello.Trainer.RegretMetrics.FixedPlacementMinimax(weights, 0UL, 1UL, 2));
        Assert.Equal(Trainer::Stello.Trainer.RegretMetrics.WinScore + 64,
            Trainer::Stello.Trainer.RegretMetrics.FixedPlacementMinimax(weights, 1UL, 0UL, 2));
        // Double pass (adjacent same color / isolated discs with no legal moves for either)
        ulong termOwn = (1UL << 0) | (1UL << 7);
        ulong termOpp = 1UL << 63;
        Assert.Equal(0UL, Bitboards.LegalMoves(termOwn, termOpp));
        Assert.Equal(0UL, Bitboards.LegalMoves(termOpp, termOwn));
        int abTerm = Trainer::Stello.Trainer.RegretMetrics.FixedPlacementMinimax(weights, termOwn, termOpp, 3);
        int bfTerm = BruteForceFixedPlacementMinimax(weights, termOwn, termOpp, 3);
        Assert.Equal(bfTerm, abTerm);
        Assert.Equal(Trainer::Stello.Trainer.RegretMetrics.WinScore + 62, abTerm); // own=2, opp=1, empty=61 -> FinalScore = +62 (winner gets empties)
    }

    // 4. SelfPlay --workers 1 vs 4 determinism + forced-pass ply-8 capture parity
    [Fact]
    public void SelfPlay_IsDeterministicAcrossWorkersAndCapturesPly8BeforePassSwap()
    {
        string temp = CreateTempDir();
        try
        {
            // Verify forced-pass ply-8 capture parity:
            // Replay a known 8-ply forced-pass line (d3c3b3a3a4a2b2a1 -> after placement 8, next player has 0 legal moves!)
            // First find any real 8-ply forced-pass line by quick DFS from d3 (only takes ~10ms).
            string? forcedPassLine = FindAnyForcedPassPly8Line();
            Assert.NotNull(forcedPassLine);

            Board b = Board.Initial;
            Player player = Player.Black;
            Trainer::Stello.Trainer.BoardKey capturedKey = default;
            int plies = 0;
            for (int i = 0; i < forcedPassLine!.Length; i += 2)
            {
                Square sq = Square.Parse(forcedPassLine.Substring(i, 2));
                b = b.Play(player, sq);
                plies++;
                player = player.Opponent();
                if (plies == 8)
                {
                    // Capture BEFORE forced-pass swap (exact ConvertCommand convention)
                    capturedKey = Trainer::Stello.Trainer.BoardKey.Of(b.Discs(player), b.Discs(player.Opponent()));
                    Assert.Equal(0UL, b.LegalMoves(player));
                }

                if (b.LegalMoves(player) == 0 && b.LegalMoves(player.Opponent()) != 0)
                {
                    player = player.Opponent();
                }
            }

            Assert.True(Trainer::Stello.Trainer.Provenance.TryCapturePly8Family(forcedPassLine, out Trainer::Stello.Trainer.BoardKey helperKey, out _, out _));
            Assert.Equal(capturedKey, helperKey);

            // Verify swapped board would have given a DIFFERENT canonical key!
            var swappedKey = Trainer::Stello.Trainer.BoardKey.Of(b.Discs(player), b.Discs(player.Opponent()));
            Assert.NotEqual(swappedKey, capturedKey);

            // Now test SelfPlay determinism across --workers 1 vs --workers 4 on fixed openings
            string emptyData = Path.Combine(temp, "empty-data");
            Directory.CreateDirectory(emptyData);
            string openingsPath = Path.Combine(temp, "openings.txt");
            File.WriteAllLines(openingsPath, [
                "d3c5f6f5e6e3c4c3",
                "d3c5f6f5e6c3d2c4",
                "d3c3c4c5d6f4f5e6",
                "d3c5d6e3f4c4c3b4",
            ]);

            string out1 = Path.Combine(temp, "w1");
            string out4 = Path.Combine(temp, "w4");
            string[] commonArgs =
            [
                "--data", emptyData,
                "--games", "4",
                "--min-discs", "14",
                "--max-discs", "20",
                "--roots-per-discs", "100",
                "--val-per-discs", "0",
                "--sibs-per-discs", "0",
                "--val-sibs-per-discs", "0",
                "--play-depth", "2",
                "--mid-depth", "2",
                "--low-depth", "2",
                "--exact-empties", "6",
                "--hash-bits", "14",
                "--seed", "12345",
                "--book-seeds", "off",
                "--fixed-openings", openingsPath,
                "--write-prov", "on",
                "--overwrite", "on",
            ];

            int rc1 = Trainer::Stello.Trainer.GenerateA1Command.SelfPlay(
                Trainer::Stello.BookTool.Options.Parse([.. commonArgs, "--out", out1, "--workers", "1"]));
            int rc4 = Trainer::Stello.Trainer.GenerateA1Command.SelfPlay(
                Trainer::Stello.BookTool.Options.Parse([.. commonArgs, "--out", out4, "--workers", "4"]));
            Assert.Equal(0, rc1);
            Assert.Equal(0, rc4);

            string[] files1 = Directory.GetFiles(out1).Select(Path.GetFileName).Order().ToArray()!;
            string[] files4 = Directory.GetFiles(out4).Select(Path.GetFileName).Order().ToArray()!;
            Assert.Equal(files1, files4);
            Assert.True(files1.Length > 0, "Expected at least one .lab and .prov file from SelfPlay.");
            foreach (string fn in files1)
            {
                byte[] b1Bytes = File.ReadAllBytes(Path.Combine(out1, fn));
                byte[] b4Bytes = File.ReadAllBytes(Path.Combine(out4, fn));
                Assert.Equal(b1Bytes, b4Bytes);
            }
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        }
    }

    private static string? FindAnyForcedPassPly8Line()
    {
        string? found = null;
        var moves = new Square[8];
        void Dfs(Board b, Player p, int ply)
        {
            if (found is not null) return;
            ulong legal = b.LegalMoves(p);
            if (ply == 8)
            {
                if (legal == 0 && b.LegalMoves(p.Opponent()) != 0)
                {
                    found = string.Concat(moves.Select(m => m.ToString()));
                }

                return;
            }

            if (legal == 0)
            {
                return;
            }

            if (ply == 0)
            {
                Square d3 = Square.Parse("d3");
                moves[0] = d3;
                Dfs(b.Play(p, d3), p.Opponent(), 1);
                return;
            }

            // Bias toward edge/corner lines by picking lower/corner squares first
            ulong m = legal;
            while (m != 0 && found is null)
            {
                int sqIdx = BitOperations.TrailingZeroCount(m);
                m &= m - 1;
                var sq = new Square(sqIdx);
                moves[ply] = sq;
                Dfs(b.Play(p, sq), p.Opponent(), ply + 1);
            }
        }

        Dfs(Board.Initial, Player.Black, 0);
        return found;
    }

    // 5. TrainCommand: 137-slot boundary & masked-control equality, full Adam reset, exact pairNorm, pair-focus-norm parent
    [Fact]
    public void TrainCommand_Mob2dBoundary_FullAdamReset_ExactPairNorm_AndParentFocusNorm()
    {
        // 5A. 137-slot boundary & masked-control equality (< 1e-12)
        int mob2dSize = EvalWeights.Mobility2DResidualsPerStage; // 256
        int basePattern = 10;
        int mob1d = EvalWeights.MobilityWeightsPerStage;
        int mob2dStart = basePattern + mob1d;
        int mob2dEnd = mob2dStart + mob2dSize;
        int baseCount = mob2dEnd;
        int extCount = baseCount + 137;

        int[] baseFb = [0, basePattern, basePattern + EvalWeights.MobilitySlotsPerSide, mob2dStart];
        int[] extFb = [.. baseFb, baseCount, baseCount + 65, baseCount + 65 + 36];

        var rng = new Random(7);
        int nTrain = 40;
        var scores = new float[nTrain];
        var encBase = new Trainer::Stello.Trainer.TrainCommand.Encoded(nTrain, baseFb, scores);
        var encExt = new Trainer::Stello.Trainer.TrainCommand.Encoded(nTrain, extFb, scores);
        for (int i = 0; i < nTrain; i++)
        {
            ushort f0 = (ushort)rng.Next(basePattern);
            ushort f1 = (ushort)rng.Next(EvalWeights.MobilitySlotsPerSide);
            ushort f2 = (ushort)rng.Next(EvalWeights.MobilitySlotsPerSide);
            ushort f3 = (ushort)rng.Next(mob2dSize);
            scores[i] = (float)(f0 - 4.5 + 0.1 * (f1 - f2));

            Span<ushort> rb = encBase.Row(i);
            rb[0] = f0; rb[1] = f1; rb[2] = f2; rb[3] = f3;

            Span<ushort> re = encExt.Row(i);
            re[0] = f0; re[1] = f1; re[2] = f2; re[3] = f3;
            re[4] = (ushort)(i % 65);
            re[5] = (ushort)(i % 36);
            re[6] = (ushort)((i * 3) % 36);
        }

        var cfg = new Trainer::Stello.Trainer.TrainCommand.TrainConfig(
            "", 1000, 12, 50, 0, 25, 0.1, 1.0, 5, 1, 16, 0, true,
            null, ["new"], null, ["new"], 1.0, null, "new",
            null, "sib", 0.0, 1.0, null, true, false, false,
            "off", 0.0, 20.0, -1, 1.0, Mobility2D: true, Mob2dPrior: 100.0);

        bool[] maskExt = [false, false, false, false, true, true, true];
        (double[] wBase, _, _, _) = Trainer::Stello.Trainer.TrainCommand.Fit1(
            baseCount, encBase, encBase, null, cfg, mob2dStart: mob2dStart, mob2dEnd: mob2dEnd);
        (double[] wExt, _, _, _) = Trainer::Stello.Trainer.TrainCommand.Fit1(
            extCount, encExt, encExt, null, cfg, skipFeatureMask: maskExt, mob2dStart: mob2dStart, mob2dEnd: mob2dEnd);

        for (int i = 0; i < baseCount; i++)
        {
            Assert.InRange(Math.Abs(wBase[i] - wExt[i]), 0.0, 1e-12);
        }

        for (int i = baseCount; i < extCount; i++)
        {
            Assert.Equal(0.0, wExt[i]);
        }

        // 5B. Full Adam reset (m, v, and adamStep reset on LR halving):
        // Train 1 weight on a tiny problem where validation disagrees with train so patience=1 halves LR immediately on loop 2.
        // Loop 1 moves weight from 0 -> w1 (val worsens vs initial=0? Wait: initialWeights=0 sets bestMse = Error(0, val)!).
        // With train target = +10 and val target = -10, loop 1 moves positive -> val MSE > bestMse -> sinceBest=1 == patience ->
        // step halves to rate/2, weights reset to 0, m=0, v=0, adamStep=0!
        // Then loop 2 runs with step=rate/2 and fresh Adam (adamStep=1, m=0, v=0), which MUST produce the exact same
        // update as a fresh 1-loop Fit1 started with rate/2!
        int[] oneFb = [0];
        var tr1 = new Trainer::Stello.Trainer.TrainCommand.Encoded(1, oneFb, [10.0f]);
        tr1.Row(0)[0] = 0;
        var va1 = new Trainer::Stello.Trainer.TrainCommand.Encoded(1, oneFb, [0.4f]);
        va1.Row(0)[0] = 0;

        // Loop 1 with rate=2.0 overshoots 0.4 (lands at +2.0, err=1.6 > 0.4) -> resets to 0 with step=1.0!
        // Loop 2 with step=1.0 overshoots 0.4 (lands at +1.0, err=0.6 > 0.4) -> resets to 0 with step=0.5!
        // Loop 3 with step=0.5 lands at +0.5 (err=0.1 < 0.4) -> must match a fresh 1-loop Fit1 at rate=0.5 to < 1e-12!
        var cfgReset = cfg with { Mobility = false, Mobility2D = false, Loops = 3, Rate = 2.0, Patience = 1, Prior = 0.0, EgaroucidLr = false, LrMode = "stello", ResetAdam = true };
        (double[] wReset, _, _, _) = Trainer::Stello.Trainer.TrainCommand.Fit1(
            1, tr1, va1, null, cfgReset, initialWeights: [0.0]);
        var cfgFresh = cfgReset with { Loops = 1, Rate = 0.5 };
        (double[] wFresh, _, _, _) = Trainer::Stello.Trainer.TrainCommand.Fit1(
            1, tr1, va1, null, cfgFresh, initialWeights: [0.0]);
        Assert.InRange(Math.Abs(wReset[0] - 0.5), 0.0, 1e-6);
        Assert.InRange(Math.Abs(wReset[0] - wFresh[0]), 0.0, 1e-12);

        // 5C. Exact squared-multiplicity pairNorm:
        // Two symmetric feature slots sharing featureBase=0:
        // Child A has [w0, w0], Child B has [w1, w2] -> delta[w0]=+2 -> diag[w0] = 4 * lambda!
        // Child C has [w3, w4], Child D has [w4, w3] (swapped!) -> delta[w3]=0, delta[w4]=0 -> diag[w3]=0, diag[w4]=0!
        var pairEnc = new Trainer::Stello.Trainer.TrainCommand.Encoded(4, [0, 0], [0f, 0f, 0f, 0f]);
        pairEnc.Row(0)[0] = 0; pairEnc.Row(0)[1] = 0; // A
        pairEnc.Row(1)[0] = 1; pairEnc.Row(1)[1] = 2; // B
        pairEnc.Row(2)[0] = 3; pairEnc.Row(2)[1] = 4; // C
        pairEnc.Row(3)[0] = 4; pairEnc.Row(3)[1] = 3; // D

        const float lam = 1.5f;
        var sibPairData = new Trainer::Stello.Trainer.TrainCommand.SiblingPairData
        {
            Children = pairEnc,
            Pairs =
            [
                new Trainer::Stello.Trainer.TrainCommand.SiblingPair(0, 1, 2.0f, lam),
                new Trainer::Stello.Trainer.TrainCommand.SiblingPair(2, 3, 2.0f, lam),
            ],
            SkippedTies = 0,
        };
        double[] diag = Trainer::Stello.Trainer.TrainCommand.ComputePairNormDiagonal(5, sibPairData);
        Assert.InRange(Math.Abs(diag[0] - 4.0 * lam), 0.0, 1e-9);
        Assert.InRange(Math.Abs(diag[1] - 1.0 * lam), 0.0, 1e-9);
        Assert.InRange(Math.Abs(diag[2] - 1.0 * lam), 0.0, 1e-9);
        Assert.Equal(0.0, diag[3]);
        Assert.Equal(0.0, diag[4]);

        // 5D. --pair-focus-norm parent exact sum preservation
        // Parent scores (-ScoreDiscs): c0=+10, c1=+8, c2=+5, c3=-10.
        // Reliable pairs (gap > 1.0):
        // (0,1): min(0,2)<=4, |10-8|=2<=6 -> FOCUSED
        // (0,2): min(0,5)<=4, |10-5|=5<=6 -> FOCUSED
        // (0,3): min(0,20)<=4, |10-(-10)|=20>6 -> unfocused
        // (1,2): min(2,5)<=4, |8-5|=3<=6 -> FOCUSED
        // (1,3): unfocused
        // (2,3): unfocused
        static Trainer::Stello.Trainer.LabeledSample Child(short childScoreCenti) =>
            new(1UL, 2UL, childScoreCenti, Trainer::Stello.Trainer.LabeledKind.ExactEndgame, 20, Trainer::Stello.Trainer.LabeledSource.SelfPlaySibling, 0, 0);

        var grp = new Trainer::Stello.Trainer.SiblingGroup(20, 0, [Child(-1000), Child(-800), Child(-500), Child(1000)]);
        const double baseLam = 0.25;
        var built = Trainer::Stello.Trainer.TrainCommand.BuildParentPairs(grp, 0, baseLam, 1.0, 1.0, "parent", out int skipped);
        Assert.Equal(0, skipped);
        Assert.Equal(6, built.Count);
        double totalWeight = built.Sum(p => (double)p.Lambda);
        Assert.InRange(Math.Abs(totalWeight - 6 * baseLam), 0.0, 1e-5);
        // Focused pair (0,1) must be exactly 2x unfocused pair (0,3)
        float lamFocused = built.Single(p => p.ChildA == 0 && p.ChildB == 1).Lambda;
        float lamUnfocused = built.Single(p => p.ChildA == 0 && p.ChildB == 3).Lambda;
        Assert.InRange(Math.Abs(lamFocused - 2.0 * lamUnfocused), 0.0, 1e-5);
    }

    // 6. MatchJournal.Resume hash mismatch rejection & MpcCommand --split mpc empty failure
    [Fact]
    public void MatchJournal_RejectsHashMismatchesAndMpcCommandRejectsEmptyMpcSplit()
    {
        string temp = CreateTempDir();
        try
        {
            // 6A. MatchJournal hash mismatch rejection
            string gamesPath = Path.Combine(temp, "match_hash.games.jsonl");
            List<string> starts = ["d3"];
            var saved = MatchRunSettings.Create("time-ms=100", "time-ms=100", starts,
                engineDllSha256: "DLL_HASH_1", evalASha256: "EVAL_A_1", evalBSha256: "EVAL_B_1");
            using (MatchJournal j = MatchJournal.Create(gamesPath, saved, starts))
            {
                j.Append(new MatchGameRecord(MatchJournal.FormatVersion, saved, 0, 0, "d3",
                    new MatchGameData(Player.Black, 0, default, default)));
            }

            // Matching hashes resume cleanly
            using (MatchJournal ok = MatchJournal.Resume(gamesPath, saved, starts))
            {
                Assert.Single(ok.AFirstGames(), g => g is not null);
            }

            // Changed EngineDllSha256 fails
            var badDll = MatchRunSettings.Create("time-ms=100", "time-ms=100", starts,
                engineDllSha256: "DLL_HASH_2", evalASha256: "EVAL_A_1", evalBSha256: "EVAL_B_1");
            Assert.Throws<InvalidDataException>(() => MatchJournal.Resume(gamesPath, badDll, starts));

            // Changed EvalASha256 fails
            var badEvalA = MatchRunSettings.Create("time-ms=100", "time-ms=100", starts,
                engineDllSha256: "DLL_HASH_1", evalASha256: "EVAL_A_2", evalBSha256: "EVAL_B_1");
            Assert.Throws<InvalidDataException>(() => MatchJournal.Resume(gamesPath, badEvalA, starts));

            // Changed EvalBSha256 fails
            var badEvalB = MatchRunSettings.Create("time-ms=100", "time-ms=100", starts,
                engineDllSha256: "DLL_HASH_1", evalASha256: "EVAL_A_1", evalBSha256: "EVAL_B_2");
            Assert.Throws<InvalidDataException>(() => MatchJournal.Resume(gamesPath, badEvalB, starts));

            // 6B. MpcCommand --split mpc fails loudly when Split.Mpc is empty (even if Split.Test exists!)
            //     and rejects invocations missing explicit --family-manifest / --allowed-roles MPC_EXPOSED / --out.
            string mpcDir = Path.Combine(temp, "mpc-data");
            Directory.CreateDirectory(mpcDir);
            var buf = new byte[Trainer::Stello.Trainer.Sample.Bytes];
            new Trainer::Stello.Trainer.Sample(Board.Initial.Black, Board.Initial.White, 0).Write(buf);
            File.WriteAllBytes(Path.Combine(mpcDir, Trainer::Stello.Trainer.TrainingData.FileName(Trainer::Stello.Trainer.Split.Test, 20)), buf);
            File.WriteAllBytes(Path.Combine(mpcDir, Trainer::Stello.Trainer.TrainingData.FileName(Trainer::Stello.Trainer.Split.Test, 40)), buf);

            var exRunImplicit = Assert.Throws<Trainer::Stello.Trainer.StreamContractViolationException>(() =>
                Trainer::Stello.Trainer.MpcCommand.Run(Trainer::Stello.BookTool.Options.Parse(
                    ["--data", mpcDir, "--split", "mpc", "--from", "20", "--to", "20"])));
            Assert.Equal(Trainer::Stello.Trainer.StreamFaultCode.MixedOrImplicitReaderRejected, exRunImplicit.FaultCode);

            var exEndImplicit = Assert.Throws<Trainer::Stello.Trainer.StreamContractViolationException>(() =>
                Trainer::Stello.Trainer.MpcCommand.RunEnd(Trainer::Stello.BookTool.Options.Parse(
                    ["--data", mpcDir, "--split", "mpc", "--from", "40", "--to", "40"])));
            Assert.Equal(Trainer::Stello.Trainer.StreamFaultCode.MixedOrImplicitReaderRejected, exEndImplicit.FaultCode);

            string mfPath = Path.Combine(temp, "mini-manifest.tsv");
            var famKey = Trainer::Stello.Trainer.BoardKey.Of(Board.Initial.Black, Board.Initial.White);
            File.WriteAllLines(mfPath, [
                "fam_hash\tmin_own\tmin_opp\tv6_split\trole\td3_line",
                $"{famKey.FamilyHash:x16}\t{famKey.MinOwn:x16}\t{famKey.MinOpp:x16}\tMpc\tMPC_EXPOSED\td3c5f6f5e6c6",
            ]);
            var miniManifest = Trainer::Stello.Trainer.FamilyPartitionManifest.Load(mfPath, requireComplete: false);

            var exEmpty20 = Assert.Throws<Trainer::Stello.Trainer.StreamContractViolationException>(() =>
                Trainer::Stello.Trainer.MpcCommand.LoadVerifiedMpcPositions(
                    mpcDir, Trainer::Stello.Trainer.Split.Mpc, 20, 20, 10, miniManifest, [Trainer::Stello.Trainer.FamilyRole.MpcExposed]));
            Assert.Equal(Trainer::Stello.Trainer.StreamFaultCode.MissingShard, exEmpty20.FaultCode);

            var exEmpty40 = Assert.Throws<Trainer::Stello.Trainer.StreamContractViolationException>(() =>
                Trainer::Stello.Trainer.MpcCommand.LoadVerifiedMpcPositions(
                    mpcDir, Trainer::Stello.Trainer.Split.Mpc, 40, 40, 10, miniManifest, [Trainer::Stello.Trainer.FamilyRole.MpcExposed]));
            Assert.Equal(Trainer::Stello.Trainer.StreamFaultCode.MissingShard, exEmpty40.FaultCode);
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        }
    }

    // 7. ConvertCommand.ScrubHoldouts removes D4-rotated board transpositions in lockstep with .prov
    [Fact]
    public void ConvertCommand_ScrubHoldoutsRemovesD4BoardTranspositionsInLockstepWithProv()
    {
        string temp = CreateTempDir();
        try
        {
            static void WriteBinAndProv(string dir, string prefix, int d, Trainer::Stello.Trainer.Sample[] samples, ulong[] gameIds)
            {
                string binPath = Path.Combine(dir, $"{prefix}-d{d:00}.bin");
                var buf = new byte[samples.Length * Trainer::Stello.Trainer.Sample.Bytes];
                for (int i = 0; i < samples.Length; i++)
                {
                    samples[i].Write(buf.AsSpan(i * Trainer::Stello.Trainer.Sample.Bytes, Trainer::Stello.Trainer.Sample.Bytes));
                }

                File.WriteAllBytes(binPath, buf);
                var provs = new Trainer::Stello.Trainer.ProvenanceRecord[samples.Length];
                for (int i = 0; i < samples.Length; i++)
                {
                    provs[i] = new Trainer::Stello.Trainer.ProvenanceRecord(
                        GameId: gameIds[i], FamMinOwn: gameIds[i], FamMinOpp: gameIds[i] + 1, TeacherConfigHash: 1,
                        RootId: (uint)i, SamplingProb: 1f, UncertaintyCenti: 0, ChildSquare: 255, ActualSide: 0,
                        PassFlags: 0, RequestedDepth: 0, AchievedDepth: 0, RoleId: 0, Kind: 0, Source: 0, Stage: (byte)d, SplitId: 0);
                }

                Trainer::Stello.Trainer.ProvenanceRecord.WriteAll(Trainer::Stello.Trainer.ProvenanceRecord.SidecarPath(binPath), provs);
            }

            const int d = 20;
            // Distinct canonical boards (each with 20 discs is not required by ScrubHoldouts, just distinct own/opp pairs)
            ulong tOwn = 0x00000000000000FFUL, tOpp = 0x000000000000FF00UL;
            ulong mOwn = 0x0000000000FF0000UL, mOpp = 0x00000000FF000000UL;
            ulong vOwn = 0x000000FF00000000UL, vOpp = 0x0000FF0000000000UL;
            ulong kOwn = 0x00FF000000000000UL, kOpp = 0xFF00000000000000UL;

            // D4-transposed versions of test, mpc, validation boards
            ulong tRotOwn = Trainer::Stello.Trainer.TrainingData.Transpose(tOwn);
            ulong tRotOpp = Trainer::Stello.Trainer.TrainingData.Transpose(tOpp);
            ulong mRotOwn = Trainer::Stello.Trainer.TrainingData.FlipVertical(mOwn);
            ulong mRotOpp = Trainer::Stello.Trainer.TrainingData.FlipVertical(mOpp);
            ulong vRotOwn = Trainer::Stello.Trainer.TrainingData.FlipHorizontal(vOwn);
            ulong vRotOpp = Trainer::Stello.Trainer.TrainingData.FlipHorizontal(vOpp);

            WriteBinAndProv(temp, "test", d, [new(tOwn, tOpp, 2)], [101]);
            WriteBinAndProv(temp, "mpc", d, [new(mOwn, mOpp, -2)], [201]);
            WriteBinAndProv(temp, "validation", d, [new(tRotOwn, tRotOpp, 4), new(vOwn, vOpp, 6)], [301, 302]);
            WriteBinAndProv(temp, "train", d, [new(tRotOwn, tRotOpp, 1), new(mRotOwn, mRotOpp, 2), new(vRotOwn, vRotOpp, 3), new(kOwn, kOpp, 8)], [401, 402, 403, 404]);

            var counts = new Dictionary<(string Prefix, int Discs), long>
            {
                [("test", d)] = 1,
                [("mpc", d)] = 1,
                [("validation", d)] = 2,
                [("train", d)] = 4,
            };
            var fams = new Dictionary<string, HashSet<Trainer::Stello.Trainer.BoardKey>>(StringComparer.Ordinal)
            {
                ["train"] = [], ["validation"] = [], ["val_dev_exact"] = [], ["val_dev_play"] = [], ["test"] = [], ["mpc"] = [],
            };

            Dictionary<string, long> removed = Trainer::Stello.Trainer.ConvertCommand.ScrubHoldouts(temp, hasProv: true, workers: 2, counts, fams);
            Assert.Equal(1, removed["validation"]);
            Assert.Equal(3, removed["train"]);
            Assert.Equal(1, counts[("validation", d)]);
            Assert.Equal(1, counts[("train", d)]);

            // Verify lockstep .bin and .prov contents
            var valRem = Trainer::Stello.Trainer.TrainingData.Load(temp, Trainer::Stello.Trainer.Split.Validation, d);
            Assert.Single(valRem);
            Assert.Equal((sbyte)6, valRem[0].Score);
            var valProv = Trainer::Stello.Trainer.ProvenanceRecord.ReadAll(
                Trainer::Stello.Trainer.ProvenanceRecord.SidecarPath(Path.Combine(temp, $"validation-d{d:00}.bin")));
            Assert.Single(valProv);
            Assert.Equal(302UL, valProv[0].GameId);

            var trRem = Trainer::Stello.Trainer.TrainingData.Load(temp, Trainer::Stello.Trainer.Split.Train, d);
            Assert.Single(trRem);
            Assert.Equal((sbyte)8, trRem[0].Score);
            var trProv = Trainer::Stello.Trainer.ProvenanceRecord.ReadAll(
                Trainer::Stello.Trainer.ProvenanceRecord.SidecarPath(Path.Combine(temp, $"train-d{d:00}.bin")));
            Assert.Single(trProv);
            Assert.Equal(404UL, trProv[0].GameId);
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        }
    }

    [Fact]
    public void PreserveRefMass_HoldsScalarMassAndHandlesBgOnly()
    {
        string temp = Path.Combine(Path.GetTempPath(), $"sp05-refmass-{Guid.NewGuid():N}");
        string bgDir = Path.Combine(temp, "bg");
        string e1Dir = Path.Combine(temp, "e1");
        string e2Dir = Path.Combine(temp, "e2");
        Directory.CreateDirectory(bgDir);
        Directory.CreateDirectory(e1Dir);
        Directory.CreateDirectory(e2Dir);
        try
        {
            const int d = 44;
            const int dBgOnly = 60;

            static void WriteBin(string dir, int disc, Trainer::Stello.Trainer.Sample[] samples)
            {
                string p = Path.Combine(dir, $"train-d{disc:00}.bin");
                var buf = new byte[samples.Length * Trainer::Stello.Trainer.Sample.Bytes];
                for (int i = 0; i < samples.Length; i++)
                {
                    samples[i].Write(buf.AsSpan(i * Trainer::Stello.Trainer.Sample.Bytes, Trainer::Stello.Trainer.Sample.Bytes));
                }

                File.WriteAllBytes(p, buf);
            }

            // 4 bg rows at d=44; board 1 duplicated in e1 (DeepHeuristic), board 2 duplicated in e2 (ExactEndgame)
            ulong b0Own = 0x000000000000000FUL, b0Opp = 0x00000000000000F0UL;
            ulong b1Own = 0x0000000000000F00UL, b1Opp = 0x000000000000F000UL;
            ulong b2Own = 0x00000000000F0000UL, b2Opp = 0x0000000000F00000UL;
            ulong b3Own = 0x000000000F000000UL, b3Opp = 0x00000000F0000000UL;

            WriteBin(bgDir, d, [new(b0Own, b0Opp, 2), new(b1Own, b1Opp, -4), new(b2Own, b2Opp, 6), new(b3Own, b3Opp, 0)]);
            WriteBin(bgDir, dBgOnly, [new(b0Own, b0Opp, 4), new(b1Own, b1Opp, -2)]);

            static void WriteLab(string path, Trainer::Stello.Trainer.LabeledSample[] samples)
            {
                var buf = new byte[samples.Length * Trainer::Stello.Trainer.LabeledSample.Bytes];
                for (int i = 0; i < samples.Length; i++)
                {
                    samples[i].Write(buf.AsSpan(i * Trainer::Stello.Trainer.LabeledSample.Bytes, Trainer::Stello.Trainer.LabeledSample.Bytes));
                }

                File.WriteAllBytes(path, buf);
            }

            WriteLab(Path.Combine(e1Dir, $"new-train-d{d:00}.lab"), [
                new Trainer::Stello.Trainer.LabeledSample(b1Own, b1Opp, -200, Trainer::Stello.Trainer.LabeledKind.DeepHeuristic, 14, Trainer::Stello.Trainer.LabeledSource.RelabeledEgaroucid, 0, 75),
            ]);
            WriteLab(Path.Combine(e2Dir, $"new-train-d{d:00}.lab"), [
                new Trainer::Stello.Trainer.LabeledSample(b2Own, b2Opp, 800, Trainer::Stello.Trainer.LabeledKind.ExactEndgame, 20, Trainer::Stello.Trainer.LabeledSource.RelabeledEgaroucid, 0, 0),
            ]);

            var folded = new Trainer::Stello.Trainer.FoldedIndex(PatternSet.ByName("classic11"));
            var cfg = new Trainer::Stello.Trainer.TrainCommand.TrainConfig(
                DataDir: bgDir, MaxPerDiscs: 1000, MinDiscs: 12, MaxDiscs: 63, Smooth: 0, Loops: 10, Rate: 0.1, Prior: 1.0,
                Patience: 5, Workers: 1, Units: 16, MinAppear: 0, Mobility: false,
                LabDataDir: null, LabPrefixes: ["new"],
                ExtraDataDir: e1Dir, ExtraPrefixes: ["new"], ExtraWeight: 4.0,
                ValLabDir: null, ValLabPrefix: "new",
                SiblingsDir: null, SibPrefix: "sib", PairWeight: 0, PairMinGap: 1.0, ClipPred: null,
                EgaroucidLr: false, CoordRound: false, FromCheckpoint: false,
                ParityMode: "off", ParityShrink: 0, ParityNbrTau: 20, ParityMinSupport: -1, ParityPrior: 1.0,
                ExtraDataDir2: e2Dir, ExtraPrefixes2: ["new"], ExtraWeight2: 8.0,
                DedupBest: true,
                BgWeight: 0.4, ExactWeight: 12.0, PreserveRefMass: true,
                RefMassBg: 1.0, RefMassExtra1: 4.0, RefMassExtra2: 8.0);

            var ledger = new Trainer::Stello.Trainer.TrainCommand.StageLedger();
            var enc = Trainer::Stello.Trainer.TrainCommand.LoadTrainEncoded(folded, [d], cfg, ledger);
            // refMass = 4*1 + 1*4 + 1*8 = 16.0; dedup removed 2 conflicting bg rows -> 4 kept rows
            Assert.Equal(4, enc.Count);
            Assert.Equal(2, ledger.RowsDeduplicated);
            Assert.Equal(16.0, ledger.ScalarMass, precision: 4);
            double sumW = enc.RowWeights!.Sum(x => (double)x);
            Assert.Equal(16.0, sumW, precision: 3);

            // bg-only stage d=60: refMass = 2*1 = 2.0, every row normalizes back to weight 1.0
            var ledgerBg = new Trainer::Stello.Trainer.TrainCommand.StageLedger();
            var encBg = Trainer::Stello.Trainer.TrainCommand.LoadTrainEncoded(folded, [dBgOnly], cfg, ledgerBg);
            Assert.Equal(2, encBg.Count);
            Assert.Equal(2.0, ledgerBg.ScalarMass, precision: 4);
            foreach (float rw in encBg.RowWeights!)
            {
                Assert.Equal(1.0, rw, precision: 4);
            }
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        }
    }

    [Fact]
    public void SibScale2_DecouplesPairMassFromScalarWeights()
    {
        string temp = Path.Combine(Path.GetTempPath(), $"sp05-sibscale-{Guid.NewGuid():N}");
        string s1Dir = Path.Combine(temp, "s1");
        string s2Dir = Path.Combine(temp, "s2");
        Directory.CreateDirectory(s1Dir);
        Directory.CreateDirectory(s2Dir);
        try
        {
            const int d = 24;
            var cA = new Trainer::Stello.Trainer.LabeledSample(0x00000000000000FFUL, 0x000000000000FF00UL, 400, Trainer::Stello.Trainer.LabeledKind.DeepHeuristic, 14, Trainer::Stello.Trainer.LabeledSource.SelfPlaySibling, 0, 50);
            var cB = new Trainer::Stello.Trainer.LabeledSample(0x0000000000FF0000UL, 0x00000000FF000000UL, -200, Trainer::Stello.Trainer.LabeledKind.DeepHeuristic, 14, Trainer::Stello.Trainer.LabeledSource.SelfPlaySibling, 0, 50);
            var group = new Trainer::Stello.Trainer.SiblingGroup(d, 0, [cA, cB]);
            Trainer::Stello.Trainer.SiblingGroup.WriteAll(Path.Combine(s1Dir, $"sib-train-d{d:00}.sib"), [group]);
            Trainer::Stello.Trainer.SiblingGroup.WriteAll(Path.Combine(s2Dir, $"sib-train-d{d:00}.sib"), [group]);

            var folded = new Trainer::Stello.Trainer.FoldedIndex(PatternSet.ByName("classic11"));
            Trainer::Stello.Trainer.TrainCommand.TrainConfig MakeCfg(double bgW, double e1W, double e2W, double? sib2) => new(
                DataDir: temp, MaxPerDiscs: 1000, MinDiscs: 12, MaxDiscs: 63, Smooth: 0, Loops: 10, Rate: 0.1, Prior: 1.0,
                Patience: 5, Workers: 1, Units: 16, MinAppear: 0, Mobility: false,
                LabDataDir: null, LabPrefixes: ["new"],
                ExtraDataDir: s1Dir, ExtraPrefixes: ["new"], ExtraWeight: e1W,
                ValLabDir: null, ValLabPrefix: "new",
                SiblingsDir: s1Dir, SibPrefix: "sib", PairWeight: 1.0, PairMinGap: 1.0, ClipPred: null,
                EgaroucidLr: false, CoordRound: false, FromCheckpoint: false,
                ParityMode: "off", ParityShrink: 0, ParityNbrTau: 20, ParityMinSupport: -1, ParityPrior: 1.0,
                ExtraDataDir2: s2Dir, ExtraPrefixes2: ["new"], ExtraWeight2: e2W,
                SiblingsDir2: s2Dir, SibPrefix2: "sib",
                BgWeight: bgW, SibScale2: sib2);

            var lRef = new Trainer::Stello.Trainer.TrainCommand.StageLedger();
            Trainer::Stello.Trainer.TrainCommand.LoadSiblingPairData(folded, [d], MakeCfg(1.0, 4.0, 8.0, null), lRef);
            var lDecoupled = new Trainer::Stello.Trainer.TrainCommand.StageLedger();
            Trainer::Stello.Trainer.TrainCommand.LoadSiblingPairData(folded, [d], MakeCfg(0.4, 2.0, 12.0, 2.0), lDecoupled);

            Assert.Equal(lRef.PairMass, lDecoupled.PairMass, precision: 6);
            Assert.Equal(3.0, lDecoupled.PairMass, precision: 6);
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        }
    }

    [Fact]
    public void ExactBgStart_AppliesUniformWeightsAtAndAboveCutoff()
    {
        string temp = Path.Combine(Path.GetTempPath(), $"sp05-exactbg-{Guid.NewGuid():N}");
        string bgDir = Path.Combine(temp, "bg");
        string e1Dir = Path.Combine(temp, "e1");
        string e2Dir = Path.Combine(temp, "e2");
        Directory.CreateDirectory(bgDir);
        Directory.CreateDirectory(e1Dir);
        Directory.CreateDirectory(e2Dir);
        try
        {
            static void WriteBin(string dir, int disc, Trainer::Stello.Trainer.Sample[] samples)
            {
                var buf = new byte[samples.Length * Trainer::Stello.Trainer.Sample.Bytes];
                for (int i = 0; i < samples.Length; i++)
                    samples[i].Write(buf.AsSpan(i * Trainer::Stello.Trainer.Sample.Bytes, Trainer::Stello.Trainer.Sample.Bytes));
                File.WriteAllBytes(Path.Combine(dir, $"train-d{disc:00}.bin"), buf);
            }

            static void WriteLab(string path, Trainer::Stello.Trainer.LabeledSample[] samples)
            {
                var buf = new byte[samples.Length * Trainer::Stello.Trainer.LabeledSample.Bytes];
                for (int i = 0; i < samples.Length; i++)
                    samples[i].Write(buf.AsSpan(i * Trainer::Stello.Trainer.LabeledSample.Bytes, Trainer::Stello.Trainer.LabeledSample.Bytes));
                File.WriteAllBytes(path, buf);
            }

            ulong b0Own = 0x000000000000000FUL, b0Opp = 0x00000000000000F0UL;
            ulong b1Own = 0x0000000000000F00UL, b1Opp = 0x000000000000F000UL;
            ulong b2Own = 0x00000000000F0000UL, b2Opp = 0x0000000000F00000UL;
            foreach (int d in new[] { 42, 43 })
            {
                WriteBin(bgDir, d, [new(b0Own, b0Opp, 2), new(b1Own, b1Opp, 4), new(b2Own, b2Opp, 6)]);
                WriteLab(Path.Combine(e1Dir, $"new-train-d{d:00}.lab"), [
                    new Trainer::Stello.Trainer.LabeledSample(b1Own, b1Opp, 400, Trainer::Stello.Trainer.LabeledKind.DeepHeuristic, 14, Trainer::Stello.Trainer.LabeledSource.RelabeledEgaroucid, 0, 75),
                ]);
                WriteLab(Path.Combine(e2Dir, $"new-train-d{d:00}.lab"), [
                    new Trainer::Stello.Trainer.LabeledSample(b2Own, b2Opp, 600, Trainer::Stello.Trainer.LabeledKind.ExactEndgame, 21, Trainer::Stello.Trainer.LabeledSource.RelabeledEgaroucid, 0, 0),
                ]);
            }

            var folded = new Trainer::Stello.Trainer.FoldedIndex(PatternSet.ByName("classic11"));
            var cfg = new Trainer::Stello.Trainer.TrainCommand.TrainConfig(
                DataDir: bgDir, MaxPerDiscs: 1000, MinDiscs: 12, MaxDiscs: 63, Smooth: 0, Loops: 10, Rate: 0.1, Prior: 1.0,
                Patience: 5, Workers: 1, Units: 16, MinAppear: 0, Mobility: false,
                LabDataDir: null, LabPrefixes: ["new"],
                ExtraDataDir: e1Dir, ExtraPrefixes: ["new"], ExtraWeight: 4.0,
                ValLabDir: null, ValLabPrefix: "new",
                SiblingsDir: null, SibPrefix: "sib", PairWeight: 0, PairMinGap: 1.0, ClipPred: null,
                EgaroucidLr: false, CoordRound: false, FromCheckpoint: false,
                ParityMode: "off", ParityShrink: 0, ParityNbrTau: 20, ParityMinSupport: -1, ParityPrior: 1.0,
                ExtraDataDir2: e2Dir, ExtraPrefixes2: ["new"], ExtraWeight2: 8.0,
                DedupBest: true, BgWeight: 0.57, ExactWeight: 10.0, PreserveRefMass: true,
                RefMassBg: 1.0, RefMassExtra1: 4.0, RefMassExtra2: 8.0, ExactBgStart: 43);

            // d=42 (< 43): distinct weights (0.57 : 4.0 : 10.0), rescaled to refMass = 3*1 + 1*4 + 1*8 = 15.0
            var l42 = new Trainer::Stello.Trainer.TrainCommand.StageLedger();
            var e42 = Trainer::Stello.Trainer.TrainCommand.LoadTrainEncoded(folded, [42], cfg, l42);
            Assert.Equal(3, e42.Count);
            Assert.Equal(15.0, l42.ScalarMass, precision: 4);
            Assert.True(e42.RowWeights![2] > e42.RowWeights![1] && e42.RowWeights![1] > e42.RowWeights![0]);

            // d=43 (>= 43): uniform 1:1:1 weights across all 3 boards, rescaled uniformly to refMass = 15.0 (each = 5.0)
            var l43 = new Trainer::Stello.Trainer.TrainCommand.StageLedger();
            var e43 = Trainer::Stello.Trainer.TrainCommand.LoadTrainEncoded(folded, [43], cfg, l43);
            Assert.Equal(3, e43.Count);
            Assert.Equal(15.0, l43.ScalarMass, precision: 4);
            Assert.Equal(5.0, e43.RowWeights![0], precision: 4);
            Assert.Equal(5.0, e43.RowWeights![1], precision: 4);
            Assert.Equal(5.0, e43.RowWeights![2], precision: 4);
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        }
    }

    [Fact]
    public void SiblingsDirs_LoadsMultipleSourcesWithExplicitScales()
    {
        string temp = Path.Combine(Path.GetTempPath(), $"sp05-sibdirs-{Guid.NewGuid():N}");
        string d1 = Path.Combine(temp, "s1");
        string d2 = Path.Combine(temp, "s2");
        string d3 = Path.Combine(temp, "s3");
        Directory.CreateDirectory(d1);
        Directory.CreateDirectory(d2);
        Directory.CreateDirectory(d3);
        try
        {
            const int d = 24;
            var cA = new Trainer::Stello.Trainer.LabeledSample(0x00000000000000FFUL, 0x000000000000FF00UL, 400, Trainer::Stello.Trainer.LabeledKind.DeepHeuristic, 14, Trainer::Stello.Trainer.LabeledSource.SelfPlaySibling, 0, 50);
            var cB = new Trainer::Stello.Trainer.LabeledSample(0x0000000000FF0000UL, 0x00000000FF000000UL, -200, Trainer::Stello.Trainer.LabeledKind.DeepHeuristic, 14, Trainer::Stello.Trainer.LabeledSource.SelfPlaySibling, 0, 50);
            var group = new Trainer::Stello.Trainer.SiblingGroup(d, 0, [cA, cB]);
            Trainer::Stello.Trainer.SiblingGroup.WriteAll(Path.Combine(d1, $"sib-train-d{d:00}.sib"), [group]);
            Trainer::Stello.Trainer.SiblingGroup.WriteAll(Path.Combine(d2, $"sib-train-d{d:00}.sib"), [group]);
            Trainer::Stello.Trainer.SiblingGroup.WriteAll(Path.Combine(d3, $"sib-train-d{d:00}.sib"), [group]);

            var folded = new Trainer::Stello.Trainer.FoldedIndex(PatternSet.ByName("classic11"));
            var cfg = new Trainer::Stello.Trainer.TrainCommand.TrainConfig(
                DataDir: temp, MaxPerDiscs: 1000, MinDiscs: 12, MaxDiscs: 63, Smooth: 0, Loops: 10, Rate: 0.1, Prior: 1.0,
                Patience: 5, Workers: 1, Units: 16, MinAppear: 0, Mobility: false,
                LabDataDir: null, LabPrefixes: ["new"],
                ExtraDataDir: null, ExtraPrefixes: ["new"], ExtraWeight: 1.0,
                ValLabDir: null, ValLabPrefix: "new",
                SiblingsDir: null, SibPrefix: "sib", PairWeight: 1.0, PairMinGap: 1.0, ClipPred: null,
                EgaroucidLr: false, CoordRound: false, FromCheckpoint: false,
                ParityMode: "off", ParityShrink: 0, ParityNbrTau: 20, ParityMinSupport: -1, ParityPrior: 1.0,
                SiblingsDirs: [
                    new Trainer::Stello.Trainer.TrainCommand.SibSourceSpec(d1, "sib", 1.0),
                    new Trainer::Stello.Trainer.TrainCommand.SibSourceSpec(d2, "sib", 2.0),
                    new Trainer::Stello.Trainer.TrainCommand.SibSourceSpec(d3, "sib", 3.0),
                ]);

            var ledger = new Trainer::Stello.Trainer.TrainCommand.StageLedger();
            var sibData = Trainer::Stello.Trainer.TrainCommand.LoadSiblingPairData(folded, [d], cfg, ledger);
            Assert.NotNull(sibData);
            Assert.Equal(3, ledger.SibGroupsKept);
            Assert.Equal(6.0, ledger.PairMass, precision: 6);
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        }
    }

    [Fact]
    public void ValLabData_MultiDirDeduplicatesKeepingHigherDepthAndRetainsDisjoint()
    {
        string temp = CreateTempDir();
        string d1 = Path.Combine(temp, "val1");
        string d2 = Path.Combine(temp, "val2");
        Directory.CreateDirectory(d1);
        Directory.CreateDirectory(d2);
        try
        {
            const int d = 26;
            static void WriteLab(string path, Trainer::Stello.Trainer.LabeledSample[] samples)
            {
                var buf = new byte[samples.Length * Trainer::Stello.Trainer.LabeledSample.Bytes];
                for (int i = 0; i < samples.Length; i++)
                    samples[i].Write(buf.AsSpan(i * Trainer::Stello.Trainer.LabeledSample.Bytes, Trainer::Stello.Trainer.LabeledSample.Bytes));
                File.WriteAllBytes(path, buf);
            }

            // Build 60 D4-distinct boards: 10 shared (d2 deeper score=+6.0 vs d1 score=-6.0), 25 unique to d1, 25 unique to d2.
            var s1 = new List<Trainer::Stello.Trainer.LabeledSample>();
            var s2 = new List<Trainer::Stello.Trainer.LabeledSample>();
            var seenKeys = new HashSet<Trainer::Stello.Trainer.BoardKey>();
            var rng = new Random(77);
            int idx = 0;
            while (idx < 60)
            {
                ulong own = (ulong)rng.NextInt64() & 0x0000FFFF0000FFFFUL;
                ulong opp = ((ulong)rng.NextInt64() & 0xFFFF0000FFFF0000UL) & ~own;
                if (own == 0 || opp == 0) continue;
                var bk = Trainer::Stello.Trainer.BoardKey.Of(own, opp);
                if (!seenKeys.Add(bk)) continue;
                if (idx < 10)
                {
                    s1.Add(new(own, opp, -600, Trainer::Stello.Trainer.LabeledKind.DeepHeuristic, 14, Trainer::Stello.Trainer.LabeledSource.RelabeledEgaroucid, 0, 50));
                    s2.Add(new(own, opp, 600, Trainer::Stello.Trainer.LabeledKind.DeepHeuristic, 16, Trainer::Stello.Trainer.LabeledSource.RelabeledEgaroucid, 0, 50));
                }
                else if (idx < 35)
                {
                    s1.Add(new(own, opp, 200, Trainer::Stello.Trainer.LabeledKind.DeepHeuristic, 14, Trainer::Stello.Trainer.LabeledSource.RelabeledEgaroucid, 0, 50));
                }
                else
                {
                    s2.Add(new(own, opp, 400, Trainer::Stello.Trainer.LabeledKind.DeepHeuristic, 16, Trainer::Stello.Trainer.LabeledSource.RelabeledEgaroucid, 0, 50));
                }

                idx++;
            }

            WriteLab(Trainer::Stello.Trainer.LabeledData.LabShardPath(d1, "new", Trainer::Stello.Trainer.Split.Validation, d, 0), s1.ToArray());
            WriteLab(Trainer::Stello.Trainer.LabeledData.LabShardPath(d2, "new", Trainer::Stello.Trainer.Split.Validation, d, 0), s2.ToArray());

            var folded = new Trainer::Stello.Trainer.FoldedIndex(PatternSet.ByName("classic11"));
            var cfg = new Trainer::Stello.Trainer.TrainCommand.TrainConfig(
                DataDir: temp, MaxPerDiscs: 1000, MinDiscs: 12, MaxDiscs: 63, Smooth: 0, Loops: 10, Rate: 0.1, Prior: 1.0,
                Patience: 5, Workers: 1, Units: 16, MinAppear: 0, Mobility: false,
                LabDataDir: null, LabPrefixes: ["new"],
                ExtraDataDir: null, ExtraPrefixes: ["new"], ExtraWeight: 1.0,
                ValLabDir: $"{d1};{d2}", ValLabPrefix: "new",
                SiblingsDir: null, SibPrefix: "sib", PairWeight: 0, PairMinGap: 1.0, ClipPred: null,
                EgaroucidLr: false, CoordRound: false, FromCheckpoint: false,
                ParityMode: "off", ParityShrink: 0, ParityNbrTau: 20, ParityMinSupport: -1, ParityPrior: 1.0);

            var enc = Trainer::Stello.Trainer.TrainCommand.LoadValidationEncoded(folded, [d], cfg);
            Assert.Equal(60, enc.Count);
            // All 10 shared rows must keep d2's deeper +6.0 score (never d1's -6.0).
            Assert.Equal(0, enc.Scores.Count(sc => sc < 0));
            Assert.Equal(10, enc.Scores.Count(sc => Math.Abs(sc - 6.0f) < 1e-4f));
            Assert.Equal(25, enc.Scores.Count(sc => Math.Abs(sc - 2.0f) < 1e-4f));
            Assert.Equal(25, enc.Scores.Count(sc => Math.Abs(sc - 4.0f) < 1e-4f));
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        }
    }

    [Fact]
    public void Stage3Audit_CornerXClassifierAndMultiDirScalarRows()
    {
        // A. Exact move extraction via parentOcc = occ0 & occ1:
        // Parent occupies d4(27), e4(28), d5(35), e5(36).
        ulong pOwn = (1UL << 27) | (1UL << 36);
        ulong pOpp = (1UL << 28) | (1UL << 35);
        // Child 0 plays Corner a1 (sq 0), Child 1 plays X-square b2 (sq 9), Child 2 plays Interior c3 (sq 18).
        static Trainer::Stello.Trainer.LabeledSample Child(ulong own, ulong opp, short sc) =>
            new(own, opp, sc, Trainer::Stello.Trainer.LabeledKind.ExactEndgame, 20, Trainer::Stello.Trainer.LabeledSource.SelfPlaySibling, 0, 0);

        var grp = new Trainer::Stello.Trainer.SiblingGroup(5, 0,
        [
            Child(pOpp, pOwn | (1UL << 0), -400),
            Child(pOpp, pOwn | (1UL << 9), 200),
            Child(pOpp, pOwn | (1UL << 18), 0),
        ]);

        Assert.True(Trainer::Stello.Trainer.ValAuditCommand.IsCornerOrXMove(grp, 0));
        Assert.True(Trainer::Stello.Trainer.ValAuditCommand.IsCornerOrXMove(grp, 1));
        Assert.False(Trainer::Stello.Trainer.ValAuditCommand.IsCornerOrXMove(grp, 2));

        // B. LoadTrainScalarRows matches LoadTrainEncoded with multi-dir extra-dirs, dedup best, and exclude-boards.
        string temp = CreateTempDir();
        try
        {
            string bgDir = Path.Combine(temp, "bg");
            string d1 = Path.Combine(temp, "d1");
            string d2 = Path.Combine(temp, "d2");
            Directory.CreateDirectory(bgDir);
            Directory.CreateDirectory(d1);
            Directory.CreateDirectory(d2);

            const int d = 16;
            var boards = new List<(ulong Own, ulong Opp)>();
            var seen = new HashSet<Trainer::Stello.Trainer.BoardKey>();
            var rng = new Random(12345);
            while (boards.Count < 8)
            {
                ulong occ = 0, own = 0;
                while (System.Numerics.BitOperations.PopCount(occ) < d)
                {
                    int sq = rng.Next(64);
                    if (((occ >> sq) & 1UL) != 0) continue;
                    occ |= 1UL << sq;
                    if (System.Numerics.BitOperations.PopCount(occ) <= d / 2) own |= 1UL << sq;
                }

                ulong opp = occ ^ own;
                if (seen.Add(Trainer::Stello.Trainer.BoardKey.Of(own, opp)))
                {
                    boards.Add((own, opp));
                }
            }

            // Write 4 bg rows (boards 0..3), 3 d1 rows (boards 2..4, depth 14, score -4.0), 2 d2 rows (boards 3..4, depth 18, score +6.0).
            // Exclude board 0. Expect 4 kept rows: board 1 (bg), board 2 (d1), board 3 (d2), board 4 (d2).
            using (var fs = File.Create(Path.Combine(bgDir, Trainer::Stello.Trainer.TrainingData.FileName(Trainer::Stello.Trainer.Split.Train, d))))
            {
                byte[] buf = new byte[17];
                for (int i = 0; i < 4; i++)
                {
                    new Trainer::Stello.Trainer.Sample(boards[i].Own, boards[i].Opp, 1).Write(buf);
                    fs.Write(buf);
                }
            }

            static void WriteLab(string path, Trainer::Stello.Trainer.LabeledSample[] samples)
            {
                var buf = new byte[samples.Length * Trainer::Stello.Trainer.LabeledSample.Bytes];
                for (int i = 0; i < samples.Length; i++)
                    samples[i].Write(buf.AsSpan(i * Trainer::Stello.Trainer.LabeledSample.Bytes, Trainer::Stello.Trainer.LabeledSample.Bytes));
                File.WriteAllBytes(path, buf);
            }

            WriteLab(Trainer::Stello.Trainer.LabeledData.LabShardPath(d1, "new", Trainer::Stello.Trainer.Split.Train, d, 0),
                Enumerable.Range(2, 3).Select(i => new Trainer::Stello.Trainer.LabeledSample(
                    boards[i].Own, boards[i].Opp, -400, Trainer::Stello.Trainer.LabeledKind.DeepHeuristic, 14,
                    Trainer::Stello.Trainer.LabeledSource.RelabeledEgaroucid, 0, 50)).ToArray());

            WriteLab(Trainer::Stello.Trainer.LabeledData.LabShardPath(d2, "new", Trainer::Stello.Trainer.Split.Train, d, 0),
                Enumerable.Range(3, 2).Select(i => new Trainer::Stello.Trainer.LabeledSample(
                    boards[i].Own, boards[i].Opp, 600, Trainer::Stello.Trainer.LabeledKind.DeepHeuristic, 18,
                    Trainer::Stello.Trainer.LabeledSource.RelabeledEgaroucid, 0, 50)).ToArray());

            var excluded = new HashSet<Trainer::Stello.Trainer.BoardKey> { Trainer::Stello.Trainer.BoardKey.Of(boards[0].Own, boards[0].Opp) };
            var extraDirs = Trainer::Stello.Trainer.TrainCommand.ParseExtraDirs($"{d1}|new|4;{d2}|new|12", ["new"], 1.0);
            var cfg = new Trainer::Stello.Trainer.TrainCommand.TrainConfig(
                DataDir: bgDir, MaxPerDiscs: 1000, MinDiscs: 12, MaxDiscs: 63, Smooth: 0, Loops: 10, Rate: 0.1, Prior: 1.0,
                Patience: 5, Workers: 1, Units: 16, MinAppear: 0, Mobility: false,
                LabDataDir: null, LabPrefixes: ["new"],
                ExtraDataDir: null, ExtraPrefixes: ["new"], ExtraWeight: 1.0,
                ValLabDir: null, ValLabPrefix: "new",
                SiblingsDir: null, SibPrefix: "sib", PairWeight: 0, PairMinGap: 1.0, ClipPred: null,
                EgaroucidLr: false, CoordRound: false, FromCheckpoint: false,
                ParityMode: "off", ParityShrink: 0, ParityNbrTau: 20, ParityMinSupport: -1, ParityPrior: 1.0,
                ExtraDirs: extraDirs, DedupBest: true, ExcludedBoards: excluded);

            var ledger = new Trainer::Stello.Trainer.TrainCommand.StageLedger();
            var rows = Trainer::Stello.Trainer.TrainCommand.LoadTrainScalarRows([d], cfg, out bool hasW, ledger);
            var folded = new Trainer::Stello.Trainer.FoldedIndex(PatternSet.ByName("classic11"));
            var enc = Trainer::Stello.Trainer.TrainCommand.LoadTrainEncoded(folded, [d], cfg);

            Assert.True(hasW);
            Assert.Equal(4, rows.Count);
            Assert.Equal(rows.Count, enc.Count);
            Assert.Equal(1, ledger.RowsExcluded);
            Assert.Equal(2, rows.Count(r => Math.Abs(r.Score - 6.0f) < 1e-4f && Math.Abs(r.Weight - 12.0f) < 1e-4f));
            Assert.Equal(1, rows.Count(r => Math.Abs(r.Score - (-4.0f)) < 1e-4f && Math.Abs(r.Weight - 4.0f) < 1e-4f));
            Assert.Equal(1, rows.Count(r => Math.Abs(r.Score - 1.0f) < 1e-4f && Math.Abs(r.Weight - 1.0f) < 1e-4f));
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        }
    }

    [Fact]
    public void Stage3Audit_ReadProvenanceFamilyHashesAndDisjointFolds()
    {
        string temp = CreateTempDir();
        try
        {
            string dataPath = Path.Combine(temp, "sample.bin");
            File.WriteAllBytes(dataPath, new byte[17 * 6]);
            var fams = new (ulong Own, ulong Opp)[]
            {
                (1UL, 2UL), (1UL, 2UL), (3UL, 4UL), (5UL, 6UL), (7UL, 8UL), (3UL, 4UL),
            };
            var recs = fams.Select((f, i) => new Trainer::Stello.Trainer.ProvenanceRecord(
                (ulong)i, f.Own, f.Opp, 0UL, (uint)i, 1.0f, 0, 255, 0, 0, 16, 16, 0, 1, 0, 24, 0)).ToArray();
            Trainer::Stello.Trainer.ProvenanceRecord.WriteAll(Trainer::Stello.Trainer.ProvenanceRecord.SidecarPath(dataPath), recs);

            ulong[] hashes = Trainer::Stello.Trainer.ValAuditCommand.ReadProvenanceFamilyHashes(dataPath, 6);
            Assert.Equal(6, hashes.Length);
            Assert.Equal(hashes[0], hashes[1]);
            Assert.Equal(hashes[2], hashes[5]);

            var fold0 = new HashSet<ulong>(hashes.Where(h => (h & 1UL) == 0));
            var fold1 = new HashSet<ulong>(hashes.Where(h => (h & 1UL) != 0));
            Assert.False(fold0.Overlaps(fold1));

            // Mismatched count throws InvalidDataException
            Assert.Throws<InvalidDataException>(() => Trainer::Stello.Trainer.ValAuditCommand.ReadProvenanceFamilyHashes(dataPath, 5));
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        }
    }
}
