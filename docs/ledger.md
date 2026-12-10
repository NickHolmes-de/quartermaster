# The Ledger

The record of what play earns, what it costs and what it uses (`docs/brief.md` "The Ledger"): the raw events the recorder keeps, how they are stored and how their format changes, the sessions and entries derived from them, and crashes and gaps. Why they are kept as JSON lines is "The File". The code is in `src/Backend/Mags.Ledger/`, a project that references only `Mags.Core` and no source of the game's (`docs/app-wiring.md` "The Projects"). Where the file lives and how it is shared is `docs/app-files.md` "Where Its Files Live" and "The Ledger's File".

Its parts are documents of their own, so that a task reads only what it needs: the ship's fuel, the stops and the legs between them in `docs/ledger-legs.md`; a contract, the runs, a contract's faction, running costs, the question and spending kept apart in `docs/ledger-runs.md`; the reports' measures and recomputing in `docs/ledger-measures.md`; and what the recorder takes from the game, with what the first data showed, in `docs/ledger-recorder.md`.

## The Principles

- **Raw events, append-only.** The ledger keeps what the game said, as it changed, and nothing worked out from it. Entries, stops, refills and sessions are derived in code at each load and never stored, so that a better rule recomputes the whole history (DATA-10).
- **Record wide**: every field a planned report needs is kept from the first session, even where the report waits for better data, since what was never recorded can't be recomputed.
- **Only what a feature uses**: each field kept is named below with the feature it is for (DATA-3), and nothing about who played is kept ("What Is Never Kept").
- **Each record stands alone**: a record made in play carries the whole context of its moment, so that a torn neighbour loses nothing but itself, and a rule never has to replay the file to know where the player was.
- **Unknown is never a value**: a field the recorder doesn't know is left out of the record, never written as 0, false or an empty string. A field left out means "not known", unlike in the telemetry stream, where it means the default (`docs/telemetry-stream.md` "What the Stream Holds").
- **Nothing guessed** (GAME-10): a telemetry value or a `Game.log` line the app doesn't recognise is not turned into a record.

## The File

`ledger.jsonl` in the app's folder: one JSON object a line, in UTF-8, each line ending with a line break. It is only appended to and read whole (`docs/app-files.md` "The Ledger's File").

- **The order written** is the file's order, and not quite the order of time: a `landing` or `fuel` record is written seconds after its time, once it has been confirmed ("The Ship's Fuel" in `docs/ledger-legs.md`). The file stays as it was written.
- **The load puts the records in time order**, once, with records of one time in the order written (`LedgerFile.Parse`), so that every derivation walks them in the same order and none sorts them again.

Every record has these fields, first and in this order, so that a line reads well in an editor:

| Field | What it holds |
|---|---|
| `kind` | What the record is ("The Raw Events"). |
| `format` | The format of this kind of record, from 1 ("How the Format Changes"). |
| `time` | When it happened, in UTC with milliseconds (`2026-01-01T12:00:45.000Z`). |
| `game` | The game's version it came from (DATA-12), as `<channel> <version>`. Left out of a `label`, which comes from the player ("A Label" in `docs/ledger-runs.md`). |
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
- **Size**: about 400 bytes a record and under 200 records a session, so a year of daily play is a few tens of megabytes, which loads in well under a second. Fuel is kept at stops and refills, not at every change of the reading, so that the file stays small enough to load whole ("The Ship's Fuel" in `docs/ledger-legs.md`).
- **JSON lines, not a database**, so that the file needs nothing .NET lacks, the player can read it in any editor, and a torn last line after a crash loses only itself (DATA-9). At its size, loading it whole costs less than a database's queries would save. A database is reconsidered only once loading takes noticeable time or the rate the game's data is written calls for one; a move would migrate the file, which "How the Format Changes" forbids, so it would get an ADR of its own.

## How the Format Changes

The file is never migrated: every record stays as it was written, and the loader reads them all.

