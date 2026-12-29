# 05 – Move ordering

[Back to the index](README.md)

## In short

Alpha-beta search (chapter 06) is fastest when the best move in each position is searched first: then the other moves are refuted quickly and whole branches are cut off. The engine cannot know the best move in advance, so it guesses. The move stored in the hash table from an earlier search always comes first. For the other moves the midgame search has two orderings:

- **Near the horizon** (`look` < 4, the last 4 plies before the leaves) it splits by window type:
  - **One-unit-window scouts (`beta - alpha == 1`) at `look = 0, 1, 2`** try a legal TT hash move first and then iterate through five static square-group bit masks (`STATIC_CELL_PRIORITY`: corners, center 4×4, outer-mid/edges, C-squares, X-squares), without sorting all siblings or updating the response table.
  - **Wider windows and `look = 3`** use the generic shallow path: replies that worked well against the opponent's last move before (the *response table*), then a fixed value per square that prefers corners and avoids the squares next to empty corners.
- **Further from the horizon** (`look` ≥ 4) a good order saves whole subtrees, so each move is scored by the opponent's mobility, potential mobility and the pattern evaluation after it, as Egaroucid does.

This chapter describes the ordering of the midgame search; the endgame solver has its own ordering (chapter 08).

## Data structures

| Name | Type | Contents |
|---|---|---|
| `BASE_SQUARE_SCORES` | `std::array<int8_t, 64>` (constant) | The static value of each square (C++ `scores[100]`) |
| `CORNER_AREAS` | 4 × `CornerArea` | For each corner: the two C-squares, the edge square beyond each C-square, and the X-square |
| `MoveOrdering::responses_` | `std::unique_ptr<std::array<int32_t, 2 * 64 * 64>>` | For each replying colour, each previous move and each reply: a score (C++ `humres`/`comres`) |
| `STATIC_CELL_PRIORITY` | `std::array<uint64_t, 5>` (in `search/engine_impl.hpp`) | Static 5-group bit-mask order for `beta - alpha == 1` scouts at `look <= 2`: corners, center 4×4, outer-mid/edges, C-squares, X-squares |
| `EVALUATION_ORDER_MIN_LOOK` | 4 (in `search/engine_impl.hpp`) | From this `look` on, `search_inc_deep` uses inline evaluation ordering instead of `order` |
| `ORDER_OFFSET`, `ORDER_MOBILITY`, `ORDER_POTENTIAL_MOBILITY`, `ORDER_VALUE` | 38, 35, 17, 269 (in `search/engine.hpp`) | Egaroucid's weights of the evaluation ordering (`move_ordering.hpp`), shared with the solver |

The static square values: corners 127, X-squares −64, C-squares −32, the other edge squares 22 or 11, and small values inside the board.

![Two heat maps. Left: the static square values, 127 on the corners, −64 on the X-squares, −32 on the C-squares. Right: the values after the squares next to the corners are recomputed for Black, with Black on a1 and White on h8 and f8.](images/square-values.svg)

## Algorithm

### Ordering the moves of one position

`MoveOrdering::order(moves, hash_move, previous_move, player, board)` in [search/ordering.cpp](../Stello.Cpp/src/search/ordering.cpp) sorts the list of legal moves in place:

```mermaid
flowchart TD
    Start["Legal moves, in square order a1 ... h8"] --> Hash{"Hash move given<br/>and in the list?"}
    Hash -- "yes" --> Front["Swap it to the front"]
    Hash -- "no" --> Resp
    Front --> Resp{"Previous move known?"}
    Resp -- "yes" --> Sort1["Sort the rest by their response score<br/>for (player, previous move)"]
    Sort1 --> Keep["Keep the moves with a score > 0 in that order"]
    Keep --> Squares
    Resp -- "no" --> Squares["Sort the remaining moves<br/>by square value for this position"]
    Squares --> Done["Ordered list"]
```

All sorting uses `sort_descending`, a stable sort: moves with the same key keep their square order. This makes the search deterministic. It is a *rank sort*: each move goes straight to its place, which is the number of keys that are higher than its own, or equal and before it in the list. That takes $n^2$ comparisons, but the comparisons are added up without branches, so the processor never mispredicts one, and the lists of Othello are short (usually fewer than 20 moves). The result is the same order as the insertion sort of C# 2.0 (`SortDescending`).

### Square values for this position

`square_scores` starts from the static values and recomputes the squares next to each corner, from the point of view of the side to move:

| Corner is … | C-squares | X-square |
|---|---|---|
| owned by the side to move | 34 each | 24 |
| owned by the opponent | 32 if the opponent also owns the next edge square beyond the C-square, otherwise −32 | −16 |
| empty | −16 each | −64 |

Next to an own corner, the C- and X-squares are safe and become good moves. Next to an empty corner they are dangerous, because they can give the opponent the corner. Next to an opponent's corner a C-square is good only if it connects to the opponent's edge discs, so that the move cannot easily be flipped back.

### The response table

After each move `move` has been searched, the search records the opponent's best reply `reply` in the table (`record_response`):

