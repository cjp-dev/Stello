# Stello GGS — findings

Branch `feature/stello-ggs` (from `feature/stello-7.0` @ `7772c3c`), started 2026-12-20.

**Goal.** Stello plays on the Generic Game Server (GGS, `skatgame.net:5000`, Othello service `/os`). It runs as a
separate WPF app that shows the games and a console of the server traffic. It supports auto-accept and manual
commands, synchro games, game logging and book learning. NBoard, XBoard and GTP were dropped for now.

The user guide is [Stello.Net/Stello.Ggs.App/README.md](../Stello.Net/Stello.Ggs.App/README.md).

## Phase 0: protocol sources and captures

- **Sources.** The GGS web pages document the command vocabulary and the game-type grammar, but not the exact `/os`
  output. The exact formats came from:
  1. the current GGS server source (`GGS-12-2026.tar.gz` from skatgame.net/mburo/ggs: `Service/GameLib` `Game.C`,
     `Match.C` and `VC_Request.C`; Othello `OthelloImpl.C`; `Server/Central` `HHMMSS.C`);
  2. its bot kit (`Service/GDK`);
  3. Edax's `ggs.c` (the same code as the Yoka0014/edax-fm-reversi "Kalmia" bot);
  4. live sessions on skatgame.net, using two temporary unregistered logins (`stlcap1`, `stlcap2`) and unrated
     self-play only.
- **Fixtures.** The captures are in `Stello.Ggs.Tests/Data/capture-*.txt`, with passwords redacted:
  - `8`, `8k`, `s8` and `s8r16` games;
  - a timeout game;
  - both sides of a synchro match.
