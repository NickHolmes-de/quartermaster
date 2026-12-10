# The Recorder and the Game

The part of the ledger (`docs/ledger.md`) on what the recorder takes from the game, and what the first recorded session showed.

## What the Recorder Takes From the Game

The recorder takes the game only through its own input, `GameEvent`: a C# union of cases in the ledger's own types (`docs/ledger.md` "The Raw Events"). The adapters of `LedgerInput`, in `App`, translate each source into a case (`docs/app-wiring.md` "The Wiring"), so that `Ledger` depends on no source, and a source that changes, as telemetry will on 5.0, changes only its adapter.

| Case | What it says | From |
|---|---|---|
| `GameStarted` | The process started: when, the install's channel, and the executable's version | The detection's `Changed`, with the version read from the file |
| `GameStopped` | The process is gone | The detection's `Changed` |
| `BuildNamed` | The game's build | The log's first line |
| `ServerJoined`, `InUniverse`, `ServerLeft`, `GameQuit` | The join, the loading screen's close with the spawn, the leave and the quit, each with its line's time | `Game.log` |
| `ArmisticeCrossed`, `MonitoredCrossed` | An armistice zone or monitored space entered or left | The log's zone notifications |
| `JurisdictionEntered` | A jurisdiction entered, with its name | The log's zone notifications |
| `QuantumTargeted` | A quantum target with its destination, which the layer's `quantum_drive` signal does not keep | `Game.log` |
| `RouteCalculated` | A route's start, as the starmap names it: `CurrentTrip` follows it (`docs/locations.md` "Where the Player Is"), and the recorder writes it as the `start` of the target it follows ("The Context" in `docs/ledger.md`) | `Game.log` |
| `QuantumArrived` | A jump's arrival, which names no place | `Game.log` |
| `ShipCalled` | A ship called to a hangar or pad | `Game.log` |
| `ShipFacts` | The movement state's own name, `crew_role`, `class_name`, `is_landed` and the power, as values and not as the layer's states | Each frame that changed them (`TelemetryFeed`) |
| `ContractTracked` | The tracked contract, or none | The same frame, on a build that sends one |
| `StreamChanged` | The stream answered, or ended | `TelemetryConnection` |
| `BalanceRead`, `FuelRead` | The balance, the hydrogen or the quantum fuel, or that it turned unknown | The layer's readings `balance`, `hydrogen_fuel` and `quantum_fuel`, which the adapter subscribes to |
| `ContractAccepted` | A contract accepted, by its ID, without its title | The log's `Contract Accepted` |
| `ContractEnded` | A contract's end, by its ID, and how it ended (`ContractEnding`) | The log's `<EndMission>`; a `CompletionType` that is no word is `Ended` |
| `ObjectiveMarked` | A contract's definition and the definition's ID | The log's objective marker |
| `Purchased` | A purchase the shop confirmed: the shop, the item's class name, the quantity and the client price, written as `purchase` | The log's buy request and the shop's answer (`docs/game-log.md` "The Crew Member's Lines") |
| `BlueprintReceived` | A blueprint received, by its item's display name, written as `blueprint` | The log's `Received Blueprint` |
| `ShipLost`, `ShipKilled` | The player's own ship lost, with its class and the reason, and a ship the player destroyed, with its class alone, written as `ship.lost` and `kill`; never an ID or a name | The log's `<Vehicle Destroyed>`, told apart by the parser from the player's ID, which never leaves it |
| `Claimed` | A claim the game confirmed, written as `claim` with no field | The log's claim request and its answer |

- **One method**, `Recorder.Take`, with a switch expression over the union, so that a case the union gains is a compile error until the recorder handles it. Every case but `GameStarted` is ignored while the game is not running.
- **A case of its own for each event**, with only its own fields, so that no switch maps a tag to a zone, a phase or a jump with a default arm: `LogContext.Cross` has one overload for each crossing.
- **The recorder's parts**: `Recorder` holds the run and the session, stamps each record with the game's version, the session and its context, holds a target for its route line ("The Context" in `docs/ledger.md`), and holds the run's contracts, each with its definition and whether it was taken ("A Contract" in `docs/ledger-runs.md`). It hands the rest to a part each, none of which knows a clock or the scheduler, so that each is tested on its own:
  - `LogContext`: the zones, the destination and the last route line from the log ("The Context" in `docs/ledger.md`).
  - `LandingDebounce`: `is_landed` as it has held, and the stops it confirms ("The Ship's Fuel" in `docs/ledger-legs.md`).
  - `RefillWatch`, one for each fuel: the rises that are refills ("The Ship's Fuel" in `docs/ledger-legs.md`).
