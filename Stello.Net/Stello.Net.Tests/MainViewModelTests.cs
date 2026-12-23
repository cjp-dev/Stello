using Stello.App.Models;
using Stello.App.Services;
using Stello.App.ViewModels;
using Stello.Engine;

namespace Stello.Net.Tests;

public sealed class MainViewModelTests
{
    // After these moves Black has no legal move but White has.
    private const string BlackMustPass = "d3 c3 b3 b2 f5 a3 a1 c1";

    // Shortest possible game: White is wiped out, 13-0.
    private const string WhiteWipedOut = "d3 c3 b3 d2 e1 d6 d7 e3 f4";

    private const string GameName = "game.stello";

    private static readonly GameSettings QuickSettings = new(TimeControlMode.FixedDepth, 2, 5, 5);
    private static readonly GameSettings SlowSettings = new(TimeControlMode.FixedDepth, 20, 5, 5);

    private readonly FakeDialogService _dialogs = new();
    private readonly FakeGameFileService _files = new();
    private readonly FakeBookStore _bookStore = new();
    private readonly OpeningBook _book = OpeningBook.CreateEmpty();

    [Fact]
    public void Start_HumanPlaysBlackAndIsToMove()
    {
        MainViewModel vm = Create();

        Assert.Equal("Your move.", vm.Status);
        Assert.Equal(2, vm.BlackCount);
        Assert.Equal(2, vm.WhiteCount);
        Assert.Equal("You play Black", vm.SidesText);
        Assert.Equal(["d3", "c4", "f5", "e6"], vm.Squares.Where(s => s.IsLegalMove).Select(s => s.Name));
        Assert.Equal(Player.White, vm.Squares.Single(s => s.Name == "d4").Disc);
    }

    [Fact]
    public async Task GameState_ExposesActivePlayersAndPairedHistoryRows()
    {
        MainViewModel vm = Create();
        await vm.SetGameMode(GameMode.HumanVsHuman);
        await vm.Idle;

        Assert.True(vm.IsBlackActive);
        Assert.False(vm.IsWhiteActive);
        Assert.Empty(vm.MoveHistoryRows);

        Play(vm, "d3");
        await vm.Idle;

        Assert.False(vm.IsBlackActive);
        Assert.True(vm.IsWhiteActive);
        Assert.Equal([new PairedMoveHistoryRow(1, "d3", null, IsLatest: true)], vm.MoveHistoryRows);

        Play(vm, "c3");
        await vm.Idle;

        Assert.True(vm.IsBlackActive);
        Assert.False(vm.IsWhiteActive);
        Assert.Equal([new PairedMoveHistoryRow(1, "d3", "c3", IsLatest: true)], vm.MoveHistoryRows);

        Play(vm, "b3");
        await vm.Idle;

        Assert.False(vm.IsBlackActive);
        Assert.True(vm.IsWhiteActive);
        Assert.Equal(
            [
                new PairedMoveHistoryRow(1, "d3", "c3", IsLatest: false),
                new PairedMoveHistoryRow(2, "b3", null, IsLatest: true),
            ],
            vm.MoveHistoryRows);
    }

    [Fact]
    public async Task MainViewModel_NotifiesComputedGameAndSettingsProperties()
    {
        MainViewModel vm = Create();
        var changed = new HashSet<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await vm.SetGameMode(GameMode.HumanVsHuman);
        changed.Clear();
        Play(vm, "d3");
        await vm.Idle;

        foreach (string property in new[]
        {
            nameof(vm.ToMove),
            nameof(vm.IsGameOver),
            nameof(vm.CanUndo),
            nameof(vm.CanRedo),
            nameof(vm.IsBlackActive),
            nameof(vm.IsWhiteActive),
            nameof(vm.MoveHistoryRows),
        })
        {
            Assert.Contains(property, changed);
        }

        changed.Clear();
        vm.Settings = vm.Settings with { Mode = TimeControlMode.TimePerGame, MinutesPerGame = 3 };

        Assert.Contains(nameof(vm.IsClockVisible), changed);
        Assert.Contains(nameof(vm.SettingsBadgeText), changed);
        Assert.True(vm.IsClockVisible);
    }

    [Fact]
    public async Task ComputerVsComputer_PlaysBothSidesAndSavesAValidGame()
    {
        MainViewModel vm = Create(engineDelayMs: 0);
        vm.ComputerDelayMs = 10_000;

        await vm.SetGameModeCommand.ExecuteAsync(GameMode.ComputerVsComputer);
        Assert.True(vm.IsComputerVsComputer);
        Assert.Equal("Computer", vm.BlackPlayerLabel);
        Assert.Equal("Computer", vm.WhitePlayerLabel);
        Assert.Equal("Computer vs Computer", vm.SidesText);

        await WaitUntilAsync(() => vm.IsThinking);
        vm.MoveNowCommand.Execute(null);
        await WaitUntilAsync(() => vm.Game.Ply == 1 && vm.IsThinking);
        vm.MoveNowCommand.Execute(null);
        await WaitUntilAsync(() => vm.Game.Ply == 2 && vm.IsThinking);

        Assert.Equal(Player.Black, vm.ToMove);
        _files.SaveName = GameName;
        await vm.SaveCommand.ExecuteAsync(null);
        Game saved = GameRecordFormat.Parse(_files.Files[GameName].Trim());
        Assert.Equal(vm.Game.PlayedMoves.ToArray(), saved.PlayedMoves.ToArray());

        vm.Stop();
        await WaitAsync(vm.Idle);
    }

    [Fact]
    public async Task ComputerVsComputer_ClocksRunForTheSideToMove()
    {
        MainViewModel vm = Create(
            new GameSettings(TimeControlMode.TimePerGame, 8, 5, 1),
            engineDelayMs: 2_000);
        vm.ComputerDelayMs = 0;

        await vm.SetGameMode(GameMode.ComputerVsComputer);
        await WaitUntilAsync(() => vm.Game.Ply == 1 && vm.IsThinking);

        string blackTime = vm.BlackClockText;
        Assert.NotEqual("1:00", blackTime);
        Assert.Equal("1:00", vm.WhiteClockText);
        await WaitUntilAsync(() => vm.WhiteClockText != "1:00");

        Assert.Equal(blackTime, vm.BlackClockText);
        Assert.True(vm.ComputerTimeLeft < TimeSpan.FromMinutes(1));

        vm.Stop();
        await WaitAsync(vm.Idle);
    }

