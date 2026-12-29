# Egaroucid Runner

Standalone native C++ driver for the `src/engine` of Egaroucid **8.0.0** (`© Takuto Yamana, GPL-3.0-or-later`), built without modifying Egaroucid's source in `Egaroucid-main/`. `Stello.Benchmark` (`engine=egaroucid8-cpp`) and `Stello.Trainer` (`crosscheck-a1`) run it as `egaroucid8-runner.exe` and speak to it over stdin/stdout.

Egaroucid 7.8.4 (`engine=egaroucid-cpp`) and the C# port of Egaroucid (`engine=egaroucid`) were removed after Stello 7.0. They are still in the `v7.0` tag.

## Build (Windows, Clang/LLVM)

```cmd
Stello.Net\tools\Egaroucid.Runner\build.cmd [Egaroucid source folder]
```

Builds `Stello.Net/tools/Egaroucid.Runner/bin/egaroucid8-runner.exe` (git-ignored). The default source folder is `Egaroucid-main` in the repository root.

Environment overrides for `Stello.Benchmark`: `EGAROUCID8_RUNNER` and `EGAROUCID8_RESOURCES`.

## Protocol

- `init <threads> <hashBits> <resourceDir>` → `ready engine=<ver> mpc100=<idx> nnue=<0|1> lazy=<N>`
- `clear` → `ok` (clears the main TT and the thread-local endgame `lttable`, and restarts the worker threads, so cold solves are repeatable)
- `go <ownHex> <oppHex> movetime <ms> | gametime <ms> | level <N> | depth <D> <mpcIdx> | solve` → `bestmove <sq> score <v> depth <d> prob <p> end <0|1> nodes <n> ms <t>` (illegal engine output exits non-zero with an error instead of substituting a move; `prob` may be a floating-point value)
- `quit`
