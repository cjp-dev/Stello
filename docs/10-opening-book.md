# 10 – Opening book

[Back to the index](README.md)

## In short

In the opening, even a deep search sees little difference between the moves, and the same positions come up in game after game. So Stello plays its first moves from an **opening book**: the known positions, each with its **book moves** and a value for each move. A position is stored **once**, whatever order of moves led to it and whichever of Black's four (mirror-image) first moves started the game: positions are stored in a **canonical form**, the smallest of the four mirror images. Each value also records **how it was found** (its origin and search effort), so the values can be improved later.

The master book lives in git as a **text file**, one line per position; the apps use a compact **binary file** built from it by the book tool ([chapter 12](12-book-tool.md)). The book is the one the C++ program learned over many games; its file is only read once, to import it. The computer asks the book until it has missed three times in a row.

## Data structures

### `BookEntry`

One book move (internal class):

| Member | Type | Contents |
|---|---|---|
| `Move` | `Move` | The move in the position's canonical frame; `Move.Pass` for a pass |
| `Value` | `short` | The value of the move for the player who makes it (chapter 11) |
| `Origin` | `BookOrigin` | Where the value comes from (below) |
| `Effort` | `BookEffort` | How hard it was searched for (below) |
| `IsSearched` | `bool` | The origin is a search: `Heuristic`, `WinLossDraw` or `Exact` (C++ flag `CALCULATED`) |

| `BookOrigin` | Meaning |
|---|---|
| `Unknown` | Not searched: a move from an added game (±32 665), or an imported value that cannot be trusted |
| `Heuristic` | A midgame search of the position after the move |
| `WinLossDraw` | A search that solved the position for win, loss or draw |
| `Exact` | A search that solved the position exactly, or a finished game |
| `BackedUp` | Minus the value of the position after the move, which is itself in the book |

`BookEffort(Kind, Amount, DepthReached, EngineVersion)` records the search limit (`Time` in milliseconds, `Depth` in plies, `Solve`, or `None` if unknown), the depth the search reached (plies, or empty squares when the endgame was solved), and the engine version. `OpeningBook.EngineVersion` is raised by hand when a change to the evaluation or the search changes the values it finds, so old values can be told apart and searched again (`recalc`, chapter 12). In Stello 6.0 it is **6**: the search and solver of chapters 05–08 with the `stello16 + 2D mobility` evaluation of chapter 04. In Stello 6.0, the master book was repaired via strict `[lo, hi]` proof interval propagation (`0` unsupported proofs), trimmed, recalculated (`60 s` per leaf), filled with `calclib`, repaired against observed off-book exits (`exit-repair`), expanded with Lincke DOE (`expand`), and linked cleanly (`fill`) to **6,000 canonical positions** (`12,787` moves, all `6,666` leaves uniformly searched at `60 s`, `EngineVersion` 6: `6,651` `Heuristic`, `13` `WinLossDraw`, `2` `Exact`, `0` unsupported proofs).

### `OpeningBook`

| Member | Contents |
|---|---|
| `_positions` | `Dictionary<BookKey, List<BookEntry>>`: from a canonical position to its book moves, in book order |
| `BookKey` | `(ulong Black, ulong White, Player ToMove)` of the canonical form |
| `RootBoard` | The position after d3, where every line starts |
| `NodeCount` | The number of book moves |
| `PositionCount` | The number of positions with book moves |
| `Symmetry` | `Identity`, `MainDiagonal`, `AntiDiagonal`, `HalfTurn` |

`BookMove(Square, Value)` is what `TryGetMove` returns. Only positions with at least one book move are stored, and every book move is legal: the files are checked when they are read, and games are checked when they are added.

### The text file (the master book)

The master book is [Stello.Net/Book/opening-book.txt](../Stello.Net/Book/opening-book.txt) (`BookTextFormat`). It starts like this:

```text
# Stello opening book, format 2
# 6000 positions, 13154 moves
# <line> <move>:<value>:<origin>[:<limit>:d<depth reached>:v<engine version>] ...
# origin: U unknown, H heuristic, W win/loss/draw, X exact, B backed up; limit: time per move (s, ms), depth (ply), solve, - unknown
d3 c5:81:B c3:-62:B e3:-500:B
d3c3 c4:62:B e6:-850:B
d3c5 f6:-81:B e6:-87:B d6:-318:B c6:-500:B
d3e3 f4:500:B f3:6:H:60s:d32:v5
d3c3c4 c5:-62:B e3:-62:B
```

