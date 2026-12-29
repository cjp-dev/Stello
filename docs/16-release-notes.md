# 16 – Release notes

[Back to the index](README.md)

> [!IMPORTANT]
> **Stello 7.0 milestone.** **Stello 7.0** builds directly on Stello 6.0 ([evolution 15](stello-evolution/15-stello-6-0-bugs-speed-threads-search-eval-and-book.md)) with `SP01`–`SP05` search/speed/eval improvements, the `P5.1` linear evaluation, permanent AVX-512/AVX2 ISA containment (`stello_isa_containment`, `zmm = 0`), Windows `2 MiB` large memory pages on by default, **Stello GGS**, and the **`10,010`-position** Format `v3` opening book with deviation-aware learning. Across `38` final timed matches on `starts-v6.txt` without opening books, Stello 7.0 beats **Stello 6.0** directly at all six clocks (`+17` to `+32` Elo, `98.4–100.0 %` LOS), **Egaroucid `7.8.4`** (`+60` to `+285` Elo, `100.0 %` LOS), and **Edax AVX `4.5.7`** (`+2` to `+38` Elo), solves FFO `#40–59` faster than `Edax 4.7`, `Edax AVX 4.5.7`, `Egaroucid 7.8.4`, and `Egaroucid 8.0.0` at `32 MiB`, and establishes equal-clock baselines against the new FM and neural engines (`Edax FM 4.6`, `Kuroobi 0.1.0`, `neural-reversi 6.4.0`, and `Egaroucid 8.0.0`).

For the full engineering chronicle of earlier releases and the development phases behind Stello 7.0, see [Stello evolution (from Stello 1 to Stello 7.0)](stello-evolution/README.md) and [Evolution 16: Stello 7.0](stello-evolution/16-stello-7-0-speed-search-eval-ggs-book-and-matches.md).

## What's new in Stello 7.0

- **Search, speed & `P5.1` linear evaluation (`SP01`–`SP05`):**
  - Gains **`+17` to `+32` Elo** directly over Stello 6.0 across all six timed clocks (`100 ms`, `500 ms`, `2,000 ms` × `1t` / `8t`), while speeding up FFO `#40–59` (`197.90 s` `1t` / `29.81 s` `8t` / `25.89 s` `16t` at `32 MiB`, up from `223.45 s` / `34.73 s` / `28.56 s` in Stello 6.0).
  - Ships the `P5.1` linear `stello16` + `48 × 48` 2D legal-mobility evaluation ([stello-eval.bin](../Stello.Net/Book/stello-eval.bin), `9,154,938` B, SHA-256 `6840E3C0...`, `3.5548` MAE / `4.8037` RMSE on disjoint `Split.Test`, improving `Rare <10` MAE from `5.2521` to `4.8260`).
  - Unifies `end_simple` into `end_local` (`7–13` empties exact, `7–9` selective), enables selective `LocalTable` writes at `<= 9` empties, enforces `SEL_EXACT` TT reads/writes below `14` empties, adds `InFlightTable` ABDADA deferral, completed-root Lazy SMP consensus voting, owner-abort clock elision on workers, `SP01` fixed-offset VSIB gather folding + centre-distance pattern permutation, and `SP04` deferred 1-ply reply scoring in `16–31e` `end_deep`.
  - Clean-corpus provenance audits (`17.43M` deep positions with lockstep `.prov` sidecars) prepare clean manifests for Stello 8.0 FM/NNUE evaluation work.
- **Stello GGS (`Stello.Ggs` / `Stello.Ggs.App`):**
  - Adds a standalone dark-themed WPF client connecting Stello to the **Generic Game Server** (`skatgame.net:5000`, `/os` Othello service) with Standard (`8`), Synchro (`s8`), Komi (`8k`), and random-start games, `/td` tournaments, players/saved opponents, challenge window & decline formulas, adjourn/resign/resume, chat, results & rating/evaluation graphs, console filtering/search/copy/save/commands, GGF archiving, and deviation-aware post-game book learning ([user guide](../Stello.Net/Stello.Ggs.App/README.md)).
