# Stello 7.0 Planning Task — Phase 3: Search (Midgame Tree, ProbCut, Ordering, TT & Time Control)

You are investigating and curating **Phase 3: search** of `Plans/making-stello-7-0-plan.md` for **Stello 7.0**.

Your mission is to find **high-confidence midgame search, move-ordering, Multi-ProbCut, transposition-table, and time-management improvements** that improve move quality and playing strength at equal clock (using the unchanged Tier 2 evaluator as control): verify and refine the 4 candidate items (plus any `[Cross-phase lead]` stubs left by Phases 1–2) under `## Phase 3: search` in `Plans/making-stello-7-0-plan.md`, discover **2–4 new, non-duplicate, high-upside improvements**, document falsified temptations under a concise **`Screened out`** note, and **edit `Plans/making-stello-7-0-plan.md` directly**.

---

## 1. Mandatory Onboarding Reads (Read First)

Before forming hypotheses, read these files in order:
1. `Content and state of the Stello project as of 2026.12.08.md` — full 234-line architectural, hardware, benchmark, and working-rules snapshot. *(Note also the latest Phase 8 `500 ms 8t` reports in `Plans/benchmark-results/match_p8_v6_vs_edax_avx_500ms_8t.md` and `match_p8_v6_vs_egaroucid_cpp_500ms_8t.md`: Stello 6.0 beats native `egaroucid-cpp` by `+46` Elo [`56.6%`, avg depth `29.37` vs `26.51`] and is dead-even [`49.3%`, `-5` Elo, avg depth `29.40` vs `29.59`, thinking time `5.0 s` vs `5.3 s`] with native `edax-avx`.)*
2. `Plans/making-stello-7-0-plan.md` — read the entire 6-phase plan (including updates made to **Phase 1: Speed** and **Phase 2: threads**, plus any `[Cross-phase lead]` stubs placed under **Phase 3: search**) so you preserve clean boundaries across Phases 1–6.
3. Prior midgame search audits, experiments, and review post-mortems:
   - `Plans/making-stello-6-0-findings.md` lines `520–857` (complete Phase 4 Search record: Items 1–5, all Stage 0 diagnostics, kept breakthroughs, and 25+ isolated rejections) and lines `1291–1352` (Phase 6 Tier 2 evaluator characteristics & `Split.Mpc` validation).
   - `Plans/Deep midgame search experiments worth revisiting.md`, `Plans/Midgame search methods from Edax and Egaroucid.md`, and `Plans/Possible remaining Stello search improvments.md`.
   - Review handoffs (`Plans/Phase 4 items 1 and 2 review and fixes.md`, `Phase 4 item 3 review and fixes.md`, `Phase 4 item 4 review and fixes.md`, `Phase 4 item 4 follow-up review and fixes.md`, `Phase 4 item 5 review and fixes.md`).
   - `Plans/making-stello-5-0-findings.md` lines `294–409` (Stello 5.0 search trials: MPC refit, 2nd TT move, flat soft time limit, aspiration, TT size, root clog).

---

## 2. Strict Execution & Safety Boundaries

- **DO NOT modify any engine, app, test, or doc files** under `Stello.Cpp/`, `Stello.Net/`, `Stello.Rust/`, or `docs/`. Only `Plans/making-stello-7-0-plan.md` may remain modified when you finish.
- **DO NOT build binaries or run timing benchmarks / matches** (`cmake --build`, `dotnet build`, `ctest`, `mid-bench`, `mid-quality`, `solve-bench`, `match`). Stello 6.0 Phase 8 release runs may be active or queued, and Working Rule #1 strictly forbids unapproved CPU-heavy runs.
- **Quick (< 1 s) read-only offline sanity scripts ARE allowed and encouraged:** You may run lightweight Python or PowerShell scripts (< 1 s CPU) against static repo datasets (`Stello.Net/tools/Stello.Benchmark/Data/{midgame,midgame-deep,midgame-random,midgame-exact,starts-v6}.txt`, `Stello.Cpp/tests/data/positions.txt`, `Plans/benchmark-results/*.json`, or small samples of local `Training data/` CSV/binary files) to test opportunity frequency, window/score distributions, or falsify weak hypotheses. **Delete any temporary scratch files before finishing.**
- **DO NOT run `git commit`:** Leave `Plans/making-stello-7-0-plan.md` uncommitted for review.

---

## 3. Phase 3 Gate (`Gate M7`) & Current Midgame Search Architecture

