### Track A2 Audit — Joint 2D Mobility & Cheap Leaf Features (2026-11-30 16:42)

Control model: `stello-eval.bin` (`egaroucid16`, `u=16`).
Selected 2D shrinkage on `Split.Validation` (`461,598` pos): **`lambda = 50`**. Max `|res2d|` = `39.382` discs; max `|own[om] + opp[pm] + res2d|` = **`1,231`** / `32,767` (`int16` safe = `YES`).

#### Validation Shrinkage Sweep (`Split.Validation`)
| `lambda` | Val MAE | Val RMSE |
|---:|---:|---:|
| `50` | 3.6393 | 4.8771 |
| `200` | 3.6396 | 4.8782 |
| `500` | 3.6398 | 4.8790 |
| `2000` | 3.6398 | 4.8798 |

#### Held-Out Static Calibration (`Split.Test` relabeled)
| Subset | N | `A1` MAE (RMSE) | `A1 + 2D-mob` MAE (RMSE) | `Δ MAE (2D − A1)` | `+disc_count` MAE | `+pot_mob` MAE |
|---|---:|---:|---:|---:|---:|---:|
| All `Split.Test` | 231,671 | 3.6430 (4.8773) | 3.6476 (4.8771) | +0.0046 | 3.6147 | 3.6053 |
| Forced pass (`om == 0 \|\| pm == 0`) | 3,402 | 3.6888 (5.3702) | 3.6361 (5.2662) | -0.0527 | 3.6362 | 3.6686 |
| Both low (`om <= 4 && pm <= 4`) | 6,478 | 4.7292 (6.3454) | 4.6965 (6.2918) | -0.0327 | 4.6915 | 4.6929 |
| Either low (`om <= 4 \|\| pm <= 4`) | 44,353 | 4.6880 (6.1910) | 4.6782 (6.1693) | -0.0098 | 4.6683 | 4.6614 |
| Midgame close (`om >= 5 && pm >= 5`) | 187,318 | 3.3955 (4.5106) | 3.4036 (4.5173) | +0.0080 | 3.3653 | 3.3552 |

#### Held-Out 1-Ply Child Regret (`d = 0`, `Best %`, `Rank acc`)
| Suite | `A1` Regret (Best %, Rank) | `A1 + 2D-mob` Regret (Best %, Rank) | `Δ Regret` | `+disc_count` | `+pot_mob` |
|---|---:|---:|---:|---:|---:|
| Split.Test (All, 1,505) | 2.494 (48.90 %, 83.80 %) | 2.476 (49.24 %, 83.91 %) | -0.018 | 2.513 | 2.470 |
| Split.Test (`min(om,pm)<=4`, 411) | 2.894 (55.23 %, 79.40 %) | 2.778 (56.69 %, 79.60 %) | -0.116 | — | — |
| midgame-exact (All, 300) | 2.560 (58.33 %, 84.00 %) | 2.627 (58.33 %, 84.10 %) | +0.067 | 2.647 | 2.633 |
| midgame-exact (`min(om,pm)<=4`, 65) | 3.046 (61.54 %, 81.14 %) | 3.354 (61.54 %, 81.14 %) | +0.308 | — | — |
