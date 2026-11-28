# Speak gRPC Without a Package, with the Schema Read from the Game

## Status

Accepted, 2026-11-28.

## Context

This restates the earlier project's ADR 9, which `docs/brief.md` "Decided" records as carried over. The developer made the decision there, and this ADR restates it for this app.

The game's telemetry is a gRPC service (ADR 0003):

- It speaks HTTP/2 without TLS, on the loopback address.
- Its messages are protobuf. Their definitions are packed inside `StarCitizen.exe`, and server reflection is off, so a client takes the definitions from the exe or ships its own copy.
- CIG can change the messages with any patch.

The app is one NativeAOT executable that relies on no reflection (ADR 0001). A new package is the developer's decision.

## Decision

**The app speaks gRPC with .NET's own `HttpClient` and reads protobuf with a small reader of its own, and it takes the field numbers from the definitions it reads out of the installed `StarCitizen.exe`.**

- **The transport** is `HttpClient` with HTTP/2 over plain TCP (`HttpVersion.Version20` with `HttpVersionPolicy.RequestVersionExact`). It sends gRPC's framing (a 5-byte prefix per message) and reads `grpc-status` from the trailers.
- **The reader** decodes the protobuf wire format (varints, fixed widths, length-delimited fields) into the values a signal needs, and skips every other field. The few requests the app sends are written by hand in the same format.
- **The schema** is read from the exe: the app finds the embedded `FileDescriptorProto`s under `sc/game/telemetry/v1/`, decodes them with the same reader, and resolves each field it uses by its name. The result is cached with the exe's size and last-write time, so that the exe is read again only after a patch.
- **A field missing from a build** leaves its signal to the other sources (ADR 0003), so that a renamed or removed field costs one signal, not the stream.

## Alternatives

- **`Grpc.Net.Client` and `Google.Protobuf`, with C# generated from `.proto` files that a repo tool extracts for each patch.** Not chosen: two packages and a build tool (`Grpc.Tools`). The code has to be generated again after a patch that changes the messages, and until then a renumbered field reads wrongly.
- **A `.proto` copy in the repo, with field numbers fixed at build time and no package.** Not chosen: it breaks quietly when a patch renumbers a field, and it has to be extracted again by hand.

## Consequences

- No package is added, nothing relies on reflection, and the trimming and AOT warnings stay at zero.
- The app follows a patch that renumbers or adds fields without a new build.
- The reader, the framing and the descriptor search are the app's own code to write and test, with made-up frames as test data, since real frames are the player's data (`docs/brief.md` "Personal Data").
- Finding the descriptors means reading the exe once per patch, which takes time at the first start after a patch. It runs off the recording path.
