# Quartermaster.Ledger

The ledger: its input, the recorder, the append-only file with its source-generated JSON, and what is derived from the records: sessions, entries, stops, legs, runs, running costs, measures and the debriefs' figures. What it records and derives is `docs/ledger.md` and its parts: `docs/ledger-legs.md`, `docs/ledger-runs.md`, `docs/ledger-measures.md` and `docs/ledger-recorder.md`.

## Entry Points

- `GameEvent`: the ledger-owned input every source is translated into (ADR 0010).
- `Recorder`: turns the input into records, written by `LedgerWriter`.
- `LedgerFile`: loads the file whole (ADR 0009).
- `LedgerSessions`, `LedgerEntries`, `LedgerPurchases`, `LedgerStops`, `LedgerLegs`, `LedgerRuns`, `LedgerRunningCosts`, `LedgerMeasures`, `LedgerDebriefs` and `CurrentTrip`: what the reports, the store and voice read.

## Folders

None: its files sit at its root.

## Dependencies

- **References**: `Quartermaster.Core`.
- **Must not reference**: any source of the game's (`Quartermaster.Game.Telemetry`, `Quartermaster.Game.GameLog`) or `Quartermaster.Voice`, so that the Phase 3 report window can reference it without them (ADR 0011).

## Tests

`tests/Quartermaster.Tests/Ledger/`.