- **Permanent AVX-512 / AVX2 ISA containment (`zmm = 0`):**
  - Fixes three linker/LTCG leak paths across Clang `lld-link`/`ld.lld` and MSVC `/LTCG` by splitting `stello_core_base` and `stello_core_isa` `OBJECT` libraries and scoping `/GL` strictly to baseline targets.
  - Adds automated CTest verification (`stello_isa_checker` and `stello_isa_containment`, running [check_isa_containment.py](../Stello.Cpp/cmake/check_isa_containment.py)) guaranteeing `zmm = 0`, `0` AVX-512 leaks, `0` AVX/AVX2/BMI leaks, and `0` illegal cross-tier call edges.
- **Windows `2 MiB` large memory pages by default:**
  - [large_pages.cpp](../Stello.Cpp/src/core/large_pages.cpp) allocates the transposition table using `MEM_LARGE_PAGES` on Windows when the account holds `SeLockMemoryPrivilege` (enabled once via [enable-large-pages.ps1](../Stello.Net/tools/enable-large-pages.ps1)), silently falling back otherwise (`STELLO_LARGE_PAGES=off` or `0` disables it).
  - Delivers `+2.58 %` NPS with `8` concurrent engines at `32 MiB` and `−3.5 %` to `−7.9 %` faster `midgame-deep d20` at `64 MiB–1 GiB`. The default hash size remains **`32 MiB` (`hash-bits=19`)**.
- **Opening Book Format `v3` & `10,010`-position `v7` master book:**
  - Introduces `BookDeviation` (`text format 3`, `STBK v3`, `EngineVersion = 7`; backward-compatible `v2` readers) storing at most one unbooked best move per incomplete position.
  - Replaces legacy `addedOnly` learning with a unified bottom-up deviation-aware learner (`MaxGamePly = 36`, `MaxPliesAfterBookExit = 10`, scoped wave-parallel Lincke DOE) shared by `Stello.BookTool learn`, the desktop app, and Stello GGS.
  - Adds `repair`, `fill --verify-beats --bridges` (`10` verified offline bridges), `deviations`, `learn`, `make-panel`, `exits`, and `exit-repair` to `Stello.BookTool`.
  - Ships **`10,010` canonical positions, `16,944` moves, `6,626` `60 s` `v7` leaves (`6,602` H / `19` W / `5` X), `10,318` backed-up moves, `9,984 / 9,984` deviations, `0` unlinked known links, and `0` unsupported proofs** ([opening-book.bin](../Stello.Net/Book/opening-book.bin), `234,645` B raw / `88,793` B gzip-9 / `74,338` B brotli-11).
- **UI & portability updates:**
  - Updates About dialogs and Settings labels to **Stello Version 7.0** and **`10,010 canonical positions`**.
  - Fixes Linux Clang 21 / libstdc++ 15 build compatibility (`bits.hpp`, `bits_avx2.hpp`) and non-US decimal-separator assertions in `Stello.Ggs.Tests`.
  - Adds native **Egaroucid `8.0.0`** (`engine=egaroucid8-cpp`), **Edax FM `4.6`** (`edax-fm`), **Kuroobi `0.1.0`** (`kuroobi`), and **neural-reversi `6.4.0`** (`neural-reversi`) benchmark adapters alongside `stello-v6`.

---

## Timed engine matches (`38` matches, standard Elo, `book=off`)

All runs used staged `clang-release\stello_engine.dll` (SHA-256 `5164318BB00DCE7929DA932FFB3E3EB0FF996D96C9163C62A083104A2C1ED6BF`, `Large memory pages: yes`, `hb=19` = `32 MiB`, `book=off`, `starts-v6.txt`) on Windows 11 x64 (**AMD Ryzen 7 7800X3D**, 8 cores / 16 threads, **`Høj ydeevne`**, `PERFEPP=0%`).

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

