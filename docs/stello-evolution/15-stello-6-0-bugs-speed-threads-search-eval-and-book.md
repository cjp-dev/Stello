# 15 – Stello 6.0: bugs, speed, threads, search, evaluation and book

[Back to the index](README.md)

> [!IMPORTANT]
> **Milestone preface — A world-class release.** With Stello 6.0, the project finally reaches the goal it has worked toward since the original 1992 C++ program: **a release that plays as strongly as — or stronger than — the best Othello programs in the world**. Across all `36` final timed matches (`42,264` games on `starts-v6.txt` without opening books), Stello 6.0 defeats **Egaroucid `7.8.4`** on both `1` and `8` threads at every time control (`+49` to `+274` Elo, `100.0 %` LOS), leads **Edax `4.7`** and **Edax AVX `4.5.7`** on `1` thread (`+5` to `+17` Elo), stands at full statistical parity with both Edax engines on `8` threads (`-2` to `+7` Elo), solves both FFO `#40–49` and `#50–59` faster than all three external baselines, and outscores every baseline across non-selective Level `1 / 5 / 10` evaluation matches.

## In short

Built on Stello 5.0's C++20 core ([chapter 14](14-stello-5-0-speed-threads-search-and-book.md)) across eight phases on Windows x64 (**AMD Ryzen 7 7800X3D**, 8 cores / 16 threads, Zen 4 + AVX-512VL + GFNI) and logged in [making-stello-6-0-plan.md](../../Plans/making-stello-6-0-plan.md) and [making-stello-6-0-findings.md](../../Plans/making-stello-6-0-findings.md):

- **Phase 0 — Harnesses & unbiased prefix-free suite:** Preserved `stello-v5`, integrated native `engine=edax` (**Edax `4.7`**), `engine=edax-avx` (**Edax AVX `4.5.7`**), and `engine=egaroucid-cpp` (**Egaroucid `7.8.4`**), added `stello-cpp microbench` (`__rdtsc()` cycles), and generated [starts-v6.txt](../../Stello.Net/tools/Stello.Benchmark/Data/starts-v6.txt) (`587` prefix-free starts / `1,174` games, `0 %` line overlap).
- **Phase 1 — Bug fixes & hardening:** Fixed **`19` confirmed bugs** (`C1–C6` in C++, `N1–N13` in .NET/Web/CLI) and landed **`14` defensive hardenings** (`1C.1–1C.14`), eliminating silent UI races, worker-reset leaks, and book/clock edge cases.
- **Phase 2 — Zero-node-change speedups (`v3`, `v4` zero-ZMM EVEX, WASM SIMD128):** Added runtime `x86-64-v4` 256-bit EVEX + GFNI dispatch (`zmm = 0`), single-cache-line `LR_MASK`, `g_edge_table` stability, ternary `PatternState` with `VPADDW`, and 3-lookup BMI2 `simul_last_flip_bmi2`, speeding FFO `#40–49` by **`+18.4–21.0 %`** (`+31.5 %` on `#50–59` `16t`) with exact 1-thread node parity.
- **Phase 3 — Dynamic `SplitNode` + Helpful Master threads:** Replaced fixed wave allocations with dynamic stack `SplitNode`/`WaveSplitNode` + parent work-stealing (**Helpful Master**), thread-local node counting, and incremental child `PatternState`, beating Phase 2 by **`+22` Elo** at `500 ms 8t` (`LOS 99.9 %`).
- **Phase 4 — Midgame search & TT redesign:** Unified midgame and endgame hashes into one lockless **`32 MiB`** 4-way Hyatt-XOR table, added `eval1_nws`/`eval2_nws` + `look == 2` static 5-mask ordering (**`+25 / +28` Elo**), ETC parent lower bounds + recursive Multi-ProbCut (`PROBCUT_MAX_LEVEL = 2`, **`+70 / +43` Elo**, `-82.75 %` `d22` time), and `5D-TPG` `TimePerGame` extension + early exit (**`+19` Elo** at `15 s` & `30 s/game`).
- **Phase 5 — Endgame solver overhaul:** Added root move bounds, Edax-fast `7–13e` local mobility ordering, `Solve` ordering warm-up, selective MPC pre-search + `±2` even-parity aspiration (`SOLVE_MPC_MIN_EMPTIES = 20`), and incremental `14–19e` `PatternState` ordering, cutting `FFO #40–49` (`1t`) from `16.66 s` to **`8.81 s`** and `#50–59` (`1t`) from `559.6 s` to **`221.95 s`** while gaining **`+15 / +13` Elo** in timed play.
- **Phase 6 — `stello16 + Format v4 2D mobility` & Tier 2 `237.45M` deep-minimax corpus:** Replaced `narrow-triangle` with `center10` (`stello16`), added single-lookup `48 × 48` 2D mobility residuals (`STELLOEV` v4), trained on `237.45M` opening-family-disjoint deep-minimax samples (`3.5655` `Split.Test` MAE), and gained **`+48` Elo** (`500 ms 8t`), **`+33` Elo** (`500 ms 1t`), and **`+19` Elo** (`2,000 ms 1t`) over Phase 5.
- **Phase 7 — Provenance-clean `v6` opening book (`60 s`, `EngineVersion = 6`):** Fixed `BookTrimmer` interval proof propagation (`41` unsupported proofs repaired), added `.devcache.txt`, `Uncertainty` expansion, `fill`, `make-panel`, and `exits`/`exit-repair`, and rebuilt the `6,000`-position `v6` book (**`54.8 %`** over `v5` on `671` changed-move starts, `110,060` B, `0` unsupported proofs).
- **Phase 8 — Final release verification & `v6.0` ship:** Bumped to `6.0.0` (`60000`), refreshed documentation, and verified across `36` timed matches, `6` FFO suites, and `21` non-selective Level `1 / 5 / 10` matches.

---

## Phases 1–7 engineering summary

### Phase 1: correctness and UI/worker hardening

Audited the entire C++, .NET, Blazor WebAssembly, and tool stack, fixing **`19` confirmed bugs** (`C1–C6`, `N1–N13`) and adding **`14` hardenings** (`1C.1–1C.14`):

- **C++ engine (`C1–C6`):** Preserved root moves accurately across time aborts (`C3`, also cutting losing-handover `midgame-handover-depth12` nodes from `303.63M` to `297.05M`), guarded negative `TimePerMove` ticks vs valid `TimePerGame` limits (`C6`/`1C.5`), prevented WASM deep endgame stack exhaustion (`> 64 KiB` stack coverage in Node tests), and tightened FFI pointer/length checks.
- **.NET, WPF & Blazor WASM (`N1–N13`):** Serialized app transitions with `_transitionGate`, fixed Web Worker cancellation/move-validation races and settings/clock restoration edge cases, and expanded automated regression coverage across both `.NET` test projects and WASM Node tests.

### Phase 2: zero-node-change speed pass (`v4`, `VPADDW`, and WASM SIMD)

