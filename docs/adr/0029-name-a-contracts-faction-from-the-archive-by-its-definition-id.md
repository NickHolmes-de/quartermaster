# Name a Contract's Faction From the Archive by Its Definition ID

## Status

Folded into docs/ledger-runs.md "A Contract's Faction", 2026-12-10.

## Context

ADR 0022 records a contract from `Game.log`, carrying its definition, such as `InterSec_Bounty_Nyx_Hard`. Its point "A run's faction" takes the `issuer` where a source names one, and otherwise the giver derived at each load from the definition's first part (`InterSec`). That giver is a short form, not the faction's name, and the parts vary: the comms line spells one giver `BountyHunterGuild` where the definition has `BountyHuntersGuild` (`docs/game-log.md` "Contracts").

#373's probe found that the archive names the faction exactly (`docs/game-data.md` "A Contract", "How the Game's Names Join"):

- **A contract's definition** is its `debugName`, in a `ContractGenerator` record. Its handler names a `FactionReputation` record, whose display name is the game's own: "InterSec Defense Solutions", as the reputation screens show it.
- **The definition's name is not unique**: the 2,578 contracts hold 2,561 names, and 15 names stand for two contracts each. The contract's `id`, a GUID, is the exact key.
- **The log names that ID**: the objective marker that gives the definition also gives `contractDefinitionId[…]`, which was the contract's `id` each time in the developer's logs of this build.
- **ADR 0022 is not built yet**, so no ledger holds a `contract` record, and a field added to it now costs no history.

#377 asked whether the faction should come from the archive. The developer answered on 2026-12-03: from the archive, falling back to the first part; joined by the definition's ID, recorded beside the definition; and the archive ahead of the stream's `issuer`.

## Decision

**A contract's faction is the display name of its handler's `FactionReputation` in the store of the game's data, found by the contract's definition ID, which the `contract` record gains; else the `issuer` a source names; else the definition's first part, as ADR 0022 derives it.**

- **The record gains `definition_id`**: the objective marker's `contractDefinitionId`, kept by the recorder for the run of the game beside the definition and written on each of the contract's records once known, as ADR 0022 does the definition. It is checked as a GUID, as the contract's ID is. It names a contract the game defines, not the player.
- **The join is by `definition_id`**, and by the definition's name only for a record without the ID, where the name stands for one contract in the store. A name that stands for two contracts gives no faction from the store.
- **The order**, at each load:
  1. the store's faction for the contract;
  2. the `issuer` of its records, where a source names one (5.0's stream);
  3. the giver from the definition's first part (ADR 0022).
  So each faction keeps one spelling across 4.10 and 5.0 history, and the by-faction report doesn't split one faction into two rows.
- **Which store**: the store of the record's channel, and then the other channels' stores in the order the report reads the places' stores (`docs/locations.md`, `PlaceStoreFile.Paths`), the first that knows the contract. A store built from another build still answers, as the places' does, since the ID is the game's own key and a definition the build has dropped is simply not found. The places' check that a store's build matches the game's, and the tray's note when it doesn't, are the reminder to rebuild it.
- **Derived at each load, never written**, as ADR 0022's giver is. So the whole history takes the archive's names as soon as the store holds the contracts, and recomputes when it is rebuilt.
- **Independent of voice**: the ledger's load reads the contracts' factions from the store's file itself, as the report reads the places' stores, so that the report and `earnings` name the same faction whether voice is on or not.
- **Everywhere ADR 0022 names a contract's giver or a run's faction**, it is the faction by this order: the report, `earnings`, `contracts_now` and the allow-list's faction row. The definition's ID, like the contract's ID and the definition whole, is never sent.
- **Until the store holds the contracts**, the store answers for none, and the faction is the `issuer` or the first part, as ADR 0022 has it.

## Alternatives

- **The first part, as ADR 0022 has it**: it needs nothing beyond the log. Not chosen: the giver is a short form, and one faction can be spelt two ways.
- **The archive only**: simpler. Not chosen: a contract the store doesn't know, from a store not yet built or a build it predates, would have no faction.
- **Join by the definition's name only**: no change to the record. Not chosen: 15 names stand for two contracts each, and the ID is the exact key the log already gives.
- **The stream's `issuer` ahead of the archive**: ADR 0022's order, where a source naming the issuer wins. Not chosen: the stream's spelling is not known until 5.0, and if it differs from the archive's one faction would be two rows.

## Consequences

- The ledger, the report and the voice name a faction as the game's reputation screens do, and the history fills in with no change to what is recorded.
- A contract the store doesn't know still has a faction, from the issuer or the first part, which may be a short form or a person's name (`Vaughn`), shown as ADR 0022 says.
- A faction can change its name in the report when the store is rebuilt for a new build, if the game renamed it. Its history follows, as for any better rule.
- The ledger's load gains a read of the store's file, and the store's extraction must keep each contract's ID, definition and faction's display name (`docs/game-data.md` "A Contract").
- The full names are longer words for the speaking voice; those it can't sound go into the game's lexicon by hand (ADR 0021).
- ADR 0022's point "A run's faction" is superseded by this ADR. Its giver from the first part stays, as the last fallback.
- These change with the work that builds it, beside those ADR 0022 lists: `docs/ledger.md` ("The Raw Events", "A Contract's Faction"), `docs/game-log.md` ("Contracts") and `docs/voice.md` ("The Allow-List"). `docs/game-data.md` "How the Game's Names Join" names this ADR now.
