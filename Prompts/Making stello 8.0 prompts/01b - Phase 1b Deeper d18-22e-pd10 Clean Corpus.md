# Stello 8.0 Prompt 01b — Phase 1b: Deeper `d18 / 22e / pd10` Clean Corpus (`~140 h`)

- **Recommended Agent:** Google Antigravity **Orchestrator**. Planner: **Neon** (`High`); executor: **Neon** (`High`).
- **Machine:** the **Ryzen** (Ryzen 7 7800X3D, `--workers 8`), at the same time as Phase 1a on the laptop.
- **Session Mode:** **Fresh conversation** after Prompt [01 - Phase 1 Two-Machine Corpus Setup.md](01%20-%20Phase%201%20Two-Machine%20Corpus%20Setup.md) has passed **and** the Stello 7.0 book build has finished. Step 4 (`Gate D8`) also waits for Gate D8a.
- **Phase Gate:** **Gate D8b / Gate D8** (`~30–40M` deeper `d18/22e/pd10` clean rows in `Training data/v8-corpus/tier2_deep_d18_22e_pd10/`, combined `~120–190M` clean corpus `0/0/0` leaks, `0` exact teacher diffs, verified `--dedup best` ingestion, locked `v8_corpus_manifest.json`)

---

## Role & Mission

