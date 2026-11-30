### eval-regret: `a2-2b-pass2-pp2.bin` (2026-11-30 18:17)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.529 | ± 0.213 | 48.44 % | Pairwise rank acc 83.66 % (55,475/66,308, 6,379 ties ignored) |
| `d = 1` | 2.529 | ± 0.213 | 48.44 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.795 | ± 0.162 | 55.28 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.533 | ± 0.154 | 59.67 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.7036, RMSE 4.9594, Close(|y|<=16) MAE 3.4742, Blowout(|y|>=32) MAE 4.7067, |pred|>64: 0.35 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.493 | ± 0.475 | 59.33 % | Pairwise rank acc 83.94 % (11,622/13,846, 936 ties ignored) |
| `d = 1` | 2.493 | ± 0.475 | 59.33 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.000 | ± 0.411 | 64.33 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.827 | ± 0.377 | 65.00 % | Full-width child minimax (`selective=off`) |

