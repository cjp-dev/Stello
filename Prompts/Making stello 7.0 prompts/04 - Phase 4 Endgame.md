# Stello 7.0 Prompt 04 — Phase 4: Endgame & `Edax AVX` Checkpoint #2

- **Recommended Agent:** **Carbon** (`High` effort)
- **Session Mode:** **Fresh conversation (start a new agent)**
- **Branch:** `feature/stello-7.0`
- **Phase Gate:** **Gate EG7** + **Edax AVX Progress Checkpoint #2** (`500 ms 8t` & `1t`)

---

## Role & Mission

You are executing **Phase 4: The Endgame** of `Plans/making-stello-7-0-plan.md` against the accepted Phase 3 engine (Tier 2 weights still fixed). Your mission is to reuse certified bounds below the selective search floor, align selective endgame MPC margins with Othello's attainable even scores, remove `last3_fast`'s stale 4-empty mask and `solve_root` fail-low scrambling, and bridge post-WLD exact solves cleanly — while strictly guaranteeing **100 % exact solver proof integrity** (**Gate EG7**) and finishing with **Edax AVX Checkpoint #2**.

---

## 1. Mandatory Onboarding Reads (Read First)

1. Read the **latest** `"Content and state of the Stello project as of *.md"` in the repository root.
2. Read `Plans/making-stello-7-0-findings.md` (Phase 0 baselines + Phase 1 Speed + Phase 2 Threads + Phase 3 Search wins/signatures).
3. Read `Plans/making-stello-7-0-plan.md` **`## Phase 4: the endgame`** (all **8 items**, **`Screened out`**, and **`Gate EG7`**).
4. Inspect `Stello.Cpp/src/endgame/search_impl.hpp`, `last_impl.hpp`, `local.hpp`, `bits.hpp`, `Stello.Cpp/src/search/engine_impl.hpp` (`iterate`, `solve_root`, `apply_solve_best`), `table.hpp`, `table.cpp`, and `Stello.Cpp/tests/search_tests.cpp`.

---

## 2. Phase 4 Checklist (`making-stello-7-0-plan.md` Items 1–8)

Isolate one item at a time behind a `SearchOptions` switch (`opt=`) with instrumentation removed before timing (`clang-release` staged into `Stello.Benchmark`, `hash-bits=19`, `book=off`):

1. **Item 1 — Keep certified bounds below the selective floor:**
   - *(a) Worker-local table (`7–9e`):* In unified `end_local`, remove `s.end_mpc_stage == 0` write gating **only after completed child searches** (`<= 9e`, never on `Abort`), measuring actual hit rates & evictions.
   - *(b) Shared table (`< 14e`):* Require `SEL_EXACT` (`7`) provenance on entry cutoffs/narrowings (`end_window`, `end_deep`) & child ETC bound reads below `SEL_END_MPC_MIN_EMPTIES` (`14`, leaving `hash_move` hints unrestricted), and publish completed `< 14e` exits with `SEL_EXACT`. Explicitly test against preloaded selective entries (`< 14e`); never relabel selective ancestors or interrupted children.
2. **Item 2 — Centre selective endgame ProbCut on attainable even margins:** In `try_end_probcut`, center high cuts on `(b_even - 1) * PATTERN_UNITS_PER_DISC` (`b_even = beta + (beta & 1) ∈ [-62, 64]`) and low cuts on `(a_even + 1) * PATTERN_UNITS_PER_DISC` (`a_even = alpha - (alpha & 1) ∈ [-64, 62]`), keeping actual caller windows, mixed inner ProbCut (`1 < 2`), and selective TT tags intact. Measure live verifier false-cut rates & prep+proof time.
3. **Item 3 — Conditional Stage 3 in `Solve` (`23–25e`) on disagreement:** Log Stage 1/2 `best.mv`, score estimate, aspiration retries, and total proof time on independent `23–25e` positions (**not** FFO `#45`/`#48` alone); compare conditional Stage 3 on `stage1.mv != stage2.mv` and `|stage2.score - stage1.score| >= 4`, preserving `ResetEndMpcStage`.
4. **Item 4 — Two-entry certified root witness reuse (`ENDGAME_TT_TAG`, `SEL_EXACT`):** Before `Solve` warm-up and timed midgame/`mpc-end` loops (`!only_moves && mode != FixedDepth`), check if unrestricted root has `upper = U` AND legal TT hint `m` child has `upper == -U` (`depth >= empties - 1`, `SEL_EXACT`), immediately proving `(m, U, Exact)`. Measure warm successive-turn certificates alongside Phase 3 TT aging; test collision/conflict & pass-child fallback. *(Requires Phase 1 Item 7 & Phase 2 careful TT coexistence.)*
5. **Item 5 — `LocalTable` forced single-move pre-probe & same-board exact merge:** On `count == 1`, pre-probe `local.get(slot)` before recursing; in `LocalTable::set`, merge opposite bounds when `max(old.lower, new_lo) == min(old.upper, new_hi)` using Phase 1 Item 4's reserved `k = 3` (`exact`) tag (only on nonselective `end_mpc_stage == 0` / Item 1a `<= 9e` writes).
6. **Item 6 — True `empties3` mask in `last3_fast`:** Drop stale `empties4` argument from `last3_fast` (keep `Searcher::last3` 7-arg wrapper for unit tests) and pass `(1ULL << p0) | (1ULL << p1) | (1ULL << p2)`, cutting `last3` stack pressure & stale 1-hole misdetection. Verify `leaf_solver_close_score_cross_tier_parity`, WASM, and whole-solve FFO.
7. **Item 7 — Strict order (`7a` before `7b`):**
   - **7a:** Stop promoting fail-low upper bounds (`raised = score > alpha_start`) into `improvements` in `solve_root`, guard `apply_solve_best` Pass-2 overwrite on `proven_lower`, and fix `(std::min)(65, root_hi + 1)` so `+64` / boundary scores stay strictly inside `(alpha, beta)`. Test with manual-clock fail-low interruption regression!
   - **7b:** Compute `root_stab_lo / root_stab_hi` unconditionally across timed modes and seed Pass-2 `Exact` with `stage4_score` (or Stage `4..6`) `±2` aspiration (`dom_lo` / `dom_hi`), retaining `ScoreKind::WinLossDraw` on `Abort::Stop` until closed.
