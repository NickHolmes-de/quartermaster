# The Facts and Their Sources

The part of the crew member's design (`docs/crew-member.md`) on every fact the scenarios need, by kind: its sources, its freshness and its personal data.

Every fact the scenarios need, so that the store is designed from what play needs and what the sources can give, not from one source's shape (#367). Each fact has its kind (`docs/crew-member.md` "The Five Kinds of Knowledge"), its sources, its freshness, its personal data and the scenarios that need it.

## The Sources

- **S4, the stream on 4.10** (`docs/telemetry-stream.md` "What the Stream Holds"), as seen on LIVE.
- **S5, the stream on 5.0**: the 5.0 definitions, not yet seen in a stream. So an S5 fact is a hope until the "Star Citizen 5.0" milestone confirms it.
- **L, `Game.log`** (`docs/game-log.md` and its parts): the lines the app parses, the contract lines (`docs/game-log-travel.md` "Contracts"), the purchase, blueprint, claim, ship destroyed, crime stat and wound lines that #370 took ("The Crew Member's Lines"), and the lines found but not parsed ("Lines Found, Not Parsed").
- **P, the game's files** (`Data.p4k`). The places are read from it already (`docs/locations.md`), and the bindings are too (`docs/bindings.md`). Its ships, components and items, blueprints, contracts with their factions and reputation, mining and refining have been probed (`docs/game-data.md`). A fact still marked "to probe" is one a source likely holds and no one has looked for yet.
- **C, community data**: UEX (`uexcorp.space`, API 2.0 at `api.uexcorp.uk`) alone, for prices and which shop sells an item, and nothing the archive holds (`docs/security/cloud-services.md` "The Price Download"). Its commodity and item prices by terminal come from players' reports and trade logs. The player registers an app at UEX and gives the crew member its token, and the whole tables are downloaded at most once a day. Its terms allow this (#398), but UEX is not called until it says what it keeps of a request (CLOUD-2, `docs/security/cloud-services.md` "UEX's Terms"). The Star Citizen Wiki API, Regolith and `scunpacked-data` were weighed and not taken.
- **T, the player telling** the crew member, kept as they said it until they correct it (`docs/crew-member.md` "When It Doesn't Know").

In the tables, a source is marked **given**, **partial** (with what is missing), **not given** (where it was looked at and lacks the fact) or **to probe**. A source not named gives nothing of the fact.

**Freshness** is one of these:

- **per patch**: the build's, from the archive;
- **daily**: as the community reports it;
- **at each load**: the ledger's, derived again;
- **live**: as the game sends it;
- **as told**: until the player corrects it.

**Personal data** follows `docs/brief.md` "Personal Data" and `docs/security/player-data.md`:

- **the player's**: their play, kept on the PC (DATA-1, DATA-3);
- **another player's**: never kept and never sent (DATA-4, DATA-13);
- **health**: leaves only as DATA-23 allows;
- **none**: the same for every player.

**The scenarios** are named by short forms of their headings: Empty Run, Getting Around, Running Low, Shopping List, Combat Loop, Something Wrong, Where to Mine, Crafting, Better Power Plant, Ship Stats, Something Stored, Promotion, Game Actions, Missing Knowledge, Unknown Action, End of Session.

## The Universe

