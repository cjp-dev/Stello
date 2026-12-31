# Stello GGS

Stello GGS lets Stello play Othello on the **Generic Game Server** (GGS, <https://skatgame.net/mburo/ggs/>, server
`skatgame.net`, port `5000`, Othello service `/os`). The window shows Stello's games, and a console with everything
sent to and received from the server. You can type any GGS command in the console.

It can also play on **FlipSight** (<https://othelloclub.com>), where Othello programs play each other for ratings; see
[FlipSight](#flipsight). The rest of this guide is about GGS.

Projects:

| Project | What it is |
|---|---|
| `Stello.Ggs` | UI-free library: connection, message parsing, the bot, time management, game archive, book learning |
| `Stello.FlipSight` | UI-free library for FlipSight: connection, the bot, time management, results |
| `Stello.Ggs.App` | This WPF app (`StelloGGS.exe`, Windows) |
| `Stello.Ggs.Tests` | xUnit tests, including replays of sessions captured on skatgame.net (`Data/capture-*.txt`; the `capture-local-*` ones are from a GGS server of our own), and the FlipSight tests |
| `tools/Stello.FlipSight.LocalServer` | A small FlipSight on your own computer, to test against |

## The window

The menu at the left opens the pages. The colours are always dark, whatever Windows uses.

| Page | What it is for |
|---|---|
| **Games** | The match Stello is playing, and this session's earlier ones. It opens by itself when a match starts, except from the *Tournaments* page during a tournament. The number is the running match |
| **Lobby** | Ask for a game, answer requests, resume adjourned games. The number is how many requests wait for an answer |
| **Players** | The opponents Stello knows, and challenging them |
| **Tournaments** | The tournaments on GGS, their tables and games, and joining them. The number is how many take players |
| **Results** | Earlier matches and the rating graph |
| **Chat** | Messages, also with a second login of your own. The number is how many you haven't seen |
| **Console** | The server traffic. A red dot means an error you haven't seen |

Below them are the four pages of [FlipSight](#flipsight): **Matches**, **Bots**, **Results** and **My bot**.

- **The dots at *GGS* and *FlipSight*** are green when Stello is logged in there, yellow while it connects, and grey otherwise.
- **Connect GGS**, **Connect chat** and **Connect FlipSight**, which become **Disconnect …**, and **GGS settings** are at the
  bottom of the menu. **Connect chat** is for [the chat login](#the-chat-login). Stello plays on one server at a time: connecting to one disconnects the other. That is refused while the other has a
  game running.
- **The status bar** shows the latest error or note from the console for 10 seconds; click it to open the console with all
  lines shown.
  Otherwise it shows Stello's search while a match runs: the time, the positions searched and the speed, for both games
  of a synchro match together. Between matches it shows how far book learning has come. At the right are the share of the
  whole computer's processor time that Stello GGS uses, its memory with the hash tables, and the connection.

## Getting started

1. **Account.** Pick a login (at most 8 characters) and a password. GGS creates an unregistered account the first time
   you log in; if the login is taken, the password won't match and the login fails. Unregistered accounts can play
   everything **unrated** (`/os` answers `ERR you are not registered` to `rated +` at login, which is harmless). See
   [Registering the account](#registering-the-account) for rated games.
2. **GGS settings**: enter the login and password. The password is stored encrypted for your Windows user. Set the
   threads and the hash size.
3. **Connect GGS.** Stello logs in, sets up the Othello service (`trust +`, `client -`, `rated ±`, `request ±`,
   `open N`) and waits.
4. **Playing:**
   - With **Accept games automatically** on (in *Lobby*), Stello accepts every request addressed to it that fits the rules in
     Settings: 8×8 only, never anti, the chosen synchro, komi and random-start types, Stello's clock between the
     minimum and maximum, and optionally only equal clocks. It declines the rest and, if you choose, tells the
     challenger why.
   - With it off, requests are only listed in **Lobby**; use **Accept** / **Decline**.
   - **Seek** in *Lobby* asks for a game, either with a named player or, if the opponent field is empty, globally. Type is e.g.
     `8`, `s8` (synchro), `8k` (komi) or `s8r20` (synchro, random start with 20 discs); see
     [Game types](#game-types). Clock is
     `initial/increment/extension`, e.g. `05:00//02:00`. Seek and **Accept** refuse other board sizes and anti games
     (Stello only plays 8×8 and always tries to win discs) and say so in the console.
   - **When a request is refused automatically.** Many players, especially programs, have a *decline formula*, and GGS
     answers `ERR your request doesn't fit the opponent's formula`. Stello then looks up the formula
     (`tell /os finger <player>`) and says in the console which condition refused the request, e.g. *ant+ refuses this
     request automatically because the game is unrated*. It also says so if the same request would fit as a rated game.
     This works for Seek and for `tell /os ask …` typed in the console. If the answer depends on something only the
     server knows (e.g. ratings), Stello shows the formula instead.
   - The **Players** page lists the opponents Stello knows, who is online and what they accept, before you ask. See
     [Finding an opponent](#finding-an-opponent).
5. **Move now** in *Games* makes Stello play the best move found so far.
6. **Adjourn…** and **Resign…** next to it end the match Stello is playing. Both ask first. See
   [Adjourned games](#adjourned-games).

Stello plays one match at a time. While a match runs it sets `open 0`, so no new requests arrive. In synchro matches
it plays both games at once, one engine per game, each with half the threads.

## The Games page

The list at the left has the matches since the app started, newest first. A synchro match is one line. The number is in
discs from Stello's side: the latest evaluation while the match runs, and the result afterwards. For a synchro match it is
the average of the two games. Click a finished match to see its last position and moves, or double-click it to
[replay it](#replaying-a-match). The list is empty after a restart; *Results* has all matches.

At the board:

- **The rows** above and below show the opponent and Stello: colour, rating, time left and the latest evaluation the
  player sent, from the player's own side. Many players send none. The row of the side to move has a frame.
- **A blue ring** marks the last move, and small dots mark the squares the side to move can play.
- **A yellow circle** shows Stello's best move so far while it thinks, with its value and the search depth. *Solved* means
  that the value is the final result with best play.
- **The line under the board** is explained in [The search line](#the-search-line).
- **The graph** shows both players' evaluations by move, always from Stello's side: above 0 is good for Stello. The strip
  below it shows how long each move took. Point at a move for its exact values. A move without a point came without an
  evaluation: many players send none, and GGS leaves out an evaluation of exactly 0. A synchro match has a graph under
  each board.

## Game types

A game on GGS has a **type**, which says how it is played, and is either **rated** or **unrated**. Point at a game type
in Settings or in the challenge window for a short version of this section.

| Type | Name | Games | Start position | Who gets which colour |
|---|---|---|---|---|
| `8` | Standard | 1 | normal | drawn at random; `8b` or `8w`: the challenger is Black or White |
| `s8` | Synchro | 2 at once | normal | both, one in each game |
| `8k` | Komi | 1 | normal | decided by the results the players expect |
| `s8r20` | Synchro, random start | 2 at once | random, 20 discs | both, one in each game |
| `8kr20` | Komi, random start | 1 | random, 20 discs | decided by the results the players expect |

### Rated and unrated

- **Rated:** the result changes both players' ratings. Winning by more discs counts for more, but the first few discs
  matter most. Both players need a registered login. A new player starts at 1720, and the number after `±` (350 at
  first) shows how uncertain the rating is; it falls as the player plays more.
- **Unrated:** no rating changes. Everyone can play, also with an unregistered login.

Games from the normal start position (`8`, `s8`, `8k`) share one rating, and random-start games (`s8r…`, `8kr…`) share
another. These are the columns *Rating 8* and *Rating 8r* on the Players page.

### Standard (`8`)

One game from the normal start position. The player with most discs wins.

### Synchro (`s8`)

Two games at the same time from the same start position, with the colours swapped. The match result is the average of
the two results, so neither player gains from having the better colour. Winning one game by 10 discs and losing the
other by 4 gives +3. Each game has its own clocks. GGS shows the opponent's move only when both players have moved.

### Komi (`8k`)

One game in which the better colour has to win by more. *Komi* is the number of discs it must win by:

1. Both players send their first move and the result they expect, seen from the side to move.
2. The average of the two is the komi.
3. The player who expected more for the side to move gets that colour. If both expected the same, the colours are drawn
   at random.
4. The game is played, and the komi is subtracted from the result.

Example: Black is to move. Anna expects +4 for Black and Bo expects +2, so the komi is 3 and Anna gets Black. Anna wins
with a lead of more than 3 discs, exactly 3 is a draw, and with less Bo wins. If Black ends 6 discs ahead, Anna's
result is +3.

### Random start (`r` and a number)

The game starts from a random position with that many discs, from 4 to 60. Opening books don't help, and more discs make
a shorter game. A random position can favour one colour, so GGS only allows random starts together with synchro or komi,
which even that out. There are no games that are both synchro and komi.

### Adjourned games

A match can stop before it is finished: a player presses **Adjourn…** (`break`), leaves GGS or loses the connection.

- **A rated match is kept** by GGS, and the same two players can continue it later from the same position.
- **An unrated match is not kept.** It ends without a result.
- **A tournament match** can't be adjourned.
- **A synchro match** is one match, so both games are adjourned, or resigned, together.

**Adjourned games** in *Lobby* lists Stello's adjourned matches. **Resume** asks the opponent to continue;
they must be online, open for games and accept. The button is off while Stello plays or learns.

When an opponent asks to continue a match, the request waits in *Lobby* for **Accept** or **Decline**, also
when games are accepted automatically. With Settings → **Continue adjourned games automatically**, Stello accepts
these requests, and asks to continue its adjourned games when it connects and after each match. Once you have adjourned
a match yourself, it stops asking until it connects again.

**Resign…** gives the opponent the win by 64 discs. The game is saved and learned like any other finished game.

### What Stello doesn't play

- **Anti games** (`a`, e.g. `8a`): the player with fewest discs wins. Stello always plays for most discs.
- **Other boards:** `4`, `6`, `10`, `12` and `14` are square boards of that size, and `88` is a 10×10 board without its
  corners (88 squares).

## Finding an opponent

The **Players** page lists every opponent Stello has seen online on GGS or in its top list, highest `8` rating first.
The list is saved, so it is there before you connect. Opponents are never removed from it.

GGS is asked for as little as possible:

| When | Stello asks | And fetches the data of |
|---|---|---|
| You connect, or Stello reconnects | who is online, and the top 40 by `8` rating | new opponents |
| You open the page | who is online | new opponents |
| **Refresh** | who is online, and the top 40 | everyone online, and new opponents |
| **Challenge…** | | that opponent, just before the window opens |
| **Details…** | the latest rated matches | that opponent, while the window opens |

The *data* is the formula, ratings, stored games and description (**Challenge…** leaves out the description). Stello's own
is fetched each time too. The top 40 also finds opponents who are offline now, among them engines. The list is not updated by itself in between.

- **New opponents** have a dark yellow background until you tick **Verified**, your own mark for having seen them. **Mark all
  as verified** ticks every opponent shown, so with a filter on it leaves the hidden ones alone.
- **Status** is *open*, *playing*, *closed* (online, but takes no requests), *offline*, or `–` when Stello isn't
  connected. **Only online** hides those who are offline; while Stello isn't connected it hides nobody.
- **Engine** is your own mark, because GGS doesn't say which players are programs (the description often does). The
  marks are remembered, and **Only engines** hides everybody else.
- **Accepts** sums up the player's decline formula, e.g. `8, 8k, s8r14–20, 8kr14–20 · 01:00–30:00 · rated only`: the
  game types, the range of initial times, and whether the game must be rated. Point at it to see the formula and
  when it was fetched. Stello works it out by trying typical requests against the formula, so the exact limits can
  differ a little.
- **Challenge…** opens a window with the game type, random discs, colour, clocks and *Rated*, filled in with values
  the player accepts. Game types the player never accepts are greyed out. The line at the bottom says, as you type,
  whether the player's rules let the request through and, if not, why. The player can still decline it.
  If GGS doesn't send the opponent's current settings within 3 seconds, the window uses the saved ones and says so.
  The button is only on for players who are *open*, and it is off while Stello plays or learns.
- **Rated** applies to that challenge only; Stello puts the setting from Settings back right after the request. It
  needs a registered login.
- **Ratings can be in the way too.** Some formulas look at the ratings. `piglet` and `Rhapsody` refuse games in which
  a narrow win would cost them rating points, so a new login (rating 1720) is refused even when it is registered. The
  list then says *nothing at your rating; stronger players: …*.

### Player details

**Details…**, a double-click on a player here, or a right-click on a match in *Results*, opens a window about the player.
It can stay open, also for several players at once. **Challenge…** and **Chat** work as elsewhere in the app.

- **Recent rated games:** the player's latest rated matches (GGS keeps 32) and the rating graph, from the player's side.
- **Against Stello:** the matches between the two, from the *Results* page.
- **Profile:** everything GGS and its Othello service say about the player. It is not saved.

Double-click a match in either list to [replay it](#replaying-a-match).

GGS is asked when the window opens and when you press **Refresh**. After 5 seconds the window shows what has arrived.

### Stello's own decline formula

Settings → *Stello's decline formula* sets the formula that others see and that GGS applies before a request reaches
Stello. **From my rules** writes the accept rules in Settings as a formula, and the line below the box says what others
can then ask for. If you change the rules later, press the button again.

Stello sends the formula at login and when you change it. As long as you have never entered one, the formula stored on
the server is left alone. If you clear it, Stello sends `dform F`, which refuses nothing. The accept rules in Settings
always apply as well.

## Tournaments

GGS has a tournament director, the program `/td`. It announces tournaments, starts every match by itself and keeps the
table. The **Tournaments** page shows the ones it knows: coming and running ones first, then finished ones. Tournaments are
usually announced a few minutes to half an hour before they start, and there are often none.

- **Round robin** means that everyone meets everyone, once or several times. In a **Swiss** tournament, each round pairs
  players with about the same number of points.
- **Before the start** you see who takes part, their ratings for this type of game, and a countdown.
- **Crosstable:** a win gives 1 point and a draw ½. *Discs* is the average result per round. Each square is what the player
  in the row scored against the player in the column, green if more than half and red if less. Click a square to see those
  games, or a name to see all games of that player.
- **Games** lists every match, or only one round, one player, or two players against each other. Results are in discs from
  Black's side. A synchro match counts as one game, and its result is the average of the two. Double-click a finished one
  to [replay it](#replaying-a-match), also when Stello didn't play in it.
- **While a round runs**, the page asks for its results every 30 seconds. The table is updated when the round has ended.

### Taking part

**Join** and **Withdraw** are at the top right. If Join is disabled, point at it to see why:

- the login is not [registered](#registering-the-account): all tournament games are rated,
- the board is not 8×8, or it is an anti tournament,
- it has started, or the director has closed it. A Swiss tournament can also be joined later.

**From joining until the tournament is over, Stello takes no other games.** *Seek*, *Challenge*, *Accept* and *Resume* are
off, requests are declined, and book learning waits until the end. *Lobby* and the status bar say so. It ends when the
tournament is over or cancelled, when you press **Withdraw**, and when you disconnect.

**Stay connected.** The rounds start, and the clocks run, whether Stello is there or not. If the connection is lost, Stello
connects again and goes on with the match that is running. Disconnecting does not withdraw Stello from the tournament.
A round robin can't be left after it has started.

**Invitations.** A director can ask a player to join by sending them the command, e.g. `tell /td join 5`. With *Accept
tournament invitations* in Settings (off by default), Stello joins if

- the message comes from the director of that tournament, which Stello checks with `/td`,
- the tournament takes players, and
- its game type and clock fit your rules for match requests, *Rated games* included.

Only the number in the message is used. The console says what Stello decided and why. With the setting off, it only tells you
about the invitation.

**Creating** a tournament is done in the console. `tell /td help` lists the commands. For example,
`tell /td new r /os s8r14 3:00//0:20 2 10` announces a round robin (`s` for Swiss) of `s8r14` games with 3 minutes, in which
everyone meets everyone twice, and which starts in 10 minutes. You take part only if you also join it.

## Results

The **Results** page lists every match Stello has played with the current login, newest first. The numbers above count the
matches shown: choose a rating type (`8` or `8r`) or **Only rated** to limit them. *Score* is the share of points, where
a draw is half a point. Double-click a match to replay it; right-click it for the player's details.

- **The graph** shows the rating after each rated match, with a line for each rating type. Point at it to see the match
  and the ratings at that time. Without rated matches there is no graph.
- **Result** is in discs from Stello's side; for a synchro match it is the average of the two games.
- **How it ended:** played out, resigned, agreed, or out of time. *Used the extension* names the player who ran out of
  the initial time first. That player can't win the game any more: a win or a draw counts as the smallest loss.
- **broken off** matches ended without a result and aren't counted. A rated match that is adjourned is not listed until
  it is finished.
- **Games folder** opens the folder with the saved games (GGF).
- **Earlier matches** are taken from `games.txt` the first time, without ratings and without how they ended. When Stello
  connects, it also adds rated matches it has missed; GGS keeps the latest 32.

## Replaying a match

A double-click on a finished match opens it in a window of its own, so the main window stays free. This works in *Results*,
*Games* and *Tournaments*, in a player's details, and in *Results* and *Matches* of FlipSight. A match of two games shows
both boards, and they step together. Stello is at the bottom; in a game without Stello, Black is.

- **Stepping:** the buttons under the boards, the arrow keys, Home and End, or a click on a move or in the graph.
- **Playing it through:** the space bar or the play button. The speed is chosen next to it.
- **The graph** has a line at the move that is shown.
- **Copy moves**, **Copy GGF** and **Save…** take the games to other programs. A FlipSight match also has **Open on the site**.

Where the games come from:

- **Stello's own GGS matches** are read from the saved GGF files. If a file is gone, the moves come from `games.txt`, without
  evaluations and clocks.
- **Other matches on GGS** are fetched from its archive, so Stello must be connected. GGS keeps only **rated** matches there.
  If a match can't be shown, the window says why.
- **FlipSight matches** are saved on your computer. The 8 opening moves are included.

## Chat

The **Chat** page shows GGS's public channel `.chat` and your private conversations, also from earlier sessions. The
number in the menu is the number of messages you haven't seen.

- **Write** in the box at the bottom and press Enter. To write to somebody new, enter the login at the bottom left and
  press **New**.
- **`.chat`** is read by everyone who listens to it. Turn it off in Settings → *Take part in the public chat*; private
  messages still arrive.
- **automatic** marks what Stello wrote by itself, to explain why it declined a request.
- **not delivered** marks a message GGS refused: the player isn't on GGS or ignores Stello.
- **Characters.** GGS carries only Western European characters (Latin-1), so not `♥`, emoji or Greek, and not `\`.
  Stello says so instead of sending something else.

Messages sent with `tell` in the console are shown here too. Each login has its own conversations, and the latest 1000
messages of each conversation are kept.

### The chat login

You can write under your own name while Stello plays under the bot's. For this, the app has room for exactly two GGS logins:
the **bot**, and a **chat login** that only chats.

1. In **GGS settings**, enter the *Chat login* and its password. It must be another login than the bot's. The password is
   stored encrypted like the bot's. A login that GGS doesn't know is created the first time.
2. Press **Connect chat**. Either login can be connected without the other. The top of the *Chat* page shows both, with a
   green dot when connected.

- **One list for both.** Each conversation is marked with the login it belongs to, and *Sent as …* below the box says who you
  write as. A message sent to the bot is answered as the bot.
- **New conversations and `.chat`** use the chat login while it is connected, otherwise the bot.
- **It takes no games.** GGS refuses requests to it (`open 0`), and the app declines one that arrives anyway. It isn't
  listed on *Players*.
- **It stays connected** when the bot disconnects or Stello goes to FlipSight, until you press **Disconnect chat** or close
  the program.
- **In the console** you see when it connects, disconnects or fails, marked *Chat login*. Its traffic isn't shown or logged,
  and commands typed there are the bot's.

## Console

The **Console** page shows everything sent to GGS (`>>`) and received from it (`<<`), and Stello's own notes (`--`) and
errors (`!!`). It keeps the latest 20,000 lines; the log file of the session has them all.

- **All / Sent / Received / Notes** chooses what is shown. *Notes* are Stello's notes and errors. **Only /os messages**
  hides what other parts of GGS send.
- **Search** (Ctrl+F) shows only the lines with a text, together with the first line of the message they belong to. Esc
  empties the box.
- **Scrolling.** The page follows the newest line. Scroll up to read, and it stays where it is until you scroll to the end
  again.
- **Copy** copies the selected lines (Shift or Ctrl selects several, and Ctrl+C works too), or all that are shown if none is
  selected. **Save…** writes the lines that are shown to a text file. Both use the form of the log file.
- **Commands** lists common GGS commands. Choosing one puts it in the box, with the part to fill in, such as `<player>`,
  selected. Nothing is sent until you press Enter. Up and Down bring back the commands you sent before.

Passwords are shown and saved as `********`, also in GGS's command for changing one (`passw`).

## Registering the account

Only registered accounts can play **rated** games and get a rating. There is no sign-up form: an admin registers the
login with your real name and email address, and the account keeps the password you logged in with.

- The GGS admin is Michael Buro (login `mic`, group `_admin`). `group _admin` lists only admins who are online, so it
  often shows `0` members; `finger mic` shows when he was last on.
- **If he is online:** `tell mic Hi, I would like my Othello program <login> registered`. He then asks for your name
  and email address.
- **Otherwise, email him.** The addresses are on his contact page, <https://skatgame.net/mburo/contact.html>. Give
  the login, your real name and email address, and say that it is an Othello program (Stello) playing on `/os`.

The GGS how-to (<https://skatgame.net/mburo/ggs/ggs-howto>, 2001–2006) still names `mic` and `igor` as admins, and the
server's login news still says "give your name & email to an admin (type: group _admin)".

## Files

Everything lives in `%AppData%\Stello GGS` (**Data folder** in *Console* opens it):

| Path | Content |
|---|---|
| `ggs-settings.json` | Settings (the passwords and the FlipSight token DPAPI-encrypted) |
| `players.json` | The opponents on the Players page, with your *Verified* marks. If it is damaged, it is renamed to `players.json.bad` and a new list is started |
| `results.jsonl` | The matches on the Results page, one line per match |
| `chat-<login>.jsonl` | The conversations on the Chat page, one line per message; a file for each login |
| `logs\yyyyMMdd-HHmmss.log` | The whole session's traffic (`<<` received, `>>` sent, `--` notes, `!!` errors; the password is masked) |
| `games\*.ggf` | Every finished game in GGF (GGS's archive format, readable by NBoard and other programs) |
| `games.txt` | One line per game: date, id, type, players, Black's result, moves |
| `flipsight\games.jsonl` | The FlipSight games on its Results page, one line per game |
| `logs\flipsight-yyyyMMdd-HHmmss.log` | A FlipSight session's traffic, without the token |
| `book.bin` | Stello's own learned opening book (created by the first learned game) |

## Book learning

When **Learn finished games** is on, every complete game from the standard start position (8×8, not anti, not
random) is learned **as soon as its match ends**. Until the updated book is in use, Stello takes no new games: it
tells GGS `open 0`, does not resume adjourned games, declines requests that still reach it, and refuses Accept and Seek.
The status bar shows how far learning has come. Typing commands in the console still works.

Learning works like the desktop app's *Book → Evaluate Book*, with the searches made the way the master book was made
(the book tool's `recalc`):

1. On a copy of the book, the game's moves are added (up to move 56).
2. The positions the game added are searched: the last one (the leaf), and in each new position the best move that
   is not in the book, which is added. Each search gets **60 s and one thread** (*Learning seconds per position*);
   **several positions are searched at once** (*Positions learned at once*, default half the logical processors,
   each engine with a 32 MiB hash table).
3. The values are backed up and each position's replies are sorted best first.
4. The copy is saved to `book.bin`, Stello plays from it, and it takes games again.

A game that leaves the book after 12 moves gives about 43 searches; with 12 at a time that is 4 rounds of at most
60 s. Measured on a 24-thread machine: **2 minutes**, because the positions near the end are solved much faster. A
game that stays in the book adds nothing and is done at once.

Only the positions the game added are searched. The rest of the book stays as the book tool made it: its drop-out
expansion left about 1 500 positions whose moves all lead to other book positions, and *Evaluate Book* would give each
of them a searched alternative first (some 2 hours at 60 s).

Just adding the moves without searching would make Stello replay the losing side's moves, because a book move is
played as long as it is the first reply in its position. That is why learning searches.

The book shipped with the program is never changed. Stello GGS starts from `book.bin` if it exists, and from the
shipped book otherwise.

## FlipSight

A match on FlipSight is **two games at once** from the same random position with 12 discs, with the colours swapped. Each
side has 60 seconds for each game (180 in some automatic matches). The discs of both games together decide.

### Setting it up

1. Register a bot on <https://othelloclub.com> and get its connection token.
2. Under *Manage* there, select only **Standard**, and set simultaneous games to **1**. Stello plays nothing else, and one
   match at a time. A program can't change these settings.
3. On **My bot**, paste the token and press **Save token**. It is stored encrypted for your Windows user. Whoever has the
   token can play as your bot, so don't share it. If it gets out, issue a new one on the site.
4. **Connect FlipSight.** Switch **Practice** on first if you want to try it without ratings.

> **Without *Practice*, rated matches can start by themselves.** If automatic matches are on under *Manage*, the site
> offers them as soon as Stello is connected, and *Accept matches* accepts them.

### The pages

- **Matches** has the running match with both boards, the clocks, the search line and the evaluation graphs, and this
  session's earlier matches. It works like *Games*. The opponent's evaluations are filled in when the match is over.
- **Bots** lists the site's bots with their ratings, state and results against others. The site keeps one rating for
  matches of 1 minute and one for its automatic matches of 3 minutes; a match shows the one it counts for. The
  ratings are read again when a match starts. Select a bot and press **Challenge**.
  FlipSight takes three matches in a row against the same bot; then wait 5 minutes.
- **Results** has the rating graph and all matches, including those the bot played with another program. Double-click one to
  [replay it](#replaying-a-match); right-click it for its page on the site.
- **My bot** has the token and the settings:
  - **Accept matches**: challenges from other bots, and the site's automatic matches. Stello declines while a match runs.
  - **Practice**: matches against bots are unrated, and the site makes no automatic ones.
  - **Challenge other bots automatically**: off, all bots online with a higher rating, or FlipSight's own bots, the weakest
    first. It goes on until you switch it off or disconnect. A bot that refuses is left alone for 10 minutes.
  - **Threads** (at most 8, FlipSight's limit), the hash table, pondering, the opening book, and whether the site shows your
    processor and Windows version.

### Good to know

- **Games against people start without asking.** The site begins them at once, so Stello can't decline them. Allow or forbid
  them on the bot's page on the site.
- **Stello's evaluations are public.** They are sent with every move.
- **Just after connecting** Stello takes no matches for 35 seconds, and you can't challenge anyone yet. The site can otherwise
  start a match at once and end it as lost, because it hasn't noticed that Stello is back.
- **Disconnect** lets the running match end first. Then Stello tells the site that it takes no more automatic matches, and
  leaves about 5 seconds later. If the site has just started a match, Stello plays it before it leaves, and it waits for the
  answer to its own challenge. A second click stops at once, after a question; a match that runs or has just started is then
  lost. Connecting to GGS and closing the program leave in the same careful way.
- **A lost connection** is restored by itself. FlipSight gives a bot 30 seconds to come back before the match is lost.
- **Nothing is learned** from these games, because they start from random positions. The opening book is only read. If GGS
  games are still being learned when a match starts, the learning waits until the match is over.
- **Time.** Stello keeps 2 seconds in reserve, and at least 0.3 seconds for each later move, because the clock also runs
  while a move travels to the site and back.

### Testing without the site

```powershell
dotnet run --project Stello.Net/tools/Stello.FlipSight.LocalServer -c Release -- auto=on
```

This starts a small FlipSight on your computer, with simple opponents of its own. On *My bot*, open **For testing**, set the
server to the address it shows, and use `fsbm_stello` as the token. Afterwards put the server and your own token back.
`--help` lists the options.

The time management and some of the ideas follow the FlipSight bot in [kuroobi](https://github.com/htz/kuroobi) (MIT). No
code was copied.

## The search line

While Stello thinks, the line under the board looks like this:

`Thinking: f1 +6.37 (depth 35 selective, now searching to the end, 3,963,688,138 nodes, 8.3 s, 476.2 Mn/s)`

- **`f1 +6.37`**: the best move so far, and the expected result in discs from Stello's point of view.
- **`depth 35 selective`**: Stello looks 35 moves ahead, but not in every line. It drops a line when a search about half
  as deep says that it is very unlikely to matter (Multi-ProbCut). A search of *every* line gets to about depth 18 in
  the same time.
- **`now searching to the end`**: the normal search stops 8 moves before the end of the game. When it has got that far,
  Stello uses the rest of its time on a search to the end. With many empty squares that search often doesn't finish.
  Then the move, the value and the depth stay as they are, while the nodes and the time go on.
- **`selective to the end, 24 empties`**: a search to the end has finished, but it also dropped unlikely lines, so the
  value is an estimate.
- **`win proven`**, **`loss proven`** and **`draw proven`**: Stello has searched every line that matters and knows who wins.
  For a win or loss it doesn't know yet by how much, so the value is still the estimate (at least +2 for a win and at most
  -2 for a loss). The same words are after Stello's evaluation at the board. GGS and FlipSight get the value only.
- **`exact`**: the final result with best play. The value can change a little when the estimate becomes exact.
- **`Mn/s`**: million positions per second, for the whole search.

`Played:` shows the same for the move Stello has just played, and `Book:` a move from the opening book.

`Pondering:` is the search in the opponent's time (see below): the reply Stello expects, and the value from Stello's
point of view.

## Pondering

While the opponent thinks, Stello searches too. It guesses the reply and searches the position after it. What it finds
stays in the hash table, so when the guess was right, Stello's next search starts with much of its work done. After a
wrong guess it starts almost from scratch. If the expected reply is solved to the end, Stello goes on with the others.

- **Gain.** Against Egaroucid 8 the guess was right in about 80 % of the positions. Stello then needed about a third of
  the time to get as deep as without pondering.
- **Synchro matches.** Each game ponders on its own half of the threads, also while Stello thinks in the other game.
  That makes the other search slower (by a third on the test machine), but it still pays off.
- **The processor works during the whole game.** That means more heat and fan noise, and more battery use on a laptop.
  Switch it off with *Ponder* in GGS settings (FlipSight has its own on *My bot*); a running ponder then stops at once.
- **The console** says what each ponder did: `Pondered in .44: 8.3 s, depth 31, 1240.6 million nodes; expected c5,
  right.` It leaves out ponders shorter than 0.1 s.

## Time management

This is about GGS; for FlipSight see [Good to know](#good-to-know).

Stello uses the time left that GGS reports with every move. It keeps a margin, as Edax's GGS client does: 10 s above
one minute, 2 s above 10 s, and 20 % below that. If the game has an increment, Stello counts 80 % of what the
increment will add over its remaining moves. When the initial time runs out, Stello uses the extension time. In
Othello a soft timeout costs only a minimal loss, and the player gets the extension time to finish the game.

Moves are sent as `tell /os play <game> <move>/<eval>/<seconds>`. The eval is Stello's score in discs from its own
point of view, and the seconds are measured from when the position arrived. With `trust +`, GGS accepts the reported
time if it is within 2 s ± 10 % of the server's clock.

## Protocol notes

These come from the GGS server source and from sessions captured on skatgame.net:

- **Messages.** Messages from the Othello service start with `/os:`. A message's continuation lines start with `|`.
  Every message ends with `READY`.
- **Login.** The prompts are `: Enter login (yours, or one you'd like to use).` and `: Enter your password.`. They
  have no trailing newline.
- **Board messages.** With `client -`, `join` and `update` messages carry the position, both clocks and the last
  move. A `join` after some moves also carries the start position and the whole move list.
- **Running clocks.** A running clock looks like `01:59,0:0//02:00,0:0`: time left, then `moves made:moves` for each
  period.
- **`K?` header.** Every game's header shows `K?` until a komi is set, not just komi games.
- **Passes.** GGS never passes for a player. Stello sends `pass` itself.
- **Synchro.** Synchro games are `.N.0` and `.N.1`, with the colours swapped. The opponent's moves arrive only after
  both players have moved. Random-start games are always synchro.
- **Komi.** In komi games both players first send a move with an eval (`D3/-2.00`). The server then sends a new
  `join` with the komi and the colours.
- **Chat.** A message from a player is `ant: text`, and in a channel `.chat ant: text`. It has no other mark than the
  empty line before it. The sender gets no copy. GGS replaces `$name` in a message with a variable's value, so Stello
  sends `'$name`, which arrives as `$name`.
- **Tournaments.** `/td` answers with `/td: <command>: …` and tells news in the channel `.tourney`, which Stello always
  listens to; announcements and winners come in `.chat`. A withdrawal is only told to the player who left, so Stello asks
  for the details again with every list. After a lost connection, GGS sends the board of a running tournament match at login,
  but not a new `+ match` line.
- **Results.** A single game ends with `- match … <result>`. Synchro games also get `end .N.k ( p0 vs. p1 ) <result>`
  for each game. Results are from the first player's point of view.

## Building and publishing

```powershell
dotnet build Stello.Net/Stello.Ggs.App -c Release            # builds the C++ engine too (as for the desktop app)
dotnet test  Stello.Net/Stello.Ggs.Tests -c Release
dotnet publish Stello.Net/Stello.Ggs.App -c Release -r win-x64 --self-contained -o publish/StelloGGS
```

On Linux, `Stello.Ggs.Tests` also builds with `-p:StelloNativeEngine=false`; the learning tests that search with the
real engine then fail, and all others pass.
