# 08 – Endgame solver

[Back to the index](README.md)

This chapter describes the endgame solver of Stello 7.0 (`Stello.Cpp/src/endgame/`). It began as Stello 2.0's solver ported to Rust node for node ([evolution 10](stello-evolution/10-phases-0-4-the-engine-in-rust.md)), gained thread scaling and C++20 acceleration in Stello 3.0–5.0 ([evolution 13](stello-evolution/13-stello-4-0-the-engine-in-cpp.md), [evolution 14](stello-evolution/14-stello-5-0-speed-threads-search-and-book.md)), received unified TT / incremental ordering / selective-presearch aspiration in Stello 6.0 ([evolution 15](stello-evolution/15-stello-6-0-bugs-speed-threads-search-eval-and-book.md)), and was further streamlined in Stello 7.0 (unifying `end_simple` into `end_local`, enabling selective `LocalTable` writes at `<= 9` empties, requiring/publishing `SEL_EXACT` TT entries below `14` empties, adding `SP04` deferred 1-ply reply scoring, and XMM-vectorized `last4`–`last2` paths; [evolution 16](stello-evolution/16-stello-7-0-speed-search-eval-ggs-book-and-matches.md)). The solver of earlier versions is described in the [Stello 1 documentation](stello-1/08-endgame-solver.md).

## In short

Near the end of the game the engine stops guessing. The **endgame solver** searches every line to the end of the game and computes the true result with perfect play by both sides, as a final disc difference. In timed modes (`TimePerMove` and `TimePerGame`), if the position has 16 or more empty squares, Stello first runs three fast selective endgame passes (`74 % -> 88 % -> 98 %` confidence via `try_end_probcut`, using lowered selective floors `SEL_END_MPC_MIN_EMPTIES = 14` and `SEL_END_LOCAL_EMPTIES = 9` strictly when `end_mpc_stage > 0`, writing exact results to `LocalTable` only at `<= 9` empties) before exact solving. In `Solve` mode (exact 100 % proof), from `SOLVE_MPC_MIN_EMPTIES = 20` upward, depth-adaptive selective pre-search stages (`<=22: {1}`, `23–25: {1, 2}`, `26–29: {1, 2, 3}`, `>=30: {1, 2, 3, 4}`) warm the unified TT and produce an estimate `mpc_est` that seeds narrow `±2` even-parity aspiration (clamped by root stability bounds, with up to 4 retries and a final bounded `ScoreKind::Exact` pass).

The solver is adapted from Egaroucid, through the C# port of it that Stello had until version 7.0 ([evolution 03](stello-evolution/03-the-egaroucid-port.md)). It is a chain of routines, one for each range of empty squares. The last 13 empty squares are searched by `end_local` (`7–13` empties exact, `7–9` selective — `end_simple` was removed in Stello 7.0), using a small local table, Edax-fast ordering (`edax_fast_value`: corner-weighted replies, mover corner stability `edax_corner_stability(child_opponent)`, potential mobility, square priority, and empty-count parity weight), a cutoff from stable discs, AVX2/AVX-512 bitboard acceleration (`Portable`, `V3`, `V4`) or WASM 128-bit upper rays, and special code for the last 4 squares (including XMM-vectorized `last4`–`last2` fast paths on V3/V4). Above 13 empty squares (`end_window` / `end_deep`), Stello uses its unified transposition table (`ENDGAME_TT_TAG = 2`), enhanced transposition cutoffs, `SP04` deferred 1-ply reply scoring in `16–31`e `end_deep`, and incremental `PatternState` move ordering. On `clang-release` (`32 MiB`, `hb=19`, large pages on), **Stello 7.0** solves `FFO #40–49` in **`7.59–7.73 s`** (`553.6M` N, `1t`), **`1.41–1.43 s`** (`8t`), **`1.18–1.23 s`** (`16t`); `FFO #50–59` in **`190.31 s`** (`12.891B` N, `1t`), **`28.38 s`** (`8t`), **`24.66 s`** (`16t`); combined **`#40–59`: `197.90 s` (`1t`, `67.94M` nps) / `29.81 s` (`8t`, `485.51M` nps) / `25.89 s` (`16t`, `616.07M` nps)** ([Release notes](16-release-notes.md)).

## Data structures

The solver is part of `Kernel<Tier>` (`Portable`, `V3`, `V4`) in [endgame/search_impl.hpp](../Stello.Cpp/src/endgame/search_impl.hpp) and [endgame/last_impl.hpp](../Stello.Cpp/src/endgame/last_impl.hpp), sharing node counters, exception-based abort checks (`STELLO_ABORT_EXCEPTIONS=ON`), progress heartbeats, and the unified transposition table with the midgame search ([chapter 06](06-midgame-search.md)). It works on raw bitboards, `own` for the side to move and `opponent` for the other side, not on `Board`. Scores are final disc differences for the side to move, from −64 to +64. Every null-window search is **fail-soft**: a score above α is a lower bound of the true score, a score at or below α an upper bound.

| Constant | Value | Meaning |
|---|---|---|
| `ENDGAME_DISTANCE` (`engine_impl.hpp`) | 7 | The solver takes over when the next midgame iteration would end with 7 or fewer empty squares |
| `SOLVE_ORDERING_LOOKS` | 6 | In solve mode, midgame iterations 0 to 5 warm the unified TT and order the root moves first |
| `SOLVE_MPC_MIN_EMPTIES` | 20 | `Solve` mode runs depth-adaptive selective pre-search stages from 20 empty squares upward |
| `END_LOCAL_EMPTIES` | 13 | `end_local` handles `7–13` empties (exact, `end_mpc_stage == 0`); `end_simple` was removed in Stello 7.0 |
| `SEL_END_LOCAL_EMPTIES` | 9 | Selective passes (`end_mpc_stage > 0`) stay in `end_deep` down to 10 empties and allow exact `LocalTable` writes at `<= 9` empties |
| `END_FAST_EMPTIES` | 6 | `end_fast` (null window) or `solve_shallow` (with a window) from 6 empty squares down |
| `END_ETC_MIN_EMPTIES` | 12 | Enhanced transposition cutoff from 12 empty squares |
| `END_MPC_STAGES`, `END_MPC_MIN_EMPTIES` | 6, 16 | Timed selective-endgame confidence stages (`kSelectiveStages = {1, 2, 4}`) at 16+ empty squares (`try_end_probcut`) |
| `SEL_END_MPC_MIN_EMPTIES` | 14 | Selective endgame `try_end_probcut` remains active down to 14 empty squares when `end_mpc_stage > 0` |
| `YBWC_END_MIN_EMPTIES`, `SPLIT_MAX_SLAVES`, `SPLIT_MIN_MOVES_TODO` | 14, 4, 2 | YBWC splits at root (`empties > 14`) and interior nodes (`empties > 14`) with up to 4 slaves and >= 2 remaining moves |
| `ORDER_OFFSET`, `ORDER_MOBILITY`, … | 38, 35, … | Egaroucid's move-ordering weights (`move_ordering.hpp`), see [Move ordering](#move-ordering-above-13-empty-squares) |
| `ORDER_HASH_MOVE` | 10,000,000 | The ordering value of the stored best move: always first |

