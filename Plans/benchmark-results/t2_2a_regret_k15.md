### eval-regret: `t2-a2-standalone-k15.bin` (2026-12-03 19:51)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.334 | ± 0.209 | 51.69 % | Pairwise rank acc 84.48 % (56,018/66,308, 6,379 ties ignored) |
| `d = 1` | 2.334 | ± 0.209 | 51.69 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.642 | ± 0.156 | 57.21 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.350 | ± 0.133 | 60.93 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.5911, RMSE 4.8664, Close(|y|<=16) MAE 3.3397, Blowout(|y|>=32) MAE 4.6846, |pred|>64: 0.33 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.473 | ± 0.469 | 61.00 % | Pairwise rank acc 84.85 % (11,749/13,846, 936 ties ignored) |
| `d = 1` | 2.473 | ± 0.469 | 61.00 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.033 | ± 0.432 | 64.67 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.573 | ± 0.360 | 70.00 % | Full-width child minimax (`selective=off`) |

