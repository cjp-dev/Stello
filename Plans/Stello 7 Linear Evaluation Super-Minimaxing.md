# Stello 7 Linear Evaluation Super-Minimaxing

**Independent review, 17 December 2026.** Phase 5, item 1 (1A-1D), from accepted Phase 4 `e16102f` through `1a70b4a`, `3aa9d11` and adoption `2394e65`. Sources: the [project snapshot](../Content%20and%20state%20of%20the%20Stello%20project%20as%20of%202026.12.17.md), [7.0 plan](making-stello-7-0-plan.md) (lines 31-41, 304-319, 337-340 and 394), [Phase 5.1 findings](making-stello-7-0-findings.md) (lines 573-691), implementation and saved results. No new matches or training.

## Decision

**Keep `p51-s16-t3pure-k50mh` as the working default and linear reference. Record it as an approved adoption after additional evidence, not a pass of the original Gate E7.** I would make the same practical choice. The most plausible interpretation is a small playing gain at essentially unchanged search throughput. There is no convincing evidence of a regression, but neither uniform superiority nor a particular Elo gain is established.

The distinction matters here. **49.2% was the lower confidence bound, not the score.** The candidate scored 51.0%. After seeing that bound, the project owner specifically requested the Edax matches to test whether the new evaluation was better against another engine. Using the same external opponent for both versions was a good way to check whether the gain extended beyond games between two very similar Stello players. It answers a different question from the original head-to-head gate.

| Question | Review finding |
|---|---|
| Did the primary 500 ms, one-thread match clear a lower 95% bound above 50%? | **No.** 598.5/1,174, 50.98% [49.20%, 52.76%]. The 2 s and eight-thread checks also lean positive but include equality. |
| Did the new weights improve results against Edax AVX? | **Yes on this schedule.** +49.5 timed points and +34.5 standard-level points. Across the eight equally represented settings, 56.11% -> 57.00%, or **+0.894 percentage points** [+0.047, +1.742]. That narrow positive interval is exploratory; the timed subset alone includes zero. |
| Did evaluation quality improve? | Static MAE and RMSE improved. Move regret improved at some depths but **not** at depth 3 on either panel, nor at depth 2 on the 300 exact roots. |
| Is the implementation sound enough to use? | The adopted binary, numerical evaluation and search signatures check out. There are material **experiment and audit** defects below. I found no corresponding scoring defect in the adopted `stello16` runtime. |
| Was the linear ceiling reached? | **Not established.** More data, weighting, filtering and shrinkage changed together. The best static model was not the strongest observed match candidate. |

## 1. What the matches show

### Direct comparison with Phase 4 + Tier 2

Side B is the candidate. Side A is the frozen Phase 4 library (SHA-256 beginning `C9C40820`), not the whole Stello 6 engine. Same move budget, threads, 19 hash bits and book off. This is the right control. The candidate used the file-loading path before adoption; the two engine binaries were not literally identical. `1t`/`8t` denote threads per engine, LOS means likelihood of superiority and pp means percentage points.

| Condition and source | B wins/draws/losses | Points | Game score [95% CI] | Elo [95% CI] | LOS | Pair-disc score |
|---|---:|---:|---:|---:|---:|---:|
| [100 ms 1t screen](benchmark-results/match_p51_pure_s16_pure_k50mh_100ms.md) | 251/138/211 | 320/600 | 53.33% [50.2, 56.4] | +23 [+2, +45] | 98.3% | 56.00% |
| [500 ms 1t primary](benchmark-results/match_p51_s16_pure_k50mh_vs_p4_500ms_1t_1174g.json) | 433/331/410 | 598.5/1,174 | 50.98% [49.20, 52.76] | +6.81 [-5.56, +19.20] | 86.0% | 50.34% |
| [2,000 ms 1t](benchmark-results/match_p51_s16_pure_k50mh_vs_p4_2000ms_1t_600g.json) | 211/201/188 | 311.5/600 | 51.92% [49.58, 54.25] | +13.32 [-2.89, +29.60] | 94.6% | 50.83% |
| [500 ms 8t](benchmark-results/match_p51_s16_pure_k50mh_vs_p4_500ms_8t_1174g.json) | 400/383/391 | 591.5/1,174 | 50.38% [48.74, 52.03] | +2.66 [-8.76, +14.09] | 67.6% | 52.21% |

