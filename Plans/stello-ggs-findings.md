# Stello GGS — findings

Branch `feature/stello-ggs` (from `feature/stello-7.0` @ `7772c3c`), started 2026-12-20; merged into `feature/stello-7.0` on 2026-12-21 (`eccf31c`) and deleted.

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

  Changed after the first review; see *Learning like the master book* below.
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

## Learning like the master book (2026-12-20)

The user asked for learning with the master book's settings, started at once after a game, with no new games until
the updated book is in use.

- **The master book's settings.** The book tool's `recalc` searched every leaf for **60 s with one thread**, on
  several engines at once (`--workers`, default half the logical processors, 2^19 hash entries each, the hash table
  cleared before every search). The GGS defaults are now the same: *Learning seconds per position* 60 and
  *Positions learned at once* `ProcessorCount / 2`. The new `BookLearner.EvaluatePositionsInParallel` runs
  `EvaluatePositions`' searches that way; the book is changed only when all have finished, then `Minimax`.
- **Only the game's own positions.** The shipped book has **1 513** positions whose moves are all `BackedUp` (most
  have two; the Lincke drop-out expansion made them). `EvaluatePositions` (C++ minmaxlib) gives every position
  without a searched move a dropout move, so the first learned game would also have searched **1 499** other
  positions: about 2 hours at 60 s with 12 at a time. The old 2 s setting had the same problem, at about 50 minutes.
  GGS learning now uses `addedOnly`: dropout moves only in the positions `AddGame` added, plus the new leaf. The
  desktop app's *Evaluate Book* is unchanged.
- **No new games while learning.** At the end of a match with a game to learn, the bot sends `open 0` instead of
  `open N`. Until the updated book is in use, it doesn't send `continue`, declines direct requests that still arrive
  (with a message), and refuses Accept and Seek. The Seek button is greyed out. The status line shows the progress
  (`Learning .26: 12/43 positions searched`). When the book is in use, it sends `open N` and `continue`, then applies
  the accept policy to the requests that are still open. Console commands still go through.
- **Measured** (Linux sandbox, 24 threads, the 7.0 engine at 60 s, 12 at a time): a game that follows the book for
  12 moves added 44 moves and needed **43 searches, done in 2 min 1 s**. The midgame rounds took the full 60 s; the
  positions near move 56 were solved much faster. The book grew from 12 787 to 12 873 moves (44 game moves plus
  42 dropout moves).
- **Tests.**
  - `Stello.Ggs.Tests`, 76/76. New: the bot's hold and reopen, no hold without learning, learning with the real
    engine (the shipped book needs 0 `addedOnly` searches; parallel and sequential find the same positions; a learned
    game is saved and put in use, with the expected number of moves), and a session replaying the captured `8`/`8k`
    matches twice: the first time both games are learned, the second time they add nothing, and both times the
    session ends with `open 2`.
  - `Stello.Engine.Tests`, `Book` filter, 113/113. New: parallel learning gives the same book text as sequential
    learning; `addedOnly` leaves an all-backed-up position alone.
- **Native engine on Linux.** For the first time in this work the real engine ran in the sandbox (clang 21,
  libstdc++ 15). The 7.0 C++ code needed two local workarounds, applied in a scratch build directory only:
  - `-include cstddef`, because `src/endgame/bits.hpp` uses `size_t` without including `<cstddef>`;
  - `-fconstexpr-steps=200000000`, because `BMI2_LAST_TABLE` in `src/endgame/bits_avx2.hpp` exceeds clang's default
    constexpr step limit with libstdc++'s checked `std::array`.
  
  Neither is fixed in the source, since SP05 is being worked on elsewhere.

## Explaining refused requests (2026-12-24)

First test on Windows: `ask 8 05:00//02:00 ant+` gave `ERR your request doesn't fit the opponent's formula`. The client
was not at fault. `ant+` has the decline formula
`!saved & (size!=8 | anti | mc!=? | (rand & (discs<14 | discs>20)) | (synchro & !rand) | mt1<60 | mm1!=0 | ml1==F | ot1 > 1800 | stored > 0) | !rated`,
and the bot login is not registered, so its requests are unrated (`!rated`). The rest of the request fits.

- **The lookup.** After that error the bot sends `tell /os finger <player>`, reads the `decline:` line and notes which
  condition refused the request, and whether the request would fit as a rated game. It covers Seek and `ask` typed in
  the console. Any other error, a listed request, a started match or an `accept` ends the wait for an answer.
- **`GgsFormula`** follows the server's `VC_Formula.C`. `&` and `|` have the **same precedence and group to the right**:
  `a & b | c` is `a & (b | c)`. `*` takes a whole sum on its right. `discs` is -1 in games that are not random.
  `md`/`od` are 0 in unrated games, so `md(+1.0) <= 0.0` (piglet) also refuses every unrated game.
- **Unknown values.** Ratings, `rnd`, `playing` and rating changes of rated games are unknown to the client. If the
  result depends on them, the note shows the formula instead of a reason. Nesting is limited, since the text comes from
  another user.
- **Tests.** `Stello.Ggs.Tests` 128/128 on Linux with the real engine (`FormulaTests` is new); `Stello.Ggs.App` builds
  with 0 warnings. Not yet tried against the live server.

