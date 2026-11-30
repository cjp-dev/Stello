### Track A2 Audit — Joint 2D Mobility & Cheap Leaf Features (2026-11-30 18:58)

Control model: `a2-ctrl-2m-full.bin` (`egaroucid16`, `u=16`).
Selected 2D shrinkage on `Split.Validation` (`461,598` pos): **`lambda = 2000`**. Max `|res2d|` = `1.169` discs; max `|own[om] + opp[pm] + res2d|` = **`1,447`** / `32,767` (`int16` safe = `YES`).

#### Validation Shrinkage Sweep (`Split.Validation`)
| `lambda` | Val MAE | Val RMSE |
|---:|---:|---:|
| `50` | 3.7098 | 4.9823 |
| `200` | 3.7093 | 4.9817 |
| `500` | 3.7086 | 4.9804 |
| `2000` | 3.7063 | 4.9766 |

#### Held-Out Static Calibration (`Split.Test` relabeled)
| Subset | N | `A1` MAE (RMSE) | `A1 + 2D-mob` MAE (RMSE) | `Δ MAE (2D − A1)` | `+disc_count` MAE | `+pot_mob` MAE |
|---|---:|---:|---:|---:|---:|---:|
| All `Split.Test` | 231,671 | 3.7061 (4.9650) | 3.7117 (4.9733) | +0.0056 | 3.6706 | 3.6690 |
| Forced pass (`om == 0 \|\| pm == 0`) | 3,402 | 3.6927 (5.3735) | 3.6950 (5.3761) | +0.0023 | 3.7064 | 3.7590 |
| Both low (`om <= 4 && pm <= 4`) | 6,478 | 4.7612 (6.3517) | 4.7569 (6.3455) | -0.0044 | 4.7556 | 4.7570 |
| Either low (`om <= 4 \|\| pm <= 4`) | 44,353 | 4.7562 (6.2752) | 4.7647 (6.2819) | +0.0084 | 4.7468 | 4.7439 |
| Midgame close (`om >= 5 && pm >= 5`) | 187,318 | 3.4575 (4.6004) | 3.4624 (4.6094) | +0.0049 | 3.4158 | 3.4145 |

#### Held-Out 1-Ply Child Regret (`d = 0`, `Best %`, `Rank acc`)
| Suite | `A1` Regret (Best %, Rank) | `A1 + 2D-mob` Regret (Best %, Rank) | `Δ Regret` | `+disc_count` | `+pot_mob` |
|---|---:|---:|---:|---:|---:|
| Split.Test (All, 1,505) | 2.515 (48.84 %, 83.71 %) | 2.511 (48.64 %, 83.81 %) | -0.003 | 2.522 | 2.595 |
| Split.Test (`min(om,pm)<=4`, 411) | 2.932 (55.96 %, 79.45 %) | 2.916 (55.72 %, 79.50 %) | -0.016 | — | — |
| midgame-exact (All, 300) | 2.587 (58.67 %, 83.97 %) | 2.627 (59.33 %, 84.18 %) | +0.040 | 2.687 | 2.587 |
| midgame-exact (`min(om,pm)<=4`, 65) | 3.323 (63.08 %, 80.22 %) | 3.538 (61.54 %, 80.02 %) | +0.215 | — | — |
