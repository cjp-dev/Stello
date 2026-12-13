# Stello 7.0 Prompt 00 — Phase 0: Branch Setup, `v6.0` Reference Freeze, & Baselines

- **Recommended Agent:** **Neon** (`Medium` effort)
- **Session Mode:** **Fresh conversation (start a new agent)**
- **Branch:** Create `feature/stello-7.0` from `main` (`v6.0`)
- **Phase Gate:** **Gate P0** (clean branch, `stello-v6` wired & tested, `v6.0-ref/` + `microbench` + WASM baselines recorded, snapshot updated & committed)

---

## Role & Mission

You are executing **Phase 0: Setup and `v6.0` Baselines** of **Stello 7.0**. Before any speed, threading, search, endgame, evaluation, or book changes begin, establish a reproducible `v6.0` (`6.0.0` / `60000`) control binary (`engine=stello-v6`), confirm every build and test suite is green on `feature/stello-7.0`, create `Plans/making-stello-7-0-findings.md`, and capture complete baseline timings and cycle counts under `Plans/benchmark-results/v6.0-ref/`.

---

## 1. Mandatory Onboarding Reads (Read First)

1. Find and read the newest `Content and state of the Stello project as of *.md` file in the repository root (initially `Content and state of the Stello project as of 2026.12.13.md`).
2. Read `Plans/making-stello-7-0-plan.md` — focus on `## Context`, `## Decisions`, `## Working rules`, `## Phase 0: setup and v6.0 baselines`, and `## Verification summary`.
3. Read how `stello-v5` and `v5.0-ref/` were frozen in `Plans/making-stello-6-0-findings.md` (Phase 0 sections) and inspect:
   - `Stello.Net/tools/Stello.Benchmark/MatchCommands.cs`
   - `Stello.Net/tools/Stello.Benchmark/BenchSearcher.cs`
   - `Stello.Net/tools/Stello.Benchmark/StelloLibraryMatchPlayer.cs`
   - `Stello.Net/Egaroucid.Engine.Tests/StelloLibraryMatchTests.cs`

---

## 2. Exact Execution Checklist

