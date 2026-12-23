# Stello 8.0 Prompt 01a — Phase 1a: High-Volume Clean Midgame Corpus (`~100–180 h`)

- **Recommended Agent:** Google Antigravity **Orchestrator**. Planner: **Neon** (`High`); executor: **Neon** (`High`).
- **Session Mode:** **Fresh conversation** after Prompt `00b` (`Gate P8`) on `feature/stello-8.0`.
- **Phase Gate:** **Gate D8a** (`~70–130M` clean `d14/d16` midgame rows in `Training data/v8-corpus/tier1_mid_d14_d16/`, 56-byte `.prov` sidecars, `0/0/0` leaks, `0` exact teacher diffs, SHA-256 shard manifests)

---

## Role & Mission

Execute **Phase 1a** under the plan's [corpus contract](../../Plans/making-stello-8-0-plan.md#corpus-contract-for-both-campaigns) using the frozen `v7.0` `clang-release` engine. `~70–130M` is a gross estimate. Including clean SP05, target `>= 4.8M` distinct deep training boards and `>= 76k` complete sibling parents per `D=24..39` (group by child disc count), plus the approved P8 density elsewhere in `D=16..42`. Check coverage, not model performance.

**Do not train models, modify search/eval code, or touch any confirmation reserve panel here.**

---

## 1. Mandatory Onboarding & Pre-Generation Audit

1. Read the newest `Content and state of the Stello project as of YYYY.MM.DD.md`, [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md) (`## Phase 1`), `Plans/making-stello-8-0-findings.md` (`Phase 0a` and `0b`, including the target table with evaluation shares and the supply table), and [README.md](README.md).
2. Stage `Stello.Cpp/build/clang-release/stello_engine.dll` (matching frozen `Stello.Cpp/ref/stello_engine_v7.dll` SHA-256) into `Stello.Trainer`'s `bin/Release/net10.0/` and verify its SHA-256.
3. Confirm `Training data/sp05-manifests/manifests_sha256.txt` (`ply8_family_partition.tsv` `0D985289...`), `Training data/sp05-bin-v7/`, and `SP05`'s `17.43M` clean deep directories (`sp05-clean-r`, `sp05-s2-c1`, `sp05-s2-c2`) are intact, and check free disk space on `C:` (`>= 50 GB` free).
4. Pass the contract's explicit `--data`, `--out`, `--eval`, `--hash-bits 19`, `--family-manifest` and `--write-prov on`. Keep early-stop rows out of training. Relabel with `--test-per-discs 0 --write-old off`; `--skip-existing-dirs` is comma-separated and only covers `new` relabel files. Self-play uses `--book-seeds off` and unique keyed seeds. Apply the additional D4 exclusions and whole-group checks to every source.
5. **Set every depth and cap explicitly**, as the contract lists. The defaults are for older, smaller campaigns (`--play-depth 6`, `--sib-depth 12`, `--sib-exact-empties 18`, `--train-per-discs 150000`, `--roots-per-discs 45000`, `--sibs-per-discs 3500`). Number self-play shards from `1`, in order, and pass `--dedup-existing-max-discs 58`.

---

## 2. Step-by-Step Execution (`> 24 h` Explicit Owner Approval First!)

### Step 1 — Micro-Shard Calibration (`< 15 min`, Autonomous)
- Use `bench-gen --data <sp05-bin-v7> --hash-bits 19` and a small real calibration shard. Measure gross throughput vs SP05's `~0.73M` rows/h, net new boards and complete groups/hour, bytes, RAM and solve tails per source/stage.
- **Order by evaluation share × missing fraction**, including sibling deficits. Ranking changes order, not floors. The core alone needs about `69.6M` additional distinct boards at the quoted densities. Including the rest of `D=16..42`, expect about `125M` distinct boards and **`170 h` or more**. Relabels alone cannot reach the floor at `D=16..18`, so self-play must supply part of it. Check source capacity and present shortfalls, cost and any needed changes to the owner before scheduling.
- Plan `Training data/v8-corpus/tier1_mid_d14_d16/` (`s01..s10` illustrative, `~12–18 h` per resumable shard, `~6–11 GB` disk):
  - **Relabels:** request `d14/d16` across `D=12..42`, accounting for the `e - 9` cap (`d13` at `D=42`), exact `<= 21e` at `D=43..58`.
  - **Keyed `play-depth 8` self-play & sibling groups (`selfplay-a1`):** `0.05` random / `0.15` alternative exploration, complete `d14 / <= 20e` sibling groups, distinct deterministic seed per shard.

