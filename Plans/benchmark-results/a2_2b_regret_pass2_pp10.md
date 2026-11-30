### eval-regret: `a2-2b-pass2-pp10.bin` (2026-11-30 18:17)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.537 | ± 0.216 | 48.57 % | Pairwise rank acc 83.73 % (55,521/66,308, 6,379 ties ignored) |
| `d = 1` | 2.537 | ± 0.216 | 48.57 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.743 | ± 0.158 | 55.68 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.510 | ± 0.153 | 59.93 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.6910, RMSE 4.9383, Close(|y|<=16) MAE 3.4645, Blowout(|y|>=32) MAE 4.6877, |pred|>64: 0.33 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.693 | ± 0.538 | 59.33 % | Pairwise rank acc 84.03 % (11,635/13,846, 936 ties ignored) |
| `d = 1` | 2.693 | ± 0.538 | 59.33 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.000 | ± 0.412 | 64.67 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.767 | ± 0.374 | 66.00 % | Full-width child minimax (`selective=off`) |