- **A field added** to a kind keeps its format. Older records lack it, which reads as "not known", so a field can be added at any time without a new format.
- **A field changed** in its meaning, its unit or its values, or removed, gives the kind its next format. The writer writes only the newest format. The loader keeps a type for every format ever written, and reads each with its own, for as long as the app reads a ledger.
- **A new kind** takes a new name. A name, of a kind or of a field, is never reused for another meaning.
- **A record the loader can't read**, torn or of a kind or format it doesn't know, as when an older app reads a newer ledger, is set aside and counted (DATA-9). It stays in the file as it is.
- **A changed rule** changes no record: the derived entries, sessions, runs and reports are worked out again at each load, so the whole history follows the new rule at once.

## The Raw Events

The recorder takes the game only through its own input, `GameEvent`, a C# union in the ledger's own types, so that `Ledger` depends on no source, and a source that changes, as telemetry will on 5.0, changes only its adapter in `App` (`docs/app-wiring.md` "The Wiring"). Its cases are `docs/ledger-recorder.md` "What the Recorder Takes From the Game".

- **The readings come through it too**: the adapter subscribes to the game-state layer's balance and fuels and passes them on as cases, so that `Ledger` uses only its own types.
- **The recorder's `switch` over it is exhaustive**, so that a new case is a compile error until the recorder handles it. Its tests feed it cases, with no log, feed or detection.
- **Events and named facts are not put in the game-state layer**, whose trust rules are made for signals that several sources report and fit one-off events badly (`docs/game.md` "The Game-State Layer", "State only").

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
| `landing` | The ship has been landed, or not, for 2 s ("The Ship's Fuel" in `docs/ledger-legs.md`) | none |
| `power` | The ship's power turns on or off | none |
| `fuel` | A refill has settled ("The Ship's Fuel" in `docs/ledger-legs.md`) | `why`: `refill` |
| `zone` | A zone notification from the log | `zone`: `armistice`, `monitored` or `jurisdiction` |
| `quantum` | A quantum target is set or reached (the log); on 5.0, each change of the quantum travel's state | `state`: `targeted`, `arrived`, or the 5.0 state; `destination` when the source names it |
| `contract` | A contract is taken or ended (the log), or tracked (5.0's stream) ("A Contract" in `docs/ledger-runs.md`) | see "A Contract" in `docs/ledger-runs.md` |
| `label` | The player answers a question in `mags label` | see "A Label" in `docs/ledger-runs.md` |
| `purchase` | A shop's purchase is confirmed (the log) | see "The Log's Other Records" |
| `blueprint` | A blueprint is received (the log) | see "The Log's Other Records" |
| `ship.lost` | The player's own ship is destroyed (the log) | see "The Log's Other Records" |
| `kill` | A ship the player destroyed (the log) | see "The Log's Other Records" |
| `claim` | A claim is confirmed (the log) | none |

## The Log's Other Records

The lines #370 took from `Game.log` (`docs/game-log.md` "The Crew Member's Lines"), each a record of its own with the fields below besides those every record has. Each value is read only from its named place in its line and checked there, so that a record holds nothing the parser did not check. The recorder writes them ("What the Recorder Takes From the Game" in `docs/ledger-recorder.md`).

| Kind | Field | What it holds | What it is for (DATA-3) |
|---|---|---|---|
| `purchase` | `shop` | The shop's internal name (`shopName`), as the game writes it | Where the player bought it: `purchases` (`docs/crew-member-query.md` "The Views") |
| | `item` | The item's class name (`itemName`), which names its record in the archive | What the player bought: `purchases`, and the items held (`has`, `docs/crew-member-store.md` "The Tables") |
| | `quantity` | How many, a whole number | The same |
| | `client_price` | The price the client sent (`client_price`), as the decimal the game wrote, unit's or whole purchase's not known | Its price, worked out at load ("A Purchase's Price") |
| `blueprint` | `item` | The item's display name, as the notification gives it | The blueprints held (`has`), seen while the app runs |
| `ship.lost` | `class` | The ship's class (`class '<class>'`), as the stream names a ship | What a loss cost (`docs/ledger-measures.md` "What a Loss Cost") |
| | `reason` | The reason, as the game names it (`Combat`, `Collision`, `SelfDestruct`, `BoundaryViolation`, `ShipItemCritical`), only of letters | Why the ship was lost: `losses` |
| `kill` | `class` | The class of the ship the player destroyed | A run's kills: `runs`' `kill_count` |

- **A record from the log** carries the context of its moment, as every record does, so that a purchase knows the stop and a loss the ship the player sat in.
- **The claim** has no field: the log names no ship and no price. Its record marks the debit beside it as the claim's ("The Claim's Debit" in `docs/ledger-runs.md`).
- **The ship's class** is a field of its own and not the context's `ship`, since a ship can be destroyed while the player is not in it.
- **A ship lost or a kill** is told by the parser, from the player's own ID held in memory (`docs/game-log.md` "The Crew Member's Lines"): a line whose owner is the player is a `ship.lost`, whatever its killer, so that a self-destruct or a collision is a loss and never a kill; else a line whose killer is the player is a `kill`; any other line writes nothing. The record holds neither ID.
- **The crime stat raised, bleeding and incapacitated** are not records ("What Is Never Kept").

### A Purchase's Price

`client_price` is kept as the game wrote it, and the price is worked out at each load, never written, so that a better rule recomputes the whole history (DATA-10).

- **Beside it**: the watched debit entries of the same session from 5 s before the record to 10 s after it, that no earlier purchase and no claim took ("The Claim's Debit" in `docs/ledger-runs.md`), in time order. The record's time is the confirmation's, and the debit may come as the request goes, a moment before. Purchases are paired in time order.
- **Its match**: a debit's amount, as a positive figure, against `client_price` and `client_price` times the quantity, each rounded to whole aUEC; a match is within 1 aUEC, since the game rounds. The first debit beside it that a reading matches is its price, so that an unrelated debit just before, as a fuel charge, doesn't hide the purchase's own. The reading that matches says which the price is; with a quantity of 1 the two are one.
- **The price** is the debit's amount when a reading matches, as the whole purchase's. With no debit beside it, or none that matches, the purchase has no price: shown as not known, never as `client_price`.
- **The entry** stays where "How an Entry Is Placed" (`docs/ledger-runs.md`) places it: a purchase names what was bought, never which activity it was for.
- **The code**: `LedgerPurchases.Derive`, in `src/Backend/Mags.Ledger/`, beside `LedgerEntries`, which takes the records and the entries and gives each purchase (`LedgerPurchase`) with its price or none. It takes the claims' debits first (`LedgerPurchases.ClaimDebits`), so that a debit a claim took is never a price.

## The Context

The `at` of every record made within a session: what the player was doing at that moment, from the recorder's input ("What the Recorder Takes From the Game" in `docs/ledger-recorder.md`) and its own state. The Source column names where in the game each field comes from, before an adapter translates it. Each field is left out while it is not known.

| Field | Source | Used for |
|---|---|---|
| `seat` | `actor.state.locomotion`, as the game names it | An entry's context, seated or on foot; which ship a reading belongs to |
| `role` | `actor.state.crew_role`, while seated | Telling the player's piloting from crewing another's ship: the rules, a kind of entry, and hours flown ("The Runs" in `docs/ledger-runs.md`, "The Measures" in `docs/ledger-measures.md`) |
| `ship` | `vehicle.state.class_name`, while the `vehicle` part is sent | By ship: aUEC per hour, running costs, legs |
| `landed` | `vehicle.state.flight.state.is_landed`, held for 2 s | Stops: departures and arrivals |
| `power` | `vehicle.state.power.powerplants` | Whether a fuel reading is one ("The Ship's Fuel" in `docs/ledger-legs.md`) |
| `hydrogen`, `quantum` | `vehicle.state.flight.instruments.hydrogen_fuel`, `.quantum_fuel` | The fuel at stops and refills, for legs and refills |
| `armistice`, `monitored` | The log's zone notifications (`docs/game-log-lines.md` "Zones"); on 5.0, `actor.location.armistice_zone` for `armistice` | An entry's zone; stops |
| `jurisdiction` | The name in the log's `Entered <name> Jurisdiction`; on 5.0, `actor.location.jurisdiction` | Naming a stop on 4.10 |
| `destination` | The last quantum target's destination, from the log, until the next target or the session's end | Naming a stop on 4.10: the place a jump arrived at |
| `start` | The start of the route line that follows the target line, from the log (`docs/game-log-travel.md` "The Route Line"); written only on the `quantum` record with `targeted` | Naming a stop on 4.10 that no jump named: the place a trip left from |
| `mode`, 5.0 | `actor.operator_mode`, as the game names it | An entry's activity (mining, salvage, refuel) |
| `location`, 5.0 | `actor.location.hierarchy[]`, the names from the system down | Stops, and an entry's location |
| `contract`, 5.0 | `actor.tracked_contract`: its title and giver | An entry's contract, and its faction |

- **Telemetry first** (`docs/game.md` "The Game-State Layer"): where both the stream and the log give a field, as `armistice` on 5.0, the stream's value is taken while it is sent.
- **The ship's fields** (`ship`, `role`, `landed`, `power`, the fuels) are left out while the player is on foot, since the stream doesn't show the ship then (`docs/telemetry-stream.md` "What the Stream Does Not Show").
- **The zones** are unknown at each join until the first notification (`docs/game-log-lines.md` "Zones"), and are then kept until the session ends. The recorder's `LogContext` holds them and the destination.
- **The start** is the route line's beside the target line: the log gives the two the same time, in either order (`docs/game-log-travel.md` "The Route Line"). A route line within a second of the target is its pair (`Recorder.Beside`). A route line just before the target gives its start at once. Else the recorder holds the `quantum` record with `targeted`, with its context as it was at the target, until the next input from the log: a route line beside it adds its start, and any other line, or the app's or the game's stop, writes it with none. A telemetry reading meanwhile is written as it comes, so the target can be written after a record of a later time; the load orders the records by time ("The File").
- **The values the rules read** are named once, in `Mags.Ledger`: `Seats` (`SEATED`) and `CrewRoles` (`PILOT`) in files of their own, and `ZoneStates` (`inside`, `outside`) and `Modes` (`REFUEL`) in `LedgerRecord.cs`, beside `TelemetryStates` and `ContractStates`, so that a name the game changes is changed in one place. `LedgerContext.IsPilotSeated`, seated as `PILOT`, is worked out from the fields and never written.
- **A record from the log read again** after the app started mid-run, with a line's time before `app.start`, has no `at`, since the context at that time was not seen ("Crashes and Gaps").

## What Is Never Kept

The recorder keeps, of the stream and the log, only the fields named on this page (DATA-3). In particular it never keeps (DATA-4):

- the player's handle or name (`actor.player_name` on 5.0), their account or character IDs (GEID), or another player's handle;
- a server's address or port, a shard, a session ID, or the join's location ID;
- the ship's instance name (`vehicle.state.name`), which names one ship and its owner's claim of it, nor any entity ID from the log;
- the crime stat, the vitals, the weapons, and every other field of the stream and line of the log that no report uses;
- the log's crime stat raised, bleeding and incapacitated, which are held in memory only, for `player_now` (`docs/crew-member-query.md` "The Views"), since no report of the history needs them, and a record of the player's wounds on disk would say more about their play than any feature uses (DATA-23);
- of a ship destroyed, its instance name, its entity ID, the level, the owner, the driver or the killer, by ID or by name;
- of a purchase, the player's ID, the shop's or the kiosk's ID or the item's GUID.

A contract's ID, where the log gives one, is kept to pair the records of one contract, and its definition's ID to name its faction ("A Contract" and "A Contract's Faction" in `docs/ledger-runs.md`). Each names what the game defines, not the player. The IDs never kept are the player's, the server's and the entities' (the ship's, the handle's and the player's in `<EndMission>` and `<CommsNotifications>` among them), and a contract's title is never kept from the log.

