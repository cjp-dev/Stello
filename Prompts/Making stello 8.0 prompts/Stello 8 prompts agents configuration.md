# Stello 8.0 — Prompts Agents Configuration

Use a **fresh conversation (new agent)** for every prompt in sequence so each phase starts cleanly from the latest `Content and state of the Stello project as of YYYY.MM.DD.md` snapshot and `Plans/making-stello-8-0-findings.md`.

Run **Stello 8.0** ([making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md)) in strict order after **Stello 7.0 (`v7.0`)** ships on `main`:
**`00` → `01` → (`01a` on the laptop ∥ `01b` on the Ryzen) → `02` → `03` → `04` → `05`**.

Exception (decided 2026-12-21): Prompt `01` and the two corpus campaigns may start before `v7.0` ships and before `00`, once the AVX-512 blocker is fixed, on a pre-release corpus engine that Prompt `00` later checks for byte-identical output. See [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md#two-machine-setup-decided-2026-12-21).

For Orchestrator prompts (`01a`, `01b`, `02`, `03`, `05`), use [Orchestrator](https://antigravity.google/docs/models/#orchestrator) so the planner designs gates/checks and reviews evidence while the executor runs builds, shards, and matches serially.

*(Effort note: **Carbon** supports `Low` / `Medium` / `High` [max `High`]; **Neon** and **Hydrogen** support `Low` / `Medium` / `High` / `Extra High`.)*

## Prompt Sequence, Agents, Effort & Gates

| # | Prompt | Mode | Primary / Planner | Executor or Subagent | Focus & Gate |
|---:|---|---|---|---|---|
| 0 | [00 - Phase 0 Setup and v7.0 Baselines.md](00%20-%20Phase%200%20Setup%20and%20v7.0%20Baselines.md) | Single Agent | **Neon** · `Medium` | — | Branch `feature/stello-8.0`, freeze `stello_engine_v7.dll`, wire `stello-v7`, `v7.0-ref/` + `microbench` + WASM + eval baselines, verify manifests & RTX 4080 (**Gate P8**) |
| 1 | [01 - Phase 1 Two-Machine Corpus Setup.md](01%20-%20Phase%201%20Two-Machine%20Corpus%20Setup.md) | Single Agent per machine | **Neon** · `Medium` (Ryzen) | Claude Code or the owner (laptop) | One frozen corpus engine, laptop inputs hash-verified, target table, `--shard 99` byte-identical on both machines |
| 1a | [01a - Phase 1a High-Volume Clean Midgame Corpus.md](01a%20-%20Phase%201a%20High-Volume%20Clean%20Midgame%20Corpus.md) | **Orchestrator** (laptop) | **Neon** · `High` | **Neon** · `High` | Dataset 1 (`~100–180 h`, `~70–130M` `d14/d16` clean midgame rows in resumable `~12–18 h` shards), `0/0/0` leaks & Edax/Egaroucid stored-label audit (**Gate D8a**) |
| 1b | [01b - Phase 1b Deeper d18-22e-pd10 Clean Corpus.md](01b%20-%20Phase%201b%20Deeper%20d18-22e-pd10%20Clean%20Corpus.md) | **Orchestrator** (Ryzen) | **Neon** · `High` | **Neon** · `High` | Dataset 2 (`~140 h`, `~30–40M` `d18/22e/pd10` deeper clean rows in resumable `~14–18 h` shards), combined `~120–190M` manifest & `--dedup best` audit (**Gate D8b / D8**) |
| 2 | [02 - Phase 2 Linear Evaluation Super-Minimaxing.md](02%20-%20Phase%202%20Linear%20Evaluation%20Super-Minimaxing.md) | **Orchestrator** | **Neon** · `Extra High` | **Neon** · `High` | Track 1 Linear Super-Minimaxing on `~120–190M` clean corpus, `Split.Mpc` live audit, untouched `sp05_*` primary/check/sealed & paired Edax AVX (**Gate E8-Linear**) |
| 3 | [03 - Phase 3 Factorization Machine Evaluation.md](03%20-%20Phase%203%20Factorization%20Machine%20Evaluation.md) | **Orchestrator** | **Neon** · `Extra High` | **Neon** · `High` | Track 2 D4-tied FM correction, `int8`/`int64` `STELLOEV` v5, Portable/V3/V4 (`zmm=0`)/WASM SIMD128, optional `edax-fm`, untouched `sp06_reserve_*` (**Gate E8-FM**) |
| 4 | [04 - Phase 4 NNUE Neural Evaluation Experiment.md](04%20-%20Phase%204%20NNUE%20Neural%20Evaluation%20Experiment.md) | Single Agent | **Carbon** · `High` | — | Track 3 RTX 4080 neural eval (`4A` enumerated tables → `4B` desktop NNUE → `4C` WASM NNUE → `4D` dual eval → `4E` packaging decision), untouched `05b_reserve_*` & `TEST_SEALED` (**Gate E8-NNUE**) |
| 5 | [05 - Phase 5 Final Matches, Docs and v8.0 Release.md](05%20-%20Phase%205%20Final%20Matches%2C%20Docs%20and%20v8.0%20Release.md) | **Orchestrator** | **Neon** · `High` | **Hydrogen** · `Medium` | `v8` book re-search + final `starts-v6.txt` matches (all clocks vs `v7`, `v6`, Edax, Egaroucid; `500 ms 1t` vs `v5`..`v1`), approved once as one campaign, FFO `#40–59`, Level `1/5/10`, `8.0.0` bump, 34-chapter docs, `main` ff + `v8.0` tag, Azure SWA deploy & live check (**Gate R8**) |

---

## Why These Agent Choices

- **Prompt `00` (Setup & `v7.0` Baselines) — Neon (`Medium`):** Clean, deterministic setup, DLL freeze, `engine=stello-v7` wiring, manifest hashing, and baseline capture.
- **Prompts `01a` & `01b` (Huge Clean Corpus Generation) — Neon (`High`) planner + Neon (`High`) executor:** Resumable multi-day data generation across `10` and `9` shards on two machines at the same time requires strict shard accounting, leak/teacher verification after every batch, and disciplined `> 24 h` approval + visible chat reporting; splitting `01a` and `01b` into separate fresh conversations prevents context saturation.
- **Prompt `02` (Track 1: Linear Super-Minimaxing) — Neon (`Extra High`) planner + Neon (`High`) executor:** Planner enforces statistical discipline, single-factor ablations, OOF denoising validation, live `Split.Mpc` risk audits, and family-clustered bootstrap inference; executor runs training, audits, and matches serially.
- **Prompt `03` (Track 2: Factorization Machine) — Neon (`Extra High`) planner + Neon (`High`) executor:** Planner checks multiset interaction gradients, D4 tying, signed `int64` overflow proofs, `STELLOEV` v5 contracts, and independent gates; executor implements and benchmarks one arm at a time across native SIMD and WASM.
- **Prompt `04` (Track 3: NNUE / Neural Evaluation) — Carbon (`High`) alone:** Keeps RTX 4080 PyTorch quantization, C++20 `vpdpbusd`/`vpmaddubsw`/WASM SIMD128 incremental accumulator integration, `zmm = 0` invariants, and desktop/web packaging trade-offs in one unified engineering context.
- **Prompt `05` (Final Matches, Docs & `v8.0` Release) — Neon (`High`) planner + Hydrogen (`Medium`) executor:** **Neon (`High`)** oversees release gating, Chapter `32` technical synthesis, `main` fast-forward/tagging, and deploy monitoring while **Hydrogen (`Medium`)** handles doc edits, link-check scripts, and build/test sweeps cleanly.
