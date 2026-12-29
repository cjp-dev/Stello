# The Stello brain

> [!IMPORTANT]
> **Stello 7.0 milestone:** Building on Stello 6.0, **Stello 7.0** adds `SP01`–`SP05` search/speed/eval gains (`+17` to `+32` Elo directly over Stello 6.0 across all six timed clocks, `98.4–100.0 %` LOS), the `P5.1` linear evaluation, permanent AVX-512/AVX2 ISA containment (`zmm = 0`), Windows `2 MiB` large memory pages by default, **Stello GGS**, and the **`10,010`-position** Format `v3` opening book with deviation-aware learning. Across `38` final timed matches without books, Stello 7.0 leads `Stello 6.0` (`+17` to `+32`), `Egaroucid 7.8.4` (`+60` to `+285`), and `Edax AVX 4.5.7` (`+2` to `+38`), and records complete equal-clock baselines against the newest neural/FM engines (`Edax FM 4.6`, `Kuroobi 0.1.0`, `neural-reversi 6.4.0`, and `Egaroucid 8.0.0`).

Stello is an Othello program. Its "brain" is the engine, which decides the computer's move: the search core in C++20 (`Stello.Cpp`), called from the C# library `Stello.Engine`, which also holds the rules, the game record and the opening book (while preserved `stello-v5`, C++ 4.0, and Rust 3.1 binaries are kept for comparisons). The brain consists of:

- **the board and rules**: bitboards and tri-tier `Portable` / `V3` (AVX2 + BMI2) / `V4` (256-bit EVEX + GFNI, zero-ZMM) and WASM `-msimd128` move generation;
- **the evaluation**: `stello16` pattern + joint 2D legal-mobility evaluation (`STELLOEV` v4) trained on a `237.45M`-sample deep-minimax corpus across 60 single-disc stages, updated incrementally via `PatternState`;
- **the search**: alpha-beta with PVS, recursive Multi-ProbCut, unified `32 MiB` 4-way lockless Hyatt-XOR transposition table, shallow null-window static ordering, `TpgMoveState` game-clock management, and dynamic `SplitNode` Helpful Master YBWC + diversified Lazy SMP;
- **the endgame solver**: selective endgame passes, selective pre-search + `±2` aspiration in exact solves, Edax-fast local mobility ordering, and incremental `PatternState` ordering;
- **the opening book**: `10,010` canonical opening positions (`Format v3`, `EngineVersion = 7`) recalculated at `60 s/leaf` with best unbooked moves (`BookDeviation`), `10` verified offline bridges, unified deviation-aware learning, and verified `[lo, hi]` interval proof provenance (`0` unsupported proofs).

These documents explain how the parts work, how they fit together and how they came to be. They describe **Stello 7.0**, the current code: the search core in C++20 in [Stello.Cpp](../Stello.Cpp), the engine library, the apps (including Stello GGS) and the tools in C# in [Stello.Net](../Stello.Net), and the preserved Rust 3.1 engine in [Stello.Rust](../Stello.Rust).

## Chapters

<!-- GameShell lists chapters in the order of their first link; keep these tables before other chapter links. -->

### Part 1: How Stello 7.0 works