- **Gate M7 invariants (non-negotiable for Phase 3):**
  - Fewer nodes or higher reported depth are **not** wins by themselves (e.g., 6.0 Item `3B` coarser score resolution sped `d20` by `-37.5%` yet failed the `1,174`-game `500 ms` match; `Cand B` `+2`-ply ID + aspiration sped `d22` by `-86.5%` yet lost `-24` Elo). Decisions must hold up on MPC-off same-horizon controls (for ordering), exact disc loss on `midgame-exact.txt` (`200 ms` & `1,000 ms`), `deep24` + disjoint `hold36` + odd-empty/White `parity24` at `1t` and `8t`, and paired `starts-v6.txt` matches (`500 ms` `1,174` g with lower 95% CI > `50%` + `2 s` `600` g; or `15 s` & `30 s/game` with overrun/flag-adjusted tracking for `TimePerGame` changes).
  - Never promote a statistical/selective bound into a `WinLossDraw` or `Exact` proof; never update `stello-v3-signatures.txt` until a change is accepted; preserve `zmm = 0` and zero WASM regressions.
- **Current midgame search map in `Stello.Cpp/src/search/`:**
  - **Top-level driver & clocks:** `engine_impl.hpp` (`run` line `105`, `iterate` line `160`, `lazy_smp_midgame` line `517`, `midgame_iterations` line `620`, `search_root` line `723`) and `time.hpp` (`TimeBudget`, `TpgMoveState` dynamic instability/score-drop extension + once-per-move `look - 2` NWS verified early exit, `estimate_wld_ms_after_stage4`, `should_admit_wld_after_stage4`, `should_admit_exact_after_wld`, `for_solver_capped`).
  - **Interior search ladder:**
    - `look == 0` NWS (`beta - alpha == 1`): `eval1_nws` (`engine_impl.hpp#L1140`) — pass, 1-move forced extension, `hash_get` (no `hash_put`), `hash_move`-first, 5-mask `STATIC_CELL_PRIORITY` (`corners → center 4×4 → edges/outer-mid → C-squares → X-squares`), `eval_after_move_score_bounded` with leaf wipeout check (`WIN_SCORE + 64`) & `raw_skip_threshold`.
    - `look == 1` NWS: `eval2_nws` (`engine_impl.hpp#L1261`) — pass, TT prefetch + `hash_get` + `hash_put`, `hash_move`-first, 5-mask `STATIC_CELL_PRIORITY` calling `eval1_nws`.
    - `look == 2` NWS: handled inside `search_inc` (`engine_impl.hpp#L985-L1030`) after TT + ProbCut, using `hash_move`-first + 5-mask `STATIC_CELL_PRIORITY` calling `eval2_nws`.
    - `look == 3` (all windows) & `look <= 2` wide windows (`beta - alpha > 1`): generic `search_inc` (`engine_impl.hpp#L1032-L1136`) using `ordering.cpp` (`responses_` response/killer move + static square groups distinguishing owned corners for C/X).
    - `look >= 4`: `search_inc_deep` (`engine_impl.hpp#L1382`) — 1-move ordering bypass, ETC child scan (`cost = 0` parent lower-bound store on refutation), `hash_move` searched *before* `eval_and_sort`, 2-move post-hash ordering bypass, branchless rank-sort (`(35, 17, 269)` mobility/pot-mob/eval key), cached flips + `known_legal` forwarding.
  - **Recursive Multi-ProbCut:** `try_probcut_inc` / `probcut_searches_inc` (`engine_impl.hpp#L1785-L1875`, `engine.cpp`) — `probcut_level < PROBCUT_MAX_LEVEL` (`2`), static screen `max(100, error - 400)` centidiscs, symmetric `ProbCutErrors` margin around `alpha`/`beta`, reducing `deep24 d20→d22` `1t` EBF to **`1.366`**.
  - **Unified TT:** `table.hpp`, `table.cpp` — `32.0 MiB` (`hb=19`, `524,288` 4-way `64 B` buckets), dual `[lower, upper]` bounds, `cost | selectivity | depth` (`14`-bit) victim scoring, same-level stronger lower-bound move preservation.

---

## 4. Curated "Do NOT Repeat" Ledger

