# Quartermaster

The background executable: one NativeAOT program that is both the background app and the console commands (ADR 0001, ADR 0007). It joins the layers below it: the adapters from the game's sources into the ledger (ADR 0010) and the store, the wiring, the tray, the settings, and the reports. How it runs is `docs/app.md`.

## Entry Points

- `Program` and `AppCommands`: the command line, defined with `System.CommandLine`; with no command, the background app.
- `App/BackgroundApp`: the background app and its wiring (`docs/app-wiring.md` "The Wiring").
- `App/LedgerInput`: the adapters from the sources into the ledger's input.

## Folders

- `App/`: the background app, the adapters, the settings, the tray and its Windows calls in `Native/`.
- `ConsoleCommands/`: every console command, the telemetry ones in `Telemetry/`.
- `Reports/`: the console report.
- `Labelling/`: the `label` command's questions.
- `Recordings/`: summarising a recorded session.

## Dependencies

- **References**: `Quartermaster.Core`, `Quartermaster.Game.Telemetry`, `Quartermaster.Game.GameLog`, `Quartermaster.Ledger`, `Quartermaster.Voice`, `Quartermaster.Places` and `Quartermaster.GameData`, and `Quartermaster.Store` through `Quartermaster.Voice`.
- **Must not be referenced** by any project but the tests: it is the top layer (ADR 0011). `Quartermaster.GameData` runs only in a command's process, never in the background app (ADR 0018).

## Tests

`tests/Quartermaster.Tests/`: `App/`, `ConsoleCommands/`, `Labelling/`, `Recordings/` and `Reports/`, with `AppCommandsTests.cs` and `BuildVersionTests.cs` at its root.
