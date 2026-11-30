### eval-regret: `stello-eval.bin` (2026-11-30 06:50)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.568 | ± 0.217 | 48.31 % | Pairwise rank acc 83.51 % (55,377/66,308, 6,379 ties ignored) |
| `d = 1` | 2.568 | ± 0.217 | 48.31 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.784 | ± 0.165 | 55.68 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.498 | ± 0.152 | 59.93 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.6484, RMSE 4.8558, Close(|y|<=16) MAE 3.4479, Blowout(|y|>=32) MAE 4.5581, |pred|>64: 0.31 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 3.113 | ± 0.581 | 55.33 % | Pairwise rank acc 83.52 % (11,564/13,846, 936 ties ignored) |
| `d = 1` | 3.113 | ± 0.581 | 55.33 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.287 | ± 0.433 | 61.33 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.927 | ± 0.388 | 64.67 % | Full-width child minimax (`selective=off`) |