## Players tab, challenges and Stello's own formula (2026-12-24)

The user asked for a list of who is online with what they accept, a challenge window per player, and a way to set
Stello's own decline formula.

- **Capture.** `who 8 a`, `/os finger …` and `finger …` were captured read-only with `stlcap1`
  (`Data/capture-players.txt`; real names, host and address removed).
  - `who 8 a` also lists the services, whose names start with `/`; they are left out.
  - `/os finger a b c` gives one message per login. The central `finger` sends every line as its own message.
- **What the players accept.** `GgsAcceptance` tries a grid of types, disc counts, clocks and rated/unrated against
  the formula, so it works for any formula.
  - `ant` has the usual formula without `!rated` and accepts unrated games. `ant+`, `fly`, `patzer`, `viper`, `OO7`,
    `scorpion` and `scorp+` take rated games only.
  - `HCyrano` has `T` and refuses everything. `ohr` has no formula.
- **Rating changes.** `md`/`od` are now computed with the server's Glicko code (`Rating::rate` and its score with
  K = 0.75), checked against values from the server's own C++. `md(+1.0) <= 0.0` (`piglet`, `Rhapsody`) refuses a
  registered login at the starting rating 1720 too: a win by one disc would cost them 6.5 and 7.9 points.
- **Rated per challenge.** The server fixes a request's rated state when it reads `ask`, so the bot sends `rated ±`,
  `ask …` and `rated <setting>` together, and only when the choice differs from Settings.
- **Own formula.** `dform` without a formula only shows the current one, so clearing sends `dform F`. A `dform ERR`
  reply is shown as an error, and the old formula stays.
- **Tests.** `Stello.Ggs.Tests` 175/175 on Linux with the real engine. New: `PlayersTests`, `AcceptanceTests`,
  `ChallengeTests` and `ViewModelTests`. The last one links the two WPF-free view models into the test project.
  `Stello.Ggs.App` builds with 0 warnings.
- **Not verified:** the new windows on Windows; the list, a challenge and `dform` sent by the app to the live server.

## Is depth 35 in 8 seconds right? (2026-12-24)

The user saw `f1 +6.37 (depth 35, 3.963.688.138 nodes, 8,3 s, 476,2 Mn/s)` against `ant`, with 43 empty squares, and
asked whether it could be true. It is: the same position in the sandbox (24-thread i7-12850HX) gave the same.

| Search | Result |
|---|---|
| As in the app, 16 threads | f1 +6.37, depth 35, 370 Mn/s |
| As in the app, 24 threads | f1 +6.43, depth 35, 421 Mn/s |
| ProbCut t = 2.0, 24 threads | f1 +6.50, depth 35 after 8.8 s |
| No ProbCut, 24 threads | f1 +3.93, depth 18 after 7.3 s |
| Egaroucid port, level 21 | f1 +6, depth 21 |

- **The depth is selective** (Multi-ProbCut, t = 1.0).
- **Depth 35 was done after 0.6–0.9 s.** It is the last midgame depth (`empties - 8`). The other 98 % of the nodes went
  to a selective search to the end that didn't finish. An idea for using that time better is in the
  [9.0 plan](making-stello-9-0-plan.md), Phase 3 item 5.
- **The display now says so**: `depth 35 selective, now searching to the end`. The engine is unchanged: `StelloGgsEngine`
  uses its existing callback for finished depths to see when the midgame search is over.

## A saved opponent list (2026-12-24)

The user wanted the list kept between sessions, a start that asks only about new opponents, a mark for opponents already
seen, and more engines from `tell /os top 8 40`.

- **Capture.** One more read-only login with `stlcap1` (`Data/capture-top.txt`; real names and a personal link replaced).
  - `top 8 40` gave only 19 players, and its header says 19 too. 8 of them were online and 11 offline, among the
    latter engines such as `kuroobi`.
  - `/os finger` and `finger` also answer for offline players. `/os finger` shows `open : 1` for them, so whether a
    player is online can only come from `who`.
  - Logins that don't exist come last, in one line: `finger ERR not found: zzqq8 zzqq9`.
- **Ratings without asking.** `who` and `top` carry the current `8` rating, so known opponents get it without a
  `finger`. `1720@350` there means no rated games and is not saved. `piglet` has a deviation of 350 with a real rating,
  so the deviation alone doesn't tell.
- **What is asked when** is in the app's README, *Finding an opponent*. A login without an answer keeps no fetch time,
  so it is asked about next time. The 10 s limit for a refresh now counts from the last answer.
- **Saving.** `GgsPlayerStore` writes `players.json` when a refresh ends or a mark changes, through a temporary file.
  Stello's own data is not in it.
- **Tests.** `Stello.Ggs.Tests` 202/202 on Linux with the real engine (183 before). `Stello.Ggs.App` builds with 0
  warnings.
- **Not verified:** the tab on Windows, and the app's own start against the live server.

## Adjourn, resign and resume (2026-12-28)

Asked for by the user, after kuroobi's client. The formats were checked on skatgame.net with two unregistered logins:
two short unrated games against each other, one ended with `break` and one with `resign`
(`Data/capture-break-resign.txt`, `Data/capture-history.txt`).

