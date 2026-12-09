# Stello 7.0 Planning Task — Phase 2: Threads (Parallel Scaling & Work Efficiency)

You are investigating and curating **Phase 2: threads** of `Plans/making-stello-7-0-plan.md` for **Stello 7.0**.

Your mission is to find **high-confidence parallel search and thread-scheduling improvements** (`8t`, `15t`/`16t` desktop SMT, and `4t` WebAssembly MT) that deliver repeatable wall-time speedups or equal-clock playing-strength gains without breaking 1-thread parity or solver exactness: verify and refine the 4 candidate items (plus any `[Cross-phase lead]` stubs left by Phase 1) under `## Phase 2: threads` in `Plans/making-stello-7-0-plan.md`, discover **2–4 new, non-duplicate, high-upside improvements**, document falsified temptations under a concise **`Screened out`** note, and **edit `Plans/making-stello-7-0-plan.md` directly**.

---

## 1. Mandatory Onboarding Reads (Read First)

Before forming hypotheses, read these files in order:
1. `Content and state of the Stello project as of 2026.12.08.md` — full 234-line architectural, hardware, benchmark, and working-rules snapshot. *(Note also the latest Phase 8 `500 ms 8t` match reports in `Plans/benchmark-results/match_p8_v6_vs_edax_avx_500ms_8t.md` and `match_p8_v6_vs_egaroucid_cpp_500ms_8t.md`: at `8t`, Stello 6.0 beats native `egaroucid-cpp` by `+46` Elo [`56.6%`, `317.7M` vs `104.3M` NPS] and is dead-even [`49.3%`, `-5` Elo, `317.6M` vs `304.9M` NPS] with native `edax-avx`.)*
2. `Plans/making-stello-7-0-plan.md` — read the entire 6-phase plan (including any updates just made to **Phase 1: Speed** and any `[Cross-phase lead]` stubs placed under **Phase 2: threads**) so you preserve strict phase boundaries across Phases 1–6.
3. Prior threading designs, post-mortems, and tuning records:
   - `Plans/making-stello-6-0-findings.md` lines `404–519` (Phase 3 Threads: dynamic stack `SplitNode`/`WaveSplitNode`, Helpful Master, Stage 3 sweeps `3a–3d`, and post-review safety fixes), lines `782–796` (Phase 4 worker `probcut_level` propagation), lines `815` (post-MPC `8t` re-check `5E`), and lines `991–1006` (Phase 5 `8t`/`16t` YBWC retuning & `15t` desktop `Automatic`).
   - `Plans/Thread feedback.md` (critical review lessons on nested Helpful Master `Cancel`/`MoveNow` forwarding, throwing `ProgressCallback` unwinding, and atomic `live_best` snapshots).
   - `Plans/making-stello-5-0-findings.md` lines `226–293` (root splits, brother cuts, `(workers + 2) / 4` Lazy SMP) and `Plans/making-stello-3-findings.md` lines `538–700` (initial Rust Lazy SMP + YBWC trials).

---

## 2. Strict Execution & Safety Boundaries

- **DO NOT modify any engine, app, test, or doc files** under `Stello.Cpp/`, `Stello.Net/`, `Stello.Rust/`, or `docs/`. Only `Plans/making-stello-7-0-plan.md` may remain modified when you finish.
- **DO NOT build binaries or run timing benchmarks / matches** (`cmake --build`, `dotnet build`, `ctest`, `mid-bench`, `solve-bench`, `match`). Stello 6.0 Phase 8 release runs may be active or queued, and Working Rule #1 strictly forbids unapproved CPU-heavy runs.
- **Quick (< 1 s) read-only offline sanity scripts ARE allowed and encouraged:** You may run lightweight Python or PowerShell scripts (< 1 s CPU) inspecting saved multi-thread JSON artifacts in `Plans/benchmark-results/` (e.g., `p5_final_ffo50-59_{1t,8t,15t,16t}.json`, `p5_i4_ffo50-59_{8t,16t}.json`, `match_p8_*_8t.json`) or static position corpora to quantify per-position node inflation, variance, or structural opportunities. **Delete any temporary scratch files before finishing.**
- **DO NOT run `git commit`:** Leave `Plans/making-stello-7-0-plan.md` uncommitted for review.

---

## 3. Phase 2 Gate (`Gate T7`), Architecture & Scaling Profile

