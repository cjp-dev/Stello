### Track A2 Audit — Exact-64-Slot Pattern-Shape Replacements (2026-11-30 18:33)

Retrained across `d in {16, 26, 36, 46}` (`500,000/d + new,self,sib @ 3`, `mobility=on`, `smooth=0`). Every candidate asserts `FeatureCount == 64`.

| Candidate | Slots | Folded weights | 4-stage Gzip (B) | Val RMSE (`Δ`) | Test MAE (`Δ`) | Split.Test `d=0` Regret (`Δ`) |
|---|---:|---:|---:|---:|---:|---:|
| `egaroucid16` | 64 | 320,193 | 431,896 | 7.7400 (—) | 3.6428 (—) | 2.999 (—) |
| `rep1_d5_9sq` | 64 | 329,022 | 454,104 | 7.7634 (+0.0234) | 3.6528 (+0.0100) | 2.944 (-0.055) |
| `rep2_nt_center10` | 64 | 319,950 | 430,204 | 7.7269 (-0.0131) | 3.6165 (-0.0263) | 3.163 (+0.164) |
| `rep3_cross_center10` | 64 | 319,221 | 441,450 | 7.7326 (-0.0075) | 3.6256 (-0.0172) | 2.799 (-0.200) |
| `rep4_corner2x5` | 64 | 318,735 | 438,822 | 7.7190 (-0.0210) | 3.6502 (+0.0074) | 2.874 (-0.125) |
| `rep5_nt_corner3d4` | 64 | 320,922 | 417,780 | 7.7327 (-0.0074) | 3.6464 (+0.0035) | 3.180 (+0.180) |

#### 2M/disc Confirmation (Candidates beating baseline on both Val RMSE and Test MAE)
| Candidate | Slots | Folded weights | 4-stage Gzip (B) | Val RMSE (`Δ`) | Test MAE (`Δ`) | Split.Test `d=0` Regret (`Δ`) |
|---|---:|---:|---:|---:|---:|---:|
| `egaroucid16` | 64 | 320,193 | 558,393 | 7.2945 (—) | 3.5155 (—) | 2.439 (—) |
| `rep2_nt_center10` | 64 | 319,950 | 546,921 | 7.2747 (-0.0198) | 3.4847 (-0.0307) | 2.588 (+0.149) |
| `rep3_cross_center10` | 64 | 319,221 | 563,119 | 7.2743 (-0.0202) | 3.4994 (-0.0161) | 2.672 (+0.233) |