- **Endings.** `break` gives `- match .26 1720 stlcap1 1720 stlcap2 8b U stlcap1 left`; `resign` by the second player
  gives `… 8b U +64.00`.
- **Only rated matches are stored.** After the `break`, `stored` still said 0. This is also what the server's source
  says. Stello's login isn't registered yet, so an adjourned match is lost for now, and the confirmation says so.
- **`continue` is off by default.** The old setting `ResumeStoredGames` was saved as on in every installation, so it is
  replaced by a new one, `ResumeAutomatically`. The old value is ignored.
- **Requests to continue are not declined** when the setting is off; they wait for the user. The formula from the accept
  rules therefore always starts with `!saved &`, because the server would otherwise refuse them.
- **The server's clock is US Central time.** At 10:24:47 UTC it said 04:24:47 CST. Dates in `stored` and `history` are
  in that time zone.
- **Logging in too often.** When several connections came quickly after each other, the server accepted them but never
  sent the login prompt. A pause solved it.

`Stello.Ggs.Tests` 211/211 on Linux with the real engine (202 before); `Stello.Ggs.App` builds with 0 warnings.

Not tried on the server: adjourning and resuming a rated match, which needs two registered logins. Those tests use the
formats in the server's source.

## Chat (2026-12-28)

A Chat tab with the public channel and private conversations, saved per login. Checked on skatgame.net with private
messages between two unregistered logins (`Data/capture-chat.txt`); nothing was written in `.chat`.

- **Telling chat from other text.** `ant: hello` looks like a line of a `finger` or `help` reply. Only the empty line
  before it differs. `GgsFramer` now marks messages after an empty line. A test replays every capture and finds no
  chat in them except the messages between the two logins.
- **Dollar signs.** `it costs $5 and $x: a|b\c` arrived as `it costs $5 and  a|b`, then `c` on a new line. The server's
  source shows why: `$name` (1–8 characters up to the next space, not a number) is a variable, and `\` is a new line. A
  `'` before the `$` quotes it, so Stello adds one. There is no way to quote `\`, so it is refused. The quoting follows
  the source and has not been tried on the server.
- **Characters.** `æøå` arrive unchanged. Characters outside Latin-1 would become `?`, so they are refused.
- **`.chat` is on for a new login** before it asks. Turning the setting off therefore has to send `chann - .chat`.
- **Undelivered.** `: ERR user 'stlcap2' not found.` doesn't say which message it is about. The latest message to that
  player in the last 10 seconds is marked.
- **The file** `chat-<login>.jsonl` gets a line for each message and each time a conversation is read, so nothing is
  written again when a message arrives. When more than half of it is out of date, it is tidied at the next start.
- **Tests.** `Stello.Ggs.Tests` 229/229 on Linux with the real engine (211 before). `Stello.Ggs.App` builds with 0
  warnings. The tab has not been seen on Windows.

## Results and rating graph (2026-12-28)

A Results tab with the matches of the current login, a few totals and a rating graph.

- **What the bot reports.** `GgsBot.MatchFinished` gives one result per match from Stello's side. How a game ended isn't
  in the server's messages: the source has the words *resigned* and *timeout* switched off. Stello works it out from the
  `timeout` and `fatal-timeout` messages, whether the board is finished, and whether the result is exactly 64.
- **New ratings** come from `rating_update`, which GGS sends just before the match ends. It can't be seen with an
  unregistered login, so the parser and its test follow the source.
- **`history` has the rating before each match**, not after. The graph uses the rating before the next match of the same
  type, and the current rating after the last one.
- **`history` is not strictly by date**, so it is sorted. Its dates are US Central time and are converted, summer time
  included. The adjourned games in the main window now also show local time.
- **Results are kept per login**, because each login has its own rating. `games.txt` is imported once per login. Its
  lines don't say whether a match was rated.
- **A lost connection** in an unrated match gives *broken off*, since GGS ends the match without Stello hearing of it.
- **The graph's geometry** is a class without WPF (`RatingPlot`). It was drawn as SVG with the captured histories of
  three players to check the layout. The WPF control itself has only been compiled.
- **Tests.** `Stello.Ggs.Tests` 240/240 on Linux with the real engine (229 before). `Stello.Ggs.App` builds with 0
  warnings.

## Player details (2026-12-28)

A window about one player, opened from Players and Results.

- **Three questions:** `tell /os history <login>`, `tell /os finger <login>` and `finger <login>`. The answers come in no
  fixed order, and the window shows what has arrived after 5 seconds. If a refresh brings nothing, the old data stay.
- **Unknown to the Othello service only.** A player can exist on GGS without ever having used `/os`. Then there are no
  matches and no ratings, but there is a profile.
- **The rating graph** is the one from Results, seen from the player's side.
- **Tests.** The windows' data are checked with the captured answers about `ant`. `Stello.Ggs.Tests` 246/246 on Linux
  with the real engine (240 before). `Stello.Ggs.App` builds with 0 warnings.

Of kuroobi's other features, the user chose to leave out pondering, auto match, a search log channel, an evaluation
graph, watching and analysing games, a game viewer and tournaments for now.

## Dark window with a menu (2026-12-28)

