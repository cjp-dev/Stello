# 10 – Opening book

[Back to the index](README.md)

## In short

In the opening, even a deep search sees little difference between the moves, and the same positions come up in game after game. So Stello plays its first moves from an **opening book**: the known positions, each with its **book moves** and a value for each move. A position is stored **once**, whatever order of moves led to it and whichever of Black's four (mirror-image) first moves started the game: positions are stored in a **canonical form**, the smallest of the four mirror images. Each value also records **how it was found** (its origin and search effort), so the values can be improved later.

The master book lives in git as a **text file**, one line per position; the apps use a compact **binary file** built from it by the book tool ([chapter 12](12-book-tool.md)). The book is the one the C++ program learned over many games; its file is only read once, to import it. The computer asks the book until it has missed three times in a row.

## Data structures

### `BookEntry`

| `BookEntry` | One book move (internal class) |
| `BookDeviation` | `(Square Move, short Value, BookOrigin Origin, BookEffort Effort)`: at most one unbooked best move per incomplete position (`Format v3`) |

| Member | Type | Contents |
|---|---|---|
| `Move` | `Move` | The move in the position's canonical frame; `Move.Pass` for a pass |
| `Value` | `short` | The value of the move for the player who makes it (chapter 11) |
| `Origin` | `BookOrigin` | Where the value comes from (below) |
| `Effort` | `BookEffort` | How hard it was searched for (below) |
| `IsSearched` | `bool` | The origin is a search: `Heuristic`, `WinLossDraw` or `Exact` (`BookEntry.IsSearchOrigin`) |

| `BookOrigin` | Meaning |
|---|---|
| `Unknown` | Not searched: a move from an added game (±32 665), or an imported value that cannot be trusted |
| `Heuristic` | A midgame search of the position after the move |
| `WinLossDraw` | A search that solved the position for win, loss or draw |
| `Exact` | A search that solved the position exactly, or a finished game |
| `BackedUp` | Minus the value of the position after the move, which is itself in the book |

`BookEffort(Kind, Amount, DepthReached, EngineVersion)` records the search limit (`Time` in milliseconds, `Depth` in plies, `Solve`, or `None` if unknown), the depth the search reached (plies, or empty squares when the endgame was solved), and the engine version. `OpeningBook.EngineVersion` is raised by hand when a change to the evaluation or the search changes the values it finds, so old values can be told apart and searched again (`recalc`, chapter 12). In Stello 7.0 it is **7**: the search and solver of chapters 05–08 with the `P5.1` linear `stello16 + 2D mobility` evaluation of chapter 04. In Stello 7.0, the master book uses **Format `v3`** (`BookDeviation` records) and was trimmed (`6,000 -> 4,431`), recalculated (`60 s` per leaf, `v7`), expanded via `calclib`, `exit-repair`, and DOE `expand` (`10,000` positions), and linked with `fill --verify-beats --bridges` (`10` verified offline bridges) to **`10,010` canonical positions** (`16,944` moves, all `6,626` leaves searched at `60 s`, `EngineVersion` 7: `6,602` `Heuristic`, `19` `WinLossDraw`, `5` `Exact`, `10,318` `BackedUp`, **`9,984 / 9,984` deviations**, `0` unlinked known links, `0` unsupported proofs).

### `OpeningBook`

| Member | Contents |
|---|---|
| `_positions` | `Dictionary<BookKey, List<BookEntry>>`: from a canonical position to its book moves, in book order |
| `_deviations` | `Dictionary<BookKey, BookDeviation>`: optional best unbooked move per incomplete position (`Format v3`) |
| `BookKey` | `(ulong Black, ulong White, Player ToMove)` of the canonical form |
| `RootBoard` | The position after d3, where every line starts |
| `NodeCount`, `PositionCount`, `DeviationCount` | Counts of book moves, positions with book moves, and stored deviations |
| `TryGetDeviation`, `SetDeviation`, `ClearDeviation`, `InvalidateDeviationIfBooked`, `AddReply`, `HasCurrentDeviation` | Deviation management helpers used by learning and `Stello.BookTool` |
| `Symmetry` | `Identity`, `MainDiagonal`, `AntiDiagonal`, `HalfTurn` |

