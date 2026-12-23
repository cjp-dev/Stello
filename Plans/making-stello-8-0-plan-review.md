# Stello 8.0 plan review - 2026-12-23

**Verdict: keep the evaluation-only milestone and both full data campaigns. Do not start generation yet.** Finish [7.0 Phase 6b and the release](making-stello-7-0-findings.md#large-memory-pages-and-hash-size-phase-6b), then prove the measurement tools in Phase 0. Keep the search fixed and test Linear, FM and NNUE in that order.

I read the December 23 project snapshot first, then reviewed the [8.0 plan](making-stello-8-0-plan.md) against the implementation and recorded results at `41f6882`. I revised the plan and aligned the [execution prompts](../Prompts/Making%20stello%208.0%20prompts/README.md).

## Findings and changes

1. **Protect the holdouts before calibration.** The [converter](../Stello.Net/tools/Stello.Trainer/ConvertCommand.cs#L468) puts exposed and confirmation families in the same MPC split. Above the sampling cap, [board indices](../Stello.Net/tools/Stello.Trainer/TrainingData.cs#L70) and [provenance indices](../Stello.Net/tools/Stello.Trainer/MpcCommand.cs#L108) can differ. The plan now requires a mixed-role alignment test, exposed-only fitting, audit-only confirmation and one final sealed Test comparison. This is a risk, not evidence that a reserve was used.
2. **Count usable examples, not files or gross rows.** The 10.7x volume gap is real; the [200-pair result](benchmark-results/match_sp05_dev200_A_vs_s2c2_k30mh.md#L15) of -14 Elo (95% interval -31 to +3) does not establish its cause. The core shortfall alone is about 69.6 million boards. The [trainer defaults to a two-million-row cap](../Stello.Net/tools/Stello.Trainer/TrainCommand.cs#L44), and [scalar deduplication](../Stello.Net/tools/Stello.Trainer/TrainCommand.cs#L702) does not deduplicate [sibling parents](../Stello.Net/tools/Stello.Trainer/TrainCommand.cs#L1191). Verify retained boards, groups, depths and weights across all stages. Test volume versus label depth after both campaigns.
3. **Make promotion reproducible.** Freeze the actual 7.0 hash/page settings, use a compatible build for both arms and verify all 105 deterministic results. Keep 5,500 colour pairs, family-level inference and the two-sided 95% threshold per track (97.5% each for a declared desktop/web pair). Report a multiple-comparison adjustment separately. Set numerical regression limits before fitting.
4. **Test the platform that will ship.** A separate web model must play its primary in a real browser. Linear, FM and unified candidates keep a native primary plus a browser regression check. Phase 0 must settle the smaller-web size definition and margin. Require [explicit VNNI support](../Stello.Cpp/src/core/cpu.cpp#L138), model identity and tested fallbacks.
5. **Release independently.** Keep the incumbent wherever a challenger fails. A web-only change keeps the v7 book byte-for-byte. If desktop/GGS changes, clear inherited deviations before [promotion](../Stello.Net/Stello.Engine/BookDeviationFiller.cs#L64), recheck [retained proofs](../Stello.Net/Stello.Engine/BookRecalculator.cs#L100) and verify the same 10,010 canonical keys. No adoption means no release.

## Verification boundary

Documentation only. Checked local links, tables, arithmetic and whitespace. The ignored SP05 checksum manifest was unavailable in this checkout, so the 20 hashes and reserve status remain Phase 0 checks. No engine changes, training, matches or release actions were performed.