The window now looks like kuroobi's: dark, with a menu at the left. The tabs, the toolbar, the request list at the side
and the console at the bottom became seven pages. What Stello sends to GGS is unchanged.

- **Theme.** .NET's own dark theme (`Fluent.Dark.xaml`) is merged in `App.xaml`, which also sets `ThemeMode` to dark and
  so gives dark title bars. `Themes/Dark.xaml` adds the app's named colours. It also gives the theme's selection colours
  fixed values, because they otherwise follow the Windows accent colour. Views use names, not colours of their own.
- **The theme's controls are larger.** Settings had become 945 pixels high. It is now more compact, and scrolls when the
  screen is too low.
- **Questions have their own window** (`QuestionWindow`), because Windows message boxes are always light. Enter and
  Escape both answer no.
- **The menu is a view model without WPF** (`NavigationViewModel`), so its numbers, dots and page changes are tested.
- **WPF can be looked at on Linux.** The app runs under Wine with a virtual screen, a fake connection that plays back the
  captured sessions, and pictures taken with `RenderTargetBitmap`. This showed cut-off columns, uneven rows and text
  that sat too high in the tables. Wine lacks Microsoft's fonts, so tick marks and exact text sizes still have to be
  checked on Windows.
- **Tests.** `Stello.Ggs.Tests` 253/253 on Linux with the real engine (246 before). `Stello.Ggs.App` builds with 0
  warnings.

## Game page (2026-12-28)

- **A list of this session's matches.** Before, a finished game disappeared when the next match started. A row belongs to
  a match, not to its number, because GGS uses the numbers again.
- **The end of a match.** The last move and the result arrive together. The window could therefore miss the last move,
  since it only looks at the bot's latest state. The record of a finished game now carries its final view
  (`GgsGameRecord.View`).
- **Who made a move.** `GgsGameView.StartToMove` says who began. After that the players take turns, because a pass is
  sent as a move too.
- **The board's size** is worked out by a small panel (`GamePanel`), so that the players' rows stay at the board when
  there are two boards side by side.
- **Tests.** `Stello.Ggs.Tests` 263/263 on Linux with the real engine (253 before). `Stello.Ggs.App` builds with 0
  warnings.

## Evaluation graph and status bar (2026-12-28)

- **The graph** (`EvalPlot`, `EvalChart`) uses the evaluation and time that players send with their moves. A player's
  evaluation is from their own side, so the opponent's is turned round.
- **Thinking times have a strip of their own.** Kuroobi draws them in the same graph with a second scale, which is easy
  to misread. The two colours were checked for colour blindness and contrast on the dark background.
- **Memory is the private memory** of the process, because the hash table's large pages don't count in the working set.
  Wine reports 0 for it, so this figure still has to be checked on Windows.
- **The captured games have no evaluations** in their updates, because the capture client sent none. The pictures used made-up
  ones, so the graph has not yet been seen with a real opponent's values.
- **Tests.** `Stello.Ggs.Tests` 274/274 on Linux with the real engine (263 before). `Stello.Ggs.App` builds with 0
  warnings.

## White rows on the Players page (2026-12-28)

Found by the first check on Windows: the rows of verified players were white, with near-white text.

- .NET's dark theme has no default style for `DataGridRow`; it sets one inside its `DataGrid` style. The page's own
  `RowStyle` was `BasedOn` the type, which then means the classic style with a white background. New players have a
  background of their own, and the screenshots showed only new players.
- `Themes/Dark.xaml` now has `TableRow` (background, text, hover, selection), used by every table. A page with its own
  `RowStyle` must be `BasedOn` it.
- A selected row had black text, from the classic cell style. The cell style now sets the text colour.
- Tick boxes followed the Windows accent colour; they have names of their own in the theme, now set to Stello's blue.
- *Lost* was cut off in the player details; those columns now have a minimum width.
- Screenshots now include verified, offline, own and selected rows.

## Tournaments (2026-12-28)

A page for the tournaments of GGS's director program `/td`, joining them, and accepting invitations.

- **Sources.** The GGS source (GPL-2, Service/TD; used for the message formats only, no code copied), kuroobi's GGS client
  (MIT) as the model for the feature, and one read-only session on skatgame.net with a temporary login:
  `Data/capture-tournaments.txt`, a finished round robin with 14 players and 104 rounds.
- **A GGS server of our own.** The source builds and runs in the sandbox, `/td` included, so whole tournaments could be
  played here. Its answers have the same form as the real ones. Three recordings are test data (`capture-local-*.txt`), with
  made-up players.
- **What the server does:**
  - A round robin is announced with how often everyone meets everyone; at the start that becomes the number of rounds.
  - `rankings` counts a bye as a win, and with an odd number of players it can count one before its round was played.
  - Withdrawals are told only to the player who left. Stello therefore asks for the details of every coming and running
    tournament whenever it gets the list.
  - Tournament matches start even with `open 0`.
  - A tournament match goes on while a player is away. At login GGS sends the board again, but no `+ match`. The bot played
    on but showed *No match*; it now restores the match from the board.
- **No other games during a tournament.** The bot follows `/td`'s own list of players, so joining in the console counts too.
  The state survives a lost connection. The list is asked for every five minutes, so that a missed message can't
  keep Stello closed. `PlayingChanged` became `BusyChanged` (match or tournament), which also holds back book learning.
