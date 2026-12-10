# What the App Knows and What It Lacks

The part of the crew member's design (`docs/crew-member.md`) on what the app holds now, what no source gives, and the sources worth adding.

## What the App Knows Now

Everything the app holds, by holder, so that it can be seen whole. Each is in memory and on the dispatcher, unless marked otherwise.

| Holder | What it holds | Fed by | Forgotten |
|---|---|---|---|
| The game-state layer (`docs/game.md` "The Game-State Layer") | The signals: `game_status` (running, loading, menu, in game), `armistice`, `monitored_space`, `quantum_drive` (targeted, idle), the ship's (`landing_gear`, `vtol`, `power`, `power_shields`, `power_thrusters`, `power_weapons`, `lights`, `gimbals`, `decoupled`, and on 5.0 `master_mode`), `seat`, on 5.0 `operator_mode`, the ten `warning_<key>` and `breathable`. The readings: the hydrogen and quantum fuel, the balance, the boost's reserves, the speed, the radar altitude, health, oxygen, hunger, thirst, heart rate, body and outside temperature, decoys and noise, and on 5.0 the hull, the shields and the crime stat | The process, `Game.log`, the stream and the actions sent, by trust | At the game's stop; the ship's at leaving the seat, a ship called or a respawn |
| `TelemetryFeed.LastFrame` | The time of the last frame, so that a stall shows | The stream | Kept past the stream's end |
| `CurrentTrip` (`docs/ledger-measures.md` "The Fuel a Leg Usually Takes") | The ship's class while seated, whether as pilot, whether landed, the stop (the last arrival's destination), the quantum target, the hydrogen and quantum fuel and whether each has been above 0, the jurisdiction, and the route line's start | The recorder's input (`docs/ledger.md` "The Raw Events") | At a join, a leave, the game's start or stop; the ship's at the stream's end |
| `LogContext` (`docs/ledger.md` "The Context") | The armistice and monitored zones, the jurisdiction, the last target's destination and the last route line | `Game.log` | At a join or the session's end |
| `ContractsNow` (`docs/crew-member-store.md` "The Tables") | The contracts taken and not ended in this run of the game: each one's ID, definition and its ID, and time taken; and the game's channel. A contract taken in an earlier run of the game is not known until the game announces it again, and one whose end line gives no valid ID stays held until the game stops | The recorder's input from `Game.log`, the lines it skips after a restart included | At the game's start or stop |
| `LogMomentsNow` (`docs/crew-member-store.md` "The Tables") | When the crime stat last rose in this session, and the last `bleeding` or `downed` notice with its time | `Game.log`'s lines, and the recorder's input for the session's ends | Both at a join, a leave, a quit, the game's start or stop; the wound at a death or a spawn |
| The recorder's own state (`docs/ledger-recorder.md` "What the Recorder Takes From the Game") | The landing held for 2 s, each fuel's refill watch, a target waiting for its route line, and each contract's definition | Its input | At the game's stop |
| The game's detection (`docs/game.md` "Finding the Running Game") | The install's folder and channel, whether the game runs, and when it started | The process | At the game's stop |
| The telemetry setup (`docs/telemetry.md` "The Setup Check") | Whether telemetry is switched on and answering | `user.cfg`, the user's environment and the stream | Checked again at the game's start |
| The ledger (`docs/ledger.md`) | The history: every raw event, and the sessions, entries, runs, legs, contracts and labels derived from them | The recorder | On disk; never |
| The store of places (`docs/locations.md`) | The places of the build it was made from | `Data.p4k`, on the player's command | On disk; at the next update |
| The bindings (`docs/bindings.md`) | The game's actions with their default keys, and the player's own bindings | `Data.p4k`, extracted into the code, and the player's `actionmaps.xml` | In the code and on disk; the player's read when needed |

So the state now is spread over eight holders in memory, and the universe over the store of places and the bindings, in the code and on disk. Nothing holds what the player has or wants, which only the player can give today.

## What No Source Gives

Each stays in the list. What the crew member does without it:

- **Asks the player, and keeps the answer**: the ships they own and where each is stored, a ship's fitted components, the blueprints held before the app ran, the materials and items held, their standing with each faction, and their refinery jobs. Each is what the player has (`docs/crew-member.md` "When It Doesn't Know"). A refinery job told with its time lets the crew member say when it is ready, which is all `docs/crew-member.md` "Where to Mine" needs.
- **Says it doesn't know**, and never fills the fact or figure in from the model's memory, though lore and opinion may follow (`docs/brief.md` "The LLM's Place"):
  - the armour, a component's state beyond its warning light, and the ammunition left;
  - a contract's offered reward, so "you lose the 9,000 bounty" becomes "the bounty failed";
  - where a held contract is to be done;
  - the contracts a faction offers now, beyond those offered to the player;
  - the ship that destroyed the player's: the line names only the killer, who may be another player, so neither is said;
  - a cargo hold's contents;
  - a refining method's yield and time, which no source the app takes gives (`docs/security/cloud-services.md` "The Price Download");
  - prices and shops, when the player has given no UEX token;
  - a port's largest size, which only the archive's encrypted entries hold (GAME-18, `docs/game-data.md` "What Is Not There"), so "would a bigger one fit" is answered only for the size the ship comes with.
- **The scenario waits**:
  - for the parsing of the log's purchase, blueprint, ship destroyed, claim, crime stat and wound lines, which #370 took and the milestone What the Log Tells builds;
  - for UEX's prices and shops (`docs/security/cloud-services.md` "The Price Download"), once UEX says what it keeps of a request (#398), in a milestone of its own after The Notebook and Goals;
  - for #378, on how long Quantanium lasts in the hold and where a resource is best found;
  - for 5.0, on the quantum fuel, the hull, the shields' level and the location by name.
- **Never**: friends online. No source gives it, and whether another player is online is their personal data, not the player's. So `docs/crew-member.md` "Something Is Wrong" ends without it ("try calling for a pick-up").
- **The medpen** (`docs/crew-member.md` "Something Is Wrong") has no action of its own: the bindings name only `melee_AttackSyringeStab` ("Medical Pen - Inject Other") and the consumables' radial menu (`pc_qs_consumables`), so healing oneself takes the radial and then a use, two inputs. An action on foot may be a phrase, but only as one action of the bindings table (GAME-15, `docs/voice-commands.md` "The Fixed Phrases", #381), so the medpen waits until the game binds it as one. Until then the crew member says, in character, that it can't do that.

## Sources Worth Adding

- **`Game.log`'s purchase, blueprint, ship destroyed, claim, crime stat and wound lines**: taken by #370, with what of each is kept (`docs/game-log.md` "The Crew Member's Lines"). The values are to be kept as the ledger's raw events, and read through the store's `has` and `history` tables (`docs/crew-member-store.md` "The Store and Its Queries").
- **Community data for prices and shops**: UEX, with the player's token, once UEX says what it keeps of a request (`docs/security/cloud-services.md` "The Price Download", #398).
- **Probes of `Data.p4k`**, as #167 probed it for the places. They showed what the archive lacks, and so what UEX is taken for (`docs/security/cloud-services.md` "The Price Download"), and come before #367's design of the store and #369's milestones:
  - ships with their cargo, fuel and stock loadouts, components with their stats, and items with their grade and class, probed by #372 (`docs/game-data.md`);
  - blueprints and their recipes, contracts with their factions, standings and reputation, where a contract is offered, mining, decay and refining, probed by #373 (`docs/game-data.md`).
- **The 5.0 stream**: the "Star Citizen 5.0" milestone confirms which of S5's facts it sends. Reputation is not in the 5.0 definitions.
