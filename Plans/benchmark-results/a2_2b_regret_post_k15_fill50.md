### eval-regret: `a2-2b-post-k15-fill50.bin` (2026-11-30 18:17)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.516 | ± 0.213 | 48.84 % | Pairwise rank acc 83.70 % (55,500/66,308, 6,379 ties ignored) |
| `d = 1` | 2.516 | ± 0.213 | 48.84 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.770 | ± 0.162 | 55.88 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.500 | ± 0.150 | 59.67 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.6814, RMSE 4.9244, Close(|y|<=16) MAE 3.4574, Blowout(|y|>=32) MAE 4.6596, |pred|>64: 0.35 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.580 | ± 0.494 | 59.33 % | Pairwise rank acc 83.92 % (11,620/13,846, 936 ties ignored) |
| `d = 1` | 2.580 | ± 0.494 | 59.33 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.007 | ± 0.415 | 65.00 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.887 | ± 0.412 | 65.00 % | Full-width child minimax (`selective=off`) |

