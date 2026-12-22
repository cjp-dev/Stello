# Stello 8.0 Prompt 00 — Phase 0: Branch Setup, `v7.0` Reference Freeze, & Baselines

- **Recommended Agent:** **Neon** (`Medium` effort)
- **Session Mode:** **Fresh conversation (start a new agent)**
- **Branch:** Create `feature/stello-8.0` from `main` (`v7.0`)
- **Phase Gate:** **Gate P8** (clean branch, `stello-v7` wired & tested, `v7.0-ref/` + `microbench` + WASM + eval baselines recorded, manifests & RTX 4080 verified, exposure table + time-odds curve + Kuroobi / neural-reversi diagnostics recorded, snapshot updated & committed)

---

## Role & Mission

You are executing **Phase 0: Setup and `v7.0` Baselines** of [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md). Before generating the clean training corpora or testing any new evaluator, establish a reproducible `v7.0` (`7.0.0` / `70000`) control binary (`engine=stello-v7`), confirm every build and test suite is green on `feature/stello-8.0`, verify all 20 locked manifest hashes and RTX 4080 CUDA availability, create `Plans/making-stello-8-0-findings.md`, capture complete baseline timings and evaluation diagnostics under `Plans/benchmark-results/v7.0-ref/`, and make three measurements the later phases depend on: where the search calls the evaluator, what a slower evaluator costs in strength, and how far two strong NNUE engines are from `v7.0`.

---

## 1. Mandatory Onboarding Reads (Read First)

1. Find and read the newest `Content and state of the Stello project as of YYYY.MM.DD.md` in the repository root.
2. Read [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md) — focus on `## Context`, `## Decisions`, `## Working Rules`, `## Phase 0: Setup and v7.0 Baselines`, and `## Verification Summary`, plus [README.md](README.md).
3. Review how `stello-v6` and `v6.0-ref/` were frozen in [making-stello-7-0-findings.md](../../Plans/making-stello-7-0-findings.md) (`Phase 0`) and inspect:
   - `Stello.Net/tools/Stello.Benchmark/MatchCommands.cs`
   - `Stello.Net/tools/Stello.Benchmark/BenchSearcher.cs`
   - `Stello.Net/tools/Stello.Benchmark/StelloLibraryMatchPlayer.cs`
   - `Stello.Net/Egaroucid.Engine.Tests/StelloLibraryMatchTests.cs`
   - `Stello.Net/tools/Stello.Benchmark/EdaxMatchPlayer.cs` and `Stello.Net/Egaroucid.Engine.Tests/MatchAdapterTests.cs` (pattern for the new GTP adapter)
4. For the GTP adapter, read `kuroobi-main/docs/cli.md` (`kuroobi-gtp`), `kuroobi-main/crates/gtp/src/main.rs`, and `neural-reversi-main/crates/cli/src/gtp.rs`. Both folders are git-ignored local copies.

---

## 2. Exact Execution Checklist