- The first line identifies the format; other lines starting with `#` are comments.
- Each other line is one position. It starts with the **key**: the moves from the start that reach it, without spaces and beginning with d3 (`--` is a pass). Of the lines of book moves that reach the position, the shortest is used, and of those the alphabetically first.
- Then follow the book moves in book order, in the frame of the key line, as `move:value:origin`. A searched value adds the effort, e.g. `f3:6:H:60s:d32:v5` (heuristic, +0.06 discs; 60 s per move, depth 32 reached, engine version 5). Every leaf in Stello 5.0's master book carries an explicit `60s:v5` effort.
- The lines are sorted by length, then alphabetically, and written with `\n` and invariant culture, so a change to the book only changes the lines of the positions that changed.
- Reading checks that every line is a legal game from the start, every book move is legal, no position or move is given twice, and every position can be reached from d3 by book moves. Errors give an `InvalidDataException` with the line number.

### The binary file (for the apps)

The apps use [Stello.Net/Book/opening-book.bin](../Stello.Net/Book/opening-book.bin) (`BookBinaryFormat`), built from the text file by the book tool. It is linked into the WPF app as `Data/OPENING` and copied to the web app as `wwwroot/data/OPENING.bin`; user books (`%AppData%\Stello\OPENING`, the browser's local storage) are saved in this format too. Little-endian:

| Part | Contents |
|---|---|
| Header | `"STBK"`, byte version (2), `int32` positions, `int32` moves |
| Position | byte number of moves, then each move |
| Move | byte square (0–63, 64 = pass), `int16` value, byte origin; for a searched origin also byte effort kind, 7-bit encoded amount, byte depth reached, byte engine version; then a 7-bit encoded reference to the position after the move |
| Reference | 0 = not in the book, 1 = the position follows here, $n + 2$ = position number $n$ (numbered in the order they are written), reached by another move order |

The positions are written depth first from the position after d3, in book order. A position's bitboards are not stored: they are found by playing the moves, and the squares are written in the frame of the board as it is reached. So a book move takes about 8.6 bytes (`110,060` bytes total for Stello 6.0's 6,000-position book, down from `114,169` in Stello 5.0, `193,210` in Stello 4.0 and `187,118` for the legacy C++ file). Reading checks the moves, the references and the counts.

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

Most `INEXACT` nodes hold evaluation-sized values (for example −56), so they are not proven results. When `recalc` cannot solve such a position it replaces the value; it keeps a `WinLossDraw` value only beyond ±32 600, a proven win or loss (chapter 12). In Stello 6.0's master book every legacy `INEXACT`, shallow leaf, and inherited-depth edge has been pruned, repaired, or recalculated: all `13` `WinLossDraw` and `2` `Exact` entries carry verified `60s:v6` direct proofs (`0` unsupported proofs).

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

The checkbox **Stello Opening Book (6,000 canonical positions)** in the settings dialog (chapter 15; both web and desktop apps) controls `limits.UseOpeningBook`. When unchecked, the book lookup is completely bypassed. A book move returns at once, with 0 nodes and no time used.

### Loading and saving

- `Load(stream)` reads the binary format, the text format or the C++ file, by looking at the first bytes. A damaged file gives an `InvalidDataException`.
- `Save(stream)` always writes the binary format. An old user book in the C++ format is read as before and saved in the new format the next time it is saved (after book learning or Add Game to Book). The app never overwrites the shipped book (chapters 12 and 14).
- `CreateEmpty` gives an empty book, used when no book file can be loaded, so that learning still works.

## Worked examples

### The master book

`Stello.BookTool stats` on the master book (the rows on engine versions and depths are counted from the efforts in the text file):

| Property | Value |
|---|---|
| Positions / book moves | 6,000 / 12,787 |
| Leaf moves (the position after them is not in the book) | 6,666 |
| White's replies to d3 | c5 (+200), c3 (−6), e3 (−512), in 1/100 disc |
| Longest line | 31 plies |
| Origins | 6,121 backed up, 6,651 heuristic, 13 win/loss/draw, 2 exact (`0` unsupported proofs) |
| Search effort & engine version | Every one of the 6,666 leaves searched for 60 s per move with engine version 6 (`trim` / `recalc` / `calclib` / `exit-repair` / `expand` / `fill`, chapter 12) |
| Pass moves | 0 |
| Files | text 358,368 B, binary 110,060 B (31,865 B brotli) |

