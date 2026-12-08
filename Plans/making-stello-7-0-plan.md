# Stello 7.0: evaluation and opening book

This plan is in `Plans/making-stello-7-0-plan.md`. Its findings document, `Plans/making-stello-7-0-findings.md`, will be created when Stello 7.0 starts and updated after every phase. Planned branch: `feature/stello-7.0`, from `main` (Stello 6.0 release, tagged `v6.0`).

## Context
- **Where Stello 6.0 leaves evaluation:** Phase 6 adopted Tier 2 flagship `t2-a2-blended10m-k30.bin` (`stello16` 64-slot `4 × ymm` pattern geometry + Format v4 coarse `16×16 → 48×48` single-lookup 2D mobility + `post_k30_strict` rare-gated same-parity shrinkage + coordinate integer rounding):
  - **Footprint:** `8,921,653` B raw (`8.51` MiB) in [stello-eval.bin](../Stello.Net/Book/stello-eval.bin), `9,246,420` B raw / **`8,993,244` B (`8.58` MiB) brotli** for WASM ST.
  - **Accuracy & Move Quality:** Clean Stage 0 `Split.Test` (`231,671` pos / `1,505` roots) **`3.5655` MAE / `4.8154` RMSE**, `d=0/1 / 2 / 3` regret **`2.346 / 1.673 / 1.344`** (`51.10 %` Best@1, `84.52 %` Top-3 Rank); `midgame-exact.txt` (`300` roots) `d=0/1 / 2 / 3` regret **`2.413 / 2.093 / 1.427`** (**`70.33 %`** Best@3); legacy `1,040,276`-position suite `4.96` MAE / `6.72` RMSE.
  - **Timed Playing Strength (equal `clang-release`, `starts-v6.txt`, `hash-bits=19`, `book=off`, vs frozen Phase 5 `stello_engine_p5.dll`):** **`+48` Elo** (`+30..+67`, `56.9 %`, `100.0 %` LOS) at `500 ms 8t` (`600` g), **`+33` Elo** (`+19..+48`, `54.8 %`, `100.0 %` LOS) at `500 ms 1t` (`1,174` g), and **`+19` Elo** (`+1..+38`, `52.7 %`, `97.9 %` LOS) at `2,000 ms 1t` (`600` g), with conservative shipped [engine.cpp](../Stello.Cpp/src/search/engine.cpp) MPC / MPC-end untouched and validated cleanly on disjoint `Split.Mpc`.
- **Measured scaling plateau & reusable Tier 2 assets:**
  - Scaling clean `d14`/exact data across `0.2M → 2.3M → 5.4M` positions per disc (`Track A2` → `Tier 1` → `Tier 2`) reduced `Common 50+` MAE by only `0.016` discs (`3.5590 → 3.5429`) from Tier 1 to Tier 2 and flattened `2,000 ms 1t` head-to-head play (`-3` Elo, `+0.1` discs), demonstrating additive linear-table model-bias saturation rather than sample scarcity.
  - Both planned 7.0 tracks start with the clean Stage 0 splits and **`237,445,512`** D4-deduped Train/Validation samples (`113,576,191` relabeled `s01..s03` + `92,266,121` self-play/book/pass roots `s01..s09` + `31,603,200` sibling children) already persisted in `Training data/stello-v6-flagship` (`5.319 GB`, **`0` D4-canonical overlaps** with Stage 0 `Split.Test`) alongside the **Ryzen 7 7800X3D + NVIDIA GeForce RTX 4080** workstation.
  - Frozen Tier 2 reference `Stello.Cpp/ref/stello_engine_t2.dll` (and the future `v6.0` release binary `stello_engine_v6.dll`) serves as the exact control baseline.
