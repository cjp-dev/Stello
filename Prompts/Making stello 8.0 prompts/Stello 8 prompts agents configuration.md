# Stello 8.0 — Prompts Agents Configuration

Use a **fresh conversation (new agent)** for every prompt in sequence so each phase starts cleanly from the latest `Content and state of the Stello project as of YYYY.MM.DD.md` snapshot and `Plans/making-stello-8-0-findings.md`.

Run **Stello 8.0** ([making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md)) in strict order after **Stello 7.0 (`v7.0`)** ships on `main`:
**`00a` → `00b` → `01a` → `01b` → `02` → `03` → `04a` → `04b` → `05`**.

For Orchestrator prompts (`01a`, `01b`, `02`, `03`, `05`), use [Orchestrator](https://antigravity.google/docs/models/#orchestrator) so the planner designs gates/checks and reviews evidence while the executor runs builds, shards, and matches serially.

*(Effort note: **Carbon** supports `Low` / `Medium` / `High` [max `High`]; **Neon** and **Hydrogen** support `Low` / `Medium` / `High` / `Extra High`.)*

## Prompt Sequence, Agents, Effort & Gates

| # | Prompt | Mode | Primary / Planner | Executor or Subagent | Focus & Gate |
|---:|---|---|---|---|---|
| 0a | [00a - Phase 0a Setup and v7.0 Baselines.md](00a%20-%20Phase%200a%20Setup%20and%20v7.0%20Baselines.md) | Single Agent | **Neon** · `Medium` | — | Branch `feature/stello-8.0`, exact-solving share before the freeze, freeze `stello_engine_v7.dll`, wire `stello-v7`, `v7.0-ref/` + `microbench` + WASM + eval baselines, verify manifests & RTX 4080, external engines confirmed, exposure table & time-odds curve (**Gate P8**, first half) |
| 0b | [00b - Phase 0b Measurement Tools and Decision Sheet.md](00b%20-%20Phase%200b%20Measurement%20Tools%20and%20Decision%20Sheet.md) | Single Agent | **Neon** · `High` | — | Reserve inventory, MPC row alignment, sealed-label recipe, dry runs and negative tests, decision sheet with the owner (**Gate P8**) |
| 1a | [01a - Phase 1a High-Volume Clean Midgame Corpus.md](01a%20-%20Phase%201a%20High-Volume%20Clean%20Midgame%20Corpus.md) | **Orchestrator** | **Neon** · `High` | **Neon** · `High` | Dataset 1 (`~100–180 h`, `~70–130M` `d14/d16` clean midgame rows in resumable `~12–18 h` shards), `0/0/0` leaks & Edax/Egaroucid stored-label audit (**Gate D8a**) |
| 1b | [01b - Phase 1b Deeper d18-22e-pd10 Clean Corpus.md](01b%20-%20Phase%201b%20Deeper%20d18-22e-pd10%20Clean%20Corpus.md) | **Orchestrator** | **Neon** · `High` | **Neon** · `High` | Dataset 2 (`~140 h`, `~30–40M` `d18/22e/pd10` deeper clean rows in resumable `~14–18 h` shards), combined `~120–190M` manifest & `--dedup best` audit (**Gate D8b / D8**) |
| 2 | [02 - Phase 2 Linear Evaluation Super-Minimaxing.md](02%20-%20Phase%202%20Linear%20Evaluation%20Super-Minimaxing.md) | **Orchestrator** | **Neon** · `Extra High` | **Neon** · `High` | Track 1 Linear Super-Minimaxing on `~120–190M` clean corpus, `Split.Mpc` live audit, untouched `sp05_*` primary/check/sealed & paired Edax AVX (**Gate E8-Linear**) |
| 3 | [03 - Phase 3 Factorization Machine Evaluation.md](03%20-%20Phase%203%20Factorization%20Machine%20Evaluation.md) | **Orchestrator** | **Neon** · `Extra High` | **Neon** · `High` | Track 2 D4-tied FM correction, `int8`/`int64` `STELLOEV` v5, Portable/V3/V4 (`zmm=0`)/WASM SIMD128, `edax-fm` as an extra reference, untouched `sp06_reserve_*` (**Gate E8-FM**) |
| 4a | [04a - Phase 4a NNUE Offline Training and Selection.md](04a%20-%20Phase%204a%20NNUE%20Offline%20Training%20and%20Selection.md) | Single Agent | **Carbon** · `High` | — | Track 3 offline on the RTX 4080: managed `STELLONN` reference, corpus export, `4A` tables → `4B` size ladder → `4C` web candidates (**`04a` go/no-go**, no reserves) |
| 4b | [04b - Phase 4b NNUE Engine Integration and Gate.md](04b%20-%20Phase%204b%20NNUE%20Engine%20Integration%20and%20Gate.md) | Single Agent | **Carbon** · `High` | — | Native SIMD/WASM integration, `4D` evaluator roles, `4E` packaging decision, untouched `05b_reserve_*` & `TEST_SEALED` (**Gate E8-NNUE**) |
| 5 | [05 - Phase 5 Final Matches, Docs and v8.0 Release.md](05%20-%20Phase%205%20Final%20Matches%2C%20Docs%20and%20v8.0%20Release.md) | **Orchestrator** | **Neon** · `High` | **Hydrogen** · `Medium` | Only after adoption: one approved campaign, `8.0.0` candidate, `v8` book refresh only for a desktop/GGS change, final `starts-v6.txt` matches, FFO `#40–59`, Level `1/5/10`, 34-chapter docs, `main` ff + `v8.0` tag, Azure SWA deploy & live check (**Gate R8**) |

---

## Why These Agent Choices

- **Prompt `00a` (Setup & `v7.0` Baselines) — Neon (`Medium`):** Clean, deterministic setup, DLL freeze, `engine=stello-v7` wiring, manifest hashing, and baseline capture.
- **Prompt `00b` (Measurement Tools & Decision Sheet) — Neon (`High`):** New audit code, statistics and pass limits that all later gates depend on. A separate conversation keeps this work away from the long baseline runs.
- **Prompts `01a` & `01b` (Huge Clean Corpus Generation) — Neon (`High`) planner + Neon (`High`) executor:** Resumable multi-day data generation across about `10` (`01a`) and `9` (`01b`) shards requires strict shard accounting, leak/teacher verification after every batch, and disciplined `> 24 h` approval + visible chat reporting; splitting `01a` and `01b` into separate fresh conversations prevents context saturation.
- **Prompt `02` (Track 1: Linear Super-Minimaxing) — Neon (`Extra High`) planner + Neon (`High`) executor:** Planner enforces statistical discipline, single-factor ablations, OOF denoising validation, live `Split.Mpc` risk audits, and family-clustered bootstrap inference; executor runs training, audits, and matches serially.
- **Prompt `03` (Track 2: Factorization Machine) — Neon (`Extra High`) planner + Neon (`High`) executor:** Planner checks multiset interaction gradients, D4 tying, signed `int64` overflow proofs, `STELLOEV` v5 contracts, and independent gates; executor implements and benchmarks one arm at a time across native SIMD and WASM.
- **Prompts `04a` & `04b` (Track 3: NNUE / Neural Evaluation) — Carbon (`High`) alone, two fresh conversations:** `04a` is PyTorch training, quantization and selection; `04b` is C++20 `vpdpbusd`/`vpmaddubsw`/WASM SIMD128 integration, `zmm = 0`, evaluator roles, packaging and the gate. The managed reference and the findings carry everything `04b` needs, and the split keeps each context clean.
- **Prompt `05` (Final Matches, Docs & `v8.0` Release) — Neon (`High`) planner + Hydrogen (`Medium`) executor:** **Neon (`High`)** oversees release gating, Chapter `32` technical synthesis, `main` fast-forward/tagging, and deploy monitoring while **Hydrogen (`Medium`)** handles doc edits, link-check scripts, and build/test sweeps cleanly.
