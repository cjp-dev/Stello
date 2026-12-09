# Stello 7.0 Planning Task — Phase 1: Speed (Zero-Node-Change Optimizations)

You are investigating and curating **Phase 1: Speed** of `Plans/making-stello-7-0-plan.md` for **Stello 7.0**.

Your mission is to find **high-confidence, zero-node-change wall-time speedups** ("same work, less wall time"): verify and refine the 4 candidate items currently drafted under `## Phase 1: Speed` in `Plans/making-stello-7-0-plan.md`, discover **2–4 new, non-duplicate, high-upside improvements** (new micro-architectural/SIMD/data-layout ideas, reconfigurations, or refinements of current kernels), document any tempting leads you falsify under a concise **`Screened out`** note, and **edit `Plans/making-stello-7-0-plan.md` directly**.

---

## 1. Mandatory Onboarding Reads (Read First)

Before forming hypotheses, read these files in order:
1. `Content and state of the Stello project as of 2026.12.08.md` — full 234-line architectural, hardware, benchmark, and working-rules snapshot. *(Note also the latest Phase 8 `500 ms 8t` results in `Plans/benchmark-results/match_p8_v6_vs_edax_avx_500ms_8t.md` and `match_p8_v6_vs_egaroucid_cpp_500ms_8t.md`: Stello 6.0 now beats native `egaroucid-cpp` by `+46` Elo [`56.6%`] and is dead-even [`49.3%`, `-5` Elo] with native `edax-avx` at `317.6M` vs `304.9M` NPS.)*
2. `Plans/making-stello-7-0-plan.md` — read the entire 6-phase plan so you understand:
   - What is already proposed in **Phase 1: Speed** (Items 1–4 and **Gate S7**), and
   - What belongs to **Phase 2 (threads)**, **Phase 3 (search)**, **Phase 4 (the endgame)**, **Phase 5 (evaluation)**, and **Phase 6 (opening book)** so you never duplicate items across phases.
3. Prior speed investigations and measured outcomes:
   - `Plans/making-stello-6-0-findings.md` lines `245–403` (Phase 2 Speed + Phase 2 Addendum: kept kernels, `microbench` cycles, and all 12+ rejected/reverted speed trials), plus lines `574–583` (Phase 4 Item 1D/1E hot-loop codegen sensitivity) and lines `881–990` (Phase 5 endgame profile & Item 4B/5D register-pressure lessons).
   - `Plans/Possible remaining Stello speed optimizations.md` (whose Priorities 1–4 were tested in the 6.0 Phase 2 Addendum).
   - `Plans/making-stello-5-0-findings.md` lines `85–225` (AVX2/BMI2 dispatch, incremental `PatternState`, WASM `-msimd128`, cross-TU disassembly).

---

## 2. Strict Execution & Safety Boundaries

- **DO NOT modify any engine, app, test, or doc files** under `Stello.Cpp/`, `Stello.Net/`, `Stello.Rust/`, or `docs/`. Only `Plans/making-stello-7-0-plan.md` may remain modified when you finish.
- **DO NOT build binaries or run timing benchmarks / matches** (`cmake --build`, `dotnet build`, `ctest`, `stello-cpp microbench`, `mid-bench`, `solve-bench`, `match`). Stello 6.0 Phase 8 release runs may be active or queued, and Working Rule #1 strictly forbids unapproved CPU-heavy runs.
- **Quick (< 1 s) read-only offline sanity scripts ARE allowed and encouraged:** You may run lightweight Python or PowerShell checks (< 1 s wall time) against static repo assets (`Stello.Net/tools/Stello.Benchmark/Data/*.txt`, `Stello.Cpp/tests/data/*.txt`, `Stello.Net/Book/stello-eval.bin`, or saved JSONs in `Plans/benchmark-results/`) to verify mathematical equivalences, value ranges, cache-line footprints, or structural opportunity counts. **Delete any temporary scratch files before finishing.**
- **DO NOT run `git commit`:** Leave `Plans/making-stello-7-0-plan.md` uncommitted for review.

