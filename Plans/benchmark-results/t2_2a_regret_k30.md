### eval-regret: `t2-a2-standalone-k30.bin` (2026-12-03 19:58)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.350 | ± 0.209 | 51.56 % | Pairwise rank acc 84.48 % (56,017/66,308, 6,379 ties ignored) |
| `d = 1` | 2.350 | ± 0.209 | 51.56 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.645 | ± 0.157 | 57.48 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.361 | ± 0.133 | 60.60 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.5875, RMSE 4.8612, Close(|y|<=16) MAE 3.3372, Blowout(|y|>=32) MAE 4.6780, |pred|>64: 0.33 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.440 | ± 0.468 | 61.67 % | Pairwise rank acc 84.84 % (11,747/13,846, 936 ties ignored) |
| `d = 1` | 2.440 | ± 0.468 | 61.67 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.040 | ± 0.432 | 64.67 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.513 | ± 0.350 | 70.33 % | Full-width child minimax (`selective=off`) |

