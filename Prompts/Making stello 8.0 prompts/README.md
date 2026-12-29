# Making Stello 8.0 — Agent Prompts & Runbook

This folder contains the phase execution prompts and operating rules for implementing **Stello 8.0** from [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md) (`feature/stello-8.0` → `main`, tagged `v8.0`).

**Stello 8.0 is a pure evaluation milestone.** It branches from `main` after Stello 7.0 (`v7.0`, `70000`) ships. Freeze search, threads, solver and clocks. Generate both full campaigns upfront (`~120–190M` gross deep records including SP05); verify actual training coverage before testing the three architectures. Keep the `10,010` book positions and refresh them only if the desktop/GGS evaluator changes.
1. **Phase 2 (Track 1):** Super-minimaxing of the linear pattern evaluator (`stello16 + Format v4 2D mobility`, continuing `SP05`).
2. **Phase 3 (Track 2):** Factorization Machine (FM) pattern-interaction evaluation (moved from `SP06` / [Stello 7 Edax FM Evaluation.md](../../Plans/Stello%207%20Edax%20FM%20Evaluation.md)).
3. **Phase 4 (Track 3):** NNUE / neural evaluation experiment on the RTX 4080 with zero-dependency C++20 SIMD / WebAssembly inference (moved from Stello 7.0 `05b`), split into `04a` (offline training and selection) and `04b` (engine integration and gate).

---

## 1. Execution Sequence, Agent Selection & Effort Table

Start a **fresh conversation (fresh agent)** for every prompt below so each phase begins with a clean context window and relies on versioned state documents rather than stale chat history. See also [Stello 8 prompts agents configuration.md](Stello%208%20prompts%20agents%20configuration.md) for the standalone configuration table and rationale.