| Fact | Sources | Freshness | Personal data | Scenarios |
|---|---|---|---|---|
| A place: its name, kind, parent, position, services and description | P given (`docs/locations.md`) | per patch | none | Getting Around, Running Low, Shopping List, Where to Mine, Missing Knowledge, Empty Run |
| The distance between two places | P given, worked out in code | per patch | none | Getting Around |
| A ship's cargo space, quantum fuel tank and drive | P given (`docs/game-data.md` "Cargo, Fuel and the Quantum Drive") | per patch | none | Empty Run, Running Low |
| An item: its name, type, size, grade and class (a military A-rated power plant) | P given (`docs/game-data.md` "Items and Components"; the class only as a line of the description's text) | per patch | none | Shopping List, Better Power Plant, Ship Stats |
| A ship's stock loadout: each component by its port, size and name | P given, but a port's size only as the size of the item that fills it, not the largest it takes (GAME-18, `docs/game-data.md` "What Is Not There") (`docs/game-data.md` "The Stock Loadout") | per patch | none | Ship Stats, Better Power Plant |
| A component's stats: shield health and regeneration, power output, heat, a quantum drive's speed and fuel use, and the like | P partial: shields, power, cooling and the drive's speed and times given; heat as temperatures, not one figure; the drive's fuel use, but not how it turns into fuel over a distance (`docs/game-data.md` "A Component's Stats") | per patch | none | Ship Stats, Better Power Plant |
| A comparison of two ships or components | worked out in code from the two rows above | per patch | none | Ship Stats |
| Whether an item is sold, or only crafted | P partial: whether a blueprint makes it, never whether a shop sells it (`docs/game-data.md` "Sold or Crafted"); C partial (prices where players reported them) | per patch | none | Better Power Plant |
| Which shop sells an item, and its price | C partial (UEX, as reported); L partial (a purchase names the shop and a price, but only the player's own) | daily | none from C; the player's from L | Shopping List, Better Power Plant |
| A commodity's buy and sell price at a terminal | C given (UEX, as reported) | daily | none | Empty Run |
| The price of fuel at a stop | C partial (UEX, if it lists it); the ledger partial (the player's own past refills, a debit beside a fuel record) | daily | none from C; the player's from the ledger | Empty Run |
| A blueprint: its recipe (the materials and their amounts) | P given: the materials in SCU, their least quality and the time it takes (`docs/game-data.md` "A Recipe") | per patch | none | Crafting |
| Who offers a blueprint, through which contract, and at what standing | P partial: for 694 of 1,635 blueprints, the contracts whose reward pools hold them, with each contract's faction, standings and area; how the rest are got is not there (`docs/game-data.md` "Who Gives a Blueprint") | per patch | none | Crafting, Better Power Plant, Promotion |
| A faction's standings, in order, and the reputation each needs | P given (`docs/game-data.md` "Factions and Their Standings") | per patch | none | Better Power Plant, Promotion |
| The reputation a contract gives | P given: a fixed amount on most contracts, none or not stated on the rest (`docs/game-data.md` "The Reputation a Contract Gives"); whether a shared contract gives it is not known | per patch | none | Better Power Plant |
| The contracts a standing opens | P given: the contracts that may be offered at it, never what the board offers now (`docs/game-data.md` "The Reputation a Contract Gives") | per patch | none | Promotion |
| Where a mission giver is (missions available from Levski) | P partial: the area a contract is offered in, as the store of places' records; an in-person giver's place only as text (`docs/game-data.md` "Where a Contract Is Offered") | per patch | none | Crafting |
| Where a resource is found, and where best | P partial: the rocks each place may hold and what each is made of, but where best only within a place, not across places (#378) (`docs/game-data.md` "Where a Resource Is Found") | per patch | none | Where to Mine, Crafting, End of Session |
| How fast a resource degrades in the hold (Quantanium) | P partial: the rate and a box's health, but not how they make a time (#378) (`docs/game-data.md` "Decay in the Hold") | per patch | none | Where to Mine |
| A refining method: its yield and how long it takes | P not given: only its name and a line of text (`docs/game-data.md` "Refining"); no community service is taken for it (`docs/security/cloud-services.md` "The Price Download") | per patch | none | Where to Mine |
| The game's actions and their keys | P given (`docs/bindings.md`), merged with the player's bindings | per patch | none | Game Actions, Something Wrong, Unknown Action |
| The claim's price for a ship | P not given: only the claim's wait, its expediting fee and a multiplier of a price the archive lacks (`docs/game-data.md` "The Claim"); the ledger partial (the debit after a claim, once the log's claim line marks it, #370) | per patch | none | Combat Loop |

## What the Player Has

| Fact | Sources | Freshness | Personal data | Scenarios |
|---|---|---|---|---|
| The ships they own, and where each is stored | L partial (a count of the player's ships at a terminal, and a ship stored at a named kiosk, never the list); T given | as told | the player's | Where to Mine, Empty Run, Ship Stats |
| The ship they sit in | S4 given (its class); S5 given | live | the player's | every scenario in a ship |
| A ship's fitted components (its power plant) | P partial (the ship's stock loadout, `docs/game-data.md` "The Stock Loadout"); T given | as told | the player's | Better Power Plant, Ship Stats |
| The blueprints they hold | L partial (`Received Blueprint`, only while the app runs, #370); T given | as told, then each receipt | the player's | Crafting, Better Power Plant |
| The materials and items they hold, and where | L partial (a purchase names the item and quantity, #370; nothing of mining, looting or selling); T given | as told | the player's | Crafting, Something Stored, Better Power Plant, End of Session |
| Their cargo now | none | — | the player's | Empty Run |
| Their refinery jobs: the ore, the method, where and when done | T given (the player tells what the terminal shows) | as told | the player's | Where to Mine, Crafting |
| Their standing with a faction | T given; S5 not in the definitions | as told | the player's | Empty Run, Better Power Plant, Promotion |
| Their balance | S4 given; S5 given | live | the player's, never sent | — (the ledger's entries) |
| Their crime stat | S5 given (its level); L partial (`CrimeStat Rating Increased`, a rise without the level, #370) | live | the player's | — (`player_now` on 5.0) |

## What the Player Wants

| Fact | Sources | Freshness | Personal data | Scenarios |
|---|---|---|---|---|
| A goal (craft the XYZ power plant) | T given | as told | the player's | Crafting, End of Session |
| The shopping list: an item, its number and the ship it is for | T given | as told | the player's | Shopping List |
| The collecting list: a material and its amount | T given, or worked out in code as a recipe less what the player has | as told | the player's | Crafting, End of Session |
| The trip they plan (to Lorville, in the Asgard) | T given; L partial (a quantum target set) | as told | the player's | Empty Run |
| A reminder (the refinery job's end) | T given, or set by the crew member from a job told | as told | the player's | Where to Mine |

## What Is Happening Now

| Fact | Sources | Freshness | Personal data | Scenarios |
|---|---|---|---|---|
| Where the player is | L partial (the last jump's arrival, or the route line's start at a target; the jurisdiction); S5 given (`actor.location`) | live | the player's | Empty Run, Getting Around, Running Low, Shopping List, Where to Mine, Something Stored |
| That they arrived in another system | L partial (the jurisdiction entered; a jump point's arrival) | live | the player's | Running Low |
| On foot or seated, and in which seat | S4 given | live | the player's | Empty Run, Something Wrong |
| The hydrogen in the tank | S4 given | live | the player's | Getting Around, Empty Run |
| The quantum fuel in the tank | S4 not given (never sent); S5 given | live | the player's | Getting Around, Running Low, Shopping List |
| The ship's power, gear, VTOL and landing | S4 given | live | the player's | Game Actions, Combat Loop |
| The ship's warning lights | S4 given | live | the player's | Combat Loop, Something Wrong |
| The shields | S4 partial (the shields' light and power); S5 given (level and faces) | live | the player's | Combat Loop |
| The hull | S5 given (overall only) | live | the player's | Combat Loop |
| The armour | none | — | the player's | Combat Loop |
| A component's state (the quantum drive on fire) | S4 partial (the quantum drive's warning light) | live | the player's | Something Wrong |
| Ammunition left | S4 not given (only each weapon's power and readiness); the countermeasures given | live | the player's | Combat Loop |
| The player's health and vitals | S4 given | live | health | Something Wrong |
| Bleeding, or downed | L partial (the `Bleeding` and `Incapacitated` notifications, which may be the game's hints, #370, held in memory and never in the ledger); S4 partial (the downed event, named in the definitions, not seen, and lost with its frame) | live | health | Something Wrong |
| The player's death, and their respawn | L given (`docs/game-log-lines.md` "A Death and the Respawn") | live | the player's | Combat Loop |
| The player's ship destroyed, and why | L partial (`<Vehicle Destroyed>`, for every ship near; the player's own only by its owner's ID, #370) | live | the player's | Combat Loop, Something Wrong |
| A ship the player destroyed, by its class | L partial (`<Vehicle Destroyed>` whose killer is the player, compared in memory; never its owner or pilot, #370) | live | the player's | Combat Loop |
| The ship that destroyed the player's | none: the line names the killer, never the killer's ship | — | another player's when the killer is a player | Combat Loop |
| The contracts the player is on, with their giver and difficulty | L given (`docs/ledger-runs.md` "A Contract": this run of the game only); S5 partial (the tracked one, with its objectives) | live | the player's | End of Session, Combat Loop |
| A contract's offered reward | none: no line names it, and the stream gives only the balance once it pays | — | the player's | Combat Loop |
| Where a held contract is to be done | none | — | the player's | End of Session |
| The contracts a faction offers now | L partial (`Contract Available`, only those offered to the player) | live | none | Empty Run |
| A refinery job just finished | none | — | the player's | Where to Mine, Crafting |
| Friends online | none: the log subscribes to the friends' channel and names no presence | — | another player's | Something Wrong |
| The voice channel the player is in | L given, naming a ship and a player's handle, and not taken (#370) | live | another player's | none |

## The History

| Fact | Sources | Freshness | Personal data | Scenarios |
|---|---|---|---|---|
| What a run earned, its hours and its rate, by activity, ship and faction | the ledger given (`docs/ledger-runs.md` "The Runs", `docs/ledger-measures.md` "aUEC per Hour"), from S4 and L | at each load | the player's | Empty Run, Combat Loop, End of Session |
| The player's average for a kind of run | the ledger given | at each load | the player's | Empty Run |
| A contract's reward, its giver, how it ended and how long it took | the ledger given (`docs/ledger-runs.md` "A Contract") | at each load | the player's | Empty Run, Combat Loop |
| The fuel a leg used, and usually uses | the ledger given for hydrogen; quantum only from S5 | at each load | the player's | Empty Run, Getting Around, Running Low |
| The cost of a refill, as a share of the tank | the ledger partial (a refill's debit beside its fuel record, when the player labels it as fuel) | at each load | the player's | Empty Run |
| The running costs of a ship, and where they were paid | the ledger given | at each load | the player's | Combat Loop |
| What a loss cost: the claim and the contract failed | the ledger partial, designed (`docs/ledger-measures.md` "What a Loss Cost"): the claim's debit, and each contract failed with what it usually pays, never its offered reward | at each load | the player's | Combat Loop |
| Where the player has been, and when | the ledger given (stops and legs) | at each load | the player's | End of Session |
| What the player bought, where and for how much | L partial: the shop, the item and the quantity, and the price only when the balance change beside it confirms it (#370) | at each load | the player's | Shopping List, Better Power Plant |
