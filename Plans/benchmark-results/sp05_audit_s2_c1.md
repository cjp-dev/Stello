### Independent Teacher Cross-Check (Stored, `200` positions, dir=`sp05-s2-c1`, split=`Train`)

Integrity: illegalBoards=`0`, outOfRangeScores=`0`, exactRows=`48`, heuristicOrGameEndRows=`152`.

| Comparison | Scope | N | MAE (discs) | Signed Bias (A - B) | Exact Discrepancies | Close (|y|<=12) MAE | Blowout (>12) MAE |
|---|---|---:|---:|---:|---:|---:|---:|
| Stored vs Edax AVX | Heuristic (48 exact excluded from MAE) | 152 | 1.425 | -0.001 | 0/48 | 1.307 | 1.602 |
| Stored vs Egaroucid C++ | Heuristic (48 exact excluded from MAE) | 152 | 1.139 | -0.336 | 0/48 | 1.047 | 1.259 |
| Edax AVX vs Egaroucid C++ | Heuristic (48 exact excluded from MAE) | 152 | 1.191 | -0.336 | 0/48 | 0.872 | 1.606 |

Sibling pairwise rank agreement (50 roots, 2,578 total pairs, strict BOTH gaps >= 1.0 discs):
- Stored vs Edax AVX: 97.38 % (2,195/2,254 decided, 59 disagreed, 324 within tie band)
- Stored vs Egaroucid C++: 98.38 % (2,246/2,283 decided, 37 disagreed, 295 within tie band)
- Edax AVX vs Egaroucid C++: 97.60 % (2,316/2,373 decided, 57 disagreed, 205 within tie band)
