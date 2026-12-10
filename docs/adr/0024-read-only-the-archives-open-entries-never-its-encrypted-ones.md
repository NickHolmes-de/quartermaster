# Read Only the Archive's Open Entries, Never Its Encrypted Ones

## Status

Folded into docs/security/the-game.md "Nothing Touches the Game" and docs/game-data.md "What Is Not There", 2026-12-10.

## Context

On LIVE 4.10, 4,296 entries of `Data.p4k` are encrypted, all under `Data\Scripts` (`docs/bindings.md` "The Archive"). #372's probe found three kinds that bear on ships and items (`docs/game-data.md` "What Is Not There"):

- **The vehicles' implementations** (`Data\Scripts\Entities\Vehicles\Implementations\Xml\<ship>.xml`): a ship's parts and item ports, with each port's smallest and largest size and the item types it takes. Without them the app knows the size of what a port holds stock, but not the largest it would take.
- **8 ships' loadouts** (`Data\Scripts\Loadouts\…`): templates and derelict Cutlasses, none a ship a player owns. Every other ship's stock loadout is in the DataForge database.
- **The shop inventories** (`Data\Scripts\ShopInventories\`, 120 files): named for shops such as Port Olisar's, which left the game years ago, so likely stale. Prices come from UEX (ADR 0023).

Community tools read these entries with a key that is widely published. Reading them is a step beyond reading the archive's open entries: CIG chose to encrypt them, and it is not known whether CIG would object (`docs/security/the-game.md` "CIG's Terms"). The question was #375, and the developer decided it in the session that answered it.

## Decision

**The app reads only the entries `Data.p4k` leaves open. It never decrypts an encrypted entry, and holds no key to do so.**

- **The reader refuses an encrypted entry**, as `P4kArchive` does today, and no code of the app's, a probe's or a tool's works around it (GAME-18).
- **A port's largest size stays unknown.** "Would a bigger one fit" is answered only for the size the ship comes with, and the crew member says so.
- **The 8 template loadouts and the shop inventories are not read.** No ship a player owns needs the first, and ADR 0023 takes prices and shops from UEX.
- **A fact found only in an encrypted entry** stays "not given" in `docs/crew-member.md` "The Facts and Their Sources", or comes from another source.

## Alternatives

- **Ask CIG first**, with the other questions about reading the archive, and read them only if CIG agrees, the key a published constant in the code. Not chosen by the developer: the open entries give every fact "Ship Stats" and "A Better Power Plant" need but a port's largest size, and the shop inventories would not give live prices, so the entries would add one fact at the cost of a key in the code.
- **Read them now**, as community tools do. Not chosen by the developer: encryption is CIG's way of saying "not this", and the ground rules keep the app clear of anything the game's makers might object to (`CLAUDE.md` "Ground Rules").

## Consequences

- The app reads nothing CIG chose to hide, so what it reads of the archive is what any player's copy of the game leaves open, which keeps the question CIG's support is asked before publishing to the open entries alone (ADR 0018).
- No key is in the code, so neither the secret scan nor a reader of the repo has one to weigh.
- "Ship Stats" and "A Better Power Plant" compare components of a port's stock size only. A player who fits a larger one can say so, and the crew member keeps it as what the player has.
- A patch that moves a needed fact into an encrypted entry takes that fact away. The probes of a new build find it, and it is then "not given".
