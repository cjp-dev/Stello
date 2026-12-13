# Stello 7.0 Findings

Working notes, benchmark baselines, and gate records for [making-stello-7-0-plan.md](making-stello-7-0-plan.md) on branch `feature/stello-7.0`.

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
