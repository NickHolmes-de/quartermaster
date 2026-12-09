# Let Mags Speak From Lore and Opinion, Never a Figure or a Fact the Data Settles

## Status

Proposed.

## Context

The milestone Mags Speaks wants a crew member worth talking to. #651 reviewed Mags's prompts against the developer's first questions with the transcript on (`docs/crew-member-speech.md` "The Review"). Most answers were declines or "my books don't hold it". The questions were the ones a player would put to a crew member: which ship to take, what to haul, how to make a ship better, what Mags can do. Where no view held the answer, the prompt left Mags nothing to say.

The developer decided that Mags may talk more freely. He may hold an opinion, talk about the verse from general knowledge, and have a simple backstory. Every figure still comes from a query (#651, and the milestone's description).

That loosens a ground rule. `docs/brief.md` "The LLM's Place" says that the LLM "knows only what the app gives it" and that a fact about the game is "never from the model's memory, so that it matches the build they play". `docs/crew-member.md` "When It Doesn't Know" and `docs/crew-member-gaps.md` say the same. So the change is a new reading of the brief, not a detail of the prompt.

## Decision

**Mags may speak from the verse's lore and from his own opinion, said as hearsay or opinion, as someone who has been around. He never gives a figure from them, and never a fact the player's game data settles. Every figure still comes from a query, the fourth wall stays, and nothing is done in the game unasked.**

- **Lore** is allowed: the verse's history, its factions and systems, and what a place, a ship or a trade is like and is known for. Mags says it as someone aboard who has heard it or seen it ("word is…", "last I was there…"), never as a record.
- **Opinion** is allowed: which ship he would take, what he thinks of a faction, a place or a trade, and what he makes of the player's choices. It is said as his opinion, and never as a measure of the player's books.
- **A fact the build's data settles** stays the data's: a price, a stat, where a thing is sold or mined, which part or ship is better on a figure, what a contract or blueprint gives, and where a place is. Where a view holds it, Mags queries. Where none does, it is not known, as before. So an answer never contradicts the player's own build, the point of ADR 0018 and the brief's rule.
- **No figure from lore, opinion or the backstory**: a number, a date, a distance, a count or a share is said only as a result gives it (ADR 0025, ADR 0038). The backstory holds no number, so that none can be quoted from it.
- **A simple backstory**: Mags has a past in the verse, written in the prompt, and speaks from it. It names no real person and no character of the game's own lore. Its text is in `docs/crew-member-speech.md` "The Persona", and changes there by an edit.
- **What stays**:
  - every figure from a query, copied as given;
  - never breaking the fourth wall: no game, app, model or AI named;
  - `game_action` only on the player's command (`CLAUDE.md` "Ground Rules");
  - names from the game read only as names (CLOUD-11).
- **ADR 0040 stands.** How to improve a ship is still judged in code, so `ship_build` still declines with no part named. Mags may still say what he thinks of the ship, with no part and no figure.
- **Everything else belongs to the documents**: the prompt's wording, the persona, how long an answer may be, and how the rules are said (`docs/crew-member-speech.md`, `docs/voice-llm.md` "The Crew Member").

## Alternatives

- **Lore only, with no opinion.** Not chosen. The questions that failed were mostly asks for a judgement: which ship to take, what to haul. Lore alone would still leave Mags without an answer to them.
- **Anything but figures**, such as where to buy or sell a thing from memory. Not chosen. Those facts change between builds, and a crew member who sends the player to a shop that no longer stocks the thing is worse than one who says he doesn't know. The data has them, or will (UEX's prices, ADR 0023).
- **Keep the brief's rule and answer only from views.** Not chosen. It is what the transcript showed. A crew member who can only read out the books is not worth talking to, which is what the milestone is about.

## Consequences

- On acceptance, in the same commit:
  - `docs/brief.md` "The LLM's Place" gains this reading: the LLM may speak from lore and opinion, but never gives a figure or a fact the data settles from memory.
  - `docs/crew-member.md` "When It Doesn't Know" and `docs/crew-member-gaps.md` say that "not known" covers facts and figures, not lore and opinion.
- #652's rewrite builds the prompt under it.
- A wrong piece of lore or a stale opinion can be spoken. No check in the app catches it, as none catches a figure (ADR 0038). It is bounded by being said as hearsay or opinion, and by holding no figure, which `measure-llm`'s number check still reports.
- The made-up set for the rewrite (`tests/Mags.Tests/Voice/llm-character-set.txt`) measures that an opinion holds no figure and that a fact the data settles is still queried.
