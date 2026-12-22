# Stello 8.0 Prompt 01a — Phase 1a: High-Volume Clean Midgame Corpus (`~100–180 h`)

- **Recommended Agent:** Google Antigravity **Orchestrator**. Planner: **Neon** (`High`); executor: **Neon** (`High`).
- **Session Mode:** **Fresh conversation** after Prompt `00` on `feature/stello-8.0`.
- **Phase Gate:** **Gate D8a** (`~70–130M` clean `d14/d16` midgame rows in `Training data/v8-corpus/tier1_mid_d14_d16/`, 56-byte `.prov` sidecars, `0/0/0` leaks, `0` exact teacher diffs, SHA-256 shard manifests)

---

## Role & Mission

You are executing **Phase 1a (Dataset 1: High-Volume Clean Midgame Corpus)** of [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md#phase-1-huge-clean-training-corpus-generation-100180-h--140-h). Your mission is to generate **~70–130M** 100 %-provenance `d14/d16` midgame deep rows (relabels + `play-depth 8` self-play + complete sibling groups concentrated in `d=16..42`, stages ordered by the Phase 0 exposure table) using the frozen `v7.0` `clang-release` engine (`stello_engine_v7.dll`), lifting clean deep volume to `>= 4.8M` rows and `>= 76k` sibling groups per stage at `d=24..39` and to at least `A_P51`'s per-stage density (Phase 0 target table) across the rest of `d=16..42`, so all three Stello 8.0 evaluation tracks run apples-to-apples without `SP05`'s `10.7×` midgame volume deficit.

**Do not train models, modify search/eval code, or touch any confirmation reserve panel here.**

---

## 1. Mandatory Onboarding & Pre-Generation Audit

1. Read the newest `Content and state of the Stello project as of YYYY.MM.DD.md`, [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md) (`## Phase 1`), `Plans/making-stello-8-0-findings.md` (`Phase 0`, including the target table with evaluation shares), and [README.md](README.md).
2. Stage `Stello.Cpp/build/clang-release/stello_engine.dll` (matching frozen `Stello.Cpp/ref/stello_engine_v7.dll` SHA-256) into `Stello.Trainer`'s `bin/Release/net10.0/` and verify its SHA-256.
3. Confirm `Training data/sp05-manifests/manifests_sha256.txt` (`ply8_family_partition.tsv` `0D985289...`), `Training data/sp05-bin-v7/`, and `SP05`'s `17.43M` clean deep directories (`sp05-clean-r`, `sp05-s2-c1`, `sp05-s2-c2`) are intact, and check free disk space on `C:` (`>= 50 GB` free).
4. Inspect `Stello.Net/tools/Stello.Trainer/` (`GenerateA1Command.cs`, `Provenance.cs`, `LabeledData.cs`) to confirm exact flags for:
   - Lockstep 56-byte `.prov` sidecar output (`--prov` / default enabled) and `ply8_family_partition.tsv` holdout D4 scrubbing (`TRAIN_CORE` + `VAL_EARLY_STOP` only).
   - Zero book / `starts-v6.txt` seeding (`0` match-start seeds), deterministic keyed `SplitMix64Rng` per shard, and `--skip-existing-dirs` against prior clean shards (`sp05-clean-r`, `sp05-s2-c1`, `sp05-s2-c2`, plus earlier `v8-corpus` shards).

---

## 2. Step-by-Step Execution (`> 24 h` Explicit Owner Approval First!)

### Step 1 — Micro-Shard Calibration (`< 15 min`, Autonomous)
- Run a quick `bench-gen` + tiny real calibration shard (e.g., `~50k` rows into a scratch path, then delete scratch) on idle CPU to measure **exact rows/hour, sibling-groups/hour, bytes/row (including `.prov` sidecars), peak RAM, and CPU utilization** on this machine with `v7.0` `clang-release`.
- Compare the measured rate with the plan's planning figure (`~0.73M` rows/h measured in `SP05`). Size the campaign from the Phase 0 target table — rows still missing per stage — not from a fixed row total, and report the resulting hours.
- **Order the stages by *share of evaluation calls × share of target rows still missing*, highest first.** The earlier "`d=24..39` first" came from counting searched roots, not evaluations; keep it only if this ranking gives it. If `d >= 40` ranks high, take its rows from the lowest-ranked stages: total rows and hours do not grow. Show the ranking in the schedule you present to the owner.
- Compute the exact shard plan for `Training data/v8-corpus/tier1_mid_d14_d16/` (`s01..s10`, targeting `~12–18 h` per resumable shard, `~70–130M` total rows, `~6–11 GB` disk):
  - **Midgame `d14/d16` relabels (`relabel-a1 --test-per-discs 0`):** Weighted by the ranking above across `d=16..42`, exact `<= 21e` at `d=43..58`.
  - **Keyed `play-depth 8` self-play & sibling groups (`selfplay-a1`):** `0.05` random / `0.15` alternative exploration, complete `d14 / <= 20e` sibling groups, distinct deterministic seed per shard (`s01..s10`).

### Step 2 — Mandatory `> 24 h` Owner Approval Gate
- Because the full Phase 1a campaign takes **`~100–180 hours` (`> 24 h`)**, **STOP and present a crisp numbered schedule** (exact shard names `s01..s10`, row/sibling targets per shard, measured duration per shard, total duration, and total disk projection) and wait for explicit owner approval before launching `s01`. **Never start a `> 24 h` campaign silently by splitting it into `< 24 h` pieces.**

### Step 3 — Serial Resumable Execution (`s01 → s02 → …`, highest-ranked stages first)
- Once approved, run shards **strictly one at a time** on idle CPU (no concurrent builds, matches, or GPU loads):
  - After **each** shard completes:
    1. Immediately run `verify-split-v6 --check-mpc on --strict on` against Stage 0 + `ply8_family_partition.tsv` confirming `inventoried == checked` and **`0/0/0` leaks** across `Split.Test`, `Split.Mpc`, and all `SP05`/`SP06`/`05b`/`TEST_SEALED` reserves. Stop immediately if any leak or count mismatch occurs!
    2. Record shard row counts, disc histogram, file bytes, actual elapsed time, and SHA-256 hashes.
  - In **every final visible waiting reply** (Working Rule #1), report:
    - `Finished: <shard> (<actual duration>) — <rows, siblings, GB, verify-split-v6 0/0/0 leaks>`
    - `Started: <next shard> | Purpose: ... | Start time: <HH:MM> | Estimated duration: <~Xh Ym> | Estimated end: <HH:MM>`

### Step 4 — Phase 1a Independent Teacher Audit & Manifest Freeze (`Gate D8a`)
1. Run `verify-split-v6 --check-mpc on --strict on` over the entire `Training data/v8-corpus/tier1_mid_d14_d16/` tree (`0/0/0` leaks, `inventoried == checked`).
2. Run `crosscheck-a1 --audit-stored on` on a stratified sample across `s01..s10` (exact `<= 21e` + midgame `d=16..42` + siblings) against cold `Edax AVX 4.5.7` & `Egaroucid 7.8.4`. Save curated report to `Plans/benchmark-results/v8_p1a_crosscheck.md`. Require **`0` exact discrepancies** and clean heuristic MAE / tie-neutral sibling rank.
3. Write `Training data/v8-corpus/tier1_mid_d14_d16/manifest_sha256.txt` and per-stage `StageLedger` CSV/summary.

---

## 3. End-of-Phase Handoff (`Gate D8a`)

1. Confirm zero code/engine changes (`git diff --stat -- Stello.Cpp Stello.Net` empty) and confirm `Training data/` is untouched by git (`git status` shows only `Plans/` & dated snapshot).
2. Append `## Phase 1a: High-Volume Clean Midgame Corpus (Dataset 1)` to `Plans/making-stello-8-0-findings.md` with shard table, per-stage deep row & sibling-group counts (`d=12..58`) beside the evaluation shares and targets, leak audit (`0/0/0`), teacher cross-check link (`v8_p1a_crosscheck.md`), disk usage, and manifest SHA-256.
3. Update the dated project snapshot (`git mv` if date changed) pointing to [01b - Phase 1b Deeper d18-22e-pd10 Clean Corpus.md](01b%20-%20Phase%201b%20Deeper%20d18-22e-pd10%20Clean%20Corpus.md) as next.
4. Commit cleanly on `feature/stello-8.0` (`--author="cjp-dev <cjp230364@gmail.com>"` + the running agent's own `Co-Authored-By` trailer, see [README.md](README.md) §3A), run `git fsck --no-dangling`, and ask before pushing.