## A Session

A session runs from joining a server to leaving it, from `Game.log`'s phases (`docs/game-log-lines.md` "The Game's Phase").

- **It starts** with the `<Join PU>` line, as `session.start`. The line's time names the session, in the `session` field of every record in it, so that the log read again after a restart names the same session ("Crashes and Gaps").
- **In the universe** from `session.in_game`, when the loading screen closes in a place other than the menu. The time before it is loading.
- **It ends** with `session.end`: `left` at the player's disconnect, `quit` at `<SystemQuit>`, and `game_stopped` when the game's process is gone within a session without either, as after a crash of the game.
- **A session with no end**, because the app or the PC stopped before it was written, ends at its last record, and is marked cut short when derived.
- **Gaps within it**, while the stream was down or the app was not running, stay part of the session and are marked unwatched when derived, so that what was not seen is never counted as seen.

## An Entry

An entry is a change of the balance with its time, its amount and its context. It is derived from two `balance` records in a row, never stored.

- **The amount** is the later value less the earlier one. The time and the context are the later record's.
- **The context** on 4.10: the session, seated or on foot, the ship's class and role, landed or not, and the zones. On 5.0 it adds the operator mode, the location and the tracked contract. It is what the rules and a kind of entry are read from ("The Runs" in `docs/ledger-runs.md`, "The Question" in `docs/ledger-runs.md`).
- **A watched entry** comes from two records within one stream's run: no `telemetry` down, `app.stop`, `app.start` or game stop between them. Only these count in the runs and the per-hour figures.
- **An unwatched entry** spans a gap: the balance changed while the app was not watching. Its time is the span from the earlier record to the later, and it has no context. It is shown in the report as a change made while not recorded, and placed in no run, since nothing says what it was for.
- **The first balance in the ledger** is no entry, only the start.
- **The balance is kept whole**, not only its changes, so that an unwatched change is found at all, and so that the entries can be worked out again from the values.
- **Every change is recorded**: two changes a fraction of a second apart are two records, so the balance is not held back by the readings' gate (`docs/telemetry-signals.md` "Readings").

