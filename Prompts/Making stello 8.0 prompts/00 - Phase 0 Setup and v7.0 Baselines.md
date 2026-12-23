# Stello 8.0 Prompt 00 — Phase 0: Branch Setup, `v7.0` Reference Freeze, & Baselines

- **Recommended Agent:** **Neon** (`Medium` effort)
- **Session Mode:** **Fresh conversation (start a new agent)**
- **Branch:** Create `feature/stello-8.0` from `main` (`v7.0`)
- **Phase Gate:** **Gate P8** (clean branch, `stello-v7` wired & tested, `v7.0-ref/` + `microbench` + WASM + eval baselines recorded, manifests & RTX 4080 verified, exact-solving share measured before the freeze, exposure table + time-odds curve recorded, external baseline copied from the `v7.0` release, snapshot updated & committed)

---

## Role & Mission

You are executing **Phase 0: Setup and `v7.0` Baselines** of [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md). Before generating the clean training corpora or testing any new evaluator, establish a reproducible `v7.0` (`7.0.0` / `70000`) control binary (`engine=stello-v7`), confirm every build and test suite is green on `feature/stello-8.0`, verify all 20 locked manifest hashes and RTX 4080 CUDA availability, create `Plans/making-stello-8-0-findings.md`, capture complete baseline timings and evaluation diagnostics under `Plans/benchmark-results/v7.0-ref/`, and make two measurements the later phases depend on: where the search calls the evaluator, and what a slower evaluator costs in strength. How far the FM and NNUE engines are from `v7.0` is taken from its release matches.

---

## 1. Mandatory Onboarding Reads (Read First)

1. Find and read the newest `Content and state of the Stello project as of YYYY.MM.DD.md` in the repository root.
2. Read [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md) — focus on `## Context`, `## Decisions`, `## Working Rules`, `## Phase 0: Setup and v7.0 Baselines`, and `## Verification Summary`, plus [README.md](README.md).
3. Review how `stello-v6` and `v6.0-ref/` were frozen in [making-stello-7-0-findings.md](../../Plans/making-stello-7-0-findings.md) (`Phase 0`) and inspect:
   - `Stello.Net/tools/Stello.Benchmark/MatchCommands.cs`
   - `Stello.Net/tools/Stello.Benchmark/BenchSearcher.cs`
   - `Stello.Net/tools/Stello.Benchmark/StelloLibraryMatchPlayer.cs`
   - `Stello.Net/Egaroucid.Engine.Tests/StelloLibraryMatchTests.cs`
   - `Stello.Net/Egaroucid.Engine.Tests/MatchAdapterTests.cs` (tests of the external match engines)
4. Read Part A0 of `Prompts/Making stello 7.0 prompts/07 - Phase 7 Final Matches, Docs and v7.0 Release.md` (rules for the `edax-fm`, `kuroobi` and `neural-reversi` adapters) and the Phase 7 match results in `Plans/making-stello-7-0-findings.md`.

---

## 2. Exact Execution Checklist

