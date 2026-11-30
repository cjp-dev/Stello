### eval-regret: `a2-2b-post-k30.bin` (2026-11-30 18:17)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.497 | ± 0.212 | 48.97 % | Pairwise rank acc 83.72 % (55,516/66,308, 6,379 ties ignored) |
| `d = 1` | 2.497 | ± 0.212 | 48.97 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.771 | ± 0.165 | 55.95 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.472 | ± 0.148 | 60.07 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.6740, RMSE 4.9147, Close(|y|<=16) MAE 3.4510, Blowout(|y|>=32) MAE 4.6502, |pred|>64: 0.34 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.647 | ± 0.497 | 58.67 % | Pairwise rank acc 83.92 % (11,620/13,846, 936 ties ignored) |
| `d = 1` | 2.647 | ± 0.497 | 58.67 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.020 | ± 0.411 | 64.00 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.860 | ± 0.410 | 65.33 % | Full-width child minimax (`selective=off`) |