### A. Tested & rejected in Stello 5.0 / 6.0 (Do NOT re-propose)
1. **Hash capacity > `32 MiB` (`hb >= 20`, 7800X3D 4 KiB-page DTLB cliff `-8..12.5%` NPS), `128 B` 5-way seqlock (`2A-v1`), `cost`-primary TT replacement (`2A-v2-cost`), separate `2 MiB pv_table` (`2C`), `look == 0` / 1-move TT write suppression (`2D`), and 2nd TT move (`2E`, `0.22%` oracle ceiling)** (`5.0 Item 2/5`; `6.0 Phase 4 Item 2`, `making-stello-6-0-findings.md#L615`, `#L639–647`).
2. **Wide-window `[alpha, beta]` TT bound narrowing (`2B-ii`, regressed `+1.5..+7.1%` nodes with MPC on), `req_sel = SEL_EXACT` inside ProbCut (`2B-strict-pc`), and `[g, beta]` fail-soft PVS re-search (`3C`, `99.46%` of selective fail-highs return fail-hard `g = alpha + 1`)** (`6.0 Phase 4`, `#L643–644`, `#L673`).
3. **Warm-root `look = 0` move seed alone (`1B`) and warm-root PV-walk depth skipping (`2F-m2`/`2F-exact`, `+1.3..+20.5%` nodes in `2-ply` turn play from starving shallow response/sibling TT population)** (`#L583–585`, `#L648`).
4. **Failed-ProbCut move hint recovery (`1C`, `38–45%` cutoff rate vs `64–71%` TT move, flat/slower)** (`#L586–604`).
5. **Lazy selection sort in `search_inc_deep` (`1A-ii-a`), blanket `look >= 1` `hash_move`-first (`1A-ii-b`), `eval1_nws`/`eval2_nws` TT ablations (`m3/m5/m7/m8`), `look == 3` static 5-mask NWS priority (`3A-1d`), deep PV 1–2-ply shortlist ordering (`3A-2`), Takizawa stale `hash_move` guard (`3A-3`), and linear grid retune of `(35, 17, 269)` / `edge_stability` / `W_HASH`** (`#L542–543`, `#L674`, `#L697–700`).
6. **Coarser heuristic search resolution (`3B`, `Q ∈ {25, 50, 100}` ± `pc_align`, failed `1,174`g `500 ms` gate at `50.85%` / `-26` Elo with `pc_align`)** (`#L701`).
7. **Midgame physical stability ESC (`4A`, centidisc vs physical-disc domain mismatch), fail-low child skip / 2-pass prefetch / `look >= 5` ETC / hash-before-ETC / PV alpha raise (`4A`), depth-4 `1.20×` recursive MPC (`4b-1b`), global static prefilter shifts (`4b-2`), non-PV-only MPC (`4b-3`), `d=3, s=0` static MPC (`4b-4`), and far-window `s-2` probe shortening (`4b-5`, `+12.2%` ms on `parity24`)** (`#L723`, `#L746–747`).
8. **Bundled `+2`-ply ID + narrow aspiration (`Cand B`, `-24` Elo), `+1`-ply same-parity aspiration (`cand-a-asp`, `49.6%`), PV endgame extension at `<= 10/12e` (`4C-3`), and isolating `try_end_probcut` from inner midgame MPC (`12.1×` verifier nodes)** (`#L748`, `#L765–769`). *(Note: `#L748` explicitly records that `+2`-ply ID with full root windows was NOT tested in isolation.)*
9. **Root subtree-cost tie-breaking (`5A`), PV IID (`5B-2`, `0.23–0.54%` opportunity), CutNode IIR `min_look=5/6/7` (`5B-1`, `50.1%` in `1,174`g), `cutoff+cont` history (`5B-3a`, `49.4%` in `1,174`g), depth-weighted gravity `responses_` (`5B-3b`), CutNode LMR (`5B-4`), static-feature correction history (`5C-0`), flat `soft-pct` bump (`5.0 Item 3`), `TimePerMove` early exit (`5D-TPM`), root symmetry pruning (`0 / 6,221` moves on `starts-v6.txt`), and 5-ply root clog (`5.0 Item 6`)** (`#L803–814`).

### B. Already proposed in `Plans/making-stello-7-0-plan.md` Phase 3 (Verify/refine, do NOT duplicate)
- **Item 1:** Live-decision distance-banded / directional ProbCut verification margin calibration on family-disjoint `Split.Mpc`.
- **Item 2:** Pull legal C/X neighbours of **owned** corners earlier in `eval1_nws` (`engine_impl.hpp#L1200`).
- **Item 3:** `TimePerGame` post-WLD Exact admission (dominated WLD move witness shortcut + calibrated remaining-time affordability table vs `8×` rule).
- **Item 4:** Rank deep interior NWS refutations (after hash miss/fail) by expected work (`P(cutoff) / E[cost]`).
- *(Also check for and verify/expand any `[Cross-phase lead]` stubs placed under Phase 3 by Phases 1–2!)*

