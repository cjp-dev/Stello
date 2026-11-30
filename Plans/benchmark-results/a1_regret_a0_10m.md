### eval-regret: `a0-v6-10m.bin` (2026-11-30 10:33)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.594 | ± 0.228 | 48.44 % | Pairwise rank acc 83.53 % (55,388/66,308, 6,379 ties ignored) |
| `d = 1` | 2.594 | ± 0.228 | 48.44 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.807 | ± 0.166 | 55.48 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.507 | ± 0.153 | 60.27 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.6820, RMSE 4.9062, Close(|y|<=16) MAE 3.4754, Blowout(|y|>=32) MAE 4.6279, |pred|>64: 0.31 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 3.060 | ± 0.581 | 56.33 % | Pairwise rank acc 83.45 % (11,554/13,846, 936 ties ignored) |
| `d = 1` | 3.060 | ± 0.581 | 56.33 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.333 | ± 0.461 | 61.33 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.793 | ± 0.360 | 64.67 % | Full-width child minimax (`selective=off`) |

