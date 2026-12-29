# 01 – Overview

[Back to the index](README.md)

This chapter shows the big picture: the projects, the main types, and what happens when the computer makes one move. The later chapters go into each part.

## The projects

The solution [Stello.Net.slnx](../Stello.Net/Stello.Net.slnx) has sixteen .NET projects. Since Stello 4.0 the search core is written in C++20 in [Stello.Cpp](../Stello.Cpp), which the .NET builds compile natively with CMake and Clang and for the browser with Emscripten ([chapter 14](14-app-integration.md), [evolution 13](stello-evolution/13-stello-4-0-the-engine-in-cpp.md), [evolution 14](stello-evolution/14-stello-5-0-speed-threads-search-and-book.md), [evolution 15](stello-evolution/15-stello-6-0-bugs-speed-threads-search-eval-and-book.md), [evolution 16](stello-evolution/16-stello-7-0-speed-search-eval-ggs-book-and-matches.md)); the earlier Rust workspace [Stello.Rust](../Stello.Rust) (`engine=stello-v3`) and preserved C++ libraries (`engine=stello-v4`, `engine=stello-v5`, `engine=stello-v6`) remain testable side by side. Chapters 02–09 describe the current Stello 7.0 engine. The arrows show which project uses which; the apps and the test projects also use the engine's types directly. The projects for comparing engines (the frozen Stello 1 and Stello 2.0, the preserved Rust 3.1 and C++ 4.0/5.0/6.0 libraries, the Egaroucid port and the port's tests) and the evaluation trainer are used only by the tools and tests, never by the apps ([evolution 03](stello-evolution/03-the-egaroucid-port.md), [evolution 05](stello-evolution/05-phases-0-2-the-evaluation.md), [evolution 10](stello-evolution/10-phases-0-4-the-engine-in-rust.md), [evolution 13](stello-evolution/13-stello-4-0-the-engine-in-cpp.md), [evolution 14](stello-evolution/14-stello-5-0-speed-threads-search-and-book.md), [evolution 15](stello-evolution/15-stello-6-0-bugs-speed-threads-search-eval-and-book.md), and [evolution 16](stello-evolution/16-stello-7-0-speed-search-eval-ggs-book-and-matches.md)).

```mermaid
flowchart LR
    Wpf["Stello.Net<br/>WPF app<br/>net10.0-windows"] --> Shared["Stello.App<br/>view models and services<br/>net10.0"]
    Web["Stello.Web<br/>Blazor WebAssembly app<br/>net10.0"] --> Shared
    GgsApp["Stello.Ggs.App<br/>WPF GGS client<br/>net10.0-windows"] --> Ggs["Stello.Ggs<br/>GGS client library<br/>net10.0"]
    Ggs --> Engine["Stello.Engine<br/>the brain's C# side<br/>net10.0"]
    GgsTests["Stello.Ggs.Tests<br/>GGS tests"] --> Ggs
    Shared --> Engine
    Engine -- "C ABI" --> Ffi["Stello.Cpp: src/ffi<br/>native library stello_engine"]
    Web -- "Web Worker" --> Wasm["Stello.Cpp: src/wasm<br/>WebAssembly module"]
    Ffi --> Core["Stello.Cpp: stello_core<br/>the search (C++20)"]
    Wasm --> Core
    Cli["Stello.Cpp: stello-cpp<br/>parity and speed runs"] --> Core
    AppTests["Stello.Net.Tests<br/>view-model tests"] --> Wpf
    AppTests --> Web
    AppTests --> Shared
    EngineTests["Stello.Engine.Tests<br/>engine tests"] --> Engine
    Tool["Stello.BookTool<br/>book tool<br/>net10.0"] --> Engine
    Bench["Stello.Benchmark<br/>matches and benchmarks<br/>net10.0"] --> Engine
    V1["Stello.Engine.V1<br/>Stello 1, frozen<br/>net10.0"] --> Engine
    V2["Stello.Engine.V2<br/>Stello 2.0, frozen<br/>net10.0"] --> Engine
    Bench --> V1
    Bench --> V2
    Bench -. "engine=stello-v3" .-> RustV3["Stello.Rust: stello_engine_v3<br/>Stello 3.1, preserved (Rust)"]
    Bench -. "engine=stello-v4/v5/v6" .-> CppRefs["Stello.Cpp/ref<br/>preserved C++ engines"]
    EngineTests --> V2
    Bench --> Egaroucid["Egaroucid.Engine<br/>C# port of Egaroucid<br/>net10.0"]
    EngineTests --> V1
    Trainer["Stello.Trainer<br/>evaluation trainer<br/>net10.0"] --> Engine
    Trainer --> V1
    Trainer --> Egaroucid
    EgaroucidTests["Egaroucid.Engine.Tests<br/>port tests"] --> Egaroucid
    EgaroucidTests --> Bench
    EgaroucidTests --> Trainer
    EgaroucidTests --> Engine
    Reference["tools/Egaroucid.Reference<br/>C++ reference, outside the solution"] -. "fixtures" .-> EgaroucidTests
    Text[("Stello.Net/Book/opening-book.txt<br/>master opening book")] -. "build" .-> Tool
    Tool -. "build" .-> Book[("Stello.Net/Book/opening-book.bin")]
    Book -. "copied as Data/OPENING" .-> Wpf
    Book -. "copied as Data/OPENING" .-> GgsApp
    Book -. "copied as wwwroot/data/OPENING.bin" .-> Web
    Trainer -. "train" .-> Eval[("Stello.Net/Book/stello-eval.bin<br/>trained evaluation")]
    Eval -. "embed_eval.cmake" .-> Core
```