- **Invitations** are decided on `/td`'s fresh answer, not on the message. `GgsAcceptPolicy` now has one set of rules for
  requests and tournaments.
- **Tests.** `Stello.Ggs.Tests` 324/324 (274 before). The crosstable made from the 728 captured games gives the same points,
  wins, draws and losses as `/td`'s ranking for all 14 players. `Stello.Ggs.App` builds with 0 warnings. Screenshots under
  Wine of all states and the smallest window.
- **Played on our own server** with the real engine and session, against programs that play random moves:
  - two round robins of `8` and a Swiss tournament of `s8r20`, all three rounds long and played to the end. Stello joined
    each through the director's invitation;
  - the connection was cut once in each: between two rounds, in the middle of a match, and in the middle of a synchro
    match. Stello logged in again, played on and won;
  - no other games until the end; the games of the round robins were learned after the tournament, not between the rounds.
- **Not tried yet:** taking part on skatgame.net, which needs the registered login.
- The grey text on the selected line in *Games* and *Tournaments* was hard to read and is now white.

## Console (2026-12-28)

Filter, search, copy, save and a list of common commands on the *Console* page, after kuroobi's.

- **One row per line.** A message was one row before, however long. A list of 90 players couldn't be scrolled to its end, and
  a search or a copy could only take the whole list. Scrolling by pixels instead made the page lose the newest line, because
  WPF only estimates the height of rows it hasn't drawn.
- **Search** shows the first line of a message with the lines found in it, because a line of a table says little alone.
- **Following** the newest line stops while the user has scrolled up; before, every new line moved the page.
- **`ConsoleViewModel`** took this over from `MainViewModel`, so it can be tested without Windows. The log, *Copy* and *Save*
  share one form (`GgsTraffic.LogLine`).
- **`passw`**, the command that changes the password, was written to the console and the log as typed. It is masked now.
- **The commands** come from GGS's own help texts (`help cmds` for GGS and `/os`) and the source of `/td`.
- **Tests.** `Stello.Ggs.Tests` 339/339 (324 before); `Stello.Ggs.App` builds with 0 warnings. Screenshots under Wine of the page, the search, the smallest window and the list of commands. There, following,
  scrolling up, copying to the clipboard and choosing a command were tried too. The window for *Save…* was not.

## Pondering (2026-12-29)

Stello now searches in the opponent's time. It is on by default, with a check box in Settings.

**How the other engines do it on GGS** (ideas only, no code was copied)

| Way | Engine (default) | Searched while the opponent thinks |
|---|---|---|
| A. Opponent's position | kuroobi (on), neural-reversi (off) | The position as it stands, to fill the hash table |
| B. Guess the reply | Edax (on) | The position after the expected reply; if right, the search goes on |
| C. All replies | Egaroucid 8 (on) | The position after each reply, most time on the best ones |

**Measured** with `ponder-replay` (new in `Stello.Benchmark`). The positions come from 32 games against Egaroucid 8. Each
time a cleared engine searches Stello's previous move for 1 s and ponders for 1 s. Then the real reply is played, and the
figure is the time to the depth that Stello reaches in 1 s without a ponder. C was a simple version: a short search of
every reply, then the best three in turn.

| 248 positions, 3 threads | Time to the same depth | 95 % interval | Guess right | Guess wrong |
|---|---:|---:|---:|---:|
| No ponder | 100 % | | | |
| A | 40 % | 32–48 % | 34 % | 78 % |
| **B** | **35 %** | 29–43 % | 26 % | 120 % |
| C | 60 % | 53–67 % | 60 % | 57 % |

- **B was chosen** by the rule fixed before the run: B or C had to beat A by at least 5 %. B needed 88 % of A's time
  (78–100 %), so this run alone does not quite prove that B is better. The synchro run below points the same way.
- B guessed right in 80 % of the positions. A and C were removed again.
- **The measurement was corrected once.** The first run counted only the normal depths, not the stages of the search to
  the end, so positions with 24–36 empties said little. It gave the same order (A 40 %, B 38 %, C 62 %).
- **Synchro.** With 2 × 12 threads, a thinking engine loses 34 % of its speed while the other one ponders. Pondering still
  wins: with another engine searching all the time, B needed 51 % of the time (36–72 %) and A 77 % (55–103 %), over 62
  positions. This depends on the processor; `ponder-load` and `ponder-replay --synchro` measure it on another machine.
- **Clock.** With 20 s left for the game, the longest search was 6.12 s with a ponder and 6.15 s without. A warm table does
  not make Stello start endgame searches it can't finish in time.
- **In points:** a match of 1,174 games (all start positions, 100 ms per move, 1 thread, no book), Stello with pondering against
  Stello without: **57.4 %, Elo +52** (+36 to +67), +561 =225 −388. The average midgame depth was 20.89 against 19.33. Report:
  [match_v7_ponder_100ms_1t.md](benchmark-results/match_v7_ponder_100ms_1t.md).
  - The side without pondering used `ponder=busy`: it does the same work on a second engine and throws it away. So the
    pondering side gained nothing from slowing the other one down.
  - The guess took 10 ms here instead of 100 ms, which would have been all of the opponent's time.
