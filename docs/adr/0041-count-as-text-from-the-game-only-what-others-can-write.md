# Count as Text From the Game Only What Another Player or an Outside Party Can Write

## Status

Folded into docs/security/the-game.md "Acting in the Game", 2026-12-10.

## Context

GAME-16 (`docs/security/the-game.md`) says no action the LLM chose may be carried out from an exchange that any text from the game has entered, through its prompt or a query's result. It answers T7, an action sent without the player's command, which `docs/security/driving-threats.md` ranks first. Its harm is text that other players chose, such as a player's name or, on 5.0, a contract's title, steering the model into an action. CLOUD-20 adds UEX's names, which UEX and its contributors write (T46).

ADR 0039's names' line is the first text from the game in the first request. It names the ships, components and items the player's words hold, with each name's views and type, read from the universe's file, which the player extracts from their own `Data.p4k`. #511 built it to GAME-16 as written. So a spoken command whose words hold such a name (a ship "Nomad", or a word that belongs to at most four parts' names) is never carried out. The player hears the "command on its own" clip and must say it again in other words.

#512 asked whether the names' line should count as text from the game. The developer answered on #512: GAME-16 is to be refined by the text's source, rather than kept as written or given a one-off exception for the names' line.

## Decision

**Text from the game, under GAME-16, is text that another player or an outside party can write; the records the extraction reads from the player's own `Data.p4k` are the app's reference data, so the names' line no longer stops an action.**

- **What counts**: a player's name, a ship's name a player gave it, an organisation's name, a contract's title, and every name from a source others write, UEX's among them (CLOUD-20). It counts wherever it enters an exchange, as GAME-16 says now.
- **What does not**: the display names, types and other records of ships, components, items and places in the universe's file, as the extraction writes them from the player's own archive. The game's developers write them, and a patch changes them, never another player.
- **The names' line**: it is built only from those records, in the code's fixed form, so an action chosen in the answer to a first request that carried it is carried out under GAME-11, as one with no names' line is.
- **A query still carries out no action**, whatever its result holds. A query may read the ledger, which holds contract titles and factions as the log gave them, and the code does not trace which source each value of a result came from. So "An exchange that needs the ledger answers the player and sends nothing to the game" stays as it is.
- **A source that others write stays out of the line.** A name from UEX, or any later source others write, is never added to the names' line, and neither is a name a player gave a ship. A names' line that held one would count as text from the game again.
- **GAME-13's cleaning still applies** to every name in the line, whatever its source, since a patch could still hold a control character.

## Alternatives

- **Keep GAME-16 as written** (#512's option a). Not chosen: it refuses a spoken command for naming a ship or a part, which guards against no harm T7 names, since no other player wrote the name.
- **A one-off exception for the names' line** (#512's option b). Not chosen: it gives GAME-16 an exception without saying why, and leaves the next source of names to be argued again. The source is the reason, so the rule names the source.
- **Let an action follow a query whose result held only the archive's records.** Not chosen: the code would have to trace each value of a result to its source, and a join can mix the ledger's text with the universe's. GAME-11 already keeps actions to the answer to the first request, so it would gain little.

## Consequences

- A spoken command whose words hold a ship's, component's or item's name is carried out as any other is. The log no longer says "not carried out, since the first request carried the names the books hold".
- GAME-16's text in `docs/security/the-game.md` and the passages that cite it change: T7 and T46 in `docs/security/driving-threats.md`, "One Exchange" in `docs/voice-llm.md` and "The Universe's Views" in `docs/crew-member-query.md`. A task changes them with the code (`Answers.RunAsync`'s check of a names' line) and its tests.
- The names' line takes its names only from the universe's file. A change that adds a name from another source must first ask whether others can write it.
- A crafted entry in a tampered `Data.p4k` could steer an action. That needs malware running as the player, already accepted as R1.