- **+4** if the reply refuted the move (the move's score did not rise above alpha);
- **+1** otherwise.

The row is chosen by the replying colour and the move it replied to, so the table learns "after this move, that reply is strong". When the same move appears again elsewhere in the tree, the reply is tried early (`order` with `previous_move`). The table is cleared at the start of every search (`clear_responses`), so it only holds knowledge from the current search. This idea is often called a *killer response* or *counter-move* heuristic.

### Evaluation ordering in deeper nodes (`search_inc_deep`)

At nodes with `look` ≥ 4 (`EVALUATION_ORDER_MIN_LOOK`), `Kernel<Tier>::search_inc_deep` in [search/engine_impl.hpp](../Stello.Cpp/src/search/engine_impl.hpp) handles ordering inline (the standalone `order_by_evaluation` helper in the same file is kept unused):

1. **ETC first (`did_etc = (ply < s.hash_get_height)`):** probes child positions in the transposition table before scoring any move and caches `cached_flips[idx]`; returns immediately on a beta cutoff.
2. **Single-move bypass (`move_count == 1`):** skips evaluation ordering completely.
3. **Hash-move-first lazy evaluation (`hash_move >= 0`):** searches the hash move *before* evaluating or sorting the remaining siblings. If it fails high (`best >= beta`), zero sibling evaluations or sorts run; if `move_count == 2`, the lone remaining move also skips ordering.
4. **Inline `eval_and_sort`:** scores the remaining moves with Egaroucid's weights (`move_ordering.hpp` at depth 0):

$$\text{key} = 35\,(38 - r) + 17\,(38 - p) - 2.69\,v$$

   - $r$ is the opponent's mobility: 2 per legal reply, plus 1 more for each corner reply (`endgame::bits::weighted_moves`, Egaroucid's `get_weighted_n_moves`), obtained from fused `legal_and_potential` (and cached in `sorted_replies` to pass as `known_legal` to `search_inc`);
   - $p$ is the opponent's potential mobility (`legal_and_potential`, Egaroucid's `get_potential_mobility`);
   - $v$ is the pattern evaluation for the opponent in 1/100 disc (`sum_eval_after_move` — or `SiblingBaseline` delta evaluation on non-WASM `Portable` when `eval_count >= 3` — plus `mobility_bonus_for_discs` and `eval::clamp_pattern_score`, counting each key as a node and an evaluation); $2.69\,v$ is 269 per disc.

   `(sorted_moves, sorted_flips, sorted_replies)` are sorted together descending by key via inline branchless rank sort.
5. **ABDADA in-flight deferral (Stello 7.0):** on multi-threaded null-window nodes (`s.inflight != nullptr && beta - alpha == 1 && look >= 6`), moves after the first whose child is currently in flight on another thread (`s.inflight->is_in_flight(...)`) are deferred to a second pass (`deferred_idx`).

The response table is not used in these nodes, although replies are still recorded there: with response moves before evaluated moves the search was weaker. Below `look` 4 the cheap ordering is used, because an evaluation per move costs too much so near the leaves. Why these limits were chosen, and the other orderings that were tried, is told in [evolution 08](stello-evolution/08-phase-5-the-search.md).

### Where the ordering is used

- At `look < 4` in the midgame search: one-unit-window (`beta - alpha == 1`) scouts at `look = 0, 1, 2` try a legal TT hint first and then scan the five static square-group bit masks (`STATIC_CELL_PRIORITY`) without calling `MoveOrdering::order` or `record_response`; wider windows (`beta - alpha > 1`) at `look < 4` and all windows at `look = 3` still call `MoveOrdering::order` with the hash move and the opponent's last move (chapter 06), while deeper nodes (`look >= 4`) use the evaluation ordering above.
- At the root, `order` runs once at the start of a search, without a hash move or a previous move, so only by square value; after that, the root list is reordered by the search itself: each move that becomes the best is moved to the front for the next iteration (chapter 06).
- The endgame solver does not use `MoveOrdering`. It uses Egaroucid's keys with the same weights: mobility, potential mobility and the evaluation after a small search in the larger nodes, mobility and parity near the end (chapter 08).

## Worked example

