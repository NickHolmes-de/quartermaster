# The Crew Member

What the crew member is for. It is the aim that the milestone Interactions and Knowledge designs from, so that the design starts from what play needs and not from what the sources happen to send. It describes the aim, not the code. The crew member speaks as Mags today (`docs/voice.md` "The Crew Member"). This document is about what Mags knows and does, more than how Mags sounds.

## The Purpose

**The vision, in the developer's words:** a virtual crew member who knows the Star Citizen universe, the player, their ships and the current mission, answers the questions MMO players typically have, and helps them solve problems. It needs an extensive data source, a live feed that keeps it up to date, and something much better than the current collection of tools on top of it. It should feel a little more alive: its answers take a tone that fits the situation, and it never repeats lists of what it can do.

**The test** is the brief's (`docs/brief.md` "The Test for a Feature"). The crew member says what the game doesn't, or saves the player a step the game makes hard. Who offers a blueprint, where a material is mined and what a goal still lacks all pass the test: the game shows none of them in one place. A reading the HUD already shows fails it, and so does a button the player's hands are already on.

**Why it is designed afresh.** The pieces are well engineered, but they don't add up to a better whole:

- **The ledger is shaped by the telemetry API.** The context's fields are the stream's, and the ledger takes little from the log, though the log holds more. A survey of the developer's 4.10 logs (#363, #366) found contracts, shop purchases with the item and a price, ships destroyed with their killers, blueprints received and crew voice channels (`docs/game-log.md` "Lines Found, Not Parsed"). The ledger has no place for most of them.
- **What the app knows now is spread out.** It is held across the game-state layer, `CurrentTrip`, `LogContext`, ADR 0022's `ContractsNow` and the frames' times, and no document lists it whole.
- **The LLM's tools can't be combined.** Each one answers one fixed question on one dimension, and the LLM may not work out a number. So "what do bounties in the Cutlass earn per hour" (faction by ship) can't be answered. The crew member can only answer the questions someone wrote a query for ahead of time.

## The Five Kinds of Knowledge

"Crafting a Power Plant" ("The Scenarios") uses all five. Each kind has its own sources and its own freshness, so each is listed apart:

- **The universe**: what is true for every player in this build. Examples: blueprints and their recipes, who gives a blueprint and at what standing, where a resource is found, ships, items, prices and places. "Faction ABC offers it to pilots of Senior Contractor standing, and their missions are available from Levski."
- **What the player has**: their blueprints, materials, inventory, ships, cargo, refinery jobs and reputation. "You don't have a blueprint for that", "You already have some."
- **What the player wants**: their goals, their shopping and collecting lists, and their reminders. "I've added the rest to the collecting list."
- **What is happening now**, from the live feed: where the player is, their ship and its state, the contracts they are on, and a refinery job that has just finished. "You can now craft the XYZ power plant", said once the refining is done.
- **The history**, which is the ledger: what play earned, cost and used. "What did that run make", "how much fuel does this route take".

## The Three Abilities

- **Asking questions across all five kinds.** One question can join several kinds. "What do I still need for the power plant" is the recipe (the universe) minus what the player has, and the answer is "need minus have". The LLM writes the question as a query, and the app runs it, so that every figure comes from the app and none from the model's own arithmetic ("Where It Departs From the Current Documents").
- **Changing the player's own data** through typed actions, such as adding to a list, setting a goal or recording what the player says they have. These never touch the game. Acting in the game is unchanged: only on the player's command, and each command one game action. One utterance may hold up to three commands, each carried out as its own, so that it is never a macro (`docs/brief.md` "Voice", GAME-15, GAME-17).
- **Watching the player's goals** against the live state, so that it speaks unasked when one is met. Examples: "you can now craft it", "the refinery job is done", "you've reached Senior Contractor". The code checks the condition as events arrive, not the LLM, so that rules still decide when the app speaks (`docs/voice.md` "When the App Speaks Unasked").