---

## 3. Phase 1 Gate (`Gate S7`), Hardware Priorities & Hot Call Sites

- **Gate S7 invariant (non-negotiable for Phase 1):** Every Phase 1 candidate must preserve **100% exact 1-thread per-root parity** across all benchmark suites and the unchanged 105 signatures in `Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt`: identical position coverage, move (including tie-breaking), score, `ScoreKind`, depth, **exact node count**, and **exact evaluation count** across `Portable`, `V3`, `V4`, and WASM `ST` / `MT`-at-1-thread. Never alter pruning thresholds, move ordering, tie order, or hash replacement here.
- **Hardware & platform balance:**
  - **Primary focus:** General data-layout/call-site efficiency and native x86-64 performance on **AMD Ryzen 7 7800X3D** (Zen 4, 96 MB 3D V-Cache L3, 1-cycle `PEXT`, `CpuTier::V4` 256-bit EVEX AVX-512VL/CD/DQ/BW + GFNI with **strict `zmm = 0`**, and `CpuTier::V3` AVX2+BMI2; zero external runtime dependencies; `32.0 MiB` `hash-bits=19` DTLB sweet spot).
  - **Browser WebAssembly (`stello_wasm` ST & MT4, Emscripten `-msimd128`):** High-leverage WASM `-msimd128` speedups are welcome alongside native improvements, and every native/shared change must keep WASM regression-free.
- **Current `Stello.Cpp` hot-path map & `v4` cycle baseline (`clang-release`):**
  - **Bitboards & flips:** `Stello.Cpp/src/endgame/bits.hpp`, `bits_avx2.hpp`, `bits_avx512.hpp` (`flips` `4.08` cyc, `legal_moves` `8.07` cyc, `legal_and_potential` `9.63` cyc, `horizontal_mirror` `0.37` cyc GFNI).
  - **Stability & last-4 solver:** `Stello.Cpp/src/endgame/stable.hpp`, `stable.cpp` (`64 KB g_edge_table`, `stable_of` `13.69` cyc), `last_impl.hpp` (`simul_last_flip_bmi2`, `solve_1` `6.95` cyc, `last4_fast..last1_fast` with deferred `LastStats` and partial `__m128i` `probe_flips_fast`).
  - **Pattern + Format v4 2D mobility eval:** `Stello.Cpp/src/eval/patterns.hpp`, `patterns.cpp`, `patterns_bmi2.cpp`, `weights.hpp`, `weights.cpp`, `Stello.Cpp/src/search/eval_avx2_detail.hpp`, `kernel.hpp` (`PatternState` `alignas(32) uint16_t features[64]`, `eval_advance` `6.61` cyc, `eval_sum` `116.90` cyc via `sum_gather_avx2_vpaddw` guarded by `packed_vpaddw_safe()`, `eval_after_move` `141.53` cyc, Format v4 `48 × 48` single-lookup 2D mobility per stage, `Portable`-only `SiblingBaseline`).
  - **Midgame search hot path (note 6.0 Phase 4 shift!):** `Stello.Cpp/src/search/engine_impl.hpp` (`eval1_nws` at line `1140`, `eval2_nws` at line `1261`, `look == 2` NWS static priority at line `985`, `search_inc_deep` `hash_move`-first at line `1382`, recursive `try_probcut_inc` at line `1785`). In deep midgame (`deep24 d20`), **`eval1_nws` + `eval2_nws` + `look == 2` NWS account for `97.11%` of all work**, and `92.19%` of work occurs inside ProbCut trees!
  - **Endgame search hot path (note 6.0 Phase 5 shift!):** `Stello.Cpp/src/endgame/search_impl.hpp` (`end_window` line `233`, `end_deep` line `403`, `try_end_probcut` line `606`, `ordering_value` line `704`, `end_local` line `784`, `end_simple` line `910`, `end_fast` line `1035`) and `local.hpp`. On FFO `#50–59`, **empties `1..13` represent `87.4%` of all nodes** (`26.4B / 30.2B`).
  - **Unified TT & PGO:** `Stello.Cpp/src/search/table.hpp`, `table.cpp`, `Stello.Cpp/cmake/build_pgo.cmd`.

