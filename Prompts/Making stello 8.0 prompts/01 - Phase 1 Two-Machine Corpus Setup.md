# Stello 8.0 Prompt 01 — Phase 1: Two-Machine Corpus Setup

- **Recommended Agents:** Part A on the **Ryzen**: the Stello agent there (Google Antigravity, **Neon** · `Medium`). Part B on the **laptop**: Claude Code or the owner, running the commands Part A prepares.
- **Session Mode:** **Fresh conversation** on each machine.
- **When:** after the AVX-512 blocker is fixed. It may run before `v7.0` ships, and before Prompt `00`.
- **Gate:** the setup checklist in [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md#two-machine-setup-decided-2026-12-21). Both campaigns (Prompt `01a` on the laptop, `01b` on the Ryzen) start only after it passes.

---

## Role & Mission

Phase 1 runs on two machines at the same time (decided 2026-12-21):

| Machine | CPU | Code path | Workers | Runs |
|---|---|---|---|---|
| Laptop | Intel i7-12850HX, 8P+8E cores / 24 threads, no AVX-512 | V3 (AVX2) | `12` | Phase 1a (Dataset 1), `--shard 1..10` |
| Ryzen | Ryzen 7 7800X3D, 8 cores / 16 threads, AVX-512 | V4 | `8` | Phase 1b (Dataset 2), `--shard 21..29`, after the Stello 7.0 book build |

Every worker runs a single-threaded fixed-depth search with no time limit, so the rows depend only on the inputs, the engine and the seed. Your job is to prove that before a week of compute starts. Use one frozen engine on both machines, give the laptop the same inputs, and show that a small shard is byte-identical on both machines.

**Do not change search, evaluation or trainer code, do not train models, and do not touch any confirmation reserve.**

---

## Part A — Ryzen

1. Read the newest `Content and state of the Stello project as of YYYY.MM.DD.md`, [making-stello-8-0-plan.md](../../Plans/making-stello-8-0-plan.md) (`## Phase 1`, including `### Two-machine setup`), and [README.md](README.md).
2. **Check the blocker.** Confirm that the "Open blocker" in [making-stello-7-0-findings.md](../../Plans/making-stello-7-0-findings.md#open-blocker-found-2026-12-21-the-windows-stello_enginedll-crashes-on-cpus-without-avx-512) is closed. If it is still open, stop and tell the owner.
3. **Freeze the corpus engine.**
   - If `v7.0` has shipped, use `Stello.Cpp/ref/stello_engine_v7.dll` from Prompt `00`.
   - Otherwise build `clang-release` on `feature/stello-7.0` at the commit that contains the blocker fix. Run the `zmm = 0` audit and the `5/5`-path `105/105` signature parity, then copy the DLL to git-ignored `Stello.Cpp/ref/stello_engine_v7pre.dll`.
   - Record the commit, the byte size and the SHA-256, and check `Stello.Net/Book/stello-eval.bin` (`6840E3C0...`).
   - Build `Stello.Trainer` (`-c Release`) at the same commit. Stage the corpus DLL into its `bin/Release/net10.0/` and verify the SHA-256.
4. **Write the target table, if Prompt `00` has not run yet.** This is the `StageLedger` per-stage deep-row and complete-sibling-group counts (`d=12..58`) of `A_P51`'s legacy training data and of the clean `SP05` corpus.
5. **Package the laptop's inputs.**
   - Verify `Training data/sp05-manifests/manifests_sha256.txt` (all 20 hashes).
   - Write a SHA-256 manifest covering `Training data/sp05-bin-v7/`, `sp05-clean-r/`, `sp05-s2-c1/`, `sp05-s2-c2/` and the corpus DLL.
6. **Write `Training data/v8-corpus/corpus_setup.md`** (git-ignored; it travels with the data). It holds:
   - the corpus engine (name, commit, size, SHA-256) and the `Stello.Trainer` commit;
   - the input manifest and the target table;
   - the exact determinism-shard commands (`relabel-a1` and `selfplay-a1`, `--shard 99`, a fixed `--seed` for `selfplay-a1`, `--exact-timeout-s 0`, a small `--train-per-discs` and game count chosen to finish in about 5 minutes, into a scratch folder);
   - the shard numbers and seeds reserved for each campaign.
7. **Run the determinism shard on the Ryzen.** Record the SHA-256 of every output file (`.lab`, `.sib`, `.prov`) in `corpus_setup.md`.

## Part B — Laptop

1. Copy the folders from Part A step 5, the corpus DLL and `corpus_setup.md` into the same paths on the laptop. Verify every file against the manifests, and require `>= 40 GB` free on `C:` after the copy.
2. Check out the same commit as in `corpus_setup.md` and build `Stello.Trainer` (`-c Release`). Stage the corpus DLL and verify its SHA-256.
3. Run the same determinism shard with the same commands. Compare every output file's SHA-256 with the Ryzen's.
4. Prepare the laptop for a run of about a week: mains power, sleep and hibernation off, Windows Update restarts paused, nothing heavy running.

## Result

- **Every hash matches:** record "two-machine setup passed" with the hashes in `corpus_setup.md`. Prompt `01a` can then start on the laptop, and Prompt `01b` on the Ryzen once the Stello 7.0 book build has finished. Each campaign still needs its own calibration and `> 24 h` owner approval.
- **Any hash differs:** stop. Neither campaign starts. Report which files differ and at which disc counts, and ask the owner.

Nothing in this prompt is committed. The Ryzen agent copies the setup record into `Plans/making-stello-8-0-findings.md` when that file exists (Prompt `00`, or the Gate D8a handoff).