## Crashes and Gaps

- **The app or the PC stops** without writing its last batch: at most that batch is lost, and at most one torn record, which the next load sets aside (DATA-9; `docs/app.md` "Shutting Down"). The session it was in has no end and is cut short when derived.
- **The app starts again while the game runs**: it writes `app.start`. The log is read again from its start (`docs/game-log.md` "Tailing"), so at its start the recorder reads the ledger once, and keeps the newest session and the time of the newest record the log writes (`session.*`, `zone`, `quantum`, `ship.called`, `purchase`, `blueprint`, `ship.lost`, `kill`, `claim`, and `contract` with `source` `log`). A session the ledger left open is taken up again when its `game.start` is within 10 seconds of the running game's process start, so that it belongs to this run. A log line at or before that time is not written again, so nothing is doubled. Records from telemetry don't count towards that time, since one can be newer than a log line not yet read when the app stopped, which would then be skipped. A line after that time but before `app.start`, lost in the crash, is written without its `at`. The contract lines skipped as already written still fill the recorder's memory of the run's contracts taken and their definitions, so that an accept the game announces again writes nothing, and an end read after the restart still carries its definition ("A Contract" in `docs/ledger-runs.md`).
- **The game crashes**: `<SystemQuit>` never comes, so the game's stop writes `session.end` with `game_stopped` and `game.stop` with `quit` false.
- **The app stops while the game runs**, by Quit or the end of the Windows session: it writes `app.stop`, so that a session cut short by a shutdown is told apart from one the player left. It is the run's last record: the frames read before it, and the stream's end, are written first, and nothing is taken after it.
- **The telemetry connection is lost**: `telemetry` with `down`, and `up` when it answers again (GAME-7). Meanwhile the ship's fields are unknown and left out. The first balance after `up` is recorded, and a change across the gap is an unwatched entry ("An Entry").
- **The balance when the app first connects** differs from the last one in the ledger when the balance changed while the app was not watching: in another session, on another PC, or between sessions. It is an unwatched entry, from the last record to this one.
