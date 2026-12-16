### eval-regret: `p51-s17-t3pure-k50mh.bin` (2026-12-16 15:54)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.248 | ± 0.200 | 51.56 % | Pairwise rank acc 84.80 % (56,228/66,308, 6,379 ties ignored) |
| `d = 1` | 2.248 | ± 0.200 | 51.56 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.609 | ± 0.159 | 59.00 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.324 | ± 0.133 | 61.66 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.5072, RMSE 4.7651, Close(|y|<=16) MAE 3.2672, Blowout(|y|>=32) MAE 4.5128, |pred|>64: 0.45 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.473 | ± 0.456 | 60.00 % | Pairwise rank acc 84.50 % (11,700/13,846, 936 ties ignored) |
| `d = 1` | 2.473 | ± 0.456 | 60.00 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.040 | ± 0.422 | 64.33 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.767 | ± 0.384 | 67.33 % | Full-width child minimax (`selective=off`) |