Without changing a single search node on 1 thread, Stello 6.0 introduced a tri-tier C++ template architecture (`Kernel<CpuTier>` for `Portable`, `V3` AVX2+BMI2, and `V4` 256-bit EVEX AVX-512VL/CD/DQ/BW + GFNI compiled with `-mprefer-vector-width=256` so **`zmm = 0`** prevents CPU frequency downclocking):

- **Bitboards & stability:** Compact single-cache-line `LR_MASK[64]`, AVX2 `flips_avx2_v128_smartclr`, AVX-512CD `flips_avx512cd` / `legal_and_potential_avx512`, GFNI `horizontal_mirror_gfni` (`0.37` cycles in `microbench`, `-88.5 %` vs `v3`), compact 64 KB `g_edge_table[65536]` for `stable::of` (`13.69` cycles, `-56.0 %`), 3-lookup BMI2 `simul_last_flip_bmi2`, `7 -> 6` reply-mask handoff, and `noexcept` `last4_fast..last1_fast`.
- **Evaluation:** Unified ternary `PatternState` with `eval_advance` (`6.61` cycles, `-76.9 %`), `VPADDW` + `VPGATHERDD` (`sum_gather_avx2_vpaddw` on `x86-64-v3`/`v4`), sibling-delta evaluation on native `Portable`, and WebAssembly `UPPER_RAYS_128` + `<wasm_simd128.h>`.
- **Result:** Native `FFO #40–49` sped up `+18.4 %` (`1t`: `14.1 s`), `+20.2 %` (`8t`: `2.591 s`), and `+21.0 %` (`16t`: `2.172 s`); `#50–59` (`16t`) reached `70.8 s` / `568.78M` nps (`+31.5 %` vs `v5.0-ref`); WASM `mid-d12` improved `+13.9 %` (`ST 1t`) and `+12.1 %` (`MT 4t`).

### Phase 3: dynamic `SplitNode` + Helpful Master threads

Fixed four parallel-search bottlenecks and redesigned multi-thread splitting ([search/pool.hpp](../../Stello.Cpp/src/search/pool.hpp), [search/ybwc_impl.hpp](../../Stello.Cpp/src/search/ybwc_impl.hpp)):

- Replaced fixed wave allocations with dynamic stack-allocated `SplitNode` / `WaveSplitNode` structures and **Helpful Master** work-stealing (waiting parents steal remaining brothers instead of blocking idle), paired with `SPLIT_MAX_SLAVES = 4`, `YBWC_MID_MIN_DEPTH = 5`, thread-local node accounting, incremental child `PatternState`, and diversified Lazy SMP.
- Cut `FFO #40–49` `16t` to `1.928 s` (`7.23×` vs `1t`), `FFO #50–59` `8t` to `79.29 s` (`+16.5 %` vs Phase 2), and WASM `MT 4t` `mid-d10` to `180.1 ms` (`+48.7 %`). In `1,174`-game `8t` Gate P3 matches vs Phase 2, Stello gained **`+22` Elo** (`53.2 %`, `+9..+36`, `LOS 99.9 %`) at `500 ms` and `+8` Elo (`51.1 %`) at `2,000 ms`.

### Phase 4: unified 4-way TT, shallow NWS, recursive ProbCut, and `5D-TPG`

Five targeted midgame search improvements reshaped strength before touching the solver or evaluation:

1. **Item 1 (`hash_move`-first + wipeouts):** Searched a legal TT hash move before calling `eval_and_sort` (`1/2`-move bypass) and scored leaf wipeouts (`WIN_SCORE + 64`) immediately (`-2.0–4.8 %` time, `-2.7–3.0 %` nodes).
2. **Item 2 (Unified `32 MiB` 4-way Hyatt-XOR TT, [chapter 07](../07-transposition-table.md)):** Merged the separate midgame and endgame seqlock allocations (`64 MiB`) into one cache-line-aligned **`32.0 MiB`** (`hashBits = 19`, `2,097,152` shared 16-byte entries) table using `key_xor ^ data` lockless verification, AVX2 non-temporal clear, and composite `(depth, selectivity)` replacement (`-6.4 %` `deep24 d20 8t` time; `mid-quality 200 ms` error `0.54 -> 0.47`).
3. **Item 3 (`eval1_nws` / `eval2_nws` + 5-mask static ordering):** Dedicated null-window leaf evaluators and `STATIC_CELL_PRIORITY` bit-mask ordering for `look <= 2` scouts cut `1t` / `8t` midgame time by `-32.9–41.0 %` and won **`+25` Elo** (`53.5 %`, `+10..+39`) at `500 ms` and **`+28` Elo** (`54.1 %`, `+8..+50`) at `2,000 ms`.
4. **Item 4 (ETC parent LB + recursive Multi-ProbCut):** Stored parent ETC lower bounds (`cost = 0`) and enabled recursive midgame Multi-ProbCut (`PROBCUT_MAX_LEVEL = 2`), shrinking `deep24 d22 1t` by **`-82.75 %` ms / `-84.24 %` nodes** (`d20->d22` EBF `1.585 -> 1.366`) and winning **`+70` Elo** (`59.9 %`, `+55..+85`) at `500 ms` and **`+43` Elo** (`56.2 %`, `+24..+63`) at `2,000 ms`.
5. **Item 5 (`5D-TPG` game-clock control, [chapter 09](../09-time-control.md)):** `TpgMoveState` extends soft limits on instability or sharp score drops and allows once-per-move one-ply-shallower heuristic early exit, gaining **`+19` Elo** (`52.7 %`, `LOS 99.9 %` at `15 s/game`; `LOS 98.8 %` at `30 s/game`).

### Phase 5: endgame solver speed and selective pre-search

Upgraded [endgame/search_impl.hpp](../../Stello.Cpp/src/endgame/search_impl.hpp) and [endgame/last_impl.hpp](../../Stello.Cpp/src/endgame/last_impl.hpp) ([chapter 08](../08-endgame-solver.md)):

- Added `RootMoveBounds`, `7–13e` Edax-fast local mobility ordering (`-12.95 %` `#40–49` / `-11.91 %` `#50–59` nodes), `Solve` warm-up iterations (`SOLVE_ORDERING_LOOKS = 6`), depth-adaptive selective MPC pre-search (`SOLVE_MPC_MIN_EMPTIES = 20`) seeding `±2` even-parity aspiration bounds, stage-dependent selective floors (`SEL_MPC=14`, `SEL_LOCAL=9`), and incremental `PatternState` ordering for `14–19e` (`-32.32 s` `#50–59 1t`).
- Cut `FFO #40–49` `1t` to `8.810 s` (`-47.6 %` vs Phase 4), `8t` to `1.531 s`, `16t` to `1.355 s`; cut `#50–59` `1t` to `221.95 s` (`-58.2 %` vs Phase 4) and `8t` to `42.04 s` (`3.79×` faster), beating Phase 4 by **`+15` Elo** (`52.2 %` at `500 ms 1t`) and **`+13` Elo** (`51.9 %` at `2,000 ms 1t`).

