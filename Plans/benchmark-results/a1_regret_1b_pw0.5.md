### eval-regret: `a1-1b_pw0.5.bin` (2026-11-30 08:20)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.647 | ± 0.225 | 48.44 % | Pairwise rank acc 83.50 % (55,368/66,308, 6,379 ties ignored) |
| `d = 1` | 2.647 | ± 0.225 | 48.44 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.824 | ± 0.168 | 55.15 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.557 | ± 0.154 | 58.74 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.7158, RMSE 4.9814, Close(|y|<=16) MAE 3.4821, Blowout(|y|>=32) MAE 4.7782, |pred|>64: 0.29 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.520 | ± 0.488 | 60.33 % | Pairwise rank acc 83.71 % (11,591/13,846, 936 ties ignored) |
| `d = 1` | 2.520 | ± 0.488 | 60.33 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.913 | ± 0.407 | 65.33 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 2.180 | ± 0.436 | 61.33 % | Full-width child minimax (`selective=off`) |

