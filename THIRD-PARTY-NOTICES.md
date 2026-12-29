# Third-party notices

Stello is licensed under the GNU General Public License version 3 only (GPL-3.0-only); see [LICENSE](LICENSE). This file lists the work by others that Stello uses, ports or learns from.

## Egaroucid

- **Author:** Takuto Yamana
- **Links:** [website](https://www.egaroucid.nyanyan.dev/en/), [GitHub](https://github.com/Nyanyan/Egaroucid)
- **Licence:** GPL-3.0-or-later. Stello uses it under GPL version 3.

What Stello takes from it:
- **The engine port (until Stello 7.0).** `Stello.Net/Egaroucid.Engine` was a C# port of the Egaroucid engine, used by the tools and tests to compare engines. It was removed after version 7.0 and is still in the [`v7.0` tag](https://github.com/cjp-dev/Stello/tree/v7.0/Stello.Net/Egaroucid.Engine), where each ported file names its C++ original and carries its licence header.
- **Stello 2's endgame solver.** `Stello.Net/Stello.Engine/Endgame/` adapts Egaroucid's endgame search of the last 13 empty squares, its stable-disc calculation and its move-ordering weights, through the port. Each file names its C++ original.
- **Match opponent.** `Stello.Net/tools/Egaroucid.Runner` builds a runner from a local copy of Egaroucid 8.0.0, for matches and for checking training labels. Egaroucid's source, weights and other files are not included in this repository.
- **Ideas and methods.** Some come from its source code and its technology pages.

## Egaroucid training data

- **Author:** Takuto Yamana
- **Link:** [training data](https://www.egaroucid.nyanyan.dev/en/technology/train-data/)

Stello 2's evaluation, `Stello.Net/Book/stello-eval.bin`, was trained on this data by `Stello.Net/tools/Stello.Trainer`. The file holds only the trained pattern weights, not the data. The trainer also uses the data to measure how accurate an evaluation is. The data's terms forbid redistribution, so it is not part of this repository. As the terms ask: *Stello used Egaroucid's self-play data for training and testing its Othello AI.*

## Edax

- **Author:** Richard Delorme
- **Link:** [GitHub](https://github.com/abulmo/edax-reversi)
- **Licence:** GPL-3.0

Stello uses ideas from Edax's bitboard move generation and endgame search (described in [docs](docs/README.md), chapters 03 and 08). The FFO test positions in `Stello.Net/tools/Stello.Benchmark/Data/ffo-40-59.txt` were taken from Edax's `problem/fforum-40-59.obf`.

## FFO endgame test positions

The test positions #40–#59 come from the Fédération Française d'Othello (FForum). They are published at [radagast.se/othello/ffotest.html](http://radagast.se/othello/ffotest.html).
