# Stello 7.0 Prompt 06b — Large Memory Pages and Hash Size (Short Step Before Phase 7)

- **Recommended Agent:** **Single** · **Neon** `Medium`
- **Session Mode:** **Fresh conversation**, on the Windows PC with the 7800X3D
- **Branch:** `feature/stello-7.0`
- **Gate:** **LP7** (section 4)

## 1. Goal

Decide two settings before the Phase 7 baseline matches, so that the matches describe the engine that is released:

1. Does the hash table run faster in large (`2 MiB`) memory pages?
2. If so, does a table larger than `32 MiB` now pay?

The code is finished (2026-12-23) and was tested on Linux and partly under Wine. **Real large pages have never been used yet.** Read [the plan section](../../Plans/making-stello-7-0-plan.md#phase-6b-large-memory-pages-and-hash-size) first. Do not change the search.

## 2. Setup

1. **Give the account the right (once).** In a terminal started with "Run as administrator", from the repository root:
   `powershell -ExecutionPolicy Bypass -File Stello.Net\tools\enable-large-pages.ps1`
   Then sign out and in again. This works on Windows Home too. The owner does this step.
2. Use a terminal started with "Run as administrator" for everything below. `whoami /priv` must list `SeLockMemoryPrivilege` (`Disabled` is normal: Stello turns it on).
3. Restart the PC before measuring. Large pages need unfragmented memory, which gets scarce after long use.
4. Build and test `clang-release`: `5/5` CTest targets, then `Stello.Engine.Tests`. Also build the other C++ presets once: the Windows code has not been compiled with clang or MSVC yet.
5. **Check that it works:** `mid-bench` must print `large pages`, and with `$env:STELLO_LARGE_PAGES = 'off'` it must print `normal pages`. If it never prints `large pages`, stop and find out why.

## 3. Measurements (idle CPU, about 2 hours in total)

`off` and `on` alternate, so that heat and background work affect both alike:

```powershell
$bench = '<path>\Stello.Benchmark.exe'; $deep = '<path>\midgame-deep.txt'; $out = 'Plans\benchmark-results'
foreach ($round in 1, 2) { foreach ($bits in 19, 20, 21, 22, 24) { foreach ($pages in 'off', 'on') {
    $env:STELLO_LARGE_PAGES = $pages
    foreach ($t in 1, 8, 16) {
        & $bench solve-bench --from 40 --to 59 --threads $t --hash-bits $bits --out "$out\lp_ffo_${t}t_hb${bits}_${pages}_r$round.json"
    }
    foreach ($t in 1, 8) {
        & $bench mid-bench --positions $deep --depth 20 --threads $t --hash-bits $bits --out "$out\lp_mid_${t}t_hb${bits}_${pages}_r$round.json"
    }
} } }
```

- `hash-bits`: `19` = `32 MiB`, `20` = `64 MiB`, `21` = `128 MiB`, `22` = `256 MiB`, `24` = `1 GiB`.
- Every JSON file says in `LargePages` what the run really got. Discard and repeat an `on` run that says `false`.
- At `1t`, `off` and `on` must give identical nodes, moves and scores for the same size. Anything else is a bug.
- **Eight engines at once:** play `match --a time-ms=500 --b engine=stello-v6,time-ms=500 --workers 8 --max-starts 60` once with `off` and once with `on`, under different names (about `3` minutes each). Compare side A's nodes per second. Eight tables of `32 MiB` do not fit in the cache together, so large pages may help more here.
- `64 MiB` is the most telling size: it fits in the `96 MB` L3 cache, so a loss with `off` that disappears with `on` came from address lookups.

## 4. Decisions (Gate LP7)

1. **Large pages** stay on by default if they are not slower at `32 MiB`. Without the right nothing changes for anyone.
2. **Larger default for timed games:** only a size that beats `32 MiB` by at least `2 %` in total time, both with large pages, goes on to matches: `500 ms 1t` (all starts, about `30` minutes), then `2,000 ms 8t` (`--max-starts 300`, about `6.5` hours). Adopt it only if the lower end of the 95 % interval is above `50 %`.
3. **Larger size for solving and analysis only** may be decided on the benchmark alone.
4. **A larger default may apply only when the table really got large pages.** Everyone else keeps `32 MiB`.
5. No clear gain: keep `32 MiB` and go on to Phase 7. That is a valid result.

Present the table and your recommendation, and let the owner decide points 2 and 3.

## 5. Handoff

- Add the results to `Plans/making-stello-7-0-findings.md` under "Large memory pages and hash size", with a table per size: time and nodes per second, `off` and `on`.
- Update the snapshot, the Phase 7 prompt if a default changed (`hash-bits=19` occurs several times), and items 1–2 of Phase 1 in `Plans/making-stello-9-0-plan.md`.
- Commit on `feature/stello-7.0`, run `git fsck`, and ask the owner before pushing.
- **Next:** [07 - Phase 7 Final Matches, Docs and v7.0 Release.md](07%20-%20Phase%207%20Final%20Matches%2C%20Docs%20and%20v7.0%20Release.md).
