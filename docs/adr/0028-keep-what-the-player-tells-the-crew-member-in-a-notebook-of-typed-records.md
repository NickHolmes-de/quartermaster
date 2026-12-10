# Keep What the Player Tells the Crew Member in a Notebook of Typed Records

## Status

Folded into docs/crew-member-store.md "The Typed Actions" and "What Is Kept" and docs/security/player-data.md (DATA-19's exception, DATA-24), 2026-12-10.

## Context

Nothing of an exchange is kept: what the player said, the requests and the answers end with it (DATA-19). Each exchange starts fresh (`docs/voice.md` "When It Is Called").

The crew member needs more than that (`docs/crew-member.md` "When It Doesn't Know", "The Scenarios"):

- what the player has that no source gives: their ships and where each is stored, a ship's fitted components, the blueprints held before the app ran, the materials and items held, their standing with each faction, their refinery jobs;
- what the player wants: their goals, their shopping list, their reminders;
- when the player told it, so that "when you last told me, you were an Applicant" can be said.

"Now let's craft the XYZ power plant", said in a later exchange, gets its answer from a goal kept, not from the earlier exchange. Whether what the player told it counts as "what the player said" under DATA-19 was left to #367 (`docs/crew-member.md` "Where It Departs From the Current Documents").

The task was #367.

## Decision

**What the player tells the crew member, and what they want, are kept as typed records in an append-only file of JSON lines of their own, the notebook, written only by the typed actions and by the goals' watch. A record holds keys, enums, numbers and times, never the player's words or the LLM's text.**

- **The file** is `notebook.jsonl` in the app's folder under the local application data (DATA-1), kept as the ledger is (ADR 0009): one record a line, source-generated JSON, appended only, written through to the disk before it counts (DATA-8), and a torn last line set aside (DATA-9).
- **The records** are each a typed action's outcome: a thing the player has, or no longer has (its kind, the store's key, a quantity, a place's key, a standing); a goal set or dropped; a shopping list's line added or taken off, or the list cleared; a reminder set. The goals' watch writes only two more: a goal met, and a reminder spoken, so that each is said once. Each record carries the time it was written and the game's build.
- **A correction is a later record.** The latest record for a key holds, and the earlier ones stay, so that the time the player last said something is known.
- **It never holds** the player's words, the LLM's text, the time of an exchange beyond its record's own, or anything of the game's state that the player did not give as the action's value.
- **DATA-19 gains an exception**, as it has one for the speaking voice's spelled words: a new requirement, DATA-24, that the notebook MAY keep a typed action's values that the player asked for, and nothing else of the exchange. The conversation itself is still never kept, so "and last month?" on its own is still not understood. What the crew member may refer back to when it speaks is #368's.
- **The player owns it**: they can read it in an editor, as they can the ledger, and deleting the file forgets everything they told the crew member, without touching the ledger.
- **It reaches the LLM only through the views** (ADR 0027), and never leaves the PC whole.

## Alternatives

- **Keep nothing**, and ask each time. Not chosen: "Crafting a Power Plant", "A Better Power Plant" and "Something Stored" can't be played, and the player would answer the same question every session.
- **Keep it in the ledger's file.** Not chosen: one file fewer, but it mixes what the player claims with what the game recorded, and forgetting what the player told would mean rewriting the ledger, which DATA-10 forbids.
- **Keep the exchanges**, as a transcript or as a summary the LLM writes. Not chosen: it keeps the player's words, which DATA-19 is there to stop, and a summary is the LLM's text, which could carry anything.
- **A file of the current state, rewritten at each change.** Not chosen: it loses when the player last said something, and a torn rewrite could lose all of it.

## Consequences

- The crew member builds on what the player told it, and the player can correct it without arguing.
- A new file holds the player's personal data: what they own, where they store it, what they plan. It is kept as the ledger is, in the same folder, so that what answers T15, T18 and T19 for the ledger answers them for it too; the threat model names it beside the ledger once this is accepted.
- When accepted, `docs/security/player-data.md` gains DATA-24, and DATA-19 names its exception.
- The typed actions and the goals' watch are the notebook's only writers, so its records are only what the code checked (`docs/crew-member.md` "The Typed Actions", "Watching").
- A goal met and a reminder spoken are recorded, so that each is spoken once, across restarts too.