| # | Chapter | Content |
|---|---|---|
| 01 | [Overview](01-overview.md) | Projects, main types, the life of one computer move, design principles |
| 02 | [Board and squares](02-board-and-squares.md) | Bitboards, square numbering, the start position |
| 03 | [Rules and move generation](03-rules-and-move-generation.md) | Legal moves with shift-and-mask, flips, pass, game over, perft |
| 04 | [Evaluation](04-evaluation.md) | The pattern evaluation: `stello16`, places and folding, stages, reading the indices fast, the weights file (`STELLOEV` v4) |
| 05 | [Move ordering](05-move-ordering.md) | Square values, the response table, the hash move, static 5-mask NWS priority, evaluation ordering in deeper nodes |
| 06 | [Midgame search](06-midgame-search.md) | Negamax alpha-beta, iterative deepening, PVS, recursive Multi-ProbCut, the score scale; threads: `ThreadPool`, Lazy SMP and dynamic `SplitNode` Helpful Master YBWC |
| 07 | [Transposition table](07-transposition-table.md) | Unified 4-way 16-byte Hyatt-XOR buckets, `[lower, upper]` bounds, replacement, ETC, domain tags, the sizes (`32 MiB` default), lockless thread sharing |
| 08 | [Endgame solver](08-endgame-solver.md) | When it runs, the win/loss/draw and exact passes, the layers by empty squares, stable discs, parity, stopping, YBWC in the solver |
| 09 | [Time control](09-time-control.md) | Time modes, time per move, the soft and hard limits, "Move Now" |
| 10 | [Opening book](10-opening-book.md) | Positions in canonical form, the text and binary files, the import of the C++ book, `BookTracker` |
| 11 | [Book learning](11-book-learning.md) | Adding games, dropout expansion, minimax, self-play |
| 12 | [Book tool](12-book-tool.md) | The console tool for the master book: import, build, verify, statistics, recalculating the leaves, comparing and matching books |
| 13 | [Game record](13-game-record.md) | Move history, undo/redo, the text file format |
| 14 | [App integration](14-app-integration.md) | The game loop, threading, engine hosts, the native C++ library and the Emscripten WebAssembly worker, search threads on the desktop and in the browser, the build toolchains, settings, data files |
| 15 | [GUI and settings](15-gui-and-settings.md) | The web and desktop interfaces, menu commands, settings (with Threads), real-time analysis |

### Part 2: From Stello 1 to Stello 2.0

| # | Chapter | Content |
|---|---|---|
| 16 | [The goal and the plan](16-the-goal-and-the-plan.md) | Why Stello 2.0, the order of the work, the three engines, the gates, the working method, the timeline |
| 17 | [Measuring the engine](17-measuring-the-engine.md) | The benchmark tool: engine matches, the FFO endgame benchmark, the midgame benchmarks, the trainer's measurements, the baseline before 2.0 |
| 18 | [The Egaroucid port](18-the-egaroucid-port.md) | The C# port of Egaroucid, the reference engine: licence, C++ to C# file map, node-for-node parity, how to run it |
| 19 | [Stello 1 against Egaroucid](19-stello-1-against-egaroucid.md) | Matches, evaluation error, midgame quality and speed; what explained the gap |
| 20 | [Phases 0–2: the evaluation](20-phases-0-2-the-evaluation.md) | The frozen baseline, the training data, the C# trainer, the evaluation experiments, a larger evaluation that was not pursued |
| 21 | [Phase 3: the endgame solver](21-phase-3-the-endgame-solver.md) | Adapting Egaroucid's solver: what made it fast, what was dropped, the gate |
| 22 | [Phase 4: the release](22-phase-4-the-release.md) | The first 2.0 release in the apps, the book recalculated by Stello 2, the gates and the live check |
| 23 | [Phase 5: the search](23-phase-5-the-search.md) | Every search change, kept or rejected, with its matches; the book recalculated again; time odds; C++ against C# |
| 24 | [Results and what comes next](24-results-and-what-comes-next.md) | The final measurements of Stello 2.0 against Stello 1 and Egaroucid, and the next steps |

### Part 3: From Stello 2.0 to 3.1

| # | Chapter | Content |
|---|---|---|
| 25 | [Phases 0–4: the engine in Rust](25-phases-0-4-the-engine-in-rust.md) | Why Rust, the decisions, the frozen Stello 2.0, the port with node-for-node parity, the speed pass, the web app on WebAssembly, 3.0 against 2.0, and what comes next |
| 26 | [Phases 5–9: threads](26-phases-5-9-threads.md) | The shared hash table and the thread pool, Lazy SMP, YBWC, threads in the browser, the Threads setting, the final matches, and what comes next |
| 27 | [Stello 3.1: fixes and the desktop app](27-stello-3-1-fixes-and-the-desktop-app.md) | Search and clock fixes, the parity decisions, Computer vs Computer and the desktop, the match tools, and the final comparisons |

### Part 4: From Stello 3.1 to 4.0

