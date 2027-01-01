# INT-02 - Reprofile the player

> **Suggested agent setup (optional, non-binding):** Instrumentation/analysis: VS Code + Antigravity extension — `Orchestrator` (Planner: `Gemini Neon High`, Executor: `Gemini Helium High`); timed `HOST-B` runs: `agy` CLI (VS Code closed) — `Gemini Neon Medium` (or `Gemini Helium High`).

Run **one checkpoint of INT-02 only** under the [runbook](README.md) and [INT-02 specification](../../Plans/stello-8-development-03-integration.md#int-02-reprofile-the-player). Reprofile the actual selected configuration before proposing any change. Require [BIND](INT-01.md), BASE, immutable incumbent, workload IDs, permitted exposure and finite **O-I** for matched target hardware, loads and clocks. No tuning.

**Evidence and controls.** [E06-P/C](../../Plans/stello-8-replanning-findings.md#r06-e---what-the-existing-evidence-resolves): concurrency confounds apparent scaling, and shortening a lock can lose useful work. Repeat the [CTL-02 matrix](CTL-02.md) with selective off first, then identical actual mid/end tables. Separate the incumbent engine from any early change. Keep public diagnostics separate from authorized exposed development. No reserve use.

**Tools and edits.** Only approved isolated profiling hooks, matched replays, tests and local analysis. `mid-bench`, `solve-bench`, `mid-quality` and `match --trace <file.csv>` do not supply joined role, completion or scheduler events. Verify capture, predeclared distortion and zero missing joins before interpreting; no probes in timed builds.

1. **load** - Compare common fixed work, each induced tree, matched masks, cold and two-engine retained sequences, then exposed equal-clock decisions. Hold admission and one side fixed. Isolate `1t/8w -> 1t/1w -> 8t/1w`, physical vs SMT and actual page/worker counts. Require [R06-TIME nulls](../../Plans/stello-8-development-index.md#wall-time).
2. **work** - Per workload connect actual D/role counts to latency, distinct lines, misses and bandwidth. Include updates without scoring, copies, setup, resets and simultaneous engines. Measure leader availability, first cut, extra nodes, opportunities before the eldest, denied/no splits, attempts vs useful claims, idle stalls, cancellation and completed descendant reuse. Do not add overlapping CPU to wall.
3. **clock** - Separate move limits from current game banks. Trace completed ordinary depth through `e-8`, slack, vote, partial witness, handover, stages 1/2/4, WLD/Exact, retries, overruns and next-turn proof. Distinguish fixed allocation replay from evolving banks. Censor unfinished durations; do not count them as zero or recoverable waste.

**Exit.** Save `PROFILE` with clean cost ratios, headroom, exposed decision losses, complete trace and distortion results, conservative recoverable wall net of lost cuts, warming and engineering, and **one ranked question or none**. No signal means unchanged behavior, still [INT-03](INT-03.md). Missing controls: HOLD. Infeasible even at credible minimum role cost: preserve separate teacher evidence, restore A and close at [INT-08](INT-08.md).

**Record/resume.** Append to `Plans\stello-8-development-findings.md` per [handoff rules](README.md#record-and-resume). Drain workers, isolate partial traces and recheck order, load, banks and complete block IDs before continuing. Stop.
