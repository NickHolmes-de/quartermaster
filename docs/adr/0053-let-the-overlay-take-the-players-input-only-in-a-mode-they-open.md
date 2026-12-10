# Let the Overlay Take the Player's Input Only in a Mode They Open

## Status

Folded into docs/overlay.md "The Modes", 2026-12-10.

## Context

Phase 3 designs what the overlay shows. The developer wants it to work in two modes:

- **Always on**: panels that only show, such as what was said to the app and what it answered.
- **Opened by a key**: panels the player can use, such as one where they type a question and scroll back through the answers.

The second mode needs the mouse and the keyboard. Three written decisions stand in its way:

- **GAME-14** (`docs/security/the-game.md` "The Overlay"), `docs/brief.md` "The Overlay" and the milestone's scope say the overlay lets every click through and never takes the focus. ADR 0043 restates this among what bounds the UI. #32 judged Easy Anti-Cheat's view of an overlay of exactly that shape (R18, `docs/security/the-game.md` "A Window Over the Game").
- **LOCAL-11** (`docs/security/local-endpoints.md`) says the pipe takes no command that sends an action to the game. A question typed in the overlay reaches the LLM over the pipe, and the LLM can call `game_action`.
- **DATA-27** (`docs/security/player-data.md`) says the background app sees the overlay's hotkey only through `RegisterHotKey`. That gives the key's press and never its release, so a mode shown only while the key is held can't be built on it.

The developer asked for an ADR that holds only the boundaries. The panels, the modes' behaviour, the timings, placement and what each panel shows are to be tried in play and changed as they are, so they go in the documents.

## Decision

**The overlay lets every click through and never takes the focus, except in an interactive mode that the player opens and closes with the overlay's hotkey. In that mode it takes the mouse and the keyboard as any window the player switches to does. A question typed there reaches the LLM without the game's actions, so the pipe still carries no action to the game.**

- **The interactive mode is the one exception to GAME-14's click-through and focus.** The overlay takes the focus only on the player's press of the hotkey, never on its own. It gives the focus back to the window that had it when the mode closes. The game loses its input while the mode is open, as it does on Alt+Tab. No other window state of the overlay takes input.
- **What the overlay may do with the game's window**: learn whether it is the foreground window, through a notification that loads nothing into the game's process (`SetWinEventHook` with `WINEVENT_OUTOFCONTEXT`), and make it the foreground window again as the mode closes. Both are calls to Windows' window manager. Nothing is drawn into the game's window, its frames or its process, and nothing is sent to it (GAME-1, GAME-2).
- **A typed question is an exchange without actions.** The LLM is offered the queries but not `game_action`, and the typed text is not matched against the fixed phrases. So LOCAL-11 stands as written. A player whose hands are on the keyboard has the game's own keys for an action, so a typed action would fail the test for a feature (`docs/brief.md` "The Test for a Feature").
- **The mode's key is the overlay's hotkey**, registered as ADR 0052 says, so DATA-27 stands and the app reads no other key. A mode shown only while a key is held needs the key's release, so it would need a new reading of DATA-27. This ADR doesn't decide it.
- **What the overlay shows of an exchange is held in memory only.** The player's words, the answers, the callouts and their history cross the pipe to the UI, and neither process writes them to a file or a log. Keeping them would make them personal data that outlives a version, which would be a decision of its own.
- **Everything else belongs to the documents**: the panels and which mode shows them, when they appear and fade, where they are placed and how the player moves them, whether the overlay shows only while the game is in front, the setting that switches the overlay on and off, and the pipe's messages (`docs/app.md` "The UI Executable", `docs/app-pipe.md` "The Overlay").

## Alternatives

- **Keep the overlay click-through only, and take input in a normal window**, such as the report window. Not chosen: switching to a normal window takes the focus from the game just as the interactive mode does, so it adds no safety. It also covers the game with a window that isn't transparent, and puts the typed exchange away from the panels that show it.
- **Let typed text carry actions too, with LOCAL-10's authentication on the pipe.** Not chosen: it would turn the pipe into a channel that acts in the game, for an action the player's hands can already make.
- **A mode shown while the key is held, read through Raw Input or a low-level hook.** Not chosen now. It would read keys beyond the one combination, which DATA-27 rules out, and typing needs the mode to stay open with the key released. The documents can try a hold later, under an ADR that reads DATA-27 again.
- **A separate process for the interactive overlay.** Not chosen: ADR 0043 puts every window in one UI process, and the mode is the same window taking input, not a new boundary.

## Consequences

- On acceptance, in the same commit:
  - GAME-14 is rewritten to allow the interactive mode under the points above. A new requirement under `[Overlay]` says that text from the LLM and the game is stripped of control, bidirectional and invisible format characters before the overlay shows it, as GAME-13 requires for the console.
  - The threat model gains typed questions as a way into the LLM from the player's own processes. That is no wider than what such a process already reaches, since it can read the key from Credential Manager.
  - `docs/brief.md` "The Overlay" describes the two modes.
- The milestone's description on GitHub, which says "lets every click through, never takes the focus", is brought in line by the developer.
- `docs/security/the-game.md` "A Window Over the Game" and R18 cover the interactive mode, and CIG's support is asked about it with the overlay before publishing.
- While the mode is open, the ship goes on as it was left. The game takes no input until the player closes the mode.
