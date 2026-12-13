# Stello 7.0 Prompt 01 — Phase 1: Speed (Zero-Node-Change Optimizations)

- **Recommended Agent:** **Orchestrator** *(Primary: **Carbon** `High` · Subagents: **Neon** `Medium`)*
- **Session Mode:** **Fresh conversation (start a new agent)**
- **Branch:** `feature/stello-7.0`
- **Phase Gate:** **Gate S7** (100 % exact `1t` parity + repeatable whole-pass wall-time wins across `Portable`, `V3`, `V4`, WASM)

---

## Role & Mission

You are executing **Phase 1: Speed** of `Plans/making-stello-7-0-plan.md` (**"same work, less wall time"**). Implement, isolate behind `SearchOptions` switches, parity-check, and time-benchmark the **8 Phase 1 candidates** against the `v6.0` control (`clang-release`, `zmm = 0`), keeping only repeatable wall-time wins that preserve **100 % exact 1-thread node counts, moves, scores, depths, and evaluations** under **Gate S7**. You are also empowered to investigate evidence-backed in-phase speed ideas discovered along the way under the Bounded Discovery rules below.

---

## 1. Mandatory Onboarding Reads (Read First)

1. Read the **latest** `"Content and state of the Stello project as of *.md"` in the repository root (hardware, toolchain, architecture, working rules).
2. Read `Plans/making-stello-7-0-findings.md` (Phase 0 `stello_engine_v6.dll` `SHA-256`, `v6.0-ref/` baselines, `microbench` cycles, WASM ST/MT baselines).
3. Read `Plans/making-stello-7-0-plan.md`:
   - `## Context`, `## Working rules`, **`## Phase 1: Speed`** (all **8 items**, **`Screened out`**, and **`Gate S7`**), plus scan Phases 2–6 so Phase 2/3/4 items are never duplicated here.
4. Inspect prior speed lessons briefly as needed: `Plans/making-stello-6-0-findings.md` (Phase 2 Speed + Addendum lines `245–403`, Phase 4 `1D/1E` hot-loop sensitivity `574–583`, Phase 5 endgame `4B/5D` `881–990`) and `Stello.Cpp/src/` hot paths (`bits_avx512.hpp`, `patterns.cpp`, `weights.cpp`, `table.hpp`, `last_impl.hpp`, `local.hpp`, `engine_impl.hpp`, `endgame/search_impl.hpp`).

---

## 2. Phase 1 Checklist (`making-stello-7-0-plan.md` Items 1–8)

Test **one candidate at a time** behind a temporary `SearchOptions` flag (`opt=`), alternating **A/B and B/A** on an idle machine with `clang-release` staged into `Stello.Benchmark`:

