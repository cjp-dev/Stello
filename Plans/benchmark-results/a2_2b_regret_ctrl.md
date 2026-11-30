### eval-regret: `a2-ctrl-2m-full.bin` (2026-11-30 18:17)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.515 | ± 0.213 | 48.84 % | Pairwise rank acc 83.71 % (55,505/66,308, 6,379 ties ignored) |
| `d = 1` | 2.515 | ± 0.213 | 48.84 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.775 | ± 0.161 | 55.55 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.540 | ± 0.154 | 59.34 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.7061, RMSE 4.9650, Close(|y|<=16) MAE 3.4753, Blowout(|y|>=32) MAE 4.7191, |pred|>64: 0.35 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.587 | ± 0.489 | 58.67 % | Pairwise rank acc 83.97 % (11,627/13,846, 936 ties ignored) |
| `d = 1` | 2.587 | ± 0.489 | 58.67 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.027 | ± 0.415 | 64.33 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.940 | ± 0.418 | 64.67 % | Full-width child minimax (`selective=off`) |

