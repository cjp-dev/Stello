### eval-regret: `p51-s16-t3pure-k100mh.bin` (2026-12-16 16:12)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.326 | ± 0.202 | 50.56 % | Pairwise rank acc 84.51 % (56,037/66,308, 6,379 ties ignored) |
| `d = 1` | 2.326 | ± 0.202 | 50.56 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.654 | ± 0.156 | 56.88 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.388 | ± 0.139 | 61.13 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.5528, RMSE 4.8012, Close(|y|<=16) MAE 3.3276, Blowout(|y|>=32) MAE 4.5281, |pred|>64: 0.44 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.380 | ± 0.452 | 61.67 % | Pairwise rank acc 84.63 % (11,718/13,846, 936 ties ignored) |
| `d = 1` | 2.380 | ± 0.452 | 61.67 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.120 | ± 0.437 | 64.00 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.507 | ± 0.341 | 70.33 % | Full-width child minimax (`selective=off`) |

