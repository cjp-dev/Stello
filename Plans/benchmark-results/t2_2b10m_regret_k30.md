### eval-regret: `t2-a2-blended10m-k30.bin` (2026-12-03 22:51)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.346 | ± 0.205 | 51.10 % | Pairwise rank acc 84.52 % (56,042/66,308, 6,379 ties ignored) |
| `d = 1` | 2.346 | ± 0.205 | 51.10 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.673 | ± 0.159 | 56.94 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.344 | ± 0.136 | 61.20 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.5655, RMSE 4.8154, Close(|y|<=16) MAE 3.3369, Blowout(|y|>=32) MAE 4.5741, |pred|>64: 0.33 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.413 | ± 0.466 | 61.33 % | Pairwise rank acc 84.57 % (11,709/13,846, 936 ties ignored) |
| `d = 1` | 2.413 | ± 0.466 | 61.33 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.093 | ± 0.444 | 64.33 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.427 | ± 0.318 | 70.33 % | Full-width child minimax (`selective=off`) |

