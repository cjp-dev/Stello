// SPDX-License-Identifier: GPL-3.0-only

using Stello.Benchmark;
using Stello.Engine;
using Stello.Engine.Benchmark;
using EngineBoard = Stello.Engine.Board;

namespace Stello.Egaroucid.Tests;

/// <summary>The tests that measure time: they do not run at the same time as other tests.</summary>
[CollectionDefinition("Timing", DisableParallelization = true)]
public class TimingCollection;

/// <summary>Match sides and players of the benchmark tool.</summary>
[Collection("Timing")]
public class MatchAdapterTests
{
    [Fact]
    public void EgaroucidSquares_AreStellosTurnedHalfWayRound()
    {
        Assert.Equal("a1", EgaroucidCppMatchPlayer.ToSquare(63).ToString());
        Assert.Equal("h8", EgaroucidCppMatchPlayer.ToSquare(0).ToString());
        for (int index = 0; index < 64; index++)
        {
            ulong egaroucid = EgaroucidCppMatchPlayer.ReverseBits(1UL << index);
            Assert.Equal(index, EgaroucidCppMatchPlayer.ToSquare(System.Numerics.BitOperations.TrailingZeroCount(egaroucid)).Index);
        }
    }

    [Fact]
    public void SolveBench_SelectsFfoPositions50Through59()
    {
        List<BenchmarkPosition> all = BenchmarkPosition.Load(Program.DataFile("ffo-40-59.txt"));

        List<BenchmarkPosition> selected = BenchCommands.SelectByIdRange(all, 50, 59);

        Assert.Equal(Enumerable.Range(50, 10).Select(id => id.ToString()), selected.Select(position => position.Id));
    }

    [Theory]
    [InlineData("engine=egaroucid8-cpp,depth=5")]
    [InlineData("level=5")]
    [InlineData("seed=3,time-ms=100")]
    [InlineData("engine=egaroucid8-cpp,time-ms=100,level=5")]
    [InlineData("engine=egaroucid8-cpp,time-ms=100,hash-bits=28")]
    [InlineData("engine=unknown,time-ms=100")]
    [InlineData("engine=egaroucid,time-ms=100")]
    [InlineData("engine=egaroucid-cpp,time-ms=100")]
    [InlineData("time-ms=100,book=yes")]
    [InlineData("depth=5,opt=ybwc")]
    [InlineData("depth=5,opt=unknown=on")]
    [InlineData("depth=5,opt=selective=maybe")]
    [InlineData("depth=5,opt=soft-pct=101")]
    [InlineData("depth=5,opt=ybwc=off,opt=ybwc=on")]
    [InlineData("engine=stello-v2,depth=5,opt=ybwc=off")]
    public void ParseSide_RejectsInvalidSides(string text)
    {
        Assert.Throws<ArgumentException>(() => MatchCommands.ParseSide(text));
    }

    [Fact]
    public void ParseSide_AppliesRepeatedOptSearchSwitches()
    {
        MatchSide side = MatchCommands.ParseSide("depth=4,opt=selective=off,opt=soft-pct=50,opt=mpc=150,opt=ybwc=off");

        Assert.NotNull(side.Options);
        Assert.False(side.Options.Selective);
        Assert.Equal(50, side.Options.SoftTimePercent);
        Assert.Equal(150, side.Options.ProbCutPercent);
        Assert.False(side.Options.Ybwc);
        Assert.Contains("Multi-ProbCut off", MatchCommands.Describe(side), StringComparison.Ordinal);
        Assert.Contains("YBWC off", MatchCommands.Describe(side), StringComparison.Ordinal);
    }

    [Fact]
    public void ParseSide_KeepsExistingNamedSearchSwitches()
    {
        MatchSide side = MatchCommands.ParseSide("depth=4,soft-pct=50,mpc=150,ybwc=off");

        Assert.NotNull(side.Options);
        Assert.Equal(50, side.Options.SoftTimePercent);
        Assert.Equal(150, side.Options.ProbCutPercent);
        Assert.True(side.Options.Selective);
        Assert.False(side.Options.Ybwc);
    }

