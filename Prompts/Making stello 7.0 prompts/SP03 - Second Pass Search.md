# Stello 7.0 Prompt SP03 - Second Pass, Phase 3: Search

- **Recommended Agent:** Google Antigravity **Orchestrator**. Planner: **Neon** (`Extra High`); executor: **Neon** (`High`).
- **Session Mode:** Fresh conversation after `SP02` on `feature/stello-7.0`.
- **Phase Gate:** **Gate M7** - held-out work and risk, then better decisions at the same clock.

---

## Role & Mission

Execute **only Phase 3: Search** of the [second-pass plan](../../Plans/making-stello-7-0-second-pass-plan.md#phase-3-search). Test the **three** ranked hypotheses, not the old eight-item sweep. A deeper reported search, lower node count or improved fit is not a strength result. Keep the accepted evaluator, scheduler, solver, time policy and book fixed.

The planner defines the experiments and reviews search semantics, family provenance, blinded labels and paired statistics before deciding what to keep. The executor implements each isolated switch, runs the tests and matches, and reports the evidence. Keep holdout outcomes out of tuning; no concurrent builds, benchmarks or shared-file edits.

## 1. Mandatory Onboarding & Control

1. First read the newest root `Content and state of the Stello project as of YYYY.MM.DD.md`. Read `Plans/making-stello-7-0-findings.md` (first-pass Search, Phase 5.1 controls, `SP01` and `SP02`), `Plans/making-stello-7-0-plan.md` working rules and [the runbook](README.md) Sections 2-4.
2. Read `Plans/making-stello-7-0-second-pass-plan.md` Phase 3 in full: review table, crossover, MPC audit, exclusions, handoffs and Gate M7. Inspect `Stello.Cpp/src/search/` (`engine.cpp`, `engine_impl.hpp`, `table.*`, `ordering.cpp`, `ybwc_impl.hpp`), `Stello.Net/tools/Stello.Trainer/` and `Plans/benchmark-results/p51_mpc_check_s16_k50mh.md`.
3. Verify `SP02` completion, the actual accepted revision and hashes. Check `stello-eval.bin` and `stello_engine_v7_p51.dll` sizes and full SHA-256 against Phase 5.1 findings and the clean `2394e65` anchor. Recover the exact freeze or stop if unverifiable. Carry accepted second-pass work on both sides. If the ignored Tier 2 file is absent, use a byte-preserving copy of the `e16102f` evaluator blob in ignored storage and verify its published hash; never replace the tracked P5.1 file.

## 2. Freeze the Evidence Before Testing

- **Data:** Require populated `Split.Mpc` and explicit `--split mpc` for MPC sampling; auto-selection can fall back to `Split.Test`. Recover ply-8 D4 families from game transcripts/manifests, not later 17-byte samples. Group before augmentation, remove duplicates and overlaps, exclude previously exposed panels and tail samples. Lock disjoint calibration, holdout and unused confirmation families. Stop if provenance is insufficient. Never tune, select or stop on `Split.Test`.
- **Crossover:** For each candidate use one current switchable build for `{Tier 2, P5.1} x {A, B}`. Start with 32 distinct calibration families at 36-48e, 1t d18 and 500 ms, then a bounded deeper sample. Use identical explicit `eval=` paths per model, separate engines/tables, identical prefixes, limits and masks. Check file A/A parity and noise including concurrent 1t games, then file vs identical embedded bytes on the same source. Alternate arm and model-block order. Compare paired `B-A` per model and the difference of those deltas with family-clustered uncertainty. **Only P5.1 can promote.**
- **MPC audit for 1 and 3:** Freeze sample limits, noise bands and rejection criteria. After pass/TT exits sample both directions, static rejects, attempts, failures and cuts, including live depths beyond d12/d15. Record inclusion probabilities, window, `D=look+1`, intended `S`, actual answering horizon and source, occupied discs, parity, static distance, level before entry, worker and iteration. Separate direct, nested and end-verifier traffic.
- Independently label the **same node and window at D**, MPC off, cold TT and response state, no deeper shortcut. Wrong high: `V_D < beta`; wrong low: `V_D > alpha`. Use full windows for severity, not fail-soft bounds as point estimates. Keep unresolved/censored labels visible, never correct by default. Weight back to live opportunities; report errors per opportunity and cut, downstream reversals and work. Require less whole-search work at matched risk or lower risk at matched work, without worse consequential misses.

## 3. Experiments in Order

Use one temporary `SearchOptions` / `opt=` switch at a time against the immediate accepted predecessor. Measure the stated population before changing it. Do not reopen rejected bundles, global TT policy, deep mobility tuning, voting or clock rules.

### 1. Check which horizon actually verifies a high cutoff

Join the caller and same-board verifier TT lookups, including looks 0/1. With `S=((D/2)&~1)+(D&1)`, an opposite-parity `H=D-1` entry can miss at D yet answer at S. Separate previous iteration, helper and retained-turn sources. Replay actual S searches; stop if rare, repairs do not outweigh new errors or extra work costs the next useful iteration.

Only on **ordinary outer null-window high verification**, treat a cut-granting selective `H=D-1` hit as a legal move hint at that verifier entry only. Keep descendants, all other reads and margins intact. Resolve `SP02`'s lead: at parent alpha A a child high can dismiss a challenger; a low can buy confirmation. Match serial and wave scouts to actual **old-alpha** confirmations, including re-probes. Separate `wide < scout`, `wide <= A` and Stop. Blind-check both choices before and after voting, including dismissed moves.

### 2. Retry static ordering at four plies, not at every shallow node

Measure `look == 3` survivors after TT/hash and MPC by window and level. Include cutoff rank, work before cutoff, exhausted siblings, ordering cost and PVS retries. Replay hidden siblings from identical state. Stop if saved sorting cannot pay for extra visits. Only at **unit-window `look == 3`** in ordinary midgame and its verifiers, try legal hash first then existing five masks in bit order. Preserve response recording, passes, extensions, stores, fail-soft witnesses and wide paths. Require real wall savings with MPC off/on at equal horizons and no held-out decision loss.

### 3. Isolate the near-low margin at the last nested verification

Trace ordinary null-window **D3, entry level 1, `100 <= alpha-static0 < 400` centidiscs**. Separate TT answers from executed probes. Check both D3 and the outer horizon: an inner low can support an outer low or defeat an outer high. Follow signs through passes and placements. Stop on sparse, cancelling, non-propagating or TT-explained errors.

Only there test `ceil(1.20 * shipped_error)` for **low** verification. Keep `error0`, high/far and outer margins, S and all end-MPC paths fixed. Charge extra failed probes and downstream confirmations. Require lower propagated error at matched whole-search work and improved timed choices.

## 4. Gate M7

- Strip probes. Idle, staged equal `clang-release`, same tier, P5.1, `hash-bits=19`, `book=off`, warm-up and cold resets. Measure A/A then repeated A/B and B/A whole passes (`--passes 1`), medians, paired spread and tails. At 1t then 8t use deep24 d16/18/20/22, hold36 (other 12 games, not disjoint from mid100), odd-empty White parity24, mid-d16, handover d12 and both FFO sets. Recover parity24 IDs or freeze a separately named non-overlapping panel before seeing results. Include `selective=off` d12 and sampled deeper controls, plus retained-turn replays.
- Capture complete unique IDs, move, score, kind, depth, nodes and evaluations directly. Separate recursive, ordering, verification, retry and unfinished work. Log completed ordinary depth separately from attempts, partial witnesses, helper vote, timed stages 1/2/4, first WLD and Exact. `MidgameDepth` mixes heuristic results. Measure exact disc loss, best and solved rates at 200/1,000 ms on all 300 `midgame-exact.txt` roots. Earlier deeper preferences are proxies only.
- Check same-horizon nonselective scout bounds and supporting moves, `only_moves`, ties, passes and wipeouts. Protect units, terminal and +/-32000 guards, level 0/1/2 restoration and split inheritance. Inject Stop/Move Now and Cancel at serial/wave scout and wide confirmation. Preserve completed highs only on Stop, no move on Cancel. Keep handover deadlines, WLD precedence, solver retry guards and certified reuse. Require exact margins and optimal allowed moves on FFO, random and pass-heavy solves.
- Play reversed colours on `starts-v6.txt` at 500 ms, 587 pairs / 1,174 games, 1t `--workers 8` then 8t `--workers 1`. Require lower paired 95% **game-score** bound >50% for strength; confirm both at 2 s, 600 games (`--max-starts 300`). Report game W/D/L, score/CI, Elo/CI and LOS separately from pair-disc sums. For game-clock effects include 15/30 s per game, elapsed, overruns and flag-adjusted results.

## 5. Runs & Handoff to SP04

Check CPU/GPU idle, announce each run, serialize jobs and preserve `.games.jsonl` for `--resume`. Up to 24 h is autonomous; above 24 h ask first with numbered estimates. In each final visible waiting reply include the previous result and duration plus the next purpose, actual start, estimate and local finish.

Revert losers, strip switches and recheck the clean combination. Keep the control if none passes. **Only after acceptance** update affected `stello-v3-signatures.txt` rows with a header note. Verify retained TT and deterministic Portable/V3/V4 and WASM ST/MT1 parity within each build, all five presets, sanitizers, .NET suites, WASM ST/MT, zero warnings and `zmm = 0`.

Append **Second pass SP03** to `Plans/making-stello-7-0-findings.md` with hashes, panels, risk/work, crossover, match decisions and fixture changes. Pass separate end-MPC level-1 horizon evidence and stage-4 ordering effects on WLD admission, Exact retries and proof time to `SP04`. Update the dated snapshot, commit intended files, run `git fsck --no-dangling` and ask before pushing. Stop at [SP04 - Second Pass Endgame.md](SP04%20-%20Second%20Pass%20Endgame.md); do not advance a blocked gate.
