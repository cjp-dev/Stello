# Stello 9.0: speed, threads, search and endgame (outline)

**Status: outline, written 2026-12-22.** Not ready to execute. The details, prompts and gates are written when Stello 8.0 has chosen its evaluator, because about half of the work depends on it. Findings will go in `Plans/making-stello-9-0-findings.md`. Planned branch: `feature/stello-9.0`, from `main` after the `v8.0` release.

Stello 9.0 is a **pure search and speed milestone**: the evaluator that Stello 8.0 ships stays fixed, and everything around it may change. The book play-time ideas are a separate list in [Stello 9 possible book improvments.md](Stello%209%20possible%20book%20improvments.md); decide when this plan is detailed whether they belong in the same release.

---

## Why Stello 8.0 comes first

Decided 2026-12-22, with one exception (below).

- **The evaluator looks like the larger gap.** By its author's tests, Kuroobi scores `93 %` against Edax `4.7` at a fixed depth of 8, but only `51 %` against neural-reversi, which also has a neural evaluator. The Stello 7.0 release matches will show how much of this holds for Stello.
- **Search settings are fitted to an evaluator.** ProbCut margins, reductions and move ordering would have to be fitted twice.
- **A new evaluator moves the bottleneck.** The linear evaluation costs about `120` cycles. With a network, evaluation could dominate, and other speed work would pay.
- **Stello 8.0 needs a fixed search** to compare its three evaluators fairly.

**The exception: a short solver phase before Stello 8.0 freezes its reference engine.** Solving positions exactly is part of Stello 8.0's `~240–320 h` of data generation. A faster solver gives the same exact scores, so it does not disturb the evaluator tests. Stello 8.0 Phase 0 measures the possible saving before the freeze ([making-stello-8-0-plan.md](making-stello-8-0-plan.md), Phase 0 item 1). At about `20 %` or more of the generation time, the owner is asked whether to do Phase 1 and Phase 4A below first; otherwise they wait for Stello 9.0.

---

## Evidence so far

FFO `#40–59`, whole suite. **Do not compare the rows directly**: they come from different machines and hash sizes. The ratio to Edax `4.7` on the same machine is the only fair column, and even that may be off, since Edax could be weaker on Apple hardware.

