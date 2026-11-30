### eval-regret: `a1-1b_pw0.25.bin` (2026-11-30 08:06)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.616 | ± 0.222 | 48.57 % | Pairwise rank acc 83.51 % (55,375/66,308, 6,379 ties ignored) |
| `d = 1` | 2.616 | ± 0.222 | 48.57 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.805 | ± 0.167 | 55.42 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.564 | ± 0.154 | 58.60 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.7169, RMSE 4.9819, Close(|y|<=16) MAE 3.4835, Blowout(|y|>=32) MAE 4.7789, |pred|>64: 0.29 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.507 | ± 0.488 | 60.67 % | Pairwise rank acc 83.72 % (11,592/13,846, 936 ties ignored) |
| `d = 1` | 2.507 | ± 0.488 | 60.67 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.880 | ± 0.404 | 65.67 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 2.167 | ± 0.436 | 61.67 % | Full-width child minimax (`selective=off`) |

