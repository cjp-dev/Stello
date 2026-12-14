# Stello 7.0 Prompt 06 — Phase 6: Opening Book (`10,000`-Position `v7`, Play-Time Features, & TT Hints)

- **Recommended Agent:** **Orchestrator** *(Primary: **Neon** `High` · Subagents: **Hydrogen** `High`)*
- **Session Mode:** **Fresh conversation (start a new agent)**
- **Branch:** `feature/stello-7.0`
- **Phase Gate:** **Gate B7** (0 `verify` warnings/unsupported proofs/unlinked links, Base64 `localStorage` budget, `v7` vs `v6` match, variety & `book_feed_hash` validated)

---

## Role & Mission

You are executing **Phase 6: Opening Book** of `Plans/making-stello-7-0-plan.md` using the settled **Stello 7.0 final engine & evaluation** (`clang-release`, staged into `Stello.BookTool` & `Stello.Benchmark`). You own both parts deferred from Stello 6.0: *(1)* play-time book features (`Opt-in variety`, offline bridge / conditional `>= 2 s` live verification, `book_feed_hash` TT move hints), and *(2)* rebuilding and extending the master opening book from `6,000` (`v6`) to **`10,000` canonical positions (`v7`, `OpeningBook.EngineVersion = 7`)** with strict interval proof provenance.

---

## 1. Mandatory Onboarding Reads (Read First)

1. Read the **latest** `"Content and state of the Stello project as of *.md"` in the repository root.
2. Read `Plans/making-stello-7-0-findings.md` (final Phase 5 Stello 7.0 engine & evaluation baseline).
3. Read `Plans/making-stello-7-0-plan.md` **`## Context`**, **`## Phase 6: opening book` (Items 1–4)**, and **`Gate B7`**.
4. Read Phase 7 book engineering details in `Plans/making-stello-6-0-findings.md` (lines `1353–1431`), plus inspect `Plans/Possible remaining Stello book improvements.md`, `Stello.Net/Stello.Engine/` (`OpeningBook.cs`, `BookTracker.cs`, `BookLearner.cs`, `BookTrimmer.cs`, `BookDeviationCache.cs`, `BookCalclib.cs`, `BookExpander.cs`, `BookFiller.cs`, `BookPanel.cs`, `BookExitRepair.cs`, `ComputerPlayer.cs`), `Stello.Net/Stello.Web/Services/` (`WebEngineHost.cs`, `StartupBook.cs`), and `Stello.Net/tools/Stello.BookTool/`.

---

## 2. Phase 6 Checklist (`making-stello-7-0-plan.md` Items 1–4)

### Item 1 — Opt-in Varied Opening Play
- Treat variety **strictly as an opt-in user setting**, never as a benchmark strength claim. Default margin `0` must remain **100 % bit-identical** to current `OpeningBook.TryGetMove` (`random symmetric Black first move, then first stored move even on ties`).
- For nonzero margin: filter for trustworthy origins explicitly (`Unknown` markers can carry `±32,665` so `|value| > WinScore` alone is NOT a certificate, and `WLD` wins lack exact margins!), align units, and enforce a **per-side cumulative loss cap** so concessions cannot compound. Cover with deterministic seeded unit tests across WPF/Web ViewModels & `WebHostTests`.

### Item 2 — Offline Bridge Discovery & Conditional Guarded Live Verification (`>= 2 s`)
- Evaluate `1`-missing-position bridges into known book transpositions **offline** (`fill` / `BookFiller` diagnostics) instead of adding blind live child-transposition heuristics.
- Prototype optional live unbooked-move NWS verification ONLY for long `>= 2 s` turns targeting shallow/stale entries under one shared deadline checking both the incumbent and unbooked alternatives, keeping legal incumbent on interruption and preserving `BookTracker` (3-miss rule) and `WebEngineHost` consistency. Drop if live overhead hurts timed play.

### Item 3 — `book_feed_hash` TT Move-Ordering Hints Only (No Cutoff Bounds!)
- Seed reachable known book children into the unified TT strictly as **move-ordering hints only** (`cost/depth = 0`, never writing partial-book heuristic minimax values as cutoff bounds unless an audited certified `Exact`/`WinLossDraw` bound from `BookTrimmer`'s strict provenance warrants separate testing).
- Measure later hits, cutoff savings, latency, and eviction of deep search entries on warm games; revert cleanly if overhead or eviction outweighs gain.

### Item 4 — Expand Master Book to `10,000` Positions (`v7`, `OpeningBook.EngineVersion = 7`)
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
2. Update `OpeningBookTests.cs`, `BookToolingTests.cs`, `SettingsAndBookTests.cs`, and `WebHostTests.cs` for `v7` (`10,000` positions, `v7` main line, Base64/upgrade paths, variety unit tests).
3. Verify all `5` C++ presets, `zmm = 0`, `.NET -c Release -warnaserror -p:StelloWasmThreads=required`, all `3` `.NET` test projects, WASM ST/MT `20/20`, and `Stello.BookTool verify` (`0` warnings/errors).
4. Update `Plans/making-stello-7-0-findings.md` with full Phase 6 pipeline metrics, `v7` vs `v6` comparison table, Gate B7 matches, and play-time feature outcomes.
5. Update and `git mv` the newest `"Content and state of the Stello project as of *.md"` to `"Content and state of the Stello project as of YYYY.MM.DD.md"`.
6. Commit cleanly on `feature/stello-7.0` (`--author="cjp-dev <cjp230364@gmail.com>"` + `Co-Authored-By: Antigravity <noreply@google.com>`), run `git fsck --no-dangling`, and ask before pushing.
