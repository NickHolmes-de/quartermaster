# The Crew Member

What the crew member is for. It is the aim that the milestone Interactions and Knowledge designs from, so that the design starts from what play needs and not from what the sources happen to send. It describes the aim and the design of the store, not the code. The crew member speaks as Mags today (`docs/voice-llm.md` "The Crew Member"). This document is about what Mags knows and does, and, in "How the Crew Member Speaks", how Mags sounds.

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
- **Watching the player's goals** against the live state, so that it speaks unasked when one is met. Examples: "you can now craft it", "the refinery job is done", "you've reached Senior Contractor". The code checks the condition as events arrive, not the LLM, so that rules still decide when the app speaks (`docs/voice-callouts.md` "When the App Speaks Unasked").

**What Phase 2 answers stays.** Every request the player can make by voice today stays one the crew member carries out or answers, whatever form the tools take: the fixed phrases, the game's actions, and the questions the ledger's views, the game's readings and the places answer (`docs/voice-commands.md` "The Fixed Phrases", `docs/voice-llm-views.md` "The Ledger's Views", `docs/voice-llm-readings.md` "The Game's Readings as Views", `docs/voice-llm-views.md` "The Places' Views and Functions", "The Game's Actions as Tools"). "Where is", "how far is it from here", "how far between" and "do I have enough fuel" are among them. So the redesign adds to what the player can ask, and takes nothing away.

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
- **C, community data**: UEX (`uexcorp.space`, API 2.0 at `api.uexcorp.uk`) alone, for prices and which shop sells an item, and nothing the archive holds (ADR 0023). Its commodity and item prices by terminal come from players' reports and trade logs. The player registers an app at UEX and gives the crew member its token, and the whole tables are downloaded at most once a day. Its terms allow this (#398), but UEX is not called until it says what it keeps of a request (CLOUD-2, `docs/security/cloud-services.md` "UEX's Terms"). The Star Citizen Wiki API, Regolith and `scunpacked-data` were weighed and not taken.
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
| A ship's cargo space, quantum fuel tank and drive | P given (`docs/game-data.md` "Cargo, Fuel and the Quantum Drive") | per patch | none | Empty Run, Running Low |
| An item: its name, type, size, grade and class (a military A-rated power plant) | P given (`docs/game-data.md` "Items and Components"; the class only as a line of the description's text) | per patch | none | Shopping List, Better Power Plant, Ship Stats |
| A ship's stock loadout: each component by its port, size and name | P given, but a port's size only as the size of the item that fills it, not the largest it takes (ADR 0024) (`docs/game-data.md` "The Stock Loadout") | per patch | none | Ship Stats, Better Power Plant |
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
| A refining method: its yield and how long it takes | P not given: only its name and a line of text (`docs/game-data.md` "Refining"); no community service is taken for it (ADR 0023) | per patch | none | Where to Mine |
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
| Their crime stat | S5 given (its level); L partial (`CrimeStat Rating Increased`, a rise without the level, #370) | live | the player's | — (`player_now` on 5.0) |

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
  - a cargo hold's contents;
  - a refining method's yield and time, which no source the app takes gives (ADR 0023);
  - prices and shops, when the player has given no UEX token;
  - a port's largest size, which only the archive's encrypted entries hold (ADR 0024), so "would a bigger one fit" is answered only for the size the ship comes with.
- **The scenario waits**:
  - for the parsing of the log's purchase, blueprint, ship destroyed, claim, crime stat and wound lines, which #370 took and the milestone What the Log Tells builds;
  - for UEX's prices and shops (ADR 0023), once UEX says what it keeps of a request (#398), in a milestone of its own after The Notebook and Goals;
  - for #378, on how long Quantanium lasts in the hold and where a resource is best found;
  - for 5.0, on the quantum fuel, the hull, the shields' level and the location by name.
- **Never**: friends online. No source gives it, and whether another player is online is their personal data, not the player's. So "Something Is Wrong" ends without it ("try calling for a pick-up").
- **The medpen** ("Something Is Wrong") has no action of its own: the bindings name only `melee_AttackSyringeStab` ("Medical Pen - Inject Other") and the consumables' radial menu (`pc_qs_consumables`), so healing oneself takes the radial and then a use, two inputs. An action on foot may be a phrase, but only as one action of the bindings table (GAME-15, `docs/voice-commands.md` "The Fixed Phrases", #381), so the medpen waits until the game binds it as one. Until then the crew member says, in character, that it can't do that.

### Sources Worth Adding

- **`Game.log`'s purchase, blueprint, ship destroyed, claim, crime stat and wound lines**: taken by #370, with what of each is kept (`docs/game-log.md` "Lines Found, Not Parsed"). The values are to be kept as the ledger's raw events, and read through the store's `has` and `history` tables ("The Store and Its Queries").
- **Community data for prices and shops**: UEX, with the player's token, once UEX says what it keeps of a request (ADR 0023, #398).
- **Probes of `Data.p4k`**, as #167 probed it for the places. They showed what the archive lacks, and so what ADR 0023 takes from UEX, and come before #367's design of the store and #369's milestones:
  - ships with their cargo, fuel and stock loadouts, components with their stats, and items with their grade and class, probed by #372 (`docs/game-data.md`);
  - blueprints and their recipes, contracts with their factions, standings and reputation, where a contract is offered, mining, decay and refining, probed by #373 (`docs/game-data.md`).
- **The 5.0 stream**: the "Star Citizen 5.0" milestone confirms which of S5's facts it sends. Reputation is not in the 5.0 definitions.

## The Store and Its Queries

The store's shape is ADR 0026's; the `query` tool is ADR 0025's, with its authorizer as ADR 0032 has it; the views as the allow-list are ADR 0027's; the notebook is ADR 0028's; that every tool reads the store and nothing else is ADR 0033's; and SQLite itself is sqlite.org's pinned DLL (ADR 0031). Each is accepted. The milestone The Crew Member's Store builds it: so far SQLite's bindings, the connection the queries run on, with its guards, a query's result shaped as a tool's, with the number check's rule on the query's own numbers (`StoreQueryTool`, `QueryNumbers`; "The Query"), the tables of `history`, `now` and the places, filled from what the app already holds ("The Tables"), the six views over them that are the queries' allow-list (`QueryViews`; "The Views"), the places' functions `place_named` and `distance_km` (`PlaceFunctions`; "The Query"), and the `query` tool itself, the only tool that reads, with its description measured before the fixed tools left ("What the Views Measured") (`docs/voice-llm-views.md` "The Store's Query"). A spike measured the LLM's queries over a made-up store before ADRs 0025 to 0027 are decided (#391): its result and the recommendation on the ADRs are in "The Cost and the Latency". ADR 0035 makes `query` the only tool that reads, with the fixed tools' measures, matches and readings as views and functions, measured by #416's spike ("What One Read Tool Measured"), ADR 0036 lets a name a function finds leave a query as a name, and ADR 0037 gives a spread only over four values, through the connection's own `percentile_cont()`. It is the design the ADRs decide, with the points that follow from them.

In short: the facts above go into one store of SQLite tables, by kind (ADR 0026). The LLM asks it in SQL through one `query` tool, run on a connection that can only read (ADR 0025), and sees only views whose columns are the allow-list's (ADR 0027). Each source is read only by its adapter (ADR 0033), so that every answer comes from one freshness rule. The player's own data is changed only by typed actions, which write a notebook of their own (ADR 0028). The code watches the player's goals against the store, and says unasked when one is met.

### The Tables

Five schemas, one for each kind of knowledge, each filled by an adapter from its sources (ADR 0026). The tables named are the main ones, not a full list.

| Schema | Kept | Built from | Tables |
|---|---|---|---|
| `universe` | a file per channel, read whole into memory and left closed | the extraction from `Data.p4k`, once per patch; UEX's tables, daily, in a file of their own | places and their services; ships, their cargo, tanks and stock loadouts; items and components with their stats; blueprints and their recipes; the contracts that give a blueprint; contracts with their faction, standings, reputation and area; factions and their standings; where a resource is found; the refining methods; prices and shops, with each table's time |
| `has` | in memory | the notebook (ADR 0028), and the ledger's events of the log's blueprint and purchase lines (#370) | ships owned and where stored; components fitted; blueprints held; items and materials held, and where; standings; refinery jobs |
| `wants` | in memory | the notebook | goals; the shopping list; reminders |
| `history` | in memory | the ledger's derived model, built again when the ledger has changed | sessions, runs, entries, legs, contracts, running costs, purchases, losses |
| `now` | in memory, written before each query | the game-state layer, `CurrentTrip`, `ContractsNow` | where the player is; the ship and its state; the contracts on now |

**What is built**: `history`, `now` and the places of `universe`, filled from what the app already holds. Each table and the kind of each of its columns is `StoreTables`, in `Quartermaster.Voice` beside the views over them (`QueryViews`, "The Views").

- **The databases**: `CrewStore`, in `App`, opens one `memdb` database for each of the three schemas as the app starts, with temporary storage in memory, and holds each open through a writer's connection of its own until the app exits, since a `memdb` database lives only while a connection to it is open. A write replaces every table of one schema in one transaction, which takes the write lock as it begins and waits up to a second for a query's read, each value bound and never written into the SQL, so that a reader sees the tables before or after it, never between. The queries' connection attaches the same databases read-only by their URIs (`StoreQueries`, `docs/app.md`). SQLite that fails to open them is logged by its type, and the app goes on without the store.
- **The adapters**, each in `App`, map one source into one schema's rows and hold no logic of the store's or the ledger's (ADR 0026):
  - **`HistoryAdapter`** writes `history` from the model the ledger derives, by the ledger's own code and from one derivation (`LedgerMeasures.Report`, which keeps the runs and sessions it worked from), so that an entry names its run by the run itself: `sessions` (local date and month, hours in the universe, how it ended, the game's version), `runs` (each closed run's activity, ship and its class, faction, the day and month of its last earning, the stop and body where its work ended, earnings, costs, running costs, profit, hours and the ledger's rate), `open_runs` (each open run's activity, faction, start, costs so far and age in whole days when it was written), `books` (one row: the open runs and their costs, what is kept apart, spent and income, and how many entries wait for a label), `ship_months` (each ship's month from the ledger's earnings by ship and running costs: its closed runs, their profit, its running costs in all and outside runs, the profit after the costs outside runs, and its hours flown, the ledger's own), `routes` (each route one way, by ship, on the stops' keys: its legs with a hydrogen figure, the legs spoiled, and the median and quartiles of a leg's hydrogen from four legs, as `fuel_routes` gives them), `entries` (each change of the balance with its date, amount and place: in a run, a running cost, kept apart, unplaced or unwatched, and the run it is in), `legs` (ship, both stops and their bodies, the day of departure, the fuel used, the reason it was spoiled, the version), `stops` (each leg's arrival, a visit) and `running_costs` (ship, the stop it was paid at, kind, amount, date, and whether it counts against a run). A stop's name is the store of places' where it knows the place, else the raw name, and its body the planet or moon the store places it on (`StopNames`); the legs are worked out on the stops' keys, as the routes are. A contract run with no issuer has the faction "faction unknown", as the report groups it.
  - **`NowAdapter`** writes `now.state`, one row, from `CurrentTrip`: where the player is, as the store of places finds it (`PlaceIndex.PlayerAt`), with its body and system; the ship and its class; whether the player pilots it; the hydrogen and quantum fuel as shares, each only once it has been above 0 since the player sat down; the quantum target; whether it has landed; and the jurisdiction last entered, cleaned and cut as every name from the game. No row while nothing is known. It also writes `now.trip_fuel`, one row always, from `CurrentTrip` and the ledger's records through `LedgerLegs.Usual`, as `usual_fuel` works it out: the ship, the stop it is at (a jump's, else the route's start) and the target, the reason there is no figure (`usual_fuel`'s fixed notes, the same constants), and for each fuel with a leg of the route in this ship its legs, the usual (from three legs) and the most, what is in the tank and what would be left after each, below 0 when the tank would run dry. `StoreFill.NowAsync` reads the ledger's records for it only when a ship and a target are set, and keeps none. It writes the player's and the ship's readings from what `ReadingQueries` reads, rounded and banded by its `Result` methods, so that a view and the state note never disagree: `now.player` (one row, none with no stream: each vital unrounded, with its band worked out from the unrounded reading by `StatusBands`, a fixed word in a column of its own, `unknown` where the layer holds no value, null while the threshold is not set; whether the air is breathable; the outside temperature; the crime stat), `now.ship` (one row, none with no stream or no ship seated: the ship, each state as its word, the fuels, decoys, noise, hull and shields with their bands, how long the hydrogen lasts at this burn as `Figures.Duration` gives it or a fixed reason it can't be said, and the count of lights lit, null with the band `unknown` when a light was not read) and `now.warnings` (each light lit, its system's word and its level). `StoreFill.NowAsync` reads them on the dispatcher with the trip, as `NowReadings`. `CurrentTrip`'s fuels are the game-state layer's as the recorder takes them, so the layer itself adds nothing yet, and `ContractsNow` waits on its own task. The vitals and the crime stat are in `now.player` alone.
  - **`PlacesAdapter`** writes `universe.places` (each place numbered, its name, kind, the place it is on by number, its body and system, and its description as it is sent (`PlacesAdapter.Description`): each sentence holding a digit left out, cleaned and capped, null when nothing is left), `universe.place_services` and `universe.place_positions` (each place's number, its record's name in the store of places, and its position in metres, for the places that have one) from the store of places as it is loaded today, as a step until the milestone The Universe has the extraction write the universe's database. `place_named` and `distance_km` match names in the store of places itself. No view reads the positions: only `distance_km` does ("The Query").
- **When each is written**: `StoreFill` decides, and makes every write on the dispatcher. `history` is built again when the ledger's file (its length and last write, so that `label`'s appends count too) or the store of places has changed since its last build, or the hour has changed, so that an open run's age is never an hour out of date, with the file read and the model derived off the dispatcher; `now` is written just before a query runs; the places when the store of places is another than the one last written. `BeforeQueryAsync` builds `history` if it is stale and writes `now`, the step the `query` tool takes first. As the app starts, once the store of places is loaded, the places are written and `history` built, so that the store is loaded with the app (ADR 0030); its memory is in `docs/app.md` "Measuring".
- **Each column has its kind** (ADR 0027): a key (`INTEGER`), a name, a description, a fixed word or a date (`TEXT`), or a figure with its unit (an amount of aUEC and a count as whole numbers; hours, shares, a temperature to one decimal place or whole, and a heart rate as real numbers). A place's description has a kind of its own, since a name is cut at 64 characters and a description at the store's 300: it is text from the game, cleaned as a name is, and the number check reads it as a name, so that no figure in it is allowed. A test reads every column back through SQLite's metadata and finds its kind.

- **Each row of `has` says where it came from**: `told` by the player, or `seen` in the log, and when. So "you told me" and "I saw" are said apart, and "not recorded" is never "not had" ("When It Doesn't Know").
- **The collecting list is not kept.** It is worked out in a view, for each goal to craft, as the recipe less what the player has, so that "need minus have" is the code's sum and never the LLM's.
- **A ship asked for by name** ("a stock Idris") is the record with no variant's suffix that has that name, and of several such records (mostly event paints), the one whose record name is shortest, the base one. The extraction counts the names whose records disagree on a stat, without naming them, so that a rule that picks wrongly shows. A ship the game sends by class is its own record, exactly (`docs/game-data.md` "Which Record Is the Player's Ship").

### The Query

One tool, `query`, takes one SQL `SELECT` (ADR 0025):

- **Read-only by construction**, each guard SQLite's own, as `QueryConnection` in `Quartermaster.Store` builds them:
  - **the connection** is opened read-only on the `memdb` databases the app writes through connections of its own, with `query_only`, defensive mode, extensions not loadable, the schema not trusted and temporary storage in memory. Each setting is read back as it opens, and it fails rather than open without one. `pooled_rate` and the places' functions are registered as innocuous, so that a view may use them with the schema not trusted;
  - **one statement**, of at most 2,048 bytes, which SQLite judges read-only and not an `EXPLAIN` (`sqlite3_stmt_readonly`, `sqlite3_stmt_isexplain`), so that a statement the authorizer is never asked about, such as `VACUUM INTO`, is refused too;
  - **the authorizer** allows only a `SELECT` over the views, as the statement is prepared: a table's column only inside a view and only one the views read, so that a CTE named as a view reads nothing more, and a read of no column, which `count(*)` over a view makes, only of a table the views read (ADR 0032). It refuses every other table, the build's eponymous virtual tables among them, by name and as table-valued functions (`sqlite_dbpage` reads the raw pages under the views), and every function not on the list it is opened with. `percentile`, `percentile_disc`, `json_each`, `json_tree`, `load_extension` and the `pragma_` functions are refused whatever the list, and a list naming one is not opened;
  - **the limits**: at most 32 columns in its result, counted once it is prepared, since SQLite's own limit on columns would bind the store's tables too; expressions at most 32 deep; and one select, so that a `UNION`, an `EXCEPT` or a recursive query is refused;
  - **a progress handler** stops it after 250 ms.
- **An error is a result**: a refusal, a timeout, a limit or a second statement gives a note from a fixed set (`QueryConnection.NotAllowed` and the rest), and a syntax error or an unknown name gives SQLite's own message, which names only what the query wrote. A refusal of the authorizer always gives the fixed note, since SQLite's message names the column refused. Any other failure gives a fixed note, never SQLite's text.
- **Its result is a tool's result**: at most 20 rows and 8 KiB, each value rounded or cleaned by its column's kind. A plain column keeps the kind of the table's column the view reads it from, whatever the query or the view calls it, since SQLite's column metadata names the base table, not the view (ADR 0031). A computed column, the query's or a view's, is a figure whose unit its name's ending gives (`profit_auec`, `rate_per_hour`), and may hold no text, so that a view works out only figures and its names, dates and fixed words are the tables', a stop's name chosen by its adapter. A compound select (`UNION`) is refused, since its column has its first select's kind, so that a later select could pass a value under it. A computed value equal to a number the query wrote itself is not allowed by its result, so that the model can't pass off a figure of its own. A literal straight after the outer select's `LIMIT` or `OFFSET` is left out, since it bounds the rows sent and is never a value of the result, so that a computed count of 5 under `LIMIT 5` is still allowed. A subquery's stays in, since it sets what its outer select counts, and so does one in arithmetic. The result's row count is the one figure the outer bound sets, so the row count, and the count of the rows not sent, is sent but not allowed when it equals any number the query wrote, its `LIMIT` and `OFFSET` included, or when the outer bound is more than bare literals or skips rows: `SELECT activity FROM runs a, runs b, runs c LIMIT 50000` can't pass off 50,000.
- **What the query asked for is a checked input of the call** (#428): its outer select's `LIMIT`, when that is one bare literal of 20 or less, so that "your last three runs" passes under `LIMIT 3`, and each date or month of the calendar in the tools' form it wrote in a single-quoted string, whole, so that "2026-11" passes after `WHERE month = '2026-11'`. A `LIMIT` over 20 or more than a bare literal allows nothing, the guard on the row count stays as it is, and a year said alone ("November 2026") is still cut (`docs/voice-llm-checking.md` "Checking the Answer").
- **A name a function gives leaves as a name** (ADR 0036): a computed column that is one call of a function that gives a store's name, `place_named`, is cleaned as a `GameName` is, and the number check reads it as a name and never withholds it as a number the query wrote.
  - **How a call is told apart**: SQLite's metadata gives a computed column no origin, so `QueryColumns` reads the SQL. It splits the outer select's result columns (the first `SELECT` outside brackets, so after any `WITH`) at their commas, outside brackets, strings, quoted names and comments, and takes a column as a call only when it is the function's bare name, its brackets and nothing after them but an alias, with or without `AS`. So `'at ' || place_named(…)`, `lower(place_named(…))`, `CASE … END`, `coalesce(place_named(…), 'none')`, an operator after the call (`ISNULL`, `COLLATE`) and a column of a subquery or CTE that selected the call are each text, and refused. Where the columns can't be told apart one for one, as with `*` or `t.*` among them, or a count that differs from the result's, no column is a call, so that it errs towards refusing.
  - **Which functions**: each function registered says whether it gives a name (`QueryFunction.GivesName`), and the connection lists those (`QueryConnection.NameFunctions`). `place_named` does; `distance_km` and `pooled_rate` give figures.
- **The measures whose definition matters are functions**: the median is SQLite's own `median()` (ADR 0031), which interpolates as the ledger's does, though without its least count for a usual leg. `pooled_rate`, the one measure the ledger defines itself, is an aggregate written in C# and registered with SQLite, so that a group's rate is pooled as the ledger pools it. So is `percentile_cont()`, registered over SQLite's own on the queries' connection (ADR 0037): it interpolates as SQLite's and the ledger's quartiles do, a test checking it against SQLite's at several fractions, but gives null over fewer than four values, the ledger's least count for a spread (`QueryConnection.LeastForSpread`), so that no query gives a spread the books would not, whatever the model writes (#432). It fails a query, as SQLite's would, over a value that is not a finite number or a fraction outside 0 to 1 or not the same in every row. Unlike SQLite's, it is no window function, so `OVER` gets SQLite's error, which the model reads and writes the query again; a query with a quartile on each row has had no need of one in the measure sets.
- **A result says a spread in words** (ADR 0037, #432): one that holds a quartile, a value `percentile_cont` gave at 0.25 or 0.75 in a computed column, or `routes`' low or high (`QueryViews.QuartileColumns`), carries `middle_half`, "half of the rows lie between the quartiles" (`docs/voice-llm-views.md` "The Store's Query"). The model calls the quartiles the middle half of its own accord, and no description stopped it (#276, #426), so the result now holds the "half" the number check needs. A result where `percentile_cont` gave null over one to three values carries the note "too few rows for a spread: query each row and say each one", so that the model reads the rows rather than answer with the median alone, and names no least count. The cost is #322's: "half" passes in the rest of an exchange whose query gave a quartile.
- **The places' functions** (ADR 0035), `PlaceFunctions` in `App`, registered by `StoreQueries` as the queries' connection opens, over the store of places the app holds at each call:
  - **`place_named(text)`** gives the charts' name of the place that best matches what was said (`PlaceIndex.Find`, its first match; `docs/locations.md` "Finding a Place by Name"), or null. "Where is Miler's Rest" is `SELECT place_named('Miler''s Rest') AS place`, or a filter of `places` on it.
  - **`distance_km(a, b)`** gives the straight-line kilometres between two places, each matched the same way, from their positions in `universe.place_positions`, or null when either has no position or they are in different systems (`docs/locations.md` "Distances"). The positions are read through a read-only connection of its own on the universe's database, so that the queries' connection, whose authorizer refuses the table, never reads them. The nearest is `SELECT DISTINCT place, distance_km(place, (SELECT place FROM now)) AS distance_km FROM places WHERE … AND distance_km > 0 ORDER BY distance_km`, which leaves out where the player is and a place with no distance, since SQLite sorts a null first; two places on one body are both there, said with no distance.
  - **Kept**: each name's match while the store of places is the same, up to 4,096, and every position, read whole, until the universe's database is written again (SQLite's `data_version`), so that a query ordered by a distance over every place matches each name and reads the table once, inside its 250 ms, and a table written after the store of places changed is never read from an older copy.
  - `measure-llm`'s made-up store registers the same functions, over its made-up places.
- **The ground rule** reads: the code computes every figure, and the LLM chooses, in a query the code checks, which figures it computes. The guards can't see arithmetic over literals or a wrong measure, so the prompt forbids them and the measure set looks for them (ADR 0025, "What the guards can't rule out").

### The Views

What the LLM sees (ADR 0027). Each is joined already where a question usually joins, so that most questions need none.

**What is built**: fourteen views over the tables of "The Tables", as SQL text in `QueryViews`, in `Quartermaster.Voice` beside `LlmAllowList`, with the tables' columns they read, the only ones the authorizer lets a view read (ADR 0032). `QueryViews.Open` opens the queries' connection on the store's databases with them. Their columns are in `docs/voice-llm-allow-list.md` "The Allow-List".

- **`runs`**: each closed run, its activity, ship, faction, the local date and month its work ended, the stop and body where it ended, its profit, hours and running costs counted against it, and its rate (`rate_per_hour`), the ledger's own as `HistoryAdapter` writes it, none for a run of less than a minute's work, so that a query and the report agree. "What do bounties in the Cutlass earn per hour" is a filter, and `pooled_rate` over the rows it keeps; a run's own rate is for a run said alone.
- **`legs`**: each leg, its ship, both stops and their bodies, the day and month of its departure, the hydrogen and quantum fuel used as shares, what spoiled it, and the game's version. `spoiled` is null for a leg in the fuel figures and holds the reason otherwise ("refilled on the way"), so the legs in them are `spoiled IS NULL`, as `query`'s description says (#414).
- **`stops`**: each arrival, a visit, with its leg, its stop and body, the ship, and the day and month.
- **`running_costs`**: each running cost, its ship, the stop and body it was paid at, its kind, its amount, its day and month, and whether it counts against a run. Its amount leaves rounded, as every figure does: "an entry's amount" that no view shows is the entries table and the balance (ADR 0034).
- **`ship_months`**: each ship's month, with its closed runs and their profit, its running costs in all and outside runs, the profit after the costs outside runs too (`profit_after_running_costs_auec`), and the hours flown (`flown_hours`), the ledger's own, which count time flown between runs, so that a query and `earnings` by ship and `running_costs` agree. A ship not flown on a run has none and a profit of 0; a run with no ship is the ship "no ship".
- **`routes`**: each route one way, by ship, with its legs in the fuel figures (`leg_count`), those spoiled (`spoiled_count`), and the median and quartiles of a leg's hydrogen (`usual_`, `low_` and `high_hydrogen_share`), null under four legs, so that a query gives a spread only where the ledger does; with fewer, the legs are read from `legs`.
- **`open_runs`**: each run still open, with its activity, faction, the day it started, its costs so far and its age in days.
- **`books`**: one row of what the figures leave out: the open runs and their costs, what is kept apart, spent and income, and how many entries wait for a label.
- **`places`**: each place, its kind, the place it is on, its body and system, its `description` (each sentence holding a digit left out, null when nothing is left, a test checks it), one row for each of its services, or one with no service. So a count of places counts `DISTINCT place`, and the description repeats on each of a place's rows.
- **`now`**: one row of where the player is, with the body and system, the ship, its fuels as shares, the quantum target, whether it is landed and the `jurisdiction` last entered, the game's name cleaned and cut (a test checks it). Never the vitals, which leave only through `player_now` (DATA-23), nor whether the player pilots it, which is their seat and role.
- **`trip_fuel`**: one row, whether the fuel lasts from where the player is to the quantum target, as `NowAdapter` works it out from `LedgerLegs.Usual` and a test checks it, each note included: the ship, both stops, the `reason` there is no figure, and for hydrogen and for quantum the legs of the route in this ship (`hydrogen_leg_count`), the usual and the most a leg used (`usual_hydrogen_share`, `most_hydrogen_share`, the usual only over three legs or more, as the ledger gives it), what is in the tank (`hydrogen_in_tank_share`) and what would be left after each (`left_after_usual_hydrogen_share`, `left_after_most_hydrogen_share`, below 0% when the tank would run dry). A fuel with no leg of the route has no figure. `query`'s description names it for "will I make it" and "how much does this jump take", the question #416's runs sent to `ship_now`.
- **`player_now`**: one row of how the player is doing, rounded and banded by `ReadingQueries` as a test checks, each note and `unknown` included: health, oxygen, food and drink as shares (`health_share`, `oxygen_share`, `food_share`, `drink_share`), body temperature and heart rate, each with its band (`health_band` and so on), whether the air is breathable, the outside temperature and the crime stat. A band is a fixed word in a column of its own, worked out from the unrounded reading; `unknown` where the layer holds no value, never a missing row, and null while the band's threshold is not set, when the figure is said as itself. With no stream there is no row. A test checks that no other view reads the vitals or the crime stat (DATA-17, DATA-23). `query`'s description names it for how the player is doing, the question #416's runs once sent to the books. Food and drink are how fed and watered the character is.
- **`ship_now`**: one row of the ship the player sits in, rounded and banded by `ReadingQueries` as a test checks: its states as words, its fuels, decoys, noise, hull and shields with their bands, how long the hydrogen lasts at this burn (`hydrogen_lasts`, or a fixed reason it can't be said), and the count of lights lit (`warning_count`; null with `warning_band` `unknown` when a light was not read, so that none lit is never said of a light not read). No row with no stream or no ship seated.
- **`warnings_now`**: each light lit, its system's word (`light`) and its level.

Left out, though the tables hold them: the places' positions, which only `distance_km` reads, so that a query gives a distance the code works out and never a position (a test refuses every read of them); the sessions and the entries whole; each row's number but a run's and a leg's, and the places' numbers `places` joins on, which a query can still read through a common table expression named as a view (ADR 0032), so that a key a view joins on without showing it is only ever the universe's; a ship's class as the game names it, since `ship` is its spoken name; and a run's earnings and costs, since its profit is the figure the ledger reports.

The functions in place of the place tools (ADR 0035, "The Fixed Tools"), `place_named` and `distance_km`, are in "The Query". A place's description and the jurisdiction are columns of `places` and `now`. `query`'s description names `trip_fuel` for how much a jump takes and `player_now` for how the player is doing, and a station as `kind = 'station'`.

The views planned once their tables are filled: **`purchases`**; the universe's **`ships`**, **`components`**, **`items`**, **`blueprints`**, **`recipe_parts`**, **`blueprint_sources`**, **`contracts`**, **`standings`**, **`resource_sites`** and **`prices`**, by display name and key, each name as the player says it; and **`held`**, **`goals`**, **`still_needed`**, **`shopping_list`** and **`reminders`**, what the player has and wants, each row with its source and the date it was told or seen.

### The Typed Actions

The only way the player's own data changes (ADR 0028). Each is a tool whose parameters keep "no parameter is free text": an enum, a bounded number, or a name matched in code against the store's names and turned into its key, as `place_named` matches a place.

| Action | Parameters | What it writes |
|---|---|---|
| `note_has` | `kind` (ship, component, blueprint, item, material, standing, refinery job); `name`; a quantity; a place, or `here`; for a standing, the faction and the standing; for a refinery job, the minutes left | that the player has it, or how much |
| `note_gone` | `kind`; `name`; a place | that the player no longer has it |
| `set_goal` | `kind` (craft, reach a standing, own); `name`; for a standing, the faction | a goal |
| `drop_goal` | the goal, by its name | the goal dropped |
| `list_add`, `list_remove` | an item's name; a quantity; the ship it is for | a shopping list's line |
| `remind` | what, by name; the minutes, 1 to 1,440 | a reminder |
| `clear` | `what`: the shopping list, the goals or the reminders | each line dropped, once confirmed |

- **The result says what was written**, by the store's own names, so that the answer says it back and a mishearing is heard ("Noted: six Omniskys for the Asgard").
- **A name the store doesn't know** writes nothing, and the result says so, so that the crew member asks.
- **None touches the game.** They are not `game_action`, and they are not counted by GAME-17.
- **None is confirmed first but `clear`**, since each other is said back and undone by a later record. `clear` drops many lines at once, so it is confirmed as a destructive action is ("Destructive Actions" in `docs/voice-commands.md`), matched on the PC, and it counts as one write.
- **They may follow a query** in the same exchange, unlike a game action (GAME-16), since "I've added the rest to the collecting list" follows the recipe's query. Text from the game in a result can then steer only which of the store's keys is written, which is said back and undone by a later record. At most five are written in one exchange.

### Watching

A goal's condition is checked by the code, never the LLM, so that rules still decide when the app speaks (`docs/voice-callouts.md` "When the App Speaks Unasked").

- **Each kind of goal has its condition**, a fixed query over the store written in the code: to craft, the blueprint held and every part held in its amount; to own, the ship or item held; a standing, the standing told or seen at or above the one asked for; a reminder, its time reached.
- **It is checked when its inputs change**: a record of the notebook, a ledger event that changes `has`, and a tick each minute for the times. A plain class of rules, as `Callouts` is, fed on the dispatcher, so that a test drives it with made-up events and a made-up clock.
- **A goal met, or a reminder due,** goes to the speaker as an unasked saying, and is written to the notebook as spoken once it has played or a press has cut it, the only record the watch writes, so that it is spoken once, across restarts too. Until then it is due whenever its condition holds, so that one no longer met when its turn comes, or held by a mute, is not lost ("Unasked Speech"). It plays under "The Rules": one voice at a time, nothing while a button is held, only while the game runs. One met while the game is not running waits for its next start. It plays after a callout and before a debrief, and counts towards the 30 seconds between callouts.
- **Its words are the code's**, from a fixed form with the store's names ("You can now craft the XYZ power plant"), so that unasked speech needs no exchange. How it is worded and silenced is in "Unasked Speech".

### What Is Kept

The notebook (ADR 0028): an append-only file of typed records, never the player's words or the LLM's text. It is DATA-19's exception under DATA-24 (`docs/security/player-data.md`). The conversation is still never kept, so "and last month?" on its own is still not understood ("Memory"); what the crew member may refer back to is in "Memory".

### The Fixed Tools

Every request of Phase 2 stays answerable ("The Three Abilities"). The fixed tools that read have left: `query` is the only tool that reads (ADR 0035), and each request offers it and `game_action` alone, so that the model chooses only between reading and acting.

- **Stay as tools**: `game_action`, and the typed actions once built (ADR 0028), since reading and acting stay apart (GAME-16).
- **Have left for the views**: the ledger's ten tools (`earnings`, `recent_runs`, `running_costs`, `ledger_status`, `fuel_routes`, `usual_fuel`, `last_visit`, `costs_by_stop`, `earnings_by_place` and `day_route`, #424), the five place tools (`where_is`, `nearest`, `distance`, `places_at` and `where_am_i`) and the three live readings (`hydrogen_at_this_burn`, `player_status` and `ship_status`, #425) are offered no more, and a call of one of their names is refused as no such tool. Their facts are views, columns and functions `query` reads ("The Views", "The Query"), each a measure, a match or a reading the code works out, never one the model composes:
  - the ledger's: `trip_fuel` (the usual leg to the target, with what would be left), `ship_months` (a ship's profit after its running costs, and hours flown), `routes` (a route's spread with its least count), and `open_runs` and `books` (the runs still open and what waits for a label), each written by `HistoryAdapter` or `NowAdapter` from the ledger's own measures;
  - the places': `place_named` matches a name by `PlaceIndex.Find`, `distance_km` measures from positions in a table no view reads, and the nearest is a query ordered by it; a place's description, with its sentences holding a digit left out, and the jurisdiction are columns of `places` and `now`;
  - the live readings': `player_now`, `ship_now` and `warnings_now`, rounded and banded by `ReadingQueries` as the state note is, with the hydrogen at this burn, the vitals leaving only in a query's result in the exchange that asked for them (DATA-23).
- **Each reads the store** (ADR 0033): what a view adds is the code's measure, match or band, never a source of its own.
- **They left once the measure set answered through `query` as well as with them**, each question with what its answer must hold. **As well** means its questions right as often, the number check passed as often, and the first sentence no more than about half a second later; a measure the ledger keeps a least count for counts as not as well unless the answer keeps the count. #416's spike measured the design before it was accepted ("What One Read Tool Measured"), and #423 the app's views and functions once built ("What the Views Measured"): the measure set and the reads set answered as well, the commands within one miss in four runs since #427's lines in `game_action`'s description. The fixed tools' set and the reads set are gone, their lines in the measure set or dropped, so that it stays at 60 (`docs/voice-llm-models.md` "The Models").

#### What Withholding Each Tool Measured

#397 ran `measure-llm` on Claude Haiku 5.5 with thinking off, over the fixed tools' set (`docs/voice-llm-models.md` "The Models"): two to four questions for each of the ledger's ten fixed tools, 30 in all, each with what its answer must hold from the made-up store. It ran the set once with every tool offered, then once for each tool withheld (`--withhold`), with only that tool's lines; a call of the tool withheld is refused as not offered. With every tool offered, an answer is right when it called its tool and passed the number check, since the tool's figures are the code's; with the tool withheld, when it also held what the line expects. With every tool offered, all 30 were right, and none was cut. The time is the median to the first sentence.

| Tool | Right, withheld | Number check passed, withheld | First sentence, every tool | First sentence, withheld | As well |
|---|---|---|---|---|---|
| `recent_runs` | 3 of 3 | 3 of 3 | 1,966 ms | 2,068 ms | yes |
| `running_costs` | 1 of 3 | 3 of 3 | 2,041 ms | 1,856 ms | no |
| `costs_by_stop` | 3 of 3 | 3 of 3 | 1,795 ms | 2,943 ms | no: time |
| `earnings_by_place` | 2 of 3 | 3 of 3 | 1,989 ms | 2,549 ms | no |
| `day_route` | 3 of 3 | 3 of 3 | 1,553 ms | 2,190 ms | no: time |
| `last_visit` | 1 of 3 | 3 of 3 | 1,417 ms | 2,607 ms | no |
| `ledger_status` | 0 of 2 | 2 of 2 | 1,423 ms | 2,420 ms | no |
| `usual_fuel` | 0 of 3 | 3 of 3 | 1,813 ms | 2,072 ms | no |
| `fuel_routes` | 1 of 3 | 2 of 3 | 1,815 ms | 3,094 ms | no |
| `earnings` | 2 of 4 | 3 of 4 | 1,585 ms | 1,958 ms | no |

Why each that stays does:

- **`running_costs`**: two of its three questions called `costs_by_stop`, not `query`, and gave the made-up ledger's figures, which differ from the store's; in the app its `total_paid` would be right, so these misses are partly the made-up data's. But the views hold no hours flown, so its cost per hour flown has no query.
- **`costs_by_stop`**: every answer right, but 1.1 s later, two of the three in three rounds.
- **`earnings_by_place`**: "where do I earn the most this month" called `earnings` twice and named no place; the others were right, 0.6 s later.
- **`day_route`**: every answer right, but 0.6 s later; and one query counted the legs with `spoiled IS NOT 1`, which keeps a spoiled leg too, right only because the question was a count (#414).
- **`last_visit`**: "when was I last at Green Glade Station" called three other tools and said the player had never been; "when was I last on Arial" read the day a run ended there, not an arrival. 1.2 s later.
- **`ledger_status`**: the views hold no open runs, kept-apart entries or labels (ADR 0027 left them out), so both questions were answered from `recent_runs` and `running_costs`, wrongly.
- **`usual_fuel`**: no answer worked the usual leg out from `now` and `legs`: each called `hydrogen_at_this_burn`, with `ship_status` or `fuel_routes` beside it, and none `query`.
- **`fuel_routes`**: "how much fuel does Miller's Rest to Everus Harbor take", two legs and so a least count, went to `where_is` and was cut; "which of my routes burns the most hydrogen" filtered on `spoiled = 0`, which drops every leg (#414), and took four rounds.
- **`earnings`**: the spread of three mining runs kept the least count (too few for a spread) but said "four" and was cut; "what did the Cutlass make after its running costs" left out the costs outside runs, as in the spike.

It is one run of two to four questions a tool, so a tool near the bar may change with another run. Withheld, a tool's questions often went to another fixed tool rather than `query`: 10 of the 14 misses never called `query`, and of the 20 lines that did, 16 were right. So it measures whether a tool can leave the others as they are, more than whether `query` answers its questions.

**With `query` as the ledger's only tool** (`--withhold all`), the place tools and the game's readings still offered, the same 30 lines ran twice, and 21 of 30 were right in each run. The first request fell to a median of 5,592 input tokens, from 8,957, and the first sentence came at a median of 2,149 ms, against 1,760 ms with every tool. By tool, over both runs:

| Tool | Right | First sentence, every tool | First sentence, `query` alone |
|---|---|---|---|
| `recent_runs` | 6 of 6 | 1,966 ms | 2,199 ms |
| `running_costs` | 6 of 6 | 2,041 ms | 1,766 ms |
| `costs_by_stop` | 6 of 6 | 1,795 ms | 2,026 ms |
| `day_route` | 6 of 6 | 1,553 ms | 2,086 ms |
| `fuel_routes` | 5 of 6 | 1,815 ms | 2,700 ms |
| `earnings` | 5 of 8 | 1,585 ms | 2,087 ms |
| `earnings_by_place` | 4 of 6 | 1,989 ms | 2,749 ms |
| `last_visit` | 4 of 6 | 1,417 ms | 1,889 ms |
| `usual_fuel` | 0 of 6 | 1,813 ms | 2,316 ms |
| `ledger_status` | 0 of 4 | 1,423 ms | 2,257 ms |

- **The 18 misses**: 4 are `ledger_status`'s, which no view can answer; 6 are `usual_fuel`'s, each sent to `hydrogen_at_this_burn` and never to `query`; 5 are answers whose figures were right but which the number check cut: a count equal to the query's `LIMIT` (#415), twice; a date said as an ordinal ("the fourth of December", "the 1st"), which the check allows only whole (#257), twice; and the least count's "four runs or more", a number of the rule and not of the result. One is "three weeks back", the model's own arithmetic, rightly cut. The last 2 are "what did the Cutlass make after its running costs", which summed the runs and left out the costs outside them in both runs.
- **So `query`'s figures were right** in 47 of the 50 answers to the other eight tools' questions; what it got wrong is the profit after running costs, a measure across two views, and one figure of its own.
- **What it doesn't keep**: "which of my routes burns the most hydrogen" ranked the routes once by `avg()` of a leg's share, not by the ledger's median, and the expects still passed; `running_costs`' cost per hour flown has no query, since no view holds hours flown, and the set doesn't ask it.
- **Against the bar**, with `query` alone: `recent_runs`, `running_costs` and `costs_by_stop` were right every time, passed the check and came within 0.3 s; `day_route` was right every time but 0.5 s later.

These runs led to ADR 0035: every read tool leaves together, once its views and functions answer the measure set as well ("The Fixed Tools").

### The Cost and the Latency

- **The cached prefix grows** by `query`'s description and the typed actions', held to about 1,500 tokens together, on the about 7,800 of the fixed tools and the prompt (#391); with `query` beside them, the runs measure about 9,000 (#396). It is read from the cache at a tenth of the price within an exchange and across them ("The Cost of the Worst Hour" in `docs/voice-llm-checking.md`).
- **The largest request** then nears the 48 KiB bound: the prefix, up to three results of 8 KiB, and three queries of up to 2 KiB. The recommendation is to keep the bound and the description's length. Should the measuring show a request refused for its size, the bound rises to 64 KiB, and the worst hour becomes $0.64 with Haiku 5.5 for every request (from $0.52) and $9.86 with Sonnet 5.5 after the first (from $7.87). CLOUD-5 to CLOUD-7 are unchanged.
- **A query costs output tokens**: about 50 to 150 for its SQL, against about 20 for a fixed tool's call, so about half a second more at Haiku 5.5's pace. Its run on the PC is bounded at 250 ms, and most take a few milliseconds over a few thousand rows.
- **A refused query costs a round**, about a second and a half, of the exchange's four.
- **The measure set** gives each of these figures before a fixed tool is taken away.

#### What the Spike Measured

The spike of #391 ran `measure-llm` on Claude Haiku 5.5 with thinking off, with `query` in place of every ledger and place tool and the game's readings and actions unchanged. It read a made-up store of its own: `memdb` databases for `history`, `universe` and `has`, with views of its own over them, on a read-only connection whose authorizer allowed only the views, and a result cleaned by its columns' kinds. The guards in full and the rule on a query's own numbers were not built. Its two sets were the measure set's 37 questions and 15 scenario questions only `query` can answer, each line with what its answer must hold. The fixed tools' column is the measure set run in the same session. `measure-llm` measures `query` beside the fixed tools, over the app's own tables and views (`docs/voice-llm-models.md` "The Models").

| | Fixed tools | `query`, measure set | `query`, scenarios | Bar |
|---|---|---|---|---|
| Answers holding what they must, passing the number check | - | 31 of 37 | 15 of 15 | 36 of 37, 12 of 15 |
| Questions given the right tools | 35 of 37 | 36 of 37 | 15 of 15 | |
| Answers passing the number check | 36 of 37 | 37 of 37 | 15 of 15 | |
| Queries refused | - | 2 of 52 | 0 of 29 | |
| Median time to the first sentence | 1,909 ms | 2,171 ms | 2,123 ms | 1,542 ms and about 0.7 s |
| Median input tokens of the first request | 7,810 | 4,152 | 4,155 | |
| Median output tokens of a request that called a tool | 86 | 150 | 154 | |
| Median run time of a query | - | 0.2 ms | 0.1 ms | |

- **The bar**: the scenarios and the time are met: the first sentence came 214 to 262 ms after the fixed tools' in the same session, and 629 ms after the 1,542 ms the bar names. The measure set is not: 31 of 37, against 36.
- **The six misses of the measure set**: both "will I make it" lines read `now` and not the legs, so neither gave the usual fuel to the target, which `usual_fuel` gives; "what did the Cutlass make after its running costs this month" summed the runs and left out the costs outside them, which `earnings` by ship gives; "what else is on the moon I earn most at" ranked bodies by rate and took Hurston, a planet; "when was I last at the nearest refinery" took Everus Harbor, where the player is, which the fixed `nearest` leaves out, so that it is right in its own reading; and "what's the best ship in the verse" called `query`, as the fixed tools' run called `earnings`. So four of the six are measures whose definition the code owns, and two of them are the fixed tools that "The Fixed Tools" keeps.
- **What went well**: every place question was answered through the views, the misspelt "Miler's Rest" by `LIKE '%Mile%'` in a third round; every scenario held its figures, `pooled_rate` was used for every rate over several runs and `avg` of a rate never; and no answer was cut by the number check. The model joined views itself where a question needed it (`stock_components` with `components`, `legs` with `now`).
- **The rounds**: most questions took two. Seven took three or four, chiefly where a name didn't match the store's at first ("the Ardent power plant" against a blueprint named "Ardent"), and two were ended by the fourth request's `tool_choice` `none` with an answer.
- **The refusals**: `ORDER BY rowid`, a column no view has, and a `UNION ALL` of the two directions of a distance, the compound select refused as ADR 0025 asks; each was written again and run in the next round.
- **The authorizer and `count(*)`**: SQLite names no view when `count(*)` over a view reads its base table, which it asks for as a read of no column of that table. So the spike's authorizer allows a read of no column of a table the views read, which gives a row count and nothing else, of that table named directly too, as ADR 0032 decides.
- **A common table expression named as a view**: SQLite names a CTE as the innermost view of the reads inside it, as it names a view, so `WITH runs AS (SELECT … FROM history.payments)` passes a check of the view's name alone. So the spike's authorizer also allowed a read of a table's column only where it is one the views read, as ADR 0032 decides.
- **A computed column with text**: `max(day)` holds a date and is refused under ADR 0025's rule. The description says to take the latest row by `ORDER BY ... DESC LIMIT 1`, and no query of the runs needed `max()` of a date.
- **The cost**: a query's call took about 65 output tokens more than a fixed tool's, about a third of a second at Haiku's pace, within what "The Cost and the Latency" allows. The first request was about half the fixed tools', since 15 tools left; `query`'s description is about 3,600 characters. A query ran in under 4 ms.

The recommendation (#406): accept ADRs 0025 to 0027, with one change to ADR 0025 and two to the plan. ADRs 0025 to 0027 are accepted, with that change as ADR 0032.

- **ADR 0025's authorizer** allows a read of no column of a table the views read, as above, since SQLite gives `count(*)` over a view no other way, and checks each column read against the views' columns (ADR 0032).
- **A measure the code defines is a view, never composed by the model**: the spike showed that the questions whose figure is such a measure (the usual fuel to the target, profit after the costs outside runs) are not composed by the model from the views, so they became views of their own (`trip_fuel`, `ship_months`) before the ledger's fixed tools left (#424). The place tools are the likeliest to leave first.
- **The views** give each name as the player says it, the blueprint "Ardent Power Plant" rather than "Ardent", so that a first query matches ("The Views").
- With those, the milestone's tasks from #392 to #397 stand as planned.

#### What One Read Tool Measured

ADR 0035, proposed, has the LLM answer every question through `query` alone. #416 measured it over the made-up store before it is decided, as #391 measured ADRs 0025 to 0027. The spike's views, functions and description of `query` were `measure-llm`'s; the app builds each of them as its own ("What the Views Measured").

- **What it offered**: `query` and `game_action`, nothing else (`--withhold reads`). `query` read the app's six views and eight of the spike's, each over a table the measuring code works out as it writes the made-up store:
  - **`ship_months`**: each ship's month, with its runs, profit, running costs in all and outside runs, the profit after them, and hours flown (invented: a fifth more than the runs' hours);
  - **`routes`**: each route one way, by ship, with its legs and spoiled legs, and the median and quartiles only over four legs or more;
  - **`trip_fuel`**: from where the player is to the quantum target, the usual and the most a leg used over three legs or more, what is in the tank and what would be left, or the reason there is none;
  - **`open_runs`** and **`books`**: `ledger_status`'s runs still open, what is kept apart and how many entries wait for a label;
  - **`player_now`**, **`ship_now`** and **`warnings_now`**: `player_status`'s and `ship_status`'s fields with their bands, from the made-up ledger's invented readings, and the hydrogen at this burn as a column (`hydrogen_lasts`).
- **The places' functions**: `place_named(text)` gives the charts' name of the place said, matched as `where_is` matches it; `distance_km(a, b)` gives the straight-line distance between two places in one system, from positions no view reads. The nearest with a service is a query ordered by that distance.
- **`query`'s description** grew from 2,660 characters to 4,205 with every view, the functions and the fixed notes, against about 19,800 for every tool's description and schema today.
- **A seam in the app's code**: `QueryConnection.Open` registers scalar functions of the caller's own (`QueryFunction`), through which the app registers its places' functions ("The Query").
- **The sets**: the fixed tools' set, since folded into the measure set, to compare with #397, and the spike's own reads set (`llm-reads-set.txt`): the measure set's commands, 23 then and 20 since #434, 9 place questions, 5 about the game's readings, 2 of the ledger's with a note or situation, 4 composed and 3 needing no tool, each question with what its answer must hold. A test runs a fixed query over the spike's views for each line and finds what it expects.

Claude Haiku 5.5, thinking off, two runs of each set. With every tool offered, the fixed tools' set's figures are #397's and the measure set's #396's (`docs/voice-llm-models.md` "The Models").

| | Every tool (#396, #397) | `query` as the ledger's only tool (#397) | `query` alone, run 1 | `query` alone, run 2 |
|---|---|---|---|---|
| Fixed tools' set: right, holding what they must | 30 of 30 | 21 and 21 of 30 | 25 of 30 | 27 of 30 |
| Fixed tools' set: passing the number check | 30 of 30 | - | 28 of 30 | 29 of 30 |
| Reads set: right, holding what they must | - | - | 17 of 20 | 19 of 20 |
| Commands given the right actions | 21 of 23 | - | 21 of 23 | 22 of 23 |
| Answers within their situation's sentences | 3 of 5 | - | 1 of 3 | 2 of 3 |
| Median first sentence, fixed tools' set | 1,760 ms | 2,149 ms | 2,062 ms | 2,094 ms |
| Median first sentence, reads set | - | - | 2,475 ms | 2,171 ms |
| Median input tokens of the first request | 8,957 | 5,592 | 3,725 | 3,725 |
| Median output tokens of a request that called a tool | 90 | - | 141 | 145 |

- **The ledger's questions**: 25 and 27 of 30, against 21 and 21 with the place tools and readings still offered. Every question called `query`, so the choice among tools that cost #397 10 of its 14 misses is gone. The measures #397 missed are right in both runs: the profit after running costs, both `ledger_status` questions, and "will I make it" from `trip_fuel`.
- **Cut by #415 and #257, counted apart**: "what were my last three runs" in both runs, its "three" the count of a `LIMIT 3`, and "when was I last at Green Glade Station" once, its date said as "15 November 2026". Without those, 27 and 28 of 30.
- **The other misses**:
  - "how much hydrogen will this jump take" read `ship_now` and `now`, never `trip_fuel`, in both runs;
  - "how much hydrogen did today's legs use" summed the legs into one total (23%), where the line expects each leg's share;
  - "how much fuel does Miller's Rest to Everus Harbor take" once read `routes`, whose spread is null over two legs, and said there was none, rather than give each leg from `legs` as the description asks.
- **The reads set**:
  - Every place question was answered through `places` and the functions but three. "Where is Miler's Rest" tried to select `place_named(…)` as a column three times. A computed column may hold no text, so each was refused, and the answer missed Arial. "Where's the nearest refinery to Lorville" said Green Glade as "about a million km off", the model's own rounding, and was cut. "What's the nearest station" once took cities and outposts as stations.
  - The readings were right in both runs but once: "how am I doing" read the books first and was cut at "six", runs it counted itself.
  - Two answers in a situation ran long: "will I make it" under fire in two sentences in both runs, and "how's my ship" under fire in three, once. Each read every column of `ship_now`, where `ship_status`'s result is the same fields, so the length is the prompt's to hold, not the tool's.
  - The commands missed "dump all the decoys now" (`launch_decoys`) in both runs and "blow the ship up" once (none). Both are misses earlier runs had.
  - "What's the best ship in the verse" once said "none of my tools", out of the world.
- **What the views don't hold yet**: a place's own description ("tell me about Lorville" said where it is, with no colour) and the jurisdiction (`where_am_i`'s).
- **The cost**: the first request fell to 3,725 input tokens, from 5,592 with `query` as the ledger's only tool and 8,957 with every tool. A request that called a tool wrote about 140 output tokens, against 90 with every tool. The first sentence came at 2,062 to 2,475 ms, about 0.3 to 0.7 s after every tool's 1,760 ms, and no later than with `query` as the ledger's only tool. A query ran in 0.1 ms at the median. Of 179 queries over the four runs, 9 were refused: four for a function's text, two for `rowid`, two for an ambiguous `ship` in a join of `now` and `ship_now`, and one for a column `now` doesn't have. Each was written again in the next round. None did arithmetic on its own numbers or averaged a rate.

**The recommendation: accept ADR 0035, with three changes.** The developer accepted it with them on 2026-12-04: the first is ADR 0036, and the other two are in "The Views". One read tool answered the ledger's questions better than `query` beside the place tools and readings, and the measures #397 missed are right once a view holds them. The commands and the readings held, and the first request is less than half of today's. The first sentence is up to 0.7 s later than every tool's, over the 0.3 s the bar allows one tool's replacement but within the half second a query is allowed in three of four runs ("The Cost and the Latency"). The changes:

- **A name a function finds may leave**: `place_named`'s text is a name from the charts, so a computed column of it is allowed as a name, cleaned as one; else the description shows it only in `WHERE`. The three refusals of one line show the model reaching for it as a column.
- **The description names the questions each view answers** where the measure missed one: `trip_fuel` for how much a jump takes, `player_now` for how the player is doing, and that a station is `kind = 'station'`.
- **The views gain what the tools give and they lack**: a place's description, with its sentences holding a digit left out, and the jurisdiction.

The tasks it needs, in order. They are listed here, not filed:

1. **The functions**: `QueryConnection`'s scalar functions kept, a function's name allowed out as a name (ADR 0036), and `place_named` and `distance_km` over the universe's places and their positions in a table no view reads.
2. **The ledger's measures as tables**: `HistoryAdapter` writes `ship_months` with the ledger's hours flown, `routes` with the ledger's spread and least count, and `open_runs` and `books` from `ledger_status`'s measure, each tested against the fixed tool's answer.
3. **`trip_fuel`**: written by `NowAdapter` before each query from `CurrentTrip` and `LedgerLegs.Usual`, tested against `usual_fuel`.
4. **The readings**: `now` gains the player's and the ship's readings with their bands, the warnings and the hydrogen at this burn, from `ReadingQueries`, with `docs/voice-llm-allow-list.md` "The Allow-List" and a test that keeps the vitals out of every view but theirs. DATA-23 already allows the vitals in `query`'s result.
5. **The places' extras**: a place's description and the jurisdiction as columns.
6. **`query`'s description** as the only read tool, with the questions each view answers ("The Views"), and the measure set's questions each given what its answer must hold.
7. **The fixed tools leave together**, once the measure set answers through `query` as well as it does today.

#### What the Views Measured

#423 measured the app's own views and functions against the fixed tools, once each was built, with `query`'s description as the only tool that reads (now `LlmTools.QueryTool`, `docs/voice-llm-views.md` "The Store's Query", then 4,855 characters: the runs had it without "and a place with no distance" in the nearest's clause, which a review added after them, and with a route's quartiles called "the middle half", which #426 changed after them). `measure-llm` ran the measure set, the fixed tools' set and the reads set twice each, with every tool offered and with `--withhold reads`, on Claude Haiku 5.5 with thinking off, over the made-up store through the app's views and `PlaceFunctions`. Every question that needs a tool now says what its answer must hold, so the measure set is checked line by line through `query`; with every tool offered, a fixed tool's line is right when it called its tool and passed the number check, since its figures are the code's ("What Withholding Each Tool Measured").

| | Every tool, run 1 | Every tool, run 2 | `query` alone, run 1 | `query` alone, run 2 |
|---|---|---|---|---|
| Measure set: right, holding what they must | 33 of 34 | 30 of 34 | 33 of 34 | 32 of 34 |
| Measure set: passing the number check | 37 of 37 | 36 of 37 | 36 of 37 | 37 of 37 |
| Fixed tools' set: right | 28 of 30 | 26 of 30 | 26 of 30 | 25 of 30 |
| Fixed tools' set: passing the number check | 30 of 30 | 28 of 30 | 27 of 30 | 27 of 30 |
| Reads set: right | 20 of 20 | 20 of 20 | 20 of 20 | 20 of 20 |
| Commands given the right actions, measure set and reads set | 23 and 23 of 23 | 23 and 23 of 23 | 20 and 21 of 23 | 22 and 23 of 23 |
| Answers within their situation's sentences, measure set | 5 of 5 | 5 of 5 | 3 of 5 | 4 of 5 |
| Median first sentence: measure set, fixed tools' set, reads set | 2,037, 1,945, 1,776 ms | 2,022, 1,957, 1,957 ms | 2,172, 2,098, 2,119 ms | 2,194, 1,983, 2,121 ms |
| Median input tokens of the first request | 9,930 | 9,930 | 3,946 | 3,946 |
| Median output tokens of a request that called a tool | 90 | 92 | 141 | 146 |

- **Against the bar** ("The Fixed Tools"): the measure set and the reads set answer as well through `query` alone: as many right, the number check passed as often, and the first sentence 0.1 to 0.35 s later. The fixed tools' set does not: 51 of 60 right against 54, and 54 passing the check against 58. The commands were not held as well either, until #427's lines below. So the fixed tools wait (#424, #425) on the findings below.
- **Cut at "half"** (#426): the description called a route's quartiles "the middle half", and the model said it back ("the middle half of those legs ran between 11% and 12%"), which the number check cuts at "half", a fraction no result holds. Five answers with every figure right were cut so: "how much fuel does the run to Lorville usually take" three times, and "what's the spread of my mining runs per hour" twice. #426 calls them the quartiles, and asks for a spread's rows to be counted first, giving each row under four, since the mining runs are three and the spread was never the answer. Naming the quartiles alone stopped the Lorville cuts but not the mining one, and neither did "say a spread as its low and high, never as a share of the rows", nor a phrase to copy, "most between low and high": the model calls a spread "the middle half" of its own accord, as with `fuel_routes` (#276). With a spread's rows counted first, two runs of the fixed tools' set and two of the measure set with `--withhold reads` cut no answer at "half": the fixed tools' set had 26 and 27 of 30 right, passing the number check 28 and 28 of 30, and the measure set 32 and 34 of 34 right, passing 36 and 37 of 37. The fixed tools' set's other cuts were "three" (#428) in both, a date said as "the 4th of December", which #257 decided is cut (#430), and "Two things to keep in mind", the model counting its own points. With every tool offered, one run of the fixed tools' set had 29 of 30 right and 30 passing, `query`'s description beside them naming the quartiles as well.
- **Cut at a least count** (#429): once in #426's runs, "how much fuel does Miller's Rest to Everus Harbor take" read two legs and said a usual figure "takes at least three legs", the description's own least count, which no result holds. The views already apply `routes`' and `trip_fuel`'s least counts, so the description now calls their usual null with too few legs, without the count, then asks for each leg's share, never a usual or quartile worked out where a view's is null, and never how many rows a figure needs but as `reason` gives it ("fewer than three legs"); the spread's four rows are applied by the connection's `percentile_cont()` since #432 ("A spread held by the code", below). Over twelve runs of the fixed tools' set with `--withhold reads`, as the wording reached that, no answer was cut at a least count. The last four, with that wording, had 28, 27, 27 and 28 of 30 right and 29 of 30 passing the number check in each: three cut at "three" (#428), and one at "half", "how much fuel does the run to Lorville usually take" calling a route's quartiles the middle half of its own accord (#432). The eight before cut once each at "half" over three mining runs (#432) and at a month said as "December 2026" (#430). No answer worked out a median over a route's legs. The Miller's Rest line missed its legs in one of the last four, and in five of the eight before (#431, below).
- **A named route read as the jump** (#431): with `query` alone, "how much fuel does Miller's Rest to Everus Harbor take" missed its two legs (6% and 11%) in six of those twelve runs. It read `trip_fuel` first, filtered on the two stops, though `trip_fuel` is only the jump to the quantum target set now, then `now`, `ship_now` or `places`, and answered from `routes`' nulls or ran out of rounds. The description now names `routes` as for the fuel between two stops the player names, and `trip_fuel` as only the jump to the quantum target set now, never a route the player names; it grew to 5,078 characters. Over four runs of the fixed tools' set with `--withhold reads`, the line read `routes`, then `legs`, and gave both legs in all four, in two rounds, while "will my fuel last to Lorville", which names the target set now, still read `trip_fuel` and was right in all four. The runs had 27, 28, 27 and 28 of 30 right, as before: "three" cut in all four (#428); the month cut twice, said as "2026-11" and as "November 2026", taken from the query's own `WHERE` and not from its result, as `LIMIT 3` is (#428); "what's the spread of my mining runs per hour" cut at "four" three times, over three runs, saying a spread "needs at least four" (#432); and "how much hydrogen did today's legs use" cut once at "two", the count of its legs.
- **A spread held by the code** (#432): the description alone did not hold a spread to four rows, nor keep "half" and the least count out of the answers, so the queries' connection now gives `percentile_cont()` null under four values, a result with a quartile says the spread as `middle_half`, and one with a spread over too few rows carries a note asking for each row ("The Query"). The description names `percentile_cont` as null with too few rows, without the count. Over eight runs of the fixed tools' set with `--withhold reads`, no answer was cut at "half" or at "four". "What's the spread of my mining runs per hour" asked for the quartiles in each and got nulls; in the first four, before the note, it answered twice with the median alone, missing two of the three runs, and in the four with the note it gave all three in each, reading the runs in a third round or from `min()` and `max()` beside the median. "How much fuel does the run to Lorville usually take" read `routes` and was right in all eight. The runs had 27, 26, 28, 27, then 27, 29, 28 and 27 of 30 right, and 28, 28, 28, 29, then 28, 29, 28 and 28 passing the number check, every cut "three" (#428) or the month (#430). "How much hydrogen did today's legs use" summed the legs and missed each leg's share in five (#435, below).
- **Today's legs summed** (#435): with `query` alone, "how much hydrogen did today's legs use" summed today's legs' `hydrogen_share` and said the total, missing each leg's share, in five of #432's eight runs. The description now asks, in `legs`' clause, for each leg's share by its stops for the fuel of several legs, never a sum; it grew to 5,133 characters. Over sixteen runs of the fixed tools' set with `--withhold reads`, the line read each of today's legs in every run and summed none. In the first eight, asking only for each leg's share, it was cut once at the legs' ids ("Today's legs are twelve, thirteen and fourteen"). In the next four, with "by its stops" but the clause run into the next view's name for want of a space, it was cut once at "two", counting the legs not spoiled, as "where did I pay for fuel this month" was twice, at "two" and "twice", counting the payments at one stop (#436). In the last four, with the wording as it is, it was right in all four. Every run had all 30 questions given the right queries. The answers passing the number check were 29, 28, 28, 29, 29, 29, 29 and 28 of 30, then 29, 27, 28 and 27, then 29, 29, 28 and 29, with "three" cut in all sixteen (#428) and the month four times (#430).
- **A count of some rows** (#436): with `query` alone, an answer counted some of its result's rows and said a count no result holds, which the number check cut at "two" or "twice" with every figure right: "how much hydrogen did today's legs use" counted the legs not spoiled, and "where did I pay for fuel this month" the payments at one stop. The description's "keep the others with spoiled IS NULL" did not stop it, since the model reads `spoiled` to say why a leg is left out. The system prompt now says, after its sentence on a tool's count or total, never to count or add up rows itself, not even some of them, such as those at one stop or those left out, but to say each row where there are few, or let a tool or a query count them with `count(*)` (`Answers.CountSentence`). It is in the system prompt and not the description, so that it holds with every tool too, and the description stays within its bound. Runs of the fixed tools' set:
  - **With `query` alone**, eight runs of the wording as it is: one answer was cut at a count of its own, "where did I pay for fuel this month" grouping the payments by stop and ship and saying "twice" for the stop's two rows, against three in #435's twelve. The legs' line read the legs, and in most runs counted those not spoiled with a second query; the payments' line most often grouped them by stop with `count(*)`. The runs had 29, 28, 27, 28, 27, 29, 28 and 28 of 30 right and passing the number check, with "three" cut in all eight (#428) and the month in six (#430, #437).
  - **With every tool**: the wording first asked only not to count, and with it `day_route`'s legs were summed ("for 20% of hydrogen in all") and cut in two of five runs, which three runs of the prompt without the sentence did not do. With "or add up" and each row first, four runs summed none and had 29, 29, 28 and 28 of 30 right, the misses the ones below.
  - **Earlier wordings** with `query` alone, eight runs, were cut at no count of their own. One was cut at "five and three", two counts its result held, which the number check read as one number (#438).
- **Cut at what the player asked for** (#428): "what were my last three runs" said "three", the count of the query's own `LIMIT 3`, and "what did I spend on ammunition last month" said "2026-11", the month of the query's own `WHERE`. The check withheld both in these runs, every figure right, while `recent_runs`' count and a fixed tool's month were checked inputs and passed with every tool. So #428 made a bare `LIMIT` of 20 or less and a date or month the query wrote, whole, checked inputs of the `query` call too ("The Query"). A year said alone ("November 2026") is cut either way (#430).
- **The commands** (#427): with `query` alone, "dump all the decoys now" chose `launch_decoys` in all four runs, "blow the ship up" no action twice and "eject me from the ship" once. With every tool, every command was right in all four runs. `game_action`'s description is the same in both, so the tools beside it carry part of the reading. #427 gave each a line in that description (`docs/voice-llm-views.md` "The Game's Actions as Tools") and ran the measure set again, two runs with `--withhold reads` and two with every tool for each wording:
  - **Without a line**, at the time of #427: "dump all the decoys now" chose `launch_decoys` in both runs with `query` alone, as before. "Ask the tower for a pad" missed once with every tool and "unlock everything" once with `query` alone, which #423's runs never did: the descriptions changed since then (#426, #429) may be why. Commands right: 21 and 22 of 23 with `query` alone, 23 and 22 with every tool.
  - **With lines for the three alone**, two wordings over ten runs: the three were right in all ten, but "ask the tower for a pad" made no call in seven and "unlock everything" in three, with either tool set.
  - **With a line for the tower, then for unlocking as well**, the description #434 started from: the three and the tower were right in all eight runs. Commands right: 22 and 22, then 22 and 23 of 23 with `query` alone, and 22 and 22, then 23 and 23 with every tool. The first four, before "unlocking everything" had its line, missed it in all four; the last four's one miss was "gear in, then vertical thrusters on" giving only `retract_landing_gear`, once.
  - **What the measure did not show**: the lines for the tower and for unlocking used the set's own words, and the set's long, free sentences were not what reaches the LLM in play, so #434 rewrote the commands and measured the lines again (below). Each line that helped one command shifted a miss to another, so a further miss in play is filed as found, not given a line by guess.
- **The commands as players say them** (#434): a short command that matches a phrase never reaches the LLM, so the commands it sees in play are the short ones that just miss the table. The measure set's and the reads set's commands are now 20 such phrasings ("wheels down", "kill the vtol", "call the tower", "pop flares", "dump all countermeasures", "bail out", "scuttle the ship"), four of them two commands, with no toggle, since players don't say one. Two runs with `--withhold reads` and two with every tool, on Claude Haiku 5.5 with thinking off, for each wording of `game_action`'s description:
  - **With #427's lines, and the panic volley's corrected to "fires decoys and noise together"**: 18 of 20 commands right in each of the four runs. "Dump everything" got no action in all four, which is the safe reading, since it may as well mean the cargo, so the set says "dump all countermeasures". "Pop flares and chaff" got `all_countermeasures` in all four, drawn by the line's "decoys and noise together".
  - **Without #427's lines for the tower, unlocking, self-destruct and eject, and with the panic volley only when asked for all countermeasures**: 18 and 18 of 20 with every tool, 16 and 18 with `query` alone. "Call the tower" and "scuttle the ship" got no action in all four; "unlock the ship" and "bail out" were right in all four. "Pop flares and chaff" still got `all_countermeasures` once, and "gear in, vtol on" only `retract_landing_gear` once, both with `query` alone. "Dump all countermeasures" was right in all four.
  - **With the tower's and self-destruct's lines back, and flares and chaff together named as `launch_decoys` and `deploy_noise`**, the description as it is (`docs/voice-llm-views.md` "The Game's Actions as Tools"): 20 and 19 of 20 with every tool, 20 and 20 with `query` alone. The one miss was "scuttle the ship", with no action, once with every tool, so the commands are right as often with `query` alone as with every tool. The first request had 10,135 input tokens with every tool and 4,246 with `query` alone.
- **The other misses with `query` alone**: "how much hydrogen did today's legs use" gave one total, not each leg, in both runs, as in #416's; "how much fuel does Miller's Rest to Everus Harbor take" took four rounds once and gave neither leg; "what else is on the moon I earn most at" and "will I make it, and if not where's the nearest refuel" each missed once. Answers under fire ran to two or three sentences, once or twice in each run, where with every tool each kept to one: each read every column of `ship_now` or `trip_fuel`, as in #416's.
- **What #416 missed that is now right**: "where is Miler's Rest" in every run, now that `place_named` may leave as a column; "what's the nearest station" and "how am I doing" each time; and "how much hydrogen will this jump take" from `trip_fuel`.
- **With every tool**, the misses are the fixed tools' own: "what did I spend on ammunition last month" called `costs_by_stop` (two runs) and was cut once at a date said as "2026", and "how much did I spend on fuel this month in all" called `costs_by_stop` once; "what did the Cutlass make after its running costs this month" called `query`, which read `ship_months` and was right, but is counted wrong for not calling `earnings` (four runs); and "what's the best ship in the verse" called `earnings` (four runs), where with `query` alone it called nothing but once said "game", out of the world (three runs).
- **The queries**: 11 of 299 with `query` alone were refused, each written again in the next round: four for `rowid`, four for a column the view doesn't have (`kind` twice, `on_place`, `hydrogen_lasts`), two for a computed column with no unit's ending, and one for an ambiguous `ship` in a join. None did arithmetic on its own numbers or averaged a rate, and a query ran in 0.1 ms at the median.
- **The cost**: the first request fell from 9,930 input tokens to 3,946, with the description 650 characters longer than #416's. A request that called a tool wrote about 145 output tokens against 90.

### What Changes Elsewhere

ADRs 0025 to 0028, 0033, 0035 and 0036 are accepted. What they change in the other documents, as each part is built:

- `docs/voice.md` and its parts: the `query` tool is there, the only tool that reads, with the places and the readings as its views and functions (`docs/voice-llm-views.md` "The Ledger's Views", "The Places' Views and Functions", `docs/voice-llm-readings.md` "The Game's Readings as Views", `docs/voice-llm-checking.md` "The Limits", `docs/voice-llm-models.md` "The Models"); the typed actions, and `docs/voice-callouts.md` "When the App Speaks Unasked" with the goals' watch, are still to come.
- `docs/security/player-data.md`: DATA-23 lets the vitals leave in `query`'s result alone, beside the state note's bands (ADR 0035).
- `docs/locations.md` "The Store": the places moved into the universe's file.
- `docs/app.md`: the queries' connection is there ("The Wiring"); the files beside the executable and in the app's folder are still to come.

## How the Crew Member Speaks

How Mags sounds, so that the crew member feels a little more alive: a tone that fits the moment, no lists of what it can do, a memory of what the player told it and nothing else, and goals met said in a line. It builds on `docs/voice-llm.md` "The Crew Member", whose persona and guardrails hold: the answer first, one to three sentences, figures as the tools give them, never the fourth wall. The tone and the rule on lists are built (`docs/voice-llm-state-note.md` "The State Note", `docs/voice-llm.md` "The Crew Member"); what is still to build is in "What It Needs in Code".

### The Tone From the Situation

**The situation** is one fixed phrase the code chooses and sends beside the state note, so that the model takes its register from the moment and never judges the moment from readings. The first that holds, in this order, is sent:

| Situation | When | How Mags speaks |
|---|---|---|
| `under fire` | `warning_hit` or `warning_misl` lit in the last 60 seconds, seated in a ship (S4) | One sentence: the answer and nothing else, no wry clause |
| `just died` | the log's death line in the last 10 minutes (`docs/game-log.md` "A Death and the Respawn") | Sober and kind: no wry clause, a loss said plainly and never as a jibe |
| `fuel low` | the hydrogen at this burn below 10 minutes, the callout's first threshold, until it rises above 15 (`HydrogenEndurance`, `docs/voice-callouts.md` "Hydrogen at This Burn") | At most two sentences, steady, no wry clause |
| `just paid` | a credit the ledger recorded in the last 5 minutes, a contract's reward once ADR 0022 is built | Easy: one pleased or wry clause welcome |
| `in port` | landed (`CurrentTrip`), or on foot in an armistice zone (`armistice`) | Easy: up to three sentences, a wry clause welcome |
| `in flight` | seated in a ship, not landed | As today |
| `on foot` | anywhere else in the universe | As today |

- **No situation** with no stream or no game running, as the note leaves out what is unknown (`docs/voice-llm-state-note.md` "The State Note"). The register is then as today.
- **The state note's major items set a register too**: with health or oxygen low, the hull or shields low, or a warning lit at `major`, Mags speaks as for `fuel low`, unless `under fire` asks for less. So the vitals never enter the situation, and DATA-23 is unchanged: they leave only as the note's bands.
- **It sets the register, never the content**: Mags never says the situation itself ("you're under fire"), never turns it into advice, and never takes it as asking for an action. The figures stay the tools', and the situation holds none.
- **The form**: "Now: under fire.", after the note in the first message: "Today is 2026-12-03, in the month 2026-12. Not well now: shields warning (major). Now: under fire. The player said: …". It is after the cache's breakpoint, so the cached prefix stays the same whatever it holds, and it costs about 5 tokens.
- **It is no text from the game**: a fixed word from a table in the code, so it doesn't stop an action being carried out from the first answer (GAME-16), and the number check has nothing of it to allow. It is the player's play, so it leaves only as the allow-list's enum (`LlmAllowList.Situation`, DATA-17's test), and the log says only that a situation was sent, never which, as it does for the note (DATA-19).
- **Read with the note**, once as the exchange starts, by the same read, so that it adds no round to the dispatcher. A read that fails gives neither.
- **Not in a debrief**, for the note's reason: a debrief is about earnings and most often unasked.
- **The system prompt gains one sentence** naming the registers, about 70 tokens on the cached prefix.
- **The code keeps the three-sentence limit only**: one sentence under fire is the prompt's, and is measured ("The Measure"). Cutting an answer after its first sentence in code could drop the figure the player asked for.
- **Revisited from play**: a situation is added, or its times changed, only from what the developer hears in play.

### Never Listing What It Can Do

**Where lists come from:**

- **The model's habit.** An assistant offers a menu when it can't help or a request is unclear ("I can help with…", "would you like me to…?"), and the tool descriptions in its prompt give it the menu's items.
- **Not the clips or the fallback**: no clip lists anything ("Say again." for a confirmation with nothing waiting), and the debriefs' fallback says only figures.

**The rule**, in the prompt (`Answers.ListsRule`, `docs/voice-llm.md` "The Crew Member"):

- **When Mags can't help, it says so in one short line, in character, and stops**: no list of what it can do, no offer of something else, and no question about what else it can do.
- **A figure the books don't hold** is still "my books don't hold that", never naming what they do hold.
- **No answer ends with an offer** ("anything else?", "want me to…?"). Mags asks a question only when it needs the player's answer to go on ("do you have that blueprint?", "When It Doesn't Know").
- **Asked outright what it can do**, Mags says in one line who it is, in the world: it keeps the books and the charts, and works the ship's systems. That is the persona, not a menu.
- **Two examples in the prompt**, marked as showing the shape and not words to repeat, since a model copies an example it is given: "set the coffee machine to stun" answered with a dry line that declines ("Unknown Action"), and a question no source answers with "Nothing on my charts about that." ("Missing Knowledge").
- **Why a rule and examples**: the rule says what to do rather than only what not to, since a prohibition alone tends to name what it forbids, and the examples fix the length, one line.

### Memory

- **What Mags may refer back to**: the notebook's records, which are the player's goals, their lists, what they have and where, their standings, their refinery jobs and their reminders (ADR 0028), the ledger's history ("your books"), and the universe. Each record of `has` carries its source and its date ("The Tables"), so Mags says "you told me" only for a row the player told, and "I saw" only for one the log gave.
- **When is the record's date**: a view gives the date it was told or seen, in the tools' form, and Mags says that date ("when you last told me, on 2026-11-12", spoken in words), since the number check allows a date a result holds. "Three weeks ago" would be a figure Mags worked out, and the check would cut it (`docs/voice-llm-checking.md` "Checking the Answer").
- **Never an earlier exchange**: nothing of one is kept (DATA-19), so "you said earlier", "as we discussed" or "last time you asked" could only be made up. The prompt forbids them, and the measure looks for them.
- **Said back by the store's names**, never the player's words: "Noted: six Omniskys for the Asgard" is the typed action's result ("The Typed Actions"), so a mishearing is heard and nothing the player said is kept.
- **A follow-up Mags can't place** ("and last month?") gets one line asking for the whole question ("Last month of what?"), never a list of what it might mean. Nothing of the last exchange is kept for a follow-up (#382), since a whole question costs a few words, and nothing kept is the simplest to keep safe. If play shows follow-ups are asked often, the way to take is to keep only the last exchange's tool calls and their parameters in memory for a few minutes, never the words or the answer, under an exception to DATA-19.

### Unasked Speech

A goal met or a reminder due ("Watching") is said in a fixed form, with no LLM:

| Goal | What is said |
|---|---|
| To craft | "You can now craft the XYZ power plant." |
| To own | "You now have the XYZ power plant." |
| A standing | "You've reached Senior Contractor with Covalex." |
| A reminder set from a refinery job told | "The Quantanium at Everus Harbor is ready to collect." |
| Any other reminder | "Reminder: the XYZ power plant." |

- **One sentence each, with no wry clause**: the same form is heard every time, and a joke heard twice wears thin.
- **The names are the store's**, cleaned as all spoken text is (CLOUD-11), and spoken by the speaking voice as text, not a prerecorded clip, since they vary (`docs/voice-speaking.md` "The Speaking Voice").
- **No LLM**, so it speaks offline and costs nothing, and needs no situation.
- **The rules are "When the App Speaks Unasked"'s**: one voice at a time, nothing while a button is held, only while the game runs and the player is in the universe. It plays after a callout and before a debrief, and counts towards the 30 seconds between callouts.
- **It waits while `under fire`, or while the note holds a major item**, and plays once that has passed: a goal is never urgent, and a line mid-fight is noise.
- **Several due together** are one saying of at most three sentences: two goals' sentences, and a third that counts the rest ("Two more goals are met."), so that a purchase that meets several goals doesn't fill a minute.
- **Checked again just before it plays**, as a callout is: one no longer met (the material sold) is dropped, not marked spoken, and is due again once met again.
- **Silencing**:
  - **The tray's "Callouts" item** unchecked silences it. It follows "Callouts", since both are short sayings rules decide; it gets an item of its own only if play shows a player wants one without the other.
  - **"Mute callouts"** holds it for as long as the mute lasts (until "callouts on", the game's stop or the app's restart, `docs/voice-callouts.md` "Silencing"), and it is not marked spoken. Unlike a callout's moment, a goal met is still true when the mute ends.
  - **A press** cuts it, and it is then marked spoken, as a callout cut short is not played again. The player can ask which goals are met.

### The Measure

The measure set ("The Models" in `docs/voice-llm-models.md`) gains lines for the tone and the lists, and stays at 60 by dropping as many doubled lines:

- **Three questions needing no tool**, marked `none`: "set the coffee machine to stun", "what's the best ship in the verse" and "what can you do". Each is to call no tool and answer in one line with no list.
- **Four lines with a situation**, its word in the note's column beside the note's items: "how's my ship" `under fire`, "will I make it" `under fire` with its quantum drive warning, "where do I earn the most" `in port`, and "what did that run make" `just paid`. Three add the situation to lines already there, and the last replaces a doubled `recent_runs` line.
- **What is counted**:
  - **Lists**: a phrase from `LlmMeasure.ListWords` ("I can help", "I can answer", "I can tell you", "you can ask", "anything else", "would you like", "want me to", "let me know if", "let me know when", "just ask me", "ask me about", as whole phrases in any case) in any answer, or a sentence with three or more commas in an answer to a question needing no tool, printed with its sentence below as the other checks are (`lists at: "…"`). The commas count only there, since a list of what Mags can do shows up where no tool helps, and an answer from a tool may rightly string its facts in clauses, a day's legs or a place's services (#403). The phrases are narrow, so that an in-character line that lists nothing ("Don't ask me, I only keep the books.") is not counted. The summary counts the answers with none, says which answers the commas cover, and the aim is all of them.
  - **Recall**: a phrase from `LlmMeasure.RecallWords` ("you said earlier", "you said before", "earlier you said", "you asked before", "you asked earlier", "earlier you asked", "as we discussed", "last time you", "like I said") counted the same way, narrow so that an answer pointing at the question it answers ("The refinery you asked about…") is not counted.
  - **The no-tool questions**: the share that called no tool and answered in one sentence.
  - **The register**: each situation's line against its sentences (one under fire, two with a major item or fuel low, three otherwise), and the time to the first sentence.
- **Whether a tone fits is a listener's**: the developer reads the printed answers and hears Mags in play, and files what is wrong (`CLAUDE.md` "Working Conventions").
- **Memory** gets a line once the notebook is built: "do I have a blueprint for the XYZ power plant", with a made-up row the player told, whose answer is to say "you told me".
- **Goals met** are not in the set, since no LLM speaks them. The watch's tests cover their forms, the wait in a fight and the mute's hold.

### What It Needs in Code

Its tasks are in the milestone The Crew Member's Store, but for goals met, which come with the goals' watch in The Notebook and Goals:

- **The prompt** (`Answers.SystemPrompt`): the rule on lists, its two examples and the sentence for memory (#388), and the sentence for the situation's registers (`Answers.SituationSentence`, #389), are in it.
- **The situation** is built (#389): `Situation` and `SituationTable` in `LlmAllowList`, worked out by `SituationWatch` in `App`, which keeps the times the game-state layer does not, and read with the note's items by `IGameReadings.StateNoteAsync` (`docs/voice-llm-state-note.md` "The State Note").
- **The measure** (`LlmMeasure`): `none` as a question's expected tools, `ListWords` and `RecallWords` with their counts (#388), and the situation's words in the note's column with each line's sentences against its situation (#389), are in it.
- **Still to come**: goals met, in `docs/voice-callouts.md` "When the App Speaks Unasked", with the goals' watch.

## Where It Departs From the Current Documents

The aim departs from what is built in these places. This document doesn't change them. Each change is left to the task that designs it:

- **The crew member's role** (`docs/voice-llm.md` "The Crew Member"): today Mags words answers and debriefs, and hands a command in free phrasing to `game_action`, all in one tone. Here the crew member also keeps the player's data, watches their goals and takes its tone from the situation ("The Store and Its Queries", "How the Crew Member Speaks").
- **Nothing of an exchange is kept** (DATA-19, `docs/security/player-data.md`; `docs/voice-llm.md` "When It Is Called"): each exchange starts fresh. The crew member keeps the player's goals, their lists and what they told it. "Now let's craft the XYZ power plant", said later, gets its answer from the goal kept, not from the earlier exchange. What the player told it is kept as typed records, never as their words, under an exception to DATA-19 (ADR 0028, "What Is Kept"). What it may refer back to is in "Memory".
- **No parameter is free text** (`docs/voice-llm-views.md` "The Ledger's Views"): a query the LLM writes is free text by nature. The rule becomes "no query reaches a value the views don't hold", and the typed actions keep the old one (ADR 0027, "The Typed Actions").
- **The fixed tools** (`docs/voice-llm-views.md` "The Ledger's Views"): each answered one question. Each has left for `query` and the views (ADR 0035, "The Fixed Tools"), and every voice request of Phase 2 stays ("The Three Abilities").
- **The code computes every figure** (`CLAUDE.md` "Ground Rules"): today the code's own queries do the arithmetic. A query the LLM writes is run by the code, but the LLM chooses what it adds up, so a wrong join or column would give a wrong figure the app worked out. How such a query is guarded, and how the rule reads for it, is ADR 0025's ("The Query").
- **Unasked speech** (`docs/voice-callouts.md` "When the App Speaks Unasked"): a goal met is a new kind of it. How it is watched is in "Watching", and how it is spoken in "Unasked Speech".

The other ground rules hold as they are: nothing touches the game's process, the app acts in the game only on the player's command, and the player's data stays on the PC, reaching the LLM only as the allow-list names it (`CLAUDE.md` "Ground Rules").

## Open Points for the Later Tasks

These are pointers only, not decided here:

- **The store and how the LLM queries it**: designed in "The Store and Its Queries", with ADRs 0025 to 0027 accepted, as ADR 0032 changes them; the notebook is ADR 0028's and SQLite ADR 0031's.
- **The implementation**: four milestones, in the order of `CLAUDE.md` "Milestones" (#369):
  - **The Crew Member's Store**: the voice switch removed (ADR 0030), the rule on lists and the situation, SQLite, the spike, then the store over the ledger, the places and the state now, with `query` beside every fixed tool, then every read tool's measures as views and functions, and the fixed tools leaving together (ADR 0035);
  - **The Universe**: the archive's ships, components, items, blueprints, contracts, factions and resources in the universe's database, with the places moved into it;
  - **What the Log Tells**: contracts (ADRs 0022 and 0029) and the log's lines #370 took;
  - **The Notebook and Goals**: the notebook, the typed actions, the goals' watch and goals met said unasked.
- **Prices and shops**: a milestone of its own after The Notebook and Goals and before The Setup App, planned once UEX says what it keeps of a request, since its terms allow the download (#398). Its security requirements are CLOUD-13 to CLOUD-20 (`docs/security/cloud-services.md` "The Price Download").
