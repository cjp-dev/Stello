### eval-regret: `t1-a1-control.bin` (2026-12-02 05:53)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.485 | ± 0.209 | 49.17 % | Pairwise rank acc 84.08 % (55,754/66,308, 6,379 ties ignored) |
| `d = 1` | 2.485 | ± 0.209 | 49.17 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.703 | ± 0.159 | 56.35 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.447 | ± 0.147 | 60.86 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.6081, RMSE 4.8479, Close(|y|<=16) MAE 3.3872, Blowout(|y|>=32) MAE 4.6016, |pred|>64: 0.32 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.553 | ± 0.468 | 58.67 % | Pairwise rank acc 84.41 % (11,687/13,846, 936 ties ignored) |
| `d = 1` | 2.553 | ± 0.468 | 58.67 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.307 | ± 0.451 | 61.67 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.680 | ± 0.355 | 67.33 % | Full-width child minimax (`selective=off`) |