`BookMove(Square, Value)` is what `TryGetMove` returns (`TryGetMove` deliberately ignores stored deviations and only plays booked moves). Only positions with at least one book move are stored, and every book move is legal: the files are checked when they are read, and games are checked when they are added.

### The text file (the master book)

The master book is [Stello.Net/Book/opening-book.txt](../Stello.Net/Book/opening-book.txt) (`BookTextFormat`, Format 3; Format 2 remains backward-compatibly readable). It starts like this:

```text
# Stello opening book, format 3
# 10010 positions, 16944 moves, 9984 deviations
# <line> <move>:<value>:<origin>[:<limit>:d<depth reached>:v<engine version>] ... [~<dev>:<value>:<origin>[:<limit>:d<depth reached>:v<engine version>]]
# origin: U unknown, H heuristic, W win/loss/draw, X exact, B backed up; ~ best unbooked move (deviation); limit: time per move (s, ms), depth (ply), solve, - unknown
d3 c5:181:B c3:0:B e3:-543:B
d3c3 c4:0:B e6:-762:B f5:-787:B ~b3:-1225:H:60s:d41:v7
d3c5 f6:-181:B e6:-181:B d6:-250:B c6:-468:B b6:-1125:B
d3e3 f4:543:B ~f3:-112:H:60s:d42:v7
d3c3c4 c5:0:B e3:0:B
```

- The first line identifies the format; other lines starting with `#` are comments.
- Each other line is one position. It starts with the **key**: the moves from the start that reach it, without spaces and beginning with d3 (`--` is a pass). Of the lines of book moves that reach the position, the shortest is used, and of those the alphabetically first.
- Then follow the book moves in book order, in the frame of the key line, as `move:value:origin`. A searched value adds the effort, e.g. `~b3:-1225:H:60s:d41:v7` (heuristic, −12.25 discs; 60 s per move, depth 41 reached, engine version 7). An optional trailing `~<dev>:...` token stores at most one deviation per position (searched origin `H`/`W`/`X` only, never a pass or an already-booked move). Every leaf and deviation in Stello 7.0's master book carries an explicit `60s:v7` effort.
- The lines are sorted by length, then alphabetically, and written with `\n` and invariant culture, so a change to the book only changes the lines of the positions that changed.
- Reading checks that every line is a legal game from the start, every book move is legal, no position or move is given twice, deviations are valid and legal (and rejected in Format 2 files), and every position can be reached from d3 by book moves. Errors give an `InvalidDataException` with the line number.

### The binary file (for the apps)

