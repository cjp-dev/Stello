# Stello 8.0 Prompt 01b — Phase 1b: Deeper `d18 / 22e / pd10` Clean Corpus (`~140 h`)

- **Recommended Agent:** Google Antigravity **Orchestrator**. Planner: **Neon** (`High`); executor: **Neon** (`High`).
- **Session Mode:** **Fresh conversation** after Prompt `01a` on `feature/stello-8.0`.
- **Phase Gate:** **Gate D8b / Gate D8** (`~30–40M` deeper `d18/22e/pd10` clean rows in `Training data/v8-corpus/tier2_deep_d18_22e_pd10/`, combined `~120–190M` clean corpus `0/0/0` leaks, `0` exact teacher diffs, verified `--dedup best` ingestion, locked `v8_corpus_manifest.json`)

---

## Role & Mission

You are executing **Phase 1b (Dataset 2: Deeper `d18 / 22e` Exact / `pd10` Clean Corpus)** of [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md#phase-1-huge-clean-training-corpus-generation-100180-h--140-h). Your mission is to generate **~30–40M** deeper 100 %-provenance rows (`d18` midgame relabels where `empties - 9 >= 18`, complete cold exact `22e` + bounded sampled `23e` solves with `0` timeout censorship bias, `play-depth 10` self-play trajectories, and deeper `d16/22e` complete sibling groups) using frozen `v7.0` `clang-release` (`stello_engine_v7.dll`), then freeze the combined `~120–190M` Stello 8.0 clean corpus manifest shared by Phases 2, 3, and 4.

**Do not fit models, modify search/eval code, or open a confirmation panel.** Use the [corpus contract](../../Plans/making-stello-8-0-plan.md#corpus-contract-for-both-campaigns) including explicit `--data`, `--out`, `--eval`, `--hash-bits 19`, `--family-manifest`, `--write-prov on`, relabel `--test-per-discs 0 --write-old off` and self-play `--book-seeds off`. Set every depth and cap explicitly; the defaults are too low. Namespace shards and seeds across both tiers. For new boards, list the Phase 1a directory in `--skip-existing-dirs`; for deliberate label upgrades, leave it out.

---

## 1. Mandatory Onboarding & Pre-Generation Audit

1. Read the newest `Content and state of the Stello project as of YYYY.MM.DD.md`, [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md) (`## Phase 1`), `Plans/making-stello-8-0-findings.md` (`Phase 0` & `Phase 1a`), and [README.md](README.md).
2. Stage `Stello.Cpp/build/clang-release/stello_engine.dll` (matching frozen `stello_engine_v7.dll` SHA-256) into `Stello.Trainer`'s `bin/Release/net10.0/` and verify its SHA-256.
3. Verify `Training data/sp05-manifests/manifests_sha256.txt`, `Training data/v8-corpus/tier1_mid_d14_d16/manifest_sha256.txt` (`Gate D8a` intact), and free space on `C:` (`>= 40 GB` free).

---

## 2. Step-by-Step Execution (`> 24 h` Explicit Owner Approval First!)

### Step 1 — Micro-Shard Calibration (`< 20 min`, Autonomous)
- Run a small calibration shard measuring gross and usable yield, p95 solve latency at `22e` and `23e`, timeouts, bytes/row (including `.prov`) and peak RAM for:
  - `d18` requests at `D=14..37`, capped at `d17/16/15/14` for `D=38/39/40/41`. Record actual achieved depth.
  - Cold exact `22e` (`D=42`) and a separate pre-sampled `23e` (`D=41`, `--exact-empties 23`) set. Retry censored IDs to completion. No bounds, substitutions or unresolved exact rows at D8.
  - Keyed `play-depth 10` self-play trajectories (`0.05` random / `0.15` alternative, `0` book/`starts-v6` seeding) with `d16 / 22e` complete sibling groups.
- Set depth-specific quotas and order by evaluation share × fraction of **these** quotas still missing. Separate deliberate label upgrades from new boards. Check capacity and disk headroom.
- Plan `Training data/v8-corpus/tier2_deep_d18_22e_pd10/` (e.g. batches `d01..d09`, trainer files `-sNN`, `~14–18 h` per batch, `~30–40M` gross rows, `~2.5–3.5 GB` disk).

### Step 2 — Mandatory `> 24 h` Owner Approval Gate
- **STOP** and present the full calibrated `~140 h` campaign as a numbered schedule (batch names, composition, estimated duration per batch, total time and disk). Wait for explicit owner approval before `d01`. Never bypass approval by subdivision.

### Step 3 — Serial Resumable Execution (Approved Batches)
- Once approved, run shards **strictly one at a time** on idle CPU:
  - After **each** shard completes:
    1. Run the contract's manifest-aware verifier per flat directory plus overlap, label and completeness checks. Require `inventoried == checked > 0` and zero violations on new shards. Stop on any discrepancy.
    2. Log censored IDs, raw vs effective counts, achieved depths, bytes, time, configuration and hashes. Verify before resume; stop for a revised estimate if capacity or cost invalidates approval.
  - Follow Working Rule #1 in **every final visible waiting reply** (exact `Finished:` result + `Started:` purpose / start time / estimated duration / estimated local end time).

### Step 4 — Combined Corpus Audit and Final Manifest (`Gate D8`)
1. Reconcile the full contract against every SP05 and new tier directory plus `sp05-bin-v7` (`--check-bin on`). Include independent cross-directory D4 checks, separate any accounted pre-ply-8 rows and verify approved depth quotas.
2. Save stratified stored-label reports for both splits to `Plans/benchmark-results/v8_p1b_crosscheck.md`. Verify `0/N` exact differences against both external engines, including `22e`, `23e` and sampled exact children; verify heuristic coverage and rank separately.
3. Dry-run **all** stages with P8 tooling. Verify `--dedup best` scalar upgrades, whole sibling-group deduplication separately, effective ID/target lists and masses. Do not infer coverage from one stage or raw row totals.
4. Freeze `Training data/v8-corpus/v8_corpus_manifest.json` and `manifest_sha256.txt` per the contract, including ordered files, selection, hashes and layouts (`17 B` background, `24 B` label/child, `4 B` sibling group header, `56 B` sidecar per row/child). Keep restricted data local.

---

## 3. End-of-Phase Handoff (`Gate D8`)

1. Confirm zero code/engine changes (`git diff --stat -- Stello.Cpp Stello.Net` empty) and no git-ignored data staged.
2. Append `## Phase 1b & Combined Clean Corpus (Gate D8)` to `Plans/making-stello-8-0-findings.md` with shard table, combined `~120–190M` per-stage `StageLedger` (comparing clean vs legacy `A_P51` density across `d=12..58`), `0/0/0` leak audit, `v8_p1b_crosscheck.md` link, and `v8_corpus_manifest.json` SHA-256.
3. Update the dated project snapshot (`git mv` if date changed) pointing to [02 - Phase 2 Linear Evaluation Super-Minimaxing.md](02%20-%20Phase%202%20Linear%20Evaluation%20Super-Minimaxing.md) as next.
4. Commit cleanly on `feature/stello-8.0` (`--author="cjp-dev <cjp230364@gmail.com>"` + the running agent's own `Co-Authored-By` trailer, see [README.md](README.md) §3A), run `git fsck --no-dangling`, and ask before pushing.
