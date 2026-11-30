### eval-regret: `a1-winner-10m-full.bin` (2026-11-30 11:57)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.494 | ± 0.209 | 48.90 % | Pairwise rank acc 83.80 % (55,565/66,308, 6,379 ties ignored) |
| `d = 1` | 2.494 | ± 0.209 | 48.90 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.751 | ± 0.161 | 55.81 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.482 | ± 0.149 | 59.93 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.6430, RMSE 4.8773, Close(|y|<=16) MAE 3.4241, Blowout(|y|>=32) MAE 4.6291, |pred|>64: 0.31 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.560 | ± 0.477 | 58.33 % | Pairwise rank acc 84.00 % (11,630/13,846, 936 ties ignored) |
| `d = 1` | 2.560 | ± 0.477 | 58.33 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.280 | ± 0.461 | 62.67 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.707 | ± 0.351 | 66.00 % | Full-width child minimax (`selective=off`) |

