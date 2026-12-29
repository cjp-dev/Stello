# 03 – Rules and move generation

[Back to the index](README.md)

## In short

A move is legal when it flips at least one opponent disc: the new disc and another disc of the same colour must enclose an unbroken line of opponent discs, horizontally, vertically or diagonally. The engine finds **all** legal moves of a player at once with bitboard shifts, eight directions at a time, without looping over squares. Flipping is done for one move at a time, along the eight lines from the new disc. A player without a legal move must pass; when neither player can move, the game is over.

## Data structures

The rules exist twice, with identical results, because the search runs in C++20 and the rest of Stello in C#:

- **In the C++20 engine** (`Stello.Cpp`), `stello::bits` delegates legal-move generation and flips directly to `stello::endgame::bits`, and `Board` wraps them for the search. At runtime, `Kernel<CpuTier>` dispatches across `Portable` (scalar + WASM `-msimd128`), `V3` (AVX2 + BMI2), and `V4` (256-bit EVEX + GFNI, zero-ZMM) implementations.
- **In C#** (`Stello.Engine`), the internal static class `Bitboards` works on raw bitboards and `Board` wraps it for the apps, the game record, the opening book and the tools.

| Constant (C# / C++) | Value | Squares |
|---|---|---|
| `NotColumnA` / `detail::NOT_COLUMN_A` | `0xFEFE_FEFE_FEFE_FEFE` | all except column a |
| `NotColumnH` / `detail::NOT_COLUMN_H` | `0x7F7F_7F7F_7F7F_7F7F` | all except column h |
| `InnerColumns` (C#; literal `0x7e7e...` in C++) | `0x7E7E_7E7E_7E7E_7E7E` | columns b–g |
| `InnerRows` (C#) | `0x00FF_FFFF_FFFF_FF00` | rows 2–7 |
| `Inner` (C#) | `InnerColumns & InnerRows` | b2–g7 |

| Function (C++20 / C#) | Returns |
|---|---|
| `stello::bits::legal_moves(own, opponent)` / `Bitboards.LegalMoves` | A bitboard of all legal moves for `own` (C++ forwards to `endgame::bits::legal_moves`) |
| `stello::bits::flips(own, opponent, square)` / `Bitboards.Flips` | A bitboard of the discs flipped by a move on `square`; 0 if none |
| `stello::bits::potential_mobility(own, opponent)` / `Bitboards.PotentialMobility` | Legacy (empty square, direction) count used by `Stello.Engine.V1` and parity tests (search ordering uses `endgame::bits::potential_mobility`, chapter 05) |
| `Board::legal_moves(player)`, `has_legal_move`, `is_legal` / `Board.LegalMoves`, `HasLegalMove`, `IsLegal` | The same for a `Board` and a `Player` |
| `Board::flips(player, square)` / `Board.Flips` | 0 if the square is occupied, otherwise the flips |
| `Board::play(player, square)` / `Board.Play` | The new board; `std::nullopt` (`std::optional<Board>`) in C++, an exception in C#, if the move flips nothing |
| `Board::play_flips(player, square, flips)` / `play_unchecked` | The new board with flips the caller already has; the search's way to play a move |
| `Board::is_game_over()` / `Board.IsGameOver` | True when neither player has a legal move |

The directions and their shifts are explained in [chapter 02](02-board-and-squares.md#bits-and-directions).

## Algorithm

### Legal moves: shift and mask

Think of one direction, "to the right". A legal move to the right of an own disc is an empty square that has one or more opponent discs between it and the own disc. The engine finds these for all own discs at the same time:

1. Shift the own discs one step: the result are the squares just right of an own disc. Keep only those that hold an opponent disc. This is the start of a *run*.
2. Shift the run one more step and again keep only opponent discs; add them to the run. Repeat. After six steps the run holds every opponent disc that is part of an unbroken line starting next to an own disc.
3. Shift the run one last step. The empty squares in the result are the legal moves in this direction.

Six steps are enough because a line on an 8-square row holds at most 6 opponent discs between the two ends. The same is done for all eight directions, and the results are combined with OR.

With $o$ = own discs, $m$ = the masked opponent discs, $e$ = empty squares and $s$ the shift of one direction:

$$
\begin{aligned}
r_1 &= m \land (o \ll s) \\
r_{k+1} &= r_k \lor \big(m \land (r_k \ll s)\big), \qquad k = 1, \dots, 5 \\
\text{moves} &= (r_6 \ll s) \land e
\end{aligned}
$$

For the directions to the left and up, $\ll$ is replaced by $\gg$.

**The mask.** The opponent discs are masked before the scan: `InnerColumns` for left and right, `InnerRows` for up and down, and `Inner` for the diagonals. A disc on column a or h can never be enclosed horizontally, because it has no neighbour on one side, so removing it loses nothing. It also stops the wrap-around: a run can never contain a disc on column h, so it can never be shifted from h onto column a of the next row. For up and down the mask is not needed against wrap-around, but it does no harm for the same reason.

This picture shows direction "right" for Black in the start position:

![Four small boards: the black discs e4 and d5; the white discs d4 and e5 with columns a and h greyed out; the run, which is e5; and the legal move f5 after the run.](images/shift-and-mask.svg)

Doing the same to the left finds c4 (d4 is white, left of the black e4), downwards finds e6 and upwards finds d3: together the four legal moves of the start position.

C#'s [Bitboards.cs](../Stello.Net/Stello.Engine/Bitboards.cs) implements the 6-step Dumb7Fill directly:

```csharp
public static ulong LegalMoves(ulong own, ulong opponent)
{
    ulong empty = ~(own | opponent);
    ulong horizontal = opponent & InnerColumns;
    ulong vertical = opponent & InnerRows;
    ulong diagonal = opponent & Inner;
    ulong moves = ScanLeft(own, horizontal, 1) | ScanRight(own, horizontal, 1)
        | ScanLeft(own, vertical, 8) | ScanRight(own, vertical, 8)
        | ScanLeft(own, diagonal, 7) | ScanRight(own, diagonal, 7)
        | ScanLeft(own, diagonal, 9) | ScanRight(own, diagonal, 9);
    return moves & empty;
}

private static ulong ScanLeft(ulong own, ulong mask, int shift)
{
    ulong run = mask & (own << shift);
    run |= mask & (run << shift);
    run |= mask & (run << shift);
    run |= mask & (run << shift);
    run |= mask & (run << shift);
    run |= mask & (run << shift);
    return run << shift;
}
```

`ScanRight` is the same with `>>`. "Left" in the name means the shift direction (`<<`, towards h8), not the direction on the board.

In the **C++20 engine** (`Stello.Cpp`), there is no 6-step Dumb7Fill. Instead, `stello::bits::legal_moves` calls `endgame::bits::legal_moves`, and `Kernel<CpuTier>` picks the fastest backend at runtime:

- **Portable scalar** ([endgame/bits.hpp](../Stello.Cpp/src/endgame/bits.hpp)): 4-step Kogge-Stone / pair-doubling (`pre = m_o & (m_o << s)`, then two `<< 2s` doublings, following Egaroucid's `calc_legal`).
- **WASM `-msimd128`** ([endgame/bits.hpp](../Stello.Cpp/src/endgame/bits.hpp)): 128-bit SIMD computing opposite directions simultaneously using a byte-reversed upper lane (`wasm_i8x16_shuffle`), carry-add trick for `±1`, and pair-doubling for `±8, ±7, ±9`.
- **V3 AVX2** ([endgame/bits_avx2.hpp](../Stello.Cpp/src/endgame/bits_avx2.hpp)): `legal_moves_avx2` evaluates all 4 axes × 2 directions in parallel in 256-bit `ymm` (`_mm256_sllv_epi64` / `_mm256_srlv_epi64`), alongside `dual_legal_moves_avx2` and fused `legal_and_potential_avx2`.
- **V4 256-bit EVEX zero-ZMM** ([endgame/bits_avx512.hpp](../Stello.Cpp/src/endgame/bits_avx512.hpp)): `legal_moves_avx512` and `legal_and_potential_avx512` fuse `or + and` via `_mm256_ternarylogic_epi64(..., 0xf8)` (`vpternlogq`) with `zmm = 0`.

### Flips: walking the lines

The simplest way to find the flipped discs of one move is to walk from the new disc in each of the eight directions. This is what C#'s `Bitboards.Flips` does, for the apps and the book:

1. Step to the next square (with the wrap-around mask of the direction).
2. While the square holds an opponent disc, add it to the line and step again.
3. If the walk stops on an own disc, the line is enclosed and all its discs are flipped. If it stops on an empty square or runs off the board, nothing in this direction is flipped.

```csharp
private static ulong RayLeft(ulong own, ulong opponent, ulong bit, int shift, ulong mask)
{
    ulong line = 0;
    ulong next = (bit << shift) & mask;
    while ((next & opponent) != 0)
    {
        line |= next;
        next = (next << shift) & mask;
    }

    return (next & own) != 0 ? line : 0;
}
```

`Flips` calls `RayLeft` and `RayRight` once per direction, with the masks from the table in [chapter 02](02-board-and-squares.md#bits-and-directions), and combines the results.

In this example Black plays d6 and flips in three directions; the fourth line is open and flips nothing:

![Two boards. Left: Black to play d6; red arrows show the closed lines up to d3, up-right to f4 and right to f6, and a dashed arrow shows the open line up-left over c5 to the empty b4. Right: the board after the move with d4, d5, e5 and e6 flipped.](images/flips-example.svg)

### Flips with ray masks and SIMD: the engine

The C++20 engine finds the same discs without walking, in [endgame/bits.hpp](../Stello.Cpp/src/endgame/bits.hpp) (portable scalar & WASM `simd128`), [endgame/bits_avx2.hpp](../Stello.Cpp/src/endgame/bits_avx2.hpp) (`V3`), and [endgame/bits_avx512.hpp](../Stello.Cpp/src/endgame/bits_avx512.hpp) (`V4`):

- **Portable scalar (`endgame::bits::flips`):** A table `RAYS` holds, for each square and direction, the squares from the next one to the edge of the board. On each ray the first square that is not an opponent disc is the *outflank* square; if it holds an own disc, every square of the ray before it is flipped. Uses `std::countl_zero` and `0ULL - outflank`, with `#pragma clang loop vectorize(disable)` so Clang emits tight scalar code rather than mis-vectorizing via SLP:
  - **Rays towards higher bit numbers** (directions 0–3): isolate lowest set bit of `ray & ~opponent` with `x & -x`; flipped discs are `(outflank - 1) & ray`.
  - **Rays towards lower bit numbers** (directions 4–7): highest set bit without a branch as `top = 0x8000000000000000ULL >> std::countl_zero((ray & ~opponent) | 1)`, masked by `0ULL - static_cast<uint64_t>((top & ray & own) != 0)`.
- **WASM `-msimd128`:** computes the 4 upper rays in two 128-bit pairs (`UPPER_RAYS_128`, `wasm_i64x2_add(..., -1)` blsmsk idiom) and the 4 lower rays scalar.
- **V3 AVX2 (`flips_avx2` → `flips_avx2_v128_smartclr`):** evaluates all 8 rays in 256-bit `ymm` registers using `LR_MASK[square].lower` / `.upper` (`zmm = 0`).
- **V4 256-bit EVEX zero-ZMM (`flips_avx512cd`):** uses `_mm256_lzcnt_epi64`, `_mm256_ternarylogic_epi64`, and `_mm256_mask_ternarylogic_epi64` (`zmm = 0`; `flips_avx512_gfni` also exists for tests/microbenchmarks, while `flips_avx512cd` is dispatched as faster on Zen 4).

All backends produce the exact same flip bitboard on every square of every position the tests try.

### Playing a move

`Board::play` (C# `Board.Play`) puts it together:

```mermaid
flowchart TD
    Start["play(player, square)"] --> Empty{"Is the square empty?"}
    Empty -- "no" --> Zero["flips = 0"]
    Empty -- "yes" --> Flips["flips = flips(own, opponent, square)"]
    Flips --> Any{"flips = 0?"}
    Zero --> Throw["Not a legal move:<br/>std::nullopt (C++), an exception (C#)"]
    Any -- "yes" --> Throw
    Any -- "no" --> New["Own discs |= flips and the square<br/>Opponent discs &= ~flips"]
    New --> Return["Return the new Board"]
```

`play` does not compute the legal moves: a move is legal exactly when it flips at least one disc, so computing the flips is also the legality check.

### Pass and game over

- A player **must pass** when the legal moves are 0 but the opponent can still move. The game record stores the pass as a move ([chapter 13](13-game-record.md)).
- The game is **over** when neither player can move (`Board::is_game_over`, C# `Board.IsGameOver`). This happens when the board is full, when one colour is wiped out, or in rare positions where no empty square can be taken by either side.
- The **winner** has the most discs. The search scores a finished game with the empty squares given to the winner, which is the standard tournament rule ([Reversi – Wikipedia](https://en.wikipedia.org/wiki/Reversi)); see chapter 08.

## Worked example: perft

*Perft* counts the positions reached after exactly *n* plies from the start position, following every legal move. If the move generator or the flips have a bug, the counts are wrong, so perft is a strong test of this whole chapter. A pass counts as one ply, and a finished game counts as one leaf.

| Depth | Positions |
|---|---|
| 1 | 4 |
| 2 | 12 |
| 3 | 56 |
| 4 | 244 |
| 5 | 1 396 |
| 6 | 8 200 |
| 7 | 55 092 |
| 8 | 390 216 |

These are the values in [PerftTests.cs](../Stello.Net/Stello.Engine.Tests/PerftTests.cs), and they match the published numbers on [Aart Bik's Reversi perft page](http://www.aartbik.com/MISC/reversi.html).

## Design notes

- **One unified engine generator with tri-tier SIMD dispatch.** Unlike Stello 3.x's split between `bits::legal_moves` and `endgame::bits::legal_moves`, C++20 routes `stello::bits::legal_moves` straight to `endgame::bits::legal_moves`, and `Kernel<CpuTier>` dispatches across `Portable` (scalar / WASM `-msimd128`), `V3` (AVX2 + BMI2), and `V4` (256-bit EVEX + GFNI, zero-ZMM). All tiers and C#'s `Bitboards` produce identical legal moves and flips.
- **All moves at once, flips one move at a time.** Move generation is needed at every node and for mobility in the evaluation, so it is done without branches for all squares together. Flips are only needed for the move being played: a short loop per direction is enough in the apps, and the engine uses branchless ray masks or parallel SIMD rays.
- **Fill technique and Edax lineage.** C#'s six repeated shift-and-mask steps (`ScanLeft`/`ScanRight`) implement the broadword parallel prefix "fill" algorithm (Dumb7Fill) popularized by Richard Delorme's [Edax Reversi](https://github.com/abulmo/edax-reversi) (`board.c`, lines 750–760). In Stello 6.0–7.0, WASM `-msimd128`, AVX2 (`V3`), and zero-ZMM EVEX (`V4`) SIMD move and flip generators are implemented and shipped.
- **Legality through flips.** `Board.Play` refuses an illegal move (C# throws, C++ returns `std::nullopt`), so callers cannot corrupt a position by mistake. The search, which only plays generated moves, computes the flips itself and plays them with `Board::play_flips` or directly on the two bitboards.

## Where in the code

| File | Main members |
|---|---|
| [core/bits.hpp](../Stello.Cpp/src/core/bits.hpp), [core/board.hpp](../Stello.Cpp/src/core/board.hpp), [core/board.cpp](../Stello.Cpp/src/core/board.cpp) | `stello::bits` (delegating to `endgame::bits`), `Board` (`legal_moves`, `has_legal_move`, `is_legal`, `flips`, `play`, `play_flips`, `play_unchecked`, `is_game_over`), `perft` |
| [endgame/bits.hpp](../Stello.Cpp/src/endgame/bits.hpp), [endgame/bits_avx2.hpp](../Stello.Cpp/src/endgame/bits_avx2.hpp), [endgame/bits_avx512.hpp](../Stello.Cpp/src/endgame/bits_avx512.hpp) | Portable scalar & WASM `simd128` move/flip generators, `V3` AVX2 (`legal_moves_avx2`, `dual_legal_moves_avx2`, `legal_and_potential_avx2`, `flips_avx2_v128_smartclr`), `V4` 256-bit EVEX zero-ZMM (`legal_moves_avx512`, `legal_and_potential_avx512`, `flips_avx512cd`) |
| [search/kernel.hpp](../Stello.Cpp/src/search/kernel.hpp), [search_portable.cpp](../Stello.Cpp/src/search/search_portable.cpp), [search_v3.cpp](../Stello.Cpp/src/search/search_v3.cpp), [search_v4.cpp](../Stello.Cpp/src/search/search_v4.cpp) | Tri-tier `Kernel<CpuTier>` dispatch connecting move generation and flips into search |
| C#: [Bitboards.cs](../Stello.Net/Stello.Engine/Bitboards.cs), [Board.cs](../Stello.Net/Stello.Engine/Board.cs) | `LegalMoves` (Dumb7Fill), `Flips`, `PotentialMobility`, `Board.Play`, for the apps, the book and the tools |
| Preserved: [Stello.Rust/stello-core/src/bits.rs](../Stello.Rust/stello-core/src/bits.rs), [Stello.Engine.V2/Endgame/EndgameBits.cs](../Stello.Net/Stello.Engine.V2/Endgame/EndgameBits.cs) | Preserved Rust 3.1 and frozen C# 2.0 equivalents |

## Tests

- [BoardTests.cs](../Stello.Net/Stello.Engine.Tests/BoardTests.cs): legal moves of the start position, 8-direction flips, longest line, no wrap-around, illegal move throws, pass, full board and wipe-out.
- [PerftTests.cs](../Stello.Net/Stello.Engine.Tests/PerftTests.cs): perft to depth 8.
- [EndgameBitsTests.cs](../Stello.Net/Stello.Engine.Tests/EndgameBitsTests.cs): frozen 2.0 `EndgameBits` parity with `Bitboards` in 300 random positions.
- [parity_tests.cpp](../Stello.Cpp/tests/parity_tests.cpp): `board_unit`, `endgame_bits_and_symmetry_unit`, `parity_positions_auto_and_portable`, and `parity_perft` (perft 1–8 and 14 extra positions).
- [bits_avx2_tests.cpp](../Stello.Cpp/tests/bits_avx2_tests.cpp) & [bits_avx512_tests.cpp](../Stello.Cpp/tests/bits_avx512_tests.cpp): exact parity of `V3` AVX2 and `V4` 256-bit EVEX generators, `stability_and_bit_utils_exact_parity`, and `simul_last_flip_exact_parity`.

## Further reading

- [Edax on GitHub](https://github.com/abulmo/edax-reversi): Richard Delorme's open-source bitboard Othello engine (`board.c` contains the ancestral sequential and parallel bitboard shift-and-mask move generators).
- [Bitboards – Chess Programming Wiki](https://www.chessprogramming.org/Bitboards): shifts, masks and fill algorithms in general.
- [Othello – Chess Programming Wiki](https://www.chessprogramming.org/Othello): the "Bitboards" section describes move generation for Othello.
- [Perft for Reversi – Aart Bik](http://www.aartbik.com/MISC/reversi.html): perft numbers to depth 14 and how passes and finished games are counted.

---

Previous: [02 Board and squares](02-board-and-squares.md) · Next: [04 Evaluation](04-evaluation.md)
