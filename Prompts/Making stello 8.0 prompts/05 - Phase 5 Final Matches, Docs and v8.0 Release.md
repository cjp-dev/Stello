# Stello 8.0 Prompt 05 — Phase 5: Final Matches, Docs, & `v8.0` Release

- **Recommended Agent:** **Orchestrator** *(Primary: **Neon** `High` · Subagents: **Hydrogen** `Medium`)*
- **Session Mode:** **Fresh conversation (start a new agent)**
- **Branch:** `feature/stello-8.0` → `main` (tag `v8.0`)
- **Phase Gate:** **Gate R8** — one approved campaign: `8.0.0` candidate, conditional book refresh, `38` timed matches (`stello-v6` at `500 ms 1t` only), FFO `#40–59`, Level `1/5/10`, full verification, 34-chapter docs, owner-approved release, deployment, live check and snapshot.

---

## Role & Mission

Execute [Phase 5](../../Plans/making-stello-8-0-plan.md#phase-5-the-stello-80-release-gate-r8) only after at least one platform adopts a change. If neither does, close with the findings, no book change or `v8.0`. Keep the incumbent on any platform that did not pass. Report both model identities and their own evidence.

---

## 1. Mandatory Onboarding Reads (Read First)

1. Read the **latest** `"Content and state of the Stello project as of *.md"` in the repository root.
2. Read `Plans/making-stello-8-0-findings.md` (Phases `0–4`, frozen `stello_engine_v7.dll` SHA-256, `~120–190M` clean corpus summary, Linear vs FM vs NNUE outcomes, `TEST_SEALED` table, and desktop/web packaging decision).
3. Read [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md) (`## Phase 5: The Stello 8.0 Release`) and [making-stello-7-0-findings.md](../../Plans/making-stello-7-0-findings.md) (`Phase 7` release format reference).
4. Read `docs/README.md`, `docs/31-stello-7-0-*.md`, `docs/32-glossary.md`, and `docs/33-references.md` before updating documentation.

---

## 2. Phase 5 Checklist

### Part 0 — One Approval for the Whole Release Campaign
Before the first run, present applicable book work and every match and suite as one numbered list with durations and a total. Wait for the owner's approval (Working Rule #1). Then do **Part B item 1 before A0/A**, set the book version per A0, build and freeze the actual `80000` candidate, and pin the loaded models, roles, tables and binaries. Recheck hashes after final packaging. Invalidate affected evidence if the measured implementation changes.

### Part A0 — Book Decision (Same `10,010` Positions)
1. Compare the final desktop/GGS configuration with released 7.0. **If unchanged, keep `OpeningBook.EngineVersion = 7`, verify both v7 book files byte-for-byte, and skip steps 2–3.**
2. If changed, set `EngineVersion = 8`. Rehearse with the selected desktop/GGS model in every BookTool worker (`60 s`, `1t`, `hb=19`, clean hash, half the logical processors as workers). Follow the plan's staging and proof rules. Clear inherited deviations before promotion; `--fresh` only clears the side cache. Recheck all distinct leaves including retained exact proofs, back up, then refill/promote deviations to convergence on a resumable staging copy. No bridges or expansion.
3. Check identical canonical key sets, leaf and deviation provenance, and play book-on `v8` vs `v7` with the same final evaluator on the locked shallow panel (`match_v8_rel_book_*`).
4. In either case require `Stello.BookTool verify` with zero warnings, unsupported proofs, missing/stale/beating deviations and unlinked links. Verify WPF/GGS/Web publish hashes and `localStorage` budget.

### Part A — Final Release Benchmarks & Match Matrix (Working Rule #1)
Stage the frozen `clang-release\stello_engine.dll` and effective desktop model (`H_play` and page policy from P8, `book=off`); verify actual allocations, hashes and idle CPU. Keep Phase 7 opponent settings (`hash-bits=21` where supported, neural-reversi `--hash-size 32`, record Kuroobi's actual table). Native continuity results are not web strength evidence.
1. Run the timed `starts-v6.txt` release matrix (`587` starts / `1,174` games per match, `100 ms`, `500 ms`, `2,000 ms`, `1t` `--workers 8` and `8t` `--workers 1`; covered by the Part 0 approval; follow mandatory visible chat reporting in every waiting turn):
   - All six conditions (about `13 h` per opponent): `stello-v7`, `egaroucid8-cpp`, `edax-avx`, `edax-fm`, `kuroobi`.
   - `neural-reversi`: `2,000 ms` `1t` + `8t`, and `game-s=15` `1t` (about `9 h`; it takes only whole seconds per move).
   - `2,000 ms 8t`: `--max-starts 300` (`600` games), as in the `v7.0` release.
   - `500 ms 1t` only (about `0.5 h` each): `stello-v6`, `stello-v5`, `stello-v4`, `stello-v2`, `stello-v1`.
   - Use the exact opponent builds, weights and settings of the `v7.0` release, so that the change in score is Stello's own. If an opponent has a newer release, tell the owner and propose extra matches; do not replace the old build.
   - Reconcile `38` matches / `41,168` games. Report standard Elo, separately flag-adjusted `game-s` results, and save as `Plans/benchmark-results/match_v8_rel_*`.
2. Run final `solve-bench` FFO `#40–49` (three separate whole passes) and `#50–59` (one) at `1t`, `8t`, and `16t`. Require exact scores and certified optimal moves, allowing ties.
3. Run Level `1, 5, 10` (`std-level`, `1,174` games each, game Elo and Pair-Disc W/D/L % / Elo) vs `stello-v7`, `egaroucid8-cpp`, `edax-avx`, `edax-fm`, and `kuroobi`. Check the managed gap at levels `1,5` uses each side's own evaluator, including the preserved v7 file and correct FM/network role.
4. Record all final tables in `Plans/making-stello-8-0-findings.md`.

### Part B — Version Bump (`8.0.0` / `80000`) & Cross-Platform Release Verification
1. **Already done in Part 0:** bump version to `8.0.0` (`80000`; keep `AbiVersion = 3` unless modified):
   - `Stello.Cpp/CMakeLists.txt` (`VERSION 8.0.0`), `Stello.Cpp/src/core/version.hpp` (`"8.0.0"`, `80000`), `Stello.Cpp/tests/ffi_tests.cpp`, `Stello.Cpp/tests/test_main.cpp`, `Stello.Cpp/tests/wasm/engine.test.mjs` (`/^8\.\d+\.\d+$/`).
   - `Stello.Net/Stello.App/Models/AboutInfo.cs` (`"Stello Version 8.0"`), `Stello.Net/Stello.Engine.Tests/NativeEngineTests.cs` (`80000u`), `Stello.Net/Stello.Net.Tests/ViewModelTests.cs` (`"Stello Version 8.0"`).
2. Run **full `8.0.0` verification** and capture **exact measured `8.0.0` desktop & WASM raw/gzip/brotli sizes**:
   - All `5` C++ presets (`clang-release`, `clang-native`, `msvc-release`, `msvc-native`, `clang-sanitized`): `0` warnings, `5/5` CTest suites, `stello-cpp.exe version` → `8.0.0 (80000)`, `0` ASan/UBSan findings.
   - Require ISA checker and containment tests, the actual shipped `windows-ffi` DLL/map audit, **`zmm = 0`** and per-configuration parity as specified by the plan.
   - `dotnet build Stello.Net/Stello.Net.slnx -c Release -warnaserror -p:StelloWasmThreads=required` (`0` warnings, `0` errors) + all `4` `.NET` test projects (`Stello.Engine.Tests`, `Egaroucid.Engine.Tests`, `Stello.Net.Tests`, `Stello.Ggs.Tests`).
   - `node --test Stello.Cpp/tests/wasm/engine.test.mjs Stello.Cpp/tests/wasm/engine-mt.test.mjs` (`20/20`) + `5/5`-path `105/105` exact signature parity.
   - `Stello.BookTool verify Stello.Net/Book/opening-book.txt Stello.Net/Book/opening-book.bin` (`0` warnings/errors; the applicable `v7` or `v8` book from Part A0).

### Part B2 — Applicable Model Files & Notices
1. Stage optional assets as approved in Phase 4b: verified release download over `100 MB` for desktop, content-addressed web file within the P8 budget. Never commit oversized models.
2. Ensure non-Git web assets are available **before** the push to `main` triggers deployment. Have `.github/workflows/azure-static-web-apps.yml` fetch and verify the expected hash before publishing. Check Azure storage.
3. Test clean installs with optional assets present, missing, damaged and incompatible. Show users when the embedded fallback and its own tables are active. Do not record fallback learning under the selected model's identity.
4. Test the web app's first load on a slow connection and on a phone (progress, peak RAM, fallback).
5. Complete `THIRD-PARTY-NOTICES.md` and file headers for all adapted Kuroobi (MIT), neural-reversi and neural-reversi-training (GPL-3.0) code.

### Part C — Documentation (`34` Chapters + `README.md`)
1. Run `git mv docs/33-references.md docs/34-references.md` FIRST, then `git mv docs/32-glossary.md docs/33-glossary.md`.
2. Update `docs/33-glossary.md` (`# 33 – Glossary`, footer linking `32` & `34`, Stello 8.0 evaluation terms) and `docs/34-references.md` (`# 34 – References`, footer linking `33` & `README.md`, `## 32 Stello 8.0: ...` entries).
3. Write `docs/32-stello-8-0-evaluation.md` summarizing Phases 0–5 (actual gross and retained data, matched Linear/FM/NNUE comparisons vs any legacy hybrids, `TEST_SEALED`, platform decisions, final `starts-v6.txt` matrix, FFO `#40–59`, Level `1/5/10`, exact `8.0.0` sizes & test counts, `Where in the code`, `Tests`, `Further reading`, footer linking `31` & `33`).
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
