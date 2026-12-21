# Stello 8.0 Prompt 04 — Phase 4: Evaluation Track 3 (NNUE / Neural Evaluation Experiment)

- **Recommended Agent:** **Carbon** (`High` effort)
- **Session Mode:** **Fresh conversation** after Prompt `03` on `feature/stello-8.0`.
- **Phase Gate:** **Gate E8-NNUE** (RTX 4080 offline GPU training, zero-dependency C++20 SIMD/WASM runtime inference, `zmm = 0`, untouched `05b_reserve_*` + `MPC_05B_CONFIRM`, desktop/web packaging decision, and final cross-track `TEST_SEALED` table)

---

## Role & Mission

You are executing **Phase 4 (Track 3: NNUE / Neural Evaluation Experiment)** of [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md#phase-4-evaluation-track-3--nnue--neural-evaluation-experiment) (migrated from Stello 7.0 `05b`), using the workstation's **NVIDIA GeForce RTX 4080** for offline GPU training on the exact same `~120–190M` 100 %-provenance clean corpus (`Training data/v8-corpus/v8_corpus_manifest.json`) and **100 % zero-dependency C++20 SIMD / WebAssembly** for runtime inference. Compete against the best surviving incumbent from Phases 2–3 (`A_fm` if Phase 3 promoted FM, else `A_lin`; always preserve `A_lin` alongside for attribution). Test strictly in escalation order **`4A → 4B → 4C → 4D → 4E`**, settle the desktop/web packaging decision, and run the final unblinded `TEST_SEALED` cross-architecture summary across all three tracks.

---

## 1. Mandatory Onboarding & Controls

1. Read the newest `Content and state of the Stello project as of YYYY.MM.DD.md`, [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md) (`## Decisions`, `## Phase 4`), `Plans/making-stello-8-0-findings.md` (`Phases 0–3`), and [README.md](README.md).
2. Verify frozen `v7.0` search DLL (`stello_engine_v7.dll`), current Phase 2–3 incumbent hash & preserved `A_lin` hash, `Training data/v8-corpus/v8_corpus_manifest.json`, RTX 4080 Python/PyTorch/CUDA status, and Phase 4's **100 % untouched** confirmation reserves:
   - `05b_reserve_pilot_500.txt` (`7821B1C1...`), `05b_reserve_primary_5500.txt` (`C685A563...`), `05b_reserve_check_587.txt` (`53315886...`), `05b_reserve_sealed_quality_663.txt` (`FA8CDA60...`), `MPC_05B_CONFIRM` (`29` families), and `TEST_SEALED`.
3. Inspect `Stello.Cpp/src/eval/` (`weights.hpp`, `patterns.hpp`, `eval.hpp`) and `Stello.Cpp/src/search/kernel.hpp` + `eval_avx2_detail.hpp`.

---

## 2. Strict Escalation Order (`4A → 4E`) & Zero-Dependency Runtime Discipline

**Do not skip straight to big dense networks before testing `4A` and measuring real in-search incremental accumulator costs:**

1. **`4A` — Offline Per-Pattern Small-Network Training → Enumerated `STELLOEV` Lookup Tables (`0 %` leaf matmul):**
   - Following Takuto Yamana's IEEE ToG paper (*"Compressing the Evaluation Function With Small-Scale Deep Learning on Othello"*, `10.1109/TG.2025.3624825`), train small shared D4/shape-symmetric MLPs on the RTX 4080 mapping ternary configuration + stage + symmetry-invariant context to pattern weights, enumerate every finite entry offline, and export directly into Stello's `STELLOEV` v4 table format.
   - Compare directly on **identical data** against `A_lin` (and promoted FM if applicable) on `VAL_DEV` rare `< 10` / medium `10..49` / common `50+` generalization and tie-neutral `selective=off` exact regret; measure WASM startup expansion latency and RAM if generated at load time.
2. **`4B` — Pattern-Embedding NNUE (Desktop Strength Candidate):**
   - Avoid `60` separate `320k`-entry sparse embedding tables; start with a compact phase-shared / phase-bucketed trunk (`SCReLU` / `CReLU`, `int8`/`int16` quantization using AVX-512VL/VNNI `vpdpbusd` on `V4` — **strictly `zmm = 0`!** — and AVX2 `vpmaddubsw` on `V3` + `Portable` / `WASM SIMD128` fallbacks) → small hidden `L2[16–32]` → phase-bucketed output.
   - Measure **real in-search incremental accumulator updates** across disc flips (`advance`), side-to-move changes, passes, and sibling ordering (`eval_and_sort`) inside `Search`/`Endgame` — NEVER judge from isolated dense-layer microbenchmarks! Compare `VAL_DEV` `selective=off` regret + `val_dev_play_200.txt` equal-clock play against the Phase 2–3 incumbent.
3. **`4C` — Compact Square-Input NNUE (WebAssembly Packaging Candidate):**
   - Test an incremental square-input accumulator (`Othello-Zero` / `neural-reversi` style) targeting **`1–3 MB` brotli WASM download** (vs `~8.8 MiB` brotli linear `v7.0`). Judge strictly on **BOTH smaller transfer size AND equal or stronger browser move speed & playing strength** (`engine.test.mjs` / `engine-mt.test.mjs` Node benchmarks).
4. **`4D` — Small/Big Dual Evaluator (Conditional, Last Only):**
   - Pursue **ONLY** if a larger NNUE first proves meaningfully lower fixed-depth `selective=off` exact move regret than the fast evaluator. Measure phase/window disagreement from both `alpha` and `beta`; test cheap-model move ordering first, keep heuristic bounds strictly out of `SEL_EXACT` solver entries, and preserve unified-TT score compatibility.
5. **`4E` — Mandatory Controls, `Split.Mpc` Refits & Desktop/Web Packaging Decision:**
   - Lock one quantized challenger `B_nnue` (or desktop/web pair if both independently clear their budgets) on `VAL_DEV`.
   - Decide explicitly from measurements whether Stello 8.0 ships: *(a)* a **single unified evaluator** (`stello-eval.bin`), OR *(b)* **separate desktop (`stello-eval-desktop.bin`) + web (`stello-eval-web.bin`) models** with independent `ProbCutErrors` / `EndProbCutErrors` fits (update `embed_eval.cmake`, C# reader, and tests cleanly only if justified).

---

## 3. Gate E8-NNUE & Final Cross-Architecture `TEST_SEALED` Table

1. **Sealed quality & `MPC_05B_CONFIRM`:** On untouched **`05b_reserve_sealed_quality_663.txt`**, require lower tie-neutral `d=3` exact regret vs incumbent, no material `d=5` or severe-loss regression, and lower static MAE/RMSE. Run model-specific `mpc` and `mpc-end` (`--split mpc`, explicit model hash) + live directional cut audit on untouched **`MPC_05B_CONFIRM`** (`29` families) before timed play.
2. **Speed, parity & budgets:** Verify `8`-worker nulls, interleaved whole passes (midgame/`deep24`/handover/FFO/random/pass), `5/5`-path `105`-signature within-model parity, exact solves, desktop binary size, and WASM ST/MT raw/gzip/brotli size, peak RAM, cold init, and warm move times.
3. **Primary match (ask owner first if `> 24 h`!):** Size primary from untouched **`05b_reserve_pilot_500.txt`**, then run **`05b_reserve_primary_5500.txt`** (`500 ms 1t`, `--workers 8`, `hash-bits=19`, `book=off`, explicit `eval=` files) requiring lower two-sided 95 % family-clustered **game-score** bound **`> 50 %`** vs Phase 2–3 incumbent.
4. **Prearranged check & Edax AVX comparison:** On untouched **`05b_reserve_check_587.txt`**, run `500 ms 8t` (`--workers 1`), `2,000 ms 1t/8t` (`300`-pair subset), and interleaved incumbent & `B_nnue` vs `Edax AVX 4.5.7` (`hash-bits=21`) at `500 ms 1t/8t` and `2,000 ms 1t`. Require positive `2 s 1t` confirmation and no material `8t` or external regression.
5. **Final Unblinded `TEST_SEALED` Cross-Architecture Record:** Once all three tracks (`Phase 2`, `Phase 3`, `Phase 4`) are locked, run ONE final static + exact-regret evaluation pass on untouched **`TEST_SEALED`** comparing `v7.0` `A_P51`, Phase 2 `A_lin`, Phase 3 best FM finalist, and Phase 4 best NNUE finalist.

---

## 4. Cleanup, Verification & Handoff to Phase 5

- **Zero external C++ runtime dependencies (`ONNX`/`libtorch` strictly forbidden in `Stello.Cpp`); never commit GPU `.pt`/`.ckpt` weights or `Training data/`.** Follow Working Rule #1 for all runs.
- Remove all unchosen prototypes and temporary `SearchOptions` switches. Only if `B_nnue` passes Gate E8-NNUE, update tracked eval weights/packaging and regenerate `positions.txt`/`patterns.txt`/`perft.txt`/`stello-v3-signatures.txt` with a dated header note.
- Verify all `5` C++ presets (`3/3` CTest, `0` warnings, `0` ASan/UBSan), **`zmm = 0`** across all native binaries, `.NET -c Release -warnaserror` (all `4` test projects), WASM ST/MT `20/20`, and `5/5`-path `105/105` exact parity.
- Append `## Phase 4: Track 3 — NNUE / Neural Evaluation Experiment (Gate E8-NNUE)` + the final `TEST_SEALED` cross-architecture summary table to `Plans/making-stello-8-0-findings.md` with curated `v8_nnue_*` reports. Update the dated snapshot pointing to [05 - Phase 5 Final Matches, Docs and v8.0 Release.md](05%20-%20Phase%205%20Final%20Matches%2C%20Docs%20and%20v8.0%20Release.md) (or closing cleanly if no track beat `v7.0`), commit on `feature/stello-8.0`, run `git fsck --no-dangling`, and ask before pushing.
