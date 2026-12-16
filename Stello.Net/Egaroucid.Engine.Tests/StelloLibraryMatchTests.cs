// SPDX-License-Identifier: GPL-3.0-only
extern alias Trainer;

using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using Stello.Benchmark;
using Stello.BookTool;
using Stello.Engine;
using Stello.Engine.Benchmark;
using Stello.Engine.Evaluation;
using Stello.Engine.Search;
using EngineBoard = Stello.Engine.Board;
using EngineSearchResult = Stello.Engine.SearchResult;

namespace Stello.Egaroucid.Tests;

[Collection("Timing")]
public sealed class StelloLibraryMatchTests(ReferenceLibraryFixture fixture) : IClassFixture<ReferenceLibraryFixture>
{
    [Theory]
    [InlineData("engine=stello-lib,depth=1", "needs lib and sha256")]
    [InlineData("depth=1,lib=ignored", "only for engine=stello-lib")]
    [InlineData("engine=stello-lib,depth=1,lib=ignored,sha256=ignored,book=on", "no book or search switches")]
    [InlineData("engine=stello-lib,depth=1,lib=ignored,sha256=ignored,opt=ybwc=off", "no book or search switches")]
    [InlineData("engine=stello-v4,depth=1,book=on", "no book or search switches")]
    [InlineData("engine=stello-v4,depth=1,opt=ybwc=off", "no book or search switches")]
    [InlineData("engine=stello-v5,depth=1,book=on", "no book or search switches")]
    [InlineData("engine=stello-v5,depth=1,opt=ybwc=off", "no book or search switches")]
    [InlineData("engine=stello-v6,depth=1,book=on", "no book or search switches")]
    [InlineData("engine=stello-v6,depth=1,opt=ybwc=off", "no book or search switches")]
    [InlineData("engine=edax,depth=1,book=on", "no book or search switches")]
    [InlineData("engine=edax,level=5", "only for engine=egaroucid")]
    [InlineData("engine=edax-avx,depth=1,book=on", "no book or search switches")]
    [InlineData("engine=edax-avx,level=5", "only for engine=egaroucid")]
    [InlineData("engine=egaroucid-cpp,level=1,book=on", "no book or search switches")]
    [InlineData("engine=egaroucid-cpp,level=1,book-acc=1", "no book or search switches")]
    [InlineData("engine=egaroucid-cpp,depth=1", "only for engine=stello")]
    [InlineData("engine=stello-lib,depth=1,lib=a,lib=b,sha256=ignored", "given more than once")]
    [InlineData("engine=stello-lib,depth=1,lib=ignored,sha256=a,sha256=b", "given more than once")]
    public void ParseSide_RejectsInvalidLibraryOptions(string text, string message)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() => MatchCommands.ParseSide(text));

        Assert.Contains(message, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void StelloV4_SearchesWhenReferenceLibraryIsPresent()
    {
        string repoRef = System.IO.Path.Combine(Program.RepositoryFolder(), "Stello.Cpp", "ref",
            OperatingSystem.IsWindows() ? "stello_engine_v4.dll" : OperatingSystem.IsMacOS() ? "libstello_engine_v4.dylib" : "libstello_engine_v4.so");
        if (!File.Exists(repoRef))
        {
            return;
        }

        MatchSide side = MatchCommands.ParseSide("engine=stello-v4,depth=4,name=v4");
        using var player = (StelloLibraryMatchPlayer)side.NewPlayer();
        player.NewGame();
        EngineSearchResult result = player.ChooseMove(EngineBoard.Initial, Player.Black, SearchLimits.FixedDepth(4, useOpeningBook: false), CancellationToken.None);

        Assert.Equal(4, result.Depth);
        Assert.True(result.Nodes > 0);
    }

    [Fact]
    public void StelloV5_SearchesWhenReferenceLibraryIsPresent()
    {
        string repoRef = System.IO.Path.Combine(Program.RepositoryFolder(), "Stello.Cpp", "ref",
            OperatingSystem.IsWindows() ? "stello_engine_v5.dll" : OperatingSystem.IsMacOS() ? "libstello_engine_v5.dylib" : "libstello_engine_v5.so");
        if (!File.Exists(repoRef))
        {
            return;
        }

        MatchSide side = MatchCommands.ParseSide("engine=stello-v5,depth=4,name=v5");
        using var player = (StelloLibraryMatchPlayer)side.NewPlayer();
        player.NewGame();
        EngineSearchResult result = player.ChooseMove(EngineBoard.Initial, Player.Black, SearchLimits.FixedDepth(4, useOpeningBook: false), CancellationToken.None);

        Assert.Equal(4, result.Depth);
        Assert.True(result.Nodes > 0);
    }

    [Fact]
    public void StelloV6_LoadsSearchesAndTearsDownAlongsideCurrentAndV5()
    {
        string repoRef = System.IO.Path.Combine(Program.RepositoryFolder(), "Stello.Cpp", "ref",
            OperatingSystem.IsWindows() ? "stello_engine_v6.dll" : OperatingSystem.IsMacOS() ? "libstello_engine_v6.dylib" : "libstello_engine_v6.so");
        if (!File.Exists(repoRef))
        {
            return;
        }

        (string v6Path, string v6Hash, string v6Version) = StelloLibrary.ResolveV6();
        Assert.Equal("6.0.0", v6Version);
        using (StelloLibrary v6Lib = StelloLibrary.Open(v6Path, v6Hash))
        {
            Assert.Equal(60_000u, v6Lib.Version);
        }

        MatchSide v6Side = MatchCommands.ParseSide("engine=stello-v6,depth=4,name=v6");
        using var v6Player = Assert.IsType<StelloLibraryMatchPlayer>(v6Side.NewPlayer());
        var current = new SearchEngine(10);
        var limits = SearchLimits.FixedDepth(4, useOpeningBook: false, hashBits: 10);

        v6Player.NewGame();
        EngineSearchResult v6Result = v6Player.ChooseMove(EngineBoard.Initial, Player.Black, limits, CancellationToken.None);
        EngineSearchResult currentResult = current.Search(EngineBoard.Initial, Player.Black, limits);

        Assert.Equal(4, v6Result.Depth);
        Assert.True(v6Result.Nodes > 0);
        Assert.NotNull(v6Result.Move.Square);
        Assert.True(EngineBoard.Initial.IsLegal(Player.Black, v6Result.Move.Square.Value));
        Assert.NotNull(currentResult.Move.Square);

        string v5Ref = System.IO.Path.Combine(Program.RepositoryFolder(), "Stello.Cpp", "ref",
            OperatingSystem.IsWindows() ? "stello_engine_v5.dll" : OperatingSystem.IsMacOS() ? "libstello_engine_v5.dylib" : "libstello_engine_v5.so");
        if (File.Exists(v5Ref))
        {
            MatchSide v5Side = MatchCommands.ParseSide("engine=stello-v5,depth=4,name=v5");
            using var v5Player = Assert.IsType<StelloLibraryMatchPlayer>(v5Side.NewPlayer());
            v5Player.NewGame();
            EngineSearchResult v5Result = v5Player.ChooseMove(EngineBoard.Initial, Player.Black, limits, CancellationToken.None);
            Assert.Equal(4, v5Result.Depth);
            Assert.True(v5Result.Nodes > 0);
        }

        // Also verify BenchSearcher resolves --engine stello-v6 and disposes cleanly.
        using BenchSearcher bench = BenchSearcher.Create(Options.Parse(["--engine", "stello-v6", "--hash-bits", "10"]), limits, "depth 4");
        EngineSearchResult benchResult = bench.Search(new BenchmarkPosition("init", EngineBoard.Initial, Player.Black, null, []));
        Assert.Equal(4, benchResult.Depth);
        Assert.Equal(v6Result.Nodes, benchResult.Nodes);
    }

    [Fact]
    public void MakeStarts_PrefixFree_RemovesAncestorsAndKeepsDeepest()
    {
        string tempBook = System.IO.Path.Combine(fixture.Folder, "prefix-book.txt");
        string tempOut = System.IO.Path.Combine(fixture.Folder, "prefix-starts.txt");
        File.WriteAllText(tempBook,
            BookTextFormat.FirstLine + "\n" +
            "d3 c3:0:H:60s:d10:v5\n" +
            "d3c3 c4:0:H:60s:d10:v5\n" +
            "d3c3c4 c5:0:H:60s:d10:v5\n");

        Options opts = Options.Parse(["--book", tempBook, "--plies", "1-3", "--max-value", "100", "--out", tempOut], "prefix-free");
        Assert.Equal(0, MatchCommands.MakeStarts(opts));
        using (StreamReader r1 = File.OpenText(tempOut))
        {
            Assert.Equal(3, BookMatch.ReadStarts(r1).Count);
        }

        Options pfOpts = Options.Parse(["--book", tempBook, "--plies", "1-3", "--max-value", "100", "--prefix-free", "--out", tempOut], "prefix-free");
        Assert.Equal(0, MatchCommands.MakeStarts(pfOpts));
        using (StreamReader r2 = File.OpenText(tempOut))
        {
            List<string> lines = BookMatch.ReadStarts(r2);
            Assert.Single(lines);
            Assert.Equal("d3c3c4", lines[0]);
        }
    }

    [Fact]
    public void EdaxPlayer_SearchesMovetimeDepthSolvePassAndDisposesCleanly()
    {
        if (EdaxMatchPlayer.FindExecutable() is null)
        {
            return;
        }

        MatchSide defaultSide = MatchCommands.ParseSide("engine=edax,time-ms=50,name=edax50");
        Assert.Equal(EdaxMatchPlayer.DefaultHashBits, defaultSide.HashBits);

        using (var player = Assert.IsType<EdaxMatchPlayer>(defaultSide.NewPlayer()))
        {
            player.NewGame();
            EngineSearchResult r1 = player.ChooseMove(EngineBoard.Initial, Player.Black, defaultSide.Limits, CancellationToken.None);
            Assert.NotNull(r1.Move.Square);
            Assert.True(EngineBoard.Initial.IsLegal(Player.Black, r1.Move.Square.Value));

            // Continue game after opponent reply to verify usermove TT-preserving sync.
            EngineBoard after1 = EngineBoard.Initial.Play(Player.Black, r1.Move.Square.Value);
            Square oppMove = Square.InMask(after1.LegalMoves(Player.White)).First();
            EngineBoard after2 = after1.Play(Player.White, oppMove);
            EngineSearchResult r2 = player.ChooseMove(after2, Player.Black, defaultSide.Limits, CancellationToken.None);
            Assert.NotNull(r2.Move.Square);
            Assert.True(after2.IsLegal(Player.Black, r2.Move.Square.Value));

            // Solve FFO #40 exact (+38, a2).
            BenchmarkPosition ffo40 = BenchmarkPosition.Load(Program.DataFile("ffo-40-59.txt")).First(p => p.Id == "40");
            player.NewGame();
            EngineSearchResult solved = player.ChooseMove(ffo40.Board, ffo40.Player, SearchLimits.Solve, CancellationToken.None);
            Assert.Equal(ScoreKind.Exact, solved.Kind);
            Assert.Equal(38, solved.Score);
            Assert.Equal("a2", solved.Move.ToString());
        }

        // Verify 2-thread solve also disposes cleanly.
        MatchSide mtSide = MatchCommands.ParseSide("engine=edax,depth=6,threads=2,hash-bits=16");
        using var mtPlayer = Assert.IsType<EdaxMatchPlayer>(mtSide.NewPlayer());
        mtPlayer.NewGame();
        EngineSearchResult mtRes = mtPlayer.ChooseMove(EngineBoard.Initial, Player.Black, mtSide.Limits, CancellationToken.None);
        Assert.NotNull(mtRes.Move.Square);
    }

    [Fact]
    public void EdaxAvxPlayer_SearchesMovetimeDepthSolvePassAndDisposesCleanly()
    {
        if (EdaxMatchPlayer.FindExecutable(EdaxVariant.Avx) is null)
        {
            return;
        }

        MatchSide defaultSide = MatchCommands.ParseSide("engine=edax-avx,time-ms=50,name=edaxavx50");
        Assert.Equal(EdaxMatchPlayer.DefaultHashBits, defaultSide.HashBits);

        using (var player = Assert.IsType<EdaxMatchPlayer>(defaultSide.NewPlayer()))
        {
            player.NewGame();
            EngineSearchResult r1 = player.ChooseMove(EngineBoard.Initial, Player.Black, defaultSide.Limits, CancellationToken.None);
            Assert.NotNull(r1.Move.Square);
            Assert.True(EngineBoard.Initial.IsLegal(Player.Black, r1.Move.Square.Value));

            // Continue game after opponent reply to verify usermove TT-preserving sync.
            EngineBoard after1 = EngineBoard.Initial.Play(Player.Black, r1.Move.Square.Value);
            Square oppMove = Square.InMask(after1.LegalMoves(Player.White)).First();
            EngineBoard after2 = after1.Play(Player.White, oppMove);
            EngineSearchResult r2 = player.ChooseMove(after2, Player.Black, defaultSide.Limits, CancellationToken.None);
            Assert.NotNull(r2.Move.Square);
            Assert.True(after2.IsLegal(Player.Black, r2.Move.Square.Value));

            // Solve FFO #40 exact (+38, a2).
            BenchmarkPosition ffo40 = BenchmarkPosition.Load(Program.DataFile("ffo-40-59.txt")).First(p => p.Id == "40");
            player.NewGame();
            EngineSearchResult solved = player.ChooseMove(ffo40.Board, ffo40.Player, SearchLimits.Solve, CancellationToken.None);
            Assert.Equal(ScoreKind.Exact, solved.Kind);
            Assert.Equal(38, solved.Score);
            Assert.Equal("a2", solved.Move.ToString());
        }

        // Verify 2-thread solve also disposes cleanly.
        MatchSide mtSide = MatchCommands.ParseSide("engine=edax-avx,depth=6,threads=2,hash-bits=16");
        using var mtPlayer = Assert.IsType<EdaxMatchPlayer>(mtSide.NewPlayer());
        mtPlayer.NewGame();
        EngineSearchResult mtRes = mtPlayer.ChooseMove(EngineBoard.Initial, Player.Black, mtSide.Limits, CancellationToken.None);
        Assert.NotNull(mtRes.Move.Square);
    }

    [Fact]
    public void EgaroucidCppPlayer_SearchesMovetimeLevelSolveMtAndDisposesCleanly()
    {
        if (EgaroucidCppMatchPlayer.FindRunnerExecutable() is null || EgaroucidResources.FindDirectory() is null)
        {
            return;
        }

        MatchSide defaultSide = MatchCommands.ParseSide("engine=egaroucid-cpp,time-ms=50,name=egcpp50");
        Assert.Equal(EgaroucidCppMatchPlayer.DefaultHashBits, defaultSide.HashBits);

        using (var player = Assert.IsType<EgaroucidCppMatchPlayer>(defaultSide.NewPlayer()))
        {
            player.NewGame();
            EngineSearchResult timed = player.ChooseMove(EngineBoard.Initial, Player.Black, defaultSide.Limits, CancellationToken.None);
            Assert.NotNull(timed.Move.Square);
            Assert.True(EngineBoard.Initial.IsLegal(Player.Black, timed.Move.Square.Value));

            BenchmarkPosition ffo40 = BenchmarkPosition.Load(Program.DataFile("ffo-40-59.txt")).First(p => p.Id == "40");
            player.NewGame();
            EngineSearchResult solved = player.ChooseMove(ffo40.Board, ffo40.Player, SearchLimits.Solve, CancellationToken.None);
            Assert.Equal(ScoreKind.Exact, solved.Kind);
            Assert.Equal(38, solved.Score);
            Assert.Equal("a2", solved.Move.ToString());
        }

        MatchSide mtSide = MatchCommands.ParseSide("engine=egaroucid-cpp,level=6,threads=2,hash-bits=16");
        using var mtPlayer = Assert.IsType<EgaroucidCppMatchPlayer>(mtSide.NewPlayer());
        mtPlayer.NewGame();
        EngineSearchResult mtRes = mtPlayer.ChooseMove(EngineBoard.Initial, Player.Black, mtSide.Limits, CancellationToken.None);
        Assert.NotNull(mtRes.Move.Square);
        Assert.True(EngineBoard.Initial.IsLegal(Player.Black, mtRes.Move.Square.Value));
    }

    [Fact]
    public void ParseSide_RejectsWrongHashAndTheCurrentLibraryName()
    {
        ArgumentException wrongHash = Assert.Throws<ArgumentException>(() =>
            MatchCommands.ParseSide($"engine=stello-lib,depth=1,lib={fixture.AliasPath},sha256={new string('0', 64)}"));
        ArgumentException currentName = Assert.Throws<ArgumentException>(() =>
            MatchCommands.ParseSide($"engine=stello-lib,depth=1,lib={fixture.OriginalPath},sha256={fixture.Sha256}"));

        Assert.Contains("SHA-256", wrongHash.Message, StringComparison.Ordinal);
        Assert.Contains("different file name", currentName.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ParseSide_RejectsAnInvalidNativeLibrary()
    {
        string path = System.IO.Path.Combine(fixture.Folder, "not-a-library.dll");
        File.WriteAllText(path, "not a native library");
        string hash = ReferenceLibraryFixture.Hash(path);

        ArgumentException exception = Assert.Throws<ArgumentException>(() =>
            MatchCommands.ParseSide($"engine=stello-lib,depth=1,lib={path},sha256={hash}"));

        Assert.Contains("Cannot load Stello library", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ParseSide_RechecksTheLibraryHashWhenAWorkerStarts()
    {
        string path = System.IO.Path.Combine(fixture.Folder, "changed-reference.dll");
        File.Copy(fixture.AliasPath, path);
        MatchSide side = MatchCommands.ParseSide($"engine=stello-lib,depth=1,lib={path},sha256={fixture.Sha256}");
        File.AppendAllText(path, "changed");

        ArgumentException exception = Assert.Throws<ArgumentException>(() => side.NewPlayer());

        Assert.Contains("SHA-256", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void BenchSearcher_RejectsLibrarySidesInsteadOfUsingTheCurrentEngine()
    {
        Options options = Options.Parse(["--side", "engine=stello-lib"]);

        ArgumentException exception = Assert.Throws<ArgumentException>(() =>
            BenchSearcher.Create(options, SearchLimits.FixedDepth(2), "depth 2"));

        Assert.Contains("only supported by match", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MidQuality_RejectsLibrarySidesInsteadOfIgnoringTheirSettings()
    {
        Options options = Options.Parse(["--sides", "engine=stello-lib", "--max-positions", "1"]);

        ArgumentException exception = Assert.Throws<ArgumentException>(() => QualityCommands.MidQuality(options));

        Assert.Contains("only supported by match", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Match_AcceptsTheLibraryOnEitherSideWithoutStartingAGame(bool libraryIsA)
    {
        string librarySide = SideText("time-ms=100,hash-bits=10,threads=1,name=reference");
        string currentSide = "time-ms=100,hash-bits=10,threads=1,name=current";
        string name = libraryIsA ? "library-a" : "library-b";
        Options options = Options.Parse([
            "--a", libraryIsA ? librarySide : currentSide,
            "--b", libraryIsA ? currentSide : librarySide,
            "--workers", "12", "--max-starts", "1", "--name", name,
        ]);
        bool runnerCalled = false;

        int status = MatchCommands.Match(options, fixture.Folder, _ =>
        {
            runnerCalled = true;
            return false;
        });

        Assert.True(runnerCalled);
        Assert.Equal(2, status);
        Assert.Empty(File.ReadAllLines(System.IO.Path.Combine(fixture.Folder, $"match_{name}.games.jsonl")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MatchResume_RejectsAChangedReferenceBeforeStartingAGame(bool changePath)
    {
        string suffix = changePath ? "path" : "bytes";
        string original = System.IO.Path.Combine(fixture.Folder, $"resume-reference-{suffix}.dll");
        File.Copy(fixture.AliasPath, original);
        string sideA = "time-ms=100,name=current";
        string sideB = $"engine=stello-lib,lib={original},sha256={fixture.Sha256},time-ms=100,name=reference";
        List<string> starts = MatchCommands.LoadStarts(null).Take(1).ToList();
        MatchRunSettings settings = MatchRunSettings.Create(sideA, sideB, starts);
        string name = $"resume-reference-{suffix}";
        string gamesPath = System.IO.Path.Combine(fixture.Folder, $"match_{name}.games.jsonl");
        using (MatchJournal journal = MatchJournal.Create(gamesPath, settings, starts))
        {
            Player colourB = BookTextFormat.Replay(starts[0]).Player.Opponent();
            journal.Append(new MatchGameRecord(
                MatchJournal.FormatVersion, settings, 0, 0, starts[0], new MatchGameData(colourB, 0, default, default)));
        }

        if (changePath)
        {
            string moved = System.IO.Path.Combine(fixture.Folder, "resume-reference-other.dll");
            File.Copy(original, moved);
            sideB = $"engine=stello-lib,lib={moved},sha256={fixture.Sha256},time-ms=100,name=reference";
        }
        else
        {
            File.AppendAllText(original, "changed");
        }

        Options options = Options.Parse([
            "--a", sideA, "--b", sideB, "--max-starts", "1", "--workers", "1", "--name", name, "--resume",
        ], "resume");
        bool runnerCalled = false;
        int Run() => MatchCommands.Match(options, fixture.Folder, _ =>
        {
            runnerCalled = true;
            return false;
        });

        Exception exception = changePath
            ? Assert.Throws<InvalidDataException>(() => Run())
            : Assert.Throws<ArgumentException>(() => Run());
        Assert.Contains(changePath ? "side A or B settings" : "SHA-256", exception.Message, StringComparison.Ordinal);
        Assert.False(runnerCalled);
        Assert.Single(File.ReadAllLines(gamesPath));
    }

    [Fact]
    public void LibraryPlayer_MatchesTheCurrentEngineAndClearsItsHash()
    {
        MatchSide side = MatchCommands.ParseSide(SideText("depth=6,hash-bits=10"));
        Assert.Contains($"SHA-256 {fixture.Sha256}", MatchCommands.Describe(side), StringComparison.Ordinal);
        using var player = Assert.IsType<StelloLibraryMatchPlayer>(side.NewPlayer());
        var limits = SearchLimits.FixedDepth(6, useOpeningBook: false, hashBits: 10);
        var current = new SearchEngine(10);

        Assert.Throws<InvalidOperationException>(() => player.ChooseMove(EngineBoard.Initial, Player.Black, limits, CancellationToken.None));
        player.NewGame();
        EngineSearchResult first = player.ChooseMove(EngineBoard.Initial, Player.Black, limits, CancellationToken.None);
        EngineSearchResult expected = current.Search(EngineBoard.Initial, Player.Black, limits);
        player.NewGame();
        EngineSearchResult afterReset = player.ChooseMove(EngineBoard.Initial, Player.Black, limits, CancellationToken.None);

        AssertSearchEqual(expected, first);
        AssertSearchEqual(first, afterReset);
    }

    [Fact]
    public void LibraryPlayer_SupportsEightThreads()
    {
        MatchSide side = MatchCommands.ParseSide(SideText("depth=5,hash-bits=10,threads=8"));
        using var player = Assert.IsType<StelloLibraryMatchPlayer>(side.NewPlayer());
        player.NewGame();

        EngineSearchResult result = player.ChooseMove(EngineBoard.Initial, Player.Black, side.Limits, CancellationToken.None);

        Assert.Equal(8, side.Limits.Threads);
        Assert.NotNull(result.Move.Square);
        Assert.True(EngineBoard.Initial.IsLegal(Player.Black, result.Move.Square.Value));
        Assert.True(result.Nodes > 0);
    }

    [Fact]
    public void LibraryPlayer_CancelsAndCanSearchAgain()
    {
        MatchSide side = MatchCommands.ParseSide(SideText("depth=30,hash-bits=10"));
        using var player = Assert.IsType<StelloLibraryMatchPlayer>(side.NewPlayer());
        player.NewGame();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(30));

        Assert.Throws<OperationCanceledException>(() =>
            player.ChooseMove(EngineBoard.Initial, Player.Black, side.Limits, cancellation.Token));

        player.NewGame();
        EngineSearchResult result = player.ChooseMove(
            EngineBoard.Initial, Player.Black, SearchLimits.FixedDepth(3, useOpeningBook: false), CancellationToken.None);
        Assert.NotNull(result.Move.Square);
        Assert.True(EngineBoard.Initial.IsLegal(Player.Black, result.Move.Square.Value));
    }

    [Fact]
    public void LibraryPlayer_ReleasesNativeHandlesWhenCollected()
    {
        string path = System.IO.Path.Combine(fixture.Folder, "collected-reference" + System.IO.Path.GetExtension(fixture.OriginalPath));
        File.Copy(fixture.AliasPath, path);
        WeakReference player = SearchWithoutDisposing(path, fixture.Sha256);

        for (int i = 0; i < 3; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.False(player.IsAlive);
        File.Delete(path);
        Assert.False(File.Exists(path));
    }

    [StelloV30Fact]
    public void TaggedV30_MatchesTheHistoricBaselineWhileTheCurrentEngineRemainsDistinct()
    {
        string path = Environment.GetEnvironmentVariable("STELLO_V30_LIBRARY")!;
        string hash = ReferenceLibraryFixture.Hash(path);
        using (StelloLibrary library = StelloLibrary.Open(path, hash))
        {
            Assert.Equal(30_000u, library.Version);
        }

        MatchSide side = MatchCommands.ParseSide($"engine=stello-lib,lib={path},sha256={hash},depth=10,hash-bits=19");
        using var reference = Assert.IsType<StelloLibraryMatchPlayer>(side.NewPlayer());
        var current = new SearchEngine(19);
        var limits = SearchLimits.FixedDepth(10, useOpeningBook: false, hashBits: 19);
        List<BenchmarkPosition> positions = BenchmarkPosition.Load(Program.DataFile("midgame.txt"));
        string baselinePath = System.IO.Path.Combine(Program.RepositoryFolder(), "Plans", "benchmark-results", "v3.0-ref", "midgame-depth10.json");
        using JsonDocument baseline = JsonDocument.Parse(File.ReadAllText(baselinePath));
        Dictionary<string, JsonElement> expected = baseline.RootElement.GetProperty("Results").EnumerateArray()
            .ToDictionary(item => item.GetProperty("Id").GetString()!, StringComparer.Ordinal);
        int different = 0;

        Assert.Equal(100, positions.Count);
        Assert.Equal(positions.Count, expected.Count);
        foreach (BenchmarkPosition position in positions)
        {
            reference.NewGame();
            EngineSearchResult oldResult = reference.ChooseMove(position.Board, position.Player, limits, CancellationToken.None);
            AssertMatchesBaseline(expected[position.Id], oldResult);

            current.ClearHash();
            EngineSearchResult currentResult = current.Search(position.Board, position.Player, limits);
            if (currentResult.Nodes != oldResult.Nodes || currentResult.Move != oldResult.Move || currentResult.Score != oldResult.Score)
            {
                different++;
            }
        }

        Assert.True(different > 0, "The current engine must not be resolved to the loaded 3.0 library.");
    }

    [StelloV30Fact]
    public void TaggedV30_MatchesTheHistoricFfo40Through44()
    {
        string path = Environment.GetEnvironmentVariable("STELLO_V30_LIBRARY")!;
        string hash = ReferenceLibraryFixture.Hash(path);
        MatchSide side = MatchCommands.ParseSide($"engine=stello-lib,lib={path},sha256={hash},depth=1,hash-bits=19");
        using var reference = Assert.IsType<StelloLibraryMatchPlayer>(side.NewPlayer());
        List<BenchmarkPosition> positions = BenchmarkPosition.Load(Program.DataFile("ffo-40-59.txt")).Take(5).ToList();
        string baselinePath = System.IO.Path.Combine(Program.RepositoryFolder(), "Plans", "benchmark-results", "v3.0-ref", "ffo-40-49.json");
        using JsonDocument baseline = JsonDocument.Parse(File.ReadAllText(baselinePath));
        Dictionary<string, JsonElement> expected = baseline.RootElement.GetProperty("Results").EnumerateArray()
            .ToDictionary(item => item.GetProperty("Id").GetString()!, StringComparer.Ordinal);

        Assert.Equal(new[] { "40", "41", "42", "43", "44" }, positions.Select(position => position.Id));
        foreach (BenchmarkPosition position in positions)
        {
            reference.NewGame();
            EngineSearchResult result = reference.ChooseMove(position.Board, position.Player, SearchLimits.Solve, CancellationToken.None);
            AssertMatchesBaseline(expected[position.Id], result);
        }
    }

    [StelloV30Fact]
    public async Task TaggedV30_CanSearchConcurrentlyWithTheCurrentEngine()
    {
        string path = Environment.GetEnvironmentVariable("STELLO_V30_LIBRARY")!;
        string hash = ReferenceLibraryFixture.Hash(path);
        MatchSide side = MatchCommands.ParseSide($"engine=stello-lib,lib={path},sha256={hash},depth=10,hash-bits=19");
        using var reference = Assert.IsType<StelloLibraryMatchPlayer>(side.NewPlayer());
        var current = new SearchEngine(19);
        var limits = SearchLimits.FixedDepth(10, useOpeningBook: false, hashBits: 19);
        BenchmarkPosition position = BenchmarkPosition.Load(Program.DataFile("midgame.txt"))[0];
        reference.NewGame();

        Task<EngineSearchResult> oldTask = Task.Run(() =>
            reference.ChooseMove(position.Board, position.Player, limits, CancellationToken.None));
        Task<EngineSearchResult> currentTask = Task.Run(() => current.Search(position.Board, position.Player, limits));
        await Task.WhenAll(oldTask, currentTask);

        Assert.Equal(37_483, oldTask.Result.Nodes);
        Assert.Equal("c4", oldTask.Result.Move.ToString());
        Assert.NotNull(currentTask.Result.Move.Square);
        Assert.True(position.Board.IsLegal(position.Player, currentTask.Result.Move.Square.Value));
    }

    [StelloV30Fact]
    public async Task TaggedV30_AndCurrentCanSearchWithEightThreadsConcurrently()
    {
        string path = Environment.GetEnvironmentVariable("STELLO_V30_LIBRARY")!;
        string hash = ReferenceLibraryFixture.Hash(path);
        MatchSide side = MatchCommands.ParseSide($"engine=stello-lib,lib={path},sha256={hash},depth=6,hash-bits=10,threads=8");
        using var reference = Assert.IsType<StelloLibraryMatchPlayer>(side.NewPlayer());
        var current = new SearchEngine(10);
        using var gate = new Barrier(2);
        reference.NewGame();

        Task<EngineSearchResult> oldTask = StartSearch(() =>
            reference.ChooseMove(EngineBoard.Initial, Player.Black, side.Limits, CancellationToken.None));
        Task<EngineSearchResult> currentTask = StartSearch(() =>
            current.Search(EngineBoard.Initial, Player.Black, side.Limits));
        EngineSearchResult[] results = await Task.WhenAll(oldTask, currentTask);

        foreach (EngineSearchResult result in results)
        {
            Assert.NotNull(result.Move.Square);
            Assert.True(EngineBoard.Initial.IsLegal(Player.Black, result.Move.Square.Value));
            Assert.True(result.Nodes > 0);
        }

        Task<EngineSearchResult> StartSearch(Func<EngineSearchResult> search) => Task.Factory.StartNew(() =>
        {
            if (!gate.SignalAndWait(TimeSpan.FromSeconds(15)))
            {
                throw new TimeoutException("Both engine libraries did not start.");
            }

            return search();
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    [StelloV30Fact]
    public void TaggedV30_SupportsEightThreadsAndATimedSearch()
    {
        string path = Environment.GetEnvironmentVariable("STELLO_V30_LIBRARY")!;
        string hash = ReferenceLibraryFixture.Hash(path);
        MatchSide side = MatchCommands.ParseSide($"engine=stello-lib,lib={path},sha256={hash},time-ms=30,hash-bits=10,threads=8");
        using var reference = Assert.IsType<StelloLibraryMatchPlayer>(side.NewPlayer());
        reference.NewGame();

        EngineSearchResult result = reference.ChooseMove(EngineBoard.Initial, Player.Black, side.Limits, CancellationToken.None);

        Assert.NotNull(result.Move.Square);
        Assert.True(EngineBoard.Initial.IsLegal(Player.Black, result.Move.Square.Value));
        Assert.True(result.Nodes > 0);
    }

    [StelloV30Fact]
    public void TaggedV30_CancelsAnEightThreadSearchAndCanSearchAgain()
    {
        string path = Environment.GetEnvironmentVariable("STELLO_V30_LIBRARY")!;
        string hash = ReferenceLibraryFixture.Hash(path);
        MatchSide side = MatchCommands.ParseSide($"engine=stello-lib,lib={path},sha256={hash},depth=30,hash-bits=10,threads=8");
        using var reference = Assert.IsType<StelloLibraryMatchPlayer>(side.NewPlayer());
        reference.NewGame();
        SearchLimits limits = SearchLimits.FixedDepth(3, useOpeningBook: false) with { Threads = 8 };
        reference.ChooseMove(EngineBoard.Initial, Player.Black, limits, CancellationToken.None);
        reference.NewGame();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        Assert.Throws<OperationCanceledException>(() =>
            reference.ChooseMove(EngineBoard.Initial, Player.Black, side.Limits, cancellation.Token));

        reference.NewGame();
        EngineSearchResult result = reference.ChooseMove(EngineBoard.Initial, Player.Black, limits, CancellationToken.None);
        Assert.NotNull(result.Move.Square);
        Assert.True(EngineBoard.Initial.IsLegal(Player.Black, result.Move.Square.Value));
    }

    [StelloV30Fact]
    public async Task TaggedV30_TwelveSingleThreadWorkersCanSearchConcurrently() =>
        await AssertConcurrentWorkers(workers: 12, threads: 1);

    [StelloV30Fact]
    public async Task TaggedV30_TwoEightThreadWorkersCanSearchConcurrently() =>
        await AssertConcurrentWorkers(workers: 2, threads: 8);

    private static async Task AssertConcurrentWorkers(int workers, int threads)
    {
        string path = Environment.GetEnvironmentVariable("STELLO_V30_LIBRARY")!;
        string hash = ReferenceLibraryFixture.Hash(path);
        MatchSide side = MatchCommands.ParseSide($"engine=stello-lib,lib={path},sha256={hash},depth=6,hash-bits=10,threads={threads}");
        using var gate = new Barrier(workers);
        Task<EngineSearchResult>[] tasks = Enumerable.Range(0, workers).Select(_ => Task.Factory.StartNew(() =>
        {
            using var player = Assert.IsType<StelloLibraryMatchPlayer>(side.NewPlayer());
            player.NewGame();
            if (!gate.SignalAndWait(TimeSpan.FromSeconds(15)))
            {
                throw new TimeoutException("The reference-library workers did not all start.");
            }

            return player.ChooseMove(EngineBoard.Initial, Player.Black, side.Limits, CancellationToken.None);
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();

        EngineSearchResult[] results = await Task.WhenAll(tasks);
        foreach (EngineSearchResult result in results)
        {
            Assert.NotNull(result.Move.Square);
            Assert.True(EngineBoard.Initial.IsLegal(Player.Black, result.Move.Square.Value));
            Assert.True(result.Nodes > 0);
            if (threads == 1)
            {
                AssertSearchEqual(results[0], result);
            }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference SearchWithoutDisposing(string path, string hash)
    {
        var player = new StelloLibraryMatchPlayer(path, hash, hashBits: 10);
        player.NewGame();
        player.ChooseMove(EngineBoard.Initial, Player.Black, SearchLimits.FixedDepth(3, useOpeningBook: false), CancellationToken.None);
        return new WeakReference(player);
    }

    private string SideText(string settings) =>
        $"engine=stello-lib,lib={fixture.AliasPath},sha256={fixture.Sha256},{settings}";

    private static void AssertSearchEqual(EngineSearchResult expected, EngineSearchResult actual)
    {
        Assert.Equal(expected.Move, actual.Move);
        Assert.Equal(expected.Score, actual.Score);
        Assert.Equal(expected.Kind, actual.Kind);
        Assert.Equal(expected.Depth, actual.Depth);
        Assert.Equal(expected.Nodes, actual.Nodes);
        Assert.Equal(expected.Evaluations, actual.Evaluations);
    }

    private static void AssertMatchesBaseline(JsonElement expected, EngineSearchResult actual)
    {
        Assert.Equal(expected.GetProperty("Move").GetString(), actual.Move.ToString());
        Assert.Equal(expected.GetProperty("Score").GetInt32(), actual.Score);
        Assert.Equal(expected.GetProperty("Kind").GetString(), actual.Kind.ToString());
        Assert.Equal(expected.GetProperty("Depth").GetInt32(), actual.Depth);
        Assert.Equal(expected.GetProperty("Nodes").GetInt64(), actual.Nodes);
    }
}

public sealed class ReferenceLibraryFixture : IDisposable
{
    public ReferenceLibraryFixture()
    {
        string nativeFile = OperatingSystem.IsWindows()
            ? "stello_engine.dll"
            : OperatingSystem.IsMacOS() ? "libstello_engine.dylib" : "libstello_engine.so";
        OriginalPath = System.IO.Path.Combine(AppContext.BaseDirectory, nativeFile);
        Folder = Directory.CreateTempSubdirectory("Stello.ReferenceLibrary.").FullName;
        string withSpaces = Directory.CreateDirectory(System.IO.Path.Combine(Folder, "with spaces")).FullName;
        AliasPath = System.IO.Path.Combine(withSpaces, "stello_reference" + System.IO.Path.GetExtension(nativeFile));
        File.Copy(OriginalPath, AliasPath);
        Sha256 = Hash(AliasPath);
    }

    public string Folder { get; }

    public string OriginalPath { get; }

    public string AliasPath { get; }

    public string Sha256 { get; }

    public static string Hash(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    public void Dispose() => Directory.Delete(Folder, recursive: true);
}

public sealed class StelloV30FactAttribute : FactAttribute
{
    public StelloV30FactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("STELLO_V30_LIBRARY")))
        {
            Skip = "Set STELLO_V30_LIBRARY to a separately built and renamed Stello 3.0 library.";
        }
    }
}

public sealed class Phase1CliRegressionTests
{
    [Fact]
    public void MidQuality_LimitsForSide_PreservesThreadsAndHashBits()
    {
        MatchSide side = Stello.Benchmark.MatchCommands.ParseSide("engine=stello,time-ms=100,threads=4,hash-bits=16", allowLibrary: false);
        SearchLimits effective = Stello.Benchmark.QualityCommands.LimitsForSide(250, side);

        Assert.Equal(4, effective.Threads);
        Assert.Equal(16, effective.HashBits);
        Assert.Equal(TimeSpan.FromMilliseconds(250), effective.Time);
    }

    [Fact]
    public void MatchCommands_SideOptionErrorNamesCorrectEngine()
    {
        var evalEx = Assert.Throws<ArgumentException>(() =>
            Stello.Benchmark.MatchCommands.ParseSide("engine=stello-v2,depth=4,eval=foo.bin"));
        Assert.Contains("engine=stello", evalEx.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("engine=egaroucid", evalEx.Message, StringComparison.Ordinal);

        var seedEx = Assert.Throws<ArgumentException>(() =>
            Stello.Benchmark.MatchCommands.ParseSide("engine=egaroucid-cpp,level=4,seed=1"));
        Assert.Contains("engine=egaroucid", seedEx.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("engine=stello", seedEx.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MpcCommand_RejectsTo56SoFixedDepthNeverHitsZero()
    {
        var ex = Assert.Throws<ArgumentException>(() => Trainer::Stello.Trainer.MpcCommand.Run(["--to", "56"]));
        Assert.Contains("55", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ReportCommand_Excludes64DiscPositionsFromBuckets()
    {
        var fullBoard = new Trainer::Stello.Trainer.Sample(0xFFFF_FFFF_0000_0000UL, 0x0000_0000_FFFF_FFFFUL, 4);
        var twoEmpty = new Trainer::Stello.Trainer.Sample(0xFFFF_FFFF_0000_0000UL, 0x0000_0000_FFFF_FFFCUL, -2);

        Trainer::Stello.Trainer.Sample[] filtered = Trainer::Stello.Trainer.ReportCommand.FilterNonTerminal([fullBoard, twoEmpty]);
        Assert.Single(filtered);
        Assert.Equal(62, filtered[0].Discs);

        List<Trainer::Stello.Trainer.ReportGroup> groups = Trainer::Stello.Trainer.ReportCommand.BuildGroups(
            [0, 1],
            [fullBoard, twoEmpty],
            [0.0, -64.0],
            32.0,
            [0.0, -2.0],
            null);

        Trainer::Stello.Trainer.ReportGroup group = Assert.Single(groups);
        Assert.Equal("1-5", group.Empties);
        Assert.Equal(1, group.Positions);
    }

    [Fact]
    public void TrainingData_CanonicalBoardHashIsInvariantAcrossAllEightD4Symmetries()
    {
        ulong own = 0x0008_1C22_0400_8001UL;
        ulong opp = 0x0104_0210_1808_0040UL;
        Assert.Equal(0UL, own & opp);

        static ulong TransformRef(ulong b, int sym)
        {
            ulong res = 0;
            for (int sq = 0; sq < 64; sq++)
            {
                if ((b & (1UL << sq)) == 0) continue;
                int r = sq >> 3, c = sq & 7;
                if ((sym & 1) != 0) c = 7 - c;
                if ((sym & 2) != 0) r = 7 - r;
                if ((sym & 4) != 0) (r, c) = (c, r);
                res |= 1UL << ((r << 3) | c);
            }
            return res;
        }

        ulong expectedHash = Trainer::Stello.Trainer.TrainingData.CanonicalBoardHash(own, opp);
        var distinct = new HashSet<(ulong, ulong)>();
        for (int sym = 0; sym < 8; sym++)
        {
            ulong sOwn = TransformRef(own, sym);
            ulong sOpp = TransformRef(opp, sym);
            distinct.Add((sOwn, sOpp));
            Assert.Equal(expectedHash, Trainer::Stello.Trainer.TrainingData.CanonicalBoardHash(sOwn, sOpp));
        }
        Assert.Equal(8, distinct.Count);
    }

    [Fact]
    public void TrainingData_SplitOfV6CoversAllFourDisjointSplitsWithExpectedShares()
    {
        var counts = new int[4];
        for (ulong i = 0; i < 10_000; i++)
        {
            var split = Trainer::Stello.Trainer.TrainingData.SplitOfV6(Trainer::Stello.Trainer.TrainingData.Hash(i, 42));
            counts[(int)split]++;
        }
        Assert.InRange(counts[(int)Trainer::Stello.Trainer.Split.Validation], 140, 260);
        Assert.InRange(counts[(int)Trainer::Stello.Trainer.Split.Test], 140, 260);
        Assert.InRange(counts[(int)Trainer::Stello.Trainer.Split.Mpc], 140, 260);
        Assert.InRange(counts[(int)Trainer::Stello.Trainer.Split.Train], 9200, 9600);
        Assert.Equal(10_000, counts.Sum());
    }

    [Fact]
    public void LabeledData_BinaryRoundTripAndEvaluatePositionHandlesPassesAndForcedMoves()
    {
        string tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"stello-lab-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var s1 = new Trainer::Stello.Trainer.LabeledSample(
                0x0000_0008_1000_0000UL,
                0x0000_0010_0800_0000UL,
                -125,
                Trainer::Stello.Trainer.LabeledKind.DeepHeuristic,
                14,
                Trainer::Stello.Trainer.LabeledSource.SelfPlayRoot,
                1,
                75);
            var s2 = new Trainer::Stello.Trainer.LabeledSample(
                0xFFFF_FFFF_FFFF_FFFEUL,
                0x0000_0000_0000_0000UL,
                6400,
                Trainer::Stello.Trainer.LabeledKind.ExactEndgame,
                1,
                Trainer::Stello.Trainer.LabeledSource.ForcedPass,
                1,
                0);

            string labPath = System.IO.Path.Combine(tempDir, "sample.lab");
            Trainer::Stello.Trainer.LabeledData.WriteSamples(labPath, [s1, s2]);
            Trainer::Stello.Trainer.LabeledSample[] readLab = Trainer::Stello.Trainer.LabeledData.ReadSamples(labPath);
            Assert.Equal(2, readLab.Length);
            Assert.Equal(s1, readLab[0]);
            Assert.Equal(s2, readLab[1]);

            var grp = new Trainer::Stello.Trainer.SiblingGroup(5, 1, [s1, s2]);
            string sibPath = System.IO.Path.Combine(tempDir, "group.sib");
            Trainer::Stello.Trainer.SiblingGroup.WriteAll(sibPath, [grp]);
            List<Trainer::Stello.Trainer.SiblingGroup> readSib = Trainer::Stello.Trainer.SiblingGroup.ReadAll(sibPath);
            Trainer::Stello.Trainer.SiblingGroup got = Assert.Single(readSib);
            Assert.Equal((byte)5, got.ChildDiscs);
            Assert.Equal((ushort)1, got.Flags);
            Assert.Equal(2, got.Children.Length);
            Assert.Equal(s1, got.Children[0]);

            // Construct a position where Own has NO legal moves (forced pass to Opponent with 1 empty square left).
            ulong opp = 0xFFFF_FFFF_FFFF_FFFCUL; // sq 2..63 Opp, sq 0 & 1 not in opp
            ulong own = 1UL << 1;                // sq 1 is Own, sq 0 is Empty -> Opp plays sq0 -> -64 for Own
            Assert.Equal(0UL, own & opp);
            Assert.Equal(0UL, Stello.Engine.Bitboards.LegalMoves(own, opp));
            Assert.NotEqual(0UL, Stello.Engine.Bitboards.LegalMoves(opp, own));

            var engine = new Stello.Engine.SearchEngine(14, Stello.Engine.Search.SearchOptions.Default);
            (short scoreCenti, Trainer::Stello.Trainer.LabeledKind kind, _, ushort unc, bool forcedPass) =
                Trainer::Stello.Trainer.LabeledData.EvaluatePosition(engine, own, opp, 10, 10, 10);
            Assert.True(forcedPass);
            Assert.Equal(Trainer::Stello.Trainer.LabeledKind.ExactEndgame, kind);
            Assert.Equal((ushort)0, unc);
            Assert.Equal((short)-6400, scoreCenti);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void PairwiseLoss_AnalyticalGradientMatchesFiniteDifferences()
    {
        var set = Stello.Engine.Evaluation.PatternSet.ByName("classic11");
        var folded = new Trainer::Stello.Trainer.FoldedIndex(set);
        int weightCount = folded.Count + Stello.Engine.Evaluation.EvalWeights.MobilityWeightsPerStage;
        var weights = new double[weightCount];
        var rng = new Random(12345);
        for (int i = 0; i < weights.Length; i++)
        {
            weights[i] = (rng.NextDouble() - 0.5) * 0.2;
        }

        var bRoot = Stello.Engine.Board.Initial;
        var c1 = bRoot.Play(Stello.Engine.Player.Black, Stello.Engine.Square.Parse("d3"));
        var c2 = bRoot.Play(Stello.Engine.Player.Black, Stello.Engine.Square.Parse("c4"));
        ulong own1 = c1.Discs(Stello.Engine.Player.White), opp1 = c1.Discs(Stello.Engine.Player.Black);
        ulong own2 = c2.Discs(Stello.Engine.Player.White), opp2 = c2.Discs(Stello.Engine.Player.Black);

        var scalars = new (ulong, ulong, double, double)[]
        {
            (own1, opp1, 2.5, 1.0),
            (own2, opp2, -1.5, 3.0),
        };
        var pairs = new (ulong, ulong, double, ulong, ulong, double, double)[]
        {
            (own1, opp1, 2.5, own2, opp2, -1.5, 0.5),
        };

        const double prior = 0.25;
        (_, double[] analyticGrad) = Trainer::Stello.Trainer.TrainCommand.ComputeBatchLossAndGradForTest(
            folded, scalars, pairs, weights, prior, mobility: true);

        const double eps = 1e-6;
        int checkedNonZero = 0;
        for (int j = 0; j < weightCount; j++)
        {
            if (Math.Abs(analyticGrad[j]) < 1e-8)
            {
                continue;
            }

            double orig = weights[j];
            weights[j] = orig + eps;
            (double lossPlus, _) = Trainer::Stello.Trainer.TrainCommand.ComputeBatchLossAndGradForTest(
                folded, scalars, pairs, weights, prior, mobility: true);
            weights[j] = orig - eps;
            (double lossMinus, _) = Trainer::Stello.Trainer.TrainCommand.ComputeBatchLossAndGradForTest(
                folded, scalars, pairs, weights, prior, mobility: true);
            weights[j] = orig;

            double fd = (lossPlus - lossMinus) / (2.0 * eps);
            Assert.InRange(Math.Abs(analyticGrad[j] - fd), 0.0, 1e-5);
            checkedNonZero++;
        }

        Assert.True(checkedNonZero > 5, $"Expected > 5 active gradients, saw {checkedNonZero}.");
    }

    [Fact]
    public void CoordRound_ZeroPreservesMinAppearAndNeverRegressesValidation()
    {
        var featureBase = new[] { 0, 2 };
        var train = new Trainer::Stello.Trainer.TrainCommand.Encoded(3, featureBase, [1.0f, 1.0f, 0.0f]);
        train.Row(0)[0] = 0; train.Row(0)[1] = 0;
        train.Row(1)[0] = 0; train.Row(1)[1] = 1;
        train.Row(2)[0] = 1; train.Row(2)[1] = 0;

        var val = new Trainer::Stello.Trainer.TrainCommand.Encoded(2, featureBase, [1.0f, 1.0f]);
        val.Row(0)[0] = 0; val.Row(0)[1] = 0;
        val.Row(1)[0] = 0; val.Row(1)[1] = 1;

        // Feature 3 is unvisited / pruned zero (0.0); features 0,1,2 sit between 1/16 grid ticks so rounding choices interact.
        double[] weights = [0.53, 0.02, 0.49, 0.0];
        const int units = 16;

        (double[] rounded, double valBefore, double valAfter, _, _) =
            Trainer::Stello.Trainer.CoordRoundOptimizer.Optimize(4, weights, units, train, val);

        Assert.Equal(0.0, rounded[3]);
        Assert.True(valAfter <= valBefore + 1e-12);
        foreach (double w in rounded)
        {
            double scaled = w * units;
            Assert.InRange(Math.Abs(scaled - Math.Round(scaled)), 0.0, 1e-9);
        }
    }

    [Fact]
    public void TrackA2_SameParityStageFallbackAndShrinkagePriorPreserveParityAndUnsupportedZeroes()
    {
        // Stage 5 (odd) missing -> must pick nearest odd stage (stage 7, dist 2) over opposite-parity stage 6 (dist 1).
        bool[] done = [false, false, false, false, false, false, true, true];
        Assert.Equal(7, Trainer::Stello.Trainer.TrainCommand.PickNearestTrainedStage(5, done));

        // Same-parity prior pools strictly s +- 2 (stages 3 and 7 for stage 5), ignoring strong opposite-parity stage 4 & 6.
        double[]?[] trained =
        [
            null, null, null,
            [2.0, 4.0, 0.0],   // stage 3 (odd)
            [-99.0, -99.0, 88.0], // stage 4 (even - must be ignored for stage 5!)
            [0.0, 0.0, 0.0],   // stage 5 (odd, target)
            [-99.0, -99.0, 88.0], // stage 6 (even - must be ignored!)
            [2.0, 6.0, 0.0],   // stage 7 (odd)
        ];
        int[]?[] counts =
        [
            null, null, null,
            [100, 20, 0],
            [1000, 1000, 1000],
            [2, 0, 0],
            [1000, 1000, 1000],
            [100, 60, 0],
        ];

        (double[] mu, int[] support) = Trainer::Stello.Trainer.TrainCommand.ComputeSameParityPrior(5, trained, counts, nbrTau: 20.0, tau0: 0.0);
        Assert.InRange(mu[0], 1.99, 2.01);
        Assert.Equal(200, support[0]);
        Assert.True(mu[1] > 4.0 && mu[1] < 6.0);
        Assert.Equal(80, support[1]);
        Assert.Equal(0.0, mu[2]);
        Assert.Equal(0, support[2]);

        // Seen-only mode (minSupport = -1) shrinks n>0 entry 0 and keeps unseen entry 1 at 0.0.
        double[] shrunkSeenOnly = Trainer::Stello.Trainer.TrainCommand.ApplyPostParityShrinkage(
            [1.0, 0.0, 0.0], counts[5]!, mu, support, kappa: 10.0, minSupport: -1);
        Assert.True(shrunkSeenOnly[0] > 1.0 && shrunkSeenOnly[0] < 2.0);
        Assert.Equal(0.0, shrunkSeenOnly[1]);
        Assert.Equal(0.0, shrunkSeenOnly[2]);

        // Backfilled mode (minSupport = 50) fills unseen entry 1 with mu[1] while keeping unsupported entry 2 at 0.0.
        double[] shrunkFilled = Trainer::Stello.Trainer.TrainCommand.ApplyPostParityShrinkage(
            [1.0, 0.0, 0.0], counts[5]!, mu, support, kappa: 10.0, minSupport: 50);
        Assert.InRange(shrunkFilled[1], mu[1] - 1e-9, mu[1] + 1e-9);
        Assert.Equal(0.0, shrunkFilled[2]);

        // Rare-gated mode: entry 0 has appear=2 < minAppear=10, nbrSupport=200.
        // strict (parityRareGate=999999999) zeros unbacked/below-gate rare entries; rg100 preserves support=200 >= 100 and zeros support=50 < 100.
        double[] gatedStrict = Trainer::Stello.Trainer.TrainCommand.ApplyPostParityShrinkage(
            [1.0, 0.0, 0.0], counts[5]!, mu, support, kappa: 10.0, minSupport: -1, minAppear: 10, parityRareGate: 999_999_999);
        Assert.Equal(0.0, gatedStrict[0]);

        double[] gated100 = Trainer::Stello.Trainer.TrainCommand.ApplyPostParityShrinkage(
            [1.0, 0.0, 0.0], counts[5]!, mu, support, kappa: 10.0, minSupport: -1, minAppear: 10, parityRareGate: 100);
        Assert.True(gated100[0] > 1.0 && gated100[0] < 2.0);

        double[] gated300 = Trainer::Stello.Trainer.TrainCommand.ApplyPostParityShrinkage(
            [1.0, 0.0, 0.0], counts[5]!, mu, support, kappa: 10.0, minSupport: -1, minAppear: 10, parityRareGate: 300);
        Assert.Equal(0.0, gated300[0]);

        // Multi-hop prior pulls in s-4 (stage 1) with 0.25x weight when available.
        trained[1] = [10.0, 10.0, 10.0];
        counts[1] = [100, 100, 100];
        (double[] muMh, int[] supMh) = Trainer::Stello.Trainer.TrainCommand.ComputeSameParityPrior(5, trained, counts, nbrTau: 20.0, tau0: 0.0, multihop: true);
        Assert.True(muMh[0] > mu[0], "Multi-hop prior should include stage s-4 contribution.");
        Assert.Equal(300, supMh[0]);
        Assert.InRange(muMh[2], 9.99, 10.01);
        Assert.Equal(100, supMh[2]);
    }

    [Fact]
    public void PatternSet_Stello17HasExact64FeaturesAndNativeParity()
    {
        PatternSet s17 = PatternSet.ByName("stello17");
        Assert.Same(PatternSet.Stello17, s17);
        Assert.Equal(16, s17.Shapes.Count);
        Assert.Equal(64, s17.FeatureCount);
        var folded = new Trainer::Stello.Trainer.FoldedIndex(s17);
        Assert.Equal(348_462, folded.Count);

        // Round-trip a Format v4 stello17 EvalWeights through C# writer and native C++ engine.
        byte[] stageOf = EvalWeights.EvenStages(2);
        short[][] raw =
        [
            new short[s17.RawSize],
            new short[s17.RawSize],
        ];
        short[][] mob =
        [
            new short[EvalWeights.MobilityWeightsPerStage],
            new short[EvalWeights.MobilityWeightsPerStage],
        ];
        short[][] mob2d =
        [
            new short[EvalWeights.Mobility2DResidualsPerStage],
            new short[EvalWeights.Mobility2DResidualsPerStage],
        ];
        for (int i = 0; i < s17.RawSize; i++)
        {
            raw[0][i] = (short)((i * 17) % 13 - 6);
            raw[1][i] = (short)((i * 31) % 15 - 7);
        }

        mob[0][4] = 12;
        mob[0][EvalWeights.MobilitySlotsPerSide + 4] = -5;
        mob2d[0][0] = 3;

        var eval = new EvalWeights(s17, stageOf, unitsPerDisc: 16, raw, mob, mob2d);
        using var ms = new MemoryStream();
        eval.Write(ms);
        byte[] bytes = ms.ToArray();

        EvalWeights reloaded = EvalWeights.Read(new MemoryStream(bytes));
        Assert.Equal("stello17", reloaded.Set.Name);
        Assert.True(reloaded.HasMobility);
        Assert.True(reloaded.HasMobility2D);

        var engine = new SearchEngine(12, new SearchOptions { Pattern = reloaded });
        EngineSearchResult res = engine.Search(EngineBoard.Initial, Player.Black, SearchLimits.FixedDepth(2, useOpeningBook: false, hashBits: 12));
        Assert.NotNull(res.Move.Square);
        Assert.True(EngineBoard.Initial.IsLegal(Player.Black, res.Move.Square.Value));
    }

    [Fact]
    public void TrackA2_CoarseMobilityBinsCoverZeroToFortySevenMonotonically()
    {
        int prev = -1;
        var seen = new HashSet<int>();
        for (int m = 0; m <= 47; m++)
        {
            int bin = Trainer::Stello.Trainer.A2AuditCommand.CoarseMobBin(m);
            Assert.InRange(bin, 0, Trainer::Stello.Trainer.A2AuditCommand.MobBins - 1);
            Assert.True(bin >= prev, $"Bin regressed at m={m}");
            prev = bin;
            seen.Add(bin);
        }

        Assert.Equal(Trainer::Stello.Trainer.A2AuditCommand.MobBins, seen.Count);
    }

    [Fact]
    public void LabeledData_ShardsAndVerifySplitDisjointnessWorkAcrossLabAndSibShards()
    {
        string tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"stello-shard-test-{Guid.NewGuid():N}");
        string stage0Dir = System.IO.Path.Combine(tempDir, "stage0");
        string corpusDir = System.IO.Path.Combine(tempDir, "corpus");
        Directory.CreateDirectory(stage0Dir);
        Directory.CreateDirectory(corpusDir);
        try
        {
            Assert.EndsWith("self-train-d20.lab", Trainer::Stello.Trainer.LabeledData.LabShardPath(corpusDir, "self", Trainer::Stello.Trainer.Split.Train, 20, 0));
            Assert.EndsWith("self-train-d20-s02.lab", Trainer::Stello.Trainer.LabeledData.LabShardPath(corpusDir, "self", Trainer::Stello.Trainer.Split.Train, 20, 2));
            Assert.EndsWith("sib-train-d21.sib", Trainer::Stello.Trainer.LabeledData.SibShardPath(corpusDir, "sib", Trainer::Stello.Trainer.Split.Train, 21, 0));
            Assert.EndsWith("sib-train-d21-s03.sib", Trainer::Stello.Trainer.LabeledData.SibShardPath(corpusDir, "sib", Trainer::Stello.Trainer.Split.Train, 21, 3));

            var makeSample = (ulong own, ulong opp, short sc) => new Trainer::Stello.Trainer.LabeledSample(
                own, opp, sc, Trainer::Stello.Trainer.LabeledKind.DeepHeuristic, 14, Trainer::Stello.Trainer.LabeledSource.SelfPlayRoot, 0, 75);

            var legacy = new[]
            {
                makeSample(1UL << 0, 1UL << 1, 100),
                makeSample(1UL << 2, 1UL << 3, 200),
                makeSample(1UL << 4, 1UL << 5, 300),
                makeSample(1UL << 6, 1UL << 7, 400),
            };
            var s1 = new[]
            {
                makeSample(1UL << 8, 1UL << 9, 500),
                makeSample(1UL << 10, 1UL << 11, 600),
                makeSample(1UL << 12, 1UL << 13, 700),
                makeSample(1UL << 14, 1UL << 15, 800),
            };
            var s2 = new[]
            {
                makeSample(1UL << 16, 1UL << 17, 900),
                makeSample(1UL << 18, 1UL << 19, 1000),
            };

            string p0 = Trainer::Stello.Trainer.LabeledData.LabShardPath(corpusDir, "self", Trainer::Stello.Trainer.Split.Train, 20, 0);
            string p1 = Trainer::Stello.Trainer.LabeledData.LabShardPath(corpusDir, "self", Trainer::Stello.Trainer.Split.Train, 20, 1);
            string p2 = Trainer::Stello.Trainer.LabeledData.LabShardPath(corpusDir, "self", Trainer::Stello.Trainer.Split.Train, 20, 2);
            Trainer::Stello.Trainer.LabeledData.WriteSamples(p0, legacy);
            Trainer::Stello.Trainer.LabeledData.WriteSamples(p1, s1);
            Trainer::Stello.Trainer.LabeledData.WriteSamples(p2, s2);
            File.WriteAllBytes(p2 + ".tmp", [1, 2, 3]);

            List<string> foundLab = Trainer::Stello.Trainer.LabeledData.FindLabPaths(corpusDir, "self", Trainer::Stello.Trainer.Split.Train, 20);
            Assert.Equal([p0, p1, p2], foundLab);

            Trainer::Stello.Trainer.LabeledSample[] all = Trainer::Stello.Trainer.LabeledData.ReadAllShards(corpusDir, "self", Trainer::Stello.Trainer.Split.Train, 20);
            Assert.Equal(10, all.Length);
            Assert.Equal(s2[1], all[^1]);

            Trainer::Stello.Trainer.LabeledSample[] capped = Trainer::Stello.Trainer.LabeledData.ReadAllShards(corpusDir, "self", Trainer::Stello.Trainer.Split.Train, 20, max: 5);
            Assert.Equal(5, capped.Length);

            var g1 = new Trainer::Stello.Trainer.SiblingGroup(21, 0, [s1[0], s1[1]]);
            var g2 = new Trainer::Stello.Trainer.SiblingGroup(21, 0, [s2[0], s2[1]]);
            string sp1 = Trainer::Stello.Trainer.LabeledData.SibShardPath(corpusDir, "sib", Trainer::Stello.Trainer.Split.Train, 21, 1);
            string sp2 = Trainer::Stello.Trainer.LabeledData.SibShardPath(corpusDir, "sib", Trainer::Stello.Trainer.Split.Train, 21, 2);
            Trainer::Stello.Trainer.SiblingGroup.WriteAll(sp1, [g1]);
            Trainer::Stello.Trainer.SiblingGroup.WriteAll(sp2, [g2]);
            Assert.Equal(2, Trainer::Stello.Trainer.LabeledData.ReadAllSibShards(corpusDir, "sib", Trainer::Stello.Trainer.Split.Train, 21).Count);
            Assert.Single(Trainer::Stello.Trainer.LabeledData.ReadAllSibShards(corpusDir, "sib", Trainer::Stello.Trainer.Split.Train, 21, maxGroups: 1));

            // Disjoint Stage 0 test and mpc positions at d=20 and d=21.
            string test20 = System.IO.Path.Combine(stage0Dir, Trainer::Stello.Trainer.TrainingData.FileName(Trainer::Stello.Trainer.Split.Test, 20));
            string test21 = System.IO.Path.Combine(stage0Dir, Trainer::Stello.Trainer.TrainingData.FileName(Trainer::Stello.Trainer.Split.Test, 21));
            string mpc20 = System.IO.Path.Combine(stage0Dir, Trainer::Stello.Trainer.TrainingData.FileName(Trainer::Stello.Trainer.Split.Mpc, 20));
            var buf = new byte[Trainer::Stello.Trainer.Sample.Bytes];
            new Trainer::Stello.Trainer.Sample(1UL << 30, 1UL << 31, 0).Write(buf);
            File.WriteAllBytes(test20, buf);
            new Trainer::Stello.Trainer.Sample(1UL << 32, 1UL << 33, 0).Write(buf);
            File.WriteAllBytes(test21, buf);
            new Trainer::Stello.Trainer.Sample(1UL << 34, 1UL << 35, 0).Write(buf);
            File.WriteAllBytes(mpc20, buf);

            Trainer::Stello.Trainer.GenerateA1Command.VerifySplitDisjointness(stage0Dir, corpusDir);

            // Inject a D4-rotated Split.Mpc collision into lab shard 2 at d=20 and verify VerifySplitDisjointness catches it.
            ulong mpcRotOwn = Trainer::Stello.Trainer.TrainingData.Transpose(1UL << 34);
            ulong mpcRotOpp = Trainer::Stello.Trainer.TrainingData.Transpose(1UL << 35);
            Trainer::Stello.Trainer.LabeledData.WriteSamples(p2, [makeSample(mpcRotOwn, mpcRotOpp, 0)]);
            Assert.Throws<InvalidOperationException>(() =>
                Trainer::Stello.Trainer.GenerateA1Command.VerifySplitDisjointness(stage0Dir, corpusDir));
            Trainer::Stello.Trainer.LabeledData.WriteSamples(p2, s2);

            // Inject a D4-rotated Split.Test collision into sibling shard 2 at d=21 and verify VerifySplitDisjointness catches it.
            ulong rotOwn = Trainer::Stello.Trainer.TrainingData.Transpose(1UL << 32);
            ulong rotOpp = Trainer::Stello.Trainer.TrainingData.Transpose(1UL << 33);
            Trainer::Stello.Trainer.SiblingGroup.WriteAll(sp2, [new Trainer::Stello.Trainer.SiblingGroup(21, 0, [makeSample(rotOwn, rotOpp, 0)])]);
            Assert.Throws<InvalidOperationException>(() =>
                Trainer::Stello.Trainer.GenerateA1Command.VerifySplitDisjointness(stage0Dir, corpusDir));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