| Project | Contents |
|---|---|
| [Stello.Engine](../Stello.Net/Stello.Engine) | The C# side of Stello 7.0: rules, game record, the Format `v3` opening book (`EngineVersion = 7`, `BookDeviation`, `BookDeviationFiller`, `BookTrimmer`, `BookCalclib`, `BookExpander`, `BookFiller`, `BookPanel`, `BookExitRepair`, `BookDeviationCache`, `BookGameReader`, `BookAnalysis`), unified bottom-up deviation-aware book learning and the book tool's searches, and `SearchEngine`, a thin wrapper that calls the C++20 search through its C ABI ([Native/StelloNative.cs](../Stello.Net/Stello.Engine/Native/StelloNative.cs)). It also keeps the C# pattern + mobility evaluation (`Evaluation/`) for the trainer and the tools, and `SearchOptions`. Its build runs CMake + Clang and copies the native library to every project that references it (chapter 14). No UI code, and no dependencies outside .NET apart from that library. |
| [Stello.Cpp](../Stello.Cpp) | The C++20 engine workspace (GPL-3.0-only, version `7.0.0`, `kAbiVersion = 3`): `stello_core_base` / `stello_core_isa` (`src/core`, `src/eval`, `src/search`, `src/endgame` — board, rules, Windows `2 MiB` large memory pages via `core/large_pages.cpp`, zero-dependency RFC 1951/1952 gzip weight loader, ternary `PatternState` with centre-distance permutation and `SP01` VSIB gather folding, runtime `Portable`/`V3` AVX2+BMI2/`V4` zero-ZMM EVEX+GFNI dispatch with permanent ISA containment, recursive midgame search, `InFlightTable` ABDADA deferral, unified `end_local` selective/exact solver, unified 4-way lockless Hyatt-XOR TT, `TpgMoveState` time control, and dynamic `SplitNode` Helpful Master parallel search; chapters 03–09); `stello_engine` (`src/ffi`), the C ABI shared library that `Stello.Engine` calls; `stello_wasm` (`src/wasm`), the Emscripten `-msimd128` WebAssembly targets built twice (single-threaded and `-pthread` on shared memory); and `stello-cpp` (`src/cli`), the command-line tool for parity, `microbench`, and speed runs without .NET. |
| [Stello.Rust](../Stello.Rust) | The preserved Rust 3.1.0 workspace (GPL-3.0-only, four crates: `stello-core`, `stello-ffi`, `stello-wasm`, `stello-cli`). Kept as the 3.1 reference, testable side by side through `stello_engine_v3` (`engine=stello-v3`). |
| [Stello.App](../Stello.Net/Stello.App) | The view models ([CommunityToolkit.Mvvm](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/)), the settings, and the interfaces for the engine host, dialogs, files and storage, shared by both apps (chapters 14 and 15). |
| [Stello.Net](../Stello.Net/Stello.Net) | The WPF desktop app: windows, dialogs, and files in `%AppData%\Stello`. It runs the engine on a background task. |
| [Stello.Web](../Stello.Net/Stello.Web) | The web app (Blazor WebAssembly): the same game in the browser. It plays the book moves on the page and runs the search, the C++20 engine compiled to WebAssembly with Emscripten, in a Web Worker; with more than 1 thread, the engine's other threads are more Web Workers on the same memory. Its menus, panels, dialogs and documentation viewer come from the shared [GameShell](https://github.com/cjp-dev/GameShell) library, a git submodule in `external/GameShell` (clone with `--recurse-submodules`). |
| [Stello.Ggs](../Stello.Net/Stello.Ggs) | UI-free Generic Game Server (GGS) client library (`net10.0`, referencing `Stello.Engine`): connection, protocol parsing, match clocks, tournaments, challenges, saved opponents, GGF archiving, rating/evaluation tracking, and deviation-aware post-game book learning. |
| [Stello.Ggs.App](../Stello.Net/Stello.Ggs.App) | Standalone dark-themed WPF desktop client (`StelloGGS.exe`, `net10.0-windows`, referencing `Stello.Ggs`) for online play on GGS (`skatgame.net:5000`); copies `opening-book.bin` as `Data\OPENING` ([user guide](../Stello.Net/Stello.Ggs.App/README.md)). |
| [Stello.Ggs.Tests](../Stello.Net/Stello.Ggs.Tests) | xUnit tests (`net10.0`) covering `Stello.Ggs` and linked `Stello.Ggs.App` ViewModels (`339` tests). |
| [Stello.Engine.Tests](../Stello.Net/Stello.Engine.Tests) | xUnit tests of the engine: perft, patterns and folded weights, search and endgame solver (FFO positions) through the wrapper, the wrapper itself, Format `v3` book, deviation-aware book learning, book tooling, the benchmark positions, strict current-engine signatures, and the evaluation and recorded searches of the frozen Stello 1 and 2.0 engines. C++ has its own `ctest` suite (`5/5` targets across 5 CMake presets, incl. `stello_isa_containment`), and WASM has its Node suite (`node --test`). |
| [Stello.Net.Tests](../Stello.Net/Stello.Net.Tests) | xUnit tests of the view models and web host (`WebHostTests.cs`), with fake dialogs, settings and book storage. |
| [Stello.BookTool](../Stello.Net/tools/Stello.BookTool) | Console tool for the master opening book: `import`, `format`, `build`, `verify`, `stats`, `trim`, `recalc`, `calclib`, `expand`, `repair`, `fill` (`--verify-beats`, `--bridges`), `deviations`, `learn`, `make-panel`, `exits`, `exit-repair`, `compare` and `match` (chapter 12). |
| [Stello.Benchmark](../Stello.Net/tools/Stello.Benchmark) | Console tool that measures the engine: `match` between engine settings or engines (including `std-level`), the FFO endgame benchmark `solve-bench`, the midgame benchmark `mid-bench`, which also checks that a change kept the search unchanged, `eval-compare` and `mid-quality` for the evaluation and the move quality, and the commands that write their position files ([evolution 02](stello-evolution/02-measuring-the-engine.md)). Match sides can be the current Stello C++ 7.0 engine (`engine=stello`), preserved C++ 6.0 (`stello-v6`), C++ 5.0 (`stello-v5`), C++ 4.0 (`stello-v4`), or Rust 3.1 (`stello-v3`) libraries, a separately loaded native Stello library (`engine=stello-lib`), the frozen Stello 2.0 (`stello-v2`) or Stello 1, the Egaroucid C# port / native C++ Egaroucid (`egaroucid-cpp` for `7.8.4`, `egaroucid8-cpp` for `8.0.0`), native C `Edax` (`edax`, `edax-avx`, `edax-fm`), or GTP engines (`kuroobi`, `neural-reversi`; [evolution 04](stello-evolution/04-stello-1-against-egaroucid.md), [Release notes](16-release-notes.md)). |
| [Stello.Engine.V2](../Stello.Net/Stello.Engine.V2) | Stello 2.0's C# engine, frozen as it was released on 2 November 2026: `SearchEngine` with the endgame solver, `Search/`, `Evaluation/` (with its own embedded `stello-eval.bin`) and `ComputerPlayer`, on `Stello.Engine`'s board, limits and book. Its recorded 2.0 signatures are checked node for node, and matches use it as `engine=stello-v2` (`V2MatchPlayer`). It remains a reference, not a parity requirement for later fixes. Tools and tests only ([evolution 10](stello-evolution/10-phases-0-4-the-engine-in-rust.md)). |
| [Stello.Engine.V1](../Stello.Net/Stello.Engine.V1) | The frozen baseline of the 2.0 work: the engine before Stello 2.0 (its search, evaluation, move ordering, time control and `ComputerPlayer`, on `Stello.Engine`'s board and rules), unchanged so that matches and benchmarks always compare against the same engine (`engine=stello-v1`). Tools and tests only; see the [Stello 1 documentation](stello-1/01-overview.md). |
| [Stello.Trainer](../Stello.Net/tools/Stello.Trainer) | Console tool that trains the pattern evaluation from Egaroucid's training data (not in the repository) and deep-minimax corpora: `convert`, `train`, `report`, `size` (chapter 04), `mpc`, `mpc-end` (chapters 06 and 08, [evolution 14](stello-evolution/14-stello-5-0-speed-threads-search-and-book.md)), plus data/audit commands (`relabel-a1`, `selfplay-a1`, `verify-split-v6`, `regret-set-v6`, `crosscheck-a1`, `eval-regret`, `audit-*`, `eval-val`, `bench-gen`). |
| [Egaroucid.Engine](../Stello.Net/Egaroucid.Engine) | A C# port of the Egaroucid engine (© Takuto Yamana, GPL-3.0-or-later), exact node for node on 1 thread, for comparing engines ([evolution 03](stello-evolution/03-the-egaroucid-port.md)). Tools and tests only. |
| [Egaroucid.Engine.Tests](../Stello.Net/Egaroucid.Engine.Tests) | xUnit tests that compare the port with the C++ original, and the match adapters (`177` passed, `8` skipped when optional resources are missing; [evolution 03](stello-evolution/03-the-egaroucid-port.md)). |
| [tools/Egaroucid.Reference](../Stello.Net/tools/Egaroucid.Reference), [tools/Egaroucid.Runner](../Stello.Net/tools/Egaroucid.Runner) | Not .NET projects: native C++ reference harness and runners for Egaroucid `7.8.4` and `8.0.0` (`engine=egaroucid-cpp`, `engine=egaroucid8-cpp`). |

The trained evaluation is [Stello.Net/Book/stello-eval.bin](../Stello.Net/Book/stello-eval.bin) (`9,154,938` B / `8.73 MiB`). CMake embeds it at build time ([embed_eval.cmake](../Stello.Cpp/cmake/embed_eval.cmake)) and `eval/gzip.cpp` inflates it once per process inside [weights.cpp](../Stello.Cpp/src/eval/weights.cpp), so the native library and WebAssembly module carry it with no external runtime file or third-party gzip crate (chapter 04). `Stello.Engine` does not embed it; the trainer and the benchmark tool, which use the C# evaluation, copy it to their `Data` folder, and `Stello.Engine.V2` embeds its own frozen copy (`plus15`). The master opening book is the text file [Stello.Net/Book/opening-book.txt](../Stello.Net/Book/opening-book.txt). The book tool builds [opening-book.bin](../Stello.Net/Book/opening-book.bin) from it, which the WPF desktop app and `Stello.Ggs.App` link as `Data/OPENING` and the web app copies to `wwwroot/data/OPENING.bin` when it is built. The engine tests use both files, and the C++ file [Stello C++/OPENING](../Stello%20C++/OPENING) to test the import (chapter 10). The benchmark tool copies the evaluation and the book next to itself, together with [opening-book-stello1.txt](../Stello.Net/Book/opening-book-stello1.txt), the book a Stello 1 side plays from.

## The engine at a glance

The C# types of `Stello.Engine` fall into six groups; the search behind `SearchEngine` is the C++20 core, listed after them. "Internal" types are only visible inside the engine and the projects it names in `InternalsVisibleTo` (`Stello.Engine.Tests`, `Stello.BookTool`, `Stello.Benchmark`, `Egaroucid.Engine.Tests`, `Stello.Engine.V1`, `Stello.Engine.V2`, `Stello.Trainer`, and `Stello.Ggs`).

| Group | Type | Visibility | Role |
|---|---|---|---|
| Board and rules | [`Board`](../Stello.Net/Stello.Engine/Board.cs) | public | An immutable position: two 64-bit bitboards, one per colour. |
| | [`Square`](../Stello.Net/Stello.Engine/Square.cs) | public | A square 0–63 (a1 = 0, h8 = 63), with text ("f5") and legacy conversions. |
| | [`Player`](../Stello.Net/Stello.Engine/Player.cs) | public | `Black` or `White`. |
| | [`Bitboards`](../Stello.Net/Stello.Engine/Bitboards.cs) | internal | Legal moves, flips and potential mobility on raw 64-bit masks, for the apps, the book and the tools (the search has its own in C++). |
| Game record | [`Move`](../Stello.Net/Stello.Engine/Move.cs) | public | A square or a pass. |
| | [`Game`](../Stello.Net/Stello.Engine/Game.cs) | public | The moves and positions of a game, with undo and redo. |
| | [`GameRecordFormat`](../Stello.Net/Stello.Engine/GameRecordFormat.cs) | public | Reads and writes a game as a text move list. |
| Evaluation (C#, for the trainer and the tools) | [`PatternShape`, `PatternSet`](../Stello.Net/Stello.Engine/Evaluation/Patterns.cs) | internal | The patterns of squares, their places on the board and their base-3 indices. |
| | [`Symmetry`](../Stello.Net/Stello.Engine/Evaluation/Symmetry.cs) | internal | The 8 symmetries of the board on bitboards. |
| | [`EvalWeights`](../Stello.Net/Stello.Engine/Evaluation/EvalWeights.cs) | internal | The trained weights per stage, the file format, and the evaluation of a position; the same values as the C++ evaluation. |
| Search | [`SearchEngine`](../Stello.Net/Stello.Engine/SearchEngine.cs) | public | The wrapper over the C++20 search: it owns a native engine (its hash tables) through a `SafeHandle`, turns the tokens into stop signals and the callbacks into progress reports. |
| | [`StelloNative`](../Stello.Net/Stello.Engine/Native/StelloNative.cs) | internal | The C ABI of the native library `stello_engine` (`[LibraryImport]`), its handles and structs. |
| | [`SearchOptions`](../Stello.Net/Stello.Engine/Search/SearchOptions.cs) | internal | Switches for experiments (another evaluation, the soft time share, Multi-ProbCut off or another t), passed to the native engine; the apps use `Default`. |
| | [`SearchLimits`](../Stello.Net/Stello.Engine/SearchLimits.cs) | public | Fixed depth, time per move, time per game, or solve; opening book toggle and transposition table capacity. |
| | [`SearchResult`, `SearchInfo`, `ScoreKind`](../Stello.Net/Stello.Engine/SearchResult.cs) | public | The result of a search, progress reports, and what kind of score it is. |
| Opening book | [`OpeningBook`](../Stello.Net/Stello.Engine/OpeningBook.cs) | public | Loads, saves and looks up the book. |
| | [`BookEntry`, `BookDeviation`, `BookOrigin`, `EffortKind`, `BookEffort`](../Stello.Net/Stello.Engine/BookEntry.cs) | internal | One book move or unbooked deviation, with its value, where the value comes from, and how hard it was searched for. |
| | [`BookTextFormat`](../Stello.Net/Stello.Engine/BookTextFormat.cs), [`BookBinaryFormat`](../Stello.Net/Stello.Engine/BookBinaryFormat.cs), [`LegacyBookFormat`](../Stello.Net/Stello.Engine/LegacyBookFormat.cs) | internal | Format `v3` (and backward-compatible `v2`) text book, `STBK` binary book, and the import of the C++ book. |
| | [`BookTracker`](../Stello.Net/Stello.Engine/BookTracker.cs) | public | Decides when to stop asking the book. |
| | [`ComputerPlayer`](../Stello.Net/Stello.Engine/ComputerPlayer.cs) | public | Chooses the computer's move: the book first, then the search. |
| | [`BookLearner`](../Stello.Net/Stello.Engine/BookLearner.cs) | public | Unified bottom-up deviation-aware book learning: adds games, evaluates leaves/deviations, runs scoped DOE, and plays self-play games. |
| | [`BookRecalculator`](../Stello.Net/Stello.Engine/BookRecalculator.cs), [`BookMinimax`](../Stello.Net/Stello.Engine/BookMinimax.cs), [`BookTrimmer`](../Stello.Net/Stello.Engine/BookTrimmer.cs), [`BookCalclib`](../Stello.Net/Stello.Engine/BookCalclib.cs), [`BookExpander`](../Stello.Net/Stello.Engine/BookExpander.cs), [`BookFiller`](../Stello.Net/Stello.Engine/BookFiller.cs), [`BookDeviationFiller`](../Stello.Net/Stello.Engine/BookDeviationFiller.cs), [`BookExitRepair`](../Stello.Net/Stello.Engine/BookExitRepair.cs), [`BookDeviationCache`](../Stello.Net/Stello.Engine/BookDeviationCache.cs), [`BookPanel`](../Stello.Net/Stello.Engine/BookPanel.cs), [`BookGameReader`](../Stello.Net/Stello.Engine/BookGameReader.cs), [`BookComparison`](../Stello.Net/Stello.Engine/BookComparison.cs), [`BookMatch`](../Stello.Net/Stello.Engine/BookMatch.cs) | internal | The book tool's work: recalculating leaves, bottom-up minimax & deviation promotion, trimming, filling bridges, exit repair, panels, game reading, comparing and matching books (chapter 12). |

The C++20 core, [Stello.Cpp/src](../Stello.Cpp/src), has these modules:

| Module | Role |
|---|---|
| [`core/board`](../Stello.Cpp/src/core/board.hpp), [`core/square`](../Stello.Cpp/src/core/square.hpp), [`core/bits`](../Stello.Cpp/src/core/bits.hpp) | `Board`, `Player`, `Square`, `Move`, and the legal moves and flips (chapter 03). |
| [`core/cpu`](../Stello.Cpp/src/core/cpu.hpp), [`core/large_pages`](../Stello.Cpp/src/core/large_pages.hpp), [`core/version`](../Stello.Cpp/src/core/version.hpp), [`core/compiler`](../Stello.Cpp/src/core/compiler.hpp) | Runtime tri-tier CPU dispatch (`CpuTier::Portable`, `CpuTier::V3` AVX2+BMI2, `CpuTier::V4` 256-bit EVEX+GFNI zero-ZMM, `fast_pext`), Windows `2 MiB` large memory pages (`MEM_LARGE_PAGES`), version constants (`7.0.0` / `70000`), and compiler helpers (chapters 04, 07, and 14). |
| [`eval/`](../Stello.Cpp/src/eval/eval.hpp) (`gzip`, `patterns`, `patterns_bmi2`, `symmetry`, `weights`) | Self-contained RFC 1951/1952 weight decompression, `PatternSet` (`stello16`/`stello17`), ternary `PatternState` with centre-distance permutation and `SP01` VSIB gather folding, `EvalWeights` with 2D mobility, and `pattern_score` / `raw_skip_threshold` (chapter 04). |
| [`search/engine`](../Stello.Cpp/src/search/engine.hpp), [`search/kernel`](../Stello.Cpp/src/search/kernel.hpp), [`search/search_{portable,v3,v4}.cpp`](../Stello.Cpp/src/search/search_v4.cpp), [`search/eval_avx2_detail.hpp`](../Stello.Cpp/src/search/eval_avx2_detail.hpp) | `SearchEngine`, `Searcher`, tri-tier `Kernel<CpuTier>` instantiation, iterative deepening PVS with recursive Multi-ProbCut, selective/exact solver root, and SIMD evaluation kernels (chapters 04, 06, and 08). |
| [`search/pool`](../Stello.Cpp/src/search/pool.hpp), [`search/ybwc`](../Stello.Cpp/src/search/ybwc.hpp), [`search/inflight`](../Stello.Cpp/src/search/inflight.hpp), [`search/abort`](../Stello.Cpp/src/search/abort.hpp), [`search/microbench`](../Stello.Cpp/src/search/microbench.hpp) | Lock-free `StateSlot` worker pool, dynamic `SplitNode` / `WaveSplitNode` Helpful Master YBWC, `InFlightTable` (ABDADA deferral), exception/status abort boundary, and CLI microbenchmarks (chapters 06 and 09). |
| [`search/ordering`](../Stello.Cpp/src/search/ordering.hpp) | Sorts moves near the leaves by hash move, response table and square values (chapter 05). |
| [`search/table`](../Stello.Cpp/src/search/table.hpp) | Unified lockless 4-way 16-byte Hyatt-XOR transposition table (64-byte buckets, dual `[lower, upper]` bounds, optional Windows `2 MiB` large memory pages; chapter 07). |
| [`search/time`](../Stello.Cpp/src/search/time.hpp), [`search/limits`](../Stello.Cpp/src/search/limits.hpp), [`search/options`](../Stello.Cpp/src/search/options.hpp) | Soft/hard limits, `TpgMoveState`, solver admission gates, limits/results/progress reports, and `SearchOptions` (chapters 06 and 09). |
| [`endgame/`](../Stello.Cpp/src/endgame/search.cpp) (`bits`, `bits_avx2`, `bits_avx512`, `stable`, `local`, `last_impl`, `search_impl`) | Endgame solver (`last4`–`last1` incl. XMM fast paths, unified `end_local`, `end_deep` with `SP04` deferred scoring), SIMD legal moves and flips (`Portable`, WASM `simd128`, `V3` AVX2, `V4` EVEX zero-ZMM), 64 KB `g_edge_table` stability cutoff, and `LocalTable` (chapters 03 and 08). |

### Board and game types

A `Board` is only 16 bytes, so a game simply keeps a copy of the board after every move. `Board` uses `Bitboards` for the rules.

```mermaid
classDiagram
    class Board {
        <<record struct>>
        +ulong Black
        +ulong White
        +LegalMoves(player) ulong
        +Flips(player, square) ulong
        +Play(player, square) Board
        +IsGameOver bool
    }
    class Square {
        <<record struct>>
        +int Index
        +ToLegacy() int
    }
    class Move {
        <<record struct>>
        +Square? Square
        +IsPass bool
    }
    class Game {
        +int Ply
        +Board Board
        +Player ToMove
        +Play(move)
        +Pass()
        +Undo()
        +Redo()
    }
    class GameRecordFormat {
        <<static>>
        +Format(game) string
        +Parse(text) Game
    }
    class Bitboards {
        <<internal static>>
        +LegalMoves(own, opponent) ulong
        +Flips(own, opponent, square) ulong
    }
    Game o-- Board : one per ply
    Game o-- Move : one per ply
    Move --> Square
    Board ..> Bitboards : uses
    GameRecordFormat ..> Game : reads and writes
```

### The brain types

`ComputerPlayer` is the entry point for choosing a move. It asks the book first and searches if the book has no move. `BookLearner` uses the same parts to improve the book.

```mermaid
classDiagram
    class ComputerPlayer {
        +BookTracker BookTracker
        +ChooseMove(board, player, limits, ...) SearchResult
    }
    class BookTracker {
        +ShouldConsult bool
        +Record(found)
        +Reset()
    }
    class OpeningBook {
        +NodeCount int
        +PositionCount int
        +TryGetMove(board, player, random, move) bool
        +Save(path)
    }
    class BookEntry {
        <<internal>>
        +Move Move
        +short Value
        +BookOrigin Origin
        +BookEffort Effort
    }
    class SearchEngine {
        +Search(board, player, limits, ...) SearchResult
        +ClearHash()
    }
    class StelloNative {
        <<internal static>>
        +CreateEngine(hashBits, ...) EngineHandle
        +Search(engine, black, white, ...) int
    }
    class CppSearchEngine {
        <<C++ search::SearchEngine>>
        +search(board, player, limits, ...) SearchOutcome
        +clear_hash()
    }
    class TranspositionTable {
        <<C++ search::TranspositionTable>>
        +get_at_root(own, opponent, tag, root_empties)
        +store_bounds_at_root(own, opponent, tag, depth, selectivity, alpha_in, beta_in, score, mv, root_empties, cost)
    }
    class MoveOrdering {
        <<C++ search::MoveOrdering>>
    }
    class EvalWeights {
        <<C++ eval::EvalWeights>>
        +built_in() EvalWeights
        +evaluate(own, opponent) int32_t
    }
    class EndgameSolver {
        <<C++ endgame>>
    }
    class BookLearner {
        +AddGame(moves, result)
        +EvaluatePositions()
        +Minimax()
        +SelfPlay()
    }
    ComputerPlayer *-- BookTracker
    ComputerPlayer --> OpeningBook : 1. asks
    ComputerPlayer --> SearchEngine : 2. searches
    OpeningBook *-- BookEntry : moves of each position
    SearchEngine ..> StelloNative : C ABI
    StelloNative ..> CppSearchEngine : stello_engine_search
    CppSearchEngine *-- TranspositionTable : midgame and endgame
    CppSearchEngine ..> MoveOrdering
    CppSearchEngine ..> EvalWeights
    CppSearchEngine ..> EndgameSolver : near the end
    BookLearner --> OpeningBook : changes
    BookLearner --> SearchEngine : evaluates positions
    BookLearner ..> ComputerPlayer : self-play games
```

## The life of one computer move

This sequence shows what happens from the moment it is the computer's turn until its move is on the board. The view model runs on the UI thread; `ComputerPlayer` and `SearchEngine` run on a background task, so the window stays responsive while the computer thinks. This is the desktop app, where `LocalEngineHost` starts the task, and `SearchEngine` calls the C++20 engine in the native library on the same thread. With more than 1 thread (the Threads setting, chapter 15), that thread is the search's main thread, and the engine's own worker threads help it (chapter 06). In the web app the book step runs on the page and the search in a Web Worker, in the C++20 engine compiled to WebAssembly via Emscripten (chapter 14).

```mermaid
sequenceDiagram
    participant VM as MainViewModel (UI thread)
    participant CP as ComputerPlayer (background task)
    participant BT as BookTracker
    participant OB as OpeningBook
    participant SE as SearchEngine (C# wrapper)
    participant C as C++20 engine (stello_engine)
    Note over VM: RunAsync checks: game over? must pass? human to move?
    VM->>CP: IEngineHost.ChooseMoveAsync: Task.Run(ChooseMove(board, player, limits, progress, tokens))
    CP->>BT: UseOpeningBook & ShouldConsult?
    opt the book is enabled and still in use
        CP->>OB: TryGetMove(board, player, random)
        OB-->>CP: found or not found
        CP->>BT: Record(found)
    end
    alt a book move was found
        CP-->>VM: SearchResult (ScoreKind.Book)
    else no book move
        CP->>SE: Search(board, player, limits, progress, tokens)
        SE->>C: stello_engine_search(position, limits, signals, callback)
        Note over C: iterative deepening (chapter 06),<br/>then the endgame solver (chapter 08)
        loop after each root move, and every 100 ms
            C-->>SE: progress callback
            SE-->>VM: SearchInfo through Progress (posted to the UI thread)
        end
        C-->>SE: status and result
        SE-->>CP: SearchResult (Heuristic, WinLossDraw or Exact)
        CP-->>VM: SearchResult
    end
    Note over VM: Game.Play(move), then update the clock and the analysis panel
    Note over VM: RunAsync goes on with the next turn
```

The code for this is `MainViewModel.RunAsync` and `MainViewModel.ComputerMoveAsync` in [MainViewModel.cs](../Stello.Net/Stello.App/ViewModels/MainViewModel.cs), `LocalEngineHost.ChooseMoveAsync` in [LocalEngineHost.cs](../Stello.Net/Stello.App/Services/LocalEngineHost.cs), [`ComputerPlayer.ChooseMove`](../Stello.Net/Stello.Engine/ComputerPlayer.cs), [`SearchEngine.Search`](../Stello.Net/Stello.Engine/SearchEngine.cs), and in C++ `stello_engine_search` in [stello_ffi.cpp](../Stello.Cpp/src/ffi/stello_ffi.cpp#L279) and `SearchEngine::search` in [engine.cpp](../Stello.Cpp/src/search/engine.cpp). If the table size in the settings differs from the engine's (`SearchLimits.HashBits`), the host first creates a new engine of that size (chapter 07).

Inside C++ [`SearchEngine::search`](../Stello.Cpp/src/search/engine.cpp), a move is found in these steps:

1. **No search when there is no choice.** Without a legal move the result is a pass; with exactly one legal move it is played at once (`ScoreKind.None`).
2. **Preparation.** The response table is cleared, the root moves are ordered by their square values (chapter 05), and `time::for_midgame` gives the soft and the hard time limit (chapter 09).
3. **Midgame iterations.** Depth 1, 2, 3, … plies, each a principal variation search with the hash table (chapter 07), recursive Multi-ProbCut, enhanced transposition cutoffs and move ordering; the leaves are scored by the pattern evaluation in 1/100 disc (chapters 04 and 06). After each iteration the search stops if the depth or the soft time limit is reached. With more than 1 thread, `(workers + 2) / 4` worker threads run Lazy SMP helpers a few plies ahead into the shared hash table (with completed-root consensus voting in timed modes), and the rest take over the younger brothers of nodes via dynamic `SplitNode` Helpful Master YBWC ([chapter 06](06-midgame-search.md#threads)).
4. **The endgame solver.** When the next iteration would end with 7 or fewer empty squares on the board, the solver takes over: selective endgame passes (`stages 1, 2, 4` in timed modes at `>= 16` empties; `1..4` in `Solve` at `>= 20` empties) followed by win/loss/draw and (if time permits under `TimePerGame` admission gates) exact disc difference (chapter 08). With more than 1 thread, all the other threads take part through YBWC.
5. **The result.** If the hard limit or Move Now stops the search, the best move found so far is returned; cancel returns an error instead, which the C# wrapper throws as `OperationCanceledException`.

Two tokens control a running search:

- **cancel**: used by New Game, Open, Back and the other commands that change the game. The search stops and nothing is played.
- **move now**: used by the "Move Now" command. The search stops and the best move found so far is played.

## Design principles

- **Immutable boards.** `Board` is a 16-byte value. Making a move returns a new board, so the search needs no "undo move" code and the game record can store every position.
- **Bitboards.** Each colour is one 64-bit number with one bit per square. Legal moves and flips are computed for all squares at once with shifts and masks.
- **No global state.** All state is in objects: the search engine owns its hash tables and move-ordering tables, the book owns its positions. Several engines can run side by side, on different threads. The only globals are read-only: the C++ engine builds the stable-disc tables and inflates the built-in evaluation once per process, and checks the processor once.
- **The engine does not know the UI.** It reports progress through `IProgress<SearchInfo>` and is stopped with cancellation tokens; inside, the C++ engine reports through a callback and reads two atomic stop flags. This is why it can be tested without a window.
- **A synchronous engine.** `SearchEngine.Search` runs to the end on the calling thread, and so does the C++ search it calls. The app decides where it runs (a background task, or the browser's Web Worker); the tests call it directly. With more than 1 thread, the engine keeps a pool of its own worker threads, but the calling thread stays the main thread: it reports the progress and returns the result.
- **Threads change nothing on 1 thread.** With 1 thread no worker is started, and the search is node for node the single-threaded one. With more, the shared hash table makes the search depend on timing, so its node counts vary from run to run; the solver's scores are still exact ([evolution 11](stello-evolution/11-phases-5-9-threads.md)).
- **One engine, two languages.** The search runs in C++20 for speed, and everything around it (the book, the game record, the apps and the tools) stays in C#. The boundary is narrow: a position, the limits and the stop signals go in, progress reports and a result come out, through a C ABI on the desktop and standalone WebAssembly in the browser. An exception never crosses it (`stello_ffi.cpp` catches every exception at the C boundary and converts it to `STELLO_INTERNAL_ERROR`). Stello 4.0's C++ port matched Stello 3.1 node for node ([evolution 13](stello-evolution/13-stello-4-0-the-engine-in-cpp.md)).
- **Two ancestors.** The frame of the midgame search (iterative deepening, the hash table heights, the response table, the root reordering), the time control and the book come from the C++ original, with modern data structures ([Stello porting documentation.md](../Plans/Stello%20porting%20documentation.md)). The pattern evaluation, the endgame solver, Multi-ProbCut and the evaluation ordering follow Egaroucid, with the weights and error models trained and fitted for Stello itself. Stello 3.0 ported all of it from C# to Rust, and Stello 4.0 ported Stello 3.1 1-to-1 into C++20.
- **Measured, not assumed.** Changes are checked by engine matches or benchmarks ([evolution 01](stello-evolution/01-the-goal-and-the-plan.md)). The frozen engines in `Stello.Engine.V1`, `Stello.Engine.V2`, and preserved native libraries (`engine=stello-v3`, `stello-v4`, `stello-v5`, `stello-v6`) give fixed references to measure against.

## Some numbers

| Item | Value |
|---|---|
| Size of a `Board` | 16 bytes (two `ulong`; two `uint64_t` in C++) |
| Pattern evaluation | `P5.1` linear `stello16` (16 patterns in 64 places) + joint `48 × 48` 2D legal-mobility weights across 60 single-disc stages (`STELLOEV` v4, `u = 16`, trained on `10M/d` background + `237.45M` Tier 2 + `16.61M` Tier 3+ `d16 / <= 21e` corpus); file `9,154,938` B gzip, **`3.5548` MAE / `4.8037` RMSE** on disjoint `Split.Test` |
| Scores | 1/100 disc for the side to move; a finished game ±(32 600 + disc difference); the solver in whole discs |
| Hash table | One unified lockless 4-way 16-byte Hyatt-XOR table (`tag` 0/1 midgame, `2` endgame), shared by all threads. UI `GameSettings` allows `131,072` (`2 MiB`) to `33,554,432` (`512 MiB`) shared entries; the C++/FFI API (`hashBits` 10–26) supports `64 KiB`–`4 GiB`; default $2^{19}$ 64-byte buckets = **$32\text{ MiB}$** (`2,097,152` shared entries) with Windows `2 MiB` large memory pages enabled by default when permitted |
| Master opening book | Format `v3` (`OpeningBook.EngineVersion` 7), **`10,010` canonical positions, `16,944` book moves, `6,626` `60 s` leaves, `9,984 / 9,984` deviations, `0` unlinked, `0` unsupported proofs**; binary file **`234,645` B** (`88,793` B gzip-9 / `74,338` B brotli-11) |
| Speed (Ryzen 7 7800X3D, 1 thread) | Stello 7.0 `solve-bench` FFO `#40–49`: **`7.59–7.73 s`** (`553.6M` N); `#50–59`: **`190.31 s`** (`12.891B` N); combined `#40–59`: **`197.90 s`** (`67.94M` nps at `32 MiB` with large pages); `mid-bench --depth 12`: `0.295 s` (`6,474,345` nodes; [Release notes](16-release-notes.md)) |
| Speed (Ryzen 7 7800X3D, 8t / 16t) | Stello 7.0 FFO `#40–49`: **`1.41–1.43 s`** (`8t`) / **`1.18–1.23 s`** (`16t`); `#50–59`: **`28.38 s`** (`8t`) / **`24.66 s`** (`16t`); combined `#40–59`: **`29.81 s`** (`485.51M` nps, `8t`) / **`25.89 s`** (`616.07M` nps, `16t`) |
| Threads | 1–256 per search (`SearchLimits.Threads`); the apps' Automatic is the cores − 1 on the desktop and `navigator.hardwareConcurrency` in the browser (chapter 15) |
| WebAssembly module (`7.0.0`) | Single-threaded **`9,532,175` B** (`9,260,697` gz9 / `9,236,780` br11); threaded `-pthread` **`9,567,554` B** (`9,275,060` gz9 / `9,247,475` br11), compiled with `-msimd128` ([Release notes](16-release-notes.md#verification--exact-700-artifact-sizes)) |
| Tests | **`92`** C++ tests (`stello_tests`) + **`5/5` CTest targets** across all 5 presets (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized`, incl. `stello_isa_checker` & `stello_isa_containment`, `stello-cpp 7.0.0`), **`566`** `Stello.Engine.Tests`, **`177`** passed (`8` skipped) `Egaroucid.Engine.Tests`, **`131`** `Stello.Net.Tests`, **`339`** `Stello.Ggs.Tests`, and **`20`** Node WASM tests (`engine.test.mjs` + `engine-mt.test.mjs`), `0` warnings, `zmm = 0` ([Release notes](16-release-notes.md#verification--exact-700-artifact-sizes)) |

---

Previous: [Index](README.md) · Next: [02 Board and squares](02-board-and-squares.md)
