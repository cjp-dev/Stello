# Stello 9 — Possible Book Play-Time & Engine Improvements

> **Origin:** Moved out of [making-stello-7-0-plan.md](making-stello-7-0-plan.md) Phase 6 on `2026-12-21` (originally deferred from [making-stello-6-0-plan.md](making-stello-6-0-plan.md) Phase 7 Item 2) so Stello 7.0 Phase 6 focuses strictly on improving the opening book itself (`v3` deviation format, unified deviation-aware learner, offline bridge discovery, and the `10,000`-position `v7` expansion).
>
> **Purpose:** These items do **not** improve the opening book's stored content or accuracy directly; they are play-time UX, safety-net, and search-engine features evaluated carefully against [Possible remaining Stello book improvements.md](Possible%20remaining%20Stello%20book%20improvements.md). Because Stello 7.0 Phase 6 introduces `v3` stored deviation records (each position's best unbooked move), Items 1 and 2 below can read those deviation values as certified alternatives when revisited.

> **Related:** [making-stello-9-0-plan.md](making-stello-9-0-plan.md) is the outline for Stello 9.0 itself (speed, threads, search and endgame).

---

## 1. Opt-in Varied Opening Play (UX / Replayability)

Reference: [Opening book improvment.md](Opening%20book%20improvment.md) Phase 4.

- Treat variety/randomness strictly as an **opt-in playing feature**, not an Elo claim.
- **Default safety:** Margin `0` (default) must preserve [OpeningBook.TryGetMove](../Stello.Net/Stello.Engine/OpeningBook.cs#L98) 100 % bit-identically (random symmetric Black first move, then first stored move even on ties).
- **Nonzero margin guards:**
  - Filter for trustworthy outcomes and convert scores to comparable units before sampling — check `Origin` explicitly (`Unknown` markers can carry `±32,665`, so `|value| > WinScore` is **not** itself a certificate, and `WLD` wins do not carry exact margins).
  - Test a per-side **cumulative** loss allowance so several individually small concessions cannot accumulate unchecked across an opening.
  - May read `v3` stored deviation values as certified alternatives / bounds where useful (while never playing an unbooked move unintentionally).
- **Tests:** Cover with deterministic seeded unit tests across `OpeningBookTests`, WPF/Web ViewModels (`SettingsAndBookTests`), and `WebHostTests` (including `Unknown` sentinel, solved-boundary, and cumulative-loss guards) without UI/Web regression.

---

## 2. Guarded Live Unbooked-Move NWS Verification (`>= 2 s`)

Reference: [improve-stello-strength-findings.md](improve-stello-strength-findings.md#L482), [Possible remaining Stello book improvements.md](Possible%20remaining%20Stello%20book%20improvements.md).

- Prototype optional live unbooked-move null-window verification **only** for long `>= 2 s` turns targeting shallow/stale book entries (noting that `100 ms` `exit` `49.6 %` and `all` `50.4 %` both failed previously, and Egaroucid's `ai.hpp:612` checks mover alternatives rather than an unlisted opponent refutation of the incumbent).
- Verify **both** the incumbent book move and unbooked alternatives under one shared deadline, keep the legal incumbent on interruption, and coordinate cleanly with [BookTracker.cs](../Stello.Net/Stello.Engine/BookTracker.cs#L5) (3-miss rule) and [WebEngineHost.cs](../Stello.Net/Stello.Web/Services/WebEngineHost.cs#L83).
- May leverage `v3` stored deviation records as certified alternatives so fresh, already-checked positions avoid redundant live verification.
- Gate behind a temporary `SearchOptions` A/B switch; drop cleanly if live overhead hurts equal-clock timed play at `500 ms` / `2,000 ms` (`book=on`).

---

## 3. `book_feed_hash` TT Move-Ordering Hints Only (No Partial-Book Cutoffs)

Reference: [Possible remaining Stello book improvements.md](Possible%20remaining%20Stello%20book%20improvements.md), Stello 6.0 Phase 4 Item `2C` (`pv_table` rejection).

- Unlike Edax (`book.c:1142`, which seeds from book hits with full search metadata), Stello exits on a book miss and already rejected a dedicated `pv_table`.
- Prototype seeding reachable known book children into the unified transposition table strictly as **move-ordering hints only** (`cost/depth = 0`) — **never** write partial-book heuristic minimax estimates as search cutoff bounds or invent depths.
- Measure later TT hits, cutoff ordering savings, total latency, and eviction of normal deep search entries on warm games.
- Consider certified compatible `Exact` / `WinLossDraw` bounds only separately, relying strictly on `BookTrimmer`'s `[lo, hi]` interval proof provenance.
- Gate behind a temporary `SearchOptions` A/B switch; cleanly revert if overhead or TT eviction outweighs any savings at `500 ms` / `2,000 ms` (`book=on`).

---

## Proposed Verification Gate (When Revisited)

- **Varied play & default safety:** Margin `0` is 100 % bit-identical to `OpeningBook.TryGetMove`; opt-in nonzero variety passes seeded unit tests (`Unknown` sentinel, solved-boundary, and cumulative-loss guards) without desktop/web regression.
- **Live verification & TT hints:** No added latency or playing-strength regression at `500 ms` / `2,000 ms` (`book=on`); temporary `SearchOptions` switches removed cleanly on acceptance or rejection.
- **Cross-platform hygiene:** All C++ presets, `zmm = 0`, `.NET -c Release -warnaserror` test suites, and WASM ST/MT Node tests pass with `0` warnings.
