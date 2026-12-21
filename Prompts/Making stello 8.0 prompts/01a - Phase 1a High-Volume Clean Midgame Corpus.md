# Stello 8.0 Prompt 01a — Phase 1a: High-Volume Clean Midgame Corpus (`~100–180 h`)

- **Recommended Agent:** Google Antigravity **Orchestrator**. Planner: **Neon** (`High`); executor: **Neon** (`High`).
- **Machine:** the **laptop** (Intel i7-12850HX, `--workers 12`). Phase 1b runs on the Ryzen at the same time.
- **Session Mode:** **Fresh conversation** on the laptop after Prompt [01 - Phase 1 Two-Machine Corpus Setup.md](01%20-%20Phase%201%20Two-Machine%20Corpus%20Setup.md) has passed. Claude Code or the owner can run it on the laptop; the Antigravity planner/executor split below applies if Antigravity runs there.
- **Phase Gate:** **Gate D8a** (`~70–130M` clean `d14/d16` midgame rows in `Training data/v8-corpus/tier1_mid_d14_d16/`, 56-byte `.prov` sidecars, `0/0/0` leaks, `0` exact teacher diffs, SHA-256 shard manifests)

---

## Role & Mission

You are executing **Phase 1a (Dataset 1: High-Volume Clean Midgame Corpus)** of [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md#phase-1-huge-clean-training-corpus-generation-100180-h--140-h). Your mission is to generate **~70–130M** 100 %-provenance `d14/d16` midgame deep rows (relabels + `play-depth 8` self-play + complete sibling groups concentrated in `d=16..42`, especially `d=24..39`) using the frozen corpus engine recorded in `Training data/v8-corpus/corpus_setup.md` (`stello_engine_v7.dll`, or `stello_engine_v7pre.dll` if `v7.0` had not shipped), lifting clean deep volume to `>= 4.8M` rows and `>= 76k` sibling groups per stage at `d=24..39` (generated first) and to at least `A_P51`'s per-stage density (Phase 0 target table) across the rest of `d=16..42`, so all three Stello 8.0 evaluation tracks run apples-to-apples without `SP05`'s `10.7×` midgame volume deficit.

**Do not train models, modify search/eval code, or touch any confirmation reserve panel here.**

---

## 1. Mandatory Onboarding & Pre-Generation Audit

1. Read the newest `Content and state of the Stello project as of YYYY.MM.DD.md`, [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md) (`## Phase 1`, including `### Two-machine setup`), `Training data/v8-corpus/corpus_setup.md` (the setup record, with the target table and the determinism result), and [README.md](README.md).
2. Confirm that `corpus_setup.md` says the two-machine setup passed. Confirm that `Stello.Trainer` is built from the commit it names, and that the corpus DLL staged in `bin/Release/net10.0/` has its SHA-256. Do not stage a newer `clang-release` build.
3. Confirm `Training data/sp05-manifests/manifests_sha256.txt` (`ply8_family_partition.tsv` `0D985289...`), `Training data/sp05-bin-v7/`, and `SP05`'s `17.43M` clean deep directories (`sp05-clean-r`, `sp05-s2-c1`, `sp05-s2-c2`) match the manifests copied from the Ryzen, and check free disk space on `C:` (`>= 40 GB` free).
4. Use `--shard 1..10` for `s01..s10` and `--exact-timeout-s 0`. The Ryzen's Phase 1b uses `--shard 21..29`.
5. Inspect `Stello.Net/tools/Stello.Trainer/` (`GenerateA1Command.cs`, `Provenance.cs`, `LabeledData.cs`) to confirm exact flags for:
   - Lockstep 56-byte `.prov` sidecar output (`--prov` / default enabled) and `ply8_family_partition.tsv` holdout D4 scrubbing (`TRAIN_CORE` + `VAL_EARLY_STOP` only).
   - Zero book / `starts-v6.txt` seeding (`0` match-start seeds), deterministic keyed `SplitMix64Rng` per shard, and `--skip-existing-dirs` against prior clean shards (`sp05-clean-r`, `sp05-s2-c1`, `sp05-s2-c2`, plus earlier `v8-corpus` shards).

---

## 2. Step-by-Step Execution (`> 24 h` Explicit Owner Approval First!)

### Step 1 — Micro-Shard Calibration (`< 15 min`, Autonomous)
- Run a quick `bench-gen` + tiny real calibration shard (e.g., `~50k` rows into a scratch path, then delete scratch) on idle CPU to measure **exact rows/hour, sibling-groups/hour, bytes/row (including `.prov` sidecars), peak RAM, and CPU utilization** on the laptop with the corpus engine and `--workers 12`.
- Compare the measured rate with the plan's planning figure (`~0.73M` rows/h measured in `SP05`). Size the campaign from the Phase 0 target table — rows still missing per stage, `d=24..39` first — not from a fixed row total, and report the resulting hours.
- Compute the exact shard plan for `Training data/v8-corpus/tier1_mid_d14_d16/` (`s01..s10`, targeting `~12–18 h` per resumable shard, `~70–130M` total rows, `~6–11 GB` disk):
  - **Midgame `d14/d16` relabels (`relabel-a1 --test-per-discs 0`):** Heavily weighted across `d=16..42` (especially `d=24..39`), exact `<= 21e` at `d=43..58`.
  - **Keyed `play-depth 8` self-play & sibling groups (`selfplay-a1`):** `0.05` random / `0.15` alternative exploration, complete `d14 / <= 20e` sibling groups, distinct deterministic seed per shard (`s01..s10`).

### Step 2 — Mandatory `> 24 h` Owner Approval Gate
- Because the full Phase 1a campaign takes **`~100–180 hours` (`> 24 h`)**, **STOP and present a crisp numbered schedule** (exact shard names `s01..s10`, row/sibling targets per shard, measured duration per shard, total duration, and total disk projection) and wait for explicit owner approval before launching `s01`. **Never start a `> 24 h` campaign silently by splitting it into `< 24 h` pieces.**

### Step 3 — Serial Resumable Execution (`s01 → s02 → …`, `d=24..39` stages first)
- Once approved, run shards **strictly one at a time** on an otherwise idle laptop (no concurrent builds, matches, or GPU loads):
  - After **each** shard completes:
    1. Immediately run `verify-split-v6 --check-mpc on --strict on` against Stage 0 + `ply8_family_partition.tsv` confirming `inventoried == checked` and **`0/0/0` leaks** across `Split.Test`, `Split.Mpc`, and all `SP05`/`SP06`/`05b`/`TEST_SEALED` reserves. Stop immediately if any leak or count mismatch occurs!
    2. Record shard row counts, disc histogram, file bytes, actual elapsed time, and SHA-256 hashes in `Training data/v8-corpus/tier1_mid_d14_d16/p1a_runlog.md`.
  - In **every final visible waiting reply** (Working Rule #1), report:
    - `Finished: <shard> (<actual duration>) — <rows, siblings, GB, verify-split-v6 0/0/0 leaks>`
    - `Started: <next shard> | Purpose: ... | Start time: <HH:MM> | Estimated duration: <~Xh Ym> | Estimated end: <HH:MM>`

### Step 4 — Phase 1a Manifest Freeze (laptop), Transfer & Teacher Audit (Ryzen) (`Gate D8a`)
On the laptop:
1. Run `verify-split-v6 --check-mpc on --strict on` over the entire `Training data/v8-corpus/tier1_mid_d14_d16/` tree (`0/0/0` leaks, `inventoried == checked`).
2. Write `Training data/v8-corpus/tier1_mid_d14_d16/manifest_sha256.txt`, the per-stage `StageLedger` CSV/summary, and finish `p1a_runlog.md`.
3. Copy the whole `tier1_mid_d14_d16/` folder to the same path on the Ryzen (external disk or network share).

On the Ryzen (the Stello agent there):
4. Verify the copy against `manifest_sha256.txt` and re-run `verify-split-v6 --check-mpc on --strict on` over it.
5. Run `crosscheck-a1 --audit-stored on` on a stratified sample across `s01..s10` (exact `<= 21e` + midgame `d=16..42` + siblings) against cold `Edax AVX 4.5.7` & `Egaroucid 7.8.4`. Save curated report to `Plans/benchmark-results/v8_p1a_crosscheck.md`. Require **`0` exact discrepancies** and clean heuristic MAE / tie-neutral sibling rank.

---

## 3. End-of-Phase Handoff (`Gate D8a`, on the Ryzen)

The laptop side does not commit. The Ryzen agent does the following after Step 4:

1. Confirm zero code/engine changes (`git diff --stat -- Stello.Cpp Stello.Net` empty) and confirm `Training data/` is untouched by git (`git status` shows only `Plans/` & dated snapshot).
2. Append `## Phase 1a: High-Volume Clean Midgame Corpus (Dataset 1)` to `Plans/making-stello-8-0-findings.md`, built from `p1a_runlog.md` and `corpus_setup.md` (machine, corpus engine SHA-256, determinism result), with shard table, per-stage deep row & sibling-group counts (`d=12..58`), leak audit (`0/0/0`), teacher cross-check link (`v8_p1a_crosscheck.md`), disk usage, and manifest SHA-256.
3. Update the dated project snapshot (`git mv` if date changed): Gate D8a passed, and Phase 1b's Step 4 (`Gate D8`) can run once its own shards are done.
4. Commit cleanly on `feature/stello-8.0` (`--author="cjp-dev <cjp230364@gmail.com>"` + the running agent's own `Co-Authored-By` trailer, see [README.md](README.md) §3A), run `git fsck --no-dangling`, and ask before pushing.
