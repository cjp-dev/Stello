# 11 – Book learning

[Back to the index](README.md)

## In short

The opening book can grow and improve itself. **Adding a game** stores its opening moves in the book (up to `MaxGamePly = 36` and at most `MaxPliesAfterBookExit = 10` new plies past the first book exit), validating the whole line before mutating anything. Since **Stello 7.0**, **evaluating the book** uses a unified **bottom-up deviation-aware learner** shared by `Stello.BookTool learn`, the desktop app, and Stello GGS: it searches unsearched leaves and missing/stale `BookDeviation`s (stored outside the book moves, chapter 10), backs up values bottom-up promoting only deviations that strictly beat the best book move (`BookMinimax.RunAndPromoteBeatingDeviations`), and runs a budgeted wave-parallel **Lincke Drop-Out Expansion** scoped to the learned lines and changed positions. **Self-play** repeats this cycle until stopped.

## Data structures

### Values, origin and effort

- The **value** of a book move is the value of the move **for the player who makes it**. The value of a position, for the player to move, is the highest value of its book moves.
- Values of different origin share one scale:

| Origin | Value |
|---|---|
| A move in an added game | +32 665 for the winner's moves, −32 665 for the loser's, 0 in a draw (`WinValue`) |
| A search with a heuristic score | The search score in 1/100 disc, at most ±6 400 (the pattern + mobility evaluation, [chapter 04](04-evaluation.md)) |
| A search that solved the position | ±(32 600 + disc difference), 0 for a draw |
| A move to a position that is in the book | −(value of the best move there), backed up by minimax |

- Each book move also records its **origin** and **effort** (chapter 10):

| Origin | Set by |
|---|---|
| `Unknown` | `AddGame`, for a new move (the game value) |
| `Heuristic`, `WinLossDraw`, `Exact` | A search of the position after the move, from the kind of its result; also a finished game (`Exact`) |
| `BackedUp` | Evaluation and minimax, when the position after the move is in the book |

- A move with a search origin (`IsSearched`, C++ `CALCULATED`) is not searched again. Its effort records the learning's search limit (fixed depth or time per move), the depth the search reached and the engine version.

Origin and effort are saved in the file, so a long learning run can be stopped and continued later.

### `BookLearningOptions` & `BookLearner`

`BookLearningOptions` controls the unified deviation-aware learner (`BookLearningOptions.Default`):

| Option | Default | Meaning |
|---|---|---|
| `MaxGamePly` | `36` | Hard cap on plies added from a game |
| `MaxPliesAfterBookExit` | `10` | Maximum new plies added after the game first leaves the book |
| `Omega` | `50` | Lincke DOE ply penalty ($\omega \cdot \text{ply} + \text{cumulative\_loss}$) |
| `DoeThreshold` | `100` | Maximum cumulative loss (centidiscs) for scoped DOE candidates |
| `DoeMaxPly` | `30` | Deepest ply eligible for scoped DOE |
| `MaxDoeExpansions` | `8` | Maximum DOE expansions per learning run |
| `DoeWaveSize` | `4` | Positions expanded concurrently per deterministic DOE wave |
| `Budget` | `null` | Optional wall-clock budget (leaves always finish first; remaining time goes to older positions lacking deviations) |

| Member | Contents |
|---|---|
| constructor `(book, engine, limits, random, checkpoint)` / `(book, engine, limits, random, options, checkpoint)` | The book to change, engine and search limits, optional `BookLearningOptions`, and checkpoint callback |
| `AddGame(moves, result)` / `AddGame(moves, result, maxPly, maxPliesAfterBookExit = null)` | Validates all moves up to `maxPly` upfront, then adds new moves (leaves the book unchanged on a later illegal move) |
| `EvaluatePositions(progress, token)` | Runs the 4-phase deviation-aware learning pipeline on 1 worker |
| `EvaluatePositionsInParallel(workers, hashBits, budget, progress, token)` | Runs the same 4-phase pipeline across parallel 1-thread worker engines (clean hash table per search) with optional `TimeSpan? budget` |
| `CountSearches()` | Counts unsearched leaves plus missing/stale deviations (returns `0` on an unchanged `v3` book) |
| `Minimax()` | Backs up values and sorts (used with `BookMinimax.RunAndPromoteBeatingDeviations`) |
| `MinimaxAfterStop()` | Backs up after a cancelled run, promoting beating deviations only when no unsearched (`Unknown`) leaf remains |
| `PlayGame(token)` | One self-play game |
| `SelfPlay(progress, token, gamePlayed)` / `SelfPlay(workers, hashBits, progress, token, gamePlayed)` | Sequential or parallel self-play loop |
| `PositionsEvaluated`, `GamesPlayed` | Counters, also reported in `BookLearningProgress` |

