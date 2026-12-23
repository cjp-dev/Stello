# Stello 7.0 Prompt 07 — Phase 7: Final Matches, Docs, & `v7.0` Release

- **Recommended Agent:** **Orchestrator** *(Primary: **Neon** `High` · Subagents: **Hydrogen** `Medium`)*
- **Session Mode:** **Fresh conversation (start a new agent)**
- **Branch:** `feature/stello-7.0` → `main` (tag `v7.0`)
- **Phase Gate:** **Stello 7.0 Release Gate** (`33` timed matches, FFO `#40–59` with the equal-hash solver comparison, Level `1/5/10`, `7.0.0` build, 33-chapter docs `0` broken links, `v7.0` push, Azure SWA deploy, live browser check, final snapshot)

---

## Role & Mission

You are executing **Phase 7: The Stello 7.0 Release** of `Plans/making-stello-7-0-plan.md`. Your mission is to benchmark the complete **Stello 7.0** engine head-to-head against **Stello 6.0** and the strongest known engines (**Egaroucid `7.8.4`**, **Edax AVX `4.5.7`**, **Edax FM `4.6`**, **Kuroobi** and **neural-reversi**), bump the codebase cleanly to `7.0.0` (`70000`), write **Chapter 31** and update documentation across `docs/` and `README.md`, release `v7.0` on `main`, monitor Azure Static Web Apps deployment, verify the live website in Chrome, and deliver the final `Content and state of the Stello project as of YYYY.MM.DD.md` snapshot.

---

## 1. Mandatory Onboarding Reads (Read First)

1. Read the **latest** `"Content and state of the Stello project as of *.md"` in the repository root.
2. Read `Plans/making-stello-7-0-findings.md` (all accepted Phases `0–6` & `SP01`–`SP05` work, frozen `stello_engine_v6.dll` `SHA-256`, and settled `P5.1` linear eval / `v7` book outcomes).
3. Read `Plans/making-stello-7-0-plan.md` **`## Phase 7: the Stello 7.0 release`** and `Plans/making-stello-6-0-findings.md` Phase 8 (exact report/table format reference).
4. For the new match adapters, read `Stello.Net/tools/Stello.Benchmark/EdaxMatchPlayer.cs`, `MatchCommands.cs`, `Stello.Net/Egaroucid.Engine.Tests/MatchAdapterTests.cs`, `Plans/Stello 7 Edax FM Evaluation.md` (section 2: which weights are the FM ones), `kuroobi-main/docs/cli.md` (`kuroobi-gtp`), `kuroobi-main/crates/gtp/src/main.rs`, and `neural-reversi-main/crates/cli/src/gtp.rs`.
5. Read `docs/README.md`, `docs/30-stello-6-0-bugs-speed-threads-search-eval-and-book.md`, `docs/31-glossary.md`, and `docs/32-references.md` before updating documentation.

---

## 2. Phase 7 Checklist

### Part A0 — Match Adapters for Three New Engines (Before Any Match)
These adapters live in `Stello.Net/tools/Stello.Benchmark` only. **Do not touch `Stello.Cpp` or the search for them.** Stello 8.0 reuses them.

1. **`engine=edax-fm`** (Edax FM `4.6`, GPL-3.0): a third variant beside `edax` and `edax-avx`, never an alias.
   - Build `edax-fm-reversi-master` for AVX-512 (`ARCH=x86-64-v4`), and take `eval.dat` from the **fork's** v4.6 release, not from stock Edax: `42,500,724` bytes, SHA-256 `f81461e05b41f5aed12a7df7d3b3cb0d3795f46124f76c7b0cdc965716d9ccdc`. A missing or different file must stop the match, with no fallback.
