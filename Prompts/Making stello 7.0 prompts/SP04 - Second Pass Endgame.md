# Stello 7.0 Prompt SP04 - Second Pass, Phase 4: Endgame

- **Recommended Agent:** Google Antigravity only. **Single Agent: Carbon** (`High`).
- **Session Mode:** Fresh conversation after `SP03` on `feature/stello-7.0`.
- **Phase Gate:** **Gate EG7** - sound proofs, cold whole solves, retained-turn work and equal-clock play.

---

## Role & Mission

Execute **only Phase 4: Endgame** of the [second-pass plan](../../Plans/making-stello-7-0-second-pass-plan.md#phase-4-endgame). Follow each bound from producer to consumer and legal move witness. A `SEL_EXACT` tag can describe a **one-sided** proof, not necessarily an exact score. A faster solve does not establish stronger play. Keep those decisions separate and freeze the accepted search for `SP05`.

## 1. Mandatory Onboarding & Control

1. First read the newest root `Content and state of the Stello project as of YYYY.MM.DD.md`. Read `Plans/making-stello-7-0-findings.md` (first-pass Endgame, Phase 5.1 and `SP01`-`SP03`), the original `Plans/making-stello-7-0-plan.md` working rules and [the runbook](README.md) Sections 2-4.
2. Read `Plans/making-stello-7-0-second-pass-plan.md` Phase 4 in full, including all eight Gate EG7 checks, exclusions and incoming leads. Inspect `Stello.Cpp/src/endgame/` (`search_impl.hpp`, `local.hpp`, `last_impl.hpp`), `Stello.Cpp/src/search/` (`engine_impl.hpp`, `table.*`, `ybwc_impl.hpp`, `time.hpp`) and `Stello.Cpp/tests/search_tests.cpp`.
3. Verify `SP03` completion, the accepted revision and hashes. Check `stello-eval.bin` and `stello_engine_v7_p51.dll` sizes and full SHA-256 against Phase 5.1 findings and clean `2394e65`. Recover the exact freeze or stop if unverifiable. Include all accepted intervening changes on both sides. No training, model, book or midgame policy changes.
4. For evaluator-dependent trials use `SP03`'s `{Tier 2, P5.1} x {A, B}` crossover on endgame roots: one switchable build, explicit verified files, shared immutable weights, separate states, file/embedded nulls, identical limits and reset/replay policy. Compare within-model paired deltas and their difference on independent games. **Only P5.1 can promote.**

## 2. Establish the Proof Tests & Resolve Handoffs

- **Prove fixture reachability first.** Fresh `store_bounds_at_root` calls with `alpha == beta == score` set neither bound. Use `store_at_root` with explicit `Bound::Upper` or `Bound::Lower`, assert readback and include a positive control. Vary one guard at a time: both signs, looser/contradictory bounds, selective hits, missing hints, eviction, stale generations, pass vs post-pass. Independently check every claimed interval, not just the final score.
- **SP01/SP02:** Attribute private overwrites and shared ETC use to producing stage, worker and displaced work. Separately force singleton/no-helper wave fallbacks. Count actual returned-move disagreements, completed contradictions and exact regret for timed selective, scratch Solve preparation, WLD and post-WLD Exact. Distinguish serial `-alpha` from wave `-max(alpha,probe)` confirmation. No policy change from a source path alone; no proof from a scout.
- **SP03:** Separate end-MPC's level-1 midgame verifier and nested calls from ordinary probes. Record the actual answering horizon, Black-relative tag, producer, side, pass and TT hit vs executed search. Include colour-swapped twins in the same family. Follow effects through stage 4, WLD admission, retries and proof time. Do not retune tags or margins.

## 3. Experiments in Order

Apply each first counter and stop condition before implementing. Use one temporary `SearchOptions` / `opt=` switch against the immediate accepted predecessor. Leave screened-out floor, ordering, stage and aspiration sweeps closed.

### 1. Publish the 14-empty null bound when the statistical probe did not decide it

Shadow existing 14e stores until newly useful later entry or **15-to-14 ETC** reads. Replay with the bound withheld, charging lost reuse and replacement effects. Stop on any provenance counterexample or negligible net saving.

Only at the **normal completed exit** of selective `end_deep` NWS at exactly 14e, test writing the fresh one-sided bound as `SEL_EXACT` instead of stage-tagged. No extra write. A high needs one witness, a low coverage of every allowed move; verify certified 13e entries and child ETC. Distinguish declined vs taken MPC, selective TT cutoff, pass, abort, wide narrowing and 15e selective ancestors. Never promote those paths, old entries or a weaker merged side. Keep ordinary/selective local cutoffs at 13e/9e.

### 2. Skip the scheduled third preparation only on agreement at 26-29 empties

Trace ordering warm-up, stage moves, estimates, costs, certified warming and retries. Only for unrestricted multi-move `Solve` at **26-29e** where stages 1 and 2 completed with the **same move and identical interior score**, test omitting scheduled stage 3. Use stage 2's order and seed, scratch best and normal stage reset; preserve the proof driver. Do not add a stage at 23-25e or change timed 1/2/4.

Compare `time(3) + proof_after_3` with `proof_after_2` from the same prefix, then cold. Include independent odd/even 26-29e games, ties and draws. Stop if rare or lost warming, changed splits and extra retries absorb the saving. No decision on #55 alone.

### 3. Stop scoring replies that cannot change the first null-window move

Measure real cutoff rank, exhaustion, deferred suffixes and repeated prefixes. Only in nonselective `end_deep` at **16-31e**, no searched hash move and at least two undone, use the running maximum `v` of negated reply evaluations. For non-pass children, `17*w + 32*v >= best fully scored earlier penalty` cannot beat the earlier leader under strict selection. Defer only the remaining reply scoring; finish pass children normally.

Search the unchanged leader. If it fails to cut, rescore every marked child from scratch in the original ordering window **before** further selection or splitting. Never prune a move or publish a partial key. Stop on a changed leader/tail order or if rescans, branches and split delay erase whole-proof savings.

### 4. Look past a forced pass for a missing warm witness

Classify actual two-engine retained-turn misses first. Stop if post-pass entries rarely survive or gains exist only on one fixture or same-root repeats. Preserve the existing unrestricted 8e+ root checks and legal hint. Only when that move forces the opponent to pass **and the mover can play again**, ignore the pre-pass entry and probe the swapped board once.

The post-pass board has `e-1` empties and the **root side** to move. Require its lower `L == U`, the root upper, **not** upper `-U`. Check both boards, endgame tags, generation, sufficient depths, `SEL_EXACT`, consistent intervals and finite even equality. Fall back to normal search for double pass, conflict or missing evidence. No sibling sweep, age change or speculative search.

## 4. Gate EG7

- **Truth:** Verify exact margins **and optimal allowed moves** on FFO #40-49 and #50-59 (allow labelled ties), 500 random 14-24e, 300 random-pass and 1,000 random-low roots. For unlabelled sets independently solve root and chosen child cold/nonselective; use exhaustive minimax at low empties. Cover both sides, early double pass, draws, +/-64, stability, restricted `only_moves`, empty intersections and forced roots. Explicit masks bypass reuse and exit store; FixedDepth bypasses reuse.
- **Interruptions:** Inject deadline, Move Now, Cancel and callback failure in cold/retained serial and parallel preparation, WLD, scouts, wide confirmation, wave drain and each retry. Cancel returns no move. Preserve independently proven WLD on stopped Exact, fail-low move/order, `max_skipped_hi`, `proven_lower`, `dom_hi`, capped `root_hi + 1`, stage/level restoration and mixed verification. Never promote a selective, incomplete or scout-only result. Preserve the plan's seeded Exact windows, retry schedule, original deadlines and game-clock admission/caps; do not apply game predictors to `TimePerMove`.
- **End-MPC risk:** Require populated `Split.Mpc` with `--split mpc`. Recover ply-8 D4 families from transcripts/manifests, not 17-byte rows. Exclude prior panels and overlaps, lock disjoint calibration and unseen holdout families before symmetry, never use `Split.Test`. Sample both arms' rejects, attempts, failures and cuts by actual window, stage, empties including >26, parity, distance and direction. Label independently to terminal: wrong high `V < beta`, wrong low `V > alpha`. Weight by exposure; report errors per opportunity/cut, severity, reversals, costs and censored labels. Stop on inadequate provenance, sparse evidence or worse consequential errors.
- **Time:** Strip probes. Idle, equal staged `clang-release`, same tier, `hash-bits=19`, `book=off`, warm-up and cold resets. Repeat A/A then A/B and B/A whole passes (`--passes 1`). Capture complete unique IDs, move, score, kind, depth, nodes and evaluations directly. Report median time, tails, preparation, retries, proof, NPS, scaling and inflation at 1t/8t/16t; check 15t and warmed WASM ST/MT1/MT4. Separately replay successive turns with one retained engine per side, deviations, passes and interrupted follow-ups. Include failed probes in cost per game and per eligible miss.
- **Play:** Measure first proven solve and unsolved games, WLD vs Exact and move loss at 200/1,000 ms. For timed effects reverse colours on `starts-v6.txt`, 500 ms, 1,174 games, then 2 s, 600 games (`--max-starts 300`), each at 1t/8t (`--workers 8`/`1`). Require lower paired 95% **game-score** bound >50% for strength, confirmed at 2 s. Separate game W/D/L, Elo/CI and LOS from pair-disc sums. Include 15/30 s per game, elapsed, overruns and flag-adjusted results where relevant.

## 5. Runs & Handoff to SP05

Check CPU/GPU idle, announce each run, serialize jobs and preserve `.games.jsonl` for `--resume`. Up to 24 h is autonomous; above 24 h ask first with numbered estimates. In each final visible waiting reply report the previous result and duration plus the next purpose, actual start, estimate and local finish.

Revert losers, remove switches and retest the clean combination against phase entry, especially **1 x 2**: skipping a stage may remove the producer of a useful bound. Keep only repeatable net gains without regressions; keeping none is valid. Only after acceptance update affected `stello-v3-signatures.txt` rows with a header note. Verify deterministic `1t` parity within each build across Portable/V3/V4 and WASM ST/MT1, all five presets, sanitizers, .NET suites, WASM ST/MT, zero warnings and `zmm = 0`.

Append **Second pass SP04** to `Plans/making-stello-7-0-findings.md` with proof evidence, per-item decisions, separate cold/warm/play results and the final accepted search revision, DLL and model hashes. Preserve the original Phase 5.1 freeze and Tier 2 control. Update the dated snapshot, commit intended files, run `git fsck --no-dangling` and ask before pushing. Hand off that same accepted search, exposed family IDs and end-MPC audit to [SP05 - Second Pass Linear Evaluation Super-Minimaxing.md](SP05%20-%20Second%20Pass%20Linear%20Evaluation%20Super-Minimaxing.md). Stop here; do not start training or advance a blocked gate.