- **Where Stello 6.0 leaves the opening book:** Phase 7 adopted the `60 s` flagship `v6` book in [opening-book.txt](../Stello.Net/Book/opening-book.txt) / [opening-book.bin](../Stello.Net/Book/opening-book.bin) (`6,000` positions, `12,787` moves, `6,666` leaves all `60s:v6`, `110,060` B raw / `31,865` B brotli / `146,748` Base64 chars, `0` unsupported proofs, `0` unlinked known links, `2,034` preferred-leaf exits; `54.8 %` vs `v5` on `671` changed-move shared starts and statistically tied `49.3 %` / `51.0 %` on independent ply-5 / ply-6 panels).

## Decisions (initial Stello 7.0 scope)
- **Current scope — Evaluation (2 items deferred from Stello 6.0 Phase 6) + Opening Book (play-time features deferred from Stello 6.0 Phase 7 Item 2 + `10,000`-position `v7` expansion):**
  1. **Evaluation — Super-minimaxing of the current linear pattern evaluation** (Tier 3+ corpus expansion, deeper teacher relabels/self-play, objective/blend/shrinkage/rounding refinement, and linear feature audit).
  2. **Evaluation — NNUE / neural evaluation experiment** (RTX 4080 GPU training with zero-dependency C++20 SIMD / WASM runtime inference).
  3. **Opening book — Play-time features & TT hint policy** (opt-in varied opening play with provenance/cumulative-loss guards, offline bridge & guarded live verification checks, and `book_feed_hash` TT move-ordering hints).
  4. **Opening book — Expand the master opening book to `10,000` positions (`v7`)** (recalculating and extending from `6,000` to `10,000` positions with the final Stello 7.0 evaluator/engine, targeting broader midgame/exit coverage and browser footprint verification).
  *(Additional Stello 7.0 phases — speed, threads, search, endgame — may be added later as needed.)*
- **Zero-dependency runtime & Zen 4 discipline:** Keep inference in `Stello.Cpp` **100 % free of external runtime dependencies** (using optional Python/PyTorch/CUDA tooling on the RTX 4080 alongside `Stello.Trainer` only offline during training) and preserve **`zmm = 0`** in `x86-64-v4` Zen 4 dispatch.
- **Desktop/Web split policy:** Allow a separate desktop vs web evaluator (`stello-eval-desktop.bin` / `stello-eval-web.bin`) **only** if both native desktop and browser WASM measurements independently justify maintaining two models and two disjoint MPC/MPC-end fits.