---

## 4. Curated "Do NOT Repeat" Ledger

### A. Already tested & rejected/reverted in Stello 5.0 / 6.0 (Do NOT re-propose)
1. **Forwarding `moves` from midgame `search_inc` into `try_probcut_inc` & `eval_state_score`** (`6.0 Phase 4 Item 1E`, `making-stello-6-0-findings.md#L581`): preserved node parity, slowed 4/5 multi-sample suites due to register/argument pressure in `search_inc`.
2. **Per-sibling static ordering score cache (`score_by_sq[64]`) into child `try_probcut_inc`** (`6.0 Phase 2 Addendum Priority 3`, `#L371`): low consumption rate (`22–35%` before `1A`, even lower after `hash_move`-first skips ordering on `64–71%` of cutoffs); flat/negative wall time.
3. **Sibling-delta pattern evaluation (`SiblingBaseline`) on `v3`/`v4`, WASM `-msimd128`, or `look == 0`** (`6.0 Phase 2 Addendum Priority 4`, `#L374`): already kept strictly on native `Portable` `search_inc_deep`; regressed `v3`/`v4` (`-0.3%` to `-2.4%` vs `VPGATHERDD`+`VPADDW`) and WASM SIMD128 (`-0.6%` to `-1.7%`).
4. **16-bit `loc[64]` stack store / dynamic 11-bucket eval loop / 11-pointer unrolled scalar eval** (`6.0 Phase 2`, `#L267–268`): Zen 4 store-to-load forwarding stalls (`+18` cyc).
5. **`dual_legal_moves_avx2` & old Format-v3 staged `min_mob` early branches** (`6.0 Phase 2`, `#L269`): slowed `mid-d14` (`1.689 → 1.700 s`) in the pre-`eval1_nws` Format-v3 engine. *(Only reconsider leaf mobility skipping if you can prove via Format v4 stage bounds + `eval1_nws` cutoff distribution that a branchless or extreme-margin structure avoids the branch misprediction penalty that killed the old staged check.)*
6. **Insertion sort / `switch` `single_square_score` (`-12%`), runtime `concurrent_tt` `1t` branching, hardware `CRC32C` TT hash (`1.61` vs `0.93` cyc), and unconditional entry TT prefetching** (`6.0 Phase 2`, `#L270–278`).
7. **Incremental `FullLines` propagation, removing `FLIP_NEIGHBOURS` guards on `last3` moves 2/3, 256-bit `flips_avx512_gfni` (`6.36` vs `4.08` cyc), LUT-free AVX-512CD `last1_fast` (`9.02` vs `6.95` cyc), and WASM `flip_sse_acepck` / `3× byteswap64` `legal_moves`** (`6.0 Phase 2`, `#L272–277`).
8. **Single-row `24 KiB LocalTable24` (`+19.6%` nodes) and scalar 12-register `PARITY_CASE[64]` pre-sort in `last4_fast` (`5D-pcase`, `+18.14 s` on `#50–59` from GP stack spills + alters node counts)** (`6.0 Phase 5`, `#L926`, `#L986`).
9. **Placing extra branches directly inside `search_root` / `search_inc` hot move loops** (`6.0 Phase 4 Item 1D`, `#L577`): even a single `[[unlikely]]` check in `search_inc` cost `+2.76%` until moved inside `eval_after_move_score_bounded`.