**What Phase 2 answers stays.** Every request the player can make by voice today stays one the crew member carries out or answers, whatever form the tools take: the fixed phrases, the game's actions, and the questions the ledger's queries, the game's readings and the places answer (`docs/voice.md` "The Fixed Phrases", "The Ledger's Queries as Tools", "The Game's Readings as Tools", "The Places as Tools", "The Game's Actions as Tools"). "Where is", "how far is it from here", "how far between" and "do I have enough fuel" are among them. So the redesign adds to what the player can ask, and takes nothing away.

## When It Doesn't Know

What the player has is the weakest kind of knowledge. The game says little of it. A blueprint received shows in the log (#363), but the app can't know what was held before it ran. So the crew member asks ("do you have that blueprint?"), keeps the answer, and builds on it from then on. It never guesses what the player has, and it never takes "not recorded" for "not had".

The same holds for every kind. A fact no source gives is said not to be known, and is never filled in from the model's memory, so that what the crew member says matches the build the player plays (`docs/brief.md` "The LLM's Place").

## The Scenarios

Each scenario is a short dialogue across part of a session, as the developer wants it to go, whether or not the data exists yet. What the crew member says unasked is marked as such, and a situation line sets the scene and marks time passing. The scenarios are examples, not the focus: together they show what the crew member is for. Their figures, places and prices are illustrative, not checked. "Faction ABC" stands for a faction, and "XYZ" and "UVW" for two items.

### Avoiding an Empty Run

> **Situation:** The player is at Levski, not in a ship.
>
> **Player:** I'm going to Lorville now. I'll be taking the Asgard, and it would be a shame to fly empty...
>
> **Crew member:** Buying some commodities here and selling them in Lorville might cover your fuel costs, but check what contracts Covalex have at the moment. They certainly pay better, and you're in good standing with them. Remember, the Asgard has only 96 SCU of cargo space.
>
> **Situation:** Later, at Lorville, having turned in a cargo mission.
>
> **Player:** How did that last contract do?
>
> **Crew member:** You haven't refuelled here yet, but you used 20% of your fuel, so about 750 aUEC, and the contract was for 40,000 aUEC. Better than flying empty, but it took too long and is far below your average.

### Getting Around

> **Situation:** The player is at Everus Harbor in the Cutlass.
>
> **Player:** Where's Seraphim Station?
>
> **Crew member:** In orbit around Crusader.
>
> **Player:** How far is that from here?
>
> **Crew member:** About 36 million kilometres.
>
> **Player:** And from there to Port Tressler?
>
> **Crew member:** About 42 million.
>
> **Player:** Have I got the fuel for both?
>
> **Crew member:** Yes. From here to Seraphim usually takes about a quarter of the Cutlass's quantum fuel, and about the same again to Port Tressler, so you'd arrive with around half.

These are Phase 2's questions about places and fuel, which stay, as every voice request of Phase 2 does ("The Three Abilities").

### Running Low

> **Situation:** The player arrives in Pyro from Stanton.
>
> **Crew member:** *Unasked* Your quantum fuel is below 50%. That's enough to reach Ruin Station, but not to get back to Stanton. You can refuel here, at Stanton Gateway.

### The Shopping List

> **Player:** I need 6 Omniskys for my Asgard. Add them to the shopping list.
>
> **Crew member:** I've added them. They're available at New Babbage, where you can also get the radar on your shopping list. You don't have enough fuel to get there, so I'd recommend a stop at Nyx Gateway.

### A Combat Loop

> **Situation:** The player has taken a combat mission and is approaching it.
>
> **Player:** Ship status.
>
> **Crew member:** All systems nominal, ammo at 100%.
>
> **Situation:** The fight ensues.
>
> **Crew member:** *Unasked* Shields are down, armour is taking damage.
>
> **Crew member:** *Later, Unasked* Armour is depleted, hull taking damage.
>
> **Situation:** The player's ship is destroyed. After they respawn:
>
> **Player:** What did that cost me?
>
> **Crew member:** The claim is 18,000 and you lose the 9,000 bounty you were on. You'd made 64,000 in bounties tonight before that, so you're still ahead. The one who got you was flying a Vanguard.

The HUD shows the shields but not the armour, the hull or the components' state, which take a walk to an engineering terminal, so the status and the callouts pass the test. The shields are named only alongside them.

### Something Is Wrong

> **Player:** The quantum drive isn't working. What's its status?
>
> **Crew member:** It's on fire.
>
> **Situation:** Later, on foot, after a crash on Daymar.
>
> **Player:** I'm bleeding out! Medpen!
>
> **Situation:** The crew member sends the medpen command.
>
> **Crew member:** I've stabilised you for now. The ship is wrecked. You have friends online: try contacting them for a pick-up.

### Where to Mine

> **Player:** I need Quantanium. Where should I go?
>
> **Crew member:** The best spots are in the Aaron Halo. Your Prospector is at Everus Harbor, which is the closest station to it. Remember it degrades: you'll have about 15 minutes once you've got it in the hold.
>
> **Situation:** After the player has dropped it at the refinery.
>
> **Player:** What's the best refining option for this? I want a good yield and don't mind waiting.
>
> **Crew member:** Gas Chromatography. It will be about two hours. I'll tell you when it's ready.
>
> **Situation:** Two hours later.
>
> **Crew member:** *Unasked* The Quantanium at Everus Harbor is ready to collect.

### Crafting a Power Plant

> **Player:** I'd like to craft an XYZ power plant.
>
> **Crew member:** You don't have a blueprint for that, but faction ABC offers it to pilots of Senior Contractor standing, and their missions are available from Levski.
>
> **Situation:** Later.
>
> **Player:** Now let's craft the XYZ power plant.
>
> **Crew member:** That needs x of A and y of B. You already have some, but I've added the rest to the collecting list. A can be mined in the Glaciem Ring.
>
> **Situation:** Later, after refining.
>
> **Crew member:** *Unasked* You can now craft the XYZ power plant.

### A Better Power Plant

> **Player:** My Super Hornet is underpowered. What are my options?
>
> **Crew member:** An A-rated military power plant would be the best choice, but you can't buy those: they're crafted from a blueprint. Do you have one?
>
> **Player:** No.
>
> **Crew member:** Noted. Then the alternatives are A-rated industrial or civilian power plants. Remember, you told me you'd stored a B-rated military power plant at New Babbage.
>
> **Player:** I sold that power plant. Where can I get the blueprint?
>
> **Crew member:** Noted about the power plant. Faction ABC offers it, but only at Senior Contractor. When you last told me, you were an Applicant with them, so you're looking at at least 60 missions.

The crew member asks what it can't know, keeps the answer, builds on what the player told it before, and takes a correction without arguing.

### Ship Stats

> **Situation:** The player is at a station, about to join an Idris's crew.
>
> **Player:** How are the shields on a stock Idris?
>
> **Crew member:** Stock, it carries two size-3 UVW shield generators: about 50,000 in all, regenerating at about 2,000 a second. A Polaris carries about twice that.
>
> **Player:** And the XYZ power plant, what are its stats?
>
> **Crew member:** Size 2, grade A, military. It puts out 9,000, which is 1,500 more than the one your Super Hornet came with, but it runs hotter.

The game shows almost none of these stats, so a player looks them up outside it. The figures are the game's own, from the build the player plays, and a comparison is worked out in code. A ship is said as it comes stock, since what the player has fitted is known only when they say so ("When It Doesn't Know").

### Something Stored

> **Player:** Please remember I've stored an XYZ shield generator at this station.
>
> **Crew member:** Noted.

The player tells the crew member what they've stored, though getting it from the game would be better.

### A Promotion

> **Player:** Woohoo! I'm now a Senior Contractor with Covalex.
>
> **Crew member:** Congratulations. You've now got access to the PQR contract, which pays well, and the STU contract, which gives blueprints for Corbel armour.

The player tells the crew member their standing with a faction, though getting it from the game would be better.

### Game Actions

> **Situation:** The player is coming in to land.
>
> **Player:** Gear down and switch to VTOL.
>
> **Crew member:** Roger.
>
> **Situation:** The crew member sends the commands.

These are two commands in one utterance, each carried out as its own game action, within the three an utterance may hold (GAME-15, GAME-17). It is not a macro, which would be one command leading to several actions.

### Missing Knowledge

> **Player:** Where is Long Stand?
>
> **Crew member:** I've never heard of that place.

A place no source gives is said not to be known, even if the model has heard of it, so that what the crew member says matches the build the player plays.

### Unknown Action

> **Player:** Set the coffee machine to stun.
>
> **Crew member:** Captain, please check your oxygen supply. You appear to be hallucinating again.

The crew member turns down what it can't do in character, without listing what it can.

### End of a Session

> **Player:** That's me done for tonight.
>
> **Crew member:** You made 212,000 in three hours, most of it from the bounties in the Cutlass. The cargo run from Area18 paid least. You're still short of 12 Agricium for the power plant.
>
> **Player:** What should I do next time?
>
> **Crew member:** Bounties paid best tonight, but the Agricium is at Hurston, and you have two hauling contracts there waiting.

## The Facts and Their Sources

Every fact the scenarios need, so that the store is designed from what play needs and what the sources can give, not from one source's shape (#367). Each fact has its kind ("The Five Kinds of Knowledge"), its sources, its freshness, its personal data and the scenarios that need it.

### The Sources

- **S4, the stream on 4.10** (`docs/telemetry.md` "What the Stream Holds"), as seen on LIVE.
- **S5, the stream on 5.0**: the 5.0 definitions, not yet seen in a stream. So an S5 fact is a hope until the "Star Citizen 5.0" milestone confirms it.
- **L, `Game.log`** (`docs/game-log.md`): the lines the app parses, ADR 0022's contract lines, and the lines found but not yet parsed, of which #370 took the purchase, blueprint, ship destroyed, claim, crime stat and wound lines ("Lines Found, Not Parsed").
- **P, the game's files** (`Data.p4k`). The places are read from it already (`docs/locations.md`), and the bindings are too (`docs/bindings.md`). Its ships, components and items, blueprints, contracts with their factions and reputation, mining and refining have been probed (`docs/game-data.md`). A fact still marked "to probe" is one a source likely holds and no one has looked for yet.
- **C, community data**: services that collect what players report or unpack the game's files. None is called yet, and whether one may be is #371:
  - **UEX** (`uexcorp.space`, API 2.0): commodity and item prices by terminal, from players' reports and trade logs. It needs a bearer token from an app the player registers, and allows 60 requests a minute. No licence or terms were found on its public pages.
  - **The Star Citizen Wiki API** (`api.star-citizen.wiki`): ships, items, locations, missions and commodities, from the game's files. It needs a token from an account on the wiki. Its code is MIT, it asks to be credited in public projects, and the game data is CIG's.
  - **Regolith** (`regolith.rocks`): mining locations, ores and refining. No key or licence was found.
  - **`scunpacked-data`** (the Star Citizen Wiki on GitHub): the game's files unpacked as JSON, with no key. Its licence is not confirmed; the related `scunpacked` is GPL-3.0.
- **T, the player telling** the crew member, kept as they said it until they correct it ("When It Doesn't Know").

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

### The Universe

| Fact | Sources | Freshness | Personal data | Scenarios |
|---|---|---|---|---|
| A place: its name, kind, parent, position, services and description | P given (`docs/locations.md`) | per patch | none | Getting Around, Running Low, Shopping List, Where to Mine, Missing Knowledge, Empty Run |
| The distance between two places | P given, worked out in code | per patch | none | Getting Around |
| A ship's cargo space, quantum fuel tank and drive | P given (`docs/game-data.md` "Cargo, Fuel and the Quantum Drive"); C given (Wiki API) | per patch | none | Empty Run, Running Low |
| An item: its name, type, size, grade and class (a military A-rated power plant) | P given (`docs/game-data.md` "Items and Components"; the class only as a line of the description's text); C given (Wiki API) | per patch | none | Shopping List, Better Power Plant, Ship Stats |
| A ship's stock loadout: each component by its port, size and name | P given, but a port's size only as the size of the item that fills it, not the largest it takes (#375) (`docs/game-data.md` "The Stock Loadout"); C given (Wiki API) | per patch | none | Ship Stats, Better Power Plant |
| A component's stats: shield health and regeneration, power output, heat, a quantum drive's speed and fuel use, and the like | P partial: shields, power, cooling and the drive's speed and times given; heat as temperatures, not one figure; the drive's fuel use, but not how it turns into fuel over a distance (`docs/game-data.md` "A Component's Stats"); C given (Wiki API) | per patch | none | Ship Stats, Better Power Plant |
| A comparison of two ships or components | worked out in code from the two rows above | per patch | none | Ship Stats |
| Whether an item is sold, or only crafted | P partial: whether a blueprint makes it, never whether a shop sells it (`docs/game-data.md` "Sold or Crafted"); C partial (prices where players reported them) | per patch | none | Better Power Plant |
| Which shop sells an item, and its price | C partial (UEX, as reported); L partial (a purchase names the shop and a price, but only the player's own) | daily | none from C; the player's from L | Shopping List, Better Power Plant |
| A commodity's buy and sell price at a terminal | C given (UEX, as reported) | daily | none | Empty Run |
| The price of fuel at a stop | C partial (UEX, if it lists it); the ledger partial (the player's own past refills, a debit beside a fuel record) | daily | none from C; the player's from the ledger | Empty Run |
| A blueprint: its recipe (the materials and their amounts) | P given: the materials in SCU, their least quality and the time it takes (`docs/game-data.md` "A Recipe"); C to probe (Wiki API) | per patch | none | Crafting |
| Who offers a blueprint, through which contract, and at what standing | P partial: for 694 of 1,635 blueprints, the contracts whose reward pools hold them, with each contract's faction, standings and area; how the rest are got is not there (`docs/game-data.md` "Who Gives a Blueprint") | per patch | none | Crafting, Better Power Plant, Promotion |
| A faction's standings, in order, and the reputation each needs | P given (`docs/game-data.md` "Factions and Their Standings") | per patch | none | Better Power Plant, Promotion |
| The reputation a contract gives | P given: a fixed amount on most contracts, none or not stated on the rest (`docs/game-data.md` "The Reputation a Contract Gives"); whether a shared contract gives it is not known | per patch | none | Better Power Plant |
| The contracts a standing opens | P given: the contracts that may be offered at it, never what the board offers now (`docs/game-data.md` "The Reputation a Contract Gives") | per patch | none | Promotion |
| Where a mission giver is (missions available from Levski) | P partial: the area a contract is offered in, as the store of places' records; an in-person giver's place only as text (`docs/game-data.md` "Where a Contract Is Offered") | per patch | none | Crafting |
| Where a resource is found, and where best | P partial: the rocks each place may hold and what each is made of, but where best only within a place, not across places (#378) (`docs/game-data.md` "Where a Resource Is Found"); C given (Regolith) | per patch | none | Where to Mine, Crafting, End of Session |
| How fast a resource degrades in the hold (Quantanium) | P partial: the rate and a box's health, but not how they make a time (#378) (`docs/game-data.md` "Decay in the Hold") | per patch | none | Where to Mine |
| A refining method: its yield and how long it takes | P not given: only its name and a line of text (`docs/game-data.md` "Refining"); C given (Regolith) | per patch | none | Where to Mine |
| The game's actions and their keys | P given (`docs/bindings.md`), merged with the player's bindings | per patch | none | Game Actions, Something Wrong, Unknown Action |
| The claim's price for a ship | P not given: only the claim's wait, its expediting fee and a multiplier of a price the archive lacks (`docs/game-data.md` "The Claim"); the ledger partial (the debit after a claim, once the log's claim line marks it, #370) | per patch | none | Combat Loop |

### What the Player Has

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
| Their crime stat | S5 given (its level); L partial (`CrimeStat Rating Increased`, a rise without the level, #370) | live | the player's | — (`player_status` on 5.0) |

### What the Player Wants

| Fact | Sources | Freshness | Personal data | Scenarios |
|---|---|---|---|---|
| A goal (craft the XYZ power plant) | T given | as told | the player's | Crafting, End of Session |
| The shopping list: an item, its number and the ship it is for | T given | as told | the player's | Shopping List |
| The collecting list: a material and its amount | T given, or worked out in code as a recipe less what the player has | as told | the player's | Crafting, End of Session |
| The trip they plan (to Lorville, in the Asgard) | T given; L partial (a quantum target set) | as told | the player's | Empty Run |
| A reminder (the refinery job's end) | T given, or set by the crew member from a job told | as told | the player's | Where to Mine |

### What Is Happening Now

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
| Bleeding, or downed | L partial (the `Bleeding` and `Incapacitated` notifications, which may be the game's hints, #370); S4 partial (the downed event, named in the definitions, not seen, and lost with its frame) | live | health | Something Wrong |
| The player's death, and their respawn | L given (`docs/game-log.md` "A Death and the Respawn") | live | the player's | Combat Loop |
| The player's ship destroyed, and why | L partial (`<Vehicle Destroyed>`, for every ship near; the player's own only by its owner's ID, #370) | live | the player's | Combat Loop, Something Wrong |
| A ship the player destroyed, by its class | L partial (`<Vehicle Destroyed>` whose killer is the player, compared in memory; never its owner or pilot, #370) | live | the player's | Combat Loop |
| The ship that destroyed the player's | none: the line names the killer, never the killer's ship | — | another player's when the killer is a player | Combat Loop |
| The contracts the player is on, with their giver and difficulty | L given (ADR 0022: this run of the game only); S5 partial (the tracked one, with its objectives) | live | the player's | End of Session, Combat Loop |
| A contract's offered reward | none: no line names it, and the stream gives only the balance once it pays | — | the player's | Combat Loop |
| Where a held contract is to be done | none | — | the player's | End of Session |
| The contracts a faction offers now | L partial (`Contract Available`, only those offered to the player) | live | none | Empty Run |
| A refinery job just finished | none | — | the player's | Where to Mine, Crafting |
| Friends online | none: the log subscribes to the friends' channel and names no presence | — | another player's | Something Wrong |
| The voice channel the player is in | L given, naming a ship and a player's handle, and not taken (#370) | live | another player's | none |

### The History

| Fact | Sources | Freshness | Personal data | Scenarios |
|---|---|---|---|---|
| What a run earned, its hours and its rate, by activity, ship and faction | the ledger given (`docs/ledger.md`), from S4 and L | at each load | the player's | Empty Run, Combat Loop, End of Session |
| The player's average for a kind of run | the ledger given | at each load | the player's | Empty Run |
| A contract's reward, its giver, how it ended and how long it took | the ledger given, once ADR 0022 is built | at each load | the player's | Empty Run, Combat Loop |
| The fuel a leg used, and usually uses | the ledger given for hydrogen; quantum only from S5 | at each load | the player's | Empty Run, Getting Around, Running Low |
| The cost of a refill, as a share of the tank | the ledger partial (a refill's debit beside its fuel record, when the player labels it as fuel) | at each load | the player's | Empty Run |
| The running costs of a ship, and where they were paid | the ledger given | at each load | the player's | Combat Loop |
| What a loss cost: the claim and the contract failed | the ledger partial (the debit at a claim, once #370's line marks it; a failed contract, with no amount lost) | at each load | the player's | Combat Loop |
| Where the player has been, and when | the ledger given (stops and legs) | at each load | the player's | End of Session |
| What the player bought, where and for how much | L partial: the shop, the item and the quantity, and the price only when the balance change beside it confirms it (#370) | at each load | the player's | Shopping List, Better Power Plant |

### What the App Knows Now

Everything the app holds, by holder, so that it can be seen whole. Each is in memory and on the dispatcher, unless marked otherwise.

| Holder | What it holds | Fed by | Forgotten |
|---|---|---|---|
| The game-state layer (`docs/game.md` "The Game-State Layer") | The signals: `game_status` (running, loading, menu, in game), `armistice`, `monitored_space`, `quantum_drive` (targeted, idle), the ship's (`landing_gear`, `vtol`, `power`, `power_shields`, `power_thrusters`, `power_weapons`, `lights`, `gimbals`, `decoupled`, and on 5.0 `master_mode`), `seat`, on 5.0 `operator_mode`, the ten `warning_<key>` and `breathable`. The readings: the hydrogen and quantum fuel, the balance, the boost's reserves, the speed, the radar altitude, health, oxygen, hunger, thirst, heart rate, body and outside temperature, decoys and noise, and on 5.0 the hull, the shields and the crime stat | The process, `Game.log`, the stream and the actions sent, by trust | At the game's stop; the ship's at leaving the seat, a ship called or a respawn |
| `TelemetryFeed.LastFrame` | The time of the last frame, so that a stall shows | The stream | Kept past the stream's end |
| `CurrentTrip` (`docs/ledger.md` "The Fuel a Leg Usually Takes") | The ship's class while seated, whether as pilot, whether landed, the stop (the last arrival's destination), the quantum target, the hydrogen and quantum fuel and whether each has been above 0, the jurisdiction, and the route line's start | The recorder's input (ADR 0010) | At a join, a leave, the game's start or stop; the ship's at the stream's end |
| `LogContext` (`docs/ledger.md` "The Context") | The armistice and monitored zones, the jurisdiction, the last target's destination and the last route line | `Game.log` | At a join or the session's end |
| `ContractsNow` (ADR 0022, not yet built) | The contracts taken and not ended in this run of the game: each one's ID, definition and time taken | `Game.log` | At the game's stop |
| The recorder's own state (`docs/ledger.md` "What the Recorder Takes From the Game") | The landing held for 2 s, each fuel's refill watch, a target waiting for its route line, and with ADR 0022 each contract's definition | Its input | At the game's stop |
| The game's detection (`docs/game.md` "Finding the Running Game") | The install's folder and channel, whether the game runs, and when it started | The process | At the game's stop |
| The telemetry setup (`docs/telemetry.md` "The Setup Check") | Whether telemetry is switched on and answering | `user.cfg`, the user's environment and the stream | Checked again at the game's start |
| The ledger (`docs/ledger.md`) | The history: every raw event, and the sessions, entries, runs, legs, contracts and labels derived from them | The recorder | On disk; never |
| The store of places (`docs/locations.md`) | The places of the build it was made from | `Data.p4k`, on the player's command | On disk; at the next update |
| The bindings (`docs/bindings.md`) | The game's actions with their default keys, and the player's own bindings | `Data.p4k`, extracted into the code, and the player's `actionmaps.xml` | In the code and on disk; the player's read when needed |

So the state now is spread over eight holders in memory, and the universe over the store of places and the bindings, in the code and on disk. Nothing holds what the player has or wants, which only the player can give today.

### What No Source Gives

Each stays in the list. What the crew member does without it:

- **Asks the player, and keeps the answer**: the ships they own and where each is stored, a ship's fitted components, the blueprints held before the app ran, the materials and items held, their standing with each faction, and their refinery jobs. Each is what the player has ("When It Doesn't Know"). A refinery job told with its time lets the crew member say when it is ready, which is all "Where to Mine" needs.
- **Says it doesn't know**, and never fills it in from the model's memory:
  - the armour, a component's state beyond its warning light, and the ammunition left;
  - a contract's offered reward, so "you lose the 9,000 bounty" becomes "the bounty failed";
  - where a held contract is to be done;
  - the contracts a faction offers now, beyond those offered to the player;
  - the ship that destroyed the player's: the line names only the killer, who may be another player, so neither is said;
  - a cargo hold's contents.
- **The scenario waits**:
  - for the parsing of the log's purchase, blueprint, ship destroyed, claim, crime stat and wound lines, which #370 took and #369 plans;
  - for #371, on prices and shops, and on refining's yields and times;
  - for #378, on how long Quantanium lasts in the hold and where a resource is best found;
  - for #375, on a port's largest size, so that "would a bigger one fit" can be answered;
  - for 5.0, on the quantum fuel, the hull, the shields' level and the location by name.
- **Never**: friends online. No source gives it, and whether another player is online is their personal data, not the player's. So "Something Is Wrong" ends without it ("try calling for a pick-up").
- **The medpen** ("Something Is Wrong") has no action of its own: the bindings name only `melee_AttackSyringeStab` ("Medical Pen - Inject Other") and the consumables' radial menu (`pc_qs_consumables`), so healing oneself takes the radial and then a use, two inputs. So it can't be one game action (GAME-15) as the table stands, and it is an action on foot, and the fixed phrases are actions for the moments both hands fly (`docs/voice.md` "The Fixed Phrases"). Whether game actions reach beyond the ship's is #367's and #368's.

### Sources Worth Adding

- **`Game.log`'s purchase, blueprint, ship destroyed, claim, crime stat and wound lines**: taken by #370, with what of each is kept (`docs/game-log.md` "Lines Found, Not Parsed"). Where the values are kept is #367's.
- **Community data for prices and shops**: #371.
- **Probes of `Data.p4k`**, as #167 probed it for the places. They decide what #371 asks a community service for, and come before #367's design of the store and #369's milestones:
  - ships with their cargo, fuel and stock loadouts, components with their stats, and items with their grade and class, probed by #372 (`docs/game-data.md`);
  - blueprints and their recipes, contracts with their factions, standings and reputation, where a contract is offered, mining, decay and refining, probed by #373 (`docs/game-data.md`).
- **The 5.0 stream**: the "Star Citizen 5.0" milestone confirms which of S5's facts it sends. Reputation is not in the 5.0 definitions.

## Where It Departs From the Current Documents

The aim departs from what is built in these places. This document doesn't change them. Each change is left to the task that designs it:

- **The crew member's role** (`docs/voice.md` "The Crew Member"): today Mags words answers and debriefs, and hands a command in free phrasing to `game_action`, all in one tone. Here the crew member also keeps the player's data, watches their goals and takes its tone from the situation. Designed in #367 and #368.
- **Nothing of an exchange is kept** (DATA-19, `docs/security/player-data.md`; `docs/voice.md` "When It Is Called"): each exchange starts fresh. The crew member keeps the player's goals, their lists and what they told it. "Now let's craft the XYZ power plant", said later, gets its answer from the goal kept, not from the earlier exchange. Whether what the player told it counts as "what the player said" under DATA-19 is #367's ("What is kept"). What it may refer back to is #368's ("Memory").
- **No parameter is free text** (`docs/voice.md` "The Ledger's Queries as Tools"): a query the LLM writes is free text by nature. What that rule becomes is #367's ("The allow-list as the schema").
- **The fixed tools** (`docs/voice.md` "The Ledger's Queries as Tools"): each answers one question. Which become views or example queries, and which stay, is #367's, as long as every voice request of Phase 2 stays ("The Three Abilities").
- **The code computes every figure** (`CLAUDE.md` "Ground Rules"): today the code's own queries do the arithmetic. A query the LLM writes is run by the code, but the LLM chooses what it adds up, so a wrong join or column would give a wrong figure the app worked out. How such a query is guarded, and how the rule reads for it, is #367's.
- **The out-of-scope answer** (`docs/voice.md` "The Crew Member"): today it lists what can be answered. The crew member never lists what it can do. The rule that replaces it is #368's ("Never listing what it can do").
- **Unasked speech** (`docs/voice.md` "When the App Speaks Unasked"): a goal met is a new kind of it. How it is watched is #367's, and how it is spoken #368's.
- **The order of the phases** (`docs/brief.md` "Phases"): blueprints, mission givers, factions, resources, refining and crafting plans are Phase 5's there. Here they are part of the universe the crew member knows. When each is built is #369's.

The other ground rules hold as they are: nothing touches the game's process, the app acts in the game only on the player's command, and the player's data stays on the PC, reaching the LLM only as the allow-list names it (`CLAUDE.md` "Ground Rules").

## Open Points for the Later Tasks

These are pointers only, not decided here:

- **The store and how the LLM queries it** (#367). The recommendation so far is SQL over a read-only store whose views are the allow-list, rather than JavaScript run in the app, for three reasons:
  - the questions are mostly filter, group and aggregate;
  - a read-only connection is safe by construction;
  - the views keep the allow-list structural.
- **How it speaks** (#368): the tone from the situation, no lists of what it can do, its memory, and unasked speech.
- **The implementation milestones** (#369): what is built first, so that the crew member is useful early.
