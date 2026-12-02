### eval-regret: `t1-a2-blended10m-k30.bin` (2026-12-02 04:00)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.312 | ± 0.202 | 51.16 % | Pairwise rank acc 84.40 % (55,964/66,308, 6,379 ties ignored) |
| `d = 1` | 2.312 | ± 0.202 | 51.16 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.662 | ± 0.159 | 57.08 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.396 | ± 0.141 | 61.13 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.5799, RMSE 4.8270, Close(|y|<=16) MAE 3.3574, Blowout(|y|>=32) MAE 4.5698, |pred|>64: 0.33 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.520 | ± 0.469 | 59.00 % | Pairwise rank acc 84.47 % (11,696/13,846, 936 ties ignored) |
| `d = 1` | 2.520 | ± 0.469 | 59.00 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.033 | ± 0.422 | 64.00 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.707 | ± 0.371 | 67.67 % | Full-width child minimax (`selective=off`) |

