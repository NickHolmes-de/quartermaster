# Name the Pipe the Same in Every Windows Session

## Status

Folded into docs/app-pipe.md "The Pipe", 2026-12-10.

## Context

ADR 0043 made the channel between the background app and the UI "a named pipe in the player's session". LOCAL-11 (`docs/security/local-endpoints.md`) carries it as a MUST. So the name holds the session's number, `Mags.<session>.BackgroundApp`, which `PipeName.ForThisSession()` works out from the current process (`docs/app-pipe.md` "The Pipe"). The reason given is that the players of two Windows sessions on one PC each reach their own app, since pipe names are global to the PC.

The developer's review of `Mags.Protocol` found that reason too weak:

- **Nobody plays Star Citizen in two Windows sessions at once.** A second session on the same PC, with fast user switching, is not a case the app is for.
- **The session's number adds no security.** It is a small number that is easy to guess, so any process can still take a session's name first. What protects the pipe is the rest of ADR 0043's point: `CurrentUserOnly` on both ends, so that only the player's account can open it and the UI opens only a pipe that account made, and `FirstPipeInstance`, so that no second server of the name can be created. A pipe taken first already leaves the app without its pipe, which it logs (`docs/app-pipe.md` "The Pipe").
- **It costs code that has to be read**: a method that opens a `Process` handle on each call, and a test of a string's format.

This ADR replaces one point of ADR 0043: "in the player's session" in "The channel is a named pipe in the player's session". The rest of that point stands.

## Decision

**The pipe's name is the constant `Mags.BackgroundApp`, the same in every Windows session, and nothing else about the pipe changes.**

- **It is a `const`** in `Mags.Protocol`, which the background app serves and the UI opens. `PipeName.ForThisSession()` goes.
- **The pipe's protection is unchanged**: `CurrentUserOnly` on both ends, `FirstPipeInstance`, one instance, and the app runs without the pipe when the name is taken.
- **LOCAL-11 is revised to match** when this ADR is accepted: "a named pipe whose access list admits only the player's account", without "in the player's session".

## Alternatives

- **Keep the session's number in the name.** Not chosen: it serves a case the app is not for and adds no protection.
- **The account's SID in the name**, so that two accounts never meet on one name. Not chosen: it serves the same case, and `CurrentUserOnly` already refuses another account's pipe.

## Consequences

- With a second Windows session running the app at once, the app that starts second finds the name taken and runs without the pipe, which it logs, as when any process takes the name first. Its UI finds the first app's pipe:
  - If that pipe is another account's, `CurrentUserOnly` refuses it, and the UI says it was turned away.
  - If the same account is signed in to both sessions, the UI connects to the first session's app and shows that app's state. The app does not support this case.
- `PipeNameTests` goes, and so does the `Process` handle each call opened.
- `docs/app-pipe.md` "The Pipe", `docs/security/local-endpoints.md` (its description of the pipe and LOCAL-11) and `src/Shared/Mags.Protocol/README.md` describe the fixed name.
- ADR 0043's status names the point this ADR replaces once it is accepted.
