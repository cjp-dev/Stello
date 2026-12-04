### eval-regret: `t2-a2-standalone-k0.bin` (2026-12-03 19:43)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.347 | ± 0.209 | 51.23 % | Pairwise rank acc 84.39 % (55,957/66,308, 6,379 ties ignored) |
| `d = 1` | 2.347 | ± 0.209 | 51.23 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.651 | ± 0.155 | 57.14 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.387 | ± 0.137 | 60.66 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.6024, RMSE 4.8843, Close(|y|<=16) MAE 3.3480, Blowout(|y|>=32) MAE 4.7061, |pred|>64: 0.33 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.447 | ± 0.469 | 61.67 % | Pairwise rank acc 84.79 % (11,740/13,846, 936 ties ignored) |
| `d = 1` | 2.447 | ± 0.469 | 61.67 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.027 | ± 0.421 | 64.33 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.627 | ± 0.379 | 70.00 % | Full-width child minimax (`selective=off`) |

