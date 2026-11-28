# Use C# and .NET

## Status

Accepted, 2026-11-28.

## Context

The project needs a language and a toolchain. The developer's other repos use C# on .NET, with one SDK and one set of analysers, so that a rule learnt in one repo holds in all of them.

## Decision

**The project is written in C# on .NET, built with the SDK pinned in `global.json`.**

- The SDK, the target framework and the analysers are those of `languages/csharp.md` in the conventions repo.
- Scripts are PowerShell (`pwsh`). A tool that outgrows a script becomes a C# tool.

## Alternatives

- **TypeScript on Node.js.** Not chosen: a Node process takes about 40–60 MB before doing anything, too much for an app that runs whenever the game does, and it reaches the Windows APIs the app needs (`SendInput`, raw input from a HOTAS) only through native add-ons.
- **Rust.** Not chosen: smaller still in memory, but slower to write, outside the toolchain the developer's other repos share, and the game code to carry over from the earlier project (`docs/brief.md` "Starting Point") is C#.

## Consequences

- The project builds and tests with `pwsh scripts/check.ps1`, and moves to a new SDK together with the developer's other repos.
- The app is published with NativeAOT as one executable, so that it starts fast, uses little memory and needs no .NET runtime on the machine.
- NativeAOT needs the C++ build tools (Visual Studio's "Desktop development with C++") on the machine that publishes.
- Only AOT-compatible code and libraries can be used: JSON goes through `System.Text.Json` source generation, and nothing relies on reflection. This bounds the choice of the LLM's and the speech's libraries (`docs/brief.md` "Open Points").
- The earlier project's game code, already C# under NativeAOT, carries over without a rewrite.
