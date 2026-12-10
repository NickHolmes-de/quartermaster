# What No Source Gives

The part of the crew member's design (`docs/crew-member.md`) on what no source gives, and the sources worth adding. What the app holds now is in each holder's own document: the game-state layer and the game's detection (`docs/game.md`), the telemetry setup (`docs/telemetry.md`), the recorder's state and the trip (`docs/ledger-recorder.md`, `docs/ledger-measures.md`), the ledger (`docs/ledger.md`), the places (`docs/locations.md`), the bindings (`docs/bindings.md`) and the store's tables (`docs/crew-member-store.md` "The Tables").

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