In the midgame position of [chapter 04](04-evaluation.md#a-midgame-position), Black has eight legal moves. Suppose the position is a node near the horizon (`look` < 4), where `order` is used. The square values for this position (a1 is White's, h1 and h8 are empty, a8 is empty):

| Move | e2 | f4 | g5 | a6 | f6 | f7 | b8 | c8 |
|---|---|---|---|---|---|---|---|---|
| Square value | −5 | 1 | −5 | 22 | 12 | −8 | −16 | 22 |

- **Without a hash move or a previous move** (as at the root): `a6 c8 f6 f4 e2 g5 f7 b8`. a6 and c8 have the same value and keep their square order; so do e2 and g5.
- **With hash move f4, and responses recorded after White's last move a4** (e2 refuted a move before: 4; g5 was the best reply once: 1): `f4 e2 g5 a6 c8 f6 f7 b8`. The hash move comes first, then the moves with a response score, then the rest by square value.

b8 is last: it is a C-square next to the empty corner a8.

## Design notes

- **Cheap and simple near the leaves.** `order` uses no search and no evaluation, only a hash lookup, a table lookup and a few comparisons, because it runs at most nodes. Only the deeper nodes, where a good order saves a whole subtree, pay for an evaluation per move.
- **Bug fixed.** In C++, after sorting by response score, the code read the response of the wrong square (the −11 offset of the legacy numbering was missing). The .NET port read the right entry, and the C++20 engine (plus preserved Rust 3.1) does too.
- **One table per colour.** C++ had one table for the computer and one for the human. Since the .NET port there is one per colour, which is the same while one side is the computer, and also correct when the engine searches for both sides (self-play, book learning).
- **No global state.** The dynamic square values are computed into a local array instead of overwriting a global table, and the response table belongs to the search engine (a `MoveOrdering` in each `SearchEngine`).
- **The same weights as the solver.** The evaluation ordering and the endgame solver's ordering share the constants `ORDER_OFFSET`, `ORDER_MOBILITY`, `ORDER_POTENTIAL_MOBILITY` and `ORDER_VALUE` and the counting functions in `endgame::bits`, so both follow Egaroucid's `move_ordering.hpp` in the same way.

## Where in the code

| File | Main members |
|---|---|
| [search/ordering.hpp](../Stello.Cpp/src/search/ordering.hpp), [search/ordering.cpp](../Stello.Cpp/src/search/ordering.cpp) | `MoveOrdering` (`order`, `record_response`, `clear_responses`), `BASE_SQUARE_SCORES`, `CORNER_AREAS`, `square_scores`, `sort_descending` |
| [search/engine_impl.hpp](../Stello.Cpp/src/search/engine_impl.hpp), [search/engine.hpp](../Stello.Cpp/src/search/engine.hpp) | `EVALUATION_ORDER_MIN_LOOK`, `STATIC_CELL_PRIORITY`, `eval1_nws`, `eval2_nws`, `search_inc`, `search_inc_deep` (inline `eval_and_sort` + ABDADA deferral), `ORDER_*`, and the calls to `order` and `record_response` |
| [endgame/bits.hpp](../Stello.Cpp/src/endgame/bits.hpp), [endgame/bits_avx2.hpp](../Stello.Cpp/src/endgame/bits_avx2.hpp), [endgame/bits_avx512.hpp](../Stello.Cpp/src/endgame/bits_avx512.hpp) | `weighted_moves`, `potential_mobility`, `legal_and_potential_avx2`, `legal_and_potential_avx512` |
| Rust 3.1 (preserved): [search/ordering.rs](../Stello.Rust/stello-core/src/search/ordering.rs) | The preserved Rust 3.1 equivalent |
| C# 2.0 (frozen): [Search/MoveOrdering.cs](../Stello.Net/Stello.Engine.V2/Search/MoveOrdering.cs), [SearchEngine.cs](../Stello.Net/Stello.Engine.V2/SearchEngine.cs) | `Order`, `SquareScores`, `RecordResponse`, `SortDescending` (an insertion sort); `OrderByEvaluation` |
| C++: [Sort.cpp](../Stello%20C++/BRAIN/Sort.cpp) | `sortlist`, `simsort`, `scores` |

## Tests

- [search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp) (`ctest`): `ordering_sort_and_responses`, `phase4_3a1_nws_kernels_parity`, and `stello_v3_all_105_signatures_match_baseline` (current Stello 7.0 1-thread signature baseline in `stello-v3-signatures.txt`).
- Through the search: in a plain alpha-beta search the ordering only affects speed, not the result; with Multi-ProbCut and the hash table it can change which cuts are made, and so the score a little, but never the legality of the move. Any change of the order would change the node counts, so the recorded 2.0 signatures (move, score and nodes of 100 midgame searches and 5 solves, in [StelloV2Tests.cs](../Stello.Net/Stello.Engine.Tests/StelloV2Tests.cs)) check the frozen ordering. The other search tests check determinism (`FixedDepth_IsDeterministic` in [SearchEngineTests.cs](../Stello.Net/Stello.Engine.Tests/SearchEngineTests.cs)), playing strength in [StrengthTests.cs](../Stello.Net/Stello.Engine.Tests/StrengthTests.cs), and endgame speed in [EndgameTests.cs](../Stello.Net/Stello.Engine.Tests/EndgameTests.cs).

## Further reading

- [Alpha-Beta – Chess Programming Wiki](https://www.chessprogramming.org/Alpha-Beta): the section "Savings" explains why the best move first gives the most cutoffs.
- [Writing an Othello program – Gunnar Andersson](http://radagast.se/othello/howto.html): the section "Move ordering" describes killer responses in Othello (after an X-square move, try the corner first).
- [Egaroucid on GitHub](https://github.com/Nyanyan/Egaroucid): `src/engine/move_ordering.hpp`, the source of the evaluation ordering and its weights.

---

Previous: [04 Evaluation](04-evaluation.md) · Next: [06 Midgame search](06-midgame-search.md)