| # | Chapter | Content |
|---|---|---|
| 28 | [Stello 4.0: the engine in C++](28-stello-4-0-the-engine-in-cpp.md) | The 1-to-1 C++20 core, controlled Rust vs Clang vs MSVC benchmarks, exception unwinding, scalar `flips()`, `.NET` FFI and Emscripten WebAssembly |

### Part 5: From Stello 4.0 to 5.0

| # | Chapter | Content |
|---|---|---|
| 29 | [Stello 5.0: speed, threads, search and book](29-stello-5-0-speed-threads-search-and-book.md) | Runtime `x86-64-v3` dispatch, incremental `PatternState`, WASM `-msimd128`, YBWC root splits & brother cuts, selective endgame, `egaroucid16 + mobility × 60`, `trim` / `calclib` / DOE book expansion, and 18 final matches |

### Part 6: From Stello 5.0 to 6.0

| # | Chapter | Content |
|---|---|---|
| 30 | [Stello 6.0: bugs, speed, threads, search, evaluation and book](30-stello-6-0-bugs-speed-threads-search-eval-and-book.md) | 19 bugs + 14 hardenings, zero-ZMM EVEX `v4`, dynamic `SplitNode` Helpful Master, unified 4-way TT, shallow NWS & recursive ProbCut, endgame local mobility & selective pre-search, `stello16` + 2D mobility Tier 2 eval, `60 s` `v6` book, and 36 final matches |

### Part 7: From Stello 6.0 to 7.0

| # | Chapter | Content |
|---|---|---|
| 31 | [Stello 7.0: speed, search, evaluation, GGS, book and matches](31-stello-7-0-speed-search-eval-ggs-book-and-matches.md) | `SP01`–`SP05` search/speed/eval, `P5.1` linear eval, ISA containment fix, large memory pages, Stello GGS, Format `v3` `10,010`-position book, and `38` timed + equal-hash FFO + `18` `std-level` matches (incl. `Edax FM 4.6`, `Kuroobi`, `neural-reversi`, and `Egaroucid 8.0.0`) |

### Reference

| # | Chapter | Content |
|---|---|---|
| 32 | [Glossary](32-glossary.md) | The terms used in these documents |
| 33 | [References](33-references.md) | Articles, papers and source code on the internet |

## Nine versions

