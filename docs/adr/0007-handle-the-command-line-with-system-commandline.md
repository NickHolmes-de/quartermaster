# Handle the Command Line with System.CommandLine

## Status

Folded into docs/app-commands.md "The Console Commands", 2026-12-10.

## Context

The executable has two commands, `telemetry-schema` and `telemetry-watch`, each with its own hand-written option parsing and usage text. Later phases add more: the report, the background app, and commands for voice. Each would repeat the parsing, and the usage text, help and exit codes would drift apart.

The developer proposed `System.CommandLine` in the session after the first two commands were carried over (#9). A new package is the developer's decision (the user-level CLAUDE.md "Everywhere"). ADR 0004 chose not to take a package for gRPC. This one is different: it is a Microsoft library for a problem the app has in every command, and the app is not asked to do the library's work by hand.

The code must stay NativeAOT-compatible with every AOT and trim warning fixed (`CLAUDE.md` "Ground Rules"). Version 2.0 is meant to be trim- and AOT-safe, but the task must show it with a publish and no warnings.

## Decision

**The executable's commands, options and arguments are defined with `System.CommandLine`, with a root command in `Program.cs`.**

- One package reference, `System.CommandLine`. Its `Parsing` types are part of it.
- Each command is a `Command` with typed `Option<T>` and `Argument<T>` objects. Nothing binds by reflection.
- The commands keep their exit codes: 0 for success, 1 for a failed result, 2 for wrong arguments or no game.
- Usage and `--help` come from the library, so a command has no usage string of its own.
- The task that makes the change shows a NativeAOT publish with no warnings. If it cannot, the change is not made and this ADR is superseded.

## Alternatives

- **Keep the hand-written parsing.** Not chosen: every new command repeats it, and help and errors differ from command to command.
- **A switch over the arguments in `Program.cs`, shared helpers.** Not chosen: it is a small parser written by hand, to be kept up.
- **Another parsing package.** Not chosen: `System.CommandLine` is the one the .NET team maintains, and it needs no reflection.

## Consequences

- A new command is a few lines, with help and error messages for free.
- The repo gains one package, so its updates and its AOT compatibility are watched like the others'.
- The two existing commands are reworked, with their tests kept passing.
- Parsing errors come in the library's wording, so exit code 2 is set by the app and not by the library's default.
