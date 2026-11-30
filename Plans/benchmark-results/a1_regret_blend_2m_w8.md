### eval-regret: `a1-blend-2m-w8.bin` (2026-11-30 07:26)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.747 | ± 0.237 | 47.44 % | Pairwise rank acc 82.96 % (55,006/66,308, 6,379 ties ignored) |
| `d = 1` | 2.747 | ± 0.237 | 47.44 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.863 | ± 0.176 | 55.22 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.639 | ± 0.162 | 58.60 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.6866, RMSE 4.9557, Close(|y|<=16) MAE 3.4317, Blowout(|y|>=32) MAE 4.8099, |pred|>64: 0.29 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.813 | ± 0.558 | 59.00 % | Pairwise rank acc 83.13 % (11,510/13,846, 936 ties ignored) |
| `d = 1` | 2.813 | ± 0.558 | 59.00 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.120 | ± 0.429 | 63.33 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.873 | ± 0.416 | 66.67 % | Full-width child minimax (`selective=off`) |

