# Content and State of the Stello Project (as of 2026-12-14)

> **Purpose:** Onboarding and context-kickstart document for AI chat sessions working on **Stello**.
> **Snapshot date:** 2026-12-14 · **Active branch:** `feature/stello-7.0` (branched from `main` / `v6.0` @ `9e39721`; **Phase 0 / Gate P0, Phase 1 / Gate S7, & Phase 2 / Gate T7 + Edax AVX Checkpoint #1 complete**) · **Shipped release on `main`:** **`v6.0`** (`df9ab21`, live at <https://othello.clauspedersen.net>; [docs/30-stello-6-0-bugs-speed-threads-search-eval-and-book.md](docs/30-stello-6-0-bugs-speed-threads-search-eval-and-book.md), [Plans/making-stello-6-0-findings.md](Plans/making-stello-6-0-findings.md)) · **Active milestone:** **Stello 7.0** ([Plans/making-stello-7-0-plan.md](Plans/making-stello-7-0-plan.md), [Plans/making-stello-7-0-findings.md](Plans/making-stello-7-0-findings.md)).

---

## 1. Project Overview & Origins

**Stello** is an Othello (Reversi) engine and application suite by Claus Pedersen (`cjp-dev`), licensed under **GPL-3.0-only** ([LICENSE](LICENSE), [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)), with the goal of reaching world-class playing strength across both Windows desktop (WPF) and browser (Blazor WebAssembly, live at <https://othello.clauspedersen.net>).

The codebase builds on three key pillars:
1. **Original Stello C++ (1992–1998):** Located in [Stello C++/](Stello%20C++/) (Visual C++ 6 / MFC app with engine sources in `BRAIN/` and legacy book `OPENING`). Supplied the original midgame search frame, response table, time control, and opening book format.
2. **Three world-class reference engines** (kept locally in git-ignored root folders):
   - **[Egaroucid-main/](Egaroucid-main/)** (Takuto Yamana, GPL-3.0-or-later): Inspiration for Stello's pattern evaluation, endgame solver, Multi-ProbCut, and training data. An exact single-thread C# port lives in [Stello.Net/Egaroucid.Engine/](Stello.Net/Egaroucid.Engine/), alongside C++ fixture/match harnesses in [Stello.Net/tools/Egaroucid.Reference/](Stello.Net/tools/Egaroucid.Reference/) and [Stello.Net/tools/Egaroucid.Runner/](Stello.Net/tools/Egaroucid.Runner/) (`engine=egaroucid-cpp`).
   - **[edax-reversi-master/](edax-reversi-master/)** (Richard Delorme, GPL-3.0): Upstream C Edax reference (`engine=edax` via `-xboard`) and source of the FFO #40–59 endgame benchmark positions (`problem/fforum-40-59.obf`).
   - **[edax-reversi-AVX-master/](edax-reversi-AVX-master/)** (Toshihiko Okuhara's AVX2 / AVX-512VL / BMI2 Edax v4.5.7 fork, GPL-3.0): Direct native reference (`engine=edax-avx`) and primary inspiration for Phase 2 bitboard, ternary eval, 64 KB stability, `SIMULLASTFLIP`, and zero-ZMM 256-bit EVEX (`v4`) optimizations.
3. **Detailed project documentation & plans:** How the engine works is documented in 32 chapters under [docs/](docs/README.md) (with [docs/01-overview.md](docs/01-overview.md) as the architectural entry point and [chapter 30](docs/30-stello-6-0-bugs-speed-threads-search-eval-and-book.md) detailing Stello 6.0), and every improvement cycle has paired plan/findings documents in [Plans/](Plans/).

---

## 2. Version History & Engine Iterations

Stello has evolved across C++, .NET/C#, Rust, and modern C++20:

| Version | Date | Implementation & Status | Key Milestone |
|---|---|---|---|
| **Stello C++** | 1992–1998 | Original MFC / Visual C++ 6 ([Stello C++/](Stello%20C++/)) | Hand-crafted eval, alpha-beta, solver, self-learning book |
| **Stello 1.0** | Sep–Oct 2026 | C# / .NET 10, frozen in `Stello.Engine.V1` | 1-to-1 port of C++ brain with bitboards + WPF & Blazor WASM apps |
| **Stello 2.0** | Nov 2026 | C# / .NET 10, frozen in `Stello.Engine.V2` | Trained `plus15` pattern eval (`stello-eval.bin`), Egaroucid-style solver, PVS + MPC; +501 Elo vs V1 (500 ms), +62 Elo vs Egaroucid port (500 ms) |
| **Stello 3.0** | Nov 2026 | Rust workspace ([Stello.Rust/](Stello.Rust/)) | 1-to-1 Rust port + speed pass (2.8–3.1× midgame, 1.75× FFO) + multi-threading (Lazy SMP + YBWC, seqlock TT) + Rust WASM; +78 Elo (1t) / +121 Elo (8t) vs V2 |
| **Stello 3.1** | Nov 2026 | Rust `3.1.0`, **frozen/preserved** as `stello-v3` | Solved-abort/clock/worker fixes, Computer vs Computer, desktop parity |
| **Stello 4.0** | Nov 2026 | C++20 `4.0.0`, **frozen/preserved** as `stello-v4` (`Stello.Cpp/ref/stello_engine_v4.dll`) | 1-to-1 port of Rust 3.1 to C++20 (`stello_version() = 40000`, ABI v3); 100% 1-thread node parity with 3.1, zero external deps, faster FFI & Emscripten WASM |
| **Stello 5.0** | Nov 2026 | Released (`v5.0` on `main`), **frozen/preserved** as `stello-v5` (`Stello.Cpp/ref/stello_engine_v5.dll`) | `x86-64-v3` AVX2/BMI2 dispatch + incremental `PatternState` + WASM `-msimd128`; YBWC root splits + brother cut + `(w+2)/4` Lazy SMP; 3-stage selective endgame `mpc-end`; Format v3 `egaroucid16 + mobility × 60` evaluation (`4.97` MAE / `6.74` RMSE); `6,000`-position `v5` book; **+58 to +84 Elo** vs 4.0, **+115 to +145 Elo** vs 2.0 |
| **Stello 6.0** | Nov–Dec 2026 | **Released (`v6.0` on `main` @ `df9ab21`, `6.0.0` / `stello_version() = 60000`, ABI v3)** | `19` bugs + `14` hardenings; zero-node `v4` 256-bit EVEX (`zmm = 0`), `VPADDW`, PGO & WASM `-msimd128`; dynamic `SplitNode`/`WaveSplitNode` + Helpful Master; unified `32 MiB` lockless 4-way TT + `eval1_nws`/`eval2_nws` + recursive ProbCut (`+70/+43` Elo) + `5D-TPG`; Phase 5 endgame + Phase 8 FFO (`#40–49` `9.227 s` 1t / `1.640 s` 8t / `1.439 s` 16t; `#50–59` `214.219 s` 1t / `33.086 s` 8t / `27.125 s` 16t); Tier 2 `stello16 + Format v4 2D mobility` on `237.45M` clean samples (`3.5655` `Split.Test` MAE); strict proof provenance + `60 s` `v6` book (`6,000` pos, `0` unsupported proofs). **Phase 8 (`36/36` timed matches + `6` FFO + `21` L1/L5/L10):** **`+102` to `+133` Elo (`1t`) / `+73` to `+122` Elo (`8t`)** vs `5.0`; **`+49` to `+274` Elo** (`100 %` LOS across all `6` conditions) vs `Egaroucid 7.8.4`; **`+5` to `+17` Elo (`1t`) / parity (`8t`)** vs `Edax 4.7` and `Edax AVX 4.5.7`; faster FFO than all external baselines; **`+30` to `+47` game Elo** vs `5.0` on non-selective L1/L5/L10 |
| **Stello 7.0** | In progress (Dec 2026) | `feature/stello-7.0` (**Phases 0, 1, & 2 complete**; [Plans/making-stello-7-0-plan.md](Plans/making-stello-7-0-plan.md), [Plans/making-stello-7-0-findings.md](Plans/making-stello-7-0-findings.md)) | Frozen `v6.0` reference (`engine=stello-v6`) + `v6.0-ref/` baselines; **Phase 1 Speed (`+3.2%` to `+6.1%` across 24 native suites, 100 % zero-node parity):** centre-distance permuted `PatternSet` weights, XMM-resident `last4..2` + `vpermq $0x55`, unified `end_local` (`7–13e`); **Phase 2 Threads (`+4.8%` `mid-d16 8t` / `+4.45%` `16t`, `deep24 d22 8t` `4.05×` scaling / `+16.8%` inf, `FFO #50–59` `30.690 s` `8t` / `25.671 s` `16t` `7.93×`, WASM `MT4 ffo-40-44` `+1.69%`, Gate T7 `50.6%` @ `500 ms` / `51.8%` `+13` Elo @ `2 s` vs P1, Edax AVX Checkpoint #1 **`51.1%` / `+8` Elo @ `500 ms 8t` [`+13` vs `v6.0`] & `51.7%` / `+12` Elo @ `500 ms 1t`**):** L2-resident `64 KiB` ABDADA `InFlightTable`, Stockfish-style completed-root Lazy SMP vote, owner-abort broadcast + worker `clock()`/`StopSignal` elision & pool lock reduction; next: Phases 3–7 |

---

## 3. Repository Structure & Architecture

### Top-Level Folders

| Path | Tracked in Git? | Role |
|---|---|---|
| [Stello.Cpp/](Stello.Cpp/) | Yes (`build/`, `out/`, `*.prof*` ignored) | **Active C++20 search engine** (`stello_core`, `stello_engine` FFI DLL, `stello_wasm` ST/MT, `stello-cpp` CLI w/ `microbench`, `cmake/build_pgo.cmd`, CTest & WASM Node test suite, `ref/stello_engine_{v4,v5,p5,t2,...}.dll`) |
| [Stello.Net/](Stello.Net/) | Yes (`bin/`, `obj/`, generated `wwwroot/engine*` ignored) | **.NET 10 solution** ([Stello.Net.slnx](Stello.Net/Stello.Net.slnx)): apps, C# engine wrapper, book/game/eval code, frozen baselines, tools, xUnit tests |
| [Stello.Rust/](Stello.Rust/) | Yes (`target/`, `pkg/` ignored) | **Frozen Stello 3.1 Rust workspace** (`stello-core`, `stello-ffi`, `stello-wasm`, `stello-cli`); kept only as `engine=stello-v3` reference |
| [Stello C++/](Stello%20C++/) | Yes | Original 1992–1998 MFC C++ program and legacy `OPENING` book |
| [docs/](docs/README.md) | Yes | 32-chapter technical & historical documentation + `docs/stello-1/` archive |
| [Plans/](Plans/) | Yes (`*.games.jsonl` ignored) | Design plans, findings logs ([making-stello-5-0-findings.md](Plans/making-stello-5-0-findings.md), [making-stello-6-0-plan.md](Plans/making-stello-6-0-plan.md), [making-stello-6-0-findings.md](Plans/making-stello-6-0-findings.md), [making-stello-7-0-plan.md](Plans/making-stello-7-0-plan.md), [making-stello-7-0-findings.md](Plans/making-stello-7-0-findings.md)), and `benchmark-results/` JSON/MD reports (`v6.0-ref/`, `v5.0-ref/`, `v4.0-ref/`, `v3.0-ref/`) |
| [external/GameShell/](external/GameShell/) | Submodule | Shared UI shell for `Stello.Web` (clone with `--recurse-submodules`) |
| [Training data/](Training%20data/) | **No (gitignored)** | Raw Egaroucid training datasets (`~7.54` GB), `stello-bin/` (`7.91` GB), `stello-bin-v6/` (`7.91` GB), `stello-a1-v6/` (`0.41` GB), `stello-v6-flagship/` (`5.32` GB), and MPC CSV fits (`~29.1` GB total) |
| [Egaroucid-main/](Egaroucid-main/) | **No (gitignored)** | Local Egaroucid source & `bin/resources/` (used by `Egaroucid.Engine.Tests`, `Egaroucid.Reference`, & `Egaroucid.Runner`) |
| [edax-reversi-master/](edax-reversi-master/) | **No (gitignored)** | Local C Edax source (`wEdax-native.exe`) & FFO problem files |
| [edax-reversi-AVX-master/](edax-reversi-AVX-master/) | **No (gitignored)** | Okuhara's AVX Edax v4.5.7 fork (`wEdax-avx-native.exe`) |

### Architecture: One Engine, Two Languages

`Stello.Engine` (C#) owns the board/rules/game record (`Board`, `Square`, `Move`, `Game`), opening book (`OpeningBook`, `BookTracker`, `BookLearner`, `BookRecalculator`, `BookTrimmer` [exact `[lo, hi]` interval proof propagation], `BookCalclib`, `BookExpander`, `BookDeviationCache`, `BookFiller`, `BookPanel`, `BookExitRepair`), and `ComputerPlayer`. Search calls cross a narrow **C ABI v3** (`StelloNative.cs` → `stello_engine.dll` on Windows/POSIX) or run in browser **Web Workers** (`wwwroot/engine` single-threaded and `wwwroot/engine-mt` Emscripten `-pthread -msimd128` with shared memory).

**`Stello.Cpp/src/` modules:**
- `core/` (`board`, `square`, `bits`, `cpu`, `version`, `compiler`): 16-byte bitboard `Board`, parallel prefix `bits.hpp`, runtime CPUID dispatch (`CpuTier { Portable, V3, V4 }` via `has_sse42()`, `has_avx2_bmi2()`, `has_avx512_v4()`, `has_gfni()`, overridable via `--cpu auto|portable|v3|v4`), `STELLO_VECTORCALL`, and `STELLO_TU_HAS_AVX512_V4`.
- `eval/` (`gzip`, `patterns`, `patterns_bmi2`, `symmetry`, `weights`): Zero-dependency RFC 1951/1952 DEFLATE/gzip decompressor; `PatternSet` (`classic11`, `plus15`, `egaroucid16`, `stello16`) using centre-distance permuted packed ternary weights (`(2*row-7)^2 + (2*col-7)^2`) and a single ternary `alignas(32) uint16_t features[64]` `PatternState` (128 B = `4 × ymm`) with baked sub-table offsets, sparse `all_1_state_`/`all_2_state_` init, even/odd-interleaved `int32_t` packed pair weights (`sum_gather_avx2_vpaddw` `VPADDW` + `VPGATHERDD` on x64 AVX2/V4 guarded by `packed_vpaddw_safe()`, `sum_flat_scalar<OddSlot>` + `SiblingBaseline` on native `Portable`, `advance_lanes_wasm` + `sum_local_wasm<OddSlot>` on WASM), BMI2 `PEXT` `sum_pext_pair`, `eval::raw_skip_threshold` unscaled leaf comparisons, and Format v2 / v3 / **v4** (`EvalWeights` with Format v4 single-lookup `48 × 48` coarse 2D joint mobility per stage).
- `search/` (`engine`, `engine_impl.hpp`, `eval_avx2_detail.hpp`, `inflight.hpp`, `kernel.hpp`, `kernel_impl.hpp`, `search_portable.cpp`, `search_v3.cpp`, `search_v4.cpp`, `microbench.hpp`, `microbench_impl.hpp`, `pool`, `ybwc`, `ybwc_impl.hpp`, `ordering`, `table.hpp`, `table.cpp`, `time`, `limits`, `options`):
  - Tri-tier `Kernel<cpu::CpuTier>` (`Portable`, `V3` AVX2+BMI2+`-mno-avx512f`, `V4` 256-bit EVEX AVX-512VL/CD/DQ/BW + GFNI with `-mprefer-vector-width=256` / `/arch:AVX512 /vlen=256` and `zmm = 0`), dispatched once via `STELLO_TIER_DISPATCH`.
  - Iterative deepening PVS, recursive Multi-ProbCut (`ProbCutErrors`, `PROBCUT_MAX_LEVEL = 2`), `hash_move`-first search before `eval_and_sort` + `1/2`-move bypass, leaf wipeout detection (`WIN_SCORE + 64`), `eval1_nws`/`eval2_nws` + `look == 2` static 5-mask priority ordering, ETC parent TT lower-bound store (`cost = 0`), branchless child rank-sort (`ordering.cpp`), flip caching + `known_legal` pass-through, unified `32.0 MiB` (`hb=19`, `2,097,152`-entry) lockless 4-way 64 B Hyatt-XOR dual-bound TT (`std::atomic_ref<uint64_t>`) with AVX2 non-temporal clear, persistent L2-resident `64 KiB` (`8,192`-slot) lockless ABDADA `InFlightTable` (`inflight.hpp`, `nullptr` at `1t` & in `Solve`), dynamic stack `SplitNode`/`WaveSplitNode` + Helpful Master (`open_splits_count` fast filter, single-lock `wait_split`, idle-boundary state sync, owner-abort broadcast with zero worker `clock()`/`StopSignal` polls) + diversified Lazy SMP (`SPLIT_MAX_SLAVES = 4`, `YBWC_MID_MIN_DEPTH = 5`) with Stockfish-style completed-root consensus vote on timed midgame stops, 3-stage full-window `[-64, +64]` selective endgame (`mpc-end`) before `for_solver_capped` WLD/Exact admission, and `TpgMoveState` `TimePerGame` instability/drop extension + once-per-move heuristic early exit (restoring original `s.hard_limit_ms` at selective-endgame handover).
  - Built-in `__rdtsc()` `microbench` suite covering 17 primitives across `portable`, `v3`, and `v4`.
- `endgame/` (`search`, `search_impl.hpp`, `last`, `last_impl.hpp`, `bits`, `bits_avx2.hpp`, `bits_avx512.hpp`, `stable`, `local`): Single-cache-line `LR_MASK[64]`, AVX2 `flips_avx2_v128_smartclr`, `legal_and_potential_avx2`, 256-bit EVEX `flips_avx512cd`, single-permute `_mm256_permute4x64_epi64(..., 0x55)` V128 `oo` broadcast, `legal_moves_avx512`, `legal_and_potential_avx512`, GFNI `horizontal_mirror_gfni`, WASM `UPPER_RAYS_128` `flips` + `wasm_i8x16_shuffle` `legal_moves`, compact 64 KB `g_edge_table[65536]` + AVX2/AVX-512VL `stable::of` & `transpose`, 3-lookup BMI2 `simul_last_flip_bmi2` + `noexcept` XMM-resident `last4_fast_xmm..last2_fast_xmm` (`STELLO_VECTORCALL`, `V3`/`V4`) & `last1_fast` with `7→6` direct `end_local → end_fast` reply-mask handoff, incremental `PatternState` across `14–19e` ordering (`4B`), unified `7–13e` `end_local` with Edax-fast local mobility ordering (`2A`) & direct `end_deep → end_local` dispatch, `Solve`-mode warm-up (`looks=6`), selective MPC pre-search (`empties>=20`, `SEL_MPC=14, SEL_LOCAL=9`), `RootMoveBounds` + `±2` aspiration (`1A/3C`), `YBWC=14/SLAVES=4/TODO=2`, and per-worker `LocalTable`.
- `ffi/` (`stello_ffi`) & `wasm/` (`protocol`, `threads`, `wasm_exports`, `stello_wasm.js`) & `cli/` (`stello-cpp`).

**`.NET 10` projects in [Stello.Net/Stello.Net.slnx](Stello.Net/Stello.Net.slnx) (13 projects):**
- **Apps & shared UI:** `Stello.App` (MVVM view models, serialized `_transitionGate`, clock/dialog hardening), `Stello.Net` (WPF Windows app, settings in `%AppData%\Stello`), `Stello.Web` (Blazor WASM app w/ Worker cancellation & move validation hardening).
- **Engine & tests:** `Stello.Engine`, `Stello.Engine.Tests` (**539** tests), `Stello.Net.Tests` (**129** tests, incl. `MainViewModelTests`, `SettingsAndBookTests`, `WebHostTests`, and `"Stello Version 6.0"` `AboutInfo` check).
- **Frozen/reference engines (tools & tests only):** `Stello.Engine.V1`, `Stello.Engine.V2`, `Egaroucid.Engine`, `Egaroucid.Engine.Tests` (**133** passed / **8** optional skipped `TaggedV30_*`).
- **CLI tools:** `tools/Stello.BookTool`, `tools/Stello.Benchmark`, `tools/Stello.Trainer` (plus non-solution C++ harnesses `tools/Egaroucid.Reference` and `tools/Egaroucid.Runner`).

**Key data assets in [Stello.Net/Book/](Stello.Net/Book/):**
- `stello-eval.bin` (`8,921,653` B / `8.51` MiB; Format v4 `stello16` 64-slot `4 × ymm` + `48 × 48` 2D mobility × 60 stages, trained on Tier 2 `237.45M` clean corpus + `10M/d` background with `post_k30_strict` & `--coord-round`; untouched Stage 0 `Split.Test` MAE **`3.5655`**, `d=0/1` regret **`2.346`**, legacy `4.96` MAE / `6.72` RMSE, embedded at C++ build time by [embed_eval.cmake](Stello.Cpp/cmake/embed_eval.cmake)).
- `opening-book.txt` (`358,368` B) & `opening-book.bin` (`110,060` B raw / `38,300` B gzip / `31,865` B brotli / `146,748` Base64 chars; `OpeningBook.EngineVersion = 6`; `6,000` canonical positions, `12,787` moves, `6,666` leaves all at `60s:v6`, `0` unsupported proofs, `0` unlinked known links, `2,034` preferred-leaf exits). Copied byte-identically into WPF `Data/OPENING` and Web `wwwroot/data/OPENING.bin`.
- `opening-book-stello1.txt` (frozen book for `stello-v1` matches).

---

## 4. Training Data & Evaluation (`Training data/` & `Stello.Trainer`)

The local git-ignored folder **[Training data/](Training%20data/)** (`~29.1` GB total) holds the datasets downloaded from <https://www.egaroucid.nyanyan.dev/en/technology/train-data/> (redistribution forbidden by Egaroucid's terms) and Stello's pre-converted and deep-minimax-relabeled binary training files:

| Path | Contents | Details |
|---|---|---|
| `Egaroucid_Train_Data/0001_egaroucid_7_5_1_lv17/` | `1.64` GB (`26` `.txt` files) | 25.5M positions with final scores (Egaroucid 7.5.1 self-play at level 17) |
| `Egaroucid_Train_Data_v0002_0/` & `..._v0002_1/` | `5.90` GB (`5,200` files total) | 52M full game transcripts (`f5d6` format) from Egaroucid 7.8.0 vs Edax 4.5.5 at level 11, after 8–59 random opening moves |
| `stello-bin/` | `7.91` GB (`174` `.bin` files + `manifest.txt`) | Legacy Phase 5 conversion (2026-10-31): **499.5M positions** (`479.6M` train, `10.0M` val, `10.0M` test — retained strictly as a historical regression diagnostic) |
| `stello-bin-v6/` | `7.91` GB (`174+` `.bin` files + `manifest.txt`) | Phase 6 Stage 0 conversion (`--split-mode v6`, **499,512,335** positions): ply-8 D4-canonical opening-family disjoint **Train (`469.16M`)**, **Validation (`9.99M`)**, **Test (`10.22M`)**, and **Mpc (`10.13M`)** |
| `stello-a1-v6/` | `0.41` GB (`513` files) | Track A1 deep relabels (`7.90M`), `250k` self-play/book/pass roots (`1.08M`), sibling groups (`1.62M` children), and `test-regret-v6.sib` (`1,505` roots / `14,824` children) — `0` overlaps with `Split.Test` |
| `stello-v6-flagship/` | `5.32` GB (`1,946` files) | Tier 2 flagship corpus (**`237,445,512`** D4-deduped Train/Validation records: `113.58M` relabeled `s01..s03`, `92.27M` self-play/book/pass roots `s01..s09`, `31.60M` sibling children) — `0` overlaps with `Split.Test` |

`Stello.Trainer` ([TrainerProgram.cs](Stello.Net/tools/Stello.Trainer/TrainerProgram.cs)) runs multi-threaded Adam & coordinate-rounding optimization in C# (`convert`, `relabel-a1`, `selfplay-a1`, `regret-set-v6`, `crosscheck-a1`, `verify-split-v6`, `train`, `eval-regret`, `audit-2b`, `report`, `size`, `mpc`, `mpc-end`) to produce `stello-eval.bin` and MPC models.

---

## 5. .NET Tools (`Stello.Net/tools/`)

- **[Stello.Benchmark](Stello.Net/tools/Stello.Benchmark/Program.cs):**
  - `match`: Two-game-per-start matches (`--a`, `--b`, `--starts` defaulting to `Data/starts-v6.txt` with `587` prefix-free starts / `1,174` games, `--max-starts`, `--workers`, `--name`, `--resume`). Supports `engine=stello` (active C++), `stello-v6`, `stello-v5`, `stello-v4`, `stello-v3`, `stello-v2`, `stello-v1`, `stello-lib` (`lib=...`, `sha256=...`), `egaroucid`, `egaroucid-cpp`, `edax`, `edax-avx`, plus `std-level` (FlipMind Level `1, 5, 10` paired eval comparison), `opt=<key>=<value>` A/B switches, `threads=`, `hash-bits=`, `book=`, `eval=`. Tracks `ElapsedA`, `ElapsedB`, and `FirstOverrun` (`TimePerGame` clock overruns) and reports separate paired flag-adjusted scores/Elo/LOS alongside ordinary disc results and Pair-Disc-sum W/D/L scores (`std-level`) in `.md`/`.json` reports and `.games.jsonl` (`Plans/benchmark-results/`, git-ignored).
  - `solve-bench`: FFO endgame benchmark (`--from`/`--to`, `--compare <ref.json>`, supports external C/C++ engines).
  - `mid-bench`: Fixed-depth midgame benchmark (`--depth`, e.g., `Data/midgame.txt` `100` roots and `Data/midgame-deep.txt` `24` pure-midgame `48/42/36`-empty roots), `--compare <ref.json>` for strict node/move/score parity checks.
  - `eval-compare`, `mid-quality` (per-side `threads=` and `hash-bits=`), `make-starts` (`--prefix-free`), `make-positions`, `make-exact`, `parity-data`.
- **[Stello.BookTool](Stello.Net/tools/Stello.BookTool/Program.cs):**
  - `import`, `format`, `build`, `verify` (strictly fails on any warning), `repair` (`BookTrimmer` interval proof provenance), `stats` (exits, unlinked links, direct vs unsupported proofs), `trim`, `recalc`, `calclib`, `expand` (`--priority doe|uncertainty`), `fill` (`--verify-beats`), `make-panel` (family-disjoint shallow panels), `exits`, `exit-repair`, `compare`, `match` (`--log-games`, book moves/game, time saved) with persistent `.devcache.txt` caching.
- **[Stello.Trainer](Stello.Net/tools/Stello.Trainer/TrainerProgram.cs):**
  - `convert` (`--split-mode v6`), `relabel-a1`, `selfplay-a1`, `regret-set-v6`, `crosscheck-a1`, `verify-split-v6`, `train` (multi-shard, `--pair-weight`, `--mobility 2d`, `--parity-shrink`, `--lr-mode egaroucid`, `--coord-round`), `eval-regret`, `audit-2b`, `report`, `size`, `mpc`, `mpc-end`.

---

## 6. Environment, Toolchain & Stello 5.0 / 6.0 Results Summary

- **Primary machine:** Windows x64, **AMD Ryzen 7 7800X3D** (8 physical cores / 16 logical threads, Zen 4, 96 MB 3D V-Cache L3, AVX2 + BMI2 + fast 1-cycle `pext` + AVX-512VL/CD/DQ/BW/VNNI + GFNI) + **NVIDIA GeForce RTX 4080**.
- **Toolchain:** `.NET 10 SDK` (`10.0.401`) + `wasm-tools`, `CMake 3.31` + `Ninja 1.12`, `Clang/LLVM 23.1.5` (default for `.NET` FFI via `build_ffi.cmd`), `MSVC 19.44` (VS 2022 BuildTools), `Emscripten SDK` (`emsdk` via `build_wasm.cmd`/`build_wasm.sh`), `Node.js v24.19.0`.
- **Current verified release status (`v6.0` / `6.0.0` `60000` on `main` @ `df9ab21`, `0` warnings everywhere, `zmm = 0` across all native binaries):**
  - C++ (`ctest` across all 5 presets `clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized`): **3/3 CTest targets (`77/77` `stello_tests`, `stello_cli_version`, `stello_cli_microbench`)** passed (`0` ASan/UBSan findings; `stello-cpp 6.0.0 (60000)`).
  - `.NET` (`dotnet build -c Release -warnaserror -p:StelloWasmThreads=required`): `0` warnings, `0` errors; `Stello.Engine.Tests` **`539/539`**, `Stello.Net.Tests` **`129/129`**, `Egaroucid.Engine.Tests` **`133` passed / `8` optional skipped (`TaggedV30_*`)**.
  - WASM (`node --test Stello.Cpp/tests/wasm/engine.test.mjs Stello.Cpp/tests/wasm/engine-mt.test.mjs`): **20/20** passed (`/^6\.\d+\.\d+$/`; `ST` `9,246,420` B raw / `8,992,990` B brotli; `MT` `9,281,907` B raw / `9,003,529` B brotli).
  - Live deployment (<https://othello.clauspedersen.net>, Azure Static Web Apps workflow `49089531798`): verified `"Stello Version 6.0"`, `/docs` milestone preface & Chapters `30–32` ordering, `0` console errors, `crossOriginIsolated = true` (`SharedArrayBuffer` enabled, `16` threads), and live book/board reply (`1. d3 c5`).

### Stello 5.0 Summary (Shipped on `main` / `v5.0` — [Plans/making-stello-5-0-findings.md](Plans/making-stello-5-0-findings.md))
- Delivered AVX2/BMI2 `v3` dispatch + WASM `-msimd128`, YBWC root splits + Lazy SMP `(w+2)/4`, 3-stage selective endgame `mpc-end` (`+10` / `+22` Elo at 500 ms / 2 s), Format v3 `egaroucid16 + mobility × 60` (`4.97` MAE / `6.74` RMSE), and the `6,000`-position `v5` book (`55.0%` vs 4.0 book). Beat Stello 4.0 by **+58 to +84 Elo**, Stello 2.0 by **+115 to +145 Elo**, and Egaroucid C# port by **+211 / +109 / −1 Elo** (100 / 500 / 2,000 ms).

### Stello 6.0 Released (`main` / `v6.0` @ `df9ab21`, Phases 0–8 Complete — [Chapter 30](docs/30-stello-6-0-bugs-speed-threads-search-eval-and-book.md), [Plans/making-stello-6-0-findings.md](Plans/making-stello-6-0-findings.md))
- **Phase 0 (`3cdcc91` — Harnesses, `microbench`, & `starts-v6.txt` Baselines):**
  - Preserved `stello-v5`, added `engine=edax` / `edax-avx` / `egaroucid-cpp` harnesses (`hash-bits=21` for external engines vs `19` for Stello), added prefix-free `Data/starts-v6.txt` (`587` starts / `1,174` games), added `stello-cpp microbench`, and recorded `Plans/benchmark-results/v5.0-ref/`.
  - **External FFO `#40–49` & `#50–59` baselines (`hash-bits=21` vs Stello 5.0 `19`):** `egaroucid-cpp` solved `#40–49` in **`9.470 s` (`512.6M` nodes)** 1t / `2.380 s` (`729.0M` nodes) 8t and `#50–59` in `325.7 s` (`15.54B` nodes) 1t / `50.33 s` (`15.86B` nodes) 8t; `edax-avx` solved `#40–49` in `11.496 s` (`81.18M` nps) 1t / **`2.034 s` (`485.57M` nps)** 8t and `#50–59` in **`253.0 s` (`93.43M` nps)** 1t / **`38.49 s` (`637.50M` nps)** 8t; Stello 5.0 baseline was `16.664 s` 1t / `3.114 s` 8t (`#40–49`) and `559.6 s` 1t / `105.1 s` 8t (`#50–59`).
  - **All 30 `starts-v6.txt` baseline matches (`35,220` games vs Stello 5.0, 100 / 500 / 2,000 ms):** Stello 5.0 vs `v4` `+65` to `+93` Elo; vs `v2` `+111` to `+168` Elo; vs `v1` `+621` to `+696` Elo; vs `egaroucid-cpp` `+175 / +35 / −55` Elo (1t) and `−14 / −36 / −13` Elo (8t); vs `edax` `−81 / −87 / −89` Elo (1t) and `−89 / −86 / −63` Elo (8t); vs `edax-avx` `−103 / −91 / −93` Elo (1t) and `−94 / −91 / −58` Elo (8t).
- **Phase 1 (`9f8c214` — Bug Fixing):**
  - Fixed all **19 confirmed bugs** (`C1–C6` in C++, `N1–N13` in .NET/Web/CLI) plus **14 defensive hardenings** (`1C.1–1C.14`), with full unit/WASM/CTest regression coverage (`C3` root move preservation also cut losing-handover nodes in `midgame-handover-depth12` from `303.63M` to `297.05M` with identical moves/scores).
- **Phase 2 (`b0aeaf7` & addendum `5e9dc80` — Zero-Node-Change Speed Pass):**
  - **`microbench` (`v4` vs Phase 0 `v3`, cycles):** `flips` **`4.08`** (`−35.7%`), `solve_1` **`6.95`** (`−13.0%`), `legal_moves` **`8.07`** (`−13.0%`), `legal_and_potential` **`9.63`** (`−39.3%`), `stable_of` **`13.69`** (`−56.0%`), `horizontal_mirror` **`0.37`** (`−88.5%` vs `v3`), `eval_sum` **`116.90`** (`−28.0%`), `eval_after_move` **`141.53`** (`−13.2%`), `eval_advance` **`6.61`** (`−76.9%`). Portable `eval_sum` improved from `167.40 → 140.17` cyc (`−16.3%`).
  - **`.NET` FFI vs `v5.0-ref/` (`hash-bits=19`):** `mid-bench` `d10` `0.229 s` (`+3.5%`), `d12` `0.587 s` (`+7.6%`), `d14` `1.646 s` (`+8.2%`), `d16` `4.333 s` (`+5.0%`), `d16-8t` `1.420 s` (`+7.5%`), `d16-16t` `1.363 s` (`+4.6%`), `handover-d12` `3.872 s` (`+17.0%`); `solve-bench` `ffo-40-49` `1t` **`14.1 s` / `76.04M` nps (`+18.4%`, `10/10` identical)**, `8t` **`2.591 s` / `447.56M` nps (`+20.2%`)**, `16t` **`2.172 s` / `607.70M` nps (`+21.0%`)**; `ffo-50-59` `8t` **`90.2 s` (`+16.5%`)**, `16t` **`70.8 s` / `568.78M` nps (`+31.5%`)**.
  - **WASM Node.js:** `ST 1t` `mid-d10` **`329.4 ms` (`+14.2%`)**, `mid-d12` **`871.2 ms` (`+13.9%`)**, `ffo-40-44` **`2913.5 ms` (`+2.8%`)**; `MT 4t` `mid-d10` **`262.6 ms` (`+10.9%`)**, `mid-d12` **`579.5 ms` (`+12.1%`)**, `ffo-40-44` **`1072.2 ms` (`+3.2%`)**.
  - **`100 ms` `1t` verification match vs `stello-v5` (`1,174` games):** `49.1%` (`47.4–50.8%`, `0.0 ± 0.2` discs/g), **`21.10M` vs `19.23M` nps (`+9.7%`)**, avg depth `17.36` vs `17.29`, first solve `20.6` vs `20.4`, max move time `104` vs `125 ms`.
  - **Addendum (`5e9dc80`):** Kept `7→6` reply-mask handoff (`+0.83%` FFO `#40–49`), `sum_gather_avx2_vpaddw` `VPADDW` (`+1.09–1.96%` `v4` midgame), and `Portable`-only sibling-delta evaluation (`+1.40–2.34%`) with exact 1t node parity.
- **Phase 3 (`b2b0452` & review `88c59a0` — Threads):**
  - Fixed all 4 threading bottlenecks (`idle()` split guard, incremental `PatternState` in `MidgameChild`, thread-local node counting, decoupled pool locks), replaced wave allocations with dynamic stack `SplitNode`/`WaveSplitNode` + **Helpful Master** work-stealing, locked `SPLIT_MAX_SLAVES = 4` & `YBWC_MID_MIN_DEPTH = 5` + diversified Lazy SMP, and landed post-review safety fixes (nested stop forwarding, `PendingException`, single 64-bit atomic `live_best`).
  - **Benchmarks (`clang-release`, `v4`, `hb=19`):** `FFO #40–49` `8t` `2.284 s` med (`+12.3%` vs P2, `+36.3%` vs `v5.0`) / `16t` `1.928 s` (`7.23×` vs P3 `1t` `13.94 s`); `FFO #50–59` `8t` `79.29 s` (`+16.5%`) / `16t` `68.83 s` (`+8.1%`); `mid-d16` `8t` `1.221 s` (`+16.0%`); WASM `MT4` `mid-d10` `180.1 ms` (`+48.7%` vs P2), `mid-d12` `424.1 ms` (`+37.6%`), `ffo-40-44` `933.0 ms` (`+13.7%`).
  - **Gate P3 `8t` matches vs Phase 2 (`1,174` games each):** `500 ms` **`53.2%` / `+22` Elo (`+9..+36`, LOS `99.9%`)**; `2,000 ms` `51.1%` / `+8` Elo (`−4..+20`, LOS `90.4%`).
- **Phase 4 (`2220202`..`e55282e` — Search):**
  - **Item 1 (`2220202`, `df53e55`):** `hash_move`-first search before `eval_and_sort` + `1/2`-move bypass (`−2.0–4.8%` `1t`, `−2.7–3.0%` nodes) and immediate leaf wipeout recognition (`WIN_SCORE + 64`).
  - **Item 2 (`9cd7a6f`, `bb8bded`):** Merged midgame+endgame TTs into one **`32.0 MiB`** (`hb=19`, `2,097,152`-entry) lockless 4-way dual-bound Hyatt-XOR TT (`deep24 d20/d22 8t` `−6.4% / −1.6%` ms, `mid-quality 200 ms` disc loss `0.54 → 0.47`; `500 ms` `+4` / `2 s` `+1` Elo within CI).
  - **Item 3 (`2961a05`, `0a02d7d`):** Dedicated `eval1_nws`/`eval2_nws` + `look == 2` NWS static 5-mask priority ordering (`−32.9–41.0%` `1t` / `−38.2–40.0%` `8t`, `deep24` EBF `1.639 → 1.584`, Gate P4 **`53.5%` / `+25` Elo [`+10..+39`]** @ `500 ms`, **`54.1%` / `+28` Elo [`+8..+50`]** @ `2 s`); coarser resolution (`3B`) and fail-soft re-search (`3C`) rejected.
  - **Item 4 (`baf118c`, `29e47a6`, `8bc410d`):** Midgame ETC parent TT lower-bound store (`cost = 0`) + recursive midgame ProbCut (`PROBCUT_MAX_LEVEL = 2`, cutting `deep24 d22 1t` by **`−82.75%` ms / `−84.24%` N**, `8t` `−73.68%` ms, `d20→d22` EBF `1.585 → 1.366`, Gate P4 **`59.9%` / `+70` Elo [`+55..+85`]** @ `500 ms`, **`56.2%` / `+43` Elo [`+24..+63`]** @ `2 s`) + post-stage-4 `TimePerGame` WLD/Exact admission & `for_solver_capped`; `+2`-ply ID / aspiration / PV extension (`4C`) rejected.
  - **Item 5 (`79d5f0f`, review fixes `52de969`, review matches `e55282e`):** Kept **`5D-TPG`** (`TimePerGame` dynamic instability/score-drop extension + once-per-move one-ply-shallower heuristic NWS early exit): **`618.5/1,174` (`52.7%`, `+19` Elo [`+7..+30`], LOS `99.9%`)** @ `15 s/game` (`7.84` vs `6.83 s/g`) and **`316.5/600` (`52.7%`, `+19` Elo [`+3..+36`], LOS `98.8%`)** @ `30 s/game` (`15.12` vs `13.19 s/g`); rejected `5A`, `5B-1/2/3a/3b/4`, `5C`, `5D-TPM`, and `5E`. Commit `52de969` restored `s.hard_limit_ms = budget.hard_ms` on selective-endgame handover, pinned named `g21e24`/`g21e28`/`g01e48`/`g23e28`/`g24e28` regression tests, and added `TimePerGame` clock-overrun & flag-adjusted tracking in the `.NET` match runner; commit `e55282e` recorded the 5 post-review `15 s/game` screening/ablation matches (`1,174` games each, `0/0` overruns), confirming the handover fix (`49.4%` / `−4` Elo at `7.2` vs `7.9 s/g`), leaving Candidates A (`49.9%`) and B (`50.8%`) unpromoted, showing early exit `+9` Elo (`96.0%` LOS, saving `0.2 s/g`), and beating equal-time `fixed_128` at `7.2 s/g` (`50.9%` / `+6` Elo, `87.4%` LOS).
- **Phase 5 (`ce0fe7e` — Endgame Solver):**
  - Landed `RootMoveBounds` (`1A`), `7–13e` Edax-fast local mobility ordering (`2A`, `-12.95%` `#40–49` / `-11.91%` `#50–59` nodes), `Solve`-mode warm-up (`looks=6`, `3A`), selective MPC pre-search (`empties>=20`, `3B`) + `±2` aspiration (`3C`) + stage-dependent floors (`SEL_MPC=14, SEL_LOCAL=9`, `3D`), and `14–19e` incremental `PatternState` ordering (`4B`, `-32.32 s` `#50–59 1t`); retained `YBWC=14, SLAVES=4, TODO=2`.
  - **FFO speed (all exact):** `FFO #40–49` `1t` **`8.810 s` (`599.8M` N, `-47.6%` vs P4)** / `8t` **`1.531 s`** / `16t` **`1.355 s`**; `FFO #50–59` `1t` **`221.95 s` (`13.67B` N, `-58.2%` vs P4)** / `8t` **`42.04 s` (`+8.2%` inf., `3.79×` faster than P4)** / `16t` **`26.17–27.66 s`** (beating native Egaroucid across `1t/8t/16t`); paired `starts-v6.txt` matches vs P4: **`+15` Elo (`52.2%`)** @ `500 ms 1t` and **`+13` Elo (`51.9%`)** @ `2 s 1t`.
- **Phase 6 (`788f903`, `15236c0`, `5870665`, `d5ffcb4`; closed `54c94e0` — Evaluation):**
  - Built disjoint Stage 0 `stello-bin-v6` (`499.5M`) and Tier 2 `stello-v6-flagship` (`237.45M` deep `d14`/`d12`/exact self-play/relabels/siblings, `0` `Split.Test` overlaps), switched weights to `stello16` + Format v4 single-lookup `48 × 48` 2D mobility (`--mobility 2d`), pairwise sibling loss (`--pair-weight 1.0`), `post_k30_strict` same-parity shrinkage, `--lr-mode egaroucid`, and `--coord-round on`.
  - **`Split.Test` (`231,671` pos / `1,505` roots):** `3.5655` MAE / `4.8154` RMSE, `d=0/1 / 2 / 3` regret **`2.346 / 1.673 / 1.344`** (`51.10%` Best@1, `84.52%` Top-3 Rank). Disjoint `Split.Mpc` validated conservative shipped MPC unchanged.
  - **Equal `clang-release` matches vs frozen Phase 5 `stello_engine_p5.dll`:** **`+48` Elo (`56.9%`, `100.0%` LOS)** @ `500 ms 8t` (`600` g), **`+33` Elo (`54.8%`, `100.0%` LOS)** @ `500 ms 1t` (`1,174` g), and **`+19` Elo (`52.7%`, `97.9%` LOS)** @ `2,000 ms 1t` (`600` g). Track B (NNUE) & Tier 3 super-minimaxing deferred to Stello 7.0 (`54c94e0`).
- **Phase 7 (`00093ed`, `451ed6f`, `910585a` — `v6` Opening Book):**
  - Fixed `BookTrimmer` proof provenance with full-legal-reply `[lo, hi]` interval propagation and repaired all `41` unsupported inherited proofs (`00093ed`); added `.devcache.txt`, `Uncertainty` priority, `fill`, `make-panel`, book telemetry, `exits` / `exit-repair`, and expanded stats (`451ed6f`, deferring play-time features to Stello 7.0); rebuilt the `6,000`-position **`60 s` flagship `v6` book** (`910585a`, `12,787` moves, `6,666` leaves all `60s:v6`, `0` unsupported proofs, `0` unlinked known links, `110,060` B raw / `31,865` B brotli / `146,748` Base64 chars, exact desktop/web publish SHA-256 parity). At `500 ms` vs `v5`, tied on independent ply-5 (`49.3%`) & disjoint ply-6 (`51.0%`) panels while winning **`54.8%` (`95%` CI `53.3%–56.3%`, `+0.4` discs/g)** on `671` changed-move shared positions.
- **Phase 8 (`df9ab21` / `v6.0` — Complete `36/36` Timed Matches, `6` FFO Solves, `21` L1/L5/L10 Eval Matches, & Release):**
  - **All `36/36` timed `starts-v6.txt` matches (`42,264` games on `clang-release`, `hb=19` vs `21` external, `book=off`, standard Elo; external versions verified as Edax `4.7`, Edax AVX `4.5.7`, Egaroucid `7.8.4`):**
    - **`100 ms 1t` (`7`):** vs `v1` **`99.2%` (`+845`)**, `v2` **`83.3%` (`+279`)**, `v4` **`77.2%` (`+212`)**, `v5` **`68.3%` (`+133`)**, `egaroucid-cpp` **`82.9%` (`+274`)**, `edax` **`52.4%` (`+17`, `98.1%` LOS)**, `edax-avx` **`52.4%` (`+17`, `98.2%` LOS)**.
    - **`100 ms 8t` (`5`):** vs `v4` **`77.7%` (`+217`)**, `v5` **`66.9%` (`+122`)**, `egaroucid-cpp` **`65.3%` (`+110`)**, `edax` **`50.2%` (`+1`, `57.9%` LOS)**, `edax-avx` **`51.0%` (`+7`, `83.3%` LOS)**.
    - **`500 ms 1t` (`7`):** vs `v1` **`98.6%` (`+744`)**, `v2` **`81.1%` (`+253`)**, `v4` **`76.1%` (`+202`)**, `v5` **`65.5%` (`+111`)**, `egaroucid-cpp` **`66.3%` (`+117`)**, `edax` **`51.9%` (`+13`, `96.1%` LOS)**, `edax-avx` **`51.4%` (`+9`, `90.4%` LOS)**.
    - **`500 ms 8t` (`5`):** vs `v4` **`73.0%` (`+173`)**, `v5` **`65.0%` (`+107`)**, `egaroucid-cpp` **`56.6%` (`+46`, `100%` LOS)**, `edax` **`50.0%` (`0`, `50.0%` LOS)**, `edax-avx` **`49.3%` (`-5`, `21.6%` LOS)**.
    - **`2,000 ms 1t` (`7`):** vs `v1` **`98.7%` (`+749`)**, `v2` **`76.9%` (`+209`)**, `v4` **`73.3%` (`+175`)**, `v5` **`64.3%` (`+102`)**, `egaroucid-cpp` **`57.1%` (`+49`, `100%` LOS)**, `edax` **`50.8%` (`+5`, `78.8%` LOS)**, `edax-avx` **`50.0%` (`0`, `48.3%` LOS)**.
    - **`2,000 ms 8t` (`5`):** vs `v4` **`70.7%` (`+153`)**, `v5` **`60.3%` (`+73`)**, `egaroucid-cpp` **`59.4%` (`+66`, `100%` LOS)**, `edax` **`49.7%` (`-2`, `36.4%` LOS)**, `edax-avx` **`50.1%` (`+1`, `53.9%` LOS)**.
  - **Final FFO `#40–49` & `#50–59` (`hash-bits=19`, `10/10` exact):** `#40–49` `1t` **`9.227 s`** (`653.2M` N) / `8t` **`1.640 s`** (`704.5M` N) / `16t` **`1.439 s`** (`747.2M` N); `#50–59` `1t` **`214.219 s`** (`13.69B` N) / `8t` **`33.086 s`** (`15.00B` N) / `16t` **`27.125 s`** (`15.85B` N), solving both suites faster than `Edax AVX 4.5.7`, `Edax 4.7`, and `Egaroucid 7.8.4` at `1t` and `8t`.
  - **FlipMind-inspired Level `1, 5, 10` non-selective eval matches (`21` matches × `1,174` games):** `Stello 6.0` scored `64.3% / 63.6% / 58.3%` game (`70.4% / 68.0% / 62.1%` pair-disc) vs `Edax 4.7`, `64.7% / 64.1% / 58.3%` (`71.6% / 68.1% / 62.1%`) vs `Edax AVX 4.5.7`, `58.4% / 58.5% / 55.1%` (`61.1% / 61.6% / 58.8%`) vs `Egaroucid 7.8.4`, and `+38 / +30 / +47` game Elo (`+50 / +31 / +69` pair-disc Elo) over `Stello 5.0`.
  - **Documentation & release:** Bumped `6.0.0` (`60000`), added milestone preface & Chapter `30`, renumbered Chapters `31` (`Glossary`) & `32` (`References`), refreshed `README.md` & Part 1 docs (`0` broken/stale links), tagged `v6.0`, deployed via Azure SWA, and verified live at <https://othello.clauspedersen.net>.

---

## 7. Build, Test & CLI Cheat Sheet

```powershell
# C++20 presets (from Stello.Cpp): clang-release | clang-native | msvc-release | msvc-native | clang-sanitized
cmake --preset clang-release
cmake --build --preset clang-release
ctest --preset clang-release --output-on-failure

# Microbench & Clang PGO build
.\Stello.Cpp\build\clang-release\stello-cpp.exe microbench --cpu v4   # auto | portable | v3 | v4
cmd /c Stello.Cpp\cmake\build_pgo.cmd

# .NET full Release build & tests (builds native stello_engine.dll + WASM if emsdk active)
dotnet build Stello.Net/Stello.Net.slnx -c Release
dotnet build Stello.Net/Stello.Net.slnx -c Release -p:StelloWasmEngine=false   # skip Emscripten WASM
dotnet test Stello.Net/Stello.Net.slnx -c Release --no-build

# WASM Node tests (Stello.Cpp/tests/wasm/)
node --test Stello.Cpp/tests/wasm/engine.test.mjs Stello.Cpp/tests/wasm/engine-mt.test.mjs

# Benchmarks & matches (default --starts is Data/starts-v6.txt)
dotnet run --project Stello.Net/tools/Stello.Benchmark -c Release -- mid-bench --depth 14 --passes 3
dotnet run --project Stello.Net/tools/Stello.Benchmark -c Release -- solve-bench --from 40 --to 49 --threads 8
dotnet run --project Stello.Net/tools/Stello.Benchmark -c Release -- match --a "engine=stello-v5,time-ms=500" --b "time-ms=500" --name test --resume

# Book tool & Trainer
dotnet run --project Stello.Net/tools/Stello.BookTool -c Release -- verify Stello.Net/Book/opening-book.txt Stello.Net/Book/opening-book.bin
dotnet run --project Stello.Net/tools/Stello.Trainer -c Release -- report --model Stello.Net/Book/stello-eval.bin
```

---

## 8. Documentation ([docs/](docs/README.md)) & Plans ([Plans/](Plans/)) Index

- **`docs/` (32 chapters + `stello-1/` archive):**
  - **Part 1 (`01`–`15`):** Current Stello 6.0 architecture — Overview (`01`), Board/Squares (`02`), Rules/Move Gen (`03`), Pattern + 2D Mobility Evaluation (`04`), Move Ordering (`05`), Midgame Search & Threads (`06`), Unified 4-Way Hyatt-XOR TT (`07`), Endgame Solver (`08`), Time Control (`09`), Opening Book (`10`–`12`), Game Record (`13`), App Integration & WASM (`14`), GUI & Settings (`15`).
  - **Part 2 (`16`–`24`):** Stello 2.0 history.
  - **Part 3 (`25`–`27`):** Stello 3.0 & 3.1 (Rust & desktop app).
  - **Part 4 (`28`):** Stello 4.0 (C++20 port).
  - **Part 5 (`29`):** Stello 5.0 ([29-stello-5-0-speed-threads-search-and-book.md](docs/29-stello-5-0-speed-threads-search-and-book.md)).
  - **Part 6 (`30`):** Stello 6.0 ([30-stello-6-0-bugs-speed-threads-search-eval-and-book.md](docs/30-stello-6-0-bugs-speed-threads-search-eval-and-book.md), with the world-class milestone preface).
  - **Reference (`31`–`32`):** [31-glossary.md](docs/31-glossary.md) & [32-references.md](docs/32-references.md).
- **`Plans/`:**
  - *Completed & next cycles:* [making-stello-6-0-plan.md](Plans/making-stello-6-0-plan.md), [making-stello-6-0-findings.md](Plans/making-stello-6-0-findings.md), [making-stello-7-0-plan.md](Plans/making-stello-7-0-plan.md), Phase 4 review handoffs (`Phase 4 items 1 and 2...`, `Phase 4 item 3...`, `Phase 4 item 4...`, `Phase 4 item 5...`), and Stello audit notes (`Possible remaining Stello evaluation / book / endgame search / search / speed` `.md`).
  - *Stello 5.0 & earlier cycles:* [making-stello-5-0-plan.md](Plans/making-stello-5-0-plan.md), [making-stello-5-0-findings.md](Plans/making-stello-5-0-findings.md), `Stello porting documentation.md` (V1), `egaroucid-port-*`, `improve-stello-strength-*` (V2), `making-stello-3-*` (3.0/3.1), `Stello 4.0 C++ *` (4.0).
  - *Artifacts (`Plans/benchmark-results/`):* JSON baselines (`v6.0-ref/`, `v7.0-phase1/`, `v7.0-phase2/`, `v5.0-ref/`, `v4.0-ref/`, `v3.0-ref/`), Stello 6.0 Phase 0–8 & Stello 7.0 Phase 2 benchmarks/matches (`p0_*`, `match_p0_*`..`match_p8_*`, `match_p2_vs_*`, `match_lvl{1,5,10}_*`, `p8_v6_ffo*`, `a1_*`, `a2_*`, `t1_*`, `t2_*`).

---

## 9. Working Rules & Engineering Gates

1. **Matches & long runs (Mandatory Visible Chat Reporting):** The agent may autonomously start any test, benchmark, training, book-build, or match run estimated to last **up to 24 hours** (ask the user first with a numbered list and time estimates only for runs estimated **> 24 hours**). Because mid-turn text alongside tool calls is collapsed in the UI (`Worked for Xs >`), the **final visible chat message** of every waiting turn MUST explicitly include: (a) **Finished run result** whenever a previous run just completed (name, actual duration, and headline metrics: score %, W/D/L, Elo + 95 % CI, LOS, discs/g, NPS — or nodes/time/delta; never drop it when chaining into the next run), and (b) **Started run notice** whenever launching a background run (name, **purpose**, **actual start time**, **estimated duration**, and **estimated local end time**). Check CPU/GPU idle state first, run nothing heavy concurrently, and preserve `.games.jsonl` (`--resume`) when continuing.
2. **A/B switches (`SearchOptions` / `opt=`):** Every experimental search change sits behind a temporary `SearchOptions` switch and is removed immediately upon acceptance or reverted on rejection.
   - Strength claims require **lower bound > 50%** in a **`1,174`-game match on `starts-v6.txt`** (`587` prefix-free starts, default when `--starts` is omitted) at 500 ms (`--workers 8` for 1t, `--workers 1` for 8t), confirmed at 2 s (600 games, `--max-starts 300`).
   - Any node-changing optimization requires updating `stello-v3-signatures.txt` and C++/WASM parity fixtures across `Portable`, `V3`, and `V4`.
3. **Zero-warning & zero-ZMM gate:** All 5 C++ presets (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized`), `.NET` tests, and WASM Node tests must pass with **0 compiler/MSBuild warnings** and **0 `zmm` instructions** in native binaries (`llvm-objdump -d`).
4. **Git & untracked assets:** Commit with author `cjp-dev <cjp230364@gmail.com>` + `Co-Authored-By: Antigravity <noreply@google.com>`; run `git fsck --no-dangling` after commits; fast-forward `main` only at release with user OK. **Never commit** `Training data/`, Egaroucid/Edax folders, `build/`, `out/`, `target/`, `wwwroot/engine*`, `scratch/`, `*.profraw`, `*.profdata`, or `*.games.jsonl`.

---

## 10. Current State & Next Actions

- **Stello 5.0 (`v5.0`)** is preserved as `stello-v5` (`Stello.Cpp/ref/stello_engine_v5.dll`).
- **Stello 6.0 (`v6.0` @ `df9ab21`) is released on `main`, preserved as `engine=stello-v6` (`Stello.Cpp/ref/stello_engine_v6.dll`, SHA-256 `A822E13BE7129B237D94E4FE376B0BBF20CFA134FAFB753820F34E99EE8563D3`), and live at <https://othello.clauspedersen.net>:**
  - Complete `36/36` timed `starts-v6.txt` matches (`42,264` games): beats `Egaroucid 7.8.4` (`+49` to `+274` Elo, `100 %` LOS), leads `Edax 4.7` and `Edax AVX 4.5.7` on `1t` (`+5` to `+17` Elo), stands at full parity on `8t`, and leads `Stello 5.0` by `+73` to `+133` Elo (`100 %` LOS).
  - Solves FFO `#40–49` (`9.227 s` `1t`, `1.640 s` `8t`, `1.439 s` `16t`) and `#50–59` (`214.219 s` `1t`, `33.086 s` `8t`, `27.125 s` `16t`) faster than all Phase 0 external baselines, and leads across all `21` non-selective Level `1, 5, 10` evaluation matches.
  - All C++ presets, `.NET` tests, WASM Node tests, `BookTool verify`, and documentation link checks pass with `0` warnings / `zmm = 0`.
- **Active cycle (`feature/stello-7.0` — [Plans/making-stello-7-0-plan.md](Plans/making-stello-7-0-plan.md), [Plans/making-stello-7-0-findings.md](Plans/making-stello-7-0-findings.md)):**
  - **Phase 0 (Gate P0) Complete:** `feature/stello-7.0` branched cleanly from `main`; `engine=stello-v6` wired & tested (`StelloLibraryMatchTests` + `100 ms` smoke match); `Plans/making-stello-7-0-findings.md` initialized; all `24` `Plans/benchmark-results/v6.0-ref/` JSON baselines, `microbench`, and WASM ST/MT baselines recorded.
  - **Phase 1 (Gate S7 — Speed, Zero-Node-Change) Complete (`7bc6061`):** Evaluated all `8` candidates in isolation; accepted **Item 2** (centre-distance pattern-weight permutation), **Item 6A** (XMM-resident `last4..2` + `vpermq $0x55`), and **Item 7** (unified `end_local` `7–13e` + direct boundary dispatch + `undone_first`/`count == 1` cleanup); rejected & cleanly reverted Items `1, 3, 4, 5, 6B, 8`. Combined `v7.0-phase1/` vs `v6.0-ref/`: **`+2.8%` to `+6.1%`** across midgame (`mid-d14` `+5.22%`, `mid-d16-16t` `+6.11%`, `deep24-d20` `+4.46%`), **`+3.50%` to `+5.83%`** on `FFO #40–49` (`8.932 s` `1t` / `1.606 s` `8t` / `1.382 s` `16t`), **`+4.67%` to `+5.78%`** on `FFO #50–59` (`203.537 s` `1t` / `31.611 s` `8t` / `26.022 s` `16t` at `616.73M` nps), **`+4.38%`** on `endgame-random-14-24` (`212.143 s`), and **`+0.85%` to `+4.83%`** on WASM ST/MT (`100 %` exact `1t` parity everywhere).
  - **Phase 2 (Gate T7 — Threads + `Edax AVX` Checkpoint #1) Complete:** Evaluated all `8` candidates in isolation with per-worker telemetry first; accepted **Item 5** (persistent L2-resident `8,192`-slot `64 KiB` lockless midgame ABDADA `InFlightTable`, `inflight.hpp`), **Item 7B-vote** (Stockfish-style `(score - min_sc + 200) * depth` completed-root Lazy SMP vote on timed midgame stops; isolated `500 ms 8t` `619.0/1,174` = `52.7%`, `+19` Elo, `99.9%` LOS), and **Item 8A + 8B** (owner-abort broadcast + `initial_start` `Helpers::searcher` overload eliminating 100 % of worker `clock()`/`StopSignal` polls, plus `open_splits_count` fast filter, single-lock `wait_split`, and idle-boundary state sync); rejected & reverted Items `1, 2, 3, 4, 6, 7A-strict, 8C`. Preserved **100 % exact 7-field `1t` parity** across all `13` native `1t` suites (`v7.0-phase2/`), `stello-v3-signatures.txt`, and WASM `ST`/`MT1`; cut `8t`/`16t` node inflation (`deep24-d22-8t` `0.945 s` **`+7.35%` vs `v6.0`** / **`+4.14%` vs P1**, `4.05×` scaling, `+16.8%` inf vs `v6.0` `+26.1%`; `mid-d16-16t` `0.498 s` **`+10.83%` vs `v6.0`** / **`+4.45%` vs P1`, `+81.2%` inf vs `+94.5%`; `mid-d16-8t` interleaved **`+4.83%`**; `FFO #50–59` `30.690 s` `8t` **`+7.81%` vs `v6.0`** / **`25.671 s` `16t` `+7.22%` vs `v6.0`**, `7.93×` scaling at `618.07M` nps; WASM `MT4 ffo-40-44` **`+1.69%` med / `+1.94%` mean**). Combined Gate T7 `8t` matches vs frozen Phase 1: **`594.5/1,174` (`50.6%`, `+4` Elo)** @ `500 ms` and **`311.0/600` (`51.8%`, `+13` Elo, `96.0%` LOS; pair-disc `52.7%` / `+19` Elo)** @ `2,000 ms`. **Edax AVX Progress Checkpoint #1** (`starts-v6.txt`, `1,174` g each): **`600.0/1,174` (`51.1%`, `+8` Elo [`+13` vs `v6.0`'s `49.3%`/`-5`], pair-disc `52.5%` / `+17` Elo)** @ `500 ms 8t` and **`607.5/1,174` (`51.7%`, `+12` Elo [`95.2%` LOS], pair-disc `53.7%` / `+26` Elo)** @ `500 ms 1t`. All `5` C++ presets (`80/80` `stello_tests`), `zmm = 0`, `.NET -warnaserror`, and `20/20` WASM Node tests pass.
  - **Next:** Phase 3 (Search — `Gate M7` on `feature/stello-7.0`).