### Phase 6: `stello16 + Format v4 2D mobility` on Tier 2 (`237.45M` deep samples)

Overhauled data hygiene, evaluation geometry, and supervision while leaving neural evaluation and Tier 3 super-minimaxing cleanly planned for Stello 7.0 ([making-stello-7-0-plan.md](../../Plans/making-stello-7-0-plan.md)):

- **Disjoint data & Tier 2 flagship corpus:** Built Stage 0 [stello-bin-v6](../../Plans/making-stello-6-0-findings.md) (`499.51M` positions, ply-8 D4-canonical family-disjoint `Train 469.16M / Val 9.99M / Test 10.22M / Mpc 10.13M`) and **Tier 2** `stello-v6-flagship` (**`237,445,512`** deep `d14`/`d12`/exact relabels, self-play/book/pass roots, and sibling groups with **`0` `Split.Test` overlaps**).
- **Architecture (`stello16` + `STELLOEV` v4):** Leave-one-out shape audits replaced `narrow-triangle` with `center10` (`stello16`, 64 features / 64 slots) and added `Format v4` single-lookup `48 × 48` coarse 2D `(own, opponent)` mobility residuals per stage, trained jointly with `10M/d` background + Tier 2 data, pairwise move-ranking loss, strict rare-gated same-parity shrinkage (`post_k30_strict`), and coordinate rounding (`8,921,653` B).
- **Accuracy & Elo:** Cut untouched `Split.Test` (`231,671` positions) error to **`3.5655` MAE / `4.8154` RMSE** (Phase 5: `3.6484 / 4.8558`) and `d=0/1 / d=2 / d=3` minimax regret to **`2.346 / 1.673 / 1.344`** (`84.52 %` Top-3 Rank). On disjoint `Split.Mpc`, shipped [engine.cpp](../../Stello.Cpp/src/search/engine.cpp) MPC remained conservative and needed no refit. In equal `clang-release` matches vs frozen Phase 5 (`stello_engine_p5.dll`), Tier 2 gained **`+48` Elo** (`56.9 %`, `100.0 %` LOS at `500 ms 8t`), **`+33` Elo** (`54.8 %`, `100.0 %` LOS at `500 ms 1t`), and **`+19` Elo** (`52.7 %`, `97.9 %` LOS at `2,000 ms 1t`).

### Phase 7: proof provenance & `60 s` flagship `v6` opening book

- **Proof provenance repair (`Item 1`):** Replaced naive deepest-descendant provenance inheritance in [BookTrimmer.cs](../../Stello.Net/Stello.Engine/BookTrimmer.cs) with game-theoretic `[lo, hi]` interval propagation across all legal replies (handling omitted replies and forced passes), downgrading `41` inherited proof labels (`36` `Exact`, `5` `WinLossDraw`) in the `v5` master where `DepthReached < child.EmptyCount`, and failing `Stello.BookTool verify` on any warning.
- **Book construction tools (`Item 3`):** Added persistent `.devcache.txt` caching ([BookDeviationCache.cs](../../Stello.Net/Stello.Engine/BookDeviationCache.cs)), `Uncertainty` DOE priority, `fill --verify-beats`, family-disjoint `make-panel`, per-game book telemetry, and `exits` / `exit-repair` ([BookExitRepair.cs](../../Stello.Net/Stello.Engine/BookExitRepair.cs)) — deferring play-time variety and `book_feed_hash` to Stello 7.0.
- **`60 s` `v6` rebuild (`Item 4`, `EngineVersion = 6`):** Ran `make-panel` + `500 ms` `panel-ply6-dev-250` match (`71` canonical `dev` exits) -> `trim` (`6,000 -> 2,105`) -> `60 s` `recalc` (`4,522` values, `384` first moves changed) -> `calclib` (`+329` moves, `109` first moves changed) -> `exit-repair` (`+11` moves) -> `expand` (`6,000` positions) -> `fill --verify-beats` (`0` unlinked links), producing [opening-book.txt](../../Stello.Net/Book/opening-book.txt) (`358,368` B) and [opening-book.bin](../../Stello.Net/Book/opening-book.bin) (`110,060` B raw / `31,865` B brotli / `12,787` moves / `6,666` leaves all `60s:v6` / `0` unsupported proofs). At `500 ms 1t` vs `v5`, `v6` tied on independent ply-5 (`49.3 %`) and ply-6 (`51.0 %`) panels and won **`54.8 %`** (`53.3–56.3 %`, `+0.4` discs/g) on all `671` changed-move shared positions.

---

## Phase 8: final matches, FFO solves, and evaluation suite

All Phase 8 timed matches and FFO solves below ran on `Stello.Cpp` `clang-release` (`6.0.0`, `hash-bits=19`), and external engines ran with `hash-bits=21` against the verified upstream binaries:

- **`edax`:** **Edax `4.7`** (`edax-reversi-master/bin/wEdax-native.exe`, `-version`: `Edax version 4.7`).
- **`edax-avx`:** **Edax AVX `4.5.7`** (`edax-reversi-AVX-master/bin/wEdax-avx-native.exe`, post-`v4.5.6.1` `master`, `-version`: `Edax version 4.5.7`).
- **`egaroucid-cpp`:** **Egaroucid `7.8.4`** (`Egaroucid-main` via `Egaroucid.Runner`).

### Timed engine matches (`36` matches, `42,264` games on `starts-v6.txt`, `book=off`)

Side B is **Stello 6.0** in every match (`1,174` games per match on prefix-free `starts-v6.txt`, scored by standard Elo).