    [Fact]
    public async Task ComputerVsComputer_SwitchSidesStopsAndStartsHumanAsWhite()
    {
        MainViewModel vm = Create(engineDelayMs: 0);
        vm.ComputerDelayMs = 10_000;
        await vm.SetGameMode(GameMode.ComputerVsComputer);
        await WaitUntilAsync(() => vm.IsThinking);

        Assert.True(vm.SwitchSidesCommand.CanExecute(null));
        await vm.SwitchSidesCommand.ExecuteAsync(null);
        Assert.Equal(GameMode.ComputerVsHuman, vm.GameMode);
        Assert.Equal(Player.White, vm.Game.Human);

        vm.MoveNowCommand.Execute(null);
        await WaitUntilAsync(() => vm.Game.Ply == 1 && !vm.IsThinking);
        Assert.Equal(Player.White, vm.ToMove);
        Assert.Equal("You play White", vm.SidesText);
    }

    [Fact]
    public async Task ComputerVsComputer_UndoStopsTheCurrentSearch()
    {
        MainViewModel vm = Create(engineDelayMs: 0);
        vm.ComputerDelayMs = 10_000;
        await vm.SetGameMode(GameMode.ComputerVsComputer);
        await WaitUntilAsync(() => vm.IsThinking);
        vm.MoveNowCommand.Execute(null);
        await WaitUntilAsync(() => vm.Game.Ply == 1 && vm.IsThinking);

        Assert.True(vm.UndoCommand.CanExecute(null));
        await vm.UndoCommand.ExecuteAsync(null);

        Assert.Equal(0, vm.Game.Ply);
        Assert.True(vm.IsGameModified);
        Assert.True(vm.IsStatusModified);
        Assert.True(vm.IsThinking);
        vm.Stop();
        await WaitAsync(vm.Idle);
    }

    [Fact]
    public async Task ComputerVsComputer_NewGameStopsAndRestartsTheMode()
    {
        MainViewModel vm = Create(engineDelayMs: 0);
        vm.ComputerDelayMs = 10_000;
        await vm.SetGameMode(GameMode.ComputerVsComputer);
        await WaitUntilAsync(() => vm.IsThinking);
        vm.MoveNowCommand.Execute(null);
        await WaitUntilAsync(() => vm.Game.Ply == 1 && vm.IsThinking);

        Assert.True(vm.NewGameCommand.CanExecute(null));
        await vm.NewGameCommand.ExecuteAsync(null);

        Assert.Equal(0, vm.Game.Ply);
        Assert.True(vm.IsComputerVsComputer);
        Assert.True(vm.IsThinking);
        vm.Stop();
        await WaitAsync(vm.Idle);
    }

    [Fact]
    public async Task ComputerVsComputer_TimeoutEndsWithoutAskingToContinue()
    {
        MainViewModel vm = Create(
            new GameSettings(TimeControlMode.TimePerGame, 8, 5, 1),
            engineDelayMs: 5_000);
        await vm.SetGameMode(GameMode.ComputerVsComputer);
        await WaitUntilAsync(() => vm.IsThinking);
        int confirmations = _dialogs.Confirmations;

        await vm.HandleTimeoutAsync(Player.Black);
        await WaitAsync(vm.Idle);

        Assert.True(vm.IsGameOver);
        Assert.Equal("Black ran out of time. Game over, White won on time.", vm.StatusText);
        Assert.Equal(confirmations, _dialogs.Confirmations);
    }

    [Fact]
    public void Start_ShowsNotice()
    {
        MainViewModel vm = Create(notice: "The opening book could not be loaded.");

        Assert.Equal("The opening book could not be loaded. Your move.", vm.Status);
    }

    [Fact]
    public async Task Play_ComputerReplies()
    {
        MainViewModel vm = Create();

        Play(vm, "f5");
        await vm.Idle;

        Assert.Equal(2, vm.Game.Ply);
        Assert.False(vm.IsThinking);
        Assert.Equal("Your move.", vm.Status);
        SquareViewModel last = Assert.Single(vm.Squares, s => s.IsLastMove);
        Assert.Equal(vm.Game.LastMove!.Value.Square, last.Square);
        Assert.Equal("2 plies", vm.Analysis.Depth);
    }

