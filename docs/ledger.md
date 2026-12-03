# The Ledger

The record of what play earns, what it costs and what it uses (`docs/brief.md` "The Ledger"): the raw events the recorder keeps, how they are stored and how their format changes, the entries, the fuel, the contracts and the sessions derived from them, the runs the entries are grouped into, the running costs, the question for an entry the rules can't place, the legs between stops, and the reports' measures, the fuel between stops among them. The decision to keep them as JSON lines is ADR 0009. The code is in `src/Quartermaster.Ledger/`, a project that references only `Quartermaster.Core` and no source of the game's (`docs/app.md` "The Projects"). Where the file lives and how it is shared is `docs/app.md` "Where Its Files Live" and "The Ledger's File".

## The Principles

- **Raw events, append-only.** The ledger keeps what the game said, as it changed, and nothing worked out from it. Entries, stops, refills and sessions are derived in code at each load and never stored, so that a better rule recomputes the whole history (DATA-10).
- **Record wide**: every field a planned report needs is kept from the first session, even where the report waits for better data, since what was never recorded can't be recomputed.
- **Only what a feature uses**: each field kept is named below with the feature it is for (DATA-3), and nothing about who played is kept ("What Is Never Kept").
- **Each record stands alone**: a record made in play carries the whole context of its moment, so that a torn neighbour loses nothing but itself, and a rule never has to replay the file to know where the player was.
- **Unknown is never a value**: a field the recorder doesn't know is left out of the record, never written as 0, false or an empty string. A field left out means "not known", unlike in the telemetry stream, where it means the default (`docs/telemetry.md` "What the Stream Holds").
- **Nothing guessed** (GAME-10): a telemetry value or a `Game.log` line the app doesn't recognise is not turned into a record.

## The File

`ledger.jsonl` in the app's folder: one JSON object a line, in UTF-8, each line ending with a line break. It is only appended to and read whole (ADR 0009, `docs/app.md` "The Ledger's File").

- **The order written** is the file's order, and not quite the order of time: a `landing` or `fuel` record is written seconds after its time, once it has been confirmed ("The Ship's Fuel"). The file stays as it was written.
- **The load puts the records in time order**, once, with records of one time in the order written (`LedgerFile.Parse`), so that every derivation walks them in the same order and none sorts them again.

Every record has these fields, first and in this order, so that a line reads well in an editor:

| Field | What it holds |
|---|---|
| `kind` | What the record is ("The Raw Events"). |
| `format` | The format of this kind of record, from 1 ("How the Format Changes"). |
| `time` | When it happened, in UTC with milliseconds (`2026-01-01T12:00:45.000Z`). |
| `game` | The game's version it came from (DATA-12), as `<channel> <version>`. Left out of a `label`, which comes from the player ("A Label"). |
| `session` | The session it belongs to: the time of the session's join ("A Session"). Left out outside a session. |
| `at` | The context at that moment ("The Context"). Left out outside a session. |

A made-up record:

```json
{"kind":"balance","format":1,"time":"2026-01-01T12:27:00.900Z","game":"LIVE 4.10.0.1","session":"2026-01-01T12:00:45.000Z","value":125000,"at":{"seat":"SEATED","role":"PILOT","ship":"AEGS_Example","landed":false,"power":true,"hydrogen":0.72,"armistice":"outside","monitored":"inside","destination":"Example Station"}}
```

- **The time** of a record from `Game.log` is its line's time. A record from telemetry takes the time the app read the frame, since 4.10's frames carry no time. Both are the PC's clock, so they agree to well within a second.
- **The game's version** is the version in `StarCitizen.exe`'s version resource, read from the file the game detection found (never from the process), with the channel: `LIVE 4.10.0.1` in the made-up record. When the file's version can't be read, it is the channel and `build <n>` from the first line of `Game.log` (`docs/game-log.md` "The File"), as `LIVE build 13220821`, and the channel alone until the recorder reads that line. `game.start` keeps both, so it is written when the first line is read, with the time the game's process was found, or before the next record when the line is not read.
- **An enum** from the stream is written as the game names it, without its prefix (`SEATED` for `ACTOR_LOCOMOTION_STATE_SEATED`), so that a state the app doesn't name yet is kept and not lost. A state from `Game.log` is the app's own word (`inside`, `outside`).
- **Numbers**: aUEC as a whole number, a fuel level as a fraction of the tank to three places.
- **Written by source-generated `System.Text.Json`**, one type per format, holding the own fields of every kind, with no reflection. The loader reads `kind` and `format` first and then the line with that type, so that a kind it doesn't know is set aside without being parsed.
- **Size**: about 400 bytes a record and under 200 records a session, so a year of daily play is a few tens of megabytes, which loads in well under a second.

## How the Format Changes

The file is never migrated: every record stays as it was written, and the loader reads them all.

- **A field added** to a kind keeps its format. Older records lack it, which reads as "not known", so a field can be added at any time without a new format.
- **A field changed** in its meaning, its unit or its values, or removed, gives the kind its next format. The writer writes only the newest format. The loader keeps a type for every format ever written, and reads each with its own, for as long as the app reads a ledger.
- **A new kind** takes a new name. A name, of a kind or of a field, is never reused for another meaning.
- **A record the loader can't read**, torn or of a kind or format it doesn't know, as when an older app reads a newer ledger, is set aside and counted (DATA-9). It stays in the file as it is.
- **A changed rule** changes no record: the derived entries, sessions, runs and reports are worked out again at each load, so the whole history follows the new rule at once.

## The Raw Events

The kinds, with when the recorder writes each and what it holds besides the fields every record has. A kind whose name says what changed (`seat`, `landing`, `power`) holds the new value in its `at`.

| Kind | Written when | Its own fields |
|---|---|---|
| `game.start` | The game's process appears, once its version is known | `channel`; `version`, the executable's; `build`, the log's |
| `game.stop` | The game's process is gone | `quit`: true when `<SystemQuit>` came first, false when the game ended without it, most likely a crash |
| `app.start` | The recorder starts while the game is already running: the app started, or started again after a crash | none |
| `app.stop` | The app stops while the game runs ("Shutting Down" in `docs/app.md`) | none |
| `session.start` | The `<Join PU>` line | none: its `time` is the session |
| `session.in_game` | The loading screen closes in the universe | `spawn`: the place named in the line (`Nyx`, `pu`) |
| `session.end` | The player's disconnect, the game's quit, or the game's stop within a session | `how`: `left`, `quit` or `game_stopped` |
| `telemetry` | The stream answers, and when it ends | `state`: `up` or `down` |
| `balance` | The first balance after the stream answers, and each change of it | `value`: the balance in aUEC |
| `seat` | The player's movement state changes, or the ship's class turns known or goes | none |
| `ship.called` | The log's ship call (`SetVehicleSpawningInformations`) | none |
| `landing` | The ship has been landed, or not, for 2 s ("The Ship's Fuel") | none |
| `power` | The ship's power turns on or off | none |
| `fuel` | A refill has settled ("The Ship's Fuel") | `why`: `refill` |
| `zone` | A zone notification from the log | `zone`: `armistice`, `monitored` or `jurisdiction` |
| `quantum` | A quantum target is set or reached (the log); on 5.0, each change of the quantum travel's state | `state`: `targeted`, `arrived`, or the 5.0 state; `destination` when the source names it |
| `contract` | A contract is taken, tracked or ended ("A Contract") | see "A Contract" |
| `label` | The player answers a question in `quartermaster label` | see "A Label" |

## The Context

