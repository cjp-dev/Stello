### eval-regret: `a1-blend-2m-w4.bin` (2026-11-30 07:13)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.701 | ± 0.234 | 47.51 % | Pairwise rank acc 83.01 % (55,043/66,308, 6,379 ties ignored) |
| `d = 1` | 2.701 | ± 0.234 | 47.51 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.840 | ± 0.171 | 55.28 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.589 | ± 0.160 | 59.40 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.6905, RMSE 4.9497, Close(|y|<=16) MAE 3.4504, Blowout(|y|>=32) MAE 4.7677, |pred|>64: 0.29 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.820 | ± 0.558 | 58.67 % | Pairwise rank acc 83.08 % (11,503/13,846, 936 ties ignored) |
| `d = 1` | 2.820 | ± 0.558 | 58.67 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.207 | ± 0.446 | 63.00 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.847 | ± 0.381 | 64.67 % | Full-width child minimax (`selective=off`) |