- **Gate T7 invariants (non-negotiable for Phase 2):**
  - **1-thread invariance:** At `threads = 1`, the engine must retain Phase 1's exact node counts, evaluations, moves, scores, and 105 baseline signatures.
  - **Exactness & safety under concurrency:** Exact solves at `8t`/`15t`/`16t`/WASM `MT4` must always return the exact game-theoretic margin and **an optimal legal move** (including ties and `only_moves` restrictions). All concurrency regressions in `Stello.Cpp/tests/threads_tests.cpp` must hold: nested Helpful Master `Cancel`/`MoveNow` latency, wide-wave re-search stops, `PendingException` propagation without `std::terminate`, atomic `live_best` move+score pairs, `probcut_level` inheritance across splits, pool-size transitions, ASan/UBSan cleanliness, and WASM `MT4`.
  - **Wall time / equal-clock strength decides:** Lower node inflation or higher aggregate NPS alone is NOT a win; a candidate must reduce whole-pass wall time or improve equal-clock (`500 ms` & `2 s` `8t`) playing strength without regressing other suites.
- **Current parallel architecture in `Stello.Cpp/src/search/` & `wasm/`:**
  - `pool.hpp` (`ThreadPool`, `SplitEntry`, `publish_split` at line `391`, `wait_split` Helpful Master work-stealing at line `432`, `JoinGuard` `unclaimed > joining` filter).
  - `ybwc.hpp`, `ybwc.cpp`, `ybwc_impl.hpp` (`MidgameChild` with lazy `advance_eval_state`, `EndgameChild`, zero-wave NWS `SplitNode` at line `249`, wide-window `WaveSplitNode` at line `566` that runs NWS probes, cuts on `score > window_alpha`, re-searches fail-highs sequentially on the master, and launches tightened-`alpha` waves).
  - `engine_impl.hpp` (`lazy_smp_midgame` at line `517`: `(workers + 2) / 4` Lazy SMP helpers rotating `moves[1..]` with `+1/+2` skip-depth stride while the remaining workers serve YBWC splits at `YBWC_MID_MIN_DEPTH = 5`, `YBWC_END_MIN_EMPTIES = 14`, `SPLIT_MAX_SLAVES = 4`, `SPLIT_MIN_MOVES_TODO = 2`; `split_midgame` at line `1725`; `solve_root` at line `1878`).
  - `endgame/search_impl.hpp` (`make_end_children` at line `168`, `end_window` split at line `360`, `end_deep` split at line `572`, `split_endgame` at line `680`) and `wasm/threads.cpp`.
- **Where scaling gaps remain on Ryzen 7 7800X3D (8 physical cores / 16 logical threads) & WASM MT4:**
  1. **Midgame `8t → 16t` SMT plateau & recursive-MPC inflation:** On `mid-d16`, `8t` achieved `3.55×` (`+40.2%` nodes) while `16t` stalled at `3.56×` (`1.221 → 1.216 s`, `+67.8%` nodes). Under recursive ProbCut (`deep24 d22`), `1t` dropped to `3.384 s` (`77.94M` N) and `8t` took `1.125 s` (`126.96M` N = `3.01×` speedup, **`+62.9%` node inflation**).
  2. **Hard endgame (`FFO #50–59`) parallel efficiency vs `Edax AVX`:** Post-Phase 5, Stello solves `#50–59` in `221.95 s` (`13.67B` N) at `1t`, `42.04 s` (`14.78B` N, `5.28×`, `+8.2%` inflation) at `8t`, and `26.17–27.66 s` (`15.48–16.54B` N, `8.0–8.5×`, `+13.2–21.1%` inflation) at `16t`. Compare `Edax AVX` on the exact same machine: `253.0 s` (`1t`) → `38.49 s` (`8t`, **`6.57×`**, only **`+3.8%`** inflation!) → `26.41–26.97 s` (`16t`, **`9.38–9.58×`**, only **`+7.7–8.2%`** inflation!).
  3. **Timed midgame-to-endgame transitions (`mpc-end` stages `1, 2, 4` & `Solve` preparation):** Check what the Lazy SMP workers vs YBWC pool workers are doing when `iterate()` finishes ordinary midgame and enters selective endgame `mpc-end` or exact WLD/Exact!

---

## 4. Curated "Do NOT Repeat" Ledger

### A. Already tested & rejected/locked in Stello 3.0–6.0 (Do NOT re-propose)
1. **Windows physical-core CPU affinity pinning (`SetThreadGroupAffinity` / `SetThreadIdealProcessorEx`)** (`6.0 Phase 3 Stage 3b`, `making-stello-6-0-findings.md#L445`): interleaved A/B/C showed `−2.4%` to `+1.6%` mixed results below keep thresholds; reverted.
2. **Global static sweeps of `SPLIT_MAX_SLAVES ∈ {2,3,4,6,8,64}`, `SPLIT_MIN_MOVES_TODO ∈ {1,2,3,4}`, `YBWC_END_MIN_EMPTIES ∈ {13,14,15,16}`, `YBWC_MID_MIN_DEPTH ∈ {5,6}`, and fixed Lazy SMP ratios (`0`, `1`, `(w+2)/4`, `w/2`)** (`6.0 Phase 3 Stage 3a/3c` `#L441–453`, `Phase 4 Item 5E` `#L815`, and `Phase 5 Item 6` `#L991–1004`): already swept thoroughly before and after recursive MPC and Phase 5 solver changes. Do not propose another blind constant grid sweep.
3. **Parallel `child_window` wide-window re-searches on stale `alpha`** (`6.0 Phase 3 Stage 2`, `#L432–436`): caused `#48` node explosion (`287M → 741M`); keep master-only sequential re-search so helpers split inside the PV re-search subtree.
4. **Desktop `Threads (Automatic) = Device - 1` (`15t`)** (`6.0 Phase 5 Item 6`, `#L1003`): already verified within `0.18 s` of `16t` on `#50–59` while keeping 1 UI thread responsive.

