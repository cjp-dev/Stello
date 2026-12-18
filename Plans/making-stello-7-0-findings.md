# Stello 7.0 Findings

Working notes, benchmark baselines, and gate records for [making-stello-7-0-plan.md](making-stello-7-0-plan.md) and [making-stello-7-0-second-pass-plan.md](making-stello-7-0-second-pass-plan.md) (see also [Stello 7 Linear Evaluation Super-Minimaxing.md](Stello%207%20Linear%20Evaluation%20Super-Minimaxing.md)) on branch `feature/stello-7.0`.

---

## Environment and Branch Setup

- **Branch:** `feature/stello-7.0`, branched from `main` at commit `9e39721` (following `v6.0` release `6.0.0` / `60000` at `df9ab21` + snapshot/prompts).
- **Primary machine:** AMD Ryzen 7 7800X3D 8-Core Processor (16 logical processors, Zen 4, 96 MB L3, AVX-512VL/CD/DQ/BW/VNNI + GFNI) + NVIDIA GeForce RTX 4080, Windows x64.
- **Toolchains:**
  - Clang `23.1.5` (`x86_64-pc-windows-msvc`), CMake `3.31` + Ninja, Visual Studio 2022 BuildTools (`vcvars64.bat`, MSVC `19.44`).
  - .NET SDK `10.0.401` (`Stello.Net/Stello.Net.slnx`).
  - Emscripten SDK (`emsdk`) & Node.js `v24.19.0`.
- **Verified external reference binaries (git-ignored):**
  - **Edax `4.7`** (`engine=edax`): `edax-reversi-master/bin/wEdax-native.exe` (`Edax version 4.7`).
  - **Edax AVX `4.5.7`** (`engine=edax-avx`): `edax-reversi-AVX-master/bin/wEdax-avx-native.exe` (`Edax version 4.5.7`).
  - **Egaroucid `7.8.4`** (`engine=egaroucid-cpp`): `Stello.Net/tools/Egaroucid.Runner/bin/egaroucid-runner.exe` (`EGAROUCID_ENGINE_VERSION "7.8"` + `EGAROUCID_GUI_VERSION "4"`).
- **Preserved `v6.0` reference library (`engine=stello-v6`):**
  - Path: `Stello.Cpp/ref/stello_engine_v6.dll` (git-ignored, copied from `Stello.Cpp/build/clang-release/stello_engine.dll`)
  - Version / ABI: `6.0.0` (`stello_version() = 60000`), ABI `3`, `zmm = 0`
  - Size: `9,801,728` bytes
  - SHA-256: `A822E13BE7129B237D94E4FE376B0BBF20CFA134FAFB753820F34E99EE8563D3`

---

## Deferred / Future Ideas

*(Tracked here during Phases 1–7 for later consideration.)*

- **Phase 5.1 → Second Pass (`SP01 → SP02 → SP03 → SP04 → SP05`) → Prompt `05b` (NNUE / Non-Linear Evaluation):**
  - **Plan update (`05a → SP01`):** Before Prompt `05b` (NNUE), execute the five-phase Second Pass ([making-stello-7-0-second-pass-plan.md](making-stello-7-0-second-pass-plan.md)): `SP01` (Speed) → `SP02` (Threads) → `SP03` (Search) → `SP04` (Endgame) hold the adopted Phase 5.1 linear model fixed, then `SP05` (Linear Evaluation Super-Minimaxing) hardens the trainer/audit pipeline per [Stello 7 Linear Evaluation Super-Minimaxing.md](Stello%207%20Linear%20Evaluation%20Super-Minimaxing.md) and tests further linear improvements on the accepted second-pass search before handing off to `05b`.
  - **Horizon-aware lesson for `SP05` & `05b`:** `stello17` beat `stello16` in early/midgame static validation (`d <= 35`), crossed over near `d = 40`, and trailed on late-stage validation (`d >= 40`) and `midgame-exact.txt` `d = 3` regret (`1.753` vs `1.487`). Both `SP05` (isolated 64-slot pattern tests) and `05b` (NNUE) should measure real in-search leaf histograms and protect late-stage corner/X-square/diagonal tactics without diluting exact `<= 20e` stages with noisy game-end background rows.
  - **Shared FFI Eval Cache (`Stello.Cpp/src/ffi/stello_ffi.cpp`) Ready for `SP03`–`SP05` & `05b`:** Concurrent `--workers 8` timed matches loading `eval=<file>` now share a single L3-resident weight table (`35.54M` vs `35.45M` NPS = `+0.25%` in the cached null check), eliminating the `-3.8%` NPS / `-0.12` ply multi-copy L3 thrashing bias during `eval=<file>` comparisons.
  - **Preserved Equal-Data Assets for `SP01`–`SP05` & `05b`:** `Training data/stello-v7-d16/` (`16,607,031` total records = `16,606,997` checked + `34` `d06/d07` pre-ply-8 records) plus `Training data/stello-v6-flagship/` (`237.45M`), alongside preserved Tier 2 `Training data/t2-a2-blended10m-k30.bin` + `Stello.Cpp/ref/stello_engine_v7_p4.dll`, adopted Phase 5.1 `Stello.Net/Book/stello-eval.bin` (= `Training data/p51-s16-t3pure-k50mh.bin`) + `Stello.Cpp/ref/stello_engine_v7_p51.dll`, and `Training data/p51-s17-t3pure-k30s1.bin`.

---

## Phase 0: Setup & v6.0 Reference Baselines

*(Gate P0 complete: branch setup, pre-change verification across all 5 C++ presets / `.NET` / WASM, `stello-v6` freeze & wiring, `microbench`, all `24` `v6.0-ref/` JSON baselines, and WASM ST/MT baselines recorded and verified.)*

### 1. Pre-Change Verification & Preserved `v6.0` Engine (`stello-v6`)

