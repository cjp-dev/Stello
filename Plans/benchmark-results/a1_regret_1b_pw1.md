### eval-regret: `a1-1b_pw1.bin` (2026-11-30 08:35)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.638 | ± 0.225 | 48.44 % | Pairwise rank acc 83.52 % (55,379/66,308, 6,379 ties ignored) |
| `d = 1` | 2.638 | ± 0.225 | 48.44 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.801 | ± 0.167 | 55.35 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.579 | ± 0.156 | 58.54 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.7179, RMSE 4.9836, Close(|y|<=16) MAE 3.4844, Blowout(|y|>=32) MAE 4.7801, |pred|>64: 0.29 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.520 | ± 0.488 | 60.33 % | Pairwise rank acc 83.75 % (11,596/13,846, 936 ties ignored) |
| `d = 1` | 2.520 | ± 0.488 | 60.33 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.913 | ± 0.407 | 65.33 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 2.133 | ± 0.433 | 62.00 % | Full-width child minimax (`selective=off`) |

