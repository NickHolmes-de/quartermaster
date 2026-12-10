# Read the Report in the Console Until the Overlay

## Status

Accepted, 2026-11-28. Its "The overlay's process is fed by the background app" point is superseded by 0043. Folded into docs/brief.md "Phases" and docs/overlay.md "The Report Window", 2026-12-10.

## Context

The player reads the report of aUEC per hour, the running costs and the fuel, and answers the question about each entry the rules can't place (`docs/brief.md` "The Ledger"). Where that happens decides whether the app opens a local endpoint, which the threat model must cover, or takes a UI framework, which must stay NativeAOT-clean (`CLAUDE.md` "Ground Rules"). WinForms and WPF are not AOT-compatible (ADR 0001).

The question was #3. It recommended a local web page served on `127.0.0.1`. The developer decided otherwise in their answer on #3: the console in Phase 1, and an overlay as a phase of its own.

## Decision

**In Phase 1 the report is read in the console, and from Phase 3 in a window of the app's own, beside an overlay of derived readings, in a process of its own.**

- **Phase 1**: `quartermaster report` prints the reports, and `quartermaster label` asks about each kind of entry the rules can't place. The tray menu opens the report in a terminal. Phase 1 opens no endpoint and adds no UI framework.
- **Phase 3: The Overlay**, after Voice and before the Stream Deck, which becomes Phase 4: a process of its own, running only while it is shown, with two faces. The report window is a normal window, read away from play, where all input is taken, the labels included. The overlay shows derived readings in a transparent window kept on top of the game, which lets every click through and never takes the focus.
- **Nothing is drawn into the game**: its process, its window or its frames (GAME-14).
- **The overlay's process is fed by the background app** over a local channel that only the player's own processes can reach, carrying readings out only (LOCAL-11).
- **What is open for Phase 3** is filed in its milestone: where the overlay's rendering comes from, and Easy Anti-Cheat's view of a window over the game (`docs/brief.md` "Open Points").

## Alternatives

- **A local web page**, served on `127.0.0.1` and opened from the tray icon (#3's recommendation). Not chosen: it opens an endpoint in the first phase that every process and every web page on the PC can try to reach, for a report the console can print.
- **A native Win32 window in Phase 1.** Not chosen: drawing tables and a form by hand in Win32 is slow work, and the overlay's phase needs a window anyway, so the work is done once, there.
- **An overlay inside the game**, drawn into its frames. Not chosen: it means loading code into the game's process, which the ground rules forbid.

## Consequences

- Phase 1 has no endpoint: the LOCAL requirements for the report page are retired, and the threat model has no local channel to cover until Phase 3.
- Text from the game is printed in a terminal, so it is cleaned of control characters before it is written (GAME-13).
- Labelling in the console is a dialogue of questions and typed answers, not a form. The report window replaces it in Phase 3.
- The console commands read the ledger while the background app writes it, so the two share the file (`docs/app.md` "The Ledger's File").
- The overlay's process, its channel and its rendering are work for Phase 3, with their own requirements and threats (LOCAL-11, GAME-14, T33, T34).
