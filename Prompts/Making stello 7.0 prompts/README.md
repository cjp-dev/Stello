# Making Stello 7.0 — Agent Prompts & Runbook

This folder contains the self-contained phase execution prompts and operating rules for implementing **Stello 7.0** from [making-stello-7-0-plan.md](../../Plans/making-stello-7-0-plan.md) (`feature/stello-7.0` → `main`, tagged `v7.0`).

- **Stello 6.0 Baseline (`v6.0` / `df9ab21`):** Beats `Egaroucid 7.8.4` (`+49` to `+274` Elo, `100 %` LOS across all `6` conditions), leads `Edax 4.7` (`+5` to `+17` Elo) and `Edax AVX 4.5.7` (`0` to `+17` Elo) on `1` thread, stands at parity on `8` threads (`-2` to `+7` Elo), solves FFO `#40–59` faster than all three baselines, and leads all `21` non-selective Level `1 / 5 / 10` eval matches.
- **Stello 7.0 Competitive Goal:** Convert `1t` narrow leads and `8t` statistical parity against `Edax 4.7` and `Edax AVX 4.5.7` into **decisive multi-thread and single-thread victories** across speed, threads, search, endgame, evaluation, and opening book.

---

## 1. Execution Sequence, Agent Selection & Effort Table

Start a **fresh conversation (fresh agent)** for every prompt below so each phase begins with a clean context window and relies on versioned state documents rather than stale chat history. See also [Stello prompts agents configuration.md](Stello%20prompts%20agents%20configuration.md) for the standalone configuration table and Orchestrator/subagent rationale.

| # | Prompt File | Phase Scope | Mode · Agent & Effort *(+ Subagents)* | Prerequisite | Gate & Edax Checkpoint |
|---:|---|---|---|---|---|
| 0 | [00 - Phase 0 Setup and v6.0 Baselines.md](00%20-%20Phase%200%20Setup%20and%20v6.0%20Baselines.md) | Create `feature/stello-7.0`, freeze `stello_engine_v6.dll`, wire `engine=stello-v6`, create `making-stello-7-0-findings.md`, capture `v6.0-ref/` baselines | **Single:** **Neon** · `Medium` | `v6.0` on `main` | **Gate P0** + snapshot update |
| 1 | [01 - Phase 1 Speed.md](01%20-%20Phase%201%20Speed.md) | 8 zero-node-change wall-time speedups (endgame MPC legal forwarding, pattern permutation, 1-ply `PatternState`, 16B `LocalTable`, TT hash key reuse, XMM `last4..2`, unified `end_local`, reciprocal `units_per_disc` & hoisted `mob_2d_ptrs`) | **Orchestrator:** **Carbon** (`High`) + **Neon** (`Medium`) subagents | Prompt `00` | **Gate S7** + snapshot update |
| 2 | [02 - Phase 2 Threads.md](02%20-%20Phase%202%20Threads.md) | Lazy `solve_root`/`end_deep` split children, 128-node split-stop polling, ancestor-first split wakes, Lazy-helper loan, lockless ABDADA `InFlightTable`, tail-reserve & congestion priority, deeper helper root adoption, futex/clock churn removal | **Single:** **Carbon** · `High` | Prompt `01` | **Gate T7** + **Edax AVX Checkpoint #1 (`500 ms 8t` & `1t`)** + snapshot update |
| 3 | [03 - Phase 3 Search.md](03%20-%20Phase%203%20Search.md) | Decision-calibrated directional ProbCut margins, owned-corner CX order in `eval1_nws`, `TimePerGame` exact admission & WLD witness optimality, work-weighted deep refutations, stages 5–6 selective endgame transitions, aborted wide PVS fail-high witnesses, shallow full-window root sorting, gradual TT age decay | **Orchestrator:** **Carbon** (`High`) + **Neon** (`Medium`) subagents | Prompt `02` | **Gate M7** + snapshot update |
| 4 | [04 - Phase 4 Endgame.md](04%20-%20Phase%204%20Endgame.md) | Certified sub-floor bounds (`LocalTable` + `SEL_EXACT` <14e), parity-centered endgame ProbCut (`b_even - 1` / `a_even + 1`), disagreement-gated Stage 3 in `Solve`, two-entry exact root witness reuse, forced single-move pre-probe & exact merging in `LocalTable`, true `empties3` in `last3_fast`, `solve_root` fail-low order preservation & `stage4`-seeded timed `±2` aspiration, `undone == 0/1` bypass in `end_deep` | **Single:** **Carbon** · `High` | Prompt `03` | **Gate EG7** + **Edax AVX Checkpoint #2 (`500 ms 8t` & `1t`)** + snapshot update |
| 5a | [05a - Phase 5.1 Evaluation Linear Super-Minimaxing.md](05a%20-%20Phase%205.1%20Evaluation%20Linear%20Super-Minimaxing.md) | Tier 3+ corpus expansion / deeper `d16` teacher (`0` `Split.Test`/`Split.Mpc` overlap), blend/ranking/shrinkage/coord-round optimization, zero-cost `stello16` audit, disjoint `Split.Mpc` / `mpc-end` refit | **Single:** **Neon** · `Extra High` | Prompt `04` | **Gate E7 (Linear)** + optional Checkpoint vs `Edax AVX` + snapshot update |
| 5b | [05b - Phase 5.2 Evaluation NNUE Experiment.md](05b%20-%20Phase%205.2%20Evaluation%20NNUE%20Experiment.md) | RTX 4080 neural evaluation (`2A` enumerated pattern tables → `2B` pattern-embedding NNUE → `2C` compact WASM square-input NNUE → `2D` conditional dual eval → desktop/web packaging decision, zero external C++ dependencies) | **Single:** **Carbon** · `High` | Prompt `05a` | **Gate E7 (Neural/Final)** + **Edax AVX Checkpoint #3 (`500 ms 8t` & `1t`)** + snapshot update |
| 6 | [06 - Phase 6 Opening Book.md](06%20-%20Phase%206%20Opening%20Book.md) | Opt-in varied play (margin `0` exact + cumulative loss + `Unknown` safety), offline bridge / guarded live verification, `book_feed_hash` hints, rebuilding master book from `6,000` to `10,000` positions (`EngineVersion = 7`) & payload/panel gates | **Orchestrator:** **Neon** (`High`) + **Hydrogen** (`High`) subagents | Prompt `05b` | **Gate B7** + snapshot update |
| 7 | [07 - Phase 7 Final Matches, Docs and v7.0 Release.md](07%20-%20Phase%207%20Final%20Matches%2C%20Docs%20and%20v7.0%20Release.md) | Final `starts-v6.txt` timed matrix (`1t`/`8t`), FFO `#40–59`, Level `1/5/10` eval matches, `7.0.0` version bump, `docs/31` + Part 1/Glossary/References update, `main` fast-forward, `v7.0` tag, Azure SWA deploy, live browser check, final snapshot | **Orchestrator:** **Neon** (`High`) + **Hydrogen** (`Medium`) subagents | Prompt `06` | **Release Gate (`v7.0`)** + final live check & snapshot |

