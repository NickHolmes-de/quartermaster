# Keep Voice Loaded Once a Run and Hand Its Switches to the Documents

## Status

Folded into docs/voice.md "Loading Voice", 2026-12-10.

## Context

The developer answered #165 with a silent mode. In it, push-to-talk and the speech-to-text stay, the speaking voice is not loaded, and everything voice would say is shown in the overlay as text. That saves about 510 MB.

ADR 0030 stands in the way. Its "No switch" point gives the player no switch for voice, and its alternatives reject separate switches for listening and speaking, which a silent mode is. A document describing the silent mode would contradict an accepted ADR.

The developer judged the silent mode a feature, not an architectural decision. The standard keeps ADRs to decisions that are costly to reverse (`STANDARD.md` "ADRs" in the conventions repo). Which parts of voice the player can switch off is not one: it is a setting, and it is the kind of thing to try and change. ADR 0052 did the same for the settings window: it kept the boundaries as a decision and handed the rest to the documents.

What is costly to reverse in ADR 0030 is how voice's memory behaves in a run. The speaking voice's libraries keep about 50 MB each time it is freed (ADR 0017), so freeing and loading a model again within a run makes the memory grow, against the brief's first target (`docs/brief.md` "Runs on Its Own").

This ADR supersedes ADR 0030's "No switch" point only.

## Decision

**What of voice the app loads, it loads once a run and holds until it exits. Which parts of voice the player can switch off belongs to the documents, and changes by an edit to them.**

- **ADR 0030's "Loaded at start-up" and "Held until the app exits" points stand**, for each part of voice the player has not switched off. Nothing of voice is freed and loaded again within a run, so that memory never grows.
- **A part switched off while the app runs stays loaded until the next start**, since freeing it would leave memory behind (ADR 0017). A part switched on while the app runs may load then, once, as the speaking voice already does when its files appear during a run (`docs/voice.md` "Loading Voice").
- **What can be switched off, and how, belongs to the documents**: the silent mode first (#165), in `docs/voice.md`, with its reason inline.
- **ADR 0030's other points stand**: a failure is a status, not a mode, and there is one set of targets, measured with voice loaded.

## Alternatives

- **An ADR for the silent mode alone**, superseding "No switch" with that one exception. Not chosen: it puts a feature in an ADR, and the next part the player wants to switch off would need another one.
- **Supersede ADR 0030 whole and restate the points that stand.** Not chosen: one point changes, and a status line that names the point says so more clearly.
- **Free a part as soon as it is switched off.** Not chosen: each free of the speaking voice leaves about 50 MB, so a player who switches back and forth makes the memory grow.

## Consequences

- The silent mode is designed and built in Phase 3 as a document's feature, with no ADR of its own. It is measured as any feature that changes voice's memory is, and says by how much in its document.
- A player who switches the speaking voice off gets its memory back only at the next start. The switch says so.
- On acceptance, in the same commit:
  - ADR 0030's status becomes `Accepted, 2026-12-03. Its "No switch" point is superseded by 0054.`, and its index line follows.
  - `docs/brief.md` "Runs on Its Own" states the rule above in place of "with no switch for voice".
  - `docs/voice.md`, `docs/voice-callouts.md` "Silencing" and `docs/app.md` "The Tray Icon" still describe the app as built, with no switch, until the silent mode is built. Their citations of ADR 0030 for having no switch are dropped, so that they state the current state with its reason instead.