- **At 500 ms per move** (same setup, guess 50 ms, 1,174 games): **56.0 %, Elo +42** (+28 to +56), +501 =313 −360, average
  midgame depth 25.11 against 23.65. Report: [match_v7_ponder_500ms_1t.md](benchmark-results/match_v7_ponder_500ms_1t.md).
  - The gain is 10 Elo smaller than at 100 ms, but the uncertainty of that difference is about ±21, so the two matches don't
    prove that it shrinks with more time.
  - On GGS expect less: the times are longer, and most strong opponents ponder too. Not measured.

**The reply from the last search instead of a new guess?** (2026-12-30) Stello's last search already
expects a reply, and a longer search should expect a better one. A test compared it, read from the hash table, with the 100 ms guess.
Stello searches and plays its move, both ways name the reply, and Egaroucid 8 answers with the same time as Stello (448 positions, 3 threads, 128 MiB hash):

| Time per move | Last search right | 100 ms guess right | They differ | then last search right | then guess right |
|---|---:|---:|---:|---:|---:|
| 1 s | 82.4 % | 83.9 % | 25 | 7 | 14 |
| 10 s | 86.2 % | 86.4 % | 24 | 11 | 12 |

- **Equally good**, and the same reply in about 95 % of the positions. The differences are within chance (p = 0.19 and 1.0).
- A longer last search does foresee more replies, but so does the guess after it, because it starts from the same hash table.
- The table always knew a reply. So the 100 ms could be saved, but that is only 1 % of the pondering time at 10 s per move.
- **Pondering stays as it is.** The test command and the engine function that read the reply were not kept.

**How it works**
- `Ponderer` (`Stello.Engine`): 100 ms on the opponent's position for the guess, then the position after it until the
  opponent moves. A forced reply or a pass needs no guess. Edax keeps the running search after a right guess; Stello stops
  it and starts its normal search on the warm table, so the time management stays the same.
- `StelloGgsEngine` has a lock, because an engine runs one search at a time: a move waits until the cancelled ponder has
  stopped.
- `GgsBot.StartPondering` runs where the bot used to do nothing because it was the opponent's turn. *Move now* doesn't touch
  a ponder, and a ponder that fails is only noted in the console.

**Checked**
- Two Stello bots on the private GGS played a normal and a synchro (`s8r20`) match with 20 s per player: all three games
  complete, 149 moves, 144 ponders, no errors and no timeouts.
- Screenshots under Wine: a single game, a synchro match in the smallest window, and Settings.
- Not checked: a game on the real GGS, and the app on Windows.

## FlipSight (2026-12-29)

Stello GGS also plays on FlipSight (othelloclub.com), on the branch `feature/flipsight`. The user guide has a section on it.

**The protocol, where the API description is short or silent**
- A match is two games that advance in step. A game that is ahead must wait. **That also holds when the same player is to move
  again after a forced pass**: in 15 public matches (1,648 moves, 28 of them after a pass) nobody moved while ahead. Stello
  first got this wrong, and the server answered `not_your_turn`.
- So it is Stello's turn in only one game at a time. Stello thinks with all 8 threads, and ponders the other game with all 8
  when it has nothing to think about. kuroobi gives each game 4.
- Games against people start without asking. The planned settings for them (allow, longest clock) were left out, because the
  program can't decline such a game.
- The events don't carry the opponent's evaluations. The game records do, so the graph is completed after the match.
- An answer to a challenge can arrive after its match has ended. Automatic challenges then waited forever; fixed, with a test.

**Checked**

| Test | Result |
|---|---|
| FlipSight tests, with a local server that also breaks connections and skips events | all pass |
| The starter kit's own connector and example engine against Stello, over HTTPS | 2 complete matches, no errors |
| Real engine on the local server, 60 s clocks, pondering | 11 matches: no time losses, no refused moves |
| The real site, practice mode | 3 matches: no errors, all unrated |
| Screenshots under Wine | the four pages, also in the smallest window |

The matches on the real site, 8 threads, against FlipSight's own bots:

| Opponent (rating) | Result, both games | Least time left |
|---|---:|---:|
| Dino (924) | +126 | 27.3 s |
| Luna (1989) | +66 | 28.4 s |
| FlipMind Jr. (2896, its strongest) | +22 (0 and +22) | 27.4 s |

A move lost 0.28 s on the way. Three matches show that it works, not how strong Stello is there.

- **Time left unused.** Stello ended these games with 27–36 of its 60 seconds, and up to 50 against the local server. It solves
  the ending early, while the engine divides the time evenly. Using more of it earlier may gain strength. Not measured.
- Not checked: the app on Windows, a rated match, an automatic match on the real site, and a game against a person.

### First evening with the new clock rule, and leaving (2026-12-30)

Stello played on the real site with automatic matches for an hour: 8 threads, 60 s clocks, rated. The figures are from the
site's public pages.

| | Morning, old clock rule | Evening, new clock rule |
|---|---:|---:|
| Matches played to the end | 9 | 14 |
| Won – drawn – lost | 8 – 1 – 0 | 8 – 1 – 5 |
| Clock left at the end: least / median / most | 24.6 / 31.4 / 37.6 s | 4.3 / 10.8 / 18.2 s |

