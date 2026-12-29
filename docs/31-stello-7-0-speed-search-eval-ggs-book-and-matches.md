# 31 – Stello 7.0: speed, search, evaluation, GGS, book and matches

[Back to the index](README.md)

> [!IMPORTANT]
> **Release highlight.** **Stello 7.0** builds directly on Stello 6.0 ([chapter 30](30-stello-6-0-bugs-speed-threads-search-eval-and-book.md)) with `SP01`–`SP05` search/speed/eval improvements, the `P5.1` linear evaluation, permanent AVX-512/AVX2 ISA containment (`stello_isa_containment`, `zmm = 0`), Windows `2 MiB` large memory pages on by default, **Stello GGS**, and the **`10,010`-position** Format `v3` opening book with deviation-aware learning. Across `38` final timed matches on `starts-v6.txt` without opening books, Stello 7.0 beats **Stello 6.0** directly at all six clocks (`+17` to `+32` Elo, `98.4–100.0 %` LOS), **Egaroucid `7.8.4`** (`+60` to `+285` Elo, `100.0 %` LOS), and **Edax AVX `4.5.7`** (`+2` to `+38` Elo), solves FFO `#40–59` faster than `Edax 4.7`, `Edax AVX 4.5.7`, `Egaroucid 7.8.4`, and `Egaroucid 8.0.0` at `32 MiB`, and establishes equal-clock baselines against the new FM and neural engines (`Edax FM 4.6`, `Kuroobi 0.1.0`, `neural-reversi 6.4.0`, and `Egaroucid 8.0.0`).

## In short

Developed on branch `feature/stello-7.0` on Windows x64 (**AMD Ryzen 7 7800X3D**, 8 cores / 16 threads, Zen 4 + AVX-512VL + GFNI; logged in [making-stello-7-0-plan.md](../Plans/making-stello-7-0-plan.md) and [making-stello-7-0-findings.md](../Plans/making-stello-7-0-findings.md)):

- **Phases 0–5 (`P5.1` linear evaluation & `SP01`–`SP05`):** Preserved `stello-v6` (`A822E13B...`), adopted the `P5.1` linear `stello16` + 2D mobility evaluation ([stello-eval.bin](../Stello.Net/Book/stello-eval.bin), `9,154,938` B, SHA-256 `6840E3C0...`), and completed `SP01`–`SP05` speed, search, and clean-corpus provenance audits (deferring full clean-corpus FM/NNUE tracks to Stello 8.0).
- **Stello GGS:** Added the standalone `Stello.Ggs` / `Stello.Ggs.App` client connecting Stello to the Generic Game Server with match clocks, GGF archiving, new-game hold, deviation-aware post-game learning, dark sidebar UI, players/saved opponents, challenge window & decline formulas, adjourn/resign/resume, chat, results & rating/evaluation graphs, tournaments, and console filter/search/copy/save/commands.
- **Permanent ISA-containment fix (`zmm = 0`):** Fixed three linker/LTCG AVX-512/AVX2 leak mechanisms across Clang `lld-link`/`ld.lld` and MSVC `/LTCG` (split `stello_core_base`/`stello_core_isa` objects and per-target `/GL`) and added CTest targets `stello_isa_checker` and `stello_isa_containment`.
- **Phase 6 — Format `v3` book & `10,010`-position `v7` master:** Added `BookDeviation` (`text format 3` / `STBK v3`, `EngineVersion = 7`), replaced legacy `addedOnly` learning with bottom-up deviation-aware learning (`MaxGamePly = 36, MaxPliesAfterBookExit = 10`), added offline `fill --bridges` (`10` verified bridges), and rebuilt the `10,010`-position master book (`234,645` B raw, `0` unsupported proofs).
- **Phase 6b — Windows large memory pages (`Gate LP7`):** Enabled `2 MiB` `MEM_LARGE_PAGES` allocation by default on Windows (`SeLockMemoryPrivilege`, silent fallback otherwise; `STELLO_LARGE_PAGES=off` disables it), retaining `32 MiB` (`hash-bits=19`) as the default hash size.
- **Phase 7 — Final `7.0.0` verification & matches:** `38` timed matches (adding native **Egaroucid `8.0.0`** as `engine=egaroucid8-cpp`; `#33` `neural-reversi 15s 1t` dropped by owner request), final FFO `#40–59` + equal-hash 8-engine solver comparison (`48` runs, `0` wrong scores), and `18` `std-level` `1 / 5 / 10` evaluation matches.

---

## Phases 0–6 engineering summary

### Evaluation & clean-corpus audits (`P5.1` & `SP05`)