### Step A — Branch & Pre-Change Verification (`main` → `feature/stello-8.0`)
0. **Prerequisites:** confirm Gate LP7 and the 7.0 release. Record hash sizes by workload, `H_play` for native matches, actual page allocations and any fallback per worker. Reproduce Phase 7 conditions; the match summary's separate probe is not proof. Confirm the resolved ISA leak remains fixed on the release artifacts. Stop if these prerequisites are missing.
1. Confirm `main` is clean and at released `v7.0` (`7.0.0` / `70000`). Create branch `feature/stello-8.0` from `main`.
2. Build and test the unmodified `7.0.0` codebase across:
   - All `5` C++ presets (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized`): `0` warnings, `5/5` CTest targets, `stello-cpp version` → `7.0.0 (70000)`, `0` ASan/UBSan findings.
   - Require `stello_isa_checker`, `stello_isa_containment`, the shipped `windows-ffi` DLL/map audit and **`zmm = 0`**.
   - `dotnet build Stello.Net/Stello.Net.slnx -c Release -warnaserror -p:StelloWasmThreads=required` (`0` warnings, `0` errors) + all `4` test projects (`Stello.Engine.Tests`, `Egaroucid.Engine.Tests` incl. `14/14` `Sp05AuditTests`, `Stello.Net.Tests`, `Stello.Ggs.Tests`).
   - `node --test Stello.Cpp/tests/wasm/engine.test.mjs Stello.Cpp/tests/wasm/engine-mt.test.mjs` (`20/20`).
   - `Stello.BookTool verify Stello.Net/Book/opening-book.txt Stello.Net/Book/opening-book.bin` (`0` warnings/errors).

### Step A2 — Would a Faster Solver Pay for Itself? (Before the Freeze, About `15–30 min`)
Phase 1 spends `~240–320 h` on data, part of it on exact solving. This step decides whether to speed up the solver first. After the freeze it is too late.
1. First do Step C's input and capacity checks. Stage and hash the unmodified release `clang-release` DLL in the trainer. On an idle CPU run `Stello.Trainer bench-gen --data <sp05-bin-v7> --hash-bits 19` for both campaigns with their actual worker count:
   - Phase 1a: `--mid-depth 14` and `--mid-depth 16`, `--exact-empties 21`;
   - Phase 1b: `--mid-depth 18`, `--exact-empties 22`, and a small separate run with `--exact-empties 23` for `d=41`.
   - Choose `--discs` to cover every stage range in the plan, and `--per-discs` so that each run lasts a few minutes. `bench-gen` reads training rows only for timing and writes nothing.
2. Use provisional counts per stage, counting sibling **children**, and estimate self-play, strict labeling, I/O and audit costs separately. Report hours and a range for the exact-label share `E` of total campaign wall time.
3. Use the `1t`, `32 MiB` equal-hash FFO comparison only as context for plausible speed-ups `s`. It does not measure a gain for the `20–23e` generation workload. Show sensitivity to the assumed speed-up and costs.
4. Saving = `E × (1 − 1/s)`. Record `E`, `s`, the saving in percent and hours, and the decision in the findings (created in Step D).
   - **About `20 %` or more (`~48–64 h`): STOP and ask the owner** whether to do a short solver phase first (Phases 1 and 4A of [making-stello-9-0-plan.md](../../Plans/making-stello-9-0-plan.md)). If yes, restart P8 after that release with its own tag, alias, version and baselines. Do not redefine `stello-v7`.
   - **Below that:** go on to Step B.

### Step B — Freeze `stello_engine_v7.dll` & Wire `engine=stello-v7`
1. Copy `Stello.Cpp/build/clang-release/stello_engine.dll` to git-ignored `Stello.Cpp/ref/stello_engine_v7.dll` and record its exact byte size and `SHA-256` (`Get-FileHash -Algorithm SHA256`). Also verify `Stello.Net/Book/stello-eval.bin` (`6840E3C0...`, `9,154,938` B) and preserve it as immutable Control `A`.
2. Add `stello-v7` resolution across `MatchCommands.cs`, `BenchSearcher.cs`, and `StelloLibraryMatchPlayer.cs` cleanly mirroring `stello-v6` (`Stello.Cpp/ref/stello_engine_v7.dll`, checking `stello_version() == 70000`, `AbiVersion == 3`, and clean `IDisposable` teardown).
3. Test side-by-side load/search/teardown and `std-level=1,5,10` in `StelloLibraryMatchTests.cs`. Bind levels `1,5` to the preserved v7 file for the managed gap. Do not assume timed frozen references accept `eval=`. Re-run `.NET -warnaserror` + all 4 test projects.

4. **Confirm the external match engines from Stello 7.0 Phase 7** (`engine=edax-fm`, `engine=kuroobi`, `engine=neural-reversi`): run their adapter tests and check the recorded binary and weight SHA-256. If one is missing, build it now by the rules in that prompt's Part A0; ask the owner before downloading weights. Their weights are for matches only: never a teacher, starting weights, or a filter for training rows.

### Step C — Verify Manifests, Clean SP05 Assets, Disk Headroom, & RTX 4080
1. Verify all 20 SHA-256 hashes in `Training data/sp05-manifests/manifests_sha256.txt` against on-disk files (`ply8_family_partition.tsv`, `panels_manifest.json`, `val_dev_*`, `sp05_*`, `sp06_reserve_*`, `05b_reserve_*`). Stop and report immediately if any reserve file is missing or altered.
2. Confirm `Training data/sp05-bin-v7/` (`21.51 GB`) and `SP05`'s `17.43M` clean deep rows (`sp05-clean-r`, `sp05-s2-c1`, `sp05-s2-c2`) are intact and verify free space on `C:` (`>= 50 GB` required).
3. Probe Python / PyTorch / CUDA version, RTX 4080 VRAM/idle status, and total RAM (read-only check; do not install unapproved runtime dependencies in `Stello.Cpp`).
4. Record raw and effective per-disc training boards and complete sibling parents (`D=12..58`, by child disc count) for SP05 and comparable legacy counts where recoverable. Separate estimates, validation, overlapping smoothing windows and actual retained IDs. Check available supply and peak space, not just the `50 GB` floor.

### Step D — Create `Plans/making-stello-8-0-findings.md` & Record `v7.0-ref/` Baselines
1. Initialize `Plans/making-stello-8-0-findings.md` with:
   - Header (`feature/stello-8.0`, branched from `v7.0`, Ryzen 7 7800X3D + RTX 4080, verified external versions `Edax 4.7`, `Edax AVX 4.5.7`, `Egaroucid 7.8.4`, `stello_engine_v7.dll` SHA-256, `stello-eval.bin` SHA-256, verified manifest ledger, RTX 4080 probe, disk headroom).
   - Section `## Phase 0: Setup & v7.0 Reference Baselines`.
2. Stage `clang-release\stello_engine.dll` into `Stello.Benchmark` and `Stello.Trainer` `bin/Release/net10.0/`, verify CPU idle, and record under `Plans/benchmark-results/v7.0-ref/`:
   - `stello-cpp microbench` (`v4`, `v3`, `portable`), `mid-bench` (`d10`, `d12`, `d14`, `d16`, `d16-8t`, `d16-16t`, `handover-d12`), `deep24` (`d16/18/20/22` `1t`/`8t` + `hold36`), `ffo-40-49` & `ffo-50-59` (`1t/8t/15t/16t`), `endgame-random-14-24`, warmed WASM ST/MT (`mid-d10/d12`, `ffo-40-44` + raw/gzip/brotli sizes, cold init ms, peak RAM).
   - `v7.0` `A_P51` evaluation baseline on `VAL_DEV` (`val_dev_exact_1000.sib`, `val_dev_mid_600.sib`), `midgame-exact.txt`, and `100 ms 1t` `A/A` file/file & file/embedded nulls (`sp05_pilot_500.txt`, `50` pairs).
   - Follow Working Rule #1 (visible finished/started reporting for any background run).

### Step E — Exposure Table, Time-Odds Curve & External Baseline
Estimate each run first and follow Working Rule #1. Use exposed development panels only.
1. **Exposure table:** the plan's `81.9 %` at `d=24..39` counts nodes by the *searched root*; the evaluator is called deeper. In an isolated diagnostic build (a compile-time switch, reverted afterwards), count evaluation calls by disc count and by role: leaf, move ordering, ProbCut static value, endgame ordering.
   - Play at least `100` complete games from `val_dev_play_200.txt` at `500 ms 1t`, and a smaller set at `2,000 ms 1t`.
   - First prove that the diagnostic build searches the same nodes as the frozen engine at fixed depth.
   - Save `Plans/benchmark-results/v8_p0_eval_exposure.md` with shares by **evaluated board**, timed probe distortion and separate `2 s` results. Use the `500 ms` shares for scheduling.
2. **Time-odds curve:** `stello-v7` at `time-ms=500` vs itself at `250`, `125` and `62` (`200` pairs each on `sp05_pilot_500.txt`, `1t`), plus `2,000` vs `500`. Save `v8_p0_time_odds.md` with family intervals. This measures clock sensitivity, not a direct conversion from slowdown to Elo.
3. **External baseline:** copy the `v7.0` release results into `v8_p0_external_baseline.md`; Level `1/5/10` only for supported opponents, not neural-reversi.
   - The level results vs Kuroobi and Edax FM (fixed depth, no selective search) are the closest measure of the evaluation gap. State clearly that the timed results also include search speed.
   - Only if a result is missing because its adapter was not ready, play it now with the same settings, after an estimate. Never a gate.

---

### Step F — Prove the gates before spending data or reserves

Complete **Phase 0 item 7** of the plan. Rehearse the [corpus contract](../../Plans/making-stello-8-0-plan.md#corpus-contract-for-both-campaigns), full-ID parity, family analysis and sealed-label recipe on synthetic/development inputs. Implement missing tooling now, including the capped MPC row/sidecar alignment check above `500,000` rows. Separate `MPC_EXPOSED` fit/audit families; never use confirmation families to test the harness. Record the exposure ledger and agree the [decision sheet](../../Plans/making-stello-8-0-plan.md#common-promotion-protocol) with the owner, including numeric materiality limits, the browser regression schedule, size definition and smaller-web margin. No P8 pass without these.

## 3. Guardrails & End-of-Phase Handoff (`Gate P8`)

- **Bounded scope:** Do NOT start Phase 1 corpus generation or modify any evaluator yet.
- Before finishing:
  1. Revert the diagnostic build switch, then re-verify all `5` C++ presets, `zmm = 0`, `.NET -c Release -warnaserror` (all `4` test suites), WASM ST/MT `20/20`, `StelloLibraryMatchTests` (`stello-v7`), and the external engine adapter tests.
  2. Complete `## Phase 0` in `Plans/making-stello-8-0-findings.md`.
  3. Update the dated project snapshot (`git mv` if the date changed) pointing to [01a - Phase 1a High-Volume Clean Midgame Corpus.md](01a%20-%20Phase%201a%20High-Volume%20Clean%20Midgame%20Corpus.md) as next.
  4. Commit cleanly on `feature/stello-8.0` (`--author="cjp-dev <cjp230364@gmail.com>"` + the running agent's own `Co-Authored-By` trailer, see [README.md](README.md) §3A), run `git fsck --no-dangling`, and ask the user whether to push `feature/stello-8.0`.
