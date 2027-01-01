# A new plan for making a plan for Stello 8 and prompts for staring phased in this plan

First read "Content and state of the Stello project as of 2026.12.29.md" then "Plans\Investigation of Egaroucid 8 and possible ideas for Stello 8 and-or Stello 9.md"

The goal of this task is to make a plan that describes how to make the best plan for Stello 8

Right now there are 2 plans 

Plans\making-stello-8-0-plan.md
Plans\making-stello-9-0-plan.md

And a set of prompts "Prompts\Making stello 8.0 prompts" which must also be created for the new plan(s)

There has been a review of the stello 8 plan which is in "Plans\making-stello-8-0-plan-review.md"

I think the current approach needs refinement and I would like to make a plan that evaluates the current plans and makes a new plan for making stello 8. This plan could actually be a sequence of plans if that makes better sense from a development and investigation point of view, like

* Plan for Stello 8 part 1
* Plan for Stello 8 part 2
* ---
* Plan for Stello 8 part X

Right now the current plan for Stello 8 is creating a new training set and testing new ways of evaluations (FM, NNUE) a lot of matches against other new engines has been made which can be found in "Plans\making-stello-7-0-findings.md".

Besides new evaluations, the new engines has improvements to speed, search, threading and endgame which should be evaluated and tested. These are currently planned for "Plans\making-stello-9-0-plan.md"

I am thinking that perhaps this is not the best approach and hence the need for a plan for investigating that and for proposing a new structure combining the current plans for Stello 8 and Stello 9.

For example the "Phase 2: Evaluation Track 1 — Super-Minimaxing of Linear Pattern Evaluation" part in the plan for Stello 8 does not really make sense anymore and it should start with the FM evaluation. (the test against the FM engine showed it had a better evaluation and the engine was slower, so perhaps a even better FM evaluation combined with a higher speed would give a good first start)

Regarding the construction of the new training set, it should probably also be improved, as a iterative construction combined with using improved evaluations when they are implemented, might be better?

1. Make a starting training set with current evaluation
2. Make new improved evaluation based on the current training set
3. Make a bigger training set using the new evaluation and go back to 2 until no further improvements can be found

I was thinking about first doing this with the FM evaluation and next with the NNUE evaluation

Regarding "Plans\making-stello-9-0-plan.md" there is a lot of new engines ("edax-fm-reversi-master", "Egaroucid-main 8.0", kuroobi-main, neural-reversi-main) which has improvements and they should probably be investigated and new ideas from that explored. For example the new engines has endgame solvers that is twice as fast. Perhaps some of these should be made before creating the new evaluations.

The plans have sections  "## Decisions (Stello 8.0 Scope)", but for this all these Decisions should be ignored and the new plans should be made without these. If new Decisions are needed, then they should be made when the new plan is executed, meaning during the creation of the new Stello plans.

Again the plan you must make for this is a plan for investigating all of the above and more, not the plans for Stello 8 itself, but the plan for creating the plan(s) and promts for the plans for stello 8.