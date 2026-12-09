# Stello 7.0 Planning Task — Phase 4: The Endgame (Selective Endgame & Exact Solver)

You are investigating and curating **Phase 4: the endgame** of `Plans/making-stello-7-0-plan.md` for **Stello 7.0**.

Your mission is to find **high-confidence endgame solver and selective-endgame (`mpc-end`) improvements** that speed up whole-solve proofs (including all preparation and retry costs), reduce warm-turn proof work, or improve timed late-game playing strength **with 100% certified exactness on proven scores and optimal moves**: verify and refine the 4 candidate items (plus any `[Cross-phase lead]` stubs left by Phases 1–3) under `## Phase 4: the endgame` in `Plans/making-stello-7-0-plan.md`, discover **2–4 new, non-duplicate, high-upside improvements**, expand the **`Screened out`** note with any tempting leads you falsify offline, and **edit `Plans/making-stello-7-0-plan.md` directly**.

---

## 1. Mandatory Onboarding Reads (Read First)

Before forming hypotheses, read these files in order:
1. `Content and state of the Stello project as of 2026.12.08.md` — full 234-line architectural, hardware, benchmark, and working-rules snapshot. *(Note also the latest Phase 8 `500 ms 8t` match reports in `Plans/benchmark-results/match_p8_v6_vs_edax_avx_500ms_8t.md` and `match_p8_v6_vs_egaroucid_cpp_500ms_8t.md`: Stello 6.0 achieves average first solve at **`26.7–26.8` empties** vs `Edax AVX`'s `26.2` and `Egaroucid`'s `25.4`, beating `egaroucid-cpp` by `+46` Elo and tying `edax-avx` at `49.3%` / `-5` Elo.)*
2. `Plans/making-stello-7-0-plan.md` — read the entire 6-phase plan (including all updates already made to **Phases 1–3** and any `[Cross-phase lead]` stubs placed under **Phase 4: the endgame**) so you never duplicate zero-node kernels from Phase 1, parallel scheduling items from Phase 2, or midgame/clock items from Phase 3.
3. Prior endgame solver profiles, experiments, and exclusions:
   - `Plans/making-stello-6-0-findings.md` lines `858–1035` (complete Phase 5 Endgame record: Stage 0 proof-work & interior bottleneck profile, Work Items 1–7, and every accepted vs rejected solver trial) and lines `763–770` (Phase 4 review: why `try_end_probcut` keeps mixed inner midgame ProbCut `probcut_level 1 < 2`).
   - `Plans/Possible remaining Stello endgame search improvements.md`.
   - `Plans/making-stello-5-0-findings.md` lines `410–452` & `603–640` (3-stage `mpc-end` adoption, `end_local` pattern-ordering rejection, FFO baselines).

---

## 2. Strict Execution & Safety Boundaries

- **DO NOT modify any engine, app, test, or doc files** under `Stello.Cpp/`, `Stello.Net/`, `Stello.Rust/`, or `docs/`. Only `Plans/making-stello-7-0-plan.md` may remain modified when you finish.
- **DO NOT build binaries or run timing benchmarks / matches** (`cmake --build`, `dotnet build`, `ctest`, `solve-bench`, `mid-quality`, `match`). Stello 6.0 Phase 8 release runs may be active or queued, and Working Rule #1 strictly forbids unapproved CPU-heavy runs.
- **Quick (< 1 s) read-only offline sanity scripts ARE allowed and encouraged:** You may run lightweight Python or PowerShell scripts (< 1 s CPU) against static repo fixtures (`Stello.Net/tools/Stello.Benchmark/Data/{ffo-40-59,endgame-random,endgame-random-pass,endgame-random-low,midgame-exact}.txt`, `Plans/benchmark-results/{p5_*,t2_ffo*}.json`, or small samples of local `Training data/` MPC CSVs) to verify bound soundness, parity rules, node shifts, or opportunity rates. **Delete any temporary scratch files before finishing.**
- **DO NOT run `git commit`:** Leave `Plans/making-stello-7-0-plan.md` uncommitted for review.