Stello 7.0 ships the `P5.1` linear `stello16` + `48 × 48` 2D legal-mobility evaluation (`p51-s16-t3pure-k50mh`, `9,154,938` B). Under `SP05`, `17.43M` 100 %-provenance deep positions were built with lockstep `.prov` sidecars (`0` leaks), confirming that the remaining `-14` Elo gap of a clean-only `stello16` model against incumbent `P5.1` was pure midgame deep-data volume (`450k` vs `4.8M` deep rows/stage at `d=24..39`). By owner decision, Stello 7.0 keeps incumbent `P5.1` while handing the clean corpus and unexposed reserve manifests to Stello 8.0 (FM / NNUE evaluation tracks).

### Permanent AVX-512 / AVX2 ISA-containment fix

An audit found that shipped `v6.0` (`stello_engine_v6.dll`) leaked AVX-512 EVEX instructions into non-V4 callers via archive member load order (`search_v4.cpp.obj` pulled before `board.cpp.obj`). Stello 7.0 fixes all three root causes:

1. Split `stello_core` into `stello_core_base` and `stello_core_isa` (`OBJECT` libraries) so baseline `.obj` files always precede ISA `.obj` files on `lld-link`, `link.exe`, and `ld.lld`.
2. Applied MSVC `/GL` strictly to baseline targets so `/LTCG` never inlines `/arch:AVX512`/`/arch:AVX2` callees into baseline CPUID dispatchers.
3. Moved non-hot helpers out-of-line into baseline translation units and added [check_isa_containment.py](../Stello.Cpp/cmake/check_isa_containment.py) + CTest targets `stello_isa_checker` and `stello_isa_containment` verifying `zmm = 0`, `0` AVX-512 leaks, `0` AVX/AVX2/BMI leaks, and `0` illegal cross-tier call edges.

### Windows large memory pages (Phase 6b, Gate LP7)

[large_pages.cpp](../Stello.Cpp/src/core/large_pages.cpp) allocates the hash table in `2 MiB` pages on Windows when the account holds `SeLockMemoryPrivilege` (enabled via [enable-large-pages.ps1](../Stello.Net/tools/enable-large-pages.ps1)), silently falling back to normal pages otherwise (`STELLO_LARGE_PAGES=off` disables it). Across a `100`-run alternating suite on the 7800X3D:

- At `32 MiB` (`hb=19`), large pages are neutral for a single engine and **`+2.58 %` NPS** with `8` concurrent engines (`40.33M -> 41.37M`).
- At `64 MiB–1 GiB`, large pages cut `midgame-deep d20` time by **`−3.5 %` to `−7.9 %`** (`−0.4 %` to `−1.1 %` on FFO `1t`).
- Because larger tables did not beat `32 MiB` by `2 %`, the default hash size stays **`32 MiB` (`hash-bits=19`)** for both timed play and solving/analysis.

### Book Format `v3`, unified deviation-aware learner, & `10,010`-position `v7` book

- **Format `v3` (`EngineVersion = 7`):** Stores at most one unbooked best move (`BookDeviation`) per incomplete position (`text format 3`, `STBK` v3; backward-compatible readers for `v2`). `OpeningBook.TryGetMove` is untouched.
- **Unified learner (`exit+10, cap 36`):** Replaces legacy `addedOnly` across `Stello.BookTool learn`, desktop *Evaluate Book* / self-play, and Stello GGS with bottom-up `BookMinimax.RunAndPromoteBeatingDeviations`, matching peak recovery (`8/16`) with fewer searches/game (`28.3` vs `32.1`) and `3.4×` less move bloat.
- **Master book pipeline:** `trim` (`6,000 -> 4,431`) → `60 s` `recalc` → `calclib` (`5,090` probes, `+678` moves) → `exit-repair` → DOE `expand` (`10,000` pos) → `fill --verify-beats --bridges` (`10` verified bridges) → **`10,010` positions, `16,944` moves, `6,626` `60 s` leaves, `9,984/9,984` deviations, `0` unlinked, `0` unsupported proofs** ([opening-book.bin](../Stello.Net/Book/opening-book.bin) `234,645` B raw / `88,793` B gzip-9 / `74,338` B brotli-11).
- **Post-learning check:** Learning `15` archived `panel-ply5` games (`48m 14s`, `3.2 min/game`) scored `50.7 %` (`49.2–52.3 %`, `+0.1` discs/g) on unseen disjoint `panel-ply6-eval` with `0` warnings.

---

## Phase 7: final matches, equal-hash FFO, and `std-level` suite

