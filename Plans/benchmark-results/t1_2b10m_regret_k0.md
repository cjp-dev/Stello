### eval-regret: `t1-a2-blended10m-k0.bin` (2026-12-02 03:45)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.307 | ± 0.201 | 50.90 % | Pairwise rank acc 84.37 % (55,944/66,308, 6,379 ties ignored) |
| `d = 1` | 2.307 | ± 0.201 | 50.90 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.673 | ± 0.160 | 57.08 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.401 | ± 0.143 | 61.33 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.5870, RMSE 4.8359, Close(|y|<=16) MAE 3.3633, Blowout(|y|>=32) MAE 4.5757, |pred|>64: 0.34 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.553 | ± 0.472 | 58.67 % | Pairwise rank acc 84.45 % (11,693/13,846, 936 ties ignored) |
| `d = 1` | 2.553 | ± 0.472 | 58.67 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.020 | ± 0.421 | 64.00 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.680 | ± 0.370 | 68.00 % | Full-width child minimax (`selective=off`) |