Two small public types go with it:

- `GameResult`: `BlackWins`, `WhiteWins` or `Draw`, the result given to `AddGame` and returned by `PlayGame`.
- `BookLearningProgress(Stage, PositionsEvaluated, GamesPlayed, NodeCount)`: reported after every search and before every self-play game; `Stage` is a `BookLearningStage`, `EvaluatingPositions` or `PlayingGame`.

| Constant | Value | Meaning |
|---|---|---|
| `WinValue` | `32 665` | The value of a move in an added game |
| `CheckpointInterval` | `10` | Save the book after every 10 searched positions |

## Algorithm

### Adding a game: `AddGame`

`AddGame` validates every move up to `maxPly` upfront (so an illegal later move leaves the book unchanged), then walks through the game and adds only unknown moves up to `MaxGamePly = 36` and `MaxPliesAfterBookExit = 10`:

```mermaid
flowchart TD
    A["AddGame(moves, result)"] --> Validate["Validate all moves up to maxPly<br/>(throws before mutating on illegal move)"]
    Validate --> First["Play Black's first move"]
    First --> Ply["Next move (up to ply 36,<br/>at most 10 past book exit)"]
    Ply --> Pos["Find the position before the move<br/>(canonical form), or add it"]
    Pos --> Known{"Is the move (in the book's frame)<br/>already one of its book moves?"}
    Known -- "no" --> Add["AddReply with value for mover<br/>(+32665, −32665 or 0), origin Unknown;<br/>clear deviation only if it matches"]
    Known -- "yes" --> More
    Add --> More{"More moves within cap?"}
    More -- "yes" --> Ply
```

- A pass is stored as a pass move, so the values keep alternating between the two players.
- Book moves that already exist keep their values: a game only adds new moves. Adding a move via `OpeningBook.AddReply` invalidates a stored deviation only if that exact move was the deviation.
- Positions are found by their canonical form, so a game that reaches a known position by another move order, or in another frame, continues there instead of creating a second copy.

### Evaluating the book: 4-phase `RunLearning`

Both `EvaluatePositions` and `EvaluatePositionsInParallel` execute `RunLearning` (each leaf/deviation search forces `Threads = 1` with a clean hash table per search):

1. **Phase 1 — Leaves & deviations:** Link known transposition children; search all unsearched leaves (and unsupported proofs) first (always finished even with a `Budget` so no `±32 665` sentinel remains), then missing/stale `BookDeviation`s (when budgeted, `_touchedLines` from added games go first and older positions wait for Phase 4).
2. **Phase 2 — Bottom-up promotion (`BookMinimax.RunAndPromoteBeatingDeviations`):** Up to 16 post-order rounds promote stored deviations that strictly beat the best backed-up reply at their node before propagating to parents (preventing false shallow promotions from deep blunders), searching replacement deviations for promoted nodes.
3. **Phase 3 — Scoped wave-parallel Lincke DOE (`SelectDoeWave`):** Up to `MaxDoeExpansions = 8` expansions (`DoeWaveSize = 4`, `Omega = 50`, `DoeThreshold = 100`, `DoeMaxPly = 30`), scoped strictly to `_touchedLines` plus positions whose best value changed, searching sub-wave deviations for newly created children.
4. **Phase 4 — Budget remainder:** If a `Budget` was set and time remains, spend the remainder filling deviations on older untouched positions.

After every 10 positions the checkpoint callback saves the book. Cancellation preserves completed searches; callers invoke `MinimaxAfterStop()` before saving.