The apps use [Stello.Net/Book/opening-book.bin](../Stello.Net/Book/opening-book.bin) (`BookBinaryFormat`, `STBK` v3; v2 still read for backward compatibility), built from the text file by the book tool. It is linked into the WPF app and `Stello.Ggs.App` as `Data/OPENING` and copied to the web app as `wwwroot/data/OPENING.bin`; user books (`%AppData%\Stello\OPENING`, the browser's local storage) are saved in this format too. Little-endian:

| Part | Contents |
|---|---|
| Header | `"STBK"`, byte version (`3`), `int32` positions, `int32` moves, `int32` deviations |
| Position | byte `rawCount` (bit 7 `0x80` = `HasDeviationFlag`, bits `0–6` = move count), optional deviation record if bit 7 is set (`byte square 0–63`, `int16 value`, `byte origin`, `byte effort kind`, `7-bit encoded amount`, `byte depth reached`, `byte engine version`), then each move |
| Move | byte square (0–63, 64 = pass), `int16` value, byte origin; for a searched origin also byte effort kind, 7-bit encoded amount, byte depth reached, byte engine version; then a 7-bit encoded reference to the position after the move |
| Reference | 0 = not in the book, 1 = the position follows here, $n + 2$ = position number $n$ (numbered in the order they are written), reached by another move order |

The positions are written depth first from the position after d3, in book order. A position's bitboards are not stored: they are found by playing the moves, and the squares are written in the frame of the board as it is reached. Including `9,984` deviations, `opening-book.bin` is **`234,645` bytes** (`~13.8` bytes/move; **`88,793` B gzip-9 / `74,338` B brotli-11**). Reading checks the moves, deviations, references and counts.

### The C++ file (import only)

The C++ program's file `OPENING` (`Put_book`/`savebook` in [Book.cpp](../Stello%20C++/BRAIN/Book.cpp)) is a tree of the lines after d3 (`LegacyBookFormat`):

![The file layout: an int32 header, then the root chain, a 16-bit count followed by the nodes, each with a 16-bit move, value and flag and then its own reply chain. Below, the first 38 bytes of the C++ master book with their meaning.](images/book-file-layout.svg)

- The header is the value of the C++ allocation counter when the book was saved (23 530 for the master file, which has 23 389 nodes); it is ignored.
- Moves are legacy square numbers ([chapter 02](02-board-and-squares.md#legacy-square-numbers)), 0 for a pass. The flags are `CALCULATED`, `EXACT` and `INEXACT`.
- `Load` recognises the file because it does not start with `STBK` or `# Stello opening book`. It checks every chain (count 0–64, at most 64 levels, no truncation).

The import walks the tree depth first, in file order, and adds each legal move to the position it is played in:

| C++ node | Origin |
|---|---|
| Has replies, or leads to a position that another line continues from | `BackedUp` |
| `CALCULATED` and `EXACT` | `Exact` |
| `CALCULATED` and `INEXACT` | `WinLossDraw` |
| `CALCULATED` | `Heuristic` (effort unknown) |
| Not `CALCULATED` (a move from an added game, ±32 665) | `Unknown` |
| The first node of a chain with value 0, not `EXACT` | `Unknown`: C++ `savebook` wrote 0 instead of 32 600 here, so the 0 cannot be trusted |

Most `INEXACT` nodes hold evaluation-sized values (for example −56), so they are not proven results. When `recalc` cannot solve such a position it replaces the value; it keeps a `WinLossDraw` value only beyond ±32 600, a proven win or loss (chapter 12). In Stello 7.0's master book every legacy `INEXACT`, shallow leaf, and inherited-depth edge has been pruned, repaired, or recalculated: all **`19` `WinLossDraw` and `5` `Exact`** entries carry verified `60s:v7` direct proofs (`0` unsupported proofs).

- Moves that are not legal could never be played and are left out.
- When two lines reach the same position, their moves are joined: the moves of the first line come first, in their order, and moves only the later line has are added at the end. For a move in both, the value with the better origin is kept (`Exact` > `WinLossDraw` > `BackedUp` > `Heuristic` > `Unknown`).

## Algorithm

### Canonical form

Black's four first moves d3, c4, f5 and e6 are equivalent: each can be turned into d3 by a mirror or a turn of the board that keeps the start position.

![Four boards: Black opens with d3, c4, f5 or e6, and the book replies c5, e3, d6 or f4. c4 is mapped to d3 by the main diagonal, f5 by the anti-diagonal and e6 by a half turn; every reply has the value −87.](images/book-symmetries.svg)

| Symmetry | Square (column, row) goes to | Maps to d3 |
|---|---|---|
| `Identity` | (column, row) | d3 |
| `MainDiagonal` (mirror in a1–h8) | (row, column) | c4 |
| `AntiDiagonal` (mirror in h1–a8) | (7 − row, 7 − column) | f5 |
| `HalfTurn` (turn by 180°) | (7 − column, 7 − row) | e6 |

`Canonical(board, player)` applies the four symmetries and takes the board with the smallest `(Black, White)` bitboards (the first symmetry on a tie). The book stores the position under that board, and its moves in that frame. Each symmetry is its own inverse, so the same symmetry maps a book move back to the real board. The other four symmetries of a square board are not used: they turn the start position into a different one.

Because the key is the position itself, the book handles **transpositions**: every order of moves that reaches a position, in any of the four frames, finds the same entry.

### Looking up a move: `TryGetMove`

```mermaid
flowchart TD
    Start["TryGetMove(board, player, random)"] --> Initial{"Start position,<br/>Black to move?"}
    Initial -- "yes" --> Random["Pick d3, c4, f5 or e6 at random<br/>(value 0)"]
    Initial -- "no" --> Canon["Canonical form of the board<br/>and its symmetry"]
    Canon --> Look{"In the book?"}
    Look -- "no" --> None["Not in the book"]
    Look -- "yes" --> First["First book move that is not a pass,<br/>mapped back by the symmetry"]
    First --> Found["Return it with its value"]
```

The **first** book move is played, as in C++. Book learning sorts every list of moves best first (chapter 11), so the first move is the book's best move. A position where the player must pass has only a pass in the book; the app plays passes itself and does not ask the book.

### When to ask the book: `BookTracker`

`BookTracker` counts the misses in a row (C++ `libon`/`tryagain`):

```mermaid
stateDiagram-v2
    [*] --> Asking
    Asking: Ask the book (misses < 3)
    Stopped: Do not ask (misses = 3)
    Asking --> Asking: hit (misses = 0)
    Asking --> Asking: miss (misses + 1 < 3)
    Asking --> Stopped: third miss in a row
    Stopped --> Asking: Reset (new game, Open, Back, after learning)
```

After a miss the game may still transpose back into the book, so the book is asked a few more times before it is given up.

### Choosing the computer's move: `ComputerPlayer`

`ComputerPlayer` queries the book first when enabled, and launches tree search when the book has no move or book usage is disabled:

```mermaid
flowchart TD
    C["ChooseMove(board, player, limits, ...)"] --> Enabled{"limits.UseOpeningBook<br/>enabled?"}
    Enabled -- "no" --> Search["SearchEngine.Search"]
    Enabled -- "yes" --> Has{"A book, a legal move,<br/>and the tracker says ask?"}
    Has -- "yes" --> Try["book.TryGetMove"]
    Try --> Rec["tracker.Record(found)"]
    Rec --> Found{"Found?"}
    Found -- "yes" --> Book["Return the book move<br/>(ScoreKind.Book, the book value)"]
    Found -- "no" --> Search
    Has -- "no" --> Search
```

The checkbox **Stello Opening Book (10,010 canonical positions)** in the settings dialog (chapter 15; both web and desktop apps) controls `limits.UseOpeningBook`. When unchecked, the book lookup is completely bypassed. A book move returns at once, with 0 nodes and no time used.

### Loading and saving

- `Load(stream)` reads the binary format, the text format or the C++ file, by looking at the first bytes. A damaged file gives an `InvalidDataException`.
- `Save(stream)` always writes the binary format. An old user book in the C++ format is read as before and saved in the new format the next time it is saved (after book learning or Add Game to Book). The app never overwrites the shipped book (chapters 12 and 14).
- `CreateEmpty` gives an empty book, used when no book file can be loaded, so that learning still works.

## Worked examples

### The master book

`Stello.BookTool stats` on the master book (the rows on engine versions and depths are counted from the efforts in the text file):

| Property | Value |
|---|---|
| Positions / book moves | **10,010 / 16,944** |
| Leaf moves (the position after them is not in the book) | **6,626** |
| Deviations | **9,984 / 9,984 incomplete positions (`0` missing, `0` stale, `0` beating)** |
| White's replies to d3 | **c5 (+181), c3 (0), e3 (−543)**, in 1/100 disc |
| Longest line | 31 plies |
| Origins | **10,318 backed up, 6,602 heuristic, 19 win/loss/draw, 5 exact (`0` unsupported proofs)** |
| Search effort & engine version | Every one of the **6,626** leaves and **9,984** deviations searched for `60 s` per move with engine version **7** |
| Pass moves | 0 |
| Files | text **`727,249` B**, binary **`234,645` B** (`88,793` B gzip-9 / `74,338` B brotli-11) |

Counting d3 as ply 1 and each position at its shortest line, the Stello 7.0 book has **`2,312`** positions at plies 1–10, **`6,273`** at plies 11–16 (peaking at **`1,213`** at ply 13, `1,115` at ply 12, `1,113` at ply 14), and **`1,425`** at plies 17–30, with `0` unlinked known links and **`3,774`** preferred-leaf exits.

In Stello 7.0, the book underwent a provenance-verified Format `v3` rebuild pipeline (chapter 12 & [evolution 16](stello-evolution/16-stello-7-0-speed-search-eval-ggs-book-and-matches.md)): `trim` (`6,000 -> 4,431`), `60 s` `recalc` (`v7`), `calclib` (`5,090` probes, `+678` moves), `exit-repair`, DOE `expand` (`10,000` positions), and `fill --verify-beats --bridges` (`10` verified offline bridges → **`10,010` positions / `16,944` moves / `9,984` deviations**). Earlier recalculations are described in [evolution 07](stello-evolution/07-phase-4-the-release.md), [evolution 08](stello-evolution/08-phase-5-the-search.md), [evolution 14](stello-evolution/14-stello-5-0-speed-threads-search-and-book.md), [evolution 15](stello-evolution/15-stello-6-0-bugs-speed-threads-search-eval-and-book.md), and the [Stello 1 documentation](stello-1/10-opening-book.md).

### The same reply for all four first moves

After each of Black's first moves the book gives the mirrored reply with the same value **+181** (+1.81 discs for White):

| Black's first move | Symmetry to d3 | Book reply | Value |
|---|---|---|---|
| d3 | `Identity` | c5 | +181 |
| c4 | `MainDiagonal` | e3 | +181 |
| f5 | `AntiDiagonal` | d6 | +181 |
| e6 | `HalfTurn` | f4 | +181 |

### A game from the book

Playing only book moves for both sides from the start (random first move with `new Random(0)`) follows a **22-ply** main line:

```text
f5 d6 c3 d3 c4 f4 c5 b3 c2 e6 c6 b4 b5 d2 e3 a6 c1 b6 f3 f6 f7 e2
```

After `f5 d6` (`d3 c5` canonical, `+1.81` for White), Black plays `c3` (`d3c5f6` canonical, `−1.81` for Black — tied with `e6` at `−181` in `d3c5`, listed first as `f6`), continuing 19 plies deeper until leaving the book after White's `e2`.

## Design notes

- **Positions instead of a tree.** The C++ book was a tree of lines, so a position reached by two lines was stored twice, possibly with different moves and values, and minimax needed ten rounds to carry values between the copies. Now each position is stored once, and back-up is exact in one pass (chapter 11).
- **One canonical form instead of four lookups.** C++ transformed the game's moves (`convop`, with a special case for the symmetric position after c3, c4, c5) and tried three transposition patterns. The canonical form finds a position in any frame with one lookup.
- **Origin and effort instead of flags.** The C++ flags did not say how long a value was searched for, so a 1-second value could not be told from a 2-minute value. The effort lets the book tool search only the values that are not good enough yet.
- **Text in git, binary for the apps.** The text file can be read and compared in git; the binary file is small for the web version. The binary file is built by the book tool and committed next to the text file; a test checks that it holds the same book, instead of building it on every build.
- **The C++ format is only read.** Byte-identical saving of the C++ file was dropped; the C++ program keeps its own `Stello C++/OPENING`.
- **The import plays the C++ moves.** The import keeps the order of the first line that reaches a position, as the C++ lookup did, so the imported book plays the same book moves as the C++ program (`recalc` and book learning then re-sort them by value). The only exception is one of the 14 positions that C++ stored in two frames, where the first one in the file is now used.
- **The same reply choice as C++.** C++ also played the first legal reply: code that picked the best value was overwritten right after, and random choice was disabled with `#if 0`.

See [Stello porting documentation.md](../Plans/Stello%20porting%20documentation.md), phases 4 and 10.

## Where in the code

| File | Main members |
|---|---|
| [OpeningBook.cs](../Stello.Net/Stello.Engine/OpeningBook.cs) | `Load`, `Save`, `CreateEmpty`, `TryGetMove`, `TryGetReplies`, `GetOrAddReplies`, `AddReply`, `TryGetDeviation`, `SetDeviation`, `ClearDeviation`, `HasCurrentDeviation`, `DeviationCount`, `Canonical`, `Transform`, `Play`, `IsLegal`, `EngineVersion` (`7`) |
| [BookEntry.cs](../Stello.Net/Stello.Engine/BookEntry.cs) | `BookEntry`, `BookDeviation`, `BookOrigin`, `BookEffort`, `EffortKind`, `IsSearchOrigin` |
| [BookTextFormat.cs](../Stello.Net/Stello.Engine/BookTextFormat.cs) | `Read`, `Write`, `Lines` (Format `v3`, backward-compatible `v2`) |
| [BookBinaryFormat.cs](../Stello.Net/Stello.Engine/BookBinaryFormat.cs) | `Read`, `Write` (`STBK` v3, backward-compatible v2) |
| [LegacyBookFormat.cs](../Stello.Net/Stello.Engine/LegacyBookFormat.cs) | `Read` (import of the C++ file) |
| [BookTracker.cs](../Stello.Net/Stello.Engine/BookTracker.cs) | `ShouldConsult`, `Record`, `Reset` |
| [ComputerPlayer.cs](../Stello.Net/Stello.Engine/ComputerPlayer.cs) | `ChooseMove` |
| C++: [Book.cpp](../Stello%20C++/BRAIN/Book.cpp), [Book.h](../Stello%20C++/BRAIN/Book.h) | `booktree`, `Get_book`, `Put_book`, `getlib`, `getopn`, `convop` |

## Tests

- [OpeningBookTests.cs](../Stello.Net/Stello.Engine.Tests/OpeningBookTests.cs):
  - all four first moves over 100 seeds; the same reply (value `+181`) after the four symmetric first moves; the 22-move main line;
  - a legal book move in every book position with legal moves (on the `10,010`-position master book), and an equivalent move in each of their mirror images;
  - a random position is not in the book; the four first moves give the same canonical position;
  - the shipped binary file holds the text book, the text book is in its normal form, and the text and binary files read to the same book;
  - Format `v3` deviation tests (`Save_KeepsDeviationsAcrossTextAndBinaryRoundTrips`, `Load_ReadsFormat2TextAndBinaryBackwardsCompatibly`, `LoadText_RejectsInvalidDeviations`, `LoadText_RejectsDeviationInFormat2`, `TryGetMove_NeverPlaysADeviation`, `AddingOtherMoveKeepsDeviation_AddingDeviationMoveInvalidatesIt`);
  - values, origins and efforts survive saving and loading;
  - the import plays the same move as the old lookup in every position of the C++ book (except positions it stored in two frames), stores each position once, and takes the origins from the flags;
  - invalid files in all three formats.
- `BookTrackerTests` (in the same file): three misses stop the book, a hit starts the count again, `Reset`.
- [ComputerPlayerTests.cs](../Stello.Net/Stello.Engine.Tests/ComputerPlayerTests.cs): the book is asked first; outside the book the engine searches; after three misses the book is not asked; without a book the engine searches; a pass does not ask the book.

## Further reading

- [Writing an Othello program – Gunnar Andersson](http://radagast.se/othello/howto.html): the section "Opening knowledge" describes how strong programs build and use their books.
- [Computer Othello – Wikipedia](https://en.wikipedia.org/wiki/Computer_Othello): the section "Opening book".

---

Previous: [09 Time control](09-time-control.md) · Next: [11 Book learning](11-book-learning.md)