    /// <summary>The saved scores were solved by another engine, the C# port of Egaroucid that Stello had until version 7.0.</summary>
    [Fact]
    public void MakeExact_FindsTheSavedScoreOfEveryMove()
    {
        List<BenchmarkPosition> saved = BenchmarkPosition.Load(Program.DataFile("midgame-exact.txt"))
            .Where(p => p.Board.EmptyCount == 24).Take(3).ToList();
        Assert.Equal(3, saved.Count);
        var engine = new SearchEngine(19);
        foreach (BenchmarkPosition position in saved)
        {
            BenchmarkPosition solved = QualityCommands.SolveMoves(engine, position with { Score = null, MoveScores = [] }, threads: 4, CancellationToken.None);

            Assert.Equal(position.Score, solved.Score);
            Assert.Equal(position.MoveScores, solved.MoveScores);
        }
    }

    [Fact]
    public void EngineMatch_StelloOne_PlaysWholeGamesAgainstStello()
    {
        // Stello 1, the frozen copy of the engine Stello 2 started from, as a match side.
        MatchSide stello = MatchCommands.ParseSide("depth=3,name=stello");
        MatchSide stelloOne = MatchCommands.ParseSide("engine=stello-v1,depth=3,name=stello-v1");
        Assert.StartsWith("Stello 1, depth 3", MatchCommands.Describe(stelloOne), StringComparison.Ordinal);

        IReadOnlyList<MatchPair> pairs = new EngineMatch(stello, stelloOne, 2).Play(["d3c3c4c5f6f3f4e2d2c2", "d3c5e6d2c6d6c7f6f4f3b4"], null, CancellationToken.None);

        Assert.Equal(2, pairs.Count);
        Assert.All(pairs, pair => Assert.True(pair.AFirst.Moves.Count > 40 && pair.BFirst.Moves.Count > 40));
    }

    [Fact]
    public void StdLevelMatchPlayer_MatchesExactThresholdsAndMidgameSelectivity()
    {
        MatchSide l10 = MatchCommands.ParseSide("std-level=10,hash-bits=16");
        Assert.Contains("std-level 10 (exact <=20, 100%)", MatchCommands.Describe(l10), StringComparison.Ordinal);
        Assert.False(l10.Options!.Selective);

        MatchSide l1 = MatchCommands.ParseSide("std-level=1,hash-bits=16");
        Assert.Contains("std-level 1 (exact <=2, 100%)", MatchCommands.Describe(l1), StringComparison.Ordinal);
        using var l1Player = (StdLevelMatchPlayer)l1.CreatePlayer!();
        l1Player.NewGame();

        // At 6 empties (inside L1 C# gap 3..8e), L1 plays heuristic 1-ply eval, NOT exact solve.
        var gapBoard = EngineBoard.Parse(
            ".OOOOOX." +
            "OOOOOOOX" +
            "OOOOOOOX" +
            "OOOOOOOX" +
            "OOOOOOOX" +
            "OOOOOOOX" +
            "OOOOOO.X" +
            ".OOOOO..");
        Stello.Engine.SearchResult gapRes = l1Player.ChooseMove(gapBoard, Player.Black, SearchLimits.FixedDepth(1), CancellationToken.None);
        Assert.Equal(ScoreKind.Heuristic, gapRes.Kind);
        Assert.Equal(1, gapRes.Depth);
        Assert.True(gapBoard.IsLegal(Player.Black, gapRes.Move.Square!.Value));

        // At 2 empties (<= ExactSolveThreshold(1)), L1 solves exact.
        var exactBoard = EngineBoard.Parse(
            ".OOOOOOX" +
            "OOOOOOOX" +
            "OOOOOOOX" +
            "OOOOOOOX" +
            "OOOOOOOX" +
            "OOOOOOOX" +
            "OOOOOOOX" +
            "XOOOOOO.");
        Stello.Engine.SearchResult exactRes = l1Player.ChooseMove(exactBoard, Player.Black, SearchLimits.FixedDepth(1), CancellationToken.None);
        Assert.Equal(ScoreKind.Exact, exactRes.Kind);

        Assert.Throws<ArgumentException>(() => MatchCommands.ParseSide("engine=stello-v5,std-level=1"));
        Assert.Equal(2, StdLevelMatchPlayer.ExactSolveThreshold(1));
        Assert.Equal(10, StdLevelMatchPlayer.ExactSolveThreshold(5));
        Assert.Equal(20, StdLevelMatchPlayer.ExactSolveThreshold(10));
        Assert.Equal(21, StdLevelMatchPlayer.ExactSolveThreshold(15));
        Assert.Equal(24, StdLevelMatchPlayer.ExactSolveThreshold(20));
    }
}
