# Stello 7.0 Prompt 05b — Phase 5.2: NNUE / Neural Evaluation & `Edax AVX` Checkpoint #3

- **Recommended Agent:** **Carbon** (`High` effort)
- **Session Mode:** **Fresh conversation (start a new agent)**
- **Branch:** `feature/stello-7.0`
- **Phase Gate:** **Gate E7 (Final Evaluation)** + **Edax AVX Progress Checkpoint #3** (`500 ms 8t` & `1t`)

---

## Role & Mission

You are executing **Phase 5 Item 2 (`5.2`: NNUE / Neural Evaluation Experiment)** of `Plans/making-stello-7-0-plan.md` using the workstation's **NVIDIA GeForce RTX 4080** for offline GPU training and **zero-dependency C++20 SIMD / WebAssembly** for runtime inference. The incumbent is the `SP06` FM model only if it passed the full gate; otherwise it is the `SP05` linear incumbent (`05a` if unchanged). Preserve the linear control in either case. Compare architectures on **identical boards and labels**; keep Tier 2 and `05a` as historical controls. You must test in-order **`2A` (zero leaf matmul enumerated tables) → `2B` (pattern-embedding NNUE desktop candidate) → `2C` (compact square-input WASM NNUE) → `2D` (conditional dual evaluator)** under honest equal-clock matches, and settle whether Stello 7.0 ships a single unified evaluator or separate desktop/web models before Phase 6 rebuilds the `10k` opening book.

---

## 1. Mandatory Onboarding Reads (Read First)

1. Read the **latest** `"Content and state of the Stello project as of *.md"` in the repository root.
2. Read `Plans/making-stello-7-0-findings.md` (Phase 0–4 engine, `05a` corpus and linear controls, then `SP01`–`SP06`). Require the [SP06 handoff](SP06%20-%20Second%20Pass%20Factorization%20Machine%20Evaluation.md) and verify the accepted engine, linear and any promoted FM model hashes, calibration and data manifest. Use the **same accepted second-pass search** for every model and the unused `05b` families for independent confirmation. If training data differ, fit a matched linear control in addition to the incumbent; do not attribute data or search changes to NNUE.
3. Read `Plans/making-stello-7-0-plan.md` **`## Decisions`** (Zero-dependency runtime, Desktop/Web split policy), **`## Phase 5: evaluation` Item 2 (`2A`–`2E`)**, and **`Gate E7`**.
4. Check available Python/CUDA/PyTorch environment on Windows + RTX 4080 VRAM/idle status via quick read-only probe, and review `Stello.Cpp/src/eval/` (`weights.hpp`, `patterns.hpp`, `eval.hpp`) + `Stello.Cpp/src/search/kernel.hpp`.

---

## 2. Phase 5.2 Escalation Order (`2A → 2E`) & Hardware Discipline

Follow this exact progression — **do not skip straight to big dense networks without establishing `2A` and incremental accumulator costs**:

1. **2A — Offline per-pattern small-network training → enumerated `STELLOEV` lookup tables (`0 %` leaf matmul):**
   - Following Takuto Yamana's IEEE ToG paper (*"Compressing the Evaluation Function With Small-Scale Deep Learning on Othello"*, `10.1109/TG.2025.3624825`), train small shared D4/shape-symmetric MLPs on RTX 4080 mapping ternary configuration + stage + symmetry-invariant context to pattern weights, enumerate every finite entry offline, and export to `Stello`'s existing `STELLOEV` v4 table format.
   - Compare directly on **identical data** against the matched linear table and, if promoted, the FM incumbent (`Split.Test` MAE, rare `< 10` / medium `10..49` generalization, exact regret `selective=off`, WASM init latency/RAM if generated at startup).
2. **2B — Pattern-Embedding NNUE (Desktop strength candidate):**
   - Avoid `60` separate `320k`-entry sparse embedding tables; start with a compact phase-shared / phase-bucketed trunk (`SCReLU` / `CReLU`, `int8`/`int16` quantization using AVX-512VL/VNNI `vpdpbusd` on `V4` — strictly **`zmm = 0`!** — and AVX2 `vpmaddubsw` on `V3` + `Portable`/WASM fallbacks) → small hidden `L2[16–32]` → phase-bucketed output.
   - Measure **real in-search incremental accumulator updates** across disc flips (`advance`), side-to-move changes, passes, and sibling `eval_and_sort` inside `Search`/`Endgame` (NEVER trust isolated dense-layer microbenchmarks alone!). Compare fixed-depth `selective=off` regret + equal-clock `starts-v6.txt` play against the incumbent from `SP06`; report the `SP05` linear comparison separately if different.
3. **2C — Compact Square-Input NNUE (WebAssembly packaging candidate):**
   - Test a square-input incremental accumulator (`Othello-Zero` / `neural-reversi` style) targeting **`1–3 MB` brotli WASM download** (vs `8.58 MiB` brotli linear `v6.0`). Judge strictly on **BOTH smaller transfer size AND equal/stronger browser move speed & playing strength** (`engine.test.mjs` / `engine-mt.test.mjs` Node benchmarks).
