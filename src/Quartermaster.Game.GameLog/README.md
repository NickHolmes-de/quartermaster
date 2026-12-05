# Quartermaster.Game.GameLog

The game's `Game.log`: tailing the file, parsing its lines, and publishing what they say into the game-state layer. Which lines it reads and what each means is `docs/game-log-lines.md` and `docs/game-log-travel.md`, and how it tails the file is `docs/game-log.md`.

## Entry Points

- `GameLogSource`: the source the executable starts.
- `GameLogReader`: tails the file.
- `GameLogParser`: a line into a `GameLogEvent`.

## Folders

None: its four files sit at its root.

## Dependencies

- **References**: `Quartermaster.Core`.
- **Must not reference**: `Quartermaster.Game.Telemetry`, `Quartermaster.Ledger` or `Quartermaster.Voice` (ADR 0011). The executable's adapters turn its events into the ledger's input (ADR 0010).

## Tests

`tests/Quartermaster.Tests/Game/GameLog/`.
