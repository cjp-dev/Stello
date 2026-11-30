### eval-regret: `a1-1c_clip64.bin` (2026-11-30 08:57)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.592 | ± 0.218 | 48.64 % | Pairwise rank acc 83.54 % (55,393/66,308, 6,379 ties ignored) |
| `d = 1` | 2.592 | ± 0.218 | 48.64 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.861 | ± 0.173 | 55.15 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.598 | ± 0.157 | 58.47 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.6999, RMSE 4.9630, Close(|y|<=16) MAE 3.4692, Blowout(|y|>=32) MAE 4.7172, |pred|>64: 0.43 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.513 | ± 0.492 | 61.00 % | Pairwise rank acc 83.84 % (11,608/13,846, 936 ties ignored) |
| `d = 1` | 2.513 | ± 0.492 | 61.00 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.080 | ± 0.432 | 64.33 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 2.047 | ± 0.424 | 63.00 % | Full-width child minimax (`selective=off`) |