4. **2D — Small/Big Dual Evaluator (conditional, last only):**
   - Pursue **ONLY** if a larger NNUE first proves meaningfully lower fixed-depth exact move regret than the fast evaluator. Measure phase/window disagreement, test cheap-model ordering first, keep heuristic bounds strictly out of `SEL_EXACT` solver entries, and maintain unified TT score compatibility.
5. **2E — Mandatory controls, `Split.Mpc` refits, & Packaging Decision:**
   - For every promising candidate: *(i)* measure fixed-depth `selective=off` exact regret (`midgame-exact.txt` + `Split.Test`); *(ii)* refit dedicated `Split.Mpc` & `mpc-end` error models + verify tail exceedances; *(iii)* state purpose, estimated duration, and estimated end time in chat and run `starts-v6.txt` matches (`500 ms` `1,174` g CI > `50 %`, `2,000 ms` `600` g, `8t`; autonomous up to `24 h`, ask user first only if `> 24 h`).
   - Decide explicitly using measurements whether Stello 7.0 ships: *(a)* a single unified evaluator (`stello-eval.bin`), OR *(b)* separate desktop (`stello-eval-desktop.bin`) + web (`stello-eval-web.bin`) models with independent `ProbCutErrors` / `EndProbCutErrors` fits (update `embed_eval.cmake` / C# reader / tests cleanly if split).

---

## 3. Bounded Discovery, Guardrails & Checkpoint #3

- **Bounded evidence-gated discovery:** Use Validation regret and in-search cycle telemetry for discovery, never `Split.Test` or reserved confirmation families. Keep runtime `Stello.Cpp` **100 % free of external runtime libraries** (`ONNX`, `libtorch`, etc. are strictly forbidden in `Stello.Cpp`; GPU Python/PyTorch stays offline in git-ignored or clean training scripts). Never commit GPU `.pt`/`.ckpt` weights or `Training data/`.
- **Long runs & visible chat reporting (Working Rule #1):** You may autonomously start any test, match, RTX 4080 training sweep, or WASM benchmark estimated up to **24 hours** (ask the user first only if estimated `> 24 h`). Check RTX 4080 + CPU idle state before every run. In the **final visible chat message** of every waiting turn (never collapsed mid-turn text), always report **(a) the just-finished run's exact result & actual duration** whenever one completed, AND **(b) the newly started run's purpose, start time, estimated duration, and estimated end time**.

### Edax AVX Progress Checkpoint #3 (Final Post-Evaluation Strength Check)
With the chosen **Stello 7.0 final evaluation** (`SP05` linear, promoted `SP06` FM or `05b` neural model) integrated and `Split.Mpc` refitted, run (reporting finished results and next-run purpose / start / duration / ETA in each final visible waiting message):
1. `Stello 7.0 Phase 5` vs `edax-avx` (`Edax AVX 4.5.7`) at **`500 ms 8t`** (`1,174` g, `--workers 1`, `~3h 20m`).
2. `Stello 7.0 Phase 5` vs `edax-avx` at **`500 ms 1t`** (`1,174` g, `--workers 8`, `~28m`), plus `stello-v6` (`500 ms 8t` & `1t`) and `std-level` L1/L5/L10 non-selective eval matches (`stello-v7` candidate vs `stello-v6`, `edax-avx`, `egaroucid-cpp`).

---

## 4. End-of-Phase Handoff

1. Cleanly remove all unchosen neural/A/B prototypes and temporary `SearchOptions` switches.
2. Regenerate parity fixtures (`positions.txt`, `patterns.txt`, `perft.txt`, `stello-v3-signatures.txt`) ONLY for the final accepted Stello 7.0 evaluator; verify all `5` C++ presets (`3/3` CTest), **`zmm = 0`** across all native DLLs, `.NET -c Release -warnaserror`, all `3` `.NET` test projects, and WASM ST/MT `20/20` (recording exact desktop DLL + WASM ST/MT raw/gzip/brotli sizes and browser RAM/init latency).
3. Update `Plans/making-stello-7-0-findings.md` with `2A–2E` ablation tables, `Split.Test` / `mid-exact` regret, `Split.Mpc` refits, Checkpoint #3 vs `Edax AVX`, and final packaging decision.
4. Update and `git mv` the newest `"Content and state of the Stello project as of *.md"` to `"Content and state of the Stello project as of YYYY.MM.DD.md"`.
5. Commit tracked code/eval/plan files cleanly on `feature/stello-7.0` (`--author="cjp-dev <cjp230364@gmail.com>"` + `Co-Authored-By: Antigravity <noreply@google.com>`), run `git fsck --no-dangling`, and ask before pushing.
