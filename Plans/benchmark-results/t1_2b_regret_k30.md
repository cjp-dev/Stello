### eval-regret: `t1-a2-blended-k30.bin` (2026-12-02 04:00)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.330 | ± 0.208 | 51.10 % | Pairwise rank acc 84.47 % (56,009/66,308, 6,379 ties ignored) |
| `d = 1` | 2.330 | ± 0.208 | 51.10 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.635 | ± 0.157 | 57.61 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.430 | ± 0.145 | 61.06 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.5976, RMSE 4.8705, Close(|y|<=16) MAE 3.3574, Blowout(|y|>=32) MAE 4.6610, |pred|>64: 0.33 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.327 | ± 0.457 | 62.00 % | Pairwise rank acc 84.53 % (11,704/13,846, 936 ties ignored) |
| `d = 1` | 2.327 | ± 0.457 | 62.00 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.027 | ± 0.425 | 65.00 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.613 | ± 0.358 | 68.33 % | Full-width child minimax (`selective=off`) |

