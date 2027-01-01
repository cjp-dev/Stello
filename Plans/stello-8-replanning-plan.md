# Replanning Stello 8: an investigation that ends in plans and prompts

**Which changes should come before, between and after evaluator experiments?** A faster solver might make better training data affordable without improving timed play. A better evaluator might change which search and threading optimizations pay off. Find out where each argument holds before deciding whether Stello 8 needs one plan or several.

This is an **investigation plan**, not a development roadmap. Start only when the owner requests it, using the [investigation runbook and fresh-chat starters](../Prompts/Replanning%20Stello%208.0/README.md). The eventual outputs are a cited findings and decisions record, new Stello 8 plan(s), matching execution prompts and an independent review. Stop before implementing them.

## Scope

- Reconsider the [8.0 plan](making-stello-8-0-plan.md) and [9.0 outline](making-stello-9-0-plan.md) **by idea, not by release number**. Ignore their Decisions sections and the same decisions repeated elsewhere, including in the [review](making-stello-8-0-plan-review.md) and [old execution prompts](../Prompts/Making%20stello%208.0%20prompts/README.md). Retain evidence, useful controls and warnings. Do not inherit the release split, phase order, mandatory up-front campaigns, permanent search freeze, numeric gates, reserve assignments or platform choices.
- Test the owner's preferred hypothesis: **try a factorization machine (FM) first, then NNUE, with a possible train, improve and grow cycle for each**. Use linear evaluation as incumbent and matched control, not an automatic optimization phase. Investigate what would justify a different order, including an earlier compact neural correction or earlier engine work.
- **No book development**, refresh, expansion or play-time features. Keep books off and exclude book and match starts from new training seeds. No UI or server feature work. Include platform constraints where they affect the engine.
- Distinguish stronger play, faster exact proofs and cheaper useful labels. Evidence for one is not a claim about the others. No design, experiment budget or release is approved by this document.

## Run map

Each row is a fresh conversation, not a release or an implementation phase. Only the prerequisites in the middle column are binding.

