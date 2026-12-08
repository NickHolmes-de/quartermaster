# Type the Pipe's Messages by Direction as Closed Hierarchies

## Status

Superseded by 0052, 2026-12-08.

## Context

The pipe's messages are one abstract record, `PipeMessage`, with a case for each message whichever side sends it (`docs/app-pipe.md` "The Messages"). ADR 0047 "The protocol" adds about thirty messages for the settings window's pages. It wants each to be "a case of `PipeMessage` the app handles by an exhaustive switch". The developer's review of `Mags.Protocol` found the following:

- **No switch over `PipeMessage` is exhaustive.** C# does not treat an abstract record as closed. Both receivers need a `default` arm for the cases the other side should never send: the app logs one at debug (`BackgroundApp.PipeReceived`), and the UI ignores one (`BackgroundLink.HoldAsync`). A new message the receiver doesn't handle still builds, and it is caught only at run time, if at all.
- **Nothing stops a message going the wrong way.** `PipeServer.Send` and `BackgroundLink.SendAsync` both take any `PipeMessage`.
- **The rest of the code makes a set of cases a `union`**, such as `GameEvent`, `Leg` and `AppStatus`. `PipeMessage` is not one because it is JSON: System.Text.Json's polymorphism (`[JsonPolymorphic]`, `[JsonDerivedType]`) needs a base type, and .NET 11's System.Text.Json has no union support. A union would need a hand-written converter.
- **C# 15's `closed` modifier** makes a hierarchy the compiler checks for exhaustiveness. Tried against this SDK with `LangVersion latest`, warnings as errors and `IsAotCompatible`:
  - A `closed record` with its cases nested in it works with the polymorphism attributes and the source generator unchanged.
  - A switch with no `default` arm builds. With one arm removed, it fails with CS8509, naming the missing case.
  - A nested closed hierarchy inside a case also round-trips.
  - JSON of a case from the other direction fails to deserialise.
  - Two nested cases of the same name, such as each direction's `Hello`, collide in one source-generated context (SYSLIB1031), but not in a context each.
- **The handshake is written twice.** The client's half is `PipeClient` in `Mags.Protocol`, and the server's half is `PipeServer.HelloAsync` in `Mags.Core`. Each checks the version and words its own sentence for a mismatch.
- **`Refused` carries free text**, and the UI shows it as it is (`TurnedAway`). The text is a `PipeProtocolException`'s message. That it "holds no value from a message" is a comment, not something a type ensures.
- **`AppState` is a set of cases flattened** into an enum and a nullable channel. The app already holds it as the union `AppStatus`, and a state that makes no sense, waiting with a channel, can be represented.

This ADR replaces one point of ADR 0047: "each is a case of `PipeMessage`", under "Typed messages, never a setting by name and value". The rest of that point, typed messages handled by an exhaustive switch, stands, and this ADR is how it is kept. It is decided now, before ADR 0047's tasks add their messages.

## Decision

**The pipe carries two closed record hierarchies, `AppMessage` from the background app and `UiMessage` from the UI, each with its cases nested in it and its own source-generated context. Each end of the pipe reads one and writes the other, both halves of the handshake live in `Mags.Protocol`, and a refusal's reason is a fixed set the UI puts into words.**

**The messages:**

