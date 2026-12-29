// SPDX-License-Identifier: GPL-3.0-only

using Stello.Benchmark;
using Stello.Engine;
using Stello.Engine.Benchmark;
using EngineBoard = Stello.Engine.Board;

namespace Stello.Egaroucid.Tests;

/// <summary>Phase 7 Part A0: match adapters for Edax FM 4.6, Kuroobi (GTP), and neural-reversi (GTP).</summary>
[Collection("Timing")]
public class ExternalMatchAdapterTests
{
    [Fact]
    public void EdaxFm_ValidateEvalFile_RejectsMissingWrongSizeAndWrongShaWithNoFallback()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"stello_fm_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string missing = Path.Combine(tempDir, "eval.dat");
            var missingEx = Assert.Throws<ArgumentException>(() => EdaxMatchPlayer.ValidateFmEvalFile(missing));
            Assert.Contains("missing", missingEx.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("no fallback", missingEx.Message, StringComparison.OrdinalIgnoreCase);

            string wrongSize = Path.Combine(tempDir, "wrong_size.dat");
            File.WriteAllBytes(wrongSize, new byte[128]);
            var sizeEx = Assert.Throws<ArgumentException>(() => EdaxMatchPlayer.ValidateFmEvalFile(wrongSize));
            Assert.Contains("wrong size", sizeEx.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("no fallback", sizeEx.Message, StringComparison.OrdinalIgnoreCase);

            string wrongSha = Path.Combine(tempDir, "wrong_sha.dat");
            using (FileStream fs = File.Create(wrongSha))
            {
                fs.SetLength(EdaxMatchPlayer.FmEvalFileBytes);
            }

            var shaEx = Assert.Throws<ArgumentException>(() => EdaxMatchPlayer.ValidateFmEvalFile(wrongSha));
            Assert.Contains("wrong SHA-256", shaEx.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(EdaxMatchPlayer.FmEvalFileSha256, shaEx.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void EdaxFm_ParseSide_ValidatesDistinctVariantAndRejectsUnsupportedOptions()
    {
        Assert.Throws<ArgumentException>(() => MatchCommands.ParseSide("engine=edax-fm,time-ms=100,book=on"));
        Assert.Throws<ArgumentException>(() => MatchCommands.ParseSide("engine=edax-fm,time-ms=100,eval=default"));
        Assert.Throws<ArgumentException>(() => MatchCommands.ParseSide("engine=edax-fm,time-ms=100,selective=off"));
        Assert.Throws<ArgumentException>(() => MatchCommands.ParseSide("engine=edax-fm,time-ms=100,hash-bits=27"));

        if (EdaxMatchPlayer.FindExecutable(EdaxVariant.Fm) is null)
        {
            return;
        }

        MatchSide fm = MatchCommands.ParseSide("engine=edax-fm,time-ms=100,hash-bits=21");
        string desc = MatchCommands.Describe(fm);
        Assert.Contains("Edax FM 4.6", desc, StringComparison.Ordinal);
        Assert.Contains("bin SHA-256", desc, StringComparison.Ordinal);
        Assert.Contains("eval SHA-256 f81461e05b41", desc, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(EdaxMatchPlayer.FmEvalFileSha256, MatchCommands.ResolveSideEvalSha256("engine=edax-fm,time-ms=100"), ignoreCase: true);
    }

    [Theory]
    [InlineData("engine=kuroobi,time-ms=500,hash-bits=21")]
    [InlineData("engine=kuroobi,time-ms=500,book=on")]
    [InlineData("engine=kuroobi,level=5")]
    [InlineData("engine=kuroobi,time-ms=500,eval=default")]
    [InlineData("engine=kuroobi,std-level=5,solve-empties=12")]
    [InlineData("engine=neural-reversi,time-ms=100")]
    [InlineData("engine=neural-reversi,time-ms=500")]
    [InlineData("engine=neural-reversi,time-ms=1500")]
    [InlineData("engine=neural-reversi,depth=10")]
    [InlineData("engine=neural-reversi,std-level=5")]
    [InlineData("engine=neural-reversi,game-s=15,selective=off")]
    [InlineData("engine=neural-reversi,game-s=15,book=on")]
    [InlineData("engine=neural-reversi,game-s=15,hash-bits=15")]
    public void ParseSide_RejectsInvalidKuroobiAndNeuralReversiOptions(string sideText)
    {
        Assert.Throws<ArgumentException>(() => MatchCommands.ParseSide(sideText));
    }

    [Fact]
    public void GtpBuildArguments_KuroobiAndNeuralReversi_MatchContract()
    {
        string[] kuroobiStd = GtpMatchPlayer.BuildArguments(new GtpEngineOptions(
            GtpEngineKind.Kuroobi,
            "kuroobi-gtp.exe",
            Threads: 1,
            EvalPath: "eval.zst",
            EndgamePath: "endgame.zst",
            FixedDepth: 5,
            SolveEmpties: 10,
            Selective: false));
        Assert.Contains("--no-book", kuroobiStd);
        Assert.Contains("--no-mpc", kuroobiStd);
        Assert.Equal("5", ArgValue(kuroobiStd, "-l"));
        Assert.Equal("10", ArgValue(kuroobiStd, "--solve-empties"));
        Assert.Equal("1", ArgValue(kuroobiStd, "-t"));

        string[] kuroobiTimed = GtpMatchPlayer.BuildArguments(new GtpEngineOptions(
            GtpEngineKind.Kuroobi,
            "kuroobi-gtp.exe",
            Threads: 8,
            EvalPath: "eval.zst",
            EndgamePath: "endgame.zst",
            FixedDepth: 60,
            SolveEmpties: 24,
            TimePerMoveMs: 500,
            Selective: true));
        Assert.DoesNotContain("--no-mpc", kuroobiTimed);
        Assert.Equal("500", ArgValue(kuroobiTimed, "--time-ms"));
        Assert.Equal("24", ArgValue(kuroobiTimed, "--solve-empties"));
        Assert.Equal("8", ArgValue(kuroobiTimed, "-t"));

        string[] nrArgs = GtpMatchPlayer.BuildArguments(new GtpEngineOptions(
            GtpEngineKind.NeuralReversi,
            "cli.exe",
            Threads: 4,
            HashSizeMb: GtpMatchPlayer.HashBitsToMb(21)));
        Assert.Equal("gtp", nrArgs[0]);
        Assert.Equal("4", ArgValue(nrArgs, "--threads"));
        Assert.Equal("32", ArgValue(nrArgs, "--hash-size"));
    }

    [Fact]
    public void GtpMatchPlayer_RejectsMissingOrEmptyKuroobiWeights()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"stello_kuroobi_w_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string missing = Path.Combine(tempDir, "missing.zst");
            string empty = Path.Combine(tempDir, "empty.zst");
            File.WriteAllBytes(empty, []);

            Assert.Throws<ArgumentException>(() => GtpMatchPlayer.ValidateReadableFile(missing, "Kuroobi eval.zst"));
            Assert.Throws<ArgumentException>(() => GtpMatchPlayer.ValidateReadableFile(empty, "Kuroobi endgame.zst"));
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void ToSetboardString_MatchesA1ToH8RowMajorLayout()
    {
        string init = GtpMatchPlayer.ToSetboardString(EngineBoard.Initial, Player.Black);
        string[] parts = init.Split(' ');
        Assert.Equal(2, parts.Length);
        Assert.Equal(64, parts[0].Length);
        Assert.Equal("b", parts[1]);
        // D4 = rank 3, file 3 (index 27) = White ('O'); E4 = 28 = Black ('X')
        // D5 = rank 4, file 3 (index 35) = Black ('X'); E5 = 36 = White ('O')
        Assert.Equal('O', parts[0][27]);
        Assert.Equal('X', parts[0][28]);
        Assert.Equal('X', parts[0][35]);
        Assert.Equal('O', parts[0][36]);
        Assert.Equal(60, parts[0].Count(c => c == '-'));
    }

    [Fact]
    public void TryFindMoveSequence_HandlesForcedPass()
    {
        // Black plays a1; White has no legal move so must pass before Black's next move.
        var board = EngineBoard.Parse(
            ".OXOOO.." +
            "........" +
            "........" +
            "........" +
            "........" +
            "........" +
            "........" +
            "........");
        EngineBoard afterA1 = board.Play(Player.Black, Square.Parse("a1"));
        Assert.False(afterA1.HasLegalMove(Player.White));
        Assert.True(afterA1.HasLegalMove(Player.Black));

        var seq = new List<(Player Player, Square? Move)>();
        Assert.True(GtpMatchPlayer.TryFindMoveSequence(board, Player.Black, afterA1, Player.Black, seq, maxPlies: 3));
        Assert.Equal([(Player.Black, Square.Parse("a1")), (Player.White, (Square?)null)], seq);
    }

    [Fact]
    public void MockGtp_KuroobiSync_Passes_TimeControls_Errors_AndShutdown()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string tempDir = Path.Combine(Path.GetTempPath(), $"stello_mock_gtp_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string logPath = Path.Combine(tempDir, "cmds.log");
            string scriptPath = Path.Combine(tempDir, "mock_gtp.ps1");
            File.WriteAllText(scriptPath, """
                param([string]$LogFile, [string]$Mode = "ok")
                $ErrorActionPreference = 'Stop'
                $replies = @($Mode -split ',')
                $replyIdx = 0
                while ($null -ne ($line = [Console]::In.ReadLine())) {
                    Add-Content -Path $LogFile -Value $line
                    $parts = $line.Trim() -split '\s+'
                    $cmd = $parts[0]
                    switch ($cmd) {
                        'protocol_version' { [Console]::Out.WriteLine("= 2`n") }
                        'name'             { [Console]::Out.WriteLine("= MOCK`n") }
                        'version'          { [Console]::Out.WriteLine("= 0.1`n") }
                        'boardsize'        { [Console]::Out.WriteLine("= `n") }
                        'clear_board'      { [Console]::Out.WriteLine("= `n") }
                        'setboard'         { [Console]::Out.WriteLine("= `n") }
                        'play'             { [Console]::Out.WriteLine("= `n") }
                        'time_settings'    { [Console]::Out.WriteLine("= `n") }
                        'time_left'        { [Console]::Out.WriteLine("= `n") }
                        'genmove' {
                            $m = $replies[[Math]::Min($replyIdx, $replies.Count - 1)]
                            $replyIdx++
                            switch ($m) {
                                'illegal' { [Console]::Out.WriteLine("= a1`n") }
                                'pass'    { [Console]::Out.WriteLine("= pass`n") }
                                'error'   { [Console]::Out.WriteLine("? boom`n") }
                                'eof'     { [Console]::Out.Flush(); exit 1 }
                                'hang'    { Start-Sleep -Seconds 30; [Console]::Out.WriteLine("= d3`n") }
                                default   {
                                    if ($m -match '^[a-h][1-8]$') { [Console]::Out.WriteLine("= $m`n") }
                                    else { [Console]::Out.WriteLine("= d3`n") }
                                }
                            }
                        }
                        'quit' {
                            [Console]::Out.WriteLine("= `n")
                            [Console]::Out.Flush()
                            exit 0
                        }
                        default { [Console]::Out.WriteLine("? unknown`n") }
                    }
                    [Console]::Out.Flush()
                }
                """);

            string startLine = "d3c5e6d2c6d6c7f6f4f3";
            StartLineRegistry.Register(startLine);
            (EngineBoard startBoard, Player startPlayer) = BookTextFormat.Replay(startLine);
            Square legalMove1 = Square.InMask(startBoard.LegalMoves(startPlayer)).First();
            EngineBoard afterMove1 = startBoard.Play(startPlayer, legalMove1);
            Square oppMove = Square.InMask(afterMove1.LegalMoves(startPlayer.Opponent())).First();
            EngineBoard afterOpp = afterMove1.Play(startPlayer.Opponent(), oppMove);

            string psExe = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");

            // 1. Kuroobi board sync via StartLineRegistry + game-s time controls + clean quit
            File.WriteAllText(logPath, "");
            using (var player = new GtpMatchPlayer(new GtpEngineOptions(
                GtpEngineKind.Kuroobi,
                psExe,
                Threads: 1,
                CustomArguments: ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", scriptPath, "-LogFile", logPath, "-Mode", legalMove1.ToString()])))
            {
                player.NewGame();
                var res = player.ChooseMove(startBoard, startPlayer, SearchLimits.TimePerGame(TimeSpan.FromSeconds(15)), CancellationToken.None);
                Assert.Equal(legalMove1, res.Move.Square);
                Assert.True(res.Elapsed >= TimeSpan.Zero);
            }

            string[] kCmds = File.ReadAllLines(logPath);
            Assert.Contains("clear_board", kCmds);
            Assert.Contains("play b d3", kCmds);
            Assert.Contains("play w f3", kCmds);
            Assert.Contains("time_settings 15 0 0", kCmds);
            Assert.Contains(kCmds, c => c.StartsWith("time_left b 15", StringComparison.Ordinal));
            Assert.Contains("quit", kCmds);

            Square legalMove2 = Square.InMask(afterOpp.LegalMoves(startPlayer)).First();
            // 2. neural-reversi setboard + whole-second time-ms + incremental sync (no second clear_board)
            File.WriteAllText(logPath, "");
            using (var player = new GtpMatchPlayer(new GtpEngineOptions(
                GtpEngineKind.NeuralReversi,
                psExe,
                Threads: 1,
                CustomArguments: ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", scriptPath, "-LogFile", logPath, "-Mode", $"{legalMove1},{legalMove2}"])))
            {
                player.NewGame();
                _ = player.ChooseMove(startBoard, startPlayer, SearchLimits.TimePerMove(TimeSpan.FromSeconds(2)), CancellationToken.None);
                _ = player.ChooseMove(afterOpp, startPlayer, SearchLimits.TimePerMove(TimeSpan.FromSeconds(2)), CancellationToken.None);
            }

            string[] nrCmds = File.ReadAllLines(logPath);
            Assert.Contains(nrCmds, c => c.StartsWith("setboard ", StringComparison.Ordinal));
            Assert.Contains("time_settings 0 2 0", nrCmds);
            Assert.Contains($"play w {oppMove}", nrCmds);
            Assert.Equal(2, nrCmds.Count(c => c == "clear_board")); // 1 on startup + 1 on first move; incremental move 2 does NOT clear.

            // 3. Error modes: illegal move, illegal pass, error response, premature EOF
            foreach (string mode in new[] { "illegal", "pass", "error", "eof" })
            {
                using var bad = new GtpMatchPlayer(new GtpEngineOptions(
                    GtpEngineKind.NeuralReversi,
                    psExe,
                    Threads: 1,
                    CustomArguments: ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", scriptPath, "-LogFile", logPath, "-Mode", mode]));
                bad.NewGame();
                Assert.Throws<InvalidOperationException>(() =>
                    bad.ChooseMove(EngineBoard.Initial, Player.Black, SearchLimits.TimePerMove(TimeSpan.FromSeconds(1)), CancellationToken.None));
            }

            // 4. Cancellation terminates promptly
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));
            using var hanging = new GtpMatchPlayer(new GtpEngineOptions(
                GtpEngineKind.NeuralReversi,
                psExe,
                Threads: 1,
                CustomArguments: ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", scriptPath, "-LogFile", logPath, "-Mode", "hang"]));
            hanging.NewGame();
            Assert.ThrowsAny<OperationCanceledException>(() =>
                hanging.ChooseMove(EngineBoard.Initial, Player.Black, SearchLimits.TimePerMove(TimeSpan.FromSeconds(1)), cts.Token));
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void TryFindMoveSequence_HandlesLongPassChain_AndPrunesLateGameFromInitial()
    {
        // Even rows (y=0,2,4,6): empty at x=0 (a1,a3,a5,a7), W at x=1, B at x=2..7.
        // Odd rows (y=1,3,5,7): all B except row 7 has empty a8 and W b8 (so White keeps a disc).
        // Black plays 4 legal moves (a1, a3, a5, a7) while White passes after each (7 plies total, > old maxPlies: 6).
        ulong black = 0UL;
        ulong white = 0UL;
        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                ulong bit = 1UL << (y * 8 + x);
                if (y % 2 == 0 && x == 0)
                {
                    continue;
                }
                else if (y % 2 == 0 && x == 1)
                {
                    white |= bit;
                }
                else
                {
                    black |= bit;
                }
            }
        }

        black &= ~(1UL << (7 * 8 + 0));
        black &= ~(1UL << (7 * 8 + 1));
        white |= 1UL << (7 * 8 + 1);

        var start = new EngineBoard(black, white);
        EngineBoard cur = start;
        Player curP = Player.Black;
        var expected = new List<(Player Player, Square? Move)>();
        for (int i = 0; i < 4; i++)
        {
            while (!cur.HasLegalMove(curP))
            {
                expected.Add((curP, null));
                curP = curP.Opponent();
            }

            Square m = Square.InMask(cur.LegalMoves(curP)).First();
            expected.Add((curP, m));
            cur = cur.Play(curP, m);
            curP = curP.Opponent();
        }

        Assert.Equal(7, expected.Count);
        Assert.Equal(Player.White, curP);

        var found = new List<(Player Player, Square? Move)>();
        bool ok = GtpMatchPlayer.TryFindMoveSequence(start, Player.Black, cur, Player.White, found, maxPlies: 64, requireTargetPlayerPass: true);
        Assert.True(ok);
        Assert.Equal(expected, found);

        // PopCount pruning: late-game board from Board.Initial with maxPlies=14 must return false immediately.
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var lateMoves = new List<(Player Player, Square? Move)>(14);
        bool lateFound = GtpMatchPlayer.TryFindMoveSequence(EngineBoard.Initial, Player.Black, start, Player.Black, lateMoves, maxPlies: 14);
        sw.Stop();
        Assert.False(lateFound);
        Assert.True(sw.ElapsedMilliseconds < 100, $"Late-game TryFindMoveSequence took {sw.ElapsedMilliseconds} ms (expected < 100 ms).");
    }

    [Fact]
    public void LiveSmoke_EdaxFm_PlaysValidGame()
    {
        if (EdaxMatchPlayer.FindExecutable(EdaxVariant.Fm) is null)
        {
            return;
        }

        MatchSide stello = MatchCommands.ParseSide("depth=2,name=stello");
        MatchSide fm = MatchCommands.ParseSide("engine=edax-fm,depth=4,hash-bits=18,name=edax-fm");
        string start = "d3c5e6d2c6d6c7f6f4f3";
        IReadOnlyList<MatchPair> pairs = new EngineMatch(stello, fm, 1).Play([start], null, CancellationToken.None);
        Assert.Single(pairs);
        Assert.True(pairs[0].AFirst.StatsB.Searched > 5);
        Assert.True(pairs[0].BFirst.StatsB.Searched > 5);
    }

    [Fact]
    public void LiveSmoke_Kuroobi_PlaysValidGame()
    {
        if (GtpMatchPlayer.FindExecutable(GtpEngineKind.Kuroobi) is null)
        {
            return;
        }

        string start = "d3c5e6d2c6d6c7f6f4f3";
        StartLineRegistry.Register(start);
        MatchSide stello = MatchCommands.ParseSide("depth=2,name=stello");
        MatchSide kuroobi = MatchCommands.ParseSide("engine=kuroobi,depth=4,solve-empties=8,name=kuroobi");
        IReadOnlyList<MatchPair> pairs = new EngineMatch(stello, kuroobi, 1).Play([start], null, CancellationToken.None);
        Assert.Single(pairs);
        Assert.True(pairs[0].AFirst.StatsB.Searched > 5);
        Assert.True(pairs[0].BFirst.StatsB.Searched > 5);
    }

    [Fact]
    public void LiveSmoke_NeuralReversi_PlaysValidGame()
    {
        if (GtpMatchPlayer.FindExecutable(GtpEngineKind.NeuralReversi) is null)
        {
            return;
        }

        MatchSide stello = MatchCommands.ParseSide("depth=2,name=stello");
        MatchSide nr = MatchCommands.ParseSide("engine=neural-reversi,time-ms=1000,hash-bits=21,name=nr");
        string start = "d3c5e6d2c6d6c7f6f4f3";
        IReadOnlyList<MatchPair> pairs = new EngineMatch(stello, nr, 1).Play([start], null, CancellationToken.None);
        Assert.Single(pairs);
        Assert.True(pairs[0].AFirst.StatsB.Searched > 5);
        Assert.True(pairs[0].BFirst.StatsB.Searched > 5);
    }

    [Fact]
    public void EgaroucidCpp_ParseResult_AcceptsDoubleProbabilityAndNeverRoundsSelectiveToExact()
    {
        int policy = Enumerable.Range(0, 64).First(p => EngineBoard.Initial.IsLegal(Player.Black, EgaroucidPlayer.ToSquare(p)));

        var sel999 = EgaroucidCppMatchPlayer.ParseResult(
            $"bestmove {policy} score 4 depth 12 prob 99.9 end 1 nodes 12345 ms 100",
            EngineBoard.Initial, Player.Black, TimeSpan.FromMilliseconds(100), "egaroucid8-runner");
        Assert.Equal(ScoreKind.Heuristic, sel999.Kind);
        Assert.Equal(4, sel999.Score);
        Assert.Equal(12345, sel999.Nodes);

        var sel9999 = EgaroucidCppMatchPlayer.ParseResult(
            $"bestmove {policy} score 2 depth 14 prob 99.99 end 1 nodes 54321 ms 120",
            EngineBoard.Initial, Player.Black, TimeSpan.FromMilliseconds(120), "egaroucid8-runner");
        Assert.Equal(ScoreKind.Heuristic, sel9999.Kind);

        var exactInt = EgaroucidCppMatchPlayer.ParseResult(
            $"bestmove {policy} score 6 depth 20 prob 100 end 1 nodes 999 ms 50",
            EngineBoard.Initial, Player.Black, TimeSpan.FromMilliseconds(50), "egaroucid-runner");
        Assert.Equal(ScoreKind.Exact, exactInt.Kind);

        var exactDouble = EgaroucidCppMatchPlayer.ParseResult(
            $"bestmove {policy} score 6 depth 20 prob 100.0 end 1 nodes 999 ms 50",
            EngineBoard.Initial, Player.Black, TimeSpan.FromMilliseconds(50), "egaroucid8-runner");
        Assert.Equal(ScoreKind.Exact, exactDouble.Kind);

        var midgame100 = EgaroucidCppMatchPlayer.ParseResult(
            $"bestmove {policy} score 0 depth 10 prob 100 end 0 nodes 500 ms 10",
            EngineBoard.Initial, Player.Black, TimeSpan.FromMilliseconds(10), "egaroucid8-runner");
        Assert.Equal(ScoreKind.Heuristic, midgame100.Kind);

        Assert.Throws<InvalidOperationException>(() => EgaroucidCppMatchPlayer.ParseResult(
            $"bestmove {policy} score 0 depth 10 prob NaN end 1 nodes 500 ms 10",
            EngineBoard.Initial, Player.Black, TimeSpan.FromMilliseconds(10), "egaroucid8-runner"));
        Assert.Throws<InvalidOperationException>(() => EgaroucidCppMatchPlayer.ParseResult(
            $"bestmove {policy} score 0 depth 10 prob 101 end 1 nodes 500 ms 10",
            EngineBoard.Initial, Player.Black, TimeSpan.FromMilliseconds(10), "egaroucid8-runner"));
    }

    [Fact]
    public void EgaroucidCpp_MapMpcLevel_And_ReadyHandshake_DistinguishVersions()
    {
        Assert.Equal((6, 100.0), EgaroucidCppMatchPlayer.MapMpcLevel(EgaroucidCppVersion.V78, "100"));
        Assert.Equal((7, 100.0), EgaroucidCppMatchPlayer.MapMpcLevel(EgaroucidCppVersion.V80, "100"));
        Assert.Equal((6, 99.99), EgaroucidCppMatchPlayer.MapMpcLevel(EgaroucidCppVersion.V80, "99.99"));
        Assert.Throws<ArgumentException>(() => EgaroucidCppMatchPlayer.MapMpcLevel(EgaroucidCppVersion.V78, "99.99"));

        EgaroucidCppMatchPlayer.VerifyReadyHandshake("ready engine=7.8 mpc100=6 nnue=0 lazy=0", EgaroucidCppVersion.V78, "egaroucid-runner");
        EgaroucidCppMatchPlayer.VerifyReadyHandshake("ready engine=8.0 mpc100=7 nnue=1 lazy=6", EgaroucidCppVersion.V80, "egaroucid8-runner");
        Assert.Throws<InvalidOperationException>(() =>
            EgaroucidCppMatchPlayer.VerifyReadyHandshake("ready engine=8.0 mpc100=7 nnue=1 lazy=6", EgaroucidCppVersion.V78, "egaroucid-runner"));
        Assert.Throws<InvalidOperationException>(() =>
            EgaroucidCppMatchPlayer.VerifyReadyHandshake("ready engine=7.8 mpc100=6 nnue=0 lazy=0", EgaroucidCppVersion.V80, "egaroucid8-runner"));
    }

    [Fact]
    public void EgaroucidResources_RejectsV80DirectoryAndAcceptsV78Directory()
    {
        string? v78 = EgaroucidResources.FindDirectory();
        string? v80 = EgaroucidCppMatchPlayer.FindResourceDirectory(EgaroucidCppVersion.V80);
        if (v78 is not null)
        {
            Assert.True(EgaroucidResources.IsResourceDirectory(v78));
            Assert.False(EgaroucidCppMatchPlayer.IsV80ResourceDirectory(v78));
        }

        if (v80 is not null)
        {
            Assert.True(EgaroucidCppMatchPlayer.IsV80ResourceDirectory(v80));
            Assert.False(EgaroucidResources.IsResourceDirectory(v80));
        }
    }

    [Fact]
    public void Egaroucid8Cpp_ParseSide_DefaultsAndLazyLeafLabel()
    {
        if (EgaroucidCppMatchPlayer.FindRunnerExecutable(EgaroucidCppVersion.V80) is null ||
            EgaroucidCppMatchPlayer.FindResourceDirectory(EgaroucidCppVersion.V80) is null)
        {
            return;
        }

        MatchSide timed = MatchCommands.ParseSide("engine=egaroucid8-cpp,time-ms=100,name=eg8");
        Assert.Equal(20, timed.HashBits);
        string timedDesc = MatchCommands.Describe(timed);
        Assert.Contains("Egaroucid 8.0.0", timedDesc, StringComparison.Ordinal);
        Assert.Contains("bin SHA-256", timedDesc, StringComparison.Ordinal);
        Assert.Contains("eval SHA-256", timedDesc, StringComparison.Ordinal);
        Assert.DoesNotContain("lazy leaves", timedDesc, StringComparison.Ordinal);

        MatchSide level = MatchCommands.ParseSide("engine=egaroucid8-cpp,std-level=5,name=eg8l5");
        Assert.Contains("MPC-off, lazy leaves", MatchCommands.Describe(level), StringComparison.Ordinal);
        Assert.NotNull(MatchCommands.ResolveSideEvalSha256("engine=egaroucid8-cpp,time-ms=100"));
    }

    [Fact]
    public void LiveSmoke_Egaroucid8Cpp_Timed1t8t_Mpc100MatchesLevel10_AndColdSolveRepeatable()
    {
        if (EgaroucidCppMatchPlayer.FindRunnerExecutable(EgaroucidCppVersion.V80) is null ||
            EgaroucidCppMatchPlayer.FindResourceDirectory(EgaroucidCppVersion.V80) is null)
        {
            return;
        }

        // Timed 100 ms at 1t and 8t (exercises double prob values such as 99.9).
        foreach (int threads in new[] { 1, 8 })
        {
            using var timedPlayer = new EgaroucidCppMatchPlayer(20, threads, EgaroucidCppVersion.V80);
            timedPlayer.NewGame();
            var res = timedPlayer.ChooseMove(EngineBoard.Initial, Player.Black,
                SearchLimits.TimePerMove(TimeSpan.FromMilliseconds(100)) with { Threads = threads }, CancellationToken.None);
            Assert.NotNull(res.Move.Square);
            Assert.True(EngineBoard.Initial.IsLegal(Player.Black, res.Move.Square.Value));
        }

        // --mpc 100 must send index 7 on 8.0.0 (matching level 10 on g01e48, not index 6 / 99.99%).
        BenchmarkPosition g01e48 = BenchmarkPosition.Load(Program.DataFile("midgame.txt")).First(p => p.Id == "g01e48");
        using (var midPlayer = new EgaroucidCppMatchPlayer(20, 1, EgaroucidCppVersion.V80))
        {
            midPlayer.NewGame();
            var byMpc = midPlayer.SearchDepth(g01e48.Board, g01e48.Player, 10, EgaroucidCppMatchPlayer.MapMpcLevel(EgaroucidCppVersion.V80, "100").Index);
            midPlayer.NewGame();
            var byLevel = midPlayer.ChooseMove(g01e48.Board, g01e48.Player, SearchLimits.FixedDepth(10), CancellationToken.None);
            Assert.Equal(byLevel.Nodes, byMpc.Nodes);
            Assert.Equal(byLevel.Score, byMpc.Score);
            Assert.Equal(byLevel.Move, byMpc.Move);
        }

        // Repeated cold solves on FFO #40 must give identical nodes (verifies lttable reset).
        BenchmarkPosition ffo40 = BenchmarkPosition.Load(Program.DataFile("ffo-40-59.txt")).First(p => p.Id == "40");
        using (var solvePlayer = new EgaroucidCppMatchPlayer(20, 1, EgaroucidCppVersion.V80))
        {
            solvePlayer.NewGame();
            var pass1 = solvePlayer.ChooseMove(ffo40.Board, ffo40.Player, SearchLimits.Solve, CancellationToken.None);
            solvePlayer.NewGame();
            var pass2 = solvePlayer.ChooseMove(ffo40.Board, ffo40.Player, SearchLimits.Solve, CancellationToken.None);
            Assert.Equal(ScoreKind.Exact, pass1.Kind);
            Assert.Equal(38, pass1.Score);
            Assert.Equal("a2", pass1.Move.ToString());
            Assert.Equal(pass1.Nodes, pass2.Nodes);
            Assert.Equal(pass1.Score, pass2.Score);
            Assert.Equal(pass1.Move, pass2.Move);
        }
    }

    private static string? ArgValue(string[] args, string flag)
    {
        int idx = Array.IndexOf(args, flag);
        return idx >= 0 && idx + 1 < args.Length ? args[idx + 1] : null;
    }
}
