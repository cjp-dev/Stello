# Round handoff - reusable form, not a runnable unit

Use with the [unit map](README.md#unit-map), [round contract](../../Plans/stello-8-development-02-evaluation.md#round-contract) and [freeze rules](../../Plans/stello-8-development-index.md#freezes-and-re-entry). Start with [CTL-05](CTL-05.md) for `i=0` or [EV-07](EV-07.md) **after** an eligible [EV-06](EV-06.md) for `j=i+1`. Fill a new entry in `Plans\stello-8-development-findings.md` at each checkpoint. Never edit this form to hold results.

Use unique immutable run and artifact IDs plus full SHA-256 digests. `D_i` etc. describe roles, not reusable IDs. Bind every output to its exact inputs; a change creates a new object and a new comparison where affected. Never resolve `latest` or infer identity from a directory, index, version or checkpoint name. Reference private objects only by permitted attestations/digests. Mark unresolved mandatory inputs `unknown` and HOLD; use `not applicable` only with a reason.

Fill fields as they become due. For CTL-05 the parents are BASE and STREAM; for EV-07@j the parent is ROUND(i). The new quote and its lock are **outputs** of that work, then **inputs** to CTL-06 and the comparison. Do not require a quote to draft itself.

## Entry - before work

```text
Record ID / unit@slice / checkpoint and finite work keys / request / approval IDs
Parent record ID + digest / attested core or prior ROUND ID + digest
Last good D,S,P,T, scorer and environment IDs / rollback verification ID
Quote ID + digest / premise and single varied factor / unchanged counterfactual IDs
Input IDs + digests:
  REF, BASE, INV, STREAM / tools, custodian, host and exposure attestations
  S: build, loaded hashes, ABI, ISA, roles, actual mid/end tables, options, clocks,
     workers, TT bytes, pages, clears, warm state, proof and timing conventions
  P: permitted Train origins, trajectory model, reach, depth/hash, exploration,
     sampling probabilities, seed/order map, quotas and masks
  T: label engine, S, scorer, cutoffs, depths, windows, resets, workers, truth rules
  D parent: sources and lineage, active view, exclusions, weights, caps and consumption
  Fixed and rotating exposed families / all-child exact and independent early anchors
  A / additive controls / two paired seed maps / recipe, optimizer and export contract
Lock: required cells, denominators, support, precision, all contrasts and looks,
      tie/selection rule, thresholds, harms, censoring, stop rules, optional trigger
Ledger ID: granted, reserved, used, remaining, worst case through controls and rollback
Slots before: acquisitions / proposed switch / discriminator / early / dependent
```

At `@0` preserve historical core lineage; reproduced A supplies new play and labels only. Use zero additions unless a blocking shortage is proved. Enter the acquisition ID and debit once at **first acquisition or qualification work**, even if it fails. Carry that same debit into EV-01. A top-up consumes one of two attempts; every later slice costs one. No `@3`, retry-as-new-question, refund or reserve use. Track all seven [learning limits](README.md#owner-stops) and separately granted costs.

## Checkpoints - append, do not replace

| Starter | Immutable output ID + digest to bind to the next input |
|---|---|
| [CTL-05](CTL-05.md) or [EV-07](EV-07.md) | `Quote(i)` with ordered permitted job/prefix specification, qualification if needed, price, no-addition control, previous teacher and fallback; or terminal disposition |
| [CTL-06](CTL-06.md) | `EARLY(i)` including bypass or tested slot, approved effective S, repeated controls and reconciled quote |
| [EV-01](EV-01.md) | `SLICE(i)` with proposed D and counterfactual IDs, source/teacher lineage, active deltas, ordered scalars, complete parents, children, masks, pair masses and audit |
| [EV-02](EV-02.md) | `ADD(i)` with L0 raw base and L+ controls by seed, actual consumption, objective, stopping, optimizer/restart and oracle digests |
| [EV-03](EV-03.md) | `FM(i)` with F16 K8 exports and diagnostics per seed or explicit arm failure |
| [EV-04](EV-04.md) | `NN(i)` with same-input W32 exports and direct comparison or recorded failure/skip |
| [EV-05](EV-05.md) | `CHECK(i)` with one registered contrast and tests or unchanged bypass, global slot balance |
| [EV-06](EV-06.md) | `ROUND(i)` with signed verdict, accepted or restored tuple, separate decisions below |
| [EV-08](EV-08.md) | `PICK` references exactly one accepted comparison and its scorer/roles, or records retention |

For each paid checkpoint attach the **actual** coverage, command/config and tool digests, local atomic cursor, completed and missing counts, errors/rejects/retries, stage/source/role support, spend and next input ID. Keep both teachers' matched-spend views for a teacher trial. For each fit preserve data order, repeated indices, transformations, update counts, RNG, sampler, moments, steps, schedule, checkpoint, serialized and reloaded digests. A bypass or failed arm is a record, not invented model bytes.

## Verdict - no implicit promotions

```text
Output record ID + digest / exact parent IDs / registered vs observed denominators
Per contrast and seed: gains, adjusted intervals, upper harms, censoring, contrary cells
Fixed / rotating / largest-family removal / effective families / rare cells / pair mass
Marginal gain per 10 all-in hours / spend, slots and consecutive flats after this result
Student effect / teacher qualification and transfer / policy effect / corpus decision
Accepted D,S,P,T, scorer and environment IDs OR restored tuple and proof of rollback
Player candidate only / limitations / invalid descendants / next eligible ID and stop
```

Apply [L07-DEV and R06-STAT](../../Plans/stello-8-development-index.md#decisions-and-uncertainty). No growth on ambiguity, lost support, skipped bridge or exhausted limits. Only EV-06@i can justify a new EV-07@j; otherwise EV-08 on a valid comparison or [INT-08](INT-08.md) if none. On interruption use [record and resume](README.md#record-and-resume) and the last complete checkpoint, not a new slice. Stop after the requested checkpoint.