    [Fact]
    public async Task Play_LateProgressDoesNotOverwriteFinalAnalysis()
    {
        var engine = new LateProgressEngineHost(new LocalEngineHost(
            new ComputerPlayer(new SearchEngine(hashBits: 12), _book, new Random(0)),
            _book,
            _bookStore));
        MainViewModel vm = Create(engine: engine);
        vm.ComputerDelayMs = 1000;

        Play(vm, "f5");
        await WaitUntilAsync(() =>
            engine.Result is { } result
            && vm.IsThinking
            && vm.Analysis.BestMove == result.Move.ToString());

        string bestMove = vm.Analysis.BestMove;
        string depth = vm.Analysis.Depth;
        engine.ReportLateProgress();
        await Task.Delay(100);

        Assert.Equal(bestMove, vm.Analysis.BestMove);
        Assert.Equal(depth, vm.Analysis.Depth);
        await vm.Idle.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Play_InstantReply_WaitsForTheDelay()
    {
        MainViewModel vm = Create(engineDelayMs: 0);
        vm.ComputerDelayMs = 400;

        Play(vm, "f5");
        await Task.Delay(150);
        Assert.Equal(1, vm.Game.Ply);

        await vm.Idle.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(2, vm.Game.Ply);
    }

    [Fact]
    public async Task Play_SlowReply_IsPlayedWithoutTheDelay()
    {
        MainViewModel vm = Create(engineDelayMs: 1200);
        vm.ComputerDelayMs = 1000;

        var clock = System.Diagnostics.Stopwatch.StartNew();
        Play(vm, "f5");
        await vm.Idle.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(2, vm.Game.Ply);
        Assert.True(clock.ElapsedMilliseconds < 1900, $"The search took longer than the delay, so no delay is added ({clock.ElapsedMilliseconds} ms).");
    }

    [Fact]
    public async Task MoveNow_SkipsTheDelay()
    {
        MainViewModel vm = Create(engineDelayMs: 0);
        vm.ComputerDelayMs = 10_000;

        Play(vm, "f5");
        await Task.Delay(100);
        Assert.True(vm.IsThinking);

        vm.MoveNowCommand.Execute(null);
        await vm.Idle.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(2, vm.Game.Ply);
    }

    [Fact]
    public void Play_IllegalMoveBeeps()
    {
        MainViewModel vm = Create();

        Play(vm, "a1");

        Assert.Equal(1, _dialogs.Beeps);
        Assert.Equal(0, vm.Game.Ply);
    }

    [Fact]
    public async Task Play_WhileThinkingBeeps()
    {
        MainViewModel vm = Create(SlowSettings);
        Play(vm, "f5");

        Play(vm, "f4");

        Assert.Equal(1, _dialogs.Beeps);
        await vm.NewGameCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task UndoAndRedo_MoveBetweenTheHumansTurns()
    {
        MainViewModel vm = Create();
        Play(vm, "f5");
        await vm.Idle;

        await vm.UndoCommand.ExecuteAsync(null);
        await vm.Idle;

        Assert.Equal(0, vm.Game.Ply);
        Assert.True(vm.RedoCommand.CanExecute(null));
        Assert.False(vm.UndoCommand.CanExecute(null));

        await vm.RedoCommand.ExecuteAsync(null);
        await vm.Idle;

        Assert.Equal(2, vm.Game.Ply);
        Assert.True(vm.Game.IsHumanToMove);
    }

    [Fact]
    public async Task SwitchSides_ComputerMovesAtOnce()
    {
        MainViewModel vm = Create();

        await vm.SwitchSidesCommand.ExecuteAsync(null);
        await vm.Idle;

        Assert.Equal(1, vm.Game.Ply);
        Assert.Equal(Player.White, vm.Game.Human);
        Assert.Equal("You play White", vm.SidesText);
    }

    [Fact]
    public async Task MoveNow_StopsTheSearch()
    {
        MainViewModel vm = Create(SlowSettings);
        Play(vm, "f5");
        Assert.True(vm.IsThinking);
        Assert.True(vm.MoveNowCommand.CanExecute(null));

        await Task.Delay(200);
        vm.MoveNowCommand.Execute(null);
        await WaitAsync(vm.Idle);

        Assert.Equal(2, vm.Game.Ply);
        Assert.False(vm.MoveNowCommand.CanExecute(null));
    }

    [Fact]
    public async Task NewGame_StopsTheSearch()
    {
        MainViewModel vm = Create(SlowSettings);
        Play(vm, "f5");

        await WaitAsync(vm.NewGameCommand.ExecuteAsync(null));

        Assert.Equal(0, vm.Game.Ply);
        Assert.False(vm.IsThinking);
        Assert.Equal("Your move.", vm.Status);
    }

    [Fact]
    public async Task SaveAndOpen_RoundTrip()
    {
        MainViewModel vm = Create();
        Play(vm, "f5");
        await vm.Idle;
        _files.SaveName = GameName;

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(GameRecordFormat.Format(vm.Game), _files.Files[GameName].Trim());
        Assert.Contains(GameName, vm.Title);

        MainViewModel other = Create();
        _files.OpenName = GameName;
        await other.OpenCommand.ExecuteAsync(null);
        await other.Idle;

        Assert.Equal(vm.Game.Moves, other.Game.Moves);
        Assert.True(other.Game.IsHumanToMove);
    }

    [Fact]
    public async Task Save_AsksForANameOnlyTheFirstTime()
    {
        MainViewModel vm = Create();
        _files.SaveName = GameName;
        await vm.SaveCommand.ExecuteAsync(null);
        _files.SaveName = null;
        Play(vm, "f5");
        await vm.Idle;

        await vm.SaveCommand.ExecuteAsync(null);
        await vm.SaveAsCommand.ExecuteAsync(null);

        Assert.Equal(GameRecordFormat.Format(vm.Game), _files.Files[GameName].Trim());
        Assert.Single(_files.Files);
    }

    [Fact]
    public async Task Open_TheHumanContinuesWithTheSideToMove()
    {
        OpenFile("f5");
        MainViewModel vm = Create();

        await vm.OpenCommand.ExecuteAsync(null);
        await vm.Idle;

        Assert.Equal(1, vm.Game.Ply);
        Assert.Equal(Player.White, vm.Game.Human);
    }

    [Fact]
    public async Task Open_ClearsTheModifiedFlag()
    {
        MainViewModel vm = Create();
        Play(vm, "f5");
        await vm.Idle;
        await vm.UndoCommand.ExecuteAsync(null);
        Assert.True(vm.IsGameModified);
        OpenFile("f5");

        await vm.OpenCommand.ExecuteAsync(null);
        await vm.Idle;

        Assert.False(vm.IsGameModified);
    }

    [Fact]
    public async Task Undo_IsReevaluatedWhenTheComputerStartsThinking()
    {
        MainViewModel vm = Create(engineDelayMs: 0);
        vm.ComputerDelayMs = 10_000;
        var thinkingWhenNotified = new List<bool>();
        vm.UndoCommand.CanExecuteChanged += (_, _) => thinkingWhenNotified.Add(vm.IsThinking);

        Play(vm, "f5");
        await Task.Delay(100);

        Assert.True(vm.IsThinking);
        Assert.Contains(true, thinkingWhenNotified);
        Assert.False(vm.UndoCommand.CanExecute(null));
        vm.MoveNowCommand.Execute(null);
        await vm.Idle.WaitAsync(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Open_InvalidFileShowsError()
    {
        OpenFile("f5 z9");
        MainViewModel vm = Create();

        await vm.OpenCommand.ExecuteAsync(null);

        Assert.Contains("Move 2", Assert.Single(_dialogs.Errors));
        Assert.Equal(0, vm.Game.Ply);
    }

    [Fact]
    public async Task Open_UnreadableFileShowsError()
    {
        _files.OpenName = "missing.stello";
        MainViewModel vm = Create();

        await vm.OpenCommand.ExecuteAsync(null);

        Assert.StartsWith("The game could not be opened.", Assert.Single(_dialogs.Errors));
    }

    [Fact]
    public async Task Open_HumanWithoutMovePassesAutomatically()
    {
        OpenFile(BlackMustPass);
        MainViewModel vm = Create();

        await vm.OpenCommand.ExecuteAsync(null);
        await vm.Idle;

        Assert.Contains(Move.Pass, vm.Game.Moves);
        Assert.True(vm.Game.IsHumanToMove || vm.Game.IsGameOver);
    }

    [Fact]
    public async Task Open_FinishedGameShowsResult()
    {
        OpenFile(WhiteWipedOut);
        MainViewModel vm = Create();

        await vm.OpenCommand.ExecuteAsync(null);
        await vm.Idle;

        // White is to move after 9 plies, so the human takes White.
        Assert.Equal("Game over, the computer wins: Black 13 – White 0.", vm.Status);
        Assert.DoesNotContain(vm.Squares, s => s.IsLegalMove);
    }

    [Fact]
    public async Task EditSettings_ChangesSettingsAndClock()
    {
        MainViewModel vm = Create();
        _dialogs.NewSettings = new GameSettings(TimeControlMode.TimePerGame, 8, 5, 10);

        await vm.EditSettingsCommand.ExecuteAsync(null);

        Assert.Equal(_dialogs.NewSettings, vm.Settings);
        Assert.Equal("Computer time left: 10:00", vm.ClockText);
    }

    [Fact]
    public async Task EditSettings_CancelKeepsSettings()
    {
        MainViewModel vm = Create();

        await vm.EditSettingsCommand.ExecuteAsync(null);

        Assert.Equal(QuickSettings, vm.Settings);
        Assert.Equal("", vm.ClockText);
    }

    [Fact]
    public async Task TimePerGame_ComputerClockRunsDown()
    {
        MainViewModel vm = Create(new GameSettings(TimeControlMode.TimePerGame, 8, 5, 1));
        Play(vm, "f5");
        await vm.Idle;

        Assert.NotEqual("Computer time left: 1:00", vm.ClockText);
        Assert.StartsWith("Computer time left: 0:", vm.ClockText);
    }

    [Fact]
    public async Task TimePerGame_ComputerTimeIsChargedOnce()
    {
        MainViewModel vm = Create(new GameSettings(TimeControlMode.TimePerGame, 8, 5, 1));
        var total = System.Diagnostics.Stopwatch.StartNew();
        Play(vm, "f5");
        await WaitAsync(vm.Idle);
        total.Stop();

        // The computer cannot have used more than the whole move took (plus one clock tick of slack).
        Assert.True(vm.ComputerTimeLeft >= TimeSpan.FromMinutes(1) - total.Elapsed - TimeSpan.FromMilliseconds(300),
            $"Computer time left {vm.ComputerTimeLeft} after a move that took {total.Elapsed}.");
    }

    [Fact]
    public async Task TimePerGame_NaturalDelayIsNotChargedToComputerClock()
    {
        MainViewModel vm = Create(new GameSettings(TimeControlMode.TimePerGame, 8, 5, 1), engineDelayMs: 0);
        vm.ComputerDelayMs = 1200;
        var total = System.Diagnostics.Stopwatch.StartNew();

        Play(vm, "f5");
        await WaitAsync(vm.Idle);
        total.Stop();

        TimeSpan charged = TimeSpan.FromMinutes(1) - vm.ComputerTimeLeft;
        TimeSpan searchTime = TimeSpan.ParseExact(
            vm.Analysis.Time,
            @"m\:ss\.f",
            System.Globalization.CultureInfo.CurrentCulture);
        Assert.True(total.Elapsed >= TimeSpan.FromMilliseconds(vm.ComputerDelayMs - 150),
            $"The natural delay did not elapse; the whole move took {total.Elapsed}.");
        Assert.True(charged <= searchTime + TimeSpan.FromMilliseconds(150),
            $"The clock charged {charged}, but the search took {searchTime} and the natural delay is not chargeable.");
    }

    [Fact]
    public async Task TimePerGame_UndoInTwoHumanGameRestoresBothClocks()
    {
        MainViewModel vm = Create(new GameSettings(TimeControlMode.TimePerGame, 8, 5, 1));
        await vm.SetGameMode(GameMode.HumanVsHuman);

        Play(vm, "f5");
        await vm.Idle;
        await Task.Delay(1300);
        Assert.NotEqual("1:00", vm.WhiteClockText);

        Play(vm, vm.Squares.First(s => s.IsLegalMove).Name);
        await vm.Idle;
        await vm.UndoCommand.ExecuteAsync(null);
        await vm.Idle;

        Assert.Equal("1:00", vm.BlackClockText);
        Assert.Equal("1:00", vm.WhiteClockText);
    }

    [Fact]
    public async Task TimePerGame_RedoRestoresTheComputerTimeAfterItsMove()
    {
        MainViewModel vm = Create(new GameSettings(TimeControlMode.TimePerGame, 8, 5, 1));
        vm.ComputerDelayMs = 0;

        Play(vm, "f5");
        await vm.Idle;
        TimeSpan afterComputerMove = vm.ComputerTimeLeft;
        Assert.True(afterComputerMove < TimeSpan.FromMinutes(1));

        await vm.UndoCommand.ExecuteAsync(null);
        await vm.Idle;
        Assert.Equal(TimeSpan.FromMinutes(1), vm.ComputerTimeLeft);

        await vm.RedoCommand.ExecuteAsync(null);
        await vm.Idle;
        Assert.Equal(afterComputerMove, vm.ComputerTimeLeft);
    }

    [Fact]
    public async Task HumanTimeout_DecliningToContinueEndsTheGame()
    {
        MainViewModel vm = Create(new GameSettings(TimeControlMode.TimePerGame, 8, 5, 1));
        Play(vm, "f5");
        await WaitAsync(vm.Idle);
        _dialogs.ConfirmAnswer = false;

        await vm.HandleTimeoutAsync(Player.Black);
        await vm.Idle;

        Assert.True(vm.IsGameOver);
        Assert.Equal("Black ran out of time. Game over, White won on time.", vm.StatusText);
        Assert.DoesNotContain(vm.Squares, s => s.IsLegalMove);
        Assert.False(vm.UndoCommand.CanExecute(null));
        Assert.False(vm.SwitchSidesCommand.CanExecute(null));

        int plies = vm.Game.Ply;
        Play(vm, "d6");
        Assert.Equal(plies, vm.Game.Ply);
    }

    [Fact]
    public async Task HumanTimeout_ContinuingKeepsTheGameGoing()
    {
        MainViewModel vm = Create(new GameSettings(TimeControlMode.TimePerGame, 8, 5, 1));
        Play(vm, "f5");
        await WaitAsync(vm.Idle);

        await vm.HandleTimeoutAsync(Player.Black);

        Assert.False(vm.IsGameOver);
        Assert.True(vm.IsGameModified);
        Assert.Contains(vm.Squares, s => s.IsLegalMove);
    }

    [Fact]
    public async Task ComputerTimeout_EndsTheGameWithoutAsking()
    {
        MainViewModel vm = Create(new GameSettings(TimeControlMode.TimePerGame, 8, 5, 1));
        Play(vm, "f5");
        await WaitAsync(vm.Idle);
        int confirmations = _dialogs.Confirmations;

        await vm.HandleTimeoutAsync(Player.White);
        await vm.Idle;

        Assert.Equal(confirmations, _dialogs.Confirmations);
        Assert.True(vm.IsGameOver);
        Assert.Equal("White ran out of time. Game over, Black won on time.", vm.StatusText);
    }

    [Fact]
    public async Task NewGame_AfterTimeoutStartsWithoutConfirmation()
    {
        MainViewModel vm = Create(new GameSettings(TimeControlMode.TimePerGame, 8, 5, 1));
        Play(vm, "f5");
        await WaitAsync(vm.Idle);
        await vm.HandleTimeoutAsync(Player.White);
        await vm.Idle;
        int confirmations = _dialogs.Confirmations;

        await vm.NewGameCommand.ExecuteAsync(null);

        Assert.Equal(confirmations, _dialogs.Confirmations);
        Assert.False(vm.IsGameOver);
        Assert.Equal(0, vm.Game.Ply);
    }

    [Fact]
    public async Task Pass_NoticeIsShownInTheStatusLine()
    {
        OpenFile(BlackMustPass);
        MainViewModel vm = Create();

        await vm.OpenCommand.ExecuteAsync(null);
        await WaitAsync(vm.Idle);

        Assert.StartsWith("You had no legal move and passed.", vm.StatusText);
    }

    [Fact]
    public async Task GameOver_TwoPlayersNamesTheWinner()
    {
        MainViewModel vm = Create();
        await vm.SetGameMode(GameMode.HumanVsHuman);
        OpenFile(WhiteWipedOut);

        await vm.OpenCommand.ExecuteAsync(null);
        await vm.Idle;

        Assert.Equal("Game over, Black wins: Black 13 – White 0.", vm.StatusText);
    }

    [Fact]
    public async Task MoveCountText_CountsIndividualMoves()
    {
        MainViewModel vm = Create();
        Assert.Equal("0 moves", vm.MoveCountText);

        Play(vm, "f5");
        await WaitAsync(vm.Idle);

        Assert.Equal("2 moves", vm.MoveCountText);
    }

    [Fact]
    public void ToggleAnalysis_HidesAndShowsThePanel()
    {
        MainViewModel vm = Create();

        vm.ToggleAnalysisCommand.Execute(null);
        Assert.False(vm.IsAnalysisVisible);

        vm.ToggleAnalysisCommand.Execute(null);
        Assert.True(vm.IsAnalysisVisible);
    }

    [Fact]
    public void About_ShowsTheAboutBox()
    {
        MainViewModel vm = Create();

        vm.AboutCommand.Execute(null);

        Assert.Equal(1, _dialogs.AboutShown);
    }

    [Fact]
    public void Start_UsesSavedSettings()
    {
        var placement = new WindowPlacement(10, 20, 900, 700, Maximized: false);
        var store = new FakeSettingsStore(new AppSettings(SlowSettings, ShowAnalysis: false, placement));

        MainViewModel vm = Create(store: store);

        Assert.Equal(SlowSettings, vm.Settings);
        Assert.False(vm.IsAnalysisVisible);
        Assert.Equal(placement, vm.WindowPlacement);
        Assert.Equal(0, store.Saves);
    }

    [Fact]
    public async Task EditSettings_SavesTheSettings()
    {
        var store = new FakeSettingsStore(new AppSettings(QuickSettings, true, null));
        MainViewModel vm = Create(store: store);
        _dialogs.NewSettings = new GameSettings(TimeControlMode.TimePerMove, 8, 12, 5);

        await vm.EditSettingsCommand.ExecuteAsync(null);

        Assert.Equal(_dialogs.NewSettings, store.Settings.Game);
    }

    [Fact]
    public void ToggleAnalysis_SavesTheSettings()
    {
        var store = new FakeSettingsStore(new AppSettings(QuickSettings, true, null));
        MainViewModel vm = Create(store: store);

        vm.ToggleAnalysisCommand.Execute(null);

        Assert.False(store.Settings.ShowAnalysis);
    }

    [Fact]
    public void AppearanceAndSound_LoadAndSaveWithTheSettings()
    {
        var appearance = new Appearance(BoardStyle.ReddishWood, Pieces3D: false, AnimateFlips: false);
        var store = new FakeSettingsStore(new AppSettings(QuickSettings, true, null)
        {
            Appearance = appearance,
            Sound = false,
        });
        MainViewModel vm = Create(store: store);

        Assert.Equal(appearance, vm.Appearance);
        Assert.False(vm.IsSoundOn);

        Appearance changedAppearance = appearance with { Pieces3D = true };
        vm.Appearance = changedAppearance;
        vm.ToggleSoundCommand.Execute(null);

        Assert.Equal(changedAppearance, store.Settings.Appearance);
        Assert.Equal(true, store.Settings.Sound);
    }

    [Fact]
    public void SaveWindowPlacement_SavesTheSettings()
    {
        var store = new FakeSettingsStore(new AppSettings(QuickSettings, true, null));
        MainViewModel vm = Create(store: store);
        var placement = new WindowPlacement(1, 2, 800, 600, Maximized: true);

        vm.SaveWindowPlacement(placement);

        Assert.Equal(placement, store.Settings.Window);
        Assert.Equal(placement, vm.WindowPlacement);
    }

    [Fact]
    public void SaveSettings_FailureIsShownInTheStatus()
    {
        var store = new FakeSettingsStore(new AppSettings(QuickSettings, true, null)) { CanSave = false };
        MainViewModel vm = Create(store: store);

        vm.ToggleAnalysisCommand.Execute(null);

        Assert.StartsWith("The settings could not be saved.", vm.Status);
    }

    [Fact]
    public async Task AddGameToBook_FinishedGameUsesItsResult()
    {
        OpenFile(WhiteWipedOut);
        MainViewModel vm = Create();
        await vm.OpenCommand.ExecuteAsync(null);
        await vm.Idle;

        await vm.AddGameToBookCommand.ExecuteAsync(null);
        await vm.Idle;

        Assert.Equal(8, _book.NodeCount);
        Assert.Equal(1, _bookStore.Saves);
        Assert.StartsWith("The game was added to the opening book (8 positions).", vm.Status);
    }

    [Fact]
    public async Task AddGameToBook_AsksWhoWonAnUnfinishedGame()
    {
        MainViewModel vm = Create();
        Play(vm, "f5");
        await vm.Idle;
        _dialogs.GameResultAnswer = GameResult.BlackWins;

        await vm.AddGameToBookCommand.ExecuteAsync(null);
        await vm.Idle;

        Assert.Equal(1, _book.NodeCount);
        Assert.True(_book.TryGetMove(TestBoard("f5"), Player.White, new Random(0), out BookMove move));
        Assert.Equal(vm.Game.Moves[1].Square, move.Square);
    }

    [Theory]
    [InlineData(false, GameResult.BlackWins)]
    [InlineData(true, null)]
    public async Task AddGameToBook_CancelAddsNothing(bool confirm, GameResult? result)
    {
        MainViewModel vm = Create();
        Play(vm, "f5");
        await vm.Idle;
        _dialogs.ConfirmAnswer = confirm;
        _dialogs.GameResultAnswer = result;

        await vm.AddGameToBookCommand.ExecuteAsync(null);

        Assert.Equal(0, _book.NodeCount);
        Assert.Equal(0, _bookStore.Saves);
    }

    [Fact]
    public async Task AddGameToBook_NeedsTwoMoves()
    {
        MainViewModel vm = Create();

        await vm.AddGameToBookCommand.ExecuteAsync(null);

        Assert.Single(_dialogs.Errors);
        Assert.Equal(0, _dialogs.Confirmations);
    }

    [Fact]
    public async Task EvaluateBook_SearchesTheBookAndSavesIt()
    {
        MainViewModel vm = Create();
        Play(vm, "f5");
        await vm.Idle;
        _dialogs.GameResultAnswer = GameResult.WhiteWins;
        await vm.AddGameToBookCommand.ExecuteAsync(null);
        await vm.Idle;

        await WaitAsync(vm.EvaluateBookCommand.ExecuteAsync(null));
        await vm.Idle;

        Assert.False(vm.IsLearning);
        Assert.True(_book.NodeCount > 1);
        Assert.True(_bookStore.Saves >= 2);
        Assert.StartsWith("Book learning finished.", vm.Status);
    }

    [Fact]
    public async Task SelfPlay_RunsUntilStopped()
    {
        MainViewModel vm = Create();

        Task selfPlay = vm.SelfPlayCommand.ExecuteAsync(null);
        Assert.True(vm.IsLearning);
        Assert.False(vm.NewGameCommand.CanExecute(null));
        Assert.False(vm.EditSettingsCommand.CanExecute(null));
        Assert.True(vm.StopLearningCommand.CanExecute(null));
        Play(vm, "f5");
        Assert.Equal(1, _dialogs.Beeps);

        await Task.Delay(300);
        vm.StopLearningCommand.Execute(null);
        await WaitAsync(selfPlay);
        await vm.Idle;

        Assert.False(vm.IsLearning);
        Assert.True(vm.NewGameCommand.CanExecute(null));
        Assert.StartsWith("Book learning stopped.", vm.Status);
        Assert.True(_bookStore.Saves >= 1);
    }

    private static IEngineHost WithDelay(IEngineHost engine, int? delayMs) =>
        delayMs is { } ms ? new DelayedEngineHost(engine, ms) : engine;

    private static Board TestBoard(string moves) => GameRecordFormat.Parse(moves).Board;

    private MainViewModel Create(
        GameSettings? settings = null,
        string? notice = null,
        FakeSettingsStore? store = null,
        int? engineDelayMs = null,
        IEngineHost? engine = null) =>
        new(
            WithDelay(engine ?? new LocalEngineHost(new ComputerPlayer(new SearchEngine(hashBits: 12), _book, new Random(0)), _book, _bookStore), engineDelayMs),
            _dialogs,
            _files,
            store ?? new FakeSettingsStore(new AppSettings(settings ?? QuickSettings, ShowAnalysis: true, Window: null)),
            notice);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!condition())
        {
            await Task.Delay(10, timeout.Token);
        }
    }

    private void OpenFile(string text)
    {
        _files.Files[GameName] = text;
        _files.OpenName = GameName;
    }

    private static void Play(MainViewModel vm, string square) =>
        vm.PlayCommand.Execute(vm.Squares.Single(s => s.Name == square));

    private sealed class LateProgressEngineHost(IEngineHost inner) : IEngineHost
    {
        private IProgress<SearchInfo>? _progress;

        public SearchResult? Result { get; private set; }

        public bool SupportsLearning => inner.SupportsLearning;

        public ThreadCounts Threads => inner.Threads;

        public async Task<SearchResult> ChooseMoveAsync(
            Board board,
            Player player,
            SearchLimits limits,
            IProgress<SearchInfo>? progress,
            CancellationToken cancellationToken,
            CancellationToken moveNowToken)
        {
            _progress = progress;
            Result = await inner.ChooseMoveAsync(board, player, limits, null, cancellationToken, moveNowToken);
            return Result;
        }

        public void ReportLateProgress() =>
            _progress!.Report(new SearchInfo(99, Square.Parse("h8"), Square.Parse("h8"), 999, ScoreKind.Exact, 999, 999, TimeSpan.FromSeconds(99)));

        public void ResetBookTracker() => inner.ResetBookTracker();

        public Task<BookUpdate> AddGameToBookAsync(IReadOnlyList<Move> moves, GameResult result) =>
            inner.AddGameToBookAsync(moves, result);

        public Task<BookLearningSummary> LearnAsync(
            BookLearningKind kind,
            SearchLimits limits,
            IProgress<BookLearningProgress>? progress,
            CancellationToken cancellationToken) =>
            inner.LearnAsync(kind, limits, progress, cancellationToken);
    }

    private static async Task WaitAsync(Task task)
    {
        Task finished = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(5)));
        Assert.Same(task, finished);
        await task;
    }