Counting d3 as ply 1 and each position at its shortest line, the expanded Stello 6.0 book concentrates on practical opening and early-midgame lines (`1,235` positions at plies 1–10 and `3,802` at plies 11–16, peaking at `706` at ply 13 and `705` at ply 14, out to `31`-ply continuations) with `0` unlinked known links and `2,034` preferred-leaf exits.

In Stello 6.0, the book underwent a provenance-verified rebuild pipeline (`chapter 12` & `chapter 30`): `trim` (`6,000 -> 2,105`), `60 s` `recalc` (`v6`, `4,522` values and `384` first moves changed), `calclib` (`+329` moves, `109` first moves changed), `exit-repair` (`71` observed exits -> `+11` moves), Lincke DOE `expand` (`6,000` positions), and `fill --verify-beats` (`0` unlinked links), beating the Stello 5.0 book **54.8 %** (`53.3–56.3 %`) on all `671` changed-move shared starts at 500 ms. Earlier recalculations are described in [chapter 22](22-phase-4-the-release.md), [chapter 23](23-phase-5-the-search.md), [chapter 29](29-stello-5-0-speed-threads-search-and-book.md) and the [Stello 1 documentation](stello-1/10-opening-book.md).

### The same reply for all four first moves

After each of Black's first moves the book gives the mirrored reply with the same value +200 (+2.00 discs for White):

| Black's first move | Symmetry to d3 | Book reply | Value |
|---|---|---|---|
| d3 | `Identity` | c5 | +200 |
| c4 | `MainDiagonal` | e3 | +200 |
| f5 | `AntiDiagonal` | d6 | +200 |
| e6 | `HalfTurn` | f4 | +200 |

### A game from the book

Playing only book moves for both sides from the start (random first move with `new Random(0)`) follows the 23-ply **Tiger** main line:

```text
f5 d6 c3 d3 c4 f4 f6 f3 e6 e7 d7 g6 d8 c5 c6 c7 c8 b6 a5 a6 a7 f8 b5
```

After f5 d6, the Stello 5.0 book prefers c3 (**Tiger**, +0.62 discs for Black) over the c5 alternative (+0.81 for White in the canonical `d3 c5` notation), and continues 20 plies deeper until leaving the book after White's b5.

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
| [OpeningBook.cs](../Stello.Net/Stello.Engine/OpeningBook.cs) | `Load`, `Save`, `CreateEmpty`, `TryGetMove`, `TryGetReplies`, `GetOrAddReplies`, `Canonical`, `Transform`, `Play`, `IsLegal`, `EngineVersion` |
| [BookEntry.cs](../Stello.Net/Stello.Engine/BookEntry.cs) | `BookEntry`, `BookOrigin`, `BookEffort`, `EffortKind` |
| [BookTextFormat.cs](../Stello.Net/Stello.Engine/BookTextFormat.cs) | `Read`, `Write`, `Lines` |
| [BookBinaryFormat.cs](../Stello.Net/Stello.Engine/BookBinaryFormat.cs) | `Read`, `Write` |
| [LegacyBookFormat.cs](../Stello.Net/Stello.Engine/LegacyBookFormat.cs) | `Read` (import of the C++ file) |
| [BookTracker.cs](../Stello.Net/Stello.Engine/BookTracker.cs) | `ShouldConsult`, `Record`, `Reset` |
| [ComputerPlayer.cs](../Stello.Net/Stello.Engine/ComputerPlayer.cs) | `ChooseMove` |
| C++: [Book.cpp](../Stello%20C++/BRAIN/Book.cpp), [Book.h](../Stello%20C++/BRAIN/Book.h) | `booktree`, `Get_book`, `Put_book`, `getlib`, `getopn`, `convop` |

## Tests

- [OpeningBookTests.cs](../Stello.Net/Stello.Engine.Tests/OpeningBookTests.cs):
  - all four first moves over 100 seeds; the same reply (value +81) after the four symmetric first moves; the 23-move Tiger main line;
  - a legal book move in every book position with legal moves (over 1,000 checks on the 6,000-position master book), and an equivalent move in each of their mirror images;
  - a random position is not in the book; the four first moves give the same canonical position;
  - the shipped binary file holds the text book, the text book is in its normal form, and the text and binary files read to the same book;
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
