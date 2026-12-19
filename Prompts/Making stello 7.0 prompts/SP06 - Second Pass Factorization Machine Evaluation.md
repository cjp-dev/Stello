# Stello 7.0 Prompt SP06 - Second Pass, Phase 6: Factorization Machine Evaluation

- **Recommended Agent:** Google Antigravity **Orchestrator**. Planner: **Neon** (`Extra High`); executor: **Neon** (`High`).
- **Session Mode:** Fresh conversation after `SP05` on `feature/stello-7.0`, before `05b`.
- **Phase Gate:** **Gate E7 (SP06 FM evaluation)** - measurable move-quality gains that survive quantization, deployment cost and independent equal-clock play.

---

## Role & Mission

Execute **only Phase 6: Factorization Machine evaluation** of the [second-pass plan](../../Plans/making-stello-7-0-second-pass-plan.md#phase-6-factorization-machine-evaluation). This is **not** main-plan Prompt `06` (opening book) or `05b` (NNUE). Test a small second-order correction over the accepted linear evaluator's existing pattern occurrences. Do not import Edax weights into Stello. Keep the search, book, clocks and exact proof rules fixed.

The planner freezes the comparisons, data, budgets and stopping rules, checks the arithmetic, and reviews evidence before escalation. The executor implements and validates one arm at a time and runs all jobs serially. No concurrent training, benchmarks, builds or shared-file edits. **Retaining the linear incumbent is a valid outcome.**

## 1. Mandatory Onboarding & Control

1. First read the newest root `Content and state of the Stello project as of YYYY.MM.DD.md`. Read `Plans/making-stello-7-0-findings.md` through **Second pass SP05**, the [working rules](../../Plans/making-stello-7-0-plan.md#L31), and [runbook](README.md) Sections 2-4.
2. Read the [Edax FM research note](../../Plans/Stello%207%20Edax%20FM%20Evaluation.md), [linear evaluation review](../../Plans/Stello%207%20Linear%20Evaluation%20Super-Minimaxing.md), SP05 controls and gate, then **all** of second-pass Phase 6. Inspect `edax-fm-reversi-master/src/eval.c`, `eval_fm_avx2.c` and `midgame.c` or the pinned upstream links. The IPSJ abstract is not a reproducible recipe or an Elo target.
3. Check `Stello.Net/tools/Stello.Trainer/`, `Stello.Engine/Evaluation/`, `Stello.Benchmark`, `Stello.Cpp/src/{eval,search,endgame,ffi,wasm}` and the tests against the actual post-SP05 revision. Confirm exact DLL and model hashes. **A = SP05's accepted linear model**, P5.1 if unchanged. Preserve A separately, even if FM later wins.
4. Verify the audited training recipe, actual row counts, complete sibling labels, ply-8 D4 family manifests and non-empty calibration sets. Reserve separate SP06 development, MPC fit/audit, sealed quality, primary and check families. Do not reuse SP05 confirmation or spend `05b`'s reserve. No tuning on `Split.Test`, historical match starts or exact diagnostic panels. Stop and report missing provenance or insufficient independent families.

## 2. First Deliverable: Baseline and Feasibility

Record the incumbent's staged layout, patterns, units, mobility, performance and browser budgets. Count actual static evaluations by caller, stage and parity; check repeated folded IDs. Measure joint residuals and costly move errors on independent development families. Price vector traffic, memory, initialization and whole-search overhead before committing to a large fit. Lock practical thresholds, matched data and seed schedule, primary sample size method and external checks. Do not begin with bulk data generation.

## 3. Experiments in Order

### 1. Scalar oracle and offline training

- Retain the full linear and mobility score. For active occurrences `i`, compute `S = sum v_i` and add `F = (dot(S,S) - sum dot(v_i,v_i))/2` in discs. Check explicit unordered pairs first. Tie factors by shape and folded configuration over complete D4 orbits. Retain repeated IDs: the derivative for a shared row used `c` times is `c*(S-v)`. Include the shape base when decoding trainer rows.
- Require K=0 and zero-vector parity with A. For learning, initialize supported rows with small **nonzero** seeded values, not zeros. Freeze the base and fit a global table across stages with regularized mini-batch Adam, preserving SP05 scalar and sibling losses. Test central differences including repeated IDs. Keep a same-data linear fit `R` if the training sample or budget differs. Compare against `R` for attribution and A for promotion.
- Start K=8 on `corner9`, `edge+2x`, `hv2`, `center10` if still present (16 active occurrences, 582,552 vector bytes before compression). Recalculate if geometry differs. Test K=4 for cost or wider coverage at K=8 only if justified, then at most one evidence-backed refinement. No 60-fold replication of vectors. Stop on negligible joint signal or if gains do not survive two seeds, quantization, d3/d5 regret and calibration checks.

### 2. Integer scoring and deployment

- With signed int8 factors `z`, positive integer scale `Q`, units `u`, and `D = dot(sum z,sum z) - sum dot(z,z)`, add `round_nearest_away(u*D/(2*Q*Q))` once to the raw linear plus mobility value. Start with `Q=128` and measure clipping. Do not use Edax's output scale. Use a signed int64 oracle; test `-128`, duplicate, zero and singleton cases. At 64 occurrences and K=32 the squared norm can exceed signed int32. Prove every intermediate.
- Only for an offline survivor, implement a versioned, validated `STELLOEV` extension preserving existing v2-v4 behavior. Test invalid dimensions, lengths, geometry, phase and scale; file/embedded parity, FFI sharing and WASM initialization. No external runtime libraries. Use one temporary experiment switch, not per-caller policy changes.
- Map semantic IDs to packed indices including permutation, sub-offset, parity and digit swap. Include the correction **before** clamping or raw skip in direct, incremental, bounded leaf, sibling, ordering, mid/end-MPC and endgame disc paths. Test D4, colour with side swapped, pass, double pass, flips, wipeouts, restricted roots and retained TT. Check managed and native numbers, not just legal moves. Never share search entries across different evaluators.
- Measure a full recomputation before trying fused SIMD, cached norms or sibling deltas. Charge all table traffic, rebuilds, register pressure, copies and worker state. Require Portable, V3, 256-bit V4 without ZMM and WASM SIMD128. Do not run eight rotated evaluations per leaf.

### 3. Optional external reference

If practical, use the [Edax FM release](https://github.com/Yoka0014/edax-fm-reversi/releases/tag/v4.6) and the research note's exact hashes. Verify the FM-specific 42,500,724-byte model, K=32, one phase, all patterns. Prefer a reviewed source build. Use a **distinct, tested** `engine=edax-fm` match adapter with isolated paths and accurate reporting; this option does not exist yet. Never relabel stock Edax or Edax AVX, switch their shared evaluation file, or commit external assets. Test protocol, clocks and move legality first. If unavailable, record a skip. This check cannot replace Edax AVX or the direct primary.

## 4. Gate E7 - One Locked FM Challenger

1. Select one quantized B on Validation only. On unused families require lower exact d3 regret, no material deeper or costly-miss regression, lower static MAE/RMSE and safe calibration. Use tie-neutral scoring and independent full-width truth. Check actual decisions at 200/1,000 ms. Run both `mpc` and `mpc-end` per model hash with explicit `--model`, `--data`, populated `--split mpc`. Check live false cuts including near handover, not just absolute tails. Separate any refit from the evaluator effect.
2. Strip probes. Stage identical `clang-release` search, same CPU tier, explicit A/B `eval=` files, separate states. A/A nulls then repeated interleaved A/B and B/A whole passes. Cover SP05's suites, per-root concentration, cold/retained search, both FFO sets, random/pass-heavy solves, exact margins and optimal moves, interrupts and scaling. Check desktop binary size, browser/WASM transfer, memory, initialization and move time. Block on failed correctness or budget checks.
3. Use **new** SP06 families and explicit `--starts` for paired 500 ms 1t (`--workers 8`, `hash-bits=19`, `book=off`) against A. Lock size from a disjoint pilot. Require a lower two-sided 95% family-clustered **game-score** bound >50%. On a separate 587-start panel check 500 ms 8t (`--workers 1`) and its fixed 300-pair subset at 2 s 1t/8t. Require positive 2 s 1t confirmation and no material 8t regression.
4. Interleave both A and B against Edax AVX 4.5.7 (`hash-bits=21`) at 500 ms 1t/8t and 2 s 1t. Compare paired differences by family; no material regression. Keep optional Edax FM separate. Report W/D/L, score and Elo intervals, LOS, NPS, elapsed, discs/game and pair-disc separately. No post-hoc extension or pooled rescue.

## 5. Runs & Handoff to 05b

Follow the runbook: check CPU/GPU idle, announce purpose, duration and local ETA, serialize work and verify hashes before `--resume`. Up to 24 h is autonomous; above 24 h ask first with numbered estimates. In each final visible waiting reply include the previous result and actual duration plus the next purpose, actual start, estimate and local finish. Preserve journals and checkpoints in ignored storage.

**Only a full pass may replace A.** Remove switches, revert rejected runtime work and verify the clean result. Check all 105 signatures and seven fields within each model on Portable/V3/V4 and WASM ST/MT1, all five C++ presets, sanitizers, all .NET suites and WASM ST/MT, zero warnings and `zmm = 0`. Only after acceptance refresh affected tracked fixtures/signatures with a header note and verify the integrated model. Preserve the SP05 linear control regardless.

Append **Second pass SP06** to `Plans/making-stello-7-0-findings.md`, including negative results and `sp06_` reports. Update the dated snapshot, commit intended files, run `git fsck --no-dangling` and ask before pushing. Hand the accepted incumbent, preserved linear model, matching data recipe, calibration, hashes and untouched `05b` families to [05b - Phase 5.2 Evaluation NNUE Experiment.md](05b%20-%20Phase%205.2%20Evaluation%20NNUE%20Experiment.md). Stop here; do not advance a blocked gate.
