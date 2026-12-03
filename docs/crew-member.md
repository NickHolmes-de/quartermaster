# The Crew Member

What the crew member is for. It is the aim that the milestone Interactions and Knowledge designs from, so that the design starts from what play needs and not from what the sources happen to send. It describes the aim, not the code. The crew member speaks as Mags today (`docs/voice.md` "The Crew Member"). This document is about what Mags knows and does, more than how Mags sounds.

## The Purpose

**The vision, in the developer's words:** a virtual crew member who knows the Star Citizen universe, the player, their ships and the current mission, answers the questions MMO players typically have, and helps them solve problems. It needs an extensive data source, a live feed that keeps it up to date, and something much better than the current collection of tools on top of it. It should feel a little more alive: its answers take a tone that fits the situation, and it never repeats lists of what it can do.

**The test** is the brief's (`docs/brief.md` "The Test for a Feature"). The crew member says what the game doesn't, or saves the player a step the game makes hard. Who offers a blueprint, where a material is mined and what a goal still lacks all pass the test: the game shows none of them in one place. A reading the HUD already shows fails it, and so does a button the player's hands are already on.

**Why it is designed afresh.** The pieces are well engineered, but they don't add up to a better whole:

- **The ledger is shaped by the telemetry API.** The context's fields are the stream's, and the ledger takes little from the log, though the log holds more. A survey of the developer's 4.10 logs (#363) found contracts, shop purchases, ships destroyed with their killers, blueprints received and crew voice channels. The ledger has no place for most of them. Whether a purchase line names the item and its price is #366's to confirm, since #363 found no line that names what a purchase bought.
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

Each scenario is a short dialogue across part of a session, as the developer wants it to go, whether or not the data exists yet. What the crew member says unasked is marked as such, and a situation line sets the scene and marks time passing. The scenarios are examples, not the focus: together they show what the crew member is for. Their figures, places and prices are illustrative, not checked. "Faction ABC" stands for a faction and "XYZ" for an item.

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

- **The facts and their sources** (#366): every fact the scenarios need, with its kind, its sources, its freshness and its personal data, and what the app knows now in one table.
- **The store and how the LLM queries it** (#367). The recommendation so far is SQL over a read-only store whose views are the allow-list, rather than JavaScript run in the app, for three reasons:
  - the questions are mostly filter, group and aggregate;
  - a read-only connection is safe by construction;
  - the views keep the allow-list structural.
- **How it speaks** (#368): the tone from the situation, no lists of what it can do, its memory, and unasked speech.
- **The implementation milestones** (#369): what is built first, so that the crew member is useful early.
