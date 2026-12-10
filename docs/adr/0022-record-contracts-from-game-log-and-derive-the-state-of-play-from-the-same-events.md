# Record Contracts From Game.log and Derive the State of Play From the Same Events

## Status

Accepted, 2026-12-03. Its "A run's faction" point is superseded by 0029. Folded into docs/ledger-runs.md "A Contract" and docs/game-log-travel.md "Contracts", 2026-12-10.

## Context

The architecture the developer set is: data sources → the ledger (history) and the actual state (what is so now) ← the LLM's tools.

- **History** is the ledger: append-only raw events, with everything derived at each load (ADR 0009, ADR 0010).
- **The actual state** is the game-state layer plus `CurrentTrip`, read by `player_status` and `ship_status`, with no holder of its own (#349). It holds the state of the game: signals, readings, the ship and the trip. It has no place for the state of play: the contracts the player is on and who gave each.

On 4.10 the ledger records no contract. A reward is a balance change placed by the context alone, and its giver is unknown (#41, #44). #342 asked whether to parse the log's contract lines on 4.10 or wait for 5.0's `actor.tracked_contract`. The developer's logs on LIVE, read locally and only as tags, counts and masked shapes (`docs/game-log.md` "Contracts"), show:

- **The end of a contract** is `<EndMission>`, with the contract's ID and `CompletionType[Complete|Fail|Abandon|Deactivate]`. The notification `Contract Complete` or `Contract Failed` and `<MissionEnded>` came within 3 ms of it, in every one of the latest sessions.
- **The taking** is the notification `Contract Accepted: <title>`, with the ID. The game announces it again for contracts already held, several at one moment, with no join between. `Contract Shared` always carries the empty ID: it is another player's offer, and the accept that follows is the taking.
- **The giver** is named in two places. `<CommsNotifications>` names an organisation at 5 of 9 accepts, one of them only the generic `MissionGiver`. The objective marker names the contract's definition (`InterSec_Bounty_Nyx_Hard`) at all 9, whose first part is the giver and one of whose parts is often the difficulty.
- **The reward** came less than a second after an `<EndMission>` that completed, in each case the developer watched. No line names its amount.
- **The log is read again** from its start when the app starts while the game runs (`docs/ledger.md` "Crashes and Gaps"). So the lines of a contract that ended while the app was down are still read. 5.0's stream can't do that.
- **Contracts last beyond a session**: three were taken and not ended within their log.

## Decision

**The recorder writes a `contract` record from the log's taking and end lines, keyed by the contract's ID and carrying its definition, and a holder in `Ledger` follows the same input to give the contracts the player is on now, so that history and the actual state come from one set of events.**

### Which lines become which records

- **`<EndMission>`** writes a `contract` record with the state from its `CompletionType`: `Complete` is `completed`, `Fail` `failed`, `Abandon` `abandoned`, and any other (`Deactivate` among them) `ended`. The `Contract Complete` and `Contract Failed` notifications and `<MissionEnded>` add nothing, and are not parsed.
- **`Contract Accepted`** writes a `contract` record with `taken`. An accept of a contract already taken in this run of the game writes nothing, and the load takes a contract's first `taken` record, so that the game's announcing it again is no new taking.
- **The objective marker** (`<CLocalMissionPhaseMarker::CreateMarker>`) gives the contract's definition. The recorder keeps each contract's definition in memory for the run of the game and writes it as `definition` on each of the contract's records once known, so that each record stands alone. It came at or just before the accept.
- **The recorder's memory of the run is rebuilt after a restart**: the lines it skips as already written, when the app starts again while the game runs, still fill its contracts taken and their definitions, and write nothing, so that an end read after the restart still carries its definition.
- **The values are checked as every value is** (`docs/game-log.md` "Personal Data"): the ID only as a GUID, and the definition only of letters, digits and `_`, at most 80 characters. The ID names the contract, not the player, as `docs/ledger.md` "What Is Never Kept" already allows. That document's rule "no ID is kept" then names the player's, the server's and the entities' IDs.
- **Each field and its feature** (DATA-3): `contract`, the ID, pairs the records of one contract; `definition` gives the giver, for aUEC per hour by faction (#44), and the difficulty, for aUEC per hour by difficulty; `state` ends the contract's run. `source` is `log`.
- **The giver and the difficulty are derived at each load**, from the definition, never written: the giver is its first part, and the difficulty a part among `VeryEasy`, `Easy`, `Medium`, `Hard`, `VeryHard` and `Super`, else unknown. So a better rule recomputes the whole history (DATA-10).
- **A run's faction** is the `issuer` of its records where a source names one, and otherwise the giver derived from the definition. Both are the game's names, and the faction the report and `earnings` group by.

### A contract run's start

- **The start is the later of its taking and its implied start**: the later of `session.in_game` and the end of the work of the run before it, in the session of its end (`docs/ledger.md` "The Activities"). Only session time counts, as now ("A Run's Hours"). So a contract taken mid-session starts at its taking, and one held idle while the player mines, or across sessions, doesn't take half the hours of the work done meanwhile. The cost: the work on a contract in an earlier session than its end is not counted, as today.
- **An accept the game announces again** for a contract the ledger never saw taken, as one taken while the app was not running, is its first `taken` record. Its run then starts late and its rate is too high. That is accepted: it can't be told from a first taking, and the app's log counts the accepts that come several at one moment, so that how often it happens can be seen.
- **Kept out**: the title, since no report uses it and a title is the game's text, which can hold a person's name; the comms line's organisation, which is missing at most accepts; the objectives and blueprints, which no report uses on 4.10; `Contract Shared` and `Contract Available`, which are offers; the handle and the player's ID that `<EndMission>` and `<CommsNotifications>` hold (DATA-4). Kills and losses stay out: they need a DATA-4 exception of their own, decided when a feature asks for them.

### Where the state of play lives

- **A holder, `ContractsNow`**, in `Quartermaster.Ledger`, beside `CurrentTrip`, takes the same `GameEvent` cases as the recorder and holds the contracts taken and not yet ended in this run of the game: for each, its ID, its definition, and when it was taken.
- **It takes every event**, including those the recorder skips as already written after a restart, so that a restart rebuilds it from the log read again, and history and the actual state never disagree.
- **In memory only**, never written to disk or to the app's log. It is read on the dispatcher, as `CurrentTrip` is.
- **What it can't know**: a contract taken in an earlier run of the game and still held, until it ends or the game announces it again. A tool's result says that it gives what this run of the game shows.
- **This reopens #349's "no holder of its own" for the state of play only.** The game-state layer keeps the state of the game ("State only", `docs/game.md`), since a set of contracts is not a signal with fixed states and ADR 0010 keeps events out of it.

### How a reward pairs with its contract

- **The rule stays**: a credit within 10 s after a contract's `completed` record is that contract's reward, ahead of the rule for a credit in flight (`docs/ledger.md` "The Rules").
- **Two contracts ending together**: each credit goes to the completion it follows most closely that has no reward yet, one credit to each contract, since a reward came within a second of its end. A contract left without a credit has no reward, and its run is closed by its end. So a contract that paid nothing doesn't take the credit of one that ended after it.
- **Across a gap**: a contract that ended while the app was not watching is recorded from the log read again, without `at`. The unwatched entry that spans it is still in no run, and the report says how many contracts ended within it, so that the change is explained but no rate is worked out from it.

### What the LLM's tools gain

- **`contracts_now`**, a tool with no parameter: for each contract the player is on in this run of the game, its giver, its difficulty and the minutes since it was taken, with their count and the note that only this run of the game is shown. It reads `ContractsNow`.
- **`earnings` gains `by: difficulty`**, and its `faction` fills from the run's faction as above, with no change to the tool's parameters.
- **The allow-list** gains the difficulty, from a fixed set of words, and the minutes since a contract was taken. The faction's row names the run's faction: the `issuer`, or the giver derived from the definition. The title, the ID and the definition whole are never sent.

### How 5.0 fits

- **The log stays the source of contract records** on 5.0, and its gaps are read as on 4.10. The 5.0 milestone checks first that its lines are still there.
- **The stream's `actor.tracked_contract`** adds what the log lacks: which contract is tracked, for the context's `contract`, and its objectives done and their total. The recorder matches the tracked contract's title to a contract of this run in memory, from the title of its accept, so that the context names the contract by its ID, and the title is never written. Since no 5.0 build has run, no ledger holds a context `contract` yet, so its meaning can still change.
- **The title for the match** is the text from `Contract Accepted: ` to the `: " [` that ends the notification, never to the next `"`, since a title can hold quote marks. It is held in memory only.
- **No match, or more than one** (two held contracts of one title), leaves the context's `contract` unset, so that a cost is never paired with the wrong contract; it goes to the next reward, as on 4.10.
- **Without the log's lines** on a 5.0 build, the stream's records stand alone, keyed by title and giver, as `docs/ledger.md` "A Contract" has it now.

### #342's answer

Parse the contract lines on 4.10 now, as above. Kills and ship losses are not parsed.

## Alternatives

- **Wait for 5.0** (#342's own recommendation): no work now. Not chosen: the log gives the ID, the end's kind and the reward's moment, which 5.0's tracked contract doesn't, and it covers a gap the stream can't. The log is expected to stay on 5.0.
- **Keep the giver from the comms line**: the game's own organisation name. Not chosen: it was missing at most accepts and generic at one, while the definition was there at every one.
- **Write the giver and the difficulty on the record**: easier to read in the file. Not chosen: a rule written into records can't be recomputed when it improves.
- **Keep the title**: it would name the contract in the report. Not chosen: no report needs it, and it is text the app can't vet.
- **Derive the state of play from the ledger's records**: one source of truth on disk. Not chosen: a question would need a load, the log's records are written in batches, and a contract the ledger left open in an earlier run may have ended unseen.
- **Hold the contracts in the game-state layer**: one place for the state now. Not chosen: a set of contracts is not a signal with fixed states, and ADR 0010 keeps events and named facts out of the layer.

## Consequences

- On 4.10 a contract's run starts no earlier than its taking and ends at its end, and its reward is paired by its end, not by the context.
- aUEC per hour by faction (#44) and by difficulty work on 4.10, and recompute when the rule for a definition's parts improves.
- "What am I on" is answered from the same events as history, and survives a restart of the app, but not of the game.
- The parser gains three lines that hold the handle and the player's ID beside the values kept. It keeps only the contract's ID, the end's kind and the definition, each from its named place in the line.
- A definition whose parts don't follow the pattern gives an unknown difficulty, and a giver that may be a person's name (`Vaughn`) rather than an organisation's, which the report shows as the game names it.
- The giver becomes a name the speaking voice may meet, so the list of words it spells out gains the factions (`docs/voice.md` "The Speaking Voice").
- These change with the work that builds it: `docs/game-log.md` ("Contracts", "Personal Data"); `docs/ledger.md` ("What Is Never Kept", "The Raw Events", "A Contract", "The Activities", "How a Run Is Made", "The Rules", "A Contract's Faction", "Crashes and Gaps", "What the Recorder Takes From the Game"); `docs/voice.md` ("The Ledger's Queries as Tools", "The Allow-List", "The Speaking Voice"); and `docs/game.md` ("The Game-State Layer").