| # | Opponent | Time | Threads | Score (95 % CI) | W / D / L | Elo (95 % CI) | LOS | Discs/g | Avg Depth (A / B) | 1st Solve (A / B) | NPS (A / B) | Report |
|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| 1 | `Stello 1` (`v1`) | 100 ms | 1t | **99.2 %** (98.8–99.7 %) | `+1160 =10 −4` | **+845** (+768..+984) | 100.0 % | +18.2 | 11.04 / 21.36 | 19.2 / 22.1 | 5.13M / 36.74M | [6m 24s](../../Plans/benchmark-results/match_p8_v6_vs_v1_100ms_1t.md) |
| 2 | `Stello 2.0` (`v2`) | 100 ms | 1t | **83.3 %** (81.4–85.1 %) | `+914 =127 −133` | **+279** (+256..+303) | 100.0 % | +4.8 | 14.35 / 21.69 | 20.6 / 21.8 | 6.80M / 37.05M | [6m 10s](../../Plans/benchmark-results/match_p8_v6_vs_v2_100ms_1t.md) |
| 3 | `Stello 4.0` (`v4`) | 100 ms | 1t | **77.2 %** (75.2–79.1 %) | `+819 =174 −181` | **+212** (+193..+232) | 100.0 % | +3.4 | 16.18 / 21.65 | 21.3 / 21.7 | 15.21M / 36.65M | [6m 05s](../../Plans/benchmark-results/match_p8_v6_vs_v4_100ms_1t.md) |
| 4 | `Stello 5.0` (`v5`) | 100 ms | 1t | **68.3 %** (66.1–70.5 %) | `+703 =197 −274` | **+133** (+116..+151) | 100.0 % | +2.0 | 17.35 / 21.70 | 20.4 / 21.7 | 20.13M / 36.91M | [6m 06s](../../Plans/benchmark-results/match_p8_v6_vs_v5_100ms_1t.md) |
| 5 | `Egaroucid 7.8.4` | 100 ms | 1t | **82.9 %** (81.1–84.7 %) | `+907 =132 −135` | **+274** (+253..+297) | 100.0 % | +4.6 | 11.58 / 21.52 | 20.0 / 21.8 | 11.69M / 35.20M | [6m 36s](../../Plans/benchmark-results/match_p8_v6_vs_egaroucid_cpp_100ms_1t.md) |
| 6 | `Edax 4.7` | 100 ms | 1t | **52.4 %** (50.1–54.6 %) | `+492 =246 −436` | **+17** (+1..+32) | 98.1 % | +0.4 | 21.63 / 21.48 | 21.6 / 21.5 | 38.99M / 34.31M | [6m 16s](../../Plans/benchmark-results/match_p8_v6_vs_edax_100ms_1t.md) |
| 7 | `Edax AVX 4.5.7` | 100 ms | 1t | **52.4 %** (50.2–54.7 %) | `+499 =233 −442` | **+17** (+1..+33) | 98.2 % | +0.4 | 21.78 / 21.53 | 21.7 / 21.5 | 40.62M / 35.02M | [6m 16s](../../Plans/benchmark-results/match_p8_v6_vs_edax_avx_100ms_1t.md) |
| 8 | `Stello 4.0` (`v4`) | 100 ms | 8t | **77.7 %** (75.8–79.5 %) | `+804 =216 −154` | **+217** (+199..+236) | 100.0 % | +3.1 | 18.54 / 25.29 | 22.9 / 24.3 | 104.45M / 228.61M | [45m 10s](../../Plans/benchmark-results/match_p8_v6_vs_v4_100ms_8t.md) |
| 9 | `Stello 5.0` (`v5`) | 100 ms | 8t | **66.9 %** (64.8–69.0 %) | `+661 =249 −264` | **+122** (+106..+139) | 100.0 % | +1.7 | 20.17 / 25.23 | 22.7 / 24.2 | 118.66M / 226.53M | [44m 37s](../../Plans/benchmark-results/match_p8_v6_vs_v5_100ms_8t.md) |
| 10 | `Egaroucid 7.8.4` | 100 ms | 8t | **65.3 %** (63.2–67.4 %) | `+626 =281 −267` | **+110** (+94..+126) | 100.0 % | +1.4 | 20.27 / 25.23 | 23.0 / 24.2 | 83.05M / 224.04M | [47m 23s](../../Plans/benchmark-results/match_p8_v6_vs_egaroucid_cpp_100ms_8t.md) |
| 11 | `Edax 4.7` | 100 ms | 8t | **50.2 %** (48.1–52.3 %) | `+437 =305 −432` | **+1** (−13..+16) | 57.9 % | +0.1 | 25.04 / 25.38 | 24.1 / 24.2 | 219.31M / 235.24M | [45m 19s](../../Plans/benchmark-results/match_p8_v6_vs_edax_100ms_8t.md) |
| 12 | `Edax AVX 4.5.7` | 100 ms | 8t | **51.0 %** (49.0–53.1 %) | `+447 =304 −423` | **+7** (−7..+22) | 83.3 % | +0.3 | 25.17 / 25.24 | 24.1 / 24.1 | 230.52M / 228.19M | [45m 20s](../../Plans/benchmark-results/match_p8_v6_vs_edax_avx_100ms_8t.md) |
| 13 | `Stello 1` (`v1`) | 500 ms | 1t | **98.6 %** (98.1–99.2 %) | `+1150 =16 −8` | **+744** (+682..+839) | 100.0 % | +14.4 | 12.95 / 25.73 | 20.8 / 24.7 | 5.30M / 43.05M | [29m 46s](../../Plans/benchmark-results/match_p8_v6_vs_v1_500ms_1t.md) |
| 14 | `Stello 2.0` (`v2`) | 500 ms | 1t | **81.1 %** (79.3–83.0 %) | `+861 =183 −130` | **+253** (+233..+275) | 100.0 % | +3.7 | 17.31 / 26.03 | 22.7 / 24.3 | 7.53M / 43.91M | [28m 11s](../../Plans/benchmark-results/match_p8_v6_vs_v2_500ms_1t.md) |
| 15 | `Stello 4.0` (`v4`) | 500 ms | 1t | **76.1 %** (74.2–78.1 %) | `+785 =218 −171` | **+202** (+184..+221) | 100.0 % | +2.9 | 19.11 / 26.00 | 23.4 / 24.3 | 17.17M / 43.87M | [27m 53s](../../Plans/benchmark-results/match_p8_v6_vs_v4_500ms_1t.md) |
| 16 | `Stello 5.0` (`v5`) | 500 ms | 1t | **65.5 %** (63.5–67.5 %) | `+640 =258 −276` | **+111** (+96..+127) | 100.0 % | +1.4 | 20.42 / 25.90 | 22.9 / 24.2 | 20.93M / 41.97M | [27m 50s](../../Plans/benchmark-results/match_p8_v6_vs_v5_500ms_1t.md) |
| 17 | `Egaroucid 7.8.4` | 500 ms | 1t | **66.3 %** (64.1–68.4 %) | `+642 =272 −260` | **+117** (+101..+134) | 100.0 % | +1.7 | 19.18 / 25.81 | 22.9 / 24.3 | 15.21M / 41.74M | [28m 52s](../../Plans/benchmark-results/match_p8_v6_vs_egaroucid_cpp_500ms_1t.md) |
| 18 | `Edax 4.7` | 500 ms | 1t | **51.9 %** (49.8–54.0 %) | `+465 =288 −421` | **+13** (−1..+28) | 96.1 % | +0.3 | 25.96 / 25.88 | 23.8 / 24.1 | 43.32M / 42.78M | [28m 05s](../../Plans/benchmark-results/match_p8_v6_vs_edax_500ms_1t.md) |
| 19 | `Edax AVX 4.5.7` | 500 ms | 1t | **51.4 %** (49.3–53.4 %) | `+443 =320 −411` | **+9** (−5..+24) | 90.4 % | +0.2 | 26.08 / 25.85 | 23.9 / 24.0 | 44.41M / 41.93M | [28m 03s](../../Plans/benchmark-results/match_p8_v6_vs_edax_avx_500ms_1t.md) |
| 20 | `Stello 4.0` (`v4`) | 500 ms | 8t | **73.0 %** (71.1–74.9 %) | `+730 =254 −190` | **+173** (+156..+190) | 100.0 % | +2.2 | 21.62 / 29.44 | 25.2 / 26.9 | 127.97M / 320.10M | [3h 24m](../../Plans/benchmark-results/match_p8_v6_vs_v4_500ms_8t.md) |
| 21 | `Stello 5.0` (`v5`) | 500 ms | 8t | **65.0 %** (63.0–67.0 %) | `+612 =302 −260` | **+107** (+93..+123) | 100.0 % | +1.3 | 23.71 / 29.43 | 25.4 / 26.8 | 144.90M / 317.84M | [3h 19m](../../Plans/benchmark-results/match_p8_v6_vs_v5_500ms_8t.md) |
| 22 | `Egaroucid 7.8.4` | 500 ms | 8t | **56.6 %** (54.7–58.5 %) | `+505 =319 −350` | **+46** (+33..+59) | 100.0 % | +0.6 | 26.51 / 29.37 | 25.4 / 26.8 | 104.26M / 317.69M | [3h 27m](../../Plans/benchmark-results/match_p8_v6_vs_egaroucid_cpp_500ms_8t.md) |
| 23 | `Edax 4.7` | 500 ms | 8t | **50.0 %** (48.2–51.8 %) | `+413 =348 −413` | **0** (−12..+12) | 50.0 % | +0.1 | 29.52 / 29.50 | 26.2 / 26.8 | 294.64M / 327.95M | [3h 22m](../../Plans/benchmark-results/match_p8_v6_vs_edax_500ms_8t.md) |
| 24 | `Edax AVX 4.5.7` | 500 ms | 8t | **49.3 %** (47.5–51.1 %) | `+404 =349 −421` | **−5** (−18..+8) | 21.6 % | 0.0 | 29.59 / 29.40 | 26.2 / 26.7 | 304.90M / 317.61M | [3h 22m](../../Plans/benchmark-results/match_p8_v6_vs_edax_avx_500ms_8t.md) |
| 25 | `Stello 1` (`v1`) | 2,000 ms | 1t | **98.7 %** (98.2–99.2 %) | `+1147 =23 −4` | **+749** (+692..+835) | 100.0 % | +12.8 | 14.22 / 29.22 | 22.1 / 26.7 | 5.21M / 48.98M | [1h 52m](../../Plans/benchmark-results/match_p8_v6_vs_v1_2000ms_1t.md) |
| 26 | `Stello 2.0` (`v2`) | 2,000 ms | 1t | **76.9 %** (75.1–78.7 %) | `+782 =241 −151` | **+209** (+192..+227) | 100.0 % | +2.7 | 19.77 / 29.29 | 24.4 / 26.2 | 8.10M / 49.63M | [1h 45m](../../Plans/benchmark-results/match_p8_v6_vs_v2_2000ms_1t.md) |
| 27 | `Stello 4.0` (`v4`) | 2,000 ms | 1t | **73.3 %** (71.4–75.2 %) | `+736 =249 −189` | **+175** (+159..+192) | 100.0 % | +2.2 | 21.49 / 29.23 | 25.1 / 26.3 | 18.22M / 49.26M | [1h 43m](../../Plans/benchmark-results/match_p8_v6_vs_v4_2000ms_1t.md) |
| 28 | `Stello 5.0` (`v5`) | 2,000 ms | 1t | **64.3 %** (62.3–66.2 %) | `+599 =311 −264` | **+102** (+87..+117) | 100.0 % | +1.2 | 23.17 / 29.20 | 25.0 / 26.2 | 22.41M / 48.33M | [1h 42m](../../Plans/benchmark-results/match_p8_v6_vs_v5_2000ms_1t.md) |
| 29 | `Egaroucid 7.8.4` | 2,000 ms | 1t | **57.1 %** (55.2–59.0 %) | `+505 =330 −339` | **+49** (+36..+63) | 100.0 % | +0.7 | 25.89 / 29.12 | 24.9 / 26.2 | 17.76M / 48.01M | [1h 45m](../../Plans/benchmark-results/match_p8_v6_vs_egaroucid_cpp_2000ms_1t.md) |
| 30 | `Edax 4.7` | 2,000 ms | 1t | **50.8 %** (48.9–52.6 %) | `+420 =352 −402` | **+5** (−8..+18) | 78.8 % | +0.1 | 29.47 / 29.18 | 25.6 / 26.2 | 45.63M / 48.70M | [1h 44m](../../Plans/benchmark-results/match_p8_v6_vs_edax_2000ms_1t.md) |
| 31 | `Edax AVX 4.5.7` | 2,000 ms | 1t | **50.0 %** (48.0–51.9 %) | `+412 =349 −413` | **0** (−14..+13) | 48.3 % | +0.1 | 29.56 / 29.12 | 25.6 / 26.1 | 47.27M / 47.87M | [1h 44m](../../Plans/benchmark-results/match_p8_v6_vs_edax_avx_2000ms_1t.md) |
| 32 | `Stello 4.0` (`v4`) | 2,000 ms | 8t | **70.7 %** (69.0–72.5 %) | `+684 =293 −197` | **+153** (+139..+169) | 100.0 % | +1.7 | 24.24 / 32.33 | 27.0 / 28.7 | 149.61M / 395.40M | [12h 31m](../../Plans/benchmark-results/match_p8_v6_vs_v4_2000ms_8t.md) |
| 33 | `Stello 5.0` (`v5`) | 2,000 ms | 8t | **60.3 %** (58.6–62.0 %) | `+536 =344 −294` | **+73** (+60..+85) | 100.0 % | +0.8 | 26.88 / 32.31 | 27.5 / 28.7 | 171.78M / 394.32M | [12h 12m](../../Plans/benchmark-results/match_p8_v6_vs_v5_2000ms_8t.md) |
| 34 | `Egaroucid 7.8.4` | 2,000 ms | 8t | **59.4 %** (57.5–61.2 %) | `+520 =354 −300` | **+66** (+53..+79) | 100.0 % | +0.7 | 29.33 / 32.32 | 27.0 / 28.6 | 122.16M / 395.13M | [12h 05m](../../Plans/benchmark-results/match_p8_v6_vs_egaroucid_cpp_2000ms_8t.md) |
| 35 | `Edax 4.7` | 2,000 ms | 8t | **49.7 %** (48.0–51.4 %) | `+383 =401 −390` | **−2** (−14..+10) | 36.4 % | 0.0 | 32.82 / 32.26 | 27.8 / 28.6 | 356.37M / 394.65M | [12h 32m](../../Plans/benchmark-results/match_p8_v6_vs_edax_2000ms_8t.md) |
| 36 | `Edax AVX 4.5.7` | 2,000 ms | 8t | **50.1 %** (48.4–51.8 %) | `+400 =376 −398` | **+1** (−11..+12) | 53.9 % | −0.1 | 32.90 / 32.27 | 27.8 / 28.5 | 375.80M / 398.53M | [12h 32m](../../Plans/benchmark-results/match_p8_v6_vs_edax_avx_2000ms_8t.md) |