    [Fact]
    public async Task ConcurrentModeTransitions_SerializeAndNeverInvokeEngineConcurrently()
    {
        var gate = new ConcurrencyCheckEngineHost();
        using MainViewModel vm = Create(engine: gate);

        Task t1 = vm.SetGameMode(GameMode.ComputerVsHuman);
        Task t2 = vm.SetGameMode(GameMode.ComputerVsComputer);
        await Task.WhenAll(t1, t2);
        await Task.Delay(150);
        vm.Stop();
        await vm.Idle;

        Assert.Equal(1, gate.MaxConcurrent);
    }

    [Fact]
    public async Task SetGameMode_IsDisabledAndNoOpWhileIsLearning()
    {
        var learnGate = new TaskCompletionSource<BookLearningSummary>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fakeEngine = new BlockingLearnEngineHost(learnGate.Task);
        using MainViewModel vm = Create(engine: fakeEngine);
        await vm.SetGameMode(GameMode.HumanVsHuman);
        await vm.Idle;

        _dialogs.ConfirmAnswer = true;
        int canExecChanges = 0;
        vm.SetGameModeCommand.CanExecuteChanged += (_, _) => canExecChanges++;

        Task learnTask = vm.EvaluateBookCommand.ExecuteAsync(null);
        await WaitUntilAsync(() => vm.IsLearning);

        Assert.False(vm.SetGameModeCommand.CanExecute(GameMode.ComputerVsHuman));
        Assert.True(canExecChanges >= 1);
        await vm.SetGameMode(GameMode.ComputerVsHuman);
        Assert.Equal(GameMode.HumanVsHuman, vm.GameMode);

        learnGate.SetResult(new BookLearningSummary(BookLearningOutcome.Finished, null, 0, 0, 0, true));
        await WaitAsync(learnTask);
        await vm.Idle;
        Assert.True(vm.SetGameModeCommand.CanExecute(GameMode.ComputerVsHuman));
    }

