### Independent Teacher Cross-Check (Stored, `200` positions, dir=`sp05-s2-c2`, split=`Train`)

Integrity: illegalBoards=`0`, outOfRangeScores=`0`, exactRows=`30`, heuristicOrGameEndRows=`170`.

| Comparison | Scope | N | MAE (discs) | Signed Bias (A - B) | Exact Discrepancies | Close (|y|<=12) MAE | Blowout (>12) MAE |
|---|---|---:|---:|---:|---:|---:|---:|
| Stored vs Edax AVX | Heuristic (30 exact excluded from MAE) | 170 | 1.338 | +0.175 | 0/30 | 1.182 | 1.579 |
| Stored vs Egaroucid C++ | Heuristic (30 exact excluded from MAE) | 170 | 1.218 | -0.272 | 0/30 | 1.066 | 1.425 |
| Edax AVX vs Egaroucid C++ | Heuristic (30 exact excluded from MAE) | 170 | 1.047 | -0.447 | 0/30 | 0.939 | 1.194 |

Sibling pairwise rank agreement (50 roots, 2,724 total pairs, strict BOTH gaps >= 1.0 discs):
- Stored vs Edax AVX: 98.01 % (2,366/2,414 decided, 48 disagreed, 310 within tie band)
- Stored vs Egaroucid C++: 99.26 % (2,403/2,421 decided, 18 disagreed, 303 within tie band)
- Edax AVX vs Egaroucid C++: 97.93 % (2,455/2,507 decided, 52 disagreed, 217 within tie band)