The solver uses these tables:

| Table | File | Contents |
|---|---|---|
| Endgame transposition table | [search/table.hpp](../Stello.Cpp/src/search/table.hpp) | **Unified lockless 4-way Hyatt-XOR table** ([chapter 07](07-transposition-table.md), `ENDGAME_TT_TAG = 2`). Always stores `depth = empties` and `selectivity = sub_sel`, where `sub_sel = (empties < SEL_END_MPC_MIN_EMPTIES) ? SEL_EXACT : req_sel` (`< 14e` always requires and publishes `SEL_EXACT`) |
| `LocalTable` | [endgame/local.hpp](../Stello.Cpp/src/endgame/local.hpp) | 7 rows of 1,024 slots, one row for each number of empty squares from 6 to 12. Each slot (`LocalEntry`) holds a position (`own`, `opponent`) and a `lower` and an `upper` bound. A new result simply replaces the old one |
| Stable edges | [endgame/stable.cpp](../Stello.Cpp/src/endgame/stable.cpp) | Single `std::array<uint8_t, 256U * 256U>` (`65,536` bytes / 64 KiB `g_edge_table`) with a lock-free `acquire` guard (`noexcept`, initialized by `stable::init`) |
| `FLIP_NEIGHBOURS` | [endgame/bits.hpp](../Stello.Cpp/src/endgame/bits.hpp) | For each square, the neighbours through which a move there can flip something. A square with no opponent disc there is skipped without computing the flips |
| `RAYS` | `endgame/bits.hpp`, `bits_avx2.hpp`, `bits_avx512.hpp` | Ray masks for `flips` across `Portable`, WASM `-msimd128`, `V3` AVX2, and `V4` 256-bit EVEX zero-ZMM (`Kernel<CpuTier>`) |
| `QUADRANT_BIT` | `endgame/bits.hpp` | The quadrant of each square as one bit (a1–d4, e1–h4, a5–d8, e5–h8), for parity |
| `STABILITY_THRESHOLD_NWS`, `STABILITY_THRESHOLD` | `endgame/bits.hpp` | By the number of discs on the board: how high α (null window) or β (with a window) must be before the stable-disc cutoff is tried |
| `PORTABLE_LAST_LINES`, `PORTABLE_CF`, `simul_last_flip_bmi2` | [endgame/bits.hpp](../Stello.Cpp/src/endgame/bits.hpp), [bits_avx2.hpp](../Stello.Cpp/src/endgame/bits_avx2.hpp), [last_impl.hpp](../Stello.Cpp/src/endgame/last_impl.hpp) | Simultaneous `P` and `O` last-square flip count lookups (`uint16_t` `(2*O_flips << 8) | (2*P_flips)`) used by `last1` |

`EndMove` holds a move during a search: its `square`, its `flips`, its ordering `value`, and `replies`, the opponent's legal moves after it. `replies` is computed once for ordering and handed down to the child, so the child does not generate its moves again. `LEGAL_UNDEFINED` (the four centre squares, which can never be legal moves) marks "not computed yet".

### Egaroucid's tables on Stello's bitboards

Egaroucid numbers the squares the other way round: in its bitboards, bit 63 is a1; in Stello's, bit 0 is a1 ([chapter 02](02-board-and-squares.md)). Reversing the 64 bits maps square $i$ to $63 - i$, which turns the board **half a turn** (a1 ↔ h8, h1 ↔ a8).

Othello is the same after a half turn, and so is every table in the solver: the flip neighbours, the quadrants, the corners, the stable edges and the masks of the legal-move and potential-mobility code. So the adapted code works directly on Stello's bitboards, and the move numbers it returns are Stello's. Nothing is converted. The parity tests check that `flips` and `legal_moves` give identical results across C# (`Bitboards.cs`) and all C++20 tiers (`Portable`, `V3`, `V4`; [chapter 03](03-rules-and-move-generation.md)).

### The flips of a move

`flips` in [endgame/bits.hpp](../Stello.Cpp/src/endgame/bits.hpp) (plus `bits_avx2.hpp` / `bits_avx512.hpp`, [chapter 03](03-rules-and-move-generation.md)) computes the discs a move flips with the 8 ray masks (`RAYS`) without loops along a ray:

- **The 4 rays towards higher squares:** the first such square is the lowest set bit of `ray & !opponent`, isolated with `x & -x`.
- **The 4 rays towards lower squares:** it is the highest set bit, `1 << 63 >> lzcnt(x | 1)`, without a branch. If every square of the ray is an opponent disc, the `| 1` gives a1, which is then either not on the ray or an opponent disc, so the test for an own disc fails. That test is turned into a mask of all ones or all zeros instead of a branch.

## Algorithm

### When the solver runs

The solver is the second half of the search, in `Kernel::iterate` ([search/engine_impl.hpp](../Stello.Cpp/src/search/engine_impl.hpp)), which `SearchEngine::search` runs:

