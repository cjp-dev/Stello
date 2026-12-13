# Stello 7.0 — Prompts Agents Configuration

Use a **fresh conversation (new agent)** for every prompt in sequence so each phase starts cleanly from the latest `Content and state of the Stello project as of YYYY.MM.DD.md` snapshot and `Plans/making-stello-7-0-findings.md`.

*(Effort note: **Carbon** supports `Low` / `Medium` / `High` [max `High`]; **Neon** and **Hydrogen** support `Low` / `Medium` / `High` / `Extra High`.)*

## Prompt Sequence, Agents, Effort & Checkpoints

| # | Prompt | Mode | Primary / Orchestrator Agent | Subagent Model & Effort | Focus & Checkpoints |
|---:|---|---|---|---|---|
| 0 | [00 - Phase 0 Setup and v6.0 Baselines.md](00%20-%20Phase%200%20Setup%20and%20v6.0%20Baselines.md) | Single Agent | **Neon** · `Medium` | — | Branch `feature/stello-7.0`, freeze `stello_engine_v6.dll`, wire `stello-v6`, `v6.0-ref/` + `microbench` + WASM baselines (**Gate P0**) |
| 1 | [01 - Phase 1 Speed.md](01%20-%20Phase%201%20Speed.md) | **Orchestrator** | **Carbon** · `High` | **Neon** · `Medium` | Zero-node-change speedups 1–8 (`known_legal`, pattern perm, `LocalTable` 16B, key reuse, XMM `last4..2`, unified `end_local`, reciprocal `units_per_disc` + `mob_2d_ptrs_`, **Gate S7**) |
| 2 | [02 - Phase 2 Threads.md](02%20-%20Phase%202%20Threads.md) | Single Agent | **Carbon** · `High` | — | Lazy split prep, 128-node split polling, ancestor-first wakes, helper loan, ABDADA `InFlightTable`, tail reserve, deeper helper adoption, futex/clock trim (**Gate T7** + **Edax AVX Checkpoint #1**) |
| 3 | [03 - Phase 3 Search.md](03%20-%20Phase%203%20Search.md) | **Orchestrator** | **Carbon** · `High` | **Neon** · `Medium` | Directional ProbCut, owned-corner CX, `TimePerGame` admission, work-weighted NWS, stages `5–6`, aborted scout witnesses, `d1–d3` full root sort, gradual TT age decay (**Gate M7**) |
| 4 | [04 - Phase 4 Endgame.md](04%20-%20Phase%204%20Endgame.md) | Single Agent | **Carbon** · `High` | — | Sub-floor `LocalTable`/`SEL_EXACT`, parity-centered `mpc-end`, Stage 3 disagreement in `Solve`, two-entry exact witness reuse, `LocalTable` single-move/exact-merge, `empties3`, `solve_root` fail-low order + `stage4` `±2` aspiration, `undone == 0/1` bypass (**Gate EG7** + **Edax AVX Checkpoint #2**) |
| 5a | [05a - Phase 5.1 Evaluation Linear Super-Minimaxing.md](05a%20-%20Phase%205.1%20Evaluation%20Linear%20Super-Minimaxing.md) | Single Agent | **Neon** · `Extra High` | — | Tier 3+ / `d16` teacher (`0` `Split.Test`/`Split.Mpc` overlap), blend/ranking/shrinkage/coord-round optimization, `stello16` audit, `Split.Mpc` refit (**Gate E7 Linear**) |
| 5b | [05b - Phase 5.2 Evaluation NNUE Experiment.md](05b%20-%20Phase%205.2%20Evaluation%20NNUE%20Experiment.md) | Single Agent | **Carbon** · `High` | — | RTX 4080 neural eval (`2A` enumerated tables → `2B` desktop NNUE → `2C` WASM NNUE → `2D` conditional dual eval → desktop/web decision, **Gate E7 Final** + **Edax AVX Checkpoint #3**) |
| 6 | [06 - Phase 6 Opening Book.md](06%20-%20Phase%206%20Opening%20Book.md) | **Orchestrator** | **Neon** · `High` | **Hydrogen** · `High` | Opt-in varied play, offline bridge & guarded live verify, `book_feed_hash` hints, `6,000 → 10,000`-position `v7` book (`EngineVersion = 7`, **Gate B7**) |
| 7 | [07 - Phase 7 Final Matches, Docs and v7.0 Release.md](07%20-%20Phase%207%20Final%20Matches%2C%20Docs%20and%20v7.0%20Release.md) | **Orchestrator** | **Neon** · `High` | **Hydrogen** · `Medium` | Final `starts-v6.txt` matches, FFO `#40–59`, Level `1/5/10`, `7.0.0` bump, 33-chapter docs, `main` fast-forward + `v7.0` tag, Azure SWA deploy, live browser verification, final snapshot |

---

## Why These Orchestrator & Subagent Pairings

- **Prompts `01` (Speed) & `03` (Search) — Carbon (`High`) + Neon (`Medium`) subagents:** Both phases test `8` tricky C++20/SIMD/ProbCut hypotheses one-by-one where parity bugs, subtle AVX2/EVEX register-pressure shifts, or TT/MPC regressions happen easily; **Carbon (`High`)** oversees experimental rigor and disassembly/parity verification while **Neon (`Medium`)** handles focused isolated A/B edits, builds, and benchmark sweeps cleanly.
- **Prompt `06` (Opening Book) — Neon (`High`) + Hydrogen (`High`) subagents:** Coordinating multi-hour `BookTool` pipelines (`trim` → `recalc` → `calclib` → `exit-repair` → `expand` → `fill`), `[lo, hi]` interval provenance invariants, and desktop/web SHA-256/`localStorage` verification suits **Neon (`High`)** planning paired with **Hydrogen (`High`)** subagents for C# tests, build checks, and book verification tasks.
- **Prompt `07` (Final Matches, Docs & Release) — Neon (`High`) + Hydrogen (`Medium`) subagents:** **Neon (`High`)** orchestrates release gating, changelog/Chapter 31 coherence, `main` merge/tagging, and deploy monitoring, while **Hydrogen (`Medium`)** cleanly executes doc formatting edits, link-check scripts, and build runs.