### B. Already proposed in `Plans/making-stello-7-0-plan.md` Phase 1 (Verify/refine, do NOT duplicate)
- **Item 1:** Pass already-computed `legal` into `try_end_probcut` (`endgame/search_impl.hpp#L606`) for own-mobility popcount and `known_legal` verifier entry.
- **Item 2:** Center-nearest ternary power permutation of runtime pattern-weight tables (`eval/patterns.cpp`, `eval/weights.cpp`) to cluster sibling cache lines.
- **Item 3:** Build one parent `PatternState` on demand across siblings in `depth == 1` (`16–31e`) `ordering_value` (`endgame/search_impl.hpp#L562`, `#L704`).
- **Item 4:** Lossless `16 B`/entry (`168 → 112 KiB`/worker) packing of `LocalTable` (`endgame/local.hpp#L9`) using bijective 10-bit bucket recovery.

---

## 5. Reference Sources & Targeted Starting Clues

Explore these local and external sources, treating the clues below as **starting leads to verify or falsify — NOT a closed list**. You are expected to inspect the actual code and discover your own high-leverage candidates as well:

### Reference code & literature
- **Local `edax-reversi-AVX-master/src/`** (Toshihiko Okuhara's AVX2 / AVX-512VL / BMI2 fork): `endgame_sse.c`, `endgame.c`, `count_last_flip_*.c`, `flip_avx512cd.c`, `board_sse.c`, `eval_sse.c`, `midgame.c`, `hash.c`, `move.c`.
- **Local `Egaroucid-main/src/engine/`** (Takuto Yamana): `evaluate_simd.hpp`, `endsearch_nws.hpp`, `endsearch_nws_last_simd.hpp`, `last_flip_simd.hpp`, `mobility_simd.hpp`, `stability.hpp`, `midsearch_nws.hpp`, `transposition_table.hpp`.
- **External web references (`docs/31-references.md` + web search):**
  - Okuhara's optimization notes: <http://www.amy.hi-ho.ne.jp/okuhara/edaxopt.htm> and <http://www.amy.hi-ho.ne.jp/okuhara/bitboard.htm>
  - Egaroucid technical explanation: <https://www.egaroucid.nyanyan.dev/en/technology/explanation/>
  - Stockfish low-level TT / SIMD / PGO / memory-layout techniques: <https://github.com/official-stockfish/Stockfish>
  - Other top open-source Othello engines (e.g., `borassi/othello-sensei` on GitHub).

### Starting comparison clues to audit in `Stello.Cpp`
1. **XMM-resident `(__m128i OP, __m128i empties)` leaf solver (`last4_fast..last1_fast`) without changing move order:** Compare `Stello.Cpp/src/endgame/last_impl.hpp` (which passes `uint64_t own, uint64_t opponent` and scalar `p0..p3` in GP registers and transfers GP↔XMM on every `probe_flips_fast` / `flips` call) against Okuhara's `edax-reversi-AVX-master/src/endgame_sse.c#L54-L374` (`__vectorcall`, keeping `(own, opponent)` in one `__m128i OP` via `_mm_shuffle_epi32(OP, SWAP64)` and `board_flip_next`, and empty coordinates in `__m128i`). Note: keep Stello's exact square order so 1-thread node counts remain 100% identical!
2. **Endgame boundary & `1..13e` (`87.4%` of `#50–59` nodes) call/dispatch overhead in `endgame/search_impl.hpp`:**
   - Check `end_deep` lines `515` (`hash_move`) and `587` (sibling loop): when `empties == local_cutoff + 1` (`14` in exact solve, `10` in selective `SEL_END_LOCAL_EMPTIES = 9`), `end_deep` recurses into `end_deep(..., empties - 1, ...)` instead of dispatching directly to `end_local` (and line `515` passes `LEGAL_UNDEFINED` even if `mv.replies` could be avoided or passed, or bounces through `end_deep`'s frame prologue before hitting line `416`)!
   - Also audit `end_local` (`784`), `end_simple` (`910`), and `end_fast` (`1035`) against `edax-reversi-AVX-master/src/endgame.c` and `Egaroucid-main/src/engine/endsearch_nws.hpp` for redundant mask regenerations, `LocalMove` stack/register traffic, or `7–13e` `Edax-fast` weighted-mobility / corner-mask arithmetic that can be vectorized or simplified with zero move-order change.
3. **Post-Phase-4 midgame shallow NWS hot path (`eval1_nws`, `eval2_nws`, `look == 2` NWS in `engine_impl.hpp#L985-L1378` & `kernel.hpp#L121-L166`):** Since `97.1%` of midgame visits now execute here (created *after* Phase 2's speed pass!), audit what redundant work executes on every shallow scout visit/leaf — e.g., `PatternState` copy/advance traffic across `eval2_nws → eval1_nws`, duplicate hash key / prefetch calculations (`compute_slot_index` vs `compute_hash_key` in `table.hpp#L73-L93`), `known_legal` pass-through gaps in `look == 2` → `eval2_nws` or `eval2_nws` → `eval1_nws`, or Format v4 `48 × 48` 2D mobility lookup/clamping arithmetic.
4. **Stale PGO training workload (`Stello.Cpp/cmake/build_pgo.cmd`) & WASM `-msimd128` hot kernels:** Check what `build_pgo.cmd` currently profiles (written in Phase 2 before recursive ProbCut, `eval1_nws`/`eval2_nws`, Phase 5 solver preparation, and Format v4 2D mobility!) and check whether WASM `-msimd128` has an untouched bottleneck in `eval/patterns.cpp`, `endgame/bits.hpp`, or `last_impl.hpp`.

---

## 6. How to Edit `Plans/making-stello-7-0-plan.md`

1. **Audit & refine existing Phase 1 Items 1–4:**
   - Verify every line reference, invariant, and claim in Items 1–4 against current `Stello.Cpp` code.
   - Keep valid items, tightening call-site details, edge-case invariants, or falsification counters if you spot subtleties.
   - Demote an existing item to **`Screened out`** *only* if code inspection or an offline math/corpus check concretely falsifies it (stating the exact counter-evidence).
2. **Append 2–4 high-confidence NEW items (`### 5.`, `### 6.`, ...):**
   - Prioritize quality and expected wall-time ROI over quantity. Every added item must strictly satisfy **Gate S7** (zero 1-thread node/move/score/eval change).
   - Match the exact prose density and structure of `Plans/making-stello-7-0-plan.md`:
     - Imperative `### N. <Action title>` heading.
     - Exact relative file+line markdown links (`[label](../Stello.Cpp/src/...#L...)`, `[label](making-stello-6-0-findings.md#L...)`, `[label](../edax-reversi-AVX-master/src/...#L...)`).
     - Concrete mechanism at the call site, why it differs from rejected 5.0/6.0 trials, and any offline corpus/range/instruction verification you ran (explicitly distinguishing static counts from live cache misses or wall time).
     - Cheap first counter/falsification check before full rollout, strict parity/safety invariants (`0` mask = known pass vs `LEGAL_UNDEFINED`, restricted `only_moves`, side swaps, `packed_vpaddw_safe()` custom-model fallback, `zmm = 0`, WASM parity), and target native/WASM benchmark suites.
3. **Add a concise `**Screened out:**` paragraph** right before `**Gate S7 (Speed):**` recording tempting Phase 1 ideas you investigated and rejected via code/offline checks so future sessions don't re-investigate them.
4. **Cross-phase capture (forward stubs to Phases 2–4):**
   - Do **not** put node-changing or multi-thread-only ideas inside Phase 1.
   - If during your code audit you uncover a strong, non-duplicate lead that belongs to **Phase 2 (threads)**, **Phase 3 (search)**, or **Phase 4 (the endgame)**, add a short stub (`### [Cross-phase lead from Phase 1] <Title>`, 3–5 lines naming the call site, mechanism, and why it belongs to that phase's gate) right above that later phase's Gate block in `Plans/making-stello-7-0-plan.md` so the next agent can verify and expand it.
5. **Final clean check:** Ensure any temporary scratch scripts are deleted and `git diff -- Plans/making-stello-7-0-plan.md` is clean, accurate, and properly formatted. Summarize your refinements, new Phase 1 candidates, screened-out leads, and any cross-phase stubs in your response.
