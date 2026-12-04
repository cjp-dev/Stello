### eval-regret: `t2-a2-blended10m-w8-k15.bin` (2026-12-04 01:10)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.318 | ± 0.205 | 51.76 % | Pairwise rank acc 84.55 % (56,062/66,308, 6,379 ties ignored) |
| `d = 1` | 2.318 | ± 0.205 | 51.76 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.694 | ± 0.158 | 56.81 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.363 | ± 0.135 | 60.86 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.5705, RMSE 4.8277, Close(|y|<=16) MAE 3.3341, Blowout(|y|>=32) MAE 4.6009, |pred|>64: 0.32 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.413 | ± 0.462 | 61.33 % | Pairwise rank acc 84.54 % (11,705/13,846, 936 ties ignored) |
| `d = 1` | 2.413 | ± 0.462 | 61.33 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.087 | ± 0.442 | 64.33 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.593 | ± 0.366 | 68.67 % | Full-width child minimax (`selective=off`) |

