### eval-regret: `a1-1a-new-same.bin` (2026-11-30 06:51)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 3.598 | ± 0.290 | 43.46 % | Pairwise rank acc 79.00 % (52,381/66,308, 6,379 ties ignored) |
| `d = 1` | 3.598 | ± 0.290 | 43.46 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.502 | ± 0.219 | 51.30 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.887 | ± 0.178 | 57.08 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 4.1846, RMSE 5.7691, Close(|y|<=16) MAE 3.6615, Blowout(|y|>=32) MAE 6.5627, |pred|>64: 0.15 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 4.287 | ± 0.803 | 49.33 % | Pairwise rank acc 77.42 % (10,720/13,846, 936 ties ignored) |
| `d = 1` | 4.287 | ± 0.803 | 49.33 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.320 | ± 0.480 | 61.67 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 2.280 | ± 0.479 | 62.33 % | Full-width child minimax (`selective=off`) |