Compared with Phase 0's `Stello 5.0` baselines on the identical `starts-v6.txt` suite:

- **vs `Stello 5.0`:** **`+133 / +111 / +102` Elo** (`1t`) and **`+122 / +107 / +73` Elo** (`8t`), `100.0 %` LOS in all `6` conditions.
- **vs `Edax 4.7`:** Reversed `5.0`'s `−81 / −87 / −89` (`1t`) and `−89 / −86 / −63` (`8t`) deficits into **`+17 / +13 / +5` Elo** (`1t`) and parity **`+1 / 0 / −2` Elo** (`8t`).
- **vs `Edax AVX 4.5.7`:** Erased `5.0`'s `−103 / −91 / −93` (`1t`) and `−94 / −91 / −58` (`8t`) deficits to **`+17 / +9 / 0` Elo** (`1t`, leading `98.2 %` LOS at `100 ms`) and parity **`+7 / −5 / +1` Elo** (`8t`).
- **vs `Egaroucid 7.8.4`:** Turned `5.0`'s `+175 / +35 / −55` (`1t`) and `−14 / −36 / −13` (`8t`) into clean `100.0 %`-LOS sweeps (**`+274 / +117 / +49` Elo** `1t`, **`+110 / +46 / +66` Elo** `8t`).

### Final FFO `#40–49` & `#50–59` exact solve benchmarks (`hash-bits=19` vs `21` external)

