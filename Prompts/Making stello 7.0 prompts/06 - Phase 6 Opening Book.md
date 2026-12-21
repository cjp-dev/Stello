# Stello 7.0 Prompt 06 — Phase 6: Opening Book (`10,000`-Position `v7`, Play-Time Features, & TT Hints)

- **Recommended Agent:** **Orchestrator** *(Primary: **Neon** `High` · Subagents: **Hydrogen** `High`)*
- **Session Mode:** **Fresh conversation (start a new agent)**
- **Branch:** `feature/stello-7.0`
- **Phase Gate:** **Gate B7** (0 `verify` warnings/unsupported proofs/unlinked links/stale deviations, Base64 `localStorage` budget, `v7` vs `v6` match, variety & `book_feed_hash` validated, deviation-aware learner tests)
- **Prerequisite (done):** Stello GGS was merged into `feature/stello-7.0` on 2026-12-21 (`eccf31c`).

---

## Role & Mission

You are executing **Phase 6: Opening Book** of `Plans/making-stello-7-0-plan.md` using the settled **Stello 7.0 final engine & evaluation** (`clang-release`, staged into `Stello.BookTool` & `Stello.Benchmark`). You own both parts deferred from Stello 6.0: *(1)* play-time book features (`Opt-in variety`, offline bridge / conditional `>= 2 s` live verification, `book_feed_hash` TT move hints), *(1b)* the book format that records each position's best unbooked move (deviation) and one deviation-aware book learner for the book tool, the desktop app and Stello GGS (decided 2026-12-20), and *(2)* rebuilding and extending the master opening book from `6,000` (`v6`) to **`10,000` canonical positions (`v7`, `OpeningBook.EngineVersion = 7`)** with strict interval proof provenance.

---

## 1. Mandatory Onboarding Reads (Read First)

1. Read the **latest** `"Content and state of the Stello project as of *.md"` in the repository root.
2. Read `Plans/making-stello-7-0-findings.md` (through `Second pass SP05`: settled Stello 7.0 `SP04` search engine + `P5.1` linear `stello-eval.bin`; FM/NNUE evaluation tracks moved to `Plans/making-stello-8-0-plan.md`).
3. Read `Plans/making-stello-7-0-plan.md` **`## Context`** (including the Stello GGS bullet), **`## Phase 6: opening book` (Items 1–6)**, and **`Gate B7`**, plus `Plans/stello-ggs-findings.md` (*Learning like the master book*).
4. Read Phase 7 book engineering details in `Plans/making-stello-6-0-findings.md` (lines `1353–1431`), plus inspect `Plans/Possible remaining Stello book improvements.md`, `Stello.Net/Stello.Engine/` (`OpeningBook.cs`, `BookTracker.cs`, `BookLearner.cs`, `BookTrimmer.cs`, `BookDeviationCache.cs`, `BookCalclib.cs`, `BookExpander.cs`, `BookFiller.cs`, `BookPanel.cs`, `BookExitRepair.cs`, `BookBinaryFormat.cs`, `BookTextFormat.cs`, `ComputerPlayer.cs`), `Stello.Net/Stello.Ggs/GgsLearning.cs`, `Stello.Net/Stello.Web/Services/` (`WebEngineHost.cs`, `StartupBook.cs`), and `Stello.Net/tools/Stello.BookTool/`.

---

## 2. Phase 6 Checklist (`making-stello-7-0-plan.md` Items 1–6)

### Item 1 — Opt-in Varied Opening Play
- Treat variety **strictly as an opt-in user setting**, never as a benchmark strength claim. Default margin `0` must remain **100 % bit-identical** to current `OpeningBook.TryGetMove` (`random symmetric Black first move, then first stored move even on ties`).
- For nonzero margin: filter for trustworthy origins explicitly (`Unknown` markers can carry `±32,665` so `|value| > WinScore` alone is NOT a certificate, and `WLD` wins lack exact margins!), align units, and enforce a **per-side cumulative loss cap** so concessions cannot compound. Cover with deterministic seeded unit tests across WPF/Web ViewModels & `WebHostTests`.