---

## 2. Shared Policies Enforced by Every Prompt

### A. Fresh Agent & Dated Project Snapshot Chain
- Every prompt starts by locating and reading the **newest** `Content and state of the Stello project as of YYYY.MM.DD.md` in the repository root (starting from [Content and state of the Stello project as of 2026.12.13.md](../../Content%20and%20state%20of%20the%20Stello%20project%20as%20of%202026.12.13.md)), plus `Plans/making-stello-7-0-findings.md`, plus the relevant phase section of `Plans/making-stello-7-0-plan.md`.
- Every prompt ends only after:
  1. Removing temporary `SearchOptions` switches (`SearchOptions` / `opt=`) for all accepted or rejected experiments (updating parity fixtures/signatures only when an accepted non-Phase-1 change alters node counts).
  2. Passing the cross-platform gate (`0` warnings, `zmm = 0`, all `5` C++ presets, `.NET -c Release -warnaserror`, WASM ST/MT `20/20` Node tests).
  3. Appending verified results to `Plans/making-stello-7-0-findings.md`.
  4. Updating and `git mv`-ing `"Content and state of the Stello project as of YYYY.MM.DD.md"` to the current completion date so the next fresh agent onboards from exact current ground truth.
  5. Committing cleanly on `feature/stello-7.0` (`cjp-dev <cjp230364@gmail.com>` + `Co-Authored-By: Antigravity <noreply@google.com>`) + `git fsck --no-dangling`, and asking the user before pushing.

### B. Bounded, Evidence-Gated Discovery (Following New Ideas During Implementation)
- Agents **are allowed and encouraged** to pursue new ideas discovered during implementation **within their current phase** only when all four conditions hold:
  1. **Evidence first:** Backed by profiling, `llvm-objdump -d` disassembly, live node/hit counters, or offline corpus replay (not guesswork).
  2. **Ledger check:** Not already falsified in that phase's **`Screened out`** section or Stello `5.0`/`6.0` findings.
  3. **Switch discipline:** Implemented cleanly behind a temporary `SearchOptions` (`opt=`) switch before A/B testing, and completely removed/reverted if rejected.
  4. **Scope & long-run rule:** Out-of-phase ideas (e.g., an evaluation idea spotted during Speed/Search) are logged under **`Deferred / Future Ideas`** in `Plans/making-stello-7-0-findings.md` instead of crossing phase boundaries, and any test/match/training run up to `24 h` must announce purpose, estimated duration, and estimated end time in chat before starting (`> 24 h` requires explicit user approval first).