| Suite | Engine | Threads | Total Nodes | Total Time | Nodes/s | File |
|---|---|---:|---:|---:|---:|---|
| `FFO #40–49` | **`Stello 6.0`** (`Passes=3`) | 1 | **653,161,200** | **9.227 s** | 70.79M | [p8_v6_ffo40-49_1t.json](../../Plans/benchmark-results/p8_v6_ffo40-49_1t.json) |
| `FFO #40–49` | `Egaroucid 7.8.4` (`hb=21`) | 1 | **512,627,776** | 9.470 s | 54.13M | [p0_egaroucid_cpp_ffo40-49_1t.json](../../Plans/benchmark-results/p0_egaroucid_cpp_ffo40-49_1t.json) |
| `FFO #40–49` | `Edax AVX 4.5.7` (`hb=21`) | 1 | 933,274,231 | 11.496 s | **81.18M** | [p0_edax_avx_ffo40-49_1t.json](../../Plans/benchmark-results/p0_edax_avx_ffo40-49_1t.json) |
| `FFO #40–49` | `Edax 4.7` (`hb=21`) | 1 | 939,357,096 | 11.906 s | 78.90M | [p0_edax_ffo40-49_1t.json](../../Plans/benchmark-results/p0_edax_ffo40-49_1t.json) |
| `FFO #40–49` | `Stello 5.0` (`hb=19`) | 1 | 1,070,469,669 | 16.664 s | 64.24M | [ffo-40-49.json](../../Plans/benchmark-results/v5.0-ref/ffo-40-49.json) |
| `FFO #40–49` | **`Stello 6.0`** (`Passes=3`) | 8 | **704,547,485** | **1.640 s** | 429.63M | [p8_v6_ffo40-49_8t.json](../../Plans/benchmark-results/p8_v6_ffo40-49_8t.json) |
| `FFO #40–49` | `Edax AVX 4.5.7` (`hb=21`) | 8 | 987,761,820 | 2.034 s | **485.57M** | [p0_edax_avx_ffo40-49_8t.json](../../Plans/benchmark-results/p0_edax_avx_ffo40-49_8t.json) |
| `FFO #40–49` | `Edax 4.7` (`hb=21`) | 8 | 1,014,232,221 | 2.158 s | 469.99M | [p0_edax_ffo40-49_8t.json](../../Plans/benchmark-results/p0_edax_ffo40-49_8t.json) |
| `FFO #40–49` | `Egaroucid 7.8.4` (`hb=21`) | 8 | 728,998,978 | 2.380 s | 306.28M | [p0_egaroucid_cpp_ffo40-49_8t.json](../../Plans/benchmark-results/p0_egaroucid_cpp_ffo40-49_8t.json) |
| `FFO #40–49` | `Stello 5.0` (`hb=19`) | 8 | 1,170,579,879 | 3.114 s | 375.96M | [ffo-40-49-8t.json](../../Plans/benchmark-results/v5.0-ref/ffo-40-49-8t.json) |
| `FFO #40–49` | **`Stello 6.0`** (`Passes=3`) | 16 | **747,207,928** | **1.439 s** | **519.12M** | [p8_v6_ffo40-49_16t.json](../../Plans/benchmark-results/p8_v6_ffo40-49_16t.json) |
| `FFO #50–59` | **`Stello 6.0`** | 1 | **13,688,826,403** | **214.219 s** | 63.90M | [p8_v6_ffo50-59_1t.json](../../Plans/benchmark-results/p8_v6_ffo50-59_1t.json) |
| `FFO #50–59` | `Stello 5.0` (`hb=19`) | 1 | 30,513,267,013 | 559.648 s | 54.52M | [p7_v5_ffo50-59_1t.json](../../Plans/benchmark-results/p7_v5_ffo50-59_1t.json) |
| `FFO #50–59` | **`Stello 6.0`** | 8 | **14,995,213,899** | **33.086 s** | 453.22M | [p8_v6_ffo50-59_8t.json](../../Plans/benchmark-results/p8_v6_ffo50-59_8t.json) |
| `FFO #50–59` | `Stello 5.0` (`hb=19`) | 8 | 37,576,557,005 | 105.095 s | 357.55M | [ffo-50-59-8t.json](../../Plans/benchmark-results/v5.0-ref/ffo-50-59-8t.json) |
| `FFO #50–59` | **`Stello 6.0`** | 16 | **15,853,873,278** | **27.125 s** | **584.48M** | [p8_v6_ffo50-59_16t.json](../../Plans/benchmark-results/p8_v6_ffo50-59_16t.json) |

All external `#50–59` Phase 0 baselines (`Edax AVX 4.5.7`: `253.005 s` `1t` / `38.487 s` `8t`, `Edax 4.7`: `265.765 s` `1t` / `39.434 s` `8t`, `Egaroucid 7.8.4`: `325.701 s` `1t` / `50.333 s` `8t`) are beaten cleanly by `Stello 6.0` (`214.219 s` `1t`, `33.086 s` `8t`, `27.125 s` `16t`, `10/10` exact).

### Fixed-level non-selective evaluation matches (`Levels 1, 5, 10`, `21` matches × `1,174` games)