| Engine | Machine, hash | `1t` | `8t` | Faster than Edax `4.7` (`1t` / `8t`) | Nodes (`1t`) |
|---|---|---:|---:|---:|---:|
| **Stello 7.0** (`SP04`) | 7800X3D, `32 MiB` | `195.5 s` | `30.3 s` | `1.4×` / `1.4×` | `13.4B` |
| **Kuroobi** (author) | M1 Max, `1.07 GB` | `182.3 s` | `25.9 s` | `2.6×` / `2.7×` | `12.3B` |
| **neural-reversi** (Kuroobi's author) | M1 Max | `188.8 s` | `25.3 s` | `2.5×` / `2.7×` | `11.7B` |

- neural-reversi's own figure is `5.69 s` on a 16-core Ryzen 9 9950X3D with `2 GB` of hash. Stello needs `25.2 s` at `16t` on 8 cores: roughly half the speed per core, on an older processor.
- **Stello's node count is already close to theirs**, despite the small hash table. So the gap is not only a better tree: time per node and thread scaling matter as well.
- On FFO `#50–59` at `1t`, about `37 %` of Stello's time is preparation (the selective passes before the proof) and `63 %` is the proof itself ([making-stello-7-0-findings.md](making-stello-7-0-findings.md), `SP04` section 3).
- **A faster solver is not automatically a stronger player.** `SP04` made FFO `#50–59` `4–5 %` faster with no measurable Elo gain.

**Replace this table before planning in detail.** Stello 7.0 Phase 7 solves the same positions with all engines on the owner's PC, with equal hash. If Stello turns out to be close, the endgame phase shrinks.

---

## Entry conditions

1. The equal-hash FFO table from Stello 7.0 Phase 7.
2. Stello 8.0 released, and its evaluator known: linear, FM or network, alone or by role (for example a network at the leaves and the linear one for ordering).
3. Stello 8.0's exposure table and time-odds curve, repeated with the adopted evaluator.
4. Any solver work already done under the exception is removed from this plan.

---

## Phase 0: setup and profile

- Create the branch, freeze `stello_engine_v8.dll`, and record the `v8.0-ref/` baselines as in earlier versions.
- Profile with the adopted evaluator, midgame and endgame separately: share of time in evaluation, move generation, hash access, last few empties, stability, ordering and waiting for work.
- Rank the items below by *share of time × expected saving*. Drop those that cannot pay for themselves.

## Phase 1: speed (suits any evaluation, except 1.4)

1. **Large memory pages for the hash table — Done in Stello 7.0 Phase 6b (2026-12-23).** Kept **ON by default** on Windows (`2 MiB` pages when `SeLockMemoryPrivilege` is present, silent fallback to normal pages otherwise): neutral at single-engine `32 MiB`, **`+2.58 %` NPS** with 8 concurrent `32 MiB` engines (`40.33 → 41.37 MN/s`), and **`−3.5 %` to `−7.9 %`** midgame wall time at `64 MiB–1 GiB` (recovering the `64 MiB` TLB drop; [making-stello-7-0-findings.md](making-stello-7-0-findings.md#large-memory-pages-and-hash-size-phase-6b)).
2. **Hash size again, with large pages — Done in Stello 7.0 Phase 6b (repeat here only if the Stello 8.0 evaluator changes the picture):** tested `32 MiB` to `1 GiB` on FFO `#40–59` (`1t`/`8t`/`16t`) and `midgame-deep d20` (`1t`/`8t`). Kept **`32 MiB` (`hash-bits=19`)** for both timed games and solving/analysis: no larger size cleared `2 %` speedup with large pages (every larger size was slower on `midgame-deep d20`, and `1 GiB` FFO `#40–59 1t` saved only `1.07 %` nodes for `+0.64 %` slower wall time).
3. **Last few empties and move generation:** compare the `1–4` empties functions and the `5–12` layers with Kuroobi and neural-reversi on identical positions, in cycles per node. Change only what measures slower.
4. **Evaluator cost (after Stello 8.0):** prefetching, a small evaluation cache and leaf batching, if a network is adopted.

## Phase 2: threads

*Suits any evaluation:*
1. **Small solves at `8t`.** Kuroobi splits down to `13` empties, but only when a worker is asleep, and shortens the first estimate to `2` plies. It reports `16 %` less time on FFO `#20–39` at `8t` and no change on `#40–59`. Stello stops splitting at `14` empties.
2. **Publish all siblings at once** at null-window nodes expected to fail low, and **search the second move alone first** at nodes expected to cut, unless three or more workers are asleep.
3. **Scaling beyond 8 threads:** the 7800X3D gives `7.9×` at `16t` on FFO `#50–59`. Separate waiting, extra nodes and shared-core limits before changing anything.

*After Stello 8.0:*

4. **Midgame balance between Lazy SMP and split points.** The two engines disagree: neural-reversi moved its midgame to Lazy SMP, and Kuroobi uses split points everywhere. Stello has both. The right mix depends on how expensive an evaluation is.

## Phase 3: search (after Stello 8.0)

1. **Refit every ProbCut table for the final evaluator**, by empties and depth. Stello 8.0 refits margins only as far as its fair comparison requires; here the structure may change too.
2. **Fit on positions from the search tree**, not from game records, as Kuroobi does: the search meets many positions that no game would reach.
3. **Reductions, extensions and ordering depth**, with the ordering evaluator (linear or small network) chosen for speed as well as accuracy.
4. **Selectivity levels** for timed play against the new time-odds curve.
5. **Repeat the last midgame depth with stricter ProbCut when the endgame search can't finish.** The midgame search stops at `empties - 8`. The rest of the time goes to selective stage 1 of the endgame search, which gives nothing when it doesn't finish.
   - **Evidence** (one position, `43` empties, from a GGS game on 2026-12-24; i7-12850HX, sandbox): depth `35`, the last one, was finished after `0.6–0.9 s` and about `2 %` of the nodes. Stage 1 did not finish in the remaining `7.6 s` (`24t`) or `11.4 s` (`16t`). With `ProbCutPercent = 200` the same depth took `8.8 s`. The move was `f1` every time (`+6.37`, `+6.43`, `+6.50`), so this position shows unused time, not a better move.
   - **Measure first:** log timed games at `500 ms`, `2 s` and GGS clocks (`5–15` minutes a game, `1t`, `8t`, `16t`). Record by empties how often the last midgame depth is reached, how often stage 1 finishes, and how much time is lost when it doesn't. Close the item if this is rare.
   - **Candidate:** when stage 1 is predicted not to finish, search the last depths again with `t = 1.5`, then `2.0`, and keep the last finished one. Otherwise go to stage 1 as today. The table must keep the ProbCut level with each midgame entry, or the repeat only reads back the old cuts.
   - **Don't confuse it with earlier results.** `t = 1.00` beat `0.85`, `0.90`, `1.10` and `1.3` where a stricter `t` cost depth; here the depth is already used up. The selective stages themselves won `+22` Elo at `2,000 ms` in 5.0, so they stay wherever they finish.
   - **Decide by** equal-clock matches at the clocks where it happens, not at `500 ms` alone.

## Phase 4: endgame

**4A: suits any evaluation**
1. **Node types:** a separate null-window-only path for `6–12` empties with a small per-thread table, sharing only results that cost at least `256` nodes.
2. **Parity order at `5–6` empties** in five groups (single empties first, then corners and the rest, odd regions before even). Kuroobi reports `6 %` fewer nodes and `3 %` less time.
3. **Search a move at once when it leaves at most one reply**, before scoring the other moves.
4. **Narrow first window for an exact score:** open the exact pass at the estimate `±1`. Kuroobi reports `31.1B → 10.4B` nodes on FFO `#74`. Stello has a `±2` window for timed exact solves; test the full solves.

**4B: after Stello 8.0**
1. **Selective cuts in the preparation passes only on the high side.** In Stello `19.5–25` cuts are high for every low one, yet both sides are tried. Skipping the low-side search is a small and natural first test.
2. **A static check first, then a `2`-ply verification**, with margins that widen with the number of empties. neural-reversi `6.4.0` reports `4.6–15.2 %` less time from this. Stello verifies with a search of about a third of the empties.
3. **A small endgame network for ordering**, if Stello 8.0 has network code. Kuroobi evaluates only the top three moves at `13–15` empties, and none at nodes where every move will probably be searched.

## Phase 5: release

- Match matrix, FFO and level suites as in Stello 8.0 Phase 5, with `stello-v8` as the previous version. Same opponents and settings, so the results form one series over 7.0, 8.0 and 9.0.
- Search the book again if the search changed enough to alter its values; the owner decides from a sample.
- Version `9.0.0`, documentation, website and snapshot as usual.

---

## Gates (principles; numbers come with the details)

- **Solver and speed work:** exact scores and optimal moves unchanged on every suite, repeatable lower whole-solve time at `1t` *and* `8t`, no loss at small solves or in WASM.
- **Search work:** equal-clock matches on fresh starts, lower 95 % limit above `50 %`, confirmed at a longer clock and at `8t`. Fewer nodes alone is never enough.
- **Fixes** are kept when they are *not worse*.
- Identical results on all five processor paths, `zmm = 0`, zero warnings, all test suites, and WASM with and without threads.
- Runs over `24 h` need the owner's approval, as in Stello 8.0. Findings are updated after every phase.
- Code or designs taken from Kuroobi (MIT) or neural-reversi (GPL-3.0) get a notice in `THIRD-PARTY-NOTICES.md`.

## Already tried and rejected in Stello 6.0 and 7.0

Do not repeat these unchanged. A new evaluator or large pages can be a reason to retry one, if the reason is stated first.

- **Hash and tables:** compact 16-byte local table, hash-key reuse, gradual age decay, merging bounds for the same board, CRC32C hashing (slower than today's hash).
- **Threads:** ancestor-first wakes, lending idle Lazy SMP helpers, reserving the last moves, congestion priority, spinning before sleep, one lock for commit and claim, polling for aborts every `128`/`256` nodes.
- **Search:** ProbCut calibration by direction or near the window, owned-corner priority for C- and X-squares, shallow sorting at the root, evaluating the parent only when needed.
- **Endgame:** centring selective cuts on even margins, a tighter margin near the low side, storing `14`-empties selective bounds as exact, skipping or making stage 3 conditional, skipping the ordering step in the deep solver.

Details are in [making-stello-7-0-findings.md](making-stello-7-0-findings.md) and [making-stello-6-0-findings.md](making-stello-6-0-findings.md).
