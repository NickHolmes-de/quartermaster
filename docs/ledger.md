# The Ledger

The record of what play earns, what it costs and what it uses (`docs/brief.md` "The Ledger"): the raw events the recorder keeps, how they are stored and how their format changes, and the entries, the fuel, the contracts and the sessions derived from them. The decision to keep them as JSON lines is ADR 0009. Where the file lives and how it is shared is `docs/app.md` "Where Its Files Live" and "The Ledger's File". The rules that group entries into runs, the running costs and the reports' measures are #18's to add here, and the legs and the fuel report #28's.

## The Principles

- **Raw events, append-only.** The ledger keeps what the game said, as it changed, and nothing worked out from it. Entries, stops, refills and sessions are derived in code at each load and never stored, so that a better rule recomputes the whole history (DATA-10).
- **Record wide**: every field a planned report needs is kept from the first session, even where the report waits for better data, since what was never recorded can't be recomputed.
- **Only what a feature uses**: each field kept is named below with the feature it is for (DATA-3), and nothing about who played is kept ("What Is Never Kept").
- **Each record stands alone**: a record made in play carries the whole context of its moment, so that a torn neighbour loses nothing but itself, and a rule never has to replay the file to know where the player was.
- **Unknown is never a value**: a field the recorder doesn't know is left out of the record, never written as 0, false or an empty string. A field left out means "not known", unlike in the telemetry stream, where it means the default (`docs/telemetry.md` "What the Stream Holds").
- **Nothing guessed** (GAME-10): a telemetry value or a `Game.log` line the app doesn't recognise is not turned into a record.

## The File

`ledger.jsonl` in the app's folder: one JSON object a line, in UTF-8, each line ending with a line break. It is only appended to and read whole (ADR 0009, `docs/app.md` "The Ledger's File").

Every record has these fields, first and in this order, so that a line reads well in an editor:

| Field | What it holds |
|---|---|
| `kind` | What the record is ("The Raw Events"). |
| `format` | The format of this kind of record, from 1 ("How the Format Changes"). |
| `time` | When it happened, in UTC with milliseconds (`2026-01-01T12:00:45.000Z`). |
| `game` | The game's version it came from (DATA-12), as `<channel> <version>`. |
| `session` | The session it belongs to: the time of the session's join ("A Session"). Left out outside a session. |
| `at` | The context at that moment ("The Context"). Left out outside a session. |

A made-up record:

```json
{"kind":"balance","format":1,"time":"2026-01-01T12:27:00.900Z","game":"LIVE 4.10.0.1","session":"2026-01-01T12:00:45.000Z","value":125000,"at":{"seat":"SEATED","role":"PILOT","ship":"AEGS_Example","landed":false,"power":true,"hydrogen":0.72,"armistice":"outside","monitored":"inside","destination":"Example Station"}}
```