### B. Already proposed in `Plans/making-stello-7-0-plan.md` Phase 2 (Verify/refine, do NOT duplicate)
- **Item 1:** Avoid wasted endgame split preparation (`solve_root` cheap pool availability pre-check before building eligible children + under-lock on-demand move selection in NWS `make_end_children`).
- **Item 2:** Cheap active-split stop-bit check at shorter intervals (e.g., 128 nodes) to drain siblings sooner after a brother cut without extra clock/progress/ancestor polls.
- **Item 3:** Wake an eligible waiting ancestor before ordinary idle workers in `ThreadPool::publish_split` (`pool.hpp#L391`, matching `Edax` `ybwc.c#L112-L173`).
- **Item 4:** Lend one designated Lazy SMP helper to a ready main-tree split strictly at completed helper iteration boundaries (`engine_impl.hpp#L544`).
- *(Also check for and verify/expand any `[Cross-phase lead from Phase 1]` stub currently sitting in Phase 2!)*

---

## 5. Reference Sources & Targeted Starting Clues

Explore these local and external sources, treating the clues below as **starting leads to verify or falsify — NOT a closed list**:

### Reference code & literature
- **Local `edax-reversi-AVX-master/src/`:** `ybwc.c`, `ybwc.h`, `midgame.c` (`NWS_midgame` / `PVS_midgame` `node_split` loops), `endgame.c` (`NWS_endgame` split rules), `root.c`, `hash.c` (`HASH_N_WAY`, lockless/locked behaviour).
- **Local `Egaroucid-main/src/engine/`:** `ybwc.hpp` (`ybwc_split_nws`, `USE_YBWC_SPLITTED_TASK_TERMINATION` at lines `162–215`, `USE_YBWC_NEGASCOUT`), `thread_pool.hpp`, `thread_pool_with_idling_manager.hpp`, `ai.hpp`, `midsearch_nws.hpp`, `endsearch_nws.hpp`.
- **External web references (`docs/31-references.md` + web search):**
  - Stockfish parallel search & Lazy SMP architecture: <https://github.com/official-stockfish/Stockfish> (`src/thread.cpp`, `src/search.cpp`, `src/tt.cpp` — helper vote/best-thread selection after timeout, aspiration/depth diversification, NUMA/SMT scaling).
  - Jean-Christophe Weill (1996), *The ABDADA Distributed Minimax Search Algorithm*, and modern shared-TT "busy/in-flight bit" ABDADA hybrids (e.g., Chess Programming Wiki `ABDADA` / `Parallel Search`, `borassi/othello-sensei`).

### Starting comparison clues to audit in `Stello.Cpp`
1. **Deferred ABDADA / Unified-TT "in-flight" collision avoidance (`making-stello-6-0-findings.md#L454`):** Explicitly **deferred by trigger rule** in 6.0 Phase 3 (`3d`) because the Unified TT rewrite hadn't landed yet — **never tested and rejected**! Now `table.hpp` (`lines 42–58`) has a unified lockless 64 B 4-way TT, while recursive-MPC midgame `deep24 d22 8t` has **`+62.9%` node inflation** (largely from Lazy SMP helpers + YBWC siblings colliding on identical interior/ProbCut subtrees) and `16t` `#50–59` has outliers like `#57` (`+1.25B` extra nodes). Check whether a zero-space-expansion in-flight marker (or deferred-second-pass ABDADA check on `Cut`/NWS nodes above a depth floor, cleared via RAII even on `Abort`/exception!) is feasible in `table.hpp` without breaking lockless Hyatt-XOR integrity or inflating `1t` latency.
2. **Per-node split granularity & lock/wake traffic in `Edax` vs `Stello` (`edax-reversi-AVX-master/src/ybwc.c#L158-L240` vs `Stello.Cpp/src/search/pool.hpp` & `ybwc_impl.hpp`):** Why does `Edax AVX` achieve **`6.57×` at `8t` (`+3.8%` inflation) and `9.38×` at `16t` (`+8.2%` inflation)** on `#50–59`? Compare *when* Edax splits (splitting one sibling at a time as moves are iterated vs Stello packaging all remaining siblings into one `SplitNode` after move 0, how `SPLIT_MIN_MOVES_TODO` and `SPLIT_MAX_SLAVES` interact with remaining moves, how `parent` waiting/helping locks avoid global `queue_mutex` contention in `pool.hpp`, and whether `end_local` `1..13e` thread-local `LocalTable` coldness on newly joined helpers causes duplicate work at `14–15e` splits!).
3. **Timed endgame transition (`mpc-end` & WLD/Exact) thread utilization + Stockfish best-thread / helper coordination (`engine_impl.hpp#L160-L270`, `#L517-L618`):** Trace exactly what happens at `8t`/`15t` in `Kernel<Tier>::iterate()` when `lazy_smp_midgame()` stops at `empties - 8` (or soft timeout):
   - Lazy SMP helpers exit at the end of `lazy_smp_midgame`, switching the engine from hybrid Lazy+YBWC to pure YBWC for selective `mpc-end` stages `1, 2, 4` and WLD/Exact — and inside `lazy_smp_midgame`, when the main thread aborts mid-iteration on the hard clock (`20.1%` of `500 ms` moves in `5D-0`!), a Lazy helper running `+1` or `+2` depth may have **already completed** a deeper full root iteration whose result is discarded! (Compare Stockfish `ThreadPool::get_best_thread()`!)