The `at` of every record made within a session: what the player was doing at that moment, from the recorder's input ("What the Recorder Takes From the Game") and its own state. The Source column names where in the game each field comes from, before an adapter translates it. Each field is left out while it is not known.

| Field | Source | Used for |
|---|---|---|
| `seat` | `actor.state.locomotion`, as the game names it | An entry's context, seated or on foot; which ship a reading belongs to |
| `role` | `actor.state.crew_role`, while seated | Telling the player's piloting from crewing another's ship: the rules, a kind of entry, and hours flown ("The Runs", "The Measures") |
| `ship` | `vehicle.state.class_name`, while the `vehicle` part is sent | By ship: aUEC per hour, running costs, legs |
| `landed` | `vehicle.state.flight.state.is_landed`, held for 2 s | Stops: departures and arrivals |
| `power` | `vehicle.state.power.powerplants` | Whether a fuel reading is one ("The Ship's Fuel") |
| `hydrogen`, `quantum` | `vehicle.state.flight.instruments.hydrogen_fuel`, `.quantum_fuel` | The fuel at stops and refills, for legs and refills |
| `armistice`, `monitored` | The log's zone notifications (`docs/game-log.md` "Zones"); on 5.0, `actor.location.armistice_zone` for `armistice` | An entry's zone; stops |
| `jurisdiction` | The name in the log's `Entered <name> Jurisdiction`; on 5.0, `actor.location.jurisdiction` | Naming a stop on 4.10 |
| `destination` | The last quantum target's destination, from the log, until the next target or the session's end | Naming a stop on 4.10: the place a jump arrived at |
| `start` | The start of the route line that follows the target line, from the log (`docs/game-log.md` "The Route Line"); written only on the `quantum` record with `targeted` | Naming a stop on 4.10 that no jump named: the place a trip left from |
| `mode`, 5.0 | `actor.operator_mode`, as the game names it | An entry's activity (mining, salvage, refuel) |
| `location`, 5.0 | `actor.location.hierarchy[]`, the names from the system down | Stops, and an entry's location |
| `contract`, 5.0 | `actor.tracked_contract`: its title and giver | An entry's contract, and its faction |

- **Telemetry first** (ADR 0003): where both the stream and the log give a field, as `armistice` on 5.0, the stream's value is taken while it is sent.
- **The ship's fields** (`ship`, `role`, `landed`, `power`, the fuels) are left out while the player is on foot, since the stream doesn't show the ship then (`docs/telemetry.md` "What the Stream Does Not Show").
- **The zones** are unknown at each join until the first notification (`docs/game-log.md` "Zones"), and are then kept until the session ends. The recorder's `LogContext` holds them and the destination.
- **The start** is the route line's beside the target line: the log gives the two the same time, in either order (`docs/game-log.md` "The Route Line"). A route line within a second of the target is its pair (`Recorder.Beside`). A route line just before the target gives its start at once. Else the recorder holds the `quantum` record with `targeted`, with its context as it was at the target, until the next input from the log: a route line beside it adds its start, and any other line, or the app's or the game's stop, writes it with none. A telemetry reading meanwhile is written as it comes, so the target can be written after a record of a later time; the load orders the records by time ("The File").
- **The values the rules read** are named once, in `LedgerRecord.cs`: `Seats` (`SEATED`), `CrewRoles` (`PILOT`), `ZoneStates` (`inside`, `outside`) and `Modes` (`REFUEL`), beside `TelemetryStates` and `ContractStates`, so that a name the game changes is changed in one place. `LedgerContext.IsPilotSeated`, seated as `PILOT`, is worked out from the fields and never written.
- **A record from the log read again** after the app started mid-run, with a line's time before `app.start`, has no `at`, since the context at that time was not seen ("Crashes and Gaps").

## What Is Never Kept

The recorder keeps, of the stream and the log, only the fields named on this page (DATA-3). In particular it never keeps (DATA-4):

- the player's handle or name (`actor.player_name` on 5.0), their account or character IDs (GEID), or another player's handle;
- a server's address or port, a shard, a session ID, or the join's location ID;
- the ship's instance name (`vehicle.state.name`), which names one ship and its owner's claim of it, nor any entity ID from the log;
- the crime stat, the vitals, the weapons, and every other field of the stream and line of the log that no report uses.

A contract's ID, where the log gives one, is kept to pair the records of one contract ("A Contract"). It names the contract, not the player.

## A Session

A session runs from joining a server to leaving it, from `Game.log`'s phases (`docs/game-log.md` "The Game's Phase").

- **It starts** with the `<Join PU>` line, as `session.start`. The line's time names the session, in the `session` field of every record in it, so that the log read again after a restart names the same session ("Crashes and Gaps").
- **In the universe** from `session.in_game`, when the loading screen closes in a place other than the menu. The time before it is loading.
- **It ends** with `session.end`: `left` at the player's disconnect, `quit` at `<SystemQuit>`, and `game_stopped` when the game's process is gone within a session without either, as after a crash of the game.
- **A session with no end**, because the app or the PC stopped before it was written, ends at its last record, and is marked cut short when derived.
- **Gaps within it**, while the stream was down or the app was not running, stay part of the session and are marked unwatched when derived, so that what was not seen is never counted as seen.

## An Entry

An entry is a change of the balance with its time, its amount and its context. It is derived from two `balance` records in a row, never stored.

- **The amount** is the later value less the earlier one. The time and the context are the later record's.
- **The context** on 4.10: the session, seated or on foot, the ship's class and role, landed or not, and the zones. On 5.0 it adds the operator mode, the location and the tracked contract. It is what the rules and a kind of entry are read from ("The Runs", "The Question").
- **A watched entry** comes from two records within one stream's run: no `telemetry` down, `app.stop`, `app.start` or game stop between them. Only these count in the runs and the per-hour figures.
- **An unwatched entry** spans a gap: the balance changed while the app was not watching. Its time is the span from the earlier record to the later, and it has no context. It is shown in the report as a change made while not recorded, and placed in no run, since nothing says what it was for.
- **The first balance in the ledger** is no entry, only the start.
- **The balance is kept whole**, not only its changes, so that an unwatched change is found at all, and so that the entries can be worked out again from the values.
- **Every change is recorded**: two changes a fraction of a second apart are two records, so the balance is not held back by the readings' gate (`docs/telemetry.md` "Readings").

## The Ship's Fuel

Hydrogen and quantum, each a fraction of the tank, kept in the `at` of every record made while seated, and so at each departure, arrival and refill.

