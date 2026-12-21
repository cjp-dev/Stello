# Stello 7.0 Prompt 07 — Phase 7: Final Matches, Docs, & `v7.0` Release

- **Recommended Agent:** **Orchestrator** *(Primary: **Neon** `High` · Subagents: **Hydrogen** `Medium`)*
- **Session Mode:** **Fresh conversation (start a new agent)**
- **Branch:** `feature/stello-7.0` → `main` (tag `v7.0`)
- **Phase Gate:** **Stello 7.0 Release Gate** (`36+` timed matches, FFO `#40–59`, Level `1/5/10`, `7.0.0` build, 33-chapter docs `0` broken links, `v7.0` push, Azure SWA deploy, live browser check, final snapshot)

---

## Role & Mission

You are executing **Phase 7: The Stello 7.0 Release** of `Plans/making-stello-7-0-plan.md`. Your mission is to benchmark the complete **Stello 7.0** engine head-to-head against the Stello lineage (`v1`, `v2`, `v4`, `v5`, `v6`), **Egaroucid `7.8.4`**, **Edax `4.7`**, and **Edax AVX `4.5.7`**, bump the codebase cleanly to `7.0.0` (`70000`), write **Chapter 31** and update documentation across `docs/` and `README.md`, release `v7.0` on `main`, monitor Azure Static Web Apps deployment, verify the live website in Chrome, and deliver the final `Content and state of the Stello project as of YYYY.MM.DD.md` snapshot.

---

## 1. Mandatory Onboarding Reads (Read First)

1. Read the **latest** `"Content and state of the Stello project as of *.md"` in the repository root.
2. Read `Plans/making-stello-7-0-findings.md` (all accepted Phases `0–6` & `SP01`–`SP05` work, frozen `stello_engine_v6.dll` `SHA-256`, and settled `P5.1` linear eval / `v7` book outcomes).
3. Read `Plans/making-stello-7-0-plan.md` **`## Phase 7: the Stello 7.0 release`** and `Plans/making-stello-6-0-findings.md` Phase 8 (exact report/table format reference).
4. Read `docs/README.md`, `docs/30-stello-6-0-bugs-speed-threads-search-eval-and-book.md`, `docs/31-glossary.md`, and `docs/32-references.md` before updating documentation.

---

## 2. Phase 7 Checklist

### Part A — Final Phase 7 Benchmarks & Release Matrix (Working Rule #1: Autonomous up to `24 h`)
Ensure `clang-release\stello_engine.dll` (`hash-bits=19`, `book=off`) is staged into `Stello.Benchmark`'s output, CPU is idle, and external engine versions are accurately verified (`Edax 4.7`, `Edax AVX 4.5.7`, `Egaroucid 7.8.4`, `hash-bits=21`):
1. Run the timed match batches (`starts-v6.txt`, `587` starts / `1,174` games per match, `100 ms`, `500 ms`, `2,000 ms`, `1t` `--workers 8` and `8t` `--workers 1` where supported). You may autonomously start any match or batch estimated up to **24 hours** (ask the user first only if a batch is estimated `> 24 h`). In the **final visible chat message** of every waiting turn (never collapsed mid-turn text), always report **(a) the just-finished match's exact result** (score %, W/D/L, Elo + 95 % CI, LOS, discs/g, NPS, actual duration) whenever one completed, AND **(b) the newly started match's purpose, start time, estimated duration, and estimated end time**:
   - Opponents (`1t`): `v1`, `v2`, `v4`, `v5`, `v6`, `egaroucid-cpp`, `edax`, `edax-avx`.
   - Opponents (`8t`): `v4`, `v5`, `v6`, `egaroucid-cpp`, `edax`, `edax-avx`.
   - Score all timed matches using **standard Elo**.
2. Run Final `solve-bench` FFO `#40–49` (`Passes=3`) and `#50–59` (`Passes=1`) at `1t`, `8t`, and `16t` (`100 %` exact moves & scores).
3. Run FlipMind-inspired Level `1, 5, 10` (`std-level`, `1,174` games each, reporting standard game Elo AND Pair-Disc W/D/L % / Elo) vs `stello-v6`, `edax`, `edax-avx`, and `egaroucid-cpp`.
4. Record all final tables and verified external versions in `Plans/making-stello-7-0-findings.md`.

