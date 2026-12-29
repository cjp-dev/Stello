# 04 – Evaluation

[Back to the index](README.md)

## In short

At the leaves of the midgame search the engine cannot look further ahead, so it estimates how good the position is for the side to move. Stello's evaluation is a **pattern evaluation** combined with **joint 2D legal mobility**. A pattern is a fixed group of squares, such as the second row or the 3 × 3 squares in a corner. For every way its squares can be filled with empty squares, own discs and opponent's discs, the pattern has one trained **weight**: a number of discs. Stello 7.0 uses **`stello16` (16 patterns**, replacing `egaroucid16`'s narrow triangle with `center10`), each in all 4 of its places on the board (64 pattern **features**), plus a **`48 × 48` coarse 2D legal-mobility table** (`STELLOEV` v4) across **60 single-disc stages** (from 11 discs up), returning the expected final disc difference in 1/16 disc (turned into 1/100 disc in search).

The weights ship the `P5.1` linear model trained on `10M/d` background games + `237.45M` Tier 2 + `16.61M` Tier 3+ (`d16 / <= 21e`) deep-minimax samples (`0` overlaps with `Split.Test` / `Split.Mpc`) and are embedded in the C++20 engine as [Stello.Net/Book/stello-eval.bin](../Stello.Net/Book/stello-eval.bin) (`STELLOEV` v4, **`9,154,938` bytes** gzip). During midgame search (and `14–19`-empty endgame ordering), C++ maintains a unified ternary `PatternState` incrementally across moves with centre-distance square permutation and `SP01` fixed-offset VSIB `VPGATHERDD` + `VPADDW` gathers on AVX2/EVEX x64 (and 128-bit SIMD in WebAssembly), reserving `EvalWeights::evaluate` (C++ [src/eval/](../Stello.Cpp/src/eval) and C# [Stello.Net/Stello.Engine/Evaluation](../Stello.Net/Stello.Engine/Evaluation)) as the reference and for the tools and tests. Stello 1's hand-made evaluation is described in the [Stello 1 documentation](stello-1/04-evaluation.md), and the earlier 15-pattern × 10-stage (`plus15`) model used in Stello 2.0–4.0 is documented in [evolution 05](stello-evolution/05-phases-0-2-the-evaluation.md).

## Data structures

### Patterns and indices

A **pattern** (`PatternShape`, the same name in C++ and C#) is a list of up to 10 squares. Each square is empty, own (the side to move) or the opponent's, so a pattern of $n$ squares can be filled in $3^n$ ways. The filling is read as a number in base 3, the **index**:

$$i = \sum_{k=0}^{n-1} d_k \cdot 3^{k}, \qquad d_k = \begin{cases} 0 & \text{empty} \\ 1 & \text{own disc} \\ 2 & \text{opponent's disc} \end{cases}$$

The first square of the list is the lowest digit. For example, the pattern `diagonal4` is d1 c2 b3 a4. With an own disc on d1, c2 empty, an opponent's disc on b3 and an own disc on a4, the digits are 1, 0, 2, 1 and the index is $1 + 0 \cdot 3 + 2 \cdot 9 + 1 \cdot 27 = 46$. `PatternShape::size` is $3^n$, the number of possible indices.

Own and opponent are relative to the side to move, not Black and White. So one table of weights serves both colours.

### Places and symmetries

The board has 8 symmetries: the identity, three rotations and four mirrors. [symmetry.hpp](../Stello.Cpp/src/eval/symmetry.hpp) (C#: [Symmetry.cs](../Stello.Net/Stello.Engine/Evaluation/Symmetry.cs)) numbers them 0–7 by three bits, applied in this order:

| Bit | Value | Turn | Example |
|---|---:|---|---|
| 0 | 1 | Mirror the columns (`mirror_columns`) | a1 ↔ h1 |
| 1 | 2 | Mirror the rows (a byte swap) | a1 ↔ a8 |
| 2 | 4 | Mirror in the a1–h8 diagonal (`transpose`) | a2 ↔ b1 |

A pattern is written once, in its **canonical place**. Its other places are the same squares turned by a symmetry. The row a2–h2 also stands for the 7th row and the b and g columns. To read a pattern in another place, `PatternSet::indices` (and C#'s `PatternSet.Indices`) turns the whole position by the symmetry and reads the canonical squares again; the engine's evaluation instead works out once which squares of the untouched position each place reads ([below](#reading-the-features-in-the-engine)). `PatternShape::placements` lists one symmetry for each different set of squares the pattern covers: 4 for most patterns, 2 for the long diagonal a8–h1 (its mirror images are the two long diagonals), and 8 for the 2 × 5 corner, which has no symmetry of its own.

All places of a pattern share **one table of weights**. A **feature** is one pattern in one place, and its weight comes from the pattern's table.

### Folding

Some symmetries map a pattern onto itself in another order: the row a2–h2 read backwards is h2–a2. Then two indices describe the same situation and must have the same weight. An own disc on a2 alone (index 1) and an own disc on h2 alone (index $3^7 = 2187$) are such a pair. **Folding** makes them one weight:

- `PatternShape::fold` gives, for every raw index, the smallest index of its group;
- `PatternShape::representatives` are the indices that are their own fold, in increasing order. Only these are trained and stored.

A row has $(6561 + 81) / 2 = 3321$ representatives: the 81 fillings that read the same backwards, and one of each other pair. Over all 16 patterns of `stello16`, folding cuts **`612,360` raw indices to `319,950` weights per stage**. (For the earlier 15-pattern `plus15` set in Stello 2.0–4.0, folding cut `403,461` raw indices to `233,676`.)

### The patterns

Stello 6.0–7.0's default pattern set is `PatternSet::stello16` in [eval/patterns.cpp](../Stello.Cpp/src/eval/patterns.cpp) (C#: `PatternSet.Stello16` in [Patterns.cs](../Stello.Net/Stello.Engine/Evaluation/Patterns.cs)), alongside `egaroucid16` from Stello 5.0 and `stello17` added in 7.0 (replacing `d5+2x` with `corner_core10` and `cross` with `core_wings10`): 16 patterns in 4 symmetric placements (**64 features**), where `stello16` replaces `narrow-triangle` (`a1 b1 c1 d1 e1 a2 b2 a3 a4 a5`, `29,889`) with `center10` (`c2 d2 e2 f2 c3 d3 e3 f3 d4 e4`, `29,646`):

| Pattern | Length | Squares (canonical place) | Places | Weights per stage |
|---|---:|---|---:|---:|
| `hv2` | 8 | a2–h2 | 4 | 3,321 |
| `d6+2c+x` | 9 | b1 c1 d2 e3 g2 f4 g5 h6 h7 | 4 | 9,963 |
| `hv3` | 8 | a3–h3 | 4 | 3,321 |
| `d7+2corner` | 9 | a1 b1 c2 d3 e4 f5 g6 h7 h8 | 4 | 9,963 |
| `hv4` | 8 | a4–h4 | 4 | 3,321 |
| `corner9` | 9 | a1–c1, a2–c2, a3–c3 | 4 | 10,206 |
| `d5+2x` | 7 | b2 d1 e2 f3 g4 h5 g7 | 4 | 1,134 |
| `d8+2c` | 10 | a1 b2 c3 d4 e5 f6 g7 h8 a2 b1 | 4 | 39,366 |
| `edge+2x` | 10 | b2 a1–h1 g2 | 4 | 29,646 |
| `triangle` | 10 | a1 b1 c1 d1 a2 b2 c2 a3 b3 a4 | 4 | 29,889 |
| `corner+block` | 10 | a1 c1 d1 e1 f1 h1 c2 d2 e2 f2 | 4 | 29,646 |
| `cross` | 10 | a1 b2 c3 d4 b1 c2 d3 a2 b3 c4 | 4 | 30,618 |
| `edge+y` | 10 | c2 a1–h1 f2 | 4 | 29,646 |
| `center10` | 10 | c2 d2 e2 f2 c3 d3 e3 f3 d4 e4 | 4 | 29,646 |
| `fish` | 10 | a1 b1 a2 b2 c2 d2 b3 c3 b4 d4 | 4 | 30,618 |
| `anvil` | 10 | c6 d6 d7 d8 c8 f8 e8 e7 e6 f6 | 4 | 29,646 |
| **Patterns + mobility** | | | **64** (+2D) | **319,950** (+352 stored: 96 1D + 256 coarse 2D) |

The earlier `plus15` set (Stello 2.0–4.0, 62 features / 233,676 folded weights per stage) and `classic11` (46 features) remain defined alongside `egaroucid16`; the worked examples and stage/pattern diagrams below show the `plus15 × 10` format from those versions.

![Fifteen small boards, a1 at the top left, each with the squares of one pattern of the Stello 2.0–4.0 plus15 set: rows 2, 3 and 4; the diagonals of 4 to 8 squares; the edge with both X-squares; the 2 × 5 corner; the 3 × 3 corner (green, the classic11 set); and Egaroucid's triangle, corner + block, cross and edge + y (orange). Under each board: its squares, its places and its weights per stage.](images/stello2-patterns.svg)

### Stages

A pattern is worth different amounts at different times in the game. A disc on an edge can be a weakness early and a strength late. So every pattern has its own weights in each **stage**: a range of the number of discs on the board. Stello 7.0 uses **60 single-disc stages** (`stage_of(discs) = clamp(discs - 5, 0, 59)`, discs `0..5` → stage `0`, ..., disc `64` → stage `59`), trained in `P5.1` with `--min-discs 11 --parity-mode post --parity-shrink 50 --parity-multihop on` so odd and even Othello parities are never mixed ([evolution 15](stello-evolution/15-stello-6-0-bugs-speed-threads-search-eval-and-book.md), [evolution 16](stello-evolution/16-stello-7-0-speed-search-eval-ggs-book-and-matches.md)). The earlier 10-stage `plus15` layout (`even_stages(10)`) is illustrated below:

![A bar from 4 to 64 discs cut into 10 stages (the Stello 2.0–4.0 plus15 × 10 layout): 4–10, 11–16, 17–22, 23–28, 29–34, 35–40, 41–46, 47–52, 53–58 and 59–64 discs. Stage 4 trains on 27–36 discs. Stage 0 is grey: it is a copy of stage 1.](images/stello2-stages.svg)

`EvalWeights::even_stages(stages)` cuts 4 to 64 discs into equal parts:

$$s(n) = \min\left(\max\left(\left\lfloor \frac{(n - 4) \cdot \text{stages}}{61} \right\rfloor, 0\right), \text{stages} - 1\right)$$

### `EvalWeights`

`EvalWeights` in [eval/weights.hpp](../Stello.Cpp/src/eval/weights.hpp) holds a complete evaluation (C#'s [EvalWeights.cs](../Stello.Net/Stello.Engine/Evaluation/EvalWeights.cs) has the same members in PascalCase):

| Member | Contents |
|---|---|
| `set()` | The `PatternSet` (`stello16` in Stello 6.0–7.0; `egaroucid16` in Stello 5.0) |
| `stages()` | The number of stages (`60` in Stello 5.0–7.0) |
| `stage_of(discs)` | The stage of each disc count 0–64 |
| `units_per_disc()` | The unit of the weights: `16` in Stello 5.0–7.0 (weights are in 1/16 disc) |
| `has_mobility()` / `has_mobility_2d()` | Whether legal-mobility weights (`v3`: 96 independent; `v4`: 96 + 256 coarse 2D residuals expanded to `48 × 48`) are present (`true` in Stello 6.0–7.0) |
| `packed_weights_for_discs(discs)` | Parity-paired `int32_t` weights (`lo` = even stage, `hi` = odd stage with `swap12` baked in); `stage_weights_copy(stage)` unpacks a copy for tests (C# has `StageWeights(stage)`) |
| `packed_vpaddw_safe()` | Whether weights fit safely in 16-bit `VPADDW` SIMD lanes without overflow |
| `stage_mobility_weights(stage)` / `mobility_bonus(...)` / `coarse_mob_bin(m)` | `96` 1D `int16_t` weights plus `48 × 48` expanded joint 2D legal-mobility lookup (`mobility_bonus_for_discs`) |
| `built_in()` | The built-in evaluation, unpacked once per process (`eval/gzip.cpp`) |

## Algorithm

### Evaluating a position

`EvalWeights::evaluate(own, opponent)` takes the bitboards of the side to move and of the opponent:

```mermaid
flowchart TD
    Start["evaluate(own, opponent)"] --> Stage["stage = stage_of(number of discs)"]
    Stage --> Path{"BMI2 pext fast on this processor?<br/>(cpu::fast_pext)"}
    Path -- "yes" --> Pext["For each of the 64 features:<br/>pext gathers its squares,<br/>a table gives the base-3 digits"]
    Path -- "no (and WebAssembly)" --> Parts["For each of the 64 features:<br/>its parts by mask, multiplication and shift,<br/>a table per part gives the digits"]
    Pext --> Sum["sum_weights_packed over parity_ptrs_[discs]"]
    Parts --> Sum
    Sum --> Mob["+ mobility_bonus(stage, own_mob, opp_mob)"]
    Mob --> Result["Result in 1/16 disc"]
```

As a formula, with $f$ running over the 64 features of `stello16`:

$$E(p) = \sum_{f=1}^{64} w_{s(n)}\big[o_f + i_f(p)\big] + M_{s(n)}(m_{\text{own}}, m_{\text{opp}})$$

where $i_f(p)$ is the index of feature $f$ in position $p$, $o_f$ is the offset of its pattern in the table, $s(n)$ is the stage, and $M_{s(n)}$ is the joint 2D legal-mobility bonus (`STELLOEV` v4). `PatternSet::sum_weights_packed` reads each index and adds its weight in one loop. `PatternSet::indices` writes the table positions into a list instead; the tests use it, and C#'s `EvalWeights.Evaluate` adds up what `PatternSet.Indices` writes.

### Reading an index fast

`PatternShape::index(own, opponent)` reads a pattern in its canonical place without a loop over its squares. The constructor (`PatternShape::new`, with `make_parts`) splits the squares into **parts**:

- **One row:** the squares of a row are in one byte of the bitboard. A mask and a shift get them.
- **One diagonal:** if all squares lie on one diagonal, a multiplication by `0x0101_0101_0101_0101` gathers them into the top byte. A diagonal has one square in each column, and each square lands on the bit of its column, so there are no carries.
- **Anything else** is read in parts, one per row. `edge+2x` has two parts: row 1, and b2 + g2 in row 2.

For each part a table `digits` of 256 entries turns the byte into the base-3 digits of its squares. The index is then

$$i = \sum_{\text{parts}} \texttt{digits}[\text{own byte}] + 2 \cdot \texttt{digits}[\text{opponent byte}]$$

The constructor checks for every part that each square lands on its own bit and that no subset of squares makes a carry; otherwise it panics (C# throws). `slow_index` reads the squares one by one, for tests.

### Reading the features in the engine

Reading the canonical squares of a turned position costs the turns: up to 8 symmetries of both bitboards for every evaluation. The engine's evaluation skips them. When a `PatternSet` is made, `Direct::new` works out, for each of the 64 features, which square of the untouched position lands on each square of the pattern, and builds its reading for that set of squares. There are two ways to read it, and both give exactly the indices above:

- **Portable** (`Direct::sum_portable`, the code WebAssembly runs): the feature's squares are split into parts (`direct_groups`), either one part per column or parts of squares that are all in different columns, whichever gives fewer. A part in one row is read with a shift; squares in different columns are gathered into the top byte with one multiplication by `0x0101_0101_0101_0101` (each lands on the bit of its column, without carries); a column is gathered with another multiplier (`line_extraction`, which checks every subset for carries). As before, a 256-entry table per part turns the byte into base-3 digits; features with the same table share it.
- **BMI2** (`Direct::sum_pext`, x86-64 only): one `pext` instruction per side gathers all squares of the feature in board order, and a table of $2^n$ entries for its $n$ squares turns them into the base-3 digits. That is two instructions and two table reads per feature.

`cpu::fast_pext` chooses once, at run time, because the shipped libraries are built for plain x86-64: `pext` is used when the processor has BMI2 and is not an AMD or Hygon processor before family 19h (Zen 3), which run `pext` in microcode at dozens of cycles. `cpu::set_portable_only` (or `cpu::set_forced_tier(CpuTier::Portable)`) keeps the portable code on any processor, for checks (`stello-cpp … --cpu portable`). When the two ways were added, the midgame benchmark at depth 10 went from 0.84 s to 0.49 s with `pext`, and to 0.70 s with the portable reading alone ([the speed pass](../Plans/making-stello-3-findings.md#phase-2-part-2-the-speed-pass-2026-11-02-8220705); [evolution 10](stello-evolution/10-phases-0-4-the-engine-in-rust.md)).

### Incremental pattern indices in search (`PatternState`)

While `EvalWeights::evaluate` still reads indices from scratch (`Direct::sum_pext` with BMI2 `pext`, or `Direct::sum_portable`), Stello 6.0–7.0's midgame search keeps a single ternary `alignas(32)` `PatternState` ([patterns.hpp](../Stello.Cpp/src/eval/patterns.hpp#L150)) along the tree instead of recomputing all 64 indices from the bitboards at every leaf:

- `PatternState` holds **one ternary array** `alignas(32) std::array<uint16_t, 64> features{}` (`4 × ymm`, 128 B) with baked bucket sub-table offsets. Even-disc and odd-disc stages are packed into `int32_t` pairs (`lo` = even stage, `hi` = odd stage with `swap12` baked in), so a move adds `+delta` / `-delta` (even-disc mover) or `+2*delta` / `+delta` (odd-disc mover), and a pass costs zero index work.
- In Stello 7.0, squares within each shape are **centre-distance permuted** (`(2r-7)^2 + (2c-7)^2`, `perm_squares_`) for cache locality, and precomputed `slot_deltas_` (`square_deltas(square)`), `slot_sparse_deltas_`, and `slot_square_masks_` update `PatternState` across a move.
- At `look == 0` leaves and in `search_inc_deep` (`Kernel<CpuTier>::eval_after_move_score_bounded`, using `raw_skip_threshold`, `sum_eval_after_move`, `sum_eval_state`, `advance_eval_state`), **`V3`/`V4`** use **`VPGATHERDD` + `VPADDW`** (`sum_gather_avx2_vpaddw_stello16` with `SP01` `FIXED_STELLO16_SLOT_OFFSETS` folded into direct VSIB `disp32` displacements when `has_fixed_stello16_layout() && packed_vpaddw_safe()`). **`Portable`** and **WASM `-msimd128`** use 4-way unrolled scalar loads (`sum_flat_scalar` / `sum_local_wasm`), plus `SiblingBaseline` delta evaluation on non-WASM `Portable` (`init_sibling_baseline` / `sum_weights_sibling_delta`). Every path adds `mobility_bonus_for_discs(child_discs, opponent_moves, own_moves)` (clamped to `0..47`).

### Where the weights come from

Stello 7.0 ships the `P5.1` linear `stello16` + 2D mobility model (`p51-s16-t3pure-k50mh`), trained by [Stello.Trainer](../Stello.Net/tools/Stello.Trainer) on `10M/d` background games + `237.45M` Tier 2 + `16.61M` Tier 3+ (`d16 / <= 21e`) deep-minimax samples (`--min-discs 11 --mobility 2d --parity-mode post --parity-shrink 50 --parity-multihop on`, [evolution 16](stello-evolution/16-stello-7-0-speed-search-eval-ggs-book-and-matches.md)). On untouched opening-family-disjoint `Split.Test`, Stello 7.0 achieves **`3.5548` MAE / `4.8037` RMSE** (improving `Rare <10` MAE from `5.2521` to `4.8260`, vs Stello 6.0's `3.5655 / 4.8154`). The training data is not in the repository; the upstream Egaroucid training sources are credited in [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md).

### The file

C#'s `EvalWeights.Write` / `EvalWeights.Read` and C++'s `EvalWeights::read` handle `STELLOEV` formats v2, v3 (independent own/opponent mobility), and **v4** (single-lookup `48 × 48` 2D joint mobility built from 96 base weights + 256 coarse `16 × 16` i16 residuals per stage). Inside the gzip stream, all numbers are little-endian:

| Part | Contents |
|---|---|
| Magic & version | `STELLOEV`, u16 version (`4` in Stello 6.0–7.0; `3` independent mobility; `2` without mobility) |
| Pattern set & stages | u8 length + ASCII name (`stello16`), u8 stages (`60`), 65 × u8 `stage_of`, u16 `units_per_disc` (`16`) |
| Pattern weights | For each stage: one i16 per representative minus the stage before, split into all low bytes then all high bytes |
| Mobility weights (v3/v4) | For each stage: `96` i16 (`48` own + `48` opponent), plus in v4 `256` i16 coarse `(omBin, pmBin)` residuals delta-encoded in the same low/high byte layout |

Compressed with gzip, [Stello.Net/Book/stello-eval.bin](../Stello.Net/Book/stello-eval.bin) is **`9,154,938` bytes**, embedded into `stello_engine.dll` (`embed_eval.cmake`) and both WebAssembly packages. `EvalWeights::built_in` inflates it once per process using the self-contained RFC 1951/1952 decompressor in [eval/gzip.cpp](../Stello.Cpp/src/eval/gzip.cpp).

## Worked examples (`plus15` format illustration)

The values below illustrate the `STELLOEV` v2 `plus15 × 10` format from Stello 2.0–4.0 (`Data` / `Stello.Engine.V2`).

### Reading one feature

After the 30 moves `c4 c5 d6 e7 c6 d3 c2 b4 c3 b6 e6 c1 b1 d2 c7 b3 a2 a1 b5 a5 a3 e3 a7 d8 d1 b2 f3 f5 f8 a4` (a random game), Black is to move (X = Black, O = White, row 1 at the top):

```text
OOOX----
OOOX----
OOOOXX--
OOXXO---
OOXXOO--
-OXXO---
X-O-X---
---O-X--
```

Take the feature `edge+2x` in its canonical place (symmetry 0): a1–h1, b2, g2. Own is Black, the side to move. It is read in two parts:

| Part | Squares | Own byte (Black) | Opponent byte (White) | digits[own] + 2 × digits[opponent] |
|---|---|---|---|---:|
| Row 1 | a1–h1 (digits 0–7) | d1: bit 3 | a1, b1, c1: bits 0–2 | $3^3 + 2 \cdot (1 + 3 + 9) = 53$ |
| Row 2 | b2, g2 (digits 8, 9) | none | b2: bit 1 | $0 + 2 \cdot 3^8 = 13{,}122$ |

The index is $53 + 13{,}122 = 13{,}175$. Stage 4 (34 discs) gives this filling the weight −28, that is −3.5 discs: White's corner and its edge are bad for Black.

### A midgame position

The whole evaluation of the same position adds up 62 weights of stage 4. Per pattern, summed over its places:

| Pattern | Places | Sum (1/8 disc) | Discs |
|---|---:|---:|---:|
| `row2`, `row3`, `row4` | 12 | −13 + 17 − 2 = +2 | +0.25 |
| `diagonal4` … `diagonal8` | 18 | 1 − 28 + 3 + 21 − 20 = −23 | −2.88 |
| `edge+2x` | 4 | −53 | −6.63 |
| `corner2x5` | 8 | −108 | −13.50 |
| `corner3x3` | 4 | −54 | −6.75 |
| `triangle` | 4 | −46 | −5.75 |
| `corner+block` | 4 | −36 | −4.50 |
| `cross` | 4 | −24 | −3.00 |
| `edge+y` | 4 | −32 | −4.00 |
| **Total** | **62** | **−374** | **−46.75** |

`pattern_score` gives $-374 \cdot 100 / 8 = -4675$. The evaluation expects Black to lose by about 47 discs. Almost all of it comes from the corner and edge patterns around White's a1. The largest single weight is the `corner2x5` feature turned by symmetry 4 (a1–a5 and b1–b5): all ten squares are White's, index $3^{10} - 1 = 59{,}048$, weight −41 (−5.1 discs).

A 1-ply search evaluates the position after each of Black's 8 moves for White and negates it. The children have 35 discs, so they use the weights of stage 5:

| Black's move | e2 | c8 | f7 | f4 | f6 | b8 | g5 | a6 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Score (1/100 disc) | −3112 | −3925 | −4050 | −4150 | −4187 | −4212 | −4750 | −4762 |

### The same score for symmetric positions

From the start position, Black's four first moves d3, c4, f5 and e6 give positions that are turned copies of each other. The same squares are then read in other places, so the 62 features find the same weights, and all four score the same: +437 for White (35/8 disc). The test `FoldedWeights_GiveTheSameSumForAllSymmetricPositions` checks this property for random positions. The number itself means little: with 5 discs these positions are in stage 0, a copy of stage 1 (11–16 discs), and the opening book plays them anyway.

## Design notes

- **Pattern + joint 2D mobility, learned not hand-made.** Stello 7.0's `P5.1` evaluation learns the 64 pattern features of `stello16` together with a single-lookup `48 × 48` 2D legal-mobility table (`STELLOEV` v4) across 60 single-disc stages, cutting disjoint `Split.Test` MAE to **`3.5548`** ([evolution 15](stello-evolution/15-stello-6-0-bugs-speed-threads-search-eval-and-book.md), [evolution 16](stello-evolution/16-stello-7-0-speed-search-eval-ggs-book-and-matches.md)).
- **Shared weights.** Because all places of a pattern use one table, each weight learns from four times as many examples, and the evaluation is symmetric by construction: a position and its mirror images always get the same score.
- **Side to move, not colour.** The digits are own and opponent's discs, so one table serves Black and White.
- **Ternary `PatternState` in search (`VPADDW`), `EvalWeights::evaluate` as reference.** Stello 6.0–7.0 maintain a single ternary `uint16_t features[64]` state (`4 × ymm`) with baked sub-table offsets and centre-distance square permutation, evaluated via `VPGATHERDD` + `VPADDW` (with `SP01` fixed-offset VSIB gather folding) on AVX2/EVEX x64 or `<wasm_simd128.h>` in the browser. `EvalWeights::evaluate` remains as the exact reference checked by `parity_incremental_eval`.
- **Size vs accuracy trade-off.** Moving from `plus15 × 10` (`0.99 MB`) through `egaroucid16 + mobility × 60` (`8.89 MB`) and `stello16` Tier 2 (`8,921,653` B) to `P5.1` (`9,154,938` B) keeps the same linear evaluation structure while cutting `Rare <10` error markedly.

## Where in the code

| File | Main members |
|---|---|
| [eval/patterns.hpp](../Stello.Cpp/src/eval/patterns.hpp), [patterns.cpp](../Stello.Cpp/src/eval/patterns.cpp), [patterns_bmi2.cpp](../Stello.Cpp/src/eval/patterns_bmi2.cpp) | `PatternShape`, `PatternSet` (`classic11`, `plus15`, `egaroucid16`, `stello16`, `stello17`), `Direct` (`sum_portable`, `sum_pext`), `PatternState`, `SiblingBaseline`, `FIXED_STELLO16_SLOT_OFFSETS`, `perm_squares_`, `slot_deltas_`, WASM `-msimd128` SIMD |
| [search/eval_avx2_detail.hpp](../Stello.Cpp/src/search/eval_avx2_detail.hpp), [search/search_v3.cpp](../Stello.Cpp/src/search/search_v3.cpp), [search/search_v4.cpp](../Stello.Cpp/src/search/search_v4.cpp), [search/kernel.hpp](../Stello.Cpp/src/search/kernel.hpp) | `eval_state_of_avx2`, `advance_eval_state_avx2`, `sum_eval_state_avx2`, `sum_eval_after_move_avx2`, `sum_gather_avx2_vpaddw_stello16`, `eval_after_move_score_bounded` |
| [eval/eval.hpp](../Stello.Cpp/src/eval/eval.hpp), [eval/weights.hpp](../Stello.Cpp/src/eval/weights.hpp), [weights.cpp](../Stello.Cpp/src/eval/weights.cpp), [gzip.cpp](../Stello.Cpp/src/eval/gzip.cpp) | `pattern_score`, `clamp_pattern_score`, `raw_skip_threshold`, `disc_score`, `EvalWeights` (`evaluate`, `mobility_bonus`, `stage_of`, `units_per_disc`, `has_mobility`, `has_mobility_2d`, `packed_vpaddw_safe`, `packed_weights_for_discs`, `coarse_mob_bin`, `built_in`, `read`), `STELLOEV` v2/v3/v4 reader |
| C#: [Patterns.cs](../Stello.Net/Stello.Engine/Evaluation/Patterns.cs), [Symmetry.cs](../Stello.Net/Stello.Engine/Evaluation/Symmetry.cs), [EvalWeights.cs](../Stello.Net/Stello.Engine/Evaluation/EvalWeights.cs) | `PatternSet.Stello16` / `Stello17` / `Egaroucid16`, `EvalWeights` (`HasMobility`, `HasMobility2D`, `CoarseMobBin`, `Read`/`Write` v4) for `Stello.Trainer` and `Stello.Benchmark` |
| [stello-eval.bin](../Stello.Net/Book/stello-eval.bin) | The built-in Stello 7.0 `P5.1` weights (`9,154,938` B gzip, `STELLOEV` v4 `stello16`) |
| [Stello.Trainer](../Stello.Net/tools/Stello.Trainer) | The trainer that made the file (`--min-discs 11`, `--mobility 2d`, `--parity-mode post`, `--parity-shrink 50`, `--parity-multihop on`) |
| Preserved: [Stello.Engine.V2/Evaluation](../Stello.Net/Stello.Engine.V2/Evaluation), [Stello.Rust/stello-core/src/eval](../Stello.Rust/stello-core/src/eval) | Frozen `plus15 × 10` evaluation for `engine=stello-v2` and `engine=stello-v3` |

## Tests

[PatternTests.cs](../Stello.Net/Stello.Engine.Tests/PatternTests.cs), on the C# evaluation:

- symmetries 1, 2 and 4 map the squares as documented, and turning a whole bitboard equals turning it square by square;
- `classic11` (46 features), `plus15` (62), `egaroucid16` (64), and `stello16` (64) have the expected places and folded sizes;
- for every set, `Index` equals `SlowIndex` for random positions in all 8 symmetries, and random folded weights give identical sums across symmetric copies;
- `STELLOEV` v2, v3, and v4 round-trips (`EvalWeights_WriteAndRead_WithMobility2D_GiveTheSameEvaluation`, `Stello16_Has64Features_AndRoundTripsWithMobility2D`), and `Read` rejects invalid files.

[parity_tests.cpp](../Stello.Cpp/tests/parity_tests.cpp), on the C++20 evaluation:

- `patterns_fast_and_direct_match_slow`, `eval_weights_and_gzip_errors`, `parity_positions_auto_and_portable`, `parity_pattern_sets`, `eval_raw_skip_threshold_exact`, `parity_incremental_eval`, and `permuted_pattern_weights_parity_and_roundtrip`.

Once, when the evaluation was ported, C# and Rust evaluated the whole test split of the training data, 9,973,199 positions, with identical checksums ([findings](../Plans/making-stello-3-findings.md#parity)). The search and endgame tests ([chapter 06](06-midgame-search.md), [chapter 08](08-endgame-solver.md)) use the built-in evaluation in real searches.

## Further reading

- [Writing an Othello program – Gunnar Andersson](http://radagast.se/othello/howto.html): the section "Position evaluation" describes pattern-based evaluation.
- [Logistello – Michael Buro](https://skatgame.net/mburo/log.html): the program that made trained pattern evaluations standard in Othello, and its papers.
- [Technical explanation – Egaroucid](https://www.egaroucid.nyanyan.dev/en/technology/explanation/): Egaroucid's pattern evaluation, where the four 10-square patterns come from.
- [Training data – Egaroucid](https://www.egaroucid.nyanyan.dev/en/technology/train-data/): the data the weights were trained on.
- Evolution history: [05 Evaluation](stello-evolution/05-phases-0-2-the-evaluation.md), [08 Search](stello-evolution/08-phase-5-the-search.md), [10 Rust](stello-evolution/10-phases-0-4-the-engine-in-rust.md), [14 Stello 5.0](stello-evolution/14-stello-5-0-speed-threads-search-and-book.md), [15 Stello 6.0](stello-evolution/15-stello-6-0-bugs-speed-threads-search-eval-and-book.md), and [16 Stello 7.0](stello-evolution/16-stello-7-0-speed-search-eval-ggs-book-and-matches.md).
- [Glossary](17-glossary.md) and [References](18-references.md).

---

Previous: [03 Rules and move generation](03-rules-and-move-generation.md) · Next: [05 Move ordering](05-move-ordering.md)