- **The kinds** are `FuelKind` in `Quartermaster.Core`, beside the game-state layer, so that the ledger's legs and figures, the callouts and the reports share one type; a kind is text (`hydrogen`, `quantum`, `FuelKinds.Name`) only where it is written, in the report and the LLM's tools' results. The callouts have clips for every kind (`Callouts.TripClips`), so that none is skipped.
- **Which ship**: a reading belongs to the ship the player is seated in, named by its class (`ship`). Two ships of one class are one ship in the reports, since the instance name that would tell them apart is not kept ("What Is Never Kept"), and a player seldom keeps two of a class.
- **A departure and an arrival** are a `landing` record: `landed` turns false for a departure and true for an arrival. The flag must hold for 2 s before it counts, since `is_landed` flickers for one frame at touchdown (`docs/telemetry.md` "Quirks seen"). The `landed` of the context is the flag as it has held, so it is left out for the first 2 s after the ship becomes known. The first value after the ship was unknown sets the state and writes no record, since sitting down in a landed ship arrives nowhere. A `landing` record has the time the flag turned, and is written once it has held, so that it can follow records made up to 2 s later. A stop without landing, such as a quantum arrival in space, is a `quantum` record with `arrived`, and when it ends a leg is "A Stop".
- **A refill** is a `fuel` record with `why` `refill`: while landed, a fuel reading rose by 0.02 or more in all, between readings made with the power on, and has not risen for 5 s. It has the time of the last rise and is written once the fuel has settled, so that its context holds the level after the refill and it can follow records made up to 5 s later. A reading that comes back as the power does is no refill. Each fuel is watched on its own, so a refill of both is two records. The debit for it is its own `balance` record. The recorder raises `Refilled` at each refill it confirms, so that the callouts count a refill by this rule and no other (`docs/voice.md` "Hydrogen at This Burn").
- **A reading is not always a reading.** A missing field is 0 in the stream, so:
  - a fuel the stream has not sent with a value above 0 since the player sat down is left out, not 0. On 4.10 the quantum fuel is never sent, so it is always left out;
  - a 0 while the ship's power is off is taken as no reading when derived, since the field may go missing with the power (#42). The raw 0 is still kept, with the power beside it, so that the rule can change.
- **The stop's name** is given in "A Stop's Name" under "The Legs".
- **In the code**, `LandingDebounce` holds the flag and `RefillWatch` each fuel's refill ("What the Recorder Takes From the Game").

## The Legs

A leg is travel from one stop to the next, with the fuel of each kind it used, so that the fuel a trip needs is known before it starts (`docs/brief.md` "The Ledger"). Legs are derived at each load from the raw events, like the runs, and never stored (DATA-10).

### A Stop

A stop is where the ship's travel pauses: it has an arrival and a departure, and the fuel at each.

- **A landed stop** runs from a `landing` record with `landed` true to the next with `landed` false, in the same session and ship.
- **A stop in space** runs from a `quantum` record with `arrived` to the next `quantum` record with `targeted`, when the ship stays: the next target comes 2 minutes or more after the arrival, with no landing between. So a contract done at its location without landing, as in the first data, is a stop.
- **A waypoint is no stop**: a quantum arrival left by a new target within 2 minutes, with no landing between, as in a jump made in two parts. The leg goes on through it.
- **An arrival left by landing**: a quantum arrival followed by a landing, before any new target, is no stop either. The leg goes on to the landing, so that a jump to a station and the approach to its pad are one leg and not two.
- **The fuel used while at a stop**, landed or in space, counts in no leg, so that a fight at a contract's location or a long wait on a pad doesn't swell the legs either side of it.
- **On 5.0** the same records mark the stops: a landing, or the quantum travel's arrival among the 5.0 states, which #45 is to confirm.

### A Stop's Name

- **On 4.10** the name is the `destination` in the context of the last `quantum` record with `arrived` before the stop's arrival, in the same session: the place the last jump arrived at. The arrival line names no place, so it is the destination of the target the jump was made to. The zones name no place (`docs/game-log.md` "Zones"), and neither the `jurisdiction` (`UEE`) nor the session's `spawn` (`pu`) names a stop, so neither is used.
- **With no jump arrived** yet in the session, as for the first departure from the hangar the player joined in, or when the last jump's destination names no place, as on a build whose target lines name an entity ID the parser drops (`docs/game-log.md` "Quantum Travel"), the stop is named by the route line's start, when there is one. That is the `start` of the first `quantum` record with `targeted` from the stop's arrival, or from the session's start for the stop the session began at, to the next stop's arrival. So it counts whether the player set the target on the pad or after take-off, and a stop reached in normal flight is named by the target set from it. Only the first target counts: a later one's start is where the ship was then.
  - **Only a city, a station or an outpost names a stop**, as the store finds the start ("Where the Player Is" in `docs/locations.md`). A target set in open space or near a planet gives a system, a planet or a Lagrange point. That says where the ship was, not where it stopped. A route from it would also split the routes from one hangar by where the target was set.
  - **With no store**, a start names no stop, since its kind is not known. So the legs a start names come and go with the store, as the routes' keys do ("Routes").
  - **No start that names a stop** leaves the stop with no name, as before.
