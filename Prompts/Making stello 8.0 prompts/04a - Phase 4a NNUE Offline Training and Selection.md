# Stello 8.0 Prompt 04a — Phase 4a: Evaluation Track 3 (NNUE Offline Training & Selection)

- **Recommended Agent:** **Carbon** (`High` effort)
- **Session Mode:** **Fresh conversation** after Prompt `03` on `feature/stello-8.0`.
- **Phase Gate:** **`04a` go/no-go** (managed `STELLONN` reference, verified corpus export, quantized two-seed finalists judged on `VAL_DEV`, thresholds locked before training). No reserve panel is touched here.

---

## Role & Mission

You are executing **Phase 4a** of [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md#phase-4-evaluation-track-3--nnue--neural-evaluation-experiment): train and select neural evaluators **offline** on the workstation's **NVIDIA GeForce RTX 4080**, on exactly the data Phase 2 used, and decide whether any of them is good enough to integrate. Compete against the best surviving incumbent from Phases 2–3 (`B_fm` if Phase 3 promoted it, else `A_lin`; keep `A_lin` alongside for attribution).

**Do not change `Stello.Cpp` or the search, do not touch `05b_reserve_*`, `MPC_05B_CONFIRM` or `TEST_SEALED`, and do not play timed matches with a network here.** (Section 5 allows one kind of play for `4A` tables.) Engine work belongs to [04b](04b%20-%20Phase%204b%20NNUE%20Engine%20Integration%20and%20Gate.md). A **no-go is a valid outcome.**

---

## 1. Mandatory Onboarding & Controls

1. Read the newest `Content and state of the Stello project as of YYYY.MM.DD.md`, [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md) (`## Context` including *External NNUE evidence*, `## Decisions`, all of `## Phase 4`), `Plans/making-stello-8-0-findings.md` (`Phases 0–3`, especially the exposure table, the time-odds curve and the external baseline), and [README.md](README.md).
2. Read these external sources. Their numbers are the authors' own; treat them as hypotheses to test:
   - Kuroobi (`kuroobi-main/`, MIT): `docs/eval.md`, `docs/learning.md`, and `web/src/content/notes/en/` `nnue.mdx`, `patterns.mdx`, `training.mdx`, `gpu-training.mdx`, `wasm.mdx`.
   - neural-reversi (`neural-reversi-main/`, GPL-3.0): `crates/reversi-core/src/eval/`.
   - [neural-reversi-training](https://github.com/natsutteatsuiyone/neural-reversi-training) (GPL-3.0, PyTorch + CUDA sparse layers). Clone it into a git-ignored folder and pin the commit.
3. **Reuse rules (owner decision 2026-12-22):** design and code may be adapted, with a header in each adapted file and an entry in `THIRD-PARTY-NOTICES.md`. **Never use their weights** as a teacher, as starting weights, or for choosing training rows.
4. Verify `Training data/v8-corpus/v8_corpus_manifest.json`, `Training data/sp05-bin-v7/`, the incumbent and `A_lin` hashes, and Python / PyTorch / CUDA. Check free disk space: optimizer state and checkpoints of the larger rungs are several times the size of the weights.

---

## 2. Step 1 — Make a Network Measurable (Before Any Training)

1. **File format and managed reference (to be built):** preserve the existing `eval-regret`, `eval-val` and low `std-level` managed paths, including v5 if FM survived.
   - Define `STELLONN` v1: magic, version, pattern-set fingerprint, layer sizes, integer scales, section lengths and checksum. Validate everything before allocating.
   - Write a **scalar integer reference in C#** and let those tools accept either evaluator. It is also the oracle for every native kernel in `04b`, so it defines rounding, clamping and accumulator widths exactly.
   - `mpc` and `mpc-end` need managed depth zero and native search; they wait for `04b`.
   - Test round-trip, malformed files, colour-with-side swaps, passes and bit-exact agreement with the trainer's integer export. Report float error separately.
2. **Corpus exporter:** follow the [corpus contract](../../Plans/making-stello-8-0-plan.md#corpus-contract-for-both-campaigns). Read `4 B` sibling headers, `24 B` labels/children, `17 B` background and lockstep `56 B` sidecars. Shuffle across stages and sources without splitting sibling groups; transform siblings together.
3. **Same data as Phase 2:** reproduce the retained row and parent IDs, labels, transforms, weights and pair mass, not all raw background and deep records. Compare digests and counts per stage/source before shuffling. Stop on `VAL_EARLY_STOP`, select on `VAL_DEV` with explicit panels. No implicit Test inputs.
4. **Lock before training:** the go/no-go thresholds (Section 5), seeds, and the time budget per rung. Measure rows per second on the RTX 4080 with the smallest rung, then give estimates for the whole ladder. Any run or connected campaign over `24 h` needs the owner's approval first.

---

## 3. Step 2 — Experiments in Strict Order

### `4A` — Enumerated Tables (No Runtime Cost)
Following Takuto Yamana's IEEE ToG paper (*"Compressing the Evaluation Function With Small-Scale Deep Learning on Othello"*, `10.1109/TG.2025.3624825`), enumerate shape, folded ternary configuration and stage into `STELLOEV` v4. Board-dependent context cannot index a v4 pattern; use it only for training or the existing additive mobility term. Verify the enumerated file. Compare against the clean matched control and the incumbent on rare `< 10` / medium `10..49` / common `50+` rows and tie-neutral `selective=off` exact regret.

### `4B` — Pattern-Embedding NNUE
1. **Network shape:** a *shared table* for all stages, summed and folded pairwise (`a × b` of the clamped halves) + a *phase table* with one set per group of stages, summed, clamped, squared + the side to move's mobility → per-stage stack `16 → 64 → 1`, with the table outputs also connected directly to the output.
2. **Size ladder — one rung at a time, smallest first** (Kuroobi's patterns: `32` lookups, `641,520` rows):

   | Rung | Shared width | Phase width × sets | Table weights | `i16` tables | Cache lines per evaluation |
   |---|---:|---:|---:|---:|---:|
   | `XS` | `32` | `16 × 1` | `30.8M` | `62 MB` | `64` |
   | `S` | `64` | `16 × 1` | `51.3M` | `103 MB` | `96` |
   | `M` | `128` | `64 × 3` | `205M` | `411 MB` | `192` |
   | `L` | `256` | `128 × 6` | `657M` | `1.31 GB` | `384` |

   - There is no desktop size limit, but every rung must earn its place: climb only while the quantized `VAL_DEV` gain is still clear. `L` has more table weights than the corpus has rows, so report rare-row error and the training–validation gap at every rung.
3. **Ablations at the smallest useful rung, one at a time:**
   - Input patterns: Kuroobi's `32` lookups vs `stello16`'s `64` (`2.45M` rows with one table per orientation).
   - One table per orientation with symmetry taught through the data (one random symmetry per row and epoch) vs tables shared by symmetry. Report the spread of the value over the 8 symmetries.
   - Phase 2's sibling-difference objective in addition to the scalar one.
4. **Training rules:**
   - Specify sparse update semantics. Catching up decay alone is not dense AdamW; test skipped steps, momentum, repeated rows and export. If different, treat the optimizer as an ablation. Budget peak GPU/host memory and disk per rung.
   - Checkpoints hold weights, moments, row steps, schedule, sampler and RNG state. Compare resumed and uninterrupted updates.
   - Judge speed by whole-epoch time and give every speed change a loss control.
   - Clip weights to what the integer scales can hold. Compare **quantized** files only, through the managed reference.
   - Report per-stage metrics and horizon-aligned exposure diagnostics with coverage. Two seeds for every finalist.

### `4C` — Web Candidates (Up to `~35 MB` Brotli)
- **Square-input:** a compact incremental square-input network, aiming at `1–3 MB`.
- **Narrow pattern network:** rung `XS` or `S`, shipped as `i8` and widened to `i16` on load.
- Score the actual delivered quantization and report model and cold-package bytes using P8's size definition. The separate web primary runs in a real browser in `04b`, not here.

---

## 4. Cost Estimate per Finalist
For each finalist, record table size, cache lines per evaluation and the integer operations of the dense layers, and estimate the slowdown range. Put it beside the Phase 0 time-odds curve. This is only an estimate; `04b` measures the real cost.

---

## 5. Go/No-Go

- **Go** needs a quantized finalist whose tie-neutral `VAL_DEV_EXACT` regret is lower than the incumbent's at `d=1`, `d=2` and `d=3`, with the family-bootstrap 95 % interval of the `d=3` difference below zero for **both seeds**, and no material regression on `VAL_DEV_MID`.
- A strictly smaller separate web candidate may advance on P8's development non-regression and size limits. No offline result establishes a browser win.
- A `4A` table needs no new runtime and costs no speed. It may also qualify by Phase 2's development rule: best quantized file on `VAL_DEV`, with no clear regression there or in play on `val_dev_play_200.txt`. This is the only play allowed in `04a`.
- **No-go:** record the evidence. `04b` then skips the engine work and only runs the final `TEST_SEALED` table and the closure.
- Hand over at most **two** desktop finalists (different rungs) and **one** web finalist.

---

## 6. Verification & Handoff to Phase 4b

1. Commit the training scripts, configurations, seeds, the exporter, the managed reference and its tests. Never commit exports, checkpoints, weights, external clones or `Training data/`. Update `THIRD-PARTY-NOTICES.md` for all adapted code.
2. Confirm `git diff --stat -- Stello.Cpp` is empty, `.NET -c Release -warnaserror` builds with `0` warnings, and all `4` `.NET` test projects pass.
3. Append `## Phase 4a: Track 3 — NNUE Offline Training & Selection` to `Plans/making-stello-8-0-findings.md` with curated `v8_nnue_*` reports: ladder and ablation tables, seeds, negative results, finalist SHA-256, cost estimates, and the go/no-go decision against the locked thresholds.
4. Update the dated snapshot pointing to [04b - Phase 4b NNUE Engine Integration and Gate.md](04b%20-%20Phase%204b%20NNUE%20Engine%20Integration%20and%20Gate.md), commit on `feature/stello-8.0` (`--author="cjp-dev <cjp230364@gmail.com>"` + the running agent's own `Co-Authored-By` trailer, see [README.md](README.md) §3A), run `git fsck --no-dangling`, and ask before pushing.
