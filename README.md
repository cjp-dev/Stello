# Stello

Stello is an Othello program. Claus Pedersen wrote it in C++ in 1992 and ported it to C# and .NET 10 in 2026; since version 3.0 it searches on several threads, since version 4.0 its search core runs in modern C++20, and with **Stello 7.0** it builds further with `SP01`–`SP05` search/speed/eval improvements (`+17` to `+32` Elo directly over Stello 6.0), Windows large memory pages by default, permanent AVX-512/AVX2 ISA containment (`zmm = 0`), **Stello GGS**, and a `10,010`-position Format `v3` opening book with deviation-aware learning. It runs as a Windows program (WPF), a GGS client, and in the browser (Blazor WebAssembly, with the engine compiled to WebAssembly).

- **Play in the browser:** https://othello.clauspedersen.net
- **How it works:** [docs](docs/README.md) (or online at https://othello.clauspedersen.net/docs) describes the current Stello 7.0 engine, opening book, tools, apps, and [release notes](docs/16-release-notes.md). The full development history from Stello 1 to 7.0 is in [Stello evolution](docs/stello-evolution/README.md).
- **Code:** the solution is [Stello.Net/Stello.Net.slnx](Stello.Net/Stello.Net.slnx); the C++20 search engine is [Stello.Cpp](Stello.Cpp) (the preserved Rust 3.1 workspace in [Stello.Rust](Stello.Rust) is kept for comparisons and WebAssembly tests). Building needs the .NET 10 SDK, CMake, Ninja and Clang/LLVM (on Windows with Visual Studio's C++ build tools; for the web app also the `wasm-tools` .NET workload and the [Emscripten SDK](https://emscripten.org) for both single- and multi-threaded WebAssembly, or pass `-p:StelloWasmEngine=false` for C#-only checks), see [chapter 14](docs/14-app-integration.md#how-each-app-gets-the-engine) and [threads in the browser](docs/14-app-integration.md#threads-in-the-browser).

## Licence

Stello is free software. You can redistribute it and modify it under the terms of the GNU General Public License version 3 only (GPL-3.0-only), as published by the Free Software Foundation. See [LICENSE](LICENSE).

Stello uses and ports work by others, among them Egaroucid and Edax. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