### Step 2 — Mandatory `> 24 h` Owner Approval Gate
- **STOP** and present the full calibrated `~100–180 h` campaign as a numbered schedule (shard names, board/group targets, estimated duration per shard, total time and disk). Wait for explicit owner approval before `s01`. Never bypass approval by subdivision.

### Step 3 — Serial Resumable Execution (`s01 → s02 → …`, highest-ranked stages first)
- Once approved, run shards **strictly one at a time** on idle CPU (no concurrent builds, matches, or GPU loads):
  - After **each** shard completes:
    1. Run the full manifest-aware verifier and independent overlap, integrity and stored-label checks from the corpus contract **per flat directory**. Require `inventoried == checked > 0` on new shards and zero violations. Stop on missing inputs, leaks or invalid labels.
    2. Record raw and retained counts by disc count, bytes, elapsed time, configuration and SHA-256 hashes. Verify them before resume. Stop and re-estimate if the approved schedule is no longer feasible.
  - In **every final visible waiting reply** (Working Rule #1), report:
    - `Finished: <shard> (<actual duration>) — <rows, siblings, GB, verify-split-v6 0/0/0 leaks>`
    - `Started: <next shard> | Purpose: ... | Start time: <HH:MM> | Estimated duration: <~Xh Ym> | Estimated end: <HH:MM>`

### Step 4 — Phase 1a Independent Teacher Audit & Manifest Freeze (`Gate D8a`)
1. Reconcile every expected shard and SP05 tier, with the additional cross-directory D4 board and whole-parent checks. Require all approved density floors on **retained training** data.
2. Save stratified `crosscheck-a1 --audit-stored on` results to `Plans/benchmark-results/v8_p1a_crosscheck.md` (train and validation separately, both external engines). Check exact scores including sampled sibling children, `0/N` with actual coverage, heuristic MAE and tie-aware rank.
3. Write `Training data/v8-corpus/tier1_mid_d14_d16/manifest_sha256.txt` and the per-disc inventory vs targets using P8's audit tooling.

---

## 3. End-of-Phase Handoff (`Gate D8a`)

1. Confirm zero code/engine changes (`git diff --stat -- Stello.Cpp Stello.Net` empty) and confirm `Training data/` is untouched by git (`git status` shows only `Plans/` & dated snapshot).
2. Append `## Phase 1a: High-Volume Clean Midgame Corpus (Dataset 1)` to `Plans/making-stello-8-0-findings.md` with shard table, per-stage deep row & sibling-group counts (`d=12..58`) beside the evaluation shares and targets, leak audit (`0/0/0`), teacher cross-check link (`v8_p1a_crosscheck.md`), disk usage, and manifest SHA-256.
3. Update the dated project snapshot (`git mv` if date changed) pointing to [01b - Phase 1b Deeper d18-22e-pd10 Clean Corpus.md](01b%20-%20Phase%201b%20Deeper%20d18-22e-pd10%20Clean%20Corpus.md) as next.
4. Commit cleanly on `feature/stello-8.0` (`--author="cjp-dev <cjp230364@gmail.com>"` + the running agent's own `Co-Authored-By` trailer, see [README.md](README.md) §3A), run `git fsck --no-dangling`, and ask before pushing.