- **In timed modes (`TimePerMove`, `TimePerGame`),** the iterative deepening loop ([chapter 06](06-midgame-search.md)) runs its midgame iterations as long as the iteration ends with more than 7 empty squares (`ENDGAME_DISTANCE`). At 16 or more empty squares (`END_MPC_MIN_EMPTIES`), `iterate()` then runs three full-window `[-64, +64]` selective endgame passes (`kSelectiveStages = {1, 2, 4}`, confidence 74 % → 88 % → 98 % via `try_end_probcut` down to `SEL_END_MPC_MIN_EMPTIES = 14`, staying in `end_deep` down to `10` empties) within the midgame soft budget before handing over to exact `WLD -> Exact`.
- **With a game clock (`TimePerGame`),** `estimate_wld_ms` checks whether exact WLD can finish within the solver's time share (`time::for_solver`, up to half the remaining clock capped at 4× the midgame hard limit, chapter 09). If not, it returns the last selective pass's disc-maximizing `Heuristic` move instead of spending half the clock on an unsolvable WLD search. With a time per move it keeps the budget of the midgame search.
- **In fixed-depth and solve modes (`FixedDepth`, `Solve`):** `FixedDepth` (and `Solve` with `selective = false`) skips selective endgame (`end_mpc_stage = 0`) and runs WLD → Exact straight after midgame warm-up (`SOLVE_ORDERING_LOOKS = 6` in `Solve`). In selective `Solve` from `SOLVE_MPC_MIN_EMPTIES = 20`, depth-adaptive selective pre-search stages (`<=22: {1}`, `23–25: {1, 2}`, `26–29: {1, 2, 3}`, `>=30: {1, 2, 3, 4}`) warm the unified TT and compute an estimate `mpc_est`. `Solve` then computes root stability bounds (`[root_stab_lo, root_stab_hi]`), starts a `±2` even-parity aspiration window `[est - 2, est + 2]` around `mpc_est` with up to `4` retries (`step = (retry == 0) ? 8 : 130`), and finishes with a single bounded `ScoreKind::Exact` pass over `(dom_lo - 1, dom_hi + 1)` (it never falls back to WLD). In timed modes, `root_stab_lo/hi` clamping applies unconditionally, Stage-4-seeded Pass-2 `Exact` `±2` aspiration runs when `has_stage4_est`, fail-lows guard against scrambling root move order, and `beta` is clamped to `min(65, root_hi + 1)`. Across passes, `iterate` also checks a two-entry `SEL_EXACT` root TT witness shortcut for instant exact reuse (bypassed for `FixedDepth` and `only_moves`), `solve_root` stores root `SEL_EXACT` entries guarded by `max_skipped_hi`, and completed root scout fail-high witnesses are preserved if wide PVS unwinds on `Abort::Stop`. During selective passes, `LocalTable` allows exact writes at `empties <= SEL_END_LOCAL_EMPTIES` (`9`) since ProbCut stops below `14e`.

### Final score

When neither side can move, the score is the disc difference $d$ = own − opponent, with the $e$ empty squares given to the winner:

$$\text{score} = \begin{cases} d + e & \text{if } d > 0 \\ d - e & \text{if } d < 0 \\ 0 & \text{if } d = 0 \end{cases}$$

This is the standard tournament rule, and it is how the FFO test values are counted. `final_score` computes it from the two bitboards; `score_with_empties` and `score_with_odd_empties` compute it from the side to move's discs alone, without branches (Egaroucid's `end_evaluate`).

### Two passes

```mermaid
flowchart TD
    Start["Midgame iterations done<br/>(or the 6 ordering iterations in solve mode)"] --> WLD["Pass 1: solve_root with the window (−1, 1)"]
    WLD --> Draw{"Result = 0?"}
    Draw -- "yes" --> DrawDone["Exact: a draw"]
    Draw -- "no" --> Time{"Time for another pass?"}
    Time -- "no" --> WLDDone["Return win or loss (ScoreKind.WinLossDraw)"]
    Time -- "yes" --> Win{"Result > 0?"}
    Win -- "yes, a win" --> WinWin["Pass 2: window (result − 1, 65)"]
    Win -- "no, a loss" --> LossWin["Pass 2: window (−65, result + 1)"]
    WinWin --> Exact["Return the exact score (ScoreKind.Exact)"]
    LossWin --> Exact
```

- **Pass 1** only has to prove "at least +1", "at most −1" or "exactly 0". Many more cutoffs happen than with a full window.
- Because the search is fail-soft, the result of pass 1 is a **bound**: after a win a lower bound, after a loss an upper bound. Pass 2 searches only the range that is still possible.
- "Time for another pass" uses the soft limit of the time budget. In solve mode and at a fixed depth, pass 2 always runs.
- If pass 1 finds a loss and the midgame search had a best move, that move is kept: all moves lose, and the midgame move gives the opponent the most chances to go wrong.

### The root of the solver

`solve_root` searches the root moves in their current order with principal variation search (PVS): the first move with the full window, the others with a null window, and again with the window if they turn out better. It reports progress after each root move, with the number of empty squares as the depth. It stops as soon as a move reaches β; in pass 1 that is the first winning move. Every new best move goes to the front of the root list, so pass 2 starts with the move pass 1 found.

`solve_child` chooses the routine for a root move: `end_null` for a null window, `end_window` otherwise.

### The layers

The routine that searches a position depends on the number of empty squares $e$ and on the window:

```mermaid
flowchart TD
    Root["solve_root: the root moves"] -- "first move,<br/>or a re-search" --> PV{"end_window:<br/>e ≤ 6?"}
    Root -- "other moves" --> NW{"end_null: e?"}
    PV -- "no" --> Window["end_window: PVS with a window"]
    Window -- "first child" --> PV
    Window -- "other children" --> NW
    PV -- "yes" --> Shallow["solve_shallow, solve_last2, solve_last"]
    NW -- "14 or more" --> Deep["end_deep"]
    NW -- "7 to 13" --> Local["end_local (7 to 13 exact,<br/>7 to 9 selective)"]
    NW -- "5 or 6" --> Fast["end_fast (5 and 6)"]
    NW -- "4 or fewer" --> Shallow
    Deep -- "children at 13 (or 9 selective)" --> Local
    Local -- "children at 6" --> Fast
    Fast -- "children at 4" --> Last["last4, last3, last2, last1"]
```

