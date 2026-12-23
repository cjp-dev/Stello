# Stello 8.0 Prompt 05 — Phase 5: Final Matches, Docs, & `v8.0` Release

- **Recommended Agent:** **Orchestrator** *(Primary: **Neon** `High` · Subagents: **Hydrogen** `Medium`)*
- **Session Mode:** **Fresh conversation (start a new agent)**
- **Branch:** `feature/stello-8.0` → `main` (tag `v8.0`)
- **Phase Gate:** **Gate R8 (`v8.0` Release Gate)** — one approved release campaign: `v8` book re-search (same positions, `EngineVersion 8`) + `starts-v6.txt` release matrix (all clocks vs `stello-v7`, `stello-v6`, Edax, Egaroucid; `500 ms 1t` vs `v5`..`v1`), FFO `#40–59`, Level `1/5/10`, `8.0.0` build, 34-chapter docs `0` broken links, `v8.0` push, Azure SWA deploy, live browser check, final snapshot

---

## Role & Mission

You are executing **Phase 5: The Stello 8.0 Release** of [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md#phase-5-the-stello-80-release-gate-r8) (only after at least one evaluation track from Phases 2–4 passed its full gate and was adopted). Your mission is to benchmark the complete **Stello 8.0** engine head-to-head against **`Stello 7.0` (`engine=stello-v7`)**, the Stello lineage (`v6`, `v5`, `v4`, `v2`, `v1`), **Egaroucid `7.8.4`**, **Edax AVX `4.5.7`**, **Edax FM `4.6`**, and the NNUE engines **Kuroobi** and **neural-reversi**, re-search the values of the `10,010`-position book with the 8.0 engine (`EngineVersion` `7 → 8`, no new positions), bump the codebase cleanly to `8.0.0` (`80000`), write **Chapter `32`** and update documentation across `docs/` and `README.md`, release `v8.0` on `main`, monitor Azure Static Web Apps deployment, verify the live website in Chrome, and deliver the final `Content and state of the Stello project as of YYYY.MM.DD.md` snapshot.

---

## 1. Mandatory Onboarding Reads (Read First)

1. Read the **latest** `"Content and state of the Stello project as of *.md"` in the repository root.
2. Read `Plans/making-stello-8-0-findings.md` (Phases `0–4`, frozen `stello_engine_v7.dll` SHA-256, `~120–190M` clean corpus summary, Linear vs FM vs NNUE outcomes, `TEST_SEALED` table, and desktop/web packaging decision).
3. Read [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md) (`## Phase 5: The Stello 8.0 Release`) and [making-stello-7-0-findings.md](../../Plans/making-stello-7-0-findings.md) (`Phase 7` release format reference).
4. Read `docs/README.md`, `docs/31-stello-7-0-*.md`, `docs/32-glossary.md`, and `docs/33-references.md` before updating documentation.

---

## 2. Phase 5 Checklist

### Part 0 — One Approval for the Whole Release Campaign
Before the first run, present Part A0 (book re-search) and every match and suite in Part A as one numbered list, each with an estimated duration, plus the total, and wait for the owner's approval of the whole campaign (Working Rule #1). Afterwards report every finished/started run as usual.

### Part A0 — `v8` Book Re-Search (Same `10,010` Positions, `EngineVersion 8`)
1. Bump `OpeningBook.EngineVersion` `7 → 8`. With the final 8.0 `clang-release` engine, re-search every book value and every deviation record with the Stello 7.0 Phase 6 tooling and settings (`60 s`, `1t` per position, `hb=19`, a clean hash per search, half the logical processors as workers; the book changes only after all searches finish), then run the minimax. Add no positions.
2. Require `Stello.BookTool verify` with `0` warnings, `0` unsupported proofs, `0` stale deviations and `0` unlinked links; re-verify the desktop/web publish SHA-256 and the `localStorage` Base64 budget.
3. Run a book-on match of the 8.0 engine with the `v8` book vs the same engine with the `v7` book and record it as `match_v8_rel_book_*`.

### Part A — Final Release Benchmarks & Match Matrix (Working Rule #1)
Stage `clang-release\stello_engine.dll` (`hash-bits=19`, `book=off`) into `Stello.Benchmark`'s output, verify CPU idle, and confirm external versions (`Edax AVX 4.5.7`, `Edax FM 4.6`, `Egaroucid 7.8.4`, `hash-bits=21`; Kuroobi and neural-reversi by commit):
1. Run the timed `starts-v6.txt` release matrix (`587` starts / `1,174` games per match, `100 ms`, `500 ms`, `2,000 ms`, `1t` `--workers 8` and `8t` `--workers 1`; covered by the Part 0 approval; follow mandatory visible chat reporting in every waiting turn):
   - All six conditions (about `13 h` per opponent): `stello-v7`, `egaroucid-cpp`, `edax-avx`, `edax-fm`, `kuroobi`.
   - `neural-reversi`: `2,000 ms` `1t` + `8t`, and `game-s=15` `1t` (about `9 h`; it takes only whole seconds per move).
   - `2,000 ms 8t`: `--max-starts 300` (`600` games), as in the `v7.0` release.
   - `500 ms 1t` only (about `0.5 h` each): `stello-v6`, `stello-v5`, `stello-v4`, `stello-v2`, `stello-v1`.
   - Use the exact opponent builds, weights and settings of the `v7.0` release, so that the change in score is Stello's own. If an opponent has a newer release, tell the owner and propose extra matches; do not replace the old build.
   - Score all timed matches with **standard Elo** and save reports as `Plans/benchmark-results/match_v8_rel_*`.
2. Run final `solve-bench` FFO `#40–49` (`Passes=3`) and `#50–59` (`Passes=1`) at `1t`, `8t`, and `16t` (`100 %` exact moves & scores).
3. Run FlipMind-inspired Level `1, 5, 10` (`std-level`, `1,174` games each, reporting standard game Elo AND Pair-Disc W/D/L % / Elo) vs `stello-v7`, `egaroucid-cpp`, `edax-avx`, `edax-fm`, and `kuroobi`. If a network was adopted, first confirm that the C# midgame gap uses the managed network reference, not the old linear file.
4. Record all final tables in `Plans/making-stello-8-0-findings.md`.

### Part B — Version Bump (`8.0.0` / `80000`) & Cross-Platform Release Verification
1. Bump version to `8.0.0` (`80000`; keep `AbiVersion = 3` unless modified):
   - `Stello.Cpp/CMakeLists.txt` (`VERSION 8.0.0`), `Stello.Cpp/src/core/version.hpp` (`"8.0.0"`, `80000`), `Stello.Cpp/tests/ffi_tests.cpp`, `Stello.Cpp/tests/test_main.cpp`, `Stello.Cpp/tests/wasm/engine.test.mjs` (`/^8\.\d+\.\d+$/`).
   - `Stello.Net/Stello.App/Models/AboutInfo.cs` (`"Stello Version 8.0"`), `Stello.Net/Stello.Engine.Tests/NativeEngineTests.cs` (`80000u`), `Stello.Net/Stello.Net.Tests/ViewModelTests.cs` (`"Stello Version 8.0"`).
2. Run **full `8.0.0` verification** and capture **exact measured `8.0.0` desktop & WASM raw/gzip/brotli sizes**:
   - All `5` C++ presets (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized`): `0` warnings, `5/5` CTest suites, `stello-cpp.exe version` → `8.0.0 (80000)`, `0` ASan/UBSan findings.
   - `llvm-objdump -d` **`zmm = 0`** across all native binaries.
   - `dotnet build Stello.Net/Stello.Net.slnx -c Release -warnaserror -p:StelloWasmThreads=required` (`0` warnings, `0` errors) + all `4` `.NET` test projects (`Stello.Engine.Tests`, `Egaroucid.Engine.Tests`, `Stello.Net.Tests`, `Stello.Ggs.Tests`).
   - `node --test Stello.Cpp/tests/wasm/engine.test.mjs Stello.Cpp/tests/wasm/engine-mt.test.mjs` (`20/20`) + `5/5`-path `105/105` exact signature parity.
   - `Stello.BookTool verify Stello.Net/Book/opening-book.txt Stello.Net/Book/opening-book.bin` (`0` warnings/errors; the `v8` book from Part A0).

### Part B2 — Model Files & Notices (Only If a Network Was Adopted)
1. Publish the model as Phase 4b decided: a GitHub release asset with a SHA-256 manifest for a desktop model over `100 MB` (never committed), a static file with its hash in the name for the web (up to `~35 MB` brotli).
2. If the web model is not in git, make `.github/workflows/azure-static-web-apps.yml` download it and check its SHA-256 before publishing. Check the app's total size against the current storage limit of the Azure plan.
3. Test clean installs of Stello and StelloGGS with the model file present, missing, damaged and from another version: the last three must fall back to the embedded linear evaluation with a clear message.
4. Test the web app's first load on a slow connection and on a phone (progress, peak RAM, fallback).
5. Complete `THIRD-PARTY-NOTICES.md` and file headers for all adapted Kuroobi (MIT), neural-reversi and neural-reversi-training (GPL-3.0) code.

### Part C — Documentation (`34` Chapters + `README.md`)
1. Run `git mv docs/33-references.md docs/34-references.md` FIRST, then `git mv docs/32-glossary.md docs/33-glossary.md`.
2. Update `docs/33-glossary.md` (`# 33 – Glossary`, footer linking `32` & `34`, Stello 8.0 evaluation terms) and `docs/34-references.md` (`# 34 – References`, footer linking `33` & `README.md`, `## 32 Stello 8.0: ...` entries).
3. Write `docs/32-stello-8-0-evaluation.md` summarizing Phases 0–5 (`~120–190M` clean corpus, Linear Super-Minimaxing vs Factorization Machine vs NNUE on identical data & `TEST_SEALED`, final `starts-v6.txt` matrix, FFO `#40–59`, Level `1/5/10`, exact `8.0.0` sizes & test counts, `Where in the code`, `Tests`, `Further reading`, footer linking `31` & `33`).
4. Update `docs/31-stello-7-0-*.md` footer (`Next` → `32`, References → `34-references.md`).
5. Update `docs/README.md`:
   - **CRITICAL:** Preserve `<!-- GameShell lists chapters in the order of their first link; keep these tables before other chapter links. -->` — keep **ZERO `.md` chapter links** above `## Chapters`!
   - Update Part 1 to Stello 8.0, add `### Part 8: From Stello 7.0 to 8.0` (`32`), renumber Reference to `33` & `34`, add **Stello 8.0** to the versions table and reading paths.
6. Update root `README.md`, affected Part 1 chapters (`01`, `04`, `14`), and every `32-glossary.md` → `33-glossary.md` / `33-references.md` → `34-references.md` across `docs/*.md`.
7. Verify **`0` broken relative links and `0` stale glossary/references links** across `docs/*.md` and `README.md`, rebuild `Stello.Web` (`0` warnings), and re-run `Stello.Net.Tests`.

### Part D — Release, Deploy, Live Site Verification & Final Snapshot
1. Confirm clean `git status` (never stage `.vscode/`, `.games.jsonl`, `Stello.Cpp/ref/`, `build/`, `wwwroot/engine*`, `Training data/`, `edax-fm-reversi-master/`, `kuroobi-main/`, `neural-reversi-main/`, model files over `100 MB`, or GPU checkpoints).
2. With **explicit user approval** for release: commit on `feature/stello-8.0` (`--author="cjp-dev <cjp230364@gmail.com>"` + the running agent's own `Co-Authored-By` trailer, see [README.md](README.md) §3A), `git fsck --no-dangling`, push `feature/stello-8.0`, `git checkout main`, `git merge --ff-only feature/stello-8.0`, `git tag -a v8.0 -m "Stello 8.0"`, `git push origin main v8.0`.
3. Watch GitHub Actions `"Deploy web version"` via `gh run list` / `gh run watch` until `completed / success`.
4. Verify live <https://othello.clauspedersen.net> via the **`browser` subagent** (`0` console/page errors after cache-bypassed reload, `Help -> About Stello...` shows `"Stello Version 8.0"`, `/docs` shows Chapters `32`, `33`, `34` in exact order, live computer reply works, `self.crossOriginIsolated === true`; with a web network, also that it loads, is cached on reload, and is the evaluator in use).
5. Update and `git mv` the newest `"Content and state of the Stello project as of *.md"` to `"Content and state of the Stello project as of YYYY.MM.DD.md"` recording released `v8.0` commit/tag SHAs, final match/FFO/size/test stats, and live verification, commit on `main`, fast-forward `feature/stello-8.0` to `main`, push both, run `git fsck --no-dangling`, and present the release summary.
