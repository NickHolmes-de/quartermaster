# Mags.Protocol

The pipe's protocol, which the background app and the UI executable share (ADR 0043): a message's frame and its bound, the messages and their source-generated JSON, the client's handshake, and the pipe's name in the player's session. What it is is `docs/app-pipe.md`. It holds what both sides need and nothing else, so that the UI reaches none of the backend's code.

## Entry Points

- `PipeFraming`: reading and writing one message, with the protocol's version and the bound; `PipeProtocolException` for a message that breaks it.
- `PipeMessage`: the messages, `Hello`, `Refused`, the settings', the app's state and the overlay's, with `PipeJsonContext`.
- `UiArguments`: the UI executable's command-line arguments, which the background app starts it with.
- `PipeClient.ConnectAsync`: the UI's side of the handshake, ending in a `PipeHandshake`.
- `PipeName.ForThisSession`: the pipe's name, which the server serves and the client opens.

## Dependencies

- **References**: nothing.
- **Must not reference** any project: `scripts/check.ps1` fails on a reference from `src/Shared/` (`docs/app-wiring.md` "The Projects").
- **Referenced by** `Quartermaster.Core`, whose `Pipe/PipeServer` serves the pipe, and `MagsUI`.

## Tests

`tests/Quartermaster.Tests/Protocol/`: the framing, the client's handshake against the server, and the pipe's name.