### Minimax and sorting: `Minimax`

`BookMinimax.Run` backs up values in one post-order pass and stably sorts moves best first; `BookMinimax.RunAndPromoteBeatingDeviations` adds bottom-up beating-deviation promotion before propagating to parents. Because `TryGetMove` plays the first legal reply (chapter 10), the sorted book plays its best known move.

### Self-play: `PlayGame` and `SelfPlay`

Self-play alternates between learning and playing, until it is stopped:

```mermaid
flowchart TD
    S["SelfPlay"] --> L1["LearnCycle: EvaluatePositions once<br/>(parallel if workers > 1), Minimax, save"]
    L1 --> Play["PlayGame: the engine plays both sides<br/>with the book, until the endgame is solved<br/>or the game is over"]
    Play --> AddG["AddGame with the result"]
    AddG --> Save["Save; report the game (log)"]
    Save --> L2["LearnCycle again"]
    L2 --> Play
```

- `PlayGame` uses a `ComputerPlayer` with the book (using the configured `Threads` setting), stopping as soon as a search returns an exact endgame score or the game ends.
- The loop runs until the token is cancelled; `SelfPlay` then throws `OperationCanceledException`.

### In the app

The desktop app's Book menu has four commands ([chapter 14](14-app-integration.md#threading)); the web app has Add Game to Book in its File menu (local storage); **Stello GGS** runs `EvaluatePositionsInParallel` automatically between matches (`GgsLearning.cs`, default 3-minute budget, `60 s`/pos):

| Command | Does |
|---|---|
| Add Game to Book… | Needs at least two moves and a confirmation. A finished game uses its result; otherwise desktop asks `"Did Black win the game?"` and web asks `"Who won the game?"` |
| Evaluate Book… | `LocalEngineHost.Learn` runs `EvaluatePositionsInParallel` (`workers = Max(1, ProcessorCount / 2)`), `MinimaxAfterStop()` on cancel, then `Minimax` |
| Self-play… | Parallel `SelfPlay` until stopped; each game is appended to `%AppData%\Stello\SELFPLAY` as `"played game N: moves"` |
| Stop Learning | Cancels the learning |

- `LearningLimits()` uses `Settings.HashBits` and `Settings.ThreadsFor(_engine.Threads)` (used by `PlayGame` in `SelfPlay`; `EvaluatePositionsInParallel` forces 1 thread per worker engine).
- Learning runs on a background task; game commands are disabled meanwhile.
- The book is saved atomically to `%AppData%\Stello\OPENING`, never over the shipped `Data/OPENING`.

## Conceptual example: minimax and dropout backup

The diagram below illustrates the basic minimax backup and unbooked-alternative check on the tiger line `d3 c5 f6 f5 e6` (using the `AddGame` / `EvaluatePositions` / `Minimax` sequence from earlier versions):

![Three trees. After AddGame the four moves have values ±32665. After EvaluatePositions the leaf e6 and four dropout moves (e3 at the root, e6 after c5, e3 after f6, c6 after f5) are searched and the values are backed up, c5 −62 and e3 −275 at the root. After minimax and sorting, c5 stays first at the root and e6 comes before f6 after c5.](images/book-minimax-example.svg)

Under **Stello 7.0's Format `v3` learner**, the leaf `e6` is still searched first, while unbooked alternatives (`e3`, `e6`, `c6`) are stored as **`BookDeviation`** records outside the move list: only a deviation that strictly beats the best book move is promoted bottom-up (for example `e6` replacing `f6` after `d3 c5`), avoiding `3.4×` move bloat on moves that lose to the book line. Scoped Lincke DOE then expands only the most promising lines within `DoeThreshold`.

## Design notes