### C. Working Rule #1 (Long Runs, Mandatory Visible Chat Reporting, & Equal-Idle Discipline)
- The agent may autonomously start **any test, benchmark, match, training, or book-build run estimated to last up to 24 hours**. Only runs estimated to exceed **24 hours** require presenting a numbered list with time estimates and waiting for the user's explicit go first.
- **MANDATORY VISIBLE CHAT REPORTING (NEVER COLLAPSE OR SKIP):** In Antigravity, any text emitted alongside tool calls is collapsed inside `Worked for Xs >`. Therefore, the **final visible reply** of every turn where you pause to wait on a background run MUST contain both of the following sections as applicable (never write a bare `"<name> is running in the background"` message, and never drop the previous run's result when chaining directly into the next run!):
  - **If a previous test/match just finished in this turn:**
    - `Finished: <name> (<actual duration>) — <score %, W/D/L, Elo (95% CI), LOS, discs/g, NPS | or nodes, time, NPS, delta vs control>`
  - **Whenever starting a new background test/match/training/book run:**
    - `Started: <name>`
    - `Purpose: <1-line reason / gate / hypothesis>`
    - `Start time: <HH:MM> | Estimated duration: <~Xh Ym> | Estimated end: <HH:MM>`
- For every benchmark/match/training run (short or long), verify an **idle CPU/GPU** first, run nothing heavy concurrently, stage equal-compiler `clang-release\stello_engine.dll`, and preserve `.games.jsonl` `--resume` logs.

### D. Periodic Edax AVX Checkpoints
- To track cumulative multi-thread and single-thread progress toward beating Edax decisively, Prompts `02` (after Threads), `04` (after Endgame), and `05a`/`05b` (after Evaluation settles) schedule **`500 ms 8t` (`--workers 1`) and `500 ms 1t` (`--workers 8`)** checkpoint matches (`1,174` games on `starts-v6.txt`, `book=off`, `hash-bits=19` vs `21`) against **Edax AVX `4.5.7`** (`engine=edax-avx`). Because each checkpoint is well under `24 h`, the agent may start them directly after stating the purpose, estimated duration, and estimated end time in chat.

---

## 3. Windows Environment & Benchmark Pitfalls Cheat-Sheet

Include these operational checks across all phases so agents avoid silent benchmark distortions:

1. **Shell is Windows PowerShell 5.1:** Never use `&&` or `||`; chain commands with `;` and check `if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }`.
2. **C++ Toolchain Activation (`vcvars64.bat` + LLVM + VS CMake/Ninja):** Native CMake presets require calling VS BuildTools `vcvars64.bat` AND having `C:\Program Files\LLVM\bin`, VS CMake, and VS Ninja on `PATH` inside `cmd /c` (see existing scripts or configure via `vcvars64.bat`).
3. **CRITICAL — Equal-Compiler `Stello.Benchmark` DLL Staging:** `dotnet build -c Release` compiles `Stello.Cpp/build/windows-ffi/stello_engine.dll` with the MSVC-driver/FFI flags, whereas equal-compiler benchmarks and `stello-v6` (`clang-release`) use **`Stello.Cpp/build/clang-release/stello_engine.dll`**. Whenever running timed `.NET` matches or FFO `solve-bench`, explicitly copy `clang-release\stello_engine.dll` over `Stello.Benchmark`'s output DLL **and verify both sides' SHA-256 hashes and speeds match equal flags**.
4. **Zero-ZMM Audit (`zmm = 0`):** Every AVX-512 build (`clang-release`, `clang-native`, `windows-ffi`) must pass:
   - `(& "C:\Program Files\LLVM\bin\llvm-objdump.exe" -d <dll> | Select-String -Pattern 'zmm' | Measure-Object).Count -eq 0`
5. **Verified External Engine Identities:** Never alter or mislabel upstream versions:
   - `engine=edax`: **Edax `4.7`** (`edax-reversi-master/bin/wEdax-native.exe`, `-hash-bits 21`)
   - `engine=edax-avx`: **Edax AVX `4.5.7`** (`edax-reversi-AVX-master/bin/wEdax-avx-native.exe`, `-hash-bits 21`)
   - `engine=egaroucid-cpp`: **Egaroucid `7.8.4`** (`Egaroucid-main` via `Egaroucid.Runner`, `-hash-bits 21`)
6. **Git Never-Commit Exclusions:** Never stage or commit `Training data/`, GPU `.pt`/`.onnx`/`.ckpt` checkpoints, `Egaroucid-main/`, `edax-reversi-*/`, `Stello.Cpp/ref/`, `Stello.Cpp/build/`, `wwwroot/engine*/`, `.vscode/`, `scratch/`, `*.profraw`, `*.profdata`, or `Plans/benchmark-results/*.games.jsonl`.