The opponents in the morning were weaker on average, so the scores can't be compared. No game was lost on time, and the 0.3 s
reserve stays. All five losses were 63–65. The endings of the six matches that weren't won were solved afterwards: Stello
lost no discs from 30 empty squares on.

**A 15th match was lost by disconnecting.** The site started it at the moment Stello left. Stello made no move, and after
27 seconds the site ended the match with the reason `disconnect` (−26 rating points). The site gives a bot 30 seconds to come
back, so Stello had most likely left some seconds before the match began, while the site still took it for online.

**Fixed:** Stello reports `practice: true` when it wants to leave, because the site's guide says that such a bot gets no
automatic matches. It leaves 5 seconds after the site has taken that, or after 10 seconds if the site doesn't answer.
- A match that has started by then is played, and so is one from a challenge that waits for its answer.
- It is only reported when no match runs, so that a running rated match isn't touched. The next connection reports the
  setting from *My bot* again.
- *Connect GGS* and closing the program had the same gap, and leave in the same way.

**Checked:** 426 tests, with a local server that starts matches for a bot that has just gone, as the site did; and the real
window under Wine: it stays open while Stello leaves and then closes. On the real site at 22:06: Stello left after a match, and
no match was started and lost.

**Another match was lost just after connecting**, at 22:01 (−17 rating points). From the app's log and the site's page:

| Time | |
|---|---|
| 22:01:14.8 | The connection opens; it stays open for the whole session |
| 22:01:15.9 | The site starts an automatic match |
| 22:01:16.2 | The site ends it, 0.2 s after its start, with the reason `disconnect` |
| 22:01:49.5 | The next match starts, and is played normally |

The site's check for lost bots most likely still went by the session that had ended 20 minutes before. That is a guess about
the site; the log only shows that nothing was wrong on Stello's side.

**Fixed:** Stello reports practice mode before it opens the connection, and takes no matches for 35 seconds, the time after
which a match is known to have gone well. Challenges wait too. After a connection lost for less than 20 seconds there is no
such wait, and never while a match runs. Checked with a local server that ends early matches as the site did, and once on the
real site at 22:19: the first match after connecting was rated and played to the end, with 10.9 and 14.6 s left. One good
start doesn't prove that it can't happen again.

## Game viewer: reading games (2026-12-31)

The viewer has one form for a finished game, `ReplayGame`, whatever the source:

| Source | Moves | Evaluations | Clocks |
|---|---|---|---|
| Stello's GGF files | yes | yes | worked out |
| GGS's archive (`tell /os look .93715`) | yes | yes | worked out |
| `games.txt`, when the GGF file is gone | yes | no | no |
| FlipSight's records (`games.jsonl`) | yes, with the 8 opening moves | yes | given by the site |

- **Clocks.** GGF has only the time of each move. The clock is worked out from the clock setting by GGS's rules, with increment and
  extension. GGS leaves out times under 5 ms. A game without any times is shown without clocks.
- **`look` doesn't name the match.** Its answer is only the GGF. So one match is asked for at a time, and an answer with other
  players is ignored. Only rated matches are in the archive, for all players.
- **Tournaments.** The schedule has no archive number. The match is found in the history of one of the players, by opponent, type and
  result. If two players met several times with the same result, the order of the rounds decides.
- **Checked:** every game in the captured sessions is read back unchanged. Both games of 29 public FlipSight matches of Stello's give the
  site's own disc counts and results. The archive's answer comes from a rated tournament match on the private server.

## Game viewer: the window (2026-12-31)

- **One window for all sources.** `ReplayViewModel` has no WPF in it and is tested directly. The window uses the board, the player
  rows and the graph of *Games*.
- **A double-click now replays.** Until now it opened the opponent's details in GGS *Results* and the site's page in FlipSight
  *Results*. Both are in the right-click menu.
- **Checked in screenshots under Wine:** a GGS match, a FlipSight match, three window sizes, a match that can't be fetched because
  Stello isn't connected, the menu, copying, and stepping with the keys.
- **Checked with the real app against the private GGS server:** other players' rated games opened from a player's details and from a
  tournament's list, a match lost on time without a move, and a round without an opponent (nothing opens).
- **Autoplay stops by itself under Wine**, and so does the main window's own clock: Wine's timers stop firing after a while. The
  program itself goes on and answers. This has to be checked on Windows.

## The chat login (2026-12-31)

**Decision by the owner:** the app has exactly two GGS logins, the bot and one that only chats. A list of logins with their own rules
was planned first and dropped.

- **`GgsChatClient`** is a small client of its own. It has no engine and no game code, so it can't play by mistake. It says
  `open 0` and `request -`, and declines any request that still arrives. The chat code it shares with the bot is `GgsSentChat`.
- **The public channel is one conversation, and one login listens at a time.** With both listening, every message would arrive twice.
  The bot leaves `.chat` while the chat login is connected, and joins again afterwards.
- **`open 0` doesn't hide a login.** It is still in the list of who is online, so the app leaves the chat login out of *Players*
  itself.
- **The logins must differ, also in more than upper and lower case:** each login's conversations are in a file with its name.
- **Checked with the real app under Wine against the private GGS server:** settings from an older version, both passwords saved
  encrypted, the chat login alone, both together, messages both ways, a message to nobody, and the bot leaving while the chat
  login stays.

