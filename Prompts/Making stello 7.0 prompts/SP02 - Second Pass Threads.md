# Stello 7.0 Prompt SP02 - Second Pass, Phase 2: Threads

- **Recommended Agent:** Google Antigravity only. **Single Agent: Carbon** (`High`).
- **Session Mode:** Fresh conversation after `SP01` on `feature/stello-7.0`.
- **Phase Gate:** **Gate T7** - parallel wall time and equal-clock decisions, unchanged `1t` search.

---

## Role & Mission

Execute **only Phase 2: Threads** of the [second-pass plan](../../Plans/making-stello-7-0-second-pass-plan.md#phase-2-threads). Measure the current scheduler on Phase 5.1 trees. Do not infer a threading loss by subtracting two Edax matches or extrapolate old Tier 2 scaling. Hold serial search, weights, clocks, order, pruning and solver proof rules fixed. Own the entire change from split publication through final drain.

## 1. Mandatory Onboarding & Control

1. First read the newest root `Content and state of the Stello project as of YYYY.MM.DD.md`. Read `Plans/making-stello-7-0-findings.md` (first-pass Threads, Search witnesses, Endgame, Phase 5.1 and **Second pass SP01**), the original `Plans/making-stello-7-0-plan.md` working rules and [the runbook](README.md) Sections 2-4.
2. Read `Plans/making-stello-7-0-second-pass-plan.md` Phase 2 in full, including measurement, independent decision checks, exclusions, handoffs and Gate T7. Inspect `Stello.Cpp/src/search/` (`pool.hpp`, `ybwc*`, `inflight.hpp`, `engine*`), `src/wasm/threads.cpp`, `tests/threads_tests.cpp` and `Plans/Thread feedback.md`.
3. Verify the `SP01` handoff, actual accepted revision and binaries. Check `stello-eval.bin` and `stello_engine_v7_p51.dll` sizes and full SHA-256 against Phase 5.1 findings and the clean `2394e65` anchor. Recover the exact freeze or stop if unverifiable. Include only accepted Speed changes on **both** sides. If available, compare Tier 2 vs P5.1 on the same instrumented control solely to diagnose the workload.

## 2. Measure the Landed Scheduler First

Keep 64 KiB ABDADA hints separate from the 32 MiB TT, completed-helper voting, owner-only clock/signal polling and the existing Lazy/YBWC thresholds. Sample bounded per-worker traces with comparable timestamps, not the search clock. Join search/split/parent/attempt IDs after drain; check lost records and probe distortion.

- Separate owner, worker, helping master and Lazy helper. Compare first-two-child service time with preparation, publication, joins, locking, cut propagation and final drain by site, window, stage, level, depth and remaining siblings. Measure **exposed** owner wait net of useful steals, not overlapping worker tails.
- Track interrupted stores vs useful descendants, wide-wave retries, last completed ordinary iteration, Lazy join/vote, timed stages 1/2/4, WLD and Exact separately. Fixed handover d12 is not timed preparation. Distinguish WASM pool startup/resize from split wakes.

## 3. Experiments in Order

Use one temporary `SearchOptions` / `opt=` switch per surviving idea. Apply each first counter and stop rule before changing play. Keep the plan's screened-out scheduling sweeps closed.

### 1. Finish a narrow child and claim the next under one lock

Measure removable acquisitions, wait/hold time, delayed cuts and stalls. Only in non-root narrow `SplitNode`, commit under `data_mutex`, publish any cut first, recheck the stop chain and pending exception, then take at most one normal claim. Preserve mask order, busy scan, `unclaimed`, `JoinGuard` and closure. Unlock before recursion; no nested locks, callback, reservation or wide-wave change. Stop for negligible critical-path savings, delayed cuts or starved joiners.

### 2. Check whether a peer has answered a duplicate before publishing its tail

Join overlapping full boards, tags, depths, windows, levels and roles. Separate real duplicates from self-nesting and slot collisions. Shadow-read the parent at the split decision; count newly resolving hits and exclusive work saved against **all** probe costs. Stop if misses and metadata erase the gain.

Only for an ordinary interior null-window midgame split with `hash_get`, stage 0 and a guard that **actually incremented a busy refcount**, try one last parent TT read. Return only a verified same-look, sufficient-selectivity, legal-move bound resolving the original window. Otherwise split unchanged. No waiting, new store, root/hash/eldest/PV deferral or inference from a hint. Preserve RAII release.

### 3. Preserve a completed scout when a root wave finishes serially

Force singleton and denied-help tails separately. Count completed highs strictly inside `(cur_alpha,beta)`, stopped wide confirmations and changed **post-vote** moves. On timed ordinary midgame root `Abort::Stop` only, test saving that completed `nscore` through the master path. Assert move, score, kind and depth before and after voting. Never save on Cancel, callback failure, incomplete scout or normal contradiction. No proof promotion, worker writes or vote changes.

### 4. Test whether older helper votes should reinstate the just-beaten incumbent

Screen independently of item 3 using existing first-pass P3 witnesses. Record the actual owner commit, displaced incumbent, depth, stop reason and support for each move. Test one post-join veto only on timed ordinary midgame Stop: retain the challenger if the vote restores **that incumbent** and **all** its supporting votes are shallower. Leave third moves, equal/deeper support, normal returns, handover, restrictions and completed-only helper ballots alone.

**Before changing play for 3 or 4:** Freeze sample size and disjoint opening families. Replay both decisions on identical traces. Blind the source; compare forced moves with separate cold tables, exact margins where possible and otherwise agreement of independent longer references reported as proxies. Count reversals, ties and unresolved cases, over all games as well as eligible stops. Stop on sparse disagreement or unless the 95% family-resampled interval for B's preference clears zero (ties/unresolved neutral).

## 4. Gate T7

- Repeat SP01's full unique-ID, move, score, kind, depth, nodes and evaluations check on both arms and the clean combination. All 105 signatures stay unchanged across Portable/V3/V4 and WASM ST/MT1. Parallel nodes can vary; check exact margins **and optimal allowed moves** on FFO, random, pass-heavy, restricted, cold and retained roots.
- Preserve stack lifetimes through last-helper notification and `ever_helped` drain, lock separation, stage/level inheritance, `WaitOnExit`, `JoinGuard`, atomic `live_best`, first `PendingException`, owner propagation and `all_clear()`. Distinguish local cuts from owner stops. Stress nested steals, Stop/Move Now, Cancel, throwing callbacks, unwinds, resize 2/8/16/1/8, failed spawns, reuse and idle CPU. Keep zero worker polls, heartbeat gaps <=250 ms (600 ASan), stop lag <200 ms (500 ASan) and MT4 <30 ms.
- Strip instrumentation. Idle, staged equal `clang-release`, P5.1, `hash-bits=19`, `book=off`, identical warm-up/reset. Repeat A/A then A/B and B/A whole passes (`--passes 1`). At 1t/8t/15t/16t: mid-d16, deep24 and hold36 d20/22, handover d12, both FFO sets. Freeze before hold36 (other 12 games, not independent of mid100). Warm ST/MT1/MT4 d10/12 and FFO #40-44. Report medians, tails, `T1/Tn` and `Nn/N1 - 1` per arm; use MT1 for MT4. Separate retained-turn replays.
- For decision changes and scheduling survivors affecting play, use the same-build control, `starts-v6.txt`, reversed colours, 8t `--workers 1`, 500 ms, 587 pairs / 1,174 games. Strength requires lower paired 95% **game-score** bound >50%; confirm at 2 s, 600 games (`--max-starts 300`). Report W/D/L, score, Elo/CI, LOS, time, first proven solve and pair-disc sums separately. Check 15/30 s per game and flag-adjusted results where applicable. External checkpoints are not the control.

## 5. Runs & Handoff to SP03

Check CPU/GPU idle, announce each run, serialize jobs and preserve `.games.jsonl` for `--resume`. Up to 24 h is autonomous; above 24 h ask first with numbered estimates. In each final visible waiting reply report the previous result and duration, then the new purpose, actual start, duration estimate and local ETA.

Revert losers, strip switches and recheck the combination, especially 3 x 4. Keep only repeatable whole-pass or equal-clock gains without regressions; none is valid. Complete the runbook's five presets, sanitizers, zero warnings, `zmm = 0`, .NET and WASM checks. Append **Second pass SP02** to `Plans/making-stello-7-0-findings.md` with controls, decisions, stress, timings and matches. Send same-alpha scout contradictions to `SP03`; send worker/stage provenance, displaced local entries, shared ETC and solver serial-tail stops to `SP04`.

Update the dated snapshot, commit intended files, run `git fsck --no-dangling` and ask before pushing. Stop at [SP03 - Second Pass Search.md](SP03%20-%20Second%20Pass%20Search.md); do not advance a blocked gate.