Each routine searches its children one empty square lower and hands a position to the next layer as soon as it falls into that layer's range: `end_deep` calls `end_local` at 13 (exact) or 9 (selective), and `end_local` calls `end_fast` directly at 6 (`end_simple` was removed in Stello 7.0). A null-window search with 4 or fewer empty squares at once is only possible at the root; it uses `solve_shallow`.

| Routine | Empty squares | Window | Table | Stable discs | Move ordering |
|---|---|---|---|---|---|
| `end_window` | 7 or more | (α, β), PVS | endgame table, ETC from 12 | on β | hash move, then mobility, potential mobility and the pattern evaluation after 0–2 plies |
| `end_deep` | 14 or more (10+ selective) | null | endgame table, ETC | on α | hash move searched first, then mobility and pattern evaluation (`SP04` deferred 1-ply scoring in `16–31e`) |
| `end_local` | 7 to 13 (7 to 9 selective) | null | local table (incl. `<= 9e` selective writes) | on α | `edax_fast_value` (replies, mover corner stability, potential mobility, square value, parity) |
| `end_fast` | 5 and 6 | null | none | on α | moves on lone empty squares first; no sorting |
| `last4` … `last1` | 4 to 1 | null | none | none | lone empty squares first (XMM fast paths on V3/V4) |
| `solve_shallow` | 6 or fewer | (α, β) | none | none | squares in odd quadrants first |

### Above 13 empty squares

This part, `end_window` and `end_deep`, has the shape of Egaroucid's midgame search, which is also its solver above 13 empty squares, but it is written on Stello's endgame transposition table and ordered by Stello's pattern evaluation ([chapter 04](04-evaluation.md)). `end_window` searches the principal-variation nodes with a window; `end_deep` does the null-window searches. Both follow the same steps:

