# Local Endpoints

What every channel the app opens on the PC must do: the overlay's, from `[Overlay]`, and the Stream Deck plugin's, from `[FrontEnds]`. Phase 1 opens none, since its report is printed in the console (`docs/brief.md` "The Ledger"). A port on `127.0.0.1` is reachable by every process of every user on the PC and, through DNS rebinding and cross-site requests, by every web page in a browser. So a channel is reachable only by the player's own processes, and answers only to what it expects (`docs/security/README.md` "Principles"). Requirements are written as `docs/security/README.md` "How a Requirement Is Written" says; this document's prefix is `LOCAL`. The numbers LOCAL-1 to LOCAL-9 are retired. The threats these answer are T30 and T33, in `docs/security/threats-by-boundary.md`.

## The Overlay's Channel

Written in full when Phase 3 is planned. A named pipe whose access list admits only the player's own account meets LOCAL-11 without a port, so that no web page can reach it at all.

> **LOCAL-11** `[Overlay]` The channel between the background app and the overlay's process MUST be reachable only by processes running as the player, MUST NOT be a port a web page can reach, and MUST carry readings out only, taking no command (T33).

## The Stream Deck Plugin's Channel

Written in full when Phase 4 is planned.

> **LOCAL-10** `[FrontEnds]` The plugin's channel MUST meet LOCAL-11's rule on who can reach it, and MUST authenticate the plugin before it takes a command, since a command there sends actions to the game, which are then checked as GAME-11 checks a spoken one (T30).
