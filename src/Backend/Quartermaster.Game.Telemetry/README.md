# Quartermaster.Game.Telemetry

The game's local telemetry service: switching it on, the connection, the gRPC and protobuf wire beneath it, decoding its frames, publishing them into the game-state layer, its actions, and the capture's format. It holds no console command. What it does is `docs/telemetry.md` and its parts: `docs/telemetry-stream.md`, `docs/telemetry-signals.md` and `docs/telemetry-recording.md`.

## Entry Points

- `TelemetryRun`: runs the stream only while the game runs and something needs it.
- `TelemetryClient` and `TelemetryConnection`: the service's calls.
- `TelemetryActions`: the actions the service takes.
- `Capture`: a recorded session's file format.

## Folders

- `Grpc/` and `Protobuf/`: the wire, without a package (ADR 0004).
- `Decoding/`: frames into fields.
- `Layer/`: the glue into the game-state layer.
- `Setup/`: switching the service on.

## Dependencies

- **References**: `Quartermaster.Core`.
- **Must not reference**: `Quartermaster.Game.GameLog`, `Quartermaster.Ledger` or `Quartermaster.Voice`, so that the 5.0 change stays inside it (ADR 0011). Its console commands live in the executable.

## Tests

`tests/Quartermaster.Tests/Game/Telemetry/`.
