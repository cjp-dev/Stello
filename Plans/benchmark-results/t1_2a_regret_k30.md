### eval-regret: `t1-a2-standalone-k30.bin` (2026-12-02 04:00)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.458 | ± 0.214 | 49.90 % | Pairwise rank acc 84.39 % (55,958/66,308, 6,379 ties ignored) |
| `d = 1` | 2.458 | ± 0.214 | 49.90 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.654 | ± 0.160 | 57.34 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.465 | ± 0.148 | 60.73 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.6314, RMSE 4.9337, Close(|y|<=16) MAE 3.3704, Blowout(|y|>=32) MAE 4.7850, |pred|>64: 0.32 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.227 | ± 0.418 | 61.00 % | Pairwise rank acc 84.58 % (11,711/13,846, 936 ties ignored) |
| `d = 1` | 2.227 | ± 0.418 | 61.00 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.087 | ± 0.430 | 63.67 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.653 | ± 0.358 | 67.67 % | Full-width child minimax (`selective=off`) |