4. **Wide-window `WaveSplitNode` (`ybwc_impl.hpp#L566`) & WebAssembly `MT4` (`wasm/threads.cpp`, `pool.hpp`):** Audit whether `WaveSplitNode` stalls helpers unnecessarily during master sequential fail-high confirmation or root aspiration retries, and check whether Emscripten pthread futex/condvar wakeups in `pool.hpp` have avoidable overhead at `4` Web Workers.

---

## 6. How to Edit `Plans/making-stello-7-0-plan.md`

1. **Audit & refine existing Phase 2 Items 1–4 (+ any `[Cross-phase lead from Phase 1]` stubs in Phase 2):**
   - Verify every call site, locking/lifetime claim, and metric against current `Stello.Cpp` code (`pool.hpp`, `ybwc_impl.hpp`, `engine_impl.hpp`, `endgame/search_impl.hpp`).
   - Preserve valid items (tightening race-freedom / exception-unwinding / stop-propagation invariants where helpful); demote an existing item to **`Screened out`** *only* if code inspection or saved benchmark data concretely falsifies it.
   - Fully evaluate any `[Cross-phase lead]` stub in Phase 2 and either promote it into a full numbered Phase 2 item or move it to `Screened out` with evidence.
2. **Append 2–4 high-confidence NEW items (`### 5.`, `### 6.`, ...):**
   - Prioritize expected wall-time / `8t`+`16t`+`MT4` playing-strength ROI over quantity. Every item must obey **Gate T7**.
   - Match `Plans/making-stello-7-0-plan.md`'s exact style and technical rigor:
     - Imperative `### N. <Action title>` heading.
     - Exact relative file+line links (`[label](../Stello.Cpp/src/...#L...)`, `[label](making-stello-6-0-findings.md#L...)`, `[label](../edax-reversi-AVX-master/src/...#L...)`).
     - Concrete mechanism, contrast with 5.0/6.0 findings and reference engines (`Edax AVX`, `Egaroucid`, `Stockfish`), and any offline JSON/corpus numbers (clearly marked as historical/diagnostic, not predicted speedups).
     - Cheap per-worker counter/falsification check before full build, strict concurrency invariants (stack `SplitNode` lifetime / `wait_mutex` drain, `Cancel`/`MoveNow` & `PendingException` unwinding, `1t` exact node parity, deterministic/optimal exact moves, `zmm = 0`), and target `8t`/`16t`/WASM `MT4` benchmarks.
3. **Add a concise `**Screened out:**` paragraph** right before `**Gate T7 (Threads):**` recording tempting threading ideas you investigated and rejected so future sessions don't repeat them.
4. **Cross-phase capture (forward stubs to Phases 3–4 only):**
   - Keep Phase 2 strictly focused on `>1t` concurrency and scheduling.
   - If you uncover a strong, non-duplicate lead belonging to **Phase 3 (search)** or **Phase 4 (the endgame)**, drop a short `### [Cross-phase lead from Phase 2] <Title>` stub (3–5 lines) right above that later phase's Gate block in `Plans/making-stello-7-0-plan.md`. *(If you notice a retroactive zero-node `1t` speed idea for Phase 1, do NOT edit Phase 1 — mention it in your chat summary instead.)*
5. **Final clean check:** Delete any temporary scratch scripts, verify `git diff -- Plans/making-stello-7-0-plan.md`, and summarize your refinements, new Phase 2 items, screened-out leads, and any cross-phase stubs in your response.
