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

The first scenario ("The Scenarios") uses all five. Each kind has its own sources and its own freshness, so each is listed apart:

- **The universe**: what is true for every player in this build. Examples: blueprints and their recipes, who gives a blueprint and at what standing, where a resource is found, ships, items, prices and places. "Faction ABC offers it to pilots of Senior Contractor standing, and their missions are available from Levski."
- **What the player has**: their blueprints, materials, inventory, ships, cargo, refinery jobs and reputation. "You don't have a blueprint for that", "You already have some."
- **What the player wants**: their goals, their shopping and collecting lists, and their reminders. "I've added the rest to the collecting list."
- **What is happening now**, from the live feed: where the player is, their ship and its state, the contracts they are on, and a refinery job that has just finished. "You can now craft the XYZ power plant", said once the refining is done.
- **The history**, which is the ledger: what play earned, cost and used. "What did that run make", "how much fuel does this route take".

## The Three Abilities

- **Asking questions across all five kinds.** One question can join several kinds. "What do I still need for the power plant" is the recipe (the universe) minus what the player has, and the answer is "need minus have". The LLM writes the question as a query, and the app runs it, so that every figure comes from the app and none from the model's own arithmetic ("Where It Departs From the Current Documents").
- **Changing the player's own data** through typed actions, such as adding to a list, setting a goal or recording what the player says they have. These never touch the game. Acting in the game is unchanged: one game action, only on the player's command (`docs/brief.md` "Voice").
- **Watching the player's goals** against the live state, so that it speaks unasked when one is met. Examples: "you can now craft it", "the refinery job is done", "you've reached Senior Contractor". The code checks the condition as events arrive, not the LLM, so that rules still decide when the app speaks (`docs/voice.md` "When the App Speaks Unasked").

## When It Doesn't Know

What the player has is the weakest kind of knowledge. The game says little of it. A blueprint received shows in the log (#363), but the app can't know what was held before it ran. So the crew member asks ("do you have that blueprint?"), keeps the answer, and builds on it from then on. It never guesses what the player has, and it never takes "not recorded" for "not had".

The same holds for every kind. A fact no source gives is said not to be known, and is never filled in from the model's memory, so that what the crew member says matches the build the player plays (`docs/brief.md` "The LLM's Place").

## The Scenarios

Each scenario is a short dialogue across part of a session, as the developer wants it to go, whether or not the data exists yet. What the crew member says unasked is marked as such. The scenarios are examples, not the focus: together they show what the crew member is for.

### Crafting a Power Plant

> **Player:** I'd like to craft an XYZ power plant.
> **Crew member:** You don't have a blueprint for that, but faction ABC offers it to pilots of Senior Contractor standing, and their missions are available from Levski.
>
> *Later.*
>
> **Player:** Now let's craft the XYZ power plant.
> **Crew member:** That needs x of A and y of B. You already have some, but I've added the rest to the collecting list. A can be mined in the Glaciem Ring.
>
> *Later, after refining. Unasked.*
>
> **Crew member:** You can now craft the XYZ power plant.

### The Developer's Next Scenarios

The developer writes these (#365).

## Where It Departs From the Current Documents

The aim departs from what is built in these places. This document doesn't change them. Each change is left to the task that designs it:

- **The crew member's role** (`docs/voice.md` "The Crew Member"): today Mags words answers and debriefs, and hands a command in free phrasing to `game_action`, all in one tone. Here the crew member also keeps the player's data, watches their goals and takes its tone from the situation. Designed in #367 and #368.
- **Nothing of an exchange is kept** (DATA-19, `docs/security/player-data.md`; `docs/voice.md` "When It Is Called"): each exchange starts fresh. The crew member keeps the player's goals, their lists and what they told it. "Now let's craft the XYZ power plant", said later, gets its answer from the goal kept, not from the earlier exchange. Whether what the player told it counts as "what the player said" under DATA-19 is #367's ("What is kept"). What it may refer back to is #368's ("Memory").
- **No parameter is free text** (`docs/voice.md` "The Ledger's Queries as Tools"): a query the LLM writes is free text by nature. What that rule becomes is #367's ("The allow-list as the schema").
- **The fixed tools** (`docs/voice.md` "The Ledger's Queries as Tools"): each answers one question. Which become views or example queries, and which stay, is #367's.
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
