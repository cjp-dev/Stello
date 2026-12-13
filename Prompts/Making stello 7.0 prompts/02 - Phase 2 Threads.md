# Stello 7.0 Prompt 02 — Phase 2: Threads (Parallel Scaling & `Edax AVX` Checkpoint #1)

- **Recommended Agent:** **Carbon** (`High` effort)
- **Session Mode:** **Fresh conversation (start a new agent)**
- **Branch:** `feature/stello-7.0`
- **Phase Gate:** **Gate T7** + **Edax AVX Progress Checkpoint #1** (`500 ms 8t` & `1t`)

---

## Role & Mission

You are executing **Phase 2: Threads** of `Plans/making-stello-7-0-plan.md` against the accepted Phase 1 engine. Stello 6.0 already leads `Edax AVX 4.5.7` at `500 ms 1t` (`51.4 %`, `+9` Elo) but slips to `49.3 %` (`-5` Elo) at `500 ms 8t` and suffers heavy SMT/ProbCut node inflation (`deep24 d22 8t +62.9 %`, `mid-d16 16t +67.8 %`, `#57 16t +99.8 %`). Your mission is to eliminate wasted parallel work, lock/futex thrashing, and duplicate in-flight searches so Stello gains real `8t`/`15t`/`16t`/WASM-MT4 wall-time speed and multi-thread playing Elo — verified by an **Edax AVX Checkpoint (`500 ms 8t` & `1t`)** at the end of the phase.

---

## 1. Mandatory Onboarding Reads (Read First)

1. Read the **latest** `"Content and state of the Stello project as of *.md"` in the repository root.
2. Read `Plans/making-stello-7-0-findings.md` (Phase 0 `v6.0-ref/` baselines + all accepted Phase 1 speed wins and current control binary baseline).
3. Read `Plans/making-stello-7-0-plan.md` **`## Phase 2: threads`** (all **8 items**, **`Screened out`**, and **`Gate T7`**) + scan Phases 3–4 to avoid boundary overlap.
4. Read `Stello.Cpp/src/search/pool.hpp`, `ybwc.hpp`, `ybwc_impl.hpp`, `engine.cpp` (`check_abort`), `engine_impl.hpp` (`lazy_smp_midgame`), `endgame/search_impl.hpp` (`split_endgame`), and `Stello.Cpp/tests/threads_tests.cpp`.

---

## 2. Phase 2 Checklist (`making-stello-7-0-plan.md` Items 1–8)

Instrument first with lightweight per-worker counters (remove all instrumentation before timing!), isolate each candidate behind a `SearchOptions` switch, and alternate A/B vs B/A on an idle CPU using staged `clang-release\stello_engine.dll`:

1. **Item 1 — Lazy endgame split preparation:** Guard `solve_root` child preparation (`#L1905`) with `s.may_split(tail.size())`; for null-window `split_endgame` (`end_deep`), pass `moves`, `from`, `done` by reference into stack `SplitNode`, initialize `unclaimed = popcount(undone)`, and run `swap_next_best` on claim instead of allocating 2 KiB `EndgameChild[64]` and sorting all siblings up front. Preserve exact swap/tie order & `wait_mutex` lifetime.
2. **Item 2 — 128-node split-stop polling (`SplitPoint::stopped()`):** Sample post-cut helper tail first; if material, shorten slow-path cadence from `1,024` to `128` nodes ONLY while `split_point != nullptr` without adding an inline branch to `count_node()`/`flush_last_stats`. Poll `split_point->stopped()` only on intermediate checks (no extra `clock()`, heartbeats, or `StopSignal` calls).
3. **Item 3 — Ancestor-first split wakes in `publish_split`:** Measure `has_waiting_ancestor() && idle > 0` first; if frequent, notify nearest waiting ancestor (`master_waiting`) before `work.notify_one()`, with fallback notify if woken ancestor exited before claiming.
4. **Item 4 — Idle Lazy helper loan at completed iteration boundaries:** Measure overlap between completed helper iterations and starved `open_splits`; if non-trivial, allow helper `i == 0` to steal one split cleanly via `pick_best_split_locked(nullptr)` reusing its owned `ThreadState&` (never re-lock `states[index]->mutex` — avoid self-deadlock!) and accounting helper nodes once without breaking `Solve`'s zero-Lazy rule.
5. **Item 5 — Lockless L2-resident ABDADA `InFlightTable`:** Test a `4,096`/`8,192`-slot `std::atomic<uint64_t>` side-table (`32–64 KiB`, `nullptr` at `1t`) preserving the unified 64B Hyatt-XOR TT untouched. Count live `8t`/`16t` collisions first; respect *Eldest Son Right* (`move 0`, `hash_move`, root, PV never deferred); use a `noexcept` RAII guard (safe under `Abort`, `-fwasm-exceptions`, and `PendingException`); defer contended interior NWS brothers (`look >= 5..6` / `empties >= 15..16`) into a single non-blocking pass.
6. **Item 6 — Throttle tail pile-ons & penalize congested splits:** Instrument `active_at_join, unclaimed_at_join`; test *(a)* tail reserve (`unclaimed > joining + 1` once `active >= 1`) and *(b)* congestion-penalized priority (`priority - k * active`) for `ancestor == nullptr` workers only (never block Helpful Master steals).
7. **Item 7 — Adopt deeper completed Lazy SMP root iterations:** Instrument helper `completed_depth > main_completed_depth` + best-move disagreements first. Only adopt **fully completed** `AbortStatus::ok()` iterations when timed midgame stops (never interrupted `CommitMidBest`, never in `FixedDepth`/`Solve`/`Cancel`, never overwriting `mpc-end`/WLD/Exact); compare conservative strictly-deeper rule vs Stockfish-style vote on `mid-quality 8t` & `500 ms`/`2 s 8t` matches.
8. **Item 8 — Cut mutex/futex churn & elide `INT64_MAX` worker `clock()` polls:** Guard `elapsed_ms() >= hard_limit_ms` on `hard_limit_ms < INT64_MAX` (eliminating `~138,000` WASM→JS crossings on `MT4 ffo-40-44`!) and test `heartbeat_owner` atomic deadline flag; add atomic `open_splits_count` fast filter, collapse double `queue_mutex` in `wait_split`, confine `states[index]->mutex` to idle boundaries, and A/B a short active-search `_mm_pause()` window (`32–64` iters when `threads <= hardware_concurrency`, `0 %` idle CPU).