- **Facts the implementation relies on:**
  - **Framing.** Continuation lines start with `|` (the server's `\` separator). Each message ends with `READY`.
    The login prompts sometimes arrive without a newline, so framing completes them on a 120 ms quiet time.
  - **Join/update layout (`client -`).**
    1. `N move(s)` (join only).
    2. `  k: <move>` lines.
    3. Two side lines, `name (rating colour) clock`.
    4. The board between `A B C …` header lines.
    5. `* to move`.
  - **Join after moves.** It adds the clock settings, the start position and moves 1..N-1 before the update part.
  - **Clocks.** A running clock looks like `01:59,0:0//02:00,0:0`. A setting looks like `02:00//02:00`. Times use
    `[-][d.][[HH:]MM:]SS`.
  - **`K?` header.** It appears in every game until a komi is set, not just komi games.
  - **Passes.** The server never passes for a player; `pass` must be sent. The server accepts `pa`, `PA`, `pass`
    and `PASS`.
  - **Synchro.** Games `.N.0` and `.N.1` have swapped colours. The opponent's move arrives only after both players
    have moved. Random-start (`r`) games must be synchro. Self-play synchro is refused ("different players in
    synchro games").
  - **Komi.** Both players send `move/eval` first. Then a new `join` arrives with the komi (`K-2`), the colours and
    the first move.
  - **Request line.** `+  .id rating name clock type R|T|U|S rating name [clock]`. A global request writes `*`
    instead of the opponent.
  - **Results.** A single game ends with `- match … <result>`. Synchro games also get `end .N.k ( p0 vs. p1 )
    <result>`. Results are from the first player's point of view.
  - **`continue`.** `tell /os continue` asks to resume stored games and is silent when there are none, so it is a
    safe keep-alive.
  - **Unregistered logins.** They get `ERR you are not registered` to `tell /os rated ±`, which is harmless, and can
    only play unrated games.

## Phases 1–5: library, bot and app

- **`Stello.Ggs` (net10.0, no UI).**
  - `GgsConnection`: TCP, dual-stack, a reader that never cancels socket reads, a quiet-time flush.
  - `GgsFramer`, `GgsParser` and the message records.
  - `GgsBot`:
    - login and service setup (as Edax);
    - a 60 s keep-alive;
    - the accept policy;
    - one engine per game slot;
    - thread split in synchro (each game always gets half the threads);
    - komi moves and explicit passes;
    - `move/eval/seconds` reporting;
    - reconnect (only after a successful login).
  - `GgsTimeManager`: Edax's margins plus 80 % of the increment. `GgsArchive`: GGF files and `games.txt`.
    `GgsLearning`: book learning. `GgsSession` combines them.
- **Book learning.** `BookLearner.AddGame` alone is unsafe. It creates new positions whose only reply is whoever's
  move was played, and `OpeningBook.TryGetMove` plays the first reply without looking at its value, so Stello would
  repeat the losing side's moves. Learning therefore runs like *Evaluate Book*:
  1. `AddGame`, then `EvaluatePositions`, then `Minimax`, all on a copy of the book;
  2. an atomic swap and save to `%AppData%\Stello GGS\book.bin`;
  3. only between matches: a match pauses learning, and the game is learned again afterwards.
- **`Stello.Ggs.App` (`StelloGGS.exe`, WPF).**
  - Toolbar: connect, auto-accept, seek, move now, settings.
  - One or two boards with clocks counting down, the move list and the search info.
  - A requests list with Accept, Decline and Cancel.
  - A console with colours, an "only /os" filter, and a command box with history.
  - The password is DPAPI-protected (P/Invoke, no extra package).

## Verification (Linux sandbox, 2026-12-20)

- **Build.** `dotnet build Stello.Net.slnx -c Release -warnaserror -p:EnableWindowsTargeting=true
  -p:StelloNativeEngine=false -p:StelloWasmEngine=false -p:NuGetAudit=false` gives 0 warnings and 0 errors.
- **Pre-existing NuGet audit finding.** With the audit on, `Stello.Net.Tests` fails restore with **NU1903**: the
  transitive `Microsoft.Extensions.Validation` 10.0.12 (from `Stello.Web`'s WebAssembly 10.0.12 packages) has
  advisory GHSA-rqwp-67g9-2w53. This is not part of this work.
- **Tests.** `Stello.Ggs.Tests` passes **65/65**. They cover:
  - time and clock formats, the game-type grammar, moves, scores and the time manager;
  - GGF output and `CanLearn`;
  - framer splits and prompts;
  - every `/os` message in the captures;
  - join, update, komi, synchro, random start, requests, match, end and timeout messages;
  - the bot's login, wrong password, play, wait, pass, komi move, synchro engines, the accept/decline policy,
    manual accept, match end and reconnect;
  - a **replay of the captured synchro match**: the same plays in the same order, results, complete records, clock
    settings;
  - a loopback TCP session;
  - `GgsSession` saving GGF files, `games.txt` and a log with the password masked.
- **Live run on skatgame.net.**
  - The real `GgsSession` and `GgsConnection` logged in as `stlcap2`, with a random-move engine because the C++
    engine cannot be built in the sandbox.
  - The capture client (`stlcap1`) challenged it with `8`, `8k`, `s8` and `s8r16`, all at `02:00//02:00`.
  - All 4 requests were auto-accepted, and **6 games** were played to the end: 169 plays and passes, no illegal
    moves, no timeouts, no trust violations.
  - All 6 GGF files and `games.txt` lines were written. The komi game recorded `KM[2.610]` and `RE[+1.390]`.
  - The first attempt failed. The server sent the capture client nothing for 20 s, then closed the connection; a
    minute later it worked again. Retrying was enough.
- **Not verified here (needs Windows):**
  - the real Stello engine (native DLL) and its time use under GGS clocks;
  - the WPF window itself (it compiles, but cannot run on Linux);
  - DPAPI;
  - book learning with real searches.

## Next

- Run on Windows: `dotnet build Stello.Net/Stello.Ggs.App -c Release`, start `StelloGGS.exe`, log in with the bot
  account, and play `8`, `s8`, `8k` and `s8r20` games against a second login or a human. Check the clocks, the GGF
  files, and that the learned book grows.
- Register the bot account with a GGS admin to play rated games.
- Possible later additions: pondering, NBoard, XBoard and GTP, and resuming learning queued before an app restart.