## Working rules (carried over from Stello 6.0)
- **Matches and long runs:** start only on the user's go, from a numbered list with wall-time estimates. Check CPU/GPU idle state first, run nothing heavy concurrently, use equal-compiler `clang-release` builds (`hash-bits=19`, `book=off`), and preserve per-game `.games.jsonl` logs (`--resume` supported).
- **Data split hygiene:** Maintain strict game/opening-family separation **before symmetry augmentation** across (a) Train/Validation, (b) untouched Stage 0 `Split.Test` (accuracy + exact move-regret test set, never used for stopping, feature selection, or pruning), and (c) disjoint `Split.Mpc` (for separate MPC / MPC-end calibration and tail-exceedance checks). Retain the `1,040,276`-position suite strictly as a historical regression diagnostic.
- **A/B switches & verification:** Gate every experimental C++ search/eval/MPC change behind a temporary `SearchOptions` switch (`Stello.Cpp/src/search/options.hpp` / `opt=` in `Stello.Benchmark`); remove accepted switches immediately or revert rejected changes cleanly. When a kept evaluator alters node counts, regenerate parity data (`Stello.Cpp/tests/data/{positions,patterns,perft}.txt`) and baseline signatures, keeping node-for-node regression tests strict.
- **Gates:**
  - Play-altering changes must pass paired `starts-v6.txt` matches (`587` starts / `1,174` games at `500 ms` with lower 95 % CI > `50 %`, `--workers 8` @ `1t`, `--workers 2` or `1` @ `8t`), confirmed at `2,000 ms` (`600` games, `--max-starts 300`), plus `8t` checks and periodic `egaroucid-cpp` / `edax` reference checks.
  - All 5 C++ presets (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized`), `.NET` suites (`Stello.Engine.Tests`, `Egaroucid.Engine.Tests`, `Stello.Net.Tests`), and WASM ST/MT Node tests must pass with **0 compiler/MSBuild warnings** and **`zmm = 0`**.
- **Git & artifact hygiene:** Commit identity `cjp-dev` with `Co-Authored-By` trailer; run `git fsck` after every commit; never commit `Training data/`, GPU checkpoints, Egaroucid/Edax binaries or resources, `Stello.Cpp/ref/`, `build/`, `wwwroot/engine*`, `scratch/`, or `*.games.jsonl`.

---

## Phase 1: evaluation (super-minimaxing linear patterns and NNUE)

Compare all experiments cleanly against the adopted linear control (**Stello 6.0**, initially anchored on `t2-a2-blended10m-k30.bin` / `stello_engine_v6.dll`) using fixed-depth exact move regret (`selective=off`), untouched Stage 0 `Split.Test`, disjoint `Split.Mpc` tail checks, and equal-compiler production timed matches.

### 1. Super-minimaxing of the current linear pattern evaluation (`stello16 + Format v4 2D mobility`)
Push the additive `stello16 + Format v4` linear architecture (`64`-slot `4 × ymm` + single-lookup `48 × 48` 2D mobility) to its asymptotic minimax and generalization ceiling using deeper teachers and finer optimization:
- **1A. Tier 3+ corpus expansion & deeper teacher generation:**
  - Expand `Training data/stello-v6-flagship` from Tier 2 (`237.45M`, `~5.4M/disc`) to **Tier 3 (`~10M/stage` @ `d14`)** and/or generate a **deeper `d16` / `<= 20e` exact teacher** corpus (relabeling & depth-6+ self-play powered by the stronger Stello 6.0 engine).
  - Verify `0` D4-canonical overlaps against both Stage 0 `Split.Test` and `Split.Mpc`, and cross-check label calibration on a stratified sample against `edax-avx` / `egaroucid-cpp`.
- **1B. Training objective, background blend, shrinkage, & coordinate-rounding refinement:**
  - Tune the `10M` background blend weights / per-stage sample weighting, longer / cosine LR schedules, and appearance-scaled optimizer controls.
  - Strengthen the **sibling-difference / pairwise ranking objective** over the `31.6M+` sibling children (beyond scalar disc loss while preserving centidisc calibration for ProbCut), filter teacher uncertainty ties carefully, and test **refined same-parity hierarchical shrinkage** (per-shape / empirical-Bayes `k` tuning vs global `k=30`), residual prediction clipping (`[-64, +64]`), and Egaroucid-style coordinate integer-rounding hill-climb passes.
- **1C. Zero-to-minimal-cost linear feature & pattern-geometry audit:**
  - Once deeper data saturates existing weights, test targeted `stello16` shape substitutions strictly within the `MAX_PATTERN_FEATURES = 64` (`4 × ymm`) budget and cheap leaf features that preserve `packed_vpaddw_safe()` and `~47–55M` match NPS.
- **1D. Dedicated disjoint `Split.Mpc` / `mpc-end` refit & tail-exceedance check:**
  - Refit midgame (`ProbCutErrors`) and endgame (`EndProbCutErrors`) separately on the disjoint Stage 0 `Split.Mpc` calibration split, validating empirical tail false-cut rates (`> 1.65 / 1.96 / 2.33 / 2.58σ`) before running timed clock matches.

### 2. NNUE / neural evaluation experiment (RTX 4080 GPU training, zero-dependency C++20 SIMD/WASM)
Explore non-linear and compact neural evaluation paths on the RTX 4080 against the Item 1 / Stello 6.0 linear control on **identical boards and labels**, testing **2A** (zero inference matmul) before full in-search neural inference (**2B–2D**):
- **2A. Offline per-pattern small-network training → enumerated lookup tables (0 % leaf matmul):**
  - Following Takuto Yamana's IEEE ToG paper (*"Compressing the Evaluation Function With Small-Scale Deep Learning on Othello"*, `10.1109/TG.2025.3624825`), train a small shared neural network per pattern shape from its ternary squares and stage (enforcing D4/shape symmetries), enumerate all finite configurations offline, and export directly to Stello's existing table format.
  - Compare directly against Item 1 direct table optimization on identical data (especially rare configurations); evaluate any compact generator + WASM startup expansion separately for init latency and RAM.
- **2B. Pattern-Embedding NNUE (Desktop strength candidate):**
  - Inspired by `neural-reversi` and Stockfish SFNNv9 (`SCReLU`/`CReLU`, `int8`/`int16` quantization, Zen 4 `vpdpbusd` VNNI / AVX2 `vpmaddubsw`, avoiding `60` separate `320k`-entry embedding tables), start with the smallest credible phase-shared trunk → hidden `L2[16–32]` → phase-bucketed output.
  - Measure real **in-search incremental accumulator updates** across disc flips, side-to-move changes, passes, and sibling ordering (`eval_and_sort`) — never rely on isolated dense-layer microbenchmarks. Treat `< 4.3–4.5` MAE on the legacy test set only as an unverified stretch diagnostic; strength at equal clock decides adoption.
- **2C. Compact Square-Input NNUE (WebAssembly packaging candidate):**
  - Incremental square-input accumulator (`Othello-Zero` / `neural-reversi` style) targeting a **`1–3 MB` brotli WASM bundle** (vs `8.58 MiB` brotli linear control), judged strictly at **equal transfer size AND equal browser move time** (download reduction alone without competitive browser strength is not a pass).
- **2D. Small/Big Dual Evaluator (conditional, last):**
  - Pursue **only** if a big neural model first demonstrates meaningfully lower fixed-depth exact move regret than the fast model. Measure disagreement by phase and distance from both `alpha` and `beta`; start by using the cheap model for move ordering only, validate any lazy cutoffs against wide-window references, keep heuristic bounds strictly out of exact solver entries, and maintain unified-TT score compatibility.
- **2E. Mandatory controls & desktop/web packaging decision:**
  - Compare every candidate first at fixed depth with selective pruning OFF (`midgame-exact.txt` + Stage 0 `Split.Test` exact move regret), then run dedicated `Split.Mpc` / `mpc-end` refits with tail-exceedance checks per candidate, and finally verify via timed `starts-v6.txt` matches (`500 ms` `1,174` g + `2 s` `600` g + `8t`) and WASM browser/Node tests.
  - Adopt separate desktop (`stello-eval-desktop.bin`) and web (`stello-eval-web.bin`) models **only** if both native and browser benchmarks justify maintaining two evaluators and two MPC fits.

**Gate E7 (Evaluation gate):**
- **Move choice & calibration:** Improved fixed-depth exact move regret (`selective=off`) and lower held-out MAE/RMSE + move regret on untouched Stage 0 `Split.Test` (reporting the historical `1,040,276`-position suite as a regression diagnostic only), plus conservative validated tail false-cut rates after dedicated `Split.Mpc` / `mpc-end` refit.
- **Playing strength:** Paired `starts-v6.txt` matches against the previous default pass `500 ms` (`1,174` g, lower 95 % CI > `50 %`) and `2,000 ms` (`600` g), plus `8t` check and native `egaroucid-cpp` / `edax` progress matches.
- **Packaging & verification:** Desktop binary size and WASM brotli download size, `init` latency, linear RAM, and Node/browser move speed measured within budget; all 5 C++ presets, `.NET` suites, and WASM ST/MT Node tests pass with `0` warnings and `zmm = 0`.

---

## Phase 2: opening book (`10,000`-position `v7` expansion, play-time features, & TT hints)
Includes items moved from Stello 6.0 Phase 7 Item 2 plus expanding the master book from `6,000` to **`10,000` positions** after Phase 1's new Stello 7.0 evaluator settles. Keep default competitive play unchanged and evaluate runtime book features and construction choices carefully against [Possible remaining Stello book improvements.md](Possible%20remaining%20Stello%20book%20improvements.md):

1. **Opt-in varied opening play ([Opening book improvment.md](Opening%20book%20improvment.md) Phase 4):**
   - Treat variety/randomness strictly as an **opt-in playing feature**, not an Elo claim. Margin `0` (default) must preserve [OpeningBook.TryGetMove](../Stello.Net/Stello.Engine/OpeningBook.cs#L98) identically (random symmetric Black first move, then first stored move even on ties).
   - For nonzero variety, filter for trustworthy outcomes and convert scores to comparable units before sampling — checking `Origin` explicitly (`Unknown` markers can be `±32,665`, so `|value| > WinScore` is not itself a certificate, and `WLD` wins do not carry exact margins) — and test a per-side **cumulative** loss allowance so several small concessions cannot accumulate unchecked. Cover with seeded unit tests.
2. **Offline bridge discovery first; guarded live verification only if warranted:**
   - In the `v5` book, only `62 / 3,049` unlisted ply `1–8` off-book moves (and `13 / 2,311` preferred-leaf exits) have an immediate reply back into the book, and a familiar child is an ordering hint rather than proof of a good move — evaluate one-missing-position bridges **offline** instead of adding unconditional live child-transposition fallbacks.
   - For optional live unbooked-move NWS verification at `≥ 2 s` (noting `100 ms` `exit` `49.6 %` and `all` `50.4 %` both failed in [improve-stello-strength-findings.md](improve-stello-strength-findings.md#L482), and Egaroucid's `ai.hpp:612` checks mover alternatives rather than an unlisted opponent refutation of the incumbent), target only shallow/stale entries, verify the incumbent as well as alternatives under one shared deadline, keep the legal incumbent on interruption, and coordinate with [BookTracker.cs](../Stello.Net/Stello.Engine/BookTracker.cs#L5) (3-miss rule) and [WebEngineHost.cs](../Stello.Net/Stello.Web/Services/WebEngineHost.cs#L83).
3. **`book_feed_hash` TT move hints only (no partial-book cutoffs):**
   - Unlike Edax (`book.c:1142`, which seeds from book hits with full search metadata), Stello exits on a book miss (and Stello 6.0 Phase 4 Item `2C` rejected a dedicated `pv_table`).
   - Prototype **move-ordering hints only** from reachable known book children into the unified TT — **never** write partial-book minimax estimates as search cutoff bounds or invent depths. Measure later hits, ordering cutoffs, latency, and eviction of normal search entries; consider certified compatible bounds only separately (relying on Stello 6.0 Phase 7 Item 1's strict proof provenance).
4. **Expand the master opening book to `10,000` positions (`v7`, after Phase 1 evaluation settles):**
   - Freeze `v6` as baseline (`Stello.Net/Book/opening-book.{txt,bin}`) and bump `OpeningBook.EngineVersion` from `6` to `7` so searches use the final Stello 7.0 evaluator/engine (`clang-release`, `hb=19`).
   - Checkpoint the full pipeline (`trim → recalc → calclib → exit-repair → expand → fill --verify-beats`) up to **`10,000` positions**, leveraging persistent `.devcache.txt` caching and observed `dev`-exit repair (`Stello.BookTool make-panel` / `match --log-games` / `exits` / `exit-repair`). Evaluate `doe` vs `uncertainty` expansion priority (`--priority`) cleanly and ensure `0` unsupported proofs and `0` unlinked known links at completion.
   - Measure the larger binary's raw, gzip, brotli, and Base64 `localStorage` footprint (`v6`: `110,060` B / `31,865` B brotli / `146,748` chars; keep `localStorage` headroom well within browser limits) and verify exact SHA-256 parity across tracked `opening-book.bin`, desktop `Data/OPENING`, and web `wwwroot/data/OPENING.bin` build/publish outputs without touching frozen `starts-v6.txt`.
   - Benchmark `v7` vs frozen `v6` at `500 ms` (`1t`, color-swapped, variety `0`) using the same final 7.0 engine on independent symmetry-deduplicated shallow panels (`make-panel` ply-5 and family-disjoint ply-6) plus the `compare` changed-move shared diagnostic, reporting book moves/game, preferred-leaf exit counts, and time saved.

**Gate B7 (Opening book gate):**
- **Master `v7` (`10,000` positions) & payload parity:** `Stello.BookTool verify` exits `0` (`0` warnings, `0` errors, `0` unsupported proofs, `0` unlinked known links) on `opening-book.txt`, `opening-book.bin`, and published desktop/web payloads; Base64 `localStorage` size fits safely and desktop/web user-book upgrade tests preserve saved user games; `v7` vs `v6` shows competitive or improved book-on play on independent panels and the changed-move diagnostic with higher book depth/coverage.
- **Varied play & default safety:** Margin `0` is 100 % bit-identical to `OpeningBook.TryGetMove`; opt-in nonzero variety passes seeded unit tests (including `Unknown` sentinel, solved-boundary, and cumulative-loss guards) without UI/Web regression.
- **Live verification & TT hints:** No added latency or playing-strength regression at `500 ms` / `2,000 ms` (`book=on`), cleanly reverted if live overhead or TT eviction outweighs any savings.

---

## Verification summary
| Item | Check |
|---|---|
| Phase 1.1 (Super-minimaxing linear) | `0` Stage 0 `Split.Test`/`Split.Mpc` overlap via `verify-split`; improved fixed-depth exact regret (`selective=off`) & `Split.Test` accuracy vs `Stello 6.0`; clean `Split.Mpc` tail check; `500 ms` `1,174` g (CI > `50 %`) + `2 s` `600` g + `8t` matches won; 0 warnings / `zmm = 0` |
| Phase 1.2 (NNUE / neural eval) | Same-data comparison vs Item 1 / `Stello 6.0`; exact `selective=off` move regret & real in-search accumulator speed measured; dedicated `Split.Mpc` refit; `500 ms` `1,174` g + `2 s` `600` g + `8t` matches + WASM transfer/init/RAM/speed gates met; 0 warnings / `zmm = 0` |
| Phase 2 (Book `10k` `v7`, play-time, & TT hints) | `10,000`-pos `v7` built & verified (`0` warnings, `0` unsupported proofs, `0` unlinked links), desktop/web publish SHA-256 & `localStorage` Base64 budget verified, `v7` vs `v6` book-on match evaluated; margin `0` unchanged, seeded variety tests pass, offline bridge & `book_feed_hash` validated; 0 warnings / `zmm = 0` |

**Tools:**
- `Stello.Trainer` (`relabel-a1`, `selfplay-a1`, `verify-split-v6`, `train`, `eval-regret`, `audit-2b`, `report`, `mpc`, `mpc-end`) + optional **RTX 4080** PyTorch/CUDA training scripts;
- `Stello.Benchmark` `mid-bench`, `solve-bench`, `mid-quality`, and `match` (`--resume`, `opt=`, `threads=`, `engine=stello-v6|stello-v5|egaroucid-cpp|edax`);
- `Stello.BookTool` (`verify`, `stats`, `match`, `repair`, `recalc`, `calclib`, `expand`, `fill`, `exits`, `exit-repair`, `make-panel`);
- `ctest --preset clang-release|clang-native|msvc-release|msvc-native|clang-sanitized --output-on-failure`;
- `dotnet test Stello.Net/Stello.Net.slnx -c Release` (`Stello.Engine.Tests`, `Egaroucid.Engine.Tests`, `Stello.Net.Tests`);
- `node --test Stello.Cpp/tests/wasm/engine.test.mjs Stello.Cpp/tests/wasm/engine-mt.test.mjs`.