---

## 3. Bounded Discovery, Guardrails & `Gate T7`

- **Bounded evidence-gated discovery:** You may prototype new in-phase concurrency improvements backed by profiling/contention telemetry (not in `Phase 2 Screened out`), gated behind `SearchOptions`; announce purpose, estimated duration, and estimated end time in chat before starting any benchmark/match up to `24 h` (`> 24 h` requires user approval). Log search/endgame discoveries to `Deferred / Future Ideas` instead of crossing phases.
- **Gate T7 invariants:**
  - `1t` must preserve **Phase 1 exact signatures and node counts** (exception: only if an accepted rule affects `1t`, which none of Items 1–8 should; `1t` parity is strictly required!).
  - Exact solves (`8t`/`15t`/`16t`/WASM MT4) must return the exact score and an optimal move across restricted roots, nested cuts, Cancel/MoveNow during wide re-search, throwing callbacks, and pool resizing (`threads_tests.cpp` + ASan/UBSan `clang-sanitized`).
  - Keep **only** changes giving repeatable whole-pass wall-time or equal-clock strength wins (not mere NPS or lower node inflation alone!).
- **Long runs & matches (Working Rule #1):** You may autonomously start any test, benchmark, or match estimated up to **24 hours** (`FFO #50–59` sweeps, `8t` `500 ms` `1,174` g / `2,000 ms` `600` g matches, and **Edax AVX Checkpoint #1**), provided you state in chat **the purpose of the test/match, the estimated duration, and the estimated end time** before starting (ask the user first only if `> 24 h`).

### Edax AVX Progress Checkpoint #1 (End of Phase 2)
Once the clean combined Phase 2 engine is assembled, state the purpose, estimated duration, and estimated end time in chat and run:
1. `Stello 7.0 Phase 2` vs `edax-avx` (`Edax AVX 4.5.7`) at **`500 ms 8t`** (`starts-v6.txt`, `1,174` g, `--workers 1`, `~3h 20m`, `v6.0` baseline was `49.3 %` / `-5` Elo).
2. `Stello 7.0 Phase 2` vs `edax-avx` at **`500 ms 1t`** (`1,174` g, `--workers 8`, `~28m`, `v6.0` baseline was `51.4 %` / `+9` Elo) — and optionally vs `stello-v6` (`500 ms 8t`).

---

## 4. End-of-Phase Handoff

1. Remove all temporary `SearchOptions` (`opt=`) switches cleanly.
2. Verify all `5` C++ presets (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized` — `0` TSan/ASan/UBSan issues), `zmm = 0`, `.NET -c Release -warnaserror`, all `3` `.NET` test projects, and WASM ST/MT Node tests (`20/20`).
3. Update `Plans/making-stello-7-0-findings.md` with Phase 2 measurements, `8t`/`15t`/`16t` scaling vs `v6.0-ref/`, WASM `MT4` gains, and Edax AVX Checkpoint #1 results.
4. Update and `git mv` the newest `"Content and state of the Stello project as of *.md"` to `"Content and state of the Stello project as of YYYY.MM.DD.md"`.
5. Commit on `feature/stello-7.0` (`--author="cjp-dev <cjp230364@gmail.com>"` + `Co-Authored-By: Antigravity <noreply@google.com>`), run `git fsck --no-dangling`, and ask before pushing.
