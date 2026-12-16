### eval-regret: `p51-s17-t3pure-k30s1.bin` (2026-12-16 15:54)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.255 | ± 0.200 | 51.63 % | Pairwise rank acc 84.79 % (56,220/66,308, 6,379 ties ignored) |
| `d = 1` | 2.255 | ± 0.200 | 51.63 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.608 | ± 0.159 | 59.14 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.323 | ± 0.133 | 61.73 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.5105, RMSE 4.7697, Close(|y|<=16) MAE 3.2697, Blowout(|y|>=32) MAE 4.5194, |pred|>64: 0.45 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.447 | ± 0.455 | 60.33 % | Pairwise rank acc 84.49 % (11,699/13,846, 936 ties ignored) |
| `d = 1` | 2.447 | ± 0.455 | 60.33 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.040 | ± 0.422 | 64.33 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.753 | ± 0.384 | 67.67 % | Full-width child minimax (`selective=off`) |