- Verified unmodified `6.0.0` (`60000`) on `feature/stello-7.0`:
  - All `5` C++ presets (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized`): `0` compiler warnings, `3/3` CTest targets passed (`stello_tests`, `stello_cli_version`, `stello_cli_microbench`; `stello-cpp 6.0.0 (60000)`).
  - `llvm-objdump -d` check: `zmm = 0` on `clang-release`, `clang-native`, and `windows-ffi` `stello_engine.dll`.
  - `.NET` Release build (`-warnaserror -p:StelloWasmThreads=required`): `0` warnings, `0` errors.
  - WASM Node.js tests (`engine.test.mjs`, `engine-mt.test.mjs`): `20/20` passed.
- Preserved `Stello.Cpp/build/clang-release/stello_engine.dll` as git-ignored `Stello.Cpp/ref/stello_engine_v6.dll` (`9,801,728` B, SHA-256 `A822E13BE7129B237D94E4FE376B0BBF20CFA134FAFB753820F34E99EE8563D3`).
- Wired `engine=stello-v6` / `--engine stello-v6` across [StelloLibraryMatchPlayer.cs](../Stello.Net/tools/Stello.Benchmark/StelloLibraryMatchPlayer.cs) (`StelloLibrary.ResolveV6`), [Stello.Benchmark.csproj](../Stello.Net/tools/Stello.Benchmark/Stello.Benchmark.csproj), [MatchCommands.cs](../Stello.Net/tools/Stello.Benchmark/MatchCommands.cs) (including `std-level`), [BenchSearcher.cs](../Stello.Net/tools/Stello.Benchmark/BenchSearcher.cs), and [Program.cs](../Stello.Net/tools/Stello.Benchmark/Program.cs), with unit tests in [StelloLibraryMatchTests.cs](../Stello.Net/Egaroucid.Engine.Tests/StelloLibraryMatchTests.cs) (`StelloV6_LoadsSearchesAndTearsDownAlongsideCurrentAndV5`).
- Verified `.NET` test suites post-wiring (`-warnaserror`): `Stello.Engine.Tests` `539/539`, `Stello.Net.Tests` `129/129`, `Egaroucid.Engine.Tests` `133` passed / `8` skipped (`TaggedV30_*`).
- Smoke match (`1` start / `2` games, `100 ms`, `1t`, `--workers 1`, `clang-release` staged): `stello-v6` vs `stello` scored `1.0/2` (`50.0 %`, `+1 =0 −1`, `45.75M` vs `45.96M` nps, avg depth `22.07 / 22.11`, first solve `20.5 / 20.5`, `55 / 100 ms` each, `5 s`).

### 2. `stello-cpp microbench` Per-Primitive Cycle Baseline (`v6.0`, `clang-release`)

Recorded on idle 7800X3D (`repeats = 500,000`, `warmup = 1,000`, `__rdtsc()` CPU cycles):

| Primitive | `--cpu v4` Cycles (min < mean ± sd < max) | `--cpu v3` Cycles (min < mean ± sd < max) | `--cpu portable` Cycles (min < mean ± sd < max) | Checksum |
|---|---|---|---|---|
| `flips` | `3.74 < 4.15 ± 0.23 < 4.58` | `6.11 < 6.69 ± 0.32 < 7.33` | `17.55 < 18.17 ± 0.27 < 18.67` | `da4c9d7fdfcb5660` |
| `flips_smartclr` | `5.76 < 6.12 ± 0.35 < 7.66` | `6.15 < 6.50 ± 0.34 < 8.79` | `17.81 < 18.27 ± 0.25 < 19.41` | `da4c9d7fdfcb5660` |
| `flips_gfni` | `6.15 < 6.28 ± 0.09 < 6.48` | `5.92 < 6.25 ± 0.17 < 6.73` | `17.61 < 18.35 ± 0.93 < 24.85` | `da4c9d7fdfcb5660` |
| `last_flip_count` | `6.74 < 7.02 ± 0.21 < 8.47` | `6.67 < 7.07 ± 0.17 < 7.80` | `6.60 < 6.82 ± 0.09 < 7.03` | `71bce4877bbeb380` |
| `solve_1` | `6.11 < 6.73 ± 0.82 < 8.29` | `6.13 < 6.95 ± 0.91 < 8.95` | `12.82 < 13.16 ± 0.22 < 14.38` | `71bce48788869ce0` |
| `legal_moves` | `7.42 < 8.04 ± 0.39 < 8.92` | `8.77 < 9.26 ± 0.32 < 9.89` | `31.31 < 31.86 ± 0.45 < 34.50` | `fbd24755bc7c7d20` |
| `potential_mobility` | `5.60 < 5.79 ± 0.15 < 6.20` | `6.24 < 6.48 ± 0.15 < 6.78` | `17.65 < 18.24 ± 0.33 < 18.77` | `71bce487a9412720` |
| `legal_and_potential` | `9.33 < 9.62 ± 0.27 < 11.14` | `11.15 < 11.37 ± 0.11 < 11.62` | `40.77 < 41.33 ± 0.31 < 42.20` | `fbd24755df9a99e0` |
| `dual_legal_moves` | `15.00 < 15.46 ± 0.20 < 15.94` | `17.36 < 17.78 ± 0.16 < 18.15` | `27.38 < 28.26 ± 0.40 < 29.35` | `6e1dcd8403b51d40` |
| `stable_of` | `13.25 < 13.51 ± 0.17 < 13.99` | `14.58 < 14.87 ± 0.22 < 15.47` | `32.73 < 33.58 ± 0.35 < 34.69` | `3a7999385805bc58` |
| `transpose` | `2.30 < 2.36 ± 0.05 < 2.49` | `2.23 < 2.30 ± 0.04 < 2.41` | `4.94 < 5.05 ± 0.08 < 5.19` | `121df4634b525e78` |
| `horizontal_mirror` | `0.23 < 0.39 ± 0.04 < 0.45` | `3.18 < 3.28 ± 0.06 < 3.48` | `3.17 < 3.27 ± 0.06 < 3.49` | `8275d46093c697b0` |
| `hash_board` | `1.57 < 2.15 ± 0.77 < 4.04` | `1.58 < 1.64 ± 0.04 < 1.77` | `0.87 < 0.96 ± 0.08 < 1.15` | `51153cf788223cc0` / `37903d131a9838a8`* |
| `eval_state_of` | `38.08 < 40.60 ± 5.15 < 69.06` | `45.30 < 46.42 ± 1.23 < 53.12` | `534.60 < 537.86 ± 6.86 < 587.88` | `71bce48bb1858760` |
| `eval_sum` | `119.61 < 121.53 ± 1.00 < 124.51` | `118.23 < 120.45 ± 1.05 < 124.64` | `140.45 < 142.65 ± 6.13 < 189.17` | `71bce48801e27be0` |
| `eval_after_move` | `142.84 < 144.38 ± 0.80 < 145.94` | `153.76 < 155.25 ± 0.76 < 156.76` | `207.96 < 209.53 ± 1.43 < 218.35` | `71bce4880408e620` |
| `eval_advance` | `6.26 < 6.53 ± 0.08 < 6.70` | `7.77 < 8.06 ± 0.16 < 8.67` | `62.51 < 63.35 ± 1.19 < 72.37` | `71bce54d89981a20` |

\* `hash_board` uses CRC32 on `v3`/`v4` (`51153cf788223cc0`) and multiply-mix on `portable` (`37903d131a9838a8`).

### 3. Stello 6.0 Reference Benchmarks (`Plans/benchmark-results/v6.0-ref/`)

Recorded on idle CPU (`clang-release\stello_engine.dll` staged, `hash-bits=19`, `stello` / `60000`, all FFO solves verified 100 % exact):

| Benchmark | Positions | Limits | Threads | Passes | Nodes | Time | Speed | Scaling vs 1t | File |
|---|---:|---|---:|---:|---:|---:|---:|---:|---|
| `midgame-depth10` | 100 | depth 10 | 1 | 3 | 2,775,295 | 0.126 s | 22.04M nps | — | [midgame-depth10.json](benchmark-results/v6.0-ref/midgame-depth10.json) |
| `midgame-depth12` | 100 | depth 12 | 1 | 3 | 6,450,433 | 0.293 s | 22.04M nps | — | [midgame-depth12.json](benchmark-results/v6.0-ref/midgame-depth12.json) |
| `midgame-depth14` | 100 | depth 14 | 1 | 3 | 15,522,566 | 0.677 s | 22.93M nps | — | [midgame-depth14.json](benchmark-results/v6.0-ref/midgame-depth14.json) |
| `midgame-depth16` | 100 | depth 16 | 1 | 3 | 30,782,396 | 1.336 s | 23.04M nps | 1.00× | [midgame-depth16.json](benchmark-results/v6.0-ref/midgame-depth16.json) |
| `midgame-depth16-8t` | 100 | depth 16 | 8 | 3 | 43,667,086 | 0.516 s | 84.66M nps | 2.59× (+41.9 % nodes) | [midgame-depth16-8t.json](benchmark-results/v6.0-ref/midgame-depth16-8t.json) |
| `midgame-depth16-16t` | 100 | depth 16 | 16 | 3 | 59,876,164 | 0.552 s | 108.46M nps | 2.42× (+94.5 % nodes) | [midgame-depth16-16t.json](benchmark-results/v6.0-ref/midgame-depth16-16t.json) |
| `midgame-random-depth8` | 1,000 | depth 8 | 1 | 3 | 9,198,379 | 0.431 s | 21.35M nps | — | [midgame-random-depth8.json](benchmark-results/v6.0-ref/midgame-random-depth8.json) |
| `midgame-handover-depth12` | 300 | depth 12 | 1 | 3 | 275,599,791 | 3.336 s | 82.62M nps | — | [midgame-handover-depth12.json](benchmark-results/v6.0-ref/midgame-handover-depth12.json) |
| `deep24-depth16` | 24 | depth 16 | 1 | 3 | 12,479,192 | 0.533 s | 23.41M nps | 1.00× | [deep24-depth16.json](benchmark-results/v6.0-ref/deep24-depth16.json) |
| `deep24-depth16-8t` | 24 | depth 16 | 8 | 3 | 18,000,139 | 0.196 s | 91.92M nps | 2.72× (+44.2 % nodes) | [deep24-depth16-8t.json](benchmark-results/v6.0-ref/deep24-depth16-8t.json) |
| `deep24-depth18` | 24 | depth 18 | 1 | 3 | 23,130,229 | 0.981 s | 23.57M nps | 1.00× | [deep24-depth18.json](benchmark-results/v6.0-ref/deep24-depth18.json) |
| `deep24-depth18-8t` | 24 | depth 18 | 8 | 3 | 32,080,218 | 0.328 s | 97.94M nps | 2.99× (+38.7 % nodes) | [deep24-depth18-8t.json](benchmark-results/v6.0-ref/deep24-depth18-8t.json) |
| `deep24-depth20` | 24 | depth 20 | 1 | 3 | 49,158,594 | 2.107 s | 23.33M nps | 1.00× | [deep24-depth20.json](benchmark-results/v6.0-ref/deep24-depth20.json) |
| `deep24-depth20-8t` | 24 | depth 20 | 8 | 3 | 56,443,819 | 0.547 s | 103.14M nps | 3.85× (+14.8 % nodes) | [deep24-depth20-8t.json](benchmark-results/v6.0-ref/deep24-depth20-8t.json) |
| `deep24-depth22` | 24 | depth 22 | 1 | 3 | 90,977,313 | 3.890 s | 23.39M nps | 1.00× | [deep24-depth22.json](benchmark-results/v6.0-ref/deep24-depth22.json) |
| `deep24-depth22-8t` | 24 | depth 22 | 8 | 3 | 114,709,587 | 1.015 s | 113.06M nps | 3.83× (+26.1 % nodes) | [deep24-depth22-8t.json](benchmark-results/v6.0-ref/deep24-depth22-8t.json) |
| `ffo-40-49` | 10 | solve | 1 | 1 | 653,161,200 | 9.245 s | 70.65M nps | 1.00× | [ffo-40-49.json](benchmark-results/v6.0-ref/ffo-40-49.json) |
| `ffo-40-49-8t` | 10 | solve | 8 | 1 | 705,922,921 | 1.678 s | 420.65M nps | 5.51× (+8.1 % nodes) | [ffo-40-49-8t.json](benchmark-results/v6.0-ref/ffo-40-49-8t.json) |
| `ffo-40-49-16t` | 10 | solve | 16 | 1 | 756,545,196 | 1.463 s | 517.27M nps | 6.32× (+15.8 % nodes) | [ffo-40-49-16t.json](benchmark-results/v6.0-ref/ffo-40-49-16t.json) |
| `ffo-50-59` | 10 | solve | 1 | 1 | 13,688,826,403 | 214.464 s | 63.83M nps | 1.00× | [ffo-50-59.json](benchmark-results/v6.0-ref/ffo-50-59.json) |
| `ffo-50-59-8t` | 10 | solve | 8 | 1 | 14,953,794,460 | 33.087 s | 451.95M nps | 6.48× (+9.2 % nodes) | [ffo-50-59-8t.json](benchmark-results/v6.0-ref/ffo-50-59-8t.json) |
| `ffo-50-59-15t` | 10 | solve | 15 | 1 | 15,581,488,930 | 27.439 s | 567.85M nps | 7.82× (+13.8 % nodes) | [ffo-50-59-15t.json](benchmark-results/v6.0-ref/ffo-50-59-15t.json) |
| `ffo-50-59-16t` | 10 | solve | 16 | 1 | 16,119,691,128 | 27.524 s | 585.65M nps | 7.79× (+17.8 % nodes) | [ffo-50-59-16t.json](benchmark-results/v6.0-ref/ffo-50-59-16t.json) |
| `endgame-random-14-24` | 500 | solve | 1 | 1 | 18,867,498,995 | 221.429 s | 85.21M nps | — | [endgame-random-14-24.json](benchmark-results/v6.0-ref/endgame-random-14-24.json) |

### 4. WebAssembly 6.0 ST/MT Baseline

- **Artifact sizes (raw / gzip / brotli):**
  - `Stello.Web/wwwroot/engine/stello_wasm.js`: `10,543` / `2,757` / `2,459` B
  - `Stello.Web/wwwroot/engine/stello_wasm_bg.wasm`: `9,246,420` / `9,017,499` / `8,992,990` B
  - `Stello.Web/wwwroot/engine-mt/stello_wasm.js`: `10,543` / `2,757` / `2,459` B
  - `Stello.Web/wwwroot/engine-mt/stello_wasm_bg.wasm`: `9,281,907` / `9,031,334` / `9,003,529` B
- **Node.js `v24.19.0` warmed benchmarks (`hash-bits=19`, `3` passes midgame, `2` passes `ffo-40-44`, all exact; reported as `best-per-pos sum / median pass`):**

| Variant | `mid-d10` (100 pos) | `mid-d12` (100 pos) | `ffo-40-44` (5 pos) |
|---|---|---|---|
| `ST 1t` (`engine`) | `2,775,295` nodes, `184.5 / 187.3 ms` (`15.04M / 14.82M` nps) | `6,450,433` nodes, `440.2 / 456.2 ms` (`14.65M / 14.14M` nps) | `101,050,301` nodes, `2259.2 / 2262.9 ms` (`44.73M / 44.65M` nps) |
| `MT 1t` (`engine-mt`) | `2,775,295` nodes, `184.9 / 186.9 ms` (`15.01M / 14.85M` nps) | `6,450,433` nodes, `433.7 / 437.2 ms` (`14.87M / 14.75M` nps) | `101,050,301` nodes, `2277.6 / 2286.8 ms` (`44.37M / 44.19M` nps) |
| `MT 4t` (`engine-mt`) | `3,964,303` nodes, `118.4 / 126.3 ms` (`33.48M / 31.38M` nps) | `8,937,591` nodes, `241.3 / 253.7 ms` (`37.05M / 35.23M` nps) | `104,197,012` nodes, `711.8 / 718.2 ms` (`146.38M / 145.09M` nps) |

---

## Phase 1: Speed (Zero-Node-Change Optimizations)

*(Gate S7 complete: all `8` Phase 1 candidates evaluated in isolation behind temporary `SearchOptions` switches with strict `1t` 7-field parity; **3 items accepted** (`Item 2`, `Item 6A`, `Item 7`), **5 items rejected & cleanly reverted** (`Item 1`, `Item 3`, `Item 4`, `Item 5`, `Item 8`, plus `Item 6B` GP-broadcast `flips`); all temporary switches stripped; `stello-v3-signatures.txt` unchanged; all `5` C++ presets, `zmm = 0`, `.NET -warnaserror`, `20/20` WASM tests, and all `24` `v7.0-phase1/` suites verified.)*

### 1. Isolated Candidate Evaluation Ledger (Items 1–8)

Every candidate was tested in isolation behind a temporary `SearchOptions` flag (`opt=p1=`) with uninstrumented interleaved `A, B, B, A, A, B` (or 4 symmetric pairs `A, B, B, A, A, B, B, A` / 2 pairs for `> 25 s` suites) on an idle 7800X3D (`clang-release\stello_engine.dll` staged, `hash-bits=19`, `zmm = 0`), requiring 100 % exact 7-field `1t` parity (`Id, Move, Score, Kind, Depth, Nodes, Evaluations`) across `Portable`, `V3`, `V4`, and WASM:

| Item | Candidate | Verdict | Parity / Counter Evidence | Interleaved Wall-Time Summary (Native & WASM) |
|---|---|---|---|---|
| **1** | `try_end_probcut` `known_legal` forwarding | **Rejected** *(reverted)* | `68,447` `legal_moves` saved on `FFO #40–49 1t` (`~0.11 ms` / `0.001%` ceiling); `0` saved on `handover-d12`; cross-tier parity OK | `FFO #40–49 1t`: `+0.30%` (`2/3`); `8t`: `-0.17%` (`1/3`); `handover d12 1t`: `-0.59%` (`1/3`); `mid d14 1t`: `+0.80%` (`2/3`) — noise |
| **2** | Centre-distance pattern-weight permutation (`(2r-7)^2+(2c-7)^2`) | **Accepted** | `permuted_pattern_weights_parity_and_roundtrip` passed (`clang-release` + `clang-sanitized`); `EvalWeights::read` load delta `+9.82 ms` (`233.46 → 243.28 ms`); 100 % 7-field parity | Native: `mid d12 1t` **`+1.82%`** (`3/3`), `d14 1t` **`+0.96%`** (`2/3`), `d16 1t` **`+2.43%`** (`3/4`), `deep24 d20 1t` **`+3.01%`** (`4/4`), `FFO #40–49 1t` `-0.22%` (neutral). WASM: `ST mid-d10` **`+1.89%`** (`2/3`), `ST mid-d12` **`+2.08%`** (`2/3`), `MT4 mid-d10` **`+3.43%`** (`3/3`), `MT4 mid-d12` **`+2.13%`** (`2/3`) |
| **3** | Lazy `parent_eval` for 1-ply `end_deep` siblings | **Rejected** *(reverted)* | `parent_inits=163,950`, `non_pass_siblings=1,415,216` (`mean=8.632`), `1.25M` scans replaced (`~0.3%` ceiling on AVX2/512); cross-tier parity OK | `FFO #40–49 1t`: `-0.52%` (`2/3`); `8t`: `+1.04%` (`1/3`); `FFO #50–59 8t`: `+0.14%` (`1/3`); `handover d12 1t`: `-0.52%` (`1/3`) — slight code bloat, no repeatable win |
| **4** | Compact 16-byte `LocalTable16` (`168 → 112 KiB`) | **Rejected** *(reverted)* | Differential + `mod 1024` bijection unit test passed (`0` collisions, `0` ASan/UB); 100 % 7-field parity | `FFO #40–49 1t`: `+0.31%` (`3/3`), `8t`: `-0.17%` (`1/3`), `16t`: `-0.45%` (`0/3`); `FFO #50–59 8t`: `-0.15%` (`1/2`), `16t`: **`-1.80%`** (`0/2`, SMT ALU port contention on pack/unpack uops); `handover d12 1t`: `+0.21%` (`3/3`) |
| **5** | Reuse `HashKey` across probe, prefetch, ETC & exit store | **Rejected** *(reverted)* | Bit-identical `TranspositionTable::slots_` memory verified (`std::memcmp == 0`) on midgame `d10` & `FFO #40` (`clang-release` + `clang-sanitized`) | `MID d14 1t`: `+5.43%` (`3/3`), `d16 1t`: `+0.64%` (`2/4`), `deep24 d20 1t`: `0.00%` (`2/4`), `FFO #40–49 1t`: `+0.06%` (`1/3`), `handover d12 1t`: `+0.07%` (`1/3`); `8t` regressed (`MID d16 8t` **`-3.19%`** `0/3`, `deep24 d20 8t` **`-3.91%`** `0/3`, `FFO #40–49 8t` `-1.20%` `1/3`) due to live-across-recursion stack spills |
| **6** | XMM `[own, opp]` `last4..2` + V128 `vpermq $0x55` (`6A`) & GP `vpbroadcastq` `flips` (`6B`) | **6A Accepted**; **6B Rejected** *(reverted)* | `zmm = 0`; `avx2`, `avx512`, `leaf_solver_close_score_cross_tier_parity` passed; 100 % 7-field parity | **6A (`XMM last4..2 + vpermq $0x55`):** `FFO #40–49 1t` **`+0.73%`** (`3/3`, combined `V4` **`+0.99%`** `3/3`, `V3` **`+0.52%`** `3/3`), `FFO #40–49 8t` `+0.10%` (`2/3`), `handover d12 1t` **`+2.11%`** (`3/3`), `MID d16 1t` neutral/faster (`+1.14%`). **6B (`GP vpbroadcastq flips`):** regressed `MID d16 1t` by **`-2.96%`** (`0/4`) and `microbench V4 flips` (`4.04 → 4.58` cyc) — reverted |
| **7** | Unified `end_local` (`7–13e`), direct `end_deep→end_local` & `7→6` `end_local→end_fast` dispatch, `undone_first` & `count == 1` guard | **Accepted** | 100 % 7-field parity across `Portable`/`V3`/`V4`/WASM; `11/11` paired native wins + `4/4` paired WASM wins | Native: `FFO #40–49 1t` **`+3.28%`** (`3/3`), `8t` **`+4.35%`** (`3/3`), `FFO #50–59 8t` **`+4.93%`** (`2/2`), `handover d12 1t` **`+1.68%`** (`3/3`). WASM: `ST ffo-40-44` **`+3.26%`** (`2/2`), `MT4 ffo-40-44` **`+2.57%`** (`2/2`) |
| **8** | 42-bit reciprocal `units_per_disc` + 64-stride `mob_2d_table_` & `mob_2d_ptrs_[65]` | **Rejected** *(reverted)* | `zmm = 0`, `idiv_total` `38 → 8` (`0` leaf `idivl`); exhaustive `d = 1..1024` & ASan copy-rebase test passed; 100 % 7-field parity | Native `1t` flat/noisy (`MID d12` `+0.16%`, `d16` `-0.64%` `2/4`, `deep24 d20` `-1.10%` `2/4`, `handover d12` `-0.47%`, `FFO #40–49` `0.00%` — `raw_skip_threshold` already skips ~85–90 % of leaf divisions and Zen 4 radix-16 early-out `idivl` hides the rest); WASM midgame regressed `-1.7%` to `-4.0%` vs Item 2 |

### 2. Combined Phase 1 `stello-cpp microbench` (`clang-release`)

Recorded on idle 7800X3D (`repeats = 500,000`, `warmup = 1,000`, `__rdtsc()` CPU cycles; `eval_sum` and `eval_after_move` keep identical evaluation-sum checksums while dropping cycles from Item 2's centre-distance weight permutation):

| Primitive | `--cpu v4` Cycles (`p1` vs `v6.0` mean) | `--cpu v3` Cycles (`p1` vs `v6.0` mean) | `--cpu portable` Cycles (`p1` vs `v6.0` mean) | Checksum |
|---|---|---|---|---|
| `flips` | `3.93 < 4.38 ± 0.22 < 4.70` *(4.15)* | `6.16 < 6.44 ± 0.21 < 6.90` *(6.69)* | `17.46 < 18.16 ± 0.54 < 21.30` *(18.17)* | `da4c9d7fdfcb5660` |
| `flips_smartclr` | `5.45 < 5.67 ± 0.14 < 6.16` *(6.12)* | `6.20 < 6.70 ± 0.31 < 7.45` *(6.50)* | `17.49 < 18.04 ± 0.26 < 18.50` *(18.27)* | `da4c9d7fdfcb5660` |
| `flips_gfni` | `6.19 < 6.43 ± 0.60 < 9.36` *(6.28)* | `5.92 < 6.09 ± 0.29 < 8.18` *(6.25)* | `17.56 < 18.06 ± 0.21 < 18.71` *(18.35)* | `da4c9d7fdfcb5660` |
| `last_flip_count` | `6.46 < 7.05 ± 1.16 < 11.17` *(7.02)* | `6.39 < 7.16 ± 0.42 < 10.00` *(7.07)* | `6.63 < 6.80 ± 0.11 < 7.17` *(6.82)* | `71bce4877bbeb380` |
| `solve_1` | `6.12 < 6.73 ± 0.90 < 9.20` *(6.73)* | `6.10 < 6.82 ± 0.84 < 8.75` *(6.95)* | `12.83 < 13.04 ± 0.17 < 13.84` *(13.16)* | `71bce48788869ce0` |
| `legal_moves` | `7.78 < 8.15 ± 0.34 < 9.34` *(8.04)* | `8.73 < 9.19 ± 0.32 < 10.01` *(9.26)* | `31.20 < 31.61 ± 0.25 < 32.17` *(31.86)* | `fbd24755bc7c7d20` |
| `potential_mobility` | `5.47 < 5.84 ± 0.41 < 7.12` *(5.79)* | `6.31 < 6.41 ± 0.12 < 6.83` *(6.48)* | `17.66 < 18.04 ± 0.83 < 23.81` *(18.24)* | `71bce487a9412720` |
| `legal_and_potential` | `9.34 < 9.65 ± 0.17 < 9.93` *(9.62)* | `11.08 < 11.28 ± 0.15 < 11.65` *(11.37)* | `40.46 < 41.26 ± 0.57 < 44.53` *(41.33)* | `fbd24755df9a99e0` |
| `dual_legal_moves` | `14.93 < 15.27 ± 0.22 < 15.89` *(15.46)* | `17.34 < 17.63 ± 0.16 < 18.09` *(17.78)* | `27.69 < 28.17 ± 0.31 < 29.00` *(28.26)* | `6e1dcd8403b51d40` |
| `stable_of` | `13.11 < 13.41 ± 0.23 < 13.91` *(13.51)* | `14.48 < 14.78 ± 0.22 < 15.43` *(14.87)* | `32.61 < 33.43 ± 0.80 < 39.44` *(33.58)* | `3a7999385805bc58` |
| `transpose` | `2.26 < 2.32 ± 0.05 < 2.53` *(2.36)* | `2.22 < 2.30 ± 0.06 < 2.43` *(2.30)* | `5.11 < 5.20 ± 0.07 < 5.36` *(5.05)* | `121df4634b525e78` |
| `horizontal_mirror` | `0.00 < 0.39 ± 0.09 < 0.51` *(0.39)* | `3.13 < 3.20 ± 0.05 < 3.34` *(3.28)* | `3.27 < 3.35 ± 0.05 < 3.46` *(3.27)* | `8275d46093c697b0` |
| `hash_board` | `1.52 < 1.62 ± 0.06 < 1.83` *(2.15)* | `1.48 < 1.54 ± 0.05 < 1.69` *(1.64)* | `0.88 < 0.93 ± 0.08 < 1.39` *(0.96)* | `51153cf788223cc0` / `37903d131a9838a8` |
| `eval_state_of` | `40.46 < 42.95 ± 3.69 < 55.17` *(40.60)* | `41.50 < 43.06 ± 1.71 < 49.24` *(46.42)* | `531.61 < 538.88 ± 21.69 < 703.36` *(537.86)* | `71bce48b682e42a0` *(permuted feature index)* |
| `eval_sum` | **`111.84 < 113.00 ± 0.91 < 117.74`** *(121.53, −7.0 %)* | **`112.90 < 114.41 ± 1.34 < 123.66`** *(120.45, −5.0 %)* | `138.21 < 140.14 ± 2.93 < 154.14` *(142.65)* | `71bce48801e27be0` |
| `eval_after_move` | **`140.22 < 141.27 ± 1.16 < 148.71`** *(144.38, −2.2 %)* | **`140.62 < 141.72 ± 1.29 < 148.33`** *(155.25, −8.7 %)* | `203.32 < 213.82 ± 16.57 < 279.37` *(209.53)* | `71bce4880408e620` |
| `eval_advance` | `6.19 < 6.48 ± 0.17 < 6.87` *(6.53)* | **`6.19 < 6.47 ± 0.18 < 7.00`** *(8.06, −19.7 %)* | `62.57 < 63.56 ± 0.95 < 70.39` *(63.35)* | `71bce553e0692460` *(permuted feature index)* |

### 3. Combined Phase 1 vs `v6.0-ref/` — All 24 Native Suites (`Plans/benchmark-results/v7.0-phase1/`)

Recorded on idle CPU (`clang-release\stello_engine.dll` staged, `hash-bits=19`, all `13` single-thread suites verified 100 % exact node/move/score/kind/depth parity via `--compare Plans/benchmark-results/v6.0-ref/<name>.json`):

| Benchmark | Threads | Passes | Nodes | `v6.0-ref` Time | Phase 1 Time | Speedup | Phase 1 Speed | Parity | File |
|---|---:|---:|---:|---:|---:|---:|---:|---|---|
| `midgame-depth10` | 1 | 3 | 2,775,295 | 0.126 s | 0.122 s | **+3.27 %** | 22.76M nps | 100 % exact | [midgame-depth10.json](benchmark-results/v7.0-phase1/midgame-depth10.json) |
| `midgame-depth12` | 1 | 3 | 6,450,433 | 0.293 s | 0.279 s | **+4.77 %** | 23.09M nps | 100 % exact | [midgame-depth12.json](benchmark-results/v7.0-phase1/midgame-depth12.json) |
| `midgame-depth14` | 1 | 3 | 15,522,566 | 0.677 s | 0.643 s | **+5.22 %** | 24.13M nps | 100 % exact | [midgame-depth14.json](benchmark-results/v7.0-phase1/midgame-depth14.json) |
| `midgame-depth16` | 1 | 3 | 30,782,396 | 1.336 s | 1.287 s | **+3.81 %** | 23.92M nps | 100 % exact | [midgame-depth16.json](benchmark-results/v7.0-phase1/midgame-depth16.json) |
| `midgame-depth16-8t` | 8 | 3 | 43,213,961 | 0.516 s | 0.487 s | **+5.89 %** | 88.71M nps | MT | [midgame-depth16-8t.json](benchmark-results/v7.0-phase1/midgame-depth16-8t.json) |
| `midgame-depth16-16t` | 16 | 3 | 58,290,593 | 0.552 s | 0.520 s | **+6.11 %** | 112.05M nps | MT | [midgame-depth16-16t.json](benchmark-results/v7.0-phase1/midgame-depth16-16t.json) |
| `midgame-random-depth8` | 1 | 3 | 9,198,379 | 0.431 s | 0.419 s | **+2.82 %** | 21.96M nps | 100 % exact | [midgame-random-depth8.json](benchmark-results/v7.0-phase1/midgame-random-depth8.json) |
| `midgame-handover-depth12` | 1 | 3 | 275,599,791 | 3.336 s | 3.230 s | **+3.27 %** | 85.32M nps | 100 % exact | [midgame-handover-depth12.json](benchmark-results/v7.0-phase1/midgame-handover-depth12.json) |
| `deep24-depth16` | 1 | 3 | 12,479,192 | 0.533 s | 0.514 s | **+3.70 %** | 24.27M nps | 100 % exact | [deep24-depth16.json](benchmark-results/v7.0-phase1/deep24-depth16.json) |
| `deep24-depth16-8t` | 8 | 3 | 17,062,789 | 0.196 s | 0.175 s | **+11.89 %** | 97.49M nps | MT | [deep24-depth16-8t.json](benchmark-results/v7.0-phase1/deep24-depth16-8t.json) |
| `deep24-depth18` | 1 | 3 | 23,130,229 | 0.981 s | 0.951 s | **+3.20 %** | 24.33M nps | 100 % exact | [deep24-depth18.json](benchmark-results/v7.0-phase1/deep24-depth18.json) |
| `deep24-depth18-8t` | 8 | 3 | 30,659,829 | 0.328 s | 0.300 s | **+9.22 %** | 102.24M nps | MT | [deep24-depth18-8t.json](benchmark-results/v7.0-phase1/deep24-depth18-8t.json) |
| `deep24-depth20` | 1 | 3 | 49,158,594 | 2.107 s | 2.017 s | **+4.46 %** | 24.38M nps | 100 % exact | [deep24-depth20.json](benchmark-results/v7.0-phase1/deep24-depth20.json) |
| `deep24-depth20-8t` | 8 | 3 | 62,586,998 | 0.547 s | 0.576 s | −4.92 % *(+5.4 % nps, +10.9 % YBWC nodes)* | 108.73M nps | MT | [deep24-depth20-8t.json](benchmark-results/v7.0-phase1/deep24-depth20-8t.json) |
| `deep24-depth22` | 1 | 3 | 90,977,313 | 3.890 s | 3.754 s | **+3.64 %** | 24.24M nps | 100 % exact | [deep24-depth22.json](benchmark-results/v7.0-phase1/deep24-depth22.json) |
| `deep24-depth22-8t` | 8 | 3 | 114,244,315 | 1.015 s | 0.984 s | **+3.08 %** | 116.07M nps | MT | [deep24-depth22-8t.json](benchmark-results/v7.0-phase1/deep24-depth22-8t.json) |
| `ffo-40-49` | 1 | 1 | 653,161,200 | 9.245 s | 8.932 s | **+3.50 %** | 73.13M nps | 100 % exact | [ffo-40-49.json](benchmark-results/v7.0-phase1/ffo-40-49.json) |
| `ffo-40-49-8t` | 8 | 1 | 702,807,753 | 1.678 s | 1.606 s | **+4.51 %** | 437.68M nps | MT | [ffo-40-49-8t.json](benchmark-results/v7.0-phase1/ffo-40-49-8t.json) |
| `ffo-40-49-16t` | 16 | 1 | 756,937,850 | 1.463 s | 1.382 s | **+5.83 %** | 547.70M nps | MT | [ffo-40-49-16t.json](benchmark-results/v7.0-phase1/ffo-40-49-16t.json) |
| `ffo-50-59` | 1 | 1 | 13,688,826,403 | 214.464 s | 203.537 s | **+5.37 %** | 67.25M nps | 100 % exact | [ffo-50-59.json](benchmark-results/v7.0-phase1/ffo-50-59.json) |
| `ffo-50-59-8t` | 8 | 1 | 15,092,543,972 | 33.087 s | 31.611 s | **+4.67 %** | 477.44M nps | MT | [ffo-50-59-8t.json](benchmark-results/v7.0-phase1/ffo-50-59-8t.json) |
| `ffo-50-59-15t` | 15 | 1 | 15,700,241,703 | 27.439 s | 26.109 s | **+5.09 %** | 601.33M nps | MT | [ffo-50-59-15t.json](benchmark-results/v7.0-phase1/ffo-50-59-15t.json) |
| `ffo-50-59-16t` | 16 | 1 | 16,048,431,655 | 27.524 s | 26.022 s | **+5.78 %** | 616.73M nps | MT | [ffo-50-59-16t.json](benchmark-results/v7.0-phase1/ffo-50-59-16t.json) |
| `endgame-random-14-24` | 1 | 1 | 18,867,498,995 | 221.429 s | 212.143 s | **+4.38 %** | 88.94M nps | 100 % exact | [endgame-random-14-24.json](benchmark-results/v7.0-phase1/endgame-random-14-24.json) |

### 4. Same-Session Interleaved Head-to-Head (`stello-v6` vs Phase 1 `stello`)

Interleaved `A, B, B, A, ...` (`hash-bits=19`, `clang-release` staged):
- `midgame-depth12 1t` (3 pairs): `308.3 → 298.0 ms` (**`+3.46 %`**, `3/3` wins, 100 % exact)
- `midgame-depth14 1t` (3 pairs): `710.4 → 695.5 ms` (**`+2.13 %`**, `2/3` wins, 100 % exact)
- `deep24-depth20 1t` (4 pairs): `2168.2 → 2147.7 ms` (**`+0.96 %`**, `3/4` wins, 100 % exact)
- `deep24-depth22 1t` (3 pairs): `3968.2 → 3898.0 ms` (**`+1.80 %`**, `2/3` wins, 100 % exact)
- `midgame-handover-depth12 1t` (3 pairs): `3403.2 → 3298.4 ms` (**`+3.18 %`**, `3/3` wins, 100 % exact)
- `ffo-40-49 1t` (3 pairs): `9248.4 → 8894.8 ms` (**`+3.97 %`**, `3/3` wins, 100 % exact)
- `ffo-40-49 8t` (3 pairs): `1657.7 → 1562.4 ms` (**`+6.10 %`**, `3/3` wins)
- `ffo-50-59 8t` (2 pairs): `32901.4 → 30904.5 ms` (**`+6.46 %`**, `2/2` wins)

### 5. WebAssembly Phase 1 ST/MT Artifact Sizes & Node.js Benchmarks

- **Artifact sizes (raw / gzip `-9` / brotli `-11`):**
  - `Stello.Web/wwwroot/engine/stello_wasm.js`: `10,543` / `2,757` / `2,459` B *(unchanged)*
  - `Stello.Web/wwwroot/engine/stello_wasm_bg.wasm`: `9,269,476` / `9,019,854` / `8,994,495` B *(+1.5 KiB brotli vs `v6.0`)*
  - `Stello.Web/wwwroot/engine-mt/stello_wasm.js`: `10,543` / `2,757` / `2,459` B *(unchanged)*
  - `Stello.Web/wwwroot/engine-mt/stello_wasm_bg.wasm`: `9,304,926` / `9,033,872` / `9,004,829` B *(+1.3 KiB brotli vs `v6.0`)*
- **Interleaved Node.js `v24.19.0` benchmarks (`v6.0` preserved packages vs Phase 1, `hash-bits=19`, `3` pairs midgame, `2` pairs `ffo-40-44`; all `1t` runs 100 % 7-field parity including `Evaluations`):**

| Variant | `mid-d10` (100 pos) | `mid-d12` (100 pos) | `ffo-40-44` (5 pos) |
|---|---|---|---|
| `ST 1t` (`engine`) | `193.0 → 193.4 ms` (`−0.21 %`, `2/3` wins, best `184.4 ms`) | `442.2 → 438.4 ms` (**`+0.85 %`**, `2/3` wins) | `2254.6 → 2201.5 ms` (**`+2.41 %`**, `2/2` wins) |
| `MT 1t` (`engine-mt`) | `194.1 → 189.3 ms` (**`+2.57 %`**, `2/3` wins) | `441.5 → 436.7 ms` (**`+1.09 %`**, `2/3` wins) | `2269.9 → 2196.9 ms` (**`+3.32 %`**, `2/2` wins) |
| `MT 4t` (`engine-mt`) | `132.0 → 125.9 ms` (**`+4.83 %`**, `3/3` wins) | `253.4 → 252.8 ms` (**`+0.21 %`**, `2/3` wins) | `717.5 → 711.5 ms` (**`+0.85 %`**, `2/2` wins) |

### 6. Optional PGO Packaging Check & Gate S7 Verification

- **Optional PGO check (`Stello.Cpp/cmake/build_pgo.cmd`):** Built cleanly into `Stello.Cpp/build/clang-pgo-use` (`zmm = 0`). Spot-check vs equal-flag `clang-release`: `mid-bench --depth 16` (`3` passes) `1.297 → 1.281 s` (`+1.25 %`), `solve-bench 40–49` `8.738 vs 8.745 s` (`−0.08 %`). Official benchmarks remain equal-flag `clang-release`.
- **Gate S7 final post-edit verification:**
  - All `5` C++ presets (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized`): `0` compiler warnings, `3/3` CTest targets passed (`77/77` `stello_tests`, `stello_cli_version`, `stello_cli_microbench`).
  - `llvm-objdump -d`: `zmm = 0` on `clang-release`, `clang-native`, `windows-ffi`, and `clang-pgo-use`.
  - `.NET` Release build (`-warnaserror -p:StelloWasmThreads=required`): `0` warnings, `0` errors; `Stello.Engine.Tests` **`539/539`** (all `105` `stello-v3-signatures.txt` unchanged), `Stello.Net.Tests` **`129/129`**, `Egaroucid.Engine.Tests` **`133` passed / `8` skipped**.
  - WASM Node.js tests (`engine.test.mjs`, `engine-mt.test.mjs`): **`20/20`** passed.

---

## Phase 2: Threads (Parallel Scaling & `Edax AVX` Checkpoint #1)

*(Gate T7 + Edax AVX Progress Checkpoint #1 complete: all `8` Phase 2 candidates instrumented first with lightweight per-worker counters and evaluated independently behind temporary `SearchOptions` switches (`opt=p2=`) on idle 7800X3D against frozen Phase 1 (`Stello.Cpp/ref/stello_engine_v7_p1.dll`, SHA-256 `DC2C5C530370B63856151AE75010194F01DFCBE6513880717181056ADB3BE277`); **3 items accepted** (`Item 5` L2-resident persistent `8,192`-slot `InFlightTable`, `Item 7B-vote` Stockfish-style Lazy SMP completed-root consensus vote, `Item 8A + 8B` owner-abort broadcast + worker `clock()`/`StopSignal` elision + pool lock reduction), **5 items (+ 2 sub-variants) rejected & cleanly reverted** (`Items 1, 2, 3, 4, 6, 7A-strict, 8C`); all temporary `opt=` switches removed; 100 % exact `1t` 7-field parity preserved across all `13` native `1t` suites, `stello-v3-signatures.txt`, and WASM `ST`/`MT1`; all `5` C++ presets (`80/80` `stello_tests`), `zmm = 0`, `.NET -warnaserror`, `20/20` WASM tests, Gate T7 `500 ms`/`2,000 ms` `8t` matches, and **Edax AVX Progress Checkpoint #1** verified — flipping `Stello vs Edax AVX 4.5.7` at `500 ms 8t` from `49.3 %` (`-5` Elo) in `v6.0` to **`51.1 %` (`+8` Elo; pair-disc `52.5 %` / `+17` Elo)** alongside **`51.7 %` (`+12` Elo; pair-disc `53.7 %` / `+26` Elo)** at `500 ms 1t`!)*

### 1. Isolated Candidate Evaluation Ledger (Items 1–8)

Each item was instrumented with per-worker counters first (all instrumentation stripped prior to timing) and evaluated in isolation against frozen Phase 1 using interleaved `A/B` vs `B/A` passes (`clang-release\stello_engine.dll` staged, `hash-bits=19`, `book=off`, disjoint 36-root pure-midgame holdout `hold36` at `48/42/36` empties alongside `mid-d16`, `deep24 d20/d22`, `FFO #40–49`, `FFO #50–59`, WASM `MT4`, and paired `starts-v6.txt` matches):

| Item | Candidate | Verdict | Per-Worker Telemetry Evidence | Isolated Interleaved Timing / Match Summary |
|---|---|---|---|---|
| **1** | Lazy endgame split preparation (`solve_root` `may_split` guard `1A` + lazy on-claim `swap_next_best` in `end_deep` `1B`) | **Rejected** *(reverted)* | `1A`: `1t` built/discarded `251` arrays on `FFO #40–49` (`667` on `handover d12`, `~5 µs` total); `8t`/`16t` split `28/28` (`#40–49`) and `38/38` (`#50–59`) with `0` discarded. `1B`: `FFO #50–59 16t` had `710,481` splits (`20,798` cut = **`2.93 %`**; `97.1 %` ALL-nodes), claiming **`98.45 %`** (`2,887,957 / 2,933,360`) of moves (`swap_next_best` comparisons reduced by only `1.65 %`, `5.946M → 5.848M`) | `FFO #40–49 8t`: `+0.05 %` (`3/4`), `16t`: **`-0.94 %`** (`1/4`); `handover d12 8t`: `+1.03 %` (`3/3`); `FFO #50–59 8t`: `+1.66 %` (`2/2`, Pair 2 `+0.01 %`), `15t`: `-0.20 %` (`1/2`), `16t`: `+0.22 %` (`2/2`). Running `swap_next_best` inside `data_mutex` offset the `1.65 %` comparison saving |
| **2** | `128`/`256`-node `SplitPoint::stopped()` intermediate polling | **Rejected** *(reverted)* | Post-cut tail between `128`-node detection and `1,024`-node abort was `76.91M` (`8t`) / `107.26M` (`16t`) nodes on `FFO #50–59` (`342.3 ms` final drain at `16t`) | `128`-node (`p2=1`) won `deep24 d20 8t` (`+3.11 %`, `4/4`) & `d22 8t` (`+0.65 %` mean), **but regressed** `mid-d16 8t` (`-0.77 %` med / `-1.97 %` mean, `1/4`), `16t` (`-0.39 %`), `hold36 d20 8t` (**`-13.77 %` med / `-2.32 %` mean**), `FFO #40–49 8t/16t` (`-1.12 %` / `-1.46 %` mean, `0/4`), and **`FFO #50–59 16t` (`-2.63 %`, `0/2`, `+3.32 %` nodes)**; `256`-node (`p2=2`) also regressed `mid-d16 8t` (`-2.32 %` med). `97.1 %` ALL-node splits paid `4–8×` `STELLO_NOINLINE` overhead while interrupted sub-1,024-node children lost TT bound stores |
| **3** | Ancestor-first split wakes in `publish_split` | **Rejected** *(reverted)* | `FFO #50–59 16t`: `744,752` `publish_split` calls, `264,816` (`35.6 %`) had a waiting ancestor, `85,828` (`11.5 %`) had `anc && idle > 0`, `48,794` starved ancestor, `30,262` (`17.0 %`) hit woken-ancestor-exited fallback (`32.8 %` on `mid-d16 8t`) | `mid-d16 8t`: `-0.04 %`, `16t`: **`-1.34 %`**, `deep24 d20 8t`: **`-2.14 %`**, `d22 8t`: `+0.74 %`, `hold36 d20 8t`: **`-9.78 %` med / `-7.56 %` mean**, `FFO #40–49 8t/16t`: `+0.83 %` / `+0.33 %`, `FFO #50–59 8t`: `-0.33 %`, `15t`: `+0.97 %`, **`16t`: `-1.53 %` (`0/2`)**. Extra `p->wait_mutex` locking and pinning parents inside deep grandchildren outweighed warm-cache steals |
| **4** | Idle Lazy helper (`i == 0`) loan at completed iteration boundaries | **Rejected** *(reverted)* | On `mid-d16 8t` / `16t` / `deep24 d22 8t`, helper `i == 0` (`look >= 4`) completed `628` / `575` / `223` iterations; claimable splits existed at `29.5 %` / `37.9 %` / `33.6 %` of boundaries, with `idle == 0` at `2.5 %` / `0.7 %` / `6.7 %` | Static `lazy - 1` (`p2=4`) lost **`-5.72 %`** (`0/4`) on `mid-d16 8t`, **`-3.89 %`** on `16t`, **`-5.73 %`** on `deep24 d20 8t`, and **`-5.18 %`** on `hold36 d20 8t`. Borrowing `i == 0` when `idle == 0` (`p2=1`) regressed `deep24 d22 8t` (**`-12.33 %` med / `-2.52 %` mean**) and `hold36 d20 8t` (**`-8.57 %` med**); borrowing on any claimable split (`p2=2`) also regressed `deep24 d22 8t` (`-2.07 %` med) and `hold36 d20 8t` (`-8.85 %` med) |
| **5** | Lockless L2-resident `8,192`-slot (`64 KiB`) persistent midgame ABDADA `InFlightTable` | **Accepted** | Live `look >= 5` midgame collisions (including recursive ProbCut, `92.2 %` of deep midgame wall time) drove `+47–141 %` `8t`/`16t` node inflation, whereas `Solve` (`0` Lazy SMP helpers) had only `0.35 %` interior collision rate (`0` solver RMW overhead). Persistent `8,192`-slot (`64 KiB`) table outperformed `4,096`-slot (`32 KiB`, `-3.00 %` on `mid-d16 8t` due to slot collisions) and eliminated per-search heap/memset overhead | Isolated `p2=256` vs Phase 1: `mid-d16 8t` **`+4.24 %` med / `+5.49 %` mean** (`4/4`, nodes `-4.76 %`, `2.20× → 2.29×`, inf `+70.1 % → +62.0 %`); `mid-d16 16t` **`+8.39 %` med / `+9.02 %` mean** (`4/4`, nodes `-8.64 %`, inf `+141.5 % → +120.6 %`; 6-pair run **`+11.30 %`** `6/6`); `deep24 d20 8t` **`+7.05 %` med / `+6.59 %` mean** (`4/4`, nodes `-8.09 %`, `3.05× → 3.26×`, inf `+47.2 % → +35.3 %`); `deep24 d22 8t` **`+9.03 %` med / `+8.07 %` mean** (`3/4`, nodes `-9.24 %`, `3.19× → 3.48×`, inf `+51.1 % → +37.1 %`); `hold36 d20 8t` **`+0.27 %` med / `+1.55 %` mean** (`3/4`, nodes `-2.44 %`) |
| **6** | Tail reserve (`6A`) & congestion-penalized priority (`6B`) in `pick_best_split_locked` | **Rejected** *(reverted)* | `FFO #50–59 16t`: `114,122` crowded-over-unhelped joins, `96,059` `active>=1 && todo==1` joins, `208,994` tail claims — only **`723` (`0.35 %`)** were cut-wasted while `43,081` (`20.6 %`) stalled waiting master | `6A` (`p2=1`) regressed `mid-d16 8t` (`-1.80 %` med / `-3.47 %` mean), `deep24 d22 8t` (`-5.82 %` med), and `FFO #50–59 15t/16t` (`-0.49 %`). `6B-1` (`k=1`) regressed `FFO #50–59 8t/15t` (`-1.46 %` / `-1.72 %`), `mid-d16 16t` (`-1.34 %` mean), and `hold36` (`-1.42 %` mean); `6B-2` (`k=2`) regressed `FFO #40–49 8t` (`-1.73 %` `0/4`), `mid-d16 8t` (`-2.37 %`), `deep24 d22 8t` (`-9.48 %`), and `hold36` (`-7.43 %`). Holding back helpers on `99.65 %` ALL-node tails lengthened critical-path drain |
| **7** | Adopt deeper completed Lazy SMP root iteration on timed midgame stop (`7A-strict` vs `7B-vote`) | **`7B-vote` Accepted**; **`7A-strict` Rejected** *(reverted)* | On midgame-decided timed stops (`soft` + `hard`), `helper.completed_depth > main_completed_depth` occurred on **`12.8 %`** (`11/86`) of `500 ms 8t` turns (`3.5 %` move change under `7A`, `5.8 %` under `7B`), **`12.9 %`** (`8/62`) at `15t`, **`11.7 %`** (`7/60`) at `4t`, and **`10.3 %`** (`3/29`) at `2,000 ms 8t` (`0 / 1,025` on `mpc-end` handovers). `mid-quality 8t` (`<= 28e`) neutral (`+0.01 ± 0.01` at `1,000 ms`) since `<= 28e` reaches `mpc-end` in `< 35 ms` | `300`-game `500 ms 8t` screen (`--max-starts 150`): **`7A-strict`** scored **`142.5 / 300` (`47.5 %`, `-17` Elo; pair-disc `43.7 %` / `-44` Elo)** due to solo-helper MPC outliers overriding the 6-thread main search — **rejected**; **`7B-vote`** scored **`155.0 / 300` (`51.7 %`, `+12` Elo; pair-disc `53.3 %` / `+23` Elo)**. Full `1,174`-game `500 ms 8t` isolated validation of **`7B-vote`**: **`619.0 / 1,174` (`52.7 %`, `+438 =362 −374`, 95 % CI `51.0 %–54.4 %`, `+19` Elo [`+7..+31`], LOS `99.9 %`; pair-disc `+185 =260 −142`, `53.7 %` / `+25` Elo)** |
| **8** | Worker `clock()`/`StopSignal` poll elision (`8A`) + pool lock reduction (`8B`) + `_mm_pause()` spin (`8C`) | **`8A + 8B` Accepted**; **`8C` Rejected** *(reverted)* | Guarding `hard_limit_ms < INT64_MAX`, propagating `Helpers::root_owner` + `owner_abort_state`, and passing `root_owner->start` into `Helpers::searcher` eliminated **100 %** of worker `clock()` syscalls / WASM→JS crossings (both per-1,024-node and `710,481` per-split `Searcher` constructions on `FFO #50–59 16t`) and **100 %** of worker outer `StopSignal` calls | **`8A + 8B`** won `6/6` pairs on native `FFO #50–59` (`8t` `+0.58 %`, `15t` `+1.01 %`, **`16t` `+3.54 %`** `26.19 → 25.29 s`, `8.05×` scaling), stacked additively on Item 5 (`mid-d16 8t` `+1.05 %`, `16t` `+2.39 %`, `deep24 d22 8t` `+4.04 %`, `hold36` `+0.77 %`), and boosted WASM `MT4 ffo-40-44` by **`+1.69 %` med / `+1.94 %` mean (`4/4` wins)**. **`8C`** (`_mm_pause()` spin) cut `16t` SMT gain from `+3.54 %` to `+0.56 %` and regressed `deep24 d22 8t` `-4.23 %` — **rejected** |

### 2. Architecture & Concurrency Invariants of Accepted Phase 2 Changes

1. **Item 5 — Lockless L2-Resident `InFlightTable` ([inflight.hpp](../Stello.Cpp/src/search/inflight.hpp), [engine_impl.hpp](../Stello.Cpp/src/search/engine_impl.hpp), [ybwc_impl.hpp](../Stello.Cpp/src/search/ybwc_impl.hpp)):**
   - `8,192` `std::atomic<uint64_t>` slots (`64 KiB`, `alignas(64)`), allocated once persistently on `SearchEngine` for multi-thread non-`Solve` searches (`nullptr` at `1t` and in `Solve`, preserving zero RMW traffic in the endgame solver and untouched 64 B Hyatt-XOR `TranspositionTable` layout).
   - Each slot packs a `50`-bit non-zero `(own, opponent, tag)` fingerprint (`bits 14..63`), `6`-bit depth (`bits 8..13`), and `8`-bit active refcount (`bits 0..7`), managed by a `noexcept` RAII `InFlightTable::Guard` (bounded 4-try `compare_exchange_weak` acquire + wait-free `fetch_sub(1, release)` on normal exit, `Abort`, `-fwasm-exceptions`, or `PendingException`, asserted via `all_clear()`).
   - Respects *Eldest Son Right* (`move 0`, `hash_move`, root, and PV nodes are never deferred): armed in `search_inc` before `try_probcut_inc` (`hash_put && look >= 5`), defers contended interior null-window younger brothers (`beta - alpha == 1 && look >= 6`) into a single non-blocking retry pass in `search_inc_deep`, and prefers uncontested `child.look >= 5` siblings first in non-root `NarrowSplitNode<MidgameChild>::claim_index`.
2. **Item 7 (`7B-vote`) — Stockfish-Style Completed-Root Consensus Vote ([engine_impl.hpp](../Stello.Cpp/src/search/engine_impl.hpp)):**
   - Records each Lazy SMP helper's last **fully completed** `AbortStatus::ok()` `search_root` result (`helper_completed[i]`, never reading interrupted mid-loop `CommitMidBest` snapshots) alongside `main_completed`.
   - At timed midgame termination (`limits.mode() != FixedDepth && limits.mode() != Solve && !s.stop->is_cancelled()`), votes across `main_ref` and completed helpers with `depth >= max(1, main_completed.depth - 2)` using weight `(score - min_sc + 2 * PATTERN_UNITS_PER_DISC) * depth`, adopting a higher-voted move and rotating it to `root_moves[0]` while never overwriting subsequent `mpc-end` / WLD / Exact results.
   - Catches `Abort` inside `pool->scope` into `std::optional<Abort>` before re-throwing via `STELLO_RETURN_ABORT_R`, avoiding the Clang-CL Windows FH4 ASan bare-`throw;` unwinding bug (`clang-sanitized` verified `3/3`).
3. **Item 8 (`8A + 8B`) — Owner-Abort Broadcast, Worker `clock()` Elision & Pool Lock Reduction ([pool.hpp](../Stello.Cpp/src/search/pool.hpp), [engine.hpp](../Stello.Cpp/src/search/engine.hpp), [engine.cpp](../Stello.Cpp/src/search/engine.cpp)):**
   - Propagates `Searcher* root_owner` on `Helpers` and an atomic `owner_abort_state` (`kOwnerStop | kOwnerCancel`), written strictly when `owner_active == true` (so worker `SplitStop` beta cutoffs never trip global stop); guards `hard_limit_ms < INT64_MAX`; and adds a `noexcept` `Searcher(..., Duration initial_start)` overload used by `Helpers::searcher` (`root_owner->start`), eliminating **100 %** of worker `clock()` and outer `StopSignal` calls across `FixedDepth`, `Solve`, and timed `TimePerMove`/`TimePerGame` searches.
   - Adds `std::atomic<size_t> open_splits_count` fast filter on `ThreadPool`, collapses `wait_split`'s double `queue_mutex` acquisition into a single lock after `seq_cst` `master_waiting` store, and confines state synchronization to idle boundaries under `queue_mutex` (`idle >= alive && jobs.empty()`), removing per-split `StateSlot::mutex` locks in `PoolShared::run` and avoiding any unguarded `std::thread::hardware_concurrency()` Emscripten import bloat.
   - Covered by 3 dedicated regression tests in [threads_tests.cpp](../Stello.Cpp/tests/threads_tests.cpp) (`phase7_p2_inflight_table_guard_unwinds_and_preserves_1t_and_exact_solves`, `phase7_p2_lazy_smp_completed_root_vote_respects_mode_and_cancel_guards`, `phase7_p2_owner_abort_broadcast_elides_worker_clock_and_stop_calls`).

### 3. Combined Phase 2 vs `v6.0-ref/` & `v7.0-phase1/` — All 24 Native Suites (`Plans/benchmark-results/v7.0-phase2/`)

Recorded on idle CPU (`clang-release\stello_engine.dll` staged, `hash-bits=19`, all `13` single-thread suites verified 100 % exact 7-field parity via `--compare Plans/benchmark-results/v7.0-phase1/<name>.json`):

| Benchmark | Threads | Passes | Nodes | `v6.0-ref` Time | Phase 1 Time | Phase 2 Time | vs `v6.0-ref` | vs Phase 1 | Phase 2 Speed | Parity / Scaling (`Nt/1t - 1` Inf vs `v6.0`) | File |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|---|
| `midgame-depth10` | 1 | 3 | 2,775,295 | 0.126 s | 0.122 s | 0.125 s | +0.68 % | -2.51 % | 22.19M nps | 100 % exact | [midgame-depth10.json](benchmark-results/v7.0-phase2/midgame-depth10.json) |
| `midgame-depth12` | 1 | 3 | 6,450,433 | 0.293 s | 0.279 s | 0.281 s | **+3.99 %** | -0.74 % | 22.92M nps | 100 % exact | [midgame-depth12.json](benchmark-results/v7.0-phase2/midgame-depth12.json) |
| `midgame-depth14` | 1 | 3 | 15,522,566 | 0.677 s | 0.643 s | 0.662 s | **+2.32 %** | -2.75 % | 23.46M nps | 100 % exact | [midgame-depth14.json](benchmark-results/v7.0-phase2/midgame-depth14.json) |
| `midgame-depth16` | 1 | 3 | 30,782,396 | 1.336 s | 1.287 s | 1.308 s | **+2.19 %** | -1.56 % | 23.54M nps | 100 % exact | [midgame-depth16.json](benchmark-results/v7.0-phase2/midgame-depth16.json) |
| `midgame-depth16-8t` | 8 | 3 | 44,140,089 | 0.516 s | 0.487 s | 0.514 s | +0.34 % | -5.24 %* | 85.87M nps | 2.54× (+43.4 % vs `v6` +41.9 %) | [midgame-depth16-8t.json](benchmark-results/v7.0-phase2/midgame-depth16-8t.json) |
| `midgame-depth16-16t` | 16 | 3 | 55,792,133 | 0.552 s | 0.520 s | 0.498 s | **+10.83 %** | **+4.45 %** | 112.01M nps | **2.63× (+81.2 % vs `v6` +94.5 %)** | [midgame-depth16-16t.json](benchmark-results/v7.0-phase2/midgame-depth16-16t.json) |
| `midgame-random-depth8` | 1 | 3 | 9,198,379 | 0.431 s | 0.419 s | 0.428 s | +0.65 % | -2.11 % | 21.49M nps | 100 % exact | [midgame-random-depth8.json](benchmark-results/v7.0-phase2/midgame-random-depth8.json) |
| `midgame-handover-depth12` | 1 | 3 | 275,599,791 | 3.336 s | 3.230 s | 3.298 s | +1.14 % | -2.06 % | 83.56M nps | 100 % exact | [midgame-handover-depth12.json](benchmark-results/v7.0-phase2/midgame-handover-depth12.json) |
| `deep24-depth16` | 1 | 3 | 12,479,192 | 0.533 s | 0.514 s | 0.533 s | +0.08 % | -3.50 % | 23.42M nps | 100 % exact | [deep24-depth16.json](benchmark-results/v7.0-phase2/deep24-depth16.json) |
| `deep24-depth16-8t` | 8 | 3 | 16,215,669 | 0.196 s | 0.175 s | 0.174 s | **+12.47 %** | **+0.52 %** | 93.13M nps | **3.06× (+29.9 % vs `v6` +44.2 %)** | [deep24-depth16-8t.json](benchmark-results/v7.0-phase2/deep24-depth16-8t.json) |
| `deep24-depth18` | 1 | 3 | 23,130,229 | 0.981 s | 0.951 s | 0.972 s | +0.91 % | -2.22 % | 23.79M nps | 100 % exact | [deep24-depth18.json](benchmark-results/v7.0-phase2/deep24-depth18.json) |
| `deep24-depth18-8t` | 8 | 3 | 29,790,446 | 0.328 s | 0.300 s | 0.309 s | **+5.83 %** | -3.11 % | 96.25M nps | **3.14× (+28.8 % vs `v6` +38.7 %)** | [deep24-depth18-8t.json](benchmark-results/v7.0-phase2/deep24-depth18-8t.json) |
| `deep24-depth20` | 1 | 3 | 49,158,594 | 2.107 s | 2.017 s | 2.063 s | **+2.11 %** | -2.25 % | 23.83M nps | 100 % exact | [deep24-depth20.json](benchmark-results/v7.0-phase2/deep24-depth20.json) |
| `deep24-depth20-8t` | 8 | 3 | 58,193,135 | 0.547 s | 0.576 s | 0.566 s | -3.39 % | **+1.61 %** | 102.73M nps | **3.64× (+18.4 % vs P1 +27.3 %)** | [deep24-depth20-8t.json](benchmark-results/v7.0-phase2/deep24-depth20-8t.json) |
| `deep24-depth22` | 1 | 3 | 90,977,313 | 3.890 s | 3.754 s | 3.831 s | **+1.55 %** | -2.02 % | 23.75M nps | 100 % exact | [deep24-depth22.json](benchmark-results/v7.0-phase2/deep24-depth22.json) |
| `deep24-depth22-8t` | 8 | 3 | 106,271,875 | 1.015 s | 0.984 s | 0.945 s | **+7.35 %** | **+4.14 %** | 112.44M nps | **4.05× (+16.8 % vs `v6` +26.1 %)** | [deep24-depth22-8t.json](benchmark-results/v7.0-phase2/deep24-depth22-8t.json) |
| `ffo-40-49` | 1 | 1 | 653,161,200 | 9.245 s | 8.932 s | 8.839 s | **+4.59 %** | +1.05 % | 73.89M nps | 100 % exact | [ffo-40-49.json](benchmark-results/v7.0-phase2/ffo-40-49.json) |
| `ffo-40-49-8t` | 8 | 1 | 711,888,588 | 1.678 s | 1.606 s | 1.604 s | **+4.59 %** | +0.08 % | 443.69M nps | 5.51× (+9.0 % vs `v6` +8.1 %) | [ffo-40-49-8t.json](benchmark-results/v7.0-phase2/ffo-40-49-8t.json) |
| `ffo-40-49-16t` | 16 | 1 | 758,208,361 | 1.463 s | 1.382 s | 1.388 s | **+5.35 %** | -0.45 % | 546.17M nps | 6.37× (+16.1 % vs `v6` +15.8 %) | [ffo-40-49-16t.json](benchmark-results/v7.0-phase2/ffo-40-49-16t.json) |
| `ffo-50-59` | 1 | 1 | 13,688,826,403 | 214.464 s | 203.537 s | 203.612 s | **+5.33 %** | -0.04 % | 67.23M nps | 100 % exact | [ffo-50-59.json](benchmark-results/v7.0-phase2/ffo-50-59.json) |
| `ffo-50-59-8t` | 8 | 1 | 14,585,231,958 | 33.087 s | 31.611 s | 30.690 s | **+7.81 %** | **+3.00 %** | 475.24M nps | **6.63× (+6.5 % vs `v6` +9.2 %)** | [ffo-50-59-8t.json](benchmark-results/v7.0-phase2/ffo-50-59-8t.json) |
| `ffo-50-59-15t` | 15 | 1 | 16,156,731,631 | 27.439 s | 26.109 s | 26.925 s | **+1.91 %** | -3.03 %* | 600.07M nps | 7.56× (+18.0 % vs `v6` +13.8 %) | [ffo-50-59-15t.json](benchmark-results/v7.0-phase2/ffo-50-59-15t.json) |
| `ffo-50-59-16t` | 16 | 1 | 15,866,501,347 | 27.524 s | 26.022 s | 25.671 s | **+7.22 %** | **+1.37 %** | 618.07M nps | **7.93× (+15.9 % vs `v6` +17.8 %)** | [ffo-50-59-16t.json](benchmark-results/v7.0-phase2/ffo-50-59-16t.json) |
| `endgame-random-14-24` | 1 | 1 | 18,867,498,995 | 221.429 s | 212.143 s | 210.630 s | **+5.13 %** | +0.72 % | 89.58M nps | 100 % exact | [endgame-random-14-24.json](benchmark-results/v7.0-phase2/endgame-random-14-24.json) |

\* Best-of-3 / single-pass stochastic variance across separate ambient-thermal sessions; see Section 4 below for same-session interleaved `A/B` vs `B/A` whole-pass wall times (`mid-d16 8t` **`+4.83 %`**, `ffo-50-59 15t` **`+1.18 %`** `2/2` wins).

### 4. Same-Session Interleaved Native Head-to-Head (Frozen Phase 1 vs Clean Phase 2)

Interleaved `A->B, B->A, ...` whole-pass wall time (`passes=1`, `hash-bits=19`, frozen Phase 1 `clang-release` DLL `DC2C5C53...` vs clean switch-free Phase 2 `clang-release` DLL `BDD88CE7...`):
- `midgame-depth16 8t` (4 pairs): **`598.75 → 571.15 ms` (`+4.83 %` med / `+3.89 %` mean, `3/4` wins, nodes `53.50M → 49.93M` [`-6.67 %`], scaling `2.18× → 2.29×`, inflation `+73.8 % → +62.2 %`)**
- `midgame-depth16 16t` (4 pairs): **`618.27 → 615.89 ms` (`+0.39 %` med / `+0.86 %` mean, nodes `71.33M → 69.56M` [`-2.48 %`], inflation `+131.7 % → +126.0 %`; best-of-3 `0.520 → 0.498 s` `+4.45 %`)**
- `deep24-depth20 8t` (4 pairs): **`650.22 → 637.64 ms` (`+1.97 %` med / `+3.21 %` mean, `3/4` wins, nodes `70.10M → 68.40M` [`-2.43 %`], scaling `3.17× → 3.24×`, inflation `+42.6 % → +39.1 %`)**
- `deep24-depth22 8t` (4 pairs): **`1,191.46 → 1,116.20 ms` mean (`+6.74 %` mean**, med `1,096.39 → 1,129.79 ms` `-2.96 %`, `2/4` wins; best-of-3 `0.984 → 0.945 s` **`+4.14 %`**, scaling `4.05×`)
- `hold36-depth20 8t` (4 pairs, disjoint 36-root pure-midgame holdout): **`805.13 → 782.57 ms` (`+2.88 %` med / `-0.46 %` mean, nodes `83.78M → 80.61M` [`-3.77 %`])**
- `ffo-40-49 8t` (4 pairs): `1,558.54 → 1,560.37 ms` (`-0.12 %` med / `+0.02 %` mean, `2/4`, nodes `-0.48 %`)
- `ffo-40-49 16t` (4 pairs): **`1,396.83 → 1,395.08 ms` (`+0.13 %` med / `+0.08 %` mean, `2/4`, nodes `-0.24 %`)**
- `ffo-50-59 8t` (2 pairs): `30,857.54 → 31,122.02 ms` (`-0.85 %`, `1/2`; recorded cold run `30.690 s`, **`+3.00 %`** vs P1 / **`+7.81 %`** vs `v6.0-ref`)
- `ffo-50-59 15t` (2 pairs): **`26,362.35 → 26,056.15 ms` (`+1.18 %` med & mean, `2/2` wins, nodes `15.91B → 15.78B` [`-0.82 %`], scaling `7.72× → 7.81×`)**
- `ffo-50-59 16t` (2 pairs): `25,538.58 → 25,711.24 ms` (`-0.67 %`, `1/2`, Pair 1 `25.28 s` `+0.76 %`; recorded cold run `25.671 s`, **`+1.37 %`** vs P1 / **`+7.22 %`** vs `v6.0-ref`)

### 5. WebAssembly Phase 2 ST/MT Artifact Sizes & Node.js Benchmarks

- **Artifact sizes (raw / gzip `-9` / brotli `-11`):**
  - `Stello.Web/wwwroot/engine/stello_wasm.js`: `10,543` / `2,757` / `2,459` B *(unchanged)*
  - `Stello.Web/wwwroot/engine/stello_wasm_bg.wasm`: `9,275,580` / `9,022,593` / `8,996,583` B *(+2.0 KiB brotli vs Phase 1)*
  - `Stello.Web/wwwroot/engine-mt/stello_wasm.js`: `10,543` / `2,757` / `2,459` B *(unchanged)*
  - `Stello.Web/wwwroot/engine-mt/stello_wasm_bg.wasm`: `9,311,023` / `9,037,420` / `9,007,711` B *(+2.8 KiB brotli vs Phase 1)*
- **Interleaved Node.js `v24.19.0` benchmarks (frozen Phase 1 packages vs clean Phase 2, `hash-bits=19`, `4` pairs midgame & `MT4 ffo-40-44`, `3` pairs `1t ffo-40-44`; all `205` `ST 1t` and `205` `MT 1t` searches verified 100 % exact 7-field parity including `Evaluations`):**

| Variant | `mid-d10` (100 pos) | `mid-d12` (100 pos) | `ffo-40-44` (5 pos) |
|---|---|---|---|
| `ST 1t` (`engine`) | `192.62 → 191.35 ms` (**`+0.66 %`**, `4/4` wins) | `440.02 → 444.94 ms` (`-1.11 %`, `1/4` wins) | `2,213.54 → 2,182.28 ms` (**`+1.43 %`**, `2/3` wins) |
| `MT 1t` (`engine-mt`) | `190.63 → 192.28 ms` (`-0.85 %`, `1/4` wins) | `443.05 → 441.75 ms` (**`+0.29 %`**, `3/4` wins) | `2,199.65 → 2,198.74 ms` (`+0.04 %`, `2/3` wins) |
| `MT 4t` (`engine-mt`) | `128.65 → 130.22 ms` (`-1.20 %`, `1/4` wins, `-0.02 %` N) | `257.47 → 256.04 ms` (**`+0.56 %`**, `3/4` wins, **`-2.26 %` N**) | **`713.75 → 701.91 ms` (`+1.69 %` med / `+1.94 %` mean, `4/4` wins)** |

### 6. Gate T7 Timed `8t` Validation Matches & `Edax AVX` Progress Checkpoint #1

All matches played on idle 7800X3D using prefix-free [starts-v6.txt](../Stello.Net/tools/Stello.Benchmark/Data/starts-v6.txt) (`book=off`, `hash-bits=19` for Stello vs equal-memory `hash-bits=21` `32 MiB` for `Edax AVX 4.5.7`, `--workers 1` for `8t` and `--workers 8` for `1t`):

| Match | Condition | Games | Score (`B` = Phase 2) | W / D / L (`B`) | Elo (95 % CI) | LOS | Pair-Disc W/D/L (Score / Elo) | Avg Depth (`A / B`) | First Solve (`A / B`) | NPS (`A / B`) | Report |
|---|---|---:|---|---|---|---:|---|---|---|---|---|
| Isolated `7B-vote` vs Phase 1 | `500 ms 8t` | 1,174 | **`619.0 / 1,174` (`52.7 %`)** | `+438 =362 −374` | **`+19` (`+7` to `+31`)** | **99.9 %** | `+185 =260 −142` (**`53.7 %` / `+25`**) | `29.59 / 29.59` | `26.8 / 26.8` | `343.6M / 343.7M` | *(isolated `p2=2` screen)* |
| **Gate T7 #1:** Phase 2 vs frozen Phase 1 | `500 ms 8t` | 1,174 | **`594.5 / 1,174` (`50.6 %`)** | `+403 =383 −388` | **`+4`** (`-7` to `+16`) | 76.8 % | `+189 =220 −178` (**`50.9 %` / `+7`**) | `29.60 / 29.54` | `26.7 / 26.8` | `344.3M / 343.2M` | [match_p2_vs_p1_500ms_8t.md](benchmark-results/match_p2_vs_p1_500ms_8t.md) |
| **Gate T7 #2:** Phase 2 vs frozen Phase 1 | `2,000 ms 8t` | 600 | **`311.0 / 600` (`51.8 %`)** | `+205 =212 −183` | **`+13`** (`-1` to `+27`) | **96.0 %** | `+83 =150 −67` (**`52.7 %` / `+19`**) | `32.32 / 32.27` | `28.6 / 28.6` | `415.4M / 414.9M` | [match_p2_vs_p1_2000ms_8t.md](benchmark-results/match_p2_vs_p1_2000ms_8t.md) |
| **Edax AVX Checkpoint #1 (`8t`):** Phase 2 vs `Edax AVX 4.5.7` *(v6.0 was `49.3 %` / `-5` Elo)* | `500 ms 8t` | 1,174 | **`600.0 / 1,174` (`51.1 %`)** | `+416 =368 −390` | **`+8`** (`-5` to `+21`, **`+13` vs `v6.0`**) | **87.7 %** *(vs `21.6 %`)* | `+217 =182 −188` (**`52.5 %` / `+17`**) | `29.67 / 29.55` | `26.3 / 26.8` | `312.7M / 340.0M` | [match_p2_vs_edax_avx_500ms_8t.md](benchmark-results/match_p2_vs_edax_avx_500ms_8t.md) |
| **Edax AVX Checkpoint #1 (`1t`):** Phase 2 vs `Edax AVX 4.5.7` *(v6.0 was `51.4 %` / `+9` Elo)* | `500 ms 1t` | 1,174 | **`607.5 / 1,174` (`51.7 %`)** | `+453 =309 −412` | **`+12`** (`-2` to `+27`, **`+3` vs `v6.0`**) | **95.2 %** *(vs `90.4 %`)* | `+253 =125 −209` (**`53.7 %` / `+26`**, 95 % CI `50.2 %–57.3 %`) | `26.10 / 25.95` | `23.9 / 24.1` | `44.68M / 43.59M` | [match_p2_vs_edax_avx_500ms_1t.md](benchmark-results/match_p2_vs_edax_avx_500ms_1t.md) |

### 7. Gate T7 Final Post-Edit Verification

- All `5` C++ presets (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized`): **`0` compiler/linker warnings**, **`3/3` CTest targets passed (`80/80` `stello_tests`, `stello_cli_version`, `stello_cli_microbench`; `0` ASan/UBSan findings)**.
- `llvm-objdump -d`: **`zmm = 0`** across `clang-release`, `clang-native`, `msvc-release`, `msvc-native`, and staged `windows-ffi` `stello_engine.dll`.
- `.NET` Release build (`-warnaserror -p:StelloWasmThreads=required`): **`0` C#/MSBuild warnings, `0` errors**; `Stello.Engine.Tests` **`539/539`** (all `105` `stello-v3-signatures.txt` unchanged), `Stello.Net.Tests` **`129/129`**, `Egaroucid.Engine.Tests` **`133` passed / `8` skipped**.
- WASM Node.js tests (`engine.test.mjs`, `engine-mt.test.mjs`): **`20/20`** passed.

---

## Phase 3: Search (`Gate M7`)

*(Gate M7 complete: all `8` Phase 3 search candidates were instrumented and evaluated in isolation behind a temporary `SearchOptions` switch (`opt=p3=`) on idle 7800X3D against frozen Phase 2 (`Stello.Cpp/ref/stello_engine_v7_p2.dll`, SHA-256 `EAF2DD09C4EC6C6428D11A80838549575187F37FE20A291811CCCB5F57CACE4A`) with the unchanged Tier 2 evaluator (`stello-eval.bin`); **1 item accepted** (`Item 6` — preserve completed root scout fail-high witnesses when a confirming wide PVS re-search or parallel `WaveSplitNode` wave unwinds on `Abort::Stop`), **3 items closed on Stage 0 telemetry** (`Items 3, 4, 5`), and **4 items tested and rejected & cleanly reverted** (`Items 1, 2, 7, 8`); all temporary `opt=p3` switches removed; 100 % exact 6-field `1t` parity preserved across all `13` native `1t` suites (`v7.0-phase3/`), `stello-v3-signatures.txt`, and WASM `ST`/`MT1`; all `5` C++ presets (`82/82` `stello_tests`, `0` ASan/UBSan findings), `zmm = 0` across all `9` native binaries, `.NET -warnaserror`, `20/20` WASM tests, and Gate M7 timed validation matches verified — delivering **`+12` Elo (`51.7 %`, 95 % CI `50.2 %–53.1 %`, LOS `98.7 %`; pair-disc `54.4 %` / `+31` Elo)** at `500 ms 1t`, **`+6` Elo (`50.9 %`, LOS `87.1 %`)** at `2,000 ms 1t`, and **`+18` Elo (`52.6 %`, 95 % CI `50.2 %–55.0 %`, LOS `98.2 %`; pair-disc `55.5 %` / `+38` Elo)** at `500 ms 8t`!)*

### 1. Isolated Candidate Evaluation Ledger (Items 1–8)

Every item ran a Stage 0 telemetry / offline diagnostic pass first (all probes stripped before timing or matches) and was evaluated independently against frozen Phase 2 on opening-family-disjoint `Split.Mpc` calibration/holdout roots (`familyHash % 100 == 4` vs `% 100 == 5`, `0` `Split.Test` overlap), `deep24`, disjoint `hold36` (`36` pure-midgame roots) / `parity24` (`24` odd-empty White-to-move roots), `mid-quality`, and paired `starts-v6.txt` (`587` prefix-free starts / `1,174` games, `hash-bits=19`, `book=off`) matches:

| Item | Candidate | Verdict | Stage 0 Telemetry / Diagnostic Evidence | Isolated Screen & Match Summary |
|---|---|---|---|---|
| **1** | Directional / near-window ProbCut calibration (`MPC`) | **Rejected** *(reverted)* | Disjoint `Split.Mpc` Cal (`%100==4`, `150` roots / `121` families) & Holdout (`%100==5`, `150` roots / `124` families): `3.32M` Cal / `2.96M` Holdout live cuts (`d3–d15`), `1,913` Cal / `1,894` Holdout cold-TT non-selective labels. `High \| Far >= 400`: `98.3 %` cut (`0.00 %`/`0.02 %` wrong); `High \| Near < 400`: `71–73 %` cut (`0.38 %/0.02 %` Cal, `0.79 %/0.00 %` Holdout); `Low \| Near < 400`: `13–14 %` cut (`4.39 %/8.87 %` Cal, `7.42 %/2.23 %` Holdout); `Low \| Far >= 400`: `39–41 %` cut (`2.26 %/6.66 %` wrong) | Pooled Near/Far (`110/90`) regressed (`mpc_hold150 d16 +3.8 %`, `hold36 d20 +14.7 %`). Directional `p3_2` (`H:100/85, L:120/110`) and `p3_3` (`H:88/80, L:115/105`) cut fixed-depth nodes (`p3_3`: `deep24 d20 -26.0 %`, `d22 -15.5 %`, `hold36 d20 -11.1 %`, `parity24 d20 -38.1 %`) and trimmed `mid-quality` disc loss (`200 ms`: `0.51 → 0.45`/`0.49`; `1,000 ms`: `0.15 → 0.12`), **but both failed Gate M7 `500 ms 1t` (`1,174` g):** `p3_3` scored **`589.0 / 1,174` (`50.2 %`, `+429 =320 −425`, `+1` Elo [`-12..+15`], LOS `56.9 %`, pair-disc `51.5 %` / `+11`)**; `p3_2` scored **`588.5 / 1,174` (`50.1 %`, `+416 =345 −413`, `+1` Elo [`-12..+14`], LOS `55.2 %`, pair-disc `49.7 %` / `-2`)** |
| **2** | Owned-corner C/X priority in `eval1_nws` | **Rejected** *(reverted)* | Offline replay on `990` distinct `16–48e` multi-move `r*` boards (`positions.txt`): `97` boards changed order; evals dropped `4,740 → 4,607` (`-2.81 %`) at parent score, `4,448 → 4,452` (`+0.09 %`) at `alpha = 0`; `0 / 3,960` mismatches across `Portable`/`V3`/`V4` | Interleaved native A/B (`15` suites): regressed across every suite — `deep24 d12 MPC-off 1t` **`-5.72 %` time** (`0/3` wins, `-0.27 %` N), `deep24 d16/20/22 1t` `-0.72 %`/`-0.71 %`/`-1.50 %` (`0` wins), `deep24 d20/22 8t` **`-5.41 %` / `-4.97 %`**, `hold36 d18/20 1t` `-1.86 %` / `-1.56 %` (`+3.40 %` / `+1.65 %` N), `FFO 40–49 1t/8t` `-0.22 %` / `-0.17 %` |
| **3** | `TimePerGame` exact admission & certified WLD witnesses (`3A` / `3B`) | **Closed on telemetry** | `156` games / `3,727` post-WLD moves across `tpg15_1t` (`32` g), `tpg15_8t` (`12` g), `tpg30_1t` (`16` g), `mpc_cal_3b` (`48` g, `%100==4` force-admit), `mpc_hold_3b` (`48` g, `%100==5` force-admit). **3A:** `0 / 3,727` `closed_exact` lost to `stop_iterating` or `!should_admit_exact_after_wld`; `42 / 3,727` non-closed `open_certified` hits spent **`0 ms` total exact time** (`0` move changes). **3B:** force-admitting `cur_rejected` (`>= 28e` rejected by `8×`) completed **`0 / 8`**; below `28e`, post-WLD `Exact` changed `best.mv` only **`1 / 1,304` (`0.08 %`, `0 / 871` across `tpg15`/`tpg30`/`mpc_cal`)** because Stage 4 (`[-64,+64]`) already ordered moves by margin, and `100 %` of `<= 24e` turns already completed `Exact` (`min rem_exact_ms = 998 ms` at `15 s`, `2,442 ms` at `30 s`, `0` clock overruns, `7.2 s / 15 s` used) | No tuning room: tightening `25–27e` only banks unspent post-WLD end-of-game clock while sacrificing `3–8` completed exact margins |
| **4** | Work-weighted interior NWS ordering | **Closed on telemetry** | Eligible interior null-window nodes (`ply > 0 && beta - alpha == 1 && look >= 4 && move_count >= 3`): outermost wasted pre-cutoff sibling share was **`0.71 %`** on `deep24 d12 MPC-off` (`95.03 %` cut at index 0), **`4.78 %`** on `deep24 d20`, **`4.35 %`** on `deep24 d22`, and **`4.59 %`** on `hold36 d20` | Strictly `< 5 %` wasted work across every suite — below the Phase 3 Stage 0 promotion gate |
| **5** | Selective endgame stages `5` (`99 %`) & `6` (`99.9 %`) | **Closed on telemetry** | `starts-v6.txt` telemetry (`500 ms 1t` `20` g × 3 arms, `500 ms 8t` `10` g × 2 arms, `15 s/g 1t` `16` g × 2 arms): across **`42` completed Stage 5 runs and `19` completed Stage 6 runs, `best.mv` changed vs Stage 4 `0 / 61` times (`0.00 %`)**, while delaying `3 / 9` actual WLD solves at `500 ms 8t` (`3 / 25` at `1t`) | Zero move-choice upside with measurable WLD handover delay |
| **6** | Preserve completed root scout fail-high witnesses on wide PVS `Abort::Stop` | **Accepted** *(Gate M7 Winner)* | Main-thread root wide-re-search `Abort::Stop` occurred on **`0.53 %`** of `500 ms 1t` moves (`~0.25`/g; **`82.9 %`** midgame & **`98.6 %`** `mpc-end` true FH confirmation), **`1.41 %`** of `500 ms 8t` moves (`~0.67`/g), **`1.06 %`** of `2,000 ms 1t` moves (`~0.50`/g), and **`0.71 %`** of `15 s/g 1t` moves (`~0.33`/g) | **`mid-quality` (`300` pos, `1t`):** `200 ms` `0.51 → 0.43` discs (**paired `+0.08 ± 0.07`, 95 % CI > 0**, best `85.0 % → 87.3 %`), `1,000 ms` `0.17 → 0.15` (**`+0.03 ± 0.03`**, best `94.3 % → 95.3 %`). **Gate M7 `500 ms 1t` (`1,174` g):** **`606.5 / 1,174` (`51.7 %`, `+12` Elo [`+1..+22`], LOS `98.7 %`, pair-disc `54.4 %` / `+31`)**. **`2,000 ms 1t` (`600` g):** **`305.5 / 600` (`50.9 %`, `+6` Elo [`-5..+17`], LOS `87.1 %`)**. **Clean switch-free `500 ms 8t` vs frozen Phase 2 (`600` g):** **`315.5 / 600` (`52.6 %`, `+18` Elo [`+1..+35`], LOS `98.2 %`, pair-disc `55.5 %` / `+38`)** |
| **7** | Shallow root move sorting (`7A` / `7B`) | **Rejected** *(reverted)* | `1t` node screen: `deep24 d12 MPC-off` `+0.72 %` (`7A`) / `-0.39 %` (`7B`); `hold36 d20` `+0.03 %` / `+0.11 %`; `parity24 d20` `+0.02 %` / `-0.03 %`; deep root fail-high counts unchanged | Interleaved `FFO 40–49 1t` (`-1.10 %` / `-1.34 %` N) & `8t`: `deep24 d22 8t` regressed **`-12.81 %`** (`0/2`, `7A`) and **`-2.86 %`** (`7B`); `hold36 d20 8t` `-0.20 %` (`7B`) |
| **8** | Gradual multi-turn TT age decay (`K ∈ {6, 8}`) | **Rejected** *(reverted)* | Warm-TT replay: `K = 6` cut `age=1` deep evictions by **`-96.0 %`** (`1t`, `6,481 → 258`) and **`-75.3 %`** (`8t`, `1,174,809 → 290,484`) and lifted `avgD` `+0.15` (`1t`) / `+0.12` (`8t`) | **Gate M7 `500 ms 1t` (`1,174` g):** **`575.0 / 1,174` (`49.0 %`, `+411 =328 −435`, 95 % CI `47.9 %–50.0 %`, `-7` Elo [`-15..0`], LOS `3.0 %`, pair-disc `+59 =438 −90` = `47.4 %` / `-18` Elo, 95 % CI `45.3 %–49.4 %`)**. In Othello, 2 plies irreversibly add 2 discs and flip ~6–10 discs, so protecting unreachable off-PV `age=1` branches starved active `age=0` TT slots |

### 2. Architecture & Unwinding Invariants of Accepted Phase 3 Change (Item 6)

- **Midgame & selective-endgame root wide re-search ([engine_impl.hpp](../Stello.Cpp/src/search/engine_impl.hpp)):**
  - In `search_root`, whenever a younger root move `moves[i]` (`i > 0`) beats `best_score` on its completed null-window scout (`v > best_score`, `v < beta`) and the confirming wide PVS re-search (`[-beta, -v]`) unwinds on `Abort::Stop` (never `Abort::Cancel`), the completed scout witness `(moves[i], v)` is committed via `on_best` (and propagated to `live_best` / `best.mv` inside `iterate`'s `mpc-end` loop) before re-throwing `Abort::Stop`.
  - In `solve_root`, both `Exact` and `mpc-end` confirm paths preserve a completed scout fail-high witness on `Abort::Stop` via `CommitSolveBest`, while preserving `Wld` exact-window semantics and never overwriting an already-proven win/exact result with an unproven bound.
- **Parallel `WaveSplitNode` root wave stop ([ybwc_impl.hpp](../Stello.Cpp/src/search/ybwc_impl.hpp)):**
  - When a parallel root scout wave unwinds on `Abort::Stop`, `WaveSplitNode` invokes `commit_top_wave_fail_high_on_stop` to publish the highest-scoring completed wave fail-high witness (`v > best_score`) before unwinding; if a confirming wide `child_window` re-search inside `WaveSplitNode` unwinds on `Abort::Stop`, the completed scout witness is likewise committed before propagating `Abort::Stop`.
- **Clang-CL Windows FH4 ASan unwind safety:**
  - Under `clang-sanitized` (`-fsanitize=address,undefined` on Windows), throwing any exception from inside a `catch` funclet crashes `VCRUNTIME140.dll`. All three root wide-re-search catch sites (`search_root`, `solve_root`, `WaveSplitNode`) therefore capture `std::optional<Abort> wide_abort;` inside `catch (Abort a)` and re-throw via `STELLO_RETURN_ABORT_*(*wide_abort)` only *after* exiting the `catch` block (`clang-sanitized` verified `3/3` with `0` findings).
- **Regression tests:** Added `phase7_p3_item6_root_scout_witness_preserved_on_wide_abort_1t` ([search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp)) and `phase7_p3_item6_wave_split_root_scout_witness_8t` ([threads_tests.cpp](../Stello.Cpp/tests/threads_tests.cpp)), bringing `stello_tests` from `80` to **`82`**.

### 3. Gate M7 Timed Validation (`mid-quality` & `starts-v6.txt` Matches)

- **`mid-quality` (`300` exact-labeled positions, `1t`, `--workers 8`, [p3_item6_qual.md](benchmark-results/p3_item6_qual.md)):**
  - `200 ms/move`: average disc loss **`0.51 → 0.43`** (**paired `+0.08 ± 0.07`**, 95 % CI > 0), best-move rate **`85.0 % → 87.3 %`**, solved **`10.0 % → 10.7 %`** (`26e`: `0.78 → 0.58` loss, `80.0 % → 85.0 %` best; `24e`: `0.18 → 0.14` loss, `93.0 % → 95.0 %` best).
  - `1,000 ms/move`: average disc loss **`0.17 → 0.15`** (**paired `+0.03 ± 0.03`**), best-move rate **`94.3 % → 95.3 %`**, solved **`55.7 % → 56.0 %`** (`26e`: `0.16 → 0.10` loss, `95.0 % → 97.0 %` best).
- **Paired `starts-v6.txt` matches (`hash-bits=19`, `book=off`, `--workers 8` for `1t`, `--workers 1` for `8t`):**

| Match | Condition | Games | Score (`B` = Phase 3) | W / D / L (`B`) | Elo (95 % CI) | LOS | Pair-Disc W/D/L (Score / Elo) | Avg Depth (`A / B`) | First Solve (`A / B`) | NPS (`A / B`) | Report |
|---|---|---:|---|---|---|---:|---|---|---|---|---|
| **Gate M7 #1:** Item 6 vs control | `500 ms 1t` | 1,174 | **`606.5 / 1,174` (`51.7 %`)** | `+436 =341 −397` | **`+12` (`+1` to `+22`)** | **98.7 %** | `+147 =345 −95` (**`54.4 %` / `+31`**, CI `51.9 %–57.0 %`) | `25.84 / 25.89` | `24.0 / 24.1` | `43.92M / 44.03M` | [match_p3_item6_500ms_1t.md](benchmark-results/match_p3_item6_500ms_1t.md) |
| **Gate M7 #2:** Item 6 vs control | `2,000 ms 1t` | 600 | **`305.5 / 600` (`50.9 %`)** | `+203 =205 −192` | **`+6`** (`-5` to `+17`) | **87.1 %** | `+48 =211 −41` (**`51.2 %` / `+8`**, CI `48.1 %–54.3 %`) | `29.14 / 29.17` | `26.0 / 26.0` | `50.27M / 50.29M` | [match_p3_item6_2000ms_1t.md](benchmark-results/match_p3_item6_2000ms_1t.md) |
| **Gate M7 #3 (clean switch-free):** Phase 3 vs frozen Phase 2 | `500 ms 8t` | 600 | **`315.5 / 600` (`52.6 %`)** | `+212 =207 −181` | **`+18` (`+1` to `+35`)** | **98.2 %** | `+108 =117 −75` (**`55.5 %` / `+38`**, CI `51.1 %–59.9 %`) | `29.46 / 29.52` | `26.8 / 26.8` | `335.71M / 336.86M` | [match_p3_vs_p2_500ms_8t.md](benchmark-results/match_p3_vs_p2_500ms_8t.md) |

### 4. Phase 3 vs `v6.0-ref/` & `v7.0-phase2/` — All 24 Native Suites (`Plans/benchmark-results/v7.0-phase3/`)

Recorded on `clang-release\stello_engine.dll` (`hash-bits=19`, all `13` single-thread suites verified **100 % exact 6-field parity** vs `Plans/benchmark-results/v7.0-phase2/`):

| Benchmark | Threads | Passes | Nodes | `v6.0-ref` Time | Phase 2 Time | Phase 3 Time | vs `v6.0-ref` | vs Phase 2 | Phase 3 Speed | Parity / Scaling (`Nt/1t - 1` Inf vs `v6.0`) | File |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|---|
| `midgame-depth10` | 1 | 3 | 2,775,295 | 0.126 s | 0.125 s | 0.129 s | -2.13 % | -2.79 % | 21.57M nps | 100 % exact | [midgame-depth10.json](benchmark-results/v7.0-phase3/midgame-depth10.json) |
| `midgame-depth12` | 1 | 3 | 6,450,433 | 0.293 s | 0.281 s | 0.298 s | -1.65 % | -5.42 % | 21.68M nps | 100 % exact | [midgame-depth12.json](benchmark-results/v7.0-phase3/midgame-depth12.json) |
| `midgame-depth14` | 1 | 3 | 15,522,566 | 0.677 s | 0.662 s | 0.686 s | -1.35 % | -3.59 % | 22.62M nps | 100 % exact | [midgame-depth14.json](benchmark-results/v7.0-phase3/midgame-depth14.json) |
| `midgame-depth16` | 1 | 3 | 30,782,396 | 1.336 s | 1.308 s | 1.355 s | -1.42 % | -3.53 % | 22.71M nps | 100 % exact | [midgame-depth16.json](benchmark-results/v7.0-phase3/midgame-depth16.json) |
| `midgame-depth16-8t` | 8 | 3 | 43,936,070 | 0.516 s | 0.514 s | 0.536 s | -3.77 % | -4.10 % | 81.97M nps | 2.53× (+42.7 % vs `v6` +41.9 %) | [midgame-depth16-8t.json](benchmark-results/v7.0-phase3/midgame-depth16-8t.json) |
| `midgame-depth16-16t` | 16 | 3 | 54,704,808 | 0.552 s | 0.498 s | 0.533 s | +3.59 % | -6.54 % | 102.65M nps | 2.54× (+77.7 % vs `v6` +94.5 %) | [midgame-depth16-16t.json](benchmark-results/v7.0-phase3/midgame-depth16-16t.json) |
| `midgame-random-depth8` | 1 | 3 | 9,198,379 | 0.431 s | 0.428 s | 0.443 s | -2.83 % | -3.46 % | 20.75M nps | 100 % exact | [midgame-random-depth8.json](benchmark-results/v7.0-phase3/midgame-random-depth8.json) |
| `midgame-handover-depth12` | 1 | 3 | 275,599,791 | 3.336 s | 3.298 s | 3.258 s | **+2.38 %** | +1.23 % | 84.59M nps | 100 % exact | [midgame-handover-depth12.json](benchmark-results/v7.0-phase3/midgame-handover-depth12.json) |
| `deep24-depth16` | 1 | 3 | 12,479,192 | 0.533 s | 0.533 s | 0.541 s | -1.47 % | -1.55 % | 23.06M nps | 100 % exact | [deep24-depth16.json](benchmark-results/v7.0-phase3/deep24-depth16.json) |
| `deep24-depth16-8t` | 8 | 3 | 17,371,826 | 0.196 s | 0.174 s | 0.186 s | **+5.27 %** | -6.40 % | 93.38M nps | 2.91× (+39.2 % vs `v6` +44.2 %) | [deep24-depth16-8t.json](benchmark-results/v7.0-phase3/deep24-depth16-8t.json) |
| `deep24-depth18` | 1 | 3 | 23,130,229 | 0.981 s | 0.972 s | 1.007 s | -2.55 % | -3.43 % | 22.97M nps | 100 % exact | [deep24-depth18.json](benchmark-results/v7.0-phase3/deep24-depth18.json) |
| `deep24-depth18-8t` | 8 | 3 | 32,270,472 | 0.328 s | 0.309 s | 0.335 s | -2.18 % | -7.56 % | 96.38M nps | 3.01× (+39.5 % vs `v6` +38.7 %) | [deep24-depth18-8t.json](benchmark-results/v7.0-phase3/deep24-depth18-8t.json) |
| `deep24-depth20` | 1 | 3 | 49,158,594 | 2.107 s | 2.063 s | 2.146 s | -1.82 % | -3.85 % | 22.91M nps | 100 % exact | [deep24-depth20.json](benchmark-results/v7.0-phase3/deep24-depth20.json) |
| `deep24-depth20-8t` | 8 | 3 | 58,104,627 | 0.547 s | 0.566 s | 0.569 s | -3.83 % | -0.46 % | 102.10M nps | 3.77× (+18.2 % vs `v6` +14.8 %) | [deep24-depth20-8t.json](benchmark-results/v7.0-phase3/deep24-depth20-8t.json) |
| `deep24-depth22` | 1 | 3 | 90,977,313 | 3.890 s | 3.831 s | 3.986 s | -2.40 % | -3.89 % | 22.82M nps | 100 % exact | [deep24-depth22.json](benchmark-results/v7.0-phase3/deep24-depth22.json) |
| `deep24-depth22-8t` | 8 | 3 | 110,426,670 | 1.015 s | 0.945 s | 1.008 s | +0.62 % | -6.27 % | 109.52M nps | 3.95× (+21.4 % vs `v6` +26.1 %) | [deep24-depth22-8t.json](benchmark-results/v7.0-phase3/deep24-depth22-8t.json) |
| `ffo-40-49` | 1 | 1 | 653,161,200 | 9.245 s | 8.839 s | 8.870 s | **+4.23 %** | -0.35 % | 73.64M nps | 100 % exact | [ffo-40-49.json](benchmark-results/v7.0-phase3/ffo-40-49.json) |
| `ffo-40-49-8t` | 8 | 1 | 706,657,136 | 1.678 s | 1.604 s | 1.573 s | **+6.66 %** | +1.97 % | 449.13M nps | 5.64× (+8.2 % vs `v6` +8.1 %) | [ffo-40-49-8t.json](benchmark-results/v7.0-phase3/ffo-40-49-8t.json) |
| `ffo-40-49-16t` | 16 | 1 | 788,754,039 | 1.463 s | 1.388 s | 1.438 s | **+1.74 %** | -3.43 % | 548.66M nps | 6.17× (+20.8 % vs `v6` +15.8 %) | [ffo-40-49-16t.json](benchmark-results/v7.0-phase3/ffo-40-49-16t.json) |
| `ffo-50-59` | 1 | 1 | 13,688,826,403 | 214.464 s | 203.612 s | 204.760 s | **+4.74 %** | -0.56 % | 66.85M nps | 100 % exact | [ffo-50-59.json](benchmark-results/v7.0-phase3/ffo-50-59.json) |
| `ffo-50-59-8t` | 8 | 1 | 15,007,618,887 | 33.087 s | 30.690 s | 31.589 s | **+4.74 %** | -2.85 % | 475.08M nps | 6.48× (+9.6 % vs `v6` +9.2 %) | [ffo-50-59-8t.json](benchmark-results/v7.0-phase3/ffo-50-59-8t.json) |
| `ffo-50-59-15t` | 15 | 1 | 15,638,380,498 | 27.439 s | 26.925 s | 26.138 s | **+4.98 %** | **+3.01 %** | 598.31M nps | 7.83× (+14.2 % vs `v6` +13.8 %) | [ffo-50-59-15t.json](benchmark-results/v7.0-phase3/ffo-50-59-15t.json) |
| `ffo-50-59-16t` | 16 | 1 | 15,859,737,668 | 27.524 s | 25.671 s | 25.934 s | **+6.13 %** | -1.02 % | 611.53M nps | 7.90× (+15.9 % vs `v6` +17.8 %) | [ffo-50-59-16t.json](benchmark-results/v7.0-phase3/ffo-50-59-16t.json) |
| `endgame-random-14-24` | 1 | 1 | 18,867,498,995 | 221.429 s | 210.630 s | 211.639 s | **+4.63 %** | -0.48 % | 89.15M nps | 100 % exact | [endgame-random-14-24.json](benchmark-results/v7.0-phase3/endgame-random-14-24.json) |

*Note: Item 6 executes strictly on the `Abort::Stop` cold unwind path and is never entered during fixed-depth or exact `Solve` runs (100 % exact 6-field parity on all 13 `1t` suites). Small single-session wall-time differences vs `v7.0-phase2/` reflect separate-session ambient/thermal variance; same-session head-to-head NPS in the timed matches was identical (`44.03M` vs `43.92M` at `500 ms 1t`, `50.29M` vs `50.27M` at `2 s 1t`, `336.86M` vs `335.71M` at `500 ms 8t`).*

### 5. WebAssembly Phase 3 ST/MT Artifact Sizes & Warmed Node.js Benchmarks

- **Artifact sizes (raw / gzip `-9` / brotli `-11`):**
  - `Stello.Web/wwwroot/engine/stello_wasm.js`: `10,543` / `2,757` / `2,459` B *(unchanged)*
  - `Stello.Web/wwwroot/engine/stello_wasm_bg.wasm`: `9,277,920` / `9,024,892` / `8,997,596` B *(+1.0 KiB brotli vs Phase 2)*
  - `Stello.Web/wwwroot/engine-mt/stello_wasm.js`: `10,543` / `2,757` / `2,459` B *(unchanged)*
  - `Stello.Web/wwwroot/engine-mt/stello_wasm_bg.wasm`: `9,313,334` / `9,039,268` / `9,008,894` B *(+1.2 KiB brotli vs Phase 2)*
- **Warmed Node.js `v24.19.0` benchmarks (`hash-bits=19`, `best / median`):**

| Variant | `mid-d10` (100 pos, `2,775,295` N `1t`) | `mid-d12` (100 pos, `6,450,433` N `1t`) | `ffo-40-44` (5 pos, `101,050,301` N `1t`) |
|---|---|---|---|
| `ST 1t` (`engine`) | `181.5 / 184.4 ms` (`15.29M / 15.05M` nps) | `427.5 / 431.6 ms` (`15.09M / 14.95M` nps) | `2,189.8 / 2,192.5 ms` (`46.15M / 46.09M` nps) |
| `MT 1t` (`engine-mt`) | `181.9 / 184.9 ms` (`15.26M / 15.01M` nps) | `427.2 / 431.2 ms` (`15.10M / 14.96M` nps) | `2,193.2 / 2,197.1 ms` (`46.08M / 45.99M` nps) |
| `MT 4t` (`engine-mt`) | `116.6 / 124.2 ms` (`3.98M` N, `34.14M` nps) | `233.0 / 247.6 ms` (`8.52M` N, `36.56M` nps) | `684.3 / 689.2 ms` (`104.14M` N, `152.19M` nps) |

### 6. Gate M7 Final Post-Edit Verification

- All `5` C++ presets (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized`): **`0` compiler/linker warnings**, **`3/3` CTest targets passed (`82/82` `stello_tests`, `stello_cli_version`, `stello_cli_microbench`; `0` ASan/UBSan findings)**.
- `llvm-objdump -d`: **`zmm = 0`** across all `9` native binaries (`clang-release`, `clang-native`, `msvc-release`, `msvc-native` `.exe`/`.dll`, and rebuilt `windows-ffi\stello_engine.dll`).
- `.NET` Release build & tests (`dotnet test Stello.Net/Stello.Net.slnx -c Release -warnaserror -p:NuGetAudit=false -p:StelloWasmThreads=required`, with `-p:NuGetAudit=false` solely for an external `NU1903` NuGet advisory on `Microsoft.Extensions.Validation 10.0.12` in `external/GameShell`): **`0` C#/MSBuild warnings, `0` errors**; `Stello.Engine.Tests` **`539/539`** (all `105` `stello-v3-signatures.txt` unchanged), `Stello.Net.Tests` **`129/129`**, `Egaroucid.Engine.Tests` **`133` passed / `8` skipped**.
- WASM Node.js tests (`engine.test.mjs`, `engine-mt.test.mjs`): **`20/20`** passed.

---

## Phase 4: The Endgame (`Gate EG7` & `Edax AVX` Checkpoint #2)

*(Gate EG7 & Edax AVX Progress Checkpoint #2 complete: all `8` Phase 4 endgame items were isolated behind a temporary `SearchOptions` bitmask (`opt=p4=`) on idle 7800X3D against frozen Phase 3 (`Stello.Cpp/ref/stello_engine_v7_p3.dll`, SHA-256 `79FDE293F9BFDC0AEDC351A0A1EF7E0F84DA4EDB81CC2721087C2E81E4B100DC`, Tier 2 `stello-eval.bin` fixed); **6 items / sub-items accepted** (`Item 1a`, `Item 1b`, `Item 4`, `Item 5a`, `Item 6`, `Item 7a`, `Item 7b`) and **4 items / sub-items rejected & cleanly reverted** (`Item 2`, `Item 3`, `Item 5b`, `Item 8`); all temporary `p4` switches and telemetry stripped; `3` new Gate EG7 unit tests added (`85/85` `stello_tests`); `100/100` `midgame.txt` signatures & `persistent_engine_ages_full_table_across_game_positions` (`1,104,101`) untouched, with ONLY the `5` `ffo-40-59.txt 40..44 solve` lines updated (`101,050,301 → 93,570,805`, `-7.40 %` N, 100 % cross-tier `Portable`/`V3`/`V4`/WASM parity); **10-for-10 same-session interleaved native wins vs frozen Phase 3** (`+6.07 %` / `+11.05 %` / `+7.81 %` on `FFO #40–49` `1t/8t/16t`, `+5.00 %` / `+4.47 %` / `+3.19 %` on `FFO #50–59` `1t/8t/16t`, **`+13.04 %` / `+12.78 %`** on `endgame-random-14-24` `1t/8t`, `+5.75 %` on `endgame-random-pass 1t`, and `+6.07 %` to `+7.61 %` on WASM `ffo-40-44` `ST 1t`/`MT 1t`/`MT 4t`); **Gate EG7 timed validation vs frozen Phase 3** scored **`595.5 / 1,174` (`50.7 %`, `+5` Elo, LOS `90.7 %`, pair-disc `52.4 %` / `+17` Elo, first solve `24.0 → 24.3`)**; **Edax AVX Checkpoint #2** reached **`599.0 / 1,174` (`51.0 %`, `+7` Elo [`+12` vs `v6.0`], pair-disc `53.5 %` / `+24` Elo)** at `500 ms 8t` and **`620.0 / 1,174` (`52.8 %`, `+20` Elo `[+6..+34]`, LOS `99.7 %`, pair-disc `55.1 %` / `+36` Elo)** at `500 ms 1t`; and cumulative **engine-only** Phases 1–4 vs `Stello 6.0` (zero eval weight changes yet!) achieved **`612.5 / 1,174` (`52.2 %`, `+15` Elo, LOS `99.6 %–99.8 %`)** at BOTH `500 ms 8t` (`+34` pair-disc Elo) and `500 ms 1t` (`+28` pair-disc Elo)!)*

### 1. Isolated Candidate Evaluation Ledger (Items 1–8)

Every item was isolated behind `opt=p4=` (zero instrumentation during timing or matches, `clang-release`, `hash-bits=19`, `book=off`, `100 %` exactness verified across all suites):

| Item | Candidate | Verdict | Non-Timed Telemetry / Diagnostic Evidence | Isolated Interleaved & Timed Results (`vs p4=0`) |
|---|---|---|---|---|
| **1a** | Worker-local `LocalTable` writes during selective stages `<= SEL_END_LOCAL_EMPTIES` (`13e`, `end_local`) | **Accepted** | `FFO #40–49 1t`: selective writes `0 → 4,156,542`, `LocalTable` hits **`6,144,299 → 6,534,973` (`+390,674` / `+6.36 %`)**, evictions `78.45M → 82.59M` | `FFO #40–49`: `1t` `+1.52 %` (`-3.13 %` N), `8t` `+6.22 %` (`-5.59 %` N), `16t` `+4.51 %`; `random-pass 1t`: `+0.92 %` (`-1.48 %` N); `FFO #50–59 8t`: `+0.65 %` (`-2.62 %` N) |
| **1b** | Shared TT `< 14e` (`SEL_END_MPC_MIN_EMPTIES`): require `SEL_EXACT` on reads/ETC & publish completed `< 14e` exits as `SEL_EXACT` | **Accepted** *(synergizes with `1a`)* | `FFO #40–49 1t`: `< 14e` `SEL_EXACT` stores `0 → 271,882`, `< 14e` child ETC cutoffs **`6,516 → 14,562` (`2.23×`)** | `1b` alone: `FFO #40–49` `1t` `+3.20 %` (`-4.02 %` N), `8t` `+5.44 %`, `16t` `+4.35 %`; `random-pass` `+2.78 %`; `FFO #50–59` `8t` `+4.58 %`, `1t` `198.7 s` (`+3.05 %`). **`1a+1b` combined:** `FFO #40–49` **`+4.56 %` `1t` (`-6.82 %` N), `+8.49 %` `8t`, `+7.38 %` `16t`**; `random-pass` **`+4.72 %`**; `FFO #50–59` `1t` **`196.3 s` (`+4.31 %`, `-3.60 %` N, beating `1b` alone by `+1.22 %`)**, `8t` `+3.01 %` (`-5.36 %` N) |
| **2** | Centre `try_end_probcut` on attainable even margins (`b_even - 1` / `a_even + 1`) | **Rejected** *(reverted)* | `try_end_probcut` cuts are heavily high-cut asymmetric: `19.5 : 1` on `FFO #40–49` (`19,845` hi vs `1,017` lo), `21.5 : 1` on `midgame-exact-24e` (`317,066` vs `14,747`), `25.0 : 1` on `endgame-23-25` (`420,275` vs `16,835`); shifting odd-alpha high cuts down by `1` disc loosened `~95 %` of cuts | Won `FFO #40–49` (`+2.58 %` `1t`, `+8.72 %` `8t`), flat `random-pass` (`+0.06 %`), **regressed `FFO #50–59`** (`8t` `-0.81 %` / `+1.38 %` N; `1t` **`-1.84 %` / `+3.49 %` N**, `14.167B` vs `13.689B`) and **regressed `mid-quality` `1,000 ms`** (`0.15 → 0.18` discs, `-0.03 ± 0.03`, best `95.3 % → 94.3 %`) |
| **3** | Conditional Stage 3 in `Solve` (`23–25e`) on Stage 1/2 disagreement | **Rejected** *(reverted)* | Stage 1 vs 2 disagreement rates: `FFO #40–49` `0 / 6`; `midgame-exact-24e` (`100` game-like `24e` roots) `6 / 100` `mv_diff` (`6.0 %`), `2 / 100` `jump >= 4`; `endgame-23-25` (`60` independent random `23–25e` roots) `3 / 60` `mv_diff` (`5.0 %`), `1 / 60` `jump >= 4` | Always `{1,2,3}` regressed all panels (`midgame-exact-24e 1t` `-0.87 %`, `endgame-23-25 8t` `-4.45 %`, `FFO #40–49 1t` `-1.70 %`); conditional `mv_diff` / `mv_diff \|\| jump>=4` regressed `midgame-exact-24e` (`+0.25 %` N, `-0.12 % / 0.00 %` time), flat on `endgame-23-25 8t` (`+0.30 % / 0.00 %`), `0` triggers on `FFO #40–49` |
| **4** | Two-entry `SEL_EXACT` root witness reuse + sound `solve_root` exit store (`max_skipped_hi` guard) | **Accepted** | Warm-TT replay (`20` game-like `24e` games, `hb=19`, `0` exact mismatches vs cold `Solve`): `2`-engine `500 ms 1t` **`251 / 480` turns** certified in `1` node (`-2.61 %` ms, `-2.53 %` N); `8t` **`258 / 480`** (`-5.28 %` ms, `-3.11 %` N); single-engine `Solve` `24e→14e` **`180 / 180` follow-up turns** (`-4.28 %` ms, `-4.97 %` N) + **`20 / 20` same-root re-queries in `20` nodes (`0.0 ms` vs `963,658` N)** | Cold `FFO #40–49 1t`: `0` node change (`653,161,200` N), `10/10` exact. `40`-game `15 s/g 1t` screen: `52.5 %` (`21/40`, `7.2 → 7.1 s/g`, `0` overruns). Soundness guard `max_skipped_hi` ensures skipped `root_bounds` moves never under-clamp fail-low root stores |
| **5a** | `LocalTable` `count == 1` pre-probe before recursing (`end_local`) | **Accepted** | Compact 9-line probe in `end_local` `else` branch; amplifies `1a` selective `LocalTable` writes | Isolated: `endgame-random-low` `-0.28 %` N; `FFO #40–49` `1t` `-0.27 %` N (`-0.34 %` mean), `16t` **`+1.13 %` (`-1.51 %` N)**; `random-pass 1t` **`+0.78 %` (`-0.41 %` N)**; `random-14-24 8t` `0.00 %` (`-0.20 %` N); `FFO #50–59 8t` **`+1.15 %` (`-0.91 %` N)**. Combined `507` (with `5a`) beat `475` (without `5a`) on **5/5 suites** (`FFO #40–49` `1t/8t/16t`, `random-pass`, `FFO #50–59 8t` `+5.82 %` vs `+3.52 %`) |
| **5b** | `LocalTable::set` same-board bound merge (`exact` & `interval`) | **Rejected** *(reverted)* | Direct-mapped 1,024-entry row evicts before a second aspiration re-reaches the same `<= 12e` child | Saved only **`37` nodes out of `653.16M`** on `FFO #40–49 1t` (`0.000006 %`, `-0.13 % / -0.16 %` time) and `325` out of `617.81M` on `random-pass` (`0.00005 %`) |
| **6** | True `empties3` mask `(1ULL<<p0)\|(1ULL<<p1)\|(1ULL<<p2)` in `last3_fast` & `last3_fast_xmm` | **Accepted** | Drops stale 4-empty stack parameter (`empties4`) from both scalar `last3_fast` and vector `last3_fast_xmm` (keeping `Kernel::last3` 7-arg test wrapper); `100 %` identical `650,759,095` N across `Portable`/`V3`/`V4` | `endgame-random-low` `-1.40 %` N (`+0.44 %`); `FFO #40–49` `1t` **`+1.00 %` `v4` / `+0.99 %` `v3` (`-0.37 %` N)**, **`+1.63 %` `8t` (`+2.21 %` med)**, **`+1.76 %` `16t` (`+2.21 %` med)**; `random-pass 1t` **`+1.05 %` (`+1.46 %` med, `+1.0 %` NPS)**; `random-14-24 8t` **`+1.79 %` (`-1.17 %` N)**; `FFO #50–59 8t` `+0.75 %–+1.10 %` NPS on both pairs |
| **7a** | `solve_root` fail-low ordering guard, `apply_solve_best` `proven_lower` guard, `dom_hi = root_hi`, `min(65, root_hi + 1)` | **Accepted** *(prerequisite for `7b`)* | Fail-low `improvements` scrambles suppressed: `2` on `FFO #40–49 1t`, `10` on `midgame-exact-24e`, `4` on `endgame-23-25`, **`257`** on `endgame-random-pass 1t`; closes fail-low `WinLossDraw` overwrite, skipped-move `dom_hi`, and `+64`/`root_hi` `beta` bugs | `FFO #40–49 1t` identical `653,161,200` N, `8t` `+0.61 %` (`-0.46 %` N), `random-pass 1t` `+1.15 %`, `FFO #50–59 8t` `+0.49 %` (`-0.52 %` N) |
| **7b** | Unconditional `root_stab_lo/hi` + Stage-4-seeded Pass-2 `Exact` `±2` aspiration on timed modes (`on top of 7a`) | **Accepted** | Cold `Solve` (`FFO #40–49 1t`): `0` node change (`653,161,200` N); retains `ScoreKind::WinLossDraw` on `Abort::Stop` until window closes | `mid-quality 1t`: `200 ms` `196 → 187 ms`, `24e` solved `27.0 % → 29.0 %` (loss `0.00 ± 0.00`). **`mid-quality 8t`:** `200 ms` avg loss **`0.17 → 0.11`** (`+0.05 ± 0.08`), best `95.0 % → 95.7 %` (`28e` `88 % → 91 %`); `1,000 ms` avg loss **`0.06 → 0.05`** (`+0.01 ± 0.01`), `26e` `512 → 499 ms`, `24e` `180 → 176 ms`. `500 ms 1t` (`1,174` g): `50.0 %` (`0` Elo, pair-disc `+1` Elo). `15 s/g 1t` (`200` g): **`101.5 / 200` (`50.8 %`, `+5` Elo, LOS `75.4 %`, pair-disc `+10` Elo, `0` overruns)** |
| **8** | Bypass `end_deep` ordering when `undone == 0` or `popcount(undone) == 1` | **Rejected** *(reverted)* | `FFO #40–49 1t`: `d0` `1.56 %` (`1,537` rem0, `13,178` rem1 vs `930,546` rem2+), `d1+` `0.87 %`; `random-pass`: `4.19 %` / `2.51 %` | Saved only `4,646` nodes out of `653.16M` (`0.0007 %`, `-0.23 %` time) on `FFO #40–49 1t` and `396` nodes on `random-pass` (`+0.17 %`); `random-14-24 8t` `-0.75 %`, `FFO #50–59 8t` `-0.95 %` |

### 2. Combined Additive Check, Gate EG7 Invariants & Updated Signatures

- **Combined additive interaction check (`p4=0` vs `475` [without `5a`] vs `507` [with `5a`]):** `507` beat `475` on all 5 checked suites (`FFO #40–49` `1t` `+6.27 %` vs `+6.06 %`, `8t` `+8.06 %` vs `+7.73 %`, `16t` `+8.95 %` vs `+7.09 %`; `random-pass 1t` `+6.50 %` vs `+5.55 %`; `FFO #50–59 8t` `+5.82 %` vs `+3.52 %`), confirming positive synergy between `1a`, `1b`, `5a`, and `6`.
- **Gate EG7 unit tests added ([search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp), `82 → 85` tests):**
  1. `phase7_p4_item1b_below_14e_requires_sel_exact_and_publishes_sel_exact`: verifies preloaded selective (`selectivity < SEL_EXACT`) `< 14e` root and child ETC entries are ignored by both exact and selective callers, and completed `< 14e` exits publish `SEL_EXACT`.
  2. `phase7_p4_item4_two_entry_root_certificate_and_guards`: verifies `nodes == 1` exact re-query certificates in `Solve` and `TimePerMove`, rejection of conflicting child `upper != -U`, pass-child (`legal_moves(child) == 0`) fallback, `FixedDepth` & `only_moves` (`root_restricted`) bypass, and pre-cancelled `StopSignal` handling.
  3. `phase7_p4_item7ab_fail_low_preserves_wld_witness_and_boundary_64`: verifies interrupted Pass-2 `Exact` fail-lows preserve the existing `WinLossDraw` winning `best.mv` without scrambling `root_moves`, exact `+64` wipeout solving (`beta = min(65, root_hi + 1)`), and cross-tier (`Portable`/`V3`/`V4`) low-empty differential parity vs `exact_minimax`.
- **Deterministic signatures ([stello-v3-signatures.txt](../Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt)):** All `100/100` `midgame.txt` lines and `persistent_engine_ages_full_table_across_game_positions` (`1,104,101` nodes) are **100 % unchanged**; **only** the `5` `ffo-40-59.txt 40..44 solve` node counts were updated (`101,050,301 → 93,570,805`, **`-7.40 %` N**, exact moves/scores/kinds/depths unchanged and `100 %` node-identical across `Portable`, `V3`, `V4`, and WASM `ST`/`MT1`).

### 3. Same-Session Symmetric Interleaved Native Comparisons vs Frozen Phase 3 (`stello_engine_v7_p3.dll`)

Back-to-back symmetric interleaved `A/B` & `B/A` runs on idle 7800X3D (`clang-release`, `hash-bits=19`, `100 %` exact across every suite — **10-for-10 clean sweep**):

| Suite | Threads | Pairs | Frozen Phase 3 Time (`Nodes`) | Phase 4 Time (`Nodes`) | Speed Delta | Node Delta |
|---|---:|---:|---|---|---:|---:|
| `endgame-random-low` | 1 | 3 | `0.080 s` (`6,744,489`) | **`0.079 s`** (`6,670,647`) | **`+0.84 %`** | `-1.09 %` |
| `endgame-random-pass` | 1 | 3 | `6.696 s` (`617,808,266`) | **`6.331 s`** (`580,878,989`) | **`+5.75 %`** | `-5.98 %` |
| `ffo-40-49` | 1 | 3 | `8.873 s` (`653,161,200`) | **`8.365 s`** (`604,458,453`) | **`+6.07 %`** | `-7.46 %` |
| `ffo-40-49` | 8 | 3 | `1.588 s` (`713,819,517`) | **`1.430 s`** (`657,021,852`) | **`+11.05 %`** | `-7.96 %` |
| `ffo-40-49` | 16 | 3 | `1.390 s` (`763,959,300`) | **`1.290 s`** (`711,116,857`) | **`+7.81 %`** | `-6.92 %` |
| `ffo-50-59` | 1 | 1 | `207.900 s` (`13,688,826,403`) | **`198.000 s`** (`13,007,424,744`) | **`+5.00 %`** | `-4.98 %` |
| `ffo-50-59` | 8 | 2 | `31.550 s` (`15,048,332,034`) | **`30.200 s`** (`14,232,546,988`) | **`+4.47 %`** | `-5.42 %` |
| `ffo-50-59` | 16 | 2 | `25.900 s` (`15,892,213,681`) | **`25.100 s`** (`15,140,071,051`) | **`+3.19 %`** | `-4.73 %` |
| `endgame-random-14-24` | 1 | 1 | `210.600 s` (`18,867,498,995`) | **`186.300 s`** (`16,080,587,433`) | **`+13.04 %`** | **`-14.77 %`** |
| `endgame-random-14-24` | 8 | 2 | `40.150 s` (`21,603,629,753`) | **`35.600 s`** (`18,747,759,385`) | **`+12.78 %`** | **`-13.22 %`** |

### 4. Phase 4 vs `v6.0-ref/` & `v7.0-phase3/` — All 24 Native Suites (`Plans/benchmark-results/v7.0-phase4/`)

Recorded on staged `clang-release\stello_engine.dll` (`hash-bits=19`, `100 %` exact 6-field parity on all `12` pure-midgame `1t` suites; `midgame-handover-depth12` reaches `<= 7e` leaf handover and cuts `-1.32 %` nodes with identical moves/scores):

| Benchmark | Threads | Passes | Nodes | `v6.0-ref` Time | Phase 3 Time | Phase 4 Time | vs `v6.0-ref` | vs Phase 3 | Phase 4 Speed | Parity / Scaling (`Nt/1t - 1` Inf vs `v6.0`) | File |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|---|
| `midgame-depth10` | 1 | 3 | 2,775,295 | 0.126 s | 0.129 s | 0.134 s | -6.04 % | -3.99 % | 20.71M nps | 100 % exact | [midgame-depth10.json](benchmark-results/v7.0-phase4/midgame-depth10.json) |
| `midgame-depth12` | 1 | 3 | 6,450,433 | 0.293 s | 0.298 s | 0.305 s | -3.91 % | -2.30 % | 21.18M nps | 100 % exact | [midgame-depth12.json](benchmark-results/v7.0-phase4/midgame-depth12.json) |
| `midgame-depth14` | 1 | 3 | 15,522,566 | 0.677 s | 0.686 s | 0.691 s | -2.08 % | -0.74 % | 22.45M nps | 100 % exact | [midgame-depth14.json](benchmark-results/v7.0-phase4/midgame-depth14.json) |
| `midgame-depth16` | 1 | 3 | 30,782,396 | 1.336 s | 1.355 s | 1.352 s | -1.20 % | +0.22 % | 22.76M nps | 100 % exact | [midgame-depth16.json](benchmark-results/v7.0-phase4/midgame-depth16.json) |
| `midgame-depth16-8t` | 8 | 3 | 44,997,934 | 0.516 s | 0.536 s | 0.541 s | -4.66 % | -0.92 % | 83.18M nps | 2.50× (+46.2% vs `v6` +41.9%) | [midgame-depth16-8t.json](benchmark-results/v7.0-phase4/midgame-depth16-8t.json) |
| `midgame-depth16-16t` | 16 | 3 | 56,201,413 | 0.552 s | 0.533 s | 0.521 s | **+5.92 %** | +2.25 % | 107.84M nps | 2.60× (+82.6% vs `v6` +94.5%) | [midgame-depth16-16t.json](benchmark-results/v7.0-phase4/midgame-depth16-16t.json) |
| `midgame-random-depth8` | 1 | 3 | 9,198,379 | 0.431 s | 0.443 s | 0.450 s | -4.20 % | -1.41 % | 20.46M nps | 100 % exact | [midgame-random-depth8.json](benchmark-results/v7.0-phase4/midgame-random-depth8.json) |
| `midgame-handover-depth12` | 1 | 3 | 271,968,868 | 3.336 s | 3.258 s | 3.212 s | **+3.84 %** | **+1.42 %** | 84.66M nps | 100 % exact (-1.32 % N) | [midgame-handover-depth12.json](benchmark-results/v7.0-phase4/midgame-handover-depth12.json) |
| `deep24-depth16` | 1 | 3 | 12,479,192 | 0.533 s | 0.541 s | 0.535 s | -0.28 % | +1.22 % | 23.34M nps | 100 % exact | [deep24-depth16.json](benchmark-results/v7.0-phase4/deep24-depth16.json) |
| `deep24-depth16-8t` | 8 | 3 | 16,101,060 | 0.196 s | 0.186 s | 0.177 s | **+10.43 %** | **+4.90 %** | 90.79M nps | 3.01× (+29.0% vs `v6` +44.2%) | [deep24-depth16-8t.json](benchmark-results/v7.0-phase4/deep24-depth16-8t.json) |
| `deep24-depth18` | 1 | 3 | 23,130,229 | 0.981 s | 1.007 s | 0.991 s | -0.99 % | +1.60 % | 23.34M nps | 100 % exact | [deep24-depth18.json](benchmark-results/v7.0-phase4/deep24-depth18.json) |
| `deep24-depth18-8t` | 8 | 3 | 30,392,400 | 0.328 s | 0.335 s | 0.315 s | **+3.85 %** | **+6.16 %** | 96.36M nps | 3.14× (+31.4% vs `v6` +38.7%) | [deep24-depth18-8t.json](benchmark-results/v7.0-phase4/deep24-depth18-8t.json) |
| `deep24-depth20` | 1 | 3 | 49,158,594 | 2.107 s | 2.146 s | 2.162 s | -2.56 % | -0.75 % | 22.74M nps | 100 % exact | [deep24-depth20.json](benchmark-results/v7.0-phase4/deep24-depth20.json) |
| `deep24-depth20-8t` | 8 | 3 | 56,281,209 | 0.547 s | 0.569 s | 0.554 s | -1.20 % | +2.74 % | 101.61M nps | 3.90× (+14.5% vs `v6` +14.8%) | [deep24-depth20-8t.json](benchmark-results/v7.0-phase4/deep24-depth20-8t.json) |
| `deep24-depth22` | 1 | 3 | 90,977,313 | 3.890 s | 3.986 s | 4.018 s | -3.18 % | -0.80 % | 22.64M nps | 100 % exact | [deep24-depth22.json](benchmark-results/v7.0-phase4/deep24-depth22.json) |
| `deep24-depth22-8t` | 8 | 3 | 107,764,631 | 1.015 s | 1.008 s | 0.973 s | **+4.23 %** | **+3.59 %** | 110.71M nps | 4.13× (+18.5% vs `v6` +26.1%) | [deep24-depth22-8t.json](benchmark-results/v7.0-phase4/deep24-depth22-8t.json) |
| `ffo-40-49` | 1 | 1 | 604,458,453 | 9.245 s | 8.870 s | **8.348 s** | **+10.74 %** | **+6.25 %** | 72.41M nps | 100 % exact (-7.46 % N) | [ffo-40-49.json](benchmark-results/v7.0-phase4/ffo-40-49.json) |
| `ffo-40-49-8t` | 8 | 1 | 656,431,599 | 1.678 s | 1.573 s | **1.479 s** | **+13.50 %** | **+6.41 %** | 443.96M nps | 5.65× (+8.6% vs `v6` +8.1%) | [ffo-40-49-8t.json](benchmark-results/v7.0-phase4/ffo-40-49-8t.json) |
| `ffo-40-49-16t` | 16 | 1 | 714,052,820 | 1.463 s | 1.438 s | **1.297 s** | **+12.74 %** | **+10.82 %** | 550.42M nps | 6.43× (+18.1% vs `v6` +15.8%) | [ffo-40-49-16t.json](benchmark-results/v7.0-phase4/ffo-40-49-16t.json) |
| `ffo-50-59` | 1 | 1 | 13,007,424,744 | 214.464 s | 204.760 s | **197.931 s** | **+8.35 %** | **+3.45 %** | 65.72M nps | 100 % exact (-4.98 % N) | [ffo-50-59.json](benchmark-results/v7.0-phase4/ffo-50-59.json) |
| `ffo-50-59-8t` | 8 | 1 | 14,411,172,453 | 33.087 s | 31.589 s | **30.540 s** | **+8.34 %** | **+3.44 %** | 471.88M nps | 6.48× (+10.8% vs `v6` +9.2%) | [ffo-50-59-8t.json](benchmark-results/v7.0-phase4/ffo-50-59-8t.json) |
| `ffo-50-59-15t` | 15 | 1 | 14,780,437,155 | 27.439 s | 26.138 s | **25.154 s** | **+9.09 %** | **+3.91 %** | 587.60M nps | 7.87× (+13.6% vs `v6` +13.8%) | [ffo-50-59-15t.json](benchmark-results/v7.0-phase4/ffo-50-59-15t.json) |
| `ffo-50-59-16t` | 16 | 1 | 15,172,453,856 | 27.524 s | 25.934 s | **25.207 s** | **+9.19 %** | **+2.89 %** | 601.91M nps | 7.85× (+16.6% vs `v6` +17.8%) | [ffo-50-59-16t.json](benchmark-results/v7.0-phase4/ffo-50-59-16t.json) |
| `endgame-random-14-24` | 1 | 1 | 16,080,587,433 | 221.429 s | 211.639 s | **187.144 s** | **+18.32 %** | **+13.09 %** | 85.93M nps | 100 % exact (-14.77 % N) | [endgame-random-14-24.json](benchmark-results/v7.0-phase4/endgame-random-14-24.json) |

### 5. WebAssembly Phase 4 ST/MT Artifact Sizes & Warmed Node.js Benchmarks

- **Artifact sizes (raw / gzip `-9` / brotli `-11`):**
  - `Stello.Web/wwwroot/engine/stello_wasm.js`: `10,543` / `2,757` / `2,459` B *(unchanged)*
  - `Stello.Web/wwwroot/engine/stello_wasm_bg.wasm`: `9,282,976` / `9,025,959` / `8,998,962` B *(+1.3 KiB brotli vs Phase 3)*
  - `Stello.Web/wwwroot/engine-mt/stello_wasm.js`: `10,543` / `2,757` / `2,459` B *(unchanged)*
  - `Stello.Web/wwwroot/engine-mt/stello_wasm_bg.wasm`: `9,318,362` / `9,040,710` / `9,009,775` B *(+0.9 KiB brotli vs Phase 3)*
- **Warmed Node.js `v24.19.0` benchmarks (`hash-bits=19`, `best / median`, search time excluding `init`):**

| Variant | `mid-d10` (100 pos, `2,775,295` N `1t`) | `mid-d12` (100 pos, `6,450,433` N `1t`) | `ffo-40-44` (5 pos, `93,570,805` N `1t`, `-7.40 %` N) |
|---|---|---|---|
| `ST 1t` (`engine`) | `189.9 / 191.6 ms` (`14.61M / 14.49M` nps) | `440.5 / 448.0 ms` (`14.64M / 14.40M` nps) | **`2,064.4 / 2,076.8 ms`** (`45.33M` nps, **`+6.07 %` / `+5.57 %`** vs Phase 3) |
| `MT 1t` (`engine-mt`) | `187.2 / 187.6 ms` (`14.83M / 14.79M` nps) | `436.0 / 436.9 ms` (`14.79M / 14.76M` nps) | **`2,057.0 / 2,058.1 ms`** (`45.49M` nps, **`+6.62 %` / `+6.75 %`** vs Phase 3) |
| `MT 4t` (`engine-mt`) | `124.3 / 125.3 ms` (`3.96M` N, `31.89M` nps) | `249.7 / 251.4 ms` (`8.77M` N, `35.12M` nps) | **`635.9 / 644.1 ms`** (`95.45M` N, `150.10M` nps, **`+7.61 %` / `+7.00 %`** vs Phase 3) |

### 6. Gate EG7 Timed Validation, `Edax AVX` Checkpoint #2 & Cumulative Engine-Only `v6.0` Matches

All matches played on idle 7800X3D using prefix-free [starts-v6.txt](../Stello.Net/tools/Stello.Benchmark/Data/starts-v6.txt) (`1,174` games each, `book=off`, `hash-bits=19` for Stello vs equal-memory `hash-bits=21` for `Edax AVX 4.5.7`, `--workers 1` for `8t` and `--workers 8` for `1t`, identical Tier 2 `stello-eval.bin` — zero eval changes yet):

| Match | Condition | Games | Score (`B` = Phase 4) | W / D / L (`B`) | Elo (95 % CI) | LOS | Pair-Disc W/D/L (Score / Elo) | Avg Depth (`A / B`) | First Solve (`A / B`) | Avg Move (`A / B`) | Report |
|---|---|---:|---|---|---|---:|---|---|---|---|---|
| **Gate EG7:** Phase 4 vs frozen Phase 3 | `500 ms 1t` | 1,174 | **`595.5 / 1,174` (`50.7 %`)** | `+422 =347 −405` | **`+5`** (`-2` to `+12`) | **90.7 %** | `+95 =425 −67` (**`52.4 %` / `+17`**, CI `50.3 %–54.5 %`) | `25.79 / 25.87` | `24.0 / 24.3` | `245 / 242 ms` | [match_p4_vs_p3_500ms_1t.md](benchmark-results/match_p4_vs_p3_500ms_1t.md) |
| **Edax AVX Checkpoint #2 (`8t`):** Phase 4 vs `Edax AVX 4.5.7` *(v6.0 `-5` / P2 `+8`)* | `500 ms 8t` | 1,174 | **`599.0 / 1,174` (`51.0 %`)** | `+427 =344 −403` | **`+7`** (`-6` to `+21`, **`+12` vs `v6.0`**) | **85.0 %** | `+219 =190 −178` (**`53.5 %` / `+24`**, CI `50.2 %–56.8 %`) | `29.60 / 29.49` | `26.2 / 26.9` | `225 / 221 ms` | [match_p4_vs_edax_avx_500ms_8t.md](benchmark-results/match_p4_vs_edax_avx_500ms_8t.md) |
| **Edax AVX Checkpoint #2 (`1t`):** Phase 4 vs `Edax AVX 4.5.7` *(v6.0 `+9` / P2 `+12`)* | `500 ms 1t` | 1,174 | **`620.0 / 1,174` (`52.8 %`)** | `+459 =322 −393` | **`+20` (`+6` to `+34`, `+11` vs `v6.0`)** | **99.7 %** | `+256 =135 −196` (**`55.1 %` / `+36`**, CI `51.6 %–58.6 %`) | `26.06 / 25.84` | `23.9 / 24.3` | `249 / 242 ms` | [match_p4_vs_edax_avx_500ms_1t.md](benchmark-results/match_p4_vs_edax_avx_500ms_1t.md) |
| **Cumulative Engine-Only (`8t`):** Phase 4 vs `Stello 6.0` | `500 ms 8t` | 1,174 | **`612.5 / 1,174` (`52.2 %`)** | `+434 =357 −383` | **`+15` (`+4` to `+26`)** | **99.6 %** | `+196 =253 −138` (**`54.9 %` / `+34`**, CI `51.9 %–58.0 %`) | `29.23 / 29.43` | `26.6 / 26.8` | `224 / 220 ms` | [match_p4_vs_v6_500ms_8t.md](benchmark-results/match_p4_vs_v6_500ms_8t.md) |
| **Cumulative Engine-Only (`1t`):** Phase 4 vs `Stello 6.0` | `500 ms 1t` | 1,174 | **`612.5 / 1,174` (`52.2 %`)** | `+441 =343 −390` | **`+15` (`+5` to `+25`)** | **99.8 %** | `+150 =334 −103` (**`54.0 %` / `+28`**, CI `51.4 %–56.6 %`) | `25.76 / 25.91` | `24.0 / 24.3` | `246 / 243 ms` | [match_p4_vs_v6_500ms_1t.md](benchmark-results/match_p4_vs_v6_500ms_1t.md) |

### 7. Gate EG7 Final Post-Edit Verification

- All `5` C++ presets (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized`): **`0` compiler/linker warnings**, **`3/3` CTest targets passed (`85/85` `stello_tests`, `stello_cli_version`, `stello_cli_microbench`; `0` ASan/UBSan findings)**.
- `llvm-objdump -d`: **`zmm = 0`** across all `9` native binaries (`clang-release`, `clang-native`, `msvc-release`, `msvc-native` `.exe`/`.dll`, and rebuilt `windows-ffi\stello_engine.dll`).
- `.NET` Release build & tests (`dotnet test Stello.Net/Stello.Net.slnx -c Release -warnaserror -p:NuGetAudit=false -p:StelloWasmThreads=required`): **`0` C#/MSBuild warnings, `0` errors**; `Stello.Engine.Tests` **`539/539`**, `Stello.Net.Tests` **`129/129`**, `Egaroucid.Engine.Tests` **`133` passed / `8` skipped**.
- WASM Node.js tests (`engine.test.mjs`, `engine-mt.test.mjs`): **`20/20`** passed.

---

## Phase 5.1: Linear Evaluation Super-Minimaxing (Gate E7 — Owner-Approved Adoption)

*(Phase 5 Item 1 complete and **adopted by owner decision** on the accepted Phase 4 engine [`Stello.Cpp/ref/stello_engine_v7_p4.dll`, SHA-256 `C9C408201525F65D61563E697938F5BD440E9BBEF8EFF4BEF581499CBC2B5979`] after positive direct estimates [original `500 ms 1t` lower 95% CI bound `49.20%`, not `> 50%`] and the owner-requested `21,132`-game `Edax AVX 4.5.7` follow-up; see independent review [Stello 7 Linear Evaluation Super-Minimaxing.md](Stello%207%20Linear%20Evaluation%20Super-Minimaxing.md) and §8 below. Generated **`16,607,031`** brand-new `d16 / <= 21e` Train/Validation records [`Training data/stello-v7-d16`, `16,606,997` checked with `0` `Split.Test` / `0` `Split.Mpc` overlaps + `34` `d06/d07` pre-ply-8 rows, `0/190` exact discrepancies vs `Edax AVX 4.5.7` and `Egaroucid 7.8.4`]; audited exact-64-slot linear geometry [`stello17` cutting `Split.Test` MAE `3.5655 → 3.5105` and `d=3` regret to `1.323`], cheap leaf features [`+own_discs` and `+pot_mob`, with prior-offset bug flagged for `SP05`], multi-hop same-parity shrinkage [`k=50mh` cutting `Rare <10` MAE `5.2521 → 4.8260`], training objectives, and coordinate rounding; discovered and permanently fixed a `-3.8%` NPS multi-worker L3 cache thrashing bug in `stello_ffi.cpp` [`+0.25%` cached null NPS]; validated on disjoint `Split.Mpc`, native search [`mid-bench d=14` `-6.7%` N, `FFO #40–49` `-7.8%` N], direct self-play [`4-for-4` positive across `3,548` games: `+23` @ `100 ms 1t`, `+7` @ `500 ms 1t`, `+13` @ `2,000 ms 1t`, `+3` / `+15` PD @ `500 ms 8t`], and a complete **`21,132`-game external `Edax AVX 4.5.7` comparison** [`9-for-9` positive on pair-disc Elo `+2` to `+22` (`z = +2.29`, `98.9%` LOS) and **`+84.0` extra points / `+5.6` Elo** (`z = +2.02`, `97.8%` LOS) across all `10,566` games per eval — **`+4.9` Elo / `+49.5` pts** across `7,044` timed games each (`92.6%` LOS) and **`+7.3` Elo / `+34.5` pts** across `3,522` `std-level` games each, lifting Stello vs `Edax AVX` to **`+30 / +29 / +24 / +11 / +19 / +7` Elo** across all `6` timed clocks `100 ms 1t/8t`, `500 ms 1t/8t`, `2,000 ms 1t/8t`]. **Adopted `p51-s16-t3pure-k50mh.bin` → [stello-eval.bin](../Stello.Net/Book/stello-eval.bin)** [`9,154,938` B, SHA-256 `6840E3C0...3AE`], regenerated parity/signature fixtures [`FFO #40–44` `-3.41%` N, `100%` `portable == v3 == v4` parity], preserved Tier 2 `t2-a2-blended10m-k30.bin` + `stello_engine_v7_p4.dll` and froze `stello_engine_v7_p51.dll` for the **Second Pass (`SP01`–`SP05`)** → `05b` NNUE, and passed full 5-preset C++ / `zmm = 0` / `.NET -warnaserror` / WASM ST/MT verification.)*

### 1. Frozen Controls & Preserved Phase 5.1 Artifacts (For Second Pass `SP01`–`SP05` & Prompt `05b`)

| Artifact | Path (git-ignored except `stello-eval.bin`) | Size (B) | SHA-256 | Role |
|---|---|---:|---|---|
| **Adopted Phase 5.1 model** | [stello-eval.bin](../Stello.Net/Book/stello-eval.bin) (= `Training data/p51-s16-t3pure-k50mh.bin`) | `9,154,938` | `6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE` | **Adopted** Phase 5.1 linear incumbent (`stello16 + 2D mob`, `t3pure`, `k=50mh`, `u=16`) |
| **Frozen Phase 5.1 engine** | `Stello.Cpp/ref/stello_engine_v7_p51.dll` | `10,061,824` | `AE37045DE3F61507EBA7A7B11B7C4E5BDEF65A44AD697845747B2E88B63BE9FB` | Frozen Phase 5.1 `clang-release` control (`zmm = 0`; source = `2394e65`/`3d2d930`, see §8 PE hash provenance) |
| **Preserved Tier 2 control** | `Training data/t2-a2-blended10m-k30.bin` | `8,921,653` | `C56FC7CFE6F9FE296B53E67EC9A9CC30EBB36780A21C00D47577FFB1B62AB8F8` | Preserved Stello 6.0 Tier 2 (`stello16 + 2D mob`, `k30`, `u=16`; matches `e16102f` blob) |
| **Frozen Phase 4 engine** | `Stello.Cpp/ref/stello_engine_v7_p4.dll` | `9,819,648` | `C9C408201525F65D61563E697938F5BD440E9BBEF8EFF4BEF581499CBC2B5979` | Frozen Phase 4 + Tier 2 `clang-release` historical control |
| **Preserved `stello17` linear control** | `Training data/p51-s17-t3pure-k30s1.bin` | `9,322,965` | `8FB97FEF9544AB06826DF34DE6132CFEF974EEC1CFE6DD1714ECC0DE43DF30F2` | Equal-data `stello17` linear control (`t3pure`, `k=30` 1-hop) |
| **Tier 3+ deeper `d16 / <= 21e` corpus** | `Training data/stello-v7-d16/` (`287` files) | `399,702,352` (`0.372 GB`) | `verify-split-v6`: `0` Test / `0` Mpc | `16,607,031` total Train/Val rows (`16,606,997` checked + `34` `d06/d07` pre-ply-8; see §8) |

### 2. Item 1A — Tier 3+ Deeper `d16 / <= 21e` Corpus & Independent Teacher Cross-Check

- **Corpus generation (`Training data/stello-v7-d16/`, `7h 25m 46s` total wall time on Phase 4 `clang-release`, `stello-v6-flagship` untouched):**
  - `relabel-a1` `d06..42` (`d16` / low-depth `14`): **`5,537,139`** positions (`3h 09m`).
  - `relabel-a1` `d43` exact (`<= 21e`): **`105,000`** positions (`20m 30s`); `d44` exact (`<= 20e`): **`205,000`** (`18m 07s`); `d45..58` exact (`<= 20e`): **`3,570,000`** (`26m 39s`).
  - `selfplay-a1` (`650k` `play-depth 8` games, `--random-rate 0.05 --top2-rate 0.15`): **`4,437,337`** `d16 / 20e` roots + **`283,402`** sibling groups (**`2,752,555`** `d14 / 20e` children) in `3h 06m 09s`.
  - **Total brand-new records:** **`16,606,997`** Train/Validation samples (`287` files, `0.372 GB`).
- **Strict disjointness audit (`Stello.Trainer verify-split-v6 --check-mpc on --strict on`):** **`0` `Split.Test` and `0` `Split.Mpc` D4-canonical overlaps** across all `16,606,997` records (hardened in [GenerateA1Command.cs](../Stello.Net/tools/Stello.Trainer/GenerateA1Command.cs) with unit tests in [StelloLibraryMatchTests.cs](../Stello.Net/Egaroucid.Engine.Tests/StelloLibraryMatchTests.cs)).
- **Independent teacher cross-check ([p51_crosscheck_d16.md](benchmark-results/p51_crosscheck_d16.md), `1,000` `Split.Validation` positions `d16..50` + `200` sibling roots / `11,703` non-tied pairs):**
  - **`0 / 190` exact discrepancies** vs both `Edax AVX 4.5.7` and `Egaroucid 7.8.4`.
  - Heuristic MAE (`810` non-exact pos): Stello vs `Egaroucid C++` **`1.275`** (`-0.357` bias, Close `1.182` / Blowout `1.353`), Stello vs `Edax AVX` `1.649` (`+0.143` bias), vs `Edax AVX` vs `Egaroucid C++` `1.196` (`-0.500` bias).
  - Sibling pairwise rank agreement (`gap >= 1.0`): Stello vs `Egaroucid C++` **`96.19 %`**, Stello vs `Edax AVX` **`95.48 %`** (vs `Edax AVX` vs `Egaroucid C++` `96.47 %`).

### 3. Item 1C — Zero-Cost 64-Slot Linear Geometry & Cheap Leaf Feature Audits (`Split.Validation` Only)

- **Cheap leaf scalar features ([p51_audit_features_val.md](benchmark-results/p51_audit_features_val.md), `5` stages `d=16,26,36,46,52`):**
  - `+own_discs` **regressed** Val MAE (`3.7978 → 3.8129`, `+0.0152`) and `d=0` Regret (`2.344 → 2.355`) — **rejected**.
  - `+pot_mob` moved Val MAE by only `-0.0098` (`3.7978 → 3.7880`) and Regret by `-0.004` (`2.344 → 2.341`), insufficient to justify leaf-loop overhead and Format v5 — **rejected**.
- **Exact-64-slot `stello16` LOO & replacement audits ([p51_audit_stello16_loo.md](benchmark-results/p51_audit_stello16_loo.md), [replace](benchmark-results/p51_audit_stello16_replace_val.md), [replace2](benchmark-results/p51_audit_stello16_replace2_val.md), [replace3](benchmark-results/p51_audit_stello16_replace3_2m_val.md), [replace4](benchmark-results/p51_audit_stello16_replace4_2m_val.md)):**
  - LOO identified `corner9` (`+0.0119`), `d5+2x` (`+0.0164`), and `cross` (`+0.0171`) as `stello16`'s weakest shapes on static Val MAE.
  - Replacing `d5+2x` → `corner_core10` (`b2 c2 d2 b3 c3 d3 b4 c4 d4 e5`) and `cross` → `core_wings10` (`c3 d3 e3 f3 c4 d4 e4 f4 c5 f5`) produced **`stello17`** (exact `64` slots = `4 × ymm`, `348,462` folded weights/stage, `80.3 MiB` RAM vs `stello16` `73.5 MiB`, `packed_vpaddw_safe()` satisfied).
  - Wired `stello17` cleanly into [Patterns.cs](../Stello.Net/Stello.Engine/Evaluation/Patterns.cs), [patterns.hpp](../Stello.Cpp/src/eval/patterns.hpp), [patterns.cpp](../Stello.Cpp/src/eval/patterns.cpp), [engine.cpp](../Stello.Cpp/src/search/engine.cpp), and [parity_tests.cpp](../Stello.Cpp/tests/parity_tests.cpp); verified `100 %` bit-exact C#/C++/AVX2/AVX-512VL parity (`eval-fnv a3bc3e2a344b09ad`, `score-fnv aaf8fff66af74ff7`) and `zmm = 0`.
  - **Key horizon discovery (`15.8M` rows/stage `t3pure`):** `stello17` beats `stello16` decisively in early/midgame (`d=20` Val MAE `2.433` vs `2.567`, **`-0.134`**; `d=30` `3.052` vs `3.082`, `-0.030`), crosses over sharply at **`d=40`** (`3.742` vs `3.741`), and trails in late midgame/endgame (`d=50` `4.794` vs **`4.778`**; `d=55` `4.615` vs **`4.602`**) — right where `500 ms` (`~26` ply) search leaves land, because `d5+2x` and `cross` capture late corner/X-square/diagonal tactics and `stello17` adds `+6.8 MiB` L3 table footprint (`-0.07` ply depth in `500 ms` matches).

### 4. Item 1B — Optimizer, Shrinkage, Rounding & FFI L3-Cache Root-Cause Findings

- **Permanent C++ FFI shared eval cache fix ([stello_ffi.cpp](../Stello.Cpp/src/ffi/stello_ffi.cpp)):**
  - Null verification (`eval=t2-a2-blended10m-k30.bin` vs frozen `p4_ref` under `--workers 8`, `100 ms 1t`, `100` g) uncovered that concurrent `eval=<file>` engines each allocated a private `73.5 MiB` weight table (`8 × 73.5 = 588 MiB` thrashing the `96 MiB` 7800X3D L3), causing a **`-3.8 %` NPS / `-0.12` ply** penalty (`34.06M` vs `35.39M` NPS; [match_p51_null_evalfile.md](benchmark-results/match_p51_null_evalfile.md)).
  - Adding a thread-safe `std::weak_ptr<const EvalWeights>` content-hash cache (`load_or_share_eval()`) restored full NPS parity (**`35.54M` vs `35.45M` NPS = `+0.25 %`**, `21.96` vs `21.93` ply; [match_p51_null_cached_evalfile.md](benchmark-results/match_p51_null_cached_evalfile.md)).
- **Training-loop & shrinkage ablations (`Split.Validation` + iterative match diagnostics; [shrinkage 1–5](benchmark-results/p51_1b_shrinkage_val.md), [trainloop](benchmark-results/p51_1b_trainloop_val.md), [combo](benchmark-results/p51_1b_trainloop_combo_val.md)):**
  - Implemented all Item `1B` controls in [TrainCommand.cs](../Stello.Net/tools/Stello.Trainer/TrainCommand.cs), [CoordRoundOptimizer.cs](../Stello.Net/tools/Stello.Trainer/CoordRoundOptimizer.cs), and [ValAuditCommand.cs](../Stello.Net/tools/Stello.Trainer/ValAuditCommand.cs), and fixed a `--parity-mode post` bug that had overwritten low-val stages (`d4..10`, `d59..64`) instead of shrinking checkpoint weights.
  - **Root causes of early-generation match regressions (eliminated cleanly in `t3pure`):**
    1. `--late-weight 1.5` at `d44..48` diluted exact `<= 20e` solves with noisy game-end background rows (`-7.8 %` pattern RMS, costing `~25` Elo).
    2. `--prior-scale avg` over-shrank Format v4 `mob2d` residuals by `-14 %` to `-31 %`, while `--lr-mode sqrt --reset-adam on` stopped `d17..28` early at `338–550` loops; reverting to exact proven Tier 2 optimization (`--lr-mode egaroucid --reset-adam off --prior 1 --mob2d-prior 100 --pair-weight 1.0 --pair-norm off`, `--min-discs 11`, no `--late-weight`) on all 3 tiers (`10M bg @ 1 + flagship @ 4 + d16 @ 8`) jumped `stello16` by **`+18` to `+44` Elo** at `100 ms 1t`!
    3. `--close-weight 0.5` inflated blowout error (`+0.091`) and hurt Val regret; excessive multi-hop shrinkage (`k >= 200`) blurred `±6`-disc dynamics (`-14` Elo vs `k=30/50`); `--coord-round on` at `31.8M` rows/stage flipped `0` weights (`valClampedMSE 53.1077 → 53.1077`), confirming float convergence at `u=16`.
    4. Moderate multi-hop same-parity shrinkage (`--parity-shrink 50 --parity-multihop on`) proved the sweet spot for `stello16`, slashing `Split.Test` `Rare <10` MAE by **`-0.426`** (`5.2521 → 4.8260`) while improving every other bucket.

### 5. Item 1D — Validation, Untouched `Split.Test`, Native Speed & Disjoint `Split.Mpc`

- **Validation (`Split.Validation`: [flagship](benchmark-results/p51_t3pure_val_flagship.md), [d16](benchmark-results/p51_t3pure_val_d16.md)), Untouched Stage 0 `Split.Test` (`231,671` pos / `1,505` roots), `midgame-exact.txt` (`300` roots), & Legacy `1,040,276` Suite:**

| Model (`u=16`, `mob2d`, `vpaddw` OK) | Size (B) | Flagship / `d16` Val MAE | `Split.Test` MAE / RMSE (`Rare <10` / `Common 50+`) | `Split.Test` `d=0/1` / `d=2` / `d=3` (Best@1, Rank) | `mid-exact` `d=0/1` / `d=2` / `d=3` (Best@3) | Legacy `1.04M` MAE / RMSE | Reports |
|---|---:|---:|---|---|---|---|---|
| **Tier 2 `t2_shipped`** (`stello16`, `k30`) | `8,921,653` | `3.5464 / 3.7638` | `3.5655 / 4.8154` (`5.2521 / 3.5432`) | `2.346 / 1.673 / 1.344` (`51.10 %`, `84.52 %`) | `2.413 / 2.093 /` **`1.427`** (`70.33 %`) | `4.96 / 6.72` | [2b](benchmark-results/p51_audit_2b_s16_t3pure.md) |
| **`p51-s16-t3pure-k30s1`** (`stello16`) | `8,794,157` | `3.5325 / 3.7484` | `3.5577 / 4.8081` (`5.1058 / 3.5360`) | `2.270 / 1.658 / 1.380` (`51.16 %`, `84.53 %`) | `2.380 / 2.160 / 1.487` (**`70.67 %`**) | — | [reg](benchmark-results/p51_test_regret_s16_pure_k30s1.md) |
| **`p51-s16-t3pure-k50mh`** (`stello16`, **#1 play**) | `9,154,938` | `3.5295 / 3.7456` | `3.5548 / 4.8037` (`4.8260 / 3.5347`) | `2.282 / 1.659 / 1.384` (`51.10 %`, `84.53 %`) | `2.407 / 2.153 / 1.487` (**`70.67 %`**) | `4.98 / 6.74` | [reg](benchmark-results/p51_test_regret_s16_pure_k50mh.md), [leg](benchmark-results/p51_s16_t3pure_k50mh.md) |
| `p51-s16-t3pure-k100mh` (`stello16`) | `9,099,394` | `3.5278 / 3.7437` | `3.5528 / 4.8012` (`4.8158 / 3.5328`) | `2.326 / 1.654 / 1.388` (`50.56 %`, `84.51 %`) | `2.380 / 2.120 / 1.507` (`70.33 %`) | — | [reg](benchmark-results/p51_test_regret_s16_pure_k100mh.md) |
| **`p51-s17-t3pure-k30s1`** (`stello17`, **#1 static**) | `9,322,965` | `3.4799 / 3.7141` | `3.5105 / 4.7697` (`4.8314 / 3.4911`) | `2.255 /` **`1.608`** `/` **`1.323`** (**`51.63 %`**, `84.79 %`) | `2.447 /` **`2.040`** `/ 1.753` (`67.67 %`) | **`4.95 / 6.71`** | [reg](benchmark-results/p51_test_regret_s17_pure_k30s1.md), [2b](benchmark-results/p51_audit_2b_s17_t3pure.md), [leg](benchmark-results/p51_s17_t3pure_k30s1.md) |
| `p51-s17-t3pure-k50mh` (`stello17`) | `9,697,644` | **`3.4769 / 3.7114`** | **`3.5072 / 4.7651`** (`4.5760 / 3.4895`) | **`2.248`** `/ 1.609 / 1.324` (`51.56 %`, **`84.80 %`**) | `2.473 /` **`2.040`** `/ 1.767` (`67.33 %`) | — | [reg](benchmark-results/p51_test_regret_s17_pure_k50mh.md) |

- **Native search speed (`clang-release`, `hash-bits=19`, equal Phase 4 engine):**
  - `mid-bench d=14` (`100` pos, `3` passes): `t2_shipped` `15,522,566` N (`0.663 s`, `23.42M` nps) → **`p51-s16-t3pure-k50mh` `14,480,723` N (`0.619 s`, `-6.7 %` N / `-6.6 %` time)** vs `p51-s17-t3pure-k30s1` `14,898,896` N (`0.644 s`, `-4.0 %` N).
  - `FFO #40–49` `1t` (`10/10` exact): `t2_shipped` `604,458,453` N (`8.325 s`, `72.61M` nps) → **`p51-s16-t3pure-k50mh` `557,501,107` N (`7.674 s`, `-7.8 %` N / `-7.8 %` time, `72.65M` nps)** vs `p51-s17-t3pure-k30s1` `581,978,318` N (`7.886 s`, `-3.7 %` N, `73.80M` nps).
- **Disjoint `Split.Mpc` refit & tail checks (`> 1.65 / 1.96 / 2.33 / 2.58σ`):**
  - `p51-s16-t3pure-k50mh.bin` ([p51_mpc_check_s16_k50mh.md](benchmark-results/p51_mpc_check_s16_k50mh.md)): midgame (`39,248` pairs) shipped `engine.cpp` **`8.83 % / 5.34 % / 2.95 % / 1.99 %`** vs fitted `9.01 % / 5.36 % / 2.98 % / 2.03 %`; endgame (`1,292` solved, `3` >60 s timeouts vs `6` for Tier 2) shipped `engine.cpp` **`7.43 % / 4.49 % / 1.93 % / 1.32 %`** vs linear `8.44 % / 5.26 % / 2.71 % / 1.70 %`.
  - `stello17` Gen 1 `p51-stello17-t3-k200_rg50.bin` ([p51_mpc_check.md](benchmark-results/p51_mpc_check.md) — **not** the preserved `p51-s17-t3pure-k30s1.bin` finalist; do not transfer across models without running `mpc`/`mpc-end` by model hash): midgame shipped **`8.42 % / 5.10 % / 2.84 % / 1.89 %`** vs fitted `8.98 % / 5.40 % / 3.07 % / 2.04 %`; endgame (`1,292` solved, `3` timeouts) shipped **`7.89 % / 4.72 % / 2.17 % / 1.55 %`** vs linear `9.06 % / 5.34 % / 2.71 % / 1.86 %`. Shipped `engine.cpp` tables gave lower pooled absolute exceedance than fresh fits on `p51-s16-t3pure-k50mh.bin` (live directional cut auditing is tracked in `SP03`/`SP04`/`SP05`).

### 6. Gate E7 Equal-Engine Timed Matches vs Frozen Phase 4 Control (`stello_engine_v7_p4.dll`)

All matches played on idle 7800X3D using prefix-free [starts-v6.txt](../Stello.Net/tools/Stello.Benchmark/Data/starts-v6.txt) (`hash-bits=19`, `book=off`, `--workers 8` for `1t`, `--workers 1` for `8t`, shared FFI eval cache active except Generation 1 `s17-t3`):

| Match (`B` vs frozen Phase 4 Tier 2 control `A`) | Condition | Games | Score (`B`) | W / D / L (`B`) | Elo (95 % CI) | LOS | Pair-Disc (Score / Elo) | Avg Depth (`A / B`) | NPS (`A / B`) | Report |
|---|---|---:|---|---|---|---:|---|---|---|---|
| Gen 1 `s17-t3-k200_rg50` *(uncached FFI, `lateW=1.5`, `w2=16`)* | `500 ms 1t` | 1,174 | `571.5 / 1,174` (`48.7 %`) | `+407 =329 −438` | `-9` (`-22..+4`) | `8.8 %` | `49.3 %` (`-5`) | `25.96 / 25.73` | `40.71M / 39.20M` | [md](benchmark-results/match_p51_s17_t3_vs_p4_500ms_1t_1174g.md) |
| Gen 2 `s17-t3bal-k50mh` *(cached FFI, `lateW=1.5`, `sqrt+ps`)* | `500 ms 1t` | 1,174 | `581.0 / 1,174` (`49.5 %`) | `+426 =310 −438` | `-4` (`-17..+10`) | `30.6 %` | `50.9 %` (`+7`) | `25.87 / 25.77` | `40.04M / 39.71M` | [md](benchmark-results/match_p51_e7_s17bal_k50mh_vs_p4_500ms_1t_1174g.md) |
| Gen 3 `s17-t3fix-k30s1` *(no `lateW`, `sqrt+ps`)* | `500 ms 1t` | 1,174 | `585.0 / 1,174` (`49.8 %`) | `+417 =336 −421` | `-1` (`-15..+12`) | `43.1 %` | `49.7 %` (`-2`) | `25.93 / 25.80` | `40.62M / 40.26M` | [md](benchmark-results/match_p51_e7_s17fix_k30s1_vs_p4_500ms_1t_1174g.md) |
| `t3pure` `s16-t3pure-k30s1` (`stello16`) | `100 ms 1t` | 600 | `305.0 / 600` (`50.8 %`) | `+242 =126 −232` | `+6` (`-15..+27`) | `70.4 %` | `53.2 %` (`+22`) | `21.46 / 21.46` | `33.50M / 33.64M` | [md](benchmark-results/match_p51_pure_s16_pure_k30s1_100ms.md) |
| `t3pure` `s16-t3pure-k100mh` (`stello16`) | `100 ms 1t` | 600 | `307.5 / 600` (`51.2 %`) | `+241 =133 −226` | `+9` (`-12..+30`) | `79.4 %` | `53.2 %` (`+22`) | `21.59 / 21.55` | `34.79M / 34.62M` | [md](benchmark-results/match_p51_pure_s16_pure_k100mh_100ms.md) |
| **`t3pure` `s16-t3pure-k50mh`** (`stello16`) | **`100 ms 1t`** | **600** | **`320.0 / 600` (`53.3 %`)** | `+251 =138 −211` | **`+23` (`+2..+45`)** | **`98.3 %`** | **`56.0 %` (`+42`)** | `21.56 / 21.52` | `34.75M / 34.28M` | [md](benchmark-results/match_p51_pure_s16_pure_k50mh_100ms.md) |
| `t3pure` `s17-t3pure-k30s1` (`stello17`) | `100 ms 1t` | 600 | `308.5 / 600` (`51.4 %`) | `+238 =141 −221` | `+10` (`-12..+31`) | `81.6 %` | `48.7 %` (`-9`) | `21.70 / 21.64` | `35.11M / 34.83M` | [md](benchmark-results/match_p51_pure_s17_pure_k30s1_100ms.md) |
| `t3pure` `s17-t3pure-k50mh` (`stello17`) | `100 ms 1t` | 600 | `293.5 / 600` (`48.9 %`) | `+227 =133 −240` | `-8` (`-29..+14`) | `24.7 %` | `47.2 %` (`-20`) | `21.65 / 21.58` | `34.88M / 34.42M` | [md](benchmark-results/match_p51_pure_s17_pure_k50mh_100ms.md) |
| **Gate E7 #1:** `s17-t3pure-k30s1` (`stello17`) | **`500 ms 1t`** | **1,174** | `593.5 / 1,174` (`50.6 %`) | `+436 =315 −423` | **`+4`** (`-9..+17`) | `71.8 %` | `49.7 %` (`-2`) | `25.92 / 25.85` | `40.80M / 40.59M` | [md](benchmark-results/match_p51_s17_pure_k30s1_vs_p4_500ms_1t_1174g.md) |
| **Gate E7 #1:** **`s16-t3pure-k50mh`** (`stello16`) | **`500 ms 1t`** | **1,174** | **`598.5 / 1,174` (`51.0 %`)** | `+433 =331 −410` | **`+7`** (`-6..+19`) | **`86.0 %`** | `50.3 %` (`+2`) | `25.98 / 25.97` | `40.79M / 40.85M` | [md](benchmark-results/match_p51_s16_pure_k50mh_vs_p4_500ms_1t_1174g.md) |
| **Gate E7 #2:** **`s16-t3pure-k50mh`** (`stello16`) | **`2,000 ms 1t`** | **600** | **`311.5 / 600` (`51.9 %`)** | `+211 =201 −188` | **`+13`** (`-3..+30`) | **`94.6 %`** | `50.8 %` (`+6`) | `29.28 / 29.31` | `46.71M / 46.79M` | [md](benchmark-results/match_p51_s16_pure_k50mh_vs_p4_2000ms_1t_600g.md) |
| **Gate E7 #3:** **`s16-t3pure-k50mh`** (`stello16`, full `587` starts: `1–300` `49.6 %` + `301–587` `51.2 %`) | **`500 ms 8t`** | **1,174** | **`591.5 / 1,174` (`50.4 %`)** | `+400 =383 −391` | **`+3`** (`-9..+14`) | `67.6 %` | **`52.2 %` (`+15`, `91.7 %` LOS)** | `29.63 / 29.63` | `324.41M / 325.49M` | [1174g](benchmark-results/match_p51_s16_pure_k50mh_vs_p4_500ms_8t_1174g.md) ([600](benchmark-results/match_p51_s16_pure_k50mh_vs_p4_500ms_8t_600g.md), [574](benchmark-results/match_p51_s16_pure_k50mh_vs_p4_500ms_8t_tail574g.md)) |

- **External Opponent Validation — Complete Old vs New Eval Matrix vs `Edax AVX 4.5.7` (`18 × 1,174 = 21,132` games, `starts-v6.txt`, `book=off`, Stello `hb=19` vs equal-memory `32 MiB` Edax `hb=21`, `--workers 8` for `1t` / `--workers 1` for `8t`):**

| Condition (`1,174` g vs `Edax AVX 4.5.7`) | Old Eval (Phase 4 Tier 2) | New Eval (`p51-s16-t3pure-k50mh`) | Game Elo Δ | Pair-Disc Δ | Reports |
|---|---|---|---:|---:|---|
| **`std-level` L1** | `759.0` (`64.7 %`, `+105` Elo; PD `71.6 %` / `+160`) | **`773.0` (`65.8 %`, `+114` Elo; PD `73.0 %` / `+173`)** | **`+9`** | **`+13`** | [old](benchmark-results/match_p51_edax_lvl1_old.md), [new](benchmark-results/match_p51_edax_lvl1_new.md) |
| **`std-level` L5** | `752.0` (`64.1 %`, `+100` Elo; PD `68.1 %` / `+131`) | **`756.0` (`64.4 %`, `+103` Elo; PD `69.9 %` / `+147`)** | **`+3`** | **`+16`** | [old](benchmark-results/match_p51_edax_lvl5_old.md), [new](benchmark-results/match_p51_edax_lvl5_new.md) |
| **`std-level` L10** | `684.0` (`58.3 %`, `+58` Elo; PD `62.1 %` / `+86`) | **`700.5` (`59.7 %`, `+68` Elo; PD `64.7 %` / `+106`)** | **`+10`** | **`+20`** | [old](benchmark-results/match_p51_edax_lvl10_old.md), [new](benchmark-results/match_p51_edax_lvl10_new.md) |
| **`100 ms 1t`** | `641.0` (`54.6 %`, `+32` Elo, `100.0 %`; PD `57.2 %` / `+50`) | `637.0` (`54.3 %`, `+30` Elo, `100.0 %`; PD `57.5 %` / `+52`) | `-2` | **`+2`** | [old](benchmark-results/match_p51_edax_100ms_1t_old.md), [new](benchmark-results/match_p51_edax_100ms_1t_new.md) |
| **`100 ms 8t`** | `606.0` (`51.6 %`, `+11` Elo, `94.5 %`; PD `56.9 %` / `+48`) | **`635.5` (`54.1 %`, `+29` Elo, `100.0 %`; PD `59.1 %` / `+64`)** | **`+18`** | **`+16`** | [old](benchmark-results/match_p51_edax_100ms_8t_old.md), [new](benchmark-results/match_p51_edax_100ms_8t_new.md) |
| **`500 ms 1t`** | `620.0` (`52.8 %`, `+20` Elo, `99.7 %`; PD `55.1 %` / `+36`) | **`627.0` (`53.4 %`, `+24` Elo, `99.9 %`; PD `55.7 %` / `+40`)** | **`+4`** | **`+4`** | [old](benchmark-results/match_p4_vs_edax_avx_500ms_1t.md), [new](benchmark-results/match_p51_edax_500ms_1t_new.md) |
| **`500 ms 8t`** | `599.0` (`51.0 %`, `+7` Elo, `85.0 %`; PD `53.5 %` / `+24`) | **`606.0` (`51.6 %`, `+11` Elo, `96.1 %`; PD `54.2 %` / `+29`)** | **`+4`** | **`+5`** | [old](benchmark-results/match_p4_vs_edax_avx_500ms_8t.md), [new](benchmark-results/match_p51_edax_500ms_8t_new.md) |
| **`2,000 ms 1t`** | `608.5` (`51.8 %`, `+13` Elo, `97.4 %`; PD `53.6 %` / `+25`) | **`618.5` (`52.7 %`, `+19` Elo, `99.8 %`; PD `56.7 %` / `+47`)** | **`+6`** | **`+22`** | [old](benchmark-results/match_p51_edax_2000ms_1t_old.md), [new](benchmark-results/match_p51_edax_2000ms_1t_new.md) |
| **`2,000 ms 8t`** | `599.5` (`51.1 %`, `+7` Elo, `89.8 %`; PD `52.2 %` / `+15`) | **`599.5` (`51.1 %`, `+7` Elo, `90.5 %`; PD `53.2 %` / `+23`)** | `0` | **`+8`** | [old](benchmark-results/match_p51_edax_2000ms_8t_old.md), [new](benchmark-results/match_p51_edax_2000ms_8t_new.md) |
| **All `6` Timed Combined (`7,044` g each)** | **`3,674.0 / 7,044` (`52.16 %`, `+15.0` Elo)** | **`3,723.5 / 7,044` (`52.86 %`, `+19.9` Elo)** | **`+4.9` (`+49.5` pts, `92.6 %` LOS)** | **`+1.33 %` (`6/6` +, `93.8 %` LOS)** | — |
| **All `3` `std-level` Combined (`3,522` g each)** | **`2,195.0 / 3,522` (`62.32 %`, `+87.4` Elo)** | **`2,229.5 / 3,522` (`63.30 %`, `+94.7` Elo)** | **`+7.3` (`+34.5` pts, `92.7 %` LOS)** | **`+1.99 %` (`3/3` +, `96.9 %` LOS)** | — |
| **All `9` Conditions Combined (`10,566` g each)** | **`5,869.0 / 10,566` (`55.55 %`, `+38.7` Elo)** | **`5,953.0 / 10,566` (`56.34 %`, `+44.3` Elo)** | **`+5.6` (`+84.0` pts, `z=+2.02`, `97.8 %` LOS)** | **`+1.55 %` (`9/9` +, `z=+2.29`, `98.9 %` LOS)** | — |

- **Adoption & Scientific Conclusion (aligned with [Stello 7 Linear Evaluation Super-Minimaxing.md](Stello%207%20Linear%20Evaluation%20Super-Minimaxing.md)):** Recorded as an **approved owner adoption** after positive direct self-play estimates (`50.98%` [`49.20%–52.76%`] @ `500 ms 1t` — note the original Gate E7 lower 95% bound `> 50%` was **not** cleared and `midgame-exact.txt` `d=2/3` regret did not improve) plus the owner-requested **`21,132`-game `Edax AVX 4.5.7` follow-up** (`+84.0` extra points / `+5.6` Elo, `97.8%` LOS across all `9` conditions combined; `9-for-9` positive pair-disc Elo, `98.9%` LOS; `+4.9` Elo across `6` timed clocks and `+7.3` Elo across `std-level` L1/L5/L10), alongside `-6.7 %` `mid-bench d=14` nodes, `-7.8 %` `FFO #40–49` nodes, and lower `Split.Test` MAE in every bucket. With owner approval, **`p51-s16-t3pure-k50mh.bin` was adopted into [stello-eval.bin](../Stello.Net/Book/stello-eval.bin)** as the working default and linear reference (`Control A`), preserving Tier 2 (`Training data/t2-a2-blended10m-k30.bin` + `Stello.Cpp/ref/stello_engine_v7_p4.dll`) and freezing `Stello.Cpp/ref/stello_engine_v7_p51.dll` for the **Second Pass (`SP01 → SP02 → SP03 → SP04 → SP05`)** before Prompt `05b` (NNUE).

### 7. Phase 5.1 Adoption Packaging & Final Post-Adoption Verification

- **Regenerated parity & signature fixtures:**
  - Regenerated [positions.txt](../Stello.Cpp/tests/data/positions.txt) (`6,214` pos), [patterns.txt](../Stello.Cpp/tests/data/patterns.txt), and [perft.txt](../Stello.Cpp/tests/data/perft.txt) via `Stello.Benchmark parity-data`.
  - Updated [stello-v3-signatures.txt](../Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt) (`100` midgame `d=10` `2,810,549` N, `g01e48` `27,654 → 26,002` N; `5` FFO `#40–44` `93,570,805 → 90,383,561` N **`-3.41 %`**, all `5/5` exact moves & scores preserved, **`100 %` `portable == v3 == v4` parity**).
  - Updated eval-dependent test expectations in [test_main.cpp](../Stello.Cpp/tests/test_main.cpp#L19) (`9,154,938` B), [search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp) (`g01e48` `c4 = -43`, `h3 = -1050`; TT aging `1,117,317` N; `g21e28` `-300 / -681`; `g01e48` `d7/d8` `231 / -12`; `g23e28` `d12` `1,475`; isolated fresh `SearchEngine` per block in `phase7_p3_item6_root_scout_witness_preserved_on_wide_abort_1t`), [NativeEngineTests.cs](../Stello.Net/Stello.Engine.Tests/NativeEngineTests.cs#L100) (`26,002` N), [BookLearnerTests.cs](../Stello.Net/Stello.Engine.Tests/BookLearnerTests.cs#L211-L217) (`-143 / 43 / [("e6", 143), ("f6", -31)]`), and [engine.test.mjs](../Stello.Cpp/tests/wasm/engine.test.mjs#L161-L172) (`26,002` N).
- **Cross-platform verification (`0` warnings everywhere, `zmm = 0`):**
  - All `5` C++ presets (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized`): **`0` compiler/linker warnings**, **`3/3` CTest targets passed (`85/85` `stello_tests`, `stello_cli_version`, `stello_cli_microbench`; `0` ASan/UBSan findings)**.
  - `llvm-objdump -d`: **`zmm = 0`** across all `9` native binaries (`clang-release`, `clang-native`, `msvc-release`, `msvc-native` `.dll`/`.exe`, and rebuilt `windows-ffi\stello_engine.dll`).
  - `.NET` Release build & tests (`dotnet build/test Stello.Net/Stello.Net.slnx -c Release -warnaserror -p:NuGetAudit=false -p:StelloWasmThreads=required`): **`0` C#/MSBuild warnings, `0` errors**; `Stello.Engine.Tests` **`539/539`**, `Stello.Net.Tests` **`129/129`**, `Egaroucid.Engine.Tests` **`134` passed / `8` skipped**.
  - WASM ST/MT Node.js tests (`engine.test.mjs`, `engine-mt.test.mjs`): **`20/20`** passed (`ST` `9,529,713` B raw / `9,260,275` B gzip / `9,236,229` B brotli; `MT` `9,565,050` B raw / `9,275,053` B gzip / `9,246,856` B brotli; `MT 4t` FFO `#40–44` `621.2 ms`).

### 8. Independent Review Alignment & Second-Pass Handoff (`05a → SP01`)

- **Revised Execution Order:** Per [making-stello-7-0-second-pass-plan.md](making-stello-7-0-second-pass-plan.md), [Stello 7 Linear Evaluation Super-Minimaxing.md](Stello%207%20Linear%20Evaluation%20Super-Minimaxing.md), and [Prompts/Making stello 7.0 prompts/README.md](../Prompts/Making%20stello%207.0%20prompts/README.md), Stello 7.0 now inserts a **five-phase Second Pass** between `05a` and `05b`:
  - **`05a` → `SP01` (Speed) → `SP02` (Threads) → `SP03` (Search) → `SP04` (Endgame) → `SP05` (Linear Evaluation Super-Minimaxing) → `05b` (NNUE) → `06` (Book) → `07` (Release)**.
  - `SP01`–`SP04` hold the adopted Phase 5.1 linear model (`stello-eval.bin`) fixed; `SP05` tests further linear improvements on the accepted second-pass search before handing off to `05b`.
- **Verified Local Control Freeze & PE Hash Provenance (`2394e65` ↔ `3d2d930`, verified 2026-12-18):**
  - **Source identity:** `git diff 2394e65..HEAD -- Stello.Cpp Stello.Net` is **empty** (zero C++, `.NET`, eval, fixture, or test changes since adoption commit `2394e65`; `3d2d930` only added the two `2,000 ms 8t` Edax match reports and updated findings/snapshot). `Stello.Cpp/src/search/options.hpp` has zero temporary switches; `Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt` retains all `105` adopted cases (`100` `d=10` = `2,810,549` N, `5` FFO `#40–44` = `90,383,561` N).
  - **PE hash provenance (`22FD7644...` → `AE37045D...`):** [making-stello-7-0-second-pass-plan.md](making-stello-7-0-second-pass-plan.md) was authored from `2394e65` on a host without local git-ignored `Stello.Cpp/ref/`, so it cites the earlier pre-relink PE hash `22FD764494ACA632CE9D8D03DE9173D3DE0D2278FB4B8E3A2885FEDAB150F1BC` initially written at `2394e65`. Prior to the final `2,000 ms 8t` Edax matches (`3d2d930`), a clean `clang-release` relink of the **identical** `2394e65` C++ source and embedded `stello-eval.bin` refreshed the PE header timestamp/checksum to **`AE37045DE3F61507EBA7A7B11B7C4E5BDEF65A44AD697845747B2E88B63BE9FB`** (same `10,061,824` B, `zmm = 0`, `stello_version() = 60000`, ABI `3`). Both hashes represent the exact same Phase 5.1 source and weights; **`AE37045D...` is the authoritative verified on-disk freeze** for `SP01`–`SP05`.
  - **Verified on-disk binaries & models on this execution host:**
    - `Stello.Net/Book/stello-eval.bin` == `Training data/p51-s16-t3pure-k50mh.bin`: `9,154,938` B, SHA-256 `6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE`.
    - `Stello.Cpp/ref/stello_engine_v7_p51.dll` == `Stello.Cpp/build/clang-release/stello_engine.dll` == `Stello.Net/tools/Stello.Benchmark/bin/Release/net10.0/stello_engine.dll` == `Stello.Net/tools/Stello.Trainer/bin/Release/net10.0/stello_engine.dll`: `10,061,824` B, SHA-256 `AE37045DE3F61507EBA7A7B11B7C4E5BDEF65A44AD697845747B2E88B63BE9FB`, **`zmm = 0`**.
    - `Stello.Cpp/build/clang-release/stello-cpp.exe`: `10,689,024` B, SHA-256 `7D36B49F95E4076E622EBBC615A790B2DE59CB33BC96D07A3BD0FBD627139A95`, **`zmm = 0`**, `stello-cpp 6.0.0 (60000)`.
    - `Training data/t2-a2-blended10m-k30.bin`: `8,921,653` B, SHA-256 `C56FC7CFE6F9FE296B53E67EC9A9CC30EBB36780A21C00D47577FFB1B62AB8F8` (matches committed blob `385bed01120ce856555f54c2eef36164e20e711d` at `e16102f`).
    - `Training data/p51-s17-t3pure-k30s1.bin`: `9,322,965` B, SHA-256 `8FB97FEF9544AB06826DF34DE6132CFEF974EEC1CFE6DD1714ECC0DE43DF30F2`.
    - `Stello.Cpp/ref/stello_engine_v7_p4.dll`: `9,819,648` B, SHA-256 `C9C408201525F65D61563E697938F5BD440E9BBEF8EFF4BEF581499CBC2B5979`.
    - `Stello.Cpp/ref/stello_engine_v6.dll`: `9,801,728` B, SHA-256 `A822E13BE7129B237D94E4FE376B0BBF20CFA134FAFB753820F34E99EE8563D3`.
- **Corpus Count Reconciliation (`16,607,031` vs `16,606,997` = `34` rows) & Deferred `SP05` Audit Items:**
  - Direct on-disk inspection of `Training data/stello-v7-d16/` (`287` files, `399,702,352` B) confirms `13,854,476` `.lab` rows + `2,752,555` `.sib` child rows = **`16,607,031`** total rows. The exact **`34`-row difference** is `self-train-d06.lab` (`3`), `self-validation-d06.lab` (`3`), `self-train-d07.lab` (`14`), and `self-validation-d07.lab` (`14`), which `verify-split-v6` skipped because `Training data/stello-bin-v6/` has no `test`/`mpc` files below `d = 8` (pre-ply-8 boards).
  - The remaining trainer/harness audit fixes flagged in [Stello 7 Linear Evaluation Super-Minimaxing.md](Stello%207%20Linear%20Evaluation%20Super-Minimaxing.md) (hardening `verify-split-v6`/`eval-val` against missing/empty slices, preserving ply-8 D4 family provenance before augmentation, disabling book/start seeds on new shards, removing exact-file tie-breaking in `RegretCommand.cs`, fixing the `137`-slot mobility-prior range offset in `ValAuditCommand.cs`/`TrainCommand.cs`, fixing full Adam reset / squared-multiplicity pair norm if used, deterministic keyed self-play seeds, and running the predeclared fresh family-separated `500 ms 1t` primary + paired `Edax AVX` checks) are intentionally scoped to `SP05` (no trainer code changes in this `05a` handover).
- **Handoff Target (fresh conversation):** **[SP01 - Second Pass Speed.md](../Prompts/Making%20stello%207.0%20prompts/SP01%20-%20Second%20Pass%20Speed.md)** (Google Antigravity **Orchestrator**: **Neon** `Extra High` planner + **Neon** `High` executor).

---

## Second pass SP01 — Speed (Zero-Node-Change)

Executed **only Phase 1: Speed** of [making-stello-7-0-second-pass-plan.md](making-stello-7-0-second-pass-plan.md#phase-1-speed) per [SP01 - Second Pass Speed.md](../Prompts/Making%20stello%207.0%20prompts/SP01%20-%20Second%20Pass%20Speed.md) on branch `feature/stello-7.0` (**Gate S7**: identical single-thread work, less whole-pass wall time, no evaluator/ordering/pruning/proof/floor changes).

### 1. Entry Controls, A/A Noise & Measurement Method

- **Entry revision:** `7daa2c1c25c7d4abe69585f1f7ed08422fa6f423` (clean `2394e65` source baseline; `Stello.Cpp/src/search/options.hpp` has zero temporary switches).
- **Verified frozen controls (kept byte-unchanged throughout):**
  - `Stello.Net/Book/stello-eval.bin`: `9,154,938` B · SHA-256 `6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE` (`STELLOEV` v4, `stello16`).
  - `Stello.Cpp/ref/stello_engine_v7_p51.dll`: `10,061,824` B · SHA-256 `AE37045DE3F61507EBA7A7B11B7C4E5BDEF65A44AD697845747B2E88B63BE9FB` (`zmm = 0`).
  - `Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt`: `105` cases (`100` `d=10` = `2,810,549` N, `5` FFO `#40–44` = `90,383,561` N; `0` diff lines).
  - Baseline WASM (`wwwroot/{engine,engine-mt}`, snapshotted before edits): `stello_wasm.js` `10,543` B raw (`2,757` gz9 / `2,459` br11, `9ABE2866...`); ST `stello_wasm_bg.wasm` `9,529,713` B raw (`9,260,275` gz9 / `9,236,229` br11, `2DBA0D63B11063BC729D8E2D5FDF0214468D29F88750585E9D52CDDE497D0B3B`); MT `stello_wasm_bg.wasm` `9,565,050` B raw (`9,275,053` gz9 / `9,246,856` br11, `2C618A068471B4CE3778700ED1769B0BBC8D997D4FCDD43F2639211C2246CE3B`).
- **Dual-DLL benchmarking protocol (7800X3D, `hash-bits=19`, `book=off`, per-root TT clear, idle CPU/GPU):**
  - Because each DLL holds ~40 MB of unpacked weights on a 96 MB 3D V-Cache, naive `A/B, B/A` alternation creates hot/cold L3 asymmetry; `sp01_ffi_bench.py` uses `warmup A, B` → first half `A/B` → 1 flip-warmup `A` → second half `B/A` so every measured pass follows the opposite DLL.
  - Windows ASLR randomizes DLL base/BTB alignment once per process load (~1% possible shift on `handover d12`); borderline suites were verified across multiple fresh process loads.
  - **Stage 0 A/A noise floor** (`step4_aa.log`): FFI `1t` `-0.28 %` to `+0.39 %`, `8t` `+0.90 %`, `16t` `+0.61 %`; WASM `st` `+0.02 %` to `+0.56 %` (init `~422–434` ms, peak `238,747,648` B), `mt1` `-0.27 %` to `+0.77 %` (init `~416–421` ms, peak `241,958,912` B), `mt4` `-1.11 %` to `+0.04 %` (peak `241,958,912` B).

### 2. Per-Item Experiments & Decisions (Strict Order)

All Stage 0 counters were collected in an isolated build and stripped prior to timing. Every surviving candidate was verified against frozen 7-field golden TSVs (`ID, move, score, kind, depth, nodes, evaluations`) before benchmarking.

| Item | Candidate | Verdict | Counters, Codegen & Stop Analysis | Isolated Timings vs Immediate Predecessor |
|---|---|---|---|---|
| **1** | Remove `allow_local_write` check inside already admitted `end_local` subtrees (`13e` ordinary, `9e` selective; direct entries still guarded) | **Rejected** *(reverted)* | `false_allow_write_in_admitted = 0` everywhere (~`334.4M` `stello_tests` entries; `handover d12` `9.99M` entries / `18.01M` stores; `ffo 40–49` `53.05M` / `73.54M`; `random_pass` `39.86M` / `65.12M`; `random_low` `0.18M` / `0.32M`). `end_local_impl<true>` shrank frame `616 → 600` B and dropped all `3` `cmpb $0, 71(%rsp)` checks; `100 %` 3-tier & 7-field parity (`86/86` tests). | vs P5.1 (`exp1_bench.log`): `handover d12 1t` `+0.48 %` (`2/4`, clean pairs `-0.03 %`/`-0.05 %`), `random_pass 1t` `+0.04 %` (`2/4`), `ffo 40–49 1t` `+0.22 %` (`4/4`, `[+0.15 %, +0.34 %]`, indistinguishable from A/A `+0.27 %`), `8t` `+1.25 %` (`3/4`, NPS `+0.56 %`), **`16t` `-1.03 %` (`0/4`, NPS `-0.85 %`)**, `ffo 50–59 16t` `+3.40 %` (`2/2`, due to `3.0 %` MT node variance; NPS `+0.30 %`). |
| **2A** | Fold fixed `stello16` slot bases into native **V3/V4** AVX2/AVX-512VL gather addresses | **Accepted** | Eligible sums: `mid d14` `10.31M` (`60.6 %` even, `54.6 %` raw skips), `mid d16` `20.96M`, `deep24 d20` `31.59M`, `handover d12` `13.08M`, `ffo 40–49` `15.70M` (`91.0 %` via `disc_score_after_move`). Verified exact 64-slot layout once in `PatternSet::PatternSet` (`features_.size() == MAX_PATTERN_FEATURES && slot_feature_offsets_ == FIXED_STELLO16_SLOT_OFFSETS`, exposed via `has_fixed_stello16_layout()` — never by name or `64` alone; `stello17` also has `64` slots with a different layout). Added `sum_gather_avx2_vpaddw_stello16<OddSlot>` with zero-insn LICM barrier `__asm__("" : "+r"(base))` (preventing LLVM from hoisting & spilling 5 derived base pointers inside `eval1_nws`) and `static STELLO_NOINLINE STELLO_VECTORCALL sum_local_avx2_fallback` (preserving V3/V4 ISA isolation and exact `536` B Win64 frame). V4 `eval1_nws` shrank **`2,274 → 1,570` lines (`-31 %`)**, `vpgatherdd` `44 → 16`, `vpaddd` `131 → 16`, `slot_off_refs` `62 → 0`, `leaq_or_addq_big = 0`, `0` reloads around loop gathers, all 16 gathers direct VSIB `disp32` (`244944`, `559872`, `1032264`, `1504656`, `1977048`); V3 fallback has `0` AVX-512 `%k` insns. Added spoofed-name `"stello16"` test (`false`) + `w_stello17` 9th differential target in [parity_tests.cpp](../Stello.Cpp/tests/parity_tests.cpp). | vs P5.1 (`exp2a_bench.log` + fresh loads): V4 `mid d14 1t` **`+1.17 %`** (`4/4`), `mid d16 1t` **`+0.74 %`** (`3/4`), `deep24 d20 1t` **`+0.95 %`** (`4/4`), `ffo 40–49 1t` `+0.36 %` (`3/4`), `8t` `-0.06 %`, `16t` `+0.06 %`; `handover d12 1t` initial ASLR load `-1.07 %`, two fresh independent loads **`+0.73 %`** (`Heuristic +1.10 %`, `Exact +0.61 %`) and **`+1.61 %`** (`2/2`). Forced-V3: `mid d16` **`+1.40 %`** (`2/2`), `deep24 d20` **`+1.82 %`** (`2/2`). DLL **`-36,352` B**, CLI **`-51,712` B**. *(See §3 below for full clean Gate S7 production matrix.)* |
| **2B** | Fold fixed slot bases into **WASM SIMD128** (`i16x8.extract_lane_u` + fixed byte offsets) | **Rejected** *(reverted)* | Clean codegen (`0` B stack frame down from `256` B, `v128.store = 0` down from `32`, `127` `i16x8.extract_lane_u`, `126` naturally aligned folded `i32.load16_s`, `i32.const_big = 0`); `105/105` sig + 7-field parity; `+2,379` B ST / `+2,403` B MT raw (`+351` / `+317` B br11). Reverted only the WASM hunk in `patterns.cpp` (preserving 2A's 3-line setup check). | vs P5.1 WASM (`exp2b_all.log`): **regressed `0/18` midgame pairs** — `st mid10` `-4.41 %`, `st mid12` `-5.40 %`, `mt1 mid10` `-5.30 %`, `mt1 mid12` `-4.93 %`, `mt4 mid10` `-2.89 %`, `mt4 mid12` `-3.59 %` (`ffo40_44` `+0.19 %`/`-0.06 %`/`-0.08 %`). 64 `vpextrw` XMM→GP cross-domain transfers bottleneck on V8 TurboFan x86-64 vs baseline's 16 `v128.store` + L1D stack-forwarding. |
| **3** | Pass side-relative boards `(other ^ flips, own | flips | bit)` into `eval1_nws` (keeping actual `Player` for TT tag) | **Rejected** *(reverted)* | `eval1_nws` entries: `mid d14` `2.53M`, `mid d16` `5.24M`, `deep24 d20` `7.81M`, `handover d12` `3.20M`, `ffo 40–49` `0.48M` (`82.6–88.6 %` from `eval2_nws`, `94.9–97.0 %` reach `leaf_loop`). On Win64, replacing `const Board&` with two `uint64_t` args dropped `Board` stores/loads and `notq` (`536` B frame), but pushed `ply` onto stack `32(%rsp)`. In WASM, `eval1_nws` entry dropped `26 → 5` insns (removed 4 `i64.load`, 2 `i32.select`, `i64.xor -1`, `Board` stores; `+138`/`+162` B raw LTO). `100 %` parity (`86/86` tests incl. synthetic TT-tag/MPC test, `105/105` sigs × 5 paths). | Clean idle vs 2A (`exp3_clean_native.log`, CPU `1 %`): `mid d14` `-0.30 %` (`2/4`), `mid d16` `+0.45 %` (`2/4`) / load #2 **`-0.85 %`** (`1/4`), `deep24 d20` `+0.22 %` (`3/4`) / load #2 `+0.46 %` (`3/4`), `handover d12` **`-0.48 %`** (`0/4`). Stacked vs P5.1 (`+1.55 %`, `+0.66 %`, `+0.67 %`, `+0.23 %`) was flat to slightly worse than 2A alone. Clean idle WASM vs P5.1 (`exp3_wasm.log`, CPU `0 %`): `st mid10` `+0.11 %`, `st mid12` `+0.44 %`, `mt1 mid10` `+0.59 %`, `mt1 mid12` `-2.38 %`, `mt4 mid10` `-0.31 %`, `mt4 mid12` `+0.50 %` (all noise/regression). |
| **4** | Derive three holes from child occupancy `~(own | opponent)` in `last3_fast` | **Rejected** *(reverted)* | `last3` entries: `handover d12` `36.71M` (`776` double pass), `ffo 40–49` `81.90M` (`2,514` double pass, `0.003 %`), `random_pass` `87.09M` (`1,248`), `random_low` `0.94M` (`22`). **V3/V4 XMM sub-case closed by disassembly** (`last3_fast_xmm` untouched: Clang sinks `init_own` to the `0.003 %` cold double-pass path, so deriving `~(own \| opponent)` in XMM would add a newly hot XMM→GP extract). On Portable/WASM, `last3_fast` shrank WASM `791 → 782` lines (`i64.shl` `18 → 15`, `0` B frame) and Portable `583 → 579` lines (`shl` `19 → 17`, `Spill` `22 → 17`, `216` B frame), `85/85` tests, `105/105` sigs × 5 paths, `8/8` golden compares; however LLVM still hoisted `1 << new_p1` / `1 << new_p0` into `.LBB60_3` in WASM (`+320`/`+344` B raw, `+200` B ST br11). | Clean idle (`exp4_bench.log`, CPU `0 %`): WASM primary target `ffo40_44` lost `6/8` single-thread pairs — `st` **`-0.15 %`** (`1/4`), `mt1` **`-0.45 %`** (`1/4`), `mt4` `+0.52 %` (`3/4`); `mid10`/`mid12` do not call `last3_fast`. Fallback native forced-Portable vs 2A: `ffo 40–44` `+0.30 %` (`3/4`), `handover d12` `+0.54 %` (`3/4`), `random_pass` `+0.32 %` (`4/4`) — marginal noise-floor gain, not worth the WASM regression and size increase. |

### 3. Combined Production Gate S7 Verification (Item 2A Only vs Frozen Phase 5.1)

**Accepted source changes (`4` tracked files only):** [patterns.hpp](../Stello.Cpp/src/eval/patterns.hpp), [patterns.cpp](../Stello.Cpp/src/eval/patterns.cpp), [eval_avx2_detail.hpp](../Stello.Cpp/src/search/eval_avx2_detail.hpp), and [parity_tests.cpp](../Stello.Cpp/tests/parity_tests.cpp).

- **Cross-platform builds, sanitizers, `zmm = 0`, `.NET` & WASM:**
  - **All `5/5` C++ presets (`final_cpp_gate.log`, `364.4` s):** `clang-release` (`51.20` s), `clang-native` (`50.77` s), `msvc-release` (`56.88` s), `msvc-native` (`56.15` s), and `clang-sanitized` (ASan+UBSan, `71.64` s) — **`0` compiler/linker warnings**, **`3/3` CTest passed** (`85/85` `stello_tests`, `stello_cli_version`, `stello_cli_microbench`, `0` ASan/UBSan findings).
  - **Zero-ZMM audit (`llvm-objdump -d --no-show-raw-insn`):** **`zmm = 0`** across all **`9/9`** native binaries (`stello_engine.dll` + `stello-cpp.exe` for `clang-release`, `clang-native`, `msvc-release`, `msvc-native`, plus `windows-ffi/stello_engine.dll`).
  - **`.NET` Release (`dotnet build/test Stello.Net/Stello.Net.slnx -c Release -warnaserror -p:NuGetAudit=false -p:StelloWasmThreads=required`):** **`0` warnings, `0` errors**; `Stello.Engine.Tests` **`539/539`**, `Stello.Net.Tests` **`129/129`**, `Egaroucid.Engine.Tests` **`134` passed / `8` skipped**.
  - **WASM Node.js tests (`engine.test.mjs`, `engine-mt.test.mjs`):** **`20/20` passed** (`3.25` s).
  - **6/6-path 105-signature + strict 7-field parity:** `Portable`, `V3`, `V4`, `FFI` (`clang-release/stello_engine.dll`), `WASM ST`, and `WASM MT1` all matched `105/105` (`mid_d10 = 2,810,549`, `ffo40_44 = 90,383,561`) and matched V4 identically across all 7 fields.
- **Production SP01 binary hashes (verified on disk 2026-12-18):**
  - `Stello.Cpp/build/clang-release/stello_engine.dll` == `Stello.Cpp/ref/stello_engine_v7_sp01.dll` == staged `Stello.Benchmark`/`Stello.Trainer` `stello_engine.dll`: **`10,025,472` B** (`-36,352` B vs P5.1) · SHA-256 `7D837F1EA4F546ED9FC446AA8282D8DB1C948FD35ABF18DF4430C3243B6314F0` · `zmm = 0`.
  - `Stello.Cpp/build/clang-release/stello-cpp.exe`: **`10,637,312` B** (`-51,712` B vs P5.1) · SHA-256 `30C053540CE5EED799EE6A977B9F9EBF6A5FA93BAF8E8B13F8F03E7D6CF3B0C5` · `zmm = 0`.
  - Production WASM (`Stello.Net/Stello.Web/wwwroot/{engine,engine-mt}` vs frozen P5.1):
    - `engine/stello_wasm.js` & `engine-mt/stello_wasm.js`: `10,543` B raw (`+0`) | `2,757` gz9 (`+0`) | `2,459` br11 (`+0`) | `9ABE286648142EFDDDA5F001B04E4596B0FA5CA345EB049D3815079C84A4CCED`.
    - `engine/stello_wasm_bg.wasm`: `9,530,045` B raw (`+332`) | `9,260,427` gz9 (`+152`) | `9,236,382` br11 (`+153`) | `5FB5E72CD1D1DF996658E04AA97F873760FF0948AF5F0787138A89F4F8344C3D`.
    - `engine-mt/stello_wasm_bg.wasm`: `9,565,406` B raw (`+356`) | `9,275,170` gz9 (`+117`) | `9,247,180` br11 (`+324`) | `87A19857B1955CBA439CED019E7D57431D937BEA18BDBCF3F6FCA2A7C781BBC7`.

- **Native FFI V4 Gate S7 Timing Matrix (`ref/stello_engine_v7_p51.dll` vs `build/clang-release/stello_engine.dll`, `hb=19`, `book=off`; every `1t` row verified `100 %` identical across all 7 fields; every MT solve verified legal & exact optimal):**

| Suite | Mode / Limit | Threads | Pairs | Nodes (`1t` exact / MT med) | P5.1 med (ms) | SP01 med (ms) | Med Δ | Spread | Wins | Notes / MT Inflation |
|---|---|---:|---:|---:|---:|---:|---:|---|---:|---|
| `midgame.txt` (100) | `mid d=10` | 1 | 4 | `2,810,549` | `136.69` | `135.08` | **`+1.44 %`** | `[+1.04 %, +1.82 %]` | `4/4` | Exact 7-field match |
| `midgame.txt` (100) | `mid d=12` | 1 | 4 | `6,474,345` | `298.82` | `294.61` | **`+1.17 %`** | `[-0.76 %, +2.69 %]` | `2/4` | Exact 7-field match |
| `midgame.txt` (100) | `mid d=14` | 1 | 4 | `14,480,723` | `653.88` | `650.16` | **`+1.40 %`** | `[-0.69 %, +4.61 %]` | `3/4` | Clean recheck *(Batch A `-0.51 %` had `-3.18 %` spike at 3%/9% load)* |
| `midgame.txt` (100) | `mid d=16` | 1 | 4 | `29,590,464` | `1,286.73` | `1,282.26` | **`+0.24 %`** | `[+0.08 %, +1.07 %]` | `4/4` | Exact 7-field match |
| `midgame-deep.txt` (24) | `mid d=20` | 1 | 4 | `43,917,895` | `1,840.01` | `1,829.61` | **`+0.48 %`** | `[+0.39 %, +1.61 %]` | `4/4` | Exact 7-field match |
| `midgame-deep.txt` (24) | `mid d=22` | 1 | 2 | `92,286,601` | `3,850.03` | `3,808.64` | **`+1.09 %`** | `[+1.08 %, +1.09 %]` | `2/2` | Exact 7-field match |
| `midgame-handover.txt` (300) | `mid d=12` (load #1) | 1 | 4 | `268,802,075` | `3,125.45` | `3,116.05` | **`+0.35 %`** | `[+0.18 %, +0.99 %]` | `4/4` | Exact 7-field match |
| `midgame-handover.txt` (300) | `mid d=12` (load #2) | 1 | 4 | `268,802,075` | `3,129.31` | `3,134.20` | `-0.16 %` | `[-0.20 %, -0.01 %]` | `0/4` | ASLR shift check; earlier fresh loads `+0.73 %` / `+1.61 %` |
| `ffo-40-59.txt` `#40–49` | `solve` | 1 | 4 | `557,501,107` | `7,512.77` | `7,493.05` | **`+0.23 %`** | `[+0.11 %, +0.37 %]` | `4/4` | Exact 7-field match |
| `ffo-40-59.txt` `#40–49` | `solve` | 8 | 4 | `647.2M` / `651.0M` | `1,405.83` | `1,414.86` | `-0.49 %` | `[-1.08 %, +0.02 %]` | `1/4` | inf `A +16.1 %`, `B +16.8 %`; med NPS `-0.06 %` |
| `ffo-40-59.txt` `#40–49` | `solve` | 16 | 4 | `696.4M` / `708.9M` | `1,222.19` | `1,240.15` | `-0.94 %` | `[-2.05 %, +1.15 %]` | `1/4` | inf `A +24.9 %`, `B +27.2 %`; med NPS `+0.33 %` |
| `ffo-40-59.txt` `#50–59` | `solve` | 1 | 2 | `13,168,018,346` | `198,124.85` | `197,610.71` | **`+0.26 %`** | `[+0.17 %, +0.35 %]` | `2/2` | `warmup=0`; exact 7-field A==B |
| `ffo-40-59.txt` `#50–59` | `solve` | 8 | 2 | `14.05B` / `14.42B` | `29,242.10` | `30,115.97` | `-2.90 %` | `[-3.03 %, -2.78 %]` | `0/2` | inf `A +6.7 %`, `B +9.5 %` (`+2.62 %` MT nodes); med NPS `-0.35 %` |
| `ffo-40-59.txt` `#50–59` | `solve` | 16 | 2 | `15.76B` / `15.69B` | `25,363.90` | `25,042.26` | **`+1.28 %`** | `[+1.09 %, +1.48 %]` | `2/2` | inf `A +19.6 %`, `B +19.2 %`; med NPS **`+0.87 %`** |
| `endgame-random.txt` (500, `14–24e`) | `solve` | 1 | 2 | `15,847,158,181` | `181,740.13` | `179,498.18` | **`+1.25 %`** | `[+1.17 %, +1.33 %]` | `2/2` | `warmup=0`; `-2.24` s saved; exact 7-field A==B |
| `endgame-random-low.txt` (1,000) | `solve` | 1 | 4 | `6,748,348` | `84.35` | `84.39` | `-0.14 %` | `[-0.70 %, +0.94 %]` | `2/4` | Exact 7-field match |
| `endgame-random-pass.txt` (300) | `solve` | 1 | 4 | `570,947,499` | `6,058.27` | `6,083.44` | `-0.48 %` | `[-0.84 %, +0.36 %]` | `1/4` | Exact 7-field match *(99 % `end_local`/`last3`)* |

- **Native Forced-V3 (`sp01_parity.exe` vs `sp01_parity_final.exe`, `--cpu v3`, `4` alternating pairs, exact 7-field golden match):**
  - `midgame.txt` `mid d=16`: `1,301.70 → 1,278.76` ms (**`+1.83 %`**, `[+0.96 %, +2.77 %]`, **`4/4`**).
  - `midgame-deep.txt` `mid d=20`: `1,887.03 → 1,865.70` ms (**`+1.31 %`**, `[+0.64 %, +2.36 %]`, **`4/4`**).

- **WASM Gate S7 Check (`wasm_p51` vs production `wwwroot/{engine,engine-mt}`, `3` pairs each, `hb=19`, golden 7-field match on `st`/`mt1`):**
  - `st` (peak `238,747,648` B equal, init `451–457` ms): `mid10` `186.73 → 185.60` ms (`+0.16 %`, `3/3`), `mid12` `431.32 → 430.96` ms (`+0.13 %`, `2/3`), `ffo40_44` `1,997.88 → 2,001.76` ms (`-0.29 %`, `1/3`).
  - `mt1` (peak `241,958,912` B equal, init `443–447` ms): `mid10` `187.44 → 188.10` ms (`-0.53 %`, `1/3`), `mid12` `434.42 → 432.46` ms (`+0.23 %`, `2/3`), `ffo40_44` `2,012.62 → 2,024.22` ms (`-0.32 %`, `1/3`).
  - `mt4` (peak `241,958,912` B equal, init `444–447` ms): `mid10` `120.44 → 120.94` ms (`-0.27 %`, `1/3`), `mid12` `248.99 → 246.38` ms (`+1.87 %`, `3/3`), `ffo40_44` `609.59 → 605.40` ms (`+0.69 %`, `2/3`).

### 4. Remaining Leads, Exclusions & Handoff (`SP01 → SP02`)

- **Cross-phase lead passed to `SP04` ([SP04 - Second Pass Endgame.md](../Prompts/Making%20stello%207.0%20prompts/SP04%20-%20Second%20Pass%20Endgame.md)):** Attribute below-floor ETC cutoffs (`6,516–14,562` in Phase 4's isolated run) to producing stage versus displaced entries before reconsidering ETC/selectivity floors. All floors, ETC probes, and replacement/merging rules were left unchanged in `SP01`.
- **Screened-out items:** All exclusions listed in [making-stello-7-0-second-pass-plan.md](making-stello-7-0-second-pass-plan.md#phase-1-speed) remain closed, along with rejected `SP01` Items `1`, `2B`, `3`, and `4` (and `4` XMM).
- **Handoff Target (fresh conversation):** **[SP02 - Second Pass Threads.md](../Prompts/Making%20stello%207.0%20prompts/SP02%20-%20Second%20Pass%20Threads.md)** (**Single Agent: Carbon** `High`). Keep `SP01` Item 2A on both sides (convenience copy saved at git-ignored `Stello.Cpp/ref/stello_engine_v7_sp01.dll`, SHA-256 `7D837F1E...`) while keeping frozen `Stello.Cpp/ref/stello_engine_v7_p51.dll` (`AE37045D...`) untouched.

---

## Second pass SP02 — Threads (Clean Control Retained)

Executed **only Phase 2: Threads** of [making-stello-7-0-second-pass-plan.md](making-stello-7-0-second-pass-plan.md#phase-2-threads) per [SP02 - Second Pass Threads.md](../Prompts/Making%20stello%207.0%20prompts/SP02%20-%20Second%20Pass%20Threads.md) on branch `feature/stello-7.0` (**Gate T7**: parallel wall time, lifetime/abort safety, and equal-clock decision quality with unchanged `1t` search, weights, clocks, move ordering, pruning, and solver proof rules).

### 1. Entry Controls, Landed Scheduler Baseline & Workload Diagnostics

- **Entry revision:** `576326c5f96a8de03fecb5a3ee77ea79d9d6c04b` (`SP01` Item 2A folded `stello16` V3/V4 slot bases kept intact; `0` temporary switches in `options.hpp`).
- **Verified frozen controls (kept byte-unchanged throughout `SP02`):**
  - `Stello.Net/Book/stello-eval.bin`: `9,154,938` B · SHA-256 `6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE`.
  - `Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt`: `11,449` B (`105` cases) · SHA-256 `361FD8432CD6AA0FFFDC54832AF886EF990C5BA6194B10377968C54A2E6A41F9`.
  - `Stello.Cpp/ref/stello_engine_v7_p51.dll`: `10,061,824` B · SHA-256 `AE37045DE3F61507EBA7A7B11B7C4E5BDEF65A44AD697845747B2E88B63BE9FB` (untouched).
  - `Stello.Cpp/ref/stello_engine_v7_sp01.dll`: `10,025,472` B · SHA-256 `7D837F1EA4F546ED9FC446AA8282D8DB1C948FD35ABF18DF4430C3243B6314F0` (untouched).
- **Step 2 scheduler telemetry on landed P5.1 (`< 1.3 %` probe wall distortion, `0` lost ID-joined records):**
  - **Midgame vs endgame scaling & exposed owner wait (net of useful Helpful Master steals):**
    - *Midgame (`MidDeep:null` short subtrees):* On `mid-d16`, exposed owner wait is **`34.5 %` of wall at `8t`** (`51.8 %` `MidDeep:null` empty joins) and **`45.3 %` at `16t`**; on `deep24-d20` / `deep24-d22` at `8t`, exposed owner wait is **`32.6 %` / `29.4 %`** (`MidGeneric` fires `0` times after `look == 4` dispatch).
    - *Endgame (`EndDeep:null` & `EndWindow:wide` Helpful Master absorption):* On `FFO #40–49 16t`, exposed owner wait is `19.9 %`; on `FFO #50–59 8t / 15t / 16t`, Helpful Master steals absorb nearly all join latency, leaving exposed owner wait at only **`3.3 % / 5.7 % / 4.6 %`** (`98.6 %` `EndDeep` tail claim rate, `2.5 %` cut rate).
  - **Interrupted store-eligible frames vs useful completed descendants (`12` games `starts-v6.txt` `500 ms/mv 8t`, `568` turns):** `1.90M` interrupted store-eligible frames (`632K` revisited) versus **`116.84M` completed descendant stores inside aborted split children**, which directly supplied **`2.04M` later resolving TT/ETC hits**, alongside `208.55M` per-worker `LocalTable` hits (`64.87M <= 13e` ordinary + `143.68M <= 9e` selective) and `8.22M` shared `< 14e SEL_EXACT` TT/ETC hits.
  - **Retained-TT timed gameplay transitions (`starts-v6.txt`, `12`g `500 ms/mv 8t` & `12`g `15 s/game 8t`, `568` turns each):**
    - `500 ms/mv 8t`: **`171 / 568` (`30.1 %`)** 1-node warm root certificates; Lazy join `2.5 µs` med (`p95 = 54.5 µs`); `7B-vote` `0.4 µs` med (`7 / 305` = `2.30 %` move changes); timed stages `s1 = 87/177` (`280.1 ms`), `s2 = 70/83` (`2.4 ms`), `s4 = 57/68` (`3.6 ms`), `WLD = 138/164` (`0.01 ms`), `Exact = 13/19` (`139.4 ms`, `1` retry); exposed owner wait `16.3 %`.
    - `15 s/game 8t`: **`163 / 568` (`28.7 %`)** warm certificates; `7B-vote` `8 / 318` (`2.52 %`); `s1 = 87/185` (`357.6 ms`), `s2 = 71/82` (`16.9 ms`), `s4 = 52/63` (`51.4 ms`), `WLD = 154/157` (`0.01 ms`), `Exact = 15/17` (`183.6 ms`, `0` retries); exposed owner wait `12.3 %`.
  - **Matched-root Tier 2 (`t2-a2-blended10m-k30.bin`) vs P5.1 workload diagnostic (same instrumented control):** `mid-d16 1t` `-3.87 %` N (`-4.57 %` ms), `mid-d16 8t` `+1.12 %` N (`0.00 %` ms); `deep24-d20 8t` `+16.85 %` N (`+12.63 %` ms, `17/24` roots wider from P5.1 tree-shape shifts while scheduler metrics stayed invariant: exposed owner wait `32.3 % → 32.0 %`, empty joins `46.2 % → 47.2 %`); `FFO #40–49 1t` `-7.77 %` N (`-7.80 %` ms), `8t` `-4.24 %` N (`-2.80 %` ms).
  - **WASM MT pool startup, resize & failed-spawn separation:** Module compile + `initSync` `117.7 ms`; boot 3 workers (`MT4`) `48.2 ms` (+12 workers for `MT16` `164.0 ms`); `engine.init(hb=19)` `3.30 ms` med; pure `ThreadPool` create via `web_spawner` **`0.060 ms`**; oversubscribed failed-spawn (`6t` requested with `3` workers) hits `200 ms` `kReturnWait` once (`209.30 ms`) and degrades safely to available workers (`0.03 ms` reused); resize `2 → 8 → 16 → 1 → 8 → 4 → 16 → 4` clean (`0.02–0.19 ms`).

### 2. Per-Item Experiments & Decisions (Strict Order `1 → 2 → 3 → 4`)

Evaluated in strict order with first-counter Stage 0 gates, clean interleaved whole-pass A/B timings, and a pre-frozen disjoint-family blinded decision check before changing play. **All four items were rejected or stopped cleanly (`0` engine/decision changes kept).**

| Item | Candidate | Verdict | Decisive Counters, Blinded Check & Whole-Pass Timings |
|---|---|---|---|
| **1** | Single-lock commit + next claim in non-root narrow `SplitNode` | **Rejected** *(reverted)* | `removable_acqs → 0` (`-37..39 %` `data_mutex` acqs), cut latency unchanged (`10.3 / 16.2 µs`), **but** critical-path `data_mutex` wait is `< 0.1 %` of wall (`0.035 %` on `FFO #40–49 16t`), while immediate under-lock re-claiming starved waking helpers (`EndDeep:null` empty joins `10.7 % → 14.8 %`, `+44.9 %`) and inflated parallel nodes. Clean interleaved whole-pass (`--passes 1`): WASM `MT4` noise (`mid-d10` `-0.82 %`, `mid-d12` `-0.62 %`, `ffo-40-44` `+0.06 %`); Native slower across suites: `mid-d16 8t` **`+2.09 %` slower**, `deep24-d20 8t` `+0.60 %` slower, `deep24-d22 8t` **`+3.71 %` slower**, `FFO #40–49 15t/16t` `+1.22 % / -0.19 %`, **`FFO #50–59 15t` `+2.09 %` slower (`25,218.7 → 25,727.5 ms`, `4/4` slower)**, **`FFO #50–59 16t` `+2.45 %` slower (`24,685.7 → 25,194.6 ms`, `4/4` slower)**. |
| **2** | Duplicate `InFlightTable` parent TT probe before `MidDeep` split (`shared_acq` local flag) | **Stopped at Stage 0** | `100 %`-key fixed-depth + `1/32`-key timed interval joins (`lost_visits = 0`): **`66.1 %–76.5 %` of overlapping arrivals are same-thread shallow MPC verifiers** colliding with their own caller's slot; `10.2 %–21.6 %` involve speculative `LazyHelper`s (`0` `MidDeep` splits); pure YBWC same-window duplicates are only **`0.072 %–0.146 %`** of `Guard` visits. Shadow parent TT reads at `ord_nws && shared_acq` splits: **`90.2 %–91.4 %` miss**, and `75 %–85 %` of hits are `< 64N / 5 µs` fast exits (`50–122` non-trivial hits/suite; `255` across `3` timed `500 ms 8t` games). Max exclusive residual ceiling: **`0.004 %–0.078 %` of nodes** and **`0.004 %` (`1.42 ms / 32.15 s`) to `0.051 %` (`0.68 ms / 1.33 s`) of exposed owner wall**, outweighed by `90 %+` misses and extra metadata across `15M–26.5M` `Guard` arms. |
| **3** | Preserve completed scout when timed ordinary midgame root wave finishes serially (`Abort::Stop`) | **Stopped at Stage 0** | Verified `10/10` consecutive runs × `9` deterministic unit scenarios (`singleton`, `denied-help`, `Abort::Stop` vs `Abort::Cancelled`, normal `wide <= cur_alpha` discard, `4t`/`8t` vote). Frozen disjoint-family `starts-v6.txt` screen (`106` ply-8 D4 families: `53` Cal / `277` starts + `53` Holdout / `310` starts, `0` overlap; **`312` games / `14,652` legal turns / `6,182` ordinary heuristic turns** across `180`g `500 ms 8t`, `36`g `2 s 8t`, `36`g `500 ms 16t`, `36`g `500 ms 4t`, `24`g `15 s/game 8t`): `157,031` wide-wave serial fallbacks (`100 %` `singleton` on `wave >= 1`, `0` `no_helper`), `128` root midgame scouts inside `(cur_alpha, beta)`, only **`2` confirm `Abort::Stop`s (`1` Cal + `1` Holdout at `500 ms 8t`), both overruled by `7B-vote` → `0 / 14,652` (`0.000 %`) post-vote disagreements (`0 / 312` affected games)**. |
| **4** | Post-join veto on timed ordinary midgame `Abort::Stop` when `7B-vote` restores P3-displaced incumbent with all shallower votes | **Stopped at Blinded Check** | Screened independently on the same frozen `312`-game (`14,652`-turn) trace: all `121` eligible P3 witness stops were `P3_WaveConfirmStop` (`0` `SerialWide`, `0` `WaveFH`); `7B-vote` kept the witness on `45`, picked a third move on `2`, restored the incumbent with `>=` depth on `17`, and fired the shallower-incumbent veto (`mv_B4 != mv_A`) on **`57` turns** (`25` Cal + `32` Holdout; `40` at `500 ms 8t` [`18` Cal + `22` Holdout in `36/180` games], `3` at `2 s 8t`, `6` at `500 ms 16t`, `3` at `500 ms 4t`, `5` at `15 s/game 8t`). Blinded cold `128 MiB` `8t` evaluation of all `57` `(Move X, Move Y)` child pairs in Stello P5.1 (`d = 28..34`) and Edax AVX 4.5.7 (`level 32`): **`500 ms 8t` Reserved Holdout (`90`g, `34` families, `22` disagreements)** gave **`3` `B` preferred vs `4` `A` preferred (`4` near-ties, `11` unresolved), `NET(B - A) = -1`, `20,000`-resample family 95 % CI `[-5.00, +3.00]` (`CLEARS_ZERO = False`; Stello alone `11–11`, Edax alone `3–5`)**; **All 5 panels Combined (`312`g, `69` families, `57` disagreements)** gave **`7` `B` vs `8` `A` (`16` near-ties, `26` unresolved), `NET(B - A) = -1`, 95 % family CI `[-10.00, +7.00]` (`CLEARS_ZERO = False`)**. Mechanistically, `25.14 %` of completed parallel root wave confirmations contradict their MPC scout (`wide <= cur_alpha`), so shallower completed wide helper votes frequently filter false-positive stopped scouts. |

Because `0` scheduling or decision changes survived (`3 × 4` trivial since both stopped independently and `Stello.Cpp/src/` has `0` diff lines against `SP01` `576326c`), play is bit-for-bit unchanged and no `1,174`-game strength match was required.

### 3. Gate T7 Verification, Stress, Proofs, Retained Replays & Clean Scaling Matrix

- **Tracked file changes (`1` test file only; `0` diff lines in `Stello.Cpp/src/` and `Stello.Cpp/CMakeLists.txt`):** Added permanent self-contained test `phase7_sp02_wave_serial_tail_singleton_denied_help_and_resize` (`+276` lines, public APIs only) in [threads_tests.cpp](../Stello.Cpp/tests/threads_tests.cpp), covering pending singleton wave serial tail (`wave_count == 1`), denied-help serial tail (`!may_split(2)`), `Abort::Stop` vs `Abort::Cancelled`, normal `wide <= cur_alpha` contradiction discard, dynamic pool resize `2 → 8 → 16 → 1 → 8`, and failed-spawn safe degradation with `1t` parity preserved.
- **Cross-platform builds, sanitizers, lifetime stress, `zmm = 0`, `.NET` & WASM:**
  - **All `5/5` C++ presets (`6m 2s`):** `clang-release` (`51.44` s), `clang-native` (`50.85` s), `msvc-release` (`55.85` s), `msvc-native` (`55.69` s), and `clang-sanitized` (ASan+UBSan, `72.34` s) — **`0` compiler/linker warnings**, **`3/3` CTest passed** (`86/86` `stello_tests`, `stello_cli_version`, `stello_cli_microbench`, `0` ASan/UBSan findings; verified nested steals, Stop/Move Now, Cancel, throwing callbacks, unwinds, resize `2/8/16/1/8`, failed spawns, reuse, zero worker polls, heartbeat gaps `<= 250 ms` / `<= 600 ms` ASan, stop lag `< 200 ms` / `< 500 ms` ASan, `all_clear()`).
  - **Zero-ZMM audit (`llvm-objdump -d`):** **`zmm = 0`** across all **`9/9`** native binaries (`stello_engine.dll` + `stello-cpp.exe` across `clang-release`, `clang-native`, `msvc-release`, `msvc-native`, plus `windows-ffi/stello_engine.dll`).
  - **`.NET` Release (`dotnet build/test Stello.Net/Stello.Net.slnx -c Release -warnaserror -p:NuGetAudit=false -p:StelloWasmThreads=required`):** **`0` warnings, `0` errors**; `Stello.Engine.Tests` **`539/539`**, `Stello.Net.Tests` **`129/129`**, `Egaroucid.Engine.Tests` **`134` passed / `8` skipped**.
  - **WASM Node.js tests (`engine.test.mjs`, `engine-mt.test.mjs`):** **`20/20` passed** (`3.22` s, `MT4 < 30 ms` stop/cancel).
- **6/6-path 105-signature + strict 7-field `1t` parity & parallel exact-margin / optimal-allowed-move certifications (`19m 35s`):**
  - **6/6-path `1t` parity:** `105/105` unique IDs (`0` duplicates) identical across **all 7 fields** (`ID, move, score, kind, depth, nodes = 93,194,110, evaluations = 26,004,769`) on `Portable`, `V3`, `V4`, `FFI` (`clang-release/stello_engine.dll`), `WASM ST`, and `WASM MT1`.
  - **Parallel `8t` / `15t` / `16t` exact proofs & optimal legal moves (each chosen move certified by independent cold `1t` child solve):**
    - `endgame-random.txt` (`14–24e`): **`500 / 500`** `8t` exact margins & optimal moves certified (`15` draws, `1` `±64`) in `305.34` s.
    - `endgame-random-pass.txt`: **`300 / 300`** `8t` exact margins & optimal moves certified **both cold and retained-TT** (`3` draws, `2` `±64`, `22` forced child passes) in `9.01` s.
    - `endgame-random-low.txt`: **`1,000 / 1,000`** `8t` exact margins & optimal moves certified **both cold and retained-TT** (`28` draws, `78` forced child passes) + **`100 / 100` restricted `only_moves` masks** (masking out unrestricted `1t` winner) certified optimal in `0.29` s.
    - `FFO #40–49` & `FFO #50–59` (`1t / 8t / 15t / 16t`, plus `WASM MT4` `#40–44`): **`20 / 20`** exact margins and labelled optimal moves across every pass.
- **Separate Retained-TT vs Cold-TT Identical Turn-Sequence Replay (`12` games `starts-v6.txt`, `543` multi-move turns: `> 20e` `d14`, `<= 20e` `Solve`):**
  - `1t`: Mid `3,075.4 → 2,282.8` ms (`-25.8 %`, `116.45M → 96.67M` N) | Solve `570.0 → 304.4` ms (`-46.6 %`, `102` warm 1-node exact hits).
  - `8t`: Mid `1,202.2 → 841.2` ms (`-30.0 %`, `168.36M → 139.94M` N) | Solve `249.9 → 116.1` ms (`-53.5 %`, `97` warm 1-node exact hits).
  - `16t`: Mid `1,201.7 → 850.6` ms (`-29.2 %`, `207.44M → 167.86M` N) | Solve `253.8 → 124.9` ms (`-50.8 %`, `97` warm 1-node exact hits).
- **Clean Uninstrumented P5.1 Whole-Pass Scaling Matrix (`clang-release`, `--passes 1`, `hb=19`, `book=off`; `hold36` = frozen other `12` games × `48/42/36e` disjoint from `deep24`'s `8` games, not independent of `midgame.txt` `100`):**

| Suite (`count`) | `1t` med (ms) / Nodes | `8t` med (ms) · `T1/T8` · Inf | `15t` med (ms) · `T1/T15` · Inf | `16t` med (ms) · `T1/T16` · Inf | Tail & Slowest-Root Notes (`8t` / `16t`) |
|---|---:|---:|---:|---:|---|
| `mid-d16` (`100`) | `1,243.22` (`0.71 %`) / `29,590,464` | **`561.29`** · **`2.21×`** · `+73.65 %` | **`553.39`** · **`2.25×`** · `+115.96 %` | **`596.89`** · **`2.08×`** · `+133.23 %` | `slower1t`: `2/100` (`8t`), `3/100` (`16t`); `p10/med`: `1.35×/2.07×` (`8t`), `1.24×/1.95×` (`16t`); slowest `g11e42` `74.6 → 23.2` ms |
| `deep24-d20` (`24`) | `1,825.94` (`1.26 %`) / `43,917,895` | **`652.44`** · **`2.80×`** · `+66.71 %` | **`687.65`** · **`2.66×`** · `+108.02 %` | **`628.82`** · **`2.90×`** · `+92.30 %` | `slower1t`: `0/24` (`8t`), `0/24` (`16t`); `p10/med`: `1.63×/2.55×` (`8t`), `1.77×/2.68×` (`16t`); slowest `g11e42` `293.3 → 72.4` ms |
| `deep24-d22` (`24`) | `3,809.18` (`0.16 %`) / `92,286,601` | **`1,245.07`** · **`3.06×`** · `+62.91 %` | **`1,235.28`** · **`3.08×`** · `+87.47 %` | **`1,256.68`** · **`3.03×`** · `+94.76 %` | `slower1t`: `0/24` (`8t`/`15t`/`16t`); `p10/med`: `2.02×/2.88×` (`8t`), `1.43×/2.66×` (`16t`); slowest `g11e42` `706.7 → 221.7 / 168.3` ms |
| `hold36-d20` (`36`) | `2,029.53` (`0.97 %`) / `48,865,510` | **`745.46`** · **`2.72×`** · `+58.58 %` | **`833.79`** · **`2.43×`** · `+121.06 %` | **`841.90`** · **`2.41×`** · `+119.25 %` | `slower1t`: `0/36` (`8t`), `1/36` (`16t`); `p10/med`: `1.73×/2.44×` (`8t`), `1.23×/2.42×` (`16t`); slowest `g14e42` `188.2 → 69.7` ms |
| `hold36-d22` (`36`) | `3,582.70` (`1.83 %`) / `86,764,177` | **`1,406.62`** · **`2.55×`** · `+84.19 %` | **`1,652.78`** · **`2.17×`** · `+153.48 %` | **`1,438.53`** · **`2.49×`** · `+127.40 %` | `slower1t`: `2/36` (`8t`), `1/36` (`16t`); `p10/med`: `1.35×/2.78×` (`8t`), `1.43×/2.52×` (`16t`); slowest `g14e42` `334.3 → 145.2` ms |
| `handover-d12` (`300`) | `3,125.64` (`1.33 %`) / `268,802,075` | **`1,145.59`** · **`2.73×`** · `+34.88 %` | **`1,105.43`** · **`2.83×`** · `+45.55 %` | **`1,112.17`** · **`2.81×`** · `+49.37 %` | `slower1t`: `5/300` (`8t`), `4/300` (`16t`); `p10/med`: `1.38×/2.01×` (`8t`), `1.27×/1.92×` (`16t`); slowest `r00243e19` `382.7 → 61.6 / 50.9` ms |
| `FFO #40–49` (`10`) | `7,634.84` (`1.47 %`) / `557,501,107` | **`1,400.32`** · **`5.45×`** · `+15.95 %` | **`1,241.06`** · **`6.15×`** · `+25.64 %` | **`1,226.09`** · **`6.23×`** · `+25.86 %` | `slower1t`: `0/10`; `p10/med`: `4.03×/5.15×` (`8t`), `4.52×/5.67×` (`16t`); `#45` (`217.26M` N) `2,541.2 → 414.1 / 346.5` ms |
| `FFO #50–59` (`10`) | `198,414.31` (`0.50 %`) / `13,168,018,346` | **`29,923.87`** · **`6.63×`** · `+9.48 %` | **`25,219.56`** · **`7.87×`** · `+16.76 %` | **`24,805.91`** · **`8.00×`** · `+17.18 %` | `slower1t`: `0/10`; `p10/med`: `3.49×/6.69×` (`8t`), `3.62×/7.75×` (`16t`); `#55` (`6.14B` N = `48.9 %` of `1t`) `97,048.0 → 13,909.8 / 11,066.0` ms |

  - **Individual P5.1 `1t` FFO exact nodes & wall times (`clang-release`, `hb=19`):**
    - `#40–49` (`557,501,107` N): `#40` `20e a2 +38` `9,258,558` N (`95.30` ms), `#41` `22e h4 0` `11,190,206` N (`140.49` ms), `#42` `22e g2 +6` `22,216,092` N (`231.39` ms), `#43` `23e g3 -12` `39,693,990` N (`622.74` ms), `#44` `23e d2 -14` `8,024,715` N (`127.85` ms), `#45` `24e b2 +6` `217,262,775` N (`2,541.22` ms), `#46` `24e b3 -8` `41,872,340` N (`557.70` ms), `#47` `25e g2 +4` `11,441,941` N (`156.64` ms), `#48` `25e f6 +28` `71,039,210` N (`1,421.67` ms), `#49` `26e e1 +16` `125,501,280` N (`1,739.84` ms).
    - `#50–59` (`13,168,018,346` N): `#50` `26e d8 +10` `561,465,591` N (`9.44` s), `#51` `27e e2 +6` `165,214,068` N (`2.44` s), `#52` `27e a3 0` `172,776,738` N (`2.30` s), `#53` `28e d8 -2` `1,093,140,671` N (`15.41` s), `#54` `28e c7 -2` `2,260,665,089` N (`28.86` s), `#55` `29e g6 0` `6,136,558,781` N (`97.05` s), `#56` `29e h5 +2` `490,948,969` N (`8.10` s), `#57` `30e a6 -10` `1,553,336,912` N (`23.80` s), `#58` `30e g1 +4` `724,723,597` N (`11.39` s), `#59` `34e h4 +64` `9,187,930` N (`0.13` s).
  - **Warmed `WASM ST / MT1 / MT4` Whole-Pass Scaling (`5` passes each, `hb=19`, `MT1` denominator for `MT4`):**
    - `mid-d10` (`100`): `ST` **`185.80 ms`** (`2,810,549` N) | `MT1` **`186.59 ms`** (`2,810,549` N) | `MT4` **`113.87 ms`** (`3,777,634` N, **`T_MT1/T_MT4 = 1.64×`**, `+34.41 %` inf).
    - `mid-d12` (`100`): `ST` **`435.16 ms`** (`6,474,345` N) | `MT1` **`436.48 ms`** (`6,474,345` N) | `MT4` **`242.07 ms`** (`8,761,037` N, **`T_MT1/T_MT4 = 1.80×`**, `+35.32 %` inf).
    - `FFO #40–44` (`5`): `ST` **`2,010.20 ms`** (`90,383,561` N) | `MT1` **`2,008.78 ms`** (`90,383,561` N) | `MT4` **`608.35 ms`** (`91,727,692` N, **`T_MT1/T_MT4 = 3.30×`**, `+1.49 %` inf).
- **Verified Post-`SP02` Binary Hashes on Disk (2026-12-18):**
  - `Stello.Cpp/build/clang-release/stello_engine.dll` == staged `Stello.Benchmark`/`Stello.Trainer` `stello_engine.dll`: **`10,025,472` B** · SHA-256 `3D6FA0A832F8DCEBC5527FFC3471B87F9FFE55C03D11BC8EC3A4193655AC997B` (`zmm = 0`; byte-identical engine code to untouched `ref/stello_engine_v7_sp01.dll` `7D837F1E...`, PE link timestamp refreshed).
  - `Stello.Cpp/build/clang-release/stello-cpp.exe`: **`10,637,312` B** · SHA-256 `3C7FC1A4E054BA822A3CAC874631B3261F76EE48464A32941690064FE2E9C46C` (`zmm = 0`).
  - Production WASM (`Stello.Net/Stello.Web/wwwroot/{engine,engine-mt}`): byte-for-byte identical to `SP01` (`stello_wasm.js` `9ABE2866...`, ST `stello_wasm_bg.wasm` `5FB5E72C...`, MT `stello_wasm_bg.wasm` `87A19857...`).

### 4. Cross-Phase Leads, Exclusions & Handoff (`SP02 → SP03`)

- **Cross-phase lead passed to `SP03` ([SP03 - Second Pass Search.md](../Prompts/Making%20stello%207.0%20prompts/SP03%20-%20Second%20Pass%20Search.md)):**
  - Across `312` timed games (`13,374` completed ordinary midgame root wide confirmations), **`3,182 / 13,374` (`23.79 %`)** returned `wide < scout` and **`2,903 / 13,374` (`21.71 %`)** contradicted the same-alpha scout outright (`wide <= cur_alpha`): `10.04 %` (`319 / 3,178`) on serial root PVS, **`25.14 %` (`2,532 / 10,070`) on parallel `WaveSplitNode` confirmations**, and `41.27 %` (`52 / 126`) on wave serial-tail fallbacks.
  - Furthermore, **`66.1 %–76.5 %`** of `InFlightTable` overlapping arrivals are same-thread shallow MPC verifiers colliding with their own caller's slot. Separate selective bound/verifier reliability (including TT horizon substitution) from vote arbitration in `SP03`.
- **Cross-phase lead passed to `SP04` ([SP04 - Second Pass Endgame.md](../Prompts/Making%20stello%207.0%20prompts/SP04%20-%20Second%20Pass%20Endgame.md)):**
  - Extend `SP01`'s below-floor ETC provenance lead with producing worker/stage versus displaced worker-local entries (`64.87M <= 13e` ordinary + `143.68M <= 9e` selective `LocalTable` hits vs `8.22M` shared `< 14e SEL_EXACT` TT/ETC hits in `12` `500 ms 8t` games) and `116.84M` completed descendant stores inside aborted split children (`2.04M` later resolving TT/ETC hits).
  - On solver-root (`EndgameChild`, `stage == 0`) wide-wave serial-tail fallbacks, `312` timed games recorded `0` fallbacks / `0` confirm stops during timed `WLD`/`Exact`; verify forced routes separately in `SP04` without promoting any scout to a proof.
- **Screened-out items:** All scheduling sweeps and exclusions in [making-stello-7-0-second-pass-plan.md](making-stello-7-0-second-pass-plan.md#phase-2-threads) remain closed, along with rejected/stopped `SP02` Items `1`, `2`, `3`, and `4`.
- **Handoff Target (fresh conversation):** **[SP03 - Second Pass Search.md](../Prompts/Making%20stello%207.0%20prompts/SP03%20-%20Second%20Pass%20Search.md)** (**Single Agent: Neon** `Extra High`), holding `SP01` Item 2A (`ref/stello_engine_v7_sp01.dll` `7D837F1E...`) and `stello-eval.bin` (`6840E3C0...`) fixed.
