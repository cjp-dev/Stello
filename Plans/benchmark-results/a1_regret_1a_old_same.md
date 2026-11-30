### eval-regret: `a1-1a-old-same.bin` (2026-11-30 06:50)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 4.120 | ± 0.326 | 41.26 % | Pairwise rank acc 77.34 % (51,285/66,308, 6,379 ties ignored) |
| `d = 1` | 4.120 | ± 0.326 | 41.26 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.694 | ± 0.229 | 48.50 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 2.018 | ± 0.187 | 54.82 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 4.4736, RMSE 6.0816, Close(|y|<=16) MAE 3.9972, Blowout(|y|>=32) MAE 6.8030, |pred|>64: 0.15 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 4.647 | ± 0.848 | 48.33 % | Pairwise rank acc 76.38 % (10,576/13,846, 936 ties ignored) |
| `d = 1` | 4.647 | ± 0.848 | 48.33 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.533 | ± 0.507 | 59.33 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 2.373 | ± 0.501 | 62.33 % | Full-width child minimax (`selective=off`) |

