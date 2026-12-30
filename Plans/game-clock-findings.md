# Using more of the game clock: findings

Branch `feature/game-clock` (from `main` @ `ba25793`), started 2026-12-30.

**Goal.** With a clock for the whole game, Stello finishes with about half of it unused. A new `for_game`
([time.hpp](../Stello.Cpp/src/search/time.hpp)) should spend more before the ending is solved, without losing on time. If it wins its matches, it
becomes the standard everywhere.

## Before

| Clock per game | Used | Source |
|---|---:|---|
| 15 s, 1 thread | 7.3 s | [match](benchmark-results/match_sp04_vs_sp01_15s_game_1t_200g.md) |
| 30 s, 1 thread | 13.8 s | [match](benchmark-results/match_sp04_vs_sp01_30s_game_1t_200g.md) |
| 60 s, FlipSight, 8 threads | 24–33 s, network included | 3 live matches, 2026-12-29 |
| 60 s, Stello 3 | 50.6 s | [match](benchmark-results/match_p1-item4-endgame-soft-60s-2026-11-05.md) |

The rule shares the time over all moves until 6 squares are empty. Stello 3 needed that. Stello 7 has the ending solved at 25–27
empty squares, and the time saved for the moves after that is left over.

## Phase 1: where the time goes

- `match --trace <file.csv>` writes a line per move: clock left, time used, depth, and whether the ending was solved.
- The rule before the change is kept as a library built from `ba25793`, SHA-256 `4B7A2051…A142`. The matches play it with `engine=stello-lib`.

Match 1 (the traces) has not been played yet.
