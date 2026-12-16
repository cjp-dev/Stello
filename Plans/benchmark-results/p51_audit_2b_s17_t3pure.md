### Item 2B Appear-Bucket, Parity, & Early-Stage Static Evaluation (`Split.Test`, `231,671` pos)

| Model | Size (B) | All MAE (RMSE) | Rare `<10` MAE | Medium `10..49` MAE | Common `50+` MAE | Odd stages MAE | Even stages MAE | Early `d<=16` MAE |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| `s17_k30s1` | 9,322,965 | 3.5105 (4.7697) | 4.8314 | 4.1683 | 3.4911 | 3.5168 | 3.5043 | 2.3648 |
| `s17_k50mh` | 9,697,644 | 3.5072 (4.7651) | 4.5760 | 4.1398 | 3.4895 | 3.5134 | 3.5012 | 2.3568 |
| `s17_k100mh` | 9,623,145 | 3.5047 (4.7623) | 4.5536 | 4.1283 | 3.4873 | 3.5108 | 3.4988 | 2.3494 |

Bucket counts: Rare `<10` = `1,043`, Medium `10..49` = `4,582`, Common `50+` = `226,046`.
