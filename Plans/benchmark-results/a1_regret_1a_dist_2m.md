### eval-regret: `a1-1a_dist_2m.bin` (2026-11-30 07:52)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.635 | ± 0.224 | 48.37 % | Pairwise rank acc 83.50 % (55,364/66,308, 6,379 ties ignored) |
| `d = 1` | 2.635 | ± 0.224 | 48.37 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.814 | ± 0.167 | 55.15 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.567 | ± 0.155 | 58.74 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.7166, RMSE 4.9813, Close(|y|<=16) MAE 3.4831, Blowout(|y|>=32) MAE 4.7787, |pred|>64: 0.29 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.507 | ± 0.488 | 60.67 % | Pairwise rank acc 83.70 % (11,589/13,846, 936 ties ignored) |
| `d = 1` | 2.507 | ± 0.488 | 60.67 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.893 | ± 0.406 | 65.67 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 2.120 | ± 0.432 | 61.67 % | Full-width child minimax (`selective=off`) |