8. **Item 8 — Bypass `end_deep` ordering/scan when `undone == 0` or `popcount(undone) == 1`:** Measure frequency after ETC & `hash_move`-first fail-lows; if non-trivial, short-circuit cleanly preserving `LEGAL_UNDEFINED` & `count_node()`.

---

## 3. Bounded Discovery, Guardrails & `Gate EG7`

- **Bounded evidence-gated discovery:** New in-phase endgame ideas backed by solver telemetry/replays (not in `Phase 4 Screened out` `1–4` or 6.0 `making-stello-6-0-findings.md#L906-L995`) are allowed behind `SearchOptions`; log Phase 5 eval ideas to `Deferred / Future Ideas`.
- **Gate EG7 invariants:** Every exact suite (`FFO #40–59`, `endgame-random-14-24`, `endgame-random-pass`, low-empty differential checks against exhaustive minimax) must return **exact margins and an optimal legal move**. Exercise early double passes, draws, `±64`, restricted roots, cold/warm tables, and Cancel/MoveNow during prep and retries. Never allow partial or selective bounds to leak into `Exact`/`WinLossDraw`.
- **Long runs & visible chat reporting (Working Rule #1):** You may autonomously start any test, benchmark, or match estimated up to **24 hours** (`FFO #50–59` `1t`/`8t`/`15t`/`16t`, `endgame-random-14-24`, timed matches `500 ms` `1,174` g / `2 s` `600` g / `15/30 s`, and **Edax AVX Checkpoint #2**; ask the user first only if `> 24 h`). In the **final visible chat message** of every waiting turn (never collapsed mid-turn text), always report **(a) the finished run's exact result** (score %, W/D/L, Elo + 95 % CI, LOS, discs/g, NPS, actual duration — or FFO time/nodes/delta) whenever one just completed, AND **(b) the newly started run's purpose, start time, estimated duration, and estimated end time**.

### Edax AVX Progress Checkpoint #2 (End of Phase 4)
After Phases 1–4 engine optimizations are cleanly combined and verified (`Gate EG7`), run (reporting finished results and next-run purpose / start / duration / ETA in each final visible waiting message):
1. `Stello 7.0 Phase 4` vs `edax-avx` (`Edax AVX 4.5.7`) at **`500 ms 8t`** (`1,174` g, `--workers 1`, `~3h 20m`).
2. `Stello 7.0 Phase 4` vs `edax-avx` at **`500 ms 1t`** (`1,174` g, `--workers 8`, `~28m`), plus `stello-v6` (`500 ms 8t` / `1t`) to measure the cumulative **engine-only** (Speed + Threads + Search + Endgame, zero eval change yet!) Elo gain over Stello `6.0`.

---

## 4. End-of-Phase Handoff

1. Remove all temporary `SearchOptions` switches cleanly; update parity fixtures ONLY if an accepted item intentionally alters deterministic node counts under `Gate EG7`.
2. Verify all `5` C++ presets (`3/3` CTest), `zmm = 0`, `.NET -c Release -warnaserror`, all `3` `.NET` test projects, and WASM ST/MT `20/20`.
3. Update `Plans/making-stello-7-0-findings.md` with Phase 4 FFO, `endgame-random`, timed-play, and **Edax AVX Checkpoint #2** engine-only vs `v6.0` numbers.
4. Update and `git mv` the newest `"Content and state of the Stello project as of *.md"` to `"Content and state of the Stello project as of YYYY.MM.DD.md"`.
5. Commit on `feature/stello-7.0` (`--author="cjp-dev <cjp230364@gmail.com>"` + `Co-Authored-By: Antigravity <noreply@google.com>`), run `git fsck --no-dangling`, and ask before pushing.
