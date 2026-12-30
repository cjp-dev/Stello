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

**Match 1** (2026-12-30, i7-12850HX): the old rule against itself, 208 games on `starts.txt`.

| | 15 s, 1 thread | 60 s, 1 thread | 15 s, 8 threads | 60 s, 8 threads |
|---|---:|---:|---:|---:|
| Games | 100 | 48 | 40 | 20 |
| Used before the ending is solved | 42 % | 40 % | 39 % | 32 % |
| Used by the solving move | 8 % | 7 % | 6 % | 7 % |
| Used after it | 1 % | 1 % | 1 % | 2 % |
| **Left at the end** | **49 %** | **51 %** | **54 %** | **59 %** |
| First solve, empty squares (median) | 25 | 27 | 27 | 29 |
| First solve, 10 % to 90 % of the games | 24–27 | 26–28 | 26–29 | 28–31 |

- **The cause is confirmed.** Every game was solved, and the moves after that cost almost nothing. More threads or a longer clock
  leave even more unused.
- Four times the clock moves the first solve 2 empty squares earlier, and so do 8 threads instead of 1.
- Reports: [15 s 1t](benchmark-results/match_gc_trace_15s_1t.md), [60 s 1t](benchmark-results/match_gc_trace_60s_1t.md),
  [15 s 8t](benchmark-results/match_gc_trace_15s_8t.md), [60 s 8t](benchmark-results/match_gc_trace_60s_8t.md).

## Phase 2: the new rule

With $R$ the time left, $e$ the empty squares and $c$ the threads:

- **Where the ending is solved:** $S = 24 + \log_2(R / 15\,\text{s}) + \frac{2}{3}\log_2 c$, kept between 6 and 34. That is about one below the
  medians above, so that a late solve doesn't run short.
- **Moves to pay for:** $n = \max(2, (e - S)/2)$.
- **The move's hard limit:** $R / n$ times a share. The soft limit is two thirds of it, as before.

| Version | Share | Spread |
|---|---|---|
| A | 0.85 × (1/4 + 3 (64 − max(e − 6, 0)) / 256) | less for early moves, as in the old rule |
| B | 0.57 | even |
| C | 0.54 × (0.85 above 44 empty squares, 1.25 at 36–44, 1 below) | more for the middle |

The shares are chosen so that all three use the same amount, about 73 % before the solve at 15 s. That comes from replaying the
416 recorded sides with each rule: on average 18–24 % of the clock is left at the end, and 7 % in the worst case. A solve that is cut off by
its limit and has to wait for the next move becomes more common: about 7 % of the sides, against 1 % with the old rule.

A check with 4-second games (16 for each version) agreed: 78–83 % of the clock used, against 55 %, and no side ran out.
