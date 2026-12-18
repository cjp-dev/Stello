# Stello 7.0 Prompt 05a — Phase 5.1: Linear Evaluation Super-Minimaxing

- **Recommended Agent:** **Neon** (`Extra High` effort)
- **Session Mode:** **Fresh conversation (start a new agent)**
- **Branch:** `feature/stello-7.0`
- **Phase Gate:** **Gate E7 (Linear Eval)** (`0` split overlaps, improved `selective=off` regret & `Split.Test` MAE, `Split.Mpc` refit, `500 ms`/`2 s`/`8t` matches + optional `Edax AVX` check)

---

## Role & Mission

You are executing **Phase 5 Item 1 (`5.1`: Super-Minimaxing of the Current Linear Pattern Evaluation)** of `Plans/making-stello-7-0-plan.md` on the accepted Phase 4 engine. Stello 6.0 left `237.45M` clean Tier 2 samples in `Training data/stello-v6-flagship` and adopted `t2-a2-blended10m-k30.bin` (`stello16 + Format v4 2D mobility`, `3.5655` `Split.Test` MAE). Your mission is to test **linear ceiling push** — deeper `d16`/exact Tier 3+ corpus expansion, improved training objectives / blends / shrinkage / coordinate rounding, zero-cost pattern geometry improvements within `64` slots (`packed_vpaddw_safe()`), and fresh disjoint `Split.Mpc` calibration — producing the **strongest possible zero-matmul linear baseline** (both as a potential Stello 7.0 winner and as the exact equal-data/equal-search control for Prompt `05b`'s NNUE experiment).

---

## 1. Mandatory Onboarding Reads (Read First)

1. Read the **latest** `"Content and state of the Stello project as of *.md"` in the repository root.
2. Read `Plans/making-stello-7-0-findings.md` (Phase 0–4 control engine state + Checkpoint #2 vs `Edax AVX`).
3. Read `Plans/making-stello-7-0-plan.md` **`## Context`**, **`## Phase 5: evaluation` Item 1 (`1A`–`1D`)**, and **`Gate E7`**.
4. Review how Tier 1/Tier 2 & Track A2 were trained & audited in `Plans/making-stello-6-0-findings.md` (Phase 6 sections) and inspect `Stello.Net/tools/Stello.Trainer/` (`TrainerProgram.cs`, `TrainCommand.cs`, `GenerateA1Command.cs`, `CoordRoundOptimizer.cs`, `A2AuditCommand.cs`, `MpcCommand.cs`, `LabeledData.cs`).

---

## 2. Phase 5.1 Checklist (`making-stello-7-0-plan.md` Item 1A–1D)

Always stage `clang-release\stello_engine.dll` before data generation, MPC calibration, or match runs, and check CPU/GPU idle state first. You may autonomously start any test, match, training, or data-generation run estimated up to **24 hours** (ask the user first with a numbered menu + time/disk estimates only if estimated `> 24 h`). In the **final visible chat message** of every waiting turn (never collapsed mid-turn text), always report **(a) the just-finished run's exact result & actual duration** whenever one completed, AND **(b) the newly started run's purpose, start time, estimated duration, and estimated end time**!

1. **Audit existing data assets first:** Check `Training data/` disk usage, `stello-bin-v6`, `stello-v6-flagship` (`237.45M` Tier 2 shards), and what `d14`/`d16`/self-play bottlenecks exist before generating Tier 3 data.
2. **1A — Tier 3+ corpus expansion & deeper teacher generation:**
   - Generate deeper `d16` (and/or `<= 20e` exact) relabels & depth-6+ self-play powered by the stronger **Phase 4 Stello 7.0 engine** (`clang-release`), expanding toward Tier 3+ while running `Stello.Trainer verify-split-v6` to guarantee **`0` D4-canonical overlaps** against BOTH Stage 0 `Split.Test` AND `Split.Mpc`.
   - Spot-check label calibration on a stratified sample against `edax-avx` / `egaroucid-cpp`.
3. **1B — Training objective, blend, shrinkage & coordinate-rounding optimization:**
   - Experiment cleanly on `Train`/`Val` (never touching `Split.Test` during tuning!): background blend weights, sample/stage weighting, cosine/extended LR schedules, appearance-scaled optimizer controls, strengthened pairwise sibling-ranking loss (`--pair-weight`) without hurting centidisc calibration for ProbCut, per-shape / empirical-Bayes same-parity shrinkage vs `k=30`, residual prediction clipping (`[-64, +64]`), and refined coordinate-rounding hill-climb passes.
4. **1C — Zero-to-minimal-cost linear geometry / feature audit:**
   - Strictly inside `MAX_PATTERN_FEATURES = 64` (`4 × ymm`) and `packed_vpaddw_safe()`, audit remaining weak `stello16` pattern shapes (`audit-shapes`, `audit-shape-replacements`) on deeper data and test any zero/low-cost linear enhancement that preserves match NPS (`~47–55M` `1t`) and WASM footprint.
5. **1D — Mandatory fixed-depth regret, disjoint `Split.Mpc` refits, & equal-clock timed matches:**
   - Screen top linear candidate(s) vs Tier 2 `t2-a2-blended10m-k30.bin` at **fixed depth `selective=off`** (`midgame-exact.txt` + Stage 0 `Split.Test` exact move regret + `audit-2b` + legacy `1,040,276` diagnostic only).
   - Run **disjoint `Split.Mpc`** `mpc` and `mpc-end` fits + tail-exceedance validation (`> 1.65 / 1.96 / 2.33 / 2.58σ`) BEFORE timed play (keeping `engine.cpp` MPC tables cleanly behind `SearchOptions` until accepted).
   - State the purpose, estimated duration, and estimated end time in chat and run timed `starts-v6.txt` matches vs **Phase 4 Tier 2 control**: `500 ms 1t` (`1,174` g, CI > `50 %`), `2,000 ms 1t` (`600` g), and `500 ms 8t` (`600–1,174` g) — plus if adopted, a quick checkpoint vs `edax-avx` (`500 ms 8t` / `1t`) or `std-level` L1/L5/L10 diagnostic!

---

## 3. Bounded Discovery & Data Hygiene Guardrails

- **Bounded evidence-gated discovery:** New linear training objectives, sibling-weighting schedules, or 64-slot pattern geometry improvements discovered from `audit-2b`/`audit-shapes`/`eval-regret` telemetry are encouraged (tested offline on `Val` / `selective=off` before timed matches). **Do NOT start neural / GPU NNUE code here** — log NNUE ideas to `Deferred / Future Ideas` for Prompt `05b`.
- **Sacred Split Rule:** NEVER tune hyperparameters, select shapes, prune, or stop early on Stage 0 `Split.Test` or `Split.Mpc`. Always run `verify-split-v6` (`0` overlap) after generating new shards.
- **Keep BOTH controls cleanly available:** Even if Item 1 wins and updates `Stello.Net/Book/stello-eval.bin`, preserve/freeze the Phase 4 + Tier 2 model path or record exact `.bin` file in `Training data/` / findings so Prompt `05b` can run controlled apples-to-apples comparisons against both Tier 2 AND Phase 5.1! *(Only adopt into `stello-eval.bin` and regenerate C++/WASM signatures if `Gate E7` timed matches pass unambiguously.)*

---

## 4. End-of-Phase Handoff

1. Clean up temporary `SearchOptions` switches; update parity/signature fixtures (`stello-v3-signatures.txt`, C++, .NET, WASM) **only** if a new linear `stello-eval.bin` was adopted.
2. Verify all `5` C++ presets (`3/3` CTest), `zmm = 0`, `.NET -c Release -warnaserror`, all `3` `.NET` test projects, and WASM ST/MT `20/20`.
3. Update `Plans/making-stello-7-0-findings.md` with corpus generation stats, `verify-split-v6` confirmation, `Split.Test` MAE/RMSE & regret tables, `Split.Mpc` tail checks, timed matches, and exact adopted `.bin` path/size.
4. Record the frozen linear model and engine hashes in the latest dated snapshot; `git mv` it if the date changed. Hand off to [SP01 - Second Pass Speed.md](SP01%20-%20Second%20Pass%20Speed.md), not directly to `05b`.
5. Commit tracked source/plan/doc/adopted-model changes cleanly on `feature/stello-7.0` (NEVER commit `Training data/` or `Stello.Cpp/ref/`!), run `git fsck --no-dangling`, and ask before pushing.