### Item 2 — Offline Bridge Discovery & Conditional Guarded Live Verification (`>= 2 s`)
- Evaluate `1`-missing-position bridges into known book transpositions **offline** (`fill` / `BookFiller` diagnostics) instead of adding blind live child-transposition heuristics.
- Prototype optional live unbooked-move NWS verification ONLY for long `>= 2 s` turns targeting shallow/stale entries under one shared deadline checking both the incumbent and unbooked alternatives, keeping legal incumbent on interruption and preserving `BookTracker` (3-miss rule) and `WebEngineHost` consistency. Drop if live overhead hurts timed play.

### Item 3 — `book_feed_hash` TT Move-Ordering Hints Only (No Cutoff Bounds!)
- Seed reachable known book children into the unified TT strictly as **move-ordering hints only** (`cost/depth = 0`, never writing partial-book heuristic minimax values as cutoff bounds unless an audited certified `Exact`/`WinLossDraw` bound from `BookTrimmer`'s strict provenance warrants separate testing).
- Measure later hits, cutoff savings, latency, and eviction of deep search entries on warm games; revert cleanly if overhead or eviction outweighs gain.

### Item 4 — Book Format `v3`: Each Position's Best Unbooked Move (Deviation)
- Add at most one deviation record per position (best unbooked legal move + value/origin/effort) to the binary format (bump [BookBinaryFormat](../../Stello.Net/Stello.Engine/BookBinaryFormat.cs), still read format `2`) and the text format (e.g. `~e3:-512:H:60s:d24:v7`).
- Invalidate a deviation only when its own move becomes a book move or `EngineVersion` changes (adding other moves keeps it valid).
- `calclib` / `expand` / `exit-repair` / `fill` write their `onlyMoves` results as deviations (`.devcache.txt` stays a resume cache). `trim` keeps the best removed move as the deviation.
- `verify` reports stale deviations and deviations that beat the best book move.
- `TryGetMove` never plays a deviation (margin `0` stays bit-identical).
- Measure raw/brotli/Base64 growth and test desktop/web user-book upgrades.

### Item 5 — One Deviation-Aware Book Learner (Book Tool, Desktop, Stello GGS)
- After `AddGame`:
  1. search the new leaf and the deviations of new positions, and of positions whose deviation move was just booked;
  2. back up the values;
  3. run a **time-budgeted Lincke DOE step** (reuse `BookExpander` priority) limited to the learned line and the positions whose values changed.
- Search like `recalc`: `EvaluatePositionsInParallel`, `60 s`, `1t` per position, `ProcessorCount / 2` workers, a clean `hb=19` table per search.
- Measure the learned-game depth limit: ply `56` vs about `36` vs exit + `N`.
- Wire it into *Evaluate Book* / self-play and `GgsLearning` (drop `addedOnly`; GGS budget about `3` min, keeping the hold on new games). Add `Stello.BookTool learn --games <ggf|txt>`.
- Tests:
  - an unchanged book needs `0` searches;
  - parallel and sequential learning are text-identical at fixed depth;
  - a lost scripted line is avoided after learning;
  - deviations survive round trips and `trim`;
  - a repeated-opponent learning test against the `addedOnly` learner.

### Item 6 — Expand Master Book to `10,000` Positions (`v7`, `OpeningBook.EngineVersion = 7`)
1. Preserve frozen `v6` book artifacts cleanly in temporary comparison copies (`git show v6.0:Stello.Net/Book/opening-book.txt` / `.bin` — remember not to leave stray tracked binaries) and bump `OpeningBook.EngineVersion` from `6` to `7`.
2. Ensure **`clang-release\stello_engine.dll`** (`hash-bits=19`) is staged next to `Stello.BookTool` & `Stello.Benchmark` before running any searches!
3. Check `.devcache.txt` strategy cleanly (**Note:** `BookDeviationCache` invalidates on `EngineVersion` change `6 -> 7`, so `recalc`/`calclib`/`expand` will compute fresh `v7` searches cleanly!).
4. Run the full provenance-verified build pipeline (for any stage estimated up to **24 hours**, state purpose, estimated duration, and estimated end time in chat before starting; for stages estimated **`> 24 h`**, present a numbered menu with exact time estimates and wait for user go first!):
   - `trim` (`--hero-loss 100 --opp-loss unlimited --max-ply 30`)
   - `recalc` (`60 s`, checkpointable)
   - `calclib` (`--time-s 60 --threshold 100 --max-ply 30`)
   - `make-panel` + `match --log-games` + `exits` + `exit-repair` (`dev` exit patching)
   - `expand` up to **`10,000` positions** (`--time-s 60 --omega 50 --max-ply 28 --max-positions 10000`, auditing `doe` vs `uncertainty` priority!)
   - `fill --verify-beats --time-s 60` (`0` unlinked known links)
   - Rebuild `Stello.Net/Book/opening-book.bin` and verify **`Stello.BookTool verify` exits `0`** (`0` warnings, `0` errors, `0` unsupported proofs, `0` unlinked links).
5. **Payload, `localStorage`, & Gate B7 Matches:**
   - Record raw, gzip, brotli, and **Base64 `localStorage` char count** (`v6` was `110,060` B / `31,865` B br / `146,748` Base64 chars) and confirm `localStorage` headroom stays well inside browser quotas (~5 MB origin limit).
   - Verify exact `SHA-256` parity across `Stello.Net/Book/opening-book.bin`, WPF build & `dotnet publish` `Data/OPENING`, and Web `wwwroot/data/OPENING.bin` build & `dotnet publish` outputs. Keep frozen `StartsV6` (`starts-v6.txt`) intact.
   - State the purpose, estimated duration, and estimated end time in chat and run **`500 ms 1t` `v7` vs `v6` book-on matches** on independent symmetry-deduplicated shallow panels (`panel-ply5` + family-disjoint `panel-ply6-eval`) AND the `compare` changed-move diagnostic, reporting book moves/g, preferred-leaf exits, and time saved.

---

## 3. Bounded Discovery & Working Rule #1

- **Bounded evidence-gated discovery:** Improvements to `BookExpander` priority, `exit-repair`, or offline `fill` coverage backed by `stats` / `compare` / independent panel diagnostics are welcome; do not modify C++ search/eval weights here.
- **Long runs & visible chat reporting (Working Rule #1):** You may autonomously start any test, match, or `BookTool` stage estimated up to **24 hours**. In the **final visible chat message** of every waiting turn (never collapsed mid-turn text), always report **(a) the just-finished stage/match's exact result & actual duration** whenever one completed, AND **(b) the newly started stage/match's purpose, start time, estimated duration, and estimated end time**. If a `60 s/leaf` `recalc` / `calclib` / `expand` stage to `10,000` positions is estimated **`> 24 h`**, present stage time estimates and get explicit user go first, and use checkpointing (`--resume` / `.devcache.txt`) safely.

---

## 4. End-of-Phase Handoff (`Gate B7`)

1. Remove temporary A/B `SearchOptions` switches cleanly (`book_feed_hash` / live verification retained only if validated positive under `Gate B7`).
2. Update `OpeningBookTests.cs`, `BookToolingTests.cs`, `BookLearnerTests.cs`, `SettingsAndBookTests.cs`, `WebHostTests.cs`, and `Stello.Ggs.Tests` (`LearningTests.cs`) for `v7` (`10,000` positions, `v7` main line, deviation format and learner, Base64/upgrade paths, variety unit tests).
3. Verify all `5` C++ presets, `zmm = 0`, `.NET -c Release -warnaserror -p:StelloWasmThreads=required`, all `4` `.NET` test projects, WASM ST/MT `20/20`, and `Stello.BookTool verify` (`0` warnings/errors).
4. Update `Plans/making-stello-7-0-findings.md` with full Phase 6 pipeline metrics, `v7` vs `v6` comparison table, Gate B7 matches, and play-time feature outcomes.
5. Update and `git mv` the newest `"Content and state of the Stello project as of *.md"` to `"Content and state of the Stello project as of YYYY.MM.DD.md"`.
6. Commit cleanly on `feature/stello-7.0` (`--author="cjp-dev <cjp230364@gmail.com>"` + `Co-Authored-By: Antigravity <noreply@google.com>`), run `git fsck --no-dangling`, and ask before pushing.
