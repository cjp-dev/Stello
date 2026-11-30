### eval-regret: `a1-blend-2m-w0.bin` (2026-11-30 07:00)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.644 | ± 0.222 | 47.91 % | Pairwise rank acc 82.81 % (54,909/66,308, 6,379 ties ignored) |
| `d = 1` | 2.644 | ± 0.222 | 47.91 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.862 | ± 0.172 | 54.55 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.570 | ± 0.155 | 59.60 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.7763, RMSE 5.0416, Close(|y|<=16) MAE 3.5538, Blowout(|y|>=32) MAE 4.8081, |pred|>64: 0.28 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 3.033 | ± 0.566 | 56.67 % | Pairwise rank acc 82.46 % (11,417/13,846, 936 ties ignored) |
| `d = 1` | 3.033 | ± 0.566 | 56.67 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.320 | ± 0.447 | 61.00 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 2.053 | ± 0.428 | 63.00 % | Full-width child minimax (`selective=off`) |