All runs used staged `clang-release\stello_engine.dll` (SHA-256 `5164318BB00DCE7929DA932FFB3E3EB0FF996D96C9163C62A083104A2C1ED6BF`, `Large memory pages: yes`, `hb=19` = `32 MiB`, `book=off`, `starts-v6.txt`) on Windows 11 **`Høj ydeevne`** (`PERFEPP=0%`). External engines added in Stello 7.0: **Edax FM `4.6`** (`wEdax-x86-64-v4.exe`, `42.5 MB` `eval.dat`), **Kuroobi `0.1.0`** (`kuroobi-gtp.exe`, `192 MiB` fixed match TT), **neural-reversi `6.4.0`** (`cli.exe gtp`, `32 MiB` match TT), and **Egaroucid `8.0.0`** (`egaroucid8-runner.exe`, `hb=20` = `32 MiB`, pinned resource validation, `double` `prob` parsing, selectivity index mapping, and cold `lttable` reset).

### Timed engine matches (`38` matches, standard Elo, `book=off`)

`587` starts (`1,174` games) per match, except `2,000 ms 8t` (`--max-starts 300`, `600` games). `B` = Stello `7.0`.

| Opponent (`A`) | `100 ms 1t` | `100 ms 8t` | `500 ms 1t` | `500 ms 8t` | `2000 ms 1t` | `2000 ms 8t` (`300`s) |
|---|---:|---:|---:|---:|---:|---:|
| `stello-v6` | **+32** (`54.6 %`) | **+24** (`53.4 %`) | **+23** (`53.3 %`) | **+31** (`54.5 %`) | **+24** (`53.5 %`) | **+17** (`52.4 %`) |
| `egaroucid-cpp` (`7.8.4`) | **+285** (`83.7 %`) | **+142** (`69.4 %`) | **+147** (`69.9 %`) | **+60** (`58.6 %`) | **+70** (`59.9 %`) | **+64** (`59.1 %`) |
| `egaroucid8-cpp` (`8.0.0`) | **+164** (`72.0 %`) | **−24** (`46.6 %`) | **+40** (`55.7 %`) | **−72** (`39.8 %`) | **−62** (`41.2 %`) | **−72** (`39.8 %`) |
| `edax-avx` (`4.5.7`) | **+38** (`55.5 %`) | **+19** (`52.8 %`) | **+25** (`53.6 %`) | **+2** (`50.3 %`) | **+11** (`51.6 %`) | **+8** (`51.2 %`) |
| `edax-fm` (`4.6`) | **−16** (`47.7 %`) | **−13** (`48.1 %`) | **−19** (`47.3 %`) | **−25** (`46.3 %`) | **−39** (`44.4 %`) | **−29** (`45.8 %`) |
| `kuroobi` (`0.1.0`) | **−106** (`35.1 %`) | **−92** (`37.0 %`) | **−78** (`39.0 %`) | **−55** (`42.2 %`) | **−48** (`43.2 %`) | **−9** (`48.7 %`) |
| `neural-reversi` (`6.4.0`) | — | — | — | — | **−79** (`38.9 %`) | **−60** (`41.4 %`) |

