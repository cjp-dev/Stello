# Stello 7.0 Prompt SP01 - Second Pass, Phase 1: Speed

- **Recommended Agent:** Google Antigravity **Orchestrator**. Planner: **Neon** (`Extra High`); executor: **Neon** (`High`).
- **Session Mode:** Fresh conversation after `05a` on `feature/stello-7.0`.
- **Phase Gate:** **Gate S7** - identical single-thread work, less whole-pass wall time.

---

## Role & Mission

Execute **only Phase 1: Speed** of the [second-pass plan](../../Plans/making-stello-7-0-second-pass-plan.md#phase-1-speed). Find work the adopted Phase 5.1 engine can avoid **without changing the tree**. Smaller trees after the weight change are not evidence of cheaper nodes. Do not rerun Prompt `01`, change the evaluator, ordering, pruning or proof rules, or start Threads.

The planner sets the stop criteria for each experiment and reviews address arithmetic, generated code, parity traces and timings before deciding what to keep. The executor implements one change at a time, builds, checks parity and runs the benchmarks. Never run competing experiments or builds.

## 1. Mandatory Onboarding & Control

1. First read the newest root `Content and state of the Stello project as of YYYY.MM.DD.md` (the second pass starts from `2026.12.18`).
2. Read `Plans/making-stello-7-0-findings.md` (first-pass Speed, subsequent changes and Phase 5.1 frozen controls), the working rules in `Plans/making-stello-7-0-plan.md`, and [the runbook](README.md) Sections 2-4.
3. Read **all** of `Plans/making-stello-7-0-second-pass-plan.md` Phase 1, including **Screened out**, the Phase 4 lead and **Gate S7**. Check the linked code in `Stello.Cpp/src/{endgame,eval,search}` and the parity tests against the actual checkout.
4. Verify the size and full SHA-256 of `Stello.Net/Book/stello-eval.bin` (`p51-s16-t3pure-k50mh.bin`) and `Stello.Cpp/ref/stello_engine_v7_p51.dll` against the findings. Recover the exact DLL if absent; stop and request it if unverifiable. Check clean `2394e65` against the freeze before testing. Record actual revisions, binary hashes, compiler flags and tier. Keep P5.1 bytes fixed.

## 2. Experiments in Order

Start each item with its cheapest counter and release-code inspection. Close it with evidence if the opportunity is absent. Otherwise isolate **one** temporary `SearchOptions` / `opt=` change outside the hot loop, comparing with the immediately preceding accepted build. Keep the plan's exclusions closed.

### 1. Remove the local write check inside already admitted subtrees

Count `end_local` entries and completed stores by route, stage, empties and forced vs multiple children. Admission is through **13e ordinary, 9e selective**. Stop on any false write predicate in admitted recursion or if release code already eliminated it. Test an assertion in that body only; guard unconstrained direct entries.

Compare ordered probes, hits, collisions and writes at 10/9 and 7/6, including passes and aborts. Keep wipeout first, the forced pre-probe, immediate low-reply recursion, strict tie order, unknown vs known-zero replies and completed-only parent bounds. No repacking or fewer probes. Check handover, pass-heavy solves and both FFO sets, especially 16t.

### 2. Fold the fixed slot bases into weight addresses

Count eligible sums **after** early exits by caller, parity and sibling rank. A scaling skip does not skip gathers. Match the complete packed layout once at setup, not the model name or slot count. Check all addresses against the plan's `B + (lane >= 4 ? D : 0) + unsigned_feature` formula.

Test V3/V4 constant gather displacements and upper-four deltas **separately** from WASM SIMD128 unsigned lane extracts with fixed byte offsets. Keep aligned four-byte pairs, signed `VPADDW` safety and wide reduction, generic/short-set fallbacks, Portable and already-materialized WASM paths. Check both parities, direct vs incremental, passes, extreme custom weights, formats v2-v4 and signed truncation for `u=1..1024`. Drop a lowering if native disassembly or warmed JIT shows no saving after registers, spills, extracts or dispatch. Measure initialization, memory and raw/Brotli size separately.

### 3. Pass side-relative boards into the one-ply scout

Count hash and ordinary `eval2_nws` to `eval1_nws` edges, including TT exits. Inspect Win64 frames first; stop if already scalarized or extra argument traffic offsets the saving. Try `(other ^ flips, own | flips | bit)` with the **actual** child player for the TT tag, never colour inferred from parity. Preserve state advance, pass rebuild, forced extensions, hash then five masks, fail-soft witness and exit store. Differential-test shallow scouts, synthetic wipeouts and MPC off/on.

### 4. Derive the three holes from child occupancy

Count real 4-to-3 transitions. Compare `~(own | opponent)` with the explicit three-square mask on Portable/WASM first; try XMM only if both lanes are already available. Stop for a newly hot extract, shuffle, spill or no emitted saving. Preserve the direct test wrapper, `p2` then `p1` isolation order, neighbours, pass polarity, child permutations and single stats flush/stop check. Test close scores, passes, handover and FFO.

## 3. Gate S7 - Parity Before Timing

- Freeze expected IDs per suite and limit. Compare **ID, move (including ties/pass), score, kind, depth, nodes, evaluations** for every root, A/B and across forced Portable/V3/V4 and WASM ST/MT1. Use native/FFI and WASM results, not benchmark JSON or `--compare` alone. Reject missing, extra or duplicate IDs and missing fields.
- Run all **105** `stello-v3-signatures.txt` cases on each path, extending beyond Node's samples. Keep the file **byte-unchanged**: 100 d10 roots = 2,810,549 nodes; FFO #40-44 = 90,383,561. Cover `only_moves`, pass `0` vs `LEGAL_UNDEFINED`, swaps, double passes, wipeouts, bounds, cold/retained TT, Move Now, Cancel, split unwinds and unchanged abort polling.
- Strip probes. On an idle 7800X3D stage equal `clang-release` builds, same tier, `hash-bits=19`, `book=off`, warm-up and per-root resets. Measure A/A noise; alternate repeated A/B and B/A whole passes (`--passes 1`). Report median elapsed, paired deltas and spread, not fastest rows or primitive cycles.
- Native: mid-d10/12/14/16, deep24 d20/22, handover d12, FFO #40-49 and #50-59, random 14-24e, low and pass-heavy. Guard 8t/16t. Warm WASM ST/MT1/MT4 on d10/12 and FFO #40-44. Parallel counts may vary; require legal moves, exact margins and optimal allowed solve moves. Report inflation separately.

## 4. Runs & Handoff to SP02

Apply the runbook's visible reporting rule: check CPU/GPU idle, announce purpose, duration and local ETA, and serialize jobs. Runs up to 24 h are autonomous; above 24 h ask first with numbered estimates. In each final visible waiting reply give the previous result and actual duration plus the new run's purpose, actual start, estimate and local finish.

Revert losers, remove switches and retest the clean combination against phase entry. Keep only repeatable wall-time wins beyond noise without regressions; keeping none is valid. Complete all runbook build, sanitizer, zero-warning, `zmm = 0`, .NET and WASM checks. Append **Second pass SP01** to `Plans/making-stello-7-0-findings.md` with per-item stops, parity, timings, hashes and combined results. Pass the producing-stage vs displaced-entry question for below-floor ETC to `SP04`; do not change floors here.

Update the dated snapshot, commit only intended files, run `git fsck --no-dangling` and ask before pushing. Stop at [SP02 - Second Pass Threads.md](SP02%20-%20Second%20Pass%20Threads.md); do not advance a blocked gate.