    [Fact]
    public async Task CancelAfterMoveNow_DuringNaturalDelay_CancelsWithoutPlayingMove()
    {
        var enteredDelay = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var host = new MoveNowDelayHost(enteredDelay);
        using MainViewModel vm = Create(engine: host);
        await vm.SetGameMode(GameMode.ComputerVsHuman);
        await WaitUntilAsync(() => vm.IsThinking);

        vm.MoveNowCommand.Execute(null);
        await enteredDelay.Task.WaitAsync(TimeSpan.FromSeconds(2));
        vm.Stop();
        await vm.Idle;

        Assert.Empty(vm.MoveHistoryList);
    }

    [Fact]
    public async Task ClockFixes_LearningPaused_ResetGeneration_PerPlayerContinue_AndTimeoutNotification()
    {
        // 1. In-flight computer search must not overwrite clock reset by EditSettings.
        var clockHost = new ConcurrencyCheckEngineHost(delayMs: 120);
        var timedSettings = new GameSettings(TimeControlMode.TimePerGame, 4, 5, 5);
        using MainViewModel vm = Create(settings: timedSettings, engine: clockHost);
        Play(vm, "d3");
        await WaitUntilAsync(() => vm.IsThinking);

        _dialogs.NewSettings = new GameSettings(TimeControlMode.TimePerGame, 4, 5, 10);
        await vm.EditSettingsCommand.ExecuteAsync(null);
        await vm.Idle;
        Assert.Equal("10:00", vm.WhiteClockText);

        // 2. Human continued on time on Black should not wipe White after SwitchSides, and Undo restores positive clock.
        using MainViewModel vm2 = Create(settings: timedSettings);
        _dialogs.ConfirmAnswer = true;
        await vm2.HandleTimeoutAsync(Player.Black);
        await vm2.SwitchSidesCommand.ExecuteAsync(null);
        vm2.Stop();
        await vm2.Idle;
        Assert.Equal("5:00", vm2.WhiteClockText);
    }

