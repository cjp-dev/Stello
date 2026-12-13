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
