# Stello 8.0 Prompt 03 — Phase 3: Evaluation Track 2 (Factorization Machine Evaluation)

- **Recommended Agent:** Google Antigravity **Orchestrator**. Planner: **Neon** (`Extra High`); executor: **Neon** (`High`).
- **Session Mode:** **Fresh conversation** after Prompt `02` on `feature/stello-8.0`.
- **Phase Gate:** **Gate E8-FM** — measurable move-quality gains surviving quantization, native/WASM cost budgets, live `MPC_SP06_CONFIRM` risk audit, and fresh family-separated play on untouched `sp06_reserve_*`.

---

## Role & Mission

You are executing **Phase 3 (Track 2: Factorization Machine Evaluation)** of [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md#phase-3-evaluation-track-2--factorization-machine-evaluation) (migrated from second-pass `SP06`). Test whether a small, **D4-invariant** second-order pattern-interaction correction over Phase 2's accepted linear evaluator (`A_lin`) trained on Stello's `~120–190M` clean corpus reduces costly move errors enough to pay for extra leaf work. **Do not import Edax weights into Stello.** Keep search, threads, pruning, clocks, and the `v7` opening book fixed. **Retaining `A_lin` is a valid outcome.**

---

## 1. Mandatory Onboarding & Controls

1. Read the newest `Content and state of the Stello project as of YYYY.MM.DD.md`, [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md) (`## Phase 3`, including item **3.4 — Carried over from `SP06`**, which lists the stop rules, training hygiene, quantization proofs, file-format tests and adapter checks this prompt does not repeat), `Plans/making-stello-8-0-findings.md` (`Phases 0–2`), [Stello 7 Edax FM Evaluation.md](../../Plans/Stello%207%20Edax%20FM%20Evaluation.md), and [README.md](README.md).
2. Inspect `edax-fm-reversi-master/src/eval.c`, `eval_fm_avx2.c`, and `midgame.c` (if present locally) or the pinned upstream links in `Stello 7 Edax FM Evaluation.md`. Treat the IPSJ abstract strictly as motivation, never as a Stello Elo prediction.
3. Verify frozen `v7.0` search DLL (`stello_engine_v7.dll` == staged `clang-release`), **`A_lin`** (Phase 2's accepted linear evaluator; archive `A_lin` separately even if FM wins), `Training data/v8-corpus/v8_corpus_manifest.json`, and Phase 3's **100 % untouched** confirmation reserves:
   - `sp06_reserve_pilot_500.txt` (`A7A1656B...`), `sp06_reserve_primary_5500.txt` (`6BF90A9D...`), `sp06_reserve_check_587.txt` (`157AAFDF...`), `sp06_reserve_sealed_quality_663.txt` (`2AA1AA8F...`), `MPC_SP06_CONFIRM` (`29` families).
   - Never reuse `sp05_*` confirmation panels or spend `05b_reserve_*` / `TEST_SEALED`.

---

## 2. Baseline & Feasibility Deliverable

Before fitting a large model, replay an unbiased `VAL_DEV` sample of `A_lin` decisions to measure active folded feature IDs, duplicate multiplicities, joint residuals (e.g., edge pressure conditional on corner safety), and evaluation call rates across leaf, ordering, mid-MPC, end-MPC, and endgame ordering. Lock minimum useful regret gain, non-regression bands, native/WASM latency, RAM, init, and transfer budgets before looking at candidate outcomes. Use the Phase 0 time-odds curve to turn a measured slowdown into the Elo that FM must win back. If a stage-stratified training subset is used during piloting, fit a matched linear-only control `R_fm` on the **identical rows, weights, labels, splits, and budget** (compare FM vs `R_fm` for attribution and vs `A_lin` for promotion).

---

## 3. Experiments in Strict Order

### 1. Scalar Oracle & Offline D4-Tied Multiset Training
- Retain the full linear + 2D mobility score. For active occurrences `i`, compute `S = sum v_i` and `F = (dot(S, S) - sum dot(v_i, v_i)) / 2` in discs (`base_raw / u + F`). Decode folded pattern IDs **including shape base**; tie factors by shape and folded configuration over complete D4 orbits so exact D4 invariance holds by construction.
- Treat placements as a **multiset**: for a shared row `r` occurring `c` times, the derivative of `F` is **`c * (S - v_r)`** (never `c * (S - c * v_r)`). Initialize supported rows with small seeded zero-mean **nonzero** values (pin unseen rows to zero) and check against explicit unordered pairs + central finite differences (including duplicates, singletons, empty masks).
- Preserve `SP05`/Phase 2 scalar and sibling-difference objectives and uncertainty filters; train a single global phase-shared table across mixed stages with regularized mini-batch Adam (optional RTX 4080 PyTorch acceleration verified against the scalar oracle across two seeds):
  1. **`K = 0` & zero-factor control:** Verify exact `7`-field / `105`-signature parity with `A_lin` and harness overhead.
  2. **`K = 8`, four-shape pilot (`stello16`):** `corner9`, `edge+2x`, `hv2`, `center10` (`16` occurrences, `120` pairs, `72,819` folded rows, `582,552` B uncompressed vector payload). Freeze `A_lin` linear weights and fit only FM factors to residuals first.
  3. **Cost vs coverage check:** Test `K = 4` on those 4 shapes for speed, OR broaden to all `64` occurrences at `K = 8` (`319,950` rows, `2.56 MB` raw) ONLY if omitted shapes explain substantial residual errors. No automatic `K = 32` independent-placement Edax copy (`156.8 MB` expanded).
  4. **At most one evidence-backed refinement:** Only after a clear quantized `VAL_DEV` signal, try ONE of `K = 16`, two broad phases if residuals flip sign by phase, a small joint linear+FM refit (paired with a refitted matched linear control `R_fm`), or **orientation-aware tying** at `K = 8` (`P_g v_r` instead of `v_r`; see the plan's Phase 3.1, step 4). Plain D4 tying cannot tell adjacent from opposite placements of the same shape; this variant can, and stays exactly D4-invariant. It is an untested idea and needs its own gradient formula, handling of self-mirrored configurations, and oracle tests.

### 2. Fixed-Point Quantization, `STELLOEV` v5 Contract & Full Runtime Integration
- **Integer oracle:** With signed `int8` factors `z = clamp(round(Q * v), -128, 127)` (`Q = 128`, nearest halves away from zero), `D = dot(sum z, sum z) - sum dot(z, z)`, add `round_nearest_away(u * D / (2 * Q * Q))` **once** to raw linear + mobility **before** `raw_skip_threshold`, centidisc conversion, clamping, or negation. Use signed **`int64`** for horizontal sums and rescaling (at `N=64, K=32`, `sum S_k^2` reaches `2,147,483,648 > INT32_MAX`). Verify against explicit-pair `int64` oracle across `-128`, duplicates, zeros, and singletons.
- **Managed reader:** `eval-regret`, `eval-val` and low `std-level` matches evaluate through the managed `EvalWeights` class, so the C# v5 reader must include the FM term, not only parse it.
- **Versioned `STELLOEV` v5 contract:** Only for an offline survivor, implement a validated `STELLOEV` v5 format in both C# (`EvalWeights.cs`) and C++ (`weights.cpp`) preserving v2–v4 fast paths untouched. Reject malformed/truncated inputs before allocation; test round-trip, immutable FFI sharing, embedded vs `eval=`, and WASM init/resize. Zero external runtime dependencies.
- **Full search integration:** Map semantic IDs to permuted parity slots (handling baked sub-offsets and `swap12`) across **every** scoring site: direct, incremental, bounded leaf (`eval1_nws`/`eval2_nws`), sibling ordering (`eval_and_sort`), mid-MPC, end-MPC, and endgame whole-disc ordering. Verify D4 invariance, colour-with-side swaps, passes, double passes, wipeouts, restricted roots, retained TT, and managed/native numerical equality.
- **Optimize only after parity:** Benchmark full recomputation first; only if profiling warrants it, test fused SIMD / cached norms / sibling deltas across `Portable`, `V3` (AVX2), `V4` (256-bit EVEX, **`zmm = 0`**), and `WASM SIMD128`. Revalidate `SP01` layout specialization cleanly.

### 3. Optional External `Edax FM 4.6` Reference
- If practical, build `Yoka0014/edax-fm-reversi` from audited local source with the verified `42,500,724`-B FM weights (`f81461e0...`, `K=32`, 1 phase, 12 types) in git-ignored storage and add a **distinct match-only `engine=edax-fm`** adapter (never aliasing `edax` `4.7` or `edax-avx` `4.5.7`). Test XBoard setup, clocks, legality, and thread count; use only as an extra reference on `sp06_reserve_check_587.txt`. Document skip if unavailable.

---

## 4. Gate E8-FM — One Locked FM Challenger `B_fm`

1. Lock one quantized `B_fm` on `VAL_DEV`. On untouched **`sp06_reserve_sealed_quality_663.txt`**, require lower tie-neutral `d=3` exact regret vs `A_lin`, no material `d=5` or severe-loss regression, and lower static MAE/RMSE.
2. Run model-specific `mpc` and `mpc-end` (`--split mpc`, explicit model hash) and the live directional false-cut / reversal audit on untouched **`MPC_SP06_CONFIRM`** (`29` families), paying special attention to **distance from solve handover**. Separate any refit from weights.
3. Strip probes; run A/A nulls and interleaved A/B & B/A whole passes across midgame/`deep24`/handover/FFO/random/pass (`1t`/`8t`/`16t`), `5/5`-path `105`-signature within-model parity, exact solves, and desktop/WASM size, RAM, cold init, and warm browser/Node move time. Block on budget overruns.
4. Size primary from untouched **`sp06_reserve_pilot_500.txt`**, then (requesting owner approval if `> 24 h`) run **`sp06_reserve_primary_5500.txt`** (`500 ms 1t`, `--workers 8`, `hash-bits=19`, `book=off`, explicit `eval=` files) requiring lower two-sided 95 % family-clustered **game-score** bound **`> 50 %`** vs `A_lin`.
5. On untouched **`sp06_reserve_check_587.txt`**, run `500 ms 8t` (`--workers 1`), `2,000 ms 1t/8t` (`300`-pair subset), and interleaved `A_lin` & `B_fm` vs `Edax AVX 4.5.7` (`hash-bits=21`) at `500 ms 1t/8t` and `2,000 ms 1t` (plus optional `engine=edax-fm` separately). Require positive `2 s 1t` confirmation and no material `8t` or external regression.

---

## 5. Promotion, Verification & Handoff to Phase 4a

- Follow Working Rule #1 (visible finished/started chat reporting, `> 24 h` approval, verified resume hashes).
- **Promote ONLY on a full gate pass:** Remove switches, revert rejected runtime FM code if `B_fm` does not pass, and verify all `5` C++ presets (`3/3` CTest, `0` warnings, `0` ASan/UBSan), `zmm = 0`, all `4` `.NET` test projects (`-warnaserror`), WASM ST/MT `20/20`, and `5/5`-path `105/105` parity. Only after acceptance update `stello-eval.bin` and affected fixtures/signatures with a header note. Preserve `A_lin` regardless.
- Append `## Phase 3: Track 2 — Factorization Machine Evaluation (Gate E8-FM)` to `Plans/making-stello-8-0-findings.md` with curated `v8_fm_*` reports, update the dated snapshot pointing to [04a - Phase 4a NNUE Offline Training and Selection.md](04a%20-%20Phase%204a%20NNUE%20Offline%20Training%20and%20Selection.md), commit on `feature/stello-8.0`, run `git fsck --no-dangling`, and ask before pushing.
