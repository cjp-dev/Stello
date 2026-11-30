### Track A1 Independent Teacher Cross-Check (2,000 positions, d16..d50)

| Comparison | Scope | N | MAE (discs) | Signed Bias (A - B) | Exact Discrepancies | Close (|y|<=12) MAE | Blowout (>12) MAE |
|---|---|---:|---:|---:|---:|---:|---:|
| Stello vs Edax AVX | Heuristic (380 exact excluded from MAE) | 1,620 | 1.644 | +0.001 | 0/380 | 1.418 | 1.943 |
| Stello vs Egaroucid C++ | Heuristic (380 exact excluded from MAE) | 1,620 | 1.243 | -0.392 | 0/380 | 1.089 | 1.429 |
| Edax AVX vs Egaroucid C++ | Heuristic (380 exact excluded from MAE) | 1,620 | 1.096 | -0.393 | 0/380 | 0.936 | 1.288 |

Sibling pairwise rank agreement (300 roots, 14,027 non-tied pairs, gap >= 1.0): Stello vs Edax = 95.04 %, Stello vs Egaroucid = 96.62 %, Edax vs Egaroucid = 96.21 %.

Split disjointness check: 0 D4-canonical overlaps with Stage-0 Split.Test across 17,570,306 Train/Validation samples.