- **The job** `Ledger stops` asks the debounce and the refill watches to confirm, once a second, and is on only while one of them waits.
- **A frame's order**: its `ShipFacts` come before its `ContractTracked`, so that a contract's record has the ship it was tracked in.
- **The log's other records** (`purchase`, `blueprint`, `ship.lost`, `kill`, `claim`) are written as each line comes, within a session only, with only the fields `docs/ledger.md` "The Log's Other Records" names (DATA-3), and the context of their moment. A line read again after a restart is not written twice: these kinds count among the log's records that `Recorder.Resume` reads. The log's crime stat raised and wounds reach no case: the adapter gives nothing for them, since they are never kept ("What Is Never Kept" in `docs/ledger.md`).
- **The balance** is published at every change, with no limit of 4 a second (`docs/telemetry-signals.md` "Readings"), so that the ledger holds it whole.
- **Not taken yet**, on 5.0 (#51): `actor.location` and `vehicle.state.quantum_travel.state`. Each becomes a case, or a field of one, translated by the telemetry's adapter.

## What the First Data Showed

One recorded session on 4.10 LIVE (#15): about half an hour, with a contract to rescue a ship's crew, done at the contract's location, then a quantum jump to a station and a rearm and a refuel there. The design read its summary and the developer's notes, never the recording. What it showed, with no figure from it:

- **No balance change had a parsed log line that explains it.** Of the four, one was the contract's reward and three the costs at the return. Whether an unparsed line explains any of them is not known, since the summary counts the lines of no known kind and never lists them (#41).
- **The reward came at the contract's end, in flight**, seconds after the quantum target for the return was set and minutes before the arrival, outside an armistice zone. So a reward is credited where the contract ends, not at a station.
- **Taking the contract cost nothing**, so no balance change marks it, and no parsed line did either. On 4.10 a contract's run has no recorded start until the log's contract lines are known (#41).
- **The costs came after the reward**, on the pad at the return, within seconds of each other and with the same context: seated, the same ship, the same zones, and nothing else changing. A rearm and two fuel charges, whose kinds the data does not tell apart, nor which fuel each charge was for (#43).
- **A contract's faction** was seen in the game's own screens only. Nothing parsed named it (#44).
- **A stop can be told from the data, but not named by the zones.** The armistice notifications came at the stations, entering and leaving, and flickered in and out within a second on the approach. They name no place. The quantum target's destination and the spawn place do. The contract's location was reached and left without landing, so not every stop is a landing. Landings were not in the summary, so the `landing` rule was not checked here; `is_landed` was seen on LIVE before (`docs/telemetry-stream.md`).
- **A refill could not be seen.** The hydrogen reading fell to 0 on the pad before the fuel was paid for, and stayed there through both charges, most likely as the ship powered down. The quantum fuel was never sent (#42).
- **The ship's class came seconds after the player sat down**, as `docs/telemetry-stream.md` says, and the movement state changed four times between states the summary shows only as on foot: it took a value the app doesn't name, or went missing, away from the ship. So the recorder keeps the state as the game names it.
- **Every phase line matched**, and so did the zone, ship-call and quantum lines (#37).

What the gaps mean:

- **For the runs**: on 4.10 a contract run is marked only by its reward, so its start is implied, and the running costs come at the next stop, after the reward, so they count against the run whose work ended last ("The Activities" in `docs/ledger-runs.md`, "Running Costs" in `docs/ledger-runs.md`). A recorded taking waits on #41, and fuel told from ammunition on #43.
- **For the legs**: on 4.10 a stop is a landing or a quantum arrival where the ship stays, named by the jump's destination, and the fuel is the hydrogen alone, read before the power goes off (#42). The contract's location, reached and left without landing, is a stop in space ("A Stop" in `docs/ledger-legs.md`). The first departure of a session has no name (#58).
