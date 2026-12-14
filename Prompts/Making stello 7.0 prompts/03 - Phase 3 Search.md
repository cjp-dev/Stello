# Stello 7.0 Prompt 03 — Phase 3: Search

- **Recommended Agent:** **Orchestrator** *(Primary: **Carbon** `High` · Subagents: **Neon** `Medium`)*
- **Session Mode:** **Fresh conversation (start a new agent)**
- **Branch:** `feature/stello-7.0`
- **Phase Gate:** **Gate M7** (held-out search work / equal-clock quality / `1,174`-game `500 ms` & `600`-game `2 s` matches)

---

## Role & Mission

You are executing **Phase 3: Search** of `Plans/making-stello-7-0-plan.md` on the accepted Phase 2 engine (keeping the **unchanged Tier 2 evaluator** as control so search gains are measured cleanly). Unlike Phase 1, node reductions must survive equal-clock move-quality and head-to-head strength gates (**Gate M7**). Measure one item at a time behind a temporary `SearchOptions` switch, keep only verified Elo/work winners, and discard or revert anything flat or speculative.

---

## 1. Mandatory Onboarding Reads (Read First)

1. Read the **latest** `"Content and state of the Stello project as of *.md"` in the repository root.
2. Read `Plans/making-stello-7-0-findings.md` (Phase 0 baselines + accepted Phase 1 Speed & Phase 2 Thread improvements + Edax AVX Checkpoint #1).
3. Read `Plans/making-stello-7-0-plan.md` **`## Phase 3: search`** (all **8 items**, **`Screened out`**, and **`Gate M7`**). *(Note specifically what `Screened out` already eliminated: root symmetry pruning on `starts-v6.txt`, intra-search `pv_table`, `TimePerMove soft100`, `SORT_ALPHA_DELTA` low-eval skip, linear `(35,17,269)` retune, and isolated `+2`-ply ID.)*
4. Inspect `Stello.Cpp/src/search/engine.cpp`, `engine_impl.hpp`, `time.hpp`, `ordering.cpp`, `table.hpp`, `table.cpp`, and `ybwc_impl.hpp`.

---

## 2. Phase 3 Checklist (`making-stello-7-0-plan.md` Items 1–8)

1. **Item 1 — Calibrate directional/near-window ProbCut on live search cuts:** Sample real high & low ProbCut attempts (accepted + rejected static screens, outer `probcut_level == 0` vs nested `1`, depths >12 included) on opening-family-disjoint `Split.Mpc` calibration/holdout (**NEVER** `Split.Test`). Keep static screen, probe depths, `PROBCUT_SCORE_LIMIT`, `probcut_percent` scaling, and endgame MPC fixed; test two distance bands / directional pooling and promote only for better held-out work at matched false-cut risk (confirmed on clock).
2. **Item 2 — Owned-corner C/X priority in `eval1_nws`:** After hash move and corners, extract `own_cx` from `own & 0x8100'0000'0000'0081ULL` branchlessly and scan before remaining groups (preserve square order; keep forced-move/pass untouched). Test real alpha/TT windows; verify scout bound/legal witness rather than tied move identity; drop if branchless/mask cost outweighs.
3. **Item 3 — Smarter `TimePerGame` Exact admission & certified WLD witnesses:**
   - First hoist the existing closed-exact witness check (`wb.has_witness && wb.lo >= root_hi`) above post-WLD early returns so already-closed margins report `Exact`, and count completed nonselective `WinLossDraw` winners whose `lo >= max_other_hi` (return `WinLossDraw` early without Pass 2 — zero extra probes).
   - Separately, replay post-WLD `TimePerGame` states (keep timeouts as censored data) to test predicting Exact affordability vs the fixed `8×` threshold (`empties >= 28`), gated via paired `15 s` / `30 s` `TimePerGame` matches (clock-adjusted & overruns tracked).
4. **Item 4 *(lower priority)* — Work-weighted interior NWS move ordering:** Instrument wall-time share in eligible non-hash interior NWS siblings first; only if meaningful, test probability/cost bucket ranking on held-out work to cutoff or all-fail-low exhaustion (keep PV, root, hash-first unchanged).
5. **Item 5 — Selective endgame Stages `5` (`99 %`) & `6` (`99.9 %`) when WLD is unaffordable:** Log 24–36e timed searches first to measure aborted WLD waste & Stage 5/6 disagreement rates. Whenever WLD *is* predicted affordable after Stage 4, jump straight to `WLD → Exact` (zero `First solve` delay); when WLD is predicted unaffordable, bridge through Stage 5 (and 6 in `TimePerMove` / pre-soft `TimePerGame`) while preserving `ScoreKind::Heuristic`, `selectivity = 5..6`, and `ResetEndMpcStage`.
6. **Item 6 — Preserve completed root scout fail-high witnesses on wide PVS timeout:** Measure root wide-re-search `Abort::Stop` frequency first. In post-WLD `Exact` (`end_mpc_stage == 0`), immediately advance `best.mv = mv` on completed `value > alpha` scout (retaining `WinLossDraw` until Pass 2 closes); in heuristic `search_root` / `mpc-end`, stage `(mv, scout_bound)` and commit `Heuristic` **only if confirming wide re-search unwinds with `Abort::Stop`** (never on `Cancel`, never overriding completed selective contradicting fail-low). Add manual-clock `1t`/`8t` abort tests.
7. **Item 7 — Sort all root moves at shallow plies (`d1..d3`) instead of frozen static order:** Count deep cascading root fail-high re-searches per move-0 drop first. Separately A/B *(a)* full `look == 0` score sort (`depth != 1` to keep `d1` parity) and *(b)* non-PVS `look <= 2` (`d1..d3`) sorting descending before `look == 3` PVS begins.
8. **Item 8 — Gradual multi-turn TT age decay (`K ∈ {6, 8}` plies/turn) replacing 64-ply binary cliff:** Replay 32 consecutive-turn warm-TT games (`52 → 16e`, `1t` & `8t`) first to measure evicted `age = 1` deep/`SEL_EXACT` entries; zero entry-layout/read-side changes so `mid-bench`/`solve-bench` cold TT stay identical, testing on `persistent_engine_ages_full_table_across_game_positions` + paired matches.

---

## 3. Bounded Discovery, Guardrails & `Gate M7`

- **Bounded evidence-gated discovery:** New in-phase search ideas are allowed if backed by search telemetry, outside `Screened out` (`making-stello-7-0-plan.md`), and isolated behind `SearchOptions`; state purpose, estimated duration, and estimated end time in chat before starting any test/match up to `24 h` (`> 24 h` requires user approval). Log Phase 4 endgame or Phase 5 eval insights to `Deferred / Future Ideas` instead of expanding scope.
- **Gate M7 discipline:**
  - Isolate **one switch at a time**: screen first with MPC-off controls / `deep24 d16–d22` + `36`-root holdout + `mid-quality` (`200 / 1,000 ms`, `book=off`), **then** check CPU idle state, stage `clang-release\stello_engine.dll`, and run (autonomous up to `24 h`; ask user first only if `> 24 h`). In the **final visible chat message** of every waiting turn (never collapsed mid-turn text), always report **(a) the finished run's exact result** (score %, W/D/L, Elo + 95 % CI, LOS, discs/g, NPS, actual duration) whenever one just completed, AND **(b) the newly started run's purpose, start time, estimated duration, and estimated end time**:
    - **`500 ms` `1,174` g** (`starts-v6.txt`, lower 95 % CI > `50 %` required for strength claim), confirmed at **`2,000 ms` `600` g** (plus **`15 s` / `30 s per game`** for Items 3/6/`TpgMoveState`).
  - Update `stello-v3-signatures.txt` and C++/WASM node fixtures **with explicit explanation ONLY AFTER a node-changing improvement passes its full Gate M7 match** (check `FixedDepth`/`Solve` exactness and FFO `#40–49` invariance continuously).

---

## 4. End-of-Phase Handoff

1. Remove all temporary `SearchOptions` switches cleanly; ensure accepted node-changing signatures & C++/WASM/.NET fixtures are updated and justified.
2. Verify all `5` C++ presets (`3/3` CTest), `zmm = 0`, `.NET -c Release -warnaserror`, all `3` `.NET` test projects, and WASM ST/MT `20/20`.
3. Update `Plans/making-stello-7-0-findings.md` with per-item screening, match results, signature changes, and clean combined Phase 3 vs Phase 2 / `v6.0` gain.
4. Update and `git mv` the newest `"Content and state of the Stello project as of *.md"` to `"Content and state of the Stello project as of YYYY.MM.DD.md"`.
5. Commit on `feature/stello-7.0` (`--author="cjp-dev <cjp230364@gmail.com>"` + `Co-Authored-By: Antigravity <noreply@google.com>`), run `git fsck --no-dangling`, and ask before pushing.
