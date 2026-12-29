# The Stello brain

> [!IMPORTANT]
> **Stello 7.0 milestone:** Building on Stello 6.0, **Stello 7.0** adds `SP01`–`SP05` search/speed/eval gains (`+17` to `+32` Elo directly over Stello 6.0 across all six timed clocks, `98.4–100.0 %` LOS), the `P5.1` linear evaluation, permanent AVX-512/AVX2 ISA containment (`zmm = 0`), Windows `2 MiB` large memory pages by default, **Stello GGS**, and the **`10,010`-position** Format `v3` opening book with deviation-aware learning. Across `38` final timed matches without books, Stello 7.0 leads `Stello 6.0` (`+17` to `+32`), `Egaroucid 7.8.4` (`+60` to `+285`), and `Edax AVX 4.5.7` (`+2` to `+38`), and records complete equal-clock baselines against the newest neural/FM engines (`Edax FM 4.6`, `Kuroobi 0.1.0`, `neural-reversi 6.4.0`, and `Egaroucid 8.0.0`).

Stello is an Othello program. Its "brain" is the engine, which decides the computer's move: the search core in C++20 (`Stello.Cpp`), called from the C# library `Stello.Engine`, which also holds the rules, the game record and the opening book (while preserved `stello-v6`, `stello-v5`, `stello-v4`, and Rust 3.1 binaries are kept for comparisons). The brain consists of:

- **the board and rules**: bitboards and tri-tier `Portable` / `V3` (AVX2 + BMI2) / `V4` (256-bit EVEX + GFNI, zero-ZMM) and WASM `-msimd128` move generation;
- **the evaluation**: `P5.1` linear `stello16` pattern + joint 2D legal-mobility evaluation (`STELLOEV` v4, `9,154,938` B) across 60 single-disc stages, updated incrementally via ternary `PatternState` with centre-distance permutation and VSIB gather folding;
- **the search**: alpha-beta with PVS, recursive Multi-ProbCut, unified `32 MiB` 4-way lockless Hyatt-XOR transposition table (Windows `2 MiB` large memory pages by default), `InFlightTable` ABDADA deferral, shallow null-window static ordering, `TpgMoveState` game-clock management, and dynamic `SplitNode` Helpful Master YBWC + diversified Lazy SMP with consensus voting;
- **the endgame solver**: selective endgame passes, selective pre-search + `±2` aspiration in exact solves, unified `end_local` (`7–13` exact / `7–9` selective), Edax-fast local mobility ordering, and `SP04` deferred 1-ply reply scoring;
- **the opening book**: `10,010` canonical opening positions (`Format v3`, `EngineVersion = 7`) recalculated at `60 s/leaf` with best unbooked moves (`BookDeviation`), `10` verified offline bridges, unified bottom-up deviation-aware learning, and verified `[lo, hi]` interval proof provenance (`0` unsupported proofs).

These documents explain how the parts work, how they fit together, and what changed in Stello 7.0. They describe **Stello 7.0**, the current code: the search core in C++20 in [Stello.Cpp](../Stello.Cpp), the engine library, apps (including Stello GGS) and tools in C# in [Stello.Net](../Stello.Net), and the preserved Rust 3.1 engine in [Stello.Rust](../Stello.Rust).

## Chapters

<!-- GameShell lists chapters in the order of their first link; keep these tables before other chapter links. -->

### How Stello 7.0 works

