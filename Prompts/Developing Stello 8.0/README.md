# Developing Stello 8.0 - execution runbook

**Not a start order.** These starters implement the [development index](../../Plans/stello-8-development-index.md), not the investigation. Require a `ready` [R10 verdict](../../Plans/stello-8-replanning-findings.md#r10---review-and-hand-off--2027-01-01--source-checkout), a **separate owner request** and the applicable finite approvals. This pack grants **zero** spend, access or allocation. A suggestion for the next chat is not permission to run it.

The [owner answers](../../Plans/stello-8-replanning-findings.md#r07---owner-answers--2026-12-31--source-checkout) and [decision record](../../Plans/stello-8-development-index.md#decision-record) choose **FIX**: verify the core before buying labels, compare additive controls, small FM and compact neural correction on the same inputs, then consider growth. At most one native package can earn a single strength test. Keep A on the web. A better teacher, faster proof, cheaper example and stronger player are four different findings.

## Start one chat

1. At the repository root attach **one** starter below, or paste its contents with its path. Supply the instance, checkpoint, parent record and approval IDs, not private files. For example: `Run only CTL-01, checkpoint pin. Use the recorded START and O-S IDs below. Stop at the checkpoint handoff.` This is an invocation pattern, not an approval.
2. Read this runbook, the [route](../../Plans/stello-8-development-index.md#route-map), [stops](../../Plans/stello-8-development-index.md#owner-stops), [freezes](../../Plans/stello-8-development-index.md#freezes-and-re-entry), [common gates](../../Plans/stello-8-development-index.md#common-gates), the exact linked section and its cited evidence. Check the applicable [dispositions](../../Plans/stello-8-development-index.md#disposition-map). Read the signed parent entries and any partial handoff, not a previous chat. Recheck the tree, parsers, host, tool versions and actual loaded identities. Old plans, prompts and snapshot instructions are not authority. On conflict or a missing decision, identify it and **HOLD**.
3. **One named checkpoint per fresh chat**, in the order in the starter. If none is specified, take only the first pending one covered by the request and approvals. Split a large checkpoint further by a registered path, seed, device, shard or block **before** work. Record the finite list and one result per key; no changing the experiment or adding looks. Carry the same starter and instance into the next chat. A partial checkpoint is not a unit pass. Apply the exit only after every required checkpoint reconciles, or on a stated stop/bypass.
4. Before touching inputs, editing or running, check the [owner stops](#owner-stops) and ledger. If a required grant is missing, present the bounded request and wait. Use only the approved intersection of the starter's edit scope and the grant. Record the result and stop; never run a successor in the same chat.

## Host checks

- **S, source:** pin the actual tree, submodules and tools. For the paths under test verify [C++20](../../Stello.Cpp/CMakeLists.txt#L9), CMake/Ninja, Clang/LLVM or MSVC, the [repository SDK](../../global.json), and Emscripten and Node for WASM. A build directory or branch name is not a reference.
- **T, training:** require the custodian and [six blind checks](CTL-03.md), then attest the allowed views, CPU/GPU runtime, RAM/VRAM, free space and rollback space. The source checkout is not a substitute. [R10T](../../Plans/stello-8-replanning-findings.md#r10t-pin---revision-sources-host-and-o-t-scope) pre-verified `HOST-T` hardware and blind inventory (`2027-01-01`) while flagging that a GPU PyTorch/CUDA runtime is not yet installed; re-attest at `CTL-03`.
- **B, benchmark:** pin target CPU/ISA, power, affinity, physical/SMT placement, actual threads and per-instance pages. Reproduce controls there, never divide times from different hosts.
- **D, devices:** specify real fallback and capable CPUs, client loads, target browsers, isolation and absolute ceilings. Verify [achieved worker counts](../../Stello.Net/Stello.Web/wwwroot/js/engine-worker.js#L134); Node is not browser evidence.

## Unit map

Left link = fresh-chat starter; next link = controlling specification. Needs are conjunctive unless marked **or**. Each output is an **artifact type**, not a mutable file; record a new immutable ID and digest for each instance. B may coincide with S or T only after verification. Across hosts pass only permitted status, aggregate counts/results and digests. If a step needs actual bytes (e.g. the selected scorer at INT-01), verify authorized local availability and identity or HOLD. A digest is not the input or permission to copy it.

| Starter | Plan section | Needs | Host / stop | Output | Eligible next or exit |
|---|---|---|---|---|---|
| [CTL-01](CTL-01.md) | [Reference and instruments](../../Plans/stello-8-development-01-controls.md#ctl-01-reference-and-instruments) | START | S/B, O-S | REF | CTL-02; CTL-04 with INV |
| [CTL-02](CTL-02.md) | [Incumbent workloads](../../Plans/stello-8-development-01-controls.md#ctl-02-incumbent-workloads) | REF | S/B, O-S | BASE | CTL-05 with STREAM |
| [CTL-03](CTL-03.md) | [Blind inventory](../../Plans/stello-8-development-01-controls.md#ctl-03-blind-inventory) | START | T, O-T | INV | CTL-04 with REF |
| [CTL-04](CTL-04.md) | [Stream and truth](../../Plans/stello-8-development-01-controls.md#ctl-04-stream-and-truth) | REF, INV | S/T, O-S + O-T | STREAM | CTL-05 with BASE |
| [CTL-05](CTL-05.md) | [Support and cost](../../Plans/stello-8-development-01-controls.md#ctl-05-support-and-cost) | BASE, STREAM | T/B, O-T + O-L | Quote(0) | CTL-06@0 even at zero |
| [CTL-06](CTL-06.md)@i | [One early change](../../Plans/stello-8-development-01-controls.md#ctl-06-one-early-change) | Quote(i) | S/T/B, O-X if tested | EARLY(i) | EV-01@i including bypass, or LAST |
| [EV-01](EV-01.md)@i | [Seal the slice](../../Plans/stello-8-development-02-evaluation.md#ev-01-seal-the-slice) | EARLY(i) | T, O-L | SLICE(i) | EV-02@i or LAST |
| [EV-02](EV-02.md)@i | [Additive controls](../../Plans/stello-8-development-02-evaluation.md#ev-02-additive-controls) | SLICE(i) | T, O-L | ADD(i) | EV-03@i or LAST |
| [EV-03](EV-03.md)@i | [Small FM](../../Plans/stello-8-development-02-evaluation.md#ev-03-small-fm) | ADD(i) | T, O-L | FM(i) | EV-04@i even on arm failure, or LAST |
| [EV-04](EV-04.md)@i | [Compact neural bridge](../../Plans/stello-8-development-02-evaluation.md#ev-04-compact-neural-bridge) | FM(i), valid ADD(i) | T, O-L | NN(i) | EV-05@i or LAST |
| [EV-05](EV-05.md)@i | [One distinguishing check](../../Plans/stello-8-development-02-evaluation.md#ev-05-one-distinguishing-check) | NN(i) record | T, O-L if tested | CHECK(i) | EV-06@i including bypass, or LAST |
| [EV-06](EV-06.md)@i | [Judge the round](../../Plans/stello-8-development-02-evaluation.md#ev-06-judge-the-round) | CHECK(i), all arm records | T, O-L | ROUND(i) | EV-07@j if earned, EV-08 or LAST |
| [EV-07](EV-07.md)@j | [Price the next question](../../Plans/stello-8-development-02-evaluation.md#ev-07-price-the-next-question) | eligible ROUND(i), j=i+1 | T, O-L + O-I if binding | Quote(j) or decline | CTL-06@j or EV-08 |
| [EV-08](EV-08.md) | [Provisional selection](../../Plans/stello-8-development-02-evaluation.md#ev-08-provisional-selection) | accepted comparison or valid LAST | T, O-L | PICK | INT-01 or INT-08 |
| [INT-01](INT-01.md) | [Bind the scorer](../../Plans/stello-8-development-03-integration.md#int-01-bind-the-scorer) | PICK, REF | S/B, O-I | BIND | INT-02 or INT-08 |
| [INT-02](INT-02.md) | [Reprofile the player](../../Plans/stello-8-development-03-integration.md#int-02-reprofile-the-player) | BIND | B, O-I | PROFILE | INT-03 or INT-08 |
| [INT-03](INT-03.md) | [Live risk](../../Plans/stello-8-development-03-integration.md#int-03-live-risk) | PROFILE, STREAM join proof | T/B, O-I | RISK | INT-04 or INT-08 |
| [INT-04](INT-04.md) | [One dependent contrast](../../Plans/stello-8-development-03-integration.md#int-04-one-dependent-contrast) | RISK, PROFILE | S/B, T if needed, O-D if tested | DELTA | INT-05 if eligible, else INT-08 |
| [INT-05](INT-05.md) | [Package and platforms](../../Plans/stello-8-development-03-integration.md#int-05-package-and-platforms) | DELTA | S/B/D, O-I | PKG | INT-06, HOLD or INT-08 |
| [INT-06](INT-06.md) | [Lock or decline](../../Plans/stello-8-development-03-integration.md#int-06-lock-or-decline) | PKG, blind capacity update | S/T/B, O-I then O-F | LOCK or decline | INT-07, HOLD or INT-08 |
| [INT-07](INT-07.md) | [The only look](../../Plans/stello-8-development-03-integration.md#int-07-the-only-look) | signed LOCK, O-F | locked host + custodian, O-F | LOOK | INT-08 only |
| [INT-08](INT-08.md) | [Record and readiness](../../Plans/stello-8-development-03-integration.md#int-08-record-and-readiness) | any terminal record | S + owner, O-R for decision | CLOSE | END |

## Branch rules

- **START** after review and separate request: CTL-01 and CTL-03 are independent. Without verified T, only independent source work and separately priced public controls/proofs in CTL-01/02 survive. No substituted corpus. Insufficient fresh confirmation capacity alone need not stop approved research.
- Use the [round template](Round-template.md) from CTL-05 through EV-08. `Quote(0)` is only from CTL-05. Only a positive EV-06@i can propose EV-07@j; only that next quote feeds CTL-06@j. At most `@0 -> @1 -> @2`; an initial top-up leaves only `@1` possible. Attempts, not successes, consume slots. No same-index return. Neither a failed FM nor an unqualified teacher cancels the cheaper valid controls; a skipped neural bridge cannot justify growth.
- **Bypass** only where specified: record the premise, unchanged control and unused/spent slot. Do not bypass a missing mandatory check. **LAST** discards the provisional change, restores the last valid whole comparison and goes to EV-08, or to INT-08 if there is none. A shared defect invalidates all affected descendants.
- **HOLD** before access at any step for missing input, method, price or consent. No dependent work. Resume only by new request. On refusal, exhaustion, irreconcilable evidence or no useful route, retain the last uncontaminated control and send a terminal record to INT-08. After opening, the [INT-07 rule](INT-07.md) overrides ordinary recovery. No fallback finalist. **END** is a record, not a release.

## Owner stops

Apply the [full terms](../../Plans/stello-8-development-index.md#owner-stops) cumulatively, including when crossing hosts. Record the owner answer, unit/instance, controls, allowed inputs/edits, outputs, limits, failure and rollback rules **before** action. Price all arms, audits and recovery: jobs, passes, games, attempts, retries, wall, core/GPU hours, RAM/VRAM, storage and engineering time. Verify idle capacity; one heavy workload at a time. No standing time allowance, borrowing or post-result extension.

| Stop | Required grant |
|---|---|
| O-S | Source tools, builds, negative rehearsals and each public baseline/profile. Applies to new learning tools on S too. |
| O-T | Custodian's blind checks, then specific nonprotected views and exclusions. Never general data access. |
| O-L | Preregistered learning sheet, each paid lot, proposal, named discriminator and analysis. Fix support, anchors, precision, strata, seeds, contrasts, tie rule and costs before outcomes. |
| O-X | One priced early contrast at most; separate acceptance of measured net savings and new freeze. |
| O-I | Isolated teacher binding if needed, integration, profiling, risk, platform limits, rehearsal and blind design. No tuning by default. |
| O-D | One indicated dependent contrast at most, including any role change or refit and all rechecks. |
| O-F | Only after a feasible blind lock: named custodian, entire finite schedule and one global native debit before allocation or access. |
| O-R | Owner adoption or retention decision. Basic closure belongs to the originating approval. Separate prior approval for any additional reporting; Test only after irreversible decisions. |

**One L07-CAP**, across all parts, rounds and both architectures: 120 learning host-hours, 960 CPU core-hours, 60 GPU-hours, 32 GiB additional scratch, 100,000 trajectory games, 2,000,000 incremental label attempts including children and retries, 50,000 parent attempts. First limit binds. Count shared work once, including audits, failures, qualification, exports and refits. Two paired seeds, two entry arms plus controls, **two** acquisition attempts total, **one** proposed teacher switch and **one** predeclared distinguishing check. First deficient cell: at most 4,096 scalar jobs **or** 256 whole parents. Not targets. Check reserved, used, remaining and worst-case completion before every action. Cost nonlearning work separately; do not shift learning costs.

Book and ponder off, no book or match training seeds. No book development, UI/server features, imported implementations/weights/data, version change, publication or live action. Follow [notices and data terms](../../THIRD-PARTY-NOTICES.md). No protected input for development; keep reserves, confirmations and Test closed. A blind count is not an allocation.

**Git workflow (`feature/stello-8.0`):** Keep `main` untouched at the pre-development baseline (`bb5aa83f66a26d1779ecd75aa63776b1fdd741a5`). Authorized Stello 8.0 development work lives on branch `feature/stello-8.0`. Agents **may commit** clean, verified checkpoint changes (authorized source/test/plan edits and blind-safe `Plans/stello-8-development-findings.md` handoffs) onto `feature/stello-8.0` after verifying `git status` excludes `scratch/`, `Training data/`, model weights, and any private/protected data. Agents **must ask the owner before pushing** `feature/stello-8.0` to a remote. Never commit to `main`, push to `main`, force-push, merge to `main`, tag, or bump versions without explicit owner approval.

## Tool boundaries

These are **source-checked interfaces**, not a script or proof that a tool is built, safe for a given input, or sufficient. Check again at the execution pin. A missing capability must be scoped, approved, built and tested on synthetic/permitted inputs before use, or HOLD. Never assume an artifact ID below is a command.

- [Native presets](../../Stello.Cpp/CMakePresets.json): from `Stello.Cpp`, configure `cmake --preset clang-release`, build `cmake --build --preset clang-release`, test `ctest --preset clang-release --output-on-failure`; substitute the approved preset. From root, [solution](../../Stello.Net/Stello.Net.slnx) `dotnet build Stello.Net\Stello.Net.slnx -c Release -warnaserror -p:StelloWasmThreads=required`, then `dotnet test Stello.Net\Stello.Net.slnx -c Release --no-build` on the verified build. Require [threaded staging](../../Stello.Net/Stello.Web/Stello.Web.csproj#L121) and `node --test Stello.Cpp\tests\wasm\engine.test.mjs Stello.Cpp\tests\wasm\engine-mt.test.mjs`. Isolate tests from private inputs. Check actual coverage, optional skips and stale outputs.
- [Benchmark](../../Stello.Net/tools/Stello.Benchmark/Program.cs#L113): `mid-bench` accepts `--depth`, `--selective off` for Stello; `solve-bench` accepts `--from` and `--to`. Both have `--positions`, `--passes`, `--threads`, `--hash-bits`, `--eval` for current Stello. [Per-ID minima](../../Stello.Net/tools/Stello.Benchmark/BenchCommands.cs#L179) and [overlap-only comparison](../../Stello.Net/tools/Stello.Benchmark/BenchCommands.cs#L229) are not complete-result or wall-time gates. `parity-data` is not that exporter; its [`--split <folder>` mode](../../Stello.Net/tools/Stello.Benchmark/ParityCommands.cs#L454) reads Test and is excluded. `mid-quality` is not a live decision census.
- [Match](../../Stello.Net/tools/Stello.Benchmark/MatchCommands.cs#L31): `match --a ... --b ... --starts ... --workers ... --name ...`, optional [`--trace <file.csv>`](../../Stello.Net/tools/Stello.Benchmark/MatchCommands.cs#L57) and `--resume`. Only `--resume` is a flag. Use explicit inputs. [Timed current sides](../../Stello.Net/tools/Stello.Benchmark/MatchCommands.cs#L255) take `time-ms=` **or** `game-s=`, `threads=`, `hash-bits=`, `book=off`, `ponder=off`, `eval=`. No `stello-v7`. [stello-lib](../../Stello.Net/tools/Stello.Benchmark/MatchCommands.cs#L358) is match-only, distinct library name, absolute `lib=` and `sha256=`, no evaluator override, search switches, `ponder` key or standard levels. Verify actual embedded behavior. Default output includes reports under `Plans\benchmark-results`; require isolated private output **before** restricted use. Neither [journal](../../Stello.Net/tools/Stello.Benchmark/MatchJournal.cs#L250) nor [pair intervals](../../Stello.Net/tools/Stello.Benchmark/MatchReport.cs#L102) implement the full lock.
- [Trainer](../../Stello.Net/tools/Stello.Trainer/TrainerProgram.cs#L67): pattern `train`, `eval-val`, `eval-regret`, `crosscheck-a1`, `verify-split-v6`, `relabel-a1`, `selfplay-a1`, `mpc`, `mpc-end` and the read-only `blind-audit` verifier (added in [R10T](../../Plans/stello-8-replanning-findings.md#r10t-pin---revision-sources-host-and-o-t-scope)) exist. They do **not** collectively provide a restricted training exporter, exact consumption replay, independent policy/teacher controls, FM/neural training or a live risk audit. Do not run mixed readers or defaults. [report](../../Stello.Net/tools/Stello.Trainer/ReportCommand.cs#L37), `regret-set-v6` and [implicit regret inputs](../../Stello.Net/tools/Stello.Trainer/RegretCommand.cs#L186) are not development routes. Never remove exclusions to make a run possible.

## Record and resume

Use **one writer** for `Plans\stello-8-development-findings.md`, **not** the investigation findings. Create it only at the first authorized development start; the other start appends. If writing is not yet authorized, return the blocker in chat. Never overwrite earlier decisions. Append one handoff per checkpoint including failures and bypasses:

```text
Unit@instance / checkpoint / run ID / parent entry and input IDs + digests
Request and approvals / pin, host and active configuration / evidence and counterevidence
Registered coverage, method, tolerances, failure rules / actual tests and denominators
Output IDs + digests / permitted results and uncertainty / absences, faults, invalidations
Costs, exposures and slots: before, reserved, used, remaining / last good tuple
Status / next missing checkpoint or eligible unit and prerequisites / owner stop
```

Keep private manifests, keys, rows, paths, starts, journals, raw runs, checkpoints and traces local. Distinguish scheduled, completed, censored, invalid and `not run`. On interruption drain, quarantine partials and append the last atomic boundary. On a new request verify grants, identities, digests (including immutable `main` baseline `bb5aa83f...` and current `feature/stello-8.0` `HEAD`), exclusions, completed keys, sampler/RNG/optimizer cursor and remaining limits. Continue only provably missing work of the same identity. Otherwise restore the last reconciled **whole tuple**, invalidate affected descendants and obtain a new authorized ID for affected work. Never pool across a change, refund a slot or reopen spent evidence. Apply the [invalidation table](../../Plans/stello-8-development-index.md#freezes-and-re-entry), even after a successful change.
