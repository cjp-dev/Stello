# Stello 8.0 Prompt 00b — Phase 0b: Measurement Tools, Rehearsals & Decision Sheet

- **Recommended Agent:** **Neon** (`High` effort)
- **Session Mode:** **Fresh conversation** after Prompt `00a` on `feature/stello-8.0`.
- **Phase Gate:** **Gate P8** (reserve inventory, MPC row alignment fixed and tested, sealed-label recipe, corpus and family-analysis dry runs with negative tests, owner-agreed decision sheet, snapshot updated & committed). This prompt closes Phase 0.

---

## Role & Mission

You are executing **Phase 0 item 7** of [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md#phase-0-setup-and-v70-baselines). Prompt `00a` froze `v7.0` and recorded its baselines. Before about `300 h` of data generation and three one-time reserve openings, build the missing audit and analysis tools, rehearse them on synthetic and development inputs, and agree every pass limit with the owner.

**Do not start Phase 1 generation, change the engine, search or evaluator, or score any candidate on a confirmation reserve.** Work belongs in `Stello.Net/tools/` and its tests.

---

## 1. Mandatory Onboarding Reads

1. Read the newest `Content and state of the Stello project as of YYYY.MM.DD.md` in the repository root, `Plans/making-stello-8-0-findings.md` (`Phase 0a`), and [README.md](README.md).
2. Read the plan's [common promotion protocol](../../Plans/making-stello-8-0-plan.md#common-promotion-protocol), Phase 0 item 7, the [corpus contract](../../Plans/making-stello-8-0-plan.md#corpus-contract-for-both-campaigns) and the three phase gates. Read the [plan review](../../Plans/making-stello-8-0-plan-review.md) for the reasons.
3. Inspect in `Stello.Net/tools/Stello.Trainer/`: `TrainingData.cs`, `MpcCommand.cs`, `ConvertCommand.cs`, `TrainCommand.cs`, `Provenance.cs`; in `Stello.Net/tools/Stello.Benchmark/`: `MatchCommands.cs`, `QualityCommands.cs`; and `Sp05AuditTests`. List what exists and what is missing before writing code.

---

## 2. Execution Checklist

### Step A — Reserve Inventory
Join every reserve start to its original ply-8 key and role. Check hashes, disjointness, duplicate or missing families, and any use since the split, including the 7.0 book work. Check identities only: never score a model on a reserve or print its labels. Stop and report on a missing file, an overlap or unclear provenance. Never regenerate a reserve silently.

### Step B — MPC Row Alignment
1. Write the failing test first: alternating roles on `1,000,000` rows, above the `500,000` cap. `LoadMpcPositions` pairs a sampled board with the wrong provenance row there.
2. Fix it by pairing records before sampling or by using the same source indices. Check role membership against an independent join.
3. Build disjoint `MPC_EXPOSED` fit and audit views. A missing role is an error, not zero risk.
4. Confirm from the real per-`D` row counts that earlier results were below the cap (expected: about `0.2M` rows per `D`). Report it at once if any was above.

### Step C — Sealed Scoring Recipe
On development families, fix the continuation, stages, static target, exact solver, coverage and cost for the three `*_sealed_quality_663.txt` panels, and a separate recipe for `TEST_SEALED`. Record actual board, side, empties and family, and require every legal move solved.

### Step D — Corpus and Analysis Dry Runs
1. Rehearse the corpus contract on a tiny two-shard set: inventory, whole-group selection, interruption and resume, D4 duplicates across directories, retained board and parent counts per `D`, and the manifest writer.
2. Rehearse the family bootstrap (paired, by ply-8 family) and the full `105`-ID, seven-field parity check.
3. Negative tests that **must fail**: missing files, censored labels, transposed duplicates, misaligned sidecars, incomplete colour pairs.
4. Confirm the plan's supply estimate from the real files: distinct training source boards per `D` in `sp05-bin-v7`, after removing duplicates.

### Step E — Measure Noise, Then Agree the Decision Sheet
1. Measure the noise of each quality metric on development controls (`A` against itself and against SP05's `s2_c2_supm1_k30mh` on `VAL_DEV`), and the pair spread at `500 ms` and `2 s` from existing match reports.
2. Draft the [decision sheet](../../Plans/making-stello-8-0-plan.md#common-promotion-protocol): one row per check with unit, direction, noise and proposed limit. The primary proves strength. Every other check is a **guardrail** that rejects only a clear regression. For each limit, state how often an equally strong and a `+7` Elo challenger would be rejected by chance.
3. Include `d=3`/`d=5` regret, severe losses, static MAE and RMSE, `2 s 1t` (proposal: estimate at least `49%`), `8t`, each Edax AVX condition, MPC risk, the browser regression schedule, runtime, RAM and startup, the size definition and the smaller-web margin (proposal: `1` percentage point).
4. **Ask the owner** to agree the sheet, a few questions at a time, each with your recommendation. An unset limit is not a pass.

---

## 3. Guardrails & End-of-Phase Handoff (`Gate P8`)

1. Verify `.NET -c Release -warnaserror` and all `4` test projects. `git diff --stat -- Stello.Cpp Stello.Net/Stello.Engine Stello.Net/Book` must be empty for this prompt.
2. Complete `## Phase 0b` in `Plans/making-stello-8-0-findings.md`: tool list with commands, dry-run and negative-test results, reserve ledger, supply table and the agreed decision sheet. State that Gate P8 is closed, or what is still open.
3. Update the dated project snapshot (`git mv` if the date changed) pointing to [01a - Phase 1a High-Volume Clean Midgame Corpus.md](01a%20-%20Phase%201a%20High-Volume%20Clean%20Midgame%20Corpus.md) as next.
4. Commit cleanly on `feature/stello-8.0` (`--author="cjp-dev <cjp230364@gmail.com>"` + the running agent's own `Co-Authored-By` trailer, see [README.md](README.md) §3A), run `git fsck --no-dangling`, and ask the user before pushing.
