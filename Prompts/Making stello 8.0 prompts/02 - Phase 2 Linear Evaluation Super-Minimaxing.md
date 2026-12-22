# Stello 8.0 Prompt 02 — Phase 2: Evaluation Track 1 (Linear Super-Minimaxing)

- **Recommended Agent:** Google Antigravity **Orchestrator**. Planner: **Neon** (`Extra High`); executor: **Neon** (`High`).
- **Session Mode:** **Fresh conversation** after Prompt `01b` (`Gate D8`) on `feature/stello-8.0`.
- **Phase Gate:** **Gate E8-Linear** — sealed exact `d=3` regret & static MAE/RMSE, live `MPC_SP05_CONFIRM` risk audit, fresh family-separated `sp05_primary_5500.txt` (`500 ms 1t`, lower 95 % family CI `> 50 %`), `sp05_check_587.txt` (`2 s` / `8t` / interleaved `Edax AVX 4.5.7`), and full cross-platform verification.

---

## Role & Mission

You are executing **Phase 2 (Track 1: Super-Minimaxing of Linear Pattern Evaluation)** of [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md#phase-2-evaluation-track-1--super-minimaxing-of-linear-pattern-evaluation), continuing [SP05](../../Plans/making-stello-7-0-findings.md#second-pass-sp05--linear-evaluation-super-minimaxing-gate-e7--incumbent-a-retained) now that Phase 1 (`Gate D8`) has eliminated the `10.7×` clean midgame deep-volume gap (`~120–190M` 100 %-provenance deep rows). Test whether `stello16 + Format v4 2D mobility` trained on the full clean corpus decisively beats incumbent **`A`** (`P5.1` `stello-eval.bin`, `6840E3C0...`) on the frozen `v7.0` search engine without giving up search throughput.

**Keep search, threads, pruning, clocks, and the `v7` opening book fixed. Do not start FM or NNUE, and do not touch `sp06_reserve_*`, `05b_reserve_*`, or `TEST_SEALED`. Retaining `A` is a valid outcome.**

---

## 1. Mandatory Onboarding & Controls

1. Read the newest `Content and state of the Stello project as of YYYY.MM.DD.md`, [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md) (`## Phase 2`), `Plans/making-stello-8-0-findings.md` (`Phase 0`, `Phase 1a`, `Phase 1b`), [Stello 7 Linear Evaluation Super-Minimaxing.md](../../Plans/Stello%207%20Linear%20Evaluation%20Super-Minimaxing.md), and [README.md](README.md).
2. Verify frozen `v7.0` search DLL (`Stello.Cpp/ref/stello_engine_v7.dll` == staged `clang-release\stello_engine.dll`), immutable incumbent `A` (`Stello.Net/Book/stello-eval.bin` `6840E3C0...`), `Training data/v8-corpus/v8_corpus_manifest.json`, and all 20 hashes in `Training data/sp05-manifests/manifests_sha256.txt`.
3. Confirm Phase 2's untouched confirmation reserves are unexposed:
   - `sp05_primary_5500.txt` (`E980E3A4...`), `sp05_check_587.txt` (`11F658F6...`), `sp05_sealed_quality_663.txt` (`9FCCB365...`), `MPC_SP05_CONFIRM` (`28` families).
   - Use ONLY `VAL_DEV` (`val_dev_exact_1000.sib`, `val_dev_mid_600.sib`, `val_dev_play_200.txt`, `val_dev_exact_200.txt`) for development and ablation ranking.

---

## 2. Experiments in Strict Order (Compare Quantized `.bin` Models on `VAL_DEV`)

### Step 1 — Clean Full-Corpus Baseline `R_v8`
- Train `R_v8` (`stello16`, Format v4 `48 × 48` 2D mobility, `60` stages, `u=16`) on the full combined `~120–190M` clean corpus (`Training data/v8-corpus/v8_corpus_manifest.json`) + `sp05-bin-v7` background using the proven `SP05` winning recipe:
  - `--dedup best`, widened multi-dir `--val-lab-data`, `W3_clean6`, `--pair-focus-norm parent`, `--min-discs 11`, `--mobility 2d`, `--units 16`, `--lr-mode egaroucid`, `--prior 1`, `--mob2d-prior 100`, `--pair-weight 1`, `--pair-norm off`, `--reset-adam off`, `--bg-weight 1.0`, `--parity-min-support -1`, post `k=30` & `k=50` multi-hop shrinkage.
- Evaluate `R_v8` vs `A` (`P5.1`) and `SP05`'s `s2_c2_supm1_k30mh` on `VAL_DEV` (`Eval-Val` early/mid/late, tie-neutral `VAL_DEV_EXACT d=1/2/3/5`, `VAL_DEV_MID d=1/2/3`, plus `val_dev_play_200.txt` `500 ms 1t` dev play) to verify the `10.7×` midgame volume gap closed cleanly.
- Also report validation MAE and regret averaged with the Phase 0 evaluation shares as stage weights. This explains results; it does not replace any gate metric.
- Archive the final per-source weights and the exact row list: Phase 4a trains on the same data.

### Step 2 — Isolated Single-Factor Ablations (One Factor at a Time vs `R_v8`)
1. **Source/depth reliability weighting (`d14/16` vs `d18/22e` vs background):** Hold total scalar mass and parent pair mass constant; never dilute exact `<= 22e` rows with noisy game-end background.
2. **Near-best sibling emphasis:** Test upweighting reliable sibling pairs with a child within `<= 4` discs of parent best and gap `<= 6` discs (normalized back to constant parent pair weight; exact or uncertainty-cleared gaps only).
3. **Shrinkage & coordinate rounding:** From unpruned `.raw`/`.counts` (`--parity-min-support -1`), compare `k ∈ {20, 30, 50}` multi-hop vs single-hop, plus stratified coordinate integer-rounding hill-climb passes (reporting sampled/eligible rows, attempted vs retained flips, and quantized regret).
4. **Full-scale 2-fold OOF `stello18_teacher` (`bg25`) auxiliary denoising:** Apply `SP05`'s proven strict 2-fold ply-8 family OOF `stello18_teacher` (`25 %` OOF target on `Background` rows only, exact targets untouched) across `d=12..40` and verify whether denoising persists at `~120–190M` volume.
5. **Residual-gated 64-slot geometry check:** Measure out-of-family residuals on the best `~120–190M` `stello16` model. Re-check isolated `stello17` substitutions (`stello16_cw`, `stello16_cc`) ONLY if high-volume late-midgame residuals justify it; keep `+own_discs` and `+pot_mob` closed (already rejected by the repaired 137-slot quantized audit in `sp05_audit_features.md`).

---

## 3. Gate E8-Linear — One Locked Challenger `B_lin`

1. **Lock once & sealed quality:** Remove each winning change in turn to verify clean attribution, then freeze **one** quantized challenger `B_lin` (exact SHA-256, recipe, panel hashes, and stopping rule). On untouched `sp05_sealed_quality_663.txt` (cold complete exact labels), require lower tie-neutral `d=3` exact regret vs `A` and no material `d=5` or severe-loss regression, plus lower static MAE/RMSE. Report `midgame-exact.txt` (`300` roots), Stage 0 `Split.Test`, and legacy `1.04M` separately after lock.
2. **Model-specific `Split.Mpc` & live directional cut audit:** Run `mpc` and `mpc-end` (`--split mpc`, explicit model hash) and the live directional false-cut / reversal audit on untouched **`MPC_SP05_CONFIRM`** (`28` families) before timed play. Keep shipped MPC tables fixed first; isolate any refit in a crossed weights × tables check.
3. **Speed, parity & WASM:** Verify file/file & file/embedded `8`-worker nulls, interleaved whole-pass `mid-d10/12/14/16`, `deep24`, `handover`, FFO `#40–59`, `endgame-random`/`pass`, `7`-field cross-tier parity (`Portable`/`V3`/`V4`/`WASM ST`/`WASM MT1`), exact solves, and desktop/WASM size, RAM, init, and move time.
4. **Primary match (check duration — ask owner first if `> 24 h`!):** Run `sp05_primary_5500.txt` (`5,500` pairs / `11,000` games, `500 ms/move 1t`, `--workers 8`, `hash-bits=19`, `book=off`, explicit `eval=` files). Require lower two-sided 95 % family-clustered **game-score** bound (`20,000` bootstrap replicates) **`> 50 %`**.
5. **Prearranged check & Edax AVX comparison:** On untouched `sp05_check_587.txt`, run `500 ms 8t` (`--workers 1`), `2,000 ms 1t/8t` (`300`-pair subset), and interleaved `A` & `B_lin` vs `Edax AVX 4.5.7` (`hash-bits=21`) at `500 ms 1t/8t` and `2,000 ms 1t`. Require positive `2 s 1t` confirmation and no material `8t` or external regression. Report `starts-v6.txt` separately for continuity.

---

## 4. Promotion, Verification & Handoff to Phase 3

- Follow Working Rule #1 (mandatory visible chat reporting of finished results + started purpose/start/duration/ETA; explicit approval for any `> 24 h` run; verified hashes before `--resume`).
- **Promote ONLY on a full gate pass:**
  - If `B_lin` passes Gate E8-Linear: update `Stello.Net/Book/stello-eval.bin`, regenerate `positions.txt`/`patterns.txt`/`perft.txt` and `stello-v3-signatures.txt` (with dated header note), freeze `A_lin = B_lin` (`Training data/v8-models/`), and keep `A` (`P5.1`) preserved untouched.
  - Otherwise keep `A_lin = A` (`P5.1`) and revert any rejected temporary flags.
- Verify all `5` C++ presets (`3/3` CTest, `0` warnings, `0` ASan/UBSan), `zmm = 0` across all native binaries, `.NET -c Release -warnaserror` (all `4` test suites), WASM ST/MT `20/20`, and `5/5`-path `105/105` exact signature parity.
- Append `## Phase 2: Track 1 — Linear Evaluation Super-Minimaxing (Gate E8-Linear)` to `Plans/making-stello-8-0-findings.md` with curated `v8_lin_*` reports, update the dated snapshot pointing to [03 - Phase 3 Factorization Machine Evaluation.md](03%20-%20Phase%203%20Factorization%20Machine%20Evaluation.md), commit on `feature/stello-8.0`, run `git fsck --no-dangling`, and ask before pushing.