| # | Prompt File | Phase Scope | Mode · Agent & Effort | Prerequisite | Gate & Reserve Panel |
|---:|---|---|---|---|---|
| 0a | [00a - Phase 0a Setup and v7.0 Baselines.md](00a%20-%20Phase%200a%20Setup%20and%20v7.0%20Baselines.md) | Create `feature/stello-8.0` from `v7.0`, measure the share of exact solving in Phase 1 (ask the owner about a solver phase if it could save `~20 %`), freeze `stello_engine_v7.dll`, wire `engine=stello-v7`, create `making-stello-8-0-findings.md`, record `v7.0-ref/` baselines, verify manifests & RTX 4080, confirm the external engines from 7.0 Phase 7, measure the exposure table and time-odds curve, copy the external baseline | **Single:** **Neon** · `Medium` | `v7.0` on `main`, with 7.0 Phase 6b (Gate LP7) closed | **Gate P8**, first half + snapshot update |
| 0b | [00b - Phase 0b Measurement Tools and Decision Sheet.md](00b%20-%20Phase%200b%20Measurement%20Tools%20and%20Decision%20Sheet.md) | Reserve inventory, MPC row alignment fix, sealed-label recipe, corpus and family-analysis dry runs with negative tests, decision sheet agreed with the owner | **Single:** **Neon** · `High` | Prompt `00a` | **Gate P8** + snapshot update |
| 1a | [01a - Phase 1a High-Volume Clean Midgame Corpus.md](01a%20-%20Phase%201a%20High-Volume%20Clean%20Midgame%20Corpus.md) | Generate Dataset 1 (`~100–180 h`, `~6–11 GB` disk, `~70–130M` `d14/d16` clean midgame rows in resumable `~12–18 h` shards `s01..s10`), `0/0/0` leaks & teacher cross-checks | **Orchestrator:** **Neon** (`High`) + **Neon** (`High`) | Prompt `00b` (`Gate P8`) + explicit `> 24 h` owner approval | **Gate D8a** + snapshot update |
| 1b | [01b - Phase 1b Deeper d18-22e-pd10 Clean Corpus.md](01b%20-%20Phase%201b%20Deeper%20d18-22e-pd10%20Clean%20Corpus.md) | Generate Dataset 2 (`~140 h`, `~2.5–3.5 GB` disk, `~30–40M` `d18/22e/pd10` deeper clean rows in resumable `~14–18 h` shards `d01..d09`), lock full `~120–190M` corpus manifest | **Orchestrator:** **Neon** (`High`) + **Neon** (`High`) | Prompt `01a` + explicit `> 24 h` owner approval | **Gate D8b / D8** + snapshot update |
| 2 | [02 - Phase 2 Linear Evaluation Super-Minimaxing.md](02%20-%20Phase%202%20Linear%20Evaluation%20Super-Minimaxing.md) | Track 1 Linear Super-Minimaxing on full `~120–190M` clean corpus, `Split.Mpc` refit & live directional cut audit, untouched primary/check/sealed & paired Edax AVX checks | **Orchestrator:** **Neon** (`Extra High`) + **Neon** (`High`) | Prompt `01b` (`Gate D8`) | **Gate E8-Linear** (`sp05_*` + `MPC_SP05_CONFIRM`) + snapshot |
| 3 | [03 - Phase 3 Factorization Machine Evaluation.md](03%20-%20Phase%203%20Factorization%20Machine%20Evaluation.md) | Track 2 D4-tied multiset FM (`K=0`/`K=8` pilot → coverage/refinement), `int8`/`int64` `STELLOEV` v5, Portable/V3/V4 (`zmm=0`)/WASM SIMD128, `engine=edax-fm` as an extra reference | **Orchestrator:** **Neon** (`Extra High`) + **Neon** (`High`) | Prompt `02` (`A_lin`) | **Gate E8-FM** (`sp06_reserve_*` + `MPC_SP06_CONFIRM`) + snapshot |
| 4a | [04a - Phase 4a NNUE Offline Training and Selection.md](04a%20-%20Phase%204a%20NNUE%20Offline%20Training%20and%20Selection.md) | Track 3 offline on the RTX 4080: managed `STELLONN` reference, corpus export, `4A` enumerated tables → `4B` NNUE size ladder → `4C` web candidates (up to `~35 MB`) → go/no-go | **Single:** **Carbon** · `High` | Prompt `03` (best incumbent + preserved `A_lin`) | **`04a` go/no-go** (`VAL_DEV` only) + snapshot |
| 4b | [04b - Phase 4b NNUE Engine Integration and Gate.md](04b%20-%20Phase%204b%20NNUE%20Engine%20Integration%20and%20Gate.md) | Native integration (Portable/V3/V4 `zmm=0`/WASM SIMD128), `4D` evaluator roles, `4E` desktop/web packaging decision, final cross-track table | **Single:** **Carbon** · `High` | Prompt `04a` | **Gate E8-NNUE** (`05b_reserve_*` + `MPC_05B_CONFIRM` + `TEST_SEALED`) + snapshot |
| 5 | [05 - Phase 5 Final Matches, Docs and v8.0 Release.md](05%20-%20Phase%205%20Final%20Matches%2C%20Docs%20and%20v8.0%20Release.md) | One approved release campaign: freeze `8.0.0`, conditional `v8` book refresh (web-only keeps `v7`), native matrix, FFO `#40–59`, L1/L5/L10, Chapter `32`, `main` ff + `v8.0` tag, Azure SWA deploy & live check | **Orchestrator:** **Neon** (`High`) + **Hydrogen** (`Medium`) | Prompt `04b` (at least one adopted change) | **Gate R8 (`v8.0`)** + final live check & snapshot |

---

## 2. Untouched Family-Disjoint Reserve Ledger (`Training data/sp05-manifests/`)

All three evaluation tracks consume **strictly disjoint, 100 % unexposed** ply-8 D4 opening-family panels locked in `Training data/sp05-manifests/manifests_sha256.txt` (`ply8_family_partition.tsv` `67,245` families `0D985289...`, `panels_manifest.json` `8933470E...`):