---

## 3. Phase 4 Gate (`Gate EG7`) & Current Endgame Architecture

- **Gate EG7 invariants (non-negotiable for Phase 4):**
  - **100% mathematical soundness:** Every exact solve must return the exact game-theoretic disc margin (under Stello's empties-to-winner convention, draws `= 0`) **and an optimal legal move** (including ties and `only_moves` restrictions) across FFO `#40–59`, `endgame-random.txt` (`500` pos), `endgame-random-pass.txt` (`300` pos), `endgame-random-low.txt` (`1,000` pos, cross-checked against exhaustive minimax), early double-passes, `±64` wipeouts, and cold/warm TTs.
  - **Strict provenance:** No selective (`end_mpc_stage > 0`) or interrupted (`Cancel`/`MoveNow`/timeout) search may ever report `ScoreKind::Exact` or `ScoreKind::WinLossDraw`, or contaminate exact `LocalTable` / `SEL_EXACT` shared-TT bounds.
  - **Wall time with all preparation charged decides:** Saving nodes while slowing wall time is a **loss** (e.g., 6.0's `local=10` cut `#50–59` nodes by `-737M` yet slowed `1t` wall time by `+5.90 s`; `last4` stability cutoff cut `#40–49` nodes `-18.2%` yet slowed `#50–59` by `+5.69 s`). Cold proof speed, warm-turn reuse, and timed-play Elo (`500 ms`/`2 s`) are separate claims and must be measured on their respective workloads.
- **Current endgame solver architecture in `Stello.Cpp/src/`:**
  - **Root drivers (`search/engine_impl.hpp`):**
    - Timed play (`iterate`, lines `198–268`): after midgame `empties - 8` iterations (`empties <= 32`), runs full-window `[-64, +64]` selective endgame `mpc-end` stages **`{1, 2, 4}`** (`end_mpc_stage`), then WLD `[-1, +1]` and Exact `[-64, +64]` (subject to `TimePerGame` post-stage-4 admission & `for_solver_capped` or `TimePerMove` soft/hard deadlines).
    - `Solve` mode (`solve_iteration`, lines `432–515`, & `solve_root`, line `1878`): `SOLVE_ORDERING_LOOKS = 6` midgame warm-up → `SOLVE_MPC_MIN_EMPTIES = 20` selective pre-search (`<=22:{1}`, `23–25:{1,2}`, `26–29:{1,2,3}`, `>=30:{1,2,3,4}`) → `RootMoveBounds` per-move exact `[lo, hi]` interval tracking + root stability bounds + `±2` aspiration around `mpc_est` (`WLD [-1, +1]` when `< 20e` or fallback, widening failed side with certified `RootMoveBounds` retention).
  - **Interior & leaf hierarchy (`endgame/search_impl.hpp`, `last_impl.hpp`, `local.hpp`, `stable.cpp`):**
    - `end_window` (`line 233`, PV wide-window `>= 7e`): unified TT (`ENDGAME_TT_TAG = 2`, `selectivity = stage > 0 ? stage : 7`), stability cutoff, non-recursive outer `try_end_probcut` (`empties >= 16` exact / `14` selective; inner verifier `search_inc` intentionally runs with `probcut_level = 1 < 2`), sibling ordering via `ordering_value(depth = min(empties >> 3, 2))` + potential mobility, YBWC `WaveSplitNode` (`empties > 14`, `SLAVES = 4`, `TODO = 2`).
    - `end_deep` (`line 403`, NWS `> 13e` exact / `> 9e` selective): unified TT, stability cutoff, `try_end_probcut`, ETC child prefetch + lookup (`empties >= END_ETC_MIN_EMPTIES = 12`), `hash_move`-first before sibling scoring, incremental `PatternState` at `depth == 0` (`14–15e`) and inside `ordering_value(depth == 1)` (`16–31e`), `ordering_value(depth == 2)` at `32+e`, YBWC `SplitNode`.
    - `end_local` (`line 784`, NWS `11–13e` exact / `10e` selective, or `<= 9e` selective → `end_simple`): worker-local 7-row × 1,024-entry `LocalTable` (`local.hpp`, child pre-probe before recursion; stores gated on `s.end_mpc_stage == 0`), `Edax-fast` weighted legal mobility (`weighted_moves` corner bonus, `replies <= 1` immediate search).
    - `end_simple` (`line 910`, NWS `7–10e`): `LocalTable` child pre-probe (`s.end_mpc_stage == 0`), `Edax-fast` mobility + quadrant parity (`ORDER_SIMPLE_MOBILITY = 18`, `ORDER_SIMPLE_PARITY = 17`), `7 → 6` `known_legal` handoff into `end_fast`.
    - `end_fast` (`line 1035`, NWS `5–6e`, `lone_empties` priority), `solve_shallow` / `solve_last2` / `solve_last` (wide-window `<= 6e`), and `last4_fast..last1_fast` (`last_impl.hpp`, `simul_last_flip_bmi2`, partial-reduction `__m128i` `probe_flips_fast`, `FLIP_NEIGHBOURS`).
  - **Current FFO baseline & post-Tier-2 shift:**
    - Phase 5 (`v4`, `hb=19`): `FFO #40–49` `8.810 s` (`599.8M` N) `1t` / `1.531 s` `8t` / `1.355 s` `16t`; `FFO #50–59` `221.95 s` (`13.67B` N) `1t` / `42.04 s` `8t` / `26.17–27.66 s` `16t` (compare `Edax AVX` `hb=21`: `#40–49` `11.50 s` `1t` / `1.99 s` `8t` / `1.53 s` `16t`; `#50–59` `253.0 s` `1t` / **`38.49 s` `8t`** / `26.41–26.97 s` `16t`).
    - **Important post-Phase-6 observation (`Plans/making-stello-7-0-plan.md#L158`):** Adopting Phase 6 Tier 2 evaluation weights shifted `FFO #40–49` `1t` nodes from `599.8M` (`p5_final_ffo40-49_1t.json`) to `653.2M` (`t2_ffo40_49_1t.json`: `#48` rose `+38.8M` while `#46` fell `-9.7M`) because solver ordering/MPC parameters were tuned on the pre-Tier-2 evaluator!

---

## 4. Curated "Do NOT Repeat" Ledger

### A. Tested & rejected or explicitly excluded in Stello 5.0 / 6.0 (Do NOT re-propose)
1. **Lowering shared/local TT boundary to `12 / 11 / 10` (`2B`, `local10` saved nodes on `#40–49` but slowed `#50–59 1t` by `+5.90 s`), single-row `24 KiB LocalTable24` (`2C`, `+19.6%` nodes), and `11–13e` incremental 4-pattern `ymm` ordering (`2A-inc4`, `+1.3 s` slower)** (`making-stello-6-0-findings.md#L922–929`).
2. **Serial root scout-bound `[-beta, -value]` re-search (`1B`, `+498k` nodes) and `end_window` `beta - alpha == 1 → end_deep` dispatch (`1C`, `+13.7M` nodes)** (`#L906–907`).
3. **`end_window` `hash_move`-first before sibling scoring (`4A-hm`, `+6.10 s` slower on `#50–59`!) & `count == 2` bypass (`4A-bypass`), static cell priority in `ordering_value(depth=1)` (`4B-inc1p`), `depth=0` ordering at `16+e` (`4B-depth0`, `+33.2%` nodes), and TT-backed `search_inc(look=2)` in `end_window` (`4B-pv2`, `+17.3 s` slower on `#50–59`)** (`#L961–968`).
4. **Endgame ETC parent TT store (`5A-store`), `end_alpha_beta` window tightening (`5A-win`), raising `etc_min` to `local_cutoff + 2` (`15`/`11`, `5A-min15`, slowed `random-pass` `+3.7%` and `#50–59` `+0.60 s`), parent child-side ESC (`5B-esc`, `0` cuts on `#50–59`, `+6.56 s` slower), and `last4_fast` stability cutoff (`5C-sc4`, `+5.69 s` slower on `#50–59`)** (`#L979–983`).
5. **Parity-ordered `5–6e` (`5D-sll`, `+6.3%` nodes vs `lone_empties`), corners-first within `5–6e` lone/non-lone groups (screened out in `making-stello-7-0-plan.md#L168`), `last1_fast` `score > alpha` flip short-circuit (`5D-highcut`), scalar 12-register `PARITY_CASE[64]` pre-sort in `last4_fast` (`5D-pcase`, `+18.14 s` from GP stack spills), and exact NWS `alpha &= ~1` rounding (`3E`, `0` net pruning)** (`#L946`, `#L984–986`).
6. **`Solve` warm-up `looks ∈ {0,8,10,e-10,e-12}`, `< 20e` selective pre-search (`+22.6%` on `random-pass`), `asp0`/`asp4`/`stab`-only, and isolating `try_end_probcut` from inner midgame MPC (`12.1×` verifier nodes)** (`#L765–769`, `#L942–944`).
7. **Permanent architectural exclusions (`6.0 Phase 5 Item 7`, `#L1009–1016`):** `USE_SOLID` solid-stone TT normalization (Yamana 2026 early double-pass scoring hazard), connected-region parity, unseeded MTD(f), general root clog search, hash > `32 MiB`, interior aspiration (`USE_ASPIRATION_NEGASCOUT`), and Othello Sensei best-first derivative trees inside `Solve`.

### B. Already proposed in `Plans/making-stello-7-0-plan.md` Phase 4 (Verify/refine, do NOT duplicate)
- **Item 1:** Keep nonselective bounds proved below the selective floor (`7–9e` `LocalTable` child stores after completed `end_simple` calls; `< 14e` shared-TT `SEL_EXACT` stores with nonselective read provenance).
- **Item 2:** Centre selective endgame ProbCut (`try_end_probcut`) on attainable even-disc midpoints (`Egaroucid` `multi_probcut.hpp#L99`).
- **Item 3:** Buy a third `Solve` preparation pass (`stage 3`) at `23–25` empties only when stages 1 and 2 disagree on best move.
- **Item 4:** Read-only two-entry (`root U` + legal hint child `-U`) exact root certificate reuse on successive warm turns (`engine_impl.hpp#L106`).
- *(Also check for and verify/expand any `[Cross-phase lead]` stubs placed under Phase 4 by Phases 1–3!)*

---

## 5. Reference Sources & Targeted Starting Clues

Explore these local and external sources, treating the clues below as **starting leads to verify or falsify — NOT a closed list**:

### Reference code & literature
- **Local `edax-reversi-AVX-master/src/`:** `endgame.c`, `endgame_sse.c` (`search_solve_4` single-XMM `_mm_shuffle_epi8(empties_series, shuf_mask[paritysort])`), `midgame.c` (`NWS_endgame` handoff, `search_ETC_NWS`, `DEPTH_TO_USE_LOCAL_HASH = 10`, `DEPTH_TO_SHALLOW_SEARCH = 6`), `move.c` (`movelist_evaluate_fast`), `root.c` (`selectivity` schedule & aspiration widening), `hash.c`.
- **Local `Egaroucid-main/src/engine/`:** `endsearch.hpp`, `endsearch_nws.hpp`, `endsearch_nws_last_simd.hpp`, `move_ordering.hpp` (`move_evaluate_end_nws`, `move_evaluate_end`), `multi_probcut.hpp`, `stability_cutoff.hpp`, `ai.hpp`, `level.hpp`.
- **External web references (`docs/31-references.md` + web search):**
  - Egaroucid technical explanation (<https://www.egaroucid.nyanyan.dev/en/technology/explanation/>), Okuhara's optimization notes (<http://www.amy.hi-ho.ne.jp/okuhara/edaxopt.htm> & <http://www.amy.hi-ho.ne.jp/okuhara/bitboard.htm>), Gunnar Andersson's Zebra solver notes (<http://radagast.se/othello/howto.html>), and `borassi/othello-sensei`.

### Starting comparison clues to audit in `Stello.Cpp`
1. **Single-XMM `pshufb` 4-empty parity ordering vs why `5D-pcase` failed (`edax-reversi-AVX-master/src/endgame_sse.c#L203-L253` & `Egaroucid-main/src/engine/endsearch_nws_last_simd.hpp` vs `Stello.Cpp/src/endgame/last_impl.hpp#L237-L335`):**
   - Look at `making-stello-6-0-findings.md#L986`: `5D-pcase` slightly reduced `#50–59` nodes (`-36.3M` N) and sped `#40–49` (`8.791 s`), **yet lost `+18.14 s` on `#50–59` (`61.57M → 56.77M` NPS) specifically because a scalar `12`-register `s3_p*` expansion spilled GP registers to the stack at every 4-empty node!**
   - Compare Okuhara's `endgame_sse.c#L250-L253`: it computes `paritysort` and permutes all 4×3 empty coordinates inside **one `__m128i empties_series` register via a single `_mm_shuffle_epi8`** (zero GP register bloat, especially if paired with or tested independently of Phase 1's XMM-resident `OP`!). Check on `endgame-random-low.txt` / 4-empty subtrees whether `1-3` / `1-1-2` hole-parity ordering saves nodes cleanly when kept in 1 XMM register without GP spills.
2. **Low-empty (`7–13e`) `LocalTable` replacement/bound merging & `Edax-fast` ordering refinements (`endgame/local.hpp`, `endgame/search_impl.hpp#L784-L1034`):**
   - Remember **`87.4%` of all `#50–59` nodes live at `1..13` empties**! Look closely at `LocalTable::store` in `Stello.Cpp/src/endgame/local.hpp`: how does it handle same-position dual-bound merging vs unconditional overwrite when a node fails high after an earlier fail-low (or vice versa), compared to `Egaroucid`'s `LocalTTEntry` (`endsearch_nws.hpp#L129-L215`) and `Edax`'s thread-local hash? (And note how this interacts with Phase 1 Item 4's 16 B packed `LocalTable` — can 16 B or existing 24 B merge `[lower, upper]` on same-key hits without losing capacity?)
   - Also inspect `7–13e` move ordering in `end_local` (`11–13e`, corner-weighted mobility only, no quadrant parity!) vs `end_simple` (`7–10e`, mobility + quadrant parity) vs `Edax` (`move.c`) and `Egaroucid` (`move_ordering.hpp`: `n_empty` parity/potential-mobility/wipeout priority).
3. **Post-Tier-2 solver ordering & selective-to-exact handoff (`endgame/search_impl.hpp#L340-L358`, `#L528-L570`, `search/engine_impl.hpp#L198-L270`, `#L450-L515`):**
   - Compare per-position JSONs `p5_final_ffo40-49_1t.json` vs `t2_ffo40_49_1t.json` (`599.8M → 653.2M` N after Tier 2 weights landed!). Inspect how `end_window` / `end_deep` combine `ORDER_OFFSET - weighted_moves(mv.replies)` with `(64 - ov) * ORDER_NULL_VALUE` (`7` vs `25` at `depth >= 1`) and asymmetric `order_alpha/order_beta` windows (`[-(alpha+6), -(alpha-16)]`), now that Tier 2 `ov` *already incorporates Format v4 2D joint mobility* (`3.57` MAE vs `4.97` MAE)!
   - Also check timed play (`iterate`, `engine_impl.hpp#L198-L268`): when `mpc-end` runs stages `1 → 2 → 4` with full `[-64, +64]` windows and then enters WLD `[-1, +1]` / Exact, does WLD/Exact seed aspiration or `RootMoveBounds` from stage 4's estimate the way `Solve` (`solve_iteration`) now seeds `±2` aspiration from its selective pre-search (`3C`), or does timed Exact still run old wide `[-64, +64]` / sign-only windows?! **(Check `engine_impl.hpp#L230-L268` vs `#L460-L515` — this could be a huge unexamined asymmetry between `Solve` and timed play!)**
4. **The `e = 14` (`empties == local_cutoff + 1`) ETC puzzle (`endgame/search_impl.hpp#L475` & `making-stello-6-0-findings.md#L890` vs `#L981`):**
   - Reconcile why Stage 0 counted `335.4M` probes for only `22` hits at `e = 14` (`#L890`), yet `5A-min15` (`#L981`) slowed `random-pass` and `#50–59`. Check how `END_ETC_MIN_EMPTIES = 12` behaves during selective stages (`local_cutoff = 9`) vs exact stages (`local_cutoff = 13`), and how it interacts with Phase 4 Item 1b (`< 14e` shared-TT stores).

---

## 6. How to Edit `Plans/making-stello-7-0-plan.md`

1. **Audit & refine existing Phase 4 Items 1–4 (+ any `[Cross-phase lead]` stubs in Phase 4):**
   - Verify every call site, bound orientation, selectivity tag (`SEL_EXACT = 7` vs stages `1..6`), and edge case against current `Stello.Cpp` code.
   - Preserve valid items (tightening double-pass, restricted-root, interruption-provenance, or eviction details where needed); demote an existing item to **`Screened out`** *only* if code inspection or an offline check concretely falsifies it.
   - Fully evaluate every `[Cross-phase lead]` stub sitting in Phase 4 (left by Phases 1–3) and either expand it into a full numbered Phase 4 item or move it to `Screened out` with evidence.
2. **Append 2–4 high-confidence NEW items (`### 5.`, `### 6.`, ...):**
   - Prioritize whole-solve wall time (`FFO #40–59`, random endgames) and timed late-game strength (`mid-quality`, first proven solve, `500 ms`/`2 s` matches) over raw node reductions. Every item must obey **Gate EG7** and keep the **Tier 2 evaluator unchanged**.
   - Match `Plans/making-stello-7-0-plan.md`'s exact style and precision:
     - Imperative `### N. <Action title>` heading.
     - Exact relative file+line links (`[label](../Stello.Cpp/src/...#L...)`, `[label](making-stello-6-0-findings.md#L...)`, `[label](../edax-reversi-AVX-master/src/...#L...)`).
     - Concrete mechanism at the call site, contrast with 5.0/6.0 findings and `Edax AVX` / `Egaroucid`, and any offline JSON/corpus sanity checks (explicitly distinguishing opportunity counts or subtree replays from live FFO timings).
     - Cheap instrumentation / falsification gate first, strict soundness invariants (exact margin + optimal move including ties, `only_moves`, early double-pass empties-to-winner, `±64`, no selective/aborted result ever labeled `WinLossDraw` or `Exact`, `zmm = 0`), and target `Gate EG7` workloads.
3. **Update the `**Screened out:**` paragraph** right before `**Gate EG7 (Endgame):**` (preserving the existing 5–6e corner-priority note and adding any tempting endgame ideas or cross-phase stubs you falsified offline).
4. **Cross-phase restraint (Phases 1–3 are already complete when Phase 4 runs):**
   - Edit **only** `## Phase 4: the endgame` (and `## Verification summary` only if needed for consistency, though `Gate EG7`'s summary row already covers Phase 4). Do **not** drop unverified stubs backward into Phases 1–3; if you uncover a strong retroactive idea belonging to Phase 1 (Speed), Phase 2 (Threads), or Phase 3 (Search), highlight it clearly in your final chat response for the user.
5. **Final clean check:** Delete any temporary scratch scripts, verify `git diff -- Plans/making-stello-7-0-plan.md`, and summarize your refinements, new Phase 4 items, screened-out leads, and any retroactive cross-phase notes in your response.