- **The 8t merge is valid.** The [first 300 starts](benchmark-results/match_p51_s16_pure_k50mh_vs_p4_500ms_8t_600g.json) scored 297.5/600 and the [last 287](benchmark-results/match_p51_s16_pure_k50mh_vs_p4_500ms_8t_tail574g.json) 294/574. Their complete pair records concatenate exactly to the full file. Do not count the halves again.
- **The reported +6.5 Elo is reproducible.** Excluding the screen, 1,044/915/989 gives 1,501.5/2,948 = 50.93%, **+6.48 Elo**. Accounting for repeated starts gives approximately **[-0.94, +13.91] Elo**. Mean margin was only +0.042 discs/game. This is supporting evidence, not a replacement primary test.
- **Four positive estimates are not four independent confirmations.** Five `t3pure` candidates were screened at 100 ms. The largest result, +23 Elo, is the only nominally significant direct result, and is subject to selection. The screen has a Markdown summary, not the underlying pair JSON here. It should not set the expected gain.
- The first two commits explicitly retained Tier 2 pending the gate. The final commit followed the additional Edax evidence. Neither the positive results nor the subsequent decision changes the primary interval. Conversely, missing that threshold does **not** show the new evaluation is worse.

### The requested Edax follow-up

The useful quantity is **new Stello versus Edax minus old Stello versus the same Edax**, matched by start and colour. Each entry is 1,174 games per version, on [the same 587 starts](../Stello.Net/tools/Stello.Benchmark/Data/starts-v6.txt), book off, Stello hash bits 19 and Edax AVX 4.5.7 hash bits 21. Of 18,784 games, 16,436 were new; the two old 500 ms rows reuse Phase 4 checkpoint 2. The links below are to the actual pair records. Deltas use unrounded scores.

| Setting | Old points | New points | Gain | Old -> new game Elo vs Edax | Difference in Elo [paired 95% CI] | Pair-disc gain (pp) |
|---|---:|---:|---:|---:|---:|---:|
| 100 ms 1t | [641](benchmark-results/match_p51_edax_100ms_1t_old.json) | [637](benchmark-results/match_p51_edax_100ms_1t_new.json) | -4 | +32.1 -> +29.7 | -2.39 [-21.97, +17.20] | +0.34 |
| 100 ms 8t | [606](benchmark-results/match_p51_edax_100ms_8t_old.json) | [635.5](benchmark-results/match_p51_edax_100ms_8t_new.json) | +29.5 | +11.2 -> +28.8 | +17.52 [-0.05, +35.09] | +2.21 |
| 500 ms 1t | [620](benchmark-results/match_p4_vs_edax_avx_500ms_1t.json) | [627](benchmark-results/match_p51_edax_500ms_1t_new.json) | +7 | +19.6 -> +23.7 | +4.16 [-12.34, +20.66] | +0.60 |
| 500 ms 8t | [599](benchmark-results/match_p4_vs_edax_avx_500ms_8t.json) | [606](benchmark-results/match_p51_edax_500ms_8t_new.json) | +7 | +7.1 -> +11.2 | +4.15 [-10.82, +19.11] | +0.68 |
| 2,000 ms 1t | [608.5](benchmark-results/match_p51_edax_2000ms_1t_old.json) | [618.5](benchmark-results/match_p51_edax_2000ms_1t_new.json) | +10 | +12.7 -> +18.7 | +5.93 [-8.10, +19.96] | +3.15 |
| Standard L1 | [759](benchmark-results/match_p51_edax_lvl1_old.json) | [773](benchmark-results/match_p51_edax_lvl1_new.json) | +14 | +104.9 -> +114.0 | +9.14 [-8.72, +27.00] | +1.45 |
| Standard L5 | [752](benchmark-results/match_p51_edax_lvl5_old.json) | [756](benchmark-results/match_p51_edax_lvl5_new.json) | +4 | +100.4 -> +102.9 | +2.58 [-14.28, +19.43] | +1.87 |
| Standard L10 | [684](benchmark-results/match_p51_edax_lvl10_old.json) | [700.5](benchmark-results/match_p51_edax_lvl10_new.json) | +16.5 | +57.9 -> +68.0 | +10.09 [-6.46, +26.64] | +2.64 |

| Comparison | Old -> new points | Game gain in percentage points [95% CI] | Difference in pooled Elo [95% CI] |
|---|---:|---:|---:|
| Five timed settings, 5,870 games each | 3,074.5 -> 3,124 | +0.843 [-0.263, +1.950] | **+5.88 [-1.83, +13.59]** |
| Three standard levels, 3,522 games each | 2,195 -> 2,229.5 | +0.980 [-0.323, +2.282] | **+7.29 [-2.41, +16.98]** |
| All eight, 9,392 games each | 5,269.5 -> 5,353.5 | **+0.894 [+0.047, +1.742]** | Mixed schedule, not a timed rating |