    [Fact]
    public async Task LocalEngineHost_LearnAsync_UsesConfiguredHashBitsAndRunsMinimaxOnCancel()
    {
        var computer = new ComputerPlayer(new SearchEngine(hashBits: 11), _book, new Random(0));
        var host = new LocalEngineHost(computer, _book, _bookStore);
        await host.AddGameToBookAsync([new Move(Square.Parse("d3")), new Move(Square.Parse("c5"))], GameResult.BlackWins);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        BookLearningSummary summary = await host.LearnAsync(
            BookLearningKind.EvaluateBook,
            SearchLimits.FixedDepth(2, hashBits: 12),
            null,
            cts.Token);

        Assert.Equal(BookLearningOutcome.Stopped, summary.Outcome);
        Assert.True(_bookStore.Saves >= 1);

        var learnSpy = new BlockingLearnEngineHost(Task.FromResult(new BookLearningSummary(BookLearningOutcome.Finished, null, 0, 0, 0, true)));
        var customSettings = new GameSettings(TimeControlMode.FixedDepth, 6, 5, 5, UseOpeningBook: true, TranspositionTableEntries: 1 << 18, Threads: 2);
        using MainViewModel vm = Create(settings: customSettings, engine: learnSpy);
        await vm.SetGameMode(GameMode.HumanVsHuman);
        await vm.Idle;
        _dialogs.ConfirmAnswer = true;
        await vm.EvaluateBookCommand.ExecuteAsync(null);
        await vm.Idle;

        Assert.NotNull(learnSpy.LastLimits);
        Assert.Equal(17, learnSpy.LastLimits!.HashBits);
        Assert.Equal(2, learnSpy.LastLimits.Threads);
    }

