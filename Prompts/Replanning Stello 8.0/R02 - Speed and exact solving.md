# R02 - Speed and exact solving

Run only R02 of the investigation, not Stello development. Read the latest root project snapshot, then `Plans\Investigation of Egaroucid 8 and possible ideas for Stello 8 and-or Stello 9.md`, then `Plans\stello-8-replanning-plan.md` and `Prompts\Replanning Stello 8.0\README.md`. Follow the guide's boundaries. Check prerequisites in `Plans\stello-8-replanning-findings.md` (created only by R00); stop if missing. Ignore old scope decisions and execution instructions. No book development or protected data. Only R06 may run bounded pilots. Append cited results, contrary evidence, blockers and the next eligible step to the findings. Stop after this step.

**Requires:** R01.

## Assignment

1. Follow [R02 in the guide](../../Plans/stello-8-replanning-plan.md#r02-speed-and-exact-solving). Fill the speed and solving columns of the four-engine reference matrix. Trace active kernels, selective preparation and proof paths against `Stello.Cpp\src\endgame` and `Stello.Cpp\src\search`. Compare with the 6.0 and 7.0 findings, especially SP01, SP04 and large pages. Do not run benchmarks.
2. Give credible leads IDs. Separate identical-tree speedups, changed-tree exact solving and selective changes. Investigate last empties, stability during child probes, forced replies, parity, local tables, aspiration and ordering cost. Require a changed premise for previously rejected ideas.
3. Contrast cold FFO with small endings, passes, restricted roots, retained turns and concurrently generated 20-23-empty labels. Specify independent proof checks, handling tied optimal moves, and controls for node inflation and parallel work.
4. Derive break-even conditions using the affected share of the **whole** generation and retraining workload. Do not apply the FFO ratio directly to labels or turn solver gains into Elo. Include rebaselining costs and a reason to defer even a useful change.

**Handoff:** Give R05 workload assumptions and missing shares, and R06 the checks most likely to change the order. Record what might pay before the first evaluator and what needs a later profile.
