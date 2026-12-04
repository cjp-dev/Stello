### eval-regret: `t2-a2-blended10m-k0.bin` (2026-12-03 22:36)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.347 | ± 0.205 | 50.96 % | Pairwise rank acc 84.47 % (56,013/66,308, 6,379 ties ignored) |
| `d = 1` | 2.347 | ± 0.205 | 50.96 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.671 | ± 0.159 | 57.08 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.380 | ± 0.139 | 60.93 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.5711, RMSE 4.8236, Close(|y|<=16) MAE 3.3412, Blowout(|y|>=32) MAE 4.5823, |pred|>64: 0.33 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.433 | ± 0.474 | 61.67 % | Pairwise rank acc 84.57 % (11,710/13,846, 936 ties ignored) |
| `d = 1` | 2.433 | ± 0.474 | 61.67 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.080 | ± 0.444 | 64.67 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.460 | ± 0.332 | 70.00 % | Full-width child minimax (`selective=off`) |

