# Local Endpoints

What every channel the app opens on the PC must do: the overlay's, from `[Overlay]`, and the Stream Deck plugin's, from `[FrontEnds]`. The background app opens the pipe to the UI process (`docs/app-pipe.md`), and from `[Install]` two named events. A port on `127.0.0.1` is reachable by every process of every user on the PC and, through DNS rebinding and cross-site requests, by every web page in a browser. So a channel is reachable only by the player's own processes, and answers only to what it expects (`docs/security/README.md` "Principles"). Requirements are written as `docs/security/README.md` "How a Requirement Is Written" says; this document's prefix is `LOCAL`. The numbers LOCAL-1 to LOCAL-9 are retired. The threats these answer are T30, T33 and T57, in `docs/security/threats-by-boundary.md`.

## The Overlay's Channel

The channel is a named pipe between the background app and the UI process, which holds the settings window, the report window and the overlay (ADR 0043, `docs/app-pipe.md`). The UI sends the settings' changes and actions over it, so it takes commands; anything that can open it, running as the player, can already write the settings file. How the pipe meets LOCAL-11:

- Its name holds the player's session's number, it is created with `PipeOptions.CurrentUserOnly`, which gives it an access list of the player's account alone, and with `PipeOptions.FirstPipeInstance` and one instance, so that its creation fails if any process made a pipe of the name first. The app then runs without the pipe and logs it. A client opens it with `CurrentUserOnly` too, so that it refuses a pipe another account made.
- A message's length is above 0 and at most 64 KiB, checked before anything is allocated for it; a length outside it closes the connection.
- Each side's first message carries the protocol's version. A version that differs, a first message that is no hello, no hello within 5 seconds, or a message that breaks the protocol closes the connection with a reason.
- The next message is read only once the dispatcher has handled the last, so that a client can't make its queue grow without limit.
- No case of the protocol sends an action to the game, and nothing from a message is logged but a refused client's protocol version.

> **LOCAL-11** `[Overlay]` The channel between the background app and the UI process MUST be a named pipe in the player's session whose access list admits only the player's account, created by the background app as the first instance of its name so that another process can't stand in for it, and MUST NOT be a port a web page can reach. It MUST bound a message's length, MUST close a connection whose protocol version differs, and MUST NOT take a command that sends an action to the game, which is LOCAL-10's (T33).

## The Named Events

From `[Install]`, the background app waits on two named events beside its mutex, `Local\Mags.Show` and `Local\Mags.Quit` (ADR 0045). A second start with no arguments sets Show, which opens the settings window; the uninstall hook sets Quit, which shuts the app down as the tray's "Quit" does. An event carries no data, and Windows' `Local\` namespace holds it to the player's session.

> **LOCAL-12** `[Install]` The app's named events MUST be in the `Local\` namespace of the player's session, with the access list Windows gives a new object of the player's account, never widened or left with none. The background app MUST create each once it holds its mutex, and MUST NOT wait on one that already existed, which another process made first: it then runs without that event and logs it, as it does without the pipe. Each MUST do only what a click in the tray does: Show opens the settings window, and Quit shuts the app down as "Quit" does (T57).

## The Stream Deck Plugin's Channel

Written in full when Phase 4 is planned.

> **LOCAL-10** `[FrontEnds]` The plugin's channel MUST meet LOCAL-11's rule on who can reach it, and MUST authenticate the plugin before it takes a command, since a command there sends actions to the game, which are then checked as GAME-11 checks a spoken one (T30).
