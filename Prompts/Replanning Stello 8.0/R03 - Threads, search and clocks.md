# R03 - Threads, search and clocks

Run only R03 of the investigation, not Stello development. Read the latest root project snapshot, then `Plans\Investigation of Egaroucid 8 and possible ideas for Stello 8 and-or Stello 9.md`, then `Plans\stello-8-replanning-plan.md` and `Prompts\Replanning Stello 8.0\README.md`. Follow the guide's boundaries. Check prerequisites in `Plans\stello-8-replanning-findings.md` (created only by R00); stop if missing. Ignore old scope decisions and execution instructions. No book development or protected data. Only R06 may run bounded pilots. Append cited results, contrary evidence, blockers and the next eligible step to the findings. Stop after this step.

**Requires:** R01.

## Assignment

1. Follow [R03 in the guide](../../Plans/stello-8-replanning-plan.md#r03-threads-search-and-clocks). Fill the parallelism and search columns for the four reference engines. Compare active worker scheduling, shared bounds, move ordering, MPC and solver handover with `Stello.Cpp\src\search` and `Stello.Cpp\src\endgame`. Check the SP02/SP03 evidence and earlier reversions.
2. Explain possible causes of the one-thread versus eight-thread differences. Distinguish waiting, redundant work, core limits and contention. Examine TT-predicted early splits, helper use, voting and abort correctness. Separate new premises from retries.
3. Compare tree-sampled calibration, cheap predictors and learned uncertainty. Design a check of declined probes, wrong high and low cuts, severity and unresolved labels against cold truth. Do not treat approximate bounds as proofs or share incompatible TT entries.
4. Read `Plans\game-clock-findings.md` and the pondering section of `Plans\stello-ggs-findings.md`. Compare earlier selective handover with a stricter midgame repeat. Isolate game-clock and pondering effects from move-clock comparisons. Specify which observations could distinguish them; do not run tests here.

**Handoff:** Give R06 source-backed candidates, exclusions, risks and measurement requests. Tag work that can be assessed on the incumbent, work that needs the evaluator fixed and work to repeat after a model or worker change.