- **Shared Development Only (exposed in `SP05`):** `val_dev_exact_1000.sib` (`1CA86F54...`), `val_dev_mid_600.sib` (`C050C19C...`), `val_dev_play_200.txt` (`10A0B620...`), `val_dev_exact_200.txt` (`A5F27A62...`), `sp05_pilot_500.txt` (`FED887E7...`).
- **Phase 2 (Linear):** `sp05_primary_5500.txt` (`E980E3A4...`), `sp05_check_587.txt` (`11F658F6...`), `sp05_sealed_quality_663.txt` (`9FCCB365...`), `MPC_SP05_CONFIRM` (`28` families).
- **Phase 3 (FM):** `sp06_reserve_pilot_500.txt` (`A7A1656B...`), `sp06_reserve_primary_5500.txt` (`6BF90A9D...`), `sp06_reserve_check_587.txt` (`157AAFDF...`), `sp06_reserve_sealed_quality_663.txt` (`2AA1AA8F...`), `MPC_SP06_CONFIRM` (`29` families).
- **Phase 4b (NNUE; `04a` touches none of these):** `05b_reserve_pilot_500.txt` (`7821B1C1...`), `05b_reserve_primary_5500.txt` (`C685A563...`), `05b_reserve_check_587.txt` (`53315886...`), `05b_reserve_sealed_quality_663.txt` (`FA8CDA60...`), `MPC_05B_CONFIRM` (`29` families), plus final `TEST_SEALED`.

Recheck the SP05 exposure ledger at P8. Never borrow another track's reserve or tune on confirmation, `Split.Test` or `starts-v6.txt`. The clean Test stream **is** `TEST_SEALED`; `Split.Mpc` includes all three confirmation roles. Fit on `MPC_EXPOSED` only. Do not pool clocks, levels, game score or pair-disc score.

---

## 3. Shared Policies Enforced by Every Prompt

Use the plan's [corpus contract](../../Plans/making-stello-8-0-plan.md#corpus-contract-for-both-campaigns) and [common promotion protocol](../../Plans/making-stello-8-0-plan.md#common-promotion-protocol). The `5,500` primary pairs are fixed; pilots check precision only. **The primary proves strength; every other check is a guardrail** that rejects only a clear regression (protocol item 6). Lock models, roles, tables and numerical limits before confirmation. Use `H_play` from LP7/Phase 7, not an assumed hash default. Only a separate `04b` web candidate plays the full browser primary; shared models require a native primary and a real-browser regression check. Report adjusted intervals separately.