Full W/D/L, 95 % CIs, Pair-Disc Elos, NPS, and `300`-start `6.0` comparisons are recorded in [making-stello-7-0-findings.md](../Plans/making-stello-7-0-findings.md#phase-7-final-matches-equal-hash-solver-comparison--level-1510-evaluation-matches). Match `#33` (`neural-reversi 15s 1t`) was dropped by owner decision. Differences between `egaroucid-cpp` (`7.8.4`) and `egaroucid8-cpp` (`8.0.0`) are indirect comparisons through Stello `7.0`.

### Equal-hash FFO `#40–59` solver comparison (`0` wrong scores across `48` runs)

Whole-pass seconds (`pass 1` of `#40–49` + `pass 1` of `#50–59`; `neural-reversi` solves all 20 in one run):

| Engine | `32 MiB 1t` | `32 MiB 8t` | `32 MiB 16t` | `1 GiB 1t` | `1 GiB 8t` | `1 GiB 16t` | Large Pages |
|---|---:|---:|---:|---:|---:|---:|---|
| `neural-reversi 6.4.0` | **119.48 s** | **16.51 s** | **12.67 s** | **116.95 s** | **15.72 s** | **12.36 s** | yes (auto) |
| `kuroobi 0.1.0` | 124.28 s | 17.74 s | 15.15 s | 119.53 s | 18.21 s | 14.94 s | no |
| **`stello 7.0`** (`hb=19/24`) | 197.90 s | 29.81 s | 25.89 s | 199.95 s | 31.25 s | 26.30 s | **yes** |
| `egaroucid 8.0.0` (`hb=20/25`) | 231.47 s | 35.83 s | 27.35 s | 220.54 s | 32.93 s | 25.88 s | no |
| `edax-avx 4.5.7` (`hb=21/26`) | 261.37 s | 38.59 s | 27.60 s | 285.88 s | 42.30 s | 30.74 s | no |
| `edax 4.7` (`hb=21/26`) | 278.24 s | 41.37 s | 31.13 s | 297.38 s | 45.37 s | 33.64 s | no |
| `egaroucid 7.8.4` (`~48 MiB / ~1.5 GiB`)* | 325.46 s | 58.30 s | 46.24 s | 247.71 s | 42.04 s | 31.59 s | no |
| `edax-fm 4.6` (`hb=21/26`) | 401.86 s | 48.78 s | 39.14 s | 495.42 s | 61.48 s | 46.11 s | no |

*\*Egaroucid `7.8.4` uses 24-byte entries plus two guard entries (`~48 MiB / ~1.5 GiB` active).*

### Level `1 / 5 / 10` (`std-level`) evaluation matches (`18` matches, `1,174` games each)

Standard Game Elo (and Pair-Disc Elo in parentheses) for `v70`:

| Opponent (`A`) | `L1` (exact `<=2`) | `L5` (exact `<=10`) | `L10` (exact `<=20`) |
|---|---:|---:|---:|
| `stello-v6` | **+6** (`+4`) | **0** (`+9`) | **−1** (`+1`) |
| `egaroucid-cpp` (`7.8.4`) | **+85** (`+122`) | **+66** (`+86`) | **+40** (`+62`) |
| `egaroucid8-cpp` (`8.0.0`, MPC-off, lazy leaves) | **−35** (`−61`) | **−99** (`−158`) | **−82** (`−129`) |
| `edax-avx` (`4.5.7`) | **+114** (`+173`) | **+103** (`+147`) | **+68** (`+106`) |
| `edax-fm` (`4.6`) | **−8** (`−2`) | **−36** (`−59`) | **−61** (`−93`) |
| `kuroobi` (`0.1.0`) | **−270** (`−398`) | **−232** (`−371`) | **−177** (`−301`) |

*(Default `egaroucid8-cpp` builds apply a `±6` disc lazy-leaf shortcut even at `100 %` MPC-off; `neural-reversi` cannot disable selective search.)*

---

## `7.0.0` verification & artifact sizes

- **C++20 presets (`5/5` built, `0` warnings, `5/5` CTest targets each):** `clang-release`, `clang-native`, `msvc-release`, `msvc-native`, and `clang-sanitized` (ASan+UBSan), including `stello_isa_checker` and `stello_isa_containment`. `stello-cpp.exe version` → **`7.0.0 (70000)`**.
- **Zero-ZMM audit (`llvm-objdump -d`):** `zmm = 0` on `windows-ffi/stello_engine.dll`, `clang-release/stello_engine.dll`, and `clang-native/stello_engine.dll`.
- **`.NET` Release build (`-warnaserror -p:NuGetAudit=false -p:StelloWasmThreads=required`):** `0` warnings, `0` errors *(without `-p:NuGetAudit=false`, only pre-existing transitive `NU1903` on `Microsoft.Extensions.Validation 10.0.12` failed)*.
- **Tests:**
  - `Stello.Engine.Tests`: **`566 / 566`** passed
  - `Stello.Net.Tests`: **`131 / 131`** passed *(including the desktop stop test)*
  - `Egaroucid.Engine.Tests`: **`177`** passed, `0` failed, `8` optional skipped
  - `Stello.Ggs.Tests`: **`339 / 339`** passed *(non-US decimal-separator test fix in `EvalPlotTests.cs` and `GamesTests.cs`)*
  - WASM Node (`engine.test.mjs`, `engine-mt.test.mjs`): **`20 / 20`** passed
  - `Stello.BookTool verify`: **`10,010` positions, `16,944` moves, `9,984 / 9,984` deviations (`0` missing)**, exit `0`

### Exact `7.0.0` artifact sizes (raw / gzip-9 / brotli-11)

| Artifact | Raw | Gzip-9 | Brotli-11 | SHA-256 prefix |
|---|---:|---:|---:|---|
| `clang-release/stello_engine.dll` | `10,039,808` B | `9,535,050` B | `9,415,373` B | `099A43DCE9A8` |
| `windows-ffi/stello_engine.dll` | `10,039,808` B | `9,535,050` B | `9,415,305` B | `026651249773` |
| `Stello.Net/Book/stello-eval.bin` | `9,154,938` B | `9,141,814` B | `9,143,930` B | `6840E3C0EFD9` |
| `Stello.Net/Book/opening-book.bin` | `234,645` B | `88,793` B | `74,338` B | `1580DF8B5B54` |
| `wwwroot/engine/stello_wasm.js` | `10,543` B | `2,757` B | `2,459` B | — |
| `wwwroot/engine/stello_wasm_bg.wasm` | `9,532,175` B | `9,260,697` B | `9,236,780` B | — |
| `wwwroot/engine-mt/stello_wasm.js` | `10,543` B | `2,757` B | `2,459` B | — |
| `wwwroot/engine-mt/stello_wasm_bg.wasm` | `9,567,554` B | `9,275,060` B | `9,247,475` B | — |

## Where in the code

- **Large memory pages:** [Stello.Cpp/src/core/large_pages.cpp](../Stello.Cpp/src/core/large_pages.cpp), [Stello.Net/tools/enable-large-pages.ps1](../Stello.Net/tools/enable-large-pages.ps1)
- **ISA containment:** [Stello.Cpp/CMakeLists.txt](../Stello.Cpp/CMakeLists.txt), [Stello.Cpp/cmake/check_isa_containment.py](../Stello.Cpp/cmake/check_isa_containment.py), [Stello.Cpp/tests/check_isa_containment_tests.py](../Stello.Cpp/tests/check_isa_containment_tests.py)
- **Linux clang 21 / libstdc++ 15 fixes:** [Stello.Cpp/src/endgame/bits.hpp](../Stello.Cpp/src/endgame/bits.hpp), [Stello.Cpp/src/endgame/bits_avx2.hpp](../Stello.Cpp/src/endgame/bits_avx2.hpp)
- **Book Format `v3` & learner:** [BookTextFormat.cs](../Stello.Net/Stello.Engine/BookTextFormat.cs), [BookBinaryFormat.cs](../Stello.Net/Stello.Engine/BookBinaryFormat.cs), [BookLearner.cs](../Stello.Net/Stello.Engine/BookLearner.cs), [BookMinimax.cs](../Stello.Net/Stello.Engine/BookMinimax.cs), [BookFiller.cs](../Stello.Net/Stello.Engine/BookFiller.cs)
- **Stello GGS:** [Stello.Net/Stello.Ggs](../Stello.Net/Stello.Ggs), [Stello.Net/Stello.Ggs.App](../Stello.Net/Stello.Ggs.App)
- **External match adapters:** [EdaxMatchPlayer.cs](../Stello.Net/tools/Stello.Benchmark/EdaxMatchPlayer.cs), [GtpMatchPlayer.cs](../Stello.Net/tools/Stello.Benchmark/GtpMatchPlayer.cs), [EgaroucidCppMatchPlayer.cs](../Stello.Net/tools/Stello.Benchmark/EgaroucidCppMatchPlayer.cs), [runner.cpp](../Stello.Net/tools/Egaroucid.Runner/runner.cpp)

## Tests

- `Stello.Cpp/tests/` (`stello_tests`, `stello_cli_version`, `stello_cli_microbench`, `stello_isa_checker`, `stello_isa_containment`)
- `Stello.Net/Stello.Engine.Tests/` (including `ExternalMatchAdapterTests`, `Sp05AuditTests`, and `v3` book/learner tests)
- `Stello.Net/Stello.Net.Tests/`, `Stello.Net/Egaroucid.Engine.Tests/`, `Stello.Net/Stello.Ggs.Tests/`
- `Stello.Cpp/tests/wasm/engine.test.mjs` and `engine-mt.test.mjs`

## Further reading

- [Plans/making-stello-7-0-findings.md](../Plans/making-stello-7-0-findings.md): full Phase 0–7 logs, provenance, and numbers.
- [Plans/Investigation of Egaroucid 8 and possible ideas for Stello 8 and-or Stello 9.md](../Plans/Investigation%20of%20Egaroucid%208%20and%20possible%20ideas%20for%20Stello%208%20and-or%20Stello%209.md): technical analysis of Egaroucid `8.0.0`.
- [References](33-references.md#31-stello-70-speed-search-evaluation-ggs-book-and-matches): Edax FM, Kuroobi, neural-reversi, Egaroucid 8.0.0, and GGS links.

---

Previous: [30 Stello 6.0: bugs, speed, threads, search, evaluation and book](30-stello-6-0-bugs-speed-threads-search-eval-and-book.md) · Next: [32 Glossary](32-glossary.md)