External engines tested: **Edax FM `4.6`** (`wEdax-x86-64-v4.exe`, `42.5 MB` `eval.dat`), **Kuroobi `0.1.0`** (`kuroobi-gtp.exe`, `192 MiB` fixed match TT), **neural-reversi `6.4.0`** (`cli.exe gtp`, `32 MiB` match TT), and **Egaroucid `8.0.0`** (`egaroucid8-runner.exe`, `hb=20` = `32 MiB`, pinned resource validation, `double` `prob` parsing, selectivity index mapping, and cold `lttable` reset). Match `#33` (`neural-reversi 15s 1t`) was dropped by owner decision. Differences between `egaroucid-cpp` (`7.8.4`) and `egaroucid8-cpp` (`8.0.0`) are indirect comparisons through Stello `7.0`.

Full W/D/L, 95 % CIs, Pair-Disc Elos, NPS, and `300`-start `6.0` comparisons are logged in [making-stello-7-0-findings.md](../Plans/making-stello-7-0-findings.md#phase-7-final-matches-equal-hash-solver-comparison--level-1510-evaluation-matches).

---

## Equal-hash FFO `#40–59` solver comparison (`0` wrong scores across `48` runs)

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

---

## Fixed-level (`std-level 1 / 5 / 10`) evaluation matches (`18` matches, `1,174` games each)

Standard Game Elo (and Pair-Disc Elo in parentheses) for Stello `7.0`:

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

## Verification & exact `7.0.0` artifact sizes

- **C++20 presets (`5/5` built, `0` warnings, `5/5` CTest targets each):** `clang-release`, `clang-native`, `msvc-release`, `msvc-native`, and `clang-sanitized` (ASan+UBSan), including `stello_isa_checker` and `stello_isa_containment`. `stello-cpp.exe version` → **`7.0.0 (70000)`**.
- **Zero-ZMM audit (`llvm-objdump -d`):** `zmm = 0` on `windows-ffi/stello_engine.dll`, `clang-release/stello_engine.dll`, and `clang-native/stello_engine.dll`.
- **`.NET` Release build (`-warnaserror -p:NuGetAudit=false -p:StelloWasmThreads=required`):** `0` warnings, `0` errors *(without `-p:NuGetAudit=false`, only pre-existing transitive `NU1903` on `Microsoft.Extensions.Validation 10.0.12` failed)*.
- **Tests:**
  - `Stello.Engine.Tests`: **`566 / 566`** passed
  - `Stello.Net.Tests`: **`131 / 131`** passed *(including the desktop stop test)*
  - `Egaroucid.Engine.Tests`: **`177`** passed, `0` failed, `8` optional skipped
  - `Stello.Ggs.Tests`: **`339 / 339`** passed
  - WASM Node (`engine.test.mjs`, `engine-mt.test.mjs`): **`20 / 20`** passed
  - `Stello.BookTool verify`: **`10,010` positions, `16,944` moves, `9,984 / 9,984` deviations (`0` missing)**, exit `0`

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

## Earlier versions & further reading

- [Stello evolution (from Stello 1 to Stello 7.0)](stello-evolution/README.md) — detailed engineering chapters for Stello 2.0 through 7.0, including [Evolution 16: Stello 7.0](stello-evolution/16-stello-7-0-speed-search-eval-ggs-book-and-matches.md).
- [Stello 1 documentation (archive)](stello-1/README.md) — the original C# port of the 1992 C++ program.
- [Plans/Investigation of Egaroucid 8 and possible ideas for Stello 8 and-or Stello 9.md](../Plans/Investigation%20of%20Egaroucid%208%20and%20possible%20ideas%20for%20Stello%208%20and-or%20Stello%209.md) — technical analysis of Egaroucid `8.0.0`.
- [References](18-references.md#16-release-notes) — external engine and GGS links.

---

Previous: [15 GUI and settings](15-gui-and-settings.md) · Next: [17 Glossary](17-glossary.md)