### A. Fresh Agent & Dated Project Snapshot Chain
- Every prompt starts by locating and reading the **newest** `Content and state of the Stello project as of YYYY.MM.DD.md` in the [repository root](../../), then `Plans/making-stello-8-0-findings.md` and [Plans/making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md).
- Every successful handoff requires:
  1. Removing temporary `SearchOptions` switches and unchosen prototypes after preserving locked offline scorers for the final table. Update affected embedded fixtures only after adoption, with a dated signature header note. Keep separate goldens for external models.
  2. Passing the cross-platform gate (`0` warnings, all `5` C++ presets including ISA checker and containment, `windows-ffi` map audit, `zmm = 0`, `.NET -c Release -warnaserror`, all `4` test projects, all WASM ST/MT tests and the plan's full `105`-ID, seven-field parity per applicable model/path). Node smoke tests and `--compare` alone are insufficient.
  3. Appending verified results to `Plans/making-stello-8-0-findings.md` using distinct `v8_p1_`, `v8_lin_`, `v8_fm_`, `v8_nnue_`, and `v8_rel_` report names in `Plans/benchmark-results/`.
  4. Updating the dated snapshot (`git mv` only if the calendar date changed).
  5. Committing cleanly on `feature/stello-8.0` (`cjp-dev <cjp230364@gmail.com>` + the running agent's own trailer — Google Antigravity: `Co-Authored-By: Antigravity <noreply@google.com>`; Claude: the running Claude model's own `Co-Authored-By: Claude <model> <noreply@anthropic.com>`), running `git fsck --no-dangling`, and asking the user before pushing.

### B. Working Rule #1 (Long Runs, `> 24 h` Approval, & Mandatory Visible Chat Reporting)
- Any single test, benchmark, training, or match run estimated **up to 24 hours** may start autonomously after checking CPU/GPU idle state.
- Any campaign or run estimated **> 24 hours** (specifically Phase 1a `~100–180 h`, Phase 1b `~140 h`, and any `5,500`-pair primary match exceeding `24 h`) requires presenting a numbered schedule with measured time/disk estimates and waiting for **explicit owner approval** before starting. **Never artificially split a `> 24 h` campaign to evade approval.** Once approved, execute in safe resumable `~12–20 h` checkpoints.
- **MANDATORY VISIBLE CHAT REPORTING (NEVER COLLAPSE OR SKIP):** Because mid-turn text alongside tool calls collapses in the UI (`Worked for Xs >`), the **final visible reply** of every turn where you pause to wait on a background job MUST include:
  - **If a previous job just completed in this turn:** `Finished: <name> (<actual duration>) — <headline metrics: score %, W/D/L, Elo (95% CI), LOS, discs/g, NPS | or rows/h, leaks, MAE/regret, nodes/time/delta>`
  - **Whenever launching a new background job:**
    - `Started: <name>`
    - `Purpose: <1-line reason / gate / shard>`
    - `Start time: <HH:MM> | Estimated duration: <~Xh Ym> | Estimated end: <HH:MM>`

---

## 4. Windows Environment & Benchmark Pitfalls Cheat-Sheet

1. **Shell is Windows PowerShell 5.1:** Never use `&&` or `||`; chain with `;` and check `if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }`.
2. **C++ Toolchain Activation (`vcvars64.bat` + LLVM + VS CMake/Ninja):** Native CMake presets require VS BuildTools `vcvars64.bat` plus `C:\Program Files\LLVM\bin`, VS CMake, and VS Ninja on `PATH`.
3. **CRITICAL — Equal-Compiler `Stello.Benchmark` & `Stello.Trainer` DLL Staging:** `dotnet build -c Release` writes `windows-ffi/stello_engine.dll`; always copy `Stello.Cpp/build/clang-release/stello_engine.dll` into `Stello.Benchmark` and `Stello.Trainer` `bin/Release/net10.0/` and verify SHA-256 hashes before running data generation, benchmarks, or matches.
4. **ISA audit:** zero `zmm` is necessary but not sufficient. Run the [map-based checker](../../Stello.Cpp/cmake/check_isa_containment.py) on the actual artifacts. Neither V3 nor V4 alone implies VNNI.
5. **Verified External Engine Identities:**
   - `engine=edax`: **Edax `4.7`** (`edax-reversi-master/bin/wEdax-native.exe`, `-hash-bits 21`)
   - `engine=edax-avx`: **Edax AVX `4.5.7`** (`edax-reversi-AVX-master/bin/wEdax-avx-native.exe`, `-hash-bits 21`)
   - `engine=edax-fm` *(built in 7.0 Phase 7)*: **Edax FM `4.6`** (distinct adapter + verified `42,500,724`-B FM weights `f81461e0...`; never alias `edax` or `edax-avx`)
   - `engine=egaroucid8-cpp`: **Egaroucid `8.0.0`** (`Egaroucid-main` via `Egaroucid.Runner`, `-hash-bits 20` = `32 MiB`)
   - `engine=kuroobi` *(built in 7.0 Phase 7)*: **Kuroobi** (`kuroobi-main`, MIT, `kuroobi-gtp` + `htz/kuroobi-weights`). Always pass `--solve-empties`; it defaults to the depth.
   - `engine=neural-reversi` *(built in 7.0 Phase 7)*: **neural-reversi** (`neural-reversi-main`, GPL-3.0, its CLI's GTP mode). `game-s`, or `time-ms` in whole seconds only (`time_settings 0 <s> 0`).
   - Both load their own weights **per process** (Kuroobi about `1.5 GB`; measure neural-reversi): check RAM and measure speed before choosing `--workers`. Their weights are for matches only, never for training.
6. **Git Never-Commit Exclusions:** Never stage or commit `Training data/`, GPU `.pt`/`.onnx`/`.ckpt` files, `Egaroucid-main/`, `edax-reversi-*/`, `edax-fm-reversi-master/`, `kuroobi-main/`, `neural-reversi-main/`, external engines' weights, model files over `100 MB`, `Stello.Cpp/ref/`, `Stello.Cpp/build/`, `wwwroot/engine*/`, `.vscode/`, `scratch/`, `*.profraw`, `*.profdata`, or `Plans/benchmark-results/*.games.jsonl`.