| Step | Requires | Handoff |
|---|---|---|
| [R00 Reset and baselines](#r00-reset-and-baselines) | Explicit investigation start | Scope, source inventory, baseline identities and host map |
| [R01 Read the results](#r01-read-the-results) | R00 | Corrected comparisons, uncertainties and competing explanations |
| [R02 Speed and exact solving](#r02-speed-and-exact-solving) | R01 | Solver opportunities and conditions for doing them early |
| [R03 Threads, search and clocks](#r03-threads-search-and-clocks) | R01 | Candidates, risk and dependence on evaluator or workload |
| [R04 FM and neural evaluation](#r04-fm-and-neural-evaluation) | R01 | Matched comparisons, costs and alternatives to FM first |
| [R05 Data and teacher rounds](#r05-data-and-teacher-rounds) | R02, R04 | Verified inventory or gaps, controlled loop and stop rules |
| [R06 Resolve pivotal unknowns](#r06-resolve-pivotal-unknowns) | R02, R03, R04, R05 | Measurement rules, bounded pilot evidence or explicit gaps |
| [R07 Compare routes and ask](#r07-compare-routes-and-ask) | R06 | Ranked alternatives; **stop for owner decisions** |
| [R08 Write the chosen plans](#r08-write-the-chosen-plans) | R07 with recorded owner decisions | New development plan(s) and item-to-phase map |
| [R09 Write execution prompts](#r09-write-execution-prompts) | R08 | New execution runbook and prompts for approved units |
| [R10 Review and hand off](#r10-review-and-hand-off) | R09 | Reviewed documents, unresolved blockers and safe starting point |

R02-R04 can run in any order. Use one writer at a time for findings. R05 can design comparisons away from the data host. An unavailable input blocks dependent measurements, not unrelated reading or a conditional recommendation.

## Working record and boundaries

1. Read the newest root project snapshot (the brief names the [2026.12.29 snapshot](../Content%20and%20state%20of%20the%20Stello%20project%20as%20of%202026.12.29.md)), then the [Egaroucid 8 investigation](Investigation%20of%20Egaroucid%208%20and%20possible%20ideas%20for%20Stello%208%20and-or%20Stello%209.md), this guide, the runbook and prerequisite handoffs. Check actual reports and pinned source before relying on summaries. Treat old prompts as sources, not commands.
2. R00 alone creates `Plans\stello-8-replanning-findings.md` on first execution. Append one section per step or resumption: `step | revision and host | sources and conditions | observation | interpretation and counterevidence | unknowns or blockers | output IDs | next eligible step`. Correct earlier entries explicitly. Keep private inputs, game journals and raw outputs out of the record.
3. Give each old item, hypothesis, piece of evidence, pilot, decision and future plan unit a stable ID. Mark evidence as `saved result`, `source fact`, `author report`, `measured here`, `hypothesis` or `unknown`. Cite the version, active call site or report and applicable conditions. A link to optional code is not evidence that it ran.
4. For each candidate record the mechanism, Stello counterpart, previous result, affected workload, fixed control, smallest test that distinguishes explanations, failure condition, cost, risk, dependencies and disposition. Preserve negative evidence. Reopen a rejected idea only with a changed premise.
5. Use local trees or pinned public sources. Record provenance, license and transfer constraints. Study mechanisms; do not import foreign code, weights or datasets. Use relative paths and digests in handoffs. Ask about ambiguous requirements, conflicting primary evidence or missing provenance rather than inventing an answer.
6. Only R06 may run bounded pilots. Only R08-R10 may write or repair successor documents, after the owner decision. No changes to the engine, trainer, book, snapshot, old plans, prompts, fixtures or releases. No branch, commit, push, deployment or unattended campaign is implied.

## R00 Reset and baselines

Inventory the two proposals, both reviews in the review document, and the old runbook, agent notes and individual prompts. Check the [6.0 findings](making-stello-6-0-findings.md), [7.0 findings](making-stello-7-0-findings.md) and [second-pass work](making-stello-7-0-second-pass-plan.md). Cover setup, both data campaigns, linear, FM, neural offline and runtime work, speed, threads, search, endgame, verification and release. Mark already shipped or reverted work, gaps and obsolete assumptions. Mark book items out of scope.

Keep three kinds of controls distinct:

| Control | What to pin | What it can answer |
|---|---|---|
| Historical 7.0 | Tag `v7.0` at `79a189a`. Phase 7 timed matches used DLL `5164318B...`; the final Clang release was `099A43DC...`; SP04 was `873B0280...`. | What was actually measured, not what a later rebuild would have done |
| Development | Pin current `main` at investigation start (`9b5d382` when this guide was written). Inventory changes since the tag. | What a new change must improve today |
| Later experimental build | Identify a compatible build reproducing the incumbent, then freeze the relevant settings for each comparison. | Which factor changed; repeat the control after a change to search, teacher, roles or calibration |

Record compiler, ISA, binary, weights, clock, pondering, search options, table bytes, actual page policy, hardware and workers. Never infer identity from a version string. Read the [game-clock results](game-clock-findings.md), [pondering results](stello-ggs-findings.md#pondering-2026-12-29), [current clock code](../Stello.Cpp/src/search/time.hpp) and [match parser](../Stello.Net/tools/Stello.Benchmark/MatchCommands.cs). Main changed the game-clock rule, added pondering and move traces, and retired older Egaroucid adapters. Check supported IDs rather than assuming `stello-v7` exists. Separate game clocks from move clocks and default to no pondering for comparisons. Use the [current docs index](../docs/README.md), not the old chapter renumbering instructions.

Map the **source checkout** and **owner's training machine** separately. The clean SP05 folders and manifests are on the latter, not in this checkout. Prepare an inventory request for R05; do not copy data, regenerate reserves or substitute legacy files. Carry back only permitted status, counts and digests.

## R01 Read the results

Reconstruct the [7.0 Phase 7 record](making-stello-7-0-findings.md) from the [saved match reports](benchmark-results/) (`match_p7_v7_vs_*` JSON and Markdown, including colour pairs) and [solver table](making-stello-7-0-findings.md#equal-hash-solver-comparison). Reconcile 38 timed matches, 18 level matches and 48 solver configurations, or document gaps. The [FFO files](benchmark-results/ffo_p7/) cover only part of that table. Distinguish published totals from independently reconstructed results.

Key each row by actual side, opponent build, clock, threads, starts, workers, memory policy, search mode and metric. Check games, pairs and points against W/D/L. Some snapshot rows group alternating thread counts incorrectly: Stello as side B scored [654/1,174 at 1t](benchmark-results/match_p7_v7_vs_egaroucid8_cpp_500ms_1t.md) and [467/1,174 at 8t](benchmark-results/match_p7_v7_vs_egaroucid8_cpp_500ms_8t.md) against Egaroucid 8 at the same clock. Never infer settings from row order.

These are checks on the inputs, **not a ranking of algorithms**. Positive game Elo favours Stello. The ratio is Stello seconds divided by opponent seconds on the recorded 32 MiB FFO 40-59 whole passes. Above one means the opponent finished sooner.

| Opponent | Stello game Elo at 500 ms/move, 1t / 8t | Solver ratio 1t / 8t / 16t | Question to investigate |
|---|---:|---:|---|
| Edax FM 4.6 | [-19](benchmark-results/match_p7_v7_vs_edax_fm_500ms_1t.md) / [-25](benchmark-results/match_p7_v7_vs_edax_fm_500ms_8t.md) | 0.49 / 0.61 / 0.66 | Could a small FM correction improve choices without giving up Stello's speed? |
| Egaroucid 8.0.0 | +40 / -72 | 0.85 / 0.83 / 0.95 | What explains the reversal across threads despite slower exact solves? |
| Kuroobi 0.1.0 | [-78](benchmark-results/match_p7_v7_vs_kuroobi_500ms_1t.md) / [-55](benchmark-results/match_p7_v7_vs_kuroobi_500ms_8t.md) | 1.59 / 1.68 / 1.71 | Which gaps involve evaluation, proof search or parallel work? |
| neural-reversi 6.4.0 | Not played; [-79](benchmark-results/match_p7_v7_vs_neural_reversi_2000ms_1t.md) / [-60](benchmark-results/match_p7_v7_vs_neural_reversi_2000ms_8t.md) at 2 s | 1.66 / 1.81 / 2.04 | Does the near-twofold gain at 16t apply to actual labeling jobs? |

- Check the shorter 2 s/8t subset, Kuroobi's different match hash and solve threshold, neural-reversi's whole-second limits and lack of nonselective levels, and Egaroucid's lazy leaves even with Multi-ProbCut (MPC) off. The old Egaroucid hash was not byte-matched. Check [benchmark runner discovery](../Stello.Net/tools/Stello.Benchmark/EgaroucidCppMatchPlayer.cs) and [trainer cross-check paths](../Stello.Net/tools/Stello.Trainer/GenerateA1Command.cs) separately.
- Keep ordinary game score, pair-disc score, fixed levels, static error, move regret and proof speed separate. [Average heuristic depth and first solve](../Stello.Net/tools/Stello.Benchmark/MatchReport.cs) are not comparable proof milestones: [heuristic moves](../Stello.Net/Stello.Engine/BookMatch.cs) can include partial depths and selective passes, and [Edax](../Stello.Net/tools/Stello.Benchmark/EdaxMatchPlayer.cs) infers exactness differently. Node counts differ by engine.
- The [587 historical starts](../Stello.Net/tools/Stello.Benchmark/Data/starts-v6.txt) represent [106 ply-eight symmetry families](Stello%207%20Linear%20Evaluation%20Super-Minimaxing.md), not fresh confirmation. Use identical subsets; resample whole families with both colours, versions and repeated settings together. Report conditions separately.
- Contrast the games with the [Edax FM static study](Stello%207%20Edax%20FM%20Evaluation.md) (unrounded late-root regret 3.047 vs Stello 2.410 discs) and the Egaroucid study (lower static error vs its own base, mixed move ranking vs Stello). Neither the games nor those probes isolate an architecture's contribution.

## Reference work for R02-R04

Build one matrix for all four engines: R02 covers speed and solving, R03 parallelism and search, R04 evaluation and training. For each cell check the active version, settings, call sites, design notes, relevant tests and evidence against Stello. Explain gaps. Use [prior search experiments](Deep%20midgame%20search%20experiments%20worth%20revisiting.md), SP01-SP05 and the 9.0 rejected list. Look beyond these leads when a paper, another engine or an original combination addresses a measured gap.

| Local tree to pin | Entry points and questions |
|---|---|
| `edax-fm-reversi-master` | `src\eval.c`, `eval_fm_avx2.c`, `eval_fm_avx512.c`, search and endgame. Separate the linear prefix, interactions, symmetry, packing, rounding and ordering from differences with stock Edax and Edax AVX. |
| `Egaroucid-main` (8.0) | `src\engine` settings, NNUE, ordering policy, `multi_probcut.hpp`, `transposition_cutoff.hpp`, `midsearch_nws.hpp`, end search and clocks. Distinguish the residual, uncertainty head and lazy shortcut from optional features. |
| `kuroobi-main` | `docs` learning, evaluation and search; `src\solver.rs`, `order.rs`, `endnet.rs`, `nnue` and `crates\train`. Examine input distribution, orientation, sparse updates, parity, split policy and small ordering model. |
| `neural-reversi-main` | `crates\reversi-core\src` evaluation, search and ProbCut; `crates\datagen`, version notes and public trainer where relevant. Examine model roles, solver preparation, verification cost, memory pages and parallel strategy. |

## R02 Speed and exact solving

Separate same-tree speedups, changes to the exact proof tree and changes to selective preparation. Trace Stello's [endgame](../Stello.Cpp/src/endgame/search_impl.hpp), [last empties](../Stello.Cpp/src/endgame/last_impl.hpp) and [search](../Stello.Cpp/src/search/engine_impl.hpp). Compare move generation, local null-window tables, parity, forced replies, stability during child probes, aspiration, ordering effort and split costs. Large pages are already shipped. Require a new reason to retest them.

Distinguish cold solves from retained turns, small endings from FFO and one parallel solve from concurrent single-thread teachers. Specify how to check exact margins and optimal moves allowing ties, passes, restricted roots and proof provenance. SP04 made solves faster without establishing a playing-strength gain.

For each prospective schedule estimate the fraction `f` of the **whole pipeline** affected. If that part runs `s` times as fast, the fraction saved is `f * (1 - 1/s)`. Sum only disjoint savings. Use representative 20-23-empty jobs, not the FFO ratio as `s`. Account for contention, strict labels, self-play, siblings, writes, audits, training and revalidation. Show where savings outweigh implementation and rebaselining costs, and what missing observation would reverse the order. An independently valuable solver change need not delay FM.

## R03 Threads, search and clocks

- Trace [worker scheduling](../Stello.Cpp/src/search/ybwc_impl.hpp), Lazy SMP voting, [shared bounds](../Stello.Cpp/src/search/table.hpp), recursive MPC and solver handover. Separate waiting, extra nodes, memory pressure and physical versus logical cores. Examine predicted fail-low splits, helper use in small solves, ordering after a hash miss and abort safety.
- Compare tree-sampled margins, cheap uncertainty predictors and a learned head. Specify how to count opportunities including declined probes, false highs and lows, severity, root reversals and censored cases against independent cold truth. Separate selective risk from exact proofs.
- Contrast earlier endgame entry with stricter midgame repeats when the first selective stage cannot finish. Check table compatibility across selectivity changes. Control clock and pondering independently. Identify which results would need repeating after changes to evaluation cost, score distribution or worker contention.

## R04 FM and neural evaluation

Compare an FM residual, a compact linear-plus-neural correction and a pattern NNUE. Consider offline table distillation or a cheap ordering model where it addresses a specific bottleneck. For attribution use a clean linear fit with the same effective examples, targets, scalar and parent weights, training budget, seeds and search. For adoption compare with the actual incumbent. A residual on legacy A is a hybrid, not a matched clean fit. First hold tables fixed; separately cross old/new models and old/refitted tables.

Check small versus broad FM coverage, zero-factor parity, duplicate occurrences, orientation, quantization and overflow. For NNUE compare residual versus replacement, rebuilding versus updating features, table size, symmetry and role-specific use. Map the [managed level gap](../Stello.Net/tools/Stello.Benchmark/StdLevelMatchPlayer.cs), validation, [bounded leaves before raw skip](../Stello.Cpp/src/search/kernel.hpp), [sibling ordering and mid-MPC](../Stello.Cpp/src/search/engine_impl.hpp), [end-MPC and whole-disc ordering](../Stello.Cpp/src/endgame/search_impl.hpp), FFI and WASM. A heuristic lazy threshold is not a proven bound. Keep cached results isolated across incompatible roles and models.

Compare serialized quality, tie-neutral regret, severe misses, actual board stage and role at evaluation, cache traffic, startup, peak memory, worker contention and real browser cost. Specify the smallest result that would justify broadening a model, changing order or stopping a track.

## R05 Data and teacher rounds

The [SP05 findings](making-stello-7-0-findings.md) report 17.43M clean deep records **including validation and sibling children**. The roughly 10.7-fold density gap at 24-39 occupied discs does not establish the cause of the [development result of -14 Elo, interval -31 to +3](benchmark-results/match_sp05_dev200_A_vs_s2c2_k30mh.md). The 81.9% figure in the [residual audit](benchmark-results/sp05_audit_residuals.md) groups nodes by **root**, not by board evaluated. Investigate exposure by stage and role, supply shortages, caps and repeated parents before setting data targets.

### Inventory on the training machine

Request blind verification of the checksum list, original family partition, exposure history, background `sp05-bin-v7`, both `sp05-clean-r` tiers, `sp05-s2-c1`, `sp05-s2-c2`, reference models and sidecars against the [recorded inventory](making-stello-8-0-plan.md#local-training-data-inventory-this-pc--git-ignored). Return only status, digests and aggregate counts by stage, source, attained depth, unique training board, complete parent and pair mass after caps and exclusions. Distinguish known counts from estimates or missing measurements. No protected positions or outcomes. Missing or inconsistent assets block dependent work.

### Compare three investments at matched resources

Compare a fixed up-front corpus, incremental growth with a fixed teacher, and growth with a newly qualified teacher. Start from the verified core and determine the smallest useful addition generated by the current evaluator. Distinguish new positions, deeper labels for old boards, training-family disagreement examples and exploration. Keep a stable reference distribution and independent exact anchors.

Design the following loop for later experiments; **do not train or generate data in R05**:

1. Freeze corpus `D_i`, search `S_i`, trajectory policy `P_i` (which positions are reached) and teacher `T_i` (how positions are labeled). Save inputs, effective selection, binary, model, roles, tables, seeds, workers and shard identities.
2. Fit a quantized challenger and matched control on `D_i`. Judge a candidate teacher against stronger independent or exact anchors on development families, not against itself or by playing Elo alone.
3. Compare old and new teachers on identical boards and sibling sets. Separately compare policies using one fixed teacher. Match depth, stage/source mix, quotas and compute or describe the effect as combined. Keep nested slices for volume comparisons.
4. Add only audited new examples or explicit upgrades to an immutable `D_(i+1)`. Refit on that snapshot. Track fixed and rotating development families, rare states, coverage collapse, inherited errors, seed disagreement and overfitting. Keep the last good corpus and teacher for rollback.
5. Propose a useful gain per resource unit, replication rule and finite limits on rounds, samples, resources and consecutive flat rounds. Lock them before the first round. On weak evidence keep the prior teacher, do one prespecified distinguishing check or stop. Never spend a reserve per iteration.
6. Compare the FM outcome and NNUE entry on a common frozen slice before NNUE-driven rounds. Include FM failure, teacher-only improvement and a stronger but slower player. Neither promoting a player nor switching its labeling role implies the other.

### Feasibility and data safeguards

- [Self-play](../Stello.Net/tools/Stello.Trainer/GenerateA1Command.cs) uses one `--eval` for both play (hash bits 16) and labeling (`--hash-bits`). Changing it changes both factors. Identify a fixed-board comparison or missing tool; the teacher hash alone is not a full run identity. [Scalar best-row selection](../Stello.Net/tools/Stello.Trainer/TrainCommand.cs) ranks kind, depth and weight, not teacher recency. It does not deduplicate sibling parents. Specify whole-group replacement, ties and hard failure for conflicting exact labels.
- Keep the [transcript's ply-eight D4 key](../Stello.Net/tools/Stello.Trainer/ConvertCommand.cs) before a subsequent pass or augmentation, with [provenance](../Stello.Net/tools/Stello.Trainer/Provenance.cs) for every row and child. A later board hash cannot recover the family. Audit transpositions across rounds, nonempty coverage of every flat shard, background files and complete legal-child groups. Reject bounds, timeouts and incomplete results as truth. Require independent cold checks of [strict teacher labels](../Stello.Net/tools/Stello.Trainer/LabeledData.cs).
- Separate `TRAIN_CORE`, `VAL_EARLY_STOP`, exposed development and exposed-only calibration from confirmation. `Split.Mpc` mixes exposed and confirmation families. Verify `MPC_EXPOSED` membership and test row alignment: above the 500,000-row cap [sampling](../Stello.Net/tools/Stello.Trainer/TrainingData.cs) can skip indices while [MPC filtering](../Stello.Net/tools/Stello.Trainer/MpcCommand.cs) takes consecutive provenance entries. This risk does not prove past leakage.
- No [report](../Stello.Net/tools/Stello.Trainer/ReportCommand.cs) (reads Test) or implicit [eval-regret](../Stello.Net/tools/Stello.Trainer/RegretCommand.cs) inputs. Do not view or score SP05, SP06 or 05b reserves, `MPC_*_CONFIRM` or `TEST_SEALED` during the investigation. Dropping a track does not automatically reassign its reserves.

## R06 Resolve pivotal unknowns

Use source, arithmetic, reports and metadata first. If either result would lead to the same recommendation, skip the pilot. A justified no-pilot outcome is valid.

**Before running anything**, record a pilot ID, the choice it could change, smallest method, permitted inputs and exposure evidence, pinned controls and host, units, numeric sample and resource caps, seeds, repetition limit, stopping conditions, logs, cleanup and what positive, negative or inconclusive results mean. No cap means no run. Use a suitable idle host and one workload at a time.

Use existing tools within those bounds. **A disposable diagnostic needs explicit prior owner approval of the method and sample cap. Ask and wait.** Work outside live source, clean up only its scratch artifacts and retain no implementation. Declined, invalid or unavailable checks are not negative results. No features, scale training, production shards or large campaigns; those require separate authorization, not a series of small pilots.

Examples: estimate exact-label share on approved training samples, distinguish scaling from excess search on exposed suites, or bound evaluator traffic by stage and role. [bench-gen](../Stello.Net/tools/Stello.Trainer/ValAuditCommand.cs) samples the default evaluator, not the entire strict generation pipeline. Use explicit clean inputs. If a decisive comparison is unavailable, specify the future test and the conditional choice it resolves.

Design separate acceptance rules for the eventual plans. Propose numerical criteria for owner decision before candidate outcomes, not by copying the old decisions.

| Claim | Required evidence in the future plans |
|---|---|
| Same work, less time | For a deterministic one-thread configuration reconcile all 105 IDs and `Move, Score, Kind, Depth, Nodes, Evaluations` across applicable native, managed and WASM paths. [Benchmark JSON and --compare](../Stello.Net/tools/Stello.Benchmark/BenchCommands.cs) omit evaluations, retain per-position minima and compare only moves, scores and nodes on overlapping IDs. Require complete raw results, noise checks and repeated interleaved whole passes without probes. |
| Faster changed-tree solve | Correct proof kind and margin plus a certified optimal move, allowing ties, not identical nodes. Separate cold and retained runs, selective preparation and proof, and small versus large workloads. |
| Stronger play | Direct equal-clock, colour-reversed games. Pin all but the tested factor or use a declared crossover. Specify a primary, power/precision, family-paired uncertainty, multiple comparisons, missing cases and action on inconclusive evidence. Keep clocks, thread counts, game and pair-disc metrics separate. No NPS-to-Elo conversion. |
| Deployable result | Distinguish strength from regression checks, calibration risk and resource budgets. Include actual browser evidence for web claims, numerical parity, ISA containment, non-VNNI fallbacks and zero ZMM. Identify missing tools and negative tests, not implementation here. |
| Independent confirmation | Budget finite fresh families across all parts before allocation. Lock finalists, controls, roles, tables and scoring before opening any panel. Keep final Test reporting separate from selection. |

## R07 Compare routes and ask

Compare these alternatives with the same candidate inventory, workload and resource assumptions. Change order separately from changing data. Include contrary evidence for the preferred route.

| Route | What could make it preferable? |
|---|---|
| Old evaluation-only 8 and engine-only 9 split | Control for rework avoided by delaying evaluator-dependent tuning |
| Evaluation-led, fixed corpus, FM first | Fastest way to learn whether interactions help on matched data |
| Selected engine work before generation | Savings on representative jobs cover implementation and rebaselining costs |
| Interleaved FM rounds, then NNUE and dependent search | Better teachers or trajectory coverage justify repeated fitting |
| Earlier compact neural residual | A credible move-quality or cost advantage changes the order |

Draw the dependency graph. Classify work as useful now, before data, between freezes, after evaluator selection, deferred or dropped. Compare information gained, strength upside, proof throughput, engineering and compute cost, evidence quality, rework, platform risks, fresh families and rollback. Give ranges or break-even conditions, not invented Elo. Show what reverses the ranking, what happens if no candidate wins and what remains possible without the data host.

Recommend one plan or staged parts. **Number of documents and number of releases are separate choices.** Present a decision sheet: `choice | options | evidence for and against | recommendation | cost of being wrong | owner answer | affected IDs`. Cover objectives, platforms, early work, architecture order, teacher strategy, limits, acceptable evidence, reserve policy, document structure and names, and remaining 9.0 items. Defer genuinely result-dependent decisions to explicit points in the new plans.

**Hard stop: ask the owner and wait.** Record answers, unresolved matters and deliberate overrides. Silence is not approval. Do not draft successor documents in R07. R08 is blocked until the owner has selected the route and resolved the choices needed to write it.

## R08 Write the chosen plans

Use agreed unused names alongside the originals. Give a single plan a dependency map; give several plans one index, common controls, precise boundaries and re-entry rules. For each unit specify question, evidence and counterevidence, prerequisites, affected components, control and experiment, measures and gates, resource and approval limits, stop/rollback, outputs and next route. Identify the frozen engine, teacher and corpus, when to rebaseline or recalibrate, and the no-gain path. Cover verification, documentation and release readiness without authorizing a release.

Map every old item and new hypothesis to `included`, `already done`, `conditional`, `deferred`, `rejected` or `out of scope`, with a reason and unit ID where applicable. Do not quietly discard the remainder of 9.0.

## R09 Write execution prompts

Create a **separate new execution pack**, not this investigation pack or the old 8.0 pack. Include an index, fresh-chat prompt per approved unit, conditional branches and a repeatable round template with immutable IDs. Each prompt names its exact plan section, inputs, host, controls, allowed edits, supported commands versus missing tools, tests, measurable exit conditions, owner stops, findings and restart path. Split work that cannot be reviewed in one context. Do not inherit stale phase numbers, agent names, paths or gates.

## R10 Review and hand off

In a fresh context trace evidence to decision to plan unit to prompt **and back**. Check links, IDs, acyclic prerequisites, host inputs, commands against current parsers, platform and calibration coverage, arithmetic and authorization boundaries. Walk success, missing SP05, invalid or censored pilot, rejected early solver work, flat FM, rejected teacher, skipped NNUE, interrupted round, insufficient fresh families and no adoption.

Reject inherited assumptions, circular prerequisites, orphan prompts, accidental book work or implied permission to implement. Repair only unambiguous defects in the new drafts; send substantive conflicts back to the responsible step. Report `ready` or `blocked` with reasons. If ready, hand back the index and first eligible development prompt with prerequisites. **Do not run it.**
