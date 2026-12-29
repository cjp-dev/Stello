# 14 – App integration

[Back to the index](README.md)

## In short

The engine is a plain library: it knows nothing about windows, threads, clocks or files. Both interactive apps, the WPF desktop app and the web app, drive it from one class, `MainViewModel` in `Stello.App`. Online play on the Generic Game Server runs in the standalone **Stello GGS** client (`Stello.Ggs` / `Stello.Ggs.App`, 16 projects total in [Stello.Net.slnx](../Stello.Net/Stello.Net.slnx); see [chapter 15](15-gui-and-settings.md#stello-ggs-online-play-on-the-generic-game-server) and [Stello.Ggs.App/README.md](../Stello.Net/Stello.Ggs.App/README.md)). `Stello.Ggs.App` receives `stello_engine.dll` via `Stello.Engine` (`InternalsVisibleTo` includes `Stello.Ggs`) and links `opening-book.bin` as `Data\OPENING`.

`MainViewModel` runs a **game loop** that plays passes and computer moves until a human is to move or the game ends; in Computer vs Computer (CvC) it keeps playing until the game ends or the loop is stopped. It runs every search and every book-learning job through an **engine host**: on a background task in the desktop app, in a Web Worker in the browser, so the window stays responsive. The search itself is Stello's C++20 engine ([`Stello.Cpp`](../Stello.Cpp)) in all apps: a **native library** compiled with CMake + Clang that the desktop apps call through a C ABI, and a **WebAssembly module** compiled with Emscripten in the browser's worker. The search may use **several threads** (the Threads setting, chapter 15): on the desktop the native library starts them itself; in the browser a second, threaded `-pthread` WebAssembly package runs them as extra Web Workers on a shared memory. It **stops the computer** before any command that changes the game. It turns the user's **settings** into `SearchLimits` and keeps each side's **clock**. It also decides where the **opening book** is loaded from and saved to; the trained **evaluation** is built into the C++20 engine itself. This chapter explains these parts; the layout of the windows and pages is in chapter 15.

## Data structures

### `MainViewModel`

The state that matters for the engine:

| Member | Contents |
|---|---|
| `_game` | The `Game` (chapter 13), including which colour the human plays (`Human`) in human-vs-computer modes |
| `GameMode` | `HumanVsComputer` (the default, the human plays Black), `ComputerVsHuman`, `HumanVsHuman` (two players), or `ComputerVsComputer`; both apps offer all four modes |
| `IsHumanTurn()` | True for two-player games and the human's turn in human-vs-computer modes; always false in CvC |
| `_engine` | The `IEngineHost` that runs the searches and owns the opening book. In the desktop app it is `LocalEngineHost`, with the game's `ComputerPlayer` (its `SearchEngine`, the book and the `BookTracker`, chapter 10); in the browser it is `WebEngineHost`, which keeps the book and a `ComputerPlayer` for the book moves on the page and sends only the searches to the worker. Its `Threads` (a `ThreadCounts`) says how many threads the device offers and what Automatic means there ([below](#search-threads)) |
| `IsThinking`, `IsLearning` | True while a search or a learning job runs; they enable and disable commands |
| `Idle` | The task of the running game loop; it completes when a human is to move, the game is over, or a command stops the loop |
| `Learning` | The task of the running learning job |
| `_cancel`, `_moveNow`, `_learningCancel` | The cancellation sources of the current search (two tokens, chapter 09) and of learning |
| `_searchId` | A number that goes up with each computer move, to recognise old progress reports |
| `Settings` | The `GameSettings`: mode, depth, seconds per move, minutes per game, opening book toggle, transposition table capacity, threads |
| `ComputerTimeLeft` | The computer's clock in human-vs-computer modes; in CvC, the clock of the side to move |
| `Appearance`, `IsSoundOn` | Both apps store these preferences in `AppSettings`; the web initializes appearance from its existing `AppearanceStore` entry and keeps that entry synchronized |
| `BoardMoveVersion` | Increments for played human/computer moves, not navigation; WPF uses it to animate actual moves without animating Undo, Redo, Open or New Game |
| `ToMove`, `IsGameOver`, `CanUndo`, `CanRedo`, `IsClockVisible`, `SettingsBadgeText` | Computed state with `PropertyChanged` notifications for both front ends |
| `IsBlackActive`, `IsWhiteActive`, `MoveHistoryRows` | The active-player flags and paired Black/White history rows, including which row is latest |
| `_blackTimeLeft`, `_whiteTimeLeft`, `_timeLeftAtPly` | The player clocks, and their snapshot pairs for every ply so Undo and Redo restore the destination position's clocks |
| `IsGameModified`, `IsStatusModified` | `IsGameModified` is set by Back against the computer, Switch Sides, a settings change after the first move and continuing after a timeout, and cleared by New Game, Open and a new game mode; `IsStatusModified` is `IsGameModified` in a game against the computer (chapter 15) |
| `Analysis` | The `AnalysisViewModel` that shows `SearchInfo` and `SearchResult` (chapter 09) |

The commands are generated by the MVVM Toolkit from methods marked `[RelayCommand]`, with a `CanExecute` method or property that decides when they are enabled. When `IsThinking` or `IsLearning` changes, the commands that depend on it are told to check again (`[NotifyCanExecuteChangedFor]`).

### Services

The view model reaches the engine, files and dialogs only through small interfaces, so each app can supply its own implementation and the tests can replace them:

| Interface | Desktop app | Web app | Does |
|---|---|---|---|
| `IEngineHost` | `LocalEngineHost` | `WebEngineHost` | Runs the searches and book learning; owns the book |
| `IBookStore` | `FileBookStore` | `LocalStorageBookStore` | Saves the learned book; appends to the self-play log |
| `ISettingsStore` | `JsonSettingsStore` | `LocalStorageSettingsStore` | Loads and saves `AppSettings` as JSON (game settings, appearance, sound, analysis panel and desktop window placement) |
| `IDialogService` | `DialogService` | `BrowserDialogService` | Message boxes, file dialogs, the settings dialog, "Did Black win the game?" |
| `IGameFileService` | `GameFileService` | `BrowserGameFileService` | Opens and saves game files (`.stello`, `.txt`) |
| `ISoundService` | `SoundService` | `BrowserSoundService` | Sounds synthesized by `SoundWaves` for a move, a pass, a win and a loss (chapter 15) |

In the desktop app, `BookLoader` (static) picks the book file at start-up, and `AppPaths` (static) holds all file locations. The web app keeps the settings and the learned book in the browser's local storage instead. Its existing `stello.appearance` entry remains the authority at startup for compatibility: `Home` loads it into `MainViewModel.Appearance`, and menu changes update both that entry and `AppSettings`. The desktop stores the same model in `settings.json`.

The WPF [SoundService](../Stello.Net/Stello.Net/Services/SoundService.cs) queues generated WAVs and plays them in order with `SoundPlayer` on a background task. Turning Sound off discards pending sounds; a sound already playing can finish. Playback errors are traced and shown in a dialog rather than silently ignored. The app owns and disposes the service at shutdown.

### Files

| File (`AppPaths`) | Location | Written |
|---|---|---|
| `SettingsFile` | `%AppData%\Stello\settings.json` | When a game, appearance or sound setting, the analysis panel or the window position changes |
| `UserBookFile` | `%AppData%\Stello\OPENING` | After book learning and after Add Game to Book |
| `SelfPlayLogFile` | `%AppData%\Stello\SELFPLAY` | One line per self-play game |
| `DefaultBookFile` | `Data\OPENING` next to the program | Never; it is the shipped master book |

Settings and the book are written to a temporary file first and then renamed over the old file, so a crash cannot leave half a file. Nothing depends on the current directory. Both book files are in the binary book format (chapter 10); a user book in the C++ format is still read, and is written in the binary format the next time it is saved.

### What the builds put in the apps

| Data | Source in the repository | How it gets into the apps |
|---|---|---|
| The search engine (chapters 03–09) | [Stello.Cpp](../Stello.Cpp) (`stello_core`, `src/ffi`, `src/wasm`) | Built during the .NET build (next section): CMake + Ninja + Clang build the native library `stello_engine.dll` / `libstello_engine.so` next to the desktop app, the tools and the tests; CMake + Ninja + Emscripten build two WebAssembly packages in the web app: the single-threaded one in `wwwroot/engine/` and the threaded `-pthread` one in `wwwroot/engine-mt/` ([Threads in the browser](#threads-in-the-browser)). None of them is committed |
| The evaluation weights (chapter 04) | [Stello.Net/Book/stello-eval.bin](../Stello.Net/Book/stello-eval.bin) | CMake embeds it at build time (`cmake/embed_eval.cmake`) and `eval/gzip.cpp` unpacks it in [`weights.cpp`](../Stello.Cpp/src/eval/weights.cpp), so the native library and the WebAssembly module carry it, with no file to load. The C# evaluation in `Stello.Engine` is not embedded; the trainer and the benchmark tool, which use it, copy the file to their `Data` folder |
| The opening book (chapter 10) | [Stello.Net/Book/opening-book.bin](../Stello.Net/Book/opening-book.bin), built by the book tool (chapter 12) | `Stello.Net.csproj` links it as `Data\OPENING`, copied next to the program. `Stello.Web.csproj` copies it to `wwwroot/data/OPENING.bin` before every build (target `CopyOpeningBook`; the copy is git-ignored), because the development server does not serve linked files |
| This documentation | `docs/**` | `Stello.Web.csproj` copies it to `wwwroot/content/docs/` (target `CopyDocs`), where the web app's Docs pages show it (Help menu, chapter 15) |
| The picture in the About box | `Stello.Net/Images/2026 Claus Pedersen.jpg` | The WPF app has it as a WPF resource (`Images\ClausPedersen.jpg`); the web build copies it to `wwwroot/images/claus-pedersen.jpg` (target `CopyAboutPicture`, git-ignored) |

The web app's .NET code (the view models, the book, the game record) is published with ahead-of-time compilation to WebAssembly (`RunAOTCompilation` in Release, which needs the `wasm-tools` workload). The search does not run in .NET there: it runs in the Emscripten C++ WebAssembly module.

### How each app gets the engine

| | Desktop app, tools and tests | Web app |
|---|---|---|
| Library / module | `stello_engine` (desktop): [Stello.Cpp/src/ffi/stello_ffi.cpp](../Stello.Cpp/src/ffi/stello_ffi.cpp) | `stello_wasm` (web): standalone [Emscripten](18-references.md#evolution-13-stello-40-the-engine-in-c) WebAssembly modules (`src/wasm` + `stello_wasm.js`) |
| MSBuild target | `BuildStelloNative` in [Stello.Engine.csproj](../Stello.Net/Stello.Engine/Stello.Engine.csproj), before every build of `Stello.Engine` | `BuildStelloWasm` in [Stello.Web.csproj](../Stello.Net/Stello.Web/Stello.Web.csproj), before every build of the web app, then `BuildStelloWasmThreads` ([line 121](../Stello.Net/Stello.Web/Stello.Web.csproj#L121)) for the threaded package |
| What CMake builds | [`build_ffi.cmd`](../Stello.Cpp/cmake/build_ffi.cmd) (or Clang + `lld` on POSIX) builds `stello_engine` with `-O3 -flto -DNDEBUG`, `STELLO_ABORT_EXCEPTIONS=ON`, and static CRT (`/MT`) into `Stello.Cpp/build/<os>-ffi` (`windows-ffi`, `linux-ffi`, `macos-ffi`: each OS has its own folder) | [`build_wasm.cmd`](../Stello.Cpp/cmake/build_wasm.cmd) / [`build_wasm.sh`](../Stello.Cpp/cmake/build_wasm.sh) runs `emcmake cmake` + `ninja` (`-O3 -flto -fwasm-exceptions -sSTANDALONE_WASM=1 --no-entry`) into `build/wasm-st` and stages `stello_wasm_bg.wasm` + `stello_wasm.js` into `wwwroot/engine/` (git-ignored). The threaded build compiles the same sources with `-pthread` and `INITIAL_MEMORY=32MB` (`build/wasm-mt` -> `wwwroot/engine-mt/`, git-ignored) |
| When | Only when a C++ source, CMake script or `stello-eval.bin` is newer than the library (`StelloCppSource`) | The same (`StelloWasmSource`), for each package |
| Where it goes | The library is a `None` item of `Stello.Engine`, so it is copied to the output of every project that references it: the WPF app, the tools and the tests. The web app removes it from its output and its publish (`RemoveStelloNativeEngine`) | Both packages are content of the web app (`IncludeStelloWasm`). The worker loads one of them: `engine/` or `engine-mt/` |
| How it is loaded | `[LibraryImport("stello_engine")]` in [Native/StelloNative.cs](../Stello.Net/Stello.Engine/Native/StelloNative.cs), from the application's folder, at the first search. `EnsureLoaded` checks once that the library has ABI version 3 ([`AbiVersion`](../Stello.Net/Stello.Engine/Native/StelloNative.cs#L17)) and explains a missing library or another version | `engine-worker.js` imports `stello_wasm.js` and calls `default()` (`initWasm`) then `init` |
| Threads | The library starts its own threads (`std::thread`) at the first search with more than 1 thread ([chapter 06](06-midgame-search.md#the-thread-pool)) | The threaded package gets its threads from Web Workers that the engine worker starts ([Threads in the browser](#threads-in-the-browser)) |
| Switched off with | `-p:StelloNativeEngine=false` (a build that never searches; the web app's publish uses it) | `-p:StelloWasmEngine=false` (a check of the C# code without Emscripten); `-p:StelloWasmThreads=false` builds only the single-threaded package |

The toolchains:

- **For the desktop app on Windows:** LLVM (`clang++`, `llvm-ar`, `lld-link`, on `PATH`, in `C:\Program Files\LLVM\bin`, or via `StelloLlvmBin`) and Visual Studio C++ build tools (`vcvars64.bat`, providing CMake, Ninja, and the Windows SDK). The DLL links the C runtime statically (`/MT` via `CMAKE_MSVC_RUNTIME_LIBRARY` in `Stello.Cpp/CMakeLists.txt`), so the app needs no Visual C++ redistributable. On Linux/macOS, `Stello.Engine.csproj` requires `cmake`, `ninja`, `clang++` (and `lld`/`llvm-ar` on Linux). No Rust toolchain is needed for normal builds; `Stello.Rust` is only built when updating the preserved `engine=stello-v3` library.
- **For the web app (single- and multi-threaded):** the [Emscripten SDK](18-references.md#evolution-13-stello-40-the-engine-in-c) (`emsdk`: `emcmake` / `em++`, via `PATH`, `STELLO_EMSDK` / `StelloEmsdk`, `EMSDK`, or `%USERPROFILE%\emsdk`), plus CMake and Ninja. Because both `engine/` and `engine-mt/` compile from standard C++20 with Clang/Emscripten `-pthread` and `-msimd128`, no Rust compiler, nightly toolchain or `wasm-bindgen-cli` binary is needed. The property `StelloWasmThreads` decides what happens for the threaded build if Emscripten is unavailable:

  | `StelloWasmThreads` | Without Emscripten | Used by |
  |---|---|---|
  | `auto` (the default) | A warning after exit code 2; `wwwroot/engine-mt` is removed if missing so C#-only fallback or partial local setups stay explicit | Local builds |
  | `required` | An error | The deploy workflow |
  | `false` | The threaded package is not built, and nothing is checked | Builds that only need single-threaded WASM |

- **The deploy workflow**, [azure-static-web-apps.yml](../.github/workflows/azure-static-web-apps.yml), installs Ninja (`ninja-build`, [line 44](../.github/workflows/azure-static-web-apps.yml#L44)) and Emscripten SDK `7.0.0` via `emscripten-core/setup-emsdk@v15` ([lines 46–49](../.github/workflows/azure-static-web-apps.yml#L46-L49)), pins `.NET 10` via [global.json](../global.json), and publishes with `-p:StelloNativeEngine=false -p:StelloWasmThreads=required` ([line 54](../.github/workflows/azure-static-web-apps.yml#L54)), so the live site always has both packages.

### ISA containment, CMake presets & large memory pages (Stello 7.0)

`Stello.Cpp/CMakeLists.txt` (`project(StelloCpp VERSION 7.0.0 LANGUAGES CXX)`) enforces strict baseline/ISA separation across **5 CMake presets** (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized`):

- **`stello_core_base` / `stello_core_isa` `OBJECT` libraries:** baseline objects always precede ISA-specialized objects (`patterns_bmi2.cpp`, `search_v3.cpp`, `search_v4.cpp`) so baseline COMDATs win on `lld-link`, `link.exe`, and `ld.lld`. MSVC `/GL` is applied strictly per-target to baseline code so `/LTCG` never inlines AVX-512/AVX2 callees into baseline CPUID dispatchers. `STELLO_EMIT_MAP=ON` emits `.map` files for post-link verification, and `advapi32` is linked on Windows for large pages.
- **`5` CTest targets:** `stello_tests`, `stello_cli_version`, `stello_cli_microbench`, **`stello_isa_checker`**, and **`stello_isa_containment`** (running [check_isa_containment.py](../Stello.Cpp/cmake/check_isa_containment.py) to verify `zmm = 0`, `0` AVX-512 leaks, `0` AVX/AVX2/BMI leaks, and `0` illegal cross-tier call edges).
- **Windows `2 MiB` large memory pages:** [large_pages.cpp](../Stello.Cpp/src/core/large_pages.cpp) allocates the transposition table with `MEM_LARGE_PAGES` when the account holds `SeLockMemoryPrivilege` (granted once via [enable-large-pages.ps1](../Stello.Net/tools/enable-large-pages.ps1)), silently falling back otherwise (`STELLO_LARGE_PAGES=off` or `0` disables it). Exposed through the C ABI as **`stello_engine_large_pages`** (`StelloNative.LargePages`, `SearchEngine.UsesLargePages` / `GetsLargePages`).

## Algorithm

### The game loop

`Start()` runs `RunAsync` and keeps its task in `Idle`. The loop refreshes the board, and then, depending on the position:

```mermaid
stateDiagram-v2
    [*] --> Next
    state Next <<choice>>
    Next --> GameOver: game is over
    Next --> Pass: side to move has no legal move
    Next --> HumanToMove: human to move
    Next --> Thinking: computer to move
    Pass --> Next: Game.Pass, automatic
    HumanToMove --> Next: click on a legal square
    Thinking --> Next: move played
    HumanToMove --> Next: New Game, Open, Back, Forward, Switch Sides, game mode
    Thinking --> Next: New Game, Open, game mode, after the search is cancelled
    GameOver --> Next: New Game, Open, Back (not after a loss on time)
    HumanToMove --> Learning: Evaluate Book, Self-play
    Thinking --> Learning: Evaluate Book, Self-play
    GameOver --> Learning: Evaluate Book, Self-play
    Learning --> Next: finished, stopped or failed
    HumanToMove: Human to move
    Thinking: Computer thinking
    GameOver: Game over
    Learning: Book learning
```

- **Pass** is never a command: when the side to move has no legal move, the loop passes for it and says so in the status panel; the notice stays until the human's next turn ("You had no legal move and passed.", "The computer had no legal move and passed.", or "Black had no legal move and passed." with two players).
- **Thinking** is `ComputerMoveAsync`: it asks the engine host for a move (`ChooseMoveAsync`, which runs `ComputerPlayer.ChooseMove` in the background) and plays the result. In CvC, the loop immediately searches for the next side after each move. A move that took less than 250 ms (`ComputerDelayMs`, for example a book move) is played 250 ms after the search started, so instant CvC games can be watched; Move Now skips the wait. If the search is cancelled, it plays nothing and the loop ends with "Stopped."; the command that cancelled it then starts a new loop.
- Every command that changes the game (New Game, Open, Back, Forward, Switch Sides, a new game mode, Add Game to Book, Evaluate Book, Self-play) first calls `StopAsync`, which cancels the search and waits for `Idle`. Then it changes the game and calls `Start()` again. So there is never more than one loop, and the game is never changed while the engine reads it.
- Against the computer, Back goes back to the previous position where the human is to move, skipping the computer's moves and passes, and Forward goes to the next such position or to the end; with two players they move one ply. Switch Sides gives the human the other colour, so the computer moves at once. After Open the human plays the side to move (except with two players). New Game and a new game mode ask "Abandon current match and start a new game?" while a game is under way.

### Which commands are enabled

| Command | Human to move | Computer thinking | Game over | Book learning |
|---|---|---|---|---|
| Click on a square | Plays it if legal, otherwise beeps | Beeps | Beeps | Beeps |
| New Game, Open | Yes | Yes, stops the search first | Yes | No |
| Switch Sides | Yes, against the computer | Yes in CvC; cancels the search and switches to human-vs-computer | No | No |
| Back / Forward | If there is a move to go back / forward to | Back in CvC cancels the search and undoes one move; Forward is disabled | The same as for the human, except after a loss on time (disabled) | No |
| Move Now | No | Yes | No | No |
| Settings | Yes | Yes; the new settings count from the next computer move | Yes | No |
| Game mode (web Game menu) | Yes | Yes, stops the search first | Yes | – (no learning in the web app) |
| Save, Save As | Yes | Yes | Yes | Yes |
| Add Game to Book | Yes (at least two moves) | Yes, stops the search first | Yes | No |
| Evaluate Book, Self-play | Yes | Yes, stops the search first | Yes | No |
| Stop Learning | No | No | No | Yes |
| Analysis, About, Exit | Yes | Yes | Yes | Yes |

An asynchronous command is also disabled while it runs, for example while New Game waits for the search to stop (the MVVM Toolkit default). Exit cancels the search and learning without waiting (`Stop`). Outside CvC, Back and Forward are not enabled while the computer thinks; in CvC, Back cancels the current search and undoes one move. Move Now still plays the current best move and continues the CvC loop.

### Threading

The engine is synchronous (chapter 01). The desktop host, `LocalEngineHost`, runs it with `Task.Run`, and the view model awaits the task on the UI thread:

- **Progress.** `ComputerMoveAsync` creates a `Progress<SearchInfo>` on the UI thread. In both apps, the analysis panel is updated on that thread. A report can be handled after its search has ended, so the callback checks the search id, whether the search has completed, and whether the computer is still thinking. The final result closes the progress callback before updating the panel, so a late report cannot replace it.
- **Result.** After `await`, the code is back on the UI thread: it sets the computer's clock to its value at the start of the search minus the search time (so the time is charged once), shows the result in the analysis panel and plays the move.
- **Stopping.** Move Now and cancel are the two tokens of chapter 09. This sequence shows New Game while the computer thinks (after the confirmation):

```mermaid
sequenceDiagram
    actor User
    participant VM as MainViewModel (UI thread)
    participant Task as ChooseMove (background task)
    User->>VM: New Game (Ctrl+N)
    VM->>VM: StopAsync calls _cancel.Cancel()
    Note over Task: at the next 1024-node check
    Task-->>VM: OperationCanceledException
    VM->>VM: ComputerMoveAsync returns false, the loop ends, Idle completes
    VM->>VM: a new Game, reset the clock and the BookTracker
    VM->>VM: Start() runs a new game loop
```

- **Book learning** (chapter 11) runs the same way in `LearnAsync`: `StopAsync`, then `IsLearning = true` (which disables the game commands), then `IEngineHost.LearnAsync`, which runs the learning job on `Task.Run` with its own `SearchEngine` and reports a `Progress<BookLearningProgress>` to the status panel. The book is shared with the game's `ComputerPlayer`, which is safe because the game loop does not run while learning runs. When the job ends (finished, stopped or failed), the book is saved, the `BookTracker` is reset, a summary is shown, and the game loop starts again.

### Search threads

The background task above is the thread the app sees. The search itself may run on more threads: the C++20 engine's own (Lazy SMP and YBWC, [chapter 06](06-midgame-search.md#threads)). How many it uses comes from the Threads setting (chapter 15) and travels with the limits of each search:

1. **The device.** `IEngineHost.Threads` is a [`ThreadCounts`](../Stello.Net/Stello.App/Models/ThreadCounts.cs): `Device`, the most the setting offers, and `Default`, what Automatic uses. On the desktop (`ThreadCounts.ForThisProcess`) these are `Environment.ProcessorCount` and one fewer (at least 1), so one thread is left for the app. In the browser (`ThreadCounts.ForBrowser`, made in [Program.cs](../Stello.Net/Stello.Web/Program.cs#L20) from `navigator.hardwareConcurrency`) both are the browser's count, because the page's own thread is not one of the engine's.
2. **The setting.** `GameSettings.ThreadsFor(counts)` ([GameSettings.cs](../Stello.Net/Stello.App/Models/GameSettings.cs#L66)) gives the device's default for Automatic (stored as 0), or the chosen number capped at the device's.
3. **The limits.** `ComputerMoveAsync` passes it to `GameSettings.ToLimits` ([MainViewModel.cs](../Stello.Net/Stello.App/ViewModels/MainViewModel.cs#L910)), which sets `SearchLimits.Threads`: an `init` property, 1 to `SearchLimits.MaxThreads` (256), default 1, checked when it is set ([SearchLimits.cs](../Stello.Net/Stello.Engine/SearchLimits.cs#L56)). The C++20 engine (and preserved Rust 3.1) reads it; the frozen Stello 1 and 2.0 engines always search with 1.
4. **The desktop.** `LocalEngineHost` → `ComputerPlayer.ChooseMove` → `SearchEngine.Search`, as for every search. The wrapper calls `stello_engine_set_threads` only when the number differs from the last one it set ([SearchEngine.cs](../Stello.Net/Stello.Engine/SearchEngine.cs#L126)). The C++20 engine starts its worker threads at the first search with more than 1 and keeps them for the next searches with the same number. In desktop book learning (`LocalEngineHost.Learn`), `EvaluatePositionsInParallel` runs `Max(1, ProcessorCount / 2)` single-threaded engines concurrently (1 thread *per position*), while `SelfPlay` passes `LearningLimits()` (using the configured `Threads` for `PlayGame`).
5. **The browser.** `WebEngineHost` writes the threads into the `MoveRequest`, and the worker caps them at what its package and the device can run ([below](#threads-in-the-browser)).

The C ABI has version 3 (`kAbiVersion` in [version.hpp](../Stello.Cpp/src/core/version.hpp#L9), matching [stello-ffi](../Stello.Rust/stello-ffi/src/lib.rs)). Each version only adds functions; the earlier ones are unchanged:

| ABI version | Adds | C# |
|---|---|---|
| 1 | The engine, the signals and the search (phase 2) | `StelloNative`'s first functions |
| 2 | `stello_engine_set_threads(engine, threads)`: 1–256, else `STELLO_INVALID_ARGUMENT` ([line 205](../Stello.Cpp/src/ffi/stello_ffi.cpp#L205)) | `SetThreads`, called from `Search` when `SearchLimits.Threads` changes |
| 3 | `stello_engine_set_ybwc(engine, ybwc)` ([line 219](../Stello.Cpp/src/ffi/stello_ffi.cpp#L219)) and `stello_engine_large_pages(engine)` ([line 187](../Stello.Cpp/src/ffi/stello_ffi.cpp#L187)) | `SetYbwc` ([SearchEngine.cs](../Stello.Net/Stello.Engine/SearchEngine.cs#L226)), `LargePages` (`UsesLargePages` / `GetsLargePages`) |

The wrapper requires exactly this version ([`AbiVersion`](../Stello.Net/Stello.Engine/Native/StelloNative.cs#L17) = 3). Progress and the iteration callback still run on the thread that called `Search`, with the nodes of all threads. The unified transposition table uses 64 bytes per 4-entry cache-line bucket ([chapter 07](07-transposition-table.md)), so the wrapper tells the .NET garbage collector about $64 \times 2^{\text{hashBits}}$ bytes of native memory (`HashBytesPerSlot`, [SearchEngine.cs](../Stello.Net/Stello.Engine/SearchEngine.cs#L31)): 32 MiB at the default 19 bits (down from 64 MiB in Stello 3.0–5.0).

### The engine in the browser

WebAssembly runs the page on one thread, so a search on the page would freeze it. The web app therefore runs the search in a **Web Worker**: a small JavaScript module, `engine-worker.js`, with Stello's C++20 engine compiled to WebAssembly via Emscripten ([src/wasm](../Stello.Cpp/src/wasm/wasm_exports.cpp)). The book stays on the page. `WebEngineHost`, the `IEngineHost` on the page side, plays the book move itself (`ComputerPlayer.TryChooseBookMove`, the book step of `ChooseMove`, with the page's `BookTracker`) and sends only the searches to the worker. It talks to the worker through `engine-client.js`, with the JSON messages of `EngineProtocol`, and it shares one 4-byte `SharedArrayBuffer` with the worker for the stop signal:

```mermaid
flowchart LR
    subgraph Page["Browser tab (page thread, .NET)"]
        VM["MainViewModel"] --> Host["WebEngineHost<br/>OpeningBook, BookTracker,<br/>book moves, Add Game to Book"]
        Host --> Client["engine-client.js"]
    end
    subgraph Worker["Web Worker (JavaScript)"]
        W["engine-worker.js"] --> C["stello_wasm.js<br/>C++20 SearchEngine<br/>(Emscripten WASM)"]
    end
    Client -- "init (hash bits, threads, signal buffer),<br/>search (JSON request)" --> W
    W -- "progress, response" --> Client
    Client -. "signal: 1 = Move Now, 2 = cancel<br/>(SharedArrayBuffer)" .-> C
```

- **Starting.** `WebEngineHost` starts the worker at once (`start`, then `init` with 19 hash bits, the threads of the saved setting and the signal buffer), so the worker is usually ready before the computer's first search. The threads decide which package the worker loads ([Threads in the browser](#threads-in-the-browser)). `init` makes the engine and inflates the built-in evaluation; the worker needs no book. A request with other hash bits than the engine's makes a new engine in `search` (chapter 07), and the host resets its `BookTracker`, as the desktop app's new `ComputerPlayer` does.
- **The messages.** `search` takes the JSON of a `MoveRequest` and returns the JSON of a `MoveResponse`. C++ parses and writes it directly ([protocol.cpp](../Stello.Cpp/src/wasm/protocol.cpp)), because JavaScript's `JSON.parse` would round the 64-bit boards. The page uses `EngineProtocol.WriteRequest`, `ReadResult` and `ReadProgress`.
- **Progress.** `ProgressPoster` in [`wasm_exports.cpp`](../Stello.Cpp/src/wasm/wasm_exports.cpp#L62) posts a report at most every 100 ms, but always when the depth or the best move changes, so the page is not flooded.
- **Stopping.** The worker runs the search synchronously and reads no message until it is over, so a stop request cannot be a message. Move Now writes 1 and cancel writes 2 into the shared buffer (`signal`, with `Atomics.store`); the client clears it before each new request. The engine imports `stello_js_signal` (`host.signal()`, an `Atomics.load`) and checks it at every abort check, every 1,024 nodes (chapter 09), stopping identically to the desktop app; the worker keeps its hash tables. In Node (`v24.19.0`) and Chromium, Move Now and cancel complete within a few milliseconds on both 1 and 4 threads ([findings, phase 6](../Plans/Stello%204.0%20C++%20findings.md#phase-6-emscripten-webassembly-stelloweb-done-2026-11-09)).
- **The clock.** WebAssembly measures wall time from the browser ([`browser_clock`](../Stello.Cpp/src/wasm/wasm_exports.cpp#L51), chapter 09): `performance.timeOrigin + performance.now()`, in both packages. `performance.now()` alone counts from the start of each worker, and the threads of a search compare their time with the start of the search, which the engine worker took.
- **The fallback.** A `SharedArrayBuffer` exists only when the page is cross-origin isolated; [staticwebapp.config.json](../Stello.Net/Stello.Web/wwwroot/staticwebapp.config.json) sends the headers `Cross-Origin-Opener-Policy: same-origin` and `Cross-Origin-Embedder-Policy: require-corp` for this. If there is no buffer, if the search has not ended 300 ms after the signal, or if a Move Now result cannot be read, the host **terminates the worker** and starts a new one (`Restart`). A search that fails also gets a new worker for the next search.

```mermaid
sequenceDiagram
    actor User
    participant VM as MainViewModel
    participant Host as WebEngineHost
    participant W as Web Worker
    VM->>Host: ChooseMoveAsync(board, player, limits, ...)
    alt the book has a move
        Host-->>VM: SearchResult (ScoreKind.Book)
    else no book move
        Host->>W: search (JSON request)
        loop at most every 100 ms, and when the depth or best move changes
            W-->>Host: progress
            Host-->>VM: SearchInfo (analysis panel)
        end
        User->>VM: Move Now
        VM->>Host: the moveNowToken is cancelled
        Host->>W: signal 1 (shared buffer)
        alt the search ends within 300 ms
            W-->>Host: response: the search result
            Host-->>VM: SearchResult
        else no shared buffer, or no answer in time
            Host->>W: terminate
            Host->>Host: start a new worker
            Host-->>VM: SearchResult with the best move of the last progress report
        end
    end
```

- **Move Now** normally plays the search's own result. After a restart it plays the best move from the last progress report, or the move being searched, or the first legal move if there was no report (`EngineProtocol.MoveNowResult`). **Cancel** throws `OperationCanceledException`, as in the desktop app, whether the worker stopped or was restarted.
- A restarted worker has an empty hash table, and the host resets its `BookTracker`. The page does not wait for the worker, and it is usually ready before the computer's next move: it starts in about 90 ms ([findings, gate P3](../Plans/making-stello-3-findings.md#gate-p3-release-aot-publish-in-headless-chromium-served-with-coopcoep-and-brotli)).
- **Add Game to Book** runs on the page (`BookLearner.AddGame`, which does not search), and the changed book is saved in the browser's local storage. Evaluate Book and Self-play are only in the desktop app (`SupportsLearning` is false).

### Threads in the browser

WebAssembly has threads only when its memory is a `SharedArrayBuffer` that several Web Workers use, and only on a page that is **cross-origin isolated** (the two headers in [staticwebapp.config.json](../Stello.Net/Stello.Web/wwwroot/staticwebapp.config.json)). So the web app has two standalone Emscripten packages of `stello_wasm` (`Stello.Cpp/src/wasm`):

| | `wwwroot/engine` | `wwwroot/engine-mt` |
|---|---|---|
| Threads | 1, whatever a request asks for | Up to the request's `Threads`, capped at `navigator.hardwareConcurrency` |
| Compiler flags | `-O3 -flto -fwasm-exceptions -sSTANDALONE_WASM=1 --no-entry` | Same + `-pthread` |
| Memory | Its own, starting at 16 MiB, growing up to 2 GiB | Shared `WebAssembly.Memory` (32 MiB initial, max 2 GiB / `32,768` pages), imported by workers; per-worker C stack and TLS bootstrapped by `stello_wasm_worker_prepare` |
| `threaded()` | `false` | `true` |
| Loaded when | Otherwise, and as the fallback | `init` asks for more than 1 thread, `self.crossOriginIsolated` is true and `SharedArrayBuffer` exists |

Only the package that is used is downloaded. The two differ only in how the engine gets its threads: the threaded package gives the engine's pool ([chapter 06](06-midgame-search.md#the-thread-pool)) a `Spawner` that runs each pool thread on a Web Worker (`make_engine` in [wasm_exports.cpp](../Stello.Cpp/src/wasm/wasm_exports.cpp#L96)).

```mermaid
flowchart LR
    subgraph Page["Page thread (.NET)"]
        Host["WebEngineHost"] --> Client["engine-client.js"]
    end
    subgraph EW["Engine worker: engine-worker.js"]
        Main["The search's main thread<br/>(stello_wasm, engine-mt)"]
    end
    subgraph Pool["Pool workers: engine-pool-worker.js"]
        P1["Pool worker 1<br/>poolWorker()"]
        P2["Pool worker 2<br/>poolWorker()"]
        PN["... threads − 1 in all"]
    end
    Mem[("Shared WebAssembly memory<br/>hash tables, positions,<br/>the queue of thread bodies")]
    Client -- "init, search" --> EW
    EW -- "progress, response" --> Client
    EW -- "starts them, posts<br/>{ module, memory }" --> Pool
    Main <--> Mem
    P1 <--> Mem
    P2 <--> Mem
    PN <--> Mem
    Client -. "stop signal<br/>(SharedArrayBuffer)" .-> Main
```

- **Loading** (`load` in [engine-worker.js](../Stello.Net/Stello.Web/wwwroot/js/engine-worker.js#L37)). At `init` the worker imports `../engine-mt/stello_wasm.js`, fetches and compiles the module once (`WebAssembly.compile`) and instantiates it, which makes the shared memory. If any step fails, it prints a console warning ("The threaded engine could not be loaded; the single-threaded one plays.") and loads `../engine` instead. `init` answers `{ version, mode, threads }`: `mode` is `'threaded'` or `'single'`, and `threads` is the most the engine can use (`hardwareConcurrency`, or 1). `engine-client.js` keeps it for `info()`.
- **The pool workers** ([engine-pool-worker.js](../Stello.Net/Stello.Web/wwwroot/js/engine-pool-worker.js)). The engine worker starts them itself, as nested workers, and posts each the compiled module, the shared `WebAssembly.Memory` and the address of the glue code. Each instantiates the module synchronously on that memory (`initSync({ module, memory })`), serializes briefly on `g_boot_lock` while `stello_wasm_worker_prepare()` allocates a 1 MiB pthread stack and initializes Emscripten's TLS/pthread state, answers `'ready'` and calls `poolWorker()`, which never returns: it waits for a thread body with `Atomics.wait` (through C++ `std::condition_variable`), runs it, and waits again. A worker may block like this; the page's main thread never runs this code and never blocks.
- **How the engine gets a thread** ([threads.cpp](../Stello.Cpp/src/wasm/threads.cpp)). `web_spawner` is the engine's `Spawner`: it puts the body in a queue in the shared memory and wakes a pool worker that waits, or returns `false` if none waits; the engine's pool then simply has fewer threads. The workers of the previous pool may still be on their way back to the wait when a new pool starts, so `web_spawner` waits for one of them, but at most 200 ms (`kReturnWait`).
- **Before each search** (`prepare`, [line 134](../Stello.Net/Stello.Web/wwwroot/js/engine-worker.js#L134)). The worker caps the request's threads at `hardwareConcurrency` (at 1 in the single-threaded package) and rewrites the request if it changed them. With more than 1 it makes sure that threads − 1 pool workers exist and wait (`ensurePoolWorkers`): it starts the missing ones, waits for their `'ready'` and then, at most 2 s, until the engine counts them as idle (`idleThreads()`). A worker that cannot start leaves the search with fewer threads. The pool workers are started once and kept; the first ones already start at `init`, so the first search finds them ready.
- **Stopping.** Only the engine worker reads the page's stop signal. The other threads stop through the engine's own flags ([chapter 06](06-midgame-search.md#threads)), and the main thread also reads the signal while it waits for them, so Move Now and cancel answer within milliseconds with any number of threads (table below).
- **Changing the number of threads.** The package is chosen at `init`, so `WebEngineHost` starts a new worker when a search asks for more than 1 thread after one with 1, or the other way round ([WebEngineHost.cs](../Stello.Net/Stello.Web/Services/WebEngineHost.cs#L90)). The new worker has empty hash tables, but the host keeps its `BookTracker`. Another number above 1 needs no restart: the worker starts more pool workers if it needs them.

Measured on Stello 3.0's Release AOT publish in headless Chromium served with COOP/COEP, `hardwareConcurrency` 24 (browser engine times, [findings, gate P8](../Plans/making-stello-3-findings.md#gate-p8-local-passed)):

| Threads | FFO #40–44 (exact) | Speed-up | Midgame depth 14, 20 positions | Speed-up | Move Now / cancel |
|---:|---:|---:|---:|---:|---|
| 1 (single-threaded package) | 2.87 s | 1.00× | 1.72 s | 1.00× | 0.1–1.2 ms |
| 2 | 1.93 s | 1.49× | 1.62 s | 1.06× | ≤ 2.1 ms |
| 4 | 1.24 s | 2.31× | 1.06 s | 1.62× | ≤ 1.5 ms |
| 8 | 0.82 s | 3.50× | 0.89 s | 1.93× | ≤ 6.5 ms |
| 24 | 0.89 s | 3.22× | 0.90 s | 1.91× | ≤ 15.6 ms |

- In **Stello 7.0**, exact artifact sizes (raw / gzip-9 / brotli-11) are: `stello_engine.dll` **`10,039,808` B** (`9,535,050` / `9,415,305` for `windows-ffi`, `9,415,373` for `clang-release`), `stello-eval.bin` **`9,154,938` B** (`9,141,814` / `9,143,930`), `opening-book.bin` **`234,645` B** (`88,793` / `74,338`), single-threaded `stello_wasm_bg.wasm` **`9,532,175` B** (`9,260,697` / `9,236,780`), threaded `stello_wasm_bg.wasm` **`9,567,554` B** (`9,275,060` / `9,247,475`), and `stello_wasm.js` **`10,543` B** (`2,757` / `2,459`; [Release notes](16-release-notes.md#verification--exact-700-artifact-sizes)). Single-threaded `engine` remains the default and fallback.
- In that headless Chromium run, every fallback (no COOP/COEP, missing `engine-mt`) fell back cleanly to 1 thread; Firefox, Safari and mobile devices remain manual post-deploy checks.

### Settings and the clock

`GameSettings.ToLimits(computerTimeLeft, threads)` turns the settings into the limits for the next computer move (chapter 09), with `Threads` set to the threads of [Search threads](#search-threads):

| Mode | Setting | Range | Default | `SearchLimits` |
|---|---|---|---|---|
| `FixedDepth` | `Depth` | 1–20 plies | 8 | `FixedDepth(Depth, UseOpeningBook, HashBits)` |
| `TimePerMove` | `SecondsPerMove` | 1–60 s | 5 | `TimePerMove(SecondsPerMove, UseOpeningBook, HashBits)` |
| `TimePerGame` (default) | `MinutesPerGame` | 1–60 min | 5 | `TimePerGame(remaining, UseOpeningBook, HashBits)` |

`GameSettings` also configures engine features:
- `UseOpeningBook` (`bool`, default `true`): enables or disables opening book lookups.
- `TranspositionTableEntries` (`int`, default `1_048_576`): compatibility preference key (`65_536` to `16_777_216`) preserved across upgrades; `HashBits` is $\log_2(\text{key}) - 1$, so the default gives 19. The unified 4-way table holds $4 \times 2^{\text{HashBits}}$ shared entries ($2{,}097{,}152$ at the default 19 bits) and uses $64 \times 2^{\text{HashBits}}$ bytes: 2, 8, 32, 128 or 512 MiB (chapter 15; down from 4, 16, 64, 256 or 1,024 MB in Stello 3.0–5.0).
- `Threads` (`int`, default 0 = `AutomaticThreads`): the threads to search with; 0 means the device's default, so the same saved settings mean cores − 1 on a desktop and all of the browser's threads in a browser. `Normalize` keeps it within 0–256, and `ThreadsFor` caps a chosen number at the device's.
- When `HashBits` differs from the current engine's size, `LocalEngineHost` makes a new `ComputerPlayer` with a `SearchEngine` of the new size (and so a fresh `BookTracker`). In the browser the worker makes a new engine of the new size, and `WebEngineHost` resets its `BookTracker`.

`GameSettings.Normalize` clamps the values into these ranges, rounds the table size up to a power of two (or uses the default if it is out of range), and replaces any other mode (including `Solve`) by the default mode. It is used when the settings are loaded and when the settings dialog closes.

In timed games (`TimePerGame`):
- Both Black and White start at `MinutesPerGame`. `ResetClock` sets both back to the full time on New Game, on Open, and when settings change.
- A 250 ms heartbeat runs down the active player's clock (`_blackTimeLeft` or `_whiteTimeLeft`). While the computer thinks this is only for display: after the search, `ComputerMoveAsync` sets its clock to the value at the start of the search minus the search time, so thinking time is charged once.
- At each ply, `_timeLeftAtPly[ply]` stores the `(Black, White)` remaining times for that position. After `Undo` and `Redo`, `RestoreClock` restores both clocks to the snapshot for the destination position. Opening a saved game initializes its existing positions with the full clocks, since game files do not contain clock history.
- If the human runs out of time against the computer, a Yes/No dialog asks "You ran out of time! Do you want to continue playing?": Yes freezes the human's clock at 0:00 and sets `IsGameModified` (so `IsStatusModified` is true). No ends the game, as does the computer's clock (or either clock with two players) running out. `_lostOnTime` then makes `IsGameOver` true: the status reads "Black ran out of time. Game over, White won on time.", moves, Undo, Redo and Switch Sides are blocked, and New Game starts without asking.

### Loading the book

At start-up `App.OnStartup` loads the book with `BookLoader.Load(AppPaths.BookFiles)`, which tries the files in this order:

```mermaid
flowchart TD
    S["App.OnStartup"] --> U{"User book in AppData<br/>exists?"}
    U -- "yes" --> LU{"Can it be read?"}
    LU -- "yes" --> UseU["Use the user's book"]
    LU -- "no" --> NU["Notice: could not be read"]
    NU --> D
    U -- "no" --> D{"Shipped book Data/OPENING<br/>exists?"}
    D -- "yes" --> LD{"Can it be read?"}
    LD -- "yes" --> UseD["Use the shipped book"]
    LD -- "no" --> ND["Notice: could not be read"]
    ND --> E
    D -- "no" --> E["Empty book"]
```

"Cannot be read" means an `IOException`, `UnauthorizedAccessException` or `InvalidDataException` (a damaged file, chapter 10); the notice is "The opening book <path> could not be read.". If no file can be used at all, the notice is "No opening book was found." The notice is shown in the status panel before "Your move.". The same `OpeningBook` object goes to the `ComputerPlayer` (with a `SearchEngine` of the default size, chapter 07) and to `LocalEngineHost` for book learning, which saves it through `FileBookStore` to the user's file. The shipped book is never overwritten, so deleting `%AppData%\Stello\OPENING` goes back to the master book. The web app's `StartupBook` loads the book it saved in local storage, or else downloads the shipped `data/OPENING.bin` (notices "The saved opening book could not be read." and "No opening book was found."); `Program.cs` waits for it before the first page is shown, because the engine host and the view model need the book.

## Worked example: the clock with Back and Forward

A run of `MainViewModel` with an empty book and 1 minute per game: the human (Black) plays f5, c3 and f3, and the computer replies d6, f4 and g5. Then Back is used twice and Forward twice. The times are from a Release build on 2026-09-25 and depend on the machine.

| Step | Ply | Computer's clock | Why |
|---|---|---|---|
| Start | 0 | 1:00.000 | `MinutesPerGame` = 1 |
| f5, the computer thinks 0.778 s and plays d6 | 2 | 0:59.222 | Snapshots `[1]` = 1:00.000; `[2]` = 0:59.222 |
| c3, 0.953 s, f4 | 4 | 0:58.269 | Snapshots `[3]` = 0:59.222; `[4]` = 0:58.269 |
| f3, 0.760 s, g5 | 6 | 0:57.508 | Snapshots `[5]` = 0:58.269; `[6]` = 0:57.508 |
| Back | 4 | 0:58.269 | Restore snapshot `[4]` |
| Back | 2 | 0:59.222 | Restore snapshot `[2]` |
| Forward | 4 | 0:58.269 | Restore snapshot `[4]` |
| Forward | 6 | 0:57.508 | Restore snapshot `[6]` |

After Back, the computer gets back the time of the moves that were taken back, which is the point: it will play those positions again. Forward restores each recorded position, including the time charged for the computer's move. C++ stores the time for ply $p$ and $p + 1$ before each computer move (`timesleft` in [Kontrol.cpp](../Stello%20C++/BRAIN/Kontrol.cpp)).

## Design notes

- **One loop, stopped before every change.** Because every command that changes the game waits for `StopAsync`, the engine never sees a game that changes under it, and there is no locking. The price is that a command during a long search waits until the next 1024-node check, which is well under a millisecond (chapter 09).
- **Two tokens.** Move Now must play a move and cancel must not, so they are separate tokens instead of one token with a flag (chapter 09).
- **Old progress reports.** The search id drops reports from an earlier search after a new search starts. A per-search completion gate, synchronized with the final update, drops reports that arrive after the current result. The UI apps create `Progress<T>` on the UI thread; without a `SynchronizationContext` (for example in a console program), it calls back on the thread pool instead.
- **Services behind interfaces.** Files and dialogs are behind `IBookStore`, `ISettingsStore` and `IDialogService`, so `MainViewModelTests` run the real view model and the real engine with fakes and a temporary file.
- **Files in AppData.** C++ read and wrote `rev.cfg`, `OPENING` and `selfplay` in the current directory. The app keeps the shipped book read-only and writes only to `%AppData%\Stello`. See [Stello porting documentation.md](../Plans/Stello%20porting%20documentation.md), phases 5 and 6.
- **Two web packages instead of one.** The threaded package needs cross-origin isolation, shared linear memory (`-pthread` + 32 MiB initial), and a browser that allows nested workers with `SharedArrayBuffer`. Keeping the single-threaded standalone build as the default and the fallback means that a page or browser without cross-origin isolation still loads a smaller module and plays cleanly.
- **Our own small pool of Web Workers, not Emscripten's JS pthread proxy.** The engine already has its thread pool and `Spawner` hook (`threads.cpp`), and the single-module `stello_wasm.js` wrapper (302 lines) bootstraps worker C stacks and TLS directly without pulling in Emscripten's heavyweight JS runtime or Rust nightly. Because `engine-worker.js` starts nested pool workers asynchronously before searching, `web_spawner` only waits on existing workers returning from a previous scope (`kReturnWait`).
- **Kept C++ behaviour.** Back re-enables the book (`BookTracker.Reset`), the human continues with the side to move after Open, and the clock is restored as with C++ `timesleft[]`, including the side effect in the worked example.

## Where in the code

| File | Main members |
|---|---|
| [MainViewModel.cs](../Stello.Net/Stello.App/ViewModels/MainViewModel.cs) | `Start`, `RunAsync`, `ComputerMoveAsync`, `WaitForNaturalDelayAsync`, `StopAsync`, `Stop`, `Play`, `NewGame`, `Open`, `Undo`, `Redo`, `SwitchSides`, `SetGameMode`, `MoveNow`, `EditSettings`, `ResetClock`, `RestoreClock`, `HandleTimeoutAsync`, `LearnAsync` |
| [LocalEngineHost.cs](../Stello.Net/Stello.App/Services/LocalEngineHost.cs) | `ChooseMoveAsync`, `ResetBookTracker`, `AddGameToBookAsync`, `LearnAsync`, `CreateLearner` |
| [WebEngineHost.cs](../Stello.Net/Stello.Web/Services/WebEngineHost.cs) | `ChooseMoveAsync` (the book move with `TryChooseBookMove`; a new worker between 1 and more threads; Move Now and cancel: the signal, then `Restart`), `Threads`, `StartAsync`, `Restart`, `ResetBookTracker`, `AddGameToBookAsync`, `OnProgress` |
| [EngineProtocol.cs](../Stello.Net/Stello.Web/Worker/EngineProtocol.cs) | The JSON requests, results and progress reports (`MoveRequest`, `MoveResponse`, `ProgressReport`); `WriteRequest`, `ReadResult`, `ReadProgress`, `MoveNowResult` |
| [engine-worker.js](../Stello.Net/Stello.Web/wwwroot/js/engine-worker.js), [engine-client.js](../Stello.Net/Stello.Web/wwwroot/js/engine-client.js) | The worker's message loop (`init`, `search`) and its `host` (`progress`, `signal`); `load` (which package), `ensurePoolWorkers`, `prepare` (the threads of a request); the page side: `start`, `call`, `info`, `signal`, `terminate` |
| [engine-pool-worker.js](../Stello.Net/Stello.Web/wwwroot/js/engine-pool-worker.js) | A thread of the threaded package: `initSync` on the shared memory, then `poolWorker` |
| [wasm_exports.cpp](../Stello.Cpp/src/wasm/wasm_exports.cpp), [protocol.cpp](../Stello.Cpp/src/wasm/protocol.cpp), [stello_wasm.js](../Stello.Cpp/src/wasm/stello_wasm.js) | `stello_wasm_init`, `stello_wasm_search`, `stello_wasm_version`, `stello_wasm_threaded`; `HostStopSignal`, `ProgressPoster`, `browser_clock`, `make_engine` (sets the clock and, with `-pthread`, `web_spawner`), and the JS glue exposing `default`, `initSync`, `init`, `search`, `threaded`, `idleThreads`, `poolWorker` |
| [threads.cpp](../Stello.Cpp/src/wasm/threads.cpp) | The threaded package only: `web_spawner`, `kReturnWait`, `idle_threads` (`idleThreads`), `pool_worker` (`poolWorker`) |
| [SearchEngine.cs](../Stello.Net/Stello.Engine/SearchEngine.cs), [Native/StelloNative.cs](../Stello.Net/Stello.Engine/Native/StelloNative.cs) | The C# wrapper over the native library: `Search` (sets the threads when they change), `ClearHash`, `HashBytesPerSlot`; the `[LibraryImport]` functions (`SetThreads`, `SetYbwc`), `AbiVersion`, `EnsureLoaded`, `EngineHandle`, `SignalsHandle` |
| [SearchLimits.cs](../Stello.Net/Stello.Engine/SearchLimits.cs), [SearchOptions.cs](../Stello.Net/Stello.Engine/Search/SearchOptions.cs) | `Threads`, `MaxThreads`; `Ybwc` |
| [stello_ffi.hpp](../Stello.Cpp/src/ffi/stello_ffi.hpp), [stello_ffi.cpp](../Stello.Cpp/src/ffi/stello_ffi.cpp) | The C ABI: `stello_engine_create`, `stello_engine_search`, `stello_engine_clear_hash`, `stello_engine_set_threads`, `stello_engine_set_ybwc`, `stello_signals_create`, `stello_signals_cancel`, `stello_signals_move_now`, `stello_version`, `stello_abi_version`, `kAbiVersion` |
| [StartupBook.cs](../Stello.Net/Stello.Web/Services/StartupBook.cs), [Program.cs](../Stello.Net/Stello.Web/Program.cs) | Loading the web app's book; wiring the web app's services, with the browser's `ThreadCounts` and the worker's first threads |
| [staticwebapp.config.json](../Stello.Net/Stello.Web/wwwroot/staticwebapp.config.json) | The cross-origin isolation headers |
| [AnalysisViewModel.cs](../Stello.Net/Stello.App/ViewModels/AnalysisViewModel.cs) | `Update`, `FormatScore` |
| [GameSettings.cs](../Stello.Net/Stello.App/Models/GameSettings.cs), [ThreadCounts.cs](../Stello.Net/Stello.App/Models/ThreadCounts.cs) | `Default`, `Normalize`, `ToLimits`, `GameTime`, `UseOpeningBook`, `TranspositionTableEntries`, `HashBits`, `Threads`, `AutomaticThreads`, `ThreadsFor`; `ThreadCounts` (`ForThisProcess`, `ForBrowser`) |
| [embed_eval.cmake](../Stello.Cpp/cmake/embed_eval.cmake), [weights.cpp](../Stello.Cpp/src/eval/weights.cpp), [gzip.cpp](../Stello.Cpp/src/eval/gzip.cpp) | Build-time embedding and RFC 1951/1952 inflation of `stello-eval.bin`, `EvalWeights::built_in` |
| [Stello.Engine.csproj](../Stello.Net/Stello.Engine/Stello.Engine.csproj), [build_ffi.cmd](../Stello.Cpp/cmake/build_ffi.cmd) | The target `BuildStelloNative`, `StelloCppSource`, the properties `StelloNativeEngine`, `StelloLlvmBin`, static CRT (`/MT`) via Clang/CMake/Ninja |
| [Stello.Net.csproj](../Stello.Net/Stello.Net/Stello.Net.csproj), [Stello.Web.csproj](../Stello.Net/Stello.Web/Stello.Web.csproj), [build_wasm.cmd](../Stello.Cpp/cmake/build_wasm.cmd) | The linked book `Data\OPENING`; the targets `BuildStelloWasm`, `BuildStelloWasmThreads`, `IncludeStelloWasm`, `RemoveStelloNativeEngine`, `CopyOpeningBook`, `CopyDocs`, `CopyAboutPicture`, the properties `StelloWasmEngine`, `StelloWasmThreads`, `StelloEmsdk` |
| [Stello.Cpp/CMakeLists.txt](../Stello.Cpp/CMakeLists.txt), [azure-static-web-apps.yml](../.github/workflows/azure-static-web-apps.yml) | `-O3 -flto`, `STELLO_ABORT_EXCEPTIONS=ON`, `stello_engine`, `stello_wasm` (`-pthread`, `-fwasm-exceptions`); the deploy workflow's Ninja and `emsdk 7.0.0` steps |
| [AppSettings.cs](../Stello.Net/Stello.App/Models/AppSettings.cs) | `AppSettings`, `WindowPlacement` |
| [Appearance.cs](../Stello.Net/Stello.App/Models/Appearance.cs) | `Appearance`, `BoardStyle`, shared by the WPF settings file and the web appearance store |
| [SoundWaves.cs](../Stello.Net/Stello.App/Services/SoundWaves.cs) | `Create`: the sounds as 16-bit PCM WAV bytes |
| [BookLoader.cs](../Stello.Net/Stello.Net/Services/BookLoader.cs) | `Load` |
| [AppPaths.cs](../Stello.Net/Stello.Net/Services/AppPaths.cs) | `DataDirectory`, `SettingsFile`, `UserBookFile`, `SelfPlayLogFile`, `DefaultBookFile`, `BookFiles` |
| [FileBookStore.cs](../Stello.Net/Stello.Net/Services/FileBookStore.cs) | `Save`, `AppendSelfPlayLog` |
| [JsonSettingsStore.cs](../Stello.Net/Stello.Net/Services/JsonSettingsStore.cs) | `Load`, `Save` |
| [Home.razor](../Stello.Net/Stello.Web/Pages/Home.razor) | Web page built from the shared GameShell components: menus, scoreboard, quick actions, mobile drawer (chapter 15) |
| [App.xaml.cs](../Stello.Net/Stello.Net/App.xaml.cs) | `OnStartup`: wiring the book, engine, services and view model |
| [MainWindow.xaml.cs](../Stello.Net/Stello.Net/MainWindow.xaml.cs) | `OnClosing`: stop and save the window position |
| C++: [MainFrm.cpp](../Stello%20C++/MainFrm.cpp), [Kontrol.cpp](../Stello%20C++/BRAIN/Kontrol.cpp) | `OnTilbage`, `OnFrem` and the other menu handlers; `getcomputer` (stores `timesleft`) |

## Tests

- [MainViewModelTests.cs](../Stello.Net/Stello.Net.Tests/MainViewModelTests.cs):
  - the start position and the start-up notice;
  - the computer replies; an instant reply waits for the 250 ms delay, a slow one does not, and Move Now skips it; an illegal click and a click while thinking beep;
  - Back and Forward move between the human's turns; Switch Sides makes the computer move at once;
  - Move Now and New Game stop the search;
  - saving and opening a game, the side to move after Open, a damaged file, an automatic pass after Open, a finished game;
  - the settings change the clock, cancelling keeps them, the clock runs down in `TimePerGame` mode, the computer's thinking time is charged once, and the natural delay is not charged;
  - Back and Forward restore both clocks to the destination ply, including Redo of a computer move and Undo in a two-human timed game;
  - a timeout: declining to continue ends the game, continuing keeps it going, the computer's timeout ends it without asking, and New Game after a timeout starts without confirmation;
  - the pass notice in the status line, the two-player and CvC game-over text, and the move count ("N moves");
  - CvC plays both sides, the active side's clock runs and times out without a human prompt, Switch Sides and New Game stop safely, Undo cancels the search, and Save writes a valid game record;
  - settings, the analysis panel and the window position are saved, and a save failure is shown;
  - the book commands (chapter 11).
- [SettingsAndBookTests.cs](../Stello.Net/Stello.Net.Tests/SettingsAndBookTests.cs): `JsonSettingsStore` (defaults, round trip, damaged file, values kept in range, write failure) and `BookLoader` (missing files skipped, fallback from a damaged user book, no book).
- [ViewModelTests.cs](../Stello.Net/Stello.Net.Tests/ViewModelTests.cs): how scores are shown, `SettingsViewModel`, and `GameSettings.ToLimits` for each mode.
- [NewGuiFeaturesTests.cs](../Stello.Net/Stello.Net.Tests/NewGuiFeaturesTests.cs): the move history and the sounds, Back and Switch Sides mark the game modified and New Game clears it, `SetGameMode`, the clock texts, the book and table settings of `SettingsViewModel`, and `ComputerPlayer` without the book when `UseOpeningBook` is off.

- [NativeEngineTests.cs](../Stello.Net/Stello.Engine.Tests/NativeEngineTests.cs): the C# wrapper over the native library (`stello_version()` = **`70000`**, `AbiVersion` = `3`), its options and callbacks, stop signals, threads, and `LargePages_AreNeverUsedForSmallTables_AndTheTrialEngineAgrees`. It checks the default equality cutoff and that one-thread searches are unchanged after threaded searches.
- [ffi_tests.cpp](../Stello.Cpp/tests/ffi_tests.cpp) (in `ctest`): checks the version and ABI, invalid engine pointers, thread counts and the YBWC setting; searches with the threads set finish.
- [engine.test.mjs](../Stello.Cpp/tests/wasm/engine.test.mjs): Node tests of the single-threaded WebAssembly package (`7.0.0`, asserting `/^7\.\d+\.\d+$/`), including current-engine signatures node for node, progress, time limits, stop signals and rejected requests. The C++ tests in [wasm_protocol_tests.cpp](../Stello.Cpp/tests/wasm_protocol_tests.cpp) check the JSON serialization and validation.
- [engine-mt.test.mjs](../Stello.Cpp/tests/wasm/engine-mt.test.mjs): Node tests of the threaded package, skipped if it was not built. With 1 thread it checks the current-engine signatures node for node; with 4 threads FFO #40–44 are solved exactly, midgame moves are legal, and Move Now and cancel answer at once.
- [WebHostTests.cs](../Stello.Net/Stello.Net.Tests/WebHostTests.cs): unit tests for `WebEngineHost` (stale progress IDs, immediate cancellation during Move Now grace window), `LocalStorageBookStore`, `BrowserDialogService`, `BrowserGameFileService`, and `EngineProtocol`.
- [NewGuiFeaturesTests.cs](../Stello.Net/Stello.Net.Tests/NewGuiFeaturesTests.cs) also checks `ThreadCounts` (the desktop keeps one thread for the app, the browser uses all) and `ThreadsFor` (chapter 15).

Stello 7.0 verified both `-msimd128` Emscripten packages in Node (`engine.test.mjs` + `engine-mt.test.mjs`, **`20/20`** passing) and all `5/5` CTest targets (incl. `stello_isa_checker` & `stello_isa_containment`). Live browser checks remain manual after deploy.

## Further reading

- [Introduction to the MVVM Toolkit – Microsoft Learn](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/): the library behind `ObservableObject`, `[ObservableProperty]` and the commands.
- [RelayCommand attribute – Microsoft Learn](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/generators/relaycommand): generated commands, `CanExecute`, `NotifyCanExecuteChangedFor`, and why an async command is disabled while it runs.
- [Progress&lt;T&gt; class – Microsoft Learn](https://learn.microsoft.com/dotnet/api/system.progress-1): callbacks run on the `SynchronizationContext` captured when the object is created, or on the thread pool if there is none.
- [SharedArrayBuffer and cross-origin isolation – MDN](https://developer.mozilla.org/docs/Web/JavaScript/Reference/Global_Objects/SharedArrayBuffer#security_requirements): why shared memory needs the COOP and COEP headers.
- [Atomics.wait – MDN](https://developer.mozilla.org/docs/Web/JavaScript/Reference/Global_Objects/Atomics/wait): blocking is allowed in workers but not on the page's main thread.
- [The threads proposal for WebAssembly](https://github.com/WebAssembly/threads): shared memory, atomics, `memory.atomic.wait` and `notify`.
- [References](18-references.md#evolution-11-phases-59-threads) for the parallel search ([evolution 11](stello-evolution/11-phases-5-9-threads.md)), [References](18-references.md#evolution-13-stello-40-the-engine-in-c) for CMake/Emscripten ([evolution 13](stello-evolution/13-stello-4-0-the-engine-in-cpp.md)), [evolution 14](stello-evolution/14-stello-5-0-speed-threads-search-and-book.md) for Stello 5.0, [evolution 15](stello-evolution/15-stello-6-0-bugs-speed-threads-search-eval-and-book.md) for Stello 6.0, and [evolution 16](stello-evolution/16-stello-7-0-speed-search-eval-ggs-book-and-matches.md) for Stello 7.0.
- [Cancellation in managed threads – Microsoft Learn](https://learn.microsoft.com/dotnet/standard/threading/cancellation-in-managed-threads): the cooperative cancellation model with `CancellationTokenSource` and `OperationCanceledException`.

---

Previous: [13 Game record](13-game-record.md) · Next: [15 GUI and settings](15-gui-and-settings.md)