| Version | When | What it is |
|---|---|---|
| **Stello C++** | 1992 | The original program by Claus Pedersen, written in C++ (later MFC, Visual C++ 6): a hand-made evaluation of edges, corners and mobility, alpha-beta with a selective search, an endgame solver and an opening book that learns from games. The source is in [Stello C++](../Stello%20C++). |
| **Stello .NET 1.0** ("Stello 1") | September–October 2026 | The C++ program ported to C# and .NET 10, with a WPF app for Windows and a Blazor WebAssembly app for the browser. The engine works as in C++, made faster with bitboards; the opening book was imported and recalculated. How it was ported, phase by phase, is in [Stello porting documentation.md](../Plans/Stello%20porting%20documentation.md). Its engine is kept, frozen, as `Stello.Engine.V1` for matches. |
| **Stello .NET 2.0** | November 2026 | A new trained pattern evaluation, an endgame solver adapted from Egaroucid, a new search (PVS everywhere, Multi-ProbCut, evaluation ordering) and the opening book recalculated by the new engine. It scores about 95 % against Stello 1 and beats the C# port of Egaroucid at short time limits ([chapter 24](24-results-and-what-comes-next.md)). Its C# engine is kept, frozen, as `Stello.Engine.V2`. |
| **Stello 3.0** | November 2026 | The same search rewritten in Rust, node for node: 2.8–3.1 times faster in the midgame and 1.75 times on the FFO endgames, in the Windows app through a native library and in the browser compiled to WebAssembly ([chapter 25](25-phases-0-4-the-engine-in-rust.md)). Then a parallel search on several threads, with a shared hash table, Lazy SMP and YBWC, in both apps: with 8 threads the FFO endgames are solved 3.3 times faster. Against Stello 2.0 it scores +78 Elo on 1 thread and +121 Elo on 8 threads at 500 ms per move ([chapter 26](26-phases-5-9-threads.md)). |
| **Stello 3.1** | November 2026 | Fixes to stopped solves, clocks, search and browser workers; Computer vs Computer and an aligned desktop app; and more reliable match tools. The final comparisons with the actual 3.0 engine found no significant playing-strength difference ([chapter 27](27-stello-3-1-fixes-and-the-desktop-app.md)). Preserved natives (`engine=stello-v3`) remain testable alongside 4.0. |
| **Stello 4.0** | November 2026 | The search core ported 1-to-1 from Rust 3.1 into C++20 ([`Stello.Cpp`](../Stello.Cpp)), matching every single-thread node count while gaining speed from zero-cost `throw Abort` exceptions (`+4.3–5.3%` natively through `.NET` FFI) and Emscripten `-fwasm-exceptions` / `-pthread` WebAssembly (`+6.8–17.3%` 1t, `+3.6–15.8%` 4–8t, `-20–25 KB` brotli, no Rust nightly required; [chapter 28](28-stello-4-0-the-engine-in-cpp.md)). |
| **Stello 5.0** | November 2026 | Runtime `x86-64-v3` AVX2 `flips`, incremental `PatternState`, WASM `-msimd128`, YBWC root splits with brother cuts, scaled Lazy SMP helpers, selective endgame transition, `egaroucid16 + mobility × 60` (`4.97` MAE), and a `6,000`-position book (`recalc`, `trim`, `calclib`, DOE `expand`). Beats Stello 4.0 by **+58–84 Elo** across `100–2,000 ms` (`1t`/`8t`) and Egaroucid by **+211 Elo** (`100 ms`) and **+109 Elo** (`500 ms`; [chapter 29](29-stello-5-0-speed-threads-search-and-book.md)). Preserved as `stello-v5`. |
| **Stello 6.0** | December 2026 | Zero-ZMM EVEX `v4` + GFNI bitboards and ternary `VPADDW` `PatternState`, dynamic `SplitNode` Helpful Master threads, unified `32 MiB` 4-way Hyatt-XOR TT, shallow NWS & recursive ProbCut, `TpgMoveState`, solver local mobility / incremental ordering / selective pre-search, `stello16` + 2D mobility evaluation trained on `237.45M` Tier 2 deep-minimax samples (`3.5655` `Split.Test` MAE), and provenance-verified `60 s` `v6` book. Beats `Egaroucid 7.8.4` (`+49` to `+274` Elo, `100 %` LOS), leads `Edax 4.7` and `Edax AVX 4.5.7` on `1t` (`+5` to `+17` Elo), matches both on `8t`, and solves FFO `#40–59` faster than all three baselines ([chapter 30](30-stello-6-0-bugs-speed-threads-search-eval-and-book.md)). Preserved as `stello-v6`. |
| **Stello 7.0** | December 2026 | `SP01`–`SP05` search/speed/eval improvements (`+17` to `+32` Elo directly over `6.0`), `P5.1` linear evaluation, permanent AVX-512/AVX2 ISA containment (`stello_isa_containment`, `zmm = 0`), Windows `2 MiB` large memory pages by default, **Stello GGS** client, and the `10,010`-position Format `v3` book with deviation-aware learning. Beats `Egaroucid 7.8.4` (`+60` to `+285` Elo) and `Edax AVX 4.5.7` (`+2` to `+38` Elo), solves FFO `#40–59` faster than `Edax 4.7`, `Edax AVX 4.5.7`, `Egaroucid 7.8.4`, and `Egaroucid 8.0.0` at `32 MiB`, and records baselines against `Edax FM 4.6`, `Kuroobi 0.1.0`, `neural-reversi 6.4.0`, and `Egaroucid 8.0.0` ([chapter 31](31-stello-7-0-speed-search-eval-ggs-book-and-matches.md)). |

The documentation of Stello 1 is kept as it was in the **[Stello 1 documentation](stello-1/README.md)** (archive).

## The brain on one page

This is how the computer finds a move, from the position to the move that is played. Each box is explained in a chapter.