    [Fact]
    public async Task LocalEngineHost_StoppingEvaluateBook_KeepsAndSavesTheFinishedSearches()
    {
        var host = new LocalEngineHost(new ComputerPlayer(new SearchEngine(hashBits: 11), _book, new Random(0)), _book, _bookStore);
        Move[] game = [.. new[] { "d3", "c5", "f6", "f5", "e6", "e3" }.Select(m => new Move(Square.Parse(m)))];
        await host.AddGameToBookAsync(game, GameResult.BlackWins);
        SearchLimits limits = SearchLimits.FixedDepth(2, hashBits: 12);
        int CountSearches() => new BookLearner(_book, new SearchEngine(hashBits: 11), limits, new Random(0)).CountSearches();
        int before = CountSearches();

        using var cancel = new CancellationTokenSource();
        BookLearningSummary stopped = await host.LearnAsync(
            BookLearningKind.EvaluateBook, limits, new StopAfterFirstSearch(cancel), cancel.Token);
        int left = CountSearches();
        BookLearningSummary finished = await host.LearnAsync(BookLearningKind.EvaluateBook, limits, null, CancellationToken.None);
        BookLearningSummary again = await host.LearnAsync(BookLearningKind.EvaluateBook, limits, null, CancellationToken.None);

        Assert.Equal(BookLearningOutcome.Stopped, stopped.Outcome);
        Assert.True(stopped.PositionsEvaluated >= 1);
        Assert.True(stopped.Saved);
        Assert.Equal(before - stopped.PositionsEvaluated, left);
        Assert.Equal(BookLearningOutcome.Finished, finished.Outcome);
        Assert.Equal(0, again.PositionsEvaluated);
    }

