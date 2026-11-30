### eval-regret: `a1-1c_float_u256.bin` (2026-11-30 08:35)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.599 | ± 0.218 | 48.31 % | Pairwise rank acc 83.63 % (55,452/66,308, 6,379 ties ignored) |
| `d = 1` | 2.599 | ± 0.218 | 48.31 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.834 | ± 0.171 | 55.42 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.554 | ± 0.154 | 58.80 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.7148, RMSE 4.9798, Close(|y|<=16) MAE 3.4809, Blowout(|y|>=32) MAE 4.7785, |pred|>64: 0.29 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.493 | ± 0.488 | 60.67 % | Pairwise rank acc 83.78 % (11,600/13,846, 936 ties ignored) |
| `d = 1` | 2.493 | ± 0.488 | 60.67 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.867 | ± 0.401 | 65.67 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 2.120 | ± 0.435 | 62.67 % | Full-width child minimax (`selective=off`) |