2. **`engine=kuroobi`** (MIT) and **`engine=neural-reversi`** (GPL-3.0): one shared GTP adapter, books off.
   - *Kuroobi:* `time-ms` → `--time-ms`, `game-s` → `time_settings <s> 0 0`, `depth` → `-l`, `selective=off` → `--no-mpc`, threads → `-t`. Always pass `--solve-empties`; otherwise it equals the depth. `std-level=L` → `-l L --solve-empties <the tool's exact threshold for L> --no-mpc`.
   - *Kuroobi with `--time-ms`:* the search is cut when the time is up, so set a high `-l`. Before the matches, choose one `--solve-empties` value per clock and thread count on positions outside `starts-v6.txt`, and record it. If this mode plays clearly worse than its own game clock, tell the owner before starting its matches.
   - *neural-reversi:* `game-s` → `time_settings <s> 0 0`; `time-ms` in whole seconds → `time_settings 0 <s> 0`; reject any other `time-ms`, and reject `depth` and `std-level`. Pass `--threads`, and `--hash-size 32` (MB) to match `hash-bits=21` for Edax. Kuroobi's GTP program has no hash option: record its table size as a difference.
   - Build both from the local source (neural-reversi pins a nightly Rust toolchain). **Ask the owner before downloading any weights.**
3. **Tests** beside `MatchAdapterTests.cs`: board sync, passes, illegal or missing replies, time use, shutdown, and missing or wrong weight files. Record source commit, build flags, and binary and weight SHA-256 in every report.
4. **Memory:** every Kuroobi and neural-reversi process loads its own weights (Kuroobi about `1.5 GB`). Measure free RAM and the engine's speed with `1` worker and with `8`; use fewer workers if it slows down, and correct the estimate.
5. If one engine cannot be made to work, report it and go on with the others. It does not hold up the release.

### Part A — Final Phase 7 Benchmarks & Release Matrix (One Approval, About `73 h`)
**First** confirm that the AVX-512 DLL blocker ("Open blocker" in `Plans/making-stello-7-0-findings.md`) is fixed, so that the matches use the final search code. Also confirm that Gate LP7 ([06b](06b%20-%20Large%20Memory%20Pages%20and%20Hash%20Size.md)) is decided: if it changed the default hash size, use that instead of `hash-bits=19` below. Run every match from the same kind of terminal, since large memory pages depend on it, and check the row `Large memory pages` in the reports. Ensure `clang-release\stello_engine.dll` (`hash-bits=19`, `book=off`) is staged into `Stello.Benchmark`'s output, CPU is idle, and external engine versions are accurately verified (`Edax AVX 4.5.7`, `Edax FM 4.6`, `Egaroucid 7.8.4`, `hash-bits=21`; Kuroobi and neural-reversi by commit):

**Approval:** the campaign exceeds `24 h`. Present every match below as a numbered list with an estimate each and the total, and wait for the owner's approval of the whole campaign. Do not split it into batches to avoid asking. The results are a baseline, **not a release condition**: a loss to a new engine is recorded and reported, not a reason to stop.

1. Run the timed matches (`starts-v6.txt`, `1t` `--workers 8`, `8t` `--workers 1`):

   | Opponent | Conditions | Matches | Estimate |
   |---|---|---:|---:|
   | `stello-v6` | `100` / `500` / `2,000 ms`, `1t` + `8t` | 6 | `~13 h` |
   | `egaroucid-cpp` | same six | 6 | `~13 h` |
   | `edax-avx` | same six | 6 | `~13 h` |
   | `edax-fm` | same six | 6 | `~13 h` |
   | `kuroobi` | same six | 6 | `~13 h` |
   | `neural-reversi` | `2,000 ms` `1t` + `8t`, and `game-s=15` `1t` | 3 | `~9 h` |

   - Use all `587` starts (`1,174` games), except **`2,000 ms 8t`: `--max-starts 300`** (`600` games, about `6.4 h` each). Compare those with the 6.0 release games on the same `300` starts.
   - In the **final visible chat message** of every waiting turn (never collapsed mid-turn text), always report **(a) the just-finished match's exact result** (score %, W/D/L, Elo + 95 % CI, LOS, discs/g, NPS, actual duration) whenever one completed, AND **(b) the newly started match's purpose, start time, estimated duration, and estimated end time**.
   - Score all timed matches using **standard Elo**.
