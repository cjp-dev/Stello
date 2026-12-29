# Stello evolution (from Stello 1 to Stello 7.0)

> [!NOTE]
> **Development history archive.** These chapters record how Stello evolved from Stello 1 (the C# port of the 1992 C++ program) through Stello 2.0, 3.0, 3.1, 4.0, 5.0, 6.0, and 7.0. For the **current architecture of Stello 7.0**, start at [the Stello brain](../README.md); for the latest summary and benchmark results, see [Release notes](../16-release-notes.md); for the original Stello 1 docs, see the [Stello 1 archive](../stello-1/README.md).

## Chapters

### Part 1: From Stello 1 to Stello 2.0

| # | Chapter | Content |
|---|---|---|
| 01 | [The goal and the plan](01-the-goal-and-the-plan.md) | Why Stello 2.0, the order of the work, the three engines, the gates, the working method, the timeline |
| 02 | [Measuring the engine](02-measuring-the-engine.md) | The benchmark tool: engine matches, the FFO endgame benchmark, the midgame benchmarks, the trainer's measurements, the baseline before 2.0 |
| 03 | [The Egaroucid port](03-the-egaroucid-port.md) | The C# port of Egaroucid, the reference engine: licence, C++ to C# file map, node-for-node parity, how to run it |
| 04 | [Stello 1 against Egaroucid](04-stello-1-against-egaroucid.md) | Matches, evaluation error, midgame quality and speed; what explained the gap |
| 05 | [Phases 0–2: the evaluation](05-phases-0-2-the-evaluation.md) | The frozen baseline, the training data, the C# trainer, the evaluation experiments, a larger evaluation that was not pursued |
| 06 | [Phase 3: the endgame solver](06-phase-3-the-endgame-solver.md) | Adapting Egaroucid's solver: what made it fast, what was dropped, the gate |
| 07 | [Phase 4: the release](07-phase-4-the-release.md) | The first 2.0 release in the apps, the book recalculated by Stello 2, the gates and the live check |
| 08 | [Phase 5: the search](08-phase-5-the-search.md) | Every search change, kept or rejected, with its matches; the book recalculated again; time odds; C++ against C# |
| 09 | [Results and what comes next](09-results-and-what-comes-next.md) | The final measurements of Stello 2.0 against Stello 1 and Egaroucid, and the next steps |

### Part 2: From Stello 2.0 to 3.1

| # | Chapter | Content |
|---|---|---|
| 10 | [Phases 0–4: the engine in Rust](10-phases-0-4-the-engine-in-rust.md) | Why Rust, the decisions, the frozen Stello 2.0, the port with node-for-node parity, the speed pass, the web app on WebAssembly, 3.0 against 2.0, and what comes next |
| 11 | [Phases 5–9: threads](11-phases-5-9-threads.md) | The shared hash table and the thread pool, Lazy SMP, YBWC, threads in the browser, the Threads setting, the final matches, and what comes next |
| 12 | [Stello 3.1: fixes and the desktop app](12-stello-3-1-fixes-and-the-desktop-app.md) | Search and clock fixes, the parity decisions, Computer vs Computer and the desktop, the match tools, and the final comparisons |

### Part 3: From Stello 3.1 to 4.0

| # | Chapter | Content |
|---|---|---|
| 13 | [Stello 4.0: the engine in C++](13-stello-4-0-the-engine-in-cpp.md) | The 1-to-1 C++20 core, controlled Rust vs Clang vs MSVC benchmarks, exception unwinding, scalar `flips()`, `.NET` FFI and Emscripten WebAssembly |

### Part 4: From Stello 4.0 to 5.0

| # | Chapter | Content |
|---|---|---|
| 14 | [Stello 5.0: speed, threads, search and book](14-stello-5-0-speed-threads-search-and-book.md) | Runtime `x86-64-v3` dispatch, incremental `PatternState`, WASM `-msimd128`, YBWC root splits & brother cuts, selective endgame, `egaroucid16 + mobility × 60`, `trim` / `calclib` / DOE book expansion, and 18 final matches |

### Part 5: From Stello 5.0 to 6.0

| # | Chapter | Content |
|---|---|---|
| 15 | [Stello 6.0: bugs, speed, threads, search, evaluation and book](15-stello-6-0-bugs-speed-threads-search-eval-and-book.md) | 19 bugs + 14 hardenings, zero-ZMM EVEX `v4`, dynamic `SplitNode` Helpful Master, unified 4-way TT, shallow NWS & recursive ProbCut, endgame local mobility & selective pre-search, `stello16` + 2D mobility Tier 2 eval, `60 s` `v6` book, and 36 final matches |

### Part 6: From Stello 6.0 to 7.0

| # | Chapter | Content |
|---|---|---|
| 16 | [Stello 7.0: speed, search, evaluation, GGS, book and matches](16-stello-7-0-speed-search-eval-ggs-book-and-matches.md) | `SP01`–`SP05` search/speed/eval, `P5.1` linear eval, ISA containment fix, large memory pages, Stello GGS, Format `v3` `10,010`-position book, and `38` timed + equal-hash FFO + `18` `std-level` matches (incl. `Edax FM 4.6`, `Kuroobi`, `neural-reversi`, and `Egaroucid 8.0.0`) |

## Working documents (`Plans/`)

- **Stello 1 port:** [Stello porting documentation.md](../../Plans/Stello%20porting%20documentation.md)
- **Stello 2.0:** [improve-stello-strength-plan.md](../../Plans/improve-stello-strength-plan.md) · [improve-stello-strength-findings.md](../../Plans/improve-stello-strength-findings.md)
- **Stello 3.0:** [making-stello-3-plan.md](../../Plans/making-stello-3-plan.md) · [making-stello-3-findings.md](../../Plans/making-stello-3-findings.md)
- **Stello 3.1:** [making-stello-3-1-plan.md](../../Plans/making-stello-3-1-plan.md) · [making-stello-3-1-findings.md](../../Plans/making-stello-3-1-findings.md)
- **Stello 4.0:** [Stello 4.0 C++ implementation.md](../../Plans/Stello%204.0%20C++%20implementation.md) · [Stello 4.0 C++ findings.md](../../Plans/Stello%204.0%20C++%20findings.md)
- **Stello 5.0:** [making-stello-5-0-plan.md](../../Plans/making-stello-5-0-plan.md) · [making-stello-5-0-findings.md](../../Plans/making-stello-5-0-findings.md)
- **Stello 6.0:** [making-stello-6-0-plan.md](../../Plans/making-stello-6-0-plan.md) · [making-stello-6-0-findings.md](../../Plans/making-stello-6-0-findings.md)
- **Stello 7.0:** [making-stello-7-0-plan.md](../../Plans/making-stello-7-0-plan.md) · [making-stello-7-0-findings.md](../../Plans/making-stello-7-0-findings.md)

---

[Back to the Stello 7.0 documentation](../README.md) · [Release notes](../16-release-notes.md) · [Glossary](../17-glossary.md) · [References](../18-references.md)