### Step A — Branch & Pre-Change Verification (`main` → `feature/stello-8.0`)
0. **Prerequisite:** confirm that the AVX-512 DLL blocker ("Open blocker", 2026-12-21, in `Plans/making-stello-7-0-findings.md`: `stello_engine.dll` crashes with `0xC000001D` on CPUs without AVX-512) is fixed in the released `v7.0`. If not, **stop and ask the owner** before freezing anything.
1. Confirm `main` is clean and at released `v7.0` (`7.0.0` / `70000`). Create branch `feature/stello-8.0` from `main`.
2. Build and test the unmodified `7.0.0` codebase across:
   - All `5` C++ presets (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized`): `0` warnings, `3/3` CTest targets, `stello-cpp version` → `7.0.0 (70000)`, `0` ASan/UBSan findings.
   - `llvm-objdump -d` **`zmm = 0`** across all native binaries (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `windows-ffi`).
   - `dotnet build Stello.Net/Stello.Net.slnx -c Release -warnaserror -p:StelloWasmThreads=required` (`0` warnings, `0` errors) + all `4` test projects (`Stello.Engine.Tests`, `Egaroucid.Engine.Tests` incl. `14/14` `Sp05AuditTests`, `Stello.Net.Tests`, `Stello.Ggs.Tests`).
   - `node --test Stello.Cpp/tests/wasm/engine.test.mjs Stello.Cpp/tests/wasm/engine-mt.test.mjs` (`20/20`).
   - `Stello.BookTool verify Stello.Net/Book/opening-book.txt Stello.Net/Book/opening-book.bin` (`0` warnings/errors).

### Step B — Freeze `stello_engine_v7.dll` & Wire `engine=stello-v7`
1. Copy `Stello.Cpp/build/clang-release/stello_engine.dll` to git-ignored `Stello.Cpp/ref/stello_engine_v7.dll` and record its exact byte size and `SHA-256` (`Get-FileHash -Algorithm SHA256`). Also verify `Stello.Net/Book/stello-eval.bin` (`6840E3C0...`, `9,154,938` B) and preserve it as immutable Control `A`.
2. Add `stello-v7` resolution across `MatchCommands.cs`, `BenchSearcher.cs`, and `StelloLibraryMatchPlayer.cs` cleanly mirroring `stello-v6` (`Stello.Cpp/ref/stello_engine_v7.dll`, checking `stello_version() == 70000`, `AbiVersion == 3`, and clean `IDisposable` teardown).
3. Add unit tests in `Stello.Net/Egaroucid.Engine.Tests/StelloLibraryMatchTests.cs` verifying `stello-v7` loads, searches, and tears down cleanly side-by-side with `stello` and `stello-v6`. Re-run `.NET -warnaserror` + all 4 test projects.

4. **Add `engine=kuroobi` and `engine=neural-reversi`** (match-only) through **one shared GTP adapter**, with tests:
   - Map `game-s` to `time_settings <seconds> 0 0` for both. Map `time-ms` for Kuroobi only (`--time-ms`) and reject it for neural-reversi, whose GTP clock takes whole seconds.
   - Always pass Kuroobi's `--solve-empties` (it otherwise equals the depth), and map `depth` and `selective=off` to its `-l` and `--no-mpc`. Books off for both.
   - Test board sync, passes, illegal or missing replies, time use, teardown, and missing or wrong weight files.
   - Build both engines from the local source on Windows (neural-reversi pins a nightly Rust toolchain in `rust-toolchain.toml`); ask the owner before downloading weights (`htz/kuroobi-weights`; neural-reversi embeds the file names in `crates/eval-weights/src/lib.rs`). Record commits, build flags, and binary and weight SHA-256.
   - Their weights are for matches only: never a teacher, starting weights, or a filter for training rows.

### Step C — Verify Manifests, Clean SP05 Assets, Disk Headroom, & RTX 4080
1. Verify all 20 SHA-256 hashes in `Training data/sp05-manifests/manifests_sha256.txt` against on-disk files (`ply8_family_partition.tsv`, `panels_manifest.json`, `val_dev_*`, `sp05_*`, `sp06_reserve_*`, `05b_reserve_*`). Stop and report immediately if any reserve file is missing or altered.
2. Confirm `Training data/sp05-bin-v7/` (`21.51 GB`) and `SP05`'s `17.43M` clean deep rows (`sp05-clean-r`, `sp05-s2-c1`, `sp05-s2-c2`) are intact and verify free space on `C:` (`>= 50 GB` required).
3. Probe Python / PyTorch / CUDA version, RTX 4080 VRAM/idle status, and total RAM (read-only check; do not install unapproved runtime dependencies in `Stello.Cpp`).
4. Record the per-stage deep-row and complete-sibling-group counts (`StageLedger`, `d=12..58`) of `A_P51`'s legacy training data and of the clean `SP05` corpus in the findings. This is Phase 1a's target table: Step E adds the evaluation share per stage, which decides the order in which Phase 1a fills the missing rows.

### Step D — Create `Plans/making-stello-8-0-findings.md` & Record `v7.0-ref/` Baselines
1. Initialize `Plans/making-stello-8-0-findings.md` with:
   - Header (`feature/stello-8.0`, branched from `v7.0`, Ryzen 7 7800X3D + RTX 4080, verified external versions `Edax 4.7`, `Edax AVX 4.5.7`, `Egaroucid 7.8.4`, `stello_engine_v7.dll` SHA-256, `stello-eval.bin` SHA-256, verified manifest ledger, RTX 4080 probe, disk headroom).
   - Section `## Phase 0: Setup & v7.0 Reference Baselines`.
2. Stage `clang-release\stello_engine.dll` into `Stello.Benchmark` and `Stello.Trainer` `bin/Release/net10.0/`, verify CPU idle, and record under `Plans/benchmark-results/v7.0-ref/`:
   - `stello-cpp microbench` (`v4`, `v3`, `portable`), `mid-bench` (`d10`, `d12`, `d14`, `d16`, `d16-8t`, `d16-16t`, `handover-d12`), `deep24` (`d16/18/20/22` `1t`/`8t` + `hold36`), `ffo-40-49` & `ffo-50-59` (`1t/8t/15t/16t`), `endgame-random-14-24`, warmed WASM ST/MT (`mid-d10/d12`, `ffo-40-44` + raw/gzip/brotli sizes, cold init ms, peak RAM).
   - `v7.0` `A_P51` evaluation baseline on `VAL_DEV` (`val_dev_exact_1000.sib`, `val_dev_mid_600.sib`), `midgame-exact.txt`, and `100 ms 1t` `A/A` file/file & file/embedded nulls (`sp05_pilot_500.txt`, `50` pairs).
   - Follow Working Rule #1 (visible finished/started reporting for any background run).

### Step E — Exposure Table, Time-Odds Curve & External Diagnostics
Estimate each run first and follow Working Rule #1. Use exposed development panels only.
1. **Exposure table:** the plan's `81.9 %` at `d=24..39` counts nodes by the *searched root*; the evaluator is called deeper. In an isolated diagnostic build (a compile-time switch, reverted afterwards), count evaluation calls by disc count and by role: leaf, move ordering, ProbCut static value, endgame ordering.
   - Play at least `100` complete games from `val_dev_play_200.txt` at `500 ms 1t`, and a smaller set at `2,000 ms 1t`.
   - First prove that the diagnostic build searches the same nodes as the frozen engine at fixed depth.
   - Save `Plans/benchmark-results/v8_p0_eval_exposure.md` and add the evaluation share per disc count to the Phase 1a target table.
2. **Time-odds curve:** `stello-v7` at `time-ms=500` vs itself at `250`, `125` and `62` (`200` pairs each on `sp05_pilot_500.txt`, `1t`), plus `2,000` vs `500`. Save `v8_p0_time_odds.md` with Elo and 95 % interval per point: the strength an evaluator must win back if it makes the engine `2×`, `4×` or `8×` slower.
3. **External diagnostics** on `sp05_pilot_500.txt` (never a gate):
   - First measure each external engine's speed with `1` worker and with the planned number; every process loads its own weights (Kuroobi about `1.5 GB`). Lower `--workers` if the speed drops or RAM is short.
   - Fixed depth, `200` pairs: `engine=stello,depth=8,selective=off` vs Kuroobi `-l 8 --solve-empties 16 --no-mpc`. Use the current `engine=stello` (identical to `stello-v7` at this point), because frozen engines accept no search switches. neural-reversi cannot turn ProbCut off, so it is skipped here.
   - Clock, `100` pairs each: `game-s=60`, `1t`, vs Kuroobi and vs neural-reversi.
   - Save `v8_p0_external_nnue.md`. State clearly that search differences affect both results.

---

## 3. Guardrails & End-of-Phase Handoff (`Gate P8`)

- **Bounded scope:** Do NOT start Phase 1 corpus generation or modify any evaluator yet.
- Before finishing:
  1. Revert the diagnostic build switch, then re-verify all `5` C++ presets, `zmm = 0`, `.NET -c Release -warnaserror` (all `4` test suites), WASM ST/MT `20/20`, `StelloLibraryMatchTests` (`stello-v7`), and the new GTP adapter tests.
  2. Complete `## Phase 0` in `Plans/making-stello-8-0-findings.md`.
  3. Update the dated project snapshot (`git mv` if the date changed) pointing to [01a - Phase 1a High-Volume Clean Midgame Corpus.md](01a%20-%20Phase%201a%20High-Volume%20Clean%20Midgame%20Corpus.md) as next.
  4. Commit cleanly on `feature/stello-8.0` (`--author="cjp-dev <cjp230364@gmail.com>"` + the running agent's own `Co-Authored-By` trailer, see [README.md](README.md) §3A), run `git fsck --no-dangling`, and ask the user whether to push `feature/stello-8.0`.
