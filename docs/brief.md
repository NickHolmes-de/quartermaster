# Quartermaster: Brief

A companion app for Star Citizen, written by the developer for their own use first. It records what happens in play, works out what it means, and tells the player what the game does not: what earned money over weeks of play, how long the fuel lasts at this burn, and how this run compares with the last ten. The player talks to it, and it answers and acts on their command. It reads the game's local telemetry service and `Game.log`, never the game's process. A Stream Deck is one optional front end.

## The Test for a Feature

A feature shows or says something the game does not, or saves the player a step the game makes hard. Mirroring the HUD fails the test, since the player's eyes are already on it. So does replicating a button the player's hands are already on.

## Phases

- **Phase 1: the ledger.** Every session recorded, every change of the player's balance kept with what was happening at the time, and a report of what earned money per hour, by activity and ship. On 4.10 LIVE first, richer on 5.0.
- **Phase 2: voice.** Spoken commands that the app carries out, spoken questions about the ledger, and spoken callouts and debriefs.
- **Phase 3: front ends.** The Stream Deck, showing derived readings and the voice controls.
- **Publishing**, to other players, is decided after Phase 1, once the developer judges the ledger worth it.

## Decided

Carried over from the earlier project, a Stream Deck plugin for the game kept in a private repo ("Starting Point"), each restated as an ADR here that names its origin:

- **C# on .NET with NativeAOT**: one native executable, so that it uses little memory, starts fast, needs no runtime installed, and calls Windows directly (from its ADR 0001).
- **Nothing touches the game's process**: no injection, no reading its memory, so that Easy Anti-Cheat has nothing to object to.
- **The game's local telemetry service first**, with `Game.log` and assumed state for what it lacks, through one game-state layer (from its ADR 0008).
- **gRPC without a package**, with the telemetry definitions read out of the game's executable (from its ADR 0009).
- **The game found from its running process** (from its ADR 0005). This app watches the process itself, since no Stream Deck app tells it when the game starts and stops.
- **The default bindings extracted from the game's archive** (from its ADR 0004), for sending actions as scan codes where telemetry takes none.

## Requirements

### Runs on Its Own

- **A background app** with a tray icon, started with Windows. It works whether or not a front end is connected, so that no session goes unrecorded.
- **While the game is not running**, it checks for the game's process every 5 seconds and does nothing else.
- **While the game runs**, it reads the telemetry stream and tails `Game.log` throughout, since the ledger needs every session. The stream is about 5 KB a second.
- **Targets to measure against**, without voice: under 30 MB working set, and under 0.5 % of one core while recording. Voice's models, if local, load only while voice is on, and are measured on their own.

### The Ledger

- **Each change of the balance** (`actor.state.uec_balance`) is an entry: its time, the amount, and the context: the session, seated or on foot, the ship's class, the zone from `Game.log`, and on 5.0 the operator mode, the location and the tracked contract.
- **The raw events are kept, append-only, and the reports are derived from them**, so that a better attribution rule can recompute the whole history.
- **A session** runs from joining a server to leaving it, from `Game.log`'s phases.
- **A run** groups entries into one activity: a trade's purchase with its sale, a contract's costs with its reward, a mining trip's costs with the later sale of its refined ore, which can be sessions later. Rules do the grouping. An entry the rules cannot place is asked about once, and the answer is remembered, so that the player labels each kind of entry once.
- **The measure is aUEC per hour**, with its spread across runs, by activity and by ship, so that a slow, large profit and a fast, small one compare fairly.
- **Spending that is no activity's cost**, such as buying armour, is kept apart from the runs.

### Derived Readings

Values the game does not show, for the front ends and for speech:

- This session's aUEC per hour, the current run's profit or loss, the last sale's result.
- Minutes of hydrogen fuel left at the current burn rate, and seconds of boost left.
- Others are added when a front end needs one, each passing the test above.

### Voice

