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

## Phase 3: matches

All at 32 MiB hash, no book, colours swapped, on the i7-12850HX. The score is the new rule's, against the old one.

**Match 2, choosing** (15 s per game, 1 thread, 200 games each, 100 positions of `starts.txt` that are not in `starts-v6.txt`):

| Version | Score | Elo (95 % interval) | Average depth, old → new | Time per game, old → new | Least clock left |
|---|---:|---:|---:|---:|---:|
| [A](benchmark-results/match_gc_choose_a.md) | 53.2 % | +23 (−1 to +46) | 25.03 → 26.46 | 7.7 → 12.2 s | 6 % |
| [B](benchmark-results/match_gc_choose_b.md) | 55.2 % | +37 (+8 to +66) | 24.42 → 26.05 | 7.8 → 12.4 s | 3 % |
| [**C**](benchmark-results/match_gc_choose_c.md) | **57.5 %** | +53 (+26 to +79) | 24.33 → 25.97 | 7.8 → 12.4 s | 3 % |

C went on because it scored best. The intervals overlap, so it isn't proven better than A or B.

**Match 3, the main match** (C, 15 s, 1 thread, all 587 positions of `starts-v6.txt`): **57.2 %, Elo +50 (+36 to +65)**, 1,174 games, +522 =298 −354.
[Report](benchmark-results/match_gc_main_c_15s_1t.md).

- No game was lost on time. The new rule had 18 % of its clock left at the end (median) and 0.7 s in the closest game, against 50 % and 4.4 s.
- It used 12.2 s per game against 7.5 s, and searched 1.7 plies deeper before the ending was solved.
- The ending was solved at the same time in the game (25 empty squares, median). In 8 of 1,174 games Stello lost the solve again for a move or
  more, because the time ran short; with the old rule never.

**Matches 4–6, longer clocks and more threads** (C, positions of `starts-v6.txt`):

| # | Match | Games | Score (95 % interval) | Elo | Average depth, old → new | Time per game, old → new | Clock left, new (median / least) |
|---|---|---:|---:|---:|---:|---:|---:|
| 4 | [60 s, 1 thread](benchmark-results/match_gc_c_60s_1t.md) | 600 | **55.6 %** (53.2 to 58.0 %) | +39 (+22 to +56) | 28.02 → 29.62 | 27.8 → 48.9 s | 18 % / 2.6 s |
| 5 | [15 s, 8 threads](benchmark-results/match_gc_c_15s_8t.md) | 300 | **56.0 %** (52.4 to 59.6 %) | +42 (+17 to +67) | 28.49 → 29.97 | 6.6 → 11.7 s | 21 % / 1.0 s |
| 6 | [5 minutes, 1 thread](benchmark-results/match_gc_c_300s_1t.md) | 200 | 50.7 % (47.0 to 54.5 %) | +5 (−21 to +31) | 31.51 → 32.87 | 126.4 → 244.1 s | 18 % / 12.6 s |

- **No game was lost on time** in any match.
- **At 5 minutes no gain is shown.** The new rule searches 1.4 plies deeper there too, but 200 games can't show a gain of a few Elo, and can't
  rule out a small loss either.
- The solve was lost again for a move or more in 9 of 600, 1 of 300 and 3 of 200 games.

**Decision: the new rule is adopted.** Match 3 is a clear win, none of matches 4–6 shows it to be worse, and no game was lost on time.

## Phase 4: the new rule in the engine

- `for_game` in [time.hpp](../Stello.Cpp/src/search/time.hpp) is version C, and the old rule is gone. It now also takes the number of threads.
- **Nothing else changed:** 100 benchmark positions at depth 14 give the same nodes, moves and scores as the engine from `ba25793`, and the test values
  for time per move are the same.
- **Tests:** the times in the tests with a game clock are new. A new test runs from 1 ms to 60 minutes, 1 to 60 empty squares and 1 to 256 threads:
  a move never gets more than 34 % of the clock, and more time on the clock never gives a move less.
- [Chapter 09](../docs/09-time-control.md) has the new formula, chart and example.

**One move can now take much more of the clock.** The solver may use half of what is left, but not more than 4 times the midgame limit (2 times for the exact
score). With the old, low midgame limit that second rule often stopped it; now it rarely does.

| Largest part of the remaining clock used by one move | Old | New |
|---|---:|---:|
| 15 s, 1 thread | 38 % | 60 % |
| 60 s, 1 thread | 33 % | 56 % |
| 15 s, 8 threads | 34 % | 57 % |
| 5 minutes, 1 thread | 31 % | 54 % |

- An example is `g01e30` with 2 minutes left. Both rules prove the win after 3.8 seconds. The old one then plays; the new one goes on looking for the largest win
  and uses 62 seconds in all.
- A C++ test required less than 20 seconds there. It now checks what holds for every move: never more than 64 % of the clock.
- The rule won its matches with this behaviour, and no game was lost on time, so it stays as it was measured. Lower limits for the solver
  could be tried, but they need matches of their own.

## Phase 5: FlipSight's reserve

`FlipSightTimeManager` keeps back 2 seconds and something for each later move. The least for a later move is now 0.3 seconds instead of 0.5; the real site
cost 0.28 seconds a move. Until something is measured, 0.44 is kept back, and on a slower connection the measured loss still decides.

**Test** (2026-12-30): Stello with the new engine against itself on the local server, 60-second clocks, pondering on, 4 threads for each side, three matches
at a time. The server has a new option for it, `travel=0.2-0.36`: the seconds a move is on its way while the clock runs.

| Answers | Matches | Clocks | Loss measured per move | Clock left at the end: least | median |
|---|---:|---:|---:|---:|---:|
| Normal, 0.2–0.36 s | 10 | 40 | 0.28–0.29 s | 6.5 s | 10.1 s |
| Slow and uneven, 0.1–1.5 s | 5 | 20 | 0.58–0.83 s | 3.0 s | 8.8 s |

- **No game came below 2 seconds**, none was lost on time, and there were no errors. So 0.3 stays.
- In the live matches of 2026-12-29, before both changes, 27–36 of the 60 seconds were left.

## Status

All phases are done on `feature/game-clock`. It is not merged into `main` yet; that also deploys the website.

**To check on Windows:** a game with 5 minutes per game in the desktop app (do the longer moves feel right?), and a FlipSight match (the clocks on
*Matches* show how much is left at the end).

**Not done, and would need matches of their own:** lower limits for the solver when the win is already proven, and a longer match at 5 minutes per game.
