### eval-regret: `p51-s16-t3pure-k50mh.bin` (2026-12-16 16:12)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.282 | ± 0.201 | 51.10 % | Pairwise rank acc 84.53 % (56,049/66,308, 6,379 ties ignored) |
| `d = 1` | 2.282 | ± 0.201 | 51.10 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.659 | ± 0.157 | 57.01 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.384 | ± 0.137 | 60.86 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.5548, RMSE 4.8037, Close(|y|<=16) MAE 3.3292, Blowout(|y|>=32) MAE 4.5302, |pred|>64: 0.44 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.407 | ± 0.454 | 61.33 % | Pairwise rank acc 84.59 % (11,713/13,846, 936 ties ignored) |
| `d = 1` | 2.407 | ± 0.454 | 61.33 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.153 | ± 0.446 | 64.00 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.487 | ± 0.340 | 70.67 % | Full-width child minimax (`selective=off`) |