- **Push-to-talk**, on a button the player picks: a HOTAS button, a key, or a Stream Deck key. The app reads the device itself, as voice-command tools do, never the game.
- **Commands**: a fixed list of phrases for common and urgent commands, recognised locally, so that they are instant and work offline. Every other phrasing goes to the LLM, whose tools are the game's actions and the ledger's queries.
- **It acts only on the player's command**, never on its own judgement, so that it stays a voice-command tool and not automation.
- **Destructive actions** (eject, self-destruct, and the like) are confirmed by voice before they are sent.
- **Speaking**: fixed callouts are prerecorded clips, so that they play at once. Dynamic text, such as an answer or a debrief, goes through text-to-speech.
- **Quiet by default**: rules decide when it speaks, not the LLM, so that it does not chatter.

### The LLM's Place

- **Where language is the problem**: spoken commands, questions about the ledger, and debriefs.
- **It never does the arithmetic.** It calls the ledger's queries as tools, and the code computes, so that every number it says is one the app worked out.
- **Never on the path of an urgent callout**, since its round trip takes seconds.
- **Everything else works without it**, offline or without a key.

### Personal Data

The stream holds the player's balance and ship ID, and on 5.0 their name, location, crime stat and contract. `Game.log` holds their handle, account IDs and server addresses.

- **The ledger is personal data**: kept on the PC only, never committed. Tests use made-up events.
- **The app's log** holds what happened and no values, as the earlier project's does.
- **What goes to the LLM** is an allow-list of fields, so that sending a field is a decision and not a default.

## Starting Point

Copied from the earlier project, at the commit `.local/sources.md` names. That file gives the project's local path and commit, and is not committed, so that the private repo is not named here. The import's commit message says only that the code comes from the earlier project.

- **Code**: `Game/Telemetry/`, `Game/GameLog/`, `Game/Bindings/`, `Game/Input/`, `GameState/`, `Logging/`, `Scheduling/`. The game detection is rewritten, since it took the game's start and stop from the Stream Deck app (its ADR 0007).
- **Documents**: `telemetry.md`, `game-log.md`, `game.md` and `bindings.md`, with what concerns the Stream Deck taken out.
- **Tooling**: `scripts/check.ps1`, `Directory.Build.props` with the version stamp, and the analysers' settings.

- **Before anything is copied**, each file is read for anything about the developer or their PC (names, paths, hardware, game account names, dates of play), since this repo is public, and what is found is taken out or made generic.

The earlier project is frozen, and stays as the reference.

## Open Points

Each needs a decision before the work that depends on it. Recommendations in brackets.

- **Storage of the ledger**: an append-only file of JSON lines with source-generated `System.Text.Json`, or SQLite. [JSON lines, with no package: a session adds a few hundred entries, so years of play load in well under a second. Revisit if it ever hurts.]
- **The report's window**: a local web page the app serves on `127.0.0.1`, a native Windows window, or the console. [The local web page, so that no UI framework is added.]
- **Speech-to-text**: a local model (Whisper, through `whisper.cpp`) or a cloud API. [Local, on the CPU: push-to-talk clips are short, and the game has the GPU. Measure its latency and load first.]
- **Text-to-speech for dynamic text**: a cloud voice or a local model (Piper, Kokoro). [Cloud, since the LLM is already a cloud call and the voice is better. Prerecorded clips for everything fixed.]
- **The LLM**: Claude through the Anthropic API, with the model for each job chosen by measuring. Whether the Anthropic C# SDK builds clean under NativeAOT is not known. [Check the SDK under NativeAOT first. If it warns, keep the LLM calls in a small helper process, so that the main app stays AOT-clean.]
- **The fields sent to the LLM**: [the ship, the activity, the derived readings and the ledger's figures. Never the handle, the account or character IDs, the server or the shard.]
- **Actions on 4.10 LIVE**, which takes none through telemetry: [scan codes from the player's bindings, as the earlier project sends them.]
- **CIG's terms** for actions sent by voice: [read the current terms before Phase 2. The design already acts only on the player's command.]
- **The name**: [check for a clash with an existing Star Citizen tool before publishing.]
- **The first data**: [one recorded play session of one money-making activity, with `telemetry-watch` and `Game.log`, to see whether every balance change has a log line or context that explains it, before the ledger's rules are written.]
