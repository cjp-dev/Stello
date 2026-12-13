# Stello 6.0 Findings

Working notes, benchmark baselines, and gate records for [making-stello-6-0-plan.md](making-stello-6-0-plan.md) on branch `feature/stello-6.0`.

---

## Environment and Branch Setup

- **Branch:** `feature/stello-6.0`, branched from `main` at commit `caffe06` (`Updated making-stello-6-0-plan.md`, following `v5.0` at `473d0dc`).
- **Primary machine:** AMD Ryzen 7 7800X3D 8-Core Processor (16 logical processors, Zen 4, 96 MB L3, AVX-512VL/CD/DQ/VNNI) + NVIDIA GeForce RTX 4080, Windows x64.
- **Toolchains:**
  - Clang `23.1.5` (`x86_64-pc-windows-msvc`), CMake `3.31` + Ninja, Visual Studio 2022 BuildTools (`vcvars64.bat`).
  - .NET SDK `10.0.401` (`Stello.Net/Stello.Net.slnx`).
  - Node.js `v24.19.0`.

---

## Phase 0 — Set-up, the 5.0 Baseline, and Native External Match Harnesses

*(Gate P0 complete: Items 1–5, `v5.0-ref/` benchmarks, WASM 5.0 ST/MT baseline, external FFO `#40–59` benchmarks, and all `30/30` `starts-v6.txt` baseline matches [`35,220` games] completed and verified.)*

### 1. Preserved 5.0 Reference Engine (`stello-v5`)

- Preserved the release 5.0 `stello_engine.dll` (`stello_version() = 50000`, ABI `3`) as `Stello.Cpp/ref/stello_engine_v5.dll` (git-ignored):
  - Size: `9,418,752` bytes
  - SHA-256: `15DDA751EC045B89F63493F7CBB16B2CBC2C064F5052EFAE79406657458B78F3`
- Added `engine=stello-v5` / `--engine stello-v5` across [StelloLibraryMatchPlayer.cs](../Stello.Net/tools/Stello.Benchmark/StelloLibraryMatchPlayer.cs) (`StelloLibrary.ResolveV5`), [Stello.Benchmark.csproj](../Stello.Net/tools/Stello.Benchmark/Stello.Benchmark.csproj), [MatchCommands.cs](../Stello.Net/tools/Stello.Benchmark/MatchCommands.cs), and [BenchSearcher.cs](../Stello.Net/tools/Stello.Benchmark/BenchSearcher.cs), with validation and live search tests in [StelloLibraryMatchTests.cs](../Stello.Net/Egaroucid.Engine.Tests/StelloLibraryMatchTests.cs).
- Smoke match (`1` start / `2` games, `100 ms`, `1t`, `--workers 1`): `v5` vs `stello-v5` scored `1.0/2` (`50.0 %`, `21.07M` vs `21.42M` nps, avg depth `16.56 / 16.59`, `56 / 100 ms` vs `57 / 100 ms`, `6 s`).

### 2. Deterministic `IDisposable` Match-Player & Benchmark Cleanup

- Wrapped worker-local `playerA` / `playerB` in `try/finally` disposal inside `EngineMatch.Work()` ([BookMatch.cs](../Stello.Net/Stello.Engine/BookMatch.cs)), wrapped `players` in `QualityCommands.MidQuality()` ([QualityCommands.cs](../Stello.Net/tools/Stello.Benchmark/QualityCommands.cs)), implemented `IDisposable` on `BenchSearcher` ([BenchSearcher.cs](../Stello.Net/tools/Stello.Benchmark/BenchSearcher.cs)), and disposed `searcher` via `using` in `BenchCommands.SolveBench` and `BenchCommands.MidBench` ([BenchCommands.cs](../Stello.Net/tools/Stello.Benchmark/BenchCommands.cs)).
- Verified deterministic cleanup on both normal completion and mid-match cancellation in `EngineMatch_DisposesPlayersOnCompletionAndCancellation` ([BenchmarkTests.cs](../Stello.Net/Stello.Engine.Tests/BenchmarkTests.cs)).

### 3. Direct Native C Edax Harness (`engine=edax` — `Edax 4.7`)

- Benchmarked Clang `-march=native` builds of `edax-reversi-master` (**Edax `4.7`**, `#define EDAX_VERSION "4.7"`, `wEdax-native.exe -version`: `Edax version 4.7`; zero upstream source edits) on `-bench 20 -n 1 -eval-file ..\bin\data\eval.dat` (`1,337,611,062` nodes total):
  - Default `-march=native` (AVX2 `MOVE_GENERATOR_AVX_ACEPCK` + `COUNT_LAST_FLIP_BMI2`): `15.970 s` (`83.76M` nps)
  - `-march=native -D__AVX512__` (`MOVE_GENERATOR_AVX512CD` + `COUNT_LAST_FLIP_BMI2`): **`15.549 s` (`86.03M` nps)**
  - `-march=native -D__AVX512__ -DCOUNT_LAST_FLIP=COUNT_LAST_FLIP_AVX512CD`: `15.860 s` (`84.34M` nps)
- Built PGO-optimized `edax-reversi-master/bin/wEdax-native.exe` with `-march=native -D__AVX512__` (`15.891 s` / `84.17M` nps on `-bench 20 -n 1`, git-ignored).
- Added [EdaxMatchPlayer.cs](../Stello.Net/tools/Stello.Benchmark/EdaxMatchPlayer.cs) speaking `-xboard -q -book-usage off -ponder off -h <bits> -n <threads>` (default `hash-bits=21`, ~54 MB; TT-preserving `usermove` sync within a game and `setboard` reset on `NewGame()`) and wired `engine=edax` into `MatchCommands`, `BenchSearcher`, and `Program.cs`.
- Verified in `EdaxPlayer_SearchesMovetimeDepthSolvePassAndDisposesCleanly` (FFO `#40` `+38 a2`, `TimePerMove`, `usermove` continuity, `threads=2`, clean `quit` shutdown) and `100 ms` smoke matches (`1t`: `45.33M` nps, avg depth `20.50`, `57 / 109 ms`; `8t`: `209.02M` nps, avg depth `23.84`, `53 / 109 ms`; zero lingering processes).

### 3B. Direct Native C Edax AVX Harness (`engine=edax-avx` — `Edax AVX 4.5.7`)

- Benchmarked `edax-reversi-AVX-master` (**Edax AVX `4.5.7`**, `#define VERSION_STRING "4.5.7"`, `wEdax-avx-native.exe -version`: `Edax version 4.5.7`, post-`v4.5.6.1` `master`; zero source edits, `-eval-file ..\..\edax-reversi-master\bin\data\eval.dat`) on `-bench 20 -n 1` (`1,357,814,664` nodes across candidates 1–5; `1,532,305,569` on GFNI+highcut):
  - Clang `v4` (`-march=native -mprefer-vector-width=256`): `15.437 s` (`87.96M` nps) → PGO re-bench `15.312 s` (`88.68M` nps)
  - `clang-cl` (`-march=native -mprefer-vector-width=256 /arch:AVX512`): `15.438 s` (`87.95M` nps)
  - Clang `v4` + `-DLASTFLIP_HIGHCUT`: `15.889 s` (`85.46M` nps)
  - MSVC `vc-x64-v4` (`/GL /arch:AVX512 /vlen=256`): `15.969 s` (`85.03M` nps)
  - Clang `v4` + `-DMOVE_GENERATOR=MOVE_GENERATOR_AVXGFNI`: `16.374 s` (`82.93M` nps)
  - Clang `v4` + `GFNI` + `LASTFLIP_HIGHCUT`: `19.157 s` (`79.99M` nps)
  - **Clang `v4` PGO (`-fprofile-instr-generate` trained on `fforum-20-39.obf` + `-bench 18`, then `-fprofile-instr-use`): `14.827 s` (`91.58M` nps)** (`+8.8 %` NPS over `edax-reversi-master`'s `15.891 s` / `84.17M` nps).
- Saved winner as git-ignored `edax-reversi-AVX-master/bin/wEdax-avx-native.exe` (`701,952` bytes), extended [EdaxMatchPlayer.cs](../Stello.Net/tools/Stello.Benchmark/EdaxMatchPlayer.cs) (`EdaxVariant.Avx`, `EDAX_AVX_BIN`, default `hash-bits=21`), and wired `engine=edax-avx` / `--engine edax-avx` into `MatchCommands`, `BenchSearcher`, and `Program`.
- Verified in `EdaxAvxPlayer_SearchesMovetimeDepthSolvePassAndDisposesCleanly` and `100 ms` smoke matches (`1t`: `46.68M` nps, avg depth `20.88`, `58 / 116 ms`, `6 s`; `8t`: `238.66M` nps, avg depth `24.42`, `53 / 113 ms`, `5 s`; zero lingering processes).

### 4. Direct Native C++ Egaroucid Harness (`engine=egaroucid-cpp` — `Egaroucid 7.8.4`)

- Created standalone driver [Stello.Net/tools/Egaroucid.Runner/](../Stello.Net/tools/Egaroucid.Runner/README.md) (`runner.cpp`, `build.cmd`, `README.md`, zero upstream edits to `Egaroucid-main/`, **Egaroucid `7.8.4`**: `EGAROUCID_ENGINE_VERSION "7.8"` + `EGAROUCID_GUI_VERSION "4"`) and built `bin/egaroucid-runner.exe` (git-ignored).
- Benchmarked `solve-bench --engine egaroucid-cpp --from 40 --to 44 --passes 1` (`82,691,350` nodes, all exact, `hash-bits=21`):
  - `-march=native -DHAS_AVX512 -DHAS_AMD_PROCESSOR`: **`1.390 s` (`59.51M` nps)**
  - `-march=native -DHAS_AMD_PROCESSOR` (AVX2-only): `1.479 s` (`55.91M` nps)
- Added [EgaroucidCppMatchPlayer.cs](../Stello.Net/tools/Stello.Benchmark/EgaroucidCppMatchPlayer.cs) (default `hash-bits=21`, ~48 MB) and wired `engine=egaroucid-cpp` into `MatchCommands`, `BenchSearcher`, and `Program.cs`.
- Verified in `EgaroucidCppPlayer_SearchesMovetimeLevelSolveMtAndDisposesCleanly` (FFO `#40` `+38 a2`, `movetime`, `level`, `threads=2`, clean `quit` shutdown) and `100 ms` smoke matches (`1t`: `14.42M` nps, avg depth `11.35`, `60 / 115 ms`; `8t`: `87.92M` nps, avg depth `17.67`, `54 / 112 ms`; zero lingering processes).

### 5. Prefix-Free `starts-v6.txt` Match Start Suite

- Added `--prefix-free` to `Stello.Benchmark make-starts` ([MatchCommands.cs](../Stello.Net/tools/Stello.Benchmark/MatchCommands.cs), [Program.cs](../Stello.Net/tools/Stello.Benchmark/Program.cs)), switched `MatchCommands.LoadStarts(null)` default to `Data/starts-v6.txt` (keeping `starts.txt` untouched and explicit default for `make-positions` and `make-exact`).
- Generated [Stello.Net/tools/Stello.Benchmark/Data/starts-v6.txt](../Stello.Net/tools/Stello.Benchmark/Data/starts-v6.txt) via `make-starts --plies 10-14 --max-value 220 --prefix-free` (**`587` starts / `1,174` games**, `0 %` ancestor–descendant overlap).
- Verified in `StartsV6File_HoldsPrefixFreeBalancedBookLines` and `MakeStarts_PrefixFree_RemovesAncestorsAndKeepsDeepest`.

### 5B. `stello-cpp microbench` Per-Primitive Cycle Baseline

- Added [microbench.hpp](../Stello.Cpp/src/search/microbench.hpp), [microbench_impl.hpp](../Stello.Cpp/src/search/microbench_impl.hpp), `stello-cpp microbench` ([main.cpp](../Stello.Cpp/src/cli/main.cpp)), `microbench_portable_and_v3_parity_tests` ([search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp)), and `stello_cli_microbench` CTest (`repeats = 500,000`, `warmup = 1,000`, `64` samples, `__rdtsc()` CPU cycles, `clang-release` on 7800X3D):

| Primitive | `--cpu auto` (`v3/avx2`) Cycles (min < mean ± sd < max) | `--cpu portable` Cycles (min < mean ± sd < max) | Checksum (`v3 == portable`) |
|---|---|---|---|
| `flips` | `5.98 < 6.35 ± 0.50 < 9.20` | `17.46 < 17.73 ± 0.18 < 18.15` | `da4c9d7fdfcb5660` |
| `last_flip_count` | `4.36 < 4.54 ± 0.14 < 5.01` | `4.38 < 4.51 ± 0.11 < 4.80` | `71bce4877bbeb380` |
| `solve_1` | `7.76 < 7.99 ± 0.16 < 8.40` | `11.59 < 12.03 ± 0.22 < 12.72` | `71bce48788869ce0` |
| `legal_moves` | `8.74 < 9.28 ± 0.47 < 10.90` | `33.48 < 34.02 ± 0.69 < 38.90` | `fbd24755bc7c7d20` |
| `potential_mobility` | `6.21 < 6.50 ± 0.29 < 8.18` | `17.61 < 18.01 ± 0.30 < 18.63` | `71bce487a9412720` |
| `legal_and_potential` | `15.59 < 15.86 ± 0.20 < 16.49` | `40.65 < 41.14 ± 0.31 < 41.93` | `fbd2475603ea7fe0` |
| `stable_of` | `30.64 < 31.08 ± 0.26 < 31.64` | `30.56 < 31.14 ± 0.27 < 31.71` | `3a7999385805bc58` |
| `eval_sum` | `160.58 < 162.28 ± 3.98 < 191.36` | `166.16 < 167.40 ± 0.84 < 170.16` | `71bce487f75f90e0` |
| `eval_after_move` | `161.49 < 162.96 ± 0.82 < 165.29` | `204.45 < 206.19 ± 0.97 < 211.19` | `71bce48810567f00` |
| `eval_advance` | `27.75 < 28.60 ± 0.38 < 29.23` | `70.33 < 72.30 ± 4.41 < 105.77` | `71bce48dc4d33360` |

### 5C. Stello 5.0 Reference Benchmarks (`Plans/benchmark-results/v5.0-ref/`)

Recorded on idle CPU (`hash-bits=19`, `stello` / `50000`, all FFO and random-endgame solves verified 100 % exact):

| Benchmark | Positions | Limits | Threads | Passes | Nodes | Time | Speed | Scaling vs 1t | File |
|---|---:|---|---:|---:|---:|---:|---:|---:|---|
| `midgame-depth10` | 100 | depth 10 | 1 | 3 | 3,083,842 | 0.237 s | 13.02M nps | — | [midgame-depth10.json](benchmark-results/v5.0-ref/midgame-depth10.json) |
| `midgame-depth12` | 100 | depth 12 | 1 | 3 | 8,120,201 | 0.631 s | 12.86M nps | — | [midgame-depth12.json](benchmark-results/v5.0-ref/midgame-depth12.json) |
| `midgame-depth14` | 100 | depth 14 | 1 | 3 | 22,875,227 | 1.780 s | 12.85M nps | — | [midgame-depth14.json](benchmark-results/v5.0-ref/midgame-depth14.json) |
| `midgame-depth16` | 100 | depth 16 | 1 | 3 | 60,566,022 | 4.549 s | 13.31M nps | 1.00× | [midgame-depth16.json](benchmark-results/v5.0-ref/midgame-depth16.json) |
| `midgame-depth16-8t` | 100 | depth 16 | 8 | 3 | 83,837,665 | 1.526 s | 54.95M nps | 2.98× (+38.4 % nodes) | [midgame-depth16-8t.json](benchmark-results/v5.0-ref/midgame-depth16-8t.json) |
| `midgame-depth16-16t` | 100 | depth 16 | 16 | 3 | 99,072,287 | 1.426 s | 69.50M nps | 3.19× (+63.6 % nodes) | [midgame-depth16-16t.json](benchmark-results/v5.0-ref/midgame-depth16-16t.json) |
| `midgame-random-depth8` | 1,000 | depth 8 | 1 | 3 | 8,699,892 | 0.640 s | 13.59M nps | — | [midgame-random-depth8.json](benchmark-results/v5.0-ref/midgame-random-depth8.json) |
| `midgame-handover-depth12` | 300 | depth 12 | 1 | 3 | 303,631,734 | 4.531 s | 67.02M nps | — | [midgame-handover-depth12.json](benchmark-results/v5.0-ref/midgame-handover-depth12.json) |
| `ffo-40-49` | 10 | solve | 1 | 1 | 1,070,469,669 | 16.664 s | 64.24M nps | 1.00× | [ffo-40-49.json](benchmark-results/v5.0-ref/ffo-40-49.json) |
| `ffo-40-49-8t` | 10 | solve | 8 | 1 | 1,170,579,879 | 3.114 s | 375.96M nps | 5.35× (+9.4 % nodes) | [ffo-40-49-8t.json](benchmark-results/v5.0-ref/ffo-40-49-8t.json) |
| `ffo-40-49-16t` | 10 | solve | 16 | 1 | 1,258,992,039 | 2.629 s | 478.91M nps | 6.34× (+17.6 % nodes) | [ffo-40-49-16t.json](benchmark-results/v5.0-ref/ffo-40-49-16t.json) |
| `ffo-50-59-8t` | 10 | solve | 8 | 1 | 37,576,557,005 | 105.095 s | 357.55M nps | 5.33× (+23.1 % nodes)* | [ffo-50-59-8t.json](benchmark-results/v5.0-ref/ffo-50-59-8t.json) |
| `ffo-50-59-16t` | 10 | solve | 16 | 1 | 42,951,931,459 | 93.144 s | 461.14M nps | 6.01× (+40.8 % nodes)* | [ffo-50-59-16t.json](benchmark-results/v5.0-ref/ffo-50-59-16t.json) |
| `endgame-random-14-24` | 500 | solve | 1 | 1 | 27,755,239,908 | 364.674 s | 76.11M nps | — | [endgame-random-14-24.json](benchmark-results/v5.0-ref/endgame-random-14-24.json) |

\* `ffo-50-59` 8t/16t scaling is computed against the identical-binary 2026-11-22 Stello 5.0 1t reference ([p7_v5_ffo50-59_1t.json](benchmark-results/p7_v5_ffo50-59_1t.json): `30,513,267,013` nodes, `559.648 s`).

### 5D. WebAssembly 5.0 ST/MT Baseline

- **Artifact sizes (raw / gzip / brotli):**
  - `Stello.Web/wwwroot/engine/stello_wasm.js`: `10,423` / `2,726` / `2,433` B
  - `Stello.Web/wwwroot/engine/stello_wasm_bg.wasm`: `9,136,543` / `8,974,551` / `8,954,923` B
  - `Stello.Web/wwwroot/engine-mt/stello_wasm.js`: `10,423` / `2,726` / `2,433` B
  - `Stello.Web/wwwroot/engine-mt/stello_wasm_bg.wasm`: `9,167,007` / `8,985,554` / `8,964,314` B
- **Node.js `v24.19.0` benchmarks (`hash-bits=19`, `3` passes midgame, `2` passes `ffo-40-44`, all exact; reported as `best-per-pos sum / median pass`):**

| Variant | `mid-d10` (100 pos) | `mid-d12` (100 pos) | `ffo-40-44` (5 pos) |
|---|---|---|---|
| `ST 1t` (`engine`) | `3,083,842` nodes, `376.3 / 384.9 ms` (`8.20M / 8.01M` nps) | `8,120,201` nodes, `992.1 / 999.1 ms` (`8.18M / 8.13M` nps) | `122,045,591` nodes, `2995.1 / 3000.1 ms` (`40.75M / 40.68M` nps) |
| `MT 1t` (`engine-mt`) | `3,083,842` nodes, `385.8 / 391.2 ms` (`7.99M / 7.88M` nps) | `8,120,201` nodes, `1022.2 / 1027.9 ms` (`7.94M / 7.90M` nps) | `122,045,591` nodes, `3003.5 / 3018.9 ms` (`40.63M / 40.43M` nps) |
| `MT 4t` (`engine-mt`) | `5,031,656` nodes, `291.1 / 302.9 ms` (`17.29M / 16.61M` nps) | `12,583,610` nodes, `649.4 / 679.8 ms` (`19.38M / 18.51M` nps) | `139,599,178` nodes, `1106.2 / 1129.3 ms` (`126.19M / 123.62M` nps) |

### 5E. Same-Machine FFO `#40–49` and `#50–59` Comparisons (`solve-bench`, 1 Pass, All Exact)

Defaults: `hash-bits=19` for Stello (`stello`, `stello-v4`) and `hash-bits=21` for external engines (`egaroucid-cpp`, `edax`, `edax-avx`).

#### FFO `#40–49` (`10` positions)

| Engine | Threads | Hash Bits | Total Nodes | Total Time | Nodes/s | Scaling vs 1t | File |
|---|---:|---:|---:|---:|---:|---:|---|
| `Stello 5.0` (`stello`) | 1 | 19 | 1,070,469,669 | 16.664 s | 64.24M | 1.00× | [ffo-40-49.json](benchmark-results/v5.0-ref/ffo-40-49.json) |
| `Stello 4.0` (`stello-v4`) | 1 | 19 | 1,115,666,701 | 23.409 s | 47.66M | 1.00× | [p0_v4_ffo40-49_1t.json](benchmark-results/p0_v4_ffo40-49_1t.json) |
| `Egaroucid` (`egaroucid-cpp`) | 1 | 21 | **512,627,776** | **9.470 s** | 54.13M | 1.00× | [p0_egaroucid_cpp_ffo40-49_1t.json](benchmark-results/p0_egaroucid_cpp_ffo40-49_1t.json) |
| `Edax` (`edax`) | 1 | 21 | 939,357,096 | 11.906 s | 78.90M | 1.00× | [p0_edax_ffo40-49_1t.json](benchmark-results/p0_edax_ffo40-49_1t.json) |
| `Edax AVX` (`edax-avx`) | 1 | 21 | 933,274,231 | 11.496 s | **81.18M** | 1.00× | [p0_edax_avx_ffo40-49_1t.json](benchmark-results/p0_edax_avx_ffo40-49_1t.json) |
| `Stello 5.0` (`stello`) | 8 | 19 | 1,170,579,879 | 3.114 s | 375.96M | 5.35× (+9.4 % nodes) | [ffo-40-49-8t.json](benchmark-results/v5.0-ref/ffo-40-49-8t.json) |
| `Stello 4.0` (`stello-v4`) | 8 | 19 | 1,625,810,698 | 6.385 s | 254.63M | 3.67× (+45.7 % nodes) | [p0_v4_ffo40-49_8t.json](benchmark-results/p0_v4_ffo40-49_8t.json) |
| `Egaroucid` (`egaroucid-cpp`) | 8 | 21 | **728,998,978** | 2.380 s | 306.28M | 3.98× (+42.2 % nodes) | [p0_egaroucid_cpp_ffo40-49_8t.json](benchmark-results/p0_egaroucid_cpp_ffo40-49_8t.json) |
| `Edax` (`edax`) | 8 | 21 | 1,014,232,221 | 2.158 s | 469.99M | 5.52× (+8.0 % nodes) | [p0_edax_ffo40-49_8t.json](benchmark-results/p0_edax_ffo40-49_8t.json) |
| `Edax AVX` (`edax-avx`) | 8 | 21 | 987,761,820 | **2.034 s** | **485.57M** | 5.65× (+5.8 % nodes) | [p0_edax_avx_ffo40-49_8t.json](benchmark-results/p0_edax_avx_ffo40-49_8t.json) |
| `Stello 5.0` (`stello`) | 16 | 19 | 1,258,992,039 | 2.629 s | 478.91M | 6.34× (+17.6 % nodes) | [ffo-40-49-16t.json](benchmark-results/v5.0-ref/ffo-40-49-16t.json) |

#### FFO `#50–59` (`10` positions)

| Engine | Threads | Hash Bits | Total Nodes | Total Time | Nodes/s | Scaling vs 1t | File |
|---|---:|---:|---:|---:|---:|---:|---|
| `Stello 5.0` (`stello`)* | 1 | 19 | 30,513,267,013 | 559.648 s | 54.52M | 1.00× | [p7_v5_ffo50-59_1t.json](benchmark-results/p7_v5_ffo50-59_1t.json) |
| `Stello 4.0` (`stello-v4`)* | 1 | 19 | 25,419,468,677 | 586.495 s | 43.34M | 1.00× | [p7_v4_ffo50-59_1t.json](benchmark-results/p7_v4_ffo50-59_1t.json) |
| `Egaroucid` (`egaroucid-cpp`) | 1 | 21 | **15,543,366,497** | 325.701 s | 47.72M | 1.00× | [p0_egaroucid_cpp_ffo50-59_1t.json](benchmark-results/p0_egaroucid_cpp_ffo50-59_1t.json) |
| `Edax` (`edax`) | 1 | 21 | 24,086,394,724 | 265.765 s | 90.63M | 1.00× | [p0_edax_ffo50-59_1t.json](benchmark-results/p0_edax_ffo50-59_1t.json) |
| `Edax AVX` (`edax-avx`) | 1 | 21 | 23,637,594,214 | **253.005 s** | **93.43M** | 1.00× | [p0_edax_avx_ffo50-59_1t.json](benchmark-results/p0_edax_avx_ffo50-59_1t.json) |
| `Stello 5.0` (`stello`) | 8 | 19 | 37,576,557,005 | 105.095 s | 357.55M | 5.33× (+23.1 % nodes) | [ffo-50-59-8t.json](benchmark-results/v5.0-ref/ffo-50-59-8t.json) |
| `Stello 4.0` (`stello-v4`) | 8 | 19 | 39,256,125,746 | 146.450 s | 268.05M | 4.00× (+54.4 % nodes) | [p0_v4_ffo50-59_8t.json](benchmark-results/p0_v4_ffo50-59_8t.json) |
| `Egaroucid` (`egaroucid-cpp`) | 8 | 21 | **15,859,140,638** | 50.333 s | 315.09M | 6.47× (+2.0 % nodes) | [p0_egaroucid_cpp_ffo50-59_8t.json](benchmark-results/p0_egaroucid_cpp_ffo50-59_8t.json) |
| `Edax` (`edax`) | 8 | 21 | 24,986,454,798 | 39.434 s | 633.63M | 6.74× (+3.7 % nodes) | [p0_edax_ffo50-59_8t.json](benchmark-results/p0_edax_ffo50-59_8t.json) |
| `Edax AVX` (`edax-avx`) | 8 | 21 | 24,535,845,905 | **38.487 s** | **637.50M** | 6.57× (+3.8 % nodes) | [p0_edax_avx_ffo50-59_8t.json](benchmark-results/p0_edax_avx_ffo50-59_8t.json) |
| `Stello 5.0` (`stello`) | 16 | 19 | 42,951,931,459 | 93.144 s | 461.14M | 6.01× (+40.8 % nodes) | [ffo-50-59-16t.json](benchmark-results/v5.0-ref/ffo-50-59-16t.json) |

\* `Stello 5.0` and `Stello 4.0` `FFO #50–59` `1t` rows reference the identical-binary 2026-11-22 `p7_*` JSONs.

### 6. Phase 0 Baseline Matches (`starts-v6.txt`, `1,174` Games Each, `book=off`, Side B = `Stello 5.0`)

*(Complete: all `30/30` matches = `35,220` games recorded on `starts-v6.txt`.)*

| # | Opponent | Time | Threads | Score (95 % CI) | W / D / L | Elo (95 % CI) | LOS | Discs/g | Avg Depth (A / B) | First Solve (A / B) | NPS (A / B) | Wall Time |
|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| 1 | `Stello 4.0` (`v4`) | 100 ms | 1t | **60.6 %** (58.2–63.1 %) | `+620 =184 −370` | **+75** (+57 to +93) | 100.0 % | +1.6 ± 0.3 | 16.23 / 17.37 | 21.3 / 20.4 | 15.16M / 19.90M | [6m 12s](benchmark-results/match_p0_v5_vs_v4_100ms_1t.md) |
| 2 | `Stello 2.0` (`v2`) | 100 ms | 1t | **72.4 %** (70.2–74.6 %) | `+773 =154 −247` | **+168** (+149 to +187) | 100.0 % | +3.6 ± 0.3 | 14.34 / 17.43 | 20.6 / 20.5 | 6.69M / 20.31M | [6m 17s](benchmark-results/match_p0_v5_vs_v2_100ms_1t.md) |
| 3 | `Stello 1` (`v1`) | 100 ms | 1t | **98.2 %** (97.6–98.9 %) | `+1143 =20 −11` | **+696** (+641 to +776) | 100.0 % | +17.6 ± 0.5 | 11.06 / 17.41 | 19.2 / 20.9 | 5.06M / 20.40M | [6m 29s](benchmark-results/match_p0_v5_vs_v1_100ms_1t.md) |
| 4 | `Egaroucid` (`egaroucid-cpp`) | 100 ms | 1t | **73.3 %** (71.1–75.4 %) | `+781 =158 −235` | **+175** (+156 to +195) | 100.0 % | +3.3 ± 0.3 | 11.54 / 17.25 | 20.0 / 20.5 | 11.26M / 18.69M | [6m 44s](benchmark-results/match_p0_v5_vs_egaroucid_cpp_100ms_1t.md) |
| 5 | `Edax` (`edax`) | 100 ms | 1t | **38.5 %** (36.3–40.8 %) | `+342 =221 −611` | **−81** (−98 to −65) | 0.0 % | −1.3 ± 0.3 | 21.63 / 17.25 | 21.7 / 20.3 | 38.83M / 18.99M | [6m 23s](benchmark-results/match_p0_v5_vs_edax_100ms_1t.md) |
| 6 | `Stello 4.0` (`v4`) | 100 ms | 8t | **60.4 %** (58.1–62.8 %) | `+608 =203 −363` | **+74** (+57 to +91) | 100.0 % | +1.4 ± 0.2 | 18.60 / 20.28 | 23.2 / 22.8 | 105.56M / 121.54M | [45m 59s](benchmark-results/match_p0_v5_vs_v4_100ms_8t.md) |
| 7 | `Egaroucid` (`egaroucid-cpp`) | 100 ms | 8t | **48.0 %** (45.7–50.4 %) | `+445 =238 −491` | **−14** (−30 to +3) | 5.0 % | −0.3 ± 0.2 | 20.41 / 20.25 | 23.0 / 22.7 | 83.29M / 118.87M | [48m 17s](benchmark-results/match_p0_v5_vs_egaroucid_cpp_100ms_8t.md) |
| 8 | `Edax` (`edax`) | 100 ms | 8t | **37.5 %** (35.5–39.6 %) | `+311 =259 −604` | **−89** (−104 to −73) | 0.0 % | −1.2 ± 0.2 | 25.02 / 20.26 | 24.0 / 22.6 | 214.73M / 119.69M | [46m 20s](benchmark-results/match_p0_v5_vs_edax_100ms_8t.md) |
| 9 | `Stello 4.0` (`v4`) | 500 ms | 1t | **59.9 %** (57.8–62.1 %) | `+594 =219 −361` | **+70** (+54 to +86) | 100.0 % | +1.4 ± 0.2 | 19.05 / 20.47 | 23.4 / 22.9 | 16.30M / 21.13M | [28m 20s](benchmark-results/match_p0_v5_vs_v4_500ms_1t.md) |
| 10 | `Stello 2.0` (`v2`) | 500 ms | 1t | **68.9 %** (66.7–71.1 %) | `+708 =201 −265` | **+138** (+120 to +156) | 100.0 % | +2.5 ± 0.2 | 17.25 / 20.45 | 22.7 / 23.0 | 7.19M / 21.17M | [28m 43s](benchmark-results/match_p0_v5_vs_v2_500ms_1t.md) |
| 11 | `Stello 1` (`v1`) | 500 ms | 1t | **97.8 %** (97.1–98.6 %) | `+1138 =21 −15` | **+661** (+610 to +734) | 100.0 % | +14.1 ± 0.5 | 12.90 / 20.48 | 20.8 / 23.4 | 5.08M / 21.69M | [30m 13s](benchmark-results/match_p0_v5_vs_v1_500ms_1t.md) |
| 12 | `Egaroucid` (`egaroucid-cpp`) | 500 ms | 1t | **55.0 %** (52.7–57.3 %) | `+531 =229 −414` | **+35** (+18 to +51) | 100.0 % | +0.6 ± 0.2 | 19.07 / 20.37 | 22.8 / 22.9 | 14.66M / 20.41M | [29m 26s](benchmark-results/match_p0_v5_vs_egaroucid_cpp_500ms_1t.md) |
| 13 | `Edax` (`edax`) | 500 ms | 1t | **37.7 %** (35.6–39.9 %) | `+310 =266 −598` | **−87** (−103 to −71) | 0.0 % | −1.0 ± 0.2 | 25.87 / 20.39 | 23.8 / 22.9 | 41.81M / 20.57M | [28m 37s](benchmark-results/match_p0_v5_vs_edax_500ms_1t.md) |
| 14 | `Stello 4.0` (`v4`) | 500 ms | 8t | **61.9 %** (59.8–64.0 %) | `+596 =262 −316` | **+84** (+69 to +100) | 100.0 % | +1.3 ± 0.2 | 21.65 / 23.80 | 25.3 / 25.6 | 128.71M / 149.41M | [3h 25m](benchmark-results/match_p0_v5_vs_v4_500ms_8t.md) |
| 15 | `Egaroucid` (`egaroucid-cpp`) | 500 ms | 8t | **44.8 %** (42.8–46.8 %) | `+366 =320 −488` | **−36** (−50 to −22) | 0.0 % | −0.5 ± 0.1 | 26.58 / 23.77 | 25.4 / 25.4 | 105.04M / 146.90M | [3h 29m](benchmark-results/match_p0_v5_vs_egaroucid_cpp_500ms_8t.md) |
| 16 | `Edax` (`edax`) | 500 ms | 8t | **37.8 %** (35.8–39.9 %) | `+299 =290 −585` | **−86** (−102 to −71) | 0.0 % | −1.0 ± 0.1 | 29.49 / 23.76 | 26.2 / 25.4 | 288.18M / 147.22M | [3h 24m](benchmark-results/match_p0_v5_vs_edax_500ms_8t.md) |
| 17 | `Stello 4.0` (`v4`) | 2,000 ms | 1t | **59.3 %** (57.2–61.4 %) | `+559 =274 −341` | **+65** (+50 to +81) | 100.0 % | +1.0 ± 0.2 | 21.51 / 23.16 | 25.2 / 25.2 | 17.81M / 22.00M | [1h 44m](benchmark-results/match_p0_v5_vs_v4_2000ms_1t.md) |
| 18 | `Stello 2.0` (`v2`) | 2,000 ms | 1t | **65.5 %** (63.4–67.6 %) | `+643 =252 −279` | **+111** (+95 to +128) | 100.0 % | +1.8 ± 0.2 | 19.76 / 23.18 | 24.5 / 25.2 | 7.88M / 22.43M | [1h 45m](benchmark-results/match_p0_v5_vs_v2_2000ms_1t.md) |
| 19 | `Edax AVX` (`edax-avx`) | 100 ms | 1t | **35.6 %** (33.4–37.9 %) | `+312 =213 −649` | **−103** (−120 to −86) | 0.0 % | −1.6 ± 0.3 | 21.65 / 17.17 | 21.6 / 20.2 | 39.14M / 18.35M | [6m 24s](benchmark-results/match_p0_v5_vs_edax_avx_100ms_1t.md) |
| 20 | `Edax AVX` (`edax-avx`) | 500 ms | 1t | **37.2 %** (35.0–39.4 %) | `+313 =247 −614` | **−91** (−108 to −75) | 0.0 % | −1.1 ± 0.2 | 26.05 / 20.39 | 23.9 / 22.9 | 43.65M / 20.38M | [28m 34s](benchmark-results/match_p0_v5_vs_edax_avx_500ms_1t.md) |
| 21 | `Edax AVX` (`edax-avx`) | 100 ms | 8t | **36.8 %** (34.6–39.0 %) | `+306 =253 −615` | **−94** (−110 to −77) | 0.0 % | −1.3 ± 0.2 | 25.20 / 20.27 | 24.1 / 22.6 | 230.21M / 120.01M | [46m 16s](benchmark-results/match_p0_v5_vs_edax_avx_100ms_8t.md) |
| 22 | `Stello 1` (`v1`) | 2,000 ms | 1t | **97.3 %** (96.5–98.1 %) | `+1128 =28 −18` | **+621** (+575 to +683) | 100.0 % | +12.5 ± 0.4 | 14.19 / 23.14 | 22.1 / 25.6 | 5.01M / 23.02M | [1h 52m](benchmark-results/match_p0_v5_vs_v1_2000ms_1t.md) |
| 23 | `Egaroucid` (`egaroucid-cpp`) | 2,000 ms | 1t | **42.2 %** (40.1–44.2 %) | `+348 =294 −532` | **−55** (−70 to −40) | 0.0 % | −0.6 ± 0.2 | 25.90 / 23.00 | 24.8 / 25.0 | 17.13M / 21.02M | [1h 46m](benchmark-results/match_p0_v5_vs_egaroucid_cpp_2000ms_1t.md) |
| 24 | `Edax` (`edax`) | 2,000 ms | 1t | **37.5 %** (35.5–39.5 %) | `+287 =306 −581` | **−89** (−104 to −74) | 0.0 % | −1.0 ± 0.2 | 29.39 / 23.04 | 25.6 / 25.0 | 43.83M / 21.15M | [1h 45m](benchmark-results/match_p0_v5_vs_edax_2000ms_1t.md) |
| 25 | `Edax AVX` (`edax-avx`) | 2,000 ms | 1t | **37.0 %** (35.0–38.9 %) | `+275 =318 −581` | **−93** (−108 to −78) | 0.0 % | −1.0 ± 0.1 | 29.60 / 23.17 | 25.7 / 25.0 | 47.33M / 22.43M | [1h 45m](benchmark-results/match_p0_v5_vs_edax_avx_2000ms_1t.md) |
| 26 | `Edax AVX` (`edax-avx`) | 500 ms | 8t | **37.1 %** (35.2–39.1 %) | `+289 =294 −591` | **−91** (−106 to −77) | 0.0 % | −0.9 ± 0.1 | 29.65 / 23.79 | 26.2 / 25.5 | 307.02M / 147.83M | [3h 23m](benchmark-results/match_p0_v5_vs_edax_avx_500ms_8t.md) |
| 27 | `Stello 4.0` (`v4`) | 2,000 ms | 8t | **63.1 %** (61.1–65.1 %) | `+604 =273 −297` | **+93** (+78 to +108) | 100.0 % | +1.1 ± 0.2 | 23.36 / 25.95 | 26.5 / 27.2 | 92.13M / 113.11M | [12h 50m](benchmark-results/match_p0_v5_vs_v4_2000ms_8t.md) |
| 28 | `Egaroucid` (`egaroucid-cpp`) | 2,000 ms | 8t | **48.1 %** (46.2–50.0 %) | `+389 =351 −434` | **−13** (−27 to 0) | 2.5 % | −0.1 ± 0.1 | 29.19 / 26.63 | 26.9 / 27.5 | 111.03M / 154.09M | [12h 50m](benchmark-results/match_p0_v5_vs_egaroucid_cpp_2000ms_8t.md) |
| 29 | `Edax` (`edax`) | 2,000 ms | 8t | **41.1 %** (39.4–42.8 %) | `+295 =375 −504` | **−63** (−75 to −50) | 0.0 % | −0.7 ± 0.1 | 32.80 / 26.86 | 27.8 / 27.5 | 353.39M / 166.89M | [12h 35m](benchmark-results/match_p0_v5_vs_edax_2000ms_8t.md) |
| 30 | `Edax AVX` (`edax-avx`) | 2,000 ms | 8t | **41.7 %** (39.8–43.6 %) | `+308 =363 −503` | **−58** (−72 to −45) | 0.0 % | −0.7 ± 0.1 | 32.90 / 26.87 | 27.8 / 27.6 | 369.00M / 169.43M | [12h 33m](benchmark-results/match_p0_v5_vs_edax_avx_2000ms_8t.md) |

### 7. Test Verification (Gate P0 Complete)

- `.NET Release build` (`-p:StelloWasmEngine=false`): `0 Warning(s), 0 Error(s)`.
- `Stello.Engine.Tests`: `519/519` passed.
- `Stello.Net.Tests`: `116/116` passed.
- `Egaroucid.Engine.Tests`: `114 passed, 0 failed, 8 skipped` (`39.74 s`; skipped tests are the optional `TaggedV30_*` reference DLL tests).
- All 5 C++ presets (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized`): `0` compiler warnings, `3/3` ctest tests passed (`stello_tests`, `stello_cli_version`, `stello_cli_microbench`).

## Phase 1: Bug Fixing (Gate P1 Complete)

### 1. Summary of Fixes & Regression Coverage

- **C++20 Engine (`Stello.Cpp`) — 6 confirmed bugs (`C1–C6`) + 6 defensive hardenings (`1C.1–1C.6`):**
  - `C1` (`src/search/ybwc.hpp`, `ybwc_impl.hpp`): merged `SplitPoint` `stop` and `cut` flags into a single atomic `uint8_t state` bitmask (`STOP_BIT = 1`, `CUT_BIT = 2`) updated via `fetch_or(..., relaxed)`.
  - `C2` (`src/search/engine_impl.hpp`): copied `end_mpc_stage`, `hash_get_height`, and `hash_put_height` into `solve_iteration` Lazy SMP helper searchers when `ybwc = false`.
  - `C3` (`src/search/engine_impl.hpp`): restored `best.mv` to `root_moves[0]` via `detail::move_to_front` before the exact pass when `keep_midgame_move` holds (`wld.score < 0` on heuristic root).
  - `C4` (`src/search/pool.hpp`, `engine_impl.hpp`): built `UniqueTask` and pushed into `jobs` before incrementing `tasks_->running` / decrementing `idle`, and constructed `StopHelpers` before helper spawn loops.
  - `C5` (`src/search/time.hpp`, `engine_impl.hpp`): clamped time budgets at `MAX_TIME_MS = INT64_MAX / 1024` and guarded signed arithmetic in `for_game`, `for_midgame`, `for_endgame`, `with_soft_percent`, and `iterate`.
  - `C6` & `1C.5` (`src/wasm/wasm_exports.cpp`, `protocol.cpp`, `stello_wasm.js`): rejected null+nonzero spans, rejected negative `TimeTicks` for `TimePerMove` (preserving `TimePerGame` overtime), made `g_main_pthread` atomic and checked `pthread_*` return values (propagating `0` to throw in JS), and freed previous engine state before reallocating on init/`hash_bits` changes.
  - `1C.1–1C.4`, `1C.6`: replaced `std::memset` on live atomics in `TranspositionTable::clear()`, switched `Kernel<true>::build_eval_base` / `sum_eval_after_move` to `_mm256_storeu_si256` / `_mm256_loadu_si256`, added pointer `Direct::sum_portable` overload eliminating `{weights, SIZE_MAX}` in `patterns_bmi2.cpp`, guarded `eval == nullptr && eval_length > 0` in `stello_engine_create`, and made `cpu::detect()` synchronize with `compare_exchange_strong`.
- **.NET, Desktop, Web & CLI (`Stello.Net`) — 13 confirmed bugs (`N1–N13`) + 8 defensive hardenings (`1C.7–1C.14`):**
  - `N1`, `N2`, `N4`, `N7`, `N8`, `1C.8`, `1C.9` (`MainViewModel.cs`, `LocalEngineHost.cs`): serialized state transitions via `_transitionGate` and looping `StopAsync()`, restricted `SetGameMode` via `CanChangeGame` + `IsLearning`, checked `cancel` before `moveNow` in `WaitForNaturalDelayAsync`, fixed clock ticks during `IsLearning` + `_clockGeneration` + per-player `_continuedOnTime` + immediate `0:00` notification before timeout prompt, guarded `_clockTimer` with `_disposed`/`_ticking` + null `SynchronizationContext` safety, stopped games before confirmation dialogs in `AddGameToBook()`, forwarded `HashBits`/`Threads` to `LearningLimits()`, and ran `learner.Minimax()` before saving a stopped learning run.
  - `N3`, `N4`, `N5`, `N13`, `1C.10` (`Stello.Web`, `engine-worker.js`, `engine-client.js`, `stello.js`): caught `JSException` in `LocalStorageBookStore.Load()` and `BrowserDialogService.Beep()`, guarded `AudioContext`, wrapped `BrowserGameFileService.SaveAsync()` `JSException` in `IOException`, cancelled immediately (with `signal(2)`) during the 300 ms MoveNow grace window, correlated `progress` reports by `searchId`, and validated `MoveNowResult` against legal moves.
  - `N6`, `N9–N12`, `1C.7`, `1C.11–1C.14` (`BookLearner.cs`, `BookMatch.cs`, `SearchEngine.cs`, `QualityCommands.cs`, `MatchCommands.cs`, `BenchCommands.cs`, `MpcCommand.cs`, `ReportCommand.cs`): validated all plies upfront with `OpeningBook.IsLegal` in `AddGame`, forwarded `MatchSide.Options` and clamped 95 % CIs to `[0, 1]`, checked `CreateSignals` / `SetYbwc` failure disposal in `SearchEngine`, applied per-side `Threads` & `HashBits` in `mid-quality`, fixed `MatchCommands` option owner errors and `BenchCommands` `ms > 0` guard, capped `mpc --to` at `55`, and filtered 64-disc terminal boards in `ReportCommand`.

### 2. Gate P1 Verification & C3 Parity

- **C++ presets (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized`):** `0` compiler warnings, `3/3` ctests passed each (`52/52` `stello_tests`, `stello_cli_version`, `stello_cli_microbench`; zero ASan/UBSan findings).
- **`.NET` Release build (with Emscripten WASM single + threaded rebuilds):** `0 Warning(s), 0 Error(s)`.
- **`.NET` & WASM test suites (post-final-edit):**
  - `Stello.Engine.Tests`: `521 passed, 0 failed, 0 skipped` (`7 s`).
  - `Stello.Net.Tests`: `127 passed, 0 failed, 0 skipped` (`18 s`, including new `MainViewModelTests` & `WebHostTests`).
  - `Egaroucid.Engine.Tests`: `118 passed, 0 failed, 8 skipped` (`34 s`, optional `TaggedV30_*` reference DLL tests skipped).
  - WASM Node tests (`engine.test.mjs`, `engine-mt.test.mjs`): `20/20 passed, 0 failed` (`3.76 s`).
- **C3 parity check:**
  - `mid-bench --depth 12` vs `v5.0-ref/midgame-depth12.json`: `identical` across all `100` searches (`8,120,201` nodes in `0.651 s`, `12.47M` nps).
  - `solve-bench --from 40 --to 49` vs `v5.0-ref/ffo-40-49.json`: `identical` across all `10` searches (`1,070,469,669` nodes in `16.7 s`, `64.17M` nps, `All scores and moves are correct`).
  - No signature regeneration or extra Gate P1 match required.
- WASM Node tests (`node --test Stello.Cpp/tests/wasm/engine.test.mjs Stello.Cpp/tests/wasm/engine-mt.test.mjs`): `19/19` passed (`3.77 s`).

---

## Phase 2: Speed (No Change in Nodes — Gate P2 Complete)

### 1. Summary of Kept Optimizations (`2.1`–`2.6` & Extra Phase-2 Items `2.E1`–`2.E6`)

- **2.1 & `2.E1` / `2.E5` (Evaluation Overhaul — [patterns.hpp](../Stello.Cpp/src/eval/patterns.hpp), [patterns.cpp](../Stello.Cpp/src/eval/patterns.cpp), [patterns_bmi2.cpp](../Stello.Cpp/src/eval/patterns_bmi2.cpp), [eval_avx2_detail.hpp](../Stello.Cpp/src/search/eval_avx2_detail.hpp)):**
  - Replaced dual `(black, white)` 256 B arrays with single ternary `alignas(32) uint16_t features[64]` (`PatternState`, 128 B = `4 × ymm`) plus baked sub-table offsets, `all_1_state_` / `all_2_state_` sparse state init, even/odd-interleaved `int32_t` packed pair weights with 4-byte aligned `VPGATHERDD`, branchless BMI2 `PEXT` `sum_pext_pair`, unscaled `eval::raw_skip_threshold` leaf comparisons in `search_inc`, and removal of unused `min_mob`/`own_mobility_weight`/`opp_mobility_weight`.
  - Replaced dynamic bucket iteration in portable/WASM eval with compile-time `sum_flat_scalar<OddSlot>` and zero-STLF WASM `advance_lanes_wasm` + `sum_local_wasm<OddSlot>`.
- **`2.E2`, `2.E3`, `2.E4`, `2.E6` (Search & TT Micro-Architecture — [ordering.cpp](../Stello.Cpp/src/search/ordering.cpp), [table.hpp](../Stello.Cpp/src/search/table.hpp), [table.cpp](../Stello.Cpp/src/search/table.cpp), [endgame/search_impl.hpp](../Stello.Cpp/src/endgame/search_impl.hpp)):**
  - Compact 24 B `EndMove`/`LocalMove` with cached `uint16_t slot`, uninitialized stack move arrays, branchless child rank-sort in `ordering.cpp`, and trivially-copyable TT `Slot` (`uint64_t[8]` + `std::atomic_ref<uint64_t>`, removing redundant `std::construct_at` init loops).
- **2.2 (Compact 64 KB Stability & Bit Utils — [stable.hpp](../Stello.Cpp/src/endgame/stable.hpp), [stable.cpp](../Stello.Cpp/src/endgame/stable.cpp), [bits_avx2.hpp](../Stello.Cpp/src/endgame/bits_avx2.hpp)):**
  - Replaced 1 MB edge tables with single 64 KB `g_edge_table[65536]` (`EDGE_STABILITY`), SSE2 `_mm_movemask_epi8` A/H column extraction, vectorized AVX2 `full_lines_avx2` + `stable_of_avx2` using `_mm_testc_si128`, and 3-instruction AVX2 `transpose_avx2`.
- **2.3 (Bitboards, `__vectorcall`, Midgame Caching, WASM SIMD128 — [compiler.hpp](../Stello.Cpp/src/core/compiler.hpp), [bits.hpp](../Stello.Cpp/src/endgame/bits.hpp), [bits_avx2.hpp](../Stello.Cpp/src/endgame/bits_avx2.hpp), [engine_impl.hpp](../Stello.Cpp/src/search/engine_impl.hpp)):**
  - Merged ray tables into single-cache-line `alignas(64) LrMask LR_MASK[64]`, added `STELLO_VECTORCALL` on Win64 hot helpers, AVX2 `legal_and_potential_avx2`, midgame `search_inc_deep` flip caching (`look >= 4`) + `known_legal` pass-through, and WASM `<wasm_simd128.h>` `wasm_i8x16_shuffle` `legal_moves`.
- **2.4 (`SIMULLASTFLIP` & `last4..1` — [bits.hpp](../Stello.Cpp/src/endgame/bits.hpp), [bits_avx2.hpp](../Stello.Cpp/src/endgame/bits_avx2.hpp), [last_impl.hpp](../Stello.Cpp/src/endgame/last_impl.hpp)):**
  - Implemented branchless `simul_last_flip_portable` + 3-lookup BMI2 `simul_last_flip_bmi2`, updated `solve_last`, and refactored `last4..1` (`noexcept` `last4_fast..last1_fast`, deferred `LastStats` flushed at `last4` / public wrappers, partial-reduction `__m128i` `probe_flips_fast` + `!_mm_testz_si128`, exact fail-soft parity).
- **2.5 (`x86-64-v4` 256-Bit EVEX Dispatch, Zero `zmm` — [cpu.hpp](../Stello.Cpp/src/core/cpu.hpp), [cpu.cpp](../Stello.Cpp/src/core/cpu.cpp), [kernel.hpp](../Stello.Cpp/src/search/kernel.hpp), [bits_avx512.hpp](../Stello.Cpp/src/endgame/bits_avx512.hpp), [search_v4.cpp](../Stello.Cpp/src/search/search_v4.cpp)):**
  - Extended `CpuTier { Portable, V3, V4 }` with `--cpu auto|portable|v3|v4` (`STELLO_TIER_DISPATCH`), `flips_avx512cd`, `legal_moves_avx512`, `legal_and_potential_avx512`, `stable_of_avx512`, 1-op GFNI `horizontal_mirror_gfni`, and `-mprefer-vector-width=256` / `/arch:AVX512 /vlen=256` (`zmm = 0`).
- **2.6 (Non-Temporal TT Clear, Pre-ETC Prefetch, `/GS-`, Clang PGO — [search_v3.cpp](../Stello.Cpp/src/search/search_v3.cpp), [table.cpp](../Stello.Cpp/src/search/table.cpp), [CMakePresets.json](../Stello.Cpp/CMakePresets.json), [build_pgo.cmd](../Stello.Cpp/cmake/build_pgo.cmd)):**
  - Added AVX2 `_mm256_stream_si256` + `_mm_sfence()` TT clear (ASan-guarded), pre-ETC child prefetch loop in `end_deep`, `/GS-` in MSVC Release/Native presets, and reproducible `build_pgo.cmd` workflow.

### 2. Rejected & Deferred Experiments (Measured Decisions)

1. **16-bit `loc[64]` stack store + dynamic 11-bucket scalar eval loop:** Caused 18-cycle Zen 4 store-to-load forwarding stalls; replaced with 4-byte-aligned `VPGATHERDD` (and 32-bit `indices[]` in WASM).
2. **Explicit 11-pointer unrolled scalar eval sum:** Regressed `eval_sum` to `166.69` cyc (`d12` `0.649 s`); kept `VPGATHERDD` in `v3`/`v4` and `sum_flat_scalar<OddSlot>` in portable.
3. **`dual_legal_moves_avx2` (`18.16` cyc vs `2 × 9.07` cyc) & staged `min_mob` early branches:** `d14` slowed from `1.689 s` to `1.700 s`; kept sequential `legal_moves` and branchless evaluation.
4. **`2.E3` insertion sort + `switch` `single_square_score`:** Regressed by `~12 %` due to branch mispredictions vs branchless child rank-sort.
5. **`2.E4` runtime `concurrent_tt` branching:** Both inline and `STELLO_NOINLINE` variants regressed 1t slightly vs unconditional `std::atomic_ref<uint64_t>`.
6. **Incremental `FullLines` propagation (2.2):** FFO `#40–49` slowed (`15.92 s` vs `15.85 s`) because `stability_cut` fires infrequently under high empty/score thresholds.
7. **WASM 21-op `wasm_sum_bytes_diag` `flip_sse_acepck` & 3× `byteswap64` `legal_moves` (2.3):** Regressed WASM `ffo-40-44` by `~66 ms` (`2995.1 → 3061.3 ms`); also A/B tested 64-bit scalar `legal_moves` in WASM (`890.5 ms` `mid-d12` / `3011.9 ms` `ffo-40-44`), which lost to `wasm_i8x16_shuffle` SIMD `legal_moves` (`871.2 ms` / `2913.5 ms`).
8. **Removing `FLIP_NEIGHBOURS` guards on `last3` moves 2/3 (2.4):** Regressed FFO `#40–49` (`15.20 s` without guards vs `15.12 s` with).
9. **`LASTFLIP_HIGHCUT` (2.4):** Deferred to Phase 5 because lazy high-cutoff `last1_nws` alters fail-soft scores and pass node counts, breaking Gate P2 exact-node parity.
10. **256-bit `flips_avx512_gfni` (2.5):** Measured `6.36` cyc vs `4.08` cyc for `flips_avx512cd`; kept `flips_avx512cd` (and kept `horizontal_mirror_gfni` at `0.37` cyc).
11. **LUT-free 256-bit AVX-512CD `last1_fast` on `v4` (2.5):** Measured `solve_1 = 9.02` cyc (`ffo-40-49` `14.61 s`) vs 3-lookup BMI2 `simul_last_flip_bmi2` (`solve_1 = 6.95–7.09` cyc, `ffo-40-49` `14.04 s`) on Zen 4 7800X3D.
12. **Hardware `CRC32C` (`_mm_crc32_u64`) TT hash & unconditional entry TT prefetching (2.5/2.6):** `CRC32C` measured `1.58–1.69` cyc vs `0.93` cyc multiply-mix; entry TT prefetching regressed `d14` (`1.620 → 1.697 s`) and `ffo-40-49` (`14.04 → 14.07 s`) on the 96 MB L3 7800X3D.

### 3. `stello-cpp microbench` Final Per-Primitive Cycles (`clang-release`, `repeats=500,000`, `warmup=1,000`)

All shared primitive checksums matched identically across `--cpu portable`, `--cpu v3`, and `--cpu v4` (`hash_board` compares portable mul-mix vs SSE4.2 `crc32c`).

| Primitive | Phase 0 `v3` | Phase 2 `portable` | Phase 2 `v3` (`AVX2`) | Phase 2 `v4` (`AVX-512VL`) | `v4` vs P0 `v3` |
|---|---:|---:|---:|---:|---:|
| `flips` | `6.35` | `18.12` | `6.62` | **`4.08`** | **−35.7 %** |
| `last_flip_count` | `4.54` | `6.85` | `7.40` | `7.17` | +57.9 %* |
| `solve_1` | `7.99` | `13.22` | `7.23` | **`6.95`** | **−13.0 %** |
| `legal_moves` | `9.28` | `31.66` | `9.07` | **`8.07`** | **−13.0 %** |
| `potential_mobility` | `6.50` | `18.09` | `6.65` | **`5.80`** | **−10.8 %** |
| `legal_and_potential` | `15.86` | `41.51` | `11.45` | **`9.63`** | **−39.3 %** |
| `dual_legal_moves` | — | `28.80` | `18.16` | **`15.54`** | — |
| `stable_of` | `31.08` | `33.36` | `14.99` | **`13.69`** | **−56.0 %** |
| `transpose` | — | `5.06` | `2.34` | **`2.33`** | — |
| `horizontal_mirror` | — | `3.28` | `3.21` | **`0.37`** | **−88.5 %** (vs `v3`) |
| `hash_board` | — | **`0.93`** | `1.58` | `1.61` | — |
| `eval_state_of` | — | `510.78` | `40.55` | **`40.52`** | — |
| `eval_sum` | `162.28` | `140.17` | `120.71` | **`116.90`** | **−28.0 %** |
| `eval_after_move` | `162.96` | `206.41` | `145.80` | **`141.53`** | **−13.2 %** |
| `eval_advance` | `28.60` | `62.20` | **`6.58`** | `6.61` | **−76.9 %** |

\* `last_flip_count` now delegates to full `simul_last_flip` (`solve_1` uses that single lookup to replace both `last_flip_count` passes + score logic, cutting net `solve_1` cycles by `−13.0 %`).

### 4. `.NET` FFI Benchmarks vs Phase 0 (`v5.0-ref/`, `hash-bits=19`)

| Benchmark | Positions | Threads | Phase 2 Nodes | Phase 2 Time | Phase 2 NPS | Phase 0 Time | Speedup | Parity |
|---|---:|---:|---:|---:|---:|---:|---:|---|
| `midgame-depth10` | 100 | 1 | 3,083,842 | **0.229 s** | 13.48M | 0.237 s | **+3.5 %** | `100/100 identical` |
| `midgame-depth12` | 100 | 1 | 8,120,201 | **0.587 s** | 13.84M | 0.631 s | **+7.6 %** | `100/100 identical` |
| `midgame-depth14` | 100 | 1 | 22,875,227 | **1.646 s** | 13.90M | 1.780 s | **+8.2 %** | `100/100 identical` |
| `midgame-depth16` | 100 | 1 | 60,566,022 | **4.333 s** | 13.98M | 4.549 s | **+5.0 %** | `100/100 identical` |
| `midgame-depth16-8t` | 100 | 8 | 83,751,776 | **1.420 s** | 59.00M | 1.526 s | **+7.5 %** | Non-det MT |
| `midgame-depth16-16t` | 100 | 16 | 102,427,394 | **1.363 s** | 75.16M | 1.426 s | **+4.6 %** | Non-det MT |
| `midgame-random-depth8` | 1,000 | 1 | 8,699,892 | **0.613 s** | 14.19M | 0.640 s | **+4.4 %** | `1000/1000 identical` |
| `midgame-handover-depth12` | 300 | 1 | 297,050,433 | **3.872 s** | 76.72M | 4.531 s | **+17.0 %** | `298/300` (`C3` fix*) |
| `ffo-40-49` | 10 | 1 | 1,070,469,669 | **14.1 s** | 76.04M | 16.664 s | **+18.4 %** | `10/10 identical` |
| `ffo-40-49-8t` | 10 | 8 | 1,159,505,480 | **2.591 s** | 447.56M | 3.114 s | **+20.2 %** | `10/10 exact` |
| `ffo-40-49-16t` | 10 | 16 | 1,319,777,355 | **2.172 s** | 607.70M | 2.629 s | **+21.0 %** | `10/10 exact` |
| `ffo-50-59-8t` | 10 | 8 | 38,002,855,330 | **90.2 s** | 421.16M | 105.095 s | **+16.5 %** | `10/10 exact` |
| `ffo-50-59-16t` | 10 | 16 | 40,280,874,692 | **70.8 s** | 568.78M | 93.144 s | **+31.5 %** | `10/10 exact` |

\* On `midgame-handover-depth12`, `298/300` match `v5.0-ref` identically; `r00100e19` (`2,165,217 → 798,646` nodes, `e6`, `-58`) and `r00196e18` (`8,124,978 → 2,910,248` nodes, `h2`, `-40`) keep identical move and score with fewer nodes due to Phase 1 bugfix `C3` (`keep_midgame_move` root restoration before the exact solve). `stello-v5` reproduces `303,631,734` while Phase 2 `portable`, `v3`, and `v4` all identically visit `297,050,433` nodes (`5.872 s` / `4.084 s` / `3.816 s`).

### 5. WebAssembly ST/MT Sizes & Node.js Benchmarks vs Phase 0 (`v24.19.0`, `hash-bits=19`)

- **Artifact sizes (raw / gzip / brotli):**
  - `engine/stello_wasm.js`: `10,543` / `2,757` / `2,459` B
  - `engine/stello_wasm_bg.wasm`: `9,164,312` / `8,982,297` / `8,960,826` B (`+5.9 KB` brotli vs Phase 0)
  - `engine-mt/stello_wasm.js`: `10,543` / `2,757` / `2,459` B
  - `engine-mt/stello_wasm_bg.wasm`: `9,194,463` / `8,993,998` / `8,974,354` B (`+10.0 KB` brotli vs Phase 0)

| Variant | `mid-d10` (`3,083,842` 1t) | `mid-d12` (`8,120,201` 1t) | `ffo-40-44` (`122,045,591` 1t) |
|---|---|---|---|
| `ST 1t` | **`329.4 / 331.6 ms`** (`9.36M` nps, **+14.2 %** vs `376.3 ms`) | **`871.2 / 875.6 ms`** (`9.32M` nps, **+13.9 %** vs `992.1 ms`) | **`2913.5 / 2919.2 ms`** (`41.89M` nps, **+2.8 %** vs `2995.1 ms`) |
| `MT 1t` | **`335.1 / 339.4 ms`** (`9.20M` nps, **+15.1 %** vs `385.8 ms`) | **`880.7 / 885.0 ms`** (`9.22M` nps, **+16.1 %** vs `1022.2 ms`) | **`2902.5 / 2908.5 ms`** (`42.05M` nps, **+3.5 %** vs `3003.5 ms`) |
| `MT 4t` | **`262.6 / 277.8 ms`** (`19.18M` nps, **+10.9 %** vs `291.1 ms`) | **`579.5 / 602.6 ms`** (`21.83M` nps, **+12.1 %** vs `649.4 ms`) | **`1072.2 / 1111.7 ms`** (`130.56M` nps, **+3.2 %** vs `1106.2 ms`) |

### 6. Compiler Flags (`/GS-`), Reproducible Clang PGO, & Zero-ZMM Audit

- **MSVC `/GS-` (`msvc-release`):** `mid-bench d14` `1.894 → 1.838 s` (`+3.0 %`), `solve-bench ffo-40-49` `15.00 → 14.81 s` (`+1.3 %`).
- **Clang instrumentation PGO ([build_pgo.cmd](../Stello.Cpp/cmake/build_pgo.cmd)):** `mid-bench d14` `1.644 → 1.623 s` (`+1.3 %`), `ffo-40-49` `13.99 s` (`#40` at `100.14M` nps).
- **`llvm-objdump -d` `zmm` audit:** `0` `zmm` instructions across `Stello.Cpp/build/windows-ffi/stello_engine.dll`, `clang-release/{stello-cpp.exe,stello_engine.dll}`, `msvc-release/{stello-cpp.exe,stello_engine.dll}`, and `clang-native/stello-cpp.exe`.

### 7. Phase 2 Verification Match (`100 ms`, `1t`, `starts-v6.txt`, `1,174` Games, `book=off`)

| Side B vs Side A (`stello-v5`) | Score (95 % CI) | W / D / L | Elo (95 % CI) | LOS | Discs/g | Avg Depth (A / B) | First Solve (A / B) | NPS (A / B) | Max Time (A / B) | Wall Time |
|---|---|---|---|---|---|---|---|---|---|---|
| `stello` (`Phase 2`) | **49.1 %** (`47.4–50.8 %`) | `+476 =201 −497` | **−6** (`−18 to +6`) | 15.0 % | `0.0 ± 0.2` | `17.29 / 17.36` | `20.4 / 20.6` | `19.23M / 21.10M` (**+9.7 %**) | `125 / 104 ms` | [6m 12s](benchmark-results/match_p2_v6_vs_v5_100ms_1t.md) |

### 8. Gate P2 Full Verification Record

- **C++ presets (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized`):** `0` compiler warnings, `3/3` ctests passed each (all `105` parity signatures verified across `Portable`, `V3`, and `V4`, plus `bits_avx2_tests`, `bits_avx512_tests`, and ASan/UBSan clean).
- **`.NET` Release build (with FFI & WASM ST/MT rebuilds):** `0 Warning(s), 0 Error(s)`, `zmm = 0`.
- **`.NET` & WASM test suites (post-final-edit):**
  - `Stello.Engine.Tests`: `521 passed, 0 failed, 0 skipped` (`7 s`).
  - `Stello.Net.Tests`: `127 passed, 0 failed, 0 skipped` (`18 s`).
  - `Egaroucid.Engine.Tests`: `118 passed, 0 failed, 8 skipped` (`38 s`, optional `TaggedV30_*` reference DLL tests skipped).
  - WASM Node tests (`engine.test.mjs`, `engine-mt.test.mjs`): `20/20 passed, 0 failed` (`3.63 s`).

### 9. Phase 2 Addendum (Zero-Node-Change Speed Experiments)

Evaluated Priorities 1–4 from [Possible remaining Stello speed optimizations.md](Possible%20remaining%20Stello%20speed%20optimizations.md) one at a time in alternated `A, B, B, A, A, B` runs (`hash-bits=19`, `1` thread) against the Phase 2 baseline (`b0aeaf7`), preserving 100 % exact node, evaluation, move, score, depth, and score-kind parity.

- **Summary of experiments:**
  1. **Priority 1 — `7 → 6` empty reply mask handoff (`end_simple` → `end_fast`) — KEPT:**
     - Instrumentation on FFO `#40–49`: `41,685,722` of `44,859,387` `end_fast` calls arrived with a known reply mask (`92.92 %`), including `1,220,122` known passes (`0`).
     - Isolated `A, B, B, A, A, B` vs `b0aeaf7`: Native `ffo-40-49` (`v4`, `1,070,469,669` nodes) improved **`+0.83 %`** (mean `76.05M → 76.68M` NPS, won 3/3 paired runs); `midgame-handover-d12` remained flat (`3.904 → 3.909 s`); WASM ST `ffo-40-44` (`122,045,591` nodes) improved **`+0.63 %`** (`2905.4 → 2887.3 ms`, won 3/3 paired runs); WASM MT1 `ffo-40-44` improved **`+0.83 %`** (`2907.3 → 2883.3 ms`, won 3/3 paired runs).
  2. **Priority 2 — 16-bit packed eval sum (`VPADDW`) (`sum_gather_avx2_vpaddw<OddSlot>`) — KEPT (`v3`/`v4`):**
     - Added load-time `EvalWeights::packed_vpaddw_safe()` (`8 * min_w >= -32768 && 8 * max_w <= 32767`) keeping exact wide 32-bit fallback for extreme custom models (verified with a synthetic `−6000/+6000` `egaroucid16` test in `parity_incremental_eval`), clean `vpaddw` + single `vpslld`/`vpsrad` codegen (`zmm = 0`).
     - Isolated `A, B, B, A, A, B` vs Exp 1: `mid-d12 v4` **`+1.09 %`** (`0.5833 → 0.5770 s`, 3/3 pairs); `mid-d14 v4` **`+1.96 %`** (`1.6837 → 1.6513 s`, 3/3 pairs); `mid-d16 v4` **`+1.25 %`** (`4.3833 → 4.3290 s`, 3/3 pairs); `mid-d14 v3` **`+1.06 %`** (`1.7103 → 1.6923 s`, 3/3 pairs).
  3. **Priority 3 — Static score reuse (`search_inc_deep` → `try_probcut_inc`) — REVERTED (re-evaluate in Phase 4):**
     - Instrumentation (`mid-bench v4`): produced vs consumed counts were `393,444 / 138,324` (`35.16 %`) at `d12`, `1,098,376 / 306,578` (`27.91 %`) at `d14`, and `2,892,211 / 649,541` (`22.46 %`) at `d16` with `0` mismatches (`57/57` `stello_tests`).
     - Clean uninstrumented `A, B, B, A, A, B` vs Exp 2: flat/mixed natively (`mid-d12 v4` `+0.44 %`, `mid-d14 v4` `−0.36 %`, `mid-d16 v4` `+0.19 %`, `mid-d14 v3` `−0.23 %`) and flat on WASM ST (`mid-d10` `−0.5 %`, `mid-d12` `0.0 %`, `mid-d14` `+0.1 %`). Saving `~0.5–1.5 %` of total node evaluations did not overcome `score_by_sq[64]` stack traffic and the extra parameter; reverted cleanly and left for re-evaluation in Phase 4 Item 2 (`hash_move`-first).
  4. **Priority 4 — Sibling-delta pattern evaluation (`SiblingBaseline`, `slot_square_masks_`) — KEPT ON NATIVE `Portable` ONLY (`search_inc_deep`); REJECTED ON `v3`/`v4`, WASM SIMD128, & `look == 0`:**
     - `parity_incremental_eval` verifies `init_sibling_baseline` + `sum_weights_sibling_delta` across all `positions.txt` fixtures and all 6 models (`built_in`, `classic11`, `plus15`, `egaroucid16`, mobility, and `−6000/+6000`), checking `scratch_delta == 0` after every call.
     - **`4a` (`search_inc_deep`, `>= 3` non-hash children):** Native `portable` won 3/3 pairs on `mid-d12` (**`+1.40 %`**, `0.8450 → 0.8333 s`) and `mid-d14` (**`+2.34 %`**, `2.4080 → 2.3530 s`). Native `v4` regressed (`−2.4 %` `d12`, `−0.3 %` `d14`, `−2.3 %` `d16`) vs AVX2 `VPGATHERDD` + `VPADDW`, and WASM ST (`__wasm_simd128__`) regressed (`−0.6 %` `d10`, `−1.2 %` `d12`, `−1.7 %` `d14`, flat `ffo-40-44`) vs unrolled SIMD128 lane advance + flat gather.
     - **`4b` (lazy `look == 0` sibling-delta in `search_inc`, `list.size() >= 4`):** Regressed on WASM ST (`−11 % to −12 %`), native `v4` (`−6 % to −7 %`), native `v3` (`−5.5 %`), and trimmed `portable` (`+1.26 %` vs `4a`-only `+2.34 %` at `d14`) because early `index == 1..2` cutoffs do not amortize `init_sibling_baseline` and the stack frame; removed completely. `4a` stays strictly compiled via `if constexpr (Tier == cpu::CpuTier::Portable)` under `#ifndef __wasm_simd128__`.

- **Cumulative Final Verification (Post-Addendum vs `b0aeaf7` & `v5.0-ref/`):**
  - **Cumulative native `A, B, B, A, A, B` vs `b0aeaf7`:** `mid-d12 v4` `0.5823 → 0.5807 s` (`+0.29 %`, best `14.00M` nps); `mid-d14 v4` `1.6513 → 1.6387 s` (**`+0.77 %`**, best `14.05M` nps); `mid-d16 v4` `4.3767 → 4.3427 s` (**`+0.78 %`**, 3/3 pairs, best `14.00M` nps); `ffo-40-49 v4` `14.13 → 14.00 s` (**`+0.95 %`**, mean `75.79M → 76.39M` nps); `mid-d12/d14 portable` `0.8183 → 0.8220 s` / `2.3170 → 2.3150 s`.
  - **`.NET` FFI `--compare Plans\benchmark-results\v5.0-ref\*.json`:**
    - `midgame-depth10`: `100/100 identical`, `0.232 s` vs `0.237 s` (`+2.3 %`)
    - `midgame-depth12`: `100/100 identical`, `0.603 s` vs `0.631 s` (`+4.7 %`)
    - `midgame-depth14`: `100/100 identical`, `1.674 s` vs `1.780 s` (`+6.3 %`)
    - `midgame-depth16`: `100/100 identical`, `4.369 s` vs `4.549 s` (`+4.1 %`)
    - `midgame-random-depth8`: `1000/1000 identical`, `0.603 s` vs `0.640 s` (`+6.1 %`)
    - `midgame-handover-depth12`: `298/300 identical` (`r00100e19` & `r00196e18` reflect Phase 1 `C3`, identical move & score), `3.892 s` vs `4.531 s` (`+16.4 %`)
    - `ffo-40-49`: `10/10 identical`, `14.2 s` vs `16.7 s` (`+17.5 %`)
  - **Final WASM ST/MT sizes & `wasm_bench.mjs`:**
    - `engine/stello_wasm_bg.wasm`: `9,164,799` raw / `8,982,504` gzip / `8,960,860` B brotli
    - `engine-mt/stello_wasm_bg.wasm`: `9,194,950` raw / `8,994,205` gzip / `8,974,311` B brotli
    - `st`: `mid-d10` `326.0 / 328.8 ms` (`9.46M`), `mid-d12` `859.2 / 864.8 ms` (`9.45M`), `ffo-40-44` `2899.7 / 2909.4 ms` (`42.09M`)
    - `mt1`: `mid-d10` `332.1 / 335.5 ms` (`9.29M`), `mid-d12` `876.3 / 882.1 ms` (`9.27M`), `ffo-40-44` `2892.3 / 2897.0 ms` (`42.20M`)
    - `mt4`: `mid-d10` `267.8 / 286.5 ms` (`19.02M`), `mid-d12` `583.7 / 603.7 ms` (`21.52M`), `ffo-40-44` `1060.4 / 1072.7 ms` (`132.99M`)
    - WASM ST `A, B, B, A, A, B` vs `b0aeaf7`: `ffo-40-44` **`+0.58 %`** (`2907.9 → 2891.2 ms`); midgame flat (`323.0 → 326.5 ms` `d10`, `856.7 → 857.8 ms` `d12`, `2420.1 → 2438.0 ms` `d14`).
  - **Post-addendum Gate checks (all after final edit):**
    - All 5 C++ presets (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized`): `0` compiler warnings, `3/3` ctests each.
    - `llvm-objdump -d` `zmm` count: `0` across `windows-ffi\stello_engine.dll`, `clang-release\{stello-cpp.exe, stello_engine.dll}`, `msvc-release\stello-cpp.exe`, and `clang-native\stello-cpp.exe`.
    - WASM Node tests (`engine.test.mjs`, `engine-mt.test.mjs`): `20/20 passed, 0 failed`.
    - `.NET` Release build (`0 Warning(s), 0 Error(s)`): `Stello.Engine.Tests` `521 passed, 0 failed`, `Stello.Net.Tests` `127 passed, 0 failed`, `Egaroucid.Engine.Tests` `118 passed, 0 failed, 8 skipped` (`TaggedV30_*`).

---

## Phase 3: Threads (Gate P3 Complete)

### 1. Stage 0 — Preserved Phase 2 Reference & Pre-Phase-3 Baselines

- **Preserved reference engine:** `scratch/p2_final_ref/stello_engine_p2.dll` (built from Phase 2 + addendum commit `5e9dc80`), SHA-256 `7C725B01127453D17B3AC2EC8FCA80A15FE51B2357C025B02CA511C9C4B78A81` (for `engine=stello-lib` Gate P3 matches).
- **Phase 2 (`5e9dc80`) MT baselines (`clang-release`, `hash-bits=19`, `v4`):**
  - `FFO #40–49`:
    - `1t`: `1,070,469,669` nodes in `14.16 s` (`75.62M` nps)
    - `8t` (x3): `1,155.8M / 1,218.3M / 1,171.1M` (mean `1,181.7M`, `+10.4 %`), `2.522 / 2.666 / 2.566 s` (**mean `2.585 s`**, `5.48×`, `457.2M` nps; `#48` = `287.4M` in `0.687 s`)
    - `16t` (x3): `1,302.4M / 1,291.5M / 1,323.9M` (mean `1,305.9M`, `+22.0 %`), `2.080 / 2.071 / 2.108 s` (**mean `2.086 s`**, `6.79×`, `625.9M` nps; `#48` = `315.2M` in `0.580 s`)
  - `FFO #50–59`:
    - `8t`: `39,053,379,656` nodes in **`92.37 s`** (`422.82M` nps)
    - `16t`: `42,414,159,067` nodes in **`74.40 s`** (`570.12M` nps)
  - `mid-d16` (`--passes 3`):
    - `8t` (x3): `1.403 / 1.427 / 1.417 s` (mean **`1.416 s`**, best `84.12M` nodes, `59.42M` nps)
    - `16t` (x3): `1.370 / 1.333 / 1.305 s` (mean **`1.336 s`**, best `101.65M` nodes, `76.07M` nps)

### 2. Stage 1 — Fixed the 4 Verified Threading Bottlenecks

1. **`may_split()` idle + move-count guard** across all 6 split sites (`search_root`, `search_inc`, `search_inc_deep`, `solve_root`, `end_window`, `end_deep` via `std::popcount(legal & ~done)`) eliminating heap `ScopeTasks` allocation when workers are busy or `< 2` moves remain.
2. **Incremental `PatternState` in `MidgameChild`:** passed `const eval::PatternState* parent_eval`, `uint64_t move_flips`, `uint64_t known_legal`, and `bool parent_is_even`, computing `advance_eval_state` lazily inside `child_null_window` / `child_window` instead of from-scratch `eval_state_of_node`.
3. **Removed 1,024-node shared `node_sink->fetch_add` contention:** flushed thread-local `nodes` to `node_sink` at `>= 65,536` nodes in `check_abort()` + exact flush in `Helpers::finish()`, and cache-line-aligned (`alignas(64)`) `nodes`/`evaluations` counters in `SearchEngine::search()`.
4. **Decoupled nested locks in `pool.hpp`:** moved `idle.fetch_add` and `scope->finish()` outside `queue_mutex`, and incremented `tasks_->running` prior to locking `queue_mutex` with RAII rollback.
- **Stage 1 measured deltas:** `FFO #40–49` `8t` improved `2.585 → 2.488 s` (`+3.9 %`, `1,159.0M` nodes, `465.7M` nps); `16t` improved `2.086 → 2.032 s` (`+2.7 %`, `1,280.4M` nodes, `630.2M` nps); `57/57` `clang-release` & `clang-sanitized` green.

### 3. Stage 2 — Dynamic `SplitNode`, Helpful Master, & Wide-Window Wave-Cut Fix

- Replaced per-wave `std::make_shared<ScopeTasks>` / `std::make_unique` allocations with stack-allocated `SplitNode` / `WaveSplitNode` (`SplitEntry`) and **Helpful Master** work-stealing in [pool.hpp](../Stello.Cpp/src/search/pool.hpp) and [ybwc_impl.hpp](../Stello.Cpp/src/search/ybwc_impl.hpp).
- **Diagnosis & resolution of initial `#48` node explosion (`287M → 741M`):**
  - Initial single-pass `SplitNode` did not cut siblings on wide-window (`beta - alpha > 1`, e.g. `#48` Exact `[0, +65]` / `24`-empty `end_window`) fail-highs (`probe > alpha && probe < beta`) and allowed parallel `child_window` re-searches on stale `alpha`.
  - Split `Kernel<Tier>::split()` cleanly into:
    - **Fast path (`beta - alpha == 1`, NWS):** zero-wave single-pass stack `SplitNode` calling `child_null_window`, cutting immediately on `score > alpha`.
    - **Wide-window path (`beta - alpha > 1`):** `WaveSplitNode` runs null-window probes, cuts siblings immediately on any `score > window_alpha`, sorts collected fail-highs descending, re-probes/re-searches sequentially on the master (freeing all workers to split inside the PV subtree), and launches any remaining moves in a tightened-`alpha` wave.
  - **Pool/lifetime fixes:** moved `active_helpers.fetch_sub` + `wait_cv.notify_all()` inside `wait_mutex` with an unconditional `wait_mutex` drain in `wait_split` whenever `ever_helped == true` (preventing stack `SplitNode` UAF); added `unclaimed > joining` with RAII `JoinGuard` to eliminate empty helper joins; restricted Helpful Master `may_split()` checks to ancestors (`has_waiting_ancestor()`); tie-broke equal-priority splits by lowest `active_helpers`; and enabled mid-loop splitting (`i >= 1`) across all split sites (`end_window`, `solve_root`, `search_root`, `search_inc`, `search_inc_deep`).

### 4. Stage 3 — Tuning & Investigations (`3a`–`3d`)

- **3a. Split criteria sweep (FFO `#40–49` & `#50–59` + `mid-d16`, `8t` & `16t`):**
  - `SPLIT_MAX_SLAVES`: swept `{2, 3, 4, 6, 8, 64}` (`end=14`, `todo=2`, uncapped root, ancestor waiting). `sl=4` won `16t` across both `#40–49` (`1.903 s` mean, `7.44×`, `+19.3 %` nodes vs `sl=6` `1.916 s` / `+22.6 %`) and `#50–59` (`65.0 s` vs `66.1 s`) while also beating `sl=6` on `mid-d16` (`1.434 / 1.482 s` vs `1.452 / 1.548 s` on 1-pass), and delivering `2.242 s` (`+9.5 %` nodes) @ `8t` `#40–49` and `82.3 s` @ `8t` `#50–59`.
  - `split_root_cap=on` regressed `#40–49`; `SPLIT_MIN_MOVES_TODO ∈ {2, 3, 4}` favored `2`; `YBWC_END_MIN_EMPTIES ∈ {13, 14, 15, 16}` confirmed **`14`**.
  - Locked `SPLIT_MAX_SLAVES = 4`, `SPLIT_MIN_MOVES_TODO = 2`, `YBWC_END_MIN_EMPTIES = 14` in [engine.hpp](../Stello.Cpp/src/search/engine.hpp) and removed all temporary `--split-*` CLI flags.
- **3b. Windows physical-core CPU affinity spike — REVERTED:**
  - Prototyped and cleanly tested interleaved `A/B/C` (`PIN=0` unpinned, `PIN=1` `SetThreadGroupAffinity` + staggered core base, `PIN=2` `SetThreadIdealProcessorEx`) at `8t`:
    - `FFO #40–49` (3 runs): `PIN=0` `2.377 s` (`516.3M` nps), `PIN=1` `2.436 s` (`529.1M` nps), `PIN=2` `2.372 s` (`512.7M` nps).
    - `mid-d16` (3 runs, 1-pass): `PIN=0` `1.461 s` (`64.4M`), `PIN=1` `1.485 s` (`65.3M`), `PIN=2` `1.408 s` (`65.1M`).
    - `FFO #50–59`: `PIN=0` `83.9 s` (`477.1M`), `PIN=1` `79.5 s` (`501.6M`, `+5.5 %`), `PIN=2` `82.6 s` (`477.8M`).
  - Neither `PIN=2` (`+0.2 %` `#40–49`, `+1.6 %` `#50–59`) nor `PIN=1` (`−2.4 %` `#40–49`, `−1.6 %` `mid-d16`) met the keep thresholds; reverted cleanly.
- **3c. Midgame split threshold & Stockfish-style Lazy SMP diversification — KEPT:**
  - `LAZY_MODE=-1` (pure YBWC, 0 lazy helpers) regressed `mid-d16` to `1.795 s` (`8t`) / `1.888 s` (`16t`) at `~40M` nps; `(workers + 2) / 4` clearly outperformed `1` and `workers / 2`.
  - Lowering `YBWC_MID_MIN_DEPTH` from `6` to `5` (`mid-d16` `p3` `1.301 → 1.268 s` @ `8t`, `1.285 → 1.209 s` @ `16t`) combined with Stockfish-style diversification (`DIV=3`: rotating `moves[1..]` by `(i + 1) % (count - 1)` per helper + staggered `+1/+2` skip-depth stride) beat `MIN_DEPTH=6` across `mid-d16` (`1.268 / 1.209 s` vs `1.292 / 1.229 s`, `-7 %` `16t` nodes `95.7M`) and `mid-d14` (`0.576 / 0.562 s` vs `0.582 / 0.573 s`).
- **3d. ABDADA spike — SKIPPED BY TRIGGER RULE:**
  - `16t FFO #40–49` reached `7.44×` scaling (`1.903 s` during Step 2, `7.23–7.34×` final) with `+19.3–22.4 %` nodes and `FFO #50–59` `16t` gained `+8.1–14.5 %`, avoiding any throwaway TT slot changes right before Phase 4's Unified TT rewrite.

### 5. Stage 4 — Final Phase 3 Benchmarks & Full Verification Matrix

- **Native final idle-CPU benchmarks (`clang-release`, `hash-bits=19`, `v4`):**

| Benchmark | Threads | `Stello 5.0` | `Phase 2` (`5e9dc80`) | **`Phase 3`** | Phase 3 vs Phase 2 | Phase 3 vs `v5.0` | Scaling vs `Phase 3 1t` |
|---|---:|---|---|---|---|---|---|
| `FFO #40–49` | 1t | `16.664 s` (`64.24M`) | `14.16 s` (`75.62M`) | **`13.94 s` (`76.81M`)** | `+1.6 %` (nodes `1,070.5M` exact) | `+19.5 %` | `1.00×` |
| `FFO #40–49` (3× med / mean) | 8t | `3.114 s` (`375.96M`) | `2.566 / 2.585 s` (`457.2M`) | **`2.284 / 2.437 s` (`512.0M` mean)** | **`+12.3 %` med / `+6.1 %` mean** | **`+36.3 %` med** | `6.10×` med / `5.72×` mean (`+10.1–16.3 %` nodes) |
| `FFO #40–49` (3× mean) | 16t | `2.629 s` (`478.91M`) | `2.086 s` (`625.9M`) | **`1.928 s` (`679.7M` mean)** | **`+8.2 %`** | **`+36.4 %`** | **`7.23×`** (`1,310.1M`, `+22.4 %` nodes) |
| `FFO #50–59` | 1t | `559.648 s` (`54.52M`) | — | **`468.97 s` (`65.06M`)** | — (`30,513.3M` exact) | `+19.3 %` | `1.00×` |
| `FFO #50–59` | 8t | `105.095 s` (`357.55M`) | `92.37 s` (`422.82M`) | **`79.29 s` (`480.43M`)** | **`+16.5 %`** | **`+32.5 %`** | **`5.91×`** (`38,093.7M`, `+24.8 %` nodes) |
| `FFO #50–59` | 16t | `93.144 s` (`461.14M`) | `74.40 s` (`570.12M`) | **`68.83 s` (`634.31M`)** | **`+8.1 %`** | **`+35.3 %`** | **`6.81×`** (`43,654.9M`, `+43.1 %` nodes) |
| `mid-d16` (`p3`) | 1t | `4.549 s` (`13.31M`) | `4.369 s` (`13.86M`) | **`4.332 s` (`13.98M`)** | `+0.9 %` (`60.57M` exact) | `+5.0 %` | `1.00×` |
| `mid-d16` (`p3`, 3× mean) | 8t | `1.526 s` (`54.95M`) | `1.416 s` (`59.42M`) | **`1.221 s` (`69.54M`)** | **`+16.0 %`** | **`+25.0 %`** | **`3.55×`** (`84.89M`, `+40.2 %` nodes) |
| `mid-d16` (`p3`, 3× mean) | 16t | `1.426 s` (`69.50M`) | `1.336 s` (`76.07M`) | **`1.216 s` (`83.61M`)** | **`+9.9 %`** | **`+17.3 %`** | **`3.56×`** (`101.60M`, `+67.8 %` nodes) |

- **Post-Phase 3 multithreaded scaling vs external engines (`Edax AVX` PGO `v4` & `Egaroucid` AVX-512, idle CPU, `Stello` `hash-bits=19`, external `hash-bits=21`):**

| Benchmark | Threads | `Stello` (Phase 3) Time (NPS) | `Stello` Scaling | `Edax AVX` Time (NPS) | `Edax AVX` Scaling | `Egaroucid` Time (NPS) | `Egaroucid` Scaling |
|---|---:|---|---|---|---|---|---|
| `FFO #40–49` | 1t | `13.94 s` (`76.81M`) | `1.00×` | `11.496 s` (`81.18M`) | `1.00×` | `9.470 s` (`54.13M`) | `1.00×` |
| `FFO #40–49` (3× med / mean) | 8t | `2.284 / 2.437 s` (`512.0M`) | **`6.10×`** med / `5.72×` mean (`+10.1–16.3 %` nodes) | `1.994 / 1.994 s` (`495.8M`) | `5.77×` (`+5.9 %` nodes) | `1.852 / 1.966 s` (`313.2M`) | `5.11×` med / `4.82×` mean (`+8.9–40.3 %` nodes) |
| `FFO #40–49` (3× mean) | 16t | `1.928 s` (`679.7M`) | `7.23×` (`+22.4 %` nodes) | `1.529 s` (`667.1M`) | **`7.52×`** (`+9.3 %` nodes) | `1.454 s` (`413.9M`) | `6.51×` (`+17.4 %` nodes) |
| `FFO #50–59` | 1t | `468.97 s` (`65.06M`) | `1.00×` | `253.005 s` (`93.43M`) | `1.00×` | `325.701 s` (`47.72M`) | `1.00×` |
| `FFO #50–59` | 8t | `79.29 s` (`480.43M`) | `5.91×` (`+24.8 %` nodes) | `38.487 s` (`637.50M`) | **`6.57×`** (`+3.8 %` nodes) | `50.333 s` (`315.09M`) | `6.47×` (`+2.0 %` nodes) |
| `FFO #50–59` | 16t | `68.83 s` (`634.31M`) | `6.81×` (`+43.1 %` nodes) | `26.97 s` (`948.02M`) | **`9.38×`** (`+8.2 %` nodes) | `42.52 s` (`449.98M`) | `7.66×` (`+23.1 %` nodes) |
| `mid-d16` (`p3`) | 1t | `4.332 s` (`13.98M`) | `1.00×` | `8.946 s` (`55.86M`)\* | `1.00×` | `5.784 s` (`14.32M`)\*\* | `1.00×` |
| `mid-d16` (`p3`, 3× mean) | 8t | `1.221 s` (`69.54M`) | **`3.55×`** (`+40.2 %` nodes) | `3.248 s` (`175.16M`)\* | `2.75×` (`+13.8 %` nodes) | `1.892 s` (`54.90M`)\*\* | `3.06×` (`+25.4 %` nodes) |
| `mid-d16` (`p3`, 3× mean) | 16t | `1.216 s` (`83.61M`) | **`3.56×`** (`+67.8 %` nodes) | `3.238 s` (`209.09M`)\* | `2.76×` (`+35.5 %` nodes) | `1.787 s` (`62.25M`)\*\* | `3.24×` (`+34.3 %` nodes) |

  - \* `Edax AVX` `mid-d16` (`sd 16`) follows `LEVEL[16]`, searching `e48/e42/e36/e30` at depth `16@73%` (`1.996 s` at `1t`) and `e26` at endgame `26@87%` (`6.950 s` at `1t`); `setboard` TT clearing across 100 positions adds ~`0.17 s` single-threaded overhead (excluding that gives `~2.86×` at `8t` / `~2.87×` at `16t`).
  - \*\* `Egaroucid` `mid-d16` uses `--depth 16 --mpc 74` (pure midgame depth `16` across all 100 positions including `e26`); with `--level 16` (`e26` solved at `26@98%`), `Egaroucid` scales `12.56 s` (`1t`) → `4.059 s` (`8t`, `3.09×`, `+22.9 %` nodes) → `3.706 s` (`16t`, `3.39×`, `+31.6 %` nodes).

- **WASM ST/MT final sizes & `wasm_bench.mjs` (`node v24.19.0`):**
  - `engine/stello_wasm_bg.wasm`: `9,177,061` raw / `8,984,952` gzip / `8,963,114` B brotli
  - `engine-mt/stello_wasm_bg.wasm`: `9,208,981` raw / `8,997,728` gzip / `8,974,001` B brotli
  - `st`: `mid-d10` `328.3 / 332.1 ms` (`9.39M`), `mid-d12` `862.4 / 871.2 ms` (`9.42M`), `ffo-40-44` `2997.9 / 3012.1 ms` (`40.71M`)
  - `mt1`: `mid-d10` `330.7 / 336.2 ms` (`9.33M`), `mid-d12` `873.1 / 882.8 ms` (`9.30M`), `ffo-40-44` `2902.4 / 2915.0 ms` (`42.05M`)
  - **`mt4`:** `mid-d10` **`180.1 / 188.0 ms`** (`22.72M`, **`+48.7 %` vs P2 `267.8 ms`**, **`+61.6 %` vs v5.0**); `mid-d12` **`424.1 / 447.1 ms`** (`25.69M`, **`+37.6 %` vs P2 `583.7 ms`**, **`+53.1 %` vs v5.0**); `ffo-40-44` **`933.0 / 949.8 ms`** (`151.17M`, **`+13.7 %` vs P2 `1060.4 ms`**)!
- **Verification matrix (all run after final edit):**
  - **All 5 C++ presets (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized` ASan+UBSan):** `0` warnings, `3/3` ctests passed each (including `58/58` `stello_tests` with new `phase3_helpful_master_transitions_and_rapid_stop_stress`).
  - **`windows-ffi` & `zmm` audit:** `0` warnings; `0` `zmm` instructions across `windows-ffi\stello_engine.dll`, `clang-release\{stello-cpp.exe, stello_engine.dll}`, `msvc-release\stello-cpp.exe`, `clang-native\stello-cpp.exe`.
  - **WASM Node tests (`engine.test.mjs`, `engine-mt.test.mjs`):** `20/20 passed, 0 failed` (`3.69 s`).
  - **`.NET` Release build & tests:** `0 Warning(s), 0 Error(s)`; `Stello.Engine.Tests` `521/521`, `Stello.Net.Tests` `127/127`, `Egaroucid.Engine.Tests` `118 passed, 0 failed, 8 skipped` (`TaggedV30_*`).
  - **`.NET` FFI `1t` `--compare Plans\benchmark-results\v5.0-ref\*.json`:** `100/100 identical` on `mid-d12` (`0.578` vs `0.631 s`, `+9.1 %`), `100/100` on `mid-d14` (`1.620` vs `1.780 s`, `+9.9 %`), `100/100` on `mid-d16` (`4.330` vs `4.549 s`, `+5.1 %`), `10/10` on `ffo-40-49` (`14.2` vs `16.7 s`, `+17.8 %`).
- **Post-review threading fixes & Gate P3 notes ([Thread feedback.md](Thread%20feedback.md)):**
  - **Code fixes (`Stello.Cpp`):**
    1. Forwarded `heartbeat_owner->stop` (`cancel`, `move_now`, `hard_limit_ms`) and `pending_exception` inside both `SplitNode`/`WaveSplitNode` `poll` loops and `root_split_point` propagation, plus added `poll()` immediately after helping each descendant split in `ThreadPool::wait_split`.
    2. Added lock-guarded `PendingException` propagation across worker/poll/wait paths with a stop-only `WaitOnExit` drain so throwing `ProgressCallback`s unwind cleanly to the caller instead of triggering `std::terminate`.
    3. Replaced split `live_best_move` / `live_best_score` atomics with a single 64-bit `live_best` atomic snapshot (`pack_live_best` / `unpack_live_best`).
    4. Replaced `AlignedCounter` struct with `alignas(64) std::atomic<uint64_t>` locals in `SearchEngine::search()`, eliminating MSVC `C4324`.
  - **Regression tests (`threads_tests.cpp`):** `phase3_nested_helpful_master_wait_forwards_cancel_and_move_now`, `phase3_throwing_progress_callback_propagates_from_splits`, `phase3_atomic_live_best_snapshot_has_no_torn_pairs`.
  - **Gate P3 benchmark/match distinctions:** Faster wall times across all suites vs Phase 2, while `16t` FFO node inflation rose slightly (`+22.0 → +22.4 %` on `#40–49`, `+39.0 → +43.1 %` on `#50–59`, while `8t` `#50–59` fell `+28.0 → +24.8 %`), `mid-d16` gained cleanly over Phase 2 at `8t`/`16t` with flat `8t → 16t` (`1.221 → 1.216 s`), and `starts-v6.txt` matches beat Phase 2 conclusively at `500 ms` (`53.2 %`, `99.9 %` LOS) and positively at `2,000 ms` (`51.1 %`, `90.4 %` LOS, CI `49.4–52.9 %`).

### 6. Gate P3 Verification Matches (`stello` Phase 3 vs `Phase2` `stello_engine_p2.dll`, `threads=8`, `--workers 1`, `hash-bits=19`, `book=off`)

| Side B vs Side A (`Phase2`) | Time / Move | Starts (Games) | Score (95 % CI) | W / D / L | Elo (95 % CI) | LOS | Discs/g | Avg Depth (A / B) | First Solve (A / B) | NPS (A / B) | Max Time (A / B) | Wall Time |
|---|---:|---:|---|---|---|---|---|---|---|---|---|---|
| `Phase3` (`Match 1`) | 500 ms | 587 (`1,174`) | **53.2 %** (`51.3–55.1 %`) | `+462 =325 −387` | **+22** (`+9 to +36`) | **99.9 %** | `+0.2 ± 0.1` | `23.97 / 24.32` | `25.7 / 26.0` | `166.48M / 207.46M` (**+24.6 %**) | `512 / 515 ms` | [3h 18m](benchmark-results/match_p3_v6_vs_p2_500ms_8t.md) |
| `Phase3` (`Match 2`) | 2,000 ms | 587 (`1,174`) | **51.1 %** (`49.4–52.9 %`) | `+425 =351 −398` | **+8** (`−4 to +20`) | **90.4 %** | `+0.1 ± 0.1` | `27.04 / 27.38` | `27.8 / 28.0` | `192.47M / 242.45M` (**+26.0 %**) | `2001 / 2001 ms` | [12h 02m](benchmark-results/match_p3_v6_vs_p2_2000ms_8t.md) |

---

## Phase 4: Search

### 1. Pre-Phase 4 Deep Pure-Midgame Baselines (`midgame-deep.txt`)

- **`midgame-deep.txt` (`24` positions: `8` each at `48/42/36` empties, `1` pass, idle CPU, `Stello` `clang-release` `v4` `hash-bits=19`, external `hash-bits=21`):**

| Depth | Threads | `Stello` (Phase 3) Time (Nodes, NPS) | `Stello` EBF / Scaling | `Edax AVX` Time (Nodes, NPS) | `Edax AVX` EBF / Scaling | `Egaroucid` (`--mpc 74`) Time (Nodes, NPS) | `Egaroucid` EBF / Scaling |
|---|---:|---|---|---|---|---|---|
| `d16` | 1t | `1.964 s` (`23.52M`, `11.98M`) | — | `0.768 s` (`24.20M`, `31.50M`) | — | `2.053 s` (`29.70M`, `14.46M`) | — |
| `d18` | 1t | `5.140 s` (`63.61M`, `12.37M`) | `EBF 1.645` | `1.207 s` (`39.22M`, `32.50M`) | `EBF 1.273` | `4.460 s` (`64.43M`, `14.45M`) | `EBF 1.473` |
| `d20` | 1t | `14.05 s` (`171.89M`, `12.23M`) | `EBF 1.644` | `2.583 s` (`87.64M`, `33.93M`) | `EBF 1.495` | `9.756 s` (`137.78M`, `14.12M`) | `EBF 1.462` |
| `d22` | 1t | `37.52 s` (`483.73M`, `12.89M`) | `EBF 1.678` | `4.848 s` (`166.82M`, `34.41M`) | `EBF 1.380` | `23.94 s` (`329.13M`, `13.78M`) | `EBF 1.546` |
| `d20` (3× med / mean) | 8t | `2.985 / 3.201 s` (`261.9M` mean, `81.81M`) | **`4.71×`** med / `4.39×` mean (`+52.4 %` nodes) | `1.069 / 1.073 s` (`100.4M` mean, `93.50M`) | `2.42×` (`+14.5 %` nodes) | `2.628 / 2.635 s` (`167.8M` mean, `63.68M`) | `3.71×` (`+21.8 %` nodes) |
| `d22` | 8t | `7.629 s` (`672.93M`, `88.21M`) | **`4.92×`** (`+39.1 %` nodes) | `1.810 s` (`225.87M`, `124.79M`) | `2.68×` (`+35.4 %` nodes) | `5.476 s` (`364.68M`, `66.60M`) | `4.37×` (`+10.8 %` nodes) |

- Keeping empties `≥ 36` guarantees all three engines stay 100 % in pure midgame through `d22` without endgame handover triggers. By `d22` (`1t`), `Stello`'s tree expands (`EBF 1.64–1.68` vs `Edax AVX` `1.27–1.50` and `Egaroucid` `1.46–1.55`), visiting `2.90×` more nodes than `Edax AVX` and `1.47×` more than `Egaroucid`, even though `Stello` matches `Egaroucid` at `d16` and outscales both engines on `8t` (`4.92×` at `d22`).

### 2. Item 1A — `search_inc_deep` `hash_move`-first ordering & 1-move bypass

- **Kept (`1A-i`, single-loop refactor in `Stello.Cpp/src/search/engine_impl.hpp`):**
  - Refactored `Kernel<Tier>::search_inc_deep` into a single child loop backed by a shared `eval_and_sort` (`-> AbortVoid`) lambda: bypass `order_by_evaluation` when `move_count == 1`, search any legal TT `hash_move` directly at `(-beta, -alpha)` before evaluating/sorting remaining siblings, return early on `hash_move` cutoff, and bypass sibling ordering again when `move_count == 2` post-`hash_move`.
  - **Rejected & reverted:**
    - `1A-ii-a` (lazy `move_next_best` selection inside `search_inc_deep`): preserved exact node parity, but regressed wall time vs branchless rank-sort across `deep-d16` (`1.753 → 1.941 s`), `deep-d18` (`4.819 → 4.986 s`), `deep-d22 1t` (`33.97 → 34.44 s`), and `deep-d22 8t` (`7.044 → 7.319 s`).
    - `1A-ii-b` (shallow `hash_move`-first inside `search_inc` `look >= 1`): altered tie-breaking (`0/100` node parity on `mid-d16`, `1/100` score shift `g16e30` `−1143 → −1137`) and slowed `deep-d20`/`d22`.
- **Instrumentation, parity, & Phase 2 Addendum cross-references:**
  - Temporary `STELLO_PHASE4_1A_STATS` profiling (removed cleanly) showed `64.1–71.2 %` first-move cutoffs on `hash_move` and avoided `63.2–66.4 %` of deep ordering evaluations (`deep-d20`: `4,819,359` avoided vs `2,433,295` performed).
  - **100 % exact move and score parity** vs Phase 3 (`88c59a0`) across `mid-d12` (`100/100`), `mid-d16` (`100/100`), `deep-d16` (`24/24`), and `deep-d18` (`24/24`); only skipped dead `order_by_evaluation` node counts changed (`~2.7–3.0 %` fewer nodes).
  - Phase 2 Addendum cross-references: Priority 3 (reusing ordering `static0` in child ProbCut) becomes less valuable after `1A-i` because `hash_move` now skips ordering altogether on most Cut-nodes; Priority 4 (portable sibling-delta evaluation) remains gated cleanly to `eval_count >= 3` inside `eval_and_sort`.
- **Interleaved `A, B, B, A` benchmarks (`Phase 3` `88c59a0` vs `1A-i`, idle CPU, `hash-bits=19`, `v4`):**

| Benchmark | `Phase 3` (`A`) | `Phase 4 1A-i` (`B`) | Time Δ | Nodes Δ |
|---|---:|---:|---:|---:|
| `mid-d12` (`1t`, `3×`, `A/B/B/A`) | `0.602 s` (`8,120,201`) | `0.590 s` (`7,896,521`) | **`−1.99 %`** | `−2.75 %` |
| `mid-d16` (`1t`, `3×`, `A/B/B/A`) | `4.410 s` (`60,566,022`) | `4.247 s` (`58,737,857`) | **`−3.71 %`** | `−3.02 %` |
| `deep-d16` (`1t`, `1×`, `A/B/B/A`) | `1.838 s` (`23,516,883`) | `1.750 s` (`22,856,569`) | **`−4.81 %`** | `−2.81 %` |
| `deep-d18` (`1t`, `1×`, `A/B/B/A`) | `4.874 s` (`63,607,751`) | `4.777 s` (`61,814,177`) | **`−1.99 %`** | `−2.82 %` |
| `deep-d20` (`1t`, `1×`, `A/B/B/A`) | `12.814 s` (`171,892,262`) | `12.420 s` (`167,072,903`) | **`−3.07 %`** | `−2.80 %` |
| `deep-d22` (`1t`, `1×`, `A/B`) | `35.167 s` (`483,727,185`) | `33.809 s` (`470,765,807`) | **`−3.86 %`** | `−2.68 %` |
| `deep-d20` (`8t`, `1×`, `A/B/B/A`) | `2.973 s` (`252,594,293`) | `2.833 s` (`239,720,658`) | **`−4.72 %`** | `−5.10 %` |
| `deep-d22` (`8t`, `1×`, `A/B/B/A/B/A`) | `7.955 s` (`728,134,137`) | `7.932 s` (`717,073,900`) | **`−0.29 %`** | `−1.52 %` |

- **Gate P4 Match 1 (`stello` `1A-i` vs `Phase3` `stello_engine_p3.dll`, `500 ms/move`, `1t`, `hash-bits=19`, `--workers 8`):**

| Side B vs Side A (`Phase3`) | Starts (Games) | Score (95 % CI) | W / D / L | Elo (95 % CI) | LOS | Discs/g | Avg Depth (A / B) | First Solve (A / B) | NPS (A / B) | Max Time (A / B) | Wall Time |
|---|---:|---|---|---|---|---|---|---|---|---|---|
| `Phase4_1A` (`500 ms`, `1t`) | 587 (`1,174`) | **49.5 %** (`48.1–50.9 %`) | `+458 =247 −469` | **−3** (`−13 to +7`) | `25.7 %` | `0.0 ± 0.1` | `20.51 / 20.54` | `23.1 / 23.2` | `22.67M / 22.54M` | `519 / 502 ms` | [28m 04s](benchmark-results/match_p4_1a_vs_p3_500ms_1t.md) |

  - Because `1A-i` is a pure speed optimization (`~2.0–4.8 %` faster on fixed-depth `1t`, corresponding to `~+0.03–0.06` ply / `~+2–3` Elo at Stello's deep EBF `≈ 1.65`), a single `1,174`-game timed match sits well inside `±10` Elo statistical noise while confirming non-regression; kept for clean fixed-depth speedups and as the foundation for Item 2E (`move[1]`).
- **Updated baselines & full verification matrix:**
  - Updated `100` midgame `depth=10` node counts in `Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt` (100 % identical moves/scores/kinds/depths; `FFO #40–44` unchanged; `g01e48` `23,519 → 23,111`), plus corresponding node assertions in `NativeEngineTests.cs`, `Stello.Cpp/tests/wasm/engine.test.mjs`, and `Stello.Cpp/tests/search_tests.cpp` (`persistent_engine_ages_full_table_across_game_positions` `1'724'077 → 1'688'772`).
  - **All 5 C++ presets (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized`):** `0` warnings, `3/3` ctests passed each (including `61/61` `stello_tests` and `stello_v3_all_105_signatures_match_baseline` across `Portable`, `V3`, and `V4`).
  - **`.NET` Release + `windows-ffi` + WASM ST/MT:** `0 Warning(s), 0 Error(s)`; `20/20` WASM Node tests (`3.67 s`); `Stello.Engine.Tests` `521/521`, `Stello.Net.Tests` `127/127`, `Egaroucid.Engine.Tests` `118 passed, 0 failed, 8 skipped` (`TaggedV30_*`).
  - **`zmm` audit (`llvm-objdump -d`):** `0` `zmm` instructions across `windows-ffi\stello_engine.dll`, `clang-release\{stello-cpp.exe, stello_engine.dll}`, `msvc-release\stello-cpp.exe`, and `clang-native\stello-cpp.exe`.

### 3. Items 1B, 1C, 1D, & 1E — Remaining Pre-TT Experiments & Leaf Wipeout Fix

- **Item `1D` (KEPT — tactical horizon wipeout fix in `Stello.Cpp/src/search/kernel.hpp`):**
  - Placing `if (move_flips == other) [[unlikely]] { return WIN_SCORE + 64; }` inside `Kernel<Tier>::search_root` / `search_inc` regressed `deep-d18` by `+2.76 %` (`4.693 → 4.823 s`) due to hot-loop codegen sensitivity. Moving the single check to the top of `Kernel<Tier>::eval_after_move_score_bounded` eliminated the regression.
  - **Interleaved `A, B, B, A` vs `1A` (`stello_1a` vs `stello_1d_v2`, `1t`, `v4`, `hash-bits=19`):** `mid-d16 +0.53 %` (`4.247 → 4.270 s`), `deep-d16 −3.12 %` (`1.811 → 1.754 s`), `deep-d18 +2.82 %` (`4.738 → 4.871 s`), `deep-d20 +0.25 %` (`12.431 → 12.462 s`) — mean **`+0.12 %`** across the 4 suites.
  - **Parity vs `1A`:** `mid-d10`/`FFO #40–44` (`stello_v3_all_105_signatures_match_baseline`), `mid-d12` (`100/100`), and `deep-d16` (`24/24`) remained 100 % node-identical. `5/100` `mid-d16` (`+4..+22` nodes), `4/36` `holdout-36 d16`, and `2/24` `deep-d18` (`+25` / `−5` nodes) shifted slightly with 100 % identical root moves/scores where deeper lines encounter genuine 15–17 ply horizon wipeouts.
  - Added regression test `phase4_1d_leaf_wipeout_recognition` in `Stello.Cpp/tests/search_tests.cpp` covering `f5 f6 d3 e3 f3 f4 f7 c5 → b5` (`WIN_SCORE + 64`), color-swap, `only_moves` exclusion, interior `look == 0`, and non-wipeout passes across `Portable`/`V3`/`V4` and MPC off/on.
- **Item `1E` (REJECTED & reverted — forwarding `moves` into `try_probcut_inc` & `eval_state_score`):**
  - Maintained **100 % exact node/move/score parity** (`100/100` `mid-d12`/`d16`, `24/24` `deep-d16`/`d18`, `36/36` `holdout-36 d16`), but interleaved `A, B, B, A` (`1t`, `v4`) slowed 4 of 5 multi-sample suites due to register/argument pressure in `search_inc`: `mid-d16 +1.33 %` (`4.241 → 4.297 s`), `deep-d16 −1.46 %` (`1.817 → 1.791 s`), `deep-d18 +2.42 %` (`4.717 → 4.831 s`), `holdout-36 d18 +1.36 %` (`4.991 → 5.059 s`), `deep-d20 +1.05 %` (`12.353 → 12.483 s`), single-pair `deep-d22 −2.78 %` (`35.339 → 34.357 s`).
- **Item `1B` (REJECTED in isolation & reverted — deferred to Item `2F`):**
  - Preserved 100 % exact cold parity (`mid-d12` `100/100`, `deep-d16` `24/24`, `deep-d18` `24/24`); trimmed `persistent_engine_ages_full_table_across_game_positions` (`34` warm `d12` plies) `1,688,772 → 1,683,411` (`−0.32 %`).
  - On `16` consecutive-turn midgame games from `starts-v6.txt` (`385` multi-move searches per mode/depth, `empties ≥ 24`, `v4`, `hash-bits=19`), root TT hit rates were `95.8 %` (`1-ply`) and `91.7 %` (`2-ply`, matching the final best move `81.0–90.2 %`), yet `1-ply` nodes fell only `−0.21 %` (`d14`) / `−0.04 %` (`d16`) while realistic `2-ply` alternating turns **increased nodes `+0.61 %` (`d14`, `91.60M → 92.16M`) / `+0.45 %` (`d16`, `200.13M → 201.04M`, `+0.50 %` ms)** because `midgame_iterations` starts at `look = 0` (`1-ply`) and calls `move_to_front`, overwriting the deeper root hint whenever `d1` disagrees. Revisit together with verified PV-walk starting depth in Item `2F`.
- **Item `1C` (REJECTED & reverted — failed-ProbCut move hint recovery):**
  - `#ifdef STELLO_P4_1C_STATS` instrumentation across `deep-d16/d18/d20` and `holdout-36 d18`:
    - Direct `pc_hint` return matched Edax's literal TT re-probe 100 % (`tt2_same = 1,608 / 3,474 / 8,241 / 3,623`, `diff = 0`).
    - PV hints were negligible (`0`, `0`, `2`, `1`). NWS `pc_ran_no_cut` fired `1,610` (`d16`) to `8,266` (`d20`) times (`~1.3–1.8 %` of deep multi-move NWS nodes); first-move cutoff rates were **`38.1–40.8 %`** (`High-NWS`) and **`42.7–44.9 %`** (`Low-NWS`), vs **`64.3–70.9 %`** for TT `hash_move`.
  - Clean uninstrumented `1c_both` and `1c_high` raised nodes on every suite (`+0.36 %` to `+1.12 %`) and altered `2/100` `mid-d16` moves/scores. `1c_low` kept `100/100` `mid-d16` moves/scores; full interleaved `A, B, B, A` vs `base_1d` across 9 suites was flat/slightly worse with unchanged EBFs:

| Suite | `base_1d` (`A`) | `1c_low` (`B`) | Time Δ | Nodes Δ |
|---|---:|---:|---:|---:|
| `mid-d12` (`1t`, `3×`, `A/B/B/A`) | `0.595 s` (`7,896,521`) | `0.605 s` (`7,895,972`) | `+1.58 %` | `−0.01 %` |
| `mid-d16` (`1t`, `3×`, `A/B/B/A`) | `4.334 s` (`58,737,924`) | `4.335 s` (`58,633,560`) | `+0.03 %` | `−0.18 %` |
| `deep-d16` (`1t`, `1×`, `A/B/B/A`) | `1.840 s` (`22,856,569`) | `1.792 s` (`22,775,492`) | `−2.59 %` | `−0.35 %` |
| `deep-d18` (`1t`, `1×`, `A/B/B/A`) | `4.797 s` (`61,814,197`) | `4.902 s` (`61,939,015`) | `+2.20 %` | `+0.20 %` |
| `deep-d20` (`1t`, `1×`, `A/B/B/A`) | `12.532 s` (`167,072,911`) | `12.688 s` (`167,296,509`) | `+1.25 %` | `+0.13 %` (`4/8` games) |
| `deep-d22` (`1t`, `1×`, `A/B`) | `34.466 s` (`470,765,697`) | `34.563 s` (`471,267,478`) | `+0.28 %` | `+0.11 %` |
| `hold36-d16` (`1t`, `1×`, `A/B/B/A`) | `1.784 s` (`22,833,266`) | `1.736 s` (`22,811,434`) | `−2.65 %` | `−0.10 %` |
| `hold36-d18` (`1t`, `1×`, `A/B/B/A`) | `5.029 s` (`66,565,199`) | `5.067 s` (`66,486,817`) | `+0.75 %` | `−0.12 %` |
| `hold36-d20` (`1t`, `1×`, `A/B/B/A`) | `13.405 s` (`178,801,384`) | `13.387 s` (`178,456,864`) | `−0.13 %` | `−0.19 %` (`6/12` games) |

  - Deep EBFs remained flat (`16→18`: `1.6445 → 1.6491`, `18→20`: `1.6440 → 1.6435`, `20→22`: `1.6786 → 1.6784`; holdout `16→18`: `1.7074 → 1.7072`, `18→20`: `1.6389 → 1.6383`). Note that Edax's permissive `eval_0` pre-filter changes failed-ProbCut frequency and hint mix; revisit only if Item `4B` widens `error0`.
- **Verification matrix on kept `1D` state (run after final code/test edit):**
  - **All 5 C++ presets (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized`):** `0` warnings/errors, `3/3` ctests passed each (`62/62` `stello_tests` including `phase4_1d_leaf_wipeout_recognition` and `stello_v3_all_105_signatures_match_baseline`).
  - **`.NET` Release + `windows-ffi` + WASM ST/MT:** `0 Warning(s), 0 Error(s)`; `20/20` WASM Node tests (`3.84 s`); `Stello.Engine.Tests` `521/521`, `Stello.Net.Tests` `127/127`, `Egaroucid.Engine.Tests` `118 passed, 0 failed, 8 skipped` (`TaggedV30_*`).
  - **`zmm` audit (`llvm-objdump -d`):** `0` `zmm` instructions across `windows-ffi\stello_engine.dll`, `clang-release\{stello-cpp.exe, stello_engine.dll}`, `msvc-release\stello-cpp.exe`, and `clang-native\stello-cpp.exe`.

### 4. Item 2 — Unified Cache-Dense Lockless Dual-Bound Transposition Table

- **Kept architecture (`2A-v2-Fr` + `2B-mvfix` + `2B-opt` in [table.hpp](../Stello.Cpp/src/search/table.hpp), [table.cpp](../Stello.Cpp/src/search/table.cpp), [engine.hpp](../Stello.Cpp/src/search/engine.hpp), [engine.cpp](../Stello.Cpp/src/search/engine.cpp), [engine_impl.hpp](../Stello.Cpp/src/search/engine_impl.hpp), [search_impl.hpp](../Stello.Cpp/src/endgame/search_impl.hpp)):**
  - Merged `midgame_table_` and `endgame_table_` into one single `TranspositionTable` (`4`-way cache-line-aligned `64 B` buckets of `PackedEntry { uint64_t key_xor; uint64_t data; }`, `16 B`/entry) keyed by `(57-bit independent hash << shift / 7-bit empties)` + `2-bit tag` (`0` = Black midgame, `1` = White midgame, `2` = `ENDGAME_TT_TAG`).
  - At `--hash-bits 19` (`524,288` buckets = `2,097,152` entries), total TT memory drops by half from **`64.0 MiB → 32.0 MiB`** while doubling both midgame and endgame entry capacity (`2.00×`). Reads and writes are 100 % lock-free using `std::atomic_ref<uint64_t>` relaxed Hyatt-XOR verification (`generation != 0`).
  - **7800X3D DTLB / V-Cache hardware finding:** On Windows (4 KiB pages, no THP), jumping active TT working set from `32 MiB` (`hash-bits=19`) to `64 MiB` (`hash-bits=20`) incurs an immediate `−8.4 %` to `−12.5 %` NPS penalty even on `Item 1` (`1.76 → 1.98 s` on `deep-d16`, `12.57 → 13.63 s` on `deep-d20`), making `32.0 MiB` the sweet spot.
  - **Dual `[lower, upper]` bounds & composite `level` (`2B`):** Each `64`-bit `data` word packs `lower (16)` + `upper (16)` + `mv+1 (7)` + `tag (2)` + `cost (5)` + `selectivity (3)` + `depth (6)` + `date (2)` + `generation (7)`. Contiguous `cost | selectivity | depth` (`14` bits) allows single-mask `writeable_level_packed` victim scoring. Endgame stores real `depth = empties` and `selectivity = (end_mpc_stage > 0 ? end_mpc_stage : 7)`. For a new key in a full bucket, depth and selectivity help choose the resident to evict; they do not prevent a shallow incoming entry from replacing a deep one (whereas a weaker update to the same key is refused). Moving `store_bounds_at_root_slow` out-of-line (`STELLO_NOINLINE` in `table.cpp`) with a `StoreParams` struct and narrowing `req_sel` scope inside `search_inc` (`2B-opt`) recovered the `~2.5–3.8 %` `1t` NPS loss of initial inline `2B-mvfix` with 100 % identical node counts.
- **Interleaved benchmarks (`2B-opt` vs `Item 1` `df53e55` and `2A-v2-Fr` lockless single-bound, `hash-bits=19`, `v4`, idle CPU):**

| Suite (`1t` unless noted) | `Item 1` (`df53e55`) | `2A-v2-Fr` (lockless `2A`) | **`2B-opt` (Final Item 2)** | Time vs `Item 1` | Nodes vs `Item 1` | Time vs `2A` |
|---|---:|---:|---:|---:|---:|---:|
| `mid100 d12` (`2×`) | `626.8 ms` (`7,896,521`) | `636.3 ms` (`7,896,369`) | `635.8 ms` (`7,866,733`) | `+1.43 %` | `−0.38 %` | `−0.08 %` |
| `mid100 d16` (`2×`) | `4,598.0 ms` (`58,737,924`) | `4,620.3 ms` (`58,635,391`) | **`4,494.9 ms` (`57,913,123`)** | **`−2.24 %`** | `−1.40 %` | **`−2.71 %`** |
| `deep24 d16` (`2×`) | `1,818.1 ms` (`22,856,569`) | `1,854.9 ms` (`22,778,632`) | `1,843.6 ms` (`22,550,197`) | `+1.40 %` | `−1.34 %` | `−0.61 %` |
| `deep24 d18` (`2×`) | `4,817.8 ms` (`61,814,197`) | `4,738.0 ms` (`61,188,212`) | `4,782.7 ms` (`61,310,787`) | `−0.73 %` | `−0.81 %` | `+0.94 %` |
| `deep24 d20` (`2×`) | `12,535.0 ms` (`167,072,911`) | `12,356.0 ms` (`165,432,784`) | `12,765.8 ms` (`168,053,267`) | `+1.84 %` | `+0.59 %` | `+3.32 %` |
| `deep24 d22` (`1×`) | `33,786.2 ms` (`470,765,697`) | `34,506.6 ms` (`449,033,217`) | **`33,708.7 ms` (`452,185,183`)** | `−0.23 %` | **`−3.95 %`** | **`−2.31 %`** |
| `hold36 d16` (`2×`) | `1,819.8 ms` (`22,833,266`) | `1,814.8 ms` (`22,813,607`) | `1,807.9 ms` (`22,491,718`) | `−0.65 %` | `−1.50 %` | `−0.38 %` |
| `hold36 d18` (`2×`) | `5,084.1 ms` (`66,565,199`) | `5,040.3 ms` (`66,169,340`) | **`4,989.9 ms` (`65,659,266`)** | **`−1.85 %`** | `−1.36 %` | `−1.00 %` |
| `hold36 d20` (`2×`) | `13,177.3 ms` (`178,801,384`) | `12,965.7 ms` (`176,004,870`) | **`12,939.7 ms` (`173,337,280`)** | **`−1.80 %`** | **`−3.06 %`** (`25/36`) | `−0.20 %` |
| `deep24 d20` **`8t`** (`2×`) | `2,994.0 ms` (`240,462,936`) | `2,841.8 ms` (`224,685,832`) | **`2,801.2 ms` (`221,355,046`)** | **`−6.44 %`** | **`−7.95 %`** | `−1.43 %` |
| `deep24 d22` **`8t`** (`2×`) | `7,700.5 ms` (`695,874,858`) | `7,942.9 ms` (`697,533,950`) | **`7,578.9 ms` (`664,446,554`)** | **`−1.58 %`** | **`−4.52 %`** | **`−4.58 %`** |
| `FFO #40–49` `1t` (`2×`) | `14,003.5 ms` (`1,070,469,669`) | `13,934.9 ms` (`1,070,364,016`) | `14,064.7 ms` (`1,070,051,126`) | `+0.44 %` | `−0.04 %` (`10/10` exact) | `+0.93 %` |
| `FFO #40–49` **`8t`** (`2×`, 2nd series) | `2,413.3 ms` (`1,201,100,132`) | `2,410.7 ms` (`1,202,126,966`, 1st) | **`2,282.1 ms` (`1,139,829,962`)** | **`−5.44 %`** | **`−5.10 %`** (`10/10` exact) | — |

  - **Deep EBF & `8t` scaling:** `deep24 d20→d22` `1t` EBF dropped from **`1.6786` (`Item 1`) → `1.6403` (`2B-opt`)**; `hold36 d18→d20` `1t` EBF dropped from **`1.6389` → `1.6248`**; `deep24` `1t → 8t` scaling rose from `4.19×` → **`4.56×`** (`d20`) and `4.39×` → **`4.45×`** (`d22`).
- **`mid-quality` (`300` positions from [midgame-exact.txt](../Stello.Net/tools/Stello.Benchmark/Data/midgame-exact.txt), `1t`, `--workers 1`, `--hash-bits 19`):**
  - `200 ms`: `Item 1` `0.54 ± 0.16` disc loss (`84.0 %` best, `5.0 %` solved; `24e` `0.54`, `15.0 %` solved) → **`2B-opt` `0.47 ± 0.15`** (**`−13 %` lower disc loss**, `85.0 %` best, `5.7 %` solved; `24e` `0.34 ± 0.20`, `88.0 %` best, `17.0 %` solved).
  - `1,000 ms`: `Item 1` `0.23 ± 0.10` (`91.3 %` best, `44.7 %` solved) vs **`2B-opt` `0.25 ± 0.11`** (`91.3 %` best, `44.3 %` solved; `24e` `0.02 ± 0.04`, `99.0 %` best).
- **Rejected sub-experiments during Item 2 (each isolated and cleanly reverted):**
  - **`2A-v1` (`128 B` 2-cache-line `5`-way seqlock, `64 MiB` at `hb=19`):** Cut deep nodes `−4.9 %..−9.1 %` but regressed wall time `+10..+17 %` (`1t`) / `+2..+8 %` (`8t`) due to 2-line accesses and the `64 MiB` DTLB/V-Cache cliff.
  - **`2A-v2-cost` (`cost`-primary replacement):** Regressed `8t` midgame (`+4.7 %` nodes `d20`, `+7.2 %` ms `d22`) vs depth-primary `2A-v2-Fr`.
  - **`2A-v2-locked` (`128` padded striped spinlocks):** `~4.5 %` slower `8t` NPS than lockless Hyatt-XOR `2A-v2-Fr`.
  - **`2B-strict-pc` (`req_sel = SEL_EXACT` inside `s.in_probcut`):** Regressed `+3.2 %..+6.2 %` ms by disabling selective TT reuse during ProbCut verification.
  - **`2B-ii` (wide-node `[alpha, beta]` narrowing):** Diagnostic measured `9,220` (`d18`)–`17,271` (`hold36 d20`) narrowing hits (`99.99 %` of compatible wide non-cuts), saving `−0.10 %` nodes (`−1.87 %` ms) with MPC off, but with MPC on regressed `+1.5 %..+7.1 %` nodes (`hold36 d20 +6.08 %` ms / `+7.13 %` nodes) due to narrow 1-centidisc selective edge effects.
  - **`2C` (`2.0 MiB` dedicated `pv_table`, `34.0 MiB` total):** The separate PV table saved `0/100` `mid100` / `0/24` `deep24` / `0/10` `FFO` nodes (`1t`) while costing `−1.0 %..−2.7 %` NPS.
  - **`2D-a1` / `2D-a2` (`look == 0` write suppression) & `2D-b` (skipping TT on 1-move nodes):** `2D-a1` sped MPC-off `d12` (`−3.15 %` ms, `+3.97 %` NPS) and `deep24 d22 1t` (`−1.49 %` nodes) but regressed `mid100 d12/d16` (`+1.69..+2.29 %` ms) and `deep24 d22 8t` (`+3.15 %` ms); `2D-a2` added `+6.8–7.1 %` nodes by hurting ProbCut `look == 0` probes; `2D-b` cut `0` nodes on `1t` midgame/`FFO` (`+0.61 %` ms `FFO 1t`, `+4.09 %` ms `deep24 d22 8t`).
  - **`2E` (`move[1]` measurement gate):** Diagnostic counted `later_cut_evals` oracle upper bound of only `0.216 %` (`deep24 d20`)–`0.260 %` (`d18`) of total nodes — insufficient to justify shrinking the verification hash.
  - **`2F` (`2F-m2` & `2F-exact` warm-root verified PV-walk starting depth on `table_`):** Although warm root hit rates reached `90.9–95.8 %` (`3.25 %–8.95 %` shallow time at `500 ms`), skipping shallow iterations starved response/sibling TT population in realistic `2-ply` turn play (`d18 2ply`: `2F-exact` `+14.81 %` ms / `+20.45 %` nodes, `2F-m2` `+1.98 %` ms / `+1.34 %` nodes; `500 ms 2ply` avg depth flat `+0.03` / `−0.14` ply).
- **Gate P4 Verification Matches (`Item 2` vs `Item 1`, `threads=1`, `--workers 8`, `hash-bits=19`, `book=off`):**

| Match | Time / Move | Starts (Games) | Score (95 % CI) | W / D / L | Elo (95 % CI) | LOS | Discs/g | Avg Depth (A / B) | First Solve (A / B) | NPS (A / B) | Wall Time |
|---|---:|---:|---|---|---|---|---|---|---|---|---|
| `Item 2` (`p4_2`) | 500 ms | 587 (`1,174`) | **50.5 %** (`48.9–52.1 %`) | `+473 =240 −461` | **+4** (`−8 to +15`) | `73.2 %` | `+0.1 ± 0.1` | `20.54 / 20.55` | `23.2 / 23.2` | `22.83M / 22.29M` | [28m 05s](benchmark-results/match_p4_2_vs_p4_1_500ms_1t.md) |
| `Item 2` (`p4_2`) | 2,000 ms | 300 (`600`) | **50.2 %** (`47.7–52.7 %`) | `+219 =164 −217` | **+1** (`−16 to +18`) | `55.2 %` | `0.0 ± 0.2` | `23.28 / 23.19` | `25.3 / 25.2` | `24.45M / 23.66M` | [52m 09s](benchmark-results/match_p4_2_vs_p4_1_2000ms_1t.md) |

  - **Decision:** Retained for memory (`32.0 MiB` vs `64.0 MiB`) and search efficiency (`1t` `deep24 d20→d22` EBF `1.6786 → 1.6403`, `8t` speedups); the playing-strength gate (lower 95 % CI > `50 %`) was not met (both `500 ms` `48.9–52.1 %` and `2 s` `47.7–52.7 %` intervals include `50 %`).

- **Post-review fixes (2026-11-27, implementing [Phase 4 items 1 and 2 review and fixes.md](Phase%204%20items%201%20and%202%20review%20and%20fixes.md)):**
  1. Fixed same-level lower-bound move preservation in [table.cpp](../Stello.Cpp/src/search/table.cpp) so a weaker fail-high never steals the move of an existing stronger lower bound, while a stronger fail-high or fresh exact search with a valid move adopts it (upper-only updates still supply a hint only when no lower bound exists). Added bidirectional checks + the `g01e48` 4-step reproducer (`table_same_level_weaker_fail_high_preserves_exact_move`) in [search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp). This improved move ordering across `52/100` midgame d10 signatures (`−1,449` net nodes, `g01e48` `23,212 → 23,208`, `105/105` exact move/score/kind/depth parity, `0` FFO #40–44 diffs) and reduced `persistent_engine_ages_full_table_across_game_positions` from `1,546,315 → 1,511,196` nodes (`−2.27 %`).
  2. Corrected `.NET` GC accounting (`SearchEngine.HashBytesPerSlot = 64`, `33,554,432` B at `hashBits = 19`) in [SearchEngine.cs](../Stello.Net/Stello.Engine/SearchEngine.cs), updated shared UI labels in [SettingsViewModel.cs](../Stello.Net/Stello.App/ViewModels/SettingsViewModel.cs) (`131,072`–`33,554,432` shared entries / `2 MiB`–`512 MiB`) while preserving saved preference keys and `GameSettings.HashBits`, updated [NewGuiFeaturesTests.cs](../Stello.Net/Stello.Net.Tests/NewGuiFeaturesTests.cs) & [NativeEngineTests.cs](../Stello.Net/Stello.Engine.Tests/NativeEngineTests.cs), and updated [docs/07-transposition-table.md](../docs/07-transposition-table.md), [docs/14-app-integration.md](../docs/14-app-integration.md), and [docs/15-gui-and-settings.md](../docs/15-gui-and-settings.md) (keeping historical releases clearly labeled).
  3. Updated the negative wipeout test in `phase4_1d_leaf_wipeout_recognition` ([search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp)) to Black `c1` vs White `b1 | d1 | h8` with `only_moves = a1`, verifying a true pass (`e1` for Black) evaluated as a depth-1 leaf (`>= 1` node).
  4. Corrected victim-replacement wording, removed the unverified `2C` PV-eviction claim, and recorded explicitly that Item 2 is retained for memory and search efficiency (`32 MiB`, deep EBF) rather than an unproven playing-strength gain.
- **Updated baselines & full verification matrix (all run after final code/test edit):**
  - Updated [stello-v3-signatures.txt](../Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt) (`105/105` identical moves, scores, kinds, and depths; `52` midgame node counts updated; `g01e48` `23,208`), [search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp) (`persistent_engine_ages_full_table_across_game_positions` `1,511,196`), [NativeEngineTests.cs](../Stello.Net/Stello.Engine.Tests/NativeEngineTests.cs), and [engine.test.mjs](../Stello.Cpp/tests/wasm/engine.test.mjs).
  - **All 5 C++ presets (`clang-release`, `clang-native`, `clang-sanitized`, `msvc-release`, `msvc-native`):** `0` warnings/errors, `3/3` ctests passed each (`65/65` `stello_tests` including `table_same_level_weaker_fail_high_preserves_exact_move`).
  - **`.NET` Release + `windows-ffi` + WASM ST/MT:** `0 Warning(s), 0 Error(s)` (`-m:1`); `20/20` WASM Node tests (`3.58 s`); `Stello.Engine.Tests` `521/521`, `Stello.Net.Tests` `127/127`, `Egaroucid.Engine.Tests` `118 passed, 0 failed, 8 skipped` (`TaggedV30_*`).
  - **`zmm` audit (`llvm-objdump -d`):** `0` `zmm` instructions across `windows-ffi\stello_engine.dll`, `clang-release\{stello-cpp.exe, stello_engine.dll}`, `clang-native\stello-cpp.exe`, and `msvc-release\stello-cpp.exe`.

### 5. Item 3 — Dedicated NWS Shallow Kernels & Midgame Ordering / Resolution Experiments

- **Stage 0 diagnostic findings (`#ifdef STELLO_ITEM3_DIAG` on `bb8bded`, cleanly reverted before edits):**
  - **Shallow NWS share (`deep24 d20`, `1t`, `selective=on`, `168,154,424` counted nodes; diagnostic `sum = visits + leaf + order = 166,693,220`):** `NWS` leaf evals (`105,718,224`) plus `look <= 2` `NWS` internal visits (`41,494,610` `look=0` + `10,066,646` `look=1` + `4,591,637` `look=2` = `56,152,893`) accounted for **`161,871,117 / 166,693,220 = 97.11 %`** of `sum` (`56,152,893 / 58,570,258 = 95.87 %` of all `search_inc` visits). ProbCut internal work (`(visits + leaf + order) / sum`) grew from **`80.46 %`** at `d16` (`17.80M / 22.12M`) → **`87.64 %`** at `d18` (`53.09M / 60.57M`) → **`92.19 %`** at `d20` (`153.67M / 166.69M`).
  - **Rejecting `3C` (`[g, beta]` PVS re-search) on frequency/subtree-node evidence:** Across `deep24 d16/d18/d20` (`selective=on`), **`98.50 %` (`d16`), `98.93 %` (`d18`), and `99.46 %` (`d20`, `3,119 / 9,237` = `33.8 %` of fail-high calls producing `36,720,907 / 36,921,240` `rnodes`)** of selective PVS re-search subtree nodes had `g = alpha + 1` because `try_probcut_inc` returns fail-hard `*cut = beta = alpha + 1`, leaving no headroom for `[g, beta]` window narrowing; all `6,118` larger-overshoot calls (`g - alpha >= 2`) at `d20` combined consumed `200,333` re-search nodes (`0.54 %` of re-search nodes, `0.12 %` of `166.69M` total work; wall-clock time was not measured separately).
  - **Ordering audit (`4,881`-node `d18` `look >= 6` sample):** Legacy weights `(35, 17, 269)` achieved `NWS R1 = 64.34 %, MRR = 0.7848` and `PV R1 = 47.15 %, MRR = 0.6652`. Grid search capped out at `+0.36 %` NWS R1 / `+0.0003` PV MRR; `edge_stability` (`25..400`) added `+0.00 % R1 / +0.0000 MRR`; and `W_HASH` child-TT bonus monotonically hurt (`64.34 % → 62.33 %` NWS R1).
- **Kept implementation (`3A-1` `m4` in [kernel.hpp](../Stello.Cpp/src/search/kernel.hpp), [engine_impl.hpp](../Stello.Cpp/src/search/engine_impl.hpp), and [time.hpp](../Stello.Cpp/src/search/time.hpp)):**
  - Added 5-mask static cell priority table `STATIC_CELL_PRIORITY` (corners `0x8100000000000081`, center 4×4 `0x00003C3C3C3C0000`, edges/outer-mid `0x3C3CC3C3C3C33C3C`, C-squares `0x4281000000008142`, X-squares `0x0042000000004200`).
  - Added `Kernel<Tier>::eval1_nws` (`look == 0` NWS keeping pass, 1-move forced extension, leaf wipeout check, `raw_skip_threshold`, and `hash_get` while skipping `hash_put` and `O(n²)` move sorting), `Kernel<Tier>::eval2_nws` (`look == 1` NWS keeping pass, prefetch, `hash_get`, and `hash_put`), and a `look == 2 && beta - alpha == 1` `STATIC_CELL_PRIORITY` loop in `search_inc`.
  - Recalibrated `TimePerGame` WLD admission multiplier in `estimate_wld_ms` (`mid_nps * 3.5 → mid_nps * 2.0`, calibrating midgame-to-endgame NPS without changing hard deadlines; not exercised by the `TimePerMove` strength matches), restoring `< 20 s` budget compliance in `selective_endgame_progress_and_time_per_game_tests` on `g01e30`.
- **Interleaved `A/B/B/A` benchmarks (`3A-1` `m4` vs `Item 2` `bb8bded`, `--hash-bits 19`, `--cpu v4`):**

| Suite (`sel=on` unless noted) | `Item 2` (`bb8bded`) | **`3A-1` (`m4`)** | Time Δ | Nodes Δ |
|---|---:|---:|---:|---:|
| `deep24 d12` (`1t`, `sel=off`, `0/24` diffs) | `12,192.6 ms` (`169.59M`) | **`6,463.7 ms`** (`171.49M`) | **`−46.99 %`** | `+1.12 %` |
| `mid100 d16` (`1t`) | `4,354.5 ms` (`58.00M`) | **`2,920.8 ms`** (`69.63M`) | **`−32.93 %`** | `+20.06 %` |
| `deep24 d16` (`1t`) | `1,717.6 ms` (`22.56M`) | **`1,112.1 ms`** (`26.97M`) | **`−35.25 %`** | `+19.55 %` |
| `hold36 d18` (`1t`) | `4,798.3 ms` (`65.63M`) | **`3,109.5 ms`** (`76.70M`) | **`−35.20 %`** | `+16.86 %` |
| `deep24 d18` (`1t`) | `4,645.3 ms` (`61.38M`) | **`2,899.8 ms`** (`72.07M`) | **`−37.58 %`** | `+17.43 %` |
| `deep24 d20` (`1t`) | `12,436.4 ms` (`168.15M`) | **`7,936.9 ms`** (`197.01M`) | **`−36.18 %`** | `+17.16 %` |
| `hold36 d20` (`1t`) | `12,673.7 ms` (`172.93M`) | **`7,898.7 ms`** (`196.25M`) | **`−37.68 %`** | `+13.49 %` |
| `deep24 d22` (`1t`, `1×`) | `33,084.0 ms` (`451.73M`) | **`19,530.3 ms`** (`494.60M`) | **`−40.97 %`** | `+9.49 %` |
| `deep24 d20` **`8t`** | `2,866.8 ms` (`237.59M`) | **`1,720.5 ms`** (`253.42M`) | **`−39.99 %`** | `+6.66 %` |
| `deep24 d22` **`8t`** | `7,402.8 ms` (`671.98M`) | **`4,578.4 ms`** (`717.61M`) | **`−38.15 %`** | `+6.79 %` |

  - **Deep EBF (`1t` `deep24 d20→d22`):** Dropped from **`1.6391` (`bb8bded`) → `1.5844` (`3A-1`)** as static-priority node inflation shrinks from `+20 %` (`d16`) down to `+9.49 %` (`d22`) and `+6.66–6.79 %` (`8t`).
  - **`mid-quality` ([midgame-exact.txt](../Stello.Net/tools/Stello.Benchmark/Data/midgame-exact.txt), `300` positions, `--workers 4`):** `200 ms`: `Loss 0.5067 ± 0.1575` (`85.00 %` best, `5.00 %` solved, `187.3 ms`); `1,000 ms`: `Loss 0.2600 ± 0.1141` (`91.33 %` best, `45.00 %` solved, `875.6 ms`; `24e` `0.0400 ± 0.0552`, `98.00 %` best, `91.00 %` solved).
- **Rejected Stage `3A` & `3B` experiments (each isolated and cleanly reverted):**
  - **`3A-1` ablations (`m3`/`m5`/`m7`/`m8`):** Skipping `hash_put` in `eval2_nws` (`m3`, `+27–31 %` nodes, `+5–8 %` slower), writing TT in `eval1_nws` (`m5`, `+821 ms` slower at `d22 1t`), and skipping `hash_get` in `eval1_nws` (`m7`/`m8`, `+940 ms` / `+30M` nodes at `d22 1t`) all lost to `m4`.
  - **`3A-1d` (`look == 3` NWS static priority vs `m4`):** `deep24 d18` `+0.84 %` ms (`+2.74 %` nodes), `d20` `−1.59 %` ms, `hold36 d20` `−3.13 %` ms, `deep24 d22` `+0.01 %` ms (`+0.72 %` nodes).
  - **`3A-2` (deep PV `1–2`-ply shortlist ordering, 4 modes vs `m4`):** All 4 variants failed consistency across `deep24`/`hold36` (`d20`: `m1 −0.21 % / +1.94 %`, `m2 −0.81 % / +0.77 %`, `m3 +2.11 % / +0.59 %`, `m4 +1.11 % / −0.99 %`).
  - **`3A-3` (Takizawa stale `hash_move` guard on NWS `look >= 4`, `gap=2/3` vs `m4`):** Improved `d20` (`−0.78 % / −3.42 %` and `−0.32 % / −3.96 %`) but regressed `deep24 d22` on both time and nodes (`gap2`: `+1.45 %` ms / `+1.11 %` nodes; `gap3`: `+0.93 %` ms / `+1.22 %` nodes; EBF worsened `1.5844 → 1.609`).
  - **`3B` (coarser heuristic search resolution `Q ∈ {25, 50, 100}` ± `pc_align` vs `m4`):** Verified `eval_raw_skip_threshold_search_exact` `100 %` exact across `Q = 25, 50, 100` (`1 passed, 0 failed`). Speedups on `sel=off` (`q100`: `−7.34 %` `deep24 d12`, `−7.30 %` `hold36 d12`, `−9.14 %` `deep4 d14`) and `sel=on` (`q100`: `−15.22 %` `d20 1t`, `−7.97 %` `d22 1t`, `−16.06 % / −15.48 %` `8t`; `q50a`: `−15.15 %` `d20 1t`, `−11.97 %` `d22 1t`; `q100a`: `−37.53 %` `d20 1t`, `−19.71 %` `d22 1t`, `−29.14 % / −26.33 %` `8t`) looked promising, and `mid-quality` stayed within CIs (`200 ms`: `q100 0.4333 ± 0.1353`, `q50a 0.5133 ± 0.1533`, `q100a 0.5267 ± 0.1572`), but paired `500 ms` matches vs `3A-1` (`q1`) exposed that `pc_align` hurt playing strength (`q100a`: `231/500 = 46.2 %`, `−26` Elo, CI `43.2–49.2 %`, LOS `0.6 %`; `q50a`: `249.5/500 = 49.9 %`, `−1` Elo, CI `46.8–53.0 %`) and full `1,174`-game `q100 vs q1` finished at **`597.0/1,174` (`50.85 %`, paired 95 % CI `48.79–52.91 %`, Elo `+5.9` [`−8.4..+20.2`], LOS `79.1 %`)**, failing the `lower 95 % CI > 50 %` gate; cleanly reverted.
- **Gate P4 Verification Matches (`p4_item3` `3A-1` vs `p4_item2` `bb8bded`, `threads=1`, `--workers 8`, `hash-bits=19`, `book=off`):**

| Match | Time / Move | Starts (Games) | Score (95 % CI) | W / D / L | Elo (95 % CI) | LOS | Discs/g | Avg Depth (A / B) | First Solve (A / B) | NPS (A / B) | Wall Time |
|---|---:|---:|---|---|---|---|---|---|---|---|---|
| `Item 3` (`p4_item3`) | 500 ms | 587 (`1,174`) | **53.5 %** (`51.5–55.6 %`) | `+499 =259 −416` | **+25** (`+10 to +39`) | **`100.0 %`** | `+0.4 ± 0.2` | `20.61 / 21.49` | `23.2 / 23.3` | `23.40M / 31.09M` | [28m 00s](benchmark-results/match_p4_item3_vs_item2_500ms.md) |
| `Item 3` (`p4_item3`) | 2,000 ms | 300 (`600`) | **54.1 %** (`51.1–57.1 %`) | `+247 =155 −198` | **+28** (`+8 to +50`) | **`99.6 %`** | `+0.3 ± 0.2` | `23.20 / 24.20` | `25.3 / 25.5` | `24.01M / 32.25M` | [52m 16s](benchmark-results/match_p4_item3_vs_item2_2000ms.md) |

  - **Decision:** **Accepted (Gate P4 passed at both `500 ms` and `2 s`)** — `+25` Elo (`53.5 %`, CI `51.5–55.6 %`) at `500 ms` and `+28` Elo (`54.1 %`, CI `51.1–57.1 %`, `+34.3 %` NPS) at `2 s`. Note that `20.61 → 21.49` and `23.20 → 24.20` reflect **mean reported heuristic depth** via [BookMatch.cs](../Stello.Net/Stello.Engine/BookMatch.cs) (which includes partial root iterations and selective terminal passes), not proof of an extra fully completed ordinary iteration.
- **Post-review cleanup ([Phase 4 item 3 review and fixes.md](Phase%204%20item%203%20review%20and%20fixes.md)):**
  - Upgraded `phase4_3a1_nws_kernels_parity` ([search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp)) so reference full-window scores run TT-disabled (`hash_get_height = hash_put_height = 0`), non-cutting scouts verify `nodes > 1`, `evaluations > 0`, strict fail-high/low bounds (`alpha < g <= v` / `v <= g <= alpha`), and independent horizon legality/score verification on fail-highs (plus cold-table, non-cutting one-sided bound, unusable hint depth/selectivity, separate 1-node exact-hit, and the concrete `g01e48` `look=0` `Upper(-173)` `[-194, -193]` regression cases).
  - Moved `estimate_wld_ms` into [time.hpp](../Stello.Cpp/src/search/time.hpp) behind `should_admit_wld` called by `engine_impl.hpp`, and added deterministic admit/skip tests (`wld_admission_decision_tests` exercising `240 ms` vs `200 ms` skip and `300 ms` admit caps) while retaining `selective_endgame_progress_and_time_per_game_tests` as the wall-clock smoke test.
  - Restored custom-model midgame fixed-depth ProbCut testing (`Selective = true` at `100 %` / `150 %` vs `Selective = false` on `g01e48`) in `ProbCutPercent_IsForwardedAcrossFfi` ([NativeEngineTests.cs](../Stello.Net/Stello.Engine.Tests/NativeEngineTests.cs)).
  - Updated [docs/05-move-ordering.md](../docs/05-move-ordering.md) and [docs/06-midgame-search.md](../docs/06-midgame-search.md) to document one-unit-window `look = 0, 1, 2` static priority scouts separately from the generic shallow path (`0` changes to [stello-v3-signatures.txt](../Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt)).
- **Updated baselines & full verification matrix (all run after final code/test edits):**
  - Updated [stello-v3-signatures.txt](../Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt) (`105/105` identical moves, kinds, and depths; `5/5` exact FFO `#40–44` scores with `4/5` node counts updated `+91` net; `100` midgame `d10` node counts updated `+653,331` net with `3` MPC `Score` shifts [`g05e42 287→112`, `g14e36 325→375`, `g18e30 4093→4293`], 100 % exact under `selective=off`), [search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp) (`persistent_engine_ages_full_table_across_game_positions` `1,698,407`; updated `table_same_level_weaker_fail_high_preserves_exact_move` Step 2 window to `[-6401, -6399]`; added `phase4_3a1_nws_kernels_parity`), [NativeEngineTests.cs](../Stello.Net/Stello.Engine.Tests/NativeEngineTests.cs) (`UpperBoundEqualityCutoff_IsUsedByDefault` `34,841`; `WrittenModel()` `Selective = false`; added `ProbCutPercent_IsForwardedAcrossFfi`), and [engine.test.mjs](../Stello.Cpp/tests/wasm/engine.test.mjs) (`g01e48` `34,841`).
  - **All 5 C++ presets (`clang-release`, `clang-native`, `clang-sanitized`, `msvc-release`, `msvc-native`):** `0` warnings/errors, `3/3` ctests passed each (`66/66` `stello_tests`, `stello_cli_version`, `stello_cli_microbench`).
  - **`.NET` Release + `windows-ffi` + WASM ST/MT (`Stello.Net/Stello.Net.slnx`):** `0 Warning(s), 0 Error(s)` (`-m:1`); `20/20` WASM Node tests (`3.68 s`); `Stello.Engine.Tests` `521/521`, `Stello.Net.Tests` `127/127`, `Egaroucid.Engine.Tests` `118 passed, 0 failed, 8 skipped` (`TaggedV30_*`).
  - **`zmm` audit (`llvm-objdump -d`):** `0` `zmm` instructions across `windows-ffi/stello_engine.dll`, `clang-release/{stello-cpp.exe, stello_engine.dll}`, `clang-native/stello-cpp.exe`, and `msvc-release/stello-cpp.exe`.

### Phase 4 Item 4: Midgame ETC Parent Store & Recursive Multi-ProbCut (2026-11-28)
- **Stage 0 instrumentation & domain audits (cleanly reverted after measurement):**
  - **4A ETC & ESC (`deep24 d20`, `197.01M` nodes):** `deep_calls = 681,197` (`425,299` at `l4`), `8,485,300` child probes, `29,770` cutoffs (`12,459` on `hash_move`, `17,311` on other children; `24,196` at `l4`), `153,679` fail-low children (`288` `all_done_cut`), and `13` exact / `2,952` lower PV raises (`0.435 %` of `deep_calls`). On White odd-empty `parity24 d18`, ESC thresholds fired `410,769` times with `16,443` `stab <= alpha`, **`10,721` `eval > stab`**, and **`1,956` `stab <= alpha` while `best > alpha`** (even `exact60 d14` hit `eval > stab = 2`), ruling out physical disc-stability cutoffs inside the heuristic centidisc search.
  - **4B ProbCut (`deep24 d20` + nonselective `204`-probe `d14` audits):** `4,967,104` skipped `in_probcut` calls (`3,696,113` at `d3`), `1,542,035` NWS vs `15,649` PV calls; signed distance `[0, +1)` discs rejected `86,475` high probes (`70.6–85.7 %` true nonselective cut rate), `[+1, +2)` low cut `8,815 / 66,555` (`13.2 %`), and default `d3..d10` accepted false-cut rate measured `1.5 %` (`1/68`, `deep24 d14`) and `2.9 %` (`2/68`, `parity24 d14`, max error `0.88 d`).
- **Kept implementation (`4a-1 + 4b-1a` + `time.hpp` WLD admission recalibration in [abort.hpp](../Stello.Cpp/src/search/abort.hpp), [engine.hpp](../Stello.Cpp/src/search/engine.hpp), [ybwc.hpp](../Stello.Cpp/src/search/ybwc.hpp), [ybwc.cpp](../Stello.Cpp/src/search/ybwc.cpp), [ybwc_impl.hpp](../Stello.Cpp/src/search/ybwc_impl.hpp), [endgame/search_impl.hpp](../Stello.Cpp/src/endgame/search_impl.hpp), [engine_impl.hpp](../Stello.Cpp/src/search/engine_impl.hpp), and [time.hpp](../Stello.Cpp/src/search/time.hpp)):**
  - **`4a-1` (parent TT store on ETC cutoff):** On an ETC refutation in `search_inc_deep` (`-entry->upper >= beta`), stores the parent's lower bound in the unified TT with `cost = 0` when `hash_put` is enabled.
  - **`4b-1a` (recursive midgame ProbCut capped at 1 extra level):** Replaced `bool in_probcut` with `uint8_t probcut_level{0}` managed by `ProbCutGuard` (`++level` / `--level`) and propagated through YBWC `TaskSetup` / `split_task`. `Kernel<Tier>::search_inc` enables Multi-ProbCut when `s.probcut_level < PROBCUT_MAX_LEVEL` (`2`), while outer endgame selective MPC in `end_window` / `end_deep` requires `s.probcut_level == 0` (non-recursive) and `try_end_probcut` intentionally enters inner `search_inc` at level `1` (reviewed & validated below).
  - **Recalibrated `TimePerGame` WLD & Exact admission ([time.hpp](../Stello.Cpp/src/search/time.hpp) & [engine_impl.hpp](../Stello.Cpp/src/search/engine_impl.hpp)):** Under recursive ProbCut, `last_iter_nodes` at `empties - 8` drops sharply relative to exact work (`g01e30` `d22`: `7.37M → 0.48M` cumulative and `2.92M → 64.9k` last-iteration delta; initial Stage-4-agnostic floor `total_nodes / 2` × `96.0 * 1.95^(empties − 24)` left `g01e30 < 20 s` intact but over-estimated affordable wins such as `g46e28`). Follow-up calibration replaced it with post-stage-4 `estimate_wld_ms_after_stage4` (`stage4_ms` × `4` when `|stage4_score| >= 6`, `12` when `< 6`), `should_admit_wld_after_stage4`, and `should_admit_exact_after_wld` + solver hard caps (`TimePerGame`-only; `TimePerMove`, `FixedDepth`, `Solve`, and `stello-v3-signatures.txt` unaffected).
- **Interleaved `A/B/B/A` benchmarks (`Cand A` = `4a-1 + 4b-1a` vs `Item 3` `0a02d7d`, `--hash-bits 19`, `--cpu v4`):**

| Suite (`sel=on` unless noted) | `Item 3` (`0a02d7d`) | **`Cand A` (`4a-1 + 4b-1a`)** | Time Δ | Nodes Δ |
|---|---:|---:|---:|---:|
| `deep24 d12` (`1t`, `sel=off`, `0/24` diffs) | `6,463.7 ms` (`171.49M`) | **`6,739.7 ms`** (`171.23M`) | — | `−0.15 %` |
| `deep24 d16` (`1t`) | `1,178.8 ms` (`26.97M`) | **`557.2 ms`** (`12.48M`) | **`−52.73 %`** | **`−53.74 %`** |
| `deep24 d18` (`1t`) | `2,906.5 ms` (`72.07M`) | **`994.8 ms`** (`22.58M`) | **`−65.77 %`** | **`−68.67 %`** |
| `deep24 d20` (`1t`) | `7,893.8 ms` (`197.01M`) | **`1,825.4 ms`** (`41.76M`) | **`−76.88 %`** | **`−78.80 %`** |
| `hold36 d20` (`1t`) | `8,019.6 ms` (`196.25M`) | **`2,216.1 ms`** (`50.66M`) | **`−72.37 %`** | **`−74.18 %`** |
| `parity24 d20` (`1t`) | `8,668.9 ms` (`211.60M`) | **`3,046.4 ms`** (`70.93M`) | **`−64.86 %`** | **`−66.48 %`** |
| `deep24 d22` (`1t`, `1×`) | `19,620.5 ms` (`494.60M`) | **`3,384.1 ms`** (`77.94M`) | **`−82.75 %`** | **`−84.24 %`** |
| `deep24 d20` **`8t`** | `1,854.4 ms` (`270.00M`) | **`633.7 ms`** (`67.51M`) | **`−65.83 %`** | **`−75.00 %`** |
| `deep24 d22` **`8t`** | `4,276.0 ms` (`669.65M`) | **`1,125.4 ms`** (`126.96M`) | **`−73.68 %`** | **`−81.04 %`** |

  - **Deep EBF (`1t` `deep24`):** Dropped across `d16→d18→d20→d22` from **`1.635 / 1.653 / 1.585` (`0a02d7d`) → `1.345 / 1.360 / 1.366` (`Cand A`)**.
  - **`mid-quality` ([midgame-exact.txt](../Stello.Net/tools/Stello.Benchmark/Data/midgame-exact.txt), `300` positions, `--workers 4`):** `Cand A` improved both budgets vs `0a02d7d` (`ctrl`): `200 ms` `Loss 0.4933 ± 0.1580` (`85.67 %` best, `7.33 %` solved, `194.4 ms`) vs `0.5200 ± 0.1612` (`85.00 %` / `5.33 %`); `1,000 ms` **`Loss 0.2200 ± 0.1008` (`92.67 %` best, `48.00 %` solved, `24e` `0.0200` / `99.00 %` best / `93.00 %` solved)** vs `0.2533 ± 0.1135` (`91.67 %` / `45.00 %`).
- **Rejected Stage 1–4A experiments (each tested isolated and cleanly reverted):**
  - **`4A` ETC rejections:** `4a-2` fail-low child skip (`+1.77 %` ms `d18`), `4a-3` 2-pass prefetch (`0 %` N, `+5.03 %` ms `d22 1t`), `4a-4a` `look >= 5` ETC (`+1.32 %` N `d12`), `4a-4b` hash-move before ETC (`+6.11 %` N `d12`), `4a-5` PV `alpha` raise (`+4.87 %` N / `+7.92 %` ms on `d22 1t`), and `4a-combo` (`+4.59 %` N / `+6.27 %` ms).
  - **`4B` ProbCut rejections & deferrals:** `4b-1b` depth-4 `1.20x` recursive ProbCut (`400`g `500 ms` Match S2 tie `203.5/400 = 50.9 %` vs `4b-1a`, while leaving `d22` `~75 %` slower than `4b-1a`: `5.94 s` vs `3.35 s`), `4b-2a/b/c` static pre-filter adjustments (`+1.7..+10.9 %` N on `parity24`/`deep24`), `4b-3` non-PV-only ProbCut (`0 %`), `4b-4` depth-3 static ProbCut (`d = 3, s = 0` via `d3_s0_errors`, `+17.3 %` ms `parity24 d18`), and `4b-5` adaptive `s-2` on far `>=+8d` NWS (`1.25 %` over `Cand B` on `d22 1t`, regressed `+12.2 %` ms on `parity24 d20`). The unified-TT MPC `(a, b, c, d, e)` refit was **deferred** (not run or rejected in Item 4B; scheduled in Phase 6 Item 3).
  - **`4C` ID / aspiration / PV extension rejections:** **`4C-1` (`+2`-ply ID) + `4C-2a` (same-parity aspiration)** (`Cand B`; `+2`-ply ID was not tested alone) sped up fixed-depth runs (`deep24 d22 1t −86.47 %` ms vs CTRL) with `0/24` `d12 sel=off` diffs, but **lost `400`-game `500 ms` Match S3 (`186/400 = 46.5 %`, `−24` Elo [`−48..−1`], LOS `2.2 %`)** and regressed `1,000 ms` `mid-quality` (`0.2467` vs `0.2200`); hypothesis: mid-iteration hard-abort quantization under `EBF ~1.37` left `BookMatch.cs` mean reported `MidgameDepth` nearly unchanged (`25.93` vs `25.80`, where `BookMatch.cs` averages reported midgame & terminal depths) with worse move ordering. Isolated abort-safe same-parity aspiration on `+1`-ply ID (`cand-a-asp`) sped up fixed-depth (`deep24 d22 1t −4.22 %`, `8t −13.44 %`) with `0/24` parity, yet **failed Match S4 vs `Cand A` (`198.5/400 = 49.6 %`, `−3` Elo [`−24..+19`], LOS `40.5 %`)** and slightly worsened `mid-quality` (`200 ms 0.5133`, `1,000 ms 0.2400`). **PV endgame extension** (`4C-3a/b`, `empties <= 10/12`) regressed `1,000 ms` `mid-quality` across Loss (`0.3067`/`0.2867` vs `0.2533`), BestMoveRate (`89.67 %`/`90.33 %` vs `91.67 %`), and SolvedRate (`43.33 %`/`43.67 %` vs `45.00 %`).
- **Gate P4 Verification Matches (`p4_item4` `Cand A` vs `p4_item3` `0a02d7d`, `threads=1`, `--workers 8`, `hash-bits=19`, `book=off`):**

| Match | Time / Move | Starts (Games) | Score (95 % CI) | W / D / L | Elo (95 % CI) | LOS | Discs/g | Avg Depth (A / B) | First Solve (A / B) | NPS (A / B) | Wall Time |
|---|---:|---:|---|---|---|---|---|---|---|---|---|
| `Item 4` (`p4_item4`) | 500 ms | 587 (`1,174`) | **59.9 %** (`57.9–62.0 %`) | `+568 =271 −335` | **+70** (`+55 to +85`) | **`100.0 %`** | `+0.8 ± 0.2` | `21.36 / 25.47` | `23.2 / 23.6` | `30.00M / 46.92M` | [27m 59s](benchmark-results/match_p4_item4_vs_item3_500ms.md) |
| `Item 4` (`p4_item4`) | 2,000 ms | 300 (`600`) | **56.2 %** (`53.4–59.0 %`) | `+244 =186 −170` | **+43** (`+24 to +63`) | **`100.0 %`** | `+0.5 ± 0.2` | `24.19 / 28.72` | `25.4 / 25.7` | `32.20M / 54.50M` | [52m 32s](benchmark-results/match_p4_item4_vs_item3_2000ms.md) |

  - **Decision:** **Accepted (Gate P4 passed decisively at both `500 ms` and `2 s`)** — `+70` Elo (`59.9 %`, CI `57.9–62.0 %`) at `500 ms` and `+43` Elo (`56.2 %`, CI `53.4–59.0 %`, `+4.53` mean reported depth, `+69.3 %` NPS) at `2 s`.
- **Updated baselines, deterministic tests, & full verification matrix (all run after final code/test edits):**
  - Updated [stello-v3-signatures.txt](../Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt) (`105/105` identical moves, kinds, and depths; `5/5` exact FFO `#40–44` scores and node counts **unchanged**; `100` midgame `d10` node counts updated `−681,009` net with `4` selective-on MPC `Score` shifts [`g06e36 887→487`, `g10e26 525→793`, `g14e36 375→325`, `g20e48 118→425`], `100 %` exact under `selective=off`), [search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp) (`persistent_engine_ages_full_table_across_game_positions` `1,698,407 → 1,241,568`; updated `wld_admission_decision_tests`; added `etc_cutoff_stores_parent_tt_entry_with_zero_cost` and `probcut_recursion_guard_limit_and_endgame_isolation`), [NativeEngineTests.cs](../Stello.Net/Stello.Engine.Tests/NativeEngineTests.cs) (`UpperBoundEqualityCutoff_IsUsedByDefault` `31,426`), and [engine.test.mjs](../Stello.Cpp/tests/wasm/engine.test.mjs) (`g01e48` `31,426`).
  - **All 5 C++ presets (`clang-release` `38.34 s`, `clang-native` `37.69 s`, `msvc-release` `42.52 s`, `msvc-native` `42.25 s`, `clang-sanitized` ASan+UBSan `79.48 s`):** `0` warnings/errors, `3/3` ctests passed each (`69/69` `stello_tests`, `stello_cli_version`, `stello_cli_microbench`).
  - **`.NET` Release + `windows-ffi` + WASM ST/MT (`Stello.Net/Stello.Net.slnx`):** `0` failures (`Stello.Engine.Tests` `521/521`, `Egaroucid.Engine.Tests` `118 passed, 0 failed, 8 skipped`, `Stello.Net.Tests` `127/127`).
  - **WASM Node tests (`engine.test.mjs` + `engine-mt.test.mjs`):** `20/20` passed (`3.58 s`).

### Phase 4 Item 4 Review & Follow-up Fixes (2026-11-28)
Addressed all four findings from [Phase 4 item 4 review and fixes.md](Phase%204%20item%204%20review%20and%20fixes.md) against `baf118c`:
1. **`try_end_probcut` isolation trial (mixed nesting kept & documented):**
   - **600 paired `24`-empty boundary probes (`midgame-exact.txt`, stages `{1, 2, 4}`, windows `[exact − 1, exact]` and `[exact, exact + 1]`):** `61/600` cutoff decisions changed (`20 / 20 / 21`); `baf118c` (`lvl 0→1`) produced `197` cuts, `88` wrong (`22` hi / `66` lo), `429,625` nodes (`g27e24` stage 4 `[25, 26]` = `25` in `4,392` N; `g28e24` stage 4 `[5, 6]` = `5` in `2,458` N), while isolated (`lvl 1→2`) produced `140` cuts, `60` wrong (`15` hi / `45` lo), **`5,201,503` nodes (`12.1×`)** (`g27e24` = `none` in `17,810` N; `g28e24` = `none` in `5,121` N).
   - **`mid-quality` (`300` pos, `--workers 4`):** isolation regressed `200 ms` (`Loss 0.5333 ± 0.1617`, `Best 84.33 %`, `Solved 5.33 %` vs `baf118c` `0.4933 ± 0.1580`, `85.67 %`, `7.00 %`) and `1,000 ms` (`Solved 45.00 %` [`28e: 4 %`, `26e: 41 %`, `24e: 90 %`] vs `baf118c` `47.33 %` [`28e: 7 %`, `26e: 42 %`, `24e: 93 %`]).
   - **400-game `500 ms` paired match (`iso` vs `baf118c`, `1t`, `--workers 8`, `hb=19`):** `iso` scored **`193 / 400` (`48.2 %`, paired 95 % CI `46.1–50.4 %`)**, `+137 =112 −151`, LOS `5.8 %`, `MidgameDepth` `25.79 → 25.56`, `FirstSolve` `23.5 → 23.3`, `NPS` `50.42M → 44.19M` (isolation used `12.1×` nodes on the targeted `600`-probe verifier panel, not across whole games; incumbent kept rather than claiming a proven strength loss).
   - **Decision:** Keep intentional `try_end_probcut` inner midgame ProbCut (`probcut_level` `1 < 2`) while outer `end_window`/`end_deep` MPC entry stays gated on `probcut_level == 0`; documented in [endgame/search_impl.hpp](../Stello.Cpp/src/endgame/search_impl.hpp) and pinned in `probcut_recursion_guard_limit_and_endgame_isolation` ([search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp)).
2. **Post-stage-4 `TimePerGame` WLD & Exact admission calibration:**
   - Audited `midgame-exact.txt` at `15,000 ms` (`300` pos) and `30,000 ms` (`200` `26/28`-empty pos), split 50/50 into `cal` (`250`) and held-out `val` (`250`), plus `18` `30`-empty boards in `midgame-random.txt` (`120,000 ms`) and witnesses `g46e28` (`15s` `76 ms` vs `baf` `6,940 ms` skip; `21s` `71 ms` vs `7,634 ms` skip) and `g01e30` (`120s` `stage4=2,778 ms`, `score=+18`, `408 ms` WLD vs `baf` `34,307 ms` skip). The held-out `150/155` vs `147/155` WLD result below supports the WLD admission predictor specifically (the separate `8×` post-WLD Exact heuristic was not independently calibrated on post-WLD exact-pass completions).
   - Median `wld_ms / stage4_ms` on proved cases was `0.46` (`24e`), `0.70` (`26e`), and `0.61` (`28e`); every `|stage4_score| >= 6` proved within `<= 1,060 ms`, whereas all WLD timeouts (`g62e28@15s`, `g62e28@30s`, `g45e28@30s`, `g91e28@30s`) had `|stage4_score| <= 4`:

| Policy (`stages_done == 1`) | `cal` Captured (of `161`) | `cal` Timeout Waste | `val` Captured (of `155`) | `val` Timeout Waste | `30e` (`18` bds) | `g46e28` (`15s`/`21s`) | `g01e30` (`120s`) |
|---|---:|---:|---:|---:|---:|---:|---:|
| `baf118c` baseline (`96 × 1.95^(e−24)`) | `153/161` (`8` missed) | `8,092 ms` (`1`) | `147/155` (`8` missed) | `8,092 ms` (`1`) | `0/1` | `0/2` | `0/1` |
| **Cand 2A (shipped):** `st4 × (12 if \|s\|<6 else 4)` | **`160/161`** (`1` missed) | `8,092 ms` (`1`) | **`150/155`** (`5` missed) | `8,092 ms` (`1`) | **`1/1`** | **`2/2`** | **`1/1`** |
| Cand 2B (`baf` + `mid_hard/2` rejected trial) | `157/161` (`4` missed) | `13,147 ms` (`6`) | `153/155` (`2` missed) | `10,619 ms` (`4`) | `1/1` | `2/2` | `1/1` |
| Cand 2C (`2A` + `400 ms` rejected trial) | `161/161` (`0` missed) | `8,492 ms` (`2`) | `152/155` (`3` missed) | `9,692 ms` (`5`) | `1/1` | `2/2` | `1/1` |

   - Replaced `estimate_wld_ms` / `should_admit_wld` in [time.hpp](../Stello.Cpp/src/search/time.hpp) with `estimate_wld_ms_after_stage4`, `should_admit_wld_after_stage4`, and `should_admit_exact_after_wld` (`8 × max(stage4_ms, wld_ms)` for `e >= 28`) plus solver hard caps in [engine_impl.hpp](../Stello.Cpp/src/search/engine_impl.hpp). Added `g46e28` `15s` affordable-win regression, deterministic boundary checks (`wld_admission_decision_tests`), and controlled-clock exhaustion/WLD-abort Heuristic-fallback checks in [search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp) (retaining `g01e30 < 20 s`).
3. **Worker `probcut_level` boundary test & `d14` nonselective midgame false-cut audit:**
   - Added deterministic `phase4_ybwc_split_propagates_nonzero_probcut_level` in [threads_tests.cpp](../Stello.Cpp/tests/threads_tests.cpp) (`split_task`, `NarrowSplitNode`, and `WaveSplitNode` at levels `1` and `2`), verified via mutation testing (`setup.probcut_level = 0` fails with `total=116 owner=104 worker=12` vs `seq0=6`, `seq1=26`).
   - Repeated `d14` nonselective midgame audit (`stride=10`, `CpuTier::V4`) comparing `0a02d7d` (`lvl<1`, no ETC) vs `baf118c` (`lvl<2`, ETC):
     - `deep24`: `0a02d7d` (`9,304,444` N) `outer HIGH 34/13,435 (0.25 %, mean 0.39 d, max 3.00 d)`, `outer LOW 16/617 (2.59 %, mean 0.44 d, max 1.95 d)`, `TOTAL 50/14,052 (0.36 %)`; `baf118c` (`5,411,640` N) `outer HIGH 21/13,368 (0.16 %)`, `outer LOW 10/548 (1.82 %)`, `inner HIGH 10/5,086 (0.20 %, mean 0.51 d, max 2.26 d)`, `inner LOW 5/84 (5.95 %, mean 0.82 d, max 2.70 d)`, **`TOTAL 46/19,086 (0.24 %, mean 0.37 d, max 2.70 d)`**.
     - `parity24`: `0a02d7d` (`10,255,134` N) `outer HIGH 38/14,700 (0.26 %)`, `outer LOW 27/695 (3.88 %)`, `TOTAL 65/15,395 (0.42 %, max 5.69 d)`; `baf118c` (`5,473,242` N) `outer HIGH 36/11,376 (0.32 %)`, `outer LOW 15/523 (2.87 %)`, `inner HIGH 15/4,293 (0.35 %)`, `inner LOW 3/97 (3.09 %)`, **`TOTAL 69/16,289 (0.42 %, mean 0.45 d, max 3.12 d)`**.
4. **Follow-up verification matrix:**
   - **5 C++ presets (`70/70` `stello_tests`, `3/3` ctests each, `0` warnings):** `clang-release` (`41.97 s` / `47.27 s` + post-revert `ctest`), `clang-native` (`40.76 s` / `54.60 s`), `msvc-release` (`45.73 s` / `59.08 s`), `msvc-native` (`44.90 s` / `57.89 s`), `clang-sanitized` (`101.54 s` / `106.20 s`, `0` ASan/UBSan findings).
   - **`.NET` Release + `windows-ffi` (`Stello.Net/Stello.Net.slnx`, `62.66 s`):** `Stello.Engine.Tests` `521/521`, `Egaroucid.Engine.Tests` `118 passed, 0 failed, 8 skipped`, `Stello.Net.Tests` `127/127`.
   - **WASM Node tests (`engine.test.mjs` + `engine-mt.test.mjs`):** `20/20` passed (`3.62 s`).

### Phase 4 Item 4 Follow-up Cleanup (2026-11-28)
Addressed all four follow-up items from [Phase 4 item 4 follow-up review and fixes.md](Phase%204%20item%204%20follow-up%20review%20and%20fixes.md) (`29e47a6` control):
1. **Capped solver soft deadline (`for_solver_capped`):** Anchored `TimePerGame` solver budgets in [time.hpp](../Stello.Cpp/src/search/time.hpp#L113-L133) and [engine_impl.hpp](../Stello.Cpp/src/search/engine_impl.hpp#L236-L261) at solver entry, capping the span before deriving the soft deadline (and clarifying [09-time-control.md](../docs/09-time-control.md#L91-L97)). Verified nonzero-offset unit checks in `time_budget_and_for_solver_tests` and the `g21e24` (`10,000 ms`, `soft_time_percent = 10`, `350 ms` soft) paired manual-clock check: `400 ms` returned `WinLossDraw` (`score < 0`, `0` Exact reports) and `100 ms` returned `Exact -4`.
2. **Scheduling-independent YBWC boundary test:** Coordinated master (`next_abort_check = 1` + yield clock until `worker_nodes > 0`) and single helper in `phase4_ybwc_split_propagates_nonzero_probcut_level` ([threads_tests.cpp](../Stello.Cpp/tests/threads_tests.cpp#L1190-L1345)). Passed normal execution, **4/4** `/affinity 1` single-CPU runs, and all three targeted mutation checks (`ybwc_impl.hpp` narrow `wide=0 worker=30`, `ybwc_impl.hpp` wide `wide=1 worker=30`, and `ybwc.cpp` receiver `worker.probcut_level (0) != lvl (1)`).
3. **Speed-independent `g46e28` regression & real-clock observation:** Removed the ASan-only scaled clock; `g46e28` (`15,000 ms`) manual-clock checks (`3,000 ms` on first WLD report) proved `WinLossDraw` (`score > 0`, `!saw_exact`) under both native (`V4`) and forced `CpuTier::Portable`. Real-clock `g46e28` (`15,000 ms`, `1t`, `hb=19`) completed WLD cleanly across `V4` (`mv=g3`, `WinLossDraw +2`, `depth 28`, `2,545.08 ms`, `145.82M` N), `V3` (`2,590.04 ms`, `138.67M` N), and `Portable` (`1,032.08 ms`, `43.41M` N), while retaining `g01e30 < 20 s`.
4. **`g29e24` direct verifier policy pin:** Exposed `Searcher::try_end_probcut` ([engine.hpp](../Stello.Cpp/src/search/engine.hpp#L260), [search.cpp](../Stello.Cpp/src/endgame/search.cpp#L36-L45)) and pinned `g29e24` stage 2 `[18, 19]` under forced `Portable` (`start_level = 0` → `18`, `start_level = 1` → `none`; both starting levels restored). Mutating `try_end_probcut` to suppress inner ProbCut failed `mixed_cut.has_value()` cleanly while ordinary midgame and exact-stage checks passed.
5. **Post-edit verification:** All 6 focused tests + `stello_v3_all_105_signatures_match_baseline` passed; all 5 CMake presets passed `3/3` ctests (`0` warnings: `clang-release` `40.72 s` / `46.35 s`, `clang-native` `39.91 s` / `55.44 s`, `msvc-release` `45.71 s` / `59.21 s`, `msvc-native` `44.37 s` / `57.69 s`, `clang-sanitized` `84.25 s` / `95.95 s`, `0` ASan/UBSan findings); `.NET` Release (`62.41 s`) passed `521/521` + `118/118` (`8` skipped) + `127/127`; WASM ST (`9,196,926` B) & MT (`9,229,357` B) passed `20/20` Node tests (`3.62 s`).

### Phase 4 Item 5 (2026-11-28)
Evaluated Stockfish-inspired midgame search candidates, correction history, dynamic time management, and `8t` parameter sweeps on top of Phase 4 Item 4 (`8bc410d`), keeping only `5D-TPG` (`TimePerGame` dynamic extension + verified early exit):

1. **Stage 0 Audits & Closed Gates:**
   - **`5B-0` (`deep24`, `hold36` [36 pos], `parity24` [24 pos] at `d20`):** No-hash `look >= 4` share was `34.8–38.3 %` (`Cut` ~`15–16 %`, `All` ~`15–18 %`, `PV` only `0.23–0.54 %`; `0/1,581` on `d12 sel=off`), closing conditional PV **IID (`5B-2`)** on the gate. At `look >= 7`, CutNode cutoffs came from `Hash` (`87.1–88.6 %`), `ETC` (`1.6–1.7 %`), `idx0` (`2.5–3.2 %`), `idx1` (`4.2–5.0 %`), `idx2–3` (`2.4–2.5 %`), `idx4–5` (`0.5–0.6 %`), `idx6–7` (`0.1 %`), `idx8+` (`0.0 %`); `look == 3` NWS `responses_` hit `99.73–99.99 %`.
   - **`5C-0` Correction History (`REJECTED` on Stage 0 gate):** 5-fold cross-validated shrunk RMSE deltas across `(corner_81, corner_cx, edge_hash, corner_mob)` failed the `>= 1 %` consistent reduction gate (`midgame-exact` `300` pos base MAE `587.9`, RMSE `749.6`: `−0.75 %`, `−0.32 %`, `−1.85 %`, `+0.91 %`; `starts-v6` `16` trajectories, `513` pos base MAE `326.2`, RMSE `536.2`: `−0.45 %`, `−0.20 %`, `+0.01 %`, `+1.37 %`).
   - **`5D-0` Time Management Audit:** Across `TimePerMove 500 ms` (`12` games, `269` moves) and `TimePerGame 15 s` (`12` games, `253` moves), mean `elapsed/hard_ms` was `0.958` / `0.955`, mid-iteration hard aborts occurred in `20.1 %` (`19.3 %` move `0` fail-low) / `16.6 %` (`15.0 %`), `bestMoveChanges` (`look >= 8`) were `14.9 %` / `14.6 %`, and score drops `>= 100/200/300` occurred in `84 % / 60 % / 25–29 %`; across `150` `d10→d12` boards, `76.0 %` were stable `>= 2` iterations while `50.9 %` of those lacked a `>= 2`-disc lead.

2. **Stage 1 Isolated Benchmarks (`REJECTED` before or after `500 ms` Gate):**
   - **`5A-1` & `5A-2` Root subtree-cost tie-breaking (`REJECTED`):** Preserved `0/24` `d12 sel=off` parity, regressed `+2.1–6.2 %` N (`d20`, `d22`, `hold36`).
   - **`5B-1` CutNode IIR (`min_look=7` `REJECTED` in Match #1):** `min_look=5` (`d20 +4.1 %` N) and `min_look=6` (`d20 +9.0 %` N / `d22 +14.4 %` N) regressed; `min_look=7` improved `d16 −4.9 %` N, `d18 −2.3 %` N, `d20 −0.4 %` N, `d22 −6.4 %` N (`−5.3 %` ms), `hold36 d22 −2.8 %` N (`−2.3 %` ms), `parity24 −1.7 %` N, `8t d20 −3.6 %` ms (`mid-quality` `200 ms`/`1,000 ms` `+0.0000` discs), then finished **`588/1,174` (`50.1 %`, CI `48.1–52.1 %`, `+1 [−13..+14]` Elo, LOS `53.4 %`)** at `500 ms` (`48.61M` vs `49.19M` NPS, AvgDepth `25.54` vs `25.63`, `27m 57s`; [match_p4_5b1_iir7_vs_item4_500ms.md](benchmark-results/match_p4_5b1_iir7_vs_item4_500ms.md)).
   - **`5B-3a` `cutoff+cont` history ordering (`REJECTED` in Match #2):** `0/24 d12` diffs; `d12 −0.16 %` N, `d16 −1.09 %` N, `d18 −0.61 %` N, `d20 +0.83 %` N, `d22 −0.86 %` N, `hold36 −1.60 %` N (`−2.07 %` ms), `parity24 −0.03 %` N; finished **`579.5/1,174` (`49.4 %`, CI `48.1–50.7 %`, `−4 [−13..+5]` Elo, LOS `16.8 %`)** at `500 ms` (`50.08M` vs `50.71M` NPS, AvgDepth `25.66` vs `25.69`, `27m 59s`; [match_p4_5b3a_hist_vs_base_500ms.md](benchmark-results/match_p4_5b3a_hist_vs_base_500ms.md)).
   - **`5B-3b` Depth-weighted gravity `responses_` (`REJECTED`):** `d16 −1.91 %` N, `d18 −1.48 %` N, `d20 +0.48 %` N (`−1.79 %` ms), `d22 +0.42 %` N, `hold36 −1.11 %` N.
   - **`5B-4` CutNode LMR (`look >= 7, R = 1` `REJECTED`):** Low `d14` false fail-lows (`0.00–0.07 %`), yet `min_idx=6` regressed `+2.1–7.1 %` and `min_idx=8` regressed `+0.6–1.5 %`.
   - **`5D-TPM` `TimePerMove` early exit (`REJECTED`):** Both `a = 72 %` and `b = 60 % / 78 %` produced `+0.0000 ± 0.0000` disc delta at `200 ms` and `1,000 ms` `mid-quality`.
   - **`5E` `8t` sweep (`REJECTED`):** Interleaved `A/B/B/A` confirmed existing `(2, 5, 4, 2)` defaults fastest (`todo=4` regressed `hold36 d22 +10.24 %` ms / `+11.61 %` N and FFO `#48` `1.03 s` vs `0.63 s`; `lazy=1` slowed wall time `+6.4–9.6 %`).

3. **`5D-TPG` (`KEPT`): Dynamic `TimePerGame` Extension & Verified Early Exit:**
   - Implemented `Searcher::TpgMoveState` ([engine.hpp](../Stello.Cpp/src/search/engine.hpp)) and `TimePerGame`-only logic in [engine_impl.hpp](../Stello.Cpp/src/search/engine_impl.hpp): `1.3×` extension on best-move change (`look >= 7`), `1.4×` extension on `>= 150`-centidisc drop at move `0` (`look >= 7`) or iteration end, capped at `min(1.5 × base_hard, max(rem_ms, 10) / 4)` while anchoring `for_solver_capped` to `base_mid_hard_ms`; plus once-per-move NWS verified early exit (`look >= 11`, `stable_streak >= 3`, non-wipeout `best.score > -ROOT_WINDOW + 300`, `elapsed >= 45 % soft_ms`, verification at `look - 2` against `best.score - 300`), leaving `TimePerMove`, `FixedDepth`, and `Solve` untouched (documented in [09-time-control.md](../docs/09-time-control.md#L85-L94)).
   - **Primary match (`15 s/game`, `1,174` games, `36m 08s`):** **`618.5/1,174` (`52.7 %`, 95 % CI `51.0–54.4 %`, `+19 [+7..+30]` Elo, LOS `99.9 %`, discs `+0.2 ± 0.1`, `+448 =341 −385`, AvgDepth `26.11` vs `25.82`, time/game `7.8 s` vs `6.8 s`; [match_p4_5dtpg_vs_base_game15s.md](benchmark-results/match_p4_5dtpg_vs_base_game15s.md))**.
   - **Confirmation match (`30 s/game`, `600` games, `35m 44s`):** **`316.5/600` (`52.7 %`, 95 % CI `50.4–55.1 %`, `+19 [+3..+36]` Elo, LOS `98.8 %`, discs `+0.3 ± 0.2`, `+234 =165 −201`, AvgDepth `27.69` vs `27.41`, time/game `15.1 s` vs `13.2 s`, longest move `6,033 ms` vs `6,942 ms`; [match_p4_5dtpg_vs_base_game30s.md](benchmark-results/match_p4_5dtpg_vs_base_game30s.md))**.
   - Added deterministic `tpg_dynamic_time_and_verified_early_exit_tests` in [search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp) covering `TpgMoveState::extend` caps/`soft_time_percent`, `TimePerGame` extension vs `TimePerMove` invariance, and positive/negative verified early-exit cases.

4. **Post-edit verification:**
   - **5 CMake presets (`3/3` ctests each, `0` warnings):** `clang-release` (`41.39 s`), `clang-native` (`40.51 s`), `msvc-release` (`45.00 s`), `msvc-native` (`44.41 s`), `clang-sanitized` (`87.58 s`, `0` ASan/UBSan findings).
   - **`llvm-objdump -d` `zmm` check:** `0` matches across `clang-release`, `clang-native`, and `msvc-release` `stello-cpp.exe`.
   - **`.NET` Release (`Stello.Net/Stello.Net.slnx` + `windows-ffi`):** `Stello.Engine.Tests` `521/521` (`9 s`), `Egaroucid.Engine.Tests` `118 passed, 0 failed, 8 skipped` (`41 s`), `Stello.Net.Tests` `127/127` (`20 s`).
   - **WASM ST & MT Node tests (`engine.test.mjs` + `engine-mt.test.mjs`):** `20/20` passed (`3.68 s`).

### Phase 4 Item 5 Review Fixes (2026-11-28)
Addressed all implementation, test, match-runner, and documentation items from [Phase 4 item 5 review and fixes.md](Phase%204%20item%205%20review%20and%20fixes.md) on top of `79d5f0f` (retaining `79d5f0f`'s ordinary-midgame policy pending Section 2 / Section 4.2 paired matches):

1. **Selective-endgame handover deadline (`s.hard_limit_ms = budget.hard_ms`):** Restored `s.hard_limit_ms` from the caller's unextended `budget` right after `midgame_iterations` / `lazy_smp_midgame` returns in [engine_impl.hpp](../Stello.Cpp/src/search/engine_impl.hpp#L190) so selective stages `1, 2, 4` share the original soft and hard deadlines (`583 / 875 ms` on `g21e24` `10 s/game`). Added the two-arm `g21e24` regression (`584 ms` blocks stage `1`, `876 ms` aborts stage `1` at the hard check and returns the depth-`16` fallback) in `selective_endgame_progress_and_time_per_game_tests` ([search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp#L1580-L1643)).
2. **Named `5D-TPG` policy and early-exit fixtures ([search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp#L2317-L2530)):** Replaced scan-based tests with explicit discriminating fixtures covering shallow depth-`2` extension on `g21e28` (`-306 → -593`, `2,699 ms` admits depth `3` vs `TimePerMove` stopping at `2`), double move-`0` + iteration-end charge on `g01e48` depth `8` (`218 → 18`, `1,400 ms` admits depth `9` vs `TimePerMove` stopping at `8`), named early-exit accept (`g23e28`: `F2 = 1206`, alternatives checked, exits at depth `12`), and named early-exit reject (`g24e28`: `F2` stable, extra verifier nodes checked before depth `13`, reaches depth `13`). Clarified ordinary-midgame scope, selective handover, and one-ply-shallower heuristic verification in [09-time-control.md](../docs/09-time-control.md#L85-L94).
3. **Match runner clock-overrun & flag-adjusted reporting:** Recorded `ElapsedA`, `ElapsedB`, and `FirstOverrun` (`ClockOverrunSide`: `None`, `A`, `B`, capturing the first side to exceed its `TimePerGame` clock) in [BookMatch.cs](../Stello.Net/Stello.Engine/BookMatch.cs), persisted them backwards-compatibly in [MatchJournal.cs](../Stello.Net/tools/Stello.Benchmark/MatchJournal.cs), and reported overruns plus separate paired flag-adjusted scores/CIs/Elo/LOS alongside ordinary disc results in [MatchReport.cs](../Stello.Net/tools/Stello.Benchmark/MatchReport.cs). Added unit tests in [BenchmarkTests.cs](../Stello.Net/Stello.Engine.Tests/BenchmarkTests.cs) and [MatchResumeTests.cs](../Stello.Net/Egaroucid.Engine.Tests/MatchResumeTests.cs).
4. **Post-edit verification:**
   - **5 CMake presets (`3/3` ctests each, `0` warnings):** `clang-release` (`41.10 s`), `clang-native` (`40.34 s`), `msvc-release` (`44.99 s`), `msvc-native` (`44.32 s`), `clang-sanitized` (`85.83 s`, `0` ASan/UBSan findings).
   - **All 6 named tests (`[PASS]`, individually verified on `clang-release` and `msvc-release`):** `tpg_dynamic_time_and_verified_early_exit_tests`, `selective_endgame_progress_and_time_per_game_tests`, `time_budget_and_for_solver_tests`, `wld_admission_decision_tests`, `progress_and_time_limit_tests`, `stello_v3_all_105_signatures_match_baseline`.
   - **`llvm-objdump -d` `zmm` check:** `0` matches across `clang-release`, `clang-native`, and `msvc-release` `stello-cpp.exe`.
   - **`.NET` Release (`Stello.Net/Stello.Net.slnx` + `windows-ffi`):** `Stello.Engine.Tests` `522/522` (`9 s`), `Egaroucid.Engine.Tests` `120 passed, 0 failed, 8 skipped` (`35 s`), `Stello.Net.Tests` `127/127` (`20 s`).
   - **WASM ST & MT Node tests (`engine.test.mjs` + `engine-mt.test.mjs`):** `20/20` passed (`3.52 s`).

### Phase 4 Item 5 Review Matches (2026-11-28)
Executed the five paired `15 s/game` screening and ablation matches from [Phase 4 item 5 review and fixes.md](Phase%204%20item%205%20review%20and%20fixes.md) (`starts-v6.txt`, `587` starts / `1,174` games each, `hash-bits=19`, `book=off`, `--workers 8`, with `TimePerGame` clock-overrun tracking enabled):

| Match | Side B vs Side A | Score (95 % CI) | Elo (95 % CI) | LOS | Overruns (A / B) | Flag-Adj. | Time/g (A / B) | Avg Depth (A / B) | Report |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| 1 | `handover_ctrl` vs `79d5f0f` | `579.5/1,174` (`49.4 %`, `48.3–50.5 %`) | `−4` (`−12..+3`) | `12.7 %` | `0 / 0` | `49.4 %` | `7.9 s / 7.2 s` | `26.10 / 25.90` | [37m 05s](benchmark-results/match_p4_r5_handover_vs_79d5f0f_game15s.md) |
| 2 | `candA_look7` vs `handover_ctrl` | `585.5/1,174` (`49.9 %`, `48.6–51.1 %`) | `−1` (`−10..+8`) | `42.0 %` | `0 / 0` | `49.9 %` | `7.2 s / 7.1 s` | `25.93 / 25.80` | [35m 07s](benchmark-results/match_p4_r5_candA_vs_ctrl_game15s.md) |
| 3 | `candB_single_drop` vs `handover_ctrl` | `596/1,174` (`50.8 %`, `49.7–51.9 %`) | `+5` (`−2..+13`) | `91.5 %` | `0 / 0` | `50.8 %` | `7.2 s / 7.2 s` | `25.91 / 25.81` | [35m 25s](benchmark-results/match_p4_r5_candB_vs_ctrl_game15s.md) |
| 4 | `ext_plus_exit` (`handover_ctrl`) vs `ext_only` | `601.5/1,174` (`51.2 %`, `49.8–52.6 %`) | `+9` (`−1..+18`) | `96.0 %` | `0 / 0` | `51.2 %` | `7.4 s / 7.2 s` | `26.32 / 25.86` | [35m 53s](benchmark-results/match_p4_r5_ctrl_vs_extonly_game15s.md) |
| 5 | `handover_ctrl` vs `fixed_128` | `597.5/1,174` (`50.9 %`, `49.4–52.4 %`) | `+6` (`−4..+17`) | `87.4 %` | `0 / 0` | `50.9 %` | `7.2 s / 7.2 s` | `26.10 / 25.82` | [35m 31s](benchmark-results/match_p4_r5_ctrl_vs_fixed128_game15s.md) |

- **Match 5 budget calibration:** On `30` disjoint `starts.txt` openings (`60` games, `2m 04s`), `fixed_128` (`1.28×` ordinary midgame budget, keeping `base_mid_hard_ms`, selective handover, `for_solver_capped`, and zero extensions/early exit) matched `handover_ctrl` within `0.06 s/g` (`7.57 s/g` vs `7.51 s/g`), and both sides spent exactly `7.2 s/g` in Match 5 (`0` overruns).
- **Disposition:** Kept `52de969` (`handover_ctrl`) unchanged: zero clock overruns across all `5,870` games; selective handover restoration saved `0.7 s/g` with no statistically significant regression (`49.4 %`, CI `48.3–50.5 %`); Candidates A and B did not clear the lower-95 %-CI `> 50 %` gate and were not promoted; heuristic early exit saved `0.2 s/g` while trending `+9` Elo (`96.0 %` LOS); and `5D-TPG` outscored an equal-time static `1.28×` midgame budget increase (`50.9 %`, `+6` Elo, `87.4 %` LOS). No `30 s/game` confirmation matches needed.

---

## Phase 5: The Endgame

### Stage 0 — Clean Phase 4 (`be28a84`) Baselines, External `16t` References, & Proof-Work Profile

1. **Preserved Phase 4 reference (`stello_engine_p4.dll`, git-ignored):** `Stello.Cpp/ref/stello_engine_p4.dll` (SHA-256 `FAAB26DCAD42313D13EE58462D9C8BA610668D116B216017EE82F5D0082FF4D5`).
2. **Clean Phase 4 endgame baselines (`clang-release`, `--cpu v4`, `hash-bits=19`) vs external `16t` (`hash-bits=21`, all exact & optimal moves):**

| Suite / Engine | Threads | Nodes | Pass Times / Total Time | Nodes/s | File |
|---|---:|---:|---|---:|---|
| `FFO #40–49` Phase 4 | 1 | `1,070,051,365` | `14.15 / 14.07 / 13.95 s` (med **`14.07 s`**, best-sum `13.95 s`) | `76.71M` | [p5_s0_p4_ffo40-49_1t.json](benchmark-results/p5_s0_p4_ffo40-49_1t.json) |
| `FFO #40–49` Phase 4 | 8 | `1,127,814,489` (best-sum) | `2.26 / 2.50 / 2.63 s` (med **`2.50 s`**, best-sum `2.164 s`) | `521.11M` | [p5_s0_p4_ffo40-49_8t.json](benchmark-results/p5_s0_p4_ffo40-49_8t.json) |
| `FFO #40–49` Phase 4 | 16 | `1,234,440,320` (best-sum) | `2.01 / 1.88 / 1.87 s` (med **`1.88 s`**, best-sum `1.833 s`) | `673.44M` | [p5_s0_p4_ffo40-49_16t.json](benchmark-results/p5_s0_p4_ffo40-49_16t.json) |
| `FFO #40–49` `edax-avx` (`hb=21`) | 16 | `1,035,812,441` (best-sum) | `1.53 / 1.53 / 1.51 s` (med **`1.53 s`**, best-sum `1.494 s`) | `693.11M` | [p5_s0_edax_avx_ffo40-49_16t.json](benchmark-results/p5_s0_edax_avx_ffo40-49_16t.json) |
| `FFO #40–49` `egaroucid-cpp` (`hb=21`) | 16 | `568,041,705` (best-sum) | `1.59 / 1.47 / 1.42 s` (med **`1.47 s`**, best-sum `1.371 s`) | `414.20M` | [p5_s0_egaroucid_cpp_ffo40-49_16t.json](benchmark-results/p5_s0_egaroucid_cpp_ffo40-49_16t.json) |
| `FFO #50–59` Phase 4 | 1 | `30,226,942,850` | **`485.29 s`** | `62.29M` | [p5_s0_p4_ffo50-59_1t.json](benchmark-results/p5_s0_p4_ffo50-59_1t.json) |
| `FFO #50–59` Phase 4 | 8 | `38,865,466,746` | **`82.07 s`** (`+28.6 %` nodes vs `1t`) | `473.58M` | [p5_s0_p4_ffo50-59_8t.json](benchmark-results/p5_s0_p4_ffo50-59_8t.json) |
| `FFO #50–59` Phase 4 | 16 | `40,070,259,456` | **`61.89 s`** (`+32.6 %` nodes vs `1t`) | `647.46M` | [p5_s0_p4_ffo50-59_16t.json](benchmark-results/p5_s0_p4_ffo50-59_16t.json) |
| `FFO #50–59` `edax-avx` (`hb=21`) | 16 | `25,451,797,613` | **`26.41 s`** | `964.00M` | [p5_s0_edax_avx_ffo50-59_16t.json](benchmark-results/p5_s0_edax_avx_ffo50-59_16t.json) |
| `FFO #50–59` `egaroucid-cpp` (`hb=21`) | 16 | `20,533,357,590` | **`45.48 s`** | `451.59M` | [p5_s0_egaroucid_cpp_ffo50-59_16t.json](benchmark-results/p5_s0_egaroucid_cpp_ffo50-59_16t.json) |
| `endgame-random` (`500` pos) | 1 | `27,716,839,907` | **`303.15 s`** | `91.43M` | [p5_s0_p4_random_1t.json](benchmark-results/p5_s0_p4_random_1t.json) |
| `endgame-random-pass` (`300` pos) | 1 | `455,977,130` | **`4.827 s`** | `94.46M` | [p5_s0_p4_random_pass_1t.json](benchmark-results/p5_s0_p4_random_pass_1t.json) |

3. **Phase 4 `mid-quality` (`300` pos, `--workers 4`, `hb=19`):** `200 ms` `Loss 0.50 ± 0.16` (`85.3 %` best, `7.0 %` solved, `194 ms`); `1,000 ms` `Loss 0.22 ± 0.10` (`92.7 %` best, `48.0 %` solved, `870 ms`; `24e` `0.02 ± 0.04`, `99.0 %` best, `93.0 %` solved).
4. **Stage 0 `1t` proof-work profile (`#ifdef STELLO_P5_DIAG`, cleanly reverted after measurement):**
   - **Phase breakdown (`FFO #40–49` [`1,070.05M` N, `15.39 s`] vs `FFO #50–59` [`30,226.94M` N, `495.76 s`]):**
     - Warm-up (`SOLVE_ORDERING_LOOKS = 4`): `4,508` N (`0.8 ms`) on `#40–49`, `6,895` N (`0.9 ms`) on `#50–59`.
     - WLD `[-1, +1]`: `114.06M` N (`1,567 ms`, `10.7 %` N) on `#40–49`, **`18,390.01M` N (`296,701 ms`, `60.8 %` N)** on `#50–59`.
     - Exact first child (`i == 0`): **`689.09M` N (`9,406 ms`, `64.4 %` N)** on `#40–49`, `5,157.92M` N (`86,137 ms`, `17.1 %` N) on `#50–59`.
     - Exact root scouts (`i >= 1`): `81` calls / `258.36M` N (`4,316 ms`, `24.1 %` N) on `#40–49`, `79` calls / `4,628.28M` N (`79,352 ms`, `15.3 %` N) on `#50–59`.
     - Exact root re-searches: `3` calls / `8.54M` N (`101 ms`, all `gap == 2`, `2/3` `score == g`) on `#40–49`, `4` calls / `2,050.73M` N (`33,570 ms`, `6.8 %` N, all `gap == 2`, `1/4` `score == g`) on `#50–59`.
     - Exact root child TT probes: `14/90` TT cutoffs (`76` misses, `28` after WLD fail-low) on `#40–49`; `15/87` TT cutoffs (`72` misses, `14` after WLD fail-low) on `#50–59`.
   - **Key interior bottlenecks observed by empties:**
     - **Wasted `e = 14` ETC probes:** `end_deep` at `14` empties probes `13`-empty children in shared TT even though `end_local` (`<= 13` empties) never writes shared TT: `4,813,077` probes → `8` cuts (`0.0002 %`) on `#40–49`; **`335,438,133` probes → `22` cuts (`0.000007 %`)** on `#50–59`.
     - **`end_window` unit windows & sibling-scoring before `hash_move`:** `end_window` enters or narrows to `beta - alpha == 1` repeatedly (`8`→`1` per ply at `14..24`e on `#40–49`, `11`→`5` per ply on `#50–59`), and `hash_move` cuts off on `i == 0` in ~`15–22 %` of `end_window` calls (`20/92` at `e=14` `#40–49`; `59/233` at `e=14` `#50–59`) *after* scoring all siblings.
     - **`ordering_value` cost:** `#40–49`: `ov0` (`14–15e`) `5.88M` calls/nodes; `ov1` (`16+e`) `1.59M` calls / `10.6M` nodes. `#50–59`: `ov0` `415.8M` calls/nodes; `ov1` `130.0M` calls / `850.5M` nodes.
     - **Low-empty dominance & `LocalTable` hit rate:** Empties `1..13` represent **`87.4 %`** of `#50–59` nodes (`26.4B / 30.2B`); `LocalTable` hit rates at `7..13e` are `1.5 %–4.6 %` (`10.2B` probes → `242M` hits on `#50–59`).

### Work Item 1 — Exact Root Proof Reuse (`1A`), Serial Scout Bound (`1B`), & Recursive Unit-Window Dispatch (`1C`)

All three experiments were tested cleanly in isolation behind temporary `--p5` switches (`clang-release`, `--cpu v4`, `hash-bits=19`), then `1A` was kept unconditionally and `1B`/`1C` + temporary flags were removed.

| Variant | Suite / Threads | Nodes | Delta N vs Control | Pass / Total Time | Verdict |
|---|---|---:|---:|---|---|
| **1A** (`root-bounds`) interleaved `A/B/B/A` | `FFO #40–49` (`1t`, 2+2p) | `1,070,051,351` vs `1,070,051,365` | `-14` | `14.27/14.37` & `14.31/14.40 s` vs `14.26/14.38` & `14.34/14.39 s` | **Kept** (zero overhead, exact 10/10) |
| **1A** (`root-bounds`) | `FFO #50–59` (`1t`, [p5_i1a_ffo50-59_1t.json](benchmark-results/p5_i1a_ffo50-59_1t.json)) | `30,226,941,052` | `-1,798` (`#53 -8, #54 -8, #59 -1,782`) | `478.69 s` vs `485.29 s` | **Kept** (exact 10/10; foundation for `3C`) |
| **1A** (`root-bounds`) | `endgame-random-pass` (`300` pos, `1t`) | `455,970,522` | `-6,608` | `4.87 s` | **Kept** (`300/300` exact) |
| **1A** (`root-bounds`) | `endgame-random-low` (`1,000` pos, `1t`) | `7,436,019` | `-12,898` | `0.08 s` | **Kept** (`1,000/1,000` exact) |
| **1A** (`root-bounds`) | `FFO #40–49` (`8t` / `16t`, 3p) | `1,103.9M` (`8t`), `1,253.2M` (`16t`) | parity noise | `8t` `2.11/3.43/3.00 s` (best-sum `2.103 s`), `16t` `1.97/1.94/1.96 s` (best-sum `1.893 s`) | **Kept** (exact 10/10) |
| **1B** (`scout-bound`: `[-beta, -value]` re-search) | `FFO #40–49` (`1t`) | `1,070,549,097` | `+497,732` (`#41 +453,268, #47 +44,464`) | `14.31 / 14.35 s` | **Rejected** (tighter child `beta` hurts child TT/stability cutoffs) |
| **1C** (`unit-nws`: `end_window` `beta-alpha==1` → NWS) | `FFO #40–49` (`1t`) | `1,083,741,218` | `+13,689,853` | `#45`: `3.65–3.68 s` vs `3.45–3.52 s` (`+0.17 s`) | **Rejected** (`end_window` PV `i==0` benefits from `min(empties>>3, 2)` + potential-mobility ordering vs `end_deep` `empties>>4`) |

- **Why `1A` only trims `-14` / `-1,798` nodes on `FFO` right now:** The Stage 0 profile showed Stello's `32 MiB` unified TT already resolved all but `14` WLD root children on `#40–59`. Even so, `RootMoveBounds` cleanly short-circuits `#53`/`#54`/`#59` style root bounds without touching child TT residency (`-12,898` nodes on low-empty boards) and provides the certified root-interval bookkeeping needed before Item `3C` tests aspiration retries.
- **Verification after cleanup:** `root_move_bounds_and_exact_short_circuit` added in [search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp) (`RootMoveBounds::update`, `<= 6`-empty `-2`/`+2`/draw exact minimax parity, `+64` wipeout, `only_moves`); `71` tests pass (`0` failures except the expected `stello_v3_all_105_signatures_match_baseline` node shift `-8` on `ffo #42` [`25490662 -> 25490654`], scheduled for regeneration in Gate P5), `0` compiler warnings, and clean `FFO #40–49` `1t` (`1,070,051,351` N, `All scores and moves are correct`).

### Work Item 2 — `11–13`e Move Ordering (`2A`), Shared/Local TT Boundary (`2B`), & `LocalTable` Layout (`2C`)

All sub-items (`2A`, `2B`, `2C`) were benchmarked in isolation behind temporary `--p5` switches (`clang-release`, `--cpu v4`, `hash-bits=19`), then rejected scaffolding (`Local4State`, `LocalTable24`, `p5_*`) was removed completely before re-measuring the clean binary (crucial: dead stack-aligned `Local4State parent_loc4` in `end_local` previously degraded multi-thread NPS until stripped).

| Experiment | Scope | Suite / Threads | Nodes | Time | NPS | Verdict |
|---|---|---|---:|---:|---:|---|
| Control (`1A` baseline) | `end_local` mobility (`13e` floor) | `FFO #40–49` `1t` (2p) | `1,070,051,351` | `14.70 / 15.09 s` | `72.97M` | Baseline |
| **2A-edax** | `11–13e` Edax-fast (`replies<=1` cut) | `FFO #40–49` `1t` (2p) | `1,001,327,462` | `13.86 / 13.97 s` | `72.38M` | Superseded by `2A-edax-all` |
| **2A-edax-pure** | `11–13e` Edax-fast (no `replies<=1` cut) | `FFO #40–49` `1t` (2p) | `1,001,019,744` | `13.92 / 14.01 s` | `72.07M` | Rejected |
| **2A-edax-all (Clean Kept)** | `7–13e` (`end_local` + `end_simple`) Edax-fast | `FFO #40–49` `1t` (3p, [p5_i2_ffo40-49_1t.json](benchmark-results/p5_i2_ffo40-49_1t.json)) | **`931,447,015`** (`-12.95 %`) | `13.28 / 13.39 / 13.44 s` (med **`13.39 s`**) | `70.25M` | **KEPT** |
| **2A-inc4** | `11–13e` incremental 4-pattern `ymm` | `FFO #40–49` `1t` (2p) | `1,057,461,933` | `16.03 / 16.08 s` | `66.14M` | **Rejected** (`+1.3 s` slower) |
| **2B** `local=12 / 11 / 10` (Control ord.) | Shared TT + `depth=0` `ordering_value` | `FFO #40–49` `1t` | `1,002.3M / 928.9M / 900.0M` | `14.63 / 14.84 / 16.1 s` | `68.7 / 62.7 / 55.8M` | **Rejected** (`depth=0` eval too heavy) |
| **2B-fast13** `local=11` (Control ord.) | `12–13e` shared TT + `edax-fast` | `FFO #40–49` `1t` | `996,876,275` | `14.15 s` | `70.66M` | Tested w/ `2A-edax-all` |
| **2A-edax-all + local10** (clean) | `11–13e` shared TT + `edax-fast` (`END_LOCAL=10`) | `FFO #40–49` `1t` (2p) | `901,228,810` | `13.22 / 13.30 s` | `68.37M` | Faster `#40–49`, tested on `#50–59` |
| **2C** `24 KiB LocalTable24` (isolated) | `1,024` unified slots `7–13e`, parent-probe + SSE2 | `FFO #40–49` `1t` (2p) | `1,280,079,623` (`+19.6 %`) | `16.90 / 17.06 s` | `75.59M` | **Rejected** (collisions & no child pre-probe) |
| **2C** `+ seed` / `local=10` | `+ end_window` seed / `7–10e` only | `FFO #40–49` `1t` | `1,280.07M` / `999.52M` | `16.91 s` / `14.23 s` | `75.8 / 70.4M` | **Rejected** |
| **Clean `2A-edax-all` (`local=13`)** | Head-to-head on hard set | `FFO #50–59` `1t` ([p5_i2_edax_local13_ffo50-59_1t.json](benchmark-results/p5_i2_edax_local13_ffo50-59_1t.json)) | **`26,627,171,991`** (`-11.91 %`) | **`457.35 s`** (`-27.9 s` vs P4) | `58.22M` | **Winner** (`8t` `101.15 s`) |
| **Clean `2A-edax-all + local10`** | Head-to-head on hard set | `FFO #50–59` `1t` ([p5_i2_edax_local10_ffo50-59_1t.json](benchmark-results/p5_i2_edax_local10_ffo50-59_1t.json)) | `25,890,360,297` | `463.25 s` (`+5.90 s` slower) | `55.89M` | **Rejected** (`8t` `102.34 s`, shared-TT overhead) |
| **Clean `2A-edax-all` (`local=13`)** | Multi-thread & random pass | `FFO #40–49` `8t` / `16t` (3p); `random-pass` `1t` | `1,000.5M` / `1,061.3M`; `405.1M` | `2.095 s` best-sum / `1.762 s` best-sum; `4.607 s` | `477.6M / 602.4M`; `87.9M` | **Kept** (all exact) |
| **Timed play (`200 ms`, `200`g)** | Paired match vs `stello_engine_p4.dll` | `starts-v6.txt` (`1t`, 4 workers, [match_p5_i2_vs_p4_200ms.json](benchmark-results/match_p5_i2_vs_p4_200ms.json)) | `+86 =35 -79` (**`51.7 %`**) | Elo `+12` (`+0.1 ± 0.2` d) | `1st solve 21.6 vs 21.4` | **No regression** (`87.5 %` LOS) |

- **Verification:** Added `edax_fast_local_ordering_cross_tier_parity` in [search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp) (`30` random `7–13`e boards across `Portable`/`V3`/`V4` exact minimax parity, `[PASS]`); `72` tests pass (`0` warnings across `clang-release` and `.NET` Release, only deferred `stello_v3_all_105_signatures_match_baseline` differs on reduced node counts).

### Work Item 3 — `Solve`-Mode Warm-Up (`3A`), Selective Pre-Search (`3B`), Root Stability/Aspiration (`3C`), Selective Handoff Depth (`3D`), & Even-Alpha NWS (`3E`)

Each mechanism was isolated behind temporary `--p5` switches (`clang-release`, `--cpu v4`, `hash-bits=19`, `100 %` exact scores & moves verified on every run), then rejected variants (`looks=0/8/10/e-10/e-12`, `stab`-only, `asp0`, `asp4`, `even-alpha`, and temporary flags) were stripped cleanly before final measurement.

| Variant | Scope | Suite / Threads | Nodes | Wall Time | NPS / Notes | Verdict |
|---|---|---|---:|---:|---|---|
| Control (`Item 2A` baseline) | `looks=4`, no pre-MPC, WLD-first, `mpc>=16`, `local<=13` | `FFO #40–49` `1t` (3p) | `931,447,015` | `13.58 / 13.67 / 14.31 s` | `#50–59` `1t`: `26.63B / 457.35 s` | Baseline |
| **3A** `looks=0 / 6 / 8 / 10 / e-10 / e-12` | Isolated midgame warm-up | `FFO #40–49` `1t` | `1,114.1M / 918.6M / 923.6M / 919.6M / 919.8M / 924.4M` | `17.13 / 13.49 / 13.48 / 13.47 / 13.59 / 13.52 s` | On top of `3B+3C+3D` on `#50–59` `1t`: `looks=6` cut `-327.0M` & `-4.72 s` (`#52 -61M`, `#53 -229M`, `#54 -141M`) | **`looks=6` KEPT** |
| **3B** `mpc=1 / 2 / 3 / 12 / 124 / auto` | `Solve` selective pre-search (at `mpc>=16`, `local<=13`) | `FFO #40–49` `1t` | `877.2M / 902.6M / 901.3M / 895.8M / 913.2M / 859.1M` | `12.77 / 12.66 / 12.14 / 12.59 / 12.11 / 11.63 s` | `mpc=auto` (`<=22:{1}`, `23–25:{1,2}`, `26–29:{1,2,3}`, `>=30:{1,2,3,4}`); `+22.6 %` on `<20e` `random-pass` until entry floor `20` | **`auto` (`empties>=20`) KEPT** |
| **3C** `stab / asp0 / asp2 / asp4` (isolated) | Root stability bounds / aspiration | `FFO #40–49` `1t` | `931.4M / 827.6M / 828.4M / 841.8M` | `14.36 / 12.29 / 12.31 / 12.46 s` | Added on `mpc=auto+mpc14+sel9` (`#50–59` `1t`): `-559.5M` & `-9.85 s` (`263.72 -> 253.87 s`) | **`stab + asp2` KEPT** |
| **3D** `mpc14` / `sel11` / `sel9` (with `mpc=auto`) | Stage-dependent selective floors (`end_mpc_stage > 0` only, `LocalTable` guarded `end_mpc_stage == 0`) | `FFO #40–49` `1t` | `668.9M` (`mpc14`), `789.3M` (`sel11`), `744.2M` (`sel9`), **`620.7M`** (`mpc14+sel9`) | `9.66 / 11.08 / 11.09 / 9.40 s` | Timed `mid-quality`: `0.47 ± 0.15` (`200 ms`), `0.23 ± 0.10` (`1 s`) vs Item 2 `0.51 / 0.27`; `200 ms` `200g` vs `p4`: `+83 =38 -79` (`51.0 %`, Elo `+7`, 1st solve `21.7 vs 21.5`) | **`SEL_MPC=14, SEL_LOCAL=9` KEPT** |
| **3E** `even-alpha` | `alpha &= ~1` exact NWS | `FFO #40–49` / `#50–59` `1t` | `932.1M` (`+0.7M` iso), `+192k` (`#50–59` combo) | `13.81 s` (`#40–49` iso) | `0` net pruning across `#40–59` and `random-pass` | **Rejected** |
| **Clean Item 3 (`3A+3B+3C+3D`)** | Locked production build (`SOLVE_MPC_MIN_EMPTIES=20`) | `FFO #40–49` `1t` (3p, [p5_i3_ffo40-49_1t.json](benchmark-results/p5_i3_ffo40-49_1t.json)) | **`599,817,912`** (`-35.6 %`) | `8.83 / 8.85 / 8.85 s` (best-sum **`8.826 s`**) | Beats native Egaroucid (`9.470 s`) & Edax AVX (`11.496 s`) `1t` | **KEPT** |
| **Clean Item 3 (`3A+3B+3C+3D`)** | Locked production build | `FFO #40–49` `8t` / `16t` (3p, [8t](benchmark-results/p5_i3_ffo40-49_8t.json), [16t](benchmark-results/p5_i3_ffo40-49_16t.json)) | `650.8–657.9M` / `713.2–715.8M` | `1.60/1.79/2.14 s` (best **`1.600 s`**) / `1.44/1.45/1.52 s` (best **`1.422 s`**) | Beats native Egaroucid (`1.852 / 1.454 s`) & Edax AVX (`1.994 / 1.529 s`) | **KEPT** |
| **Clean Item 3 (`3A+3B+3C+3D`)** | Locked production build | `FFO #50–59` `1t` / `8t` / `16t` ([1t](benchmark-results/p5_i3_ffo50-59_1t.json), [8t](benchmark-results/p5_i3_ffo50-59_8t.json), [16t](benchmark-results/p5_i3_ffo50-59_16t.json)) | **`13.67B`** (`-48.7 %`) / `14.66B` / `16.17B` | **`254.27 s`** / **`48.32 s`** / **`31.09 s`** | Beats native Egaroucid (`325.70 / 50.33 / 42.52 s`) at all three thread counts; `8t`/`16t` node inflation dropped to `+7.2 % / +18.3 %` | **KEPT** |
| **Clean Item 3 (`3A+3B+3C+3D`)** | Locked production build | `endgame-random-pass` (`300` pos, `1t`) | **`399,946,895`** | **`4.446 s`** | Faster than `Item 2A` (`4.607 s`) & `P4` (`4.827 s`); `300/300` exact | **KEPT** |

- **Verification:** Added `solve_selective_presearch_and_aspiration_safety` (`MoveNow` during MPC pre-search and mid-aspiration never returns `ScoreKind::Exact`, non-selective fallback, exact draws, `only_moves`, negative-stability-bound parity) and updated `stopped_solve_score_kinds` Test 3 to explicitly test the non-selective WLD draw interrupt path; `73` tests pass (`0` compiler warnings, only deferred `stello_v3_all_105_signatures_match_baseline` differs at `ffo #40`: `13338384 -> 11514119`, queued for Gate P5).

### Work Item 4 — `end_window` `hash_move`-First (`4A`) & Isolated `ordering_value` Upgrades (`4B`)

All variants were isolated cleanly behind a temporary `--p5` bitmask (`clang-release`, `--cpu v4`, `hash-bits=19`, `100 %` exact scores & moves verified), keeping only `4B-inc0` and `4B-inc1` and stripping all rejected paths and flags before final verification.

| Variant | Scope | Suite / Threads | Nodes | Wall Time | NPS / Notes | Verdict |
|---|---|---|---:|---:|---|---|
| Control (`Item 3` baseline) | `end_window` + from-scratch `ordering_value` | `FFO #40–49` `1t` (3p) | `599,817,912` | `9.04 / 9.46 / 10.11 s` (best `8.948 s`) | `#50–59` `1t`: `13.67B / 254.27 s` | Baseline |
| **4A-hm** | `end_window` try `hash_move` before scoring | `FFO #40–49` `1t` (1p) | `599,787,219` (`-30.7k`) | `9.055 s` | With `4b-inc0,4b-inc1`: `#40–49` 3p total `27.06 s` vs `26.86 s`; `#50–59` `1t` `13.67B (+646k) / 228.05 s` (`+6.10 s`) | **Rejected** |
| **4A-bypass** | `+ count==2` skip `ordering_value` | `FFO #40–49` `1t` (1p) | `599,931,975` (`+114k`) | `8.934 s` | Node regression even on small suite | **Rejected** |
| **4B-inc0 + 4B-inc1 (Clean Kept)** | Incremental `PatternState` in `14–15e` `end_deep` + `16+e` `ordering_value(depth=1)` | `FFO #40–49` `1t` (3p, [p5_i4_ffo40-49_1t.json](benchmark-results/p5_i4_ffo40-49_1t.json)) | **`599,817,912`** (`0` diff) | `8.76 / 9.02 / 9.06 s` (best **`8.739 s`**) | Identical tree, higher NPS (`68.64M`) | **KEPT** |
| **4B-inc0 + 4B-inc1 (Clean Kept)** | Locked production build | `FFO #40–49` `8t` (3p, [p5_i4_ffo40-49_8t.json](benchmark-results/p5_i4_ffo40-49_8t.json)) | `648.97–661.33M` | `1.61 / 1.66 / 2.02 s` (best **`1.522 s`**) | `426.49M` nps | **KEPT** |
| **4B-inc0 + 4B-inc1 (Clean Kept)** | Locked production build | `FFO #50–59` `1t` / `8t` / `16t` ([8t](benchmark-results/p5_i4_ffo50-59_8t.json), [16t](benchmark-results/p5_i4_ffo50-59_16t.json)) | **`13,666,132,355`** / `14.74B` / `15.48B` | **`221.95 s`** / **`41.94 s`** / **`26.17 s`** | `1t`: **`-32.32 s` (`-12.7 %`)**, `61.57M` nps; `16t`: **`591.53M` nps**, beats both Edax AVX (`26.97 s`) & Egaroucid (`42.52 s`)! | **KEPT** |
| **4B-inc1p** | Static cell priority in `ordering_value(depth=1)` | `FFO #40–49` `1t` (1p) | `600,479,462` (`+662k`) | `8.651 s` | Shifts leaf order adversely | **Rejected** |
| **4B-depth0** | `depth=0` incremental at `16+e` NWS | `FFO #40–49` `1t` (1p) | `799,183,049` (`+33.2 %`) | `10.08 s` | Proves 1-ply NWS ordering is essential | **Rejected** |
| **4B-pv2** | TT-backed `search_inc(look=2)` in `end_window` | `FFO #40–49` / `#50–59` `1t` | `587.4M` / `14.06B` | `8.54 s` / `239.26 s` (`+17.3 s` vs kept) | Inflates `#50–59` by `+391M` nodes & `+17.3 s` | **Rejected** |

- **Verification:** Added `incremental_endgame_ordering_cross_tier_parity` in [search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp) (`14–19`e boards across `Portable`/`V3`/`V4`); `stello_tests.exe` passes `74/75` (`0` warnings, only deferred signature baseline).

### Work Item 5 — Endgame TT/ETC & `end_alpha_beta` Tightening (`5A`), Child-Side ESC (`5B`), 4-Empty Stability Cutoff (`5C`), & Shallow-Leaf Micro-Optimizations (`5D`)

All Item 5 sub-hypotheses were evaluated behind isolated runtime `--p5` flags (`clang-release`, `--cpu v4`, `hash-bits=19`, `100 %` exact scores & moves verified across all runs), and `5d-pcase` was additionally benchmarked completely flag-free (clean unconditional build) directly against the clean Item 4 binary. Every candidate failed to beat Item 4's clean flagship `FFO #50–59` (`1t`) wall time (`221.95 s`), so **all Item 5 candidates and temporary `--p5` / `esc_done` scaffolding were rejected and stripped cleanly**, confirming Item 4 as the optimal `1t` endgame kernel baseline (`5d-pcase` left an instructive register-pressure lesson).

| Variant | Scope | Suite / Threads | Nodes | Wall Time | Notes / Verdict |
|---|---|---|---:|---:|---|
| Control (`Item 4` binary + `--p5` branch overhead) | A/B comparison control | `FFO #40–49` `1t` (3p) | `599,817,912` | `9.57 / 10.01 / 9.51 s` (best `9.311 s`) | Baseline for `--p5` A/B (`#50–59` `1t`: `13,666,132,355` N, `236.67 s`; `random-pass`: `399.9M` / `4.925 s`) |
| **5A-store** | Store ETC `>alpha` cutoffs into `endgame_table` | `FFO #40–49` `1t` (3p) | `599,829,114` (`+11k`) | `9.66 / 10.20 / 10.37 s` (best `9.571 s`) | Extra TT stores & evictions without node savings -> **Rejected** |
| **5A-win** | Window tightening + prefetch in `end_alpha_beta` | `FFO #40–49` / `random-pass` | `599,788,351` (`-30k`) / `399.8M` | `9.146 s` (iso); `8.856 s` w/ `5c-sc4` (vs `8.825 s`) / `4.826 s` | Negligible `-0.005 %` pruning, neutral/slower in combos -> **Rejected** |
| **5A-min15** | Raise `etc_min` to `local_cutoff + 2` (`15` / `11`) | `FFO #40–49` / `random-pass` / `#50–59` | `597.7M` / `399.5M` / `13,600.6M` (combo) | `9.103 s` / **`5.105 s` (`+3.7 %` slower)** / `237.59 s` (combo vs `236.99 s`) | Hurts `endgame-random-pass` (`+0.180 s`) and adds `+0.60 s` on `#50–59` combo -> **Rejected** |
| **5B-esc / 5B-esc-pre** | Parent child-side stability (`stable_of`) w/ `esc_done` & popcount pre-filter | `FFO #40–49` / `random-pass` / `#50–59` | `598.8M` (`-1.0M` `#48` only) / `398.7M` / **`13,666,132,355` (`0` diff!)** | `9.125 s` / `4.755 s` / **`243.23 s` (`+6.56 s` slower!)** | `0` cutoffs on balanced `#50–59`, burns `+6.56 s` scanning children -> **Rejected** |
| **5C-sc4** | `last4_fast` stability cutoff w/ popcount precheck | `FFO #40–49` / `random-pass` / `random-low` / `#50–59` | `490.4M` (`-18.2 %`) / `242.3M` (`-39.4 %`) / `6.53M` / `13,465.3M` (`-1.47 %`) | `8.825 s` / `3.764 s` / `0.081 s` / **`242.36 s` (`+5.69 s` slower!)** | Only wins on lopsided boards; on close `#53–58` cuts `<0.1 %` while calling `stable_of` on millions of 4e nodes (`+5.69 s`) -> **Rejected** |
| **5D-sll** | Parity-ordered `5–6`e preserving `7->6` `known_legal` | `FFO #40–49` `1t` (3p) | `637,863,144` (`+6.3 %`) | `9.550 s` (`9.61–9.84 s`) | `lone_empties` outperforms parity at `5–6`e -> **Rejected** |
| **5D-highcut** | `score > alpha` fast flip short-circuit in `last1_fast` | `FFO #40–49` / `random-low` | `599,843,717` (`+26k`) / `6.83M` (`+39k`) | `9.432 s` / `0.086 s` | `simul_last_flip` is already faster -> **Rejected** |
| **5D-pcase (flag-free)** | Unconditional `PARITY_CASE[64]` / `SORT4_SHUF` `4+3` pre-sort in `last4_fast` | `FFO #40–49` / `random-pass` / `#50–59` `1t` | `600.1M` / `401.8M` / `13,629.8M` (`-0.27 %`) | `8.791 s` / `4.535 s` / **`240.09 s` (`+18.14 s` slower vs Item 4 `221.95 s`!)** | Scalar `12`-register `s3_p*` live state spills stack at every 4e node (`61.57M -> 56.77M` nps) -> **Rejected** |
| **Clean Item 5 (Item 4 kernel retained)** | All `--p5` scaffolding & rejected paths stripped | `FFO #40–49` `1t` (3p) / `random-pass` `1t` | `599,817,912` / `399,946,895` | `8.821 s` (`8.84/9.10/9.17 s`, `68.00M` nps) / `4.560 s` (`87.71M` nps) | **Verified clean baseline** |

- **Verification:** Added `leaf_solver_close_score_cross_tier_parity` in [search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp) (`<= 6`-empty `-2..+2` and child-pass boards across `Portable`/`V3`/`V4` vs `exact_minimax`, `[PASS]`); `stello_tests.exe` passes `75/76` (`0` compiler warnings, only deferred `stello_v3_all_105_signatures_match_baseline`).

### Work Item 6 — `8t`/`16t` YBWC Retuning & Desktop `Threads (Automatic)`

All parallel YBWC splits were retuned at compile time in [engine.hpp](../Stello.Cpp/src/search/engine.hpp#L50-L52) (`clang-release`, `--cpu v4`, `hash-bits=19`, `100 %` exact scores & moves verified), and desktop `Threads (Automatic)` ([ThreadCounts.cs](../Stello.Net/Stello.App/Models/ThreadCounts.cs#L12-L16)) was benchmarked directly (`15t` on this 16-logical-CPU machine).

| Configuration | Threads | `FFO #40–49` (3p best / passes) | `FFO #50–59` (1p) | Inflation vs `1t` (`#50–59`) | Verdict |
|---|---|---:|---:|---:|---|
| **`YBWC=14, SLAVES=4, TODO=2` (Baseline)** | `8t` / `16t` | **`1.531 s`** (`1.59/1.66/2.01`) / `1.355 s` (`1.41/1.36/1.43`) | **`42.04 s`** (`14.78B`) / `27.66 s` (`16.54B`; `26.17 s` in `p5_i4`) | **`+8.2 %`** / `+21.1 %` (`+13.2 %` `i4`) | **Global optimum — KEPT** |
| **`YBWC=15, SLAVES=4, TODO=2`** | `8t` / `16t` | `1.681 s` / `1.428 s` | `42.93 s` (`15.00B`) / `27.34 s` (`16.11B`) | `+9.8 %` / `+17.9 %` | Slower across suites -> **Rejected** |
| **`YBWC=16, SLAVES=4, TODO=2`** | `8t` / `16t` | `1.786 s` / `1.522 s` | `42.60 s` (`14.62B`) / `27.50 s` (`15.78B`) | `+7.0 %` / `+15.5 %` | Monotonically slower -> **Rejected** |
| **`YBWC=14, SLAVES=6, TODO=2`** | `8t` / `16t` | `1.562 s` / `1.350 s` | `43.88 s` (`15.20B`) / `26.89 s` (`16.00B`) | `+11.2 %` / `+17.1 %` | Hurts `8t` `#50–59` (`+1.84 s`) -> **Rejected** |
| **`YBWC=14, SLAVES=8, TODO=2`** | `8t` / `16t` | `1.616 s` / `1.347 s` | `42.66 s` (`15.19B`) / `26.18 s` (`15.54B`) | `+11.2 %` / `+13.7 %` | Hurts `8t` (`+0.62–0.72 s` & `+410M`) -> **Rejected** |
| **`YBWC=14, SLAVES=4, TODO=1`** | `8t` / `16t` | `1.612 s` / `1.354 s` | `41.25 s` (`14.46B`) / `26.74 s` (`15.82B`) | `+5.8 %` / `+15.8 %` | Slower `8t` `#40–49` & `16t` `#50–59` -> **Rejected** |
| **Desktop `Threads (Automatic)` (`Device - 1`)** | `15t` | `1.389 s` (`1.42/1.40/1.49`) | `27.84 s` (`16.21B`, `582.26M` nps) | `+18.6 %` | Matches `16t` (`27.66 s`) within `0.18 s` while keeping 1 UI thread free -> **Kept unchanged** |

- **Final `14 / 4 / 2` JSON artifacts saved:** [p5_final_ffo40-49_1t.json](benchmark-results/p5_final_ffo40-49_1t.json), [p5_final_ffo40-49_8t.json](benchmark-results/p5_final_ffo40-49_8t.json), [p5_final_ffo40-49_16t.json](benchmark-results/p5_final_ffo40-49_16t.json), [p5_final_ffo50-59_8t.json](benchmark-results/p5_final_ffo50-59_8t.json), [p5_final_ffo50-59_15t.json](benchmark-results/p5_final_ffo50-59_15t.json), [p5_final_ffo50-59_16t.json](benchmark-results/p5_final_ffo50-59_16t.json). Note `#50–59` `8t` node inflation dropped from Phase 4 Stage 0 `+24.8 %` (`159.48 s`) to **`+8.2 %` (`42.04 s`)**, a **`3.79×`** wall-time speedup.

### Work Item 7 — Bounded Research Spike & Explicit Exclusions

- **Othello Sensei Derivative / Best-First Search (`borassi/othello-sensei`):** Recorded as bounded architectural finding and kept strictly out of the production exact-margin solver: Sensei's derivative allocator optimizes promising interactive PV refinement (`best-first` expected-error minimization across tree leaves), whereas Stello's `Solve` mode already proves exact `FFO #40–49` in `8.81 s` (`1t`) / `1.355 s` (`16t`) and `FFO #50–59` in `221.95 s` (`1t`) / `26.17–27.66 s` (`16t`) inside fixed `32 MiB` hash memory without best-first tree heap growth. Any future interactive analysis derivative explorer belongs in a separate opt-in analysis path rather than `Solve`'s proof engine.
- **Explicitly excluded techniques (unmodified per Phase 5 plan & Phase 4/5 findings):**
  1. **Solid-Stone (`USE_SOLID`) TT normalization:** Excluded due to the documented 2026 Takuto Yamana early double-pass scoring hazard and `~0.1 %` guarded gain (disabled by default in Edax AVX).
  2. **Connected-region parity & unseeded MTD(f):** Excluded (earlier Stello 5.0 findings documented unseeded MTD(f) search-instability losses; `3C` uses bounded `±2` even-parity aspiration seeded from `mpc_est` with explicit WLD fallback).
  3. **General root clog search:** Excluded (previously rejected in Stello 5.0).
  4. **Larger default hash (`> 32 MiB`, `hb > 19`):** Excluded (Ryzen 7 7800X3D DTLB/V-Cache cliff previously confirmed in Stello 5.0 and Phase 4 Item 2).
  5. **Interior aspiration (`USE_ASPIRATION_NEGASCOUT`):** Excluded (disabled by default in Egaroucid, `setting.hpp:150`).

### Gate P5 — Verification Summary

- **Exactness & FFO Solver Speed (`clang-release --cpu v4`, `hash-bits=19`, 100 % exact scores & optimal moves):**
  - `FFO #40–49`: `1t` **`599,817,912`** N in **`8.810 s`** (`68.08M` nps; Stage 0 `p4`: `1,073.4M` N / `16.824 s`, `-44.1 %` N / `-47.6 %` time; [1t](benchmark-results/p5_final_ffo40-49_1t.json)); `8t` `649,277,711` N in **`1.531 s`** (`424.18M` nps vs `p4` `3.059 s`; [8t](benchmark-results/p5_final_ffo40-49_8t.json)); `16t` `704,821,940` N in **`1.355 s`** (`520.22M` nps vs `p4` `2.654 s`; [16t](benchmark-results/p5_final_ffo40-49_16t.json)).
  - `FFO #50–59`: `1t` **`13,666,132,355`** N in **`221.95 s`** (`61.57M` nps; Stage 0 `p4`: `30.51B` N / `531.02 s`, `-55.2 %` N / `-58.2 %` time); `8t` `14,782,356,413` N (`+8.2 %` inflation) in **`42.04 s`** (`351.62M` nps vs `p4` `159.48 s` [`+24.8 %`], **`3.79×`** speedup; [8t](benchmark-results/p5_final_ffo50-59_8t.json)); `15t` (`desktop auto`) `16,209,049,086` N in **`27.84 s`** (`582.26M` nps; [15t](benchmark-results/p5_final_ffo50-59_15t.json)); `16t` `15.48–16.54B` N in **`26.17–27.66 s`** ([i4 16t](benchmark-results/p5_i4_ffo50-59_16t.json), [final 16t](benchmark-results/p5_final_ffo50-59_16t.json), vs Stage 0 `p4` `95.01 s`, Edax AVX `26.97 s`, Egaroucid `42.52 s`).
  - Random endgame suites (`100 %` exact scores & moves): [endgame-random.txt](../Stello.Net/tools/Stello.Benchmark/Data/endgame-random.txt) `8t` (`21,540,721,263` N in `53.80 s`, `400.54M` nps); [endgame-random-pass.txt](../Stello.Net/tools/Stello.Benchmark/Data/endgame-random-pass.txt) `1t` (`399,946,895` N in `4.560 s`) & `8t` (`406,505,079` N in `0.735 s`); [endgame-random-low.txt](../Stello.Net/tools/Stello.Benchmark/Data/endgame-random-low.txt) `1t` (`6,785,998` N in `0.079 s`).
  - Signatures & docs updated: [stello-v3-signatures.txt](../Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt) (`100/100` midgame signatures unchanged; `FFO #40–44` node sum `121,968,686 -> 95,723,511`, `-21.5 %`, exact moves/scores/kinds/depths preserved) and [08-endgame-solver.md](../docs/08-endgame-solver.md).
- **Build, Parity, Sanitizers, & Platform Suites (`0` compiler warnings):**
  - All 5 C++ presets (`clang-release`, `clang-native`, `clang-sanitized`, `msvc-release`, `msvc-native`): **`76 passed, 0 failed`** (`zmm = 0` verified via `llvm-objdump -d` on both `clang-release` and `clang-native` `stello_engine.dll`).
  - Node WASM tests (after updating outdated `FFO #41` `MoveNow` expectations in [engine.test.mjs](../Stello.Cpp/tests/wasm/engine.test.mjs#L215-L232) and [EndgameTests.cs](../Stello.Net/Stello.Engine.Tests/EndgameTests.cs#L138-L158)): `engine.test.mjs` **`14/14`**, `engine-mt.test.mjs` **`6/6`**.
  - `.NET` Release (`Stello.Net.slnx`): **`0` warnings, `0` errors**; `Stello.Engine.Tests` **`522/522`**, `Stello.Net.Tests` **`127/127`**, `Egaroucid.Engine.Tests` **`120/120` passed (`8` skipped optional historic v3.0)**!
- **Timed Play Verification (measured distinct from exact-analysis speed):**
  - `mid-quality` ([p5_final_mid_quality.md](benchmark-results/p5_final_mid_quality.md), [json](benchmark-results/p5_final_mid_quality.json)): `200 ms` **`0.45 ± 0.15`** disc loss (`86.3 %` best, `9.3 %` solved, `24`e `25.0 %` solved); `1,000 ms` **`0.21 ± 0.10`** disc loss (`93.3 %` best, **`47.0 %` solved**, `24`e **`91.0 %` solved** / `0.02 ± 0.04` loss in `796 ms` avg).
  - Paired `starts-v6.txt` matches (`p5` `clang-release` vs frozen `stello_engine_p4.dll`):

| Match (`starts-v6.txt`) | Games | Score (`p5`) | Elo (`95 % CI`, LOS) | Discs/game | 1st Proven Solve | Selective / Midgame Depth | Result |
|---|---:|---|---|---:|---:|---:|---|
| **`500 ms` `1t`** ([json](benchmark-results/match_p5_vs_p4_500ms_1t.json), [md](benchmark-results/match_p5_vs_p4_500ms_1t.md)) | `1,174` | `+457 =311 -406` (**`52.2 %`**) | **`+15`** (`+4..+26`, `99.7 %`) | **`+0.2 ± 0.1`** | `23.6` vs `23.2`e | `25.40` vs `25.10` | **`p5` stronger (`p = 0.003`)** |
| **`2,000 ms` `1t`** ([json](benchmark-results/match_p5_vs_p4_2000ms_1t.json), [md](benchmark-results/match_p5_vs_p4_2000ms_1t.md)) | `600` | `+220 =183 -197` (**`51.9 %`**) | **`+13`** (`+1..+26`, `98.0 %`) | **`+0.2 ± 0.1`** | `25.7` vs `25.3`e | `28.68` vs `28.33` | **`p5` stronger (`p = 0.020`)** |
| **`500 ms` `8t`** ([json](benchmark-results/match_p5_vs_p4_500ms_8t.json), [md](benchmark-results/match_p5_vs_p4_500ms_8t.md)) | `600` | `+206 =180 -214` (`49.3 %`) | `-5` (`-22..+13`, `30.1 %`) | `-0.1 ± 0.2` | `26.1` vs `25.8`e | `28.60` vs `28.26` | **Statistical parity** |

---

## Phase 6: Evaluation (Decision-Focused Training & Track A1)

Control model: shipped `stello-eval.bin` (`egaroucid16 + mobility` × 60 stages, Format v3, `16` units/disc). Control binary snapshot: `Stello.Cpp/ref/stello_engine_p5.dll` (`SHA-256: E7FFDD625298E5E847E79FD4FEA0D3B3F3D2FDEFFA113717908F320C6414315E`, clean `clang-release` Phase 5 build at `ce0fe7e`).

### Stage 0 — Disjoint Splits (`Training data/stello-bin-v6`) & `MpcCommand` Fix

- **Symmetry-invariant opening-family splits ([TrainingData.cs](../Stello.Net/tools/Stello.Trainer/TrainingData.cs), [ConvertCommand.cs](../Stello.Net/tools/Stello.Trainer/ConvertCommand.cs)):** Added `Split.Mpc`, 8-way D4 `CanonicalBoard` / `CanonicalBoardHash`, and `SplitOfV6` (`Validation 2 %`, `Test 2 %`, `Mpc 2 %`, `Train 94 %`). Under `--split-mode v6`, `v0002` game records are assigned strictly by their ply-8 (`12`-disc) opening-family canonical hash, and `0001` standalone positions by their own D4-canonical hash.
- **MPC split isolation fix ([MpcCommand.cs](../Stello.Net/tools/Stello.Trainer/MpcCommand.cs)):** Both `mpc` and `mpc-end` now default to `Split.Mpc` whenever `mpc-d*.bin` exists in `--data` (`--split auto|mpc|test`), leaving `Split.Test` untouched for final evaluation and move-regret testing.
- **Generated `Training data/stello-bin-v6` (`5,226` files, `52,000,000` games, `0` skipped, cap `10M`/discs, `499,512,335` total positions):**
  - `Train`: **`469,162,864`** (`93.92 %`)
  - `Validation`: **`9,992,128`** (`2.00 %`)
  - `Test` (untouched held-out eval + regret): **`10,224,974`** (`2.05 %`)
  - `Mpc` (disjoint MPC/MPC-end calibration): **`10,132,369`** (`2.03 %`)
  - Existing `Training data/stello-bin` (`1,040,276` test positions) kept untouched solely as a historical regression diagnostic.
- **Verification:** `TrainingData_CanonicalBoardHashIsInvariantAcrossAllEightD4Symmetries` and `TrainingData_SplitOfV6CoversAllFourDisjointSplitsWithExpectedShares` pass in `Egaroucid.Engine.Tests` (`4/4` trainer tests, `0` `.NET` build warnings).

### Track A1 Corpus Generation & Independent Teacher Cross-Check (`Training data/stello-a1-v6`)

- **Tooling & fixes (`Stello.Trainer`):** Implemented `LabeledData.cs`, `GenerateA1Command.cs` (`relabel-a1`, `selfplay-a1`, `regret-set-v6`, `crosscheck-a1`, `VerifySplitDisjointness`), `RegretCommand.cs` (`eval-regret`), and `CoordRoundOptimizer.cs` (`0` build warnings, `6/6` trainer tests passing). Fixed a subtle midgame depth fallthrough at `21` empties (`ENDGAME_DISTANCE = 8` caused `FixedDepth(14)` to solve `21e` exact — capped midgame label depth to `Math.Max(1, empties - 9)`).
- **Corpus inventory (`513` files, `0.41 GB`):**
  - `test-regret-v6.sib`: **`1,505`** untouched Stage-0 `Split.Test` roots (`14,824` legal children across `d12..d54`, `depth 16` / exact `<= 22e`).
  - `relabel-a1` (`d06..d58`, up to `150k` train / `10k` val / `10k` test per `d`, D4-deduplicated, `depth 14` / `low 12` / exact `<= 19e` + exact `21e..20e` on `d43 Val/Test`): **`7,896,984`** matched `(old, new)` pairs (`1,004+` `Split.Test` canonical collisions skipped).
  - `selfplay-a1` (`250,000` depth-6 off-policy self-play games + `5,901` unique `opening-book.txt` / `starts-v6.txt` seeds + forced passes): **`1,076,613`** self/book/pass roots (`d06..d57`) + **`167,267`** sibling groups (**`1,623,149`** legal children uniformly across `d08..d55`, `depth 12` / exact `<= 18e`).
- **Strict leakage verification:** `VerifySplitDisjointness` checked all **`17,570,306`** `Train` + `Validation` records (`.lab` + `.sib` children) against Stage 0 `Split.Test` (`test-d*.bin`) and confirmed **`0` D4-canonical overlaps**.
- **Independent teacher cross-check ([a1_crosscheck.md](benchmark-results/a1_crosscheck.md), `2,000` `d16..d50` positions + `300` sibling roots):**

| Comparison | Heuristic N (`d16..d43`) | MAE (discs) | Signed Bias (`A - B`) | Exact Discrepancies (`<= 20`e) | Close (`\|y\| <= 12`) MAE | Blowout (`> 12`) MAE |
|---|---:|---:|---:|---:|---:|---:|
| Stello vs Edax AVX | 1,620 | 1.644 | `+0.001` | **`0 / 380`** | 1.418 | 1.943 |
| Stello vs Egaroucid C++ | 1,620 | 1.243 | `-0.392` | **`0 / 380`** | 1.089 | 1.429 |
| Edax AVX vs Egaroucid C++ | 1,620 | 1.096 | `-0.393` | **`0 / 380`** | 0.936 | 1.288 |

  - **Sibling pairwise move rank agreement (`14,027` non-tied pairs, gap `>= 1.0`):** Stello vs Edax **`95.04 %`**, Stello vs Egaroucid **`96.62 %`**, Edax vs Egaroucid **`96.21 %`**.

### Track A1 Isolated Ablations (`eval-regret` on Untouched `Split.Test` + `midgame-exact.txt`)

All ablations hold the architecture (`egaroucid16 + mobility × 60`, Format v3, `16` units/disc), hyperparameters (`--smooth 0 --rate 0.15 --patience 15 --loops 1000 --min-appear 10 --prior 1`), and update budget identical, isolating one factor at a time (`test-regret-v6.sib`: `1,505` roots; `Split.Test` static: `231,671` relabeled `d06..d58` positions; `midgame-exact.txt`: `300` exact roots):

#### 1A-labels & 1A-dist (`old` vs `new` labels, blending weight, + self-play / siblings / book / forced passes)

| Experiment | `Split.Test` `d=0/1` / `d=2` / `d=3` regret | `Split.Test` Best % (`d=0/1`) | Rank acc | `Split.Test` MAE / RMSE (Close / Blowout) | `midgame-exact.txt` `d=0/1` / `d=2` / `d=3` |
|---|---:|---:|---:|---:|---:|
| Shipped `stello-eval.bin` (`10M/d` ref) | `2.568 / 1.784 / 1.498` | `48.31 %` | `83.51 %` | `3.6484 / 4.8558` (`3.4479 / 4.5581`) | `3.113 / 2.287 / 1.927` |
| `1a-old-same` (`150k/d` game outcomes) | `4.120 / 2.694 / 2.018` | `41.26 %` | `77.34 %` | `4.4736 / 6.0816` (`3.9972 / 6.8030`) | `4.647 / 2.533 / 2.373` |
| `1a-new-same` (exact same boards, deep/exact) | **`3.598 / 2.502 / 1.887`** | **`43.46 %`** | **`79.00 %`** | **`4.1846 / 5.7691`** (`3.6615 / 6.5627`) | **`4.287 / 2.320 / 2.280`** |
| `blend-2m-w0` (`2M/d` `stello-bin-v6` only) | **`2.644`** `/ 1.862 /` **`1.570`** | **`47.91 %`** | `82.81 %` | `3.7763 / 5.0416` (`3.5538 / 4.8081`) | `3.033 / 2.320 / 2.053` |
| `blend-2m-w4` (`+relabel-a1` @ weight `4`) | `2.701 /` **`1.840`** `/ 1.589` | `47.51 %` | **`83.01 %`** | `3.6905 /` **`4.9497`** (`3.4504 /` **`4.7677`**) | `2.820 / 2.207 /` **`1.847`** |
| `blend-2m-w8` (`+relabel-a1` @ weight `8`) | `2.747 / 1.863 / 1.639` | `47.44 %` | `82.96 %` | **`3.6866`** `/ 4.9557` (**`3.4317`** `/ 4.8099`) | `2.813 / 2.120 / 1.873` |
| `blend-2m-w16` (`+relabel-a1` @ weight `16`) | `2.847 / 1.845 / 1.659` | `46.51 %` | `82.70 %` | `3.7178 / 5.0114` (`3.4432 / 4.9059`) | **`2.773 / 2.073`** `/ 1.940` |
| `1a-dist-2m` (`2M/d + new,self,sib` @ `3`, `d>=8`) | **`2.635 / 1.814 / 1.567`** | **`48.37 %`** | **`83.50 %`** | `3.7166 / 4.9813` (`3.4831 / 4.7787`) | **`2.507 / 1.893`** `/ 2.120` |

- **1A Findings:** On identical `150k/d` boards, deep minimax relabels reduced 1-ply regret by **`-0.522`** discs (`4.120 -> 3.598`) and static MAE by **`-0.289`** discs (`4.474 -> 4.185`). Blending `new` at moderate share (`w=4`–`8`) improved Close MAE (`3.554 -> 3.432`) and `midgame-exact` regret (`3.033 -> 2.813`), while `w=16` overfit the `150k/d` subset. Expanding distribution with off-policy self-play, sibling children, opening book, and forced passes (`1a-dist-2m`, `d >= 8`) cut `midgame-exact` `d=0/1` further to **`2.507`** (`60.67 %` best, beating shipped `10M`'s `3.113` / `55.33 %`) and `d=2` to **`1.893`** (`65.67 %` best), lifting `Split.Test` rank accuracy (`82.81 % -> 83.50 %`).

#### 1B — Pairwise Sibling-Difference Loss (`--pair-weight`, `--pair-min-gap 1.0`, identical scalar pool & budget)

| `--pair-weight` (`2M/d + new,self,sib @ 3`) | `Split.Test` `d=0/1` / `d=2` / `d=3` regret | `Split.Test` Best % (`d=0/1`) | Rank acc | `Split.Test` MAE / RMSE | `midgame-exact.txt` `d=0/1` / `d=2` / `d=3` (Rank acc) |
|---|---:|---:|---:|---:|---:|
| `0` (`1a-dist-2m`, scalar only) | `2.635 / 1.814 / 1.567` | `48.37 %` | `83.50 %` | `3.7166 / 4.9813` | **`2.507`** `/ 1.893 /` **`2.120`** (`83.70 %`) |
| `0.25` | **`2.616 / 1.805`** `/ 1.564` | **`48.57 %`** | `83.51 %` | `3.7169 / 4.9819` | **`2.507 / 1.880`** `/ 2.167` (`83.72 %`) |
| `0.5` | `2.647 / 1.824 /` **`1.557`** | `48.44 %` | `83.50 %` | **`3.7158 / 4.9814`** | `2.520 / 1.913 / 2.180` (`83.71 %`) |
| `1.0` | `2.638 /` **`1.801`** `/ 1.579` | `48.44 %` | **`83.52 %`** | `3.7179 / 4.9836` | `2.520 / 1.913 / 2.133` (`83.75 %`) |

- **1B Finding:** `--pair-weight 0.25` improved `Split.Test` across all 3 depths (`2.635 -> 2.616`, `48.57 %` best move vs `48.31 %` shipped `10M`; `d=2 1.814 -> 1.805`; `d=3 1.567 -> 1.564`) and `midgame-exact` `d=2` (`1.893 -> 1.880`) at `0 %` inference cost while preserving static calibration (`3.7169`).

#### 1C — Separated Post-Training & Optimizer Controls

| Control (`2M/d + new,self,sib @ 3, pw=0.25`) | `Split.Test` `d=0/1` / `d=2` / `d=3` regret | `Split.Test` Best % | `Split.Test` MAE / RMSE (`\|pred\| > 64`) | `midgame-exact.txt` `d=0/1` / `d=2` / `d=3` (Rank acc) | Decision |
|---|---:|---:|---:|---:|---|
| Baseline nearest `1/16` (`1b_pw0.25`) | `2.616 / 1.805 / 1.564` | `48.57 %` | `3.7169 / 4.9819` (`0.29 %`) | `2.507 / 1.880 / 2.167` (`83.72 %`) | Ref |
| `1c-float` (same `.ckpt` @ `u=256`) | `2.599 / 1.834 / 1.554` | `48.31 %` | `3.7148 / 4.9798` (`0.29 %`) | **`2.493`** `/ 1.867 / 2.120` (`83.78 %`) | Ref (`~float`) |
| **`1c-round`** (same `.ckpt`, `--coord-round on`) | `2.595 / 1.816 /` **`1.546`** | `48.64 %` | `3.7155 / 4.9801` (`0.31 %`) | `2.507 /` **`1.840`** `/ 2.133` (`83.72 %`) | **Keep** |
| `1c-clip64` (`--clip-pred 64`) | `2.592 / 1.861 / 1.598` | `48.64 %` | **`3.6999 / 4.9630`** (`0.43 %`) | `2.513 / 2.080 / 2.047` (`83.84 %`) | Reject |
| **`1c-eglr`** (`--lr-mode egaroucid`) | **`2.558 / 1.782 / 1.556`** | **`48.77 %`** | `3.7051 / 4.9688` (`0.29 %`) | `2.607 / 2.073 /` **`1.927` (`84.00 %`)** | **Keep** |

- **1C Findings:**
  - `coord-round`: Starting from the exact frozen `1b_pw0.25.ckpt` float solution, CSR coordinate-rounding hill-climb beat both `nearest 1/16` (`2.616 -> 2.595` at `d=0/1`, `1.564 -> 1.546` at `d=3`; `midgame-exact` `d=2 1.880 -> 1.840`) and `u=256` (`2.599 / 1.834 / 1.554`), recovering `~77 %` of quantization RMSE loss.
  - `clip-pred 64`: Lowered static MAE (`3.700`, Close `3.469`, Blowout `4.717`), but increased `|pred| > 64` saturation (`0.29 % -> 0.43 %`) and hurt `d=2/3` minimax regret (`1.861 / 1.598`). Rejected.
  - `lr-mode egaroucid`: Scaling per-weight step outside Adam (`lr = step * 50 / min(50, appear)`) with `stello` gradient normalization dropped `Split.Test` `d=0/1` to **`2.558`** (`48.77 %` best) and `d=2` to **`1.782`** (beating `10M` shipped `2.568 / 1.784` even on a `2M` background), lowered static MAE (`3.7051`), raised `midgame-exact` pairwise rank accuracy to **`84.00 %`**, and kept late-stage `freq` vs `rare` bucket validation MAEs well-controlled (`d58: freq 4.123 vs rare 4.255`). Adopted.

### Full `10M/disc` Production Model (`a1-winner-10m-full.bin` vs `a0-v6-10m.bin` vs Shipped Phase 5)

Trained full `10M/disc` Stage-0 baseline (`a0-v6-10m.bin`, `8,886,378` B) and Track A1 winner (`a1-winner-10m-full.bin`, `8,999,179` B; `10M/d` background + `relabel/selfplay/sib @ weight 10`, `--pair-weight 1.0`, `--lr-mode egaroucid`, `--coord-round on`, stages `6..58` plus stages `54..59` finished cleanly on `d59..64`):

| Model | `Split.Test` `d=0/1` / `d=2` / `d=3` regret | `Split.Test` Best % (`d=0/1`) | Rank acc (`Split.Test`) | `Split.Test` Static MAE / RMSE (`Close <=16` / `Blowout >=32`) | `midgame-exact.txt` `d=0/1` / `d=2` / `d=3` (`Best %`, `Rank acc`) | Legacy `1,040,276` MAE / RMSE (`1–5`e) |
|---|---:|---:|---:|---:|---:|---:|
| Shipped Phase 5 ([report](benchmark-results/a1_report_p5_shipped.md), [regret](benchmark-results/a1_regret_p5_shipped.md)) | `2.568 / 1.784 / 1.498` | `48.31 %` | `83.51 %` | `3.6484 / 4.8558` (`3.4479 / 4.5581`) | `3.113 / 2.287 / 1.927` (`55.33 %` / `83.52 %`) | `4.97 / 6.74` (`2.52 / 3.78`) |
| `a0-v6-10m.bin` ([report](benchmark-results/a1_report_a0_10m.md), [regret](benchmark-results/a1_regret_a0_10m.md)) | `2.594 / 1.807 / 1.507` | `48.44 %` | `83.53 %` | `3.6820 / 4.9062` (`3.4754 / 4.6279`) | `3.060 / 2.333 / 1.793` (`56.33 %` / `83.45 %`) | **`4.91 / 6.65`** (`2.49 / 3.73`) |
| **`a1-winner-10m-full.bin`** ([report](benchmark-results/a1_report_winner_10m_full.md), [regret](benchmark-results/a1_regret_winner_10m_full.md)) | **`2.494 / 1.751 / 1.482`** | **`48.90 %`** | **`83.80 %`** | **`3.6430`** `/ 4.8773` (**`3.4241`** `/ 4.6291`) | **`2.560 / 2.280 / 1.707`** (**`58.33 %` (`66.00 %` @ `d3`) / `84.00 %`**) | `4.93 / 6.69` (**`2.48 / 3.73`**) |

- Note why incremental completion on `d59..64` mattered: before adding stages `54..59` via `--checkpoint-in`, `1–5`-empty MAE was `4.11` (`a1-winner-10m`); adding stages `54..59` dropped `1–5`-empty MAE to **`2.48`** (`RMSE 3.73`, beating both shipped `2.52` and Egaroucid `2.51`).

### Disjoint `Split.Mpc` Calibration & Tail Check

Measured on disjoint `Training data/stello-bin-v6` `Split.Mpc` (`39,248` midgame deep-shallow pairs across `109` cells; `1,239` endgame pairs across `120` cells):
- **Midgame `Split.Mpc` OLS fit:**
  - Phase 5 (`stello-eval.bin`): `σ = 1.9249 + 0.8260 x + 1.1470 x² - 0.4955 s + 0.2286 d` (`5.1 %` avg rel err, `19.5 %` worst, mean `-0.21` discs).
  - Track A1 (`a1-winner-10m-full.bin`): `σ = 1.8994 + 1.1892 x + 0.8250 x² - 0.5044 s + 0.2289 d` (`5.1 %` avg rel err, `20.7 %` worst, mean `-0.21` discs).
  - Midgame tail exceedance (`n = 39,248`, `>1.65σ / >1.96σ / >2.33σ / >2.58σ`): shipped [engine.cpp](../Stello.Cpp/src/search/engine.cpp#L49) eq **`9.36 % / 5.58 % / 3.05 % / 2.08 %`** vs A1 fitted eq `8.94 % / 5.30 % / 2.91 % / 2.00 %`.
- **Endgame `Split.Mpc` OLS fit:**
  - Phase 5: `σ = 5.5445 + 2.3984 x - 2.7629 x² - 0.2583 s` (`7.8 %` avg rel err, `31.4 %` worst, mean `-0.40` discs).
  - Track A1: `σ = 8.5235 - 6.0903 x + 3.3225 x² - 0.2679 s` (`7.6 %` avg rel err, `24.9 %` worst, mean `-0.42` discs).
  - Endgame tail exceedance (`n = 1,239`, `>1.65σ / >1.96σ / >2.33σ / >2.58σ`): shipped [engine.cpp](../Stello.Cpp/src/search/engine.cpp#L75) eq **`8.47 % / 4.20 % / 2.42 % / 1.29 %`** (safer vs A1 fitted `8.96 % / 4.84 % / 2.58 % / 1.61 %`).
- **A/B MPC Match Verdict (`1,174` games @ `500 ms 1t`):** Keeping shipped [engine.cpp](../Stello.Cpp/src/search/engine.cpp) MPC scored **`51.1 %`** (`+7` Elo, LOS `84.3 %`), whereas swapping in the refitted `Split.Mpc` constants dropped to **`49.4 %`** (`-4` Elo, LOS `26.7 %`). Kept shipped [engine.cpp](../Stello.Cpp/src/search/engine.cpp) MPC unchanged.

### Pre-Clock Diagnostics & Clock Matches vs Frozen Phase 5 (`stello_engine_p5.dll`)

All matches compare adopted `a1-winner-10m-full.bin` (`B`) against frozen `Stello.Cpp/ref/stello_engine_p5.dll` (`A`, `SHA-256: E7FFDD625298E5E847E79FD4FEA0D3B3F3D2FDEFFA113717908F320C6414315E`, `hash-bits=19`, `book=off`, paired `starts-v6.txt`):

| Check / Match | Games / Pos | Score / Loss (`A1` vs `P5`) | Elo (`95 % CI`, LOS) | Discs / Solved / Best | Depth / nps | Report |
|---|---:|---|---|---|---:|---|
| **`d=10 selective=off`** | `200` g | `+89 =23 -88` (`50.2 %`) | `+2` (`-37..+41`, `53.5 %`) | `-0.5 ± 1.0` discs | `10.00` / `20.29M` vs `20.26M` | [md](benchmark-results/match_a1_vs_p5_d10_seloff_200g.md) |
| **`mid-quality` `200 ms`** | `300` pos | `a1 0.49 ± 0.16` vs `p5 0.43 ± 0.14` | paired `-0.07 ± 0.12` | `86.3 %` vs `86.7 %` best, `11.7 %` solved | `196` vs `197 ms` | [md](benchmark-results/a1_vs_p5_midquality.md) |
| **`mid-quality` `1,000 ms`** | `300` pos | `a1 0.17 ± 0.09` vs `p5 0.17 ± 0.09` | paired `+0.01 ± 0.03` | **`95.0 %` vs `94.3 %` best**, `54.3 %` vs `55.0 %` | `859` vs `861 ms` | [md](benchmark-results/a1_vs_p5_midquality.md) |
| **`500 ms` `1t` (refit MPC)** | `1,174` g | `+425 =309 -440` (`49.4 %`) | `-4` (`-18..+10`, `26.7 %`) | `0.0 ± 0.2` discs, `23.9`e | `25.63` vs `25.90` / `40.48M` | [md](benchmark-results/match_a1_mpc_vs_p5_500ms_1t_1174g.md) |
| **`500 ms` `1t` (shipped MPC)** | `1,174` g | `+427 =345 -402` (**`51.1 %`**) | **`+7`** (`-7..+22`, `84.3 %`) | `0.0 ± 0.2` discs, `23.9`e | `25.68` vs `25.88` / `40.87M` vs `42.40M` | [md](benchmark-results/match_a1_vs_p5_500ms_1t_1174g.md) |
| **`2,000 ms` `1t` (shipped MPC)** | `600` g | `+217 =198 -185` (**`52.7 %`**) | **`+19`** (**`+3..+34`, `99.1 %`**) | **`+0.1 ± 0.1`** discs, `25.9`e | `28.99` vs `29.12` / `46.80M` vs `48.10M` | [md](benchmark-results/match_a1_vs_p5_2000ms_1t_600g.md) |
| **`500 ms` `8t` (shipped MPC)** | `600` g | `+213 =177 -210` (`50.2 %`) | `+2` (`-16..+19`, `57.7 %`) | `0.0 ± 0.2` discs, `26.1`e | `28.48` vs `28.61` / `216.50M` vs `218.65M` | [md](benchmark-results/match_a1_vs_p5_500ms_8t_600g.md) |

- **Adopt Decision:** Across **`2,374`** production clock games (`shipped MPC`), Track A1 wins cleanly at `2,000 ms 1t` (**`52.7 %`, `+19` Elo, `LOS 99.1 %`**), leans ahead at `500 ms 1t` (`51.1 %`, `+7` Elo, `LOS 84.3 %`), holds parity at `500 ms 8t` (`50.2 %`, `+2` Elo), leads on `Split.Test` minimax regret (`2.494 / 1.751 / 1.482`), and improves `1,000 ms` `mid-quality` best-move rate (`94.3 % -> 95.0 %`). Adopted into [stello-eval.bin](../Stello.Net/Book/stello-eval.bin).

### Track A1 Adoption, Native/WASM Metrics & Cross-Platform Verification

- **Adopted model & regenerated fixtures:**
  - Copied `a1-winner-10m-full.bin` -> [stello-eval.bin](../Stello.Net/Book/stello-eval.bin) (`8,999,179` B raw / `8.58` MiB).
  - Regenerated [positions.txt](../Stello.Cpp/tests/data/positions.txt), [patterns.txt](../Stello.Cpp/tests/data/patterns.txt), and [perft.txt](../Stello.Cpp/tests/data/perft.txt) via `Stello.Benchmark parity-data`.
  - Regenerated all `105` lines in [stello-v3-signatures.txt](../Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt) (`5/5` FFO #40–44 exact moves, scores, `Exact` kinds, and depths unchanged; node sum `95,723,511 -> 99,296,671`).
  - Updated eval-dependent test fixtures in [test_main.cpp](../Stello.Cpp/tests/test_main.cpp#L19), [search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp#L398-L424) (`g01e48` d1 `-218 / -1212`, TT aging `1,202,754` N, `g21e28` `-275 -> -668`, `g01e48` d7/d8 `243 -> -43`, `g23e28` d12 `1,137`, negative early-exit fixture switched from `g24e28` to `g59e28` `C7` since `g24e28` switched briefly to `g4` at `d11` and `g28e28` extended `soft_ms` via a `249`-cp `d11->d12` drop), [NativeEngineTests.cs](../Stello.Net/Stello.Engine.Tests/NativeEngineTests.cs#L100), [BookLearnerTests.cs](../Stello.Net/Stello.Engine.Tests/BookLearnerTests.cs#L211-L217), [BookCalclibTests.cs](../Stello.Net/Stello.Engine.Tests/BookCalclibTests.cs#L37-L42) (`d3` depth-4 best moved from `c3` to `c5 = 193` vs `c3 = 62`, `e3 = 31`), and [engine.test.mjs](../Stello.Cpp/tests/wasm/engine.test.mjs#L161).
- **Native & WebAssembly packaging / speed (`hash-bits=19`):**
  - Native `clang-release`: `mid-bench d=12` (`3` passes, fresh TT per pos) **`6,787,149`** N in **`0.307 s` (`22.09M` nps)**; `solve-bench FFO #40–49` `1t` **`583,779,510`** N in **`8.265 s` (`70.63M` nps, 10/10 exact)**.
  - WebAssembly packages rebuilt via `Stello.Web`:
    - Single-threaded [stello_wasm_bg.wasm](../Stello.Net/Stello.Web/wwwroot/engine/stello_wasm_bg.wasm): **`9,314,326` B** (`8.88` MiB) raw / **`9,099,708` B** (`8.68` MiB) gzip / **`9,075,267` B** (`8.65` MiB) brotli; Node `initSync` `5.3 ms`, `init(19)` **`418.9 ms`**, linear RAM **`225.2 MiB`** (`236,126,208` B); `mid-d12` (100 pos, shared TT) `6,707,377` N in `455.8 ms` (`14.72M` nps); `FFO #40–44` `99,296,671` N in `2,181.1 ms` (`45.53M` nps).
    - Threaded [stello_wasm_bg.wasm](../Stello.Net/Stello.Web/wwwroot/engine-mt/stello_wasm_bg.wasm): **`9,347,054` B** (`8.91` MiB) raw / **`9,112,929` B** (`8.69` MiB) gzip / **`9,084,510` B** (`8.66` MiB) brotli; `4` threads `init(19)` **`409.8 ms`**, RAM **`228.3 MiB`** (`239,337,472` B); `4t` `mid-d12` `9,115,726` N in `266.6 ms` (`34.19M` nps); `4t` `FFO #40–44` `98,989,290` N in `652.0 ms` (`151.81M` nps).
- **Cross-platform verification (`0` warnings everywhere):**
  - All `5/5` C++ presets (`clang-release`, `clang-native`, `clang-sanitized`, `msvc-release`, `msvc-native`): `0` warnings, `3/3` CTest suites (`76/76` `stello_tests`, `stello_cli_version`, `stello_cli_microbench`) passed.
  - `zmm = 0` confirmed via `llvm-objdump -d` on both `clang-release` and `clang-native` `stello_engine.dll`.
  - `.NET` `Stello.Net.slnx -c Release`: `0` warnings, `0` errors; `Stello.Engine.Tests` **`522/522`**, `Stello.Net.Tests` **`127/127`**, `Egaroucid.Engine.Tests` **`125/125`** (`8` optional historic v3.0 skipped).
  - Node WASM tests: [engine.test.mjs](../Stello.Cpp/tests/wasm/engine.test.mjs) **`14/14`** + [engine-mt.test.mjs](../Stello.Cpp/tests/wasm/engine-mt.test.mjs) **`6/6`** (**`20/20`**).

---

### Phase 6 Track A2: Pattern Geometry (`stello16`), Rare-Gated Parity Shrinkage (`2B`), Joint 2D Mobility (`Format v4`), & Adoption (2026-11-30)

- **Reference freezes (`Stello.Cpp/ref/`):**
  - Frozen Track A1 native engine: `stello_engine_a1.dll` (`SHA-256: F0A06F51BC6E3F5F9BD6B11576743FCA0C17297C1102762998F03B3633138CB0`), alongside Phase 5 `stello_engine_p5.dll` (`SHA-256: E7FFDD625298E5E847E79FD4FEA0D3B3F3D2FDEFFA113717908F320C6414315E`).
- **Engine & trainer upgrades (`0` build warnings):**
  - **Format v4 (`2A` joint 2D mobility residuals, [weights.hpp](../Stello.Cpp/src/eval/weights.hpp), [weights.cpp](../Stello.Cpp/src/eval/weights.cpp), [EvalWeights.cs](../Stello.Net/Stello.Engine/Evaluation/EvalWeights.cs)):** Added `kMobility2DVersion = 4`, `CoarseMobBin(m) ∈ [0..15]`, and `256` delta-i16 coarse `(omBin, pmBin)` residuals per stage, expanded at load time into one contiguous `48 × 48` table (`MOBILITY_2D_TABLE_STRIDE = 2,304`) with a single `mob_2d_table_` lookup in `mobility_bonus` and `EvalWeights::create` `int16` overflow checks (`EvalErrorKind::DoesNotFit`), preserving Format v2/v3 compatibility.
  - **`stello16` exact-64-slot pattern set (`2C`, [patterns.hpp](../Stello.Cpp/src/eval/patterns.hpp), [patterns.cpp](../Stello.Cpp/src/eval/patterns.cpp), [engine.cpp](../Stello.Cpp/src/search/engine.cpp), [Patterns.cs](../Stello.Net/Stello.Engine/Evaluation/Patterns.cs)):** Added named 64-feature set `stello16`, replacing `narrow-triangle` (`a1 b1 c1 d1 e1 a2 b2 a3 a4 a5`) with `center10` (`c2 d2 e2 f2 c3 d3 e3 f3 d4 e4`), keeping `egaroucid16` intact and mapping both to the 16-pattern MPC table branch.
  - **Trainer (`2A + 2B`, [TrainCommand.cs](../Stello.Net/tools/Stello.Trainer/TrainCommand.cs), [CoordRoundOptimizer.cs](../Stello.Net/tools/Stello.Trainer/CoordRoundOptimizer.cs), [A2AuditCommand.cs](../Stello.Net/tools/Stello.Trainer/A2AuditCommand.cs)):** Fixed same-parity stage fallback (`PickNearestTrainedStage`), added `.raw` + `.counts` (`SCNT`) checkpointing, same-parity neighbor shrinkage (`--parity-mode post|pass2`, `--parity-shrink`, `--parity-rare-gate` eliminating unbacked rare-feature gzip bloat), `--mobility 2d --mob2d-prior 100.0` joint Adam training, and offline diagnostics (`audit-mob2d`, `audit-shapes`, `audit-shape-replacements`, `audit-2b`).

#### Stage 1 Offline Diagnostics & Stage 2/3A `2M/disc` Ablations

- **`audit-mob2d` ([report](benchmark-results/a2_audit_mob2d.md)):** Post-hoc 2D residual at `lambda = 50` on Track A1 `stello-eval.bin` lowered forced-pass MAE (`3,402` pos: `3.6888 -> 3.6361`), `om<=4 && pm<=4` MAE (`6,478` pos: `4.7292 -> 4.6965`), and `Split.Test` `min(om,pm)<=4` `d=0` regret (`2.894 -> 2.778`), while `All Split.Test` MAE shifted `3.6430 -> 3.6476`.
- **`audit-shapes` ([report](benchmark-results/a2_audit_shapes.md)) & `audit-shape-replacements` ([report](benchmark-results/a2_audit_shape_replacements.md)):** Leave-one-out on `d in {16, 26, 36, 46}` (`500k/d`) identified `narrow-triangle` (`963,693` B, `Δ Val RMSE = -0.0220`, `Δ Test MAE = -0.0060`) and `cross` (`641,788` B, `-0.0111 / +0.0020`) as the weakest costly shapes; at `2M/d`, replacing `narrow-triangle` with `center10` (`rep2_nt_center10`) improved Val RMSE `7.2945 -> 7.2747` (`-0.0198`), Test MAE `3.5155 -> 3.4847` (`-0.0307`), and cut 4-stage size `558,393 -> 546,921` B.
- **Ungated vs rare-gated `2B` (`2M/d`, [compact report](benchmark-results/a2_2b_compact.md)):** Ungated `post_k*` kept `appear < 10` weights nonzero (`7.80 -> 10.58 MB`); `--parity-rare-gate 999999999` (`strict`) kept zero bloat (`7,793,262` B) while matching the accuracy gain.
- **Full `60`-stage `2M/disc` Showdown (`Split.Test`, `231,671` pos; [table](benchmark-results/a2_stage3a_showdown.md), [eval-regret](benchmark-results/a2_2c_regret_stello16_2b_2m.md)):**

| Model (`60` stages, `2M/d`, `stello-bin-v6` + `new,self,sib @ 3`) | Size (B) | Static MAE (RMSE) | Rare `<10` / Med `10..49` / Early `d<=16` | `Split.Test` `d=0 / 2 / 3` (Best@3, Rank) | `mid-exact` `d=0 / 2 / 3` (Best@3) |
|---|---:|---:|---:|---:|---:|
| `ctrl` (`egaroucid16` baseline) | `7,803,886` | `3.7061 (4.9650)` | `5.3736 / 4.6136 / 2.8438` | `2.515 / 1.775 / 1.540` | `2.587 / 2.027 / 1.940` |
| `2b_k30` (`ctrl + post_k30_strict`) | `7,793,262` | `3.6818 (4.9273)` | `5.2344 / 4.4608 / 2.8225` | `2.548 / 1.748 / 1.529` (`59.40 %`, `83.80 %`) | `2.680 / 2.087 / 1.867` (`65.33 %`) |
| `2a_joint` (`egaroucid16 + mobility 2d`) | `7,808,249` | `3.7074 (4.9646)` | `5.4114 / 4.6058 / 2.8451` | `2.557 / 1.765 / 1.521` (`59.80 %`, `83.68 %`) | `2.600 / 2.133 / 1.893` (`64.33 %`) |
| `2ab_k30` (`2a_joint + post_k30_strict`) | `7,797,290` | `3.6786 (4.9219)` | `5.2494 / 4.4475 / 2.8196` | `2.539 / 1.722 /` **`1.506`** (`59.87 %`, `83.76 %`) | `2.640 / 2.180 / 1.827` (`65.33 %`) |
| `stello16` (`stello16`, `mob=on`) | `7,550,982` | `3.6891 (4.9552)` | `5.3991 / 4.6036 / 2.8168` | **`2.475 / 1.713`** `/ 1.507` (**`60.27 %`**, `83.95 %`) | **`2.593 / 2.093 / 1.787`** (`66.67 %`) |
| **`stello16_2b`** (`stello16 + post_k30_strict`) | **`7,551,613`** | **`3.6598 (4.9129)`** | **`5.2281`** `/ 4.4681 /` **`2.7756`** | `2.481 / 1.736 / 1.518` (`59.87 %`, **`84.06 %`**) | `2.613 / 2.200 / 1.840` (**`67.00 %`**) |

- **Native depth-10 `mid-bench` speed (`3` passes, `100` pos, `stello-cpp.exe`):** `2b_k30` `21.78M` NPS (`2,969,039` N in `0.136 s`), `2ab_k30` `21.83M` NPS (`2,875,513` N in `0.132 s`), `stello16_2b` `21.83M` NPS (`3,000,528` N in `0.137 s`).

#### Full `10M/disc` Flagship Model (`stello16 + --mobility 2d + post_k30_strict + coord-round`)

- Trained `stello16` with `--mobility 2d --mob2d-prior 100 --pair-weight 1.0 --pair-min-gap 1.0 --lr-mode egaroucid` on `10M/d` background + `relabel/selfplay/sib @ 10` (`d6..58` + `d59..64`), then ran `--coord-round on` across `kappa ∈ {0, 15, 30}` ([compare](benchmark-results/a2_10m_compare.md)):

| Model (`10M/d`, `Split.Test` `231,671` pos) | Size (B) | Static MAE (RMSE) | Rare `<10` / Med `10..49` / Early `d<=16` | `Split.Test` `d=0 / 2 / 3` (Best@3, Rank) | `mid-exact` `d=0 / 2 / 3` (Best@3) |
|---|---:|---:|---:|---:|---:|
| Track A1 `stello-eval.bin` | `8,999,179` | `3.6430 (4.8773)` | `5.2677 / 4.5392 / 2.7944` | `2.494 / 1.751 / 1.482` (`83.80 %`) | `2.560 / 2.280 / 1.707` (`66.00 %`) |
| `a2_k0` (`--parity-mode off`, [regret](benchmark-results/a2_10m_regret_k0.md)) | `8,841,548` | `3.6222 (4.8575)` | `5.3523 / 4.5272 / 2.7497` | **`2.386 / 1.697`** `/ 1.430` (`60.73 %`, **`84.12 %`**) | **`2.647 / 2.107`** `/ 1.613` (`68.00 %`) |
| `a2_k15` (`--parity-shrink 15`, [regret](benchmark-results/a2_10m_regret_k15.md)) | `8,848,110` | `3.6155 (4.8492)` | `5.2320 / 4.3863 / 2.7261` | `2.421 /` **`1.690`** `/ 1.426` (`60.80 %`, **`84.12 %`**) | `2.687 / 2.153 / 1.593` (`68.00 %`) |
| **`a2_k30` (`a2-winner-10m-full.bin`**, [regret](benchmark-results/a2_10m_regret_k30.md)) | **`8,768,690`** | **`3.6129 (4.8462)`** | **`5.2157 / 4.3639 / 2.7185`** | `2.409 / 1.700 /` **`1.412`** (**`61.06 %`**, **`84.12 %`**) | `2.673 / 2.127 /` **`1.480`** (**`69.00 %`**) |

- **Legacy `1,040,276` `stello-bin` diagnostic ([report](benchmark-results/a2_report_winner_10m_full.md)):** All MAE/RMSE **`4.91 / 6.65`** (`1–5` empties **`2.49 / 3.72`**), vs Track A1 `4.93 / 6.69` (`2.48 / 3.73`) and Phase 5 `4.97 / 6.74` (`2.52 / 3.78`).
- **Disjoint `Split.Mpc` & `mpc-end` calibration (`stello-bin-v6`):**
  - Midgame (`3,900` pos, `109` cells): `σ = 1.8819 + 0.8766 x + 1.1927 x² - 0.5161 s + 0.2367 d` (`5.5 %` avg rel err, `16.3 %` worst, mean `-0.20` discs).
  - Endgame (`1,300` pos, `4` >60 s excluded, `120` cells): `σ = 0.9382 + 15.3546 x - 11.8116 x² - 0.2666 s` (`7.5 %` avg rel err, `32.1 %` worst, mean `-0.38` discs).
- **Search Quality & Production Clock Matches (`hash-bits=19`, `book=off`, `1t`, `--workers 8`, paired `starts-v6.txt`):**
  - Note on engine builds: `stello` runs `windows-ffi/stello_engine.dll` (MSVC), while frozen reference libraries `stello_engine_a1.dll` and `stello_engine_p5.dll` were compiled with `clang-release` (`~2.0–2.7 %` higher raw NPS on equal hardware in `500 ms` matches).

| Check / Match (`a2-winner-10m-full.bin` vs Ref) | Games / Pos | Score / Loss | Elo (`95 % CI`, LOS) | Discs / Best / Depth | NPS (A / B) | Report |
|---|---:|---|---|---|---:|---|
| **`mid-quality` `200 ms`** (`a2` vs `a1`) | `300` pos | `a1 0.49 ± 0.16` vs `a2 0.49 ± 0.15` | paired `0.00 ± 0.12` | `86.3 %` vs `84.7 %` best, `192` vs `193 ms` | — | [md](benchmark-results/a2_vs_a1_midquality.md) |
| **`mid-quality` `1,000 ms`** (`a2` vs `a1`) | `300` pos | `a1 0.17 ± 0.09` vs `a2 0.21 ± 0.10` | paired `-0.04 ± 0.04` | `95.0 %` vs `93.0 %` best, `852` vs `865 ms` | — | [md](benchmark-results/a2_vs_a1_midquality.md) |
| **`500 ms` `1t`** (`a2` vs frozen `a1`) | `1,174` g | `+459 =303 -412` (**`52.0 %`**) | **`+14`** (`0..+28`, **`97.7 %`**) | **`+0.2 ± 0.2`**, `25.87` vs `25.82`, `24.0e` | `42.32M / 41.49M` | [md](benchmark-results/match_a2_vs_a1_500ms_1t_1174g.md) |
| **`2,000 ms` `1t`** (`a2` vs frozen `a1`) | `600` g | `+200 =194 -206` (`49.5 %`) | `-3` (`-21..+14`, `35.0 %`) | `+0.1 ± 0.2`, `29.15` vs `29.05`, `26.0e` | `47.67M / 47.51M` | [md](benchmark-results/match_a2_vs_a1_2000ms_1t_600g.md) |
| **`500 ms` `1t`** (`a2` vs frozen `p5`) | `1,174` g | `+422 =323 -429` (`49.7 %`) | `-2` (`-16..+12`, `38.8 %`) | `0.0 ± 0.2`, `25.79` vs `25.87`, `23.9e` | `42.36M / 41.22M` | [md](benchmark-results/match_a2_vs_p5_500ms_1t_1174g.md) |

#### Track A2 Adoption, Packaging, & Cross-Platform Verification (`0` Warnings, `zmm = 0`)

- **Adopted model & regenerated fixtures:**
  - Copied `a2-winner-10m-full.bin` -> [stello-eval.bin](../Stello.Net/Book/stello-eval.bin) (`8,768,690` B raw / `8.36` MiB, **`-230,489` B** smaller than Track A1).
  - Regenerated [positions.txt](../Stello.Cpp/tests/data/positions.txt) (`6,214` pos) and [patterns.txt](../Stello.Cpp/tests/data/patterns.txt) (including `stello16`, `checked_sets = 4`) via `Stello.Benchmark parity-data`; updated [stello-v3-signatures.txt](../Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt) (`100` midgame `d=10` + `5` FFO `#40–44` **`91,677,015`** N vs Track A1 `99,296,671` N [`-7.7 %`], all `5/5` exact moves, scores, `Exact` kinds, and depths unchanged), [test_main.cpp](../Stello.Cpp/tests/test_main.cpp#L19), [search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp#L398-L424) (`g01e48` d1 `-56 / -1012`, TT aging `1,105,903` N, `g21e28 -306 / -618`, `g01e48 d7/d8 237 / 87`, `g23e28 d12 1,375`), [NativeEngineTests.cs](../Stello.Net/Stello.Engine.Tests/NativeEngineTests.cs#L100) (`g01e48` `29,489`), [BookLearnerTests.cs](../Stello.Net/Stello.Engine.Tests/BookLearnerTests.cs#L211-L217), and [engine.test.mjs](../Stello.Cpp/tests/wasm/engine.test.mjs#L161).
- **Native & WebAssembly packaging / speed (`hash-bits=19`):**
  - Native `clang-release`: `mid-bench d=12` (`3` passes, fresh TT per pos) **`6,904,321`** N in **`0.294 s` (`23.47M` nps)** (vs Track A1 `22.09M`); `solve-bench FFO #40–49` `1t` **`624,459,148`** N in **`8.463 s` (`73.79M` nps, 10/10 exact)**.
  - WebAssembly ST ([stello_wasm_bg.wasm](../Stello.Net/Stello.Web/wwwroot/engine/stello_wasm_bg.wasm)): **`9,093,472` B** (`8.67` MiB) raw / **`8,864,169` B** gzip / **`8,841,052` B** (`8.43` MiB) brotli (`-234 KB` vs A1); `initSync` `3.2 ms`, `init(19)` **`411.6 ms`**, RAM **`235,864,064` B** (`224.9 MiB`); `mid-d12` `6,879,912` N in `461.1 ms` (`14.92M` nps); `FFO #40–44` `91,677,015` N in `2,038.9 ms` (`44.96M` nps).
  - WebAssembly MT ([stello_wasm_bg.wasm](../Stello.Net/Stello.Web/wwwroot/engine-mt/stello_wasm_bg.wasm), `4` threads): **`9,128,909` B** (`8.71` MiB) raw / **`8,878,418` B** gzip / **`8,851,718` B** (`8.44` MiB) brotli; `init(19)` **`407.2 ms`**, RAM **`239,075,328` B** (`228.0 MiB`); `4t` `mid-d12` `9,482,971` N in `269.4 ms` (`35.19M` nps); `4t` `FFO #40–44` `93,408,600` N in `624.3 ms` (`149.62M` nps).
- **Cross-platform verification (`0` warnings everywhere):**
  - All `5/5` C++ presets (`clang-release` `37.56 s`, `clang-native` `36.46 s`, `clang-sanitized` `76.62 s` [after one-off cancel timing flake on first run], `msvc-release` `41.27 s`, `msvc-native` `40.67 s`): `0` warnings, `3/3` CTest suites (`76/76` `stello_tests`, `stello_cli_version`, `stello_cli_microbench`) passed on each.
  - `zmm = 0` confirmed via `llvm-objdump -d` across `clang-release/stello_engine.dll`, `clang-native/stello_engine.dll`, and `windows-ffi/stello_engine.dll`.
  - `.NET` `Stello.Net.slnx -c Release`: `0` warnings, `0` errors; `Stello.Engine.Tests` **`528/528`**, `Stello.Net.Tests` **`127/127`**, `Egaroucid.Engine.Tests` **`127/127`** (`8` optional historic v3.0 skipped).
  - Node WASM tests: [engine.test.mjs](../Stello.Cpp/tests/wasm/engine.test.mjs) **`14/14`** + [engine-mt.test.mjs](../Stello.Cpp/tests/wasm/engine-mt.test.mjs) **`6/6`** (**`20/20`**).

---

### Phase 6 Tier 1 Flagship Corpus (`101.97M` Positions) — Scaling, Bake-Off, & Timed Matches (2026-12-02, Candidate Unadopted)

- **Tooling & frozen reference (`0` warnings, `128/128` tests):**
  - Added multi-shard support (`-sXX` discovery, proportional `ReadAllShards` sampling, `verify-split-v6`, linear endgame fit & tail exceedance reporting in `MpcCommand`) across [LabeledData.cs](../Stello.Net/tools/Stello.Trainer/LabeledData.cs), [TrainCommand.cs](../Stello.Net/tools/Stello.Trainer/TrainCommand.cs), [GenerateA1Command.cs](../Stello.Net/tools/Stello.Trainer/GenerateA1Command.cs), [MpcCommand.cs](../Stello.Net/tools/Stello.Trainer/MpcCommand.cs), [TrainerProgram.cs](../Stello.Net/tools/Stello.Trainer/TrainerProgram.cs), and [StelloLibraryMatchTests.cs](../Stello.Net/Egaroucid.Engine.Tests/StelloLibraryMatchTests.cs).
  - Froze adopted Track A2 native engine: `Stello.Cpp/ref/stello_engine_a2.dll` (`9,648,640` B, `SHA-256: B022535C30E4AF7FD38590E2F60487BB6096E0D3955AD6246046E5EB1081556A`).
- **Tier 1 corpus (`Training data/stello-v6-flagship`, `860` files, `2.284 GB`, `22:03:22` generation wall time):**
  - `relabel-a1 --shard 1` (`d06..d58`, `1M/d` train, `20k/d` val, `d14` / exact `<= 19e`): **`46,405,660`** positions in `9:54:08` (`375,123` `Split.Test` collisions skipped).
  - `selfplay-a1 --shard 1..4` (`3.6M` depth-6 games at Track A2 weights, `d14` roots / `d12` siblings, exact `<= 19e` / `18e`): **`41,327,701`** self-play/book/pass roots + **`1,449,538`** sibling groups (**`14,231,793`** children) in `12:09:14` (`3:04:23`, `3:02:51`, `3:01:03`, `3:00:57`).
  - `verify-split-v6`: **`0` D4-canonical overlaps** with Stage 0 `Split.Test` across **`101,965,103`** Train/Validation samples.
- **Scaling & Architecture Bake-Off (`Split.Test` `231,671` pos / `1,505` roots + `midgame-exact.txt` `300` roots):**

| Model (`stello16 + 2D mob` unless noted) | Size (B) | `Split.Test` `d=0/1` / `d=2` / `d=3` (Best@1, Rank) | `Split.Test` MAE / RMSE (`Close` / `Blowout`) | `mid-exact` `d=0/1` / `d=2` / `d=3` (Best@3) | Report |
|---|---:|---|---|---|---:|
| Shipped Phase 5 (`10M` game-end) | `8,892,085` | `2.568 / 1.784 / 1.498` (`48.31 %`, `83.51 %`) | `3.6484 / 4.8558` (`3.4479 / 4.5581`) | `3.113 / 2.287 / 1.927` (`—`) | [md](benchmark-results/a1_regret_p5_shipped.md) |
| Track A1 (`0.2M` deep + `10M` bg, `egaroucid16`) | `8,999,179` | `2.494 / 1.751 / 1.482` (`48.90 %`, `83.80 %`) | `3.6430 / 4.8773` (`3.4241 / 4.6291`) | `2.560 / 2.280 / 1.707` (`66.00 %`) | [md](benchmark-results/a1_regret_winner_10m_full.md) |
| Track A2 (`0.2M` deep + `10M` bg, adopted) | `8,768,690` | `2.409 / 1.700 / 1.412` (`61.06 %` @3, `84.12 %`) | `3.6129 / 4.8462` (`—`) | `2.673 / 2.127 / 1.480` (`69.00 %`) | [md](benchmark-results/a2_10m_regret_k30.md) |
| `2A` Standalone `k30` (`2.3M/d` Tier 1 only) | `6,492,198` | `2.458 / 1.654 / 1.465` (`49.90 %`, `84.39 %`) | `3.6314 / 4.9337` (`3.3704 / 4.7850`) | **`2.227`** `/ 2.087 / 1.653` (`67.67 %`) | [md](benchmark-results/t1_2a_regret_k30.md) |
| `2B-2m` `k30` (`2M` bg + Tier 1 `@ w=4`) | `7,935,322` | `2.330 /` **`1.635`** `/ 1.430` (`51.10 %`, **`84.47 %`**) | `3.5976 / 4.8705` (`3.3574 / 4.6610`) | `2.327 / 2.027 /` **`1.613`** (`68.33 %`) | [md](benchmark-results/t1_2b_regret_k30.md) |
| **`2B-10m` `k15` (`10M` bg + Tier 1 `@ w=4`)** | **`8,892,977`** | **`2.295`** `/ 1.680 /` **`1.382`** (**`51.16 %`**, `84.42 %`) | **`3.5818 / 4.8290`** (`3.3588 /` **`4.5719`**) | `2.513 /` **`2.020`** `/ 1.633` (`68.33 %`) | [md](benchmark-results/t1_2b10m_regret_k15.md) |
| `2B-10m` `k30` (`10M` bg + Tier 1 `@ w=4`) | `8,824,550` | `2.312 / 1.662 / 1.396` (`51.16 %`, `84.40 %`) | **`3.5799 / 4.8270`** (**`3.3574 / 4.5698`**) | `2.520 / 2.033 / 1.707` (`67.67 %`) | [md](benchmark-results/t1_2b10m_regret_k30.md) |
| `2C` (`egaroucid16 + mob1d` on `2B-10m` `k15`) | `9,231,166` | `2.485 / 1.703 / 1.447` (`49.17 %`, `84.08 %`) | `3.6081 / 4.8479` (`3.3872 / 4.6016`) | `2.553 / 2.307 / 1.680` (`67.33 %`) | [md](benchmark-results/t1_2c_regret.md) |

- **Diagnostics, legacy suite, & native search (`t1-a2-blended10m-k15.bin`):**
  - `audit-2b` ([md](benchmark-results/t1_audit_2b.md)): `2B-10m-k15` lowers `Medium 10..49` MAE (`4.4453 -> 4.4066`), `Common 50+` (`3.5875 -> 3.5562`), and `Early d<=16` (`2.7185 -> 2.6396`) vs `a2-winner`. Legacy `1,040,276` report ([md](benchmark-results/t1_winner_report.md)): All MAE/RMSE `4.93 / 6.68` (`1–5`e `2.49 / 3.72`).
  - Native (`windows-ffi` MSVC, `hash-bits=19`): `mid-bench d12` **`6,396,717`** N (`-7.4 %` nodes vs `a2-winner`, `0.306 s`, `20.89M` nps; [json](benchmark-results/t1_midbench_d12.json)); `FFO #40–49` `1t` **`592,849,403`** N (`-5.1 %` vs `a2-winner`, `8.975 s`, `66.06M` nps, `10/10` exact; [json](benchmark-results/t1_ffo40_49_1t.json)).
- **Clean Disjoint `Split.Mpc` Check ([t1_mpc_check.md](benchmark-results/t1_mpc_check.md)):**
  - Midgame (`39,248` pairs): `σ = 1.7529 + 1.0536 x + 1.3393 x² - 0.5012 s + 0.2326 d` (`4.9 %` avg rel err, `16.8 %` worst); tail exceedances (`>1.65 / 1.96 / 2.33 / 2.58σ`): shipped `engine.cpp` **`8.99 % / 5.29 % / 2.97 % / 2.02 %`** vs fitted `9.09 % / 5.35 % / 3.01 % / 2.03 %`.
  - Endgame (`1,288` solved): linear `σ = 6.4392 - 0.7907 x - 0.2797 s` (`7.1 %` avg rel err, `26.0 %` worst); tail exceedances: shipped `engine.cpp` **`7.76 % / 4.27 % / 2.17 % / 1.24 %`** vs linear `8.77 % / 4.97 % / 2.56 % / 1.48 %`. Kept shipped [engine.cpp](../Stello.Cpp/src/search/engine.cpp) MPC unchanged.
- **Production Clock Matches (`t1-a2-blended10m-k15.bin`, `starts-v6.txt`, `hash-bits=19`, `book=off`, `1t`, `--workers 8`, shipped MSVC build):**

| Match (`B = t1_win` vs Ref `A`) | Games | Score (`W/D/L`) | Elo (`95 % CI`, LOS) | Discs / Depth / 1st Solve | NPS (A / B) | Report |
|---|---:|---|---|---|---:|---|
| **`500 ms` `1t` vs adopted `a2_0.2m`** (equal MSVC) | `1,174` | **`607–567` (`51.7 %`)**, `+444 =326 −404` | **`+12`** (`-2..+26`, **`95.4 %`**) | `+0.1 ± 0.2`, `25.06/25.11`, `23.6e` | `30.92M / 30.75M` | [md](benchmark-results/match_t1_vs_a2_500ms_1t_1174g.md) |
| **`2,000 ms` `1t` vs adopted `a2_0.2m`** (equal MSVC) | `600` | `298.5–301.5` (`49.7 %`), `+208 =181 −211` | `-2` (`-21..+17`, `42.9 %`) | `0.0 ± 0.2`, `28.48/28.55`, `25.7e` | `36.06M / 35.68M` | [md](benchmark-results/match_t1_vs_a2_2000ms_1t_600g.md) |
| **`500 ms` `1t` vs frozen `p5_ref`** (`clang-release`) | `1,174` | **`617–557` (`52.6 %`)**, `+472 =290 −412` | **`+18`** (**`+3..+33`**, `50.4 %..54.7 %`, **`99.0 %`**) | **`+0.3 ± 0.2`**, `25.06/25.15`, `23.6e` | `31.49M / 30.55M` | [md](benchmark-results/match_t1_vs_p5_500ms_1t_1174g.md) |
| **`2,000 ms` `1t` vs frozen `p5_ref`** (`clang-release`) | `600` | **`315–285` (`52.5 %`)**, `+217 =196 −187` | **`+17`** (**`0..+35`**, `50.0 %..55.0 %`, **`97.5 %`**) | **`+0.2 ± 0.2`**, `28.52/28.55`, `25.6e` | `36.27M / 35.35M` | [md](benchmark-results/match_t1_vs_p5_2000ms_1t_600g.md) |

*(Tier 1 candidate `t1-a2-blended10m-k15.bin` was left unadopted while expanding the flagship corpus to Tier 2.)*

---

### Phase 6 Tier 2 Flagship Corpus (`237.45M` Positions) — Scaling, Bake-Off, Timed Matches, & Adoption (2026-12-04, Adopted)

- **Incremental Tier 2 corpus (`Training data/stello-v6-flagship`, `1,946` files, `5.319 GB`, `+30:19:02` generation wall time on top of Tier 1 `22:03:22`):**
  - Appended `relabel-a1 --shard 2..3` (`d06..d58`, `750k/d` train, `15k/d` val per shard, `d14` / exact `<= 19e`, Track A2 `clang-release` engine): **`+67,170,531`** positions (`s02`: `33,886,607` in `7:21:18`; `s03`: `33,283,924` in `7:30:38`; `new` total **`113,576,191`** across `s01..s03`).
  - Appended `selfplay-a1 --shard 5..9` (`4.5M` additional depth-6 games at Track A2 weights, `d14` roots / `d12` siblings, exact `<= 19e` / `18e`): **`+50,938,420`** self-play roots + **`1,758,871`** sibling groups (**`+17,371,458`** children) in `15:27:06` (`s05` `3:04:14`, `s06` `3:05:27`, `s07` `3:04:39`, `s08` `3:07:44`, `s09` `3:05:02`). Total corpus: `113,576,191` relabeled + `92,266,121` self-play/book/pass roots + `31,603,200` sibling children.
  - `verify-split-v6`: **`0` D4-canonical overlaps** with Stage 0 `Split.Test` across **`237,445,512` Train/Validation samples**.
- **Scaling & Blend Weight Bake-Off (`stello16 + 2D mob`, `Split.Test` `231,671` pos / `1,505` roots + `midgame-exact.txt` `300` roots):**

| Model (All `stello16 + 2D mob` except Phase 5 / A1) | Size (B) | `Split.Test` `d=0/1` / `d=2` / `d=3` (Best@1, Rank) | `Split.Test` MAE / RMSE (`Close` / `Blowout`) | `mid-exact` `d=0/1` / `d=2` / `d=3` (Best@3) | Report |
|---|---:|---|---|---|---:|
| Shipped Phase 5 (`10M` game-end) | `8,892,085` | `2.568 / 1.784 / 1.498` (`48.31 %`, `83.51 %`) | `3.6484 / 4.8558` (`3.4479 / 4.5581`) | `3.113 / 2.287 / 1.927` (`—`) | [md](benchmark-results/a1_regret_p5_shipped.md) |
| Track A1 (`0.2M` deep + `10M` bg, `egaroucid16`) | `8,999,179` | `2.494 / 1.751 / 1.482` (`48.90 %`, `83.80 %`) | `3.6430 / 4.8773` (`3.4241 / 4.6291`) | `2.560 / 2.280 / 1.707` (`66.00 %`) | [md](benchmark-results/a1_regret_winner_10m_full.md) |
| Track A2 (`0.2M` deep + `10M` bg, adopted) | `8,768,690` | `2.409 / 1.700 / 1.412` (`61.06 %` @3, `84.12 %`) | `3.6129 / 4.8462` (`—`) | `2.673 / 2.127 / 1.480` (`69.00 %`) | [md](benchmark-results/a2_10m_regret_k30.md) |
| Tier 1 `2B-10m` `k15` (`t1_win`, `2.3M` + `10M` bg `@ w=4`) | `8,892,977` | `2.295 / 1.680 / 1.382` (`51.16 %`, `84.42 %`) | `3.5818 / 4.8290` (`3.3588 / 4.5719`) | `2.513 /` **`2.020`** `/ 1.633` (`68.33 %`) | [md](benchmark-results/t1_2b10m_regret_k15.md) |
| Tier 2 `T2-A` `k0` (`5.4M/d` standalone) | `7,269,965` | `2.347 / 1.651 / 1.387` (`51.23 %`, `84.39 %`) | `3.6024 / 4.8843` (`3.3480 / 4.7061`) | `2.447 / 2.027 / 1.627` (`70.00 %`) | [md](benchmark-results/t2_2a_regret_k0.md) |
| Tier 2 `T2-A` `k15` (`5.4M/d` standalone) | `7,296,759` | `2.334 /` **`1.642`** `/ 1.350` (`51.69 %`, `84.48 %`) | `3.5911 / 4.8664` (`3.3397 / 4.6846`) | `2.473 / 2.033 / 1.573` (`70.00 %`) | [md](benchmark-results/t2_2a_regret_k15.md) |
| Tier 2 `T2-A` `k30` (`5.4M/d` standalone) | **`7,243,252`** | `2.350 / 1.645 / 1.361` (`51.56 %`, `84.48 %`) | `3.5875 / 4.8612` (`3.3372 / 4.6780`) | `2.440 / 2.040 / 1.513` (**`70.33 %`**) | [md](benchmark-results/t2_2a_regret_k30.md) |
| Tier 2 `T2-B` `k0` (`10M` bg + Tier 2 `@ w=4`) | `8,999,881` | `2.347 / 1.671 / 1.380` (`50.96 %`, `84.47 %`) | `3.5711 / 4.8236` (`3.3412 / 4.5823`) | `2.433 / 2.080 / 1.460` (`70.00 %`) | [md](benchmark-results/t2_2b10m_regret_k0.md) |
| Tier 2 `T2-B` `k15` (`10M` bg + Tier 2 `@ w=4`) | `8,986,339` | `2.341 / 1.667 / 1.369` (`51.16 %`, `84.49 %`) | `3.5671 / 4.8174` (`3.3382 / 4.5744`) | `2.447 / 2.093 / 1.440` (**`70.33 %`**) | [md](benchmark-results/t2_2b10m_regret_k15.md) |
| **Tier 2 `T2-B` `k30` (`t2-a2-blended10m-k30.bin`)** | **`8,921,653`** | `2.346 / 1.673 /` **`1.344`** (`51.10 %`, `84.52 %`) | **`3.5655 / 4.8154`** (`3.3369 /` **`4.5741`**) | **`2.413`** `/ 2.093 /` **`1.427`** (**`70.33 %`**) | [md](benchmark-results/t2_2b10m_regret_k30.md) |
| Tier 2 `T2-B-w8` `k15` (`10M` bg + Tier 2 `@ w=8`) | `9,112,264` | `2.318 / 1.694 / 1.363` (`51.76 %`, **`84.55 %`**) | `3.5705 / 4.8277` (`3.3341 / 4.6009`) | **`2.413`** `/ 2.087 / 1.593` (`68.67 %`) | [md](benchmark-results/t2_2b10m_w8_regret_k15.md) |
| Tier 2 `T2-B-w8` `k30` (`10M` bg + Tier 2 `@ w=8`) | `9,040,565` | **`2.315`** `/ 1.681 / 1.351` (**`51.83 %`**, `84.54 %`) | `3.5685 / 4.8249` (**`3.3329`** `/ 4.5965`) | `2.420 / 2.087 / 1.593` (`68.67 %`) | [md](benchmark-results/t2_2b10m_w8_regret_k30.md) |

- **Diagnostics, legacy suite, & native search (`t2-a2-blended10m-k30.bin`):**
  - `audit-2b` ([md](benchmark-results/t2_audit_2b.md)): `t2_win` lowers `All` MAE (`t1_win 3.5818 -> 3.5655`, RMSE `4.8290 -> 4.8154`), `Medium 10..49` (`4.4527 -> 4.4140`), `Common 50+` (`3.5590 -> 3.5429`), `Odd` (`3.5887 -> 3.5777`), `Even` (`3.5751 -> 3.5533`), and `Early d<=16` (`2.6396 -> 2.6238`). Legacy `1,040,276` report ([md](benchmark-results/t2_winner_report.md)): All MAE/RMSE `4.96 / 6.72` (`1–5`e `2.49 / 3.72`).
  - Native (`clang-release`, `hash-bits=19`): `mid-bench d12` **`6,450,433`** N in **`0.299 s` (`21.54M` nps; [json](benchmark-results/t2_midbench_d12.json))**; `FFO #40–49` `1t` **`653,161,200`** N in **`9.732 s` (`67.11M` nps, `10/10` exact; [json](benchmark-results/t2_ffo40_49_1t.json))**.
- **Clean Disjoint `Split.Mpc` Check ([t2_mpc_check.md](benchmark-results/t2_mpc_check.md)):**
  - Midgame (`39,248` pairs): `σ = 1.6197 + 1.3326 x + 1.2584 x² - 0.5025 s + 0.2341 d` (`5.2 %` avg rel err, `18.4 %` worst); tail exceedances (`>1.65 / 1.96 / 2.33 / 2.58σ`): shipped `engine.cpp` **`8.89 % / 5.27 % / 2.97 % / 1.98 %`** vs fitted `9.20 % / 5.40 % / 3.05 % / 2.07 %`.
  - Endgame (`1,289` solved, `6` >60 s excluded): linear `σ = 6.7311 - 1.1624 x - 0.2883 s` (`7.0 %` avg rel err, `27.0 %` worst); tail exceedances: shipped `engine.cpp` **`7.53 % / 4.81 % / 2.17 % / 1.24 %`** vs linear `8.46 % / 5.51 % / 2.87 % / 1.55 %`. Shipped [engine.cpp](../Stello.Cpp/src/search/engine.cpp) MPC remains untouched and conservative.
- **Production Clock Matches (`t2-a2-blended10m-k30.bin`, equal `clang-release`, `starts-v6.txt`, `hash-bits=19`, `book=off`; `1t` `--workers 8`, `8t` `--workers 2`):**

| Match (`B = t2_win` vs Ref `A`) | Games | Score (`W/D/L`) | Elo (`95 % CI`, LOS) | Discs / Depth / 1st Solve | NPS (A / B) | Report |
|---|---:|---|---|---|---:|---|
| **`500 ms` `1t` vs Tier 1 `t1_win`** (equal `clang-release`) | `1,174` | **`601–573` (`51.2 %`)**, `+458 =286 −430` | **`+8`** (`-6..+22`, `87.6 %`) | `0.0 ± 0.2`, `24.84/24.83`, `23.5e` | `28.38M / 28.45M` | [md](benchmark-results/match_t2_vs_t1_500ms_1t_1174g.md) |
| **`2,000 ms` `1t` vs Tier 1 `t1_win`** (equal `clang-release`) | `600` | `297–303` (`49.5 %`), `+200 =194 −206` | `-3` (`-20..+13`, `34.1 %`) | `+0.1 ± 0.2`, `28.34/28.33`, `25.5e` | `33.72M / 33.68M` | [md](benchmark-results/match_t2_vs_t1_2000ms_1t_600g.md) |
| **`500 ms` `1t` vs frozen `p5_ref`** (equal `clang-release`) | `1,174` | **`643–531` (`54.8 %`)**, `+508 =270 −396` | **`+33`** (**`+19..+48`**, `52.7 %..56.8 %`, **`100.0 %`**) | **`+0.4 ± 0.2`**, `25.07/24.92`, `23.7e` | `30.63M / 29.70M` | [md](benchmark-results/match_t2_vs_p5_500ms_1t_1174g.md) |
| **`2,000 ms` `1t` vs frozen `p5_ref`** (equal `clang-release`) | `600` | **`316.5–283.5` (`52.7 %`)**, `+222 =189 −189` | **`+19`** (**`+1..+38`**, `50.1 %..55.4 %`, **`97.9 %`**) | **`+0.2 ± 0.2`**, `28.58/28.48`, `25.7e` | `35.60M / 34.40M` | [md](benchmark-results/match_t2_vs_p5_2000ms_1t_600g.md) |
| **`500 ms` `8t` vs frozen `p5_ref`** (equal `clang-release`) | `600` | **`341.5–258.5` (`56.9 %`)**, `+254 =175 −171` | **`+48`** (**`+30..+67`**, `54.2 %..59.6 %`, **`100.0 %`**) | **`+0.5 ± 0.2`**, `28.49/28.48`, `26.2e` | `204.97M / 202.70M` | [md](benchmark-results/match_t2_vs_p5_500ms_8t_600g.md) |

- **Tier 3 Corpus Decision (Left for Future Super-Minimaxing):**
  - Expanding `stello-v6-flagship` further to **Tier 3** (`10M/stage` or deeper `d16` teacher) is **intentionally left for a possible future super-minimaxing pass of the evaluation**. Across `0.2M -> 2.3M -> 5.4M` clean positions/stage on additive linear `stello16 + 2D mobility`, `Common 50+` MAE moved only `3.5590 -> 3.5429` (`-0.016` discs) from Tier 1 to Tier 2 and `2,000 ms` match score between Tier 1 and Tier 2 flattened (`-3` Elo, `+0.1` discs), indicating model-bias saturation rather than sample scarcity. With **`+48 / +33 / +19` Elo** already banked over Phase 5 (`100.0 % / 100.0 % / 97.9 %` LOS) and `237.45M` clean labeled samples in hand, Tier 3+ expansion fits cleanly into a future super-minimaxing cycle alongside neural evaluation.
- **Phase 6 Closure & Track B Deferral to Stello 7.0:**
  - **Track B (NNUE / neural evaluation)** is **postponed to Stello 7.0** (tracked in [making-stello-7-0-plan.md](making-stello-7-0-plan.md) alongside Tier 3+ linear super-minimaxing). Phase 6 closes on the adopted Tier 2 flagship evaluation (`t2-a2-blended10m-k30.bin`, `+48 / +33 / +19` Elo vs Phase 5), and Stello 6.0 advances to **Phase 7: the opening book**.

#### Tier 2 Adoption, Packaging, & Cross-Platform Verification (`0` Warnings, `zmm = 0`)

- **Adopted model, frozen reference, & regenerated fixtures:**
  - Adopted `t2-a2-blended10m-k30.bin` -> [stello-eval.bin](../Stello.Net/Book/stello-eval.bin) (`8,921,653` B raw / `8.51` MiB, `+152,963` B vs Track A2 `0.2M`) and froze `Stello.Cpp/ref/stello_engine_t2.dll` (`9,801,728` B, `SHA-256: F979D6114E6888B599050D874B61C8CEAD47067BDAF8198AB754CFE86F5362EE`).
  - Regenerated [positions.txt](../Stello.Cpp/tests/data/positions.txt) (`6,214` pos), [patterns.txt](../Stello.Cpp/tests/data/patterns.txt), and [perft.txt](../Stello.Cpp/tests/data/perft.txt) via `Stello.Benchmark parity-data`; updated [stello-v3-signatures.txt](../Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt) (`100` midgame `d=10` + `5` FFO `#40–44` node sum **`101,050,301`** N; all `5/5` FFO exact scores, `Exact` kinds, depths, and optimal moves preserved, with tied-optimal `#43` switching `c7 -> g3` at `-12`).
  - Updated eval-dependent test fixtures in [test_main.cpp](../Stello.Cpp/tests/test_main.cpp#L19) (`8,921,653` B), [search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp#L404-L424) (`g01e48` `h3 = -1037`, TT aging `1,104,101` N at [L919](../Stello.Cpp/tests/search_tests.cpp#L919), `hard_time_limit_stops_within_an_iteration` `g01e42 -> g11e42` at [L1318](../Stello.Cpp/tests/search_tests.cpp#L1318) because Tier 2 pruned `g01e42`/`g03e42` non-PV moves at `d=9` inside `< 1,024` nodes before the abort check interval, `g21e28 -243 / -675`, `g01e48 d7/d8 212 / -18`, `g23e28 d12 1,443`), [NativeEngineTests.cs](../Stello.Net/Stello.Engine.Tests/NativeEngineTests.cs#L100) (`g01e48` `27,654` N), [BookLearnerTests.cs](../Stello.Net/Stello.Engine.Tests/BookLearnerTests.cs#L211-L217) (`-237 / 56 / [("e6", 237), ("f6", -12)]`), and [engine.test.mjs](../Stello.Cpp/tests/wasm/engine.test.mjs#L161-L172) (`27,654` N).
- **Native & WebAssembly packaging / speed (`hash-bits=19`):**
  - Native `clang-release`: `mid-bench d=12` (`3` passes, fresh TT per pos) **`6,450,433`** N in **`0.286 s` (`22.56M` nps)** (`-6.6 %` nodes vs adopted Track A2 `6,904,321`); `solve-bench FFO #40–49` `1t` **`653,161,200`** N in **`9.579 s` (`68.19M` nps, `10/10` exact)**.
  - WebAssembly ST ([stello_wasm_bg.wasm](../Stello.Net/Stello.Web/wwwroot/engine/stello_wasm_bg.wasm)): **`9,246,420` B** (`8.82` MiB) raw / **`9,017,499` B** gzip / **`8,993,244` B** (`8.58` MiB) brotli; `initSync` `5.0 ms`, `init(19)` **`420.3 ms`**, RAM **`236,060,672` B** (`225.1 MiB`); `mid-d12` `6,461,792` N in `442.2 ms` (`14.61M` nps); `FFO #40–44` `101,050,301` N in `2,315.0 ms` (`43.65M` nps).
  - WebAssembly MT ([stello_wasm_bg.wasm](../Stello.Net/Stello.Web/wwwroot/engine-mt/stello_wasm_bg.wasm), `4` threads): **`9,281,907` B** (`8.85` MiB) raw / **`9,031,334` B** gzip / **`9,003,773` B** (`8.59` MiB) brotli; `init(19)` **`475.3 ms`**, RAM **`239,206,400` B** (`228.1 MiB`); `4t` `mid-d12` `8,701,945` N in `390.1 ms` (`22.31M` nps); `4t` `FFO #40–44` `104,485,047` N in `1,160.0 ms` (`90.07M` nps).
- **Cross-platform verification (`0` warnings everywhere):**
  - All `5/5` C++ presets (`clang-release` `58.54 s`, `clang-native` `94.00 s`, `clang-sanitized` `124.35 s`, `msvc-release` `104.93 s`, `msvc-native` `102.12 s`): `0` warnings, `3/3` CTest suites (`76/76` `stello_tests`, `stello_cli_version`, `stello_cli_microbench`) passed on each.
  - `zmm = 0` confirmed via `llvm-objdump -d` across `clang-release/stello_engine.dll`, `clang-native/stello_engine.dll`, and `windows-ffi/stello_engine.dll`.
  - `.NET` `Stello.Net.slnx -c Release`: `0` warnings, `0` errors; `Stello.Engine.Tests` **`528/528`**, `Stello.Net.Tests` **`127/127`**, `Egaroucid.Engine.Tests` **`128/128`** (`8` optional historic v3.0 skipped).
  - Node WASM tests: [engine.test.mjs](../Stello.Cpp/tests/wasm/engine.test.mjs) **`14/14`** + [engine-mt.test.mjs](../Stello.Cpp/tests/wasm/engine-mt.test.mjs) **`6/6`** (**`20/20`**).

---

## Phase 7: Opening Book

### Item 1: Proof Provenance Fix & 41-Entry Master Book Repair (2026-12-04)

- **Root cause fixed (`ResolveLeafProvenance` -> interval propagation over all legal replies):**
  - [BookTrimmer.cs](../Stello.Net/Stello.Engine/BookTrimmer.cs) previously copied the deepest descendant leaf's `BookOrigin` and `BookEffort` onto severed `BackedUp` edges (`ResolveLeafProvenance`), converting `41` severed entries in the `v5` master (`36` `Exact`, `5` `WinLossDraw`) into unsupported proof labels whose recorded search depth was shallower than the child board's empty count (`DepthReached < child.EmptyCount`).
  - Replaced `ResolveLeafProvenance` / `OriginRank` with exact game-theoretic `[lo, hi]` interval propagation across **all legal replies** (`ResolveSeveredEdge` / `ResolveProofBounds`, handling omitted legal moves as unconstrained `[-64, +64]`, terminal game-over boards, direct leaf bounds via `DirectLeafBounds`, and forced passes `Move.Pass`):
    - Propagates `Exact` (`edgeLo == edgeHi`) only when every legal reply (including forced passes) fixes the minimax value.
    - Propagates `WinLossDraw` win (`edgeLo >= 1`) when every legal reply for the opponent is a proven loss, and `WinLossDraw` loss (`edgeHi <= -1`) when the opponent holds at least one proven winning reply (even if siblings are omitted).
    - Otherwise downgrades severed edges to `BookOrigin.Heuristic` with `Effort = default` and strips solved-score sentinels (`DowngradeToHeuristic` maps `|value| > 32600` back to centidiscs `±(diff * 100)`), retaining the ordering estimate without borrowed certificates or effort metadata.
  - Added `BookTrimmer.IsUnsupportedProof` and `BookTrimmer.RepairUnsupportedProofs` for explicit master-book repair.
- **Defense-in-depth in [BookRecalculator.cs](../Stello.Net/Stello.Engine/BookRecalculator.cs), [BookAnalysis.cs](../Stello.Net/Stello.Engine/BookAnalysis.cs), & [Stello.BookTool/Program.cs](../Stello.Net/tools/Stello.BookTool/Program.cs):**
  - `BookRecalculator.NeedsSearch` now queues unsupported inherited proofs regardless of `EngineVersion`, and `BookRecalculator.IsProof` refuses to retain an unsupported `WinLossDraw` tag if a fresh search finishes `Heuristic`.
  - Added `BookAnalysis.UnsupportedProofs` and `BookStatistics.UnsupportedProofs`; added `Stello.BookTool repair <book.txt> [--dry-run]` and updated `Stello.BookTool verify` to fail (`exit 1`) on any warning (format, not-backed-up, not-sorted, or unsupported inherited proof depth).
- **Master Book (`v5`) Repair & Verification (`0` warnings, `0` unsupported proofs):**
  - Pre-repair `Stello.BookTool verify` flagged exactly **`41`** unsupported proof entries (`36` `Exact`, `5` `WinLossDraw`) and exited `1`.
  - `Stello.BookTool repair` downgraded all **`41`** entries (`36` `Exact` + `5` `WinLossDraw`), ran `BookMinimax`, and `Stello.BookTool build` rebuilt [opening-book.bin](../Stello.Net/Book/opening-book.bin) (`114,169 -> 114,087` B; `6,000` positions, `13,154` moves, `7,047` leaf moves, longest line `31` plies, root `d3`: `c5 (81, B)`, `c3 (-62, B)`, `e3 (-500, B)`).
  - Origin counts (`opening-book.txt` before -> after): **`Exact` `60 -> 24`**, **`WinLossDraw` `144 -> 139`**, **`Heuristic` `6,843 -> 6,884`**, **`BackedUp` `6,107` (unchanged)**, **`Unsupported proofs` `41 -> 0`** (`60s` leaves `7,047 -> 7,006`, repaired `unknown`-effort leaves `41`).
  - Post-repair `Stello.BookTool verify Stello.Net/Book/opening-book.txt Stello.Net/Book/opening-book.bin` exited **`0`** (`0` warnings, `0` errors); `dotnet test Stello.Net/Stello.Net.slnx -c Release -warnaserror` passed with **`0` warnings**: `Stello.Engine.Tests` **`533/533`** (expanded [BookTrimmerTests.cs](../Stello.Net/Stello.Engine.Tests/BookTrimmerTests.cs) & [BookRecalculatorTests.cs](../Stello.Net/Stello.Engine.Tests/BookRecalculatorTests.cs), plus `MasterBook_HasZeroUnsupportedProofLabels` and `StartsV6File_HoldsPrefixFreeBalancedBookLines`), `Egaroucid.Engine.Tests` **`128/128`** (`8` optional historic `v3.0` skipped), `Stello.Net.Tests` **`127/127`**.

### Item 2: Play-Time Features & TT Hint Policy (Postponed to Stello 7.0)
- **Deferred cleanly to [making-stello-7-0-plan.md](making-stello-7-0-plan.md)** (`2A` opt-in varied opening play, `2B` offline bridge / guarded live verification, `2C` `book_feed_hash` TT move hints) so Phase 7 focuses directly on book construction upgrades (`Item 3`) and the `v6` master rebuild/gate (`Item 4`).

### Item 3: `Stello.BookTool` Construction Upgrades, Exit Repair, & Diagnostics (2026-12-04)

- **`3A` — Persistent Best-Deviation Cache, Post-DOE `fill`, & Uncertainty Priority:**
  - Added [BookDeviationCache.cs](../Stello.Net/Stello.Engine/BookDeviationCache.cs) (`BookDeviationEntry` storing canonical `RemainingMask`, `BestMove`, clamped `Value`, `Origin`, `Effort`), persisting tool-side `.devcache.txt` files across `calclib`, `expand`, and `exit-repair` (`--fresh` clears/bypasses; interrupted/cancelled searches never cache). Invalidates cleanly on mask, effort, or `EngineVersion` change while refusing unsupported inherited proof entries (`IsUnsupportedProof`).
  - Wired `BookDeviationCache` into [BookCalclib.cs](../Stello.Net/Stello.Engine/BookCalclib.cs) and [BookExpander.cs](../Stello.Net/Stello.Engine/BookExpander.cs), and added `ExpandPriorityMode.Uncertainty` (`--priority doe|uncertainty` in `Stello.BookTool expand`: penalizes already-solved `Exact`/`WinLossDraw` leaves while prioritizing shallow-effort or near-tied heuristic frontier nodes).
  - Added [BookFiller.cs](../Stello.Net/Stello.Engine/BookFiller.cs) and `Stello.BookTool fill` (`--dry-run`, `--verify-beats`), linking unlisted legal moves whose children are already in the book and verifying any candidate claiming to beat `moves[0]` against the incumbent at comparable effort.
- **`3B` — Independent Canonical Panels, Book Telemetry, & Observed-Exit Repair:**
  - Added [BookPanel.cs](../Stello.Net/Stello.Engine/BookPanel.cs) (`Stello.BookTool make-panel <ply> --out ... [--split-dev ...] [--split-eval ...]`), generating symmetry-deduplicated shallow openings independently of any book and family-disjoint dev/eval splits (`0` overlapping canonical opening families at `familyPly`).
  - Added per-game `BookMovesA` / `BookMovesB` telemetry on `MatchGame` ([BookMatch.cs](../Stello.Net/Stello.Engine/BookMatch.cs)) and `--log-games`, book moves/game, search time/game, and time-saved reporting to `Stello.BookTool match`.
  - Added [BookExitRepair.cs](../Stello.Net/Stello.Engine/BookExitRepair.cs) (`BookExitAnalyzer` + `BookExitRepair`) and `Stello.BookTool exits` / `exit-repair` to aggregate first off-book exits (`leaf` vs `dev`) and book re-entries from logged games by canonical key and expand/verify top exits cleanly.
- **`3C` — Expanded Provenance & Exposure Diagnostics, Read-Only `v5` Check, & Verification (`0` Warnings):**
  - Extended [BookAnalysis.cs](../Stello.Net/Stello.Engine/BookAnalysis.cs) `BookStatistics` and `Stello.BookTool stats`; read-only check on the repaired `v5` master ([opening-book.txt](../Stello.Net/Book/opening-book.txt), untouched):
    - **`6,000`** positions, **`13,154`** moves, **`7,047`** leaf moves, **`5,971`** incomplete positions, **`2,325`** preferred-leaf exits, **`23`** unlinked known links (`fill --dry-run`: `1` beat candidate `d3c5f6d2c6d6e6c7c3e3 c4` `437 > 356`), direct proofs **`24` Exact / `139` WinLossDraw**, **`0` unsupported proofs** (`Stello.BookTool verify` exit **`0`**).
  - Added [BookToolingTests.cs](../Stello.Net/Stello.Engine.Tests/BookToolingTests.cs); `Stello.Net.slnx -c Release -warnaserror` and `Stello.BookTool.csproj` built with **`0` warnings / `0` errors**; `dotnet test` passed: `Stello.Engine.Tests` **`539/539`**, `Egaroucid.Engine.Tests` **`128/128`** (`8` optional historic `v3.0` skipped), `Stello.Net.Tests` **`127/127`**.

### Item 4: Full `60 s` Flagship `v6` Master Book Build, Gate P7, & Adoption (2026-12-08)

- **Engine, version bump, & safety fix:**
  - Bumped [OpeningBook.EngineVersion](../Stello.Net/Stello.Engine/OpeningBook.cs#L27) from `5` to `6`, using the adopted Tier 2 `clang-release` engine (`Stello.Cpp/ref/stello_engine_t2.dll`, `SHA-256: F979D6114E6888B599050D874B61C8CEAD47067BDAF8198AB754CFE86F5362EE`).
  - Fixed an orphan-creation edge case in [BookExitRepair.cs](../Stello.Net/Stello.Engine/BookExitRepair.cs) (step 2 `reachableFromParent` guard so weak `dev` exits rejected by `IsWithinThreshold` at the parent cannot expand unreachable orphan nodes) with unit coverage in [BookToolingTests.cs](../Stello.Net/Stello.Engine.Tests/BookToolingTests.cs).
- **Stage-by-stage flagship construction pipeline (`Choice A — 60 s/search`, `8` workers, `hb=19`, `6,000`-position cap):**
  1. **Independent panels & Stage 1 `dev` exit collection (`Stello.BookTool make-panel` + `500 ms` `1t` match):** Built `panel-ply5` (`322` canonical ply-5 starts) and family-disjoint `panel-ply6` (`1,773` canonical ply-6 starts split into `820` dev / `953` eval). Played `empty` (`A`) vs repaired `v5` (`B`) on `panel-ply6-dev-250` (`250` pairs = `500` games, `15m 30s`): `248.5/500` (`49.7 %`, `95 %` CI `48.7–50.7 %`, `0.18` book moves/g) -> aggregated **`71`** unique canonical first `dev` exits via `Stello.BookTool exits`.
  2. **Stage 2 `trim` (`--hero-loss 100 --opp-loss unlimited --max-ply 30`):** Pruned `6,000 -> 2,105` positions (`4,640` moves, `2,506` leaves, `433` severed edges, `0` unsupported proofs, `verify` exit `0`).
  3. **Stage 3 `recalc` (`60 s`, `2,498` leaves searched, `1` direct `Exact` retained, `~4h 52m`):** Changed **`4,522`** values and **`384`** first book moves (e.g., `d3c5e6 d2:87 -> f5:200`), upgrading `Heuristic -> WinLossDraw` (`8`) and `Heuristic -> Exact` (`1`).
  4. **Stage 4 `calclib` (`60 s`, `--threshold 100 --max-ply 30`, `4h 07m`):** Checked `2,084` incomplete positions (populating `2,084` `.devcache.txt` entries), adding **`+329`** moves (`4,640 -> 4,969`), changing `325` backed-up values and **`109`** first book moves.
  5. **Stage 6A `exit-repair` (`60 s`, `~4m`):** Processed all **`71`** observed canonical `dev` exits (`2,105 -> 2,116` positions, `+11` moves, `9` values changed, `0` first-move changes).
  6. **Stage 6B `expand` (`60 s`, `--omega 50 --max-ply 28 --priority doe`):** Grew `2,116 -> 6,000` positions (`12,772` moves; cleanly checkpointed and resumed at `4,031 -> 6,000` in `8h 19m`).
  7. **Stage 7 `fill --verify-beats --time-s 60`:** Linked all **`15`** unlinked known-child transpositions (**`2`** beat candidates both verified promoted, `0` rejected), leaving **`0` unlinked known links**.
- **Adopted `v6` vs `v5` Master Book Comparison:**

| Metric | `v5` Shipped | `v5` Repaired (`Item 1`) | **`v6` Adopted (`Item 4`)** |
|---|---:|---:|---:|
| Positions / Moves | `6,000` / `13,154` | `6,000` / `13,154` | **`6,000` / `12,787`** |
| Binary size (raw / brotli / Base64) | `114,169` B / — / `152,228` chars | `114,087` B / — / — | **`110,060` B** (`-4,109` B) / `31,865` B (`38,300` gzip) / **`146,748` chars** |
| Leaf moves (search limit / engine) | `7,047` (`60s:v5` + `41` inherited) | `7,047` (`7,006` `60s:v5`, `41` unknown) | **`6,666`** (all `60s:v6`) |
| BackedUp moves / Max ply | `6,107` / `31` | `6,107` / `31` | **`6,121`** / `31` |
| Preferred-leaf exits / Unlinked links | `2,317` / `23` | `2,325` / `23` | **`2,034`** / **`0`** |
| Direct proofs (`Exact` / `WLD`) | `24` / `139` (`+41` unsupported) | `24` / `139` (`0` unsupported) | **`2`** / **`13`** (**`0` unsupported**) |
| Replies to `d3` | `c5 (81), c3 (-62), e3 (-500)` | `c5 (81), c3 (-62), e3 (-500)` | **`c5 (200), c3 (-6), e3 (-512)`** |

  - `Stello.BookTool compare` (`v5` shipped -> `v6` adopted): **`6,960`** values changed across shared lines and **`671`** shared positions changed their first book move.
- **Gate P7 Book-On Strength Matches (`500 ms` `1t` `hash-bits=19` `--workers 8`, `v5` shipped [`A`] vs `v6` [`B`], variety `0`):**

| Match Panel (Color-Swapped) | Pairs (Games) | Score (`v6`) | `95 %` CI | Discs/g | Book moves/g (`A` -> `B`) | Search time saved | Result |
|---|---:|---:|---|---:|---:|---:|---|
| **Independent `panel-ply5`** (all canonical ply-5) | `322` (`644`) | `317.5 / 644` (`49.3 %`) | `48.2 %–50.4 %` | `-0.1` | `0.49 -> 0.50` (`+0.02`) | `+0.01 s/g` (`7.25 -> 7.24 s`) | **Statistical tie** |
| **Independent `panel-ply6-eval-300`** (disjoint ply-6) | `300` (`600`) | `306.0 / 600` (`51.0 %`) | `49.6 %–52.4 %` | `0.0` | `0.17 -> 0.18` (`0.00`) | `+0.01 s/g` (`7.17 -> 7.16 s`) | **Statistical tie** |
| **Diagnostic `compare-v5-to-v6`** (`671` changed-move starts) | `671` (`1,342`) | **`735.5 / 1,342` (`54.8 %`)** | **`53.3 %–56.3 %`** | **`+0.4`** | **`1.20 -> 1.40` (`+0.20`)** | **`+0.09 s/g` (`5.09 -> 5.00 s`)** | **`v6` stronger** |

  - **Gate P7 verdict:** On independent shallow panels (`panel-ply5` `49.3 %` and `panel-ply6-eval-300` `51.0 %`; combined `623.5 / 1,244 = 50.1 %`), `v6` and `v5` are statistically tied because `~80–85 %` of arbitrary ply-5/6 boards fall outside both books' `heroLoss <= 100` selective repertoires (`< 0.5` book moves/g). On the **`671`-start changed-move diagnostic**, `v6` wins decisively at **`54.8 %`** (`95 %` CI `53.3 %–56.3 %`, `+0.4` discs/g, `+0.20` book moves/g, `+0.09 s/g` saved). Adopting `v6` is justified by the decisive `54.8 %` shared-repertoire gain, smaller binary (`-4,109` B), `0` unsupported proofs, `0` unlinked known links, fewer preferred-leaf exits (`2,034` vs `2,317`), and uniform `60 s` Stello 6.0 searches. *(Gate P7's varied-play tests were deferred with Item 2 to [making-stello-7-0-plan.md](making-stello-7-0-plan.md).)*
- **Payload Parity, Upgrade Paths, & Verification (`0` Warnings):**
  - Adopted [opening-book.txt](../Stello.Net/Book/opening-book.txt) & rebuilt [opening-book.bin](../Stello.Net/Book/opening-book.bin) (`110,060` B, `38,300` B gzip, `31,865` B brotli, `146,748` Base64 chars; `SHA-256: 57F6ED58EC08610A8FFFB91B31C030D0D73F0DF6072A91441A71A6D319BCAF59`).
  - Verified exact byte/SHA-256 parity across `Stello.Net/Book/opening-book.bin`, desktop build & `dotnet publish` `Data/OPENING`, `Stello.Web/wwwroot/data/OPENING.bin`, and `Stello.Web` `dotnet publish` `wwwroot/data/OPENING.bin`; `Stello.BookTool verify` exited **`0`** (`0` warnings, `0` errors) against the tracked binary and both published desktop/web payloads.
  - Updated [OpeningBookTests.cs](../Stello.Net/Stello.Engine.Tests/OpeningBookTests.cs) (`d3 -> c5` value `200`, `v6` main line), [BookToolingTests.cs](../Stello.Net/Stello.Engine.Tests/BookToolingTests.cs) (`DirectExact = 2`, `DirectWinLossDraw = 13`), and [BenchmarkTests.cs](../Stello.Net/Stello.Engine.Tests/BenchmarkTests.cs) (`StartsV6File_HoldsPrefixFreeBalancedBookLines` validates structural prefix-freedom, legality, and recorded values without requiring `v5`-derived `starts-v6.txt` — kept frozen for Phase 8 — to remain inside `v6`), plus added fresh-install and saved-book upgrade tests in [SettingsAndBookTests.cs](../Stello.Net/Stello.Net.Tests/SettingsAndBookTests.cs) (`Load_PrefersSavedUserBookOverShippedBook`) and [WebHostTests.cs](../Stello.Net/Stello.Net.Tests/WebHostTests.cs) (`StartupBook_LoadsShippedBookWhenEmpty_AndPreservesSavedUserBookOnUpgrade`).
  - `dotnet build Stello.Net/Stello.Net.slnx -c Release -warnaserror`: **`0` warnings, `0` errors**; `dotnet test Stello.Net/Stello.Net.slnx -c Release -warnaserror`: `Stello.Engine.Tests` **`539/539`**, `Stello.Net.Tests` **`129/129`**, `Egaroucid.Engine.Tests` **`128/128`** (`8` optional historic `v3.0` skipped).

---

## Phase 8: Final Benchmarks & Evaluation Validation

### 1. Tested External Engine Versions & Binary Parity

| Harness Key | Repo / Binary | Verified Version | Verification |
|---|---|---|---|
| `edax` | `edax-reversi-master/bin/wEdax-native.exe` | **Edax `4.7`** | `src/const.h` `#define EDAX_VERSION "4.7"`, `-version`: `Edax version 4.7` |
| `edax-avx` | `edax-reversi-AVX-master/bin/wEdax-avx-native.exe` | **Edax AVX `4.5.7`** *(post-`v4.5.6.1` `master`)* | `src/const.h` `#define VERSION_STRING "4.5.7"`, `-version`: `Edax version 4.5.7` |
| `egaroucid-cpp` | `Egaroucid-main` via `egaroucid-runner.exe` | **Egaroucid `7.8.4`** | `src/engine/version.hpp` `"7.8"` + `src/gui/function/const/info.hpp` `"4"` |

All timed Phase 8 matches and FFO solves below ran on `Stello.Cpp` `clang-release` with adopted Tier 2 evaluation (`SHA-256: F979D6114E6888B599050D874B61C8CEAD47067BDAF8198AB754CFE86F5362EE`), `hash-bits=19` for Stello and `hash-bits=21` for external engines, `book=off`.

### 2. Full `36/36` Timed Match Matrix (`starts-v6.txt`, `1,174` Games Each, Side B = `Stello 6.0`)

*(Complete: all `36/36` matches = `42,264` games recorded on `starts-v6.txt`.)*

| # | Opponent | Time | Threads | Score (95 % CI) | W / D / L | Elo (95 % CI) | LOS | Discs/g | Avg Depth (A / B) | First Solve (A / B) | NPS (A / B) | Wall Time |
|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| 1 | `Stello 1` (`v1`) | 100 ms | 1t | **99.2 %** (98.8–99.7 %) | `+1160 =10 −4` | **+845** (+768 to +984) | 100.0 % | +18.2 ± 0.5 | 11.04 / 21.36 | 19.2 / 22.1 | 5.13M / 36.74M | [6m 24s](benchmark-results/match_p8_v6_vs_v1_100ms_1t.md) |
| 2 | `Stello 2.0` (`v2`) | 100 ms | 1t | **83.3 %** (81.4–85.1 %) | `+914 =127 −133` | **+279** (+256 to +303) | 100.0 % | +4.8 ± 0.3 | 14.35 / 21.69 | 20.6 / 21.8 | 6.80M / 37.05M | [6m 10s](benchmark-results/match_p8_v6_vs_v2_100ms_1t.md) |
| 3 | `Stello 4.0` (`v4`) | 100 ms | 1t | **77.2 %** (75.2–79.1 %) | `+819 =174 −181` | **+212** (+193 to +232) | 100.0 % | +3.4 ± 0.3 | 16.18 / 21.65 | 21.3 / 21.7 | 15.21M / 36.65M | [6m 05s](benchmark-results/match_p8_v6_vs_v4_100ms_1t.md) |
| 4 | `Stello 5.0` (`v5`) | 100 ms | 1t | **68.3 %** (66.1–70.5 %) | `+703 =197 −274` | **+133** (+116 to +151) | 100.0 % | +2.0 ± 0.2 | 17.35 / 21.70 | 20.4 / 21.7 | 20.13M / 36.91M | [6m 06s](benchmark-results/match_p8_v6_vs_v5_100ms_1t.md) |
| 5 | `Egaroucid 7.8.4` (`egaroucid-cpp`) | 100 ms | 1t | **82.9 %** (81.1–84.7 %) | `+907 =132 −135` | **+274** (+253 to +297) | 100.0 % | +4.6 ± 0.3 | 11.58 / 21.52 | 20.0 / 21.8 | 11.69M / 35.20M | [6m 36s](benchmark-results/match_p8_v6_vs_egaroucid_cpp_100ms_1t.md) |
| 6 | `Edax 4.7` (`edax`) | 100 ms | 1t | **52.4 %** (50.1–54.6 %) | `+492 =246 −436` | **+17** (+1 to +32) | 98.1 % | +0.4 ± 0.2 | 21.63 / 21.48 | 21.6 / 21.5 | 38.99M / 34.31M | [6m 16s](benchmark-results/match_p8_v6_vs_edax_100ms_1t.md) |
| 7 | `Edax AVX 4.5.7` (`edax-avx`) | 100 ms | 1t | **52.4 %** (50.2–54.7 %) | `+499 =233 −442` | **+17** (+1 to +33) | 98.2 % | +0.4 ± 0.2 | 21.78 / 21.53 | 21.7 / 21.5 | 40.62M / 35.02M | [6m 16s](benchmark-results/match_p8_v6_vs_edax_avx_100ms_1t.md) |
| 8 | `Stello 4.0` (`v4`) | 100 ms | 8t | **77.7 %** (75.8–79.5 %) | `+804 =216 −154` | **+217** (+199 to +236) | 100.0 % | +3.1 ± 0.2 | 18.54 / 25.29 | 22.9 / 24.3 | 104.45M / 228.61M | [45m 10s](benchmark-results/match_p8_v6_vs_v4_100ms_8t.md) |
| 9 | `Stello 5.0` (`v5`) | 100 ms | 8t | **66.9 %** (64.8–69.0 %) | `+661 =249 −264` | **+122** (+106 to +139) | 100.0 % | +1.7 ± 0.2 | 20.17 / 25.23 | 22.7 / 24.2 | 118.66M / 226.53M | [44m 37s](benchmark-results/match_p8_v6_vs_v5_100ms_8t.md) |
| 10 | `Egaroucid 7.8.4` (`egaroucid-cpp`) | 100 ms | 8t | **65.3 %** (63.2–67.4 %) | `+626 =281 −267` | **+110** (+94 to +126) | 100.0 % | +1.4 ± 0.2 | 20.27 / 25.23 | 23.0 / 24.2 | 83.05M / 224.04M | [47m 23s](benchmark-results/match_p8_v6_vs_egaroucid_cpp_100ms_8t.md) |
| 11 | `Edax 4.7` (`edax`) | 100 ms | 8t | **50.2 %** (48.1–52.3 %) | `+437 =305 −432` | **+1** (−13 to +16) | 57.9 % | +0.1 ± 0.2 | 25.04 / 25.38 | 24.1 / 24.2 | 219.31M / 235.24M | [45m 19s](benchmark-results/match_p8_v6_vs_edax_100ms_8t.md) |
| 12 | `Edax AVX 4.5.7` (`edax-avx`) | 100 ms | 8t | **51.0 %** (49.0–53.1 %) | `+447 =304 −423` | **+7** (−7 to +22) | 83.3 % | +0.3 ± 0.2 | 25.17 / 25.24 | 24.1 / 24.1 | 230.52M / 228.19M | [45m 20s](benchmark-results/match_p8_v6_vs_edax_avx_100ms_8t.md) |
| 13 | `Stello 1` (`v1`) | 500 ms | 1t | **98.6 %** (98.1–99.2 %) | `+1150 =16 −8` | **+744** (+682 to +839) | 100.0 % | +14.4 ± 0.5 | 12.95 / 25.73 | 20.8 / 24.7 | 5.30M / 43.05M | [29m 46s](benchmark-results/match_p8_v6_vs_v1_500ms_1t.md) |
| 14 | `Stello 2.0` (`v2`) | 500 ms | 1t | **81.1 %** (79.3–83.0 %) | `+861 =183 −130` | **+253** (+233 to +275) | 100.0 % | +3.7 ± 0.2 | 17.31 / 26.03 | 22.7 / 24.3 | 7.53M / 43.91M | [28m 11s](benchmark-results/match_p8_v6_vs_v2_500ms_1t.md) |
| 15 | `Stello 4.0` (`v4`) | 500 ms | 1t | **76.1 %** (74.2–78.1 %) | `+785 =218 −171` | **+202** (+184 to +221) | 100.0 % | +2.9 ± 0.2 | 19.11 / 26.00 | 23.4 / 24.3 | 17.17M / 43.87M | [27m 53s](benchmark-results/match_p8_v6_vs_v4_500ms_1t.md) |
| 16 | `Stello 5.0` (`v5`) | 500 ms | 1t | **65.5 %** (63.5–67.5 %) | `+640 =258 −276` | **+111** (+96 to +127) | 100.0 % | +1.4 ± 0.2 | 20.42 / 25.90 | 22.9 / 24.2 | 20.93M / 41.97M | [27m 50s](benchmark-results/match_p8_v6_vs_v5_500ms_1t.md) |
| 17 | `Egaroucid 7.8.4` (`egaroucid-cpp`) | 500 ms | 1t | **66.3 %** (64.1–68.4 %) | `+642 =272 −260` | **+117** (+101 to +134) | 100.0 % | +1.7 ± 0.2 | 19.18 / 25.81 | 22.9 / 24.3 | 15.21M / 41.74M | [28m 52s](benchmark-results/match_p8_v6_vs_egaroucid_cpp_500ms_1t.md) |
| 18 | `Edax 4.7` (`edax`) | 500 ms | 1t | **51.9 %** (49.8–54.0 %) | `+465 =288 −421` | **+13** (−1 to +28) | 96.1 % | +0.3 ± 0.2 | 25.96 / 25.88 | 23.8 / 24.1 | 43.32M / 42.78M | [28m 05s](benchmark-results/match_p8_v6_vs_edax_500ms_1t.md) |
| 19 | `Edax AVX 4.5.7` (`edax-avx`) | 500 ms | 1t | **51.4 %** (49.3–53.4 %) | `+443 =320 −411` | **+9** (−5 to +24) | 90.4 % | +0.2 ± 0.2 | 26.08 / 25.85 | 23.9 / 24.0 | 44.41M / 41.93M | [28m 03s](benchmark-results/match_p8_v6_vs_edax_avx_500ms_1t.md) |
| 20 | `Stello 4.0` (`v4`) | 500 ms | 8t | **73.0 %** (71.1–74.9 %) | `+730 =254 −190` | **+173** (+156 to +190) | 100.0 % | +2.2 ± 0.2 | 21.62 / 29.44 | 25.2 / 26.9 | 127.97M / 320.10M | [3h 24m](benchmark-results/match_p8_v6_vs_v4_500ms_8t.md) |
| 21 | `Stello 5.0` (`v5`) | 500 ms | 8t | **65.0 %** (63.0–67.0 %) | `+612 =302 −260` | **+107** (+93 to +123) | 100.0 % | +1.3 ± 0.1 | 23.71 / 29.43 | 25.4 / 26.8 | 144.90M / 317.84M | [3h 19m](benchmark-results/match_p8_v6_vs_v5_500ms_8t.md) |
| 22 | `Egaroucid 7.8.4` (`egaroucid-cpp`) | 500 ms | 8t | **56.6 %** (54.7–58.5 %) | `+505 =319 −350` | **+46** (+33 to +59) | 100.0 % | +0.6 ± 0.1 | 26.51 / 29.37 | 25.4 / 26.8 | 104.26M / 317.69M | [3h 27m](benchmark-results/match_p8_v6_vs_egaroucid_cpp_500ms_8t.md) |
| 23 | `Edax 4.7` (`edax`) | 500 ms | 8t | **50.0 %** (48.2–51.8 %) | `+413 =348 −413` | **0** (−12 to +12) | 50.0 % | +0.1 ± 0.1 | 29.52 / 29.50 | 26.2 / 26.8 | 294.64M / 327.95M | [3h 22m](benchmark-results/match_p8_v6_vs_edax_500ms_8t.md) |
| 24 | `Edax AVX 4.5.7` (`edax-avx`) | 500 ms | 8t | **49.3 %** (47.5–51.1 %) | `+404 =349 −421` | **−5** (−18 to +8) | 21.6 % | 0.0 ± 0.1 | 29.59 / 29.40 | 26.2 / 26.7 | 304.90M / 317.61M | [3h 22m](benchmark-results/match_p8_v6_vs_edax_avx_500ms_8t.md) |
| 25 | `Stello 1` (`v1`) | 2,000 ms | 1t | **98.7 %** (98.2–99.2 %) | `+1147 =23 −4` | **+749** (+692 to +835) | 100.0 % | +12.8 ± 0.4 | 14.22 / 29.22 | 22.1 / 26.7 | 5.21M / 48.98M | [1h 52m](benchmark-results/match_p8_v6_vs_v1_2000ms_1t.md) |
| 26 | `Stello 2.0` (`v2`) | 2,000 ms | 1t | **76.9 %** (75.1–78.7 %) | `+782 =241 −151` | **+209** (+192 to +227) | 100.0 % | +2.7 ± 0.2 | 19.77 / 29.29 | 24.4 / 26.2 | 8.10M / 49.63M | [1h 45m](benchmark-results/match_p8_v6_vs_v2_2000ms_1t.md) |
| 27 | `Stello 4.0` (`v4`) | 2,000 ms | 1t | **73.3 %** (71.4–75.2 %) | `+736 =249 −189` | **+175** (+159 to +192) | 100.0 % | +2.2 ± 0.2 | 21.49 / 29.23 | 25.1 / 26.3 | 18.22M / 49.26M | [1h 43m](benchmark-results/match_p8_v6_vs_v4_2000ms_1t.md) |
| 28 | `Stello 5.0` (`v5`) | 2,000 ms | 1t | **64.3 %** (62.3–66.2 %) | `+599 =311 −264` | **+102** (+87 to +117) | 100.0 % | +1.2 ± 0.1 | 23.17 / 29.20 | 25.0 / 26.2 | 22.41M / 48.33M | [1h 42m](benchmark-results/match_p8_v6_vs_v5_2000ms_1t.md) |
| 29 | `Egaroucid 7.8.4` (`egaroucid-cpp`) | 2,000 ms | 1t | **57.1 %** (55.2–59.0 %) | `+505 =330 −339` | **+49** (+36 to +63) | 100.0 % | +0.7 ± 0.1 | 25.89 / 29.12 | 24.9 / 26.2 | 17.76M / 48.01M | [1h 45m](benchmark-results/match_p8_v6_vs_egaroucid_cpp_2000ms_1t.md) |
| 30 | `Edax 4.7` (`edax`) | 2,000 ms | 1t | **50.8 %** (48.9–52.6 %) | `+420 =352 −402` | **+5** (−8 to +18) | 78.8 % | +0.1 ± 0.1 | 29.47 / 29.18 | 25.6 / 26.2 | 45.63M / 48.70M | [1h 44m](benchmark-results/match_p8_v6_vs_edax_2000ms_1t.md) |
| 31 | `Edax AVX 4.5.7` (`edax-avx`) | 2,000 ms | 1t | **50.0 %** (48.0–51.9 %) | `+412 =349 −413` | **0** (−14 to +13) | 48.3 % | +0.1 ± 0.1 | 29.56 / 29.12 | 25.6 / 26.1 | 47.27M / 47.87M | [1h 44m](benchmark-results/match_p8_v6_vs_edax_avx_2000ms_1t.md) |
| 32 | `Stello 4.0` (`v4`) | 2,000 ms | 8t | **70.7 %** (69.0–72.5 %) | `+684 =293 −197` | **+153** (+139 to +169) | 100.0 % | +1.7 ± 0.2 | 24.24 / 32.33 | 27.0 / 28.7 | 149.61M / 395.40M | [12h 31m](benchmark-results/match_p8_v6_vs_v4_2000ms_8t.md) |
| 33 | `Stello 5.0` (`v5`) | 2,000 ms | 8t | **60.3 %** (58.6–62.0 %) | `+536 =344 −294` | **+73** (+60 to +85) | 100.0 % | +0.8 ± 0.1 | 26.88 / 32.31 | 27.5 / 28.7 | 171.78M / 394.32M | [12h 12m](benchmark-results/match_p8_v6_vs_v5_2000ms_8t.md) |
| 34 | `Egaroucid 7.8.4` (`egaroucid-cpp`) | 2,000 ms | 8t | **59.4 %** (57.5–61.2 %) | `+520 =354 −300` | **+66** (+53 to +79) | 100.0 % | +0.7 ± 0.1 | 29.33 / 32.32 | 27.0 / 28.6 | 122.16M / 395.13M | [12h 05m](benchmark-results/match_p8_v6_vs_egaroucid_cpp_2000ms_8t.md) |
| 35 | `Edax 4.7` (`edax`) | 2,000 ms | 8t | **49.7 %** (48.0–51.4 %) | `+383 =401 −390` | **−2** (−14 to +10) | 36.4 % | 0.0 ± 0.1 | 32.82 / 32.26 | 27.8 / 28.6 | 356.37M / 394.65M | [12h 32m](benchmark-results/match_p8_v6_vs_edax_2000ms_8t.md) |
| 36 | `Edax AVX 4.5.7` (`edax-avx`) | 2,000 ms | 8t | **50.1 %** (48.4–51.8 %) | `+400 =376 −398` | **+1** (−11 to +12) | 53.9 % | −0.1 ± 0.1 | 32.90 / 32.27 | 27.8 / 28.5 | 375.80M / 398.53M | [12h 32m](benchmark-results/match_p8_v6_vs_edax_avx_2000ms_8t.md) |

- **Milestone Summary (from Phase 0 `Stello 5.0` -> Phase 8 `Stello 6.0`):**
  - **Head-to-head vs `Stello 5.0`:** **`+133 / +111 / +102` Elo** (`1t` at `100 / 500 / 2,000 ms`) and **`+122 / +107 / +73` Elo** (`8t`), with `100.0 %` LOS across all `6` conditions (`+1.2–2.0` discs/g at `1t`, `+0.8–1.7` discs/g at `8t`).
  - **vs `Edax 4.7`:** Turned Phase 0's **`−81 / −87 / −89` Elo** (`1t`) and **`−89 / −86 / −63` Elo** (`8t`) deficits into **`+17 / +13 / +5` Elo** (`1t`) and statistical parity **`+1 / 0 / −2` Elo** (`8t`).
  - **vs `Edax AVX 4.5.7`:** Closed the entire **`−103 / −91 / −93` Elo** (`1t`) and **`−94 / −91 / −58` Elo** (`8t`) Phase 0 deficit to statistical parity (**`+17 / +9 / 0` Elo** at `1t`, **`+7 / −5 / +1` Elo** at `8t`), actually leading significantly at `100 ms 1t` (`+17` Elo, `98.2 %` LOS).
  - **vs `Egaroucid 7.8.4`:** Extended Phase 0's mixed `+175 / +35 / −55` (`1t`) and `−14 / −36 / −13` (`8t`) into clean `100.0 %`-LOS victories across **all `6` conditions** (**`+274 / +117 / +49` Elo** at `1t`, **`+110 / +46 / +66` Elo** at `8t`).

### 3. Final FFO `#40–49` & `#50–59` Exact Solve Benchmarks (`Stello 6.0`, `hash-bits=19`, All Exact)

| Suite | Threads | Passes | Exact | Total Nodes | Total Time | Nodes/s | Scaling vs `1t` | Speedup vs `Stello 5.0` | File |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
| FFO `#40–49` | 1 | 3 | 10/10 | **653,161,200** | **9.227 s** | 70.79M | 1.00× | **1.81×** *(16.664 s)* | [p8_v6_ffo40-49_1t.json](benchmark-results/p8_v6_ffo40-49_1t.json) |
| FFO `#40–49` | 8 | 3 | 10/10 | **704,547,485** | **1.640 s** | 429.63M | 5.63× (+7.9 % N) | **1.90×** *(3.114 s)* | [p8_v6_ffo40-49_8t.json](benchmark-results/p8_v6_ffo40-49_8t.json) |
| FFO `#40–49` | 16 | 3 | 10/10 | **747,207,928** | **1.439 s** | 519.12M | 6.41× (+14.4 % N) | **1.83×** *(2.629 s)* | [p8_v6_ffo40-49_16t.json](benchmark-results/p8_v6_ffo40-49_16t.json) |
| FFO `#50–59` | 1 | 1 | 10/10 | **13,688,826,403** | **214.219 s** | 63.90M | 1.00× | **2.61×** *(559.648 s)* | [p8_v6_ffo50-59_1t.json](benchmark-results/p8_v6_ffo50-59_1t.json) |
| FFO `#50–59` | 8 | 1 | 10/10 | **14,995,213,899** | **33.086 s** | 453.22M | 6.47× (+9.5 % N) | **3.18×** *(105.095 s)* | [p8_v6_ffo50-59_8t.json](benchmark-results/p8_v6_ffo50-59_8t.json) |
| FFO `#50–59` | 16 | 1 | 10/10 | **15,853,873,278** | **27.125 s** | 584.48M | 7.90× (+15.8 % N) | **3.43×** *(93.144 s)* | [p8_v6_ffo50-59_16t.json](benchmark-results/p8_v6_ffo50-59_16t.json) |

`Stello 6.0` solves both FFO `#40–49` and `#50–59` faster than **every Phase 0 baseline** at both `1t` and `8t`: e.g., FFO `#50–59` `1t` drops from `559.648 s` (`v5`) to **`214.219 s`** (beating `Edax AVX 4.5.7` `253.005 s`, `Edax 4.7` `265.765 s`, and `Egaroucid 7.8.4` `325.701 s`), and `8t` drops from `105.095 s` (`v5`) to **`33.086 s`** (beating `Edax AVX 4.5.7` `38.487 s`, `Edax 4.7` `39.434 s`, and `Egaroucid 7.8.4` `50.333 s`).

### 4. Fixed-Level Non-Selective Evaluation Benchmark (`Levels 1, 5, 10`, `21` Matches × `1,174` Games)

Inspired by FlipMind 1.0.0 ([othelloclub.com/en/notice_en/46](https://othelloclub.com/en/notice_en/46)), added `std-level` and FlipMind pair-disc-sum W/D/L scoring to `Stello.Benchmark` ([StdLevelMatchPlayer.cs](../Stello.Net/tools/Stello.Benchmark/StdLevelMatchPlayer.cs), [MatchReport.cs](../Stello.Net/tools/Stello.Benchmark/MatchReport.cs)). Levels **1, 5, and 10** run **100 % non-selectively** at matched midgame depths (`1.00`, `5.00`, `10.00`) and identical exact-solve thresholds (`<=2`, `<=10`, `<=20` empties) across all engines, isolating static evaluation quality on `starts-v6.txt` (`587` pairs, `book=off`). *(Fixed levels past L10 were intentionally omitted because level-specific selective-endgame thresholds confound evaluation comparisons; full multi-aspect engine strength is measured by the `36`-match timed matrix above.)*

| Level | Opponent / Pair | Stello 5.0 (Game % / Elo · Pair-Disc W/D/L % / Elo) | Stello 6.0 (Game % / Elo · Pair-Disc W/D/L % / Elo) | FlipMind 1.0.0 Ref* | Reports |
|---|---|---|---|---|---|
| **L1** *(d=1, ≤2)* | vs `Edax 4.7` | `60.5 %` **+74** · `+376 =11 −200` `65.0 %` **+107** | `64.3 %` **+102** · `+408 =10 −169` `70.4 %` **+150** | — | [v5](benchmark-results/match_lvl1_v5_vs_edax.md) · [v6](benchmark-results/match_lvl1_v6_vs_edax.md) |
| **L1** | vs `Edax AVX 4.5.7` | `60.7 %` **+76** · `+381 =12 −194` `65.9 %` **+115** | `64.7 %` **+105** · `+414 =12 −161` `71.6 %` **+160** | `64.6 %` | [v5](benchmark-results/match_lvl1_v5_vs_edax_avx.md) · [v6](benchmark-results/match_lvl1_v6_vs_edax_avx.md) |
| **L1** | vs `Egaroucid 7.8.4` | `50.2 %` **+1** · `+301 =14 −272` `52.5 %` **+17** | `58.4 %` **+59** · `+351 =15 −221` `61.1 %` **+78** | `51.1 %` | [v5](benchmark-results/match_lvl1_v5_vs_egaroucid_cpp.md) · [v6](benchmark-results/match_lvl1_v6_vs_egaroucid_cpp.md) |
| **L1** | `v6` vs `v5` | — | `55.5 %` **+38** · `+328 =15 −244` `57.2 %` **+50** | — | [v6 vs v5](benchmark-results/match_lvl1_v6_vs_v5.md) |
| **L5** *(d=5, ≤10)* | vs `Edax 4.7` | `58.9 %` **+63** · `+369 =17 −201` `64.3 %` **+102** | `63.6 %` **+97** · `+386 =26 −175` `68.0 %` **+131** | — | [v5](benchmark-results/match_lvl5_v5_vs_edax.md) · [v6](benchmark-results/match_lvl5_v6_vs_edax.md) |
| **L5** | vs `Edax AVX 4.5.7` | `59.0 %` **+63** · `+365 =21 −201` `64.0 %` **+100** | `64.1 %` **+100** · `+387 =25 −175` `68.1 %` **+131** | `62.1 %` | [v5](benchmark-results/match_lvl5_v5_vs_edax_avx.md) · [v6](benchmark-results/match_lvl5_v6_vs_edax_avx.md) |
| **L5** | vs `Egaroucid 7.8.4` | `52.9 %` **+20** · `+313 =19 −255` `54.9 %` **+34** | `58.5 %` **+59** · `+349 =25 −213` `61.6 %` **+82** | `56.4 %` | [v5](benchmark-results/match_lvl5_v5_vs_egaroucid_cpp.md) · [v6](benchmark-results/match_lvl5_v6_vs_egaroucid_cpp.md) |
| **L5** | `v6` vs `v5` | — | `54.3 %` **+30** · `+312 =15 −260` `54.4 %` **+31** | — | [v6 vs v5](benchmark-results/match_lvl5_v6_vs_v5.md) |
| **L10** *(d=10, ≤20)* | vs `Edax 4.7` | `53.2 %` **+22** · `+311 =51 −225` `57.3 %` **+51** | `58.3 %` **+58** · `+343 =43 −201` `62.1 %` **+86** | — | [v5](benchmark-results/match_lvl10_v5_vs_edax.md) · [v6](benchmark-results/match_lvl10_v6_vs_edax.md) |
| **L10** | vs `Edax AVX 4.5.7` | `53.3 %` **+23** · `+311 =51 −225` `57.3 %` **+51** | `58.3 %` **+58** · `+343 =43 −201` `62.1 %` **+86** | `61.7 %` | [v5](benchmark-results/match_lvl10_v5_vs_edax_avx.md) · [v6](benchmark-results/match_lvl10_v6_vs_edax_avx.md) |
| **L10** | vs `Egaroucid 7.8.4` | `52.9 %` **+20** · `+282 =59 −246` `53.1 %` **+21** | `55.1 %` **+36** · `+324 =42 −221` `58.8 %` **+62** | `57.1 %` | [v5](benchmark-results/match_lvl10_v5_vs_egaroucid_cpp.md) · [v6](benchmark-results/match_lvl10_v6_vs_egaroucid_cpp.md) |
| **L10** | `v6` vs `v5` | — | `56.7 %` **+47** · `+319 =64 −204` `59.8 %` **+69** | — | [v6 vs v5](benchmark-results/match_lvl10_v6_vs_v5.md) |

*\*FlipMind 1.0.0 pair-disc percentages from `othelloclub.com/en/notice_en/46` (`1,000` XOT pairs vs Edax 4.5.6 and Egaroucid 7.8.2) are external reference context from a different opening suite.*
