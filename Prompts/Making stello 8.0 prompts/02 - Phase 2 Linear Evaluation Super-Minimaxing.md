# Stello 8.0 Prompt 02 — Phase 2: Evaluation Track 1 (Linear Super-Minimaxing)

- **Recommended Agent:** Google Antigravity **Orchestrator**. Planner: **Neon** (`Extra High`); executor: **Neon** (`High`).
- **Session Mode:** **Fresh conversation** after Prompt `01b` (`Gate D8`) on `feature/stello-8.0`.
- **Phase Gate:** **Gate E8-Linear** — sealed exact regret & static MAE/RMSE guardrails, live `MPC_SP05_CONFIRM` risk audit, fresh family-separated `sp05_primary_5500.txt` (`500 ms 1t`, lower 95 % family CI `> 50 %`), `sp05_check_587.txt` (`2 s` / `8t` / interleaved `Edax AVX 4.5.7`), and full cross-platform verification.

---

## Role & Mission

Execute [Phase 2](../../Plans/making-stello-8-0-plan.md#phase-2-evaluation-track-1--super-minimaxing-of-linear-pattern-evaluation) after both campaigns clear D8. Test whether `stello16 + Format v4 2D mobility` beats incumbent **`A`** (`P5.1`, `6840E3C0...`) on frozen search. SP05's volume gap is measured; its contribution to playing strength is a hypothesis.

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
- Follow the plan's explicit `R_v8` recipe. Set `--set stello16 --stages 60 --data <sp05-bin-v7>` and `--max-per-discs` to cover all intended slices (default `2M`); record smoothing, actual `W3_clean6` settings, ordered sources, prefixes, weights and scales. Reconcile retained IDs, labels and mass with D8. Parent normalization does not by itself match total pair mass.
- On development data compare matched nested 1a volumes, then upgrades on identical boards/parents vs added 1b coverage. Compare full `R_v8` vs `A` and SP05's `s2_c2_supm1_k30mh` using `VAL_DEV_EXACT d=1/2/3/5`, `VAL_DEV_MID d=1/2/3` and `val_dev_play_200.txt` at `500 ms 1t`. Use explicit `--regret-sib` or `--only-exact on --mid-exact`; no implicit Test. Stop fits only on `VAL_EARLY_STOP`.
- Report raw metrics and the plan's horizon-aligned exposure diagnostics. Archive effective rows, labels, transforms, source weights, complete groups and pair mass for FM/NNUE controls even if `A` stays.

### Step 2 — Isolated Single-Factor Ablations (One Factor at a Time vs `R_v8`)
1. **Source/depth reliability weighting (`d14/16` vs `d18/22e` vs background), first:** the new corpus reverses the deep/background ratio that `W3_clean6` was tuned on, so its settings may no longer fit. Hold total scalar mass and parent pair mass constant; never dilute exact `<= 22e` rows with noisy game-end background.
2. **Near-best sibling emphasis:** Test upweighting reliable sibling pairs with a child within `<= 4` discs of parent best and gap `<= 6` discs (normalized back to constant parent pair weight; exact or uncertainty-cleared gaps only).
3. **Shrinkage & coordinate rounding:** From unpruned `.raw`/`.counts` (`--parity-min-support -1`), compare `k ∈ {20, 30, 50}` multi-hop vs single-hop, plus stratified coordinate integer-rounding hill-climb passes (reporting sampled/eligible rows, attempted vs retained flips, and quantized regret).
4. **Full-scale 2-fold OOF `stello18_teacher` (`bg25`) auxiliary denoising:** Apply `SP05`'s strict 2-fold ply-8 family OOF `stello18_teacher` (`25 %` OOF target on `Background` rows only, exact targets untouched) across `d=12..40` and test whether it helps at `~120–190M` volume.
5. **Residual-gated 64-slot geometry check:** Measure out-of-family residuals on the best `~120–190M` `stello16` model. Re-check isolated `stello17` substitutions (`stello16_cw`, `stello16_cc`) ONLY if high-volume late-midgame residuals justify it; keep `+own_discs` and `+pot_mob` closed (already rejected by the repaired 137-slot quantized audit in `sp05_audit_features.md`).

---

## 3. Gate E8-Linear — One Locked Challenger `B_lin`

Follow the [common promotion protocol](../../Plans/making-stello-8-0-plan.md#common-promotion-protocol), including P8 limits, campaign approval, family bootstrap and separate adjusted intervals. If nothing qualifies, keep `A` and do not open reserves.

1. **Before lock:** remove each winning change in turn. Calibrate `mpc` and `mpc-end` on the exposed-only views (`--split mpc --family-manifest <partition> --allowed-roles MPC_EXPOSED --model <file>`). Cross any refit with the weights on development data. Verify `8`-worker nulls, interleaved whole passes, full seven-field parity, exact solves and platform budgets. A novel geometry must pass managed/native round-trip and fallback tests.
2. **Lock once:** freeze `B_lin`, build, effective evaluation and tables, recipe, panel hashes and stopping rule. Generate sealed truth from `sp05_sealed_quality_663.txt` starts per P8. Report tie-neutral `d=3` and `d=5` regret, severe losses and static MAE and RMSE vs `A`. Each is a guardrail: no clear regression. Defer historical Test reports to `04b`.
3. **Audit only:** `MPC_SP05_CONFIRM` (`28` families) is for the locked live directional false-cut/reversal check. No fitting. Include the predeclared real-browser regression check in the check schedule.
4. **Primary:** `sp05_primary_5500.txt` (`5,500` pairs / `11,000` games, `500 ms/move 1t`, `--workers 8`, `H_play`, `book=off`, two compatible `engine=stello` sides with explicit `eval=` files). Require lower two-sided 95% family **game-score** bound **`> 50%`**.
5. **Prearranged check & Edax AVX comparison:** On untouched `sp05_check_587.txt`, run `500 ms 8t` (`--workers 1`), `2,000 ms 1t` (all `587` pairs), `2,000 ms 8t` (`300`-pair subset), and interleaved `A` & `B_lin` vs `Edax AVX 4.5.7` (`hash-bits=21`) at `500 ms 1t/8t` and `2,000 ms 1t`. All are guardrails: no clear regression. Report `starts-v6.txt` separately for continuity.

---

## 4. Promotion, Verification & Handoff to Phase 3

- Follow Working Rule #1 (mandatory visible chat reporting of finished results + started purpose/start/duration/ETA; explicit approval for any `> 24 h` run; verified hashes before `--resume`).
- **Promote ONLY on a full gate pass:**
  - If `B_lin` passes Gate E8-Linear: update `Stello.Net/Book/stello-eval.bin`, regenerate `positions.txt`/`patterns.txt`/`perft.txt` and `stello-v3-signatures.txt` (with dated header note), freeze `A_lin = B_lin` (`Training data/v8-models/`), and keep `A` (`P5.1`) preserved untouched.
  - Otherwise keep `A_lin = A` (`P5.1`) and revert any rejected temporary flags. Preserve the locked offline scorer and hashes for the final record.
- Verify all `5` C++ presets (`5/5` CTest, `0` warnings, `0` ASan/UBSan), `zmm = 0` across all native binaries, `.NET -c Release -warnaserror` (all `4` test suites), WASM ST/MT `20/20`, and `5/5`-path `105/105` exact signature parity.
- Append `## Phase 2: Track 1 — Linear Evaluation Super-Minimaxing (Gate E8-Linear)` to `Plans/making-stello-8-0-findings.md` with curated `v8_lin_*` reports, update the dated snapshot pointing to [03 - Phase 3 Factorization Machine Evaluation.md](03%20-%20Phase%203%20Factorization%20Machine%20Evaluation.md), commit on `feature/stello-8.0`, run `git fsck --no-dangling`, and ask before pushing.