1. **Count the node.** Every 1,024 nodes, check the time and the stop signals (see [Stopping](#stopping-progress-and-move-now)).
2. **Generate the legal moves.** Without a move: if the opponent could not move either, return the final score; otherwise pass, with the same number of empty squares. `end_deep` gets the moves from its parent if the parent computed them for ordering.
3. **The stable-disc cutoff** (not right after a pass). The opponent's stable discs can never become ours, so the best possible score is $64 - 2 \cdot \text{stable}$. If that is at or below α, the node fails low at once. `end_window` also lowers β to it. The discs are only counted when α (or β) is at least `STABILITY_THRESHOLD_NWS` (`STABILITY_THRESHOLD`) for the number of discs on the board, because below that the cutoff almost never works.
4. **Look up the endgame table.** In `end_window`, an exact entry is returned, a lower bound raises α, an upper bound lowers β, and if then α ≥ β the stored value is returned. In `end_deep`, a stored lower bound above α or upper bound at or below α decides the node (an exact value is both). Otherwise the stored move becomes the hash move.
5. **Compute the flips of every move once.** If a move takes all of the opponent's discs, the game is won 64–0 at once (the wipe-out test).
6. **Enhanced transposition cutoff (ETC)** from 12 empty squares: the position after each move is looked up first. A child with a stored upper bound or exact value $v$ (from the opponent's point of view) and $-v$ above α (`end_deep`) or at least β (`end_window`) proves the cutoff without any search. In `end_deep`, a child with a stored lower bound or exact value and $-v \le \alpha$ fails low, so it is marked as done; the best of these values and its move become the node's best so far, so the move stored with an upper bound is the move that gave it.
7. **`end_deep`: the hash move first.** The stored best move is searched before the others are ordered. If it already fails high, ordering the others is not needed.
8. **Order the moves** (below) and search them. `end_window` uses PVS; `end_deep` stops at the first move that scores above α.
9. **Store the result** in the endgame table with the number of empty squares as depth: `Lower`, `Exact` or `Upper` in `end_window`, `Lower` or `Upper` in `end_deep`.

#### Move ordering above 13 empty squares

The ordering value of a move combines the opponent's replies after it and the value of the position after it. With $W$ = twice the opponent's moves plus their corner moves (`weighted_moves`), $P$ = the opponent's potential mobility (empty squares next to our discs, `potential_mobility`) and $v$ = the value of the child for the opponent, in discs:

In `end_window`:

$$(38 - W) \cdot 35 + (38 - P) \cdot 17 + (64 - v) \cdot (269 + 94\,d)$$

In `end_deep`:

$$(38 - W) \cdot 17 + (64 - v) \cdot (7 + 25\,d)$$

$v$ comes from incremental evaluation via `disc_score_after_move<Tier>` in `14–15`e `end_deep` (`depth = 0`) and `16+`e `ordering_value(depth == 1)` (building `PatternState` once at the parent node and updating only the flipped squares per child), or `ordering_value` for `depth >= 2` (`end_window`, `d = min(floor(e / 8), 2)`). In nonselective `16–31`e `end_deep` (`depth == 1`, `!hash_move_searched`, `>= 2` undone moves), **Stello 7.0 `SP04` deferred 1-ply reply scoring** aborts remaining replies once `17 * weighted_replies + 32 * v >= best_full_penalty`, marking `deferred_mask`, and rescores marked siblings from scratch only if move 0 fails to cut. `swap_next_best` picks the best remaining move before each search; equal values keep their order.

### 7 to 13 empty squares (`end_local`)

In Stello 7.0, `end_simple` was removed and unified into `end_local`, which now handles the entire `7–13` empty range (exact) or `7–9` empty range (selective), dispatching directly to `end_fast` at `6` empties (`child_is_fast = (next_empties <= END_FAST_EMPTIES)`), with zero pattern evaluation or main TT access.

It starts with the node count, the stable-disc cutoff, the legal moves, a `LocalTable` pre-probe even when `count == 1`, and the wipe-out test. With more than one move, it goes through the moves once:

1. **Look up the child in the local table** (the row for one empty square fewer). A stored lower bound above α decides the node at once. A stored upper bound at or below α means the move fails low: it is marked as done.
2. **Count the opponent's replies** $R$ and potential mobility (`legal_and_potential`, corners weighted twice).
3. **A move with at most one reply is searched at once.** It is cheap, and it often decides the node.
4. Otherwise the move gets its unified **`edax_fast_value`** ordering score (with `parity_w = (empties < 12) ? 8 : 4`):
   `(36 - weighted_replies) * (1 << 15) + edax_corner_stability(child_opponent) * (1 << 11) + (36 - pot_mob) * (1 << 5) + EDAX_SQUARE_VALUE[square] + parity_bonus` (using the **mover's** post-move corner stability).

Then the remaining moves are searched, best value first, until one scores above α. The moves already decided in the first pass are left out of this sort. After each search, when `allow_local_write = (s.end_mpc_stage == 0) || (empties <= SEL_END_LOCAL_EMPTIES)` (`<= 9` empties), the local table slot of the child gets the result as a bound. Because exact bounds are true facts about the position, the local table is never cleared during a game (only by `clear_hash`).

**Parity.** In a region with an odd number of empty squares, the player who moves there first can usually also make the last move there, which is an advantage at the end. Squares in odd quadrants are therefore tried earlier.

### 5 and 6 empty squares

`end_fast` does not sort at all. After the stable-disc cutoff it tries the moves in two groups: first the moves on **lone empty squares** (empty squares with no empty neighbour, `lone_empties`), then the others. It returns at the first move that scores above α. At 5 empty squares, the children are searched by `last4`.

### The last 4 empty squares: `last4` … `last1`

These routines have no move lists. Each one gets the empty squares as square numbers and tries them in a fixed order:

- **`last4`** puts the lone empty squares first. **`last3`** puts a square that has no empty neighbour among the true **3-empty** mask (`empties3 = (1ULL << p0) | (1ULL << p1) | (1ULL << p2)`) first.
- On `V3` and `V4`, **`last4_fast_xmm` / `last3_fast_xmm` / `last2_fast_xmm`** run XMM `[own, opp]` vectorized paths and batch node/eval flushing through `LastStats`.
- A square is only tried if `FLIP_NEIGHBOURS` shows an opponent disc next to it in a direction that can flip.
- A pass is handled inside the routine: the roles swap, the sign of the score flips, and α becomes $-\alpha - 1$. If neither side can move, the score is computed with the empty squares given to the winner.
- **`last1`** does not play the last move. It computes both `P` and `O` flip counts simultaneously in one `uint16_t` `(2*O_flips << 8) | (2*P_flips)` lookup via `simul_last_flip_portable` (`PORTABLE_LAST_LINES`, `PORTABLE_CF`) or 3-lookup `simul_last_flip_bmi2`.

### Principal-variation nodes with 6 or fewer

With a window, the last 6 empty squares are searched by `solve_shallow`, `solve_last2` and `solve_last` in [endgame/search_impl.hpp](../Stello.Cpp/src/endgame/search_impl.hpp). They are Stello's own and do plain alpha-beta without any table. `solve_shallow` tries the empty squares directly in two groups: first the squares in quadrants with an odd number of empty squares, then the others; a square that flips nothing is skipped. `solve_last2` tries the two last squares directly, and `solve_last` plays the last square for whichever side can.

![A position with six empty squares, Black to move. The board is divided into four quadrants: a1–d4 has one empty square (a1), e1–h4 two (g1, h1), a5–d8 three (a6, b6, b8) and e5–h8 none. The squares in the odd quadrants are tried first: a1, a6, b6, b8, then g1 and h1.](images/parity-quadrants.svg)

In this position `solve_shallow` tries a1, (a6), b6, (b8), g1 and h1; a6 and b8 are skipped because they flip nothing. The best move is a1, and Black loses by 8 discs.

### Stopping, progress and Move Now

- **Every 1,024 counted nodes** the solver calls `check_abort` through the shared `Searcher::count_node` path. Recursive nodes and explicit passes use the same counter, including ordering and last-square searches. If at least 100 ms have passed since the last progress report, it first sends one (a "heartbeat") with the root move being searched and the best move so far. Then it checks the stop signals (`StopSignal`) and the time.
- **Stop** (cancel) ends the search with `SearchError::Cancelled` and no result; the C# wrapper turns it into `OperationCanceledException` ([chapter 09](09-time-control.md)). **Move Now** or the hard time limit unwinds the search via **`throw Abort`** (`STELLO_ABORT_EXCEPTIONS=ON`, default C++20 builds), which `Kernel::run` catches; it returns the best move found so far, and a score only as far as it is proven. If that happens in pass 1, the result is the midgame move, a win found so far (`WinLossDraw`; one winning move proves the win), or a move found to draw, as a `Heuristic` 0 (a later move could still win); a loss found so far is not kept (a later move could still be better), so with no midgame result before the solve (8 empty squares or fewer) the result is the first ordered move with kind `None` and no score. In pass 2 it is the result of pass 1 with its move: the scores found so far in pass 2 are only bounds until every root move is searched (3.1; before, a stopped pass reported them as `Exact`, see [the 3.1 findings](../Plans/making-stello-3-1-findings.md#phase-1-real-bugs)).
- **In the web app** the engine is the **C++20 code compiled to WebAssembly via Emscripten**, in a Web Worker ([engine-worker.js](../Stello.Net/Stello.Web/wwwroot/js/engine-worker.js)) that cannot receive messages while it searches ([chapter 14](14-app-integration.md)). The page sets a signal in a `SharedArrayBuffer` instead, and `HostStopSignal` in [wasm_exports.cpp](../Stello.Cpp/src/wasm/wasm_exports.cpp) reads it with `Atomics.load` at each check, so Stop and Move Now answer within about a millisecond even during a long solve. Its `ProgressPoster` forwards a report to the page at most every 100 ms, unless the depth or the best move changed.

## Threads in the solver

With more than 1 thread the solver splits its nodes over the threads with YBWC, as the midgame search does ([chapter 06](06-midgame-search.md#ybwc)). The machinery is the same dynamic `SplitNode` / `WaveSplitNode` Helpful Master pool; only the nodes that split and the way a child is searched are the solver's own.

- **The tables.** All threads share the unified endgame transposition table ([chapter 07](07-transposition-table.md#sharing-the-table-between-threads)). Each thread has its own local table for 6 to 12 empty squares, in its `ThreadState`, so the many small nodes near the end never touch shared memory. `clear_hash` clears the local tables of all threads.
- **Where nodes split.** Both `solve_root` (`empties > YBWC_END_MIN_EMPTIES`), `end_window` ([search_impl.hpp](../Stello.Cpp/src/endgame/search_impl.hpp#L349)) and `end_deep` ([search_impl.hpp](../Stello.Cpp/src/endgame/search_impl.hpp#L687)) split after the first searched child whenever children have **14 or more empty squares** (`YBWC_END_MIN_EMPTIES = 14`, lowered from 16 in Stello 5.0, [evolution 14](stello-evolution/14-stello-5-0-speed-threads-search-and-book.md)). In `end_deep`, the stored hash move counts as the first child whether or not it raised the best score; ETC cutoffs/fail-lows do not count. Attaching the active split point lets any helper fail-high interrupt local siblings immediately (brother cut), while waiting threads emit progress heartbeats via `maybe_report_heartbeat()`.
- **No Lazy SMP in exact solve.** Midgame helpers stop before the solver starts, leaving all workers free for YBWC (pure YBWC with 0 Lazy SMP helpers beat 1–3 solve helpers across 4–16 threads on `FFO #40–49`).
- **Stello 7.0 final `solve-bench` (`clang-release`, `32 MiB`, `hb=19`, large pages on, 100 % exact moves and scores):**
  - `FFO #40–49`: **`7.59–7.73 s`** (`553.6M` N, `1t`), **`1.41–1.43 s`** (`8t`), **`1.18–1.23 s`** (`16t`).
  - `FFO #50–59`: **`190.31 s`** (`12.891B` N, `1t`), **`28.38 s`** (`8t`), **`24.66 s`** (`16t`).
  - Combined `#40–59`: **`197.90 s`** (`1t`, `67.94M` nps), **`29.81 s`** (`8t`, `485.51M` nps, `6.64×`), **`25.89 s`** (`16t`, `616.07M` nps, `7.64×`). (See [Release notes](16-release-notes.md#equal-hash-ffo-4059-solver-comparison-0-wrong-scores-across-48-runs) for the 8-engine comparison.)

FFO #40–49 in solve mode, through the C# wrapper, every score and move correct (phase 7, [findings](../Plans/making-stello-3-findings.md#numbers-through-the-wrapper-machine-idle)); Egaroucid's own C++ solver (hash bits 21) on the same machine for comparison:

| Threads | Stello 3.0 | Speed-up | Lazy SMP alone (YBWC off) | Egaroucid C++ | Speed-up |
|---:|---:|---:|---:|---:|---:|
| 1 | 25.6 s | 1.00× | | 11.46 s | 1.00× |
| 4 | 12.9 s | 1.98× | 24.3 s | 4.39 s | 2.61× |
| 8 | 7.8 s | 3.29× | 23.5 s | 2.76 s | 4.15× |
| 16 | 6.45 s | 3.97× | 23.7 s | 2.36 s | 4.86× |

Egaroucid gains more from threads; part of the gap may be that it also splits at the root ([evolution 11](stello-evolution/11-phases-5-9-threads.md#what-comes-next)). The C# port of Egaroucid is single-threaded.

The final measurement of 3.0, position by position (3 November 2026, one pass each, results [1 thread](../Plans/benchmark-results/v3final-solve-bench-40-49-t1.json), [8](../Plans/benchmark-results/v3final-solve-bench-40-49-t8.json), [24](../Plans/benchmark-results/v3final-solve-bench-40-49-t24.json)):

| Position | Empty squares | 1 thread | 8 threads | 24 threads |
|---|---:|---:|---:|---:|
| #40 | 20 | 0.23 s | 0.10 s | 0.10 s |
| #41 | 22 | 0.28 s | 0.08 s | 0.08 s |
| #42 | 22 | 0.44 s | 0.16 s | 0.16 s |
| #43 | 23 | 0.91 s | 0.20 s | 0.25 s |
| #44 | 23 | 0.30 s | 0.11 s | 0.14 s |
| #45 | 24 | 6.30 s | 1.63 s | 1.35 s |
| #46 | 24 | 1.19 s | 0.34 s | 0.35 s |
| #47 | 25 | 0.66 s | 0.25 s | 0.29 s |
| #48 | 25 | 6.77 s | 2.23 s | 1.53 s |
| #49 | 26 | 8.77 s | 2.70 s | 2.31 s |
| **Total** | | **25.8 s** | **7.81 s** (3.30×) | **6.56 s** (3.93×) |
| Nodes per second | | 42.6 M | 205.8 M | 260.5 M |

The threads search more nodes than 1 thread (FFO #49: 382 M with 1, 599 M with 8), since a brother handed out before a cutoff is found is wasted work; the speed-up comes from searching them at the same time. The small positions gain least: at 20–23 empty squares few nodes have children with 16 or more.

## Worked examples

### Ordering at 7 to 13 empty squares (`end_local`)

In Stello 7.0, `end_local` replaces the old `end_simple` formula with **`edax_fast_value`** across all `7–13` empties: `(36 - weighted_replies) * (1 << 15) + edax_corner_stability(child_opponent) * (1 << 11) + (36 - pot_mob) * (1 << 5) + EDAX_SQUARE_VALUE[square] + parity_bonus` (with `parity_w = (empties < 12) ? 8 : 4`). Any move leaving at most one reply is still searched immediately without sorting.

### Ordering above 13 empty squares

Two moves at a null-window node, both with the opponent's value after the move $v$ (in discs):

| Move | Opponent's replies | $W$ | $v$ | Value at 14 or 15 empty squares ($d = 0$) | Value from 16 empty squares ($d = 1$) |
|---|---|---:|---:|---:|---:|
| A | 5, one on a corner | 11 | −4 | $27 \cdot 17 + 68 \cdot 7 = 935$ | $27 \cdot 17 + 68 \cdot 32 = 2635$ |
| B | 3, no corner | 6 | +2 | $32 \cdot 17 + 62 \cdot 7 = 978$ | $32 \cdot 17 + 62 \cdot 32 = 2528$ |

With few empty squares mobility decides and B goes first. From 16 empty squares the value after a 1-ply search weighs much more, and A goes first.

### The stable-disc cutoff

A null-window search at 14 empty squares (50 discs) with α = 30. The threshold for 50 discs is 28, so the stable discs are counted. If the opponent has 11 stable discs, the best possible score is $64 - 22 = 42 > 30$: no cutoff. If it has 18, the best possible score is $64 - 36 = 28 \le 30$: the node fails low with 28, without a search.

### The FFO positions

`solve-bench` solves FFO #40–49 exactly in solve mode, on one thread (Intel i7-12850HX laptop, one CPU pinned with `taskset`, the fastest of 3 passes, measured on 2 November 2026, [result](../Plans/benchmark-results/v3p2-solve-bench-40-49.json)):

| Position | Empty squares | Exact score | Move | Nodes | Time |
|---|---:|---:|---|---:|---:|
| #40 | 20 | +38 | a2 | 12.6 M | 0.23 s |
| #41 | 22 | 0 | h4 | 12.5 M | 0.28 s |
| #42 | 22 | +6 | g2 | 22.5 M | 0.44 s |
| #43 | 23 | −12 | c7 | 33.4 M | 0.90 s |
| #44 | 23 | −14 | d2 | 11.5 M | 0.31 s |
| #45 | 24 | +6 | b2 | 306.7 M | 6.29 s |
| #46 | 24 | −8 | b3 | 49.9 M | 1.23 s |
| #47 | 25 | +4 | g2 | 30.7 M | 0.66 s |
| #48 | 25 | +28 | f6 | 237.7 M | 6.87 s |
| #49 | 26 | +16 | e1 | 382.2 M | 8.88 s |
| **Total** | | | | **1.10 G** | **26.1 s** |

- All scores and moves are correct (#43 has two best moves, c7 and g3). That is about 42 M nodes per second; Egaroucid's own solver, in the C# port, takes 25.6 s.
- The nodes, moves and scores are exactly those of Stello 2.0's C# solver, which took 46.8 s ([result](../Plans/benchmark-results/v2-final-solve-bench-40-49.json), [evolution 10](stello-evolution/10-phases-0-4-the-engine-in-rust.md)). Since 3.1, `end_deep` stores the move of the best ETC fail-low (above), which changes the move ordering of later visits even on one thread: #43 takes 33,446,615 nodes instead of 33,415,521 and #44 11,515,148 instead of 11,480,338, with the same scores and moves; #40–42 are unchanged.
- In the web app (the same Rust code in WebAssembly, in Chromium), FFO #40–44 take 2.61 s at 35.4 M nodes per second, FFO #41 (22 empty squares) 0.34 s, and a position from a game with 22 empty squares 0.26 s ([findings](../Plans/making-stello-3-findings.md#gate-p3-release-aot-publish-in-headless-chromium-served-with-coopcoep-and-brotli)).

How the solver was developed, and the ideas that were tried and dropped, are in [evolution 06](stello-evolution/06-phase-3-the-endgame-solver.md); how the Rust port was made faster with the same nodes is in [evolution 10](stello-evolution/10-phases-0-4-the-engine-in-rust.md).

## Design notes

- **Win/loss/draw first (with seeded aspiration in selective `Solve`).** Solving unseeded with a full `[-64, +64]` window was slower on FFO #40–49. From `20`+ empties in selective `Solve`, depth-adaptive selective pre-search seeds narrow `±2` even-parity aspiration clamped by root stability bounds (with up to 4 retries and a final bounded `Exact` pass); on non-selective or `< 20`e solves, WLD runs first directly.
- **The root order matters most.** In solve mode `SOLVE_ORDERING_LOOKS = 6` short midgame iterations warm the unified TT and order root moves first (plus `RootMoveBounds` pruning across passes).
- **Two kinds of table.** Above 13 empty squares (`10+` in selective mode) the nodes are few and expensive, so the large unified endgame transposition table, ETC, `SP04` deferred 1-ply reply scoring (`16–31e`), and incremental `PatternState` ordering pay off. Below that (`<= 13`e exact, `<= 9`e selective), `end_local` uses only the local table and fast Edax-style mobility/corner/parity ordering; selective passes allow exact `LocalTable` writes at `empties <= SEL_END_LOCAL_EMPTIES` (`9`).
- **No pattern evaluation at 7–13 empty squares.** Using Stello's zero-eval `edax_fast_value` ordering preserves high leaf throughput while cutting FFO nodes noticeably.
- **Fail-soft everywhere.** A null-window search returns the best bound it found, not just α or α + 1. That makes stored bounds tighter and lets subsequent passes start from tight root bounds (`RootMoveBounds`).
- **Selective endgame stages vs exact TT.** The unified TT always stores `depth = empties` and `selectivity = sub_sel`, where **`sub_sel = (empties < SEL_END_MPC_MIN_EMPTIES) ? SEL_EXACT : req_sel`**, so `< 14e` entries always require and publish `SEL_EXACT`, and exact probes at `14+`e never accept selective MPC entries.
- **Node and evaluation counts.** Unified recursive/pass node counting runs through the shared abort check; [stello-v3-signatures.txt](../Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt) pins all 100 midgame signatures and 5 FFO `#40–44` signatures (**`90,118,472`** nodes total: `9,256,898 + 11,128,544 + 22,200,429 + 39,622,524 + 7,910,077`).
- **Threads split, they do not race.** In the solver every thread works on a different part of the same proof (YBWC, `YBWC_END_MIN_EMPTIES = 14`, `SPLIT_MAX_SLAVES = 4`, `SPLIT_MIN_MOVES_TODO = 2`), instead of Lazy SMP racing.
- **Licence.** The adapted files carry Egaroucid's copyright and are GPL-3.0, as noted in their module comments.

## Where in the code

| File | Main members |
|---|---|
| [search/engine.hpp](../Stello.Cpp/src/search/engine.hpp), [engine_impl.hpp](../Stello.Cpp/src/search/engine_impl.hpp) | C++20 solver entry (`iterate`, `solve_root`, `solve_iteration`, `estimate_wld_ms`), `YBWC_END_MIN_EMPTIES` (14), `SPLIT_MAX_SLAVES` (4), `SPLIT_MIN_MOVES_TODO` (2), `SOLVE_ORDERING_LOOKS` (6), `SOLVE_MPC_MIN_EMPTIES` (20), `SEL_END_MPC_MIN_EMPTIES` (14), `SEL_END_LOCAL_EMPTIES` (9), `END_MPC_MIN_EMPTIES` (16), `RootMoveBounds` |
| [endgame/search_impl.hpp](../Stello.Cpp/src/endgame/search_impl.hpp), [last_impl.hpp](../Stello.Cpp/src/endgame/last_impl.hpp) | `end_window`, `end_deep` (`SP04` deferred 1-ply reply scoring), unified `end_local` (`7–13`e), `end_fast`, `solve_shallow`, `try_end_probcut`, `last4`–`last1` (incl. `last4/3/2_fast_xmm` & `LastStats`) |
| [endgame/bits.hpp](../Stello.Cpp/src/endgame/bits.hpp), [bits_avx2.hpp](../Stello.Cpp/src/endgame/bits_avx2.hpp), [bits_avx512.hpp](../Stello.Cpp/src/endgame/bits_avx512.hpp), [stable.cpp](../Stello.Cpp/src/endgame/stable.cpp), [local.hpp](../Stello.Cpp/src/endgame/local.hpp) | Tri-tier `Portable` / WASM `-msimd128` / `V3` AVX2 / `V4` 256-bit EVEX zero-ZMM move/flip generators, 64 KiB `g_edge_table`, `PORTABLE_LAST_LINES`/`PORTABLE_CF`/`simul_last_flip_bmi2`, and thread-local `LocalTable` |
| [SearchLimits.cs](../Stello.Net/Stello.Engine/SearchLimits.cs), [search/limits.hpp](../Stello.Cpp/src/search/limits.hpp) | `SearchLimits.Solve` (C#), `SearchLimits` (C++) |
| [SearchEngine.cs](../Stello.Net/Stello.Engine/SearchEngine.cs) | The C# wrapper that the apps and tools call; cancel and Move Now set the engine's signals ([chapter 14](14-app-integration.md)) |
| [wasm_exports.cpp](../Stello.Cpp/src/wasm/wasm_exports.cpp), [engine-worker.js](../Stello.Net/Stello.Web/wwwroot/js/engine-worker.js) | The web app's C++20 WebAssembly engine: `HostStopSignal` reads the page's stop signal at every abort check; `ProgressPoster` |
| Preserved: [Stello.Rust/stello-core/src/endgame/search.rs](../Stello.Rust/stello-core/src/endgame/search.rs), [Stello.Engine.V2/Endgame](../Stello.Net/Stello.Engine.V2/Endgame) | Frozen Rust 3.1 (`engine=stello-v3`) and C# 2.0 (`engine=stello-v2`) references |
| Source: [Egaroucid.Engine/EndSearch.cs](https://github.com/cjp-dev/Stello/blob/v7.0/Stello.Net/Egaroucid.Engine/EndSearch.cs), [Stability.cs](https://github.com/cjp-dev/Stello/blob/v7.0/Stello.Net/Egaroucid.Engine/Stability.cs) | The C# port of Egaroucid's endgame search and stability code that the last 13 empty squares were adapted from |

## Tests

- **C++20 (`ctest` across 5 presets):** [search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp) and [threads_tests.cpp](../Stello.Cpp/tests/threads_tests.cpp) verify `stello-v3-signatures.txt` (incl. FFO `#40–44`), Gate EG7 / `SP04` deferred scoring, `SEL_EXACT` `< 14e` TT rules, selective `LocalTable` writes at `<= 9e`, `end_local` unification, `last3` 3-empty mask, XMM fast paths, multi-thread exact solves, and Move Now / cancel handling.
- **C# ([EndgameTests.cs](../Stello.Net/Stello.Engine.Tests/EndgameTests.cs)):** runs the **C++20 solver** through the wrapper (FFO `#40–44`, 112 `endgame.c` positions, 40 random 8-empty endgames, 300 random `57–60`-ply positions, 30 `14–18`-empty positions, fixed-depth handoff, Move Now on FFO `#49`).
- **WASM Node:** [engine.test.mjs](../Stello.Cpp/tests/wasm/engine.test.mjs) and [engine-mt.test.mjs](../Stello.Cpp/tests/wasm/engine-mt.test.mjs) verify exact solves and Move Now in both WebAssembly packages (`20/20`).

## Further reading

- [Evolution 03](stello-evolution/03-the-egaroucid-port.md): the C# port of Egaroucid that the solver was adapted from.
- [Evolution 06](stello-evolution/06-phase-3-the-endgame-solver.md): how the solver was developed and measured.
- [Evolution 10](stello-evolution/10-phases-0-4-the-engine-in-rust.md): how the initial Rust port matched 2.0's nodes, before later search changes updated the counters.
- [Egaroucid on GitHub](https://github.com/Nyanyan/Egaroucid): `src/engine/endsearch_nws.hpp`, `endsearch_nws_last_generic.hpp`, `stability_cutoff.hpp`, `move_ordering.hpp`.
- [The FFO endgame test suite – radagast.se](http://radagast.se/othello/ffotest.html): the positions, their correct scores and moves.
- [Writing an Othello program – Gunnar Andersson](http://radagast.se/othello/howto.html): the "Endgame" section explains why move ordering decides everything.
- [Enhanced Transposition Cutoff – Chess Programming Wiki](https://www.chessprogramming.org/Enhanced_Transposition_Cutoff).
- [Young Brothers Wait Concept – Chess Programming Wiki](https://www.chessprogramming.org/Young_Brothers_Wait_Concept), and [evolution 11](stello-evolution/11-phases-5-9-threads.md) for how the threads were added to the solver and measured.
- [Glossary](17-glossary.md) and [References](18-references.md).

---

Previous: [07 Transposition table](07-transposition-table.md) · Next: [09 Time control](09-time-control.md)
