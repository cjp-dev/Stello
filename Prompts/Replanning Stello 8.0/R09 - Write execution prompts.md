# R09 - Write execution prompts

Run only R09 of the investigation, not Stello development. Read the latest root project snapshot, then `Plans\Investigation of Egaroucid 8 and possible ideas for Stello 8 and-or Stello 9.md`, then `Plans\stello-8-replanning-plan.md` and `Prompts\Replanning Stello 8.0\README.md`. Follow the guide's boundaries. Check prerequisites in `Plans\stello-8-replanning-findings.md` (created only by R00); stop if missing. Ignore old scope decisions and execution instructions. No book development or protected data. Only R06 may run bounded pilots. Append cited results, contrary evidence, blockers and the next eligible step to the findings. Stop after this step.

**Requires:** R08 and its underlying R07 owner decision record. Stop if the two disagree.

## Assignment

1. Follow [R09 in the guide](../../Plans/stello-8-replanning-plan.md#r09-write-execution-prompts). Create a distinct new execution-prompt folder under the agreed name. Leave both `Prompts\Making stello 8.0 prompts` and `Prompts\Replanning Stello 8.0` untouched.
2. Write a linked runbook with prerequisites, host requirements, artifacts and owner stops. Give each executable unit a fresh-chat starter linked to its exact plan section. Include conditional starts, no-go exits and a reusable round template with immutable input and output IDs where applicable.
3. State each prompt's mission, evidence, inputs, controls, permitted edits, tests, measurable exit conditions, approval requirements, findings destination, interruption and resume rules. Distinguish supported commands from tools that still need to be built. Do not copy stale paths, agent names, decisions, reserve assignments or phase numbers.
4. Walk both directions between unit IDs and prompts. Split work that cannot be checked in one conversation without losing the handoff. Flag any missing decision rather than inventing it.

**Handoff:** Give R10 the new index, unit-to-prompt map, conditional routes and outstanding conflicts. Do not run the new prompts.
