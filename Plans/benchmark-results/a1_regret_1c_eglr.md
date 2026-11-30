### eval-regret: `a1-1c_eglr.bin` (2026-11-30 09:13)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.558 | ± 0.218 | 48.77 % | Pairwise rank acc 83.61 % (55,440/66,308, 6,379 ties ignored) |
| `d = 1` | 2.558 | ± 0.218 | 48.77 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.782 | ± 0.163 | 55.95 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.556 | ± 0.154 | 59.27 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.7051, RMSE 4.9688, Close(|y|<=16) MAE 3.4709, Blowout(|y|>=32) MAE 4.7636, |pred|>64: 0.29 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.607 | ± 0.486 | 58.67 % | Pairwise rank acc 84.00 % (11,630/13,846, 936 ties ignored) |
| `d = 1` | 2.607 | ± 0.486 | 58.67 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.073 | ± 0.418 | 63.33 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.927 | ± 0.384 | 63.67 % | Full-width child minimax (`selective=off`) |