```mermaid
flowchart TD
    Start["Position, side to move and time limits"] --> Tracker{"Book enabled and still in use?<br/>(UseOpeningBook, BookTracker)"}
    Tracker -- "yes" --> Book{"Position in the book?<br/>(OpeningBook)"}
    Book -- "yes" --> BookMove["Play the book move"]
    Book -- "no" --> Single
    Tracker -- "no" --> Single{"Only one legal move?"}
    Single -- "yes" --> Play["Play it at once"]
    Single -- "no" --> Next["Iterative deepening:<br/>next depth (1, 2, 3, ...)"]
    Next --> Near{"Would this depth reach<br/>within 7 plies of the end?"}
    Near -- "no" --> Midgame["Midgame search<br/>PVS alpha-beta, Multi-ProbCut,<br/>move ordering, hash table,<br/>pattern evaluation"]
    Midgame --> Limit{"Time or depth<br/>limit reached?"}
    Limit -- "no" --> Next
    Limit -- "yes" --> Best["Play the best move found"]
    Near -- "yes" --> WLD["Endgame solver (null-window searches):<br/>win, loss or draw?"]
    WLD --> Exact["Endgame solver:<br/>exact disc difference"]
    Exact --> Best
```

The time limit can stop the search at any point; the best move found so far is then played. In solve mode (`SearchLimits.Solve`) a 4-ply midgame search first orders the moves, then the solver runs. After a draw the exact pass is not needed. The app handles passes before it asks the brain for a move.

## Reading paths

- **Everything:** read the chapters in order.
- **Just the engine:** 01, 02, 03, 04, 05, 06, 07, 08, 09; and 25 for how it moved to Rust, 26 for how it got threads, 27 for the 3.1 fixes, 28 for the C++20 engine of 4.0, 29 for Stello 5.0, 30 for Stello 6.0, and 31 for Stello 7.0.
- **Just the opening book:** 01, 02 (square numbers), 10, 11, 12.
- **UI and application architecture:** 01, 13, 14, 15.
- **Tuning the engine:** 17 (how to measure a change), then 23, 29 and 30 for what has been tried, with its measurements, and 24 for the ideas that remain.
- **The story of Stello 2.0:** 16 to 24, then the working documents [improve-stello-strength-plan.md](../Plans/improve-stello-strength-plan.md) and [improve-stello-strength-findings.md](../Plans/improve-stello-strength-findings.md).
- **The story of Stello 3.0:** 25 and 26, then [making-stello-3-plan.md](../Plans/making-stello-3-plan.md) and [making-stello-3-findings.md](../Plans/making-stello-3-findings.md).
- **The story of Stello 3.1:** 27, then [making-stello-3-1-plan.md](../Plans/making-stello-3-1-plan.md) and [making-stello-3-1-findings.md](../Plans/making-stello-3-1-findings.md).
- **The story of Stello 4.0:** 28, then [Stello 4.0 C++ implementation.md](../Plans/Stello%204.0%20C++%20implementation.md) and [Stello 4.0 C++ findings.md](../Plans/Stello%204.0%20C++%20findings.md).
- **The story of Stello 5.0:** 29, then [making-stello-5-0-plan.md](../Plans/making-stello-5-0-plan.md) and [making-stello-5-0-findings.md](../Plans/making-stello-5-0-findings.md).
- **The story of Stello 6.0:** 30, then [making-stello-6-0-plan.md](../Plans/making-stello-6-0-plan.md) and [making-stello-6-0-findings.md](../Plans/making-stello-6-0-findings.md).
- **The story of Stello 7.0:** 31, then [making-stello-7-0-plan.md](../Plans/making-stello-7-0-plan.md) and [making-stello-7-0-findings.md](../Plans/making-stello-7-0-findings.md).

## How to view these documents

- **On GitHub:** diagrams and formulas are shown directly.
- **In VS Code:** open the Markdown preview (Ctrl+Shift+V). Formulas are shown by the built-in preview. The diagrams need the extension *Markdown Preview Mermaid Support* (`bierner.markdown-mermaid`).

The diagrams are written in [Mermaid](https://mermaid.js.org/), the formulas in LaTeX math, and the pictures are SVG files in the `images` folder.