- **Unified bottom-up deviation-aware learning.** Replaces Stello 6.0's `addedOnly` mode across `Stello.BookTool learn`, desktop learning, and Stello GGS, matching peak recovery with fewer searches/game and far less move bloat ([evolution 16](stello-evolution/16-stello-7-0-speed-search-eval-ggs-book-and-matches.md)).
- **Positions instead of lines.** Each canonical position is stored once (chapter 10), so transpositions are searched once and backed up exactly.
- **Upfront validation.** `AddGame` validates every move up to `maxPly` before mutating the book, so an illegal game throws `ArgumentException` and leaves the book completely unchanged.
- **No illegal moves, fixed draw/self-play bugs.** Files and games are validated on entry; solved draws store `0`; self-play reads exact endgame scores or the final board.
- **Offline tools.** Bulk maintenance lives in `Stello.BookTool` (`trim`, `recalc`, `calclib`, `expand`, `fill --bridges`, `deviations`, `learn`, `exit-repair`, [chapter 12](12-book-tool.md)).

See [Stello porting documentation.md](../Plans/Stello%20porting%20documentation.md), phases 7 and 10.

## Where in the code

| File | Main members |
|---|---|
| [BookLearner.cs](../Stello.Net/Stello.Engine/BookLearner.cs) | `BookLearningOptions`, `AddGame`, `EvaluatePositions`, `EvaluatePositionsInParallel`, `CountSearches`, `Minimax`, `MinimaxAfterStop`, `PlayGame`, `SelfPlay`, `LearnCycle`, `RunLearning`, `SelectDoeWave`, `ValueFor` |
| [BookSearch.cs](../Stello.Net/Stello.Engine/BookSearch.cs) | `PositionValue`, `Search` (shared with the book tool, chapter 12) |
| [BookMinimax.cs](../Stello.Net/Stello.Engine/BookMinimax.cs) | `Run`, `RunAndPromoteBeatingDeviations`, `BackUp`, `BackUpAndPromote`, `Clamp`, `Sort` |
| [OpeningBook.cs](../Stello.Net/Stello.Engine/OpeningBook.cs) | `CreateEmpty`, `GetOrAddReplies`, `AddReply`, `TryGetReplies`, `TryGetDeviation`, `SetDeviation`, `Canonical`, `Transform` |
| [BookEntry.cs](../Stello.Net/Stello.Engine/BookEntry.cs) | `BookEntry`, `BookDeviation`, `IsSearchOrigin`, `BookEffort.For` |
| [MainViewModel.cs](../Stello.Net/Stello.App/ViewModels/MainViewModel.cs) | `AddGameToBook`, `EvaluateBook`, `SelfPlay`, `StopLearning`, `LearnAsync`, `LearningLimits` |
| [LocalEngineHost.cs](../Stello.Net/Stello.App/Services/LocalEngineHost.cs) | `AddGameToBookAsync`, `LearnAsync`, `Learn` (parallel workers + `MinimaxAfterStop`) |
| [GgsLearning.cs](../Stello.Net/Stello.Ggs/GgsLearning.cs) | Stello GGS post-game deviation-aware learning caller |
| [FileBookStore.cs](../Stello.Net/Stello.Net/Services/FileBookStore.cs) | `Save`, `AppendSelfPlayLog` |

## Tests

- [BookLearnerTests.cs](../Stello.Net/Stello.Engine.Tests/BookLearnerTests.cs): `MaxGamePly`/`MaxPliesAfterBookExit`, unchanged `v3` book = `0` searches, sequential vs parallel text-identical determinism, stopping preserves & saves progress, budgeted games-first priority + Phase 4 remainder, `MinimaxAfterStop`, bottom-up promotion without false shallow promotion, scripted lost-line repair, deviation round-trip & trim, and `AddGame_RejectsPassOnGameOverAndLeavesBookUnchangedOnLaterIllegalMove`.
- [MainViewModelTests.cs](../Stello.Net/Stello.Net.Tests/MainViewModelTests.cs): adding finished and unfinished games, cancelling dialogs, too-short games, Evaluate Book, and Self-play with Stop Learning.

## Further reading

- [Writing an Othello program – Gunnar Andersson](http://radagast.se/othello/howto.html): the section "Opening knowledge" describes the same approach: search the best move not played in any game ("the best deviation") for every book position, then minimax the book.
- [Computer Othello – Wikipedia](https://en.wikipedia.org/wiki/Computer_Othello): the section "Opening book".

---

Previous: [10 Opening book](10-opening-book.md) · Next: [12 Book tool](12-book-tool.md)