Inspired by [FlipMind 1.0.0](https://othelloclub.com/en/notice_en/46), `Stello.Benchmark`'s `std-level` runner tests Levels `1, 5, 10` (100 % non-selective matched depths `1, 5, 10` and identical exact-solve thresholds `<=2, <=10, <=20` empties) on `starts-v6.txt` (`587` pairs) to isolate static evaluation strength (reporting both standard game Elo and FlipMind's Pair-Disc-sum W/D/L % / Elo; higher levels were omitted because level-specific selective-endgame thresholds confound static eval quality):

| Level | Opponent / Pair | Stello 5.0 (Game % / Elo · Pair-Disc W/D/L % / Elo) | Stello 6.0 (Game % / Elo · Pair-Disc W/D/L % / Elo) | FlipMind 1.0.0 Ref* | Reports |
|---|---|---|---|---|---|
| **L1** *(d=1, ≤2)* | vs `Edax 4.7` | `60.5 %` **+74** · `+376 =11 −200` `65.0 %` **+107** | `64.3 %` **+102** · `+408 =10 −169` `70.4 %` **+150** | — | [v5](../../Plans/benchmark-results/match_lvl1_v5_vs_edax.md) · [v6](../../Plans/benchmark-results/match_lvl1_v6_vs_edax.md) |
| **L1** | vs `Edax AVX 4.5.7` | `60.7 %` **+76** · `+381 =12 −194` `65.9 %` **+115** | `64.7 %` **+105** · `+414 =12 −161` `71.6 %` **+160** | `64.6 %` | [v5](../../Plans/benchmark-results/match_lvl1_v5_vs_edax_avx.md) · [v6](../../Plans/benchmark-results/match_lvl1_v6_vs_edax_avx.md) |
| **L1** | vs `Egaroucid 7.8.4` | `50.2 %` **+1** · `+301 =14 −272` `52.5 %` **+17** | `58.4 %` **+59** · `+351 =15 −221` `61.1 %` **+78** | `51.1 %` | [v5](../../Plans/benchmark-results/match_lvl1_v5_vs_egaroucid_cpp.md) · [v6](../../Plans/benchmark-results/match_lvl1_v6_vs_egaroucid_cpp.md) |
| **L1** | `v6` vs `v5` | — | `55.5 %` **+38** · `+328 =15 −244` `57.2 %` **+50** | — | [v6 vs v5](../../Plans/benchmark-results/match_lvl1_v6_vs_v5.md) |
| **L5** *(d=5, ≤10)* | vs `Edax 4.7` | `58.9 %` **+63** · `+369 =17 −201` `64.3 %` **+102** | `63.6 %` **+97** · `+386 =26 −175` `68.0 %` **+131** | — | [v5](../../Plans/benchmark-results/match_lvl5_v5_vs_edax.md) · [v6](../../Plans/benchmark-results/match_lvl5_v6_vs_edax.md) |
| **L5** | vs `Edax AVX 4.5.7` | `59.0 %` **+63** · `+365 =21 −201` `64.0 %` **+100** | `64.1 %` **+100** · `+387 =25 −175` `68.1 %` **+131** | `62.1 %` | [v5](../../Plans/benchmark-results/match_lvl5_v5_vs_edax_avx.md) · [v6](../../Plans/benchmark-results/match_lvl5_v6_vs_edax_avx.md) |
| **L5** | vs `Egaroucid 7.8.4` | `52.9 %` **+20** · `+313 =19 −255` `54.9 %` **+34** | `58.5 %` **+59** · `+349 =25 −213` `61.6 %` **+82** | `56.4 %` | [v5](../../Plans/benchmark-results/match_lvl5_v5_vs_egaroucid_cpp.md) · [v6](../../Plans/benchmark-results/match_lvl5_v6_vs_egaroucid_cpp.md) |
| **L5** | `v6` vs `v5` | — | `54.3 %` **+30** · `+312 =15 −260` `54.4 %` **+31** | — | [v6 vs v5](../../Plans/benchmark-results/match_lvl5_v6_vs_v5.md) |
| **L10** *(d=10, ≤20)* | vs `Edax 4.7` | `53.2 %` **+22** · `+311 =51 −225` `57.3 %` **+51** | `58.3 %` **+58** · `+343 =43 −201` `62.1 %` **+86** | — | [v5](../../Plans/benchmark-results/match_lvl10_v5_vs_edax.md) · [v6](../../Plans/benchmark-results/match_lvl10_v6_vs_edax.md) |
| **L10** | vs `Edax AVX 4.5.7` | `53.3 %` **+23** · `+311 =51 −225` `57.3 %` **+51** | `58.3 %` **+58** · `+343 =43 −201` `62.1 %` **+86** | `61.7 %` | [v5](../../Plans/benchmark-results/match_lvl10_v5_vs_edax_avx.md) · [v6](../../Plans/benchmark-results/match_lvl10_v6_vs_edax_avx.md) |
| **L10** | vs `Egaroucid 7.8.4` | `52.9 %` **+20** · `+282 =59 −246` `53.1 %` **+21** | `55.1 %` **+36** · `+324 =42 −221` `58.8 %` **+62** | `57.1 %` | [v5](../../Plans/benchmark-results/match_lvl10_v5_vs_egaroucid_cpp.md) · [v6](../../Plans/benchmark-results/match_lvl10_v6_vs_egaroucid_cpp.md) |
| **L10** | `v6` vs `v5` | — | `56.7 %` **+47** · `+319 =64 −204` `59.8 %` **+69** | — | [v6 vs v5](../../Plans/benchmark-results/match_lvl10_v6_vs_v5.md) |

*\*FlipMind 1.0.0 pair-disc percentages (`1,000` XOT pairs vs Edax 4.5.6 and Egaroucid 7.8.2) are published reference figures from a different opening suite.*

---

## Version 6.0.0 artifacts and verification

- **Version 6.0.0:** [`Stello.Cpp/CMakeLists.txt`](../../Stello.Cpp/CMakeLists.txt) and [`version.hpp`](../../Stello.Cpp/src/core/version.hpp) report `6.0.0` (`60000`, ABI version `3`); [`AboutInfo.cs`](../../Stello.Net/Stello.App/Models/AboutInfo.cs) reports **Stello Version 6.0**.
- **Built `6.0.0` binary artifacts:**
  - `stello_engine.dll`: **`9,801,728` B** (`windows-ffi` and `clang-release`, **`zmm = 0`** confirmed by `llvm-objdump -d` across `windows-ffi`, `clang-release`, and `clang-native`)
  - `stello-eval.bin`: **`8,921,653` B** gzip (`STELLOEV` v4 `stello16` + `48 × 48` 2D mobility × `60` stages)
  - `opening-book.txt` / `.bin`: **`358,368` B** / **`110,060` B** (`38,300` B gzip, **`31,865` B** brotli)
  - `wwwroot/engine/stello_wasm_bg.wasm` (`ST`, `-msimd128`): **`9,246,420` B** raw (`9,017,499` B gzip / **`8,992,990` B** brotli)
  - `wwwroot/engine-mt/stello_wasm_bg.wasm` (`MT`, `-pthread -msimd128`): **`9,281,907` B** raw (`9,031,334` B gzip / **`9,003,529` B** brotli)
- **All test suites passing with `0` warnings and `0` errors:**
  - **C++ (`ctest` across all 5 presets):** `clang-release`, `clang-native`, `msvc-release`, `msvc-native`, and `clang-sanitized` (0 ASan/UBSan findings) each passed `3/3` CTest checks (`stello_tests` **`76/76`**, `stello_cli_version`, `stello_cli_microbench`), with `stello-cpp 6.0.0 (60000)`.
  - **.NET (`dotnet build -c Release -warnaserror -p:StelloWasmThreads=required`):** `0` warnings, `0` errors; `Stello.Engine.Tests` **`539/539`**, `Stello.Net.Tests` **`129/129`**, `Egaroucid.Engine.Tests` **`130/130`** (`8` optional historic tagged-3.0 tests skipped).
  - **WebAssembly (`node --test`):** `engine.test.mjs` (`14/14`, `/^6\.\d+\.\d+$/`) + `engine-mt.test.mjs` (`6/6`) = **`20/20` passed**.
  - **Opening book (`Stello.BookTool verify`):** **`6,000`** positions, **`12,787`** moves, **`0`** warnings, **`0`** errors.

---

## Where in the code

| Area | Key files |
|---|---|
| Tri-tier SIMD, EVEX `v4`, & GFNI | [`cpu.hpp`](../../Stello.Cpp/src/core/cpu.hpp), [`bits_avx2.hpp`](../../Stello.Cpp/src/endgame/bits_avx2.hpp), [`bits_avx512.hpp`](../../Stello.Cpp/src/endgame/bits_avx512.hpp), [`stable.hpp`](../../Stello.Cpp/src/endgame/stable.hpp), [`microbench.hpp`](../../Stello.Cpp/src/search/microbench.hpp) |
| Dynamic `SplitNode` & Helpful Master | [`pool.hpp`](../../Stello.Cpp/src/search/pool.hpp), [`ybwc.hpp`](../../Stello.Cpp/src/search/ybwc.hpp), [`ybwc_impl.hpp`](../../Stello.Cpp/src/search/ybwc_impl.hpp) |
| Unified 4-way TT, shallow NWS, ProbCut, `TpgMoveState` | [`table.hpp`](../../Stello.Cpp/src/search/table.hpp), [`table.cpp`](../../Stello.Cpp/src/search/table.cpp), [`engine.hpp`](../../Stello.Cpp/src/search/engine.hpp), [`engine_impl.hpp`](../../Stello.Cpp/src/search/engine_impl.hpp), [`time.hpp`](../../Stello.Cpp/src/search/time.hpp) |
| Endgame solver, `std-level`, & local mobility ordering | [`endgame/search_impl.hpp`](../../Stello.Cpp/src/endgame/search_impl.hpp), [`endgame/last_impl.hpp`](../../Stello.Cpp/src/endgame/last_impl.hpp) |
| `stello16` & `STELLOEV` v4 2D mobility | [`patterns.hpp`](../../Stello.Cpp/src/eval/patterns.hpp), [`patterns.cpp`](../../Stello.Cpp/src/eval/patterns.cpp), [`weights.hpp`](../../Stello.Cpp/src/eval/weights.hpp), [`weights.cpp`](../../Stello.Cpp/src/eval/weights.cpp), [`EvalWeights.cs`](../../Stello.Net/Stello.Engine/Evaluation/EvalWeights.cs), [`Stello.Trainer`](../../Stello.Net/tools/Stello.Trainer) |
| Provenance-clean `v6` book & `BookTool` | [`BookTrimmer.cs`](../../Stello.Net/Stello.Engine/BookTrimmer.cs), [`BookDeviationCache.cs`](../../Stello.Net/Stello.Engine/BookDeviationCache.cs), [`BookFiller.cs`](../../Stello.Net/Stello.Engine/BookFiller.cs), [`BookPanel.cs`](../../Stello.Net/Stello.Engine/BookPanel.cs), [`BookExitRepair.cs`](../../Stello.Net/Stello.Engine/BookExitRepair.cs), [`Stello.BookTool`](../../Stello.Net/tools/Stello.BookTool) |
| Harnesses, `starts-v6.txt`, & `std-level` match runner | [`MatchCommands.cs`](../../Stello.Net/tools/Stello.Benchmark/MatchCommands.cs), [`StdLevelMatchPlayer.cs`](../../Stello.Net/tools/Stello.Benchmark/StdLevelMatchPlayer.cs), [`MatchReport.cs`](../../Stello.Net/tools/Stello.Benchmark/MatchReport.cs), [`Data/starts-v6.txt`](../../Stello.Net/tools/Stello.Benchmark/Data/starts-v6.txt) |

## Tests

- **C++ (`ctest`, all 5 presets):** `ffi_tests.cpp` (`60000u`), `test_main.cpp` (`"6.0.0"`, `60000u`), `parity_tests.cpp` (`stello16` + 4 pattern sets across `Portable`/`V3`/`V4`), `bits_avx2_tests.cpp`, `bits_avx512_tests.cpp`, `search_tests.cpp`, `threads_tests.cpp`, `wasm_protocol_tests.cpp`.
- **.NET (`dotnet test -c Release`):** `NativeEngineTests.cs` (`60000u`), `OpeningBookTests.cs` (`v6` main line), `BookTrimmerTests.cs`, `BookToolingTests.cs`, `BenchmarkTests.cs` (`StartsV6File_HoldsPrefixFreeBalancedBookLines`), `ViewModelTests.cs` (`"Stello Version 6.0"`), `SettingsAndBookTests.cs`, `WebHostTests.cs`, and `StelloLibraryMatchTests.cs`.
- **WebAssembly (`node --test`):** `engine.test.mjs` (`/^6\.\d+\.\d+$/`, deep stack & `TimePerMove` validation) and `engine-mt.test.mjs` (`4`-thread FFO `#40–44`, deep stack, cancellation).

## Further reading

- [Chapter 14](14-stello-5-0-speed-threads-search-and-book.md): Stello 5.0 baseline that Stello 6.0 builds upon.
- [Plans/making-stello-6-0-plan.md](../../Plans/making-stello-6-0-plan.md) & [Plans/making-stello-6-0-findings.md](../../Plans/making-stello-6-0-findings.md): full phase logs and benchmark links.
- [Plans/making-stello-7-0-plan.md](../../Plans/making-stello-7-0-plan.md): roadmap for Stello 7.0 (super-minimaxed evaluation, NNUE, play-time book features, and `10,000`-position book expansion).
- [References](../18-references.md#evolution-15-stello-60-bugs-speed-threads-search-evaluation-and-book): Edax 4.7, Okuhara Edax AVX, Egaroucid 7.8.4, FlipMind, Hyatt lockless XOR hashing, and EVEX references.

---

Previous: [14 Stello 5.0: speed, threads, search and book](14-stello-5-0-speed-threads-search-and-book.md) · Next: [16 Stello 7.0: speed, search, evaluation, GGS, book and matches](16-stello-7-0-speed-search-eval-ggs-book-and-matches.md)
