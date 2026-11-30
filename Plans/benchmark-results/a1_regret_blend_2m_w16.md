### eval-regret: `a1-blend-2m-w16.bin` (2026-11-30 07:38)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.847 | ± 0.247 | 46.51 % | Pairwise rank acc 82.70 % (54,840/66,308, 6,379 ties ignored) |
| `d = 1` | 2.847 | ± 0.247 | 46.51 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.845 | ± 0.173 | 55.28 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.659 | ± 0.161 | 58.34 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.7178, RMSE 5.0114, Close(|y|<=16) MAE 3.4432, Blowout(|y|>=32) MAE 4.9059, |pred|>64: 0.30 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.773 | ± 0.530 | 58.33 % | Pairwise rank acc 82.80 % (11,464/13,846, 936 ties ignored) |
| `d = 1` | 2.773 | ± 0.530 | 58.33 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.073 | ± 0.424 | 63.67 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.940 | ± 0.410 | 64.67 % | Full-width child minimax (`selective=off`) |

