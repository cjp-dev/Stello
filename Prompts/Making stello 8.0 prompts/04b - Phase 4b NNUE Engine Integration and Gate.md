# Stello 8.0 Prompt 04b — Phase 4b: Evaluation Track 3 (NNUE Engine Integration, Roles, Packaging & Gate)

- **Recommended Agent:** **Carbon** (`High` effort)
- **Session Mode:** **Fresh conversation** after Prompt `04a` on `feature/stello-8.0`.
- **Phase Gate:** **Gate E8-NNUE** (zero-dependency C++20 SIMD/WASM inference, `zmm = 0`, identical integers on all 5 paths, untouched `05b_reserve_*` + `MPC_05B_CONFIRM`, desktop/web packaging decision, and final cross-track `TEST_SEALED` table)

---

## Role & Mission

You are executing **Phase 4b** of [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md#phase-4-evaluation-track-3--nnue--neural-evaluation-experiment). Take the finalists from [04a](04a%20-%20Phase%204a%20NNUE%20Offline%20Training%20and%20Selection.md), integrate them into `Stello.Cpp` without external runtime libraries, find out whether they win at equal time, decide evaluator roles and packaging, and run Gate E8-NNUE against the best incumbent from Phases 2–3 (`B_fm` or `A_lin`; keep `A_lin` for attribution).

**If `04a` ended in a no-go, skip Sections 2–4 and do only the `TEST_SEALED` record (Section 5, item 5) and the closure (Section 6).** If a `4A` table is the only finalist, skip Section 2 as well: it runs on the existing format.

**Fixed:** pruning margins and formulas, depth limits, reductions, thread scheduling, solver proof rules, time controls and the opening book. **Allowed (owner decision 2026-12-22):** choosing *which evaluator* each call site uses, and caching evaluation values.

---

## 1. Mandatory Onboarding & Controls

1. Read the newest `Content and state of the Stello project as of YYYY.MM.DD.md`, [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md) (`## Decisions`, `## Phase 4`), `Plans/making-stello-8-0-findings.md` (`Phases 0–4a`), and [README.md](README.md).
2. Verify the frozen `stello_engine_v7.dll`, incumbent, `A_lin` and finalist hashes, and that these reserves are **100 % untouched**:
   - `05b_reserve_pilot_500.txt` (`7821B1C1...`), `05b_reserve_primary_5500.txt` (`C685A563...`), `05b_reserve_check_587.txt` (`53315886...`), `05b_reserve_sealed_quality_663.txt` (`FA8CDA60...`), `MPC_05B_CONFIRM` (`29` families), and `TEST_SEALED`.
3. Inspect `Stello.Cpp/src/eval/` (`weights.hpp`, `patterns.hpp`, `eval.hpp`), `Stello.Cpp/src/search/` (`kernel.hpp`, `engine_impl.hpp`, `eval_avx2_detail.hpp`), `Stello.Cpp/src/endgame/search_impl.hpp`, `Stello.Cpp/src/ffi/stello_ffi.cpp` and `Stello.Cpp/src/wasm/wasm_exports.cpp`.
4. For reference: `kuroobi-main/src/nnue/stack_q.rs` and `stack_q/x86.rs` (MIT), and `neural-reversi-main/crates/reversi-core/src/eval/` (GPL-3.0). Adapted code needs a file header and a `THIRD-PARTY-NOTICES.md` entry.

---

## 2. Runtime Integration, in This Order

1. **Scalar path:** native `STELLONN` loader and scalar inference, accepted by `eval=`, **bit-exact** against `04a`'s managed reference. Extend `load_or_share_eval` so that a process holds one shared copy, and avoid a second full copy while decoding.
2. **Side-to-move indices:** `PatternState` holds one view chosen by disc parity; network rows need the side to move's view. Compare storing both views with deriving the second. With no network loaded, the linear path must keep its speed and its `105` signatures.
3. **Fixed-depth match before optimising:** on `val_dev_play_200.txt`, `selective=off`, vs the incumbent. **If the network does not win here, stop**; speed work cannot rescue it. A web model smaller than today's `~8.8 MiB` may continue without a win if it is no more than the agreed margin (Section 5) worse, or if its measured speed could make up the difference.
4. **Sum the rows at the leaf** by default. Test per-move accumulator updates only if profiling shows that row reads dominate, and only **inside `Search`/`Endgame`** with passes, side-to-move changes and `eval_and_sort`, never in an isolated microbenchmark.
5. **SIMD kernels**, each tested against the scalar oracle on random, extreme and real positions:
   - `V4`: 256-bit `vpdpbusd`, **strictly `zmm = 0`**.
   - `V3`: `vpmaddubsw`, or 256-bit AVX-VNNI where the CPU has it (the i7-12850HX laptop does). `vpmaddubsw` saturates where `vpdpbusd` does not: bound the weights and add back the exceptions exactly.
   - `Portable` and `WASM SIMD128`.
   - All five paths return **identical integers**. Prove that no `i32` sum can overflow.
6. **Prefetch and evaluation cache:** a small lockless cache keyed by board **and** model. Values and node counts must be identical with the cache on and off. Tune its size on both PCs.
7. **Price check:** measure the real speed ratio against the incumbent in midgame, `deep24` and FFO runs, on the 7800X3D (`1t`, `8t`, and `8` parallel workers sharing one model) and, for V3, on the laptop. Compare with the Phase 0 time-odds curve. If the fixed-depth gain is clearly smaller than the price, go back one rung or stop.

---

## 3. `4D` — Evaluator Roles, One Step at a Time

1. The network everywhere vs **the network at leaves and in ProbCut static values, with `A_lin` for move ordering and the endgame**. Stello's linear evaluation is very cheap, so the mixed version is a serious candidate.
2. Only if endgame ordering still limits the result: a small endgame network (Kuroobi and neural-reversi both use one from `30` empties down). It needs a short extra training run with `04a`'s tools.
3. Last and conditional: choosing the evaluator by search window, **only** if the larger network has meaningfully lower fixed-depth regret. Validate any lazy cutoff against wide-window references.

In every variant: scores from the two evaluators must not mix in one transposition table without a proof that this is safe, and heuristic bounds stay strictly out of `SEL_EXACT` solver entries. Compare variants on `val_dev_play_200.txt` at equal clock.

---

## 4. `4E` — Lock, `Split.Mpc` Refits & Packaging Decision

1. Lock one quantized challenger `B_nnue` **including its role assignment**, or a desktop/web pair if both independently clear their budgets.
2. Run `mpc` and `mpc-end` (`--split mpc`, explicit model hash) for exactly that combination. These tools read depth-0 values through the managed evaluator, so check that they use the network. Isolate the refit from the weights in a crossed weights × tables comparison.
3. **Web rule:** up to `~35 MB` brotli. A model larger than today's `~8.8 MiB` must be stronger in the browser at equal time; a smaller one must be at least equal. Measure with `engine.test.mjs` / `engine-mt.test.mjs` and in a real browser, including one phone.
4. **Packaging decision:** *(a)* one unified evaluator, or *(b)* separate desktop and web models with independent `ProbCutErrors` / `EndProbCutErrors` fits.
   - `embed_eval.cmake` writes C++ hex text and does not scale to these sizes. The linear `stello-eval.bin` stays embedded as the **fallback**; a network is a separate, SHA-256-checked file.
   - Desktop files over `100 MB` cannot be committed to GitHub: plan a release asset plus manifest. A missing, damaged or incompatible file must fall back with a clear message in Stello and StelloGGS.
   - Web: static file with its hash in the name, compressed before upload, cached, with load progress and the linear fallback. Check the Azure Static Web Apps storage limit.
   - Phase 5 publishes the files; build and test the loading here.

---

## 5. Gate E8-NNUE & Final Cross-Architecture `TEST_SEALED` Table

The reserves open **once**. With a desktop/web pair, lock both models first, run both in the same pass (the web model loaded natively, plus browser move times), and require a 97.5 % bound from each instead of 95 %.

**Smaller web model (owner decision 2026-12-22):** a separate web model whose brotli size is below today's `~8.8 MiB` passes by being **not worse** than the incumbent. This changes only these points for that model:
- **Margin:** before any `05b` reserve is opened, agree the margin with the owner and record it in the findings with the model hash. Starting proposal: `1` percentage point of game score (about `7` Elo). Never change it afterwards.
- **Item 1:** no material `d=3`, `d=5`, severe-loss or static MAE/RMSE regression, instead of lower values. Fix what counts as material together with the margin.
- **Item 3:** the lower bound (97.5 % in a pair, 95 % alone) must lie above `50 %` minus the margin. Include this in the sizing from the pilot; if the match cannot settle it with the available starts, tell the owner before opening the primary panel.
- **Item 4:** no material `2 s 1t` regression, instead of a positive confirmation.

Desktop models, unified models and larger web models must still be stronger on every point below.

1. **Sealed quality & `MPC_05B_CONFIRM`:** On untouched **`05b_reserve_sealed_quality_663.txt`**, require lower tie-neutral `d=3` exact regret vs incumbent, no material `d=5` or severe-loss regression, and lower static MAE/RMSE. Run the live directional cut audit on untouched **`MPC_05B_CONFIRM`** (`29` families) before timed play.
2. **Speed, parity & budgets:** Verify `8`-worker nulls, interleaved whole passes (midgame/`deep24`/handover/FFO/random/pass), `5/5`-path `105`-signature within-model parity, exact solves, desktop binary and model size, and WASM ST/MT raw/gzip/brotli size, peak RAM, cold init, and warm move times.
3. **Primary match (ask owner first if `> 24 h`!):** Size primary from untouched **`05b_reserve_pilot_500.txt`**, then run **`05b_reserve_primary_5500.txt`** (`500 ms 1t`, `--workers 8`, `hash-bits=19`, `book=off`, explicit `eval=` files) requiring lower two-sided 95 % family-clustered **game-score** bound **`> 50 %`** vs Phase 2–3 incumbent.
4. **Prearranged check & Edax AVX comparison:** On untouched **`05b_reserve_check_587.txt`**, run `500 ms 8t` (`--workers 1`), `2,000 ms 1t/8t` (`300`-pair subset), and interleaved incumbent & `B_nnue` vs `Edax AVX 4.5.7` (`hash-bits=21`) at `500 ms 1t/8t` and `2,000 ms 1t`. Require positive `2 s 1t` confirmation and no material `8t` or external regression.
5. **Final Unblinded `TEST_SEALED` Cross-Architecture Record:** Once all three tracks (`Phase 2`, `Phase 3`, `Phase 4`) are locked, run ONE final static + exact-regret evaluation pass on untouched **`TEST_SEALED`** comparing `v7.0` `A_P51`, Phase 2 `A_lin`, Phase 3 best FM finalist, and Phase 4 best NNUE finalist.

---

## 6. Cleanup, Verification & Handoff to Phase 5

- **Zero external C++ runtime dependencies (`ONNX`/`libtorch` strictly forbidden in `Stello.Cpp`); never commit GPU `.pt`/`.ckpt` weights, model files over `100 MB`, or `Training data/`.** Follow Working Rule #1 for all runs.
- Remove all unchosen prototypes and temporary `SearchOptions` switches. Only if `B_nnue` passes Gate E8-NNUE, update tracked eval weights/packaging and regenerate `positions.txt`/`patterns.txt`/`perft.txt`/`stello-v3-signatures.txt` with a dated header note.
- Verify all `5` C++ presets (`5/5` CTest, `0` warnings, `0` ASan/UBSan), **`zmm = 0`** across all native binaries, `.NET -c Release -warnaserror` (all `4` test projects), WASM ST/MT `20/20`, `5/5`-path `105/105` exact parity, and that the engine starts and plays on the laptop (no AVX-512).
- Append `## Phase 4b: Track 3 — NNUE Engine Integration (Gate E8-NNUE)` + the final `TEST_SEALED` cross-architecture summary table to `Plans/making-stello-8-0-findings.md` with curated `v8_nnue_*` reports. Update the dated snapshot pointing to [05 - Phase 5 Final Matches, Docs and v8.0 Release.md](05%20-%20Phase%205%20Final%20Matches%2C%20Docs%20and%20v8.0%20Release.md) (or closing cleanly if no track beat `v7.0`), commit on `feature/stello-8.0`, run `git fsck --no-dangling`, and ask before pushing.
