# Generate prompts for 4 plan phases for the "making-stello-7-0-plan.md" plan

The plan Plans\making-stello-7-0-plan.md has 6 phases, 4 of which we want to fill with promising possible improvements.

The phases are:

Phase 1: Speed
Phase 2: threads
Phase 3: search
Phase 4: the endgame
Phase 5: evaluation
Phase 6: opening book

The first 4 phases we want to investigate for possible improvements. I need help with making prompts for each phase that can be given to a agent as start prompt.

Sources for improvement can be:

1. Other good othello programs. Two of these are present on the local file system

edax-reversi-AVX-master (This is the AVX optimized version of edax-reversi-master which also is on the local file system)
Egaroucid-main

If you can find other state of the art othello engines on the net which can be used for inspiration then that is fine as well.

Stockfish might have some inspiration even though its a chess engine.

https://github.com/official-stockfish/Stockfish

2. External references The file docs\31-references.md has a lot of external references which can be used for inspiration, a couple of the good ones below

https://www.egaroucid.nyanyan.dev/en/technology/explanation/
http://www.amy.hi-ho.ne.jp/okuhara/edaxopt.htm
http://www.amy.hi-ho.ne.jp/okuhara/bitboard.htm

3. Already done work and investigations
A lot of work has already been done and this is all documented in files in the Plans folder

The task is to write 4 prompts for a new agent for the 4 first phases. Place them in the Prompts folder with appropiate names.

The improvments can be new ideas and algorithms. It can be reconfiguration of current algorithms. It can be refinement of current algorithms. Also see the older plans for inspiration.


The file "Content and state of the Stello project as of 2026.12.08.md" has a lot of use full information for a start prompt. Either reference it in the start of the prompt or pull out the relevant information for exactly the phase that is beeing made a prompt for.

Also let the answer state if its best to use a fresh agent for each new prompt or use the same agent and context for all prompts.