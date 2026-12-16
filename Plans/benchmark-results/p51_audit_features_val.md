### Phase 5.1 Validation-Only Joint Cheap-Leaf-Feature Audit (2026-12-15 09:25)

Discs: `16,26,36,46,52`, bg cap `1,000,000/d` + `stello-v6-flagship` (`new,self,sib @ 4`), `mob2d=True`. Strict `Split.Validation` only.

| Arm | Val RMSE (`Δ`) | Val MAE (`Δ`) | Val `d=0` Regret (`Δ`) | Val Rank (`Δ`) |
|---|---:|---:|---:|---:|
| `stello16_mob2d_ctrl` | 5.1803 (—) | 3.7978 (—) | 2.344 (—) | 85.69 % (—) |
| `stello16_mob2d_+own_discs` | 5.1895 (+0.0092) | 3.8129 (+0.0152) | 2.355 (+0.011) | 85.70 % (+0.01 %) |
| `stello16_mob2d_+pot_mob` | 5.1689 (-0.0114) | 3.7880 (-0.0098) | 2.341 (-0.004) | 85.70 % (+0.01 %) |
| `stello16_mob2d_+own_discs+pot_mob` | 5.1784 (-0.0019) | 3.8035 (+0.0057) | 2.388 (+0.044) | 85.69 % (+0.01 %) |
