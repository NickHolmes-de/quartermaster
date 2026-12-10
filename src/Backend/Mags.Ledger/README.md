# Mags.Ledger

The ledger: its input, the recorder, the append-only file with its source-generated JSON, and what is derived from the records: sessions, entries, stops, legs, runs, running costs, measures and the debriefs' figures. What it records and derives is `docs/ledger.md` and its parts: `docs/ledger-legs.md`, `docs/ledger-runs.md`, `docs/ledger-measures.md` and `docs/ledger-recorder.md`.

## Entry Points

- `GameEvent`: the ledger-owned input every source is translated into (`docs/ledger.md` "The Raw Events").
- `Recorder`: turns the input into records, written by `LedgerWriter`.
- `LedgerFile`: loads the file whole (`docs/ledger.md` "The File").
- `LedgerSessions`, `LedgerEntries`, `LedgerPurchases`, `LedgerStops`, `LedgerLegs`, `LedgerRuns`, `LedgerRunningCosts`, `LedgerMeasures`, `LedgerDebriefs`, `LedgerEarnings` and `CurrentTrip`: what the reports, the store, voice and the overlay read.

## Folders

None: its files sit at its root.

## Dependencies

- **References**: `Mags.Core`.
- **Must not reference**: any source of the game's (`Mags.Game.Telemetry`, `Mags.Game.GameLog`) or `Mags.Voice`, so that a source can change without touching it (`docs/app-wiring.md` "The Projects").

## Tests

`tests/Mags.Tests/Ledger/`.
