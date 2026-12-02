### eval-regret: `t1-a2-blended10m-k15.bin` (2026-12-02 03:53)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.295 | ± 0.201 | 51.16 % | Pairwise rank acc 84.42 % (55,976/66,308, 6,379 ties ignored) |
| `d = 1` | 2.295 | ± 0.201 | 51.16 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.680 | ± 0.160 | 56.94 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.382 | ± 0.141 | 61.40 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.5818, RMSE 4.8290, Close(|y|<=16) MAE 3.3588, Blowout(|y|>=32) MAE 4.5719, |pred|>64: 0.33 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.513 | ± 0.468 | 59.00 % | Pairwise rank acc 84.44 % (11,692/13,846, 936 ties ignored) |
| `d = 1` | 2.513 | ± 0.468 | 59.00 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.020 | ± 0.421 | 64.00 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.633 | ± 0.361 | 68.33 % | Full-width child minimax (`selective=off`) |