### Step A — Branch & Pre-Change Verification (`main` → `feature/stello-7.0`)
1. Confirm `main` is clean and at `v6.0` (keep untracked `.vscode/` ignored/unstaged). Create branch `feature/stello-7.0` from `main`.
2. Build and test the unmodified `6.0.0` codebase across:
   - All `5` C++ presets (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized`) via `cmake --preset` / `cmake --build` / `ctest --preset ... --output-on-failure` (`0` warnings, `stello-cpp version` → `6.0.0 (60000)`).
   - `llvm-objdump -d` `zmm = 0` check on `clang-release`, `clang-native`, and `windows-ffi` `stello_engine.dll`.
   - `dotnet build Stello.Net/Stello.Net.slnx -c Release -warnaserror -p:StelloWasmThreads=required` (`0` warnings, `0` errors) + `Stello.Engine.Tests`, `Stello.Net.Tests`, `Egaroucid.Engine.Tests`.
   - `node --test Stello.Cpp/tests/wasm/engine.test.mjs Stello.Cpp/tests/wasm/engine-mt.test.mjs` (`20/20`).

### Step B — Freeze `stello_engine_v6.dll` & Wire `engine=stello-v6`
1. Copy `Stello.Cpp/build/clang-release/stello_engine.dll` to `Stello.Cpp/ref/stello_engine_v6.dll` (remember `Stello.Cpp/ref/` is git-ignored — never commit binary `.dll`s) and compute its exact `SHA-256` hash (`Get-FileHash -Algorithm SHA256`).
2. Add `stello-v6` resolution across `MatchCommands.cs`, `BenchSearcher.cs`, and `StelloLibraryMatchPlayer.cs` cleanly mirroring `stello-v5` (`Stello.Cpp/ref/stello_engine_v6.dll`, checking `stello_version() == 60000`, `AbiVersion == 3`, and clean `IDisposable` teardown).
3. Add unit tests in `Stello.Net/Egaroucid.Engine.Tests/StelloLibraryMatchTests.cs` verifying `stello-v6` loads, searches, and tears down cleanly side-by-side with `stello` and `stello-v5`.
4. Update `Plans/benchmark-results/README` / docs only if `Stello.Benchmark` help text or test assertions require it, and confirm `.NET -warnaserror` + all test projects pass.

### Step C — Create `Plans/making-stello-7-0-findings.md` & Record `v6.0-ref/` Baselines
1. Initialize `Plans/making-stello-7-0-findings.md` cleanly matching `making-stello-6-0-findings.md`'s layout:
   - Header (`feature/stello-7.0`, branched from `v6.0`, machine Ryzen 7 7800X3D + RTX 4080, verified external binary versions `Edax 4.7`, `Edax AVX 4.5.7`, `Egaroucid 7.8.4`, and `stello_engine_v6.dll` `SHA-256`).
   - Empty `Deferred / Future Ideas` tracker section for later phases.
   - Section `## Phase 0: Setup & v6.0 Reference Baselines`.
2. Ensure `clang-release\stello_engine.dll` is staged into `Stello.Benchmark`'s bin folder before running `.NET` benchmarks, and check CPU is idle.
3. **Autonomous short runs (`< 2 min` each):** You may run `stello-cpp microbench` (`v4`, `v3`, `portable`), `mid-bench` (`d10`, `d12`, `d14`, `d16`, `d16-8t`, `d16-16t`, `handover-d12`), `ffo-40-49` (`1t/8t/16t`), WASM Node benchmarks (`ST` & `MT4` `mid-d10/d12`, `ffo-40-44` + exact raw/gzip/brotli sizes), and a quick `engine=stello-v6` sanity smoke match.
4. **Longer reference runs (`deep24` `d20/d22` `1t`/`8t`, `ffo-50-59` `1t`/`8t`/`15t`/`16t`, `endgame-random-14-24`):** You may start any test/benchmark/match estimated up to **24 hours** autonomously, provided you state in chat **the purpose of the test/match, the estimated duration, and the estimated end time** before starting (ask the user first only if estimated `> 24 h`). Save all JSONs in `Plans/benchmark-results/v6.0-ref/` and log full tables in `Plans/making-stello-7-0-findings.md`.

---

## 3. Rules & Guardrails

- **PowerShell 5.1:** Never use `&&` or `||`; use `;` + `if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }`.
- **Stage `clang-release\stello_engine.dll`:** Every `.NET` benchmark/FFO run must explicitly use `clang-release\stello_engine.dll` (`hash-bits=19`) — never silently benchmark MSVC `windows-ffi`.
- **Zero-dependency / Zero-warning / Zero-ZMM:** Enforce `0` compiler/MSBuild warnings and `zmm = 0`.
- **Bounded scope:** Do NOT implement Phase 1 speedups yet; Phase 0 only establishes tooling, `stello-v6`, findings scaffold, and `v6.0-ref/` baselines.

---

## 4. End-of-Phase Handoff (`Gate P0`)

Before finishing:
1. Verify all `5` C++ presets, `zmm = 0`, `.NET -c Release -warnaserror`, WASM ST/MT `20/20`, and `StelloLibraryMatchTests` (`stello-v6`) pass.
2. Complete `## Phase 0` in `Plans/making-stello-7-0-findings.md` with exact `stello_engine_v6.dll` `SHA-256`, `microbench`, `v6.0-ref/` midgame/deep24/FFO tables, and WASM ST/MT sizes & timings.
3. Update the dated project snapshot document (`Content and state of the Stello project as of *.md`) to reflect `feature/stello-7.0` Phase 0 completion and `git mv` it to `"Content and state of the Stello project as of YYYY.MM.DD.md"` (today's date).
4. Review `git status` cleanly (ensure `Stello.Cpp/ref/`, `build/`, `wwwroot/engine*`, `.games.jsonl`, `.vscode/` are NOT staged).
5. Commit on `feature/stello-7.0` with `--author="cjp-dev <cjp230364@gmail.com>"` and `Co-Authored-By: Antigravity <noreply@google.com>`, run `git fsck --no-dangling`, and ask the user whether to push `feature/stello-7.0`.