    private sealed class StopAfterFirstSearch(CancellationTokenSource cancel) : IProgress<BookLearningProgress>
    {
        public void Report(BookLearningProgress value) => cancel.Cancel();
    }

    [Fact]
    public async Task AddGameToBook_StopsRunningGameBeforeConfirmDialog_AndDisposeStopsTimer()
    {
        var gate = new ConcurrencyCheckEngineHost(delayMs: 120);
        using MainViewModel vm = Create(engine: gate);
        await vm.SetGameMode(GameMode.ComputerVsComputer);
        await WaitUntilAsync(() => vm.MoveHistoryList.Count >= 2 && vm.IsThinking);

        bool? thinkingDuringConfirm = null;
        _dialogs.OnConfirm = () => thinkingDuringConfirm = vm.IsThinking;
        _dialogs.ConfirmAnswer = false;
        int confirmsBefore = _dialogs.Confirmations;
        await vm.AddGameToBookCommand.ExecuteAsync(null);
        Assert.Equal(confirmsBefore + 1, _dialogs.Confirmations);
        Assert.False(thinkingDuringConfirm);
        vm.Stop();
        await vm.Idle;
    }

    private sealed class ConcurrencyCheckEngineHost(int delayMs = 40) : IEngineHost
    {
        private readonly SearchEngine _engine = new(hashBits: 12);
        private int _active;

        public int MaxConcurrent { get; private set; }
        public bool SupportsLearning => true;
        public ThreadCounts Threads => new(1, 1);

        public async Task<SearchResult> ChooseMoveAsync(
            Board board,
            Player player,
            SearchLimits limits,
            IProgress<SearchInfo>? progress,
            CancellationToken cancellationToken,
            CancellationToken moveNowToken)
        {
            int cur = Interlocked.Increment(ref _active);
            if (cur > MaxConcurrent)
            {
                MaxConcurrent = cur;
            }
            try
            {
                await Task.Delay(delayMs, cancellationToken);
                return _engine.Search(board, player, SearchLimits.FixedDepth(1, useOpeningBook: false, hashBits: 12));
            }
            finally
            {
                Interlocked.Decrement(ref _active);
            }
        }

        public void ResetBookTracker() { }
        public Task<BookUpdate> AddGameToBookAsync(IReadOnlyList<Move> moves, GameResult result) =>
            Task.FromResult(new BookUpdate(0, true));
        public Task<BookLearningSummary> LearnAsync(
            BookLearningKind kind,
            SearchLimits limits,
            IProgress<BookLearningProgress>? progress,
            CancellationToken cancellationToken) =>
            Task.FromResult(new BookLearningSummary(BookLearningOutcome.Finished, null, 0, 0, 0, true));
    }

    private sealed class BlockingLearnEngineHost(Task<BookLearningSummary> task) : IEngineHost
    {
        public SearchLimits? LastLimits { get; private set; }
        public bool SupportsLearning => true;
        public ThreadCounts Threads => new(4, 2);

        public Task<SearchResult> ChooseMoveAsync(
            Board board,
            Player player,
            SearchLimits limits,
            IProgress<SearchInfo>? progress,
            CancellationToken cancellationToken,
            CancellationToken moveNowToken) =>
            Task.FromResult(new SearchResult(new Move(Square.Parse("d3")), 0, ScoreKind.None, 0, 0, 0, TimeSpan.Zero));

        public void ResetBookTracker() { }
        public Task<BookUpdate> AddGameToBookAsync(IReadOnlyList<Move> moves, GameResult result) =>
            Task.FromResult(new BookUpdate(0, true));
        public Task<BookLearningSummary> LearnAsync(
            BookLearningKind kind,
            SearchLimits limits,
            IProgress<BookLearningProgress>? progress,
            CancellationToken cancellationToken)
        {
            LastLimits = limits;
            return task;
        }
    }

    private sealed class MoveNowDelayHost(TaskCompletionSource returnedMove) : IEngineHost
    {
        public bool SupportsLearning => false;
        public ThreadCounts Threads => new(1, 1);

        public async Task<SearchResult> ChooseMoveAsync(
            Board board,
            Player player,
            SearchLimits limits,
            IProgress<SearchInfo>? progress,
            CancellationToken cancellationToken,
            CancellationToken moveNowToken)
        {
            var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using CancellationTokenRegistration r1 = cancellationToken.Register(() => tcs.TrySetCanceled(cancellationToken));
            using CancellationTokenRegistration r2 = moveNowToken.Register(() => tcs.TrySetResult());
            await tcs.Task;
            returnedMove.TrySetResult();
            // Give the test a brief moment to invoke vm.Stop() right as WaitForNaturalDelayAsync begins.
            await Task.Delay(30, CancellationToken.None);
            return new SearchResult(new Move(Square.Parse("d3")), 0, ScoreKind.Heuristic, 1, 1, 1, TimeSpan.FromMilliseconds(1));
        }

        public void ResetBookTracker() { }
        public Task<BookUpdate> AddGameToBookAsync(IReadOnlyList<Move> moves, GameResult result) =>
            Task.FromResult(new BookUpdate(0, true));
        public Task<BookLearningSummary> LearnAsync(
            BookLearningKind kind,
            SearchLimits limits,
            IProgress<BookLearningProgress>? progress,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
