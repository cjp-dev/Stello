### eval-regret: `t2-a2-blended10m-w8-k30.bin` (2026-12-04 01:18)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.315 | ± 0.205 | 51.83 % | Pairwise rank acc 84.54 % (56,055/66,308, 6,379 ties ignored) |
| `d = 1` | 2.315 | ± 0.205 | 51.83 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.681 | ± 0.158 | 56.94 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.351 | ± 0.135 | 61.20 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.5685, RMSE 4.8249, Close(|y|<=16) MAE 3.3329, Blowout(|y|>=32) MAE 4.5965, |pred|>64: 0.32 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.420 | ± 0.465 | 61.67 % | Pairwise rank acc 84.59 % (11,713/13,846, 936 ties ignored) |
| `d = 1` | 2.420 | ± 0.465 | 61.67 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.087 | ± 0.442 | 64.33 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.593 | ± 0.366 | 68.67 % | Full-width child minimax (`selective=off`) |

