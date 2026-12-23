# Stello 8.0 Prompt 04b — Phase 4b: Evaluation Track 3 (NNUE Engine Integration, Roles, Packaging & Gate)

- **Recommended Agent:** **Carbon** (`High` effort)
- **Session Mode:** **Fresh conversation** after Prompt `04a` on `feature/stello-8.0`.
- **Phase Gate:** **Gate E8-NNUE** (zero-dependency C++20 SIMD/WASM inference, ISA containment, exact integers per supported path, untouched `05b_reserve_*` + `MPC_05B_CONFIRM`, independent platform decisions and final `TEST_SEALED` table)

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

1. **Scalar path:** native `STELLONN` loader and scalar inference, accepted by `eval=`, **bit-exact** against `04a`'s managed reference. Test simultaneous cold loads, including managed byte arrays and concurrent decodes outside the `load_or_share_eval` lock. Share immutable weights, not worker state.
2. **Side-to-move indices:** `PatternState` holds one view chosen by disc parity; network rows need the side to move's view. Compare storing both views with deriving the second. With no network loaded, the linear path must keep its speed and its `105` signatures.
3. **Fixed-depth screen:** use `val_dev_play_200.txt`, predeclared depths, `selective=off` and family intervals. Stop on clear inferiority without plausible speed compensation. For ambiguous estimates allow one pre-budgeted equal-clock development check, not a reserve.
4. **Sum the rows at the leaf** by default. Test per-move accumulator updates only if profiling shows that row reads dominate, and only **inside `Search`/`Endgame`** with passes, side-to-move changes and `eval_and_sort`, never in an isolated microbenchmark.
5. **SIMD kernels**, each tested against the scalar oracle on random, extreme and real positions:
   - Do not infer VNNI from V3/V4. Isolate and feature-guard 256-bit `vpdpbusd` for AVX-VNNI or AVX-512 VNNI+VL as applicable; require exact non-VNNI paths, feature-absence tests, ISA containment and **`zmm = 0`**.
   - For AVX2 `vpmaddubsw`, prove pair sums cannot saturate or widen/correct them exactly.
   - `Portable` and `WASM SIMD128`.
   - Test all five kernels with a common fixture. Require **identical integers** for each real model on its supported paths, including native and WASM for any web model. Prove that no `i32` sum can overflow.
6. **Optional cache:** use exact side-relative board, role and model identity. No D4 canonicalization for asymmetric networks. Test collision, resize and cache on/off parity at `1t` fixed depth, plus orientation spread in canonical book use.
7. **Cost:** measure complete searches on the 7800X3D (`1t`, `8t`, `8` workers sharing one model) and V3 laptop. Use the time-odds curve as context, not a substitute for equal-clock play.

---

## 3. `4D` — Evaluator Roles, One Step at a Time

1. The network everywhere vs **the network at leaves and in ProbCut static values, with `A_lin` for move ordering and the endgame**. Stello's linear evaluation is very cheap, so the mixed version is a serious candidate.
2. Only if endgame ordering still limits the result: a small endgame network (Kuroobi and neural-reversi both use one from `30` empties down). It needs a short extra training run with `04a`'s tools.
3. Never substitute a different leaf score based on the window. Only a proven equivalent bound may skip the locked computation.

Trace every route including raw skip, sibling ordering, mid/end MPC and whole-disc conversion against its assigned oracle. Segregate or clear TT, response and evaluation caches on configuration changes. No heuristic `SEL_EXACT` entries. Compare variants on `val_dev_play_200.txt` at equal clock.

---

## 4. `4E` — Lock, `Split.Mpc` Refits & Packaging Decision

