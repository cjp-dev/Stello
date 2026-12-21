### SP05 Stage 3.3 Out-of-Family Extra-Pattern (`stello18_teacher` -> `stello16`) Auxiliary Target Probe (2026-12-21 02:05)

Discs: `16,24,32`, extra-dirs=6, dedup=best, sibDirs=4 (pairW=1), `mob2d=True`, quantized `u=16`. Strict 2-fold ply-8 family split (`0` family overlap), exact targets 100% untouched. Teacher 2-fold Val MAE: `d=16: f0=2.4875, f1=2.5031; d=24: f0=2.9809, f1=2.9797; d=32: f0=3.3709, f1=3.3564`.

| Arm | Quant RMSE (`Δ`) | Quant MAE (`Δ`) | Quant `d=0` Regret (`Δ`) | Quant Rank (`Δ`) | d=16 MAE | d=24 MAE | d=32 MAE |
|---|---:|---:|---:|---:|---:|---:|---:|
| `s16_ctrl` | 4.0057 (—) | 2.9327 (—) | 1.865 (—) | 89.46% (—) | 2.6166 | 2.8466 | 3.3348 |
| `s16_oof_bg25` | 3.9996 (-0.0061) | 2.9253 (-0.0074) | 1.834 (-0.031) | 89.48% (+0.01%) | 2.6073 | 2.8404 | 3.3282 |
| `s16_oof_bg50` | 4.0037 (-0.0020) | 2.9228 (-0.0099) | 1.883 (+0.018) | 89.43% (-0.03%) | 2.5873 | 2.8338 | 3.3473 |
| `s16_oof_heur15` | 4.0050 (-0.0007) | 2.9319 (-0.0008) | 1.868 (+0.003) | 89.44% (-0.02%) | 2.6204 | 2.8448 | 3.3304 |
