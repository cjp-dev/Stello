# Replanning Stello 8.0 - investigation starters

Use these prompts to **choose and write the next Stello 8 plan(s)**, not to develop the engine. The [investigation guide](../../Plans/stello-8-replanning-plan.md) defines the work. The [old 8.0 execution pack](../Making%20stello%208.0%20prompts/README.md) is evidence only. R09 will create a third, distinct pack for the approved development plans.

## How to start

1. When ready to begin the investigation, open a fresh chat at the repository root and paste the complete [R00 starter](R00%20-%20Reset%20and%20baselines.md). Each starter can also be attached with an instruction to run **only that step**.
2. Use a fresh chat for each next eligible row. Read the named handoffs, not a previous chat transcript. R02-R04 are independent after R01; serialize writes to the shared findings. R05 needs R02 and R04, not R03.
3. Stop after each step. A suggestion for the next step does not authorize it. **R07 must wait for the owner's decisions before R08.** R10 hands back documents, not an engine change.

## Run order

| Starter | Requires | Host | Return to the findings |
|---|---|---|---|
| [R00 - Reset and baselines](R00%20-%20Reset%20and%20baselines.md) | Explicit investigation start | Source | Scope, inventory, host checklist and controls |
| [R01 - Read the results](R01%20-%20Read%20the%20results.md) | R00 | Source | Reconciled match and solver evidence |
| [R02 - Speed and exact solving](R02%20-%20Speed%20and%20exact%20solving.md) | R01 | Source | Speed and proof candidates, break-even conditions |
| [R03 - Threads, search and clocks](R03%20-%20Threads%2C%20search%20and%20clocks.md) | R01 | Source | Workload and evaluator dependencies, risks |
| [R04 - FM and neural evaluation](R04%20-%20FM%20and%20neural%20evaluation.md) | R01 | Source | Matched controls, architecture alternatives and costs |
| [R05 - Data and teacher rounds](R05%20-%20Data%20and%20teacher%20rounds.md) | R02, R04 | Source + training | Verified aggregates or blockers, data and teacher comparisons |
| [R06 - Resolve pivotal unknowns](R06%20-%20Resolve%20pivotal%20unknowns.md) | R02, R03, R04, R05 | Suitable verified host | Pilot results or reasons to skip; future measurement rules |
| [R07 - Compare routes and ask](R07%20-%20Compare%20routes%20and%20ask.md) | R06 | Source + owner | Recommendation and **explicit decisions** |
| [R08 - Write the chosen plans](R08%20-%20Write%20the%20chosen%20plans.md) | R07 with recorded owner decisions | Source | New plan(s), item dispositions and unit IDs |
| [R09 - Write execution prompts](R09%20-%20Write%20execution%20prompts.md) | R08 | Source | New execution pack and coverage map |
| [R10 - Review and hand off](R10%20-%20Review%20and%20hand%20off.md) | R09 | Source, fresh reviewer | Ready or blocked, corrections and first eligible prompt |

**Optional after R10:** On the owner's machine with the existing SP05 data, use [R10T - Finish the plan with existing training data](R10T%20-%20Finish%20the%20plan%20with%20existing%20training%20data.md) in a fresh chat. This focused resumption checks the six unanswered inventory questions and updates the plan with verified facts. It does not start development or replace its checks.

## Carry state between chats and hosts

- **Source** means this checkout, the tracked results and pinned reference trees. Keep tagged 7.0 and pinned current `main` distinct. If a tree is missing, use a verifiable public revision or mark the evidence unavailable.
- **Training** means the owner's machine with SP05. Request the [R05 inventory](../../Plans/stello-8-replanning-plan.md#inventory-on-the-training-machine) there. Bring back only permitted aggregate counts, verification status and digests. No raw boards, labels, private paths or journals. Missing verification blocks data-dependent measurements; source work can continue.
- R00 creates `Plans\stello-8-replanning-findings.md` only when run. All steps append to this one record. Include the step ID, revision and host, cited inputs and conditions, observations, competing explanations, open questions, output IDs and next eligible step. Keep earlier entries and add corrections explicitly.
- End each section with `complete`, `complete with gaps`, `waiting for owner` or `blocked`. A documented gap allows only work independent of it. If a required handoff is absent or blocked, name what is missing and stop. Resume the same step after the blocker clears. Recheck revisions and inputs on resumption; mark affected evidence for revalidation rather than mixing baselines.

## Limits

Ignore the old Decisions sections and their restatements. FM first, then NNUE, is a hypothesis; linear is a control. No book development, engine or trainer changes, campaign, reserve access, commits or release actions. Leave all earlier documents untouched.

Only [R06](../../Plans/stello-8-replanning-plan.md#r06-resolve-pivotal-unknowns) may run optional bounded pilots, with permitted inputs and explicit numeric caps. **Ask and wait for prior owner approval before any disposable diagnostic.** No implementation or large runs. Only R08-R10 may write or correct new plan and execution-prompt drafts, under the choices recorded at R07.