**The follow-up strengthens the case for keeping the model.** Seven of eight game scores and all eight pair-disc scores improved. The timed gain came from **26 more wins, 47 more draws and 73 fewer losses** (2,277/1,595/1,998 -> 2,303/1,642/1,925). Across the full schedule the new model did better on 275 starts, tied on 85 and did worse on 227. Pair-disc improved by +1.62 pp [+0.16, +3.08].

Resampling whole starts gave a 95% interval of +0.05 to +1.73 pp for the game gain; resampling opening families gave +0.02 to +1.80 pp. The aggregate is just positive under both checks. This is evidence for the mix actually played, not eight separate wins at 95% confidence. The teacher checks against Egaroucid below are not playing matches; the external playing evidence here is specific to Edax AVX.

**Limits on the claim:**

1. The five timed settings alone went from 52.38% to 53.22% versus Edax. The new engine's +22.4 Elo over Edax includes the old engine's +16.5. For example, the new engine's 99.9% LOS at 500 ms 1t is **against Edax**; the paired LOS for improvement over the old evaluation there is only 68.9%. No individual old-to-new game contrast excludes zero.
2. The 100 ms 8t row contributes **29.5 of the 49.5 timed points**. Removing it leaves +2.97 Elo [-5.58, +11.52]. Restricting to the three freshly run timed comparisons gives +7.03 [-2.87, +16.93]. The positive direction therefore does not depend on reusing the two older controls, but the magnitude is uncertain.
3. The claimed agreement "within 0.6 Elo" is arithmetically true for **different schedules**. For just 500 ms 1t/8t and 2 s 1t, Edax gives +4.75 Elo. Also restrict 2 s to the same first 300 starts as direct play: 1,526.5 -> 1,537/2,948, **+2.48 Elo [-7.49, +12.44]**. That is compatible with the direct +6.48, not a precise replication of it.
4. The standard levels are useful because they remove the production clock and much selectivity, but they do not isolate a single leaf lookup. [Stello's level adapter](../Stello.Net/tools/Stello.Benchmark/StdLevelMatchPlayer.cs#L32) mixes native search, exact solving and, where needed, managed minimax. [Edax receives depth commands](../Stello.Net/tools/Stello.Benchmark/EdaxMatchPlayer.cs#L424). The combined eight-setting analysis is a **post-gate diagnostic**, not a predeclared replacement test. Pair-disc and game points also come from the same games.

### Statistical checks and provenance

I rebuilt the W/D/L, points, score, intervals, Elo, LOS, disc margins and pair-disc results from the two B margins in each pair for 22 JSON files (16 external, four direct including the `stello17` finalist, two 8t parts). They reconcile. I checked the arithmetic of the 11 summary-only screens/controls separately. All full panels match the start file in order, and the shorter direct runs match their stated slices.

- [Scoring](../Stello.Net/tools/Stello.Benchmark/MatchReport.cs#L92): map a B win/draw/loss to 1/0.5/0, average the two colours per start, then use the sample standard error over starts. Pair-disc instead scores the sign of the **sum of both disc margins**. The latter is a useful sensitivity check, not a second sample or the primary metric.
- For each Edax subset, average the paired scores over settings **within each start**, then take new minus old. Intervals are mean +/- 1.96 standard errors. For Elo, `g(p) = 400 log10(p/(1-p))`; use `g(new mean) - g(old mean)` and the standard error of `g'(new mean) * new_i - g'(old mean) * old_i`. For direct play, sum the condition scores per start, stratify at 300 (three observations versus two), and divide the sum and its standard error by 1,474 pairs. The bootstrap checks used 20,000 resamples with replacement, seed `20261217`, keeping both colours, both versions and all conditions together.
- I reproduce the published **93.9%** timed LOS by treating each start/setting difference as independent. Keeping repeated starts together gives **93.2%**; the standard-level figure is **93.0%**. These are normal-approximation directional statistics, not probabilities of a universal strength gain. The intervals describe variation across this opening sample, not machine drift, repeated candidate selection or other opponents.
- [The harness](../Stello.Net/Stello.Engine/BookMatch.cs#L248) warms the players, swaps colours and starts each game with fresh hash state. Timed Stello seconds/game changed by less than 0.4% in every old/new Edax row. No obvious clock advantage explains the gain. [Standard-level descriptions](../Stello.Net/tools/Stello.Benchmark/MatchCommands.cs#L571) omit the evaluation file even though the code passes it through. Timed reports name the file but do not hash it. The ignored journals and frozen DLLs were absent here. The saved outcomes are auditable; the historical binaries and every run setting cannot be authenticated from those outcomes alone.

## 2. Data and training implementation (1A, 1B)

### What was learned

This is **distillation of deeper search into the same fast additive evaluator**, not proof that linear patterns have converged. The new pool adds about 7% to the 237.45M Tier 2 pool, not a doubling to 10M deep rows per stage. That satisfies the plan's *deeper teacher* alternative. The reported blend was up to 10M background rows per disc count at weight 1, flagship at 4 and deeper data at 8. The 254.05M inventory includes validation and sibling children; it is not a count of unique, independent training examples.

[Label generation](../Stello.Net/tools/Stello.Trainer/LabeledData.cs#L340) handles passes, changes perspective on forced moves and solves late positions. The advertised depth 16 is a ceiling: opening labels use the low depth, and heuristic depth is capped at `empties - 9` (15/14/13 plies at 40/41/42 discs). The 43-disc relabel slice is exact at 21 empties; self-play roots and siblings use their own thresholds. [Self-play](../Stello.Net/tools/Stello.Trainer/GenerateA1Command.cs#L912) adds random choices and alternatives: the 15% alternative is a second **shallower** search excluding the winner, not necessarily the runner-up at depth 8.

The [teacher cross-check](benchmark-results/p51_crosscheck_d16.md) is reassuring: 0/190 exact discrepancies, and on 810 heuristic positions Stello differed from Egaroucid by 1.275 discs MAE and from Edax by 1.649. But [the check re-searches boards](../Stello.Net/tools/Stello.Trainer/GenerateA1Command.cs#L651), rather than validating the persisted scores, depths and kinds. It can fall back from an unsharded label file to Stage 0 validation, and from missing validation siblings to the test regret set. [Sibling agreement](../Stello.Net/tools/Stello.Trainer/GenerateA1Command.cs#L1269) also accepts a pair if **either** external gap reaches one disc and treats a tie as the `false` side of `>`. Thus 96.19% is a useful broad ordering diagnostic, not accuracy on close decisions or an audit of all stored labels.

### High priority: the evidence does not establish a fully unseen panel

1. **Match openings are eligible training seeds.** [The generator](../Stello.Net/tools/Stello.Trainer/GenerateA1Command.cs#L285) loads book and [match starts](../Stello.Net/tools/Stello.Trainer/GenerateA1Command.cs#L1120) on shards 0/1 and can include both roots and sibling groups. I replayed all 587 legal, prefix-free, D4-distinct starts. They represent just **106 canonical ply-8 families** (largest: 40 starts). Using the trainer's [split function](../Stello.Net/tools/Stello.Trainer/TrainingData.cs#L100), 549 starts map to Train, 26 to Validation, 10 to Test and 2 to Mpc. These are eligibility counts, **not proof that 549 rows were consumed**. Filters and caps apply, and both versions may benefit. Book off does not make this an unseen-opening experiment. Edax is an independent opponent, not an independent set of openings.
2. **The count differs by 34.** The six reported components sum to `5,537,139 + 105,000 + 205,000 + 3,570,000 + 4,437,337 + 2,752,555 = 16,607,031`. The reported bytes independently give `(399,702,352 - 4 * 283,402) / 24 = 16,607,031` under the [record layout](../Stello.Net/tools/Stello.Trainer/LabeledData.cs#L39). The verifier reports **16,606,997 checked**. [It skips a disc count](../Stello.Net/tools/Stello.Trainer/GenerateA1Command.cs#L794) if neither holdout has rows and accepts just one populated holdout. That could explain the gap; without the shards its cause is unknown. This is **not** evidence of 34 collisions.
3. **Missing data can look successful.** I reproduced exit code 0 and zero overlaps on zero samples with `verify-split-v6 --check-mpc on --strict on` and missing directories. [The validation command](../Stello.Net/tools/Stello.Trainer/ValAuditCommand.cs#L219) likewise returned MAE/RMSE 0.0000 on an absent validation directory. Require a manifest of expected slices and counts, explicitly account for genuinely empty holdouts and fail on missing inputs or an empty required panel.
4. **Zero overlap is scoped.** The logged check covers the new directory against Stage 0 board hashes. [Tier 2's record](making-stello-6-0-findings.md) (line 1296) documents Test, not both holdouts. [Exclusion during training](../Stello.Net/tools/Stello.Trainer/TrainCommand.cs#L76) is optional, off by default, and [missing files are skipped](../Stello.Net/tools/Stello.Trainer/TrainCommand.cs#L517). The code can filter both scalar sources and whole sibling groups; no saved final inclusion ledger proves the effective blend, all regret children, or family disjointness. The [transcript converter](../Stello.Net/tools/Stello.Trainer/ConvertCommand.cs#L243) has the family key; neither the 17-byte nor 24-byte record retains it. Preserve the key before augmentation. `--skip-existing-dirs` applies to relabels, not a global deduplication across self-play and all tiers.

The validation-only tools are an improvement over selecting shapes on Test. Several finalists and earlier generations of Stello nevertheless have published results on the **same** Test panels. That is not proof of training leakage, but those panels are now recurring diagnostics, not fresh confirmation.

### Optimizer and feature audit

The [scalar blend](../Stello.Net/tools/Stello.Trainer/TrainCommand.cs#L566) and [sibling differences](../Stello.Net/tools/Stello.Trainer/TrainCommand.cs#L718) use consistent child-perspective signs. Pairs at or below the larger of the minimum gap and summed uncertainty are skipped. The second sibling corpus gets twice the base pair multiplier under 8:4 weights. This is a squared score-difference objective, not just a win/loss classifier. Stronger [pair-weight variants](benchmark-results/p51_1b_trainloop_val.md) improved some regret measures while worsening calibration. Retaining the proven recipe was defensible.

The [multi-hop prior](../Stello.Net/tools/Stello.Trainer/TrainCommand.cs#L1327) mixes same-parity stages at distances 2/4/6 with factors 1/0.25/0.06 and support weighting. For supported, observed entries [post-shrinkage](../Stello.Net/tools/Stello.Trainer/TrainCommand.cs#L1489) uses `(n*w + k*prior)/(n+k)`. This borrows most for sparse entries without another lookup during play. The [post-only branch](../Stello.Net/tools/Stello.Trainer/TrainCommand.cs#L393) now preserves eligible checkpoints with little validation data. **`k=50` is a reasonable selected compromise, not an identified optimum.** `k=100` was slightly better on both validation MAEs and Test MAE. The five screens do not isolate the effect of `k`, hops or deeper data.

| Implementation finding | Consequence and recommended correction |
|---|---|
| **Material to 1C:** [the feature experiment](../Stello.Net/tools/Stello.Trainer/ValAuditCommand.cs#L560) appends `65 + 36 + 36 = 137` weights *after* 2D mobility, but [the fitter](../Stello.Net/tools/Stello.Trainer/TrainCommand.cs#L978) treats the last 256 weights as 2D mobility. | The first 137 of 256 residuals get the ordinary prior, while all 137 new slots get the mobility prior (normally 100 instead of 1). The control is also shifted. Pass an explicit mobility range and test the boundaries before treating [the cheap-feature rejection](benchmark-results/p51_audit_features_val.md) as conclusive. **The adopted normal layout has no appended slots.** |
| **Experimental options:** [Adam reset](../Stello.Net/tools/Stello.Trainer/TrainCommand.cs#L1237) clears only the first moment, not variance or the bias-correction clock. [Pair normalization](../Stello.Net/tools/Stello.Trainer/TrainCommand.cs#L1010) counts differing slots, not squared differences of folded multiplicities. | Rename or implement a full reset. A weight occurring twice versus zero times contributes `4 * lambda`, not `2 * lambda`, to the exact diagonal; swapped slots can cancel. Both options were off for the winner. |
| **Causal claims:** [rounding](../Stello.Net/tools/Stello.Trainer/CoordRoundOptimizer.cs#L261) returns differences in the validation-selected snapshot. [The CLI](../Stello.Net/tools/Stello.Trainer/TrainCommand.cs#L108) caps optimization at 20M rows, default 2M. | Zero retained flips does not establish float convergence over 31.8M rows. The reports also change several controls together. The claimed roughly 25 Elo late-weight cost and +18 to +44 Elo optimizer gain are hypotheses, not measured single-factor effects. |
| **Repeatability:** [self-play](../Stello.Net/tools/Stello.Trainer/GenerateA1Command.cs#L383) uses process-randomized `HashCode.Combine` and applies caps in parallel completion order. | A nominal seed is not a replay recipe. Preserve shard hashes and exact commands, or use deterministic batch seeds and deterministic admission order. |

## 3. Does the model make better moves?

Lower is better. `d=0` and `d=1` are the **same child evaluation**, not independent evidence. The 1,505-root panel mixes depth-16 and exact labels ([generation](../Stello.Net/tools/Stello.Trainer/GenerateA1Command.cs#L536), exact at up to 22 empties). Only the 300-root panel has exact game values for every alternative. The search used to choose a move is non-selective; that does not make heuristic teacher labels exact.

| Model and regret report | Test MAE / RMSE | Test regret d1 / d2 / d3 | Exact regret d1 / d2 / d3 |
|---|---:|---:|---:|
| [Tier 2](benchmark-results/t2_2b10m_regret_k30.md) | 3.5655 / 4.8154 | 2.346 / 1.673 / **1.344** | 2.413 / 2.093 / **1.427** |
| [s16 k30 single hop](benchmark-results/p51_test_regret_s16_pure_k30s1.md) | 3.5577 / 4.8081 | 2.270 / 1.658 / 1.380 | 2.380 / 2.160 / 1.487 |
| [s16 k50 multi-hop, adopted](benchmark-results/p51_test_regret_s16_pure_k50mh.md) | **3.5548 / 4.8037** | 2.282 / 1.659 / 1.384 | 2.407 / 2.153 / 1.487 |
| [s16 k100 multi-hop](benchmark-results/p51_test_regret_s16_pure_k100mh.md) | 3.5528 / 4.8012 | 2.326 / 1.654 / 1.388 | 2.380 / 2.120 / 1.507 |
| [s17 k30 single hop](benchmark-results/p51_test_regret_s17_pure_k30s1.md) | 3.5105 / 4.7697 | 2.255 / 1.608 / **1.323** | 2.447 / 2.040 / 1.753 |
| [s17 k50 multi-hop](benchmark-results/p51_test_regret_s17_pure_k50mh.md) | 3.5072 / 4.7651 | 2.248 / 1.609 / 1.324 | 2.473 / 2.040 / 1.767 |

**Static improvement is real in the saved summaries but modest:** -0.0107 MAE (0.30%) and -0.0117 RMSE (0.24%). [Rare-position MAE](benchmark-results/p51_audit_2b_s16_t3pure.md) fell by 0.4261 (8.1%), but those 893 cases are only 0.39% of 231,671. They contribute about 0.00164 of the total improvement; common positions contribute about 0.00831. [Buckets](../Stello.Net/tools/Stello.Trainer/A2AuditCommand.cs#L625) depend on the checkpoint counts and first model's shapes; do not compare different bucket populations as identical samples. Predictions outside 64 discs rose from 0.33% to 0.44%. The [old](benchmark-results/t2_winner_report.md) and [new](benchmark-results/p51_s16_t3pure_k50mh.md) 1,040,276-position game-end diagnostic worsened from 4.96/6.72 to 4.98/6.74. It was not the decision set.

**Independent exact-panel check.** I reproduced both sets of means with the native trainer and independently with exhaustive managed minimax over all 3,037 legal children in [midgame-exact.txt](../Stello.Net/tools/Stello.Benchmark/Data/midgame-exact.txt). Pairing new minus old regret and clustering the three related roots by each of 100 source games gives:

| Depth | Change in regret, discs [95% CI] | Roots better / worse | Exact best choices, old -> new |
|---|---:|---:|---:|
| 1 | -0.007 [-0.232, +0.219] | 7 / 7 | 184 -> 184 |
| 2 | +0.060 [-0.069, +0.189] | 6 / 8 | 193 -> 192 |
| 3 | +0.060 [-0.133, +0.253] | 6 / 6 | 211 -> 212 |

One more correct depth-3 choice can coexist with more costly mistakes. These results demonstrate **neither improved exact regret nor a clear regression**. There is also a measurable tie bias: exact moves are stored best first, [loaded in file order](../Stello.Net/tools/Stello.Trainer/RegretCommand.cs#L331) and [replaced only on strict improvement](../Stello.Net/tools/Stello.Trainer/RegretCommand.cs#L228). At depth 3 each model had five top-score ties with different true values. Averaging regret over tied choices instead gives **1.477 -> 1.510** (+0.033). Use a truth-independent tie rule. The [forced-child shortcut](../Stello.Net/tools/Stello.Trainer/RegretCommand.cs#L207) can also extend nominal depth by walking forced moves without decrementing the budget. None of these 3,037 children had zero or one reply; that shortcut did not cause this result.

**Why keep `stello16` rather than `stello17`?** The [shape screens](benchmark-results/p51_audit_stello16_replace4_2m_val.md) found a credible 64-slot alternative. `corner_core10` and `core_wings10` replace `d5+2x` and `cross`, increasing folded pattern weights from 319,950 to 348,462 per stage. On [flagship validation](benchmark-results/p51_t3pure_val_flagship.md) the s17 k30 early/late errors were 2.404/4.499 versus 2.707/4.481 for adopted s16; [deeper validation](benchmark-results/p51_t3pure_val_d16.md) shows the same trade-off. The [s17 k100 audit](benchmark-results/p51_audit_2b_s17_t3pure.md) even reached 3.5047 Test MAE. But s17 k30 had worse late exact depth-3 regret and scored [593.5/1,174 against Phase 4](benchmark-results/match_p51_s17_pure_k30s1_vs_p4_500ms_1t_1174g.json). The corresponding s16 advantage through the common opponent is only **+2.96 Elo [-13.46, +19.38]**, not a direct win. The smaller model is a prudent choice. A precise crossover at 40 discs, specific tactical causes and L3 as the cause of a 0.07-ply gap remain interpretations, not measured mechanisms.

## 4. ProbCut calibration (1D)

The [adopted model report](benchmark-results/p51_mpc_check_s16_k50mh.md) supports leaving both tables unchanged. At `1.65 / 1.96 / 2.33 / 2.58` standard deviations the shipped formulas give lower pooled exceedance than the corresponding fresh fits. Compare with the [Tier 2 check](benchmark-results/t2_mpc_check.md):

| Absolute error exceeding threshold (%) | Tier 2, shipped | New, shipped | New, fitted |
|---|---|---|---|
| Midgame, 39,248 depth pairs each | 8.89 / 5.27 / 2.97 / 1.98 | 8.83 / 5.34 / 2.95 / 1.99 | 9.01 / 5.36 / 2.98 / 2.03 |
| Endgame, 1,289 / 1,292 eligible rows | 7.53 / 4.81 / 2.17 / 1.24 | 7.43 / 4.49 / 1.93 / 1.32 | 8.44 / 5.26 / 2.71 / 1.70 (linear) |

**Do not translate this into "strictly conservative false-cut rates."** [Midgame](../Stello.Net/tools/Stello.Trainer/MpcCommand.cs#L467) and [endgame](../Stello.Net/tools/Stello.Trainer/MpcCommand.cs#L334) count absolute residuals from non-selective root searches, with multiple depths per position and filtered rows. They do not sample actual cuts conditional on the static precheck, window, direction, recursive search or stage. The [engine](../Stello.Cpp/src/search/engine.cpp#L59) uses default midgame `t=1.00` and timed [endgame stages 1, 2, 4](../Stello.Cpp/src/search/engine_impl.hpp#L257) (`1.13, 1.55, 2.32`). Even the two-sided normal reference at 2.58 is about 0.99%, not the observed midgame 1.99%. The validation is a useful stability check, not a guarantee.

The linked [s17 MPC report](benchmark-results/p51_mpc_check.md) names **`p51-stello17-t3-k200_rg50.bin`**, not the preserved `s17-t3pure-k30s1` finalist. Do not transfer that result to the latter. For any new candidate record the exact model hash, explicit `--split mpc`, counts, exclusions/timeouts and independently checked cut decisions. Both [calibration paths](../Stello.Net/tools/Stello.Trainer/MpcCommand.cs#L23) can otherwise default to Test when Mpc is absent.

## 5. Runtime, speed and verification

I extracted the Tier 2 model from `e16102f`, verified both SHA-256 values against the findings, and ran both through one freshly built MSVC Release engine, `v3`, one thread, 19 hash bits. This checks deterministic work, not the original machine's elapsed times.

| Suite | Tier 2 nodes | Adopted nodes | Change | Distribution |
|---|---:|---:|---:|---|
| [Depth 14, 100 roots](benchmark-results/v7.0-phase4/midgame-depth14.json) | 15,522,566 | 14,480,723 | **-6.71%** | Fewer on 44, more on 56; median per-root change **+2.26%**. Nine moves changed. |
| [FFO 40-49](benchmark-results/v7.0-phase4/ffo-40-49.json) | 604,458,453 | 557,501,107 | **-7.77%** | Fewer on 7/10. All ten exact scores and moves preserved. |
| [Depth 10 signatures](../Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt) | 2,775,295 | 2,810,549 | **+1.27%** | Seven moves changed. FFO 40-44 separately fell 3.41%. |

**Both headline reductions reproduce exactly, but they are concentrated.** The 20 roots with 42 empties saved 1,045,794 nodes, more than the entire depth-14 saving of 1,041,843; the other 80 together cost 3,951 more. FFO 48 supplied 35,118,666 nodes (74.8% of the net saving); excluding it leaves -2.38%. Midgame trees also change with the score and cuts. These are workload savings, not a general 7% faster evaluator or proof of better decisions.

- **Throughput:** Direct 500 ms 1t was 40.79M -> 40.85M nodes/s, 2 s 1t 46.71M -> 46.79M and 500 ms 8t 324.41M -> 325.49M. No material relative loss, but not a universal 47-55M 1t result. [Average depth](../Stello.Net/tools/Stello.Benchmark/MatchReport.cs#L28) is move-weighted over heuristic results, including selective terminal passes; it cannot locate the leaf distribution.
- **Cache:** [The FFI change](../Stello.Cpp/src/ffi/stello_ffi.cpp#L35) shares immutable, live, file-loaded weights by size and two content hashes. Lookup and recheck are locked; decoding is outside the lock, so simultaneous cold misses can temporarily allocate duplicates. This fixes a real comparison asymmetry, not an optimization of the built-in leaf loop. The Tier 2 null test went from [34.06M vs 35.39M](benchmark-results/match_p51_null_evalfile.md) to [35.54M vs 35.45M](benchmark-results/match_p51_null_cached_evalfile.md), **+0.25%**, not the snapshot's 0.03%. A single 100-game null is a sanity check, not hardware-counter proof of the cause. The uncached first s17 generation should not be used to price a training change in Elo.
- **Packaging:** [The adopted model](../Stello.Net/Book/stello-eval.bin) is 9,154,938 bytes (`6840E3C0...DB3AE`), +233,285 bytes (+2.61%) over Tier 2 (`C56FC7CF...AB8F8`). Both remain Format v4, 60 stages, 16 units/disc, 64 pattern slots, 96 mobility weights and 256 residuals expanded into [one 48 x 48 table](../Stello.Net/Stello.Engine/Evaluation/EvalWeights.cs#L78). New pattern extrema -599/+674 satisfy the [packed sum guard](../Stello.Cpp/src/eval/weights.cpp#L152). The findings record 9,236,229/9,246,856 bytes Brotli for WASM ST/MT, the full builds, tests and zero-ZMM audit. They do not demonstrate a comparable before/after browser initialization, live RAM and move-speed budget for this model.
- **Focused verification here:** 14 native tests passed, including [all 105 signatures on supported tiers](../Stello.Cpp/tests/search_tests.cpp#L924), plus 11 filtered .NET tests (net10.0, installed SDK 11; the pinned SDK 10 was unavailable). Managed evaluation matched 6,214 fixture roots and 49,884 children. A separate numerical check matched 1,025 restricted one-ply scores **per path** for two explicit candidate instances, Tier 2, synthetic s17 and the embedded candidate. This goes beyond the [existing s17 smoke test](../Stello.Net/Egaroucid.Engine.Tests/StelloLibraryMatchTests.cs#L1098), which checks legality, not numerical equality. It does not verify the missing trained s17 binary. The full five-preset/WASM matrix was not rerun. No Stage 0/Tier 2/Tier 3 shards, checkpoints or calibration CSVs for these runs were available to regenerate the offline reports.

## Recommended handoff

1. **Keep both controls.** Use the adopted hash as the practical linear baseline and retain the Tier 2 blob and Phase 4 reference. Suggested record: *Adopted by owner decision after positive direct estimates and an Edax follow-up; original 500 ms CI and consistent exact-regret improvement not achieved.*
2. **Before reusing the pipeline**, make split checks require input coverage, reconcile the 34 records, preserve family and model manifests, remove oracle tie-breaking, correct the feature prior range and record calibration per actual finalist. Do not roll these audit defects into a claim that the deployed weights are corrupt.
3. **For a future confirmatory claim**, freeze one candidate, opponent mix, primary endpoint and stopping rule first. Use an unseen family panel, identical engine builds with both weight files, interleaved old/new external controls and paired records. At the observed primary pair SD of 0.220, detecting a true +6 Elo with 80% power at a two-sided 5% level would take roughly **5,100 independent colour pairs**, before family clustering. Repeating the same 587 openings is not equivalent. If that cost is unwarranted, keep the practical decision and the uncertainty together.