2. Run Final `solve-bench` FFO `#40–49` (`Passes=3`) and `#50–59` (`Passes=1`) at `1t`, `8t`, and `16t` (`100 %` exact moves & scores).
   - **Then the equal-hash solver comparison (about `1–2 h`, list it in the same approval):** FFO `#40–59`, one engine at a time on an idle CPU, at `1t`, `8t` and `16t`, with two hash sizes. Two passes for `#40–49`, one for `#50–59`.

     | Engine | How | `32 MiB` | `1 GiB` |
     |---|---|---|---|
     | `stello` | `solve-bench` | `--hash-bits 19` | `--hash-bits 24` |
     | `edax` (`4.7`) and `edax-avx` | `solve-bench` | `--hash-bits 21` | `--hash-bits 26` |
     | `egaroucid-cpp` | `solve-bench` | `--hash-bits 21` | `--hash-bits 26` |
     | neural-reversi | its own CLI: `solve --exact --threads <n> --hash-size <MB> neural-reversi-main/problem/fforum-40-59.obf` | `--hash-size 32` | `--hash-size 1024` |
     | Kuroobi | small driver on its engine crate, solving `kuroobi-main/problems/fforum-40-59.obf` | set in the driver | set in the driver |

     - Confirm the real table size of each engine from its output or source before the runs, and correct the settings if one differs.
     - Kuroobi's FFO benchmark is not in its public repository, and no public command for solving a file was found. Keep a driver outside the Stello repository. If it takes more than about half a day, skip it and record the author's own figures, marked as such.
     - Large memory pages: Stello and neural-reversi use them when the account has the right, and both fall back silently. Stello 6.0 never does; check the others. Record it for each engine.
     - Report total seconds, nodes, nodes per second and speed-up from `1t`, plus the ratio to Edax `4.7`. Engines count nodes differently, so compare times first. Check every score against the known results; a wrong score makes that run invalid.
     - No result is required. Put the table in the findings under the heading `Equal-hash solver comparison`: Stello 8.0 Phase 0 and Stello 9.0 read it.
3. Run FlipMind-inspired Level `1, 5, 10` (`std-level`, `1,174` games each, reporting standard game Elo AND Pair-Disc W/D/L % / Elo) vs `stello-v6`, `egaroucid-cpp`, `edax-avx`, `edax-fm`, and `kuroobi` (neural-reversi cannot switch its selective search off).
4. Record all final tables and verified external versions in `Plans/making-stello-7-0-findings.md`.

### Part B — Linux Build Fixes, Version Bump (`7.0.0` / `70000`), GGS Check, & Cross-Platform Release Verification
1. Apply the two Linux clang 21 / libstdc++ 15 build fixes (`Stello.Cpp/src/endgame/bits.hpp`: add `<cstddef>` for `size_t`; `Stello.Cpp/src/endgame/bits_avx2.hpp`: fix `BMI2_LAST_TABLE` exceeding clang's default constexpr step limit under libstdc++'s checked `std::array`). With both, `ctest --preset clang-release` must pass `5/5` on Linux too.
2. Bump version to `7.0.0` (`70000`, keep `AbiVersion = 3` unless modified):
   - `Stello.Cpp/CMakeLists.txt` (`VERSION 7.0.0`), `Stello.Cpp/src/core/version.hpp` (`"7.0.0"`, `70000`), `Stello.Cpp/tests/ffi_tests.cpp`, `Stello.Cpp/tests/test_main.cpp`, `Stello.Cpp/tests/wasm/engine.test.mjs` (`/^7\.\d+\.\d+$/`).
   - `Stello.Net/Stello.App/Models/AboutInfo.cs` (`"Stello Version 7.0"`), `Stello.Net/Stello.Engine.Tests/NativeEngineTests.cs` (`70000u`), `Stello.Net/Stello.Net.Tests/ViewModelTests.cs` (`"Stello Version 7.0"`).