1. **Item 1 — Endgame ProbCut `known_legal` forwarding:** Pass the live `legal` mask into `eval_state_score` and both `search_inc` verifiers inside `try_end_probcut` (`end_window` & `end_deep`, defaulting `known_legal = LEGAL_UNDEFINED` for tests). Count duplicate `legal_moves` calls saved; time FFO and handover with selective prep on & off.
2. **Item 2 — Centre-distance pattern-weight permutation:** Permute runtime `PatternShape` weights (`(2*row - 7)^2 + (2*col - 7)^2`, preserving `direct_`/`PatternSet::indices` and inverting in `EvalWeights::stage_weights_copy`) to shrink distinct 64B cache lines across siblings without changing on-disk models. Time `mid-bench d12/d16`, `deep24 d20`, and WASM (drop if cache/model-load cost outweighs).
3. **Item 3 — Lazy `parent_eval` for 1-ply `end_deep` siblings:** Build one `parent_eval` lazily after `ordering_value`'s entry `count_node()` when `mv.replies != 0` and advance into a stack `child_eval`. Count scored non-pass siblings per init first; time FFO `#40–49` & `#50–59` (`V4`, `Portable`, WASM).
4. **Item 4 — Compact 16-byte `LocalTable` (`168 → 112 KiB`, zero cache-line straddling):** Store `opponent` + low 54 bits of `own` (bucket reconstructs high 10 bits since odd `A` is invertible mod `1024`) + 2-bit bound mask (`k = 3` reserved exact for Phase 4 Item 5) + signed 8-bit score. Differential-test overwrites/collisions/`±64`/clears first, require identical nodes/cutoffs, and time FFO (`1t/8t/16t`) & WASM `ffo-40-44`.
5. **Item 5 — Reuse node `HashKey` across probe, store, and `end_deep` ETC:** Expose inline `make_key` (hardware `popcntq` on `V3`/`V4`), `prefetch_key`, `get_by_key`, and `STELLO_NOINLINE store_bounds_by_key`, caching `child_keys[i]` across `end_deep` ETC prefetch->probe (keep single-pass midgame ETC and `HashKey::verify`'s `popcount(own|opponent)`). Time `deep24 d20/d22`, `mid-bench d14/d16`, FFO, WASM.
6. **Item 6 — XMM `[own, opponent]` `last4..2` + GP `vpbroadcastq` `flips_avx512cd`:** Keep `op = [own, opponent]` in `__m128i` across `last4_fast → last3_fast → last2_fast` via `STELLO_VECTORCALL` (`V3`/`V4`), broadcast `(pp, oo)` straight from GP in `flips_avx512cd`, and use single-instruction `_mm256_permute4x64_epi64` in V128 flip helpers. Preserve `lone_empties`, `FLIP_NEIGHBOURS`, `LastStats`, and **`zmm = 0`**; time `microbench` + FFO.
7. **Item 7 — Unified `end_local` (`7–13e`) & direct boundary dispatch:** Merge `end_local` + `end_simple`, dispatch `empties - 1 == local_cutoff` directly at `end_deep` (`7 → 6` directly to `end_fast(..., mv.replies)`), guard `done != 0` / `s.end_mpc_stage == 0`, and benchmark FFO + handover + WASM.
8. **Item 8 — Reciprocal `units_per_disc` + hoisted `mob_2d_ptrs_`:** Replace leaf `idiv` / WASM `i32.div_s` with load-time 42-bit fixed-point reciprocal (verify bit-identical truncation `d = 1..1024` & zero `idiv` in `llvm-objdump -d`) and hoist padded 64-stride `mob_2d_ptrs_[child_discs]` across sibling loops (verify Format v2 no-mobility `nullptr` + custom `units_per_disc`).

Finally, combine accepted items cleanly and benchmark **accepted combined Phase 1 vs `v6.0-ref/`** across native `mid-bench`, `deep24`, `handover`, `FFO #40–49`, `FFO #50–59`, and WASM ST/MT. *(Only after equal-flag wins land, check if `cmake/build_pgo.cmd` workload refresh provides an optional PGO packaging win.)*

---

## 3. Bounded, Evidence-Gated Discovery & Guardrails

- **In-phase new ideas allowed if:** (1) grounded in profiler/`llvm-objdump -d`/live-counter data from `v6.0` (e.g., `eval1_nws`/`look==2` `97.11 %` midgame share or `1..13e` `87.4 %` endgame share), (2) not in `Phase 1 Screened out` (`making-stello-7-0-plan.md` Items 1–4 + 6.0 Phase 2 ledger), (3) isolated behind `SearchOptions`, and (4) reported in chat with purpose, estimated duration, and estimated end time before starting any benchmark/test up to `24 h` (ask user first only if `> 24 h`). Log out-of-phase ideas to `Deferred / Future Ideas` in `Plans/making-stello-7-0-findings.md` rather than implementing them here.
- **Gate S7 non-negotiable invariant:**
  - **Zero node-count/move/score/eval changes** on `1t` across `stello-v3-signatures.txt` (105 signatures — NEVER regenerate them in Phase 1!), `mid-bench`, `solve-bench`, `Portable`, `V3`, `V4`, and WASM `ST`/`MT-1t`. Check full root coverage AND evaluation counts separately.
- **Working Rule #1 (Long Runs):** You may start any test, benchmark, or match estimated up to **24 hours** autonomously (including `ffo-50-59 1t` and multi-suite A/B sweeps), provided you state in chat **the purpose of the test/match, the estimated duration, and the estimated end time** before starting (ask the user first only if `> 24 h`). Remove instrumentation cleanly before final timing!

---

## 4. End-of-Phase Handoff

1. Remove all temporary `SearchOptions` (`opt=`) switches for accepted/rejected experiments.
2. Verify all `5` C++ presets (`3/3` CTest, `76+` unit tests), `llvm-objdump -d` (`zmm = 0`, zero `idiv` if Item 8 kept), `.NET -c Release -warnaserror`, all `3` `.NET` test projects, and WASM ST/MT Node tests (`20/20`) pass with `0` warnings.
3. Update `Plans/making-stello-7-0-findings.md` with per-item parity, isolated A/B vs B/A timings, combined Phase 1 vs `v6.0-ref/` native + WASM tables, rejected trials, and any deferred ideas.
4. Update and `git mv` the newest `"Content and state of the Stello project as of *.md"` to `"Content and state of the Stello project as of YYYY.MM.DD.md"`.
5. Review `git status`, commit on `feature/stello-7.0` (`--author="cjp-dev <cjp230364@gmail.com>"` + `Co-Authored-By: Antigravity <noreply@google.com>`), run `git fsck --no-dangling`, and ask the user before pushing.
