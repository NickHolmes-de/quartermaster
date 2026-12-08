# Keep the Settings Window's Boundaries and Hand Its Design to the Documents

## Status

Accepted, 2026-12-08.

## Context

ADRs 0047, 0049, 0050 and 0051 decided the settings window in detail: its pages and their order, the walk at the first start, the opening page, each action's messages and progress, the pipe's message types, the refusal's reasons, and when the telemetry restart's wait starts. The design was built, tried and refined in one milestone, so the ADRs churned. 0049 replaced a point of 0047, 0050 three more, and 0051 a point of 0050.

The standard now keeps ADRs to decisions that are costly to reverse: a dependency, a boundary between processes, projects or levels of trust, data that outlives a version, or a new reading of a ground rule (`STANDARD.md` "ADRs" in the conventions repo). Everything else goes into the document that describes it, with its reason inline, and changes by an edit. The developer asked for that change, and for this ADR, in the session that made it.

Most of the four ADRs fails that test. Only the window's process and trust boundaries pass. The documents already describe the whole design as built: `docs/app.md` "The UI Executable" and "The Tray Icon", `docs/app-pipe.md`, `docs/telemetry.md` "The Setup Check", `docs/voice.md`, `docs/voice-listening.md`, `docs/voice-speaking.md` and `docs/security/`.

This ADR supersedes ADRs 0047, 0049, 0050 and 0051 whole.

## Decision

**The settings window keeps five boundaries as a decision. Everything else of its design (the pages, their order and sections, the walk, the opening page, the steps that count, the actions' messages, progress and cancelling, the pipe's message types and the refusal's reasons, and every timing) belongs to the documents, and changes by an edit to them.**

The boundaries:

- **The window only shows, asks and sends.** Every action runs in the background app, one at a time, as ADR 0043 has the UI do nothing substantive.
- **The store of places' update runs in a child process** the background app starts, `Mags.exe game-data update`, never through the shell, so that the archive code never sits in the background app (ADR 0018).
- **The background app picks a push-to-talk button**, with push-to-talk's reader stopped around the pick, since Raw Input is registered once per process and the picking press must never reach push-to-talk.
- **The background app registers the overlay's hotkey with `RegisterHotKey`**, with no hook and no default, and refuses a combination bound in the game, so that the app never takes a key from the game (GAME-14, DATA-21).
- **The Anthropic key never crosses the pipe.** The UI writes it straight to Credential Manager through the shared project that holds `CredentialKeyStore`, never reads it back, and tells the app only that it changed. Whether a key is set is the app's to say.

## Alternatives

- **Leave the four ADRs as they are, and write no more like them.** Not chosen: a document that disagrees with an accepted ADR is a bug, so every change to the pages would still need a superseding ADR.
- **Supersede only the detailed points, one by one.** Not chosen: four status lines naming a dozen points between them, for a result no clearer than one short ADR.
- **Hand over the boundaries too.** Not chosen: moving any of them would move code between processes or put the key in the UI, which is costly to reverse.

## Consequences

- Refining the window, as #604 to #612 did, is an edit to its documents, with the reason inline. A real choice among its options is still the developer's, through a `question` issue whose answer the document records.
- The four ADRs stay as records of how the design came about.
- On acceptance, in the same commit:
  - The status of ADRs 0047, 0049, 0050 and 0051 becomes `Superseded by 0052, <date>.`, and their index lines follow.
  - Each citation of those ADRs in `docs/` and in `src/`'s comments and READMEs points instead to the document that holds the point, or to this ADR for a boundary. `docs/app.md` "The UI Executable" gives the pages' order itself, in place of "in ADR 0050's order".