- **`public closed record AppMessage`** holds the cases the app sends: `Hello`, `Refused`, `SettingsState`, `AppState`, `OverlayState` and `CloseUi`, and ADR 0047's from the app.
- **`public closed record UiMessage`** holds the cases the UI sends: `Hello` and `SetCallouts`, and ADR 0047's from the UI.
- **Each case is a `sealed record` nested in its hierarchy**, so that its direction shows where it is used: `AppMessage.CloseUi`, `UiMessage.SetCallouts`.
- **Each direction has its own `Hello`**, since a class has one base. Both are `{"type":"hello","version":N}`, as today, so that builds of different versions still read each other's hello and refuse each other clearly.
- **A closed hierarchy, not a `union`**, because System.Text.Json takes a closed hierarchy as it is and has no union support. Exhaustiveness is the same. `union` stays the default for a set of cases that is not JSON.
- **Each hierarchy has its own `JsonSerializerContext`**, so that same-named cases don't collide.
- **A case's `type` is its name in camelCase** (`settingsState`, `overlayState`), so that the JSON and the code name a message alike.
- **A case with variants is itself a nested closed hierarchy**, never an enum beside a value that only some variants have. `AppState` carries an activity that is `Waiting`, `Recording` with its channel, or `LedgerProblem`.
- **No switch over either hierarchy has a `default` arm.** So a message added and not handled fails the build where it is received.

**The ends:**

- **The UI's end reads `AppMessage` and writes `UiMessage`, and the app's end does the reverse.** Each wraps the connection's stream, and owns that its writes never interleave. So sending the wrong way doesn't compile. A message of the wrong direction arriving is JSON no case matches, which already breaks the protocol and is refused.
- **The framing stays one piece of code** both ends use: the length prefix, the 64 KiB bound and the JSON through the direction's context.
- **The protocol's version is the messages' constant**, beside the hellos, not the framing's.

**The handshake:**

- **Both halves live in `Mags.Protocol`**: the client's, which speaks first, and the server's, which answers. Each returns an outcome and logs nothing, and the server logs what it is given. So the version check exists once.
- **`Refused` carries a reason from a fixed enum, with the app's version.** The reasons are: the version differs, no hello came in time, the first message was no hello, a length outside the bound, and JSON that is no message. The client's outcome adds the one reason it finds itself, a pipe another account made. The UI puts each reason into words. So no text crosses the pipe in a refusal, and none from a message can.
- **A `PipeProtocolException` carries its reason as the enum.** Its message is for the log alone.

**The version is raised to 5.**

## Alternatives

- **A `union` per direction, with a hand-written `JsonConverter`** that reads `type` and passes each case to the context's type info. Not chosen: about 40 lines per direction for what the attributes already do, and the same exhaustiveness.
- **One closed hierarchy for both directions.** Not chosen: it gives exhaustiveness, but each receiver must still handle the other side's cases, and nothing stops a message going the wrong way.
- **A third hierarchy for the handshake**, `Hello` and `Refused`, so that neither direction holds a `Hello`. Not chosen: the app sends `Refused` after the handshake too, so the cases would be split across hierarchies again, and each end would read two types.
- **Keep the abstract record.** Not chosen: ADR 0047's thirty messages would each be one more case the compiler doesn't check.
- **Keep `Refused`'s text.** Not chosen: the rule that it holds nothing from a message would stay a comment, and the UI couldn't word it.

## Consequences

- Every switch over a message is exhaustive, and the `default` arms in `BackgroundApp.PipeReceived` and `BackgroundLink.HoldAsync` go.
- `PipeServer.Send` takes an `AppMessage`, and `BackgroundLink.SendAsync` a `UiMessage`. `BackgroundLink`'s own write lock moves into the UI's end.
- `PipeServer` keeps its connection loop, outbox and logging, and calls the server's half of the handshake.
- `AppActivity` goes, and the app maps `AppStatus` to the nested activity.
- The UI's "turned away" state words each reason itself.
- A build of version 4 against one of version 5 still refuses clearly: the hellos keep their shape. A version-4 UI shows a version-5 refusal's reason as its enum name.
- `docs/app-pipe.md` "The Messages" and "The Handshake", `src/Shared/Mags.Protocol/README.md` and the protocol's tests follow.
- The developer's review also asked for two changes no ADR needs, done in the same work:
  - The names both executables share (the pipe's, ADR 0048; the UI's mutex; the overlay's argument) go into one static class of constants.
  - `PipeClient` becomes an instance holding its name and waits.
- ADR 0047's status names the point this ADR replaces once it is accepted.
