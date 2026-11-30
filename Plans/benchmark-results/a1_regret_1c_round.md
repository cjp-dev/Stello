### eval-regret: `a1-1c_round.bin` (2026-11-30 08:41)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.595 | ± 0.218 | 48.64 % | Pairwise rank acc 83.50 % (55,367/66,308, 6,379 ties ignored) |
| `d = 1` | 2.595 | ± 0.218 | 48.64 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.816 | ± 0.167 | 55.22 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.546 | ± 0.154 | 58.80 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.7155, RMSE 4.9801, Close(|y|<=16) MAE 3.4836, Blowout(|y|>=32) MAE 4.7592, |pred|>64: 0.31 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.507 | ± 0.488 | 60.67 % | Pairwise rank acc 83.72 % (11,592/13,846, 936 ties ignored) |
| `d = 1` | 2.507 | ± 0.488 | 60.67 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.840 | ± 0.398 | 66.00 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 2.133 | ± 0.433 | 62.00 % | Full-width child minimax (`selective=off`) |

