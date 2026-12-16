### Track A1 Independent Teacher Cross-Check (1,000 positions, d16..d50)

| Comparison | Scope | N | MAE (discs) | Signed Bias (A - B) | Exact Discrepancies | Close (|y|<=12) MAE | Blowout (>12) MAE |
|---|---|---:|---:|---:|---:|---:|---:|
| Stello vs Edax AVX | Heuristic (190 exact excluded from MAE) | 810 | 1.649 | +0.143 | 0/190 | 1.388 | 1.891 |
| Stello vs Egaroucid C++ | Heuristic (190 exact excluded from MAE) | 810 | 1.275 | -0.357 | 0/190 | 1.182 | 1.353 |
| Edax AVX vs Egaroucid C++ | Heuristic (190 exact excluded from MAE) | 810 | 1.196 | -0.500 | 0/190 | 0.957 | 1.397 |

Sibling pairwise rank agreement (200 roots, 11,703 non-tied pairs, gap >= 1.0): Stello vs Edax = 95.48 %, Stello vs Egaroucid = 96.19 %, Edax vs Egaroucid = 96.47 %.

Split disjointness check: 0 Split.Test and 0 Split.Mpc D4-canonical overlaps across 16,606,997 Train/Validation samples.
