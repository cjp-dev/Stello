# Stello 7.0 Prompt SP05 - Second Pass, Phase 5: Linear Evaluation Super-Minimaxing

- **Recommended Agent:** Google Antigravity **Orchestrator**. Planner: **Neon** (`Extra High`); executor: **Neon** (`High`).
- **Session Mode:** Fresh conversation after `SP04` on `feature/stello-7.0`.
- **Phase Gate:** **Gate E7 (SP05 linear evaluation)** - better exact decisions and a fresh, family-separated 500 ms head-to-head, with 2 s, 8t and Edax checks.

---

## Role & Mission

Execute **only Phase 5: evaluation super-minimaxing linear patterns** of the [second-pass plan](../../Plans/making-stello-7-0-second-pass-plan.md#phase-5-evaluation-super-minimaxing-linear-patterns). Improve the adopted `p51-s16-t3pure-k50mh` on the accepted second-pass search. Find out whether better targets, training or pattern allocation improve actual moves before spending a week generating more of the same rows. **Keeping the incumbent is a valid result.** Do not start NNUE, change search or rebuild the book.

The planner locks the panels, outcome measures, budget and stop rules, reviews each comparison and authorizes the next stage only on evidence. The executor implements the missing safeguards, produces one reproducible experiment at a time and reports the results. Work in sequence, not as parallel jobs. Keep sealed outcomes out of development.

## 1. Mandatory Onboarding & Control

1. First read the newest root `Content and state of the Stello project as of YYYY.MM.DD.md`. Then read [the linear evaluation review](../../Plans/Stello%207%20Linear%20Evaluation%20Super-Minimaxing.md), [first-pass findings](../../Plans/making-stello-7-0-findings.md#L573) and all `SP01`-`SP04` handoffs, the [original working rules and Phase 5 item 1](../../Plans/making-stello-7-0-plan.md), and [the runbook](README.md) Sections 2-4.
2. Read **all** of [second-pass Phase 5](../../Plans/making-stello-7-0-second-pass-plan.md#phase-5-evaluation-super-minimaxing-linear-patterns), including the data ladder, exclusions and seven gate checks. For SP05 the fresh panel replaces `starts-v6.txt` as primary. The previous 49.2% was the lower bound, not the score. The owner requested the Edax follow-up; this time lock those comparisons in advance.
3. Require a completed `SP04`. Verify the [P5.1 model and frozen DLL](../../Plans/making-stello-7-0-findings.md#L581) by full SHA-256 and size against clean `2394e65`. Recover the exact freeze or stop if unverifiable. Record the actual accepted revision and staged DLL. **A = that accepted search + unchanged P5.1 weights**; Tier 2 is diagnostic only. Never overwrite the freeze or tracked model while experimenting.
4. Inspect `Stello.Net/tools/Stello.Trainer/` (conversion, generation, labels, training, validation, rounding, regret and MPC), `Stello.Benchmark` match/report/journal, `Stello.Engine` evaluation, `Stello.Cpp/src/{eval,ffi,search}` and affected tests. Confirm current CLI limits, defaults, file identities and disk/RAM headroom on the execution machine.

## 2. First Deliverable: Feasibility and Audit

Before a long run, present an inventory, missing evidence, eligible family counts, planned panels and sample sizes, pilot cost and stop criteria. Resolve these before trusting any training comparison:

- Recover game IDs and ply-8 side-relative D4 keys from transcripts/manifests **before augmentation**, never by hashing later 17/24-byte rows. Keep children, passes, transpositions, colour twins and repeats together. Disable book/start seeds. Separate training, tuning, MPC fit/audit, sealed quality, primary and confirmation play, and distinct unused `SP06` and `05b` reserves. Prove both models' exposure; do not borrow Test, Mpc or the 106 old match families to make up numbers. Stop and ask if the required separation or precision cannot be established.
- Reconcile **16,607,031 inventoried vs 16,606,997 checked**. Make missing/empty required inputs and incomplete coverage fail. Test missing slices, D4 collisions in secondary shards and sibling groups, and deterministic resume. Run `verify-split-v6 --check-mpc on --strict on` with explicit source and corpus paths for each pool and verify the actual blended rows with `--exclude-splits test,mpc`. No silent legacy fallback.
- Score all tied top predictions without using exact-file order. Test shuffled moves, passes, forced placements, signs and terminal scores against a small exhaustive reference. Audit **stored** labels, not just new searches, against independent exact solves and heuristic comparisons. Keep heuristic preferences, bounds, timeouts and exact truth separate.
- Freeze the fresh panel, primary statistic, worker settings, practical regression limits and stopping rule. Retain distinct hashes for model, DLL, inputs, family list and ordered starts. Use immutable output names and stable per-game seeds, not process-randomized hashes or worker completion order.

## 3. Experiments in Order

### 1. Improve decisions with existing data

Trace actual leaf, ordering and MPC use in development games by occupied discs, parity, source and error severity. Do not infer leaf stages from average match depth. Establish `R`, a reproducible same-data control with the documented 1:4:8 background/flagship/deeper blend, `stello16`, Format v4, 60 stages, `u=16`, sibling weight 1 and `k=50` multi-hop. Record any deviation from A; use `R` for attribution and A for promotion.

Change one factor at a time: reliable near-best sibling pairs at constant parent weight, source/depth reliability at constant scalar mass, then same-parity support and integer rounding. Keep calibration and large errors visible. Do not reuse partial Adam reset or slot-count pair normalization without correcting and testing them. Rank **quantized** models on Validation, not Test or a lucky short match.

### 2. Compare better labels with more boards

Run `bench-gen` on Train and time a real small shard. Start with about 1,000 roots per selected slice: same-board d16 vs d18, then d20 where reachable, deeper complete sibling groups separately, and 21 -> 22 empty exact labels before sampling 23/24e. Respect the `empties - 9` cap. Check teacher stability and timeouts.

Hold labels and exploration fixed for matched 10k-game depth-8 vs depth-10 self-play batches; try 12/14 or sampled longer timed **training-only** trajectories only if they fix a measured coverage problem. Compare uniform vs targeted data at equal rows and equal cost. Never mine match or holdout games.

For a useful source only, try **up to** 250k -> 1M -> 4M -> 16M usable labels cumulatively, then at most double per decision. Measure incremental d3 exact regret with family intervals on fixed validation roots, d5 and tail cost, calibration, useful rows/hour, storage and remaining ETA. Follow the plan's minimum gain and one-replication rule. **Stop on saturation, unresolved noise or poor return.** A week or more is available if justified; it is not a target.

### 3. Reconsider patterns only on residual evidence

Correct the 137-slot prior offset before retesting potential mobility and own discs. Compare each `stello17` substitution separately against `stello16` on identical rows; protect late corner tactics. Try extra patterns as out-of-fold training targets first. Stay within 64 live slots, safe packed sums and the desktop/WASM budgets. No unmeasured runtime feature, incompatible phase splice or large parameter sweep.

## 4. Gate E7 - One Locked Challenger

- **Quality:** Remove each winning change in turn, recheck the combination and freeze one B. Require better d3 exact regret and calibration on sealed families and protect d5 and costly misses. Report fixed-placement d1/2/3/5, actual chosen moves, timed loss, MAE/RMSE, bias and saturation. Report earlier Test and exact panels separately after lock; never tune from them.
- **Risk:** Before timed competition run `mpc` and `mpc-end` per actual model hash with `--model`, explicit data and populated `--split mpc`. Check absolute tails and the SP03/SP04 live directional false-cut, severity and reversal audits. Do not transfer a fit between models or credit a pruning change to weights.
- **Cost and parity:** Stage the same `clang-release` search for both files, separate TT state, shared immutable weights. Verify file/embedded and concurrent A/A nulls. Strip counters, alternate whole A/B and B/A passes. Follow all Phase 5 benchmarks including independent roots, both FFO sets, retained turns and WASM init, memory, transfer and move time. Report per-root concentration including 42e and #48. Require numerical managed/native agreement, within-model seven-field cross-tier parity, exact margins and optimal allowed moves.
- **Primary:** Explicit `--starts` on the locked fresh family panel; reversed colours at **500 ms 1t `--workers 8`**, `hash-bits=19`, `book=off`, both sides `engine=stello,eval=<verified file>`. Size once from a separate pilot (about 5,100 independent pairs for +6 Elo at the previous SD, not a quota). Cluster by family. Require the lower two-sided 95% **game-score** bound >50%. No optional extensions or substituting the old panel.
- **Checks:** On the separate 587-start panel play 500 ms 8t `--workers 1`, then the fixed 300-pair subset at 2 s 1t/8t. Interleave **both** A and B vs Edax AVX 4.5.7 (`hash-bits=21`, book off) at 500 ms 1t/8t and 2 s 1t as planned. Compare paired new-minus-old results, not just B vs Edax. Keep the 587 historical `starts-v6` checks separate. Report W/D/L, score and Elo intervals, LOS, discs/game, NPS, elapsed and pair-disc separately. Require confirmation and no material regression. **Any exception requires explicit owner approval**, not a new pooled endpoint.

## 5. Runs & Handoff to SP06

Check CPU/GPU idle, announce runs, serialize jobs, checkpoint safely and preserve `.games.jsonl` for verified `--resume`. Up to 24 h is autonomous; above 24 h present numbered estimates and wait for explicit approval. Never split a long job to evade approval. In every final visible waiting reply give the previous result and actual duration, then the next purpose, actual start, estimated duration and local finish.

Revert losers, remove switches and recheck the clean result. Only on acceptance update tracked weights and affected parity fixtures/signatures with a header note. Verify all 105 cases on Portable/V3/V4 and WASM ST/MT1, all five presets, sanitizers, .NET suites and WASM ST/MT, zero warnings and `zmm = 0`. Preserve Tier 2, P5.1 and the accepted entry build.

Append **Second pass SP05** to `Plans/making-stello-7-0-findings.md`: controls, manifests, pipeline fixes, learning curves, stopped experiments, paired evidence, gate decision and accepted hashes. Save `sp05_` reports, not raw data or ignored binaries. Update the dated snapshot, commit intended files, run `git fsck --no-dangling` and ask before pushing. Hand off the accepted search and linear incumbent to [06 - Phase 6 Opening Book.md](06%20-%20Phase%206%20Opening%20Book.md) for Stello 7.0, and preserve the clean `17.43M` corpus, equal-data recipe, and untouched reserves for [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md). Stop here; do not advance a blocked gate.
