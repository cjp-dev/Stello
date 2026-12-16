### eval-regret: `p51-s16-t3pure-k30s1.bin` (2026-12-16 15:54)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.270 | ± 0.200 | 51.16 % | Pairwise rank acc 84.53 % (56,047/66,308, 6,379 ties ignored) |
| `d = 1` | 2.270 | ± 0.200 | 51.16 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.658 | ± 0.157 | 57.08 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.380 | ± 0.137 | 61.00 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.5577, RMSE 4.8081, Close(|y|<=16) MAE 3.3311, Blowout(|y|>=32) MAE 4.5362, |pred|>64: 0.44 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.380 | ± 0.452 | 61.67 % | Pairwise rank acc 84.58 % (11,711/13,846, 936 ties ignored) |
| `d = 1` | 2.380 | ± 0.452 | 61.67 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.160 | ± 0.447 | 64.00 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.487 | ± 0.340 | 70.67 % | Full-width child minimax (`selective=off`) |

