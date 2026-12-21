# Stello 7: Edax FM and a Factorization Machine evaluation

**Research note, 19 December 2026.** Stello `2394e65`, before the second pass. Recommendation: **try a small, symmetry-preserving FM correction trained on Stello's own labels after SP05. Do not import the Edax weights into Stello.** There is enough public information to implement and test the idea, but not to reproduce the paper's training or match results exactly.

The attractive part is that two patterns can change each other's value without a dense neural network or another board scan to discover new features. The main risks are the extra reads at nearly every leaf and losing information about where patterns occur when sharing parameters. A static check below found a useful signal relative to stock Edax, **not** a reason to replace Stello's linear evaluator.

## 1. What is public

| Source | What it establishes | Limit |
|---|---|---|
| [IPSJ report 2026-GI-57, no. 7](https://ipsj.ixsq.nii.ac.jp/records/2007474), [public metadata and Japanese abstract](https://ipsj.ixsq.nii.ac.jp/api/records/2007474), [GI 57 programme, talk 07](https://www.ipsj.or.jp/kenkyukai/event/gi57.html) | Yuichiro Okashita and Yuichi Sudo, Hosei University, *A proposal for a new Reversi evaluation function using a Factorization Machine* (title translated), 23 February 2026, pp. 1-8. The abstract reports **about 60% wins against Edax at equal alpha-beta depth and 56.15% at equal time per move**. | Non-refereed technical report. The record lists a billed PDF with open availability dated **23 February 2028**. I used the abstract, not the full text. It does not establish the draw convention, sample size, openings, time limits, threads, uncertainty or exact weight identity. Do not convert those percentages into Stello Elo. |
| [Yoka0014/edax-fm-reversi](https://github.com/Yoka0014/edax-fm-reversi) and [the fork's v4.6 release](https://github.com/Yoka0014/edax-fm-reversi/releases/tag/v4.6) | Actual inference code, Windows binaries **and trained parameters**. The author credits [Egaroucid Free Training Data](https://www.egaroucid.nyanyan.dev/en/technology/train-data/). | The source archive alone contains neither the trained model nor an FM trainer. The release does not specify the exact dataset subset, targets, symmetry augmentation, optimizer, regularization or split. Egaroucid permits evaluation training but prohibits redistribution of the data. |
| [Steffen Rendle, Factorization Machines, ICDM 2010](https://doi.org/10.1109/ICDM.2010.127), [author's libFM page](https://www.libfm.org/), [derivation and training examples](https://d2l.ai/chapter_recommender-systems/fm.html) | A two-way FM is a linear predictor plus pairwise dot products. Its interaction and gradient are computable in time proportional to active features times rank. | General mathematics and training options, not the Edax training recipe. |
| [Bruno Causse's Melody](https://github.com/HCyrano/Melody/tree/b33c8b6897f531b6264abe58d897c901d799c85e), [table layout](https://github.com/HCyrano/Melody/blob/b33c8b6897f531b6264abe58d897c901d799c85e/Roxane/RXRoxane/RXEvaluation.hpp#L29), [scoring](https://github.com/HCyrano/Melody/blob/b33c8b6897f531b6264abe58d897c901d799c85e/Roxane/RXRoxane/RXBBPatterns.hpp#L382) | A second Othello implementation: rank 16, 16-bit factors, two FM tables across 60 linear stages, stage gating, mobility and pattern inputs, precomputed squares, NEON/AVX2. | A useful design comparison, not independent confirmation of the IPSJ win rates. |
| [HCyrano/eval-tools: Roxane FM trainer](https://github.com/HCyrano/eval-tools/blob/85206d904c1d2388dbda86ebd8a0ad3f3c679f0d/scripts_python/train_FM_Graph_new.py#L185) | A public Othello-specific training example: fixed stage weights, trainable stage bias and global factors, repeated indices retained, Adam and fixed-point export. | Not Okashita's trainer or proof of which recipe produced any released model. Use as methodological evidence, not a dependency. |

I did not find an openly accessible full version of this report, a public training script specific to Edax FM, or the original game records in the sources checked. The author's [ACG 2025 project](https://github.com/Yoka0014/ACG2025-reference-implementation) concerns genetic algorithms and reinforcement learning; it is not the missing FM trainer.

## 2. What the fork actually computes

All **110 local files** under `edax-fm-reversi-master` matched the public Git blobs at [master `ae1f4b5`](https://github.com/Yoka0014/edax-fm-reversi/tree/ae1f4b5d7e2b64c6c63a9a1f7eb4760f63aad240). That is the July source, not the March [release tag `7174cf8`](https://github.com/Yoka0014/edax-fm-reversi/tree/7174cf852ece188ffba9864068278521cd1bc04a). The 46 placement definitions, packed linear layout and all 46 default latent row offsets agree. The later source allows [pattern selection](https://github.com/Yoka0014/edax-fm-reversi/commit/005a555f36c4a608c3bc2e5b7edf4d793df0ef70) and [other ranks including zero](https://github.com/Yoka0014/edax-fm-reversi/commit/ae1f4b5d7e2b64c6c63a9a1f7eb4760f63aad240).

For example, an edge configuration may be acceptable when the adjoining corner is secure and costly when a separate pattern signals danger there. A linear table can encode interactions **inside** its own squares. An FM adds interactions **between** active tables, including distant ones. A small rank shares information instead of learning one coefficient for every possible pair. This is nonlinear in the active features, but not an NNUE hidden-layer pass.

For each active **placement** `i`, look up a vector `v_i` for its current ternary configuration. In disc units:

```text
S = sum_i v_i
F = sum_{i<j} dot(v_i, v_j) = (dot(S,S) - sum_i dot(v_i,v_i)) / 2
prediction = linear_prediction + F
```

Subtracting the squared norms removes each placement's interaction with itself. The sum includes every unordered pair, not just adjacent shapes. There are 1,035 pairs for 46 placements, but only 46 vector lookups and one reduction are needed. [Edax updates ternary indices incrementally](https://github.com/Yoka0014/edax-fm-reversi/blob/ae1f4b5d7e2b64c6c63a9a1f7eb4760f63aad240/src/eval.c#L955); [the FM sums are recomputed when scoring](https://github.com/Yoka0014/edax-fm-reversi/blob/ae1f4b5d7e2b64c6c63a9a1f7eb4760f63aad240/src/eval.c#L1253). It is not maintaining an NNUE accumulator at every move.

- [Layout](https://github.com/Yoka0014/edax-fm-reversi/blob/ae1f4b5d7e2b64c6c63a9a1f7eb4760f63aad240/src/eval.c#L480): 12 pattern types, 46 real placements plus a linear constant. The linear weights are symmetry-packed and indexed by 61 plies. The FM uses **one phase shared across plies**, but separate raw rows per placement, not a single folded table per shape. All 12 types are enabled by default. A pass swaps viewpoint without adding a placement.
- [Loader](https://github.com/Yoka0014/edax-fm-reversi/blob/ae1f4b5d7e2b64c6c63a9a1f7eb4760f63aad240/src/eval.c#L823): one signed-byte row of 32 components for each of 892,134 possible placement/configuration combinations. Opponent rows are derived by interchanging own and opponent digits, not by negating the factors. Two expanded perspectives cost 54.45 MiB **in addition to** linear weights.
- [Arithmetic](https://github.com/Yoka0014/edax-fm-reversi/blob/ae1f4b5d7e2b64c6c63a9a1f7eb4760f63aad240/src/eval.c#L1299): with integer vectors `z`, let `D = norm2(sum z) - sum norm2(z)` where `norm2` means squared Euclidean norm. Edax adds `trunc(128*D/(2*128^2)) = trunc(D/256)` to the linear sum in 1/128-disc ticks. [Midgame](https://github.com/Yoka0014/edax-fm-reversi/blob/ae1f4b5d7e2b64c6c63a9a1f7eb4760f63aad240/src/midgame.c#L29) then rounds to whole discs and bounds the heuristic inside +/-64. Stello uses different units.
- [Error-model follow-up](https://github.com/Yoka0014/edax-fm-reversi/commit/9ebf7325aab43bf3c7eed0b631cdcfaad1b561f1): the author's separate `feature/eval-sigma-refit` branch reports underestimating score differences near the solve boundary by up to 34% in an earlier fit. [The previous trial](https://github.com/Yoka0014/edax-fm-reversi/commit/49edc1c7bd0703cfa261209145f91bcc6a3e2f90) reduced nodes but increased wrong moves/scores on its level-18 panel. This is **not** in the local master. Measure live cut errors by distance to handover; do not copy coefficients.

### Where the weights are and how to distinguish them

I inspected both public Windows archives in memory, without running downloaded programs. Use the fork's release asset, **not the stock link in the fork README**, for FM.

| Source or payload | Bytes | SHA-256 |
|---|---:|---|
| [FM release ZIP](https://github.com/Yoka0014/edax-fm-reversi/releases/download/v4.6/edax-fm-4.6-MS-windows-x86.zip) ([published digest](https://api.github.com/repos/Yoka0014/edax-fm-reversi/releases/tags/v4.6)) | 30,768,933 | `988c5963de2d2360a0bbfc38a80be5f8450a9fe96fb4a36c2b92d97965fdd289` |
| FM `data/eval.dat` | 42,500,724 | `f81461e05b41f5aed12a7df7d3b3cb0d3795f46124f76c7b0cdc965716d9ccdc` |
| [Stock Edax 4.6](https://github.com/abulmo/edax-reversi/releases/tag/v4.6) `data/eval.dat` | 13,952,436 | `f8b2299612d9fa4414157e70e932636e33111c2602d0c2fc382a7d90ef21b792` |

The FM size checks exactly: `28 + 61 * 114,364 * 2 + 892,134 * 32`. All 892,134 vector rows had a nonzero component. The FM file's **linear weights differ from the stock ones**. Disabling the correction on that prefix is an ablation, not a fair stock baseline. Nor can a K=8 build safely read the K=32 tail as a smaller model: row strides, enabled placements and phase layout must match. For a source-controlled Edax comparison prefer one pinned July source with separate K=0/stock and K=32/FM builds. The [stock-to-fork release comparison](https://github.com/Yoka0014/edax-fm-reversi/compare/713a434f13b3d15fb69c61b9ba3641aed82c496c...7174cf852ece188ffba9864068278521cd1bc04a) includes intervening non-evaluation changes; the [immediate pre-FM comparison](https://github.com/Yoka0014/edax-fm-reversi/compare/14f048c05ddfa385b6bf954a9c2905bbe677e9d3...7174cf852ece188ffba9864068278521cd1bc04a) isolates the much smaller change.

## 3. Static check on Stello positions

**This was an independent numerical reconstruction, not an engine match, retraining or a replication of the paper.** I decoded both files using the published feature order and packing. I checked the sum-of-squares identity against accumulated pair products and sampled explicit pair enumeration. For the [current Stello file](../Stello.Net/Book/stello-eval.bin) I checked the independent decoder against all 6,214 [fixture evaluations](../Stello.Cpp/tests/data/positions.txt#L10). No released executable was used to establish parity.

**Method to repeat:** on the [300 previously exposed exact roots](../Stello.Net/tools/Stello.Benchmark/Data/midgame-exact.txt#L1), reproduce every legal child and check against all 3,037 labelled moves. From the child's perspective Edax uses own/opponent/empty digits `0/1/2`, first square most significant. Use the child's occupied count minus four for the linear ply. Evaluate once, negate for the parent, and average the true disc loss of all top predicted ties, not the first move in the best-first file. For Stello use its [own digits and order](../Stello.Net/Stello.Engine/Evaluation/Patterns.cs#L6), [stage map and mobility](../Stello.Net/Stello.Engine/Evaluation/EvalWeights.cs#L132). Lower regret is better; MAE here is over **all children against perfect play**, not the trainer's relabelled Test MAE.

| Model, stored precision before final whole-disc rounding | Child MAE (discs) | Mean regret (discs/root) | Best-move credit |
|---|---:|---:|---:|
| Stock Edax 4.6 | 7.970 | 3.513 | 52.33% |
| FM release, linear prefix only (diagnostic) | 10.601 | 5.853 | 42.67% |
| FM release, complete | 7.613 | 3.047 | 54.50% |
| Stello P5.1, not a future SP05 result | 6.302 | 2.410 | 61.33% |

With Edax's final whole-disc rounding, the stock and full FM regrets were **3.517 and 2.938**. FM improved 79 roots, worsened 53 and tied 168. The paired change was **-0.579 discs/root**, approximate 95% interval **[-1.286, +0.128]** (average the three roots per source game, then mean +/- 1.96 standard errors over 100 games). The unrounded FM-minus-Stello contrast was **+0.637 [-0.023, +1.296]**. Neither comparison settles playing strength. The panel covers late positions, labels may overlap external training, and no search time was charged. **Neither the paper nor this probe isolates the causal benefit of FM on Stello's data.**

**Symmetry is the most useful design finding.** On all eight rotations/reflections of each of the [100 midgame boards](../Stello.Net/tools/Stello.Benchmark/Data/midgame.txt#L1), both linear Edax scores were invariant. With the released FM rows the rounded max-minus-min spread was nonzero on **100/100** boards (median 2, maximum 8 discs). Across the 300 exact roots the set of top predicted children varied on **181/300** after rounding, **144/300** before rounding, tracking each move through the transform. Stello's scores were invariant on all 3,037 children. As an exploratory diagnostic only, averaging the eight unrounded FM scores per child before choosing reduced regret to 2.520. That is not a proposal to pay for eight evaluations at runtime. It motivates tying rows during training and testing exact D4 invariance after quantization.

## 4. What to try in Stello

Start with the **SP05-selected linear model**, retain every linear pattern and the 2D mobility lookup, and fit only a correction. For the present [stello16 geometry](../Stello.Net/Stello.Engine/Evaluation/Patterns.cs#L317), use the four placements each of `corner9`, `edge+2x`, `hv2` and `center10` as a deliberately small pilot. This covers corner, edge, adjacent line and interior. The [leave-one-out audit](benchmark-results/p51_audit_stello16_loo.md) gives the folded counts, **not** evidence these are the best interactions. Recount if SP05 changes the geometry.

| One global int8 factor table | Active occurrences | Distinct stored rows | Uncompressed vector bytes | Extra raw lookup storage if expanded for two digit orientations |
|---|---:|---:|---:|---:|
| Four shapes, D4-tied, K=8 | 16 | 72,819 | 582,552 | 2,309,472 B |
| All stello16 shapes, D4-tied, K=8 | 64 | 319,950 | 2,559,600 | 9,797,760 B |
| All stello16 placements independent, K=32 | 64 | 2,449,440 | 78,382,080 | 156,764,160 B |

These are vector payloads only, not Brotli size, peak RAM or measured cache traffic. The pilot reads 128 logical factor bytes per score vs 1,472 for Edax FM. Even 16 short rows may miss 16 cache lines. Tying rows removes arbitrary orientation dependence but cannot by itself distinguish a pattern on the adjacent edge from the opposite edge given the same multiset. A negative small pilot tests that variant, not every spatial FM.

**Three implementation traps:**

1. Treat active placements as a **multiset**. If the same folded row occurs twice, its two occurrences contribute a pair. For a row repeated `c` times the derivative of `F` is `c*(S-v)`, not `c*(S-c*v)`. Start with small nonzero factors: all-zero initialization gives zero gradients. Check with finite differences. My arithmetic probes passed 161 derivative checks and 72 integer comparisons including duplicates and extreme values.
2. Use Stello ticks, not Edax's `D/256` or its final rounding. For scale `Q` and Stello units `u`, add `round_nearest_away(u*D/(2*Q*Q))` once to the existing raw value, **before** thresholds, clamping or negation. At `N=64, K=32`, all `-128` gives `sum_k S_k^2 = 2,147,483,648`, beyond signed int32. Use int64 for the scalar oracle, horizontal totals and rescaling. The [linear VPADDW guard](../Stello.Cpp/src/eval/weights.cpp#L152) is not an FM overflow proof.
3. [Stello's packed state](../Stello.Cpp/src/eval/patterns.hpp#L131) uses size-sorted slots, baked offsets, permutation and [odd-slot digit swaps](../Stello.Cpp/src/eval/weights.cpp#L182). Map semantic IDs to those addresses explicitly. [Bounded leaves](../Stello.Cpp/src/search/kernel.hpp#L121), [sibling ordering](../Stello.Cpp/src/search/engine_impl.hpp#L1715), MPC and [endgame ordering](../Stello.Cpp/src/endgame/search_impl.hpp#L116) do not all call the direct evaluator. A change only to the file reader or direct evaluator would not test FM in production.

**Bottom line:** enough information for an independent Stello experiment and an optional, separately identified Edax FM opponent. Not enough to assert an Elo gain or reproduce the authors' learning process. Follow [Stello 8.0 Phase 3](making-stello-8-0-plan.md#phase-3-evaluation-track-2--factorization-machine-evaluation) and [03 - Phase 3 Factorization Machine Evaluation.md](../Prompts/Making%20stello%208.0%20prompts/03%20-%20Phase%203%20Factorization%20Machine%20Evaluation.md) *(moved from second-pass Phase 6 / `SP06` on 2026-12-21)*. Use the public weights as an external reference only, keep them out of the repository, and train the Stello model on audited, permitted data.
