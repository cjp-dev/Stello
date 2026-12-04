### eval-regret: `t2-a2-blended10m-k15.bin` (2026-12-03 22:43)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.341 | ± 0.204 | 51.16 % | Pairwise rank acc 84.49 % (56,025/66,308, 6,379 ties ignored) |
| `d = 1` | 2.341 | ± 0.204 | 51.16 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.667 | ± 0.158 | 57.01 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.369 | ± 0.138 | 60.93 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.5671, RMSE 4.8174, Close(|y|<=16) MAE 3.3382, Blowout(|y|>=32) MAE 4.5744, |pred|>64: 0.33 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.447 | ± 0.468 | 61.00 % | Pairwise rank acc 84.54 % (11,706/13,846, 936 ties ignored) |
| `d = 1` | 2.447 | ± 0.468 | 61.00 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.093 | ± 0.444 | 64.33 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.440 | ± 0.331 | 70.33 % | Full-width child minimax (`selective=off`) |

