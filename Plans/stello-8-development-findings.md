# Stello 8 development findings

One-writer, append-only execution record for Stello 8.0 development (distinct from [stello-8-replanning-findings.md](stello-8-replanning-findings.md)). Do not overwrite earlier decisions or handoffs. Each checkpoint appends one entry following the [record and resume rules](../Prompts/Developing%20Stello%208.0/README.md#record-and-resume).

---

## CTL-01 / pin | 2027-01-01 | HOST-S

### Unit@instance / checkpoint / run ID / parent entry and input IDs + digests

- **Unit / checkpoint / run ID:** `CTL-01` / `pin` / `CTL01-PIN-20270101-01`
- **Start / end (UTC):** `2027-01-01T09:59:13Z` → `2027-01-01T10:08:49Z` (`09:35` wall, `575.8 s`)
- **Parent execution tree:** `main` at `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`, Git tree `774a03c08105d07829a11f19c2f4c682ee865147`, clean working tree on entry; submodule `external/GameShell` at `788d2d395d8282ce0ead7dc52d936f468bbab4b3` (clean).

| Input / parent artifact | Bytes | Full SHA-256 | Git blob / note |
|---|---:|---|---|
| [stello-8-replanning-findings.md](stello-8-replanning-findings.md) | `505,315` | `DC79045955931A75719CB7B5822ECBF765DC0717D799AA1B2FBD08B13600350F` | R00–R10 + R10T investigation record |
| [stello-8-development-index.md](stello-8-development-index.md) | `40,418` | `695DFBAFD3584015CC329A70FF3B00F9E96E587FD0E92881F2AC27186997F61E` | Matches post-R10T prefix `695DFBAFD3584015` |
| [stello-8-development-01-controls.md](stello-8-development-01-controls.md) | `28,072` | `F2AACE8F970020B74A8F85AEBC54AE82826A25D8C4ACE6DB0DFFF5F409FC40B0` | Matches post-R10T prefix `F2AACE8F970020B7` |
| [Developing Stello 8.0/README.md](../Prompts/Developing%20Stello%208.0/README.md) | `18,728` | `AF74620D4667C759A048FDD934F646CF1D1679561C596F80996973E01185AF13` | Matches post-R10T prefix `AF74620D4667C759` |
| [CTL-01.md](../Prompts/Developing%20Stello%208.0/CTL-01.md) | `4,133` | `F065476FAC8CCABD0519784A27C0BEFDDA041F135134D7FF4129E29BF363CCC4` | Starter executed (checkpoint `pin` only) |
| **A** [stello-eval.bin](../Stello.Net/Book/stello-eval.bin) | `9,154,938` | `6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE` | blob `a830fba2ae7e917c382084b25bb5cf5d2724d70a`; matches owner pin |
| [stello-v3-signatures.txt](../Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt) (disk CRLF) | `11,929` | `F493152737FFFCDCBFC248325727E716AF1101B59A232CDC9B9C7A4D2F3F2C97` | blob `86028cb9ba556ee1e17e2f85316e519aacdb7dc5` |
| `stello-v3-signatures.txt` (normalized LF) | `11,803` | `3DF00D4E01E9064385AB2BD2ACD553A9A69A9F0393BFD98419DA3A88C6318602` | Reconciles LF vs CRLF text digest (`B-FILES`) |
| [midgame.txt](../Stello.Net/tools/Stello.Benchmark/Data/midgame.txt) | `7,775` | `9FF82B2C89A1EF7254282D9217EAF175CC26400AF13871BDF7A4CDFAA185ADB9` | 100 midgame benchmark positions |
| [ffo-40-59.txt](../Stello.Net/tools/Stello.Benchmark/Data/ffo-40-59.txt) | `3,368` | `D1E060FC576C6B764165B8C7F5424E5DC2B6073BEDAD55ED660219900531099B` | FFO #40–59 endgame positions |
| [starts-v6.txt](../Stello.Net/tools/Stello.Benchmark/Data/starts-v6.txt) | `19,101` | `0A67360AA392D05D6A2C000EDDFC1BDA53384ED35454D86400C46B8EE10D4C3D` | blob `136cfd2413df8d539cbf55c5e287b668de82087a` (historical reference only; no match run) |

### Request and approvals / pin, host and active configuration / evidence and counterevidence

- **Owner approvals & scope:**
  - Start approval: `START-2027-01-01-01` (FIX route, acknowledging R10 ready + R10T findings/edits and read-only `blind-audit` tool boundary).
  - Source stop approval: `O-S-2027-01-01-01` (read-only inspection + clean builds and identity/pin checks only; zero edits to production engine/search/Benchmark/Trainer/fixtures; zero `Training data/` access; zero matches, benchmarks, commits, or pushes).
  - Writer authorization: create [stello-8-development-findings.md](stello-8-development-findings.md) and write the `CTL-01 / pin` handoff only.
  - Finite limits: `<= 1 host-hour` wall, `<= 4 GiB` temporary build scratch, `1` build pass per required native/managed/WASM target, `0` paid learning spend.

- **Source drift (from `v7.0` and `B-DEV` to `bb5aa83`):**
  - `v7.0` tag (`79a189ab89ab70f57ede759dd8d68e5f97b21fd3`) → `bb5aa83`: `41` commits. In `Stello.Cpp/src`, **only** [time.hpp](../Stello.Cpp/src/search/time.hpp) changed (`+15/-13`, game-clock rule C).
  - `B-DEV` (`9b5d382de3d5ba8e8ec6e36cbb55eb29bba605ce`) → `0185fafb527981b8d8a6c40ff922fe66630a1f5a` (`R08-DRIFT`): `5` commits (client ratings, [SteadyScore.cs](../Stello.Net/Stello.Engine/SteadyScore.cs), [WebEngineHost.cs](../Stello.Net/Stello.Web/Services/WebEngineHost.cs), [EngineProtocol.cs](../Stello.Net/Stello.Web/Worker/EngineProtocol.cs)); zero native search, Benchmark, or Trainer changes.
  - `0185faf` → `bb5aa83`: `3` commits (`82cf367`, `ca33523`, `bb5aa83`). `R10T` added **only** the read-only `blind-audit` subcommand ([BlindAuditCommand.cs](../Stello.Net/tools/Stello.Trainer/BlindAuditCommand.cs), wired in [TrainerProgram.cs](../Stello.Net/tools/Stello.Trainer/TrainerProgram.cs)) and `6` synthetic tests ([BlindAuditTests.cs](../Stello.Net/Egaroucid.Engine.Tests/BlindAuditTests.cs)); zero engine, search, or `Stello.Benchmark` edits.

- **Pre-clean local stale binaries (hashed before removal, confirmed NOT historical `v7.0` or `B-X`):**
  - `Stello.Cpp/build/clang-release/stello_engine.dll` (pre-clean rebuild `2026-12-29T15:31:59Z`): `10,039,808` B, `FFE1BF89681DFE0FCE432FDAD228D381551001480852CEF22AA369CE54B8E88E` (removed before clean build).
  - `Stello.Cpp/build/windows-ffi/stello_engine.dll` (pre-clean rebuild `2026-12-31T06:37:10Z`): `10,045,440` B, `29EAE39FE92E004C18CBD28A5FE43237E94F50372901591AA3ECF63CA384C247` (removed before clean build).
  - `Stello.Cpp/build/clang-native/stello_engine.dll` (`2026-12-29T15:33:45Z`): `10,069,504` B, `7D347FEB507C1A9BCD6C5C1B77E32D11BB7977C89F2064DA4C32591DE7232CAB` (untouched; not in `pin` matrix).
  - Preserved `Stello.Cpp/ref/` historical DLLs retained untouched: `stello_engine_v7_sp04.dll` `873B028081E16CBE1EA7ADDD876E9BB52D5712E0BEDF6EED608BE7B973639DB9` (`10,036,224` B, `B-SP`), `stello_engine_v7_p51.dll` `AE37045DE3F61507EBA7A7B11B7C4E5BDEF65A44AD697845747B2E88B63BE9FB` (`10,061,824` B), `stello_engine_v7_sp01.dll` `7D837F1EA4F546ED9FC446AA8282D8DB1C948FD35ABF18DF4430C3243B6314F0` (`10,025,472` B), `stello_engine_v6.dll` `A822E13BE7129B237D94E4FE376B0BBF20CFA134FAFB753820F34E99EE8563D3` (`9,801,728` B).

- **Host & toolchain pin (`HOST-S`):**
  - CPU / OS / RAM / Disk: `AMD Ryzen 7 7800X3D 8-Core Processor` (`8C/16T`, `4,201 MHz` base/max reported, `96 MiB` L3); `Microsoft Windows 11 Home 10.0.26300` (`BuildNumber 26300`); `32,653,304 KiB` (`31.14 GiB`) RAM (`~20.6 GiB` free at entry); `C:` `356,080,820,224 B` (`331.63 GiB`) free.
  - Power & privileges: active scheme `8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c (Høj ydeevne / High Performance)`; `SeLockMemoryPrivilege` shows `Disabled` in initial shell token, **but** the account holds the right and `AdjustTokenPrivileges` in [large_pages.cpp](../Stello.Cpp/src/core/large_pages.cpp) enables it per process (verified `stello_engine_large_pages == 1` below).
  - Native toolchain: LLVM `clang++ 23.1.7` (`6532c21545b74e8dbc62183785d397da73e2442e`, target `x86_64-pc-windows-msvc`), `llvm-ar 23.1.7`, `lld-link 23.1.7`, `llvm-objdump 23.1.7`; VS 2022 BuildTools `v17.14.47` (`cl 19.44.35230`), `CMake 3.31.6-msvc6`, `Ninja 1.12.1`, Windows SDK `10.0.26100.0`.
  - .NET / Web / Script runtimes: `.NET SDK 10.0.405` (`global.json` pins `10.0.100`, `rollForward: latestFeature`), workload `wasm-tools 10.0.116/10.0.100`; Emscripten `emcc 7.0.5` (`8a4769663e53a3b44b1da03809cb079b45e032a4`, via `%USERPROFILE%\emsdk\emsdk_env.bat`); `Node v24.22.3`; `Python 3.14.11`.
  - Build flags (pinned from [CMakePresets.json](../Stello.Cpp/CMakePresets.json), [CMakeLists.txt](../Stello.Cpp/CMakeLists.txt), [build_ffi.cmd](../Stello.Cpp/cmake/build_ffi.cmd), [build_wasm.cmd](../Stello.Cpp/cmake/build_wasm.cmd)): C++20 (`CMAKE_CXX_EXTENSIONS=OFF`), `Release`, `-O3 -DNDEBUG -flto -fuse-ld=lld`, `STELLO_ABORT_EXCEPTIONS=ON`, static CRT (`/MT`), `-mcx16`, split `OBJECT` libraries keeping `stello_core_base` before ISA TUs (`patterns_bmi2.cpp` `-mbmi2`, `search_v3.cpp` AVX2/BMI2 `-mno-avx512f`, `search_v4.cpp` AVX-512F/VL/CD/DQ/BW + GFNI `-mprefer-vector-width=256`); WASM uses `-fwasm-exceptions -msimd128 -sSTANDALONE_WASM=1 -sALLOW_MEMORY_GROWTH=1 -sMAXIMUM_MEMORY=2GB -sSTACK_SIZE=2MB` (`INITIAL_MEMORY=16MB` ST / `32MB` + `-pthread` MT).

- **Active configuration, decoded incumbent A, tables, roles & warm state:**
  - Engine identity: `7.0.0`, version code `70000`, `kAbiVersion = 3` ([version.hpp](../Stello.Cpp/src/core/version.hpp)).
  - Incumbent `A` header decoded from gzip payload (`38,436,327` B decompressed = `87` B header + `60 × 2 × 320,302` B int16 delta stream): magic `STELLOEV`, format version `4` (`kMobility2DVersion`), pattern set `stello16` (`64` occurrences/slots), `60` stages, `16` units/disc, 1D + 48×48 2D mobility residuals ([weights.cpp](../Stello.Cpp/src/eval/weights.cpp#L355-L468)).
  - Active default search options: `selective=true`, `probcut_percent=100` (`t=1.00`), `soft_time_percent` default `2/3`, `ybwc=true`, `threads=1`, `hash_bits=19` (`2^19 × 64 B = 33,554,432 B` = `32 MiB` TT payload).
  - Active mid/end MPC tables ([engine.cpp](../Stello.Cpp/src/search/engine.cpp#L35-L79)): `stello16` + `has_mobility=true` formula branch (`mid sigma = 0.9972 + 5.1252x - 2.8746x^2 - 0.5219s + 0.2280d`, floored at `0.5`; `end sigma = max(2.0, 8.0571 - 1.8599x - 0.3890s)` across `kSelectivityT = {0, 1.13, 1.55, 1.81, 2.32, 2.57, 3.29}`).
  - Role map: single model `A` for all midgame/endgame/ordering/screen roles (no split scorer).
  - Cold vs retained state: cold = freshly constructed engine or `clear_hash()` (resets shared TT generation + main and worker local endgame tables); retained = persistent TT and worker states across consecutive turns.

- **Source-pinned identity & attestation gaps (counterevidence / tasks for `CTL-01/capture`):**
  1. **`eval=default` hash/load mismatch:** [MatchCommands.cs](../Stello.Net/tools/Stello.Benchmark/MatchCommands.cs#L745-L775) hashes `Data/stello-eval.bin` when `eval=default` is passed, whereas [MatchCommands.cs](../Stello.Net/tools/Stello.Benchmark/MatchCommands.cs#L853) passes `SearchOptions.Default` (`eval=null`) so native search uses embedded bytes. Currently both bytes are identical (`6840E3C0...`), but future explicit file tests must never rely on `eval=default`.
  2. **Managed `std-level <= 6` gap:** [MatchCommands.cs](../Stello.Net/tools/Stello.Benchmark/MatchCommands.cs#L816-L837) + [StdLevelMatchPlayer.cs](../Stello.Net/tools/Stello.Benchmark/StdLevelMatchPlayer.cs#L23-L61) run managed C# minimax for `2L < empties <= L + 7` using `gapEval` loaded from `Data/stello-eval.bin` (or explicit `eval=`), while native search uses embedded bytes when `eval` is omitted/`default`. Verified both currently point to `6840E3C0...`.
  3. **Per-instance page/thread attestation gap in existing `Stello.Benchmark`:** [MatchCommands.cs](../Stello.Net/tools/Stello.Benchmark/MatchCommands.cs#L70-L71) reports pages from a single throwaway trial engine (`SearchEngine.GetsLargePages`), not each live worker instance; [StelloLibraryMatchPlayer.cs](../Stello.Net/tools/Stello.Benchmark/StelloLibraryMatchPlayer.cs) does not bind `stello_engine_large_pages`.

### Registered coverage, method, tolerances, failure rules / actual tests and denominators

- **Pinned supported path matrix on `HOST-S` (6/6 natively supported; zero hardware simulation):**
  - `Portable`, `V3` (AVX2+BMI2), `V4` (AVX-512VL/CD/DQ/BW + GFNI, 256-bit EVEX, zero ZMM), `Managed FFI` (`windows-ffi` via `Stello.Engine`), `WASM ST` (Node `v24.22.3`), `WASM MT1` (Node `v24.22.3`, `worker_threads` with `-pthread`).
- **Pinned public case list (not full capture yet):** `105` non-comment rows in `stello-v3-signatures.txt`, `0` duplicates: `100` `midgame.txt` `depth=10` + `5` `ffo-40-59.txt` `#40..44` `solve` (target `630` full rows across the 6 paths deferred to `CTL-01/capture`).
- **Clean single-pass builds & automated tests executed:**

| Check | Result | Notes / denominator |
|---|---|---|
| `cmake --preset clang-release` + `--build` | **PASS** | Clean build from `bb5aa83`; `35/35` targets, `0` errors |
| `ctest --preset clang-release --output-on-failure` | **5/5 PASS** (`57.56 s`) | `stello_tests` `37.91 s` (incl. `stello_v3_all_105_signatures_match_baseline` on Portable/V3/V4), `stello_cli_version` `0.01 s`, `stello_cli_microbench` `0.29 s`, `stello_isa_checker` `0.15 s`, `stello_isa_containment` `19.20 s` |
| `stello-cpp microbench --cpu {portable,v3,v4} --only flips` | **3/3 PASS** | Confirmed effective dispatch labels `portable`, `v3/avx2`, `v4/avx512vl`; identical checksum `6ccfe7d910920687` |
| `dotnet build Stello.Net\Stello.Net.slnx -c Release -warnaserror -p:StelloWasmThreads=required` | **PASS** (`2m 01.98s`) | Clean `windows-ffi`, `wasm-st`, `wasm-mt`, and `18/18` .NET projects; `0` warnings, `0` errors |
| `check_isa_containment.py` on `windows-ffi/stello_engine.dll` | **PASS** | `mode=portable, syms=1817, insns=160547: zmm=0, avx512_leaks=0, avx_bmi_leaks=0, illegal_edges=0` (`v4_avx512_funcs=25, v3_avx_funcs=78, crt_dispatch_avx_funcs=47`) |
| `dotnet test` — `Stello.Engine.Tests` | **593/593 PASS** (`17 s`) | `0` failed, `0` skipped |
| `dotnet test` — `Egaroucid.Engine.Tests` | **161 PASS, 8 SKIP, 0 FAIL** (`1m 27s`) | `8` skips are optional legacy `v3.0` Rust DLL tests; includes `6/6` `BlindAuditTests` |
| `dotnet test` — `Stello.Net.Tests` | **132/133 parallel; 1/1 isolated PASS** | `MainViewModelTests.MoveNow_SkipsTheDelay` hit `TimeoutException` under 4-suite parallel load; passed isolated in `323 ms` |
| `dotnet test` — `Stello.Ggs.Tests` | **481 PASS, 2 FAIL** (`3m 54s`) | Both failed again isolated (see faults below; out-of-scope GGS/FlipSight UI client suite) |
| `node --test engine.test.mjs engine-mt.test.mjs` | **20/20 PASS** (`3.22 s`) | `0` failed, `0` skipped; smoke tests cover `22/105` ST and `12/105` MT1 signatures only |

- **Loaded-module verification, explicit file vs embedded A spot checks (cold 1t `hb19`):**
  - `GetModuleFileNameW` confirmed OS-loaded path and SHA-256 exactly match staged bytes for both `windows-ffi` and `B-X`. Both exported `stello_version() == 70000` and `stello_abi_version() == 3`.
  - **`g01e48 depth=10`:** `c4 -81 Heuristic 10 26002 19647` — **exact match** across `(windows-ffi, embedded)`, `(windows-ffi, explicit A)`, `(B-X, embedded)`, `(B-X, explicit A)`, `(WASM ST, embedded)`, `(WASM ST, explicit A)`, `(WASM MT1, embedded)`, `(WASM MT1, explicit A)`.
  - **`g01e36 depth=10`:** `b4 1425 Heuristic 10 32616 22623` — **exact match** across all 4 native `(binary, mode)` combinations.

- **Per-instance attestation (2 concurrent live `hb19` instances + `set_threads(4)` probe; NOT trial probe):**

| Path / env | `inst1` / `inst2` large pages | TT payload / inst (`hb19`) | `PrivateUsage` Δ `inst1` / `inst2` | OS threads `before→i1→i2→t4→destroy` | Workers added (`t4`) |
|---|---:|---:|---:|---|---:|
| `windows-ffi` (default env) | `1` / `1` | `33,554,432 B` (`32 MiB`) | `33,976,320` / `33,607,680 B` | `4 → 4 → 4 → 7 → 4` | `+3` |
| `B-X` (default env) | `1` / `1` | `33,554,432 B` (`32 MiB`) | `33,554,432` / `33,554,432 B` | `4 → 4 → 4 → 7 → 4` | `+3` |
| `windows-ffi` (`STELLO_LARGE_PAGES=off`) | `0` / `0` | `33,554,432 B` (`32 MiB`) | `120,406,016`\* / `33,624,064 B` | `4 → 4 → 4 → 7 → 4` | `+3` |
| `B-X` (`STELLO_LARGE_PAGES=off`) | `0` / `0` | `33,554,432 B` (`32 MiB`) | `120,471,552`\* / `33,624,064 B` | `4 → 4 → 4 → 7 → 4` | `+3` |

  \* Includes first-time process-wide initialization of decoded embedded `stello-eval.bin` tables (`~86.8 MiB`) in `--attest-only` runs; `WorkingSetSize` barely moved when large pages were `1` (`+221 KiB` / `+102 KiB`) because Windows excludes `MEM_LARGE_PAGES` from standard working-set accounting while `PrivateUsage`/`PagefileUsage` counts them.
- **WASM ST / MT1 linear-memory & thread attestation:**
  - `wasm-st`: `version="7.0.0"`, `threaded=false`, `idleThreads=0`; `memory.buffer.byteLength` `16,777,216 B` (`16 MiB`) → `238,747,648 B` (`227.69 MiB`, embedded `init(hb19)`) → `381,747,200 B` (`364.06 MiB`, explicit file `init(hb19)`).
  - `wasm-mt1`: `version="7.0.0"`, `threaded=true`, `idleThreads=1` after spawning 1 `worker_threads` worker; `memory.buffer.byteLength` `33,554,432 B` (`32 MiB`) → `239,796,224 B` (`228.69 MiB`, embedded `init(hb19)`) → `382,861,312 B` (`365.13 MiB`, explicit file `init(hb19)`).

### Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations

| Staged / immutable artifact | Bytes | Full SHA-256 | Staging / verification |
|---|---:|---|---|
| `Stello.Cpp/build/clang-release/stello-cpp.exe` | `10,652,160` | `8FC032E1C097613A036345FA05499F8F69708CE30A4ED75984A2A24B5D61F011` | Native CLI (`Portable/V3/V4`) |
| `Stello.Cpp/build/clang-release/stello_engine.dll` | `10,045,440` | `29031377858AACBFDD2C976F7A696133090D7967E183F7E9FFFE8BEB3BBAE68D` | Clean `clang-release` DLL |
| **`B-X`** `Stello.Cpp/ref/stello_engine_bx_bb5aa83.dll` | `10,045,440` | `29031377858AACBFDD2C976F7A696133090D7967E183F7E9FFFE8BEB3BBAE68D` | Byte-identical copy of `clang-release` DLL (git-ignored `ref/`, distinct filename for `stello-lib`) |
| `Stello.Cpp/build/clang-release/stello_tests.exe` | `11,436,544` | `2C0D0FDF3AFA9533489F9B2F827A52095EE24070B689E50859AF86B6DE0CE040` | Native test runner |
| `Stello.Cpp/build/windows-ffi/stello_engine.dll` (+ 4 `.NET` copies) | `10,045,440` | `533BA83A9A64CC6A1A021E7EEAE6889C052364D607C410C04E788EEA36E5764E` | Identical across `Stello.Engine`, `Stello.Benchmark`, `Stello.Trainer`, `Stello.Engine.Tests`; **absent** from `Stello.Web/bin/Release/net10.0/` |
| `Data/stello-eval.bin` (`Stello.Benchmark`, `Stello.Trainer`) | `9,154,938` | `6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE` | Identical to `Stello.Net/Book/stello-eval.bin` |
| `Stello.Net/Stello.Web/wwwroot/engine/stello_wasm_bg.wasm` | `9,534,031` | `F1B0AB84B7FA1AC1A1580DDD1A1696F669EB223EE6F0936767516D6099BE32CE` | Identical to `Stello.Cpp/build/wasm-st/stello_wasm_bg.wasm` |
| `Stello.Net/Stello.Web/wwwroot/engine-mt/stello_wasm_bg.wasm` | `9,568,884` | `1ED3AF545EA5F5D93605EA0115351E509941B5F502329826A4AC9314B3C97A11` | Identical to `Stello.Cpp/build/wasm-mt/stello_wasm_bg.wasm` |
| `stello_wasm.js` (`wwwroot/engine` & `wwwroot/engine-mt`) | `10,543` | `9ABE286648142EFDDDA5F001B04E4596B0FA5CA345EB049D3815079C84A4CCED` | Identical JS glue in both staged folders |

- **PE identity proof (`B-X` vs `windows-ffi`):** Both DLLs are `10,045,440` B and differ in **exactly 1 byte** (`0x80`, low byte of COFF `TimeDateStamp`: `0x6b377928` vs `0x6b377997`). All **9/9 PE sections** (`.text` `707,584 B` `421001D17151A743`, `.rdata` `9,304,576 B` `863E7434CC205D54`, `.data` `11,264 B` `EA4D382F91508F13`, `.pdata` `16,384 B` `FBB7C213BE5E7D15`, `.fptable` `512 B` `076A27C79E5ACE2A`, `.tls` `512 B` `4C6474903705CB45`, `_RDATA` `512 B` `EF015C6C4C58CFB3`, `.rsrc` `512 B` `E9E257BF73986688`, `.reloc` `2,560 B` `7604D2028C9D8B72`) are bit-for-bit identical.
- **Absences, faults, invalidations:**
  - **2 reproducible pre-existing failures in `Stello.Ggs.Tests` (out-of-scope GGS/FlipSight UI client suite, unedited under `O-S-2027-01-01-01`; `R10T` did not run `Stello.Ggs.Tests`):**
    1. `FlipSightPagesTests.A_match_from_connecting_to_the_results` (`FlipSightPagesTests.cs:53`): `IOException` reading an active temp FlipSight log file (`used by another process`), reproducible isolated.
    2. `ViewModelTests.A_challenge_uses_the_current_settings_or_says_that_they_are_old` (`ViewModelTests.cs:287`): `Assert.Null(shown)` failed after `h.Connection.Close()` (actual non-null `ChallengeViewModel`), reproducible isolated.
    - Tracked for visibility at `CTL-01/reconcile` and `INT-05`; neither touches engine, search, FFI, Benchmark, Trainer, or WASM.
  - **1 contended parallel test timeout:** `Stello.Net.Tests.MainViewModelTests.MoveNow_SkipsTheDelay` (`TimeoutException` under 4-suite parallel run; `1/1 PASS` isolated in `323 ms`).
  - **8 expected skips:** `Egaroucid.Engine.Tests.StelloLibraryMatchTests` (optional legacy `v3.0` Rust DLL absent).
  - **WASM linear-memory note:** Re-calling `engine.init(evalBytes, 19)` in the same WASM instance grew linear memory by `~143 MiB` (`228 → 364 MiB` ST, `229 → 365 MiB` MT1); monitor if running multi-init captures in one process (`CTL-01/capture`).
  - **Not yet executed in `pin`:** full 630-row final-result capture (`capture`), synthetic comparator/journal fault rehearsal (`faults`), and `R06-PAR` / `R06-TIME` reconciliation (`reconcile`). `REF` is **not** yet exited.
  - **Temporary probe scripts:** Stored outside the repo tree under the conversation scratch directory (`pin_native_probe.py`, `pin_wasm_probe.mjs`); zero repo production/test/fixture edits.

### Costs, exposures and slots: before, reserved, used, remaining / last good tuple

| Limit / resource | Before | Reserved | Used (`CTL-01/pin`) | Remaining |
|---|---|---|---|---|
| `O-S-2027-01-01-01` wall time | `1 h 00 m` | `1 h 00 m` | `09 m 35 s` (`575.8 s`) | `50 m 25 s` (checkpoint closes here) |
| Temporary build scratch | `4.00 GiB` | `4.00 GiB` | `308.51 MiB` (`0.3013 GiB`, `323,496,097 B`)\* | `3.70 GiB` |
| Build passes per target | `1` each | `1` each | `1` (`clang-release`, `.NET`/`windows-ffi`, `wasm-st`, `wasm-mt`) | `0` |
| Paid learning spend / `L07-CAP` | `0` / full cap | `0` | `0` | `0` / 100% untouched |
| `Training data/` & protected panels | untouched | `0` | `0` reads, `0` exposures | untouched |

  \* Scratch breakdown: `Stello.Cpp/build/clang-release` `95.70 MiB`, `windows-ffi` `66.53 MiB`, `wasm-st` `63.98 MiB`, `wasm-mt` `64.07 MiB`, `wwwroot/engine` `9.10 MiB`, `wwwroot/engine-mt` `9.14 MiB`.
- **Last good tuple:** Unmodified clean tree `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5` + incumbent `A` `6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE` + compatible `B-X` `29031377858AACBFDD2C976F7A696133090D7967E183F7E9FFFE8BEB3BBAE68D` (pinned, pending `capture`/`faults`/`reconcile` for `REF`).

### Status / next missing checkpoint or eligible unit and prerequisites / owner stop

- **Status:** **`pin complete (partial checkpoint of CTL-01; REF not yet exited)`**
- **Next missing checkpoint:** `CTL-01 / capture` in a **fresh chat** (do **not** run in this chat).
- **Prerequisites & owner stop:** New bounded `O-S` grant authorizing isolated full-result capture and per-instance attestation tooling edits (closing the `eval=default`, `std-level`, trial-page, and evaluations-omission gaps) and full 6-path × 105-case capture (or one registered path per fresh chat per [CTL-01.md](../Prompts/Developing%20Stello%208.0/CTL-01.md)). Re-verify `bb5aa83`, `B-X`, `A`, and staged DLLs before resuming.
- **Stop:** Stopping at `CTL-01 / pin` handoff as instructed.


---

## CTL-01 / capture — Path 1 of 6 (Portable) | 2027-01-01 | HOST-S

### Unit@instance / checkpoint / run ID / parent entry and input IDs + digests

- **Unit / checkpoint / run ID:** `CTL-01` / `capture` (Path 1 of 6: `Portable`) / `CTL01-CAP-PORTABLE-20270101-01`
- **Start / end (UTC):** `2027-01-01T10:44:38Z` → `2027-01-01T10:49:49Z` (`05:11` wall, `311 s`)
- **Parent execution tree:** `main` at `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`; only untracked file on entry was [stello-8-development-findings.md](stello-8-development-findings.md) (`8079B947BE857F4F413E614E9B21746C7D293F705D0E710D0763B49D8183B618`), parent entry `CTL01-PIN-20270101-01` (`pin complete, REF not yet exited`).

| Pinned input / untouched artifact | Bytes | Full SHA-256 (verified before & after tooling rebuilds) |
|---|---:|---|
| **A** [stello-eval.bin](../Stello.Net/Book/stello-eval.bin) | `9,154,938` | `6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE` |
| **`B-X`** `Stello.Cpp/ref/stello_engine_bx_bb5aa83.dll` | `10,045,440` | `29031377858AACBFDD2C976F7A696133090D7967E183F7E9FFFE8BEB3BBAE68D` |
| `Stello.Cpp/build/clang-release/stello_engine.dll` | `10,045,440` | `29031377858AACBFDD2C976F7A696133090D7967E183F7E9FFFE8BEB3BBAE68D` |
| `Stello.Cpp/build/windows-ffi/stello_engine.dll` (+ `Stello.Benchmark` copy) | `10,045,440` | `533BA83A9A64CC6A1A021E7EEAE6889C052364D607C410C04E788EEA36E5764E` |
| `Stello.Net/Stello.Web/wwwroot/engine/stello_wasm_bg.wasm` | `9,534,031` | `F1B0AB84B7FA1AC1A1580DDD1A1696F669EB223EE6F0936767516D6099BE32CE` |
| `Stello.Net/Stello.Web/wwwroot/engine-mt/stello_wasm_bg.wasm` | `9,568,884` | `1ED3AF545EA5F5D93605EA0115351E509941B5F502329826A4AC9314B3C97A11` |
| [stello-v3-signatures.txt](../Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt) (CRLF) | `11,929` | `F493152737FFFCDCBFC248325727E716AF1101B59A232CDC9B9C7A4D2F3F2C97` |
| [midgame.txt](../Stello.Net/tools/Stello.Benchmark/Data/midgame.txt) | `7,775` | `9FF82B2C89A1EF7254282D9217EAF175CC26400AF13871BDF7A4CDFAA185ADB9` |
| [ffo-40-59.txt](../Stello.Net/tools/Stello.Benchmark/Data/ffo-40-59.txt) | `3,368` | `D1E060FC576C6B764165B8C7F5424E5DC2B6073BEDAD55ED660219900531099B` |

### Request and approvals / pin, host and active configuration / evidence and counterevidence

- **Owner approvals & scope:** `START-2027-01-01-01` (carried forward) + `O-S-2027-01-01-02` (isolated capture & per-instance attestation tooling/hooks + clean single rebuilds of modified tooling only + cold 1t `hb19` full 105-case capture for Path 1 `Portable` on `HOST-S`; preserve production search/eval/FFI/WASM core, `B-X`, `Stello.Ggs.Tests`, and existing fixtures; zero `Training data/` access, matches, multi-pass timing benchmarks, commits, or pushes).
- **Isolated tooling built & modified (unified `ctl01-capture-v1` schema for all 6 paths):**
  - **C++ CLI (`Portable`, `V3`, `V4`):** added [capture.hpp](../Stello.Cpp/src/cli/capture.hpp) and [capture.cpp](../Stello.Cpp/src/cli/capture.cpp) (self-contained RFC 6234 SHA-256, Windows `K32GetProcessMemoryInfo` / `CreateToolhelp32Snapshot` / `GetModuleFileNameW` per-instance attestation, explicit `file` vs `embedded` evaluator hashing, literal `--eval default` rejection, strict `--cpu portable|v3|v4` forcing before engine create, zero progress/probes inside timed pass); wired in [main.cpp](../Stello.Cpp/src/cli/main.cpp) and [CMakeLists.txt](../Stello.Cpp/CMakeLists.txt) (`stello-cpp` & `stello_tests_base` only — zero `stello_core*`, `stello_engine`, or `stello_wasm` changes); added NIST SHA-256 + fail-closed validation unit test in [search_tests.cpp](../Stello.Cpp/tests/search_tests.cpp).
  - **.NET Benchmark (`managed-ffi`, `bx-ffi`):** added [CaptureCommands.cs](../Stello.Net/tools/Stello.Benchmark/CaptureCommands.cs) (actual loaded DLL hash via `GetModuleHandleW`/`GetModuleFileNameW`, live-instance `UsesLargePages` / `StelloLibrary.LargePages` with zero `GetsLargePages` trial probe, `X86Base.CpuId` + `Avx512F.VL` hardware ISA attestation, explicit `file` vs `embedded` separation without hashing `Data/stello-eval.bin` for `embedded`, literal `--eval default` rejection); extended [StelloLibraryMatchPlayer.cs](../Stello.Net/tools/Stello.Benchmark/StelloLibraryMatchPlayer.cs) to bind `stello_engine_large_pages`, `stello_engine_set_ybwc`, `stello_signals_move_now`, pinned eval bytes, and `onlyMoves`; wired `capture` in [Program.cs](../Stello.Net/tools/Stello.Benchmark/Program.cs).
  - **WASM Node runner (`wasm-st`, `wasm-mt1`):** added [capture.mjs](../Stello.Cpp/tests/wasm/capture.mjs) (hashes `stello_wasm_bg.wasm` and `stello_wasm.js`, verifies `threaded()` and `idleThreads()`, spawns/terminates pool worker for `wasm-mt1`, attests `memory.buffer.byteLength` and `process.memoryUsage().rss` outside the timed `hrtime.bigint()` pass, rejects `--eval default`).
  - **Schema/attestation/complete-set verifier:** added [ctl01_capture_check.py](../Stello.Cpp/tests/ctl01_capture_check.py) (`validate`, `check-signatures`, `compare` with optional `--subset-right`, rejecting missing/extra/duplicate/zero-overlap keys, ineligible rows, trial probes, progress callbacks, ISA mismatch, and TT payload mismatch).
- **Rebuilt tooling binaries (single clean rebuild per touched target; zero changes to core/DLL/WASM/fixtures):**
  - `Stello.Cpp/build/clang-release/stello-cpp.exe`: `10,758,656 B`, `6119924A1D3C799E3CAF1418B8F9681438258F9803BAF067F7122094692D842F`
  - `Stello.Cpp/build/clang-release/stello_tests.exe`: `11,563,008 B`, `3F0CA0CD9C3876FA19F39B02B5E1E92F261A1B1357382FC420AEBF724E619877`
  - `Stello.Net/tools/Stello.Benchmark/bin/Release/net10.0/Stello.Benchmark.dll`: `303,104 B`, `7A708527524530193303B8FA867147ACFDBD8B311428100C3FF2716EA5155296`
  - `Stello.Net/tools/Stello.Benchmark/bin/Release/net10.0/Stello.Benchmark.exe`: `162,816 B`, `A4DDE84907BC1B1CBF6A06DCEDA825FA0994149CF2CF4D6234C21FA3B5046228`
- **Git diff summary (only approved isolated tooling files + this findings file):**
  - Modified (`5 files, +127/-4`): `Stello.Cpp/CMakeLists.txt`, `Stello.Cpp/src/cli/main.cpp`, `Stello.Cpp/tests/search_tests.cpp`, `Stello.Net/tools/Stello.Benchmark/Program.cs`, `Stello.Net/tools/Stello.Benchmark/StelloLibraryMatchPlayer.cs`.
  - Untracked new tooling (`5`): `Stello.Cpp/src/cli/capture.hpp`, `Stello.Cpp/src/cli/capture.cpp`, `Stello.Cpp/tests/ctl01_capture_check.py`, `Stello.Cpp/tests/wasm/capture.mjs`, `Stello.Net/tools/Stello.Benchmark/CaptureCommands.cs`.
  - Preserved untouched: `Stello.Cpp/src/{core,eval,endgame,search,ffi,wasm}`, `Stello.Net/Stello.Engine`, `Stello.Net/Stello.Web`, `Stello.Net/Stello.Ggs.Tests`, all `ref/` and `build/windows-ffi` / `wwwroot/engine*` binaries, and all fixtures.

### Registered coverage, method, tolerances, failure rules / actual tests and denominators

- **6-path matrix status (Path 1 captured; Paths 2–6 pending for subsequent fresh chats):**

| # | Path | Full 105-case capture status | Tooling smoke (`g01e48 depth=4`, all 7 fields) |
|---|---|---|---|
| 1 | **`Portable`** | **CAPTURED (`105/105`, exact match)** | `PASS` (`794 N, 599 E, c4 -12 Heuristic d=4`) |
| 2 | `V3` | `pending` | Covered by `stello-cpp capture` (not captured here) |
| 3 | `V4` | `pending` | Covered by `stello-cpp capture` (not captured here) |
| 4 | `Managed FFI` | `pending` | `PASS` (`managed-ffi` + `bx-ffi` exact 1/1 match across 7 fields) |
| 5 | `WASM ST` | `pending` | `PASS` (`wasm-st` exact 1/1 match across 7 fields) |
| 6 | `WASM MT1` | `pending` | `PASS` (`wasm-mt1` exact 1/1 match across 7 fields) |

- **Regression & build checks:**
  - `cmake --build Stello.Cpp/build/clang-release --target stello-cpp stello_tests`: **PASS** (`0` warnings, `0` errors; `stello_engine.dll` not rebuilt).
  - `ctest --test-dir Stello.Cpp/build/clang-release --output-on-failure`: **5/5 PASS** (`60.71 s`: `stello_tests` `39.50 s` incl. `ctl01_capture_sha256_and_validation`, `stello_cli_version` `0.01 s`, `stello_cli_microbench` `0.29 s`, `stello_isa_checker` `0.09 s`, `stello_isa_containment` `20.81 s`).
  - `dotnet build Stello.Net/tools/Stello.Benchmark/Stello.Benchmark.csproj -c Release -warnaserror --no-dependencies`: **PASS** (`0` warnings, `0` errors; `Stello.Engine` and `windows-ffi/stello_engine.dll` untouched).
  - `dotnet test Stello.Net/Stello.Engine.Tests/Stello.Engine.Tests.csproj -c Release --no-build`: **593/593 PASS** (`12 s`).
  - `node --test Stello.Cpp/tests/wasm/engine.test.mjs Stello.Cpp/tests/wasm/engine-mt.test.mjs`: **20/20 PASS** (`3.18 s`).
  - Fail-closed `--eval default` rejection: **3/3 PASS** (`stello-cpp`, `Stello.Benchmark`, `capture.mjs` all rejected with non-zero exit code).

- **Path 1 (`Portable`) primary 105-case cold 1t `hb19` capture (`portable_r06par_fileA_cold_1t_hb19.json`):**
  - Canonical config: `path=portable;eval=file:6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE;hb=19;t=1;sel=on;mpc=100;ybwc=on;state=cold` (`progress_callbacks=false`, `probes_during_pass=false`).
  - Pass window (UTC): `2027-01-01T10:49:19Z` → `2027-01-01T10:49:22Z`.
  - Complete-set & signature check: **`105/105` completed, `105/105` eligible for parity, `105/105` exact match** against `stello-v3-signatures.txt` (`0` missing, `0` extra, `0` duplicates, `0` mismatches).
  - Totals & separate outer pass timing: `outer_elapsed_ms = 2,188.9505 ms` (`2,188,950,500 ns`), `sum_case_outer_elapsed_ns = 2,188,764,400 ns`, `sum_engine_elapsed_ns = 2,188,747,900 ns`, `total_nodes = 92,929,021`, `total_evaluations = 25,737,554`.
  - Breakdown: `mid100` (`100` cases) `2,810,549` nodes, `2,004,818` evaluations, `215.9375 ms` outer (`215.9224 ms` engine); `ffo5` (`5` cases) `90,118,472` nodes, `23,732,736` evaluations, `1,972.8269 ms` outer (`1,972.8255 ms` engine):
    - `#40`: `a2 +38 Exact d=20 9,256,898 N 2,880,240 E 153.539 ms`
    - `#41`: `h4 0 Exact d=22 11,128,544 N 3,145,856 E 230.190 ms`
    - `#42`: `g2 +6 Exact d=22 22,200,429 N 6,702,272 E 366.016 ms`
    - `#43`: `g3 -12 Exact d=23 39,622,524 N 8,698,944 E 1,016.421 ms`
    - `#44`: `d2 -14 Exact d=23 7,910,077 N 2,305,424 E 206.661 ms`

- **Per-instance attestation (live instances; `large_pages_trial_probe_used = false` on all runs):**

| Run / path | `requested → effective ISA` | `thr / pool` | TT payload (`hb19`) | Large pages (`create/pass`) | OS threads (`before→create→pass`) | `PrivateUsage` / RSS bytes (`before→create→pass`) | WASM linear mem (`before→init→pass`) |
|---|---|---:|---:|---:|---|---|---|
| `portable` (105-case) | `portable → portable` | `1 / 0` | `33,554,432 B` | `true / true` | `3 → 3 → 3` | `87,982,080 → 121,536,512 → 121,573,376` | `null` |
| `portable` (smoke d4) | `portable → portable` | `1 / 0` | `33,554,432 B` | `true / true` | `3 → 3 → 3` | `87,719,936 → 121,331,712 → 121,331,712` | `null` |
| `managed-ffi` (smoke d4) | `auto → v4` (`cpuid_hardware_auto_abi3`) | `1 / 0` | `33,554,432 B` | `true / true` | `9 → 9 → 9` | `154,378,240 → 273,723,392 → 273,723,392` | `null` |
| `bx-ffi` (smoke d4) | `auto → v4` (`cpuid_hardware_auto_abi3`) | `1 / 0` | `33,554,432 B` | `true / true` | `9 → 9 → 9` | `154,279,936 → 273,735,680 → 274,141,184` | `null` |
| `wasm-st` (smoke d4) | `wasm-simd128 → wasm-simd128` | `1 / 0` | `33,554,432 B` | `false / false` | `null` | `88,281,088 → 300,728,320 → 300,957,696` | `16,777,216 → 247,922,688 → 247,922,688` |
| `wasm-mt1` (smoke d4) | `wasm-simd128 → wasm-simd128` | `1 / 1` | `33,554,432 B` | `false / false` | `null` | `105,349,120 → 316,739,584 → 317,018,112` | `33,554,432 → 248,971,264 → 248,971,264` |

- **Additional Path 1 (`Portable`) verification subsets:**
  - **File-A vs Embedded-A (`6` cases: `g01e48/g01e36/g10e30/g20e26 d10` + FFO `#40/#41 solve`):** embedded SHA-256 matched `6840E3C0...` directly; **`6/6` exact match across all 7 fields** `(id, move, score, kind, depth, nodes, evaluations)`.
  - **Selective-off (`5` cases, explicit file A):** `5/5` eligible, `13,094,432 N / 4,206,919 E`; FFO `#40` exact `a2 +38 Exact d=20` (`12,721,400 N / 3,956,668 E`).
  - **Cold vs retained TT reuse (`3` cases):** `cold` repeated `g01e48` at `26,002 N` both times and searched child `h5` at `21,729 N` (total `73,733 N`); `retained` reused TT (`26,002 → 301 → 228 N`, total `26,531 N`, identical moves/scores `c4 -81`, `h5 +81`).
  - **Boundary & interrupted exclusion (`8` cases, `5` eligible / `3` excluded):** `pass_only` (`completed`, `eligible=true`, `pass 0 None`), `gameover_double_pass` (`completed`, `eligible=true`, `pass 0 None`), `forced_single_d10` (`completed`, `eligible=true`, `h1 0 None`), `forced_single_solve` (`completed`, `eligible=true`, `h1 -48 Exact d=1 4 N 2 E`), `restricted_legal_c4` (`completed`, `eligible=true`, `c4 -25 Heuristic d=6 1462 N 1129 E`), `restricted_empty_err` (`error_no_legal_only_move`, `eligible=false`), `interrupted_move_now` (`interrupted_move_now`, `eligible=false`, `b4 1443 Heuristic d=4 1024 N 808 E`), `cancelled_immediate` (`cancelled`, `eligible=false`).

### Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations

- **Immutable run folder (git-ignored):** `Stello.Cpp/out/ctl01-capture/CTL01-CAP-PORTABLE-20270101-01/` (`120,089 B` total incl. `manifest.json`).
- **Manifest:** `manifest.json` (`3,351 B`), SHA-256 `2FB92B90C312A90E5CD26FB00D0F8E950FB6D68864573A1B983788A0DA5B9B5D`.

| Artifact (relative to run folder) | Bytes | Full SHA-256 |
|---|---:|---|
| `portable_r06par_fileA_cold_1t_hb19.json` | `65,595` | `05825284889DB4EB346209C7DEAA0E34B6116A327C16A87ED3545D81C17F7DBD` |
| `portable_subset_embeddedA_cold_1t_hb19.json` | `6,508` | `DAA7B29FA7EFAEF0F311AB4DAFE23CD1FA6D867B5D493A54D0DBE339B28D869D` |
| `portable_subset_seloff_fileA_cold_1t_hb19.json` | `5,954` | `ED38375684D677AF59E0BF3BAB7C51D4F7C0DDEFB6BA04058E98E47C93D18143` |
| `portable_subset_cold_1t_hb19.json` | `4,793` | `FF2993CDB5BA74C874BDC5AC219A070258AA17813BE74C94FB32560682DF7D36` |
| `portable_subset_retained_1t_hb19.json` | `4,795` | `EAC3BDDD726FA11A3721EFD46BC474F725A023C353EE4608E309C17E05B66C2E` |
| `portable_boundary_fileA_cold_1t_hb19.json` | `7,748` | `B853F7507524F202B659B78AFBE0F3B13FBA6A8C5C9ECC00B289940C554E3865` |
| `smoke_portable_d4.json` | `3,520` | `D7DD441FF94FF953C009C177F65C01C9E87977EAAC908F729CAC9E380CA37323` |
| `smoke_managed_ffi_d4.json` | `3,871` | `378D22F73A133B7399A629E3DC689EF45D16727B75B3F7390F32AAE5D6758605` |
| `smoke_bx_ffi_d4.json` | `3,810` | `C7286318D50222639AAB193A7A81C4958A1476F0027B855A6363FEB15B518D8E` |
| `smoke_wasm_st_d4.json` | `3,733` | `3AB9CEF630E5CA932DE5FCCF1F619F5EA1D602ED37AC80C6A0A42E1685CEAA69` |
| `smoke_wasm_mt1_d4.json` | `3,745` | `F60E867641EC70DBFDE2E2FE9C748BB725B46AF82C304EC7B2E3BA90FE0F1668` |
| `inputs/boundary_cases.tsv` | `961` | `1B09C6DD8872F6A5BD86328C6719C4D58B6C5AB6E79DD3A33D3ACD5BBA3DFCF1` |
| `inputs/embedded_vs_file_subset.tsv` | `631` | `0DC95CA27ED702A4CA22682D0A70C0AA02297C9E26FB4732A49EBF92FC13DDA2` |
| `inputs/retained_subset.tsv` | `381` | `63545650F78975A1857213E23ECE09DE698B867A903EE2034DE1B90A083E687D` |
| `inputs/selective_off_subset.tsv` | `538` | `172770A68EEC214946BA19C81CF6F195B4A511CA499A16C9492966B66B40C66B` |
| `inputs/smoke_1case.tsv` | `155` | `849A82E52C91F73AAC0F1D467B36BFC1E683C638ECE51A1E8786CAD243F7B6D1` |

- **Absences, faults, invalidations:**
  - Paths 2–6 (`V3`, `V4`, `Managed FFI`, `WASM ST`, `WASM MT1`) full 105-case captures are intentionally **not run** in this chat (only 1-case `depth=4` driver smoke checks executed).
  - ABI 3 (`stello_engine.dll`) does not export an effective-dispatch-tier getter; `managed-ffi` / `bx-ffi` attest `requested_isa = "auto"` and `effective_isa = "v4"` from CPUID hardware flags (`cpuid_hardware_auto_abi3`), and do not expose `embedded` eval bytes (`eval_sha256: null`, `eval_identity_note: "embedded_in_attested_binary"`).
  - WASM protocol does not support `only_moves` masks (custom TSV rejects non-empty masks loudly rather than ignoring them).
  - `Stello.Ggs.Tests` (2 pre-existing failures recorded in `CTL01-PIN-20270101-01`) was not edited or rerun.
  - `CTL-01 / faults` and `CTL-01 / reconcile` remain pending; `REF` is **not** yet exited.
  - Helper scripts created outside the repo in conversation scratch (`build_cpp_tooling.cmd`, `make_ctl01_inputs.py`, `summarize_and_manifest.py`).

### Costs, exposures and slots: before, reserved, used, remaining / last good tuple

| Limit / resource | Before | Reserved | Used (`O-S-2027-01-01-02`) | Remaining |
|---|---|---|---|---|
| `O-S-2027-01-01-02` wall time | `1 h 00 m` | `1 h 00 m` | `05 m 11 s` (`311 s`) | `54 m 49 s` (checkpoint closes here) |
| Additional scratch | `2.00 GiB` | `2.00 GiB` | `0.115 MiB` (`120,089 B` run folder) | `~2.00 GiB` |
| Clean rebuilds per touched tooling target | `1` each | `1` each | `1` (`stello-cpp`, `stello_tests`, `Stello.Benchmark`) | `0` |
| Full 105-case cold pass (`Portable`) | `1` | `1` | `1` | `0` |
| Paid learning spend / `L07-CAP` | `0` / full cap | `0` | `0` | `0` / 100% untouched |
| `Training data/` & protected panels | untouched | `0` | `0` reads, `0` exposures | untouched |

- **Last good tuple:** Clean tracked core at `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5` + approved isolated capture tooling (verified by `5/5` CTest, `593/593` `Stello.Engine.Tests`, `20/20` Node WASM, all-driver smokes) + incumbent `A` `6840E3C0...` + compatible `B-X` `29031377...` + Path 1 (`Portable`) `105/105` capture `05825284...`.

### Status / next missing checkpoint or eligible unit and prerequisites / owner stop

- **Status:** **`capture (Path 1 of 6: Portable) complete; Paths 2–6 pending; REF not yet exited`**
- **Next missing checkpoint:** `CTL-01 / capture — Path 2 of 6 (V3)` in a **fresh chat** (followed by `V4`, `Managed FFI`, `WASM ST`, `WASM MT1`, then `faults` and `reconcile`).
- **Prerequisites & owner stop:** Separate `O-S` request authorizing Path 2 (`V3`) cold 1t `hb19` 105-case capture using the now-verified `stello-cpp capture --cpu v3` tooling (and saving immutable artifacts under a new git-ignored run folder). Re-verify `bb5aa83`, `A`, `B-X`, `stello-cpp.exe`, and fixture digests before running.
- **Stop:** Stopping at `CTL-01 / capture (Portable)` handoff as instructed.



---

## CTL-01 / capture — Path 2 of 6 (V3) | 2027-01-01 | HOST-S

### Unit@instance / checkpoint / run ID / parent entry and input IDs + digests

- **Unit / checkpoint / run ID:** `CTL-01` / `capture` (Path 2 of 6: `V3`) / `CTL01-CAP-V3-20270101-01`
- **Start / end (UTC):** `2027-01-01T10:56:29Z` → `2027-01-01T10:57:13Z` (`00:44` wall through manifest write)
- **Parent execution tree:** `main` at `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5` plus **only** the approved isolated capture tooling from `O-S-2027-01-01-02` (`5` modified files `+127/-4`: `Stello.Cpp/CMakeLists.txt`, `Stello.Cpp/src/cli/main.cpp`, `Stello.Cpp/tests/search_tests.cpp`, `Stello.Net/tools/Stello.Benchmark/Program.cs`, `Stello.Net/tools/Stello.Benchmark/StelloLibraryMatchPlayer.cs`; `5` untracked tooling files: `Stello.Cpp/src/cli/capture.hpp`, `Stello.Cpp/src/cli/capture.cpp`, `Stello.Cpp/tests/ctl01_capture_check.py`, `Stello.Cpp/tests/wasm/capture.mjs`, `Stello.Net/tools/Stello.Benchmark/CaptureCommands.cs`; plus this findings file).
- **Parent record & prior entries:** [stello-8-development-findings.md](stello-8-development-findings.md) on entry: `41,457 B`, SHA-256 `04D9162556322B2516A586814AEBCD79E83B5924A4378DA23E9E5657B7A1785F`; parent entries `CTL01-PIN-20270101-01` (`pin complete`) and `CTL01-CAP-PORTABLE-20270101-01` (`Path 1 Portable captured 105/105; Paths 2–6 pending; REF not yet exited`).

| Pinned input / untouched binary / reused artifact | Bytes | Full SHA-256 (verified unchanged on entry) |
|---|---:|---|
| Verified capture CLI `Stello.Cpp/build/clang-release/stello-cpp.exe` | `10,758,656` | `6119924A1D3C799E3CAF1418B8F9681438258F9803BAF067F7122094692D842F` |
| **A** [stello-eval.bin](../Stello.Net/Book/stello-eval.bin) | `9,154,938` | `6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE` |
| **`B-X`** `Stello.Cpp/ref/stello_engine_bx_bb5aa83.dll` | `10,045,440` | `29031377858AACBFDD2C976F7A696133090D7967E183F7E9FFFE8BEB3BBAE68D` |
| `Stello.Cpp/build/clang-release/stello_engine.dll` | `10,045,440` | `29031377858AACBFDD2C976F7A696133090D7967E183F7E9FFFE8BEB3BBAE68D` |
| `Stello.Cpp/build/windows-ffi/stello_engine.dll` | `10,045,440` | `533BA83A9A64CC6A1A021E7EEAE6889C052364D607C410C04E788EEA36E5764E` |
| `Stello.Net/Stello.Web/wwwroot/engine/stello_wasm_bg.wasm` | `9,534,031` | `F1B0AB84B7FA1AC1A1580DDD1A1696F669EB223EE6F0936767516D6099BE32CE` |
| `Stello.Net/Stello.Web/wwwroot/engine-mt/stello_wasm_bg.wasm` | `9,568,884` | `1ED3AF545EA5F5D93605EA0115351E509941B5F502329826A4AC9314B3C97A11` |
| [stello-v3-signatures.txt](../Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt) (CRLF) | `11,929` | `F493152737FFFCDCBFC248325727E716AF1101B59A232CDC9B9C7A4D2F3F2C97` |
| [midgame.txt](../Stello.Net/tools/Stello.Benchmark/Data/midgame.txt) | `7,775` | `9FF82B2C89A1EF7254282D9217EAF175CC26400AF13871BDF7A4CDFAA185ADB9` |
| [ffo-40-59.txt](../Stello.Net/tools/Stello.Benchmark/Data/ffo-40-59.txt) | `3,368` | `D1E060FC576C6B764165B8C7F5424E5DC2B6073BEDAD55ED660219900531099B` |
| Path 1 `portable_r06par_fileA_cold_1t_hb19.json` | `65,595` | `05825284889DB4EB346209C7DEAA0E34B6116A327C16A87ED3545D81C17F7DBD` |
| Path 1 `portable_subset_embeddedA_cold_1t_hb19.json` | `6,508` | `DAA7B29FA7EFAEF0F311AB4DAFE23CD1FA6D867B5D493A54D0DBE339B28D869D` |
| Path 1 `portable_subset_seloff_fileA_cold_1t_hb19.json` | `5,954` | `ED38375684D677AF59E0BF3BAB7C51D4F7C0DDEFB6BA04058E98E47C93D18143` |
| Path 1 `portable_subset_cold_1t_hb19.json` | `4,793` | `FF2993CDB5BA74C874BDC5AC219A070258AA17813BE74C94FB32560682DF7D36` |
| Path 1 `portable_subset_retained_1t_hb19.json` | `4,795` | `EAC3BDDD726FA11A3721EFD46BC474F725A023C353EE4608E309C17E05B66C2E` |
| Path 1 `portable_boundary_fileA_cold_1t_hb19.json` | `7,748` | `B853F7507524F202B659B78AFBE0F3B13FBA6A8C5C9ECC00B289940C554E3865` |
| Reused `inputs/embedded_vs_file_subset.tsv` | `631` | `0DC95CA27ED702A4CA22682D0A70C0AA02297C9E26FB4732A49EBF92FC13DDA2` |
| Reused `inputs/selective_off_subset.tsv` | `538` | `172770A68EEC214946BA19C81CF6F195B4A511CA499A16C9492966B66B40C66B` |
| Reused `inputs/retained_subset.tsv` | `381` | `63545650F78975A1857213E23ECE09DE698B867A903EE2034DE1B90A083E687D` |
| Reused `inputs/boundary_cases.tsv` | `961` | `1B09C6DD8872F6A5BD86328C6719C4D58B6C5AB6E79DD3A33D3ACD5BBA3DFCF1` |

### Request and approvals / pin, host and active configuration / evidence and counterevidence

- **Owner approvals & scope:** `START-2027-01-01-01` (carried forward) + `O-S-2027-01-01-03` (read-only verification + cold 1t `hb19` full 105-case capture for Path 2 `V3` on `HOST-S` using the already-built `stello-cpp.exe` + compact file-A vs embedded-A, selective-off, cold vs retained, and boundary/interrupted checks on `V3` + cross-path 7-field comparison against Path 1 `Portable`; zero code edits, zero rebuilds, zero `Stello.Ggs.Tests` runs/edits, zero `Training data/` access, zero matches, zero multi-pass timing benchmarks, zero commits or pushes).
- **Host & active configuration:** `HOST-S` (`AMD Ryzen 7 7800X3D`, Windows 11, `logical_processors = 16`); `stello-cpp capture --cpu v3` (`engine_version = 7.0.0`, `engine_version_code = 70000`, `abi_version = 3`). Zero rebuilds or source/tooling/test/fixture edits executed.

### Registered coverage, method, tolerances, failure rules / actual tests and denominators

- **6-path matrix status (Paths 1–2 captured; Paths 3–6 pending for subsequent fresh chats):**

| # | Path | Full 105-case capture status | Parity / signature result |
|---|---|---|---|
| 1 | `Portable` | `captured` (`CTL01-CAP-PORTABLE-20270101-01`) | `105/105` exact match vs `stello-v3-signatures.txt` |
| 2 | **`V3`** | **CAPTURED (`CTL01-CAP-V3-20270101-01`)** | **`105/105` exact match vs signatures AND `105/105` exact 7-field match vs `Portable`** |
| 3 | `V4` | `pending` | — |
| 4 | `Managed FFI` | `pending` | — |
| 5 | `WASM ST` | `pending` | — |
| 6 | `WASM MT1` | `pending` | — |

- **Path 2 (`V3`) primary 105-case cold 1t `hb19` capture (`v3_r06par_fileA_cold_1t_hb19.json`):**
  - Canonical config: `path=v3;eval=file:6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE;hb=19;t=1;sel=on;mpc=100;ybwc=on;state=cold` (`eval_mode = "file"`, `progress_callbacks = false`, `probes_during_pass = false`).
  - Pass window (UTC): `2027-01-01T10:56:38Z` → `2027-01-01T10:56:39Z`.
  - Verification checks (`ctl01_capture_check.py`):
    - `validate`: **PASS** (`rows=105`, `eligible=105`, `requested_isa=v3`, `effective_isa=v3`, `isa_match=true`, `avx2_bmi2=true`, `avx512_v4=false`, `fast_pext=true`, `sse42=true`, `gfni=true`, `effective_threads=1`, `pool_workers_spawned=0`, `tt_payload_bytes=33554432`, `large_pages=true/true`, `large_pages_trial_probe_used=false`, `probes_during_pass=false`, `progress_callbacks=false`).
    - `check-signatures`: **PASS** (`105/105` exact match vs `stello-v3-signatures.txt`).
    - `compare` (complete-set vs Path 1 `Portable`): **PASS** (`105/105` exact match across all 7 fields `['id', 'move', 'score', 'kind', 'depth', 'nodes', 'evaluations']`).
  - Totals & separate outer pass timing (single cold pass only — **not** a multi-pass `R06-TIME` claim): `outer_elapsed_ms = 1,442.7335 ms` (`1,442,733,500 ns`), `sum_case_outer_elapsed_ns = 1,442,529,900 ns`, `sum_engine_elapsed_ns = 1,442,512,400 ns`, `total_nodes = 92,929,021`, `total_evaluations = 25,737,554`.
  - Breakdown: `mid100` (`100` cases) `2,810,549` nodes, `2,004,818` evaluations, `144.7180 ms` outer (`144.7045 ms` engine); `ffo5` (`5` cases) `90,118,472` nodes, `23,732,736` evaluations, `1,297.8119 ms` outer (`1,297.8079 ms` engine):
    - `#40`: `a2 +38 Exact d=20 9,256,898 N 2,880,240 E 103.6675 ms`
    - `#41`: `h4 +0 Exact d=22 11,128,544 N 3,145,856 E 148.9451 ms`
    - `#42`: `g2 +6 Exact d=22 22,200,429 N 6,702,272 E 249.8524 ms`
    - `#43`: `g3 -12 Exact d=23 39,622,524 N 8,698,944 E 662.8873 ms`
    - `#44`: `d2 -14 Exact d=23 7,910,077 N 2,305,424 E 132.4596 ms`

- **Per-instance attestation across all Path 2 (`V3`) runs (`large_pages_trial_probe_used = false`, `isa_attestation_source = stello::search::dispatch_tier`, `tt_payload_bytes = 33,554,432 B` on all 6 runs):**

| Run (`V3`) | `rows / elig` | `requested → effective ISA` (`avx2/avx512`) | `lp (create/pass)` | `OS thr` | `PrivateUsage` bytes (`before→create→pass`) | `nodes / evals` | `outer_ms` |
|---|---:|---|---:|---|---|---:|---:|
| `r06par` file-A cold | `105 / 105` | `v3 → v3` (`true/false`) | `true / true` | `3→3→3` | `87,998,464 → 121,552,896 → 121,589,760` | `92,929,021 / 25,737,554` | `1,442.7335` |
| `embeddedA` cold | `6 / 6` | `v3 → v3` (`true/false`) | `true / true` | `3→3→3` | `962,560* → 121,352,192 → 121,384,960` | `20,476,986 / 6,092,205` | `257.5492` |
| `seloff` file-A cold | `5 / 5` | `v3 → v3` (`true/false`) | `true / true` | `3→3→3` | `88,010,752 → 121,565,184 → 121,585,664` | `13,094,432 / 4,206,919` | `151.5712` |
| `cold` check file-A | `3 / 3` | `v3 → v3` (`true/false`) | `true / true` | `3→3→3` | `87,093,248 → 121,335,808 → 121,372,672` | `73,733 / 55,989` | `3.4733` |
| `retained` check file-A | `3 / 3` | `v3 → v3` (`true/false`) | `true / true` | `3→3→3` | `87,080,960 → 121,323,520 → 121,360,384` | `26,531 / 19,891` | `1.7096` |
| `boundary` file-A cold | `8 / 5` | `v3 → v3` (`true/false`) | `true / true` | `3→3→3` | `88,047,616 → 121,602,048 → 121,610,240` | `2,490 / 1,939` | `0.3761` |

  \* In `--eval-mode embedded`, embedded weights are decoded inside `SearchEngine` construction (after `private_bytes_before_create`), whereas `--eval-mode file` decodes `stello-eval.bin` before construction.

- **Compact verification subsets & cross-path comparison vs Path 1 `Portable`:**
  - **File-A vs Embedded-A (`6` cases):** embedded SHA-256 matched `6840E3C0...` directly; `V3 file-A` vs `V3 embedded-A` **`6/6` exact 7-field match** (`--subset-right`); `Portable embedded-A` vs `V3 embedded-A` **`6/6` exact 7-field match**.
  - **Selective-off (`5` cases, explicit file A):** `5/5` eligible, `13,094,432 N / 4,206,919 E`; FFO `#40` `a2 +38 Exact d=20` (`12,721,400 N / 3,956,668 E`); `Portable seloff` vs `V3 seloff` **`5/5` exact 7-field match**.
  - **Cold vs Retained (`3` cases):** `cold` searched `g01e48` at `26,002 N` twice and child `h5` at `21,729 N` (total `73,733 N`); `retained` reused TT (`26,002 → 301 → 228 N`, total `26,531 N`, identical moves/scores `c4 -81`, `h5 +81`); `Portable` vs `V3` **`3/3` exact 7-field match** on both `cold` and `retained`.
  - **Boundary & interrupted exclusion (`8` cases, `5` eligible / `3` excluded):** `5/5` eligible (`pass_only`, `gameover_double_pass`, `forced_single_d10`, `forced_single_solve`, `restricted_legal_c4`) matched `Portable` across all fields; `3/3` excluded (`restricted_empty_err` `error_no_legal_only_move`, `interrupted_move_now` `interrupted_move_now`, `cancelled_immediate` `cancelled`) confirmed `eligible_for_parity = false` and matched `Portable` identically (`all_8_exact_match = true`).

### Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations

- **Immutable run folder (git-ignored):** `Stello.Cpp/out/ctl01-capture/CTL01-CAP-V3-20270101-01/` (`94,319 B` artifacts, `96,739 B` total incl. `manifest.json`).
- **Manifest:** `manifest.json` (`2,420 B`), SHA-256 `FBFA0A32F02CD05F668FF8BAB165D4E1B31BF945D888EBA5F80DD80BBE0D4BEF`.

| Artifact (relative to run folder) | Bytes | Full SHA-256 |
|---|---:|---|
| `v3_r06par_fileA_cold_1t_hb19.json` | `64,881` | `B5B4E0677777FFCA854807BB5612CA76656643FBEF58610EE063882119EF8650` |
| `v3_subset_embeddedA_cold_1t_hb19.json` | `6,432` | `0E0E716C4D16C7E042325002139F2633F1D2D0124099E72C0286926F40635DC8` |
| `v3_subset_seloff_fileA_cold_1t_hb19.json` | `5,882` | `1BD09ECC5C744B8A7A328BA241C4D77710258BD0102880132B6FB5387584158D` |
| `v3_subset_cold_1t_hb19.json` | `4,731` | `D0277DBEAD8FD00D7B85FE277D3D0DC2D52C13C8E0D08B0053A36B08DE6F46DB` |
| `v3_subset_retained_1t_hb19.json` | `4,737` | `1DCF6CBE872F0966D5F38237398DC0998A4210961AEA58A11603A04F6EACE7FC` |
| `v3_boundary_fileA_cold_1t_hb19.json` | `7,656` | `876578365387393275D56187F265FE60FA4B205F323444B4CDA639ABA38014F3` |

- **Absences, faults, invalidations:**
  - Paths 3–6 (`V4`, `Managed FFI`, `WASM ST`, `WASM MT1`) full 105-case captures remain pending (`not run` in this chat).
  - `CTL-01 / faults` and `CTL-01 / reconcile` remain pending; `REF` is **not** yet exited.
  - Zero new faults, mismatches, or invalidations encountered; pre-existing `Stello.Ggs.Tests` failures noted in `CTL01-PIN-20270101-01` were untouched and not rerun.

### Costs, exposures and slots: before, reserved, used, remaining / last good tuple

| Limit / resource | Before | Reserved | Used (`O-S-2027-01-01-03`) | Remaining |
|---|---|---|---|---|
| `O-S-2027-01-01-03` wall time | `30 m 00 s` | `30 m 00 s` | `~00 m 44 s` | `~29 m 16 s` (checkpoint closes here) |
| Additional scratch | `512 MiB` | `512 MiB` | `0.092 MiB` (`96,739 B` run folder) | `~511.91 MiB` |
| Rebuilds | `0` | `0` | `0` | `0` |
| Full 105-case cold pass (`V3`) | `1` | `1` | `1` | `0` |
| Paid learning spend / `L07-CAP` | `0` / full cap | `0` | `0` | `0` / 100% untouched |
| `Training data/` & protected panels | untouched | `0` | `0` reads, `0` exposures | untouched |

- **Last good tuple:** Clean tracked core at `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5` + approved isolated capture tooling (`O-S-2027-01-01-02`) + incumbent `A` `6840E3C0...` + compatible `B-X` `29031377...` + Path 1 (`Portable`) `105/105` (`05825284...`) + Path 2 (`V3`) `105/105` (`B5B4E067...`).

### Status / next missing checkpoint or eligible unit and prerequisites / owner stop

- **Status:** **`capture (Path 2 of 6: V3) complete; Paths 3–6 pending; REF not yet exited`**
- **Next missing checkpoint:** `CTL-01 / capture — Path 3 of 6 (V4)` in a **fresh chat** (followed by `Managed FFI`, `WASM ST`, `WASM MT1`, then `faults` and `reconcile`).
- **Prerequisites & owner stop:** Separate `O-S` request authorizing Path 3 (`V4`) cold 1t `hb19` 105-case capture using `stello-cpp.exe capture --cpu v4`. Re-verify `bb5aa83`, `A`, `B-X`, `stello-cpp.exe`, and prior capture digests before running.
- **Stop:** Stopping at `CTL-01 / capture (V3)` handoff as instructed.




---

## CTL-01 / capture — Path 3 of 6 (V4) | 2027-01-01 | HOST-S

### Unit@instance / checkpoint / run ID / parent entry and input IDs + digests

- **Unit / checkpoint / run ID:** `CTL-01` / `capture` (Path 3 of 6: `V4`) / `CTL01-CAP-V4-20270101-01`
- **Start / end (UTC):** `2027-01-01T11:32:07Z` → `2027-01-01T11:32:44Z` (`00:37` wall through manifest write)
- **Parent execution tree:** `main` at `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5` plus **only** the approved isolated capture tooling from `O-S-2027-01-01-02` (`5` modified files: `Stello.Cpp/CMakeLists.txt`, `Stello.Cpp/src/cli/main.cpp`, `Stello.Cpp/tests/search_tests.cpp`, `Stello.Net/tools/Stello.Benchmark/Program.cs`, `Stello.Net/tools/Stello.Benchmark/StelloLibraryMatchPlayer.cs`; `5` untracked tooling files: `Stello.Cpp/src/cli/capture.hpp`, `Stello.Cpp/src/cli/capture.cpp`, `Stello.Cpp/tests/ctl01_capture_check.py`, `Stello.Cpp/tests/wasm/capture.mjs`, `Stello.Net/tools/Stello.Benchmark/CaptureCommands.cs`; plus this findings file).
- **Parent record & prior entries:** [stello-8-development-findings.md](stello-8-development-findings.md) on entry: `55,779 B`, SHA-256 `2C9D05FC5925951B22568693603C991C13D2E816A4A511842F273F69CC09D967`; parent entries `CTL01-PIN-20270101-01` (`pin complete`), `CTL01-CAP-PORTABLE-20270101-01` (`Path 1 Portable captured 105/105`), and `CTL01-CAP-V3-20270101-01` (`Path 2 V3 captured 105/105; Paths 3–6 pending; REF not yet exited`).

| Pinned input / untouched binary / reused artifact | Bytes | Full SHA-256 (verified unchanged on entry) |
|---|---:|---|
| Verified capture CLI `Stello.Cpp/build/clang-release/stello-cpp.exe` | `10,758,656` | `6119924A1D3C799E3CAF1418B8F9681438258F9803BAF067F7122094692D842F` |
| **A** [stello-eval.bin](../Stello.Net/Book/stello-eval.bin) | `9,154,938` | `6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE` |
| **`B-X`** `Stello.Cpp/ref/stello_engine_bx_bb5aa83.dll` | `10,045,440` | `29031377858AACBFDD2C976F7A696133090D7967E183F7E9FFFE8BEB3BBAE68D` |
| `Stello.Cpp/build/clang-release/stello_engine.dll` | `10,045,440` | `29031377858AACBFDD2C976F7A696133090D7967E183F7E9FFFE8BEB3BBAE68D` |
| `Stello.Cpp/build/windows-ffi/stello_engine.dll` | `10,045,440` | `533BA83A9A64CC6A1A021E7EEAE6889C052364D607C410C04E788EEA36E5764E` |
| `Stello.Net/Stello.Web/wwwroot/engine/stello_wasm_bg.wasm` | `9,534,031` | `F1B0AB84B7FA1AC1A1580DDD1A1696F669EB223EE6F0936767516D6099BE32CE` |
| `Stello.Net/Stello.Web/wwwroot/engine-mt/stello_wasm_bg.wasm` | `9,568,884` | `1ED3AF545EA5F5D93605EA0115351E509941B5F502329826A4AC9314B3C97A11` |
| [stello-v3-signatures.txt](../Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt) (CRLF) | `11,929` | `F493152737FFFCDCBFC248325727E716AF1101B59A232CDC9B9C7A4D2F3F2C97` |
| [midgame.txt](../Stello.Net/tools/Stello.Benchmark/Data/midgame.txt) | `7,775` | `9FF82B2C89A1EF7254282D9217EAF175CC26400AF13871BDF7A4CDFAA185ADB9` |
| [ffo-40-59.txt](../Stello.Net/tools/Stello.Benchmark/Data/ffo-40-59.txt) | `3,368` | `D1E060FC576C6B764165B8C7F5424E5DC2B6073BEDAD55ED660219900531099B` |
| Path 1 `portable_r06par_fileA_cold_1t_hb19.json` | `65,595` | `05825284889DB4EB346209C7DEAA0E34B6116A327C16A87ED3545D81C17F7DBD` |
| Path 1 `portable_subset_embeddedA_cold_1t_hb19.json` | `6,508` | `DAA7B29FA7EFAEF0F311AB4DAFE23CD1FA6D867B5D493A54D0DBE339B28D869D` |
| Path 1 `portable_subset_seloff_fileA_cold_1t_hb19.json` | `5,954` | `ED38375684D677AF59E0BF3BAB7C51D4F7C0DDEFB6BA04058E98E47C93D18143` |
| Path 1 `portable_subset_cold_1t_hb19.json` | `4,793` | `FF2993CDB5BA74C874BDC5AC219A070258AA17813BE74C94FB32560682DF7D36` |
| Path 1 `portable_subset_retained_1t_hb19.json` | `4,795` | `EAC3BDDD726FA11A3721EFD46BC474F725A023C353EE4608E309C17E05B66C2E` |
| Path 1 `portable_boundary_fileA_cold_1t_hb19.json` | `7,748` | `B853F7507524F202B659B78AFBE0F3B13FBA6A8C5C9ECC00B289940C554E3865` |
| Path 2 `v3_r06par_fileA_cold_1t_hb19.json` | `64,881` | `B5B4E0677777FFCA854807BB5612CA76656643FBEF58610EE063882119EF8650` |
| Path 2 `v3_subset_embeddedA_cold_1t_hb19.json` | `6,432` | `0E0E716C4D16C7E042325002139F2633F1D2D0124099E72C0286926F40635DC8` |
| Path 2 `v3_subset_seloff_fileA_cold_1t_hb19.json` | `5,882` | `1BD09ECC5C744B8A7A328BA241C4D77710258BD0102880132B6FB5387584158D` |
| Path 2 `v3_subset_cold_1t_hb19.json` | `4,731` | `D0277DBEAD8FD00D7B85FE277D3D0DC2D52C13C8E0D08B0053A36B08DE6F46DB` |
| Path 2 `v3_subset_retained_1t_hb19.json` | `4,737` | `1DCF6CBE872F0966D5F38237398DC0998A4210961AEA58A11603A04F6EACE7FC` |
| Path 2 `v3_boundary_fileA_cold_1t_hb19.json` | `7,656` | `876578365387393275D56187F265FE60FA4B205F323444B4CDA639ABA38014F3` |
| Path 2 `manifest.json` | `2,420` | `FBFA0A32F02CD05F668FF8BAB165D4E1B31BF945D888EBA5F80DD80BBE0D4BEF` |
| Reused `inputs/embedded_vs_file_subset.tsv` | `631` | `0DC95CA27ED702A4CA22682D0A70C0AA02297C9E26FB4732A49EBF92FC13DDA2` |
| Reused `inputs/selective_off_subset.tsv` | `538` | `172770A68EEC214946BA19C81CF6F195B4A511CA499A16C9492966B66B40C66B` |
| Reused `inputs/retained_subset.tsv` | `381` | `63545650F78975A1857213E23ECE09DE698B867A903EE2034DE1B90A083E687D` |
| Reused `inputs/boundary_cases.tsv` | `961` | `1B09C6DD8872F6A5BD86328C6719C4D58B6C5AB6E79DD3A33D3ACD5BBA3DFCF1` |

### Request and approvals / pin, host and active configuration / evidence and counterevidence

- **Owner approvals & scope:** `START-2027-01-01-01` (carried forward) + `O-S-2027-01-01-04` (read-only verification + cold 1t `hb19` full 105-case capture for Path 3 `V4` on `HOST-S` using the already-built `stello-cpp.exe` + compact file-A vs embedded-A, selective-off, cold vs retained, and boundary/interrupted checks on `V4` + cross-path 7-field comparison against Path 1 `Portable` and Path 2 `V3`; zero code edits, zero rebuilds, zero `Stello.Ggs.Tests` runs/edits, zero `Training data/` access, zero matches, zero multi-pass timing benchmarks, zero commits or pushes).
- **Host & active configuration:** `HOST-S` (`AMD Ryzen 7 7800X3D`, Windows 11, `logical_processors = 16`); `stello-cpp capture --cpu v4` (`engine_version = 7.0.0`, `engine_version_code = 70000`, `abi_version = 3`). Zero rebuilds or source/tooling/test/fixture edits executed.

### Registered coverage, method, tolerances, failure rules / actual tests and denominators

- **6-path matrix status (Paths 1–3 captured; Paths 4–6 pending for subsequent fresh chats):**

| # | Path | Full 105-case capture status | Parity / signature result |
|---|---|---|---|
| 1 | `Portable` | `captured` (`CTL01-CAP-PORTABLE-20270101-01`) | `105/105` exact match vs `stello-v3-signatures.txt` |
| 2 | `V3` | `captured` (`CTL01-CAP-V3-20270101-01`) | `105/105` exact match vs signatures AND `105/105` exact 7-field match vs `Portable` |
| 3 | **`V4`** | **CAPTURED (`CTL01-CAP-V4-20270101-01`)** | **`105/105` exact match vs signatures AND `105/105` exact 7-field match vs `Portable` AND `V3`** |
| 4 | `Managed FFI` | `pending` | — |
| 5 | `WASM ST` | `pending` | — |
| 6 | `WASM MT1` | `pending` | — |

- **Path 3 (`V4`) primary 105-case cold 1t `hb19` capture (`v4_r06par_fileA_cold_1t_hb19.json`):**
  - Canonical config: `path=v4;eval=file:6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE;hb=19;t=1;sel=on;mpc=100;ybwc=on;state=cold` (`eval_mode = "file"`, `progress_callbacks = false`, `probes_during_pass = false`).
  - Pass window (UTC): `2027-01-01T11:32:13Z` → `2027-01-01T11:32:15Z`.
  - Verification checks (`ctl01_capture_check.py`):
    - `validate`: **PASS** (`rows=105`, `eligible=105`, `requested_isa=v4`, `effective_isa=v4`, `isa_match=true`, `avx2_bmi2=true`, `avx512_v4=true`, `fast_pext=true`, `sse42=true`, `gfni=true`, `effective_threads=1`, `pool_workers_spawned=0`, `tt_payload_bytes=33554432`, `large_pages=true/true`, `large_pages_trial_probe_used=false`, `probes_during_pass=false`, `progress_callbacks=false`).
    - `check-signatures`: **PASS** (`105/105` exact match vs `stello-v3-signatures.txt`).
    - `compare` (complete-set vs Path 1 `Portable`): **PASS** (`105/105` exact match across all 7 fields `['id', 'move', 'score', 'kind', 'depth', 'nodes', 'evaluations']`).
    - `compare` (complete-set vs Path 2 `V3`): **PASS** (`105/105` exact match across all 7 fields `['id', 'move', 'score', 'kind', 'depth', 'nodes', 'evaluations']`).
  - Totals & separate outer pass timing (single cold pass only — **not** a multi-pass `R06-TIME` claim): `outer_elapsed_ms = 1,398.9084 ms` (`1,398,908,400 ns`), `sum_case_outer_elapsed_ns = 1,398,676,100 ns`, `sum_engine_elapsed_ns = 1,398,653,800 ns`, `total_nodes = 92,929,021`, `total_evaluations = 25,737,554`.
  - Breakdown: `mid100` (`100` cases) `2,810,549` nodes, `2,004,818` evaluations, `155.6721 ms` outer (`155.6560 ms` engine); `ffo5` (`5` cases) `90,118,472` nodes, `23,732,736` evaluations, `1,243.0040 ms` outer (`1,242.9978 ms` engine):
    - `#40`: `a2 +38 Exact d=20 9,256,898 N 2,880,240 E 100.6251 ms`
    - `#41`: `h4 +0 Exact d=22 11,128,544 N 3,145,856 E 141.4624 ms`
    - `#42`: `g2 +6 Exact d=22 22,200,429 N 6,702,272 E 234.8028 ms`
    - `#43`: `g3 -12 Exact d=23 39,622,524 N 8,698,944 E 637.2991 ms`
    - `#44`: `d2 -14 Exact d=23 7,910,077 N 2,305,424 E 128.8084 ms`

- **Per-instance attestation across all Path 3 (`V4`) runs (`large_pages_trial_probe_used = false`, `isa_attestation_source = stello::search::dispatch_tier`, `tt_payload_bytes = 33,554,432 B`, `fast_pext=true`, `sse42=true`, `gfni=true` on all 6 runs):**

| Run (`V4`) | `rows / elig` | `requested → effective ISA` (`avx2/avx512`) | `lp (create/pass)` | `OS thr` | `PrivateUsage` bytes (`before→create→pass`) | `nodes / evals` | `outer_ms` |
|---|---:|---|---:|---|---|---:|---:|
| `r06par` file-A cold | `105 / 105` | `v4 → v4` (`true/true`) | `true / true` | `3→3→3` | `87,994,368 → 121,548,800 → 121,585,664` | `92,929,021 / 25,737,554` | `1,398.9084` |
| `embeddedA` cold | `6 / 6` | `v4 → v4` (`true/true`) | `true / true` | `3→3→3` | `913,408* → 121,491,456 → 121,524,224` | `20,476,986 / 6,092,205` | `245.6454` |
| `seloff` file-A cold | `5 / 5` | `v4 → v4` (`true/true`) | `true / true` | `3→3→3` | `87,924,736 → 121,479,168 → 121,503,744` | `13,094,432 / 4,206,919` | `143.1580` |
| `cold` check file-A | `3 / 3` | `v4 → v4` (`true/true`) | `true / true` | `3→3→3` | `87,941,120 → 121,495,552 → 121,532,416` | `73,733 / 55,989` | `3.4662` |
| `retained` check file-A | `3 / 3` | `v4 → v4` (`true/true`) | `true / true` | `3→3→3` | `87,900,160 → 121,454,592 → 121,491,456` | `26,531 / 19,891` | `1.8645` |
| `boundary` file-A cold | `8 / 5` | `v4 → v4` (`true/true`) | `true / true` | `3→3→3` | `87,908,352 → 121,462,784 → 121,470,976` | `2,490 / 1,939` | `0.3573` |

  \* In `--eval-mode embedded`, embedded weights are decoded inside `SearchEngine` construction (after `private_bytes_before_create`), whereas `--eval-mode file` decodes `stello-eval.bin` before construction.

- **Compact verification subsets & cross-path comparison vs Path 1 `Portable` and Path 2 `V3`:**
  - **File-A vs Embedded-A (`6` cases):** embedded SHA-256 matched `6840E3C0...` directly; `V4 file-A` vs `V4 embedded-A` **`6/6` exact 7-field match** (`--subset-right`); `Portable embedded-A` vs `V4 embedded-A` **`6/6` exact 7-field match**; `V3 embedded-A` vs `V4 embedded-A` **`6/6` exact 7-field match**.
  - **Selective-off (`5` cases, explicit file A):** `5/5` eligible, `13,094,432 N / 4,206,919 E`; FFO `#40` `a2 +38 Exact d=20` (`12,721,400 N / 3,956,668 E`); `Portable seloff` vs `V4 seloff` **`5/5` exact 7-field match**; `V3 seloff` vs `V4 seloff` **`5/5` exact 7-field match**.
  - **Cold vs Retained (`3` cases):** `cold` searched `g01e48` at `26,002 N` twice and child `h5` at `21,729 N` (total `73,733 N`); `retained` reused TT (`26,002 → 301 → 228 N`, total `26,531 N`, identical moves/scores `c4 -81`, `h5 +81`); `Portable` vs `V4` AND `V3` vs `V4` **`3/3` exact 7-field match** on both `cold` and `retained`.
  - **Boundary & interrupted exclusion (`8` cases, `5` eligible / `3` excluded):** `5/5` eligible (`pass_only`, `gameover_double_pass`, `forced_single_d10`, `forced_single_solve`, `restricted_legal_c4`) matched `Portable` and `V3` across all fields; `3/3` excluded (`restricted_empty_err` `error_no_legal_only_move`, `interrupted_move_now` `interrupted_move_now`, `cancelled_immediate` `cancelled`) confirmed `eligible_for_parity = false` and matched `Portable` and `V3` identically (`all_8_exact_match_P_V3_V4 = true`).

### Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations

- **Immutable run folder (git-ignored):** `Stello.Cpp/out/ctl01-capture/CTL01-CAP-V4-20270101-01/` (`94,319 B` artifacts, `96,740 B` total incl. `manifest.json`).
- **Manifest:** `manifest.json` (`2,421 B`), SHA-256 `E7AFF1353A1A7349D894505C73CD879C4C80582DD979ABE1B00CCF44F21C260C`.

| Artifact (relative to run folder) | Bytes | Full SHA-256 |
|---|---:|---|
| `v4_r06par_fileA_cold_1t_hb19.json` | `64,886` | `8AF1BE011BCDEF9C14F459BAA0F2CBECAAFF38DEF454A75A405AF633F8AC69E3` |
| `v4_subset_embeddedA_cold_1t_hb19.json` | `6,429` | `958A67E891BCE572A9527F82504F37B2C2F08C5AB617EC592799480690F3AB53` |
| `v4_subset_seloff_fileA_cold_1t_hb19.json` | `5,881` | `B58FE764FDC23F08FFE606B5B7B0D9228ED90F1AEA156620C2CE1300B1D2F1FC` |
| `v4_subset_cold_1t_hb19.json` | `4,730` | `2E69FE42375F09985D64C50250311ADEF050D984A36BD3510514ADB5A50A52E9` |
| `v4_subset_retained_1t_hb19.json` | `4,736` | `30B980E3BB8DCB69302889B0A053E2F3AB706A1756AB134FBCA9C231D6BE73BE` |
| `v4_boundary_fileA_cold_1t_hb19.json` | `7,657` | `C2C7386D67D3AA1FC95C125C1E0FE3797192937169F367C9F8B131D18E1D999C` |

- **Absences, faults, invalidations:**
  - Paths 4–6 (`Managed FFI`, `WASM ST`, `WASM MT1`) full 105-case captures remain pending (`not run` in this chat).
  - `CTL-01 / faults` and `CTL-01 / reconcile` remain pending; `REF` is **not** yet exited.
  - Zero new faults, mismatches, or invalidations encountered; pre-existing `Stello.Ggs.Tests` failures noted in `CTL01-PIN-20270101-01` were untouched and not rerun.

### Costs, exposures and slots: before, reserved, used, remaining / last good tuple

| Limit / resource | Before | Reserved | Used (`O-S-2027-01-01-04`) | Remaining |
|---|---|---|---|---|
| `O-S-2027-01-01-04` wall time | `30 m 00 s` | `30 m 00 s` | `~00 m 37 s` | `~29 m 23 s` (checkpoint closes here) |
| Additional scratch | `512 MiB` | `512 MiB` | `0.092 MiB` (`96,740 B` run folder) | `~511.91 MiB` |
| Rebuilds | `0` | `0` | `0` | `0` |
| Full 105-case cold pass (`V4`) | `1` | `1` | `1` | `0` |
| Paid learning spend / `L07-CAP` | `0` / full cap | `0` | `0` | `0` / 100% untouched |
| `Training data/` & protected panels | untouched | `0` | `0` reads, `0` exposures | untouched |

- **Last good tuple:** Clean tracked core at `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5` + approved isolated capture tooling (`O-S-2027-01-01-02`) + incumbent `A` `6840E3C0...` + compatible `B-X` `29031377...` + Path 1 (`Portable`) `105/105` (`05825284...`) + Path 2 (`V3`) `105/105` (`B5B4E067...`) + Path 3 (`V4`) `105/105` (`8AF1BE01...`).

### Status / next missing checkpoint or eligible unit and prerequisites / owner stop

- **Status:** **`capture (Path 3 of 6: V4) complete; Paths 4–6 pending; REF not yet exited`**
- **Next missing checkpoint:** `CTL-01 / capture — Path 4 of 6 (Managed FFI)` in a **fresh chat** (followed by `WASM ST`, `WASM MT1`, then `faults` and `reconcile`).
- **Prerequisites & owner stop:** Separate `O-S` request authorizing Path 4 (`Managed FFI`) cold 1t `hb19` 105-case capture using the verified `Stello.Benchmark` capture command against the staged `windows-ffi` DLL (and saving immutable artifacts under a new git-ignored run folder). Re-verify `bb5aa83`, `A`, `B-X`, `windows-ffi` DLL, and prior capture digests before running.
- **Stop:** Stopping at `CTL-01 / capture (V4)` handoff as instructed.




---

## CTL-01 / capture — Path 4 of 6 (Managed FFI) | 2027-01-01 | HOST-S

### Unit@instance / checkpoint / run ID / parent entry and input IDs + digests

- **Unit / checkpoint / run ID:** `CTL-01` / `capture` (Path 4 of 6: `Managed FFI`) / `CTL01-CAP-MANAGED-FFI-20270101-01`
- **Start / end (UTC):** `2027-01-01T11:38:41Z` → `2027-01-01T11:39:54Z` (`~01:13` wall through manifest write)
- **Parent execution tree:** `main` at `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5` plus **only** the approved isolated capture tooling from `O-S-2027-01-01-02` (`5` modified files: `Stello.Cpp/CMakeLists.txt`, `Stello.Cpp/src/cli/main.cpp`, `Stello.Cpp/tests/search_tests.cpp`, `Stello.Net/tools/Stello.Benchmark/Program.cs`, `Stello.Net/tools/Stello.Benchmark/StelloLibraryMatchPlayer.cs`; `5` untracked tooling files: `Stello.Cpp/src/cli/capture.hpp`, `Stello.Cpp/src/cli/capture.cpp`, `Stello.Cpp/tests/ctl01_capture_check.py`, `Stello.Cpp/tests/wasm/capture.mjs`, `Stello.Net/tools/Stello.Benchmark/CaptureCommands.cs`; plus this findings file).
- **Parent record & prior entries:** [stello-8-development-findings.md](stello-8-development-findings.md) on entry: `71,703 B`, SHA-256 `758BC63B48D0372BF39FBE077E739F0A90D97ABA6B3D5DA5F4D7349F55A2E094`; parent entries `CTL01-PIN-20270101-01` (`pin complete`), `CTL01-CAP-PORTABLE-20270101-01` (`Path 1 Portable captured 105/105`), `CTL01-CAP-V3-20270101-01` (`Path 2 V3 captured 105/105`), and `CTL01-CAP-V4-20270101-01` (`Path 3 V4 captured 105/105; Paths 4–6 pending; REF not yet exited`).

| Pinned input / untouched binary / reused artifact | Bytes | Full SHA-256 (verified unchanged on entry) |
|---|---:|---|
| Capture driver `Stello.Net/tools/Stello.Benchmark/bin/Release/net10.0/Stello.Benchmark.exe` | `162,816` | `A4DDE84907BC1B1CBF6A06DCEDA825FA0994149CF2CF4D6234C21FA3B5046228` |
| Capture driver `Stello.Net/tools/Stello.Benchmark/bin/Release/net10.0/Stello.Benchmark.dll` | `303,104` | `7A708527524530193303B8FA867147ACFDBD8B311428100C3FF2716EA5155296` |
| Staged `windows-ffi` `Stello.Cpp/build/windows-ffi/stello_engine.dll` | `10,045,440` | `533BA83A9A64CC6A1A021E7EEAE6889C052364D607C410C04E788EEA36E5764E` |
| Loaded `Stello.Net/tools/Stello.Benchmark/bin/Release/net10.0/stello_engine.DLL` | `10,045,440` | `533BA83A9A64CC6A1A021E7EEAE6889C052364D607C410C04E788EEA36E5764E` |
| **A** [stello-eval.bin](../Stello.Net/Book/stello-eval.bin) | `9,154,938` | `6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE` |
| Untouched capture CLI `Stello.Cpp/build/clang-release/stello-cpp.exe` | `10,758,656` | `6119924A1D3C799E3CAF1418B8F9681438258F9803BAF067F7122094692D842F` |
| Untouched **`B-X`** `Stello.Cpp/ref/stello_engine_bx_bb5aa83.dll` | `10,045,440` | `29031377858AACBFDD2C976F7A696133090D7967E183F7E9FFFE8BEB3BBAE68D` |
| [stello-v3-signatures.txt](../Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt) (CRLF) | `11,929` | `F493152737FFFCDCBFC248325727E716AF1101B59A232CDC9B9C7A4D2F3F2C97` |
| [midgame.txt](../Stello.Net/tools/Stello.Benchmark/Data/midgame.txt) | `7,775` | `9FF82B2C89A1EF7254282D9217EAF175CC26400AF13871BDF7A4CDFAA185ADB9` |
| [ffo-40-59.txt](../Stello.Net/tools/Stello.Benchmark/Data/ffo-40-59.txt) | `3,368` | `D1E060FC576C6B764165B8C7F5424E5DC2B6073BEDAD55ED660219900531099B` |
| Path 1 `portable_r06par_fileA_cold_1t_hb19.json` | `65,595` | `05825284889DB4EB346209C7DEAA0E34B6116A327C16A87ED3545D81C17F7DBD` |
| Path 1 `portable_subset_embeddedA_cold_1t_hb19.json` | `6,508` | `DAA7B29FA7EFAEF0F311AB4DAFE23CD1FA6D867B5D493A54D0DBE339B28D869D` |
| Path 1 `portable_subset_seloff_fileA_cold_1t_hb19.json` | `5,954` | `ED38375684D677AF59E0BF3BAB7C51D4F7C0DDEFB6BA04058E98E47C93D18143` |
| Path 1 `portable_subset_cold_1t_hb19.json` | `4,793` | `FF2993CDB5BA74C874BDC5AC219A070258AA17813BE74C94FB32560682DF7D36` |
| Path 1 `portable_subset_retained_1t_hb19.json` | `4,795` | `EAC3BDDD726FA11A3721EFD46BC474F725A023C353EE4608E309C17E05B66C2E` |
| Path 1 `portable_boundary_fileA_cold_1t_hb19.json` | `7,748` | `B853F7507524F202B659B78AFBE0F3B13FBA6A8C5C9ECC00B289940C554E3865` |
| Path 2 `v3_r06par_fileA_cold_1t_hb19.json` | `64,881` | `B5B4E0677777FFCA854807BB5612CA76656643FBEF58610EE063882119EF8650` |
| Path 2 `v3_subset_embeddedA_cold_1t_hb19.json` | `6,432` | `0E0E716C4D16C7E042325002139F2633F1D2D0124099E72C0286926F40635DC8` |
| Path 2 `v3_subset_seloff_fileA_cold_1t_hb19.json` | `5,882` | `1BD09ECC5C744B8A7A328BA241C4D77710258BD0102880132B6FB5387584158D` |
| Path 2 `v3_subset_cold_1t_hb19.json` | `4,731` | `D0277DBEAD8FD00D7B85FE277D3D0DC2D52C13C8E0D08B0053A36B08DE6F46DB` |
| Path 2 `v3_subset_retained_1t_hb19.json` | `4,737` | `1DCF6CBE872F0966D5F38237398DC0998A4210961AEA58A11603A04F6EACE7FC` |
| Path 2 `v3_boundary_fileA_cold_1t_hb19.json` | `7,656` | `876578365387393275D56187F265FE60FA4B205F323444B4CDA639ABA38014F3` |
| Path 3 `v4_r06par_fileA_cold_1t_hb19.json` | `64,886` | `8AF1BE011BCDEF9C14F459BAA0F2CBECAAFF38DEF454A75A405AF633F8AC69E3` |
| Path 3 `v4_subset_embeddedA_cold_1t_hb19.json` | `6,429` | `958A67E891BCE572A9527F82504F37B2C2F08C5AB617EC592799480690F3AB53` |
| Path 3 `v4_subset_seloff_fileA_cold_1t_hb19.json` | `5,881` | `B58FE764FDC23F08FFE606B5B7B0D9228ED90F1AEA156620C2CE1300B1D2F1FC` |
| Path 3 `v4_subset_cold_1t_hb19.json` | `4,730` | `2E69FE42375F09985D64C50250311ADEF050D984A36BD3510514ADB5A50A52E9` |
| Path 3 `v4_subset_retained_1t_hb19.json` | `4,736` | `30B980E3BB8DCB69302889B0A053E2F3AB706A1756AB134FBCA9C231D6BE73BE` |
| Path 3 `v4_boundary_fileA_cold_1t_hb19.json` | `7,657` | `C2C7386D67D3AA1FC95C125C1E0FE3797192937169F367C9F8B131D18E1D999C` |
| Reused `inputs/embedded_vs_file_subset.tsv` | `631` | `0DC95CA27ED702A4CA22682D0A70C0AA02297C9E26FB4732A49EBF92FC13DDA2` |
| Reused `inputs/selective_off_subset.tsv` | `538` | `172770A68EEC214946BA19C81CF6F195B4A511CA499A16C9492966B66B40C66B` |
| Reused `inputs/retained_subset.tsv` | `381` | `63545650F78975A1857213E23ECE09DE698B867A903EE2034DE1B90A083E687D` |
| Reused `inputs/boundary_cases.tsv` | `961` | `1B09C6DD8872F6A5BD86328C6719C4D58B6C5AB6E79DD3A33D3ACD5BBA3DFCF1` |

### Request and approvals / pin, host and active configuration / evidence and counterevidence

- **Owner approvals & scope:** `START-2027-01-01-01` (carried forward) + `O-S-2027-01-01-05` (read-only verification + cold 1t `hb19` full 105-case capture for Path 4 `Managed FFI` on `HOST-S` using the already-built `Stello.Benchmark.exe` against the staged `windows-ffi` `stello_engine.dll` + compact file-A vs embedded-A, selective-off, cold vs retained, and boundary/interrupted checks on `Managed FFI` + cross-path 7-field comparison against Path 1 `Portable`, Path 2 `V3`, and Path 3 `V4`; zero code edits, zero rebuilds, zero `Stello.Ggs.Tests` runs/edits, zero `Training data/` access, zero matches, zero multi-pass timing benchmarks, zero commits or pushes).
- **Host & active configuration:** `HOST-S` (`AMD Ryzen 7 7800X3D`, Windows `x86_64`, `logical_processors = 16`); `Stello.Benchmark capture --path managed-ffi` loading `Stello.Net\tools\Stello.Benchmark\bin\Release\net10.0\stello_engine.DLL` (`SHA-256 533BA83A9A64CC6A1A021E7EEAE6889C052364D607C410C04E788EEA36E5764E`, `engine_version = 7.0.0`, `engine_version_code = 70000`, `abi_version = 3`). Zero rebuilds or source/tooling/test/fixture edits executed.

### Registered coverage, method, tolerances, failure rules / actual tests and denominators

- **6-path matrix status (Paths 1–4 captured; Paths 5–6 pending for subsequent fresh chats):**

| # | Path | Full 105-case capture status | Parity / signature result |
|---|---|---|---|
| 1 | `Portable` | `captured` (`CTL01-CAP-PORTABLE-20270101-01`) | `105/105` exact match vs `stello-v3-signatures.txt` |
| 2 | `V3` | `captured` (`CTL01-CAP-V3-20270101-01`) | `105/105` exact match vs signatures AND `105/105` exact 7-field match vs `Portable` |
| 3 | `V4` | `captured` (`CTL01-CAP-V4-20270101-01`) | `105/105` exact match vs signatures AND `105/105` exact 7-field match vs `Portable` AND `V3` |
| 4 | **`Managed FFI`** | **CAPTURED (`CTL01-CAP-MANAGED-FFI-20270101-01`)** | **`105/105` exact match vs signatures AND `105/105` exact 7-field match vs `Portable`, `V3`, AND `V4`** |
| 5 | `WASM ST` | `pending` | — |
| 6 | `WASM MT1` | `pending` | — |

- **Path 4 (`Managed FFI`) primary 105-case cold 1t `hb19` capture (`managed_ffi_r06par_fileA_cold_1t_hb19.json`):**
  - Canonical config: `path=managed-ffi;eval=file:6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE;hb=19;t=1;sel=on;mpc=100;ybwc=on;state=cold` (`eval_mode = "file"`, `progress_callbacks = false`, `probes_during_pass = false`).
  - Pass window (UTC): `2027-01-01T11:39:00Z` → `2027-01-01T11:39:02Z` (`WALL_S = 2.367 s` process wall).
  - Verification checks (`ctl01_capture_check.py`):
    - `validate`: **PASS** (`rows=105`, `eligible=105`, `requested_isa=auto`, `effective_isa=v4`, `isa_match=true`, `isa_attestation_source=cpuid_hardware_auto_abi3`, `avx2_bmi2=true`, `avx512_v4=true`, `fast_pext=true`, `sse42=true`, `gfni=true`, `effective_threads=1`, `pool_workers_spawned=0`, `tt_payload_bytes=33554432`, `large_pages=true/true`, `large_pages_trial_probe_used=false`, `probes_during_pass=false`, `progress_callbacks=false`, loaded DLL SHA-256 `533BA83A9A64CC6A1A021E7EEAE6889C052364D607C410C04E788EEA36E5764E`).
    - `check-signatures`: **PASS** (`105/105` exact match vs `stello-v3-signatures.txt`).
    - `compare` (complete-set vs Path 1 `Portable`): **PASS** (`105/105` exact match across all 7 fields `['id', 'move', 'score', 'kind', 'depth', 'nodes', 'evaluations']`).
    - `compare` (complete-set vs Path 2 `V3`): **PASS** (`105/105` exact match across all 7 fields `['id', 'move', 'score', 'kind', 'depth', 'nodes', 'evaluations']`).
    - `compare` (complete-set vs Path 3 `V4`): **PASS** (`105/105` exact match across all 7 fields `['id', 'move', 'score', 'kind', 'depth', 'nodes', 'evaluations']`).
  - Totals & separate outer pass timing (single cold pass only — **not** a multi-pass `R06-TIME` claim): `outer_elapsed_ms = 1,412.3059 ms` (`1,412,305,900 ns`), `sum_case_outer_elapsed_ns = 1,411,213,500 ns`, `sum_engine_elapsed_ns = 1,409,108,000 ns`, `total_nodes = 92,929,021`, `total_evaluations = 25,737,554`.
  - Breakdown: `mid100` (`100` cases) `2,810,549` nodes, `2,004,818` evaluations, `155.6150 ms` outer (`153.7139 ms` engine); `ffo5` (`5` cases) `90,118,472` nodes, `23,732,736` evaluations, `1,255.5985 ms` outer (`1,255.3941 ms` engine):
    - `#40`: `a2 +38 Exact d=20 9,256,898 N 2,880,240 E 102.2217 ms` (outer `102.2997 ms`)
    - `#41`: `h4 +0 Exact d=22 11,128,544 N 3,145,856 E 148.8144 ms` (outer `148.8730 ms`)
    - `#42`: `g2 +6 Exact d=22 22,200,429 N 6,702,272 E 237.5389 ms` (outer `237.5627 ms`)
    - `#43`: `g3 -12 Exact d=23 39,622,524 N 8,698,944 E 638.6485 ms` (outer `638.6703 ms`)
    - `#44`: `d2 -14 Exact d=23 7,910,077 N 2,305,424 E 128.1706 ms` (outer `128.1928 ms`)

- **Per-instance attestation across all Path 4 (`Managed FFI`) runs (`large_pages_trial_probe_used = false`, `isa_attestation_source = cpuid_hardware_auto_abi3`, `tt_payload_bytes = 33,554,432 B`, `fast_pext=true`, `sse42=true`, `avx2_bmi2=true`, `avx512_v4=true`, `gfni=true`, `effective_threads = 1`, `pool_workers_spawned = 0` on all 6 runs):**

| Run (`Managed FFI`) | `rows / elig` | `requested → effective ISA` | `lp (create/pass)` | `OS thr` | `PrivateUsage` bytes (`before→create→pass`) | `nodes / evals` | `outer_ms` |
|---|---:|---|---:|---|---|---:|---:|
| `r06par` file-A cold | `105 / 105` | `auto → v4` | `true / true` | `9→9→9` | `157,933,568 → 277,405,696 → 277,614,592` | `92,929,021 / 25,737,554` | `1,412.3059` |
| `embeddedA` cold | `6 / 6` | `auto → v4` | `true / true` | `8→8→8` | `9,711,616* → 129,179,648 → 129,253,376` | `20,476,986 / 6,092,205` | `247.1301` |
| `seloff` file-A cold | `5 / 5` | `auto → v4` | `true / true` | `9→9→9` | `154,464,256 → 273,895,424 → 273,895,424` | `13,094,432 / 4,206,919` | `148.2931` |
| `cold` check file-A | `3 / 3` | `auto → v4` | `true / true` | `9→9→9` | `155,209,728 → 274,665,472 → 275,075,072` | `73,733 / 55,989` | `5.9050` |
| `retained` check file-A | `3 / 3` | `auto → v4` | `true / true` | `9→9→9` | `154,120,192 → 273,563,648 → 273,567,744` | `26,531 / 19,891` | `3.8518` |
| `boundary` file-A cold | `8 / 5` | `auto → v4` | `true / true` | `9→9→9` | `155,127,808 → 274,579,456 → 274,579,456` | `2,490 / 1,939` | `4.3797` |

  \* In `--eval-mode embedded`, embedded weights are decoded inside native engine construction (after `private_bytes_before_create`), whereas `--eval-mode file` loads and hashes `stello-eval.bin` before construction.

- **Compact verification subsets & cross-path comparison vs Path 1 `Portable`, Path 2 `V3`, and Path 3 `V4`:**
  - **File-A vs Embedded-A (`6` cases):** ABI 3 does not expose embedded bytes, so `eval_sha256 = null`, `eval_path = null`, `eval_bytes_length = null`, `eval_identity_note = "embedded_in_attested_binary"` (validated without `--expect-eval-sha256`); `Managed FFI file-A` vs `Managed FFI embedded-A` **`6/6` exact 7-field match** (`--subset-right`); `Portable`, `V3`, and `V4` `embedded-A` vs `Managed FFI embedded-A` each **`6/6` exact 7-field match**.
  - **Selective-off (`5` cases, explicit file A):** `5/5` eligible, `13,094,432 N / 4,206,919 E`; FFO `#40` `a2 +38 Exact d=20` (`12,721,400 N / 3,956,668 E`); `Portable`, `V3`, and `V4` `seloff` vs `Managed FFI seloff` each **`5/5` exact 7-field match**.
  - **Cold vs Retained (`3` cases):** `cold` searched `g01e48` at `26,002 N` twice and child `h5` at `21,729 N` (total `73,733 N`); `retained` reused TT (`26,002 → 301 → 228 N`, total `26,531 N`, identical moves/scores `c4 -81`, `h5 +81`); `Portable`, `V3`, and `V4` vs `Managed FFI` each **`3/3` exact 7-field match** on both `cold` and `retained`.
  - **Boundary & interrupted exclusion (`8` cases, `5` eligible / `3` excluded):** `5/5` eligible (`pass_only`, `gameover_double_pass`, `forced_single_d10`, `forced_single_solve`, `restricted_legal_c4`) matched `Portable`, `V3`, and `V4` across all fields; `3/3` excluded (`restricted_empty_err` `error_no_legal_only_move`, `interrupted_move_now` `interrupted_move_now`, `cancelled_immediate` `cancelled`) confirmed `eligible_for_parity = false` and matched `Portable`, `V3`, and `V4` identically (`all_8_exact_match_P_V3_V4 = true`).

### Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations

- **Immutable run folder (git-ignored):** `Stello.Cpp/out/ctl01-capture/CTL01-CAP-MANAGED-FFI-20270101-01/` (`104,822 B` artifacts, `107,392 B` total incl. `manifest.json`).
- **Manifest:** `manifest.json` (`2,570 B`), SHA-256 `B6FD6CC5093018186C82F45D0A70376009FA44E1C775C5309267017A59799143`.

| Artifact (relative to run folder) | Bytes | Full SHA-256 |
|---|---:|---|
| `managed_ffi_r06par_fileA_cold_1t_hb19.json` | `72,356` | `931CDA07713DC5C0A8BBB8B86CC66371BB5DC890AC48ADDD4D02DC4830989D47` |
| `managed_ffi_subset_embeddedA_cold_1t_hb19.json` | `6,839` | `377EDA4F989E6C80F3CEF2A70ED3C5A3A7C512157C70D958A84CC6119E7C5A00` |
| `managed_ffi_subset_seloff_fileA_cold_1t_hb19.json` | `6,548` | `694F8029473E04386874583ACEEE0E5C723747D88022FABD81B635F4B0870D1E` |
| `managed_ffi_subset_cold_1t_hb19.json` | `5,260` | `677B39D78C5CDA2053C91AC340079A82E4F0749BCE52DFB0F1DFF15565CEDC9C` |
| `managed_ffi_subset_retained_1t_hb19.json` | `5,271` | `F36CA30796CEDA626E74208249A1D5D558F84EEAA06DC827FF8A1BB0F52B28A5` |
| `managed_ffi_boundary_fileA_cold_1t_hb19.json` | `8,548` | `48CB1BBD4CB6718CB0A3E039860AE9706ED1B1D93261D30C4A38CFF7E65779CA` |

- **Absences, faults, invalidations:**
  - Paths 5–6 (`WASM ST`, `WASM MT1`) full 105-case captures remain pending (`not run` in this chat).
  - ABI 3 does not expose embedded evaluator bytes directly, so `managed_ffi_subset_embeddedA_cold_1t_hb19.json` records `eval_sha256: null` / `eval_identity_note: "embedded_in_attested_binary"`; equivalence to explicit file-A was verified functionally (`6/6` exact 7-field match).
  - `CTL-01 / faults` and `CTL-01 / reconcile` remain pending; `REF` is **not** yet exited.
  - Zero new faults, mismatches, or invalidations encountered; pre-existing `Stello.Ggs.Tests` failures noted in `CTL01-PIN-20270101-01` were untouched and not rerun.

### Costs, exposures and slots: before, reserved, used, remaining / last good tuple

| Limit / resource | Before | Reserved | Used (`O-S-2027-01-01-05`) | Remaining |
|---|---|---|---|---|
| `O-S-2027-01-01-05` wall time | `30 m 00 s` | `30 m 00 s` | `~01 m 13 s` | `~28 m 47 s` (checkpoint closes here) |
| Additional scratch | `512 MiB` | `512 MiB` | `0.102 MiB` (`107,392 B` run folder) | `~511.90 MiB` |
| Rebuilds | `0` | `0` | `0` | `0` |
| Full 105-case cold pass (`Managed FFI`) | `1` | `1` | `1` | `0` |
| Paid learning spend / `L07-CAP` | `0` / full cap | `0` | `0` | `0` / 100% untouched |
| `Training data/` & protected panels | untouched | `0` | `0` reads, `0` exposures | untouched |

- **Last good tuple:** Clean tracked core at `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5` + approved isolated capture tooling (`O-S-2027-01-01-02`) + incumbent `A` `6840E3C0...` + compatible `B-X` `29031377...` + Path 1 (`Portable`) `105/105` (`05825284...`) + Path 2 (`V3`) `105/105` (`B5B4E067...`) + Path 3 (`V4`) `105/105` (`8AF1BE01...`) + Path 4 (`Managed FFI`) `105/105` (`931CDA07...`).

### Status / next missing checkpoint or eligible unit and prerequisites / owner stop

- **Status:** **`capture (Path 4 of 6: Managed FFI) complete; Paths 5–6 pending; REF not yet exited`**
- **Next missing checkpoint:** `CTL-01 / capture — Path 5 of 6 (WASM ST)` in a **fresh chat** (followed by `WASM MT1`, then `faults` and `reconcile`).
- **Prerequisites & owner stop:** Separate `O-S` request authorizing Path 5 (`WASM ST`) cold 1t `hb19` 105-case capture using `node Stello.Cpp/tests/wasm/capture.mjs` against the staged `stello_wasm_bg.wasm` (and saving immutable artifacts under a new git-ignored run folder). Re-verify `bb5aa83`, `A`, `B-X`, WASM artifact digests, and prior capture digests before running.
- **Stop:** Stopping at `CTL-01 / capture (Managed FFI)` handoff as instructed.




---

## CTL-01 / capture — Path 5 of 6 (WASM ST) | 2027-01-01 | HOST-S

### Unit@instance / checkpoint / run ID / parent entry and input IDs + digests

- **Unit / checkpoint / run ID:** `CTL-01` / `capture` (Path 5 of 6: `WASM ST`) / `CTL01-CAP-WASM-ST-20270101-01`
- **Start / end (UTC):** `2027-01-01T11:42:46Z` → `2027-01-01T11:44:30Z` (`~01:44` wall through manifest write)
- **Parent execution tree:** `main` at `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5` plus **only** the approved isolated capture tooling from `O-S-2027-01-01-02` (`5` modified files: `Stello.Cpp/CMakeLists.txt`, `Stello.Cpp/src/cli/main.cpp`, `Stello.Cpp/tests/search_tests.cpp`, `Stello.Net/tools/Stello.Benchmark/Program.cs`, `Stello.Net/tools/Stello.Benchmark/StelloLibraryMatchPlayer.cs`; `5` untracked tooling files: `Stello.Cpp/src/cli/capture.hpp`, `Stello.Cpp/src/cli/capture.cpp`, `Stello.Cpp/tests/ctl01_capture_check.py`, `Stello.Cpp/tests/wasm/capture.mjs`, `Stello.Net/tools/Stello.Benchmark/CaptureCommands.cs`; plus this findings file).
- **Parent record & prior entries:** [stello-8-development-findings.md](stello-8-development-findings.md) on entry: `89,956 B`, SHA-256 `E47986E9739C456F9109DFDD58EE13F1F543013E50DD650794E9F1DF38A71D2E`; parent entries `CTL01-PIN-20270101-01` (`pin complete`), `CTL01-CAP-PORTABLE-20270101-01` (`Path 1 Portable captured 105/105`), `CTL01-CAP-V3-20270101-01` (`Path 2 V3 captured 105/105`), `CTL01-CAP-V4-20270101-01` (`Path 3 V4 captured 105/105`), and `CTL01-CAP-MANAGED-FFI-20270101-01` (`Path 4 Managed FFI captured 105/105; Paths 5–6 pending; REF not yet exited`).

| Pinned input / untouched binary / reused artifact | Bytes | Full SHA-256 (verified unchanged on entry) |
|---|---:|---|
| Capture driver `Stello.Cpp/tests/wasm/capture.mjs` | `20,304` | `9A2E9E192C1A4DF500D5C17A45C5C35FEB75F9755E80DCB89DA362B8437A36BA` |
| Staged WASM ST `Stello.Net/Stello.Web/wwwroot/engine/stello_wasm_bg.wasm` | `9,534,031` | `F1B0AB84B7FA1AC1A1580DDD1A1696F669EB223EE6F0936767516D6099BE32CE` |
| Staged WASM ST glue `Stello.Net/Stello.Web/wwwroot/engine/stello_wasm.js` | `10,543` | `9ABE286648142EFDDDA5F001B04E4596B0FA5CA345EB049D3815079C84A4CCED` |
| **A** [stello-eval.bin](../Stello.Net/Book/stello-eval.bin) | `9,154,938` | `6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE` |
| Untouched capture CLI `Stello.Cpp/build/clang-release/stello-cpp.exe` | `10,758,656` | `6119924A1D3C799E3CAF1418B8F9681438258F9803BAF067F7122094692D842F` |
| Untouched **`B-X`** `Stello.Cpp/ref/stello_engine_bx_bb5aa83.dll` | `10,045,440` | `29031377858AACBFDD2C976F7A696133090D7967E183F7E9FFFE8BEB3BBAE68D` |
| Untouched `windows-ffi` `Stello.Cpp/build/windows-ffi/stello_engine.dll` | `10,045,440` | `533BA83A9A64CC6A1A021E7EEAE6889C052364D607C410C04E788EEA36E5764E` |
| Untouched WASM MT1 `Stello.Net/Stello.Web/wwwroot/engine-mt/stello_wasm_bg.wasm` | `9,568,884` | `1ED3AF545EA5F5D93605EA0115351E509941B5F502329826A4AC9314B3C97A11` |
| Comparator `Stello.Cpp/tests/ctl01_capture_check.py` | `15,922` | `3831EF22775028675509F7477F72908C17A8270A702F8A1AC0F09405CC7A1304` |
| [stello-v3-signatures.txt](../Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt) (CRLF) | `11,929` | `F493152737FFFCDCBFC248325727E716AF1101B59A232CDC9B9C7A4D2F3F2C97` |
| [midgame.txt](../Stello.Net/tools/Stello.Benchmark/Data/midgame.txt) | `7,775` | `9FF82B2C89A1EF7254282D9217EAF175CC26400AF13871BDF7A4CDFAA185ADB9` |
| [ffo-40-59.txt](../Stello.Net/tools/Stello.Benchmark/Data/ffo-40-59.txt) | `3,368` | `D1E060FC576C6B764165B8C7F5424E5DC2B6073BEDAD55ED660219900531099B` |
| Path 1 `portable_r06par_fileA_cold_1t_hb19.json` | `65,595` | `05825284889DB4EB346209C7DEAA0E34B6116A327C16A87ED3545D81C17F7DBD` |
| Path 1 `portable_subset_embeddedA_cold_1t_hb19.json` | `6,508` | `DAA7B29FA7EFAEF0F311AB4DAFE23CD1FA6D867B5D493A54D0DBE339B28D869D` |
| Path 1 `portable_subset_cold_1t_hb19.json` | `4,793` | `FF2993CDB5BA74C874BDC5AC219A070258AA17813BE74C94FB32560682DF7D36` |
| Path 1 `portable_subset_retained_1t_hb19.json` | `4,795` | `EAC3BDDD726FA11A3721EFD46BC474F725A023C353EE4608E309C17E05B66C2E` |
| Path 1 `portable_boundary_fileA_cold_1t_hb19.json` | `7,748` | `B853F7507524F202B659B78AFBE0F3B13FBA6A8C5C9ECC00B289940C554E3865` |
| Path 2 `v3_r06par_fileA_cold_1t_hb19.json` | `64,881` | `B5B4E0677777FFCA854807BB5612CA76656643FBEF58610EE063882119EF8650` |
| Path 2 `v3_subset_embeddedA_cold_1t_hb19.json` | `6,432` | `0E0E716C4D16C7E042325002139F2633F1D2D0124099E72C0286926F40635DC8` |
| Path 2 `v3_subset_cold_1t_hb19.json` | `4,731` | `D0277DBEAD8FD00D7B85FE277D3D0DC2D52C13C8E0D08B0053A36B08DE6F46DB` |
| Path 2 `v3_subset_retained_1t_hb19.json` | `4,737` | `1DCF6CBE872F0966D5F38237398DC0998A4210961AEA58A11603A04F6EACE7FC` |
| Path 2 `v3_boundary_fileA_cold_1t_hb19.json` | `7,656` | `876578365387393275D56187F265FE60FA4B205F323444B4CDA639ABA38014F3` |
| Path 3 `v4_r06par_fileA_cold_1t_hb19.json` | `64,886` | `8AF1BE011BCDEF9C14F459BAA0F2CBECAAFF38DEF454A75A405AF633F8AC69E3` |
| Path 3 `v4_subset_embeddedA_cold_1t_hb19.json` | `6,429` | `958A67E891BCE572A9527F82504F37B2C2F08C5AB617EC592799480690F3AB53` |
| Path 3 `v4_subset_cold_1t_hb19.json` | `4,730` | `2E69FE42375F09985D64C50250311ADEF050D984A36BD3510514ADB5A50A52E9` |
| Path 3 `v4_subset_retained_1t_hb19.json` | `4,736` | `30B980E3BB8DCB69302889B0A053E2F3AB706A1756AB134FBCA9C231D6BE73BE` |
| Path 3 `v4_boundary_fileA_cold_1t_hb19.json` | `7,657` | `C2C7386D67D3AA1FC95C125C1E0FE3797192937169F367C9F8B131D18E1D999C` |
| Path 4 `managed_ffi_r06par_fileA_cold_1t_hb19.json` | `72,356` | `931CDA07713DC5C0A8BBB8B86CC66371BB5DC890AC48ADDD4D02DC4830989D47` |
| Path 4 `managed_ffi_subset_embeddedA_cold_1t_hb19.json` | `6,839` | `377EDA4F989E6C80F3CEF2A70ED3C5A3A7C512157C70D958A84CC6119E7C5A00` |
| Path 4 `managed_ffi_subset_cold_1t_hb19.json` | `5,260` | `677B39D78C5CDA2053C91AC340079A82E4F0749BCE52DFB0F1DFF15565CEDC9C` |
| Path 4 `managed_ffi_subset_retained_1t_hb19.json` | `5,271` | `F36CA30796CEDA626E74208249A1D5D558F84EEAA06DC827FF8A1BB0F52B28A5` |
| Path 4 `managed_ffi_boundary_fileA_cold_1t_hb19.json` | `8,548` | `48CB1BBD4CB6718CB0A3E039860AE9706ED1B1D93261D30C4A38CFF7E65779CA` |
| Reused `inputs/embedded_vs_file_subset.tsv` | `631` | `0DC95CA27ED702A4CA22682D0A70C0AA02297C9E26FB4732A49EBF92FC13DDA2` |
| Reused `inputs/retained_subset.tsv` | `381` | `63545650F78975A1857213E23ECE09DE698B867A903EE2034DE1B90A083E687D` |
| Source `inputs/boundary_cases.tsv` | `961` | `1B09C6DD8872F6A5BD86328C6719C4D58B6C5AB6E79DD3A33D3ACD5BBA3DFCF1` |
| Derived `CTL01-CAP-WASM-ST-20270101-01/inputs/wasm_boundary_cases.tsv` | `780` | `A92521C0F92B14B922DE2E29389F473F12C5029938F0C5B306E09ED87259F2CD` |

### Request and approvals / pin, host and active configuration / evidence and counterevidence

- **Owner approvals & scope:** `START-2027-01-01-01` (carried forward) + `O-S-2027-01-01-06` (read-only verification + cold 1t `hb19` full 105-case capture for Path 5 `WASM ST` under Node on `HOST-S` using the already-staged `Stello.Net/Stello.Web/wwwroot/engine/` package + compact file-A vs embedded-A, cold vs retained, and WASM-compatible boundary/interrupted checks + cross-path 7-field comparison against Path 1 `Portable`, Path 2 `V3`, Path 3 `V4`, and Path 4 `Managed FFI`; zero code edits, zero rebuilds, zero `Stello.Ggs.Tests` runs/edits, zero `Training data/` access, zero matches, zero multi-pass timing benchmarks, zero commits or pushes).
- **Host & active configuration:** `HOST-S` (`AMD Ryzen 7 7800X3D`, Windows `x86_64`, `logical_processors = 16`), Node `v24.22.3`; `node Stello.Cpp/tests/wasm/capture.mjs --path wasm-st` loading `Stello.Net/Stello.Web/wwwroot/engine/stello_wasm_bg.wasm` (`SHA-256 F1B0AB84B7FA1AC1A1580DDD1A1696F669EB223EE6F0936767516D6099BE32CE`, `engine_version = 7.0.0`, `engine_version_code = null`, `abi_version = null`) and `stello_wasm.js` (`SHA-256 9ABE286648142EFDDDA5F001B04E4596B0FA5CA345EB049D3815079C84A4CCED`). Zero rebuilds or source/tooling/test/fixture edits executed. **Node `v24.22.3` is NOT browser evidence.**

### Registered coverage, method, tolerances, failure rules / actual tests and denominators

- **6-path matrix status (Paths 1–5 captured; Path 6 pending for a subsequent fresh chat):**

| # | Path | Full 105-case capture status | Parity / signature result |
|---|---|---|---|
| 1 | `Portable` | `captured` (`CTL01-CAP-PORTABLE-20270101-01`) | `105/105` exact match vs `stello-v3-signatures.txt` |
| 2 | `V3` | `captured` (`CTL01-CAP-V3-20270101-01`) | `105/105` exact match vs signatures AND `105/105` exact 7-field match vs `Portable` |
| 3 | `V4` | `captured` (`CTL01-CAP-V4-20270101-01`) | `105/105` exact match vs signatures AND `105/105` exact 7-field match vs `Portable` AND `V3` |
| 4 | `Managed FFI` | `captured` (`CTL01-CAP-MANAGED-FFI-20270101-01`) | `105/105` exact match vs signatures AND `105/105` exact 7-field match vs `Portable`, `V3`, AND `V4` |
| 5 | **`WASM ST`** | **CAPTURED (`CTL01-CAP-WASM-ST-20270101-01`)** | **`105/105` exact match vs signatures AND `105/105` exact 7-field match vs `Portable`, `V3`, `V4`, AND `Managed FFI`** |
| 6 | `WASM MT1` | `pending` | — |

- **Path 5 (`WASM ST`) primary 105-case cold 1t `hb19` capture (`wasm_st_r06par_fileA_cold_1t_hb19.json`):**
  - Canonical config: `path=wasm-st;eval=file:6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE;hb=19;t=1;sel=on;mpc=100;ybwc=on;state=cold` (`eval_mode = "file"`, `progress_callbacks = false`, `probes_during_pass = false`).
  - Pass window (UTC): `2027-01-01T11:42:59Z` → `2027-01-01T11:43:30Z` (`WALL_S = 31.390 s` process wall).
  - Verification checks (`ctl01_capture_check.py`):
    - `validate`: **PASS** (`rows=105`, `eligible=105`, `requested_isa=wasm-simd128`, `effective_isa=wasm-simd128`, `isa_match=true`, `isa_attestation_source=wasm_module_build_target`, `effective_threads=1`, `pool_workers_spawned=0`, `tt_payload_bytes=33554432`, `large_pages=false/false`, `large_pages_trial_probe_used=false`, `probes_during_pass=false`, `progress_callbacks=false`, loaded WASM SHA-256 `F1B0AB84B7FA1AC1A1580DDD1A1696F669EB223EE6F0936767516D6099BE32CE`).
    - `check-signatures`: **PASS** (`105/105` exact match vs `stello-v3-signatures.txt`).
    - `compare` (complete-set vs Path 1 `Portable`, Path 2 `V3`, Path 3 `V4`, Path 4 `Managed FFI`): **PASS** (`105/105` exact match across all 7 fields `['id', 'move', 'score', 'kind', 'depth', 'nodes', 'evaluations']` against every prior path).
  - Totals & separate outer pass timing (single cold pass only — **not** a multi-pass `R06-TIME` claim): `outer_elapsed_ms = 30,873.3906 ms` (`30,873,390,600 ns`), `sum_case_outer_elapsed_ns = 2,379,961,000 ns`, `sum_engine_elapsed_ns = 2,369,185,400 ns`, `total_nodes = 92,929,021`, `total_evaluations = 25,737,554`. Note that `outer_elapsed_ms` includes 104 per-case cold `engine.init(evalBytes, 19)` calls inside the pass loop (each re-parsing `stello-eval.bin` and re-initializing the 32 MiB TT), accounting for the ~28.5 s delta vs `sum_case_outer_elapsed_ns`.
  - Breakdown: `mid100` (`100` cases) `2,810,549` nodes, `2,004,818` evaluations, `247.2175 ms` outer (`236.8890 ms` engine); `ffo5` (`5` cases) `90,118,472` nodes, `23,732,736` evaluations, `2,132.7435 ms` outer (`2,132.2964 ms` engine):
    - `#40`: `a2 +38 Exact d=20 9,256,898 N 2,880,240 E 173.2753 ms` (outer `173.3798 ms`)
    - `#41`: `h4 +0 Exact d=22 11,128,544 N 3,145,856 E 242.1230 ms` (outer `242.2019 ms`)
    - `#42`: `g2 +6 Exact d=22 22,200,429 N 6,702,272 E 399.3848 ms` (outer `399.4806 ms`)
    - `#43`: `g3 -12 Exact d=23 39,622,524 N 8,698,944 E 1,097.9322 ms` (outer `1,097.9997 ms`)
    - `#44`: `d2 -14 Exact d=23 7,910,077 N 2,305,424 E 219.5811 ms` (outer `219.6815 ms`)

- **Per-instance attestation across all Path 5 (`WASM ST`) runs (`requested_isa = effective_isa = wasm-simd128`, `isa_attestation_source = wasm_module_build_target`, `tt_payload_bytes = 33,554,432 B`, `large_pages = false/false/false`, `large_pages_trial_probe_used = false`, `effective_threads = 1`, `pool_workers_spawned = 0`, `probes_during_pass = false`, `progress_callbacks = false` on all 5 runs):**

| Run (`WASM ST`) | `rows / elig` | `RSS` bytes (`before→create→pass`) | `wasm_linear_memory_bytes` (`before→init→pass`) | `nodes / evals` | `outer_ms` | `sum_case_ms` |
|---|---:|---|---|---:|---:|---:|
| `r06par` file-A cold | `105 / 105` | `88,891,392 → 301,207,552 → 526,925,824` | `16,777,216 → 247,922,688 → 441,974,784` | `92,929,021 / 25,737,554` | `30,873.3906` | `2,379.9610` |
| `embeddedA` cold | `6 / 6` | `70,066,176 → 273,276,928 → 277,090,304` | `16,777,216 → 238,747,648 → 238,747,648` | `20,476,986 / 6,092,205` | `442.0462` | `438.6696` |
| `cold` check file-A | `3 / 3` | `88,338,432 → 300,728,320 → 444,612,608` | `16,777,216 → 247,922,688 → 390,922,240` | `73,733 / 55,989` | `575.4838` | `11.6274` |
| `retained` check file-A | `3 / 3` | `88,395,776 → 300,634,112 → 304,803,840` | `16,777,216 → 247,922,688 → 247,922,688` | `26,531 / 19,891` | `8.5713` | `8.4507` |
| `boundary` file-A cold | `6 / 4` | `88,203,264 → 300,789,760 → 516,804,608` | `16,777,216 → 247,922,688 → 435,093,504` | `1,028 / 810` | `1,405.2897` | `7.0011` |

  Note: `cold` mode repeatedly invokes `engine.init(evalBytes, 19)` across cases, causing linear memory growth beyond initial allocation (`247,922,688 → 441,974,784` in the 105-case run), whereas `retained` mode stays flat at `247,922,688` bytes.

- **Compact verification subsets & cross-path comparison vs Paths 1–4 (`Portable`, `V3`, `V4`, `Managed FFI`):**
  - **File-A vs Embedded-A (`6` cases):** `eval_sha256 = null`, `eval_path = null`, `eval_bytes_length = null`, `eval_identity_note = "embedded_in_attested_binary"`; `WASM ST file-A` vs `WASM ST embedded-A` **`6/6` exact 7-field match** (`--subset-right`); `Portable`, `V3`, `V4`, and `Managed FFI` `embedded-A` vs `WASM ST embedded-A` each **`6/6` exact 7-field match**.
  - **Cold vs Retained (`3` cases):** `cold` searched `g01e48` at `26,002 N` twice and child `h5` at `21,729 N` (total `73,733 N / 55,989 E`); `retained` reused TT (`26,002 → 301 → 228 N`, total `26,531 N / 19,891 E`, identical moves/scores `c4 -81`, `h5 +81`); `Portable`, `V3`, `V4`, and `Managed FFI` vs `WASM ST` each **`3/3` exact 7-field match** on both `cold` and `retained`.
  - **Boundary & interrupted exclusion (`6` cases from derived `inputs/wasm_boundary_cases.tsv`, `4` eligible / `2` excluded):** `4/4` eligible (`pass_only`, `gameover_double_pass`, `forced_single_d10`, `forced_single_solve`) matched `Portable`, `V3`, `V4`, and `Managed FFI` identically across all 7 fields; `2/2` excluded (`interrupted_move_now` `move=b4 score=1443 Heuristic d=4 1024 N 808 E`, `cancelled_immediate` `move="" score=0 None d=0 0 N 0 E`) confirmed `eligible_for_parity = false` and matched `Portable`, `V3`, `V4`, and `Managed FFI` in both `completion_status` and fields.

- **Protocol exclusions (explicitly recorded):**
  1. `capture.mjs` does **not** expose `--selective`; selective-off (`5`-case subset) was **not run** on `WASM ST`.
  2. `capture.mjs` rejects `only_moves` masks in TSVs; `restricted_legal_c4` and `restricted_empty_err` were excluded from the derived `inputs/wasm_boundary_cases.tsv` (`780 B`, SHA-256 `A92521C0F92B14B922DE2E29389F473F12C5029938F0C5B306E09ED87259F2CD`).
  3. Node `v24.22.3` is **not** browser evidence (target browser & worker verification belongs to host `D` / `INT-05`).

### Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations

- **Immutable run folder (git-ignored):** `Stello.Cpp/out/ctl01-capture/CTL01-CAP-WASM-ST-20270101-01/` (`93,351 B` JSON artifacts, `780 B` derived TSV, `96,856 B` total incl. `manifest.json`).
- **Manifest:** `manifest.json` (`2,725 B`), SHA-256 `675A064F9E6482745E4179407E7F4B1E64B3CBE39A10497AE9E3E019E7B8EEAE`.

| Artifact (relative to run folder) | Bytes | Full SHA-256 |
|---|---:|---|
| `wasm_st_r06par_fileA_cold_1t_hb19.json` | `69,670` | `C97809606D5835FA394098061E9F19513B0F24792923595E9CE8949BF83D9EE3` |
| `wasm_st_subset_embeddedA_cold_1t_hb19.json` | `6,574` | `45F6EF989750D23C657F1AC67085C9DEBBB32F9B2650ECDD202968BF55F14712` |
| `wasm_st_subset_cold_1t_hb19.json` | `5,074` | `5DF500C8DE231F0EDCF75CA00BF136AA44B88CD3ADDD4D946F7980CF69C0976B` |
| `wasm_st_subset_retained_1t_hb19.json` | `5,080` | `C21613160A56B75A2CED7481B5BAA0EBE1CD9E7C415351D9818A35015A6B2876` |
| `wasm_st_boundary_fileA_cold_1t_hb19.json` | `6,953` | `189B2580BC1F035319D4AB1A1E49CD7974F73076483B03ED8AE6A6D59C95F5A9` |
| `inputs/wasm_boundary_cases.tsv` | `780` | `A92521C0F92B14B922DE2E29389F473F12C5029938F0C5B306E09ED87259F2CD` |

- **Absences, faults, invalidations:**
  - Path 6 (`WASM MT1`) full 105-case capture remains pending (`not run` in this chat).
  - Selective-off and `only_moves` boundary rows are excluded on `WASM ST` due to `capture.mjs` / WASM protocol limitations (documented above).
  - `CTL-01 / faults` and `CTL-01 / reconcile` remain pending; `REF` is **not** yet exited.
  - Zero new faults, mismatches, or invalidations encountered; pre-existing `Stello.Ggs.Tests` failures noted in `CTL01-PIN-20270101-01` were untouched and not rerun.

### Costs, exposures and slots: before, reserved, used, remaining / last good tuple

| Limit / resource | Before | Reserved | Used (`O-S-2027-01-01-06`) | Remaining |
|---|---|---|---|---|
| `O-S-2027-01-01-06` wall time | `30 m 00 s` | `30 m 00 s` | `~01 m 44 s` | `~28 m 16 s` (checkpoint closes here) |
| Additional scratch | `512 MiB` | `512 MiB` | `0.092 MiB` (`96,856 B` run folder) | `~511.91 MiB` |
| Rebuilds | `0` | `0` | `0` | `0` |
| Full 105-case cold pass (`WASM ST`) | `1` | `1` | `1` | `0` |
| Paid learning spend / `L07-CAP` | `0` / full cap | `0` | `0` | `0` / 100% untouched |
| `Training data/` & protected panels | untouched | `0` | `0` reads, `0` exposures | untouched |

- **Last good tuple:** Clean tracked core at `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5` + approved isolated capture tooling (`O-S-2027-01-01-02`) + incumbent `A` `6840E3C0...` + compatible `B-X` `29031377...` + Path 1 (`Portable`) `105/105` (`05825284...`) + Path 2 (`V3`) `105/105` (`B5B4E067...`) + Path 3 (`V4`) `105/105` (`8AF1BE01...`) + Path 4 (`Managed FFI`) `105/105` (`931CDA07...`) + Path 5 (`WASM ST`) `105/105` (`C9780960...`).

### Status / next missing checkpoint or eligible unit and prerequisites / owner stop

- **Status:** **`capture (Path 5 of 6: WASM ST) complete; Path 6 (WASM MT1) pending; REF not yet exited`**
- **Next missing checkpoint:** `CTL-01 / capture — Path 6 of 6 (WASM MT1)` in a **fresh chat** (followed by `faults` and `reconcile`).
- **Prerequisites & owner stop:** Separate `O-S` request authorizing Path 6 (`WASM MT1`) cold 1t `hb19` 105-case capture using `node Stello.Cpp/tests/wasm/capture.mjs --path wasm-mt1` against the staged `Stello.Net/Stello.Web/wwwroot/engine-mt/` package (and saving immutable artifacts under a new git-ignored run folder). Re-verify `bb5aa83`, `A`, `B-X`, WASM MT1 artifact digests, and prior capture digests before running.
- **Stop:** Stopping at `CTL-01 / capture (WASM ST)` handoff as instructed.



---

## CTL-01 / capture — Path 6 of 6 (WASM MT1) | 2027-01-01 | HOST-S

### Unit@instance / checkpoint / run ID / parent entry and input IDs + digests

- **Unit / checkpoint / run ID:** `CTL-01` / `capture` (Path 6 of 6: `WASM MT1`) / `CTL01-CAP-WASM-MT1-20270101-01`
- **Start / end (UTC):** `2027-01-01T11:49:46Z` → `2027-01-01T11:51:31Z` (`~01:45` wall through manifest write)
- **Parent execution tree:** `main` at `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5` plus **only** the approved isolated capture tooling from `O-S-2027-01-01-02` (`5` modified files: `Stello.Cpp/CMakeLists.txt`, `Stello.Cpp/src/cli/main.cpp`, `Stello.Cpp/tests/search_tests.cpp`, `Stello.Net/tools/Stello.Benchmark/Program.cs`, `Stello.Net/tools/Stello.Benchmark/StelloLibraryMatchPlayer.cs`; `5` untracked tooling files: `Stello.Cpp/src/cli/capture.hpp`, `Stello.Cpp/src/cli/capture.cpp`, `Stello.Cpp/tests/ctl01_capture_check.py`, `Stello.Cpp/tests/wasm/capture.mjs`, `Stello.Net/tools/Stello.Benchmark/CaptureCommands.cs`; plus this findings file).
- **Parent record & prior entries:** [stello-8-development-findings.md](stello-8-development-findings.md) on entry: `109,188 B`, SHA-256 `6E0A5D13BC6C26923B054F23570B25DA97DF5BCD03B7CD2BB611114665F9142D`; parent entries `CTL01-PIN-20270101-01` (`pin complete`), `CTL01-CAP-PORTABLE-20270101-01` (`Path 1 Portable captured 105/105`), `CTL01-CAP-V3-20270101-01` (`Path 2 V3 captured 105/105`), `CTL01-CAP-V4-20270101-01` (`Path 3 V4 captured 105/105`), `CTL01-CAP-MANAGED-FFI-20270101-01` (`Path 4 Managed FFI captured 105/105`), and `CTL01-CAP-WASM-ST-20270101-01` (`Path 5 WASM ST captured 105/105; Path 6 pending; REF not yet exited`).

| Pinned input / untouched binary / reused artifact | Bytes | Full SHA-256 (verified unchanged on entry) |
|---|---:|---|
| Capture driver `Stello.Cpp/tests/wasm/capture.mjs` | `20,304` | `9A2E9E192C1A4DF500D5C17A45C5C35FEB75F9755E80DCB89DA362B8437A36BA` |
| Worker `Stello.Cpp/tests/wasm/pool-worker.mjs` | `427` | `2F0B20B8B9D4F55F25F17541BA41B932F1250B386D955B9FC040EE72AF54B940` |
| Staged WASM MT1 `Stello.Net/Stello.Web/wwwroot/engine-mt/stello_wasm_bg.wasm` | `9,568,884` | `1ED3AF545EA5F5D93605EA0115351E509941B5F502329826A4AC9314B3C97A11` |
| Staged WASM MT1 glue `Stello.Net/Stello.Web/wwwroot/engine-mt/stello_wasm.js` | `10,543` | `9ABE286648142EFDDDA5F001B04E4596B0FA5CA345EB049D3815079C84A4CCED` |
| **A** [stello-eval.bin](../Stello.Net/Book/stello-eval.bin) | `9,154,938` | `6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE` |
| Untouched capture CLI `Stello.Cpp/build/clang-release/stello-cpp.exe` | `10,758,656` | `6119924A1D3C799E3CAF1418B8F9681438258F9803BAF067F7122094692D842F` |
| Untouched **`B-X`** `Stello.Cpp/ref/stello_engine_bx_bb5aa83.dll` | `10,045,440` | `29031377858AACBFDD2C976F7A696133090D7967E183F7E9FFFE8BEB3BBAE68D` |
| Untouched `windows-ffi` `Stello.Cpp/build/windows-ffi/stello_engine.dll` | `10,045,440` | `533BA83A9A64CC6A1A021E7EEAE6889C052364D607C410C04E788EEA36E5764E` |
| Untouched WASM ST `Stello.Net/Stello.Web/wwwroot/engine/stello_wasm_bg.wasm` | `9,534,031` | `F1B0AB84B7FA1AC1A1580DDD1A1696F669EB223EE6F0936767516D6099BE32CE` |
| Comparator `Stello.Cpp/tests/ctl01_capture_check.py` | `15,922` | `3831EF22775028675509F7477F72908C17A8270A702F8A1AC0F09405CC7A1304` |
| [stello-v3-signatures.txt](../Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt) (CRLF) | `11,929` | `F493152737FFFCDCBFC248325727E716AF1101B59A232CDC9B9C7A4D2F3F2C97` |
| [midgame.txt](../Stello.Net/tools/Stello.Benchmark/Data/midgame.txt) | `7,775` | `9FF82B2C89A1EF7254282D9217EAF175CC26400AF13871BDF7A4CDFAA185ADB9` |
| [ffo-40-59.txt](../Stello.Net/tools/Stello.Benchmark/Data/ffo-40-59.txt) | `3,368` | `D1E060FC576C6B764165B8C7F5424E5DC2B6073BEDAD55ED660219900531099B` |
| Path 1 `portable_r06par_fileA_cold_1t_hb19.json` | `65,595` | `05825284889DB4EB346209C7DEAA0E34B6116A327C16A87ED3545D81C17F7DBD` |
| Path 1 `portable_subset_embeddedA_cold_1t_hb19.json` | `6,508` | `DAA7B29FA7EFAEF0F311AB4DAFE23CD1FA6D867B5D493A54D0DBE339B28D869D` |
| Path 1 `portable_subset_cold_1t_hb19.json` | `4,793` | `FF2993CDB5BA74C874BDC5AC219A070258AA17813BE74C94FB32560682DF7D36` |
| Path 1 `portable_subset_retained_1t_hb19.json` | `4,795` | `EAC3BDDD726FA11A3721EFD46BC474F725A023C353EE4608E309C17E05B66C2E` |
| Path 1 `portable_boundary_fileA_cold_1t_hb19.json` | `7,748` | `B853F7507524F202B659B78AFBE0F3B13FBA6A8C5C9ECC00B289940C554E3865` |
| Path 2 `v3_r06par_fileA_cold_1t_hb19.json` | `64,881` | `B5B4E0677777FFCA854807BB5612CA76656643FBEF58610EE063882119EF8650` |
| Path 2 `v3_subset_embeddedA_cold_1t_hb19.json` | `6,432` | `0E0E716C4D16C7E042325002139F2633F1D2D0124099E72C0286926F40635DC8` |
| Path 2 `v3_subset_cold_1t_hb19.json` | `4,731` | `D0277DBEAD8FD00D7B85FE277D3D0DC2D52C13C8E0D08B0053A36B08DE6F46DB` |
| Path 2 `v3_subset_retained_1t_hb19.json` | `4,737` | `1DCF6CBE872F0966D5F38237398DC0998A4210961AEA58A11603A04F6EACE7FC` |
| Path 2 `v3_boundary_fileA_cold_1t_hb19.json` | `7,656` | `876578365387393275D56187F265FE60FA4B205F323444B4CDA639ABA38014F3` |
| Path 3 `v4_r06par_fileA_cold_1t_hb19.json` | `64,886` | `8AF1BE011BCDEF9C14F459BAA0F2CBECAAFF38DEF454A75A405AF633F8AC69E3` |
| Path 3 `v4_subset_embeddedA_cold_1t_hb19.json` | `6,429` | `958A67E891BCE572A9527F82504F37B2C2F08C5AB617EC592799480690F3AB53` |
| Path 3 `v4_subset_cold_1t_hb19.json` | `4,730` | `2E69FE42375F09985D64C50250311ADEF050D984A36BD3510514ADB5A50A52E9` |
| Path 3 `v4_subset_retained_1t_hb19.json` | `4,736` | `30B980E3BB8DCB69302889B0A053E2F3AB706A1756AB134FBCA9C231D6BE73BE` |
| Path 3 `v4_boundary_fileA_cold_1t_hb19.json` | `7,657` | `C2C7386D67D3AA1FC95C125C1E0FE3797192937169F367C9F8B131D18E1D999C` |
| Path 4 `managed_ffi_r06par_fileA_cold_1t_hb19.json` | `72,356` | `931CDA07713DC5C0A8BBB8B86CC66371BB5DC890AC48ADDD4D02DC4830989D47` |
| Path 4 `managed_ffi_subset_embeddedA_cold_1t_hb19.json` | `6,839` | `377EDA4F989E6C80F3CEF2A70ED3C5A3A7C512157C70D958A84CC6119E7C5A00` |
| Path 4 `managed_ffi_subset_cold_1t_hb19.json` | `5,260` | `677B39D78C5CDA2053C91AC340079A82E4F0749BCE52DFB0F1DFF15565CEDC9C` |
| Path 4 `managed_ffi_subset_retained_1t_hb19.json` | `5,271` | `F36CA30796CEDA626E74208249A1D5D558F84EEAA06DC827FF8A1BB0F52B28A5` |
| Path 4 `managed_ffi_boundary_fileA_cold_1t_hb19.json` | `8,548` | `48CB1BBD4CB6718CB0A3E039860AE9706ED1B1D93261D30C4A38CFF7E65779CA` |
| Path 5 `wasm_st_r06par_fileA_cold_1t_hb19.json` | `69,670` | `C97809606D5835FA394098061E9F19513B0F24792923595E9CE8949BF83D9EE3` |
| Path 5 `wasm_st_subset_embeddedA_cold_1t_hb19.json` | `6,574` | `45F6EF989750D23C657F1AC67085C9DEBBB32F9B2650ECDD202968BF55F14712` |
| Path 5 `wasm_st_subset_cold_1t_hb19.json` | `5,074` | `5DF500C8DE231F0EDCF75CA00BF136AA44B88CD3ADDD4D946F7980CF69C0976B` |
| Path 5 `wasm_st_subset_retained_1t_hb19.json` | `5,080` | `C21613160A56B75A2CED7481B5BAA0EBE1CD9E7C415351D9818A35015A6B2876` |
| Path 5 `wasm_st_boundary_fileA_cold_1t_hb19.json` | `6,953` | `189B2580BC1F035319D4AB1A1E49CD7974F73076483B03ED8AE6A6D59C95F5A9` |
| Reused `inputs/embedded_vs_file_subset.tsv` | `631` | `0DC95CA27ED702A4CA22682D0A70C0AA02297C9E26FB4732A49EBF92FC13DDA2` |
| Reused `inputs/retained_subset.tsv` | `381` | `63545650F78975A1857213E23ECE09DE698B867A903EE2034DE1B90A083E687D` |
| Reused `CTL01-CAP-WASM-ST-20270101-01/inputs/wasm_boundary_cases.tsv` | `780` | `A92521C0F92B14B922DE2E29389F473F12C5029938F0C5B306E09ED87259F2CD` |
| Source `inputs/boundary_cases.tsv` (unchanged) | `961` | `1B09C6DD8872F6A5BD86328C6719C4D58B6C5AB6E79DD3A33D3ACD5BBA3DFCF1` |

### Request and approvals / pin, host and active configuration / evidence and counterevidence

- **Owner approvals & scope:** `START-2027-01-01-01` (carried forward) + `O-S-2027-01-01-07` (read-only verification + cold 1t `hb19` full 105-case capture for Path 6 `WASM MT1` under Node on `HOST-S` using the already-staged `Stello.Net/Stello.Web/wwwroot/engine-mt/` package + compact file-A vs embedded-A, cold vs retained, and WASM-compatible boundary/interrupted checks + cross-path 7-field comparison against Paths 1–5: `Portable`, `V3`, `V4`, `Managed FFI`, and `WASM ST`; zero code edits, zero rebuilds, zero `Stello.Ggs.Tests` runs/edits, zero `Training data/` access, zero matches, zero multi-pass timing benchmarks, zero commits or pushes).
- **Host & active configuration:** `HOST-S` (`AMD Ryzen 7 7800X3D`, Windows `x86_64`, `logical_processors = 16`), Node `v24.22.3`; `node Stello.Cpp/tests/wasm/capture.mjs --path wasm-mt1` loading `Stello.Net/Stello.Web/wwwroot/engine-mt/stello_wasm_bg.wasm` (`SHA-256 1ED3AF545EA5F5D93605EA0115351E509941B5F502329826A4AC9314B3C97A11`, `engine_version = 7.0.0`, `engine_version_code = null`, `abi_version = null`), `stello_wasm.js` (`SHA-256 9ABE286648142EFDDDA5F001B04E4596B0FA5CA345EB049D3815079C84A4CCED`), and `Stello.Cpp/tests/wasm/pool-worker.mjs` (`SHA-256 2F0B20B8B9D4F55F25F17541BA41B932F1250B386D955B9FC040EE72AF54B940`). Zero rebuilds or source/tooling/test/fixture edits executed. **Node `v24.22.3` is NOT browser evidence.**

### Registered coverage, method, tolerances, failure rules / actual tests and denominators

- **6-path matrix status (all 6 paths captured — `630/630` rows across `Portable`, `V3`, `V4`, `Managed FFI`, `WASM ST`, `WASM MT1`; `faults` and `reconcile` remain pending; `REF` is NOT yet exited):**

| # | Path | Full 105-case capture status | Parity / signature result |
|---|---|---|---|
| 1 | `Portable` | `captured` (`CTL01-CAP-PORTABLE-20270101-01`) | `105/105` exact match vs `stello-v3-signatures.txt` |
| 2 | `V3` | `captured` (`CTL01-CAP-V3-20270101-01`) | `105/105` exact match vs signatures AND `105/105` exact 7-field match vs `Portable` |
| 3 | `V4` | `captured` (`CTL01-CAP-V4-20270101-01`) | `105/105` exact match vs signatures AND `105/105` exact 7-field match vs `Portable` AND `V3` |
| 4 | `Managed FFI` | `captured` (`CTL01-CAP-MANAGED-FFI-20270101-01`) | `105/105` exact match vs signatures AND `105/105` exact 7-field match vs `Portable`, `V3`, AND `V4` |
| 5 | `WASM ST` | `captured` (`CTL01-CAP-WASM-ST-20270101-01`) | `105/105` exact match vs signatures AND `105/105` exact 7-field match vs `Portable`, `V3`, `V4`, AND `Managed FFI` |
| 6 | **`WASM MT1`** | **CAPTURED (`CTL01-CAP-WASM-MT1-20270101-01`)** | **`105/105` exact match vs signatures AND `105/105` exact 7-field match vs `Portable`, `V3`, `V4`, `Managed FFI`, AND `WASM ST`** |

- **Path 6 (`WASM MT1`) primary 105-case cold 1t `hb19` capture (`wasm_mt1_r06par_fileA_cold_1t_hb19.json`):**
  - Canonical config: `path=wasm-mt1;eval=file:6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE;hb=19;t=1;sel=on;mpc=100;ybwc=on;state=cold` (`eval_mode = "file"`, `progress_callbacks = false`, `probes_during_pass = false`).
  - Pass window (UTC): `2027-01-01T11:49:49Z` → `2027-01-01T11:50:20Z` (`WALL_S = 31.578 s` process wall).
  - Verification checks (`ctl01_capture_check.py`):
    - `validate`: **PASS** (`rows=105`, `eligible=105`, `requested_isa=wasm-simd128`, `effective_isa=wasm-simd128`, `isa_match=true`, `isa_attestation_source=wasm_module_build_target`, `effective_threads=1`, `pool_workers_spawned=1` [`capture.mjs` spawns `Math.max(1, threads - 1)` idle pool worker(s) for `wasm-mt1`], `tt_payload_bytes=33554432`, `large_pages=false/false`, `large_pages_trial_probe_used=false`, `probes_during_pass=false`, `progress_callbacks=false`, loaded WASM SHA-256 `1ED3AF545EA5F5D93605EA0115351E509941B5F502329826A4AC9314B3C97A11`).
    - `check-signatures`: **PASS** (`105/105` exact match vs `stello-v3-signatures.txt`).
    - `compare` (complete-set vs Path 1 `Portable`, Path 2 `V3`, Path 3 `V4`, Path 4 `Managed FFI`, Path 5 `WASM ST`): **PASS** (`105/105` exact match across all 7 fields `['id', 'move', 'score', 'kind', 'depth', 'nodes', 'evaluations']` against every prior path).
  - Totals & separate outer pass timing (single cold pass only — **not** a multi-pass `R06-TIME` claim): `outer_elapsed_ms = 31,042.0357 ms` (`31,042,035,700 ns`), `sum_case_outer_elapsed_ns = 2,254,227,500 ns`, `sum_engine_elapsed_ns = 2,245,840,500 ns`, `total_nodes = 92,929,021`, `total_evaluations = 25,737,554`. Note that `outer_elapsed_ms` includes 104 per-case cold `engine.init(evalBytes, 19)` calls inside the pass loop (each re-parsing `stello-eval.bin` and re-initializing the 32 MiB TT), accounting for the ~28.8 s delta vs `sum_case_outer_elapsed_ns`.
  - Breakdown: `mid100` (`100` cases) `2,810,549` nodes, `2,004,818` evaluations, `245.3453 ms` outer (`237.2450 ms` engine); `ffo5` (`5` cases) `90,118,472` nodes, `23,732,736` evaluations, `2,008.8822 ms` outer (`2,008.5955 ms` engine):
    - `#40`: `a2 +38 Exact d=20 9,256,898 N 2,880,240 E 163.2455 ms` (outer `163.3010 ms`)
    - `#41`: `h4 +0 Exact d=22 11,128,544 N 3,145,856 E 233.4277 ms` (outer `233.4855 ms`)
    - `#42`: `g2 +6 Exact d=22 22,200,429 N 6,702,272 E 385.6097 ms` (outer `385.6655 ms`)
    - `#43`: `g3 -12 Exact d=23 39,622,524 N 8,698,944 E 1,023.7982 ms` (outer `1,023.8547 ms`)
    - `#44`: `d2 -14 Exact d=23 7,910,077 N 2,305,424 E 202.5144 ms` (outer `202.5755 ms`)

- **Per-instance attestation across all Path 6 (`WASM MT1`) runs (`requested_isa = effective_isa = wasm-simd128`, `isa_attestation_source = wasm_module_build_target`, `tt_payload_bytes = 33,554,432 B`, `large_pages = false/false/false`, `large_pages_trial_probe_used = false`, `effective_threads = 1`, `pool_workers_spawned = 1`, `probes_during_pass = false`, `progress_callbacks = false` on all 5 runs):**

| Run (`WASM MT1`) | `rows / elig` | `RSS` bytes (`before→create→pass`) | `wasm_linear_memory_bytes` (`before→init→pass`) | `nodes / evals` | `outer_ms` | `sum_case_ms` |
|---|---:|---|---|---:|---:|---:|
| `r06par` file-A cold | `105 / 105` | `106,217,472 → 317,612,032 → 544,731,136` | `33,554,432 → 248,971,264 → 443,023,360` | `92,929,021 / 25,737,554` | `31,042.0357` | `2,254.2275` |
| `embeddedA` cold | `6 / 6` | `86,982,656 → 289,095,680 → 294,121,472` | `33,554,432 → 239,796,224 → 239,796,224` | `20,476,986 / 6,092,205` | `417.1083` | `414.2624` |
| `cold` check file-A | `3 / 3` | `105,328,640 → 316,637,184 → 460,546,048` | `33,554,432 → 248,971,264 → 392,036,352` | `73,733 / 55,989` | `645.8589` | `10.8738` |
| `retained` check file-A | `3 / 3` | `105,328,640 → 316,690,432 → 320,307,200` | `33,554,432 → 248,971,264 → 248,971,264` | `26,531 / 19,891` | `7.2753` | `7.1371` |
| `boundary` file-A cold | `6 / 4` | `105,234,432 → 316,567,552 → 532,930,560` | `33,554,432 → 248,971,264 → 436,142,080` | `1,028 / 810` | `1,445.2670` | `4.9392` |

  Note: `cold` mode repeatedly invokes `engine.init(evalBytes, 19)` across cases, causing linear memory growth beyond initial allocation (`248,971,264 → 443,023,360` in the 105-case run), whereas `retained` mode stays flat at `248,971,264` bytes. Initial shared memory before `init` is `33,554,432` bytes (32 MiB) vs `16,777,216` bytes (16 MiB) for `WASM ST`.

- **Compact verification subsets & cross-path comparison vs Paths 1–5 (`Portable`, `V3`, `V4`, `Managed FFI`, `WASM ST`):**
  - **File-A vs Embedded-A (`6` cases):** `eval_sha256 = null`, `eval_path = null`, `eval_bytes_length = null`, `eval_identity_note = "embedded_in_attested_binary"`; `WASM MT1 file-A` vs `WASM MT1 embedded-A` **`6/6` exact 7-field match** (`--subset-right`); `Portable`, `V3`, `V4`, `Managed FFI`, and `WASM ST` `embedded-A` vs `WASM MT1 embedded-A` each **`6/6` exact 7-field match**.
  - **Cold vs Retained (`3` cases):** `cold` searched `g01e48` at `26,002 N` twice and child `h5` at `21,729 N` (total `73,733 N / 55,989 E`); `retained` reused TT (`26,002 → 301 → 228 N`, total `26,531 N / 19,891 E`, identical moves/scores `c4 -81`, `h5 +81`); `Portable`, `V3`, `V4`, `Managed FFI`, and `WASM ST` vs `WASM MT1` each **`3/3` exact 7-field match** on both `cold` and `retained`.
  - **Boundary & interrupted exclusion (`6` cases from reused `CTL01-CAP-WASM-ST-20270101-01/inputs/wasm_boundary_cases.tsv`, `4` eligible / `2` excluded):** `4/4` eligible (`pass_only`, `gameover_double_pass`, `forced_single_d10`, `forced_single_solve`) matched `Portable`, `V3`, `V4`, `Managed FFI`, and `WASM ST` identically across all 7 fields; `2/2` excluded (`interrupted_move_now` `move=b4 score=1443 Heuristic d=4 1024 N 808 E`, `cancelled_immediate` `move="" score=0 None d=0 0 N 0 E`) confirmed `eligible_for_parity = false` and matched `Portable`, `V3`, `V4`, `Managed FFI`, and `WASM ST` in both `completion_status` and fields.

- **Protocol exclusions (explicitly recorded):**
  1. `capture.mjs` does **not** expose `--selective`; selective-off (`5`-case subset) was **not run** on `WASM MT1`.
  2. `capture.mjs` rejects `only_moves` masks in TSVs; `restricted_legal_c4` and `restricted_empty_err` are excluded (reusing `CTL01-CAP-WASM-ST-20270101-01/inputs/wasm_boundary_cases.tsv`, `780 B`, SHA-256 `A92521C0F92B14B922DE2E29389F473F12C5029938F0C5B306E09ED87259F2CD`).
  3. Node `v24.22.3` is **not** browser evidence (target browser & worker verification belongs to host `D` / `INT-05`).

### Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations

- **Immutable run folder (git-ignored):** `Stello.Cpp/out/ctl01-capture/CTL01-CAP-WASM-MT1-20270101-01/` (`93,529 B` JSON artifacts, `96,010 B` total incl. `manifest.json`).
- **Manifest:** `manifest.json` (`2,481 B`), SHA-256 `FEDB1D38938E8569725F0D8F8E560FFDFD26960E31BBE53C92AA445013179B42`.

| Artifact (relative to run folder) | Bytes | Full SHA-256 |
|---|---:|---|
| `wasm_mt1_r06par_fileA_cold_1t_hb19.json` | `69,786` | `DCEC614BE14601FCDD573C8CB2A70EF342AB9CCC0EAF243AFE1FCEEC95AA1786` |
| `wasm_mt1_subset_embeddedA_cold_1t_hb19.json` | `6,590` | `82A0F33CC06CCC0A48416398E4E62957DD7BFE1ADE3A46408C129415534551FB` |
| `wasm_mt1_subset_cold_1t_hb19.json` | `5,088` | `5037609102E1A3503E15316D07D2FA2EB3BE31095AD95FD03A6F93DCF5F2036C` |
| `wasm_mt1_subset_retained_1t_hb19.json` | `5,094` | `90BBF160D5B87401F7A3E606B7FF0F4E60FDC38EBD8D0E11C3109F2F6A1F1611` |
| `wasm_mt1_boundary_fileA_cold_1t_hb19.json` | `6,971` | `89BFA54CD7B7DB1C8DA5184153D332D0F9A8B41A2E4FAE8E93E66F4959820C38` |
| `manifest.json` | `2,481` | `FEDB1D38938E8569725F0D8F8E560FFDFD26960E31BBE53C92AA445013179B42` |

- **Absences, faults, invalidations:**
  - All 6 registered capture paths are now complete (`630/630` rows captured and cross-path verified).
  - Selective-off and `only_moves` boundary rows are excluded on `WASM MT1` (as on `WASM ST`) due to `capture.mjs` / WASM protocol limitations (documented above).
  - `CTL-01 / faults` and `CTL-01 / reconcile` remain pending; `REF` is **not** yet exited.
  - Zero new faults, mismatches, or invalidations encountered; pre-existing `Stello.Ggs.Tests` failures noted in `CTL01-PIN-20270101-01` were untouched and not rerun.

### Costs, exposures and slots: before, reserved, used, remaining / last good tuple

| Limit / resource | Before | Reserved | Used (`O-S-2027-01-01-07`) | Remaining |
|---|---|---|---|---|
| `O-S-2027-01-01-07` wall time | `30 m 00 s` | `30 m 00 s` | `~01 m 45 s` | `~28 m 15 s` (checkpoint closes here) |
| Additional scratch | `512 MiB` | `512 MiB` | `0.092 MiB` (`96,010 B` run folder) | `~511.91 MiB` |
| Rebuilds | `0` | `0` | `0` | `0` |
| Full 105-case cold pass (`WASM MT1`) | `1` | `1` | `1` | `0` |
| Paid learning spend / `L07-CAP` | `0` / full cap | `0` | `0` | `0` / 100% untouched |
| `Training data/` & protected panels | untouched | `0` | `0` reads, `0` exposures | untouched |

- **Last good tuple:** Clean tracked core at `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5` + approved isolated capture tooling (`O-S-2027-01-01-02`) + incumbent `A` `6840E3C0...` + compatible `B-X` `29031377...` + Path 1 (`Portable`) `105/105` (`05825284...`) + Path 2 (`V3`) `105/105` (`B5B4E067...`) + Path 3 (`V4`) `105/105` (`8AF1BE01...`) + Path 4 (`Managed FFI`) `105/105` (`931CDA07...`) + Path 5 (`WASM ST`) `105/105` (`C9780960...`) + Path 6 (`WASM MT1`) `105/105` (`DCEC614B...`).

### Status / next missing checkpoint or eligible unit and prerequisites / owner stop

- **Status:** **`capture (Path 6 of 6: WASM MT1) complete; all 6 paths captured (630/630); faults and reconcile pending; REF not yet exited`**
- **Next missing checkpoint:** `CTL-01 / faults` in a **fresh chat** (followed by `CTL-01 / reconcile` and `REF` exit).
- **Prerequisites & owner stop:** Separate `O-S` request authorizing `CTL-01 / faults` (independent negative testing of the complete-set comparator and synthetic journal/analysis controls per [CTL-01](../Prompts/Developing%20Stello%208.0/CTL-01.md)). Re-verify `bb5aa83`, `A`, `B-X`, tooling, and all 6 capture manifests before running.
- **Stop:** Stopping at `CTL-01 / capture (WASM MT1)` handoff as instructed.



---

## CTL-01 / faults | 2027-01-01 | HOST-S

### Unit@instance / checkpoint / run ID / parent entry and input IDs + digests

- **Unit / checkpoint / run ID:** `CTL-01` / `faults` / `CTL01-FAULTS-20270101-01`
- **Start / end (UTC):** `2027-01-01T11:57:04Z` → `2027-01-01T12:01:30Z` (`~04:26` wall)
- **Parent execution tree:** `main` at `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5` plus **only** the approved isolated capture tooling from `O-S-2027-01-01-02` (`5` modified files: `Stello.Cpp/CMakeLists.txt`, `Stello.Cpp/src/cli/main.cpp`, `Stello.Cpp/tests/search_tests.cpp`, `Stello.Net/tools/Stello.Benchmark/Program.cs`, `Stello.Net/tools/Stello.Benchmark/StelloLibraryMatchPlayer.cs`; `5` untracked tooling files: `Stello.Cpp/src/cli/capture.hpp`, `Stello.Cpp/src/cli/capture.cpp`, `Stello.Cpp/tests/ctl01_capture_check.py`, `Stello.Cpp/tests/wasm/capture.mjs`, `Stello.Net/tools/Stello.Benchmark/CaptureCommands.cs`; plus this findings file). Verified unchanged before and after work.
- **Parent record & prior entries:** [stello-8-development-findings.md](stello-8-development-findings.md) on entry: `129,996 B`, SHA-256 `C712E78AD7DFAC0A82B5A16306D8F434F065207AA6D4F9134B6D327212354702`; parent entries `CTL01-PIN-20270101-01` (`pin complete`), `CTL01-CAP-PORTABLE-20270101-01` (`Path 1 Portable 105/105`), `CTL01-CAP-V3-20270101-01` (`Path 2 V3 105/105`), `CTL01-CAP-V4-20270101-01` (`Path 3 V4 105/105`), `CTL01-CAP-MANAGED-FFI-20270101-01` (`Path 4 Managed FFI 105/105`), `CTL01-CAP-WASM-ST-20270101-01` (`Path 5 WASM ST 105/105`), and `CTL01-CAP-WASM-MT1-20270101-01` (`Path 6 WASM MT1 105/105`; all 6 paths captured `630/630`; `faults` and `reconcile` pending; `REF` not yet exited).

| Registered input (all verified unchanged before and after work) | Bytes | Full SHA-256 |
|---|---:|---|
| Comparator `Stello.Cpp/tests/ctl01_capture_check.py` | `15,922` | `3831EF22775028675509F7477F72908C17A8270A702F8A1AC0F09405CC7A1304` |
| [stello-v3-signatures.txt](../Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt) (CRLF) | `11,929` | `F493152737FFFCDCBFC248325727E716AF1101B59A232CDC9B9C7A4D2F3F2C97` |
| **A** [stello-eval.bin](../Stello.Net/Book/stello-eval.bin) | `9,154,938` | `6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE` |
| Path 1 `portable_r06par_fileA_cold_1t_hb19.json` | `65,595` | `05825284889DB4EB346209C7DEAA0E34B6116A327C16A87ED3545D81C17F7DBD` |
| Path 2 `v3_r06par_fileA_cold_1t_hb19.json` | `64,881` | `B5B4E0677777FFCA854807BB5612CA76656643FBEF58610EE063882119EF8650` |
| Path 3 `v4_r06par_fileA_cold_1t_hb19.json` | `64,886` | `8AF1BE011BCDEF9C14F459BAA0F2CBECAAFF38DEF454A75A405AF633F8AC69E3` |
| Path 4 `managed_ffi_r06par_fileA_cold_1t_hb19.json` | `72,356` | `931CDA07713DC5C0A8BBB8B86CC66371BB5DC890AC48ADDD4D02DC4830989D47` |
| Path 5 `wasm_st_r06par_fileA_cold_1t_hb19.json` | `69,670` | `C97809606D5835FA394098061E9F19513B0F24792923595E9CE8949BF83D9EE3` |
| Path 6 `wasm_mt1_r06par_fileA_cold_1t_hb19.json` | `69,786` | `DCEC614BE14601FCDD573C8CB2A70EF342AB9CCC0EAF243AFE1FCEEC95AA1786` |
| Path 6 `manifest.json` | `2,481` | `FEDB1D38938E8569725F0D8F8E560FFDFD26960E31BBE53C92AA445013179B42` |

### Request and approvals / pin, host and active configuration / evidence and counterevidence

- **Owner approvals & scope:** `START-2027-01-01-01` (carried forward) + `O-S-2027-01-01-08` (synthetic/negative fault rehearsals on `HOST-S` ONLY — zero production/engine/search/fixture/capture-manifest edits, zero rebuilds of production binaries, zero `Stello.Ggs.Tests` runs/edits, zero `Training data/` access, zero matches, zero multi-pass timing benchmarks, zero commits or pushes).
- **Host & active configuration:** `HOST-S` (Windows `x86_64`), `Python 3.14.11`, `.NET SDK 10.0.405`. All synthetic copies, rehearsal scripts, logs, and `manifest.json` written strictly under git-ignored `Stello.Cpp/out/ctl01-faults/CTL01-FAULTS-20270101-01/`. Zero tracked files modified; zero prior-capture files touched; zero tooling patched (gaps reported verbatim as findings per policy).

### Registered coverage, method, tolerances, failure rules / actual tests and denominators

#### Track 1 — Complete-set comparator (`Stello.Cpp/tests/ctl01_capture_check.py`) fail-closed negative suite

38 synthetic cases (`1` positive control + `37` planted faults) derived strictly from an immutable copy of `portable_r06par_fileA_cold_1t_hb19.json`, each exercised across `validate` (bare, `vb`), `validate --expect-count 105 --expect-path portable --expect-eval-sha256 6840E3... --expect-isa portable --expect-large-pages true --expect-all-eligible` (`vs`), `check-signatures` (`cs`), and `compare` vs unmodified positive control (`cm`).

**Summary (`38` cases):** `1 PASS` (positive control), `12 CAUGHT_ALL` (exit `1` on all 4 modes), `21 CAUGHT_PARTIAL` (exit `1` on some modes, exit `0` on others — exposing conditional/subcommand gaps), `4 MISSED_GAP` (exit `0` on **all 4** modes).

| Case ID | Fault class / planted defect | Verdict | `vb` | `vs` | `cs` | `cm` | Exact diagnostic / gap detail |
|---|---|---|---:|---:|---:|---:|---|
| `F00_positive_control` | Unmodified copy (positive control) | **PASS** | `0` | `0` | `0` | `0` | All 4 subcommands `OK` (`105/105`, 7-field match) |
| `F01_missing_id` | Missing ID (104 rows, pass totals adjusted) | **CAUGHT_PARTIAL** | `0` | `1` | `1` | `1` | `vs`: `Expected 105 rows, got 104`; `cs`: `missing 1 keys`; `cm`: `missing in right (1)` |
| `F02_extra_id` | Extra ID (106 rows, pass totals adjusted) | **CAUGHT_PARTIAL** | `0` | `1` | `1` | `1` | `vs`: `Expected 105 rows, got 106`; `cs`/`cm`/`cm --subset-right` (exit `1`): `extra 1 keys` / `extra in right (1)` |
| `F03_duplicate_id` | Duplicate ID (row 1 duplicated as row 106) | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | All 4: `FAIL: Duplicate row key: ('midgame.txt', 'g01e48', 'depth=10', ...)` |
| `F04_row_id_vs_key_id_mismatch` | `row.id` tampered while `key.id` intact | **CAUGHT_PARTIAL** | `0` | `0` | `0` | `1` | **GAP:** `vb`/`vs`/`cs` miss `row.id != key.id`; caught only by `cm` (`left=('g01e48',...) right=('tampered_row_id',...)`) |
| `F05_zero_overlap_ids` | All 105 IDs renamed (`synth_001..105`) | **CAUGHT_PARTIAL** | `0` | `0` | `1` | `1` | `cs`: `zero overlap between capture and signatures`; `cm`: `zero overlap between left and right captures` |
| `F06a_eval_only_mismatch_adjusted` | Row 1 `evaluations += 1` (nodes equal, pass total adjusted) | **CAUGHT_PARTIAL** | `0` | `0` | `0` | `1` | **GAP in `cs`:** `stello-v3-signatures.txt` omits `evaluations`, so `cs` passes; **CAUGHT by `cm`** (`19647` vs `19648`) |
| `F06b_eval_only_mismatch_unadjusted` | Row 1 `evaluations -= 1` (pass total unadjusted) | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | All 4: `FAIL: pass.total_evaluations (25737554) != actual (25737553)` |
| `F07a_kind_mismatch` | Row 1 `kind` `"Heuristic"` → `"Exact"` | **CAUGHT_PARTIAL** | `0` | `0` | `1` | `1` | `cs`/`cm`: `FAIL: mismatch ('midgame.txt', 'g01e48', 'depth=10')` |
| `F07b_kind_invalid_enum` | Row 1 `kind = "BogusKind"` | **CAUGHT_PARTIAL** | `0` | `0` | `1` | `1` | **GAP in `vb`/`vs`:** invalid `kind` enum passes `validate`; caught by `cs`/`cm` |
| `F08_depth_mismatch` | Row 1 `depth` `10` → `9` (`key.limit="depth=10"`) | **CAUGHT_PARTIAL** | `0` | `0` | `1` | `1` | `vb`/`vs` do not cross-check `depth` vs `key.limit`; caught by `cs`/`cm` |
| `F09a_move_encoding_uppercase` | Row 1 `move` `"c4"` → `"C4"` | **CAUGHT_PARTIAL** | `0` | `0` | `1` | `1` | **GAP in `vb`/`vs`:** move syntax not validated standalone; caught by `cs`/`cm` |
| `F09b_move_encoding_invalid_square` | Row 1 `move` `"c4"` → `"z9"` | **CAUGHT_PARTIAL** | `0` | `0` | `1` | `1` | **GAP in `vb`/`vs`:** invalid square not validated standalone; caught by `cs`/`cm` |
| `F09c_move_encoding_coord_alias` | Row 1 `move` `"c4"` → `"4c"` | **CAUGHT_PARTIAL** | `0` | `0` | `1` | `1` | **GAP in `vb`/`vs`:** coordinate alias not validated standalone; caught by `cs`/`cm` |
| `F10a_score_units_centidisc_to_disc` | Row 1 `score` `-81` → `-1` | **CAUGHT_PARTIAL** | `0` | `0` | `1` | `1` | Caught by `cs`/`cm` (`-81` vs `-1`) |
| `F10b_score_sign_flip` | Row 1 `score` `-81` → `+81` | **CAUGHT_PARTIAL** | `0` | `0` | `1` | `1` | Caught by `cs`/`cm` (`-81` vs `81`) |
| `F10c_score_units_exact_centidisc_oob` | FFO `#40` (`Exact`) `score` `38` → `3800` | **CAUGHT_PARTIAL** | `0` | `0` | `1` | `1` | **GAP in `vb`/`vs`:** `Exact` score outside `[-64, 64]` passes `validate`; caught by `cs`/`cm` |
| `F11a_isa_match_false` | `effective_isa="v3"`, `isa_match=false` | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | All 4: `FAIL: attestation.isa_match must be true` |
| `F11b_isa_req_ne_eff_spoofed_match` | `requested_isa="portable" != effective_isa="v3"`, spoofed `isa_match=true` | **CAUGHT_PARTIAL** | `0` | `1` | `0` | `0` | **GAP:** caught ONLY by `vs` (`--expect-isa`); `vb`/`cs`/`cm` do not check `requested_isa == effective_isa` (when `!= "auto"`) |
| `F11c_isa_wrong_effective_for_path` | `path="portable"`, `requested_isa=effective_isa="v3"`, `isa_match=true` | **CAUGHT_PARTIAL** | `0` | `1` | `0` | `0` | **GAP:** caught ONLY by `vs` (`--expect-isa`); `vb`/`cs`/`cm` do not check `path` vs `effective_isa` |
| `F12a_eval_sha256_wrong_digest_only` | `eval_sha256` flipped (`...3AF`), `canonical` unchanged (`...3AE`) | **CAUGHT_PARTIAL** | `0` | `1` | `0` | `0` | **GAP:** caught ONLY by `vs` (`--expect-eval-sha256`); `vb`/`cs`/`cm` miss `eval_sha256` vs `canonical` AND left vs right `eval_sha256` |
| `F12b_eval_sha256_wrong_digest_consistent` | `eval_sha256` + `canonical` + row keys all `...3AF` (left is `...3AE`) | **CAUGHT_PARTIAL** | `0` | `1` | `0` | `0` | **GAP in `cm`:** `compare` returns exit `0` across differing `eval_sha256` values! Caught ONLY by `vs` (`--expect-eval-sha256`) |
| `F12c_eval_sha256_null_under_file_mode` | `eval_mode="file"`, `eval_sha256=null` | **CAUGHT_PARTIAL** | `0` | `1` | `0` | `0` | **GAP:** `vb`/`cs`/`cm` allow `eval_sha256=null` in `file` mode! Caught ONLY by `vs` (`--expect-eval-sha256`) |
| `F13a_partial_missing_rows_unadjusted` | 50 rows present, `pass.case_count=105` | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | All 4: `FAIL: pass.case_count (105) != len(rows) (50)` (+ `completed_count` / totals) |
| `F13b_partial_case_count_mismatch` | `pass.case_count=104` with 105 rows | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | All 4: `FAIL: pass.case_count (104) != len(rows) (105)` |
| `F13c_partial_non_contiguous_execution_order` | Row 50 `execution_order=51` | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | All 4: `FAIL: Row 50 execution_order=51 (expected 50)` |
| `F13d_partial_truncated_json_bytes` | File physically truncated at 50% of bytes | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | All 4: `json.decoder.JSONDecodeError` (exit `1`) |
| `F14a_fallback_interrupted_marked_eligible` | `interrupted_move_now` + `eligible_for_parity=true` | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | All 4: `FAIL: Row 1 status=interrupted_move_now must have eligible_for_parity == false` |
| `F14b_fallback_interrupted_marked_ineligible` | `interrupted_move_now` + `eligible_for_parity=false` (totals adjusted) | **CAUGHT_PARTIAL** | `0` | `1` | `1` | `1` | Allowed in bare `validate` (for boundary suites); rejected by `vs` (`--expect-all-eligible`), `cs`, `cm` |
| `F14c_progress_callbacks_true` | `configuration.progress_callbacks=true` | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | All 4: `FAIL: configuration.progress_callbacks must be false` |
| `F14d_probes_during_pass_true` | `configuration.probes_during_pass=true` | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | All 4: `FAIL: configuration.probes_during_pass must be false` |
| `F14e_large_pages_trial_probe_used_true` | `attestation.large_pages_trial_probe_used=true` | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | All 4: `FAIL: attestation.large_pages_trial_probe_used must be false` |
| `F15a_large_pages_drift_create_vs_pass` | `large_pages_after_create=true`, `after_pass=false` | **CAUGHT_PARTIAL** | `0` | `1` | `0` | `0` | **GAP:** caught ONLY by `vs` (`--expect-large-pages true`); `vb`/`cs`/`cm` do not check `after_create == after_pass` |
| `F15b_tt_payload_bytes_mismatch` | `tt_hash_bits=19`, `tt_payload_bytes=16777216` | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | All 4: `FAIL: TT payload mismatch: tt_hash_bits=19, tt_payload_bytes=16777216` |
| `F15c_tt_hash_bits_vs_config_drift` | `configuration.hash_bits=19`, `attestation.tt_hash_bits=18` (`16 MiB`) | **MISSED_GAP** | `0` | `0` | `0` | `0` | **UNCONDITIONAL GAP:** `validate_doc` never checks `att.tt_hash_bits == cfg.hash_bits` |
| `F15d_effective_threads_drift` | `cfg.threads=1`, `requested_threads=1`, `effective_threads=2` | **MISSED_GAP** | `0` | `0` | `0` | `0` | **UNCONDITIONAL GAP:** `validate_doc` never checks `effective_threads == requested_threads == cfg.threads` |
| `F15e_pool_workers_spawned_drift` | `pool_workers_spawned=4` on 1t `portable` | **MISSED_GAP** | `0` | `0` | `0` | `0` | **UNCONDITIONAL GAP:** `validate_doc` never validates `pool_workers_spawned` against path/threads |
| `F16_side_colour_field_unmodeled` | Extra `side_to_move="INVALID_COLOUR"` on row 1 | **MISSED_GAP** | `0` | `0` | `0` | `0` | **SCHEMA BOUNDARY:** `ctl01-capture-v1` has no side/colour field (`REQUIRED_ROW_KEYS` omits side); side flips caught only indirectly via result mismatch; colour pairing belongs to match journal/report |

#### Track 2 — Synthetic journal and analysis controls (`MatchJournal.cs`, `MatchReport.cs`, `BookMatch.cs`, `MatchCommands.cs`)

- **Targeted pure-synthetic unit tests executed (`--no-build -c Release`, `0` rebuilds, `0` games/matches played, `0` private data):**
  - `Egaroucid.Engine.Tests` (`10/10` PASSED, exit `0`, `0.67 s`): `MatchJournal_ResumeRejectsChangedSideLimits` (`2` cases), `MatchJournal_ResumeRejectsChangedStartPositions`, `MatchJournal_ResumeDropsOnlyAnIncompleteFinalLine`, `MatchJournal_ResumeRefusesAnEmptyLog`, `MatchReport_SeparatesOrdinaryDiscScoreFromFlagAdjustedOverrunScore`, `MatchReport_ComputesPairDiscSumOppositeAndDrawCases`, `MatchJournal_RoundTripsClockOverrunsAndLoadsLegacyV1RecordsWithoutThem`, `MatchResume_RejectsAChangedReferenceBeforeStartingAGame` (`2` cases, `runnerCalled == false`).
  - `Stello.Engine.Tests` (`1/1` PASSED, exit `0`, `0.52 s`): `BenchmarkTests.SideStats_SkipsMovesThatNeedNoSearch`.
  - Excluded `MatchResumeTests.Match_ResumesAfterOneGameAndWritesTheSameReportAsAnUninterruptedRun` (plays a 2-game `stello-v1` match; audited by source inspection to obey `0` matches).

- **Enforced vs Not-Yet-Implemented Matrix:**

| Control area | Current status | Enforced in existing code | Concrete gaps (NOT yet implemented) |
|---|---|---|---|
| **Pairing & colour** | `ENFORCED_IN_JOURNAL` / `GAP_IN_REPORT` | `MatchJournal.ValidateRecord` (`MatchJournal.cs:256-260`) rejects wrong `ColourB` for `GameNumber` `0`/`1` and `DiscsB` outside `[-64, 64]`; `MatchJournal.Pairs()` (`145-160`) emits pairs only when both `(i,0)` and `(i,1)` exist. | (1) `MatchPair` (`BookMatch.cs:81`) and `MatchReport.Of` (`MatchReport.cs:119`) do **not** validate `AFirst.ColourB != BFirst.ColourB`. (2) `MatchJournal.Pairs()` silently omits half-paired (missing-colour) starts without reporting an unpaired-slot / missing-colour fault count in `MatchReport`. |
| **Draw & flag/timeout scoring** | `ENFORCED_WITH_MINOR_LIMITATIONS` | `BookMatch.cs:58-65` scores `DiscsB == 0` as `0.5` and computes `FlagAdjustedPointsB` (`Overrun A → 1`, `Overrun B → 0`, `None → PointsB`); `MatchReport.Of` reports ordinary W/D/L, pair-disc sum, and flag-adjusted Elo/LOS separately (verified by `3/3` pure-synthetic tests). | `FirstOverrun` is tracked **only** under `TimeControlMode.TimePerGame` (`BookMatch.cs:376,390`), not `TimePerMove` overshoot; only first overrun is recorded (no `Both` enum state). |
| **Clustered / family-level vs naïve intervals** | `PARTIAL (PAIR-LEVEL)` / `GAP (FAMILY-LEVEL)` | `MatchReport.SummarizePairs` (`MatchReport.cs:102-117`) and `MatchSummary.Of` (`BookMatch.cs:91-110`) aggregate to start-pair means (`pairPointsB / 2`) rather than naïve `2N` independent games. | (1) **No ply-8 family / opening-cluster grouping** exists anywhere in `MatchGameRecord`, `MatchPair`, or `MatchReport`. On a synthetic 20-pair / 5-family clustered fixture (`mean = 0.7000`): naïve game-level 95% CI `[0.5650, 0.8350]` (`SE=0.0689`) and `MatchReport` pair-level 95% CI `[0.5201, 0.8799]` (`SE=0.0918`) **both falsely exclude `0.50`**, whereas family-clustered normal CI `[0.3570, 1.0000]` (`SE=0.1750`) and `t_{df=4}` CI `[0.2141, 1.0000]` do not. (2) Fixed normal `z = 1.96` with `StandardError = 0` when `N < 2` gives degenerate zero-width CI `[1.0, 1.0]` and `LOS = 1.0` on a single winning pair. |
| **Cost & exposure debits** | **`NOT_IMPLEMENTED_GAP`** | None (`0` matches for budget/exposure/debit/L07 across `Stello.Net/tools/Stello.Benchmark/*.cs`). | (1) No `L07-CAP` cost accounting (wall/core/GPU hours, games, attempts, scratch) or hard-stop gate. (2) No role/exposure ledger or protected/reserved panel debit enforcement. (3) `MatchCommands.Match` (`MatchCommands.cs:23`) defaults output to tracked `Plans/benchmark-results` without a private-output isolation guard. |
| **Exact missing-slot recovery / resume** | `PARTIALLY_ENFORCED` / `IDENTITY_GAPS` | Enforced in `MatchJournal.cs` & `BookMatch.cs:261-285` (verified by `9/9` synthetic tests): rejects changed side limits/settings, changed starts (`StartCount` + `StartsHash` + per-record `Start`), changed `EngineDllSha256`/`EvalASha256`/`EvalBSha256`, changed `stello-lib` path/bytes, empty log, corrupt non-final lines, duplicate `(StartIndex, GameNumber)` slots (`MatchJournal.cs:169,225`), and resumes only missing `(i,0)`/`(i,1)` slots. | (1) `MatchJournal.Load` (`186-194`) destructively truncates an incomplete final line **in-place** without quarantining the partial bytes. (2) `MatchRunSettings` omits host ID, CPU, effective ISA, `--workers`, per-instance large-page status, and TT payload bytes. (3) `eval=default` mismatch: `ResolveSideEvalSha256` (`MatchCommands.cs:745`) hashes `Data/stello-eval.bin` while `StelloSide` (`817`) executes embedded weights. (4) `EngineDllSha256` is `null` for non-current engines (`stello-v3..v6`, `edax`, `kuroobi`, `neural-reversi`, `egaroucid8-cpp`). (5) `--trace` (`MatchCommands.cs:57`) blindly appends without journal reconciliation, and line deletions prior to resume are not detected. |

### Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations

- **Immutable run folder (git-ignored):** `Stello.Cpp/out/ctl01-faults/CTL01-FAULTS-20270101-01/` (`46` files total incl. `38` synthetic JSONs under `comparator_cases/` + `7` scripts/logs/reports + `manifest.json`; `2,860,022 B` / `2.73 MiB` total).
- **Manifest:** `manifest.json` (`12,831 B`), SHA-256 `2AC9CBEDAAAB8CCA2542EAA13CCE958C223ABA69169925C2545735A6D7F2FB8A` (seals full SHA-256 digests of all 38 `comparator_cases/*.json` files and all registered inputs).

| Top-level artifact (relative to `Stello.Cpp/out/ctl01-faults/CTL01-FAULTS-20270101-01/`) | Bytes | Full SHA-256 |
|---|---:|---|
| `manifest.json` | `12,831` | `2AC9CBEDAAAB8CCA2542EAA13CCE958C223ABA69169925C2545735A6D7F2FB8A` |
| `comparator_faults_results.json` | `115,202` | `A4A427A64CA772D8158BB6A995C6F6367F9EC4B6A7AD293119166A2D73C56021` |
| `comparator_faults_summary.txt` | `28,996` | `7B63C66855932F44F9565313DE2B7B2CA127DA04B2E1484ED1E69B2A5530BFBE` |
| `journal_analysis_audit.json` | `7,439` | `DB057A8C9F92A759E5E2159500635462DB435623D33CC1E2EA5ED0932DEFD4C4` |
| `dotnet_synthetic_journal_tests.log` | `4,468` | `2ED50E944E650FF63AFA2A26325C50598529E79E962BBD82AB92BEF7EBDFB728` |
| `dotnet_synthetic_engine_tests.log` | `1,642` | `E3744FC7534B9D4B6F9285B7D875AA8C8469D96CE37B6493266FD27D7B6EF74D` |
| `run_comparator_faults.py` | `17,446` | `B3FA4F17ED1A0BBB9E51DBC5F41233FCE44E77CBC51AA04A9B8D425F711AC749` |
| `run_journal_analysis_audit.py` | `12,339` | `EB8B0BF97EB87324D6B8CB4A27FBAF7ECC6CE9B196C30FE206E9250EBEB609C6` |

- **Absences, faults, invalidations:**
  - **Comparator fail-open defects blocking `CTL-01` "all planted defects rejected" gate:** `Stello.Cpp/tests/ctl01_capture_check.py` failed to catch `F15c` (`tt_hash_bits != cfg.hash_bits`), `F15d` (`effective_threads != requested_threads/cfg.threads`), and `F15e` (`pool_workers_spawned` drift) across ALL 4 modes, and silently returned exit `0` in `compare` / bare `validate` / `check-signatures` on `F12a/b/c` (`eval_sha256` mismatch or `null` in `file` mode), `F15a` (`large_pages_after_create != after_pass`), `F11b/c` (`requested_isa != effective_isa` spoof / wrong ISA for path), `F04` (`row.id != key.id`), `F07b` (invalid `kind`), `F09a/b/c` (invalid move encoding), and `F10c` (`Exact` score out of `[-64, 64]`).
  - **Journal/analysis gaps blocking future match / blind-lock / paid-learning steps (not patched here):** Missing ply-8 family-clustered intervals, missing cost/exposure debit ledger, missing `MatchPair` colour-swap invariant and unpaired-slot reporting, in-place destructive tail truncation, missing host/ISA/workers/pages/TT attestation in `MatchRunSettings`, and `eval=default` hash-vs-embedded discrepancy.
  - **No invalidations of prior captures:** All 6 captured path JSONs (`630/630` rows) remain verified intact; note that the real captured files already satisfied `tt_hash_bits == cfg.hash_bits`, `effective_threads == requested_threads == cfg.threads`, `large_pages_after_create == after_pass`, and non-null `eval_sha256` matching `A` (`6840E3C0...`), so hardening `ctl01_capture_check.py` will NOT require re-capturing the 6 paths.

### Costs, exposures and slots: before, reserved, used, remaining / last good tuple

| Limit / resource | Before | Reserved | Used (`O-S-2027-01-01-08`) | Remaining |
|---|---|---|---|---|
| `O-S-2027-01-01-08` wall time | `30 m 00 s` | `30 m 00 s` | `~04 m 26 s` | `~25 m 34 s` (checkpoint closes here) |
| Additional scratch | `512 MiB` | `512 MiB` | `2.73 MiB` (`2,860,022 B`) | `~509.27 MiB` |
| Production rebuilds | `0` | `0` | `0` | `0` |
| Matches / multi-pass benchmarks | `0` | `0` | `0` | `0` |
| Paid learning spend / `L07-CAP` | `0` / full cap | `0` | `0` | `0` / 100% untouched |
| `Training data/` & protected panels | untouched | `0` | `0` reads, `0` exposures | untouched |

- **Last good tuple:** Clean tracked core at `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5` + approved isolated capture tooling (`O-S-2027-01-01-02`) + incumbent `A` `6840E3C0...` + compatible `B-X` `29031377...` + all 6 captured paths (`630/630` rows intact) + `CTL01-FAULTS-20270101-01` negative rehearsal record (`manifest.json` `2AC9CBED...`).

### Status / next missing checkpoint or eligible unit and prerequisites / owner stop

- **Status:** **`faults rehearsal complete — HOLD before CTL-01 / reconcile on comparator fail-open gaps; REF not yet exited`**
- **Next missing checkpoint / prerequisite before `CTL-01 / reconcile`:**
  1. **Scoped `O-S` tooling-fix + faults-rerun authorization** in a fresh chat to harden `Stello.Cpp/tests/ctl01_capture_check.py` (strictly fail-closed on `F15c`, `F15d`, `F15e`, `F12a/b/c`, `F15a`, `F11b/c`, `F04`, `F07b`, `F09a/b/c`, `F10c` across `validate`, `check-signatures`, and `compare`, with zero edits to production/engine/search/capture binaries or prior capture JSONs) and re-run the negative fault suite until all applicable planted defects are rejected.
  2. **Owner decision on Track 2 match-journal/analysis gaps:** either scope hardening of `MatchJournal`/`MatchReport` (family-clustered intervals, colour-pair & unpaired-slot checks, quarantine-before-truncate, full host/ISA/workers/pages/TT identity lock, cost/exposure debit ledger, private output path) before `CTL-01 / reconcile`, OR explicitly record an owner disposition deferring match-harness hardening as a hard prerequisite before the first match / `INT-05` / `INT-06` (since `CTL-01 / reconcile` and `CTL-02` public search profiles do not invoke `MatchJournal`/`MatchReport`).
  3. Only after comparator faults are closed (and Track 2 disposition is recorded) proceed to **`CTL-01 / reconcile`** (including `R06-PAR` full 6-path reconciliation, selective-off/retained/boundary closure, and `R06-TIME` null check if timing claims are desired) to exit `REF`.
- **Stop:** Stopping at `CTL-01 / faults` handoff as instructed.


## CTL-01 / faults (hardening + retest pass) | 2027-01-01 | HOST-S

### Unit@instance / checkpoint / run ID / parent entry and input IDs + digests

- **Unit / checkpoint / run ID:** `CTL-01` / `faults` / `CTL01-FAULTS-20270101-02`
- **Start / end (UTC):** `2027-01-01T12:14:31Z` → `2027-01-01T12:19:06Z` (`~04:35` wall)
- **Parent execution tree:** `main` at `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5` plus **only** the approved isolated capture tooling from `O-S-2027-01-01-02` (`5` modified tracked files + `5` untracked tooling files + this findings file). Under `O-S-2027-01-01-09`, **only** `Stello.Cpp/tests/ctl01_capture_check.py` and this findings file were modified; all `5` tracked files, all `4` other untracked tooling files, all binaries, fixtures, and all prior capture/fault folders remain byte-identical before and after work.
- **Parent record & prior entries:** [stello-8-development-findings.md](stello-8-development-findings.md) on entry: `154,396 B`, SHA-256 `C407479D6F8CDB513F8FF4BD7C1D146ECA387970F08DC8D8B12BA2739027C17B`; parent entries `CTL01-PIN-20270101-01`, `CTL01-CAP-PORTABLE-20270101-01`, `CTL01-CAP-V3-20270101-01`, `CTL01-CAP-V4-20270101-01`, `CTL01-CAP-MANAGED-FFI-20270101-01`, `CTL01-CAP-WASM-ST-20270101-01`, `CTL01-CAP-WASM-MT1-20270101-01` (`630/630` across all 6 paths), and `CTL01-FAULTS-20270101-01` (`HOLD` on comparator fail-open gaps; `manifest.json` `12,831 B`, SHA-256 `2AC9CBEDAAAB8CCA2542EAA13CCE958C223ABA69169925C2545735A6D7F2FB8A`).

| Registered input / edited tooling | Bytes | Full SHA-256 | Status |
|---|---:|---|---|
| Comparator `Stello.Cpp/tests/ctl01_capture_check.py` (pre-edit) | `15,922` | `3831EF22775028675509F7477F72908C17A8270A702F8A1AC0F09405CC7A1304` | Verified on entry |
| Comparator `Stello.Cpp/tests/ctl01_capture_check.py` (post-edit) | `27,921` | `15802F276310B2BE47592EFCFF39A25BA0F624F6BDB95FBE8E65044BFEA16509` | Hardened under `O-S-2027-01-01-09` |
| `CTL01-FAULTS-20270101-01/manifest.json` | `12,831` | `2AC9CBEDAAAB8CCA2542EAA13CCE958C223ABA69169925C2545735A6D7F2FB8A` | Unchanged before & after |
| [stello-v3-signatures.txt](../Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt) (CRLF) | `11,929` | `F493152737FFFCDCBFC248325727E716AF1101B59A232CDC9B9C7A4D2F3F2C97` | Unchanged before & after |
| **A** [stello-eval.bin](../Stello.Net/Book/stello-eval.bin) | `9,154,938` | `6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE` | Unchanged before & after |
| Path 1 `portable_r06par_fileA_cold_1t_hb19.json` | `65,595` | `05825284889DB4EB346209C7DEAA0E34B6116A327C16A87ED3545D81C17F7DBD` | Unchanged before & after |
| Path 2 `v3_r06par_fileA_cold_1t_hb19.json` | `64,881` | `B5B4E0677777FFCA854807BB5612CA76656643FBEF58610EE063882119EF8650` | Unchanged before & after |
| Path 3 `v4_r06par_fileA_cold_1t_hb19.json` | `64,886` | `8AF1BE011BCDEF9C14F459BAA0F2CBECAAFF38DEF454A75A405AF633F8AC69E3` | Unchanged before & after |
| Path 4 `managed_ffi_r06par_fileA_cold_1t_hb19.json` | `72,356` | `931CDA07713DC5C0A8BBB8B86CC66371BB5DC890AC48ADDD4D02DC4830989D47` | Unchanged before & after |
| Path 5 `wasm_st_r06par_fileA_cold_1t_hb19.json` | `69,670` | `C97809606D5835FA394098061E9F19513B0F24792923595E9CE8949BF83D9EE3` | Unchanged before & after |
| Path 6 `wasm_mt1_r06par_fileA_cold_1t_hb19.json` | `69,786` | `DCEC614BE14601FCDD573C8CB2A70EF342AB9CCC0EAF243AFE1FCEEC95AA1786` | Unchanged before & after |

### Request and approvals / pin, host and active configuration / evidence and counterevidence

- **Owner approvals & bounded scope:** `START-2027-01-01-01` (carried forward) + `O-S-2027-01-01-09` authorizing ONLY: (1) hardening `Stello.Cpp/tests/ctl01_capture_check.py` to close every fail-open gap from `CTL01-FAULTS-20270101-01`; (2) re-running the full 38-case synthetic negative suite + mixed-eval-mode checks strictly on temporary copies under git-ignored `Stello.Cpp/out/ctl01-faults/CTL01-FAULTS-20270101-02/`; (3) read-only re-validation of all existing captured JSONs across all 6 `CTL01-CAP-*` folders; and (4) appending this handoff. Zero edits to production/engine/search/C++/C#/WASM/fixture/prior-capture files, zero rebuilds, zero re-captures, zero `Stello.Ggs.Tests` runs/edits, zero `Training data/` access, zero matches, zero multi-pass timing benchmarks, zero commits or pushes.
- **Host & active configuration:** `HOST-S` (Windows `x86_64`), `Python 3.14.11`.
- **Comparator hardening implemented in [ctl01_capture_check.py](../Stello.Cpp/tests/ctl01_capture_check.py) (SHA-256 `15802F27...`):**
  1. **TT & thread/worker attestation consistency (`F15c`, `F15d`, `F15e`):** Enforce `attestation.tt_hash_bits == configuration.hash_bits` (plus `tt_payload_bytes == (1 << tt_hash_bits) * 64`), `attestation.requested_threads == configuration.threads`, `attestation.effective_threads == attestation.requested_threads`, and path-aware `pool_workers_spawned` (`max(1, effective_threads - 1)` for `wasm-mt1`; `effective_threads - 1` for all other paths).
  2. **Large-page policy stability (`F15a`):** Unconditionally require `bool` `large_pages_after_create == large_pages_after_pass` in `validate_doc`.
  3. **Path / ISA consistency (`F11b`, `F11c`):** Enforce `doc["path"] == configuration["path"]`; when `requested_isa != "auto"`, require `requested_isa == effective_isa`; enforce path-to-ISA mapping (`portable -> portable`, `v3 -> v3`, `v4 -> v4`, `wasm-st` / `wasm-mt1 -> wasm-simd128`; `managed-ffi` / `bx-ffi` allow `requested_isa == "auto"` or matching x86_64 tier with `effective_isa in {"portable", "v3", "v4"}`); reject unknown paths.
  4. **Eval mode & digest integrity (`F12a`, `F12b`, `F12c`, mixed-eval compare):** Enforce `eval_mode in {"file", "embedded"}`. Under `file` mode require a 64-hex `eval_sha256` matching the exact `;`-delimited canonical token `eval=file:<SHA256>` (case-insensitive hex). Under `embedded` mode accept either `eval_sha256=null` with canonical token `eval=embedded:embedded_in_attested_binary` (FFI/WASM embedded captures) OR a 64-hex `eval_sha256` matching `eval=embedded:<SHA256>` (native C++ CLI embedded captures, which hash embedded bytes in-memory). In `cmd_compare`, fail closed unless `eval_mode` and `eval_sha256` match unless `--allow-mixed-eval-mode` is passed (and even with `--allow-mixed-eval-mode`, reject differing non-null `eval_sha256` digests), and unconditionally require matching `tt_hash_bits`, `effective_threads`, `selective`, `probcut_percent`, `ybwc`, and `state`.
  5. **Row-level structural, domain, and strict-schema checks (`F04`, `F07a/b`, `F08`, `F09a/b/c`, `F10c`, `F16`):** Require exact `REQUIRED_ROW_KEYS` (rejecting unknown extra keys such as tampered `side_to_move`), `row["id"] == row["key"]["id"]`, `kind in {"Heuristic", "Exact", "WinLossDraw", "None"}`, lowercase `^[a-h][1-8]$` / `"pass"` / `""` (empty allowed only when `kind == "None"` or `completion_status != "completed"`), `int` score in `[-64, 64]` for `Exact` and `WinLossDraw`, non-negative `int` `empties` (`0..64`), `depth`, `nodes`, `evaluations`, and `depth == int(limit_depth)` for completed `Heuristic` rows whose `key.limit` is `depth=<N>`. Also catch `JSONDecodeError`/`ValueError` cleanly with exit `1`.
- **Track 2 owner disposition (explicitly recorded per `O-S-2027-01-01-09`):** Hardening of the match harness (`MatchJournal.cs`, `MatchReport.cs`, `BookMatch.cs`, `MatchCommands.cs`) — specifically ply-8 family-clustered intervals, `MatchPair` colour-swap & unpaired-slot reporting, quarantine-before-truncate in `MatchJournal.Load`, full host/ISA/workers/pages/TT identity lock in `MatchRunSettings`, `eval=default` hash-vs-embedded fix, `L07-CAP` / role exposure debit ledger, and private output isolation — is **explicitly DEFERRED as a mandatory blocking prerequisite BEFORE the first match / `INT-05` / `INT-06`**, and is **NOT blocking `CTL-01 / reconcile`** (which uses only the capture comparator and runs zero matches).

### Registered coverage, method, tolerances, failure rules / actual tests and denominators

#### 1. Track 1 — Hardened comparator 38-case synthetic negative suite (`CTL01-FAULTS-20270101-02`)

**Summary (`38` cases, `0` rebuilds, `0` re-captures):** `1 PASS` (`F00` positive control), **`29 CAUGHT_ALL`** (up from `12`), **`8 CAUGHT_PARTIAL`** (down from `21`; all `8` are inherently relational/reference-dependent or boundary-eligible flags), **`0 MISSED_GAP`** (down from `4`), **`0 FAIL`**. **All `37/37` planted defects exit `1` in `compare` (`cm=1`).**

| Case ID | Prior (`-01`) | New (`-02`) | `vb` | `vs` | `cs` | `cm` | Exact hardened diagnostic / rationale |
|---|---|---|---:|---:|---:|---:|---|
| `F00_positive_control` | PASS | **PASS** | `0` | `0` | `0` | `0` | All 4 modes `OK` (`105/105`, 7-field match) |
| `F01_missing_id` | CAUGHT_PARTIAL | **CAUGHT_PARTIAL** | `0` | `1` | `1` | `1` | Relational: 104 internally valid rows; caught by `vs` (`--expect-count 105`), `cs`, `cm` |
| `F02_extra_id` | CAUGHT_PARTIAL | **CAUGHT_PARTIAL** | `0` | `1` | `1` | `1` | Relational: 106 internally valid rows; caught by `vs`, `cs`, `cm`, `cm --subset-right` (`1`) |
| `F03_duplicate_id` | CAUGHT_ALL | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | `Duplicate row key` |
| `F04_row_id_vs_key_id_mismatch` | CAUGHT_PARTIAL | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | **CLOSED:** `Row 1 id ('tampered_row_id') != key.id ('g01e48')` |
| `F05_zero_overlap_ids` | CAUGHT_PARTIAL | **CAUGHT_PARTIAL** | `0` | `0` | `1` | `1` | Relational: 105 valid `synth_*` IDs; caught by `cs`/`cm` (`zero overlap`) |
| `F06a_eval_only_mismatch_adjusted` | CAUGHT_PARTIAL | **CAUGHT_PARTIAL** | `0` | `0` | `0` | `1` | Relational: `stello-v3-signatures.txt` omits evals; caught by `cm` (`19647` vs `19648`) |
| `F06b_eval_only_mismatch_unadjusted` | CAUGHT_ALL | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | `pass.total_evaluations (25737554) != actual (25737553)` |
| `F07a_kind_mismatch` | CAUGHT_PARTIAL | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | **CLOSED:** `Row 1 Exact score out of [-64, 64]: -81` |
| `F07b_kind_invalid_enum` | CAUGHT_PARTIAL | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | **CLOSED:** `Row 1 invalid kind: 'BogusKind'` |
| `F08_depth_mismatch` | CAUGHT_PARTIAL | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | **CLOSED:** `Row 1 Heuristic depth (9) != key.limit depth (10)` |
| `F09a_move_encoding_uppercase` | CAUGHT_PARTIAL | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | **CLOSED:** `Row 1 invalid move encoding: 'C4'` |
| `F09b_move_encoding_invalid_square` | CAUGHT_PARTIAL | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | **CLOSED:** `Row 1 invalid move encoding: 'z9'` |
| `F09c_move_encoding_coord_alias` | CAUGHT_PARTIAL | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | **CLOSED:** `Row 1 invalid move encoding: '4c'` |
| `F10a_score_units_centidisc_to_disc` | CAUGHT_PARTIAL | **CAUGHT_PARTIAL** | `0` | `0` | `1` | `1` | Relational: `-1` is valid Heuristic int; caught by `cs`/`cm` (`-81` vs `-1`) |
| `F10b_score_sign_flip` | CAUGHT_PARTIAL | **CAUGHT_PARTIAL** | `0` | `0` | `1` | `1` | Relational: `+81` is valid Heuristic int; caught by `cs`/`cm` (`-81` vs `81`) |
| `F10c_score_units_exact_centidisc_oob` | CAUGHT_PARTIAL | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | **CLOSED:** `Row 101 Exact score out of [-64, 64]: 3800` |
| `F11a_isa_match_false` | CAUGHT_ALL | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | `isa_match` + `requested_isa != effective_isa` + path-to-ISA |
| `F11b_isa_req_ne_eff_spoofed_match` | CAUGHT_PARTIAL | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | **CLOSED:** `ISA mismatch` + `Path-to-ISA mismatch` |
| `F11c_isa_wrong_effective_for_path` | CAUGHT_PARTIAL | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | **CLOSED:** `Path-to-ISA mismatch: path='portable' requires 'portable', got 'v3'` |
| `F12a_eval_sha256_wrong_digest_only` | CAUGHT_PARTIAL | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | **CLOSED:** `configuration.canonical eval token mismatch` (`...3AF` vs `...3AE`) |
| `F12b_eval_sha256_wrong_digest_consistent` | CAUGHT_PARTIAL | **CAUGHT_PARTIAL** | `0` | `1` | `0` | `1` | **CLOSED IN `cm`:** `eval_sha256 mismatch: left='...3AE' right='...3AF'`; also caught by `vs` |
| `F12c_eval_sha256_null_under_file_mode` | CAUGHT_PARTIAL | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | **CLOSED:** `eval_mode='file' requires a 64-hex eval_sha256, got None` |
| `F13a`–`F13d` (partial / truncated, 4 cases) | CAUGHT_ALL | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | All 4 caught (`case_count`, `execution_order`, `JSONDecodeError`) |
| `F14a`, `F14c`–`F14e` (fallback/flags, 4 cases) | CAUGHT_ALL | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | All 4 caught across all modes |
| `F14b_fallback_interrupted_marked_ineligible` | CAUGHT_PARTIAL | **CAUGHT_PARTIAL** | `0` | `1` | `1` | `1` | Intentional: bare `validate` permits boundary suites; rejected by `vs`, `cs`, `cm` |
| `F15a_large_pages_drift_create_vs_pass` | CAUGHT_PARTIAL | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | **CLOSED:** `Large-page policy drift: True != False` |
| `F15b_tt_payload_bytes_mismatch` | CAUGHT_ALL | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | `TT payload mismatch: tt_hash_bits=19, tt_payload_bytes=16777216` |
| `F15c_tt_hash_bits_vs_config_drift` | MISSED_GAP | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | **CLOSED:** `TT hash_bits mismatch: attestation.tt_hash_bits=18 != configuration.hash_bits=19` |
| `F15d_effective_threads_drift` | MISSED_GAP | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | **CLOSED:** `Thread count mismatch` + `Worker pool mismatch` |
| `F15e_pool_workers_spawned_drift` | MISSED_GAP | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | **CLOSED:** `Worker pool mismatch: path='portable' effective_threads=1 expects 0, got 4` |
| `F16_side_colour_field_unmodeled` | MISSED_GAP | **CAUGHT_ALL** | `1` | `1` | `1` | `1` | **CLOSED (schema boundary):** `Row 1 has unexpected extra keys: ['side_to_move']`; single-position search capture has no paired colour (paired colour lives in deferred Track 2 match harness) |

#### 2. Extra hardening & mixed-eval-mode verification (`9/9 PASS`)

- `M01` (exit `1`): default `compare` rejects `portable_r06par` (`file`) vs `portable_subset_embeddedA` (`embedded`) without `--allow-mixed-eval-mode`.
- `M02` (exit `0`): `compare --subset-right --allow-mixed-eval-mode` accepts `portable_r06par` vs `portable_subset_embeddedA` (`6/6` exact 7-field match).
- `M03` (exit `1`): default `compare` rejects `managed_ffi_r06par` (`file`) vs `managed_ffi_subset_embeddedA` (`embedded`, `eval_sha256=null`) without `--allow-mixed-eval-mode`.
- `M04` (exit `0`): `compare --subset-right --allow-mixed-eval-mode` accepts `managed_ffi_r06par` vs `managed_ffi_subset_embeddedA` (`6/6` exact 7-field match).
- `M05` (exit `1`): `compare --allow-mixed-eval-mode` STILL rejects differing non-null `eval_sha256` (`...3AE` vs `...3AF`).
- `M06` (exit `1`): `compare` rejects `state='cold'` vs `state='retained'`.
- `M07` (exit `1`): `compare` rejects `selective=True` vs `selective=False`.
- `M08` (exit `1`): `validate` rejects `eval_mode='embedded'` with tampered `eval=file:...` canonical token.
- `M09` (exit `1`): `validate` rejects `wasm-mt1` with `pool_workers_spawned=0` (expects `max(1, 1-1) = 1`).

#### 3. Read-only re-validation of ALL existing captures (`100% PASS`, `0` false positives, `0` re-captures)

- **`validate` across EVERY existing capture JSON under `Stello.Cpp/out/ctl01-capture/CTL01-CAP-*`:** **`39/39` PASSED, `0` FAILED** (`r06par`, `embeddedA`, `cold`, `retained`, `seloff`, `boundary`, and `smoke_*` across all 6 path folders; `--expect-all-eligible` on all `33` non-boundary captures, standard `validate` on all `6` boundary captures).
- **`check-signatures` across all 6 `r06par` captures:** **`6/6` PASSED** (`105/105` exact match each, `nodes=92,929,021`, `evals=25,737,554`).
- **Cross-path `compare` across ALL `15` unordered pairs of the 6 `r06par` captures:** **`15/15` PASSED** (`105/105` exact match across all 7 fields).
- **File-vs-embedded subset `compare` across all 6 paths:** **`6/6` PASSED** WITH `--subset-right --allow-mixed-eval-mode` (`6/6` exact 7-field match each), and **`6/6` REJECTED (fail-closed)** WITHOUT `--allow-mixed-eval-mode`.
- **Cross-path subset `compare` (`seloff` 3 pairs, `cold` 5 pairs, `retained` 5 pairs):** **`13/13` PASSED**.

### Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations

- **Immutable run folder (git-ignored):** `Stello.Cpp/out/ctl01-faults/CTL01-FAULTS-20270101-02/` (`47` files total incl. `40` synthetic JSONs under `comparator_cases/` + `6` scripts/reports + `manifest.json`; `2,994,889 B` / `2.86 MiB` total).
- **Manifest:** `manifest.json` (`13,275 B`), SHA-256 `29B2EAFB817709AA3E20AE0C706C654CD5BF202FAD8C2AB82EDC085D3ADAA2E5`.

| Top-level artifact (relative to `Stello.Cpp/out/ctl01-faults/CTL01-FAULTS-20270101-02/`) | Bytes | Full SHA-256 |
|---|---:|---|
| `manifest.json` | `13,275` | `29B2EAFB817709AA3E20AE0C706C654CD5BF202FAD8C2AB82EDC085D3ADAA2E5` |
| `comparator_faults_results.json` | `114,571` | `67E9A1E756DB1B8B60AECD05FCB4162B4B68EEAF282836F0812B2AC7780CADC1` |
| `comparator_faults_summary.txt` | `33,063` | `071BC18E3916AC8093B9BFD0755120E8D981ED3B63971AD2CF657DE147DDE5A3` |
| `existing_captures_revalidation.json` | `39,616` | `EB1FA23D0940CF74F13ABC2206DAF21F9B455533AEE743037349112426D403F8` |
| `existing_captures_revalidation.txt` | `18,978` | `27FE67EAFC584DFFD3CC1F12920CE0F3BEC545249C72848D97E39F20A4BAA6CB` |
| `run_comparator_faults.py` | `23,929` | `EE3D01F851B3119D13437C245AF5DAD025355C4FC00DB2114A8D30AB2E310955` |
| `run_existing_captures_revalidation.py` | `12,645` | `A74E369E36C4BFFE9DC0D53BB74D6274A05FFF6BDD612D555A4CB32455AD3F2A` |

- **Absences, faults, invalidations:** Zero open comparator fail-open gaps (`0/38` `MISSED_GAP`, `37/37` planted defects caught in `compare`, `9/9` extra checks passed, `39/39` real captures + `15/15` cross-path pairs + `6/6` embedded subsets + `13/13` cross-path subsets re-validated with `0` false positives and `0` invalidations). Track 2 match-harness hardening remains explicitly deferred as a mandatory blocking prerequisite before the first match / `INT-05` / `INT-06`.

### Costs, exposures and slots: before, reserved, used, remaining / last good tuple

| Limit / resource | Before | Reserved | Used (`O-S-2027-01-01-09`) | Remaining |
|---|---|---|---|---|
| `O-S-2027-01-01-09` wall time | `30 m 00 s` | `30 m 00 s` | `~04 m 35 s` | `~25 m 25 s` (checkpoint closes here) |
| Additional scratch | `512 MiB` | `512 MiB` | `2.86 MiB` (`2,994,889 B`) | `~509.14 MiB` |
| Production rebuilds / re-captures | `0` | `0` | `0` | `0` |
| Matches / multi-pass benchmarks | `0` | `0` | `0` | `0` |
| Paid learning spend / `L07-CAP` | `0` / full cap | `0` | `0` | `0` / 100% untouched |
| `Training data/` & protected panels | untouched | `0` | `0` reads, `0` exposures | untouched |

- **Last good tuple:** Clean tracked core at `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5` + approved isolated capture tooling (`O-S-2027-01-01-02`) with hardened comparator `Stello.Cpp/tests/ctl01_capture_check.py` (`15802F27...`, `O-S-2027-01-01-09`) + incumbent `A` `6840E3C0...` + compatible `B-X` `29031377...` + all 6 captured paths (`630/630` rows verified intact & re-validated) + `CTL01-FAULTS-20270101-02` (`manifest.json` `29B2EAFB...`).

### Status / next missing checkpoint or eligible unit and prerequisites / owner stop

- **Status:** **`CTL-01 / faults complete — PASS (comparator fail-open HOLD cleared; Track 2 match-harness hardening explicitly deferred before first match / INT-05 / INT-06; REF not yet exited)`**
- **Next missing checkpoint / eligible unit:** **`CTL-01 / reconcile`** in a fresh chat under a separate owner request and `O-S` grant to reconcile all 6 captured paths (`R06-PAR` `630/630`, selective-off, retained, boundary, and `B-X` vs `A` closure + `R06-TIME` null check if timing claims are desired) and exit `REF`.
- **Mandatory future blocking gate (deferred Track 2):** Before any match / `INT-05` / `INT-06`, complete and verify the deferred Track 2 match-harness hardening (`MatchJournal` / `MatchReport` / `BookMatch` / `MatchCommands`).
- **Stop:** Stopping at `CTL-01 / faults` (`CTL01-FAULTS-20270101-02`) handoff as instructed.


---

## CTL-01 / reconcile (REF exit) | 2027-01-01 | HOST-S

### Unit@instance / checkpoint / run ID / parent entry and input IDs + digests

- **Unit / checkpoint / run ID:** `CTL-01` / `reconcile` / `CTL01-RECON-20270101-01`
- **Issued immutable exit artifact ID:** **`REF-20270101-01`**
- **Start / end (UTC):** `2027-01-01T12:28:41Z` → `2027-01-01T12:33:30Z` (`~04 m 49 s` wall)
- **Parent execution tree:** `main` at `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`, submodule `external/GameShell` clean at `788d2d395d8282ce0ead7dc52d936f468bbab4b3`, plus **only** the approved isolated capture tooling (`5` modified tracked files + `5` untracked tooling files + this findings file). Verified byte-identical before and after work (`0` source/tooling/fixture/prior-capture edits, `0` rebuilds).
- **Parent record & prior entries:** [stello-8-development-findings.md](stello-8-development-findings.md) on entry: `174,591 B`, SHA-256 `EAF6FDC819A3163F23412510B010216975FFCBB49A3AAC4054F212CEA24631A6`; parent entries `CTL01-PIN-20270101-01`, `CTL01-CAP-PORTABLE-20270101-01`, `CTL01-CAP-V3-20270101-01`, `CTL01-CAP-V4-20270101-01`, `CTL01-CAP-MANAGED-FFI-20270101-01`, `CTL01-CAP-WASM-ST-20270101-01`, `CTL01-CAP-WASM-MT1-20270101-01`, `CTL01-FAULTS-20270101-01`, and `CTL01-FAULTS-20270101-02` (`PASS`).

| Verified prior pin / manifest (all verified intact before & after work: 30/30 direct, 44/44 capture inner, 91/91 fault inner, 7/7 staged) | Bytes | Full SHA-256 |
|---|---:|---|
| **`B-X`** `Stello.Cpp/ref/stello_engine_bx_bb5aa83.dll` | `10,045,440` | `29031377858AACBFDD2C976F7A696133090D7967E183F7E9FFFE8BEB3BBAE68D` |
| **Incumbent A** [stello-eval.bin](../Stello.Net/Book/stello-eval.bin) | `9,154,938` | `6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE` |
| [stello-v3-signatures.txt](../Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt) (CRLF) | `11,929` | `F493152737FFFCDCBFC248325727E716AF1101B59A232CDC9B9C7A4D2F3F2C97` |
| Hardened comparator [ctl01_capture_check.py](../Stello.Cpp/tests/ctl01_capture_check.py) | `27,921` | `15802F276310B2BE47592EFCFF39A25BA0F624F6BDB95FBE8E65044BFEA16509` |
| Path 1 `CTL01-CAP-PORTABLE-20270101-01/manifest.json` / `r06par` | `3,351` / `65,595` | `2FB92B90C312A90E5CD26FB00D0F8E950FB6D68864573A1B983788A0DA5B9B5D` / `05825284889DB4EB346209C7DEAA0E34B6116A327C16A87ED3545D81C17F7DBD` |
| Path 2 `CTL01-CAP-V3-20270101-01/manifest.json` / `r06par` | `2,420` / `64,881` | `FBFA0A32F02CD05F668FF8BAB165D4E1B31BF945D888EBA5F80DD80BBE0D4BEF` / `B5B4E0677777FFCA854807BB5612CA76656643FBEF58610EE063882119EF8650` |
| Path 3 `CTL01-CAP-V4-20270101-01/manifest.json` / `r06par` | `2,421` / `64,886` | `E7AFF1353A1A7349D894505C73CD879C4C80582DD979ABE1B00CCF44F21C260C` / `8AF1BE011BCDEF9C14F459BAA0F2CBECAAFF38DEF454A75A405AF633F8AC69E3` |
| Path 4 `CTL01-CAP-MANAGED-FFI-20270101-01/manifest.json` / `r06par` | `2,570` / `72,356` | `B6FD6CC5093018186C82F45D0A70376009FA44E1C775C5309267017A59799143` / `931CDA07713DC5C0A8BBB8B86CC66371BB5DC890AC48ADDD4D02DC4830989D47` |
| Path 5 `CTL01-CAP-WASM-ST-20270101-01/manifest.json` / `r06par` | `2,725` / `69,670` | `675A064F9E6482745E4179407E7F4B1E64B3CBE39A10497AE9E3E019E7B8EEAE` / `C97809606D5835FA394098061E9F19513B0F24792923595E9CE8949BF83D9EE3` |
| Path 6 `CTL01-CAP-WASM-MT1-20270101-01/manifest.json` / `r06par` | `2,481` / `69,786` | `FEDB1D38938E8569725F0D8F8E560FFDFD26960E31BBE53C92AA445013179B42` / `DCEC614BE14601FCDD573C8CB2A70EF342AB9CCC0EAF243AFE1FCEEC95AA1786` |
| `CTL01-FAULTS-20270101-01/manifest.json` | `12,831` | `2AC9CBEDAAAB8CCA2542EAA13CCE958C223ABA69169925C2545735A6D7F2FB8A` |
| `CTL01-FAULTS-20270101-02/manifest.json` | `13,275` | `29B2EAFB817709AA3E20AE0C706C654CD5BF202FAD8C2AB82EDC085D3ADAA2E5` |

### Request and approvals / pin, host and active configuration / evidence and counterevidence

- **Owner approvals & scope:** `START-2027-01-01-01` (carried forward) + `O-S-2027-01-01-10` (completing `O-S-2027-01-01-01` through `-10` lineage): authorizes ONLY (1) verifying tree, binaries, `B-X`, `A`, comparator, signatures, all 6 prior capture folders, and both fault folders remain intact; (2) running ONE read-only cold 1t `hb19` `r06par` capture pass (`105` cases) on compatible `B-X` via the existing built `Stello.Benchmark` (`--path bx-ffi --library Stello.Cpp/ref/stello_engine_bx_bb5aa83.dll --library-sha256 29031377... --eval-mode file --eval Stello.Net/Book/stello-eval.bin`, plus the 6-case `--eval-mode embedded` subset) saved under git-ignored `Stello.Cpp/out/ctl01-ref/CTL01-RECON-20270101-01/`; (3) full `R06-PAR` and coverage reconciliation using hardened `Stello.Cpp/tests/ctl01_capture_check.py`; and (4) sealing the immutable `REF-20270101-01` manifest and appending this handoff. Zero edits to source/tooling/fixture/prior-capture files, zero rebuilds, zero re-captures of Paths 1–6, zero `Stello.Ggs.Tests` runs, zero `Training data/` access, zero matches, zero commits or pushes.
- **Host & hardware coverage (`HOST-S` — zero simulated hardware):** `AMD Ryzen 7 7800X3D` (`8C/16T`, AVX2/BMI2/AVX-512VL/CD/DQ/BW/GFNI), Windows 11 `x86_64` (`Build 26300`), High Performance power plan, `clang++ 23.1.7`, `.NET SDK 10.0.405`, `emcc 7.0.5`, `Node v24.22.3`, `Python 3.14.11`. All 6 registered paths (`Portable`, `V3`, `V4`, `Managed FFI`, `WASM ST`, `WASM MT1`) plus `B-X` (`bx-ffi`) executed natively on `HOST-S` with zero hardware simulation. **Node `v24.22.3` is NOT browser evidence** (real browser ST/MT1/MT and real fallback-CPU hardware belong to host `D` / `INT-05`).
- **Explicit dispositions carried into `REF-20270101-01`:**
  1. **`R06-TIME` / timing claims:** **ZERO wall-time or speedup claims are made in `REF`.** `R06-TIME` A/A nulls and multi-pass timing baselines are explicitly **DEFERRED to `CTL-02`**. All `outer_elapsed_ms` values recorded below are strictly unbenchmarked diagnostic metadata.
  2. **Track 2 (`MatchJournal` / `MatchReport` / `BookMatch` / `MatchCommands`):** Carried forward from `O-S-2027-01-01-09` — explicitly **DEFERRED as a mandatory blocking prerequisite BEFORE the first match / `INT-05` / `INT-06`**, NOT blocking `REF` exit.
  3. **Pre-existing `Stello.Ggs.Tests` failures:** The 2 out-of-scope GGS/FlipSight UI client test failures noted in `CTL01-PIN-20270101-01` remain untouched and tracked for `INT-05` (zero impact on engine, search, FFI, Benchmark, Trainer, or WASM).

### Registered coverage, method, tolerances, failure rules / actual tests and denominators

#### 1. Direct `B-X` (`stello_engine_bx_bb5aa83.dll`) `R06-PAR` + Embedded-A capture (`CTL01-RECON-20270101-01`)

- **`bx_ffi_r06par_fileA_cold_1t_hb19.json` (`105/105` completed & eligible, UTC `2027-01-01T12:30:12Z` → `12:30:13Z`, process wall `2.340 s`):**
  - Canonical config: `path=bx-ffi;eval=file:6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE;hb=19;t=1;sel=on;mpc=100;ybwc=on;state=cold` (`progress_callbacks=false`, `probes_during_pass=false`, `large_pages_trial_probe_used=false`).
  - Loaded binary verified by OS module path & SHA-256: `Stello.Cpp/ref/stello_engine_bx_bb5aa83.dll` (`29031377858AACBFDD2C976F7A696133090D7967E183F7E9FFFE8BEB3BBAE68D`, `version 7.0.0`, `abi_version = 3`).
  - Totals: `total_nodes = 92,929,021`, `total_evaluations = 25,737,554` (`mid100`: `2,810,549 N / 2,004,818 E`; `ffo5`: `90,118,472 N / 23,732,736 E`); diagnostic-only `outer_elapsed_ms = 1,381.1730 ms` (`mid100` `142.5859 ms`, `ffo5` `1,237.0532 ms`: `#40` `a2 +38 Exact d=20 9,256,898 N 2,880,240 E`, `#41` `h4 0 Exact d=22 11,128,544 N 3,145,856 E`, `#42` `g2 +6 Exact d=22 22,200,429 N 6,702,272 E`, `#43` `g3 -12 Exact d=23 39,622,524 N 8,698,944 E`, `#44` `d2 -14 Exact d=23 7,910,077 N 2,305,424 E`).
- **`bx_ffi_subset_embeddedA_cold_1t_hb19.json` (`6/6` completed & eligible, UTC `2027-01-01T12:30:14Z`, process wall `0.666 s`):**
  - `eval_mode = "embedded"`, `eval_sha256 = null`, `eval_identity_note = "embedded_in_attested_binary"`, `total_nodes = 20,476,986`, `total_evaluations = 6,092,205`, `large_pages = true/true`, `PrivateUsage = 9,703,424 → 129,257,472 → 129,552,384 B`, diagnostic-only `outer_elapsed_ms = 245.8686 ms`.

#### 2. Full `R06-PAR` reconciliation (hardened `ctl01_capture_check.py`, `0` failures)

| Reconciliation check | Denominator | Result | Parity / field proof |
|---|---|---|---|
| `R06-PAR` strict `validate` (6 paths + `B-X`) | `7 / 7` (`735` rows) | **PASS** | `105/105` eligible per path; `630/630` across Paths 1–6 + `105/105` on `B-X` |
| `R06-PAR` `check-signatures` vs `stello-v3-signatures.txt` | `7 / 7` (`735` rows) | **PASS** | `105/105` exact match each (`0` missing, `0` extra, `0` dup, `0` mismatch; incl. zero-score ties `g12e42`, `g14e42`, FFO `#41`) |
| `R06-PAR` all unordered pairs among Paths 1–6 (`compare`) | `15 / 15` pairs | **PASS** | `105/105` exact match across all 7 fields `(id, move, score, kind, depth, nodes, evaluations)` (`92,929,021 N / 25,737,554 E`) |
| `R06-PAR` `B-X` vs each of Paths 1–6 (`compare`) | `6 / 6` pairs | **PASS** | `105/105` exact match across all 7 fields — `B-X` directly reproduces all 6 paths |
| File-A vs Embedded-A (`--subset-right --allow-mixed-eval-mode`) | `7 / 7` paths (`+ B-X`) | **PASS** | `6/6` exact 7-field match on all 7 paths; `7/7` **fail-closed** (exit `1`) without `--allow-mixed-eval-mode`; `21/21` cross-path embedded pairs exact `6/6` |
| Selective-off (`selective=false`, 5 cases) | `4 / 4` native+FFI (`6/6` pairs) | **PASS** | `5/5` exact 7-field match (`13,094,432 N / 4,206,919 E`; FFO `#40` `12,721,400 N` vs `9,256,898 N` `selective=on`, confirming non-trivial effect); `4/4` **fail-closed** vs `selective=on` |
| Cold vs Retained TT sensitivity (3 cases) | `6 / 6` paths (`15/15` cold + `15/15` ret pairs) | **PASS** | `cold == cold` (`73,733 N / 55,989 E`: `26,002 + 26,002 + 21,729`) across `6/6`; `retained == retained` (`26,531 N / 19,891 E`: `26,002 → 301 → 228`, identical moves/scores `c4 -81`, `h5 +81`) across `6/6`; `retained != cold` proves active TT reuse; `6/6` **fail-closed** `cold` vs `retained` compare |
| Boundary & interrupted/cancelled/error exclusion | `6 / 6` paths | **PASS** | `6/6` pass bare `validate`; `6/6` **rejected** by `--expect-all-eligible` (proving excluded rows cannot enter parity); exact 7-field match across all covered paths on every case |

- **Explicit coverage absences / protocol boundaries (recorded honestly):**
  - **Selective-off on `WASM ST` / `WASM MT1`:** Not supported (`capture.mjs` / WASM protocol does not expose `--selective`); covered on `4/4` native+FFI paths (`Portable`, `V3`, `V4`, `Managed FFI`). `B-X` selective-off was outside `O-S-2027-01-01-10` scope (and `B-X` shares bit-identical `.text`/`.rdata`/`.data` PE sections with `windows-ffi`).
  - **Restricted `only_moves` boundary cases on `WASM ST` / `WASM MT1`:** `restricted_legal_c4` and `restricted_empty_err` are excluded on WASM because `capture.mjs` rejects `only_moves` masks; covered on `4/4` native+FFI paths.
  - **Pass moves in `R06-PAR` vs boundary suite:** `midgame.txt` + FFO `#40..44` contain `0` root pass moves (`3` zero-score/tie positions: `g12e42`, `g14e42`, FFO `#41`); root pass & double-pass game-over are explicitly covered and reconciled across all `6/6` paths in the boundary suite below.

#### 3. Boundary & interrupted/cancelled/error reconciliation matrix (6/6 paths)

| Boundary case ID | Expected status | `eligible_for_parity` | Canonical fields (`move / score / kind / depth / N / E`) | Covered paths (exact match) | Explicit absence |
|---|---|---|---|---|---|
| `pass_only` | `completed` | `true` | `pass / 0 / None / 0 / 0 / 0` | `6/6` (all paths) | None |
| `gameover_double_pass` | `completed` | `true` | `pass / 0 / None / 0 / 0 / 0` | `6/6` (all paths) | None |
| `forced_single_d10` | `completed` | `true` | `h1 / 0 / None / 0 / 0 / 0` | `6/6` (all paths) | None |
| `forced_single_solve` | `completed` | `true` | `h1 / -48 / Exact / 1 / 4 / 2` | `6/6` (all paths) | None |
| `restricted_legal_c4` | `completed` | `true` | `c4 / -25 / Heuristic / 6 / 1462 / 1129` | `4/4` (`Portable`, `V3`, `V4`, `Managed FFI`) | `WASM ST/MT1` (`only_moves` unsupported) |
| `restricted_empty_err` | `error_no_legal_only_move` | **`false` (excluded)** | `"" / 0 / None / 0 / 0 / 0` | `4/4` (`Portable`, `V3`, `V4`, `Managed FFI`) | `WASM ST/MT1` (`only_moves` unsupported) |
| `interrupted_move_now` | `interrupted_move_now` | **`false` (excluded)** | `b4 / 1443 / Heuristic / 4 / 1024 / 808` | `6/6` (all paths) | None |
| `cancelled_immediate` | `cancelled` | **`false` (excluded)** | `"" / 0 / None / 0 / 0 / 0` | `6/6` (all paths) | None |

#### 4. Per-instance attestation matrix (`R06-PAR` runs — all 6 paths + `B-X`)

All `7/7` runs verified: `isa_match = true`, `tt_hash_bits = 19`, `tt_payload_bytes = 33,554,432 B` (`32 MiB`), `requested_threads = effective_threads = 1`, `large_pages_trial_probe_used = false`, `progress_callbacks = false`, `probes_during_pass = false`, `total_nodes = 92,929,021`, `total_evaluations = 25,737,554`.

| Path | Loaded binary SHA-256 (prefix) | `req → eff ISA` (`source`) | `thr / pool` | Large pages (`create/pass`) | OS threads (`b→c→p`) | `PrivateUsage` / RSS bytes (`before → create → pass`) | WASM linear mem (`b → i → p`) | `outer_ms` (diagnostic ONLY — NOT `R06-TIME`) |
|---|---|---|---|---:|---|---|---|---:|
| `portable` | `6119924A...` (`stello-cpp.exe`) | `portable → portable` (`dispatch_tier`) | `1 / 0` | `true / true` | `3→3→3` | `87,982,080 → 121,536,512 → 121,573,376` | `null` | `2,188.9505` |
| `v3` | `6119924A...` (`stello-cpp.exe`) | `v3 → v3` (`dispatch_tier`) | `1 / 0` | `true / true` | `3→3→3` | `87,998,464 → 121,552,896 → 121,589,760` | `null` | `1,442.7335` |
| `v4` | `6119924A...` (`stello-cpp.exe`) | `v4 → v4` (`dispatch_tier`) | `1 / 0` | `true / true` | `3→3→3` | `87,994,368 → 121,548,800 → 121,585,664` | `null` | `1,398.9084` |
| `managed-ffi` | `533BA83A...` (`stello_engine.dll`) | `auto → v4` (`cpuid_auto_abi3`) | `1 / 0` | `true / true` | `9→9→9` | `157,933,568 → 277,405,696 → 277,614,592` | `null` | `1,412.3059` |
| `wasm-st` | `F1B0AB84...` (`engine/*.wasm`) | `wasm-simd128 → wasm-simd128` (`build_target`) | `1 / 0` | `false / false` | `null` | `88,891,392 → 301,207,552 → 526,925,824` | `16.0 → 236.4 → 421.5 MiB` | `30,873.3906`\* |
| `wasm-mt1` | `1ED3AF54...` (`engine-mt/*.wasm`) | `wasm-simd128 → wasm-simd128` (`build_target`) | `1 / 1` | `false / false` | `null` | `106,217,472 → 317,612,032 → 544,731,136` | `32.0 → 237.4 → 422.5 MiB` | `31,042.0357`\* |
| **`bx-ffi`** | `29031377...` (`stello_engine_bx_bb5aa83.dll`) | `auto → v4` (`cpuid_auto_abi3`) | `1 / 0` | `true / true` | `9→9→9` | `154,660,864 → 274,173,952 → 274,178,048` | `null` | `1,381.1730` |

  \* On `wasm-st` and `wasm-mt1`, `outer_elapsed_ms` includes `104` per-case cold `engine.init(evalBytes, 19)` re-parses inside the pass (`sum_case_outer_ms = 2,379.9610 ms` ST / `2,254.2275 ms` MT1). Strictly diagnostic metadata; **no wall-time / speedup claim is made in `REF`**.

#### 5. Full `CTL-01` exit gate checklist (`REF-20270101-01`)

| Gate | Status | Evidence / lineage |
|---|---|---|
| 1. `pin` complete & tree/binary lineage clean | **PASS** | `CTL01-PIN-20270101-01`: `bb5aa83` clean builds (`clang-release`, `.NET -warnaserror`, `wasm-st`, `wasm-mt`), `ctest` `5/5`, ISA containment `0` leaks/`0` ZMM, `Stello.Engine.Tests` `593/593`, `Egaroucid.Engine.Tests` `161/161` (`8` legacy v3.0 skips), `Stello.Net.Tests` `133/133` (`1` isolated), Node WASM tests `20/20`; `B-X` vs `windows-ffi` `9/9` PE sections bit-identical. Tooling rebuilds in `CTL01-CAP-PORTABLE` verified clean (`ctest 5/5`, `593/593`, `20/20`). |
| 2. All 6 registered paths captured (`630/630`) | **PASS** | `CTL01-CAP-{PORTABLE,V3,V4,MANAGED-FFI,WASM-ST,WASM-MT1}-20270101-01` (`44/44` manifest inner files verified unchanged). |
| 3. Direct `B-X` `R06-PAR` parity (`105/105`) + embedded-A | **PASS** | `CTL01-RECON-20270101-01`: `bx-ffi` exact 7-field match vs signatures (`105/105`), vs all 6 paths (`6/6` × `105/105`), and vs embedded-A (`6/6`). |
| 4. `faults` — all planted comparator defects rejected | **PASS** | `CTL01-FAULTS-20270101-02`: hardened `ctl01_capture_check.py` (`15802F27...`) rejected `37/37` planted defects in `compare`, `0/38` `MISSED_GAP`, `9/9` extra checks passed, `39/39` prior captures re-validated with `0` false positives. |
| 5. `reconcile` — zero unexplained differences | **PASS** | `reconcile_report.json`: `0` failures across `7/7` `validate`, `7/7` signatures, `15/15` 6-path pairs, `6/6` `B-X` pairs, `7/7` file-vs-embedded (`21/21` cross-path), `4/4` selective-off (`6/6` pairs), `6/6` cold & retained (`30/30` pairs, active TT reuse verified), `6/6` boundary/interrupted exclusion checks. |
| 6. Per-instance attestation (no trial probe) | **PASS** | Live-instance `UsesLargePages` / `stello_engine_large_pages`, TT payload, threads, pool workers, ISA, private/linear memory attested on every run; `large_pages_trial_probe_used = false`, `progress_callbacks = false`, `probes_during_pass = false`. |
| 7. `R06-TIME` disposition explicit | **PASS** | Zero wall-time / speedup claims in `REF`; `R06-TIME` A/A nulls and multi-pass timing baselines explicitly deferred to `CTL-02`. |
| 8. Track 2 match-harness disposition explicit | **PASS** | `MatchJournal` / `MatchReport` / `BookMatch` / `MatchCommands` hardening explicitly deferred as a mandatory blocking prerequisite BEFORE the first match / `INT-05` / `INT-06` (not blocking `REF`). |
| 9. `HOST-S` native coverage & zero simulated hardware | **PASS** | All 6 paths + `B-X` executed natively on `HOST-S` (Ryzen 7 7800X3D); zero simulated hardware; Node explicitly distinguished from host `D` browser evidence (`INT-05`). |

### Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations

- **Formal immutable exit artifact ID:** **`REF-20270101-01`**
- **Immutable run folder (git-ignored):** `Stello.Cpp/out/ctl01-ref/CTL01-RECON-20270101-01/` (`5` files, `174,794 B` / `0.167 MiB` total incl. `manifest.json`).
- **Immutable `REF` manifest:** `Stello.Cpp/out/ctl01-ref/CTL01-RECON-20270101-01/manifest.json` (`15,670 B`), SHA-256 `66D72CBA9B4D8F07ECA6FD21AD5B84F6361176FFE341DAC824ACF6A3E22F9C57`.

| Artifact (relative to `Stello.Cpp/out/ctl01-ref/CTL01-RECON-20270101-01/`) | Bytes | Full SHA-256 |
|---|---:|---|
| `manifest.json` (`REF-20270101-01`) | `15,670` | `66D72CBA9B4D8F07ECA6FD21AD5B84F6361176FFE341DAC824ACF6A3E22F9C57` |
| `bx_ffi_r06par_fileA_cold_1t_hb19.json` | `71,758` | `D7FBD6EDDA3752AE4DA20F674DABF31D9845B5364C4881702AB9441925A8588F` |
| `bx_ffi_subset_embeddedA_cold_1t_hb19.json` | `6,741` | `34908648DE3A97367ED985A730E3EF01038D004ECF7A1E355D5BD6EE49B21874` |
| `reconcile_report.json` | `55,864` | `6086F65FD173668AA1207F6B26390722770DC2C4CF735038FC0D03BFDFDF0B62` |
| `run_reconcile.py` | `24,761` | `EC8C33E36CBFC828C60F905189FAD739A6398B46A0281AE8C680F64A0B892EC8` |

- **Absences, faults, invalidations:** Zero new faults, zero mismatches, zero invalidations. Explicit documented boundaries carried forward: WASM protocol lacks `--selective` and `only_moves` masks; Node is not browser evidence (`INT-05`); `R06-TIME` nulls deferred to `CTL-02`; Track 2 match-harness hardening deferred as mandatory blocker before first match / `INT-05` / `INT-06`; 2 pre-existing out-of-scope `Stello.Ggs.Tests` failures tracked for `INT-05`.

### Costs, exposures and slots: before, reserved, used, remaining / last good tuple

| Limit / resource | Before | Reserved | Used (`O-S-2027-01-01-10`) | Remaining |
|---|---|---|---|---|
| `O-S-2027-01-01-10` wall time | `30 m 00 s` | `30 m 00 s` | `~04 m 49 s` | `~25 m 11 s` (checkpoint & `CTL-01` close here) |
| Additional scratch | `512 MiB` | `512 MiB` | `0.167 MiB` (`174,794 B`) | `~511.83 MiB` |
| Rebuilds / re-captures of Paths 1–6 | `0` | `0` | `0` | `0` |
| `B-X` captures (`r06par` + optional `embeddedA`) | `1` + `1` opt | `1` + `1` opt | `1` (`105` cases) + `1` (`6` cases) | `0` |
| Matches / multi-pass timing benchmarks | `0` | `0` | `0` | `0` |
| Paid learning spend / `L07-CAP` | `0` / full cap | `0` | `0` | `0` / 100% untouched |
| `Training data/` & protected panels | untouched | `0` | `0` reads, `0` exposures | untouched |

- **Last good tuple (`REF-20270101-01`):** Clean tracked core at `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5` + approved isolated capture tooling (`O-S-2027-01-01-02`, comparator hardened under `O-S-2027-01-01-09` `15802F27...`) + incumbent `A` `6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE` + compatible `B-X` `29031377858AACBFDD2C976F7A696133090D7967E183F7E9FFFE8BEB3BBAE68D` + reconciled `R06-PAR` across all 6 paths (`630/630`) and `B-X` (`105/105`) + `CTL01-FAULTS-20270101-02` (`PASS`) + sealed `REF-20270101-01` manifest `66D72CBA9B4D8F07ECA6FD21AD5B84F6361176FFE341DAC824ACF6A3E22F9C57`.

### Status / next missing checkpoint or eligible unit and prerequisites / owner stop

- **Status:** **`CTL-01 COMPLETE — REF EXITED (REF-20270101-01)`**
- **Eligible next units (in a fresh chat, under separate owner request & stops — NOT started here):**
  - **`CTL-02` (Incumbent workloads)** on `HOST-S` (or separately pinned `HOST-B`) under a new bounded `O-S` grant (including `R06-TIME` A/A nulls before any timing claim).
  - **`CTL-03` (Blind inventory)** remains independent on `HOST-T` under custodian `O-T` (`INV`).
  - **`CTL-04` (Stream and truth)** becomes eligible only once **both** `REF-20270101-01` and `CTL-03` `INV` exist, under `O-S` + `O-T`.
- **Mandatory future blocking gates carried forward:**
  1. Complete and verify deferred Track 2 match-harness hardening (`MatchJournal` / `MatchReport` / `BookMatch` / `MatchCommands`) BEFORE the first match / `INT-05` / `INT-06`.
  2. Complete `R06-TIME` A/A nulls in `CTL-02` before any wall-time or speedup claim.
  3. Complete real browser ST/MT1/MT and real fallback-CPU hardware verification on host `D` (plus resolve/disposition the 2 pre-existing `Stello.Ggs.Tests` failures) at `INT-05`.
- **Stop:** Stopping at the `CTL-01 / reconcile (REF exit)` handoff (`REF-20270101-01`) as instructed. Do NOT start `CTL-02`, `CTL-03`, or `CTL-04`.


---

## CTL-02 / truth | 2027-01-01 | HOST-S

### Unit@instance / checkpoint / run ID / parent entry and input IDs + digests

- **Unit / checkpoint / run ID:** `CTL-02` / `truth` / `CTL02-TRUTH-20270101-01`
- **Start / end (UTC):** `2027-01-01T12:43:35Z` → `2027-01-01T13:11:00Z` (`1,645.07 s` / `27.42 min` total wall, incl. one clean restart of Step 5B to switch `e >= 25` oracles to fresh-process `8t` `h24`)
- **Parent execution tree:** `main` at `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`, submodule `external/GameShell` clean at `788d2d395d8282ce0ead7dc52d936f468bbab4b3`, plus **only** the approved isolated `CTL-01` capture tooling (`5` modified tracked + `5` untracked tooling files + this findings file). Verified byte-identical before and after work (`PIN_RECHECK_FAILS=0`, `0` production source/eval/FFI/WASM/Trainer/fixture/`CTL-01` edits, `0` production rebuilds).
- **Parent record & `REF` pin (verified unchanged before and after work):**

| Pinned artifact | Bytes | Full SHA-256 |
|---|---:|---|
| [stello-8-development-findings.md](stello-8-development-findings.md) (pre-append) | `196,912` | `0EBE0831E764A9D161D95E0A2AD0994BD6AB8CAD6C6078AFCF40EFC0D5D7B97C` |
| `REF-20270101-01` `Stello.Cpp/out/ctl01-ref/CTL01-RECON-20270101-01/manifest.json` | `15,670` | `66D72CBA9B4D8F07ECA6FD21AD5B84F6361176FFE341DAC824ACF6A3E22F9C57` |
| **`B-X`** `Stello.Cpp/ref/stello_engine_bx_bb5aa83.dll` | `10,045,440` | `29031377858AACBFDD2C976F7A696133090D7967E183F7E9FFFE8BEB3BBAE68D` |
| **Incumbent A** [stello-eval.bin](../Stello.Net/Book/stello-eval.bin) | `9,154,938` | `6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE` |
| [ffo-40-59.txt](../Stello.Net/tools/Stello.Benchmark/Data/ffo-40-59.txt) | `3,368` | `D1E060FC576C6B764165B8C7F5424E5DC2B6073BEDAD55ED660219900531099B` |
| `Stello.Cpp/build/clang-release/stello-cpp.exe` | `10,758,656` | `6119924A1D3C799E3CAF1418B8F9681438258F9803BAF067F7122094692D842F` |
| `Stello.Net/tools/Stello.Benchmark/bin/Release/net10.0/Stello.Benchmark.exe` | `162,816` | `A4DDE84907BC1B1CBF6A06DCEDA825FA0994149CF2CF4D6234C21FA3B5046228` |
| `Stello.Net/tools/Stello.Benchmark/bin/Release/net10.0/Stello.Benchmark.dll` | `303,104` | `7A708527524530193303B8FA867147ACFDBD8B311428100C3FF2716EA5155296` |
| [endgame-random-low.txt](../Stello.Net/tools/Stello.Benchmark/Data/endgame-random-low.txt) | `77,626` | `E79A91F31E848E6C27123885DBBB5475317AFEC606AB3AEB1DD042764900A4F4` |
| [endgame-random.txt](../Stello.Net/tools/Stello.Benchmark/Data/endgame-random.txt) | `39,257` | `E3B962BCDF288BB0AC9BFAE46377DBA07CFCA59F9EB455620915E4F5505F0E80` |
| [endgame-random-pass.txt](../Stello.Net/tools/Stello.Benchmark/Data/endgame-random-pass.txt) | `23,469` | `42BFCB7EB1BAA3F2461950AB5DA00DF05BA94C09D9B35B8A95D5B52544A0772E` |

### Request and approvals / pin, host and active configuration / evidence and counterevidence

- **Approvals & scope:** `START-2027-01-01-01` (carried forward) + `O-S-2027-01-01-11` (`CTL-02 / truth` only on `HOST-S`; finite limits: `45 min` wall, `1 GiB` additional scratch, `0` production engine/search edits, `0` matches, `0` `Stello.Ggs.Tests` runs/edits, `0` `Training data/` access, `0` wall-time/speedup claims, `0` tuning, `0` commits/pushes, `L07-CAP` untouched).
- **Active configuration & host:** `HOST-S` (`AMD Ryzen 7 7800X3D`, `8C/16T`, Windows 11 `x86_64`, `clang++ 23.1.7`, Python `3.14.11`). One heavy workload executed at a time. All isolated driver scripts, standalone oracle source/binary, frozen matrix TSVs/JSONs, Stello/`B-X` captures, per-oracle JSONL caches, and manifest live solely under git-ignored `Stello.Cpp/out/ctl02-base/CTL02-TRUTH-20270101-01/`.
- **Wall-time & `R01-BYTES` dispositions:** **Zero wall-time or speedup claims are made in `CTL-02 / truth`.** `R06-TIME` A/A nulls and multi-pass timing baselines belong to `CTL-02 / wall`. No cross-engine equal-hash-bytes assumption was made: Stello `hb=19` = `32 MiB` (`64 B/slot`); EG8 `hb=20/24` = `32/512 MiB` (`32 B/entry`, 4-way 128 B bucket); Edax `-h 21/24` = `48/384 MiB` main + `6/48 MiB` PV & shallow = `54/432 MiB` before extras (`24 B/entry`, `16 B` board + `8 B` data); `neural-reversi --hash-size` is directly in MiB; Kuroobi GTP uses fixed `64+128 MiB`.
- **`EGAROUCID8_*` override scope:** Verified `EGAROUCID8_RUNNER` and `EGAROUCID8_RESOURCES` configure `Stello.Benchmark` **only**, not `Stello.Trainer` (`GenerateA1Command.cs:1924` resolves fixed paths).
- **Evidence & counterevidence (restart note):** An initial `1t hb=20` EG8 run over all unrestricted roots (incl. FFO `#56..#59`) projected beyond the `45 min` ceiling (`283 s` CPU / `580 s` wall on PID `28136` without finishing hard FFO roots) and was cleanly cancelled (`0` orphan processes). After probing `8t` `h24` (`ffo50`/`ffo55`/`ffo58` solved in `1.95–17.90 s` Edax, `2.08–15.07 s` EG8), Step 5B reused the 10 verified Step 5A captures and certified `e >= 25` with fresh-process-per-position `8t` `h24` nonselective exact solves, finishing cleanly with `0` conflicts and `0` censored cases in `27.42 min` total wall.

#### Pinned Local Exact Solver Inventory (`oracle_inventory.json`)

| Oracle | Role | Binary (`bytes` / SHA-256) | Loaded resources (`bytes` / SHA-256) | Reset / coordinate / nonselectivity proof |
|---|---|---|---|---|
| **Standalone Exhaustive** (`exhaustive_oracle.cpp`) | Primary exhaustive (`e <= 13`) | `exhaustive_oracle.exe` (`308,224` / `21EBE4A376323915ACC99232C5DFF5191AD55A0481D68A5971F26CB8B24F5F20`) | None (zero Stello headers) | Stateless (`0` TT, `0` selectivity, `0` heuristics); `15/15` `unpruned` vs AB self-tests passed (`e=2..8`, D4, colour-swap, pass, double-pass, wipeout) |
| **Egaroucid 8.0.0** (`egaroucid8-runner.exe`) | **Primary #1** | `egaroucid8-runner.exe` (`2,249,728` / `11FC9E0115F1BF23ACD9AE82DC8EB7146D87D3EDBA37F204F93DC1B6186E8EF2`) | `eval.egev2` (`36,547,114` / `B4744CE60EA7082A5FE46A59125CCE40C348A2D90D4A8FDB7721D1A8760E6B5A`); `eval_move_ordering_end.egev` (`472,392` / `BD908885E8BB85E72A9BE2B0399F8CA52ED40A138BCAAECCA3D13710945B9A93`); `nnue.egnn` (`96,788,786` / `B1598631F80326C91282B40BFF876FAFAF9356085DA2D9EFC8047FBF405AB726`); `nnue_mpc.egnh` (`10,030,220` / `325E9B8C3B5C0661C8994F40BF2E2D8E3C972E4C9E0BCA84F4AF1AE4F1A94333`); `offset0_16.egev2` (`39,044,772` / `ED2F377CB46237DD323A2B53E99B82FF76B7D2AB7BAA24BBF5757C7DB7CA734A`); `decay_half16.egev2` (`39,033,204` / `CBD439CA08C63AC6396FF7CB4C0F49952787ED9B91CE527EDB280BF2C45A13F5`); `hash/hash25.eghs` (`2,097,152` / `66F2A6828037B27AFF883ED45CE3B499AA653727789D1D2EF65F1BD3F42FDA3C`) | `ready engine=8.0 mpc100=7 nnue=1 lazy=6`; `end==1`, `prob==100.0`, `depth==empties`, legal `63-policy`; `1t hb=20` `reset_exact=True` (fresh == fwd == rev nodes), `coord_ok=True` (8 D4 + colour-swap); `e >= 25` uses `8t hb=24` **fresh process per position** |
| **Edax 4.7** (`wEdax-native.exe`) | **Primary #2** | `wEdax-native.exe` (`694,784` / `0A576EEB77C873A35083446AC1C40242B57E7E126FB98FF4E75237787B33A5E3`) | `edax-reversi-master/bin/data/eval.dat` (`13,952,436` / `F8B2299612D9FA4414157E70E932636E33111C2602D0C2FC382A7D90EF21B792`) | `-solve -l 60 -book-usage off -ponder off -eval-file <abs> -verbose 1`; reject `@` selectivity & `<`/`>` bounds, `depth==empties`, legal PV; `1t -h 21` `reset_exact=True`, `coord_ok=True`; `e >= 25` uses `8t -h 24` **fresh process per position** |
| **Edax FM 4.6** (`wEdax-x86-64-v4.exe`) | Auxiliary #3 (FFO `#40–44`) | `wEdax-x86-64-v4.exe` (`700,928` / `9A2FC18243F49BEF4E0CDF44BEB4367DA7B09E15CC6945C302CD875514874DD0`) | `edax-fm-reversi-master/bin/data/eval.dat` (`42,500,724` / `F81461E05B41F5AED12A7DF7D3B3CB0D3795F46124F76C7B0CDC965716D9CCDC`) | `fresh==batch=True`; FFO `#40–44` exact match: `a2 +38, h4 0, g2 +6, c7 -12, d2 -14` |
| **neural-reversi 6.4.0** (`cli.exe`) | Auxiliary #3 (FFO `#40–44`) | `cli.exe` (`277,140,480` / `A5C3637A26AD686A649657DDE7F7A74D844E8664DC8DFE2015AFDACAC5A5E49A`) | Embedded weights (companion `eval-e6bbc4f6.zst` `173,837,083` / `BFC7E581500BC20D6FBE77D0155F988E6C010D407470BB1CFCA4CEB3FFE95C41`, `eval_sm-e6bbc4f6.zst` `84,130,534` / `AF43393D3C0B92132A3F422E7C40F75089FA8AA96725C108DC3E50FCC9DD5041` not passed as overrides) | `solve --exact --threads 1 --hash-size 32`; `reset_exact=True` on tested `C02-COLD` set; FFO `#40–44` run in fresh processes: exact match `a2 +38, h4 0, g2 +6, c7 -12, d2 -14` |
| **Edax AVX 4.5.7** (`wEdax-avx-native.exe`) | Pinned (not primary) | `wEdax-avx-native.exe` (`701,952` / `519B3D25B2FE235F661948F9BE78030545A7CB24AFA11DF667EFFE780A97A11C`) | Shares `edax-reversi-master/bin/data/eval.dat` if invoked | Version pinned; not used as primary oracle |
| **Kuroobi 0.1.0** (`kuroobi-gtp.exe`) | **`EXCLUDED_GTP_ONLY`** | `kuroobi-gtp.exe` (`912,384` / `F069DBA10EB01E710B745521F4394C29D81C55205BA6D5FFF9F88740851E702F`) | `eval.zst` (`553,102,286` / `589330B0C777F68ACD63EC0686E2632A4D66EFAC927EE73142A79176E88132DB`); `endgame.zst` (`178,503,673` / `5F2837CF1B2630B24BC204460D9578C167E7FAEC10FA51921EF6204EE53F8653`) | Excluded: GTP-only, lacks `setboard` and exact/completion/nonselectivity certificate |
| **Egaroucid 7.x legacy** (`egaroucid-runner.exe`) | **`EXCLUDED_LEGACY_NO_RESOURCES`** | `egaroucid-runner.exe` (`867,840` / `5F8647EAC7F8764ADF3D165A4D5359BEC211514C7EF3F914E883E8955A5CB673`) | None present | Excluded: no matching 7.x resource directory |

### Registered coverage, method, tolerances, failure rules / actual tests and denominators

- **Frozen public proof matrix:** `proof_matrix.json` (`77,231 B`, SHA-256 `03B75AC097A0207E8E6DA9C1C3C1C9CAAD5F6C1E39A77404BEA9FD2E07428590`), **134 rows** (`127` exact-label + `7` non-label boundary rows; `0` private/`Training data/` inputs).

| Group | Rows | Certified | Coverage summary |
|---|---:|---:|---|
| `ffo_40_59` | `20` | `20/20` | All `#40–59` (`20e–34e`), ties `#43,44,51,55,59`, draws `#41,52,55`, `+/-2` `#53,54,56`, wipeout `#59` (`+64`) |
| `small_2_13e` | `24` | `24/24` | First 2 per `e` in `2..13` (`endgame-random-low.txt`), 3-way certified (`Exhaustive == EG8 == Edax 4.7`) |
| `mid_14_19e` | `12` | `12/12` | First 2 per `e` in `14..19` (`endgame-random.txt`), 2-oracle certified |
| `prep_20_24e` | `16` | `16/16` | First 3 each of `20/21/22/23e` + 4 of `24e` (`endgame-random.txt`), 1-stage & 2-stage prep covered |
| `symmetry_d4_and_colour` | `16` | `16/16` | Asymmetric `12e` × 8 D4 + `20e` × 4 D4 + colour-swaps of `12e`, `20e`, FFO `#40`, `#43` (score invariance & `12e` move equivariance `true`) |
| `edge_pass_wipeout_forced_draw_pm2` | `22` | `22/22` | `2` root pass (`X`/`O`, `pass/None`, non-label), `3` root double-pass game-over (`+16/-16/0`, `pass/None`, non-label), `6` mid-tree pass (`8–22e`), `1` synthetic 1-ply double-pass wipeout (`10e`), `2` wipeout (`+64/-64`), `2` forced single-legal-move (`10e/18e`), `2` draws `0`, `4` `+/-2` |
| `restricted_masks_cold` | `15` | `15/15` | `6` URU cold (`10e` & FFO `#40`), `3` singletons, `4` removing all global optima (single, tied `10–12e`, FFO `#41`, FFO `#43`), `2` empty legal intersection errors (`error_no_legal_only_move`, `eligible_for_parity=false`) |
| `restricted_uru_retained` | `9` | `9/9` | Retained-TT URU/RUR (`10e` URU, FFO `#40` URU, FFO `#43` remove-both→unrest→singleton `b1`); zero TT poisoning |
| **Total** | **`134`** | **`134/134`** | **`0` conflicts, `0` censored, `0` illegal moves, `0` false proofs** |

- **Stello Incumbent `A` (`file:6840E3C0...`, `hb=19`, `32 MiB`, `isa_match=true`, `lp=True/True` on all 10 captures) & `B-X` verification:**

| Capture | File | Cases (`ok/elig`) | Total Nodes | Total Evals | Result vs Certified Truth |
|---|---|---|---:|---:|---|
| `v4 1t sel=on cold main` | `stello_v4_1t_selon_main.json` | `105 (103/103)` | `1,165,744,686` | `367,104,012` | **PASS (`0` conflicts)** |
| `v4 1t sel=on cold ffo20` | `stello_v4_1t_selon_ffo.json` | `20 (20/20)` | `13,444,918,468` | `3,682,547,226` | **PASS (`20/20` exact + ties `#43,44,51,55,59`)** |
| `v4 8t sel=on cold main` | `stello_v4_8t_selon_main.json` | `105 (103/103)` | `1,410,123,274` | `446,948,800` | **PASS (`0` conflicts)** |
| `v4 8t sel=on cold ffo20` | `stello_v4_8t_selon_ffo.json` | `20 (20/20)` | `14,700,678,042` | `4,035,709,876` | **PASS (`20/20` exact + ties)** |
| `v4 1t sel=off cold main` | `stello_v4_1t_seloff_main.json` | `105 (103/103)` | `2,208,580,626` | `688,704,769` | **PASS (`0` conflicts)** |
| `v4 1t sel=off cold ffo40-44` | `stello_v4_1t_seloff_ffo40_44.json` | `5 (5/5)` | `90,827,885` | `24,618,276` | **PASS (`5/5` exact)** |
| `v4 1t sel=on retained uru` | `stello_v4_1t_selon_retained_uru.json` | `9 (9/9)` | `96,712,958` | `24,016,573` | **PASS (`9/9` zero TT poisoning)** |
| `bx-ffi 1t sel=on cold main` | `bx_ffi_1t_selon_main.json` | `105 (103/103)` | `1,165,744,686` | `367,104,012` | **PASS (`105/105` 7-field parity vs V4 1t)** |
| `bx-ffi 1t sel=on cold ffo20` | `bx_ffi_1t_selon_ffo.json` | `20 (20/20)` | `13,444,918,468` | `3,682,547,226` | **PASS (`20/20` 7-field parity vs V4 1t)** |
| `bx-ffi 1t sel=on retained uru` | `bx_ffi_1t_selon_ret` (`bx_ffi_1t_selon_retained_uru.json`) | `9 (9/9)` | `96,712,958` | `24,016,573` | **PASS (`9/9` 7-field parity vs V4 1t)** |

- **Independent oracle solve totals (separate per-oracle JSONL caches, zero cross-oracle sharing):** `exhaustive_oracle.exe`: `50` unique `e <= 13` queries (`52/52` small rows 3-way verified); **EG8**: `249` unique positions (`224` `1t_hb20_clear` + `25` `8t_hb24_fresh`); **Edax 4.7**: `249` unique positions (`224` `1t_h21_cleanup` + `25` `8t_h24_fresh`); `13/13` restricted rows certified over **all** allowed children; `B-X` vs `V4 1t`: `134/134` exact 7-field match (`0` diffs).

### Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations

- **Immutable run directory (git-ignored):** `Stello.Cpp/out/ctl02-base/CTL02-TRUTH-20270101-01/` (`1,405,049 B` / `1.34 MiB` total incl. `manifest.json`).
- **Immutable `CTL-02 / truth` manifest:** `Stello.Cpp/out/ctl02-base/CTL02-TRUTH-20270101-01/manifest.json` (`7,697 B`), SHA-256 `2377380349374CA19D40931F77976B78487B4594D007DE04A45707214A689380`.

| Key artifact (relative to `Stello.Cpp/out/ctl02-base/CTL02-TRUTH-20270101-01/`) | Bytes | Full SHA-256 |
|---|---:|---|
| `manifest.json` | `7,697` | `2377380349374CA19D40931F77976B78487B4594D007DE04A45707214A689380` |
| `truth_certification.json` | `254,435` | `6B37FBA84D6271282BE09A874BE33B5E27472DD947106910BF6923384A2D2128` |
| `oracle_inventory.json` | `37,545` | `959DD5DE42B18485231CFABA3EFF3D1D779A414DD067BA072871B5C54B214511` |
| `proof_matrix.json` | `77,231` | `03B75AC097A0207E8E6DA9C1C3C1C9CAAD5F6C1E39A77404BEA9FD2E07428590` |
| `eg8_oracle_cache.jsonl` | `78,322` | `69CDFDB5E6118DFA98548E0B99475E5B5886815990CF43EF8746C900E33141F8` |
| `edax_oracle_cache.jsonl` | `100,849` | `89BAA8148921B686D5BE05DCABE5C5841DAD3444ADEA767BC0AA37C145B7ABE4` |
| `exhaustive_oracle.cpp` / `.exe` | `15,985` / `308,224` | `349C15950656D65830B9967DF3A7EB23E11F85D1ED48655D643DDCDC5010C3CB` / `21EBE4A376323915ACC99232C5DFF5191AD55A0481D68A5971F26CB8B24F5F20` |
| `exhaustive_selftest.json` | `3,444` | `965D39802D7FC5EA5F4E073FF4464C354BE9CC08BCA1B394FC252FD96F288495` |
| `cases_cold_main.tsv` / `cases_cold_ffo.tsv` / `cases_cold_ffo40_44.tsv` / `cases_retained_uru.tsv` | `12,387` / `2,081` / `566` / `1,208` | `A129BE1D...` / `9856698C...` / `B53857F2...` / `5E072325...` |
| `build_proof_matrix.py` / `oracle_pin_and_verify.py` / `run_truth_certification.py` / `selftest_exhaustive.py` | `29,270` / `30,870` / `47,697` / `5,851` | `641CC562...` / `8151A469...` / `C1950361...` / `DBCEC906...` |

- **Absences, faults, invalidations:** Zero conflicts, zero censored cases, zero invalidations. Excluded solvers honestly recorded: Kuroobi `0.1.0` (`EXCLUDED_GTP_ONLY`), legacy `egaroucid-runner.exe` (`EXCLUDED_LEGACY_NO_RESOURCES`). `R06-TIME` A/A nulls and multi-pass timing baselines remain deferred to `CTL-02 / wall`. Deferred Track 2 match-harness hardening remains mandatory before the first match / `INT-05` / `INT-06`.

### Costs, exposures and slots: before, reserved, used, remaining / last good tuple

| Limit / resource | Before | Reserved | Used (`O-S-2027-01-01-11`) | Remaining |
|---|---|---|---|---|
| `O-S-2027-01-01-11` wall time | `45 m 00 s` | `45 m 00 s` | `27 m 25 s` (`1,645.07 s`) | `17 m 35 s` (checkpoint closes here) |
| Additional scratch | `1 GiB` | `1 GiB` | `1.34 MiB` (`1,405,049 B`) | `~1,022.66 MiB` |
| Production engine/search/eval/FFI/WASM/Trainer edits | `0` | `0` | `0` | `0` |
| `Stello.Ggs.Tests` runs / edits | `0` | `0` | `0` | `0` |
| Matches / wall-time claims / tuning / commits | `0` | `0` | `0` | `0` |
| Paid learning spend / `L07-CAP` | `0` / full cap | `0` | `0` | `0` / 100% untouched |
| `Training data/` & protected panels | untouched | `0` | `0` reads, `0` exposures | untouched |

- **Last good tuple:** `REF-20270101-01` (`manifest.json` `66D72CBA...`, `B-X` `29031377...`, incumbent `A` `6840E3C0...`) + `CTL-02 / truth` (`CTL02-TRUTH-20270101-01`, `manifest.json` `23773803...`, `134/134` certified with `0` conflicts & `0` censored, `20/20` FFO, `134/134` `B-X` vs `V4 1t` exact parity).

### Status / next missing checkpoint or eligible unit and prerequisites / owner stop

- **Status:** **`CTL-02 / truth COMPLETE — PASS (CTL-02 BASE NOT YET EXITED)`**
- **Next missing checkpoint:** **`CTL-02 / stress`** in a fresh chat under a separate bounded `O-S` grant (do NOT start `CTL-02 / work`, `CTL-02 / wall`, `CTL-03`, or `CTL-04` here).
- **Stop:** Stopping at the `CTL-02 / truth` (`CTL02-TRUTH-20270101-01`) handoff as instructed.


---

## CTL-02 / stress | 2027-01-01 | HOST-S

### Unit@instance / checkpoint / run ID / parent entry and input IDs + digests

- **Unit / checkpoint / run ID:** `CTL-02` / `stress` / `CTL02-STRESS-20270101-01`
- **Start / end (UTC):** `2027-01-01T13:20:36Z` -> `2027-01-01T13:37:29Z` (`~1,013 s` / `16 m 53 s` total elapsed wall, budget-tracking diagnostic only; **zero** wall-time or speedup claims)
- **Parent execution tree:** `main` at `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5` + approved isolated CTL-01 capture tooling (`5` modified tracked + `5` untracked files + `Plans/stello-8-development-findings.md`); **zero** edits to tracked files in `Stello.Cpp/` or `Stello.Net/`
- **Parent findings file (pre-append, verified unchanged):** `Plans/stello-8-development-findings.md` (`214,556 B`, SHA-256 `58FFEA69A083703CCCFBBF9894CED9F0DC6869D38004A25E69865D1DF04A3BE8`), parent entries `CTL01-RECON-20270101-01` (`REF-20270101-01`) and `CTL02-TRUTH-20270101-01` (`CTL-02 / truth PASS`, `134/134` certified, `0` conflicts, `0` censored)
- **Pinned immutable inputs (all verified pre-work AND post-run unchanged):**
  - `REF-20270101-01` manifest: `Stello.Cpp/out/ctl01-ref/CTL01-RECON-20270101-01/manifest.json` (`15,670 B`, SHA-256 `66D72CBA9B4D8F07ECA6FD21AD5B84F6361176FFE341DAC824ACF6A3E22F9C57`)
  - `CTL02-TRUTH-20270101-01` manifest: `Stello.Cpp/out/ctl02-base/CTL02-TRUTH-20270101-01/manifest.json` (`7,697 B`, SHA-256 `2377380349374CA19D40931F77976B78487B4594D007DE04A45707214A689380`)
  - Frozen proof matrix: `Stello.Cpp/out/ctl02-base/CTL02-TRUTH-20270101-01/proof_matrix.json` (`77,231 B`, SHA-256 `03B75AC097A0207E8E6DA9C1C3C1C9CAAD5F6C1E39A77404BEA9FD2E07428590`)
  - Certified truth table: `Stello.Cpp/out/ctl02-base/CTL02-TRUTH-20270101-01/truth_certification.json` (`254,435 B`, SHA-256 `6B37FBA84D6271282BE09A874BE33B5E27472DD947106910BF6923384A2D2128`)
  - Compatible `B-X`: `Stello.Cpp/ref/stello_engine_bx_bb5aa83.dll` (`10,045,440 B`, SHA-256 `29031377858AACBFDD2C976F7A696133090D7967E183F7E9FFFE8BEB3BBAE68D`)
  - Incumbent `A`: `Stello.Net/Book/stello-eval.bin` (`9,154,938 B`, SHA-256 `6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE`)
  - Public FFO fixture: `Stello.Net/tools/Stello.Benchmark/Data/ffo-40-59.txt` (`3,368 B`, SHA-256 `D1E060FC576C6B764165B8C7F5424E5DC2B6073BEDAD55ED660219900531099B`)
  - Staged REF binaries verified unchanged: `clang-release/stello-cpp.exe` (`6119924A...`), `clang-release/stello_engine.dll` (`29031377...`), `clang-release/stello_tests.exe` (`3F0CA0CD...`), `windows-ffi/stello_engine.dll` (`533BA83A...`)

### Request and approvals / pin, host and active configuration / evidence and counterevidence

- **Approvals:** `START-2027-01-01-01` (carried forward); source stop `O-S-2027-01-01-12` (isolated stress harness under git-ignored `Stello.Cpp/out/ctl02-base/CTL02-STRESS-20270101-01/`, linked directly against unmodified `clang-release` and `clang-sanitized` production object files; zero production edits, zero `Stello.Ggs.Tests`, zero `Training data/`, zero matches, zero wall-time/speedup claims, zero tuning, zero commits/pushes).
- **Host / toolchain:** `HOST-S` (AMD Ryzen 7 7800X3D 8C/16T, Windows 11), LLVM Clang `23.1.7` (`C:/Program Files/LLVM/bin/clang++.exe`, `lld-link.exe`), C++20, `active_tier=2` (V4), embedded eval byte-for-byte matched to `stello-eval.bin` (`9,154,938 B`).
- **Evidence & counterevidence (harness-only fixes transparently recorded):**
  - Unmodified baseline `Stello.Cpp/build/clang-release/stello_tests.exe`: **`94/94` PASS**, `0` failures (`existing_stello_tests_release.log`).
  - Both isolated stress harnesses built with **0 warnings** (`-Wall -Wextra -Wpedantic`): `ctl02_stress_harness.exe` (`10,716,672 B`) and `ctl02_stress_harness_asan.exe` (`15,451,648 B`).
  - Prior release runs preserved verbatim (`stress_release_run1.log`, `stress_release_run2.log`, `verdicts_release_run2.jsonl`). Two harness-only issues were identified and corrected (zero production engine defects):
    1. `run1`: `load_midgame_positions` parsed `board side id` instead of `midgame.txt`'s `id board side` (`midgame_rows=0`), and `C3_interrupt_wide_confirm_1t` seeded a synthetic positive WLD `+2` on a losing `-56/-52` setup and asserted `best.mv != m2` whereas `apply_solve_best` (`engine_impl.hpp:63-70, 2268-2270`) intentionally retains `ScoreKind::WinLossDraw` (never `Exact`) and updates `best.mv = m2` on 1t when `m2` proves a strictly higher lower bound (`>= -44 > -52`).
    2. `run2`: `C8_nested_helper_waves_8t` used `fixed_depth(14)` at 8t on `midgame[0]`, which completed in `< 2 ms` before the `{2, 6, 15, 35} ms` cancel threads fired; updated to `fixed_depth(26)` (matching `threads_tests.cpp:1426`) and re-verified cleanly (`stress_release_c8.log`, `104/104` checks PASS).

### Registered coverage, method, tolerances, failure rules / actual tests and denominators

| Suite | Coverage | Result |
|---|---|---|
| Baseline C++ | `Stello.Cpp/build/clang-release/stello_tests.exe` (45 `search_tests` + 21 `threads_tests` + parity/FFI/WASM/ISA) | **`94/94` PASS** |
| Suite A (Release) | Full 134/134 certified `CTL02-TRUTH-20270101-01` matrix at `1t` & `8t` (`hb=19`, 125 cold + 9 retained URU), D4 (8x) & colour swaps (4x), forced single-move contracts, retained URU non-reuse | **`3/3` tests, `1,724/1,724` checks PASS** |
| Suite B (Release) | Changed windows (`10` pos, `140` window runs each `1t` & `8t`, `RootMoveBounds` bracketing), tiny-TT collisions (`hb=10`: `111` rows `1t`+`8t`; `hb=11,12`: `119` rows `1t`+`8t`), concurrent 8-worker shared `hb=10` (`64/64` solves + 5-way synthetic eviction), generation wrap (`260` clears across 7-bit `0x7F` & 8-bit `255/256` with poisoned entries at `hb=10,14` + `4` 2-bit date wraps), retained 2-engine play (`4` games x `83` turns, `23` off-PV deviations, `6` passes, `12` forced follow-ups at `1t hb=12` & `8t hb=16`) | **`13/13` tests, `10,492/10,492` checks PASS** |
| Suite C (Release) | `move_now`/`cancel` at `1t` & `8t` in selective prep (`C1`), null-window scout (`C2`), wide confirmation (`C3`), WLD (`C4`), exact proof (`C5`), aspiration retry (`C6`), singleton & denied-help (`C7`), nested 8t helper waves (`C8`, `40` sweeps incl. midgame `d26`), `ProgressCallback` (incl. active 8t split heartbeat) & `IterationDoneCallback` exceptions (`C9`), worker drain & pool resize (`1->8->16->4->1->8->2->8->1`) + failed-spawner + `TranspositionTable` move-resize + `SearchEngine` lifecycle resize + dynamic FFI DLL stress on `clang-release/stello_engine.dll` and `B-X` (`C10`) — all with post-interrupt TT descendant provenance checks, clean `end_mpc_stage==0`/`probcut_level==0`, and warm+cold exact recovery | **`17/17` tests, `2,177/2,177` checks PASS** |
| **Release Total** | Suites A + B + C merged (`verdicts_release.jsonl` = `run2` A1–C7, C9–C10 + fixed `C8`) | **`33/33` tests, `14,393/14,393` checks PASS (`0` failures)** |
| Suite D (ASan+UBSan) | `ctl02_stress_harness_asan.exe --sanitized-pass` (concurrent `hb=10`, generation wrap `260` clears, retained 2-engine `ffo40` `1t`+`8t`, and ALL of `C1`–`C10` at `1t` & `8t`) | **`21/21` tests, `3,352/3,352` checks PASS (`0` ASan/UBSan findings)** |

- **New tied optimal moves outside `CTL02-TRUTH-20270101-01` `known_best_moves`:** `0`.
- **Invalid bounds / unfinished proof or store leaks / illegal fallbacks / conflicts:** `0` / `0` / `0` / `0`.

### Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations

- **Immutable run directory (git-ignored):** `Stello.Cpp/out/ctl02-base/CTL02-STRESS-20270101-01/` (`22` files, `44,182,250 B` / `42.14 MiB` total incl. `manifest.json`).
- **Immutable `CTL-02 / stress` manifest:** `Stello.Cpp/out/ctl02-base/CTL02-STRESS-20270101-01/manifest.json` (`5,008 B`), SHA-256 `9B8C696E3A2E65278FDD0DCF5D605E3B4CE1438FAB2BEB0A354C8E0F33DBDD66`.

| Key artifact (relative to `Stello.Cpp/out/ctl02-base/CTL02-STRESS-20270101-01/`) | Bytes | Full SHA-256 |
|---|---:|---|
| `manifest.json` | `5,008` | `9B8C696E3A2E65278FDD0DCF5D605E3B4CE1438FAB2BEB0A354C8E0F33DBDD66` |
| `summary.json` | `23,855` | `412C77D000E31156B8B674E0FC1C7DD86BF6FC10B2DD9EB6DB6A341932FD9FE0` |
| `coverage_audit.json` | `4,068` | `CE5A0E8D45BA90C3CCC7842166E337C9A144C7C50254555D35416D363C88D7F4` |
| `build_info.json` | `420` | `E19947E4D06787A0100854A5216B73703552BD5F3F10AFCE9ADA4FDBFF2017C8` |
| `stress_matrix.tsv` | `19,214` | `328F5951E5A38A7ABE0E92BBDF1976785E00485534F47C7E2CD5EE0050B4446E` |
| `ctl02_stress_harness.cpp` | `121,680` | `87CDC07C2C9ACC6C5AD017383435702267C33436B3BAB9D1BB604BF3B1073CB` |
| `ctl02_stress_harness.exe` | `10,716,672` | `30DEE830CB325DC94F206987D4FD6E7289A92C0AF9667CE177B1B1E98ECC1CCB` |
| `ctl02_stress_harness_asan.exe` | `15,451,648` | `AC7288FD7BF6470FE5692A9DA68B83FD8F607F0A83AF3F72C791560781824012` |
| `existing_stello_tests_release.log` | `9,736` | `3B5B3935F803F0EF8F8EDDE38EBA49C5FFD6D82DB0A6C592C782CBE916C590C7` |
| `verdicts_release.jsonl` | `8,660` | `8AA5753E78011653B9D391D32597F9ED8F1B128C92C10656F194EF77985106E0` |
| `verdicts_asan.jsonl` | `5,196` | `CA47AC5F5EC7D3B99BEFAFC4A97D85A8B94ADD52D1D22043975A0A47FED5B2B4` |
| `stress_asan.log` / `stress_release_c8.log` / `stress_release_run2.log` | `2,501` / `290` / `3,758` | `7FBF671A...` / `6ADAE245...` / `F56167D8...` |
| `run_stress_suite.py` | `26,214` | `354BBEFFEDE27E3785F51385268BEA10D6B625542EF8A64F6DD3A2449E36E474` |

- **Absences, faults, invalidations:** Zero production engine faults, zero conflicts, zero invalid bounds, zero unfinished proof/store leaks, zero illegal fallbacks, zero ASan/UBSan findings, zero invalidations. Note: `R06-TIME` A/A nulls and multi-pass timing baselines belong to `CTL-02 / wall`; evaluated-board work traces belong to `CTL-02 / work`. Zero wall-time or speedup claims made here. Deferred Track 2 match-harness hardening remains mandatory before the first match / `INT-05` / `INT-06`.

### Costs, exposures and slots: before, reserved, used, remaining / last good tuple

| Limit / resource | Before | Reserved | Used (`O-S-2027-01-01-12`) | Remaining |
|---|---|---|---|---|
| `O-S-2027-01-01-12` wall time | `45 m 00 s` | `45 m 00 s` | `16 m 53 s` (`~1,013 s`) | `28 m 07 s` (checkpoint closes here) |
| Additional scratch | `1 GiB` | `1 GiB` | `42.14 MiB` (`44,182,250 B`) | `~981.86 MiB` |
| Production engine/search/eval/FFI/WASM/Trainer edits | `0` | `0` | `0` | `0` |
| `Stello.Ggs.Tests` runs / edits | `0` | `0` | `0` | `0` |
| Matches / wall-time claims / tuning / commits | `0` | `0` | `0` | `0` |
| Paid learning spend / `L07-CAP` | `0` / full cap | `0` | `0` | `0` / 100% untouched |
| `Training data/` & protected panels | untouched | `0` | `0` reads, `0` exposures | untouched |

- **Last good tuple:** `REF-20270101-01` (`manifest.json` `66D72CBA...`, `B-X` `29031377...`, incumbent `A` `6840E3C0...`) + `CTL-02 / truth` (`CTL02-TRUTH-20270101-01`, `manifest.json` `23773803...`, `134/134` certified) + `CTL-02 / stress` (`CTL02-STRESS-20270101-01`, `manifest.json` `9B8C696E...`, `94/94` existing C++ + `33/33` release `14,393/14,393` checks + `21/21` ASan/UBSan `3,352/3,352` checks PASS).

### Status / next missing checkpoint or eligible unit and prerequisites / owner stop

- **Status:** **`CTL-02 / stress COMPLETE — PASS (CTL-02 BASE NOT YET EXITED)`**
- **Next missing checkpoint:** **`CTL-02 / work`** in a fresh chat under a separate bounded `O-S` grant (do NOT start `CTL-02 / work`, `CTL-02 / wall`, `CTL-03`, or `CTL-04` here).
- **Stop:** Stopping at the `CTL-02 / stress` (`CTL02-STRESS-20270101-01`) handoff as instructed.


---

## CTL-02 / work | 2027-01-01 | HOST-S

### Unit@instance / checkpoint / run ID / parent entry and input IDs + digests

- **Unit / checkpoint / run ID:** `CTL-02` / `work` / `CTL02-WORK-20270101-01`
- **Start / end (UTC):** `2027-01-01T14:03:27Z` -> `2027-01-01T14:43:39Z` (~`40 m 12 s` total elapsed wall, inside `60 min` cap; **zero** `R06-TIME` speedup or clean wall-time baseline claims)
- **Parent execution tree:** `main` at `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5` + approved isolated `CTL-01` capture tooling (`5` modified tracked + `5` untracked files + `Plans/stello-8-development-findings.md`); **zero** edits to production tracked files in `Stello.Cpp/` or `Stello.Net/`
- **Parent findings file (pre-append, verified unchanged pre-run AND post-run):** `Plans/stello-8-development-findings.md` (`226,157 B`, SHA-256 `438BB6097E2B8E37D1768B1EA2AD52CCF41F2DE23A171B4893A3D35B340ADD02`), parent entries `CTL01-RECON-20270101-01` (`REF-20270101-01`), `CTL02-TRUTH-20270101-01` (`CTL-02 / truth PASS`, `134/134` certified, `0` conflicts, `0` censored), and `CTL02-STRESS-20270101-01` (`CTL-02 / stress PASS`, `94/94` baseline C++ + `33/33` release `14,393/14,393` checks + `21/21` ASan/UBSan `3,352/3,352` checks, `0` defects)
- **Pinned immutable inputs (all verified pre-work AND post-run unchanged):**
  - `REF-20270101-01` manifest: `Stello.Cpp/out/ctl01-ref/CTL01-RECON-20270101-01/manifest.json` (`15,670 B`, SHA-256 `66D72CBA9B4D8F07ECA6FD21AD5B84F6361176FFE341DAC824ACF6A3E22F9C57`)
  - `CTL02-TRUTH-20270101-01` manifest: `Stello.Cpp/out/ctl02-base/CTL02-TRUTH-20270101-01/manifest.json` (`7,697 B`, SHA-256 `2377380349374CA19D40931F77976B78487B4594D007DE04A45707214A689380`)
  - `CTL02-STRESS-20270101-01` manifest: `Stello.Cpp/out/ctl02-base/CTL02-STRESS-20270101-01/manifest.json` (`5,008 B`, SHA-256 `9B8C696E3A2E65278FDD0DCF5D605E3B4CE1438FAB2BEB0A354C8E0F33DBDD66`)
  - Compatible `B-X`: `Stello.Cpp/ref/stello_engine_bx_bb5aa83.dll` (`10,045,440 B`, SHA-256 `29031377858AACBFDD2C976F7A696133090D7967E183F7E9FFFE8BEB3BBAE68D`)
  - Incumbent `A`: `Stello.Net/Book/stello-eval.bin` (`9,154,938 B`, SHA-256 `6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE`)
  - Public FFO fixture: `Stello.Net/tools/Stello.Benchmark/Data/ffo-40-59.txt` (`3,368 B`, SHA-256 `D1E060FC576C6B764165B8C7F5424E5DC2B6073BEDAD55ED660219900531099B`)
  - Staged REF binaries verified unchanged: `clang-release/stello-cpp.exe` (`6119924A...`), `clang-release/stello_engine.dll` (`29031377...`), `clang-release/stello_tests.exe` (`3F0CA0CD...`), `windows-ffi/stello_engine.dll` (`533BA83A...`)

### Request and approvals / pin, host and active configuration / evidence and counterevidence

- **Approvals:** `START-2027-01-01-01` (carried forward); source stop `O-S-2027-01-01-13` (isolated instrumented work-trace copies/binaries strictly under git-ignored `Stello.Cpp/out/ctl02-base/CTL02-WORK-20270101-01/`, zero edits to production sources or staged binaries, zero `Stello.Ggs.Tests`, zero `Training data/`, zero matches, zero `R06-TIME` speedup/wall-time baseline claims, zero tuning, zero commits/pushes).
- **Host class & topology:** `HOST-S`, **AMD Ryzen 7 7800X3D `8C/16T` non-hybrid** (`effClass=0` on all 8 cores, `96 MiB` L3, Windows 11 `x86_64`, High Performance power plan, verified via `GetLogicalProcessorInformationEx` SMT pairs `[0,1], [2,3], [4,5], [6,7], [8,9], [10,11], [12,13], [14,15]`). LLVM Clang `23.1.7`, `lld`, C++20, `active_tier=2` (V4), `hb=19` (`32 MiB`, `2,097,152` 4-way slots), `large_pages=true` attested on **every** engine instance (`100%` of single- and multi-engine cells).
- **Isolated binaries (0 warnings, baseline objects strictly before ISA objects, `book=off`, `ponder=off`):**
  - `ctl02_work_trace.exe`: `10,445,824 B`, SHA-256 `A8F99CD98B96C0AE7A6D7067459A1806024B40684A4E506D212A8D5CFE9AEE20` (18 search/endgame headers+TUs copied into `inst_src/`, patched cleanly with thread-local `WorkTraceCounters`, `GetThreadTimes` worker/main CPU, `GetProcessMemoryInfo`, `hm_evals_in_atomic` helpful-master accounting, and post-drain reconciliation).
  - `ctl02_work_clean.exe`: `10,304,000 B`, SHA-256 `3BE55475B633CCD8F6E382EEFBEF41E5D96B328F6E171886766AF935A8018C29` (same driver compiled `-DCTL02_TRACE_OFF` against 100% unmodified `clang-release` `.obj` files).
- **Evidence & counterevidence (instrument fix & withholding transparently recorded):**
  - First Step 3B smoke caught a helpful-master split-attribution mismatch (total joined evaluations already matched reported `Evaluations` identically on 5/5 FFO `40-44` `8t` roots, e.g., `3,027,670`, `3,521,882`, `6,514,318`, `9,664,921`, `2,745,346`, because helpful-master `Helpers::finish` added master-thread evals to the shared worker atomic). Added `hm_evals_in_atomic` tracking in `inst_src/search/{work_trace.hpp,ybwc_impl.hpp,engine.cpp}` and rebuilt `ctl02_work_trace.exe`; all 7/7 Step 3B smoke suites and all **5,675/5,675** production trace searches passed bit-for-bit reconciliation on both split and total identities.
  - Step 3C honestly flagged **`endlow_1t`** (`1,000` tiny `2–13e` micro-solves) at `+34.81%` (`83.31 -> 112.31 ms`, ~`29 us/call` fixed per-search `memset` + `GetProcessMemoryInfo` overhead). Timing/duration inferences on `endgame-random-low` are **explicitly withheld** (`WITHHOLD_TIMING_OVER_10`); exact deterministic work counts (`N=1.0000`, `E=1.0000`, `dD=+0.000`, role/D/terminal/skip breakdowns) remain 100% valid. Clean multi-pass timings belong to `CTL-02 / wall`.

### Registered coverage, method, tolerances, failure rules / actual tests and denominators

#### 1. Instrument Validation (Step 3 — completed BEFORE trusting any breakdown)
- **`R06-PAR` (3A):** **`105/105` PASS** exact 7-field match vs both `REF-20270101-01` and `ctl02_work_clean.exe` (`0` diffs, `0` reconcile failures, `92,929,021` nodes, `25,737,554` evals, `large_pages=true`).
- **Post-drain reconciliation (3B + Step 4 + Step 5):** **`5,675/5,675` `reconcile_ok`**, **`5,675/5,675` `drain_ok`**, **`5,675/5,675` `term_subrole_ok`**, **`0` failures**, `0` dropped/orphaned worker records, `0` double-counted verifier leaves (`sum_role_d == sum_role_nest_stage == sum_stage_d == sum_nest_d == reported Evaluations`).
- **Probe distortion (3C, interleaved `C, I` passes, prespecified bounds):**

| Workload | Class | Reps | Clean med (ms) | Inst med (ms) | Wall ratio | Overhead | N ratio | E ratio | `dD` | Verdict |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
| `mid100_d12_1t` | `fixed_1t` | 3 | 292.32 | 300.13 | `1.0267` | `+2.67%` | `1.0000` | `1.0000` | `0.000` | **`PASS_FULL`** |
| `deep24_d16_1t` | `fixed_1t` | 3 | 488.56 | 497.58 | `1.0185` | `+1.85%` | `1.0000` | `1.0000` | `0.000` | **`PASS_FULL`** |
| `deep24_d18_1t` | `fixed_1t` | 3 | 947.37 | 963.79 | `1.0173` | `+1.73%` | `1.0000` | `1.0000` | `0.000` | **`PASS_FULL`** |
| `deep24_d20_8t` | `fixed_8t` | 3 | 604.68 | 603.49 | `0.9980` | `-0.20%` | `0.9839` | `0.9890` | `0.000` | **`PASS_FULL`** |
| `ffo40_49_1t` | `fixed_1t` | 2 | 7515.55 | 7688.87 | `1.0231` | `+2.31%` | `1.0000` | `1.0000` | `0.000` | **`PASS_FULL`** |
| `ffo40_49_8t` | `fixed_8t` | 3 | 1350.88 | 1353.62 | `1.0020` | `+0.20%` | `0.9866` | `0.9867` | `0.000` | **`PASS_FULL`** |
| `endlow_1t` | `fixed_1t` | 3 | 83.31 | 112.31 | `1.3481` | **`+34.81%`** | `1.0000` | `1.0000` | `0.000` | **`WITHHOLD_TIMING_OVER_10`** |
| `midexact24_500ms_1t` | `timed_1t` | 2 | 10856.23 | 10815.43 | `0.9962` | `-0.38%` | `0.9650` | `0.9682` | `0.000` | **`PASS_FULL`** |
| `handover24_15s_1t` | `timed_1t` | 2 | 20910.38 | 21167.91 | `1.0123` | `+1.23%` | `0.9999` | `1.0000` | `0.000` | **`PASS_FULL`** |

#### 2. Evaluated Board Breakdown by Role & Nesting (zero double-counting)

| Workload / subset | Total evals | `leaf` | `order` | `mid-scr` | `end-scr` | `end-ord` | `terminal` | Nesting (`main` / `mL1` / `mL2` / `eL1` / `eL2` / `tpgV`) |
|---|---:|---:|---:|---:|---:|---:|---:|---|
| `mid100_d14_1t::deep24` (24) | 3,802,130 | 89.67% | 3.74% | 6.59% | 0.00% | 0.00% | 0.00% | (combined `mid100_d14_1t`: `53.07 / 40.29 / 6.64 / 0 / 0 / 0%`) |
| `mid100_d14_1t::hold36` (36) | 4,077,003 | 88.33% | 4.15% | 7.53% | 0.00% | 0.00% | 0.00% | — |
| `mid100_d14_1t::late40` (40) | 2,431,728 | 84.71% | 5.16% | 10.13% | 0.00% | 0.00% | 0.00% | — |
| `deep24_hold36_d18_1t::deep24` | 16,102,411 | 88.64% | 4.40% | 6.96% | 0.00% | 0.00% | 0.00% | (combined `d18`: `42.12 / 46.33 / 11.55 / 0 / 0 / 0%`) |
| `deep24_hold36_d18_1t::hold36` | 16,626,537 | 87.77% | 4.62% | 7.61% | 0.00% | 0.00% | 0.00% | — |
| `mid100_d12_seloff_1t` (100) | 297,655,183 | 98.41% | 1.59% | 0.00% | 0.00% | 0.00% | 0.00% | `100%` main |
| `handover_d14_1t::18-21e` | 470,132,405 | 0.74% | 0.04% | 0.08% | 0.00% | 1.20% | 97.94% | — |
| `handover_d14_1t::22-26e` | 19,629,267 | 87.17% | 4.39% | 8.44% | 0.00% | 0.00% | 0.00% | — |
| `handover_500ms_1t` (54) | 351,546,246 | 7.27% | 0.30% | 0.65% | 0.08% | 7.65% | 84.05% | `93.77 / 1.46 / 0.37 / 2.45 / 1.95 / 0%` |
| `midexact_500ms_1t` (60) | 624,287,362 | 6.29% | 0.34% | 0.68% | 0.14% | 10.37% | 82.17% | `93.32 / 0.90 / 0.43 / 2.53 / 2.82 / 0%` |
| `tpg15s::retained` (200 turns) | 1,849,069,515 | 38.24% | 2.17% | 2.72% | 0.11% | 8.70% | 48.05% | `62.97 / 17.50 / 13.53 / 2.31 / 2.76 / 0.92%` |
| `tpg15s::cold` (200 turns) | 1,702,651,254 | 52.77% | 3.01% | 4.01% | 0.09% | 6.21% | 33.91% | — |
| `ffo_40_59_1t::40-49` (10) | 153,929,946 | 0.78% | 0.04% | 0.08% | 0.03% | 6.75% | 92.33% | `99.11 / 0 / 0 / 0.43 / 0.46 / 0%` |
| `ffo_40_59_1t::50-59` (10) | 3,528,617,280 | 0.83% | 0.04% | 0.07% | 0.02% | 14.84% | 84.19% | `99.06 / 0 / 0 / 0.44 / 0.50 / 0%` |
| `ffo_40_44_seloff_1t` (5) | 24,618,276 | 0.06% | 0.00% | 0.00% | 0.00% | 3.48% | 96.46% | `100%` main |
| `endgame_random_1t::14-19e` (260) | 112,032,612 | 0.29% | 0.00% | 0.02% | 0.00% | 1.00% | 98.69% | — |
| `endgame_random_1t::20-22e` (152) | 1,030,562,212 | 0.93% | 0.02% | 0.06% | 0.02% | 3.01% | 95.96% | `99.01 / 0 / 0 / 0.55 / 0.43 / 0%` |
| `endgame_random_1t::23-24e` (88) | 3,601,262,719 | 1.39% | 0.04% | 0.08% | 0.02% | 4.18% | 94.28% | — |
| `endgame_random_low_1t` (1000) | 2,232,352 | 3.17% | 0.00% | 0.15% | 0.00% | 4.76% | 91.93% | *(timing withheld; exact counts valid)* |
| `endgame_random_pass_1t` (300) | 170,725,220 | 0.14% | 0.00% | 0.01% | 0.00% | 0.82% | 99.03% | — |

#### 3. Completion, Parity/Colour, Retained Effects & Proof-Stage Prep Separation (`20–22e` vs `23e+`)
- **`15 s/game` Retained vs Cold (4 games, `200` paired turns, `93.0%` move agreement):** Retained TT yields `root_tt_exact_bypass=48` (vs `0` cold), `exact=96` / `wld=2` / `heur=97` / `none=5` (vs `94/0/101/5`), `tpg_wld_adm=14` / `dec=7` (vs `40/6`), `tpg_ex_adm=9` / `dec=0` (vs `39/0`), `tpg_ee_att=41` / `taken=9` (vs `64/15`), and `mean_last_ord_d=13.605` (vs `15.490`, lower solely because 48 turns bypass midgame via proven exact TT hit). Total work: retained `4.747B` N / `1.849B` E / `101.11 s` vs cold `3.753B` N / `1.703B` E / `94.74 s` (retained spends extra budget on deeper endgame proof windows once earlier turns warm TT).
- **Pure-midgame odd/even empties & colour (`mid_parity_colour_500ms_1t`, 72 pos):** `even_X` (`n=24`) `mean_last_ord_d=25.92` (`bm_chg=587`, `sgn_chg=113`); `even_O` (`n=24`) `25.92` (`587`, `113`); `odd_X` (`n=12`) `25.17` (`246`, `2`); `odd_O` (`n=12`) `25.83` (`220`, `0`).
- **FFO `#40–49` vs `#50–59`:** `1t` `#40–49`: `553.6M` N, `prep=12.83%`, `retry=6.76%`, `ex1_win=8/10`, `fb=0`; `1t` `#50–59`: `12.89B` N, `prep=8.58%`, `retry=0.62%`, `ex1_win=8/10`, `fb=0`. `8t` `#40–49`: `644.7M` N, `prep=12.70%`, `retry=16.60%`, `ex1_win=7/10`; `8t` `#50–59`: `14.50B` N, `prep=10.53%`, `retry=0.74%`, `ex1_win=8/10`.
- **`endgame-random.txt` `20–22e` (1 prep rung) vs `23–24e` (2 prep rungs):**

| Bucket / `e` | Count | Mean prep rungs | Total Nodes | Prep node share | Retry node share | First-window exact rate | Mean retries |
|---|---:|---:|---:|---:|---:|---:|---:|
| `14–19e` | 260 | `0.00` | 368,822,465 | `0.00%` | `0.00%` | `98.5%` (256/260) | `0.000` |
| **`20–22e`** | 152 | **`1.00`** | 3,415,034,011 | **`23.93%`** | **`17.64%`** | `71.7%` (109/152) | `0.283` |
| **`23–24e`** | 88 | **`2.00`** | 12,028,997,082 | **`27.55%`** | **`15.01%`** | `84.1%` (74/88) | `0.159` |
| `20e` / `21e` / `22e` | 52 / 43 / 57 | `1.00` each | `525.6M / 716.3M / 2.173B` | `30.64% / 27.56% / 21.12%` | `16.82% / 8.69% / 20.79%` | `78.8% / 74.4% / 63.2%` | `0.212 / 0.256 / 0.368` |
| `23e` / `24e` | 48 / 40 | `2.00` each | `4.446B / 7.583B` | `28.72% / 26.86%` | `6.11% / 20.23%` | `79.2% / 90.0%` | `0.208 / 0.100` |

#### 4. Scheduler & Concurrency Breakdown (solve admission fixed; `worker_cpu_us_sum` never summed as wall time)

| Cell | `t/w` | Affinity | `lp` | Pass (ms) | `N` inf | `E` inf | Worker CPU (s) | Drain (ms) | Useful w-steals | Empty w-joins | HM steals | `inf_dup` | TT evicts |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| `mid_d18_1t8w_bg_spread` | `1/7` | spread | True | 1,118.4 | 1.000 | 1.000 | 0.00 | 0.0 | 0 | 0 | 0 | 0 | 9 *(181 bg)* |
| `mid_d18_1t8w_bg_packed` | `1/7` | packed | True | 1,781.0 | 1.000 | 1.000 | 0.00 | 0.0 | 0 | 0 | 0 | 0 | 9 *(178 bg)* |
| `mid_d18_1t1w` | `1/1` | cpu0 | True | 954.1 | 1.000 | 1.000 | 0.00 | 0.0 | 0 | 0 | 0 | 0 | 9 |
| `mid_d18_8t1w_spread` | `8/1` | spread | True | 370.5 | 1.739 | 1.741 | 1.11 | 238.4 | 103,035 | 14,371 | 29,866 | 13,202 | 76 |
| `mid_d18_8t1w_packed` | `8/1` | packed | True | 460.9 | 1.538 | 1.536 | 1.61 | 289.4 | 92,644 | 12,811 | 31,151 | 14,235 | 44 |
| `mid_d18_16t1w_smt` | `16/1` | smt | True | 396.2 | 2.237 | 2.230 | 1.83 | 500.7 | 146,455 | 22,916 | 22,330 | 38,679 | 213 |
| `mid_500ms_1t8w_bg_spread` | `1/7` | spread | True | 10,247.5 | 0.830 | 0.834 | 0.00 | 0.0 | 0 | 0 | 0 | 0 | 13,379 *(166 bg)* |
| `mid_500ms_1t8w_bg_packed` | `1/7` | packed | True | 9,555.4 | 0.446 | 0.487 | 0.00 | 0.0 | 0 | 0 | 0 | 0 | 1,219 *(168 bg)* |
| `mid_500ms_1t1w` | `1/1` | cpu0 | True | 10,133.5 | 1.000 | 1.000 | 0.00 | 0.0 | 0 | 0 | 0 | 0 | 31,027 |
| `mid_500ms_8t1w_spread` | `8/1` | spread | True | 10,564.7 | 7.678 | 6.498 | 45.84 | 7,008.1 | 1,495,241 | 139,665 | 802,440 | 122,924 | 21,000,097 |
| `mid_500ms_8t1w_packed` | `8/1` | packed | True | 10,600.6 | 4.840 | 4.137 | 45.95 | 6,960.0 | 1,216,734 | 142,631 | 601,873 | 125,898 | 5,712,858 |
| `mid_500ms_16t1w_smt` | `16/1` | smt | True | 10,227.3 | 8.191 | 6.800 | 77.52 | 17,690.6 | 3,080,280 | 410,406 | 1,017,871 | 402,235 | 21,009,982 |
| `ffo40_49_1t8w_bg_spread` | `1/7` | spread | True | 7,755.3 | 1.000 | 1.000 | 0.00 | 0.0 | 0 | 0 | 0 | 0 | 994 *(69 bg)* |
| `ffo40_49_1t8w_bg_packed` | `1/7` | packed | True | 11,691.1 | 1.000 | 1.000 | 0.00 | 0.0 | 0 | 0 | 0 | 0 | 994 *(68 bg)* |
| `ffo40_49_1t1w` | `1/1` | cpu0 | True | 7,570.8 | 1.000 | 1.000 | 0.00 | 0.0 | 0 | 0 | 0 | 0 | 994 |
| `ffo40_49_8t1w_spread` | `8/1` | spread | True | 1,372.7 | 1.177 | 1.177 | 6.20 | 488.5 | 35,099 | 2,655 | 8,966 | 0 | 1,570 |
| `ffo40_49_8t1w_packed` | `8/1` | packed | True | 1,967.1 | 1.183 | 1.179 | 10.08 | 562.7 | 34,683 | 2,759 | 9,500 | 0 | 1,481 |
| `ffo40_49_16t1w_smt` | `16/1` | smt | True | 1,234.8 | 1.265 | 1.265 | 11.22 | 1,205.9 | 85,264 | 4,171 | 12,643 | 0 | 1,882 |
| `ffo50_59_1t1w` | `1/1` | cpu0 | True | 192,565.8 | 1.000 | 1.000 | 0.00 | 0.0 | 0 | 0 | 0 | 0 | 35,806,547 |
| `ffo50_59_8t1w_spread` | `8/1` | spread | True | 28,584.6 | 1.125 | 1.130 | 182.73 | 4,142.0 | 301,006 | 17,591 | 135,524 | 0 | 40,786,296 |
| `ffo50_59_8t1w_packed` | `8/1` | packed | True | 43,171.5 | 1.125 | 1.129 | 278.52 | 5,364.2 | 339,595 | 18,951 | 138,564 | 0 | 41,434,384 |
| `ffo50_59_16t1w_smt` | `16/1` | smt | True | 23,745.3 | 1.174 | 1.177 | 302.02 | 13,330.9 | 1,073,341 | 44,134 | 280,834 | 0 | 41,906,441 |
| `egr20_24_1t8w_q_spread` | `1/8` | spread | True | 25,445.5 | 1.000 | 1.000 | 0.00 | 0.0 | 0 | 0 | 0 | 0 | 187,918 |
| `egr20_24_1t8w_q_packed` | `1/8` | packed | True | 36,704.5 | 1.000 | 1.000 | 0.00 | 0.0 | 0 | 0 | 0 | 0 | 187,918 |
| `egr20_24_1t1w` | `1/1` | cpu0 | True | 180,626.8 | 1.000 | 1.000 | 0.00 | 0.0 | 0 | 0 | 0 | 0 | 187,918 |
| `egr20_24_8t1w_spread` | `8/1` | spread | True | 33,197.4 | 1.183 | 1.193 | 155.19 | 11,646.3 | 537,931 | 42,070 | 174,554 | 0 | 734,782 |
| `egr20_24_8t1w_packed` | `8/1` | packed | True | 46,020.8 | 1.168 | 1.178 | 231.89 | 13,713.7 | 547,347 | 47,678 | 161,601 | 0 | 539,759 |
| `egr20_24_16t1w_smt` | `16/1` | smt | True | 29,459.0 | 1.276 | 1.290 | 234.69 | 29,014.1 | 1,285,163 | 88,780 | 209,422 | 0 | 1,089,014 |

*(Unpinned `8t/1w` cells also captured in `joined_scheduler_concurrency.csv`: `mid_d18_8t1w_unpinned` `354.1 ms` / `1.646x`, `mid_500ms_8t1w_unpinned` `10,371.9 ms` / `7.172x`, `ffo40_49_8t1w_unpinned` `1,406.5 ms` / `1.172x`, `ffo50_59_8t1w_unpinned` `29,201.2 ms` / `1.098x`, `egr20_24_8t1w_unpinned` `33,856.8 ms` / `1.174x`.)*

### Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations

- **Immutable run directory (git-ignored):** `Stello.Cpp/out/ctl02-base/CTL02-WORK-20270101-01/` (`57.15 MiB` / `59,924,765 B` excluding `manifest.json`).
- **Immutable `CTL-02 / work` manifest:** `Stello.Cpp/out/ctl02-base/CTL02-WORK-20270101-01/manifest.json` (`30,723 B`), SHA-256 `6C77FB100490D37996FAFA4F2FED095B05A14A97D873DE23DD18BBCE3D0631A4`.
- **Key generated artifacts (full digests in `manifest.json`):** `summary.json`, `reconciliation_audit.json`, `r06par_validation.json`, `smoke_reconciliation.json`, `distortion_report.json`, `build_info.json`, `joined_eval_by_d_role.csv`, `joined_eval_by_stage_nesting.csv`, `joined_completion_proof_stages.csv`, `joined_scheduler_concurrency.csv`, `ctl02_work_trace.exe`, `ctl02_work_clean.exe`, `ctl02_work_trace.cpp`, `apply_instrumentation.py`, `run_work_suite.py`, `inst_src/`, `validate/`, `workloads/`, `scheduler/`.
- **Absences, withholdings, invalidations:** Zero reconciliation failures (`5,675/5,675`), zero production faults, zero invalidations. **Withheld:** `endlow_1t` instrumented timing/duration inferences (`+34.81%`, `WITHHOLD_TIMING_OVER_10`; deterministic work counts valid). **Zero `R06-TIME` speedup or clean multi-pass wall-time baseline claims** (deferred to `CTL-02 / wall`). Deferred Track 2 match-harness hardening remains mandatory before the first match / `INT-05` / `INT-06`.

### Costs, exposures and slots: before, reserved, used, remaining / last good tuple

| Limit / resource | Before | Reserved | Used (`O-S-2027-01-01-13`) | Remaining |
|---|---|---|---|---|
| `O-S-2027-01-01-13` wall time | `60 m 00 s` | `60 m 00 s` | `~40 m 12 s` | `~19 m 48 s` (checkpoint closes here) |
| Additional scratch | `1 GiB` | `1 GiB` | `57.15 MiB` (`59,924,765 B` + `30,723 B` manifest) | `~966.82 MiB` |
| Production engine/search/eval/FFI/WASM/Trainer edits | `0` | `0` | `0` | `0` |
| `Stello.Ggs.Tests` runs / edits | `0` | `0` | `0` | `0` |
| Matches / `R06-TIME` speedup claims / tuning / commits | `0` | `0` | `0` | `0` |
| Paid learning spend / `L07-CAP` | `0` / full cap | `0` | `0` | `0` / 100% untouched |
| `Training data/` & protected panels | untouched | `0` | `0` reads, `0` exposures | untouched |

- **Last good tuple:** `REF-20270101-01` (`66D72CBA...`, `B-X` `29031377...`, incumbent `A` `6840E3C0...`) + `CTL-02 / truth` (`CTL02-TRUTH-20270101-01`, `23773803...`, `134/134` certified) + `CTL-02 / stress` (`CTL02-STRESS-20270101-01`, `9B8C696E...`, `94/94` baseline + `33/33` release + `21/21` ASan/UBSan PASS) + `CTL-02 / work` (`CTL02-WORK-20270101-01`, `6C77FB10...`, `105/105` `R06-PAR`, `5,675/5,675` reconciled, `8/9` `PASS_FULL` distortion + `endlow_1t` timing withheld).

### Status / next missing checkpoint or eligible unit and prerequisites / owner stop

- **Status:** **`CTL-02 / work COMPLETE — PASS (CTL-02 BASE NOT YET EXITED)`**
- **Next missing checkpoint:** **`CTL-02 / wall`** in a fresh chat under a separate bounded `O-S` grant (including `R06-TIME` A/A nulls and clean multi-pass whole-pass timings; do NOT start `CTL-02 / wall`, `CTL-03`, or `CTL-04` here).
- **Stop:** Stopping at the `CTL-02 / work` (`CTL02-WORK-20270101-01`) handoff as instructed.


---

## CTL-02 / wall (`CTL02-WALL-20270101-01`) — 2027-01-01 — HOST-S

### Unit@instance / checkpoint / run ID / parent entry and input IDs + digests

- **Unit / checkpoint / run ID:** `CTL-02` / `wall` / `CTL02-WALL-20270101-01`
- **Parent entries & verified input digests (re-verified pre-run and post-run, 100% match):**
  - Parent findings file pre-append: `Plans/stello-8-development-findings.md` (`246,381 B`, SHA-256 `B68F7663ED7AC76117A703A1C54C634E3E4C7C02E151F894F6C6B3855F432677`)
  - Immutable `REF-20270101-01`: `Stello.Cpp/out/ctl01-ref/CTL01-RECON-20270101-01/manifest.json` (`15,670 B`, SHA-256 `66D72CBA9B4D8F07ECA6FD21AD5B84F6361176FFE341DAC824ACF6A3E22F9C57`)
  - `CTL-02 / truth`: `Stello.Cpp/out/ctl02-base/CTL02-TRUTH-20270101-01/manifest.json` (`7,697 B`, SHA-256 `2377380349374CA19D40931F77976B78487B4594D007DE04A45707214A689380`)
  - `CTL-02 / stress`: `Stello.Cpp/out/ctl02-base/CTL02-STRESS-20270101-01/manifest.json` (`5,008 B`, SHA-256 `9B8C696E3A2E65278FDD0DCF5D605E3B4CE1438FAB2BEB0A354C8E0F33DBDD66`)
  - `CTL-02 / work`: `Stello.Cpp/out/ctl02-base/CTL02-WORK-20270101-01/manifest.json` (`30,723 B`, SHA-256 `6C77FB100490D37996FAFA4F2FED095B05A14A97D873DE23DD18BBCE3D0631A4`)
  - Compatible `B-X`: `Stello.Cpp/ref/stello_engine_bx_bb5aa83.dll` (`10,045,440 B`, SHA-256 `29031377858AACBFDD2C976F7A696133090D7967E183F7E9FFFE8BEB3BBAE68D`)
  - Incumbent `A`: `Stello.Net/Book/stello-eval.bin` (`9,154,938 B`, SHA-256 `6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE`)
  - Public FFO fixture: `Stello.Net/tools/Stello.Benchmark/Data/ffo-40-59.txt` (`3,368 B`, SHA-256 `D1E060FC576C6B764165B8C7F5424E5DC2B6073BEDAD55ED660219900531099B`)
  - Staged unmodified binaries verified unchanged: `stello-cpp.exe` (`6119924A...`), `clang-release/stello_engine.dll` (`29031377...`), `stello_tests.exe` (`3F0CA0CD...`), `windows-ffi/stello_engine.dll` (`533BA83A...`).

### Request and approvals / pin, host and active configuration / evidence and counterevidence

- **Approvals:** `START-2027-01-01-01` (carried forward) + `O-S-2027-01-01-14` (bounded HOST-S authorization: max `60 min` wall, max `1 GiB` additional scratch, `0` production edits, `0` `Stello.Ggs.Tests`, `0` `Training data/` access, `0` matches, `0` tuning, `0` commits/pushes, one heavy workload at a time).
- **Tree pin:** `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5` plus ONLY the approved isolated CTL-01 capture tooling (`5` modified tracked files + `5` untracked tooling files + `Plans/stello-8-development-findings.md`). Zero production edits.
- **Host & active configuration:** `HOST-S` — AMD Ryzen 7 7800X3D (8C/16T non-hybrid, 4201 MHz, 96 MiB L3), High Performance power plan (`8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c`), `book=off`, `ponder=off`, `hb=19` (32 MiB TT), `V4` (`tier=2`), `large_pages=true` attested on **100% of engine instances** across every A/A null, clean suite, retained game, and reset probe.
- **Clean uninstrumented timing driver:** `Stello.Cpp/out/ctl02-base/CTL02-WALL-20270101-01/ctl02_wall_clean.exe` (`10,321,920 B`, SHA-256 `03B41E4E39635116DF87E42E54B72D4901F8214AAE6FA7C0DA66FBFA81800ADA`), built with Clang 23.1.7 (`-O3 -DNDEBUG -flto -std=c++20`) linked **ONLY** against unmodified `clang-release` `stello_core_base` + `stello_core_isa` `.obj`s. Validated **`R06-PAR` 105/105** exact 7-field match vs `REF-20270101-01` (`0` diffs, `92,929,021` nodes, `25,737,554` evals, `large_pages=true`, `1,350.03 ms`).
- **Key evidence & counterevidence:**
  - **R06-TIME A/A Null Calibration (`5/8` PASS, `3/8` FAIL — reported honestly with zero post-hoc filtering or extra runs):** All **5/5 endgame and concurrent A/A nulls PASS** (`ffo40_49_1t`, `egr_14_20_1t`, `endlow_1t`, `ffo40_49_8t_spread`, `egr20_24_1t8w_spread`), confirming calibrated sub-1% (1t) and sub-2% (8t/1t8w) measurement on HOST-S. However, all **3/3 sub-second midgame A/A nulls FAIL** (`aa_mid100_d14_1t` `627.64 ms` max block `4.863%`, `aa_deep24_d16_1t` `473.23 ms` max block `7.624%`, `aa_deep24_d20_8t_spread` `610.53 ms` max block `4.054%`), demonstrating that sub-second midgame passes pinned to `cpu0` (Windows DPC/interrupt core) or short 8t YBWC midgame bursts cannot support small-effect (`<2%`) wall-time verdicts on HOST-S without longer passes / non-`cpu0` pinning.
  - **Resolves `CTL-02 / work` withheld `endlow_1t` timing:** Uninstrumented `endgame_random_low_1t` (1,000 pos, 9 passes) is **`81.55 ms`** median (`CV=0.32%`, `p95=0.39 ms`, `worst=1.19 ms`), with `reset_ns = 5.21 ms` (**6.4%** of total pass time).
  - **Concurrent `1t/8w spread` beats `8t/1w spread` and `16t/1w SMT` on `egr_20_24`:** On 240 common `20-24e` solves, `1t/8w spread` (`25,008.3 ms`, **`7.14x`**, `1.000x` nodes) is **30.6% faster** than `8t/1w spread` (`32,660.1 ms`, `5.47x`, `1.176x` nodes) and **17.2% faster** than `16t/1w SMT` (`29,310.9 ms`, `6.09x`, `1.288x` nodes); physical spread beats packed SMT by `~1.44x`.
  - **Dominant-root sensitivity & `23e+` extra preparation cliff:** Single slowest roots consume **`47.9%`** of `ffo-50-59` (`ffo55`), **`33.6%`** of `ffo-40-49` (`ffo45`), and **`87.5%`** of `endgame-random-pass` (`r04351e22`). Within `egr_20_24_1t1w`, `23-24e` (88 pos, 2 prep rungs) consumes **`140,992.2 ms` (78.9%)** vs `37,615.1 ms` (21.1%) for `20-22e` (152 pos, 1 prep rung).
  - **Retained two-engine `15 s/game` vs cold replay (`298` common turns, 6 games):** Total wall is `152,696.6 ms` retained vs `152,814.4 ms` cold (`0.9992x`), because midgame (`e25-60`) reinvests saved work into deeper search (`27.04` vs `26.23` mean depth), whereas handover (`e18-24`) is **`3.20x` faster retained** (`2,139.5` vs `6,852.7 ms`) and endgame (`e1-17`) is **`18.8x` faster retained** (`2.94` vs `55.33 ms`).
  - **Reset & cold-load separation:** `EvalWeights::load = 253.26 ms`; `SearchEngine(19)` 32 MiB large-page alloc `= 0.020 ms`; `clear_hash()` generation-increment `= 1.4 us` (`1t`) / `12.2 us` (`8t`); generation-wrap `zero_slots_nt_avx2` `= 776.0 us` (`1t`) / `517.5 us` (`8t`); amortized clear `= 6.32 us` (`1t`) / `15.54 us` (`8t`).

### Registered coverage, method, tolerances, failure rules / actual tests and denominators

#### 1. R06-TIME A/A Null Calibration (4 balanced ABBA blocks = 16 clean passes each, equal warm-up)

| Workload | Class | Cases | LP | Med pass (ms) | `|med - 1|` | Max block | Limit (`med`/`blk`) | Verdict |
|---|---|---:|---|---:|---:|---:|---|---|
| `aa_mid100_d14_1t` | `1t` | 100 | True | 627.64 | `0.249%` | **`4.863%`** | `0.5% / 1.0%` | **FAIL** |
| `aa_deep24_d16_1t` | `1t` | 24 | True | 473.23 | **`0.794%`** | **`7.624%`** | `0.5% / 1.0%` | **FAIL** |
| `aa_ffo40_49_1t` | `1t` | 10 | True | 7,473.20 | `0.195%` | `0.306%` | `0.5% / 1.0%` | **PASS** |
| `aa_egr_14_20_1t` | `1t` | 312 | True | 9,253.32 | `0.013%` | `0.052%` | `0.5% / 1.0%` | **PASS** |
| `aa_endlow_1t` | `1t` | 1,000 | True | 81.32 | `0.059%` | `0.329%` | `0.5% / 1.0%` | **PASS** |
| `aa_deep24_d20_8t_spread` | `8t_spread` | 24 | True | 610.53 | **`2.156%`** | **`4.054%`** | `1.0% / 2.0%` | **FAIL** |
| `aa_ffo40_49_8t_spread` | `8t_spread` | 10 | True | 1,341.96 | `0.735%` | `1.879%` | `1.0% / 2.0%` | **PASS** |
| `aa_egr20_24_1t8w_spread` | `1t8w_spread` | 240 | True | 25,125.38 | `0.079%` | `0.207%` | `1.0% / 2.0%` | **PASS** |

#### 2. Clean Whole-Pass Timing Baselines (all `large_pages=true`, `V4`, `hb=19`, `book=off`, `ponder=off`)

| Workload / slice | Cases | Passes | Med (ms) | CV% | p95 (ms) | Worst (ms / ID) | Dom% | Excl top-1 (ms) | Node inf | CPU/Wall | Reset (ms) |
|---|---:|---:|---:|---:|---:|---|---:|---:|---:|---:|---:|
| `mid100_d14_1t` (`deep24`/`hold36`/`late40`) | 100 | 5 | 612.37 (`216.1`/`238.3`/`155.6`) | 1.62% | 15.79 | 25.39 (`g03e42`) | 4.2% | 586.30 | 1.000 | 0.995 | 0.64 |
| `mid100_d16_1t` (`deep24`/`hold36`/`late40`) | 100 | 5 | 1,251.30 (`477.2`/`494.5`/`285.2`) | 1.74% | 31.23 | 74.91 (`g11e42`) | 6.0% | 1,175.73 | 1.000 | 0.999 | 0.64 |
| `mid100_d18_1t` (`deep24`/`hold36`/`late40`) | 100 | 5 | 2,434.03 (`935.0`/`978.0`/`532.0`) | 2.30% | 68.71 | 139.20 (`g08e36`) | 5.7% | 2,294.67 | 1.000 | 1.001 | 0.65 |
| `mid100_d20_8t_spread` (`deep24`/`hold36`/`late40`) | 100 | 5 | 13,396.34 (`636.2`/`768.8`/`11,991.0`) | 2.75% | 730.04 | 1,805.13 (`g16e26`) | 13.5% | 11,589.21 | 1.000 | 7.405 | 1.99 |
| `midgame_handover_d14_1t` (`18-21e`/`22-26e`) | 300 | 3 | 17,953.10 (`16,589.1`/`1,364.0`) | 0.38% | 281.29 | 1,066.78 (`r00209e21`) | 5.9% | 16,884.36 | 1.000 | 0.997 | 1.45 |
| `midgame_handover_15s_1t` | 24 | 3 | 20,928.44 | 0.07% | 2,748.67 | 7,526.02 (`r00023e25`) | 36.0% | 13,402.38 | 1.000 | 0.999 | 0.04 |
| `midgame_exact_500ms_1t` | 60 | 3 | 27,498.14 | 0.14% | 500.03 | 500.05 (`g33e24`) | 1.8% | 26,997.49 | 1.000 | 0.998 | 0.18 |
| `ffo40_49_1t` | 10 | 5 | 7,487.37 | 0.18% | 2,147.95 | 2,514.31 (`45`) | 33.6% | 4,973.04 | 1.000 | 0.995 | 0.02 |
| `ffo40_49_8t_spread` | 10 | 5 | 1,353.11 | 1.10% | 357.73 | 395.00 (`45`) | 29.2% | 957.91 | 1.165 | 6.640 | 0.21 |
| `ffo40_49_8t_packed` | 10 | 5 | 1,911.89 | 1.42% | 513.54 | 585.14 (`45`) | 30.6% | 1,326.50 | 1.159 | 6.783 | 0.26 |
| `ffo40_49_16t_smt` | 10 | 5 | 1,194.06 | 2.39% | 314.17 | 343.99 (`45`) | 28.8% | 849.46 | 1.244 | 11.738 | 0.61 |
| `ffo40_49_1t8w_spread` | 10 | 5 | 2,534.37 | 0.33% | 2,166.66 | 2,534.09 (`45`) | 33.5% | 5,036.84 | 1.000 | 2.978 | 0.04 |
| `ffo40_49_1t8w_packed` | 10 | 5 | 2,644.31 | 15.44% | 2,543.28 | 2,621.56 (`45`) | 26.9% | 7,126.42 | 1.000 | 3.658 | 0.04 |
| `ffo50_59_1t` | 10 | 3 | 190,097.04 | 0.02% | 62,994.15 | 90,993.33 (`55`) | 47.9% | 99,103.68 | 1.000 | 0.998 | 0.02 |
| `ffo50_59_8t_spread` | 10 | 3 | 27,355.37 | 0.70% | 8,670.22 | 12,277.83 (`55`) | 44.9% | 15,077.32 | 1.086 | 7.664 | 0.23 |
| `ffo50_59_8t_packed` | 10 | 3 | 41,108.03 | 0.60% | 13,206.59 | 18,864.51 (`55`) | 45.9% | 22,243.25 | 1.090 | 7.751 | 0.28 |
| `ffo50_59_16t_smt` | 10 | 3 | 24,201.96 | 2.04% | 7,774.64 | 10,248.18 (`55`) | 42.4% | 13,953.20 | 1.219 | 14.733 | 0.59 |
| `endgame_random_low_1t` | 1,000 | 9 | 81.55 | 0.32% | 0.39 | 1.19 (`r00861e13`) | 1.6% | 75.10 | 1.000 | 0.958 | 5.21 |
| `endgame_random_pass_1t` | 300 | 5 | 6,170.88 | 0.15% | 1.40 | 5,395.99 (`r04351e22`) | 87.5% | 773.50 | 1.000 | 1.000 | 1.38 |
| `egr_14_19_1t` | 260 | 5 | 3,678.56 | 0.04% | 61.63 | 145.83 (`r00487e19`) | 4.0% | 3,531.36 | 1.000 | 0.998 | 1.36 |
| `egr_20_24_1t1w` (`20-22e`/`23-24e`) | 240 | 3 | 178,607.28 (`37,615.1`/`140,992.2`) | 0.11% | 2,854.71 | 16,620.84 (`r00186e24`) | 9.3% | 161,985.05 | 1.000 | 0.998 | 1.37 |
| `egr_20_24_1t1w` per-`e` (`e20`/`e21`/`e22`/`e23`/`e24`) | 52/43/57/48/40 | 3 | `5,611.2` / `8,120.8` / `23,883.1` / `53,656.3` / `87,335.9` | 0.07–0.19% | — | `579.5`..`16,620.8` | 7.8–19.0% | — | 1.000 | — | — |
| `egr_20_24_1t8w_spread` | 240 | 3 | 25,008.26 | 0.34% | 2,935.38 | 16,705.04 (`r00186e24`) | 9.2% | 165,865.74 | 1.000 | 7.289 | 0.36 |
| `egr_20_24_1t8w_packed` | 240 | 3 | 36,144.88 | 0.44% | 4,391.05 | 24,166.15 (`r00186e24`) | 8.9% | 246,349.99 | 1.000 | 7.475 | 0.52 |
| `egr_20_24_8t1w_spread` | 240 | 3 | 32,660.13 | 0.36% | 468.18 | 2,411.49 (`r00186e24`) | 7.4% | 30,242.91 | 1.176 | 6.570 | 6.19 |
| `egr_20_24_8t1w_packed` | 240 | 3 | 45,123.02 | 0.34% | 636.47 | 3,584.33 (`r00186e24`) | 7.9% | 41,531.56 | 1.167 | 6.849 | 7.10 |
| `egr_20_24_16t1w_smt` | 240 | 3 | 29,310.93 | 2.29% | 410.94 | 2,060.01 (`r00186e24`) | 7.0% | 27,236.44 | 1.288 | 11.578 | 14.46 |

### Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations

- **Immutable run directory (git-ignored):** `Stello.Cpp/out/ctl02-base/CTL02-WALL-20270101-01/` (`45` files excluding `manifest.json`, `17.40 MiB` / `18,243,004 B`).
- **Immutable `CTL-02 / wall` manifest:** `Stello.Cpp/out/ctl02-base/CTL02-WALL-20270101-01/manifest.json` (`12,147 B`), SHA-256 `3E0EE69E2FEE4E8DB3D00526B45BF58E5D6ABF3CD8358B769923C0DA3D1533F6`.
- **Key artifacts:** `summary.json`, `aa_null_report.json`, `clean_wall_table.csv`, `r06par_clean.json`, `ctl02_wall_clean.exe`, `ctl02_wall_clean.cpp`, `run_wall_suite.py`, `aggregate_and_seal.py`, `aa_nulls/` (8 raw JSONs), `suites/` (26 raw JSONs), `probes/` (`tpg15s_retained_vs_cold_1t.json`, `reset_and_cold_probe.json`).
- **Absences, faults, withholdings, invalidations:**
  - **R06-TIME midgame A/A null gate FAIL (`3/8`):** `aa_mid100_d14_1t`, `aa_deep24_d16_1t`, `aa_deep24_d20_8t_spread` failed the `0.5%/1.0%` (1t) and `1.0%/2.0%` (8t) A/A null limits on HOST-S (`4.86%`, `7.62%`, `4.05%` max block deviation). Per R06-TIME, **no small-effect (`<2%`) wall-time verdict is valid on sub-second midgame passes on HOST-S**.
  - **Fail-closed BASE exit HOLD:** Because `3/8` R06-TIME A/A nulls failed, **`BASE-20270101-01` was NOT sealed** (`Stello.Cpp/out/ctl02-base/BASE-20270101-01/manifest.json` not created).
  - Zero production faults, zero `large_pages` fallbacks, zero missing workload cells, zero invalidations of `REF-20270101-01`, `CTL02-TRUTH-20270101-01`, `CTL02-STRESS-20270101-01`, or `CTL02-WORK-20270101-01`.

### Costs, exposures and slots: before, reserved, used, remaining / last good tuple

| Limit / resource | Before | Reserved | Used (`O-S-2027-01-01-14`) | Remaining |
|---|---|---|---|---|
| `O-S-2027-01-01-14` wall time | `60 m 00 s` | `60 m 00 s` | `~57 m 00 s` (`12m05s` A/A + `39m05s` suites + `5m10s` probes + build/seal) | `~3 m 00 s` (checkpoint closes here) |
| Additional scratch | `1 GiB` | `1 GiB` | `17.41 MiB` (`18,243,004 B` + `12,147 B` manifest) | `~1,006.59 MiB` |
| Production engine/search/eval/FFI/WASM/Trainer edits | `0` | `0` | `0` | `0` |
| `Stello.Ggs.Tests` runs / edits | `0` | `0` | `0` | `0` |
| Matches / tuning / commits / pushes | `0` | `0` | `0` | `0` |
| Paid learning spend / `L07-CAP` | `0` / full cap | `0` | `0` | `0` / 100% untouched |
| `Training data/` & protected panels | untouched | `0` | `0` reads, `0` exposures | untouched |

- **Last good tuple:** `REF-20270101-01` (`66D72CBA...`) + `CTL02-TRUTH-20270101-01` (`23773803...`, `134/134` certified) + `CTL02-STRESS-20270101-01` (`9B8C696E...`, `0` defects) + `CTL02-WORK-20270101-01` (`6C77FB10...`, `5,675/5,675` reconciled) + `CTL02-WALL-20270101-01` (`3E0EE69E...`, `5/5` endgame/concurrent A/A PASS, `3/3` sub-second midgame A/A FAIL, all `26` clean suites + retained + reset probes complete).

### Status / next missing checkpoint or eligible unit and prerequisites / owner stop

- **Status:** **`CTL-02 / wall COMPLETE — PARTIAL_AA_NULL_MIDGAME_FAIL (CTL-02 BASE EXIT HELD — `BASE-20270101-01` NOT SEALED)`**
- **Owner stop / next decision required:** Under a new bounded `O-S` request/decision, owner chooses either:
  1. **Re-calibrate the 3 midgame R06-TIME A/A nulls** on HOST-S with longer multi-second passes (e.g., `mid100_d18_1t` / `mid100_d20_8t_spread` / non-`cpu0` pinning `cpu2`) and, if they pass, seal `BASE-20270101-01`; **OR**
  2. **Accept the midgame sub-second A/A null caveat** (no `<2%` small-effect wall-time verdicts on sub-second midgame passes on HOST-S; all `5/5` endgame & concurrent A/A nulls PASS and all `CTL-02` workloads/proofs/stress/work reconcile cleanly) and authorize sealing `BASE-20270101-01` directly.
- **Stop:** Stopping at the `CTL-02 / wall` handoff as instructed. Did NOT seal `BASE-20270101-01`, and did NOT start `CTL-03`, `CTL-04`, `CTL-05`, or `CTL-06`.


---

## CTL-02 / wall midgame A/A re-calibration (`CTL02-WALL-20270101-02`) — 2027-01-01 — HOST-S

### Unit@instance / checkpoint / run ID / parent entry and input IDs + digests

- **Unit / checkpoint / run ID:** `CTL-02` / `wall_recal` / `CTL02-WALL-20270101-02`
- **Parent entries & verified input digests (13 pinned files + `HEAD` + 11-entry git status verified pre- and post-run):**
  - Parent findings pre-append: `Plans/stello-8-development-findings.md` (`261,718 B`, SHA-256 `D1B01006B6831716396834ED0415EF7E1346D52CE46822E22E43A79982C9C711`)
  - Parent `CTL-02 / wall` (`-01`): `Stello.Cpp/out/ctl02-base/CTL02-WALL-20270101-01/manifest.json` (`12,147 B`, SHA-256 `3E0EE69E2FEE4E8DB3D00526B45BF58E5D6ABF3CD8358B769923C0DA3D1533F6`)
  - Plus `REF-20270101-01` (`66D72CBA...`), `CTL02-TRUTH-20270101-01` (`23773803...`), `CTL02-STRESS-20270101-01` (`9B8C696E...`), `CTL02-WORK-20270101-01` (`6C77FB10...`), `B-X`, `A`, `ffo-40-59.txt`, and all 4 unmodified staged binaries.

### Request and approvals / pin, host and active configuration / evidence and counterevidence

- **Approvals:** `START-2027-01-01-01` + `O-S-2027-01-01-15` (max `15 min` wall, max `256 MiB` scratch, `0` production edits, `0` `Stello.Ggs.Tests`, `0` `Training data/` access, `0` matches, `0` tuning, `0` commits/pushes, fail-closed `BASE-20270101-01` seal ONLY if 3/3 pass).
- **Clean driver:** `Stello.Cpp/out/ctl02-base/CTL02-WALL-20270101-02/ctl02_wall_clean.exe` (`10,321,920 B`, SHA-256 `BB0B5456BF8C7044D935B12F7CCADE38B63F3D7C27A474A9F46A20779BE38CC8`), adding `--affinity cpu2`, linked ONLY against unmodified `clang-release` `.obj`s. Validated **`R06-PAR` 105/105** exact match (`0` diffs, `V4`, `large_pages=true`).
- **Diagnostic findings:**
  - Pinning `1t` off `cpu0` onto `cpu2` and lengthening midgame passes (`2.40 s` / `1.30 s`) reduced single-block noise by **4–5x** (`4.86% -> 1.15%` on `mid100`, `7.62% -> 1.54%` on `deep24`), with `aa_mid100_d18_1t_cpu2` passing the `0.5%` median limit (`0.415%`) and 3/4 blocks passing `1.0%` (only block 1 reached `1.146%` during initial boost settle).
  - Crucially, `aa_mid100_d20_8t_spread` (`13.43 s/pass`, 100 positions) exhibited **`10.3%` intrinsic YBWC parallel node-count variance** (`6,125,405,508` to `6,754,456,071` nodes across 16 identical passes), causing `1.832%` median / `4.776%` max-block wall deviation. This proves that **fixed-depth 8t midgame has inherent parallel search-tree nondeterminism that exceeds `R06-TIME`'s `1%/2%` small-effect null bound**, independent of host noise.

### Registered coverage, method, tolerances, failure rules / actual tests and denominators

| Workload | Class | Affinity | LP | Med (ms) | `|med - 1|` | Max block | Limit (`med`/`blk`) | Nodes (min..max) | Verdict |
|---|---|---|---|---:|---:|---:|---|---|---|
| `aa_mid100_d18_1t_cpu2` | `1t` | `cpu2` | True | 2,401.62 | `0.415%` | **`1.146%`** | `0.5% / 1.0%` | `57,784,890` (exact) | **FAIL** |
| `aa_deep24_d19_1t_cpu2` | `1t` | `cpu2` | True | 1,303.27 | **`0.575%`** | **`1.540%`** | `0.5% / 1.0%` | `32,268,440` (exact) | **FAIL** |
| `aa_mid100_d20_8t_spread` | `8t_spread` | `spread` | True | 13,426.08 | **`1.832%`** | **`4.776%`** | `1.0% / 2.0%` | `6.13B..6.75B` (`+10.3%`) | **FAIL** |

### Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations

- **Immutable run directory:** `Stello.Cpp/out/ctl02-base/CTL02-WALL-20270101-02/` (`10` files excluding manifest, `12.64 MiB`).
- **Immutable manifest:** `Stello.Cpp/out/ctl02-base/CTL02-WALL-20270101-02/manifest.json` (`5,581 B`, SHA-256 `4A378D82080AE99066BC34C1905A02186E0C36FEF75A3DFF189DF8676713C209`).
- **Fail-closed `BASE-20270101-01` status:** **REMAINS HELD (NOT SEALED)** because `0/3` re-calibrated midgame A/A nulls passed all `R06-TIME` bounds.

### Costs, exposures and slots: before, reserved, used, remaining / last good tuple

| Limit / resource | Before | Reserved | Used (`O-S-2027-01-01-15`) | Remaining |
|---|---|---|---|---|
| `O-S-2027-01-01-15` wall time | `15 m 00 s` | `15 m 00 s` | `4 m 43 s` | `10 m 17 s` (closes here) |
| Additional scratch | `256 MiB` | `256 MiB` | `~12.64 MiB` | `~243.36 MiB` |
| Production edits / `Stello.Ggs.Tests` / matches / tuning / commits | `0` | `0` | `0` | `0` |
| `L07-CAP` / `Training data/` | untouched | `0` | `0` | untouched |

### Status / next missing checkpoint or eligible unit and prerequisites / owner stop

- **Status:** **`CTL-02 / wall_recal COMPLETE — FAIL_AA_NULL (BASE-20270101-01 REMAINS HELD)`**
- **Owner decision needed:** Because all **5/5 endgame & concurrent A/A nulls PASS** (`CTL02-WALL-20270101-01`), `mid100_d18_1t_cpu2` already passes the `0.5%` median limit (`0.415%`, `1.15%` max block), and `mid100_d20_8t_spread`'s `4.78%` block swing is intrinsic to YBWC's `10.3%` parallel node-count variance (not host noise), the clean path forward is to **accept this documented HOST-S midgame `R06-TIME` noise floor** (small-effect `<2%` wall-time verdicts valid on endgame/concurrent workloads; midgame player performance governed by `L07-PLAY` and `R06-PLAT <= 1.10x` ceiling) and authorize sealing `BASE-20270101-01` under a minimal `O-S` seal grant.
- **Stop:** Stopping here. `BASE-20270101-01` not sealed; `CTL-03..06` not started.


---

## CTL-02 BASE exit (`BASE-20270101-01`) — 2027-01-01 — HOST-S

### Unit@instance / checkpoint / run ID / parent entry and input IDs + digests

- **Unit / exit artifact ID:** `CTL-02` / **`BASE-20270101-01`**
- **Parent entries & verified digests (all re-verified pre-seal, 100% match):**
  - `REF-20270101-01`: `Stello.Cpp/out/ctl01-ref/CTL01-RECON-20270101-01/manifest.json` (`15,670 B`, SHA-256 `66D72CBA9B4D8F07ECA6FD21AD5B84F6361176FFE341DAC824ACF6A3E22F9C57`)
  - `CTL-02 / truth`: `CTL02-TRUTH-20270101-01/manifest.json` (`7,697 B`, SHA-256 `2377380349374CA19D40931F77976B78487B4594D007DE04A45707214A689380`) — **PASS** (`134/134` certified, `20/20` FFO, `0` conflicts, `0` censored)
  - `CTL-02 / stress`: `CTL02-STRESS-20270101-01/manifest.json` (`5,008 B`, SHA-256 `9B8C696E3A2E65278FDD0DCF5D605E3B4CE1438FAB2BEB0A354C8E0F33DBDD66`) — **PASS** (`94/94` baseline + `33/33` release `14,393/14,393` + `21/21` ASan/UBSan `3,352/3,352`, `0` defects)
  - `CTL-02 / work`: `CTL02-WORK-20270101-01/manifest.json` (`30,723 B`, SHA-256 `6C77FB100490D37996FAFA4F2FED095B05A14A97D873DE23DD18BBCE3D0631A4`) — **PASS** (`105/105` `R06-PAR`, `5,675/5,675` reconciled after drain, `8/9` `PASS_FULL`, `endlow_1t` resolved cleanly in `wall`)
  - `CTL-02 / wall` (`-01` & `-02`): `CTL02-WALL-20270101-01/manifest.json` (`12,147 B`, SHA-256 `3E0EE69E2FEE4E8DB3D00526B45BF58E5D6ABF3CD8358B769923C0DA3D1533F6`) + `CTL02-WALL-20270101-02/manifest.json` (`5,581 B`, SHA-256 `4A378D82080AE99066BC34C1905A02186E0C36FEF75A3DFF189DF8676713C209`) — **5/5 endgame & concurrent `R06-TIME` A/A nulls PASS**, `26` clean whole-pass suites + retained `15 s/game` vs cold + reset/cold-load probe, `100%` `large_pages=true`, `105/105` `R06-PAR`, documented midgame noise floor accepted by owner (`O-S-2027-01-01-16`).

### Request and approvals / output ID + digest / dispositions

- **Approvals:** `START-2027-01-01-01` + `O-S-2027-01-01-11..16` (zero-compute seal under `O-S-2027-01-01-16`: `0` builds/runs, `0` production edits, `0` matches, `L07-CAP` 100% untouched).
- **Immutable `BASE` exit manifest:** `Stello.Cpp/out/ctl02-base/BASE-20270101-01/manifest.json` (`5,331 B`, SHA-256 `4A1A4460404DCB1DA7B44DE4663C077BA443579193E5726796CBA4AC34999389`).
- **Dispositions & target-host requirements:**
  - Small-effect (`<2%`) `R06-TIME` wall-time verdicts on `HOST-S` apply to calibrated endgame & concurrent workloads (`ffo40_49_1t`, `egr_14_20_1t`, `endlow_1t`, `ffo40_49_8t_spread`, `egr20_24_1t8w_spread`) with `large_pages=true` and physical spread pinning. No `<2%` wall-time claim is permitted on fixed-depth midgame on `HOST-S` (`mid100_d20_8t_spread` has `10.3%` intrinsic YBWC node variance); midgame player changes are governed by `L07-PLAY` and `R06-PLAT <= 1.10x`.
  - Never divide wall times across hosts; hybrid P/E host class remains unprofiled; deferred Track 2 match-harness hardening remains mandatory before first match / `INT-05` / `INT-06`.

### Status / next eligible unit and prerequisites / owner stop

- **Status:** **`CTL-02 COMPLETE — BASE-20270101-01 SEALED`**
- **Last good tuple:** `REF-20270101-01` (`66D72CBA...`) + `BASE-20270101-01` (`4A1A4460...`).
- **Next eligible unit:** **`CTL-03` (Blind inventory)** on **`HOST-T`** under a new custodian **`O-T`** approval (independent of `CTL-02`; required for `CTL-04` `STREAM`, which together with `BASE` unlocks `CTL-05`).
- **Stop:** Stopping at the `CTL-02` BASE exit handoff.


---

## CTL-03 / lock (`CTL03-LOCK-20270101-01`) — 2027-01-01 — HOST-T

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `CTL-03` / checkpoint `lock` / `CTL03-LOCK-20270101-01` (independent of `CTL-01`/`CTL-02`).
  - Parent references: `R10T` (`Plans/stello-8-replanning-findings.md`, 2027-01-01) and `I05-L` (`Plans/stello-8-replanning-findings.md#r05-i---blind-inventory-request-and-result`).
  - Pre-append `Plans/stello-8-development-findings.md` observed unchanged on disk (`270,447 B`, SHA-256 `0160337073D0E097CA2A8042C57AF45DA9FA59CB446C6F64520AA541FBDF4B51`).
  - Verified input digests (full SHA-256):
    - Checksum list (`manifests_sha256.txt`): `5B738F53DE6E2C5A18BD85747CC8BB92EDAC36CABB1A4F7B44122CAAE4276BB7`
    - Master ply-8 partition (`ply8_family_partition.tsv`): `0D98528939D2680CC5BEA937FF3220A91C1A4D77180171B79CB4BA907848A960`
    - Panel manifest (`panels_manifest.json`): `8933470E788842C26476923324514576DBFF8FC169C158E0B5A7700F9A155958`
    - `BlindAuditCommand.cs`: `F3E6FE9645983D6070548EEF584C749DC53B11E06FE3FA4FF6AED72728291540`
    - `Stello.Trainer.dll` (Release): `018F74704FDFB641ADE5B46F1A9A555E78F7DCC8358B191921BE571B636BFCA7`
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Approvals: `START-2027-01-01-01` (carried forward), `O-T-2027-01-01-01` (read-only HOST-T custodian `T-LOCK` verification only; max 30 min wall, max 256 MiB local scratch), plus explicit owner request to append this handoff to `Plans/stello-8-development-findings.md`.
  - Host pin (HOST-T): Windows 11 Home (`10.0.26300`), AMD Ryzen 7 7800X3D (`8C/16T`), `31.14 GiB` RAM (`25.02 GiB` free), NVIDIA GeForce RTX 4080, `.NET 10.0.405`.
  - Git pin: branch `main`, HEAD `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`; `Stello.Net/tools/Stello.Trainer` diff count `0` (pre-existing CTL-01 working-tree entries untouched).
  - Intervening exposure evidence & counterevidence:
    - All manifest-directory files have latest write timestamp `2026-12-20T00:08:06Z`; all training-data subdirectories have latest write timestamp `2026-12-20T23:28:37Z`; `Plans/benchmark-results` has zero new files since `2026-12-31T06:34:43Z` (`0` intervening writes/reports since `SP05` close `2026-12-21` and since `R10T` `2027-01-01`).
    - Counterevidence/caveat: unchanged digests and timestamps cannot cryptographically rule out intervening read-only access between `R10T` (`2027-01-01` ~10:45 CET) and `CTL03-LOCK-20270101-01` (`2027-01-01` 17:13 CET); owner/custodian non-use attestation through `R10T` is on record in `R10T-PIN` and must be re-attested again before `INT-06` lock.
- **Registered coverage, method, tolerances, failure rules / actual tests and denominators:**
  - Method: read-only `Stello.Trainer blind-audit --checks lock` (`0.29 s`, exit `0`). Fail-closed on any checksum mismatch/missing entry, family count or uniqueness error, role violation, inter-panel family/board overlap, or exposed dev `.sib` error. Zero protected examples read; zero `report`, `verify-split-v6`, or mixed-reader invocations.
  - Denominators verified: `20/20` checksum entries (`0` mismatch, `0` missing) + `2` accounted unlisted files (`22` total files: `manifests_sha256.txt` `1,858 B` `5B738F53DE6E2C5A...`, `val_dev_exact_pilot96.sib` `24,840 B` `4A66D4F27600DDBA...`); `67,245/67,245` ply-8 D4 families across `23` disjoint roles; `14/14` panels, `22,150/22,150` starts = `22,150` distinct families = `22,150` distinct boards (`0` role violations, `0` inter-panel family overlaps, `0` inter-panel board overlaps); `1,696` exposed dev `.sib` groups (`18,282` children, `0` errors).
- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - Output IDs (stored locally in git-ignored HOST-T scratch, `14,759 B` = `0.0141 MiB` total, `0` private-path strings):
    - `CTL03-LOCK-20270101-01/t_lock_blind_audit.json` (`6,112 B`, SHA-256 `1DA71214DD3E0634BEB9DDA73ACE9BE9DFCD2624C0B7E41FCDC40A3DC907527E`)
    - `CTL03-LOCK-20270101-01/ctl03_lock_manifest.json` (`8,647 B`, SHA-256 `44C9129C196FBE4117526AF30409027A7E46385C1FBBADD423956656F7EC6E94`)
  - Check status: **`T-LOCK = verified`** (`0` errors, `0` mismatches, `0` missing, `0` role/disjointness faults).
  - Reconciled exposure ledger (distinct ply-8 D4 families across all `23` roles; total = `67,245`; selection-fresh != unseen by A):

| Role | Category | Original | Prev. exposed | Committed | Spent | Quarantined | Remaining untouched | Panel SHA-256 prefix |
|---|---|---:|---:|---:|---:|---:|---:|---|
| `TRAIN_CORE` | Train | 41,009 | 41,009 | 0 | 0 | 0 | 0 | — |
| `TRAIN_EXCL_BOOK` | Book-excluded | 343 | 0 | 0 | 0 | 343 | 0 | — |
| `VAL_EARLY_STOP` | Early stop | 945 | 945 | 0 | 0 | 0 | 0 | — |
| `VAL_EXCL_BOOK` | Book-excluded | 6 | 0 | 0 | 0 | 6 | 0 | — |
| `VAL_DEV_EXACT` | Exposed dev | 200 | 200 | 0 | 0 | 0 | 0 | `A5F27A626DCF5F19` |
| `VAL_DEV_PLAY` | Exposed dev | 200 | 200 | 0 | 0 | 0 | 0 | `10A0B62058B60D75` |
| `RES_SP05_PILOT` | Exposed pilot | 500 | 500 | 0 | 500 | 0 | 0 | `FED887E79772BA8A` |
| `MPC_EXPOSED` | Exposed calibration | 1,289 | 1,289 | 0 | 0 | 0 | 0 | — |
| `RES_SP05_PRIMARY` | Locked SP05 reserve | 5,500 | 0 | 0 | 0 | 0 | 5,500 | `E980E3A4A2C9CD6D` |
| `RES_SP05_CHECK` | Locked SP05 reserve | 587 | 0 | 0 | 0 | 0 | 587 | `11F658F6DC1F771A` |
| `RES_SP05_QUALITY` | Locked SP05 reserve | 663 | 0 | 0 | 0 | 0 | 663 | `9FCCB3659E72DDCC` |
| `RES_SP06_PILOT` | SP06 reserve | 500 | 0 | 0 | 0 | 0 | 500 | `A7A1656BDA581E3E` |
| `RES_SP06_PRIMARY` | SP06 reserve | 5,500 | 0 | 0 | 0 | 0 | 5,500 | `6BF90A9D1C2E8A2E` |
| `RES_SP06_CHECK` | SP06 reserve | 587 | 0 | 0 | 0 | 0 | 587 | `157AAFDFA100C0B6` |
| `RES_SP06_QUALITY` | SP06 reserve | 663 | 0 | 0 | 0 | 0 | 663 | `2AA1AA8F8C038EFD` |
| `RES_05B_PILOT` | 05b reserve | 500 | 0 | 0 | 0 | 0 | 500 | `7821B1C1F826A5AF` |
| `RES_05B_PRIMARY` | 05b reserve | 5,500 | 0 | 0 | 0 | 0 | 5,500 | `C685A56388C93BBE` |
| `RES_05B_CHECK` | 05b reserve | 587 | 0 | 0 | 0 | 0 | 587 | `53315886DABA49D0` |
| `RES_05B_QUALITY` | 05b reserve | 663 | 0 | 0 | 0 | 0 | 663 | `FA8CDA6066D87837` |
| `MPC_SP05_CONFIRM` | MPC confirm | 28 | 0 | 0 | 0 | 0 | 28 | — |
| `MPC_SP06_CONFIRM` | MPC confirm | 29 | 0 | 0 | 0 | 0 | 29 | — |
| `MPC_05B_CONFIRM` | MPC confirm | 29 | 0 | 0 | 0 | 0 | 29 | — |
| `TEST_SEALED` | Sealed test | 1,417 | 0 | 0 | 0 | 0 | 1,417 | — |
| **Total** | **23 disjoint roles** | **67,245** | **44,143** | **0** | **500** | **349** | **22,753** | — |

  - Untouched protected breakdown (`22,753` total): **`21,250`** reserve families (`16,500` primary, `1,761` check, `1,989` quality, `1,000` untouched `sp06`/`05b` pilots) + **`86`** `MPC_*_CONFIRM` + **`1,417`** `TEST_SEALED`.
  - Absences/faults/invalidations: none for `T-LOCK`. (`T-BG`, `T-DEEP`, `T-PROV`, `T-YIELD`, `T-REF` are `not run` in this checkpoint per bounded scope.)
- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - `O-T-2027-01-01-01` budget: wall `<1 min` used of `30 min`; local scratch `0.0141 MiB` used of `256 MiB`.
  - `L07-CAP`: before = full (`0` used), reserved = `0`, used = `0`, remaining = full (`120` host-h, `960` core-h, `60` GPU-h, `32 GiB` scratch, `100,000` trajectory games, `2,000,000` label attempts, `50,000` parent attempts).
  - Protected exposures/slots: before = `0` debited, reserved = `0`, used = `0`, remaining = `21,250` untouched reserve families + `86` `MPC_*_CONFIRM` + `1,417` `TEST_SEALED`, `1` global native look unused.
  - Last good tuple: unchanged (`REF-20270101-01` / `BASE-20270101-01` on HOST-S; `CTL03-LOCK-20270101-01` `T-LOCK` verified on HOST-T).
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`CTL-03` checkpoint `lock` passed (`T-LOCK: verified`); unit `CTL-03` partial (`INV` not yet complete)**.
  - Next missing checkpoint: **`CTL-03`, checkpoint `inventory`** (`T-BG`, `T-DEEP`, `T-PROV`) on HOST-T in a fresh chat, followed by **`CTL-03`, checkpoint `yield`** (`T-YIELD`, `T-REF`) before `CTL-03` exit (`INV`) and `CTL-04`.
  - Owner stop: requires separate owner request and finite `O-T` authorization for `CTL-03 / inventory`. Stopped at `CTL-03 / lock` handoff.


---

## CTL-03 / inventory (`CTL03-INVENTORY-20270101-01`) — 2027-01-01 — HOST-T

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `CTL-03` / checkpoint `inventory` / `CTL03-INVENTORY-20270101-01` (independent of `CTL-01`/`CTL-02`).
  - Parent entries: `CTL-03 / lock` (`CTL03-LOCK-20270101-01`; local manifest `44C9129C196FBE4117526AF30409027A7E46385C1FBBADD423956656F7EC6E94`, `8,647 B`; blind-audit JSON `1DA71214DD3E0634BEB9DDA73ACE9BE9DFCD2624C0B7E41FCDC40A3DC907527E`, `6,112 B`), `R10T` (`Plans/stello-8-replanning-findings.md`, 2027-01-01), and `I05-B/D/P` (`Plans/stello-8-replanning-findings.md#r05-i---blind-inventory-request-and-result`).
  - Pre-append `Plans/stello-8-development-findings.md` observed unchanged on disk (`278,741 B`, SHA-256 `7079CA5A26AB9682D9BDBF4046B1078E2DD524F3B07B71355FCDE85F4AA48F4A`).
  - Verified input digests (full SHA-256):
    - `BlindAuditCommand.cs`: `F3E6FE9645983D6070548EEF584C749DC53B11E06FE3FA4FF6AED72728291540`
    - `Stello.Trainer.dll` (Release): `018F74704FDFB641ADE5B46F1A9A555E78F7DCC8358B191921BE571B636BFCA7`
    - `T-LOCK` continuity (re-verified): `manifests_sha256.txt` `5B738F53DE6E2C5A18BD85747CC8BB92EDAC36CABB1A4F7B44122CAAE4276BB7`, `ply8_family_partition.tsv` `0D98528939D2680CC5BEA937FF3220A91C1A4D77180171B79CB4BA907848A960`, `panels_manifest.json` `8933470E788842C26476923324514576DBFF8FC169C158E0B5A7700F9A155958`
    - `T-BG` manifests: `manifest.txt` `11B1FA9F6A64AC93A12B5E27A4615ECE40E703DAFF545834FEAC33BEA0328EDE`, `manifest.json` `CDDB00EF418811C9F3AFBCE022FA92723A1866A698ED7C9EE456C12E6EF1C83E`
    - `T-BG` ordered data/sidecar digests: `all_data_sha256` `9516e8a8fd172c09a7ddafd997a9a45a323df484e58fd9a4f08ea1eb3c0491a3` (matches manifest & `I05-B` prefix `9516e8a8`), `all_prov_sha256` `d33895e2d6fee856849b6de65a5ddc8b64dceb133fe25315b2beb41ead72bcae`
    - `T-DEEP` ordered union digests: `sp05-clean-r/tier1_d14_20e` `a34ea255ce691d9b5670a8dae1f3408daa093f0b3c8249e865bbcf94a3d3e718`, `sp05-clean-r/tier2_d16_21e` `5e7082e43fc588a995c593699a36aa160a7de9e9bc6d7ff794de9ef4afd9059c`, `sp05-s2-c1` `441e90d0fca63bcdcfecf02a9ef85ad23558196031c62219c8fa76c76ff1314e`, `sp05-s2-c2` `d27cb1aa86d8c231707d2848fe4157f37399c0eb9ada952aa512cbd39bb675f3`, combined union `bdef6a5cff48d0aed3fcf6b11ddac0d71a01df485bb2ca5180fd663fb06d066b`
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Approvals: `START-2027-01-01-01` (carried forward), `O-T-2027-01-01-02` (read-only HOST-T custodian `T-BG`/`T-DEEP`/`T-PROV` inventory verification + `T-LOCK` continuity; max 30 min wall, max 256 MiB local scratch; `L07-CAP` untouched), plus explicit owner request to append this handoff to `Plans/stello-8-development-findings.md`.
  - Custodian non-use attestation: Owner attests zero intervening access or use of any protected panel or stream since `R10T` (`2027-01-01`) and `CTL03-LOCK-20270101-01`.
  - Host pin (HOST-T): Windows 11 Home (`10.0.26300`), AMD Ryzen 7 7800X3D (`8C/16T`), `31.14 GiB` RAM (`24.87 GiB` free), NVIDIA GeForce RTX 4080, `.NET 10.0.405`.
  - Git pin: branch `main`, HEAD `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`; `Stello.Net/tools/Stello.Trainer` diff count `0` (pre-existing CTL-01 working-tree entries untouched).
  - Intervening write continuity: `manifest_dir_latest_write_utc = 2026-12-20T00:08:06.6667865Z`, `training_data_latest_dir_write_utc = 2026-12-20T23:28:37.7104336Z`, `benchmark_results_latest_write_utc = 2026-12-31T06:34:43.3418768Z` (`0` intervening writes since `CTL03-LOCK-20270101-01`).
  - Evidence / counterevidence: all `T-LOCK`, `T-BG`, and `T-DEEP` digests and counts match `I05-B/D` and `R10T` identically; `T-PROV` reproduces the exact two isolated, remediable `R10T` stream defects (`5` midgame-sentinel `ExactEndgame` conflicts and minor cross-role D4 board transpositions) while confirming `0` `TEST_SEALED`, `MPC`, or exact protected panel-start leaks. Unfiltered admission remains blocked until `CTL-04`'s restricted stream reader applies both filters and fixes `LabeledData.FromSearchResult` and `MpcCommand`.
- **Registered coverage, method, tolerances, failure rules / actual tests and denominators:**
  - Method: read-only `Stello.Trainer blind-audit --checks lock,bg,deep,prov --v0002-sample 1000` (`182.92 s` = `3m 03s`, `workers=8`, exit `1` due to expected `T-PROV=mismatch`). Zero file moves, zero protected example outputs/leaks, zero scoring/allocation/regeneration, zero `report`/`verify-split-v6`/mixed-reader runs, zero production edits, zero commits/pushes.
  - Actual denominators verified:
    - `T-LOCK` continuity: `20/20` checksum entries (`0` mismatch/missing), `67,245` ply-8 families, `14` panels (`22,150/22,150` starts/families, `0` role violations, `0` inter-panel overlaps), `1,696` exposed dev `.sib` groups (`18,282` children, `0` errors).
    - `T-BG`: `sp05-bin-v7`, `include_0001 = false` (`v0002` only), `conversion_cap = 10,000,000`, `52,000,000` games replayed (`0` lines skipped), `312/312` `.bin`+`.bin.prov` pairs across `6` streams (`52` disc slices `D12..63` each, `626` files incl. 2 manifests; `0` missing/extra/truncated/count-mismatch), `0/312` data hash mismatches, `0/312` sidecar hash mismatches, **`316,326,253`** total rows (`train=287,594,362`, `validation=6,570,137`, `val_dev_exact=1,418,565`, `val_dev_play=1,404,616`, `test=9,715,622`, `mpc=9,622,951`).
    - `T-DEEP`: `1,522/1,522` files across 4 flat directories (`0` subdirs/extra/tmp/empty/truncated/trailing-byte-sib/orphan/sidecar-count anomalies); exact union = **`13,256,094` `.lab` + `4,173,647` `.sib` children (`415,576` groups: `409,424` tr + `6,152` val) = `17,429,741` records** (`1,396,041,584 B` payload, exact match to `I05-SUM`).
    - `T-PROV`: all **`333,755,994`** rows (`316,326,253` bg + `17,429,741` deep), `415,576` `.sib` groups, `52` MPC slices, and `1,000` stratified `TRAIN_CORE` `v0002` transcript replays.
- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - Output IDs (stored locally in git-ignored HOST-T scratch, `273,522 B` = `0.2609 MiB` total, `0` private-path strings):
    - `CTL03-INVENTORY-20270101-01/t_inventory_blind_audit.json` (`262,179 B`, SHA-256 `EAFEB9770C11C1639965F49283793AFCD7D0A7F9C35438BA7A18E5E3DF55874E`)
    - `CTL03-INVENTORY-20270101-01/ctl03_inventory_manifest.json` (`11,343 B`, SHA-256 `2C5457D341E496353815734CA4C1CCC6E390F4DC9398B169DC8D103716C17815`)
  - Check statuses:
    - **`T-LOCK` continuity:** **`verified`** (`0` errors)
    - **`T-BG`:** **`verified`** (`0` errors; 100% match to `I05-B` and `R10T`)
    - **`T-DEEP`:** **`verified`** (`0` errors; 100% match to `I05-D`, `I05-SUM`, and `R10T`)
    - **`T-PROV`:** **`mismatch`** *(exact reproduction of the two isolated, remediable `R10T` defects; zero `TEST_SEALED`/`MPC`/panel-start leaks)*
    - **`T-YIELD` / `T-REF`:** **`not run`** (deferred to `CTL-03 / yield` per bounded scope)
  - `T-DEEP` per-directory reconciliation:

| Directory | Files (`.lab`/`.sib`/`.prov`) | Discs | Train `.lab` | Val `.lab` | Train `.sib` groups (children) | Val `.sib` groups (children) | Total records | Ordered union SHA-256 prefix | Anomalies |
|---|---:|---|---:|---:|---:|---:|---:|---|---:|
| `sp05-clean-r/tier1_d14_20e` | `548` (`186`/`88`/`274`) | `D12..58` | `6,101,180` | `243,823` | `110,000` (`1,078,279`) | `4,149` (`40,969`) | `7,464,251` | `a34ea255ce691d9b` | `0` |
| `sp05-clean-r/tier2_d16_21e` | `546` (`185`/`88`/`273`) | `D12..58` | `3,009,979` | `119,792` | `65,785` (`646,395`) | `2,003` (`19,802`) | `3,795,968` | `5e7082e43fc588a9` | `0` |
| `sp05-s2-c1` | `218` (`70`/`39`/`109`) | `D12..53` | `989,242` | `0` | `58,500` (`599,088`) | `0` (`0`) | `1,588,330` | `441e90d0fca63bcd` | `0` |
| `sp05-s2-c2` | `210` (`66`/`39`/`105`) | `D14..53` | `2,792,078` | `0` | `175,139` (`1,789,114`) | `0` (`0`) | `4,581,192` | `d27cb1aa86d8c231` | `0` |
| **Combined union** | **`1,522`** (`507`/`254`/`761`) | **`D12..58`** | **`12,892,479`** | **`363,615`** | **`409,424`** (`4,112,876`) | **`6,152`** (`60,771`) | **`17,429,741`** | **`bdef6a5cff48d0ae`** | **`0`** |

  - `T-PROV` reconciled findings & exceptions:
    - **Clean invariants:** `0` provenance field errors, `0` role/manifest violations, `0` `Bound`/`TimedOut`/`WinSentinelHeuristicAnomalies` rows, `0` `Train vs TEST_SEALED`, `0` `Train vs MPC`, `0` `Train vs exact protected panel starts`; `415,576` `.sib` groups = `415,342` unique parent reconstructions + `234` mathematically non-unique inverse parents (`196` 2-cand, `13` 3-cand, `25` 4-cand), `0` corrupt groups, `0` group-family errors; **`0/52`** `sp05-bin-v7` `Split.Mpc` slices above `500,000` (min `20,071`@`D12`, max **`203,546`@`D47**; `0` cap-500k index/role misalignments; `9,328,830` `MPC_EXPOSED` + `88,233`/`102,774`/`103,114` `MPC_{SP05,SP06,05B}_CONFIRM` heavily interleaved with `575,552` role transitions); **`1,000/1,000`** stratified `TRAIN_CORE` `v0002` transcript replays verified (`0` failed).
    - **Defect 1 (exact-endgame conflicts, reproduced):** **`5`** `ExactEndgame` score conflicts across `4,615,615` `ExactEndgame` rows (`4,604,884` unique boards): `D36` ×2 (`tier1` `ach=13/11`, `s2-c2` `ach=18/16`), `D43` ×2 (`tier2` `ach=21/12`), `D45` ×1 (`tier1` `ach=19/10`), all `self` vs `sib` with `AchievedDepth < 64 - D` (`R10T`-diagnosed `LabeledData.FromSearchResult` selective midgame `WinScoreSentinel` bug; `CTL-04` must quarantine/downgrade `AchievedDepth < 64 - D` rows and fix `FromSearchResult`).
    - **Defect 2 (cross-role D4 board transpositions, reproduced):** `Train vs val_dev_*` = `1,127` (`638` deep `.lab` + `489` deep `.sib`, plus `238` `.sib` parents), `Train vs VAL_EARLY_STOP` = `3,777` (`1,135` bg + `1,450` deep `.lab` + `1,192` deep `.sib`), `bg Train vs 1-ply protected panel children` = `1,215` (`0` deep hits), `Val vs protected/val_dev` = `24` (`16` bg Val vs panel 1-ply children + `6` deep Val `.lab` + `2` deep Val `.sib` vs `val_dev_*`, plus `1` Val `.sib` parent), `val_dev_exact vs val_dev_play` = `168`, `test vs mpc` = `6,467`. (`CTL-04`'s restricted stream reader must scrub all cross-role D4 transpositions before fitting; zero regeneration of raw disk files needed.)
- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - `O-T-2027-01-01-02` budget: wall `~4 min` (`182.92 s` `blind-audit`) used of `30 min`; local scratch `0.2609 MiB` used of `256 MiB`.
  - `L07-CAP`: before = full (`0` used), reserved = `0`, used = `0`, remaining = full (`120` host-h, `960` core-h, `60` GPU-h, `32 GiB` scratch, `100,000` trajectory games, `2,000,000` label attempts, `50,000` parent attempts).
  - Protected exposures/slots: before = `0` debited, reserved = `0`, used = `0`, remaining = `21,250` untouched reserve families + `86` `MPC_*_CONFIRM` + `1,417` `TEST_SEALED`, `1` global native look unused.
  - Last good tuple: unchanged (`REF-20270101-01` / `BASE-20270101-01` on HOST-S; `CTL03-LOCK-20270101-01` `T-LOCK` verified and `CTL03-INVENTORY-20270101-01` `T-BG`/`T-DEEP` verified, `T-PROV` reconciled with the two known remediable `CTL-04` defects on HOST-T).
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`CTL-03` checkpoint `inventory` complete (`T-LOCK` continuity: `verified`, `T-BG`: `verified`, `T-DEEP`: `verified`, `T-PROV`: `mismatch` — exact match to the two known remediable `R10T` defects, zero `Test`/`MPC`/panel-start leaks); unit `CTL-03` partial (`INV` not yet sealed)**.
  - Next missing checkpoint: **`CTL-03`, checkpoint `yield`** (`T-YIELD`, `T-REF`) on `HOST-T` in a fresh chat to complete and seal `INV` before `CTL-04`.
  - Owner stop: requires separate owner request and finite `O-T` authorization for `CTL-03 / yield`. Stopped at `CTL-03 / inventory` handoff.


---

## CTL-03 / yield (`CTL03-YIELD-20270101-01`) & INV exit (`INV-20270101-01`) — 2027-01-01 — HOST-T

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `CTL-03` / checkpoint `yield` (`CTL03-YIELD-20270101-01`) & **`INV` exit (`INV-20270101-01`)** (independent of `CTL-01`/`CTL-02`).
  - Parent entries (all re-verified pre-run, 100% match):
    - Pre-append `Plans/stello-8-development-findings.md` (`290,620 B`, SHA-256 `D0BE8F3B64FEA4B15AE67CC74BCA410E9CC4CCCC7022AB90753493647D8201C8`)
    - Prior checkpoint 1 (`CTL03-LOCK-20270101-01`): local manifest `8,647 B` (`44C9129C196FBE4117526AF30409027A7E46385C1FBBADD423956656F7EC6E94`), blind-audit JSON `6,112 B` (`1DA71214DD3E0634BEB9DDA73ACE9BE9DFCD2624C0B7E41FCDC40A3DC907527E`)
    - Prior checkpoint 2 (`CTL03-INVENTORY-20270101-01`): local manifest `11,343 B` (`2C5457D341E496353815734CA4C1CCC6E390F4DC9398B169DC8D103716C17815`), blind-audit JSON `262,179 B` (`EAFEB9770C11C1639965F49283793AFCD7D0A7F9C35438BA7A18E5E3DF55874E`)
    - Historical targets: `I05-Y/R` and `R10T` (`Plans/stello-8-replanning-findings.md`, 2027-01-01).
  - Verified tool & continuity digests (full SHA-256):
    - `BlindAuditCommand.cs`: `F3E6FE9645983D6070548EEF584C749DC53B11E06FE3FA4FF6AED72728291540`
    - `Stello.Trainer.dll` (Release): `018F74704FDFB641ADE5B46F1A9A555E78F7DCC8358B191921BE571B636BFCA7`
    - `T-LOCK` continuity (re-verified): `manifests_sha256.txt` `5B738F53DE6E2C5A18BD85747CC8BB92EDAC36CABB1A4F7B44122CAAE4276BB7`, `ply8_family_partition.tsv` `0D98528939D2680CC5BEA937FF3220A91C1A4D77180171B79CB4BA907848A960`, `panels_manifest.json` `8933470E788842C26476923324514576DBFF8FC169C158E0B5A7700F9A155958`
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Approvals: `START-2027-01-01-01` (carried forward), `O-T-2027-01-01-03` (read-only HOST-T custodian `T-YIELD`/`T-REF` verification + `T-LOCK`/prior-manifest continuity + `INV-20270101-01` seal; max 30 min wall, max 256 MiB local scratch; `L07-CAP` untouched), plus explicit owner request to append this handoff to `Plans/stello-8-development-findings.md`.
  - Custodian non-use attestation: Owner attests zero intervening access or use of any protected panel or stream since `R10T` (`2027-01-01`), `CTL03-LOCK-20270101-01`, and `CTL03-INVENTORY-20270101-01`.
  - Host & resource pin (`HOST-T`): Windows 11 Home (`10.0.26300`), AMD Ryzen 7 7800X3D (`8C/16T`), `31.14 GiB` RAM (`25.00 GiB` free), NVIDIA GeForce RTX 4080 (`16,376 MiB` VRAM, `14,905 MiB` free, `1,144 MiB` used, driver `621.40`, CUDA UMD `13.5`), disks `C: 330.26 GiB` / `D: 456.62 GiB` / `E: 1,025.98 GiB` free (`Training data/` = `68,519,697,485 B` = `63.81 GiB`; ample `>330 GiB` rollback & `32 GiB` `L07-CAP` scratch headroom), `.NET 10.0.405`, `Node v24.22.3`, `Python 3.14.11` (`torch=False`, `numpy=False`, `conda=not found`, `uv=not found`, `nvcc=not found`; `clang++` and `cmake` present in standard install dirs, not on default shell PATH).
  - Git pin: branch `main`, HEAD `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`; `Stello.Net/tools/Stello.Trainer` diff count `0` (pre-existing CTL-01 working-tree entries untouched).
  - Intervening write continuity: `manifest_dir_latest_write_utc = 2026-12-20T00:08:06.6667865Z`, `training_data_latest_dir_write_utc = 2026-12-20T23:28:37.7104336Z`, `benchmark_results_latest_write_utc = 2026-12-31T06:34:43.3418768Z` (`0` intervening writes since `CTL03-INVENTORY-20270101-01`).
  - Evidence / counterevidence:
    - All `52` disc slices (`D12..63`) in `T-YIELD` reconcile 100% row-for-row to `R10T-YIELD`. `blind-audit` reports `YieldStatus = mismatch` solely because of the two known upstream `T-PROV` defects (`5` midgame-sentinel `ExactEndgame` conflicts + minor cross-role D4 transpositions); reconstructed nonprotected yield counts are verified, while **historical optimizer consumption remains `unknown`** (explicitly separated from the reproducible view below; `.ckpt.counts` proves `s2_c2`/`s1_opt` ran uncapped `10M/D` bg on stages `7..58`, but full historical `W3_clean6` per-dir weights, sibling scales, Adam rate/patience, and `--clip-pred` are **missing** on disk and are NOT claimed as reproduced).
    - `T-REF` verifies `6/6` reference models, `16/16` `Stello.Cpp/ref/*.dll` (all 15 `R10T` DLLs unchanged + `stello_engine_bx_bb5aa83.dll` `29031377...` matching `REF-20270101-01` `B-X` and local `clang-release`), RAM/VRAM, and `>330 GiB` disk headroom, while recording two explicit `missing` gaps: (1) full `W3_clean6` CLI recipe flags (`EV-02` must register a fresh explicit `L0` recipe), and (2) CUDA-enabled PyTorch GPU runtime on `HOST-T` (must be installed/verified before `EV-03`/`EV-04`; does not block `CTL-04`).
- **Registered coverage, method, tolerances, failure rules / actual tests and denominators:**
  - Method: read-only `Stello.Trainer blind-audit --checks lock,yield,ref --v0002-sample 0` (`188 s` = `3m 08s`, `workers=8`, `capDefault=2,000,000`, exit `2` due to expected `T-PROV=mismatch`), plus read-only host hardware/toolchain/disk metadata queries. Zero file moves, zero protected example outputs/leaks, zero scoring/allocation/regeneration, zero `report`/`verify-split-v6`/mixed-reader runs, zero production edits, zero commits/pushes.
  - Actual denominators verified: `T-LOCK` continuity (`20/20` checksums, `67,245` families, `14/14` panels, `22,150` starts, `0` errors), all `52` disc slices (`D12..63`) across `287,594,362` `TRAIN_CORE` bg + `17,005,355` `TRAIN_CORE` deep (`12,892,479` `.lab` + `4,112,876` `.sib`, `409,424` Train `.sib` groups) + `6,570,137` `VAL_EARLY_STOP` bg + `363,615` `VAL_EARLY_STOP` deep `.lab` + all `60` `stello16` stages, `6/6` reference models, `sp05-models/` (`48` `.bin`, `13` `.ckpt`/`.raw`/`.counts`), root training dir (`75` `.bin`, `25` `.ckpt`, `19` `.raw`/`.counts`, `10` `.csv`), and `16/16` `Stello.Cpp/ref/*.dll`.
- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - Output IDs (stored locally in git-ignored HOST-T scratch `scratch/ctl03-yield/CTL03-YIELD-20270101-01/`, `292,632 B` = `0.2791 MiB` total, `0` private-path strings):
    - `t_yield_ref_blind_audit.json` (`263,106 B`, SHA-256 `EE992E564630B4591D87491F82060ADFA30146EFB07576BA27C4568869B27183`)
    - `ctl03_yield_manifest.json` (`23,779 B`, SHA-256 `1930CB05359DA4878C30F5708D1FCB3A140F87858FD1321847E2D07AACA5E092`)
    - **`inv_20270101_01_manifest.json`** (`5,747 B`, SHA-256 **`F2B1D84AE5E886FAF1E539C70E73C3AB47712E443DF2DC8A2A8D37E1D4C51342`**)
  - **`T-YIELD` reconstructed reproducible `TRAIN_CORE` view** *(pre-`CTL-04` `<0.2%` sentinel-exact & cross-role D4 scrub; historical optimizer consumption = `unknown`)*:

| Band | BG stored (`unique`) | BG `cap 2M` unique | Deep `.lab` + `.sib` (`all unique`, `dup`) | Deep upgrades BG / New vs BG | Exact / Heur (`Bound=0`) | `.sib` groups (`unique P`, `rep P`, `ambig`, `zero-pair`) | Reliable pairs all (`unique P`) | Parent-norm pair mass all (`unique P`) | `--dedup best` unique (`2M cap` / `uncapped`) |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| `D12..15` | `5,911,335` (`1,987,526`) | `1,862,068` | `720,904` + `143,203` (`770,971`, `93,136`) | `670,187` / `100,784` | `276` / `863,831` | `17,424` (`16,207`, `1,217`, `0`, `26`) | `465,991` (`429,804`) | `59,780.3` (`55,320.4`) | `1,972,753` / `2,088,310` |
| `D16..23` | `38,921,363` (`30,949,896`) | `13,238,509` | `2,325,922` + `822,615` (`3,064,697`, `83,840`) | `2,071,913` / `992,784` | `708` / `3,147,829` | `80,000` (`77,842`, `2,157`, `1`, `90`) | `3,571,216` (`3,476,436`) | `358,639.6` (`348,932.8`) | `14,937,321` / `31,942,680` |
| `D24..31` | `48,525,209` (`45,624,312`) | `15,464,538` | `2,672,258` + `947,963` (`3,601,973`, `18,248`) | `2,362,499` / `1,239,474` | `4,601` / `3,615,620` | `80,000` (`79,658`, `335`, `7`, `237`) | `4,857,967` (`4,838,191`) | `420,245.8` (`418,488.0`) | `18,069,013` / `46,863,786` |
| `D32..39` | `48,678,071` (`47,728,437`) | `15,850,192` | `2,679,175` + `914,537` (`3,584,404`, `9,308`) | `2,360,189` / `1,224,215` | `13,930` / `3,579,782` | `80,000` (`79,934`, `48`, `18`, `372`) | `4,595,079` (`4,592,380`) | `407,929.6` (`407,679.1`) | `18,595,234` / `48,952,652` |
| `D40..44` | `30,430,054` (`30,136,396`) | `9,956,985` | `1,527,578` + `505,156` (`2,027,563`, `5,171`) | `1,325,077` / `702,486` | `739,085` / `1,293,649` | `50,000` (`49,977`, `3`, `20`, `280`) | `2,177,742` (`2,177,641`) | `218,223.4` (`218,197.4`) | `11,524,956` / `30,838,882` |
| `D45..52` | `48,666,846` (`48,349,099`) | `15,955,212` | `1,778,865` + `646,020` (`2,416,737`, `8,148`) | `1,440,337` / `976,400` | `2,401,680` / `23,205` | `80,000` (`79,888`, `1`, `111`, `599`) | `2,340,687` (`2,340,563`) | `293,800.9` (`293,705.7`) | `17,880,324` / `49,325,499` |
| `D53..63` | `66,461,484` (`66,119,395`) | `21,951,651` | `1,187,777` + `133,382` (`1,319,649`, `1,510`) | `1,080,209` / `239,440` | `1,321,159` / `0` | `22,000` (`21,925`, `0`, `75`, `374`) | `350,259` (`350,187`) | `59,887.9` (`59,823.9`) | `22,905,710` / `66,358,835` |
| **Total `D12..63`** | **`287,594,362`** (`270,895,061`) | **`94,279,155`** | **`12,892,479`** + **`4,112,876`** (`16,785,994`, `219,361`) | **`11,310,411`** / **`5,475,583`** | **`4,481,439`** / **`12,523,916`** | **`409,424`** (`405,431`, `3,761`, `232`, `1,978`) | **`18,358,941`** (`18,205,202`) | **`1,818,507.6`** (`1,802,147.4`) | **`105,885,311`** / **`276,370,644`** |

  - **`T-YIELD` additional verified breakdowns:**
    - Caps & dedup (`--dedup best`): **`0`** deep `.lab` rows lost at `2M/D` cap, while `2M/D` bg cap drops **`176,615,906` (`65.2%`)** unique bg boards (`270,895,061 -> 94,279,155`). `2M/D` dedup: `118,569,084` pre -> `105,885,311` unique (`12,683,773` dropped; `16,785,994` deep = `4,470,858` exact + `12,315,136` heur; `89,099,317` bg). Uncapped dedup: `304,599,717` pre -> `276,370,644` unique (`28,229,073` dropped; `16,785,994` deep; `259,584,650` bg).
    - Deep Train by attained depth: `exact=4,481,439` (incl. `28,081` forced-cutoff/sentinel rows), `d18=2,774,917`, `d17=137,174`, `d16=3,547,693`, `d15=256,095`, `d14=4,456,074`, `d13=296,466`, `d12=993,308`, `d11=38,768`, `d10=23,320`, `d09=101`, `Bound=0`.
    - Deep Train by source (`13` distinct `TeacherConfigHash` values): `RelabeledEgaroucid=11,241,690`, `SelfPlaySibling=4,112,876`, `SelfPlayRoot=1,591,453`, `ForcedPass=59,336`; forced-pass flag rows `3,932`, sibling child overlap with `.lab` `98,832` and with bg `90,217`; `1,920` unique zero-pair parents; `D24..39` effective families `7,376.9–8,960.9`, max single-family share `0.431%`.
    - `VAL_EARLY_STOP` & 60-stage map: `6,570,137` bg (`6,234,398` unique) + `363,615` deep `.lab` (`362,456` unique); stages `7..53` (`D12..58`) have `>=40,673` unique deep Train and `>=940` unique deep Val (`0` stages triggering `<500` train or `<50` val fallback); stages `54..58` (`D59..63`) are bg-only (`5.84M–6.03M` unique Train); stages `0..6` and `59` have `0` rows.
  - **`T-REF` verified reference assets (`6/6` models, `16/16` `Stello.Cpp/ref/*.dll`):**
    - `A_tracked` == `A_training_copy`: `9,154,938 B`, `6840E3C0EFD96715165074BE6709C2A7BBF2CDA6AAFE841F1E1D8256396DB3AE` (`stello16`, 60 stages, `u=16`, 2D mob; no `.ckpt`/`.raw`/`.counts`)
    - `R_clean`: `11,300,462 B`, `A9A47591E62035D1A65FFB670C175011022FFA87995802391EE09152E12C0A95` (`stello16`; `SRNDv1`/`SCNTv1` `52/60 × 320,302`, `eof=True`)
    - `C2_shrunk`: `10,408,885 B`, `440423F0424607921133F5E0B005A1F7657556239700B73E6892385A3DFC5D2B` (`stello16`; `SRNDv1`/`SCNTv1` `52/60 × 320,302`, `eof=True`)
    - `Tier2`: `8,921,653 B`, `C56FC7CFE6F9FE296B53E67EC9A9CC30EBB36780A21C00D47577FFB1B62AB8F8` (`stello16`; `SRNDv1`/`SCNTv1` `53/60 × 320,302`, `eof=True`)
    - `stello17`: `9,322,965 B`, `8FB97FEF9544AB06826DF34DE6132CFEF974EEC1CFE6DD1714ECC0DE43DF30F2` (`stello17`, 60 stages, `u=16`, 2D mob; no `.ckpt`/`.raw`/`.counts`)
    - `Stello.Cpp/ref/`: `16/16` DLLs hashed (all `15` `R10T` DLLs unchanged + `stello_engine_bx_bb5aa83.dll` `10,045,440 B`, `29031377858AACBFDD2C976F7A696133090D7967E183F7E9FFFE8BEB3BBAE68D`, matching `REF-20270101-01` `B-X` and local `Stello.Cpp/build/clang-release/stello_engine.dll`).
  - **Sealed `INV-20270101-01` six-check reconciliation:**

| Check | Status | Reconciled summary & exceptions |
|---|---|---|
| `T-LOCK` | **`verified`** | `20/20` checksums, `67,245` ply-8 D4 families across `23` disjoint roles, `14/14` panels (`22,150` starts, `0` overlaps/violations), `21,250` untouched reserve families + `86` `MPC_*_CONFIRM` + `1,417` `TEST_SEALED`, `0` intervening writes/access. |
| `T-BG` | **`verified`** | `sp05-bin-v7`, `v0002` only, `52M` games, `312/312` data+sidecar pairs, `0` hash/count/truncation errors, `316,326,253` rows across `6` streams (`all_data` `9516e8a8...`, `all_prov` `d33895e2...`). |
| `T-DEEP` | **`verified`** | `1,522/1,522` files across `4` flat dirs, `0` anomalies, `13,256,094` `.lab` + `4,173,647` `.sib` children (`415,576` groups) = `17,429,741` records (`1,396,041,584 B`, union `bdef6a5c...`). |
| `T-PROV` | **`mismatch`** | Exact reproduction of the two isolated, remediable `R10T` defects across `333,755,994` rows (`5` midgame-sentinel `ExactEndgame` conflicts; minor cross-role D4 transpositions). Zero `TEST_SEALED`/`MPC`/exact panel-start leaks; `0/52` MPC slices `>500k` (max `203,546`@`D47`); `1,000/1,000` `v0002` replays verified. Blocks unfiltered admission until `CTL-04` restricted stream reader applies both filters + fixes `LabeledData.FromSearchResult` and `MpcCommand`. |
| `T-YIELD` | **`verified`** *(reconstructed view)* / **`unknown`** *(historical consumption)* / **`mismatch`** *(upstream `T-PROV`)* | 100% row-exact match to `R10T-YIELD` across all `52` discs (`270.90M` unique bg + `16.79M` unique deep Train; `0` deep cap loss at `2M/D`; `65.2%` unique bg dropped by `2M/D` default; `405,431` unique parents; `18.21M` unique-parent reliable pairs; `1,802,147.4` unique parent-norm mass). Historical optimizer consumption explicitly marked `unknown`. |
| `T-REF` | **`verified`** *(assets/hardware)* / **`missing`** *(full `W3_clean6` recipe & GPU PyTorch/CUDA)* | `6/6` models, `16/16` `Stello.Cpp/ref` DLLs (incl. `B-X`), `7800X3D`/`31.14 GiB` RAM/`RTX 4080` `16 GiB` VRAM/`330+ GiB` free disk verified; full `W3_clean6` CLI flags `missing` (register fresh `L0` in `EV-02`, no reproduction claimed); PyTorch/CUDA `missing` (provision before `EV-03`/`EV-04`). |

- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - `O-T-2027-01-01-03` budget: wall `~4 min` (`188 s` `blind-audit`) used of `30 min`; local scratch `0.2791 MiB` (`292,632 B`) used of `256 MiB`.
  - `L07-CAP`: before = full (`0` used), reserved = `0`, used = `0`, remaining = full (`120` host-h, `960` core-h, `60` GPU-h, `32 GiB` scratch, `100,000` trajectory games, `2,000,000` label attempts, `50,000` parent attempts).
  - Protected exposures/slots: before = `0` debited, reserved = `0`, used = `0`, remaining = `21,250` untouched reserve families + `86` `MPC_*_CONFIRM` + `1,417` `TEST_SEALED`, `1` global native look unused.
  - Last good tuple: `REF-20270101-01` (`66D72CBA...`) + `BASE-20270101-01` (`4A1A4460...`) on `HOST-S`, plus **`INV-20270101-01`** (`F2B1D84A...`) on `HOST-T`.
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`CTL-03` COMPLETE — `INV-20270101-01` SEALED** (`T-LOCK`/`T-BG`/`T-DEEP` `verified`; `T-YIELD` reconstructed view `verified` / historical consumption `unknown`; `T-REF` assets & hardware `verified` / `W3_clean6` full flags & PyTorch/CUDA `missing`; `T-PROV` `mismatch` reproducing the two known isolated, remediable `R10T` defects with zero `Test`/`MPC`/panel-start leaks).
  - Next eligible unit: **`CTL-04` (Stream and truth)** in a fresh chat (both conjunctive prerequisites **`REF-20270101-01`** and **`INV-20270101-01`** are now sealed).
  - `CTL-04` prerequisites: separate owner **`O-S` + `O-T`** approvals; restricted custodian-attested stream reader enforcing (a) midgame-sentinel `ExactEndgame` quarantine (`AchievedDepth < 64 - D`) + `LabeledData.FromSearchResult` fix, (b) complete cross-role D4 board exclusion (`VAL_DEV_*`, `VAL_EARLY_STOP`, protected panel starts + 1-ply children), and (c) `MpcCommand` `>500k` original-index join fix + `MPC_EXPOSED` allow-list; synthetic fail-closed tests and independent cold exact oracle audits on sampled `TRAIN_CORE` parents and all children (`L07-CAP` applies to learning audits). Later non-`CTL-04` prerequisites: fresh `L0` recipe + uncapped bg (`--max-per-discs 10000000`) in `EV-02`, CUDA/PyTorch provisioning on `HOST-T` before `EV-03`/`EV-04`, and `T-LOCK` non-use re-attestation before `INT-06`.
  - Owner stop: requires separate owner request and finite `O-S` + `O-T` authorization for `CTL-04`. Stopped at `CTL-03 / yield (INV-20270101-01 exit)` handoff.


## CTL-04 / faults (`CTL04-FAULTS-20270101-01`) — 2027-01-01 — HOST-S

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `CTL-04` (Stream and truth) / checkpoint `faults` / `CTL04-FAULTS-20270101-01` (synthetic fail-closed tooling and rehearsal on `HOST-S`; `STREAM` NOT exited — checkpoints `join`, `lineage`, `labels`, and `stream` remain pending).
  - Parent & sealed prerequisite inputs (all re-verified pre-run, 100% match):
    - Pre-append `Plans/stello-8-development-findings.md`: `307,588 B`, SHA-256 `8B1E5417EE7F8B2BA8619BA79550FE8187796230A757F07BC67A6A29ACD22811`
    - Sealed `REF-20270101-01`: `Stello.Cpp/out/ctl01-ref/CTL01-RECON-20270101-01/manifest.json` (`15,670 B`, SHA-256 `66D72CBA9B4D8F07ECA6FD21AD5B84F6361176FFE341DAC824ACF6A3E22F9C57`)
    - Sealed `INV-20270101-01`: `scratch/ctl03-yield/CTL03-YIELD-20270101-01/inv_20270101_01_manifest.json` (`5,747 B`, SHA-256 `F2B1D84AE5E886FAF1E539C70E73C3AB47712E443DF2DC8A2A8D37E1D4C51342`)
    - Context only: `BASE-20270101-01` (`4A1A4460404DCB1DA7B44DE4663C077BA443579193E5726796CBA4AC34999389`)
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Approvals: `START-2027-01-01-01` (carried forward), `O-S-2027-01-01-17` (authorizes ONLY on `HOST-S`, synthetic inputs only: re-verify pin & digests; implement/harden restricted custodian-attested stream reader, blind exclusion interface, lineage/stream/label validation, and unit tests strictly inside `Stello.Net/tools/Stello.Trainer` + unit tests; build `Stello.Net/Stello.Net.slnx` Release `-warnaserror`; run new synthetic fail-closed tests + existing Trainer/Engine unit tests, zero `Stello.Ggs.Tests`, zero `Training data/` reads; save local manifest/results under `scratch/ctl04-stream/CTL04-FAULTS-20270101-01/`; append ONLY this `CTL-04 / faults` handoff; max 45 min wall, max 256 MiB local scratch; `L07-CAP` untouched; zero commits/pushes).
  - Pin & host (`HOST-S`): git HEAD `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5` (+ pre-existing `CTL-01` isolated capture tooling untouched), Windows 11 Home (`10.0.26300`), `.NET SDK 10.0.405` (`global.json` pins `10.0.100`).
  - Zero changes to `Stello.Cpp`, `Stello.Engine`, `Stello.Benchmark`, or production search/eval code. All `6/6` `REF-20270101-01` staged native/WASM/eval binaries verified bit-for-bit unchanged post-build (`B-X` `29031377...`, `clang-release` `29031377...`, `windows-ffi` `533BA83A...`, `wasm-st` `F1B0AB84...`, `wasm-mt` `1ED3AF54...`, incumbent `A` `6840E3C0...`).
  - Scoped `Stello.Trainer` + synthetic test additions/hardening:
    - Added [RestrictedStreamContract.cs](../Stello.Net/tools/Stello.Trainer/RestrictedStreamContract.cs) (`17,501 B`, `2BB064C17E02AF76...`): single-purpose `RestrictedStreamPurpose` (`TrainFitOrAcquisition`, `EarlyStopping`, `ExposedDevExactDecision`, `ExposedDevPlayDecision`, `MpcExposedFit`, `MpcExposedAudit`), typed `StreamFaultCode` + blind-safe `StreamContractViolationException`, custodian `RestrictedStreamAttestation` (`ExpectedShardSpec`, `RequiredCellSpec`), and `RestrictedReaderPolicy` (1-to-1 role separation, rejection of mixed/implicit readers, protected roles, exclusion removal, `report`, `regret-set-v6`, implicit `eval-regret`, `--lab-test`, `--split test`, and unproved `--fit <csv>`).
    - Added [BlindExclusionService.cs](../Stello.Net/tools/Stello.Trainer/BlindExclusionService.cs) (`29,008 B`, `E87737292587A26E...`): blind query-only `IBlindExclusionService` (zero enumeration/export of protected keys or paths), `MpcExposedPartition` (verified strictly disjoint `MPC_EXPOSED` fit/audit halves rejecting overlaps and `MPC_*_CONFIRM`), and `CustodianBlindExclusionBuilder` / `AttestedBlindExclusionService` (digest-sealed, asymmetric role protection rejecting `TRAIN_CORE` exclusions against `VAL_EARLY_STOP`/`VAL_DEV_*` so evaluation cases are never dropped to rescue Train, side-relative D4 keys + pass continuations without swapping non-pass sides, and protected panel starts + 1-ply children).
    - Added [RestrictedStreamReader.cs](../Stello.Net/tools/Stello.Trainer/RestrictedStreamReader.cs) (`83,642 B`, `6BB0AA6828D38ED0...`): custodian-attested fail-closed reader + independent semantic pair validator (`ValidateShardPairSemantics`), enforcing flat directory coverage (expected = found = checked, zero missing/extra/orphan/subdir), exact EOF framing (`.bin` 17 B, `.lab` 24 B, `.prov` 56 B, `.sib` 4 B header + 24 B/child rejecting 1–3 trailing bytes and zero-count headers), attested + semantic equal-length sidecar swap detection, strict side/role/manifest/disjoint-MPC/label checks, exact sibling parent/mask/orientation reconstruction distinguishing `WrongSide` / `ChildTransposition` / `IncompleteLegalMoveSet` / `DuplicateChildSquare` / `AmbiguousParent`, mandatory non-removable `IBlindExclusionService` (quarantining whole sibling groups on any parent/child exclusion), union-wide `ExactEndgame` conflict detection (including D4 rotations and pass continuations), and required positive per-cell acceptance denominators.
    - Added [Ctl04FaultsCommand.cs](../Stello.Net/tools/Stello.Trainer/Ctl04FaultsCommand.cs) (`84,075 B`, `77FC670A74482833...`) wired as `ctl04-faults` in [TrainerProgram.cs](../Stello.Net/tools/Stello.Trainer/TrainerProgram.cs) (`7,327 B`, `F9004DAA1CADE8BD...`): strictly synthetic-only rehearsal harness operating in an isolated temp folder.
    - Hardened [LabeledData.cs](../Stello.Net/tools/Stello.Trainer/LabeledData.cs) (`18,302 B`, `7133CB928A76D42A...`): `SiblingGroup.ReadAll` now rejects zero-count headers and 1–3 trailing EOF bytes; hardened [RegretCommand.cs](../Stello.Net/tools/Stello.Trainer/RegretCommand.cs) (`23,793 B`, `841BACF79D662121...`): removed implicit `Training data/stello-a1-v6/test-regret-v6.sib` default fallback.
    - Added [Ctl04FaultsTests.cs](../Stello.Net/Egaroucid.Engine.Tests/Ctl04FaultsTests.cs) (`22,834 B`, `2258A6EC13F77FB1...`): xUnit synthetic fail-closed test suite (zero `Training data/` references).
  - Counterevidence / notable pre-existing observation:
    - During synthetic testing, flipping a sibling child horizontally could land an `Own` disc on the original `ChildSquare`, initially mimicking a `(Own, Opponent)` side swap; fixed by exploiting occupancy invariance of side-swapping (checking D4 occupancy alignment first when occupancies disagree).
    - Running full `Egaroucid.Engine.Tests` surfaced **3 pre-existing out-of-scope legacy `Stello.Benchmark` DLL test failures** (`StelloV4_SearchesWhenReferenceLibraryIsPresent`, `StelloV5_SearchesWhenReferenceLibraryIsPresent`, `StelloV6_LoadsSearchesAndTearsDownAlongsideCurrentAndV5`): the pre-existing `CTL-01` edit in `Stello.Net/tools/Stello.Benchmark/StelloLibraryMatchPlayer.cs` unconditionally binds `stello_engine_large_pages`, which legacy `v4`/`v5`/`v6` DLLs do not export (`v7` `B-X` is unaffected). Untouched here because `O-S-2027-01-01-17` strictly forbids modifying `Stello.Benchmark`; logged for separate `Stello.Benchmark` cleanup before `INT-05`.
- **Registered coverage, method, tolerances, failure rules / actual tests and denominators:**
  - Build: `dotnet build Stello.Net\Stello.Net.slnx -c Release -warnaserror -p:StelloWasmThreads=required` -> **PASS** (`18/18` projects, `0` warnings, `0` errors, `5.97 s`; `Stello.Cpp` native/WASM targets reported `ninja: no work to do`).
  - Synthetic CLI rehearsal: `Stello.Trainer.exe ctl04-faults --json-out scratch/ctl04-stream/CTL04-FAULTS-20270101-01/ctl04_faults_rehearsal.json` -> **`76/76` PASS** (`9` positive controls + `67` negative planted-defect/access-control cases, `0` failed, **`0` missed defects**, `0.23 s`, `synthetic_only=True`):
    - Positive controls (`9/9`): clean single-purpose reads for all 6 purposes (`TRAIN_CORE`, `VAL_EARLY_STOP`, `VAL_DEV_EXACT`, `VAL_DEV_PLAY`, disjoint `MPC_EXPOSED` fit & audit), symmetric parent with D4-equivalent children accepted, cross-role D4 transposition exclusion dropping scalar + whole `.sib` group while preserving clean cells, pass-continuation exclusion without spurious non-pass side-swap, and whole-group midgame-sentinel quarantine policy.
    - Negative fail-closed cases (`67/67`): role separation & protected/mixed/implicit rejection (`21/21` incl. `TEST_SEALED`, `RES_*`, `MPC_*_CONFIRM`, mixed roles, empty roles, `report`, `regret-set-v6`, implicit `eval-regret`, `--lab-test`, `mpc --split test`, `mpc` without `--allowed-roles`, `mpc --fit` unproved CSV, `train --exclude-splits off`, implicit `train`, overlapping `MPC_EXPOSED` fit/audit partition, manifest digest mismatch), exclusion non-removal & asymmetric protection (`6/6`), missing shard/sidecar (`2/2`), extra shard/tmp/subdir (`3/3`), empty required cell/D (`3/3`: 0-byte shard, missing required D, all rows excluded), truncated tails (`7/7`: `.bin`, `.lab`, `.prov`, `.sib` payload, and `.sib` 1, 2, and 3 trailing bytes), equal-length sidecar swap (`5/5`: attested same-D same-role same-count swap + 4 independent semantic swaps across D, `.lab` metadata, `.sib`, and `D=12` `.bin`), wrong side (`6/6`: invalid byte, `.sib` swapped perspective, `.sib` intra-group disagreement, `.bin` forced-pass swapped side, `D=12` parity violation, terminal score sign inversion), child transposition (`2/2`), incomplete legal move set & duplicate square (`3/3`), wrong role & manifest/partition mismatch (`6/6`), conflicting exacts (`3/3`: two shards, D4-rotated `.lab` vs `.sib`, pass-continuation sign conflict), invalid labels (`2/2`: midgame-sentinel exact under default fail-closed policy, `Bound`/timeout), pre-ply-8 rejection (`1/1`).
  - Unit test suites (all `--no-build -c Release`, zero `Training data/` reads, `Stello.Ggs.Tests` not run):
    - `Egaroucid.Engine.Tests` (`Ctl04FaultsTests` `7/7` PASS, `BlindAuditTests` `6/6` PASS, `Sp05AuditTests` `14/14` PASS, `ExternalMatchAdapterTests` `28/28` PASS, `MatchAdapterTests` `22/22` PASS, `MatchResumeTests` `9/9` PASS, `MatchWorkerTests` `30/30` PASS, `Phase1CliRegressionTests` `13/13` PASS, `StelloLibraryMatchTests` `36` PASS / `8` expected SKIP for absent optional legacy `v3.0` Rust DLL / `3` pre-existing out-of-scope legacy `v4`/`v5`/`v6` `Stello.Benchmark` DLL failures) -> `165` passed, `8` skipped, `3` pre-existing out-of-scope failures (`1m 15s`); **100% (`32/32`) of Trainer test methods passed**.
    - `Stello.Engine.Tests` -> **`593/593` PASS** (`0` failed, `0` skipped, `12 s`).
    - `Stello.Ggs.Tests` -> `not run` (explicitly excluded by `O-S-2027-01-01-17`).
- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - Local run artifacts under git-ignored `scratch/ctl04-stream/CTL04-FAULTS-20270101-01/` (`1,172,825 B` = `1.1185 MiB` total):
    - `manifest.json` (`26,581 B`, SHA-256 `EDD20BA9EB6ABD9482D91327DBA52F10CD83DD2012CFC9BBABCAFDA0ECD234D3`)
    - `ctl04_faults_rehearsal.json` (`28,733 B`, SHA-256 `13433EA6A8E1DC55E44D6F2772C03374FFFB9E235EEA0CD88060080B417D7516`)
    - `egaroucid_engine_tests.trx` (`285,355 B`, SHA-256 `C042E6696307B3B950C8F5FC2AAC67E28047F3323D8BC373712B877BA7FA8B0C`)
    - `stello_engine_tests.trx` (`832,156 B`, SHA-256 `F03AF2202C6DA2214DA4D79C6ABE90AA5557E42CEC24D2EF3E0DFFE6E7CEE821`)
  - Built Trainer binaries: `Stello.Trainer.dll` (`718,336 B`, `5B5930C5D7F49F2178366776600AC89FA87AA079E775703D90D293686382967E`), `Stello.Trainer.exe` (`162,816 B`, `E5A7588FD33C829286B4AE89EC7D188EA5AE81BCA09ABA665AFB1CEE44C924A3`).
  - Explicit absences / not run (by checkpoint scope): `MpcCommand` `>500k` original-index join fix & alternating/blocked `500,002`-row tests (checkpoint `join`); HOST-T `sp05-bin-v7`/deep lineage & transcript verification (checkpoint `lineage`); `LabeledData.FromSearchResult` fix + HOST-T midgame-sentinel quarantine + independent cold exact oracle child audits (checkpoint `labels`); independent consumption replay & pre-shuffle hashing (checkpoint `stream`); `Training data/` untouched (`0` bytes read).
  - Pre-existing faults tracked outside scope: 3 legacy `v4`/`v5`/`v6` `Stello.Benchmark` DLL tests in `StelloLibraryMatchTests` (from `CTL-01` `StelloLibraryMatchPlayer.cs` `stello_engine_large_pages` export requirement; optional legacy DLLs only, `B-X` unaffected); 2 pre-existing `Stello.Ggs.Tests` failures (`not run`). Zero invalidations to `REF-20270101-01`, `BASE-20270101-01`, or `INV-20270101-01`.
- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - `O-S-2027-01-01-17` budget: wall `~16 min` used of `45 min`; local scratch `1.1185 MiB` (`1,172,825 B`) used of `256 MiB`; synthetic inputs only.
  - `L07-CAP`: before = full (`0` used), reserved = `0`, used = `0`, remaining = full (`120` host-h, `960` core-h, `60` GPU-h, `32 GiB` scratch, `100,000` trajectory games, `2,000,000` label attempts, `50,000` parent attempts).
  - Protected exposures/slots: before = `0` debited, reserved = `0`, used = `0`, remaining = `21,250` untouched reserve families + `86` `MPC_*_CONFIRM` + `1,417` `TEST_SEALED`, `1` global native look unused.
  - Last good tuple: `REF-20270101-01` (`66D72CBA...`), `BASE-20270101-01` (`4A1A4460...`), `INV-20270101-01` (`F2B1D84A...`), plus `CTL-04 / faults` (`CTL04-FAULTS-20270101-01`, manifest `EDD20BA9...`).
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`CTL-04 / faults` (`CTL04-FAULTS-20270101-01`) PASS (synthetic fail-closed complete)** — partial `CTL-04` checkpoint only (`STREAM` NOT exited).
  - Next missing checkpoint: **`CTL-04`, checkpoint `join`** in a fresh chat (`MpcCommand` `>500k` original-index join fix + `--split mpc`/`--family-manifest`/`--allowed-roles MPC_EXPOSED` enforcement + `--fit <csv>` lineage block + alternating and blocked role synthetic boundary tests below/at/above `500,000`, incl. `500,002` rows where sample `250,000` selects `250,001`), followed by checkpoints `lineage`, `labels`, and `stream`. `CTL-05` remains blocked until `CTL-04` exits with `STREAM`.
  - Owner stop: requires separate owner request and finite `O-S` authorization for `CTL-04 / join` (and separate `O-T` / `L07-CAP` approvals for subsequent `HOST-T` checkpoints `lineage`, `labels`, `stream`). Stopped at `CTL-04 / faults` handoff.


## CTL-04 / join (`CTL04-JOIN-20270101-01`) — 2027-01-01 — HOST-S

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `CTL-04` (Stream and truth) / checkpoint `join` / `CTL04-JOIN-20270101-01` (synthetic `M05-JOIN` hardening, boundary verification, and fail-closed rehearsal on `HOST-S`; `STREAM` NOT exited — checkpoints `lineage`, `labels`, and `stream` remain pending).
  - Parent & sealed prerequisite inputs (all re-verified pre-run, 100% match):
    - Pre-append `Plans/stello-8-development-findings.md`: `321,865 B`, SHA-256 `6284F4EA49929D8664F69360BA90ED8B2CAFE21444C55D1C13E55E530E27D75B`
    - Sealed `REF-20270101-01`: `Stello.Cpp/out/ctl01-ref/CTL01-RECON-20270101-01/manifest.json` (`15,670 B`, SHA-256 `66D72CBA9B4D8F07ECA6FD21AD5B84F6361176FFE341DAC824ACF6A3E22F9C57`)
    - Sealed `INV-20270101-01`: `scratch/ctl03-yield/CTL03-YIELD-20270101-01/inv_20270101_01_manifest.json` (`5,747 B`, SHA-256 `F2B1D84AE5E886FAF1E539C70E73C3AB47712E443DF2DC8A2A8D37E1D4C51342`)
    - Prior `CTL-04 / faults` checkpoint (`CTL04-FAULTS-20270101-01`): `scratch/ctl04-stream/CTL04-FAULTS-20270101-01/manifest.json` (`26,581 B`, SHA-256 `EDD20BA9EB6ABD9482D91327DBA52F10CD83DD2012CFC9BBABCAFDA0ECD234D3`)
    - Context only: `BASE-20270101-01` (`4A1A4460404DCB1DA7B44DE4663C077BA443579193E5726796CBA4AC34999389`)
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Approvals: `START-2027-01-01-01` (carried forward), `O-S-2027-01-01-18` (authorizes ONLY on `HOST-S`, synthetic inputs only: re-verify git pin & prerequisite digests; harden `Stello.Net/tools/Stello.Trainer` — `MpcCommand.cs` + restricted join helpers/CLI rehearsal + unit tests in `Stello.Net/Egaroucid.Engine.Tests` with zero changes to `Stello.Cpp`, `Stello.Engine`, `Stello.Benchmark`, or existing production search/eval code; build `Stello.Net/Stello.Net.slnx` Release `-warnaserror -p:StelloWasmThreads=required`, verify `REF` binary immutability, run new synthetic join suite + existing Trainer and `Stello.Engine.Tests` suites, zero `Stello.Ggs.Tests`, zero `Training data/` reads; save local manifest and test results under `scratch/ctl04-stream/CTL04-JOIN-20270101-01/`; append ONLY this `CTL-04 / join` handoff; max 45 min wall, max 256 MiB local scratch; `L07-CAP` untouched; zero commits/pushes).
  - Pin & host (`HOST-S`): git HEAD `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5` (+ pre-existing `CTL-01` capture tooling + `CTL-04 / faults` Trainer tooling untouched), Windows 11 Home (`10.0.26300`), `.NET SDK 10.0.405` (`global.json` pins `10.0.100`).
  - Zero changes to `Stello.Cpp`, `Stello.Engine`, `Stello.Benchmark`, or production search/eval code. All `6/6` `REF-20270101-01` staged native/WASM/eval binaries verified bit-for-bit unchanged post-build (`B-X` `29031377...`, `clang-release` `29031377...`, `windows-ffi` `533BA83A...`, `wasm-st` `F1B0AB84...`, `wasm-mt` `1ED3AF54...`, incumbent `A` `6840E3C0...`).
  - Scoped `Stello.Trainer` + synthetic test additions/hardening:
    - Added [MpcJoinVerification.cs](../Stello.Net/tools/Stello.Trainer/MpcJoinVerification.cs) (`79,217 B`, `61E2D3E89706467B...`): lockstep streaming 1-to-1 `.bin`/`.prov` join loader (`LoadVerifiedMpcPositions`) eliminating the `500,000`-row pre-filter cap and pairing every board `j` with exact `prov[j]` BEFORE role filtering or striding; Pass 2 independent disk seek + 8-field reconciliation (`file`, `sampleOrigIdx == provOrigIdx`, `board`, `family`, `side`, `D`, `split`, `role`) + `SelectedIndicesDigestSha256Hex`; standalone `VerifySelectedRowsReconciliation`; disjoint `MPC_EXPOSED` fit/audit partition file persistence & SHA-256 verification (`MpcExposedPartitionFile`); strict `AssertExactEndgameSolveResult` requiring `ScoreKind.Exact` and score in `[-64, +64]`; explicit CSV parser `ReadValuesWithAccounting` (replacing silent all-zero row dropping); and fail-closed `MpcCsvLineageProof` / `VerifyAttestedCsvForFit` blocking unproved `--fit <csv>` shortcuts without claiming past leakage.
    - Hardened [MpcCommand.cs](../Stello.Net/tools/Stello.Trainer/MpcCommand.cs) (`46,124 B`, `946B6C9AB4420AE8...`) and [RestrictedStreamContract.cs](../Stello.Net/tools/Stello.Trainer/RestrictedStreamContract.cs) (`18,104 B`, `E414569B6848A82D...`): enforced explicit `--split mpc`, `--family-manifest <partition>` (`requireComplete: true` on CLI), `--allowed-roles MPC_EXPOSED`, `--data <dir>`, and `--out <csv>` for both `mpc` and `mpc-end`; rejected implicit defaults, `--split test`, mixed roles, confirmation/protected roles, exclusion disabling, and pre-ply-8 `D < 12`; supported optional `--mpc-partition <json> --mpc-half fit|audit`; asserted `ScoreKind.Exact` on `mpc-end` solves; accounted for `written`, `active_fit`, `all_zero_searched`, `censored`, and `non_exact_rejected` explicitly in stdout, CSV headers, and companion `<out>.proof.json`; blocked unproved `--fit <csv>` unless `--fit-proof <proof.json>` verifies 100%.
    - Added [Ctl04JoinCommand.cs](../Stello.Net/tools/Stello.Trainer/Ctl04JoinCommand.cs) (`78,974 B`, `B5A30325F8FC6F12...`) wired as `ctl04-join` in [TrainerProgram.cs](../Stello.Net/tools/Stello.Trainer/TrainerProgram.cs) (`7,896 B`, `B93465BA693D388B...`): strictly synthetic-only boundary and fail-closed rehearsal harness operating in isolated temp directories (each large boundary shard cleaned immediately per case).
    - Added [Ctl04JoinTests.cs](../Stello.Net/Egaroucid.Engine.Tests/Ctl04JoinTests.cs) (`15,596 B`, `ED9EA1CA23622F36...`) and updated [Sp05AuditTests.cs](../Stello.Net/Egaroucid.Engine.Tests/Sp05AuditTests.cs) (`69,935 B`, `0D7C517F59283C51...`, test `6B` now asserts both missing-manifest/roles rejection and empty-`Split.Mpc` rejection under explicit `MPC_EXPOSED`).
  - Policy & counterevidence clarification:
    - Blocking unproved `--fit <csv>` and enforcing 1-to-1 original-index pairing is a **prospective fail-closed control**, NOT a claim of past leakage (`R10T` previously verified `0/52` `sp05-bin-v7` `Split.Mpc` slices exceeded `500,000` rows, max `203,546` at `D47`, interleaved roles).
    - The 3 pre-existing out-of-scope legacy `v4`/`v5`/`v6` `Stello.Benchmark` DLL test failures in `StelloLibraryMatchTests` remain unchanged (`O-S-2027-01-01-18` forbids editing `Stello.Benchmark`; `v7` `B-X` is unaffected).
- **Registered coverage, method, tolerances, failure rules / actual tests and denominators:**
  - Build: `dotnet build Stello.Net\Stello.Net.slnx -c Release -warnaserror -p:StelloWasmThreads=required` -> **PASS** (`18/18` projects, `0` warnings, `0` errors, `6.10 s`).
  - Synthetic CLI rehearsal: `Stello.Trainer.exe ctl04-join --json-out scratch/ctl04-stream/CTL04-JOIN-20270101-01/ctl04_join_rehearsal.json` -> **`72/72` PASS** (`14` positive controls + `58` negative fail-closed cases, `0` failed, **`0` missed defects**, `1.47 s`, `synthetic_only=True`, `claims_past_leakage=False`):
    - CLI access control & strict options (`22/22`): missing `--split` (`mpc`/`mpc-end`), `--split auto`, `--split test` (`mpc`/`mpc-end`), missing `--data`/`--out`/`--family-manifest`/`--allowed-roles`, mixed `MPC_EXPOSED,MPC_SP05_CONFIRM` & `MPC_EXPOSED,TRAIN_CORE`, each confirmation role (`MPC_SP05_CONFIRM`, `MPC_SP06_CONFIRM`, `MPC_05B_CONFIRM`), `TEST_SEALED`, `RES_SP05_PRIMARY`, `TRAIN_CORE`, `--disable-exclusions on`, pre-ply-8 `--from 10`, and incomplete CLI manifest (`<67,245` entries).
    - Alternating & blocked role boundary suite (`9/9`, every case independently reconciled via `VerifySelectedRowsReconciliation` + disjoint ground-truth board bitboards -> `0` index mismatches, `0` confirmation board leaks):
      - Below `500,000`: `N=10,000` alternating (`2,500` eligible) & blocked (`5,000` eligible in `[5000..9999]`).
      - At `500,000`: `N=500,000` alternating (`250,000` eligible) & blocked (`250,000` eligible in `[250000..499999]`).
      - At `500,001`: `500,000` confirm + sole `MPC_EXPOSED` at `j=500,000` (proving legacy 500k cap missed it while fixed join selects exact `j=provIdx=500,000`).
      - **Explicit `500,002` rows (alternating & blocked)**: verified legacy `floor(250,000 * 500,002 / 500,000) == 250,001` (`250,000` legacy index mismatches), and planted unique sentinel Othello boards at `j=250,000` (`MPC_EXPOSED`) and `j=250,001` (`MPC_SP05_CONFIRM`): alternating (`perDiscs=1,000`, `step=250` hitting `j=250,000`) and blocked (`[0..250,000]` exposed vs `[250,001..500,001]` confirm, all `250,001` rows selected & reconciled) both paired `250,000` with `SentinelExposed250k`, admitted `0` confirmation boards, and reconciled `100%` `j == provIdx`.
      - Above `500,000`: `N=520,000` confirm-first/exposed-tail (`[510000..519999]`, `10,000` eligible past old 500k cap) & `N=600,000` 4-role alternating (`150,000` eligible, `450,000` confirm filtered).
    - Disjoint `MPC_EXPOSED` fit/audit isolation (`8/8`): clean Fit/Audit round-trip (`60` Fit vs `60` Audit, `0` family overlap, `0` index overlap, distinct digests), D4-transposed blind exclusion drop, overlapping partition rejection, confirmation role in partition rejection, unpaired `--mpc-partition`/`--mpc-half`, tampered `partition_sha256`, and unmapped `MPC_EXPOSED` family rejection.
    - Structural, swap, missing-D, empty-stratum, tail, role, and side faults (`16/16`): attested same-D equal-length sidecar swap, semantic cross-D (`Stage`), cross-format (`Kind`/`ChildSquare`), and `D=12` (`FamilyKey`) equal-length swaps; missing required `D` inside range & missing `.prov`; empty eligible strata (0-byte shard, all-confirm `D`, all `<2`-legal-move `D`, opposite-half-only `D`); truncated `.bin`/`.prov` tails & count mismatch; non-MPC role (`TEST_SEALED`), manifest-role mismatch, and unplayable wrong side.
    - `--fit <csv>` lineage block & `ScoreKind.Exact` (`17/17`): `11` unproved/tampered `--fit` rejections (no proof on `mpc`/`mpc-end`, missing proof file, tampered CSV SHA-256, wrong command `mpc` vs `mpc-end`, confirmation role in proof, `JoinProofVerified=false`, missing required `D`, censoring/all-zero mismatch, tampered proof payload, non-zero `non_exact_rejected`), `1` positive synthetic attested mid+end CSV verification explicitly accounting for censored timeout (`1`) and all-zero searched (`1`) rows, plus `5/5` `AssertExactEndgameSolveResult` checks (`ScoreKind.Exact` accepted; `Heuristic`, `WinLossDraw`, `None`, and score `65` rejected).
  - Regression check: `Stello.Trainer.exe ctl04-faults --json-out scratch/ctl04-stream/CTL04-JOIN-20270101-01/ctl04_faults_regression.json` -> **`76/76` PASS** (`0` failed, `0` missed defects, `0.23 s`).
  - Unit test suites (`--no-build -c Release`, zero `Training data/` reads, `Stello.Ggs.Tests` not run):
    - `Egaroucid.Engine.Tests` (`Ctl04JoinTests` `5/5` PASS, `Ctl04FaultsTests` `7/7` PASS, `BlindAuditTests` `6/6` PASS, `Sp05AuditTests` `14/14` PASS, `ExternalMatchAdapterTests` `28/28` PASS, `MatchAdapterTests` `22/22` PASS, `MatchResumeTests` `9/9` PASS, `MatchWorkerTests` `30/30` PASS, `Phase1CliRegressionTests` `13/13` PASS, `StelloLibraryMatchTests` `36` PASS / `8` expected SKIP for absent optional legacy `v3.0` Rust DLL / `3` unchanged pre-existing out-of-scope legacy `v4`/`v5`/`v6` `Stello.Benchmark` DLL failures) -> `170` passed, `8` skipped, `3` pre-existing out-of-scope failures (`1m 14s`); **100% (`37/37`) of Trainer test methods passed** (including `MpcCommand_RejectsTo56SoFixedDepthNeverHitsZero`).
    - `Stello.Engine.Tests` -> **`593/593` PASS** (`0` failed, `0` skipped, `12 s`).
    - `Stello.Ggs.Tests` -> `not run` (explicitly excluded by `O-S-2027-01-01-18`).
- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - Local run artifacts under git-ignored `scratch/ctl04-stream/CTL04-JOIN-20270101-01/` (`1,208,604 B` = `1.1526 MiB` total):
    - `manifest.json` (`25,922 B`, SHA-256 `2E7AC0CB8E9667AF70F5BDB7D3CB8CC80592A87F9DC28679B8AC156F067C885B`)
    - `ctl04_join_rehearsal.json` (`28,779 B`, SHA-256 `F6D12B85D43D21BB34F7929DEE5C2B5B278D8BDF079E802941FB76F40A343084`)
    - `ctl04_faults_regression.json` (`28,733 B`, SHA-256 `4762765EA43FDB0BD7F0394CBB0341445A43150F92C3E64CEFE837D574E5D63F`)
    - `egaroucid_engine_tests.trx` (`293,014 B`, SHA-256 `F04BE1F1E31558B96131CE1770211CC845E46F185A8F18477A8DD91F6AAC7CDA`)
    - `stello_engine_tests.trx` (`832,156 B`, SHA-256 `F059CBC7388866EB49177E0309B00E8171A2B498A154D9D63098F03E6FD3CF03`)
  - Built Trainer binaries: `Stello.Trainer.dll` (`854,528 B`, `FAF18C4ADB6E4063B08F08759EB1233EEF242794CED06E6EB8B51839CD3A373B`), `Stello.Trainer.exe` (`162,816 B`, `E5A7588FD33C829286B4AE89EC7D188EA5AE81BCA09ABA665AFB1CEE44C924A3`).
  - Explicit absences / not run (by checkpoint scope): HOST-T `sp05-bin-v7`/deep lineage & placement-8 transcript/D4 transposition verification (checkpoint `lineage`); `LabeledData.FromSearchResult` fix + HOST-T midgame-sentinel quarantine + independent cold exact oracle child audits (checkpoint `labels`); independent consumption replay & pre-shuffle hashing (checkpoint `stream`); `Training data/` untouched (`0` bytes read), zero calibration/fitting/scoring executed.
  - Pre-existing faults tracked outside scope: 3 legacy `v4`/`v5`/`v6` `Stello.Benchmark` DLL tests in `StelloLibraryMatchTests` (unchanged); 2 pre-existing `Stello.Ggs.Tests` failures (`not run`). Zero invalidations to `REF-20270101-01`, `BASE-20270101-01`, `INV-20270101-01`, or `CTL04-FAULTS-20270101-01`.
- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - `O-S-2027-01-01-18` budget: wall `~15 min` used of `45 min`; local scratch `1.1526 MiB` (`1,208,604 B`) used of `256 MiB`; synthetic inputs only.
  - `L07-CAP`: before = full (`0` used), reserved = `0`, used = `0`, remaining = full (`120` host-h, `960` core-h, `60` GPU-h, `32 GiB` scratch, `100,000` trajectory games, `2,000,000` label attempts, `50,000` parent attempts).
  - Protected exposures/slots: before = `0` debited, reserved = `0`, used = `0`, remaining = `21,250` untouched reserve families + `86` `MPC_*_CONFIRM` + `1,417` `TEST_SEALED`, `1` global native look unused.
  - Last good tuple: `REF-20270101-01` (`66D72CBA...`), `BASE-20270101-01` (`4A1A4460...`), `INV-20270101-01` (`F2B1D84A...`), `CTL04-FAULTS-20270101-01` (`EDD20BA9...`), plus `CTL-04 / join` (`CTL04-JOIN-20270101-01`, manifest `2E7AC0CB...`).
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`CTL-04 / join` (`CTL04-JOIN-20270101-01`) PASS (synthetic M05-JOIN & isolation hardening complete)** — partial `CTL-04` checkpoint only (`STREAM` NOT exited).
  - Next missing checkpoint: **`CTL-04`, checkpoint `lineage`** in a fresh chat (per permitted flat shard/prefix/D/role including background: positive expected = found = checked through EOF; 17 B / 24 B / 4 B / 56 B framing; placement-8 transcript D4 family recovery before pass/augmentation; blind D4 transposition checks across roles, rounds, folds, parents, children, and pass continuations while preserving evaluation origins), followed by checkpoints `labels` and `stream`. `CTL-05` remains blocked until `CTL-04` exits with `STREAM`.
  - Owner stop: requires separate owner request and finite `O-T` authorization on `HOST-T` (plus `O-S` if any additional source tooling is needed) for `CTL-04 / lineage` (and separate `O-T` / `L07-CAP` approvals for `labels` and `stream`). Stopped at `CTL-04 / join` handoff.


## CTL-04 / lineage (`CTL04-LINEAGE-20270101-01`) — 2027-01-01 — HOST-T

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `CTL-04` (Stream and truth) / checkpoint `lineage` / `CTL04-LINEAGE-20270101-01` (read-only HOST-T custodian lineage, exact EOF/field reconciliation, independent `v0002` placement-8 transcript recovery, and multi-axis blind transposition + asymmetric exclusion verification; `STREAM` NOT exited — checkpoints `labels` and `stream` remain pending).
  - Parent & sealed prerequisite inputs (all re-verified pre-run, 100% match):
    - Pre-append `Plans/stello-8-development-findings.md`: `337,336 B`, SHA-256 `4AE4D1AA001923EFC045F8F5452DE3860DBA51CDB217BEEEE6CD122859666EC6`
    - Sealed `REF-20270101-01`: `Stello.Cpp/out/ctl01-ref/CTL01-RECON-20270101-01/manifest.json` (`15,670 B`, SHA-256 `66D72CBA9B4D8F07ECA6FD21AD5B84F6361176FFE341DAC824ACF6A3E22F9C57`)
    - Sealed `INV-20270101-01`: `scratch/ctl03-yield/CTL03-YIELD-20270101-01/inv_20270101_01_manifest.json` (`5,747 B`, SHA-256 `F2B1D84AE5E886FAF1E539C70E73C3AB47712E443DF2DC8A2A8D37E1D4C51342`)
    - Prior `CTL-04 / faults` (`CTL04-FAULTS-20270101-01`): `scratch/ctl04-stream/CTL04-FAULTS-20270101-01/manifest.json` (`26,581 B`, SHA-256 `EDD20BA9EB6ABD9482D91327DBA52F10CD83DD2012CFC9BBABCAFDA0ECD234D3`)
    - Prior `CTL-04 / join` (`CTL04-JOIN-20270101-01`): `scratch/ctl04-stream/CTL04-JOIN-20270101-01/manifest.json` (`25,922 B`, SHA-256 `2E7AC0CB8E9667AF70F5BDB7D3CB8CC80592A87F9DC28679B8AC156F067C885B`)
    - `T-LOCK` continuity digests (re-verified pre-run & inside `ctl04-lineage`, `20/20` checksums, `67,245` ply-8 families, `14/14` panels, `22,150` starts, `0` errors): `manifests_sha256.txt` `5B738F53DE6E2C5A18BD85747CC8BB92EDAC36CABB1A4F7B44122CAAE4276BB7`, `ply8_family_partition.tsv` `0D98528939D2680CC5BEA937FF3220A91C1A4D77180171B79CB4BA907848A960`, `panels_manifest.json` `8933470E788842C26476923324514576DBFF8FC169C158E0B5A7700F9A155958`
    - Context only: `BASE-20270101-01` (`4A1A4460404DCB1DA7B44DE4663C077BA443579193E5726796CBA4AC34999389`)
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Approvals: `START-2027-01-01-01` (carried forward), `O-S-2027-01-01-19` (read-only lineage audit helpers / `ctl04-lineage` subcommand strictly inside `Stello.Net/tools/Stello.Trainer` + synthetic unit tests in `Stello.Net/Egaroucid.Engine.Tests`; zero changes to `Stello.Cpp`, `Stello.Engine`, `Stello.Benchmark`, or production search/eval code; Release build `-warnaserror -p:StelloWasmThreads=required` + `REF` binary immutability check), and `O-T-2027-01-01-04` (read-only HOST-T custodian lineage & blind cross-role/round/fold/parent/child/pass-continuation verification + blind-safe attestation/digest emission; max 45 min wall, max 256 MiB local scratch; zero `Training data/` modifications, zero label quarantine writes, zero oracle solves, zero calibration/fitting/scoring, zero commits/pushes, `L07-CAP` untouched).
  - Custodian non-use attestation: Owner attests zero intervening access, modification, or use of any protected panel, reserve, confirmation role, or `Training data/` stream since `INV-20270101-01` (`2027-01-01`). Pre- and post-run directory timestamps verified unchanged (`manifest_dir_latest_write_utc = 2026-12-20T00:08:06.6667865Z`, `training_data_latest_dir_write_utc = 2026-12-20T23:28:37.7104336Z`, `benchmark_results_latest_write_utc = 2026-12-31T06:34:43.3418768Z`, `0` intervening writes).
  - Pin & host (`HOST-T`): git HEAD `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5` (+ prior `CTL-01` capture and `CTL-04` `faults`/`join` Trainer tooling untouched), Windows 11 Home (`10.0.26300`), `.NET SDK 10.0.405` (`global.json` pins `10.0.100`). All `6/6` `REF-20270101-01` staged native/WASM/eval binaries verified bit-for-bit unchanged post-build (`B-X` `29031377...`, `clang-release` `29031377...`, `windows-ffi` `533BA83A...`, `wasm-st` `F1B0AB84...`, `wasm-mt` `1ED3AF54...`, incumbent `A` `6840E3C0...`).
  - Scoped `Stello.Trainer` + synthetic test additions:
    - Added [LineageVerification.cs](../Stello.Net/tools/Stello.Trainer/LineageVerification.cs) (`167,427 B`, `A8227CD9FAFE3BF4...`): strict placement-8 pre-pass/pre-augmentation transcript recovery (`RecoverPlacement8FamilyStrict`, rejecting `<8` placement / pre-ply-8 substitutes), full `v0002` transcript-to-sidecar verifier (`VerifyV0002TranscriptRowStrict`, checking D4 transcript symmetry invariance, deterministic thinning, `GameId`, `RootId`, `SamplingProb`, `ActualSide`, `PassFlags`, `Score`, `FamilyKey`, `Role`, `TeacherConfigHash`), side-relative pass-continuation classifier (`ClassifyPassState`/`TryGetPassContinuationPartner` — NEVER swapping non-pass sides, enforcing exact negated sign on genuine pass continuations), exhaustive inverse-parent solver (`ReconstructAllValidParentsStrict` returning all mathematically valid candidate parents), full 5-directory flat shard/EOF/field validator, multi-axis blind transposition & asymmetric exclusion engine, and blind-safe output path guard (`AssertBlindSafeSerializedReport`).
    - Added [Ctl04LineageCommand.cs](../Stello.Net/tools/Stello.Trainer/Ctl04LineageCommand.cs) (`78,914 B`, `A88B2C4004C54E1A...`) wired as `ctl04-lineage --mode synthetic|host-t` in [TrainerProgram.cs](../Stello.Net/tools/Stello.Trainer/TrainerProgram.cs) (`8,434 B`, `5D3DBC11D6D9B6B7...`).
    - Added [Ctl04LineageTests.cs](../Stello.Net/Egaroucid.Engine.Tests/Ctl04LineageTests.cs) (`11,762 B`, `A4DF157647895C2D...`): synthetic-only xUnit suite (zero `Training data/` reads).
  - Key new evidence & counterevidence discovered on `HOST-T` (beyond `R10T` / `INV-20270101-01`):
    1. **Genuine post-ply-8 forced passes exist and reconcile 100% pre-pass:** `6` of the `67,245` reachable ply-8 D4 families in `ply8_family_partition.tsv` have `0` legal moves for Black immediately after placement 8, producing `632` `D=12` forced-pass rows in `sp05-bin-v7` (`ActualSide=1`, `PassFlags=1`, stored post-pass board `(opp, own)` while stored `FamilyKey` is the pre-pass `(own, opp)`). Independent replay verified **`636/636`** forced-pass-immediately-after-ply-8 transcripts (`5,145/5,145` total `v0002` replays across all 5 permitted roles, `0` failures, `0` passes before ply 8).
    2. **Newly detected cross-role pass-continuation transpositions (`7` `.sib` `OwnMustPass` children -> `59` whole-group child rows excluded):** `deep_train_sib_child_vs_test = 1`, `deep_train_sib_child_vs_mpc_exposed = 4`, `deep_train_sib_child_vs_val_early_stop_bg = 1`, `deep_train_sib_child_vs_val_dev_play_bg = 1` — invisible to direct-only D4 checks in `R10T`/`INV`. Every one is cleanly caught and whole-group excluded from `TRAIN_CORE` (`0` residual post-exclusion). Across all `1,055` genuine `ExactEndgame` pass-continuation pairs (`(own, opp) <-> (opp, own)`), **`1,055/1,055` agreed in exact negated score (`0` sign conflicts)**; across all `1,334` deep pass-continuation pairs, `1,332` had opposite sign, `2` zero, **`0` same-sign inversions**.
    3. **Exhaustive `.sib` inverse-parent refinement (`389` vs prior `234`, still `0` corrupt):** `BlindAuditCommand.TryReconstructParent` (and `RestrictedStreamReader.ValidateSiblingGroupStrict`) short-circuited when the zero-flip `mask=0` candidate parent matched all children without checking whether common queen-ray flips yielded a second valid parent. Exhaustive enumeration over all `415,576` `.sib` groups found **`415,187` strictly unique + `389` mathematically non-unique inverse parents** (`234` prior + `155` newly discovered where `mask=0` matched alongside `>=1` additional common-ray parent) and **`0` corrupt groups**. All valid candidate parents of all `389` groups were blind-checked against higher tiers; flagged for `RestrictedStreamReader` refinement in `CTL-04 / labels`/`stream`.
    4. **Cross-fold (`Y05-OOF`) & cross-round quantification:** `1,041,259` unique `TRAIN_CORE` boards cross 2-fold family-hash parity (`famHash & 1`: `564,539` bg-only, `476,720` deep-involved, `7,216` `.sib` parents, `19,260` `.sib` children, `38` pass-continuation crossings; exact `0` at `D=12`) and `1,595,354` cross 5-fold; `11,356,811` unique `TRAIN_CORE` boards span `2..5` rounds (`265,335,377` in 1 round, `11,275,631` in 2, `73,521` in 3, `6,527` in 4, `1,132` in 5).
    5. **Unchanged historical defects left for `CTL-04 / labels`:** exact `28,782` midgame-sentinel `ExactEndgame` rows (`5` conflicts) vs `4,586,833` genuine exacts (`0` direct conflicts, `0` pass-continuation sign conflicts) — untouched on disk per scope. Unchanged `3` pre-existing out-of-scope legacy `v4`/`v5`/`v6` `Stello.Benchmark` DLL test failures in `StelloLibraryMatchTests` (`O-S-2027-01-01-19` forbids editing `Stello.Benchmark`).
- **Registered coverage, method, tolerances, failure rules / actual tests and denominators:**
  - Build: `dotnet build Stello.Net\Stello.Net.slnx -c Release -warnaserror -p:StelloWasmThreads=required` -> **PASS** (`18/18` projects, `0` warnings, `0` errors, `5.94 s`).
  - Synthetic rehearsals & unit tests (executed BEFORE HOST-T run, `--no-build -c Release`, zero `Stello.Ggs.Tests`):
    - `Stello.Trainer.exe ctl04-lineage --mode synthetic` -> **`25/25` PASS** (`7` positive + `18` negative fail-closed cases, `0` failed, **`0` missed defects**, `0.81 s`, blind-safe JSON verified: placement-8 pre-pass/pre-augmentation recovery, short 6/7-ply & pre-ply-8 rejection, post-pass family substitution rejection, non-pass side separation, pass-continuation D4 match + sign conflict rejection, multi-axis cross-role/round/fold/parent/child/pass audit without dropping eval cases, `.bin`/`.lab`/`.prov`/`.sib` truncation & header-sidecar rejection, wrong `GameId` shard, zero `TeacherConfigHash`, role/manifest mismatch, extra/missing shard, sibling child transposition, private-path guard).
    - Regression CLI checks: `ctl04-faults` -> **`76/76` PASS** (`0` missed, `0.24 s`); `ctl04-join` -> **`72/72` PASS** (`0` missed, `1.44 s`).
    - `Stello.Engine.Tests` -> **`593/593` PASS** (`0` failed, `0` skipped, `12 s`).
    - `Egaroucid.Engine.Tests` -> **`174` PASS, `8` expected SKIP (absent optional legacy `v3.0` Rust DLL), `3` unchanged pre-existing out-of-scope legacy `v4`/`v5`/`v6` `Stello.Benchmark` DLL failures** (`185` total, `1m 17s`); **100% (`36/36`) of Trainer test methods passed** (`4/4` `Ctl04LineageTests`, `5/5` `Ctl04JoinTests`, `7/7` `Ctl04FaultsTests`, `6/6` `BlindAuditTests`, `14/14` `Sp05AuditTests`) and `102/102` match/CLI tests passed.
  - Read-only HOST-T custodian lineage audit (`Stello.Trainer.exe ctl04-lineage --mode host-t --v0002-train-per-disc 40 --v0002-other-per-disc 10 --v0002-fp-cap 1000 --workers 8`, `242.23 s`, exit `0`, **`0` errors**, `ReadOnlyCorpusVerified=True`, `BlindSafeOutputVerified=True`, `AsymmetricExclusionVerified=True`):
    - Flat shard/EOF/field reconciliation across `sp05-bin-v7` + all 4 flat deep directories (`sp05-clean-r/{tier1_d14_20e,tier2_d16_21e}`, `sp05-s2-c1`, `sp05-s2-c2`): **`1,073/1,073/1,073`** shards (`312` bg + `761` deep across `27` shard groups, every group positive `expected == found == checked > 0`), **`333,755,994`** total rows checked (`316,326,253` bg + `13,256,094` `.lab` + `4,173,647` `.sib` children across `415,576` `.sib` groups) with **`0`** truncated files, **`0`** trailing `.sib` bytes, **`0`** `.sib` header sidecars / sidecar count mismatches, **`0`** field errors, **`0`** role/manifest errors, **`0`** `TeacherConfigHash` errors (all `316,326,253` bg rows matched independently computed `ConvertCommand` config hash identically), **`0`** side errors, **`0`** shard/game/root errors, **`0`** pre-ply-8 rows, **`0`** `OpeningBook` rows, and **`0`** corrupt `.sib` groups.
    - Independent `v0002` placement-8 transcript verification (permitted non-protected roles only): **`5,145/5,145` PASS** (`0` failed, `5,145/5,145` D4 symmetry checks passed, `1,075` forced-pass rows, `636` forced-pass-immediately-after-ply-8 transcripts, `3,134` transcripts with `>=1` forced pass; `TRAIN_CORE=2,984`, `VAL_EARLY_STOP=571`, `MPC_EXPOSED=542`, `VAL_DEV_EXACT=526`, `VAL_DEV_PLAY=522`).
- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - Corpus integrity digests (100% continuity with `INV-20270101-01` + new all-shards table binding):
    - `bg_all_data_sha256`: `9516e8a8fd172c09a7ddafd997a9a45a323df484e58fd9a4f08ea1eb3c0491a3`
    - `bg_all_prov_sha256`: `d33895e2d6fee856849b6de65a5ddc8b64dceb133fe25315b2beb41ead72bcae`
    - `deep_combined_union_sha256`: `bdef6a5cff48d0aed3fcf6b11ddac0d71a01df485bb2ca5180fd663fb06d066b`
    - `all_shards_table_sha256` (`1,073` shard pairs): `8eaa7536b06e008ef34e3bcf9fbd9a8359cf9959f3a5580508d1b9effe238901`
  - Blind-safe per-role lineage & asymmetric exclusion digests (`0` eval cases dropped for Train, `0` residual higher-tier overlaps post-exclusion across all 7 roles):

| Role | Tier | Rows checked (`.sib` groups) | Excl. direct D4 / pass-cont (`.sib` grps P/C/tot) | Dropped for Train | Accepted post-excl. (`.sib` groups) | Lineage pre-excl. / Excl. decisions / Accepted SHA-256 prefixes |
|---|---|---:|---:|---:|---:|---|
| `TRAIN_CORE` | Tier 4 Train | `304,599,717` (`409,424`) | `17,058` / `59` (`639`/`1,320`/`1,342`) | `0` | `304,582,600` (`408,082`) | `621D5749...` / `C8A70F9D...` / `14A3A07C...` |
| `VAL_EARLY_STOP` | Tier 3 EarlyStop | `6,994,523` (`6,152`) | `40` / `0` (`1`/`2`/`2`) | `0` | `6,994,483` (`6,150`) | `E4F590AC...` / `EE52D51B...` / `F9C01BA9...` |
| `VAL_DEV_EXACT` | Tier 2 ExposedDev | `1,418,565` (`0`) | `3` / `0` (`0`) | `0` | `1,418,562` (`0`) | `F40AC884...` / `CFA4B8B4...` / `3C9C93EC...` |
| `VAL_DEV_PLAY` | Tier 2 ExposedDev | `1,404,616` (`0`) | `4` / `0` (`0`) | `0` | `1,404,612` (`0`) | `13AF9530...` / `DB4130DA...` / `42F41E26...` |
| `MPC_EXPOSED` | Tier 1 CalibExp | `9,328,830` (`0`) | `14,375` / `0` (`0`) | `0` | `9,314,455` (`0`) | `29019F39...` / `33C170D4...` / `1BEF0998...` |
| `MPC_CONFIRM_ALL` | Tier 0 Protected | `294,121` (`0`) | `0` / `0` (`0`) | `0` | `294,121` (`0`) | `E192A132...` / `1506AA43...` / `E192A132...` |
| `TEST_SEALED` | Tier 0 Protected | `9,715,622` (`0`) | `0` / `0` (`0`) | `0` | `9,715,622` (`0`) | `CC4BE0D3...` / `CED67FEB...` / `CC4BE0D3...` |

  - Local run artifacts under git-ignored `scratch/ctl04-stream/CTL04-LINEAGE-20270101-01/` (`1,297,940 B` = `1.2378 MiB` total, `0` private paths or protected keys/rows in manifest/JSON reports):
    - `manifest.json` (`37,582 B`, SHA-256 `307153999E6A461BA037FA484C8E872113C6910399AD4E791F6C69C6F8D5388F`)
    - `ctl04_lineage_host_t.json` (`63,804 B`, SHA-256 `49B3A32CCA9AF7853405CFE750E8EDB8539455630EA9CE07DBD77CAC16DE4DF1`)
    - `ctl04_lineage_synthetic.json` (`8,313 B`, SHA-256 `F3F27E2231D04EF6CD62198147852B16462845A10F85797AD7BABA461AA22059`)
    - `ctl04_faults_regression.json` (`28,733 B`, SHA-256 `3DC8988F224CAC37203D5A494A5E3C1B479484F72A64407A2B999E3D81B2C3F3`)
    - `ctl04_join_regression.json` (`28,779 B`, SHA-256 `8B1D1ACE2D1FF5A3A330AA81AFD75520A16BA83C8BEC5BAE53F3ED84564FFE36`)
    - `egaroucid_engine_tests.trx` (`298,573 B`, SHA-256 `47E9B39D63EF3390217513B1D61EBBF3985CD6A21335FBE9905188231A798F6E`)
    - `stello_engine_tests.trx` (`832,156 B`, SHA-256 `4689687D435DD958E5777DFC7FCD95754B4B324FDF8D2B571FA16A402770B7DD`)
  - Built Trainer binaries: `Stello.Trainer.dll` (`1,037,824 B`, `1F915B884C636C892A06108AB21495808A003F1451504CE5BA8FB38CF0D3DB80`), `Stello.Trainer.exe` (`162,816 B`, `E5A7588FD33C829286B4AE89EC7D188EA5AE81BCA09ABA665AFB1CEE44C924A3`).
  - Explicit absences / not run (by checkpoint scope): `LabeledData.FromSearchResult` fix, sentinel-exact quarantine view, strict label/forced-charge/depth-cap replay, and independent cold exact oracle child audits (checkpoint `labels`); independent consumption replay & pre-shuffle hashing (checkpoint `stream`); `CTL-05`; `Stello.Ggs.Tests`. Zero modifications to `Training data/`, zero oracle solves, zero calibration/fitting/scoring, zero commits/pushes. Zero invalidations to `REF-20270101-01`, `BASE-20270101-01`, `INV-20270101-01`, `CTL04-FAULTS-20270101-01`, or `CTL04-JOIN-20270101-01`.
- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - `O-S-2027-01-01-19` / `O-T-2027-01-01-04` budget: wall `~22 min` (`242.23 s` HOST-T lineage audit) used of `45 min`; local scratch `1.2378 MiB` (`1,297,940 B`) used of `256 MiB`; read-only on `Training data/`.
  - `L07-CAP`: before = full (`0` used), reserved = `0`, used = `0`, remaining = full (`120` host-h, `960` core-h, `60` GPU-h, `32 GiB` scratch, `100,000` trajectory games, `2,000,000` label attempts, `50,000` parent attempts).
  - Protected exposures/slots: before = `0` debited, reserved = `0`, used = `0`, remaining = `21,250` untouched reserve families + `86` `MPC_*_CONFIRM` + `1,417` `TEST_SEALED`, `1` global native look unused.
  - Last good tuple: `REF-20270101-01` (`66D72CBA...`), `BASE-20270101-01` (`4A1A4460...`), `INV-20270101-01` (`F2B1D84A...`), `CTL04-FAULTS-20270101-01` (`EDD20BA9...`), `CTL04-JOIN-20270101-01` (`2E7AC0CB...`), plus `CTL-04 / lineage` (`CTL04-LINEAGE-20270101-01`, manifest `30715399...`).
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`CTL-04 / lineage` (`CTL04-LINEAGE-20270101-01`) PASS (read-only HOST-T lineage, EOF/field, placement-8 transcript, and multi-axis blind transposition + asymmetric exclusion verification complete)** — partial `CTL-04` checkpoint only (`STREAM` NOT exited).
  - Next missing checkpoint: **`CTL-04`, checkpoint `labels`** in a fresh chat (quarantine/downgrade the `28,782` midgame-sentinel `ExactEndgame` rows resolving all `5` conflicts, fix `LabeledData.FromSearchResult`, update `RestrictedStreamReader` to apply both direct D4 + pass-continuation cross-role scrub and exhaustive `389`-group ambiguous-parent handling, replay terminal/pass/cutoff/forced-charge/`max(1,e-9)` rules, and run independent cold exact oracle audits on sampled `TRAIN_CORE` parents and all children — debiting `L07-CAP`), followed by checkpoint `stream`. `CTL-05` remains blocked until `CTL-04` exits with `STREAM`.
  - Owner stop: requires separate owner request and finite `O-S` + `O-T` + `L07-CAP` authorization for `CTL-04 / labels`. Stopped at `CTL-04 / lineage` handoff.


## CTL-04 / labels (`CTL04-LABELS-20270101-01`) — 2027-01-01 — HOST-T

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `CTL-04` (Stream and truth) / checkpoint `labels` / `CTL04-LABELS-20270101-01` (scoped `LabeledData.FromSearchResult` & strict label-replay fixes, `RestrictedStreamReader` read-time sentinel quarantine + direct/pass-continuation cross-role scrub + exhaustive `389`-group ambiguous-parent handling, synthetic fail-closed unit/CLI tests, read-only HOST-T quarantine/scrub verification, and independent cold dual-oracle audit on predeclared score-blind stratified `TRAIN_CORE` scalar rows and complete `.sib` parents; `STREAM` NOT exited — checkpoint `stream` remains pending).
  - Parent & sealed prerequisite inputs (all re-verified pre-run, 100% match):
    - Pre-append `Plans/stello-8-development-findings.md`: `355,745 B`, SHA-256 `01C4B401FE29ACC7A69B455D315A681053C93380FC08B2DF5BCF978F9DFB22AC`
    - Sealed `REF-20270101-01`: `Stello.Cpp/out/ctl01-ref/CTL01-RECON-20270101-01/manifest.json` (`15,670 B`, SHA-256 `66D72CBA9B4D8F07ECA6FD21AD5B84F6361176FFE341DAC824ACF6A3E22F9C57`)
    - Sealed `INV-20270101-01`: `scratch/ctl03-yield/CTL03-YIELD-20270101-01/inv_20270101_01_manifest.json` (`5,747 B`, SHA-256 `F2B1D84AE5E886FAF1E539C70E73C3AB47712E443DF2DC8A2A8D37E1D4C51342`)
    - Prior `CTL-04 / faults` (`CTL04-FAULTS-20270101-01`): `scratch/ctl04-stream/CTL04-FAULTS-20270101-01/manifest.json` (`26,581 B`, SHA-256 `EDD20BA9EB6ABD9482D91327DBA52F10CD83DD2012CFC9BBABCAFDA0ECD234D3`)
    - Prior `CTL-04 / join` (`CTL04-JOIN-20270101-01`): `scratch/ctl04-stream/CTL04-JOIN-20270101-01/manifest.json` (`25,922 B`, SHA-256 `2E7AC0CB8E9667AF70F5BDB7D3CB8CC80592A87F9DC28679B8AC156F067C885B`)
    - Prior `CTL-04 / lineage` (`CTL04-LINEAGE-20270101-01`): `scratch/ctl04-stream/CTL04-LINEAGE-20270101-01/manifest.json` (`37,582 B`, SHA-256 `307153999E6A461BA037FA484C8E872113C6910399AD4E791F6C69C6F8D5388F`)
    - `T-LOCK` continuity digests (re-verified pre- and post-run, `20/20` checksums, `67,245` ply-8 families, `0` errors): `manifests_sha256.txt` `5B738F53DE6E2C5A18BD85747CC8BB92EDAC36CABB1A4F7B44122CAAE4276BB7`, `ply8_family_partition.tsv` `0D98528939D2680CC5BEA937FF3220A91C1A4D77180171B79CB4BA907848A960`, `panels_manifest.json` `8933470E788842C26476923324514576DBFF8FC169C158E0B5A7700F9A155958`
    - Context only: `BASE-20270101-01` (`Stello.Cpp/out/ctl02-base/BASE-20270101-01/manifest.json`, `5,331 B`, SHA-256 `4A1A4460404DCB1DA7B44DE4663C077BA443579193E5726796CBA4AC34999389`)
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Approvals: `START-2027-01-01-01` (carried forward), `O-S-2027-01-01-20` (scoped label/quarantine/oracle-audit fixes & `ctl04-labels` subcommand inside `Stello.Net/tools/Stello.Trainer` + synthetic unit tests in `Stello.Net/Egaroucid.Engine.Tests`; zero changes to `Stello.Cpp`, `Stello.Engine`, `Stello.Benchmark`, or production search/eval code; Release build `-warnaserror -p:StelloWasmThreads=required` + 6/6 `REF` binary immutability), `O-T-2027-01-01-05` (read-only HOST-T custodian access to permitted non-protected streams + blind cross-role exclusion indexing; zero writes/modifications to raw `Training data/` originals, zero protected keys/rows/starts/outcomes/private paths emitted, zero calibration/fitting/training/match scoring, zero commits/pushes), and `O-L-2027-01-01-01` (bounded `L07-CAP` learning-audit debit ONLY on sampled `TRAIN_CORE` stored rows and all children of sampled `TRAIN_CORE` parents: max `1.0` host-h, max `8.0` CPU core-h, max `4,000` oracle evaluations incl. children & retries, max `256 MiB` local scratch).
  - Custodian non-use attestation: Owner attests zero intervening access, modification, or use of any protected panel, reserve, confirmation role, or `Training data/` stream since `CTL04-LINEAGE-20270101-01` (`2027-01-01`). Pre- and post-run directory timestamps verified unchanged (`manifest_dir_latest_write_utc = 2026-12-20T00:08:06.6667865Z`, `training_data_latest_dir_write_utc = 2026-12-20T23:28:37.7104336Z`, `benchmark_results_latest_write_utc = 2026-12-31T06:34:43.3418768Z`, `0` intervening writes).
  - Pin & host (`HOST-T`): git HEAD `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`, Windows 11 Home (`10.0.26300`), `.NET SDK 10.0.405` (`global.json` pins `10.0.100`). All `6/6` `REF-20270101-01` staged native/WASM/eval binaries verified bit-for-bit unchanged post-build (`B-X` `29031377...`, `clang-release` `29031377...`, `windows-ffi` `533BA83A...`, `wasm-st` `F1B0AB84...`, `wasm-mt` `1ED3AF54...`, incumbent `A` `6840E3C0...`).
  - Scoped `Stello.Trainer` + synthetic test edits:
    - Modified [LabeledData.cs](../Stello.Net/tools/Stello.Trainer/LabeledData.cs) (`38,540 B`, `D2B8025229E3F6AF...`): fixed `FromSearchResult` and added `TryClassifySearchResult` + `EvaluatePositionStrictDetailed` (`LabelRejectReason`, `StrictLabelReplayResult`) so non-Exact, selective midgame `WinScoreSentinel` (`|score| >= 32536`), `±INFINITY_SCORE`, `ScoreKind.WinLossDraw`, `ScoreKind.None` placeholders, `ScoreKind.Book`, out-of-range scores, missing/short depth (no silent fallback to requested depth), cancellations, timeouts, and illegal/pass witnesses can NEVER be tagged `ExactEndgame` or `DeepHeuristic` (all fail closed to `Bound`); enforced terminal/pass first, exact solve at cutoff before forced placement, forced-move charge above cutoff, ordinary depth cap `max(1, e - 9)`, requested/submitted/returned/attained depth reconciliation, actual crossings, sign, centidisc/disc units converted once, and legal witness verification.
    - Modified [BlindExclusionService.cs](../Stello.Net/tools/Stello.Trainer/BlindExclusionService.cs) (`30,830 B`, `3A68F47084B6DB23...`): added distinct pass-continuation sibling exclusion reasons (`SiblingParentPassContinuationTransposition`, `SiblingChildPassContinuationTransposition`), multi-candidate-parent exclusion overload, and asymmetric guard preventing `MPC_EXPOSED` from dropping rows for lower tiers.
    - Modified [RestrictedStreamReader.cs](../Stello.Net/tools/Stello.Trainer/RestrictedStreamReader.cs) (`84,282 B`, `74CE63717CB49834...`): removed the `mask=0` short-circuit in `ValidateSiblingGroupStrict` so ALL common queen-ray parent candidates are exhaustively enumerated (catching all `389` ambiguous inverse-parent `.sib` groups, returning all candidate parents), added optional `sharedExactUnionByBoard` for cross-directory fail-closed exact conflict enforcement (direct D4 + pass-continuation), and enforced read-time quarantine of midgame-sentinel `ExactEndgame` rows and whole affected `.sib` groups.
    - Added [LabelVerification.cs](../Stello.Net/tools/Stello.Trainer/LabelVerification.cs) (`157,762 B`, `5F3DD6549EBE490B...`), [Ctl04LabelsCommand.cs](../Stello.Net/tools/Stello.Trainer/Ctl04LabelsCommand.cs) (`70,262 B`, `8C140024BF401A85...`) wired as `ctl04-labels --mode synthetic|host-t` in [TrainerProgram.cs](../Stello.Net/tools/Stello.Trainer/TrainerProgram.cs) (`8,996 B`, `B1A6552157E5E35E...`), and [Ctl04LabelsTests.cs](../Stello.Net/Egaroucid.Engine.Tests/Ctl04LabelsTests.cs) (`12,944 B`, `E39BF6CCCF72BCF5...`, synthetic-only, zero `Training data/` reads).
  - Pinned local cold nonselective reference oracles (CTL-02 truth contract method only — NO CTL-02 workload results; explicit paths, zero silent fallback, pre-audit cold-reset exact-node & D4/colour/nonselectivity proofs passed in `38` self-test evaluations):
    - **Primary #1 — Egaroucid 8.0.0:** `Stello.Net/tools/Egaroucid.Runner/bin/egaroucid8-runner.exe` (`2,249,728 B`, `11FC9E0115F1BF23ACD9AE82DC8EB7146D87D3EDBA37F204F93DC1B6186E8EF2`), handshake `ready engine=8.0 mpc100=7 nnue=1 lazy=6`, `hb=20`, explicit `clear` -> `ok` per query, `7/7` resources SHA-256-pinned (`eval.egev2` `B4744CE6...`, `eval_move_ordering_end.egev` `BD908885...`, `nnue.egnn` `B1598631...`, `nnue_mpc.egnh` `325E9B8C...`, `offset0_16.egev2` `ED2F377C...`, `decay_half16.egev2` `CBD439CA...`, `hash/hash25.eghs` `66F2A682...`), `depth <e> 7` (`prob==100.0`, `end==1`) / `depth 10 7` (`prob==100.0`), `63-policy` legal witness, cold reset fresh==fwd==rev exact nodes `true`, D4+colour `true`.
    - **Primary #2 — Edax 4.7:** `edax-reversi-master/bin/wEdax-native.exe` (`694,784 B`, `0A576EEB77C873A35083446AC1C40242B57E7E126FB98FF4E75237787B33A5E3`) + explicit `-eval-file edax-reversi-master/bin/data/eval.dat` (`13,952,436 B`, `F8B2299612D9FA4414157E70E932636E33111C2602D0C2FC382A7D90EF21B792`), `-solve -n 1 -h 21 -book-usage off -ponder off -verbose 1` with `-l 60` (exact) / `-d 10 -selectivity 5` (nonselective 100%), rejecting any `@` selectivity or `<`/`>` bound, cold `search_cleanup` fresh==fwd==rev exact nodes `true`, D4+colour `true`. (Companion `edax-reversi-AVX-master/bin/wEdax-avx-native.exe` `701,952 B`, `519B3D25...` pinned in inventory without substitution.)
    - **Independent #3 — Stateless Exhaustive (`e <= 11` & terminal):** in-process zero-TT/zero-heuristic/zero-selectivity alpha-beta cross-checked against unpruned minimax (`e=2..7`, D4, wipeout, draw, forced-pass; `129` sampled small exacts 3-way verified).
  - Key evidence & counterevidence discovered on `HOST-T`:
    1. **Exact quarantine reconciliation:** All `28,782` midgame-sentinel `ExactEndgame` rows (`25,945` `.lab` + `2,837` `.sib` children across `1,242` `.sib` groups -> `10,090` whole-group `.sib` child rows quarantined; by dir: `tier1=12,325`, `tier2=5,413`, `s2-c1=2,408`, `s2-c2=8,636`) were cleanly quarantined at read time, resolving **`5 -> 0`** exact conflicts (`0` direct, `0` pass-continuation sign across all `4,586,833` genuine exacts; `0` `Bound`/timed-out/invalid rows; `0` exact rows with non-zero uncertainty).
    2. **Exhaustive `389`-parent & overlap reconciliation:** Removing the `mask=0` short-circuit in `RestrictedStreamReader.ValidateSiblingGroupStrict` detected all **`389`** mathematically non-unique inverse-parent `.sib` groups (`155` `mask=0` matched + `234` `mask=0` failed; `342` 2-cand, `20` 3-cand, `27` 4-cand; `0` corrupt; `14` overlapped sentinel `.sib` groups -> `375` additional ambiguous `.sib` groups / `784` child rows quarantined).
    3. **Full direct D4 + pass-continuation scrub:** Scrubbed all cross-role overlaps in `TRAIN_CORE` (`2,524` bg + `2,092` `.lab` + `1,342` `.sib` groups = `1,335` direct D4 + all **`7` pass-continuation = `59` child rows**), with **`0` eval cases dropped for Train** and **`0` residual higher-tier overlaps** post-scrub.
    4. **0/950 exact discrepancies (unrounded integer margins & legal optimal witnesses):** Across `360` exact scalar rows and `590` exact children of `68` complete `.sib` parents (`+68` parent exact solves), **`950/950` exact integer margins agreed**, **`68/68` parent minimax equations matched**, and **`428/428` legal optimal witnesses verified** (including `15` tied-optimal parents where `StoredBest(P) == TrueOpt(P)`), with `0` unresolved and `0` witness failures.
    5. **Counterevidence / diagnostic on `D43` cutoff-adjacent `tier1` heuristics:** Auditing `tier1_d14_20e` `D43` (`e=21`, right outside `20e` cutoff, stored as `DeepHeuristic` `d12`) directly against **true exact** EG8 == Edax 4.7 truth showed `MAE = 2.6425` discs (`RMSE = 3.2966`, bias `-0.4513`, max err `6.94`) on `32` scalars and `MAE = 2.9741` discs (`92.38%` = `303/328` decided pair rank agreement, top-1 regret `1.6667` discs) across `6` parents (`69` children) — versus `97.92% / 98.10%` decided pair rank agreement and `0.25` disc top-1 regret vs EG8 `d10 100%` on `D24..39` midgame `.sib` parents (`16` parents, `185` children). Stored `DeepHeuristic` uncertainty (`~0.44–1.01` discs) underestimates true exact error at the `21e` heuristic boundary (`tier2`/`s2-c1`/`s2-c2` supersede `tier1` at `D43` with exact solves under `--dedup best`).
- **Registered coverage, method, tolerances, failure rules / actual tests and denominators:**
  - Build: `dotnet build Stello.Net\Stello.Net.slnx -c Release -warnaserror -p:StelloWasmThreads=required` -> **PASS** (`18/18` projects, `0` warnings, `0` errors, `6.46 s`).
  - Synthetic rehearsals & unit tests (executed BEFORE HOST-T run, `--no-build -c Release`, zero `Stello.Ggs.Tests`):
    - `Stello.Trainer.exe ctl04-labels --mode synthetic` -> **`19/19` PASS** (`10` positive + `9` negative fail-closed cases, `0` failed, **`0` missed defects**, `0.46 s`, blind-safe JSON verified).
    - Regression CLI checks: `ctl04-faults` -> **`76/76` PASS** (`0` missed, `0.23 s`); `ctl04-join` -> **`72/72` PASS** (`0` missed, `1.44 s`); `ctl04-lineage --mode synthetic` -> **`25/25` PASS** (`0` missed, `0.79 s`).
    - `Stello.Engine.Tests` -> **`593/593` PASS** (`0` failed, `0` skipped, `11 s`).
    - `Egaroucid.Engine.Tests` -> **`179` PASS, `8` expected SKIP (absent optional legacy `v3.0` Rust DLL), `3` unchanged pre-existing out-of-scope legacy `v4`/`v5`/`v6` `Stello.Benchmark` DLL failures** (`190` total, `1m 18s`); **100% (`41/41`) of Trainer tests passed** (`5/5` `Ctl04LabelsTests`, `4/4` `Ctl04LineageTests`, `5/5` `Ctl04JoinTests`, `7/7` `Ctl04FaultsTests`, `6/6` `BlindAuditTests`, `14/14` `Sp05AuditTests`) and `102/102` match/CLI tests passed.
  - Read-only HOST-T label-quarantine & cold dual-oracle audit (`Stello.Trainer.exe ctl04-labels --mode host-t --workers 4 --mid-ref-depth 10 --max-oracle-evals 4000`, `92.37 s`, exit `0`, **`0` errors**, `ReadOnlyCorpusVerified=True`, `BlindSafeOutputVerified=True`, `ScoreBlindSamplingVerified=True`):
    - Predeclared score-blind selection (`PredeclaredSampleSelectionSha256 = 6C2CB45257F7C92AF2A77CDCEE18D56147131DDFBC211A29043781E07D6CB365`, seeded `0x2027010104040001` over structural indices BEFORE hydrating scores; rarity thresholds `P25=142`, `P75=385` across `41,009` deep `TRAIN_CORE` families): **`26/26` nonempty strata** (`11` exact scalar = `360` rows, `5` exact `.sib` = `68` parents / `590` children, `7` heuristic scalar = `224` rows, `3` heuristic `.sib` = `22` parents / `254` children).

| Audit stratum / group | Reference | Audited (`parents` / `children`) | Exact disc / Unres / Witness fail | Heuristic MAE / Bias vs EG8 (`Edax`) | Sib decided rank % (`top-1 regret` discs) |
|---|---|---:|---:|---|---|
| Exact scalars (`11` strata: `D36..58`, rare/common, relab/self, cutoffs `20/21/22e`, forced cross/pass/single, multi-shard) | `EG8 == Edax 4.7` (`+Exh` `e<=11`) | `360` (`0` / `0`) | `0` / `0` / `0` (`360/360` ok, `99` 3-way) | — | — |
| Exact `.sib` parents (`5` strata: `D43..53`, `tier1/2`, `s2-c1/2`, cutoff, forced-pass child) | `EG8 == Edax 4.7` (`+Exh` `e<=11`) | `590` (`68` / `590`) | `0` / `0` / `0` (`68/68` minimax & witness, `15` ties, `30` 3-way) | — | `100.00%` exact witness |
| `HEUR_SCALAR_CUTOFF_EXACT_TRUTH_D43` (`tier1` `d12`, `e=21`) | **True Exact** (`EG8==Edax`) | `32` (`0` / `0`) | — / `0` / — | `2.6425` / `-0.4513` (`2.6425` / `-0.4513`) | — |
| `HEUR_SIB_CUTOFF_EXACT_TRUTH_D43` (`tier1` `d12`, `e=21`) | **True Exact** (`EG8==Edax`) | `69` (`6` / `69`) | — / `0` / — | `2.9741` / `-0.6083` (`2.9741` / `-0.6083`) | `92.38%` (`303/328`, regret `1.6667`) |
| Midgame heuristic scalars (`6` strata: `D12..42`, `d12..18`, rare/common, forced) | Nonselective `d10 100%` | `192` (`0` / `0`) | — / `0` / — | `1.214–2.345` (`1.353–3.645`, inter-ref `1.438–2.708`) | — |
| `HEUR_SIB_MID_D24_31` + `HEUR_SIB_LATE_D32_39` (`2` strata) | Nonselective `d10 100%` | `185` (`16` / `185`) | — / `0` / — | `1.344–1.465` (`1.400–2.129`, inter-ref `1.620–2.398`) | `97.92–98.10%` vs EG8 / `97.45–97.51%` vs Edax (regret `0.00–0.25`) |

- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - Accepted post-quarantine & post-scrub deep view digests (`0` residual overlaps, `0` exact conflicts, `0` eval dropped for Train):
    - `TRAIN_CORE`: `12,865,128` `.lab` + `406,494` `.sib` groups (`4,089,735` children) accepted (from `17,005,355` deep rows / `409,424` groups; `25,259` sentinel `.lab` + `1,221` sentinel `.sib` / `9,883` children + `367` additional ambiguous `.sib` / `767` children quarantined; `14,524` direct D4 + `59` pass-cont rows across `1,342` `.sib` groups & `2,092` `.lab` rows excluded); SHA-256 `F94EB27FE9BC524B99CC854BC1771509F06F1607B15DD0E86F633B0C943150BD`.
    - `VAL_EARLY_STOP`: `362,923` `.lab` + `6,121` `.sib` groups (`60,529` children) accepted (from `424,386` deep rows / `6,152` groups; `686` sentinel `.lab` + `21` sentinel `.sib` / `207` children + `8` ambiguous `.sib` / `17` children quarantined; `24` direct D4 rows across `2` `.sib` groups & `6` `.lab` rows excluded; `0` dropped for Train); SHA-256 `7FDF6183D9A3BE9096631D0912D84D166F837D886050AE7AAA7870D207EF84D6`.
  - Local run artifacts under git-ignored `scratch/ctl04-stream/CTL04-LABELS-20270101-01/` (`1,278,258 B` = `1.2190 MiB` total, blind-safe verified):
    - `manifest.json` (`18,141 B`, SHA-256 `48C78ACF83A2D41C26D57EA75EA99174588438D63E554762FD68D18A3128DA2B`)
    - `ctl04_labels_host_t.json` (`48,824 B`, SHA-256 `E017D3A730427D6FB8EB18E1E7F38324679349AF31AC179311C4E641D27046D4`)
    - `ctl04_labels_synthetic.json` (`7,336 B`, SHA-256 `173B7DEFA9D6FBE3B3E5F3867A18C9D983C7279878A6FF05D231651280C21B6F`)
    - `ctl04_faults_regression.json` (`28,732 B`, SHA-256 `F27FB25659052B7784EC4B9FED3A14B0317D231E18976AA295BC029146BE4DF0`)
    - `ctl04_join_regression.json` (`28,779 B`, SHA-256 `6A44242F0C5E8BF4D7745E5C642588820000AE42BD5424CB0A4F3FAB5E75C2F4`)
    - `ctl04_lineage_regression.json` (`8,313 B`, SHA-256 `AA7CC069420E445369C9942CE7102E3B607B1DC7D508458F31EF9EF76AB54686`)
    - `egaroucid_engine_tests.trx` (`305,977 B`, SHA-256 `019B7C78E596A4D8897C0A76F9036FE6D06E5A1F6A5C55DBE364FA0DEF141789`)
    - `stello_engine_tests.trx` (`832,156 B`, SHA-256 `B2D4ED99C4A734AE101FD3B46DEF93381E3292B52C38987232975B1FB333A290`)
  - Built Trainer binaries: `Stello.Trainer.dll` (`1,307,136 B`, `E69A2E23EB20FC222A0EC92F882A2DB0A9EF9A8CF932D5CD148A867820F82F43`), `Stello.Trainer.exe` (`162,816 B`, `E5A7588FD33C829286B4AE89EC7D188EA5AE81BCA09ABA665AFB1CEE44C924A3`).
  - Explicit absences / not run (by checkpoint scope): checkpoint `stream` (independent consumption replay, scalar `--dedup best`, parent normalization, pair mass, pre-shuffle hashing), `CTL-05`, `Stello.Ggs.Tests`. Zero modifications to raw `Training data/` originals, zero calibration/fitting/training/match scoring, zero commits/pushes, zero invalidations to `REF-20270101-01`, `BASE-20270101-01`, `INV-20270101-01`, `CTL04-FAULTS-20270101-01`, `CTL04-JOIN-20270101-01`, or `CTL04-LINEAGE-20270101-01`.
- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - `O-S-2027-01-01-20` / `O-T-2027-01-01-05` non-learning wall & scratch: total session wall `~22 min` of `45 min` ceiling; local scratch `1.2190 MiB` (`1,278,258 B`) of `256 MiB` ceiling; read-only on `Training data/`.
  - **`L07-CAP` Debit Ledger (`O-L-2027-01-01-01`):**

| `L07-CAP` Resource | Global Before | Reserved (`O-L-2027-01-01-01`) | Used (`CTL04-LABELS-20270101-01`) | Remaining in Grant | Global `L07-CAP` Remaining |
|---|---:|---:|---:|---:|---:|
| Learning host-hours | `120.000000` | `1.000000` | `0.025658` (`92.37 s`) | `0.974342` | `119.974342` |
| CPU core-hours | `960.000000` | `8.000000` | `0.057405` (`206.66 core-s`) | `7.942595` | `959.942595` |
| GPU-hours | `60.000000` | `0` | `0` | `0` | `60.000000` |
| Oracle / label attempts (incl. children, retries, self-test) | `2,000,000` | `4,000` | `3,042` (`EG8: 1,143 ex + 378 mid`; `Edax: 1,143 ex + 378 mid`; incl. `38` self-test, `0` retries) | `958` | `1,996,958` |
| Parent generation attempts | `50,000` | `0` | `0` | `0` | `50,000` |
| Trajectory games | `100,000` | `0` | `0` | `0` | `100,000` |
| Additional scratch | `32.000000 GiB` | `0.250000 GiB` (`256 MiB`) | `0.001190 GiB` (`1,278,258 B`) | `0.248810 GiB` | `31.998810 GiB` |

  - Protected exposures/slots: before = `0` debited, reserved = `0`, used = `0`, remaining = `21,250` untouched reserve families + `86` `MPC_*_CONFIRM` + `1,417` `TEST_SEALED`, `1` global native look unused.
  - Last good tuple: `REF-20270101-01` (`66D72CBA...`), `BASE-20270101-01` (`4A1A4460...`), `INV-20270101-01` (`F2B1D84A...`), `CTL04-FAULTS-20270101-01` (`EDD20BA9...`), `CTL04-JOIN-20270101-01` (`2E7AC0CB...`), `CTL04-LINEAGE-20270101-01` (`30715399...`), plus `CTL-04 / labels` (`CTL04-LABELS-20270101-01`, manifest `48C78ACF...`).
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`CTL-04 / labels` (`CTL04-LABELS-20270101-01`) PASS (future `LabeledData.FromSearchResult` & strict label-replay fixed, `RestrictedStreamReader` read-time sentinel quarantine / pass-continuation scrub / exhaustive `389`-parent handling verified, and independent cold dual-oracle audit verified with `0/950` exact discrepancies, `0/68` parent minimax discrepancies, `0/428` witness failures, and `0` unresolved)** — partial `CTL-04` checkpoint only (`STREAM` NOT exited).
  - Next missing checkpoint: **`CTL-04`, checkpoint `stream`** in a fresh chat (independent reproduction of selected indices through caps, exclusions, weights, smoothing, transforms, scalar `--dedup best`, parent normalization, pair mass, and pre-shuffle hashing to exit `CTL-04` with `STREAM`). `CTL-05` remains blocked until `CTL-04` exits with `STREAM`.
  - Owner stop: requires separate owner request and finite `O-S` + `O-T` authorization for `CTL-04 / stream`. Stopped at `CTL-04 / labels` handoff.



## CTL-04 / stream (`CTL04-STREAM-20270101-01`) & Exit `STREAM-20270101-01` — 2027-01-01 — HOST-T

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `CTL-04` (Stream and truth) / checkpoint `stream` / `CTL04-STREAM-20270101-01` & **sealed exit artifact `STREAM-20270101-01`** (all 5 `CTL-04` checkpoints — `faults`, `join`, `lineage`, `labels`, `stream` — reconciled with **zero defects** on `HOST-T`).
  - Parent & sealed prerequisite inputs (all re-verified pre-run, 100% match):
    - Pre-append `Plans/stello-8-development-findings.md`: `377,333 B`, SHA-256 `E95EBC62B2E949FBD06C433B9E926957E6757EADA997FADAFD3E66636770F484`
    - Sealed `REF-20270101-01`: `Stello.Cpp/out/ctl01-ref/CTL01-RECON-20270101-01/manifest.json` (`15,670 B`, SHA-256 `66D72CBA9B4D8F07ECA6FD21AD5B84F6361176FFE341DAC824ACF6A3E22F9C57`)
    - Sealed `INV-20270101-01`: `scratch/ctl03-yield/CTL03-YIELD-20270101-01/inv_20270101_01_manifest.json` (`5,747 B`, SHA-256 `F2B1D84AE5E886FAF1E539C70E73C3AB47712E443DF2DC8A2A8D37E1D4C51342`)
    - Prior `CTL-04 / faults` (`CTL04-FAULTS-20270101-01`): `scratch/ctl04-stream/CTL04-FAULTS-20270101-01/manifest.json` (`26,581 B`, SHA-256 `EDD20BA9EB6ABD9482D91327DBA52F10CD83DD2012CFC9BBABCAFDA0ECD234D3`)
    - Prior `CTL-04 / join` (`CTL04-JOIN-20270101-01`): `scratch/ctl04-stream/CTL04-JOIN-20270101-01/manifest.json` (`25,922 B`, SHA-256 `2E7AC0CB8E9667AF70F5BDB7D3CB8CC80592A87F9DC28679B8AC156F067C885B`)
    - Prior `CTL-04 / lineage` (`CTL04-LINEAGE-20270101-01`): `scratch/ctl04-stream/CTL04-LINEAGE-20270101-01/manifest.json` (`37,582 B`, SHA-256 `307153999E6A461BA037FA484C8E872113C6910399AD4E791F6C69C6F8D5388F`)
    - Prior `CTL-04 / labels` (`CTL04-LABELS-20270101-01`): `scratch/ctl04-stream/CTL04-LABELS-20270101-01/manifest.json` (`18,141 B`, SHA-256 `48C78ACF83A2D41C26D57EA75EA99174588438D63E554762FD68D18A3128DA2B`; accepted deep view digests `TRAIN_CORE` `F94EB27FE9BC524B...`, `VAL_EARLY_STOP` `7FDF6183D9A3BE90...`)
    - `T-LOCK` continuity digests (re-verified pre- and post-run, `20/20` checksums, `67,245` ply-8 families, `0` errors): `manifests_sha256.txt` `5B738F53DE6E2C5A18BD85747CC8BB92EDAC36CABB1A4F7B44122CAAE4276BB7`, `ply8_family_partition.tsv` `0D98528939D2680CC5BEA937FF3220A91C1A4D77180171B79CB4BA907848A960`, `panels_manifest.json` `8933470E788842C26476923324514576DBFF8FC169C158E0B5A7700F9A155958`
    - Context only: `BASE-20270101-01` (`Stello.Cpp/out/ctl02-base/BASE-20270101-01/manifest.json`, `5,331 B`, SHA-256 `4A1A4460404DCB1DA7B44DE4663C077BA443579193E5726796CBA4AC34999389`)
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Approvals: `START-2027-01-01-01` (carried forward), `O-S-2027-01-01-21` (scoped independent stream consumption replay, pre-shuffle hashing, and `ctl04-stream` subcommand inside `Stello.Net/tools/Stello.Trainer` + synthetic unit tests in `Stello.Net/Egaroucid.Engine.Tests`; zero changes to `Stello.Cpp`, `Stello.Engine`, `Stello.Benchmark`, or production search/eval code; Release build `-warnaserror -p:StelloWasmThreads=required` + 6/6 `REF` binary immutability), `O-T-2027-01-01-06` (read-only HOST-T custodian replay and pre-shuffle digesting over permitted non-protected views — `TRAIN_CORE`, `VAL_EARLY_STOP`, `VAL_DEV_EXACT`, `VAL_DEV_PLAY`, and disjoint `MPC_EXPOSED` fit/audit — plus blind cross-role exclusion indexing; zero writes/modifications to raw `Training data/` originals, zero protected keys/rows/starts/outcomes/private paths emitted, zero oracle solves, zero calibration/fitting/training/match scoring, zero `L07-CAP` debit, zero commits/pushes).
  - Custodian non-use attestation: Owner attests zero intervening access, modification, or use of any protected panel, reserve, confirmation role, or `Training data/` stream since `CTL04-LABELS-20270101-01` (`2027-01-01`). Pre- and post-run directory timestamps verified unchanged (`manifest_dir_latest_write_utc = 2026-12-20T00:08:06.6667865Z`, `training_data_latest_dir_write_utc = 2026-12-20T23:28:37.7104336Z`, `benchmark_results_latest_write_utc = 2026-12-31T06:34:43.3418768Z`, `0` intervening writes).
  - Pin & host (`HOST-T`): git HEAD `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`, Windows 11 Home (`10.0.26300`), `.NET SDK 10.0.405` (`global.json` pins `10.0.100`). All `6/6` `REF-20270101-01` staged native/WASM/eval binaries verified bit-for-bit unchanged post-build (`B-X` `29031377...`, `clang-release` `29031377...`, `windows-ffi` `533BA83A...`, `wasm-st` `F1B0AB84...`, `wasm-mt` `1ED3AF54...`, incumbent `A` `6840E3C0...`).
  - Scoped `Stello.Trainer` + synthetic test edits (zero changes to prior verified `CTL-04` modules or `TrainCommand.cs`):
    - Added [StreamConsumptionReplay.cs](../Stello.Net/tools/Stello.Trainer/StreamConsumptionReplay.cs) (`180,304 B`, `B4169506AB931A64...`): independent index selection through single-file and multi-shard caps (`--max-per-discs 10000000` vs `2000000` CLI default displacement), read-time sentinel & exhaustive ambiguous-parent quarantine, tiered asymmetric direct-D4 + pass-continuation exclusions, scalar `--dedup best` exact ordering (`ExactEndgame > DeepHeuristic > Bound > other`, attained depth, effective weight, FIRST on ties — NOT recency), certified exact preservation, `--preserve-ref-mass` pre- vs post-dedup reconciliation, separate sibling-as-scalar accounting, parent normalization in both `TrainCommand` append mode (no duplicate-group merging) and active whole-group replacement view (one distinct square per legal child incl. symmetric-parent D4-equivalent children, shared group D4 transformation, atomic strict upgrade / tie retention / dominated retention / incomparable quarantine, zero patchwork, zero exact regression), exact reliable pair mass (`|y_a - y_b| > max(pairMinGap, (uncA + uncB)/100)`, `baseLambda = pairWeight * dirScale / (n - 1)`, `pairFocusNorm="parent"` rescaling, zero-pair groups), smoothing (`--smooth 0` vs `--smooth 2`) + `stello16`+2D-mobility feature appearance & `Fit1` pair-only (`appear == 0`) gate accounting, fallback guards (`<500` train / `<50` val / `<50` deep->bg val), deterministic disjoint `MPC_EXPOSED` fit/audit partition builder, and ordered pre-shuffle SHA-256 hashing across two independent passes.
    - Added [Ctl04StreamCommand.cs](../Stello.Net/tools/Stello.Trainer/Ctl04StreamCommand.cs) (`78,505 B`, `0D02F5BBFB60647E...`) wired as `ctl04-stream --mode synthetic|host-t` in [TrainerProgram.cs](../Stello.Net/tools/Stello.Trainer/TrainerProgram.cs) (`9,428 B`, `CCC83E4EDAA57F13...`), and [Ctl04StreamTests.cs](../Stello.Net/Egaroucid.Engine.Tests/Ctl04StreamTests.cs) (`12,907 B`, `F4D69B568009B356...`, synthetic-only, zero `Training data/` reads).
  - Key evidence & counterevidence discovered on `HOST-T`:
    1. **100% cross-checkpoint reconciliation across all 333,755,994 corpus rows:** Independent replay reproduced `CTL04-LABELS-20270101-01`'s exact post-quarantine & post-scrub deep view SHA-256 digests bit-for-bit (`TRAIN_CORE` `F94EB27FE9BC524B99CC854BC1771509F06F1607B15DD0E86F633B0C943150BD`, `VAL_EARLY_STOP` `7FDF6183D9A3BE9096631D0912D84D166F837D886050AE7AAA7870D207EF84D6`) and `CTL04-LINEAGE-20270101-01`'s exact exclusion totals (`TRAIN_CORE` bg `2,524`, deep `.lab` `2,092`, `.sib` `1,335` direct + `7` pass-cont; `VAL_EARLY_STOP` bg `16`; `VAL_DEV_EXACT` `3`; `VAL_DEV_PLAY` `4`; `MPC_EXPOSED` Tier-0 `14,375`). (Cross-checkpoint digest checking also caught an initial unsharded `ShardId` bug in `StreamConsumptionReplay` that missed `4` `.lab` + `28` bg `VAL_EARLY_STOP` `.sib`-parent hits; fixed and re-verified 100% bit-identical.)
    2. **Two-pass bit-identical deterministic replay across differing thread counts:** Pass 1 (`workers=4`, `127.26 s`) and Pass 2 (`workers=2`, completely fresh state, `217.79 s`) produced **`0` differences** across all 20 view digests, all 52 disc digests, all 52 stage summaries, and the combined `MasterPreShuffleConsumptionSha256 = F372E399B09A8CE54E75F56E09F19DDD943F47A0539E356B825160295D6CD640`.
    3. **CLI default `2M/D` cap displacement vs uncapped `10M/D` (`Y05-C`):** On cleaned `TRAIN_CORE`, uncapped `10M/D` yields **`276,341,778`** unique scalar survivors (`259,602,475` bg + `12,778,513` `.lab` + `3,960,790` `sib-as-scalar`; `4,442,309` certified exacts, `12,296,994` deep heuristics, `259,602,475` game-end), whereas leaving `TrainCommand`'s `2M/D` default drops **`176,615,471` (`65.20%`)** unique bg boards and **`170,495,827` (`61.70%`)** total unique scalar survivors (`276.34M -> 105.85M`), while deep `.lab` suffers `0` cap loss.
    4. **Separate `sib-as-scalar` & `--preserve-ref-mass` accounting (`Y05-S`):** Without `sib-as-scalar`, cleaned uncapped `TRAIN_CORE` has `272,419,300` unique survivors; adding `sib-as-scalar` adds `3,922,478` marginal new boards (`163,830` overlap bg/lab, `63,080` upgrade prior bg/lab; `0` exact conflicts and `83,303` heuristic score differences between winning scalar and sibling child). Under the weighted `--preserve-ref-mass` profile (`bg=1, tier1/2=4, s2-c1/c2=8, exactW=8, closeW=0.5`), pre-dedup `refMass = 380,000,326.0` includes **`29,077,159.0` (`7.65%`)** duplicate-driven reference mass inflation from non-surviving duplicates.
    5. **Parent normalization, symmetric D4 children, whole-group replacement & pair mass (`Y05-G`/`Y05-P`/`Y05-U`):** Across `406,494` accepted `TRAIN_CORE` `.sib` groups: (a) **`21` symmetric parent groups (`76` D4-equivalent child pairs)** are preserved intact with one distinct square per legal move; (b) append mode retains `404,865` active groups (`1,629` zero-pair groups), `18,279,557` reliable pairs, base pair mass **`1,809,738.0028`** (`pairFocusNorm="parent"` rescaled mass `1,809,737.9708`, float32 invariant); (c) whole-group replacement over `402,860` unique parents (`3,634` duplicate occurrences) performs **`2,398` strict atomic upgrades** and **`1,236` equal-quality prior retentions** with **`0` dominated** and **`0` incomparable** groups (`401,234` active unique parents, `1,626` zero-pair, `18,136,553` reliable pairs, mass `1,794,732.1553`, proving `0.83%` append-mode repeat mass inflation); (d) on `stello16` + 2D mobility (`320,302` weights/stage), **`0` pair-only (`appear == 0`) weights are skipped by `Fit1`** across all 52 stages (`8,856`–`197,604` scalar-supported weights/stage) and only `18` of `18.28M` pairs have zero net linear feature difference; (e) `--smooth 2` reuses `1,087,417,250` neighbor rows (`1,363,759,028` stage exposures vs `276,341,778` unique boards) and **`0` stages trigger unexpected `<500` train or `<50` val neighbor fills or `<50` bg val fallbacks** (`min` train `40,844 @ D12`, `min` deep val `940 @ D12..58`, `min` bg val `133,666 @ D59..63`).
    6. **Disjoint `MPC_EXPOSED` fit/audit isolation:** Canonical verified partition `MPC-EXPOSED-FIT-AUDIT-20270101-01` (`4D79F373...`) splits all `1,289` `MPC_EXPOSED` families into `645` fit (`4,430,644` checked, `5,741` Tier-0 excluded, `1,639` opposite-half D4/pass excluded -> **`4,423,264`** accepted, min `9,326 @ D12`) and `644` audit (`4,898,186` checked, `8,634` Tier-0 excluded, `1,496` opposite-half D4/pass excluded -> **`4,888,056`** accepted, min `10,154 @ D12`), with `294,121` `MPC_*_CONFIRM` rows blind-excluded, `0` original-index mismatches, and `0` family/board/pass-continuation overlaps.
- **Registered coverage, method, tolerances, failure rules / actual tests and denominators:**
  - Build: `dotnet build Stello.Net\Stello.Net.slnx -c Release -warnaserror -p:StelloWasmThreads=required` -> **PASS** (`18/18` projects, `0` warnings, `0` errors, `6.39 s`).
  - Synthetic rehearsals & unit tests (executed BEFORE HOST-T replay, `--no-build -c Release`, zero `Stello.Ggs.Tests`):
    - `ctl04-stream --mode synthetic` -> **`23/23` PASS** (`13` positive + `10` negative fail-closed cases rejecting index drift, recency dedup violation, merged append-mode parents, independent per-child D4 transform, collapsed symmetric children, partial child patchwork, scalar & parent exact regression, implicit `<500` train / `<50` val / `<50` deep->bg val fallbacks, replay mismatch, and unquarantined sentinel/Bound rows; `0` missed defects, `0.52 s`, blind-safe verified).
    - Full `CTL-04` CLI regression suite -> **`215/215` PASS, `0` missed defects** (`ctl04-faults` `76/76`, `ctl04-join` `72/72`, `ctl04-lineage` `25/25`, `ctl04-labels` `19/19`, `ctl04-stream` `23/23`).
    - `Stello.Engine.Tests` -> **`593/593` PASS** (`0` failed, `0` skipped, `10 s`).
    - `Egaroucid.Engine.Tests` -> **`184` PASS, `8` expected SKIP (absent optional legacy `v3.0` Rust DLL), `3` unchanged pre-existing out-of-scope legacy `v4`/`v5`/`v6` `Stello.Benchmark` DLL failures** (`195` total, `1m 15s`); **100% (`46/46`) of Trainer tests passed** (`5/5` `Ctl04StreamTests`, `5/5` `Ctl04LabelsTests`, `4/4` `Ctl04LineageTests`, `5/5` `Ctl04JoinTests`, `7/7` `Ctl04FaultsTests`, `6/6` `BlindAuditTests`, `14/14` `Sp05AuditTests`) and `102/102` match/CLI tests passed.
  - Read-only HOST-T two-pass stream consumption replay (`Stello.Trainer.exe ctl04-stream --mode host-t --workers 4 --pass2-workers 2`, `345.08 s`, exit `0`, `0` errors, `0` replay differences):

| Band | `TRAIN_CORE` uncapped unique (`2M` cap) | `.lab` / `sib-as-scalar` / `Exact` surv | `.sib` append active grps (`unique P`) | Pair mass append (`unique P`) | `VAL_EARLY_STOP` min deep (`min bg`) | Disjoint `MPC_EXPOSED` fit / audit acc |
|---|---:|---:|---:|---:|---:|---:|
| `D12..15` | `2,084,937` (`1,969,351`) | `672,131` / `94,687` / `14` | `16,759` (`15,623`) | `57,540.61` (`53,545.99`) | `940` (`14,138`) | `92,993` / `101,157` |
| `D16..23` | `31,934,848` (`14,929,617`) | `2,288,934` / `768,276` / `5` | `79,177` (`77,165`) | `355,608.54` (`346,543.94`) | `7,751` (`67,956`) | `604,341` / `663,612` |
| `D24..31` | `46,860,846` (`18,064,327`) | `2,664,758` / `931,058` / `1` | `79,587` (`79,415`) | `419,649.76` (`417,951.73`) | `7,898` (`138,262`) | `746,746` / `824,476` |
| `D32..39` | `48,945,250` (`18,582,171`) | `2,666,166` / `901,714` / `0` | `79,241` (`79,436`) | `406,774.90` (`406,540.01`) | `7,889` (`138,639`) | `746,642` / `826,687` |
| `D40..44` | `30,832,970` (`11,515,853`) | `1,520,005` / `496,588` / `729,601` | `49,366` (`49,575`) | `217,007.76` (`216,996.92`) | `7,870` (`138,573`) | `466,895` / `516,432` |
| `D45..52` | `49,324,341` (`17,879,170`) | `1,778,768` / `636,815` / `2,393,285` | `79,207` (`79,764`) | `293,370.20` (`293,367.32`) | `7,954` (`138,316`) | `746,117` / `826,985` |
| `D53..58` | `36,502,022` (`12,928,377`) | `1,187,751` / `131,652` / `1,319,403` | `21,528` (`21,882`) | `59,786.24` (`59,786.24`) | `7,500` (`138,238`) | `559,079` / `619,486` |
| `D59..63` | `29,856,564` (`9,977,085`) | `0` / `0` / `0` | `0` (`0`) | `0.00` (`0.00`) | `0` (`133,666`) | `460,451` / `509,221` |
| **Total `D12..63`** | **`276,341,778`** (`105,845,951`) | **`12,778,513`** / **`3,960,790`** / **`4,442,309`** | **`404,865`** (`402,860`) | **`1,809,738.00`** (`1,794,732.16`) | **`361,764` deep** (`6,570,121` bg) | **`4,423,264`** / **`4,888,056`** |

- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - **Sealed `CTL-04` Exit Artifact — `STREAM-20270101-01`:**
    - `scratch/ctl04-stream/CTL04-STREAM-20270101-01/stream_20270101_01_manifest.json` (`15,626 B`, SHA-256 `23A19D333246380E0965ECE65E338E0EB0E6B6F067F277C7296F50B7C1DD0E47`), binding all 5 reconciled checkpoints (`faults` `EDD20BA9...`, `join` `2E7AC0CB...`, `lineage` `30715399...`, `labels` `48C78ACF...`, `stream` `1E3F4280...`), `215/215` synthetic fail-closed tests, `0/950` exact oracle discrepancies, `0` unaccounted rows, `0` bad accepted groups, `0` implicit fills, `0` violations, `0` exact conflicts, and `0` two-pass replay differences.
  - Bound pre-shuffle restricted-view & consumption SHA-256 digests (`0` Pass 1 vs Pass 2 differences):
    - `MasterPreShuffleConsumptionSha256`: `F372E399B09A8CE54E75F56E09F19DDD943F47A0539E356B825160295D6CD640`
    - `TRAIN_CORE` deep post-quarantine/scrub (matching `CTL04-LABELS`): `F94EB27FE9BC524B99CC854BC1771509F06F1607B15DD0E86F633B0C943150BD`
    - `TRAIN_CORE` uncapped `10M/D` scalar (with `sib-as-scalar`): `77BF364D02036AE9082B08FF70E36B262F95CFBE237EDBC84DED355ABF6CBFC9` (`no-sib`: `9E810C3A98A99ED6...`; weighted `--preserve-ref-mass`: `B6F974290B0BECE3...`; `2M/D` default: `5EF9B1C764C9DFE7...`)
    - `TRAIN_CORE` `.sib` append-mode pairs: `E36E01F14F7551BF40660C53FCBC540D9046F6F8ED304B8F6F4C28436FB90D74`; active whole-group unique parents: `A091A0FCD8F76A03522CA16350A3E83DDB5ACFEF8E1C25204FE12FF2E455C28C`; `stello16`+2D-mob feature gate: `B9E9F8B17A99A6BE...`; `--smooth 2` stage exposure: `C9AC38F7EEA1977D...`
    - `VAL_EARLY_STOP` deep post-quarantine/scrub (matching `CTL04-LABELS`): `7FDF6183D9A3BE9096631D0912D84D166F837D886050AE7AAA7870D207EF84D6`; deep dedup consumer: `60B860376E7B0989...`; bg consumer: `2CAC333880E5386E...`
    - `VAL_DEV_EXACT`: bg `9CA0FAF37E8E100B...` (`1,418,562` acc), exposed dev `.sib` (`1,696` groups / `18,282` children intact, `0` dropped for Train) `CE455FDE0B5144ED...`; `VAL_DEV_PLAY`: bg `81D64229437C6C92...` (`1,404,612` acc)
    - Disjoint `MPC_EXPOSED` partition `MPC-EXPOSED-FIT-AUDIT-20270101-01` (`4D79F37302B40E82...`): `MPC_EXPOSED_FIT` `1167492D638FD5D7...` (`4,423,264` acc), `MPC_EXPOSED_AUDIT` `DF59E30878B638EC...` (`4,888,056` acc)
  - Local run artifacts under git-ignored `scratch/ctl04-stream/CTL04-STREAM-20270101-01/` (`1,527,080 B` = `1.4563 MiB` total, blind-safe verified):
    - `stream_20270101_01_manifest.json` (`15,626 B`, SHA-256 `23A19D333246380E0965ECE65E338E0EB0E6B6F067F277C7296F50B7C1DD0E47`)
    - `manifest.json` (`20,606 B`, SHA-256 `1E3F42805F65881FD7F70318966028E3EC695C2766ADC46568A303CE16CB8C85`)
    - `ctl04_stream_host_t.json` (`262,434 B`, SHA-256 `13C088AA11398B80A2CDFFA07DB58605BE6B979A9BF8A5204DDC3C77F8D09317`)
    - `ctl04_stream_synthetic.json` (`9,764 B`, SHA-256 `8199035A0301B2EA5C873492F9AD7B17BF2DEE4678C7AB74358C0015A05E7237`)
    - `ctl04_faults_regression.json` (`28,733 B`, SHA-256 `F51D5848A350C1358343369ED4E3B11DC0D5AADFDEE725F8DA74E4831FA709B7`)
    - `ctl04_join_regression.json` (`28,779 B`, SHA-256 `C58F0FD75643407C6065D4C78246D76098142B87A4AF83B846F0823D6327EF08`)
    - `ctl04_lineage_regression.json` (`8,313 B`, SHA-256 `8D96A423E3FD3C913B92553F0CB498AAFC7AFE50EA3B33172FAA16071038F0A2`)
    - `ctl04_labels_regression.json` (`7,336 B`, SHA-256 `BA9171C1DE4069F5125662EF041E361EA348E47417CEFF888DB38EE7A17B281C`)
    - `egaroucid_engine_tests.trx` (`313,333 B`, SHA-256 `A2F2FCA1949F8A4131273ABE122CD7410037ECCC1F2D181A8DFB2A838DC807AC`)
    - `stello_engine_tests.trx` (`832,156 B`, SHA-256 `ADB20D6F35043A287669370846DCB5C3C5456818060B6685AF3544B8FE15C857`)
  - Built Trainer binaries: `Stello.Trainer.dll` (`1,599,488 B`, `2CE76F0E3FAC8190A0D691B78B51DD5C6850CC6926D62E6ACC9AE510E471CF4D`), `Stello.Trainer.exe` (`162,816 B`, `E5A7588FD33C829286B4AE89EC7D188EA5AE81BCA09ABA665AFB1CEE44C924A3`).
  - Explicit absences / not run (by scope): `CTL-05`, `Stello.Ggs.Tests`, oracle solves, calibration, fitting, training, match scoring, commits/pushes. Zero modifications to raw `Training data/` originals, zero invalidations to `REF-20270101-01`, `BASE-20270101-01`, `INV-20270101-01`, or any prior `CTL-04` checkpoint.
- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - `O-S-2027-01-01-21` / `O-T-2027-01-01-06` non-learning wall & scratch: total session wall `~34 min` of `45 min` ceiling (two-pass HOST-T replay `5m 45s`); local scratch `1.4563 MiB` (`1,527,080 B`) of `256 MiB` ceiling; read-only on `Training data/`.
  - Global `L07-CAP` debit this checkpoint: **`0`** (unchanged from `CTL04-LABELS-20270101-01`: remaining `119.974342` host-h, `959.942595` CPU core-h, `60.0` GPU-h, `31.998810 GiB` scratch, `100,000` trajectory games, `1,996,958` label attempts, `50,000` parent attempts).
  - Protected exposures/slots: before = `0` debited, reserved = `0`, used = `0`, remaining = `21,250` untouched reserve families + `86` `MPC_*_CONFIRM` + `1,417` `TEST_SEALED`, `1` global native look unused.
  - Last good tuple: `REF-20270101-01` (`66D72CBA...`), `BASE-20270101-01` (`4A1A4460...`), `INV-20270101-01` (`F2B1D84A...`), and **`STREAM-20270101-01`** (`23A19D33...`, binding `faults` `EDD20BA9...` + `join` `2E7AC0CB...` + `lineage` `30715399...` + `labels` `48C78ACF...` + `stream` `1E3F4280...`).
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`CTL-04` EXITED — `STREAM-20270101-01` SEALED WITH ZERO DEFECTS** (all 5 checkpoints — `faults`, `join`, `lineage`, `labels`, `stream` — reconciled cleanly with `0` unaccounted rows, `0` bad accepted groups, `0` unexpected neighbor/bg fills, `0` role/board/exclusion violations, `0` exact conflicts, `0/950` exact oracle discrepancies, and `0` replay differences across two independent passes).
  - Eligible next unit: **`CTL-05` (Support and cost)** in a fresh chat — both mandatory prerequisites `BASE-20270101-01` (`4A1A4460...`) and `STREAM-20270101-01` (`23A19D33...`) are now sealed! (Note: `CTL-05` is NOT started here.)
  - Owner stop: requires separate owner request and finite `O-T` + `O-L` approvals for `CTL-05` (starting with its first named checkpoint). Stopped at the `CTL-04 / stream` & `STREAM-20270101-01` exit handoff.



## CTL-05 / lock (`CTL05-LOCK-20270101-01`) — Pre-Results `@0` Round Entry & Lock — 2027-01-01 — HOST-T

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `CTL-05@0` (Support and cost) / checkpoint `lock` (1 of 3: `lock`, `support`, `quote`) / `CTL05-LOCK-20270101-01` — **pre-results `@0` Round-template Entry & Lock specification ONLY** (`CTL-05 / support`, `CTL-05 / quote`, `Quote(0)`, scoring, acquisitions, fitting, calibration, and matches **NOT run**).
  - Finite work keys (`lock`): `prereq-reverify`, `settled-vs-open-audit`, `lock-spec-freeze`, `blind-safe-manifest-seal`, `findings-handoff-append`.
  - Parent entries & sealed prerequisites (all re-verified pre-work on disk, 100% byte & SHA-256 match):
    - Pre-append `Plans/stello-8-development-findings.md`: `398,801 B`, SHA-256 `7F47752B3CC9EB336CA12EC3C269D7F163699F96B453C9C0067C3FD785E6A389`
    - Sealed `REF-20270101-01`: `Stello.Cpp/out/ctl01-ref/CTL01-RECON-20270101-01/manifest.json` (`15,670 B`, SHA-256 `66D72CBA9B4D8F07ECA6FD21AD5B84F6361176FFE341DAC824ACF6A3E22F9C57`)
    - Sealed `BASE-20270101-01` (Parent 1): `Stello.Cpp/out/ctl02-base/BASE-20270101-01/manifest.json` (`5,331 B`, SHA-256 `4A1A4460404DCB1DA7B44DE4663C077BA443579193E5726796CBA4AC34999389`)
    - Sealed `INV-20270101-01`: `scratch/ctl03-yield/CTL03-YIELD-20270101-01/inv_20270101_01_manifest.json` (`5,747 B`, SHA-256 `F2B1D84AE5E886FAF1E539C70E73C3AB47712E443DF2DC8A2A8D37E1D4C51342`)
    - Sealed `STREAM-20270101-01` (Parent 2): `scratch/ctl04-stream/CTL04-STREAM-20270101-01/stream_20270101_01_manifest.json` (`15,626 B`, SHA-256 `23A19D333246380E0965ECE65E338E0EB0E6B6F067F277C7296F50B7C1DD0E47`), binding `CTL04-STREAM-20270101-01/manifest.json` (`20,606 B`, SHA-256 `1E3F42805F65881FD7F70318966028E3EC695C2766ADC46568A303CE16CB8C85`) and `MasterPreShuffleConsumptionSha256` (`F372E399B09A8CE54E75F56E09F19DDD943F47A0539E356B825160295D6CD640`)
    - Prior `ROUND` ID: `not applicable (initial @0 slice; CTL-05 parents are BASE-20270101-01 and STREAM-20270101-01)`
    - `T-LOCK` continuity (re-verified live via read-only `Stello.Trainer.exe blind-audit --checks lock`, `0.28 s`, exit `0`, `20/20` entries, `67,245` ply-8 D4 families, `14/14` panels, `22,150` starts, `0` violations/overlaps, `1,696` exposed dev `.sib` groups / `18,282` children, `0` errors):
      - `manifests_sha256.txt`: `5B738F53DE6E2C5A18BD85747CC8BB92EDAC36CABB1A4F7B44122CAAE4276BB7`
      - `ply8_family_partition.tsv`: `0D98528939D2680CC5BEA937FF3220A91C1A4D77180171B79CB4BA907848A960`
      - `panels_manifest.json`: `8933470E788842C26476923324514576DBFF8FC169C158E0B5A7700F9A155958`
      - Directory latest-write timestamps unchanged (`0` intervening writes): manifest dir `2026-12-20T00:08:06.6667865Z`, `Training data/` subdirs `2026-12-20T23:28:37.7104336Z`, `Plans/benchmark-results` `2026-12-31T06:34:43.3418768Z`.
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Approvals: `START-2027-01-01-01` (carried forward); `O-T-2027-01-01-07` (read-only verification of `T-LOCK` continuity digests, sealed `REF`/`BASE`/`INV`/`STREAM` manifests, and non-protected aggregate metadata for already-exposed dev/pilot roles only — zero protected rows/keys/starts/outcomes/private paths emitted, zero writes to `Training data/`, zero scoring or support-join execution); `O-L-2027-01-01-02` (drafting and freezing pre-results `@0` Round-template Entry & Lock specification and identifying missing owner decisions — zero source edits, zero engine/model changes, zero acquisitions, zero fitting/training/calibration/matches, `0` `L07-CAP` debit, zero commits or pushes).
  - Custodian non-use attestation: Owner attests zero intervening access, modification, or use of any protected panel, reserve, confirmation role, or `Training data/` stream since `STREAM-20270101-01` (`2027-01-01`).
  - Pin & host (`HOST-T` = `HOST-S`): Git `HEAD = bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`, base tree `774a03c08105d07829a11f19c2f4c682ee865147`, submodule `Gameshell` `788d2d395d8282ce0ead7dc52d936f468bbab4b3`, plus ONLY unchanged prior `CTL-01` (`10` files) and `CTL-04` (`22` files) isolated tooling/test files (all `26` primary tooling files re-hashed in `manifest.json`; `0` source edits). All `6/6` `REF-20270101-01` binaries (`B-X` `29031377...`, `clang-release` `29031377...`, `windows-ffi` `533BA83A...`, `wasm-st` `F1B0AB84...`, `wasm-mt` `1ED3AF54...`, incumbent `A` `6840E3C0...`) and all `5/5` built CLI/Benchmark/Trainer executables (`stello-cpp.exe` `6119924A...`, `Stello.Benchmark.dll/.exe` `7A708527...`/`A4DDE849...`, `Stello.Trainer.dll/.exe` `2CE76F0E...`/`E5A7588F...`) verified bit-for-bit immutable. Hardware: AMD Ryzen 7 7800X3D (`8C/16T` non-hybrid, `96 MiB` L3), `31.14 GiB` RAM, RTX 4080 (`16 GiB` VRAM, driver `621.40`), Windows 11 `10.0.26300`, High Performance power plan, `.NET 10.0.405`, Clang `23.1.7`, Python `3.14.11` (`PyTorch/CUDA` still missing per `INV-20270101-01`).
  - **Key pre-results metadata & audit findings (no arbitrary defaults invented):**
    1. **Exposed dev / pilot anchor audit (`900` total already-exposed non-protected families; `0` protected families):** `VAL_DEV_EXACT` (`200` families, `A5F27A62...`), `VAL_DEV_PLAY` (`200` families, `10A0B620...`), and `RES_SP05_PILOT` (`500` families, `FED887E7...`). Non-protected aggregate audit established that: (a) `val_dev_exact_1000.sib` (`1,000` exact roots at `D39..43`, `10,242` children, file `1CA86F54...`, pre-shuffle `A30C6E27...`, TSV `F6A5B70B...`) and `val_dev_mid_600.sib` (`600` `Edax sd 14` roots at `D24/32/38`, `7,021` children, file `C050C19C...`, pre-shuffle `0AFA5D6E...`, TSV `7803C147...`) share the **exact same `200` `VAL_DEV_EXACT` families (`200/200` overlap)**; (b) `val_dev_exact_pilot96.sib` (`96` groups, `4A66D4F2...`) is a **`96/96` strict subset** of `val_dev_exact_1000.sib`; (c) `val_dev_exact_1000.sib` (`LabeledSource = SelfPlaySibling`) has **NOT yet been independently dual-oracle certified (`EG8 8.0.0 == Edax 4.7`)** under the `CTL-02`/`CTL-04` cold truth contract, and `val_dev_mid_600.sib` (`Edax sd 14`) cannot qualify early-stage claims on its own (`R05-R`); and (d) `VAL_DEV_PLAY` (`200`) and `RES_SP05_PILOT` (`500`) currently have **`0` pre-built exact `.sib` all-child anchors** on disk.
    2. **Live `BASE-20270101-01` evaluated-board `D` distribution (`CTL02-WORK`):** On `mid_parity_colour_500ms_1t` (`471.1M` nonterminal evals, primary `500 ms/move 1t` clock), `99.8%` of evaluated boards lie in `D24..58` (`D24..31: 7.7%`, `D32..39: 40.5%`, `D40..44: 29.5%`, `D45..52: 18.9%`, `D53..58: 3.2%`, `D16..23: 0.2%`, `D59..63: 0.0%`); on `tpg15s_retained_vs_cold_1t::retained` (`960.6M` nonterminal evals), `72.3%` lie in `D40..58` (`D32..39: 24.5%`, `D40..44: 27.0%`, `D45..52: 33.1%`, `D53..58: 12.2%`); and on `midexact_500ms_1t` / `handover_500ms_1t`, `96.7%–99.3%` lie in `D45..58`. This confirms why `E05-H`'s `81.9%` *root* `D24..39` share is not evaluated-board exposure.
    3. **Exact `72,819`-row `F16`/`W32` orbit geometry verified (`Patterns.cs` & `p51_audit_stello16_loo.md`):** `corner9` (`10,206` folded / `19,683` raw), `edge+2x` (`29,646` / `59,049`), `hv2` (`3,321` / `6,561`), `center10` (`29,646` / `59,049`) = **`72,819` folded rows** (`144,342` raw), `16` occurrences, `120` unordered pairs (`582,552 B` i8 for `F16 K8`, `2,330,208 B` i8 for `W32`).
    4. **Missing support-join tooling identified:** Neither `bench-gen` nor `eval-val` computes joined support or whole-job cost (`CTL-05.md`); `ctl02_work_trace.exe` does not emit sampled evaluated boards; `ctl04-stream` does not compute `72,819`-row `F16`/`W32` & `120`-pair joint support joins; and `RegretCommand` does not compute ply-8 family-clustered `R06-STAT` PCG64 (`seed=60607`, `100,000` draws) bootstrap intervals.
- **Round-Template Entry — Before Work (`@0`, full specification in `scratch/ctl05-support/CTL05-LOCK-20270101-01/round0_lock_spec.md`):**
  - **Last good `D, S, P, T`, scorer, environment & rollback ID:** `D` = `STREAM-20270101-01` (`23A19D33...` / `MasterPreShuffleConsumptionSha256` `F372E399...`); `S` = `S_0` (`REF-20270101-01` `66D72CBA...` + `BASE-20270101-01` `4A1A4460...`); `P, T` = preserved historical 13-hash core lineage (`INV-20270101-01` `F2B1D84A...`, `B-X`+`A` for any new work only); scorer = incumbent `A` (`6840E3C0...`); env = `HOST-T` (= `HOST-S`); rollback = `REF-20270101-01` + `BASE-20270101-01` + `STREAM-20270101-01`.
  - **`Quote(0)` ID + premise + single varied factor + counterfactuals:** `Quote(0)` = `not applicable (output of CTL-05 / quote)`; premise (`FIX`, `D07-03`/`D07-05`): test pairwise (`F16 K8`) and compact higher-order (`W32`) interactions on the identical `16` occurrences (`72,819` folded rows) vs fresh `L0` and budget-matched additive `L+` on the cleaned existing core (`Quote(0) = 0` expected baseline pending `CTL-05 / support`); single varied factor isolated per matched pair (`L+ vs L0`, `F16 vs L+`, `W32 vs L+`, `W32 vs F16`, optional `EV-05 vs control`); counterfactuals = `A` (opportunity cost only), `D_0` zero-addition core, `L0`, `L+`.
  - **Immutable Input Digests (`S_0`, `P_0`, `T_0`, `D_0`):**
    - `S_0`: `B-X` `29031377...`, `A` `6840E3C0...`, ABI `3`, ISA `V4`, all 5 active scoring roles (`leaf`, `order`, `mid-screen`, `end-screen`, `end-order`), exact mid/end MPC tables (`engine.cpp#L35-L83`, `stello16`+mob, `t=1.40` mid, `kSelectivityT={0,1.13,1.55,1.81,2.32,2.57,3.29}` end), `book=off`, `ponder=off`, `hb=19` (`32 MiB`), `large_pages=true`, `1t/1w`, `1t/8w` spread, `8t/1w` spread, `CTL02` proof/timing rules (5/5 endgame/concurrent nulls PASS; midgame noise floor accepted `O-S-2027-01-01-16`).
    - `P_0` / `T_0`: `TRAIN_CORE` (`41,009` families) only, zero book/match seeds; `P_0` new trajectory generation `not applicable` for zero-addition `D_0`; `T_0` strict fixed `LabeledData.TryClassifySearchResult` + `EvaluatePositionStrictDetailed` (`max(1, e-9)` cap, terminal/pass first, exact solve at cutoff before forced placement, non-Exact/sentinels quarantined) + dual cold exact oracles (`EG8 8.0.0` `11FC9E01...`, `Edax 4.7` `0A576EEB...` + `eval.dat` `F8B22996...`, Stateless Exhaustive).
    - `D_0` cleaned `STREAM-20270101-01` views: `TRAIN_CORE` deep post-quarantine `F94EB27F...`, bg uncapped `10M/D` `BCAE08CB...`, scalar uncapped `10M/D` with `sib-as-scalar` `77BF364D...` (`no-sib` `9E810C3A...`), `.sib` active whole-group unique parents `A091A0FC...` (append-mode diagnostic `E36E01F1...`), `stello16`+2D-mob feature gate `B9E9F8B1...` (`0` pair-only skips); `VAL_EARLY_STOP` deep `60B86037...` / bg `2CAC3338...`; `VAL_DEV_EXACT` bg `9CA0FAF3...` / `.sib` union `CE455FDE...`; `VAL_DEV_PLAY` bg `81D64229...`; disjoint `MPC-EXPOSED-FIT-AUDIT-20270101-01` (`4D79F373...`): fit `1167492D...` / audit `DF59E308...`.
  - **Lock Terms (`L07-DEV`, `R06-STAT`, & Open Owner Items `OD-01..OD-05`):**
    - Settled: Primary = reloaded integer cold nonselective `h2` tie-neutral exact regret (discs/root); secondary/guardrails = `h1`/`h3`, actual choice, `>=4`/`>=8`-disc loss, WLD reversals, repairs vs regressions, tails, bias/MAE, raw & BASE-exposure-weighted by evaluated `D`, parity, move class, support, role, zero imputation; `R06-STAT` ply-8 family-clustered bootstrap within strata, PCG64 `seed=60607`, `100,000` draws, two-sided `1 - 0.05/m`; `L07-DEV` gain `>= 0.05` discs/root, both paired seeds `>0`, adjusted lower `>0`, leave-largest-family-out `>0`, rotating dev corroborated, upper harm `<= +1.0 pp` `>=8d` & `<= +0.05` discs/root on named dev strata; growth `>= 0.01` discs/root per `10` additional all-in host-h & `>20%` drift freeze; stop/rollback routes (`LAST` to reconciled tuple on shared defect; flat FM closes FM growth only; skipped W32 blocks growth; two consecutive flats end track).
    - **Unresolved mandatory parameters (`HOLD` — zero arbitrary defaults invented; explicit owner sign-off required before `CTL-05 / support`):**

| Decision ID | Unresolved Item Requiring Explicit Owner Sign-Off | Candidate Options (Not Adopted Until Signed) | Blocks |
|---|---|---|---|
| **`OD-01`** | Numeric minimum scalar / parent / family / effective-family and `72,819`-row F16/W32 + `120`-pair joint support thresholds per mandatory `D x role x parity x source` cell (`D24..58`), zero/rare/common cutoffs (`1..19` vs `1..9`), max uncovered/rare live exposure mass, and minimum `DEV_FIXED` `h2` precision/SE ceiling | See `round0_lock_spec.md` §3.A.3 (e.g., `zero=0 / rare=1..19 / common>=20`, `<1%` zero / `<5%` rare F16 lookup mass, `<5%` zero pair mass, paired SE `<=0.015` discs/root) or custom owner floors. | `CTL-05 / support` verdict & `CTL-05 / quote` |
| **`OD-02`** | Partition of the `900` already-exposed non-protected families (`VAL_DEV_EXACT` 200 + `VAL_DEV_PLAY` 200 + `RES_SP05_PILOT` 500) into Fixed vs Rotating blocks, bounded dual-oracle (`EG8 == Edax 4.7`) exact certification of `DEV_FIXED` + creation of `DEV_ROT_0`, `val_dev_mid_600.sib` (`Edax sd 14`) diagnostic vs stronger early anchors, named dev harm strata, and exact rotating-dev corroboration criterion | Recommended Option A: `DEV_FIXED = VAL_DEV_EXACT` (200, certify 1,000 roots), `DEV_ROT_0 = VAL_DEV_PLAY` (200, build/certify 600–1,000 fresh roots), `RES_SP05_PILOT` (500 -> `200` `DEV_ROT_1` + `200` `DEV_ROT_2` + `100` `TEACH_QUAL_POOL`); `val_dev_mid_600` non-binding diagnostic; named strata `D39..43` + odd/even. | `@0` lock finalization & `CTL-05 / support` anchored-loss join |
| **`OD-03`** | (a) Active `.sib` view (active whole-group unique parents `A091A0FC...` vs append-mode `E36E01F1...`) & `sib-as-scalar` ON (`77BF364D...`) vs OFF (`9E810C3A...`); (b) fresh explicit `L0` recipe weights/smoothing/LR/clip (`W3_clean6` flags missing); (c) two paired deterministic seed maps (`SEED_A`/`SEED_B`), matched compute/update budget, & `F16`/`W32` integer export contracts; (d) CUDA/PyTorch provisioning on `HOST-T` before `EV-03`/`EV-04` | Recommended: whole-group unique parents (`A091A0FC...`), `sib-as-scalar` ON (`77BF364D...`), `--max-per-discs 10000000`, `--preserve-ref-mass off`, `I04-F` `Q=128, u=16` for F16, explicit W32 i8/i16 shared-head contract, `SEED_A=0x57E1102027000001` / `SEED_B=0x57E1102027000002`. | (a) `CTL-05 / support` view; (b–d) `EV-02..EV-04` |
| **`OD-04`** | (a) Multiplicity family size `m` (`6` vs `4`) for `1 - 0.05/m` CIs; (b) tie/selection precedence (`L0 -> L+ -> F16 K8 -> W32` parsimony); (c) single predeclared `EV-05` trigger & axis or explicit `@0` bypass; (d) censoring/missing-case rule (`0` missing roots on `DEV_FIXED`/`DEV_ROT_0`, adversarial worst-case bounds elsewhere) | Recommended: `m = 6` (`99.167%` CIs), strict parsimony precedence, `0` missing roots on exact dev sets, explicit owner choice on `EV-05` trigger vs `@0` bypass. | `@0` statistical lock finalization before outcomes |
| **`OD-05`** | Separate **`O-S`** approval (plus `O-T` + `O-L` for execution) to build & synthetically test missing `CTL-05 / support` tooling: isolated `ctl05-exposure-capture` (BASE reproduction + stratified sampled evaluated boards) + `Stello.Trainer` `ctl05-support-join` (`72,819`-row F16 & `120`-pair support join + `R06-STAT` family-clustered PCG64 regret) + optional dual-oracle anchor certifier per `OD-02` | Approve bounded `O-S` tooling build/rehearsal + `O-T`/`O-L` support-join run in a fresh chat. | `CTL-05 / support` execution |

- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - Blind-safe local lock artifacts under git-ignored `scratch/ctl05-support/CTL05-LOCK-20270101-01/` (`81,733 B` = `0.0779 MiB` total of `32 MiB` cap; automated `AssertBlindSafeSerializedReport` substring check passed `0` hits across all 3 files):
    - `manifest.json` (`21,202 B`, SHA-256 `2DDBB4B4E5FEEDCC82B366E6EC2BEBA419F79F6E55C594A57ACDE1F7EC2A7BDC`)
    - `round0_lock_spec.md` (`54,419 B`, SHA-256 `A750171C09E536CEBEB5DB1C25B3E46D320813BEDE7ADF72551D8D803ECAA169`)
    - `t_lock_continuity_check.json` (`6,112 B`, SHA-256 `ED416A2DF8E978F99CA109A4AD4CDB6E8FBBD3C38F4DC4EF566FE72A31628C0F`)
  - Explicit absences / not run (by bounded scope): `CTL-05 / support`, `CTL-05 / quote`, `Quote(0)`, anchor certification/generation, acquisitions, fitting/training, calibration, match scoring, source edits, commits/pushes. Zero faults, zero invalidations to `REF-20270101-01`, `BASE-20270101-01`, `INV-20270101-01`, or `STREAM-20270101-01`.
- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - `O-T-2027-01-01-07` / `O-L-2027-01-01-02` non-learning wall & scratch: wall `~8 min` of `30 min` ceiling (`blind-audit --checks lock` `0.28 s`); local scratch `0.0779 MiB` (`81,733 B`) of `32 MiB` ceiling; read-only on `Training data/`.
  - Global `L07-CAP` (`LEDGER-L07-20270101-01`): debit this checkpoint = **`0`** (unchanged from `O-L-2027-01-01-01`: remaining `119.974342` host-h, `959.942595` CPU core-h, `60.0` GPU-h, `31.998810 GiB` scratch, `100,000` trajectory games, `1,996,958` label attempts, `50,000` parent attempts; worst-case `@0` bill through controls & rollback priced in `CTL-05 / quote`).
  - Global slots before/after: `2` acquisitions / `1` proposed teacher switch / `1` distinguishing check (`EV-05`) / `1` early contrast (`CTL-06`) / `1` dependent contrast (`INT-04`) / `1` native confirmation look (`INT-07`) — all unused. Protected inventory untouched (`21,250` reserve families + `86` `MPC_*_CONFIRM` + `1,417` `TEST_SEALED`, `0` debited, `0` accessed).
  - Last good tuple: unchanged (`REF-20270101-01` `66D72CBA...` + `BASE-20270101-01` `4A1A4460...` + `INV-20270101-01` `F2B1D84A...` + `STREAM-20270101-01` `23A19D33...`).
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`CTL-05 / lock` (`CTL05-LOCK-20270101-01`) COMPLETE — PRE-RESULTS `@0` LOCK DRAFTED; `HOLD` PENDING EXPLICIT OWNER SIGN-OFF ON `OD-01`..`OD-05` BEFORE `CTL-05 / support`** (`CTL-05` partial — `support` and `quote` remain pending; `Quote(0)` NOT issued).
  - Next missing checkpoint: **`CTL-05`, checkpoint `support`** in a fresh chat (after owner signs off `OD-01`..`OD-05` and grants separate bounded `O-S` for missing support-join tooling + `O-T` + `O-L` for `CTL-05 / support` execution; followed by `CTL-05 / quote` for `Quote(0)`).
  - Owner stop: requires explicit owner answers on `OD-01`..`OD-05` plus bounded `O-S` + `O-T` + `O-L` authorization before starting `CTL-05 / support`. Stopped at the `CTL-05 / lock` handoff.


## CTL-05 / support — Part 1 of 2 (`CTL05-SUPPORT-TOOLS-20270101-01`) — Final Pre-Results `@0` Lock & Support-Join Tooling — 2027-01-01 — HOST-S / HOST-T

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `CTL-05@0` (Support and cost) / checkpoint `support` — **Part 1 of 2 ONLY** (Final pre-results `@0` lock addendum binding signed `OD-01`..`OD-05` + build & synthetic rehearsal of missing support-join and anchor-certification tooling) / `CTL05-SUPPORT-TOOLS-20270101-01`. (`CTL-05 / support` Part 2 HOST-T execution, real-data anchor certification, `CTL-05 / quote`, `Quote(0)`, acquisitions, fitting, calibration, and match scoring **NOT run**.)
  - Finite work keys (`support` Part 1): `prereq-reverify`, `final-lock-addendum-seal`, `cpp-exposure-capture-build-verify`, `trainer-support-join-anchors-build`, `release-build-synthetic-rehearsals`, `ref-immutability-manifest-handoff`.
  - Parent entries & sealed prerequisites (all re-verified pre-work on disk, 100% byte & SHA-256 match):
    - Pre-append `Plans/stello-8-development-findings.md`: `417,392 B`, SHA-256 `BDDF334ABF3CE003B5BB3E24DE3A82F52C40CDB68A12DE08D63E72E914043334`
    - Prior `CTL-05 / lock` (`CTL05-LOCK-20270101-01`): `scratch/ctl05-support/CTL05-LOCK-20270101-01/manifest.json` (`21,202 B`, SHA-256 `2DDBB4B4E5FEEDCC82B366E6EC2BEBA419F79F6E55C594A57ACDE1F7EC2A7BDC`) and `round0_lock_spec.md` (`54,419 B`, SHA-256 `A750171C09E536CEBEB5DB1C25B3E46D320813BEDE7ADF72551D8D803ECAA169`)
    - Sealed `REF-20270101-01`: `Stello.Cpp/out/ctl01-ref/CTL01-RECON-20270101-01/manifest.json` (`15,670 B`, SHA-256 `66D72CBA9B4D8F07ECA6FD21AD5B84F6361176FFE341DAC824ACF6A3E22F9C57`)
    - Sealed `BASE-20270101-01`: `Stello.Cpp/out/ctl02-base/BASE-20270101-01/manifest.json` (`5,331 B`, SHA-256 `4A1A4460404DCB1DA7B44DE4663C077BA443579193E5726796CBA4AC34999389`)
    - Sealed `INV-20270101-01`: `scratch/ctl03-yield/CTL03-YIELD-20270101-01/inv_20270101_01_manifest.json` (`5,747 B`, SHA-256 `F2B1D84AE5E886FAF1E539C70E73C3AB47712E443DF2DC8A2A8D37E1D4C51342`)
    - Sealed `STREAM-20270101-01`: `scratch/ctl04-stream/CTL04-STREAM-20270101-01/stream_20270101_01_manifest.json` (`15,626 B`, SHA-256 `23A19D333246380E0965ECE65E338E0EB0E6B6F067F277C7296F50B7C1DD0E47`; `MasterPreShuffleConsumptionSha256` `F372E399B09A8CE54E75F56E09F19DDD943F47A0539E356B825160295D6CD640`)
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Approvals: `START-2027-01-01-01` (carried forward), `O-L-2027-01-01-03` (authorizes ONLY sealing the final pre-results `@0` lock addendum incorporating owner-signed `OD-01`..`OD-04`; `0` `L07-CAP` debit, zero HOST-T execution), `O-S-2027-01-01-22` (authorizes ONLY isolated out-of-tree `ctl05_exposure_capture.exe` under git-ignored `Stello.Cpp/out/ctl05-support/CTL05-SUPPORT-TOOLS-20270101-01/`, scoped `ctl05-support-join` + `ctl05-anchors` subcommands in `Stello.Net/tools/Stello.Trainer` + synthetic-only fail-closed tests in `Stello.Net/Egaroucid.Engine.Tests`, Release build `-warnaserror -p:StelloWasmThreads=required`, synthetic CLI & unit test execution excluding `Stello.Ggs.Tests`, and `6/6` `REF` binary immutability re-check; zero `Training data/` reads, zero HOST-T corpus runs, zero real oracle solves, `0` `L07-CAP` debit, zero commits or pushes).
  - Pin & host (`HOST-S` / `HOST-T`): git `HEAD = bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`, AMD Ryzen 7 7800X3D 8C/16T, Windows 11 Home (`10.0.26300`), Clang `23.1.7` (`-Wall -Wextra -Wpedantic -Werror`), `.NET SDK 10.0.405`. Zero edits to tracked `Stello.Cpp/`, `Stello.Engine/`, or `Stello.Benchmark/` sources. All `6/6` `REF-20270101-01` staged native/WASM/eval binaries re-verified bit-for-bit identical post-build (`B-X` `29031377...`, `clang-release` `29031377...`, `windows-ffi` `533BA83A...`, `wasm-st` `F1B0AB84...`, `wasm-mt` `1ED3AF54...`, incumbent `A` `6840E3C0...`).
  - Signed final pre-results `@0` lock (`OD-01`..`OD-05` bound verbatim before any outcomes; see `round0_lock_final_addendum.md` & `round0_lock_final.json`):
    - **`OD-01`:** `zero = 0`, `rare = 1..19`, `common >= 20` in cleaned `TRAIN_CORE`; mandatory bands `B3..B7` (`D24..58`) require `>= 100,000` unique deep scalars, `>= 10,000` unique complete reliable `.sib` parents, `>= 1,000` effective ply-8 families, max single-family share `<= 2.0%`; live exposure `D24..58` (`500 ms/move 1t` & `15 s/game 1t`) requires `< 1.0%` zero `F16` row lookups, `< 5.0%` rare `F16` row lookups, `< 5.0%` zero unordered pairs; `DEV_FIXED` `h2` paired-diff `SE <= 0.015` discs/root (else `HOLD` for underpower, never infer a data deficit).
    - **`OD-02`:** Option A across the `900` already-exposed non-protected families ONLY (`DEV_FIXED` = `VAL_DEV_EXACT` `200` fam / `1,000` roots `D39..43` dual-oracle certified `EG8 == Edax 4.7`; `DEV_ROT_0` = `VAL_DEV_PLAY` `200` fam / `3` deterministic roots/fam at `D39/41/43` = `600` roots dual-oracle certified in Part 2; `RES_SP05_PILOT` `500` fam split by sorted canonical key + `PCG64` seed `60607` into `DEV_ROT_1` `200` + `DEV_ROT_2` `200` + `TEACH_QUAL_POOL` `100`); `val_dev_mid_600.sib` (`Edax sd 14`) non-binding diagnostic only; named harm strata `D in {39..43}` and `{odd, even}` (`<= +0.05` disc/root); rotating corroboration requires `g_rot > 0` on both seeds, positive leave-largest-family-out, and upper harms (`<= +1.0 pp >=8d`, `<= +0.05` named strata) passed on `DEV_ROT_0`.
    - **`OD-03`:** Cleaned `STREAM-20270101-01` uncapped `--max-per-discs 10000000`, `sib-as-scalar ON` (`77BF364D...`), active whole-group unique `.sib` parents (`A091A0FC...`), `--preserve-ref-mass off`; fresh explicit `L0` recipe (`stello16`+1D/2D mob, `60` stages, `u=16`, `--smooth 0`, `--dedup best`, `bg=1.0`, `tier1=4.0`, `tier2=4.0`, `s2-c1=8.0`, `s2-c2=8.0`, `exact-weight=8.0`, `close-weight=0.5`, `pair-weight=1.0`, `pair-min-gap=1.0`, `pair-focus=1.0`, `pair-focus-norm=parent`, `--clip-pred 64.0`, `--coord-round off`, `VAL_EARLY_STOP` stopping only; NOT claiming `W3_clean6` reproduction); `SEED_A = 0x57E1102027000001`, `SEED_B = 0x57E1102027000002`; `F16 K8` per `I04-F` (`i8 Q=128`, `u=16`, `roundAway`, signed `i64` oracle) and `W32` D4-tied `i8` embedding sum over same `72,819` folded rows -> clip -> multiply halves -> `16 -> 1` shared head with widened per-layer integer oracle (scales frozen before `EV-04`); GPU PyTorch/CUDA provisioning remains a separate bounded `O-S` before `EV-03`/`EV-04`.
    - **`OD-04`:** `m = 6` (`99.167%` central percentile CIs across `C1..C6`); strict parsimony precedence `L0 -> L+ -> F16 K8 -> W32`; explicit `EV-05` `BYPASS` at `@0` (1 global slot preserved unused); `0` missing/uncertified roots permitted on `DEV_FIXED` and `DEV_ROT_0`, adversarial worst-case bounds elsewhere.
    - **`OD-05`:** Approved under `O-S-2027-01-01-22`.
  - Scoped tooling delivered & counterevidence caught during build verification:
    - Out-of-tree isolated C++ exposure capture (`Stello.Cpp/out/ctl05-support/CTL05-SUPPORT-TOOLS-20270101-01/`): `exposure_trace.hpp`, `ctl05_exposure_capture.cpp`, `build_and_verify.py`, `ctl05_exposure_capture.exe` (`10,364,416 B`, `439B61CB...`), and `ctl05_exposure_clean.exe` (`10,276,352 B`, `515BA4CF...`). Hooks all 13 nonterminal eval sites + terminal sites on an out-of-tree copy of `Stello.Cpp/src/` with Li (1994) Algorithm L stratified reservoir sampling by `(role, D)`, exact Hypergeometric SRSWOR multi-threaded merge, and continuous `1t` workload reservoir accumulation. *(Counterevidence caught during distortion check: resetting/merging `std::vector` reservoirs per 3 ms position in `mid100_d12_1t` initially caused `+16.23%` overhead; switching `1t` suite mode to continuous Algorithm L with `__attribute__((noinline))` on the slow path reduced `k=256` distortion to **`+1.52%` (`wall_ratio = 1.0152`, `PASS_FULL`)** with exact `node_ratio = 1.0`, `eval_ratio = 1.0`, `depth_delta = 0`.)*
    - Scoped `Stello.Trainer` & synthetic test additions (zero changes to `Stello.Engine`, `Stello.Benchmark`, or prior `CTL-04` modules): [F16OrbitGeometry.cs](../Stello.Net/tools/Stello.Trainer/F16OrbitGeometry.cs) (`20,586 B`, `538E6B32...`), [R06StatBootstrap.cs](../Stello.Net/tools/Stello.Trainer/R06StatBootstrap.cs) (`19,685 B`, `E0C78EAC...`), [Ctl05Anchors.cs](../Stello.Net/tools/Stello.Trainer/Ctl05Anchors.cs) (`74,614 B`, `38905AA3...`), [Ctl05SupportJoin.cs](../Stello.Net/tools/Stello.Trainer/Ctl05SupportJoin.cs) (`94,883 B`, `B1CFBEA5...`), wired in [TrainerProgram.cs](../Stello.Net/tools/Stello.Trainer/TrainerProgram.cs) (`10,600 B`, `034399C3...`), plus [Ctl05SupportToolsTests.cs](../Stello.Net/Egaroucid.Engine.Tests/Ctl05SupportToolsTests.cs) (`18,180 B`, `07DAB432...`).
- **Registered coverage, method, tolerances, failure rules / actual tests and denominators:**
  - Out-of-tree C++ `ctl05_exposure_capture.exe` verification (public fixtures only, `clang++ 23.1.7 -Wall -Wextra -Wpedantic -Werror`, `0` warnings):
    - `R06-PAR` vs `REF-20270101-01`: **`105/105` exact match** across all 7 fields (`0` diffs on both capture & clean binaries; `nodes = 92,929,021`, `evals = 25,737,554`, `reconcile_ok = 105/105`, `large_pages = true`).
    - Deterministic stratified reservoir sampling (`mid100_d12_1t`, `k=128`, `seed=60607`): bit-identical across 2 runs (`sha256 = 8CCF025312A404CA...`), `95` strata, `12,160` sampled boards `100%` valid (`(own & opp) == 0`, `popcount == d`), `max_inclusion_weight_rel_err = 0.0`, `reconcile_ok = true`, blind-safe verified.
    - Multi-threaded `8t` Hypergeometric merge (`mid4_d14_8t_merge`): `PASS` (`93` strata, `reconcile_ok = true`, `large_pages = true`); public `live-games` smoke (`public_starts_smoke_50ms_1t`): `PASS` (`49` common roots, `158` strata, `reconcile_ok = true`, `large_pages = true`).
    - Clean vs trace distortion (`mid100_d12_1t`, 3 paired reps): `clean = 314.03 ms`, `trace(k=0) = 309.22 ms` (`-1.53%`), `trace(k=256) = 318.82 ms` (**`+1.52%`**, `wall_ratio = 1.0152`, `node_ratio = 1.0`, `eval_ratio = 1.0`, `depth_delta = 0`, **`PASS_FULL`**).
  - .NET Release build & synthetic tests (`0` `Training data/` reads, `Stello.Ggs.Tests` excluded):
    - `dotnet build Stello.Net\Stello.Net.slnx -c Release -warnaserror -p:StelloWasmThreads=required` -> **`PASS` (`18/18` projects, `0` warnings, `0` errors)**.
    - `Stello.Trainer.exe ctl05-support-join --mode synthetic` -> **`12/12` PASS** (`6` positive + `6` negative fail-closed cases, `0` missed defects, blind-safe verified).
    - `Stello.Trainer.exe ctl05-anchors --mode synthetic` -> **`10/10` PASS** (`3` positive + `7` negative fail-closed cases, `0` missed defects, blind-safe verified).
    - C++ -> C# public exposure interop (`ctl05-support-join --mode validate-exposure`) -> **`2/2` PASS** (`mid100_d12_1t_det1` `95` strata / `12,160` boards; `public_starts_smoke_50ms_1t` `158` strata / `9,646` boards / `49` common roots).
    - Full `CTL-04` synthetic CLI regression -> **`215/215` PASS, `0` missed defects** (`ctl04-faults` `76/76`, `ctl04-join` `72/72`, `ctl04-lineage` `25/25`, `ctl04-labels` `19/19`, `ctl04-stream` `23/23`).
    - `Stello.Engine.Tests` (`--no-build -c Release`) -> **`593/593` PASS** (`0` failed, `0` skipped).
    - `Egaroucid.Engine.Tests` (`--no-build -c Release`) -> **`191` PASS, `8` expected SKIP (absent optional legacy `v3.0` Rust DLL), `3` unchanged pre-existing out-of-scope legacy `v4`/`v5`/`v6` `Stello.Benchmark` DLL failures** (`202` total; **`53/53` Trainer tests PASS** incl. `7/7` `Ctl05SupportToolsTests`, and `102/102` match/CLI tests PASS).
- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - Blind-safe local artifacts under git-ignored `scratch/ctl05-support/CTL05-SUPPORT-TOOLS-20270101-01/` (`1,279,116 B` = `1.2199 MiB`):
    - `manifest.json` (`12,377 B`, SHA-256 `9572DFD5116F67CF73BCEAA0721F262915E3138B590F77851205E18FB194CCB5`, blind-safe `0` path hits)
    - `round0_lock_final_addendum.md` (`11,138 B`, SHA-256 `105FB83BC64E6826E29DB87F3EFCC1BA010E2800DEC060BECF0B9AF522E12CE6`)
    - `round0_lock_final.json` (`7,142 B`, SHA-256 `675D15E6586A4FFB2EF5BC4655021A2B9E1BF2F91D8680A0426EA7D12CF972F6`)
    - `ctl05_support_join_synthetic.json` (`5,021 B`, SHA-256 `618131464D39A1449750913F541B7C6DE22F0C187846A9C78CA4DC19824F0FD3`)
    - `ctl05_anchors_synthetic.json` (`4,323 B`, SHA-256 `13259D808D97D6A20A3B5C60C79CDFDD2414F553670E0CB9BFD3B948CFF9C963`)
    - CTL-04 regression & TRX logs: `ctl04_faults_regression.json` (`28,733 B`, `279FCAB8...`), `ctl04_join_regression.json` (`28,779 B`, `0D77BC46...`), `ctl04_lineage_regression.json` (`8,313 B`, `082FB29F...`), `ctl04_labels_regression.json` (`7,336 B`, `C3449FE9...`), `ctl04_stream_regression.json` (`9,764 B`, `20AE8244...`), `stello_engine_tests.trx` (`832,156 B`, `7ABDC37D...`), `egaroucid_engine_tests.trx` (`324,034 B`, `6B02291E...`).
  - Out-of-tree C++ binaries & report under git-ignored `Stello.Cpp/out/ctl05-support/CTL05-SUPPORT-TOOLS-20270101-01/` (`22,747,142 B` = `21.69 MiB` recursive):
    - `ctl05_exposure_capture.exe` (`10,364,416 B`, SHA-256 `439B61CB56AF4002908F5AFAC53AF83BDF2B883B88A3E1CBAF0B6840D5D01B0C`)
    - `ctl05_exposure_clean.exe` (`10,276,352 B`, SHA-256 `515BA4CFB1D908AB356BF38C1C16E974B0A6F12D0AB1E7BB28A8228FF64EC886`)
    - `build_and_verify_report.json` (`2,643 B`, SHA-256 `13F3D5BD5AB15A13E6A7E1A8322C207DAB58434FE3D207B600F7C195AB56CDF3`)
  - Built Trainer binaries: `Stello.Trainer.dll` (`1,838,592 B`, SHA-256 `D8627C79F04B1FF0E613FE4BC698FB0D1DF3B63B76AB8439FF7E79A1D6D2BA7E`), `Stello.Trainer.exe` (`162,816 B`, SHA-256 `E5A7588FD33C829286B4AE89EC7D188EA5AE81BCA09ABA665AFB1CEE44C924A3`).
  - Explicit absences / not run (by bounded scope): `CTL-05 / support` Part 2 HOST-T execution, anchor certification on `Training data/`, `CTL-05 / quote`, `Quote(0)`, `Stello.Ggs.Tests`, acquisitions, fitting, calibration, match scoring, commits/pushes. Zero `Training data/` reads, zero faults, zero invalidations to `REF-20270101-01`, `BASE-20270101-01`, `INV-20270101-01`, `STREAM-20270101-01`, or `CTL05-LOCK-20270101-01`.
- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - `O-L-2027-01-01-03` / `O-S-2027-01-01-22` non-learning wall & scratch: session wall `~28 min` of `45 min` ceiling; combined local scratch `22.91 MiB` (`1.22 MiB` `scratch/` + `21.69 MiB` `Stello.Cpp/out/`) of `256 MiB` ceiling; `0` `Training data/` reads.
  - Global `L07-CAP` (`LEDGER-L07-20270101-01`): debit this checkpoint = **`0`** (unchanged from `O-L-2027-01-01-01`: remaining `119.974342` host-h, `959.942595` CPU core-h, `60.0` GPU-h, `31.998810 GiB` scratch, `100,000` trajectory games, `1,996,958` label attempts, `50,000` parent attempts).
  - Global slots before/after: `2` acquisitions / `1` proposed teacher switch / `1` distinguishing check (`EV-05`, explicitly bypassed at `@0`) / `1` early contrast (`CTL-06`) / `1` dependent contrast (`INT-04`) / `1` native confirmation look (`INT-07`) — all unused. Protected inventory untouched (`21,250` reserve families + `86` `MPC_*_CONFIRM` + `1,417` `TEST_SEALED`, `0` debited, `0` accessed).
  - Last good tuple: unchanged (`REF-20270101-01` `66D72CBA...` + `BASE-20270101-01` `4A1A4460...` + `INV-20270101-01` `F2B1D84A...` + `STREAM-20270101-01` `23A19D33...`) + sealed final pre-results `@0` lock (`CTL05-SUPPORT-TOOLS-20270101-01` `9572DFD5...`).
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`CTL-05 / support` Part 1 of 2 (`CTL05-SUPPORT-TOOLS-20270101-01`) COMPLETE — FINAL PRE-RESULTS `@0` LOCK (`OD-01`..`OD-05`) SEALED AND SUPPORT-JOIN / ANCHOR TOOLING BUILT & SYNTHETICALLY VERIFIED** (`CTL-05` partial — `support` Part 2 HOST-T execution and `quote` remain pending; `Quote(0)` NOT issued).
  - Next missing checkpoint: **`CTL-05`, checkpoint `support` — Part 2 of 2 (HOST-T execution)** in a fresh chat: run `ctl05_exposure_capture.exe` on `BASE` + exposed `DEV_FIXED` live-clock workloads (`500 ms/move 1t`, `15 s/game 1t`, guards), run deterministic `RES_SP05_PILOT` 500-family split (`ctl05-anchors --mode split-pilot-host-t`), dual-oracle exact certification of `DEV_FIXED` (`1,000` roots) & construction/certification of `DEV_ROT_0` (`600` roots) under bounded `O-T` + `O-L` (debiting `L07-CAP` oracle attempts), and execute `ctl05-support-join --mode host-t` — followed by `CTL-05 / quote` to issue `Quote(0)`.
  - Owner stop: requires separate owner request and finite `O-T` + `O-L` authorization (with explicit oracle attempt & host-hour ceilings for `DEV_FIXED`/`DEV_ROT_0` dual-oracle certification) before starting `CTL-05 / support` Part 2 on `HOST-T`. Stopped at the `CTL-05 / support` Part 1 handoff.

---

## CTL-05 / support — Part 2A of 2 (`CTL05-ANCHORS-20270101-01`) — HOST-T Pilot Split & Cold Dual-Oracle Exact Anchor Certification — 2027-01-02 — HOST-T

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `CTL-05@0` (Support and cost) / checkpoint `support` — **Part 2A of 2 (HOST-T deterministic `RES_SP05_PILOT` 500-family split and cold dual-oracle exact anchor certification of `DEV_FIXED` + construction/certification of `DEV_ROT_0` ONLY)** / `CTL05-ANCHORS-20270101-01`. Part 2B live exposure capture & `ctl05-support-join --mode host-t`, `CTL-05 / quote`, `Quote(0)`, acquisitions, model fitting, calibration, and match scoring were **NOT run**.
  - Finite work keys (`support` Part 2A): `prereq-reverify`, `anchors-parallel-checkpoint-tooling`, `split-pilot-host-t`, `certify-dev-fixed-host-t`, `build-certify-dev-rot0-host-t`, `ledger-debit-tlock-recheck-manifest-handoff`.
  - Parent entries & sealed prerequisites (all re-verified pre-work on disk, 100% byte & SHA-256 match):
    - Pre-append `Plans/stello-8-development-findings.md`: `434,162 B`, SHA-256 `34F25460E7479FC781CD08E39F3BBB7A82DB251F11B9EF0A7AB09609BDB75325`
    - Prior `CTL-05 / support` Part 1 (`CTL05-SUPPORT-TOOLS-20270101-01`):
      - `scratch/ctl05-support/CTL05-SUPPORT-TOOLS-20270101-01/manifest.json` (`12,377 B`, SHA-256 `9572DFD5116F67CF73BCEAA0721F262915E3138B590F77851205E18FB194CCB5`)
      - `scratch/ctl05-support/CTL05-SUPPORT-TOOLS-20270101-01/round0_lock_final.json` (`7,142 B`, SHA-256 `675D15E6586A4FFB2EF5BC4655021A2B9E1BF2F91D8680A0426EA7D12CF972F6`)
      - `scratch/ctl05-support/CTL05-SUPPORT-TOOLS-20270101-01/round0_lock_final_addendum.md` (`11,138 B`, SHA-256 `105FB83BC64E6826E29DB87F3EFCC1BA010E2800DEC060BECF0B9AF522E12CE6`)
      - Pre-edit `Stello.Net/tools/Stello.Trainer/bin/Release/net10.0/Stello.Trainer.dll` (`1,838,592 B`, SHA-256 `D8627C79F04B1FF0E613FE4BC698FB0D1DF3B63B76AB8439FF7E79A1D6D2BA7E`)
    - Sealed `REF-20270101-01`: `Stello.Cpp/out/ctl01-ref/CTL01-RECON-20270101-01/manifest.json` (`15,670 B`, SHA-256 `66D72CBA9B4D8F07ECA6FD21AD5B84F6361176FFE341DAC824ACF6A3E22F9C57`); all `6/6` `REF` binaries verified bit-for-bit identical both pre-run and post-run (`bx_dll` `29031377...`, `clang-release` `29031377...`, `windows-ffi` `533BA83A...`, `wasm-st` `F1B0AB84...`, `wasm-mt` `1ED3AF54...`, incumbent `A` `6840E3C0...`).
    - Sealed `BASE-20270101-01`: `Stello.Cpp/out/ctl02-base/BASE-20270101-01/manifest.json` (`5,331 B`, SHA-256 `4A1A4460404DCB1DA7B44DE4663C077BA443579193E5726796CBA4AC34999389`).
    - Sealed `INV-20270101-01`: `scratch/ctl03-yield/CTL03-YIELD-20270101-01/inv_20270101_01_manifest.json` (`5,747 B`, SHA-256 `F2B1D84AE5E886FAF1E539C70E73C3AB47712E443DF2DC8A2A8D37E1D4C51342`).
    - Sealed `STREAM-20270101-01`: `scratch/ctl04-stream/CTL04-STREAM-20270101-01/stream_20270101_01_manifest.json` (`15,626 B`, SHA-256 `23A19D333246380E0965ECE65E338E0EB0E6B6F067F277C7296F50B7C1DD0E47`).
    - Pinned independent cold exact oracles (verified pre-run):
      - `Egaroucid 8.0.0` (`Stello.Net/tools/Egaroucid.Runner/bin/egaroucid8-runner.exe`, `2,249,728 B`, SHA-256 `11FC9E0115F1BF23ACD9AE82DC8EB7146D87D3EDBA37F204F93DC1B6186E8EF2`, `1t`, `hb=20`, cold `clear`, `mpc100=7`)
      - `Edax 4.7` (`edax-reversi-master/bin/wEdax-native.exe`, `694,784 B`, SHA-256 `0A576EEB77C873A35083446AC1C40242B57E7E126FB98FF4E75237787B33A5E3`, `1t`, `hb=21`, cold `-solve` `search_cleanup`, nonselective `-l 60`, `-book-usage off`, `-ponder off`) + `eval.dat` (`13,952,436 B`, SHA-256 `F8B2299612D9FA4414157E70E932636E33111C2602D0C2FC382A7D90EF21B792`).
    - `T-LOCK` continuity (re-verified live both pre-run and post-run via `Stello.Trainer.exe blind-audit --checks lock`, exit `0`, `20/20`, `67,245` ply-8 D4 families, `14` panels, `22,150` starts, `0` role violations, `0` inter-panel family/board overlaps, `0` intervening writes to `Training data/`):
      - `manifests_sha256.txt`: `5B738F53DE6E2C5A18BD85747CC8BB92EDAC36CABB1A4F7B44122CAAE4276BB7`
      - `ply8_family_partition.tsv`: `0D98528939D2680CC5BEA937FF3220A91C1A4D77180171B79CB4BA907848A960`
      - `panels_manifest.json`: `8933470E788842C26476923324514576DBFF8FC169C158E0B5A7700F9A155958`
      - Unchanged latest-write timestamps post-run: manifest dir `2026-12-20T00:08:06.6667865Z`, `Training data/` subdirs `2026-12-20T23:28:37.7104336Z`, `Plans/benchmark-results` `2026-12-31T06:34:43.3418768Z`.
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Approvals: `START-2027-01-01-01` (carried forward); `O-S-2027-01-01-23` (scoped ONLY to `--workers N` [default `8`, `1t` per cold oracle instance] and atomic chunked resume checkpointing in [Ctl05Anchors.cs](../Stello.Net/tools/Stello.Trainer/Ctl05Anchors.cs) + synthetic unit test in [Ctl05SupportToolsTests.cs](../Stello.Net/Egaroucid.Engine.Tests/Ctl05SupportToolsTests.cs), Release build `-warnaserror -p:StelloWasmThreads=required`, synthetic rehearsal + `Ctl05SupportToolsTests`, and `6/6` `REF` immutability check; zero `Stello.Cpp`/`Stello.Engine`/`Stello.Benchmark` edits); `O-T-2027-01-01-08` (read-only access ONLY to `sp05-manifests/{manifests_sha256.txt,ply8_family_partition.tsv,panels_manifest.json}`, already-exposed `VAL_DEV_EXACT` `val_dev_exact_1000.sib` + `val_dev_exact_1000_families.tsv`, and already-exposed `VAL_DEV_PLAY` `val_dev_play-d{39,41,43}.bin/.prov`; zero protected reserve/`MPC_*_CONFIRM`/`TEST_SEALED` access, zero corpus writes); `O-L-2027-01-01-04` (cold dual-oracle exact certification of `DEV_FIXED` and deterministic `DEV_ROT_0` within finite ceilings: `90 min` / `1.50` learning host-h, `12.0` CPU core-h, `45,000` incremental oracle attempts, `128 MiB` local scratch; zero acquisitions, zero fitting/training, zero commits/pushes).
  - Custodian non-use attestation: Owner attested zero intervening access, modification, or use of any protected panel, reserve, confirmation role, or `Training data/` stream since `CTL05-LOCK-20270101-01`.
  - Pin & host (`HOST-T`): Git `HEAD = bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`, submodule `Gameshell = 788d2d395d8282ce0ead7dc52d936f468bbab4b3`; AMD Ryzen 7 7800X3D (`8C/16T` non-hybrid, `96 MiB` L3, idle load `3%`, `19.09 / 31.14 GiB` RAM free), Windows 11 `10.0.26300`.
  - **Evidence & counterevidence caught during execution:**
    1. *SP05 families TSV schema mismatch caught before launch:* On disk, `val_dev_exact_1000_families.tsv` (`17,018 B`, `F6A5B70B...`) uses the SP05 indexed schema `root_idx\tfamily_idx\tempties\tdiscs\tchild_count` (`family_idx` `0..199` indexing canonical sorted `VAL_DEV_EXACT` entries, `5` roots/family across `D39..43`, `10,242` total children) rather than explicit hex `BoardKey` columns. Added strict manifest-verified SP05 indexed TSV parsing (validating contiguous `root_idx`, `empties + discs == 64`, `groups[i].ChildDiscs == discs + 1`, `groups[i].Children.Length == child_count`, and role bounds) in `Ctl05Anchors.cs` with synthetic unit-test coverage (keeping 1-arg `LoadRootFamiliesTsv` compatible with `Ctl05SupportJoin.cs` without modifying `Ctl05SupportJoin.cs`).
    2. *Real-world atomic checkpoint recovery verified on `DEV_ROT_0` chunk `#67`:* During `DEV_ROT_0` Pass 1 (`8w`, `chunkSize=32`), `121/193` chunks (`3,872/6,161` children, `0` conflicts) persisted atomically to `dev_rot_0_cert.ckpt.json` before failing closed at `19m48s` (`1,188.0 s`) on chunk `#67` (`root #210 child #3`, `EG8 = Ok/exact/nonsel`, `Edax = Timeout` after hitting the default `180 s` 32-board batch cutoff and `90 s` single-board fallback under 8-worker L3 contention). Raising `ColdDualOraclePair.EvaluateExactChunk`'s batch timeout to `600 s` (`300 s` single-board EG8) inside `Ctl05Anchors.cs` (zero cold-reset or nonselective semantic changes), rebuilding & re-verifying synthetic tests + `6/6` `REF` immutability, and resuming at `6w` certified all `72` remaining chunks (including chunk `#67`) cleanly in `1,183.454 s` with **`0` conflicts and `0` retries**. All aborted Pass 1 wall, CPU core-time, and oracle attempts are conservatively debited against `LEDGER-L07-20270101-01`.
- **Registered coverage, method, tolerances, failure rules / actual tests and denominators:**
  - Scoped tooling verification (`O-S-2027-01-01-23`, zero `Stello.Cpp`/`Stello.Engine`/`Stello.Benchmark` edits):
    - `dotnet build Stello.Net/Stello.Net.slnx -c Release -warnaserror -p:StelloWasmThreads=required` -> **`PASS` (`0` warnings, `0` errors)**.
    - `Stello.Trainer.exe ctl05-anchors --mode synthetic` -> **`10/10` PASS** (`3` positive, `7` negative fail-closed cases, `0` missed defects, `0.15 s`, blind-safe verified).
    - `Ctl05SupportToolsTests` (`--no-build -c Release`) -> **`8/8` PASS** (`0` failed, `0` skipped, `1 s`), including `ParallelWorkersAtomicChunkedResumeAndSp05IndexedFamiliesTsv_ExactMatchAndFailClosed` (1w vs 4w exact identity, mid-run interruption + clean atomic resume, tamper rejection on input digest / oracle identity / chunk digest, and SP05 indexed TSV bounds).
    - `6/6` `REF-20270101-01` binaries verified bit-for-bit unchanged post-build and post-run.
  - `HOST-T` anchor split & cold dual-oracle exact certification (`O-T-2027-01-01-08` + `O-L-2027-01-01-04`, registered tolerance: `0` missing/uncertified roots, `0` dual-oracle conflicts, `0` incomplete legal-child roots, `0` role violations):
    - **`RES_SP05_PILOT` deterministic split (`split-pilot-host-t`):** `500/500` families partitioned via sorted canonical `BoardKey` + `PCG64(seed=60607)` -> **`200` `DEV_ROT_1` / `200` `DEV_ROT_2` / `100` `TEACH_QUAL_POOL`**, **`0` pairwise overlaps**, `CombinedSplitSha256 = 3BC7438160237E0D71F0BDFE95F1A1C35134A4D7870C144B5F93B1974C520821`.
    - **`DEV_FIXED` cold dual-oracle certification (`certify-host-t`, `8w × 1t`, `321/321` chunks):** **`1,000/1,000` roots** (`200` distinct `VAL_DEV_EXACT` families; `200` each at `D39/40/41/42/43`), **`10,242/10,242` full legal children**, **`EG8 8.0.0 == Edax 4.7 == stored val_dev_exact_1000.sib` on `10,242/10,242` (`0` conflicts, `0` uncertified roots, `0` incomplete legal roots, `0` role violations, `0` retries)**, `20,484` oracle attempts (`10,242` EG8 + `10,242` Edax), `1,618.804 s` wall (`0.449668` host-h), `12,427.272 s` CPU (`3.452020` core-h, `7.68×` parallel scaling).
    - **`DEV_ROT_0` deterministic construction & cold dual-oracle certification (`build-rot0-host-t`, `VAL_DEV_PLAY`, `PCG64(60607)`):** **`600/600` roots** (`200` distinct `VAL_DEV_PLAY` families × `3` roots/family at `D39/41/43` = `200/200/200`), **`6,161/6,161` full legal children**, **`EG8 8.0.0 == Edax 4.7` on `6,161/6,161` (`0` conflicts, `0` uncertified roots, `0` incomplete legal roots, `0` role violations)** across `193/193` chunks (`121` resumed from Pass 1 + `72` executed in Pass 2 with `0` retries).
- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - Modified source files (`O-S-2027-01-01-23` ONLY):
    - [Ctl05Anchors.cs](../Stello.Net/tools/Stello.Trainer/Ctl05Anchors.cs) (`110,249 B`, SHA-256 `926F6D80332F4809FDE8B4A21E37EB05D682654ED256E3EAA51131356174BC4E`)
    - [Ctl05SupportToolsTests.cs](../Stello.Net/Egaroucid.Engine.Tests/Ctl05SupportToolsTests.cs) (`27,995 B`, SHA-256 `CED2C86AC932C5D4D1711599528B51C317D0D37D13E410B5BA736A7F87DBAB05`)
    - Rebuilt `Stello.Trainer.dll` (`1,874,432 B`, SHA-256 `DE4AD12735A1F69AB3CFC0E691CDEFA043DB8F8B1C4691C653229BF735047F22`), `Stello.Trainer.exe` (`162,816 B`, SHA-256 `E5A7588FD33C829286B4AE89EC7D188EA5AE81BCA09ABA665AFB1CEE44C924A3`).
  - Blind-safe local artifacts under git-ignored `scratch/ctl05-support/CTL05-ANCHORS-20270101-01/` (`421,551 B` = `0.402 MiB` = `0.000393 GiB` total; blind-safety scan `0` path hits / `0` raw board hits across all JSON files):
    - `manifest.json` (`18,065 B`, SHA-256 `D4F4701D6249E1879F1443BDFC34C07C1DC0BA877613D5CEC77BFD4554270D68`)
    - `res_sp05_pilot_split.json` (`722 B`, SHA-256 `2D35179E47EFA1FA49FA9D20D01F82FACAFCB9740B3AF3256EB2400E33C4B131`; `DEV_ROT_1` `75B46546...`, `DEV_ROT_2` `4FED2C8E...`, `TEACH_QUAL_POOL` `F148E96F...`, combined `3BC74381...`)
    - `dev_fixed_cert.json` (`1,362 B`, SHA-256 `4648C06D152370FEFEB85C9F2151D2E3B606D63472B71C4E50EFECC100343908`; `CertContentSha256 = CE803C4486E8D891EF9F9C1266531452C777CE22F0BEE878B89DC2FBE0C010FE`; binds read-only `val_dev_exact_1000.sib` `1CA86F54...` + `val_dev_exact_1000_families.tsv` `F6A5B70B...`)
    - `dev_rot_0_600.sib` (`150,264 B`, SHA-256 `91E019263BC76DAEB99C9701EDE9A6C9109F8709004F1C86B5FADA7D359EB781`)
    - `dev_rot_0_600_families.tsv` (`33,533 B`, SHA-256 `8E10F0E006B68FAE115F2FD71491E99B6D1D10859D863B68B73A4F084D1CC343`)
    - `dev_rot_0_cert.json` (`1,316 B`, SHA-256 `79687B7A5FDD9B67811767A122FC55DEEA834989811DEB850C3C78914458277E`; `CertContentSha256 = 2E790934B7361E4635818375DB98DF7B604698DF3161216817A2B2222544ADEC`)
    - Rehearsal/checkpoint logs: `ctl05_anchors_synthetic.json` (`4,323 B`, `F3493452...`), `ctl05_support_tools_tests.trx` (`13,430 B`, `77B5426F...`), `dev_fixed_cert.ckpt.json` (`122,369 B`, `B8F967FB...`), `dev_rot_0_cert.ckpt.json` (`76,167 B`, `A7937254...`).
  - Explicit absences / not run (by bounded scope): `CTL-05 / support` Part 2B live exposure capture & `ctl05-support-join --mode host-t`, `CTL-05 / quote`, `Quote(0)`, acquisitions, fitting/training, calibration, match scoring, commits/pushes. Zero `Training data/` modifications, zero protected reserve/`MPC_*_CONFIRM`/`TEST_SEALED` accesses, zero invalidations to prior sealed artifacts.
- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - `O-L-2027-01-01-04` Part 2A ceilings vs conservative inclusive debits (charging 100% of `DEV_ROT_0` aborted Pass 1 wall, CPU core-time upper bound `8w × 1,188 s`, and aborted/in-flight attempts `<= 544`):
    - Host-h: ceiling `1.500000` (`90 min`), used **`1.108405`** (`3,990.258 s` = `66.50 min`: `DEV_FIXED` `1,618.804 s` + `DEV_ROT_0` Pass 1 `1,188.000 s` + Pass 2 `1,183.454 s`), grant headroom remaining `0.391595` host-h.
    - CPU core-h: ceiling `12.000000`, used **`7.686295`** (`27,670.663 s`: `DEV_FIXED` `12,427.272 s` + `DEV_ROT_0` Pass 1 conservative upper bound `9,504.000 s` [completed `8,123.320 s` + aborted/drained upper bound `1,380.680 s`] + Pass 2 measured `5,739.391 s`), grant headroom remaining `4.313705` core-h.
    - Oracle attempts: ceiling `45,000`, used **`33,350`** (`20,484` `DEV_FIXED` + `12,322` `DEV_ROT_0` clean certified + `544` conservative aborted Pass 1 upper bound), grant headroom remaining `11,650`.
    - Local scratch: ceiling `128.0 MiB`, used **`0.402 MiB`** (`421,551 B` = `0.000393 GiB`), grant headroom remaining `127.598 MiB`.
  - Global `L07-CAP` (`LEDGER-L07-20270101-01`):
    - Before Part 2A: `119.974342` host-h, `959.942595` CPU core-h, `60.0` GPU-h, `31.998810 GiB` scratch, `100,000` trajectory games, `1,996,958` label attempts, `50,000` parent attempts.
    - Debit Part 2A (`O-L-2027-01-01-04`): `1.108405` host-h, `7.686295` CPU core-h, `0.0` GPU-h, `0.000393 GiB` scratch, `0` trajectory games, `33,350` label attempts, `0` parent attempts.
    - **Remaining after Part 2A:** **`118.865937` host-h, `952.256300` CPU core-h, `60.0` GPU-h, `31.998417 GiB` scratch, `100,000` trajectory games, `1,963,608` label attempts, `50,000` parent attempts.**
  - Global slots before/after: `2` acquisitions / `1` proposed teacher switch / `1` distinguishing check (`EV-05`, explicitly bypassed at `@0`) / `1` early contrast (`CTL-06`) / `1` dependent contrast (`INT-04`) / `1` native confirmation look (`INT-07`) — all unused. Protected inventory untouched (`21,250` reserve families + `86` `MPC_*_CONFIRM` + `1,417` `TEST_SEALED`, `0` debited, `0` accessed).
  - Last good tuple: unchanged (`REF-20270101-01` `66D72CBA...` + `BASE-20270101-01` `4A1A4460...` + `INV-20270101-01` `F2B1D84A...` + `STREAM-20270101-01` `23A19D33...`) + final pre-results `@0` lock (`CTL05-SUPPORT-TOOLS-20270101-01` `9572DFD5...`) + sealed Part 2A anchors (`CTL05-ANCHORS-20270101-01` `D4F4701D...`).
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`CTL-05 / support` Part 2A of 2 (`CTL05-ANCHORS-20270101-01`) COMPLETE — `RES_SP05_PILOT` 500-FAMILY SPLIT SEALED AND `DEV_FIXED` (`1,000` ROOTS / `10,242` CHILDREN) + `DEV_ROT_0` (`600` ROOTS / `6,161` CHILDREN) 100% COLD DUAL-ORACLE EXACT CERTIFIED (`0` CONFLICTS, `0` MISSING ROOTS)** (`CTL-05` partial — `support` Part 2B exposure capture & support-join and `CTL-05 / quote` remain pending; `Quote(0)` NOT issued).
  - Next missing checkpoint: **`CTL-05`, checkpoint `support` — Part 2B of 2 (HOST-T live exposure capture & `ctl05-support-join --mode host-t`)** in a fresh chat: execute `ctl05_exposure_capture.exe` on `BASE` + exposed live-clock workloads (`500 ms/move 1t`, `15 s/game 1t`, guards) and run `ctl05-support-join --mode host-t` binding `STREAM-20270101-01`, signed `round0_lock_final.json`, and newly certified `DEV_FIXED` (`CE803C44...`) + `DEV_ROT_0` (`2E790934...`) — followed by `CTL-05 / quote` to issue `Quote(0)`.
  - Owner stop: requires separate owner request and finite `O-T` + `O-L` authorization before starting `CTL-05 / support` Part 2B on `HOST-T`. Stopped at the `CTL-05 / support` Part 2A handoff.


## CTL-05 / support — Part 2B of 2 (`CTL05-SUPPORT-HOSTT-20270101-01`) — HOST-T Live Exposure Capture & Full Support-Join Audit — 2027-01-02 — HOST-T

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `CTL-05@0` (Support and cost) / checkpoint `support` — **Part 2B of 2 (HOST-T live exposure capture across `BASE` public controls + exposed `VAL_DEV_PLAY` live-clock workloads and full read-only `ctl05-support-join --mode host-t` joining `STREAM-20270101-01` cleaned `TRAIN_CORE` + both certified exact anchors `DEV_FIXED` & `DEV_ROT_0` ONLY)** / `CTL05-SUPPORT-HOSTT-20270101-01`. `CTL-05 / quote`, `Quote(0)`, acquisitions, model fitting, calibration, and match scoring were **NOT run**.
  - Finite work keys (`support` Part 2B): `prereq-reverify`, `harden-host-t-support-join-and-tests`, `capture-validate-base-public-controls`, `capture-validate-live-clock-exposures`, `run-host-t-support-join-and-anchor-audit`, `ledger-debit-tlock-recheck-manifest-handoff`.
  - Parent entries & sealed prerequisites (all re-verified pre-work on disk, 100% byte & SHA-256 match):
    - Pre-append `Plans/stello-8-development-findings.md`: `451,517 B`, SHA-256 `9FC1356D91E2B1980E245A3FCD93A35C0EA60078AE2DEEEE217DC4BA0652407A`
    - Prior `CTL-05 / support` Part 1 (`CTL05-SUPPORT-TOOLS-20270101-01`):
      - `scratch/ctl05-support/CTL05-SUPPORT-TOOLS-20270101-01/manifest.json` (`12,377 B`, SHA-256 `9572DFD5116F67CF73BCEAA0721F262915E3138B590F77851205E18FB194CCB5`)
      - `scratch/ctl05-support/CTL05-SUPPORT-TOOLS-20270101-01/round0_lock_final.json` (`7,142 B`, SHA-256 `675D15E6586A4FFB2EF5BC4655021A2B9E1BF2F91D8680A0426EA7D12CF972F6`)
      - `scratch/ctl05-support/CTL05-SUPPORT-TOOLS-20270101-01/round0_lock_final_addendum.md` (`11,138 B`, SHA-256 `105FB83BC64E6826E29DB87F3EFCC1BA010E2800DEC060BECF0B9AF522E12CE6`)
      - `Stello.Cpp/out/ctl05-support/CTL05-SUPPORT-TOOLS-20270101-01/ctl05_exposure_capture.exe` (`10,364,416 B`, SHA-256 `439B61CB56AF4002908F5AFAC53AF83BDF2B883B88A3E1CBAF0B6840D5D01B0C`)
    - Prior `CTL-05 / support` Part 2A (`CTL05-ANCHORS-20270101-01`):
      - `scratch/ctl05-support/CTL05-ANCHORS-20270101-01/manifest.json` (`18,065 B`, SHA-256 `D4F4701D6249E1879F1443BDFC34C07C1DC0BA877613D5CEC77BFD4554270D68`)
      - `scratch/ctl05-support/CTL05-ANCHORS-20270101-01/res_sp05_pilot_split.json` (`722 B`, SHA-256 `2D35179E47EFA1FA49FA9D20D01F82FACAFCB9740B3AF3256EB2400E33C4B131`)
      - `scratch/ctl05-support/CTL05-ANCHORS-20270101-01/dev_fixed_cert.json` (`1,362 B`, SHA-256 `4648C06D152370FEFEB85C9F2151D2E3B606D63472B71C4E50EFECC100343908`; `CertContentSha256 = CE803C4486E8D891EF9F9C1266531452C777CE22F0BEE878B89DC2FBE0C010FE`)
      - `scratch/ctl05-support/CTL05-ANCHORS-20270101-01/dev_rot_0_600.sib` (`150,264 B`, SHA-256 `91E019263BC76DAEB99C9701EDE9A6C9109F8709004F1C86B5FADA7D359EB781`)
      - `scratch/ctl05-support/CTL05-ANCHORS-20270101-01/dev_rot_0_600_families.tsv` (`33,533 B`, SHA-256 `8E10F0E006B68FAE115F2FD71491E99B6D1D10859D863B68B73A4F084D1CC343`)
      - `scratch/ctl05-support/CTL05-ANCHORS-20270101-01/dev_rot_0_cert.json` (`1,316 B`, SHA-256 `79687B7A5FDD9B67811767A122FC55DEEA834989811DEB850C3C78914458277E`; `CertContentSha256 = 2E790934B7361E4635818375DB98DF7B604698DF3161216817A2B2222544ADEC`)
      - Pre-edit `Stello.Net/tools/Stello.Trainer/bin/Release/net10.0/Stello.Trainer.dll` (`1,874,432 B`, SHA-256 `DE4AD12735A1F69AB3CFC0E691CDEFA043DB8F8B1C4691C653229BF735047F22`)
    - Sealed `REF-20270101-01` (`15,670 B`, SHA-256 `66D72CBA9B4D8F07ECA6FD21AD5B84F6361176FFE341DAC824ACF6A3E22F9C57`; all `6/6` `REF` binaries re-verified bit-for-bit identical pre-run, post-build, and post-run: `bx_dll` `29031377...`, `clang-release` `29031377...`, `windows-ffi` `533BA83A...`, `wasm-st` `F1B0AB84...`, `wasm-mt` `1ED3AF54...`, incumbent `A` `6840E3C0...`).
    - Sealed `BASE-20270101-01` (`5,331 B`, SHA-256 `4A1A4460404DCB1DA7B44DE4663C077BA443579193E5726796CBA4AC34999389`).
    - Sealed `INV-20270101-01` (`5,747 B`, SHA-256 `F2B1D84AE5E886FAF1E539C70E73C3AB47712E443DF2DC8A2A8D37E1D4C51342`).
    - Sealed `STREAM-20270101-01` (`15,626 B`, SHA-256 `23A19D333246380E0965ECE65E338E0EB0E6B6F067F277C7296F50B7C1DD0E47`).
    - `T-LOCK` continuity (re-verified live both pre-run and post-run via `Stello.Trainer.exe blind-audit --checks lock`, exit `0`, `20/20`, `67,245` ply-8 D4 families, `14` panels, `22,150` starts, `0` role violations, `0` inter-panel family/board overlaps, `0` intervening writes to `Training data/`):
      - `manifests_sha256.txt`: `5B738F53DE6E2C5A18BD85747CC8BB92EDAC36CABB1A4F7B44122CAAE4276BB7`
      - `ply8_family_partition.tsv`: `0D98528939D2680CC5BEA937FF3220A91C1A4D77180171B79CB4BA907848A960`
      - `panels_manifest.json`: `8933470E788842C26476923324514576DBFF8FC169C158E0B5A7700F9A155958`
      - Unchanged latest-write timestamps post-run: `sp05-manifests` `2026-12-20T00:08:06.6667865Z`, `sp05-bin-v7` `2026-12-19T21:37:13.9768974Z`, `sp05-clean-r` `2026-12-20T03:36:24.4074291Z`, `sp05-s2-c1` `2026-12-20T12:15:16.6574417Z`, `sp05-s2-c2` `2026-12-20T21:58:09.1361171Z`, `Plans/benchmark-results` `2026-12-31T06:34:43.3418768Z`.
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Approvals: `START-2027-01-01-01` (carried forward); `O-S-2027-01-01-24` (scoped ONLY to upgrading [Ctl05SupportJoin.cs](../Stello.Net/tools/Stello.Trainer/Ctl05SupportJoin.cs) + synthetic unit test in [Ctl05SupportToolsTests.cs](../Stello.Net/Egaroucid.Engine.Tests/Ctl05SupportToolsTests.cs) for streaming per-D `F16SupportAccumulator`, full `new`/`self`/`sib` deep prefixes across `tier1`/`tier2`/`s2-c1`/`s2-c2`, sealed `BlindExclusionService` cross-role D4 scrub, exact whole-group unique-parent upgrades, and `;`-separated multi-anchor join; Release build `-warnaserror -p:StelloWasmThreads=required`, synthetic rehearsals + `Ctl05SupportToolsTests`, and `6/6` `REF` immutability check; zero `Stello.Cpp`/`Stello.Engine`/`Stello.Benchmark` edits); `O-T-2027-01-01-09` (read-only access ONLY to `sp05-manifests/{manifests_sha256.txt,ply8_family_partition.tsv,panels_manifest.json}`, already-exposed `VAL_DEV_EXACT` `val_dev_exact_1000.sib` + `val_dev_exact_1000_families.tsv`, already-exposed `VAL_DEV_PLAY` `val_dev_play_200.txt` [live-clock exposure starts only], and cleaned `STREAM-20270101-01` `TRAIN_CORE` + blind-exclusion sets via `BlindExclusionService` across `sp05-bin-v7` + `sp05-clean-r/{tier1_d14_20e,tier2_d16_21e}` + `sp05-s2-c1` + `sp05-s2-c2`; zero scoring/emission of protected reserves, `MPC_*_CONFIRM`, or `TEST_SEALED`, zero corpus writes); `O-L-2027-01-01-05` (bounded BASE + exposed `VAL_DEV_PLAY` live exposure capture and full HOST-T support-join + incumbent A anchor regret/precision audit under finite ceilings: `60 min` / `1.00` host-h, `8.0` CPU core-h, `0` oracle attempts, `256 MiB` local scratch; zero `Quote(0)`, acquisitions, fitting, calibration, match scoring, commits, or pushes).
  - Custodian non-use attestation: Owner attested zero intervening access, modification, or use of any protected panel, reserve, confirmation role, or `Training data/` stream since `CTL05-ANCHORS-20270101-01`.
  - Pin & host (`HOST-T`): Git `HEAD = bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`, submodule `GameShell = 788d2d395d8282ce0ead7dc52d936f468bbab4b3`; AMD Ryzen 7 7800X3D (`8C/16T` non-hybrid, `96 MiB` L3, `4201 MHz`, `31.14 GiB` RAM), Windows 11 Home `10.0.26300`, High Performance (`8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c`). One heavy workload at a time.
  - **Key evidence & counterevidence discovered:**
    1. *Evaluated-board exposure refutes the historical `81.9%` root-`D24..39` heuristic (confirming `E05-H/V`):* At actual evaluated nonterminal boards under real live clocks, **`72.35%–81.14%`** of pattern evaluations occur in **`D40..58` (`B5..B7`)** and only **`18.84%–27.59%`** in `D24..39` (`B3..B4`): `500 ms/move 1t` (`D24..39 = 27.59%`, `D40..58 = 72.35%`, `even = 54.72%`, `terminal = 47.51%` of `8.316B` total evals); `15 s/game 1t` (`22.27%` vs `77.70%`, `even = 56.58%`, `terminal = 56.06%` of `18.190B`); `500 ms/move 8t spread` (`18.86%` vs `81.12%`, `even = 55.31%`, `terminal = 55.19%` of `25.388B`); `2 s/move 1t` (`18.84%` vs `81.14%`, `even = 56.71%`, `terminal = 58.38%` of `13.576B`).
    2. *ZERO training data deficit across all mandatory bands, live clocks, BASE controls, and certified anchor roots:* All `5/5` mandatory bands `B3..B7` clear all 4 `OD-01` floors by `1.17x–36.0x`; all `8/8` exposure workloads pass active `10M/D` gates with **`0.000000%` zero `F16` row lookups** across every role, parity, band, and common root (`24,664` global zero-support `F16` rows have `0.0000%` live hit rate), **`<= 0.00324%` rare `F16` row lookups** (`< 5.0%` gate), and **`0.211%–0.289%` live induced-tree zero unordered pairs** (`0.024%–0.094%` on common roots; `< 5.0%` gate). Reconciling the `2M/D` CLI cap counterfactual (`170,495,827` unique boards displaced, `1,817` global `F16` rows displaced to zero/rare, `4,264–6,669` per mandatory band) shows `2M/D` more than doubles live zero-pair rates (`2.26x–2.32x`: `0.211% -> 0.476%` at `500 ms 1t`, `0.217% -> 0.503%` at `15 s/game 1t`, `0.628% -> 1.398%` on `ffo-40-59`), confirming uncapped `10M/D` (`OD-03`) eliminates `>55%` of live zero-pair exposure at zero label cost.
    3. ***CRITICAL COUNTEREVIDENCE ON ANCHOR PRECISION (`HOLD_UNDERPOWERED_OR_UNKNOWN` flagged for `CTL-05 / quote`):*** Although `1,600/1,600` certified anchor roots (`DEV_FIXED` `1,000` + `DEV_ROT_0` `600`) have **100% common `F16` support** (`0` zero, `0` rare), incumbent A's single-arm `R06-STAT` ply-8 family-clustered `h2` regret SE is **`0.1343` discs/root on `DEV_FIXED`** (`mean = 2.1200`, `95% CI = [1.868, 2.396]`, `99.167% CI = [1.788, 2.501]`, `severe >=8d = 9.80%`) and **`0.1239` discs/root on `DEV_ROT_0`** (`mean = 1.9539`, `95% CI = [1.715, 2.200]`, `99.167% CI = [1.635, 2.292]`, `severe >=8d = 8.17%`). Because `ctl05-support-join --mode host-t` only has single-arm `A` pre-fitting (`ModelB = null`), it compares `SE(h2_A) = 0.1343` against `OD-01`'s `0.015` paired-difference SE gate and rightly emits **`OverallVerdict = HOLD_UNDERPOWERED_OR_UNKNOWN`** (`PrecisionGatePassed = false`). Crucially, even once two models are paired on the same `1,000` roots (`200` families), achieving `SE(h2_A - h2_cand) <= 0.015` from `SE(h2_A) = 0.1343` requires inter-model family-mean correlation $\rho \ge 0.9938$; at realistic correlation $\rho = 0.85$–$0.95$, paired-diff `SE` would be `0.042`–`0.074` discs/root (`99.167%` CI half-width `0.11`–`0.20` discs/root vs `L07-DEV` `0.05` disc/root effect size). Per `OD-01` and `CTL-05`, **this is a precision/power flag, NEVER a training data deficit**, and must be explicitly addressed prospectively at `CTL-05 / quote` (do not revise thresholds post-outcomes without explicit owner approval).
- **Registered coverage, method, tolerances, failure rules / actual tests and denominators:**
  - Scoped tooling verification (`O-S-2027-01-01-24`, zero `Stello.Cpp`/`Stello.Engine`/`Stello.Benchmark` edits):
    - `dotnet build Stello.Net\Stello.Net.slnx -c Release -warnaserror -p:StelloWasmThreads=required` -> **`PASS` (`0` warnings, `0` errors, `5.71 s`)**.
    - `Stello.Trainer.exe ctl05-support-join --mode synthetic` -> **`12/12` PASS** (`6` positive, `6` negative, `0` missed defects, `1.37 s`, blind-safe verified).
    - `Stello.Trainer.exe ctl05-anchors --mode synthetic` -> **`10/10` PASS** (`3` positive, `7` negative, `0` missed defects, `0.13 s`, blind-safe verified).
    - `Ctl05SupportToolsTests` (`--no-build -c Release`) -> **`9/9` PASS** (`0` failed, `0` skipped, `2 s`), including new `StreamingHostTSupportJoin_FullPrefixesBlindExclusionsWholeGroupUpgradesAndMultiAnchor_ExactAndDeterministic` verifying `new`/`self`/`sib` ingestion, `BlindExclusionService` D4 scrub, midgame-sentinel quarantine, whole-group strict upgrades & ties, `10M` vs cap displacement, `1w` vs `2w` bit-identical streaming determinism, `common_roots` separation, `;`-separated multi-anchor joins, and fail-closed mismatch rejection.
  - Exposure capture (`ctl05_exposure_capture.exe`, incumbent A `6840E3C0...`, `hb19` `32 MiB`, `large_pages=true`, `book=off`, `ponder=off`, `reconcile_ok=true`, `k=256/stratum`, `seed=60607`, `8/8` passed `validate-exposure`):
    - Mandatory live-clock workloads (`val_dev_play_200.txt`, `20` reversed pairs = `40` games each): `live_500ms_1t` (`459.67 s`, `170` strata, `41,935` boards, `1,920` common roots, `4.365B` nonterm evals, `5/5` mandatory bands `B3..B7`); `live_15s_game_1t` (`973.84 s`, `174` strata, `43,027` boards, `1,920` common roots, `7.992B` nonterm evals, `5/5` mandatory bands).
    - Diagnostic guard live-clock workloads (`val_dev_play_200.txt`): `live_500ms_8t_spread` (`10` reversed pairs = `20` games, `214.36 s` wall / `1,435.42 s` CPU, `181` strata, `43,913` boards, `960` common roots, `11.376B` nonterm evals, `5/5` mandatory bands); `live_2000ms_1t` (`8` reversed pairs = `16` games, `695.12 s`, `177` strata, `43,074` boards, `768` common roots, `5.650B` nonterm evals, `5/5` mandatory bands).
    - `BASE` public controls (`cold=true`, `1t`, `cpu0`): `base_mid100_d12_1t` (`0.65 s`, `95` strata, `24,214` boards, `4.591M` nonterm evals); `base_deep24_d16_1t` (`0.87 s`, `77` strata, `19,283` boards, `8.209M` nonterm evals); `base_hold36_d16_1t` (`0.88 s`, `77` strata, `19,354` boards, `8.369M` nonterm evals); `base_ffo40_59_1t` (`201.62 s`, `106` strata, `23,705` boards, `569.531M` nonterm evals, `3.113B` terminal evals, `5/5` mandatory bands).
  - Full read-only `ctl05-support-join --mode host-t` (`825.17 s` wall / `3,213.66 s` CPU, `workers=4`, `5,933,117` distinct 120-pair query keys, `52/52` discs `D12..63` `AttestedBlindExclusionService` verified, combined digest `36E88573...`):
    - **Exact-integer 28/28 reconciliation vs sealed `STREAM-20270101-01`:** `276,341,778` active `10M` unique scalars (`259,602,475` bg + `12,778,513` deep `.lab` + `3,960,790` sib-as-scalar; `4,442,309` exact + `12,296,994` deep heuristic + `259,602,475` game-end), `105,845,951` `2M` cap counterfactual unique scalars (`170,495,827` displaced; `176,615,471` bg unique displaced), `404,865` append groups with pairs / `1,629` zero-pair, `402,860` unique parents (`3,634` duplicate occurrences: `2,398` strict whole-group upgrades, `1,236` ties retained prior, `0` dominated, `0` incomparable), `401,234` active unique `.sib` parents with pairs (`1,626` zero-pair, `18,136,553` reliable pairs, `1,794,732.1553` base pair mass), `25,259` quarantined sentinel `.lab` + `1,221` sentinel `.sib` + `367` ambiguous `.sib`, `2,524/0` bg + `2,092/0` lab + `1,335/7` sib direct/pass-cont excluded; **`0` role violations, `0` exact conflicts, `0` bad groups, `0` unaccounted rows**.
    - Mandatory bands `B3..B7` (`10M` active deep scalars / reliable `.sib` parents / `f_eff` / max share, all `PASS`): `B3 (D24..31)` `3,595,816` / `79,305` / `20,156.8` / `0.0517%`; `B4 (D32..39)` `3,567,880` / `79,151` / `19,617.0` / `0.0541%`; `B5 (D40..44)` `2,016,593` / `49,355` / `19,450.3` / `0.0545%`; `B6 (D45..52)` `2,415,583` / `79,170` / `19,393.2` / `0.0552%`; `B7 (D53..58)` `1,319,403` / `11,703` / `19,445.3` / `0.0556%`.
    - Live exposure joins (`D24..58`, active `10M` vs `2M` counterfactual): `live_500ms_1t` F16 zero `0.000% / 0.000%`, rare `0.00127% / 0.00271%`, pair zero `0.211% / 0.476%` (common roots `1,400`: `0.000%` zero, `0.000%` rare, `0.076% / 0.186%` pair zero); `live_15s_game_1t` F16 zero `0.000% / 0.000%`, rare `0.00180% / 0.00596%`, pair zero `0.217% / 0.503%` (common roots `1,400`: `0.000% / 0.000% / 0.062%`); `live_500ms_8t_spread` F16 zero `0.000%`, rare `0.00000088%`, pair zero `0.289% / 0.642%`; `live_2000ms_1t` F16 zero `0.000%`, rare `0.00324%`, pair zero `0.248% / 0.565%`; `BASE` controls all `0.000%` zero F16 and `0.019%–0.628%` zero pairs.
    - Certified exact anchor baselines (incumbent `A`, `R06-STAT` `PCG64` `seed=60607`, `100,000` draws, `m=6`):
      - `DEV_FIXED` (`1,000` roots, `200` families, `100%` common `F16` support): `h1 = 2.7210`, `h2 = 2.1200`, `h3 = 1.8883` discs/root, `>=4d = 26.30%`, `>=8d = 9.80%`, static child `MAE = 6.2512` / `bias = -4.4406`; per-D `h2`: `D39=1.810, D40=2.165, D41=1.865, D42=2.130, D43=2.630`; `even=2.1475, odd=2.1017`; single-arm `SE = 0.1343`, `95% CI = [1.868, 2.396]`, `99.167% CI = [1.788, 2.501]`, `LLFO = 2.1186` -> `HOLD_UNDERPOWERED`.
      - `DEV_ROT_0` (`600` roots, `200` families, `100%` common `F16` support): `h1 = 2.9433`, `h2 = 1.9539`, `h3 = 1.7710` discs/root, `>=4d = 25.00%`, `>=8d = 8.17%`, static child `MAE = 5.8343` / `bias = -3.1143`; per-D `h2`: `D39=2.0917, D41=1.7650, D43=2.0050` (`odd=1.9539`); single-arm `SE = 0.1239`, `95% CI = [1.715, 2.200]`, `99.167% CI = [1.635, 2.292]`, `LLFO = 1.9537` -> `HOLD_UNDERPOWERED`.
- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - Scoped updated files (`O-S-2027-01-01-24`):
    - [Ctl05SupportJoin.cs](../Stello.Net/tools/Stello.Trainer/Ctl05SupportJoin.cs) (`158,938 B`, SHA-256 `BC3A81FEC786D4D5480F043945EBF2B41441C998ED2D91EA6F7A6C8459E5F060`)
    - [Ctl05SupportToolsTests.cs](../Stello.Net/Egaroucid.Engine.Tests/Ctl05SupportToolsTests.cs) (`49,809 B`, SHA-256 `49428EF7CF8BDB4C1EA236396567577E22A2AA89F460444002F21A55A29A3A85`)
    - Updated Release binary: `Stello.Net/tools/Stello.Trainer/bin/Release/net10.0/Stello.Trainer.dll` (`1,928,704 B`, SHA-256 `42AEA4167F2195BEBCFF39204E9583471B1AA6A973F86A3B934FF9839FA532C1`) and `Stello.Trainer.exe` (`162,816 B`, SHA-256 `E5A7588FD33C829286B4AE89EC7D188EA5AE81BCA09ABA665AFB1CEE44C924A3`).
  - Sealed Part 2B blind-safe local outputs under `scratch/ctl05-support/CTL05-SUPPORT-HOSTT-20270101-01/`:
    - `manifest.json` (`29,344 B`, SHA-256 `16D2EE680C9CD29D0F681E657321A3D1789098683BA0BC4DA41CEADAE57E8446`)
    - `ctl05_support_join_host_t.json` (`31,174 B`, SHA-256 `074053C5786EEFB7C33F48DF4532EEA2A516AC427784406F413D3B19AD919116`)
    - Validated exposure JSONs (`exposures/*_exp.json`): `live_500ms_1t` (`1,995,993 B`, `730A63CA...`), `live_15s_game_1t` (`2,043,080 B`, `C030690E...`), `live_500ms_8t_spread` (`1,986,927 B`, `CCCD41A3...`), `live_2000ms_1t` (`1,926,738 B`, `60B1CF8C...`), `base_mid100_d12_1t` (`1,036,161 B`, `9468EDDB...`), `base_deep24_d16_1t` (`825,712 B`, `048CE7A7...`), `base_hold36_d16_1t` (`828,733 B`, `5960A49E...`), `base_ffo40_59_1t` (`1,016,429 B`, `5415BE1C...`), plus raw capture logs, timing logs, and synthetic rehearsal/TRX reports (see `manifest.json` for full 22-file SHA-256 inventory).
  - Explicit absences / not run (by bounded scope): `CTL-05 / quote`, `Quote(0)` issuance, acquisitions, model fitting/training, calibration, match scoring, commits, or pushes. Zero `Training data/` modifications, zero protected reserve/`MPC_*_CONFIRM`/`TEST_SEALED` scoring or emissions, zero invalidations to prior sealed artifacts.
- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - `O-L-2027-01-01-05` Part 2B ceilings vs exact measured debits:
    - Host-h: ceiling `1.000000` (`60 min`), used **`0.936718`** (`3,372.184 s` = `56.203 min`: `8` exposure captures `2,547.017 s` [`0.707505 h`] + `ctl05-support-join --mode host-t` `825.167 s` [`0.229213 h`]), grant headroom remaining `0.063282` host-h (`3.80 min`).
    - CPU core-h: ceiling `8.000000`, used **`1.930326`** (`6,949.172 s`: `8` exposure captures `3,735.516 s` [`1.037643 h`] + `ctl05-support-join --mode host-t` `3,213.656 s` [`0.892682 h`]), grant headroom remaining `6.069674` core-h.
    - Incremental label/oracle attempts: ceiling `0`, used **`0`**.
    - Local scratch: ceiling `256.0 MiB`, used **`12.180 MiB`** (`12,771,434 B` = `0.011894 GiB` incl. `manifest.json`), grant headroom remaining `243.820 MiB`.
  - Global `L07-CAP` (`LEDGER-L07-20270101-01`):
    - Before Part 2B: `118.865937` host-h, `952.256300` CPU core-h, `60.0` GPU-h, `31.998417 GiB` scratch, `100,000` trajectory games, `1,963,608` label attempts, `50,000` parent attempts.
    - Debit Part 2B (`O-L-2027-01-01-05`): `0.936718` host-h, `1.930326` CPU core-h, `0.0` GPU-h, `0.011894 GiB` scratch, `0` trajectory games, `0` label attempts, `0` parent attempts.
    - **Remaining after Part 2B:** **`117.929219` host-h, `950.325974` CPU core-h, `60.0` GPU-h, `31.986523 GiB` scratch, `100,000` trajectory games, `1,963,608` label attempts, `50,000` parent attempts.**
  - Global slots before/after: `2` acquisitions / `1` proposed teacher switch / `1` distinguishing check (`EV-05`, explicitly bypassed at `@0`) / `1` early contrast (`CTL-06`) / `1` dependent contrast (`INT-04`) / `1` native confirmation look (`INT-07`) — all unused. Protected inventory untouched (`21,250` reserve families + `86` `MPC_*_CONFIRM` + `1,417` `TEST_SEALED`, `0` debited, `0` scored/emitted).
  - Last good tuple: unchanged (`REF-20270101-01` `66D72CBA...` + `BASE-20270101-01` `4A1A4460...` + `INV-20270101-01` `F2B1D84A...` + `STREAM-20270101-01` `23A19D33...`) + final pre-results `@0` lock (`CTL05-SUPPORT-TOOLS-20270101-01` `9572DFD5...`) + sealed Part 2A anchors (`CTL05-ANCHORS-20270101-01` `D4F4701D...`) + sealed Part 2B support-join (`CTL05-SUPPORT-HOSTT-20270101-01` `16D2EE68...`).
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`CTL-05 / support` COMPLETE (Parts 1, 2A, and 2B reconciled) — ALL `OD-01` SUPPORT GATES PASSED (`5/5` MANDATORY BANDS, `8/8` EXPOSURE WORKLOADS WITH `0.000%` ZERO `F16` ROWS AND `0.21%–0.29%` ZERO PAIRS, `28/28` EXACT `STREAM-20270101-01` RECONCILIATION, `1,600/1,600` COMMON-SUPPORT ANCHOR ROOTS), WITH SINGLE-ARM `DEV_FIXED` `SE(h2_A) = 0.1343` FLAGGED `HOLD_UNDERPOWERED_OR_UNKNOWN` VS `0.015` PAIRED-DIFF CEILING FOR PROSPECTIVE RESOLUTION AT `CTL-05 / quote`** (`CTL-05` partial — `CTL-05 / quote` remains pending; `Quote(0)` NOT issued).
  - Next missing checkpoint: **`CTL-05`, checkpoint `quote`** in a fresh chat — reconcile the Part 1 + Part 2A + Part 2B support table, exposure/anchor digests, and the `DEV_FIXED` precision/power finding (either binding paired-difference `SE` check at first matched comparison or requesting prospective owner resolution on `OD-01`'s `0.015` SE floor / anchor sample size without altering thresholds post-outcomes), price the `Quote(0) = 0` additions `@0` comparison bill against remaining `LEDGER-L07-20270101-01` headroom, and seal `Quote(0)` for handoff to `CTL-06@0`.
  - Owner stop: requires separate owner request and `O-L` authorization before starting `CTL-05 / quote`. Stopped at the `CTL-05 / support` (Part 2B complete) handoff.


## CTL-05 / quote (`CTL05-QUOTE-20270101-01`) — `Quote(0)` Issued (`0` Additions) & `CTL-05` Exit — 2027-01-02 — HOST-T

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `CTL-05@0` (Support and cost) / checkpoint `quote` (3 of 3: `lock`, `support`, `quote` — **`CTL-05` EXITED**) / Run ID `CTL05-QUOTE-20270101-01` / Sealed Artifact ID **`QUOTE-0-20270101-01`**. (`CTL-06@0`, acquisitions, model fitting/training, calibration, match scoring, code/build edits, oracle calls, and corpus reads/writes were **NOT run**.)
  - Finite work keys (`quote`): `prereq-and-ref-reverify`, `reconcile-support-table`, `bind-od06-signed-b1-and-mde`, `price-at0-bill-and-headroom`, `seal-quote0-blind-safe-artifacts`, `findings-handoff-append`.
  - Parent entries & sealed prerequisites (35/35 checks re-verified pre-work on disk, 100% byte & SHA-256 match, zero corpus reads/writes):
    - Pre-append `Plans/stello-8-development-findings.md`: `474,266 B`, SHA-256 `030CD7BDC28206CA61F926F97296AEE6FDE135EA3DB4E20C8E0E098A2DC6F5BC`
    - Prior `CTL-05 / lock` (`CTL05-LOCK-20270101-01`): `scratch/ctl05-support/CTL05-LOCK-20270101-01/manifest.json` (`21,202 B`, `2DDBB4B4E5FEEDCC82B366E6EC2BEBA419F79F6E55C594A57ACDE1F7EC2A7BDC`), `round0_lock_spec.md` (`54,419 B`, `A750171C09E536CEBEB5DB1C25B3E46D320813BEDE7ADF72551D8D803ECAA169`)
    - Prior `CTL-05 / support` Part 1 (`CTL05-SUPPORT-TOOLS-20270101-01`): `manifest.json` (`12,377 B`, `9572DFD5116F67CF73BCEAA0721F262915E3138B590F77851205E18FB194CCB5`), immutable historical `round0_lock_final.json` (`7,142 B`, `675D15E6586A4FFB2EF5BC4655021A2B9E1BF2F91D8680A0426EA7D12CF972F6`), `round0_lock_final_addendum.md` (`11,138 B`, `105FB83BC64E6826E29DB87F3EFCC1BA010E2800DEC060BECF0B9AF522E12CE6`), `ctl05_exposure_capture.exe` (`10,364,416 B`, `439B61CB56AF4002908F5AFAC53AF83BDF2B883B88A3E1CBAF0B6840D5D01B0C`)
    - Prior `CTL-05 / support` Part 2A (`CTL05-ANCHORS-20270101-01`): `manifest.json` (`18,065 B`, `D4F4701D6249E1879F1443BDFC34C07C1DC0BA877613D5CEC77BFD4554270D68`), `res_sp05_pilot_split.json` (`722 B`, `2D35179E47EFA1FA49FA9D20D01F82FACAFCB9740B3AF3256EB2400E33C4B131`), `dev_fixed_cert.json` (`1,362 B`, `4648C06D152370FEFEB85C9F2151D2E3B606D63472B71C4E50EFECC100343908`; `CertContentSha256 = CE803C4486E8D891EF9F9C1266531452C777CE22F0BEE878B89DC2FBE0C010FE`), `dev_rot_0_cert.json` (`1,316 B`, `79687B7A5FDD9B67811767A122FC55DEEA834989811DEB850C3C78914458277E`; `CertContentSha256 = 2E790934B7361E4635818375DB98DF7B604698DF3161216817A2B2222544ADEC`), `dev_rot_0_600.sib` (`150,264 B`, `91E01926...`), `dev_rot_0_600_families.tsv` (`33,533 B`, `8E10F0E0...`)
    - Prior `CTL-05 / support` Part 2B (`CTL05-SUPPORT-HOSTT-20270101-01`): `manifest.json` (`29,344 B`, `16D2EE680C9CD29D0F681E657321A3D1789098683BA0BC4DA41CEADAE57E8446`), `ctl05_support_join_host_t.json` (`31,174 B`, `074053C5786EEFB7C33F48DF4532EEA2A516AC427784406F413D3B19AD919116`), `8/8` validated exposure JSONs (`live_500ms_1t` `730A63CA...`, `live_15s_game_1t` `C030690E...`, `live_500ms_8t_spread` `CCCD41A3...`, `live_2000ms_1t` `60B1CF8C...`, `base_mid100_d12_1t` `9468EDDB...`, `base_deep24_d16_1t` `048CE7A7...`, `base_hold36_d16_1t` `5960A49E...`, `base_ffo40_59_1t` `5415BE1C...`), `Stello.Trainer.dll` (`1,928,704 B`, `42AEA4167F2195BEBCFF39204E9583471B1AA6A973F86A3B934FF9839FA532C1`), `Stello.Trainer.exe` (`162,816 B`, `E5A7588F...`)
    - Sealed upstream controls: `REF-20270101-01` (`15,670 B`, `66D72CBA9B4D8F07ECA6FD21AD5B84F6361176FFE341DAC824ACF6A3E22F9C57`; `6/6` `REF` binaries immutable pre- and post-write: `bx_dll` `29031377...`, `clang-release` `29031377...`, `windows-ffi` `533BA83A...`, `wasm-st` `F1B0AB84...`, `wasm-mt` `1ED3AF54...`, Incumbent `A` `6840E3C0...`), `BASE-20270101-01` (`5,331 B`, `4A1A4460404DCB1DA7B44DE4663C077BA443579193E5726796CBA4AC34999389`), `INV-20270101-01` (`5,747 B`, `F2B1D84AE5E886FAF1E539C70E73C3AB47712E443DF2DC8A2A8D37E1D4C51342`), `STREAM-20270101-01` (`15,626 B`, `23A19D333246380E0965ECE65E338E0EB0E6B6F067F277C7296F50B7C1DD0E47`).
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Approvals: `START-2027-01-01-01` (carried forward); **`O-L-2027-01-01-06`** (authorizes ONLY read-only verification of sealed prerequisite digests, synthesis of the reconciled `CTL-05 / support` table, binding of the signed pre-outcomes **`OD-06` [`SIGNED B1`]** precision-gate amendment inside `CTL05-QUOTE-20270101-01/quote0.json` without modifying prior sealed artifacts, pricing of the complete all-in `@0` comparison bill and headroom against `LEDGER-L07-20270101-01`, sealing `Quote(0)` + `CTL-05` exit manifest under git-ignored `scratch/ctl05-support/CTL05-QUOTE-20270101-01/`, and appending ONLY this handoff entry to `Plans/stello-8-development-findings.md`; **`0` `L07-CAP` debit**, `0` corpus reads/writes, `0` code/build edits, `0` oracle/acquisition/fitting/calibration/match runs, `0` commits/pushes).
  - Custodian non-use attestation: Owner attests zero intervening access, modification, or use of any protected panel, reserve, confirmation role, or corpus stream since `CTL05-SUPPORT-HOSTT-20270101-01`.
  - Pin & host (`HOST-T` = `HOST-S`): Git `HEAD = bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`, submodule `external/GameShell = 788d2d395d8282ce0ead7dc52d936f468bbab4b3`; AMD Ryzen 7 7800X3D `8C/16T` non-hybrid (`96 MiB` L3), `31.14 GiB` RAM, RTX 4080 `16 GiB` VRAM, Windows 11 Home `10.0.26300`, High Performance.
  - **Signed prospective pre-outcomes precision-gate resolution (`OD-06` — `SIGNED B1`, `O-L-2027-01-01-06`):**
    1. Preserves `scratch/ctl05-support/CTL05-SUPPORT-TOOLS-20270101-01/round0_lock_final.json` (`7,142 B`, `675D15E6...`) **immutable** as historical record; binds the amended precision gate verbatim inside `CTL05-QUOTE-20270101-01/quote0.json` before any `@0` arm has been fitted or scored.
    2. Replaces `OD-01` item 4's `0.015` hard SE veto (which required equal-variance inter-model family correlation $\rho \ge 0.9938$ from measured single-arm `DEV_FIXED` `SE(h2_A) = 0.134316`) with a **paired-difference precision ceiling of `SE_paired <= 0.060` discs/root on `DEV_FIXED`**, evaluated **strictly on paired arm contrasts `C1..C6` at `EV-02..EV-06`**, NOT single-arm `A` (if observed `SE_paired > 0.060`, verdict is **`HOLD_UNDERPOWERED`**, never a training data deficit).
    3. Transparently documents `DEV_FIXED`'s resulting paired MDE and power across $\rho \in [0.50, 0.98]$ (equal-variance `SE_paired(rho) = 0.134316 * sqrt(2*(1-rho))`, `m=6` `99.167%` CI `z = 2.6383`; clears `<= 0.060` at $\rho \ge 0.900226$):
       - $\rho = 0.50..0.9000$: `SE_paired = 0.1343..0.0601` -> `HOLD_UNDERPOWERED`;
       - $\rho = 0.900226$ (threshold): `SE_paired = 0.0600`, `99.167%` HW `0.1583`, `MDE(50%/80%/90%) = 0.1583 / 0.2088 / 0.2352`, power at $\Delta = 0.05/0.10/0.15/0.20$ = `3.5% / 16.6% / 44.5% / 75.6%`;
       - $\rho = 0.92$: `SE_paired = 0.0537`, HW `0.1417`, `MDE(80%/90%) = 0.1870 / 0.2106`, power `4.4% / 21.9% / 56.1% / 86.1%`;
       - $\rho = 0.95$: `SE_paired = 0.0425`, HW `0.1121`, `MDE(80%/90%) = 0.1478 / 0.1665`, power `7.2% / 38.8% / 81.4% / 98.1%` (`DEV_ROT_0` `P(g_rot > 0 | 0.10) = 99.5%`);
       - $\rho = 0.97$: `SE_paired = 0.0329`, HW `0.0868`, `MDE(80%/90%) = 0.1145 / 0.1290`, power `13.2% / 65.6% / 97.3% / 100.0%`;
       - $\rho = 0.98$: `SE_paired = 0.0269`, HW `0.0709`, `MDE(80%/90%) = 0.0935 / 0.1053`, power `21.9% / 86.1% / 99.8% / 100.0%`.
       - *Counterevidence / caveat documented explicitly:* `DEV_FIXED` (`200` families / `1,000` roots) under `m=6` (`99.167%` CI) is well-powered for moderate-to-large interaction gains (`~0.10–0.20` discs/root at $\rho \in [0.92, 0.98]$), while small true gains near the `0.05` hurdle have low power (`3.5%–21.9%`) and may properly terminate as `INCONCLUSIVE` / `HOLD_UNDERPOWERED` rather than risk false promotion.
    4. Keeps ALL `L07-DEV` gates **100% UNCHANGED**: `g >= 0.05` discs/root, `m = 6` adjusted `99.167%` central percentile CI lower bound `> 0` (`PCG64` `seed = 60607`, `100,000` draws), both paired seeds positive (`SEED_A = 0x57E1102027000001`, `SEED_B = 0x57E1102027000002`), leave-largest-family-out positive, `DEV_ROT_0` corroboration (`OD-02`: `g_rot > 0` both seeds, `LLFO > 0`, upper harms passed), upper harm caps (`<= +1.0 pp` `>=8`-disc misses, `<= +0.05` discs/root on every named stratum `D39..43` & `odd/even`), strict parsimony precedence **`L0 -> L+ -> F16 K8 -> W32`**, `0` missing/uncertified roots on `DEV_FIXED`/`DEV_ROT_0` (adversarial bounds elsewhere).
    5. Authorizes sealing **`Quote(0) = 0` additions** cleanly for handoff to `CTL-06@0`.
- **Reconciled `CTL-05 / support` Table & `Quote(0)` Specification (`QUOTE-0-20270101-01`):**
  - **28/28 Exact `STREAM-20270101-01` Reconciliation:** `276,341,778` active `10M/D` unique scalars (`259,602,475` bg + `12,778,513` deep `.lab` + `3,960,790` sib-as-scalar; `4,442,309` Exact / `12,296,994` Heur / `259,602,475` GameEnd) vs `105,845,951` `2M/D` cap counterfactual (`170,495,827` = `61.70%` unique scalars displaced; `176,615,471` = `65.20%` unique bg displaced); `401,234` active unique `.sib` parents with pairs (`1,626` zero-pair, `402,860` unique parents; `2,398` strict whole-group upgrades, `1,236` ties retaining prior, `0` dominated, `0` incomparable; `18,136,553` reliable pairs / `1,794,732.1553` base pair mass removing `0.83%` append-mode inflation); global `72,819`-row `F16`/`W32` (`26908F92...`): `24,664` zero / `1,339` rare / `46,816` common (`1,817` displaced at `2M/D`, `5,933,117` query pairs); **`0` role violations, `0` exact conflicts, `0` bad accepted groups, `0` unaccounted rows**, `52/52` discs blind-exclusion verified (`36E88573...`).
  - **5/5 Mandatory Bands `B3..B7` PASS All `OD-01` Floors** (`.sib` parents binned by parent `rootD = ChildDiscs - 1`, summing across `B1..B7` identically to `401,234`): `B3 (D24..31)` `3,595,816` deep / `79,305` parents / `20,156.8` `f_eff` / `0.0517%` max share; `B4 (D32..39)` `3,567,880` / `79,151` / `19,617.0` / `0.0541%`; `B5 (D40..44)` `2,016,593` / `49,355` / `19,450.3` / `0.0545%`; `B6 (D45..52)` `2,415,583` / `79,170` / `19,393.2` / `0.0552%`; `B7 (D53..58)` `1,319,403` / `11,703` (`1.17x` floor) / `19,445.3` / `0.0556%`.
  - **8/8 Validated Exposure Workloads PASS Active `10M/D` (`0` Uncovered Mass, `0.000%` Zero `F16` Rows Across Every Role/Parity/Band/Common-Root):**
    - Mandatory live clocks (`D24..58`): `live_500ms_1t` (`4.365B` nonterm, `27.59%` `D24..39` / **`72.35%`** `D40..58`; induced `10M/D`: `0.000%` zero F16, `0.00127%` rare F16, `0.2106%` pair zero vs `2M/D` `0.4756%` = **`2.26x`**; `1,400` common roots `0.0762%` vs `0.1857%` = `2.44x`); `live_15s_game_1t` (`7.992B` nonterm, `22.27%` / **`77.70%`**; induced `10M/D`: `0.000%` / `0.00180%` / `0.2174%` vs `2M/D` `0.5034%` = **`2.32x`**; `1,400` common roots `0.0619%` vs `0.1899%` = `3.07x`).
    - Diagnostic live guard clocks: `live_500ms_8t_spread` (`11.376B`, `18.86%` / **`81.12%`**, `0.00000088%` rare F16, `0.2886%` vs `0.6423%` = `2.23x`); `live_2000ms_1t` (`5.650B`, `18.84%` / **`81.14%`**, `0.00324%` rare F16, `0.2476%` vs `0.5651%` = `2.28x`). Live `72.35%–81.14%` nonterminal exposure in `D40..58` directly refutes the historical `81.9%` root-`D24..39` ratio (`E05-H/V`), and `10M/D` cuts live zero-pair rates by `>55%` vs `2M/D` at zero label cost.
    - `BASE` public controls (`4/4` PASS): `base_mid100_d12_1t` (`0.0333%` vs `0.0909%`, `2.73x`), `base_deep24_d16_1t` (`0.0187%` vs `0.0571%`, `3.05x`), `base_hold36_d16_1t` (`0.0313%` vs `0.0899%`, `2.87x`), `base_ffo40_59_1t` (`0.6276%` vs `1.3982%`, `2.23x`).
  - **Certified Anchor Baselines (`1,600/1,600` Common `F16` Support, `0` Conflicts):** `DEV_FIXED` (`1,000` roots, `200` `VAL_DEV_EXACT` fam, `CE803C44...`): `h1/h2/h3(A) = 2.7210 / 2.1200 / 1.8883`, `>=8d = 9.80%`, `SE(A) = 0.1343`, `99.167% CI = [1.788, 2.501]`, `LLFO = 2.1186`; `DEV_ROT_0` (`600` roots, `200` `VAL_DEV_PLAY` fam, `2E790934...`): `h1/h2/h3(A) = 2.9433 / 1.9539 / 1.7710`, `>=8d = 8.17%`, `SE(A) = 0.1239`, `99.167% CI = [1.635, 2.292]`, `LLFO = 1.9537`.
  - **Sealed `Quote(0)` Decision, Attested Tuple, Bypass Premises & Learning Sheet:**
    - **Additions Quoted:** **`0`** (`0` scalar jobs, `0` parent jobs, `0` trajectory games, `0` label attempts, `0` acquisition slots spent; `2/2` global acquisition slots preserved unused; no-addition control = `D_0`; previous teacher = historical 13-hash core lineage; fallback = retain `A` + `REF`/`BASE`/`INV`/`STREAM`).
    - **Attested Core `D_0`:** `STREAM-20270101-01` active `10M/D`, `sib-as-scalar ON`, whole-group unique `.sib` parents (`scalar SHA = 77BF364D...`, `sib SHA = A091A0FC...`, `master SHA = F372E399...`, `--preserve-ref-mass off`, `VAL_EARLY_STOP` deep `60B86037...` / bg `2CAC3338...`).
    - **Baseline `S_0` & Future-Only `P_0`/`T_0`:** `S_0 = REF-20270101-01` (`B-X` `29031377...`) + `BASE-20270101-01` (`4A1A4460...`); `A`-based `P_0`/`T_0` pinned for future new work only (`0` new jobs at `@0`).
    - **`CTL-06@0` Bypass Premise:** `0` mandatory pre-`@0` generation hours -> `0` missed critical-path hours (`X_j = 0`) -> `CTL-06@0` eligible for zero-cost bypass on unchanged `S_0`, preserving `1/1` global early-contrast slot unused (NOT executed here).
    - **`EV-05@0` Bypass:** Locked explicit `BYPASS` per `OD-04`, preserving `1/1` global distinguishing-check slot unused.
    - **Bound Learning & Contrast Sheet (`OD-01`..`OD-06`):** `m = 6` (`C1: F16 vs L0`, `C2: F16 vs L+`, `C3: W32 vs L0`, `C4: W32 vs L+`, `C5: W32 vs F16`, `C6: EV-05 [bypassed]`), `SEED_A = 0x57E1102027000001` / `SEED_B = 0x57E1102027000002`, fresh explicit `L0` recipe (`stello16`+1D/2D mob, `60` stages, `u=16`, `--smooth 0`, `--dedup best`, `bg=1, tier1=4, tier2=4, s2-c1=8, s2-c2=8`, `exact=8, close=0.5, pair=1, gap=1, focus=1 parent`, `clip=64`, `coord-round=off`, `VAL_EARLY_STOP` only), `F16 K8` (`I04-F`, `i8 Q=128`, `u=16`, `roundAway`, signed `i64` oracle, `582,552 B`) & `W32` (`i8` D4-tied emb sum -> clip -> mul halves -> `16 -> 1` shared head, widened per-layer oracle scales frozen before `EV-04`, `2,330,208 B`), strict parsimony `L0 -> L+ -> F16 K8 -> W32`, and `OD-06` (`SIGNED B1`) `SE_paired <= 0.060` ceiling.
- **Complete All-In `@0` Comparison Bill & `LEDGER-L07-20270101-01` Headroom (`7/7` Limits Worst-Case Affordable):**

| `L07-CAP` Limit | Remaining Entering `@0` | `@0` Expected (`%`) | Headroom After Exp | `@0` Worst-Case (`%`) | Headroom After WC | Affordable? |
|---|---:|---:|---:|---:|---:|---|
| Learning host-hours | `117.929219` | `26.00` (`22.05%`) | `91.929219` | `58.00` (`49.18%`) | `59.929219` | **YES** |
| CPU core-hours | `950.325974` | `138.50` (`14.57%`) | `811.825974` | `353.00` (`37.15%`) | `597.325974` | **YES** |
| GPU-hours | `60.000000` | `16.50` (`27.50%`) | `43.500000` | `39.00` (`65.00%`) | `21.000000` | **YES** |
| Additional scratch (`GiB`) | `31.986523` | `7.50` (`23.45%`) | `24.486523` | `23.50` (`73.47%`) | `8.486523` | **YES** |
| Trajectory games | `100,000` | `0` (`0.00%`) | `100,000` | `0` (`0.00%`) | `100,000` | **YES** |
| Incremental label attempts | `1,963,608` | `0` (`0.00%`) | `1,963,608` | `2,000` (`0.10%`) | `1,961,608` | **YES** |
| Parent attempts | `50,000` | `0` (`0.00%`) | `50,000` | `0` (`0.00%`) | `50,000` | **YES** |

  - Breakdown (`Exp / WC` host-h | GPU-h | scratch GiB): `CTL-06@0` bypass (`0/0 | 0/0 | 0/0`), `EV-01@0` (`0.5/1.5 | 0/0 | 1.0/8.0`), `EV-02@0` `L0`+`L+` × 2 seeds (`8.5/16.0 | 2.0/4.0 | 2.5/5.0`), `EV-03@0` `F16 K8` × 2 seeds (`6.0/14.0 | 5.5/13.0 | 1.5/3.5`), `EV-04@0` `W32` × 2 seeds (`9.0/20.0 | 8.5/19.0 | 2.0/4.5`), `EV-05@0` bypass (`0/0 | 0/0 | 0/0`), `EV-06@0`+`EV-08` (`0.5/1.5 | 0/0 | 0.1/0.5`), controls/audits/retries/rollback contingency (`1.5/5.0 | 0.5/3.0 | 0.4/2.0`, plus `2,000` WC audit label attempts). Tightest worst-case limits: `scratch_gib` (`73.47%`) and `gpu_hours` (`65.00%`).
  - **Separate Non-Learning `O-S` Prerequisites (Outside `L07-CAP`, `0` Learning Debit):** (1) `OS-PRE-1`: isolated GPU PyTorch/CUDA venv on `HOST-T` (RTX 4080 `SM 8.9`, `16 GiB` VRAM, driver `621.40`, wheel-compatible Python `3.12`/`3.13`, `0.5–1.5 h`, `5–8 GiB` system disk outside learning scratch) before `EV-03`/`EV-04`; (2) `OS-PRE-2`: scoped `EV-01`/`EV-02` restricted training exporter, exact consumption replay, deterministic optimizer restart harness, frozen `L0_raw` & `L+` driver (`2–4 h`) before `EV-02@0`; (3) `OS-PRE-3`: scoped `EV-03` `F16 K8` & `EV-04` `W32` offline fitters/exporters/widened integer oracles + `EV-06` paired `R06-STAT` / `OD-06` judge (`5–10 h` across per-unit `O-S` stops); (4) `Track-2` match harness remains deferred until `INT-05`/`INT-06`.
- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - Sealed blind-safe `Quote(0)` & `CTL-05` Exit Artifacts under git-ignored `scratch/ctl05-support/CTL05-QUOTE-20270101-01/` (`134,164 B` = `0.127949 MiB <= 1.0 MiB` cap; blind-safety scan **`0` forbidden path/protected-panel hits** across all 3 files):
    - `quote0.json` (`91,663 B`, SHA-256 `6CB783C2E9735D71E2EE4A7CE7E5B66278F6491ACAE79200E6AA1E1F42768279`)
    - `quote0_summary.md` (`25,980 B`, SHA-256 `FC1B782CF608FD5BEA342D042B18ED5AF44DF84F396AAD5FBE4636D515C8D2B4`)
    - `manifest.json` (`16,521 B`, SHA-256 `65648470C13359E9417B5704BEF41385E93CED7D1DC000AE01B56C4C144A76C9`)
  - Explicit unknowns recorded in `quote0.json`: (1) realized paired-difference $\rho$ & `SE_paired` vs `0.060` across `C1..C6` prior to fitting; (2) realized HOST-T GPU/CPU fit durations; (3) exact `W32` per-layer integer scales (frozen prospectively in `EV-04 / contract`); (4) runtime search latency/traffic/selective-risk (`INT-01..INT-05`); (5) early-stage `D24/32/38` decision gains (`val_dev_mid_600` non-binding diagnostic); (6) GPU PyTorch/CUDA runtime (`OS-PRE-1`); (7) deferred `Track-2` match harness & browser/fallback-CPU device evidence (`INT-05`/`INT-06`).
  - Explicit absences / not run (by bounded scope): `CTL-06@0`, acquisitions, model fitting/training, calibration, match scoring, code/build edits, oracle calls, corpus reads/writes, commits/pushes. Zero faults; `6/6` `REF` binaries and historical `round0_lock_final.json` (`675D15E6...`) re-verified bit-for-bit immutable.
- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - `O-L-2027-01-01-06` local scratch: `0.127949 MiB` (`134,164 B`) of `1.0 MiB` ceiling; **`0` `L07-CAP` debit**; `0` corpus reads/writes.
  - Global `L07-CAP` (`LEDGER-L07-20270101-01`, unchanged from Part 2B exit): remaining **`117.929219` host-h, `950.325974` CPU core-h, `60.0` GPU-h, `31.986523 GiB` scratch, `100,000` trajectory games, `1,963,608` label attempts, `50,000` parent attempts**.
  - Global slots preserved unused at `CTL-05` exit: **`2/2` acquisitions, `1/1` proposed teacher switch (`EV-07`), `1/1` distinguishing check (`EV-05`, bypassed at `@0`), `1/1` early contrast (`CTL-06`, eligible bypass at `@0`), `1/1` dependent contrast (`INT-04`), `1/1` native confirmation look (`INT-07`)**.
  - Protected inventory untouched (`0` debited, `0` accessed): `21,250` untouched reserve families + `86` `MPC_*_CONFIRM` + `1,417` `TEST_SEALED` = `22,753` protected families.
  - Last good tuple: `REF-20270101-01` (`66D72CBA...`) + `BASE-20270101-01` (`4A1A4460...`) + `INV-20270101-01` (`F2B1D84A...`) + `STREAM-20270101-01` (`23A19D33...`) + **`QUOTE-0-20270101-01`** (`CTL05-QUOTE-20270101-01/quote0.json` `6CB783C2...`, `manifest.json` `65648470...`).
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`CTL-05` EXITED — `QUOTE-0-20270101-01` (`Quote(0) = 0` ADDITIONS) SEALED WITH `OD-01`..`OD-06` (`SIGNED B1`) BOUND PRE-OUTCOMES AND ALL `7/7` `L07-CAP` LIMITS VERIFIED WORST-CASE AFFORDABLE** (all 3 checkpoints — `lock`, `support` Parts 1/2A/2B, and `quote` — reconciled cleanly).
  - Eligible next unit: **`CTL-06@0` (One early change)** in a fresh chat — eligible for **zero-cost `EARLY(0)` bypass** on unchanged `S_0` (`0` mandatory pre-`@0` generation hours -> `0` missed critical-path hours; preserves the `1/1` global early-contrast slot unused) to hand off to **`EV-01@0`**. *(Note: `CTL-06@0` is NOT executed here.)*
  - Owner stop: requires separate owner request in a fresh chat before starting `CTL-06@0` (zero `O-X` spend needed for bypass; subsequent `EV-01@0`..`EV-08` require separate `O-S` for `OS-PRE-1..3` plus `O-T` + `O-L` approvals). Stopped at the `CTL-05 / quote` & `CTL-05` exit handoff.


## CTL-06@0 / case (`CTL06-BYPASS-AT0-20270101-01`) — Zero-Cost `EARLY(0)` Bypass on Unchanged `S_0` & `CTL-06@0` Exit — 2027-01-02 — HOST-T

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `CTL-06@0` (One early change) / checkpoint `case` (zero-cost bypass; checkpoints `contrast` and `price` **NOT run** — **`CTL-06@0` EXITED**) / Run ID `CTL06-BYPASS-AT0-20270101-01` / Sealed Artifact ID **`EARLY-0-20270101-01`**. (`EV-01@0`, solver A/B or `O-X` contrast, acquisitions, fitting, calibration, match scoring, code/build edits, and corpus reads/writes were **NOT run**.)
  - Finite work keys (`case` bypass): `prereq-and-ref-reverify`, `w07-3-case-bypass-check`, `seal-early0-blind-safe-artifacts`, `post-write-ref-reverify-and-findings-handoff`.
  - Parent entries & sealed prerequisites (15/15 checks re-verified pre-work on disk, 100% byte & SHA-256 match, zero corpus reads/writes):
    - Pre-append `Plans/stello-8-development-findings.md`: `494,895 B`, SHA-256 `ED141275F767AF0A1223D1DFEED145468DF542A7FF2456A24230FA8391BC341A`
    - Sealed `Quote(0)` / `CTL-05` exit (`QUOTE-0-20270101-01` / `CTL05-QUOTE-20270101-01`):
      - `scratch/ctl05-support/CTL05-QUOTE-20270101-01/manifest.json` (`16,521 B`, SHA-256 `65648470C13359E9417B5704BEF41385E93CED7D1DC000AE01B56C4C144A76C9`)
      - `scratch/ctl05-support/CTL05-QUOTE-20270101-01/quote0.json` (`91,663 B`, SHA-256 `6CB783C2E9735D71E2EE4A7CE7E5B66278F6491ACAE79200E6AA1E1F42768279`)
      - `scratch/ctl05-support/CTL05-QUOTE-20270101-01/quote0_summary.md` (`25,980 B`, SHA-256 `FC1B782CF608FD5BEA342D042B18ED5AF44DF84F396AAD5FBE4636D515C8D2B4`)
    - Immutable historical `@0` lock record: `scratch/ctl05-support/CTL05-SUPPORT-TOOLS-20270101-01/round0_lock_final.json` (`7,142 B`, SHA-256 `675D15E6586A4FFB2EF5BC4655021A2B9E1BF2F91D8680A0426EA7D12CF972F6`)
    - Sealed upstream controls:
      - `REF-20270101-01`: `Stello.Cpp/out/ctl01-ref/CTL01-RECON-20270101-01/manifest.json` (`15,670 B`, SHA-256 `66D72CBA9B4D8F07ECA6FD21AD5B84F6361176FFE341DAC824ACF6A3E22F9C57`); all `6/6` `REF` binaries verified bit-for-bit immutable both pre- and post-write (`bx_dll` `10,045,440 B` `29031377...`, `clang-release` `10,045,440 B` `29031377...`, `windows-ffi` `10,045,440 B` `533BA83A...`, `wasm-st` `9,534,031 B` `F1B0AB84...`, `wasm-mt` `9,568,884 B` `1ED3AF54...`, Incumbent `A` `9,154,938 B` `6840E3C0...`)
      - `BASE-20270101-01`: `Stello.Cpp/out/ctl02-base/BASE-20270101-01/manifest.json` (`5,331 B`, SHA-256 `4A1A4460404DCB1DA7B44DE4663C077BA443579193E5726796CBA4AC34999389`)
      - `INV-20270101-01`: `scratch/ctl03-yield/CTL03-YIELD-20270101-01/inv_20270101_01_manifest.json` (`5,747 B`, SHA-256 `F2B1D84AE5E886FAF1E539C70E73C3AB47712E443DF2DC8A2A8D37E1D4C51342`)
      - `STREAM-20270101-01`: `scratch/ctl04-stream/CTL04-STREAM-20270101-01/stream_20270101_01_manifest.json` (`15,626 B`, SHA-256 `23A19D333246380E0965ECE65E338E0EB0E6B6F067F277C7296F50B7C1DD0E47`).
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Approvals: `START-2027-01-01-01` (carried forward); `O-X = NONE` (no early solver contrast authorized; `0` `O-X` spend); **`O-L-2027-01-01-07`** (authorizes ONLY read-only verification of git pin, `6/6` `REF` binaries, sealed prerequisite digests, and `Quote(0)`; formal `W07-3` bypass check; sealing blind-safe `EARLY(0)` artifacts under git-ignored `scratch/ctl06-early/CTL06-BYPASS-AT0-20270101-01/` `<= 1 MiB`; and appending ONLY this `CTL-06@0` bypass & exit handoff entry to `Plans/stello-8-development-findings.md`; **`0` `L07-CAP` debit**, `0` `O-X` spend, `0` corpus reads/writes, `0` code/build edits, `0` commits/pushes).
  - Custodian non-use attestation: Owner attests zero intervening access, modification, or use of any protected panel, reserve, confirmation role, or `Training data/` stream since `CTL05-QUOTE-20270101-01`.
  - Pin, host & active configuration (`HOST-T` = `HOST-S`): Git `HEAD = bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`, submodule `external/GameShell = 788d2d395d8282ce0ead7dc52d936f468bbab4b3`, `scratch/` verified git-ignored (`.gitignore:399`); AMD Ryzen 7 7800X3D `8C/16T` non-hybrid (`96 MiB` L3), `31.14 GiB` RAM, RTX 4080 `16 GiB` VRAM, Windows 11 Home `10.0.26300`, High Performance. Effective search **`S_0` UNCHANGED**: `REF-20270101-01` (`B-X` `29031377...`) + `BASE-20270101-01` (`4A1A4460...`), Incumbent `A` (`6840E3C0...`), version `7.0.0 (70000)`, ABI `3`, ISA `V4` (zero-ZMM), 5 active scoring roles, unchanged mid/end MPC tables, `hb=19` (`32 MiB`), `book=off`, `ponder=off`.
  - **Evidence & counterevidence (`W07-3`, `H02-Z/F/A`, `R10T-ANS`):**
    1. Sealed `Quote(0)` (`QUOTE-0-20270101-01`) proved adequate support on `STREAM-20270101-01` (`ADEQUATE_CORE_ZERO_ADDITIONS`): **`0` scalar jobs, `0` parent jobs, `0` trajectory games, `0` incremental label attempts** -> **`0` mandatory pre-`@0` generation hours** -> **`X_j = 0.0` disjoint missed critical-path hours** across every eligible factor (`H02-Z`, `H02-F`, `H02-FG`, `H02-A`).
    2. Saved `SP05` logs provide only whole-batch totals (`2h 08m` / `6h 18m` across `D12..53` at `<=20/21e`, no per-`e` `20–23e` wall breakdown), and no `>40 h`-class unavoidable `20–23e` lot exists (`R10T-ANS`, `CTL-06`).
    3. Substituting `X_j = 0` into `W07-3` gives `net = sum_j X_j * (1 - 1 / s_j) - C = -C <= 0` for any incremental cost `C >= 0` (and strictly `< 0` for any positive engineering, port, verification, rebaseline, or repeated-control cost `C > 0`; e.g., at `s = 1.25x` and `C = 8` equivalent hours, break-even requires `X > 40.0 h` vs `0.0 h` observed).
    4. All four `CTL-06` bypass triggers hold simultaneously: no indispensable priced lot (`X_j = 0`), upper bound `<= 0` closing the diversion at `case`, no credible pre-`@0` payback upside, and `O-X = NONE`. No solver A/B was started.
- **Registered coverage, method, tolerances, failure rules / actual tests and denominators:**
  - Method: formal `CTL-06@0` checkpoint `case` evaluation (`W07-3` upper bound `<= 0` closes diversion; `O-X = NONE` prohibits A/B).
  - Re-verified prerequisites: `15/15` exact byte-size and SHA-256 matches (git `HEAD`, submodule, `6/6` `REF` binaries, `REF`/`BASE`/`INV`/`STREAM` manifests, `round0_lock_final.json`, `Quote(0)` `{manifest.json, quote0.json, quote0_summary.md}`, pre-append `Plans/stello-8-development-findings.md`); post-write `6/6` `REF` immutability re-verified (`6/6` PASS).
  - Effective quote & controls carried forward unchanged: `QUOTE-0-20270101-01` (`6CB783C2...`, `OD-01`..`OD-06` [`SIGNED B1`], `EV-05@0` locked bypass) remains valid and unchanged; zero repeated `CTL-01`/`02`/`04`/`05` controls, zero exposure re-capture, and zero teacher bridge re-runs required because `S_0` is unchanged; all `7/7` `L07-CAP` limits reconfirmed worst-case affordable for `@0` (`host_hours` `58.00 / 117.929219 = 49.18%`, `cpu_core_hours` `353.00 / 950.325974 = 37.15%`, `gpu_hours` `39.00 / 60.000000 = 65.00%`, `scratch_gib` `23.50 / 31.986523 = 73.47%`, `trajectory_games` `0 / 100,000`, `label_attempts` `2,000 / 1,963,608 = 0.10%`, `parent_attempts` `0 / 50,000`).
- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - Sealed blind-safe `EARLY(0)` & `CTL-06@0` Exit Artifacts under git-ignored `scratch/ctl06-early/CTL06-BYPASS-AT0-20270101-01/` (`21,425 B` = `0.020432 MiB <= 1.0 MiB` cap; valid JSON; blind-safety scan **`0` private-path/protected-panel hits** across both files):
    - `early0.json` (`13,872 B`, SHA-256 `28A3519C4B62B5E6992B97B696DB029C243CF63199D67C5C0D81CCEB990EE4FF`)
    - `manifest.json` (`7,553 B`, SHA-256 `B35E605D882DF992513DA40C7BE186AAAED72AD5F4A65B7BF423BCE33CECC96D`)
  - Permitted result: **`EXPLICIT_ZERO_COST_BYPASS_ON_UNCHANGED_S0`** (`X_j = 0.0 h`, `W07-3` upper bound `<= 0.0 h`, `1/1` global early-contrast slot preserved unused, effective quote = `QUOTE-0-20270101-01` unchanged). No second diversion permitted at `@0`.
  - Explicit absences / not run (by bounded scope & bypass): `CTL-06` checkpoints `contrast` and `price`, any solver A/B (`H02-Z`, `H02-F`, `H02-FG`, `H02-A`), `EV-01@0`, acquisitions, fitting, calibration, match scoring, code/build edits, `Training data/` reads/writes, commits/pushes. Zero faults; zero invalidations to prior sealed artifacts.
- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - `O-L-2027-01-01-07` local scratch: `0.020432 MiB` (`21,425 B`) of `1.0 MiB` ceiling; **`0` `L07-CAP` debit**; **`0` `O-X` spend**; `0` corpus reads/writes.
  - Global `L07-CAP` (`LEDGER-L07-20270101-01`, before = remaining at `CTL-06@0` exit): **`117.929219` host-h, `950.325974` CPU core-h, `60.0` GPU-h, `31.986523 GiB` scratch, `100,000` trajectory games, `1,963,608` label attempts, `50,000` parent attempts**.
  - Global slots before = remaining at `CTL-06@0` exit (all unused): **`2/2` acquisitions, `1/1` proposed teacher switch (`EV-07`), `1/1` distinguishing check (`EV-05`, bypassed at `@0`), `1/1` early contrast (`CTL-06`, preserved unused via zero-cost bypass), `1/1` dependent contrast (`INT-04`), `1/1` native confirmation look (`INT-07`)**.
  - Protected inventory untouched (`0` debited, `0` accessed): `21,250` untouched reserve families + `86` `MPC_*_CONFIRM` + `1,417` `TEST_SEALED` = `22,753` protected families.
  - Last good / rollback tuple (`LAST`, intact): Incumbent `A` (`6840E3C0...`) + `REF-20270101-01` (`66D72CBA...`) + `BASE-20270101-01` (`4A1A4460...`) + `INV-20270101-01` (`F2B1D84A...`) + `STREAM-20270101-01` (`23A19D33...`) + `QUOTE-0-20270101-01` (`6CB783C2...`) + **`EARLY-0-20270101-01`** (`28A3519C...`, manifest `B35E605D...`).
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`CTL-06@0` EXITED — `EARLY-0-20270101-01` (`EXPLICIT_ZERO_COST_BYPASS_ON_UNCHANGED_S0`) SEALED; `1/1` GLOBAL EARLY-CONTRAST SLOT PRESERVED UNUSED; `QUOTE-0-20270101-01` CARRIED FORWARD UNCHANGED AND WORST-CASE AFFORDABLE ACROSS ALL `7/7` `L07-CAP` LIMITS**.
  - Eligible next unit: **`EV-01@0` (Seal the slice)** in a fresh chat, bound to `EARLY-0-20270101-01` (`28A3519C...` / manifest `B35E605D...`) and effective `QUOTE-0-20270101-01` (`6CB783C2...`). *(Note: `EV-01@0` is NOT executed here.)*
  - Owner stop: requires separate owner request and bounded approvals in a fresh chat before starting `EV-01@0` (`O-L` + `O-T` for sealing `SLICE(0)` on `D_0` with zero acquisitions; plus separate non-learning `O-S` approvals for `OS-PRE-1..3` prior to `EV-02@0`..`EV-06@0`). Stopped at the `CTL-06@0` / `EARLY(0)` exit handoff.


## EV-01@0 / freeze (`EV01-FREEZE-AT0-20270101-01`) — Zero-Addition `@0` Slice Freeze Record on Attested Core `D_0` — 2027-01-02 — HOST-T

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `EV-01@0` (Seal the slice) / checkpoint **`freeze`** (checkpoint 1 of 3; `acquire = NOT_APPLICABLE_ZERO_ADDITIONS`; `reconcile` **NOT run**; `SLICE(0)` exit **NOT sealed yet**; `EV-02@0` **NOT run**) / Record & Run ID **`EV01-FREEZE-AT0-20270101-01`**.
  - Finite work keys (`freeze`): `prereq-and-ref-reverify`, `lock-at0-freeze-and-round-entry`, `reconcile-l07-cap-and-slots`, `define-reconcile-checklist-and-os-pre-boundary`, `seal-freeze0-blind-safe-artifacts`, `post-write-ref-reverify-and-findings-handoff`.
  - Parent entries & sealed prerequisites (17/17 files + git pin + submodule + `.gitignore` re-verified pre-work on disk, 100% byte & SHA-256 match, zero `Training data/` reads/writes):
    - Pre-append `Plans/stello-8-development-findings.md`: `505,548 B`, SHA-256 `1F59133AE11DA6D0930322C2B28CB7A5354AA38EF4EF20A480A82B769AAF7FA3`
    - Sealed `EARLY(0)` / `CTL-06@0` exit (`EARLY-0-20270101-01` / `CTL06-BYPASS-AT0-20270101-01`):
      - `scratch/ctl06-early/CTL06-BYPASS-AT0-20270101-01/manifest.json` (`7,553 B`, SHA-256 `B35E605D882DF992513DA40C7BE186AAAED72AD5F4A65B7BF423BCE33CECC96D`)
      - `scratch/ctl06-early/CTL06-BYPASS-AT0-20270101-01/early0.json` (`13,872 B`, SHA-256 `28A3519C4B62B5E6992B97B696DB029C243CF63199D67C5C0D81CCEB990EE4FF`)
    - Sealed `Quote(0)` / `CTL-05` exit (`QUOTE-0-20270101-01` / `CTL05-QUOTE-20270101-01`):
      - `scratch/ctl05-support/CTL05-QUOTE-20270101-01/manifest.json` (`16,521 B`, SHA-256 `65648470C13359E9417B5704BEF41385E93CED7D1DC000AE01B56C4C144A76C9`)
      - `scratch/ctl05-support/CTL05-QUOTE-20270101-01/quote0.json` (`91,663 B`, SHA-256 `6CB783C2E9735D71E2EE4A7CE7E5B66278F6491ACAE79200E6AA1E1F42768279`)
      - `scratch/ctl05-support/CTL05-QUOTE-20270101-01/quote0_summary.md` (`25,980 B`, SHA-256 `FC1B782CF608FD5BEA342D042B18ED5AF44DF84F396AAD5FBE4636D515C8D2B4`)
    - Immutable historical `@0` lock record: `scratch/ctl05-support/CTL05-SUPPORT-TOOLS-20270101-01/round0_lock_final.json` (`7,142 B`, SHA-256 `675D15E6586A4FFB2EF5BC4655021A2B9E1BF2F91D8680A0426EA7D12CF972F6`)
    - Sealed upstream controls & attested core:
      - `REF-20270101-01`: `Stello.Cpp/out/ctl01-ref/CTL01-RECON-20270101-01/manifest.json` (`15,670 B`, SHA-256 `66D72CBA9B4D8F07ECA6FD21AD5B84F6361176FFE341DAC824ACF6A3E22F9C57`); all `6/6` `REF` binaries verified bit-for-bit immutable both pre- and post-write (`bx_dll` `10,045,440 B` `29031377...`, `clang-release` `10,045,440 B` `29031377...`, `windows-ffi` `10,045,440 B` `533BA83A...`, `wasm-st` `9,534,031 B` `F1B0AB84...`, `wasm-mt` `9,568,884 B` `1ED3AF54...`, Incumbent `A` `9,154,938 B` `6840E3C0...`)
      - `BASE-20270101-01`: `Stello.Cpp/out/ctl02-base/BASE-20270101-01/manifest.json` (`5,331 B`, SHA-256 `4A1A4460404DCB1DA7B44DE4663C077BA443579193E5726796CBA4AC34999389`)
      - `INV-20270101-01`: `scratch/ctl03-yield/CTL03-YIELD-20270101-01/inv_20270101_01_manifest.json` (`5,747 B`, SHA-256 `F2B1D84AE5E886FAF1E539C70E73C3AB47712E443DF2DC8A2A8D37E1D4C51342`)
      - `STREAM-20270101-01`: `scratch/ctl04-stream/CTL04-STREAM-20270101-01/stream_20270101_01_manifest.json` (`15,626 B`, SHA-256 `23A19D333246380E0965ECE65E338E0EB0E6B6F067F277C7296F50B7C1DD0E47`).
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Approvals: `START-2027-01-01-01` (carried forward); **`O-L-2027-01-01-08`** (authorizes ONLY read-only verification of git pin, `6/6` `REF` binaries, sealed prerequisite digests, `EARLY(0)`, and `Quote(0)`; authoring and sealing blind-safe `freeze0.json` and `manifest.json` under git-ignored `scratch/ev01-slice/EV01-FREEZE-AT0-20270101-01/` `<= 1 MiB`; and appending ONLY this `EV-01@0 / freeze` checkpoint handoff entry to `Plans/stello-8-development-findings.md`; **`0` `L07-CAP` debit**, `0` acquisition slots spent, `0` `Training data/` reads/writes, `0` code/build edits, `0` commits/pushes).
  - Custodian non-use attestation: Owner attests zero intervening access, modification, or use of any protected panel, reserve, confirmation role, or `Training data/` stream since `CTL06-BYPASS-AT0-20270101-01`.
  - Pin & host (`HOST-T` = `HOST-S`): Git `HEAD = bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`, submodule `external/GameShell = 788d2d395d8282ce0ead7dc52d936f468bbab4b3`, `scratch/` verified git-ignored (`.gitignore:399`); AMD Ryzen 7 7800X3D `8C/16T` non-hybrid (`96 MiB` L3), `31.14 GiB` RAM, RTX 4080 `16 GiB` VRAM, Windows 11 Home `10.0.26300`, High Performance (`8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c`).
  - Evidence & counterevidence (`E05-M/V`, `R10T-YIELD`, `CTL-05`): Neither `C2 vs C1` (`200/400`) nor shrunk `C2 vs A` (`192/400`, `-14` Elo `[-31,+3]`) proves saturation or a volume cure; `TrainCommand`'s default `2M/D` cap drops `65.20%` (`176,615,471`) of unique `sp05-bin-v7` bg boards and more than doubles (`2.26x–2.32x`) live zero-pair exposure; `sp05-s2-c1`/`c2` contribute `0` validation rows (`tier1`/`tier2` supply `>= 940` deep `VAL_EARLY_STOP` rows/stage `D12..58`). Adequate core proved at `CTL-05` -> **zero new jobs** at `@0`.
- **Locked `EV-01@0 / freeze` & `Round-template` Entry Fields:**
  - **Unchanged `S_0`:** `REF-20270101-01` (`B-X` `29031377...`) + `BASE-20270101-01` (`4A1A4460...`) + `EARLY-0-20270101-01` (`28A3519C...`), Incumbent `A` (`6840E3C0...`), version `7.0.0 (70000)`, ABI `3`, ISA `V4` (zero-ZMM), 5 active scoring roles (`leaf`, `order`, `mid-screen`, `end-screen`, `end-order`), unchanged mid/end MPC tables (`mid t=1.40`, `end kSelectivityT={0,1.13,1.55,1.81,2.32,2.57,3.29}`), `book=off`, `ponder=off`, `hb=19` (`32 MiB`), `large_pages=true` attested per instance, cold clear between games/solves, retained within games, physical-core spread pinning, `R06-PROOF 134/134` & `R06-TIME` conventions from `BASE`.
  - **Future-only `P_0` & `T_0` (`acquire = NOT_APPLICABLE_ZERO_ADDITIONS`):** **`0` new jobs (`0` scalar, `0` parent, `0` trajectory games, `0` incremental label attempts; empty ordered job list `[]`; `2/2` global acquisition slots preserved unused; zero book/match seeds)**. Historical 13-hash SP05 core lineage preserved verbatim (`0` silent relabeling, `0` teacher switch). Permitted Train-only origins locked to `TRAIN_CORE` (`41,009` ply-8 D4 families in `0D985289...`), `52/52` disc blind-exclusion mask (`36E88573...`), uniform `1.0` retention on uncapped `10M/D` core; future-only `P_0`/`T_0` pinned to reproduced `B-X` + `A`, `1t`/engine, play `hb=16` vs label `hb=19`, cold TT reset per root/child, `SplitMix64Rng(seed, shard, game)`, strict `LabeledData.TryClassifySearchResult` + `EvaluatePositionStrictDetailed` (forced cutoff crossings, ordinary depth cap `max(1, e-9)`, non-Exact/Bounds/WinScoreSentinel quarantined), dual cold exact oracles (`EG8 8.0.0` `11FC9E01...` == `Edax 4.7` `0A576EEB...` / `eval.dat` `F8B22996...` + Stateless Exhaustive).
  - **Provisional `D_0` Active-View Specification & Counterfactual IDs:**
    - Active view: `HOST-T:STREAM-20270101-01:TRAIN_CORE_10M_SIB_ON_WHOLE_GROUP` (`STREAM-20270101-01` cleaned `TRAIN_CORE`, explicit `--max-per-discs 10000000`, `sib-as-scalar ON`, whole-group unique `.sib` parents, `--preserve-ref-mass off`, `--smooth 0`, `--dedup best`, `52` stages `7..58` [`D12..63`; deep `D12..58`, bg-only `D59..63`], `bg=1, tier1=4, tier2=4, s2-c1=8, s2-c2=8`, `exact=8, close=0.5, pair=1, gap=1, focus=1 parent`, `clip=64`, `coord-round=off`).
    - Bound digests (`0` delta vs parent `STREAM-20270101-01`): `MasterPreShuffleConsumptionSha256 = F372E399B09A8CE54E75F56E09F19DDD943F47A0539E356B825160295D6CD640`, `scalar = 77BF364D02036AE9082B08FF70E36B262F95CFBE237EDBC84DED355ABF6CBFC9` (`276,341,778` unique scalars: `259,602,475` bg + `12,778,513` `.lab` + `3,960,790` sib-as-scalar), `sib active whole-group = A091A0FCD8F76A03522CA16350A3E83DDB5ACFEF8E1C25204FE12FF2E455C28C` (`401,234` reliable parents / `1,626` zero-pair / `402,860` unique, `18,136,553` reliable pairs, `1,794,732.1553` base pair mass), `train_core_deep = F94EB27F...`, `train_core_bg_uncapped_indices = BCAE08CB...`, `stello16_feature_support = B9E9F8B1...`, `F16_geometry = 26908F92...`.
    - `VAL_EARLY_STOP` digests (early stopping role only): deep `60B860376E7B09892ABAA6A99E3B93E7E9FA444F35403B83D979EB0DAF8E84C6` (post-quarantine `7FDF6183...`; `362,923` accepted / `361,764` unique `D12..58`, `6,121` `.sib` groups, min `940` @ `D12` — **`sp05-s2-c1`/`c2` contribute `0` val rows; `tier1`/`tier2` supply `>= 940` deep rows/stage across `D12..58`**) and bg `2CAC333880E5386E47D7ED9858AF9248F8D71506A718BB484BC193DE4B2C6E4C` (`6,570,121` accepted, min `133,666` @ `D63`).
    - Counterfactual IDs locked: (1) no-addition control = `HOST-T:STREAM-20270101-01:TRAIN_CORE_10M_SIB_ON_WHOLE_GROUP` (identical to `D_0`); (2) `2M/D` CLI-default cap counterfactual = `HOST-T:STREAM-20270101-01:TRAIN_CORE_CAP2M_COUNTERFACTUAL` (`scalar = 5EF9B1C7...`, `bg_indices = 6EE65F0A...`, `105,845,951` unique scalars, `170,495,827` unique scalars / `176,615,471` unique bg [`65.20%`] displaced); (3) auxiliary digests (`no-sib = 9E810C3A...`, `preserve-ref-mass = B6F97429...`, `sib-append = E36E01F1...`); (4) old-teacher view = `not applicable` (`0` teacher switch).
  - **Paired Seeds, Certified Anchors, Export Contracts & `OD-01`..`OD-06` (`SIGNED B1`) Lock:**
    - Paired seeds: `SEED_A = 0x57E1102027000001` (`6332360281338937345`), `SEED_B = 0x57E1102027000002` (`6332360281338937346`).
    - Certified anchors (`0` protected families; `100%` dual-oracle `EG8 8.0.0 == Edax 4.7`): `DEV_FIXED` (`VAL_DEV_EXACT`, `200` fam, `1,000` roots `D39..43`, `10,242` children, `CertContentSha256 = CE803C4486E8D891EF9F9C1266531452C777CE22F0BEE878B89DC2FBE0C010FE`, `h2(A) = 2.1200`, `SE(A) = 0.1343`); `DEV_ROT_0` (`VAL_DEV_PLAY`, `200` fam, `600` roots `D39/41/43`, `6,161` children, `CertContentSha256 = 2E790934B7361E4635818375DB98DF7B604698DF3161216817A2B2222544ADEC`, `h2(A) = 1.9539`, `SE(A) = 0.1239`); `RES_SP05_PILOT` split (`3BC74381...`: `DEV_ROT_1` `75B46546...`, `DEV_ROT_2` `4FED2C8E...`, `TEACH_QUAL_POOL` `F148E96F...`); `val_dev_mid_600.sib` (`Edax sd 14`) strictly `NON_BINDING_DIAGNOSTIC_ONLY_AT0`.
    - Export contracts & controls: fresh explicit `L0` (not `W3_clean6` reproduction) + budget-matched `L+` over frozen `L0_raw`; `F16 K8` (`I04-F`, `72,819` rows, `16` occ, `120` pairs, `K=8`, `i8 Q=128`, `u=16`, `roundAway`, signed `i64` oracle, `582,552 B`); `W32` (`72,819` rows, `16` occ, D4-tied `i8` emb sum -> clip -> mul halves -> `16 -> 1` shared head, widened per-layer oracle scales frozen before `EV-04`, `2,330,208 B`); `8/8` exposure digests bound from `CTL-05` (`730A63CA...`..`5415BE1C...`).
    - Lock (`OD-01`..`OD-06` [`SIGNED B1`]): mandatory bands `B3..B7` (`D24..58`), `OD-06` paired-difference ceiling `SE_paired <= 0.060` discs/root on `DEV_FIXED` evaluated strictly on paired contrasts `C1..C6` (`HOLD_UNDERPOWERED` if `> 0.060`, never a data deficit; immutable historical `round0_lock_final.json` `675D15E6...` preserved unmodified), all `L07-DEV` gates 100% unchanged (`g >= 0.05`, both seeds `> 0`, `m=6` `99.167%` CI lower `> 0` via `R06-STAT` `PCG64 seed=60607` `100,000` draws, LLFO `> 0`, `DEV_ROT_0` corroboration, upper harms `<= +1.0 pp` `>=8d` & `<= +0.05` on `D39..43` / `odd/even`, strict parsimony `L0 -> L+ -> F16 K8 -> W32`, `0` missing roots on `DEV_FIXED`/`DEV_ROT_0`, `EV-05@0` explicit `BYPASS`).
  - **Explicit `EV-01@0 / reconcile` HOST-T Checklist & `OS-PRE-2` Tooling Boundary:**
    - `EV-01@0 / reconcile` (next fresh chat under separate `O-T` + `O-L` approvals) must: (1) re-verify git pin, `6/6` `REF` binaries, `EV01-FREEZE-AT0-20270101-01`, `EARLY(0)`, `Quote(0)`, `STREAM-20270101-01`, and custodian non-use; (2) run read-only `blind-audit --checks lock` (`20/20`, `0` intervening writes); (3) run read-only two-pass `ctl04-stream --mode host-t` reproducing bit-for-bit `F372E399...` / `77BF364D...` / `A091A0FC...` / `5EF9B1C7...` / `60B86037...` / `2CAC3338...` with `0` unaccounted/conflicts/bad-groups/replay-diffs; (4) record exact zero-addition deltas vs parent `STREAM-20270101-01` (`0` new/displaced/repeated/re-entered/upgraded/teacher-only/weight-only/regressed) alongside preserved `2M/D` & append-vs-whole-group counterfactual deltas; (5) re-verify bound immutable truth anchors (`CTL04-LABELS` `950/950` exacts, `DEV_FIXED` `CE803C44...`, `DEV_ROT_0` `2E790934...`; `0` new oracle solves); (6) re-verify `OD-01..OD-06` support/coverage floors (`B3..B7`, `8/8` exposures, `VAL_EARLY_STOP` `s2-c1/c2=0`); (7) reconcile measured reconcile host-h/core-h/scratch debits against `LEDGER-L07-20270101-01`; (8) seal immutable blind-safe `SLICE(0)` artifact & manifest (no activation, no `EV-02@0`).
    - **`OS-PRE-2` Boundary (`reconcile` vs `EV-02@0`):** **NO `O-S` tooling from `OS-PRE-2` is strictly required before `EV-01@0 / reconcile`** if `SLICE(0)` is sealed via read-only `blind-audit --checks lock` + `ctl04-stream --mode host-t` deterministic replay digesting (zero code edits, `< 0.01 GiB` scratch), deferring full `OS-PRE-2` (Trainer fitting wire-up, optional on-disk view cache, actual-update consumption hashing, tiny deterministic optimizer/restart tests, frozen `L0_raw` export, `L+` driver) until **mandatory before `EV-02@0`**. Only if the owner explicitly chooses for `EV-01@0 / reconcile` itself to materialize an immutable on-disk consumer cache (`1.0–8.0 GiB` budgeted in `Quote(0)`) would the restricted-exporter sub-scope of `OS-PRE-2` need separate `O-S` authorization before `EV-01@0 / reconcile` (while `OS-PRE-1` GPU PyTorch/CUDA and `OS-PRE-3` FM/W32/EV-06 tools remain before `EV-03`/`EV-04`/`EV-06`).
- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - Sealed blind-safe `EV-01@0 / freeze` artifacts under git-ignored `scratch/ev01-slice/EV01-FREEZE-AT0-20270101-01/` (`51,269 B` = `0.048894 MiB <= 1.0 MiB` cap; valid JSON; blind-safety scan **`0` hits** across both files):
    - `freeze0.json` (`41,891 B`, SHA-256 `80AC1D9472A0ADB2FCEBE07E1740887D05195C468E075A20D366930E28D2C51B`)
    - `manifest.json` (`9,378 B`, SHA-256 `7986416F618ECA8DBB8095F7983FBED41DA2B6FF54BFB96F92C9F9F43237D58B`)
  - Explicit absences / not run (by bounded scope): `EV-01@0 / acquire` (`NOT_APPLICABLE_ZERO_ADDITIONS`), `EV-01@0 / reconcile`, `SLICE(0)` exit sealing, `EV-02@0`, acquisitions, fitting, calibration, match scoring, code/build edits, `Training data/` reads/writes, commits/pushes. Zero faults; `6/6` `REF` binaries and historical `round0_lock_final.json` (`675D15E6...`) re-verified bit-for-bit immutable post-write.
- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - `O-L-2027-01-01-08` local scratch: `0.048894 MiB` (`51,269 B`) of `1.0 MiB` ceiling; **`0` `L07-CAP` debit**; `0` acquisition slots spent; `0` corpus reads/writes.
  - Global `L07-CAP` (`LEDGER-L07-20270101-01`, granted `120.0` host-h / `960.0` core-h / `60.0` GPU-h / `32.0 GiB` scratch / `100,000` games / `2,000,000` labels / `50,000` parents; cumulative used before = after `2.070781` host-h / `9.674026` core-h / `0.0` GPU-h / `0.013477 GiB` scratch / `0` games / `36,392` labels / `0` parents):
    - **Remaining entering & exiting `EV-01@0 / freeze`:** **`117.929219` host-h, `950.325974` CPU core-h, `60.0` GPU-h, `31.986523 GiB` scratch, `100,000` trajectory games, `1,963,608` label attempts, `50,000` parent attempts**.
    - **Reserved `@0` worst-case through controls & rollback (`QUOTE-0-20270101-01`):** `58.0` host-h / `353.0` core-h / `39.0` GPU-h / `23.5 GiB` scratch / `0` games / `2,000` labels / `0` parents (`7/7` limits worst-case affordable; headroom after WC: `59.929219` host-h, `597.325974` core-h, `21.0` GPU-h, `8.486523 GiB` scratch, `100,000` games, `1,961,608` labels, `50,000` parents).
  - Global slots before = after `EV-01@0 / freeze` (all unused): **`2/2` acquisitions, `1/1` proposed teacher switch (`EV-07`), `1/1` distinguishing check (`EV-05`, locked bypass at `@0`), `1/1` early contrast (`CTL-06`, sealed bypass at `@0`), `1/1` dependent contrast (`INT-04`), `1/1` native confirmation look (`INT-07`)**.
  - Protected inventory untouched (`0` debited, `0` accessed): `21,250` untouched reserve families + `86` `MPC_*_CONFIRM` + `1,417` `TEST_SEALED` = `22,753` protected families.
  - Last good / rollback tuple (`LAST`, intact): Incumbent `A` (`6840E3C0...`) + `REF-20270101-01` (`66D72CBA...`) + `BASE-20270101-01` (`4A1A4460...`) + `INV-20270101-01` (`F2B1D84A...`) + `STREAM-20270101-01` (`23A19D33...`) + `QUOTE-0-20270101-01` (`6CB783C2...`) + `EARLY-0-20270101-01` (`28A3519C...`) + **`EV01-FREEZE-AT0-20270101-01`** (`80AC1D94...`, manifest `7986416F...`).
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`EV-01@0 / freeze` (`EV01-FREEZE-AT0-20270101-01`) SEALED — ZERO-ADDITION `@0` FREEZE RECORD & `Round-template` ENTRY LOCKED ON ATTESTED CORE `D_0` (`acquire = NOT_APPLICABLE_ZERO_ADDITIONS`, `2/2` ACQUISITION SLOTS PRESERVED UNUSED, `0` `L07-CAP` DEBIT)** (`EV-01@0` partial — `reconcile` pending; `SLICE(0)` exit NOT sealed yet).
  - Next missing checkpoint: **`EV-01@0`, checkpoint `reconcile`** on `HOST-T` in a fresh chat to re-verify `T-LOCK`, full-stream two-pass replay (`ctl04-stream --mode host-t`), zero-addition deltas, immutable truth anchors, and `L07-CAP` debits, and seal `SLICE(0)` exit for `EV-02@0`. *(Note: `EV-01@0 / reconcile` and `EV-02@0` are NOT executed here.)*
  - Owner stop: requires separate owner request and bounded `O-T` + `O-L` approvals in a fresh chat before starting `EV-01@0 / reconcile` (no `O-S` tooling strictly required before digest-sealed `reconcile`; full `OS-PRE-2` mandatory under separate `O-S` before `EV-02@0`, plus `OS-PRE-1`/`OS-PRE-3` before `EV-03@0`/`EV-04@0`/`EV-06@0`). Stopped at the `EV-01@0 / freeze` checkpoint handoff.


## EV-01@0 / reconcile & `SLICE(0)` Exit (`SLICE-0-20270101-01` / `EV01-RECON-AT0-20270101-01`) — Digest-Sealed Zero-Addition `SLICE(0)` Exit on Attested Core `D_0` — 2027-01-02 — HOST-T

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `EV-01@0` (Seal the slice) / checkpoint **`reconcile` & `SLICE(0)` exit** (Option A: digest-sealed `SLICE(0)` via read-only `T-LOCK` + two-pass full-stream replay using existing verified `Stello.Trainer.exe`; ZERO code/build edits; `OS-PRE-2` deferred until mandatory before `EV-02@0`; `EV-02@0` **NOT run**; **NO** model activation) / Artifact ID **`SLICE-0-20270101-01`** / Run ID **`EV01-RECON-AT0-20270101-01`**.
  - Finite work keys (`reconcile`): `prereq-ref-trainer-anchor-reverify-and-idle-check`, `pre-replay-t-lock-continuity-check`, `two-pass-read-only-stream-consumption-replay`, `zero-addition-deltas-truth-anchors-and-od-floors-reconcile`, `post-replay-t-lock-and-ref-immutability-check`, `ledger-l07-cap-debit-and-slice0-exit-seal`, `findings-ev01-reconcile-slice0-exit-handoff`.
  - Parent entries & sealed prerequisites (`23/23` files + git pin + submodule + `.gitignore` re-verified pre-run on disk, 100% byte & SHA-256 match):
    - Pre-append `Plans/stello-8-development-findings.md`: `523,630 B`, SHA-256 `6AB497D524E0FD030C36F92BA5E07EC9CDBDD8D785DE9BA681F1724FA0A134C3`
    - Sealed `EV-01@0 / freeze` (`EV01-FREEZE-AT0-20270101-01`): `manifest.json` (`9,378 B`, `7986416F618ECA8DBB8095F7983FBED41DA2B6FF54BFB96F92C9F9F43237D58B`), `freeze0.json` (`41,891 B`, `80AC1D9472A0ADB2FCEBE07E1740887D05195C468E075A20D366930E28D2C51B`)
    - Sealed `EARLY(0)` / `CTL-06@0` exit (`EARLY-0-20270101-01` / `CTL06-BYPASS-AT0-20270101-01`): `manifest.json` (`7,553 B`, `B35E605D882DF992513DA40C7BE186AAAED72AD5F4A65B7BF423BCE33CECC96D`), `early0.json` (`13,872 B`, `28A3519C4B62B5E6992B97B696DB029C243CF63199D67C5C0D81CCEB990EE4FF`)
    - Sealed `Quote(0)` / `CTL-05` exit (`QUOTE-0-20270101-01` / `CTL05-QUOTE-20270101-01`): `manifest.json` (`16,521 B`, `65648470C13359E9417B5704BEF41385E93CED7D1DC000AE01B56C4C144A76C9`), `quote0.json` (`91,663 B`, `6CB783C2E9735D71E2EE4A7CE7E5B66278F6491ACAE79200E6AA1E1F42768279`)
    - Immutable historical `@0` lock record: `round0_lock_final.json` (`7,142 B`, `675D15E6586A4FFB2EF5BC4655021A2B9E1BF2F91D8680A0426EA7D12CF972F6`)
    - Sealed `REF` / `BASE` / `INV` / `STREAM` manifests: `REF-20270101-01` (`15,670 B`, `66D72CBA9B4D8F07ECA6FD21AD5B84F6361176FFE341DAC824ACF6A3E22F9C57`), `BASE-20270101-01` (`5,331 B`, `4A1A4460404DCB1DA7B44DE4663C077BA443579193E5726796CBA4AC34999389`), `INV-20270101-01` (`5,747 B`, `F2B1D84AE5E886FAF1E539C70E73C3AB47712E443DF2DC8A2A8D37E1D4C51342`), `STREAM-20270101-01` (`15,626 B`, `23A19D333246380E0965ECE65E338E0EB0E6B6F067F277C7296F50B7C1DD0E47`)
    - Bound verified Trainer binary & immutable truth anchor manifests: `Stello.Trainer.dll` (`1,928,704 B`, `42AEA4167F2195BEBCFF39204E9583471B1AA6A973F86A3B934FF9839FA532C1`), `Stello.Trainer.exe` (`162,816 B`, `E5A7588FD33C829286B4AE89EC7D188EA5AE81BCA09ABA665AFB1CEE44C924A3`), `CTL04-LABELS` manifest (`18,141 B`, `48C78ACF83A2D41C26D57EA75EA99174588438D63E554762FD68D18A3128DA2B`), `dev_fixed_cert.json` (`1,362 B`, `4648C06D152370FEFEB85C9F2151D2E3B606D63472B71C4E50EFECC100343908`, `CertContentSha256 = CE803C4486E8D891EF9F9C1266531452C777CE22F0BEE878B89DC2FBE0C010FE`), `dev_rot_0_cert.json` (`1,316 B`, `79687B7A5FDD9B67811767A122FC55DEEA834989811DEB850C3C78914458277E`, `CertContentSha256 = 2E790934B7361E4635818375DB98DF7B604698DF3161216817A2B2222544ADEC`), plus `6/6` `REF` binaries verified bit-for-bit immutable pre- and post-replay.
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Approvals: `START-2027-01-01-01` (carried forward); **`O-T-2027-01-01-10`** (read-only HOST-T `blind-audit --checks lock` and `ctl04-stream --mode host-t --workers 4 --pass2-workers 2` across attested non-protected `STREAM-20270101-01` views + blind-exclusion sets; ZERO protected panel/reserve/confirm/test scoring or emission; ZERO `Training data/` writes); **`O-L-2027-01-01-09`** (authorizes ONLY `EV-01@0 / reconcile` on HOST-T, sealing blind-safe `SLICE-0-20270101-01` artifacts under git-ignored `scratch/ev01-slice/EV01-RECON-AT0-20270101-01/`, and appending ONLY this handoff to `Plans/stello-8-development-findings.md`; ceilings `<= 1.0` learning host-h, `<= 6.0` CPU core-h, `0` GPU-h, `<= 16 MiB` local scratch, `0` trajectory games, `0` label attempts, `0` parent attempts, `0` acquisition slots spent, `0` code/build edits, `0` commits/pushes).
  - Custodian non-use attestation: Owner attests zero intervening access, modification, or use of any protected panel, reserve, confirmation role, or `Training data/` stream since `EV01-FREEZE-AT0-20270101-01`.
  - Pin & host (`HOST-T` = `HOST-S`): Git `HEAD = bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`, submodule `external/GameShell = 788d2d395d8282ce0ead7dc52d936f468bbab4b3`, `scratch/` git-ignored (`.gitignore:399`); AMD Ryzen 7 7800X3D `8C/16T` non-hybrid, `31.14 GiB` RAM (`25.26 GiB` free pre-run), `329.04 GiB` free on `C:`, Windows 11 Home `10.0.26300`, High Performance (`8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c`), idle pre-run (`1%` CPU load, `0` competing heavy processes).
  - Evidence & counterevidence: Live two-pass replay independently confirms zero drift on `STREAM-20270101-01` (`21/21` digests, `52/52` discs, `52/52` stages bit-identical), preserves the `2M/D` cap counterfactual proving `65.20%` (`176,615,471`) unique bg displacement (`170,495,827` unique scalars) if the CLI default were used, preserves whole-group `.sib` deduplication removing `0.83%` append-mode pair-mass inflation (`3,634` duplicates -> `2,398` strict upgrades, `1,236` ties retaining prior), and reconfirms `sp05-s2-c1`/`c2` contribute `0` validation rows (`tier1`/`tier2` supply `>= 940` deep `VAL_EARLY_STOP` unique rows/stage across `D12..58`).
- **Registered coverage, method, tolerances, failure rules / actual tests and denominators:**
  - **Pre- & Post-Replay Read-Only `T-LOCK` Continuity (`Stello.Trainer.exe blind-audit --checks lock`):** Pre and post `t_lock` blocks verified **100% bit-identical** (`status=verified`, `20/20` manifest checksums: `manifests_sha256.txt = 5B738F53DE6E2C5A18BD85747CC8BB92EDAC36CABB1A4F7B44122CAAE4276BB7`, `ply8_family_partition.tsv = 0D98528939D2680CC5BEA937FF3220A91C1A4D77180171B79CB4BA907848A960`, `panels_manifest.json = 8933470E788842C26476923324514576DBFF8FC169C158E0B5A7700F9A155958`; `67,245` families; `14` panels / `22,150` starts; `0` role violations, `0` inter-panel family/board overlaps; `21,250` untouched reserve families + `86` `MPC_*_CONFIRM` + `1,417` `TEST_SEALED` = `22,753` protected families untouched; `0` intervening writes to `Training data/` with unchanged latest-write UTC `2026-12-20T00:08:06.6667865Z` manifests / `2026-12-20T23:28:37.7104336Z` corpus topdir / `2026-12-31T06:34:43.3418768Z` benchmark-results).
  - **Two-Pass Read-Only Full-Stream Consumption Replay (`Stello.Trainer.exe ctl04-stream --mode host-t --workers 4 --pass2-workers 2`):**
    - `status = STREAM_CONSUMPTION_REPLAY_AND_DETERMINISM_VERIFIED_ZERO_DEFECTS`, `DeterministicTwoPassBitIdentical = True`, `ReplayDifferencesCount = 0`, `Pass1` (`workers=4`, `118.93s`) vs `Pass2` (`workers=2`, `212.88s`) `34/34` summary match; outer wall `332.536657 s` (`0.092371` host-h), process CPU `786.078125 s` (`0.218355` CPU core-h).
    - **Bit-for-bit reproduction (`21/21` digests + `AggregateTotals`, `52/52` `PerDisc`, `52/52` `PerStage`, `ExposedDevSibs` identical to `STREAM-20270101-01`):**
      - `MasterPreShuffleConsumptionSha256 = F372E399B09A8CE54E75F56E09F19DDD943F47A0539E356B825160295D6CD640`
      - Active `10M/D` scalar (`HOST-T:STREAM-20270101-01:TRAIN_CORE_10M_SIB_ON_WHOLE_GROUP`) `= 77BF364D02036AE9082B08FF70E36B262F95CFBE237EDBC84DED355ABF6CBFC9`
      - Active whole-group `.sib` `= A091A0FCD8F76A03522CA16350A3E83DDB5ACFEF8E1C25204FE12FF2E455C28C`
      - `2M/D` cap counterfactual (`HOST-T:STREAM-20270101-01:TRAIN_CORE_CAP2M_COUNTERFACTUAL`): scalar `= 5EF9B1C764C9DFE718801FA9A981031E2EB4E635A3E5415136D846F91F2AC5A4` & bg selected indices `= 6EE65F0A1030844928CEC504B7F72C5019768EB5187120C27C574DA165A670EE`
      - `VAL_EARLY_STOP`: deep `= 60B860376E7B09892ABAA6A99E3B93E7E9FA444F35403B83D979EB0DAF8E84C6` (post-quarantine `7FDF6183...`) & bg `= 2CAC333880E5386E47D7ED9858AF9248F8D71506A718BB484BC193DE4B2C6E4C`
      - Auxiliary counterfactuals & views reproduced bit-for-bit: `train_core_deep = F94EB27F...`, `bg_uncapped_indices = BCAE08CB...`, `no_sib = 9E810C3A...`, `preserve_ref_mass = B6F97429...`, `sib_append = E36E01F1...`, `stello16_feature_support = B9E9F8B1...`, `smooth2 = C9AC38F7...`, `val_dev_exact_bg = 9CA0FAF3...`, `val_dev_exact_sib = CE455FDE...`, `val_dev_play_bg = 81D64229...`, `mpc_partition = 4D79F373...`, `mpc_fit = 1167492D...`, `mpc_audit = DF59E308...`.
    - **Zero-defect invariants:** `333,755,994` corpus rows reconciled, **`0` unaccounted rows, `0` bad accepted groups, `0` exact conflicts, `0` role/board/exclusion violations, `0` unexpected train/val neighbor fills or bg val fallbacks, `0` MPC original-index mismatches, `0` pair-only skipped weights across 52 stages, `0` two-pass replay differences**.
  - **Active-View Delta Accounting vs Parent `STREAM-20270101-01` & All Prior Keys (Zero Additions):**
    - Scalars: **retained = `276,341,778`** (`259,602,475` bg + `12,778,513` deep `.lab` + `3,960,790` sib-as-scalar; `4,442,309` Exact / `12,296,994` Heur / `259,602,475` GameEnd); **`new = displaced = repeated = re-entered = upgraded = teacher-only = weight-only = regressed = 0`**.
    - Complete whole-group `.sib` parents: **retained = `401,234` reliable parents with pairs (`402,860` unique parents, `1,626` zero-pair, `18,136,553` reliable pairs, `1,794,732.1553` base pair mass / `1,794,732.1236` parent-focus mass; `21` groups / `76` D4-equivalent child pairs preserved); `new = displaced = repeated = re-entered = upgraded = teacher-only = weight-only = regressed = 0`**. Stage/source/branching/weights/masks matched (`combined` factor label not required).
    - Preserved counterfactual deltas: (a) `2M/D` cap counterfactual displaces `170,495,827` (`61.70%`) unique scalars and `176,615,471` (`65.20%`) unique bg boards (`105,845,951` scalar / `94,278,333` bg survivors); (b) append-mode vs active whole-group `.sib` deduplicates `3,634` duplicate parent occurrences -> `2,398` strict upgrades, `1,236` ties retaining prior (`0` dominated, `0` incomparable), removing `0.83%` pair-mass inflation (`1,809,738.0028 -> 1,794,732.1553`).
  - **Immutable Truth Anchors & Locked `OD-01..OD-06` Support/Coverage Floors (`0` New Oracle Solves):**
    - `CTL04-LABELS` (`48C78ACF...`, `6C2CB452...`): `950/950` exacts, `0` discrepancies, `428/428` witness, `0` unresolved; replay reproduced both post-quarantine deep digests (`F94EB27F...`, `7FDF6183...`).
    - Certified exposed dev anchors (`16,403/16,403` dual-oracle `EG8 8.0.0 == Edax 4.7` children, `0` conflicts): `DEV_FIXED` (`4648C06D...`, `CertContentSha256 = CE803C44...`, `1,000` roots / `10,242` children, `PreShuffleSha256 = A30C6E27...`, `0` dropped for train) & `DEV_ROT_0` (`79687B7A...`, `CertContentSha256 = 2E790934...`, `600` roots / `6,161` children, `dev_rot_0_600.sib = 91E01926...`, `families_tsv = 8E10F0E0...`); `res_sp05_pilot_split.json` (`2D35179E...`).
    - `5/5` mandatory bands `B3..B7` live-reconfirmed PASS from replay (`B3` `3,595,816` deep / `79,305` parents; `B4` `3,567,880` / `79,151`; `B5` `2,016,593` / `49,355`; `B6` `2,415,583` / `79,170`; `B7` `1,319,403` / `11,703`), `8/8` exposure workloads bound PASS (`0.000%` zero `F16` rows, `0` uncovered mass), `VAL_EARLY_STOP` live-reconfirmed `>= 940` deep unique/stage across all `D12..58` (`min = 940 @ D12`, `s2-c1/c2 = 0` val rows, `tier1`/`tier2` supply all deep val rows) & `min = 133,666 @ D63` bg `D59..63`.
- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - Sealed blind-safe `SLICE(0)` exit artifacts under git-ignored `scratch/ev01-slice/EV01-RECON-AT0-20270101-01/` (`316,217 B` = `0.301568 MiB <= 16.0 MiB` cap = `0.000295 GiB`; `6/6` valid JSON; blind-safety scan **`0` hits** across all 6 files):
    - `slice0.json` (`29,159 B`, SHA-256 `350DDA2C7348E23650F2EE72DC3B3F1DDEC3D0779798E65437954DF39A716352`)
    - `manifest.json` (`11,991 B`, SHA-256 `784446F49AC37B9C68DA61B9E789B36F8D8B8CA3A3A4A868DC53AA32930A7FAD`)
    - `reconcile_stream_replay.json` (`262,434 B`, SHA-256 `0D5A13F34AA6FA59AFE79F723B1DA090AC731961AD4C0F2952088E1C61D7DF3E`)
    - `t_lock_pre.json` (`6,112 B`, SHA-256 `9F9E8BFAB6767373B4A6BF074D91B9BF69C68951789B4941EC6784AC64FE508C`)
    - `t_lock_post.json` (`6,112 B`, SHA-256 `043FC0979334E551F2630BAA1D42D9F7959DF7B4682887CA884F554A8C2E9333`)
    - `reconcile_timing.json` (`409 B`, SHA-256 `40FD1470C528121A79238C5886F9C747AA20535B3D083E0E975D308C291104A0`)
  - Explicit absences / not run: `EV-01@0 / acquire` (`NOT_APPLICABLE_ZERO_ADDITIONS`), `OS-PRE-2` (deferred until before `EV-02@0`), `EV-02@0`, model activation, acquisitions, fitting, calibration, match scoring, oracle solves, code/build edits, `Training data/` writes, git commits/pushes. Zero faults; zero invalidations; `6/6` `REF` binaries, `Stello.Trainer.{dll,exe}`, and `round0_lock_final.json` re-verified immutable post-replay (`9/9` PASS).
- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - Measured `EV-01@0 / reconcile` debit (`O-L-2027-01-01-09` + `O-T-2027-01-01-10`; all 4 `Stello.Trainer.exe` runs summed: pre-T-LOCK stdout `0.378563 s` wall / `0.359375 s` CPU + pre-T-LOCK JSON `0.376572 s` / `0.328125 s` + two-pass replay `332.536657 s` / `786.078125 s` + post-T-LOCK JSON `0.398971 s` / `0.437500 s` = `333.690763 s` wall / `787.203125 s` CPU):
    - **`0.092692` host-h** (`<= 1.0` ceiling; replay-only `0.092371`), **`0.218668` CPU core-h** (`<= 6.0` ceiling; replay-only `0.218355`), **`0.0` GPU-h** (`<= 0`), **`0.000295 GiB` (`0.301568 MiB <= 16 MiB`) local scratch**, **`0` trajectory games**, **`0` label attempts**, **`0` parent attempts**, **`0` acquisition slots spent**.
  - Global `L07-CAP` (`LEDGER-L07-20270101-01`, granted `120.0` host-h / `960.0` core-h / `60.0` GPU-h / `32.0 GiB` scratch / `100,000` games / `2,000,000` labels / `50,000` parents; before: `117.929219` / `950.325974` / `60.0` / `31.986523` / `100,000` / `1,963,608` / `50,000`; cumulative used after: `2.163473` / `9.892694` / `0.0` / `0.013772` / `0` / `36,392` / `0`):
    - **Remaining at `SLICE(0)` exit:** **`117.836527` host-h, `950.107306` CPU core-h, `60.0` GPU-h, `31.986228 GiB` scratch, `100,000` trajectory games, `1,963,608` label attempts, `50,000` parent attempts**.
    - **Worst-case affordability for `EV-02@0..EV-08`:** `7/7` limits remain worst-case affordable (`EV-02@0..EV-08` WC `56.5` host-h / `344.0` core-h / `39.0` GPU-h / `15.5 GiB` scratch / `0` games / `2,000` labels / `0` parents -> headroom `61.336527` host-h, `606.107306` core-h, `21.0` GPU-h, `16.486228 GiB` scratch, `100,000` games, `1,961,608` labels, `50,000` parents; even against full unreduced `Quote(0)` WC `58.0 / 353.0 / 39.0 / 23.5`: `59.836527` host-h, `597.107306` core-h, `21.0` GPU-h, `8.486228 GiB` scratch).
  - Global slots unused at `SLICE(0)` exit (all unchanged): **`2/2` acquisitions, `1/1` proposed teacher switch (`EV-07`), `1/1` distinguishing check (`EV-05`, bypassed at `@0`), `1/1` early contrast (`CTL-06`, bypassed at `@0`), `1/1` dependent contrast (`INT-04`), `1/1` native confirmation look (`INT-07`)**.
  - Protected inventory untouched (`0` debited, `0` accessed): `21,250` untouched reserve families + `86` `MPC_*_CONFIRM` + `1,417` `TEST_SEALED` = `22,753` protected families.
  - Last good / rollback tuple (`LAST`, intact): Incumbent `A` (`6840E3C0...`) + `REF-20270101-01` (`66D72CBA...`) + `BASE-20270101-01` (`4A1A4460...`) + `INV-20270101-01` (`F2B1D84A...`) + `STREAM-20270101-01` (`23A19D33...`) + `QUOTE-0-20270101-01` (`6CB783C2...`) + `EARLY-0-20270101-01` (`28A3519C...`) + `EV01-FREEZE-AT0-20270101-01` (`80AC1D94...`) + provisional **`SLICE-0-20270101-01`** (`350DDA2C...`, manifest `784446F4...`).
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`EV-01@0` EXITED — `SLICE-0-20270101-01` (`EV01-RECON-AT0-20270101-01`) SEALED VIA OPTION A READ-ONLY TWO-PASS REPLAY (`21/21` DIGESTS BIT-IDENTICAL, `333,755,994` ROWS RECONCILED, `0` DEFECTS, `0` ADDITIONS, `2/2` ACQUISITION SLOTS PRESERVED UNUSED, PROVISIONAL ONLY — NO MODEL ACTIVATION)**.
  - Eligible next unit: **`EV-02@0` (Additive controls: `L0` and budget-matched `L+`)** in a fresh chat, bound to `SLICE-0-20270101-01` (`350DDA2C...` / manifest `784446F4...`). *(Note: `OS-PRE-2` and `EV-02@0` are NOT executed here.)*
  - Owner stop: requires mandatory **`OS-PRE-2`** under separate non-learning **`O-S`** approval + synthetic rehearsal BEFORE `EV-02@0` (wiring `RestrictedStreamReader` into Trainer fitting path, optional immutable on-disk active-view cache, actual per-update consumption hashing, tiny deterministic optimizer & interrupted-restart reference tests, frozen `L0_raw` export, and `L+` control driver), followed by a separate owner request and bounded **`O-T` + `O-L`** approvals for `EV-02@0` (plus `OS-PRE-1`/`OS-PRE-3` under separate `O-S` prior to `EV-03@0`/`EV-04@0`/`EV-06@0`). Stopped at the `EV-01@0 / reconcile` & `SLICE(0)` exit handoff.


## OS-PRE-2 (`OS-PRE-2-EV02-TOOLS-20270101-01`) — Non-Learning EV-02 Source Tooling & Synthetic Rehearsal — 2027-01-02 — HOST-S (= HOST-T)

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `OS-PRE-2` (Non-learning source tooling prerequisite before `EV-02@0`) / Run ID `OS-PRE-2-EV02-TOOLS-20270101-01` / Sealed Artifact ID `OS-PRE-2-EV02-TOOLS-20270101-01`. (`EV-02@0`, `Training data/` reads/writes, real corpus fitting, calibration, match scoring, oracle solves, production engine/search/eval edits, and git commits/pushes were **NOT run**.)
  - Parent & sealed prerequisites re-verified pre-edit (`100%` exact match):
    - Pre-append `Plans/stello-8-development-findings.md`: `541,230 B`, SHA-256 `18E5ECED6C25320670B8221DD7249AE294648D8CF61711D258CF393736585DDD`
    - `SLICE-0-20270101-01` / `EV01-RECON-AT0-20270101-01`: `manifest.json` (`11,991 B`, `784446F49AC37B9C68DA61B9E789B36F8D8B8CA3A3A4A868DC53AA32930A7FAD`), `slice0.json` (`29,159 B`, `350DDA2C7348E23650F2EE72DC3B3F1DDEC3D0779798E65437954DF39A716352`)
    - `EV01-FREEZE-AT0-20270101-01`: `freeze0.json` (`41,891 B`, `80AC1D9472A0ADB2FCEBE07E1740887D05195C468E075A20D366930E28D2C51B`)
    - `EARLY-0-20270101-01`: `manifest.json` (`7,553 B`, `B35E605D882DF992513DA40C7BE186AAAED72AD5F4A65B7BF423BCE33CECC96D`)
    - `QUOTE-0-20270101-01`: `quote0.json` (`91,663 B`, `6CB783C2E9735D71E2EE4A7CE7E5B66278F6491ACAE79200E6AA1E1F42768279`)
    - `REF-20270101-01`: `manifest.json` (`15,670 B`, `66D72CBA9B4D8F07ECA6FD21AD5B84F6361176FFE341DAC824ACF6A3E22F9C57`)
    - `STREAM-20270101-01`: `stream_20270101_01_manifest.json` (`15,626 B`, `23A19D333246380E0965ECE65E338E0EB0E6B6F067F277C7296F50B7C1DD0E47`)
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Start approval `START-2027-01-01-01` (carried forward); non-learning source tooling approval `O-S-2027-01-01-25` (scoped strictly to `Stello.Net/tools/Stello.Trainer/` and `Stello.Net/Egaroucid.Engine.Tests/`, `Stello.Ggs.Tests` excluded, `0` `L07-CAP` debit, `0` `Training data/` access, `0` commits/pushes).
  - Source pin: `git HEAD` `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`; submodule `external/GameShell` `788d2d395d8282ce0ead7dc52d936f468bbab4b3`; host `HOST-S (= HOST-T)`.
  - New/modified authorized source files (`0` out-of-scope edits; `Stello.Cpp/`, `Stello.Engine/`, `Stello.Benchmark/`, `stello-eval.bin` untouched):
    - `Stello.Net/tools/Stello.Trainer/R06StatBootstrap.cs` (`20,395 B`, SHA-256 `DBB9B573F595555E21FCB952B084284E2791B265B8D0093F8F49F1B57B6CD9C8`) — added `Pcg64.ExportState()` / `FromState()` for bit-identical RNG checkpointing.
    - `Stello.Net/tools/Stello.Trainer/Ev02StreamPipeline.cs` (`47,479 B`, SHA-256 `08DC8A9F187DECAD31085CE47B629E6E937A5A568E7956AB69C2E315D0068F95`) — wires `RestrictedStreamReader` into explicit offline EV-02 train/`VAL_EARLY_STOP` loader (defaults: `--max-per-discs 10000000`, `--smooth 0`, `--dedup best`, whole-group unique `.sib` parents, `--pair-focus-norm parent`, blind exclusions mandatory & non-removable), pre-shuffle SHA-256 digesting, and `Ev02PerUpdateConsumptionTracker` hash chain.
    - `Stello.Net/tools/Stello.Trainer/Ev02DeterministicOptimizer.cs` (`61,579 B`, SHA-256 `E0E0002152EDE6EA782DF4475C773A734AFAD51A00448DA045A4BB9FB8AF0811`) — combined scalar+sibling objective, `DenseAdamW` vs `TouchedOnlyRowStepAdamW`, schedules (constant, plateau-halving, warmup+cosine, multistep), clipping, decoupled weight decay + L2 prior, SHA-256-sealed atomic checkpoint/fail-closed reload, and independent tiny reference harness.
    - `Stello.Net/tools/Stello.Trainer/Ev02AdditiveModels.cs` (`61,383 B`, SHA-256 `C106817E0792A82BEDF9D24378664D63B701CDE6C2B013DD1341E9FD0BDB44D0`) — `F16Stello16Bridge` name-based orbit map (`corner9=5, edge+2x=8, hv2=0, center10=13`), frozen `L0` `STELLOEV v4` + `EV02L0RW` unrounded raw-sum export/reload, budget-matched `L+` driver (`L+_refit` and `L+_f16_residual` with `EV02LPR1` + `Q==u` fold parity + `Q=128` round-away oracle), and independent 64-bit widened `Ev02IntegerScorer` enforcing `Ctl05AnchorsEngine.VerifyCertManifestForScoring` and `R06StatBootstrap`.
    - `Stello.Net/tools/Stello.Trainer/Ev02Command.cs` (`50,756 B`, SHA-256 `8CF175F041432FFB696D8468CE326B7B08C6B3573408BA24801BDE611EF83F8B`) and `Stello.Net/tools/Stello.Trainer/TrainerProgram.cs` (`11,647 B`, SHA-256 `D969B8E7AD5BB0DECDF71CB7A828E09D653B183064EE5AE5244708F75ECA3E54`) — CLI commands `ev02-rehearse`, `ev02-train`, `ev02-eval`.
    - `Stello.Net/Egaroucid.Engine.Tests/Ev02ToolsTests.cs` (`16,891 B`, SHA-256 `9D99488D05881E2A6EB996FFDAADCA3F87E9E403DA8C93B093AE5DE5B62E01D2`) — 5 synthetic unit tests.
  - Updated Trainer binaries (pre-edit `Stello.Trainer.dll` `1,928,704 B` / `42AEA4167F2195BEBCFF39204E9583471B1AA6A973F86A3B934FF9839FA532C1`; `Stello.Trainer.exe` `162,816 B` / `E5A7588FD33C829286B4AE89EC7D188EA5AE81BCA09ABA665AFB1CEE44C924A3`):
    - **New `Stello.Trainer.dll`:** `2,183,168 B`, SHA-256 `1AC20587F05A4913A5BCC624ED88DAD4F67BBF82BE18C07836741D67BCE41991`
    - **New `Stello.Trainer.exe`:** `162,816 B`, SHA-256 `E5A7588FD33C829286B4AE89EC7D188EA5AE81BCA09ABA665AFB1CEE44C924A3`
  - Note / counterevidence: full `Egaroucid.Engine.Tests` reported `3` pre-existing out-of-scope failures in `StelloLibraryMatchTests.{StelloV4,StelloV5,StelloV6}_*` caused by `CTL-01`'s uncommitted `Stello.Benchmark/StelloLibraryMatchPlayer.cs` requiring `stello_engine_large_pages` on historic v4/v5/v6 DLLs (untouched under `O-S-2027-01-01-25`).
- **Registered coverage, method, tolerances, failure rules / actual tests and denominators:**
  - Build: `dotnet build Stello.Net\Stello.Net.slnx -c Release -warnaserror -p:StelloWasmThreads=required` -> **PASS (`0` warnings, `0` errors, `18` projects)**.
  - `Stello.Engine.Tests`: **593/593 PASS (`0` fail, `0` skip, `12 s`)**.
  - `Egaroucid.Engine.Tests` (filtered `Ev02ToolsTests|Ctl04|Ctl05`): **40/40 PASS (`0` fail, `0` skip, `6 s`)**.
  - `Egaroucid.Engine.Tests` (full): **198 PASS, 8 SKIP (legacy v3.0 Rust DLL absent), 3 pre-existing out-of-scope `StelloLibraryMatchTests` FAIL (`1 m 19 s`)**; `Stello.Ggs.Tests` excluded per approval.
  - Synthetic CLI rehearsals & regressions (`0` `Training data/` access):
    - `ev02-rehearse --mode synthetic`: **14/14 PASS** (`6` positive, `8` negative, `0` failed, `0` missed defects, `maxFdErr=5.43E-10`, `DenseAdamW` & `TouchedOnlyRowStepAdamW` bit-identical vs reference, `Dense` untouched delta `0.02` vs `TouchedOnly` `0.0`, `5+4+3==12` bit-identical restart across weights/moments/rowSteps/LR/RNG/cursors/consumption hash, `5/5` negative resume checks caught, `L+_refit` & `L+_f16_residual` matched `4/4` updates & identical per-update SHA-256, `0` fold parity diffs, `0` integer oracle diffs, `zeroIdentity=PASS`, `q128=PASS`).
    - Negative CLI fail-closed checks (`ev02-train` / `ev02-eval` / `ev02-rehearse`): **13/13 rejected** (exit `1`, typed `StreamFaultCode`).
    - Regressions: `ctl04-faults` **76/76 PASS**, `ctl04-stream --mode synthetic` **23/23 PASS**, `ctl05-support-join --mode synthetic` **12/12 PASS**.
  - `6/6` REF binaries re-verified bit-for-bit immutable post-build.
- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - Sealed blind-safe output directory `scratch/ev02-additive/OS-PRE-2-EV02-TOOLS-20270101-01/` (`33604 B <= 32 MiB`, `0` blind-safety hits):
    - `manifest.json` (`15224 B`, SHA-256 `841A30D5E1500D9A5E16BF3E16023D9D758AAFDEC2040870760E0FBD2C9FFC9C`)
    - `test_and_build_summary.json` (`6986 B`, SHA-256 `99E14B2113B682FFAC1F07CB552440A4D165DB6217F88435D41EF0C5F652EA05`)
    - `ev02_synthetic_rehearsal.json` (`6606 B`, SHA-256 `A23B6F6081407D4A9F4233BA4E1E4260ACF0E246C4BE64C6552FBDF31985F0B4`)
    - `ev02_cli_negative_rehearsal.json` (`4788 B`, SHA-256 `9F61785F243FC41B3A6E4BFD814A30CF97CC1B6E08957156FF61C8373DB2D2EE`)
  - Explicit absences / not run: `EV-02@0`, real `Training data/` reads/writes (`0`), real corpus fitting, calibration, match scoring, oracle solves, production engine/search/eval edits, git commits/pushes. Zero OS-PRE-2 faults; zero invalidations.
- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - Non-learning `O-S-2027-01-01-25` scratch: `33604 B` (`<= 32 MiB` ceiling); **`0` `L07-CAP` debit**.
  - Global `L07-CAP` (`LEDGER-L07-20270101-01`, unchanged): remaining **`117.836527` host-h, `950.107306` CPU core-h, `60.0` GPU-h, `31.986228 GiB` scratch, `100,000` trajectory games, `1,963,608` label attempts, `50,000` parent attempts**; all global slots unused.
  - Last good tuple (unchanged): `A` (`6840E3C0...`) + `REF-20270101-01` + `BASE-20270101-01` + `INV-20270101-01` + `STREAM-20270101-01` + `QUOTE-0-20270101-01` + `EARLY-0-20270101-01` + `EV01-FREEZE-AT0-20270101-01` + `SLICE-0-20270101-01`.
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`OS-PRE-2` EXITED — `OS-PRE-2-EV02-TOOLS-20270101-01` SEALED (SYNTHETIC-ONLY VERIFIED, `0` WARNINGS/ERRORS, `0` `Training data/` ACCESS, `0` `L07-CAP` DEBIT, `6/6` REF BINARIES IMMUTABLE)**.
  - Eligible next unit: **`EV-02@0` (Additive controls: `L0` and budget-matched `L+`)** in a fresh chat bound to `SLICE-0-20270101-01` and the new `Stello.Trainer` binaries above. *(Note: `ev02-train` offline custodian blind-exclusion binding for real `HOST-T` corpus execution must be supplied/approved at `EV-02@0` entry under `O-T` + `O-L`; `EV-02@0` is NOT run here.)*
  - Owner stop: requires separate owner request and bounded `O-T` + `O-L` approvals before running `EV-02@0`. Stopped at the `OS-PRE-2` handoff.

---

## OS-PRE-2B — Non-learning source tooling follow-up: end-to-end `ev02-train` HOST-T-layout multi-stage runner (synthetic-only verification)

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `OS-PRE-2B` / `ev02-runner` / `OS-PRE-2B-EV02-RUNNER-20270101-01` (non-learning source tooling follow-up on `HOST-S (= HOST-T)`, synthetic-only verification, **`0` `Training data/` reads or writes**, **`0` `L07-CAP` debit**).
  - Pre-append findings: `Plans/stello-8-development-findings.md` (`550,946 B`, SHA-256 `F7C2B629C6C67E351C2325723D8FDCF00EF9952CEA1B6128FFC6090948B664A3`).
  - Sealed parent `OS-PRE-2` (`OS-PRE-2-EV02-TOOLS-20270101-01`):
    - `scratch/ev02-additive/OS-PRE-2-EV02-TOOLS-20270101-01/manifest.json` (`15,224 B`, SHA-256 `841A30D5E1500D9A5E16BF3E16023D9D758AAFDEC2040870760E0FBD2C9FFC9C`)
    - Pre-edit `Stello.Trainer.dll` (`2,183,168 B`, SHA-256 `1AC20587F05A4913A5BCC624ED88DAD4F67BBF82BE18C07836741D67BCE41991`)
    - Pre-edit `Stello.Trainer.exe` (`162,816 B`, SHA-256 `E5A7588FD33C829286B4AE89EC7D188EA5AE81BCA09ABA665AFB1CEE44C924A3`)
  - Sealed `SLICE(0)` (`SLICE-0-20270101-01` / `EV01-RECON-AT0-20270101-01`):
    - `scratch/ev01-slice/EV01-RECON-AT0-20270101-01/slice0.json` (`29,159 B`, SHA-256 `350DDA2C7348E23650F2EE72DC3B3F1DDEC3D0779798E65437954DF39A716352`)
    - `scratch/ev01-slice/EV01-RECON-AT0-20270101-01/manifest.json` (`11,991 B`, SHA-256 `784446F49AC37B9C68DA61B9E789B36F8D8B8CA3A3A4A868DC53AA32930A7FAD`)
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Start approval: `START-2027-01-01-01` (carried forward); non-learning source tooling approval: **`O-S-2027-01-01-26`**.
  - Pin: `git HEAD` `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`, `external/GameShell` `788d2d395d8282ce0ead7dc52d936f468bbab4b3`, `6/6` REF binaries verified immutable pre- and post-build.
  - Authorized files touched (`0` out-of-scope edits; `0` `Stello.Cpp` / `Stello.Engine` / `Stello.Benchmark` / production weight edits; `0` commits or pushes):
    - `Stello.Net/tools/Stello.Trainer/StreamConsumptionReplay.cs` (reusable custodian helpers changed `private` -> `internal`; zero logic changes)
    - `Stello.Net/tools/Stello.Trainer/Ev02DeterministicOptimizer.cs` (`SerializeCheckpointBytes` / `DeserializeCheckpointBytes` shared helpers)
    - `Stello.Net/tools/Stello.Trainer/Ev02AdditiveModels.cs` (per-stage quantize/eval + streaming `EV02L0RW` writer/verifier + optional parallel `workers` encoding)
    - `Stello.Net/tools/Stello.Trainer/Ev02HostTRunner.cs` (end-to-end HOST-T-layout multi-stage `ev02-train` runner, atomic `EV02RUN1` run checkpoint, 2-disc sliding non-train bg cache for 31.14 GiB HOST-T, locked EV-02 defaults, fail-closed T-LOCK/role/exclusion/checkpoint checks, and `Ev02SyntheticHostTFixture`)
    - `Stello.Net/tools/Stello.Trainer/Ev02Command.cs` (wired `ev02-train` to `Ev02HostTRunner`; added `--emit-synthetic-host-t` to `ev02-rehearse --mode synthetic`)
    - `Stello.Net/tools/Stello.Trainer/TrainerProgram.cs` (updated usage text)
    - `Stello.Net/Egaroucid.Engine.Tests/Ev02ToolsTests.cs` (`+4` synthetic end-to-end runner, interrupt/resume, matched `L+`/`ev02-eval`, and fail-closed tests)
  - Updated `Stello.Trainer` Release binaries:
    - **New `Stello.Trainer.dll`:** `2,321,408 B`, SHA-256 `7896892C1E8DC0435A9C6B4FCEAFBF4879E1DC388C351F471B656DAA5004ACD3`
    - **New `Stello.Trainer.exe`:** `162,816 B`, SHA-256 `E5A7588FD33C829286B4AE89EC7D188EA5AE81BCA09ABA665AFB1CEE44C924A3`
  - Note / counterevidence: full `Egaroucid.Engine.Tests` reported the same `3` pre-existing out-of-scope failures in `StelloLibraryMatchTests.{StelloV4,StelloV5,StelloV6}_*` caused by `CTL-01`'s uncommitted `Stello.Benchmark/StelloLibraryMatchPlayer.cs` requiring `stello_engine_large_pages` on historic v4/v5/v6 DLLs (untouched under `O-S-2027-01-01-26`).
- **Registered coverage, method, tolerances, failure rules / actual tests and denominators:**
  - Build: `dotnet build Stello.Net\Stello.Net.slnx -c Release -warnaserror -p:StelloWasmThreads=required` -> **PASS (`0` warnings, `0` errors, `18` projects)**.
  - `Stello.Engine.Tests`: **593/593 PASS (`0` fail, `0` skip, `11 s`)**.
  - `Egaroucid.Engine.Tests` (filtered `Ev02ToolsTests|Ctl04|Ctl05`): **44/44 PASS (`0` fail, `0` skip, `10 s`)**.
  - `Egaroucid.Engine.Tests` (full): **202 PASS, 8 SKIP (legacy v3.0 Rust DLL absent), 3 pre-existing out-of-scope `StelloLibraryMatchTests` FAIL (`1 m 19 s`)**; `Stello.Ggs.Tests` excluded per approval.
  - End-to-end synthetic HOST-T-layout CLI rehearsals (`0` `Training data/` access):
    - `ev02-train --mode replay-only` (`--workers 1` vs `--workers 4`, `D14,15`, `8` updates): **bit-identical** aggregate pre-shuffle SHA-256 `5E2B6F2637C12C6A59AEA71C16A3A80E13D67DCD0B525A39CD89F6189992A7A6` & per-update SHA-256 `7A302A5A08D7876F9082E86D052447102BB918EBD3A6E8AE282642441FC21957`; Tier 0 bg exclusions `1/1`, sentinel exact quarantines `1/1`, whole-group upgrades `1/1`, `sib-as-scalar` overlaps `2/2` verified.
    - `ev02-train --mode l0` uninterrupted vs 3-segment interrupted+resumed (`2 + 4 + 2 == 8` updates, `resumes=2`): **bit-identical** `l0.bin` (`37,501 B`, `2708CF560E06061B9FA0C9D7E1C63DADC9AF525A7FFD9CAB3CB095DD6CF5BA31`), `l0.l0raw` (`318 B`, `7B9A2FFA89ED7A2483AF7CDF978E3433BFC7B099A96EE92C5BEBB9E0D26F3A0E`), `l0.float.ckpt` (`5,124,912 B`, `0DEDFFF6A7FD303A8F46D82AEA8D925D9BD3A7FAD2536229780338E95BB3C63`), pre-shuffle SHA-256 `5E2B6F2637C12C6A59AEA71C16A3A80E13D67DCD0B525A39CD89F6189992A7A6`, and per-update SHA-256 `A2DA549FBF4CEE77C4FDBAC576E4D03C4BCA2648C49479F0B73C24925E7C3D61`; `0` oracle diffs; D4 verified.
    - `ev02-train --mode lplus-refit` vs `--mode lplus-f16` (`Q=16`) from frozen `l0.bin`: matched `8/8` updates, **bit-identical** aggregate pre-shuffle (`5E2B6F2637C12C6A...`) & per-update (`7A302A5A08D7876F9082E86D052447102BB918EBD3A6E8AE282642441FC21957`) SHA-256 digests, `0`-tick fold parity verified, `0` oracle diffs; `lplus_refit.bin` (`37,501 B`, `2708CF560E06061B...`), `lplus_f16.res` (`145,832 B`, `5AA47E607589A1C7C22CAC37652BF45156350A13E4373C513B23E694065B7331`), `lplus_f16.folded.bin` (`37,718 B`, `C79F8DA1954A0C035971F2D7D0C6A28BD1D90C3782C3E12343F9DDD2F7987389`).
    - `ev02-eval` on synthetic certified anchor panel (`4` roots, `4` families): `lplus_refit` `h2=4.5000`, `lplus_f16` standalone `h2=7.7500` == folded `h2=7.7500` (`delta=0.00`), **`0/0/0` integer oracle diffs**.
    - Negative CLI fail-closed matrix: **19/19 rejected** (exit `1`, typed `StreamFaultCode`, `0` missed defects).
    - Regressions: `ev02-rehearse --mode synthetic` **14/14 PASS**, `ctl04-faults` **76/76 PASS**, `ctl04-stream --mode synthetic` **23/23 PASS**, `ctl05-support-join --mode synthetic` **12/12 PASS**.
  - `6/6` REF binaries re-verified bit-for-bit immutable post-build.
- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - Sealed blind-safe output directory `scratch/ev02-additive/OS-PRE-2B-EV02-RUNNER-20270101-01/` (`33,746 B <= 32 MiB`, `0` blind-safety hits):
    - `manifest.json` (`13,166 B`, SHA-256 `BA9E04A91CB7E9BDAC3FF4DC4385E1962D6562A9941A68CCFD1209B3FE5115DD`)
    - `ev02_runner_synthetic_rehearsal.json` (`6,126 B`, SHA-256 `4C2EED57CFD5AC9B687D235A48706E1076A7F4E7DC4B344D22B83F327D4AED20`)
    - `ev02_runner_cli_negative_rehearsal.json` (`7,781 B`, SHA-256 `F7218B89C4F3FD559680EAC70D7263B40D64ED084FB77A22479A95EBAF059D8A`)
    - `test_and_build_summary.json` (`6,673 B`, SHA-256 `056B98AD45B8A3041940507CD7B4672DEFE8032704CD2E05E112D94F1F3CF7EA`)
  - Explicit absences / not run: `EV-02@0`, real `Training data/` reads/writes (`0`), real corpus fitting, calibration, match scoring, oracle solves, production engine/search/eval edits, git commits/pushes. Zero OS-PRE-2B faults; zero invalidations.
- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - Non-learning `O-S-2027-01-01-26` scratch: `33,746 B` (`<= 32 MiB` ceiling); **`0` `L07-CAP` debit**.
  - Global `L07-CAP` (`LEDGER-L07-20270101-01`, unchanged): remaining **`117.836527` host-h, `950.107306` CPU core-h, `60.0` GPU-h, `31.986228 GiB` scratch, `100,000` trajectory games, `1,963,608` label attempts, `50,000` parent attempts**; all global slots unused.
  - Last good tuple (unchanged): `A` (`6840E3C0...`) + `REF-20270101-01` + `BASE-20270101-01` + `INV-20270101-01` + `STREAM-20270101-01` + `QUOTE-0-20270101-01` + `EARLY-0-20270101-01` + `EV01-FREEZE-AT0-20270101-01` + `SLICE-0-20270101-01`.
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`OS-PRE-2B` EXITED — `OS-PRE-2B-EV02-RUNNER-20270101-01` SEALED (SYNTHETIC-ONLY VERIFIED, `0` WARNINGS/ERRORS, `0` `Training data/` ACCESS, `0` `L07-CAP` DEBIT, `6/6` REF BINARIES IMMUTABLE)**.
  - Eligible next unit: **`EV-02@0` (Additive controls: `L0` and budget-matched `L+`)** in a fresh chat bound to `SLICE-0-20270101-01` and the new `Stello.Trainer` binaries above (`ev02-train --mode replay-only|l0|lplus-refit|lplus-f16` wired end-to-end with `StreamConsumptionReplay`'s custodian tiered blind-exclusion index).
  - Owner stop: requires separate owner request and bounded `O-T` + `O-L` approvals before running `EV-02@0`. Stopped at the `OS-PRE-2B` handoff.


---

## EV-02@0 / replay (`EV02-REPLAY-AT0-20270101-01`) — Stream & Per-Update Replay Verification on HOST-T (`FAIL-CLOSED HOLD` on `EV02-REPLAY-DEFECT-01`) — 2027-01-02 — HOST-T (= HOST-S)

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `EV-02@0` (Additive controls) / checkpoint **`replay`** (checkpoint 1 of 4; `restart`, `base`, `additive`, `EV-03/04`, calibration, match scoring, oracle solves, source edits, builds, and git commits/pushes **NOT run**) / Run & Artifact ID **`EV02-REPLAY-AT0-20270101-01`**.
  - Finite work keys (`replay`): `prereq-ref-trainer-lock-reverify-and-idle-check`, `pre-replay-t-lock-continuity-check`, `seed-a-w4-vs-w2-worker-invariance-replay`, `seed-b-w4-pre-shuffle-invariance-and-per-update-pin`, `slice0-52-disc-and-aggregate-reconciliation`, `post-replay-t-lock-and-ref-immutability-check`, `ledger-l07-cap-debit-seal-and-handoff`.
  - Parent & sealed prerequisites re-verified pre-run (`17/17` files + git pin + submodule + `.gitignore` verified exact byte & SHA-256 match before any corpus access):
    - Git `HEAD = bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`, submodule `external/GameShell = 788d2d395d8282ce0ead7dc52d936f468bbab4b3`, `scratch/` git-ignored (`.gitignore:399`).
    - Pre-append `Plans/stello-8-development-findings.md`: `560,293 B`, SHA-256 `B21962C8972D88CA52F7BF83B7A523EDBAFE1210E5405272F5A025DA5944CD5C`.
    - Sealed `SLICE(0)` (`SLICE-0-20270101-01` / `EV01-RECON-AT0-20270101-01`): `slice0.json` (`29,159 B`, `350DDA2C7348E23650F2EE72DC3B3F1DDEC3D0779798E65437954DF39A716352`), `manifest.json` (`11,991 B`, `784446F49AC37B9C68DA61B9E789B36F8D8B8CA3A3A4A868DC53AA32930A7FAD`).
    - Signed pre-results `@0` lock (`OD-01..OD-04`): `round0_lock_final.json` (`7,142 B`, `675D15E6586A4FFB2EF5BC4655021A2B9E1BF2F91D8680A0426EA7D12CF972F6`).
    - Sealed `OS-PRE-2B` runner (`OS-PRE-2B-EV02-RUNNER-20270101-01`): `manifest.json` (`13,166 B`, `BA9E04A91CB7E9BDAC3FF4DC4385E1962D6562A9941A68CCFD1209B3FE5115DD`), `Stello.Trainer.dll` (`2,321,408 B`, `7896892C1E8DC0435A9C6B4FCEAFBF4879E1DC388C351F471B656DAA5004ACD3`), `Stello.Trainer.exe` (`162,816 B`, `E5A7588FD33C829286B4AE89EC7D188EA5AE81BCA09ABA665AFB1CEE44C924A3`).
    - Upstream manifests (`REF` `66D72CBA...`, `BASE` `4A1A4460...`, `INV` `F2B1D84A...`, `STREAM` `23A19D33...`) and `6/6` `REF` binaries verified bit-for-bit immutable pre- and post-run (`bx_dll` `29031377...`, `clang-release` `29031377...`, `windows-ffi` `533BA83A...`, `wasm-st` `F1B0AB84...`, `wasm-mt` `1ED3AF54...`, Incumbent `A` `6840E3C0...`).
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Approvals: `START-2027-01-01-01` (carried forward); custodian read-only access **`O-T-2027-01-01-11`** (pre-/post-replay `T-LOCK` + read-only `ev02-train --mode replay-only` on permitted non-protected views; owner attests zero intervening access/modification since `SLICE-0-20270101-01`; `0` corpus writes; `0` protected data emission); learning checkpoint **`O-L-2027-01-01-10`** (`EV-02@0 / replay` only under locked `OD-03` flags and paired seeds; ceilings `<= 1.50` learning host-h, `<= 8.0` CPU core-h, `0` GPU-h, `<= 32 MiB` local scratch under `scratch/ev02-additive/EV02-REPLAY-AT0-20270101-01/`, `0` trajectory games, `0` label/parent attempts, `0` acquisition slots, `0` code/build edits, `0` commits/pushes).
  - Host (`HOST-T = HOST-S`) idle pre-run: AMD Ryzen 7 7800X3D `8C/16T` non-hybrid (`1.76%` CPU load, `0` competing heavy workloads), `25.26 / 31.14 GiB` RAM free (`18%` load), `328.52 / 509.11 GiB` free on `C:`, Windows 11 Home `10.0.26300`, High Performance (`8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c`).
  - Active locked `OD-03` replay flags: `D12..63` (stages `7..58` of `60`, `u = 16`, `stello16` + 2D mobility), `--max-per-discs 10000000 --smooth 0 --dedup best --pair-focus-norm parent --bg-weight 1.0 --dir-weights 4;4;8;8 --exact-weight 8.0 --close-weight 0.5 --pair-weight 1.0 --pair-min-gap 1.0 --pair-focus 1.0 --clip-pred 64.0 --train-role TRAIN_CORE --val-role VAL_EARLY_STOP --updates 1` (whole-group unique `.sib` parents ON, `sib-as-scalar` ON, `VAL_EARLY_STOP`-only stopping, no neighbor fill); `StreamConfigDigestSha256 = 525626B888EBC575831DE9D2CCF5A5D843B1E5087793832E09CF0D9F9D8D6ABC`.
  - **CRITICAL COUNTEREVIDENCE / BLOCKING DEFECT CAUGHT BY `EV-02@0 / replay` (`EV02-REPLAY-DEFECT-01`):**
    - While all `TRAIN_CORE` training rows/groups/pairs/masses reconciled **100% identically (`52/52` discs)** against `SLICE-0-20270101-01` AND worker-count/seed-invariance passed **100% bit-identically**, 52-disc reconciliation caught a **real Tier 0/1/2 non-train background exclusion gap on `VAL_EARLY_STOP`** inside `Ev02HostTRunner.cs` (`OpenAndVerifyContext` lines 1699–1712 & `BuildDiscStageStream` lines 2060–2100):
      1. `OpenAndVerifyContext` preloads deep `VAL_EARLY_STOP` BEFORE any per-disc `ProcessNonTrainBgAtDisc` has run, passing `dummyValDir`/`dummyValPass` containing ONLY Tier 0/2 **panel starts** (omitting all Tier 0/1/2 non-train background boards from `test-dXX.bin`, `mpc-dXX.bin`, `val_dev_exact-dXX.bin`, `val_dev_play-dXX.bin`).
      2. `BuildDiscStageStream` neither retains `HigherDirForValEs`/`HigherPassForValEs` in `NonTrainBgCacheEntry` nor filters `VAL_EARLY_STOP` deep rows (`D12..58`) or bg rows (`D59..63`) against those per-disc Tier 0/1/2 non-train bg exclusion sets.
      3. **Observed impact on HOST-T:** **`+6` deep `VAL_EARLY_STOP` rows leaked past Tier 0/1/2 non-train bg exclusions** across 4 discs (`361,770` observed vs `361,764` sealed in `SLICE-0-20270101-01`: **`D15 +2` [`7,722` vs `7,720`], `D16 +2` [`7,753` vs `7,751`], `D18 +1` [`7,840` vs `7,839`], `D52 +1` [`7,981` vs `7,980`]**). `D59..63` bg `VAL_EARLY_STOP` matched `685,085` (`0` collisions) by coincidence, but shares the same missing filter in code.
      4. **Zero contamination:** **`0` `TRAIN_CORE` rows leaked** (`EnsureNonTrainBgForDisc` populated `HigherDirForTrain`/`HigherPassForTrain` with all Tier 0/1/2 bg boards), **`0` models were fitted**, **`0` protected keys/rows/outcomes were emitted**, and **`T-LOCK` pre == post was bit-identical**. Per `EV-02` gate ("zero consumption differences") and `O-L-2027-01-01-10` (`0` code/build edits), this checkpoint **FAILS CLOSED / HOLDS before `EV-02@0 / base` (`L0` fitting)** until a bounded non-learning `O-S` fix (`OS-PRE-2C`) and clean `EV-02@0 / replay` rerun pass with `0` diffs.
- **Registered coverage, method, tolerances, failure rules / actual tests and denominators:**
  - **Pre- & Post-Replay `T-LOCK` Continuity (`Stello.Trainer.exe blind-audit --checks lock`):** Pre (`t_lock_pre.json`, `0.387167 s` wall / `0.375000 s` CPU) and Post (`t_lock_post.json`, `0.386651 s` wall / `0.406250 s` CPU) `t_lock` blocks verified **100% bit-identical** (`status=verified`, `20/20` entries, `0` mismatches/missing, `ChecksumListSha256 = 5B738F53...`, `PartitionSha256 = 0D985289...` [`67,245` families], `PanelsManifestSha256 = 8933470E...` [`14` panels, `22,150` starts, `0` role violations], `0` intervening corpus writes [unchanged latest-write UTC `2026-12-20T00:08:06.6667865Z` manifests / `2026-12-20T23:28:37.7104336Z` corpus topdir / `2026-12-31T06:34:43.3418768Z` benchmark-results], `9/9` post-run `6/6` REF + `Stello.Trainer.{dll,exe}` + `round0_lock_final.json` immutability PASS).
  - **Three Sequential `ev02-train --mode replay-only` Passes Across `D12..63` (`52/52` stages, `52` updates/pass, `0` oracle diffs):**
    - **Pass 1 — Seed A (`0x57E1102027000001`), `--workers 4`:** outer wall `561.431519 s` (`0.155953` host-h), process CPU `750.109375 s` (`0.208364` core-h), peak working set `10,266,796,032 B` (`9.5617 GiB`).
    - **Pass 2 — Seed A (`0x57E1102027000001`), `--workers 2`:** outer wall `559.841353 s` (`0.155511` host-h), process CPU `730.718750 s` (`0.202977` core-h), peak working set `11,509,698,560 B` (`10.7192 GiB`).
    - **Pass 3 — Seed B (`0x57E1102027000002`), `--workers 4`:** outer wall `562.738515 s` (`0.156316` host-h), process CPU `753.000000 s` (`0.209167` core-h), peak working set `9,734,279,168 B` (`9.0658 GiB`).
    - **Peak RAM margin:** max across all 3 passes **`10.7192 GiB` out of `31.14 GiB` HOST-T RAM (`20.4208 GiB` headroom)**; peak stage size `6,170,678` unique scalars at `D46`.
  - **Bit-Identical Worker-Count & Seed Pre-Shuffle Invariance (`52/52` Stages):**
    - Aggregate pre-shuffle SHA-256 (provisional pre-`OS-PRE-2C`; **identical across all 3 passes & `52/52` stages**): `CCE4BD5ED023DF788B1D9513C73ED3549F3B7AD50B19287787EA23ADB32BFDE1`
    - Seed A aggregate per-update SHA-256 (`w4 == w2` **bit-identical across `52/52` stages**): `CDB19F0D834A340A9C33D5903D447351BB1962FDC8629235BBBA1421EF87B43E` (`OptCfgSha = 802CDEBB...`)
    - Seed B aggregate per-update SHA-256 (distinct from Seed A on **`52/52` stages**): `31E945BF2BDA08934DE7C69E3E2DA188BE7F452347ECC2B8C5AFB06591DACFA2` (`OptCfgSha = 80F490EE...`)
    - *(Note: Once `OS-PRE-2C` removes the 6 leaked `VAL_EARLY_STOP` rows, `PreShuffleConsumptionSha256` and `PerUpdateConsumptionSha256` will change at `D15, D16, D18, D52` and in the aggregate — the new post-`OS-PRE-2C` digests will supersede these provisional digests.)*
  - **Reconciliation vs `SLICE-0-20270101-01` (`52/52` Discs):**
    - **100% Exact `TRAIN_CORE` Match (`52/52` discs):** `287,594,362` bg raw (`2,524` direct excl, `0` pass-cont, `287,591,838` accepted); `12,892,479` deep `.lab` (`25,259` sentinel quar, `2,092` direct excl, `12,865,128` accepted); `409,424` `.sib` groups (`1,221` sentinel + `367` ambiguous quar, `1,335` direct + `7` pass-cont excl, `406,494` accepted); **`276,341,778` active unique scalars** (`276,341,778` step scalar consumptions); **`402,860` unique parents** (`3,634` dup -> `2,398` strict whole-group upgrades + `1,236` ties retaining prior), **`401,234` reliable parents with pairs**, **`1,626` zero-pair groups**, **`18,136,553` reliable pairs**, **`1,794,732.1235` parent-mode pair mass** (vs `1,794,732.1236` `SLICE(0)`, within `1e-4` JSON sum rounding); **`0` zero-update scalar rows**, **`0` zero-update pair consumptions**, **`0` pair-only skipped weights / touches**, **`0` unaccounted rows**, **`0` bad accepted groups**, **`0` exact conflicts**, **`0` unexpected neighbor fills or bg val fallbacks** (`min deep val = 940 @ D12`, `min bg val = 133,666 @ D63`).
    - **Benign diagnostic definition deltas (reconciled, non-blocking):** (a) `FeatureGate` over active whole-group unique parents (`402,860`) yields `FeaturePairActiveWeights(D13) = 9,410` and `ZeroNetDiffPairs = 15` (`D13=1, D15=3`) vs `SLICE(0)`'s append-mode `406,494` (`9,411` and `18`: `D13=2, D15=5`), with `FeaturePairOnlySkippedWeights = 0` in both; (b) `Ev02HostTRunner`'s `SibAsScalarOverlaps = 139,010` / `SibAsScalarUpgrades = 52,253` counts strictly prior `bg`/`.lab` overlaps under weighted `OD-03` `effW` vs `SLICE(0)`'s `163,830` / `63,080` including prior `.sib` overlaps under unit weight (`UniqueScalarSurvivors = 276,341,778` is `52/52` identical).
    - **Blocking `VAL_EARLY_STOP` mismatch:** `361,770` vs `361,764` (`+6` rows at `D15 +2, D16 +2, D18 +1, D52 +1`) — `EV02-REPLAY-DEFECT-01` above.
- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - Sealed blind-safe artifacts under git-ignored `scratch/ev02-additive/EV02-REPLAY-AT0-20270101-01/` (`395,909 B` = `0.377568 MiB <= 32.0 MiB` cap = `0.000369 GiB`; `10/10` valid JSON; blind-safety scan **`0` hits** across all 10 files):
    - `manifest.json` (`25,133 B`, SHA-256 `C66969524D7B6D0FE82B88B46DAD1EBC9401D7A49B1C9B7086DDC882CA3537A2`)
    - `replay_reconciliation.json` (`21,619 B`, SHA-256 `74718A2E1F3BB78301973B0B917FC9A0479A1470E93B1249F7A4649C191AC3A8`)
    - `replay_seedA_w4.json` (`111,746 B`, SHA-256 `C884593BF81E2372A4ADFBB46E63ED66FFC931B6963AE45503646A81484CEAC0`)
    - `replay_seedA_w2.json` (`111,743 B`, SHA-256 `62E83069F32C7A0D5109B9B60D72A3D2B2745F7EAA46F26EEDB21B356E7203B6`)
    - `replay_seedB_w4.json` (`111,763 B`, SHA-256 `B77429C9BE5D907F1D466F4C4C23A198242EE56458571CE6323B50979736B59B`)
    - `timing_seedA_w4.json` (`565 B`, `9A69C548...`), `timing_seedA_w2.json` (`558 B`, `3E3FD2B5...`), `timing_seedB_w4.json` (`558 B`, `C503C2A7...`), `t_lock_pre.json` (`6,112 B`, `5310AA0E...`), `t_lock_post.json` (`6,112 B`, `DEF4545F...`).
  - Explicit absences / not run: `EV-02@0 / restart`, `base` (`L0`), `additive` (`L+`), `EV-03/04`, calibration, match scoring, oracle solves, source edits, builds, corpus writes, git commits/pushes. Zero invalidations to `SLICE-0-20270101-01` or any upstream sealed control; provisional `EV02-REPLAY-AT0-20270101-01` digests are held/non-passing pending `OS-PRE-2C`.
- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - Measured `EV-02@0 / replay` debit (`O-L-2027-01-01-10` + `O-T-2027-01-01-11`; all 5 `Stello.Trainer.exe` invocations summed: `0.387167 + 561.431519 + 559.841353 + 562.738515 + 0.386651 = 1,684.785205 s` outer wall; `0.375000 + 750.109375 + 730.718750 + 753.000000 + 0.406250 = 2,234.609375 s` CPU [`2,088.609375 s` user + `146.000000 s` privileged]):
    - **`0.467996` host-h** (`<= 1.50` ceiling; 3 replay passes alone `0.467781`), **`0.620725` CPU core-h** (`<= 8.0` ceiling; 3 replay passes alone `0.620508`), **`0.0` GPU-h** (`<= 0`), **`0.000369 GiB` (`0.377568 MiB <= 32.0 MiB`) local scratch**, **`0` trajectory games**, **`0` label attempts**, **`0` parent attempts**, **`0` acquisition slots spent**.
  - Global `L07-CAP` (`LEDGER-L07-20270101-01`, before: `117.836527` host-h / `950.107306` core-h / `60.0` GPU-h / `31.986228 GiB` scratch / `100,000` games / `1,963,608` labels / `50,000` parents; cumulative used after: `2.631469` / `10.513419` / `0.0` / `0.014141` / `0` / `36,392` / `0`):
    - **Remaining after `EV-02@0 / replay`:** **`117.368531` host-h, `949.486581` CPU core-h, `60.0` GPU-h, `31.985859 GiB` scratch, `100,000` trajectory games, `1,963,608` label attempts, `50,000` parent attempts**.
  - Global slots unused (all unchanged): **`2/2` acquisitions, `1/1` proposed teacher switch (`EV-07`), `1/1` distinguishing check (`EV-05`, bypassed at `@0`), `1/1` early contrast (`CTL-06`, bypassed at `@0`), `1/1` dependent contrast (`INT-04`), `1/1` native confirmation look (`INT-07`)**.
  - Protected inventory untouched (`0` debited, `0` accessed): `21,250` reserve + `86` `MPC_*_CONFIRM` + `1,417` `TEST_SEALED` = `22,753` protected families.
  - Last good / rollback tuple (`LAST`, intact): Incumbent `A` (`6840E3C0...`) + `REF-20270101-01` + `BASE-20270101-01` + `INV-20270101-01` + `STREAM-20270101-01` + `QUOTE-0-20270101-01` + `EARLY-0-20270101-01` + `EV01-FREEZE-AT0-20270101-01` + `SLICE-0-20270101-01`.
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`EV-02@0 / replay` (`EV02-REPLAY-AT0-20270101-01`) — `FAIL_CLOSED_HOLD` ON `EV02-REPLAY-DEFECT-01` (`+6` LEAKED `VAL_EARLY_STOP` ROWS AT `D15 +2, D16 +2, D18 +1, D52 +1`: `361,770` vs `361,764` IN `SLICE-0-20270101-01`; `TRAIN_CORE` `52/52` EXACT MATCH; WORKER-COUNT & SEED PRE-SHUFFLE INVARIANCE `52/52` BIT-IDENTICAL; PEAK RAM `10.72 / 31.14 GiB`; `T-LOCK` PRE == POST BIT-IDENTICAL; ZERO MODELS FITTED; ZERO CORPUS WRITES)**.
  - Required remediation & next eligible actions:
    1. Separate bounded non-learning **`O-S`** follow-up (**`OS-PRE-2C`**) on `HOST-S` to fix `EV02-REPLAY-DEFECT-01` in `Stello.Net/tools/Stello.Trainer/Ev02HostTRunner.cs` (retain `HigherDirForValEs`/`HigherPassForValEs` in `NonTrainBgCacheEntry`, filter `VAL_EARLY_STOP` deep `D12..58` and bg `D59..63` in `BuildDiscStageStream`, add synthetic regression test planting Tier 0/1/2 bg collisions into `new-validation-dXX.lab` and `validation-dXX.bin`, rebuild & verify `0` warnings/errors).
    2. Re-run **`EV-02@0 / replay`** on `HOST-T` under a fresh bounded `O-T` + `O-L` run ID (`EV02-REPLAY-AT0-20270101-02`) to seal zero-diff `VAL_EARLY_STOP` (`361,764`) + `TRAIN_CORE` (`276,341,778`) pre-shuffle and per-update digests before entering **`EV-02@0 / base`** (`L0` fitting). *(Note: `EV-02@0 / restart` runs against a tiny synthetic reference with zero corpus access and is unaffected if scheduled independently.)*
  - Owner stop: requires separate owner request and bounded `O-S` approval for `OS-PRE-2C` (and fresh `O-T` + `O-L` for the clean `EV-02@0 / replay` rerun). Stopped at the `EV-02@0 / replay` checkpoint handoff.


---

## OS-PRE-2C (`OS-PRE-2C-EV02-VAL-EXCL-FIX-20270101-01`) — Non-Learning Source Tooling Follow-Up: Fix `EV02-REPLAY-DEFECT-01` (`VAL_EARLY_STOP` Tier 0/1/2 Non-Train Background Exclusions) — 2027-01-02 — HOST-S (= HOST-T)

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `OS-PRE-2C` / `ev02-val-excl-fix` / `OS-PRE-2C-EV02-VAL-EXCL-FIX-20270101-01` (non-learning source tooling follow-up on `HOST-S (= HOST-T)`, synthetic-only verification, **`0` `Training data/` reads or writes**, **`0` `L07-CAP` debit**).
  - Pre-append findings: `Plans/stello-8-development-findings.md` (`576,812 B`, SHA-256 `4F957AB5287CE22C6725AC7CFFA1D828C15315185FA27FDB93978C9ED1240F40`).
  - Sealed `EV-02@0 / replay` `FAIL-CLOSED HOLD` record (`EV02-REPLAY-AT0-20270101-01`):
    - `scratch/ev02-additive/EV02-REPLAY-AT0-20270101-01/manifest.json` (`25,133 B`, SHA-256 `C66969524D7B6D0FE82B88B46DAD1EBC9401D7A49B1C9B7086DDC882CA3537A2`)
    - `scratch/ev02-additive/EV02-REPLAY-AT0-20270101-01/replay_reconciliation.json` (`21,619 B`, SHA-256 `74718A2E1F3BB78301973B0B917FC9A0479A1470E93B1249F7A4649C191AC3A8`)
  - Sealed parent `OS-PRE-2B` runner (`OS-PRE-2B-EV02-RUNNER-20270101-01`):
    - `scratch/ev02-additive/OS-PRE-2B-EV02-RUNNER-20270101-01/manifest.json` (`13,166 B`, SHA-256 `BA9E04A91CB7E9BDAC3FF4DC4385E1962D6562A9941A68CCFD1209B3FE5115DD`)
    - Pre-edit `Stello.Trainer.dll` (`2,321,408 B`, SHA-256 `7896892C1E8DC0435A9C6B4FCEAFBF4879E1DC388C351F471B656DAA5004ACD3`)
    - Pre-edit `Stello.Trainer.exe` (`162,816 B`, SHA-256 `E5A7588FD33C829286B4AE89EC7D188EA5AE81BCA09ABA665AFB1CEE44C924A3`)
  - Sealed `SLICE(0)` (`SLICE-0-20270101-01` / `EV01-RECON-AT0-20270101-01`):
    - `scratch/ev01-slice/EV01-RECON-AT0-20270101-01/slice0.json` (`29,159 B`, SHA-256 `350DDA2C7348E23650F2EE72DC3B3F1DDEC3D0779798E65437954DF39A716352`)
    - `scratch/ev01-slice/EV01-RECON-AT0-20270101-01/manifest.json` (`11,991 B`, SHA-256 `784446F49AC37B9C68DA61B9E789B36F8D8B8CA3A3A4A868DC53AA32930A7FAD`)
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Start approval: `START-2027-01-01-01` (carried forward); non-learning source tooling approval: **`O-S-2027-01-01-27`**.
  - Pin: `git HEAD` `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`, `external/GameShell` `788d2d395d8282ce0ead7dc52d936f468bbab4b3`; `6/6` REF binaries verified bit-for-bit immutable pre- and post-build (`bx_dll` `29031377...`, `clang-release` `29031377...`, `windows-ffi` `533BA83A...`, `wasm-st` `F1B0AB84...`, `wasm-mt` `1ED3AF54...`, Incumbent `A` `6840E3C0...`).
  - Authorized files touched (`0` out-of-scope edits; `StreamConsumptionReplay.cs`, `Ev02DeterministicOptimizer.cs`, `Ev02AdditiveModels.cs`, `TrainerProgram.cs` re-verified unchanged; `0` `Stello.Cpp` / `Stello.Engine` / `Stello.Benchmark` / `stello-eval.bin` edits; `0` commits or pushes):
    - `Stello.Net/tools/Stello.Trainer/Ev02HostTRunner.cs` (`152,367 B`, SHA-256 `266F83E387491AF54CB7BF372B7B69E336534D8C701E2D21B1EF455107393EC9`):
      - Retained `HigherDirForValEs` and `HigherPassForValEs` on `NonTrainBgCacheEntry` (populated by `StreamConsumptionReplay.ProcessNonTrainBgAtDisc` with Tier 0/2 panel starts + Tier 0 `test-dXX.bin` + Tier 0/1 `mpc-dXX.bin` + Tier 2 `val_dev_exact-dXX.bin` + Tier 2 `val_dev_play-dXX.bin`, direct D4 and pass-continuation partners).
      - In `BuildDiscStageStream`, applied `bgD.HigherDirForValEs` / `bgD.HigherPassForValEs` to: (a) `ctx.PreDeepVal.LabRowsByD[d]` for `D12..58` (`deep_val_dedup`) BEFORE `ReplayScalarStream` using sequential post-exclusion `OriginalRowIdx = vCands.Count` (matching `StreamConsumptionReplay.cs` line 3253 100% identically), AND (b) `validation-d{59..63}.bin` for `D59..63` (`bg_only_val_expected_D59_63`) with strict `RoleManifestMismatch` check and exact row accounting assertion against `bgD.Result.ValEsBgAccepted` / `bgD.Result.ValEsBgExcl`.
      - Added optional trailing schema-compatible field `ValEarlyStopExcludedByHigherTierBg = 0` to `Ev02HostTStageReport` (populated from `DiscCounters.ValExclHigherBg`). Kept `ComputeHostTDiscPreShuffleSha256`'s header format and all `TRAIN_CORE` logic 100% unchanged.
      - Extended `Ev02SyntheticHostTFixture` with D4-rotated Tier 0 (`test-dXX.bin`) and Tier 2 (`val_dev_exact-dXX.bin`) background collisions planted into `new-validation-d{14,15}.lab` and `validation-d{14,15,59}.bin`, including a materialized bg-only `D59` disc (all 6 required bg prefixes, no deep shards).
    - `Stello.Net/tools/Stello.Trainer/Ev02Command.cs` (`46,097 B`, SHA-256 `11C25ADBD18A43E18CE5653D6B5C3DEB3ED0F35E9A9656D9B0F6502CC2199753`): updated `--emit-synthetic-host-t` metadata from `discs = { 14, 15 }` to `discs = { 14, 15, 59 }`.
    - `Stello.Net/Egaroucid.Engine.Tests/Ev02ToolsTests.cs` (`41,211 B`, SHA-256 `AAE91EBF5AA6BFF0895FBC4D5F2EF758D332D472A0BA77B0491DA9864962483C`): added `ValEarlyStopRows == 2` / `ValEarlyStopExcludedByHigherTierBg == 2` assertions to existing `Ev02HostTRunner_ReplayOnly_*` test and added dedicated `Ev02HostTRunner_ValEarlyStop_ExcludesTier0AndTier2NonTrainBgCollisionsOnDeepAndBgDiscs` covering `D14,15` deep + `D59` bg, `--workers 1` vs `4` bit-identical invariance, and zero-leak fail-closed `EmptyRequiredCell` proofs when only the 2 colliding rows remain in `new-validation-d14.lab` or `validation-d59.bin`.
  - **Audit findings documented (verified against `StreamConsumptionReplay.cs`):**
    1. *`PreloadAndVerifyDeepValEarlyStop` Tier 3 `TRAIN_CORE` feed (`deepValDirTrain`/`deepValPassTrain`):* **100% exact and conservative** — `AddTrainTier3` is invoked on EVERY raw `VAL_EARLY_STOP` `.lab` board, `.sib` child, and exhaustively reconstructed candidate parent BEFORE checking `higherDirValEsByD`/`higherPassValEsByD`, so `deepValDirTrain`/`deepValPassTrain` are completely independent of `dummyValDir`/`dummyValPass`. Any board excluded from `VAL_EARLY_STOP` by Tier 0/1/2 non-train bg is already in `bgD.HigherDirForTrain`/`bgD.HigherPassForTrain`. `TRAIN_CORE` remains 100% unchanged.
    2. *Pass-continuation & `D11` parent-disc edge cases on `VAL_EARLY_STOP`:* `ProcessNonTrainBgAtDisc` populates both `HigherDirForValEs` and `HigherPassForValEs` via symmetric `LineageVerification.TryGetPassContinuationPartner` across all `test`, `mpc`, `val_dev_exact`, `val_dev_play` boards. `dummyValDir[11]`/`dummyValPass[11]` are valid 65-element array slots for `D12` parent `D11`; panels are ply-8 `D12+`; `EV-02` early stopping consumes strictly scalar `VAL_EARLY_STOP` rows matching `StreamConsumptionReplay`'s `ValEsDeepLabDedupUnique` (`D12..58`) and `ValEsBgAccepted` (`D59..63`) on every single row.
  - Updated `Stello.Trainer` Release binaries:
    - **New `Stello.Trainer.dll`:** `2,323,968 B`, SHA-256 `96EC29C685E1E7681D677CDFA5FD61F1AD97351CBF5FF126E6FC5DB46F9B8F68`
    - **New `Stello.Trainer.exe`:** `162,816 B`, SHA-256 `E5A7588FD33C829286B4AE89EC7D188EA5AE81BCA09ABA665AFB1CEE44C924A3`
- **Registered coverage, method, tolerances, failure rules / actual tests and denominators:**
  - Build: `dotnet build Stello.Net\Stello.Net.slnx -c Release -warnaserror -p:StelloWasmThreads=required` -> **PASS (`0` warnings, `0` errors, `18` projects, `7.87 s`)**.
  - `Stello.Engine.Tests`: **593/593 PASS (`0` fail, `0` skip, `12 s`)**.
  - `Egaroucid.Engine.Tests` (filtered `Ev02ToolsTests|Ctl04|Ctl05`): **45/45 PASS (`0` fail, `0` skip, `12 s`)** (`Stello.Ggs.Tests` excluded per approval).
  - End-to-end synthetic HOST-T-layout CLI rehearsals (`0` `Training data/` access):
    - `ev02-train --mode replay-only` (`--workers 1` vs `--workers 4`, `--discs 14,15,59`, `12` updates): **bit-identical** aggregate pre-shuffle SHA-256 `C6C833B06CF954F63F6DCB3E7258E779D8CBB3EB01E24ABF5E2DD5DF6281A89E` & per-update SHA-256 `3F38B89CFF63D2C47007CFD8D646117A0BF5072B849BF81AAA3ADC412E04871D`; `ValEarlyStopRows = [2, 2, 2]`, `ValEarlyStopExcludedByHigherTierBg = [2, 2, 2]`, `BgExcludedDirect = [1, 1, 1]`, `UniqueScalarSurvivors = [14, 18, 3]` across `D14/D15` (`deep_val_dedup`) and `D59` (`bg_only_val_expected_D59_63`).
    - `ev02-train --mode l0` uninterrupted vs 3-segment resumed (`2 + 4 + 2 == 8` updates, `resumes=2`, `--discs 14,15`): **bit-identical** to `OS-PRE-2B` (`l0.bin` `37,501 B` `2708CF56...`, `l0.l0raw` `318 B` `7B9A2FFA...`, `l0.float.ckpt` `5,124,912 B` `0DEDFFF6...`, pre-shuffle `5E2B6F26...`, per-update `A2DA549F...`, `0` oracle diffs, D4 verified) confirming clean `VAL_EARLY_STOP` rows are unaffected while collisions are stripped.
    - `ev02-train --mode lplus-refit` vs `--mode lplus-f16` (`Q=16`) from frozen `l0.bin`: matched `8/8` updates, **bit-identical** pre-shuffle (`5E2B6F26...`) & per-update (`7A302A5A...`) SHA-256, `0`-tick fold parity verified, `0` oracle diffs (`lplus_refit.bin` `2708CF56...`, `lplus_f16.res` `5AA47E60...`, `lplus_f16.folded.bin` `C79F8DA1...`).
    - `ev02-eval` on synthetic certified anchor panel (`4` roots, `4` families): `lplus_refit` `h2=4.5000`, `lplus_f16` standalone `h2=7.7500` == folded `h2=7.7500` (`delta=0.00`), **`0/0/0` integer oracle diffs**.
    - Negative fail-closed CLI matrix: **21/21 rejected** (exit `1`, typed `StreamFaultCode`, `0` missed defects — all 19 `OS-PRE-2B` cases plus `CLI-N20` deep `D14` all-colliding `VAL_EARLY_STOP` -> `EmptyRequiredCell` and `CLI-N21` bg `D59` all-colliding `VAL_EARLY_STOP` -> `EmptyRequiredCell`).
    - Regressions: `ev02-rehearse --mode synthetic` **14/14 PASS**, `ctl04-faults` **76/76 PASS**, `ctl04-stream --mode synthetic` **23/23 PASS**, `ctl05-support-join --mode synthetic` **12/12 PASS**.
  - `6/6` REF binaries re-verified bit-for-bit immutable post-build.
- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - Sealed blind-safe output directory `scratch/ev02-additive/OS-PRE-2C-EV02-VAL-EXCL-FIX-20270101-01/` (`40,489 B` = `0.038613 MiB <= 32 MiB`, `4/4` valid JSON, `0` blind-safety hits):
    - `manifest.json` (`15,157 B`, SHA-256 `542EB0B28D01AD1B3F1D9EB3ED02AB82E61475113FD917F9042B4A7C9D612F8C`)
    - `ev02_val_excl_fix_synthetic_rehearsal.json` (`11,494 B`, SHA-256 `D5B8D96CEF81096D396B67BA7A38EAB4D4CF33C8E7AA0C2EAC360B3B6DC1E448`)
    - `ev02_val_excl_fix_cli_negative_rehearsal.json` (`8,700 B`, SHA-256 `9A7E56D97F8946734E667A3D70AE4A0EE91323FCCB88DD899E879724A8CE800E`)
    - `test_and_build_summary.json` (`5,138 B`, SHA-256 `FDE5D975FF61AF48C194163B990D69018129D1DBCCBF77E3AD78D6ABE2420312`)
  - Explicit absences / not run: `EV-02@0` (replay, restart, base, or additive), `EV-03/04`, `Training data/` reads/writes (`0`), real corpus fitting, calibration, match scoring, oracle solves, production engine/search/eval edits, git commits/pushes. Zero `OS-PRE-2C` faults; zero invalidations to `SLICE-0-20270101-01` or any upstream sealed control.
- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - Non-learning `O-S-2027-01-01-27` scratch: `40,489 B` (`<= 32 MiB` ceiling); **`0` `L07-CAP` debit**.
  - Global `L07-CAP` (`LEDGER-L07-20270101-01`, unchanged): remaining **`117.368531` host-h, `949.486581` CPU core-h, `60.0` GPU-h, `31.985859 GiB` scratch, `100,000` trajectory games, `1,963,608` label attempts, `50,000` parent attempts**; all global slots unused.
  - Last good tuple (unchanged): `A` (`6840E3C0...`) + `REF-20270101-01` + `BASE-20270101-01` + `INV-20270101-01` + `STREAM-20270101-01` + `QUOTE-0-20270101-01` + `EARLY-0-20270101-01` + `EV01-FREEZE-AT0-20270101-01` + `SLICE-0-20270101-01`.
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`OS-PRE-2C` EXITED — `OS-PRE-2C-EV02-VAL-EXCL-FIX-20270101-01` SEALED (`EV02-REPLAY-DEFECT-01` FIXED, SYNTHETIC-ONLY VERIFIED, `0` WARNINGS/ERRORS, `0` `Training data/` ACCESS, `0` `L07-CAP` DEBIT, `6/6` REF BINARIES IMMUTABLE)**.
  - Eligible next unit: fresh **`EV-02@0 / replay` rerun** on `HOST-T` (e.g., `EV02-REPLAY-AT0-20270101-02`) bound to `SLICE-0-20270101-01` and the new `Stello.Trainer` binaries above to seal zero-diff `VAL_EARLY_STOP` (`361,764` deep `D12..58` + `685,085` bg `D59..63`) and `TRAIN_CORE` (`276,341,778`) pre-shuffle and per-update digests before starting `EV-02@0 / base` (`L0` fitting). *(NOT run here.)*
  - Owner stop: requires separate owner request and fresh bounded `O-T` + `O-L` approvals before re-running `EV-02@0 / replay`. Stopped at the `OS-PRE-2C` handoff.

---

## EV-02@0 / replay (`EV02-REPLAY-AT0-20270101-02`) — Clean Post-`OS-PRE-2C` Stream & Per-Update Replay Rerun on HOST-T (`PASS`, `0` Diffs vs `SLICE-0-20270101-01`, `EV02-REPLAY-DEFECT-01` Resolved) — 2027-01-02 — HOST-T (= HOST-S)

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `EV-02@0` (Additive controls) / checkpoint **`replay` rerun** (checkpoint 1 of 4; `restart`, `base` [`L0`], `additive` [`L+`], `EV-03/04`, calibration, match scoring, oracle solves, source/code/build edits, corpus writes, and git commits/pushes **NOT run**) / Run & Artifact ID **`EV02-REPLAY-AT0-20270101-02`** (supersedes prior `FAIL-CLOSED HOLD` run `EV02-REPLAY-AT0-20270101-01`).
  - Finite work keys (`replay` rerun): `prereq-ref-trainer-lock-reverify-and-idle-check`, `pre-replay-t-lock-continuity-check`, `seed-a-w4-vs-w2-worker-invariance-replay`, `seed-b-w4-pre-shuffle-invariance-and-per-update-pin`, `slice0-and-prior-01-52-disc-reconciliation`, `post-replay-t-lock-and-ref-immutability-check`, `ledger-l07-cap-debit-seal-and-handoff`.
  - Parent & sealed prerequisites re-verified pre-run (`18/18` checks: git pin + submodule + `.gitignore` + `15/15` exact byte & SHA-256 matches before any corpus access):
    - Git `HEAD = bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`, submodule `external/GameShell = 788d2d395d8282ce0ead7dc52d936f468bbab4b3`, `scratch/` git-ignored (`.gitignore:399`).
    - Pre-append `Plans/stello-8-development-findings.md`: `589,252 B`, SHA-256 `95FD4020E82CAEA5119FC50C1034F9574D5249BF832CF3FF08FB33EBB6BAA346`.
    - Sealed `OS-PRE-2C` fix & verified Trainer binaries (`OS-PRE-2C-EV02-VAL-EXCL-FIX-20270101-01`): `manifest.json` (`15,157 B`, `542EB0B28D01AD1B3F1D9EB3ED02AB82E61475113FD917F9042B4A7C9D612F8C`), `Stello.Trainer.dll` (`2,323,968 B`, `96EC29C685E1E7681D677CDFA5FD61F1AD97351CBF5FF126E6FC5DB46F9B8F68`), `Stello.Trainer.exe` (`162,816 B`, `E5A7588FD33C829286B4AE89EC7D188EA5AE81BCA09ABA665AFB1CEE44C924A3`).
    - Prior `EV-02@0 / replay` `FAIL-CLOSED HOLD` record (`EV02-REPLAY-AT0-20270101-01`): `manifest.json` (`25,133 B`, `C66969524D7B6D0FE82B88B46DAD1EBC9401D7A49B1C9B7086DDC882CA3537A2`), `replay_reconciliation.json` (`21,619 B`, `74718A2E1F3BB78301973B0B917FC9A0479A1470E93B1249F7A4649C191AC3A8`).
    - Sealed `SLICE(0)` (`SLICE-0-20270101-01` / `EV01-RECON-AT0-20270101-01`): `slice0.json` (`29,159 B`, `350DDA2C7348E23650F2EE72DC3B3F1DDEC3D0779798E65437954DF39A716352`), `manifest.json` (`11,991 B`, `784446F49AC37B9C68DA61B9E789B36F8D8B8CA3A3A4A868DC53AA32930A7FAD`).
    - Signed pre-results `@0` lock (`OD-01..OD-04`): `round0_lock_final.json` (`7,142 B`, `675D15E6586A4FFB2EF5BC4655021A2B9E1BF2F91D8680A0426EA7D12CF972F6`).
    - `6/6` `REF` binaries verified bit-for-bit immutable pre- and post-run (`bx_dll` `29031377...`, `clang-release` `29031377...`, `windows-ffi` `533BA83A...`, `wasm-st` `F1B0AB84...`, `wasm-mt` `1ED3AF54...`, Incumbent `A` `6840E3C0...`).
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Approvals: `START-2027-01-01-01` (carried forward); custodian read-only access **`O-T-2027-01-01-12`** (pre-/post-replay `blind-audit --checks lock` + read-only `ev02-train --mode replay-only` across attested non-protected `SLICE-0-20270101-01` views + blind-exclusion sets on `HOST-T`; owner attests zero intervening access/modification since `EV02-REPLAY-AT0-20270101-01`; `0` corpus writes; `0` protected scoring/emission); learning checkpoint **`O-L-2027-01-01-11`** (`EV-02@0 / replay` rerun only under locked `OD-03` flags and paired seeds; ceilings `<= 1.50` learning host-h, `<= 8.0` CPU core-h, `0` GPU-h, `<= 32 MiB` local scratch under `scratch/ev02-additive/EV02-REPLAY-AT0-20270101-02/`, `0` trajectory games, `0` label/parent attempts, `0` acquisition slots, `0` code/build edits, `0` commits/pushes).
  - Host (`HOST-T = HOST-S`) idle pre-run: AMD Ryzen 7 7800X3D `8C/16T` non-hybrid (`1.49%` CPU load, `0` competing heavy workloads), `25.18 / 31.14 GiB` RAM free, `328.50 / 509.11 GiB` free on `C:`, Windows 11 Home `10.0.26300`, High Performance (`8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c`).
  - Active locked `OD-03` replay flags (identical to `-01`): `D12..63` (stages `7..58` of `60`, `u = 16`, `stello16` + 2D mobility), `--max-per-discs 10000000 --smooth 0 --dedup best --pair-focus-norm parent --bg-weight 1.0 --dir-weights 4;4;8;8 --exact-weight 8.0 --close-weight 0.5 --pair-weight 1.0 --pair-min-gap 1.0 --pair-focus 1.0 --clip-pred 64.0 --train-role TRAIN_CORE --val-role VAL_EARLY_STOP --updates 1`; `StreamConfigDigestSha256 = 525626B888EBC575831DE9D2CCF5A5D843B1E5087793832E09CF0D9F9D8D6ABC`.
  - **Evidence & counterevidence — `EV02-REPLAY-DEFECT-01` CONFIRMED RESOLVED WITH ZERO DIFFS:**
    - Every single disc `D12..63` (`52/52`) now reconciles with **`0` diffs** against `SLICE-0-20270101-01` across both `TRAIN_CORE` and `VAL_EARLY_STOP`.
    - `D12..58` deep `VAL_EARLY_STOP` = **`361,764`** (`0` leaked rows; exact `6` formerly leaked rows stripped via `ValEarlyStopExcludedByHigherTierBg`: **`D15` (`7,722 -> 7,720`, `excl=2`), `D16` (`7,753 -> 7,751`, `excl=2`), `D18` (`7,840 -> 7,839`, `excl=1`), `D52` (`7,981 -> 7,980`, `excl=1`)**).
    - `D59..63` bg `VAL_EARLY_STOP` = **`685,085`** (`0` leaked rows; `ValEarlyStopExcludedByHigherTierBg = 0`).
    - All **`48/48` unaffected discs** preserve **bit-identical** `PreShuffleConsumptionSha256` AND `PerUpdateConsumptionSha256` (both Seed A and Seed B) vs `EV02-REPLAY-AT0-20270101-01`, while only `D15, D16, D18, D52` and the aggregate digests updated cleanly.
    - Counterevidence / caveats: `EV-02@0 / replay` verifies consumption stream integrity, exclusions, worker-count invariance, and paired-seed shuffling only — it does **not** fit any model, run the `EV-02@0 / restart` optimizer test, or measure downstream anchor regret. Benign diagnostic definition deltas (`FeatureGate` active vs append; `SibAsScalarOverlaps` scope) remain reconciled as documented in `-01`.
- **Registered coverage, method, tolerances, failure rules / actual tests and denominators:**
  - **Pre- & Post-Replay `T-LOCK` Continuity (`Stello.Trainer.exe blind-audit --checks lock`):** Pre (`t_lock_pre.json`, `0.387414 s` wall / `0.375000 s` CPU) and Post (`t_lock_post.json`, `0.382008 s` wall / `0.375000 s` CPU) `t_lock` blocks verified **100% bit-identical** (`status=verified`, `20/20` entries, `0` mismatches/missing, `ChecksumListSha256 = 5B738F53...`, `PartitionSha256 = 0D985289...` [`67,245` families], `PanelsManifestSha256 = 8933470E...` [`14` panels, `22,150` starts, `0` role violations], `0` intervening corpus writes [unchanged latest-write UTC `2026-12-20T00:08:06.6667865Z` manifests / `2026-12-20T23:28:37.7104336Z` corpus topdir / `2026-12-31T06:34:43.3418768Z` benchmark-results], `15/15` post-run prerequisite + `6/6` REF + `Stello.Trainer.{dll,exe}` immutability PASS).
  - **Three Sequential `ev02-train --mode replay-only` Passes Across `D12..63` (`52/52` stages, `52` updates/pass, `0` oracle diffs):**
    - **Pass 1 — Seed A (`0x57E1102027000001`), `--workers 4`:** outer wall `565.741943 s` (`0.157151` host-h), process CPU `751.015625 s` (`0.208615` core-h; `691.515625 s` user + `59.500000 s` priv), peak working set `11,214,766,080 B` (`10.4446 GiB`).
    - **Pass 2 — Seed A (`0x57E1102027000001`), `--workers 2`:** outer wall `555.633138 s` (`0.154343` host-h), process CPU `752.890625 s` (`0.209136` core-h; `701.078125 s` user + `51.812500 s` priv), peak working set `11,031,121,920 B` (`10.2735 GiB`).
    - **Pass 3 — Seed B (`0x57E1102027000002`), `--workers 4`:** outer wall `558.708250 s` (`0.155197` host-h), process CPU `747.406250 s` (`0.207613` core-h; `699.968750 s` user + `47.437500 s` priv), peak working set `10,620,604,416 B` (`9.8912 GiB`).
    - **Peak RAM margin:** max across all 3 passes **`10.4446 GiB` out of `31.14 GiB` HOST-T RAM (`20.6954 GiB` headroom)**; peak stage size `6,170,678` unique scalars at `D46`.
  - **Sealed Canonical `EV-02@0` Replay Digests (`52/52` Stages, Bit-Identical Worker & Seed Pre-Shuffle Invariance):**
    - **Canonical Aggregate Pre-Shuffle SHA-256 (identical across all 3 passes & `52/52` stages):** `80FDC9792725ABE4C0ED332A64979AC8B00307979F49C8CCA89435AF77E5A8A8`
    - **Canonical Seed A Aggregate Per-Update SHA-256 (`w4 == w2` bit-identical across `52/52` stages):** `FFCC718B71A8376173373EEB608FDA52DDAC06F2EDCB2BF06FAD07F58879D2EE` (`OptCfgSha = 802CDEBBFD02A4D1633CE1E7A4DA03F0ADC1CEFA7B60D057AA3A83BCF40618C0`)
    - **Canonical Seed B Aggregate Per-Update SHA-256 (distinct from Seed A on `52/52` stages):** `0F13E7D6CF0B2A8C05F2859F3E5D4CB2492FD968CB1CD93661E389832F61C92C` (`OptCfgSha = 80F490EE4FC9778CB38033FBC461E8CBC08E588FDAE13A9ECBA8381AC5A4DCD4`)
    - Cross-pass deterministic count mismatches: **`0`**.
  - **Strict `52/52` Reconciliation vs `SLICE-0-20270101-01`:**
    - **`TRAIN_CORE` (`0` per-disc field diffs across `52/52` discs):** `287,594,362` bg raw (`2,524` direct excl, `0` pass-cont, `287,591,838` accepted); `12,892,479` deep `.lab` (`25,259` sentinel quar, `2,092` direct excl, `12,865,128` accepted); `409,424` `.sib` groups (`1,221` sentinel + `367` ambiguous quar, `1,335` direct + `7` pass-cont excl, `406,494` accepted); **`276,341,778` active unique scalars** (`276,341,778` step scalar consumptions); **`402,860` unique parents** (`3,634` dup -> `2,398` strict whole-group upgrades + `1,236` ties retaining prior), **`401,234` reliable parents with pairs**, **`1,626` zero-pair groups**, **`18,136,553` reliable pairs**, **`1,794,732.1235` parent-mode pair mass** (`max` per-disc abs diff vs `SLICE(0)` JSON `0.000050`); **`0` zero-update scalar rows**, **`0` zero-update pair consumptions**, **`0` pair-only skipped weights / touches**, **`0` unaccounted rows**, **`0` bad accepted groups**, **`0` exact conflicts**, **`0` unexpected neighbor fills or bg val fallbacks**.
    - **`VAL_EARLY_STOP` (`0` per-disc diffs across `52/52` discs):** **`361,764`** deep `D12..58` (`min = 940 @ D12`, `ValEarlyStopExcludedByHigherTierBg = 6` at `D15 +2, D16 +2, D18 +1, D52 +1`, `0` leaked rows); **`685,085`** bg `D59..63` (`min = 133,666 @ D63`, `ValEarlyStopExcludedByHigherTierBg = 0`, `0` leaked rows).
- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - Sealed blind-safe artifacts under git-ignored `scratch/ev02-additive/EV02-REPLAY-AT0-20270101-02/` (`412,482 B` = `0.393373 MiB <= 32.0 MiB` cap = `0.000384 GiB`; `10/10` valid JSON; blind-safety scan **`0` hits** across all 10 files):
    - `manifest.json` (`27,323 B`, SHA-256 `8E71BABC3BA3875E8C3B42F4DA3FF02B2FBD3989AE7B068BA49DD6B98ABA8219`)
    - `replay_reconciliation.json` (`28,503 B`, SHA-256 `04ED6742F302FB78F0A1CA187D565169FBFE5A07626E1F8F29258266C8A101A7`)
    - `replay_seedA_w4.json` (`114,251 B`, SHA-256 `DB7463E3F5F4BBF872FEA82D1E2A6E38069FE36C3B64D2848F292A4BD02C3161`)
    - `replay_seedA_w2.json` (`114,243 B`, SHA-256 `2FC55FE37D9FFB82EB2D4A0CEEFE33E3C116D74E479C9F97248564D20BF61170`)
    - `replay_seedB_w4.json` (`114,250 B`, SHA-256 `3CB6F2F706E4455A7BC1CDDD35F11764EEC7AAC7A09DCF379C73F5178E32EACE`)
    - `timing_seedA_w4.json` (`562 B`, `A96ABEAF...`), `timing_seedA_w2.json` (`565 B`, `7EB4738A...`), `timing_seedB_w4.json` (`561 B`, `31CC1542...`), `t_lock_pre.json` (`6,112 B`, `24DB15E8...`), `t_lock_post.json` (`6,112 B`, `A298CC58...`).
  - Explicit absences / not run: `EV-02@0 / restart`, `base` (`L0`), `additive` (`L+`), `EV-03/04`, calibration, match scoring, oracle solves, source/code/build edits, corpus writes, git commits/pushes. Zero faults; zero invalidations to `SLICE-0-20270101-01` or any upstream sealed control; supersedes prior `FAIL-CLOSED HOLD` run `EV02-REPLAY-AT0-20270101-01`.
- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - Measured `EV-02@0 / replay` rerun debit (`O-L-2027-01-01-11` + `O-T-2027-01-01-12`; all 5 `Stello.Trainer.exe` invocations summed: `0.387414 + 565.741943 + 555.633138 + 558.708250 + 0.382008 = 1,680.852753 s` outer wall; `0.375000 + 751.015625 + 752.890625 + 747.406250 + 0.375000 = 2,252.062500 s` CPU [`2,093.203125 s` user + `158.859375 s` privileged]):
    - **`0.466904` host-h** (`<= 1.50` ceiling; 3 replay passes alone `0.466690`), **`0.625573` CPU core-h** (`<= 8.0` ceiling; 3 replay passes alone `0.625365`), **`0.0` GPU-h** (`<= 0`), **`0.000384 GiB` (`0.393373 MiB <= 32.0 MiB`) local scratch**, **`0` trajectory games**, **`0` label attempts**, **`0` parent attempts**, **`0` acquisition slots spent**.
  - Global `L07-CAP` (`LEDGER-L07-20270101-01`, before: `117.368531` host-h / `949.486581` core-h / `60.0` GPU-h / `31.985859 GiB` scratch / `100,000` games / `1,963,608` labels / `50,000` parents; cumulative used after: `3.098373` / `11.138992` / `0.0` / `0.014525` / `0` / `36,392` / `0`):
    - **Remaining after `EV-02@0 / replay` rerun:** **`116.901627` host-h, `948.861008` CPU core-h, `60.0` GPU-h, `31.985475 GiB` scratch, `100,000` trajectory games, `1,963,608` label attempts, `50,000` parent attempts**.
  - Global slots unused (all unchanged): **`2/2` acquisitions, `1/1` proposed teacher switch (`EV-07`), `1/1` distinguishing check (`EV-05`, bypassed at `@0`), `1/1` early contrast (`CTL-06`, bypassed at `@0`), `1/1` dependent contrast (`INT-04`), `1/1` native confirmation look (`INT-07`)**.
  - Protected inventory untouched (`0` debited, `0` accessed): `21,250` reserve + `86` `MPC_*_CONFIRM` + `1,417` `TEST_SEALED` = `22,753` protected families.
  - Last good / rollback tuple (`LAST`, intact): Incumbent `A` (`6840E3C0...`) + `REF-20270101-01` + `BASE-20270101-01` + `INV-20270101-01` + `STREAM-20270101-01` + `QUOTE-0-20270101-01` + `EARLY-0-20270101-01` + `EV01-FREEZE-AT0-20270101-01` + `SLICE-0-20270101-01`.
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`EV-02@0 / replay` (`EV02-REPLAY-AT0-20270101-02`) — `PASS` & SEALED (`EV02-REPLAY-DEFECT-01` RESOLVED WITH `0` DIFFS ACROSS ALL `52/52` DISCS VS `SLICE-0-20270101-01`: `TRAIN_CORE = 276,341,778` SCALARS & `402,860` UNIQUE PARENTS; `VAL_EARLY_STOP = 361,764` DEEP `D12..58` [EXACT `6` FORMERLY LEAKED ROWS STRIPPED AT `D15 +2, D16 +2, D18 +1, D52 +1`] + `685,085` BG `D59..63`; `48/48` UNAFFECTED DISCS BIT-IDENTICAL TO `-01`; `52/52` WORKER-COUNT & SEED PRE-SHUFFLE INVARIANCE; `52/52` DISTINCT SEED B PER-UPDATE; `T-LOCK` PRE == POST BIT-IDENTICAL; `6/6` REF & TRAINER BINARIES IMMUTABLE; PEAK RAM `10.44 / 31.14 GiB`; ZERO MODELS FITTED; ZERO CORPUS WRITES)**.
  - Next missing checkpoint in order: **`EV-02@0 / restart`** (tiny deterministic reference optimizer & interrupted-restart verification), followed by **`EV-02@0 / base`** (fresh `L0` per seed) and **`EV-02@0 / additive`** (`L+` controls).
  - Owner stop: requires separate owner request and bounded `O-L` (and `O-T` where corpus access is required) approval before running **`EV-02@0 / restart`** or **`EV-02@0 / base`**. Stopped at the `EV-02@0 / replay` checkpoint handoff.

---

## EV-02@0 / restart (`EV02-RESTART-AT0-20270101-01`) — Synthetic Deterministic Optimizer, Interrupted-Continuation Proofs & Locked Shared Contract (`PASS`, `0` Defects, `0` `Training data/` Access) — 2027-01-02 — HOST-T (= HOST-S)

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `EV-02@0` (Additive controls) / checkpoint **`restart`** (checkpoint 2 of 4; `base` [`L0`] and `additive` [`L+`] on the real corpus, `EV-03/04`, calibration, match scoring, oracle solves, source/code/build edits, `Training data/` reads/writes, package installs, and git commits/pushes **NOT run**) / Run & Artifact ID **`EV02-RESTART-AT0-20270101-01`**.
  - Finite work keys (`restart`): `prereq-ref-trainer-git-reverify-and-idle-check`, `synthetic-tiny-reference-optimizer-rehearsal`, `synthetic-host-t-l0-and-lplus-multi-segment-restart-proofs`, `ev02-eval-reloaded-integer-oracle-and-fold-parity`, `negative-fail-closed-resume-probe-suite`, `seal-shared-objective-clipping-optimizer-restart-contract-and-gpu-readonly-check`, `post-run-immutability-blind-safety-ledger-debit-and-handoff`.
  - Parent & sealed prerequisites re-verified pre- and post-run (`18/18` checks: git pin + submodule + `.gitignore` + `15/15` exact byte & SHA-256 matches, zero intervening changes):
    - Git `HEAD = bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`, submodule `external/GameShell = 788d2d395d8282ce0ead7dc52d936f468bbab4b3`, `scratch/` git-ignored (`.gitignore:399`).
    - Pre-append `Plans/stello-8-development-findings.md`: `604,353 B`, SHA-256 `E38ADDA3743CBA45D7436785DE573E6C665E39C8A0DB3551F03BD50FA499C2CC`.
    - Sealed `EV-02@0 / replay` `PASS` record (`EV02-REPLAY-AT0-20270101-02`): `manifest.json` (`27,323 B`, `8E71BABC3BA3875E8C3B42F4DA3FF02B2FBD3989AE7B068BA49DD6B98ABA8219`), `replay_reconciliation.json` (`28,503 B`, `04ED6742F302FB78F0A1CA187D565169FBFE5A07626E1F8F29258266C8A101A7`).
    - Sealed `OS-PRE-2C` fix & verified Trainer binaries (`OS-PRE-2C-EV02-VAL-EXCL-FIX-20270101-01`): `manifest.json` (`15,157 B`, `542EB0B28D01AD1B3F1D9EB3ED02AB82E61475113FD917F9042B4A7C9D612F8C`), `Stello.Trainer.dll` (`2,323,968 B`, `96EC29C685E1E7681D677CDFA5FD61F1AD97351CBF5FF126E6FC5DB46F9B8F68`), `Stello.Trainer.exe` (`162,816 B`, `E5A7588FD33C829286B4AE89EC7D188EA5AE81BCA09ABA665AFB1CEE44C924A3`).
    - Sealed `SLICE(0)` (`SLICE-0-20270101-01` / `EV01-RECON-AT0-20270101-01`): `slice0.json` (`29,159 B`, `350DDA2C7348E23650F2EE72DC3B3F1DDEC3D0779798E65437954DF39A716352`), `manifest.json` (`11,991 B`, `784446F49AC37B9C68DA61B9E789B36F8D8B8CA3A3A4A868DC53AA32930A7FAD`).
    - Signed pre-results `@0` lock (`OD-01..OD-04`): `round0_lock_final.json` (`7,142 B`, `675D15E6586A4FFB2EF5BC4655021A2B9E1BF2F91D8680A0426EA7D12CF972F6`).
    - `6/6` `REF` binaries verified bit-for-bit immutable pre- and post-run (`bx_dll` `29031377...`, `clang-release` `29031377...`, `windows-ffi` `533BA83A...`, `wasm-st` `F1B0AB84...`, `wasm-mt` `1ED3AF54...`, Incumbent `A` `6840E3C0...`).
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Approvals: `START-2027-01-01-01` (carried forward); corpus access: **NONE authorized** (`0` `Training data/` reads or writes; no `O-T` access required); learning checkpoint approval **`O-L-2027-01-01-12`** (authorizes ONLY `EV-02@0 / restart` synthetic deterministic optimizer & interrupted-continuation verification on `HOST-T`, sealing blind-safe artifacts and locked shared contract under `scratch/ev02-additive/EV02-RESTART-AT0-20270101-01/`, and appending ONLY this handoff; ceilings: `<= 0.25` learning host-h, `<= 1.0` CPU core-h, `0` GPU-h, `<= 32 MiB` local scratch, `0` trajectory games, `0` label/parent attempts, `0` acquisition slots, `0` code/build edits, `0` `Training data/` reads/writes, `0` commits/pushes).
  - Host (`HOST-T = HOST-S`) idle pre-run: `16` logical processors (AMD Ryzen 7 7800X3D `8C/16T`), `25.09 / 31.14 GiB` RAM available, `328.45 / 509.11 GiB` free on `C:`, Windows 11 `10.0.26300`, High Performance (`8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c`), `0` competing Stello/Python/benchmark processes.
  - **Evidence & counterevidence:**
    - Both the tiny deterministic reference suite (`14/14` PASS, `0` missed defects) and end-to-end synthetic HOST-T-layout proofs (`l0`, `lplus-refit`, `lplus-f16` `Q=16` uninterrupted vs 3-segment interrupted resume, `ev02-eval` reloaded integer oracle, and `11/11` negative fail-closed resume probes) passed with **zero defects**.
    - Explicitly verified and sealed in `restart_contract.json` (`EV02-RESTART-CONTRACT-AT0-20270101-01`): `TouchedOnlyRowStepAdamW` is **strictly distinct** from `DenseAdamW` (`DenseUntouchedMomentumDelta = 0.02` vs `TouchedOnlyUntouchedMomentumDelta = 0.0` on an untouched coordinate after prior touch; both match independent naive mathematical reference steppers bit-identically).
    - **Read-only HOST-T GPU / PyTorch runtime readiness check (`0` packages installed):** NVIDIA GeForce RTX 4080 (`16,376 MiB` total / `14,963 MiB` free VRAM, `2%` util, driver `621.40`, `nvidia-smi` present), `nvcc` **NOT_FOUND**, `Python 3.14.11` present, **`torch` NOT installed** (`ModuleNotFoundError`). Impact: **zero blocker for `EV-02@0 / base` (`L0`) or `EV-02@0 / additive` (`L+`)**, which run natively on `HOST-T` CPU via `Stello.Trainer.exe`; **`EV-03@0` (`F16 K8`) and `EV-04@0` (`W32`) GPU fitting STILL require a separate bounded `O-S` approval** to provision a compatible Python/PyTorch+CUDA runtime (per `OD-03`).
    - Counterevidence / caveats: all runs here are strictly synthetic (`0` `Training data/` access, `0` real models fitted); during Step 3 temporary `_tmp_syn/` probe work, holding all temporary `EV02RUN1` checkpoints simultaneously reached a transient `131.59 MiB` peak before full cleanup, while final sealed local scratch under `scratch/ev02-additive/EV02-RESTART-AT0-20270101-01/` is `76,284 B` (`0.072750 MiB <= 32.0 MiB`). Four earlier script-retry attempts during Step 3 (fixing `ev02-eval` schema property name, non-zero F16 residual LR, step-5 moment divergence check, and PowerShell hashtable summation) are fully debited below.
- **Registered coverage, method, tolerances, failure rules / actual tests and denominators:**
  - **Step 2 — Tiny Deterministic Reference Rehearsal (`Stello.Trainer.exe ev02-rehearse --mode synthetic`):**
    - Result: **`14/14` PASS** (`positive = 6`, `negative = 8`, `failed = 0`, `missedDefects = 0`; wall `2.8364 s`, CPU `2.90625 s`).
    - Optimizer & restart harness (`Ev02TinyReferenceHarness`): central finite-difference gradient check across repeated indices, prediction clamping, L2 prior, and combined scalar + sibling objective (`MaxFiniteDiffGradError = 5.426e-10 < 1e-7`); `ClampedOutsideGradStrictlyZero = true`; `DenseAdamW` and `TouchedOnlyRowStepAdamW` both **bit-identical** step-for-step against independent naive reference steppers across warmup->cosine schedule, gradient norm clipping, decoupled weight decay, and L2 prior; `MultiStepDecay` and `StepHalveOnPlateau` schedule transitions verified; explicit divergence proof `TouchedOnlyProvenDistinctFromDense = true` (`DenseUntouchedMomentumDelta = 0.02`, `TouchedOnlyUntouchedMomentumDelta = 0.0`); multi-stop **`5 + 4 + 3 == 12` bit-identical interrupted continuation** for BOTH `DenseAdamW` and `TouchedOnlyRowStepAdamW` (all `Weights`, `BestWeights`, `M`, `V`, `RowSteps`, `CurrentLr`, `PlateauCount`, `Halvings`, 256-bit `PCG64` RNG state, cursors, orders, transforms, and per-update consumption hash chain); `5/5` internal negative resume checks caught (`corrupt checksum`, `wrong seed`, `wrong stream digest`, `wrong mode`, `silent reset detection`).
  - **Step 3 — End-to-End Synthetic HOST-T-Layout Interrupted-Restart Proofs (`--discs 14,15,59`, `updates = 6/stage = 18` total, 3-segment split `4 + 7 + 7 == 18`, `resumes = 2`, `--save-ckpt-every 2`, `--update-mode touched-only`, `CosineWithWarmup`, `weight-decay = 0.01`, `l2-prior = 0.01`, `clip-pred = 64.0`, `grad-clip-norm = 5.0`, `scalar-batch-size = 2`, `group-batch-size = 1`, Seed A `0x57E1102027000001`):**
    - **`l0` uninterrupted vs 3-segment resumed (`4 + 7 + 7 == 18`, crossing mid-stage pauses and stage boundaries):** **100% bit-identical** across all outputs: `l0.bin` (`37,501 B`, `2708CF560E06061B9FA0C9D7E1C63DADC9AF525A7FFD9CAB3CB095DD6CF5BA31`), `l0.l0raw` (`330 B`, `35` boards, `F44B26C753523BE71D0A1C3BC5A2DF8F3F5E6A1695A07585BDA27D071A4993E2`), `l0.float.ckpt` (`7,687,332 B`, `A1CF127A1363E0C4278789F02C6AC4D6EBEC4977DFC9FC8903A64015B0A32000`), pre-shuffle SHA-256 (`C6C833B06CF954F63F6DCB3E7258E779D8CBB3EB01E24ABF5E2DD5DF6281A89E`), per-update SHA-256 (`CD8777FD3132A526200394081015D6BA03FD070E8CD6FD9FCB86867ED17267BE`), **`0` independent oracle diffs**, **D4 invariance verified**.
    - **`lplus-refit` & `lplus-f16` (`Q = 16`, `52` non-zero residual rows) from frozen `l0.bin` (uninterrupted vs 3-segment resumed `4 + 7 + 7 == 18`, `resumes = 2`):** BOTH controls **100% bit-identical** across resume (`lplus_refit.bin` `39,240 B` `5EE34375...`; `lplus_f16.res` `145,832 B` `1562A349...`; `lplus_f16.folded.bin` `37,672 B` `0E95A356...` != `l0.bin`), matched `18/18` updates, **bit-identical** cross-arm pre-shuffle SHA-256 (`C6C833B0...`) & per-update SHA-256 (`65A6EF4B...`), **`0`-tick fold parity verified**, **`0` independent oracle diffs**.
    - **Independent integer scoring (`ev02-eval`, `4` synthetic certified roots / `4` families):** `l0_frozen` `h2 = 4.5000`, `lplus_refit` `h2 = 4.5000`, `lplus_f16` standalone `h2 = 7.2500` == folded `h2 = 7.2500` (`delta = 0.0`, `0` WLD reversals), **`0/0/0/0` leaf integer oracle diffs** across all 4 evaluations.
    - **Negative fail-closed `--resume-ckpt` probe suite (`11/11` PASS, `0` missed defects):** `NEG-R01` seed mismatch (`InvalidProvenance`), `NEG-R02` update-mode mismatch / no silent reset (`InvalidProvenance`), `NEG-R03` LR mismatch (`InvalidProvenance`), `NEG-R04` `clip-pred` mismatch (`InvalidProvenance`), `NEG-R05` stream `pair-weight` mismatch (`InvalidProvenance`), `NEG-R06` corrupted checkpoint byte flip (`ShardDigestMismatch`), `NEG-R07` re-signed out-of-bounds sampler cursor `999999` (`InvalidProvenance`), `NEG-R08` re-signed mismatched `InProgressStreamSha256` (`ManifestDigestMismatch`), `NEG-R09` tampered zeroed moments inside inner `EV02CKPT` (`ShardDigestMismatch`), `NEG-R10` `lplus-f16` `quant-scale-q` mismatch (`InvalidProvenance`), `NEG-R11` live moment-continuity divergence proof (re-signed zeroed `M/V/RowSteps` at D14 step 4 diverges from clean resume at step 5: `B89CFC7AE49BB06E != 1C06DB6E55D6FB54`).
  - **Step 4 — Formally Sealed Shared `EV-02@0` Contract (`EV02-RESTART-CONTRACT-AT0-20270101-01`):** locks shared combined scalar + sibling objective, `clip_pred = 64.0` + active-parameter `grad_clip_norm`, `l2_prior` vs decoupled `weight_decay`, explicit `TouchedOnlyRowStepAdamW` vs `DenseAdamW` separation and arm-matching rules, and `EV02RUN1` v1 + `EV02CKPT` v1 fail-closed checkpoint-resume invariants for all `EV-02@0` arms (`L0`, `L+` refit, `L+` F16) and forward `EV-03/04` bridge.
- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - Sealed blind-safe artifacts under git-ignored `scratch/ev02-additive/EV02-RESTART-AT0-20270101-01/` (`5` files, `76,284 B` = `0.072750 MiB <= 32.0 MiB` cap = `0.000071 GiB`; `5/5` valid JSON; blind-safety scan **`0` hits**; `_tmp_syn/` cleaned up):
    - `manifest.json` (`25,616 B`, SHA-256 `FC784F908F6AB08E7841544A9C383D40B750CD891BC86B0E9E728ED451FA1558`)
    - `restart_contract.json` (`9,706 B`, SHA-256 `0A85BD2BA98840490AAC8101917DCFE71E1F560A73B9651712E5F14CC947E187`)
    - `restart_verification.json` (`34,099 B`, SHA-256 `E3BC485F48B50BA0A469D59CF4685BCD2745D35040B1FF8DAD685E6355D69E5B`)
    - `synthetic_rehearsal.json` (`6,606 B`, SHA-256 `ADA8B2B326548F50A2B5DD5A3E6174C5F8B5D793C297B08D63AFDE93B9779F56`)
    - `timing_synthetic_rehearsal.json` (`257 B`, SHA-256 `A44BACBE223428F62F202370D02F53B5BB2E780594409993FCD1A29EB1DFBC8E`)
  - Explicit absences / not run: `Training data/` reads/writes (`0`), `EV-02@0 / base` (`L0`) or `additive` (`L+`) on the real corpus, `EV-03/04`, calibration, match scoring, oracle solves, source/code/build edits (`0`), package installs (`0`), git commits/pushes (`0`). Zero faults; zero invalidations.
- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - Measured `EV-02@0 / restart` debit (`O-L-2027-01-01-12`; Step 2 `2.8364 s` wall / `2.90625 s` CPU + Step 3 clean 29 invocations `24.463417 s` wall / `25.03125 s` CPU + Step 3 4 prior aborted script-retry passes `92.0 s` wall / `95.0 s` CPU = **`119.299817 s` outer wall**, **`122.937500 s` CPU**):
    - **`0.033139` host-h** (`<= 0.25` ceiling; clean final pass alone `0.007583`), **`0.034149` CPU core-h** (`<= 1.0` ceiling; clean final pass alone `0.007760`), **`0.0` GPU-h** (`<= 0`), **`0.000071 GiB` (`0.072750 MiB <= 32.0 MiB`) sealed local scratch**, **`0` trajectory games**, **`0` label attempts**, **`0` parent attempts**, **`0` acquisition slots spent**.
  - Global `L07-CAP` (`LEDGER-L07-20270101-01`, before: `116.901627` host-h / `948.861008` core-h / `60.0` GPU-h / `31.985475 GiB` scratch / `100,000` games / `1,963,608` labels / `50,000` parents; cumulative used after: `3.131512` / `11.173141` / `0.0` / `0.014596` / `0` / `36,392` / `0`):
    - **Remaining after `EV-02@0 / restart`:** **`116.868488` host-h, `948.826859` CPU core-h, `60.0` GPU-h, `31.985404 GiB` scratch, `100,000` trajectory games, `1,963,608` label attempts, `50,000` parent attempts**.
  - Global slots unused (all unchanged): **`2/2` acquisitions, `1/1` proposed teacher switch (`EV-07`), `1/1` distinguishing check (`EV-05`, bypassed at `@0`), `1/1` early contrast (`CTL-06`, bypassed at `@0`), `1/1` dependent contrast (`INT-04`), `1/1` native confirmation look (`INT-07`)**.
  - Protected inventory untouched (`0` debited, `0` accessed): `21,250` reserve + `86` `MPC_*_CONFIRM` + `1,417` `TEST_SEALED` = `22,753` protected families.
  - Last good / rollback tuple (`LAST`, intact): Incumbent `A` (`6840E3C0...`) + `REF-20270101-01` + `BASE-20270101-01` + `INV-20270101-01` + `STREAM-20270101-01` + `QUOTE-0-20270101-01` + `EARLY-0-20270101-01` + `EV01-FREEZE-AT0-20270101-01` + `SLICE-0-20270101-01`.
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`EV-02@0 / restart` (`EV02-RESTART-AT0-20270101-01`) — `PASS` & SEALED (`14/14` TINY-REF REHEARSAL PASS, `0` MISSED DEFECTS, `DenseAdamW != TouchedOnlyRowStepAdamW` PROVEN, `5+4+3==12` BIT-IDENTICAL IN BOTH MODES, SYNTHETIC HOST-T `l0` / `lplus-refit` / `lplus-f16` `Q=16` ALL BIT-IDENTICAL ACROSS `4+7+7==18` MULTI-SEGMENT RESTARTS, `0`-TICK FOLD PARITY, `0` INTEGER ORACLE DIFFS VIA `ev02-eval`, `11/11` NEGATIVE FAIL-CLOSED RESUME PROBES PASS, SHARED `EV-02@0` CONTRACT LOCKED, `6/6` REF & TRAINER BINARIES IMMUTABLE, `0` `Training data/` ACCESS, `0` CODE/BUILD EDITS; HOST-T GPU PY-TORCH/CUDA READ-ONLY CHECK RECORDED: RTX 4080 READY, `torch`/`nvcc` NOT YET PROVISIONED FOR `EV-03/04`)**.
  - Next missing checkpoint in order: **`EV-02@0 / base`** (fresh `L0` fitting per paired seed `A` & `B` on `SLICE-0-20270101-01` using the locked `OD-03` & `EV02-RESTART-CONTRACT-AT0-20270101-01` recipe; `0` GPU-h required), followed by **`EV-02@0 / additive`** (`L+` refit & `L+` F16 controls). Prior to `EV-03@0` / `EV-04@0` GPU fitting, a separate bounded `O-S` provisioning step will be needed for PyTorch+CUDA on `HOST-T`.
  - Owner stop: requires separate owner request and bounded `O-T` (read-only `SLICE-0-20270101-01` views) + `O-L` approvals before running **`EV-02@0 / base`**. Stopped at the `EV-02@0 / restart` checkpoint handoff.

---

## EV-02@0 / base (`seedA`, `EV02-BASE-AT0-20270101-01-SEEDA`) — Throughput Ceiling-Guard Pause & Clean Atomic-Checkpoint HOLD on HOST-T (`5/52` Stages `D12..D16` Completed + `D17` Step `70/200` Quarantined; Projected `10.45–10.85` Host-h `> 8.0` Host-h Ceiling) — 2027-01-02 — HOST-T (= HOST-S)

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `EV-02@0` (Additive controls) / checkpoint **`base`** (checkpoint 3 of 4), finite key **`seedA`** (`0x57E1102027000001`; registered finite key list for `EV-02@0 / base`: `seedA` [`0x57E1102027000001`], `seedB` [`0x57E1102027000002`] — ONLY `seedA` attempted here; `seedB`, `EV-02@0 / additive` [`L+`], `EV-03/04`, `DEV_FIXED`/`DEV_ROT_0` scoring, calibration, match scoring, oracle solves, source/code/build edits, package installs, corpus writes, and git commits/pushes **NOT run**) / Run & Artifact ID **`EV02-BASE-AT0-20270101-01-SEEDA`**.
  - Parent & sealed prerequisites re-verified pre-run (`20/20` checks: git pin + submodule + `.gitignore` + `17/17` exact byte & SHA-256 matches before any corpus access):
    - Git `HEAD = bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`, submodule `external/GameShell = 788d2d395d8282ce0ead7dc52d936f468bbab4b3`, `scratch/` git-ignored (`.gitignore:399`).
    - Pre-append `Plans/stello-8-development-findings.md`: `620,164 B`, SHA-256 `A60AB1C18F62A9E007C50AE9F89BA53A5C8559869715D43A0F0992A26FD31CA4`.
    - Sealed `EV-02@0 / restart` PASS (`EV02-RESTART-AT0-20270101-01`): `manifest.json` (`25,616 B`, `FC784F908F6AB08E7841544A9C383D40B750CD891BC86B0E9E728ED451FA1558`), `restart_contract.json` (`9,706 B`, `0A85BD2BA98840490AAC8101917DCFE71E1F560A73B9651712E5F14CC947E187`), `restart_verification.json` (`34,099 B`, `E3BC485F48B50BA0A469D59CF4685BCD2745D35040B1FF8DAD685E6355D69E5B`).
    - Sealed `EV-02@0 / replay` PASS (`EV02-REPLAY-AT0-20270101-02`): `manifest.json` (`27,323 B`, `8E71BABC3BA3875E8C3B42F4DA3FF02B2FBD3989AE7B068BA49DD6B98ABA8219`), `replay_reconciliation.json` (`28,503 B`, `04ED6742F302FB78F0A1CA187D565169FBFE5A07626E1F8F29258266C8A101A7`).
    - Verified `Stello.Trainer` binaries (`OS-PRE-2C-EV02-VAL-EXCL-FIX-20270101-01`, re-verified immutable pre- and post-run): `Stello.Trainer.dll` (`2,323,968 B`, `96EC29C685E1E7681D677CDFA5FD61F1AD97351CBF5FF126E6FC5DB46F9B8F68`), `Stello.Trainer.exe` (`162,816 B`, `E5A7588FD33C829286B4AE89EC7D188EA5AE81BCA09ABA665AFB1CEE44C924A3`).
    - Sealed `SLICE(0)` (`SLICE-0-20270101-01` / `EV01-RECON-AT0-20270101-01`): `slice0.json` (`29,159 B`, `350DDA2C7348E23650F2EE72DC3B3F1DDEC3D0779798E65437954DF39A716352`), `manifest.json` (`11,991 B`, `784446F49AC37B9C68DA61B9E789B36F8D8B8CA3A3A4A868DC53AA32930A7FAD`).
    - Signed pre-results `@0` lock (`OD-01..OD-04`): `round0_lock_final.json` (`7,142 B`, `675D15E6586A4FFB2EF5BC4655021A2B9E1BF2F91D8680A0426EA7D12CF972F6`).
    - `6/6` REF binaries (`REF-20270101-01`) re-verified bit-for-bit immutable pre- and post-run (`bx_dll`, `clang_release_dll`, `windows_ffi_dll`, `wasm_st_bg`, `wasm_mt_bg`, incumbent `A = 6840E3C0...`).
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Owner approvals: `START-2027-01-01-01` (carried forward), custodian read-only corpus access `O-T-2027-01-01-13` (with owner non-use attestation since `EV02-REPLAY-AT0-20270101-02`; `0` corpus writes; `0` protected panel scoring/emission), and learning checkpoint `O-L-2027-01-01-13` (ceilings: `<= 8.0` learning host-h, `<= 24.0` CPU core-h, `0` GPU-h, `<= 2.5 GiB` local scratch, `0` games/labels/parents/acquisition slots, `0` code/build edits, `0` corpus writes, `0` commits/pushes; explicit throughput/ceiling safety guard requiring clean pause/quarantine/HOLD at an atomic `l0_run.ckpt` boundary if projected 52-stage wall exceeds `8.0` host-h).
  - Host: `HOST-T (= HOST-S)` — AMD Ryzen 7 7800X3D 8C/16T, 96 MiB L3, 31.14 GiB RAM (`25.25 GiB` free pre-run), 328.48 GiB free on C:, Windows 11 Home 10.0.26300, High Performance (`8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c`), pre-run CPU load `0%`, `0` competing heavy processes.
  - Registered fresh explicit `L0` recipe (`EV02-L0-RECIPE-AT0-V1`; explicitly does NOT claim `W3_clean6` reproduction): `stello16` + 1D/2D mobility, 60 stages (`D12..63` active), `u=16`, `--max-per-discs 10000000 --smooth 0 --dedup best --pair-focus-norm parent --bg-weight 1.0 --dir-weights 4;4;8;8 --exact-weight 8.0 --close-weight 0.5 --pair-weight 1.0 --pair-min-gap 1.0 --pair-focus 1.0 --clip-pred 64.0 --train-role TRAIN_CORE --val-role VAL_EARLY_STOP --seed 0x57E1102027000001 --update-mode touched-only --schedule plateau --lr 0.05 --min-lr 0.0005 --patience 5 --max-halvings 5 --updates 200 --l2-prior 0.01 --weight-decay 0.0 --scalar-batch-size 0 --group-batch-size 0 --workers 4 --save-ckpt-every 10`.
  - Pre- and post-run `t_lock` continuity: `t_lock_pre.json` (`6,112 B`) and `t_lock_post.json` (`6,111 B`) have bit-identical `t_lock` payloads (`status=verified`, `20/20` entries, `ChecksumListSha256=5B738F53...`, `PartitionSha256=0D985289...` [`67,245` families], `PanelsManifestSha256=8933470E...` [`14` panels, `22,150` starts, `0` role violations]), `0` corpus writes (timestamps unchanged: manifests `2026-12-20T00:08:06.6667865Z`, corpus top-dir `2026-12-20T23:28:37.7104336Z`, benchmark-results `2026-12-31T06:34:43.3418768Z`).
  - **Evidence & counterevidence (why the ceiling safety guard triggered):**
    - Positive stream/convergence evidence across all `5` completed stages (`D12..D16`) and in-progress `D17`: `StreamConfigDigestSha256 = 525626B888EBC575831DE9D2CCF5A5D843B1E5087793832E09CF0D9F9D8D6ABC` matches `EV02-REPLAY-AT0-20270101-02` bit-for-bit; `6/6` seen discs (`D12..D17`) match `EV02-REPLAY-AT0-20270101-02` `PreShuffleConsumptionSha256` bit-for-bit; `0` leaked `VAL_EARLY_STOP` rows (`ValEarlyStopExcludedByHigherTierBg`: `D15=2`, `D16=2`, exact match); `0` `ZeroUpdateScalarRows`; `0` `FeaturePairOnlySkippedWeights`; `VAL_EARLY_STOP` MSE drops cleanly from `167.3–269.3` to `11.7–14.8` across `D12..D16`.
    - Counterevidence / throughput blocker: **every single completed stage (`5/5`, `D12..D16`) ran all `200/200` updates (`BestStep = 200`, `StoppedByEarlyStop = false`)**, and in-progress `D17` was at **`step = 70/200`, `BestStep = 70`, `BestValMse = 14.3628`, `CurrentLr = 0.05`, `PlateauCount = 0`, `Halvings = 0`**. Because `Ev02ObjectiveEvaluator.EvaluateBatch` executes strictly single-threaded (`CPU/wall = 1.106x` despite `--workers 4`), rebuilds a `Dictionary<(int,int,long),int>(N)` and `Ev02ScalarStepEntry[N]` per step, and SHA-256 hashes all `N` scalar entries every update, measured fit-only update cost scales tightly linearly at **`0.724 s/(M*upd)` (`D15`, `1.21M` scalars), `0.694 s/(M*upd)` (`D16`, `1.84M` scalars), and `0.688 s/(M*upd)` (`D17`, `2.50M` scalars)**. Across all 52 stages (`276,341,778` unique scalars, `18,136,553` reliable pairs), full completion projects to **`10.448–10.849` host-h** (`11.560` CPU core-h, `~12.5–15.5 GiB` peak WS, `~1.07 GiB` sealed / `~2.13 GiB` peak transient scratch) — exceeding the `8.0` host-h ceiling by **`31%–36%`** (even at `160` avg updates/stage it still projects to `8.397` host-h `> 8.0` host-h).
- **Registered coverage, method, tolerances, failure rules / actual tests and denominators:**
  - Scheduled: `52/52` active stages (`D12..63`, `stages 7..58`) for `seedA` (`0x57E1102027000001`).
  - Executed before ceiling-guard pause at verified atomic `l0_run.ckpt` boundary (`2027-01-02T14:51:07.835Z`):
    - **`D12` (stage 7):** `40,844` scalars, `0` pairs, `940` val, `200/200` updates (`BestStep=200`, `167.3209 -> 11.9492`), `4.0449 s` wall / `4.9375 s` CPU (`PreShuffle` match `PASS`).
    - **`D13` (stage 8):** `215,385` scalars, `72,623` pairs, `5,024` val, `200/200` updates (`BestStep=200`, `249.2083 -> 14.8098`), `30.5078 s` wall / `33.5000 s` CPU (`PreShuffle` match `PASS`).
    - **`D14` (stage 9):** `622,641` scalars, `82,502` pairs, `7,679` val, `200/200` updates (`BestStep=200`, `263.4279 -> 14.1156`), `81.1654 s` wall / `92.0781 s` CPU (`PreShuffle` match `PASS`).
    - **`D15` (stage 10):** `1,206,067` scalars, `260,616` pairs, `7,720` val (`ValExclHigherBg=2`), `200/200` updates (`BestStep=200`, `254.8423 -> 12.8953`), `177.7371 s` wall / `195.1406 s` CPU, `0.724 s/(M*upd)` (`PreShuffle` match `PASS`).
    - **`D16` (stage 11):** `1,842,919` scalars, `288,790` pairs, `7,751` val (`ValExclHigherBg=2`), `200/200` updates (`BestStep=200`, `269.2988 -> 11.6845`), `259.9834 s` wall / `285.6406 s` CPU, `0.694 s/(M*upd)` (`PreShuffle` match `PASS`).
    - **`D17` (stage 12, in-progress atomic boundary):** `2,503,536` scalars, `356,020` pairs, paused cleanly right after atomic `l0_run.ckpt` write at `step=70/200` (`BestStep=70`, `BestValMse=14.362755`, `CurrentLr=0.05`, `PlateauCount=0`, `Halvings=0`, `StoppedByEarlyStop=false`, `126.1888 s` elapsed, `0.688 s/(M*upd)`, `polled peak WS = 5.5072 GiB`; `PreShuffle` match `PASS`).
    - Stages **`D18..D63` (`46/52`)**: `not run` (stopped cleanly by ceiling safety guard).
  - Atomic checkpoint & quarantine verification: `l0_run.ckpt` trailing 32-byte SHA-256 `VALID`, embedded `EV02CKPT` v1 `D17` session trailing SHA-256 `VALID`, all `5/5` `.tmp_l0raw_d12..d16.bin` files match their sealed SHA-256s in `l0_run.ckpt` and exact `4 * UniqueScalarSurvivors` byte counts; all 6 partial files moved cleanly to `quarantine_partial_atomic_ckpt/`; `OptimizerConfigDigestSha256 = 1300F4E557A6B5BBEB0484BF7F65249AA927356BF5B813327BEC66AE7D91614E`.
- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - Sealed blind-safe artifacts under git-ignored `scratch/ev02-additive/EV02-BASE-AT0-20270101-01-SEEDA/` (`13` files total, `53,979,517 B` = `0.050272 GiB <= 2.5 GiB` ceiling; `7/7` valid JSON; blind-safety scan **`0` hits**):
    - `manifest.json` (`32,717 B`, SHA-256 `391684C81AC064A06133328D9537B12E4C25F35248F3CF428CD2C34288D34AFD`)
    - `throughput_hold_analysis.json` (`22,657 B`, SHA-256 `3477D53080F61437BF5E46EDFABE7F974764B79EE68B6F0119FB6701F811457A`)
    - `t_lock_pre.json` (`6,112 B`, SHA-256 `0AF67AF08A22B4C56B3637072AD7D20A83AEC2073E0032DFE5782FBD49439D9F`)
    - `t_lock_post.json` (`6,111 B`, SHA-256 `749D2CB240CBB52CDCBEFE4C5153F4CB272292E5DE3A907EC97850BC7C7860F8`)
    - `timing_l0_seedA.json` (`839 B`, SHA-256 `250C5C6C39D9C8A331F48E33BE4188917583CE5B8E7EEE8873F85914A35101A5`)
    - `timing_t_lock_pre.json` (`307 B`, SHA-256 `6D2F52FC98DB3E9837E288C5FCEAF076C93A760A071682154E6BE5EC794FA035`)
    - `timing_t_lock_post.json` (`304 B`, SHA-256 `69A4F83A63D1D1E0E823779363BB00B6045001B8AA23A10AE6CE6D0D953899F`)
    - Quarantined partial atomic checkpoint & raw-tick shards under `quarantine_partial_atomic_ckpt/` (`6` files, `53,910,470 B`):
      - `l0_run.ckpt` (`38,199,046 B`, SHA-256 `1B2B0E5630C0AF9CB403304ECA5CFDD2B8A9CF66D1EBAB0C8E8771060764E88A`)
      - `.tmp_l0raw_d12.bin` (`163,376 B`, SHA-256 `935AE4B1EB2ADA66ED691998B38AC98D7F94A5848DC63E30D0596028A6D0C497`)
      - `.tmp_l0raw_d13.bin` (`861,540 B`, SHA-256 `DF4F94DFDA03CA21864546FA6A66606E6EE6527818699A1FC648D0974653C69E`)
      - `.tmp_l0raw_d14.bin` (`2,490,564 B`, SHA-256 `752873377423307BA1926ACE13C1A44CE2C1BEE2FA0EEFEA4BCB0261A8BF2553`)
      - `.tmp_l0raw_d15.bin` (`4,824,268 B`, SHA-256 `A03D0F632B77A6F8F69F61B4503BDDA7F76DF565059FB3AFFDF9A1AF5B0C68E0`)
      - `.tmp_l0raw_d16.bin` (`7,371,676 B`, SHA-256 `B681B4A9C7BB38014B1C6DC4D9D29E2277E02C114FA88B9FCC21C965F7435F2F`)
  - Explicit absences / faults / invalidations: **`l0.bin`, `l0.l0raw`, `l0.float.ckpt` NOT finalized/emitted** (stopped cleanly before ceiling breach; partial artifacts quarantined); `seedB`, `L+`, `EV-03/04`, `DEV_FIXED`/`DEV_ROT_0` scoring, calibration, match scoring, oracle solves, source/code/build edits (`0`), package installs (`0`), corpus writes (`0`), and git commits/pushes (`0`) **NOT run**. Zero correctness/data/integrity faults; zero invalidations to `SLICE-0-20270101-01`, `EV02-REPLAY-AT0-20270101-02`, `EV02-RESTART-AT0-20270101-01`, or any upstream sealed control.
- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - Measured `EV02-BASE-AT0-20270101-01-SEEDA` debit (`O-L-2027-01-01-13`; `pre_t_lock` `0.359963 s` wall / `0.359375 s` CPU + `ev02-train --mode l0` `680.106714 s` wall / `752.453125 s` CPU + `post_t_lock` `0.398708 s` wall / `0.359375 s` CPU = **`680.865385 s` outer wall**, **`753.171875 s` CPU**):
    - **`0.189129` host-h** (`<= 8.0` ceiling), **`0.209214` CPU core-h** (`<= 24.0` ceiling), **`0.0` GPU-h** (`<= 0`), **`0.050272 GiB` (`51.478880 MiB <= 2.5 GiB`) local scratch** (including quarantined atomic checkpoint), **`0` trajectory games**, **`0` label attempts**, **`0` parent attempts**, **`0` acquisition slots spent**.
  - Global `L07-CAP` (`LEDGER-L07-20270101-01`, before: `116.868488` host-h / `948.826859` core-h / `60.0` GPU-h / `31.985404 GiB` scratch / `100,000` games / `1,963,608` labels / `50,000` parents; cumulative used after: `3.320641` / `11.382355` / `0.0` / `0.064868` / `0` / `36,392` / `0`):
    - **Remaining after `EV02-BASE-AT0-20270101-01-SEEDA` HOLD:** **`116.679359` host-h, `948.617645` CPU core-h, `60.0` GPU-h, `31.935132 GiB` scratch, `100,000` trajectory games, `1,963,608` label attempts, `50,000` parent attempts**.
  - Global slots unused (all unchanged): **`2/2` acquisitions, `1/1` proposed teacher switch (`EV-07`), `1/1` distinguishing check (`EV-05`, bypassed at `@0`), `1/1` early contrast (`CTL-06`, bypassed at `@0`), `1/1` dependent contrast (`INT-04`), `1/1` native confirmation look (`INT-07`)**.
  - Protected inventory untouched (`0` debited, `0` accessed): `21,250` reserve + `86` `MPC_*_CONFIRM` + `1,417` `TEST_SEALED` = `22,753` protected families.
  - Last good / rollback tuple (`LAST`, intact): Incumbent `A` (`6840E3C0...`) + `REF-20270101-01` + `BASE-20270101-01` + `INV-20270101-01` + `STREAM-20270101-01` + `QUOTE-0-20270101-01` + `EARLY-0-20270101-01` + `EV01-FREEZE-AT0-20270101-01` + `SLICE-0-20270101-01`.
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`EV-02@0 / base` (`seedA`, `EV02-BASE-AT0-20270101-01-SEEDA`) — `CEILING_GUARD_HOLD_AT_ATOMIC_CHECKPOINT_BOUNDARY` (`5/52` STAGES `D12..D16` COMPLETED AT `200/200` UPDATES + `D17` AT ATOMIC `l0_run.ckpt` STEP `70/200`, ALL PARTIAL ARTIFACTS VERIFIED & QUARANTINED; PROJECTED FULL 52-STAGE WALL `10.45–10.85` HOST-H `> 8.0` HOST-H CEILING DUE TO SINGLE-THREADED `Ev02ObjectiveEvaluator.EvaluateBatch` + PER-STEP 6M DICTIONARY/SHA-256 OVERHEAD; `0` DATA/INTEGRITY FAULTS, `6/6` PRE-SHUFFLE DIGESTS MATCH `EV02-REPLAY-AT0-20270101-02`, `t_lock` PRE==POST BIT-IDENTICAL, `6/6` REF & TRAINER BINARIES IMMUTABLE, `0` CORPUS WRITES, `0` CODE/BUILD EDITS, `0.189129` HOST-H DEBITED)**.
  - Next missing checkpoint & owner decision options before resuming `EV-02@0 / base` (`seedA`, then `seedB`):
    1. **Option A (Recommended — bounded non-learning `O-S` optimization of `Stello.Trainer`):** Parallelize `Ev02ObjectiveEvaluator.EvaluateBatch` across `--workers 4..8` with deterministic thread-local reduction order, cache per-epoch `stepScalarRepeats` instead of rebuilding a 6M-entry `Dictionary` every step, and eliminate redundant per-step allocations/hashing while proving **100% bit-identical** weights, moments, and consumption hashes against `EV02-RESTART-AT0-20270101-01` and `EV02-REPLAY-AT0-20270101-02` (expected ~`4x–8x` speedup -> **`~1.5–2.5` host-h per seed**, saving `~16+` host-h of `L07-CAP` across `EV-02@0` `base` + `additive`!).
    2. **Option B (Fresh `O-L` ceiling increase + resume from quarantined `l0_run.ckpt`):** Authorize `~12.0` host-h for `seedA` (remaining `~10.3` host-h resuming directly from quarantined `l0_run.ckpt` at `D17` step `70/200`) and `~12.0` host-h for `seedB` on the unmodified binary.
    3. **Option C (Prospective `O-L` recipe revision):** Revise registered `EV02-L0-RECIPE-AT0-V1` identically for both `seedA` and `seedB` (e.g., mini-batch `--scalar-batch-size` / `--group-batch-size` or adjusted `--lr` / `--updates`) so full 52-stage fitting fits comfortably inside `<= 8.0` host-h.
  - Owner stop: **HOLD**. Do NOT run `seedB`, `EV-02@0 / additive` (`L+`), or any successor until the owner issues a new request and bounded `O-S` (Option A) or `O-T` + `O-L` (Options B/C) approval. Stopped at the `EV-02@0 / base` (`seedA`) ceiling-guard HOLD handoff.


---

## OS-PRE-2D (`OS-PRE-2D-EV02-EVALBATCH-PERF-20270101-01`) — Non-Learning Source Tooling: Deterministic Parallelization & Zero-Allocation Optimization of `Ev02ObjectiveEvaluator.EvaluateBatch`, `Ev02OptimizerSession`, and `Ev02PerUpdateConsumptionTracker` (`PASS`, `5.60x` at `w=4` / `8.93x` at `w=8`, `0` `Training data/` Access, `0` `L07-CAP` Debit) — 2027-01-02 — HOST-S (= HOST-T)

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `OS-PRE-2D` / `ev02-evalbatch-perf` / `OS-PRE-2D-EV02-EVALBATCH-PERF-20270101-01` (bounded non-learning source-tooling optimization on `HOST-S (= HOST-T)`, strictly synthetic verification & microbenchmark, **`0` `Training data/` reads or writes**, **`0` `L07-CAP` debit**).
  - Pre-append findings: `Plans/stello-8-development-findings.md` (`636,686 B`, SHA-256 `ADE3E5FFC5CE3692E377F662FB9066E0A042AE7E80CC90AF85018F1D00D9A886`).
  - Sealed HOLD evidence (`EV02-BASE-AT0-20270101-01-SEEDA`):
    - `scratch/ev02-additive/EV02-BASE-AT0-20270101-01-SEEDA/manifest.json` (`32,717 B`, SHA-256 `391684C81AC064A06133328D9537B12E4C25F35248F3CF428CD2C34288D34AFD`)
    - `scratch/ev02-additive/EV02-BASE-AT0-20270101-01-SEEDA/throughput_hold_analysis.json` (`22,657 B`, SHA-256 `3477D53080F61437BF5E46EDFABE7F974764B79EE68B6F0119FB6701F811457A`)
  - Sealed prior `EV-02@0` restart & replay contracts:
    - `scratch/ev02-additive/EV02-RESTART-AT0-20270101-01/restart_contract.json` (`9,706 B`, SHA-256 `0A85BD2BA98840490AAC8101917DCFE71E1F560A73B9651712E5F14CC947E187`)
    - `scratch/ev02-additive/EV02-REPLAY-AT0-20270101-02/manifest.json` (`27,323 B`, SHA-256 `8E71BABC3BA3875E8C3B42F4DA3FF02B2FBD3989AE7B068BA49DD6B98ABA8219`)
  - Pre-edit `Stello.Trainer` binaries (`OS-PRE-2C-EV02-VAL-EXCL-FIX-20270101-01`):
    - `Stello.Net/tools/Stello.Trainer/bin/Release/net10.0/Stello.Trainer.dll` (`2,323,968 B`, SHA-256 `96EC29C685E1E7681D677CDFA5FD61F1AD97351CBF5FF126E6FC5DB46F9B8F68`)
    - `Stello.Net/tools/Stello.Trainer/bin/Release/net10.0/Stello.Trainer.exe` (`162,816 B`, SHA-256 `E5A7588FD33C829286B4AE89EC7D188EA5AE81BCA09ABA665AFB1CEE44C924A3`)
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Start approval: `START-2027-01-01-01` (carried forward); non-learning source-tooling approval: **`O-S-2027-01-01-28`**.
  - Pin: `git HEAD` `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`, `external/GameShell` `788d2d395d8282ce0ead7dc52d936f468bbab4b3`; **`6/6` REF binaries re-verified bit-for-bit immutable pre- and post-build** (`bx_dll` `29031377...`, `clang-release` `29031377...`, `windows-ffi` `533BA83A...`, `wasm-st` `F1B0AB84...`, `wasm-mt` `1ED3AF54...`, Incumbent `A` `6840E3C0...`).
  - Host: `HOST-S (= HOST-T)` — AMD Ryzen 7 7800X3D `8C/16T` non-hybrid, `96 MiB` L3, `31.14 GiB` RAM, Windows 11 Home `10.0.26300`, `.NET SDK 10.0.405`.
  - Authorized source files touched (`0` out-of-scope edits; `Ev02Command.cs` `46,097 B` `11C25ADB...` and all production engine/search/eval, C++, WASM, Benchmark, Web, and `Training data/` files untouched; `0` packages installed; `0` commits or pushes):
    - `Stello.Net/tools/Stello.Trainer/Ev02DeterministicOptimizer.cs` (`143,286 B`, SHA-256 `EB654447F7306736A0D8367878BE64C125B742C45ECA24CCEEFA5E7AC5F69E59`):
      - Added contiguous flat-buffer representations `Ev02PackedScalarMeta` (48-byte cache-line struct), `Ev02PackedScalarDataset` (flat `int[] FeatureIndices` with fixed stride `67`/`16` or offsets), `Ev02PackedGroupMeta`, and `Ev02PackedGroupDataset` (flat child features + precomputed per-pair `PairHasNetDiff` via stack-allocated multiset comparison, eliminating per-step `deltaScratch[parameterCount]` allocation and ~48M random writes/step).
      - Added fixed deterministic block partitioning (`ScalarBlockSize = 65,536`, `GroupBlockSize = 256`, `ValidationBlockSize = 16,384`, independent of `--workers`) with bounded ring-buffer producer-consumer (`slotCount = workers + 2`, lock-guarded zero-spin-waste dispatch) reducing block gradients & touched flags in strict ascending block index order `0..numBlocks-1` via SIMD `Vector<double>` addition and `Vector<byte>` OR over `MemoryMarshal.Cast<bool, byte>`, overlapped directly with `IncrementalHash` SHA-256 consumption hashing. Single-block workloads (`N <= 65,536`, `G <= 256`) remain **0-ULP bit-identical** to naive sequential evaluation.
      - Added one-time canonical `(DirIdx, ShardIdx, OriginalRowIdx)` uniqueness verification in `Ev02OptimizerSession` via lossless 64-bit open-addressed `ulong[]` table (fast-pathing `rep = 1` on deduplicated stages; exact `Dictionary` fallback when duplicates exist or keys exceed bit-pack bounds).
      - Added exact `1.0 - Math.Pow(beta, rStep)` bias-correction table cache (up to 4,096 steps) for `TouchedOnlyRowStepAdamW` and chunked deterministic parallel AdamW updates (`16,384` coords/chunk) across `Workers`; wired `workers` into `EvaluateBatch`, `EvaluateValidationMse`, `Ev02OptimizerSession`, `LoadCheckpoint`, and `DeserializeCheckpointBytes` WITHOUT altering `OptimizerConfigDigestSha256` or `EV02CKPT` v1 / `EV02RUN1` v1 binary schemas.
    - `Stello.Net/tools/Stello.Trainer/Ev02StreamPipeline.cs` (`51,232 B`, SHA-256 `31B28F703F13F863AB3F1900D89252E30DC0FA15BF5D563473780F471DBC037C`):
      - Added single-source-of-truth wire encoders (`WriteScalarStepRecord`, `WriteGroupStepHeader`, `WritePairStepRecord`) and `BeginStepHash` / `FinishStepHash` streaming APIs on `Ev02PerUpdateConsumptionTracker`, plus `64 KiB` chunked buffering inside `RecordStep` (eliminating millions of 45-byte CNG P/Invoke calls while preserving 100% bit-identical SHA-256 output).
    - `Stello.Net/tools/Stello.Trainer/Ev02AdditiveModels.cs` (`92,493 B`, SHA-256 `52A78ECEC94014B3721990B1E546034BB1A3A732374C03031AF8F6F0533E8891`):
      - Added `EncodeForStello16Packed` and `EncodeForF16ResidualPacked` writing directly into flat packed datasets (zero intermediate per-row `Ev02ScalarExample` / `int[]` allocations), while preserving existing `EncodeForStello16` / `EncodeForF16Residual` compatibility and wiring optional `workers` into `FitLPlusAdditiveRefit` / `FitLPlusSame16OccurrenceResidual`.
    - `Stello.Net/tools/Stello.Trainer/Ev02HostTRunner.cs` (`156,663 B`, SHA-256 `26AF8AE4387FA13A89DE57334206FC524690DA0562554F2CBB242989889CF22C`):
      - Wired packed encoders and `opts.Workers` into `EvaluateValidationMse`, `Ev02OptimizerSession`, and `DeserializeCheckpointBytes`, and optimized `RunReplayOnlyStage` with uniqueness fast-path + streamed buffered SHA-256 hashing.
    - `Stello.Net/Egaroucid.Engine.Tests/Ev02ToolsTests.cs` (`76,441 B`, SHA-256 `48BCE525CF0AEE0F6E6C71B6C1C47E0937BA5D95803CB9B3CA94754787B6E555`):
      - Added 4 comprehensive synthetic `OS-PRE-2D` tests verifying single-block 0-ULP parity, multi-block (`210,000` scalars + `2,100` groups + `20,000` val rows) `max_abs_diff <= 1e-12` vs independent naive sequential FP oracle, strict `w=1 == w=2 == w=4 == w=8` bit-invariance across `(TouchedOnly, Dense) x (FullBatch, MiniBatch)`, `4 (w=4) + 7 (w=1) + 7 (w=8) == 18` mixed-worker interrupted restarts, independent byte-by-byte SHA-256 oracle parity (incl. duplicate keys, zero-weight, empty-feature, clamped predictions, zero-pair groups, and D4 transforms), and unchanged `EV02-L0-RECIPE-AT0-V1` digests (`StreamConfigDigestSha256 = 525626B8...`, `OptimizerConfigDigestSha256 = 1300F4E5...`).
  - Rebuilt `Stello.Trainer` binaries (`dotnet build Stello.Net/Stello.Net.slnx -c Release -warnaserror -p:StelloWasmThreads=required` -> **0 Warnings, 0 Errors**, 18/18 projects in `6.27 s`):
    - `Stello.Net/tools/Stello.Trainer/bin/Release/net10.0/Stello.Trainer.dll`: **`2,362,880 B`**, SHA-256 **`70A8BDA7E37759CB87D672700CF8CFA33552EBE55CBB7F11E646C21D74EB4E57`**
    - `Stello.Net/tools/Stello.Trainer/bin/Release/net10.0/Stello.Trainer.exe`: **`162,816 B`**, SHA-256 **`E5A7588FD33C829286B4AE89EC7D188EA5AE81BCA09ABA665AFB1CEE44C924A3`**
- **Registered coverage, method, tolerances, failure rules / actual tests and denominators:**
  - Unit tests (`dotnet test Stello.Net/Stello.Net.slnx -c Release --no-build`):
    - `Stello.Engine.Tests`: **`593/593` PASS (`0` failed, `0` skipped)**.
    - `Stello.Net.Tests`: **`133/133` PASS (`0` failed, `0` skipped)**.
    - `Egaroucid.Engine.Tests` (`Ev02|Ctl04|Ctl05`): **`49/49` PASS (`0` failed, `0` skipped; `14/14` `Ev02ToolsTests` including `4/4` new `OS-PRE-2D` invariance/restart/oracle tests)**.
    - Full unfiltered solution run transparently noted 2 pre-existing out-of-scope legacy issues untouched by `OS-PRE-2D`: `3` historic `StelloLibraryMatchTests` (`StelloV4/V5/V6` referencing legacy reference DLLs missing ABI export `stello_engine_large_pages`; `8` `TaggedV30` skipped) and `1` `FlipSightPagesTests.A_match_from_connecting_to_the_results` Windows temp log handle sharing violation (`482/483` in `Stello.Ggs.Tests`, excluded in prior `O-S` runs).
  - Synthetic CLI regressions & end-to-end HOST-T-layout rehearsals (`0` `Training data/` access, all temp fixtures cleaned up):
    - `Stello.Trainer.exe ev02-rehearse --mode synthetic`: **`14/14` PASS** (`6` positive, `8` negative, `0` failed, `0` missed defects, `2.72 s`).
    - `ctl04-faults`: **`76/76` PASS** (`0` failed, `0` missed defects); `ctl04-stream --mode synthetic`: **`23/23` PASS**; `ctl05-support-join --mode synthetic`: **`12/12` PASS**.
    - Synthetic HOST-T `replay-only` (`D14,15,59`, `12` updates, `w=1` vs `w=4` vs `w=8`): **100% bit-identical** across all 3 worker counts AND **100% bit-identical to `OS-PRE-2C`** (`PreShuffle = C6C833B0...`, `PerUpdate = 3F38B89C...`, `ValEarlyStopRows = [2,2,2]`, `ValEarlyStopExcludedByHigherTierBg = [2,2,2]`).
    - Synthetic HOST-T `l0` (`D14,15`, `18` updates): uninterrupted `w=1` == uninterrupted `w=8` == 3-segment mixed-worker restart `4 (w=4) + 7 (w=1) + 7 (w=8)` (`resumes=2`) **bit-identical** on `l0.bin` (`2708CF56...`), `l0.l0raw` (`7B9A2FFA...`), `l0.float.ckpt`, and `PerUpdate` (`B7CD5267...`), `0` oracle diffs, D4 verified.
    - Synthetic HOST-T `lplus-refit` vs `lplus-f16` (`Q=16`, `18` updates, uninterrupted vs `4+7+7` mixed-worker restart): matched `18/18` updates, **bit-identical** `PerUpdate` (`5E3D012E...`), `0`-tick fold parity verified, `0` oracle diffs; `ev02-eval` certified synthetic anchors (`4` roots, `4` families): `lplus_refit h2 = 4.5000`, `lplus_f16` standalone `h2 = 8.2500` == folded `h2 = 8.2500`, **`0/0/0` leaf oracle diffs**.
    - Negative fail-closed CLI resume & guard probes: **`11/11` rejected** (exit `1`, exact `StreamFaultCode`, `0` missed defects, including tampered `l0_run.ckpt`, wrong seed/update-mode/LR resume, wrong `--l0-sha256`, disabled exclusions, wrong roles, `--max-per-discs 2000000`, `--smooth 2`, and missing `.tmp_l0raw_d14.bin` on resume).
  - Strictly synthetic large-scale throughput microbenchmark (`2,000,000` synthetic `stello16+mob2d` scalars [`F=67`, `P=320,302`] + `9,000` parent groups [`306,000` reliable pairs] + `7,750` val rows, full-batch `TouchedOnlyRowStepAdamW` / `StepHalveOnPlateau` matching `EV02-L0-RECIPE-AT0-V1` at `D16/D17` scale, `0` `Training data/` access):
    - **`w = 1` (5 updates):** `0.69565 s/upd` = **`0.34782 s/(M*upd)`** (**`1.984x`** speedup vs `0.690` baseline even single-threaded!), `CPU/wall = 1.015x`, peak WS `0.770 GiB`, `GC = (0, 0, 0)`, projected 52 stages (`276.34M` scalars, `200` updates + `684 s` load/export) = `5.53 host-h` / `5.66 core-h`.
    - **`w = 4` (20 updates):** `0.24665 s/upd` = **`0.12332 s/(M*upd)`** (**`5.595x`** speedup vs `0.690` baseline!), `CPU/wall = 3.899x` (`97.5%` parallel efficiency), peak WS **`0.784 GiB`**, `GC = (0, 0, 0)`, projected 52 stages = **`2.083 host-h`** (`<= 8.0` ceiling!) / **`7.624 core-h`** (`<= 24.0` ceiling!).
    - **`w = 8` (20 updates):** `0.15451 s/upd` = **`0.07725 s/(M*upd)`** (**`8.932x`** speedup vs `0.690` baseline!), `CPU/wall = 6.740x` (`84.3%` parallel efficiency), peak WS **`0.835 GiB`**, `GC = (0, 0, 0)`, projected 52 stages = **`1.376 host-h`** (`<= 8.0` ceiling!) / **`8.236 core-h`** (`<= 24.0` ceiling!).
    - **Full `2,000,000`-scalar + `306,000`-pair bit-identity (`w=1 == w=4 == w=8`) verified `TRUE`** (`Weights`, `BestWeights`, `M`, `V`, `RowSteps`, `BestValMse = 344.058806`, and `PerUpdateConsumptionSha256 = 4C6E64E6...` on 20-step `w=4 == w=8` and `DBAB4E18...` on 2-step `w=1 == w=4 == w=8`).
- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - Sealed blind-safe output directory `scratch/ev02-additive/OS-PRE-2D-EV02-EVALBATCH-PERF-20270101-01/` (`35,455 B` = `0.033813 MiB <= 32 MiB`, `5/5` valid JSON, `0` blind-safety hits, `0` leftover temp dirs):
    - `manifest.json` (`10,103 B`, SHA-256 `A31F67100C42F4108F02EDC26C75024641B6712E783EBEF821E9A4D01F664A6E`)
    - `ev02_rehearse_synthetic.json` (`6,606 B`, SHA-256 `87DF3DBC3CB0CE06DD71126EA231ECF992C671B5795C95D9CAAEC20204FD3B7E`)
    - `synthetic_host_t_e2e_rehearsal.json` (`12,138 B`, SHA-256 `6A8BB574B583B0FBDAD7CDA3B2321103CB39487A859F3A70A2D00D5C235FE618`)
    - `synthetic_microbenchmark_2m.json` (`3,724 B`, SHA-256 `8A3C08F9FB2A1AE2C1660702ED7B98FF798FDB424A8973C517B66F9BB1EEF97E`)
    - `test_and_build_summary.json` (`2,884 B`, SHA-256 `DE0B1CF79B9F23B1C2E05E1F1447AF20201AA24415F4461FBCE4E4559857A5AB`)
  - Explicit absences / not run: `Training data/` reads or writes (`0`), `blind-audit`, `EV-02@0` (`replay`, `restart`, `base`, or `additive`) on the real corpus, `EV-03/04`, calibration, match scoring, oracle solves, production engine/search/eval/C++/WASM/Benchmark/Web edits, package installs, git commits/pushes. Zero `OS-PRE-2D` faults; zero invalidations to `SLICE-0-20270101-01`, `EV02-REPLAY-AT0-20270101-02`, `EV02-RESTART-AT0-20270101-01`, or any upstream sealed control.
- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - Non-learning `O-S-2027-01-01-28` local scratch: `35,455 B` (`0.033813 MiB <= 32 MiB`); **`0` `L07-CAP` debit**.
  - Global `L07-CAP` (`LEDGER-L07-20270101-01`, **100% UNCHANGED**): remaining **`116.679359` host-h, `948.617645` CPU core-h, `60.0` GPU-h, `31.935132 GiB` scratch, `100,000` trajectory games, `1,963,608` label attempts, `50,000` parent attempts**; all global slots unused (`2/2` acquisitions, `1/1` teacher switch, `1/1` `EV-05`, `1/1` `CTL-06`, `1/1` `INT-04`, `1/1` `INT-07`).
  - Protected inventory untouched (`0` debited, `0` accessed): `21,250` reserve + `86` `MPC_*_CONFIRM` + `1,417` `TEST_SEALED` = `22,753` protected families.
  - Last good / rollback tuple (`LAST`, unchanged): Incumbent `A` (`6840E3C0...`) + `REF-20270101-01` + `BASE-20270101-01` + `INV-20270101-01` + `STREAM-20270101-01` + `QUOTE-0-20270101-01` + `EARLY-0-20270101-01` + `EV01-FREEZE-AT0-20270101-01` + `SLICE-0-20270101-01`.
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`OS-PRE-2D` (`OS-PRE-2D-EV02-EVALBATCH-PERF-20270101-01`) — `PASS` & SEALED (`5.60x` SPEEDUP AT `w=4` -> `2.08` HOST-H / `7.62` CORE-H PROJECTED FOR 52 STAGES; `8.93x` SPEEDUP AT `w=8` -> `1.38` HOST-H / `8.24` CORE-H PROJECTED FOR 52 STAGES; `0` GC COLLECTIONS OVER 20 UPDATES AT 2M-SCALAR SCALE; `0.78–0.84 GiB` PEAK WS; 100% BIT-IDENTICAL `w=1 == w=2 == w=4 == w=8`, MIXED-WORKER `4+7+7==18` RESTART, AND STREAMED `PerUpdateConsumptionSha256` VS SEQUENTIAL ORACLE; `14/14` `ev02-rehearse`, `49/49` `Ev02|Ctl04|Ctl05` UNIT TESTS, `11/11` NEGATIVE CLI PROBES PASS; `6/6` REF BINARIES IMMUTABLE; `0` `Training data/` ACCESS; `0` `L07-CAP` DEBIT)**.
  - Next eligible checkpoint in order: **`EV-02@0 / base`** (`seedA` then `seedB`, fresh `L0` under `EV02-L0-RECIPE-AT0-V1` at `--workers 4` or `--workers 8`, projected `~1.38–2.08` host-h & `~7.62–8.24` CPU core-h per seed, comfortably inside the `8.0` host-h / `24.0` core-h ceilings), followed by **`EV-02@0 / additive`** (`L+` controls).
  - Owner stop: requires separate owner request and bounded `O-T` + `O-L` approval before accessing `Training data/` or running `EV-02@0 / base` (`seedA`/`seedB`). Stopped at the `OS-PRE-2D` checkpoint handoff.


---

## Governance Amendment — Git Development Branch Workflow (`feature/stello-8.0`) — 2027-01-02 — HOST-S (= HOST-T)

- **Owner directive:** Authorized creation of dedicated development branch `feature/stello-8.0` off immutable `main` baseline `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5` (`external/GameShell` `788d2d395d8282ce0ead7dc52d936f468bbab4b3`), updated plan/runbook Git rules (`Prompts/Developing Stello 8.0/README.md`, `Plans/stello-8-development-index.md`, `Plans/stello-8-development-03-integration.md`, `Prompts/Developing Stello 8.0/INT-08.md`), and committed the sealed `OS-PRE-2D` development tooling & findings checkpoint onto `feature/stello-8.0`.
- **Active Git policy going forward:**
  - `main` remains strictly untouched at `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`.
  - Agents **may commit** verified checkpoint changes (authorized source/test/plan edits and blind-safe `Plans/stello-8-development-findings.md` handoffs) onto `feature/stello-8.0` after verifying `git status` excludes `scratch/`, `Training data/`, model weights, and any private/protected data.
  - Agents **must ask the owner before pushing** `feature/stello-8.0` to a remote (and must never commit to `main`, push to `main`, force-push, merge to `main`, tag, or bump versions without explicit owner approval).
- **Invariance & ledger impact:** `0` `L07-CAP` debit (`LEDGER-L07-20270101-01` unchanged), `0` `Training data/` access, `0` code/binary rebuilds, `6/6` REF binaries and `OS-PRE-2D` `Stello.Trainer.{dll,exe}` bit-for-bit unchanged.


---

## EV-02@0 / base (`seedA`, `EV02-BASE-AT0-20270101-02-SEEDA`) — Fresh Full 52-Stage `L0` Fit on HOST-T (`PASS` & SEALED, `52/52` Stages `D12..D63`, `0` Diffs vs `EV02-REPLAY-AT0-20270101-02` / `SLICE-0-20270101-01`, `1.24` Host-h / `7.50` Core-h with `OS-PRE-2D` `--workers 8`) — 2027-01-02 — HOST-T (= HOST-S)

- **Unit@instance / checkpoint / run ID / parent entry and input IDs + digests:**
  - `EV-02@0` (Additive controls) / checkpoint **`base`** (checkpoint 3 of 4), finite key **`seedA`** (`0x57E1102027000001`; registered finite key list for `EV-02@0 / base`: `seedA` [`0x57E1102027000001`], `seedB` [`0x57E1102027000002`] — ONLY `seedA` executed here; `seedB`, `EV-02@0 / additive` [`L+`], `EV-03/04`, `DEV_FIXED`/`DEV_ROT_0` scoring, calibration, match scoring, oracle solves, source/code/build edits, package installs, and corpus writes **NOT run**) / Run & Artifact ID **`EV02-BASE-AT0-20270101-02-SEEDA`** (fresh full 52-stage run superseding ceiling-guard HOLD run `EV02-BASE-AT0-20270101-01-SEEDA`; quarantined `-01` artifacts left untouched).
  - Parent & sealed prerequisites re-verified pre-run (all git pins, submodule, `.gitignore`, and exact byte & SHA-256 matches verified before any corpus access):
    - Immutable `main` baseline: `bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`; active branch `feature/stello-8.0` entering `HEAD`: `51b72782b7a901adaac23cae4c1d95e50c2d4432`; submodule `external/GameShell`: `788d2d395d8282ce0ead7dc52d936f468bbab4b3`; `scratch/` git-ignored (`.gitignore:399`).
    - Pre-append `Plans/stello-8-development-findings.md`: `654,387 B`, SHA-256 `306F327A7703B380412389458B242BB05C5C8FAC76FD9F2FA746295AFA9B19EB`.
    - Sealed `OS-PRE-2D` tooling & verified Trainer binaries (`OS-PRE-2D-EV02-EVALBATCH-PERF-20270101-01`, re-verified immutable pre- and post-run): `manifest.json` (`10,103 B`, `A31F67100C42F4108F02EDC26C75024641B6712E783EBEF821E9A4D01F664A6E`), `Stello.Trainer.dll` (`2,362,880 B`, `70A8BDA7E37759CB87D672700CF8CFA33552EBE55CBB7F11E646C21D74EB4E57`), `Stello.Trainer.exe` (`162,816 B`, `E5A7588FD33C829286B4AE89EC7D188EA5AE81BCA09ABA665AFB1CEE44C924A3`).
    - Sealed `EV-02@0 / replay` PASS (`EV02-REPLAY-AT0-20270101-02`): `manifest.json` (`27,323 B`, `8E71BABC3BA3875E8C3B42F4DA3FF02B2FBD3989AE7B068BA49DD6B98ABA8219`), `replay_reconciliation.json` (`28,503 B`, `04ED6742F302FB78F0A1CA187D565169FBFE5A07626E1F8F29258266C8A101A7`).
    - Sealed `EV-02@0 / restart` PASS (`EV02-RESTART-AT0-20270101-01`): `restart_contract.json` (`9,706 B`, `0A85BD2BA98840490AAC8101917DCFE71E1F560A73B9651712E5F14CC947E187`), `manifest.json` (`25,616 B`, `FC784F908F6AB08E7841544A9C383D40B750CD891BC86B0E9E728ED451FA1558`), `restart_verification.json` (`34,099 B`, `E3BC485F48B50BA0A469D59CF4685BCD2745D35040B1FF8DAD685E6355D69E5B`).
    - Prior ceiling-guard HOLD record (`EV02-BASE-AT0-20270101-01-SEEDA`, verified untouched pre- and post-run): `manifest.json` (`32,717 B`, `391684C81AC064A06133328D9537B12E4C25F35248F3CF428CD2C34288D34AFD`), quarantined `l0_run.ckpt` (`38,199,046 B`, `1B2B0E5630C0AF9CB403304ECA5CFDD2B8A9CF66D1EBAB0C8E8771060764E88A`).
    - Sealed `SLICE(0)` (`SLICE-0-20270101-01` / `EV01-RECON-AT0-20270101-01`): `slice0.json` (`29,159 B`, `350DDA2C7348E23650F2EE72DC3B3F1DDEC3D0779798E65437954DF39A716352`), `manifest.json` (`11,991 B`, `784446F49AC37B9C68DA61B9E789B36F8D8B8CA3A3A4A868DC53AA32930A7FAD`).
    - Signed pre-results `@0` lock (`OD-01..OD-04`): `round0_lock_final.json` (`7,142 B`, `675D15E6586A4FFB2EF5BC4655021A2B9E1BF2F91D8680A0426EA7D12CF972F6`).
    - `6/6` REF binaries (`REF-20270101-01`) re-verified bit-for-bit immutable pre- and post-run (`bx_dll` `29031377...`, `clang-release` `29031377...`, `windows-ffi` `533BA83A...`, `wasm-st` `F1B0AB84...`, `wasm-mt` `1ED3AF54...`, incumbent `A = 6840E3C0...`).
- **Request and approvals / pin, host and active configuration / evidence and counterevidence:**
  - Owner approvals: `START-2027-01-01-01` (carried forward); custodian read-only corpus access **`O-T-2027-01-01-14`** (owner attests zero intervening access, modification, or use of any protected panel, reserve, confirmation role, or corpus stream since `EV02-BASE-AT0-20270101-01-SEEDA`; strictly read-only `TRAIN_CORE` + `VAL_EARLY_STOP` via `ev02-train` with active tiered blind exclusions mandatory plus pre-/post-run `blind-audit` `T-LOCK`; `0` corpus writes); learning checkpoint **`O-L-2027-01-01-14`** (fresh `EV-02@0 / base` `seedA` ONLY; ceilings: `<= 4.0` learning host-h, `<= 16.0` CPU core-h, `0` GPU-h, `<= 2.5 GiB` local scratch, `0` trajectory games, `0` label/parent attempts, `0` acquisition slots, `0` code/build edits, `0` corpus writes; blind-safe findings commit permitted on `feature/stello-8.0`, ask before pushing).
  - Host (`HOST-T = HOST-S`) idle pre-run: AMD Ryzen 7 7800X3D `8C/16T` non-hybrid, `96 MiB` L3, `31.14 GiB` RAM (`24.96 GiB` free pre-run, `19%` load), `327.62 GiB` free on `C:`, Windows 11 Home `10.0.26300`, High Performance (`8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c`), pre-run 2-second CPU busy `0.53%` (`99.47%` idle), `0` competing heavy workloads.
  - Registered fresh explicit `L0` recipe (`EV02-L0-RECIPE-AT0-V1`; explicitly does NOT claim `W3_clean6` reproduction): `stello16` + 1D/2D mobility, `60` stages (`D12..63` active, stages `7..58`), `u = 16`, `--mode l0 --max-per-discs 10000000 --smooth 0 --dedup best --pair-focus-norm parent --bg-weight 1.0 --dir-weights 4;4;8;8 --exact-weight 8.0 --close-weight 0.5 --pair-weight 1.0 --pair-min-gap 1.0 --pair-focus 1.0 --clip-pred 64.0 --train-role TRAIN_CORE --val-role VAL_EARLY_STOP --seed 0x57E1102027000001 --update-mode touched-only --schedule plateau --lr 0.05 --min-lr 0.0005 --patience 5 --max-halvings 5 --updates 200 --l2-prior 0.01 --weight-decay 0.0 --scalar-batch-size 0 --group-batch-size 0 --workers 8 --save-ckpt-every 25`.
  - **Evidence & counterevidence:**
    - Full 52-stage `L0` (`seedA`) completed uninterrupted (`resumes = 0`, exit code `0`, `status = L0_COMPLETED_VERIFIED`) in **`1.241333` host-h** (`4,468.7983 s` outer wall) and **`7.498416` CPU core-h** (`26,994.296875 s` CPU; `CPU/wall = 6.04x`), beating even the `OS-PRE-2D` `1.38` host-h / `8.24` core-h microbenchmark projection and finishing with **`69%` wall margin** and **`53%` CPU margin** under the `4.0` host-h / `16.0` core-h ceilings.
    - Real-corpus parity vs pre-`OS-PRE-2D` sequential `-01-SEEDA` across all 5 overlapping completed stages (`D12..D16`): **`5/5` bit-identical `PerUpdateConsumptionSha256`**, `5/5` identical `BestStep = 200`, `BestValMse` agreement `<= 4.52e-7` (matching to all 6 published decimals), and **`8.24x` measured wall speedup at `D16`** (`31.57 s` vs `259.98 s`). Peak stage `D46` (`6,170,678` unique scalars) completed in `99.81 s` wall (`617.72 s` CPU) with **`10.6011 GiB` polled / `10.8850 GiB` process peak working set** (`> 20.2 GiB` RAM headroom).
    - Counterevidence / limitations: ONLY `seedA` (`0x57E1102027000001`) is fitted here — `EV-02@0 / base` is a partial checkpoint until paired `seedB` (`0x57E1102027000002`) completes identically, and `DEV_FIXED` / `DEV_ROT_0` anchor regret is intentionally **NOT scored** here. All `52/52` stages reached the `200`-update cap with `BestStep = 200` and `0` early stops (confirming full-batch `lr = 0.05` decreases `VAL_EARLY_STOP` MSE monotonically through step 200 on every stage, with `207,051,959` step scalar consumptions [`0.375%` of `55.27B`] and `156,749` step pair consumptions clamped at `|pred| > 64.0` with strictly zero outside gradient).
- **Registered coverage, method, tolerances, failure rules / actual tests and denominators:**
  - **Pre- & Post-Run `T-LOCK` Continuity (`Stello.Trainer.exe blind-audit --checks lock`):** Pre (`t_lock_pre.json`, `0.384590 s` wall / `0.421875 s` CPU) and Post (`t_lock_post.json`, `0.396089 s` wall / `0.390625 s` CPU) `t_lock` payloads verified **100% bit-identical** to each other and to `-01-SEEDA` (`status = verified`, `20/20` entries, `0` mismatches/missing, `ChecksumListSha256 = 5B738F53...`, `PartitionSha256 = 0D985289...` [`67,245` families], `PanelsManifestSha256 = 8933470E...` [`14` panels, `22,150` starts, `0` role violations], `0` intervening corpus writes [latest-write UTC unchanged: manifests `2026-12-20T00:08:06.6667865Z`, corpus top-dir `2026-12-20T23:28:37.7104336Z`, benchmark-results `2026-12-31T06:34:43.3418768Z`]).
  - **Strict `52/52` Contract & Stream Reconciliation vs `EV02-REPLAY-AT0-20270101-02` & `SLICE-0-20270101-01`:**
    - `StreamConfigDigestSha256 = 525626B888EBC575831DE9D2CCF5A5D843B1E5087793832E09CF0D9F9D8D6ABC` (**EXACT MATCH**).
    - `OptimizerConfigDigestSha256 = 1300F4E557A6B5BBEB0484BF7F65249AA927356BF5B813327BEC66AE7D91614E` (**EXACT MATCH**).
    - `AggregatePreShuffleConsumptionSha256 = 80FDC9792725ABE4C0ED332A64979AC8B00307979F49C8CCA89435AF77E5A8A8` (**EXACT MATCH**; **`52/52`** per-stage `PreShuffleConsumptionSha256` bit-identical, `0` diffs).
    - `AggregatePerUpdateConsumptionSha256 = 56308492F87DF3D12E82DFE9DFB5FC82954AA60C400F788A05D56A84A52DB50B` (`10,400` total updates across `52/52` stages).
    - **`TRAIN_CORE` (`0` per-disc field diffs across `52/52` discs):** `276,341,778` unique scalars, `402,860` unique parents (`401,234` with pairs, `1,626` zero-pair), `18,136,553` reliable pairs, `1,794,732.1235` parent-mode pair mass (`max_abs_diff = 0.0` vs `EV02-REPLAY-AT0-20270101-02`).
    - **`VAL_EARLY_STOP` (`0` per-disc diffs across `52/52` discs):** `361,764` deep `D12..58` (`ValEarlyStopExcludedByHigherTierBg = 6` at `D15 +2, D16 +2, D18 +1, D52 +1`) + `685,085` bg `D59..63`, **`0` leaked rows**, **`0` unexpected caps or neighbor/validation fills**.
    - **Integrity & reload gates:** `0` `ZeroUpdateScalarRows`, `0` `FeaturePairOnlySkippedWeights`, `0` `TotalStepPairOnlyWeightTouches`, **`0` independent integer oracle diffs**, **`D4InvarianceVerified = true`**, `l0.bin` reloaded & verified, `l0.l0raw` (`EV02L0RW` v1, `u = 16`, `276,341,778` raw ticks, `max_abs_raw_tick = 1,896`, embedded `l0.bin` & `preSha` digests + trailing SHA-256) independently header/length/SHA-256 verified, `l0.float.ckpt` (`SRND` v1, `60` stages) SHA-256 verified.
    - **Selected milestone stage convergence (`VAL_EARLY_STOP` MSE `initial -> best`, all `200/200` updates, `BestStep = 200`):** `D12` `167.321 -> 11.9492`, `D16` `269.299 -> 11.6845`, `D20` `292.718 -> 13.9333`, `D30` `339.899 -> 19.3045`, `D40` `411.532 -> 27.9911`, `D46` `489.998 -> 37.8428`, `D51` `529.740 -> 41.3455` (max), `D58` `506.768 -> 28.6226`, `D59` `618.766 -> 26.6705`, `D63` `546.496 -> 0.5786` (min).
  - **Post-run immutability & blind safety:** `6/6` REF binaries, `OS-PRE-2D` `Stello.Trainer.{dll,exe}`, and quarantined `-01-SEEDA` artifacts re-verified bit-for-bit unchanged; blind-safety scan across all `7` JSON files (including `manifest.json`) returned **`0` hits**. Transient `l0_run.ckpt` (`133,338,604 B`, verified SHA-256 `CFABBA98D255B4B84990BA8E3E7E8914825C4517FDBD46342428889FB7D50FC8`) was cleanly removed after verification to save `0.124 GiB` of `L07-CAP` scratch.
- **Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations:**
  - Sealed blind-safe output directory under git-ignored `scratch/ev02-additive/EV02-BASE-AT0-20270101-02-SEEDA/` (`10` files total, **`1,249,697,687 B` = `1.163872 GiB <= 2.5 GiB` ceiling**; peak transient during `l0.l0raw` streaming **`2.317358 GiB <= 2.5 GiB`**; `7/7` valid JSON; **`0` blind-safety hits**):
    - **Frozen integer `L0` (`seedA`):** `l0.bin` (`10,918,982 B`, SHA-256 **`7CB049A8B96D6AB01FB7E61832D4CFB4528B49C19B56B2E392CED6B75D2DA436`**)
    - **Unrounded raw-tick cache (`seedA`, `EV02L0RW`, `276,341,778` boards, `max_abs_raw_tick = 1,896`):** `l0.l0raw` (`1,105,367,302 B`, SHA-256 **`AE1483FBEE5492B05EDE838F3AFDC3796B9D6D647870C6EA5DE32915658DA602`**)
    - **Float stage checkpoint (`seedA`, `SRND` v1, `60` stages):** `l0.float.ckpt` (`133,245,912 B`, SHA-256 **`1F59C1B60CAEF35E12EF168F06FFA77892304A5E4EB304D134EAA097E8C006FF`**)
    - **Run manifest:** `manifest.json` (`34,215 B`, SHA-256 **`99F77A793A2A3184095C1D9E886D2C3EB8C2C86A7451CA22990D2087492E8172`**)
    - **Blind-safe run report:** `l0_seedA_run.json` (`117,551 B`, SHA-256 **`1CECB80A82203387EA7CD8D9E8F41F025929525B23945082B60CFD6618F98A0A`**)
    - **T-LOCK & timing records:** `t_lock_pre.json` (`6,112 B`, `D021C10C...`), `t_lock_post.json` (`6,111 B`, `C7072932...`), `timing_l0_seedA.json` (`864 B`, `ADFC5F15...`), `timing_t_lock_pre.json` (`317 B`, `7BBDF217...`), `timing_t_lock_post.json` (`321 B`, `91973909...`).
  - Explicit absences / not run: `EV-02@0 / base` (`seedB`), `EV-02@0 / additive` (`L+` refit & `L+` F16), `EV-03/04`, `DEV_FIXED`/`DEV_ROT_0` anchor scoring, calibration, match scoring, oracle solves, code/build edits (`0`), package installs (`0`), corpus writes (`0`), pushes (`0`). Zero faults; zero invalidations to any upstream sealed control; supersedes HOLD run `EV02-BASE-AT0-20270101-01-SEEDA`.
- **Costs, exposures and slots: before, reserved, used, remaining / last good tuple:**
  - Measured `EV02-BASE-AT0-20270101-02-SEEDA` debit (`O-L-2027-01-01-14` + `O-T-2027-01-01-14`; all 3 `Stello.Trainer.exe` invocations summed: `0.384590 + 4,468.798300 + 0.396089 = 4,469.578979 s` outer wall; `0.421875 + 26,994.296875 + 0.390625 = 26,995.109375 s` CPU [`26,325.546875 s` user + `669.562500 s` privileged]):
    - **`1.241550` host-h** (`<= 4.0` ceiling), **`7.498641` CPU core-h** (`<= 16.0` ceiling), **`0.0` GPU-h** (`<= 0`), **`1.163872 GiB` (`1,249,697,687 B`; peak transient `2.317358 GiB <= 2.5 GiB`) local scratch**, **`0` trajectory games**, **`0` label attempts**, **`0` parent attempts**, **`0` acquisition slots spent**.
  - Global `L07-CAP` (`LEDGER-L07-20270101-01`, before: `116.679359` host-h / `948.617645` core-h / `60.0` GPU-h / `31.935132 GiB` scratch / `100,000` games / `1,963,608` labels / `50,000` parents; cumulative used after: `4.562191` / `18.880996` / `0.0` / `1.228740` / `0` / `36,392` / `0`):
    - **Remaining after `EV02-BASE-AT0-20270101-02-SEEDA`:** **`115.437809` host-h, `941.119004` CPU core-h, `60.0` GPU-h, `30.771260 GiB` scratch, `100,000` trajectory games, `1,963,608` label attempts, `50,000` parent attempts**.
  - Global slots unused (all unchanged): **`2/2` acquisitions, `1/1` proposed teacher switch (`EV-07`), `1/1` distinguishing check (`EV-05`, bypassed at `@0`), `1/1` early contrast (`CTL-06`, bypassed at `@0`), `1/1` dependent contrast (`INT-04`), `1/1` native confirmation look (`INT-07`)**.
  - Protected inventory untouched (`0` debited, `0` accessed): `21,250` reserve + `86` `MPC_*_CONFIRM` + `1,417` `TEST_SEALED` = `22,753` protected families.
  - Last good / rollback tuple (`LAST`, intact): Incumbent `A` (`6840E3C0...`) + `REF-20270101-01` + `BASE-20270101-01` + `INV-20270101-01` + `STREAM-20270101-01` + `QUOTE-0-20270101-01` + `EARLY-0-20270101-01` + `EV01-FREEZE-AT0-20270101-01` + `SLICE-0-20270101-01`.
- **Status / next missing checkpoint or eligible unit and prerequisites / owner stop:**
  - Status: **`EV-02@0 / base` (`seedA`, `EV02-BASE-AT0-20270101-02-SEEDA`) — `PASS` & SEALED (`52/52` STAGES `D12..D63` COMPLETED UNINTERRUPTED AT `--workers 8` IN `1.241550` HOST-H / `7.498641` CPU CORE-H; `0` DIFFS VS `EV02-REPLAY-AT0-20270101-02` & `SLICE-0-20270101-01`; `52/52` PRE-SHUFFLE SHA-256 MATCH; `5/5` `D12..D16` PER-UPDATE BIT-IDENTICAL TO `-01-SEEDA` AT `8.24x` SPEEDUP; `0` LEAKED `VAL_EARLY_STOP` ROWS; `0` ORACLE DIFFS; `D4` VERIFIED; FROZEN `l0.bin` [`7CB049A8...`] + `l0.l0raw` [`AE1483FB...`, `276,341,778` TICKS] + `l0.float.ckpt` [`1F59C1B6...`] SEALED; `T-LOCK` PRE==POST BIT-IDENTICAL; `6/6` REF & TRAINER BINARIES IMMUTABLE; `0` CORPUS WRITES; `0` BLIND-SAFETY HITS)**.
  - Next missing finite key in order: **`EV-02@0 / base` for `seedB` (`0x57E1102027000002`)** under identical `EV02-L0-RECIPE-AT0-V1` and `--workers 8` (projected `~1.24` host-h, `~7.50` CPU core-h, `~1.16 GiB` sealed / `~2.32 GiB` peak transient scratch), followed by **`EV-02@0 / additive`** (`L+` refit & `L+` F16 controls).
  - Owner stop: requires separate owner request and bounded `O-T` + `O-L` approvals before running `seedB` or `EV-02@0 / additive`. Stopped at the `EV-02@0 / base` (`seedA`) checkpoint handoff.
