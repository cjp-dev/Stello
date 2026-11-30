### eval-regret: `a2-2b-post-k5.bin` (2026-11-30 18:17)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.488 | ± 0.210 | 49.04 % | Pairwise rank acc 83.72 % (55,510/66,308, 6,379 ties ignored) |
| `d = 1` | 2.488 | ± 0.210 | 49.04 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.780 | ± 0.163 | 55.61 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.494 | ± 0.150 | 59.93 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.6927, RMSE 4.9402, Close(|y|<=16) MAE 3.4659, Blowout(|y|>=32) MAE 4.6800, |pred|>64: 0.35 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.540 | ± 0.483 | 59.33 % | Pairwise rank acc 83.94 % (11,622/13,846, 936 ties ignored) |
| `d = 1` | 2.540 | ± 0.483 | 59.33 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.020 | ± 0.411 | 64.00 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.833 | ± 0.410 | 66.00 % | Full-width child minimax (`selective=off`) |