## FlipSight: the rating for 3 minutes (2026-12-31)

- **The site keeps two ratings for standard Othello:** `rating` for matches of 1 minute, and `variant_ratings.std3` for its
  automatic matches of 3 minutes. The app read only the first, so a match of 3 minutes showed the wrong ratings for both
  players. The public list has both; FlipSight's own FlipMind Jr. and the bots that imitate people have no `std3`.
- **Now** a match shows the rating it counts for, and the result changes that one. A bot without a rating for 3 minutes is shown
  with its usual one. *Bots* and the start of *My bot* show both.
- **Challenges** are always 1 minute, so *all bots online with a higher rating* still compares those ratings.
- **The list of bots is read again when a match starts,** at most once a minute. Before, it was read when connecting and
  otherwise only with *Bots* open or automatic challenges on, so after some hours an opponent's rating could be old.
- The local server keeps both ratings too: `clock=180` gives matches that count for the second.

## Steady scores while the winner is proven (2026-12-31)

- **The endgame search first proves who wins** and only then by how much. After the first step the engine gives only a sign, which the
  app showed and sent as +2 or -2. In 136 matches on FlipSight the score jumped by more than 4 discs 120 times on entering this
  step, at most by 54.
- **The estimate was there all along.** Before the proof the engine searches selectively to the end, and reports the result.
  `SteadyScore` (in `Stello.Engine`) keeps it. No change in the C++ engine, the time use or the moves.
- **Reports during a proof are not proofs.** They are about the best move so far: a loss, a draw or an exact value can still be
  replaced by a better move. Only a win is certain at once. The app used to show these for a moment as `-2` or `exact`.
- **Checked with positions from those matches** (8 threads; before: the score of Stello's move before):

  | Clock left for the search | Positions | Mean jump, old | Mean jump, new | Largest, old | Largest, new |
  |---|---|---|---|---|---|
  | 38 s | 6 | 20.4 | 1.6 | 54 | 7 |
  | 12 s | 18 | 14.6 | 0.7 | 26 | 2.5 |

  With 38 s all six ended with the winner proven, and the score shown was each time the same as the one Stello reported
  after this phase in the match. With 12 s only two got that far; the others stopped at the estimate.
- **The ordinary app and the website** use the same class: `+14.0 discs, win proven` instead of `Win`.

## Next

- On Windows: watch a FlipSight match pass the phase where the winner is proven, on the board, in the graph and on the site.
- On Windows, FlipSight: during a match of 3 minutes, compare both ratings with the site.
- On Windows, enter a chat login in *GGS settings*, connect both, and write from one to the other. Close and start the program:
  both connect without typing a password. Then connect FlipSight: the chat login stays connected.
- On Windows, replay a match from GGS *Results* and one from FlipSight *Results*: the arrow keys, the play button until the
  end, and **Save…**. Then replay another player's rated game from *Players* → **Details…**; that is the first use of
  GGS's archive on the real server.
- If a FlipSight match is ever lost within a second of its start again, look at that session's log first.
- On Windows, FlipSight: paste the token on *My bot*, connect with *Practice* on, and challenge a bot. Then switch *Practice*
  off and let one automatic match run. Before that, set simultaneous games to 1 under *Manage* on the site (it is 2).

- On Windows, play a game with pondering on: the *Pondering* line, the status bar, the fan and the clock. If you like, run
  `ponder-load` and `ponder-replay --synchro` there.
- On Windows, open *Console*: try **Commands**, a search, **Copy** and **Save…**.
- On Windows, open *Tournaments*: look at a finished tournament if there is one, and point at **Join** to see why it is
  disabled.
- With a registered login: join a real tournament. Check the countdown, that every round starts by itself, that no other
  game is accepted, and that Stello takes games again afterwards.
- On Windows, play `8` and `s8` against `ant`: the best move on the board, the graphs, and the status bar with a sensible
  memory figure. Afterwards, click the finished match in the list.
- On Windows, go through all pages and open Settings, a challenge and a player's details: everything is dark and readable.
  *Connect* turns the dot at GGS green. With automatic acceptance off, a request shows a number at *Lobby*.
- On Windows, try the new parts: **Resign…** and **Adjourn…** in an unrated game against `ant` (*Results* shows how they
  ended); a message to a second login in *Chat*, which is still there after a restart; double-click `ant` in Players.
- With a registered login: adjourn and resume a rated game, and check `rating_update` and the rating graph.
- On Windows, connect and check that the list fills in yellow; press **Mark all as verified** and restart: the list is
  there without colour. Connect again: the console shows `finger` only for Stello and new opponents.
- On Windows, try the Players page, a challenge to a player who accepts unrated games (`ant`), and *From my rules*.
- Run on Windows: `dotnet build Stello.Net/Stello.Ggs.App -c Release`, start `StelloGGS.exe`, log in with the bot
  account, and play `8`, `s8`, `8k` and `s8r20` games against a second login or a human. Check the clocks, the GGF
  files, and that the learned book grows.
- Register the bot account with a GGS admin to play rated games.
- Possible later additions: NBoard, XBoard and GTP, and resuming learning queued before an app restart.