- **A stop a jump named keeps that name**, even when a start names it too. Both are the same place where the store knows both. The jump's entity name is the one the routes have used.
- **Landings after one jump** share its name: two outposts reached in normal flight after a jump to their moon are one stop to 4.10 (#58). A start does not tell them apart, since no route line in the logs named an outpost.
- **On 5.0** the name is the `location` of the stop's arrival: its hierarchy from the system down to the station, city or outpost, without the hangar or pad, so that two pads at one station are one stop. Which level of the hierarchy that is waits on #45 and #51.
- **A name from the game** is compared as the game writes it, and cleaned of control characters before it is printed (GAME-13).
- **It is shown by the store of places**: on 4.10 a jump's name is an entity name of the game's object containers (`OOC_Stanton_1b_Aberdeen`, `LOC_RR_S2_L1`), and a start's is a display name (`Levski`), which the store finds by its name. So where it is shown, in the report and in `fuel_routes` and `usual_fuel`, it is mapped to the name of the place the store says it stands for (`docs/locations.md` "Stops Named by the Store"). The record keeps the raw name (DATA-10), and the legs are derived from it; the routes are told apart by the stop's key, the place's key where the store knows the name ("Routes"), and a name no store knows is shown as it is kept.

### How a Leg Is Made

- **It opens** at a stop's departure: its time, its ship, and the fuel in the context of the departure's record (the `landing` record with `landed` false, or the `quantum` record with `targeted`).
- **It closes** at the next stop's arrival: the `landing` record with `landed` true, or the `quantum` record with `arrived` that turns out to be a stop. A leg's arrival in space is known only once the ship has stayed 2 minutes, so the leg is closed at the next load after that. A ship stays until the next target, or until the record that ends the leg ("What Spoils a Leg") or the ledger's last record, so an arrival 2 minutes or more before either is a stop, and the leg is not cut short. A leg with no arrival and nothing ending it yet is still in flight, and is in no figure.
- **Its fuel used**, for each kind, is the fuel at the departure less the fuel at the arrival, as a fraction of the tank. A kind with no reading at either end ("The Ship's Fuel") has no figure for that leg, so on 4.10 a leg has hydrogen only (#42). A fall under 0.02 or a rise under 0.02 is a reading's noise and counts as 0.
- **Its route** is the name of the stop it left and the name of the stop it reached ("Routes").
- **The code** is `LedgerLegs`, in `src/Quartermaster.Ledger/`. A leg is the C# union `Leg(CountedLeg, SpoiledLeg)`, so that a leg that counts always has its ship and both stops' names, and a new kind of leg is a compile error until it is handled. Each case holds the ship, the two stops with their times and fuel, and the fuel used by kind; a `CountedLeg` holds the stops' names as its route, and a `SpoiledLeg` holds its reason, with no arrival for a leg cut short. The legs are derived from the records, which stay flat ("How the Format Changes"). A stop's name from a start can come after the leg that left it, so the walk keeps each stop as it goes, and makes the legs once it is over. Whether a start names a stop is a function the caller passes, from the store of places (`StopNames.StartsThrough`, `docs/locations.md` "Stops Named by the Store"), since the ledger reads no store.

### What Spoils a Leg

A leg is spoiled when its figure would not be the fuel the trip takes. A spoiled leg is kept, with its reason, and left out of every figure, and the report counts the spoiled legs by reason, so that what was not counted is shown. None is split, since the records between a leg's ends hold no fuel reading that would split it truly. A leg with several reasons has the first in the table's order, so that it is counted once.

| Reason | When |
|---|---|
| Refilled on the way | A `fuel` record within the leg, or a fuel higher at the arrival than at the departure by 0.02 or more, as when another ship refuels it in flight |
| Cut short | No arrival: the leg is ended by `session.end`, `game.stop`, `app.stop`, `app.start` or `ship.called`, as after a crash, a death or a ship called to a pad. Such a leg has no arrival, so it is kept with its departure only |
| Not watched | A `telemetry` record with `down` within the leg, since a refill or a change of ship in the gap can't be seen |
| Ship changed | The ship's class at the arrival is not the class at the departure |
| As crew | The player's `role` is not `PILOT` at the departure or the arrival, since the ship is someone else's and its use is not the player's flying |
| Unnamed | Either stop has no name ("A Stop's Name"). Its fuel used is real, so it is listed in the report with no route, and still left out of the routes' figures |

Leaving the seat during a leg, and sitting down again in the same ship, spoils nothing, since only the fuel at the leg's ends is read.

### Routes

- **A route is its two stops, in order**: from the stop left to the stop reached. A leg and its return are two routes, since leaving a planet takes far more fuel than landing on one. The report shows a route's return beside it.
- **A route is its ends and nothing between**: a leg through a waypoint is the route from its start to its end, the same as the direct leg, so that one jump made in two parts counts with the rest.
- **A leg from a stop to itself**, as when the player takes off and lands again at one station, or flies between two pads a 4.10 name can't tell apart, is a route like any other.
- **By ship**: a route's figures are for one ship's class, since each class has its own tanks and drives.
- **By the stops' keys**: a route is told apart by its stops' keys, so that the player's one trip has one figure (#192). A stop's key is the key of the place the store of places says its raw name stands for, else the raw name itself, as for a beacon, a nav point, or any name with no store (`docs/locations.md` "Stops Named by the Store"). So two entity names the store maps to one place make one route, with the legs of both. The mapping is used only while the legs are worked out, and nothing of it is stored (DATA-10). A route is shown by its first leg's raw names, which the store names as the rest.
- **The store can change a route's figures**: after a patch's `places update`, a name the store newly maps, or maps to another place, joins or leaves a route, as the median changes when new legs come in.

## A Contract

A contract is kept as it is taken and as it ends, with the faction that issued it wherever the game names it, so that its reward and costs can be credited to that faction.

| Field | What it holds |
|---|---|
| `state` | `taken`, `completed`, `failed`, `abandoned`, `ended` (an end of no known kind), `tracked` or `untracked` (5.0) |
| `contract` | The contract's ID where the source gives one, only to pair its records |
| `title` | The contract's title, as the game names it |
| `issuer` | The faction that issued it, as the game names it |
| `reward` | The reward in aUEC, where the source names it |
| `objectives` | On 5.0, the objectives done and their total |
| `source` | `log` or `telemetry` |

- **From `Game.log`**, on 4.10 and later: no `contract` record is written yet. The log gives, for each contract, its ID, its taking (`Contract Accepted`), its end and how it ended (`<EndMission>`: complete, fail, abandon or deactivate), and its definition (`InterSec_Bounty_Nyx_Hard`), which names the giver and often the difficulty. It gives no reward's amount, and its title is the game's text (`docs/game-log.md` "Contracts"). ADR 0022 decides, not yet built: a `taken` record at the first accept of a run of the game and an end record at `<EndMission>`, keyed by the ID, each with a `definition` field from which the giver and the difficulty are derived at load, and no title.
- **From the stream**, on 5.0: `actor.tracked_contract` gives the tracked contract only. A record is written when it appears (`tracked`), when its objectives done change, and when it goes (`untracked`). With no ID in the stream, its title and giver pair its records. The app looks for the fields `title`, `giver`, `objectives_done` and `objectives_total` by those names, which are not yet seen in a 5.0 stream (#45): a build that names them otherwise gives no `contract` record. The context's `contract` is the tracked contract's title and giver. A contract that goes with all its objectives done is taken as completed when derived.
- **The states** are `ContractStates` in the code.
- **Its key**: a contract's records are paired by its ID where the source gives one, else by its title and issuer. In the code that rule is `ContractKey`, and every place that pairs contracts goes through it. A cost from the stream, keyed by title, and a completion from the log, keyed by ID, would not pair; ADR 0022, not yet built, pairs them by matching the tracked contract's title to the log's accept in memory, so that the context names the contract by its ID.
- **An issuer** is kept as the game writes it. Nothing maps it to a faction of the app's own, so that a name the game changes is not lost.
- **With no issuer named**, a contract run's faction is unknown in the report ("A Contract's Faction", #44).

## The Runs

A run groups the entries of one activity, so that what it earned is set against what it cost. Runs are derived at each load, from the entries, the `contract` records and the labels, and never stored (DATA-10). Every watched entry has one place:

- **in a run**, as its earning or as one of its activity's costs;
- **a ship's running cost** ("Running Costs"), kept against the ship and counted against the run it falls in;
- **kept apart** ("Kept Apart"), as no activity's;
- **unplaced**, waiting for the player's answer ("The Question").

An unwatched entry has no place: it is shown as a change made while not recorded ("An Entry").

### The Activities

| Activity | Its earnings | Its costs | Its start | Its work ends |
|---|---|---|---|---|
| `contract` | The reward | A cost the contract asks for | Its `taken` or `tracked` record; else implied | Its reward, or its `failed`, `abandoned` or `ended` record |
| `trade` | A sale | A purchase of cargo | Its first purchase | Its last sale |
| `mining` | A sale of ore | A purchase for mining, and the refinery's fee | On 5.0 the first record with `mode` mining; else implied | The refinery's fee, or with none its last sale |
| `salvage` | A sale of salvage | A purchase for salvage | On 5.0 the first record with `mode` salvage; else implied | Its last sale |

- **An implied start** is the later of the session's `session.in_game` and the end of the work of the run before it in that session, of any activity, in the session of the run's first entry. On 4.10 no contract's taking is recorded yet (ADR 0022, not yet built), and no source marks the start of mining or salvage, so their hours run from there. Work done in an earlier session than the run's first entry is not seen.
- **The refinery's wait is not work**: a mining run's work ends at the refinery's fee, so that the hours the ore waits are not counted as mining.
- **A `mode` from 5.0** is taken as the game names it. Which of its values mean mining and salvage is #45's to confirm.

### How a Run Is Made

- **A contract** is a run of its own. With `contract` records, its earnings and costs are the entries the rules give that contract (paired by its ID, or by title and issuer). Without them, on 4.10, each reward ends a contract run, and a contract cost goes to the next reward's run in the same session.
- **Trade, mining and salvage** take their activity's entries in order, across sessions: a run takes costs, then earnings, and the first cost after an earning opens the next run of that activity. So a mining trip's costs go with the sale of its refined ore, sessions later. Runs of different activities can be at work at the same time.
- **A run is closed**, and counts in the measures, once it has an earning, or, for a contract, once it has ended. An earning that comes later, before the next run of its activity opens, joins it, and the figures follow at the next load.
- **An open run**, with costs and no earning yet, is shown with its costs so far and its age, and is in no measure.
- **The run's ship** is the ship the player piloted longest during its work ("Hours Flown"). A run with no piloting is under "no ship" in the report.
- **The code** is `LedgerEntries` (the entries) and `LedgerRuns` (their places and the runs), in `src/Quartermaster.Ledger/`. A run holds its entries, its start (and whether it is implied), the end of its work and whether it is closed. Its ship, its hours and the running costs counted against it are the measures' ("The Measures", "Running Costs").
- **A contract's costs** that name a contract in their context go to that contract's reward, and those that name none to the next reward of the session. A contract that ended with no reward takes its own costs and is closed by its `failed`, `abandoned` or `ended` record, and what no reward or end has taken is an open run.
- **The start from a `mode`** (5.0) is not used while the recorder writes no `mode` (#51), so every start of mining and salvage is implied.

### How an Entry Is Placed

Each watched entry is placed by the first of these that applies:

1. A label for this entry ("The Question").
2. The rules ("The Rules").
3. A label for its kind.
4. Otherwise it is unplaced.

A label for one entry comes first, so that the player can place an entry the rules or its kind would put elsewhere. The rules come before a label for a kind, so that a broad answer never overrides what the data shows.

- **The code**: an entry's place is the C# union `Placement(InRun, RunningCostOf, KeptApart, NotPlaced)`, one case for each place in "The Runs", each holding the entry and only its own fields: an entry in a run its activity, its part and its contract, a running cost its kind and its ship. The activity, the part and the kind are typed in memory (`RunActivity`, `RunPart`, `RunningCostKind`): closed classes whose every value carries the name the ledger's JSON and the reports write, so that no switch maps a value to its text, and a run's costs are the parts that are costs (`RunPart.IsCost`), not every part but its earning. The text is read where a label's JSON becomes a type, and written only where the report and the LLM's tools' results give it. `LedgerRuns` sorts the placed entries with a switch over the union, so that a new place is a compile error until it is handled, and the run set's lists are typed by their case. The places are derived from the records, which stay flat ("How the Format Changes").

### The Rules

The rules place only what the context shows. They are built from the first data ("What the First Data Showed"). Everything else is the player's to answer.

| Rule | Places | As |
|---|---|---|
| A credit while seated as `PILOT`, not landed | The entry | A contract's reward. On 4.10 the reward came in flight, and nothing else pays in flight |
| A debit while seated as `PILOT`, landed, inside an armistice zone | The entry | A running cost of that ship. Its kind is fuel when `mode` is refuel (5.0), and otherwise unknown (#43) |
| A credit within 10 s after a contract's `completed` record, or after it goes `untracked` with all its objectives done (5.0) | The entry | That contract's reward, ahead of the first rule |

## A Contract's Faction

A contract run is credited to the `issuer` of its `contract` records, as the game names it ("A Contract").

- **With no issuer named**, as for every contract on 4.10 (#44), its faction is unknown. The report shows such runs as "faction unknown", in the by-faction figures as a row of their own. They count in the activity's and the ship's figures as any other run.
- **The player is not asked** for a contract's faction, so that labelling stays to one answer per kind of entry and every faction shown is the game's own name (#50). A faction from a later source fills the history then, since the reward and its context are kept.

## Running Costs

What it costs to refuel, rearm and repair a ship: fuel, ammunition and repair, its kinds.

- **Told apart** from other spending by the rules ("The Rules") or by the player's label. On 4.10 the kind is not in the data (#43), so a running cost placed by the rules has the kind unknown until the player names it ("The Question"). The report shows unknown as a kind of its own.
- **Kept against the ship** in its context. A running cost paid on foot goes to the last ship the player piloted in that session, and with none to "no ship".
- **Counted against the run it falls in**, so that a run's profit is net of what it cost the ship:
  - the runs at work at its time, shared equally between them when there are several, as time two runs share is ("A Run's Hours", #49). The shares are whole aUEC: each run takes the whole part of the equal share, and the aUEC left over go one each to the first runs in time order, so that 100 aUEC over three runs is 34, 33 and 33, the shares add back to the cost exactly, and the split is the same at every load (`LedgerMeasures.Share`);
  - else the run whose work ended last, when the cost is paid at the first stop after that end: while landed at the next landing, before the next departure, in the same session. So the rearm and refuel at the return from a contract count against it, as in the first data;
  - else it falls between runs: it is kept against the ship only, and shown in the report as running costs outside runs.

## The Question

An entry the rules can't place is asked about by `quartermaster label` (`docs/app.md` "The Console Commands"), once for each kind of entry. The answer is a `label` record, which the loader applies as a rule.

- **A kind of entry** is the entries alike in these fields of their context: credit or debit, `seat`, `role`, `landed`, `armistice`, `monitored`, and on 5.0 `mode`. A field left out is part of the kind as unknown. The ship, the amount, the time and the place's names are not, so that one answer covers a kind wherever and in whichever ship it comes.
- **What is asked**: the kinds with unplaced entries, the one with the most first. For each, the kind in words ("a debit, on foot, inside an armistice zone"), and its entries, each with its local time, its amount, the ship and the stop's name ("The Ship's Fuel"). Text from the game is cleaned of control characters before it is printed (GAME-13).
- **First: are these all one thing?** Yes gives one answer for the kind. No asks about each entry in turn, and each answer is for that entry only, so that a kind that mixes things, such as a cargo purchase and a suit of armour bought at one terminal on 4.10, is not given one answer. A kind answered entry by entry is asked about again when a new entry of it comes.
- **The answers**, for a credit: the earning of an activity, or income kept apart. For a debit: a cost of an activity, the refinery's fee for mining, a running cost with its kind (fuel, ammunition, repair or unknown), or spending kept apart. Skipping leaves the entries unplaced.
- **Then the running costs of unknown kind**, after the unplaced entries: by stop, each charge in turn, answered for that entry only, since the charges at a stop are one kind to the context (#43). These may be skipped, and stay unknown.
- **The newest answer wins**: a later label for the same kind or the same entry, further down the file, replaces the earlier one. So the player changes an answer by answering again, and nothing is rewritten (DATA-10).
- **It applies to the past and the future alike**, since the runs are derived at each load: a label for a kind places every entry of that kind, recorded before it and after.

### A Label

A `label` record holds one answer. It has no `game`, `session` or `at`, since it comes from the player and not from the game. Its own fields:

| Field | What it holds |
|---|---|
| `for` | `kind` or `entry` |
| `entry` | For `entry`: the entry's time, the `time` of its later `balance` record |
| `amount` | For `entry`: the entry's amount, so that a label is never applied to another entry |
| `match` | For `kind`: the kind's fields as the entries' context has them, `credit` true or false, and each field left out where it is unknown |
| `place` | `run`, `running` or `apart` |
| `activity` | For `run`: `contract`, `trade`, `mining` or `salvage` |
| `part` | For `run`: `earning`, `cost`, or for mining `refining` |
| `cost` | For `running`: `fuel`, `ammunition`, `repair` or `unknown` |

A made-up label for a kind:

```json
{"kind":"label","format":1,"time":"2026-01-02T18:00:00.000Z","for":"kind","match":{"credit":true,"seat":"WALKING","armistice":"inside","monitored":"inside"},"place":"run","activity":"trade","part":"earning"}
```

- **Made in the ledger's code**, not the command's: `LedgerRecord.Label` builds the record from the player's answer and the entry or kind, with its time to the millisecond in UTC (`LedgerRecord.ToLedgerTime`, the same the recorder uses). `LedgerStops` groups the running costs of unknown kind into the stops they were charged at, for the command to ask about stop by stop: a charge is of the stop before it when both are of one session and one ship, at most ten minutes apart.
- **The kind's fields are fixed by the label's format**: a label of format 1 matches on the fields above. A field added to the kind gives `label` its next format, so that an older label still matches the entries it was given for.
- **A label for an entry no load finds**, by its time and amount, is not applied, and the report counts it.

## Kept Apart

Spending that is no activity's cost, such as buying armour, and income that is no activity's earning, such as money from another player. An entry is kept apart only by the player's label, since nothing in the context says so.

- **It is in no run** and no per-hour figure, and is no running cost.
- **The report shows its totals**, spent and received, over the same periods as the running costs ("Running Costs Over Time").

## The Measures

What `quartermaster report` shows, and what the LLM's tools ask of the ledger, worked out in code from the runs and the legs (`CLAUDE.md` "Ground Rules"). "Visits" serves `last_visit`, "Running Costs by Stop" `costs_by_stop`, "Earnings by Place" `earnings_by_place` and "A Day's Route" `day_route`. The code is `LedgerMeasures.Report`, a plain method that takes the ledger's records and the PC's time zone and gives typed results: each closed run's ship, hours, profit and rate, and for all time and each month the figures by activity, by ship and by contract faction, with the totals kept apart, and the runs and sessions it worked them from, so that the crew member's store takes one derivation (`docs/crew-member.md` "The Tables"). Runs that are open are in no figure. The console report prints these figures, and the overlay and the LLM's tools take them from the same method.

### A Run's Hours

- **A run's hours** are the session time over its work, from its start to the end of its work ("The Activities"). Only the time within sessions counts, from `session.in_game` to `session.end` or a cut-short session's last record. So a run that spans sessions counts the hours played and not the days between.
- **Gaps** in a session while the stream was down count, since the player was still playing.
- **Time two runs share** is shared equally between the runs at work then, so that each minute counts once (#49). Two contracts done together in an hour, each paying 10,000 aUEC, show 20,000 aUEC an hour each, which is what the hour earned. A mining run that shares time with a contract gets half of it, which its work span keeps small, since the span leaves out the wait for the refinery.
- **Time in no run's work** counts in no run.

### Hours Flown

The time the player pilots a ship and it is not landed: seated, with `role` `PILOT`, the ship's class known and `landed` false. Time while the stream is down is not counted, since the ship is not known then.

### aUEC per Hour

- **A run's profit** is its earnings, less its costs and the running costs counted against it.
- **Amounts are whole aUEC**: a profit, a running cost and every total of them, so that the parts of a total add back to it exactly. Only a rate, an amount over hours, is fractional, and the report rounds it to whole aUEC an hour.
- **A run's rate** is its profit over its hours. A run of less than a minute's work has no rate of its own, and still counts in the pooled rate.
- **By activity, by ship and by contract faction**: for each group, the pooled rate (the profit of its runs over their hours, so that a long run weighs more than a short one), the number of runs, and the spread.
- **The spread** is the runs' rates as their median and quartiles, so that a few odd runs don't skew it as a standard deviation would. With fewer than four runs, each run's rate is shown instead.
- **Over time**: all time, and each calendar month in the PC's local time, a run in the month of its last earning. The LLM's tools also ask for one day (`docs/voice.md` "The Ledger's Queries as Tools"): a run falls on the day of its last earning, as it falls in that month. `LedgerMeasures.Over` gives the figures of any one period, all time, a month or a day.
- **The calendar** is worked out in one place, `LocalCalendar` in `Quartermaster.Core`, so that the measures, the queries, the LLM's prompt and its number check agree on which day and month a moment falls in: `LocalDate` and `MonthOf` give a moment's local date and month, `InPeriod` says whether it falls in a period named as the measures name it (`all`, `2026-01` or `2026-01-31`), and `Days` cuts a span at the local midnights. It is in Core, not the ledger, since the voice project, which builds the prompt, references only Core.
- **A figure's digits** are written once too: hours and shares to a given number of decimal places by `Decimals.Fixed` in Core, which rounds the decimal a value reads as, half away from zero, so that the console report and the voice's figures (`docs/voice.md` "The Ledger's Queries as Tools") agree in their last digit. Their precisions differ by design: the report's shares to 0.1%, the voice's to a whole percent.

### Running Costs Over Time

- **For each ship**, by kind (fuel, ammunition, repair, unknown), all time and each calendar month in the PC's local time, a cost in the month it was paid. `LedgerRunningCosts.Over` gives one period the same way, a day included, for the LLM's tools.
- **Per hour flown**: a ship's running costs over its hours flown in the same period.
- **Beside its runs**: a ship's running costs counted against runs, and those outside runs, so that what a ship costs to keep shows beside what it earns. Each cost also names the runs it counts against, and the report shows a run's total beside its profit.
- **The code** is `LedgerRunningCosts`, which `LedgerMeasures.Report` calls. The runs each cost counts against are worked out once, by `LedgerMeasures.RunsAt`, and shared by the runs' profit and the ships' costs. The report holds each cost and, for all time and each month, each ship's costs by kind, hours flown and cost per hour flown. A ship with flown time and no costs is in it with a total of 0. A flight is split at each local midnight, so that a flight across the end of a day or a month counts in each, and a ship that was not flown has no cost per hour.

### Fuel Between Stops

- **By ship and route**, for each kind of fuel: the number of legs, and the fuel used as a share of the tank, as the median and quartiles across the legs flown, as for the runs' rates. With fewer than four legs, each leg's fuel used is shown instead. A route of a single leg is shown, since one leg is still what that trip took.
- **All legs flown** count, whichever game version they were flown on, so that a patch never empties the figures (#59). Fuel use seldom changes between patches, and the median corrects itself as new legs come in.
- **A route whose legs span game versions** is noted in the report, with the versions they were flown on, so that the player sees where a patch may have changed the fuel a trip takes. The version is a record's `game`, without its channel or build: `4.10` and `4.9` differ.
- **Beside the routes**: the unnamed legs, each with its ship, time and fuel used, and the other spoiled legs counted by reason ("What Spoils a Leg"). A reason's words are kept once, beside `LegSpoiler` (`LegSpoilers`, `reason.Words`: "refilled on the way", "cut short", "not watched", "ship changed", "flown as crew", "a stop with no name"), so that the report and the LLM's tools say a reason alike.
- **The order**: by ship, and within it each route followed by its return, so that the two are read together.
- **The code** is `LedgerLegs.Report`, a plain method that takes the ledger's records, and the mapping to the stops' keys where there is a store ("Routes"), and gives typed results: each leg, the figures by ship, route and kind, the unnamed legs and the counts of spoiled ones. The console report prints them, and the overlay and the LLM's tools take them from the same method.

### The Fuel a Leg Usually Takes

The derived reading (`docs/brief.md` "Derived Readings"): before a trip, the fuel the next leg usually takes in this ship, against what is in the tank. A front end shows it later. The overlay or the LLM asks it with what the game shows now: the ship's class, the stop the ship is at, the quantum target's destination, and the fuel in the tank.

- **The query** is `LedgerLegs.Usual`, which takes the ledger's records, the ship, the two stops' names, the fuel of each kind now and the mapping to the stops' keys, and draws on every leg of that ship between the two stops' keys ("Routes"), so that a target the store maps to the same place as another entity name finds both's legs. It gives, for each kind: the legs it is drawn from, the median fuel used, the most any of them used, and what would be left in the tank after each, below 0 when the tank would run dry. The code works out what is left, so that the caller adds nothing up (`CLAUDE.md` "Ground Rules"). A stop with no name gives no reading, and a ship and route with no leg that counts gives no kind.
- **All legs count**, whichever game version they were flown on, as in the report ("Fuel Between Stops").
- **From three legs**: with fewer than three legs of that ship and route, it gives the legs it has and no median, so that one odd trip is never said to be usual.
- **A kind with no reading now**, as the quantum fuel on 4.10, has no figure left in the tank, and its usual use is still given where legs have it.
- **On 4.10 the stop the ship is at** is named by the last jump's arrival, as a stop is ("A Stop's Name"). With none in the session, it is the route line's start (`TripNow.Start`), keyed through the store as a leg's start is, so that a first trip from a hangar has a figure. With neither, there is no reading.
- **What the game shows now** is `CurrentTrip`, in `Quartermaster.Ledger`, which follows the recorder's own input (`GameEvent`), fed beside the recorder in `App`: the ship's class while the player sits in it, and whether as its pilot; the stop, the destination of the target the last jump in this session arrived at; the quantum target's destination while one is set, until its arrival; the hydrogen and quantum fuel in the tank; and the name of the jurisdiction last entered, from `Game.log`'s line as the context takes it. A join, a leave, a quit and the game's start or stop forget it all, and the stream ending forgets the seat and the fuel. The game-state layer holds no name ("The Game-State Layer" in `docs/game.md`), so the names come from the same input as the legs', and a stop is named as a leg's is. `usual_fuel` and the place tools read it (`docs/voice.md` "The Ledger's Queries as Tools", "The Places as Tools").

### The Stop at a Time

What the measures below take as where something happened: on 4.10, the stop in effect at a time is the destination of the last `quantum` record with `arrived` before it in the same session, as a stop is named ("A Stop's Name"), so that a payment made on foot in a station counts at that station. Before the session's first arrival there is none. On 5.0 it is the `location` in the record's context. It is a raw name, mapped through the store of places only where it is shown or sent (`docs/locations.md` "Stops Named by the Store"). The code is one method, `LedgerLegs.StopAt`, shared by the measures below: it takes the records and gives the stop at any time asked, the session being that of the last record at or before it.

### Visits

What `last_visit` asks (`docs/voice.md` "The Ledger's Queries as Tools").

- **A visit** is a stop's arrival ("A Stop"): the landing or the quantum arrival that begins it, with the stop's name and the ship. A leg that was spoiled still arrives, so its arrival is a visit; a leg cut short has none.
- **The query** is `LedgerLegs.Visits`, which takes the records and a set of raw stop names (the entity names the store gives a place and every place under it), and gives the count of visits to any of them and the last one's time and ship. The names are compared as the game writes them, case ignored, as the store's entity names are.
- **The caller**, `LedgerQueries.LastVisitAsync`, finds the place in the store, gathers the entity names of it and of every place under it (`PlaceIndex.Within`), and turns the time into the PC's local date and the days since, with no time of day (`docs/voice.md` "The Allow-List").

### Running Costs by Stop

What `costs_by_stop` asks (`docs/voice.md` "The Ledger's Queries as Tools").

- **Each running cost** ("Running Costs") is placed at the stop at its time ("The Stop at a Time"); one paid before the session's first arrival is at "no stop".
- **By the stop's key**, as the routes are ("Routes"): two entity names the store of places maps to one place are one stop, shown by the raw name of its first payment.
- **By stop and kind**, over a period (all time, a calendar month or a day in the PC's local time, a cost in the month or on the day it was paid): the payments, their total, the median payment, and the time of the last. A kind may be one of fuel, repair and ammunition, or all of them with unknown.
- **The unknown** are counted at each stop beside the kind asked for, since on 4.10 the rules can't tell the kinds apart until the player labels them.
- **What it is**: the amounts the player paid, each a whole refill, repair or rearm as the game charged it. The ledger holds no amount of fuel bought, so it gives no price per unit, and it is never the market's price.
- **The code** is `LedgerRunningCosts.ByStop`, which takes the records, the costs `LedgerMeasures.Report` places, the period, the kind (or none for every kind together) and the mapping to the stops' keys, and gives each stop's payments, total, median and last time, the most paid first. `LedgerQueries` calls it once for the kind asked and once for unknown, and counts the unknown at the stops the first gave.

### Earnings by Place

What `earnings_by_place` asks (`docs/voice.md` "The Ledger's Queries as Tools").

- **A closed run belongs** to the stop in effect at the end of its work ("The Activities", "The Stop at a Time"): where a trade's goods were sold, a mining run's refined ore was sold, or a contract's reward was paid. That is where the money came in, which is the place the player asks about; the stops it flew through on the way are left out, since splitting a run's profit between them would be a figure the ledger can't stand behind.
- **By stop**, over a period, all time, a month or a day, a run in it as in "aUEC per Hour": each stop's runs, profit, hours and pooled rate, as "aUEC per Hour" works them out for a group, with the spread from four runs. A run with no stop at its end is in the group "no stop". The stops are told apart by their keys, as the routes are ("Routes"), and a stop is shown by the raw name of the run whose work ended there first.
- **By body**: the caller sums the groups by stop through the store of places, each stop to the planet or moon it is on or around (`PlaceIndex.BodyOf`), with the pooled rate from the sums and no spread. A stop the store doesn't know, or one around no planet or moon, stays a group of its own.
- **The code** is `LedgerMeasures.ByStop`, which takes the records, the report `LedgerMeasures.Report` gave for them, the period and the mapping to the stops' keys, and gives each stop's group of runs, the largest profit first. `LedgerQueries` sums the groups by body.

### A Day's Route

What `day_route` asks (`docs/voice.md` "The Ledger's Queries as Tools").

- **The legs** whose departure falls on a calendar day in the PC's local time, in the order flown, whatever their sessions: each with its ship, its two stops' names (none for an unnamed stop), and its hydrogen used, or its reason when spoiled ("What Spoils a Leg"), as `LedgerLegs.Report` derives them.
- **A leg in flight**, with no arrival yet, is left out until it arrives.
- **The code** is `LedgerLegs.Day`, which takes the report `LedgerLegs.Report` gave, the day and the PC's time zone: a filter on the report's legs, so that the day's legs and the report's are one derivation. `LedgerQueries` names the stops through the store, and gives a spoiled leg's reason instead of its fuel.

## Recomputing

A changed rule, a new label or a changed answer recomputes the whole history at the next load, from the raw events and the labels. So does a changed rule for the stops, the legs or what spoils one: every leg is derived again from the `landing`, `quantum`, `fuel` and other records, and no leg is ever stored or named by a label. Nothing derived is stored, so nothing has to be migrated. A label names an entry or a kind of entry, never a run, so that a run the new rule draws differently leaves no label pointing at nothing.

- **It stays cheap as the ledger grows**: every derivation is linear or close to it in the ledger's size, a walk over the records in time order or a binary search, never a scan of every record or run for each one. So the runs, the hours and the running costs are worked out in passes that keep the runs at work as they go, the landings are indexed by session, and the contract marks are kept sorted. `LedgerScaleTests` runs a ledger of a few thousand records through the report. The read itself takes the file in pooled chunks and parses each line once (`docs/app.md` "The Ledger's File").

## Crashes and Gaps

- **The app or the PC stops** without writing its last batch: at most that batch is lost, and at most one torn record, which the next load sets aside (DATA-9; `docs/app.md` "Shutting Down"). The session it was in has no end and is cut short when derived.
- **The app starts again while the game runs**: it writes `app.start`. The log is read again from its start (`docs/game-log.md` "Tailing"), so at its start the recorder reads the ledger once, and keeps the newest session and the time of the newest record the log writes (`session.*`, `zone`, `quantum` and `ship.called`). A session the ledger left open is taken up again when its `game.start` is within 10 seconds of the running game's process start, so that it belongs to this run. A log line at or before that time is not written again, so nothing is doubled. Records from telemetry don't count towards that time, since one can be newer than a log line not yet read when the app stopped, which would then be skipped. A line after that time but before `app.start`, lost in the crash, is written without its `at`.
- **The game crashes**: `<SystemQuit>` never comes, so the game's stop writes `session.end` with `game_stopped` and `game.stop` with `quit` false.
- **The app stops while the game runs**, by Quit or the end of the Windows session: it writes `app.stop`, so that a session cut short by a shutdown is told apart from one the player left. It is the run's last record: the frames read before it, and the stream's end, are written first, and nothing is taken after it.
- **The telemetry connection is lost**: `telemetry` with `down`, and `up` when it answers again (GAME-7). Meanwhile the ship's fields are unknown and left out. The first balance after `up` is recorded, and a change across the gap is an unwatched entry ("An Entry").
- **The balance when the app first connects** differs from the last one in the ledger when the balance changed while the app was not watching: in another session, on another PC, or between sessions. It is an unwatched entry, from the last record to this one.

## What the Recorder Takes From the Game

The recorder takes the game only through its own input, `GameEvent`: a C# union of cases in the ledger's own types (ADR 0010). The adapters of `LedgerInput`, in `App`, translate each source into a case (`docs/app.md` "The Wiring"), so that `Ledger` depends on no source, and a source that changes, as telemetry will on 5.0, changes only its adapter.

| Case | What it says | From |
|---|---|---|
| `GameStarted` | The process started: when, the install's channel, and the executable's version | The detection's `Changed`, with the version read from the file |
| `GameStopped` | The process is gone | The detection's `Changed` |
| `BuildNamed` | The game's build | The log's first line |
| `ServerJoined`, `InUniverse`, `ServerLeft`, `GameQuit` | The join, the loading screen's close with the spawn, the leave and the quit, each with its line's time | `Game.log` |
| `ArmisticeCrossed`, `MonitoredCrossed` | An armistice zone or monitored space entered or left | The log's zone notifications |
| `JurisdictionEntered` | A jurisdiction entered, with its name | The log's zone notifications |
| `QuantumTargeted` | A quantum target with its destination, which the layer's `quantum_drive` signal does not keep | `Game.log` |
| `RouteCalculated` | A route's start, as the starmap names it: `CurrentTrip` follows it (`docs/locations.md` "Where the Player Is"), and the recorder writes it as the `start` of the target it follows ("The Context") | `Game.log` |
| `QuantumArrived` | A jump's arrival, which names no place | `Game.log` |
| `ShipCalled` | A ship called to a hangar or pad | `Game.log` |
| `ShipFacts` | The movement state's own name, `crew_role`, `class_name`, `is_landed` and the power, as values and not as the layer's states | Each frame that changed them (`TelemetryFeed`) |
| `ContractTracked` | The tracked contract, or none | The same frame, on a build that sends one |
| `StreamChanged` | The stream answered, or ended | `TelemetryConnection` |
| `BalanceRead`, `FuelRead` | The balance, the hydrogen or the quantum fuel, or that it turned unknown | The layer's readings `balance`, `hydrogen_fuel` and `quantum_fuel`, which the adapter subscribes to |

- **One method**, `Recorder.Take`, with a switch expression over the union, so that a case the union gains is a compile error until the recorder handles it. Every case but `GameStarted` is ignored while the game is not running.
- **A case of its own for each event**, with only its own fields, so that no switch maps a tag to a zone, a phase or a jump with a default arm: `LogContext.Cross` has one overload for each crossing.
- **The recorder's parts**: `Recorder` holds the run and the session, stamps each record with the game's version, the session and its context, and holds a target for its route line ("The Context"). It hands the rest to a part each, none of which knows a clock or the scheduler, so that each is tested on its own:
  - `LogContext`: the zones, the destination and the last route line from the log ("The Context").
  - `LandingDebounce`: `is_landed` as it has held, and the stops it confirms ("The Ship's Fuel").
  - `RefillWatch`, one for each fuel: the rises that are refills ("The Ship's Fuel").
- **The job** `Ledger stops` asks the debounce and the refill watches to confirm, once a second, and is on only while one of them waits.
- **A frame's order**: its `ShipFacts` come before its `ContractTracked`, so that a contract's record has the ship it was tracked in.
- **The balance** is published at every change, with no limit of 4 a second (`docs/telemetry.md` "Readings"), so that the ledger holds it whole.
- **Not taken yet**, on 5.0 (#51): `actor.location` and `vehicle.state.quantum_travel.state`. Each becomes a case, or a field of one, translated by the telemetry's adapter.

## What the First Data Showed

One recorded session on 4.10 LIVE (#15): about half an hour, with a contract to rescue a ship's crew, done at the contract's location, then a quantum jump to a station and a rearm and a refuel there. The design read its summary and the developer's notes, never the recording. What it showed, with no figure from it:

- **No balance change had a parsed log line that explains it.** Of the four, one was the contract's reward and three the costs at the return. Whether an unparsed line explains any of them is not known, since the summary counts the lines of no known kind and never lists them (#41).
- **The reward came at the contract's end, in flight**, seconds after the quantum target for the return was set and minutes before the arrival, outside an armistice zone. So a reward is credited where the contract ends, not at a station.
- **Taking the contract cost nothing**, so no balance change marks it, and no parsed line did either. On 4.10 a contract's run has no recorded start until the log's contract lines are known (#41).
- **The costs came after the reward**, on the pad at the return, within seconds of each other and with the same context: seated, the same ship, the same zones, and nothing else changing. A rearm and two fuel charges, whose kinds the data does not tell apart, nor which fuel each charge was for (#43).
- **A contract's faction** was seen in the game's own screens only. Nothing parsed named it (#44).
- **A stop can be told from the data, but not named by the zones.** The armistice notifications came at the stations, entering and leaving, and flickered in and out within a second on the approach. They name no place. The quantum target's destination and the spawn place do. The contract's location was reached and left without landing, so not every stop is a landing. Landings were not in the summary, so the `landing` rule was not checked here; `is_landed` was seen on LIVE before (`docs/telemetry.md`).
- **A refill could not be seen.** The hydrogen reading fell to 0 on the pad before the fuel was paid for, and stayed there through both charges, most likely as the ship powered down. The quantum fuel was never sent (#42).
- **The ship's class came seconds after the player sat down**, as `docs/telemetry.md` says, and the movement state changed four times between states the summary shows only as on foot: it took a value the app doesn't name, or went missing, away from the ship. So the recorder keeps the state as the game names it.
- **Every phase line matched**, and so did the zone, ship-call and quantum lines (#37).

What the gaps mean:

- **For the runs**: on 4.10 a contract run is marked only by its reward, so its start is implied, and the running costs come at the next stop, after the reward, so they count against the run whose work ended last ("The Activities", "Running Costs"). A recorded taking waits on #41, and fuel told from ammunition on #43.
- **For the legs**: on 4.10 a stop is a landing or a quantum arrival where the ship stays, named by the jump's destination, and the fuel is the hydrogen alone, read before the power goes off (#42). The contract's location, reached and left without landing, is a stop in space ("A Stop"). The first departure of a session has no name (#58).
