# Stello 8.0 Prompt 00 — Phase 0: Branch Setup, `v7.0` Reference Freeze, & Baselines

- **Recommended Agent:** **Neon** (`Medium` effort)
- **Session Mode:** **Fresh conversation (start a new agent)**
- **Branch:** Create `feature/stello-8.0` from `main` (`v7.0`)
- **Phase Gate:** **Gate P8** (clean branch, `stello-v7` wired & tested, `v7.0-ref/` + `microbench` + WASM + eval baselines recorded, manifests & RTX 4080 verified, snapshot updated & committed)

---

## Role & Mission

You are executing **Phase 0: Setup and `v7.0` Baselines** of [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md). Before generating the clean training corpora or testing any new evaluator, establish a reproducible `v7.0` (`7.0.0` / `70000`) control binary (`engine=stello-v7`), confirm every build and test suite is green on `feature/stello-8.0`, verify all 20 locked manifest hashes and RTX 4080 CUDA availability, create `Plans/making-stello-8-0-findings.md`, and capture complete baseline timings and evaluation diagnostics under `Plans/benchmark-results/v7.0-ref/`.

---

## 1. Mandatory Onboarding Reads (Read First)

1. Find and read the newest `Content and state of the Stello project as of YYYY.MM.DD.md` in the repository root.
2. Read [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md) — focus on `## Context`, `## Decisions`, `## Working Rules`, `## Phase 0: Setup and v7.0 Baselines`, and `## Verification Summary`, plus [README.md](README.md).
3. Review how `stello-v6` and `v6.0-ref/` were frozen in [making-stello-7-0-findings.md](../../Plans/making-stello-7-0-findings.md) (`Phase 0`) and inspect:
   - `Stello.Net/tools/Stello.Benchmark/MatchCommands.cs`
   - `Stello.Net/tools/Stello.Benchmark/BenchSearcher.cs`
   - `Stello.Net/tools/Stello.Benchmark/StelloLibraryMatchPlayer.cs`
   - `Stello.Net/Egaroucid.Engine.Tests/StelloLibraryMatchTests.cs`

---

## 2. Exact Execution Checklist

### Step A — Branch & Pre-Change Verification (`main` → `feature/stello-8.0`)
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

### Step C — Verify Manifests, Clean SP05 Assets, Disk Headroom, & RTX 4080
1. Verify all 20 SHA-256 hashes in `Training data/sp05-manifests/manifests_sha256.txt` against on-disk files (`ply8_family_partition.tsv`, `panels_manifest.json`, `val_dev_*`, `sp05_*`, `sp06_reserve_*`, `05b_reserve_*`). Stop and report immediately if any reserve file is missing or altered.
2. Confirm `Training data/sp05-bin-v7/` (`21.51 GB`) and `SP05`'s `17.43M` clean deep rows (`sp05-clean-r`, `sp05-s2-c1`, `sp05-s2-c2`) are intact and verify free space on `C:` (`>= 50 GB` required).
3. Probe Python / PyTorch / CUDA version and RTX 4080 VRAM/idle status (read-only check; do not install unapproved runtime dependencies in `Stello.Cpp`).
4. Record the per-stage deep-row and complete-sibling-group counts (`StageLedger`, `d=12..58`) of `A_P51`'s legacy training data and of the clean `SP05` corpus in the findings. This is Phase 1a's target table: Phase 1a fills the missing rows per stage, `d=24..39` first. If Prompt [01 - Phase 1 Two-Machine Corpus Setup.md](01%20-%20Phase%201%20Two-Machine%20Corpus%20Setup.md) already ran, copy the table and the setup record from `Training data/v8-corpus/corpus_setup.md` instead of recomputing it.
5. **If Phase 1 started on a pre-release corpus engine** (`stello_engine_v7pre.dll`): re-run the `--shard 99` determinism shard from `corpus_setup.md` with the frozen `stello_engine_v7.dll` and require the same SHA-256 for every output file. If anything differs, stop both corpus campaigns and ask the owner.

### Step D — Create `Plans/making-stello-8-0-findings.md` & Record `v7.0-ref/` Baselines
1. Initialize `Plans/making-stello-8-0-findings.md` with:
   - Header (`feature/stello-8.0`, branched from `v7.0`, Ryzen 7 7800X3D + RTX 4080, verified external versions `Edax 4.7`, `Edax AVX 4.5.7`, `Egaroucid 7.8.4`, `stello_engine_v7.dll` SHA-256, `stello-eval.bin` SHA-256, verified manifest ledger, RTX 4080 probe, disk headroom).
   - Section `## Phase 0: Setup & v7.0 Reference Baselines`.
2. Stage `clang-release\stello_engine.dll` into `Stello.Benchmark` and `Stello.Trainer` `bin/Release/net10.0/`, verify CPU idle, and record under `Plans/benchmark-results/v7.0-ref/`:
   - `stello-cpp microbench` (`v4`, `v3`, `portable`), `mid-bench` (`d10`, `d12`, `d14`, `d16`, `d16-8t`, `d16-16t`, `handover-d12`), `deep24` (`d16/18/20/22` `1t`/`8t` + `hold36`), `ffo-40-49` & `ffo-50-59` (`1t/8t/15t/16t`), `endgame-random-14-24`, warmed WASM ST/MT (`mid-d10/d12`, `ffo-40-44` + raw/gzip/brotli sizes, cold init ms, peak RAM).
   - `v7.0` `A_P51` evaluation baseline on `VAL_DEV` (`val_dev_exact_1000.sib`, `val_dev_mid_600.sib`), `midgame-exact.txt`, and `100 ms 1t` `A/A` file/file & file/embedded nulls (`sp05_pilot_500.txt`, `50` pairs).
   - Follow Working Rule #1 (visible finished/started reporting for any background run).

---

## 3. Guardrails & End-of-Phase Handoff (`Gate P8`)

- **Bounded scope:** Do NOT start Phase 1 corpus generation or modify any evaluator here. Phase 1 starts from Prompt [01 - Phase 1 Two-Machine Corpus Setup.md](01%20-%20Phase%201%20Two-Machine%20Corpus%20Setup.md) (which may already have run, or be running, before this prompt).
- Before finishing:
  1. Re-verify all `5` C++ presets, `zmm = 0`, `.NET -c Release -warnaserror` (all `4` test suites), WASM ST/MT `20/20`, and `StelloLibraryMatchTests` (`stello-v7`).
  2. Complete `## Phase 0` in `Plans/making-stello-8-0-findings.md`.
  3. Update the dated project snapshot (`git mv` if the date changed) pointing to [01 - Phase 1 Two-Machine Corpus Setup.md](01%20-%20Phase%201%20Two-Machine%20Corpus%20Setup.md) as next (or to the running Phase 1 campaigns if it has already passed).
  4. Commit cleanly on `feature/stello-8.0` (`--author="cjp-dev <cjp230364@gmail.com>"` + the running agent's own `Co-Authored-By` trailer, see [README.md](README.md) §3A), run `git fsck --no-dangling`, and ask the user whether to push `feature/stello-8.0`.
