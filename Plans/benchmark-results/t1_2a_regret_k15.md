### eval-regret: `t1-a2-standalone-k15.bin` (2026-12-02 04:00)

#### Stage-0 Split.Test (1,505 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.467 | ± 0.214 | 49.63 % | Pairwise rank acc 84.39 % (55,957/66,308, 6,379 ties ignored) |
| `d = 1` | 2.467 | ± 0.214 | 49.63 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 1.667 | ± 0.161 | 57.14 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.462 | ± 0.146 | 60.20 % | Full-width child minimax (`selective=off`) |

Static (Split.Test relabeled, 231,671 pos): MAE 3.6389, RMSE 4.9443, Close(|y|<=16) MAE 3.3776, Blowout(|y|>=32) MAE 4.7872, |pred|>64: 0.33 %

#### midgame-exact.txt (300 roots)

| Search depth (`selective=off`) | Avg regret (discs) | 95 % CI | Best move % | Notes |
|---|---:|---:|---:|---|
| `0` (1-ply child eval) | 2.227 | ± 0.423 | 61.33 % | Pairwise rank acc 84.62 % (11,717/13,846, 936 ties ignored) |
| `d = 1` | 2.227 | ± 0.423 | 61.33 % | Full-width child minimax (`selective=off`) |
| `d = 2` | 2.047 | ± 0.428 | 64.33 % | Full-width child minimax (`selective=off`) |
| `d = 3` | 1.660 | ± 0.359 | 67.33 % | Full-width child minimax (`selective=off`) |

