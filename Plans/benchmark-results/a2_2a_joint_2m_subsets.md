### Track A2 Audit — Joint 2D Mobility & Cheap Leaf Features (2026-11-30 18:58)

Control model: `a2-2a-joint-2m.bin` (`egaroucid16`, `u=16`).
Selected 2D shrinkage on `Split.Validation` (`461,598` pos): **`lambda = 2000`**. Max `|res2d|` = `1.416` discs; max `|own[om] + opp[pm] + res2d|` = **`796`** / `32,767` (`int16` safe = `YES`).

#### Validation Shrinkage Sweep (`Split.Validation`)
| `lambda` | Val MAE | Val RMSE |
|---:|---:|---:|
| `50` | 3.7092 | 4.9818 |
| `200` | 3.7086 | 4.9808 |
| `500` | 3.7077 | 4.9794 |
| `2000` | 3.7052 | 4.9753 |

#### Held-Out Static Calibration (`Split.Test` relabeled)
| Subset | N | `A1` MAE (RMSE) | `A1 + 2D-mob` MAE (RMSE) | `Δ MAE (2D − A1)` | `+disc_count` MAE | `+pot_mob` MAE |
|---|---:|---:|---:|---:|---:|---:|
| All `Split.Test` | 231,671 | 3.7074 (4.9646) | 3.7107 (4.9712) | +0.0033 | 3.6677 | 3.6667 |
| Forced pass (`om == 0 \|\| pm == 0`) | 3,402 | 3.7171 (5.3602) | 3.7235 (5.3651) | +0.0064 | 3.7270 | 3.7872 |
| Both low (`om <= 4 && pm <= 4`) | 6,478 | 4.7470 (6.3299) | 4.7476 (6.3325) | +0.0006 | 4.7483 | 4.7531 |
| Either low (`om <= 4 \|\| pm <= 4`) | 44,353 | 4.7527 (6.2661) | 4.7668 (6.2788) | +0.0141 | 4.7482 | 4.7472 |
| Midgame close (`om >= 5 && pm >= 5`) | 187,318 | 3.4599 (4.6028) | 3.4607 (4.6075) | +0.0008 | 3.4118 | 3.4108 |

#### Held-Out 1-Ply Child Regret (`d = 0`, `Best %`, `Rank acc`)
| Suite | `A1` Regret (Best %, Rank) | `A1 + 2D-mob` Regret (Best %, Rank) | `Δ Regret` | `+disc_count` | `+pot_mob` |
|---|---:|---:|---:|---:|---:|
| Split.Test (All, 1,505) | 2.557 (48.57 %, 83.68 %) | 2.552 (48.57 %, 83.78 %) | -0.005 | 2.549 | 2.616 |
| Split.Test (`min(om,pm)<=4`, 411) | 3.014 (54.74 %, 79.42 %) | 2.950 (55.23 %, 79.50 %) | -0.063 | — | — |
| midgame-exact (All, 300) | 2.600 (59.33 %, 83.99 %) | 2.600 (59.00 %, 84.20 %) | 0.000 | 2.620 | 2.720 |
| midgame-exact (`min(om,pm)<=4`, 65) | 3.262 (64.62 %, 80.32 %) | 3.323 (63.08 %, 80.43 %) | +0.062 | — | — |
