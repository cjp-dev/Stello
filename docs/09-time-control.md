# 09 – Time control

[Back to the index](README.md)

## In short

The search can always go one ply deeper, so something must decide when to stop. `SearchLimits` says what the caller wants: a fixed depth, a fixed time per move, a share of the time left for the whole game, or a full solve. The time control (`Stello.Cpp/src/search/time.hpp`, matching Rust's `search/time.rs`) turns that into two limits: a **soft** limit (do not start another iteration after it) and a **hard** limit (stop the search in the middle). The user can also stop the search at any moment: **Move Now** plays the best move found so far, and **cancel** discards the search. Progress is reported while the engine thinks, and the result says what kind of score it found.

## Data structures

### `SearchLimits`

| Mode (`TimeControlMode`) | Created with | Meaning | C++ |
|---|---|---|---|
| `FixedDepth` | `SearchLimits.FixedDepth(plies, ...)` | Search 1–60 plies, no time limit | `sogedybde` |
| `TimePerMove` | `SearchLimits.TimePerMove(time, ...)` | A fixed time for this move | `tid_per_trek` |
| `TimePerGame` | `SearchLimits.TimePerGame(remaining, ...)` | Share the time left on the computer's clock over the remaining moves | `spil_tid` |
| `Solve` | `SearchLimits.Solve` | Solve to the end, no time limit (tests, the endgame benchmark, the trainer's `mpc-end`) | – |

In addition to the time mode, `SearchLimits` carries three engine configuration properties configured via the settings dialog (chapter 15):
* `UseOpeningBook` (`bool`, default `true`): toggles whether the opening book is queried.
* `HashBits` (`int`, default `19`): specifies the power-of-two capacity for the unified transposition table.
* `Threads` (`int`, `1..256`, default `1`, `SearchLimits.MaxThreads = 256`): search thread count passed through to C++.

These are the C# types that the apps and tools use. The C++20 engine has the same `SearchLimits` ([search/limits.hpp](../Stello.Cpp/src/search/limits.hpp)) without `UseOpeningBook` and `HashBits`, which only `ComputerPlayer` and the engine hosts read, and with the time in whole milliseconds; the C# wrapper passes the mode, the depth, the time and `Threads` on (chapter 14).

In the app, the settings dialog gives a depth of 1–20 plies, 1–60 seconds per move or 1–60 minutes per game; the default is 5 minutes per game (`GameSettings.ToLimits`). In timed games (`TimePerGame`), both players have independent digital countdown clocks shown on the dual-card scoreboard. If the human's time runs out against the computer, a dialog lets the human continue casually (the clock stays at 0:00 and the status is marked modified, `#E74C3C`). Otherwise a clock reaching 0:00 ends the game: "Black ran out of time. Game over, White won on time." (chapter 14).

### `TimeBudget`

A small struct with `soft_ms` and `hard_ms`, in milliseconds since the search started. `TimeBudget::unlimited()` (both `INT64_MAX`) is used for fixed depth and solve.

The soft limit is two thirds of the hard limit in every timed mode (below). For experiments, `SearchOptions.SoftTimePercent` (the match key `soft-pct=`) replaces it by another share of the hard limit (`with_soft_percent`); the apps always use two thirds. Using more of the time was measured and gave no significant gain ([evolution 08](stello-evolution/08-phase-5-the-search.md)).

### Progress and result

| Type | Contents |
|---|---|
| `SearchInfo` | Reported after each root move: depth (plies, or empty squares in the endgame), current move, best move so far, score, `ScoreKind`, nodes, evaluations, elapsed time |
| `SearchResult` | The move (or a pass), score, `ScoreKind`, depth, nodes, evaluations, elapsed time |

`ScoreKind` says what the score means, and how the app's analysis panel shows it:

| `ScoreKind` | Meaning | Shown as |
|---|---|---|
| `None` | No search: a pass or a single legal move | (nothing) |
| `Heuristic` | 1/100 disc from the midgame search; beyond ±32 600 the game is won or lost | In discs with one decimal, "+1.2 discs", or "Win"/"Loss"; depth "8 plies" |
| `WinLossDraw` | Only the sign is known | The estimate from the search before it, "+14.0 discs, win proven" ([`SteadyScore`](../Stello.Net/Stello.Engine/SteadyScore.cs)), or "Win"/"Loss" without one; depth "to the end (20 empty)" |
| `Exact` | The final disc difference with perfect play | "+12 discs", or "0 discs, draw proven" |
| `Book` | The move comes from the opening book | Score "Book"; depth empty |

## Algorithm

### The budget for the midgame

`time::for_midgame(limits, empties)`:

- **Time per move:** hard = the given time, soft = 2/3 of it (as the C++ `tider`/`rtider` tables, where `tider` was about 2/3 of `rtider`).
- **Time per game:** the time left on the clock is shared over the moves until the ending is solved. The moves after that take almost no time. With the remaining time $T$, the number of empty squares $e$ and $c$ threads:

$$
\begin{aligned}
S &= 24 + \log_2\frac{T}{15\ \text{s}} + \frac{2}{3}\log_2 c \qquad \text{(where the ending is usually solved, kept between 6 and 34)} \\
n &= \max\left(2,\ \frac{e - S}{2}\right) \qquad \text{(the computer's moves until then)} \\
\text{hard} &= \left\lfloor 0.54 \cdot w \cdot \frac{T}{n} \right\rfloor, \qquad w = \begin{cases} 0.85 & e > 44 \\ 1.25 & 36 \le e \le 44 \\ 1 & e < 36 \end{cases} \\
\text{soft} &= \left\lfloor \frac{10 \cdot \text{hard}}{15} \right\rfloor
\end{aligned}
$$

  $S$ was measured in games: the ending is first solved at 25 empty squares with 15 seconds per game and 1 thread, and at 29 with 60 seconds and 8 threads. The formula is set about one lower, so that a late solve does not run short. A move gets only 54 % of an even share, because moves can be extended (below) and the solve itself takes a large part of the clock. The middle of the game gets more than the opening:

```mermaid
%%{init: {"themeVariables": {"xyChart": {"plotColorPalette": "#1e7a3c, #d98c1a"}}}}%%
xychart-beta
    title "Time for one move with 60 seconds left (1 thread), in % of the clock"
    x-axis "Empty squares" [60, 56, 52, 48, 44, 40, 36, 32, 28, 24]
    y-axis "% of the clock" 0 --> 30
    line [2.7, 3.1, 3.5, 4.2, 7.5, 9.6, 13.5, 18.0, 27.0, 27.0]
    line [1.8, 2.0, 2.4, 2.8, 5.0, 6.4, 9.0, 12.0, 18.0, 18.0]
```

  The green line is the hard limit; the orange line is the soft limit, two thirds of it. If the clock is already below zero, the remaining time is taken as 10 ms (the same in the endgame budget).

  A game normally ends with about a fifth of the clock left. Until December 2026 the time was shared over all moves until 6 squares were empty, as in C++ (`calc_time`), and half of the clock was never used. The new rule won by +50 Elo at 15 seconds per game and +39 at 60 seconds; at 5 minutes the two were even ([findings](../Plans/game-clock-findings.md)).
- **Fixed depth and solve:** no time limit.

#### Dynamic `TimePerGame` extension and heuristic early exit

In `TimePerGame`, `midgame_iterations` (`TpgMoveState` in `Stello.Cpp/src/search/engine.hpp` and `engine_impl.hpp`) adjusts the midgame budget dynamically during ordinary midgame iterations only (leaving `TimePerMove`, `FixedDepth`, and `Solve` unchanged):

- **Instability / fail-low extension:** At `look >= 7`, if the best move changes at iteration end, `hard_ms` extends by `1.3×`; if the root score drops by `>= 150` centidiscs (`1.50` discs) on root move `0` (`look >= 7`) or at the end of an ordinary iteration, `hard_ms` extends by `1.4×`, recomputing `soft_ms` (`soft_time_percent` or two-thirds). Total extension per move is capped at $\max(\text{base\_hard},\ \min(1.5 \times \text{base\_hard},\ \text{remaining\_ms} / 4))$ so it never drops below `base_hard`. Near the ending, where the hard limit is already more than a quarter of the clock, a move is therefore not extended.
- **Selective-endgame handover:** When ordinary midgame finishes and hands over to selective endgame stages `1, 2, 4`, both the caller's original soft limit and `s.hard_limit_ms = budget.hard_ms` are restored to the unextended `for_midgame` budget (`base_mid_hard_ms`), so selective stages do not inherit an extended midgame hard limit and `for_solver_capped` (below) remains anchored to `base_mid_hard_ms`.
- **Once-per-move heuristic early exit:** Once `look >= 11`, `stable_streak >= 3`, `root_moves.size() > 1`, non-wipeout `best.score > -ROOT_WINDOW + 300`, and `elapsed_ms >= 45% of soft_ms`, if `stop_iterating` did not stop yet, the engine checks all alternative root moves `root_moves[1..]` with selective null-window searches one ply shallower (`look - 2` at child vs `look - 1` for the incumbent) against `best.score - 300`. If every alternative fails low (`<= best.score - 300`), ordinary midgame stops early; otherwise it re-checks `stop_iterating` and continues. Passing means no alternative cleared that shallower selective bound, not a same-depth or exact endgame proof.

### The budget for the endgame

When the search switches to the solver, `time::for_endgame` (`time::for_solver` in C++20) gives it more time, but only with a game clock (C++ `calc_end_time`): with $R$ = the time left minus the time already used for this move, it may use half of it:

$$m = \lfloor R / 2 \rfloor, \qquad \text{hard} = \text{elapsed} + m, \qquad \text{soft} = \text{elapsed} + \left\lfloor \frac{10\,m}{15} \right\rfloor$$

Both limits are measured from the start of the search, so the soft limit includes the time already spent before the solver. In C++ (`time::for_solver_capped`), when selective endgame stages finish under `TimePerGame`, the solver window is anchored at solver entry (`elapsed`), its hard span is capped first (`capped_span = min(rest / 2, 4 * midgame_hard_ms)`), and the soft limit (`soft_time_percent` or the default two thirds) is applied to `capped_span` above that offset. That soft limit decides whether pass 2 (exact disc maximization) starts after pass 1 (WLD, `stop_iterating`: `elapsed > soft`), while pass 2 also enforces a tighter hard cap (`min(rest / 2, 2 * midgame_hard_ms)` from solver entry) and `should_admit_exact_after_wld` at `>= 28` empties. With a time per move, the midgame budget is kept.

Near the ending the midgame limit is up to 27 % of the clock, so the two caps are usually above `rest / 2` and half of the rest decides. In all, one move never takes more than about 64 % of the time left.

Right after selective endgame stages `1, 2, 4` finish (`16` or more empty squares, chapter 08), `estimate_wld_ms_after_stage4` estimates WLD proof time from the completed stage-4 duration and score (`4 × stage4_ms` for `|stage4_score| >= 6`, `12 × stage4_ms` for tight `< 6` margins) against `capped_span`. If the estimated WLD proof exceeds `capped_span`, the search returns the stage-4 move immediately instead of starting a likely timed-out WLD pass.

### How the search uses the limits

- **Soft limit:** `stop_iterating` is checked after each midgame iteration and after the win/loss/draw pass: no new iteration, and no exact pass, is started once the elapsed time is past the soft limit. For fixed depth it checks the depth instead (and after the win/loss/draw pass always goes on to the exact score); for solve it never stops.
- **Hard limit:** `check_abort` is called about every 1024 nodes through the shared `Searcher::count_node()` (with `last4`–`last1` batching through `flush_last_stats`). If no progress was reported for 100 ms, it first repeats the last report, so the app's analysis panel stays alive during a long iteration. When the hard limit is passed, or Move Now is requested, default C++20 builds (`STELLO_ABORT_EXCEPTIONS=ON`) unwind by throwing `Abort` (`AbortStatus` / `AbortResultBox` only in fallback builds); `Kernel::run` catches it and returns the best move found so far.
- **Cancel:** `check_abort` reads the cancel signal first. A cancelled search unwinds the same way but ends in `SearchError::Cancelled`, without a result, and the C# wrapper throws an `OperationCanceledException`, so the caller knows that nothing should be played. A search that is already cancelled when it starts returns at once.

At about `68M` nodes per second in the **Stello 7.0** `FFO #40–59` solver on 1 thread (`~72–73M` on `#40–49`, `485.5M` on 8t, `616.1M` on 16t; [Release notes](16-release-notes.md)), 1024 nodes take a few microseconds, so the search reacts to the limits and the signals almost at once. In the browser, Move Now and cancel are answered within 1 ms of the signal ([findings, gate P3](../Plans/making-stello-3-findings.md#gate-p3-release-aot-publish-in-headless-chromium-served-with-coopcoep-and-brotli)).

### The stop signals and the clock

The engine reads cancel and Move Now through the `StopSignal` abstract base class (`is_cancelled`, `is_move_now`, [search/engine.hpp](../Stello.Cpp/src/search/engine.hpp)), at the start and at every abort check:

- **On the desktop and in the tools** they are `SearchSignals`, two atomic flags that any thread may set. The C# `SearchEngine` makes one pair per engine and clears them before each search; it registers its `cancellationToken` and `moveNowToken` so that cancelling a token sets the flag at once (`stello_signals_cancel`, `stello_signals_move_now` in the C ABI). The search's main thread is the calling thread.
- **In the browser** the engine runs in a Web Worker, which cannot receive messages while the search runs. The page writes the signal into a `SharedArrayBuffer` (1 Move Now, 2 cancel), and the C++20 WebAssembly engine reads it with `Atomics.load` at every abort check (`HostStopSignal` in [wasm_exports.cpp](../Stello.Cpp/src/wasm/wasm_exports.cpp), calling `stello_js_signal()`).

**With more than 1 thread** ([chapter 06](06-midgame-search.md#threads)) only the owner thread reads the outer `StopSignal` and `clock()`. Worker threads **elide** `clock()` and outer `StopSignal` calls while `owner_active` is true, reading the atomic **`owner_abort_state`** (`kOwnerStop | kOwnerCancel`) published by the owner instead (and `Helpers::searcher` copies `root_owner->start` to avoid per-split clock calls). In release, the worst overshoot of a 150 ms move with 8 threads was 4.9 ms ([evolution 11](stello-evolution/11-phases-5-9-threads.md#the-gate-of-phase-7)).

The clock uses `std::chrono::steady_clock::now()`. Emscripten WebAssembly installs `browser_clock` ([wasm_exports.cpp](../Stello.Cpp/src/wasm/wasm_exports.cpp)), backed by `stello_js_absolute_now_ms()` (`performance.timeOrigin + performance.now()` in [stello_wasm.js](../Stello.Cpp/src/wasm/stello_wasm.js)), so every Web Worker thread shares the same time base. How each app loads the engine is in [chapter 14](14-app-integration.md).

### Move Now

This sequence shows what happens when the user clicks the prominent `[Move Now]` button or presses `Ctrl+M` while the computer thinks:

```mermaid
sequenceDiagram
    actor User
    participant VM as MainViewModel (UI thread)
    participant SE as SearchEngine (C#, background task)
    participant CE as C++20 engine (stello_engine)
    User->>VM: Move Now (Ctrl+M)
    VM->>VM: _moveNow.Cancel()
    VM->>SE: the token's registration sets the Move Now flag
    Note over CE: at the next 1024-node check
    CE->>CE: check_abort sees the flag, throws Abort::Stop
    CE->>CE: run builds the result from the best move so far
    CE-->>SE: the result through the C ABI
    SE-->>VM: SearchResult (awaited Task.Run completes)
    VM->>VM: Game.Play(result.Move), set the clock to its start value minus the search time
```

New Game, Open, Back and the other commands that change the game use the other token: `StopAsync` cancels the search and waits for it, and `ComputerMoveAsync` catches the `OperationCanceledException` and plays nothing (chapter 14).

## Worked example: time budgets

Values from `time::for_midgame` and `time::for_endgame` (soft / hard):

| Situation | Soft | Hard |
|---|---|---|
| Game clock 5 min, 60 empty squares (first move) | 5.8 s | 8.7 s |
| Game clock 5 min, 50 empty squares | 8.5 s | 12.7 s |
| Game clock 3 min, 40 empty squares | 13.0 s | 19.6 s |
| Game clock 2 min, 30 empty squares | 21.6 s | 32.4 s |
| Game clock 1 min, 20 empty squares | 10.8 s | 16.2 s |
| Game clock 30 s, 14 empty squares | 5.4 s | 8.1 s |
| 5 s per move | 3.3 s | 5.0 s |
| Endgame, 60 s left, 2 s already used for this move | 21.3 s | 31.0 s |

The game clock rows are for 1 thread. For the first move with 5 minutes: $S = 24 + \log_2 20 = 28.32$, $n = (60 - 28.32) / 2 = 15.84$, hard $= \lfloor 0.54 \cdot 0.85 \cdot 300\,000 / 15.84 \rfloor = 8\,693$ ms, soft $= 5\,795$ ms. For the endgame row: $R = 60 - 2 = 58$ s, $m = 29$ s, hard $= 2 + 29 = 31.0$ s, and soft $= 2 + \lfloor 10 \cdot 29 / 15 \rfloor = 21.3$ s (with `for_solver_capped` capping $m$ at `4 * midgame_hard_ms` after Stage 4 in `TimePerGame`).

## Design notes

- **Seconds instead of levels.** C++ had levels 0–14 that mapped to times in the tables `tider` and `rtider`. Stello uses seconds and plies directly. The formula for the game clock was the same until December 2026 (above).
- **Deadline checks instead of a timer and `longjmp`.** C++ used a Windows multimedia timer that set a flag, and jumped out of the search with `longjmp`. Stello checks the clock every 1024 nodes and unwinds: via `throw Abort` in C++20 (`STELLO_ABORT_EXCEPTIONS=ON`, [evolution 13](stello-evolution/13-stello-4-0-the-engine-in-cpp.md)) or returning `Abort` in Rust/fallback builds, never escaping across the C ABI.
- **Two kinds of stop.** C++ had a "Træk nu" (Move Now) menu item without any code behind it. Stello has both Move Now and cancel.
- **The engine does not know the clock.** The app keeps the computer's clock, passes the time left in `TimePerGame`, sets the clock after each move to its value at the start of the search minus the search time (charged once, although the display clock also ticks during the search), and restores it on Back and Forward (chapter 14).

See [Stello porting documentation.md](../Plans/Stello%20porting%20documentation.md), section 3.8.

## Where in the code

| File | Main members |
|---|---|
| [search/time.hpp](../Stello.Cpp/src/search/time.hpp), [search/limits.hpp](../Stello.Cpp/src/search/limits.hpp), [search/abort.hpp](../Stello.Cpp/src/search/abort.hpp) | `TimeBudget` (`unlimited()`), `for_midgame`, `for_solver_capped`, `estimate_wld_ms_after_stage4`, `should_admit_wld_after_stage4`, `should_admit_exact_after_wld`, `SearchLimits`, `Abort` |
| [search/engine.hpp](../Stello.Cpp/src/search/engine.hpp), [search/engine_impl.hpp](../Stello.Cpp/src/search/engine_impl.hpp) | `StopSignal`, `SearchSignals`, `owner_abort_state`, `Searcher::count_node()`, `TpgMoveState`, dynamic `TimePerGame` extension and heuristic early exit |
| [ffi/stello_ffi.cpp](../Stello.Cpp/src/ffi/stello_ffi.cpp), [wasm/wasm_exports.cpp](../Stello.Cpp/src/wasm/wasm_exports.cpp), [wasm/stello_wasm.js](../Stello.Cpp/src/wasm/stello_wasm.js) | `stello_signals_create`, `stello_signals_cancel`, `stello_signals_move_now`, `stello_signals_reset`, `HostStopSignal`, `browser_clock`, `stello_js_absolute_now_ms` |
| [SearchLimits.cs](../Stello.Net/Stello.Engine/SearchLimits.cs), [SearchResult.cs](../Stello.Net/Stello.Engine/SearchResult.cs), [SearchEngine.cs](../Stello.Net/Stello.Engine/SearchEngine.cs), [Native/StelloNative.cs](../Stello.Net/Stello.Engine/Native/StelloNative.cs) | C# `TimeControlMode`, `SearchLimits` (incl. `Threads`), `ScoreKind`, `SearchInfo`, `SearchResult`, token registration, `OperationCanceledException` on cancel |
| [Search/SearchOptions.cs](../Stello.Net/Stello.Engine/Search/SearchOptions.cs), [GameSettings.cs](../Stello.Net/Stello.App/Models/GameSettings.cs), [AnalysisViewModel.cs](../Stello.Net/Stello.App/ViewModels/AnalysisViewModel.cs) | `SoftTimePercent`, app settings, and how scores are shown |
| Preserved: [Stello.Rust/stello-core/src/search/time.rs](../Stello.Rust/stello-core/src/search/time.rs), [Stello.Engine.V2/Search/TimeControl.cs](../Stello.Net/Stello.Engine.V2/Search/TimeControl.cs) | Historical Rust 3.1 and C# 2.0 time-control implementations |

## Tests

[SearchEngineTests.cs](../Stello.Net/Stello.Engine.Tests/SearchEngineTests.cs), through the C# wrapper:

- 300 ms per move finishes within 400 ms with a legal move;
- a 10-second game clock uses at most 2 seconds for one midgame move;
- progress is reported for every depth, and repeated periodically during a long search;
- Move Now returns a legal move within 100 ms;
- cancel throws within 100 ms, and an already cancelled token throws at once.

[NativeEngineTests.cs](../Stello.Net/Stello.Engine.Tests/NativeEngineTests.cs) checks cancel and Move Now from inside the progress callback, and that the tokens of an earlier search do not stop the next one.

C++20 tests in [search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp) (`time_budget_and_for_solver_tests`, `wld_admission_decision_tests`, `progress_and_time_limit_tests`, `selective_endgame_progress_and_time_per_game_tests`, `tpg_dynamic_time_and_verified_early_exit_tests`) and [threads_tests.cpp](../Stello.Cpp/tests/threads_tests.cpp) (`stop_signals_and_time_per_move_with_eight_threads`, `phase7_p2_owner_abort_broadcast_elides_worker_clock_and_stop_calls`), plus Node WASM tests ([engine.test.mjs](../Stello.Cpp/tests/wasm/engine.test.mjs), [engine-mt.test.mjs](../Stello.Cpp/tests/wasm/engine-mt.test.mjs)).

In the app tests, [MainViewModelTests.cs](../Stello.Net/Stello.Net.Tests/MainViewModelTests.cs) check that Move Now stops the search, that the settings dialog sets the clock, and that the clock runs down during a game. The restore of the clock on Back and Forward has no test of its own.

## Further reading

- [Iterative Deepening – Chess Programming Wiki](https://www.chessprogramming.org/Iterative_Deepening): iterative deepening as the basis of time management.

---

Previous: [08 Endgame solver](08-endgame-solver.md) · Next: [10 Opening book](10-opening-book.md)