- **The time** of a record from `Game.log` is its line's time. A record from telemetry takes the time the app read the frame, since 4.10's frames carry no time. Both are the PC's clock, so they agree to well within a second.
- **The game's version** is the version in `StarCitizen.exe`'s version resource, read from the file the game detection found (never from the process), with the channel: `LIVE 4.10.0.1` in the made-up record. When the file's version can't be read, it is `build <n>` from the first line of `Game.log` (`docs/game-log.md` "The File"), and the channel alone until the recorder reads that line (#46). `game.start` keeps both.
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
| `game.stop` | The game's process is gone | `quit`: true when `<SystemQuit>` came first, false when the game ended without it, most likely a crash; left out until the recorder reads `<SystemQuit>` (#46) |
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
| `label` | The player answers a question in `quartermaster label` | #18 designs them |

## The Context

The `at` of every record made within a session: what the player was doing at that moment, from the game-state layer and the recorder's own state. Each field is left out while it is not known.

| Field | Source | Used for |
|---|---|---|
| `seat` | `actor.state.locomotion`, as the game names it | An entry's context, seated or on foot; which ship a reading belongs to |
| `role` | `actor.state.crew_role`, while seated | Telling the player's piloting from crewing another's ship, for the runs and running costs (#18) |
| `ship` | `vehicle.state.class_name`, while the `vehicle` part is sent | By ship: aUEC per hour, running costs, legs |
| `landed` | `vehicle.state.flight.state.is_landed`, held for 2 s | Stops: departures and arrivals |
| `power` | `vehicle.state.power.powerplants` | Whether a fuel reading is one ("The Ship's Fuel") |
| `hydrogen`, `quantum` | `vehicle.state.flight.instruments.hydrogen_fuel`, `.quantum_fuel` | The fuel at stops and refills, for legs and refills |
| `armistice`, `monitored` | The log's zone notifications (`docs/game-log.md` "Zones"); on 5.0, `actor.location.armistice_zone` for `armistice` | An entry's zone; stops |
| `jurisdiction` | The name in the log's `Entered <name> Jurisdiction`; on 5.0, `actor.location.jurisdiction` | Naming a stop on 4.10 |
| `destination` | The last quantum target's destination, from the log, until the next target or the session's end | Naming a stop on 4.10: the place a jump arrived at |
| `mode`, 5.0 | `actor.operator_mode`, as the game names it | An entry's activity (mining, salvage, refuel) |
| `location`, 5.0 | `actor.location.hierarchy[]`, the names from the system down | Stops, and an entry's location |
| `contract`, 5.0 | `actor.tracked_contract`: its title and giver | An entry's contract, and its faction |

- **Telemetry first** (ADR 0003): where both the stream and the log give a field, as `armistice` on 5.0, the stream's value is taken while it is sent.
- **The ship's fields** (`ship`, `role`, `landed`, `power`, the fuels) are left out while the player is on foot, since the stream doesn't show the ship then (`docs/telemetry.md` "What the Stream Does Not Show").
- **The zones** are unknown at each join until the first notification (`docs/game-log.md` "Zones"), and are then kept until the session ends.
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
- **The context** on 4.10: the session, seated or on foot, the ship's class and role, landed or not, and the zones. On 5.0 it adds the operator mode, the location and the tracked contract. Every field of `at` is there for the run rules (#18).
- **A watched entry** comes from two records within one stream's run: no `telemetry` down, `app.stop`, `app.start` or game stop between them. Only these count in the runs and the per-hour figures.
- **An unwatched entry** spans a gap: the balance changed while the app was not watching. Its time is the span from the earlier record to the later, and it has no context. It is shown in the report as a change made while not recorded, and placed in no run, since nothing says what it was for.
- **The first balance in the ledger** is no entry, only the start.
- **The balance is kept whole**, not only its changes, so that an unwatched change is found at all, and so that the entries can be worked out again from the values.
- **Every change is recorded**: two changes a fraction of a second apart are two records, so the balance is not held back by the readings' gate (`docs/telemetry.md` "Readings").

## The Ship's Fuel

Hydrogen and quantum, each a fraction of the tank, kept in the `at` of every record made while seated, and so at each departure, arrival and refill.

- **Which ship**: a reading belongs to the ship the player is seated in, named by its class (`ship`). Two ships of one class are one ship in the reports, since the instance name that would tell them apart is not kept ("What Is Never Kept"), and a player seldom keeps two of a class.
- **A departure and an arrival** are a `landing` record: `landed` turns false for a departure and true for an arrival. The flag must hold for 2 s before it counts, since `is_landed` flickers for one frame at touchdown (`docs/telemetry.md` "Quirks seen"). A stop without landing, such as a quantum arrival in space, is a `quantum` record with `arrived`; whether it ends a leg is #28's.
- **A refill** is a `fuel` record: while landed, a fuel reading rose by 0.02 or more, and is written once it has not risen for 5 s, so that it holds the level after the refill. The debit for it is its own `balance` record.
- **A reading is not always a reading.** A missing field is 0 in the stream, so:
  - a fuel the stream has not sent with a value above 0 since the player sat down is left out, not 0. On 4.10 the quantum fuel is never sent, so it is always left out;
  - a 0 while the ship's power is off is taken as no reading when derived, since the field may go missing with the power (#42). The raw 0 is still kept, with the power beside it, so that the rule can change.
- **The stop's name** on 4.10 is what the context has: the `destination` of the jump that arrived, the `jurisdiction`, and the session's `spawn`. The zone notifications name no place. On 5.0 it is the `location`.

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

- **From `Game.log`**, on 4.10 and later: the lines that carry a contract are not known yet (#41), so on 4.10 no `contract` record is written until a parser for them is added. The record is what that parser fills.
- **From the stream**, on 5.0: `actor.tracked_contract` gives the tracked contract only. A record is written when it appears (`tracked`), when its objectives done change, and when it goes (`untracked`). With no ID in the stream, its title and giver pair its records. A contract that goes with all its objectives done is taken as completed when derived.
- **An issuer** is kept as the game writes it. Nothing maps it to a faction of the app's own, so that a name the game changes is not lost.
- **With no issuer named**, a contract run's faction is unknown in the report (#44).

## Crashes and Gaps

- **The app or the PC stops** without writing its last batch: at most that batch is lost, and at most one torn record, which the next load sets aside (DATA-9; `docs/app.md` "Shutting Down"). The session it was in has no end and is cut short when derived.
- **The app starts again while the game runs**: it writes `app.start`. The log is read again from its start (`docs/game-log.md` "Tailing"), so at its start the recorder reads the ledger once, and keeps the newest session and the time of the newest session record in it. A session the ledger left open is taken up again when its `game.start` is within 10 seconds of the running game's process start, so that it belongs to this run. A log line at or before that time is not written again, so nothing is doubled. A line after it but before `app.start`, lost in the crash, is written without its `at`.
- **The game crashes**: `<SystemQuit>` never comes, so the game's stop writes `session.end` with `game_stopped` and `game.stop` with `quit` false.
- **The app stops while the game runs**, by Quit or the end of the Windows session: it writes `app.stop`, so that a session cut short by a shutdown is told apart from one the player left.
- **The telemetry connection is lost**: `telemetry` with `down`, and `up` when it answers again (GAME-7). Meanwhile the ship's fields are unknown and left out. The first balance after `up` is recorded, and a change across the gap is an unwatched entry ("An Entry").
- **The balance when the app first connects** differs from the last one in the ledger when the balance changed while the app was not watching: in another session, on another PC, or between sessions. It is an unwatched entry, from the last record to this one.

## What the Recorder Takes From the Game

The recorder (#17) is fed by the game-state layer and the sources (`docs/app.md` "The Wiring"). What it needs that they don't give yet:

- **The readings** `quantum_fuel`, added to `docs/telemetry.md`'s table, and `balance` (`actor.state.uec_balance`), published at every change with no limit of 4 a second.
- **From the stream**, as values and not as the layer's states: the movement state's own name, `crew_role`, `class_name` and `is_landed`; on 5.0, `actor.location`, `actor.tracked_contract` and `vehicle.state.quantum_travel.state`.
- **From the log**, as events with their line's time: the first line's build, the join, the loading screen's place, the leave and the quit, the ship call, the zone notifications with a jurisdiction's name, and the quantum target with its destination, which the layer's `quantum_drive` signal does not keep.
- **The executable's version**, read from the file at the game's start.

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

- **For the runs** (#18): on 4.10 a contract run is marked only by its reward, and the running costs come at the next stop, after the reward. The rules that pair a contract's costs with its reward can't rely on a recorded taking until #41, nor tell fuel from ammunition until #43.
- **For the legs** (#28): on 4.10 a stop is a landing or a quantum arrival, named by the jump's destination, and the fuel is the hydrogen alone, read before the power goes off (#42).
