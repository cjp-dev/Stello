extern alias Trainer;

using System.Numerics;
using Stello.Engine;
using Xunit;
using TBlind = Trainer::Stello.Trainer.BlindAuditCommand;
using TBoardKey = Trainer::Stello.Trainer.BoardKey;
using TFamilyRole = Trainer::Stello.Trainer.FamilyRole;
using TLabeledData = Trainer::Stello.Trainer.LabeledData;
using TLabeledKind = Trainer::Stello.Trainer.LabeledKind;
using TLabeledSample = Trainer::Stello.Trainer.LabeledSample;
using TLabeledSource = Trainer::Stello.Trainer.LabeledSource;
using TProv = Trainer::Stello.Trainer.ProvenanceRecord;
using TSiblingGroup = Trainer::Stello.Trainer.SiblingGroup;
using TSplit = Trainer::Stello.Trainer.Split;

namespace Egaroucid.Engine.Tests;

/// <summary>
/// Synthetic fail-closed unit tests for <see cref="TBlind"/> verifying strict EOF checks, parent reconstruction,
/// M05-JOIN cap misalignment detection, and exact-label conflict / cross-role checks without touching real corpora.
/// </summary>
public sealed class BlindAuditTests
{
    private static string CreateTempDir()
    {
        string path = Path.Combine(Path.GetTempPath(), "stello-blind-audit-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static (TSiblingGroup Group, TProv[] Provs, ulong ParentOwn, ulong ParentOpp) MakeValidSiblingGroup(
        Board board,
        Player side,
        TBoardKey famKey,
        TFamilyRole role = TFamilyRole.TrainCore)
    {
        ulong pOwn = board.Discs(side);
        ulong pOpp = board.Discs(side.Opponent());
        ulong legal = Bitboards.LegalMoves(pOwn, pOpp);
        int count = BitOperations.PopCount(legal);
        byte childDiscs = (byte)(BitOperations.PopCount(pOwn | pOpp) + 1);
        var children = new TLabeledSample[count];
        var provs = new TProv[count];
        ulong m = legal;
        int idx = 0;
        while (m != 0)
        {
            int sq = BitOperations.TrailingZeroCount(m);
            m &= m - 1;
            ulong fl = Bitboards.Flips(pOwn, pOpp, sq);
            ulong cOwn = pOpp ^ fl;
            ulong cOpp = pOwn ^ fl ^ (1UL << sq);
            children[idx] = new TLabeledSample(cOwn, cOpp, (short)(idx * 200 - 300), TLabeledKind.DeepHeuristic, 14, TLabeledSource.SelfPlaySibling, 0, 75);
            provs[idx] = new TProv(
                GameId: 42,
                FamMinOwn: famKey.MinOwn,
                FamMinOpp: famKey.MinOpp,
                TeacherConfigHash: 12345,
                RootId: 7,
                SamplingProb: 1.0f,
                UncertaintyCenti: 75,
                ChildSquare: (byte)sq,
                ActualSide: side == Player.Black ? (byte)1 : (byte)0,
                PassFlags: 0,
                RequestedDepth: 14,
                AchievedDepth: 14,
                RoleId: (byte)role,
                Kind: (byte)TLabeledKind.DeepHeuristic,
                Source: (byte)TLabeledSource.SelfPlaySibling,
                Stage: childDiscs,
                SplitId: (byte)TSplit.Train);
            idx++;
        }

        return (new TSiblingGroup(childDiscs, 0, children), provs, pOwn, pOpp);
    }

    [Fact]
    public void ReadSibStrict_DetectsTrailingOneToThreeBytes()
    {
        string dir = CreateTempDir();
        try
        {
            Board b = Board.Initial;
            var (group, _, _, _) = MakeValidSiblingGroup(b, Player.Black, TBoardKey.Of(b.Discs(Player.Black), b.Discs(Player.White)));
            string sibPath = Path.Combine(dir, "sib-train-d05.sib");
            TSiblingGroup.WriteAll(sibPath, [group]);

            var clean = TBlind.ReadSibStrict(sibPath);
            Assert.Single(clean.Groups);
            Assert.Equal(4, clean.TotalChildren);
            Assert.Equal(0, clean.TrailingBytes);

            // Append 2 trailing garbage bytes (which SiblingGroup.ReadAll silently ignores).
            using (var fs = new FileStream(sibPath, FileMode.Append, FileAccess.Write))
            {
                fs.Write([0xDE, 0xAD]);
            }

            var dirty = TBlind.ReadSibStrict(sibPath);
            Assert.Equal(2, dirty.TrailingBytes);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static (Board Board, Player Side) PlayLegalPlies(int plies, int pickIndex)
    {
        Board b = Board.Initial;
        Player p = Player.Black;
        for (int ply = 0; ply < plies; ply++)
        {
            ulong lm = Bitboards.LegalMoves(b.Discs(p), b.Discs(p.Opponent()));
            int count = BitOperations.PopCount(lm);
            int target = pickIndex % count;
            int sq = 0;
            for (int k = 0; k <= target; k++)
            {
                sq = BitOperations.TrailingZeroCount(lm);
                lm &= lm - 1;
            }

            b = b.Play(p, new Square(sq));
            p = p.Opponent();
        }

        return (b, p);
    }

    [Fact]
    public void TryReconstructParent_SucceedsOnValidAndRejectsMissingOrTransposedChild()
    {
        var (b, p) = PlayLegalPlies(6, pickIndex: 0);

        var fam = TBoardKey.Of(b.Discs(p), b.Discs(p.Opponent()));
        var (group, provs, pOwn, pOpp) = MakeValidSiblingGroup(b, p, fam);

        var ok = TBlind.TryReconstructParent(group, provs);
        Assert.True(ok.Success);
        Assert.Equal(pOwn, ok.ParentOwn);
        Assert.Equal(pOpp, ok.ParentOpp);

        // Drop one legal child -> must fail completeness check!
        var incompleteGroup = new TSiblingGroup(group.ChildDiscs, group.Flags, group.Children[..^1]);
        var incompleteRes = TBlind.TryReconstructParent(incompleteGroup, provs.AsSpan(0, provs.Length - 1));
        Assert.False(incompleteRes.Success);

        // Transpose one child independently -> must fail common-orientation check!
        TLabeledSample[] badChildren = (TLabeledSample[])group.Children.Clone();
        badChildren[0] = badChildren[0] with
        {
            Own = Trainer::Stello.Trainer.TrainingData.FlipHorizontal(badChildren[0].Own),
            Opponent = Trainer::Stello.Trainer.TrainingData.FlipHorizontal(badChildren[0].Opponent),
        };
        var transposedRes = TBlind.TryReconstructParent(new TSiblingGroup(group.ChildDiscs, group.Flags, badChildren), provs);
        Assert.False(transposedRes.Success);
    }

    [Fact]
    public void TryReconstructParent_HandlesAllMovesFlipSameDisc()
    {
        // Construct a minimal position where BOTH legal moves flip the exact same opponent disc (d4):
        // Black at c4 (26) and e4 (28)? Wait: put White at d4 (27), Black at c4 (26)? No:
        // Legal moves for Black at c4 (26) and e4 (28) when White is at d4 (27) and Black is at d3 (19)?
        // Better: Black at d3 (19), White at d4 (27), d5 (35) — only 1 move.
        // Put Black at c3 (18), White at d4 (27), e4 (28) -> only f4/e5?
        // Put Black at c4 (26) and e4 (28) -> no, put Black at d2 (11) and b4 (25), White at c3 (18), d3 (19), c4 (26):
        // Actually easiest exact example: Black at c4 (26) and d3 (19), White at d4 (27).
        // Legal moves for Black: e4 (28, flips d4 via c4) and d5 (35, flips d4 via d3)!
        // BOTH legal moves flip d4 (27), so d4 NEVER appears in any child.Own!
        ulong pOwn = (1UL << 26) | (1UL << 19); // c4, d3
        ulong pOpp = 1UL << 27;                 // d4
        ulong legal = Bitboards.LegalMoves(pOwn, pOpp);
        Assert.Equal((1UL << 28) | (1UL << 35), legal);

        var board = new Board(pOwn, pOpp);
        var fam = TBoardKey.Of(pOwn, pOpp);
        var (group, provs, recOwn, recOpp) = MakeValidSiblingGroup(board, Player.Black, fam);

        var res = TBlind.TryReconstructParent(group, provs);
        Assert.True(res.Success);
        Assert.Equal(recOwn, res.ParentOwn);
        Assert.Equal(recOpp, res.ParentOpp);
    }

    [Fact]
    public void AuditMpcJoinAlignment_DetectsExactAbove500kCapMisalignment()
    {
        // R05-M exact boundary: 500,002 rows with alternating MPC_EXPOSED / MPC_SP05_CONFIRM.
        // At cap=500,000, i=250,000 maps to j = floor(250000 * 500002 / 500000) = 250,001 -> role flips!
        const int n = 500_002;
        var roles = new TFamilyRole[n];
        for (int i = 0; i < n; i++)
        {
            roles[i] = (i & 1) == 0 ? TFamilyRole.MpcExposed : TFamilyRole.MpcSp05Confirm;
        }

        var stats = TBlind.AuditMpcJoinAlignment(30, roles, cap: 500_000);
        Assert.True(stats.ExceedsCap);
        Assert.Equal(500_000, stats.SampledRows);
        Assert.Equal(250_000, stats.IndexMismatches);
        Assert.Equal(250_000, stats.RoleMismatches);
        Assert.Equal(125_000, stats.ConfirmAdmittedAsExposed);
        Assert.Equal(125_000, stats.ExposedDroppedAsConfirm);

        // At exactly 500,000 rows (<= cap), zero mismatches.
        var atCap = TBlind.AuditMpcJoinAlignment(30, roles.AsSpan(0, 500_000), cap: 500_000);
        Assert.False(atCap.ExceedsCap);
        Assert.Equal(0, atCap.IndexMismatches);
        Assert.Equal(0, atCap.RoleMismatches);
    }

    [Fact]
    public void AuditDeepFiles_FailsClosedOnOrphanAndTrailingSibBytes()
    {
        string dir = CreateTempDir();
        try
        {
            Board b = Board.Initial;
            var fam = TBoardKey.Of(b.Discs(Player.Black), b.Discs(Player.White));
            var (group, provs, _, _) = MakeValidSiblingGroup(b, Player.Black, fam);
            string sibPath = Path.Combine(dir, "sib-train-d05.sib");
            TSiblingGroup.WriteAll(sibPath, [group]);
            TProv.WriteAll(TProv.SidecarPath(sibPath), provs);

            // Clean first -> verified.
            var ok = TBlind.AuditDeepFiles([dir], workers: 1);
            Assert.Equal("verified", ok.Status);
            Assert.Equal(1, ok.TotalSibGroups);
            Assert.Equal(4, ok.TotalSibChildren);

            // Plant 1 trailing byte in .sib -> must fail closed.
            using (var fs = new FileStream(sibPath, FileMode.Append, FileAccess.Write))
            {
                fs.WriteByte(0x01);
            }

            var bad = TBlind.AuditDeepFiles([dir], workers: 1);
            Assert.Equal("mismatch", bad.Status);
            Assert.Equal(1, bad.Directories[0].TrailingByteSibFiles);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void AuditProvenanceAndYield_DetectsExactConflictOverlapAndParentRepeats()
    {
        string root = CreateTempDir();
        try
        {
            string mfDir = Path.Combine(root, "manifests");
            string bgDir = Path.Combine(root, "bg");
            string d1 = Path.Combine(root, "deep1");
            string d2 = Path.Combine(root, "deep2");
            Directory.CreateDirectory(mfDir);
            Directory.CreateDirectory(bgDir);
            Directory.CreateDirectory(d1);
            Directory.CreateDirectory(d2);

            // Create two distinct synthetic positions at D=10 (children at D=11).
            var (b1, p1) = PlayLegalPlies(6, pickIndex: 0);
            var (b2, p2) = PlayLegalPlies(6, pickIndex: 1);

            var famTrain = TBoardKey.Of(b1.Discs(p1), b1.Discs(p1.Opponent()));
            var famTest = TBoardKey.Of(b2.Discs(p2), b2.Discs(p2.Opponent()));

            string mfPath = Path.Combine(mfDir, "ply8_family_partition.tsv");
            File.WriteAllLines(mfPath, [
                "fam_hash\tmin_own\tmin_opp\tv6_split\trole\td3_line",
                $"{famTrain.FamilyHash:x16}\t{famTrain.MinOwn:x16}\t{famTrain.MinOpp:x16}\tTrain\tTRAIN_CORE\td3c5f6f5e6c6",
                $"{famTest.FamilyHash:x16}\t{famTest.MinOwn:x16}\t{famTest.MinOpp:x16}\tTest\tTEST_SEALED\td3c3c4e3f4b3",
            ]);
            var manifest = Trainer::Stello.Trainer.FamilyPartitionManifest.Load(mfPath, requireComplete: false);

            // Write the SAME sibling parent in BOTH deep1 and deep2 (testing repeated parent detection),
            // and inject a conflicting ExactEndgame score in deep2 + a Test overlap in deep1!
            var (g1, prov1, _, _) = MakeValidSiblingGroup(b1, p1, famTrain);
            var (g2, prov2, _, _) = MakeValidSiblingGroup(b1, p1, famTrain);
            TSiblingGroup.WriteAll(Path.Combine(d1, "sib-train-d11.sib"), [g1]);
            TProv.WriteAll(TProv.SidecarPath(Path.Combine(d1, "sib-train-d11.sib")), prov1);
            TSiblingGroup.WriteAll(Path.Combine(d2, "sib-train-d11.sib"), [g2]);
            TProv.WriteAll(TProv.SidecarPath(Path.Combine(d2, "sib-train-d11.sib")), prov2);

            // Write matching test-d10.bin and train-d10.bin with an exact conflict between deep1 and deep2
            // plus a board collision with test!
            ulong trOwn = b1.Discs(p1), trOpp = b1.Discs(p1.Opponent());
            ulong teOwn = b2.Discs(p2), teOpp = b2.Discs(p2.Opponent());

            // Test bg at D=10
            var teSample = new Trainer::Stello.Trainer.Sample(teOwn, teOpp, 4);
            byte[] sbuf = new byte[Trainer::Stello.Trainer.Sample.Bytes];
            teSample.Write(sbuf);
            File.WriteAllBytes(Path.Combine(bgDir, "test-d10.bin"), sbuf);
            TProv.WriteAll(Path.Combine(bgDir, "test-d10.bin.prov"), [
                new TProv(1, famTest.MinOwn, famTest.MinOpp, 1, 0, 1.0f, 400, 255, 0, 0, 0, 0, (byte)TFamilyRole.TestSealed, (byte)TLabeledKind.GameEnd, (byte)TLabeledSource.RelabeledEgaroucid, 10, (byte)TSplit.Test),
            ]);

            // deep1 new-train-d10.lab has: row0 = ExactEndgame +200 on tr, row1 = teOwn/teOpp (overlap with test!)
            TLabeledSample[] lab1 = [
                new TLabeledSample(trOwn, trOpp, 200, TLabeledKind.ExactEndgame, 54, TLabeledSource.RelabeledEgaroucid, 0, 0),
                new TLabeledSample(teOwn, teOpp, 400, TLabeledKind.DeepHeuristic, 14, TLabeledSource.RelabeledEgaroucid, 0, 75),
            ];
            TProv[] lprov1 = [
                new TProv(10, famTrain.MinOwn, famTrain.MinOpp, 99, 0, 1.0f, 0, 255, 0, 0, 54, 54, (byte)TFamilyRole.TrainCore, (byte)TLabeledKind.ExactEndgame, (byte)TLabeledSource.RelabeledEgaroucid, 10, (byte)TSplit.Train),
                new TProv(11, famTrain.MinOwn, famTrain.MinOpp, 99, 1, 1.0f, 75, 255, 0, 0, 14, 14, (byte)TFamilyRole.TrainCore, (byte)TLabeledKind.DeepHeuristic, (byte)TLabeledSource.RelabeledEgaroucid, 10, (byte)TSplit.Train),
            ];
            TLabeledData.WriteSamples(Path.Combine(d1, "new-train-d10.lab"), lab1);
            TProv.WriteAll(Path.Combine(d1, "new-train-d10.lab.prov"), lprov1);

            // deep2 new-train-d10.lab has: row0 = ExactEndgame -200 on SAME tr board (exact conflict!)
            TLabeledSample[] lab2 = [
                new TLabeledSample(trOwn, trOpp, -200, TLabeledKind.ExactEndgame, 54, TLabeledSource.RelabeledEgaroucid, 0, 0),
            ];
            TProv[] lprov2 = [
                new TProv(12, famTrain.MinOwn, famTrain.MinOpp, 99, 0, 1.0f, 0, 255, 0, 0, 54, 54, (byte)TFamilyRole.TrainCore, (byte)TLabeledKind.ExactEndgame, (byte)TLabeledSource.RelabeledEgaroucid, 10, (byte)TSplit.Train),
            ];
            TLabeledData.WriteSamples(Path.Combine(d2, "new-train-d10.lab"), lab2);
            TProv.WriteAll(Path.Combine(d2, "new-train-d10.lab.prov"), lprov2);

            var rep = TBlind.AuditProvenanceAndYield(
                bgDir,
                [d1, d2],
                manifest,
                new Dictionary<int, HashSet<TBoardKey>>(),
                root,
                v0002SampleCount: 0,
                maxPerDiscsDefault: 2_000_000,
                root);

            Assert.Equal("mismatch", rep.ProvStatus);
            Assert.Equal(1, rep.ExactEndgameConflicts);
            Assert.Equal(1, rep.CrossRoleBoardOverlapsTrainVsTest);
            Assert.Equal(2, rep.SibGroupsValid);
            var dy11 = rep.PerDiscYield.Single(x => x.Discs == 11);
            Assert.Equal(2, dy11.SibTrainGroupsTotal);
            Assert.Equal(1, dy11.SibTrainUniqueParents);
            Assert.Equal(1, dy11.SibTrainRepeatedParents);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
