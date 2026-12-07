# Mags.Protocol

The pipe's protocol, which the background app and the UI executable share (ADR 0043): a message's frame and its bound, the messages and their source-generated JSON, the client's handshake, and the names both executables share. What it is is `docs/app-pipe.md`. It holds what both sides need and nothing else, so that the UI reaches none of the backend's code.

## Entry Points

- `PipeFraming`: reading and writing one message, with the protocol's version and the bound; `PipeProtocolException` for a message that breaks it.
- `PipeMessage`: the messages, `Hello`, `Refused`, the settings', the app's state and the overlay's, with `PipeJsonContext`.
- `PipeClient`: the UI's side of the handshake, an instance holding the pipe's name and its waits, whose `ConnectAsync` ends in a `PipeHandshake`.
- `Contract`: the names both executables share, as constants: the pipe's, `Mags.BackgroundApp` (ADR 0048), which the server serves and the client opens; the UI's single instance, which the background app waits on before an update; and the UI's overlay argument.

## Dependencies

- **References**: nothing.
- **Must not reference** any project: `scripts/check.ps1` fails on a reference from `src/Shared/` (`docs/app-wiring.md` "The Projects").
- **Referenced by** `Mags.Core`, whose `Pipe/PipeServer` serves the pipe, and `MagsUI`.

## Tests

`tests/Mags.Tests/Protocol/`: the framing, and the client's handshake against the server.