You are executing **Phase 1b (Dataset 2: Deeper `d18 / 22e` Exact / `pd10` Clean Corpus)** of [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md#phase-1-huge-clean-training-corpus-generation-100180-h--140-h). Your mission is to generate **~30–40M** deeper 100 %-provenance rows (`d18` midgame relabels where `empties - 9 >= 18`, complete cold exact `22e` + bounded sampled `23e` solves with `0` timeout censorship bias, `play-depth 10` self-play trajectories, and deeper `d16/22e` complete sibling groups) using the frozen corpus engine recorded in `Training data/v8-corpus/corpus_setup.md` (`stello_engine_v7.dll`, or `stello_engine_v7pre.dll` if `v7.0` had not shipped), then freeze the combined `~120–190M` Stello 8.0 clean corpus manifest shared by Phases 2, 3, and 4.

**Do not train final models, modify search/eval code, or touch any confirmation reserve panel here.**

---

## 1. Mandatory Onboarding & Pre-Generation Audit

1. Read the newest `Content and state of the Stello project as of YYYY.MM.DD.md`, [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md) (`## Phase 1`), `Training data/v8-corpus/corpus_setup.md`, and [README.md](README.md). Phase 1a is still running on the laptop; its results arrive at Step 4.
2. Confirm that `corpus_setup.md` says the two-machine setup passed. Stage the corpus DLL it names into `Stello.Trainer`'s `bin/Release/net10.0/` (built from the commit it names) and verify its SHA-256. Do not stage a newer `clang-release` build.
3. Verify `Training data/sp05-manifests/manifests_sha256.txt` and free space on `C:` (`>= 40 GB` free).
4. Use `--shard 21..29` for `d01..d09` with this campaign's own `--seed` (both recorded in `corpus_setup.md`), `--exact-timeout-s 0`, and `--skip-existing-dirs` over `sp05-clean-r`, `sp05-s2-c1`, `sp05-s2-c2` and earlier `tier2` shards. The laptop's Phase 1a uses `--shard 1..10`.

---

## 2. Step-by-Step Execution (`> 24 h` Explicit Owner Approval First!)

### Step 1 — Micro-Shard Calibration (`< 20 min`, Autonomous)
- Run a small calibration shard (into scratch, then delete scratch) measuring **exact rows/hour, p95 solve latency at `22e` and `23e`, timeout rate (`0`: run with `--exact-timeout-s 0`, because a time limit would make which rows are censored depend on CPU speed), bytes/row (including `.prov`), and peak RAM** for:
  - `d18` midgame relabels (`d=14..37`, respecting the `empties - 9` cap; `d16/d15/d14` at `d=38..41`).
  - Complete cold exact `22e` (`d=42`) and bounded sampled `23e` (`d=41`) solves (recording any censored/hard outliers visibly — never filtering out hard boards).
  - Keyed `play-depth 10` self-play trajectories (`0.05` random / `0.15` alternative, `0` book/`starts-v6` seeding) with `d16 / 22e` complete sibling groups.
- Build the exact shard plan for `Training data/v8-corpus/tier2_deep_d18_22e_pd10/` (`d01..d09`, targeting `~14–18 h` per resumable shard, `~30–40M` total rows, `~2.5–3.5 GB` disk).

### Step 2 — Mandatory `> 24 h` Owner Approval Gate
- Because Phase 1b takes **`~140 hours` (`> 24 h`)**, **STOP and present the exact numbered schedule** (`d01..d09`, composition, measured duration per shard, total duration, and disk projection) and wait for explicit owner approval before launching `d01`. **Never bypass the `> 24 h` approval rule.**

### Step 3 — Serial Resumable Execution (`d01 → ... → d09`)
- Once approved, run shards **strictly one at a time** on an otherwise idle Ryzen:
  - After **each** shard completes:
    1. Immediately run `verify-split-v6 --check-mpc on --strict on` (`inventoried == checked`, **`0/0/0` leaks** against `Split.Test`, `Split.Mpc`, and all reserve families). Stop immediately on any discrepancy!
    2. Check timeout/censored count (`0` silent drops) and record shard counts, disc histogram, bytes, elapsed time, and SHA-256 hashes.
  - Follow Working Rule #1 in **every final visible waiting reply** (exact `Finished:` result + `Started:` purpose / start time / estimated duration / estimated local end time).

### Step 4 — Combined Corpus Audit, `--dedup best` Smoke Check & Final Manifest (`Gate D8`)
Start this step only after Gate D8a: Dataset 1 copied from the laptop, verified against its manifest, cross-checked, and logged by Prompt `01a`'s handoff.

1. Run `verify-split-v6 --check-mpc on --strict on` over the **entire** `~120–190M` combined clean deep corpus (`sp05-clean-r`, `sp05-s2-c1`, `sp05-s2-c2`, `v8-corpus/tier1_mid_d14_d16`, `v8-corpus/tier2_deep_d18_22e_pd10`) + `sp05-bin-v7` confirming **`0/0/0` leaks** and `inventoried == checked`.
2. Run `crosscheck-a1 --audit-stored on` on a stratified sample across `d01..d09` (covering `d18`, exact `22e`/`23e`, `pd10` roots, and `d16/22e` siblings) against cold `Edax AVX 4.5.7` & `Egaroucid 7.8.4`. Save curated report to `Plans/benchmark-results/v8_p1b_crosscheck.md` (`0` exact discrepancies required).
3. Run a fast 1-stage (`d=32` or `d=42`) `Stello.Trainer` multi-dir `--dedup best` ingestion dry-run verifying that deeper `d18/22e` records cleanly supersede shallower `d14/16` labels on any overlapping boards without double-counting and that `StageLedger` prints exact per-source/per-stage effective counts. Then report the Dataset 1 / Dataset 2 board overlap per stage. If the deduplicated count at `d=24..39` falls short of the Phase 0 target table, ask the owner whether to run a top-up shard.
4. Freeze `Training data/v8-corpus/v8_corpus_manifest.json` and `Training data/v8-corpus/manifest_sha256.txt` recording all clean paths, exact row/sibling counts, per-stage totals, and SHA-256 hashes for Phases 2, 3, and 4.

---

## 3. End-of-Phase Handoff (`Gate D8`)

1. Confirm zero code/engine changes (`git diff --stat -- Stello.Cpp Stello.Net` empty) and no git-ignored data staged.
2. Append `## Phase 1b & Combined Clean Corpus (Gate D8)` to `Plans/making-stello-8-0-findings.md` with shard table, combined `~120–190M` per-stage `StageLedger` (comparing clean vs legacy `A_P51` density across `d=12..58`), `0/0/0` leak audit, `v8_p1b_crosscheck.md` link, and `v8_corpus_manifest.json` SHA-256.
3. Update the dated project snapshot (`git mv` if date changed) pointing to [02 - Phase 2 Linear Evaluation Super-Minimaxing.md](02%20-%20Phase%202%20Linear%20Evaluation%20Super-Minimaxing.md) as next.
4. Commit cleanly on `feature/stello-8.0` (`--author="cjp-dev <cjp230364@gmail.com>"` + the running agent's own `Co-Authored-By` trailer, see [README.md](README.md) §3A), run `git fsck --no-dangling`, and ask before pushing.
