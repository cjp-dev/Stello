### eval-regret: `t1-a2-blended-k15.bin` (2026-12-02 04:00)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.311 | ± 0.207 | 51.36 % | Pairwise rank acc 84.44 % (55,993/66,308, 6,379 ties ignored) |
| `d = 1` | 2.311 | ± 0.207 | 51.36 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.642 | ± 0.158 | 57.54 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.423 | ± 0.144 | 60.86 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.6040, RMSE 4.8793, Close(|y|<=16) MAE 3.3627, Blowout(|y|>=32) MAE 4.6689, |pred|>64: 0.33 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.373 | ± 0.461 | 61.33 % | Pairwise rank acc 84.54 % (11,705/13,846, 936 ties ignored) |
| `d = 1` | 2.373 | ± 0.461 | 61.33 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.060 | ± 0.426 | 64.33 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.600 | ± 0.355 | 68.33 % | Full-width child minimax (`selective=off`) |