### Part B — Linux Build Fixes, Version Bump (`7.0.0` / `70000`), GGS Check, & Cross-Platform Release Verification
1. Apply the two Linux clang 21 / libstdc++ 15 build fixes (`Stello.Cpp/src/endgame/bits.hpp`: add `<cstddef>` for `size_t`; `Stello.Cpp/src/endgame/bits_avx2.hpp`: fix `BMI2_LAST_TABLE` exceeding clang's default constexpr step limit under libstdc++'s checked `std::array`).
2. Bump version to `7.0.0` (`70000`, keep `AbiVersion = 3` unless modified):
   - `Stello.Cpp/CMakeLists.txt` (`VERSION 7.0.0`), `Stello.Cpp/src/core/version.hpp` (`"7.0.0"`, `70000`), `Stello.Cpp/tests/ffi_tests.cpp`, `Stello.Cpp/tests/test_main.cpp`, `Stello.Cpp/tests/wasm/engine.test.mjs` (`/^7\.\d+\.\d+$/`).
   - `Stello.Net/Stello.App/Models/AboutInfo.cs` (`"Stello Version 7.0"`), `Stello.Net/Stello.Engine.Tests/NativeEngineTests.cs` (`70000u`), `Stello.Net/Stello.Net.Tests/ViewModelTests.cs` (`"Stello Version 7.0"`).
3. Run **full `7.0.0` verification** and capture **exact measured `7.0.0` binary/WASM raw/gzip/brotli sizes**:
   - All `5` C++ presets (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized`): `0` warnings, `3/3` CTest suites, `stello-cpp.exe version` → `7.0.0 (70000)`.
   - `llvm-objdump -d` `zmm = 0` on `windows-ffi`, `clang-release`, and `clang-native`.
   - `dotnet build Stello.Net/Stello.Net.slnx -c Release -warnaserror -p:StelloWasmThreads=required` (`0` warnings, `0` errors) + all `4` `.NET` test projects (`Stello.Engine.Tests`, `Stello.Net.Tests`, `Egaroucid.Engine.Tests`, `Stello.Ggs.Tests`).
   - `node --test Stello.Cpp/tests/wasm/engine.test.mjs Stello.Cpp/tests/wasm/engine-mt.test.mjs`.
   - `Stello.BookTool verify Stello.Net/Book/opening-book.txt Stello.Net/Book/opening-book.bin` (`0` warnings/errors).
4. **Pre-release Windows Stello GGS check:** Run `StelloGGS.exe` on Windows with the real bot account (`8`, `s8`, `8k`, and `s8r20`) and verify clocks, GGF archiving, deviation-aware book learning, and the new-game hold.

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
1. Check `git status` cleanly (never stage `.vscode/`, `.games.jsonl`, `Stello.Cpp/ref/`, `build/`, `wwwroot/engine*`, `Training data/`, or checkpoints).
2. With explicit user approval for release: commit on `feature/stello-7.0` (`--author="cjp-dev <cjp230364@gmail.com>"` + `Co-Authored-By: Antigravity <noreply@google.com>`), `git fsck --no-dangling`, push `feature/stello-7.0`, `git checkout main`, `git merge --ff-only feature/stello-7.0`, `git tag -a v7.0 -m "Stello 7.0"`, `git push origin main v7.0`.
3. Watch GitHub Actions `"Deploy web version"` via `gh run list` / `gh run watch` until `completed / success`.
4. Verify live <https://othello.clauspedersen.net> via the **`browser` subagent** (if Chrome remote debugging requires confirmation, prompt the user rather than using curl/scripts):
   - `0` console/page errors after cache-bypassed reload.
   - `Help -> About Stello...` shows `"Stello Version 7.0"`.
   - `/docs` renders cleanly with Chapters `31`, `32`, and `33` in exact order at the bottom of the navigation list, and Chapter `31` tables render cleanly.
   - Live move on the board triggers a valid computer reply; confirm `self.crossOriginIsolated === true`.
5. Finally, update and `git mv` the newest `"Content and state of the Stello project as of *.md"` to `"Content and state of the Stello project as of YYYY.MM.DD.md"` recording the released `v7.0` commit/tag SHAs, final match/FFO/size/test stats, and live site verification, commit on `main`, fast-forward `feature/stello-7.0` to `main`, push both, run `git fsck --no-dangling`, and present the release summary!