---

## 5. Reference Sources & Targeted Starting Clues

Explore these local and external sources, treating the clues below as **starting leads to verify or falsify — NOT a closed list**:

### Reference code & literature
- **Local `edax-reversi-AVX-master/src/`:** `midgame.c` (`NWS_midgame`, `PVS_midgame`, `NWS_shallow`, `search_eval_2`, `search_probcut`), `move.c` (`movelist_evaluate`, `SORT_ALPHA_DELTA`), `root.c` (`iterative_deepening`, selectivity/depth schedule, time-control handling), `hash.c` (`hash_store`, `writeable_level`, aging), `options.c`, `play.c`.
- **Local `Egaroucid-main/src/engine/`:** `midsearch.hpp`, `midsearch_nws.hpp`, `move_ordering.hpp`, `multi_probcut.hpp`, `ai.hpp`, `level.hpp`, `time_management.hpp`, `transposition_table.hpp`, `transposition_cutoff.hpp`.
- **External web references (`docs/31-references.md` + web search):**
  - Stockfish search, TT aging, & time management: <https://github.com/official-stockfish/Stockfish> (`src/search.cpp`, `src/tt.cpp`, `src/timeman.cpp`).
  - Egaroucid technical explanation (<https://www.egaroucid.nyanyan.dev/en/technology/explanation/>), Okuhara's notes (<http://www.amy.hi-ho.ne.jp/okuhara/edaxopt.htm>), Michael Buro's Logistello / ProbCut papers, and `borassi/othello-sensei`.

### Starting comparison clues to audit in `Stello.Cpp`
1. **`TimePerMove` budget utilization, mid-iteration abort loss, & selective-endgame handover timing (`engine_impl.hpp#L160-L270`, `#L620-L720`, `time.hpp`):**
   - Look at `Plans/benchmark-results/match_p8_v6_vs_edax_avx_500ms_8t.md` (and `500ms_1t.md`): on a `500 ms/move` limit — where **unused milliseconds never carry over to later turns** — Stello averages only **`224 ms`** per searched move (`45%` of budget), yet the `5D-0` audit (`making-stello-6-0-findings.md#L806`) found **`20.1%` of `500 ms` moves suffer mid-iteration hard aborts (`19.3%` on move `0` fail-lows)**!
   - Why? Flat `soft-pct` bumps failed in 5.0, and `5D-TPM` *early exit* failed because saving time in `TimePerMove` buys nothing. What has NOT been tested in `TimePerMove` is (a) iteration-start admission using observed EBF (`~1.37` under recursive MPC vs old `~1.65`) vs soft threshold so affordable iterations start while doomed iterations don't burn time or get rescued only on move-0 score drops within hard cap, and (b) how `TimePerMove` transitions at `empties - 8` (`empties <= 32`) into `mpc-end` stages `1 → 2 → 4 → WLD → Exact` compared to `Edax AVX` (`root.c`) and `Egaroucid` (`ai.hpp`).
2. **The `look == 3` (`d4`) middle-tier gap & Edax `SORT_ALPHA_DELTA` futile-ordering skip (`engine_impl.hpp#L895-L1136`, `#L1382`, `edax-reversi-AVX-master/src/move.c` & `settings.h#L155`):**
   - `look == 0, 1, 2` NWS have dedicated fast paths, and `look >= 4` has `search_inc_deep`, leaving `look == 3` (the workhorse depth of `d7–d9` ProbCut verifiers!) in generic `search_inc` without `1/2`-move bypass or `known_legal` caching, and where `hash_move` goes through full `order_moves` instead of direct first-probe before `order_moves` (`1A-ii-b` previously failed because it altered `look == 1, 2, 3` together before `eval1_nws`/`eval2_nws` existed!).
   - Also inspect Edax's `SORT_ALPHA_DELTA` (`move.c`): in `search_inc_deep` (`look >= 4`) on NWS nodes after `hash_move` fails or is absent, when static/parent evaluation is far below `alpha`, does full pattern+2D-mobility scoring of every sibling pay off versus cheap priority ordering?
3. **Unified TT replacement & `date` aging under `92%` recursive-ProbCut write traffic (`table.hpp#L42-L58`, `table.cpp` vs `Edax` `hash.c` & `Stockfish` `tt.cpp`):**
   - In Stello's 4-way TT (`making-stello-6-0-findings.md#L616`), for a *different* key in a full bucket, `writeable_level_packed` chooses which resident to evict, **allowing an incoming shallow `probcut_level = 1..2` (`selectivity = 1`) entry to overwrite a deep `selectivity = 7` or main-search resident** when all 4 slots are occupied! Meanwhile `date` is only 2 bits (`0..3`). Audit bucket occupancy, cross-key eviction rules, and `ProbCut`-vs-main-search TT pollution on warm multi-turn / deep searches.
4. **Post-Tier-2 midgame ordering weights & unbundled deep `+2`-ply / parity-aware root stepping:**
   - The `6.0` ordering grid audit (`making-stello-6-0-findings.md#L674`) ran on the **Phase 5 Format v3 (`4.97` MAE) evaluator**, *before* recursive ProbCut (`EBF 1.58 → 1.37`) and *before* Phase 6 Tier 2 (`3.57` MAE, Format v4 2D joint mobility already baked into `ov`!). And `#L748` explicitly noted that full-window `+2`-ply ID at deep plies (without narrow aspiration) was never isolated. Check whether either has genuine signal or fails an offline check.

---

## 6. How to Edit `Plans/making-stello-7-0-plan.md`

1. **Audit & refine existing Phase 3 Items 1–4 (+ any `[Cross-phase lead]` stubs in Phase 3):**
   - Verify every call-site link, statistical methodology, and invariant against current `Stello.Cpp` code.
   - Preserve valid items (sharpening holdout hygiene, score-domain guards, or falsification counters where helpful); demote an existing item to **`Screened out`** *only* if code inspection or an offline check concretely falsifies it.
   - Fully evaluate any `[Cross-phase lead]` stub sitting in Phase 3 and either expand it into a numbered Phase 3 item or move it to `Screened out` with evidence.
2. **Append 2–4 high-confidence NEW items (`### 5.`, `### 6.`, ...):**
   - Prioritize expected equal-clock Elo / deep-EBF / move-quality ROI over quantity. Every item must obey **Gate M7** and keep the **Tier 2 evaluator unchanged** (evaluator changes belong strictly to Phase 5).
   - Match `Plans/making-stello-7-0-plan.md`'s crisp, evidence-first style:
     - Imperative `### N. <Action title>` heading.
     - Exact relative file+line links (`[label](../Stello.Cpp/src/...#L...)`, `[label](making-stello-6-0-findings.md#L...)`, `[label](../edax-reversi-AVX-master/src/...#L...)`).
     - Mechanism at the call site, why it is distinct from the 5.0/6.0 rejections above, and any offline corpus/JSON diagnostic numbers (explicitly labeled as offline counts/replays rather than live timing or Elo).
     - Cheap Stage 0 counter / falsification gate ("first count X; stop if..."), correctness invariants (`ScoreKind` provenance, `Split.Mpc` / `Split.Test` disjointness, restricted `only_moves`, pass/wipeout handling, `Cancel`/`MoveNow` fallback), and target `Gate M7` suites (`deep24`, `hold36`, `parity24`, `mid-quality`, and the appropriate `500 ms`/`2 s` or `15 s`/`30 s` paired match gate).
3. **Add a concise `**Screened out:**` paragraph** right before `**Gate M7 (Search):**` recording tempting search ideas (beyond root symmetry pruning, already noted in the Phase 3 intro) that failed your code/offline checks.
4. **Cross-phase capture (forward stubs to Phase 4 only):**
   - Keep Phase 3 focused on midgame search, TT policy, and clock management.
   - If you uncover a strong, non-duplicate lead belonging to **Phase 4 (the endgame)** (`mpc-end` solver internals or exact `Solve`/WLD/Exact proof search), drop a short `### [Cross-phase lead from Phase 3] <Title>` stub (3–5 lines) right above `**Gate EG7 (Endgame):**` in `Plans/making-stello-7-0-plan.md`. *(If you spot a retroactive lead for Phase 1 Speed or Phase 2 Threads, do NOT edit Phases 1–2 — report it in your chat summary.)*
5. **Final clean check:** Delete any temporary scratch scripts, verify `git diff -- Plans/making-stello-7-0-plan.md`, and summarize your refinements, new Phase 3 items, screened-out leads, and any Phase 4 cross-phase stubs in your response.
