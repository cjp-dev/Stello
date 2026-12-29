# Egaroucid Runner

Standalone native C++ driver for Egaroucid's `src/engine` (`© Takuto Yamana, GPL-3.0-or-later`), built without modifying either Egaroucid source tree and spoken over stdin/stdout by `Stello.Benchmark`:

- `egaroucid-runner.exe` (`engine=egaroucid-cpp`): Egaroucid **7.8.4** from `Egaroucid-main 7.8.2/`.
- `egaroucid8-runner.exe` (`engine=egaroucid8-cpp`): Egaroucid **8.0.0** from `Egaroucid-main/`.

## Build (Windows, Clang/LLVM)

```cmd
Stello.Net\tools\Egaroucid.Runner\build.cmd
```

Builds both binaries into `Stello.Net/tools/Egaroucid.Runner/bin/` (git-ignored) for whichever source trees exist. Pass `v7 [srcDir]` or `v8 [srcDir]` to build a single runner, or `<srcDir> [outName]` for a custom target.

Environment overrides:
- 7.8.4: `EGAROUCID_RUNNER` and `EGAROUCID_RESOURCES`
- 8.0.0: `EGAROUCID8_RUNNER` and `EGAROUCID8_RESOURCES`

## Protocol

- `init <threads> <hashBits> <resourceDir>` → `ready engine=<ver> mpc100=<idx> nnue=<0|1> lazy=<N>`
- `clear` → `ok` (clears main TT; on 8.0.0 also clears the thread-local endgame `lttable` and restarts worker threads so cold solves are repeatable)
- `go <ownHex> <oppHex> movetime <ms> | gametime <ms> | level <N> | depth <D> <mpcIdx> | solve` → `bestmove <sq> score <v> depth <d> prob <p> end <0|1> nodes <n> ms <t>` (illegal engine output exits non-zero with an error instead of substituting a move; `prob` may be a floating-point value on 8.0.0)
- `quit`
