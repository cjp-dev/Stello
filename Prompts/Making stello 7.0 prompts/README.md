# Making Stello 7.0 — Agent Prompts & Runbook

This folder contains the phase execution prompts and operating rules for implementing **Stello 7.0** from [making-stello-7-0-plan.md](../../Plans/making-stello-7-0-plan.md) and the [second-pass investigation plan](../../Plans/making-stello-7-0-second-pass-plan.md) (`feature/stello-7.0` → `main`, tagged `v7.0`).

**After first-pass linear evaluation:** `05a` → `SP01` → `SP02` → `SP03` → `SP04` → `SP05` → `06` → `07`. Run the five second-pass prompts (`SP01`–`SP05`) with **Google Antigravity** before Phase 6 Opening Book. `SP01`–`SP04` keep the adopted linear evaluator fixed; `SP05` audits and tests linear evaluation on the accepted search. *(Scope update 2026-12-21: continued huge-corpus Linear Super-Minimaxing, Factorization Machine `SP06`, and NNUE `05b` moved to [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md) and [Prompts/Making stello 8.0 prompts/README.md](../Making%20stello%208.0%20prompts/README.md).)* See the [second-pass protocol](#4-second-pass-protocol).

- **Stello 6.0 Baseline (`v6.0` / `df9ab21`):** Beats `Egaroucid 7.8.4` (`+49` to `+274` Elo, `100 %` LOS across all `6` conditions), leads `Edax 4.7` (`+5` to `+17` Elo) and `Edax AVX 4.5.7` (`0` to `+17` Elo) on `1` thread, stands at parity on `8` threads (`-2` to `+7` Elo), solves FFO `#40–59` faster than all three baselines, and leads all `21` non-selective Level `1 / 5 / 10` eval matches.
- **Stello 7.0 Competitive Goal:** Convert `1t` narrow leads and `8t` statistical parity against `Edax 4.7` and `Edax AVX 4.5.7` into **decisive multi-thread and single-thread victories** across speed, threads, search, endgame, evaluation, and opening book.

---

## 1. Execution Sequence, Agent Selection & Effort Table

Start a **fresh conversation (fresh agent)** for every prompt below so each phase begins with a clean context window and relies on versioned state documents rather than stale chat history. See also [Stello prompts agents configuration.md](Stello%20prompts%20agents%20configuration.md) for the standalone configuration table and rationale.

| # | Prompt File | Phase Scope | Mode · Agent & Effort | Prerequisite | Gate & Edax Checkpoint |
|---:|---|---|---|---|---|
| 0 | [00 - Phase 0 Setup and v6.0 Baselines.md](00%20-%20Phase%200%20Setup%20and%20v6.0%20Baselines.md) | Create `feature/stello-7.0`, freeze `stello_engine_v6.dll`, wire `engine=stello-v6`, create `making-stello-7-0-findings.md`, capture `v6.0-ref/` baselines | **Single:** **Neon** · `Medium` | `v6.0` on `main` | **Gate P0** + snapshot update |
| 1 | [01 - Phase 1 Speed.md](01%20-%20Phase%201%20Speed.md) | 8 zero-node-change wall-time speedups (endgame MPC legal forwarding, pattern permutation, 1-ply `PatternState`, 16B `LocalTable`, TT hash key reuse, XMM `last4..2`, unified `end_local`, reciprocal `units_per_disc` & hoisted `mob_2d_ptrs`) | **Orchestrator:** **Carbon** (`High`) + **Neon** (`Medium`) subagents | Prompt `00` | **Gate S7** + snapshot update |
| 2 | [02 - Phase 2 Threads.md](02%20-%20Phase%202%20Threads.md) | Lazy `solve_root`/`end_deep` split children, 128-node split-stop polling, ancestor-first split wakes, Lazy-helper loan, lockless ABDADA `InFlightTable`, tail-reserve & congestion priority, deeper helper root adoption, futex/clock churn removal | **Single:** **Carbon** · `High` | Prompt `01` | **Gate T7** + **Edax AVX Checkpoint #1 (`500 ms 8t` & `1t`)** + snapshot update |
| 3 | [03 - Phase 3 Search.md](03%20-%20Phase%203%20Search.md) | Decision-calibrated directional ProbCut margins, owned-corner CX order in `eval1_nws`, `TimePerGame` exact admission & WLD witness optimality, work-weighted deep refutations, stages 5–6 selective endgame transitions, aborted wide PVS fail-high witnesses, shallow full-window root sorting, gradual TT age decay | **Orchestrator:** **Carbon** (`High`) + **Neon** (`Medium`) subagents | Prompt `02` | **Gate M7** + snapshot update |
| 4 | [04 - Phase 4 Endgame.md](04%20-%20Phase%204%20Endgame.md) | Certified sub-floor bounds (`LocalTable` + `SEL_EXACT` <14e), parity-centered endgame ProbCut (`b_even - 1` / `a_even + 1`), disagreement-gated Stage 3 in `Solve`, two-entry exact root witness reuse, forced single-move pre-probe & exact merging in `LocalTable`, true `empties3` in `last3_fast`, `solve_root` fail-low order preservation & `stage4`-seeded timed `±2` aspiration, `undone == 0/1` bypass in `end_deep` | **Single:** **Carbon** · `High` | Prompt `03` | **Gate EG7** + **Edax AVX Checkpoint #2 (`500 ms 8t` & `1t`)** + snapshot update |
| 5a | [05a - Phase 5.1 Evaluation Linear Super-Minimaxing.md](05a%20-%20Phase%205.1%20Evaluation%20Linear%20Super-Minimaxing.md) | Tier 3+ corpus expansion / deeper `d16` teacher (`0` `Split.Test`/`Split.Mpc` overlap), blend/ranking/shrinkage/coord-round optimization, zero-cost `stello16` audit, disjoint `Split.Mpc` / `mpc-end` refit | **Single:** **Neon** · `Extra High` | Prompt `04` | **Gate E7 (Linear)** + optional Checkpoint vs `Edax AVX` + snapshot update |
| SP01 | [SP01 - Second Pass Speed.md](SP01%20-%20Second%20Pass%20Speed.md) | Local write guard, fixed weight addresses, side-relative scouts, three-hole mask | **Orchestrator:** **Neon** (`Extra High`) planner + **Neon** (`High`) executor | Prompt `05a` | **Gate S7** · identical work, lower wall time |
| SP02 | [SP02 - Second Pass Threads.md](SP02%20-%20Second%20Pass%20Threads.md) | Split locks, duplicate parent TT probe, serial wave fallback, incumbent vote veto | **Single:** **Carbon** · `High` | Prompt `SP01` | **Gate T7** · parallel time, safety and play |
| SP03 | [SP03 - Second Pass Search.md](SP03%20-%20Second%20Pass%20Search.md) | Verifier horizons, four-ply scout order, nested near-low margin | **Orchestrator:** **Neon** (`Extra High`) planner + **Neon** (`High`) executor | Prompt `SP02` | **Gate M7** · held-out risk, work and equal-clock decisions |
| SP04 | [SP04 - Second Pass Endgame.md](SP04%20-%20Second%20Pass%20Endgame.md) | 14e certified stores, 26–29e preparation, deferred reply scoring, post-pass witnesses | **Single:** **Carbon** · `High` | Prompt `SP03` | **Gate EG7** · proof, cold solves, retained turns and play |
| SP05 | [SP05 - Second Pass Linear Evaluation Super-Minimaxing.md](SP05%20-%20Second%20Pass%20Linear%20Evaluation%20Super-Minimaxing.md) | Audit splits and regret, improve the fit, scale useful labels and self-play, retest 64-slot patterns | **Orchestrator:** **Neon** (`Extra High`) planner + **Neon** (`High`) executor | Prompt `SP04` | **Gate E7 (SP05 linear)** · fresh 500 ms primary, 2 s, 8t and paired Edax checks |
| 6 | [06 - Phase 6 Opening Book.md](06%20-%20Phase%206%20Opening%20Book.md) | Deviation book format `v3` & deviation-aware learner (book tool, desktop, Stello GGS), offline bridge discovery, rebuilding master book from `6,000` to `10,000` positions (`EngineVersion = 7`) & payload/panel gates *(play-time variety, live verify & `book_feed_hash` moved to [Stello 9 possible book improvments.md](../../Plans/Stello%209%20possible%20book%20improvments.md))* | **Orchestrator:** **Neon** (`High`) + **Hydrogen** (`High`) subagents | Prompt `SP05` (Stello GGS merged, `eccf31c`) | **Gate B7** + snapshot update |
| 7 | [07 - Phase 7 Final Matches, Docs and v7.0 Release.md](07%20-%20Phase%207%20Final%20Matches%2C%20Docs%20and%20v7.0%20Release.md) | Match adapters for Edax FM, Kuroobi and neural-reversi; final `33`-match `starts-v6.txt` timed matrix (about `73 h`, approved once) vs Stello 6.0, Egaroucid, Edax AVX, Edax FM, Kuroobi and neural-reversi; FFO `#40–59`, Level `1/5/10` eval matches, `7.0.0` version bump, `docs/31` + Part 1/Glossary/References update, `main` fast-forward, `v7.0` tag, Azure SWA deploy, live browser check, final snapshot | **Orchestrator:** **Neon** (`High`) + **Hydrogen** (`Medium`) subagents | Prompt `06` | **Release Gate (`v7.0`)** + final live check & snapshot |

---

## 2. Shared Policies Enforced by Every Prompt

### A. Fresh Agent & Dated Project Snapshot Chain
- Every prompt starts by locating and reading the **newest** `Content and state of the Stello project as of YYYY.MM.DD.md` in the [repository root](../../), then `Plans/making-stello-7-0-findings.md` and the applicable plan. For `SP01`–`SP05`, read the original working rules but use the **second-pass** phase, exclusions and gate.
- Every successful handoff requires:
  1. Removing temporary `SearchOptions` switches (`SearchOptions` / `opt=`) for all accepted or rejected experiments. Never regenerate signatures for `01`, `SP01` or `SP02`; only update affected fixtures after accepting an intentional deterministic change.
  2. Passing the cross-platform gate (`0` warnings, `zmm = 0`, all `5` C++ presets, `.NET -c Release -warnaserror`, WASM ST/MT `20/20` Node tests).
  3. Appending verified results to `Plans/making-stello-7-0-findings.md`.
  4. Updating the snapshot with the accepted state and next prompt; use `git mv` to the completion date only if the date changed.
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
- To track cumulative multi-thread and single-thread progress toward beating Edax decisively, Prompts `02` (after Threads), `04` (after Endgame), and `05a` (after Phase 5.1 Linear Evaluation) scheduled **`500 ms 8t` (`--workers 1`) and `500 ms 1t` (`--workers 8`)** checkpoint matches (`1,174` games on `starts-v6.txt`, `book=off`, `hash-bits=19` vs `21`) against **Edax AVX `4.5.7`** (`engine=edax-avx`), with Prompt `07` running the complete final `100 / 500 / 2,000 ms` (`1t` & `8t`) release matrix. Because each checkpoint is well under `24 h`, the agent may start them directly after stating the purpose, estimated duration, and estimated end time in chat.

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
   - `engine=edax-fm` *(built in Phase 7)*: **Edax FM `4.6`** (`edax-fm-reversi-master`, its own adapter and [verified FM weights](../../Plans/Stello%207%20Edax%20FM%20Evaluation.md); never override the stock/AVX weights)
   - `engine=kuroobi` and `engine=neural-reversi` *(built in Phase 7)*: NNUE engines through a GTP adapter. neural-reversi takes only whole seconds per move.
   - `engine=egaroucid-cpp`: **Egaroucid `7.8.4`** (`Egaroucid-main` via `Egaroucid.Runner`, `-hash-bits 21`)
6. **Git Never-Commit Exclusions:** Never stage or commit `Training data/`, GPU `.pt`/`.onnx`/`.ckpt` checkpoints, `Egaroucid-main/`, `edax-reversi-*/`, `edax-fm-reversi-master/`, `kuroobi-main/`, `neural-reversi-main/`, external engines' weights, `Stello.Cpp/ref/`, `Stello.Cpp/build/`, `wwwroot/engine*/`, `.vscode/`, `scratch/`, `*.profraw`, `*.profdata`, or `Plans/benchmark-results/*.games.jsonl`.

---

## 4. Second-pass protocol

Use this with Sections 2–3 for **each** of `SP01`–`SP05`. The [second-pass plan](../../Plans/making-stello-7-0-second-pass-plan.md) describes hypotheses and offline checks, **not measured wins**. *(Phase 6 FM / `SP06` and `05b` NNUE moved to [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md) and [Prompts/Making stello 8.0 prompts/README.md](../Making%20stello%208.0%20prompts/README.md).)*

1. **Identify the control before running.** Read the [Phase 5.1 Frozen Controls table](../../Plans/making-stello-7-0-findings.md) and verify size and full SHA-256 for the original `Stello.Net/Book/stello-eval.bin` at `2394e65` (`p51-s16-t3pure-k50mh.bin`, 9,154,938 B) and `Stello.Cpp/ref/stello_engine_v7_p51.dll` (10,061,824 B). The plan reported missing ignored files. Recover the exact freeze if necessary; stop and request it if unverifiable. Neither a staged DLL nor `60000` / ABI 3 establishes identity. Check the clean `2394e65` source baseline against the freeze. Record the actual accepted revision, DLL and model hashes on entry. Keep intervening accepted changes on **both** sides; never overwrite the freeze.
2. **Measure before editing.** Start with each item's first counter and stop condition. Record a substantiated rejection rather than forcing an implementation. For survivors compare one temporary `SearchOptions` / `opt=` change with its immediate accepted predecessor. `SP01`–`SP04` keep P5.1 fixed; no retraining. [SP05](../../Plans/making-stello-7-0-second-pass-plan.md#phase-5-evaluation-super-minimaxing-linear-patterns) tests linear fits against P5.1 with the accepted search fixed and explicit `eval=` files. Tier 2 is diagnostic only. No FM, NNUE, or book changes. Leave out-of-scope leads in findings.
3. **Compare complete results.** Freeze suite IDs and limits. Reject missing, extra or duplicate IDs and missing fields. Capture **ID, move, score, kind, depth, nodes, evaluations** from native/FFI and WASM results. Benchmark JSON takes per-root minima and omits evaluations; `--compare` checks only overlapping moves, scores and nodes. Require deterministic `1t` agreement within each build across forced Portable/V3/V4 and WASM ST/MT1. `SP01` and `SP02` also require exact A/B equality, including ties and passes, and all 105 unchanged signatures on every path, not just Node's samples.
4. **Time cleanly.** Apply the idle, announcement, approval, visible reporting and resume rules in Section 2C. Only the executor (`SP01`, `SP03`, `SP05`) or single agent (`SP02`, `SP04`) runs jobs, one at a time. Strip counters before timing; stage and hash equal `clang-release` builds after .NET builds, same CPU tier, `hash-bits=19`, `book=off`, warm-up and per-root resets. Measure A/A noise, then repeat alternating A/B and B/A **whole passes** (`--passes 1`). Report median wall time, paired deltas, spread and tails. Separate retained-table replays. Require repeatable gains beyond noise without repeatable regressions.
5. **SP05:** Follow the [review](../../Plans/Stello%207%20Linear%20Evaluation%20Super-Minimaxing.md) and predeclare a fresh family-separated 500 ms 1t primary, separate 2 s/8t checks and interleaved incumbent/challenger comparisons vs Edax AVX. Reserve separate untouched confirmation families for Stello 8.0's Linear, FM, and NNUE tracks. `starts-v6.txt` is historical only here. SP05 exceptions require explicit owner approval.
6. **Close one phase at a time.** Revert rejected experiments, remove switches and retest the clean combination against phase entry. Require all five C++ presets, CTest, ASan/UBSan, zero native `zmm`, .NET Release `-warnaserror` and all test projects, WASM ST/MT Node tests, zero warnings and no new runtime dependencies. Append a distinct **Second pass SPxx** section to `Plans/making-stello-7-0-findings.md` with controls, commands, per-item decisions, evidence, remaining leads and next prompt. Use distinct `sp01_` … `sp05_` report names in `Plans/benchmark-results/`. Follow Section 2A for snapshot and Git. **Keeping none is valid; a blocked gate is not a pass.** Stop at handoff; the next prompt starts in a fresh conversation.