3. Run **full `7.0.0` verification** and capture **exact measured `7.0.0` binary/WASM raw/gzip/brotli sizes**:
   - All `5` C++ presets (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized`): `0` warnings, `5/5` CTest targets (with `stello_isa_checker` and `stello_isa_containment`), `stello-cpp.exe version` → `7.0.0 (70000)`.
   - `llvm-objdump -d` `zmm = 0` on `windows-ffi`, `clang-release`, and `clang-native`.
   - `dotnet build Stello.Net/Stello.Net.slnx -c Release -warnaserror -p:StelloWasmThreads=required` (`0` warnings, `0` errors) + all `4` `.NET` test projects (`Stello.Engine.Tests`, `Stello.Net.Tests`, `Egaroucid.Engine.Tests`, `Stello.Ggs.Tests`). `Stello.Net.Tests` includes the desktop stop test of 2026-12-23, which has only been compiled on Linux so far.
   - `node --test Stello.Cpp/tests/wasm/engine.test.mjs Stello.Cpp/tests/wasm/engine-mt.test.mjs`.
   - `Stello.BookTool verify Stello.Net/Book/opening-book.txt Stello.Net/Book/opening-book.bin` (`0` warnings/errors).
4. **Pre-release Windows Stello GGS check:** Run `StelloGGS.exe` on Windows with the real bot account (`8`, `s8`, `8k`, and `s8r20`), also on the i7-12850HX laptop without AVX-512, and verify clocks, GGF archiving, deviation-aware book learning, and the new-game hold.

### Part C — Documentation (`33` Chapters + `README.md`)
1. Run `git mv docs/32-references.md docs/33-references.md` FIRST, then `git mv docs/31-glossary.md docs/32-glossary.md`.
2. Update `docs/32-glossary.md` (`# 32 – Glossary`, footer linking `31` & `33`, Stello 7.0 terms) and `docs/33-references.md` (`# 33 – References`, footer linking `32` & `README.md`, `## 31 Stello 7.0: ...` entries).
3. Write `docs/31-stello-7-0-*.md` summarizing Phases 0–6 (including `SP01`–`SP05` and Stello GGS), all Phase 7 timed matches (standard Elo), FFO `#40–59`, Level `1/5/10` eval matches, exact `7.0.0` artifact sizes, exact test counts, `Where in the code`, `Tests`, `Further reading`, and footer linking `30` & `32`.
4. Update `docs/30-stello-6-0-bugs-speed-threads-search-eval-and-book.md` footer (`Next` → `31`, References → `33-references.md`).
5. Update `docs/README.md`:
   - **CRITICAL:** Preserve `<!-- GameShell lists chapters in the order of their first link; keep these tables before other chapter links. -->` — keep **ZERO `.md` chapter links** inside any intro/preface above `## Chapters`!
   - Update Part 1 to Stello 7.0, add `### Part 7: From Stello 6.0 to 7.0` (`31`), renumber Reference to `32` & `33`, add **Stello 7.0** to the versions table and reading paths.
6. Update root `README.md`, affected Part 1 chapters (`01`–`17`), and every `31-glossary.md` → `32-glossary.md` / `32-references.md` → `33-references.md` across `docs/*.md`.
7. Run a script verifying **`0` broken relative links and `0` stale `30/31-glossary` / `31/32-references` links** across `docs/*.md` and `README.md`, rebuild `Stello.Web` (`0` warnings), and re-run `Stello.Net.Tests`.

### Part D — Release, Deploy, Live Site Verification, & Final Snapshot
1. Check `git status` cleanly (never stage `.vscode/`, `.games.jsonl`, `Stello.Cpp/ref/`, `build/`, `wwwroot/engine*`, `Training data/`, `edax-fm-reversi-master/`, `kuroobi-main/`, `neural-reversi-main/`, external engines' weights, or checkpoints).
2. With explicit user approval for release: commit on `feature/stello-7.0` (`--author="cjp-dev <cjp230364@gmail.com>"` + `Co-Authored-By: Antigravity <noreply@google.com>`), `git fsck --no-dangling`, push `feature/stello-7.0`, `git checkout main`, `git merge --ff-only feature/stello-7.0`, `git tag -a v7.0 -m "Stello 7.0"`, `git push origin main v7.0`.
3. Watch GitHub Actions `"Deploy web version"` via `gh run list` / `gh run watch` until `completed / success`.
4. Verify live <https://othello.clauspedersen.net> via the **`browser` subagent** (if Chrome remote debugging requires confirmation, prompt the user rather than using curl/scripts):
   - `0` console/page errors after cache-bypassed reload.
   - `Help -> About Stello...` shows `"Stello Version 7.0"`.
   - `/docs` renders cleanly with Chapters `31`, `32`, and `33` in exact order at the bottom of the navigation list, and Chapter `31` tables render cleanly.
   - Live move on the board triggers a valid computer reply; confirm `self.crossOriginIsolated === true`.
5. Finally, update and `git mv` the newest `"Content and state of the Stello project as of *.md"` to `"Content and state of the Stello project as of YYYY.MM.DD.md"` recording the released `v7.0` commit/tag SHAs, final match/FFO/size/test stats, and live site verification, commit on `main`, fast-forward `feature/stello-7.0` to `main`, push both, run `git fsck --no-dangling`, and present the release summary!