| # | Chapter | Content |
|---|---|---|
| 01 | [Overview](01-overview.md) | 16 .NET projects (incl. Stello GGS), C++20 engine modules, main types, the life of one computer move, design principles |
| 02 | [Board and squares](02-board-and-squares.md) | Bitboards, square numbering, the start position |
| 03 | [Rules and move generation](03-rules-and-move-generation.md) | Legal moves and flips across C# Dumb7Fill and C++20 tri-tier `Portable` / WASM `simd128` / `V3` AVX2 / `V4` EVEX zero-ZMM, pass, game over, perft |
| 04 | [Evaluation](04-evaluation.md) | `P5.1` linear `stello16` + 2D joint mobility (`STELLOEV` v4), 60 stages, ternary `PatternState`, centre-distance permutation, `SP01` VSIB gather folding |
| 05 | [Move ordering](05-move-ordering.md) | Square values, response table, hash-move-first lazy ordering in `search_inc_deep`, static 5-mask NWS priority, ABDADA deferral |
| 06 | [Midgame search](06-midgame-search.md) | Negamax alpha-beta, iterative deepening, PVS, recursive Multi-ProbCut, C++20 `ThreadPool`, Lazy SMP consensus voting, dynamic `SplitNode` Helpful Master YBWC |
| 07 | [Transposition table](07-transposition-table.md) | Unified 4-way 16-byte Hyatt-XOR buckets, `[lower, upper]` bounds, replacement, ETC, `< 14e` `SEL_EXACT` rule, Windows `2 MiB` large memory pages |
| 08 | [Endgame solver](08-endgame-solver.md) | Selective pre-search & `±2` aspiration, unified `end_local` (`7–13`), `LocalTable` selective writes (`<= 9e`), `SP04` deferred scoring, stable discs, parity, YBWC |
| 09 | [Time control](09-time-control.md) | Time modes, `TpgMoveState` extensions & early exit, solver admission gates, soft/hard limits, Move Now & worker clock elision |
| 10 | [Opening book](10-opening-book.md) | Canonical form, Format `v3` text & `STBK` v3 binary (`BookDeviation`), `10,010`-position `v7` master book, `BookTracker` |
| 11 | [Book learning](11-book-learning.md) | Unified bottom-up deviation-aware `BookLearner` (`MaxGamePly = 36`, `exit+10`), upfront validation, scoped wave-parallel Lincke DOE, self-play |
| 12 | [Book tool](12-book-tool.md) | Console tool for the master book: `import`, `verify`, `stats`, `trim`, `recalc`, `calclib`, `expand`, `repair`, `fill --bridges`, `deviations`, `learn`, `exit-repair`, `compare`, `match` |
| 13 | [Game record](13-game-record.md) | Move history, undo/redo, the `.stello`/`.txt` format (and `.ggf` in Stello GGS / `BookTool learn`) |
| 14 | [App integration](14-app-integration.md) | Game loop, threading, engine hosts, C++20 ABI & Emscripten WebAssembly, ISA containment (`stello_isa_containment`), large memory pages, Stello GGS, exact `7.0.0` sizes |
| 15 | [GUI and settings](15-gui-and-settings.md) | Web and desktop interfaces, **Stello GGS**, menus, settings (`10,010` book & Threads), procedural sound, real-time analysis |
| 16 | [Release notes](16-release-notes.md) | Stello 7.0 highlights, `38` timed matches, equal-hash FFO `#40–59` comparison, `18` `std-level` matches, verification & exact `7.0.0` artifact sizes |

### Reference

| # | Chapter | Content |
|---|---|---|
| 17 | [Glossary](17-glossary.md) | The terms used in these documents |
| 18 | [References](18-references.md) | Articles, papers and source code on the internet |

## Stello evolution and archives

- **[Stello evolution (from Stello 1 to Stello 7.0)](stello-evolution/README.md)** — the 16-chapter engineering history covering Stello 2.0 (`01`–`09`), Rust 3.0 & threads (`10`–`11`), Stello 3.1 (`12`), C++20 4.0 (`13`), Stello 5.0 (`14`), Stello 6.0 (`15`), and Stello 7.0 (`16`).
- **[Stello 1 documentation (archive)](stello-1/README.md)** — the original C# port documentation kept as it was before Stello 2.0.

## Nine versions

