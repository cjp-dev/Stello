### Evaluation report: t1-a2-blended-k30.bin (2026-12-02 05:53)

Model: pattern set stello16, 60 stages, 7,935,322 bytes. Test positions: 1,040,276 (the test split of the converted training data, not used in training). Target: the final disc difference for the side to move.
Stello 1's evaluation is divided by a fitted scale per group; Egaroucid's is in discs (and was trained on data that includes these games).

| Empty squares | Positions | Draw guess MAE | Model MAE | Model RMSE | Stello 1 MAE | Stello 1 RMSE | Egaroucid MAE | Egaroucid RMSE |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| 56-60 | 4 | 1.50 | 3.33 | 4.26 | 1.53 | 2.24 | 0.00 | 0.00 |
| 51-55 | 40,272 | 12.69 | 5.75 | 7.97 | 8.08 | 12.31 | 5.96 | 8.27 |
| 46-50 | 100,000 | 14.96 | 5.96 | 8.12 | 7.91 | 10.43 | 6.13 | 8.37 |
| 41-45 | 100,000 | 17.08 | 6.01 | 8.07 | 8.34 | 10.97 | 6.12 | 8.22 |
| 36-40 | 100,000 | 18.45 | 5.85 | 7.79 | 9.50 | 12.27 | 5.88 | 7.84 |
| 31-35 | 100,000 | 19.54 | 5.62 | 7.45 | 10.22 | 13.06 | 5.68 | 7.56 |
| 26-30 | 100,000 | 20.21 | 5.22 | 6.89 | 10.50 | 13.32 | 5.20 | 6.88 |
| 21-25 | 100,000 | 20.57 | 4.78 | 6.29 | 10.20 | 12.93 | 4.75 | 6.31 |
| 16-20 | 100,000 | 20.73 | 4.84 | 6.24 | 9.86 | 12.45 | 4.68 | 6.10 |
| 11-15 | 100,000 | 20.65 | 4.87 | 6.28 | 9.29 | 11.73 | 4.73 | 6.16 |
| 6-10 | 100,000 | 20.46 | 4.55 | 5.90 | 8.75 | 10.97 | 4.50 | 5.87 |
| 1-5 | 100,000 | 19.80 | 2.49 | 3.72 | 8.00 | 10.01 | 2.51 | 3.84 |
| **All** | 1,040,276 | | **5.05** | **6.84** | **12.14** | **15.46** | **5.05** | **6.90** |

Model evaluations per second (from scratch, 1 thread): 1.79M.

Saved to C:\Udvikling\Spil\Stello\Plans\benchmark-results\t1-a2-blended-k30.md and .json