1. Follow the [common promotion protocol](../../Plans/making-stello-8-0-plan.md#common-promotion-protocol). Choose unified, desktop only, web only or a pair on development data. Declare outcomes if just one platform passes.
2. Before lock, calibrate both `mpc` and `mpc-end` on exposed-only views (`--split mpc --family-manifest <partition> --allowed-roles MPC_EXPOSED --model <file>`). Verify managed depth zero and native search roles. Cross weights × tables independently per configuration.
3. Rehearse the actual production loading and a resumable, equal-clock browser driver on development inputs. Test ST/MT, first load, peak RAM on a phone, upgrade, cache, resize and fallback. Use P8's size definition and margin. Node timing alone cannot establish strength.
4. Pin each package's hashes, roles, tables and tested fallback. `stello-eval.bin` may now contain FM. Keep large networks separate; use release assets over `100 MB` and content-addressed web assets. Verify the app worker rather than just the WASM loader, and the desktop/GGS play, learning and BookTool paths. Alert on fallback in apps; prohibit silent substitution in trials or learning under the wrong identity. Check Azure storage.

---

## 5. Gate E8-NNUE & Final Cross-Architecture `TEST_SEALED` Table

Before **any** `05b` opening, finish technical checks, approve the connected campaign as required and lock the incumbent and challenger packages, builds, roles, tables and schedule. Open once. Use two-sided 95% family intervals for a single challenger and **97.5% each** for a desktop/web pair, even if one fails. Report the plan's adjusted intervals separately.

**Strictly smaller separate web model:** use the owner-agreed size definition and margin from **Phase 0**. Do not infer either from the `~8.8 MiB` WASM package or the proposed `1` percentage point. This changes only these points:
- **Item 1:** no material `d=3`, `d=5`, severe-loss or static MAE/RMSE regression, instead of lower values. Fix what counts as material together with the margin.
- **Item 3:** the lower bound (97.5% in a pair, 95% alone) must lie above `50%` minus the margin. If pilot variance makes the fixed `5,500` pairs inadequate, stop and tell the owner before opening the primary.
- **Item 4:** no material `2 s 1t` regression, instead of a positive confirmation.

All other challengers require superiority. No candidate may move to an untested platform.

1. **Sealed quality and risk:** generate complete exact truth from `05b_reserve_sealed_quality_663.txt` starts per P8. Require lower tie-neutral `d=3` exact regret, no material `d=5` or severe-loss regression and lower static MAE and RMSE. Audit live directional cut risk on `MPC_05B_CONFIRM` (`29` families); no fitting.
2. **Technical evidence (completed pre-lock):** nulls, interleaved whole passes, seven-field parity for each supported configuration, exact solves and budgets for sizes, RAM, cold init and warm moves.
3. **Primary:** check precision only on `05b_reserve_pilot_500.txt`. Run all `5,500` colour pairs on `05b_reserve_primary_5500.txt` at `500 ms 1t`, `book=off`, lower game-score bound above `50%` except as specified above. Desktop/unified: same native build, explicit `eval=`, `H_play`, `--workers 8`. **Separate web: actual incumbent and challenger WASM workers in a real browser**, pinned environment, clocks, models, warm-up and concurrency. Reject throttling, fallback and incomplete pairs. Native results cannot replace web games.
4. **Check:** `05b_reserve_check_587.txt`, `500 ms 8t`, `2 s 1t/8t` on the fixed `300`-pair subset. Run separate web direct checks in-browser; unified requires the P8 browser regression check. Interleave both native arms vs `Edax AVX 4.5.7` (`hash-bits=21`) at `500 ms 1t/8t` and `2 s 1t`. Require positive `2 s 1t` confirmation and no material `8t` or external regression, subject to the smaller-web rule.
5. **Final record, including no-go:** after all platform decisions are final, open `TEST_SEALED` once per the plan for static and exact-regret comparisons of `A`, `R_v8`, `A_lin` and archived locked finalists. Mark missing finalists `not run`. Report historical Test diagnostics separately, never revise selection from this table.

---

## 6. Cleanup, Verification & Handoff to Phase 5

- **Zero external C++ runtime dependencies (`ONNX`/`libtorch` strictly forbidden in `Stello.Cpp`); never commit GPU `.pt`/`.ckpt` weights, model files over `100 MB`, or `Training data/`.** Follow Working Rule #1 for all runs.
- Adopt only on passing platforms and preserve each other incumbent. Remove unchosen runtime prototypes and temporary switches. Only regenerate affected embedded fixtures on adoption, with a dated signature header. Record separate model-specific goldens.
- Verify all `5` C++ presets (`5/5` CTest, `0` warnings, `0` ASan/UBSan), **`zmm = 0`** across all native binaries, `.NET -c Release -warnaserror` (all `4` test projects), WASM ST/MT `20/20`, `5/5`-path `105/105` exact parity, and that the engine starts and plays on the laptop (no AVX-512).
- Record the gate, platform identities, final table and curated `v8_nnue_*` reports in the findings. Update the snapshot pointing to [05](05%20-%20Phase%205%20Final%20Matches%2C%20Docs%20and%20v8.0%20Release.md) for any adoption, including web-only (unchanged desktop/GGS keeps the v7 book); otherwise close without release. Commit on `feature/stello-8.0`, run `git fsck --no-dangling`, and ask before pushing.