| Version | When | What it is |
|---|---|---|
| **Stello C++** | 1992 | The original program by Claus Pedersen, written in C++ (later MFC, Visual C++ 6): a hand-made evaluation of edges, corners and mobility, alpha-beta with a selective search, an endgame solver and an opening book that learns from games. The source is in [Stello C++](../Stello%20C++). |
| **Stello .NET 1.0** ("Stello 1") | September–October 2026 | The C++ program ported to C# and .NET 10, with a WPF app for Windows and a Blazor WebAssembly app for the browser. The engine works as in C++, made faster with bitboards; the opening book was imported and recalculated. How it was ported, phase by phase, is in [Stello porting documentation.md](../Plans/Stello%20porting%20documentation.md). Its engine is kept, frozen, as `Stello.Engine.V1` for matches. |
| **Stello .NET 2.0** | November 2026 | A new trained pattern evaluation, an endgame solver adapted from Egaroucid, a new search (PVS everywhere, Multi-ProbCut, evaluation ordering) and the opening book recalculated by the new engine. It scores about 95 % against Stello 1 and beats the C# port of Egaroucid at short time limits ([evolution 09](stello-evolution/09-results-and-what-comes-next.md)). Its C# engine is kept, frozen, as `Stello.Engine.V2`. |
| **Stello 3.0** | November 2026 | The same search rewritten in Rust, node for node: 2.8–3.1 times faster in the midgame and 1.75 times on the FFO endgames, in the Windows app through a native library and in the browser compiled to WebAssembly ([evolution 10](stello-evolution/10-phases-0-4-the-engine-in-rust.md)). Then a parallel search on several threads, with a shared hash table, Lazy SMP and YBWC, in both apps ([evolution 11](stello-evolution/11-phases-5-9-threads.md)). |
| **Stello 3.1** | November 2026 | Fixes to stopped solves, clocks, search and browser workers; Computer vs Computer and an aligned desktop app; and more reliable match tools ([evolution 12](stello-evolution/12-stello-3-1-fixes-and-the-desktop-app.md)). Preserved natives (`engine=stello-v3`) remain testable. |
| **Stello 4.0** | November 2026 | The search core ported 1-to-1 from Rust 3.1 into C++20 ([`Stello.Cpp`](../Stello.Cpp)), adding zero-cost `throw Abort` exceptions and Emscripten `-fwasm-exceptions` / `-pthread` WebAssembly ([evolution 13](stello-evolution/13-stello-4-0-the-engine-in-cpp.md)). Preserved as `stello-v4`. |
| **Stello 5.0** | November 2026 | Runtime `x86-64-v3` AVX2 `flips`, incremental `PatternState`, WASM `-msimd128`, YBWC root splits with brother cuts, selective endgame transition, `egaroucid16 + mobility × 60`, and a `6,000`-position book (`trim`, `calclib`, DOE `expand`). Beats Stello 4.0 by **+58–84 Elo** ([evolution 14](stello-evolution/14-stello-5-0-speed-threads-search-and-book.md)). Preserved as `stello-v5`. |
| **Stello 6.0** | December 2026 | Zero-ZMM EVEX `v4` + GFNI bitboards and ternary `VPADDW` `PatternState`, dynamic `SplitNode` Helpful Master threads, unified `32 MiB` 4-way Hyatt-XOR TT, shallow NWS & recursive ProbCut, `TpgMoveState`, solver local mobility & selective pre-search, `stello16` + 2D mobility Tier 2 eval, and `60 s` `v6` book ([evolution 15](stello-evolution/15-stello-6-0-bugs-speed-threads-search-eval-and-book.md)). Preserved as `stello-v6`. |
| **Stello 7.0** | December 2026 | `SP01`–`SP05` search/speed/eval improvements (`+17` to `+32` Elo directly over `6.0`), `P5.1` linear evaluation, permanent AVX-512/AVX2 ISA containment (`stello_isa_containment`, `zmm = 0`), Windows `2 MiB` large memory pages by default, **Stello GGS**, and the `10,010`-position Format `v3` book with deviation-aware learning ([Release notes](16-release-notes.md), [evolution 16](stello-evolution/16-stello-7-0-speed-search-eval-ggs-book-and-matches.md)). |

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
    Near -- "yes" --> WLD["Endgame solver (selective pre-search + WLD):<br/>win, loss or draw?"]
    WLD --> Exact["Endgame solver:<br/>exact disc difference"]
    Exact --> Best
```

The time limit can stop the search at any point; the best move found so far is then played. In solve mode (`SearchLimits.Solve`) up to 6 plies of midgame search (`SOLVE_ORDERING_LOOKS = 6`) first order the moves, then selective pre-search and exact solving run. After a draw the exact pass is not needed. The app handles passes before it asks the brain for a move.

## Reading paths

- **Current Stello 7.0 architecture:** read chapters 01 to 16 in order.
- **Just the engine:** 01, 02, 03, 04, 05, 06, 07, 08, 09.
- **Just the opening book:** 01, 02 (square numbers), 10, 11, 12.
- **UI and application architecture:** 01, 13, 14, 15.
- **What's new & benchmark results:** [16 Release notes](16-release-notes.md).
- **How Stello evolved (2.0 → 7.0):** [Stello evolution](stello-evolution/README.md).
- **Tuning the engine:** [evolution 02](stello-evolution/02-measuring-the-engine.md) (how to measure a change), then [08](stello-evolution/08-phase-5-the-search.md), [14](stello-evolution/14-stello-5-0-speed-threads-search-and-book.md), [15](stello-evolution/15-stello-6-0-bugs-speed-threads-search-eval-and-book.md), and [16](stello-evolution/16-stello-7-0-speed-search-eval-ggs-book-and-matches.md) for what has been tried, with its measurements.

## How to view these documents

- **On GitHub:** diagrams and formulas are shown directly.
- **In VS Code:** open the Markdown preview (Ctrl+Shift+V). Formulas are shown by the built-in preview. The diagrams need the extension *Markdown Preview Mermaid Support* (`bierner.markdown-mermaid`).

The diagrams are written in [Mermaid](https://mermaid.js.org/), the formulas in LaTeX math, and the pictures are SVG files in the `images` folder.
