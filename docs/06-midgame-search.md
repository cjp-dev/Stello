# 06 – Midgame search

[Back to the index](README.md)

## In short

To choose a move, the engine looks ahead: it tries its moves, the opponent's replies, its answers to those, and so on, and evaluates the positions at the end of each line with the pattern evaluation (chapter 04). The best move is the one that leads to the best position when both sides play their best. This is **minimax**; Stello writes it as **negamax** with **alpha-beta pruning**, which skips lines that cannot change the result. The search runs **iteratively deeper**: first 1 ply, then 2, then 3, until the time is used. **Principal variation search** tries the first move with the full window and later moves with a null window; at the root, depths 1–3 use full windows for every move. It is helped by the hash table and its **enhanced transposition cutoff** (chapter 07), move ordering (chapter 05), an **extension** at the horizon and a **selective search**, Multi-ProbCut, that cuts off positions a shallow search shows to be clearly outside the interesting range, with an error model fitted on Stello's own searches. When the end of the game is near enough, the endgame solver takes over (chapter 08).

With more than 1 thread, the other threads help: scaled **Lazy SMP** helpers (`lazy_smp_helpers = (workers + 2) / 4`: `0` of `1` worker at 2 threads, `1` of `2–5` workers, `2` of `6–9`, `3` of `10–13`, `4` of `14–17`), which search the root a few plies deeper into the shared unified hash table (with completed-root consensus voting in timed modes), and the rest take over the later moves of a node once its first move has been searched (**YBWC**, via dynamic stack-allocated `SplitNode` / `WaveSplitNode` Helpful Master work-stealing). With 1 thread no pool is used ([Threads](#threads)).

## Data structures

`SearchEngine` keeps what lives from search to search; one running search is a `Searcher`, which borrows the engine's tables and holds the counters of that search. An engine runs one search at a time; the app keeps one engine for the whole game, so the hash table survives from move to move.

| Field of `SearchEngine` | Contents |
|---|---|
| `table_` | One unified lockless 4-way Hyatt-XOR transposition table (chapter 07), shared by all threads (`midgame_table()` and `endgame_table()` both return `table_`) |
| `inflight_` | Persistent L2-resident `std::unique_ptr<InFlightTable>` (`8,192` slots / `64 KiB`, `search/inflight.hpp`) for multi-thread non-`Solve` ABDADA deferral |
| `main` | The calling thread's `ThreadState`: the solver's small table of bounds, `EndgameState::local` (chapter 08), and the move ordering with the response table (chapter 05) |
| `pool` | The worker threads for searches with more than 1 thread, and the thread count they were started for ([Threads](#the-thread-pool)) |
| `spawner` | How the pool starts its threads: `std::thread`, or Web Workers in the threaded web build (`set_spawner`) |
| `options` | The `SearchOptions`: `pattern`, another evaluation instead of the built-in `EvalWeights::built_in()` (chapter 04), and the switches `selective`, `probcut_percent`, `soft_time_percent` and `ybwc` |
| `probcut_errors` | Multi-ProbCut's margin $t\,\sigma$ in 1/100 disc for each disc count and depth, or `nullptr` when `selective` is off |
| `end_probcut_errors` | Selective endgame's margin $t\,\sigma_{\text{end}}$ by confidence stage (1–6) and empty squares (chapter 08), or `nullptr` when `selective` is off |
| `clock`, `iteration_done` | The clock (`std::chrono::steady_clock`, or the browser's, set with `set_clock`; chapter 09) and the callback after each iteration |

| Field of `Searcher` | Contents |
|---|---|
| `pattern` | The evaluation this search uses |
| `midgame_table`, `endgame_table`, `inflight`, `endgame`, `ordering` | References to the shared unified table, `InFlightTable`, and this thread's `ThreadState` |
| `helpers` | The pool and what the other threads need, in a search with more than 1 thread; empty with 1 thread and in the Lazy SMP helpers |
| `root_split_point`, `current_split_entry`, `ybwc` | Active split point / entry for Helpful Master stealing and sibling early-abort ("brother cuts"), and whether a search may split its nodes |
| `owner_abort_state`, `heartbeat_owner`, `owner_active` | Owner-published atomic stop/cancel broadcast so workers elide `clock()` / `StopSignal` calls (chapter 09) |
| `root_restricted`, `root_empties`, `tpg_move`, `last_iter_nodes`, `pending_exception` | Root search context, `TimePerGame` dynamic budget state (`TpgMoveState`), and worker callback exception propagation |
| `node_sink`, `node_source`, `flushed_nodes` | Shared node accounting flushed every `65,536` nodes plus at `Helpers::finish` |
| `probcut_level`, `end_mpc_stage` | Active Multi-ProbCut recursion depth (`0..PROBCUT_MAX_LEVEL`, allowing one recursive midgame ProbCut level `< 2`; outer selective endgame requires `0`, while `try_end_probcut`'s shallow verifier intentionally runs at `1` so inner midgame ProbCut remains available), and the active selective-endgame stage (`0` for exact solves, chapter 08) |
| `start`, `hard_limit_ms`, `soft_time_percent` | When the search started, the hard time limit, and the soft share of the time (chapter 09) |
| `nodes`, `evaluations` | Counters, reported in `SearchInfo` and `SearchResult` |
| `hash_get_height`, `hash_put_height` | How far from the root the midgame hash table is used |
| `stop`, `progress` | The stop signals (cancel and Move Now, a `StopSignal`) and the progress callback of the running search |
| `report_…`, `last_heartbeat_ms` | The last reported state, repeated as a heartbeat when no report was sent for 100 ms (chapter 09) |

| Constant | Value | Meaning |
|---|---|---|
| `INFINITY_SCORE` | 32 767 | Larger than any score |
| `ROOT_WINDOW` | 32 664 | The root window is (−32 664, 32 664) |
| `WIN_SCORE` | 32 600 | A finished game scores ±(32 600 + disc difference) |
| `PATTERN_UNITS_PER_DISC` | 100 | Scores are in 1/100 disc |
| `ENDGAME_DISTANCE` | 7 | Switch to the solver when the search would reach 7 or fewer empty squares |
| `SOLVE_ORDERING_LOOKS` | 6 | In solve mode, 6 midgame iterations warm the TT and order the root moves first |
| `EVALUATION_ORDER_MIN_LOOK` | 4 | From `look` = 4 the moves are ordered inline by evaluation in `search_inc_deep` (chapter 05) |
| `MIDGAME_ETC_MIN_LOOK` | 4 | From `look` = 4 the children's hash entries are tried first (ETC, chapter 07) |
| `PROBCUT_MIN_LOOK` | 2 | Multi-ProbCut is tried from `look` = 2, a depth of 3 plies |
| `PROBCUT_MAX_LEVEL` | 2 | Multi-ProbCut recursion cap (`probcut_level < 2`, allowing one extra midgame ProbCut level) |
| `DEFAULT_PROBCUT_PERCENT` | 100 | Its t × 100: a cut needs the shallow search to be t = 1.0 standard deviations outside the window |
| `PROBCUT_PRE_CHECK_OFFSET` | 400 | 4 discs: the static evaluation must already be within 4 discs of that margin, and at least 1 disc beyond the bound, before the shallow search is tried |
| `PROBCUT_SCORE_LIMIT` | 32 000 | No Multi-ProbCut near won or lost scores |

**Scores** are in 1/100 disc from the point of view of the side to move: `evaluate_leaf` (through `eval::pattern_score`) converts the pattern evaluation's units (**1/16 disc** in the built-in `P5.1` file) to 1/100 disc and caps it at ±64 discs (±6 400) (chapter 04). A finished game scores ±(32 600 + disc difference), with the empty squares given to the winner, so every won game is better than any evaluation.

**Depth.** The code uses the C++ convention `look`: the remaining depth *after* the current move. A search with `look` = *n* looks *n* + 1 plies ahead, and the leaves are evaluated in the move loop of the node with `look` = 0.

## Algorithm

### Negamax with alpha-beta

In negamax, a position's score for the side to move is the maximum over its moves of the *negated* score of the position after the move (which is from the opponent's point of view):

$$\operatorname{score}(p) = \max_{m\ \in\ \text{moves}(p)} \big( -\operatorname{score}(p \cdot m) \big)$$

where $p \cdot m$ is the position after move $m$, and a position at the depth limit gets its evaluation. Alpha-beta passes a window (α, β) down the tree:

- α is the score the side to move is already sure of from an earlier move; a move that cannot beat α need not be searched exactly.
- β is the most the opponent will allow; as soon as a move reaches β, the opponent will avoid this position, so the other moves need not be searched: a **cutoff**.

A child is searched with the window (−β, −α). Stello's search is **fail-soft**: it returns the best score it found even when that is outside the window, which gives the hash table tighter bounds.

The picture shows a depth-2 search for Black in the midgame test position (the one used in [SearchEngineTests.cs](../Stello.Net/Stello.Engine.Tests/SearchEngineTests.cs)). At this depth none of the search's extras is active: the root searches every move with the full window (`look` ≤ 2), there is no Multi-ProbCut (`look` < 2) and no enhanced transposition cutoff or evaluation ordering (`look` < 4), so it is plain alpha-beta. Each row is a black move with White's replies; the leaves are scored by the pattern evaluation for Black, in 1/100 disc, and White picks the lowest.

![Four rows, one per black move f3, a3, c6 and a4, each with the evaluated white replies, in 1/100 disc. f3 gives −737. a3 is cut off after its fifth reply, e3 = −925, skipping seven replies. c6 gives 112, the new best. a4 is cut off after its first reply c1 = −237, skipping eleven.](images/alpha-beta-tree.svg)

With these four root moves in this order and the replies in square order, alpha-beta evaluates 28 leaves instead of the 46 of a full minimax (over all 11 moves, a full minimax evaluates 123). In the real search, the depth-1 iteration has already moved the best move, c6, to the front, so α is 112 from the first move on and the other moves are refuted sooner; the replies are also tried in square-value order, because the response table holds nothing yet for a root move that has not been searched at this depth and the hash table is not read at ply 1 in a depth-2 iteration (chapter 05). The depth-2 iteration then needs only 21 evaluations. Both find c6 with score 112 (+1.12 discs).

### The search as a whole

`SearchEngine::search(board, player, limits, progress, stop, only_moves)`; the C# `SearchEngine.Search(board, player, limits, progress, cancellationToken, moveNowToken, onlyMoves)` that the apps and tools call passes its arguments on to it (chapter 14):

```mermaid
flowchart TD
    Start["search(board, player, limits, ...)"] --> Moves{"Legal moves?"}
    Moves -- "none" --> Pass["Return a pass (ScoreKind.None)"]
    Moves -- "exactly one" --> One["Return it at once (ScoreKind.None)"]
    Moves -- "several" --> Prep["Clear the response table,<br/>order the root moves"]
    Prep --> Solve{"limits = Solve?"}
    Solve -- "yes" --> Order4["search_root at 1 to 6 plies,<br/>warm TT & order root moves"]
    Order4 --> WLD
    Solve -- "no" --> Near{"Would the next depth reach<br/>7 or fewer empty squares?"}
    Near -- "no" --> Root["search_root at the next depth"]
    Root --> Stop{"Depth or soft time<br/>limit reached?"}
    Stop -- "no" --> Near
    Stop -- "yes" --> Done["Return the best move"]
    Near -- "yes" --> WLD["Endgame solver (chapter 08):<br/>TT reuse / selective pre-search,<br/>WLD, then exact"]
    WLD --> Done
```

With `only_moves`, only the given moves are searched, even a single one (used by book learning, chapter 11). A single legal move is not searched, unless the limit is `Solve` or `only_moves` is given. In solve mode the midgame iterations at 1 to 6 plies (`SOLVE_ORDERING_LOOKS`, fewer if the position is too near the end) warm the TT and order the root moves for the solver; their scores are not the result. Before entering the solver, `iterate` also checks a two-entry `SEL_EXACT` root TT witness shortcut for instant exact reuse (bypassed for `FixedDepth` and `only_moves`). If the time runs out or "Move Now" is used at any point, the search unwinds and returns the best move found so far (chapter 09).

### Iterative deepening

The loop runs `look` = 0, 1, 2, … as long as $\text{empties} - 1 - \text{look} > 7$, that is, as long as the search ends with more than 7 empty squares on the board. After each iteration it stops if the depth limit (fixed depth) or the soft time limit (the other modes) is reached. Searching depth 1, 2, 3, … sounds wasteful, but each iteration fills the hash table and reorders the root moves for the next one, and the deeper searches are so much bigger that the small ones hardly count. After each iteration the callback set with `set_iteration_done`, if any, gets the depth and the score (the C# wrapper's internal `IterationDone` sets it); the trainer's `mpc` command uses it to record every iteration's score for the Multi-ProbCut fit.

### The root: principal variation search

`search_root` searches every root move:

- The first move with the full window; the other moves, once the search is deeper than 3 plies (`look` > 2), with a **null window** (−α − 1, −α). A null-window search is fast because it only answers "better than α or not?". If a move turns out better, it is searched again with the full window. If a confirming wide PVS re-search unwinds on `Abort::Stop`, `search_root` preserves the completed scout fail-high witness `(mv, scout)`.
- With `TimePerGame`, a score drop ≥ 150 centidiscs on move 0 (`look >= 7`) triggers `TpgMoveState::extend(14, 10)` (chapter 09).
- With YBWC active at `look >= 5`, remaining root moves are split through `WaveSplitNode`.
- After each root move, a `SearchInfo` is reported (depth, current move, best move, score, nodes, evaluations, time).
- Each move that becomes the new best is recorded; at the end they are moved to the front of the root list in that order (`move_to_front`), so the next iteration starts with the latest best move (C++ `put_in_front`).

### One node

`Kernel<Tier>::search_inc` (and `search_inc_deep` for `look >= 4`), which returns the score and the best move:

```mermaid
flowchart TD
    N["search(board, player, look, ply, alpha, beta)"] --> Scout{"beta - alpha == 1 and look in {0, 1}?"}
    Scout -- "yes" --> ShallowNws["Dedicated eval1_nws / eval2_nws:<br/>pass/forced check, TT probe (no TT write at look 0),<br/>hash move then STATIC_CELL_PRIORITY masks"]
    Scout -- "no" --> Count["Count the node; every 1024 nodes<br/>check time, cancel and Move Now"]
    Count --> Legal{"Legal moves?"}
    Legal -- "none, and none for the opponent" --> Over["Return the game-over score"]
    Legal -- "none, opponent can move" --> PassNode["Pass: search the opponent<br/>with the same look"]
    Legal -- "yes" --> Hash{"Hash entry with a legal move,<br/>enough depth and a usable bound?"}
    Hash -- "yes" --> HashCut["Return the stored value"]
    Hash -- "no" --> Sel{"look ≥ 2 and<br/>probcut_level < 2?"}
    Sel -- "yes" --> SelTest["Multi-ProbCut:<br/>a shallow search clearly<br/>above beta or below alpha?"]
    SelTest -- "yes" --> SelCut["Return beta or alpha"]
    SelTest -- "no" --> Look2Nws{"look == 2 and beta - alpha == 1?"}
    Look2Nws -- "yes" --> Static2["Static priority loop:<br/>hash move then STATIC_CELL_PRIORITY masks,<br/>store eligible TT bound"]
    Look2Nws -- "no" --> Ext["Single reply at look 0: look = 1"]
    Ext --> Etc{"look ≥ 4 and a child's stored<br/>bound already reaches beta?"}
    Etc -- "yes" --> EtcCut["Store parent TT cutoff (cost = 0)<br/>and return (ETC)"]
    Etc -- "no" --> Order["Order the moves (chapter 05):<br/>look ≥ 4: hash move, then evaluation<br/>wider look < 4 or look = 3: hash move, responses, square values"]
    Order --> Loop["For each move:<br/>look = 0: evaluate the child<br/>otherwise: search the child with look − 1<br/>(PVS: later moves with a null window first)"]
    Loop --> Cut{"score ≥ beta?"}
    Cut -- "yes" --> Store
    Cut -- "no, more moves" --> Loop
    Cut -- "no, done" --> Store["Store the result in the hash table"]
    Store --> Ret["Return the best score"]
```

Some details:

- **One-unit-window scouts (`look` = 0, 1, 2; `beta - alpha == 1`) vs the generic shallow path.** Null-window scouts at `look = 0` (`eval1_nws`), `look = 1` (`eval2_nws`), and `look = 2` bypass `MoveOrdering::order`, response-table sorting, and per-child `record_response` updates. Each tries a legal TT hint first and then iterates through the five static bit masks in `STATIC_CELL_PRIORITY` (`eval1_nws` and `eval2_nws` also run directly on `beta - alpha == 1 && look <= 1`). `eval1_nws` reads the TT (`ply <= hash_get_height`) when eligible and skips TT writes (`hash_put`), while `eval2_nws` and the `look = 2` NWS loop keep eligible TT reads and writes. Wider windows (`beta - alpha > 1`) at `look < 4` and all windows at `look = 3` continue through the generic shallow search and response table.
- **Leaves are evaluated in the parent's loop.** When `look` is 0, child positions are evaluated directly via `Kernel::eval_after_move_score_bounded` (using `raw_skip_threshold` and recognizing leaf wipeouts `move_flips == other` → `WIN_SCORE + 64`, chapter 04), for the side to move there, and negated. Each evaluated leaf counts as a node and an evaluation.
- **In-flight ABDADA tracking (`look >= 5` / `look >= 6`).** On multi-thread non-`Solve` searches, `InFlightTable::Guard` marks active positions at `hash_put && look >= 5`, and `search_inc_deep` defers null-window (`beta - alpha == 1 && look >= 6`) sibling moves whose children are already in flight to a second pass.
- **Hash-move-first lazy evaluation ordering (`search_inc_deep`).** When `hash_move >= 0`, `search_inc_deep` searches the hash move before evaluating or sorting the remaining moves; if it cuts off (`>= beta`), the siblings are never evaluated. On non-WASM `Portable`, `SiblingBaseline` delta evaluation accelerates sibling scoring (chapter 05).
- **Counting and stopping.** Counted recursive nodes and explicit passes use `count_node`, which checks the stop signals and hard time limit at the 1,024-node threshold. Exact terminal-score evaluations count as evaluations too; Stello 3.1 made these counts and checks consistent across search and solver paths ([findings](../Plans/making-stello-3-1-findings.md#item-9-consistent-node-and-evaluation-counts)).
- **Passes** do not use up depth: the opponent is searched with the same `look`.
- **Extension.** A position with only one legal move at the horizon (`look` = 0) is searched one ply deeper (`look` = 1), so a forced reply is not judged by a static evaluation (including `eval1_nws`, which recurses directly on 1-move nodes). The generic path stores the result in the hash table with the original `look`; `eval1_nws` does not write to the TT.
- **The response table** is updated after every searched child in the generic and deep paths (chapter 05), not inside the one-unit-window `look <= 2` scouts.
- **Enhanced transposition cutoff** from `look` = 4 (`MIDGAME_ETC_MIN_LOOK`), where the children are within the hash table's read height: the children's hash entries are looked up before the moves are ordered; a child whose stored upper bound already refutes it stores the parent's lower-bound TT entry (`cost = 0` when `hash_put` is enabled) and ends the node ([chapter 07](07-transposition-table.md#use-in-midgame-search-and-endgame-solver)).
- **The hash table** is read only at plies ≤ `look` − 1 and written only at plies ≤ `look` of the current iteration, the same heights as in C++; so it is used in the upper part of the tree, where each entry saves the most work. A hash move is only used if it is legal in the position (chapter 07).
- **PVS in every node.** The first move is searched with the full window, the others with a null window and again with the full window if they turn out better, as at the root. A node that already has a null window searches all its moves with it. The measurements behind this choice are in [evolution 08](stello-evolution/08-phase-5-the-search.md).

### Selective search

Stello uses **Multi-ProbCut** (Buro), as Egaroucid does ([evolution 03](stello-evolution/03-the-egaroucid-port.md)): a shallow search predicts the result of the deep one, and when the prediction is clearly outside the window, the deep search is skipped.

At a node with depth $d$ = `look` + 1 ≥ 3 (`try_probcut` and `probcut_searches`), after the hash table lookup and before the moves are generated into a list:

1. The shallow depth is about half, with the same parity (`probcut_shallow_depth`): $s = 2\lfloor d/4 \rfloor + (d \bmod 2)$, so 3 → 1, 4 → 2, 7 → 3, 10 → 4, 13 → 7.
2. The error margin is $e = \lceil t \cdot \max(0.5,\ \sigma(n, s, d)) \cdot 100 \rceil$ in 1/100 disc, with $t$ = 1.0 (`DEFAULT_PROBCUT_PERCENT`) and $n$ the number of discs on the board. `probcut_errors` computes it once per engine for every disc count and depth.
3. **A cheap test first:** the static evaluation must be at least $\beta + \max(100,\ e - 400)$, that is, within 4 discs of the margin and at least 1 disc above β. Only then does a null-window search to depth $s$ test whether the position scores at least $\beta + e$. If so, the node returns β. The same is done below α: static evaluation at most $\alpha - \max(100,\ e - 400)$, then a test against $\alpha - e$, and the node returns α.
4. The shallow search is an ordinary node search (same ply, same previous move, the same hash table); `ProbCutGuard` increments `probcut_level` so midgame ProbCut remains enabled up to `probcut_level < PROBCUT_MAX_LEVEL` (allowing one recursive level) while selective endgame `try_end_probcut` requires `probcut_level == 0`.
5. Near won and lost scores it is not used: the cut above β is only tried when $\beta + e < 32\,000$, the cut below α only when $\alpha - e > -32\,000$ (`PROBCUT_SCORE_LIMIT`).

**The error model** comes from Stello's own searches. `Stello.Trainer`'s `mpc` command searched test positions without selectivity at every depth up to min(13, empties − 8) and fitted a weighted least-squares formula over the spread of deep minus shallow results. In Stello 5.0–6.0, `detail::make_probcut_errors` ([engine.cpp](../Stello.Cpp/src/search/engine.cpp#L35)) picks the error model matching the loaded evaluation:

- For Stello's `egaroucid16` / `stello16` / `stello17` + mobility evaluations (trained on `3,900` valid rows, `14..52` discs, confirmed unchanged on clean `Split.Mpc` `39,248` pairs), in discs with $x = n / 64$:
  $$\sigma(n, s, d) = 0.9972 + 5.1252\,x - 2.8746\,x^2 - 0.5219\,s + 0.2280\,d$$
- For plain `egaroucid16` (without mobility): $\sigma = 0.9172 + 5.0552\,x - 2.4951\,x^2 - 0.5569\,s + 0.2567\,d$.
- For `plus15` (the 11,700-position fit from Stello 2.0–4.0): $\sigma = 1.8871 + 2.9543\,x + 0.0660\,x^2 - 0.6749\,s + 0.2778\,d$.

How $t$ = 1.0 was chosen for Multi-ProbCut is told in [evolution 08](stello-evolution/08-phase-5-the-search.md), and the 5.0 refits and experiments in [evolution 14](stello-evolution/14-stello-5-0-speed-threads-search-and-book.md).

### Game over inside the search

When neither side can move, the node returns $\pm(32600 + d)$, where $d$ is the disc difference with the empty squares given to the winner, and 0 for a draw (`game_over_score`, with `final_score`).

## Threads

With more than 1 thread (`SearchLimits::threads`, set by the Threads setting in the apps, [chapter 15](15-gui-and-settings.md)), the calling thread runs the search described above, and the other threads help it in two ways:

- **Lazy SMP:** `(workers + 2) / 4` worker threads search the root on their own, a few plies deeper with rotated move lists, filling the shared hash table and participating in completed-root consensus voting in timed modes.
- **YBWC** (Young Brothers Wait Concept): once the first move of a node has been searched, the other moves ("younger brothers") are published via stack-allocated `SplitNode` / `WaveSplitNode` entries and stolen by idle threads **and** by the waiting parent itself (**Helpful Master**).

In the solver all workers take part in YBWC ([chapter 08](08-endgame-solver.md#threads-in-the-solver)). The evolution of Stello's parallel search is told in [evolution 11](stello-evolution/11-phases-5-9-threads.md), [evolution 14](stello-evolution/14-stello-5-0-speed-threads-search-and-book.md), and [evolution 15](stello-evolution/15-stello-6-0-bugs-speed-threads-search-eval-and-book.md).

### The shared tables

All threads of a search share the **one unified 4-way lockless Hyatt-XOR transposition table** (`table_`) plus the L2-resident `InFlightTable` (`inflight_`, ABDADA deferral; [chapter 07](07-transposition-table.md#sharing-the-table-between-threads)). Shared read-only references and atomics are collected in `SearchContext`.

Each thread has a `ThreadState` of its own: the solver's local table (chapter 08) and the response killers of the move ordering (chapter 05). The engine keeps the calling thread's state in `main`, and each pool worker keeps its own in a mutex-free `StateSlot`. Response killers of workers are cleared at the start of every search.

- **The result** is the main thread's (or, in timed modes, the completed-root consensus vote winner across main and deep Lazy SMP helpers).
- **The counts** are of all threads: each helper flushes its nodes to the shared atomic counter every **`65,536` nodes** (`(nodes - flushed_nodes) >= 65536ULL`) plus on `Helpers::finish`, and evaluations when it finishes.
- **With 1 thread** no pool is used, and the search is the single-threaded C++20 search.
- **More threads are not deterministic.** Threads race for the shared table, so node counts, and occasionally moves, vary between runs. Exact scores from the solver are always exact.

### The thread pool

The threads come from a fixed pool in [search/pool.hpp](../Stello.Cpp/src/search/pool.hpp):

- **Started once.** The engine starts the pool at the first search with N > 1 threads: N − 1 unnamed detached `std::thread` workers (since the calling thread is the Nth). It keeps the pool across searches of the same thread count.
- **Lock-free `StateSlot` per worker.** There is no per-worker mutex held during tasks; synchronization happens only at idle boundaries under `queue_mutex` (`for_each_state`).
- **Dynamic split publishing & Helpful Master.** YBWC nodes use stack-allocated `SplitEntry` (`SplitNode` / `WaveSplitNode`) via `publish_split` and `wait_split`, gated by an atomic `open_splits_count` fast filter so idle threads and waiting parents steal descendant work cleanly with zero heap allocation.
- **Scoped tasks & `try_spawn`.** Lazy SMP helpers (and `!ybwc` solve helpers) use `scope` and `try_spawn`, which returns immediately if no worker is idle.
- **The spawner hook & WebAssembly.** Natively, the pool uses `std::thread`; the threaded Emscripten WebAssembly build (`__EMSCRIPTEN_PTHREADS__`) installs a spawner that runs workers on Web Workers sharing linear memory ([chapter 14](14-app-integration.md#threads-in-the-browser)).

### Lazy SMP

`lazy_smp_midgame` ([search/engine_impl.hpp](../Stello.Cpp/src/search/engine_impl.hpp)) runs the midgame iterations of the main thread alongside scaled helper threads:

- **How many.** With YBWC on, `lazy_smp_helpers(workers) = (workers + 2) / 4` (capped at `64`): **`0` of `1` worker (2 threads)**, **`1` of `2–5` workers (3–6 threads)**, **`2` of `6–9` (7–10 threads)**, **`3` of `10–13` (11–14 threads)**, and **`4` of `14–17` (15–18 threads)**. (`SPLIT_MAX_SLAVES = 4` separately caps helpers per non-root YBWC split node.) With YBWC off, every worker is a helper.
- **Diversification.** Helper `i` rotates `moves[1..]` by `(i + 1) % (count - 1)` and advances depth with stride `look += (((look + i) & 1) != 0) ? 2 : 1` (lead `1 + ctz(i + 1)`), catching up whenever the main thread advances.
- **Completed-root consensus voting (`apply_adoption`).** In timed modes (`TimePerMove` / `TimePerGame`, not `FixedDepth` / `Solve`, not cancelled), after main and helpers finish, Stello runs a weighted vote across `main_ref` and completed helpers with `depth >= max(1, main_completed.depth - 2)`, weight `(score - min_sc + 200) * depth`, adopting the winning move and rotating it to `root_moves[0]`.
- **Stopping.** A guard stops the helpers as soon as the main midgame iterations end (including early exits or exceptions), freeing all workers for YBWC in the endgame solver.

Egaroucid starts its helpers again at each iteration of the main search, at the main depth + ctz(i + 1), and only up to depth 10, because deeper its main search splits with YBWC. Here that gave nothing. The schemes measured before choosing, time to depth 14 on mid-bench (1 thread: 3.03 s):

| Scheme | 4 threads | 8 threads |
|---|---|---|
| Egaroucid's: per-iteration helpers at depth + ctz(i + 1), main depth ≤ 10 | 2.93–3.14 s (no gain) | |
| The same at all depths | 2.22 s | 2.27 s (1.35×) |
| Deeper-only, or rotated same-depth helpers | about 1.4× | about 1.4× |
| **Helpers with their own iterative deepening ahead (chosen)** | **2.00 s** | **1.83 s** |

With Lazy SMP alone (phase 6, before YBWC), the time to depth, the mean wall time of 3 mid-bench passes over 100 positions:

| Threads | Depth 14 | Speed-up | Nodes/s | Depth 16 | Speed-up |
|---:|---:|---:|---:|---:|---:|
| 1 | 3.22 s | 1.00× | 9.9 M | 8.48 s | 1.00× |
| 2 | 2.57 s | 1.25× | 18.0 M | 6.89 s | 1.23× |
| 4 | 2.10 s | 1.53× | 34.0 M | 5.31 s | 1.60× |
| 8 | 1.94 s | 1.66× | 58.0 M | 4.81 s | 1.76× |
| 16 | 1.97 s | 1.63× | 83.7 M | 5.01 s | 1.69× |

The nodes per second grow almost with the threads, but the time to depth does not: many helper nodes repeat work. Part of the limit is the machine: on this laptop's virtual machine (performance and efficiency cores, and two threads per core), 8 single-threaded searches side by side each run 27 % slower than one alone, and 16 run 75 % slower.

### YBWC

**Where nodes split.** In `Kernel::search_root` (`engine_impl.hpp`) and `Kernel::search_inc`, after the first child has been searched, when **`look >= 5` (`YBWC_MID_MIN_DEPTH = 5`)**, the node publishes its remaining children using dynamic stack-allocated **`SplitNode`** (null-window, single-pass with ABDADA in-flight skipping on non-root `MidgameChild` at `child.look >= 5`) or **`WaveSplitNode`** (wide-window, wave-based) entries with **Helpful Master** work-stealing ([ybwc_impl.hpp](../Stello.Cpp/src/search/ybwc_impl.hpp)). Attaching the active split point lets a helper fail-high abort a sibling already being searched locally ("brother cut"). Only the main search and searches split off from it split; Lazy SMP helpers never do. The solver splits in the same way ([chapter 08](08-endgame-solver.md#threads-in-the-solver)).

**One split.**
1. **Every younger brother starts with a null window at α.** Null-window nodes run a single-pass `SplitNode`; wide-window nodes run `WaveSplitNode` in waves.
2. **`publish_split` + `wait_split` (Helpful Master).** Idle workers steal younger brothers up to `SPLIT_MAX_SLAVES = 4` per non-root split node, and the waiting parent steals remaining or descendant split work rather than idling.
3. **A fail-high stops siblings.** A brother scoring above α sets the split point's `cut` and `stop` flags so running brothers unwind early.
4. **Wide-window re-searches.** In `WaveSplitNode`, fail-highs are `std::stable_sort`ed by descending `fail_scores` before re-probing or full re-search. On `Abort::Stop` at the root, `commit_top_wave_fail_high_on_stop` commits the best completed scout witness.
5. **Owner-abort broadcast.** Workers elide `clock()` / `StopSignal` calls while `owner_active` is true, reading the owner's atomic `owner_abort_state` (`kOwnerStop | kOwnerCancel`) instead (chapter 09).

```mermaid
flowchart TD
    First["Node with look >= 5:<br/>the first child is searched here"] --> Mode{"Null window or wide?"}
    Mode -- "null (beta - alpha == 1)" --> NW["SplitNode (single pass):<br/>publish_split with ABDADA skipping"]
    Mode -- "wide (beta - alpha > 1)" --> WW["WaveSplitNode (waves):<br/>publish_split for null-window scouts"]
    NW --> Wait["wait_split (Helpful Master):<br/>workers & parent steal younger brothers;<br/>owner broadcasts abort state"]
    WW --> Wait
    Wait --> High{"Brother failed high?"}
    High -- "beta cutoff" --> Cut["Cutoff: return"]
    High -- "wide fail-high" --> Sort["stable_sort fail-highs descending,<br/>confirm with full window<br/>(commit scout witness on Stop)"]
    Sort --> Left{"More undecided brothers?"}
    Left -- "yes" --> WW
    Left -- "no" --> Done["Node score is known"]
    High -- "no" --> Done
```

**What a split-off search copies (`TaskSetup`):** hash heights, `probcut_level`, `end_mpc_stage`, and `root_owner->start` (avoiding per-split clock calls). RAII guards (`WaitOnExit`, `JoinGuard`, `RestoreRootSplitPoint`, `RestoreSplitContext`) clean up on exit or exception, and `PendingException` propagates callback exceptions safely.

At 16 threads in the original Stello 3.0 virtual-machine benchmark, the mix was measured against Lazy SMP alone; the full 3.0–6.0 threading history and matches are in [evolution 11](stello-evolution/11-phases-5-9-threads.md), [evolution 14](stello-evolution/14-stello-5-0-speed-threads-search-and-book.md), and [evolution 15](stello-evolution/15-stello-6-0-bugs-speed-threads-search-eval-and-book.md).

## Worked example: iterative deepening

The midgame test position after `f5 d6 c3 d3 c4 f4 c5 b3 c2 e6`, Black to move, searched by Stello 3.0's `SearchEngine` (2^19 slots, the default options) with a fixed depth of 10 (Rust release build, 2 November 2026, on the laptop used for all measurements; times depend on the machine). That release visited the same nodes as Stello 2.0; later search fixes can change the counters:

```text
--------
--X-----
-OXX----
--OXXO--
--XOXX--
---OO---
--------
--------
```

| Depth (plies) | Best move | Score | Nodes (total) | Evaluations (total) | Time (total) |
|---|---|---|---|---|---|
| 1 | c6 | 50 | 11 | 11 | 0.02 ms |
| 2 | c6 | 112 | 43 | 32 | 0.06 ms |
| 3 | c6 | 75 | 297 | 249 | 0.16 ms |
| 4 | c6 | 87 | 493 | 391 | 0.25 ms |
| 5 | c6 | 275 | 1 267 | 966 | 0.63 ms |
| 6 | b4 | 162 | 4 787 | 3 354 | 2.1 ms |
| 7 | b4 | 300 | 8 950 | 6 381 | 3.6 ms |
| 8 | c6 | 225 | 18 387 | 12 604 | 7.2 ms |
| 9 | c6 | 275 | 22 893 | 15 865 | 8.5 ms |
| 10 | c6 | 200 | 30 977 | 20 968 | 11.8 ms |

The counters and times are totals since the start of the search. The best move's score at each depth:

```mermaid
%%{init: {"themeVariables": {"xyChart": {"plotColorPalette": "#1e7a3c"}}}}%%
xychart-beta
    title "Score of the best move by depth"
    x-axis "Depth (plies)" [1, 2, 3, 4, 5, 6, 7, 8, 9, 10]
    y-axis "Score (1/100 disc)" 0 --> 320
    line [50, 112, 75, 87, 275, 162, 300, 225, 275, 200]
```

Two things are typical:

- The iterations grow slowly. The early ones grow by up to 7 times (depth 2 to 3), but from depth 7 on each costs at most about twice the previous one: the hash table carries the best moves and bounds over from the previous iteration, and Multi-ProbCut (from depth 3) cuts most of the clearly bad lines. Depth 10 takes 31 000 nodes.
- The score goes up and down between odd and even depths. From depth 5 on, the odd depths score higher than the even ones around them (275, 300, 275 against 162, 225, 200). At odd depths the leaves have White to move, at even depths Black, and a static evaluation judges a position differently depending on who is to move. This is the *odd-even effect*; comparing only odd or only even depths gives a steadier picture.

## Design notes

- **No stored game tree.** The C++ search kept a tree of up to 300 000 nodes to order moves between iterations (`findmax`, `findmax1`). The hash table and the root reordering give the same ordering with much less code. Reusing the tree after the opponent's move is gone too, but the hash table survives between moves, so most of the benefit remains.
- **PVS instead of the C++ restart trick.** `zero_findmax` restarted the root loop after the second improvement; standard PVS re-search gives the same result.
- **Unwinding instead of `longjmp`.** When time runs out or Move Now is set, C++20 `check_abort` throws `Abort` (`STELLO_ABORT_EXCEPTIONS=ON`, [evolution 13](stello-evolution/13-stello-4-0-the-engine-in-cpp.md)), which `Kernel::run` catches to return the best move found so far (or `SearchError::Cancelled` on cancel, which the C# wrapper turns into `OperationCanceledException`); fallback builds return `AbortStatus`.
- **Deterministic on 1 thread.** With the same position and limits the search gives the same result every time (no randomness, stable sorting). Only time limits make results differ between runs. With more threads the nodes, and sometimes the move, differ from run to run.
- **The main thread decides.** With threads, the result is always the main thread's own search; the others only fill the tables (Lazy SMP) or search parts of its tree (YBWC). So the search with threads has the same structure, the same time control and the same result kinds as with 1, and 1 thread stays exactly the old search.
- **A pool that never waits.** A split asks for an idle thread and searches the move itself when there is none. Nothing is queued for a busy thread, so no thread waits for work that another thread could have done.
- **Game-over scores** give the empty squares to the winner, the standard rule; C++ did not count them.
- **Selectivity from statistics.** The C++ selective search used a fixed margin. Multi-ProbCut's margin depends on the disc count and on both depths, and comes from measured errors, so it can be refitted when the evaluation or the search changes (`mpc`, and `SearchOptions.ProbCutPercent` to retune $t$).
- **Selective endgame only in timed modes.** Multi-ProbCut stops when the search enters exact `WLD`/`Exact` passes. Since Stello 5.0, timed modes (`TimePerMove` and `TimePerGame`) run 3 full-window selective-endgame passes (`end_mpc_stage = 1, 2, 4` at `empties >= 16`) in `solve_iteration` (`try_end_probcut`) before starting exact `WLD`, and `TimePerGame` checks `estimate_wld_ms_after_stage4` so unsolvable midgame transitions do not burn half the game clock ([chapter 08](08-endgame-solver.md)). `Solve` and `FixedDepth` stay 100 % exact (while `Solve` uses `>= 20`-empty selective pre-search to seed exact aspiration bounds in Stello 6.0).

See [Stello porting documentation.md](../Plans/Stello%20porting%20documentation.md), section 3.6.

## Where in the code

| File | Main members |
|---|---|
| [search/engine.hpp](../Stello.Cpp/src/search/engine.hpp), [engine.cpp](../Stello.Cpp/src/search/engine.cpp), [engine_impl.hpp](../Stello.Cpp/src/search/engine_impl.hpp) | C++20 `SearchEngine`, `Searcher`, `Kernel::run`, `iterate` (with selective endgame & `estimate_wld_ms`), `search_root`, `search_inc`, `try_probcut_inc`, `make_probcut_errors`, `make_end_probcut_errors`, `lazy_smp_helpers` |
| [search/kernel.hpp](../Stello.Cpp/src/search/kernel.hpp), [search_portable.cpp](../Stello.Cpp/src/search/search_portable.cpp), [search_v3.cpp](../Stello.Cpp/src/search/search_v3.cpp), [search_v4.cpp](../Stello.Cpp/src/search/search_v4.cpp) | Tri-tier `Kernel<CpuTier>` (`Portable`, `V3` AVX2+BMI2, `V4` 256-bit EVEX+GFNI zero-ZMM) instantiations |
| [search/pool.hpp](../Stello.Cpp/src/search/pool.hpp), [search/ybwc.hpp](../Stello.Cpp/src/search/ybwc.hpp), [ybwc.cpp](../Stello.Cpp/src/search/ybwc.cpp), [ybwc_impl.hpp](../Stello.Cpp/src/search/ybwc_impl.hpp), [search/inflight.hpp](../Stello.Cpp/src/search/inflight.hpp) | Lock-free `StateSlot` `ThreadPool`, dynamic `SplitNode` / `WaveSplitNode` Helpful Master YBWC, `InFlightTable` ABDADA deferral, `maybe_report_heartbeat` |
| [search/abort.hpp](../Stello.Cpp/src/search/abort.hpp), [search/options.hpp](../Stello.Cpp/src/search/options.hpp), [search/limits.hpp](../Stello.Cpp/src/search/limits.hpp), [eval/eval.hpp](../Stello.Cpp/src/eval/eval.hpp) | `Abort` / `AbortStatus`, `SearchOptions`, `SearchLimits` (`threads`, `MAX_THREADS = 256`), `pattern_score` / `raw_skip_threshold` |
| [SearchEngine.cs](../Stello.Net/Stello.Engine/SearchEngine.cs), [Native/StelloNative.cs](../Stello.Net/Stello.Engine/Native/StelloNative.cs) | The C# API: `Search`, `ClearHash`, `HashBits`, `IterationDone`, calling the C++20 engine through the C ABI (chapter 14) |
| [Search/SearchOptions.cs](../Stello.Net/Stello.Engine/Search/SearchOptions.cs) | The switches for experiments: `Pattern`, `SoftTimePercent`, `Selective`, `ProbCutPercent`, `Ybwc` |
| [SearchLimits.cs](../Stello.Net/Stello.Engine/SearchLimits.cs), [SearchResult.cs](../Stello.Net/Stello.Engine/SearchResult.cs) | The C# limits, `SearchInfo`, `SearchResult`, `ScoreKind` |
| [MpcCommand.cs](../Stello.Net/tools/Stello.Trainer/MpcCommand.cs) | The trainer's `mpc` command: the data and the fit of Multi-ProbCut's error model |
| Preserved: [Stello.Rust/stello-core/src/search](../Stello.Rust/stello-core/src/search), [Stello.Engine.V2/SearchEngine.cs](../Stello.Net/Stello.Engine.V2/SearchEngine.cs) | Preserved Rust 3.1 (`engine=stello-v3`) and frozen C# 2.0 (`engine=stello-v2`) references ([evolution 10](stello-evolution/10-phases-0-4-the-engine-in-rust.md)) |

## Tests

- [SearchEngineTests.cs](../Stello.Net/Stello.Engine.Tests/SearchEngineTests.cs), through the C# wrapper: a pass when there is no legal move; a single legal move without search; at depth 9 Multi-ProbCut needs less than half the nodes of the plain search, with a score within 3 discs; the requested depth is reached (1, 4 and 7 plies); the same result twice; progress for every depth, and periodic progress during a long search; time per move and per game are kept; "Move Now" and cancel stop within 100 ms; an already cancelled search throws.
- [StelloV2Tests.cs](../Stello.Net/Stello.Engine.Tests/StelloV2Tests.cs) checks the frozen 2.0 signatures. [StelloV3BaselineTests.cs](../Stello.Net/Stello.Engine.Tests/StelloV3BaselineTests.cs) checks all 105 current-engine signatures, including moves, scores and node counts; the recorded baseline was updated for the kept 3.1 fixes.
- [NativeEngineTests.cs](../Stello.Net/Stello.Engine.Tests/NativeEngineTests.cs): the wrapper; the default cutoff node count, callbacks against 2.0, exceptions in callbacks, cancel and Move Now from inside the progress, and engines on several threads.
- [StrengthTests.cs](../Stello.Net/Stello.Engine.Tests/StrengthTests.cs): at depth 4 the engine beats a random player and a greedy player.
- [EndgameTests.cs](../Stello.Net/Stello.Engine.Tests/EndgameTests.cs): a fixed-depth search near the end switches to the solver and returns the exact score.
- **C++20 tests (`ctest` across 5 presets, incl. ASan/UBSan):** [search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp), [threads_tests.cpp](../Stello.Cpp/tests/threads_tests.cpp), [ffi_tests.cpp](../Stello.Cpp/tests/ffi_tests.cpp), and [parity_tests.cpp](../Stello.Cpp/tests/parity_tests.cpp) cover single-thread signatures (`stello-v3-signatures.txt`), `eval1_nws`/`eval2_nws`, Multi-ProbCut, Lazy SMP consensus voting, Helpful Master YBWC, `InFlightTable` ABDADA, owner-abort broadcast, and FFI threading toggles.
- **WASM Node tests:** [engine.test.mjs](../Stello.Cpp/tests/wasm/engine.test.mjs) and [engine-mt.test.mjs](../Stello.Cpp/tests/wasm/engine-mt.test.mjs) (`20/20` passed).
- Preserved Rust 3.1: [tests/search.rs](../Stello.Rust/stello-core/tests/search.rs) and [tests/threads.rs](../Stello.Rust/stello-core/tests/threads.rs) (previously verified under Miri and ThreadSanitizer).

## Further reading

- [Alpha-Beta – Chess Programming Wiki](https://www.chessprogramming.org/Alpha-Beta): alpha-beta in negamax form, fail-soft and fail-hard.
- [Negamax – Wikipedia](https://en.wikipedia.org/wiki/Negamax): negamax with alpha-beta and with a transposition table, in pseudocode.
- [Fail-Soft – Chess Programming Wiki](https://www.chessprogramming.org/Fail-Soft) and [Null Window – Chess Programming Wiki](https://www.chessprogramming.org/Null_Window).
- [Principal Variation Search – Chess Programming Wiki](https://www.chessprogramming.org/Principal_Variation_Search).
- [Iterative Deepening – Chess Programming Wiki](https://www.chessprogramming.org/Iterative_Deepening) and [Odd-Even Effect – Chess Programming Wiki](https://www.chessprogramming.org/Odd-Even_Effect).
- [ProbCut – Chess Programming Wiki](https://www.chessprogramming.org/ProbCut) and [Buro (1995), ProbCut (pdf)](https://skatgame.net/mburo/ps/probcut.pdf): ProbCut and Multi-ProbCut, the statistical form of the selective search.
- [Writing an Othello program – Gunnar Andersson](http://radagast.se/othello/howto.html): "Searching", with alpha-beta, move ordering and selective search in Othello.
- [Lazy SMP – Chess Programming Wiki](https://www.chessprogramming.org/Lazy_SMP) and [Young Brothers Wait Concept – Chess Programming Wiki](https://www.chessprogramming.org/Young_Brothers_Wait_Concept): the two ways of searching on several threads.
- [Evolution 11](stello-evolution/11-phases-5-9-threads.md), [14](stello-evolution/14-stello-5-0-speed-threads-search-and-book.md), [15](stello-evolution/15-stello-6-0-bugs-speed-threads-search-eval-and-book.md), and [16](stello-evolution/16-stello-7-0-speed-search-eval-ggs-book-and-matches.md): how threads and search improvements were added and measured, and the [references](18-references.md#evolution-11-phases-59-threads) for it.

---

Previous: [05 Move ordering](05-move-ordering.md) · Next: [07 Transposition table](07-transposition-table.md)
