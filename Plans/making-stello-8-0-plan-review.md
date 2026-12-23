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

## Second review (Claude, 2026-12-23)

**Verdict: the review above is sound and I kept its structure.** Five things needed correcting. The owner decided the first and the last.

**Checked:** every linked code line, the trainer flags I looked up, and the arithmetic (69.6 million boards, 1,056,000 groups, 38 matches and 41,168 games). I found no errors there.

| # | Problem | Change |
|---:|---|---|
| 1 | **The gates could reject a stronger evaluator by chance.** The plan required the primary match and also lower `d=3` regret, lower static errors and a score above 50% on 300 pairs at 2 s. A truly +7 Elo evaluator passes the primary 96% of the time, but that 2 s check only 80%. The shipped evaluator `A` itself had worse `d=3` regret than Tier 2 on both test sets, although it plays better. | The primary match proves strength. Every other check is a guardrail that rejects only a clear regression. The 2 s check uses all 587 pairs; with a limit of 49%, a +7 Elo evaluator passes 99% of the time. See [protocol item 6](making-stello-8-0-plan.md#common-promotion-protocol). |
| 2 | **Finding 1 above sounds more serious than it is.** The row misalignment is real, but only above 500,000 rows per disc count. The current files have about 0.2 million. | The plan says that no result is affected. The fix stays in Phase 0. |
| 3 | **The data targets had no supply or time check.** The floors need about 125 million distinct boards, so 170 hours or more, not 100. Relabelling cannot reach the floor at 16 to 18 discs, because there are too few source boards. | Supply table and time added to [Phase 1a](making-stello-8-0-plan.md#corpus-contract-for-both-campaigns). Self-play must supply part of every floor. |
| 4 | **The generator defaults are too low for these campaigns** (for example play depth 6 and 45,000 roots per disc count). | The corpus contract lists the flags that must be set. |
| 5 | **Prompt `00` was too large for one conversation.** It mixed long baseline runs with new audit code and owner decisions. | Split into `00a` (setup and baselines) and `00b` (tools, rehearsals, decision sheet). |

Two smaller changes are my own judgement:

- **Phase 2 tests the data weighting first,** because the new corpus reverses the ratio of deep to background rows.
- **An enumerated `4A` table may also qualify by Phase 2's development rule,** because it costs no speed.

**Not checked:** the SP05 files are not in this checkout, so the 20 hashes, the reserve status and the real board counts remain Phase 0 checks. The supply numbers are calculated from the conversion rules, which predict the total training rows to within 1%. The pass rates are calculated from the pair spread measured in 7.0. I ran no builds, tests or matches.
